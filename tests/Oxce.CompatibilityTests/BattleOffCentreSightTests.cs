using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.TestSupport;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleSightTests;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S19a2: the sight's off-centre look (<c>TileEngine::visible</c> and <c>getSightOriginVoxel</c> with a target tile under
/// <c>battleRealisticAccuracy</c> and <c>oxceEnableOffCentreShooting</c>) on the flat arena of the sight tests: the soldier at (10, 10) facing east, the alien four tiles east.
/// </summary>
public sealed class BattleOffCentreSightTests
{
    private static bool SoldierSeesBehindAPost(bool realistic, bool offCentre)
    {
        var arena = Flat(distance: 4);
        arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = realistic, OffCentreShooting = offCentre };
        // A slit along the middle of the tile blocks the centre line only.
        arena.Put(11, 10, 0, BattleTilePart.ObjectPart, Post);
        arena.See();
        return Arena.Sees(arena.Soldier, arena.Alien);
    }

    [Fact]
    public void ASoldierSeesPastAPostFromBesideItsCentreOnlyWithBothOptions()
    {
        Assert.False(SoldierSeesBehindAPost(false, false));
        Assert.False(SoldierSeesBehindAPost(true, false));
        Assert.False(SoldierSeesBehindAPost(false, true));
        Assert.True(SoldierSeesBehindAPost(true, true));
    }

    [Fact]
    public void TheSightOriginTakesTheTilesCornerShiftedByTheDirectionOnlyWithBothOptions()
    {
        var arena = Flat(distance: 4);
        var target = arena.Tile(14, 10);
        var plain = arena.Battle.Sight().SightOriginVoxel(arena.Soldier);
        // Without the options the eye is the plain eye whatever the relative origin.
        Assert.Equal(plain, arena.Battle.Sight().SightOriginVoxel(arena.Soldier, target, BattleActionOrigin.Left));
        arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = true, OffCentreShooting = true };
        var sight = arena.Battle.Sight();
        // The soldier at tile (10, 10) looks east (direction 2); the left shift is (8, 5), the right one is the opposite direction's (8, 11), the centre (8, 8).
        Assert.Equal(plain with { X = 168, Y = 168 }, sight.SightOriginVoxel(arena.Soldier, target, BattleActionOrigin.Centre));
        Assert.Equal(plain with { X = 168, Y = 165 }, sight.SightOriginVoxel(arena.Soldier, target, BattleActionOrigin.Left));
        Assert.Equal(plain with { X = 168, Y = 171 }, sight.SightOriginVoxel(arena.Soldier, target, BattleActionOrigin.Right));
        // No target tile: the plain eye.
        Assert.Equal(plain, sight.SightOriginVoxel(arena.Soldier, -1, BattleActionOrigin.Left));
    }

    private static BattleSightTests.Arena OffCentre(bool both = true)
    {
        var arena = Flat(distance: 4);
        if (both) arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = true, OffCentreShooting = true };
        return arena;
    }

    private static BattlePosition Look(BattleSightTests.Arena arena, out bool seen)
    {
        seen = arena.Battle.Sight().LookAtUnit(arena.Soldier, arena.Tile(14, 10), out var origin, out _);
        return origin;
    }

    [Fact]
    public void TheLookUsesTheCentreEyeThenTheLeftThenTheRightAndKeepsTheOriginThatSaw()
    {
        var arena = OffCentre();
        var centre = arena.Battle.Sight().SightOriginVoxel(arena.Soldier);
        Assert.Equal(centre, Look(arena, out var seen));
        Assert.True(seen);
        // A post blocks the centre line only: both sides see past it and the left is tried first.
        arena.Put(11, 10, 0, BattleTilePart.ObjectPart, Post);
        arena.See();
        Assert.Equal(centre with { Y = 165 }, Look(arena, out seen));
        Assert.True(seen);
        // The centre and the right are blocked (the slab fills the rows from 6): the left sees.
        arena.Put(11, 10, 0, BattleTilePart.ObjectPart, SlabSouth);
        arena.See();
        Assert.Equal(centre with { Y = 165 }, Look(arena, out seen));
        Assert.True(seen);
        // The centre and the left are blocked (the slab fills the rows to 9): the right is tried after the left and sees.
        arena.Put(11, 10, 0, BattleTilePart.ObjectPart, SlabNorth);
        arena.See();
        Assert.Equal(centre with { Y = 171 }, Look(arena, out seen));
        Assert.True(seen);
        Assert.True(Arena.Sees(arena.Soldier, arena.Alien));
        // Without the options the same wall hides the alien.
        var plain = OffCentre(both: false);
        plain.Put(11, 10, 0, BattleTilePart.ObjectPart, SlabNorth);
        plain.See();
        Assert.Equal(centre, Look(plain, out seen));
        Assert.False(seen);
        Assert.False(Arena.Sees(plain.Soldier, plain.Alien));
    }

    [Fact]
    public void TheLookFromBothSidesFailsWhenNoOriginSeesAndLeavesTheLastOneTried()
    {
        var arena = OffCentre();
        arena.Put(11, 10, 0, BattleTilePart.ObjectPart, Wall);
        arena.See();
        Assert.Equal(arena.Battle.Sight().SightOriginVoxel(arena.Soldier) with { Y = 171 }, Look(arena, out var seen));
        Assert.False(seen);
    }

    [Fact]
    public void TheSightOriginScalesByTheSizesOfBothUnitsAndUsesTheTargetsCentre()
    {
        // A target of size 2 at (13, 11): its centre (14, 12) is 4 tiles east and 2 south of the soldier's tile, so the direction is south-east (3) where the
        // corner of its tile (3 east, 1 south) gives east (2); the shifts of direction 3 are (10, 6) left, (6, 10) right (direction 7).
        var arena = Flat(bigAlien: true);
        arena.Stand(arena.Alien, 13, 11, 6);
        arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = true, OffCentreShooting = true };
        var sight = arena.Battle.Sight();
        var plain = sight.SightOriginVoxel(arena.Soldier);
        var tile = arena.Tile(13, 11);
        Assert.Equal(plain with { X = 168, Y = 168 }, sight.SightOriginVoxel(arena.Soldier, tile, BattleActionOrigin.Centre));
        Assert.Equal(plain with { X = 170, Y = 166 }, sight.SightOriginVoxel(arena.Soldier, tile, BattleActionOrigin.Left));
        Assert.Equal(plain with { X = 166, Y = 170 }, sight.SightOriginVoxel(arena.Soldier, tile, BattleActionOrigin.Right));
        // A viewer of size 2 at (13, 11) looking at the soldier's tile (10, 10): the direction is west-north-west (6), whose shifts are (8, 11) left and,
        // opposite (2), (8, 5) right, each doubled from the tile's corner.
        var big = sight.SightOriginVoxel(arena.Alien);
        var soldierTile = arena.Tile(10, 10);
        Assert.Equal(big with { X = 13 * 16 + 16, Y = 11 * 16 + 16 }, sight.SightOriginVoxel(arena.Alien, soldierTile, BattleActionOrigin.Centre));
        Assert.Equal(big with { X = 13 * 16 + 16, Y = 11 * 16 + 22 }, sight.SightOriginVoxel(arena.Alien, soldierTile, BattleActionOrigin.Left));
        Assert.Equal(big with { X = 13 * 16 + 16, Y = 11 * 16 + 10 }, sight.SightOriginVoxel(arena.Alien, soldierTile, BattleActionOrigin.Right));
    }

    [Fact]
    public void TheShiftTablesGiveEveryDirectionItsLeftAndRightOrigin()
    {
        // Each direction from the soldier at (10, 10) to a target four tiles away: the left shift is the direction's (dirXshift, dirYshift), the right the opposite's.
        int[] shiftX = [5, 6, 8, 10, 11, 10, 8, 6];
        int[] shiftY = [8, 6, 5, 6, 8, 10, 11, 10];
        (int Dx, int Dy)[] steps = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];
        for (var direction = 0; direction < 8; direction++)
        {
            var arena = Flat(distance: 4);
            arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = true, OffCentreShooting = true };
            arena.Stand(arena.Alien, 10 + steps[direction].Dx * 4, 10 + steps[direction].Dy * 4, 6);
            var sight = arena.Battle.Sight();
            var plain = sight.SightOriginVoxel(arena.Soldier);
            var tile = arena.Tile(10 + steps[direction].Dx * 4, 10 + steps[direction].Dy * 4);
            var opposite = (direction + 4) % 8;
            Assert.Equal(plain with { X = 160 + shiftX[direction], Y = 160 + shiftY[direction] }, sight.SightOriginVoxel(arena.Soldier, tile, BattleActionOrigin.Left));
            Assert.Equal(plain with { X = 160 + shiftX[opposite], Y = 160 + shiftY[opposite] }, sight.SightOriginVoxel(arena.Soldier, tile, BattleActionOrigin.Right));
        }
    }

    private static UserOptions Applied(params (string Key, string Value)[] recommended) =>
        ModUserOptions.Apply(new InMemoryUserOptionsStore(), recommended.ToDictionary(static e => e.Key, static e => e.Value, StringComparer.Ordinal), new Dictionary<string, string>());

    private static BattleState Restored(BattleSightTests.Arena arena, UserOptions options)
    {
        arena.Forget();
        var restored = CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new SplitMix64RandomSource(3), BattleStartTests.TerrainFiles(Terrain), options);
        return BattleStartTests.Battle(restored);
    }

    [Fact]
    public void ALoadedBattleSeesWithTheOptionsOfTheLoadNotTheDefaults()
    {
        // SavedBattleGame::loadMapResources runs the lighting and the field of view under the global options, so a battle loaded under the two off-centre
        // options sees past the post from beside it and the same save under the defaults does not.
        var arena = Flat(distance: 4);
        arena.Put(11, 10, 0, BattleTilePart.ObjectPart, Post);
        var both = Restored(arena, Applied(("battleRealisticAccuracy", "true"), ("oxceEnableOffCentreShooting", "true")));
        Assert.True(both.Options.RealisticAccuracy && both.Options.OffCentreShooting);
        Assert.Contains(arena.Alien.Id, both.Units.Single(unit => unit.Id == arena.Soldier.Id).VisibleUnits);
        var defaults = Restored(arena, UserOptions.Defaults);
        Assert.DoesNotContain(arena.Alien.Id, defaults.Units.Single(unit => unit.Id == arena.Soldier.Id).VisibleUnits);
        // One of the two is not enough.
        var one = Restored(arena, Applied(("battleRealisticAccuracy", "true")));
        Assert.DoesNotContain(arena.Alien.Id, one.Units.Single(unit => unit.Id == arena.Soldier.Id).VisibleUnits);
    }

    [Fact]
    public void ALoadedBattleSeesByAUnitsTurretUnderTheStrafeOptionOfTheLoad()
    {
        var arena = Flat(distance: 4);
        arena.Soldier.TurretType = 0;
        arena.Soldier.DirectionTurret = 6;
        var strafing = Restored(arena, Applied(("strafe", "true")));
        Assert.DoesNotContain(arena.Alien.Id, strafing.Units.Single(unit => unit.Id == arena.Soldier.Id).VisibleUnits);
        var defaults = Restored(arena, UserOptions.Defaults);
        Assert.Contains(arena.Alien.Id, defaults.Units.Single(unit => unit.Id == arena.Soldier.Id).VisibleUnits);
    }

    [Fact]
    public void AModsFixedValuesOfTheTwoOptionsAreReadEachOnItsOwnAndRefuseNothing()
    {
        foreach (var key in new[] { "battleRealisticAccuracy", "oxceEnableOffCentreShooting" })
        {
            var read = BattleOptions.Default.WithFixedUserOptions(new Dictionary<string, string> { [key] = "true" });
            Assert.Equal(key == "battleRealisticAccuracy" ? (true, false) : (false, true), (read.RealisticAccuracy, read.OffCentreShooting));
            Assert.Null(read.UnportedOption); // (S19b5 ported the last readers: the battle plays under either)
        }
        var off = BattleOptions.Default.WithFixedUserOptions(new Dictionary<string, string> { ["battleRealisticAccuracy"] = "false", ["oxceEnableOffCentreShooting"] = "no" });
        Assert.False(off.RealisticAccuracy || off.OffCentreShooting);
        Assert.Null(off.UnportedOption);
    }
}
