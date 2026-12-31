using Oxce.Core.Diagnostics;
using Oxce.Engine.Audio;
using Oxce.Mods;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Resources;
using Oxce.UnitTests.Formats;
using Oxce.UnitTests.Resources;
using Xunit;
using static Oxce.UnitTests.Resources.SoundLibraryTests;

namespace Oxce.UnitTests.Engine;

/// <summary>The audio service (ADR 0057): <c>Sound.cpp</c>, <c>Game::initAudio</c> and <c>Game::setVolume</c> over a device that a test reads.</summary>
public sealed class AudioServiceTests : IDisposable
{
    private readonly SoundLibraryTests.Game _game = new("extraSounds: [{type: GEO.CAT, files: {4: song.wav, 5: late.wav}}]");
    private readonly List<RecordingAudioDevice> _devices = [];
    private readonly DiagnosticCollector _diagnostics = new();
    private readonly List<int> _asked = [];
    private readonly HeldLoads _loads = new();
    private AudioService? _audio;

    public AudioServiceTests()
    {
        // Sounds 0 to 3 of GEO.CAT, the last one silent; 1004 is of no known format; the battle has two and a WAV file's header without samples.
        _game.Write("SOUND/SAMPLE.CAT", Cat(Raw(40), Raw(41), Raw(42), [0, 0, 0]));
        _game.Write("SOUND/SAMPLE2.CAT", Cat(Raw(50), Raw(51), HeaderAlone()));
        _game.Write("song.wav", "OggS"u8.ToArray());
        _game.Write("late.wav", SoundFileCodecTests.Wave(77));
    }

    private RecordingAudioDevice Device => _devices[^1];

    public void Dispose()
    {
        _audio?.Dispose();
        _game.Dispose();
    }

    [Fact]
    public void ASoundIsLoadedBesideTheLoopAndStartsAtTheFirstUpdateAfterIt()
    {
        var audio = Open();
        audio.Play("GEO.CAT", 1, 90);
        audio.Play("GEO.CAT", 1);
        Assert.Empty(Device.Played);
        Assert.Equal([new AudioCue(AudioCueKind.Sound, "GEO.CAT", 1, AudioBus.Effects, 90, AudioCueOutcome.Loading), new AudioCue(AudioCueKind.Sound, "GEO.CAT", 1, AudioBus.Effects, 0, AudioCueOutcome.Loading)], audio.Cues);
        // One load for both, and an update before it is done starts neither.
        audio.Update();
        Assert.Empty(Device.Played);
        Assert.Equal((1, true), (_loads.Count, audio.IsLoading));
        _loads.Run();
        Assert.Empty(Device.Played);
        Settle();
        Assert.False(audio.IsLoading);
        Assert.Equal([((short)Ufo(41), new AudioPlaybackOptions(AudioBus.Effects, Pan: 1)), ((short)Ufo(41), new AudioPlaybackOptions(AudioBus.Effects))], Device.Played);
        Assert.Equal([AudioCueOutcome.Played, AudioCueOutcome.Played], Outcomes());
        // One that is there starts at once.
        audio.PlayInterface("GEO.CAT", 1);
        Assert.Equal(((short)Ufo(41), new AudioPlaybackOptions(AudioBus.UserInterface)), Device.Played[^1]);
        Assert.Equal(1, _library!.Telemetry.Loads);
    }

    [Fact]
    public void ASoundWithoutSamplesIsLoggedAndToldOnceAndAFullOutputDropsTheNextOne()
    {
        var audio = Open();
        for (var round = 0; round < 2; round++)
        {
            foreach (var index in new[] { 3, 4, 99 }) audio.Play("GEO.CAT", index);
            Settle();
        }
        audio.Play("NONE.CAT", 0);
        Settle();
        AudioCueOutcome[] three = [AudioCueOutcome.Silent, AudioCueOutcome.NotDecodable, AudioCueOutcome.Missing];
        Assert.Equal([.. three, .. three, AudioCueOutcome.Missing], Outcomes());
        Assert.Empty(Device.Played);
        Assert.Equal([ModDiagnosticCodes.MissingSound, ModDiagnosticCodes.MissingSound, ModDiagnosticCodes.UndecodableSound], _game.Diagnostics.Snapshot().Select(static item => item.Code).Order());

        Device.Full = true;
        audio.Play("GEO.CAT", 0);
        Settle();
        Assert.Equal(AudioCueOutcome.Dropped, Outcomes()[^1]);
    }

