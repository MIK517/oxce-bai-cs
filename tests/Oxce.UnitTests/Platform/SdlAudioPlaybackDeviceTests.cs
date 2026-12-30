using System.Runtime.InteropServices;
using System.Text;
using Oxce.Engine.Audio;
using Oxce.Platform.Sdl;
using Xunit;

namespace Oxce.UnitTests.Platform;

[Collection(NativeSdl.Name)]
public sealed class SdlAudioPlaybackDeviceTests
{
    [Fact]
    public void OpenConfiguresResumesAndDisposesDefaultPlaybackStream()
    {
        var api = new RecordingAudioApi();
        var source = new SequenceSampleSource(22_050);

        using (var device = SdlAudioPlaybackDevice.Open(source, 256, api))
        {
            Assert.Equal(22_050, device.SampleRate);
            Assert.Equal(2, device.Channels);
            Assert.Equal(256, device.BufferFrames);
            Assert.False(device.HasCallbackFailure);
            Assert.Equal(1, api.InitializeCount);
            Assert.Equal(1, api.OpenCount);
            Assert.Equal(256, api.BufferFrames);
            Assert.Equal(1, api.ResumeCount);
            Assert.NotEqual(IntPtr.Zero, api.Callback);
            Assert.NotEqual(IntPtr.Zero, api.UserData);
            Assert.Equal(2, api.Specification.Channels);
            Assert.Equal(22_050, api.Specification.Frequency);
            Assert.Equal(
                BitConverter.IsLittleEndian ? 0x8010u : 0x9010u,
                api.Specification.Format);
        }

        Assert.Equal(1, api.DestroyCount);
        Assert.Equal(1, api.QuitCount);
    }

    [Fact]
    public void CallbackStateFeedsAlignedChunksWithoutLosingRequestedBytes()
    {
        var api = new RecordingAudioApi();
        var source = new SequenceSampleSource(8_000);
        var state = new SdlAudioCallbackState(source, api, bufferFrames: 2);

        state.Provide(api.Stream, additionalBytes: 11);

        Assert.False(state.HasFailed);
        Assert.Equal([8, 4], api.PutLengths);
        Assert.Equal(new short[] { 1, 2, 3, 4, 5, 6 }, api.Samples);
        Assert.Equal(3, source.MixedFrames);
    }

    [Fact]
    public void CallbackStateSubstitutesSilenceWhenTheSourceFails()
    {
        var api = new RecordingAudioApi();
        var state = new SdlAudioCallbackState(new ThrowingSampleSource(), api, bufferFrames: 2);

        state.Provide(api.Stream, additionalBytes: 8);

        Assert.True(state.HasFailed);
        Assert.Equal(new short[4], api.Samples);
    }

    [Fact]
    public void TheCallbackTellsWhatItHasCostButForItsFirstCall()
    {
        var api = new RecordingAudioApi();
        var source = new WorkingSampleSource();
        var state = new SdlAudioCallbackState(source, api, bufferFrames: 80, source);
        Assert.Equal(default, state.Cost);

        // The first is slower and allocates more than all others, which none of the numbers shows.
        (source.Milliseconds, source.Bytes) = (60, 80_000);
        state.Provide(api.Stream, 4 * 8);
        Assert.Equal((1L, TimeSpan.FromMilliseconds(1), TimeSpan.Zero, 0L, 0L), (state.Cost.Calls, state.Cost.Buffer, state.Cost.Slowest, state.Cost.AllocatedBytes, state.Cost.AllocatingCalls));
        Assert.Equal(TimeSpan.Zero, state.Cost.Percentile99);

        (source.Milliseconds, source.Bytes) = (20, 1_000);
        state.Provide(api.Stream, 4 * 80);
        Assert.Equal((TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(20)), (state.Cost.Slowest, state.Cost.Percentile99));
        // The API of the test allocates too, and a collection may count the rest of the thread's allocation buffer.
        Assert.InRange(state.Cost.AllocatedBytes, 1_000, 79_999);
        Assert.Equal((1L, false), (state.Cost.AllocatingCalls, state.Cost.Allocates));
        // The largest call's.
        state.Provide(api.Stream, 4 * 40);
        Assert.Equal((3L, TimeSpan.FromMilliseconds(10), 2L, true), (state.Cost.Calls, state.Cost.Buffer, state.Cost.AllocatingCalls, state.Cost.Allocates));
        state.Provide(api.Stream, 0);
        Assert.Equal(3, state.Cost.Calls);

        // One call in a hundred may be slower than the 99%, and only the last 1,024 count for these.
        (source.Milliseconds, source.Bytes) = (0, 0);
        for (var call = 0; call < 1_024; call++) state.Provide(api.Stream, 4);
        Assert.Equal((TimeSpan.FromMilliseconds(20), TimeSpan.Zero), (state.Cost.Slowest, state.Cost.Percentile99));
        source.Milliseconds = 20;
        for (var call = 0; call < 11; call++)
        {
            Assert.Equal(TimeSpan.Zero, state.Cost.Percentile99);
            state.Provide(api.Stream, 4);
        }
        Assert.Equal(TimeSpan.FromMilliseconds(20), state.Cost.Percentile99);
    }

