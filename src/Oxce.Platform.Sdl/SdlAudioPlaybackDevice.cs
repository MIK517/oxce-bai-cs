using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Oxce.Engine.Audio;

namespace Oxce.Platform.Sdl;

[StructLayout(LayoutKind.Sequential)]
internal readonly struct SdlAudioSpec
{
    internal SdlAudioSpec(uint format, int channels, int frequency)
    {
        Format = format;
        Channels = channels;
        Frequency = frequency;
    }

    internal readonly uint Format;

    internal readonly int Channels;

    internal readonly int Frequency;
}

internal interface ISdlAudioApi
{
    /// <summary>The driver in use after <see cref="InitializeAudio"/>.</summary>
    string Driver { get; }

    bool InitializeAudio();

    /// <param name="specification">The format of the samples.</param>
    /// <param name="bufferFrames">How many frames the device should ask for at a time; the system may take another number.</param>
    /// <param name="callback">Gives the samples.</param>
    /// <param name="userData">Handed to the callback.</param>
    IntPtr OpenDefaultPlaybackStream(SdlAudioSpec specification, int bufferFrames, IntPtr callback, IntPtr userData);

    bool PutStreamData(IntPtr stream, IntPtr buffer, int length);

    bool ResumeStreamDevice(IntPtr stream);

    void DestroyStream(IntPtr stream);

    void QuitAudio();

    string GetError();
}

internal sealed class SdlNativeAudioApi : ISdlAudioApi
{
    internal static SdlNativeAudioApi Instance { get; } = new(silent: false);

    /// <summary>SDL's dummy driver and no other: it takes the samples in time, and nobody hears them.</summary>
    internal static SdlNativeAudioApi Silent { get; } = new(silent: true);

    internal const string SilentDriver = "dummy";
    private const string DriverHint = "SDL_AUDIO_DRIVER";
    internal const string SampleFramesHint = "SDL_AUDIO_DEVICE_SAMPLE_FRAMES";

    // SDL_HINT_NORMAL, below the environment, and SDL_HINT_OVERRIDE, above it.
    private const int NormalPriority = 1;
    private const int OverridePriority = 2;

    private const uint DefaultPlaybackDevice = uint.MaxValue;
    private const uint AudioSigned16LittleEndian = 0x8010;
    private const uint AudioSigned16BigEndian = 0x9010;

    private readonly bool _silent;
    private string? _error;

    private readonly Func<string?> _driver;

    /// <param name="silent">Whether only the dummy driver will do.</param>
    /// <param name="driver">Tells the driver in use, SDL's own by default; a test names another.</param>
    internal SdlNativeAudioApi(bool silent, Func<string?>? driver = null) => (_silent, _driver) = (silent, driver ?? (static () => SdlRuntimeInfo.CurrentAudioDriver));

    public string Driver => _driver() ?? "unknown";

    internal static uint NativeSigned16Format =>
        BitConverter.IsLittleEndian ? AudioSigned16LittleEndian : AudioSigned16BigEndian;

    public bool InitializeAudio()
    {
        _error = null;
        if (_silent) SdlNative.SDL_SetHintWithPriority(DriverHint, SilentDriver, OverridePriority);
        if (!SdlNative.SDL_InitSubSystem(SdlNative.InitAudio)) return false;
        if (!_silent || Driver == SilentDriver) return true;
        // Another part of the process has the audio open with a driver that is heard.
        _error = $"The audio driver is {Driver} and not {SilentDriver}.";
        QuitAudio();
        return false;
    }

    public unsafe IntPtr OpenDefaultPlaybackStream(
        SdlAudioSpec specification,
        int bufferFrames,
        IntPtr callback,
        IntPtr userData)
    {
        SdlNative.SDL_SetHintWithPriority(SampleFramesHint, bufferFrames.ToString(CultureInfo.InvariantCulture), NormalPriority);
        return SdlNative.SDL_OpenAudioDeviceStream(
            DefaultPlaybackDevice,
            &specification,
            callback,
            userData);
    }

    public bool PutStreamData(IntPtr stream, IntPtr buffer, int length) =>
        SdlNative.SDL_PutAudioStreamData(stream, buffer, length);

    public bool ResumeStreamDevice(IntPtr stream) => SdlNative.SDL_ResumeAudioStreamDevice(stream);

    public void DestroyStream(IntPtr stream) => SdlNative.SDL_DestroyAudioStream(stream);

    public void QuitAudio() => SdlNative.SDL_QuitSubSystem(SdlNative.InitAudio);

    public string GetError() => _error ?? SdlNative.GetError();
}

internal sealed class SdlAudioCallbackState
{
    private const int BytesPerSample = sizeof(short);