    [Fact]
    public void ACatEntryOfAWaveHeaderAloneIsSilent()
    {
        var audio = Open();
        audio.Play("BATTLE.CAT", 2);
        Settle();
        audio.Play("BATTLE.CAT", 2);
        Assert.Equal([AudioCueOutcome.Silent, AudioCueOutcome.Silent], Outcomes());
        Assert.Empty(Device.Played);
        // The library has it as a sound, only one of no length.
        var sound = _library!.Load("BATTLE.CAT", 2);
        Assert.Equal((SoundStatus.Ready, 0), (sound.Status, sound.Audio!.FrameCount));
    }

    [Fact]
    public void ACueWaitsForTheOnesBeforeItAlsoWhenTheirSoundIsReadyByThen()
    {
        var audio = Open();
        audio.Play("GEO.CAT", 99);
        // The update has passed the first cue when it asks for the second one's screen, and the first one's sound becomes ready.
        audio.Play("GEO.CAT", 0, wanted: () =>
        {
            _loads.Run();
            return true;
        });
        audio.Update();
        Assert.Equal([AudioCueOutcome.Loading, AudioCueOutcome.Played], Outcomes());
        audio.Play("GEO.CAT", 99);
        Assert.Equal([AudioCueOutcome.Loading, AudioCueOutcome.Played, AudioCueOutcome.Loading], Outcomes());
        audio.Update();
        Assert.Equal([AudioCueOutcome.Missing, AudioCueOutcome.Played, AudioCueOutcome.Missing], Outcomes());
    }

    [Fact]
    public void AStopLeavesNoReadSoundBehindThatWouldMakeALaterCueWait()
    {
        var audio = Open();
        audio.Play("GEO.CAT", 1);
        // As above: the first sound becomes ready when the update has passed its cue, so its load is kept for that cue. Then the cue is stopped.
        audio.Play("GEO.CAT", 0, wanted: () =>
        {
            _loads.Run();
            return true;
        });
        audio.Update();
        audio.StopSounds();
        audio.Update();
        audio.Play("GEO.CAT", 1);
        Assert.Equal([AudioCueOutcome.Dropped, AudioCueOutcome.Played, AudioCueOutcome.Played, AudioCueOutcome.Played], Outcomes());
    }

    [Fact]
    public async Task ASoundIsReadOnThePoolUnlessAnotherSchedulerIsGiven()
    {
        // The test waits without holding a thread of the pool.
        var read = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var playing = new ThreadLocal<bool>();
        _library = _game.Library();
        using var audio = new AudioService(static () => new RecordingAudioDevice());
        audio.SetContent(new SoundLibrary(_library.Sets, new Sink(_ => read.SetResult(playing.Value))), RuntimeInterfaceSounds.Default);
        playing.Value = true;
        audio.Play("GEO.CAT", 99);
        playing.Value = false;
        Assert.False(await read.Task);
    }

    [Fact]
    public void TheEndWaitsForLoadsAlsoOfContentThatIsGoneAndForOnesThatFail()
    {
        var audio = Open();
        var reads = 0;
        audio.SetContent(new SoundLibrary(_library!.Sets, new Sink(_ => throw new InvalidOperationException($"broken {++reads}"))), RuntimeInterfaceSounds.Default);
        audio.Play("GEO.CAT", 99);
        audio.DropContent();
        audio.Dispose();
        Assert.Equal(1, reads);
    }

