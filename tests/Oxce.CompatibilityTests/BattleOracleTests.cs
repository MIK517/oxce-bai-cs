using System.Text.Json;
using System.Text.RegularExpressions;
using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.FixtureSupport;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S19a: the port's battle against the reference battle oracle (<c>tools/capture-battle-oracle-reference.ps1</c>: the pinned reference built out of tree with a headless harness,
/// <c>fixtures/reference-probes/battle/battle_oracle_probe.cpp</c>, run on each active-battle save of the private corpus with the save's own options). The oracles and their manifests are under
/// <c>fixtures/private/</c>; every test skips without them, as the corpus tests do. Both sides play a save with the options its snapshot records: the reference reads them from its
/// <c>options.cfg</c> (it never reads a save's <c>options</c> node), the port from the user options it is given (<see cref="BattleOracleRecord.UserOptionsOf"/>).
/// </summary>
public sealed class BattleOracleTests
{
    /// <summary>The presentation options the harness overrides (the port does not read them) and the flag it sets, which the scenario names apart from the save's snapshot.</summary>
    private static readonly string[] OverrideKeys = ["battleXcomSpeed", "battleAlienSpeed", "skipNextTurnScreen", "displayWidth", "displayHeight", "geoscapeScale", "battlescapeScale"];

    private static readonly string[] BattleOptionIds = ["strafe", "alienBleeding", "battleExplosionHeight", "sneakyAI", "battleRealisticAccuracy", "oxceEnableOffCentreShooting", "battleRealisticImprovedAimed", "battleRealisticImprovedLof", "battleRealisticCoverEfficiency", "battleRealisticShotDispersion"];

    private const string RecommendedFlag = "oxceRecommendedOptionsWereSet";

    /// <summary>
    /// One disagreement the port has with the oracle that this slice leaves (the plan's disagreement rule): the oracle, the record's field, its cause and the slice that closes it. It is not a mask: an
    /// entry that no longer disagrees fails <see cref="TheBattleRecordEqualsTheOracleExceptWhereAKnownDisagreementNamesIt"/>, and S20 requires the list empty.
    /// </summary>
    internal sealed record KnownDisagreement(string Oracle, string Field, string Cause, string FollowUp);

    internal static readonly KnownDisagreement[] KnownDisagreements =
    [
    ];

    /// <summary>The eight active-battle saves: the corpus family folder and the file name. A save's oracle is named by <see cref="OracleOf"/>.</summary>
    public static TheoryData<string, string> Saves() => new()
    {
        { "vanilla-ufo", "_autobattle_.asav" }, { "vanilla-ufo", "battlescape 2.sav" }, { "vanilla-ufo", "battlescape.sav" },
        { "vanilla-tftd", "battlescape 1.sav" }, { "vanilla-tftd", "battlescape 2.sav" },
        { "modded/rosigma", "_autobattle_.asav" }, { "modded/rosigma", "battlescape 1.sav" }, { "modded/rosigma", "battlescape 2.sav" },
    };

    /// <summary>The oracle's name, as the capture script derives it from the save's path under the corpus.</summary>
    internal static string OracleOf(string family, string save) =>
        "battle-oracle-" + Regex.Replace(family + "-" + save, "[^A-Za-z0-9]+", "-").Trim('-').ToLowerInvariant();

    private static string SavePath(string family, string save) =>
        TestFixtures.RepositoryPath("fixtures", "private", "saves", family.Replace('/', Path.DirectorySeparatorChar), "battlescape", save);

    private static BattleOracleRecord.Scenario ScenarioOf(string oracle) =>
        BattleOracleRecord.Scenario.Parse(File.ReadAllText(TestFixtures.RepositoryPath("fixtures", "private", "scenarios", oracle + ".scenario")));

    /// <summary>The save's <c>options</c> snapshot (<c>SavedGame.cpp:895-899</c>): the flat <c>key: value</c> lines of the node.</summary>
    private static string[] SnapshotOf(string family, string save)
    {
        var lines = File.ReadAllLines(SavePath(family, save));
        var start = Array.IndexOf(lines, "options:");
        Assert.True(start >= 0, "The save has no options snapshot.");
        return lines.Skip(start + 1).TakeWhile(static line => line.StartsWith("  ", StringComparison.Ordinal)).Select(static line => line[2..]).ToArray();
    }

    private static string KeyOf(string line) => line[..line.IndexOf(':', StringComparison.Ordinal)];

