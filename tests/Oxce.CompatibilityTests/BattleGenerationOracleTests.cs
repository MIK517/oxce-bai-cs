using System.Globalization;
using System.Text.Json;
using Oxce.Core.Random;
using Oxce.Formats.Yaml;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S19e2: the generation entry. The harness loads the campaign save the port wrote when its deployment request was raised
/// (<c>fixtures/private/saves/&lt;family&gt;/generation</c>), sets the request's words and <c>RNG::setSeed</c>, and runs the reference's generator as
/// <c>ConfirmLandingState::btnYesClick</c> or <c>GeoscapeState::handleBaseDefense</c> do; its save of the generated battle is compared with the port's save
/// of the same request after <c>StartBattle</c>. The two sides draw from their own streams, so the map blocks, the tile data, the places of the units and
/// items, the aliens' stats and how many of each alien the deployment's range rolled are not compared; <see cref="Summary"/> is what is.
/// </summary>
public sealed class BattleGenerationOracleTests
{
    /// <summary>The generation entries whose name (<c>&lt;family&gt;-generation-&lt;save&gt;</c>) the pattern selects (S19k: <see cref="BattleOracleRun.Selects"/>, every one without a pattern).</summary>
    internal static (string Family, string Save)[] GenerationsSelectedBy(string? pattern) =>
        [.. PrivateBattleDeploymentSaveTests.Deployments.Concat(PrivateBattleDeploymentSaveTests.GenerationOnly).Where(deployment => BattleOracleRun.Selects(NameOf(deployment.Family, deployment.Save), pattern)).Select(static deployment => (deployment.Family, deployment.Save))];

    /// <summary>The generation entries the run selects (<c>OXCE_ORACLE</c>).</summary>
    public static TheoryData<string, string> Saves()
    {
        var data = new TheoryData<string, string>();
        foreach (var (family, save) in GenerationsSelectedBy(BattleOracleRun.Pattern)) data.Add(family, save);
        return data;
    }

    private static string NameOf(string family, string save) => BattleOracleRun.NameOf(family + "-generation", save);

    internal static string OracleOf(string family, string save) => "battle-oracle-" + NameOf(family, save);

    private static YamlNode? Get(YamlNode node, string key) => ((YamlMappingNode)node).Entries.FirstOrDefault(entry => entry.ScalarKey == key)?.Value;

    private static string Text(YamlNode node, string key) => Get(node, key) is YamlScalarNode scalar ? scalar.Value : "";

    private static IEnumerable<YamlNode> List(YamlNode node, string key) => Get(node, key) is YamlSequenceNode sequence ? sequence.Items : [];

    /// <summary>The item types X-COM brings to the battle: those of its bases' stores and of its crafts' cargo in the campaign save the request was raised from.</summary>
    internal static HashSet<string> XcomTypes(string campaignSave)
    {
        var types = new HashSet<string>(StringComparer.Ordinal);
        var root = YamlCompatibilityReader.Parse(campaignSave, "request.sav").Documents[1].Root;
        foreach (var owner in List(root, "bases"))
        {
            if (Get(owner, "items") is YamlMappingNode stores) types.UnionWith(stores.Entries.Select(static entry => entry.ScalarKey!));
            foreach (var craft in List(owner, "crafts"))
                if (Get(craft, "items") is YamlMappingNode cargo) types.UnionWith(cargo.Entries.Select(static entry => entry.ScalarKey!));
        }
        return types;
    }

