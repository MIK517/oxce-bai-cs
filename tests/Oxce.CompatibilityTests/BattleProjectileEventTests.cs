using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 3 S5: what a shot and a throw tell the client (<see cref="UnitFired.Look"/>, <see cref="UnitFired.Covers"/>, the fire sound, <see cref="UnitPelletLanded"/>) and the obstacles of one without a
/// line of fire, on the flat arena of the shooting tests (the soldier at (10, 10) facing east, the alien five tiles east).
/// </summary>
public sealed class BattleProjectileEventTests
{
    private const string Rifle = "costAimed: {time: 30}\ncostSnap: {time: 20}\ncostAuto: {time: 40}\naccuracyAimed: 100\naccuracySnap: 100\naccuracyAuto: 100";
    private const string Bullet = "power: 10\ndamageType: 1\ndamageAlter: {RandomType: 3}";

    private static UnitFired Shoot(Arena arena, BattleItem gun, BattleAimKind kind = BattleAimKind.AimedShot, int x = 15, int y = 10)
    {
        Assert.Null(BattleShootingTests.Fire(arena, gun, kind, x, y));
        return arena.Battle.Events.Drain().OfType<UnitFired>().First();
    }

    // ---- the look ----

    [Fact]
    public void TheLookIsTheAmmunitionsWithTheWeaponsWhereItHasNone()
    {
        var weapon = "\nbulletSprite: 3\nbulletSpeed: 4\nvaporColorSurface: 7\nvaporDensitySurface: 8\nvaporProbabilitySurface: 9";
        var (arena, gun, _) = BattleShootingTests.Load(gun: Rifle + weapon, clip: Bullet + "\nbulletSprite: 2\nbulletSpeed: -9\nvaporColorSurface: 1\nvaporDensitySurface: 2\nvaporProbabilitySurface: 30");
        var own = Shoot(arena, gun).Look!;
        // A bullet has 35 particle frames; both speeds count, each sum at least 1.
        Assert.Equal(new BattleProjectileLook(70, "", -9, 4, 1, 2, 30, true, false, true) { WeaponType = "GUN", AmmoType = "CLIP" }, own);
        Assert.Equal(5, own.SpeedAt(6, 0));
        Assert.Equal(1 + 4, own.SpeedAt(1, 20));
        Assert.Equal(20 - 9 + 4, own.SpeedAt(20, 0));

        // "None" is -1 for the sprite, the colour and the density, and 5 for the probability; a density of 0 is a value.
        var (bare, bareGun, _) = BattleShootingTests.Load(gun: Rifle + weapon, clip: Bullet + "\nvaporDensitySurface: -1\nvaporProbabilitySurface: 5");
        Assert.Equal(new BattleProjectileLook(105, "", 0, 4, 7, 8, 9, true, false, true) { WeaponType = "GUN", AmmoType = "CLIP" }, Shoot(bare, bareGun).Look);
        var (unset, unsetGun, _) = BattleShootingTests.Load(gun: Rifle + weapon);
        Assert.Equal(new BattleProjectileLook(105, "", 0, 4, 7, 0, 15, true, false, true) { WeaponType = "GUN", AmmoType = "CLIP" }, Shoot(unset, unsetGun).Look);
    }

    [Fact]
    public void TheVapourInTheDepthsIsNotTheSurfaces()
    {
        var (arena, gun, _) = BattleShootingTests.Load(clip: Bullet + "\nvaporColor: 4\nvaporDensity: 5\nvaporProbability: 6\nvaporColorSurface: 1\nvaporDensitySurface: 2\nvaporProbabilitySurface: 3");
        arena.Battle.Depth = 2;
        var look = Shoot(arena, gun).Look!;
        Assert.Equal((4, 5, 6), (look.VaporColor, look.VaporDensity, look.VaporProbability));
    }

    [Fact]
    public void ASelfFedWeaponCountsItsOwnSpeedOnce()
    {
        static BattleProjectileLook LookOf(string gunKeys)
        {
            var (arena, gun, _) = BattleShootingTests.Load(gun: Rifle + gunKeys);
            var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(15, 10, 0));
            return new BattleProjectile(arena.Battle, arena.Rules, action, arena.Soldier.RequiredPosition, new BattlePosition(248, 168, 11)).LookOf(gun, gun, true);
        }

