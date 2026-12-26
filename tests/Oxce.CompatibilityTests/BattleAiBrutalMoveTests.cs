using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleAiBrutalAttackTests;
using static Oxce.CompatibilityTests.BattleAiBrutalTests;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleTestTerrain;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S24: the brutal AI's movement (<c>brutalThink</c> from the end of its first phase, <c>furthestToGoTowards</c>, <c>closestToGoTowards</c>, <c>isPathToPositionSave</c>,
/// <c>getCorpseTiles</c>, <c>wantToRun</c>, <c>scoreVisibleTiles</c> with <c>visibleTilesFrom</c>, <c>improveItemization</c>) on the arena of <see cref="BattleAiBrutalTests"/>: the soldier at
/// (10, 10), the alien at (15, 10) facing west with 60 time units and energy, nothing seen or known unless a test says so.
/// </summary>
public sealed class BattleAiBrutalMoveTests
{
    private static int Hostile => (int)BattleFaction.Hostile;

    private static IReadOnlyList<BattleReachableNode> Nodes(Arena arena) =>
        arena.Battle.AiPathfinder.FindReachableNodes(arena.Alien, new BattleActionCost(), true).Nodes;

    /// <summary>A whole think of the alien; the soldier is known where it stands (and seen) unless a test says otherwise.</summary>
    private static BattleAiAction Think(Arena arena, bool known = true, bool seen = false)
    {
        if (known) arena.Soldier.TileLastSpottedBy[Hostile] = arena.Tile(10, 10);
        if (seen) See(arena);
        var action = new BattleAiAction(arena.Alien, 3);
        arena.Battle.BrutalThink(arena.Alien, action);
        return action;
    }

    private static float TileDistance2(BattlePosition one, BattlePosition other) =>
        MathF.Sqrt((one.X - other.X) * (one.X - other.X) + (one.Y - other.Y) * (one.Y - other.Y) + (one.Z - other.Z) * (one.Z - other.Z));

    // ---- furthestToGoTowards and closestToGoTowards ----

    [Fact]
    public void TheFurthestNodeTowardsATargetIsTheLastOnTheWayThatTheUnitCanPayAndKneelingTakesTheRisingOffTheTimeUnits()
    {
        var arena = Build();
        arena.Alien.TimeUnits = 12;
        var nodes = Nodes(arena);
        var target = At(10, 10);
        var path = arena.Battle.PositionsOnPathTo(target, nodes);
        var reached = arena.Battle.FurthestToGoTowards(arena.Alien, target, nodes);
        var cost = nodes.First(node => node.Position == reached).Cost;
        Assert.InRange(cost.Time, 1, 12);
        Assert.NotEqual(arena.Alien.RequiredPosition, reached);
        var next = path[path.IndexOf(reached) - 1];
        Assert.True(nodes.First(node => node.Position == next).Cost.Time > 12);
        // A kneeling unit pays 8 to rise first.
        arena.Alien.Kneeled = true;
        var kneeling = arena.Battle.FurthestToGoTowards(arena.Alien, target, nodes);
        Assert.InRange(nodes.First(node => node.Position == kneeling).Cost.Time, 0, 4);
        Assert.NotEqual(reached, kneeling);
        // The target itself when the unit can pay all of it; the unit's own tile when the list holds none or the target lies outside the map.
        arena.Alien.Kneeled = false;
        arena.Alien.TimeUnits = 60;
        Assert.Equal(target, arena.Battle.FurthestToGoTowards(arena.Alien, target, nodes));
        Assert.Equal(arena.Alien.RequiredPosition, arena.Battle.FurthestToGoTowards(arena.Alien, target, []));
        Assert.Equal(arena.Alien.RequiredPosition, arena.Battle.FurthestToGoTowards(arena.Alien, At(-5, 3), nodes));
    }

