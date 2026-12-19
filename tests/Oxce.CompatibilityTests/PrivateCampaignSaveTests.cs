using Oxce.Core.Diagnostics;
using Oxce.Core.Random;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Mods.Discovery;
using Oxce.Mods.Loading;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateCampaignSaveTests
{
    [Fact]
    public void RepresentativeOwnedSavesLoadAndPreserveTheirStrategicSubset()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        var saves = TestFixtures.RepositoryPath("fixtures", "private", "saves");
        Assert.SkipUnless(Directory.Exists(saves), "The private save corpus is not available in this checkout.");

        VerifyFamily(installation, saves, "vanilla-ufo", "xcom1", ["xcom1"],
            expectedFiles: 7, expectedBattleGames: 3, expectedDebugLogs: 6);
        VerifyFamily(installation, saves, "vanilla-tftd", "xcom2", ["xcom2"],
            expectedFiles: 5, expectedBattleGames: 2, expectedDebugLogs: 4);
        VerifyFamily(installation, saves, "modded/rosigma", "40k", ["40k", "40k_ROSIGMA_edits"],
            expectedFiles: 7, expectedBattleGames: 3, expectedDebugLogs: 7);
    }

    [Fact]
    public void TheHeadersOfTheCorpusAreReadForTheListOfSaves()
    {
        var saves = TestFixtures.RepositoryPath("fixtures", "private", "saves");
        Assert.SkipUnless(Directory.Exists(saves), "The private save corpus is not available in this checkout.");
        var files = TestFixtures.CorpusFiles("*.*", saves).Where(static path => Path.GetExtension(path) is ".sav" or ".asav").ToArray();
        Assert.NotEmpty(files);
        TestFixtures.ForEachCorpusFile(files, path =>
        {
            var master = path.Contains("vanilla-ufo", StringComparison.Ordinal) ? "xcom1" : path.Contains("vanilla-tftd", StringComparison.Ordinal) ? "xcom2" : "40k";
            var header = OxceSaveHeader.ReadFile(path);
            // The same document as the whole save's first.
            var document = (YamlMappingNode)YamlCompatibilityReader.ParseFile(path, new YamlReadOptions { MaxBytes = 32 * 1024 * 1024, MaxNodes = 2_000_000 }).Documents[0].Root;
            Assert.NotEmpty(header.Mods);
            Assert.True(header.IsOf(master));
            Assert.Equal(document.ReadString("name", "?"), header.Name);
            Assert.Equal(document.TryGet("turn", out _), header.Turn is not null);
            Assert.Equal(document.TryGet("mission", out _), header.Mission is not null);
            Assert.InRange(header.Time.Month, 1, 12);
            Assert.Equal(((YamlMappingNode)document.Entries.Single(static entry => entry.ScalarKey == "time").Value).ReadInt32("year", 0), header.Time.Year);
        });
    }

    private static void VerifyFamily(
        string installation,
        string saves,
        string family,
        string masterId,
        string[] activeMods,
        int expectedFiles,
        int expectedBattleGames,
        int expectedDebugLogs)
    {
        var (content, terrain) = BuildContent(installation, masterId, activeMods);
        // A save holding a battle restores its map from the installation's terrain files (Phase 7 branch 2 S5).
        var options = new OxceSaveLoadOptions(masterId, activeMods.ToHashSet(StringComparer.Ordinal),
            new YamlReadOptions { MaxBytes = 32 * 1024 * 1024, MaxNodes = 2_000_000 })
        { BattleTerrainFiles = terrain };
        var familyRoot = Path.Combine(saves, family.Replace('/', Path.DirectorySeparatorChar));
        // The corpus's owned saves: the port-generated deployment saves of the battle oracle (S19e, PrivateBattleDeploymentSaveTests) are not among them.
        var files = Directory.EnumerateFiles(familyRoot, "*.*", SearchOption.AllDirectories).Where(static path => !PrivateBattleDeploymentSaveTests.IsGenerated(path))
            .Where(static path => path.EndsWith(".sav", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".asav", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expectedFiles, files.Length);

        var battleGames = 0;
        var debugLogs = 0;
        foreach (var path in files)
        {
            var original = File.ReadAllText(path);
            var loaded = OxceSaveAdapter.LoadFile(path, content, new SplitMix64RandomSource(1), options);
            var before = loaded.Campaign.Capture();
            var emitted = OxceSaveAdapter.EmitLoadedCampaign(before, loaded.Source);
            Assert.Contains("---", emitted, StringComparison.Ordinal);
            if (original.Contains("geoscapeDebugLog:", StringComparison.Ordinal))
            {
                debugLogs++;
                Assert.Contains("geoscapeDebugLog:", emitted, StringComparison.Ordinal);
            }
            if (original.Contains("battleGame:", StringComparison.Ordinal))
            {
                battleGames++;
                Assert.Contains("battleGame:", emitted, StringComparison.Ordinal);
            }
            var reloaded = OxceSaveAdapter.Load(
                emitted, Path.GetFileName(path), content, new SplitMix64RandomSource(2), options);
            Assert.Equivalent(before, reloaded.Campaign.Capture(), strict: true);
        }

        Assert.Equal(expectedBattleGames, battleGames);
        Assert.Equal(expectedDebugLogs, debugLogs);
    }

    private static (RuntimeContent Content, IBattleTerrainFiles Terrain) BuildContent(string installation, string masterId, string[] activeMods)
    {
        var diagnostics = new DiagnosticCollector(100_000);
        var discoveryOptions = new ModDiscoveryOptions { ExternalResourceRoots = [installation] };
        var standard = ModDiscovery.ScanDirectory(Path.Combine(installation, "standard"), diagnostics,
            discoveryOptions);
        var user = ModDiscovery.ScanDirectory(Path.Combine(installation, "user", "mods"), diagnostics,
            discoveryOptions);
        var catalog = ModCatalog.Create(standard.Mods.Concat(user.Mods), standard.CommonLayers, diagnostics);
        var plan = ModLoadPlanner.Create(
            catalog,
            activeMods.Select(static id => new ModActivation(id, true)),
            masterId,
            new ModEngineIdentity("Extended", "8.6.1.0"),
            diagnostics);
        var snapshot = ContentSnapshotBuilder.Build(plan, diagnostics);
        var errors = snapshot.Diagnostics.Where(static item => item.Severity >= DiagnosticSeverity.Error).ToArray();
        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked),
            string.Join(Environment.NewLine, errors.Take(25).Select(static item => $"{item.Code}: {item.Message}")));
        return (snapshot.Content, new VirtualBattleTerrainFiles(plan.VirtualFiles));
    }
}
