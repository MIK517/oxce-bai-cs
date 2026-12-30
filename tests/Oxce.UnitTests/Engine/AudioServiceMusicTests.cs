using Oxce.Core.Diagnostics;
using Oxce.Engine.Audio;
using Oxce.Formats.Audio;
using Oxce.UnitTests.Formats;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The music of the audio service (<c>Music.cpp</c>). The test runs the openings and decodes itself.</summary>
public sealed class AudioServiceMusicTests : IDisposable
{
    private readonly List<RecordingAudioDevice> _devices = [];
    private readonly DiagnosticCollector _diagnostics = new();
    private readonly HeldLoads _loads = new();
    private readonly List<StreamedAudio> _decoding = [];
    private readonly AudioService _audio;
    private int _available = 2;

    public AudioServiceMusicTests() => _audio = new AudioService(() =>
    {
        if (_available-- == 0) return null;
        _devices.Add(new RecordingAudioDevice());
        return _devices[^1];
    }, _diagnostics, loads: _loads, decode: _decoding.Add);

    private RecordingAudioDevice Device => _devices[^1];

    public void Dispose() => _audio.Dispose();

    [Fact]
    public void ATrackIsOpenedBesideTheLoopAndTakesThePlaceOfTheOneThatPlays()
    {
        var (first, second) = (Source(), Source());
        _audio.PlayMusic("GMGEO1", () => first);
        _audio.Update();
        Assert.Equal((0, 0, AudioCueOutcome.Loading, false), (Device.Streams.Count, first.Reads, _audio.Cues[^1].Outcome, _audio.IsMusicPlaying));
        Settle();
        Assert.Equal(new AudioCue(AudioCueKind.LoopedTrack, "GMGEO1", 0, AudioBus.Music, 0, AudioCueOutcome.Played), Assert.Single(_audio.Cues));
        var playing = Assert.Single(Device.Streams);
        // The first piece is there before the voice is.
        Assert.Equal((AudioBus.Music, true, true), (playing.Bus, playing.Audio.DecodedFrames != 0, _audio.IsMusicPlaying));
        Assert.Same(playing.Audio, Assert.Single(_decoding));

        _audio.PlayMusic("GMSTORY", () => second, loop: false);
        _audio.Update();
        Assert.Empty(playing.Done);
        Settle();
        Assert.Equal(["halted"], playing.Done);
        Assert.Equal((1, 0, 2, true), (first.Closed, second.Closed, Device.Streams.Count, _audio.IsMusicPlaying));
        Assert.Equal((AudioCueKind.Track, AudioCueOutcome.Played), (_audio.Cues[^1].Kind, _audio.Cues[^1].Outcome));
        // One is repeated for ever, the other never.
        Assert.Equal((StreamedAudio.PieceFrames, 100L), (playing.Audio.DecodedFrames, Device.Streams[1].Audio.DecodedFrames));

        // It ends by itself.
        Device.End(AudioBus.Music);
        _audio.Update();
        Assert.Equal((false, 1), (_audio.IsMusicPlaying, second.Closed));
        // Nothing is kept of a track whose file is closed.
        Assert.Equal(0, _audio.EndingTracks);
        Assert.Empty(_diagnostics.Snapshot());
    }

    [Fact]
    public void ATrackThatCannotBeOpenedLeavesTheOneThatPlays()
    {
        var (playing, damaged, wrong, empty) = (Source(), new MadeAudioSource([1], 8_000) { FailAt = 0 }, new MadeAudioSource([1], 0), new MadeAudioSource([]));
        _audio.PlayMusic("GMGEO", () => playing);
        Settle();
        foreach (var open in new Func<PcmAudioSource?>[] { () => null, () => throw new FileNotFoundException("no file"), () => damaged, () => wrong, () => empty })
        {
            _audio.PlayMusic("GMTACTIC", open);
            Settle();
        }
        Assert.Equal([AudioCueOutcome.Played, AudioCueOutcome.Missing, AudioCueOutcome.NotDecodable, AudioCueOutcome.NotDecodable, AudioCueOutcome.NotDecodable, AudioCueOutcome.Silent], Outcomes());
        Assert.Equal((1, 1, 1, 0), (damaged.Closed, wrong.Closed, empty.Closed, playing.Closed));
        Assert.Empty(Assert.Single(Device.Streams).Done);
        var told = _diagnostics.Snapshot();
        Assert.All(told, static item => Assert.Equal(AudioService.TrackFailedCode, item.Code));
        Assert.Equal(["Music track GMTACTIC cannot be played: no file", "Music track GMTACTIC cannot be played: damaged"], told.Take(2).Select(static item => item.Message));
        Assert.Equal(3, told.Count);
    }

