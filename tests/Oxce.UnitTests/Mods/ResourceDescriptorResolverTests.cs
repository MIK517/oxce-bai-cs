using System.Text;
using Oxce.Formats.Yaml;
using Oxce.Mods;
using Oxce.Mods.Loading;
using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Mods;

public sealed class ResourceDescriptorResolverTests
{
    [Fact]
    public void ResolvesSharedAndModAllocatedIndicesWithImmutableGenerationHandles()
    {
        using var fixture = ResourceModFixture.Create(
            """
            extraSprites:
              - type: SET.PCK
                width: 32
                height: 40
                files: {1: Resources/shared.png, 2: Resources/master.png}
            extraSounds:
              - type: SET.CAT
                files: {1: Resources/master.wav}
            """,
            """
            extraSprites:
              - type: SET.PCK
                width: 32
                height: 40
                files: {1: Resources/override.png, 2: Resources/addon.png}
            extraSounds:
              - type: SET.CAT
                files: {1: Resources/addon.wav}
            """);
        fixture.WriteMaster("Resources/shared.png", "shared");
        fixture.WriteMaster("Resources/master.png", "master");
        fixture.WriteMaster("Resources/master.wav", "master-sound");
        fixture.WriteAddon("Resources/addon.png", "addon");
        fixture.WriteAddon("Resources/override.png", "override");
        fixture.WriteAddon("Resources/addon.wav", "addon-sound");

        var snapshot = ContentSnapshotBuilder.Build(fixture.CreatePlan(), options: new ContentSnapshotOptions
        {
            ResourceResolution = new ResourceResolutionOptions
            {
                SharedSpriteCounts = new Dictionary<string, int> { ["SET.PCK"] = 2 },
                SharedSoundCounts = new Dictionary<string, int> { ["SET.CAT"] = 1 },
            },
        });

        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.ResourcesResolved));
        Assert.Empty(snapshot.Diagnostics);
        Assert.Equal([1, 2, 1002], snapshot.Content.Resources.Descriptors
            .Where(descriptor => descriptor.Kind == ResourceKind.Sprite)
            .Select(descriptor => descriptor.RuntimeIndex));
        Assert.Equal("resource-addon", snapshot.Content.Resources.Descriptors
            .Single(descriptor => descriptor.Kind == ResourceKind.Sprite && descriptor.RuntimeIndex == 1)
            .Provenance.ModId);
        Assert.Equal([1, 1001], snapshot.Content.Resources.Descriptors
            .Where(descriptor => descriptor.Kind == ResourceKind.Sound)
            .Select(descriptor => descriptor.RuntimeIndex));
        foreach (var descriptor in snapshot.Content.Resources.Descriptors)
        {
            Assert.Equal(snapshot.Content.Resources.Generation, descriptor.Handle.Generation);
            Assert.Same(descriptor, snapshot.Content.Resources[descriptor.Handle]);
        }
    }

    [Fact]
    public void TerrainAmbienceResolvesTheBattleSoundsAModDeclares()
    {
        // RuleTerrain::load: loadSoundOffset into BATTLE.CAT (loadOffsetNode). An index at or above the shared sounds is
        // offset into the add-on's range, declared in extraSounds (5) or not (3); a shared one and the -1 of no sound
        // stay. A list drops its no-sound entries (the reference's soft error at a lowered validation level, ADR 0039); a
        // single value keeps it.
        using var fixture = ResourceModFixture.Create(
            "",
            """
            extraSounds:
              - type: BATTLE.CAT
                files: {5: Resources/ambience.wav}
            terrains:
              - name: LOOPING
                ambience: 5
                ambientVolume: 0.3
              - name: UNDECLARED
                ambience: 3
              - name: RANDOM
                ambienceRandom: [5, -1, 0, 3]
                ambienceRandomDelay: [2, 7]
              - name: SINGLE
                ambienceRandom: -1
              - name: SILENT
            """);
        fixture.WriteAddon("Resources/ambience.wav", "ambience");

        var snapshot = ContentSnapshotBuilder.Build(fixture.CreatePlan(), options: new ContentSnapshotOptions
        {
            ResourceResolution = new ResourceResolutionOptions
            {
                SharedSoundCounts = new Dictionary<string, int> { ["BATTLE.CAT"] = 1 },
            },
        });

        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked),
            string.Join(Environment.NewLine, snapshot.Diagnostics.Select(static diagnostic => diagnostic.Message)));
        var terrains = snapshot.Content.RuntimeRules.Battle.Terrains;
        Assert.Equal((1005, 0.3), (terrains["LOOPING"].Ambience, terrains["LOOPING"].AmbientVolume));
        Assert.Equal(1003, terrains["UNDECLARED"].Ambience);
        Assert.Equal([1005, 0, 1003], terrains["RANDOM"].RandomAmbience);
        Assert.Equal([-1], terrains["SINGLE"].RandomAmbience);
        Assert.Equal((-1, 2, 7), (terrains["RANDOM"].Ambience, terrains["RANDOM"].MinimumAmbienceDelay, terrains["RANDOM"].MaximumAmbienceDelay));
        Assert.Equal((-1, 0.5, 0, 20, 60), (terrains["SILENT"].Ambience, terrains["SILENT"].AmbientVolume, terrains["SILENT"].RandomAmbience.Count,
            terrains["SILENT"].MinimumAmbienceDelay, terrains["SILENT"].MaximumAmbienceDelay));
    }

    /// <summary>Mod::loadOffsetNode: "unknown mod '...' used", whatever the index is.</summary>
    [Theory]
    [InlineData("terrains:\n  - name: T\n    ambience: {index: 5, mod: MOD}\n")]
    [InlineData("terrains:\n  - name: T\n    ambience: {index: -1, mod: MOD}\n")]
    [InlineData("crafts:\n  - type: C\n    marker: {index: 12, mod: MOD}\n")]
    [InlineData("facilities:\n  - type: F\n    mapName: M\n    spriteFacility: {index: 5, mod: MOD}\n")]
    public void AnIndexOfAModThatIsNotLoadedFailsTheContent(string rules)
    {
        foreach (var mod in new[] { "master", "current", "resource-master", "resource-addon" })
        {
            using var known = ResourceModFixture.Create("", rules.Replace("MOD", mod, StringComparison.Ordinal));
            var snapshot = ContentSnapshotBuilder.Build(known.CreatePlan());
            Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked), string.Join(Environment.NewLine, snapshot.Diagnostics.Select(static diagnostic => diagnostic.Message)));
        }
        using var unknown = ResourceModFixture.Create("", rules.Replace("MOD", "absent", StringComparison.Ordinal));
        var error = Assert.Throws<InvalidDataException>(() => ContentSnapshotBuilder.Build(unknown.CreatePlan()));
        Assert.Contains(", mod: absent}'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnIndexWithAnEmptyModIsRefused()
    {
        using var fixture = ResourceModFixture.Create("", "terrains:\n  - name: T\n    ambience: {index: 5, mod: \"\"}\n");
        Assert.Contains("empty 'mod'", Assert.Throws<YamlFormatException>(() => ContentSnapshotBuilder.Build(fixture.CreatePlan())).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SubdividedSpritesResolveEveryCellAndGlobeMarkersUseModOffsets()
    {
        using var fixture = ResourceModFixture.Create(
            """
            extraSprites:
              - type: GlobeMarkers
                width: 27
                height: 3
                subX: 3
                subY: 3
                files: {0: Resources/markers.png}
            """,
            """
            extraSprites:
              - type: GlobeMarkers
                width: 6
                height: 3
                subX: 3
                subY: 3
                files: {9: Resources/extra.png}
            crafts:
              - type: CRAFT
                marker: 9
              - type: PLAIN
            ufos:
              - type: UFO
                marker: 10
                markerLand: 2
                markerCrash: 11
            """);
        fixture.WriteMaster("Resources/markers.png", "markers");
        fixture.WriteAddon("Resources/extra.png", "extra");

        var snapshot = ContentSnapshotBuilder.Build(fixture.CreatePlan());

        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked),
            string.Join(Environment.NewLine, snapshot.Diagnostics.Select(static diagnostic => diagnostic.Message)));
        var markers = snapshot.Content.Resources.Descriptors
            .Where(static descriptor => descriptor.OwnerId == "GlobeMarkers")
            .OrderBy(static descriptor => descriptor.RuntimeIndex)
            .ToArray();
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 8, 1009, 1010], markers.Select(static descriptor => descriptor.RuntimeIndex));
        Assert.All(markers, static descriptor => Assert.Equal((3, 3), (descriptor.Width, descriptor.Height)));
        Assert.Equal(new ResourceSubFrame(24, 0, 3, 3), markers[8].SubFrame);
        Assert.Equal(new ResourceSubFrame(3, 0, 3, 3), markers[10].SubFrame);
        Assert.Equal("Resources/extra.png", markers[10].CanonicalPath, ignoreCase: true);
        Assert.True(snapshot.Content.Resources.TryResolveIndex(ResourceKind.Sprite, "GlobeMarkers", "resource-addon", 10,
            out var resolved));
        Assert.Equal(1010, resolved!.RuntimeIndex);

        var rules = snapshot.Content.RuntimeRules;
        Assert.Equal(1009, rules.Crafts[rules.Crafts.GetRequired("CRAFT")].Value.Marker);
        Assert.Equal(-1, rules.Crafts[rules.Crafts.GetRequired("PLAIN")].Value.Marker);
        var ufo = rules.Ufos[rules.Ufos.GetRequired("UFO")].Value;
        // Mod::getOffset(marker, 8): shared frames keep their number; any frame above them is offset,
        // even one the mod does not declare.
        Assert.Equal((1010, 2, 1011), (ufo.Marker, ufo.LandedMarker, ufo.CrashedMarker));
    }

    [Fact]
    public void ACompactedRunOfCellsReadsBackAsEveryCellAndAReplacedCellStaysItsOwn()
    {
        // Audit ST9: the catalog keeps a run of cells as one block and builds each cell's descriptor when it is read.
        // Twelve cells in four columns; a later declaration replaces frame 5 in place, which splits the run.
        using var fixture = ResourceModFixture.Create(
            """
            extraSprites:
              - type: CELLS
                width: 12
                height: 9
                subX: 3
                subY: 3
                files: {0: Resources/cells.png}
              - type: CELLS
                width: 3
                height: 3
                files: {5: Resources/single.png}
            """, "");
        fixture.WriteMaster("Resources/cells.png", "cells");
        fixture.WriteMaster("Resources/single.png", "single");

        var snapshot = ContentSnapshotBuilder.Build(fixture.CreatePlan());

        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.ResourcesResolved),
            string.Join(Environment.NewLine, snapshot.Diagnostics.Select(static diagnostic => diagnostic.Message)));
        var resources = snapshot.Content.Resources;
        var cells = resources.Descriptors.Where(static descriptor => descriptor.OwnerId == "CELLS").ToArray();
        Assert.Equal(Enumerable.Range(0, 12), cells.Select(static descriptor => descriptor.RuntimeIndex!.Value));
        Assert.Equal(new ResourceSubFrame(9, 3, 3, 3), cells[7].SubFrame);
        Assert.Equal(new ResourceSubFrame(0, 6, 3, 3), cells[8].SubFrame);
        Assert.Equal((null, "Resources/single.png"), (cells[5].SubFrame, cells[5].CanonicalPath), new PathComparer());
        Assert.All(cells.Where(static cell => cell.RuntimeIndex != 5),
            static cell => Assert.Equal("Resources/cells.png", cell.CanonicalPath, ignoreCase: true));
        foreach (var cell in cells)
        {
            // Read again by handle, by ID and through the index: the same descriptor each way.
            Assert.Equal(cell, resources[cell.Handle]);
            Assert.True(resources.TryGet(cell.Id, out var byId));
            Assert.Equal(cell.Handle, byId);
            Assert.True(resources.TryResolveIndex(ResourceKind.Sprite, "CELLS", "resource-master", cell.RuntimeIndex!.Value, out var indexed));
            Assert.Equal((cell.RuntimeIndex, cell.Handle), (indexed!.RuntimeIndex, indexed.Handle));
        }
        Assert.False(resources.TryGet("sprite/CELLS/12", out _));
        Assert.False(resources.TryResolveIndex(ResourceKind.Sprite, "CELLS", "resource-master", 12, out _));
        Assert.Equal(resources.Descriptors.Count, resources.Descriptors.ToArray().Length);
        Assert.Equal(resources.Indexes.Count, resources.Indexes.ToArray().Length);
    }

    private sealed class PathComparer : IEqualityComparer<(ResourceSubFrame?, string)>
    {
        public bool Equals((ResourceSubFrame?, string) x, (ResourceSubFrame?, string) y) =>
            x.Item1 == y.Item1 && string.Equals(x.Item2, y.Item2, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((ResourceSubFrame?, string) value) => value.Item1.GetHashCode();
    }

    [Theory]
    [InlineData("width: 32768\n    height: 32768\n    subX: 1\n    subY: 1", "Resources/cells.png")]
    [InlineData("width: 6\n    height: 3\n    subX: 3\n    subY: 3", "Resources/missing.png")]
    public void InvalidSubdividedDeclarationsReportOnceInsteadOfPerCell(string size, string file)
    {
        using var fixture = ResourceModFixture.Create(
            "extraSprites:\n  - type: CELLS\n    " + size + "\n    files: {0: " + file + "}\n", "");
        fixture.WriteMaster("Resources/cells.png", "cells");

        var snapshot = ContentSnapshotBuilder.Build(fixture.CreatePlan());

        Assert.False(snapshot.Capabilities.Has(ContentLoadStage.ResourcesResolved));
        Assert.Single(snapshot.Diagnostics, diagnostic => diagnostic.Context.RuleType == "extraSprites");
        Assert.DoesNotContain(snapshot.Content.Resources.Descriptors, descriptor => descriptor.OwnerId == "CELLS");
    }

    [Fact]
    public void MissingAndOversizedDeclarationsPreventResourceCapabilityWithProvenance()
    {
        using var fixture = ResourceModFixture.Create(
            """
            extraSprites:
              - type: BAD.PCK
                width: 50000
                height: 40
                files: {0: Resources/missing.png}
            extraSounds:
              - type: BAD.CAT
                files: {0: Resources/missing.wav}
            """,
            string.Empty);

        var snapshot = ContentSnapshotBuilder.Build(fixture.CreatePlan());

        Assert.False(snapshot.Capabilities.Has(ContentLoadStage.ResourcesResolved));
        Assert.Contains(snapshot.Diagnostics, item => item.Code == ModDiagnosticCodes.InvalidResourceDescriptor &&
            item.Context.ModId == "resource-master" && item.Context.RuleType == "extraSprites");
        Assert.Contains(snapshot.Diagnostics, item => item.Code == ModDiagnosticCodes.MissingDeclaredResource &&
            item.Context.ModId == "resource-master" && item.Context.RuleType == "extraSounds");
    }

    [Fact]
    public void IndexOutsideReservedModRangeFailsIntentionally()
    {
        using var fixture = ResourceModFixture.Create(
            """
            extraSounds:
              - type: BATTLE.CAT
                files: {1000: Resources/sound.wav}
            """,
            string.Empty);
        fixture.WriteMaster("Resources/sound.wav", "sound");

        var snapshot = ContentSnapshotBuilder.Build(fixture.CreatePlan());

        Assert.False(snapshot.Capabilities.Has(ContentLoadStage.ResourcesResolved));
        var error = Assert.Single(snapshot.Diagnostics,
            item => item.Code == ModDiagnosticCodes.InvalidResourceDescriptor);
        Assert.Contains("reserved range", error.Message, StringComparison.Ordinal);
        Assert.Equal("resource-master", error.Context.ModId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyTheCountedSoundSetsMoveAModsSoundsIntoItsRange(bool soundDefinitions)
    {
        // SoundSet's shared sounds: the counts of loadVanillaResources for three sets, and no limit for INTRO.CAT, a mod's own set
        // or another set of soundDefs. A folder's sounds come in natural order.
        using var fixture = ResourceModFixture.Create(
            soundDefinitions ? "soundDefs:\n  - {type: BATTLE.CAT, file: A.CAT, sounds: [4, 5]}\n  - {type: OTHER.CAT, file: A.CAT, sounds: [1]}\n" : "",
            """
            extraSounds:
              - {type: BATTLE.CAT, files: {0: a.wav, 1: a.wav, 2: a.wav}}
              - {type: BATTLE2.CAT, files: {1: a.wav, 2: a.wav}}
              - {type: GEO.CAT, files: {0: walk/}}
              - {type: INTRO.CAT, files: {3: a.wav, 2000: a.wav}}
              - {type: OTHER.CAT, files: {5: a.wav}}
              - {type: NEW.CAT, files: {4: walk/}}
            """, soundDefinitions ? "resourceConfig: Ruleset/fixture.rul\n" : "");
        fixture.WriteAddon("a.wav", "a");
        foreach (var name in new[] { "s10.wav", "s2.wav", "s1.wav" }) fixture.WriteAddon("walk/" + name, name);
        fixture.WriteMaster("SOUND/A.CAT", "");

        var snapshot = ContentSnapshotBuilder.Build(fixture.CreatePlan());

        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked), string.Join("\n", snapshot.Diagnostics.Select(static item => item.Message)));
        var shared = soundDefinitions ? 2 : 0;
        Assert.Equal(["BATTLE.CAT", "BATTLE2.CAT", "GEO.CAT"], snapshot.Content.Resources.SharedSoundCounts.Keys.Order(StringComparer.Ordinal));
        Check("BATTLE.CAT", soundDefinitions ? [0, 1, 1002] : [1000, 1001, 1002]);
        Check("BATTLE2.CAT", soundDefinitions ? [1, 1002] : [1001, 1002]);
        Check("GEO.CAT", [1000, 1001, 1002]);
        Check("INTRO.CAT", [3, 2000]);
        Check("OTHER.CAT", [5]);
        Check("NEW.CAT", [4, 5, 6]);
        Assert.Equal(shared, snapshot.Content.Resources.SharedSoundCounts["BATTLE2.CAT"]);
        foreach (var (set, first) in new[] { ("GEO.CAT", 1000), ("NEW.CAT", 4) })
            Assert.Equal(["s1.wav", "s2.wav", "s10.wav"], Sounds(set).OrderBy(static sound => sound.RuntimeIndex).Select(static sound => Path.GetFileName(sound.CanonicalPath).ToLowerInvariant()));

        IEnumerable<ResolvedResourceDescriptor> Sounds(string set) => snapshot.Content.Resources.Descriptors.Where(sound => sound.Kind == ResourceKind.Sound && sound.OwnerId == set && sound.RuntimeIndex is not null);
        void Check(string set, int[] indexes) => Assert.Equal(indexes, Sounds(set).Select(static sound => sound.RuntimeIndex!.Value).Order());
    }

    private sealed class ResourceModFixture : IDisposable
    {
        private ResourceModFixture(string masterRules, string addonRules, string masterMetadata)
        {
            Root = Path.Combine(Path.GetTempPath(), $"oxce-resource-resolution-{Guid.NewGuid():N}");
            Master = CreateMod("resource-master", masterRules, isMaster: true, masterMetadata);
            Addon = CreateMod("resource-addon", addonRules, isMaster: false);
        }

        public string Root { get; }
        private string Master { get; }
        private string Addon { get; }

        public static ResourceModFixture Create(string masterRules, string addonRules, string masterMetadata = "") => new(masterRules, addonRules, masterMetadata);

        public void WriteMaster(string path, string contents) => Write(Master, path, contents);
        public void WriteAddon(string path, string contents) => Write(Addon, path, contents);

        public ModLoadPlan CreatePlan() =>
            TestFixtures.CreatePlan(Root, "resource-master", ["resource-master", "resource-addon"]);

        public void Dispose() => Directory.Delete(Root, recursive: true);

        private string CreateMod(string id, string rules, bool isMaster, string extra = "")
        {
            var mod = Path.Combine(Root, id);
            Directory.CreateDirectory(Path.Combine(mod, "Ruleset"));
            var metadata = $"id: {id}\nname: {id}\nversion: 1.0\nisMaster: {isMaster.ToString().ToLowerInvariant()}\nreservedSpace: 1\n" + extra;
            if (!isMaster) metadata += "master: resource-master\n";
            File.WriteAllText(Path.Combine(mod, "metadata.yml"), metadata, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(mod, "Ruleset", "fixture.rul"), rules, new UTF8Encoding(false));
            return mod;
        }

        private static void Write(string mod, string relativePath, string contents)
        {
            var path = Path.Combine(mod, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, contents, new UTF8Encoding(false));
        }
    }
}