    private readonly IAudioSampleSource _source;
    private readonly ISdlAudioApi _api;
    private readonly TimeProvider _clock;
    private readonly short[] _buffer;
    // The last calls, in the clock's ticks. The callback alone writes them; who reads them while it runs may see one call more or less.
    private readonly long[] _times = new long[1024];
    private long _calls;
    private long _slowest;
    private long _allocated;
    private long _allocatingCalls;
    private int _largest;
    private int _failed;

    /// <param name="source">Gives the samples.</param>
    /// <param name="api">Takes them.</param>
    /// <param name="bufferFrames">How many frames are mixed at a time.</param>
    /// <param name="clock">Measures the calls, the system's by default; a test has its own.</param>
    internal SdlAudioCallbackState(IAudioSampleSource source, ISdlAudioApi api, int bufferFrames, TimeProvider? clock = null)
    {
        _source = source;
        _api = api;
        _clock = clock ?? TimeProvider.System;
        _buffer = new short[checked(bufferFrames * source.Channels)];
    }

    internal bool HasFailed => Volatile.Read(ref _failed) != 0;

    internal int Channels => _source.Channels;

    internal void MarkFailed() => Interlocked.Exchange(ref _failed, 1);

    internal AudioCallbackCost Cost
    {
        get
        {
            var calls = Volatile.Read(ref _calls);
            var times = _times.AsSpan(0, (int)Math.Clamp(calls - 1, 0, _times.Length)).ToArray();
            Array.Sort(times);
            return new AudioCallbackCost(
                calls,
                TimeSpan.FromSeconds(Volatile.Read(ref _largest) / (double)(_source.Channels * BytesPerSample) / _source.SampleRate),
                times.Length == 0 ? TimeSpan.Zero : _clock.GetElapsedTime(0, times[(times.Length * 99 + 99) / 100 - 1]),
                _clock.GetElapsedTime(0, Volatile.Read(ref _slowest)),
                Volatile.Read(ref _allocated),
                Volatile.Read(ref _allocatingCalls));
        }
    }

    internal void Provide(IntPtr stream, int additionalBytes)
    {
        if (additionalBytes <= 0)
        {
            return;
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var start = _clock.GetTimestamp();
        Give(stream, additionalBytes);
        var time = _clock.GetTimestamp() - start;
        if (additionalBytes > _largest) Volatile.Write(ref _largest, additionalBytes);
        // The first call compiles the code and has the runtime look the native function up, for which that allocates once.
        if (_calls != 0)
        {
            _times[(_calls - 1) % _times.Length] = time;
            if (time > _slowest) Volatile.Write(ref _slowest, time);
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            if (allocated != 0)
            {
                Volatile.Write(ref _allocated, _allocated + allocated);
                Volatile.Write(ref _allocatingCalls, _allocatingCalls + 1);
            }
        }
        Volatile.Write(ref _calls, _calls + 1);
    }

    private unsafe void Give(IntPtr stream, int additionalBytes)
    {
        var frameBytes = checked(_source.Channels * BytesPerSample);
        var remainingBytes = additionalBytes;
        while (remainingBytes > 0)
        {
            var requestedBytes = Math.Min(remainingBytes, checked(_buffer.Length * BytesPerSample));
            var frameCount = checked((requestedBytes + frameBytes - 1) / frameBytes);
            var sampleCount = checked(frameCount * _source.Channels);
            var samples = _buffer.AsSpan(0, sampleCount);
            try
            {
                _source.Mix(samples);
            }
            catch (Exception)
            {
                samples.Clear();
                MarkFailed();
            }

            fixed (short* samplesPointer = samples)
            {
                if (!_api.PutStreamData(
                        stream,
                        (IntPtr)samplesPointer,
                        checked(sampleCount * BytesPerSample)))
                {
                    MarkFailed();
                    return;
                }
            }

            remainingBytes -= requestedBytes;
        }
    }
}

internal static class SdlAudioCallback
{
    internal static unsafe IntPtr Pointer =>
        (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, int, void>)&Invoke;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void Invoke(IntPtr userData, IntPtr stream, int additionalAmount, int totalAmount)
    {
        _ = totalAmount;
        if (userData == IntPtr.Zero)
        {
            return;
        }

        SdlAudioCallbackState? state = null;
        try
        {
            var callbackHandle = GCHandle.FromIntPtr(userData);
            state = callbackHandle.Target as SdlAudioCallbackState;
            state?.Provide(stream, additionalAmount);
        }
        catch (Exception)
        {
            // Exceptions cannot cross an unmanaged callback boundary. The owner can
            // observe this flag on its main thread and disable audio deliberately.
            state?.MarkFailed();
        }
    }
}

public sealed class SdlAudioPlaybackDevice : IDisposable
{
    public const int DefaultBufferFrames = 1_024;
    public const int MaximumBufferFrames = 65_536;

