using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>What of <c>Map::drawTerrain</c> and <c>Map::animate</c> shows a shot or a throw (<c>Projectile</c>, <c>Particle</c>; Phase 8 branch 3 S20).</summary>
public sealed partial class BattleMapTerrainTests
{
    private const int BulletFrame = 35;

    /// <summary>A bullet that flies a voxel a call with the options' defaults, or six with <c>AmmoSpeed</c> 0; the camera stays.</summary>
    private static readonly BattleProjectileLook Bullet = new(BulletFrame, "", -5, 0, -1, 0, 0, Reversed: false, Instant: false, CameraFollows: false);

    private static readonly BattleVoxelCover Open = new(2, true, true);

    private readonly record struct Drawn(IndexedSurface Sprite, BattlePosition Voxel, int Shade = 0, int Color = 0, int CenterX = 1, int CenterY = 1);

    private static UnitFired Flight(BattleProjectileLook look, BattlePosition[] way, BattleVoxelCover? cover = null) =>
        new(1, 2, 3, BattleAimKind.SnapShot, way, 5) { Look = look, Covers = [.. way.Select(_ => cover ?? Open)] };

    /// <summary>A way of voxels east from a voxel.</summary>
    private static BattlePosition[] East(int count, int x = 16, int y = 24, int z = 12) => [.. Enumerable.Range(0, count).Select(step => new BattlePosition(x + step, y, z))];

    private static Projectile Fly(Map map, UnitFired shot, int calls)
    {
        var projectile = map.Launch(shot);
        for (var call = 0; call < calls; call++) Assert.True(projectile.Move());
        return projectile;
    }

    private static void AssertFlies(Map map, params Drawn[] parts)
    {
        var expected = new IndexedSurface(map.Width, map.Height);
        expected.Clear(Background);
        foreach (var part in parts)
        {
            var (x, y) = map.Camera.ConvertVoxelToScreen(part.Voxel);
            expected.BlitShaded(part.Sprite, x - part.CenterX, y - part.CenterY, part.Shade, replacementColorGroup: part.Color - 1);
        }
        AssertShows(map, expected);
    }

    private static void AssertShows(Map map, IndexedSurface expected)
    {
        map.Invalidate();
        map.Draw();
        for (var y = 0; y < map.Height; y++)
            for (var x = 0; x < map.Width; x++)
                if (expected.GetPixel(x, y) != map.Buffer!.GetPixel(x, y)) Assert.Fail($"({x}, {y}): expected {expected.GetPixel(x, y)}, drawn {map.Buffer.GetPixel(x, y)}");
    }

    private static IndexedSurface Particle(int part) => Sprites.Value.Set("Projectiles").Frame(BulletFrame + part)!;

    // ---- the bullet ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABulletIsItsParticlesEachAVoxelBehindTheOneBeforeAndAfterItsShadow(bool reversed)
    {
        var map = NewMap();
        var way = East(45);
        Fly(map, Flight(Bullet with { Reversed = reversed }, way), 36);
        // The first is a voxel ahead. The tiles are drawn from the back, whatever the order of the particles in each.
        var parts = Enumerable.Range(0, 35).Select(part => (Part: part, Voxel: way[37 - part])).OrderBy(static drawn => drawn.Voxel.X / 16).ThenBy(drawn => reversed ? -drawn.Part : drawn.Part);
        AssertFlies(map, [.. parts.SelectMany(static drawn => new Drawn[] { new(Particle(drawn.Part), drawn.Voxel with { Z = 2 }, 16), new(Particle(drawn.Part), drawn.Voxel) })]);
        Assert.Equal((way[36], way[0], way[^1]), (map.Projectile!.Position, map.Projectile.PositionAt(-99), map.Projectile.PositionAt(99)));
    }

    [Fact]
    public void AtItsEndsTheParticlesOfABulletLieOnOneAnother()
    {
        var map = NewMap();
        var way = East(3);
        Fly(map, Flight(Bullet, way, new(2, false, true)), 0);
        AssertFlies(map, new Drawn(Particle(0), way[1]), new Drawn(Particle(34), way[0]));
        map.EndFlight(resetsCamera: true);
        AssertFlies(map);
        map.Launch(Flight(Bullet, way));
        map.Init();
        Assert.Null(map.Projectile);
    }