    /// <summary>
    /// The compared part of a generated battle's save (the <c>battleGame</c> node), as lines: the map's size, the mission, what the generator was told, the player's units (ID, type, armor, stats and loadout)
    /// with each carried item and its count by slot, the unowned items of the types X-COM brought (<paramref name="xcomTypes"/>) with their counts, and the kinds of every other unit and item.
    /// </summary>
    internal static List<string> Summary(YamlNode root, IReadOnlySet<string> xcomTypes)
    {
        var battle = Get(root, "battleGame")!;
        var lines = new List<string>();
        foreach (var key in new[] { "width", "length", "height", "missionType", "strTarget", "strCraftOrBase", "alienCustomDeploy", "alienCustomMission", "alienItemLevel", "globalshade", "depth", "turn" })
            lines.Add($"{key}: {Text(battle, key)}");
        var units = List(battle, "units").ToList();
        var players = new HashSet<string>(StringComparer.Ordinal);
        foreach (var unit in units.Where(unit => Text(unit, "faction") == "0").OrderBy(unit => int.Parse(Text(unit, "id"), CultureInfo.InvariantCulture)))
        {
            players.Add(Text(unit, "id"));
            var stats = Get(unit, "currStats") is { } current ? string.Join(",", ((YamlMappingNode)current).Entries.Select(entry => entry.ScalarKey + "=" + ((YamlScalarNode)entry.Value).Value)) : "";
            lines.Add($"player {Text(unit, "id")} {Text(unit, "genUnitType")} {Text(unit, "genUnitArmor")} {stats}");
        }
        foreach (var kind in units.Where(unit => Text(unit, "faction") != "0").Select(unit => $"{Text(unit, "faction")} {Text(unit, "genUnitType")} {Text(unit, "genUnitArmor")}").Distinct().Order(StringComparer.Ordinal))
            lines.Add("kind " + kind);
        var items = List(battle, "items").ToList();
        foreach (var group in items.Where(item => players.Contains(Text(item, "owner"))).GroupBy(item => $"{Text(item, "owner")} {Text(item, "inventoryslot")} {Text(item, "type")}").OrderBy(group => group.Key, StringComparer.Ordinal))
            lines.Add($"carried {group.Key} x{group.Count()}");
        var everyUnit = units.Select(static unit => Text(unit, "id")).ToHashSet(StringComparer.Ordinal);
        var unowned = items.Where(item => !everyUnit.Contains(Text(item, "owner"))).Select(item => Text(item, "type")).ToList();
        foreach (var group in unowned.Where(xcomTypes.Contains).GroupBy(static type => type).OrderBy(static group => group.Key, StringComparer.Ordinal))
            lines.Add($"xcom {group.Key} x{group.Count()}");
        foreach (var kind in unowned.Where(type => !xcomTypes.Contains(type)).Distinct().Order(StringComparer.Ordinal))
            lines.Add("other " + kind);
        foreach (var kind in items.Where(item => everyUnit.Contains(Text(item, "owner")) && !players.Contains(Text(item, "owner"))).Select(static item => Text(item, "type")).Distinct().Order(StringComparer.Ordinal))
            lines.Add("foe " + kind);
        return lines;
    }

    /// <summary>
    /// The lines the two sides must agree on. Everything X-COM brings is compared exactly: the player's units, every carried item with its count and the unowned items of the types it brought
    /// (the craft's cargo or the base's stores left on the inventory tile). What the streams decide is left out: which civilian kinds were drawn
    /// (<c>kind 2</c>), which of the item sets' types the aliens and civilians carry (<c>foe</c>) or lie on the ground (<c>other</c>) and, when the race has random member sets (<paramref name="randomHostiles"/>), which hostile kinds were
    /// drawn, of which the sides must share one; a race with fixed members must produce the same hostile kinds. Outside the summary the map blocks and the tile data, the places of the units and
    /// items, the aliens' stats and how many of each the range rolled are left out. <c>depth</c> is compared though the generator draws it from its range (<c>RNG::generate(minDepth, maxDepth)</c>):
    /// the ranges of the deployments but <see cref="DepthDrawn"/>'s are degenerate, and a deployment with a real range is named there, which moves its depth to the drawn lines.
    /// </summary>
    /// <summary>S19f: the deployments whose depth is drawn from a range (TFTD's sunk UFO site: the terrain's <c>minDepth</c> to <c>maxDepth</c>, <c>setDepth</c>'s <c>RNG::generate</c>), so the two streams draw their own.</summary>
    internal static readonly HashSet<string> DepthDrawn = ["tftd-sunk-ufo-landing.sav"];

    internal static string[] Differences(IReadOnlyList<string> reference, IReadOnlyList<string> port, bool randomHostiles, bool depthDrawn = false)
    {
        bool Drawn(string line) => depthDrawn && line.StartsWith("depth: ", StringComparison.Ordinal) || line.StartsWith("other ", StringComparison.Ordinal) || line.StartsWith("foe ", StringComparison.Ordinal) || line.StartsWith("kind 2 ", StringComparison.Ordinal) ||
            randomHostiles && line.StartsWith("kind ", StringComparison.Ordinal);
        var found = reference.Except(port).Where(line => !Drawn(line)).Select(static line => "reference only: " + line)
            .Concat(port.Except(reference).Where(line => !Drawn(line)).Select(static line => "port only: " + line)).ToList();
        static IEnumerable<string> Hostile(IReadOnlyList<string> lines) => lines.Where(static line => line.StartsWith("kind 1 ", StringComparison.Ordinal));
        if (randomHostiles && (Hostile(reference).Any() != Hostile(port).Any() || Hostile(reference).Any() && !Hostile(reference).Intersect(Hostile(port)).Any())) found.Add("the sides share no hostile kind");
        return [.. found];
    }

