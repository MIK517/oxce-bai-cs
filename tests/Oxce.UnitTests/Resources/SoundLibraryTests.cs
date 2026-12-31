using System.Buffers.Binary;
using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Mods;
using Oxce.Mods.Loading;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Resources;
using Oxce.TestSupport;
using Oxce.UnitTests.Formats;
using Xunit;

namespace Oxce.UnitTests.Resources;

/// <summary>
/// The sound sets of <c>Mod::loadVanillaResources</c>, <c>SoundSet::loadCatByIndex</c> and <c>ExtraSounds::loadSoundSet</c>, and <see cref="SoundLibrary"/> over them. Each made sound is known by its first sample.
/// </summary>
public sealed class SoundLibraryTests
{
    [Theory]
    [InlineData(0, true, true, RuntimeSoundFormat.Version14, 1)]
    [InlineData(1, true, true, RuntimeSoundFormat.Version14, 1)]
    [InlineData(2, true, true, RuntimeSoundFormat.Version10, 11)]
    [InlineData(0, false, true, RuntimeSoundFormat.Version10, 11)]
    [InlineData(1, false, true, RuntimeSoundFormat.Version10, 11)]
    [InlineData(2, true, false, RuntimeSoundFormat.Version14, 1)]
    public void ThePreferredFilesComeFirstThenTheWindowsOnesThenTheDosOnes(int preferred, bool windows, bool dos, RuntimeSoundFormat format, int first)
    {
        using var game = new Game();
        if (windows)
        {
            game.Write("SOUND/SAMPLE.CAT", Cat(Raw(1), Raw(2)));
            game.Write("SOUND/SAMPLE2.CAT", Cat(Raw(3)));
        }
        if (dos)
        {
            game.Write("SOUND/SOUND2.CAT", Cat(Raw(11), Raw(12)));
            game.Write("SOUND/SOUND1.CAT", Cat(Raw(13)));
        }
        game.Write("SOUND/INTRO.CAT", Cat(Raw(20)));
        game.Write("SOUND/SAMPLE3.CAT", Cat(Raw(21), Raw(22)));

        var library = game.Library(preferred);

        Assert.Equal(format, library.Sets.Format);
        Assert.Equal([Ufo(first), Ufo(first + 1)], Firsts(library, "GEO.CAT"));
        Assert.Equal([Ufo(first + 2)], Firsts(library, "BATTLE.CAT"));
        Assert.Equal([Ufo(20)], Firsts(library, "INTRO.CAT"));
        Assert.Equal([Ufo(21), Ufo(22)], Firsts(library, "SAMPLE3.CAT"));
        Assert.Empty(library.Sets.IndexesOf("BATTLE2.CAT"));
        Assert.Empty(game.Diagnostics.Snapshot());
    }

    [Fact]
    public void EachSetLooksForItsOwnFileAndTheLastOneFoundTellsTheFormat()
    {
        using var game = new Game();
        game.Write("SOUND/SAMPLE.CAT", Cat(Raw(1)));
        game.Write("SOUND/SOUND1.CAT", Cat(Raw(13)));
        var library = game.Library();
        Assert.Equal((RuntimeSoundFormat.Version10, Ufo(1), Ufo(13)), (library.Sets.Format, Firsts(library, "GEO.CAT").Single(), Firsts(library, "BATTLE.CAT").Single()));

        using var none = new Game();
        var empty = none.Library();
        Assert.Equal(RuntimeSoundFormat.Automatic, empty.Sets.Format);
        Assert.Equal(["BATTLE.CAT", "BATTLE2.CAT", "GEO.CAT", "INTRO.CAT", "SAMPLE3.CAT"], empty.Sets.Names.Order(StringComparer.Ordinal));
        Assert.Equal(["GEO.CAT not found: SOUND/SAMPLE.CAT or SOUND/SOUND2.CAT required", "BATTLE.CAT not found: SOUND/SAMPLE2.CAT or SOUND/SOUND1.CAT required"],
            none.Diagnostics.Snapshot().Select(static item => item.Message));
    }

