using System.Globalization;
using System.Text;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleSightTests;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S19b3: the realistic accuracy's cursor (<c>Map::drawTerrain</c>, <c>Map.cpp:1506-1683</c>) and what it reads: <c>getOriginVoxel</c>'s realistic origin,
/// <c>checkVoxelExposure</c>, <c>BattleUnit::distance3dToPositionPrecise</c>, the accuracy options and the mod's peek distance, on the flat arena of the line of fire tests (the soldier at
/// (10, 10) facing east, the alien five tiles east). The eight saves' hands are compared with the reference in <see cref="BattleOracleTests"/>.
/// </summary>
public sealed class BattleRealisticCursorTests
{
    private const string Gun = "accuracyAimed: 100\ntuAimed: 30";
    private const string Sniper = "accuracyAimed: 250\ntuAimed: 30";

    private static BattleItem Realistic(BattleSightTests.Arena arena, bool offCentre = false, int cover = 3, bool improvedAimed = true, bool improvedLof = false)
    {
        arena.Battle.Options = arena.Battle.Options with
        {
            RealisticAccuracy = true,
            OffCentreShooting = offCentre,
            RealisticCoverEfficiency = cover,
            RealisticImprovedAimed = improvedAimed,
            RealisticImprovedLof = improvedLof,
        };
        arena.See();
        return arena.Battle.InventoryOf(arena.Soldier).First(item => item.ItemType == "GUN");
    }

    private static BattleAimView Aim(BattleSightTests.Arena arena, BattleItem weapon, BattleAimKind kind = BattleAimKind.AimedShot, int x = 15, int y = 10) =>
        arena.Battle.AimAt(BattleResearchGate.Everything, arena.Soldier, weapon, kind, new BattlePosition(x, y, 0), false);

