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
    /// what the flight changes: the panicked unit's tile, facing, energy and what it last saw, the items it holds or held (the dropped weapon's owner and place), the tile data its view lit, and the random seed.
    /// The unit and item masks reach only the panicked units and their items (<see cref="Differing"/> folds them to <c>[panicked]</c>; branch audit C-M2), here and in the save after each step of that oracle
    /// (<see cref="MasksOf"/>).
    /// </summary>
    internal static readonly SaveMask[] PanicMasks =
    [
        new("rng", "a panic draws from each side's own stream"),
        new("battleGame.binTiles", "the flight ends on another tile, which changes the tiles the unit's view discovered"),
        new("battleGame.items[panicked].*", "the panicked unit drops its weapon on the tile it fled to"),
        new("battleGame.units[panicked].direction", "the flight's facing"),
        new("battleGame.units[panicked].energy", "the flight's cost"),
        new("battleGame.units[panicked].motionPoints", "the flight's cost"),
        new("battleGame.units[panicked].position[]", "the flight's end tile"),
        new("battleGame.units[panicked].tileLastSpotted*", "what the unit saw from the tile it fled to"),
        new("battleGame.units[panicked].turnsSinceSeenBy*", "what the unit saw from the tile it fled to"),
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
    internal static string[] Differing(string referenceBody, string portText, IReadOnlyList<SaveMask>? masks = null, IReadOnlySet<int>? excludedUnits = null, MaskUse? used = null, IReadOnlySet<int>? excludedItems = null, IReadOnlySet<int>? panicked = null)
    {
        var reference = Root(referenceBody, 0);
        var port = Root(portText, 1);
        var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var examples = new Dictionary<string, string>(StringComparer.Ordinal);
        Walk(reference, port, "", found, examples, new Scope(excludedUnits, excludedItems, panicked ?? new HashSet<int>()));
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

    /// <summary>
    /// The units and items <see cref="Walk"/> pairs by ID and leaves out (a unit a step touched, an item a touched unit held: <see cref="BattleOracleTests.StepTouch"/>), and the load's panicked units, whose
    /// entries, and the items they hold or held, fold to <c>[panicked]</c> so that <see cref="PanicMasks"/> reach them and no other unit or item (branch audit C-M2).
    /// </summary>
    private sealed record Scope(IReadOnlySet<int>? Units, IReadOnlySet<int>? Items, IReadOnlySet<int> Panicked);

    private static int IdOf(YamlNode entry, string key) =>
        entry is YamlMappingNode map && map.Entries.LastOrDefault(item => item.ScalarKey == key)?.Value is YamlScalarNode { Value: var text } && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : -1;

    /// <summary>The index of an entry of the battle's units or items as the path folds it: <c>[panicked]</c> for a panicked unit and an item one of them holds or held in either side, <c>[]</c> for the others.</summary>
    private static string Folded(string path, YamlNode one, YamlNode other, Scope scope)
    {
        if (scope.Panicked.Count == 0) return path + "[]";
        var mine = path switch
        {
            "battleGame.units" => scope.Panicked.Contains(IdOf(one, "id")) || scope.Panicked.Contains(IdOf(other, "id")),
            "battleGame.items" => new[] { one, other }.Any(item => scope.Panicked.Contains(IdOf(item, "owner")) || scope.Panicked.Contains(IdOf(item, "previousOwner"))),
            _ => false,
        };
        return path + (mine ? "[panicked]" : "[]");
    }

    /// <summary>
    /// The items of a step's save left out by ID: the ones the transitions found a touched unit held or the step created after a fall (<see cref="BattleOracleTests.StepTouch.Disturbed"/>), the ones a
    /// touched unit owns, owned or is the corpse of in either side's save, and the ammunition loaded in any of them (a reactor's spent clip). Null when the units are not paired by ID.
    /// </summary>
    private static HashSet<int>? ItemsLeftOut(YamlSequenceNode one, YamlSequenceNode other, Scope scope)
    {
        if (scope.Items is null) return null;
        var units = scope.Units ?? new HashSet<int>();
        var all = one.Items.Concat(other.Items).ToArray();
        var left = new HashSet<int>(scope.Items);
        foreach (var item in all)
            if (units.Contains(IdOf(item, "owner")) || units.Contains(IdOf(item, "previousOwner")) || units.Contains(IdOf(item, "unit"))) left.Add(IdOf(item, "id"));
        // The ammunition of a left-out weapon, in either side (the weapon's ammoItem and its slots).
        for (var grown = true; grown;)
        {
            grown = false;
            foreach (var item in all.Where(item => left.Contains(IdOf(item, "id"))))
                foreach (var ammo in AmmoOf(item))
                    grown |= left.Add(ammo);
        }
        return left;
    }

    private static IEnumerable<int> AmmoOf(YamlNode item)
    {
        if (item is not YamlMappingNode map) yield break;
        foreach (var entry in map.Entries)
        {
            if (entry.ScalarKey == "ammoItem" && entry.Value is YamlScalarNode { Value: var text } && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) yield return id;
            if (entry.ScalarKey == "ammoItemSlots" && entry.Value is YamlSequenceNode slots)
                foreach (var slot in slots.Items)
                    if (slot is YamlScalarNode { Value: var value } && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ammo) && ammo >= 0) yield return ammo;
        }
    }

    private static void Walk(YamlNode? left, YamlNode? right, string path, SortedDictionary<string, int> found, Dictionary<string, string> examples, Scope scope)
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
                // The units (the items) are paired by ID when some are left out (a unit a step touched, a unit one side created; an item a touched unit held): the others are compared whole.
                var excluded = path switch { "battleGame.units" => scope.Units, "battleGame.items" or "battleGame.itemsSpecial" => ItemsLeftOut(many, other, scope), _ => null };
                if (excluded is not null)
                {
                    static Dictionary<int, YamlNode> ById(YamlSequenceNode entries) => entries.Items.ToDictionary(static entry => IdOf(entry, "id"));
                    var (byReference, byPort) = (ById(many), ById(other));
                    foreach (var id in byReference.Keys.Union(byPort.Keys).Where(id => !excluded.Contains(id)).Order())
                    {
                        if (!byReference.TryGetValue(id, out var a) || !byPort.TryGetValue(id, out var b)) Add(path + (a is null ? "[+port]" : "[+reference]"));
                        else Walk(a, b, Folded(path, a, b, scope), found, examples, scope);
                    }
                    break;
                }
                if (many.Items.Count != other.Items.Count) { Add(path + "[count]"); break; }
                for (var i = 0; i < many.Items.Count; i++) Walk(many.Items[i], other.Items[i], Folded(path, many.Items[i], other.Items[i], scope), found, examples, scope);
                break;
            case YamlMappingNode map:
                var peer = (YamlMappingNode)right;
                var keys = map.Entries.Select(static entry => entry.ScalarKey ?? "?").Concat(peer.Entries.Select(static entry => entry.ScalarKey ?? "?")).Distinct().ToArray();
                foreach (var key in keys.Where(static key => !key.StartsWith(PortKeyPrefix, StringComparison.Ordinal)))
                {
                    // The reference's writer repeats two keys of a unit (the first holds an address, the second the value): the last entry is the one that means it.
                    var a = map.Entries.LastOrDefault(entry => entry.ScalarKey == key)?.Value;
                    var b = peer.Entries.LastOrDefault(entry => entry.ScalarKey == key)?.Value;
                    Walk(a, b, path.Length == 0 ? key : path + "." + key, found, examples, scope);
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
        var panicked = BattleOracleTests.LoadPanics(expected.RootElement);
        AssertSame(Differing(SaveOf(expected.RootElement), text, MasksOf(panicked), null, use, null, panicked));
    }

    /// <summary>
    /// The masks of the save after a transition step: the reference's animation frame (the harness's state loop ticks it, the port has no animation), the hostile turn's own bookkeeping after the end of
    /// the turn, and what a draw decides once a step touched a unit (<paramref name="touch"/>, <see cref="BattleOracleTests.StepTouch"/>): the random seed after any touch; the touched units and the items
    /// they held are left out by ID (<see cref="Differing"/>), not by mask; the tiles' fire, smoke and discovery once a unit fell or stood on another tile in the two sides, and after the end of the turn;
    /// the items one side lacks and the casualties' records once a unit fell; the base's soldiers at the end of the turn only when a unit fell in it, and after a hostile turn that touched a unit the
    /// other units' spotting bookkeeping. A step whose sides diverged (a unit fell in one side
    /// only) leaves out the units, the selection and the base's soldiers, and a step the comparison of the records did not reach (<paramref name="touch"/> null) leaves out every unit and item (branch
    /// audit C-M2).
    /// </summary>
    internal static SaveMask[] StepMasks(IReadOnlyList<SaveMask> masks, string step, BattleOracleTests.StepTouch? touch)
    {
        var list = new List<SaveMask>(masks) { new("battleGame.animFrame", "the harness's state loop advances the reference's animation frame; the port keeps and writes the loaded value but never advances it") };
        var endTurn = step == "endturn";
        var unknown = touch is null;
        if (endTurn)
        {
            list.Add(new("rng", "the hostile turn's draws come from each side's own stream"));
            list.Add(new("battleGame.nodes*", "the hostile units' patrol bookkeeping (a node taken, a node's type after a move) follows their moves by a draw"));
            list.Add(new("battleGame.tags*", "the battle's script tags follow the hostile turn's kills and hits"));
            list.Add(new("battleGame.totalTiles", "a blast or a transformation in the hostile turn changes the tiles by a draw"));
        }
        if (unknown || touch!.Touched.Count > 0) list.Add(new("rng", "a hit's draws come from each side's own stream"));
        if (unknown || endTurn || touch!.Casualty || touch.Displaced) list.Add(new("battleGame.binTiles", "a fall, a unit on another tile or a hostile move changes the tiles' fire, smoke and discovery by a draw"));
        if (unknown) list.Add(new("battleGame.items*", "the step's touched units are not known, so neither are the items they held"));
        if (unknown || touch!.Casualty)
        {
            list.Add(new("battleGame.items[+port]", "a casualty's corpse and the items a fall destroyed follow the shot that decided it"));
            list.Add(new("battleGame.items[+reference]", "a casualty's corpse and the items a fall destroyed follow the shot that decided it"));
            list.Add(new("deadSoldiers*", "a casualty's record follows the shot that decided it"));
        }
        // An untouched unit's fields are compared after the end of the turn but its spotting bookkeeping: which hostile unit saw it, and from where, follows the hostile units' moves (draws).
        if (endTurn && (unknown || touch!.Touched.Count > 0))
            foreach (var field in new[] { "tileLastSpotted*", "turnsSinceSeenBy*", "turnsSinceSpotted*", "turnsLeftSpottedForSnipers*" })
                list.Add(new($"battleGame.units[].{field}", "the hostile turn's moves (draws) decide which hostile unit saw the unit and from which tile"));
        if (endTurn && touch?.Fell == true) list.Add(new("bases[].soldiers*", "a soldier a hostile shot killed leaves the base's list by a draw"));
        if (unknown || touch!.Diverged) list.Add(new("battleGame.units*", "the sides' units differ by a casualty in one side only"));
        // S19f: the selected unit is the one a casualty or a panic leaves selected, and a soldier a shot killed in one side only leaves the base's list.
        if (unknown || touch!.Diverged || endTurn && touch.Panicked) list.Add(new("battleGame.selectedUnit", "a casualty or a panic in one side only leaves another unit selected"));
        if (unknown || touch!.Diverged) list.Add(new("bases[].soldiers*", "a soldier a shot killed in one side only leaves the base's list"));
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
        var touchedBy = new Dictionary<string, BattleOracleTests.StepTouch>();
        BattleOracleTests.DifferingTransitions(expected.RootElement.GetProperty("battle"), before, reference, actual.RootElement, panicked, (step, touch) => touchedBy[step] = touch);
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
            var seen = touchedBy.GetValueOrDefault(step);
            var masks = StepMasks(MasksOf(panicked), step, seen);
            differing.AddRange(Differing(left.GetString()!, right.GetString()!, masks, seen?.Touched, use, seen?.Disturbed, panicked).Select(path => $"{step}: {path}"));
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
        var panicked = BattleOracleTests.LoadPanics(expected.RootElement);
        AssertSame(Differing(one.GetString()!, other.GetString()!, [.. MasksOf(panicked), .. OutcomeMasks], null, use, null, panicked));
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
        static BattleOracleTests.StepTouch Touch(int[]? touched = null, bool diverged = false, bool panicked = false, int[]? disturbed = null, bool casualty = false, bool displaced = false, bool fell = false) =>
            new(new HashSet<int>(touched ?? []), diverged, panicked, new HashSet<int>(disturbed ?? []), casualty, displaced, fell);
        static string[] Paths(string step, BattleOracleTests.StepTouch? touch) => [.. StepMasks([], step, touch).Select(static mask => mask.Path)];
        Assert.Equal(["battleGame.animFrame"], Paths("kneel", Touch()));
        Assert.Contains("rng", Paths("kneel", Touch([1])));
        Assert.Contains("battleGame.units*", Paths("kneel", Touch([1], diverged: true)));
        Assert.Contains("battleGame.nodes*", Paths("endturn", Touch()));
        Assert.DoesNotContain("battleGame.nodes*", Paths("walk", Touch([3], diverged: true)));
        // A step the records' comparison did not reach leaves out every unit and item.
        Assert.Contains("battleGame.units*", Paths("walk", null));
        Assert.Contains("battleGame.items*", Paths("walk", null));
        // S19f: a casualty in one side only leaves another unit selected and a soldier out of the base's list; a hostile turn leaves the selection only when a hit differed the morale of a player unit (a panic); neither without.
        Assert.Contains("bases[].soldiers*", Paths("walk", Touch(diverged: true)));
        Assert.Contains("battleGame.selectedUnit", Paths("walk", Touch(diverged: true)));
        Assert.Contains("battleGame.selectedUnit", Paths("endturn", Touch([2], panicked: true)));
        Assert.DoesNotContain("battleGame.selectedUnit", Paths("endturn", Touch([2])));
        Assert.DoesNotContain("battleGame.selectedUnit", Paths("endturn", Touch()));
        Assert.DoesNotContain("battleGame.selectedUnit", Paths("walk", Touch([2])));
    }

    /// <summary>
    /// Branch audit C-M2: the step masks reach what their cause touches. A touch leaves out the touched units and the items they held by ID, not every unit and item; the tiles only once a unit fell or
    /// stood on another tile (or after the end of the turn); the items one side lacks and the casualties' records only once a unit fell; the end of the turn leaves out no unit field of an untouched unit
    /// and no base soldier unless a unit fell in it.
    /// </summary>
    [Fact]
    public void TheStepMasksReachOnlyTheTouchedUnitsTheirItemsAndTheTurnsWithACasualty()
    {
        static BattleOracleTests.StepTouch Touch(int[] touched, int[]? disturbed = null, bool casualty = false, bool displaced = false, bool fell = false) =>
            new(new HashSet<int>(touched), false, false, new HashSet<int>(disturbed ?? []), casualty, displaced, fell);
        const string Reference = "battleGame: {binTiles: a, units: [{id: 1, hp: 5}, {id: 2, hp: 7}], items: [{id: 8, owner: 1, ammoqty: 3}, {id: 9, owner: 2, ammoqty: 4}]}\ndeadSoldiers: []\nbases: [{soldiers: [{id: 2, rank: 1}]}]\n";
        string Port(string tiles = "a", int hpOfOne = 5, int hpOfTwo = 7, int ammoOfEight = 3, int ammoOfNine = 4, string extra = "", int rank = 1, string dead = "[]") =>
            $"---\n---\nbattleGame: {{binTiles: {tiles}, units: [{{id: 1, hp: {hpOfOne}}}, {{id: 2, hp: {hpOfTwo}}}], items: [{{id: 8, owner: 1, ammoqty: {ammoOfEight}}}, {{id: 9, owner: 2, ammoqty: {ammoOfNine}}}{extra}]}}\ndeadSoldiers: {dead}\nbases: [{{soldiers: [{{id: 2, rank: {rank}}}]}}]\n";
        string[] Compare(string port, string step, BattleOracleTests.StepTouch touch) => Differing(Reference, port, StepMasks([], step, touch), touch.Touched, null, touch.Disturbed);
        var hit = Touch([1], [8]);
        // The touched unit and the ammunition it spent are left out; the untouched unit, its item, the tiles and the base's soldiers are compared.
        Assert.Empty(Compare(Port(hpOfOne: 4, ammoOfEight: 2), "walk", hit));
        Assert.Equal(["battleGame.units[].hp (reference | port: 7 | 6)"], Compare(Port(hpOfTwo: 6), "walk", hit));
        Assert.Equal(["battleGame.items[].ammoqty (reference | port: 4 | 3)"], Compare(Port(ammoOfNine: 3), "walk", hit));
        Assert.Equal(["battleGame.binTiles (reference | port: a | b)"], Compare(Port(tiles: "b"), "walk", hit));
        Assert.Equal(["battleGame.items[+port]"], Compare(Port(extra: ", {id: 12, owner: -1}"), "walk", hit));
        Assert.Equal(["deadSoldiers[count]"], Compare(Port(dead: "[{id: 1}]"), "walk", hit));
        // A fall (in this step or an earlier one) leaves out the tiles, the corpse and the casualty's record; a unit on another tile leaves out the tiles.
        Assert.Empty(Compare(Port(tiles: "b", extra: ", {id: 12, owner: -1}", dead: "[{id: 1}]"), "walk", Touch([1], [8], casualty: true)));
        Assert.Empty(Compare(Port(tiles: "b"), "walk", Touch([1], [8], displaced: true)));
        // The end of the turn: an untouched unit and an item no touched unit held are compared, and the base's soldiers but in a turn where a unit fell.
        Assert.Equal(["battleGame.units[].hp (reference | port: 7 | 6)"], Compare(Port(hpOfTwo: 6), "endturn", Touch([])));
        Assert.Equal(["battleGame.items[].ammoqty (reference | port: 4 | 3)"], Compare(Port(ammoOfNine: 3), "endturn", hit));
        Assert.Equal(["bases[].soldiers[].rank (reference | port: 1 | 2)"], Compare(Port(rank: 2), "endturn", hit));
        Assert.Empty(Compare(Port(rank: 2), "endturn", Touch([1], [8], casualty: true, fell: true)));
        Assert.Empty(Compare(Port(tiles: "b"), "endturn", Touch([])));
        // After a hostile turn that moved a unit, an untouched unit's spotting bookkeeping is left out and its other fields are not; in another step it is compared.
        const string Spotted = "battleGame: {units: [{id: 2, hp: 7, tileLastSpottedByHostile: 5, turnsSinceSpotted: 1}]}\n";
        Assert.Empty(Differing(Spotted, "---\n---\n" + Spotted.Replace("5, turnsSinceSpotted: 1", "6, turnsSinceSpotted: 255"), StepMasks([], "endturn", Touch([3])), new HashSet<int> { 3 }, null, new HashSet<int>()));
        Assert.Equal(["battleGame.units[].hp (reference | port: 7 | 6)"], Differing(Spotted, "---\n---\n" + Spotted.Replace("hp: 7, tileLastSpottedByHostile: 5", "hp: 6, tileLastSpottedByHostile: 6"), StepMasks([], "endturn", Touch([3])), new HashSet<int> { 3 }, null, new HashSet<int>()));
        Assert.Equal(["battleGame.units[].tileLastSpottedByHostile (reference | port: 5 | 6)"], Differing(Spotted, "---\n---\n" + Spotted.Replace("5, turnsSinceSpotted", "6, turnsSinceSpotted"), StepMasks([], "walk", Touch([3])), new HashSet<int> { 3 }, null, new HashSet<int>()));
        // The clip loaded in a touched unit's weapon and a touched unit's corpse are left out; the same item of an untouched unit is compared.
        const string Loaded = "battleGame: {units: [{id: 1}, {id: 2}], items: [{id: 8, owner: 1, ammoItem: 10}, {id: 9, owner: 2, ammoItemSlots: [11, -1]}, {id: 10, ammoqty: 5}, {id: 11, ammoqty: 5}, {id: 12, unit: 1, position: [1, 1, 0]}]}\n";
        string LoadedPort(int ten, int eleven, string corpse) => "---\n---\n" + Loaded.Replace("{id: 10, ammoqty: 5}", $"{{id: 10, ammoqty: {ten}}}").Replace("{id: 11, ammoqty: 5}", $"{{id: 11, ammoqty: {eleven}}}").Replace("position: [1, 1, 0]", $"position: {corpse}");
        Assert.Empty(Differing(Loaded, LoadedPort(3, 5, "[2, 1, 0]"), StepMasks([], "walk", hit), hit.Touched, null, new HashSet<int>()));
        Assert.Equal(["battleGame.items[].ammoqty (reference | port: 5 | 3)"], Differing(Loaded, LoadedPort(5, 3, "[1, 1, 0]"), StepMasks([], "walk", hit), hit.Touched, null, new HashSet<int>()));
    }

    /// <summary>
    /// Branch audit C-M2: the panic masks reach the panicked units and the items they hold or held (folded to <c>[panicked]</c>), not the other units' tile, facing or energy, nor the other items.
    /// </summary>
    [Fact]
    public void ThePanicMasksReachOnlyThePanickedUnitsAndTheirItems()
    {
        const string Reference = "battleGame: {units: [{id: 1, direction: 2, energy: 50, position: [1, 1, 0]}, {id: 7, direction: 2, energy: 50, position: [3, 3, 0]}], items: [{id: 8, owner: 1, position: [1, 1, 0]}, {id: 9, owner: 7, position: [3, 3, 0]}]}\n";
        string Port(int directionOfOne = 2, int energyOfOne = 50, string positionOfOne = "[1, 1, 0]", int directionOfSeven = 2, string positionOfSeven = "[3, 3, 0]", string eight = "owner: 1, position: [1, 1, 0]", string nine = "owner: 7, position: [3, 3, 0]") =>
            $"---\n---\nbattleGame: {{units: [{{id: 1, direction: {directionOfOne}, energy: {energyOfOne}, position: {positionOfOne}}}, {{id: 7, direction: {directionOfSeven}, energy: 50, position: {positionOfSeven}}}], items: [{{id: 8, {eight}}}, {{id: 9, {nine}}}]}}\n";
        var panicked = new HashSet<int> { 7 };
        string[] Compare(string port) => Differing(Reference, port, MasksOf(panicked), null, null, null, panicked);
        // The panicked unit 7's flight and its dropped weapon (now unowned, its previous owner 7) are left out.
        Assert.Empty(Compare(Port(directionOfSeven: 5, positionOfSeven: "[4, 4, 0]", nine: "previousOwner: 7, position: [4, 4, 0]")));
        // Unit 1's tile, facing and energy and unit 1's item are compared.
        Assert.Equal(["battleGame.units[].direction (reference | port: 2 | 5)"], Compare(Port(directionOfOne: 5)));
        Assert.Equal(["battleGame.units[].energy (reference | port: 50 | 40)"], Compare(Port(energyOfOne: 40)));
        Assert.Equal(["battleGame.units[].position[] (reference | port: 1 | 2)"], Compare(Port(positionOfOne: "[2, 1, 0]")));
        Assert.Equal(["battleGame.items[].position[] (reference | port: 1 | 2)"], Compare(Port(eight: "owner: 1, position: [2, 1, 0]")));
        // Without a panic nothing is masked.
        Assert.Equal(["battleGame.units[].direction (reference | port: 2 | 5)"], Differing(Reference, Port(directionOfSeven: 5), MasksOf(new HashSet<int>())));
    }
}
