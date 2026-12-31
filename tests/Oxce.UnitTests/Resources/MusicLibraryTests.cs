using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Formats.Audio;
using Oxce.Mods;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Resources;
using Oxce.TestSupport;
using Oxce.UnitTests.Formats;
using Xunit;

namespace Oxce.UnitTests.Resources;

/// <summary>The lookup of the music's files (<c>Mod::loadExtraResources</c>, <c>Mod::getRandomMusic</c>) over a content of its own.</summary>
public sealed class MusicLibraryTests
{
    private const string OneTrack = "musics:\n  - type: GMGEO1\n";

    [Theory]
    // MUSIC_AUTO's own step finds no file without an extension.
    [InlineData(RuntimeMusicFormat.Automatic, "flac ogg mp3 wav mid")]
    [InlineData(RuntimeMusicFormat.Flac, "flac ogg mp3 wav mid")]
    [InlineData(RuntimeMusicFormat.Ogg, "ogg flac mp3 wav mid")]
    [InlineData(RuntimeMusicFormat.Mp3, "mp3 flac ogg wav mid")]
    [InlineData(RuntimeMusicFormat.Mod, "flac ogg mp3 wav mid")]
    [InlineData(RuntimeMusicFormat.Wave, "wav flac ogg mp3 mid")]
    [InlineData(RuntimeMusicFormat.Adlib, "flac ogg mp3 wav mid")]
    [InlineData(RuntimeMusicFormat.GeneralMidi, "flac ogg mp3 wav mid")]
    [InlineData(RuntimeMusicFormat.Midi, "mid flac ogg mp3 wav")]
    public void TheFilesOfATrackAreTriedByThePreferredFormatAndThenByTheReferencesOrder(RuntimeMusicFormat preferred, string extensions)
    {
        using var game = new SoundLibraryTests.Game(OneTrack);
        foreach (var extension in new[] { "wav", "mid", "mod", "mp3", "ogg", "flac" }) game.Write($"SOUND/GMGEO1.{extension}", [1]);
        var tracks = Tracks(game, preferred);
        Assert.Equal(["GMGEO1"], tracks.Names);
        Assert.Equal(extensions.Split(' ').Select(static extension => $"sound/gmgeo1.{extension}"), tracks.SourcesOf("GMGEO1").Select(static source => source.File.CanonicalPath.ToLowerInvariant()));
        // Tracker modules are passed over by name.
        Assert.Equal((ModDiagnosticCodes.UndecodableMusic, "Music track GMGEO1: 'SOUND/gmgeo1.mod' is passed over, since tracker modules are not played"), game.Diagnostics.Snapshot().Select(static item => (item.Code, item.Message)).Single());
    }

    [Fact]
    public void ATrackHasItsRulesFileNameAndOnlyTheFolderItself()
    {
        using var game = new SoundLibraryTests.Game("""
            musics:
              - type: GMRENAMED
                name: Other
              - type: GMWHOLE
                name: Whole.ogg
              - type: GMFOLDER
                name: Sub/inner
              - type: GMNONE
            """, "musics:\n  - type: GMADDED\n");
        game.Write("SOUND/OTHER.OGG", [1]);
        game.Write("SOUND/gmrenamed.ogg", [1]);
        game.Write("SOUND/WHOLE.OGG", [1]);
        game.Write("SOUND/SUB/INNER.OGG", [1]);
        game.Write("SOUND/gmadded.wav", [1]);
        game.Write("SOUND/other.ogg", [2, 2], addOn: true);
        var tracks = Tracks(game);
        Assert.Equal(["GMADDED", "GMRENAMED", "GMWHOLE"], tracks.Names);
        var other = Assert.Single(tracks.SourcesOf("GMRENAMED"));
        Assert.Equal((RuntimeMusicFormat.Ogg, 2L), (other.Format, Length(other)));
        // The name without an extension is the automatic choice's alone.
        Assert.Equal(RuntimeMusicFormat.Automatic, Assert.Single(tracks.SourcesOf("GMWHOLE")).Format);
        Assert.Empty(tracks.SourcesOf("GMFOLDER"));
        Assert.Equal(["GMADDED", "GMRENAMED"], Tracks(game, RuntimeMusicFormat.Ogg).Names);
        Assert.Empty(game.Diagnostics.Snapshot());
    }

