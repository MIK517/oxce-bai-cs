using Oxce.Core.Diagnostics;
using Oxce.Engine.Audio;
using Oxce.Mods;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.UnitTests.Formats;
using Oxce.UnitTests.Resources;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The music that is asked for by name (<c>Mod::playMusic</c>), over a content of its own.</summary>
public sealed class AudioServiceNamedMusicTests : IDisposable
{
    private const string Rules = "musics:\n  - type: GMGEO1\n  - type: GMGEO2\n  - type: GMINTER\n  - type: GMSTORY\n  - type: GMWIN\n  - type: GMLOSE\n  - type: GMBAD\n";

    private readonly SoundLibraryTests.Game _game = new(Rules);
    private readonly DiagnosticCollector _diagnostics = new();
    private readonly HeldLoads _loads = new();
    private readonly List<RecordingAudioDevice> _devices = [];
    private readonly AudioService _audio;
    private int _choice;

    public AudioServiceNamedMusicTests() => _audio = new AudioService(() =>
    {
        _devices.Add(new RecordingAudioDevice());
        return _devices[^1];
    }, _diagnostics, random: count => Math.Min(_choice, count - 1), loads: _loads, decode: static _ => { });

    public void Dispose()
    {
        _audio.Dispose();
        _game.Dispose();
    }

    [Fact]
    public void ANameThatPlaysAlreadyIsNotPlayedAgainUntilAnotherOneIsAskedFor()
    {
        Give("gmgeo1", "gmgeo2", "gminter");
        _choice = 1;
        _audio.PlayMusic("GMGEO");
        _audio.PlayMusic("GMGEO");
        Assert.Null(Assert.Single(_audio.Cues).Track);
        Settle();
        _audio.PlayMusic("GMGEO", 1);
        Assert.Equal(new AudioCue(AudioCueKind.LoopedTrack, "GMGEO", 0, AudioBus.Music, 0, AudioCueOutcome.Played, "GMGEO2"), Assert.Single(_audio.Cues));
        Assert.Equal(("GMGEO2", RuntimeMusicFormat.Wave), (_audio.CurrentTrack, _audio.MusicFormat));

        // Music::stop does not touch the name, so the same music stays silent.
        _audio.StopMusic();
        _audio.PlayMusic("GMGEO");
        Settle();
        Assert.Equal((2, false, null), (_audio.Cues.Count, _audio.IsMusicPlaying, _audio.MusicFormat));

        Play("GMINTER");
        _choice = 0;
        Play("GMGEO");
        Assert.Equal(["GMGEO2", null, "GMINTER", "GMGEO1"], _audio.Cues.Select(static cue => cue.Track));
        Play("GMINTER");
        _audio.PlayMusic("GMGEO", 2);
        Settle();
        Assert.Equal("GMGEO2", _audio.CurrentTrack);
        Assert.Empty(_diagnostics.Snapshot());
    }

    [Theory]
    [InlineData("GMSTORY", false, AudioCueKind.Track)]
    [InlineData("GMWIN", false, AudioCueKind.Track)]
    [InlineData("GMLOSE", false, AudioCueKind.Track)]
    // The name that is asked for counts, not the track.
    [InlineData("GMSTOR", false, AudioCueKind.LoopedTrack)]
    [InlineData("GMGEO", false, AudioCueKind.LoopedTrack)]
    [InlineData("GMSTORY", true, AudioCueKind.LoopedTrack)]
    [InlineData("GMLOSE", true, AudioCueKind.LoopedTrack)]
    public void TheStorysTheVictorysAndTheDefeatsMusicIsPlayedOnceUnlessTheOptionRepeatsIt(string name, bool always, AudioCueKind kind)
    {
        Give("gmgeo1", "gmstory", "gmwin", "gmlose");
        _audio.MusicAlwaysLoops = always;
        Play(name);
        Assert.Equal((kind, AudioCueOutcome.Played), (_audio.Cues[0].Kind, _audio.Cues[0].Outcome));
        // A track of three frames that is repeated fills the first piece.
        Assert.Equal(kind == AudioCueKind.LoopedTrack ? StreamedAudio.PieceFrames : 3, _devices[0].Streams[0].Audio.DecodedFrames);
    }