    [Theory]
    [InlineData(InputValidationMode.Strict)]
    [InlineData(InputValidationMode.Compatibility)]
    public void AFileWithoutSoundsIsToldAsAMissingOneAndTheOtherEditionsIsNotLookedFor(InputValidationMode mode)
    {
        // CatFile takes no entries from a first offset of 0, and in compatibility mode from one past the end.
        using var game = new Game();
        game.Write("SOUND/SAMPLE.CAT", mode == InputValidationMode.Strict ? [0, 0, 0, 0] : [255, 255, 0, 0]);
        game.Write("SOUND/SOUND2.CAT", Cat(Raw(1)));
        game.Write("SOUND/SAMPLE2.CAT", Cat(Raw(3)));

        var library = game.Library(mode: mode);

        Assert.Equal((0, 1, RuntimeSoundFormat.Version14), (library.Sets.IndexesOf("GEO.CAT").Count, library.Sets.IndexesOf("BATTLE.CAT").Count, library.Sets.Format));
        var told = Assert.Single(game.Diagnostics.Snapshot());
        Assert.Equal((ModDiagnosticCodes.MissingSound, "GEO.CAT not found: SOUND/SAMPLE.CAT or SOUND/SOUND2.CAT required"), (told.Code, told.Message));
    }

    [Fact]
    public void TheSharedSoundsAreCountedInTheWindowsFileWhicheverIsPreferred()
    {
        // Intended (ADR 0057): the reference counts the DOS file's two sounds here, and the add-on's sound 1 would replace the second.
        using var game = new Game("", "extraSounds: [{type: GEO.CAT, files: {0: a.wav, 1: a.wav}}]");
        game.Write("SOUND/SAMPLE.CAT", Cat(Raw(1)));
        game.Write("SOUND/SOUND2.CAT", Cat(Raw(11), Raw(12)));
        game.Write("SOUND/SAMPLE2.CAT", Cat(Raw(3)));
        game.Write("a.wav", SoundFileCodecTests.Wave(50), addOn: true);

        var library = game.Library(preferred: 2);

        Assert.Equal([0, 1, 1001], library.Sets.IndexesOf("GEO.CAT"));
        Assert.Equal([50, Ufo(12), 50], Firsts(library, "GEO.CAT"));
    }

    [Theory]
    [InlineData(InputValidationMode.Strict)]
    [InlineData(InputValidationMode.Compatibility)]
    public void ASoundDefinitionWithoutItsFileInSoundHasNoSoundsAndSharesNone(InputValidationMode mode)
    {
        // The first rule names no file, the second one's lies in the mod's root and not in SOUND; the third's is there.
        using var game = new Game("""
            soundDefs:
              - {type: GEO.CAT, soundRanges: [[0, 1]]}
              - {type: BATTLE.CAT, file: ROOT.CAT, soundRanges: [[0, 2]]}
              - {type: BATTLE2.CAT, file: SAMPLE.CAT, sounds: [0]}
            """, "extraSounds: [{type: GEO.CAT, files: {0: a.wav}}, {type: BATTLE.CAT, files: {1: a.wav}}, {type: BATTLE2.CAT, files: {0: a.wav}}]", "resourceConfig: Ruleset/master.rul\n");
        game.Write("ROOT.CAT", Cat(Raw(1), Raw(2), Raw(3)));
        game.Write("SOUND/SAMPLE.CAT", Cat(Raw(5)));
        game.Write("a.wav", SoundFileCodecTests.Wave(50), addOn: true);

        var library = game.Library(mode: mode);

        Assert.Equal([1000], library.Sets.IndexesOf("GEO.CAT"));
        Assert.Equal([1001], library.Sets.IndexesOf("BATTLE.CAT"));
        // It shares as many as BATTLE.CAT has: none.
        Assert.Equal([0, 1000], library.Sets.IndexesOf("BATTLE2.CAT"));
        Assert.Equal(["TFTD sound file not found: SOUND/", "TFTD sound file not found: SOUND/ROOT.CAT"], game.Diagnostics.Snapshot().Select(static item => item.Message));
        Assert.All(game.Diagnostics.Snapshot(), static item => Assert.Equal(ModDiagnosticCodes.MissingSound, item.Code));
    }

    [Theory]
    [InlineData(InputValidationMode.Strict)]
    [InlineData(InputValidationMode.Compatibility)]
    public void ASoundDefinitionWhoseFileLiesNowhereStopsTheLoad(InputValidationMode mode)
    {
        // The reference logs it and goes on; here a file that a rule declares has to be there (assets.md, "Resource resolution and lifetime").
        using var game = new Game("soundDefs: [{type: GEO.CAT, file: NONE.CAT, soundRanges: [[0, 1]]}]", metadata: "resourceConfig: Ruleset/master.rul\n");
        var content = game.Build(mode);
        Assert.False(content.Capabilities.Has(ContentLoadStage.ResourcesResolved));
        var missing = Assert.Single(content.Diagnostics, static item => item.Code == ModDiagnosticCodes.MissingDeclaredResource);
        Assert.Equal((DiagnosticSeverity.Error, "Rule 'GEO.CAT' in section 'soundDefs' declares missing resource 'NONE.CAT'."), (missing.Severity, missing.Message));
    }