    [Fact]
    public void WhatCoversAVoxelAndItsShadowIsAskedOfEachAlone()
    {
        var map = NewMap();
        BattlePosition[] way = [new(24, 24, 12)];
        Fly(map, Flight(Bullet, way, new(2, true, false)), 0);
        AssertFlies(map, new Drawn(Particle(34), way[0] with { Z = 2 }, 16));
        Fly(map, Flight(Bullet, way, new(2, false, false)), 0);
        AssertFlies(map);
        Fly(map, Flight(Bullet with { Sprite = -1 }, way), 0);
        AssertFlies(map);
    }

    [Fact]
    public void ABulletAndItsShadowAreDrawnOnTheirOwnLevels()
    {
        var map = NewMap();
        BattlePosition[] way = [new(24, 24, 24 + 5)];
        Fly(map, Flight(Bullet, way, new(20, true, true)), 0);
        // The level above is not shown.
        AssertFlies(map, new Drawn(Particle(34), way[0] with { Z = 20 }, 16));
        map.Camera.Up();
        AssertFlies(map, new Drawn(Particle(34), way[0] with { Z = 20 }, 16), new Drawn(Particle(34), way[0]));
    }

    [Fact]
    public void TheNightVisionColoursABullet()
    {
        var map = NewMap();
        map.NightVisionColor = 5;
        BattlePosition[] way = [new(24, 24, 12)];
        Fly(map, Flight(Bullet, way, new(2, false, true)), 0);
        AssertFlies(map, new Drawn(Particle(34), way[0], 0, 5));
    }

    [Fact]
    public void AThrownItemIsDrawnWithItsShadowInTheShadeOfItsTile()
    {
        var map = NewMap(Tile(new(1, 1, 0), 3));
        var item = Sprites.Value.Set("FLOOROB.PCK").Frame(2)!;
        var look = new BattleProjectileLook(-1, "STR_HEAVY", 0, 0, -1, 0, 0, true, false, false);
        BattlePosition[] way = [new(24, 24, 20), new(25, 24, 20)];
        Fly(map, Flight(look, way), 0);
        AssertFlies(map, new Drawn(item, way[0] with { Z = 2 }, 16, CenterX: 16, CenterY: 26), new Drawn(item, way[0], 3, CenterX: 16, CenterY: 26));
        Fly(map, Flight(look, way, new(2, false, true)), 0);
        AssertFlies(map, new Drawn(item, way[0], 3, CenterX: 16, CenterY: 26));
        Fly(map, Flight(look, way, new(2, true, false)), 0);
        AssertFlies(map, new Drawn(item, way[0] with { Z = 2 }, 16, CenterX: 16, CenterY: 26));
        // A shadow on the level below.
        way = [new(24, 24, 30)];
        Fly(map, Flight(look, way), 0);
        AssertFlies(map, new Drawn(item, way[0] with { Z = 2 }, 16, CenterX: 16, CenterY: 26));
    }

    /// <summary>Map::drawTerrain shades it with the tile's shade, also where the air has nothing to show and so no view.</summary>
    [Fact]
    public void AThrownItemInTheAirIsDrawnInTheShadeThatTheSideWasTold()
    {
        var item = Sprites.Value.Set("FLOOROB.PCK").Frame(2)!;
        BattlePosition at = new(1, 1, 0);
        BattlePosition[] way = [new(24, 24, 20), new(25, 24, 20)];
        // Without the fog of war, in sight, and in the fog: 4 darker, at most 15.
        foreach (var (fog, visible, told, shade) in new[] { (0, true, 4, 4), (0, true, 0, 0), (2, true, 4, 4), (2, false, 4, 8), (2, false, 13, 15) })
        {
            var harness = new ScreenHarness();
            harness.Context.Ui.BattleFogOfWar = fog;
            var map = NewMap(Model([]), harness);
            map.Model.Apply(new BattleSightChanged(BattleFaction.Player, [], [], []) { BareTiles = [new(at, new(true, visible, 1, Shade: told))] });
            Fly(map, Flight(new(-1, "STR_HEAVY", 0, 0, -1, 0, 0, true, false, false), way, new(2, false, true)), 0);
            AssertFlies(map, new Drawn(item, way[0], shade, CenterX: 16, CenterY: 26));
        }
    }