    [Fact]
    public void ALoadThatFailsUnexpectedlyIsToldAndTheGameGoesOnWithoutTheSound()
    {
        var audio = Open();
        audio.SetContent(new SoundLibrary(_library!.Sets, new Sink(static _ => throw new InvalidOperationException("broken"))), RuntimeInterfaceSounds.Default);
        audio.Play("GEO.CAT", 99);
        audio.Play("GEO.CAT", 0);
        Settle();
        Assert.Equal([AudioCueOutcome.NotDecodable, AudioCueOutcome.Played], Outcomes());
        var told = Assert.Single(_diagnostics.Snapshot());
        Assert.Equal((AudioService.LoadFailedCode, "Sound 99 in GEO.CAT cannot be loaded: broken"), (told.Code, told.Message));
    }

    [Fact]
    public void ACueWhoseScreenIsGoneBeforeItsSoundIsReadyIsDroppedButAButtonsPressIsHeard()
    {
        var audio = Open(sounds: new RuntimeInterfaceSounds { ButtonPress = 0, WindowPopup = [1, 2, 5], UfoFire = 2 });
        var open = true;
        audio.Play("GEO.CAT", 5, wanted: () => open);
        audio.PlaySoundSample(() => open);
        audio.PlayButtonPress();
        audio.PlayWindowPopup(() => true);
        open = false;
        Settle();
        Assert.Equal([AudioCueOutcome.Dropped, AudioCueOutcome.Dropped, AudioCueOutcome.Played, AudioCueOutcome.Played], Outcomes());
        Assert.Equal([5, 2, 0, 2], audio.Cues.Select(static cue => cue.Index));
        Assert.Equal([AudioBus.Effects, AudioBus.Effects, AudioBus.UserInterface, AudioBus.UserInterface], audio.Cues.Select(static cue => cue.Bus!.Value));
        // One of the three, by the client's own numbers.
        Assert.Equal([3], _asked);
    }

    [Fact]
    public void AnInterfaceWithoutASoundAsksForNone()
    {
        var audio = Open(sounds: new RuntimeInterfaceSounds { ButtonPress = RuntimeInterfaceSounds.None, WindowPopup = [0, RuntimeInterfaceSounds.None, 0] });
        audio.PlayButtonPress();
        audio.PlayWindowPopup();
        Assert.Empty(audio.Cues);
    }

    [Fact]
    public void OneOfSeveralSoundsIsTheClientsOwnChoice()
    {
        var audio = Open(sounds: new RuntimeInterfaceSounds { DogfightStart = [1, 5] });
        audio.PlayOneOf("GEO.CAT", audio.Named.DogfightStart);
        audio.PlayOneOf("GEO.CAT", []);
        audio.PlayOneOf("GEO.CAT", [0, RuntimeInterfaceSounds.None]);
        audio.PlayOneOf("GEO.CAT", [0, 2], () => false);
        Settle();
        Assert.Equal([(5, AudioBus.Effects, AudioCueOutcome.Played), (2, AudioBus.Effects, AudioCueOutcome.Dropped)],
            audio.Cues.Select(static cue => (cue.Index, cue.Bus!.Value, cue.Outcome)));
        // An empty list asks for no number.
        Assert.Equal([2, 2, 2], _asked);
    }

    [Fact]
    public void WithoutADeviceTheSameCuesAreLoggedAndNothingIsLoadedOrToldOf()
    {
        var audio = Open(devices: 0);
        Assert.True(audio.Mute);
        audio.SetVolumes(1, 2, 3);
        audio.Play("GEO.CAT", 99, 45);
        audio.LoopAmbience("BATTLE.CAT", 0);
        audio.StopSounds();
        audio.Update();
        Assert.Equal(
        [
            new AudioCue(AudioCueKind.Sound, "GEO.CAT", 99, AudioBus.Effects, 45, AudioCueOutcome.Muted),
            new AudioCue(AudioCueKind.Loop, "BATTLE.CAT", 0, AudioBus.Ambient, 0, AudioCueOutcome.Muted),
            new AudioCue(AudioCueKind.Stop, "", 0, null, 0, AudioCueOutcome.Muted),
        ], audio.Cues);
        Assert.Equal(0, _library!.Telemetry.Misses);
        Assert.Empty(_game.Diagnostics.Snapshot());
        // Options::mute stays for the process.
        audio.Reopen();
        Assert.True(audio.Mute);
        Assert.Equal(1, _opened);
    }