    [Fact]
    public void OpenFailureReleasesInitializedAudioSubsystem()
    {
        var api = new RecordingAudioApi { OpenSucceeds = false };
        var source = new SequenceSampleSource(8_000);

        var exception = Assert.Throws<SdlException>(() => SdlAudioPlaybackDevice.Open(source, 2, api));

        Assert.Contains("SDL_OpenAudioDeviceStream", exception.Message, StringComparison.Ordinal);
        Assert.Equal(0, api.DestroyCount);
        Assert.Equal(1, api.QuitCount);
    }

    [Fact]
    public void TryOpenReportsUnavailableAudioWithoutThrowing()
    {
        var api = new RecordingAudioApi { InitializeSucceeds = false };

        var opened = SdlAudioPlaybackDevice.TryOpen(
            new SequenceSampleSource(8_000),
            out var device,
            out var error,
            bufferFrames: 2,
            api: api);

        Assert.False(opened);
        Assert.Null(device);
        Assert.Contains("SDL_InitSubSystem", error, StringComparison.Ordinal);
        Assert.Equal(0, api.QuitCount);
    }

    [Fact]
    public void ResumeFailureDestroysStreamBeforeQuittingAudioSubsystem()
    {
        var api = new RecordingAudioApi { ResumeSucceeds = false };
        var source = new SequenceSampleSource(8_000);

        Assert.Throws<SdlException>(() => SdlAudioPlaybackDevice.Open(source, 2, api));

        Assert.Equal(["destroy", "quit"], api.CleanupOperations);
    }