    [Fact]
    public void ANameIsAnyTrackThatHasItAndANumberIsOneTrack()
    {
        using var game = new SoundLibraryTests.Game("musics:\n  - type: GMGEO2\n  - type: GMGEO1\n  - type: GMTACTIC\n  - type: OLDGMGEO\n  - type: GMGEO3\n");
        foreach (var name in new[] { "gmgeo1", "gmgeo2", "gmtactic", "oldgmgeo" }) game.Write($"SOUND/{name}.wav", [1]);
        var library = Library(game);
        var counts = new List<int>();
        string? Draw(string name, int choice, int number = 0) => library.Draw(name, number, count =>
        {
            counts.Add(count);
            return choice;
        });
        Assert.Equal(["GMGEO1", "GMGEO2", "OLDGMGEO"], Enumerable.Range(0, 3).Select(choice => Draw("GMGEO", choice)));
        Assert.Equal(("GMTACTIC", "GMGEO1"), (Draw("", 2), Draw("", 0)));
        Assert.Equal([3, 3, 3, 4, 4], counts);
        Assert.Null(Draw("gmgeo", 0));
        Assert.Equal(("GMGEO1", null, null), (Draw("GMGEO", 0, 1), Draw("GMGEO", 0, 3), Draw("GEO", 0, 1)));
        Assert.Equal(5, counts.Count);
    }

    [Fact]
    public void ADamagedFileIsToldOnceAndTheNextOneIsTakenAndATrackWithoutAnyIsGone()
    {
        using var game = new SoundLibraryTests.Game("musics:\n  - type: GMGEO1\n  - type: GMGEO2\n");
        game.Write("SOUND/gmgeo1.flac", "no sound"u8.ToArray());
        game.Write("SOUND/gmgeo1.wav", SoundFileCodecTests.Wave(1, 2, 3));
        game.Write("SOUND/gmgeo2.ogg", "no sound"u8.ToArray());
        var library = Library(game);
        for (var round = 0; round < 2; round++)
        {
            using var source = library.Open("GMGEO1", static source => source);
            Assert.IsType<WavePcmSource>(source);
            Assert.Single(game.Diagnostics.Snapshot());
        }
        Assert.StartsWith("Music track GMGEO1 ('", game.Diagnostics.Snapshot()[0].Message, StringComparison.Ordinal);
        Assert.Equal(["GMGEO1", "GMGEO2"], library.Tracks);
        // What the first piece throws counts as a file that does not open.
        Assert.Null(library.Open<PcmAudioSource>("GMGEO1", static source =>
        {
            source.Dispose();
            throw new InvalidDataException("damaged");
        }));
        Assert.Equal(["GMGEO2"], library.Tracks);
        Assert.Null(library.Open("GMGEO2", static source => source));
        Assert.Empty(library.Tracks);
        Assert.Null(library.Draw("GMGEO", 0, static _ => 0));
        Assert.Null(library.Draw("GMGEO", 1, static _ => 0));
        Assert.Equal(3, game.Diagnostics.Snapshot().Count);
    }

    /// <summary>A decoder of others may throw anything. The file is told once and never tried again, and the next one plays.</summary>
    [Fact]
    public void AFileWhoseDecoderFailsInAnyWayIsPassedOverForGood()
    {
        using var game = new SoundLibraryTests.Game(OneTrack);
        foreach (var name in new[] { "flac", "wav" }) game.Write($"SOUND/gmgeo1.{name}", SoundFileCodecTests.Wave(1, 2, 3));
        var library = Library(game);
        var begun = 0;
        for (var round = 0; round < 2; round++)
        {
            using var source = library.Open("GMGEO1", source =>
            {
                if (begun++ != 0) return source;
                source.Dispose();
                throw new ArgumentException("not foreseen");
            });
            Assert.NotNull(source);
        }
        Assert.Equal(3, begun);
        Assert.Contains("gmgeo1.flac') cannot be played: not foreseen", Assert.Single(game.Diagnostics.Snapshot()).Message);
    }

    private const string AdlibTracks = """
        musics:
          - type: GMFIRST
            catPos: 0
            normalization: 1.25
          - type: GMINTRO
            catPos: 3
          - type: GMLAST
            catPos: 1
          - type: GMNONE
          - type: GMNOWHERE
            catPos: 4
          - type: GMWRONG
            catPos: -1
        """;

