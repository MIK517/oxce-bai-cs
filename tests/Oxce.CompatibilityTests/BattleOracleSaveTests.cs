using System.Globalization;
using System.Text.Json;
using Oxce.Core.Random;
using Oxce.FixtureSupport;
using Oxce.Formats.Yaml;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S19i: the reference battle oracle's saves. The harness (<c>fixtures/reference-probes/battle/battle_oracle_probe.cpp</c>, <c>saveText</c>) writes the reference's own
/// <c>SavedGame::save</c> body (the text after the header) for the loaded battle (<c>save</c>), after each transition step (<c>transitions[].save</c>) and after the OK button of the debriefing
/// (<c>outcome.save</c>); the port's side is <c>OxceSaveAdapter.EmitLoadedCampaign</c> of the same state. <see cref="Differing"/> compares the two documents as YAML trees (a scalar by text, or by value
/// when both are numbers; a mapping by key whatever its order; a sequence by position) and names each differing path with its indices folded to <c>[]</c>, with the count of the entries behind it.
/// </summary>
public sealed class BattleOracleSaveTests(BattleOracleSaveTests.MaskUse use) : IClassFixture<BattleOracleSaveTests.MaskUse>
{
    /// <summary>
    /// One path of the save that the comparison leaves out: the path pattern (indices folded to <c>[]</c>, a trailing <c>*</c> for everything under it), what the reference does there and why the port's
    /// side cannot equal it. A mask names no path that agrees: <see cref="TheMasksNameOnlyPathsThatDiffer"/> checks the machinery on synthetic documents, and <see cref="MaskUse"/> checks, once the class
    /// has compared every save, that each mask of <see cref="FixedArtifacts"/> matched a differing path somewhere (so a mask cannot go stale).
    /// </summary>
    internal sealed record SaveMask(string Path, string Cause);

    /// <summary>
    /// The class fixture: the masks that matched a differing path in some comparison, and how many comparisons of each kind ran. When the class has run all of them (not a filtered run), disposing the
    /// fixture fails if a mask of <see cref="FixedArtifacts"/> matched nothing.
    /// </summary>
    public sealed class MaskUse : IDisposable
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _matched = new(StringComparer.Ordinal);
        private int _loaded, _steps, _outcomes;

        internal void Matched(string path) => _matched.TryAdd(path, 0);

        internal void Ran(string kind)
        {
            if (kind == "loaded") Interlocked.Increment(ref _loaded);
            else if (kind == "steps") Interlocked.Increment(ref _steps);
            else Interlocked.Increment(ref _outcomes);
        }