    [Fact]
    public void ATargetOnTheLevelAboveAnOpenTileIsApproachedFromTheTileUnderIt()
    {
        var arena = Build();
        arena.Alien.TimeUnits = arena.Alien.Energy = 1000;
        // The upper level has no floor over (18, 18): the node beneath it is the nearest, and the unit can pay all of the way there.
        var nodes = Nodes(arena);
        var reached = arena.Battle.FurthestToGoTowards(arena.Alien, At(18, 18, 1), nodes);
        Assert.Equal(0, reached.Z);
        Assert.InRange(TileDistance2(reached, At(18, 18)), 0, 1.5f);
    }

    [Fact]
    public void TheClosestNodeTowardsATargetIsTheStepAfterTheStartAndAPeekStopsAtTheFirstThatTheStartSees()
    {
        var arena = Build();
        var nodes = Nodes(arena);
        var from = arena.Alien.RequiredPosition;
        Assert.Equal(At(14, 10), arena.Battle.ClosestToGoTowards(arena.Alien, At(10, 10), nodes, from));
        // In peak mode the node whose previous node the start sees is the answer: here the whole open way is in sight, so the target itself.
        Assert.Equal(At(10, 10), arena.Battle.ClosestToGoTowards(arena.Alien, At(10, 10), nodes, from, peakMode: true));
        Assert.Equal(from, arena.Battle.ClosestToGoTowards(arena.Alien, At(10, 10), [], from));
        Assert.False(arena.Battle.WantToRun(arena.Alien));
    }

    // ---- isPathToPositionSave ----

    [Fact]
    public void APathPastAPrimedExplosiveThatWouldHurtTheUnitIsNotSafeAndAMineOffTheWayOrOneThatTheUnitIgnoresOrASturdyUnitDoesNotMatter()
    {
        var arena = Build(grenade: "power: 400\ndamageType: 2");
        var nodes = Nodes(arena);
        var target = At(11, 10);
        Assert.True(arena.Battle.IsPathSafeForProxies(arena.Alien, target, nodes));
        var mine = Lying(arena, "GRENADE", primed: false, 13, 11);
        Assert.True(arena.Battle.IsPathSafeForProxies(arena.Alien, target, nodes));
        mine.FuseEnabled = true;
        Assert.False(arena.Battle.IsPathSafeForProxies(arena.Alien, target, nodes));
        // A mine more than a tile off the way does not matter; a unit that does not avoid mines does not care.
        mine.Tile = At(13, 13);
        Assert.True(arena.Battle.IsPathSafeForProxies(arena.Alien, target, nodes));
        mine.Tile = At(13, 11);
        arena.Battle.Options = arena.Battle.Options with { AvoidMines = false };
        Assert.True(arena.Battle.IsPathSafeForProxies(arena.Alien, target, nodes));
        // A unit with a lot of health is not hurt enough by it.
        arena.Battle.Options = arena.Battle.Options with { AvoidMines = true };
        mine.Tile = At(13, 11);
        Assert.False(arena.Battle.IsPathSafeForProxies(arena.Alien, target, nodes));
        arena.Alien.Health = 3000;
        Assert.True(arena.Battle.IsPathSafeForProxies(arena.Alien, target, nodes));
    }

    [Fact]
    public void AMineThatIsHiddenOnTheMinimapOrHasNoRandomDamageIsIgnored()
    {
        const string Strong = "power: 400\ndamageType: 2";
        (Arena Arena, BattleItem Mine) Make(string grenade)
        {
            var arena = Build(grenade: grenade);
            return (arena, Lying(arena, "GRENADE", primed: true, 12, 11));
        }
        var target = At(11, 10);
        var (plain, plainMine) = Make(Strong);
        Assert.False(plainMine.BattleRule.Combat.HiddenOnMinimap);
        Assert.False(plain.Battle.IsPathSafeForProxies(plain.Alien, target, Nodes(plain)));
        // The key hiddenOnMinimap is read from the item.
        var (hidden, hiddenMine) = Make(Strong + "\nhiddenOnMinimap: true");
        Assert.True(hiddenMine.BattleRule.Combat.HiddenOnMinimap);
        Assert.True(hidden.Battle.IsPathSafeForProxies(hidden.Alien, target, Nodes(hidden)));
        // A random damage of none (an item that does no harm by chance) is ignored.
        var (none, _) = Make(Strong + "\ndamageAlter: {RandomType: 5}");
        Assert.True(none.Battle.IsPathSafeForProxies(none.Alien, target, Nodes(none)));
    }