    private readonly object _sync = new();
    private readonly ISdlAudioApi _api;
    private readonly SdlAudioCallbackState _callbackState;
    private GCHandle _callbackHandle;
    private IntPtr _stream;
    private bool _audioInitialized;

    private SdlAudioPlaybackDevice(
        ISdlAudioApi api,
        SdlAudioCallbackState callbackState,
        GCHandle callbackHandle,
        IntPtr stream,
        int sampleRate,
        int bufferFrames)
    {
        _api = api;
        _callbackState = callbackState;
        _callbackHandle = callbackHandle;
        _stream = stream;
        _audioInitialized = true;
        SampleRate = sampleRate;
        BufferFrames = bufferFrames;
    }

    public int SampleRate { get; }

    public int Channels => _callbackState.Channels;

    public int BufferFrames { get; }

    public bool HasCallbackFailure => _callbackState.HasFailed;

    /// <summary>What the callback has cost so far.</summary>
    public AudioCallbackCost CallbackCost => _callbackState.Cost;

    public static SdlAudioPlaybackDevice Open(
        IAudioSampleSource source,
        int bufferFrames = DefaultBufferFrames) =>
        Open(source, bufferFrames, SdlNativeAudioApi.Instance);

    public static bool TryOpen(
        IAudioSampleSource source,
        [NotNullWhen(true)] out SdlAudioPlaybackDevice? device,
        [NotNullWhen(false)] out string? error,
        int bufferFrames = DefaultBufferFrames) =>
        TryOpen(source, out device, out error, bufferFrames, SdlNativeAudioApi.Instance);

    internal static bool TryOpen(
        IAudioSampleSource source,
        [NotNullWhen(true)] out SdlAudioPlaybackDevice? device,
        [NotNullWhen(false)] out string? error,
        int bufferFrames,
        ISdlAudioApi api)
    {
        try
        {
            device = Open(source, bufferFrames, api);
            error = null;
            return true;
        }
        catch (Exception exception) when (IsAvailabilityFailure(exception))
        {
            device = null;
            error = exception.Message;
            return false;
        }
    }

    internal static SdlAudioPlaybackDevice Open(
        IAudioSampleSource source,
        int bufferFrames,
        ISdlAudioApi api)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(api);
        if (source.SampleRate is < 1 or > 384_000)
        {
            throw new ArgumentOutOfRangeException(nameof(source));
        }

        if (source.Channels != 2)
        {
            throw new ArgumentException("SDL playback requires an interleaved stereo sample source.", nameof(source));
        }

        if (bufferFrames is < 1 or > MaximumBufferFrames)
        {
            throw new ArgumentOutOfRangeException(nameof(bufferFrames));
        }

        if (!api.InitializeAudio())
        {
            throw new SdlException("SDL_InitSubSystem(SDL_INIT_AUDIO)", api.GetError());
        }

        var callbackState = new SdlAudioCallbackState(source, api, bufferFrames);
        var callbackHandle = GCHandle.Alloc(callbackState);
        IntPtr stream = IntPtr.Zero;
        try
        {
            var specification = new SdlAudioSpec(
                SdlNativeAudioApi.NativeSigned16Format,
                source.Channels,
                source.SampleRate);
            stream = api.OpenDefaultPlaybackStream(
                specification,
                bufferFrames,
                SdlAudioCallback.Pointer,
                GCHandle.ToIntPtr(callbackHandle));
            if (stream == IntPtr.Zero)
            {
                throw new SdlException("SDL_OpenAudioDeviceStream", api.GetError());
            }

            if (!api.ResumeStreamDevice(stream))
            {
                throw new SdlException("SDL_ResumeAudioStreamDevice", api.GetError());
            }

            return new SdlAudioPlaybackDevice(
                api,
                callbackState,
                callbackHandle,
                stream,
                source.SampleRate,
                bufferFrames);
        }
        catch
        {
            if (stream != IntPtr.Zero)
            {
                api.DestroyStream(stream);
            }

            callbackHandle.Free();
            api.QuitAudio();
            throw;
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_stream != IntPtr.Zero)
            {
                _api.DestroyStream(_stream);
                _stream = IntPtr.Zero;
            }

            if (_callbackHandle.IsAllocated)
            {
                _callbackHandle.Free();
            }

            if (_audioInitialized)
            {
                _api.QuitAudio();
                _audioInitialized = false;
            }
        }
    }

    private static bool IsAvailabilityFailure(Exception exception) =>
        exception is SdlException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException;
}