    [Fact]
    public void OnlyTheLastTrackAskedForIsPlayedAndTheOthersAreClosed()
    {
        var (first, second) = (Source(), Source());
        _audio.PlayMusic("GMGEO", () => first);
        _audio.PlayMusic("GMINTER", () => throw new InvalidDataException("nobody waits for it"));
        _audio.PlayMusic("GMTACTIC", () => second);
        Settle();
        Assert.Equal([AudioCueOutcome.Dropped, AudioCueOutcome.Dropped, AudioCueOutcome.Played], Outcomes());
        Assert.Equal((1, 0, 1), (first.Closed, second.Closed, Device.Streams.Count));
        Assert.Empty(_diagnostics.Snapshot());
    }

    [Fact]
    public void AStopOfTheMusicLeavesTheSoundsAndTheOtherWayRound()
    {
        var (playing, waiting) = (Source(), Source());
        _audio.PlayMusic("GMGEO", () => playing);
        Settle();
        _audio.StopSounds();
        Assert.Equal((true, 0), (_audio.IsMusicPlaying, playing.Closed));
        Device.Stopped.Clear();

        _audio.PlayMusic("GMINTER", () => waiting);
        _audio.StopMusic();
        Settle();
        Assert.Equal((false, 1, 1), (_audio.IsMusicPlaying, playing.Closed, waiting.Closed));
        Assert.Empty(Device.Stopped);
        Assert.Equal([AudioCueOutcome.Played, AudioCueOutcome.Played, AudioCueOutcome.Dropped, AudioCueOutcome.Played], Outcomes());
        Assert.Equal((AudioCueKind.Stop, AudioBus.Music), (_audio.Cues[^1].Kind, _audio.Cues[^1].Bus));
    }

    [Fact]
    public void AStopAtTheDecodersThreadDoesNotTakeTheFileFromIt()
    {
        using var reading = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        var decoder = 0;
        // Longer than the piece that is decoded when it is opened.
        var source = new MadeAudioSource(MadeAudioSource.Ramp(StreamedAudio.PieceFrames + 100));
        var audio = new AudioService(static () => new RecordingAudioDevice(), loads: _loads);
        try
        {
            audio.PlayMusic("GMGEO", () => source);
            _loads.Run();
            source.Reading = () =>
            {
                decoder = Environment.CurrentManagedThreadId;
                reading.Set();
                WithinLimit.Wait(goOn, "The test did not go on.");
            };
            // The service's own thread decodes from here on.
            audio.Update();
            WithinLimit.Wait(reading, "The service's thread did not read.");
            audio.StopMusic();
            audio.Update();
            Assert.Equal((0, 1), (source.Closed, audio.EndingTracks));
        }
        finally
        {
            goOn.Set();
            // It waits for the decoder.
            WithinLimit.Run(audio.Dispose, "The service did not end.");
        }
        Assert.Equal((1, decoder), (source.Closed, source.ClosedBy));
        Assert.NotEqual(Environment.CurrentManagedThreadId, decoder);
    }

    [Fact]
    public void ATrackIsPausedAndResumed()
    {
        _audio.PauseMusic();
        _audio.PlayMusic("GMGEO", Source);
        Settle();
        _audio.PauseMusic();
        _audio.ResumeMusic();
        Assert.Equal(["paused", "resumed"], Assert.Single(Device.Streams).Done);
        Assert.True(_audio.IsMusicPlaying);
    }

    [Fact]
    public void ATrackThatIsBeingOpenedIsPausedAndResumedTooButNotTheNextOne()
    {
        _audio.PlayMusic("GMGEO", Source);
        _audio.PauseMusic();
        Settle();
        Assert.Equal(["paused"], Device.Streams[0].Done);
        _audio.PlayMusic("GMINTER", Source);
        Settle();
        Assert.Empty(Device.Streams[1].Done);
        _audio.PlayMusic("GMTACTIC", Source);
        _audio.PauseMusic();
        _audio.ResumeMusic();
        Settle();
        Assert.Empty(Device.Streams[2].Done);
    }