    [Theory]
    // The mixer's whole steps of Game::volumeExponent: 84 of 128 is 48, 42 is 15.
    [InlineData(84, 42, 128, null, 48, 24, 15, 128)]
    [InlineData(84, 0, 42, 0.5, 48, 24, 0, 15)]
    [InlineData(1000, 128, 1000, 1.2, 128, 128, 128, 128)]
    [InlineData(42, 1000, 1, 1.2, 15, 18, 128, 0)]
    // Mix_Volume with a negative volume changes nothing, so the channel keeps the sounds'; one that is cut to 0 is silence.
    [InlineData(42, 42, 42, -1.0, 15, 15, 15, 15)]
    [InlineData(42, 42, 42, -0.05, 15, 0, 15, 15)]
    // A channel's half is cut to a whole step.
    [InlineData(42, 42, 42, null, 15, 7, 15, 15)]
    public void TheVolumesAreTheMixersStepsOfTheCurve(int sound, int music, int ui, double? ambient, int effects, int ambience, int track, int press)
    {
        var audio = Open();
        audio.SetVolumes(sound, music, ui);
        audio.AmbientVolume = ambient;
        (AudioBus, double)[] expected = [(AudioBus.Effects, effects), (AudioBus.UserInterface, press), (AudioBus.Ambient, ambience), (AudioBus.UnitResponse, effects), (AudioBus.Music, track)];
        Assert.Equal(expected, Steps());
        // backgroundMute, and the volumes as they were after it; one that changes meanwhile is heard only then.
        audio.SetBackground(true);
        Assert.All(Device.Gains.Values, static gain => Assert.Equal(0, gain));
        audio.SetVolumes(sound, music, ui);
        Assert.All(Device.Gains.Values, static gain => Assert.Equal(0, gain));
        audio.SetBackground(false);
        Assert.Equal(expected, Steps());
        // Game::setVolume leaves out a negative one.
        audio.SetVolumes(-1, -1, -1);
        Assert.Equal(expected, Steps());
    }

    /// <summary>The port's own part of what the reference gives the ambience: without steps, heard at once, and of nothing else.</summary>
    [Theory]
    // 84 of 128 is 48 of the mixer's steps, 42 is 15.
    [InlineData(84, 0.5, 100, 24)]
    [InlineData(84, 0.5, 30, 7.2)]
    [InlineData(84, 0.5, 0, 0)]
    [InlineData(84, 0.5, 101, 24)]
    [InlineData(84, 0.5, -1, 0)]
    // Where the reference leaves the channel the sounds' own volume.
    [InlineData(42, -1.0, 10, 1.5)]
    public void TheAmbienceHasItsPartOfItsVolume(int sound, double ambient, int percent, double steps)
    {
        var audio = Open();
        audio.AmbientVolume = ambient;
        audio.SetVolumes(sound, 128, 128);
        var before = Steps();
        audio.SetVolumes(sound, 128, 128, percent);
        Assert.Equal(before.Where(static bus => bus.Item1 != AudioBus.Ambient), Steps().Where(static bus => bus.Item1 != AudioBus.Ambient));
        Assert.Equal(steps, Steps().Single(static bus => bus.Item1 == AudioBus.Ambient).Item2, 9);
        // Another battle's surroundings have it too.
        audio.AmbientVolume = 1;
        Assert.Equal((sound == 84 ? 48 : 15) * Math.Clamp(percent, 0, 100) / 100.0, Steps().Single(static bus => bus.Item1 == AudioBus.Ambient).Item2, 9);
        audio.SetBackground(true);
        Assert.All(Device.Gains.Values, static gain => Assert.Equal(0, gain));
    }