    /// <summary>An item is wider than a tile: the next one still draws it when its own is off the screen.</summary>
    [Fact]
    public void AThrownItemWhoseTileIsOffTheScreenIsDrawnByTheOneBehindIt()
    {
        var map = NewMap(Tile(new(1, 0, 0), 2));
        var item = Sprites.Value.Set("FLOOROB.PCK").Frame(2)!;
        BattlePosition[] way = [new(16 + 15, 16, 12)];
        Fly(map, Flight(new BattleProjectileLook(-1, "STR_HEAVY", 0, 0, -1, 0, 0, true, false, false), way), 0);
        // The tile's sprite ends at the edge, and the item's pixels at 20 and 18 are at 3 and 1.
        Put(map, way[0], -32 + 16 + 15, 60);
        var (x, _) = map.Camera.ConvertMapToScreen(new(1, 1, 0));
        Assert.Equal(-32, x + map.Camera.MapOffset.X);
        AssertFlies(map, new Drawn(item, way[0] with { Z = 2 }, 16, CenterX: 16, CenterY: 26), new Drawn(item, way[0], 2, CenterX: 16, CenterY: 26));
        Assert.Contains(Enumerable.Range(0, map.Height), y => map.Buffer!.GetPixel(3, y) != Background);
    }

    /// <summary>The frame's box of tiles holds every particle: a bullet that flies along the map's other side, and up through a level.</summary>
    [Fact]
    public void ABulletIsDrawnOnAllTheTilesOfItsWay()
    {
        var map = NewMap();
        map.Camera.Up();
        BattlePosition[] way = [.. Enumerable.Range(0, 45).Select(static step => new BattlePosition(24, 60 - step, 4 + step))];
        Fly(map, Flight(Bullet, way, new(2, false, true)), 36);
        AssertFlies(map, [.. Enumerable.Range(0, 35).Select(part => (Part: part, Voxel: way[37 - part])).OrderBy(static drawn => drawn.Voxel.Z / 24).ThenBy(static drawn => drawn.Voxel.Y / 16)
            .ThenBy(static drawn => drawn.Part).Select(static drawn => new Drawn(Particle(drawn.Part), drawn.Voxel))]);
    }

    // ---- the camera ----

    /// <summary>A map whose projectile, on its first voxel, is at a place of the screen.</summary>
    private static (Map Map, int Height) Following(int x, int y, UserOptions? options = null, bool follows = true, bool alt = false)
    {
        var map = NewMap(Model([]), new ScreenHarness(options: options));
        if (alt) map.Model.Screen = map.Model.Screen with { Alt = true };
        var way = East(20);
        Put(map, way[0], x, y);
        map.Launch(Flight(Bullet with { CameraFollows = follows }, way));
        return (map, map.Height - map.IconHeight);
    }

    private static void Put(Map map, BattlePosition voxel, int x, int y)
    {
        var (nowX, nowY) = map.Camera.ConvertVoxelToScreen(voxel);
        var offset = map.Camera.MapOffset;
        map.Camera.MapOffset = offset with { X = offset.X + x - nowX, Y = offset.Y + y - nowY };
    }

    private static (int X, int Y) Seen(Map map)
    {
        map.Invalidate();
        map.Draw();
        return map.Camera.ConvertVoxelToScreen(map.Projectile!.Position);
    }

    private static readonly UserOptions Smooth = UserOptions.Defaults.With("battleSmoothCamera", "true");

    [Fact]
    public void TheMapJumpsByAScreenWhenTheProjectileLeavesIt()
    {
        var height = Following(0, 0).Height;
        Assert.True(height < 200);
        foreach (var (x, y, toX, toY) in new[]
        {
            (0, 0, 0, 0), (320, height, 320, height), (-1, 50, 319, 50), (321, 50, 1, 50), (100, -1, 100, height - 1), (100, height + 1, 100, 1), (-321, -1, 319, height - 1),
        })
            Assert.Equal((toX, toY), Seen(Following(x, y).Map));
        // Not when the weapon or the player says no.
        Assert.Equal((-1, 50), Seen(Following(-1, 50, follows: false).Map));
        Assert.Equal((-1, 50), Seen(Following(-1, 50, alt: true).Map));
    }