    private static BattleItem GunOf(BattleSightTests.Arena arena) => arena.Battle.InventoryOf(arena.Soldier).First(item => item.ItemType == "GUN");

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    [Fact]
    public void TheRealisticOriginMovesAnAimedShotToTheEyesAndShiftsTheSidesByTheDirection()
    {
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
        arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = true };
        var sight = arena.Battle.Sight();
        var target = new BattlePosition(15, 10, 0);
        // A standing soldier's snap shot keeps the classic weapon shift (the top 22 less 4): the realistic origin moves the weapon to the eyes only for an aimed shot, a kneeling soldier or the improved line of fire.
        var classicHeight = new BattleAimAction(arena.Soldier, BattleActionType.SnapShot, null!, target);
        Assert.Equal(18, sight.OriginVoxel(classicHeight).Z);
        // Aimed shot: the weapon moves to the eyes level (shift 1), from the middle of the tile (8, 8), and the sides shift by direction 2 and its opposite (6).
        var aimed = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, null!, target);
        Assert.Equal(new BattlePosition(10 * 16 + 8, 10 * 16 + 8, 21), sight.OriginVoxel(aimed));
        aimed.RelativeOrigin = BattleActionOrigin.Left;
        Assert.Equal(new BattlePosition(10 * 16 + 8, 10 * 16 + 5, 21), sight.OriginVoxel(aimed));
        aimed.RelativeOrigin = BattleActionOrigin.Right;
        Assert.Equal(new BattlePosition(10 * 16 + 8, 10 * 16 + 11, 21), sight.OriginVoxel(aimed));
        // A kneeling soldier and the improved line of fire option also move it; a throw keeps the classic origin (3 below the top, the standard shift).
        arena.Soldier.Kneeled = true;
        Assert.Equal(arena.Soldier.HeightOf(arena.Rules) + 0 - 1, sight.OriginVoxel(new BattleAimAction(arena.Soldier, BattleActionType.SnapShot, null!, target)).Z);
        arena.Soldier.Kneeled = false;
        arena.Battle.Options = arena.Battle.Options with { RealisticImprovedLof = true };
        Assert.Equal(21, arena.Battle.Sight().OriginVoxel(classicHeight).Z);
        Assert.Equal(new BattlePosition(10 * 16 + 15, 10 * 16 + 8, 19), arena.Battle.Sight().OriginVoxel(new BattleAimAction(arena.Soldier, BattleActionType.Throw, null!, target)));
    }

    [Fact]
    public void TheRealisticOriginOfAnActionKeepsTheTargetTileOfTheUnitsCentre()
    {
        var (arena, gun, _) = BattleLineOfFireTests.Armed(gun: Gun);
        arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = true };
        var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(15, 10, 0));
        arena.Battle.Sight().OriginVoxel(action);
        Assert.Equal(new BattlePosition(15, 10, 0), action.Target); // a small unit's centre is its own tile
    }

    [Fact]
    public void TheDistanceToAUnitIsTheGapToItsBoxAboveBelowOrBeside()
    {
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
        var sight = arena.Battle.Sight();
        var radius = arena.Soldier.RadiusVoxels(arena.Rules);
        var top = arena.Soldier.HeightOf(arena.Rules);
        // Beside it at the same level: the distance to the centre less the radius; inside the box: 0; above and below it inside: the vertical gap; past a corner: both gaps.
        Assert.Equal(80 - radius, sight.DistanceToPositionPrecise(arena.Soldier, new BattlePosition(168 + 80, 168, 5)));
        Assert.Equal(0, sight.DistanceToPositionPrecise(arena.Soldier, new BattlePosition(168, 168, 5)));
        Assert.Equal(7, sight.DistanceToPositionPrecise(arena.Soldier, new BattlePosition(168, 168, top + 7)));
        Assert.Equal(3, sight.DistanceToPositionPrecise(arena.Soldier, new BattlePosition(168 + radius, 168 - radius, -3)));
        var corner = sight.DistanceToPositionPrecise(arena.Soldier, new BattlePosition(168 + 30, 168, top + 40));
        Assert.Equal((int)Math.Ceiling(Math.Sqrt((30 - radius) * (30 - radius) + 40 * 40)), corner);
    }

    [Fact]
    public void ExposureIsTheShareOfTheUnitsCylinderALineReachesAndANearWallHidesItAll()
    {
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
        var sight = arena.Battle.Sight();
        var tile = arena.Tile(15, 10);
        var origin = sight.OriginVoxel(arena.Soldier, BattleActionType.AimedShot, new BattlePosition(15, 10, 0));
        var open = new List<BattlePosition>();
        Assert.Equal(1.0, sight.CheckVoxelExposure(origin, tile, arena.Soldier, open, false));
        Assert.NotEmpty(open);
        // A post across the way (past the peek distance) hides some voxels, a wall all of them (a horizontal look cannot see more).
        arena.Put(13, 10, 0, BattleTilePart.ObjectPart, Post);
        var partial = new List<BattlePosition>();
        var posted = sight.CheckVoxelExposure(origin, tile, arena.Soldier, partial, false);
        Assert.InRange(posted, 0.0001, 0.9999);
        Assert.True(partial.Count < open.Count);
        arena.Put(13, 10, 0, BattleTilePart.ObjectPart, Wall);
        Assert.Equal(0.0, sight.CheckVoxelExposure(origin, tile, arena.Soldier, null, false));
        // The shooter and a tile without a unit expose nothing; the simple mode counts a part of the voxels but the open unit is still fully exposed.
        Assert.Equal(0.0, sight.CheckVoxelExposure(origin, arena.Tile(10, 10), arena.Soldier, null, false));
        Assert.Equal(0.0, sight.CheckVoxelExposure(origin, arena.Tile(13, 12), arena.Soldier, null, false));
        arena.Clear(13, 10, 0, BattleTilePart.ObjectPart);
        Assert.Equal(1.0, sight.CheckVoxelExposure(origin, tile, arena.Soldier, null, true));
    }

    [Fact]
    public void ACoverOfThePeekDistanceNearTheOriginDoesNotCountAgainstTheExposure()
    {
        // A wall in tile 13 stops the lines 33 voxels from the origin: past the default peek distance of 25 it covers the unit (0), within one of 40 the lines are peeks that count for nothing.
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun, global: "realisticAccuracy:\n  peekDistance: 40");
        Assert.Equal(40, arena.Battle.RequiredRules.Campaign.Combat.PeekDistance);
        Assert.Equal(25, BattleLineOfFireTests.Armed(gun: Gun).Arena.Battle.RequiredRules.Campaign.Combat.PeekDistance);
        var sight = arena.Battle.Sight();
        var origin = sight.OriginVoxel(arena.Soldier, BattleActionType.AimedShot, new BattlePosition(15, 10, 0));
        arena.Put(13, 10, 0, BattleTilePart.ObjectPart, Wall);
        Assert.True(double.IsNaN(sight.CheckVoxelExposure(origin, arena.Tile(15, 10), arena.Soldier, null, false)));
        var (plain, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
        plain.Put(13, 10, 0, BattleTilePart.ObjectPart, Wall);
        Assert.Equal(0.0, plain.Battle.Sight().CheckVoxelExposure(origin, plain.Tile(15, 10), plain.Soldier, null, false));
    }

    [Fact]
    public void TheCursorAtAnOpenUnitIsTheAccuracyThroughTheTableAtThePreciseDistance()
    {
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: "accuracyAimed: 100\ntuAimed: 30\ndropoff: 10\naimRange: 3");
        var gun = Realistic(arena);
        var view = Aim(arena, gun);
        var origin = arena.Battle.Sight().OriginVoxel(new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(15, 10, 0)));
        var voxels = arena.Battle.Sight().DistanceToPositionPrecise(arena.Alien, origin) - arena.Soldier.RadiusVoxels(arena.Rules);
        var distance = voxels / 16.0;
        var accuracy = arena.Battle.FiringAccuracy(arena.Soldier, gun, BattleActionType.AimedShot) - (distance - 3) * 10;
        Assert.Equal(Round(accuracy), view.Accuracy);
        var table = arena.Rules.Campaign.Combat.HitChances(1);
        Assert.Equal(BattleState.HitChance(Math.Max(Round(distance), 1), Round(accuracy), table), view.HitChance);
        Assert.True(view.HitChance > 0);
    }

    [Fact]
    public void ACoverLowersTheChanceByTheCoverEfficiencyOfTheOptionAndZeroEfficiencyIgnoresIt()
    {
        var (open, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
        var openChance = Aim(open, Realistic(open)).HitChance;
        var (covered, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
        covered.Put(13, 10, 0, BattleTilePart.ObjectPart, Post);
        var coveredGun = Realistic(covered);
        var chance = Aim(covered, coveredGun).HitChance;
        Assert.InRange(chance, 1, openChance - 1);
        // Efficiency 100 scales by the whole exposure, 0 ignores it.
        var (full, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
        full.Put(13, 10, 0, BattleTilePart.ObjectPart, Post);
        var fullChance = Aim(full, Realistic(full, cover: 4)).HitChance;
        Assert.True(fullChance < chance);
        var (none, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
        none.Put(13, 10, 0, BattleTilePart.ObjectPart, Post);
        Assert.Equal(openChance, Aim(none, Realistic(none, cover: 0)).HitChance);
    }

    [Fact]
    public void AnAccuracyAboveAHundredAddsHalfTheExcessToAShotOnlyWithTheOption()
    {
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Sniper);
        var withBonus = Aim(arena, Realistic(arena));
        Assert.True(withBonus.Accuracy > 100);
        var (without, _, _) = BattleLineOfFireTests.Armed(gun: Sniper);
        var withoutBonus = Aim(without, Realistic(without, improvedAimed: false));
        Assert.Equal(withoutBonus.Accuracy, withBonus.Accuracy);
        Assert.Equal(Round((withBonus.Accuracy - 100) / 2.0), withBonus.HitChance - withoutBonus.HitChance);
        // No bonus at or under a hundred.
        var (plain, _, _) = BattleLineOfFireTests.Armed(gun: "accuracyAimed: 100\ntuAimed: 30");
        var plainGun = Realistic(plain);
        Assert.True(Aim(plain, plainGun).Accuracy <= 100);
        var (plainWithout, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
        Assert.Equal(Aim(plainWithout, Realistic(plainWithout, improvedAimed: false)).HitChance, Aim(plain, plainGun).HitChance);
        // The reference adds it to any shot but a shotgun's or an arcing one (Map.cpp:1641-1664), a snap shot included.
        const string snapGun = "accuracySnap: 250\ntuSnap: 20";
        var (snapped, _, _) = BattleLineOfFireTests.Armed(gun: snapGun);
        var (snappedWithout, _, _) = BattleLineOfFireTests.Armed(gun: snapGun);
        Assert.True(Aim(snapped, Realistic(snapped), BattleAimKind.SnapShot).HitChance > Aim(snappedWithout, Realistic(snappedWithout, improvedAimed: false), BattleAimKind.SnapShot).HitChance);
    }

    [Fact]
    public void TheOffCentreOriginIsChosenByTheExposedVoxelsOnlyWithItsOption()
    {
        // A slab along the north half of tile 13 hides the centre line and the left origin; the right origin sees part of the alien.
        BattleAimView Seen(bool offCentre)
        {
            var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
            arena.Put(13, 10, 0, BattleTilePart.ObjectPart, SlabNorth);
            return Aim(arena, Realistic(arena, offCentre));
        }
        var centre = Seen(false);
        var any = Seen(true);
        // The reference's quirk: a target no origin sees at all (the centre's) has no exposure to scale the accuracy by, so it keeps all of it; once the right origin sees part of it the cover applies.
        Assert.True(any.HitChance < centre.HitChance);
    }

    [Fact]
    public void TheCursorAtAnEmptyTileIsTheAccuracyAtTheDistanceToTheAimedVoxelAndAShotAtTheShooterShowsNothing()
    {
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: "accuracyAimed: 100\ntuAimed: 30\ndropoff: 10\naimRange: 3");
        var gun = Realistic(arena);
        var empty = Aim(arena, gun, x: 14, y: 12);
        var sight = arena.Battle.Sight();
        var origin = sight.OriginVoxel(new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(14, 12, 0)));
        var voxel = sight.AdjustTargetVoxelFromTileType(origin, arena.Tile(14, 12), arena.Soldier);
        var dx = origin.X - voxel.X;
        var dy = origin.Y - voxel.Y;
        var dz = origin.Z - voxel.Z;
        var distance = (int)((float)Math.Sqrt(dx * dx + dy * dy + dz * dz) - arena.Soldier.RadiusVoxels(arena.Rules)) / 16.0;
        var accuracy = Round(arena.Battle.FiringAccuracy(arena.Soldier, gun, BattleActionType.AimedShot) - Math.Max(distance - 3, 0) * 10);
        Assert.Equal(accuracy, empty.Accuracy);
        var self = Aim(arena, gun, x: 10, y: 10);
        Assert.Equal((0, 0), (self.Accuracy, self.HitChance));
    }

    [Fact]
    public void ThePastTheRangeShotShowsNothingAndAnArcingWeaponIgnoresTheCover()
    {
        var (far, _, _) = BattleLineOfFireTests.Armed(8, "accuracyAimed: 100\ntuAimed: 30\nmaxRange: 6");
        Assert.Equal(0, Aim(far, Realistic(far), x: 18).HitChance);
        // An arcing weapon is not affected by the cover (disableRA), a posted target shows what an open one does.
        var (open, _, _) = BattleLineOfFireTests.Armed(gun: "arcingShot: true\naccuracyAimed: 100\ntuAimed: 30");
        var (posted, _, _) = BattleLineOfFireTests.Armed(gun: "arcingShot: true\naccuracyAimed: 100\ntuAimed: 30");
        posted.Put(13, 10, 0, BattleTilePart.ObjectPart, Post);
        Assert.Equal(Aim(open, Realistic(open)).HitChance, Aim(posted, Realistic(posted)).HitChance);
    }

    // ---- the exposure's branches ----

    /// <summary>The alien's armor with the stand height and the float height (the unit rules' height may not exceed 25).</summary>
    private static Func<string, string> Alien(int height = 22, int floating = 0) => rules => BattleTestSupport.Replaced(rules,
        "  - type: SMALL_VEHICLE_ARMOR\n    size: 1\n    allowInv: false\n    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [3]\n    standHeight: 22",
        $"  - type: SMALL_VEHICLE_ARMOR\n    size: 1\n    allowInv: false\n    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [3]\n    floatHeight: {floating}\n    standHeight: {height}");

    /// <summary>The alien as a unit of armor size 2 (the 2x2 vehicle's armor).</summary>
    private static Func<string, string> BigAlien() => rules => BattleTestSupport.Replaced(rules, "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n", "  - type: ALIEN\n    armor: VEHICLE_ARMOR\n");

    /// <summary>
    /// What the simple mode counts of a view along the x axis, from the voxels the full scan exposed: every <paramref name="divider"/>-th voxel of the rows from the top down to the bottom
    /// (two apart) and the columns of the slice (the column j at <c>centreY + j - radius</c>); a line that reaches nothing is not counted.
    /// </summary>
    private static double Simplified(BattleSight sight, BattleUnit shooter, BattlePosition origin, IReadOnlyCollection<BattlePosition> exposed, int centreX, int centreY, int radius, int top, int bottom, int divider)
    {
        int total = 0, seen = 0;
        for (var height = top; height >= bottom; height -= 2)
            for (var j = 0; j <= 2 * radius; j++)
            {
                if ((height + j) % divider != 0) continue;
                var voxel = new BattlePosition(centreX, centreY + j - radius, height);
                if (sight.CalculateLineVoxel(origin, voxel, false, null, shooter) == BattleVoxelType.Empty) continue;
                total++;
                if (exposed.Contains(voxel)) seen++;
            }
        return (double)seen / total;
    }

    [Fact]
    public void ASliceOffsetThatIsNotANumberIsTheLowestIntegerAsTheReferencesBuildMakesIt()
    {
        Assert.Equal(int.MinValue, BattleSight.FloorToInt(double.NaN));
        Assert.Equal(int.MinValue, BattleSight.FloorToInt(double.PositiveInfinity));
        Assert.Equal(int.MinValue, BattleSight.FloorToInt(double.NegativeInfinity));
        Assert.Equal(int.MinValue, BattleSight.FloorToInt(3e10));
        Assert.Equal(2, BattleSight.FloorToInt(2.5));
        Assert.Equal(-1, BattleSight.FloorToInt(-0.5));
    }

    [Fact]
    public void ASumStoredInAPositionKeepsItsLowSixteenBitsAsAShortInteger()
    {
        Assert.Equal(168, BattleSight.Wrap16(168 + int.MinValue));
        Assert.Equal(168, BattleSight.Wrap16(unchecked(168 - int.MinValue)));
        Assert.Equal(-32768, BattleSight.Wrap16(32768));
        Assert.Equal(32767, BattleSight.Wrap16(-32769));
        Assert.Equal(-5, BattleSight.Wrap16(-5));
    }

    [Fact]
    public void AShooterStraightAboveItsTargetSeesEveryColumnAsTheColumnUnderIt()
    {
        // No horizontal distance: the slice offsets are not numbers (ADR 0047), which the reference's Sint16 store turns into the centre column itself: every column scans the centre column's rows 22 down to 2.
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
        var exposed = new List<BattlePosition>();
        var exposure = arena.Battle.Sight().CheckVoxelExposure(new BattlePosition(15 * 16 + 8, 10 * 16 + 8, 40), arena.Tile(15, 10), arena.Soldier, exposed, false);
        var columns = 2 * arena.Alien.RadiusVoxels(arena.Rules) + 1;
        Assert.Equal(1.0, exposure, 9);
        Assert.Equal(11 * columns, exposed.Count);
        Assert.All(exposed, voxel => Assert.Equal((15 * 16 + 8, 10 * 16 + 8), (voxel.X, voxel.Y)));
    }

    [Fact]
    public void AShooterStraightAboveAWallOverItsTargetScansTheCentreColumnForTheNearAndFarPointsToo()
    {
        // The slice offsets are not numbers, so the near and far points (the cylinder's top front and back) are the centre column's as well, by the Sint16 store (ADR 0047): a wall that fills the target's own tile (the peek distance 0, so the lines stopped at its top count) stops
        // the 99 lines of the cylinder and the two of the points, which each cover a voxel.
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun, global: "realisticAccuracy:\n  peekDistance: 0");
        arena.Put(15, 10, 0, BattleTilePart.ObjectPart, Wall);
        var exposed = new List<BattlePosition>();
        var covered = new List<BattlePosition>();
        var exposure = arena.Battle.Sight().CheckVoxelExposure(new BattlePosition(15 * 16 + 8, 10 * 16 + 8, 47), arena.Tile(15, 10), arena.Soldier, exposed, false, covered);
        Assert.Equal(0.0, exposure);
        Assert.Empty(exposed);
        Assert.Equal(11 * (2 * arena.Alien.RadiusVoxels(arena.Rules) + 1) + 2, covered.Count);
    }

    [Fact]
    public void AWallThatHidesTheCentreOfTheTopLeavesTheFarTopPointOfAShooterAboveVisible()
    {
        // Looking down from 35 the line to the far top point (3 voxels behind the centre) passes over the wall's top where the centre's do not: 0 + 0.05, the point being the unit's top at the far edge.
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
        arena.Put(14, 10, 0, BattleTilePart.ObjectPart, Wall);
        var exposed = new List<BattlePosition>();
        var covered = new List<BattlePosition>();
        var exposure = arena.Battle.Sight().CheckVoxelExposure(new BattlePosition(168, 168, 35), arena.Tile(15, 10), arena.Soldier, exposed, false, covered);
        Assert.Equal(0.05, exposure, 9);
        var radius = arena.Alien.RadiusVoxels(arena.Rules);
        Assert.Equal([new BattlePosition(15 * 16 + 8 + radius, 168, 22)], exposed);
        // Every line of the cylinder's 11 rows of columns is stopped by the wall, and so is the near top point's: one more covered voxel.
        Assert.Equal(11 * (2 * radius + 1) + 1, covered.Count);
    }

    [Fact]
    public void AWallThatHidesTheCentreOfTheBottomLeavesTheNearTopPointOfAShooterBelowVisible()
    {
        // A unit of height 3 on the second level, looked at from the level under it at 15: the line to the near top point (the first one tried from below) passes over the wall, the others do not.
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun, more: Alien(3));
        arena.Battle.SetTile(arena.Alien, new BattlePosition(15, 10, 1));
        arena.Put(14, 10, 0, BattleTilePart.ObjectPart, Wall);
        var exposed = new List<BattlePosition>();
        var exposure = arena.Battle.Sight().CheckVoxelExposure(new BattlePosition(168, 168, 15), arena.Tile(15, 10, 1), arena.Soldier, exposed, false);
        Assert.Equal(0.05, exposure, 9);
        var radius = arena.Alien.RadiusVoxels(arena.Rules);
        Assert.Equal([new BattlePosition(15 * 16 + 8 - radius, 168, 24 + 3)], exposed);
    }

    [Fact]
    public void AUnitOfOddHeightDoesNotScanTheTwoLowestVoxelsOfItsFloor()
    {
        // Height 21 on the floor: the rows are 21 down to 3 (the bottom is raised to 2 on a floor, TileEngine.cpp:2199), not down to 1. A low wall hides the row 3 of a look from 18 high.
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun, more: Alien(21));
        arena.Put(12, 10, 0, BattleTilePart.ObjectPart, LowWall);
        var exposed = new List<BattlePosition>();
        var exposure = arena.Battle.Sight().CheckVoxelExposure(new BattlePosition(168, 168, 18), arena.Tile(15, 10), arena.Soldier, exposed, false);
        Assert.Equal(9.0 / 10, exposure, 9);
        Assert.Equal(9 * 7, exposed.Count);
    }

    [Fact]
    public void AFloatingUnitOfEvenHeightScansAnExtraLayerAtItsBottom()
    {
        // Floating 4 with height 22: the rows 26 down to 6 and the extra layer 5 (TileEngine.cpp:2271), 12 in all; the low wall hides the lowest of a look from 14 high.
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun, more: Alien(22, 4));
        arena.Put(13, 10, 0, BattleTilePart.ObjectPart, LowWall);
        var exposed = new List<BattlePosition>();
        var exposure = arena.Battle.Sight().CheckVoxelExposure(new BattlePosition(168, 168, 14), arena.Tile(15, 10), arena.Soldier, exposed, false);
        Assert.Contains(exposed, voxel => voxel.Z == 26);
        Assert.DoesNotContain(exposed, voxel => voxel.Z == 5);
        Assert.InRange(exposure, 0.1, 0.9);
        Assert.Equal(exposed.Count / 7 / 12.0, exposure, 9);
    }

    [Fact]
    public void TheSimpleModeScansTheVoxelsADividerSelectsAndTheUnitsOfAnArmorSizeOfTwoUseFour()
    {
        // The divider is the radius (3) for a small unit: (height + column) % 3 == 0 of the rows 22 down to 2.
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
        arena.Put(13, 10, 0, BattleTilePart.ObjectPart, LowWall);
        var origin = new BattlePosition(168, 168, 18);
        var full = new List<BattlePosition>();
        var sight = arena.Battle.Sight();
        var all = sight.CheckVoxelExposure(origin, arena.Tile(15, 10), arena.Soldier, full, false);
        var simple = sight.CheckVoxelExposure(origin, arena.Tile(15, 10), arena.Soldier, null, true);
        Assert.Equal(Simplified(sight, arena.Soldier, origin, full, 248, 168, 3, 22, 2, 3), simple, 9);
        Assert.NotEqual(all, simple);
        // A unit of size 2: the radius is 15 and the divider 4, the centre of the unit 16 voxels from its tile's corner.
        var (big, _, _) = BattleLineOfFireTests.Armed(gun: Gun, more: BigAlien());
        big.Put(13, 11, 0, BattleTilePart.ObjectPart, LowWall);
        var bigOrigin = new BattlePosition(168, 176, 18);
        var bigFull = new List<BattlePosition>();
        var bigSight = big.Battle.Sight();
        var bigAll = bigSight.CheckVoxelExposure(bigOrigin, big.Tile(15, 10), big.Soldier, bigFull, false);
        var bigSimple = bigSight.CheckVoxelExposure(bigOrigin, big.Tile(15, 10), big.Soldier, null, true);
        Assert.All(bigFull, voxel => Assert.Equal(256, voxel.X));
        Assert.Equal(Simplified(bigSight, big.Soldier, bigOrigin, bigFull, 256, 176, 15, 22, 2, 4), bigSimple, 9);
        Assert.NotEqual(bigAll, bigSimple);
    }

    [Fact]
    public void AUnitWithoutARadiusDoesNotDivideByZeroInTheSimpleMode()
    {
        // The reference divides by the radius (0 here, undefined, ADR 0047): the port's divider is at least 1.
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun, more: rules => BattleTestSupport.Replaced(Alien()(rules), "loftempsSet: [3]\n    floatHeight: 0", "loftempsSet: [0]\n    floatHeight: 0"));
        Assert.Equal(0, arena.Alien.RadiusVoxels(arena.Rules)); // (a unit of no radius has no body to hit, so the share of its voxels reached is 0 of 0)
        Assert.True(double.IsNaN(arena.Battle.Sight().CheckVoxelExposure(new BattlePosition(168, 168, 18), arena.Tile(15, 10), arena.Soldier, null, true)));
    }

    [Fact]
    public void AUnitOfSizeTwoIsAimedAtFromItsCentreAndTheDistanceAndTheTableAreItsOwn()
    {
        var tables = new StringBuilder("\nhitChancesTable:\n");
        foreach (var (size, factor) in new[] { (1, 10), (2, 5) })
        {
            tables.Append(CultureInfo.InvariantCulture, $"  - unitSize: {size}\n    distances:\n");
            for (var row = 1; row <= 40; row++) tables.Append(CultureInfo.InvariantCulture, $"      {row}: [{string.Join(", ", Enumerable.Repeat(row * factor, 61))}]\n");
        }
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: "accuracyAimed: 100\ntuAimed: 30\ndropoff: 10\naimRange: 3", global: tables.ToString(), more: BigAlien());
        var gun = Realistic(arena);
        // The action's target is moved to the unit's centre tile: the origin of its tile (15, 10) and half of its size.
        var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(15, 10, 0));
        var origin = arena.Battle.Sight().OriginVoxel(action);
        Assert.Equal(new BattlePosition(16, 11, 0), action.Target);
        // The precise distance is to the box around the centre of the 2x2 tiles (256, 176) of radius 15.
        Assert.Equal(80 - 15, arena.Battle.Sight().DistanceToPositionPrecise(arena.Alien, new BattlePosition(256 + 80, 176, 5)));
        var view = Aim(arena, gun);
        var distance = (arena.Battle.Sight().DistanceToPositionPrecise(arena.Alien, origin) - arena.Soldier.RadiusVoxels(arena.Rules)) / 16.0;
        var accuracy = Round(arena.Battle.FiringAccuracy(arena.Soldier, gun, BattleActionType.AimedShot) - (distance - 3) * 10);
        Assert.Equal(accuracy, view.Accuracy);
        // The tables are by the unit's size: every row of the size 2's holds its distance times 5, the size 1's times 10.
        Assert.Equal(Math.Max(Round(distance), 1) * 5, view.HitChance);
    }

    [Fact]
    public void AnUnseenUnitOfSizeTwoIsAimedAtThroughTheTileOfItsCentreAfterTheOriginMovedTheTarget()
    {
        // Map::drawTerrain takes the target tile after getOriginVoxel, which moved the action's target to the tile of the centre of the unit on it: a 2x2 unit the player has not seen at (15, 10)
        // is aimed at as the empty tile (16, 11) (S19f2: the Cyberdisc of ufo-alien-base). A post on that tile makes the voxel differ from the floor of (15, 10).
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: "accuracyAimed: 100\ntuAimed: 30\ndropoff: 10\naimRange: 3", more: BigAlien());
        arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = true, RealisticCoverEfficiency = 3 };
        arena.Put(16, 11, 0, BattleTilePart.ObjectPart, BattleSightTests.Post);
        arena.Forget();
        var gun = GunOf(arena);
        Assert.False(arena.Alien.IsVisibleToPlayer(arena.Rules));
        var sight = arena.Battle.Sight();
        var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(15, 10, 0));
        var origin = sight.OriginVoxel(action);
        Assert.Equal(new BattlePosition(16, 11, 0), action.Target);
        var voxel = sight.AdjustTargetVoxelFromTileType(origin, arena.Tile(16, 11), arena.Soldier);
        Assert.NotEqual(voxel, sight.AdjustTargetVoxelFromTileType(origin, arena.Tile(15, 10), arena.Soldier));
        var dx = origin.X - voxel.X;
        var dy = origin.Y - voxel.Y;
        var dz = origin.Z - voxel.Z;
        var distance = (int)((float)Math.Sqrt(dx * dx + dy * dy + dz * dz) - arena.Soldier.RadiusVoxels(arena.Rules)) / 16.0;
        var accuracy = Round(arena.Battle.FiringAccuracy(arena.Soldier, gun, BattleActionType.AimedShot) - Math.Max(distance - 3, 0) * 10);
        Assert.Equal(accuracy, Aim(arena, gun).Accuracy);
    }

    [Fact]
    public void ANoLineOfSightPenaltyMultipliesTheAccuracyOfATileOutOfSight()
    {
        // The penalty is a double multiplication (an odd accuracy times 0.5 rounds up), applied to an empty tile behind a wall and not to one in the open.
        var penalized = "";
        for (var accuracy = 90; penalized.Length == 0; accuracy++)
        {
            var text = $"accuracyAimed: {accuracy}\ntuAimed: 30\ndropoff: 0\nnoLOSAccuracyPenalty: 50";
            var (probe, _, _) = BattleLineOfFireTests.Armed(gun: text);
            if (probe.Battle.FiringAccuracy(probe.Soldier, GunOf(probe), BattleActionType.AimedShot) % 2 == 1) penalized = text;
        }
        var (hidden, _, _) = BattleLineOfFireTests.Armed(gun: penalized);
        hidden.Put(12, 10, 0, BattleTilePart.ObjectPart, Wall);
        var hiddenGun = Realistic(hidden);
        var baseAccuracy = hidden.Battle.FiringAccuracy(hidden.Soldier, hiddenGun, BattleActionType.AimedShot);
        Assert.Equal(1, baseAccuracy % 2);
        Assert.Equal(Round(baseAccuracy * 0.5), Aim(hidden, hiddenGun, x: 14).Accuracy);
        var (open, _, _) = BattleLineOfFireTests.Armed(gun: penalized);
        Assert.Equal(baseAccuracy, Aim(open, Realistic(open), x: 14).Accuracy);
    }

    [Fact]
    public void ASprayTargetingActionIgnoresTheCoverAndTheSniperBonusAsAShotgunDoes()
    {
        // Map::drawTerrain: disableRA is a shotgun's, an arcing shot's or a spray's (action->sprayTargeting).
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Sniper);
        arena.Put(13, 10, 0, BattleTilePart.ObjectPart, BattleSightTests.Post);
        var gun = Realistic(arena);
        var normal = Aim(arena, gun);
        var spray = arena.Battle.AimAt(BattleResearchGate.Everything, arena.Soldier, gun, BattleAimKind.AimedShot, new BattlePosition(15, 10, 0), false, sprayTargeting: true);
        // The spray's number has neither the exposure scaling nor the bonus: it is the number of the same shot on open ground with the bonus option off.
        var (clear, _, _) = BattleLineOfFireTests.Armed(gun: Sniper);
        var open = Aim(clear, Realistic(clear, improvedAimed: false));
        Assert.Equal((open.Accuracy, open.HitChance), (spray.Accuracy, spray.HitChance));
        Assert.NotEqual(open.HitChance, normal.HitChance);
    }

    [Fact]
    public void AShotgunOnlyWithDirectPelletsIgnoresTheCoverAndTheSniperBonus()
    {
        int Chance(string clip, bool posted)
        {
            var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Sniper, clip: clip);
            if (posted) arena.Put(13, 10, 0, BattleTilePart.ObjectPart, Post);
            return Aim(arena, Realistic(arena)).HitChance;
        }
        // A pellet of a direct damage type: the cover and the bonus are off (the chance is the open one's, without the bonus), of an explosive one the realistic rules apply.
        Assert.Equal(Chance("shotgunPellets: 3", false), Chance("shotgunPellets: 3", true));
        Assert.True(Chance("damageType: 3\nshotgunPellets: 3", true) < Chance("damageType: 3\nshotgunPellets: 3", false));
        var (plain, _, _) = BattleLineOfFireTests.Armed(gun: Sniper, clip: "shotgunPellets: 3");
        var (without, _, _) = BattleLineOfFireTests.Armed(gun: Sniper);
        Assert.True(Aim(without, Realistic(without)).HitChance > Aim(plain, Realistic(plain)).HitChance);
    }

    [Fact]
    public void TheCoverEfficiencyOptionIsClampedToItsFiveSteps()
    {
        int Chance(int cover)
        {
            var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Gun);
            arena.Put(13, 10, 0, BattleTilePart.ObjectPart, Post);
            return Aim(arena, Realistic(arena, cover: cover)).HitChance;
        }
        Assert.Equal(Chance(4), Chance(9));
        Assert.Equal(Chance(0), Chance(-2));
    }

    [Fact]
    public void TheAccuracyOptionsReadTheirFixedValuesAndDefaults()
    {
        var defaults = BattleOptions.Default;
        Assert.True(defaults.RealisticImprovedAimed);
        Assert.False(defaults.RealisticImprovedLof);
        Assert.Equal(3, defaults.RealisticCoverEfficiency);
        var fixedValues = defaults.WithFixedUserOptions(new Dictionary<string, string>
        {
            ["battleRealisticImprovedAimed"] = "false",
            ["battleRealisticImprovedLof"] = "true",
            ["battleRealisticCoverEfficiency"] = "1",
        });
        Assert.False(fixedValues.RealisticImprovedAimed);
        Assert.True(fixedValues.RealisticImprovedLof);
        Assert.Equal(1, fixedValues.RealisticCoverEfficiency);
    }
}