    /// <summary>S19k: no line differs; a failure names the first <see cref="BattleOracleRun.ShownPaths"/> differing lines.</summary>
    private static void AssertNoDifferences(string[] differences) => Assert.True(differences.Length == 0, "The generations differ in " + BattleOracleRun.Short(differences));

    /// <summary>Whether the request's race (or its underwater variant) has random member sets: <c>AlienRace::getMember</c> then draws each rank's unit.</summary>
    internal static bool HasRandomMembers(string family, string request)
    {
        var race = request.Split(' ').Single(static word => word.StartsWith("race=", StringComparison.Ordinal))["race=".Length..];
        var random = false;
        PrivateBattleGenerationTests.WithFamily(TestFixtures.RequirePrivateInstallation(), family, loaded =>
            random = loaded.Content.RuntimeRules.AlienRaces.Rules.Any(candidate => (candidate.Id == race || candidate.Id == race + "_UNDERWATER") && candidate.Value.RandomMembers.Count != 0));
        return random;
    }

    [Theory(SkipTestWithoutData = true)]
    [Trait(BattleOracleRun.Trait, BattleOracleRun.Category)]
    [MemberData(nameof(Saves))]
    public void TheGeneratedBattleAgreesWithTheReferencesOnWhatTheStreamsDoNotDecide(string family, string save)
    {
        var deployment = PrivateBattleDeploymentSaveTests.Deployments.Concat(PrivateBattleDeploymentSaveTests.GenerationOnly).Single(candidate => candidate.Family == family && candidate.Save == save);
        using var expected = TestFixtures.ReadVerifiedExpected(OracleOf(family, save), privateOracle: true);
        var (_, entry) = PrivateBattleDeploymentSaveTests.GenerateAll(deployment);
        var referenceRoot = YamlCompatibilityReader.Parse(expected.RootElement.GetProperty("generated").GetProperty("save").GetString()!, "oracle.sav").Documents[0].Root;
        var portRoot = YamlCompatibilityReader.Parse(entry.Battle, "port.sav").Documents[1].Root;
        var xcom = XcomTypes(entry.Pre);
        var reference = Summary(referenceRoot, xcom);
        var port = Summary(portRoot, xcom);
        Assert.Contains(reference, static line => line.StartsWith("player ", StringComparison.Ordinal));
        // Every deployment has the stores or the cargo on the inventory tile (the final's staged craft keeps the cargo and vehicles of the corpus craft it converts).
        Assert.Contains(reference, static line => line.StartsWith("xcom ", StringComparison.Ordinal));
        AssertNoDifferences(Differences(reference, port, HasRandomMembers(family, entry.Request), DepthDrawn.Contains(save)));
    }

    /// <summary>The finals whose save's name or generation entry's name the pattern selects: the test plays the save's win and compares the next stage's generation (S19k).</summary>
    internal static (string Family, string Save)[] FinalsSelectedBy(string? pattern) =>
        [.. PrivateBattleDeploymentSaveTests.Deployments.Where(candidate => candidate.Reach == PrivateBattleDeploymentSaveTests.Reach.Final
            && (BattleOracleRun.Selects(BattleOracleRun.NameOf(candidate.Family, candidate.Save), pattern) || BattleOracleRun.Selects(NameOf(candidate.Family, candidate.Save), pattern))).Select(static deployment => (deployment.Family, deployment.Save))];

    /// <summary>The finals the run selects (<c>OXCE_ORACLE</c>).</summary>
    public static TheoryData<string, string> Finals()
    {
        var data = new TheoryData<string, string>();
        foreach (var (family, save) in FinalsSelectedBy(BattleOracleRun.Pattern)) data.Add(family, save);
        return data;
    }

