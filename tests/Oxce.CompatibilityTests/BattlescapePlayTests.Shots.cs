using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>Phase 8 branch 3 S20: the flights of shots and throws, played in frame time (<c>ProjectileFlyBState</c>). Each tick of 16 milliseconds is a call of <c>handleState</c>.</summary>
public sealed partial class BattlescapePlayTests
{
    private static readonly BattleProjectileLook Bare = new(-1, "", 0, 0, -1, 0, 0, Reversed: false, Instant: false, CameraFollows: true);

    /// <summary>A shot of 20 voxels to the east from the middle of a tile.</summary>
    private static UnitFired Shoots(int unit, BattleProjectileLook? look = null, int item = 900, BattleAimKind kind = BattleAimKind.SnapShot, bool last = true, int count = 20)
    {
        BattlePosition[] way = [.. Enumerable.Range(0, count).Select(static step => new BattlePosition(10 * 16 + 8 + step, 10 * 16 + 8, 12))];
        return new(unit, item, 901, kind, way, 5)
        {
            Look = look ?? Bare,
            Covers = [.. way.Select(static _ => new BattleVoxelCover(0, true, true))],
            IsLast = last,
            FireSound = new(3, 0),
            LandingSound = look?.ItemType.Length > 0 ? new(4, 1) : null,
        };
    }

    /// <summary>How many voxels the projectile has flown at the end of each of the next ticks, -1 without one.</summary>
    private static List<int> Flown(Playing play)
    {
        var flown = new List<int> { Now() };
        while (play.Screen.IsPlaying && flown.Count < 300)
        {
            play.Tick();
            flown.Add(Now());
        }
        return flown;

        int Now() => play.Screen.Map.Projectile is { } flying ? flying.Position.X - (10 * 16 + 8) : -1;
    }

    [Theory]
    [InlineData(6, 0, 0, 0, false, new[] { 0, 6, 12, 18, -1 })]
    [InlineData(10, 0, 0, 0, false, new[] { 0, 10, -1 })]
    [InlineData(6, 0, 2, -1, false, new[] { 0, 7, 14, -1 })]
    [InlineData(6, 9, 0, 0, true, new[] { 0, 9, 18, -1 })]
    [InlineData(8, 0, 5, 5, true, new[] { 0, 8, 16, -1 })]
    public void AProjectileFliesSoManyVoxelsACallAsItsOptionsAndItsRulesSay(int fire, int thrown, int ammo, int weapon, bool throws, int[] flown)
    {
        // The walks' speeds are not a flight's.
        using var play = new Playing(mods, Mover(), With(("battleXcomSpeed", "80"), ("battleAlienSpeed", "80"), ("battleFireSpeed", $"{fire}"), ("battleThrownSpeed", $"{thrown}")));
        play.Tick(5);
        play.Hear(Shoots(play.Arena.Soldier.Id, Bare with { AmmoSpeed = ammo, WeaponSpeed = weapon, ItemType = throws ? "GUN" : "" }));
        Assert.Equal(flown, Flown(play));
    }

    [Fact]
    public void AShotgunsFirstPelletIsAtItsEndAtOnce()
    {
        using var play = new Playing(mods, Mover());
        play.Hear(Shoots(play.Arena.Soldier.Id, Bare with { Instant = true }));
        Assert.Equal([0, -1], Flown(play));
    }

    /// <summary>ProjectileFlyBState::think makes the next projectile in a call of its own; the weapon is up from the first shot to the last one's end.</summary>
    [Fact]
    public void TheShotsOfABurstFollowEachOtherWithTheWeaponUp()
    {
        using var play = new Playing(mods, Mover());
        var id = play.Arena.Soldier.Id;
        var heard = new List<int>();
        play.Context.PlaySound = cue => heard.Add(cue.Sound);
        play.Hear(Shoots(id, last: false), Shoots(id));
        Assert.Equal((BattleMotion.Aiming, 1), (Pose(play, id).Motion, heard.Count));
        var flown = new List<int>();
        var up = new List<bool>();
        while (play.Screen.IsPlaying && flown.Count < 100)
        {
            flown.Add(play.Screen.Map.Projectile is { } flying ? flying.Position.X - 168 : -1);
            up.Add(Pose(play, id).Motion == BattleMotion.Aiming);
            play.Tick();
        }
        Assert.Equal([0, 6, 12, 18, -1, 0, 6, 12, 18], flown);
        Assert.All(up, Assert.True);
        Assert.Equal((BattleMotion.None, 2), (Pose(play, id).Motion, heard.Count));
    }