        public void Dispose()
        {
            if (_loaded != BattleOracleTests.AllSaves().Length || _steps != BattleOracleTests.AllSaves().Length || _outcomes != BattleDebriefOracleTests.AllOutcomes().Count) return;
            var stale = FixedArtifacts.Where(path => !_matched.ContainsKey(path)).ToArray();
            Assert.True(stale.Length == 0, "The masks match no differing path any more: " + string.Join(", ", stale));
        }
    }

    /// <summary>The masks of the reference's or the port's save artifacts that differ on every save (the options snapshot, the craft's position, the speed vector of a returning craft): each must match somewhere.</summary>
    internal static readonly string[] FixedArtifacts =
    [
        "options.*",
        "bases[].soldiers[].craft.lat+reference",
        "bases[].soldiers[].craft.lon+reference",
        "bases[].crafts[].speedLat",
        "bases[].crafts[].speedLon",
        "missionSites[].city+port",
    ];

    /// <summary>
    /// The keys whose omitted value is not a zero: the reference's writer skips them at another default (<c>fuseTimer</c> and <c>turretType</c> at -1, the two <c>turnsSinceSpottedBy</c> counters at 255,
    /// <c>originalFaction</c> when it equals <c>faction</c>, <c>movementType</c> at the rule's), so a zero the port writes, or a zero the reference writes where the port omits it, is a real difference.
    /// </summary>
    private static readonly HashSet<string> OmittedAtAnotherDefault = new(StringComparer.Ordinal) { "fuseTimer", "turretType", "turnsSinceSpottedByXcom", "turnsSinceSpottedByCivilian", "originalFaction", "movementType" };

    /// <summary>The prefix of the keys only the port writes (its entity keys, its battle and option metadata): the reference's loader ignores them and its writer has no such keys.</summary>
    private const string PortKeyPrefix = "oxcePort";

    internal static readonly SaveMask[] Masks =
    [
        new("options.*", "the options snapshot is a debugging copy of the user options that neither side reads (SavedGame.cpp:895-899): the reference's holds the harness's overrides, the port's its own user store"),
        new("bases[].soldiers[].craft.lat+reference", "Craft::saveId writes the craft's position beside its type and ID; the loader reads the type and ID only, and the port writes those two"),
        new("bases[].soldiers[].craft.lon+reference", "Craft::saveId writes the craft's position beside its type and ID; the loader reads the type and ID only, and the port writes those two"),
        new("bases[].crafts[].speedLat", "a PORT SAVE DIFFERENCE (docs/compatibility/saves.md), no draw: Craft::setDestination computes the speed vector at once (MovingTarget::calculateSpeed), the port's CampaignWorldCrafts.SetDestination writes 0 and derives it when the craft next moves, so only the saved value differs; in a generated deployment's save the reference recomputes the vector from the position it loads (Craft::load calls setDestination or returnToBase, Craft.cpp:200-250, then MovingTarget::calculateSpeed, MovingTarget.cpp:110), while the port re-emits the value it read"),
        new("bases[].crafts[].speedLon", "a PORT SAVE DIFFERENCE (docs/compatibility/saves.md), no draw: Craft::setDestination computes the speed vector at once (MovingTarget::calculateSpeed), the port's CampaignWorldCrafts.SetDestination writes 0 and derives it when the craft next moves, so only the saved value differs; in a generated deployment's save the reference recomputes the vector from the position it loads (Craft::load calls setDestination or returnToBase, Craft.cpp:200-250, then MovingTarget::calculateSpeed, MovingTarget.cpp:110), while the port re-emits the value it read"),
        new("missionSites[].city+port", "a PORT SAVE DIFFERENCE (docs/compatibility/saves.md): the port saves a mission site's city, which MissionSite::save omits (the reference's reload loses it); the port's generated deployments' saves carry it"),
    ];

    /// <summary>
    /// What a panic a save holds at its load decides (the flight, the weapon dropped, a berserk shot) is a draw of each side's own stream, so a save with such a unit (<see cref="BattleOracleTests.LoadPanics"/>) leaves out
    /// what the flight changes: the unit's tile, facing, energy and what it last saw, the dropped item's owner and place, the tile data the unit's view lit, and the random seed.
    /// </summary>
    internal static readonly SaveMask[] PanicMasks =
    [
        new("rng", "a panic draws from each side's own stream"),
        new("battleGame.binTiles", "the flight ends on another tile, which changes the tiles the unit's view discovered"),
        new("battleGame.items[].*", "the panicked unit drops its weapon on the tile it fled to"),
        new("battleGame.units[].direction", "the flight's facing"),
        new("battleGame.units[].energy", "the flight's cost"),
        new("battleGame.units[].motionPoints", "the flight's cost"),
        new("battleGame.units[].position[]", "the flight's end tile"),
        new("battleGame.units[].tileLastSpotted*", "what the unit saw from the tile it fled to"),
        new("battleGame.units[].turnsSinceSeenBy*", "what the unit saw from the tile it fled to"),
    ];

    /// <summary>
    /// What the debriefing and the OK button leave to a draw or to the geoscape, so the save after them leaves it out: the random seed (each side's own stream), the stats a soldier grew and the recruits
    /// that arrived (draws), the stores (compared with the clip roll's tolerance by the campaign record, <see cref="BattleDebriefOracleTests"/>) and the craft's speed.
    /// </summary>
    internal static readonly SaveMask[] OutcomeMasks =
    [
        new("rng", "each side's own random stream, after the debriefing's draws"),
        new("bases[].soldiers[].currentStats.*", "a soldier's growth after the mission is a draw of each side's stream (the names that grew are compared by the debriefing record)"),
        new("bases[].soldiers[].diary.statGainTotal*", "the growth's running total, a draw"),
        new("bases[].transfers[].soldier.*", "the soldiers that arrived in the end of the turn's or the debriefing's transfers are drawn (stats, name, look)"),
        new("bases[].items.*", "the stores are compared by the campaign record, which allows the clip roll's difference of one (DebriefingState.cpp:2097)"),
    ];

    /// <summary>The masks of a save whose oracle lists <paramref name="panicked"/> units.</summary>
    internal static SaveMask[] MasksOf(IReadOnlySet<int> panicked) => panicked.Count == 0 ? Masks : [.. Masks, .. PanicMasks];

    private static YamlNode Root(string text, int document) => YamlCompatibilityReader.Parse(text, "oracle.sav").Documents[document].Root;

    /// <summary>The differing paths of two saves' bodies, indices folded, each with the number of differing entries (<c>path x3</c>), after <paramref name="masks"/>.</summary>
    internal static string[] Differing(string referenceBody, string portText, IReadOnlyList<SaveMask>? masks = null, IReadOnlySet<int>? excludedUnits = null, MaskUse? used = null)
    {
        var reference = Root(referenceBody, 0);
        var port = Root(portText, 1);
        var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var examples = new Dictionary<string, string>(StringComparer.Ordinal);
        Walk(reference, port, "", found, examples, excludedUnits);
        bool Kept(string path)
        {
            var hit = false;
            foreach (var mask in masks ?? [])
                if (Masked(mask.Path, path)) { used?.Matched(mask.Path); hit = true; }
            return !hit;
        }

        return [.. found.Where(entry => Kept(entry.Key)).Select(entry => (entry.Value == 1 ? entry.Key : entry.Key + " x" + entry.Value.ToString(CultureInfo.InvariantCulture)) + (examples.TryGetValue(entry.Key, out var example) ? " (reference | port: " + example + ")" : ""))];
    }

    private static bool Masked(string mask, string path) => mask.EndsWith('*') ? path.StartsWith(mask[..^1], StringComparison.Ordinal) : path == mask;

    private static void Walk(YamlNode? left, YamlNode? right, string path, SortedDictionary<string, int> found, Dictionary<string, string> examples, IReadOnlySet<int>? excluded)
    {
        void Add(string at) => found[at] = found.GetValueOrDefault(at) + 1;
        // A key one side omits is the default the other may write (the reference skips a default, the port writes some): a zero, false or empty value, but not for the keys skipped at another default.
        if (left is null || right is null) { if (OmittedAtAnotherDefault.Contains(path[(path.LastIndexOf('.') + 1)..]) || !IsDefault(left ?? right!)) Add(path + (left is null ? "+port" : "+reference")); return; }
        if (Empty(left) && Empty(right)) return;
        if (left.Kind != right.Kind) { Add(path); examples.TryAdd(path, "a " + left.Kind + " | a " + right.Kind); return; }
        switch (left)
        {
            case YamlScalarNode one:
                if (!SameScalar(one.Value, ((YamlScalarNode)right).Value)) { Add(path); examples.TryAdd(path, BattleOracleRun.Cut(one.Value) + " | " + BattleOracleRun.Cut(((YamlScalarNode)right).Value)); }
                break;
            case YamlSequenceNode many:
                var other = (YamlSequenceNode)right;
                // The units are paired by ID when some are left out (a unit a step touched, a unit one side created): the others are compared whole.
                if (excluded is not null && path == "battleGame.units")
                {
                    static Dictionary<int, YamlNode> ById(YamlSequenceNode units) => units.Items.ToDictionary(static unit => int.Parse(((YamlScalarNode)((YamlMappingNode)unit).Entries.First(static entry => entry.ScalarKey == "id").Value).Value, CultureInfo.InvariantCulture));
                    var (byReference, byPort) = (ById(many), ById(other));
                    foreach (var id in byReference.Keys.Union(byPort.Keys).Where(id => !excluded.Contains(id)).Order())
                    {
                        if (!byReference.TryGetValue(id, out var a) || !byPort.TryGetValue(id, out var b)) Add(path + (a is null ? "[+port]" : "[+reference]"));
                        else Walk(a, b, path + "[]", found, examples, null);
                    }
                    break;
                }
                if (many.Items.Count != other.Items.Count) { Add(path + "[count]"); break; }
                for (var i = 0; i < many.Items.Count; i++) Walk(many.Items[i], other.Items[i], path + "[]", found, examples, excluded);
                break;
            case YamlMappingNode map:
                var peer = (YamlMappingNode)right;
                var keys = map.Entries.Select(static entry => entry.ScalarKey ?? "?").Concat(peer.Entries.Select(static entry => entry.ScalarKey ?? "?")).Distinct().ToArray();
                foreach (var key in keys.Where(static key => !key.StartsWith(PortKeyPrefix, StringComparison.Ordinal)))
                {
                    // The reference's writer repeats two keys of a unit (the first holds an address, the second the value): the last entry is the one that means it.
                    var a = map.Entries.LastOrDefault(entry => entry.ScalarKey == key)?.Value;
                    var b = peer.Entries.LastOrDefault(entry => entry.ScalarKey == key)?.Value;
                    Walk(a, b, path.Length == 0 ? key : path + "." + key, found, examples, excluded);
                }
                break;
        }
    }

    private static bool IsDefault(YamlNode node) => Empty(node) || (node is YamlScalarNode scalar && (scalar.Value is "" or "false" or "0" || double.TryParse(scalar.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number == 0));

    private static bool Empty(YamlNode node) => node is YamlNullNode || node is YamlScalarNode { Value: "" or "~" or "null" } || node is YamlSequenceNode { Items.Count: 0 } || node is YamlMappingNode { Entries.Count: 0 };

    private static bool SameScalar(string one, string other) =>
        one == other || (double.TryParse(one, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && double.TryParse(other, NumberStyles.Float, CultureInfo.InvariantCulture, out var b) && a == b);

    /// <summary>The differing paths, one to a line: the first <see cref="BattleOracleRun.ShownPaths"/> of them (S19k).</summary>
    private static void AssertSame(IReadOnlyCollection<string> differing) => Assert.True(differing.Count == 0, "The saves differ at " + BattleOracleRun.Short(differing));

    private static string SaveOf(JsonElement record) => record.GetProperty("save").GetString()!;

    [Theory(SkipTestWithoutData = true)]
    [Trait(BattleOracleRun.Trait, BattleOracleRun.Category)]
    [MemberData(nameof(BattleOracleTests.Saves), MemberType = typeof(BattleOracleTests))]
    public void TheLoadedBattlesSaveEqualsTheOracleAfterTheMasks(string family, string save)
    {
        var oracle = BattleOracleTests.OracleOf(family, save);
        using var expected = TestFixtures.ReadVerifiedExpected(oracle, privateOracle: true);
        var scenario = BattleOracleTests.ScenarioOf(oracle);
        var (content, loadOptions) = BattleOracleTests.PrivateContent(family);
        var userOptions = BattleOracleRecord.UserOptionsOf(scenario, content);
        var loaded = OxceSaveAdapter.LoadFile(BattleOracleTests.SavePath(family, save), content, new SplitMix64RandomSource(1), loadOptions with { UserOptions = userOptions });
        var text = OxceSaveAdapter.EmitLoadedCampaign(loaded.Campaign.Capture(), loaded.Source);
        use.Ran("loaded");
        AssertSame(Differing(SaveOf(expected.RootElement), text, MasksOf(BattleOracleTests.LoadPanics(expected.RootElement)), null, use));
    }

    /// <summary>
    /// The masks of the save after a transition step: the reference's animation frame (the harness's state loop ticks it, the port has no animation), and, once a hit or a flight touched a unit, what the draw decides
    /// (the tiles' fire and smoke, the items' owners and places, the casualties' records, the random seed); a step whose sides diverged (a unit fell in one side only) leaves out the units and the casualties.
    /// </summary>
    internal static SaveMask[] StepMasks(IReadOnlyList<SaveMask> masks, string step, int touched, bool diverged, bool selectionMoved = false)
    {
        var list = new List<SaveMask>(masks) { new("battleGame.animFrame", "the harness's state loop advances the reference's animation frame; the port keeps and writes the loaded value but never advances it") };
        if (step == "endturn")
        {
            list.Add(new("rng", "the hostile turn's draws come from each side's own stream"));
            list.Add(new("battleGame.nodes*", "the hostile units' patrol bookkeeping (a node taken, a node's type after a move) follows their moves by a draw"));
            list.Add(new("battleGame.tags*", "the battle's script tags follow the hostile turn's kills and hits"));
            list.Add(new("battleGame.totalTiles", "a blast or a transformation in the hostile turn changes the tiles by a draw"));
            list.Add(new("bases[].soldiers*", "a soldier a hostile shot killed leaves the base's list by a draw"));
        }
        if (touched > 0 || step == "endturn")
        {
            list.Add(new("rng", "a hit's draws come from each side's own stream"));
            list.Add(new("battleGame.binTiles", "a hit or a hostile move changes the tiles' fire, smoke and discovery by a draw"));
            list.Add(new("battleGame.items*", "a casualty drops its items, and a shot spends ammunition, by a draw"));
            list.Add(new("deadSoldiers*", "a casualty's record follows the shot that decided it"));
        }
        if (diverged || step == "endturn") list.Add(new("battleGame.units*", "the sides' units differ by a casualty or a hostile turn"));
        // S19f: the selected unit is the one a casualty or a panic leaves selected, and a soldier a shot killed in one side only leaves the base's list.
        if (diverged || step == "endturn" && selectionMoved) list.Add(new("battleGame.selectedUnit", "a casualty or a panic in one side only leaves another unit selected"));
        if (diverged) list.Add(new("bases[].soldiers*", "a soldier a shot killed in one side only leaves the base's list"));
        return [.. list];
    }

    [Theory(SkipTestWithoutData = true)]
    [Trait(BattleOracleRun.Trait, BattleOracleRun.Category)]
    [MemberData(nameof(BattleOracleTests.Saves), MemberType = typeof(BattleOracleTests))]
    public void TheSaveAfterEachStepEqualsTheOracleAfterTheMasks(string family, string save)
    {
        var oracle = BattleOracleTests.OracleOf(family, save);
        using var expected = TestFixtures.ReadVerifiedExpected(oracle, privateOracle: true);
        var scenario = BattleOracleTests.ScenarioOf(oracle);
        var (content, loadOptions) = BattleOracleTests.PrivateContent(family);
        var userOptions = BattleOracleRecord.UserOptionsOf(scenario, content);
        var loaded = OxceSaveAdapter.LoadFile(BattleOracleTests.SavePath(family, save), content, new SplitMix64RandomSource(1), loadOptions with { UserOptions = userOptions });
        BattleOracleRecord.BuildFov(BattleStartTests.Battle(loaded.Campaign));
        var before = JsonDocument.Parse(BattleOracleRecord.Build(BattleStartTests.Battle(loaded.Campaign))).RootElement.Clone();
        using var actual = JsonDocument.Parse(BattleOracleRecord.BuildTransitions(loaded.Campaign, scenario.Steps, loaded.Source));
        var reference = expected.RootElement.GetProperty("transitions");
        var panicked = BattleOracleTests.LoadPanics(expected.RootElement);
        // The units each step touched, as the transitions comparison finds them: their saved fields are a hit's or a flight's draws.
        var touchedBy = new Dictionary<string, (IReadOnlySet<int> Touched, bool Diverged, bool Panicked)>();
        BattleOracleTests.DifferingTransitions(expected.RootElement.GetProperty("battle"), before, reference, actual.RootElement, panicked, (step, touched, diverged, panicked) => touchedBy[step] = (touched, diverged, panicked));
        var differing = new List<string>();
        var compared = 0;
        foreach (var (one, other) in reference.EnumerateArray().Zip(actual.RootElement.EnumerateArray()))
        {
            var step = one.GetProperty("step").GetString()!;
            // A step the turn ended has no battle record and no save; every other step of both sides carries one (a harness that dropped it would otherwise pass vacuously).
            if (one.TryGetProperty("ended", out _) || other.TryGetProperty("ended", out _)) continue;
            Assert.True(one.TryGetProperty("save", out var left) && left.ValueKind == JsonValueKind.String, $"The oracle's step {step} has no save.");
            Assert.True(other.TryGetProperty("save", out var right) && right.ValueKind == JsonValueKind.String, $"The port's step {step} has no save.");
            compared++;
            // A step the comparison of the records left before it named the touched units: every unit is taken as touched.
            var known = touchedBy.TryGetValue(step, out var seen);
            var masks = StepMasks(MasksOf(panicked), step, known ? seen.Touched.Count : int.MaxValue, !known || seen.Diverged, !known || seen.Panicked);
            differing.AddRange(Differing(left.GetString()!, right.GetString()!, masks, known ? seen.Touched : null, use).Select(path => $"{step}: {path}"));
        }
        Assert.True(compared > 0, "No step's save was compared.");
        use.Ran("steps");
        AssertSame(differing);
    }

    private static readonly string[] NotDebriefed = ["BriefingState", "CutsceneState"];

    [Theory(SkipTestWithoutData = true)]
    [Trait(BattleOracleRun.Trait, BattleOracleRun.Category)]
    [MemberData(nameof(BattleDebriefOracleTests.Outcomes), MemberType = typeof(BattleDebriefOracleTests))]
    public void TheSaveAfterTheOkButtonEqualsTheOracleAfterTheMasks(string family, string save, string kind)
    {
        var oracle = BattleDebriefOracleTests.OracleOf(family, save, kind);
        using var expected = TestFixtures.ReadVerifiedExpected(oracle, privateOracle: true);
        var scenario = BattleOracleTests.ScenarioOf(oracle);
        var (content, loadOptions) = BattleOracleTests.PrivateContent(family);
        var userOptions = BattleOracleRecord.UserOptionsOf(scenario, content);
        var loaded = OxceSaveAdapter.LoadFile(BattleOracleTests.SavePath(family, save), content, new SplitMix64RandomSource(1), loadOptions with { UserOptions = userOptions });
        using var actual = JsonDocument.Parse(BattleDebriefOracleTests.Build(loaded.Campaign, kind, loaded.Source));
        var reference = expected.RootElement.GetProperty("outcome");
        // S19f: a mission that goes on to its next stage (a final mission's win) or to an ending cutscene (its abort) ends in no debriefing and so no save after the OK button: the port ends the same way and has none.
        if (!reference.TryGetProperty("save", out var one))
        {
            AssertNoSaveOnBothSides(reference, actual.RootElement);
            return;
        }
        Assert.True(actual.RootElement.TryGetProperty("save", out var other), "The port's outcome has no save.");
        use.Ran("outcome");
        AssertSame(Differing(one.GetString()!, other.GetString()!, [.. MasksOf(BattleOracleTests.LoadPanics(expected.RootElement)), .. OutcomeMasks], null, use));
    }

    /// <summary>A reference outcome with no save must be a mission that goes on to a next stage or an ending cutscene (<see cref="NotDebriefed"/>), and the port's outcome has none either.</summary>
    internal static void AssertNoSaveOnBothSides(JsonElement reference, JsonElement port)
    {
        Assert.Contains(reference.GetProperty("state").GetString(), NotDebriefed);
        Assert.False(port.TryGetProperty("save", out _), "The port's outcome has a save where the reference's has none.");
    }

    [Fact]
    public void AnOutcomeWithNoSaveIsOnlyAMissionThatWentOnToANextStageOrAnEndingAndTheSideThatHasOneIsNamed()
    {
        static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;
        foreach (var state in new[] { "BriefingState", "CutsceneState" }) AssertNoSaveOnBothSides(Parse($$"""{"state":"{{state}}"}"""), Parse($$"""{"state":"{{state}}","ended":true}"""));
        // The port writes a save the reference does not: a difference.
        Assert.ThrowsAny<Exception>(() => AssertNoSaveOnBothSides(Parse("""{"state":"BriefingState"}"""), Parse("""{"state":"BriefingState","save":"x"}""")));
        // A reference outcome that ended on its debriefing without a save is not one of the two missions that have none: the comparison refuses to pass it.
        Assert.ThrowsAny<Exception>(() => AssertNoSaveOnBothSides(Parse("""{"state":"DebriefingState"}"""), Parse("""{"state":"DebriefingState"}""")));
    }

    [Fact]
    public void TheMasksNameOnlyPathsThatDiffer()
    {
        const string Reference = "a: 1\nb: [{c: 1, d: x}, {c: 2}]\ne: {f: 1.0}\n";
        const string Port = "---\n---\na: 1\nb: [{c: 1, d: y}, {c: 3}]\ne: {f: 1}\nextra: 1\n";
        Assert.Equal(["b[].c (reference | port: 2 | 3)", "b[].d (reference | port: x | y)", "extra+port"], Differing(Reference, Port));
        Assert.Equal(["b[].d (reference | port: x | y)"], Differing(Reference, Port, [new SaveMask("b[].c", "a draw"), new SaveMask("extra*", "a field the reference lacks")]));
        Assert.Equal(["b[count]"], Differing("b: [1, 2]\n", "---\n---\nb: [1]\n"));
    }

    [Fact]
    public void ADefaultOneSideOmitsAndTheKeysOnlyThePortWritesAreNotDifferences()
    {
        // The reference skips a default value and the port writes some: a zero, a false and an empty list agree with the missing key; a value that is not a default, on either side, differs.
        const string Reference = "a: 1\nlost: 5\nd: [1]\n";
        const string Port = "---\n---\na: 1\nz: 0\ny: false\nx: []\nw: ''\nv: 3\nd: [1]\noxcePortEntityKey: 7\nnested: {oxcePortBattle: {a: 1}}\n";
        Assert.Equal(["lost+reference", "nested+port", "v+port"], Differing(Reference, Port));
        // A key the reference skips at another default (a turret type or fuse of -1, a counter of 255, an original faction equal to the faction) is no zero: a zero on either side is a difference.
        Assert.Equal(["a.turretType+port"], Differing("a: {x: 1}\n", "---\n---\na: {x: 1, turretType: 0}\n"));
        Assert.Equal(["a.fuseTimer+port"], Differing("a: {x: 1}\n", "---\n---\na: {x: 1, fuseTimer: 0}\n"));
        Assert.Equal(["a.originalFaction+reference"], Differing("a: {x: 1, originalFaction: 0}\n", "---\n---\na: {x: 1}\n"));
        Assert.Empty(Differing("a: {x: 1}\n", "---\n---\na: {x: 1, other: 0}\n"));
        // The reference writes a unit's two spotted counters twice (an address, then the value): the last one is compared.
        Assert.Empty(Differing("u: {turnsSinceSpotted: 0x25cd, turnsSinceSpotted: 3}\n", "---\n---\nu: {turnsSinceSpotted: 3}\n"));
        Assert.Equal(["u.turnsSinceSpotted (reference | port: 3 | 4)"], Differing("u: {turnsSinceSpotted: 0x25cd, turnsSinceSpotted: 3}\n", "---\n---\nu: {turnsSinceSpotted: 4}\n"));
        // An empty table the reference writes as a null and the port as a tilde is the same.
        Assert.Empty(Differing("m:\n", "---\n---\nm: ~\n"));
        Assert.Equal(["m (reference | port: a Mapping | a Null)"], Differing("m: {a: 1}\n", "---\n---\nm: ~\n"));
    }

    [Fact]
    public void TheUnitsAreComparedByIdWhenSomeAreLeftOutAndTheStepMasksNameWhatADrawDecides()
    {
        const string Reference = "battleGame: {units: [{id: 1, hp: 5}, {id: 2, hp: 7}, {id: 3, hp: 9}]}\n";
        const string Port = "---\n---\nbattleGame: {units: [{id: 1, hp: 6}, {id: 2, hp: 7}, {id: 4, hp: 1}]}\n";
        // By position the units 1 and 3 differ; by ID, with unit 1 touched, unit 3 is one side's only and unit 4 the other's.
        Assert.Equal(["battleGame.units[+port]", "battleGame.units[+reference]"], Differing(Reference, Port, null, new HashSet<int> { 1 }));
        Assert.Equal(["battleGame.units[].hp x2 (reference | port: 5 | 6)", "battleGame.units[].id (reference | port: 3 | 4)"], Differing(Reference, Port));
        // An untouched unit that differs is named, a touched one is not.
        Assert.Equal(["battleGame.units[].hp (reference | port: 7 | 8)"], Differing("battleGame: {units: [{id: 1, hp: 5}, {id: 2, hp: 7}]}\n", "---\n---\nbattleGame: {units: [{id: 1, hp: 6}, {id: 2, hp: 8}]}\n", null, new HashSet<int> { 1 }));
        var plain = StepMasks([], "kneel", 0, false).Select(static mask => mask.Path).ToArray();
        Assert.Equal(["battleGame.animFrame"], plain);
        Assert.Contains("rng", StepMasks([], "kneel", 1, false).Select(static mask => mask.Path));
        Assert.Contains("battleGame.units*", StepMasks([], "kneel", 1, true).Select(static mask => mask.Path));
        Assert.Contains("battleGame.nodes*", StepMasks([], "endturn", 0, false).Select(static mask => mask.Path));
        Assert.DoesNotContain("battleGame.nodes*", StepMasks([], "walk", 3, true).Select(static mask => mask.Path));
        // S19f: a casualty in one side only leaves another unit selected and a soldier out of the base's list; a hostile turn leaves the selection only when a hit differed the morale of a player unit (a panic); neither without.
        Assert.Contains("bases[].soldiers*", StepMasks([], "walk", 0, true).Select(static mask => mask.Path));
        Assert.Contains("battleGame.selectedUnit", StepMasks([], "walk", 0, true).Select(static mask => mask.Path));
        Assert.Contains("battleGame.selectedUnit", StepMasks([], "endturn", 2, false, true).Select(static mask => mask.Path));
        Assert.DoesNotContain("battleGame.selectedUnit", StepMasks([], "endturn", 2, false).Select(static mask => mask.Path));
        Assert.DoesNotContain("battleGame.selectedUnit", StepMasks([], "endturn", 0, false).Select(static mask => mask.Path));
        Assert.DoesNotContain("battleGame.selectedUnit", StepMasks([], "walk", 2, false).Select(static mask => mask.Path));
    }
}