    /// <summary>Only the <c>resourceConfig</c> file's are read there (<c>Mod::loadResourceConfigFile</c>), so what others name need not be there.</summary>
    [Fact]
    public void SoundDefinitionsOfOtherFilesAreIgnoredAlsoWithoutTheirFile()
    {
        using var game = new Game("soundDefs: [{type: GEO.CAT, file: NONE.CAT, soundRanges: [[0, 1]]}]", "soundDefs: [{type: OWN.CAT, file: NONE.CAT, sounds: [1]}]");
        game.Write("SOUND/SAMPLE.CAT", Cat(Raw(1)));
        game.Write("SOUND/SAMPLE2.CAT", Cat(Raw(3)));
        var library = game.Library();
        Assert.Equal([0], library.Sets.IndexesOf("GEO.CAT"));
        Assert.DoesNotContain(game.Build().Diagnostics, static item => item.Code == ModDiagnosticCodes.MissingDeclaredResource);
        Assert.Empty(game.Diagnostics.Snapshot());
    }

    // The build itself counts every rule, before a sound is asked for.
    [Theory]
    [InlineData("GEO.CAT")]
    [InlineData("OWN.CAT")]
    public void ASoundDefinitionOfMoreSoundsThanACatFileMayHaveStopsTheLoad(string set)
    {
        Game Made(int last) => new($"soundDefs: [{{type: {set}, file: SAMPLE.CAT, soundRanges: [[0, {last}]]}}]", metadata: "resourceConfig: Ruleset/master.rul\n");
        using var most = Made(65535);
        most.Write("SOUND/SAMPLE.CAT", Cat(Raw(1)));
        Assert.Equal(65536, most.Library().Sets.IndexesOf(set).Count);

        using var more = Made(65536);
        more.Write("SOUND/SAMPLE.CAT", Cat(Raw(1)));
        Assert.Contains("65537 sounds", Assert.Throws<InvalidDataException>(() => more.Build()).Message);
        using var widest = Made(int.MaxValue);
        widest.Write("SOUND/SAMPLE.CAT", Cat(Raw(1)));
        Assert.Contains("2147483648 sounds", Assert.Throws<InvalidDataException>(() => widest.Build()).Message);
    }

    [Fact]
    public void SoundDefinitionsNumberTheirEntriesOneAfterTheOther()
    {
        // The second rule for GEO.CAT goes on after the first one's single sounds; an entry that the file does not have is a silent sound with an index of its own.
        using var game = new Game("""
            soundDefs:
              - {type: GEO.CAT, file: SAMPLE.CAT, sounds: [4, 9, 0], soundRanges: [[2, 3], [3, 1]]}
              - {type: GEO.CAT, soundRanges: [[1, 1]]}
              - {type: BATTLE.CAT, file: SAMPLE.CAT, soundRanges: [[0, 1]]}
              - {type: BATTLE2.CAT, file: SAMPLE.CAT, sounds: [4]}
              - {type: OWN.CAT, file: SAMPLE.CAT, sounds: [2]}
            """, "extraSounds: [{type: GEO.CAT, files: {5: a.wav, 6: a.wav}}]", "resourceConfig: Ruleset/master.rul\n");
        game.Write("SOUND/SAMPLE.CAT", Cat(Raw(100), Raw(101), Raw(102), Raw(103), Raw(255)));
        game.Write("SOUND/SAMPLE2.CAT", Cat(Raw(7)));
        game.Write("a.wav", SoundFileCodecTests.Wave(77), addOn: true);

        var library = game.Library(preferred: 2);

        Assert.Equal(RuntimeSoundFormat.Automatic, library.Sets.Format);
        // Signed samples, not the scaled ones of UFO's; the add-on's sound 5 takes the place of the sixth of the six shared ones, its sound 6 is its own.
        Assert.Equal([102 * 256, 103 * 256, -256, null, 100 * 256, 77, 77], Firsts(library, "GEO.CAT"));
        Assert.Equal([0, 1, 2, 3, 4, 5, 1006], library.Sets.IndexesOf("GEO.CAT"));
        Assert.Equal(SoundStatus.Silent, library.Load("GEO.CAT", 3).Status);
        Assert.Equal([100 * 256, 101 * 256], Firsts(library, "BATTLE.CAT"));
        Assert.Equal([-256], Firsts(library, "BATTLE2.CAT"));
        Assert.Equal([102 * 256], Firsts(library, "OWN.CAT"));
        Assert.Empty(game.Diagnostics.Snapshot());
    }

