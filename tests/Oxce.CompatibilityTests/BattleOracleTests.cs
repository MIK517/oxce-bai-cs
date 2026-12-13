using System.Text.Json;
using System.Reflection;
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
    /// <summary>The options the harness overrides (the presentation options, which the port does not read, and <c>battleAutoEnd</c>, which both sides play off, and on for the auto-end outcomes (S19j)) and the flag it sets, which the scenario names apart from the save's snapshot.</summary>
    private static readonly string[] OverrideKeys = ["battleXcomSpeed", "battleAlienSpeed", "skipNextTurnScreen", "displayWidth", "displayHeight", "geoscapeScale", "battlescapeScale", "battleAutoEnd"];

    private static readonly string[] BattleOptionIds = ["strafe", "alienBleeding", "battleExplosionHeight", "sneakyAI", "battleRealisticAccuracy", "oxceEnableOffCentreShooting", "battleRealisticImprovedAimed", "battleRealisticImprovedLof", "battleRealisticCoverEfficiency", "battleRealisticShotDispersion"];

    private const string RecommendedFlag = "oxceRecommendedOptionsWereSet";

    /// <summary>
    /// One disagreement the port has with the oracle that this slice leaves (the plan's disagreement rule): the oracle, the record's field, its cause and the slice that closes it. It is not a mask: an
    /// entry that no longer disagrees fails <see cref="TheBattleRecordEqualsTheOracleExceptWhereAKnownDisagreementNamesIt"/>, and S20 requires the list empty.
    /// </summary>
    internal sealed record KnownDisagreement(string Oracle, string Field, string Cause, string FollowUp);

    /// <summary>
    /// The list is empty since S19f2 (the realistic cursor at an unseen 2x2 unit took its target tile before <c>getOriginVoxel</c> moved the target, as <c>Map::drawTerrain</c> takes it after); S20 requires it empty.
    /// </summary>
    internal static readonly KnownDisagreement[] KnownDisagreements =
    [
    ];

    /// <summary>The eight active-battle saves of the corpus and the eight generated deployments (S19e): the family folder (and, for a deployment, its folder) and the file name. A save's oracle is named by <see cref="OracleOf"/>.</summary>
    internal static (string Family, string Save)[] AllSaves() =>
    [
        ("vanilla-ufo", "_autobattle_.asav"), ("vanilla-ufo", "battlescape 2.sav"), ("vanilla-ufo", "battlescape.sav"),
        ("vanilla-tftd", "battlescape 1.sav"), ("vanilla-tftd", "battlescape 2.sav"),
        ("modded/rosigma", "_autobattle_.asav"), ("modded/rosigma", "battlescape 1.sav"), ("modded/rosigma", "battlescape 2.sav"),
        // S19e: the saves the port generated for the representative deployments (PrivateBattleDeploymentSaveTests).
        .. PrivateBattleDeploymentSaveTests.Deployments.Select(static deployment => (deployment.Family, deployment.Save)),
    ];

    /// <summary>The saves of <see cref="AllSaves"/> whose name the pattern selects (S19k: <see cref="BattleOracleRun.Selects"/>, every one without a pattern).</summary>
    internal static (string Family, string Save)[] SavesSelectedBy(string? pattern) => [.. AllSaves().Where(entry => BattleOracleRun.Selects(BattleOracleRun.NameOf(entry.Family, entry.Save), pattern))];

    /// <summary>The saves the run selects (<c>OXCE_ORACLE</c>).</summary>
    public static TheoryData<string, string> Saves()
    {
        var data = new TheoryData<string, string>();
        foreach (var (family, save) in SavesSelectedBy(BattleOracleRun.Pattern)) data.Add(family, save);
        return data;
    }

    /// <summary>The oracle's name, as the capture script derives it from the save's path under the corpus.</summary>
    internal static string OracleOf(string family, string save) => "battle-oracle-" + BattleOracleRun.NameOf(family, save);

    internal static string SavePath(string family, string save) => PrivateBattleDeploymentSaveTests.IsDeployment(save)
        ? PrivateBattleDeploymentSaveTests.PathOf(PrivateBattleDeploymentSaveTests.Deployments.Single(deployment => deployment.Family == family && deployment.Save == save))
        : TestFixtures.RepositoryPath("fixtures", "private", "saves", family.Replace('/', Path.DirectorySeparatorChar), "battlescape", save);

    internal static BattleOracleRecord.Scenario ScenarioOf(string oracle) =>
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

    [Theory(SkipTestWithoutData = true)]
    [Trait(BattleOracleRun.Trait, BattleOracleRun.Category)]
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
        Assert.Equal(["battleXcomSpeed: 1", "battleAlienSpeed: 1", "skipNextTurnScreen: true", "displayWidth: 640", "displayHeight: 400", "geoscapeScale: 0", "battlescapeScale: 0", "battleAutoEnd: false"], scenario.Overrides);
        Assert.Equal(["prime", "kneel", "turn", "walk", "door", "updown", "reserve", "kneelreserve", "endturn"], scenario.Steps);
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

    [Theory(SkipTestWithoutData = true)]
    [Trait(BattleOracleRun.Trait, BattleOracleRun.Category)]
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
        AssertOnlyKnownDifferences(oracle, DifferingFields(expected.RootElement.GetProperty("battle"), actual.RootElement, LoadPanics(expected.RootElement)), KnownDisagreements);
    }

    /// <summary>
    /// S19b: the legal actions of every player unit equal the reference's (<c>legalRecord</c> of the harness): the panel's buttons, the reachable tiles with their costs, the previewed paths
    /// with the time units and energy left on each step, the action menu of each hand and the skill menu. The ones the port disagrees on are listed in <see cref="KnownDisagreements"/>
    /// (<c>legal[&lt;unit&gt;].&lt;field&gt;</c>), as the battle record's are.
    /// </summary>
    [Theory(SkipTestWithoutData = true)]
    [Trait(BattleOracleRun.Trait, BattleOracleRun.Category)]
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
        AssertOnlyKnownDifferences(oracle, DifferingLegal(reference, actual.RootElement, LoadPanics(expected.RootElement)), KnownDisagreements, "legal");
    }

    /// <summary>
    /// S19c: the transitions after each deterministic command of the player's turn (<c>transitionsRecord</c> of the harness: kneel, turn, walk, up or down, and the end of the turn through the hostile
    /// turn), compared after <see cref="DifferingTransitions"/>'s masks. The ones the port disagrees on are listed in <see cref="KnownDisagreements"/> (<c>transitions[&lt;step&gt;].&lt;field&gt;</c>).
    /// </summary>
    [Theory(SkipTestWithoutData = true)]
    [Trait(BattleOracleRun.Trait, BattleOracleRun.Category)]
    [MemberData(nameof(Saves))]
    public void TheTransitionsEqualTheOracleAfterTheMasksExceptWhereAKnownDisagreementNamesIt(string family, string save)
    {
        var oracle = OracleOf(family, save);
        using var expected = TestFixtures.ReadVerifiedExpected(oracle, privateOracle: true);
        var scenario = ScenarioOf(oracle);
        var (content, loadOptions) = PrivateContent(family);
        var userOptions = BattleOracleRecord.UserOptionsOf(scenario, content);
        var loaded = OxceSaveAdapter.LoadFile(SavePath(family, save), content, new SplitMix64RandomSource(1), loadOptions with { UserOptions = userOptions });
        // The reference recalculates every unit's view before the steps (fovRecord: the full view at the unit's own tile, and the tiles only from the sampled ones), and so does the port.
        BattleOracleRecord.BuildFov(BattleStartTests.Battle(loaded.Campaign));
        var before = JsonDocument.Parse(BattleOracleRecord.Build(BattleStartTests.Battle(loaded.Campaign))).RootElement.Clone();
        using var actual = JsonDocument.Parse(BattleOracleRecord.BuildTransitions(loaded.Campaign, scenario.Steps));
        var reference = expected.RootElement.GetProperty("transitions");
        // A battle that ended on an earlier step stops both records there: a different count is named by DifferingTransitions.
        Assert.True(scenario.Steps.Count > 0 && reference.GetArrayLength() > 0, "The oracle records no transitions.");
        AssertOnlyKnownDifferences(oracle, DifferingTransitions(expected.RootElement.GetProperty("battle"), before, reference, actual.RootElement, LoadPanics(expected.RootElement)), KnownDisagreements, "transitions");
    }

    /// <summary>
    /// S19c: a full recalculation of each unit's field of view sees the tiles the reference sees (<c>fovRecord</c> of the harness): the tile indexes by unit ID, compared as whole lists, named <c>fov[&lt;unit&gt;]</c>.
    /// </summary>
    [Theory(SkipTestWithoutData = true)]
    [Trait(BattleOracleRun.Trait, BattleOracleRun.Category)]
    [MemberData(nameof(Saves))]
    public void TheFieldOfViewOfEveryUnitEqualsTheOracleExceptWhereAKnownDisagreementNamesIt(string family, string save)
    {
        var oracle = OracleOf(family, save);
        using var expected = TestFixtures.ReadVerifiedExpected(oracle, privateOracle: true);
        var scenario = ScenarioOf(oracle);
        var (content, loadOptions) = PrivateContent(family);
        var userOptions = BattleOracleRecord.UserOptionsOf(scenario, content);
        var loaded = OxceSaveAdapter.LoadFile(SavePath(family, save), content, new SplitMix64RandomSource(1), loadOptions with { UserOptions = userOptions });
        using var actual = JsonDocument.Parse(BattleOracleRecord.BuildFov(BattleStartTests.Battle(loaded.Campaign)));
        var reference = expected.RootElement.GetProperty("fov");
        Assert.True(reference.GetProperty("units").GetArrayLength() > 1, "The oracle records no field of view.");
        AssertOnlyKnownDifferences(oracle, DifferingFov(reference, actual.RootElement, LoadPanics(expected.RootElement)), KnownDisagreements, "fov");
    }

    /// <summary>The field of view record's differing units by name: <c>fov[&lt;unit&gt;]</c> for a unit whose tile list differs, <c>fov.units</c> when the units themselves differ.</summary>
    internal static string[] DifferingFov(JsonElement reference, JsonElement port, IReadOnlySet<int>? panicked = null)
    {
        var left = reference.GetProperty("units").EnumerateArray().ToArray();
        var right = port.GetProperty("units").EnumerateArray().ToArray();
        if (left.Length != right.Length || !left.Zip(right).All(static pair => pair.First.GetProperty("unit").GetInt32() == pair.Second.GetProperty("unit").GetInt32())) return ["fov.units"];
        var names = new List<string>();
        var (cacheOne, cacheOther) = (reference.GetProperty("cache").EnumerateArray().ToArray(), port.GetProperty("cache").EnumerateArray().ToArray());
        if (cacheOne.Length != cacheOther.Length) names.Add("fov.cache");
        var blocks = reference.GetProperty("cache").EnumerateArray().Zip(port.GetProperty("cache").EnumerateArray()).Select(static (pair, tile) => (Tile: tile, Same: pair.First.GetRawText() == pair.Second.GetRawText())).Where(static entry => !entry.Same).Select(static entry => entry.Tile).ToArray();
        if (blocks.Length > 0) names.Add("fov.cache[" + string.Join(",", blocks.Take(8)) + "]");
        return [.. names, .. left.Zip(right).Where(pair => panicked?.Contains(pair.First.GetProperty("unit").GetInt32()) != true && (pair.First.GetProperty("tiles").GetRawText() != pair.Second.GetProperty("tiles").GetRawText() || (panicked is not { Count: > 0 } && pair.First.GetProperty("from").GetRawText() != pair.Second.GetProperty("from").GetRawText()))).Select(static pair => $"fov[{pair.First.GetProperty("unit").GetInt32()}]").Order(StringComparer.Ordinal)];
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

    [Fact]
    public void TheLoadPanicMaskComparesAPanickedUnitByIdAndDropsTheRecordsItsFlightChanges()
    {
        static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;
        const string Base = """{"turn":2,"units":[{"id":6,"sees":[],"health":5,"position":[1,1,0]},{"id":7,"sees":[],"health":5,"position":[2,1,0]}],"items":[{"id":3,"slot":"A"}],"discovered":[[1,1]],"selected":6}""";
        // Without a mask every difference is named; a record without a panicking unit has no mask.
        var moved = Base.Replace("[2,1,0]", "[4,4,0]").Replace("\"sees\":[]},{\"id\":7", "\"sees\":[]},{\"id\":7").Replace("\"A\"", "\"B\"").Replace("[[1,1]]", "[]").Replace("\"selected\":6", "\"selected\":7").Replace("\"sees\":[],\"health\":5,\"position\":[1", "\"sees\":[7],\"health\":5,\"position\":[1");
        Assert.Equal(["discovered", "items[3].slot", "selected", "units[6].sees", "units[7].position"], DifferingFields(Parse(Base), Parse(moved)));
        Assert.Equal(["discovered", "items[3].slot", "selected", "units[6].sees", "units[7].position"], DifferingFields(Parse(Base), Parse(moved), new HashSet<int>()));
        Assert.Empty(LoadPanics(Parse("""{"turn":1}""")));
        Assert.Equal([7], LoadPanics(Parse("""{"loadPanics":[7]}""")));
        // Unit 7 panicked: its fields, every unit's sees, the items, the discovered tiles and the selection are not compared.
        Assert.Empty(DifferingFields(Parse(Base), Parse(moved), new HashSet<int> { 7 }));
        // The mask is by ID: another unit's field, the turn and a missing unit are still named, and the panicked one's ID must still match.
        Assert.Equal(["turn", "units[6].health"], DifferingFields(Parse(Base), Parse(moved.Replace("\"turn\":2", "\"turn\":3").Replace("\"health\":5,\"position\":[1", "\"health\":6,\"position\":[1")), new HashSet<int> { 7 }));
        Assert.Equal(["units.ids"], DifferingFields(Parse(Base), Parse(moved.Replace("\"id\":7", "\"id\":8")), new HashSet<int> { 7 }));
        // The legal record: the panicked unit's reachable tiles, paths and hands are not compared, its other fields and every other unit's are.
        const string Legal = """[{"unit":6,"walk":true,"reachable":[[1,1,0,0,0]],"paths":[],"hands":[]},{"unit":7,"walk":true,"reachable":[[2,1,0,0,0]],"paths":[],"hands":[]}]""";
        var changed = Legal.Replace("[[2,1,0,0,0]]", "[]").Replace("\"paths\":[],\"hands\":[]}]", "\"paths\":[[1]],\"hands\":[1]}]");
        Assert.Equal(["legal[7].hands", "legal[7].paths", "legal[7].reachable"], DifferingLegal(Parse(Legal), Parse(changed)));
        Assert.Empty(DifferingLegal(Parse(Legal), Parse(changed), new HashSet<int> { 7 }));
        Assert.Equal(["legal[7].walk"], DifferingLegal(Parse(Legal), Parse(changed.Replace("\"unit\":7,\"walk\":true", "\"unit\":7,\"walk\":false")), new HashSet<int> { 7 }));
        Assert.Empty(DifferingLegal(Parse(Legal), Parse(changed.Replace("[[1,1,0,0,0]]", "[]")), new HashSet<int> { 7 }));
        Assert.Equal(["legal[6].walk"], DifferingLegal(Parse(Legal), Parse(changed.Replace("\"unit\":6,\"walk\":true", "\"unit\":6,\"walk\":false")), new HashSet<int> { 7 }));
        Assert.Equal(["legal[6].reachable"], DifferingLegal(Parse(Legal), Parse(changed.Replace("[[1,1,0,0,0]]", "[]")), new HashSet<int>()).Where(static name => name.StartsWith("legal[6]", StringComparison.Ordinal)).ToArray());
    }

    [Fact]
    public void TheTransitionMasksTreatATouchedUnitAsTouchedFromThenOnAndNameWhatIsLeft()
    {
        static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;
        static string Unit(int id, int faction, string position, int health, int armor = 5, int energy = 60, int timeUnits = 40) =>
            $$"""{"id":{{id}},"faction":{{faction}},"status":0,"position":{{position}},"direction":0,"timeUnits":{{timeUnits}},"energy":{{energy}},"health":{{health}},"stun":0,"armor":[{{armor}}],"sees":[]}""";
        static string Battle(int turn, params string[] units) => $$"""{"turn":{{turn}},"side":0,"units":[{{string.Join(",", units)}}],"items":[],"discovered":[[1,1]],"selected":1}""";
        static string Step(string name, string battle) => $$"""{"step":"{{name}}","unit":1,"target":[0,0,0],"battle":{{battle}}}""";
        static JsonElement Steps(params string[] steps) => Parse("[" + string.Join(",", steps) + "]");
        var initial = Parse(Battle(1, Unit(1, 0, "[1,1,0]", 30), Unit(2, 0, "[2,1,0]", 30), Unit(3, 1, "[5,5,0]", 30)));
        var none = new HashSet<int>();
        // Each side is compared with its own previous record: the unit the port's reaction fire hit in step one keeps its armor in step two, and is named in neither.
        var hitOnPort = Steps(Step("kneel", Battle(1, Unit(1, 0, "[1,1,0]", 30, armor: 3), Unit(2, 0, "[2,1,0]", 30), Unit(3, 1, "[5,5,0]", 30))), Step("turn", Battle(1, Unit(1, 0, "[1,1,0]", 30, armor: 3), Unit(2, 0, "[2,1,0]", 30), Unit(3, 1, "[5,5,0]", 30))));
        var clean = Steps(Step("kneel", Battle(1, Unit(1, 0, "[1,1,0]", 30), Unit(2, 0, "[2,1,0]", 30), Unit(3, 1, "[5,5,0]", 30))), Step("turn", Battle(1, Unit(1, 0, "[1,1,0]", 30), Unit(2, 0, "[2,1,0]", 30), Unit(3, 1, "[5,5,0]", 30))));
        Assert.Empty(DifferingTransitions(initial, initial, clean, hitOnPort, none));
        // A unit that differs without a draw behind it is named: unit 2's health in the second step in the port only.
        var unexplained = Steps(Step("kneel", Battle(1, Unit(1, 0, "[1,1,0]", 30), Unit(2, 0, "[2,1,0]", 30), Unit(3, 1, "[5,5,0]", 30))), Step("turn", Battle(1, Unit(1, 0, "[1,1,0]", 30), Unit(2, 0, "[2,1,0]", 30, energy: 59), Unit(3, 1, "[5,5,0]", 30))));
        Assert.Equal(["transitions[turn].units[2].energy"], DifferingTransitions(initial, initial, clean, unexplained, none));
        // The unit a panic moved at the load is touched from the first step on.
        Assert.Empty(DifferingTransitions(initial, initial, clean, unexplained, new HashSet<int> { 2 }));
        // A unit one side lacks after the step, and the unit lacking from both: see TheTransitionMasksNameTheStepFieldsAndLetAUnitOneSideGainedPassOnlyWithAKnockout.
        var without = Steps(Step("endturn", Battle(2, Unit(1, 0, "[1,1,0]", 30), Unit(2, 0, "[2,1,0]", 30), Unit(3, 1, "[5,5,0]", 30))));
        Assert.Equal(["transitions[endturn].record"], DifferingTransitions(initial, initial, Steps(Step("endturn", Battle(2, Unit(1, 0, "[1,1,0]", 30), Unit(3, 1, "[5,5,0]", 30)))), without, none));
        // At the end of the turn a player unit that moved in either side (a panic) is touched, and one that did not has its time units and energy compared.
        var movedOnPort = Steps(Step("endturn", Battle(2, Unit(1, 0, "[1,1,0]", 30), Unit(2, 0, "[4,4,0]", 30, energy: 20, timeUnits: 0), Unit(3, 1, "[5,5,0]", 30))));
        Assert.Empty(DifferingTransitions(initial, initial, without, movedOnPort, none));
        var tired = Steps(Step("endturn", Battle(2, Unit(1, 0, "[1,1,0]", 30, energy: 20), Unit(2, 0, "[2,1,0]", 30), Unit(3, 1, "[5,5,0]", 30))));
        Assert.Equal(["transitions[endturn].units[1].energy"], DifferingTransitions(initial, initial, without, tired, none));
    }

    private static JsonElement ParseJson(string json) => JsonDocument.Parse(json).RootElement;

    private static string TransitionUnit(int id, int faction, string position = "[1,1,0]", int health = 30, int armor = 5, int energy = 60, int timeUnits = 40, int status = 0, int stun = 0, string sees = "[]", int direction = 0, int morale = 100) =>
        $$"""{"id":{{id}},"faction":{{faction}},"status":{{status}},"position":{{position}},"direction":{{direction}},"timeUnits":{{timeUnits}},"energy":{{energy}},"health":{{health}},"stun":{{stun}},"armor":[{{armor}}],"sees":{{sees}},"morale":{{morale}}}""";

    private static string TransitionBattle(int turn, params string[] units) =>
        $$"""{"turn":{{turn}},"side":0,"units":[{{string.Join(",", units)}}],"items":[],"discovered":[[1,1]],"selected":1}""";

    private static string TransitionStep(string name, string battle) => $$"""{"step":"{{name}}","unit":1,"target":[0,0,0],"battle":{{battle}}}""";

    private static JsonElement TransitionSteps(params string[] steps) => ParseJson("[" + string.Join(",", steps) + "]");

    [Fact]
    public void TheTransitionMasksCompareTheReserveTheItemAndTheFuseOfEveryStepEvenWhenAHitTouchedAUnit()
    {
        var none = new HashSet<int>();
        var initial = ParseJson(TransitionBattle(1, TransitionUnit(1, 0), TransitionUnit(2, 0, "[2,1,0]")));
        // A step as the harness writes it: the reserve it set, the item it primed and that item's fuse.
        JsonElement Step(string name, string reserve = "[0,0]", int item = -1, int fuse = -1, int armor = 5) => TransitionSteps(
            $$"""{"step":"{{name}}","unit":1,"target":[0,0,0],"reserve":{{reserve}},"item":{{item}},"fuse":{{fuse}},"battle":{{TransitionBattle(1, TransitionUnit(1, 0, armor: armor), TransitionUnit(2, 0, "[2,1,0]"))}}}""");
        Assert.Empty(DifferingTransitions(initial, initial, Step("prime", "[3,1]", 7, 2), Step("prime", "[3,1]", 7, 2), none));
        Assert.Equal(["transitions[reserve].reserve"], DifferingTransitions(initial, initial, Step("reserve", "[3,0]"), Step("reserve", "[0,0]"), none));
        Assert.Equal(["transitions[kneelreserve].reserve"], DifferingTransitions(initial, initial, Step("kneelreserve", "[3,1]"), Step("kneelreserve", "[3,0]"), none));
        Assert.Equal(["transitions[prime].fuse"], DifferingTransitions(initial, initial, Step("prime", "[0,0]", 7, 2), Step("prime", "[0,0]", 7, -1), none));
        Assert.Equal(["transitions[prime].item"], DifferingTransitions(initial, initial, Step("prime", "[0,0]", 7, 2), Step("prime", "[0,0]", 8, 2), none));
        // A unit a hit touched hides the unit's fields, not the reserve and the fuse.
        Assert.Equal(["transitions[prime].fuse"], DifferingTransitions(initial, initial, Step("prime", "[0,0]", 7, 2, armor: 3), Step("prime", "[0,0]", 7, 3, armor: 2), none));
    }

    [Fact]
    public void ACasualtyInOneSideMasksTheMoraleItCausesAndLetsTheLaterStepsBeComparedByTheirUnitFreeFields()
    {
        var none = new HashSet<int>();
        var initial = ParseJson(TransitionBattle(1, TransitionUnit(1, 0), TransitionUnit(2, 0, "[2,1,0]")));
        static string Unit(int id, int morale, int status = 0, int health = 30, int energy = 60, int timeUnits = 40, string? position = null) =>
            TransitionUnit(id, 0, position ?? (id == 1 ? "[1,1,0]" : "[2,1,0]"), health: health, status: status, energy: energy, timeUnits: timeUnits, morale: morale);
        static string Step(string name, string reserve, params string[] units) =>
            TransitionStep(name, TransitionBattle(1, units)).Replace("\"target\":[0,0,0],", $"\"target\":[0,0,0],\"reserve\":{reserve},");
        JsonElement Steps(string first, string second, string firstReserve = "[0,0]", string secondReserve = "[0,0]") =>
            TransitionSteps(Step("kneel", firstReserve, first.Split('|')), Step("turn", secondReserve, second.Split('|')));
        var alive = Unit(1, 100) + "|" + Unit(2, 100);
        var fallen = Unit(1, 100, status: 6, health: 0) + "|" + Unit(2, 90);
        var knocked = Unit(1, 100, status: 7) + "|" + Unit(2, 90);
        // A unit that fell in the port only, or in the reference only (a death, or a knockout): the morale of the others follows, and the next step's units are of another squad.
        Assert.Empty(DifferingTransitions(initial, initial, Steps(alive, alive), Steps(fallen, fallen.Replace("\"energy\":60", "\"energy\":50")), none));
        Assert.Empty(DifferingTransitions(initial, initial, Steps(fallen, fallen.Replace("\"energy\":60", "\"energy\":50")), Steps(alive, alive), none));
        Assert.Empty(DifferingTransitions(initial, initial, Steps(knocked, knocked), Steps(alive, alive), none));
        Assert.Empty(DifferingTransitions(initial, initial, Steps(alive, alive), Steps(knocked, knocked), none));
        Assert.Empty(DifferingTransitions(initial, initial, Steps(alive, alive), TransitionSteps(Step("kneel", "[0,0]", fallen.Split('|')), Step("turn", "[0,0]", fallen.Split('|')).Replace("\"unit\":1,", "\"unit\":2,")), none));
        // The casualty masks the morale only: the other fields of the step's units are compared (the actor's time units and the position here), in either side.
        Assert.Equal(["transitions[kneel].units[2].timeUnits"], DifferingTransitions(initial, initial, Steps(alive, alive), Steps(Unit(1, 100, status: 6, health: 0) + "|" + Unit(2, 90, timeUnits: 39), alive), none));
        Assert.Equal(["transitions[kneel].units[2].position"], DifferingTransitions(initial, initial, Steps(Unit(1, 100, status: 7) + "|" + Unit(2, 90, position: "[3,3,0]"), alive), Steps(alive, alive), none));
        // After the divergence the later steps compare what no unit decides: the reserve (and the turn and side), not the unit, the target or the units' fields.
        Assert.Equal(["transitions[turn].reserve"], DifferingTransitions(initial, initial, Steps(alive, alive), Steps(fallen, fallen, secondReserve: "[9,1]"), none));
        Assert.Equal(["transitions[turn].reserve"], DifferingTransitions(initial, initial, Steps(fallen, fallen, secondReserve: "[9,1]"), Steps(alive, alive), none));
        // The same difference of morale with no casualty is named, and a casualty in both sides leaves the morale and the later steps compared.
        Assert.Equal(["transitions[kneel].units[2].morale"], DifferingTransitions(initial, initial, Steps(alive, alive), Steps(Unit(1, 100) + "|" + Unit(2, 90), alive), none));
        Assert.Equal(["transitions[kneel].units[2].morale"], DifferingTransitions(initial, initial, Steps(fallen, fallen), Steps(Unit(1, 100, status: 6, health: 0) + "|" + Unit(2, 80), fallen), none));
        var otherTarget = TransitionSteps(Step("kneel", "[0,0]", fallen.Split('|')), Step("turn", "[0,0]", fallen.Split('|')).Replace("\"target\":[0,0,0]", "\"target\":[1,1,1]"));
        Assert.Equal(["transitions[turn].target"], DifferingTransitions(initial, initial, Steps(fallen, fallen), otherTarget, none));
        Assert.Empty(DifferingTransitions(initial, initial, Steps(fallen, fallen), Steps(fallen, fallen), none));
    }

    [Fact]
    public void ACasualtyInTheEndOfTheTurnStillLeavesTheRecoveryOfTheUntouchedUnitsCompared()
    {
        var none = new HashSet<int>();
        var initial = ParseJson(TransitionBattle(1, TransitionUnit(1, 0), TransitionUnit(2, 0, "[2,1,0]")));
        JsonElement Steps(int status, int energyOfTwo) => TransitionSteps(TransitionStep("endturn", TransitionBattle(2, TransitionUnit(1, 0, status: status, health: status == 0 ? 30 : 0), TransitionUnit(2, 0, "[2,1,0]", energy: energyOfTwo))));
        // A unit lost in the hostile turn of the port only: the other unit's energy is a recovery, no draw, and a difference is named.
        Assert.Equal(["transitions[endturn].units[2].energy"], DifferingTransitions(initial, initial, Steps(0, 60), Steps(6, 59), none));
        Assert.Equal(["transitions[endturn].units[2].energy"], DifferingTransitions(initial, initial, Steps(7, 59), Steps(0, 60), none));
        Assert.Empty(DifferingTransitions(initial, initial, Steps(0, 60), Steps(6, 60), none));
    }

    [Fact]
    public void TheTransitionMasksCompareTheClosedDoorsOfTheWalkingSteps()
    {
        var none = new HashSet<int>();
        var initial = ParseJson(TransitionBattle(1, TransitionUnit(1, 0), TransitionUnit(2, 0, "[2,1,0]")));
        JsonElement Step(string name, int doors) => TransitionSteps(
            $$"""{"step":"{{name}}","unit":1,"target":[0,0,0],"reserve":[0,0],"item":-1,"fuse":-1,"doors":{{doors}},"battle":{{TransitionBattle(1, TransitionUnit(1, 0), TransitionUnit(2, 0, "[2,1,0]"))}}}""");
        Assert.Empty(DifferingTransitions(initial, initial, Step("door", 16), Step("door", 16), none));
        Assert.Equal(["transitions[door].doors"], DifferingTransitions(initial, initial, Step("door", 16), Step("door", 18), none));
        Assert.Equal(["transitions[walk].doors"], DifferingTransitions(initial, initial, Step("walk", 16), Step("walk", 18), none));
        // The hostile turn opens doors by draws: no count there.
        Assert.Empty(DifferingTransitions(initial, initial, Step("endturn", 16), Step("endturn", 18), none));
    }

    [Fact]
    public void TheTransitionMasksNameAHostileUnitThatMovedOrSpentTimeInOneSideAndHideAReactorOrAHostileTurnMove()
    {
        var none = new HashSet<int>();
        string Base(int turn = 1, int hostileTime = 40, string hostilePosition = "[5,5,0]", int hostileDirection = 0, int playerDirection = 0) => TransitionBattle(turn, TransitionUnit(1, 0, direction: playerDirection), TransitionUnit(2, 0, "[2,1,0]"), TransitionUnit(3, 1, hostilePosition, timeUnits: hostileTime, direction: hostileDirection));
        var initial = ParseJson(Base());
        JsonElement One(string name, string battle) => TransitionSteps(TransitionStep(name, battle));
        // Outside the end of the turn a hostile unit that moved in one side only is named: whether a reaction happens is no draw.
        Assert.Equal(["transitions[kneel].units[3].position"], DifferingTransitions(initial, initial, One("kneel", Base()), One("kneel", Base(hostilePosition: "[6,5,0]")), none));
        Assert.Equal(["transitions[kneel].units[3].timeUnits"], DifferingTransitions(initial, initial, One("kneel", Base(hostileTime: 30)), One("kneel", Base()), none));
        Assert.Equal(["transitions[kneel].units[3].timeUnits"], DifferingTransitions(initial, initial, One("kneel", Base()), One("kneel", Base(hostileTime: 30)), none));
        // A reactor that spent time units in both sides is touched: its direction, which a shot turns, is not compared.
        Assert.Empty(DifferingTransitions(initial, initial, One("kneel", Base(hostileTime: 30)), One("kneel", Base(hostileTime: 20, hostileDirection: 3)), none));
        // S19e: a reactor that fired in one side only is a draw's consequence when the side where it did not fire had a player unit taken out (a kill ends the chain of reactors): touched, not named.
        // A hit that took no unit out, a kill in the side where it fired, and no hit at all name it.
        string Hit(int hostileTime, int armor, int status = 0) => TransitionBattle(1, TransitionUnit(1, 0, armor: armor, status: status), TransitionUnit(2, 0, "[2,1,0]"), TransitionUnit(3, 1, "[5,5,0]", timeUnits: hostileTime));
        Assert.Empty(DifferingTransitions(initial, initial, One("walk", Hit(30, 5)), One("walk", Hit(40, 3, 7)), none));
        Assert.Empty(DifferingTransitions(initial, initial, One("walk", Hit(40, 3, 7)), One("walk", Hit(30, 5)), none));
        Assert.Equal(["transitions[walk].units[3].timeUnits"], DifferingTransitions(initial, initial, One("walk", Hit(30, 3)), One("walk", Hit(40, 3)), none));
        Assert.Equal(["transitions[walk].units[3].timeUnits"], DifferingTransitions(initial, initial, One("walk", Hit(30, 3, 7)), One("walk", Hit(40, 5)), none));
        Assert.Equal(["transitions[walk].units[3].timeUnits"], DifferingTransitions(initial, initial, One("walk", Hit(30, 5)), One("walk", Hit(40, 5)), none));
        // In the hostile turn the hostile units' moves, facings and time units are draws, in either side; a player unit's flight (position or direction) too.
        Assert.Empty(DifferingTransitions(initial, initial, One("endturn", Base(2)), One("endturn", Base(2, hostilePosition: "[6,5,0]")), none));
        Assert.Empty(DifferingTransitions(initial, initial, One("endturn", Base(2, hostileDirection: 2)), One("endturn", Base(2)), none));
        Assert.Empty(DifferingTransitions(initial, initial, One("endturn", Base(2)), One("endturn", Base(2, hostileTime: 10)), none));
        Assert.Empty(DifferingTransitions(initial, initial, One("endturn", Base(2)), One("endturn", Base(2, playerDirection: 4)), none));
    }

    [Fact]
    public void AtTheEndOfTheTurnAPlayerUnitWhoseMoraleDiffersIsTouchedOnceAComradeWasHit()
    {
        var none = new HashSet<int>();
        string Turn(int armor, int morale, int status, int timeUnits) => TransitionBattle(2, TransitionUnit(1, 0, armor: armor), TransitionUnit(2, 0, "[2,1,0]", morale: morale, status: status, timeUnits: timeUnits), TransitionUnit(3, 1, "[5,5,0]"));
        var initial = ParseJson(Turn(5, 100, 0, 40));
        JsonElement One(string battle) => TransitionSteps(TransitionStep("endturn", battle));
        // Unit 1 was hit in the second side only, unit 2 panicked there: its status and time units are the draw's consequence.
        Assert.Empty(DifferingTransitions(initial, initial, One(Turn(5, 40, 0, 40)), One(Turn(3, 0, 8, 0)), none));
        // With no hit the panic is a difference, as is a unit whose morale is the same in both sides.
        Assert.Equal(["transitions[endturn].units[2].status", "transitions[endturn].units[2].timeUnits"], DifferingTransitions(initial, initial, One(Turn(5, 40, 0, 40)), One(Turn(5, 0, 8, 0)), none));
        Assert.Equal(["transitions[endturn].units[2].timeUnits"], DifferingTransitions(initial, initial, One(Turn(5, 40, 0, 40)), One(Turn(3, 40, 0, 0)), none));
        // A hostile unit that moved in the hostile turn is no hit: the panic stays named, and the observer reports no morale-touched unit.
        string Moved(int morale, int status, int timeUnits) => TransitionBattle(2, TransitionUnit(1, 0), TransitionUnit(2, 0, "[2,1,0]", morale: morale, status: status, timeUnits: timeUnits), TransitionUnit(3, 1, "[6,5,0]"));
        var seen = new List<string>();
        Assert.Equal(["transitions[endturn].units[2].status", "transitions[endturn].units[2].timeUnits"], DifferingTransitions(initial, initial, One(Moved(40, 0, 40)), One(Moved(0, 8, 0)), none, (step, touch) => seen.Add($"{step}:{touch.Panicked}")));
        Assert.Equal(["endturn:False"], seen);
        seen.Clear();
        DifferingTransitions(initial, initial, One(Turn(5, 40, 0, 40)), One(Turn(3, 0, 8, 0)), none, (step, touch) => seen.Add($"{step}:{touch.Panicked}"));
        Assert.Equal(["endturn:True"], seen);
    }

    [Fact]
    public void TheTransitionMasksCompareTheEndOfTheTurnsRecoveryOfAnUntouchedUnitAndDropTheRestOfTheRecordOnceAUnitIsTouched()
    {
        var none = new HashSet<int>();
        var initial = ParseJson(TransitionBattle(1, TransitionUnit(1, 0, stun: 3), TransitionUnit(2, 0, "[2,1,0]"), TransitionUnit(3, 1, "[5,5,0]")));
        JsonElement One(string name, string battle) => TransitionSteps(TransitionStep(name, battle));
        string Battle(int turn = 1, int health = 30, int stun = 0, int hostileEnergy = 60, int hostileHealth = 30, int armor = 5, string sees = "[]") =>
            TransitionBattle(turn, TransitionUnit(1, 0, health: health, stun: stun, armor: armor), TransitionUnit(2, 0, "[2,1,0]", sees: sees), TransitionUnit(3, 1, "[5,5,0]", energy: hostileEnergy, health: hostileHealth));
        // The end of the turn: the stun and the health of an untouched unit, a player's or a hostile one's, are compared; a hostile unit's energy is not.
        Assert.Equal(["transitions[endturn].units[1].stun"], DifferingTransitions(initial, initial, One("endturn", Battle(2, stun: 2)), One("endturn", Battle(2, stun: 1)), none));
        // A stun that rose is a hit (touched), one that fell is the recovery.
        Assert.Empty(DifferingTransitions(initial, initial, One("endturn", Battle(2, stun: 2)), One("endturn", Battle(2, stun: 5)), none));
        Assert.Equal(["transitions[endturn].units[1].health"], DifferingTransitions(initial, initial, One("endturn", Battle(2)), One("endturn", Battle(2, health: 28)), none));
        Assert.Equal(["transitions[endturn].units[3].health"], DifferingTransitions(initial, initial, One("endturn", Battle(2)), One("endturn", Battle(2, hostileHealth: 27)), none));
        Assert.Empty(DifferingTransitions(initial, initial, One("endturn", Battle(2)), One("endturn", Battle(2, hostileEnergy: 10)), none));
        // The units' sight and the whole record's fields are named in another step when nothing is touched; the end of the turn does not compare them.
        Assert.Equal(["transitions[turn].units[2].sees"], DifferingTransitions(initial, initial, One("turn", Battle()), One("turn", Battle(sees: "[3]")), none));
        Assert.Empty(DifferingTransitions(initial, initial, One("endturn", Battle(2)), One("endturn", Battle(2, sees: "[3]")), none));
        string WithItems(string battle) => battle.Replace("\"items\":[]", "\"items\":[{\"id\":9}]").Replace("\"discovered\":[[1,1]]", "\"discovered\":[]").Replace("\"selected\":1", "\"selected\":2");
        Assert.Equal(["transitions[turn].discovered", "transitions[turn].items", "transitions[turn].selected"], DifferingTransitions(initial, initial, One("turn", Battle()), One("turn", WithItems(Battle())), none));
        Assert.Empty(DifferingTransitions(initial, initial, One("endturn", Battle(2)), One("endturn", WithItems(Battle(2))), none));
        // A hit (an armor that changed, in either side) touches the unit: its fields are not compared, but another unit's sight of an untouched unit, the items and the discovered tiles are (C-M1).
        Assert.Equal(["transitions[turn].discovered", "transitions[turn].items", "transitions[turn].units[2].sees"], DifferingTransitions(initial, initial, One("turn", Battle(armor: 3)), One("turn", WithItems(Battle(health: 20, armor: 2, sees: "[3]"))), none));
        Assert.Empty(DifferingTransitions(initial, initial, One("turn", Battle(health: 20, armor: 3)), One("turn", Battle()), none));
        // Outside the end of the turn a health that fell is a hit too (an armor 0 unit's wound shows no armor).
        Assert.Empty(DifferingTransitions(initial, initial, One("turn", Battle(health: 20)), One("turn", Battle()), none));
    }

    /// <summary>
    /// Branch audit C-M1: a touch leaves out what it can change and no more. A hit on unit 1 hides unit 1's own fields, the other units' sight of unit 1 and the items unit 1 held, from then on; the other
    /// units' sight of untouched units, their items, the discovered tiles and the selection stay compared in that step and every later one. The discovered tiles are left out once a unit stood on another
    /// tile in the two sides, the items one side lacks once a unit fell, and the selection in a step where a unit fell or that selects a touched unit.
    /// </summary>
    [Fact]
    public void ATouchLeavesOutOnlyTheTouchedUnitsTheirSightAndItemsAndWhatAFallOrAMoveChanges()
    {
        var none = new HashSet<int>();
        const string Items = """[{"id":8,"owner":1,"slot":"A"},{"id":9,"owner":2,"slot":"A"}]""";
        string Battle(int armor = 5, string sees = "[3]", string items = Items, string discovered = "[[1,1]]", int selected = 1, int status = 0, string hostile = "[5,5,0]", int hostileTime = 40) =>
            TransitionBattle(1, TransitionUnit(1, 0, armor: armor, status: status, health: status == 0 ? 30 : 0), TransitionUnit(2, 0, "[2,1,0]", sees: sees), TransitionUnit(3, 1, hostile, timeUnits: hostileTime))
                .Replace("\"items\":[]", $"\"items\":{items}").Replace("\"discovered\":[[1,1]]", $"\"discovered\":{discovered}").Replace("\"selected\":1", $"\"selected\":{selected}");
        var initial = ParseJson(Battle());
        JsonElement Two(string first, string second) => TransitionSteps(TransitionStep("kneel", first), TransitionStep("turn", second));
        var hit = Battle(armor: 3);
        // The hit unit's own item and the other units' sight of it are not compared, in the step and after it.
        Assert.Empty(DifferingTransitions(initial, initial, Two(hit, hit), Two(Battle(armor: 2, sees: "[1,3]", items: Items.Replace("\"slot\":\"A\"}", "\"slot\":\"B\"}").Replace("\"owner\":2,\"slot\":\"B\"", "\"owner\":2,\"slot\":\"A\"")), Battle(armor: 2, sees: "[1,3]")), none));
        // A clean step after the hit compares an untouched unit's sight of an untouched unit, an untouched unit's item, the discovered tiles and the selection: a cumulative mask would hide them.
        Assert.Equal(["transitions[turn].units[2].sees"], DifferingTransitions(initial, initial, Two(hit, hit), Two(hit, Battle(armor: 3, sees: "[]")), none));
        Assert.Equal(["transitions[turn].items"], DifferingTransitions(initial, initial, Two(hit, hit), Two(hit, Battle(armor: 3, items: Items.Replace("\"owner\":2,\"slot\":\"A\"", "\"owner\":2,\"slot\":\"B\""))), none));
        Assert.Equal(["transitions[turn].discovered"], DifferingTransitions(initial, initial, Two(hit, hit), Two(hit, Battle(armor: 3, discovered: "[]")), none));
        Assert.Equal(["transitions[turn].selected"], DifferingTransitions(initial, initial, Two(hit, Battle(armor: 3, selected: 2)), Two(hit, Battle(armor: 3, selected: 3)), none));
        // A selection of the touched unit is not compared: unit 1 in one side.
        Assert.Empty(DifferingTransitions(initial, initial, Two(hit, Battle(armor: 3, selected: 2)), Two(hit, Battle(armor: 3, selected: 1)), none));
        // A unit that fell in both sides: from then on an item one side lacks (its corpse) is not compared, an item both hold is.
        var fallen = Battle(armor: 3, status: 6);
        Assert.Empty(DifferingTransitions(initial, initial, Two(fallen, fallen), Two(Battle(armor: 3, status: 6, items: Items.Replace("]", ",{\"id\":12,\"owner\":-1,\"slot\":\"ground\"}]")), fallen), none));
        Assert.Equal(["transitions[turn].items"], DifferingTransitions(initial, initial, Two(fallen, fallen), Two(fallen, Battle(armor: 3, status: 6, items: Items.Replace("\"owner\":2,\"slot\":\"A\"", "\"owner\":2,\"slot\":\"B\""))), none));
        Assert.Equal(["transitions[turn].items"], DifferingTransitions(initial, initial, Two(hit, hit), Two(hit, Battle(armor: 3, items: Items.Replace("]", ",{\"id\":12,\"owner\":-1,\"slot\":\"ground\"}]"))), none));
        // A reactor that stood on another tile in the two sides: the discovered tiles are not compared from then on, the rest is.
        var reacted = Battle(hostile: "[6,5,0]", hostileTime: 20);
        Assert.Empty(DifferingTransitions(initial, initial, Two(Battle(hostileTime: 20), Battle(hostileTime: 20)), Two(reacted, Battle(hostile: "[6,5,0]", hostileTime: 20, discovered: "[]")), none));
        Assert.Equal(["transitions[turn].units[2].sees"], DifferingTransitions(initial, initial, Two(Battle(hostileTime: 20), Battle(hostileTime: 20)), Two(reacted, Battle(hostile: "[6,5,0]", hostileTime: 20, sees: "[1,3]")), none));
    }

    [Fact]
    public void TheObserverGetsTheUnitsEachStepTouchedCumulativelyAndNothingForAStepThatEndedOrFollowsADivergence()
    {
        var none = new HashSet<int>();
        string Battle(int armor = 5, int status = 0) => TransitionBattle(1, TransitionUnit(1, 0), TransitionUnit(2, 0, "[2,1,0]", armor: armor, status: status), TransitionUnit(3, 1, "[5,5,0]"));
        var initial = ParseJson(Battle());
        var seen = new List<string>();
        void Observe(string step, StepTouch touch) => seen.Add($"{step}:{string.Join(",", touch.Touched.Order())}:{touch.Diverged}");
        var ended = """{"step":"endturn","unit":1,"target":[0,0,0],"ended":true}""";
        // A step that hit unit 2 in the reference only, a clean step after it (the touched unit stays touched), and a step that ended: the ended step is not observed.
        DifferingTransitions(initial, initial, TransitionSteps(TransitionStep("kneel", Battle(armor: 3)), TransitionStep("turn", Battle(armor: 3)), ended), TransitionSteps(TransitionStep("kneel", Battle()), TransitionStep("turn", Battle()), ended), none, Observe);
        Assert.Equal(["kneel:2:False", "turn:2:False"], seen);
        // A clean first step touches nothing; the load panic's unit is touched from the first step.
        seen.Clear();
        DifferingTransitions(initial, initial, TransitionSteps(TransitionStep("kneel", Battle())), TransitionSteps(TransitionStep("kneel", Battle())), new HashSet<int> { 3 }, Observe);
        Assert.Equal(["kneel:3:False"], seen);
        seen.Clear();
        DifferingTransitions(initial, initial, TransitionSteps(TransitionStep("kneel", Battle())), TransitionSteps(TransitionStep("kneel", Battle())), none, Observe);
        Assert.Equal(["kneel::False"], seen);
        // A casualty in one side only diverges the sides: that step is observed as diverged (the casualty touched), the steps after it are not observed.
        seen.Clear();
        DifferingTransitions(initial, initial, TransitionSteps(TransitionStep("kneel", Battle(status: 6)), TransitionStep("turn", Battle(status: 6))), TransitionSteps(TransitionStep("kneel", Battle()), TransitionStep("turn", Battle())), none, Observe);
        Assert.Equal(["kneel:2:True"], seen);
    }

    [Fact]
    public void TheTransitionMasksNameTheStepFieldsAndLetAUnitOneSideGainedPassOnlyWithAKnockout()
    {
        var none = new HashSet<int>();
        string Battle(int turn = 1, int status = 0, bool created = false) =>
            TransitionBattle(turn, [TransitionUnit(1, 0), TransitionUnit(2, 0, "[2,1,0]", status: status), TransitionUnit(3, 1, "[5,5,0]"), .. created ? new[] { TransitionUnit(9, 1, "[7,7,0]") } : []]);
        var initial = ParseJson(Battle());
        JsonElement One(string name, string battle) => TransitionSteps(TransitionStep(name, battle));
        // The step's own fields.
        Assert.Equal(["transitions.steps"], DifferingTransitions(initial, initial, One("kneel", Battle()), TransitionSteps(TransitionStep("kneel", Battle()), TransitionStep("turn", Battle())), none));
        Assert.Equal(["transitions[kneel].unit"], DifferingTransitions(initial, initial, One("kneel", Battle()), TransitionSteps(TransitionStep("kneel", Battle()).Replace("\"unit\":1,", "\"unit\":2,")), none));
        Assert.Equal(["transitions[kneel].target"], DifferingTransitions(initial, initial, One("kneel", Battle()), TransitionSteps(TransitionStep("kneel", Battle()).Replace("\"target\":[0,0,0]", "\"target\":[1,0,0]")), none));
        var ended = ParseJson("""[{"step":"endturn","unit":1,"target":[0,0,0],"ended":true}]""");
        Assert.Equal(["transitions[endturn].ended"], DifferingTransitions(initial, initial, ended, One("endturn", Battle(2)), none));
        Assert.Empty(DifferingTransitions(initial, initial, ended, ended, none));
        // A unit that neither side had before the step and one side holds: only with a unit of that side that died (6) or was knocked out (7) in the step.
        Assert.Empty(DifferingTransitions(initial, initial, One("endturn", Battle(2, status: 6, created: true)), One("endturn", Battle(2, status: 6)), none));
        Assert.Empty(DifferingTransitions(initial, initial, One("endturn", Battle(2, status: 7)), One("endturn", Battle(2, status: 7, created: true)), none));
        Assert.Equal(["transitions[endturn].record"], DifferingTransitions(initial, initial, One("endturn", Battle(2, created: true)), One("endturn", Battle(2)), none));
        Assert.Equal(["transitions[endturn].record"], DifferingTransitions(initial, initial, One("endturn", Battle(2)), One("endturn", Battle(2, created: true)), none));
        // The knockout must be in the side that holds the unit.
        Assert.Equal(["transitions[endturn].record"], DifferingTransitions(initial, initial, One("endturn", Battle(2, created: true)), One("endturn", Battle(2, status: 7)), none));
        // A unit that one side's record before lacks was gained there by an event: it is touched, and the energy that differs is not named.
        var lackingPort = ParseJson(TransitionBattle(1, TransitionUnit(1, 0), TransitionUnit(2, 0, "[2,1,0]")));
        string Hurt(int energy) => TransitionBattle(1, TransitionUnit(1, 0), TransitionUnit(2, 0, "[2,1,0]"), TransitionUnit(3, 1, "[5,5,0]", energy: energy));
        Assert.Empty(DifferingTransitions(initial, lackingPort, One("turn", Hurt(30)), One("turn", Hurt(20)), none));
        Assert.Equal(["transitions[turn].units[3].energy"], DifferingTransitions(initial, initial, One("turn", Hurt(30)), One("turn", Hurt(20)), none));
    }

    [Fact]
    public void TheFieldOfViewDifferencesAreNamedByUnitCacheAndUnitsAndTheLoadPanicMaskDropsAPanickedUnitsTiles()
    {
        const string Base = """{"cache":[[0,0,0],[1,0,0]],"units":[{"unit":1,"tiles":[1,2],"from":[]},{"unit":2,"tiles":[3],"from":[{"tile":4,"tiles":[5]}]}]}""";
        Assert.Empty(DifferingFov(ParseJson(Base), ParseJson(Base)));
        Assert.Equal(["fov.cache[1]"], DifferingFov(ParseJson(Base), ParseJson(Base.Replace("[1,0,0]", "[1,0,4]"))));
        Assert.Equal(["fov.cache"], DifferingFov(ParseJson(Base), ParseJson(Base.Replace(",[1,0,0]]", "]"))));
        Assert.Equal(["fov[1]"], DifferingFov(ParseJson(Base), ParseJson(Base.Replace("[1,2]", "[1]"))));
        Assert.Equal(["fov[2]"], DifferingFov(ParseJson(Base), ParseJson(Base.Replace("\"tiles\":[5]", "\"tiles\":[6]"))));
        Assert.Equal(["fov.units"], DifferingFov(ParseJson(Base), ParseJson(Base.Replace("\"unit\":2", "\"unit\":3"))));
        // A panicked unit's tiles are not compared, and with any panicked unit nobody's sampled views are (the flight blocks tiles); the other units' tiles still are.
        Assert.Empty(DifferingFov(ParseJson(Base), ParseJson(Base.Replace("[3]", "[7]")), new HashSet<int> { 2 }));
        Assert.Empty(DifferingFov(ParseJson(Base), ParseJson(Base.Replace("\"tiles\":[5]", "\"tiles\":[6]")), new HashSet<int> { 1 }));
        Assert.Equal(["fov[2]"], DifferingFov(ParseJson(Base), ParseJson(Base.Replace("[3]", "[7]")), new HashSet<int> { 1 }));
        Assert.Equal(["fov[2]"], DifferingFov(ParseJson(Base), ParseJson(Base.Replace("\"tiles\":[5]", "\"tiles\":[6]")), new HashSet<int>()));
    }

    /// <summary>
    /// S19k: <c>OXCE_ORACLE</c> keeps the rows of the saves whose name (as the capture script's <c>-Only</c> matches it) its expression matches, each provider by its own save's name, and a failure names the
    /// first paths and how many it left out.
    /// </summary>
    [Fact]
    public void TheSelectionKeepsTheOraclesTheExpressionMatchesAndAFailureNamesOnlyTheFirstPaths()
    {
        Assert.Equal(AllSaves(), SavesSelectedBy(null));
        Assert.Equal(AllSaves(), SavesSelectedBy(""));
        Assert.Equal(BattleDebriefOracleTests.AllOutcomes(), BattleDebriefOracleTests.OutcomesSelectedBy(null));
        Assert.Equal(PrivateBattleDeploymentSaveTests.Deployments.Length + PrivateBattleDeploymentSaveTests.GenerationOnly.Length, BattleGenerationOracleTests.GenerationsSelectedBy(null).Length);
        Assert.Equal(PrivateBattleDeploymentSaveTests.Deployments.Count(static deployment => deployment.Reach == PrivateBattleDeploymentSaveTests.Reach.Final), BattleGenerationOracleTests.FinalsSelectedBy(null).Length);
        // One word takes a deployment's first turn (five theories of this class and two of the saves'), its two outcomes (debriefing and save), its generation and its next stage.
        Assert.Equal(13, BattleOracleRun.Rows("ufo-cydonia"));
        Assert.Equal(13, BattleOracleRun.Rows("ufo-cydonia-sav$"));
        // Each provider matches its own save's name: the first turn's and the outcomes' is the save's, the generation's has -generation-, the final takes either.
        static int[] Counts(string pattern) => [SavesSelectedBy(pattern).Length, BattleDebriefOracleTests.OutcomesSelectedBy(pattern).Length, BattleGenerationOracleTests.GenerationsSelectedBy(pattern).Length, BattleGenerationOracleTests.FinalsSelectedBy(pattern).Length];
        Assert.Equal([1, 2, 0, 1], Counts("^vanilla-ufo-ufo-cydonia-sav$"));
        Assert.Equal([0, 0, 1, 1], Counts("^vanilla-ufo-generation-ufo-cydonia-sav$"));
        Assert.Equal([1, 4, 0, 0], Counts("^vanilla-ufo-battlescape-sav$"));
        Assert.Equal([0, 0, 0, 0], Counts("^battle-oracle-"));
        Assert.Equal("vanilla-ufo-ufo-cydonia-sav", OracleOf("vanilla-ufo", "ufo-cydonia.sav")["battle-oracle-".Length..]);
        Assert.Equal("3:\na\nb\n... and 1 more (OXCE_ORACLE_PATHS=0 names all)", BattleOracleRun.Short(["a", "b", "c"], 2));
        Assert.Equal("3:\na\nb\nc", BattleOracleRun.Short(["a", "b", "c"], 0));
        Assert.Equal("2:\na\nb", BattleOracleRun.Short(["a", "b"], 2));
        Assert.Equal(new string('x', BattleOracleRun.ShownValueLength) + "... (100 chars)", BattleOracleRun.Cut(new string('x', 100)));
        Assert.Equal("short", BattleOracleRun.Cut("short"));
        // The differing names of a failure are cut too (AssertOnlyKnownDifferences), to OXCE_ORACLE_PATHS of them when it is set.
        var failure = Assert.ThrowsAny<Exception>(() => AssertOnlyKnownDifferences("o", [.. Enumerable.Range(0, 50).Select(static index => $"units[{index:D2}].sees")], []));
        Assert.Contains("differing but not listed 50:\nunits[00].sees", failure.Message, StringComparison.Ordinal);
        Assert.Equal(BattleOracleRun.ShownPaths is 0 or >= 50, failure.Message.Contains("units[49].sees", StringComparison.Ordinal));
        // A duplicate listed entry fails with both lists named, as neither difference names it.
        var duplicate = Assert.ThrowsAny<Exception>(() => AssertOnlyKnownDifferences("o", ["a"], [new("o", "a", "", ""), new("o", "a", "", "")]));
        Assert.Contains("listed 2:\na\na", duplicate.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// S19k: every theory whose rows come from a selecting provider carries <c>Category=BattleOracle</c> and skips without rows, and no other test of the four classes carries it, so the trait
    /// takes exactly the oracle comparisons and leaves the rule tests in a routine run.
    /// </summary>
    [Fact]
    public void EveryOracleTheoryAndNoOtherTestCarriesTheTrait()
    {
        var methods = BattleOracleRun.Methods().ToArray();
        Assert.Equal(11, methods.Count(static method => method.Provider >= 0));
        foreach (var (method, category, provider) in methods)
        {
            Assert.True((provider >= 0) == (category == BattleOracleRun.Category), $"{method.DeclaringType!.Name}.{method.Name}: provider {provider}, trait {category}");
            if (provider >= 0) Assert.True(method.GetCustomAttribute<TheoryAttribute>()?.SkipTestWithoutData, $"{method.Name} is a theory that skips without rows");
        }
        Assert.Equal(279, BattleOracleRun.Rows(null));
    }

    /// <summary>
    /// S19k: a run with <c>OXCE_ORACLE</c> set takes fewer oracle rows and does not check the masks' use (<see cref="BattleOracleSaveTests.MaskUse"/>), so it says so in its summary as a skipped
    /// test with the selection and its count; a run without it passes this test.
    /// </summary>
    [Fact]
    public void ARunWithASelectionNamesItAsASkippedTest()
    {
        var pattern = BattleOracleRun.Pattern;
        if (string.IsNullOrEmpty(pattern)) return;
        Assert.Skip($"{BattleOracleRun.SelectionVariable}={pattern} selects {BattleOracleRun.Rows(pattern)} of {BattleOracleRun.Rows(null)} oracle rows; the masks' use is not checked.");
    }

    /// <summary>
    /// The Phase 7 closure (branch 8 S20, <c>docs/phase-7-status.md</c>): the oracle's agreement is the evidence for "scenario snapshots agree" only with no known disagreement, so the list
    /// stays empty. A disagreement found later is fixed, or named in this list with its follow-up and the closure record reopened (the plan's disagreement rule).
    /// </summary>
    [Fact]
    public void TheKnownDisagreementListIsEmptyAtThePhase7Closure() =>
        Assert.Empty(KnownDisagreements);

    [Fact]
    public void AKnownDisagreementIsCheckedOnlyInTheScopeOfItsRecord()
    {
        KnownDisagreement[] list = [new("o", "transitions[walk].discovered", "a cause", "S0"), new("o", "legal[1].walk", "a cause", "S0"), new("o", "fov[2]", "a cause", "S0"), new("o", "units[1].sees", "a cause", "S0"), new("p", "units[9].sees", "a cause", "S0")];
        AssertOnlyKnownDifferences("o", ["transitions[walk].discovered"], list, "transitions");
        AssertOnlyKnownDifferences("o", ["legal[1].walk"], list, "legal");
        AssertOnlyKnownDifferences("o", ["fov[2]"], list, "fov");
        // The battle record's scope leaves out the other records' entries.
        AssertOnlyKnownDifferences("o", ["units[1].sees"], list);
        Assert.ThrowsAny<Exception>(() => AssertOnlyKnownDifferences("o", [], list, "transitions"));
        Assert.ThrowsAny<Exception>(() => AssertOnlyKnownDifferences("o", ["transitions[walk].discovered"], list));
        Assert.ThrowsAny<Exception>(() => AssertOnlyKnownDifferences("o", ["transitions[walk].discovered", "units[1].sees"], list, "transitions"));
        Assert.ThrowsAny<Exception>(() => AssertOnlyKnownDifferences("o", ["legal[1].walk"], list, "fov"));
    }

    private static readonly string[] HostileMoveFields = ["position", "direction", "timeUnits"];
    private static readonly string[] EndTurnFields = ["timeUnits", "energy"];
    private static readonly string[] WholeRecordFields = ["items", "discovered", "selected"];
    private static readonly string[] RecoveryFields = ["health", "stun", "status"];

    /// <summary>
    /// The panic mask: the player's units that were panicking or berserk in the loaded save (the harness's <c>loadPanics</c>). The reference handles them at the first think and the port's load does the same
    /// (<c>CampaignBattles.RunLoadedPanics</c>), but what a panic decides (the flight, the dropped weapon, a berserk shot) is a draw of each side's own random stream, so such a unit is compared by ID only
    /// (the battle record: no field of it, and no <c>sees</c> of any unit, no <c>items</c>, <c>discovered</c> or <c>selected</c>, which its flight and dropped weapon change; the legal record: no
    /// <c>reachable</c>, <c>paths</c> or <c>hands</c> of it, and every unit's <c>reachable</c> and <c>paths</c>: the tile a panicked unit ended on is blocked for the others, and the two sides' flights end on different tiles). A record without such a unit (every one but <c>vanilla-ufo/_autobattle_.asav</c>'s unit 7) is compared in full.
    /// </summary>
    internal static IReadOnlySet<int> LoadPanics(JsonElement record) =>
        record.TryGetProperty("loadPanics", out var units) ? units.EnumerateArray().Select(static unit => unit.GetInt32()).ToHashSet() : new HashSet<int>();

    private static bool IsCreated(JsonElement unit, Dictionary<int, JsonElement> beforeReference, Dictionary<int, JsonElement> beforePort) =>
        !beforeReference.ContainsKey(unit.GetProperty("id").GetInt32()) && !beforePort.ContainsKey(unit.GetProperty("id").GetInt32());

    /// <summary>Whether the record holds a unit that died or was knocked out in the step (a status that changed to dead or unconscious).</summary>
    private static bool KnockedOut(JsonElement record, Dictionary<int, JsonElement> before) =>
        record.GetProperty("units").EnumerateArray().Any(unit => unit.GetProperty("status").GetInt32() is 6 or 7 && (!before.TryGetValue(unit.GetProperty("id").GetInt32(), out var was) || Raw(was, "status") != Raw(unit, "status")));

    private static string Raw(JsonElement element, string name) => element.TryGetProperty(name, out var value) ? value.GetRawText() : "";

    /// <summary>
    /// The transitions' differing fields by name, <c>transitions[&lt;step&gt;].&lt;field&gt;</c>, after the plan's masks for what a draw decides (the reaction fire's hits and misses and the hostile turn's
    /// moves and shots). A unit is touched by a step when, in either side's record, its armor differs from the record before the step, its stun rose, it died or was knocked out, or (outside the end of the turn, whose bleeding lowers the health) its health fell (a hit), or, in the end of the turn, a hostile unit's position, direction
    /// or time units, or a player unit's position or direction, do (the hostile turn's moves and shots, a flight), or, in another step, a hostile unit's time units do in both sides (a reactor: that one fires
    /// is no draw, so one that fires in a side only is named): a touched unit is compared by ID and rule only. The touched set is cumulative (a unit stays touched, and a save's load panics touch their units
    /// from the first step). What a touch changes outside the touched units is left out where it reaches and no further (branch audit C-M1): an untouched unit's <c>sees</c> without the touched units (where
    /// they stand and whether they stand are draws), the items but those a touched unit held before or after a step in either side (its ammunition, the items it drops; from then on) and, once a unit fell
    /// in this or an earlier step, those one side lacks (a corpse), the discovered tiles until a unit stood on another tile in the two sides (a flight, a reactor's or a hostile move), and the selection
    /// unless a unit fell in the step or it is a touched unit. Every step but the end of the turn compares them so. The end of the turn compares
    /// the turn, the side, the unit IDs and, for each unit it touched in neither side, its health, stun and status and, a player unit's, its time units and energy (the invariants of the hostile turn: the turn and side
    /// order, the recovery of the units no event touched, no unit gained but with a unit that died or was knocked out in that side's record).
    /// </summary>
    internal static string[] DifferingTransitions(JsonElement initialReference, JsonElement initialPort, JsonElement reference, JsonElement port, IReadOnlySet<int> loadPanics, Action<string, StepTouch>? observe = null)
    {
        var fields = new SortedSet<string>(StringComparer.Ordinal);
        var left = reference.EnumerateArray().ToArray();
        var right = port.EnumerateArray().ToArray();
        if (left.Length != right.Length) return ["transitions.steps"];
        var (previousReference, previousPort) = (initialReference, initialPort);
        // A unit a step touched stays touched: its armor, health or place keep the difference of the draw that decided it, and the units the loaded save's panic handling moved are touched from the first step on.
        var touchedBefore = new HashSet<int>(loadPanics);
        // C-M1: the items a touched unit held, and whether a unit fell or stood on another tile in the two sides, in this or an earlier step.
        var disturbed = new HashSet<int>();
        var (casualty, displaced) = (false, false);
        // Once the two records hold a different set of fallen units (a unit died or fell unconscious in one side only: a draw decided the shot), the later steps choose their units from different squads.
        var diverged = false;
        for (var index = 0; index < left.Length; index++)
        {
            var (a, b) = (left[index], right[index]);
            var name = a.GetProperty("step").GetString()!;
            string Field(string field) => $"transitions[{name}].{field}";
            if (!diverged && Raw(a, "unit") != Raw(b, "unit")) fields.Add(Field("unit"));
            if (!diverged && Raw(a, "target") != Raw(b, "target")) fields.Add(Field("target"));
            if (Raw(a, "ended") != Raw(b, "ended")) fields.Add(Field("ended"));
            // The reserve the step set and the fuse of the item it primed are no draw: compared in every step, whatever a hit touched.
            if (Raw(a, "reserve") != Raw(b, "reserve")) fields.Add(Field("reserve"));
            if (Raw(a, "item") != Raw(b, "item")) fields.Add(Field("item"));
            if (Raw(a, "fuse") != Raw(b, "fuse")) fields.Add(Field("fuse"));
            // The closed door parts of the map after a walk, which opens the doors it crosses: compared in the two steps that walk (a walk a reaction shot stops would differ by a draw; the hostile turn opens doors by draws, so the end of the turn is not).
            if ((name is "walk" or "door") && Raw(a, "doors") != Raw(b, "doors")) fields.Add(Field("doors"));
            if (a.TryGetProperty("ended", out _) || b.TryGetProperty("ended", out _)) continue;
            var (one, other) = (a.GetProperty("battle"), b.GetProperty("battle"));
            // After a divergence the steps are of other units: only the fields no unit decides (the turn, the side, the reserve, the item and the fuse above) are compared.
            if (diverged)
            {
                if (Raw(one, "turn") != Raw(other, "turn") || Raw(one, "side") != Raw(other, "side")) fields.Add(Field("record"));
                continue;
            }
            var beforePort = previousPort.GetProperty("units").EnumerateArray().ToDictionary(static unit => unit.GetProperty("id").GetInt32());
            var beforeReference = previousReference.GetProperty("units").EnumerateArray().ToDictionary(static unit => unit.GetProperty("id").GetInt32());
            // A unit that neither side had before the step was created by it (a unit a kill turned, a reinforcement): whether and as what depends on a draw, so a unit one side lacks is not compared,
            // provided that side holds a unit that died or was knocked out in the step (the recorded event); without one the unit is a difference.
            var unitsOne = one.GetProperty("units").EnumerateArray().Where(unit => !IsCreated(unit, beforeReference, beforePort) || other.GetProperty("units").EnumerateArray().Any(counterpart => counterpart.GetProperty("id").GetInt32() == unit.GetProperty("id").GetInt32()) || !KnockedOut(one, beforeReference)).ToArray();
            var unitsOther = other.GetProperty("units").EnumerateArray().Where(unit => !IsCreated(unit, beforeReference, beforePort) || one.GetProperty("units").EnumerateArray().Any(counterpart => counterpart.GetProperty("id").GetInt32() == unit.GetProperty("id").GetInt32()) || !KnockedOut(other, beforePort)).ToArray();
            var (priorOne, priorOther) = (previousReference, previousPort);
            (previousReference, previousPort) = (one, other);
            if (!unitsOne.Select(static unit => unit.GetProperty("id").GetInt32()).SequenceEqual(unitsOther.Select(static unit => unit.GetProperty("id").GetInt32())) || Raw(one, "turn") != Raw(other, "turn") || Raw(one, "side") != Raw(other, "side"))
            {
                fields.Add(Field("record"));
                continue;
            }
            var touched = touchedBefore;
            var endTurn = name == "endturn";
            var fellNow = KnockedOut(one, beforeReference) || KnockedOut(other, beforePort);
            var hitNow = false;
            // A reaction chain ends when its target is taken out (S19e): a queued reactor spends nothing once its target is out (`ProjectileFlyBState::init`). So a hostile unit that spent time units in
            // one side only is a draw's consequence when the other side, where it did not, had a player unit taken out in the step (dead, unconscious or stunned past its health); otherwise it is named.
            bool TakenOut(IEnumerable<JsonElement> side, Dictionary<int, JsonElement> before) => !endTurn && side.Any(unit => unit.GetProperty("faction").GetInt32() == 0
                && before.TryGetValue(unit.GetProperty("id").GetInt32(), out var was)
                && (unit.GetProperty("status").GetInt32() is 6 or 7 || unit.GetProperty("stun").GetInt32() >= unit.GetProperty("health").GetInt32())
                && (Raw(unit, "status") != Raw(was, "status") || Raw(unit, "stun") != Raw(was, "stun")));
            var outOne = TakenOut(unitsOne, beforeReference);
            var outOther = TakenOut(unitsOther, beforePort);
            foreach (var (x, y) in unitsOne.Zip(unitsOther))
            {
                var id = x.GetProperty("id").GetInt32();
                // A unit the record before lacks (a reinforcement) was gained by an event.
                if (!beforeReference.TryGetValue(id, out var wasReference) || !beforePort.TryGetValue(id, out var wasPort)) { touched.Add(id); continue; }
                var hostile = x.GetProperty("faction").GetInt32() == 1;
                bool Changed(JsonElement side, JsonElement was, params string[] names) => names.Any(field => Raw(side, field) != Raw(was, field));
                // A hit (an armor that changed, in either side) is a draw, and so is a hostile unit's move or shot in the hostile turn, and a player unit's flight at the end of the turn. Whether a
                // reaction happens is not: a hostile unit that spent time units in one side only is named, and one that spent them in both is a reactor whose shot is a draw.
                bool Hit(JsonElement side, JsonElement was) => Raw(side, "armor") != Raw(was, "armor") || side.GetProperty("stun").GetInt32() > was.GetProperty("stun").GetInt32()
                    || (!endTurn && side.GetProperty("health").GetInt32() < was.GetProperty("health").GetInt32()) || (side.GetProperty("status").GetInt32() is 6 or 7 && Raw(side, "status") != Raw(was, "status"));
                if (Hit(x, wasReference) || Hit(y, wasPort)) { touched.Add(id); hitNow = true; }
                else if (endTurn && (hostile ? Changed(x, wasReference, HostileMoveFields) || Changed(y, wasPort, HostileMoveFields) : Changed(x, wasReference, "position", "direction") || Changed(y, wasPort, "position", "direction"))) touched.Add(id);
                else if (hostile && !endTurn && Changed(x, wasReference, "timeUnits") && Changed(y, wasPort, "timeUnits")) touched.Add(id);
                else if (hostile && !endTurn && ((Changed(x, wasReference, "timeUnits") && !Changed(y, wasPort, "timeUnits") && outOther) || (Changed(y, wasPort, "timeUnits") && !Changed(x, wasReference, "timeUnits") && outOne))) touched.Add(id);
            }
            // S19f: at the end of the turn a player unit's morale follows what befell its comrades (a wound, a casualty: `moraleChange`), and a morale that differs in the two sides decides its panic or berserk
            // (its status, its time units and energy, its place): with a hit or a casualty of this step in either side (not a hostile unit's move, nor a unit touched by an earlier step) the unit is touched, as a flight
            // is. Without a hit the difference is named.
            var moraleTouched = new HashSet<int>();
            if (endTurn && hitNow)
                foreach (var (x, y) in unitsOne.Zip(unitsOther))
                    if (x.GetProperty("faction").GetInt32() == 0 && Raw(x, "morale") != Raw(y, "morale")) { touched.Add(x.GetProperty("id").GetInt32()); moraleTouched.Add(x.GetProperty("id").GetInt32()); }
            // A unit that died or fell unconscious in one side only is a hit's outcome (a draw), and the morale of the others follows it (the morale rule of `checkForCasualties` is no draw, but its input is): the
            // morale of the step's units is not compared, and the later steps are not compared by unit (above). The casualty itself is touched as a hit, and the other fields stay compared; a casualty of both sides
            // leaves the morale compared. The end of the turn compares no morale.
            static int[] Fallen(IEnumerable<JsonElement> units) => [.. units.Where(static unit => unit.GetProperty("status").GetInt32() is 6 or 7).Select(static unit => unit.GetProperty("id").GetInt32())];
            diverged = !Fallen(unitsOne).SequenceEqual(Fallen(unitsOther));
            // C-M1: what a touch can change outside the touched units. The items a touched unit held before or after the step, in either side, are a shot's or a fall's (its ammunition, the items it
            // drops) from then on; a unit that stands on another tile in the two sides (a flight, a hostile move) sees and discovers other tiles from then on; a casualty drops items and makes a corpse.
            foreach (var record in new[] { priorOne, priorOther, one, other })
                foreach (var item in Items(record))
                    if (item.Owner >= 0 && touched.Contains(item.Owner)) disturbed.Add(item.Id);
            // A fall makes a corpse and drops items whose IDs follow the order of the step's draws (the hostile turn's kills): the items the step created are disturbed.
            if (fellNow)
            {
                var known = Items(priorOne).Concat(Items(priorOther)).Select(static item => item.Id).ToHashSet();
                foreach (var item in Items(one).Concat(Items(other)))
                    if (!known.Contains(item.Id)) disturbed.Add(item.Id);
            }
            casualty |= fellNow;
            displaced |= unitsOne.Zip(unitsOther).Any(static pair => Raw(pair.First, "position") != Raw(pair.Second, "position"));
            foreach (var (x, y) in unitsOne.Zip(unitsOther))
            {
                var id = x.GetProperty("id").GetInt32();
                if (touched.Contains(id)) continue;
                var player = x.GetProperty("faction").GetInt32() == 0;
                // The end of the turn's recovery (time units and energy of the player's units, the stun and the bleeding of any) is no draw: it is compared for a unit no event touched.
                foreach (var field in endTurn ? (player ? EndTurnFields.Concat(RecoveryFields) : RecoveryFields) : x.EnumerateObject().Select(static property => property.Name).Where(property => property != "morale" || !diverged))
                    if (field == "sees" ? !SameSight(x, y, touched) : Raw(x, field) != Raw(y, field)) fields.Add(Field($"units[{id}].{field}"));
            }
            // The units a step touched (and whether the sides diverged), for the comparison of the saves (S19i): a step that returned earlier names none, and a caller takes that as every unit touched.
            observe?.Invoke(name, new StepTouch(new HashSet<int>(touched), diverged, moraleTouched.Count > 0, new HashSet<int>(disturbed), casualty, displaced, fellNow));
            if (!endTurn)
            {
                // C-M1: the whole record's fields are compared in every step but the end of the turn, each left out only where a touch reaches it: the items but the disturbed ones (and, after a
                // casualty, the ones a side lacks), the discovered tiles until a unit stood on another tile in the two sides, the selection unless it is a touched unit or a unit fell in the step.
                if (!SameItems(one, other, disturbed, casualty)) fields.Add(Field("items"));
                if (!displaced && Raw(one, "discovered") != Raw(other, "discovered")) fields.Add(Field("discovered"));
                if (!fellNow && !touched.Contains(one.GetProperty("selected").GetInt32()) && !touched.Contains(other.GetProperty("selected").GetInt32()) && Raw(one, "selected") != Raw(other, "selected"))
                    fields.Add(Field("selected"));
            }
        }
        return [.. fields];
    }

    /// <summary>
    /// What <see cref="DifferingTransitions"/> found a step touched, for the comparison of the saves: the touched units (cumulative), whether the sides diverged, whether the end of the turn touched a unit
    /// for its morale (a panic), the items a touched unit held (cumulative), whether a unit fell or stood on another tile in the two sides in this or an earlier step, and whether a unit fell in this one.
    /// </summary>
    internal sealed record StepTouch(IReadOnlySet<int> Touched, bool Diverged, bool Panicked, IReadOnlySet<int> Disturbed, bool Casualty, bool Displaced, bool Fell);

    private static IEnumerable<(int Id, int Owner)> Items(JsonElement record) =>
        record.TryGetProperty("items", out var items) ? items.EnumerateArray().Select(static item => (item.GetProperty("id").GetInt32(), item.TryGetProperty("owner", out var owner) ? owner.GetInt32() : -1)) : [];

    /// <summary>A unit's sight in the two sides, leaving out the touched units (where they stand and whether they still stand are draws).</summary>
    private static bool SameSight(JsonElement x, JsonElement y, IReadOnlySet<int> touched)
    {
        static IEnumerable<int> Seen(JsonElement unit, IReadOnlySet<int> touched) => unit.TryGetProperty("sees", out var sees) ? sees.EnumerateArray().Select(static seen => seen.GetInt32()).Where(seen => !touched.Contains(seen)) : [];
        return Seen(x, touched).SequenceEqual(Seen(y, touched));
    }

    /// <summary>The two records' items but the disturbed ones; after a casualty an item one side lacks (a corpse, an item a blast destroyed) is left out too.</summary>
    private static bool SameItems(JsonElement one, JsonElement other, HashSet<int> disturbed, bool casualty)
    {
        Dictionary<int, string> Of(JsonElement record) => record.TryGetProperty("items", out var items)
            ? items.EnumerateArray().Where(item => !disturbed.Contains(item.GetProperty("id").GetInt32())).ToDictionary(static item => item.GetProperty("id").GetInt32(), static item => item.GetRawText())
            : [];
        var (left, right) = (Of(one), Of(other));
        if (casualty)
        {
            var shared = left.Keys.Intersect(right.Keys).ToHashSet();
            return shared.All(id => left[id] == right[id]);
        }
        return left.Count == right.Count && left.All(entry => right.TryGetValue(entry.Key, out var counterpart) && counterpart == entry.Value);
    }

    /// <summary>The legal record's differing fields by name: <c>legal[&lt;unit&gt;].&lt;field&gt;</c> for a unit that differs in it, <c>legal.units</c> when the units themselves differ.</summary>
    internal static string[] DifferingLegal(JsonElement reference, JsonElement port, IReadOnlySet<int>? panicked = null)
    {
        var left = reference.EnumerateArray().ToArray();
        var right = port.EnumerateArray().ToArray();
        if (left.Length != right.Length || !left.Zip(right).All(static pair => pair.First.GetProperty("unit").GetInt32() == pair.Second.GetProperty("unit").GetInt32())) return ["legal.units"];
        var fields = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (a, b) in left.Zip(right))
        {
            // The union of the two records' fields: one that only the port emits differs too.
            // A panicked unit's own reach, paths and hands are masked; with any panicked unit, so are every unit's reach and paths, which a unit standing on another tile (the flight) blocks or opens.
            var masked = panicked?.Contains(a.GetProperty("unit").GetInt32()) == true;
            var anyPanicked = panicked is { Count: > 0 };
            foreach (var name in a.EnumerateObject().Select(static field => field.Name).Union(b.EnumerateObject().Select(static field => field.Name)))
                if ((masked && name is "reachable" or "paths" or "hands") || (anyPanicked && name is "reachable" or "paths")) continue;
                else if (!a.TryGetProperty(name, out var one) || !b.TryGetProperty(name, out var other) ||
                    CanonicalJson.Normalize(System.Text.Encoding.UTF8.GetBytes(one.GetRawText())) != CanonicalJson.Normalize(System.Text.Encoding.UTF8.GetBytes(other.GetRawText())))
                    fields.Add($"legal[{a.GetProperty("unit").GetInt32()}].{name}");
        }
        return [.. fields];
    }

    /// <summary>
    /// The oracle's differing fields must be exactly the listed ones: a listed disagreement that no longer disagrees fails, so the list cannot go stale, and one that is not listed is a failure of the port.
    /// </summary>
    internal static void AssertOnlyKnownDifferences(string oracle, string[] differing, IEnumerable<KnownDisagreement> list, string? scope = null)
    {
        // The field names of the legal, transitions, fov and outcome (S19d) records start with their record's name; the battle record's are the others.
        static bool InScope(string field, string? scope) => scope is null
            ? !field.StartsWith("legal", StringComparison.Ordinal) && !field.StartsWith("transitions", StringComparison.Ordinal) && !field.StartsWith("fov", StringComparison.Ordinal) && !field.StartsWith("outcome", StringComparison.Ordinal)
            : field.StartsWith(scope, StringComparison.Ordinal);
        var listed = list.Where(entry => entry.Oracle == oracle && InScope(entry.Field, scope)).Select(static entry => entry.Field).Order(StringComparer.Ordinal).ToArray();
        // S19k: the names that differ but are not listed and the listed ones that no longer differ, each cut to the first few (BattleOracleRun.Short).
        if (listed.SequenceEqual(differing)) return;
        string[] unlisted = [.. differing.Except(listed, StringComparer.Ordinal)], stale = [.. listed.Except(differing, StringComparer.Ordinal)];
        // A duplicate or an unordered entry differs in neither set: both lists are named then.
        Assert.Fail(unlisted.Length + stale.Length > 0
            ? $"{oracle}: differing but not listed {BattleOracleRun.Short(unlisted)}\nlisted but not differing {BattleOracleRun.Short(stale)}"
            : $"{oracle}: listed {BattleOracleRun.Short(listed)}\ndiffering {BattleOracleRun.Short(differing)}");
    }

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
    internal static string[] DifferingFields(JsonElement reference, JsonElement port, IReadOnlySet<int>? panicked = null)
    {
        var fields = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var property in reference.EnumerateObject())
        {
            // The panic mask: see LoadPanics.
            if (panicked is { Count: > 0 } && property.Name is "discovered" or "selected" or "items") continue;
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
                        if (panicked is { Count: > 0 } && property.Name == "units" && (panicked.Contains(a.GetProperty("id").GetInt32()) ? field.Name != "id" : field.Name == "sees")) continue;
                        else if (!b.TryGetProperty(field.Name, out var counterpart) || CanonicalJson.Normalize(System.Text.Encoding.UTF8.GetBytes(field.Value.GetRawText())) != CanonicalJson.Normalize(System.Text.Encoding.UTF8.GetBytes(counterpart.GetRawText())))
                            fields.Add($"{property.Name}[{a.GetProperty("id").GetInt32()}].{field.Name}");
            }
            else if (CanonicalJson.Normalize(System.Text.Encoding.UTF8.GetBytes(property.Value.GetRawText())) != CanonicalJson.Normalize(System.Text.Encoding.UTF8.GetBytes(other.GetRawText())))
            {
                fields.Add(property.Name);
            }
        }
        return [.. fields];
    }

    internal static (Oxce.Mods.Rulesets.Content.RuntimeContent Content, OxceSaveLoadOptions Options) PrivateContent(string family)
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
