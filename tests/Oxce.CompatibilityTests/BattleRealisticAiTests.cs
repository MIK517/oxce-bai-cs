using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleAiBrutalTests;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S19b5: the brutal AI's readers of <c>battleRealisticAccuracy</c> that a score reaches (<c>AIModule::brutalScoreFiringMode</c>: no distance bonus on the accuracy, and a line of fire
/// whose exposure is under EPSILON is none; <c>damagePotential</c>: no distance bonus), on the arena of <see cref="BattleAiBrutalTests"/> (the alien at (15, 10) shooting the soldier at (10, 10)). A blocker
/// with gaps in its second and third layers lets the unit's voxel search through (a line of fire) where the exposure's scan finds nothing.
/// </summary>
public sealed class BattleRealisticAiTests
{
    internal static readonly int GappedBlocker = Haze + 1;

    /// <summary>An object no unit can walk through that stops neither sight nor fire (no voxels).</summary>
    internal static readonly int WalkWall = Haze + 2;

    /// <summary>The gapped blocker that no unit can walk through either.</summary>
    internal static readonly int GappedWall = Haze + 3;

    /// <summary>An 8x8 pillar in the middle of its tile in the layers of z 16 to 19: the weapon's origin from the centre (z 18) starts inside it, the eyes (z 21) and an origin at the tile's edge do not.</summary>
    internal static readonly int Pillar = Haze + 4;

    internal static void Gapped(Dictionary<string, byte[]> files)
    {
        WithStartFloor(files);
        files["TERRAIN/TESTSET.MCD"] = [.. files["TERRAIN/TESTSET.MCD"], .. BattleTestTerrain.Record([.. Enumerable.Range(8, 12).Where(layer => layer is not (9 or 10)).Select(layer => (layer, (byte)1))]),
            .. BattleTestTerrain.Record((39, 255), (40, 255), (41, 255)),
            .. BattleTestTerrain.Record([.. Enumerable.Range(8, 12).Where(layer => layer is not (9 or 10)).Select(layer => (layer, (byte)1)), (39, 255), (40, 255), (41, 255)]),
            .. BattleTestTerrain.Record((16, 3), (17, 3))];
    }

    /// <summary>A whole think of the alien at the tile with the time units given (the soldier's reach nothing), the soldier known where it stands.</summary>
    private static BattleAiAction Think(Arena arena, int x, int y, int timeUnits)
    {
        arena.Alien.TimeUnits = timeUnits;
        arena.Alien.Ai!.TimeUnitsWhenChecking = timeUnits;
        arena.Soldier.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 0;
        arena.Soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(x, y);
        var action = new BattleAiAction(arena.Alien, 3);
        arena.Battle.BrutalThink(arena.Alien, action);
        return action;
    }

