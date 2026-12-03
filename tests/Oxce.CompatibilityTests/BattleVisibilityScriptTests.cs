using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Scripting.Globals;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleVisibilityScriptTests;
using static Oxce.CompatibilityTests.BattleStartTests;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleTestTerrain;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S8: the <c>visibilityUnit</c> script family end to end (<c>ModScript::VisibilityUnit</c> at <c>TileEngine::visible</c> and
/// <c>isTileInLOS</c>): the parser's inputs, the armor's script and the global events in the reference's order, the tag getters the battle binds,
/// the compile-time refusal of what the host lacks, a scripted battle saved and loaded, and the allocation-free run.
/// </summary>
public sealed class BattleVisibilityScriptTests
{
    internal const string Done = "return current_visibility visibility_mode;";

    /// <summary>The armor's <c>scripts:</c> node with a visibilityUnit body (one statement per line), as extra lines of the soldier's armor.</summary>
    private static string Script(string body) =>
        "    scripts:\n      visibilityUnit: |\n" + string.Concat(body.Split('\n').Select(static line => "        " + line + "\n"));

    internal static Arena Scripted(string body, int distance = 5, string armorExtra = "", Func<string, string>? edit = null) =>
        Flat(distance: distance, soldierExtra: armorExtra + Script(body), edit: edit);

    private static int Hook(Arena arena, int quality = 77, int tile = -1, int distance = 0, int distanceMax = 0, int targetMax = 0, int smoke = 0, int fire = 0,
        int smokeNear = 0, int fireNear = 0, bool noTarget = false)
    {
        var inputs = new BattleVisibilityInputs(arena.Battle, arena.Soldier, noTarget ? null : arena.Alien, tile < 0 ? arena.Tile(15, 10) : tile, distance, distanceMax, targetMax,
            smoke, fire, smokeNear, fireNear);
        return arena.Battle.Hooks.VisibilityUnit(inputs, quality);
    }

    // ---- the inputs ----

    [Theory]
    [InlineData("set current_visibility default_visibility;", 77)]
    [InlineData("set current_visibility distance;", 11)]
    [InlineData("set current_visibility distance_max;", 12)]
    [InlineData("set current_visibility distance_target_max;", 13)]
    [InlineData("set current_visibility smoke_density;", 14)]
    [InlineData("set current_visibility fire_density;", 15)]
    [InlineData("set current_visibility smoke_density_near_observer;", 16)]
    [InlineData("set current_visibility fire_density_near_observer;", 17)]
    public void EachScalarInputOfTheParserReachesTheScript(string statement, int expected)
    {
        var arena = Scripted(statement + " " + Done);
        Assert.Equal(expected, Hook(arena, 77, distance: 11, distanceMax: 12, targetMax: 13, smoke: 14, fire: 15, smokeNear: 16, fireNear: 17));
    }

    [Fact]
    public void TheObserverTheTargetTheTileAndTheRulesReachTheScript()
    {
        var arena = Scripted("observer_unit.getId current_visibility; " + Done);
        Assert.Equal(arena.Soldier.Id, Hook(arena));
        arena = Scripted("target_unit.getId current_visibility; " + Done);
        Assert.Equal(arena.Alien.Id, Hook(arena));
        // A tile alone (the line of sight of a shot at a tile) has no target unit: the script's pointer is null, and its getter answers 0.
        var target = Scripted("target_unit.getId current_visibility; if eq target_unit null; set current_visibility 99; end; " + Done);
        Assert.Equal(99, Hook(target, noTarget: true));
        var tileArena = Scripted("var ptr Tile t; set t target_tile; t.getPosition.getX current_visibility; " + Done);
        Assert.Equal(15, Hook(tileArena, tile: tileArena.Tile(15, 10)));
        Assert.Equal(7, Hook(tileArena, tile: tileArena.Tile(7, 10)));
        var rules = Scripted("if neq rules null; set current_visibility 5; end; " + Done);
        Assert.Equal(5, Hook(rules));
    }

    [Fact]
    public void ASightCallRunsTheScriptWithTheValuesTheEngineWorkedOut()
    {
        var arena = Scripted(Done, distance: 6);
        var recorder = new Recorder(arena.Battle.Hooks);
        arena.Battle.Hooks = recorder;
        for (var x = 13; x <= 14; x++) arena.Map.SetSmoke(arena.Tile(x, 10), 15);
        arena.See();
        var soldiersLook = recorder.Calls.Single(static call => call.Inputs.Viewer.Faction == BattleFaction.Player && call.Inputs.Target is not null);
        var inputs = soldiersLook.Inputs;
        // Day: the unit's own distance is 20 tiles, the line's 20 * 16 and a quarter tile; the smoke is the two tiles' 15 each of a 24-voxel scale.
        Assert.Equal((arena.Soldier.Id, arena.Alien.Id, arena.Tile(16, 10), 20, 324), (inputs.Viewer.Id, inputs.Target!.Id, inputs.Tile, inputs.DistanceTargetMax, inputs.DistanceMax));
        Assert.True(inputs.Smoke > 0 && inputs.Fire == 0 && inputs.Distance > 0);
        var factor = 100 - Math.Clamp(arena.Soldier.Vision.VisibilityThroughSmoke, 0, 100);
        // The quality is the engine's formula over exactly these inputs.
        Assert.Equal(inputs.DistanceMax - inputs.Distance - (inputs.Smoke - inputs.SmokeNearObserver / 2) * factor * inputs.DistanceMax / (3 * 20 * 100 * 16),
            soldiersLook.Quality);
    }

    private sealed class Recorder(IBattleHooks inner) : IBattleHooks
    {
        public List<(BattleVisibilityInputs Inputs, int Quality)> Calls { get; } = [];

        public int VisibilityUnit(in BattleVisibilityInputs inputs, int quality)
        {
            Calls.Add((inputs, quality));
            return inner.VisibilityUnit(inputs, quality);
        }
    }

    // ---- what the script changes ----

    [Fact]
    public void ABattleWithNoScriptKeepsTheDefaultHooksAndASightEqualToThePlainOne()
    {
        var plain = Flat(distance: 5);
        Assert.IsType<DefaultBattleHooks>(plain.Battle.Hooks);
        Assert.True(Arena.Sees(plain.Soldier, plain.Alien));
        // An armor with a script that changes nothing sees as the plain one does.
        var identity = Scripted(Done, distance: 5);
        Assert.IsType<BattleVisibilityScripts>(identity.Battle.Hooks);
        Assert.True(Arena.Sees(identity.Soldier, identity.Alien));
        Assert.Equal(plain.Soldier.VisibleTiles.OrderBy(static tile => tile), identity.Soldier.VisibleTiles.OrderBy(static tile => tile));
    }

    [Fact]
    public void AScriptHidesAUnitPastADistanceAndOnlyForTheArmorItIsOn()
    {
        const string Body = "if gt distance 64; set current_visibility 0; end; " + Done;
        var near = Scripted(Body, distance: 3);
        Assert.True(Arena.Sees(near.Soldier, near.Alien));
        var far = Scripted(Body, distance: 5);
        Assert.False(Arena.Sees(far.Soldier, far.Alien));
        // The alien's armor has no script: it still sees the soldier, and the viewer's armor decides, not the target's.
        Assert.True(Arena.Sees(far.Alien, far.Soldier));
    }

    [Fact]
    public void AScriptHidesAUnitInSmokeThatTheEngineAloneSees()
    {
        const string Body = "if gt smoke_density 0; set current_visibility 0; end; " + Done;
        var arena = Scripted(Body, distance: 6);
        for (var x = 13; x <= 14; x++) arena.Map.SetSmoke(arena.Tile(x, 10), 15);
        arena.See();
        Assert.False(Arena.Sees(arena.Soldier, arena.Alien));
        // The same smoke with no script: the quality is 68, the unit is seen (SmokeBetweenTheUnitsReducesTheQualityOfSightUntilItIsGone).
        var plain = Flat(distance: 6);
        for (var x = 13; x <= 14; x++) plain.Map.SetSmoke(plain.Tile(x, 10), 15);
        plain.See();
        Assert.True(Arena.Sees(plain.Soldier, plain.Alien));
    }

    [Fact]
    public void AScriptCanRaiseTheQualityAUnitInTheSmokeIsThenSeen()
    {
        var arena = Scripted("if gt smoke_density 0; set current_visibility default_visibility; add current_visibility 1000; end; " + Done, distance: 6);
        for (var x = 12; x <= 15; x++) arena.Map.SetSmoke(arena.Tile(x, 10), 15);
        arena.See();
        Assert.True(Arena.Sees(arena.Soldier, arena.Alien));
    }

    [Fact]
    public void ATileOnlyLineOfSightRunsTheScriptWithNoTargetUnit()
    {
        var arena = Scripted("if eq target_unit null; set current_visibility 0; end; " + Done, distance: 5);
        var recorder = new Recorder(arena.Battle.Hooks);
        arena.Battle.Hooks = recorder;
        var weapon = arena.Battle.InventoryOf(arena.Soldier).First();
        var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, weapon, new BattlePosition(14, 10, 0));
        var seen = arena.Battle.Sight().IsTileInLos(action, arena.Tile(14, 10), drawing: false);
        Assert.False(seen);
        var call = Assert.Single(recorder.Calls, static call => call.Inputs.Target is null);
        Assert.Equal(arena.Tile(14, 10), call.Inputs.Tile);
        Assert.Equal(20, call.Inputs.DistanceTargetMax);
    }

    // ---- the events ----

    internal static string Events(params (string Offset, string Code)[] events) =>
        "\nextended:\n  scripts:\n    visibilityUnit:\n" + string.Concat(events.Select(static (entry, index) =>
            $"      - new: sight-{index}\n        offset: {entry.Offset}\n        code: |\n          {entry.Code}\n"));

    [Fact]
    public void TheGlobalEventsRunBeforeAndAfterTheArmorsScriptInOrder()
    {
        var events = Events(("-1", "set current_visibility 3; " + Done), ("1", "mul current_visibility 2; " + Done));
        var arena = Scripted("add current_visibility 100; " + Done, edit: rules => rules + events);
        // (3 set by the event before, + 100 by the armor's script) * 2 by the event after: the reference's order, not 3 + 200 or 77 and the like.
        Assert.Equal(206, Hook(arena, 77));
        // An armor with no script still gets the events: the identity stands between them.
        var plain = Flat(distance: 5, edit: rules => rules + events);
        Assert.IsType<BattleVisibilityScripts>(plain.Battle.Hooks);
        Assert.Equal(6, Hook(plain, 77));
    }

    // ---- the tag getters ----

    private const string TagRules = "\nextended:\n  tags:\n    BattleUnit: {UNIT_TAG: int}\n    BattleItem: {ITEM_TAG: int}\n    RuleArmor: {RARMOR_TAG: int}\n" +
        "    RuleItem: {RITEM_TAG: int}\n    RuleMod: {MOD_TAG: int}\n    RuleSoldier: {RSOLDIER_TAG: int}\n    GeoscapeSoldier: {SOLDIER_OWN: int}\n    RuleSkill: {RSKILL_TAG: int}\n    RuleResearch: {RRESEARCH_TAG: int}\n" +
        "  globals: {MOD_TAG: 41}\n" +
        "soldiers:\n  - type: RECRUIT\n    tags: {RSOLDIER_TAG: 21}\n" +
        "skills:\n  - type: SKILL_T\n    tags: {RSKILL_TAG: 31}\n" +
        "research:\n  - name: RESEARCH_T\n    cost: 1\n    tags: {RRESEARCH_TAG: 51}\n";

    private static Arena Tagged(string body)
    {
        var arena = Scripted(body, armorExtra: "    tags: {RARMOR_TAG: 11}\n", edit: rules => Replaced(rules + TagRules, "  - type: GUN\n    battleType: 1\n",
            "  - type: GUN\n    battleType: 1\n    tags: {RITEM_TAG: 61}\n"));
        arena.Soldier.ScriptValues = Values(arena, "BattleUnit", "Tag.UNIT_TAG", 7);
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).Where(static item => item.ItemType == "GUN"))
            item.ScriptValues = Values(arena, "BattleItem", "Tag.ITEM_TAG", 9);
        return arena;
    }

    /// <summary>The own values of a unit or an item (the generator leaves them null until a script or a save gives one) with one tag set.</summary>
    private static ScriptValueState Values(Arena arena, string owner, string tag, int value)
    {
        var tags = arena.Campaign.Content.Tags;
        var state = new ScriptValueState(tags, tags.Types.Single(type => type.Name == owner).Id);
        state.Set(tag, value);
        return state;
    }

    [Theory]
    [InlineData("observer_unit.getTag current_visibility Tag.UNIT_TAG;", 7)]
    [InlineData("observer_unit.getTag current_visibility Tag.RARMOR_TAG;", 11)]
    [InlineData("var ptr RuleArmor a; observer_unit.getRuleArmor a; a.getTag current_visibility Tag.RARMOR_TAG;", 11)]
    [InlineData("var ptr RuleMod m; set m rules; m.getTag current_visibility Tag.MOD_TAG;", 41)]
    [InlineData("rules.getTag current_visibility Tag.MOD_TAG;", 41)]
    [InlineData("var ptr RuleSkill s; rules.getRuleSkill s \"SKILL_T\"; s.getTag current_visibility Tag.RSKILL_TAG;", 31)]
    [InlineData("var ptr RuleResearch r; rules.getRuleResearch r \"RESEARCH_T\"; r.getTag current_visibility Tag.RRESEARCH_TAG;", 51)]
    [InlineData("var ptr RuleSoldier s; rules.getRuleSoldier s \"RECRUIT\"; s.getTag current_visibility Tag.RSOLDIER_TAG;", 21)]
    [InlineData("var ptr RuleSoldier s; observer_unit.getRuleSoldier s; s.getTag current_visibility Tag.RSOLDIER_TAG;", 21)]
    [InlineData("var ptr GeoscapeSoldier g; observer_unit.getGeoscapeSoldier g; g.getTag current_visibility Tag.RSOLDIER_TAG;", 21)]
    [InlineData("var ptr RuleItem i; rules.getRuleItem i \"GUN\"; i.getTag current_visibility Tag.RITEM_TAG;", 61)]
    [InlineData("var ptr BattleItem i; observer_unit.getRightHandWeapon i; i.getTag current_visibility Tag.ITEM_TAG;", 9)]
    [InlineData("var ptr BattleItem i; observer_unit.getRightHandWeapon i; i.getTag current_visibility Tag.RITEM_TAG;", 61)]
    [InlineData("var ptr BattleUnit u; target_tile.getUnit u; u.getTag current_visibility Tag.UNIT_TAG;", 0)]
    [InlineData("var ptr BattleItem i; set i null; i.getTag current_visibility Tag.ITEM_TAG;", 0)]
    public void ATagGetterReadsTheOwnersValueOrItsRulesInitialValue(string statement, int expected)
    {
        var arena = Tagged(statement + " " + Done);
        var hand = arena.Battle.HandItem(arena.Soldier, right: true);
        Assert.True(hand is { ItemType: "GUN" }, "the soldier holds the gun in the right hand");
        Assert.Equal(expected, Hook(arena));
    }

    [Fact]
    public void ATagGetterOfAnotherOwnersTagTypeAnswersZeroAndAMissingTableDoes()
    {
        // The unit's own tag read through an item's getter is a different tag type: the compiler refuses it. A value set on the alien is not the soldier's.
        var arena = Tagged("var ptr BattleUnit u; set u observer_unit; u.getTag current_visibility Tag.UNIT_TAG; " + Done);
        arena.Alien.ScriptValues = Values(arena, "BattleUnit", "Tag.UNIT_TAG", 100);
        Assert.Equal(7, Hook(arena));
        // A host with no content tables (a battle built by hand) reads every tag as 0.
        var host = new BattleScriptHost(arena.Battle);
        Assert.Null(host.Tags);
    }

    // ---- the refusals ----

    private static string RefusalOf(string body)
    {
        var (campaign, _) = Requested(SightRules(0, soldierExtra: Script(body)) + TagRules, "UFO_SUITED");
        Started(campaign);
        return Battle(campaign).VisibilityScriptRefusal(campaign.Content)?.Code ?? "";
    }

    [Theory]
    [InlineData("rules.getSoundOffsetBattle current_visibility 1;")]
    [InlineData("rules.getSoundOffsetGeo current_visibility 1;")]
    [InlineData("rules.getSpriteOffsetBasebits current_visibility 1;")]
    [InlineData("rules.getSpriteOffsetBigobs current_visibility 1;")]
    [InlineData("rules.getSpriteOffsetFloorob current_visibility 1;")]
    [InlineData("rules.getSpriteOffsetHandob current_visibility 1;")]
    [InlineData("rules.getSpriteOffsetHit current_visibility 1;")]
    [InlineData("rules.getSpriteOffsetSmoke current_visibility 1;")]
    public void AnOffsetOfTheModsRuntimeSetsIsRefusedBeforeAnyCommand(string statement) =>
        Assert.Equal("battle.visibility-script-binding-unsupported", RefusalOf(statement + " " + Done));

    [Fact]
    public void TheGeoscapeSoldiersOwnTagIsRefusedAndItsRuleTagIsNot()
    {
        const string Tags = "var ptr GeoscapeSoldier g; observer_unit.getGeoscapeSoldier g; ";
        Assert.Equal("battle.visibility-script-binding-unsupported", RefusalOf(Tags + "g.getTag current_visibility Tag.SOLDIER_OWN; " + Done));
        Assert.Equal("", RefusalOf("var ptr RuleSoldier s; observer_unit.getRuleSoldier s; s.getTag current_visibility Tag.RSOLDIER_TAG; " + Done));
        Assert.Equal("", RefusalOf("observer_unit.getTag current_visibility Tag.UNIT_TAG; " + Done));
    }

    // ---- saving ----

    [Fact]
    public void AScriptedBattleSavedAndLoadedKeepsItsSpottingAndTheLoadRunsTheScript()
    {
        const string Body = "if gt distance 64; set current_visibility 0; end; " + Done;
        var arena = Scripted(Body, distance: 3);
        Assert.True(Arena.Sees(arena.Soldier, arena.Alien));
        var restored = CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new SplitMix64RandomSource(3), TerrainFiles(Terrain));
        var loaded = Battle(restored);
        foreach (var unit in arena.Battle.Units)
        {
            var other = loaded.Units.Single(candidate => candidate.Id == unit.Id);
            Assert.Equal(unit.VisibleUnits, other.VisibleUnits);
            foreach (var faction in Enum.GetValues<BattleFaction>()) Assert.Equal(unit.IsSpottedBy(faction), other.IsSpottedBy(faction));
        }
        // The loaded battle's hooks are the content's: moving the alien out of range and seeing again hides it in the loaded battle too.
        Assert.IsType<BattleVisibilityScripts>(loaded.Hooks);
        var alien = loaded.Units.Single(unit => unit.Id == arena.Alien.Id);
        var soldier = loaded.Units.Single(unit => unit.Id == arena.Soldier.Id);
        loaded.SetTile(alien, new BattlePosition(15, 10, 0));
        foreach (var unit in loaded.Units) unit.ClearVisibleUnits();
        loaded.RecalculateFov();
        Assert.DoesNotContain(alien.Id, soldier.VisibleUnits);
    }

    [Fact]
    public void ALoadedBattleThatTheScriptsRefusalStopsKeepsItsSavedSpotting()
    {
        var (campaign, _) = Requested(SightRules(0, soldierExtra: Script("rules.getSoundOffsetGeo current_visibility 1; " + Done)), "UFO_SUITED");
        Started(campaign);
        var battle = Battle(campaign);
        battle.Phase = BattlePhase.InProgress;
        battle.Turn = 1;
        var restored = CampaignState.Restore(campaign.Capture(), campaign.Content, new SplitMix64RandomSource(3), TerrainFiles());
        Assert.NotNull(Battle(restored).VisibilityScriptRefusal(restored.Content));
        Assert.All(Battle(restored).Units, static unit => Assert.Empty(unit.VisibleUnits));
    }

    [Fact]
    public void ALoadedBattleThatTheScriptsRefusalStopsKeepsTheDefaultSightAndItsSightDoesNotThrow()
    {
        // The refused script calls a binding the host lacks. Such a battle can only come from a load (a battle in progress whose rules changed), whose
        // sight (a unit with no floor, a casualty, an aim query) must not run the script.
        var (campaign, _) = Requested(SightRules(0, soldierExtra: Script("rules.getSoundOffsetGeo current_visibility 1; " + Done)), "UFO_SUITED");
        Started(campaign);
        var battle = Battle(campaign);
        battle.Phase = BattlePhase.InProgress;
        battle.Turn = 1;
        var loaded = Battle(CampaignState.Restore(campaign.Capture(), campaign.Content, new SplitMix64RandomSource(3), TerrainFiles()));
        Assert.NotNull(loaded.VisibilityScriptRefusal(campaign.Content));
        Assert.IsType<DefaultBattleHooks>(loaded.Hooks);
        loaded.RecalculateFov();
        Assert.Equal(1, loaded.Units.Count(static unit => unit.Faction == BattleFaction.Player));
    }

    [Fact]
    public void ALoadRunsTheScriptInItsSightSoAUnitTheScriptHidesIsNotAddedToTheSavedSpotting()
    {
        const string Body = "if gt distance 64; set current_visibility 0; end; " + Done;
        var arena = Scripted(Body, distance: 5);
        Assert.False(Arena.Sees(arena.Soldier, arena.Alien));
        var loaded = Battle(CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new SplitMix64RandomSource(3), TerrainFiles(Terrain)));
        // The load's field of view ran the script (the default sight would have seen the alien and spotted it).
        var soldier = loaded.Units.Single(unit => unit.Id == arena.Soldier.Id);
        var alien = loaded.Units.Single(unit => unit.Id == arena.Alien.Id);
        Assert.DoesNotContain(alien.Id, soldier.VisibleUnits);
        Assert.False(alien.IsSpottedBy(BattleFaction.Player));
        // The same battle without the script does see it on a load.
        var plain = Flat(distance: 5);
        var plainLoaded = Battle(CampaignState.Restore(plain.Campaign.Capture(), plain.Campaign.Content, new SplitMix64RandomSource(3), TerrainFiles(Terrain)));
        Assert.Contains(plain.Alien.Id, plainLoaded.Units.Single(unit => unit.Id == plain.Soldier.Id).VisibleUnits);
    }

    // ---- the distance of the unit ----

    private static int TargetMaxOf(Arena arena)
    {
        var recorder = new Recorder(arena.Battle.Hooks);
        arena.Battle.Hooks = recorder;
        arena.See();
        return recorder.Calls.First(call => call.Inputs.Viewer == arena.Soldier && call.Inputs.Target is not null).Inputs.DistanceTargetMax;
    }

    [Fact]
    public void TheUnitsLargestDistanceIsTheBetterOfItsDarkAndDayOnesWithTheTargetsCamouflageUnderTheGlobalMaximum()
    {
        const string Better = "    visibilityAtDay: 5\n    visibilityAtDark: 12\n";
        // The better of the two whatever the tile's darkness (12 on a lit tile whose day distance is 5, and on a dark one).
        Assert.Equal(12, TargetMaxOf(Flat(0, 5, Better)));
        Assert.Equal(12, TargetMaxOf(Flat(15, 5, Better)));
        // The target's camouflage cuts each of them (12 - 3 at dark, 5 - 2 by day) before the better is taken.
        Assert.Equal(9, TargetMaxOf(Flat(0, 5, Better, "    camouflageAtDark: -3\n    camouflageAtDay: -2\n")));
        // The global maximum caps it.
        Assert.Equal(8, TargetMaxOf(Flat(0, 5, edit: static rules => rules + "\nmaxViewDistance: 8\n")));
        Assert.Equal(20, TargetMaxOf(Flat(0, 5)));
    }

    // ---- more tag getters ----

    [Fact]
    public void ATagGetterOfAHostWithNoContentTablesOrOfAnIndexWithNoTagReadsZero()
    {
        var arena = Tagged("observer_unit.getTag current_visibility Tag.UNIT_TAG; " + Done);
        Assert.Equal(7, Hook(arena));
        // A host with no tables (a battle built by hand) answers 0 through the very same getter.
        arena.Battle.ScriptHost = new BattleScriptHost(arena.Battle);
        Assert.Equal(0, Hook(arena));
        // An index no tag has names no tag (the getter answers 0; a script cannot spell such an index, so the table is asked directly), and a rule or
        // mod with no value for a tag reads 0.
        var table = new ScriptTagTable(arena.Campaign.Content);
        Assert.Null(table.NameOf(1, 999));
        Assert.Equal(0, table.RuleValue(new object(), "Tag.RARMOR_TAG"));
        Assert.Equal(0, table.ModValue("Tag.NO_SUCH_TAG"));
    }

    // ---- the trial copy ----

    [Fact]
    public void ATrialCopyRunsTheLiveBattlesHooksOnItsOwnUnitsAndHostAndLeavesTheLiveBattleAlone()
    {
        const string Body = "observer_unit.getTag current_visibility Tag.UNIT_TAG; " + Done;
        var live = Tagged(Body);
        var copy = Tagged(Body);
        copy.Soldier.ScriptValues = Values(copy, "BattleUnit", "Tag.UNIT_TAG", 70);
        Assert.Equal(7, Hook(live));
        var liveHost = live.Battle.ScriptHost;
        Assert.NotNull(liveHost);
        var hooks = live.Battle.Hooks;
        new BattleRuntime(live.Battle, live.Rules, live.Campaign.Random, null, hooks).Adopt(copy.Battle);
        Assert.Same(hooks, copy.Battle.Hooks);
        // The copy's script reads the copy's unit through the copy's own host; the live battle's host and values are untouched.
        Assert.Equal(70, Hook(copy));
        Assert.NotSame(liveHost, copy.Battle.ScriptHost);
        Assert.Same(liveHost, live.Battle.ScriptHost);
        Assert.Equal(7, Hook(live));
    }
}

/// <summary>The allocation measurement of the visibility hook, alone in its collection (it asserts exactly zero bytes on its thread).</summary>
[Collection(AllocationMeasurement.Name)]
public sealed class BattleVisibilityScriptAllocationTests
{
    [Fact]
    public void ARunOfAScriptAndOfItsEventsAllocatesNothing()
    {
        var events = Events(("-1", "add current_visibility 1; " + Done), ("1", "add current_visibility 2; " + Done));
        var arena = Scripted("if gt distance 64; set current_visibility 0; end; " + Done, edit: rules => rules + events);
        var inputs = new BattleVisibilityInputs(arena.Battle, arena.Soldier, arena.Alien, arena.Tile(15, 10), 80, 324, 20, 0, 0, 0, 0);
        var hooks = arena.Battle.Hooks;
        for (var warm = 0; warm < 8; warm++) hooks.VisibilityUnit(inputs, 100);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var total = 0;
        for (var run = 0; run < 2000; run++) total += hooks.VisibilityUnit(inputs, 100);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        // The event before adds 1, the armor's script (the distance 80 is past 64) clears it, the event after adds 2.
        Assert.Equal(2000 * 2, total);
    }
}