    /// <summary><c>Mod::loadMusic</c>: the second file's tracks are counted on from the first one's.</summary>
    [Fact]
    public void AnAdlibTrackIsTheEntryOfItsRulesPosition()
    {
        using var game = new SoundLibraryTests.Game(AdlibTracks);
        game.Write("SOUND/ADLIB.CAT", AdlibTestTrack.Cat([1], [2]));
        game.Write("SOUND/AINTRO.CAT", AdlibTestTrack.Cat([3], [4]));
        game.Write("SOUND/gmlast.wav", [1]);
        Assert.Equal(["GMFIRST Adlib sound/adlib.cat 0 1.25", "GMINTRO Adlib sound/aintro.cat 1 0.76", "GMLAST Wave sound/gmlast.wav  1", "GMLAST Adlib sound/adlib.cat 1 0.76"], Describe(Tracks(game)));
        Assert.Equal(RuntimeMusicFormat.Adlib, Tracks(game, RuntimeMusicFormat.Adlib).SourcesOf("GMLAST")[0].Format);
        Assert.Equal(2, Tracks(game, RuntimeMusicFormat.Adlib).SourcesOf("GMLAST").Count);
        // Any other number of bits than 16 turns AdLib off.
        foreach (var bits in new[] { "8", "24" }) Assert.Equal(["GMLAST"], Tracks(game, bits: bits).Names);
        Assert.Empty(game.Diagnostics.Snapshot());
    }