    [Fact]
    public void ExtraSoundsReplaceTheGamesAndEachOthersAndMakeSetsOfTheirOwn()
    {
        using var game = new Game("extraSounds: [{type: GEO.CAT, files: {1: a.wav, 2: a.wav}}]", """
            extraSounds:
              - {type: GEO.CAT, files: {0: walk/, 1: b.wav, 2: b.wav}}
              - {type: BATTLE2.CAT, files: {0: b.wav, 1: b.wav}}
              - {type: NEW.CAT, files: {4: b.wav}}
            """);
        game.Write("SOUND/SAMPLE.CAT", Cat(Raw(1), Raw(2)));
        game.Write("SOUND/SAMPLE2.CAT", Cat(Raw(3)));
        game.Write("a.wav", SoundFileCodecTests.Wave(50));
        game.Write("b.wav", SoundFileCodecTests.Wave(60), addOn: true);
        game.Write("walk/s10.wav", SoundFileCodecTests.Wave(12), addOn: true);
        game.Write("walk/s9.wav", SoundFileCodecTests.Wave(11), addOn: true);

        var library = game.Library();

        // The folder's first sound is index 0, its second 1, which the file of the same rule then replaces; index 2 is past the two shared sounds, so each mod has one.
        Assert.Equal([0, 1, 2, 1002], library.Sets.IndexesOf("GEO.CAT"));
        Assert.Equal([11, 60, 50, 60], Firsts(library, "GEO.CAT"));
        // BATTLE2.CAT shares as many as BATTLE.CAT has.
        Assert.Equal([0, 1001], library.Sets.IndexesOf("BATTLE2.CAT"));
        Assert.Equal([4], library.Sets.IndexesOf("NEW.CAT"));
    }

    [Theory]
    [InlineData("", "BATTLE2.CAT", 60)]
    [InlineData("disableUnderwaterSounds: true\n", "BATTLE.CAT", -29696)]
    [InlineData("disableUnderwaterSounds: false\n", "BATTLE2.CAT", 60)]
    public void ABattleUnderWaterHasItsOwnSetUnlessTheRulesTurnItOff(string rule, string set, int underwater)
    {
        using var game = new Game("", rule + "extraSounds: [{type: BATTLE2.CAT, files: {0: b.wav}}]");
        game.Write("SOUND/SAMPLE.CAT", Cat(Raw(1)));
        game.Write("SOUND/SAMPLE2.CAT", Cat(Raw(3)));
        game.Write("b.wav", SoundFileCodecTests.Wave(60), addOn: true);
        var library = game.Library();

        var content = game.Build().Content.Presentation;
        Assert.Equal(("BATTLE.CAT", set, set), (content.BattleSoundSet(0), content.BattleSoundSet(1), content.BattleSoundSet(3)));
        Assert.Equal((Ufo(3), underwater), (First(library.Load(content.BattleSoundSet(0), 0)), First(library.Load(content.BattleSoundSet(2), 0))));
    }

