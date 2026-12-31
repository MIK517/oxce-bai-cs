using Oxce.Engine.Audio;
using Xunit;

namespace Oxce.UnitTests.Engine;

public sealed class ManagedAudioMixerTests
{
    /// <summary>A track that is louder than its samples is limited after the volume, and before the other voices are added.</summary>
    [Fact]
    public void ALouderTrackIsLimitedAfterItsVolumeAndBeforeTheOthers()
    {
        using var mixer = new ManagedAudioMixer(8_000);
        mixer.SetBusGain(AudioBus.Music, 0.5);
        var audio = new StreamedAudio(new MadeAudioSource([10_000, 30_000, -30_000, -5_000]) { Louder = 4 });
        audio.Fill();
        mixer.PlayStream(audio, AudioBus.Music);
        mixer.Play(new PcmAudioClip(new short[] { -100, -100, 100, 100 }, 8_000, 1), new AudioPlaybackOptions(AudioBus.Effects));
        var output = new short[8];
        mixer.Mix(output);
        Assert.Equal(new short[] { 19_900, 19_900, 32_667, 32_667, -32_668, -32_668, -9_900, -9_900 }, output);
        audio.Stop();
    }

    /// <summary>
    /// 32,000 Hz are neither halved nor doubled for 22,050, so a sound or a track of a file gives a frame for each of the output's; at its own speed, or made as it plays, it is over sooner.
    /// </summary>
    [Fact]
    public void AFileIsHeardAtTheReferencesSpeedOnlyWhereItIsAskedForAndNothingIsSynthesized()
    {
        var samples = MadeAudioSource.Ramp(3_200);
        Assert.Equal((3_200, 3_200), (Clip(true), Track(true, synthesized: false)));
        Assert.Equal((2_205, 2_205, 2_205), (Clip(false), Track(false, synthesized: false), Track(true, synthesized: true)));

        int Clip(bool original)
        {
            using var mixer = new ManagedAudioMixer(22_050);
            using var playback = mixer.Play(new PcmAudioClip(samples, 32_000, 1), new AudioPlaybackOptions(AudioBus.Effects, OriginalSpeed: original));
            return Heard(mixer);
        }

        int Track(bool original, bool synthesized)
        {
            using var mixer = new ManagedAudioMixer(22_050);
            var audio = new StreamedAudio(new MadeAudioSource(samples, 32_000) { Synthesized = synthesized });
            while (audio.Fill())
            {
            }
            using var playback = mixer.PlayStream(audio, AudioBus.Music, original);
            var frames = Heard(mixer);
            audio.Stop();
            return frames;
        }

        static int Heard(ManagedAudioMixer mixer)
        {
            var output = new short[8_000];
            mixer.Mix(output);
            // No sample is a silent one.
            return output.Where(static (_, index) => index % 2 == 0).Count(static sample => sample != 0);
        }
    }

    [Theory]
    [InlineData(48_000, 22_050, 44_100)]
    [InlineData(44_100, 22_050, 44_100)]
    [InlineData(36_000, 22_050, 22_050)]
    [InlineData(22_050, 22_050, 22_050)]
    [InlineData(16_000, 22_050, 22_050)]
    [InlineData(8_000, 22_050, 11_025)]
    [InlineData(8_000, 48_000, 12_000)]
    // Half a frame is rounded up, and what is alike in hundreds is alike.
    [InlineData(5_500, 22_050, 5_513)]
    [InlineData(22_099, 22_050, 22_050)]
    [InlineData(1, 1, 1)]
    // More steps than SDL has room for.
    [InlineData(1, 22_050, 1)]
    [InlineData(384_000, 8_000, 256_000)]
    public void TheReferencesSpeedIsTheOutputsRateTimesAPowerOfTwo(int file, int output, int heard) => Assert.Equal(heard, OriginalSampleSpeed.RateOf(file, output));

