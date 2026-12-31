using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Oxce.Engine.Audio;

namespace Oxce.Platform.Sdl;

/// <summary>The system's default playback device with the mixer that is heard on it (<c>Game::initAudio</c>).</summary>
public sealed class SdlAudioDevice : IAudioDevice
{
    private readonly ManagedAudioMixer _mixer;
    private readonly SdlAudioPlaybackDevice _device;

    private SdlAudioDevice(ManagedAudioMixer mixer, SdlAudioPlaybackDevice device, string driver) => (_mixer, _device, Driver) = (mixer, device, driver);

    public IAudioOutput Output => _mixer;

    public bool HasFailed => _device.HasCallbackFailure;

    public AudioCallbackCost? CallbackCost => _device.CallbackCost;

    /// <summary>SDL's driver, such as <c>wasapi</c>.</summary>
    public string Driver { get; }

    public int SampleRate => _device.SampleRate;

    /// <summary>The frames of one of the device's steps.</summary>
    public int BufferFrames => _device.BufferFrames;

    /// <summary>Opens the device.</summary>
    /// <param name="sampleRate"><c>audioSampleRate</c>.</param>
    /// <param name="chunkSize"><c>audioChunkSize</c>, the frames of one step; at least 512 for each 11,025 Hz.</param>
    /// <param name="silent">Uses SDL's dummy driver, whatever the environment asks for: an unattended run is never heard.</param>
    /// <param name="device">The open device.</param>
    /// <param name="error">Why there is none.</param>
    public static bool TryOpen(int sampleRate, int chunkSize, bool silent, [NotNullWhen(true)] out SdlAudioDevice? device, [NotNullWhen(false)] out string? error) =>
        TryOpen(sampleRate, chunkSize, silent ? SdlNativeAudioApi.Silent : SdlNativeAudioApi.Instance, out device, out error);

    internal static bool TryOpen(int sampleRate, int chunkSize, ISdlAudioApi api, [NotNullWhen(true)] out SdlAudioDevice? device, [NotNullWhen(false)] out string? error)
    {
        device = null;
        if (sampleRate is < 1 or > 384_000)
        {
            error = string.Create(CultureInfo.InvariantCulture, $"The sample rate {sampleRate} is not supported.");
            return false;
        }

        var frames = Math.Clamp(chunkSize, sampleRate / 11_025 * 512, SdlAudioPlaybackDevice.MaximumBufferFrames);
        var mixer = new ManagedAudioMixer(sampleRate);
        if (!SdlAudioPlaybackDevice.TryOpen(mixer, out var playback, out error, Math.Max(frames, 1), api))
        {
            mixer.Dispose();
            return false;
        }

        device = new SdlAudioDevice(mixer, playback, api.Driver);
        return true;
    }

    /// <summary>The callback ends before the mixer goes.</summary>
    public void Dispose()
    {
        _device.Dispose();
        _mixer.Dispose();
    }
}