    [Fact]
    public void TheLoopWaitsForItsChannelARandomAmbienceTakesItAndAResponseNeverInterruptsAnother()
    {
        var audio = Open();
        // The second loop finds the first one, though that is still being loaded.
        audio.LoopAmbience("BATTLE.CAT", 0);
        audio.LoopAmbience("BATTLE.CAT", 1);
        audio.PlayResponse("BATTLE.CAT", 0);
        audio.PlayResponse("BATTLE.CAT", 1);
        Settle();
        audio.LoopAmbience("BATTLE.CAT", 1);
        audio.PlayResponse("BATTLE.CAT", 1);
        Settle();
        Assert.Equal([AudioCueOutcome.Played, AudioCueOutcome.Dropped, AudioCueOutcome.Played, AudioCueOutcome.Dropped, AudioCueOutcome.Dropped, AudioCueOutcome.Dropped], Outcomes());
        Assert.Equal([((short)Ufo(50), new AudioPlaybackOptions(AudioBus.Ambient, LoopCount: -1)), ((short)Ufo(50), new AudioPlaybackOptions(AudioBus.UnitResponse))], Device.Played);

        audio.PlayAmbience("BATTLE.CAT", 1);
        Settle();
        Assert.Equal(((short)Ufo(51), new AudioPlaybackOptions(AudioBus.Ambient)), Device.Played[^1]);
        audio.StopAmbience();
        Assert.Equal([AudioBus.Ambient], Device.Stopped);
        audio.LoopAmbience("BATTLE.CAT", 0);
        Assert.Equal(AudioCueOutcome.Played, Outcomes()[^1]);

        // The last random one asked for is the one heard.
        audio.PlayAmbience("GEO.CAT", 0);
        audio.PlayAmbience("GEO.CAT", 1);
        Settle();
        Assert.Equal([AudioCueOutcome.Dropped, AudioCueOutcome.Played], Outcomes()[^2..]);
    }

    [Fact]
    public void AStopEndsEverySoundButTheMusicAlsoOnesThatAreStillLoaded()
    {
        var audio = Open();
        audio.Play("GEO.CAT", 0);
        audio.LoopAmbience("BATTLE.CAT", 0);
        audio.StopSounds();
        Settle();
        Assert.Empty(Device.Played);
        Assert.Equal([AudioBus.Effects, AudioBus.UserInterface, AudioBus.Ambient, AudioBus.UnitResponse], Device.Stopped);
        Assert.Equal([AudioCueOutcome.Dropped, AudioCueOutcome.Dropped, AudioCueOutcome.Played], Outcomes());

        // Only the ambience.
        audio.Play("GEO.CAT", 2);
        audio.LoopAmbience("BATTLE.CAT", 1);
        audio.StopAmbience();
        Settle();
        Assert.Equal([AudioCueOutcome.Played, AudioCueOutcome.Dropped, AudioCueOutcome.Played], Outcomes()[^3..]);
        Assert.Equal((AudioCueKind.Stop, AudioBus.Ambient), (audio.Cues[^1].Kind, audio.Cues[^1].Bus));
    }

    [Theory]
    // set_amplitudes of SDL_mixer: the far side's 255 less 255 * angle / 89, cut to a whole step.
    [InlineData(0, 0)]
    [InlineData(1, 2)]
    [InlineData(45, 128)]
    [InlineData(89, 255)]
    [InlineData(90, 255)]
    [InlineData(135, 127)]
    [InlineData(179, 0)]
    [InlineData(180, 0)]
    [InlineData(225, -128)]
    [InlineData(269, -255)]
    [InlineData(270, -255)]
    [InlineData(315, -127)]
    [InlineData(359, 0)]
    [InlineData(-90, -255)]
    [InlineData(450, 255)]
    public void AnAngleTakesFromTheOtherSideInTheMixersSteps(int angle, int steps)
    {
        var audio = Open();
        audio.Play("GEO.CAT", 0, angle);
        Settle();
        Assert.Equal(steps, Math.Round(Device.Played[^1].Options.Pan * 255));
        audio.Stereo = false;
        audio.Play("GEO.CAT", 0, angle);
        Assert.Equal(0, Device.Played[^1].Options.Pan);
        Assert.Equal(angle, audio.Cues[^1].Angle);
    }