    [Fact]
    public void TheMapShowsTheHighestLevelOfTheProjectile()
    {
        var map = NewMap();
        // The bullet's end is still above; a thrown item is where its next voxel is.
        BattlePosition[] way = [new(24, 24, 26), new(24, 24, 25), new(24, 24, 24), new(24, 24, 23), new(24, 24, 22), new(24, 24, 21)];
        Fly(map, Flight(Bullet with { CameraFollows = true }, way), 4);
        Seen(map);
        Assert.Equal(1, map.Camera.ViewLevel);
        Fly(map, Flight(new BattleProjectileLook(-1, "STR_HEAVY", 0, 0, -1, 0, 0, true, false, true), way), 0).Skip();
        Seen(map);
        Assert.Equal(0, map.Camera.ViewLevel);
        foreach (var (from, to) in new[] { (1, 0), (0, 1) })
        {
            // It begins on the last voxel before the other level.
            Fly(map, Flight(new BattleProjectileLook(-1, "STR_HEAVY", 0, 0, -1, 0, 0, true, false, true), [new(24, 24, 23 + from), new(24, 24, 23 + to)]), 0);
            Seen(map);
            Assert.Equal(to, map.Camera.ViewLevel);
        }
    }

    [Fact]
    public void TheSmoothCameraGlidesWithAProjectileOnceItHasLeftTheScreen()
    {
        var (map, height) = Following(318, 60, Smooth);
        Assert.Equal((318, 60), Seen(map));
        // It leaves at 320, a pixel before the edge; from the next frame on it stays in the middle.
        for (var call = 0; call < 2; call++) map.Projectile!.Move();
        Assert.Equal(320, Seen(map).X);
        Assert.Equal((160, height / 2), Seen(map));
        for (var call = 0; call < 5; call++) map.Projectile!.Move();
        Assert.Equal((160, height / 2), Seen(map));
        // The next leg of a launch goes on so, another shot does not.
        foreach (var resets in new[] { false, true })
        {
            map.EndFlight(resets);
            var shot = Flight(Bullet with { CameraFollows = true }, East(20));
            map.Launch(shot);
            Put(map, shot.Trajectory[0], 100, 60);
            Assert.Equal(resets ? (100, 60) : (160, height / 2), Seen(map));
        }
    }

    [Theory]
    [InlineData(1, 1, false)]
    [InlineData(319, 1, false)]
    [InlineData(0, 60, true)]
    [InlineData(320, 60, true)]
    [InlineData(100, 0, true)]
    public void TheSmoothCameraCentersOnAShotThatBeginsOffTheScreen(int x, int y, bool centers)
    {
        var map = Following(x, y, Smooth).Map;
        var seen = Seen(map);
        if (!centers) Assert.Equal((x, y), seen);
        else Assert.Equal(new BattlePosition(1, 1, 0), map.Camera.CenterPosition);
    }

    [Fact]
    public void TheSmoothCameraCentersOnTheLowestTilesOfTheWholeProjectile()
    {
        var map = NewMap(Model([]), new ScreenHarness(options: Smooth));
        BattlePosition[] way = [new(32, 32, 12), new(31, 31, 12)];
        Put(map, way[0], -50, 60);
        map.Launch(Flight(Bullet with { CameraFollows = true }, way));
        Seen(map);
        Assert.Equal(new BattlePosition(1, 1, 0), map.Camera.CenterPosition);
    }

    // ---- the vapour ----

    private static readonly BattleProjectileLook Trail = Bullet with { Sprite = -1, VaporColor = 0, VaporDensity = 1, VaporProbability = 100, WeaponType = "GUN", AmmoType = "CLIP" };

    /// <summary>A particle that stays where it is.</summary>
    private static readonly BattleVaporParticle Still = new(0, default, default, default, 0, 200, 40);

    private static Map Clouded(Func<BattleVaporCloud, int, BattleVaporParticle, BattleVaporParticle> particle, IRandomSource? random = null, int depth = 0, params BattleTileView[] tiles) =>
        Clouded(particle, Model(tiles, depth: depth), random);

    private static Map Clouded(Func<BattleVaporCloud, int, BattleVaporParticle, BattleVaporParticle> particle, BattlePresentationModel model, IRandomSource? random = null)
    {
        var map = new Map(new ScreenHarness().Context, Sprites.Value, new PlainBattleScripts { Particle = particle }, model, false, 320, 200) { Seedless = random ?? new ScriptedDraws() };
        map.Init();
        map.SetCursorType(CursorType.None);
        map.Camera.CenterOnPosition(new(1, 1, 0));
        return map;
    }