    // ---- getCorpseTiles, scoreVisibleTiles and visibleTilesFrom ----

    [Fact]
    public void CorpseTilesListsEachBodyOnANodeAndVisibleTilesAreThoseNobodyLookedAtThisTurn()
    {
        var arena = Build();
        var nodes = Nodes(arena);
        Assert.Empty(arena.Battle.CorpseTiles(nodes));
        var body = Lying(arena, "GRENADE", primed: false, 12, 10);
        body.CorpseUnitId = arena.Soldier.Id;
        Assert.Equal([At(12, 10)], arena.Battle.CorpseTiles(nodes));

        var alien = arena.Alien;
        var seen = PeekedTiles(arena.Battle, alien, At(15, 10), 6);
        Assert.NotEmpty(seen);
        Assert.DoesNotContain(arena.Tile(15, 10), seen);
        Assert.DoesNotContain(arena.Tile(10, 10), seen);
        Assert.Contains(arena.Tile(13, 10), seen);
        // A tile that the unit's side has looked at this turn, or that is behind its back, is not new.
        arena.Map.SetLastExplored(arena.Tile(13, 10), BattleFaction.Hostile, arena.Battle.Turn);
        Assert.DoesNotContain(arena.Tile(13, 10), PeekedTiles(arena.Battle, alien, At(15, 10), 6));
        Assert.DoesNotContain(arena.Tile(18, 10), seen);
        // The score is the turns since each was looked at.
        arena.Battle.Turn = 5;
        for (var tile = 0; tile < arena.Map.TileCount; tile++) arena.Map.SetLastExplored(tile, BattleFaction.Hostile, 5);
        arena.Map.SetLastExplored(arena.Tile(13, 10), BattleFaction.Hostile, 2);
        arena.Map.SetLastExplored(arena.Tile(12, 10), BattleFaction.Hostile, 4);
        Assert.Equal(3 + 1, arena.Battle.ScorePeek(alien, At(15, 10), 6));
    }

    // ---- improveItemization ----

    [Fact]
    public void AUnitTakesTheGrenadesLyingUnderItWhenItCanCarryThemAndNothingWhenItCannot()
    {
        const string Costs = "- id: STR_GROUND\n    type: 2\n";
        var bare = Build(more: static rules => Replaced(rules, Costs, Costs + "    costs: {STR_BELT: 3}\n"));
        // The alien's armor has no inventory: it improves nothing.
        Assert.False(bare.Battle.ImproveItemization(bare.Alien, 1000));
        var arena = Build(more: static rules => Replaced(Replaced(rules, Costs, Costs + "    costs: {STR_BELT: 3}\n"), "    size: 1\n    allowInv: false\n", "    size: 1\n    allowInv: true\n"));
        var grenade = Lying(arena, "GRENADE", primed: false);
        arena.Alien.Stats = arena.Alien.Stats with { Strength = 0 };
        Assert.False(arena.Battle.ImproveItemization(arena.Alien, 1000));
        Assert.Equal(BattleState.GroundSlot, grenade.Slot);
        arena.Alien.Stats = arena.Alien.Stats with { Strength = 200 };
        Assert.True(arena.Battle.ImproveItemization(arena.Alien, 1000));
        Assert.Equal("STR_BELT", grenade.Slot);
        Assert.False(arena.Battle.ImproveItemization(arena.Alien, 1000));
    }

    // ---- brutalThink's end ----

    [Fact]
    public void ATurretThatHasSpentNothingEndsItsTurn()
    {
        var arena = Build();
        arena.Alien.Energy = 0;
        var action = Think(arena, known: false);
        Assert.Equal(BattleActionType.None, action.Type);
        Assert.True(arena.Alien.Ai!.WantToEndTurn);
        Assert.Equal(3, action.Number);
    }

