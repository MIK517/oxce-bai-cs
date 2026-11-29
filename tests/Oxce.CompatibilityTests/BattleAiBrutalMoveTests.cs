using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleAiBrutalAttackTests;
using static Oxce.CompatibilityTests.BattleAiBrutalTests;
using static Oxce.CompatibilityTests.BattleSightTests;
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
        Assert.False(BattleState.WantToRun());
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
        var seen = arena.Battle.VisibleTilesFrom(alien, At(15, 10), 6);
        Assert.NotEmpty(seen);
        Assert.DoesNotContain(arena.Tile(15, 10), seen);
        Assert.DoesNotContain(arena.Tile(10, 10), seen);
        Assert.Contains(arena.Tile(13, 10), seen);
        // A tile that the unit's side has looked at this turn, or that is behind its back, is not new.
        arena.Map.SetLastExplored(arena.Tile(13, 10), BattleFaction.Hostile, arena.Battle.Turn);
        Assert.DoesNotContain(arena.Tile(13, 10), arena.Battle.VisibleTilesFrom(alien, At(15, 10), 6));
        Assert.DoesNotContain(arena.Tile(18, 10), seen);
        // The score is the turns since each was looked at.
        arena.Battle.Turn = 5;
        arena.Map.SetLastExplored(arena.Tile(13, 10), BattleFaction.Hostile, 2);
        arena.Map.SetLastExplored(arena.Tile(12, 10), BattleFaction.Hostile, 4);
        Assert.Equal(3 + 1, arena.Battle.ScoreVisibleTiles(alien, [arena.Tile(13, 10), arena.Tile(12, 10)]));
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