    /// <summary>Leaves one particle at a voxel, which the next step of the animation shows.</summary>
    private static Map Leave(BattlePosition voxel, BattleVaporParticle particle, params BattleTileView[] tiles)
    {
        var map = Clouded((_, _, _) => particle, tiles: tiles);
        Fly(map, Flight(Trail, [default, voxel]), 1);
        map.EndFlight(resetsCamera: true);
        return map;
    }

    /// <summary>The background with the pixels of a particle, from its first one's place in the tile's sprite.</summary>
    private static void AssertVapor(Map map, BattlePosition tile, int x, int y, int opacity, int size = 0, int color = 0, IndexedSurface? under = null)
    {
        if (under is null) (under = new IndexedSurface(map.Width, map.Height)).Clear(Background);
        Tint(map, under, tile, x, y, opacity, size, color);
        AssertShows(map, under);
    }

    private static IndexedSurface SmokeOf(Map map, BattleTileView tile) => Sprites.Value.Set("SMOKE.PCK").Frame(8 + (map.AnimationFrame / 2 + tile.AnimationOffset) % 4)!;

    private static void Tint(Map map, IndexedSurface under, BattlePosition tile, int x, int y, int opacity, int size = 0, int color = 0)
    {
        var colors = Sprites.Value.Transparencies(0)!.Colors(color, opacity).ToArray();
        Assert.NotEqual(Background, colors[Background]);
        var (screenX, screenY) = map.Camera.ConvertMapToScreen(tile);
        var (left, top) = (screenX + map.Camera.MapOffset.X + x, screenY + map.Camera.MapOffset.Y + y);
        foreach (var (across, down) in new[] { (0, 0), (0, 1), (1, 0), (1, 1) }.Skip(size)) under.SetPixel(left + across, top + down, colors[under.GetPixel(left + across, top + down)]);
    }

    [Fact]
    public void AParticleOfVapourTintsWhatIsUnderIt()
    {
        BattlePosition at = new(1, 1, 0), voxel = new(16 + 8, 16 + 4, 10);
        var map = Leave(voxel, Still);
        Assert.Equal(0, map.VaporCount);
        AssertDraws(map);
        // A new one shows from the next step of the animation on.
        map.Animate(false);
        Assert.Equal(1, map.VaporCount);
        AssertVapor(map, at, 16 + 4, 24 + 4 + 2 - 10, 3);
        foreach (var (density, size) in new[] { (99, 3), (100, 2), (124, 2), (125, 1), (149, 1), (150, 0) })
        {
            map = Leave(voxel, Still with { Density = density, Color = 1 });
            map.Animate(false);
            AssertVapor(map, at, 20, 20, 3, size, 1);
        }
    }

    [Fact]
    public void VapourFadesAndEndsWithItsLife()
    {
        var map = Leave(new(24, 20, 10), Still with { Lifetime = 24 });
        map.Animate(false);
        for (var life = 24; life > 0; life--)
        {
            Assert.Equal(1, map.VaporCount);
            // (Seven steps more than tens: 3 above 22, 2 above 12, 1 above 2.)
            var opacity = life > 22 ? 3 : life > 12 ? 2 : life > 2 ? 1 : 0;
            AssertVapor(map, new(1, 1, 0), 20, 20, opacity);
            map.Animate(false);
        }
        Assert.Equal(0, map.VaporCount);
        AssertDraws(map);
    }

    [Theory]
    // The voxels lie so that the first pixel of the vapour is that of the smoke, in the back half of the tile and in its front half.
    [InlineData(8, 4, 10, false)]
    [InlineData(10, 6, 12, false)]
    [InlineData(14, 10, 16, true)]
    public void VapourInTheBackOfATileIsBehindTheSmokeAndInTheFrontBeforeIt(int x, int y, int z, bool front)
    {
        BattlePosition at = new(1, 1, 0), voxel = new(16 + x, 16 + y, z);
        var tile = Tile(at, 0) with { Smoke = 1 };
        var map = Leave(voxel, Still, tile);
        map.Animate(false);
        var (screenX, screenY) = map.Camera.ConvertMapToScreen(at);
        (screenX, screenY) = (screenX + map.Camera.MapOffset.X, screenY + map.Camera.MapOffset.Y);
        var smoke = SmokeOf(map, tile);
        var under = new IndexedSurface(map.Width, map.Height);
        under.Clear(Background);
        if (front) under.BlitShaded(smoke, screenX, screenY, 0);
        var colors = Sprites.Value.Transparencies(0)!.Colors(0, 3).ToArray();
        foreach (var (across, down) in ((int, int)[])[(20, 20), (20, 21), (21, 20), (21, 21)])
            under.SetPixel(screenX + across, screenY + down, colors[under.GetPixel(screenX + across, screenY + down)]);
        if (!front) under.BlitShaded(smoke, screenX, screenY, 0);
        AssertShows(map, under);
    }