    [Fact]
    public void AnotherDeviceTakesTheVolumesAndALostOneLeavesTheGameMute()
    {
        var audio = Open(devices: 2);
        audio.SetVolumes(42, 42, 42);
        audio.Reopen();
        Assert.Equal((2, true, false), (_devices.Count, _devices[0].Disposed, _devices[1].Disposed));
        Assert.Equal((AudioBus.Effects, 15), Steps()[0]);

        audio.Play("GEO.CAT", 0);
        Device.HasFailed = true;
        audio.Update();
        audio.Update();
        Assert.Equal((true, true), (audio.Mute, Device.Disposed));
        Assert.Equal(AudioService.DeviceLostCode, Assert.Single(_diagnostics.Snapshot()).Code);
        audio.Play("GEO.CAT", 1);
        Assert.Equal([AudioCueOutcome.Muted, AudioCueOutcome.Muted], Outcomes());
        audio.Reopen();
        Assert.Equal((true, 2), (audio.Mute, _opened));
    }

    [Fact]
    public void ADeviceThatDoesNotOpenAgainLeavesTheGameMute()
    {
        var audio = Open(devices: 1);
        audio.Reopen();
        Assert.Equal((true, true, 2), (audio.Mute, Device.Disposed, _opened));
    }

    [Fact]
    public void ContentThatIsGoneTakesItsWaitingCuesAlong()
    {
        var audio = Open();
        Assert.Equal(RuntimeSoundFormat.Version14, audio.SoundFormat);
        audio.Play("GEO.CAT", 0);
        audio.DropContent();
        audio.Play("GEO.CAT", 0);
        Settle();
        Assert.Equal([AudioCueOutcome.Dropped, AudioCueOutcome.Muted], Outcomes());
        Assert.Equal((RuntimeSoundFormat.Automatic, false), (audio.SoundFormat, audio.Mute));
        Assert.Empty(Device.Played);
    }

    [Fact]
    public void TheLogKeepsTheLastCues()
    {
        var audio = Open(logged: 3);
        for (var index = 0; index < 5; index++) audio.Play("GEO.CAT", 90 + index);
        Assert.Equal([92, 93, 94], audio.Cues.Select(static cue => cue.Index));
        Settle();
    }

    /// <summary>finishBattle, LoadGameState and AbandonGameState stop the loop of a battle that has one; a random ambience is heard to its end.</summary>
    [Fact]
    public void LeavingABattleStopsOnlyAnAmbienceThatIsRepeatedAndItsVolumeIsGone()
    {
        var audio = Open();
        audio.AmbientVolume = 0.7;
        audio.PlayAmbience("BATTLE.CAT", 0);
        Settle();
        audio.LeaveBattle();
        Assert.Equal((0, null), (Device.Stopped.Count, audio.AmbientVolume));

        audio.LoopAmbience("BATTLE.CAT", 0);
        audio.LeaveBattle();
        audio.LeaveBattle();
        Assert.Equal([AudioBus.Ambient], Device.Stopped);

        // What stopped it already leaves nothing to stop.
        audio.LoopAmbience("BATTLE.CAT", 0);
        audio.StopSounds();
        var stopped = Device.Stopped.Count;
        audio.LeaveBattle();
        audio.LoopAmbience("BATTLE.CAT", 0);
        audio.StopAmbience();
        audio.LeaveBattle();
        Assert.Equal(stopped + 1, Device.Stopped.Count);

        // The content's end is the battle's too.
        audio.AmbientVolume = 0.7;
        audio.DropContent();
        Assert.Null(audio.AmbientVolume);
    }