    [Fact]
    public void ASoundWithoutSamplesIsToldOnceAndAnEmptyEntryNotAtAll()
    {
        using var game = new Game("extraSounds: [{type: GEO.CAT, files: {2: song.wav, 3: broken.wav}}]");
        // Eleven bytes after the name are silence, twelve are a sound; so is a name that runs past the entry's end.
        game.Write("SOUND/SAMPLE.CAT", Cat([2, 1, 1, .. new byte[11]], [2, 1, 1, .. new byte[12]], Raw(1), Raw(1), [200, 1]));
        game.Write("SOUND/SAMPLE2.CAT", Cat(Raw(3)));
        game.Write("song.wav", [.. "fLaC"u8, 0, 0]);
        game.Write("broken.wav", SoundFileCodecTests.Wave(1, 2)[..45]);
        var library = game.Library();

        for (var turn = 0; turn < 2; turn++)
        {
            Assert.Equal([SoundStatus.Silent, SoundStatus.Ready, SoundStatus.NotDecodable, SoundStatus.NotDecodable, SoundStatus.Silent, SoundStatus.Missing],
                Enumerable.Range(0, 6).Select(index => library.Load("GEO.CAT", index).Status));
            Assert.Equal(SoundStatus.Missing, library.Load("NONE.CAT", 0).Status);
        }
        Assert.True(library.TryGetLoaded("GEO.CAT", 2, out var known) && known is { Status: SoundStatus.NotDecodable, Audio: null });

        var told = game.Diagnostics.Snapshot();
        Assert.Equal([ModDiagnosticCodes.UndecodableSound, ModDiagnosticCodes.UndecodableSound, ModDiagnosticCodes.MissingSound, ModDiagnosticCodes.MissingSound], told.Select(static item => item.Code));
        Assert.Contains("'song.wav'", told[0].Message);
        Assert.Contains("FLAC file ends", told[0].Message);
        Assert.Equal("Sound 5 in GEO.CAT not found", told[2].Message);
    }

    /// <summary>A failure that no decoder should have, here of the reader's own arguments, makes the sound silent for good like a damaged file.</summary>
    [Fact]
    public void ASoundThatFailsInAnyOtherWayIsToldOnceToo()
    {
        using var game = new Game("extraSounds: [{type: NEW.CAT, files: {0: a.wav}}]");
        game.Write("a.wav", SoundFileCodecTests.Wave(1));
        var library = game.Library(options: new SoundLibraryOptions { MaximumFileBytes = -1 });
        var before = game.Diagnostics.Snapshot().Count;
        for (var turn = 0; turn < 2; turn++) Assert.Equal(SoundStatus.NotDecodable, library.Load("NEW.CAT", 0).Status);
        Assert.Equal(ModDiagnosticCodes.UndecodableSound, Assert.Single(game.Diagnostics.Snapshot().Skip(before)).Code);
    }

    [Fact]
    public void ADamagedCatFileThatNoRuleCountsLeavesItsSetEmpty()
    {
        using var game = new Game();
        game.Write("SOUND/SAMPLE.CAT", Cat(Raw(1)));
        game.Write("SOUND/SAMPLE2.CAT", Cat(Raw(3)));
        game.Write("SOUND/INTRO.CAT", [255, 255, 0, 0]);
        Assert.Empty(game.Library().Sets.IndexesOf("INTRO.CAT"));
        Assert.Equal(ModDiagnosticCodes.UndecodableSound, Assert.Single(game.Diagnostics.Snapshot()).Code);
    }

    [Fact]
    public void DecodedSoundsAreKeptUpToABoundAndSharedByTheIndicesOfOneFile()
    {
        using var game = new Game("extraSounds: [{type: NEW.CAT, files: {0: a.wav, 1: b.wav, 2: c.wav, 3: a.wav, 4: long.wav}}]");
        foreach (var (name, sample) in new (string, short)[] { ("a", 1), ("b", 2), ("c", 3) }) game.Write(name + ".wav", SoundFileCodecTests.Wave(sample, 0));
        game.Write("long.wav", SoundFileCodecTests.Wave(9, 0, 0, 0, 0));
        var library = game.Library(options: new SoundLibraryOptions { MaximumBytes = 8 });

        Assert.False(library.TryGetLoaded("NEW.CAT", 0, out _));
        var first = library.Load("NEW.CAT", 0).Audio;
        Assert.Same(first, library.Load("NEW.CAT", 3).Audio);
        Assert.Equal(2, First(library.Load("NEW.CAT", 1)));
        Assert.True(library.TryGetLoaded("NEW.CAT", 0, out var kept) && ReferenceEquals(first, kept.Audio));
        // The third file has the least recently used one, b, make room.
        Assert.Equal(3, First(library.Load("NEW.CAT", 2)));
        Assert.False(library.TryGetLoaded("NEW.CAT", 1, out _));
        Assert.True(library.TryGetLoaded("NEW.CAT", 0, out _));
        // One larger than the whole cache is decoded and not kept.
        Assert.Equal(9, First(library.Load("NEW.CAT", 4)));
        Assert.False(library.TryGetLoaded("NEW.CAT", 4, out _));
        Assert.Equal(new ResourceCacheTelemetry(3, 4, 4, 1, 0, 8, 2), library.Telemetry);

        Assert.Equal(SoundStatus.NotDecodable, game.Library(options: new SoundLibraryOptions { MaximumSampleFrames = 4 }).Load("NEW.CAT", 4).Status);
        Assert.Equal(SoundStatus.NotDecodable, game.Library(options: new SoundLibraryOptions { MaximumFileBytes = 53 }).Load("NEW.CAT", 4).Status);
        Assert.Throws<ArgumentOutOfRangeException>(() => game.Library(options: new SoundLibraryOptions { MaximumBytes = -1 }));
    }