    /// <summary>Map::drawTerrain has the projectile first, then the vapour in the back of the tile, then the unit: all three have a pixel at 20, 20 of the tile's sprite.</summary>
    [Fact]
    public void TheUnitIsBeforeTheVapourBehindItAndThatBeforeTheProjectile()
    {
        BattlePosition at = new(1, 1, 0), voxel = new(16 + 8, 16 + 4, 6);
        foreach (var stands in new[] { false, true })
        {
            var unitThere = new BattleUnitView(1, BattleFaction.Player, at) { Look = new BattleUnitLook("BLOCK", 1, -1, false, BattleFaction.Player, false, false, 22, 14, 0, []) };
            var map = Clouded((_, _, _) => Still with { Offset = new(0, 0, 4 * 256) }, Model([Tile(at, 0) with { UnitId = stands ? 1 : null }], units: stands ? [unitThere] : []));
            var (left, top) = map.Camera.ConvertMapToScreen(at);
            (left, top) = (left + map.Camera.MapOffset.X + 20, top + map.Camera.MapOffset.Y + 20);
            var unit = Pixel();
            Assert.Equal(stands, unit != Background);
            // The vapour would show on the unit, too.
            if (stands) Assert.NotEqual(unit, Sprites.Value.Transparencies(0)!.Colors(0, 3)[unit]);
            Fly(map, Flight(Trail with { Sprite = BulletFrame }, [default, voxel]), 1);
            var bullet = Pixel();
            map.Animate(false);
            Assert.Equal(1, map.VaporCount);
            if (stands) Assert.Equal((unit, unit), (bullet, Pixel()));
            else
            {
                Assert.Equal(Particle(1).GetPixel(1, 1), bullet);
                var tinted = Sprites.Value.Transparencies(0)!.Colors(0, 3)[bullet];
                Assert.NotEqual(bullet, tinted);
                Assert.Equal(tinted, Pixel());
            }

            byte Pixel()
            {
                map.Invalidate();
                map.Draw();
                return map.Buffer!.GetPixel(left, top);
            }
        }
    }

    [Fact]
    public void VapourMovesOverTheMapWithItsSpeedAndItsAcceleration()
    {
        // 14, 4, 20 of its tile; a voxel and then two more to the east, and four up each time.
        var map = Leave(new(16 + 14, 16 + 4, 20), Still with { Velocity = new(256, 0, 4 * 256), Acceleration = new(256, 0, 0) });
        map.Animate(false);
        AssertVapor(map, new(1, 1, 0), 16 + 10, 24 + 7 + 2 - 20, 3);
        // On the level above, which the highest one shown has too: 15, 4, 0.
        map.Animate(false);
        AssertVapor(map, new(1, 1, 0), 16 + 11, 24 + 7 + 2 - 24, 3);
        // On the next tile: 1, 4, 4 of the level above.
        map.Animate(false);
        AssertVapor(map, new(2, 1, 0), 16 - 3, 24 + 0 + 2 - 28, 3);
        Assert.Equal(1, map.VaporCount);
        map.Camera.Up();
        AssertVapor(map, new(2, 1, 0), 16 - 3, 24 + 0 + 2 - 28, 3);
        // The level below has it too when it is shown alone.
        map.Camera.Down();
        map.Camera.ToggleShowSingleLayer();
        Assert.Equal(0, map.Camera.ViewLevel);
        AssertVapor(map, new(2, 1, 0), 16 - 3, 24 + 0 + 2 - 28, 3);
    }

