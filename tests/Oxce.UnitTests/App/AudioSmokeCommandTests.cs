using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine.Audio;
using Oxce.UnitTests.Platform;
using Xunit;

namespace Oxce.UnitTests.App;

/// <summary>The unattended run of the sound alone (<c>--sdl-audio-smoke</c>), over SDL's dummy driver and over devices that fail (Phase 8 branch 5 S15).</summary>
[Collection(NativeSdl.Name)]
public sealed class AudioSmokeCommandTests
{
    [Fact]
    public void EveryVoiceAndAStreamedTrackPlayOnSdlsDummyDriver()
    {
        NativeSdl.Require();
        Assert.True(Oxce.Platform.Sdl.SdlAudioDevice.TryOpen(22_050, 1_024, silent: true, out var device, out var reason), reason);
        var (code, output, error) = Run(device);
        Assert.True((code, error) == (0, ""), output + error);
        Assert.StartsWith("Voices: 15 of 15; track: playing as Wave; empty music buffers: ", output, StringComparison.Ordinal);
        Assert.Null(Oxce.Platform.Sdl.SdlRuntimeInfo.CurrentAudioDriver);
    }

    [Theory]
    // The device goes on without a fault.
    [InlineData(ManagedAudioMixer.DefaultMaximumEffectVoices, false, 5, 0, 0)]
    // One voice is not to be had.
    [InlineData(ManagedAudioMixer.DefaultMaximumEffectVoices - 1, false, 5, 0, 1)]
    // The callback has failed, is never called, or allocates; once may be the runtime's.
    [InlineData(ManagedAudioMixer.DefaultMaximumEffectVoices, true, 5, 0, 1)]
    [InlineData(ManagedAudioMixer.DefaultMaximumEffectVoices, false, 0, 0, 1)]
    [InlineData(ManagedAudioMixer.DefaultMaximumEffectVoices, false, 5, 1, 0)]
    [InlineData(ManagedAudioMixer.DefaultMaximumEffectVoices, false, 5, 2, 1)]
    public void ARunFailsForAMissingVoiceAndForADeviceThatDoesNotDoItsWork(int effects, bool failed, int calls, int allocating, int expected)
    {
        var device = new MadeDevice(new ManagedAudioMixer(22_050, effects)) { Failed = failed, Cost = new(calls, TimeSpan.FromMilliseconds(23.2), TimeSpan.Zero, TimeSpan.Zero, 32 * allocating, allocating) };
        // One that is never called is not waited for.
        var (code, output, _) = Run(device, calls == 0 ? TimeSpan.Zero : null);
        Assert.Equal(expected, code);
        // A device that has failed is given up by the service at once.
        if (failed) Assert.StartsWith("Voices: 0 of 15; track: not playing; ", output, StringComparison.Ordinal);
        else Assert.Contains($"; callbacks: {calls} for 23.2 ms each, 99% within 0.000 ms, the slowest 0.000 ms, {32 * allocating} bytes allocated in {allocating}", output, StringComparison.Ordinal);
        Assert.Equal(expected == 0, output.Contains("completed", StringComparison.Ordinal));
        Assert.True(device.Disposed);
    }

    [Fact]
    public void ARunFailsForATrackThatTheDeviceDoesNotTake()
    {
        var device = new MadeDevice(new ManagedAudioMixer(22_050)) { TakesTracks = false, Cost = new(5, TimeSpan.FromMilliseconds(23.2), TimeSpan.Zero, TimeSpan.Zero, 0, 0) };
        var (code, output, _) = Run(device);
        Assert.StartsWith("Voices: 15 of 15; track: not playing; ", output, StringComparison.Ordinal);
        Assert.DoesNotContain("completed", output, StringComparison.Ordinal);
        Assert.Equal(1, code);
    }

    [Fact]
    public void TheGamesDeviceIsOpenedByItsOptionsAndTheUnattendedRunsTellWhatItHasPlayed()
    {
        NativeSdl.Require();
        using var log = new GameLog();
        var device = CampaignComposition.OpenAudioDevice(UserOptions.Defaults.With("audioSampleRate", "44100").With("audioChunkSize", "4096"), log, silent: true);
        Assert.Equal((44_100, 4_096), Assert.IsType<Oxce.Platform.Sdl.SdlAudioDevice>(device) is var opened ? (opened.SampleRate, opened.BufferFrames) : default);
        using (var audio = new AudioService(() => device))
        {
            audio.Play("GEO.CAT", 4);
            Assert.StartsWith("SDL audio driver: dummy; sound cues: Muted 1; music asked for: none; music: none; empty music buffers: 0; callbacks: ", CampaignComposition.DescribeSounds(audio), StringComparison.Ordinal);
        }
        using var none = new AudioService(static () => null);
        none.PlayMusic("GMGEO");
        Assert.Equal("SDL audio driver: (none); sound cues: Muted 1; music asked for: GMGEO Muted; music: none; empty music buffers: 0", CampaignComposition.DescribeSounds(none));
    }

    private static (int Code, string Output, string Error) Run(IAudioDevice device, TimeSpan? callbackPatience = null)
    {
        using StringWriter output = new(), error = new();
        var code = AudioSmokeCommand.Play(device, new DiagnosticCollector(), TimeSpan.FromMilliseconds(200), output, error, callbackPatience);
        return (code, output.ToString(), error.ToString());
    }

    private sealed class MadeDevice(ManagedAudioMixer mixer) : IAudioDevice, IAudioOutput
    {
        public IAudioOutput Output => this;

        public bool TakesTracks { get; init; } = true;

        public bool Failed { get; init; }

        public AudioCallbackCost Cost { get; init; }

        public bool Disposed { get; private set; }

        public bool HasFailed => Failed;

        public AudioCallbackCost? CallbackCost => Cost;

        public bool IsAvailable => mixer.IsAvailable;

        public void SetBusGain(AudioBus bus, double gain) => mixer.SetBusGain(bus, gain);

        public bool IsBusPlaying(AudioBus bus) => mixer.IsBusPlaying(bus);

        public void StopBus(AudioBus bus) => mixer.StopBus(bus);

        public IAudioPlayback Play(PcmAudioClip clip, AudioPlaybackOptions options) => mixer.Play(clip, options);

        public IAudioPlayback PlayStream(StreamedAudio audio, AudioBus bus, bool originalSpeed = false) => TakesTracks ? mixer.PlayStream(audio, bus, originalSpeed) : NullAudioOutput.Instance.PlayStream(audio, bus);

        public void PauseAll() => mixer.PauseAll();

        public void ResumeAll() => mixer.ResumeAll();

        public void StopAll() => mixer.StopAll();

        public void Dispose()
        {
            Disposed = true;
            mixer.Dispose();
        }
    }
}