    [Fact]
    public void MixAppliesBusVoiceAndLinearPanGains()
    {
        using var mixer = new ManagedAudioMixer(8_000);
        mixer.SetBusGain(AudioBus.Effects, 0.5);
        var loud = new PcmAudioClip(new short[] { 30_000 }, 8_000, 1);
        using var first = mixer.Play(loud, new AudioPlaybackOptions(AudioBus.Effects, Gain: 1, Pan: -0.5f));
        using var second = mixer.Play(loud, new AudioPlaybackOptions(AudioBus.Effects, Gain: 1, Pan: -0.5f));
        var output = new short[2];

        mixer.Mix(output);

        Assert.Equal(new short[] { 30_000, 15_000 }, output);
        Assert.False(first.IsPlaying);
        Assert.False(second.IsPlaying);
    }

    [Fact]
    public void MixSaturatesAccumulatedVoices()
    {
        using var mixer = new ManagedAudioMixer(sampleRate: 8_000);
        var clip = new PcmAudioClip(new short[] { 30_000 }, 8_000, 1);

        using var first = mixer.Play(clip, new AudioPlaybackOptions(AudioBus.Effects));
        using var second = mixer.Play(clip, new AudioPlaybackOptions(AudioBus.Effects));

        Span<short> output = stackalloc short[2];
        mixer.Mix(output);

        Assert.Equal([short.MaxValue, short.MaxValue], output.ToArray());
    }

    [Fact]
    public void MixUsesFixedPointRateConversionAndFiniteLoopCounts()
    {
        using var mixer = new ManagedAudioMixer(4);
        var clip = new PcmAudioClip(new short[] { 1_000, 2_000 }, 2, 1);
        using var playback = mixer.Play(clip, new AudioPlaybackOptions(AudioBus.Effects, LoopCount: 1));
        var output = new short[18];

        mixer.Mix(output);

        Assert.Equal(
            new short[]
            {
                1000, 1000, 1000, 1000, 2000, 2000, 2000, 2000,
                1000, 1000, 1000, 1000, 2000, 2000, 2000, 2000,
                0, 0,
            },
            output);
        Assert.False(playback.IsPlaying);
    }

    [Fact]
    public void PauseResumeStopAndPlaybackHandlesPreserveState()
    {
        using var mixer = new ManagedAudioMixer(8_000);
        var clip = new PcmAudioClip(new short[] { 100, 200 }, 8_000, 1);
        using var playback = mixer.Play(clip, new AudioPlaybackOptions(AudioBus.Ambient, LoopCount: -1));
        mixer.PauseAll();
        var paused = new short[4];

        mixer.Mix(paused);

        Assert.Equal(new short[4], paused);
        Assert.True(playback.IsPlaying);
        Assert.True(mixer.IsBusPlaying(AudioBus.Ambient));

        mixer.ResumeAll();
        mixer.Mix(paused);
        Assert.Equal(new short[] { 100, 100, 200, 200 }, paused);

        mixer.StopBus(AudioBus.Ambient);
        Assert.False(playback.IsPlaying);
        Assert.False(mixer.IsBusPlaying(AudioBus.Ambient));
    }