    /// <summary>SelectMusicTrackState: the track loops whatever its name is, and the name that was asked for stays.</summary>
    [Fact]
    public void AChosenTrackIsRepeatedAndStaysUntilAnotherNameIsAskedFor()
    {
        _game.Write("SOUND/gmbad.ogg", "no sound"u8.ToArray());
        Give("gmstory", "gmgeo2", "gmgeo1");
        Assert.Equal(["GMBAD", "GMGEO1", "GMGEO2", "GMSTORY"], _audio.Tracks);
        Play("GMGEO");
        Assert.Equal("GMGEO1", _audio.CurrentTrack);
        _audio.PlayTrack("GMSTORY");
        Settle();
        Assert.Equal(new AudioCue(AudioCueKind.LoopedTrack, "GMSTORY", 0, AudioBus.Music, 0, AudioCueOutcome.Played, "GMSTORY"), _audio.Cues[^1]);
        Assert.Equal(("GMSTORY", StreamedAudio.PieceFrames), (_audio.CurrentTrack, _devices[0].Streams[^1].Audio.DecodedFrames));
        Play("GMGEO");
        Assert.Equal(2, _audio.Cues.Count);
        // The same one begins again.
        _audio.PlayTrack("GMSTORY");
        Settle();
        Assert.Equal(3, _devices[0].Streams.Count);
        // One that cannot be opened leaves what plays.
        _audio.PlayTrack("GMBAD");
        Settle();
        Assert.Equal((AudioCueOutcome.NotDecodable, "GMSTORY", true), (_audio.Cues[^1].Outcome, _audio.CurrentTrack, _audio.IsMusicPlaying));
        Play("GMSTORY");
        Assert.Equal((AudioCueKind.Track, "GMSTORY"), (_audio.Cues[^1].Kind, _audio.CurrentTrack));

        using var mute = new AudioService(static () => null);
        mute.PlayTrack("GMSTORY");
        Assert.Equal((AudioCueOutcome.Muted, "", 0), (Assert.Single(mute.Cues).Outcome, mute.CurrentTrack, mute.Tracks.Count));
    }

    /// <summary>A name that was still being opened when the player chose a damaged track has never been played, so it may be asked for again.</summary>
    [Fact]
    public void ADamagedChoiceInPlaceOfANameThatIsStillOpenedDoesNotSilenceThatName()
    {
        _game.Write("SOUND/gmbad.ogg", "no sound"u8.ToArray());
        Give("gmgeo1", "gminter");
        _audio.PlayMusic("GMGEO");
        // The second choice takes the place of the first one, and so of the name too.
        _audio.PlayTrack("GMBAD");
        _audio.PlayTrack("GMBAD");
        Settle();
        Assert.Equal([AudioCueOutcome.Dropped, AudioCueOutcome.Dropped, AudioCueOutcome.NotDecodable], _audio.Cues.Select(static cue => cue.Outcome));
        Assert.False(_audio.IsMusicPlaying);
        Play("GMGEO");
        Assert.Equal((AudioCueOutcome.Played, "GMGEO1", true), (_audio.Cues[^1].Outcome, _audio.CurrentTrack, _audio.IsMusicPlaying));

        // But one that was played and stopped stays silent, as without the choice.
        _audio.PlayMusic("GMINTER");
        Settle();
        _audio.StopMusic();
        _audio.PlayTrack("GMBAD");
        Settle();
        Play("GMINTER");
        Assert.Equal((AudioCueOutcome.NotDecodable, false), (_audio.Cues[^1].Outcome, _audio.IsMusicPlaying));
    }

    /// <summary>The name before is over once a choice opens in place of a name that is still being opened, so a later damaged name goes back to that one.</summary>
    [Fact]
    public void AChoiceThatOpensInPlaceOfANameThatIsStillOpenedLeavesThatNameAsTheLastOne()
    {
        _game.Write("SOUND/gmbad.ogg", "no sound"u8.ToArray());
        Give("gmgeo1", "gminter", "gmstory");
        Play("GMINTER");
        _audio.PlayMusic("GMGEO");
        _audio.PlayTrack("GMSTORY");
        Settle();
        Play("GMBAD");
        Assert.Equal((AudioCueOutcome.NotDecodable, "GMSTORY", 4), (_audio.Cues[^1].Outcome, _audio.CurrentTrack, _audio.Cues.Count));
        // Asking for the last name does not end the choice, asking for the one before it does.
        Play("GMGEO");
        Assert.Equal(("GMSTORY", 4), (_audio.CurrentTrack, _audio.Cues.Count));
        Play("GMINTER");
        Assert.Equal((AudioCueOutcome.Played, "GMINTER"), (_audio.Cues[^1].Outcome, _audio.CurrentTrack));

        // A caller's own track that is not there takes no name's place.
        _audio.PlayMusic("GMGEO");
        _audio.PlayMusic("INTRO", static () => null);
        Settle();
        Assert.Equal((AudioCueOutcome.Missing, "GMINTER"), (_audio.Cues[^1].Outcome, _audio.CurrentTrack));
        Play("GMGEO");
        Assert.Equal((AudioCueOutcome.Played, "GMGEO1"), (_audio.Cues[^1].Outcome, _audio.CurrentTrack));
    }

