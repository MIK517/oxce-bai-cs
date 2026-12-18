using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Oxce.Mods.Rulesets.Runtime;
using Xunit;
using static Oxce.CompatibilityTests.BattlePanicTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S12: the reinforcements (<c>NextTurnState::determineReinforcements</c>, <c>deployReinforcements</c>, <c>addReinforcement</c>,
/// <c>placeReinforcementNearFriend</c>) on the flat arena of the damage tests: the soldier at (10, 10), the alien at (15, 10), a 30x30 map of 3x3 blocks. The waves
/// run directly with scripted draws, where the draw order matters, and through <see cref="EndTurn"/> and the briefing where the command's order matters.
/// </summary>
public sealed class BattleReinforcementTests
{
    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    /// <summary>A custom-unit group of the wave: <paramref name="quantity"/> aliens with an empty item set.</summary>
    private static string Aliens(int quantity, string extra = "") => $"{{customUnitType: ALIEN, alienRank: 3, lowQty: {quantity}, highQty: {quantity}, itemSets: [[]]{extra}}}";

    /// <summary>A wave of turn 1 that uses no nodes and every block, unless <paramref name="more"/> says otherwise.</summary>
    private static string Wave(string group, string more = "useSpawnNodes: false, mapBlockFilterType: 0", string type = "W") =>
        $"{{type: {type}, turns: [1], {more}, data: [{group}]}}";

    private static Arena Open(string wave) => OpenWith(wave, static rules => rules);

    /// <summary>The arena with the wave, and the rules edited further by <paramref name="edit"/>.</summary>
    private static Arena OpenWith(string wave, Func<string, string> edit)
    {
        var arena = Make(more: rules => edit(Replaced(rules, "    shade: 0\n    width: 30", $"    shade: 0\n    reinforcements: [{wave}]\n    width: 30")));
        arena.Battle.ReinforcementsRace = "RACE_TEST";
        return arena;
    }

    private static int Difficulty(Arena arena) => (int)arena.Campaign.Difficulty;

    /// <summary>The start of the aliens' turn (the first, unless <paramref name="turn"/> says otherwise), run with the draws (the rest of the arena's draws are not used).</summary>
    private static ScriptedDraws Run(Arena arena, params int[] draws) => RunAt(arena, 1, draws);

    private static ScriptedDraws RunAt(Arena arena, int turn, params int[] draws)
    {
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.Turn = turn;
        var scripted = new ScriptedDraws(draws);
        arena.Battle.Random = scripted;
        arena.Battle.Events.Drain();
        arena.Battle.RunReinforcements(Difficulty(arena));
        return scripted;
    }

    private static BattleUnit[] Added(Arena arena, int before) => [.. arena.Battle.Units.Skip(before)];

    /// <summary>Every cell of the arena's block grids names a plain block, unless <paramref name="cells"/> says otherwise.</summary>
    private static void Blocks(Arena arena, params (int X, int Y, string Terrain, string Block, int Flag)[] cells)
    {
        for (var x = 0; x < 3; x++)
            for (var y = 0; y < 3; y++) arena.Map.SetBlockInfo(x, y, "TEST_TERRAIN", "SMALL", 0);
        foreach (var (x, y, terrain, block, flag) in cells) arena.Map.SetBlockInfo(x, y, terrain, block, flag);
    }

    // ---- the draws and the placement ----

    [Fact]
    public void AWaveBringsItsAliensOnRandomTilesOfTheBlocksInTheReferencesDrawOrder()
    {
        var arena = Open(Wave(Aliens(2)));
        var before = arena.Battle.Units.Count;
        var lastId = arena.Battle.Units[^1].Id;
        // Quantity (dQty, extraQty); then for each unit the level shuffle (1: no swap), the block, x, y, the direction and the item level.
        var draws = Run(arena, 0, 0, 1, 4, 3, 5, 3, 0, 1, 0, 1, 1, 6, 0);
        var units = Added(arena, before);
        Assert.Equal(2, units.Length);
        Assert.Equal([(0, 0, 0), (0, 0, 0), (0, 1, 1), (0, 8, 4), (0, 9, 3), (0, 9, 5), (0, 7, 3), (0, 9, 0), (0, 1, 1), (0, 8, 0), (0, 9, 1), (0, 9, 1), (0, 7, 6), (0, 9, 0)],
            draws.Calls.Select(static call => (call.Minimum, call.Maximum, call.Result)));
        Assert.Equal([(lastId + 1, At(13, 15), 3), (lastId + 2, At(1, 1), 6)], units.Select(static unit => (unit.Id, unit.Position!.Value, unit.Direction)));
        foreach (var unit in units)
        {
            Assert.Equal((BattleFaction.Hostile, BattleFaction.Hostile, BattleController.Ai, 3), (unit.Faction, unit.OriginalFaction, unit.Controller, unit.Rank));
            Assert.Equal(unit.Id, arena.Map.UnitAt(arena.Map.TileIndex(unit.Position!.Value)));
        }
        // The aliens' turn shows the alert; the battle's wave memory counts the run.
        Assert.Equal(new ReinforcementsArrived(1), Assert.Single(arena.Battle.Events.Of<ReinforcementsArrived>()));
        Assert.Equal(1, arena.Battle.ReinforcementsMemory["W"]);
    }

    [Fact]
    public void AWavesAliensRunTheirArmorsCreateUnitScript()
    {
        // addReinforcement's initUnit: the armor's script runs for each unit the wave brings (the arena's own aliens run it too, at the generation).
        var arena = OpenWith(Wave(Aliens(2)), static rules => Replaced(rules, "  - type: SMALL_VEHICLE_ARMOR\n", "  - type: SMALL_VEHICLE_ARMOR\n    scripts:\n      createUnit: |\n        unit.setMorale 37; return;\n"));
        var before = arena.Battle.Units.Count;
        Run(arena, 0, 0, 1, 4, 3, 5, 3, 0, 1, 0, 1, 1, 6, 0);
        var units = Added(arena, before);
        Assert.Equal(2, units.Length);
        Assert.All(units, static unit => Assert.Equal(37, unit.Morale));
    }

    [Fact]
    public void TheAlertCarriesTheCustomBriefingOfAWaveThatDeployed()
    {
        // NextTurnState shows its "tell me more" button when a wave that deployed has a briefing with a title (_showBriefing); an empty title is none.
        var draws = new[] { 0, 0, 1, 4, 3, 5, 3, 0, 1, 0, 1, 1, 6, 0 };
        foreach (var (more, expected) in new[]
        {
            ("useSpawnNodes: false, mapBlockFilterType: 0, briefing: {title: STR_WAVE, desc: STR_WAVE_TEXT, music: GMWAVE, background: BACK05.SCR, palette: 2, textOffset: 7, showCraft: false, cutscene: wave}",
                new BattleBriefing("STR_WAVE", "STR_WAVE_TEXT", "GMWAVE", "BACK05.SCR", "wave", 2, 7, true, false, false, "TARGET", "CRAFT", BattlePhase.InProgress)),
            // The description defaults to the mission type's.
            ("useSpawnNodes: false, mapBlockFilterType: 0, briefing: {title: STR_WAVE}",
                new BattleBriefing("STR_WAVE", "STR_MISSION_BRIEFING", RuntimeBriefing.Default.Music, RuntimeBriefing.Default.Background, "", 0, 0, true, true, false, "TARGET", "CRAFT", BattlePhase.InProgress)),
            ("useSpawnNodes: false, mapBlockFilterType: 0, briefing: {title: \"\"}", null),
            ("useSpawnNodes: false, mapBlockFilterType: 0", (BattleBriefing?)null),
        })
        {
            var arena = Open(Wave(Aliens(2), more));
            arena.Battle.MissionType = "STR_MISSION";
            arena.Battle.TargetName = "TARGET";
            arena.Battle.CraftOrBaseName = "CRAFT";
            Run(arena, draws);
            Assert.Equal(new ReinforcementsArrived(1, expected), Assert.Single(arena.Battle.Events.Of<ReinforcementsArrived>()));
        }
    }

    [Fact]
    public void TheLastWaveThatDeployedWithABriefingGivesItAndOneThatBroughtNothingDoesNot()
    {
        static string Briefed(string type, int aliens, string title) =>
            Wave(Aliens(aliens), "useSpawnNodes: false, mapBlockFilterType: 0" + (title.Length == 0 ? "" : $", briefing: {{title: {title}}}"), type);
        // determineReinforcements overwrites _customBriefing for each wave that deployed; a wave without a briefing leaves the one before it.
        foreach (var (waves, expected) in new[]
        {
            (Briefed("A", 1, "STR_FIRST") + ", " + Briefed("B", 1, "STR_LAST"), "STR_LAST"),
            (Briefed("A", 1, "STR_FIRST") + ", " + Briefed("B", 1, ""), "STR_FIRST"),
            (Briefed("A", 1, "STR_FIRST") + ", " + Briefed("B", 0, "STR_LAST"), "STR_FIRST"),
            (Briefed("A", 1, "") + ", " + Briefed("B", 0, "STR_LAST"), null),
        })
        {
            var arena = Open(waves);
            // Each unit on the ground level (the shuffle's 1), on tiles apart.
            Run(arena, 0, 0, 1, 0, 2, 2, 5, 0, 0, 0, 1, 4, 5, 5, 5, 0);
            Assert.Equal(expected, Assert.Single(arena.Battle.Events.Of<ReinforcementsArrived>()).Briefing?.Title);
        }
        // The turn's screen takes the last of the events with one, too.
        var other = ScreenHarness.WaveBriefing with { Title = "STR_LAST" };
        Assert.Same(other, Oxce.Engine.Battlescape.BattleTurnNotice.From(1, BattleFaction.Hostile,
            [new ReinforcementsArrived(1, ScreenHarness.WaveBriefing), new ReinforcementsArrived(1, other), new ReinforcementsArrived(1)]).ReinforcementBriefing);
    }

    [Fact]
    public void ALevelThatTheShuffleTriesFirstWithNoFloorFallsThroughToTheNextAndTheFirstTurnsWaveGivesNoAlert()
    {
        var arena = Open(Wave(Aliens(1)));
        var before = arena.Battle.Units.Count;
        // The shuffle swaps (0): the upper level is tried first and has no floor; the ground takes the unit.
        Run(arena, 0, 0, 0, 0, 5, 6, 2, 0);
        Assert.Equal(At(5, 6), Assert.Single(Added(arena, before)).Position);
        // At X-COM's turn 0 the wave comes with no alert; on the aliens' turn 0 it does not run.
        var first = Open(Wave(Aliens(1)).Replace("turns: [1]", "turns: [0]", StringComparison.Ordinal));
        first.Battle.Turn = 0;
        first.Battle.Side = BattleFaction.Player;
        var count = first.Battle.Units.Count;
        first.Battle.RunReinforcements(Difficulty(first));
        Assert.Equal(count + 1, first.Battle.Units.Count);
        Assert.Empty(first.Battle.Events.Of<ReinforcementsArrived>());
        first.Battle.Side = BattleFaction.Hostile;
        first.Battle.RunReinforcements(Difficulty(first));
        Assert.Equal(count + 1, first.Battle.Units.Count);
        // A first-turn wave with a briefing gives no alert but the "tell me more" button (NextTurnState gates only the alert by the turn).
        var briefed = Open(Wave(Aliens(1), "useSpawnNodes: false, mapBlockFilterType: 0, briefing: {title: STR_WAVE_BRIEFING}")
            .Replace("turns: [1]", "turns: [0]", StringComparison.Ordinal));
        briefed.Battle.Turn = 0;
        briefed.Battle.Side = BattleFaction.Player;
        briefed.Battle.RunReinforcements(Difficulty(briefed));
        var early = Assert.Single(briefed.Battle.Events.Of<ReinforcementsArrived>());
        Assert.Equal((0, "STR_WAVE_BRIEFING", false), (early.Turn, early.Briefing!.Title, early.Alert));
    }

    [Fact]
    public void AWavesOddsAndRunsAreDrawnAndCheckedInTheReferencesOrder()
    {
        var arena = Open(Wave(Aliens(1), "executionOdds: 50, maxRuns: 1, useSpawnNodes: false, mapBlockFilterType: 0"));
        var before = arena.Battle.Units.Count;
        // The odds fail (60 is not below 50): one draw, nothing else, and the runs are not even looked at (the wave is not remembered).
        Assert.Single(Run(arena, 60).Calls);
        Assert.Equal((before, false), (arena.Battle.Units.Count, arena.Battle.ReinforcementsMemory.ContainsKey("W")));
        // They hold: the wave is remembered at 0, deploys, and has run once.
        Run(arena, 10, 0, 0, 1, 0, 2, 2, 5, 0);
        Assert.Equal((before + 1, 1), (arena.Battle.Units.Count, arena.Battle.ReinforcementsMemory["W"]));
        // The odds hold again but the wave has run its once: only the odds draw is made.
        Assert.Single(Run(arena, 10).Calls);
        Assert.Equal((before + 1, 1), (arena.Battle.Units.Count, arena.Battle.ReinforcementsMemory["W"]));
    }

    [Fact]
    public void AReloadedBattleDeploysTheSameWaveAsOneThatWasNeverSavedAndKeepsTheRunsTheWavesMade()
    {
        // Two waves: W (odds, at most two runs) and Z (brings nothing, so the reference's map holds it at 0 runs). The first run is made before the save.
        var waves = Wave(Aliens(1), "executionOdds: 50, maxRuns: 2, useSpawnNodes: false, mapBlockFilterType: 0") + ", " +
            Wave(Aliens(0), "maxRuns: 3, useSpawnNodes: false, mapBlockFilterType: 0", "Z");
        var control = Open(waves);
        int[] first = [10, 0, 0, 1, 0, 2, 2, 5, 0];
        Run(control, first);
        Assert.Equal((1, 0), (control.Battle.ReinforcementsMemory["W"], control.Battle.ReinforcementsMemory["Z"]));
        var restored = CampaignState.Restore(control.Campaign.Capture(), control.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleStartTests.TerrainFiles(Terrain));
        var reloaded = control with { Campaign = restored, Battle = BattleStartTests.Battle(restored) };
        Assert.Equal(control.Battle.ReinforcementsMemory, reloaded.Battle.ReinforcementsMemory);
        var (controlBefore, reloadedBefore) = (control.Battle.Units.Count, reloaded.Battle.Units.Count);
        Assert.Equal(controlBefore, reloadedBefore);
        // The second run: the same draws bring the same unit to the same place in both, and the wave has run twice.
        Run(control, first);
        Run(reloaded, first);
        static (string Type, BattlePosition? At, int Direction, BattleFaction Faction, int Items) Shape(BattleUnit unit, BattleState battle) =>
            (unit.UnitType, unit.Position, unit.Direction, unit.Faction, battle.InventoryOf(unit).Count());
        var (a, b) = (Added(control, controlBefore), Added(reloaded, reloadedBefore));
        Assert.Equal(a.Select(unit => Shape(unit, control.Battle)), b.Select(unit => Shape(unit, reloaded.Battle)));
        Assert.Single(a);
        Assert.Equal(control.Battle.ReinforcementsMemory, reloaded.Battle.ReinforcementsMemory);
        Assert.Equal(2, reloaded.Battle.ReinforcementsMemory["W"]);
        // The third: the runs are used up in both, so W draws only its odds (Z draws its quantity as before) and brings nobody.
        var (controlCalls, reloadedCalls) = (Run(control, 10).Calls.Count, Run(reloaded, 10).Calls.Count);
        Assert.Equal(controlCalls, reloadedCalls);
        Assert.Equal(2, reloaded.Battle.ReinforcementsMemory["W"]);
        Assert.Equal(controlBefore + 1, control.Battle.Units.Count);
        Assert.Equal(reloadedBefore + 1, reloaded.Battle.Units.Count);
    }

    [Fact]
    public void AWaveThatBringsNothingIsRememberedAtZeroRunsAndShowsNoAlert()
    {
        var arena = Open(Wave(Aliens(0), "maxRuns: 3, useSpawnNodes: false, mapBlockFilterType: 0", "Z"));
        var before = arena.Battle.Units.Count;
        Run(arena);
        // std::map::operator[] inserted the wave when the reference read its runs.
        Assert.Equal(0, arena.Battle.ReinforcementsMemory["Z"]);
        Assert.Equal(before, arena.Battle.Units.Count);
        Assert.Empty(arena.Battle.Events.Of<ReinforcementsArrived>());
    }

    // ---- the blocks ----

    [Theory]
    [InlineData("mapBlockFilterType: 2, spawnBlocks: [NORTH]", 2, 4, 7, 24, 7)]
    [InlineData("mapBlockFilterType: 2, spawnBlocks: [WEST]", 2, 4, 7, 4, 27)]
    [InlineData("mapBlockFilterType: 2, spawnBlocks: [SOUTH]", 0, 4, 7, 4, 27)]
    [InlineData("mapBlockFilterType: 2, spawnBlocks: [EAST]", 0, 4, 7, 24, 7)]
    [InlineData("mapBlockFilterType: 2, spawnBlocks: [NW, SE]", 1, 4, 7, 24, 27)]
    [InlineData("mapBlockFilterType: 2, spawnBlocks: [NE, SW]", 1, 4, 7, 24, 7)]
    [InlineData("mapBlockFilterType: 2, spawnBlocks: [EDGES, NORTH]", 7, 4, 7, 24, 27)]
    [InlineData("mapBlockFilterType: 3, spawnBlocks: [NORTH]", 2, 4, 7, 14, 27)]
    [InlineData("mapBlockFilterType: 1", 0, 4, 7, 14, 27)]
    public void TheBlocksOfAWaveFollowItsFilterAndItsSpawnBlocks(string filter, int pick, int x, int y, int expectedX, int expectedY)
    {
        var arena = Open(Wave(Aliens(1), "useSpawnNodes: false, " + filter));
        // The battle's own marked block is (1, 2). The list runs x then y, so a pick is an index into it.
        Blocks(arena, (1, 2, "TEST_TERRAIN", "SMALL", 1));
        var before = arena.Battle.Units.Count;
        Run(arena, 0, 0, 1, pick, x, y, 0, 0);
        Assert.Equal(At(expectedX, expectedY), Assert.Single(Added(arena, before)).Position);
    }

    [Fact]
    public void AnIntersectionOfTheWavesBlocksAndTheMarkedOnesCanLeaveNoBlock()
    {
        var arena = Open(Wave(Aliens(1), "useSpawnNodes: false, mapBlockFilterType: 4, spawnBlocks: [NORTH], forceSpawnNearFriend: false"));
        Blocks(arena, (1, 2, "TEST_TERRAIN", "SMALL", 1));
        var before = arena.Battle.Units.Count;
        // No block is both north and marked: no level or block draw is made and nothing is placed (the item level is drawn all the same).
        var draws = Run(arena, 0, 0);
        Assert.Equal((before, 3), (arena.Battle.Units.Count, draws.Calls.Count));
        Assert.Empty(arena.Battle.Events.Of<ReinforcementsArrived>());
    }

    [Fact]
    public void ABlockGroupFilterKeepsTheBlocksOfTheGroupsAndTheOnesWhoseTerrainOrBlockIsUnknown()
    {
        var arena = Open(Wave(Aliens(1), "useSpawnNodes: false, mapBlockFilterType: 0, spawnBlockGroups: [2, 5]"));
        // ROAD_EW is in group 2, the UFO's own SCOUTBLOCK in group 5; the unknown terrain and the unknown block are kept; SMALL (0, 1) is not.
        Blocks(arena, (0, 0, "NO_SUCH_TERRAIN", "SMALL", 0), (0, 2, "TEST_TERRAIN", "NO_SUCH_BLOCK", 0), (2, 1, "TEST_TERRAIN", "ROAD_EW", 0), (2, 2, "UFO_SCOUT", "SCOUTBLOCK", 0));
        var draws = Run(arena, 0, 0, 1, 0, 0, 0, 0, 0);
        // The kept blocks are (0, 0), (0, 2), (2, 1) and (2, 2): the block draw is over four.
        Assert.Equal((0, 3, 0), draws.Calls[3]);
        arena.Battle.Turn = 1;
        Run(arena, 0, 0, 1, 3, 0, 0, 0, 0);
        Assert.Equal(At(20, 20), arena.Battle.Units[^1].Position);
    }

    [Fact]
    public void BorderDistanceNarrowsTheTilesOfABorderBlock()
    {
        // maxDistanceFromBorders 3 on the north block (1, 0), which is no edge in x: x is a free draw; y is within 0 to 2 of the north edge.
        var arena = Open(Wave(Aliens(1), "useSpawnNodes: false, mapBlockFilterType: 2, spawnBlocks: [NORTH], maxDistanceFromBorders: 3"));
        var before = arena.Battle.Units.Count;
        var draws = Run(arena, 0, 0, 1, 1, 9, 2, 0, 0);
        Assert.Equal(At(19, 2), Assert.Single(Added(arena, before)).Position);
        // x: free (a middle block), y: a north edge block draws 0 to 2.
        Assert.Equal([(0, 9, 9), (0, 2, 2)], draws.Calls.Skip(4).Take(2).Select(static call => (call.Minimum, call.Maximum, call.Result)));
    }

    [Fact]
    public void AnXcomUnitNearACandidateTileMakesTheTryDrawAgain()
    {
        var arena = Open(Wave(Aliens(1), "useSpawnNodes: false, mapBlockFilterType: 0, minDistanceFromXcomUnits: 5"));
        var before = arena.Battle.Units.Count;
        // The first candidate, (10 + 1, 10 + 1) in the middle block, is within 5 of the soldier at (10, 10); the second, (20 + 5, 20 + 5), is not (the level
        // shuffle comes once, before the tries).
        var draws = Run(arena, 0, 0, 1, 4, 1, 1, 8, 5, 5, 2, 0);
        Assert.Equal(At(25, 25), Assert.Single(Added(arena, before)).Position);
        // The quantity's two draws, the level shuffle, two tries of a block and two tile draws, the direction and the item level.
        Assert.Equal(11, draws.Calls.Count);
    }

    // ---- the nodes ----

    private static void Nodes(Arena arena, params (int X, int Y, int Rank)[] nodes)
    {
        var id = arena.Map.Nodes.Count;
        foreach (var (x, y, rank) in nodes) arena.Map.AddNode(new BattleNode(id++, At(x, y), 0, 0, rank, 0, 0, 5, []));
    }

    [Fact]
    public void ASpawnNodeTakesTheUnitInTheShuffledOrderAndANodeWithAUnitOrAnXcomUnitNearIsLeftOut()
    {
        var arena = Open(Wave(Aliens(2), "useSpawnNodes: true, spawnNodeRanks: [9], mapBlockFilterType: 0, minDistanceFromXcomUnits: 4"));
        var first = arena.Map.Nodes.Count;
        // The soldier stands on (10, 10) and the alien near a node at (12, 10) is within 4 of the soldier.
        Nodes(arena, (5, 5, 9), (20, 20, 9), (10, 10, 9), (12, 10, 9), (6, 6, 8));
        var before = arena.Battle.Units.Count;
        // Two nodes are left, shuffled with the draw 0 (swapped) before the quantity is drawn: the first unit takes the second node, the second unit the first
        // (the node is taken).
        var draws = Run(arena, 0, 0, 0, 2, 0, 4, 0);
        var units = Added(arena, before);
        Assert.Equal([(At(20, 20), first + 1, 2), (At(5, 5), first, 4)], units.Select(static unit => (unit.Position!.Value, unit.StartNodeId!.Value, unit.Direction)));
        Assert.Equal([(0, 1, 0), (0, 0, 0), (0, 0, 0), (0, 7, 2), (0, 9, 0), (0, 7, 4), (0, 9, 0)], draws.Calls.Select(static call => (call.Minimum, call.Maximum, call.Result)));
    }

    [Fact]
    public void ANodeOutsideTheWavesBlocksOrTheBordersIsLeftOutAndTheWaveFallsBackToTheBlocks()
    {
        // The only node is in the block (0, 0); the wave's block is the marked (2, 2): the node is out and the unit comes down on a block tile.
        var arena = Open(Wave(Aliens(1), "useSpawnNodes: true, spawnNodeRanks: [9], mapBlockFilterType: 1"));
        Blocks(arena, (2, 2, "TEST_TERRAIN", "SMALL", 1));
        Nodes(arena, (5, 5, 9));
        var before = arena.Battle.Units.Count;
        Run(arena, 0, 0, 1, 0, 3, 3, 0, 0);
        Assert.Equal(At(23, 23), Assert.Single(Added(arena, before)).Position);
        // With maxDistanceFromBorders 3, a node 3 or more tiles from every border is out and one nearer a border is in.
        var borders = Open(Wave(Aliens(1), "useSpawnNodes: true, spawnNodeRanks: [9], mapBlockFilterType: 0, maxDistanceFromBorders: 3"));
        Nodes(borders, (15, 15, 9), (1, 15, 9));
        var count = borders.Battle.Units.Count;
        Run(borders, 0, 0, 0, 0, 0);
        Assert.Equal(At(1, 15), Assert.Single(Added(borders, count)).Position);
    }

    // ---- placing near a friend ----

    [Fact]
    public void AUnitThatFitsNowhereIsPlacedNextToARandomFriendOfItsFaction()
    {
        // A filter by the map script with no marked block leaves no block: the unit goes near a friend (the alien, whose index is the draw).
        var arena = Open(Wave(Aliens(1), "useSpawnNodes: false, mapBlockFilterType: 1"));
        Blocks(arena);
        var before = arena.Battle.Units.Count;
        var friend = arena.Battle.Units.ToList().IndexOf(arena.Alien);
        Run(arena, 0, 0, friend, 5, 0);
        var unit = Assert.Single(Added(arena, before));
        // The alien's own tile is taken: the first free neighbour in the reference's order is the tile north of it.
        Assert.Equal((At(15, 9), 5), (unit.Position!.Value, unit.Direction));
        // A wave that does not force it places nobody and draws no friend (the quantity's two draws and the item level's).
        var strict = Open(Wave(Aliens(1), "useSpawnNodes: false, mapBlockFilterType: 1, forceSpawnNearFriend: false"));
        Blocks(strict);
        var count = strict.Battle.Units.Count;
        Assert.Equal(3, Run(strict, 0, 0, 0).Calls.Count);
        Assert.Equal(count, strict.Battle.Units.Count);
    }

    [Fact]
    public void AFriendThatIsOutLiesWhereItFellAndTheUnitMayTakeItsTile()
    {
        var arena = Open(Wave(Aliens(1), "useSpawnNodes: false, mapBlockFilterType: 1"));
        Blocks(arena);
        // A dead alien: its tile does not name it any more and it keeps the position it had (the reference's getPosition).
        arena.Map.SetUnitAt(arena.Map.TileIndex(At(15, 10)), null);
        arena.Alien.Position = null;
        arena.Alien.SavedPosition = At(15, 10);
        arena.Alien.Status = BattleUnitStatus.Dead;
        var before = arena.Battle.Units.Count;
        var friend = arena.Battle.Units.ToList().IndexOf(arena.Alien);
        Run(arena, 0, 0, friend, 1, 0);
        Assert.Equal(At(15, 10), Assert.Single(Added(arena, before)).Position);
    }

    // ---- who comes and what they carry ----

    [Fact]
    public void AGroupWithPercentageOutsideUfoIsMadeOfNeutralCiviliansAndAnItemSetEquipsTheUnitAtItsLevel()
    {
        var group = "{customUnitType: CIVILIAN, percentageOutsideUfo: 50, lowQty: 1, highQty: 1, itemSets: [[GUN, CLIP, NO_SUCH_ITEM]], extraRandomItems: [[GRENADE, CLIP], []]}";
        var arena = Open(Wave(group));
        var before = arena.Battle.Units.Count;
        var draws = Run(arena, 0, 0, 1, 0, 1, 1, 2, 0, 1);
        var civilian = Assert.Single(Added(arena, before));
        Assert.Equal((BattleFaction.Neutral, BattleFaction.Neutral, BattleController.Ai), (civilian.Faction, civilian.OriginalFaction, civilian.Controller));
        var carried = arena.Battle.InventoryOf(civilian).ToList();
        var gun = Assert.Single(carried, static item => item.ItemType == "GUN");
        Assert.NotNull(gun.AmmoSlots[0]);
        // The extra random set picks with its own draw (the empty set draws none), after the item set's items were created.
        Assert.Equal((0, 1, 1), (draws.Calls[^1].Minimum, draws.Calls[^1].Maximum, draws.Calls[^1].Result));
    }

    [Fact]
    public void ARankOfTheRacesMembersOrARandomMemberNamesTheUnit()
    {
        var arena = Open(Wave("{alienRank: 2, lowQty: 1, highQty: 1, itemSets: [[]]}"));
        var before = arena.Battle.Units.Count;
        var draws = Run(arena, 0, 0, 1, 0, 1, 1, 2, 0);
        // RACE_TEST's members are all the ALIEN unit; the rank is the group's.
        var unit = Assert.Single(Added(arena, before));
        Assert.Equal(("ALIEN", 2), (unit.UnitType, unit.Rank));
        // The quantity's two draws, the level shuffle, the block and two tile draws, the direction and the item level: the member is the rank's, not drawn.
        Assert.Equal(8, draws.Calls.Count);
        // A race with random members draws the member from the rank's set, right after the quantity: the draw 1 names the set's second member.
        var random = OpenWith(Wave("{alienRank: 2, lowQty: 1, highQty: 1, itemSets: [[]]}"), static rules => Replaced(rules,
            "  - id: RACE_TEST\n    members: [ALIEN, ALIEN, ALIEN, ALIEN, ALIEN, ALIEN, ALIEN, ALIEN]",
            "  - id: RACE_TEST\n    members: [ALIEN]\n    membersRandom: [[ALIEN], [ALIEN], [ALIEN, CIVILIAN]]"));
        var count = random.Battle.Units.Count;
        var picks = Run(random, 0, 0, 1, 1, 0, 1, 1, 2, 0);
        Assert.Equal((0, 1, 1), (picks.Calls[2].Minimum, picks.Calls[2].Maximum, picks.Calls[2].Result));
        Assert.Equal(("CIVILIAN", 2), (Assert.Single(Added(random, count)).UnitType, Added(random, count)[0].Rank));
        Assert.Equal(9, picks.Calls.Count);
    }

    // ---- the command ----

    /// <summary>A decision that leaves every unit where it stands: with it installed the AI plays a side (a wave's units on it act) and the run goes on past it.</summary>
    private sealed class IdleAi : IBattleAiDecider
    {
        public void Think(BattleState battle, BattleAiAction action) => action.Target = action.Actor.RequiredPosition;
    }

    /// <summary>The arena with the wave and the AI playing the aliens' side.</summary>
    private static Arena Played(string wave, Func<string, string>? edit = null)
    {
        var arena = OpenWith(wave, edit ?? (static rules => rules));
        arena.Battle.AiDecider = new IdleAi();
        return arena;
    }

    private static Arena Hosted(string wave, Func<string, string>? edit = null)
    {
        var arena = OpenWith(wave, edit ?? (static rules => rules));
        arena.Alien.Controller = BattleController.Human(1);
        arena.Alien.Morale = 100;
        return arena;
    }

    private static (long Revision, BattleFaction Side, int Turn, object Random) Frozen(Arena arena) =>
        (arena.Battle.Revision, arena.Battle.Side, arena.Battle.Turn, arena.Campaign.Random.State);

    [Fact]
    public void EndTurnDeploysTheWaveAtTheAliensStartAndKeepsABattleWithNoLiveAlienGoing()
    {
        // (The AI plays the aliens; a wave's units on a side a human plays think after its panics, see TheAiThinksForAWaveAndForAStrayUnitOnAHostileSideAHumanPlaysAndNotForTheHumansUnits.)
        var arena = Played(Wave(Aliens(1)));
        arena.Alien.Status = BattleUnitStatus.Dead;
        var before = arena.Battle.Units.Count;
        var result = arena.Campaign.Execute(new EndTurn(arena.Soldier.Id));
        Assert.DoesNotContain(result.Events, static @event => @event is CampaignActionBlocked or BattleOutcomePending);
        Assert.Equal(new ReinforcementsArrived(1), Assert.Single(result.Events.OfType<ReinforcementsArrived>()));
        var unit = Assert.Single(Added(arena, before));
        Assert.Equal((BattleFaction.Player, BattleFaction.Hostile), (arena.Battle.Side, unit.Faction));
        Assert.Null(arena.Battle.PendingOutcome);
        // The wave of another turn leaves the battle won, as the aliens' end check finds no alien.
        var later = Played(Wave(Aliens(1)).Replace("turns: [1]", "turns: [9]", StringComparison.Ordinal));
        later.Alien.Status = BattleUnitStatus.Dead;
        Assert.Single(later.Campaign.Execute(new EndTurn(later.Soldier.Id)).Events.OfType<BattleOutcomePending>());
    }

    [Fact]
    public void AMissionThatBattleAutoEndEndedWithEveryAlienDownDeploysNoWaveAndAWaveTheReferenceCouldNotDeployRefusesItsCommands()
    {
        // NextTurnState skips the reinforcements when _allEnemiesNeutralized is set (the control above, with the option off, brings the wave).
        var arena = Played(Wave(Aliens(1)));
        arena.Battle.Options = arena.Battle.Options with { AutoEnd = true };
        arena.Alien.Health = 0;
        arena.Battle.CheckForCasualties(null, default);
        Assert.True(arena.Battle.AllEnemiesNeutralized);
        var before = arena.Battle.Units.Count;
        var result = arena.Campaign.Execute(new EndTurn(arena.Soldier.Id));
        Assert.DoesNotContain(result.Events, static @event => @event is CampaignActionBlocked);
        Assert.Empty(result.Events.OfType<ReinforcementsArrived>());
        Assert.Equal(before, arena.Battle.Units.Count);
        Assert.Single(result.Events.OfType<BattleOutcomePending>());
        // A command that could lead to the end of the turn is refused up front when the wave of that turn's start could not be deployed, and changes nothing; the abort is not stopped.
        var invalid = Played(Wave("{customUnitType: NO_SUCH_UNIT, lowQty: 1, highQty: 1, itemSets: [[]]}"));
        invalid.Battle.Options = invalid.Battle.Options with { AutoEnd = true };
        var frozen = Frozen(invalid);
        Assert.Equal("battle.reinforcements-invalid", Refusal(invalid.Campaign.Execute(new KneelUnit(invalid.Soldier.Id))));
        Assert.Equal(frozen, Frozen(invalid));
        Assert.DoesNotContain(invalid.Campaign.Execute(new AbortMission(invalid.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
    }

    [Fact]
    public void AWaveThatBringsUnitsToASideTheAiPlaysIsPlayedWithTheBrutalOrTheClassicAi()
    {
        // The alien is out of the battle, so the aliens' side has only the wave's unit (brutal by the option's default), which thinks in the turn it arrives.
        var arena = Open(Wave(Aliens(1)));
        arena.Alien.Status = BattleUnitStatus.Dead;
        var before = arena.Battle.Units.Count;
        var result = arena.Campaign.Execute(new EndTurn(arena.Soldier.Id));
        Assert.DoesNotContain(result.Events, static @event => @event is CampaignActionBlocked);
        var unit = Assert.Single(Added(arena, before));
        Assert.True(arena.Battle.UsesBrutalAi(unit));
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        // Neither a wave of a later turn, nor one that brings no unit, nor one of another difficulty brings a unit.
        foreach (var other in new[] { Wave(Aliens(1)).Replace("turns: [1]", "turns: [9]", StringComparison.Ordinal), Wave(Aliens(0)), Wave(Aliens(1), "minDifficulty: 4, maxDifficulty: -1, useSpawnNodes: false") })
        {
            var quiet = Open(other);
            quiet.Alien.Status = BattleUnitStatus.Dead;
            Assert.DoesNotContain(quiet.Campaign.Execute(new EndTurn(quiet.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
        }
        // Civilians go to the neutral side, which the AI plays too: the classic AI for civilians that are not brutal, the brutal one with the option.
        foreach (var brutalCivilians in new[] { false, true })
        {
            var civilians = Open(Wave("{customUnitType: CIVILIAN, percentageOutsideUfo: 50, lowQty: 1, highQty: 1, itemSets: [[]]}"));
            civilians.Alien.Status = BattleUnitStatus.Dead;
            civilians.Battle.Options = civilians.Battle.Options with { Pathing = new BattlePathingOptions { BrutalCivilians = brutalCivilians } };
            var count = civilians.Battle.Units.Count;
            Assert.DoesNotContain(civilians.Campaign.Execute(new EndTurn(civilians.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
            var civilian = Assert.Single(Added(civilians, count));
            Assert.Equal((brutalCivilians, BattleFaction.Neutral), (civilians.Battle.UsesBrutalAi(civilian), civilian.Faction));
        }
        var hosted = Hosted(Wave("{customUnitType: CIVILIAN, percentageOutsideUfo: 50, lowQty: 1, highQty: 1, itemSets: [[]]}"));
        Assert.DoesNotContain(hosted.Campaign.Execute(new EndTurn(hosted.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
    }

    [Fact]
    public void TheAiThinksForAWaveAndForAStrayUnitOnAHostileSideAHumanPlaysAndNotForTheHumansUnits()
    {
        // A wave's units are AI-controlled whatever side a human plays: the run stops at that side's panics and the AI then thinks for them (and for them only).
        var wave = Hosted(Wave(Aliens(1)));
        var thinker = new RecordingAi();
        wave.Battle.AiDecider = thinker;
        var before = wave.Battle.Units.Count;
        Assert.DoesNotContain(wave.Campaign.Execute(new EndTurn(wave.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
        var arrived = Assert.Single(Added(wave, before));
        Assert.Equal(BattleFaction.Hostile, wave.Battle.Side);
        Assert.Equal([arrived.Id], thinker.Thinks.Distinct());
        Assert.Equal(wave.Alien.Id, wave.Battle.SelectedUnitId);
        // An alien no slot took, beside one a slot plays, with no wave coming.
        var again = Hosted(Wave(Aliens(1)).Replace("turns: [1]", "turns: [9]", StringComparison.Ordinal));
        var stray = new BattleUnit(900, BattleFaction.Hostile, BattleController.Ai)
        {
            Stats = again.Alien.Stats,
            ArmorId = again.Alien.ArmorId,
            ArmorSize = 1,
            UnitType = again.Alien.UnitType,
            Health = 100,
        };
        again.Battle.AddUnit(stray);
        again.Battle.SetTile(stray, At(20, 20));
        var recorder = new RecordingAi();
        again.Battle.AiDecider = recorder;
        Assert.DoesNotContain(again.Campaign.Execute(new EndTurn(again.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
        Assert.Equal([stray.Id], recorder.Thinks.Distinct());
        // With nobody the AI controls on that side, nothing thinks.
        var mixed = Hosted(Wave(Aliens(1)).Replace("turns: [1]", "turns: [9]", StringComparison.Ordinal));
        var quiet = new RecordingAi();
        mixed.Battle.AiDecider = quiet;
        Assert.DoesNotContain(mixed.Campaign.Execute(new EndTurn(mixed.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
        Assert.Empty(quiet.Thinks);
    }

    /// <summary>A decision that leaves every unit where it stands and records who thought.</summary>
    private sealed class RecordingAi : IBattleAiDecider
    {
        public List<int> Thinks { get; } = [];

        public void Think(BattleState battle, BattleAiAction action)
        {
            Thinks.Add(action.Actor.Id);
            action.Target = action.Actor.RequiredPosition;
        }
    }

    [Theory]
    [InlineData("{customUnitType: NO_SUCH_UNIT, lowQty: 1, highQty: 1, itemSets: [[]]}")]
    [InlineData("{alienRank: 40, lowQty: 1, highQty: 1, itemSets: [[]]}")]
    [InlineData("{customUnitType: ALIEN, lowQty: 1, highQty: 1}")]
    [InlineData("{customUnitType: ALIEN, lowQty: x, highQty: 1, itemSets: [[]]}")]
    [InlineData("{customUnitType: ALIEN, lowQty: 2147483647, highQty: 2147483647, dQty: 5, itemSets: [[]]}")]
    public void EndTurnIsRefusedForAWaveTheReferenceCouldNotDeploy(string group)
    {
        var arena = Hosted(Wave(group));
        var before = Frozen(arena);
        Assert.Equal("battle.reinforcements-invalid", Refusal(arena.Campaign.Execute(new EndTurn(arena.Soldier.Id))));
        Assert.Equal(before, Frozen(arena));
        // A wave that does not come now does not matter.
        var later = Hosted(Wave(group).Replace("turns: [1]", "turns: [9]", StringComparison.Ordinal));
        Assert.DoesNotContain(later.Campaign.Execute(new EndTurn(later.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
    }

    [Fact]
    public void EndTurnIsRefusedForARaceTheBattleDoesNotKnowAndForMissingAlienItemLevelsAndBlockGrids()
    {
        var arena = Hosted(Wave(Aliens(1)));
        arena.Battle.ReinforcementsRace = "NO_SUCH_RACE";
        Assert.Equal("battle.reinforcements-invalid", Refusal(arena.Campaign.Execute(new EndTurn(arena.Soldier.Id))));
        var levels = Hosted(Wave(Aliens(1)));
        levels.Battle.ReinforcementsItemLevel = 5;
        Assert.Equal("battle.reinforcements-invalid", Refusal(levels.Campaign.Execute(new EndTurn(levels.Soldier.Id))));
        // A wave that brings nothing needs no item levels; one that reads the marked blocks needs the grid.
        var nothing = Hosted(Wave(Aliens(0)));
        nothing.Battle.ReinforcementsItemLevel = 5;
        Assert.DoesNotContain(nothing.Campaign.Execute(new EndTurn(nothing.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
        var grid = Hosted(Wave(Aliens(1), "useSpawnNodes: false, mapBlockFilterType: 3"));
        grid.Map.RestoreBlockGrids([], [], []);
        Assert.Equal("battle.reinforcements-invalid", Refusal(grid.Campaign.Execute(new EndTurn(grid.Soldier.Id))));
    }

    [Fact]
    public void EndTurnChecksAnObjectiveWaveTheEndOfTheTurnCouldReleaseUnlessTheBattleEndsOnIt()
    {
        var wave = $"{{type: OBJ, objectiveDestroyed: true, useSpawnNodes: false, mapBlockFilterType: 0, data: [{Aliens(1)}]}}";
        // One objective is left: the fire or an explosion of the turn's end could destroy it before the wave reads it, so the wave counts as one that could come
        // (the AI plays the turn, with the objective still standing: the wave does not come).
        var arena = Open(wave);
        arena.Alien.Status = BattleUnitStatus.Dead;
        arena.Battle.ObjectiveCount = 1;
        Assert.DoesNotContain(arena.Campaign.Execute(new EndTurn(arena.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
        // And a wave the reference could not deploy is refused up front too, not after the turn changed the battle.
        var broken = Hosted($"{{type: OBJ, objectiveDestroyed: true, useSpawnNodes: false, data: [{{customUnitType: NO_SUCH_UNIT, lowQty: 1, highQty: 1, itemSets: [[]]}}]}}");
        broken.Battle.ObjectiveCount = 1;
        Assert.Equal("battle.reinforcements-invalid", Refusal(broken.Campaign.Execute(new EndTurn(broken.Soldier.Id))));
        // No objective in the battle, or a battle that ends on destroying it (objective type 14), leaves the wave out.
        var none = Open(wave);
        none.Alien.Status = BattleUnitStatus.Dead;
        Assert.DoesNotContain(none.Campaign.Execute(new EndTurn(none.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
        var destroy = Open(wave);
        destroy.Alien.Status = BattleUnitStatus.Dead;
        destroy.Battle.ObjectiveCount = 1;
        destroy.Battle.ObjectiveType = 14;
        Assert.DoesNotContain(destroy.Campaign.Execute(new EndTurn(destroy.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
    }

    [Fact]
    public void AnUnknownReinforcementsDeploymentIsRefusedAndAnEmptyOrNullOneMeansNoWaves()
    {
        var arena = Hosted(Wave(Aliens(1)));
        arena.Battle.ReinforcementsDeployment = "NO_SUCH_DEPLOYMENT";
        var before = Frozen(arena);
        Assert.Equal("battle.reinforcements-invalid", Refusal(arena.Campaign.Execute(new EndTurn(arena.Soldier.Id))));
        Assert.Equal(before, Frozen(arena));
        foreach (var none in new[] { "", "STR_NULL" })
        {
            var quiet = Hosted(Wave(Aliens(1)));
            quiet.Battle.ReinforcementsDeployment = none;
            var units = quiet.Battle.Units.Count;
            Assert.DoesNotContain(quiet.Campaign.Execute(new EndTurn(quiet.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
            Assert.Equal(units, quiet.Battle.Units.Count);
        }
    }

    [Fact]
    public void AWaveWhoseUnitThrowsWhileItIsEquippedOrCountedIsRefusedBeforeAnythingChanges()
    {
        // A weighted built-in weapon set that names no weapon set (the item level that picks it is drawn, so any of them counts), and a total weight of 0.
        foreach (var weights in new[] { "[{NO_SUCH_SET: 1}]", "[{NO_SUCH_SET: 0}]", "[{}]" })
        {
            var weighted = Hosted(Wave("{customUnitType: VEHICLE_B, lowQty: 1, highQty: 1, itemSets: [[]]}"), rules => Replaced(rules, "  - type: VEHICLE_B\n    armor: SMALL_VEHICLE_ARMOR\n",
                $"  - type: VEHICLE_B\n    armor: SMALL_VEHICLE_ARMOR\n    weightedBuiltInWeaponSets: {weights}\n"));
            var before = Frozen(weighted);
            Assert.Equal("battle.reinforcements-invalid", Refusal(weighted.Campaign.Execute(new EndTurn(weighted.Soldier.Id))));
            Assert.Equal(before, Frozen(weighted));
        }
        // A living weapon's weapon is named after its race without the first four characters.
        var living = Hosted(Wave("{customUnitType: VEHICLE_B, lowQty: 1, highQty: 1, itemSets: [[]]}"), static rules => LivingWeapon(rules, "STR"));
        Assert.Equal("battle.reinforcements-invalid", Refusal(living.Campaign.Execute(new EndTurn(living.Soldier.Id))));
    }

    private static string LivingWeapon(string rules, string race) => Replaced(rules, "  - type: VEHICLE_B\n    armor: SMALL_VEHICLE_ARMOR\n",
        $"  - type: VEHICLE_B\n    armor: SMALL_VEHICLE_ARMOR\n    livingWeapon: true\n    race: {race}\n");

    [Fact]
    public void ALivingWeaponUnitNeedsNoItemSet()
    {
        var arena = OpenWith(Wave("{customUnitType: VEHICLE_B, lowQty: 1, highQty: 1}"), static rules => LivingWeapon(rules, "STR_XYZ"));
        var before = arena.Battle.Units.Count;
        Run(arena, 0, 0, 1, 0, 1, 1, 2, 0);
        Assert.Equal("VEHICLE_B", Assert.Single(Added(arena, before)).UnitType);
        // The end of the turn is not refused for it either.
        var hosted = Played(Wave("{customUnitType: VEHICLE_B, lowQty: 1, highQty: 1}"), static rules => LivingWeapon(rules, "STR_XYZ"));
        Assert.DoesNotContain(hosted.Campaign.Execute(new EndTurn(hosted.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
        // A unit that is no living weapon has to have one (the reference throws once it places the unit).
        var plain = Open(Wave("{customUnitType: ALIEN, lowQty: 1, highQty: 1}"));
        Assert.Throws<Oxce.Gameplay.Battles.Generation.MapGenerationException>(() => Run(plain, 0, 0, 1, 0, 1, 1, 2, 0));
    }

    [Theory]
    [InlineData("minTurn: 1, maxTurn: 2", 1, true)]
    [InlineData("minTurn: 1, maxTurn: 2", 2, true)]
    [InlineData("minTurn: 1, maxTurn: 2", 3, false)]
    [InlineData("minTurn: 2, maxTurn: 4", 1, false)]
    [InlineData("minTurn: 2, maxTurn: -1", 50, true)]
    [InlineData("minTurn: 2, maxTurn: -1", 1, false)]
    public void ARangeWaveComesInsideItsTurnsAndAMaxTurnOfMinusOneHasNoEnd(string range, int turn, bool comes)
    {
        var arena = Open($"{{type: R, {range}, useSpawnNodes: false, mapBlockFilterType: 0, data: [{Aliens(1)}]}}");
        var before = arena.Battle.Units.Count;
        RunAt(arena, turn, 0, 0, 1, 0, 1, 1, 2, 0);
        Assert.Equal(before + (comes ? 1 : 0), arena.Battle.Units.Count);
    }

    [Fact]
    public void TheZLevelFiltersOfTheNodesAndTheBlockPlacementAndTheDummyNodeSkipFollowTheWave()
    {
        // The node on level 1 is not the wave's: one node is left, so the shuffle draws nothing (the two draws of the quantity, the direction and the item level).
        var arena = Open(Wave(Aliens(1), "useSpawnNodes: true, spawnNodeRanks: [9], spawnZLevels: [0], mapBlockFilterType: 0"));
        var first = arena.Map.Nodes.Count;
        Nodes(arena, (5, 5, 9));
        arena.Map.AddNode(new BattleNode(first + 1, At(6, 6, 1), 0, 0, 9, 0, 0, 5, []));
        var before = arena.Battle.Units.Count;
        var draws = Run(arena, 0, 0, 3, 0);
        Assert.Equal((At(5, 5), first), (Assert.Single(Added(arena, before)).Position!.Value, Added(arena, before)[0].StartNodeId!.Value));
        Assert.Equal(4, draws.Calls.Count);
        // Without the filter the second node is shuffled in, and a dummy node is skipped whatever it holds.
        var open = Open(Wave(Aliens(1), "useSpawnNodes: true, spawnNodeRanks: [9], mapBlockFilterType: 0"));
        Nodes(open, (5, 5, 9));
        open.Map.AddNode(BattleNode.Restore(open.Map.Nodes.Count, At(6, 6), 0, 9, 0, 0, 5, false, [], dummy: true));
        Assert.Equal(4, Run(open, 0, 0, 3, 0).Calls.Count);
        // The block placement tries the wave's levels (one level: no shuffle), shuffled unless randomizeZLevels is false.
        foreach (var (more, calls) in new[] { ("spawnZLevels: [0]", 7), ("randomizeZLevels: false", 7), ("spawnZLevels: [1, 0], randomizeZLevels: false", 7), ("", 8) })
        {
            var blocks = Open(Wave(Aliens(1), "useSpawnNodes: false, mapBlockFilterType: 0" + (more.Length == 0 ? "" : ", " + more)));
            var count = blocks.Battle.Units.Count;
            Assert.Equal(calls, Run(blocks, 0, 0, 1, 0, 1, 1, 2, 0).Calls.Count);
            Assert.Equal(count + 1, blocks.Battle.Units.Count);
        }
    }

    [Fact]
    public void AnEmptyRaceNamesNoMemberAndAGroupIsReadOnlyWhenItsBaseQuantityOrAnExtraIsAboveZero()
    {
        // An empty race is no race: a group that names its unit type deploys, one that needs a member is refused (the reference crashes on it).
        var arena = Open(Wave(Aliens(1)));
        arena.Battle.ReinforcementsRace = "";
        var before = arena.Battle.Units.Count;
        Run(arena, 0, 0, 1, 0, 1, 1, 2, 0);
        Assert.Equal(before + 1, arena.Battle.Units.Count);
        var needy = Hosted(Wave("{alienRank: 2, lowQty: 1, highQty: 1, itemSets: [[]]}"));
        needy.Battle.ReinforcementsRace = "";
        Assert.Equal("battle.reinforcements-invalid", Refusal(needy.Campaign.Execute(new EndTurn(needy.Soldier.Id))));
        // At this difficulty the group's base quantity is 0 (lowQty 0, highQty 1: halfway rounds down), with no random extra: it brings nobody, so the group is never read
        // and a unit type no rule has does not refuse the turn (the reference reads it only for a unit it deploys). A random extra of the quantity (extraQty, or dQty)
        // can bring one, so the same group is then checked and refused.
        const string Broken = "customUnitType: NO_SUCH_UNIT, lowQty: 0, highQty: 1, ";
        var none = Open(Wave("{" + Broken + "itemSets: [[]]}"));
        Assert.Equal(CampaignDifficulty.Veteran, none.Campaign.Difficulty);
        none.Alien.Status = BattleUnitStatus.Dead;
        Assert.DoesNotContain(none.Campaign.Execute(new EndTurn(none.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
        foreach (var more in new[] { "extraQty: 1, ", "dQty: 1, " })
        {
            var extra = Open(Wave("{" + Broken + more + "itemSets: [[]]}"));
            extra.Alien.Status = BattleUnitStatus.Dead;
            Assert.Equal("battle.reinforcements-invalid", Refusal(extra.Campaign.Execute(new EndTurn(extra.Soldier.Id))));
        }
        // The same group with a base quantity above 0 is refused too.
        var base1 = Open(Wave("{customUnitType: NO_SUCH_UNIT, lowQty: 1, highQty: 1, itemSets: [[]]}"));
        base1.Alien.Status = BattleUnitStatus.Dead;
        Assert.Equal("battle.reinforcements-invalid", Refusal(base1.Campaign.Execute(new EndTurn(base1.Soldier.Id))));
    }
}