    /// <summary>What an unattended run tells of a battle: the cues from a moment on, though the log has dropped the oldest.</summary>
    [Fact]
    public void TheCuesAreToldFromAMomentOnAlsoWhenTheLogHasDroppedSome()
    {
        using var audio = new AudioService(static () => null, loggedCues: 3);
        audio.PlayMusic("BEFORE");
        audio.PlayMusic("BEFORE2");
        var since = audio.CuesLogged;
        audio.PlayAmbience("BATTLE.CAT", 1);
        audio.PlayAmbience("BATTLE.CAT", 2);
        Assert.Equal((2, 4, 3), (since, audio.CuesLogged, audio.Cues.Count));
        Assert.Contains("sound cues: Muted 2;", CampaignComposition.DescribeSounds(audio, since), StringComparison.Ordinal);
        Assert.Contains("sound cues: Muted 3;", CampaignComposition.DescribeSounds(audio), StringComparison.Ordinal);
        audio.PlayAmbience("BATTLE.CAT", 3);
        audio.PlayAmbience("BATTLE.CAT", 4);
        Assert.Contains("sound cues: Muted 3;", CampaignComposition.DescribeSounds(audio, since), StringComparison.Ordinal);
        Assert.Contains("sound cues: none;", CampaignComposition.DescribeSounds(audio, audio.CuesLogged), StringComparison.Ordinal);
    }

    private int _opened;
    private SoundLibrary? _library;

    /// <param name="devices">How many times a device can be opened.</param>
    /// <param name="sounds">The interface's sounds.</param>
    /// <param name="logged">How many cues are kept.</param>
    private AudioService Open(int devices = 1, RuntimeInterfaceSounds? sounds = null, int logged = AudioService.DefaultLoggedCues)
    {
        _audio = new AudioService(() =>
        {
            if (++_opened > devices) return null;
            _devices.Add(new RecordingAudioDevice());
            return Device;
        }, _diagnostics, count =>
        {
            _asked.Add(count);
            return 1;
        }, logged, _loads);
        _library = _game.Library();
        _audio.SetContent(_library, sounds ?? RuntimeInterfaceSounds.Default);
        return _audio;
    }

    /// <summary>An entry with an empty name and the 44 bytes of a WAV file of 8,000 Hz that has no samples.</summary>
    private static byte[] HeaderAlone()
    {
        var wave = new byte[44];
        "RIFF"u8.CopyTo(wave);
        wave[4] = 36;
        "WAVEfmt "u8.CopyTo(wave.AsSpan(8));
        (wave[16], wave[20], wave[22], wave[32], wave[34]) = (16, 1, 1, 1, 8);
        // 8,000 samples and as many bytes a second.
        (wave[24], wave[25], wave[28], wave[29]) = (0x40, 0x1F, 0x40, 0x1F);
        "data"u8.CopyTo(wave.AsSpan(36));
        return [0, .. wave];
    }

    private sealed class Sink(Action<DiagnosticEvent> report) : IDiagnosticSink
    {
        public void Report(DiagnosticEvent diagnostic) => report(diagnostic);
    }

    private AudioCueOutcome[] Outcomes() => [.. _audio!.Cues.Select(static cue => cue.Outcome)];

    private (AudioBus, double)[] Steps() => [.. Device.Gains.OrderBy(static gain => gain.Key).Select(static gain => (gain.Key, gain.Value * 128))];

    private void Settle() => Settle(_audio!, _loads);

    /// <summary>Runs the loads; after the next update no cue waits for its sound.</summary>
    internal static void Settle(AudioService audio, HeldLoads loads)
    {
        loads.Run();
        audio.Update();
        Assert.DoesNotContain(audio.Cues, static cue => cue.Outcome == AudioCueOutcome.Loading);
    }
}