    /// <summary>A column stays sorted by its layers, as the drawing looks for each: what is in the back half stays behind the smoke whatever came or moved to the front half before it.</summary>
    [Fact]
    public void AParticleStaysBehindTheSmokeWhateverCameToItsColumn()
    {
        // The first is where the smoke has a pixel. The second goes from 6, 6 to 7, 7 and to 9, 9 in the front half; the third begins in the front half.
        BattlePosition[] voxels = [default, new(16 + 8, 16 + 4, 10), new(16 + 6, 16 + 6, 0), new(16 + 10, 16 + 10, 20)];
        BattlePosition at = new(1, 1, 0);
        var tile = Tile(at, 0) with { Smoke = 1 };
        var made = 0;
        var map = Clouded((_, _, _) => made++ == 1 ? Still with { Velocity = new(3 * 128, 3 * 128, 0) } : Still, tiles: tile);
        // The highest level shown would have the whole column at its front.
        map.Camera.Up();
        var projectile = Fly(map, Flight(Trail, voxels), 2);
        map.Animate(false);
        AssertHidden(30);
        projectile.Move();
        map.Animate(false);
        AssertHidden(30, 14);
        map.Animate(false);
        AssertHidden(32, 14);

        void AssertHidden(params int[] others)
        {
            var under = new IndexedSurface(map.Width, map.Height);
            under.Clear(Background);
            foreach (var y in others) Tint(map, under, at, 16, y, 3);
            Tint(map, under, at, 20, 20, 3);
            var (x, top) = map.Camera.ConvertMapToScreen(at);
            under.BlitShaded(SmokeOf(map, tile), x + map.Camera.MapOffset.X, top + map.Camera.MapOffset.Y, 0);
            AssertShows(map, under);
        }
    }

    [Fact]
    public void VapourOffTheMapOrOfNoTintIsGone()
    {
        foreach (var (voxel, velocity) in new (BattlePosition, BattlePosition)[] { (new(0, 24, 5), new(-256, 0, 0)), (new(63, 24, 5), new(256, 0, 0)), (new(24, 0, 5), new(0, -256, 0)), (new(24, 63, 5), new(0, 256, 0)) })
        {
            var map = Leave(voxel, Still with { Velocity = velocity });
            map.Animate(false);
            Assert.Equal(1, map.VaporCount);
            map.Animate(false);
            Assert.Equal(0, map.VaporCount);
        }
        // A script's -1 is none, and in the depths the content has no tints at all.
        foreach (var (color, depth) in new[] { (-1, 0), (0, 1) })
        {
            var map = Clouded((_, _, _) => Still with { Color = color }, null, depth);
            Fly(map, Flight(Trail, [new(24, 24, 5), new(24, 24, 5)]), 1);
            map.Animate(false);
            Assert.Equal(0, map.VaporCount);
        }
        // It may begin on another tile than the projectile's.
        var beside = Leave(new(24, 20, 10), Still with { Offset = new(16 * 256, 0, 0) });
        beside.Animate(false);
        AssertVapor(beside, new(2, 1, 0), 20, 20, 3);
    }

    [Fact]
    public void VapourDriftsByTheClientsDraws()
    {
        // The roll of the cloud, its density and its life, then a drift for x, y and z.
        var draws = new ScriptedDraws(99, 224, 40, 128, -128, 128);
        var map = Clouded((_, _, start) => start with { Offset = new(128, 128, 128) }, draws);
        Fly(map, Flight(Trail, [new(24, 20, 10), new(24, 20, 10)]), 1);
        map.Animate(false);
        map.Animate(false);
        Assert.Equal([(0, 99, 99), (48, 224, 224), (32, 44, 40), (-128, 128, 128), (-128, 128, -128), (-128, 128, 128)], draws.Calls);
        AssertVapor(map, new(1, 1, 0), 16 + 9 - 4, 24 + 4 + 2 - 11, 3);
    }