    [Fact]
    public void BusPoliciesReplaceReservedVoicesAndRejectExcessEffects()
    {
        using var mixer = new ManagedAudioMixer(8_000, maximumEffectVoices: 2);
        mixer.SetBusGain(AudioBus.UserInterface, 0);
        mixer.SetBusGain(AudioBus.Ambient, 0);
        var clip = new PcmAudioClip(new short[] { 100 }, 8_000, 1);
        using var effect1 = mixer.Play(clip, new AudioPlaybackOptions(AudioBus.Effects, LoopCount: -1));
        using var ambient1 = mixer.Play(clip, new AudioPlaybackOptions(AudioBus.Ambient, LoopCount: -1));
        using var ambient2 = mixer.Play(clip, new AudioPlaybackOptions(AudioBus.Ambient, LoopCount: -1));
        using var ui1 = mixer.Play(clip, new AudioPlaybackOptions(AudioBus.UserInterface, LoopCount: -1));
        using var ui2 = mixer.Play(clip, new AudioPlaybackOptions(AudioBus.UserInterface, LoopCount: -1));
        // Mix_GroupAvailable is -1 for the full group, so the third takes an effect's channel with its volume, and the fourth finds none.
        using var ui3 = mixer.Play(clip, new AudioPlaybackOptions(AudioBus.UserInterface, LoopCount: -1));
        using var ui4 = mixer.Play(clip, new AudioPlaybackOptions(AudioBus.UserInterface));
        using var effect2 = mixer.Play(clip, new AudioPlaybackOptions(AudioBus.Effects));

        Assert.True(effect1.IsPlaying);
        Assert.Equal((true, true, false, false), (effect1.Started, ui3.Started, ui4.Started, effect2.Started));
        Assert.False(effect2.IsPlaying);
        Assert.False(ambient1.IsPlaying);
        Assert.True(ambient2.IsPlaying);
        Assert.True(ui1.IsPlaying);
        Assert.True(ui2.IsPlaying);
        Assert.True(ui3.IsPlaying);
        var output = new short[2];
        mixer.Mix(output);
        Assert.Equal(new short[] { 200, 200 }, output);
    }

    [Fact]
    public void MixValidatesDestinationAndDisposedState()
    {
        var mixer = new ManagedAudioMixer(8_000);
        var clip = new PcmAudioClip(new short[] { 100 }, 8_000, 1);

        Assert.Throws<ArgumentException>(() => mixer.Mix(new short[1]));
        mixer.Dispose();
        Assert.False(mixer.IsAvailable);
        Assert.Throws<ObjectDisposedException>(
            () => mixer.Play(clip, new AudioPlaybackOptions(AudioBus.Effects)));
        var output = new short[] { 1, 1 };
        mixer.Mix(output);
        Assert.Equal(new short[] { 0, 0 }, output);
    }

    [Fact]
    public async Task ControlUpdatesAndCallbacksAlternateWithoutDeadlock()
    {
        const int iterations = 1_000;
        using var mixer = new ManagedAudioMixer(48_000, maximumEffectVoices: 32);
        var clip = new PcmAudioClip(new short[8_192], 48_000, 2);
        using var playback = mixer.Play(
            clip,
            new AudioPlaybackOptions(AudioBus.Effects, LoopCount: -1, Gain: 0.25f));
        // A deadlock is a hand-off that never comes, so the bound is per hand-off, not on the whole run: a thousand
        // strict thread switches take as long as the machine's load makes them (17 s at 99% CPU in a full verify).
        var token = TestContext.Current.CancellationToken;
        static void Await(SemaphoreSlim semaphore, CancellationToken token) =>
            Assert.True(semaphore.Wait(TimeSpan.FromSeconds(30), token), "A mixer hand-off stalled for 30 s: deadlock.");
        using var updateReady = new SemaphoreSlim(0);
        using var callbackComplete = new SemaphoreSlim(0);
        // The control and audio callback threads are dedicated threads, as in the engine, so each hand-off
        // depends only on the mixer and never on a free thread-pool thread under a parallel test run.
        var control = Task.Factory.StartNew(() =>
        {
            var gain = 0d;
            for (var index = 0; index < iterations; index++)
            {
                mixer.SetBusGain(AudioBus.Effects, gain);
                gain = gain == 0 ? 1 : 0;
                updateReady.Release();
                Await(callbackComplete, token);
            }

            return iterations;
        }, token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var callback = Task.Factory.StartNew(() =>
        {
            var output = new short[512];
            for (var index = 0; index < iterations; index++)
            {
                Await(updateReady, token);
                mixer.Mix(output);
                callbackComplete.Release();
            }

            return iterations;
        }, token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var completed = await Task.WhenAll(control, callback);

        Assert.Equal([iterations, iterations], completed);
        Assert.True(playback.IsPlaying);
    }
}