    /// <summary>
    /// S19f2b: the win of a final mission's first stage goes on to its next stage (<c>BattlescapeState::finishBattle</c>: <c>nextStage</c> then the briefing). The harness's save at that briefing is compared with the port's
    /// next stage as the first stage's generation is (<see cref="Summary"/>, <see cref="Differences"/>: the units and items X-COM brought, the kinds of the others), and the last stage's win, with its objectives destroyed, ends
    /// the campaign on its cutscene with the ending won in both (<c>outcome.final</c>, which <c>BattleDebriefOracleTests.TheOutcomeEqualsTheOracleExceptWhereAKnownDisagreementNamesIt</c> also compares field by field).
    /// </summary>
    [Theory(SkipTestWithoutData = true)]
    [Trait(BattleOracleRun.Trait, BattleOracleRun.Category)]
    [MemberData(nameof(Finals))]
    public void TheNextStageOfAFinalIsGeneratedAsTheReferenceGeneratesItAndTheLastStageEndsTheCampaign(string family, string save)
    {
        var deployment = PrivateBattleDeploymentSaveTests.Deployments.Single(candidate => candidate.Family == family && candidate.Save == save);
        var oracle = BattleDebriefOracleTests.OracleOf(family, save, "win");
        using var expected = TestFixtures.ReadVerifiedExpected(oracle, privateOracle: true);
        var scenario = BattleOracleTests.ScenarioOf(oracle);
        var (content, loadOptions) = BattleOracleTests.PrivateContent(family);
        var userOptions = BattleOracleRecord.UserOptionsOf(scenario, content);
        var loaded = OxceSaveAdapter.LoadFile(BattleOracleTests.SavePath(family, save), content, new SplitMix64RandomSource(1), loadOptions with { UserOptions = userOptions });
        using var actual = JsonDocument.Parse(BattleDebriefOracleTests.Build(loaded.Campaign, "win", loaded.Source));
        var reference = expected.RootElement.GetProperty("outcome");
        Assert.Equal("BriefingState", reference.GetProperty("state").GetString());
        // The last stage ends the campaign on its win cutscene in the reference; the port ends the same way.
        static (string?, int, bool) Ending(JsonElement final) => (final.GetProperty("state").GetString(), final.GetProperty("ending").GetInt32(), final.GetProperty("ended").GetBoolean());
        Assert.Equal(("CutsceneState", 1, true), Ending(reference.GetProperty("final")));
        Assert.Equal(Ending(reference.GetProperty("final")), Ending(actual.RootElement.GetProperty("final")));
        // Every stage after the first (the next stage and the later ones: T'leth has two) is compared at its briefing; both sides reach the same number of them.
        var referenceStages = new[] { reference.GetProperty("next") }.Concat(reference.GetProperty("later").EnumerateArray()).Select(static stage => stage.GetProperty("save").GetString()!).ToArray();
        var portStages = new[] { actual.RootElement.GetProperty("next") }.Concat(actual.RootElement.GetProperty("later").EnumerateArray()).Select(static stage => stage.GetProperty("save").GetString()!).ToArray();
        Assert.Equal(referenceStages.Length, portStages.Length);
        Assert.Equal(family == "vanilla-tftd" ? 2 : 1, referenceStages.Length);
        var xcom = XcomTypes(File.ReadAllText(PrivateBattleDeploymentSaveTests.GenerationPath(deployment)));
        var random = HasRandomMembers(family, File.ReadAllText(PrivateBattleDeploymentSaveTests.GenerationPath(deployment) + ".generate"));
        for (var index = 0; index < referenceStages.Length; ++index)
        {
            var referenceRoot = YamlCompatibilityReader.Parse(referenceStages[index], "oracle.sav").Documents[0].Root;
            var portRoot = YamlCompatibilityReader.Parse(portStages[index], "port.sav").Documents[1].Root;
            var left = Summary(referenceRoot, xcom);
            var right = Summary(portRoot, xcom);
            Assert.Contains(left, static line => line.StartsWith("player ", StringComparison.Ordinal));
            Assert.Contains(left, static line => line.StartsWith("kind 1 ", StringComparison.Ordinal));
            AssertNoDifferences(Differences(left, right, random));
        }
    }