    [Fact]
    public void OpenRejectsNonStereoSourcesAndInvalidBufferSizesBeforeNativeCalls()
    {
        var api = new RecordingAudioApi();

        Assert.Throws<ArgumentException>(
            () => SdlAudioPlaybackDevice.Open(new MonoSampleSource(), 2, api));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => SdlAudioPlaybackDevice.Open(new SequenceSampleSource(8_000), 0, api));
        Assert.Equal(0, api.InitializeCount);
    }

    [Theory]
    // Game::initAudio: at least 512 frames for each 11,025 Hz.
    [InlineData(22_050, 1_024, 1_024)]
    [InlineData(22_050, 100, 1_024)]
    [InlineData(44_100, 1_024, 2_048)]
    [InlineData(44_100, 4_096, 4_096)]
    [InlineData(48_000, 0, 2_048)]
    [InlineData(8_000, -5, 1)]
    [InlineData(22_050, 1_000_000, 65_536)]
    public void TheDeviceOpensWithTheOptionsRateAndChunk(int sampleRate, int chunk, int frames)
    {
        var api = new RecordingAudioApi();
        Assert.True(SdlAudioDevice.TryOpen(sampleRate, chunk, api, out var device, out var error), error);
        Assert.Equal((sampleRate, frames, frames, "recording", false), (api.Specification.Frequency, api.BufferFrames, device.BufferFrames, device.Driver, device.HasFailed));
        Assert.True(device.Output.IsAvailable);
        device.Dispose();
        Assert.Equal(["destroy", "quit"], api.CleanupOperations);
        Assert.False(device.Output.IsAvailable);
    }

    [Theory]
    [InlineData(0, true, "sample rate 0")]
    [InlineData(400_000, true, "sample rate 400000")]
    [InlineData(22_050, false, "SDL_InitSubSystem")]
    public void ADeviceThatCannotOpenSaysWhy(int sampleRate, bool initialized, string message)
    {
        var api = new RecordingAudioApi { InitializeSucceeds = initialized };
        Assert.False(SdlAudioDevice.TryOpen(sampleRate, 1_024, api, out var device, out var error));
        Assert.Null(device);
        Assert.Contains(message, error, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnattendedRunOpensSdlsDummyDriverWithTheChunkThatItAsksFor()
    {
        NativeSdl.Require();
        Assert.True(SdlAudioDevice.TryOpen(22_050, 1_536, silent: true, out var device, out var error), error);
        using (device)
        {
            Assert.Equal(("dummy", 1_536, false), (device.Driver, device.BufferFrames, device.HasFailed));
            Assert.Equal("1536", Marshal.PtrToStringUTF8(SDL_GetHint(Encoding.UTF8.GetBytes(SdlNativeAudioApi.SampleFramesHint + "\0"))));
        }
        Assert.Null(SdlRuntimeInfo.CurrentAudioDriver);
    }

    [Fact]
    public void AnUnattendedRunRefusesADriverThatIsHeard()
    {
        NativeSdl.Require();
        // SDL has the dummy driver here too; only its name is another's.
        var api = new SdlNativeAudioApi(silent: true, static () => "wasapi");
        Assert.False(SdlAudioDevice.TryOpen(22_050, 1_024, api, out var device, out var error));
        Assert.Null(device);
        Assert.Contains("The audio driver is wasapi and not dummy.", error, StringComparison.Ordinal);
        // It is closed again.
        Assert.Null(SdlRuntimeInfo.CurrentAudioDriver);
    }

    [DllImport("SDL3")]
    private static extern IntPtr SDL_GetHint(byte[] name);

    private sealed class RecordingAudioApi : ISdlAudioApi
    {
        private readonly List<short> _samples = [];

        internal IntPtr Stream { get; } = new(123);

        internal bool OpenSucceeds { get; init; } = true;

        internal bool ResumeSucceeds { get; init; } = true;

        internal bool InitializeSucceeds { get; init; } = true;

        internal int InitializeCount { get; private set; }

        internal int BufferFrames { get; private set; }

        public string Driver => "recording";

        internal int OpenCount { get; private set; }

        internal int ResumeCount { get; private set; }

        internal int DestroyCount { get; private set; }

        internal int QuitCount { get; private set; }

        internal SdlAudioSpec Specification { get; private set; }

        internal IntPtr Callback { get; private set; }

        internal IntPtr UserData { get; private set; }

        internal List<int> PutLengths { get; } = [];

        internal IReadOnlyList<short> Samples => _samples;

        internal List<string> CleanupOperations { get; } = [];

        public bool InitializeAudio()
        {
            InitializeCount++;
            return InitializeSucceeds;
        }

        public IntPtr OpenDefaultPlaybackStream(SdlAudioSpec specification, int bufferFrames, IntPtr callback, IntPtr userData)
        {
            BufferFrames = bufferFrames;
            OpenCount++;
            Specification = specification;
            Callback = callback;
            UserData = userData;
            return OpenSucceeds ? Stream : IntPtr.Zero;
        }

        public bool PutStreamData(IntPtr stream, IntPtr buffer, int length)
        {
            Assert.Equal(Stream, stream);
            PutLengths.Add(length);
            var copied = new short[length / sizeof(short)];
            Marshal.Copy(buffer, copied, 0, copied.Length);
            _samples.AddRange(copied);
            return true;
        }

        public bool ResumeStreamDevice(IntPtr stream)
        {
            Assert.Equal(Stream, stream);
            ResumeCount++;
            return ResumeSucceeds;
        }

        public void DestroyStream(IntPtr stream)
        {
            Assert.Equal(Stream, stream);
            DestroyCount++;
            CleanupOperations.Add("destroy");
        }

        public void QuitAudio()
        {
            QuitCount++;
            CleanupOperations.Add("quit");
        }

        public string GetError() => "test failure";
    }

    private sealed class SequenceSampleSource(int sampleRate) : IAudioSampleSource
    {
        private short _nextSample = 1;

        public int SampleRate { get; } = sampleRate;

        public int Channels => 2;

        internal int MixedFrames { get; private set; }

        public void Mix(Span<short> destination)
        {
            for (var index = 0; index < destination.Length; index++)
            {
                destination[index] = _nextSample++;
            }

            MixedFrames += destination.Length / Channels;
        }
    }

    /// <summary>Takes exactly that long by the clock that it is, which only its work moves, and allocates at least so much for each buffer.</summary>
    private sealed class WorkingSampleSource : TimeProvider, IAudioSampleSource
    {
        private byte[] _last = [];
        private long _now = 1_000;

        // Not the system's, so that a time in the wrong unit shows.
        public override long TimestampFrequency => 1_000;

        public override long GetTimestamp() => _now;

        public int SampleRate => 8_000;

        public int Channels => 2;

        internal int Milliseconds { get; set; }

        internal int Bytes { get; set; }

        public void Mix(Span<short> destination)
        {
            if (Bytes != 0) _last = new byte[Bytes];
            destination.Fill((short)_last.Length);
            _now += Milliseconds;
        }
    }

    private sealed class ThrowingSampleSource : IAudioSampleSource
    {
        public int SampleRate => 8_000;

        public int Channels => 2;

        public void Mix(Span<short> destination) => throw new InvalidOperationException("test failure");
    }

    private sealed class MonoSampleSource : IAudioSampleSource
    {
        public int SampleRate => 8_000;

        public int Channels => 1;

        public void Mix(Span<short> destination) => destination.Clear();
    }
}