    [Fact]
    public async Task ManyThreadsMayAskForTheSameSounds()
    {
        using var game = new Game("extraSounds: [{type: GEO.CAT, files: {2: song.wav}}]");
        game.Write("SOUND/SAMPLE.CAT", Cat(Raw(1), Raw(2), Raw(3)));
        game.Write("SOUND/SAMPLE2.CAT", Cat(Raw(3)));
        game.Write("song.wav", "OggS"u8.ToArray());
        var library = game.Library(options: new SoundLibraryOptions { MaximumBytes = 40 });

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var round = 0; round < 200; round++)
            {
                Assert.Equal(Ufo(1 + round % 2), First(library.Load("GEO.CAT", round % 2)));
                Assert.Equal(SoundStatus.NotDecodable, library.Load("GEO.CAT", 2).Status);
            }
        }, TestContext.Current.CancellationToken)));

        Assert.Single(game.Diagnostics.Snapshot());
        Assert.InRange(library.Telemetry.CurrentBytes, 1, 40);
    }

    private static int? First(SoundLookup sound) => sound.Audio?.Samples.Span[0];

    private static IEnumerable<int?> Firsts(SoundLibrary library, string set) => library.Sets.IndexesOf(set).Select(index => First(library.Load(set, index)));

    /// <summary>UFO's samples of six bits, scaled as the reference does.</summary>
    internal static int Ufo(int sample) => (sample * 4 - 128) * 256;

    /// <summary>An entry without a WAV header: an empty name, five bytes of header, seven equal samples and the last byte, which is left out.</summary>
    internal static byte[] Raw(byte sample) => [0, 0, 0, 0, 0, 0, .. Enumerable.Repeat(sample, 7), 0];

    internal static byte[] Cat(params byte[][] entries)
    {
        var table = new byte[entries.Length * 8];
        var offset = table.Length;
        for (var index = 0; index < entries.Length; index++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(table.AsSpan(index * 8), offset);
            BinaryPrimitives.WriteInt32LittleEndian(table.AsSpan(index * 8 + 4), entries[index].Length);
            offset += entries[index].Length;
        }
        return [.. table, .. entries.SelectMany(static entry => entry)];
    }

    /// <summary>A master with a mod over it, whose indices start at 1000.</summary>
    internal sealed class Game : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("oxce-sounds-").FullName;

        public Game(string rules = "", string addOnRules = "", string metadata = "")
        {
            Write("metadata.yml", $"id: sound-master\nname: m\nversion: 1.0\nisMaster: true\nreservedSpace: 1\n{metadata}");
            Write("metadata.yml", "id: sound-addon\nname: a\nversion: 1.0\nmaster: sound-master\nreservedSpace: 1\n", addOn: true);
            Write("Ruleset/master.rul", rules);
            Write("Ruleset/addon.rul", addOnRules, addOn: true);
        }

        public DiagnosticCollector Diagnostics { get; } = new();

        public string PathOf(string path, bool addOn = false) => Path.Combine(_root, addOn ? "addon" : "master", path);

        public void Write(string path, byte[] data, bool addOn = false)
        {
            var file = PathOf(path, addOn);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }

        private void Write(string path, string text, bool addOn = false) => Write(path, System.Text.Encoding.UTF8.GetBytes(text), addOn);

        public ContentSnapshot Build(InputValidationMode mode = InputValidationMode.Strict) =>
            ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(_root, "sound-master", ["sound-master", "sound-addon"], mode));

        public SoundLibrary Library(int preferred = 0, SoundLibraryOptions? options = null, InputValidationMode mode = InputValidationMode.Strict)
        {
            var snapshot = Build(mode);
            Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked), string.Join("\n", snapshot.Diagnostics.Select(static item => item.Message)));
            var sets = snapshot.Content.Presentation.LoadSoundSets(UserOptions.Defaults.With("preferredSound", preferred.ToString(System.Globalization.CultureInfo.InvariantCulture)), Diagnostics);
            return new SoundLibrary(sets, Diagnostics, options);
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }
}