        Assert.Equal(6 + 3, LookOf("\nbulletSpeed: 3").SpeedAt(6, 0));
        Assert.Equal(6, LookOf("").SpeedAt(6, 0));
    }

    [Fact]
    public void AShotIsReversedByItsTargetVoxelAgainstItsTileAndTheActionSaysWhetherTheCameraFollows()
    {
        var (arena, gun, _) = BattleShootingTests.Load(gun: Rifle + "\nconfAuto: {followProjectiles: false}");
        Assert.True(Shoot(arena, gun).Look!.CameraFollows);
        Assert.False(Shoot(arena, gun, BattleAimKind.AutoShot).Look!.CameraFollows);
        // The reference compares the voxel with the tile, so a shot to the west is reversed too, but for one at the map's very corner.
        var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, new BattlePosition(0, 0, 0));
        bool Reversed(int x, int y) => new BattleProjectile(arena.Battle, arena.Rules, action, arena.Soldier.RequiredPosition, new BattlePosition(x, y, 11)).LookOf(gun, gun, true).Reversed;
        Assert.True(Reversed(24, 8));
        Assert.True(Reversed(12, 8));
        Assert.False(Reversed(11, 8));
    }

    [Fact]
    public void AThrowShowsItsItemAndHasTheThrowsSpeedAndTheModsSounds()
    {
        var (arena, grenade) = BattleThrowingTests.Load("bulletSprite: 4\nfireSound: 5\nvaporColorSurface: 3");
        Assert.Null(arena.Battle.ThrowAction(arena.Soldier.Id, grenade.Id, new BattlePosition(15, 10, 0), false));
        var thrown = Assert.Single(arena.Battle.Events.Drain().OfType<UnitFired>());
        Assert.Equal(new BattleProjectileLook(-1, "GRENADE", 0, 0, -1, 0, 0, true, false, true), thrown.Look);
        Assert.Equal((6, 9), (thrown.Look!.SpeedAt(6, 0), thrown.Look.SpeedAt(6, 9)));
        Assert.Null(thrown.Roll);
        Assert.True(thrown.IsLast);
        // The throw is heard from the unit and the drop from where the item lands, whichever sounds the item has.
        Assert.Equal((new BattleSound(39, 0), new BattleSound(38, 5)), (thrown.FireSound, thrown.LandingSound));
        Assert.Equal(thrown.Trajectory.Count, thrown.Covers.Count);
    }

    /// <summary>noMoreShotsToShoot, with which the unit lowers its weapon: the burst's last shot, or the one with the last round.</summary>
    [Theory]
    [InlineData(10, new[] { false, false, true })]
    [InlineData(2, new[] { false, true })]
    public void TheLastShotOfABurstSaysSo(int rounds, bool[] last)
    {
        var (arena, gun, clip) = BattleShootingTests.Load(gun: Rifle);
        clip.AmmoQuantity = rounds;
        Assert.Null(BattleShootingTests.Fire(arena, gun, BattleAimKind.AutoShot));
        Assert.Equal(last, arena.Battle.Events.Drain().OfType<UnitFired>().Select(static shot => shot.IsLast));
    }

    // ---- the sound ----

    [Fact]
    public void TheSoundIsOneOfTheAmmunitionsElseOfTheWeaponsAndLeavesTheGamesStreamAlone()
    {
        static (int Sound, ulong State) Heard(string gunKeys, string clipKeys, ulong seed = 1)
        {
            var (arena, gun, _) = BattleShootingTests.Load(gun: Rifle + gunKeys, clip: Bullet + clipKeys);
            var random = new SplitMix64RandomSource(seed);
            arena.Battle.Random = random;
            // The equipment of a unit that comes later is picked from this one.
            var seedless = new ScriptedDraws();
            arena.Battle.Seedless = seedless;
            var sound = Shoot(arena, gun).FireSound?.Index ?? -1;
            Assert.Empty(seedless.Calls);
            return (sound, random.State);
        }

        var silent = Heard("", "");
        Assert.Equal(-1, silent.Sound);
        var picked = new HashSet<int>();
        for (var seed = 1UL; seed <= 10; seed++)
        {
            var heard = Heard("\nfireSound: 10", "\nfireSound: [11, 12, 13]", seed);
            Assert.Equal(Heard("", "", seed).State, heard.State);
            picked.Add(heard.Sound);
        }
        Assert.Equal([11, 12, 13], picked.Order());
        Assert.Equal((10, silent.State), Heard("\nfireSound: 10", ""));
        // A single -1 stays in the ammunition's list and is no sound either, so the weapon's is played.
        Assert.Equal((10, silent.State), Heard("\nfireSound: 10", "\nfireSound: -1"));
        var weapons = Heard("\nfireSound: [11, 12]", "\nfireSound: -1");
        Assert.Equal(silent.State, weapons.State);
        Assert.InRange(weapons.Sound, 11, 12);
        Assert.Equal((-1, silent.State), Heard("\nfireSound: -1", "\nfireSound: -1"));
    }

    /// <summary>A save holds the state of the game's stream and nothing of the sounds, so a battle that has fired and its reload pick the same ones from there.</summary>
    [Fact]
    public void ABattleThatHasFiredPicksTheSoundsThatAFreshOneWithTheSameStreamDoes()
    {
        static List<int> Heard(bool firedBefore)
        {
            var (arena, gun, _) = BattleShootingTests.Load(gun: Rifle, clip: Bullet + "\nfireSound: [11, 12, 13, 14, 15]");
            if (firedBefore) Shoot(arena, gun);
            var sounds = new List<int>();
            for (var seed = 1UL; seed <= 8; seed++)
            {
                arena.Battle.Random = new SplitMix64RandomSource(seed);
                arena.Soldier.TimeUnits = 60;
                sounds.Add(Shoot(arena, gun, x: 10, y: 15).FireSound?.Index ?? -1);
            }
            return sounds;
        }

        var fresh = Heard(false);
        Assert.True(fresh.Distinct().Count() > 1);
        Assert.Equal(fresh, Heard(true));
    }

    // ---- the voxels ----

    [Fact]
    public void AShadowFallsOnTheFirstThingUnderTheVoxel()
    {
        var arena = Flat(soldierHeight: 30);
        var sight = arena.Battle.Sight();
        var none = new HashSet<int>();
        int Shade(int x, int y, int z, HashSet<int>? items = null) => sight.CastedShade(new BattlePosition(x * 16 + 8, y * 16 + 8, z), items ?? none);
        var floor = Shade(12, 12, 20);
        Assert.InRange(floor, 0, 2);
        arena.Put(13, 12, 0, BattleTilePart.ObjectPart, LowWall);
        Assert.Equal(11, Shade(13, 12, 20)); // the lower 12 voxels
        Assert.Equal(5, Shade(13, 12, 5)); // inside it, its own height
        // From the empty level above it falls through to the same place, and with nothing below to the ground of the map.
        Assert.Equal(11, Shade(13, 12, 40));
        arena.Clear(14, 12, 0, BattleTilePart.Floor);
        Assert.Equal(0, Shade(14, 12, 40));
        // The soldier, 30 tall, reaches six voxels into the level above. A tile with nothing in it is passed whole, so its shadow is at that tile's bottom; an item or smoke there ends that.
        Assert.Equal(24, Shade(10, 10, 40));
        var top = Shade(10, 10, 40, [arena.Tile(10, 10, 1)]);
        Assert.InRange(top, 25, 30);
        var above = new BattlePosition(168, 168, 40);
        Assert.Equal(24, sight.CoversOf([above])[0].ShadowZ);
        arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE"), new BattlePosition(10, 10, 1));
        Assert.Equal(top, sight.CoversOf([above])[0].ShadowZ);
        arena.Map.SetSmoke(arena.Tile(10, 10, 1), 5);
        Assert.Equal(top, Shade(10, 10, 40));
    }

    [Fact]
    public void AVoxelIsCoveredByAnObjectUpToTheTopOfItsLevelOnTheDiagonalToTheViewer()
    {
        var (arena, _, _) = BattleShootingTests.Load();
        var sight = arena.Battle.Sight();
        bool Uncovered(int z) => sight.IsVoxelUncovered(new BattlePosition(20 * 16 + 8, 20 * 16 + 8, z));
        Assert.True(Uncovered(5));
        // An object of the next tile south-east covers it: the look rises 16 voxels from z 8 and goes as many to the south and east. From z 14 it ends before it leaves the tile.
        arena.Put(21, 21, 0, BattleTilePart.ObjectPart, Wall);
        Assert.False(Uncovered(5));
        Assert.True(Uncovered(14));
        arena.Clear(21, 21, 0, BattleTilePart.ObjectPart);
        // Only an object covers, not a wall.
        arena.Put(21, 21, 0, BattleTilePart.WestWall, Wall);
        Assert.True(Uncovered(5));
        arena.Clear(21, 21, 0, BattleTilePart.WestWall);
        // In its own tile the look starts three voxels up: over the low wall it is free, and within three voxels of the level's top nothing is asked.
        arena.Put(20, 20, 0, BattleTilePart.ObjectPart, LowWall);
        Assert.False(Uncovered(8));
        Assert.True(Uncovered(9));
        arena.Put(20, 20, 0, BattleTilePart.ObjectPart, Wall);
        Assert.False(Uncovered(20));
        Assert.True(Uncovered(21));
    }

    [Fact]
    public void EachVoxelOfAShotHasItsShadowAndWhatCoversIt()
    {
        var (arena, gun, _) = BattleShootingTests.Load();
        arena.Put(13, 11, 0, BattleTilePart.ObjectPart, Wall); // beside the line, to the viewer's side of it
        arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE"), new BattlePosition(12, 10, 0));
        var fired = Shoot(arena, gun);
        var sight = arena.Battle.Sight();
        Assert.Equal(fired.Trajectory.Count, fired.Covers.Count);
        for (var index = 0; index < fired.Covers.Count; index++)
        {
            var voxel = fired.Trajectory[index];
            var shadow = sight.CastedShade(voxel, new HashSet<int> { arena.Tile(12, 10) });
            Assert.Equal(new BattleVoxelCover(shadow, sight.IsVoxelUncovered(voxel with { Z = shadow }), sight.IsVoxelUncovered(voxel)), fired.Covers[index]);
        }
        // The shadow runs along the floor, and the wall hides it (not the bullet, which flies near the level's top) where the diagonal meets it.
        Assert.Contains(fired.Covers, static cover => !cover.ShadowShown);
        Assert.Contains(fired.Covers, static cover => cover.ShadowShown && cover.Shown);
        Assert.All(fired.Covers.SkipLast(2), static cover => Assert.InRange(cover.ShadowZ, 0, 2));
    }

    // ---- the pellets ----

    [Fact]
    public void EachFurtherPelletThatHitsIsToldBeforeItsHit()
    {
        var (arena, gun, clip) = BattleShootingTests.Load(clip: Bullet + "\nshotgunPellets: 3\nshotgunBehavior: 1\nshotgunSpread: 0\nhitAnimation: 6\nhitAnimFrames: 4");
        Assert.Null(BattleShootingTests.Fire(arena, gun));
        var events = arena.Battle.Events.Drain();
        Assert.True(Assert.Single(events.OfType<UnitFired>()).Look!.Instant);
        var pellets = events.OfType<UnitPelletLanded>().ToArray();
        Assert.Equal(2, pellets.Length);
        Assert.All(pellets, pellet => Assert.Equal((arena.Soldier.Id, gun.Id, clip.Id, 4, 6, 4), (pellet.UnitId, pellet.ItemId, pellet.AmmoItemId, pellet.Impact, pellet.Sprite, pellet.Frames)));
        Assert.All(pellets, pellet => Assert.Equal(new BattlePosition(15, 10, 0), BattleGeometry.TileOfVoxel(pellet.Voxel)));
        foreach (var pellet in pellets) Assert.IsType<UnitHit>(events[events.ToList().IndexOf(pellet) + 1]);
    }

    // ---- no line of fire ----

    private static readonly BattlePosition North = new(10, 5, 0);

    /// <summary>The alien stands five tiles north, so that a shot at it turns the soldier first, behind something at (10, 7).</summary>
    internal static (Arena Arena, BattleItem Gun) Blocked(Action<Arena> block)
    {
        var (arena, gun, _) = BattleShootingTests.Load();
        arena.Stand(arena.Alien, North.X, North.Y, 4);
        block(arena);
        arena.See();
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, true);
        arena.Map.SetDiscovered(arena.Tile(10, 5), BattleTilePart.Floor, true, BattleFaction.Player);
        return (arena, gun);
    }

    private static BattleAimView Aim(Arena arena, BattleItem item, BattleAimKind kind, BattlePosition target) =>
        arena.Battle.AimView(BattleResearchGate.Everything, BattleViewer.LocalPlayer, arena.Soldier.Id, item.Id, kind, target, false)!;

    private static UnitAttackStopped Stop(Arena arena, BattleItem gun)
    {
        arena.Battle.Events.Clear();
        Assert.Null(BattleShootingTests.Fire(arena, gun, x: North.X, y: North.Y));
        return Assert.Single(arena.Battle.Events.Drain().OfType<UnitAttackStopped>());
    }

    [Fact]
    public void AShotWithoutALineOfFireTellsThePartThatStoppedItAndTheAimQueryTheSame()
    {
        var (arena, gun) = Blocked(static arena => arena.Put(10, 7, 0, BattleTilePart.ObjectPart, Wall));
        var wall = new BattleObstacleView(new BattlePosition(10, 7, 0), BattleTilePart.ObjectPart);
        var stopped = Stop(arena, gun);
        Assert.Equal("STR_NO_LINE_OF_FIRE", stopped.Reason);
        Assert.Equal([wall], stopped.Obstacles);
        var view = Aim(arena, gun, BattleAimKind.AimedShot, North);
        Assert.False(view.HasLineOfFire);
        Assert.Equal([wall], view.Obstacles);
        // Now that it faces the target the same shot is refused, with no event: the query is what shows it.
        Assert.NotNull(BattleShootingTests.Fire(arena, gun, x: North.X, y: North.Y));
        Assert.Empty(arena.Battle.Events.Drain());
        // In the open there is nothing to show.
        var open = Aim(arena, gun, BattleAimKind.AimedShot, new BattlePosition(10, 8, 0));
        Assert.True(open.HasLineOfFire);
        Assert.Empty(open.Obstacles);
        // Nor when the first lines met cover and a later one passed over it.
        var (half, halfGun) = Blocked(static arena => arena.Put(10, 7, 0, BattleTilePart.ObjectPart, LowWall));
        half.Soldier.Kneeled = true;
        half.Soldier.SetDirection(0);
        var met = new List<BattleObstacle>();
        half.Battle.ChooseTargetVoxel(new BattleAimAction(half.Soldier, BattleActionType.AimedShot, halfGun, North), half.Soldier.RequiredPosition, obstacles: met);
        Assert.NotEmpty(met);
        var over = Aim(half, halfGun, BattleAimKind.AimedShot, North);
        Assert.True(over.HasLineOfFire);
        Assert.Empty(over.Obstacles);
    }

    [Fact]
    public void AnObstacleTheSideDoesNotKnowIsLeftOut()
    {
        var (arena, gun) = Blocked(static arena => arena.Put(10, 7, 0, BattleTilePart.ObjectPart, Wall));
        var tile = arena.Tile(10, 7);
        arena.Soldier.SetDirection(0);
        arena.Map.SetDiscovered(tile, BattleTilePart.Floor, false, BattleFaction.Player);
        var view = Aim(arena, gun, BattleAimKind.AimedShot, North);
        Assert.False(view.HasLineOfFire);
        Assert.Empty(view.Obstacles);
    }

    [Fact]
    public void AUnitInTheWayIsAnObstacleOnlyWhenItIsSeen()
    {
        var blocker = 0;
        var (arena, gun) = Blocked(arena =>
        {
            blocker = BattleItemUseTests.Extra(arena, BattleFaction.Hostile, 10, 7).Id;
        });
        arena.Soldier.SetDirection(0);
        var unit = arena.Battle.Units.First(unit => unit.Id == blocker);
        arena.Battle.SetSpotted(unit, BattleFaction.Player, true);
        var seen = Aim(arena, gun, BattleAimKind.AimedShot, North);
        Assert.False(seen.HasLineOfFire);
        Assert.Contains(new BattleObstacleView(new BattlePosition(10, 7, 0), null, blocker), seen.Obstacles);
        arena.Battle.SetSpotted(unit, BattleFaction.Player, false);
        Assert.DoesNotContain(Aim(arena, gun, BattleAimKind.AimedShot, North).Obstacles, static obstacle => obstacle.Part is null);
    }

    [Fact]
    public void AThrowThatNoArcCarriesTellsWhatStoppedItsArcs()
    {
        var (arena, grenade) = BattleThrowingTests.Load();
        arena.Stand(arena.Alien, 15, 11, 6);
        for (var y = 0; y < 30; y++)
            for (var z = 0; z < arena.Map.Height; z++)
            {
                arena.Put(13, y, z, BattleTilePart.ObjectPart, Wall);
                arena.Map.SetDiscovered(arena.Tile(13, y, z), BattleTilePart.Floor, true, BattleFaction.Player);
            }
        var view = Aim(arena, grenade, BattleAimKind.Throw, new BattlePosition(15, 11, 0));
        Assert.False(view.HasLineOfFire);
        // The arcs pass the wall in one tile; the straight lines to the alien's sides, which the reference tries for a throw too, also in the next.
        Assert.Equal([10, 11], view.Obstacles.Where(static obstacle => obstacle.Position.Z == 0).Select(static obstacle => obstacle.Position.Y).Order());
        Assert.All(view.Obstacles, static obstacle => Assert.Equal((13, BattleTilePart.ObjectPart), (obstacle.Position.X, obstacle.Part)));
        Assert.Equal(view.Obstacles.Count, view.Obstacles.Distinct().Count());
        arena.Soldier.SetDirection(0); // a turn comes first, so the stop is an event
        Assert.Null(arena.Battle.ThrowAction(arena.Soldier.Id, grenade.Id, new BattlePosition(15, 11, 0), false));
        var stopped = Assert.Single(arena.Battle.Events.Drain().OfType<UnitAttackStopped>());
        Assert.Equal("STR_UNABLE_TO_THROW_HERE", stopped.Reason);
        Assert.Equal(view.Obstacles, stopped.Obstacles);
    }

    [Fact]
    public void AThrowsObstaclesAndArcsAreFoundFromTheOriginTheStraightLineLeaves()
    {
        // The slab beside the thrower stops the centre's straight line and all its arcs; the right origin's line passes it, and its arcs go over it.
        static (Arena Arena, BattleItem Grenade) Beside(bool offCentre, bool roof)
        {
            var (arena, grenade) = BattleThrowingTests.Load();
            arena.Battle.Options = arena.Battle.Options with { OffCentreShooting = offCentre };
            arena.Put(11, 10, 0, BattleTilePart.ObjectPart, SlabNorth);
            if (roof) for (var x = 10; x <= 15; x++) arena.Put(x, 10, 1, BattleTilePart.Floor, Wall);
            for (var z = 0; z < 2; z++)
                foreach (var part in new[] { BattleTilePart.Floor, BattleTilePart.ObjectPart }) arena.Map.SetDiscovered(arena.Tile(11, 10, z), part, true, BattleFaction.Player);
            return (arena, grenade);
        }

        var target = new BattlePosition(15, 10, 0);
        foreach (var offCentre in new[] { false, true })
        {
            var (open, thrown) = Beside(offCentre, roof: false);
            Assert.Equal(offCentre, Aim(open, thrown, BattleAimKind.Throw, target).HasLineOfFire);
            Assert.Equal(offCentre, open.Battle.ThrowAction(open.Soldier.Id, thrown.Id, target, false) is null);
        }
        // Under a roof no origin has an arc, and the right one's are stopped by the roof too.
        var (arena, grenade) = Beside(offCentre: true, roof: true);
        var view = Aim(arena, grenade, BattleAimKind.Throw, target);
        Assert.False(view.HasLineOfFire);
        Assert.Contains(new BattleObstacleView(new BattlePosition(11, 10, 1), BattleTilePart.Floor), view.Obstacles);
        arena.Soldier.SetDirection(0); // a turn comes first, so the stop is an event
        Assert.Null(arena.Battle.ThrowAction(arena.Soldier.Id, grenade.Id, target, false));
        Assert.Equal(view.Obstacles, Assert.Single(arena.Battle.Events.Drain().OfType<UnitAttackStopped>()).Obstacles);
    }

    [Fact]
    public void AnArcingShotThatNoArcCarriesTellsWhatStoppedItsArcs()
    {
        var (arena, gun, _) = BattleShootingTests.Load(gun: Rifle + "\narcingShot: true");
        arena.Stand(arena.Alien, 15, 11, 6);
        for (var y = 0; y < 30; y++)
            for (var z = 0; z < arena.Map.Height; z++)
            {
                arena.Put(13, y, z, BattleTilePart.ObjectPart, Wall);
                arena.Map.SetDiscovered(arena.Tile(13, y, z), BattleTilePart.Floor, true, BattleFaction.Player);
            }
        var view = Aim(arena, gun, BattleAimKind.AimedShot, new BattlePosition(15, 11, 0));
        Assert.False(view.HasLineOfFire);
        Assert.NotEmpty(view.Obstacles);
        Assert.All(view.Obstacles, static obstacle => Assert.Equal((13, BattleTilePart.ObjectPart), (obstacle.Position.X, obstacle.Part)));
        arena.Soldier.SetDirection(0); // a turn comes first, so the stop is an event
        Assert.Null(BattleShootingTests.Fire(arena, gun, x: 15, y: 11));
        var stopped = Assert.Single(arena.Battle.Events.Drain().OfType<UnitAttackStopped>());
        Assert.Equal("STR_NO_TRAJECTORY", stopped.Reason);
        Assert.Equal(view.Obstacles, stopped.Obstacles);
    }

    [Fact]
    public void ABerserkUnitsArcingShotWithoutAnArcTellsWhatStoppedIt()
    {
        List<ICampaignEvent> Berserk(bool known)
        {
            var arena = BattlePanicTests.Make(gun: "tuSnap: 60\naccuracySnap: 100\narcingShot: true", soldierExtra: known ? "" : "    visibilityAtDay: 2\n");
            BattlePanicTests.Arm(arena);
            arena.See();
            for (var y = 0; y < 30; y++)
                for (var z = 0; z < arena.Map.Height; z++)
                {
                    arena.Put(13, y, z, BattleTilePart.ObjectPart, Wall);
                    arena.Map.SetDiscovered(arena.Tile(13, y, z), BattleTilePart.Floor, known, BattleFaction.Player);
                }
            return BattlePanicTests.Panic(arena, arena.Soldier, BattleUnitStatus.Berserk, 60);
        }

        var events = Berserk(known: true);
        Assert.Empty(events.OfType<UnitFired>());
        var stopped = Assert.Single(events.OfType<UnitAttackStopped>());
        Assert.Equal((BattleAimKind.SnapShot, ""), (stopped.Kind, stopped.Reason)); // no message is shown while the panics run
        Assert.NotEmpty(stopped.Obstacles);
        Assert.All(stopped.Obstacles, static obstacle => Assert.Equal((13, BattleTilePart.ObjectPart), (obstacle.Position.X, obstacle.Part)));
        Assert.Empty(Berserk(known: false).OfType<UnitAttackStopped>());
    }

    [Fact]
    public void AShotStoppedBeforeItIsAimedHasNoObstacles()
    {
        var (arena, gun) = Blocked(static arena => arena.Put(10, 7, 0, BattleTilePart.ObjectPart, Wall));
        arena.Soldier.TimeUnits = arena.Soldier.TurnCost(arena.Rules);
        var stopped = Stop(arena, gun);
        Assert.Equal("STR_NOT_ENOUGH_TIME_UNITS", stopped.Reason);
        Assert.Empty(stopped.Obstacles);
    }
}