    [Fact]
    public void ADamagedTrackThatIsStoppedBeforeTheDamageIsHeardIsToldOfToo()
    {
        var source = new MadeAudioSource(MadeAudioSource.Ramp(3 * StreamedAudio.PieceFrames)) { FailAt = StreamedAudio.PieceFrames + 1 };
        _audio.PlayMusic("GMGEO", () => source);
        Settle();
        Assert.False(_decoding[0].Fill());
        _audio.StopMusic();
        _audio.Update();
        Assert.Equal("Music track GMGEO stopped: damaged", Assert.Single(_diagnostics.Snapshot()).Message);
    }

    [Fact]
    public void ATrackThatIsDamagedFurtherOnIsToldOnceWhenItIsOver()
    {
        var source = new MadeAudioSource(MadeAudioSource.Ramp(3 * StreamedAudio.PieceFrames)) { FailAt = StreamedAudio.PieceFrames + 1 };
        _audio.PlayMusic("GMGEO", () => source);
        Settle();
        Assert.False(_decoding[0].Fill());
        _audio.Update();
        // What was decoded before is still heard.
        Assert.Empty(_diagnostics.Snapshot());
        Device.End(AudioBus.Music);
        _audio.Update();
        _audio.Update();
        Assert.Equal((AudioService.TrackFailedCode, "Music track GMGEO stopped: damaged"), Assert.Single(_diagnostics.Snapshot().Select(static item => (item.Code, item.Message))));
        Assert.Equal((AudioCueOutcome.Played, 1), (_audio.Cues[^1].Outcome, source.Closed));
    }

    [Fact]
    public void ARestartEndsTheMusicAndALostDeviceTooAndAMuteGameOpensNone()
    {
        var sources = new[] { Source(), Source(), Source(), Source() };
        _audio.PlayMusic("GMGEO", () => sources[0]);
        Settle();
        _audio.PlayMusic("GMINTER", () => sources[1]);
        _audio.Reopen();
        Settle();
        Assert.Equal((1, 1, false, 2), (sources[0].Closed, sources[1].Closed, _audio.IsMusicPlaying, _devices.Count));
        Assert.Empty(Device.Streams);

        _audio.PlayMusic("GMGEO", () => sources[2]);
        Settle();
        _audio.PlayMusic("GMINTER", () => sources[3]);
        Device.HasFailed = true;
        Settle();
        Assert.Equal((1, 1, false, true), (sources[2].Closed, sources[3].Closed, _audio.IsMusicPlaying, _audio.Mute));
        _audio.PlayMusic("GMLOSE", () => throw new InvalidOperationException("opened"));
        _audio.StopMusic();
        Assert.Equal(0, _loads.Count);
        Assert.Equal([AudioCueOutcome.Played, AudioCueOutcome.Dropped, AudioCueOutcome.Played, AudioCueOutcome.Muted, AudioCueOutcome.Muted, AudioCueOutcome.Muted], Outcomes());
    }

    [Fact]
    public void ContentThatIsGoneTakesTheOpeningTrackAlongButNotTheOneThatPlays()
    {
        var (playing, waiting) = (Source(), Source());
        _audio.PlayMusic("GMGEO", () => playing);
        Settle();
        _audio.PlayMusic("GMINTER", () => waiting);
        _audio.DropContent();
        Settle();
        Assert.Equal((true, 0, 1, AudioCueOutcome.Dropped), (_audio.IsMusicPlaying, playing.Closed, waiting.Closed, Outcomes()[^1]));
    }

    [Fact]
    public void TheEndClosesEveryTrackAlsoOneThatIsStillBeingOpened()
    {
        var (playing, waiting) = (Source(), Source());
        _audio.PlayMusic("GMGEO", () => playing);
        Settle();
        _audio.PlayMusic("GMINTER", () => waiting);
        _audio.Dispose();
        Assert.Equal((1, 1), (playing.Closed, waiting.Closed));
    }

    [Fact]
    public void ATrackWithoutAFreeVoiceIsClosed()
    {
        var source = Source();
        Device.Full = true;
        _audio.PlayMusic("GMGEO", () => source);
        Settle();
        Assert.Equal((AudioCueOutcome.Dropped, 1, false), (Outcomes()[^1], source.Closed, _audio.IsMusicPlaying));
        Assert.Empty(_decoding);
    }