    [Theory]
    [MemberData(nameof(Saves))]
    public void TheScenarioPlaysTheSaveWithItsOwnOptionsAndNamesItsOverrides(string family, string save)
    {
        var oracle = OracleOf(family, save);
        TestFixtures.LoadVerifiedManifest(oracle, privateOracle: true);
        var scenario = ScenarioOf(oracle);
        // Everything the save's snapshot holds, in its order, but the keys the scenario sets itself.
        var own = SnapshotOf(family, save).Where(static line => !OverrideKeys.Append(RecommendedFlag).Contains(KeyOf(line), StringComparer.Ordinal)).ToArray();
        Assert.Equal(own, scenario.Options.Where(static line => KeyOf(line) != RecommendedFlag).ToArray());
        Assert.Contains($"{RecommendedFlag}: true", scenario.Options);
        Assert.Equal(["battleXcomSpeed: 1", "battleAlienSpeed: 1", "skipNextTurnScreen: true", "displayWidth: 640", "displayHeight: 400", "geoscapeScale: 0", "battlescapeScale: 0"], scenario.Overrides);
        Assert.Equal(oracle["battle-oracle-".Length..] + ".sav", scenario.Save);
        // The port's option store holds every categorized value the snapshot records, but the ones the loaded mods fix (a fixed value is applied over the file's, and some options are
        // erased from a loaded save's options by Mod::loadAll).
        var content = PrivateContent(family).Content;
        AssertScenarioNamesTheLoadedMods(scenario, family);
        var options = BattleOracleRecord.UserOptionsOf(scenario, content);
        var fixedByMods = content.RuntimeRules.Campaign.FixedUserOptions.Keys.Concat(ModUserOptions.RemovedFixed).ToHashSet(StringComparer.Ordinal);
        var compared = 0;
        foreach (var line in own)
        {
            if (!UserOptionCatalog.TryGet(KeyOf(line), out var info) || info.Category.Length == 0 || info.Type == UserOptionType.KeyBinding || fixedByMods.Contains(info.Id)) continue;
            Assert.Equal(line[(line.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim(), options.Get(info.Id));
            compared++;
        }
        Assert.True(compared > 100, $"Only {compared} snapshot options were compared.");
        Assert.True(options.GetBool(RecommendedFlag));
        Assert.Equal(1, options.GetInt("battleXcomSpeed"));
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public void TheBattleRecordEqualsTheOracleExceptWhereAKnownDisagreementNamesIt(string family, string save)
    {
        var oracle = OracleOf(family, save);
        using var expected = TestFixtures.ReadVerifiedExpected(oracle, privateOracle: true);
        var scenario = ScenarioOf(oracle);
        var (content, loadOptions) = PrivateContent(family);
        AssertScenarioNamesTheLoadedMods(scenario, family);
        VerifyInstallation(TestFixtures.RequirePrivateInstallation(), scenario);
        var userOptions = BattleOracleRecord.UserOptionsOf(scenario, content);
        // The reference's options after Mod::loadAll (the harness records every categorized one that is not a key binding): the port's applied options equal them, the mods' fixed and
        // recommended options included, so both sides play the battle with the same options.
        var referenceOptions = expected.RootElement.GetProperty("options").EnumerateObject().ToArray();
        Assert.True(referenceOptions.Length > 150, "The oracle records too few options.");
        Assert.Empty(referenceOptions.Where(option => userOptions.Get(option.Name) != option.Value.GetString()).Select(option => $"{option.Name}: reference {option.Value.GetString()}, port {userOptions.Get(option.Name)}"));
        var loaded = OxceSaveAdapter.LoadFile(SavePath(family, save), content, new SplitMix64RandomSource(1), loadOptions with { UserOptions = userOptions });
        var battle = BattleStartTests.Battle(loaded.Campaign);
        // The loaded battle plays with them: ten battle options, which the snapshots mostly set to other than their defaults.
        var battleOptions = battle.Options;
        static string Text(bool value) => value ? "true" : "false";
        Assert.Equal(
            BattleOptionIds.Select(id => expected.RootElement.GetProperty("options").GetProperty(id).GetString()).ToArray(),
            new[] { Text(battleOptions.Strafe), Text(battleOptions.AlienBleeding), battleOptions.ExplosionHeight.ToString(System.Globalization.CultureInfo.InvariantCulture), Text(battleOptions.Pathing.SneakyAi), Text(battleOptions.RealisticAccuracy), Text(battleOptions.OffCentreShooting), Text(battleOptions.RealisticImprovedAimed), Text(battleOptions.RealisticImprovedLof), battleOptions.RealisticCoverEfficiency.ToString(System.Globalization.CultureInfo.InvariantCulture), battleOptions.RealisticShotDispersion.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        using var actual = JsonDocument.Parse(BattleOracleRecord.Build(battle));
        AssertOnlyKnownDifferences(oracle, DifferingFields(expected.RootElement.GetProperty("battle"), actual.RootElement), KnownDisagreements);
    }

    /// <summary>
    /// S19b: the legal actions of every player unit equal the reference's (<c>legalRecord</c> of the harness): the panel's buttons, the reachable tiles with their costs, the previewed paths
    /// with the time units and energy left on each step, the action menu of each hand and the skill menu. The ones the port disagrees on are listed in <see cref="KnownDisagreements"/>
    /// (<c>legal[&lt;unit&gt;].&lt;field&gt;</c>), as the battle record's are.
    /// </summary>
    [Theory]
    [MemberData(nameof(Saves))]
    public void TheLegalActionsEqualTheOracleExceptWhereAKnownDisagreementNamesIt(string family, string save)
    {
        var oracle = OracleOf(family, save);
        using var expected = TestFixtures.ReadVerifiedExpected(oracle, privateOracle: true);
        var scenario = ScenarioOf(oracle);
        var (content, loadOptions) = PrivateContent(family);
        var userOptions = BattleOracleRecord.UserOptionsOf(scenario, content);
        var loaded = OxceSaveAdapter.LoadFile(SavePath(family, save), content, new SplitMix64RandomSource(1), loadOptions with { UserOptions = userOptions });
        var battle = BattleStartTests.Battle(loaded.Campaign);
        using var actual = JsonDocument.Parse(BattleOracleRecord.BuildLegal(battle));
        var reference = expected.RootElement.GetProperty("legal");
        Assert.True(reference.GetArrayLength() > 1, "The oracle records no legal actions.");
        AssertOnlyKnownDifferences(oracle, DifferingLegal(reference, actual.RootElement), KnownDisagreements);
    }

    [Fact]
    public void ALegalRecordDifferenceIsNamedByUnitAndFieldAndMismatchedUnitsAreNamedWhole()
    {
        static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;
        const string Base = """[{"unit":1,"walk":true,"down":false,"reachable":[[5,0,0]]},{"unit":2,"walk":true,"down":false,"reachable":[[6,0,0]]}]""";
        Assert.Empty(DifferingLegal(Parse(Base), Parse(Base)));
        Assert.Equal(["legal[2].down", "legal[2].reachable"], DifferingLegal(Parse(Base), Parse(Base.Replace("\"down\":false,\"reachable\":[[6,0,0]]", "\"down\":true,\"reachable\":[[6,0,1]]"))));
        Assert.Equal(["legal[1].walk"], DifferingLegal(Parse(Base), Parse(Base.Replace("\"walk\":true,\"down\":false,\"reachable\":[[5", "\"walk\":false,\"down\":false,\"reachable\":[[5"))));
        Assert.Equal(["legal.units"], DifferingLegal(Parse(Base), Parse(Base.Replace("\"unit\":2", "\"unit\":3"))));
        Assert.Equal(["legal.units"], DifferingLegal(Parse(Base), Parse("[]")));
        // A field the port lacks counts as differing.
        Assert.Equal(["legal[1].down"], DifferingLegal(Parse(Base), Parse(Base.Replace("\"down\":false,\"reachable\":[[5", "\"reachable\":[[5"))));
        // And a field only the port emits.
        Assert.Equal(["legal[1].kneel"], DifferingLegal(Parse(Base), Parse(Base.Replace("\"walk\":true,\"down\":false,\"reachable\":[[5", "\"walk\":true,\"kneel\":true,\"down\":false,\"reachable\":[[5"))));
    }

    /// <summary>The legal record's differing fields by name: <c>legal[&lt;unit&gt;].&lt;field&gt;</c> for a unit that differs in it, <c>legal.units</c> when the units themselves differ.</summary>
    internal static string[] DifferingLegal(JsonElement reference, JsonElement port)
    {
        var left = reference.EnumerateArray().ToArray();
        var right = port.EnumerateArray().ToArray();
        if (left.Length != right.Length || !left.Zip(right).All(static pair => pair.First.GetProperty("unit").GetInt32() == pair.Second.GetProperty("unit").GetInt32())) return ["legal.units"];
        var fields = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (a, b) in left.Zip(right))
        {
            // The union of the two records' fields: one that only the port emits differs too.
            foreach (var name in a.EnumerateObject().Select(static field => field.Name).Union(b.EnumerateObject().Select(static field => field.Name)))
                if (!a.TryGetProperty(name, out var one) || !b.TryGetProperty(name, out var other) ||
                    CanonicalJson.Normalize(System.Text.Encoding.UTF8.GetBytes(one.GetRawText())) != CanonicalJson.Normalize(System.Text.Encoding.UTF8.GetBytes(other.GetRawText())))
                    fields.Add($"legal[{a.GetProperty("unit").GetInt32()}].{name}");
        }
        return [.. fields];
    }

    /// <summary>
    /// The oracle's differing fields must be exactly the listed ones: a listed disagreement that no longer disagrees fails, so the list cannot go stale, and one that is not listed is a failure of the port.
    /// </summary>
    internal static void AssertOnlyKnownDifferences(string oracle, string[] differing, IEnumerable<KnownDisagreement> list) =>
        Assert.Equal(list.Where(entry => entry.Oracle == oracle).Select(static entry => entry.Field).Order(StringComparer.Ordinal).ToArray(), differing);

    [Fact]
    public void AKnownDisagreementThatNoLongerDisagreesOrAnUnlistedOneFailsAndTheNamesAreExact()
    {
        KnownDisagreement[] list = [new("o", "units[2].sees", "a cause", "S0")];
        static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;
        const string Base = """{"turn":1,"units":[{"id":1,"sees":[],"health":5},{"id":2,"sees":[1],"health":5}],"items":[{"id":3,"slot":"A"}],"discovered":[[1,1]]}""";
        // The listed difference only: it passes, and the name holds the unit.
        var listed = DifferingFields(Parse(Base), Parse(Base.Replace("\"sees\":[1]", "\"sees\":[]")));
        Assert.Equal(["units[2].sees"], listed);
        AssertOnlyKnownDifferences("o", listed, list);
        // The entry no longer disagrees: stale, fails.
        Assert.ThrowsAny<Exception>(() => AssertOnlyKnownDifferences("o", DifferingFields(Parse(Base), Parse(Base)), list));
        // The same field on another unit is not the listed one: fails.
        var other = DifferingFields(Parse(Base), Parse(Base.Replace("\"sees\":[]", "\"sees\":[2]")));
        Assert.Equal(["units[1].sees"], other);
        Assert.ThrowsAny<Exception>(() => AssertOnlyKnownDifferences("o", other, list));
        // Other fields: an item's, a unit's and a top-level one, a field the port lacks and mismatched ids.
        Assert.Equal(["discovered", "items[3].slot", "turn", "units[1].health"],
            DifferingFields(Parse(Base), Parse(Base.Replace("\"turn\":1", "\"turn\":2").Replace("\"health\":5},{\"id\":2", "\"health\":6},{\"id\":2").Replace("\"A\"", "\"B\"").Replace("[[1,1]]", "[]"))));
        Assert.Equal(["units[1].health"], DifferingFields(Parse(Base), Parse(Base.Replace("\"sees\":[],\"health\":5", "\"sees\":[]"))));
        Assert.Equal(["units.ids"], DifferingFields(Parse(Base), Parse(Base.Replace("\"id\":2", "\"id\":4"))));
        Assert.Equal(["units.ids"], DifferingFields(Parse(Base), Parse("""{"turn":1,"units":[],"items":[{"id":3,"slot":"A"}],"discovered":[[1,1]]}""")));
        Assert.Equal(["items"], DifferingFields(Parse(Base), Parse("""{"turn":1,"units":[{"id":1,"sees":[],"health":5},{"id":2,"sees":[1],"health":5}],"discovered":[[1,1]]}""")));
    }

    /// <summary>The fields of the record that differ, by name: <c>units[&lt;id&gt;].&lt;field&gt;</c> and <c>items[&lt;id&gt;].&lt;field&gt;</c> for the unit or item that differs in it (<c>units.ids</c> when the ids themselves differ), the others whole.</summary>
    internal static string[] DifferingFields(JsonElement reference, JsonElement port)
    {
        var fields = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var property in reference.EnumerateObject())
        {
            if (!port.TryGetProperty(property.Name, out var other))
            {
                fields.Add(property.Name);
                continue;
            }
            if (property.Name is "units" or "items")
            {
                var left = property.Value.EnumerateArray().ToArray();
                var right = other.EnumerateArray().ToArray();
                if (left.Length != right.Length || !left.Zip(right).All(static pair => pair.First.GetProperty("id").GetInt32() == pair.Second.GetProperty("id").GetInt32()))
                    fields.Add(property.Name + ".ids");
                foreach (var (a, b) in left.Zip(right).Where(static pair => pair.First.GetProperty("id").GetInt32() == pair.Second.GetProperty("id").GetInt32()))
                    foreach (var field in a.EnumerateObject())
                        if (!b.TryGetProperty(field.Name, out var counterpart) || CanonicalJson.Normalize(System.Text.Encoding.UTF8.GetBytes(field.Value.GetRawText())) != CanonicalJson.Normalize(System.Text.Encoding.UTF8.GetBytes(counterpart.GetRawText())))
                            fields.Add($"{property.Name}[{a.GetProperty("id").GetInt32()}].{field.Name}");
            }
            else if (CanonicalJson.Normalize(System.Text.Encoding.UTF8.GetBytes(property.Value.GetRawText())) != CanonicalJson.Normalize(System.Text.Encoding.UTF8.GetBytes(other.GetRawText())))
            {
                fields.Add(property.Name);
            }
        }
        return [.. fields];
    }

    private static (Oxce.Mods.Rulesets.Content.RuntimeContent Content, OxceSaveLoadOptions Options) PrivateContent(string family)
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        var (master, addOn) = Mods(family);
        var (content, _, options) = PrivateBattleSaveTests.Load(installation, master, addOn);
        return (content, options);
    }

    /// <summary>The master and add-on the port loads for a family; the scenario names the same ones to the reference, so the two sides play the same mods.</summary>
    private static (string Master, string AddOn) Mods(string family) =>
        family switch { "vanilla-ufo" => ("xcom1", "-"), "vanilla-tftd" => ("xcom2", "-"), _ => ("40k", "40k_ROSIGMA_edits") };

    private static void AssertScenarioNamesTheLoadedMods(BattleOracleRecord.Scenario scenario, string family)
    {
        var (master, addOn) = Mods(family);
        Assert.Equal(master, scenario.Master);
        Assert.Equal(addOn == "-" ? [] : new[] { addOn }, scenario.Mods);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> VerifiedInstallations = new(StringComparer.Ordinal);

    /// <summary>
    /// The staged installation holds the files of its content manifest (<c>.oxce-private-install-manifest.json</c>, which the oracle's manifest pins) for the folders the scenario's mods
    /// load: every file under them exists with its size, and the SHA-256 of every file up to 2 MB (the rulesets, maps and tables; the larger ones are media) matches.
    /// </summary>
    private static void VerifyInstallation(string installation, BattleOracleRecord.Scenario scenario)
    {
        string[] prefixes = ["common/", scenario.Master == "xcom2" ? "TFTD/" : "UFO/", .. new[] { scenario.Master }.Concat(scenario.Mods).SelectMany(static id => new[] { $"standard/{id}/", $"user/mods/{id}/" })];
        VerifiedInstallations.GetOrAdd(string.Join('|', prefixes), _ =>
        {
            using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(installation, ".oxce-private-install-manifest.json")));
            var files = manifest.RootElement.GetProperty("files").EnumerateArray()
                .Select(static file => (Path: file.GetProperty("path").GetString()!, Bytes: file.GetProperty("bytes").GetInt64(), Sha: file.GetProperty("sha256").GetString()!))
                .Where(file => prefixes.Any(prefix => file.Path.StartsWith(prefix, StringComparison.Ordinal))).ToArray();
            Assert.NotEmpty(files);
            var wrong = new System.Collections.Concurrent.ConcurrentBag<string>();
            Parallel.ForEach(files, file =>
            {
                var path = Path.Combine(installation, file.Path);
                if (!File.Exists(path) || new FileInfo(path).Length != file.Bytes) { wrong.Add(file.Path); return; }
                if (file.Bytes <= 2_000_000 && !string.Equals(FileDigest.Calculate(path).Sha256, file.Sha, StringComparison.OrdinalIgnoreCase)) wrong.Add(file.Path);
            });
            Assert.True(wrong.IsEmpty, "The staged installation differs from its manifest: " + string.Join(", ", wrong.Order().Take(5)));
            return "ok";
        });
    }
}