    private static Arena Arena(bool realistic, bool gapped = false, bool post = false, string gun = Shots, string grenade = "")
    {
        var arena = Build(gun: gun, grenade: grenade, terrain: Gapped);
        arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = realistic };
        if (gapped) arena.Put(11, 10, 0, BattleTilePart.ObjectPart, GappedBlocker);
        if (post) arena.Put(11, 10, 0, BattleTilePart.ObjectPart, Post);
        arena.Relight();
        arena.Battle.Field.ResetVisibilityCache();
        See(arena);
        return arena;
    }

    private static float Score(Arena arena, BattleActionType type = BattleActionType.SnapShot)
    {
        var (memory, gun) = Armed(arena);
        return arena.Battle.BrutalScoreFiringMode(arena.Alien, memory, type, gun, arena.Soldier.RequiredPosition, arena.Soldier, true);
    }

    [Fact]
    public void TheBlockerLetsTheUnitsVoxelSearchThroughButNotTheExposuresScan()
    {
        // (the premise of the tests below)
        var arena = Arena(true, gapped: true);
        var sight = arena.Battle.Sight();
        var origin = sight.OriginVoxel(arena.Alien, BattleActionType.None, arena.Soldier.RequiredPosition);
        var tile = arena.Tile(10, 10);
        Assert.True(sight.CanTargetUnit(origin, tile, out _, arena.Alien));
        Assert.True(sight.AiExposure(origin, tile, arena.Alien) < BattleSight.AiEpsilon);
    }

    [Fact]
    public void ALineOfFireThatExposesNothingScoresNothingUnderTheRealisticAccuracy()
    {
        Assert.Equal(0, Score(Arena(true, gapped: true)));
        Assert.True(Score(Arena(true)) > 0);
    }

    [Fact]
    public void AReactionsAccuracyIsNotScaledByTheCoverEfficiencyWhenTheScanFindsNoVoxelOfTheMover()
    {
        // (getSpottingUnits) The blocker's gaps give the alien a line of fire to the soldier but the exposure's scan reaches no voxel of it: the full cover efficiency (100%) leaves the accuracy as it is.
        int Chance(Arena arena)
        {
            arena.Battle.Options = arena.Battle.Options with { RealisticCoverEfficiency = 4 };
            var (_, gun) = Armed(arena);
            var accuracy = arena.Battle.FiringAccuracy(arena.Alien, gun, BattleActionType.SnapShot);
            var dropoff = BattleState.CalculateLimits(gun, BattleActionType.SnapShot, out var upper, out var lower, false, arena.Battle.Depth);
            return arena.Battle.RealisticReactionAccuracy(arena.Battle.Sight(), arena.Alien, arena.Soldier, arena.Tile(10, 10), accuracy, upper, lower, dropoff);
        }
        var open = Chance(Arena(true));
        Assert.True(open > 0);
        Assert.Equal(open, Chance(Arena(true, gapped: true)));
        Assert.True(Chance(Arena(true, post: true)) < open);
    }

    [Fact]
    public void ADirectShotsScoreIsScaledByTheTargetsExposure()
    {
        // A post on the way hides part of the target: the score is the open one times the share it still exposes (the reference multiplies it by targetQuality).
        var open = Arena(true);
        var covered = Arena(true, post: true);
        double Exposure(Arena arena) => arena.Battle.Sight().AiExposure(arena.Battle.Sight().OriginVoxel(arena.Alien, BattleActionType.SnapShot, arena.Soldier.RequiredPosition), arena.Tile(10, 10), arena.Alien);
        var (openExposure, coveredExposure) = (Exposure(open), Exposure(covered));
        Assert.InRange(coveredExposure, BattleSight.AiEpsilon, openExposure * 0.9);
        Assert.Equal(coveredExposure / openExposure, Score(covered) / Score(open), 4);
        // Under the classic accuracy the exposure is not read.
        Assert.Equal(Score(Arena(false)), Score(Arena(false, post: true)));
    }

    [Fact]
    public void TheExposureModOfAThinkKeepsItsValueWhenAnExposureIsNotANumber()
    {
        // std::max(a, b) is (a < b ? b : a): a unit whose rays are all peeks has a NaN exposure that leaves the mod at 1 (Math.Max would make it NaN).
        Assert.Equal(1.0f, BattleState.StdMax(1.0f, float.NaN));
        Assert.Equal(1.0f, BattleState.StdMax(1.0f, 0.4f));
        Assert.Equal(2.0f, BattleState.StdMax(1.0f, 2.0f));
    }

    [Fact]
    public void TheRealisticOriginMovesTheTargetOfAnActionToTheCentreOfABigUnitAndTheCallersKeepIt()
    {
        foreach (var realistic in new[] { true, false })
        {
            var arena = Arena(realistic);
            var big = Extra(arena, 90, BattleFaction.Player, 9, 10, size: 2, armor: "VEHICLE_ARMOR");
            var (memory, gun) = Armed(arena);
            var expected = realistic ? At(10, 11) : big.RequiredPosition;
            // brutalScoreFiringMode: a direct shot's target (the origin moves it at once, before the line of fire is checked).
            var target = big.RequiredPosition;
            arena.Battle.BrutalScoreFiringMode(arena.Alien, memory, BattleActionType.SnapShot, gun, ref target, big, true);
            Assert.Equal(expected, target);
            // scoreFiringMode.
            target = big.RequiredPosition;
            arena.Battle.ScoreFiringMode(arena.Alien, memory, BattleActionType.SnapShot, gun, big, true, ref target);
            Assert.Equal(expected, target);
            // The reaction's action keeps it for the attack it starts.
            var action = new BattleAimAction(arena.Alien, BattleActionType.SnapShot, gun, big.RequiredPosition);
            arena.Battle.ReactionScore(action, big);
            Assert.Equal(expected, action.Target);
        }
    }

    [Fact]
    public void TheModesOfAFireModeChoiceAreScoredOnOneActionWhoseTargetTheRealisticOriginMoves()
    {
        // The aimed shot (which scores nothing) moves the one tested action's target to (10, 11), a tile of the big unit; the snap shot, an arc, is then checked at that tile, behind a wall.
        const string Gun = "tuSnap: 20\ntuAimed: 40\nconfSnap: {shots: 1, arcing: true}\nconfAimed: {shots: 1}\naccuracySnap: 100\naccuracyAimed: 0";
        BattleActionType Choice(bool realistic)
        {
            var arena = Arena(realistic, gun: Gun);
            var big = Extra(arena, 90, BattleFaction.Player, 9, 10, size: 2, armor: "VEHICLE_ARMOR");
            // A wall over the whole height along the rows from 11 on: the arc to the tile (10, 11) crosses it, the one to (9, 10) runs along row 10.
            for (var x = 11; x <= 12; x++)
                for (var z = 0; z < arena.Map.Height; z++)
                    for (var y = 11; y < arena.Map.Length; y++) arena.Put(x, y, z, BattleTilePart.ObjectPart, SolidWall);
            arena.Relight();
            arena.Battle.Field.ResetVisibilityCache();
            var (memory, gun) = Armed(arena);
            memory.AggroTarget = big;
            memory.AttackAction.Type = BattleActionType.Rethink;
            memory.AttackAction.Target = big.RequiredPosition;
            BattleActionCost Of(BattleActionType type) => BattleActionCost.For(arena.Rules, type, arena.Alien, gun);
            arena.Battle.BrutalExtendedFireModeChoice(arena.Alien, memory, Of(BattleActionType.AutoShot), Of(BattleActionType.SnapShot), Of(BattleActionType.AimedShot), Of(BattleActionType.Throw), Of(BattleActionType.Hit), true, 0);
            return memory.AttackAction.Type;
        }
        Assert.Equal(BattleActionType.SnapShot, Choice(false));
        Assert.Equal(BattleActionType.Rethink, Choice(true));
    }

    [Fact]
    public void TheClassicFireModeChoiceKeepsTheMovedTargetBetweenItsModesToo()
    {
        // The sniper's selection tests a target by the classic firing mode choice (line of fire checked): the aimed shot (which scores nothing) moves the one tested action's target to (10, 11), a tile of
        // the big unit, and the throw is then checked at that tile, whose wall a throw cannot go to.
        const string Gun = "tuAimed: 40\nconfAimed: {shots: 1}\naccuracyAimed: 0";
        bool Picks(bool realistic)
        {
            var arena = Arena(realistic, gun: Gun, grenade: "power: 50");
            arena.Battle.SetTile(arena.Soldier, At(20, 20));
            arena.Battle.SetTile(arena.Alien, At(4, 10));
            var big = Extra(arena, 90, BattleFaction.Player, 9, 10, size: 2, armor: "VEHICLE_ARMOR");
            arena.Put(10, 11, 0, BattleTilePart.ObjectPart, SolidWall);
            arena.Relight();
            arena.Battle.Field.ResetVisibilityCache();
            var (memory, _) = Armed(arena);
            Belt(arena, "GRENADE");
            memory.Grenade = true;
            big.TurnsSinceSpotted[(int)BattleFaction.Hostile] = 0;
            big.TurnsLeftSpottedForSnipers[(int)BattleFaction.Hostile] = 3;
            var picked = arena.Battle.SelectSpottedUnitForSniper(arena.Alien, memory);
            return picked && memory.AttackAction.Type == BattleActionType.Throw;
        }
        Assert.True(Picks(false));
        Assert.False(Picks(true));
    }

    [Fact]
    public void UnderTheRealisticAccuracyAScoreHasNoBonusForTheDistanceAndADamagePotentialNeither()
    {
        // The classic accuracy gains (1 - accuracy) / distance: a shot of under a full accuracy scores more than the realistic one, which keeps the accuracy as it is.
        var classic = Arena(false);
        var realistic = Arena(true);
        Assert.True(Score(classic) > Score(realistic));
        Assert.True(Score(realistic) > 0);
        // Exactly that term: the classic score over the realistic one is the accuracy with the bonus over the accuracy without it.
        var (_, gun) = Armed(realistic);
        var accuracy = realistic.Battle.FiringAccuracy(realistic.Alien, gun, BattleActionType.SnapShot) / 100.0f;
        var bonus = Math.Min(1.0f, accuracy + (1 - accuracy) / 5);
        Assert.True(accuracy < bonus);
        Assert.Equal(bonus / accuracy, Score(classic) / Score(realistic), 4);
        var (classicMemory, _) = Armed(classic);
        var (realisticMemory, _) = Armed(realistic);
        var classicPotential = classic.Battle.DamagePotential(classic.Alien, classicMemory, classic.Alien.RequiredPosition, classic.Soldier, 60, 60);
        var realisticPotential = realistic.Battle.DamagePotential(realistic.Alien, realisticMemory, realistic.Alien.RequiredPosition, realistic.Soldier, 60, 60);
        Assert.True(classicPotential > realisticPotential);
        Assert.True(realisticPotential > 0);
    }

    [Fact]
    public void TheThinkFacesTheEnemyAfterItsMoveOnlyWhenTheLineOfFireFromWhereItStoodExposedIt()
    {
        // brutalThink's iHaveLof (AIModule.cpp:3582): the unit goes to an attack tile it has no time units left to attack from (the soldier's reach nothing, so the tiles are great cover), and its facing there
        // is towards the soldier when it had a line of fire from where it stood, else along the path to it. The soldier (10, 12) is walled in on foot, so the path's end is not the soldier's own tile; the
        // blocker at (11, 12) gives the alien (15, 10) a line of fire through its gaps whose exposure is nothing, which the realistic accuracy does not count as one.
        BattleAiAction Run(bool realistic)
        {
            var arena = Build(terrain: Gapped);
            arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = realistic };
            arena.Battle.SetTile(arena.Soldier, At(10, 12));
            for (var dx = -1; dx <= 1; dx++)
                for (var dy = -1; dy <= 1; dy++)
                    if ((dx, dy) != (0, 0) && (dx, dy) != (1, 0)) arena.Put(10 + dx, 12 + dy, 0, BattleTilePart.ObjectPart, WalkWall);
            arena.Put(11, 12, 0, BattleTilePart.ObjectPart, GappedWall);
            arena.Relight();
            arena.Battle.Field.ResetVisibilityCache();
            arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 0 };
            arena.Soldier.TimeUnits = 0;
            return Think(arena, 10, 12, 18);
        }
        var classic = Run(false);
        var realistic = Run(true);
        Assert.Equal((BattleActionType.Walk, At(12, 10)), (realistic.Type, realistic.Target));
        Assert.Equal(classic.Target, realistic.Target);
        // The line of fire counts under the classic accuracy: the unit faces the soldier (south-west of (12, 10)).
        Assert.Equal(BattleGeometry.DirectionTo(At(12, 10), At(10, 12)), classic.FinalFacing);
        // Under the realistic one it does not, so the unit looks at the nearest tile of its path (south).
        Assert.Equal(4, realistic.FinalFacing);
        Assert.NotEqual(classic.FinalFacing, realistic.FinalFacing);
    }

    [Fact]
    public void TheNearestTargetOfAWeaponThatArcsIsMeasuredFromTheClassicOriginUnderTheRealisticAccuracy()
    {
        // selectNearestTarget (AIModule.cpp:1410): the origin action carries the weapon, and an arcing weapon's origin is the classic one, at the edge of the tile towards the target. A pillar in the middle of
        // the alien's tile at the weapon's height holds the centre origin of a weapon that does not arc inside it (a shot cannot start there) and not the classic one at the edge, nor the eyes' line that sees the target.
        bool Finds(string gun)
        {
            var arena = Build(gun: gun, terrain: Gapped);
            arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = true };
            arena.Put(15, 10, 0, BattleTilePart.ObjectPart, Pillar);
            arena.Relight();
            arena.Battle.Field.ResetVisibilityCache();
            arena.Soldier.TurnsSinceSpotted[(int)BattleFaction.Hostile] = 0;
            var (memory, _) = Armed(arena);
            memory.Rifle = true;
            return arena.Battle.SelectNearestTarget(arena.Alien, memory) == 1 && memory.AggroTarget == arena.Soldier;
        }
        Assert.True(Finds("arcingShot: true\n" + Shots));
        Assert.False(Finds(Shots));
    }

    [Fact]
    public void AnArcingModeOfTheClassicScoreIsCheckedFromTheClassicOriginUnderTheRealisticAccuracy()
    {
        // scoreFiringMode's origin action (AIModule.cpp:1785) carries the arcing snap shot: its throw starts at the edge of the tile, outside the pillar that holds the centre origin of a shot that does not arc.
        float Score(string gun)
        {
            var arena = Arena(true, gun: gun);
            arena.Put(15, 10, 0, BattleTilePart.ObjectPart, Pillar);
            arena.Relight();
            arena.Battle.Field.ResetVisibilityCache();
            var (memory, weapon) = Armed(arena);
            var target = arena.Soldier.RequiredPosition;
            return arena.Battle.ScoreFiringMode(arena.Alien, memory, BattleActionType.SnapShot, weapon, arena.Soldier, true, ref target);
        }
        Assert.True(Score("tuSnap: 20\nconfSnap: {shots: 1, arcing: true}\naccuracySnap: 100") > 0);
        Assert.Equal(0, Score("tuSnap: 20\nconfSnap: {shots: 1}\naccuracySnap: 100"));
    }

    [Fact]
    public void TheThinkChecksAThrowAtTheCentreTileOfABigTargetUnderTheRealisticAccuracy()
    {
        // The brutal think's origin action keeps the target getOriginVoxel moves (AIModule.cpp:3853): the grenade the unit has primed is thrown at the tile of the centre of the 2x2 unit (10, 11), not at its
        // own tile (9, 10), and the tile the throw is validated at decides where the unit goes (the wall at x = 12 has its gap at y = 3).
        BattleAiAction Run(bool realistic)
        {
            var arena = Build(terrain: Gapped, grenade: "power: 50");
            arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = realistic };
            arena.Battle.SetTile(arena.Soldier, At(20, 20));
            var big = Extra(arena, 90, BattleFaction.Player, 9, 10, size: 2, armor: "VEHICLE_ARMOR");
            BattleAiBrutalAttackTests.Wall(arena, 12, 3);
            Belt(arena, "GRENADE", primed: true);
            arena.Relight();
            arena.Battle.Field.ResetVisibilityCache();
            arena.Alien.TimeUnits = 60;
            arena.Alien.Ai!.TimeUnitsWhenChecking = 60;
            big.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 0;
            big.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(9, 10);
            var action = new BattleAiAction(arena.Alien, 3);
            arena.Battle.BrutalThink(arena.Alien, action);
            return action;
        }
        var realistic = Run(true);
        Assert.Equal((BattleActionType.Walk, At(10, 5)), (realistic.Type, realistic.Target));
    }
}