    [Fact]
    public void TheIntrosFileAloneIsNotLookedForAndADamagedOneIsTold()
    {
        using var game = new SoundLibraryTests.Game(AdlibTracks);
        game.Write("SOUND/AINTRO.CAT", AdlibTestTrack.Cat([3], [4]));
        Assert.Empty(Tracks(game).Names);
        Assert.Empty(game.Diagnostics.Snapshot());
        game.Write("SOUND/ADLIB.CAT", [9, 0, 0, 0, 1, 0, 0, 0, 1, 1]);
        Assert.Empty(Tracks(game).Names);
        Assert.StartsWith("The music of 'SOUND/adlib.cat' cannot be read: ", Assert.Single(game.Diagnostics.Snapshot()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAdlibTrackPlaysAndADamagedOneLeavesTheOthersOfItsFile()
    {
        using var game = new SoundLibraryTests.Game("musics:\n  - type: GMGEO1\n    catPos: 0\n    normalization: 1\n  - type: GMGEO2\n    catPos: 1\n  - type: GMGEO3\n    catPos: 2\n    normalization: 0\n");
        game.Write("SOUND/ADLIB.CAT", AdlibTestTrack.Cat(AdlibTestTrack.Ending, [0, 1], AdlibTestTrack.Ending));
        var library = Library(game);
        Assert.Null(library.Open("GMGEO2", static source => source));
        Assert.Equal("Music track GMGEO2 ('sound/adlib.cat#1') cannot be played: The AdLib track is cut.", Assert.Single(game.Diagnostics.Snapshot()).Message);
        Assert.Equal(["GMGEO1", "GMGEO3"], library.Tracks);
        // The modulator is heard beside the carrier, and only the carrier has the volume.
        Assert.True(Loudest("GMGEO1", null) > 5 * Loudest("GMGEO3", null));
        var asked = 0;
        Loudest("GMGEO1", () =>
        {
            asked++;
            return false;
        });
        Assert.NotEqual(0, asked);

        int Loudest(string track, Func<bool>? startsAgain)
        {
            using var source = library.Open(track, static source => source, startsAgain);
            Assert.IsType<OplSource>(source);
            var samples = new short[2 * 150 * 629];
            source.Read(samples);
            return samples.Max(static sample => Math.Abs((int)sample));
        }
    }

    /// <summary>The entries of <c>GM.CAT</c> by the rules' positions, before the track's own MIDI file and behind AdLib, unless one of them is preferred.</summary>
    [Fact]
    public void AnEntryOfGmCatIsBehindAdlibAndBeforeAMidiFile()
    {
        using var game = new SoundLibraryTests.Game(AdlibTracks);
        game.Write("SOUND/ADLIB.CAT", AdlibTestTrack.Cat([1]));
        game.Write("SOUND/GM.CAT", AdlibTestTrack.Cat([1], [2]));
        game.Write("SOUND/gmfirst.mid", [1]);
        game.Write("SOUND/gmwrong.mid", [1]);
        Assert.Equal(["GMFIRST Adlib sound/adlib.cat 0 1.25", "GMFIRST GeneralMidi sound/gm.cat 0 1", "GMFIRST Midi sound/gmfirst.mid  1", "GMLAST GeneralMidi sound/gm.cat 1 1", "GMWRONG Midi sound/gmwrong.mid  1"], Describe(Tracks(game)));
        Assert.Equal([RuntimeMusicFormat.GeneralMidi, RuntimeMusicFormat.Adlib, RuntimeMusicFormat.Midi], Formats(RuntimeMusicFormat.GeneralMidi));
        Assert.Equal([RuntimeMusicFormat.Midi, RuntimeMusicFormat.Adlib, RuntimeMusicFormat.GeneralMidi], Formats(RuntimeMusicFormat.Midi));
        // Where the file has ended, as on the last of the positions that it does not have.
        game.Write("SOUND/GM.CAT", AdlibTestTrack.Cat([1]));
        Assert.Equal(["GMFIRST", "GMWRONG"], Tracks(game).Names);
        game.Write("SOUND/GM.CAT", AdlibTestTrack.Cat([1], [2]));
        // The bits of the samples are AdLib's matter alone.
        Assert.Equal(["GMFIRST", "GMLAST", "GMWRONG"], Tracks(game, bits: "8").Names);

        IEnumerable<RuntimeMusicFormat> Formats(RuntimeMusicFormat preferred) => Tracks(game, preferred).SourcesOf("GMFIRST").Select(static source => source.Format);
    }

    [Fact]
    public void MidiPlaysWithTheSoundFontAndADamagedTrackIsPassedOver()
    {
        using var game = new SoundLibraryTests.Game("musics:\n  - type: GMGEO1\n    catPos: 0\n  - type: GMGEO2\n    catPos: 1\n  - type: GMGEO3\n");
        // One track with a note, and one that asks for a part which it does not have.
        game.Write("SOUND/GM.CAT", AdlibTestTrack.Cat([0, 120, 0, 1, 0, 11, 0, 0, 0, 0, 0x90, 69, 127, 20, 0xFF, 0], [0, 120, 0, 1, 0, 7, 0, 0, 0, 0, 0xFE, 9]));
        game.Write("SOUND/gmgeo2.mid", MidiTestFile.Make([0, 0x90, 69, 127, .. MidiTestFile.End(20)]));
        game.Write("SOUND/gmgeo3.mid", "no sound"u8.ToArray());
        game.Write("font.sf2", new SoundFontTestFile().ToArray());
        var library = Library(game, new SoundFontFile([game.PathOf("font.sf2")], game.Diagnostics));
        foreach (var track in new[] { "GMGEO1", "GMGEO2" })
        {
            using var source = library.Open(track, static source => source);
            var samples = new short[2 * 4_096];
            Assert.IsType<MidiSource>(source).Read(samples);
            Assert.True(samples.Max() > 500);
        }
        Assert.Null(library.Open("GMGEO3", static source => source));
        Assert.Equal(["GMGEO1", "GMGEO2"], library.Tracks);
        Assert.Equal(["Music track GMGEO2 ('sound/gm.cat#1') cannot be played", "Music track GMGEO3 ('sound/gmgeo3.mid') cannot be played"], game.Diagnostics.Snapshot().Select(static item => item.Message.Split(": ")[0]));
    }

    /// <summary><c>Mix_LoadMUS_RW</c> goes by a file's first bytes: MIDI plays under any name, and what is no MIDI does under that of one, also without instruments.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFileIsMidiByItsContentAndNotByItsName(bool hasFont)
    {
        using var game = new SoundLibraryTests.Game("musics:\n  - type: GMGEO1\n    name: battle.mid\n  - type: GMGEO2\n  - type: GMGEO3\n");
        var midi = MidiTestFile.Make([0, 0x90, 69, 127, .. MidiTestFile.End(20)]);
        game.Write("SOUND/battle.mid", midi);
        game.Write("SOUND/gmgeo2.ogg", midi);
        game.Write("SOUND/gmgeo3.mid", SoundFileCodecTests.Wave(1, 2, 3));
        if (hasFont) game.Write("font.sf2", new SoundFontTestFile().ToArray());
        var library = Library(game, new SoundFontFile([game.PathOf("font.sf2")], game.Diagnostics));
        foreach (var track in new[] { "GMGEO1", "GMGEO2" })
        {
            using var source = library.Open(track, static source => source);
            Assert.Equal(hasFont ? typeof(MidiSource) : null, source?.GetType());
        }
        using (var source = library.Open("GMGEO3", static source => source)) Assert.IsType<WavePcmSource>(source);
        Assert.Equal(hasFont ? ["GMGEO1", "GMGEO2", "GMGEO3"] : ["GMGEO3"], library.Tracks);
        if (hasFont)
        {
            Assert.Empty(game.Diagnostics.Snapshot());
            return;
        }
        // The missing instruments are told, and not once more for each name.
        library.ReportMissing("GMGEO", 1);
        library.ReportMissing("GMGEO", 2);
        Assert.Equal(ModDiagnosticCodes.MissingSoundFont, Assert.Single(game.Diagnostics.Snapshot()).Code);
    }

    /// <summary>One diagnostic, which names the option, whatever number of tracks asks for the font.</summary>
    [Theory]
    [InlineData(false, "there is no such file")]
    [InlineData(true, "The file is no sound font")]
    public void WithoutASoundFontMidiIsPassedOverAndToldOnce(bool damaged, string reason)
    {
        using var game = new SoundLibraryTests.Game("musics:\n  - type: GMGEO1\n  - type: GMGEO2\n  - type: GMINTER1\n  - type: GMNONE\n");
        foreach (var name in new[] { "gmgeo1", "gmgeo2", "gminter1" }) game.Write($"SOUND/{name}.mid", MidiTestFile.Make(MidiTestFile.End(20)));
        game.Write("SOUND/gmgeo2.wav", SoundFileCodecTests.Wave(1, 2, 3));
        if (damaged) game.Write("font.sf2", "no sound font"u8.ToArray());
        var path = game.PathOf("font.sf2");
        var library = Library(game, new SoundFontFile([path], game.Diagnostics));
        // Nothing asks for it before a track does.
        Assert.Empty(game.Diagnostics.Snapshot());
        foreach (var track in new[] { "GMGEO1", "GMINTER1" }) Assert.Null(library.Open(track, static source => source));
        using (var source = library.Open("GMGEO2", static source => source)) Assert.IsType<WavePcmSource>(source);
        Assert.Equal(["GMGEO2"], library.Tracks);
        library.ReportMissing("GMINTER", 0);
        library.ReportMissing("GMGEO", 1);
        Assert.Equal((ModDiagnosticCodes.MissingSoundFont, $"MIDI music and GM.CAT are not played without instruments. '{path}' cannot be used: {reason}. The option portSoundFont names an SF2 file"),
            game.Diagnostics.Snapshot().Select(static item => (item.Code, item.Message)).Single());
        library.ReportMissing("GMNONE", 0);
        library.ReportMissing("GMGEO", 7);
        Assert.Equal(["Music GMNONE has no file that can be played", "Music GMGEO7 has no file that can be played"], game.Diagnostics.Snapshot().Skip(1).Select(static item => item.Message));
    }

    [Fact]
    public void TheInstrumentsAreTheSystemsOneOfTheUsersFolderOrAWholePath()
    {
        using var game = new SoundLibraryTests.Game();
        var user = game.PathOf("user");
        // Also where a file of the user's folder has the name.
        game.Write("user/SoundFonts/system", [1]);
        foreach (var option in new[] { "", "system", "System" }) Assert.Equal(["one", "two"], SoundFontFile.Find(option, user, ["one", "two"]));
        Assert.Equal([Path.Combine(user, "SoundFonts", "a.sf2")], SoundFontFile.Find("a.sf2", user, ["one"]));
        Assert.Equal([game.PathOf("b.sf2")], SoundFontFile.Find(game.PathOf("b.sf2"), user, ["one"]));
        Assert.Empty(SoundFontFile.List(game.PathOf("nobody")));
        foreach (var name in new[] { "b.SF2", "a.sf2", "c.txt", "sub/d.sf2" }) game.Write($"user/SoundFonts/{name}", [1]);
        Assert.Equal(["a.sf2", "b.SF2"], SoundFontFile.List(user));
    }

    /// <summary>The places are written out here, so that a wrong one fails wherever the system has the file.</summary>
    [Fact]
    public void TheSystemsInstrumentsAreFoundWhereTheSystemHasThem()
    {
        var found = SoundFontFile.FindSystemFiles();
        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
        {
            var path = OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable("SystemRoot") + @"\System32\drivers\gm.dls" : "/System/Library/Components/CoreAudio.component/Contents/Resources/gs_instruments.dls";
            Assert.Equal(File.Exists(path) ? [path] : [], found, StringComparer.OrdinalIgnoreCase);
            return;
        }
        string[] folders = ["/usr/share/sounds/sf2", "/usr/share/soundfonts", "/usr/local/share/soundfonts"];
        var fonts = folders.Where(Directory.Exists).SelectMany(Directory.GetFiles)
            .Where(static file => file.EndsWith(".sf2", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(fonts.Order(StringComparer.Ordinal), found.Order(StringComparer.Ordinal));
    }

    /// <summary>Those of Linux, where a font for all instruments goes before one that may have a part of them, whatever folder it is in.</summary>
    [Fact]
    public void TheFontsOfASystemsFoldersAreInTheOrderOfTheirWorth()
    {
        using var game = new SoundLibraryTests.Game();
        foreach (var name in new[] { "one/piano.sf2", "one/TimGM6mb.sf2", "one/FluidR3_GM.sf2", "two/default.sf2", "two/a.sf2", "two/default.sf3" }) game.Write(name, [1]);
        string[] expected = ["two/default.sf2", "one/FluidR3_GM.sf2", "one/TimGM6mb.sf2", "one/piano.sf2", "two/a.sf2"];
        Assert.Equal(expected.Select(name => Path.GetFullPath(game.PathOf(name))),
            SoundFontFile.FindFonts(game.PathOf("one"), game.PathOf("none"), game.PathOf("two")).Select(Path.GetFullPath));
    }

    /// <summary>The first that can be read is taken, a font or a file of DLS instruments, and the others are not told of then.</summary>
    [Theory]
    [InlineData(false, "Made font")]
    [InlineData(true, "Made DLS")]
    public void TheFirstOfTheSystemsFilesThatCanBeReadIsTaken(bool dls, string name)
    {
        using var game = new SoundLibraryTests.Game();
        game.Write("damaged", "no sound font"u8.ToArray());
        game.Write("good", dls ? new DlsTestFile().ToArray() : new SoundFontTestFile().ToArray());
        var font = new SoundFontFile([game.PathOf("none"), game.PathOf("damaged"), game.PathOf("good"), game.PathOf("more")], game.Diagnostics);
        Assert.Equal("", font.Path);
        Assert.Equal((name, game.PathOf("good")), (font.Load()?.Name, font.Path));
        Assert.Empty(game.Diagnostics.Snapshot());
    }

    [Fact]
    public void ASystemWithoutInstrumentsIsToldOnceWithTheOption()
    {
        using var game = new SoundLibraryTests.Game();
        var font = new SoundFontFile([], game.Diagnostics);
        Assert.Null(font.Load());
        Assert.Null(font.Load());
        Assert.Equal((ModDiagnosticCodes.MissingSoundFont, "MIDI music and GM.CAT are not played without instruments. The system has none. The option portSoundFont names an SF2 file"),
            game.Diagnostics.Snapshot().Select(static item => (item.Code, item.Message)).Single());
        Assert.Equal("", font.Path);
    }

    private static IEnumerable<string> Describe(RuntimeMusicTracks tracks) => tracks.Names.SelectMany(track => tracks.SourcesOf(track).Select(source =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{track} {source.Format} {source.File.CanonicalPath.ToLowerInvariant()} {source.CatEntry} {source.Normalization}")));

    internal static RuntimeMusicTracks Tracks(SoundLibraryTests.Game game, RuntimeMusicFormat preferred = RuntimeMusicFormat.Automatic, string bits = "16")
    {
        var snapshot = game.Build();
        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked), string.Join("\n", snapshot.Diagnostics.Select(static item => item.Message)));
        return snapshot.Content.Presentation.LoadMusicTracks(UserOptions.Defaults.With("preferredMusic", ((int)preferred).ToString(System.Globalization.CultureInfo.InvariantCulture)).With("audioBitDepth", bits), game.Diagnostics);
    }

    internal static MusicLibrary Library(SoundLibraryTests.Game game, SoundFontFile? font = null) => new(Tracks(game), game.Diagnostics, font);

    private static long Length(RuntimeMusicSource source)
    {
        using var stream = source.File.OpenRead();
        return stream.Length;
    }
}