    /// <summary>A lack of memory in a track's first piece does not mark its file as damaged, as anything else does.</summary>
    [Fact]
    public void ALackOfMemoryInTheFirstPieceLeavesTheTrackThere()
    {
        _game.Write("SOUND/gmgeo1.wav", SoundFileCodecTests.Wave(1, 2, 3));
        var library = MusicLibraryTests.Library(_game);
        var starved = new MadeAudioSource([1]) { FailAt = 0, FailWith = new InsufficientMemoryException() };
        Assert.Throws<InsufficientMemoryException>(() => Begin(starved));
        Assert.Equal((1, "GMGEO1"), (starved.Closed, Assert.Single(library.Tracks)));
        Assert.Empty(_game.Diagnostics.Snapshot());
        Assert.Null(Begin(new MadeAudioSource([1]) { FailAt = 0 }));
        Assert.Empty(library.Tracks);
        Assert.Equal(ModDiagnosticCodes.UndecodableMusic, Assert.Single(_game.Diagnostics.Snapshot()).Code);

        object? Begin(MadeAudioSource made) => library.Open("GMGEO1", source =>
        {
            source.Dispose();
            return AudioService.Prepare(made, loop: false, "GMGEO1");
        });
    }

    [Fact]
    public void ANameWithoutATrackChangesNothingAndIsToldOnce()
    {
        Give("gmgeo1", "gminter");
        Play("GMGEO");
        _audio.PlayMusic("GMINTER");
        _audio.PlayMusic("GMTACTIC");
        _audio.PlayMusic("GMTACTIC");
        _audio.PlayMusic("GMGEO", 7);
        Settle();
        Assert.Equal([AudioCueOutcome.Played, AudioCueOutcome.Played, AudioCueOutcome.Missing, AudioCueOutcome.Missing, AudioCueOutcome.Missing], _audio.Cues.Select(static cue => cue.Outcome));
        Assert.Equal("GMINTER", _audio.CurrentTrack);
        var told = _game.Diagnostics.Snapshot();
        Assert.All(told, static item => Assert.Equal(ModDiagnosticCodes.MissingMusic, item.Code));
        Assert.Equal(["Music GMTACTIC has", "Music GMGEO7 has"], told.Select(static item => string.Join(' ', item.Message.Split(' ').Take(3))));
    }

    [Fact]
    public void WhenATrackCannotBeOpenedAnotherOneIsDrawnAndWithoutAnyTheOldMusicStays()
    {
        _game.Write("SOUND/gmbad.ogg", "no sound"u8.ToArray());
        _game.Write("SOUND/gmgeo1.ogg", "no sound"u8.ToArray());
        Give("gmgeo2", "gminter");
        Play("GMGEO");
        Assert.Equal(("GMGEO2", AudioCueOutcome.Played), (_audio.Cues[^1].Track, _audio.Cues[^1].Outcome));
        Play("GMBAD");
        Assert.Equal((AudioCueOutcome.NotDecodable, true, "GMGEO2"), (_audio.Cues[^1].Outcome, _audio.IsMusicPlaying, _audio.CurrentTrack));
        // The failed name was never asked for: the music that is heard is still the last one.
        Play("GMGEO");
        Assert.Equal(2, _audio.Cues.Count);
        Play("GMBAD");
        Assert.Equal(AudioCueOutcome.Missing, _audio.Cues[^1].Outcome);
        Assert.Equal(3, _game.Diagnostics.Snapshot().Count);
        Assert.Empty(_diagnostics.Snapshot());
    }