    [Fact]
    public void ALoadedTurretThatKeptTimeUnitsFromItsLastTurnDoesNotEndItsTurnAtItsFirstThink()
    {
        // AIModule::AIModule takes _tuWhenChecking from the unit when the load makes the module (SavedBattleGame::load): the 20 time units the alien kept from its last turn,
        // not the 60 its turn start gives it. At its first think after the load the turret's check (20 == 60) fails, so it does not end its turn at once. (Unarmed, so that it
        // has no attack from its tile.)
        var arena = Build(armed: false);
        arena.Alien.TimeUnits = 20;
        var restored = BattleScenario.Battle(CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new SplitMix64RandomSource(3),
            BattleScenario.TerrainFiles(WithStartFloor)));
        var alien = restored.Units.Single(unit => unit.Id == arena.Alien.Id);
        Assert.Equal(20, alien.Ai!.TimeUnitsWhenChecking);
        restored.Options = arena.Battle.Options;
        restored.Random = new ScriptedDraws();
        alien.TimeUnits = 60;
        alien.Energy = 0;
        var action = new BattleAiAction(alien, 3);
        restored.BrutalThink(alien, action);
        Assert.False(alien.Ai.WantToEndTurn);
        // The same turret whose module was made with the time units it thinks with ends its turn.
        alien.Ai = new BattleAiState(alien.OriginalFaction, alien.TimeUnits);
        action = new BattleAiAction(alien, 3);
        restored.BrutalThink(alien, action);
        Assert.Equal(BattleActionType.None, action.Type);
        Assert.True(alien.Ai.WantToEndTurn);
    }

    [Fact]
    public void TheAcceptancesReloadPointMakesAnAiStateOnlyWhereTheLoadMakesOne()
    {
        // SavedBattleGame::load makes an AI module only for a unit not of the player's side that is neither dead nor ignored: a mind-controlled alien that kept its module from generation
        // has none after the load, and the acceptance's live battle forgets its module at the reload point as well; an alien of its own side gets a new one from the time units it has then.
        var arena = Build(armed: false);
        arena.Alien.Ai ??= new BattleAiState(arena.Alien.OriginalFaction, arena.Alien.TimeUnits);
        arena.Alien.Ai.WasHitBy.Add(arena.Soldier.Id);
        arena.Alien.Faction = BattleFaction.Player;
        var restored = BattleScenario.Battle(CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new SplitMix64RandomSource(3),
            BattleScenario.TerrainFiles(WithStartFloor)));
        Assert.Null(restored.Units.Single(unit => unit.Id == arena.Alien.Id).Ai);
        BattleAcceptanceTurns.ForgetWhatTheSaveDrops(arena.Battle);
        Assert.Null(arena.Alien.Ai);

        var own = Build(armed: false);
        own.Alien.Ai ??= new BattleAiState(own.Alien.OriginalFaction, 60);
        own.Alien.TimeUnits = 20;
        BattleAcceptanceTurns.ForgetWhatTheSaveDrops(own.Battle);
        Assert.Equal(20, own.Alien.Ai!.TimeUnitsWhenChecking);
    }

    [Fact]
    public void AUnitThatIsSeenAndSeesNobodyTurnsToTheOneThatSeesIt()
    {
        var arena = Build();
        arena.Alien.SetDirection(2);
        arena.Soldier.AddToVisibleUnits(arena.Alien.Id);
        var action = Think(arena);
        Assert.Equal(BattleActionType.Turn, action.Type);
        Assert.Equal(arena.Soldier.RequiredPosition, action.Target);
        // One that faces it already goes on to think.
        arena.Alien.SetDirection(6);
        Assert.NotEqual(BattleActionType.Turn, Think(arena).Type);
    }

    [Fact]
    public void ASoldierMindControlledByTheAliensThinksWithTheBrutalAiAsASweepingUnitAgainstItsOwnSide()
    {
        // A soldier converted to the hostile side (its original faction is X-COM) is a brutal unit of that side (the option is for the side) and runs `BrutalThink`: the aliens are its allies and the
        // other soldier its enemy, which it walks to as near as it can (the mind control makes it a sweeping unit) and ends its turn.
        var arena = Build();
        var converted = arena.Soldier;
        converted.OriginalFaction = BattleFaction.Player;
        converted.Faction = BattleFaction.Hostile;
        converted.Ai = new BattleAiState(BattleFaction.Hostile, converted.TimeUnits);
        GunFor(arena.Battle, converted);
        converted.Energy = converted.TimeUnits = 60;
        converted.Stats = converted.Stats with { TimeUnits = 60, Stamina = 60 };
        var enemy = Extra(arena, 90, BattleFaction.Player, 10, 20);
        enemy.OriginalFaction = BattleFaction.Player;
        Assert.True(arena.Battle.UsesBrutalAi(converted));
        var action = new BattleAiAction(converted, 3);
        enemy.TileLastSpottedBy[Hostile] = arena.Tile(10, 20);
        arena.Battle.BrutalThink(converted, action);
        Assert.Equal(BattleActionType.Walk, action.Type);
        Assert.Equal(enemy.RequiredPosition, action.Target);
        Assert.True(converted.Ai.WantToEndTurn);
    }

    [Fact]
    public void AUnitThatIsSeenDoesNotTurnToTheOneThatSeesItWhenItSeesAnEnemyItself()
    {
        // The reference's think counts the visible enemies for every unit before the brutal dispatch, so a seen unit that sees a target has a count and keeps its facing.
        var arena = Build(armed: false);
        // It faces a little off the way to the soldier, whom it still sees, so the turn to the seer would be a different direction.
        arena.Alien.SetDirection(5);
        arena.Soldier.AddToVisibleUnits(arena.Alien.Id);
        arena.Alien.AddToVisibleUnits(arena.Soldier.Id);
        arena.Soldier.TurnsSinceSpotted[(int)BattleFaction.Hostile] = 0;
        var action = Think(arena, seen: true);
        Assert.True(arena.Alien.Ai!.Classic!.VisibleEnemies > 0);
        Assert.NotEqual(BattleActionType.Turn, action.Type);
    }

    [Fact]
    public void AUnitThatCheatsInItsMovementDoesNotTurnToTheOneThatSeesItEvenWhenItSeesNobody()
    {
        var arena = Build(cheat: 1);
        arena.Alien.SetDirection(2);
        arena.Soldier.AddToVisibleUnits(arena.Alien.Id);
        var action = Think(arena);
        Assert.Equal(0, arena.Alien.Ai!.Classic!.VisibleEnemies);
        Assert.NotEqual(BattleActionType.Turn, action.Type);
        // The same unit without the cheat turns.
        var plain = Build();
        plain.Alien.SetDirection(2);
        plain.Soldier.AddToVisibleUnits(plain.Alien.Id);
        Assert.Equal(BattleActionType.Turn, Think(plain).Type);
    }

    [Fact]
    public void ASweepingUnitWalksAsNearTheEnemyAsItCanAndEndsItsTurnThere()
    {
        // A Leeroy Jenkins unit takes no cover and no peek: the fallback is the tile the cheapest walk from the enemy reaches, here the enemy's own tile.
        var arena = Build(unitExtra: "    isLeeroyJenkins: true\n");
        var action = Think(arena);
        Assert.Equal(BattleActionType.Walk, action.Type);
        Assert.Equal(arena.Soldier.RequiredPosition, action.Target);
        Assert.True(arena.Alien.Ai!.WantToEndTurn);
        // It does not end the turn when it sees an enemy.
        var seeing = Build(unitExtra: "    isLeeroyJenkins: true\n");
        seeing.Alien.AddToVisibleUnits(seeing.Soldier.Id);
        Think(seeing);
        Assert.False(seeing.Alien.Ai!.WantToEndTurn);
    }

    [Fact]
    public void UnderTheStrafeOptionAUnitWithEnergyToSpareWantsToRunAndItsThinkSearchesAndWalksAsARun()
    {
        // AIModule::wantToRun: the option, an armor that allows running, and more energy per time unit than the run costs (runPercent 75 time, 75 energy: a ratio of 1).
        var arena = Build(unitExtra: "    isLeeroyJenkins: true\n");
        arena.Alien.Energy = 90;
        Assert.False(arena.Battle.WantToRun(arena.Alien));
        var walking = Think(arena);
        Assert.False(walking.Run);
        var walkNodes = arena.Alien.Ai!.Classic!.AllPathFindingNodes;
        arena.Battle.Options = arena.Battle.Options with { Strafe = true };
        Assert.True(arena.Battle.WantToRun(arena.Alien));
        arena.Alien.Energy = 60;
        Assert.False(arena.Battle.WantToRun(arena.Alien));
        arena.Alien.Energy = 90;
        arena.Alien.TimeUnits = 0;
        Assert.False(arena.Battle.WantToRun(arena.Alien));
        arena.Alien.TimeUnits = 60;
        var running = Think(arena);
        Assert.Equal((BattleActionType.Walk, true), (running.Type, running.Run));
        // The search the think made was a run's: the same tile costs less of the time units (75 of every 100).
        var runNodes = arena.Alien.Ai!.Classic!.AllPathFindingNodes;
        var far = arena.Soldier.RequiredPosition;
        Assert.True(runNodes.First(node => node.Position == far).Cost.Time < walkNodes.First(node => node.Position == far).Cost.Time);
    }

    [Fact]
    public void UnderTheStrafeOptionTheThinksSearchFromTheChosenTileIsARunsSoTheFinalFacingFollowsTheRunsWay()
    {
        // AIModule::brutalThink passes `bam` to its search from the chosen tile (myNodes, AIModule.cpp:4566), whose path towards the enemy gives the final facing. A wall three tiles thick
        // stands between the alien (20, 10) and the soldier it knows of (10, 10), with two gaps: one to the north (y 8) on fire, whose 32 a step does not scale, and a longer one to the
        // south (y 26). A walk's steps cost so much that the fire is cheaper; a run's (75 of every 100) make the way round cheaper. The alien has 1 time unit, so it stays and only faces.
        var arena = Build(armed: false);
        arena.Stand(arena.Alien, 20, 10, 6);
        for (var x = 14; x <= 16; x++)
            for (var y = 0; y < 30; y++)
            {
                if (y == 26) continue;
                if (y == 8) arena.Map.SetFire(arena.Tile(x, y), 5);
                else arena.Put(x, y, 0, BattleTilePart.ObjectPart, SolidWall);
            }
        arena.Battle.Field.ResetVisibilityCache();
        arena.Battle.Options = arena.Battle.Options with { Strafe = true };
        arena.Alien.TimeUnits = 1;
        arena.Alien.Energy = 90;
        Assert.True(arena.Battle.WantToRun(arena.Alien));
        var from = arena.Alien.RequiredPosition;
        BattlePosition FirstStep(BattleActionMove bam) => arena.Battle.ClosestToGoTowards(arena.Alien, arena.Soldier.RequiredPosition,
            arena.Battle.AiPathfinder.FindReachableNodes(arena.Alien, new BattleActionCost(), true, from, bam: bam).Nodes, from);
        var runFacing = BattleGeometry.DirectionTo(from, FirstStep(BattleActionMove.Run));
        var walkFacing = BattleGeometry.DirectionTo(from, FirstStep(BattleActionMove.Normal));
        Assert.NotEqual(walkFacing, runFacing);
        var action = Think(arena);
        Assert.Equal(from, action.Target);
        Assert.Equal(runFacing, action.FinalFacing);
    }

    [Fact]
    public void UnderTheStrafeOptionTheThinksSearchFromTheWalkTargetIsARunToo()
    {
        // AIModule.cpp:3718 passes `bam` to the search from the walk target (targetNodes) whose cost to the unit's start of turn is myTuDistFromTarget. Same arena as the facing test above.
        var arena = Build(armed: false);
        arena.Stand(arena.Alien, 20, 10, 6);
        for (var x = 14; x <= 16; x++)
            for (var y = 0; y < 30; y++)
            {
                if (y == 26) continue;
                if (y == 8) arena.Map.SetFire(arena.Tile(x, y), 5);
                else arena.Put(x, y, 0, BattleTilePart.ObjectPart, SolidWall);
            }
        arena.Battle.Field.ResetVisibilityCache();
        arena.Battle.Options = arena.Battle.Options with { Strafe = true };
        arena.Alien.TimeUnits = 1;
        arena.Alien.Energy = 90;
        Assert.True(arena.Battle.WantToRun(arena.Alien));
        Think(arena);
        var (walkTarget, seen) = arena.Battle.LastBrutalTargetSearch!.Value;
        List<BattleReachableNode> Search(BattleActionMove bam) =>
            [.. arena.Battle.AiPathfinder.FindReachableNodes(arena.Alien, new BattleActionCost(), true, walkTarget, bam: bam).Nodes];
        var run = Search(BattleActionMove.Run);
        Assert.NotEqual(run, Search(BattleActionMove.Normal));
        Assert.Equal(run, seen);
    }

    [Fact]
    public void BrutalAiAtTwoMakesEveryHostileUnitALeeroyJenkinsAndOneDoesNot()
    {
        // BattleUnit::isLeeroyJenkins: a hostile unit when brutalAI (or brutalCivilians, a quirk of the reference) is 2: no cover, no peek, the walk towards the enemy and the end of the turn.
        foreach (var option in new[] { "brutalAI", "brutalCivilians" })
        {
            var arena = Build();
            arena.Battle.Options = arena.Battle.Options.WithFixedUserOptions(new Dictionary<string, string> { [option] = "2" });
            var action = Think(arena);
            Assert.Equal((BattleActionType.Walk, arena.Soldier.RequiredPosition, true), (action.Type, action.Target, arena.Alien.Ai!.WantToEndTurn));
        }
        var one = Build();
        one.Battle.Options = one.Battle.Options.WithFixedUserOptions(new Dictionary<string, string> { ["brutalAI"] = "1" });
        Assert.False(one.Battle.Options.Pathing.HostileLeeroyJenkins);
        var plain = Think(one);
        Assert.NotEqual((BattleActionType.Walk, one.Soldier.RequiredPosition, true), (plain.Type, plain.Target, one.Alien.Ai!.WantToEndTurn));
    }

    [Fact]
    public void UnderTheStrafeOptionAUnitThatCanOnlyAffordARunsStepFindsAnyMovementPossible()
    {
        // AIModule::isAnyMovementPossible searches as a run when the unit wants to run: a step that costs 4 does not fit in 3 time units, three quarters of it does.
        var arena = Build();
        arena.Alien.Energy = 90;
        arena.Alien.TimeUnits = 3;
        Assert.False(arena.Battle.IsAnyMovementPossible(arena.Alien));
        arena.Battle.Options = arena.Battle.Options with { Strafe = true };
        Assert.True(arena.Battle.WantToRun(arena.Alien));
        Assert.True(arena.Battle.IsAnyMovementPossible(arena.Alien));
    }

    [Fact]
    public void UnderTheExtenderAccuracyOptionTheAiRangesByTheModesItCanPayAndScoresTheDropoffPastThem()
    {
        // AIModule::maxExtenderRangeWith: without the option the weapon's maximum range; with it the highest range of a mode the unit can pay with fewer than the time units given
        // (a snap and an auto shot cost 12 of the 60, an aimed one 24).
        var arena = Build();
        var (_, gun) = Armed(arena);
        var battle = arena.Battle;
        Assert.Equal((200, 200, 200), (battle.MaxExtenderRangeWith(arena.Alien, 5), battle.MaxExtenderRangeWith(arena.Alien, 13), battle.MaxExtenderRangeWith(arena.Alien, 25)));
        Assert.Equal(100f, battle.ExtenderDropoff(gun, BattleActionType.SnapShot, 20f, 100f));
        battle.Options = battle.Options with { ExtenderAccuracy = true };
        Assert.Equal((0, 15, 200), (battle.MaxExtenderRangeWith(arena.Alien, 5), battle.MaxExtenderRangeWith(arena.Alien, 13), battle.MaxExtenderRangeWith(arena.Alien, 25)));
        // The score loses the weapon's dropoff (2) per tile past the range of the mode (snap 15, auto 7, aimed 200), never for a throw.
        Assert.Equal((100f, 90f, 94f, 100f, 100f), (battle.ExtenderDropoff(gun, BattleActionType.SnapShot, 15f, 100f), battle.ExtenderDropoff(gun, BattleActionType.SnapShot, 20f, 100f),
            battle.ExtenderDropoff(gun, BattleActionType.AutoShot, 10f, 100f), battle.ExtenderDropoff(gun, BattleActionType.AimedShot, 20f, 100f), battle.ExtenderDropoff(gun, BattleActionType.Throw, 250f, 100f)));
        // The player's shots take the mode's range too (RuleItem::calculateLimits), a throw's the dropoff range by the depth.
        BattleState.CalculateLimits(gun, BattleActionType.SnapShot, out var plain, out _);
        BattleState.CalculateLimits(gun, BattleActionType.SnapShot, out var snap, out _, extenderAccuracy: true);
        BattleState.CalculateLimits(gun, BattleActionType.Throw, out var thrown, out _, extenderAccuracy: true, depth: 1);
        Assert.Equal((200, 15, gun.BattleRule.Combat.UnderwaterThrowDropoffRange), (plain, snap, thrown));
    }

    [Fact]
    public void UnderTheExplosionHeightOptionTheAiCountsABlastOnAnotherLevelInItsEstimate()
    {
        // AIModule::explosiveEfficacy: "don't go kamikaze" when the attacker is within battleExplosionHeight levels of the target, which is the same level only at the default 0.
        var arena = Build();
        arena.Alien.Morale = 20;
        var above = arena.Soldier.RequiredPosition with { Z = 1 };
        var flat = arena.Battle.ExplosiveEfficacy(above, arena.Alien, 30, 0);
        arena.Battle.Options = arena.Battle.Options with { ExplosionHeight = 3 };
        Assert.True(arena.Battle.ExplosiveEfficacy(above, arena.Alien, 30, 0) < flat);
    }

    [Fact]
    public void AnArmorThatForbidsRunningNeverWantsToRun()
    {
        var arena = Build(unitExtra: "    isLeeroyJenkins: true\n");
        arena.Alien.Energy = 90;
        arena.Battle.Options = arena.Battle.Options with { Strafe = true };
        Assert.True(arena.Battle.WantToRun(arena.Alien));
        var closed = Build(unitExtra: "    isLeeroyJenkins: true\n", more: static rules => Replaced(rules, "  - type: SMALL_VEHICLE_ARMOR\n    size: 1\n",
            "  - type: SMALL_VEHICLE_ARMOR\n    size: 1\n    allowsRunning: false\n"));
        closed.Alien.Energy = 90;
        closed.Battle.Options = closed.Battle.Options with { Strafe = true };
        Assert.False(closed.Battle.WantToRun(closed.Alien));
    }

    [Fact]
    public void AUnitThatIsOutOfSightPrimesAGrenadeItHoldsWhenItCanPay()
    {
        var arena = Build(grenade: "power: 60\ndamageType: 2");
        // The soldier cannot move, so no tile it reaches is in sight of the alien.
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 0 };
        var grenade = Belt(arena, "GRENADE");
        var before = arena.Alien.TimeUnits;
        var action = Think(arena);
        Assert.Equal(BattleActionType.Rethink, action.Type);
        Assert.Equal(2, action.Number);
        Assert.True(grenade.FuseEnabled);
        Assert.True(arena.Alien.TimeUnits < before);
    }
}
