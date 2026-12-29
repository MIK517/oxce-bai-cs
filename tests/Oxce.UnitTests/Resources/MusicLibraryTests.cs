using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Formats.Audio;
using Oxce.Mods;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Resources;
using Oxce.UnitTests.Formats;
using Xunit;

namespace Oxce.UnitTests.Resources;

/// <summary>The lookup of the music's files (<c>Mod::loadExtraResources</c>, <c>Mod::getRandomMusic</c>) over a content of its own.</summary>
public sealed class MusicLibraryTests
{
    private const string OneTrack = "musics:\n  - type: GMGEO1\n";

    [Theory]
    // MUSIC_AUTO's own step finds no file without an extension.
    [InlineData(RuntimeMusicFormat.Automatic, "flac ogg mp3 wav")]
    [InlineData(RuntimeMusicFormat.Flac, "flac ogg mp3 wav")]
    [InlineData(RuntimeMusicFormat.Ogg, "ogg flac mp3 wav")]
    [InlineData(RuntimeMusicFormat.Mp3, "mp3 flac ogg wav")]
    [InlineData(RuntimeMusicFormat.Mod, "flac ogg mp3 wav")]
    [InlineData(RuntimeMusicFormat.Wave, "wav flac ogg mp3")]
    [InlineData(RuntimeMusicFormat.Adlib, "flac ogg mp3 wav")]
    [InlineData(RuntimeMusicFormat.GeneralMidi, "flac ogg mp3 wav")]
    [InlineData(RuntimeMusicFormat.Midi, "flac ogg mp3 wav")]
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

    private static IEnumerable<string> Describe(RuntimeMusicTracks tracks) => tracks.Names.SelectMany(track => tracks.SourcesOf(track).Select(source =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{track} {source.Format} {source.File.CanonicalPath.ToLowerInvariant()} {source.CatEntry} {source.Normalization}")));

    internal static RuntimeMusicTracks Tracks(SoundLibraryTests.Game game, RuntimeMusicFormat preferred = RuntimeMusicFormat.Automatic, string bits = "16")
    {
        var snapshot = game.Build();
        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked), string.Join("\n", snapshot.Diagnostics.Select(static item => item.Message)));
        return snapshot.Content.Presentation.LoadMusicTracks(UserOptions.Defaults.With("preferredMusic", ((int)preferred).ToString(System.Globalization.CultureInfo.InvariantCulture)).With("audioBitDepth", bits), game.Diagnostics);
    }

    internal static MusicLibrary Library(SoundLibraryTests.Game game) => new(Tracks(game), game.Diagnostics);

    private static long Length(RuntimeMusicSource source)
    {
        using var stream = source.File.OpenRead();
        return stream.Length;
    }
}