    [Fact]
    public void TheSummaryCountsDuplicateItemsAndSplitsTheUnownedOnesByWhoBroughtThem()
    {
        const string Save = """
            battleGame:
              width: 20
              units:
                - {id: 1, faction: 0, genUnitType: SOLDIER, genUnitArmor: A}
                - {id: 2, faction: 1, genUnitType: ALIEN, genUnitArmor: B}
              items:
                - {id: 1, type: STR_CLIP, owner: 1, inventoryslot: STR_BELT}
                - {id: 2, type: STR_CLIP, owner: 1, inventoryslot: STR_BELT}
                - {id: 3, type: STR_CLIP, owner: 1, inventoryslot: STR_BACK_PACK}
                - {id: 4, type: STR_GRENADE, owner: -1}
                - {id: 5, type: STR_GRENADE, owner: -1}
                - {id: 6, type: STR_GRENADE, owner: 2}
                - {id: 7, type: STR_PLASMA, owner: -1}
            """;
        var root = YamlCompatibilityReader.Parse(Save, "summary.sav").Documents[0].Root;
        var lines = Summary(root, new HashSet<string> { "STR_CLIP", "STR_GRENADE" });
        Assert.Contains("carried 1 STR_BELT STR_CLIP x2", lines);
        Assert.Contains("carried 1 STR_BACK_PACK STR_CLIP x1", lines);
        Assert.Contains("xcom STR_GRENADE x2", lines);
        Assert.Contains("other STR_PLASMA", lines);
        Assert.Contains("foe STR_GRENADE", lines);
        Assert.Contains("kind 1 ALIEN B", lines);
    }

    private static string[] Sorted(string[] differences) => [.. differences.Order(StringComparer.Ordinal)];

    [Fact]
    public void TheComparisonNamesAPlayerLineACarriedCountAndAnXcomItemAndLeavesTheDrawnKindsAlone()
    {
        string[] reference = ["width: 50", "player 1 SOLDIER STR_NONE_UC tu=50", "carried 1 STR_RIGHT_HAND STR_RIFLE x1", "carried 1 STR_BELT STR_RIFLE_CLIP x3", "xcom STR_GRENADE x4",
            "kind 1 STR_SECTOID A", "kind 1 STR_FLOATER B", "kind 2 CIVILIAN C", "other STR_PLASMA"];
        string[] sameStreams = ["width: 50", "player 1 SOLDIER STR_NONE_UC tu=50", "carried 1 STR_RIGHT_HAND STR_RIFLE x1", "carried 1 STR_BELT STR_RIFLE_CLIP x3", "xcom STR_GRENADE x4",
            "kind 1 STR_SECTOID A", "kind 1 STR_MUTON C", "kind 2 CIVILIAN D", "other STR_HEAVY_PLASMA"];
        Assert.Empty(Differences(reference, sameStreams, randomHostiles: true));
        string[] With(string from, string to) => [.. sameStreams.Select(line => line.Replace(from, to, StringComparison.Ordinal))];
        Assert.Equal(["port only: player 1 SOLDIER STR_NONE_UC tu=51", "reference only: player 1 SOLDIER STR_NONE_UC tu=50"], Sorted(Differences(reference, With("tu=50", "tu=51"), true)));
        Assert.Equal(["port only: carried 1 STR_RIGHT_HAND STR_PISTOL x1", "reference only: carried 1 STR_RIGHT_HAND STR_RIFLE x1"], Sorted(Differences(reference, With("STR_RIFLE x1", "STR_PISTOL x1"), true)));
        // Identical lines but for the count of a duplicated item (the line is one per type and slot, so a set comparison would not see it).
        Assert.Equal(["port only: carried 1 STR_BELT STR_RIFLE_CLIP x1", "reference only: carried 1 STR_BELT STR_RIFLE_CLIP x3"], Sorted(Differences(reference, With("STR_RIFLE_CLIP x3", "STR_RIFLE_CLIP x1"), true)));
        Assert.Equal(["port only: xcom STR_GRENADE x3", "reference only: xcom STR_GRENADE x4"], Sorted(Differences(reference, With("STR_GRENADE x4", "STR_GRENADE x3"), true)));
        string[] noCommonKind = [.. sameStreams.Where(static line => !line.StartsWith("kind 1 STR_SECTOID", StringComparison.Ordinal))];
        Assert.Equal(["the sides share no hostile kind"], Differences(reference, [.. noCommonKind.Where(static line => !line.StartsWith("kind 1 STR_FLOATER", StringComparison.Ordinal))], true));
        // The depth is compared unless the deployment draws it from a range.
        string[] deeper = [.. sameStreams.Append("depth: 2")];
        string[] shallower = [.. sameStreams.Append("depth: 1")];
        Assert.Equal(["port only: depth: 1", "reference only: depth: 2"], Sorted(Differences(deeper, shallower, true)));
        Assert.Empty(Differences(deeper, shallower, true, depthDrawn: true));
        // A race with fixed members makes the hostile kinds a comparison too: the drawn kind of the second side is a difference.
        Assert.Equal(["port only: kind 1 STR_MUTON C", "reference only: kind 1 STR_FLOATER B"], Sorted(Differences(reference, sameStreams, randomHostiles: false)));
    }
}