    /// <summary>ProjectileFlyBState goes on: a spray turns the unit at once before each shot (createNewProjectile), and a shot may make another unit fall. Only its own fall takes the weapon down.</summary>
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    public void WhatComesBetweenTheShotsOfABurstLeavesTheWeaponUp(bool turns, bool ownFall, bool stays)
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (id, other) = (play.Arena.Soldier.Id, play.Arena.Alien.Id);
        var lands = ownFall ? At(10, 10) : At(15, 10);
        play.Hear(Shoots(id, last: false), turns ? new UnitTurned(id, 3, 1, 0, BattleTurnStop.Arrived) { AtOnce = true } : new UnitFell(ownFall ? id : other, lands with { Z = 1 }, lands), Shoots(id));
        var up = new List<bool>();
        for (; play.Screen.IsPlaying && up.Count < 100; play.Tick()) up.Add(Pose(play, id).Motion == BattleMotion.Aiming);
        Assert.True(up.Count > 8);
        Assert.Equal((true, true, stays), (up[0], up[^1], up.TrueForAll(static aims => aims)));
        // A turn of its own time is another action's.
        play.Hear(Shoots(id, last: false), new UnitTurned(id, 5, 2, 0, BattleTurnStop.Arrived));
        for (var guard = 0; guard < 100 && play.Screen.Map.Projectile is not null; guard++) play.Tick();
        Assert.Equal((true, BattleMotion.Turning), (play.Screen.IsPlaying, Pose(play, id).Motion));
    }

    /// <summary>A burst that something stops has no last shot: the weapon goes down with what follows, or when nothing does.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStoppedBurstLowersTheWeaponToo(bool followed)
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (id, other) = (play.Arena.Soldier.Id, play.Arena.Alien.Id);
        if (followed) play.Hear(Shoots(id, last: false), Go(other, At(15, 10), At(14, 10), 6));
        else play.Hear(Shoots(id, last: false));
        for (var guard = 0; guard < 100 && play.Screen.Map.Projectile is not null; guard++) play.Tick();
        Assert.Equal((followed, BattleMotion.None), (play.Screen.IsPlaying, Pose(play, id).Motion));
        // Another unit's shot too.
        play.Finish();
        play.Hear(Shoots(id, last: false), Shoots(other));
        for (var guard = 0; guard < 100 && Pose(play, other).Motion != BattleMotion.Aiming; guard++) play.Tick();
        Assert.Equal((BattleMotion.Aiming, BattleMotion.None), (Pose(play, other).Motion, Pose(play, id).Motion));
    }

    /// <summary>ProjectileFlyBState::cancel: a press shows the end, with the camera there if the screen does not have it.</summary>
    [Fact]
    public void APressEndsAFlightWithItsSoundsAndCentersOnItsEnd()
    {
        using var play = new Playing(mods, Mover());
        var (id, camera) = (play.Arena.Soldier.Id, play.Screen.Map.Camera);
        var heard = new List<int>();
        play.Context.PlaySound = cue => heard.Add(cue.Sound);
        var offset = camera.MapOffset;
        play.Hear(Shoots(id, Bare with { ItemType = "GUN" }));
        Assert.Equal([3], heard);
        play.Click(100, 60);
        Assert.Equal((false, null, offset), (play.Screen.IsPlaying, play.Screen.Map.Projectile, camera.MapOffset));
        Assert.Equal([3, 4], heard);
        // Two shots, of which the second has not begun: a weapon that the camera does not follow.
        var far = Shoots(id, Bare with { CameraFollows = false }, count: 300);
        play.Hear(far, far);
        play.Click(100, 60, Right);
        Assert.Equal((false, At(29, 10)), (play.Screen.IsPlaying, camera.CenterPosition));
        Assert.Equal([3, 4, 3, 3], heard);
        Assert.Equal(BattleMotion.None, Pose(play, id).Motion);
    }

    [Fact]
    public void AThrownItemHasLeftTheHandWhileItFlies()
    {
        using var play = new Playing(mods, Mover());
        var id = play.Arena.Soldier.Id;
        var (right, left) = (Shown(play, id).RightHand!, Shown(play, id).LeftHand);
        play.Hear(Shoots(id, Bare with { ItemType = "GUN" }, right.ItemId, BattleAimKind.Throw));
        Assert.Equal((null, left, BattleMotion.None), (Shown(play, id).RightHand, Shown(play, id).LeftHand, Pose(play, id).Motion));
        play.Finish();
        // The host tells what became of it.
        Assert.Equal((right, left), (Shown(play, id).RightHand, Shown(play, id).LeftHand));
        play.Hear(Shoots(id, item: right.ItemId));
        Assert.Equal(right, Shown(play, id).RightHand);
        play.Finish();
        // The other hand's.
        play.Screen.Map.Model.Apply(new BattleUnitsChanged(BattleFaction.Player, [Shown(play, id) with { RightHand = null, LeftHand = right }]));
        play.Hear(Shoots(id, Bare with { ItemType = "GUN" }, right.ItemId, BattleAimKind.Throw));
        Assert.Null(Shown(play, id).LeftHand);
    }

    /// <summary>BattlescapeState::animate draws the panel's hands only while nothing flies.</summary>
    [Fact]
    public void ThePanelKeepsAThrownItemInItsHandUntilItHasLanded()
    {
        using var play = new Playing(mods, Mover());
        var id = play.Arena.Soldier.Id;
        play.Hear(Shoots(id, Bare with { ItemType = "GUN" }, Shown(play, id).RightHand!.ItemId, BattleAimKind.Throw, count: 200));
        play.Tick(20);
        Assert.Equal((true, true), (play.Screen.Map.Projectile is not null, Pictured()));
        play.Hear(new BattleUnitsChanged(BattleFaction.Player, [Shown(play, id)]));
        play.Finish();
        play.Tick(20);
        Assert.False(Pictured());

        bool Pictured() => play.Screen.RightHand.Picture.Buffer!.Pixels.ContainsAnyExcept((byte)0);
    }

    /// <summary>The reference plays the sounds of a shot that nobody sees; its time is S22's.</summary>
    [Fact]
    public void AnUnseenShotIsOnlyHeard()
    {
        using var play = new Playing(mods, Mover());
        var heard = new List<int>();
        play.Context.PlaySound = cue => heard.Add(cue.Sound);
        play.Hear(new UnitFired(-1, -1, -1, BattleAimKind.Throw, [], 5) { FireSound = new(7, 0), LandingSound = new(8, 0) });
        Assert.False(play.Screen.IsPlaying);
        Assert.Equal([7, 8], heard);
        // What follows begins at once.
        var other = play.Arena.Alien.Id;
        play.Hear(new UnitFired(-1, -1, -1, BattleAimKind.SnapShot, [], 5), Go(other, At(15, 10), At(14, 10), 6));
        Assert.Equal(other, play.Screen.Map.MovingUnitId);
    }

    [Fact]
    public void AFlightLetsGoOfTheMapAndEndsTheObstacles()
    {
        using var play = new Playing(mods, Mover(), With(("battleDragScrollButton", "3")));
        var map = play.Screen.Map;
        map.EnableObstacles();
        play.Down(100, 60, Right);
        Drag();
        var held = map.Camera.MapOffset;
        Drag();
        Assert.NotEqual(held, map.Camera.MapOffset);
        play.Hear(Shoots(play.Arena.Soldier.Id, Bare with { CameraFollows = false }));
        Assert.False(map.ShowsObstacles);
        play.Tick();
        var before = map.Camera.MapOffset;
        Drag();
        Assert.Equal(before, map.Camera.MapOffset);

        void Drag()
        {
            play.Now += 200;
            var at = ScreenHarness.LayerPress(play.Context.Layer, 100, 60);
            play.Context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, at.X, at.Y, 20, 0, InterfaceAction.ButtonMask(Right)));
        }
    }

    [Fact]
    public void AFlightEndsTheScrollingAtTheEdge()
    {
        using var play = new Playing(mods, Mover(), With(("battleEdgeScroll", "2")));
        var camera = play.Screen.Map.Camera;
        var before = camera.MapOffset;
        play.Move(1, 60);
        play.Tick(5);
        Assert.NotEqual(before, camera.MapOffset);
        play.Hear(Shoots(play.Arena.Soldier.Id, Bare with { CameraFollows = false }));
        before = camera.MapOffset;
        play.Tick(5);
        Assert.Equal(before, camera.MapOffset);
    }

    /// <summary>Map::resetCameraSmoothing: at the end of a shot, but not at a waypoint that a launch flies on from.</summary>
    [Theory]
    [InlineData(BattleAimKind.Launch, false, null, true)]
    [InlineData(BattleAimKind.Launch, true, null, false)]
    [InlineData(BattleAimKind.AutoShot, false, null, false)]
    // The leg after it, of which the side sees nothing.
    [InlineData(BattleAimKind.Launch, false, false, true)]
    [InlineData(BattleAimKind.Launch, false, true, false)]
    public void TheCameraGlidesOnOnlyWithTheNextLegOfALaunch(BattleAimKind kind, bool last, bool? unseenIsLast, bool glides)
    {
        using var play = new Playing(mods, Mover(), With(("battleSmoothCamera", "true")));
        var (id, map) = (play.Arena.Soldier.Id, play.Screen.Map);
        var shot = Shoots(id, kind: kind, last: last, count: 400);
        var unseen = new UnitFired(id, 900, 901, kind, [], 5) { IsLast = unseenIsLast == true };
        play.Hear([shot, .. unseenIsLast is null ? [] : new[] { unseen }, Shoots(id, kind: kind)]);
        // It leaves the screen, and the camera follows it.
        for (var guard = 0; guard < 200 && map.Projectile is not null; guard++)
        {
            play.Tick();
            map.Draw();
        }
        for (var guard = 0; guard < 10 && map.Projectile is null; guard++)
        {
            map.Camera.CenterOnPosition(At(9, 10));
            play.Tick();
        }
        map.Draw();
        var (x, y) = map.Camera.ConvertVoxelToScreen(map.Projectile!.Position);
        Assert.Equal(glides, (x, y) == (map.Width / 2, (map.Height - map.IconHeight) / 2));
    }

    /// <summary>What the host does and the client shows in the end is the same, played or skipped.</summary>
    [Theory]
    [InlineData("STR_AUTO_SHOT", false)]
    [InlineData("STR_AUTO_SHOT", true)]
    [InlineData("STR_THROW", false)]
    [InlineData("STR_THROW", true)]
    public void ARealShotAndThrowAreShownToTheirEnd(string action, bool skipped)
    {
        using var play = new Playing(mods, Armed());
        play.Pick(action);
        play.ClickTile(13, 10);
        var flights = play.Screen.Map.Projectile is null ? 0 : 1;
        for (var guard = 0; guard < 500 && play.Screen.IsPlaying; guard++)
        {
            var flying = play.Screen.Map.Projectile;
            if (skipped && flying is not null) play.Click(100, 60);
            else play.Tick();
            if (play.Screen.Map.Projectile is { } next && next != flying) flights++;
        }
        play.Finish();
        if (!skipped) Assert.InRange(flights, 1, 3);
        Assert.Null(play.Screen.Map.Projectile);
        Assert.Equal(BattleMotion.None, Pose(play, play.Arena.Soldier.Id).Motion);
        AssertShowsTheBattle(play);
    }
}