    [Fact]
    public void AnotherContentStartsWithoutANameAndAGameWithoutADeviceLogsEachNameOnce()
    {
        Give("gmgeo1");
        Play("GMGEO");
        _audio.SetContent(null, RuntimeInterfaceSounds.Default, MusicLibraryTests.Library(_game));
        Assert.Equal("", _audio.CurrentTrack);
        Play("GMGEO");
        Assert.Equal(["GMGEO1", "GMGEO1"], _audio.Cues.Select(static cue => cue.Track));

        using var mute = new AudioService(static () => null);
        foreach (var name in new[] { "GMGEO", "GMGEO", "GMINTER", "GMGEO" }) mute.PlayMusic(name);
        Assert.Equal([("GMGEO", AudioCueOutcome.Muted), ("GMINTER", AudioCueOutcome.Muted), ("GMGEO", AudioCueOutcome.Muted)], mute.Cues.Select(static cue => (cue.Set, cue.Outcome)));
    }

    [Fact]
    public void TheFormatIsWhatTheFileReallyIs()
    {
        var flac = new FlacTestFile();
        var vorbis = new VorbisTestFile { Seed = 5 };
        foreach (var (name, data) in new[]
        {
            ("gmgeo1.mp3", (byte[])[.. flac.Head(), .. flac.Frame(flac.Samples(192, 1), [new(1), new(1)])]), ("gminter.flac", vorbis.File(vorbis.Packets(6))),
            ("gmwin.ogg", Mp3TestFile.Join(Mp3TestFile.Tone(), Mp3TestFile.Tone(), Mp3TestFile.Tone())),
        }) _game.Write("SOUND/" + name, data);
        Give();
        Assert.Null(_audio.MusicFormat);
        var formats = new List<RuntimeMusicFormat?>();
        foreach (var name in new[] { "GMGEO", "GMINTER", "GMWIN" })
        {
            Play(name);
            formats.Add(_audio.MusicFormat);
        }
        Assert.Equal([RuntimeMusicFormat.Flac, RuntimeMusicFormat.Ogg, RuntimeMusicFormat.Mp3], formats);
    }

    /// <summary>AdLib repeats by its own data, whatever the name is. <c>musicAlwaysLoop</c> counts for a track that plays already, as the reference asks for it at each of the device's buffers.</summary>
    [Fact]
    public void AnAdlibTrackThatIsOverStartsAgainWhileTheOptionIsOn()
    {
        using var game = new SoundLibraryTests.Game("musics:\n  - type: GMLOSE\n    catPos: 0\n  - type: GMGEO1\n    catPos: 1\n");
        game.Write("SOUND/ADLIB.CAT", AdlibTestTrack.Cat(AdlibTestTrack.Ending, AdlibTestTrack.Looping));
        _audio.SetContent(null, RuntimeInterfaceSounds.Default, MusicLibraryTests.Library(game));
        var once = Hear("GMLOSE", always: false);
        var again = Hear("GMLOSE", always: true);
        Assert.Equal((RuntimeMusicFormat.Adlib, true), (_audio.MusicFormat, _audio.IsMusicPlaying));
        // The option is turned on behind the end, which is after 1.7 s.
        Assert.Equal(once.Take(2 * 80_000), again.Take(2 * 80_000));
        Assert.NotEqual(once, again);
        Assert.Equal(Hear("GMGEO", always: false), Hear("GMGEO", always: true));
        Assert.Empty(game.Diagnostics.Snapshot());

        short[] Hear(string name, bool always)
        {
            _audio.MusicAlwaysLoops = false;
            _audio.PlayMusic("GMLOSE" == name ? "GMGEO" : "GMLOSE");
            Play(name);
            var audio = _devices[0].Streams[^1].Audio;
            using var mixer = new ManagedAudioMixer(44_100);
            mixer.PlayStream(audio, AudioBus.Music);
            var heard = new List<short>();
            var piece = new short[2 * StreamedAudio.PieceFrames];
            for (var count = 0; count < 60; count++)
            {
                _audio.MusicAlwaysLoops = always && count >= 25;
                audio.Fill();
                mixer.Mix(piece);
                heard.AddRange(piece);
            }
            return [.. heard];
        }
    }

    private void Give(params string[] waves)
    {
        foreach (var name in waves) _game.Write($"SOUND/{name}.wav", SoundFileCodecTests.Wave(1, 2, 3));
        _audio.SetContent(null, RuntimeInterfaceSounds.Default, MusicLibraryTests.Library(_game));
    }

    private void Play(string name)
    {
        _audio.PlayMusic(name);
        Settle();
    }

    private void Settle()
    {
        _loads.Run();
        _audio.Update();
    }
}