    [Fact]
    public void AWaveFileIsHeardThroughTheMixerAndItsEmptyBuffersAreCountedOverTheTracks()
    {
        using var mixer = new ManagedAudioMixer(22_050);
        using var audio = new AudioService(() => new MixerDevice(mixer), loads: _loads, decode: _decoding.Add);
        audio.SetVolumes(128, 128, 128);
        // Longer than a piece, and nobody decodes the second one.
        var samples = MadeAudioSource.Ramp(StreamedAudio.PieceFrames + 5);
        for (var track = 1; track <= 2; track++)
        {
            audio.PlayMusic("GMGEO", () => SoundFileCodec.OpenStream(() => new MemoryStream(SoundFileCodecTests.Wave(samples))));
            _loads.Run();
            audio.Update();
            var buffer = new short[2 * (StreamedAudio.PieceFrames + 1)];
            mixer.Mix(buffer);
            Assert.Equal(samples.Take(StreamedAudio.PieceFrames).Append((short)0), buffer.Where(static (_, index) => index % 2 == 0));
            Assert.Equal(track, audio.EmptyMusicBuffers);
        }
        audio.StopMusic();
        Assert.Equal((2, false), (audio.EmptyMusicBuffers, mixer.IsBusPlaying(AudioBus.Music)));
    }

    /// <summary>AdLib has the option's curve as it is, where the mixer has whole steps for the files.</summary>
    [Fact]
    public void ATrackWithItsOwnVolumeFollowsTheCurveUntilAnotherTrackPlays()
    {
        _audio.SetVolumes(128, 40, 128);
        var steps = AudioVolumeCurve.ToLegacyMixerVolume(40) / 128.0;
        Assert.NotEqual(steps, AudioVolumeCurve.ToGain(40));
        _audio.PlayMusic("GMGEO", () => Own());
        Settle();
        Assert.Equal(AudioVolumeCurve.ToGain(40), Device.Gains[AudioBus.Music]);
        _audio.SetVolumes(128, 50, 128);
        Assert.Equal(AudioVolumeCurve.ToGain(50), Device.Gains[AudioBus.Music]);
        // The whole loudness, and no more, which the mixer would refuse in the middle of the game.
        _audio.SetVolumes(128, 128, 128);
        Assert.Equal(1, Device.Gains[AudioBus.Music]);
        _audio.SetVolumes(128, 50, 128);
        _audio.PlayMusic("GMINTER", () => Source());
        Settle();
        Assert.Equal(AudioVolumeCurve.ToLegacyMixerVolume(50) / 128.0, Device.Gains[AudioBus.Music]);
        // A file is heard from its own place whatever the volume is.
        _audio.SetVolumes(128, 0, 128);
        _audio.SetBackground(true);
        Assert.Empty(Device.Streams[1].Done);
        _audio.ResumeMusic();
        Assert.Equal(["resumed"], Device.Streams[1].Done);
    }

    /// <summary><c>AdlibMusic::player</c>: the volume of 4 is no whole step of the mixer yet, and that of 5 is one.</summary>
    [Fact]
    public void ATrackWithItsOwnVolumeStandsStillWhileItIsNotHeard()
    {
        _audio.SetVolumes(128, 4, 128);
        _audio.PlayMusic("GMGEO", () => Own());
        Settle();
        var done = Assert.Single(Device.Streams).Done;
        Assert.Equal(("paused", 0.0, true), (done[^1], Device.Gains[AudioBus.Music], _audio.IsMusicPlaying));
        _audio.SetVolumes(128, 5, 128);
        Assert.Equal(("resumed", AudioVolumeCurve.ToGain(5)), (done[^1], Device.Gains[AudioBus.Music]));
        _audio.SetBackground(true);
        Assert.Equal(("paused", 0.0), (done[^1], Device.Gains[AudioBus.Music]));
        // Neither the volume nor a pause lets it go on for the other.
        _audio.ResumeMusic();
        Assert.Equal("paused", done[^1]);
        _audio.PauseMusic();
        _audio.SetBackground(false);
        Assert.Equal("paused", done[^1]);
        _audio.ResumeMusic();
        Assert.Equal("resumed", done[^1]);

        // The next track does not take the pause over.
        _audio.PauseMusic();
        _audio.PlayMusic("GMINTER", () => Own());
        Settle();
        Assert.Equal("resumed", Device.Streams[1].Done[^1]);
    }

    private static MadeAudioSource Own() => new(MadeAudioSource.Ramp(100)) { OwnVolume = true };

    private static MadeAudioSource Source() => new(MadeAudioSource.Ramp(100));

    private AudioCueOutcome[] Outcomes() => [.. _audio.Cues.Select(static cue => cue.Outcome)];

    private void Settle()
    {
        _loads.Run();
        _audio.Update();
    }

    private sealed class MixerDevice(ManagedAudioMixer mixer) : IAudioDevice
    {
        public IAudioOutput Output => mixer;

        public bool HasFailed => false;

        public void Dispose()
        {
        }
    }
}