    [Fact]
    public void ACloudIsRolledAtEachVoxelAndKnowsTheWayOfItsShot()
    {
        var clouds = new List<BattleVaporCloud>();
        var random = new ScriptedDraws(29, 100, 40, 200, 32, 30, 0, 48, 32, 48, 32);
        var map = Clouded((cloud, number, start) =>
        {
            Assert.Equal((0, 128), (start.Color, start.Drift));
            if (number == 0) clouds.Add(cloud);
            return start with { Color = -1 };
        }, random);
        Fly(map, Flight(Trail with { VaporProbability = 30, VaporDensity = 2 }, East(10)), 3);
        // The second voxel's roll of 30 is none.
        BattleVaporCloud Cloud(int distance, BattlePosition forward, BattlePosition right, BattlePosition up) => new(2, "GUN", 3, "CLIP", 2, distance, 9 * 256, forward, right, up);
        Assert.Equal([Cloud(256, new(256, 0, 0), new(0, 256, 0), new(0, 0, 256)), Cloud(3 * 256, new(256, 0, 0), new(0, 256, 0), new(0, 0, 256))], clouds);

        // Straight up, in a diagonal, and without a way.
        foreach (var (step, forward, right, up) in new (BattlePosition, BattlePosition, BattlePosition, BattlePosition)[]
        {
            (new(0, 0, 1), new(0, 0, 256), new(0, 256, 0), new(-256, 0, 0)), (new(1, 1, 0), new(181, 181, 0), new(-181, 181, 0), new(0, 0, 255)), (default, new(256, 0, 0), new(0, 256, 0), new(0, 0, 256)),
        })
        {
            clouds.Clear();
            map.Seedless = new ScriptedDraws();
            Fly(map, Flight(Trail with { VaporDensity = 1 }, [.. Enumerable.Range(0, 10).Select(index => new BattlePosition(20 + index * step.X, 20 + index * step.Y, 2 + index * step.Z))]), 1);
            Assert.Equal((forward, right, up), (clouds[0].Forward, clouds[0].Right, clouds[0].Up));
        }
    }

    /// <summary>What the side does not see of the way before its first voxel and after its last counts by the length that the voxels between them have.</summary>
    [Fact]
    public void ACloudKnowsTheWholeWayOfAShotSeenInPart()
    {
        foreach (var (step, length) in new[] { (new BattlePosition(1, 0, 0), 1.0), (new BattlePosition(1, 1, 0), Math.Sqrt(2)) })
        {
            BattlePosition[] whole = [.. Enumerable.Range(0, 20).Select(index => new BattlePosition(18 + index * step.X, 18 + index * step.Y, 12))];
            var all = Clouds(Flight(Trail, whole));
            Assert.Equal(19, all.Count);
            // Six before, three in the middle and four after.
            var part = Clouds(Flight(Trail, [.. whole[6..10], .. whole[13..16]]) with { Gaps = [new(0, 6), new(4, 3), new(7, 4)] });
            Assert.Equal(7, part.Count);
            Assert.InRange(all[^1].DistanceMax, 19 * 256 * length - 2, 19 * 256 * length + 2);
            // (trajectoryStepSize takes half the way from the voxel before the last one, which a gap in the middle makes longer or shorter by a voxel.)
            Assert.All(part, cloud => Assert.InRange(cloud.DistanceMax - all[0].DistanceMax, -1.6 * 256, 1.6 * 256));
            foreach (var (seen, voxel) in new[] { (0, 6), (1, 7), (2, 8), (3, 9) }) Assert.InRange(part[seen].Distance - 256 * length * voxel, -2, 2);
        }

        static List<BattleVaporCloud> Clouds(UnitFired shot)
        {
            var clouds = new List<BattleVaporCloud>();
            var map = Clouded((cloud, _, start) =>
            {
                clouds.Add(cloud);
                return start with { Color = -1 };
            });
            var projectile = map.Launch(shot);
            projectile.Skip();
            return clouds;
        }
    }

    [Fact]
    public void AFrameWithAShotAndItsVapourAllocatesNothing()
    {
        var map = Clouded((_, _, start) => start with { Drift = 0, Lifetime = 200 }, new SplitMix64RandomSource(3));
        Fly(map, Flight(Bullet with { VaporColor = 0, VaporDensity = 3, VaporProbability = 100, CameraFollows = true }, East(30)), 20);
        for (var step = 0; step < 100; step++) Frame();
        Assert.True(map.VaporCount > 20);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var step = 0; step < 16; step++) Frame();
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 0);

        // Nor does the flight itself, once the lists have the room for its particles.
        var shot = Flight(Bullet with { VaporColor = 0, VaporDensity = 3, VaporProbability = 100, CameraFollows = true }, East(30));
        map = Clouded((_, _, start) => start with { Drift = 0, Lifetime = 2 }, new SplitMix64RandomSource(3));
        var projectile = Fly(map, shot, 20);
        for (var step = 0; step < 4; step++) Frame();
        Assert.Equal(0, map.VaporCount);
        projectile = map.Launch(shot);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (var call = 0; call < 20; call++) projectile.Move();
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 0);
        Frame();
        Assert.Equal(60, map.VaporCount);

        void Frame()
        {
            map.Animate(true);
            map.Draw();
        }
    }
}
