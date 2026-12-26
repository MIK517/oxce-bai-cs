using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 3 S21: what attacks do where they land (<c>ExplosionBState</c>, <c>MeleeAttackBState</c>, <c>PsiAttackBState</c>) and the units that go down (<c>UnitDieBState</c>), played in frame time. An
/// impact of <see cref="EveryTick"/> milliseconds a frame takes a tick of <see cref="Playing"/> for each call.
/// </summary>
public sealed partial class BattlescapePlayTests
{
    private const int EveryTick = 16;

    private static BattlePosition Voxel(int x, int y, int z = 0) => new(x * 16 + 8, y * 16 + 8, z * 24 + 12);

    private static BattleImpactLook Looks(BattleImpactKind kind, int frames, int interval = EveryTick, int power = 0) => new(kind, 0, frames, interval, power);

    private static AttackLanded Lands(int unit, BattlePosition at, int frames = 3, int sound = 21) => new(unit, 900, 901, at, Looks(BattleImpactKind.Hit, frames), new(sound, 0));

    private static BattleExploded Blast(BattlePosition at, int power = 30, bool chained = false, int frames = 2) =>
        new(at, power, 3, false) { Look = Looks(BattleImpactKind.Blast, frames, power: power), Sound = new(22, null), Chained = chained };

    private static UnitMeleeAttacked Strikes(int unit, int target, BattlePosition? at, bool hurts = true) =>
        new(unit, 900, target, at, 0, hurts) { Look = at is null ? null : Looks(BattleImpactKind.Strike, 2), Sound = new(23, 0), HitSound = hurts ? new(24, 0) : null };

    private static UnitPsiAttacked Thinks(int unit, int target, BattlePosition at, BattleAimKind kind, bool success) =>
        new(unit, 900, target, kind, success) { Voxel = at, Look = Looks(BattleImpactKind.Strike, 2), Sound = new(25, 0) };

    private static List<int> Heard(Playing play)
    {
        var heard = new List<int>();
        play.Context.PlaySound = cue => heard.Add(cue.Sound);
        return heard;
    }

    /// <summary>What is true at each of the next ticks while something is played, with now as the first.</summary>
    private static List<T> While<T>(Playing play, Func<T> now)
    {
        var seen = new List<T>();
        for (; play.Screen.IsPlaying && seen.Count < 300; play.Tick()) seen.Add(now());
        return seen;
    }

    // ---- impacts ----

    [Fact]
    public void AHitShowsAFrameACallWithItsSoundAtItsBeginning()
    {
        using var play = new Playing(mods, Mover());
        var (map, heard) = (play.Screen.Map, Heard(play));
        play.Hear(Lands(play.Arena.Soldier.Id, Voxel(12, 10)));
        Assert.Equal([21], heard);
        Assert.Equal((Voxel(12, 10), BattleImpactKind.Hit), (Assert.Single(map.Explosions).Voxel, map.Explosions[0].Kind));
        Assert.Equal([0, 1, 2], While(play, () => map.Explosions[0].Frame));
        Assert.Empty(map.Explosions);
        // Without an animation it is a call of half the default speed.
        play.Hear(Lands(play.Arena.Soldier.Id, Voxel(12, 10)) with { Look = null });
        Assert.InRange(While(play, () => map.Explosions.Count).Count, 3, 4);
        Assert.Equal([21, 21], heard);
    }

    /// <summary>The last of a blast's sprites starts after the others (ExplosionBState::init), and its frames are the rules' own long.</summary>
    [Fact]
    public void ABlastScattersItsSpritesAndLastsUntilTheLastIsOver()
    {
        using var play = new Playing(mods, Mover());
        var map = play.Screen.Map;
        play.Hear(Blast(Voxel(12, 10), power: 100, frames: 3));
        Assert.Equal(20, map.Explosions.Count);
        Assert.All(map.Explosions, static sprite => Assert.True(Math.Abs(sprite.Voxel.X - 200) <= 50 && Math.Abs(sprite.Voxel.Y - 168) <= 50 && sprite.Voxel.Z == 12));
        Assert.True(map.Explosions.Select(static sprite => sprite.Voxel).Distinct().Count() > 10);
        // Five start at once and each four a call later than the ones before.
        Assert.Equal([15, 11, 7, 3, 0, 0, 0], While(play, () => map.Explosions.Count(static sprite => sprite.Frame < 0)));
        Assert.Empty(map.Explosions);
    }

    /// <summary>TileEngine::explode and hit have done their work when the animation begins; what goes down or blows up next waits for its end.</summary>
    [Fact]
    public void WhatAnImpactDidIsShownFromItsBeginningAndWhatFollowsAfterIt()
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        var hurt = Shown(play, id) with { Values = Shown(play, id).Values! with { Health = 7 } };
        play.Hear(Blast(Voxel(12, 10)), new UnitHit(id, -1, 3, 7), new BattleUnitsChanged(BattleFaction.Player, [hurt]), Blast(Voxel(14, 10), chained: true) with { Sound = new(29, null) },
            new BattleUnitsChanged(BattleFaction.Player, [hurt with { Values = hurt.Values with { Health = 5 } }]));
        Assert.Equal(7, Shown(play, id).Values!.Health);
        var health = While(play, () => (Shown(play, id).Values!.Health, map.Camera.CenterPosition.X));
        // The chained blast begins in the call that ends the first one.
        Assert.Equal([.. Enumerable.Repeat((7, 12), health.Count / 2), .. Enumerable.Repeat((5, 14), health.Count / 2)], health);
    }

    [Fact]
    public void TheOtherPelletsOfAShotgunHitTogetherWithTheFirst()
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        UnitPelletLanded Pellet(int x) => new(id, 900, 901, Voxel(x, 10), 4, 2, 3);
        play.Hear(Lands(id, Voxel(12, 10)), new UnitHit(id, -1, 3, 7), Pellet(13), new UnitHit(id, -1, 3, 4), Pellet(14));
        Assert.Equal([Voxel(12, 10), Voxel(13, 10), Voxel(14, 10)], map.Explosions.Select(static sprite => sprite.Voxel));
        Assert.Equal([0, 2, 2], map.Explosions.Select(static sprite => sprite.Frame));
        Assert.Equal(3, While(play, () => 0).Count);
        // The first one hit out of sight.
        play.Hear(Pellet(13), Pellet(14));
        Assert.Equal(2, map.Explosions.Count);
        play.Finish();
        Assert.Empty(map.Explosions);
    }

    /// <summary>ExplosionBState::init: the camera goes to a blast that it follows, or that another set off; to a hit's level alone.</summary>
    [Theory]
    [InlineData(true, false, 15, 0)]
    [InlineData(false, false, 10, 0)]
    [InlineData(false, true, 15, 0)]
    public void TheCameraGoesToABlastOnlyWhenItFollowsTheShot(bool follows, bool chained, int x, int level)
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        map.Camera.CenterOnPosition(At(10, 10));
        play.Hear(Shoots(id, Bare with { CameraFollows = follows }), Blast(Voxel(15, 12), chained: chained));
        for (var guard = 0; guard < 50 && map.Explosions.Count == 0; guard++) play.Tick();
        Assert.Equal((x, level), (map.Camera.CenterPosition.X, map.Camera.ViewLevel));
        play.Finish();
        // The next attack is followed again.
        play.Hear(Blast(Voxel(18, 12)));
        Assert.Equal(At(18, 12), map.Camera.CenterPosition);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void TheMapShowsTheLevelOfAHitThatTheCameraFollows(bool follows, int level)
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        play.Hear(Shoots(id, Bare with { CameraFollows = follows }), Lands(id, Voxel(12, 10, 1)));
        for (var guard = 0; guard < 50 && map.Explosions.Count == 0; guard++) play.Tick();
        Assert.Equal((level, 10, 10), (map.Camera.ViewLevel, map.Camera.CenterPosition.X, map.Camera.CenterPosition.Y));
        play.Finish();
        // It comes back with the camera.
        Assert.Equal(0, map.Camera.ViewLevel);
    }

    // ---- the attack around them ----

    /// <summary>ProjectileFlyBState::think: the weapon goes down with the last impact, and each further shot leaves a call after the one before has done its work, from where the first was aimed.</summary>
    [Fact]
    public void ABurstGoesBackToWhereItWasAimedFromAndLowersTheWeaponAfterItsLastHit()
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        var aimed = map.Camera.MapOffset;
        play.Hear(Shoots(id, last: false) with { Impact = 4 }, Blast(Voxel(18, 12)), Shoots(id) with { Impact = 4 }, Lands(id, Voxel(12, 10)));
        var seen = While(play, () => (Flies: map.Projectile is not null, Hits: map.Explosions.Count != 0, Up: Pose(play, id).Motion == BattleMotion.Aiming, Away: map.Camera.MapOffset != aimed));
        Assert.All(seen, static now => Assert.True(now.Up));
        // It is away for the blast and the call after it, and at home for every flight and for the hit.
        Assert.All(seen, static now => Assert.False(now.Flies && now.Away));
        Assert.False(seen[^1].Away);
        Assert.Contains(seen, static now => now.Away);
        // A call between the blast and the next shot, none between the shot and its hit.
        Assert.Equal("FHWFH", string.Concat(seen.Select(static now => now.Flies ? 'F' : now.Hits ? 'H' : 'W').Aggregate("", static (all, now) => all.EndsWith(now) ? all : all + now)));
        Assert.Single(seen, static now => !now.Flies && !now.Hits);
        Assert.Equal((BattleMotion.None, aimed), (Pose(play, id).Motion, map.Camera.MapOffset));
    }

    /// <summary>A shot that leaves the map hits nothing, and the unit lowers its weapon at once.</summary>
    [Theory]
    [InlineData(5, false)]
    [InlineData(4, true)]
    public void TheWeaponIsUpDuringTheLastImpactAlone(int impact, bool up)
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        play.Hear(Shoots(id) with { Impact = impact }, Lands(id, Voxel(12, 10)), Blast(Voxel(12, 10), chained: true));
        for (var guard = 0; guard < 50 && map.Explosions.Count == 0; guard++) play.Tick();
        Assert.Equal(up, Pose(play, id).Motion == BattleMotion.Aiming);
        play.Tick(3);
        Assert.Equal((BattleImpactKind.Blast, BattleMotion.None), (map.Explosions[0].Kind, Pose(play, id).Motion));
    }

    /// <summary><c>BattleAction::cameraPosition</c>: a player's attack and a reaction have one, the AI's on its turn and a panicking unit's have none.</summary>
    [Theory]
    [InlineData(BattleFaction.Player, true, false, true)]
    [InlineData(BattleFaction.Player, false, false, true)]
    [InlineData(BattleFaction.Hostile, true, false, true)]
    [InlineData(BattleFaction.Hostile, false, false, false)]
    [InlineData(BattleFaction.Player, true, true, false)]
    public void TheCameraComesBackAfterAPlayersAttackAndAfterAReaction(BattleFaction side, bool soldier, bool panics, bool returns)
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, soldier ? play.Arena.Soldier.Id : play.Arena.Alien.Id);
        if (side != BattleFaction.Player) map.Model.Apply(new BattleSideChanged(2, side));
        map.Camera.CenterOnPosition(At(10, 10));
        var before = map.Camera.MapOffset;
        // With noAlienPanicMessages an unseen unit without a sound panics without an infobox.
        if (panics) play.Hear(new UnitPanicked(id, true, false), Shoots(id) with { Impact = 4 }, Blast(Voxel(18, 12)));
        else play.Hear(Shoots(id) with { Impact = 4 }, Blast(Voxel(18, 12)));
        for (var guard = 0; guard < 400 && (play.Screen.IsPlaying || play.Top != play.Screen); guard++) play.Tick();
        Assert.False(play.Screen.IsPlaying);
        Assert.Equal(returns, map.Camera.MapOffset == before);
        // A press comes back too.
        if (!returns || panics) return;
        play.Hear(Shoots(id) with { Impact = 4 }, Blast(Voxel(18, 12)));
        play.Click(100, 60);
        Assert.Equal((false, 0, before), (play.Screen.IsPlaying, map.Explosions.Count, map.Camera.MapOffset));
    }

    /// <summary>The way back is the camera's place at the click, also when the player scrolls while the unit turns; it comes after the deaths and before another unit's step.</summary>
    [Fact]
    public void TheCameraComesBackAfterAllThatTheAttackDid()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (map, soldier, alien) = (play.Screen.Map, play.Arena.Soldier.Id, play.Arena.Alien.Id);
        var before = map.Camera.MapOffset;
        play.Hear(new UnitTurned(soldier, 4, 2, 0, BattleTurnStop.Arrived), Shoots(soldier) with { Impact = 4 }, Blast(Voxel(18, 12)), Falls(alien, frames: 3),
            Go(soldier, At(10, 10), At(11, 10), 2));
        map.Camera.JumpXY(9, 5);
        for (var guard = 0; guard < 100 && Pose(play, alien).Motion != BattleMotion.Collapsing; guard++) play.Tick();
        Assert.NotEqual(before, map.Camera.MapOffset);
        for (var guard = 0; guard < 100 && map.MovingUnitId is null; guard++) play.Tick();
        Assert.Equal(before, map.Camera.MapOffset);
    }

    /// <summary>A launch flies on from its waypoint, where the camera has followed it.</summary>
    [Theory]
    [InlineData(BattleAimKind.Launch, true)]
    [InlineData(BattleAimKind.SnapShot, false)]
    public void TheNextLegOfALaunchLeavesTheCameraWhereItIs(BattleAimKind kind, bool stays)
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        map.Camera.CenterOnPosition(At(10, 10));
        var before = map.Camera.MapOffset;
        play.Hear(Shoots(id, kind: kind, last: false), Shoots(id, kind: kind));
        map.Camera.JumpXY(16, 8);
        var scrolled = map.Camera.MapOffset;
        Assert.NotEqual(before, scrolled);
        while (map.Projectile is not null) play.Tick();
        for (var guard = 0; guard < 50 && map.Projectile is null; guard++) play.Tick();
        Assert.NotNull(map.Projectile);
        Assert.Equal(stays ? scrolled : before, map.Camera.MapOffset);
    }

    // ---- blows and minds ----

    /// <summary>MeleeAttackBState::think lets go of a map that is dragged once the blow is over.</summary>
    [Fact]
    public void ABlowLetsGoOfTheMap()
    {
        using var play = new Playing(mods, Mover(), With(("battleDragScrollButton", "3")));
        var (camera, id) = (play.Screen.Map.Camera, play.Arena.Soldier.Id);
        play.Down(100, 60, Right);
        play.Hear(Strikes(id, play.Arena.Alien.Id, Voxel(11, 10)));
        Assert.True(Drags());
        Assert.True(play.Screen.IsPlaying);
        for (var guard = 0; guard < 50 && play.Screen.IsPlaying; guard++) play.Tick();
        Assert.False(Drags());

        bool Drags()
        {
            var before = camera.MapOffset;
            for (var move = 0; move < 2; move++)
            {
                play.Now += 200;
                var at = ScreenHarness.LayerPress(play.Context.Layer, 100, 60);
                play.Context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, at.X, at.Y, 20, 0, InterfaceAction.ButtonMask(Right)));
            }
            return camera.MapOffset != before;
        }
    }

    /// <summary>MeleeAttackBState: the weapon is up while the blow is shown, the second sound comes after it, and the next blow in a call of its own.</summary>
    [Fact]
    public void ABlowHasTheWeaponUpAndItsSecondSoundAtItsEnd()
    {
        using var play = new Playing(mods, Mover());
        var (map, id, other) = (play.Screen.Map, play.Arena.Soldier.Id, play.Arena.Alien.Id);
        var heard = Heard(play);
        play.Hear(Strikes(id, other, Voxel(11, 10)), Strikes(id, other, Voxel(11, 10), hurts: false));
        var seen = While(play, () => (Pose(play, id).Motion == BattleMotion.Aiming, map.Explosions.Count, heard.Count));
        Assert.Equal([(true, 1, 1), (true, 1, 1), (false, 0, 2), (true, 1, 3), (true, 1, 3)], seen);
        Assert.Equal([23, 24, 23], heard);
        Assert.Equal(BattleMotion.None, Pose(play, id).Motion);
    }

    /// <summary>What a side that saw nothing of a blow hears of it, one sound after the other.</summary>
    [Fact]
    public void AnUnseenBlowIsHeardInItsTime()
    {
        using var play = new Playing(mods, Mover());
        var heard = Heard(play);
        var blow = new BattleSoundHeard(new(23, 0), new(24, 0)) { Time = new(4, 50) };
        play.Hear(blow);
        Assert.Equal([23], heard);
        // Four frames of 50 milliseconds.
        Assert.InRange(While(play, () => 0).Count, 12, 16);
        Assert.Equal([23, 24], heard);
        play.Hear(new BattleSoundHeard(new(23, 0)));
        Assert.False(play.Screen.IsPlaying);
        play.Hear(blow);
        play.Click(100, 60);
        Assert.Equal((false, 24), (play.Screen.IsPlaying, heard[^1]));
    }

    /// <summary>ExplosionBState::init centres on a unit of X-COM's that is struck or attacked by a mind on the aliens' turn; one that the attack has won is X-COM's no more.</summary>
    [Theory]
    [InlineData("blow", BattleFaction.Hostile, true)]
    [InlineData("blow", BattleFaction.Player, false)]
    [InlineData("panic", BattleFaction.Hostile, true)]
    [InlineData("lost", BattleFaction.Hostile, true)]
    [InlineData("control", BattleFaction.Hostile, false)]
    [InlineData("use", BattleFaction.Hostile, true)]
    [InlineData("alien", BattleFaction.Hostile, false)]
    public void TheCameraShowsTheUnitThatTheAliensStrike(string attack, BattleFaction side, bool centers)
    {
        using var play = new Playing(mods, Mover());
        var (map, id, alien) = (play.Screen.Map, play.Arena.Soldier.Id, play.Arena.Alien.Id);
        map.Model.Apply(new BattleSideChanged(2, side));
        map.Camera.CenterOnPosition(At(18, 12));
        var at = Voxel(10, 10);
        play.Hear(attack switch
        {
            "blow" => Strikes(alien, id, at),
            "panic" => Thinks(alien, id, at, BattleAimKind.Panic, true),
            "lost" => Thinks(alien, id, at, BattleAimKind.MindControl, false),
            "control" => Thinks(alien, id, at, BattleAimKind.MindControl, true),
            "use" => new UnitPsiAttacked(alien, 900, id, BattleAimKind.Use, true),
            _ => Strikes(id, alien, at),
        });
        Assert.Equal(centers ? At(10, 10) : At(18, 12), map.Camera.CenterPosition);
        Assert.Equal(attack != "use", play.Screen.IsPlaying);
    }

    /// <summary>BattlescapeGame::psiAttackMessage: the box is there when the animation begins, which goes on when it is closed.</summary>
    [Fact]
    public void ThePsiAttacksInfoboxOpensOverItsAnimation()
    {
        using var play = new Playing(mods, Mover());
        var (map, id, other) = (play.Screen.Map, play.Arena.Soldier.Id, play.Arena.Alien.Id);
        play.Hear(Thinks(id, other, Voxel(15, 10), BattleAimKind.Panic, true), new PsiAttackNoticed(-1, BattlePsiNotice.MoraleAttack));
        Assert.Equal((1, "STR_MORALE_ATTACK_SUCCESSFUL"), (map.Explosions.Count, Assert.IsType<InfoboxState>(play.Top).Text.Content));
        play.Click(100, 60);
        play.Tick();
        Assert.Equal((play.Screen, 1), (play.Top, map.Explosions.Count));
        play.Finish();
        Assert.False(play.Screen.IsPlaying);
        // The aliens' victim, seen or not, is named.
        play.Hear(new PsiAttackNoticed(-1, BattlePsiNotice.AlienControl) { UnitType = "STR_CIVILIAN", Gender = 1 });
        Assert.Equal("STR_CIVILIAN STR_IS_UNDER_ALIEN_CONTROL_FEMALE", Assert.IsType<InfoboxState>(play.Top).Text.Content);
    }

    /// <summary>A press in the call between two blows shows what follows in its order: a unit that the side loses from sight as it moves is there until its own step or turn is over.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APressBetweenTwoBlowsLeavesNothingToShowTooEarly(bool steps)
    {
        using var play = new Playing(mods, Mover());
        var (map, id, other) = (play.Screen.Map, play.Arena.Soldier.Id, play.Arena.Alien.Id);
        play.Hear(Strikes(id, other, Voxel(11, 10)), Strikes(id, other, Voxel(11, 10)), steps ? Go(other, At(15, 10), At(16, 10), 2) : new UnitTurned(other, 4, 2, 0, BattleTurnStop.Arrived),
            new BattleSightChanged(BattleFaction.Player, [], [], [other]));
        for (var guard = 0; guard < 50 && map.Explosions.Count != 0; guard++) play.Tick();
        Assert.True(play.Screen.IsPlaying);
        play.Click(100, 60);
        Assert.Equal((false, false), (play.Screen.IsPlaying, map.Model.Units.ContainsKey(other)));
    }

    // ---- units that go down ----

    private static UnitCollapsed Falls(int unit, int frames = 0, int sound = 26) => new(unit) { Frames = frames, Instant = frames == 0, Sound = new(sound, 0) };

    private static BattleUnitsChanged Out(Playing play, int unit) => new(BattleFaction.Player, [Shown(play, unit) with { IsOut = true, Position = null, Direction = 3 }]);

    /// <summary>UnitDieBState::think: an eighth of a turn each 33 milliseconds up to the third, the cry as the unit starts to fall, a frame each 100, and two calls more with its body there.</summary>
    [Fact]
    public void AUnitTurnsAndCollapsesAFrameACallAndItsBodyTakesItsPlace()
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Alien.Id);
        var heard = Heard(play);
        map.Model.Apply(new BattleUnitsChanged(BattleFaction.Player, [Shown(play, id) with { Direction = 1, TurretDirection = 1, Look = Shown(play, id).Look! with { TurretType = 0 } }]));
        play.Hear(new UnitDied(id, -1), Falls(id, frames: 3) with { Burn = [2, 4, 6] }, Out(play, id));
        var seen = Runs(While(play, () =>
        {
            var (unit, motion) = (Shown(play, id), map.Model.MotionOf(id));
            if (!unit.IsOut) Assert.Equal(unit.Direction, unit.TurretDirection);
            return (unit.Direction, motion.Motion, motion.FallingPhase, motion.Burn, unit.IsOut, heard.Count);
        }));
        Assert.Equal(
        [
            (1, BattleMotion.None, 0, 2, false, 0), (2, BattleMotion.None, 0, 2, false, 0), (3, BattleMotion.None, 0, 2, false, 0),
            (3, BattleMotion.Collapsing, 0, 2, false, 1), (3, BattleMotion.Collapsing, 1, 4, false, 1), (3, BattleMotion.Collapsing, 2, 6, false, 1), (3, BattleMotion.None, 0, 0, true, 1),
        ], seen.Select(static part => part.Value));
        // Ticks of 16 milliseconds: 33 for each eighth, 100 for each frame, twice that for the body.
        Assert.All(seen.Take(2), static part => Assert.InRange(part.Count, 2, 3));
        Assert.All(seen.Skip(2).Take(4), static part => Assert.InRange(part.Count, 6, 7));
        Assert.InRange(seen[^1].Count, 12, 14);
    }

    /// <summary>UnitDieBState::think calls convertUnit two calls before its end, so the unit that comes of the dead one stands there from then on.</summary>
    [Fact]
    public void AUnitThatTheDeadOneBecomesIsThereAtItsLastFrame()
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Alien.Id);
        var made = Shown(play, id) with { Id = 7000 };
        play.Hear(new UnitDied(id, -1), Falls(id, frames: 3), Out(play, id), new UnitSpawned(7000, At(15, 10), 3), new BattleSightChanged(BattleFaction.Player, [], [made], []), new UnitConverted(id, 7000));
        var seen = Runs(While(play, () => (Out: Shown(play, id).IsOut, Made: map.Model.Units.ContainsKey(7000))));
        Assert.Equal([(false, false), (true, true)], seen.Select(static part => part.Value));
        Assert.InRange(seen[1].Count, 12, 14);
    }

    /// <summary>ExplosionBState::explode spawns the weapon's unit after its impact has been shown.</summary>
    [Fact]
    public void AUnitThatAnImpactSpawnsComesWhenItIsOver()
    {
        using var play = new Playing(mods, Mover());
        var map = play.Screen.Map;
        play.Hear(Blast(Voxel(12, 10)), new UnitSpawned(7000, At(12, 10), 3), new BattleSightChanged(BattleFaction.Player, [], [Shown(play, play.Arena.Alien.Id) with { Id = 7000, Position = At(12, 10) }], []));
        Assert.NotEmpty(map.Explosions);
        Assert.All(While(play, () => map.Model.Units.ContainsKey(7000)), Assert.False);
        Assert.True(map.Model.Units.ContainsKey(7000));
    }

    /// <summary>UnitSprite::draw: a unit is burnt by the damage that was too much from the hit on, through the impact's animation; nothing of it is left when the unit is out or out of sight.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AUnitIsBurntFromTheHitThatWasTooMuch(bool hidden)
    {
        using var play = new Playing(mods, Mover());
        var (model, id) = (play.Screen.Map.Model, play.Arena.Alien.Id);
        var hit = new UnitHit(id, -1, -1, -1) { Burn = 2 };
        if (hidden) play.Hear(Lands(play.Arena.Soldier.Id, Voxel(15, 10)), hit, new BattleSightChanged(BattleFaction.Player, [], [], [id]));
        else play.Hear(Lands(play.Arena.Soldier.Id, Voxel(15, 10)), hit, new UnitDied(id, -1), Falls(id, frames: 3) with { Burn = [2, 4, 6] }, Out(play, id));
        if (!hidden)
        {
            Assert.NotEmpty(play.Screen.Map.Explosions);
            Assert.Equal([2, 4, 6, 0], Runs(While(play, () => model.MotionOf(id).Burn)).Select(static part => part.Value));
        }
        play.Finish();
        Assert.Equal(0, model.MotionOf(id).Burn);
    }

    /// <summary>
    /// ExplosionBState::explode: the blast that another one set off goes to the front, before the states of the first one's victims. They are out from the end of the first (instaFalling), so nothing draws them, and
    /// each has its three calls with its cry and its body afterwards, each with its infobox before the next.
    /// </summary>
    [Fact]
    public void AChainedBlastComesBeforeTheVictimsOfTheFirstHaveTheirCalls()
    {
        using var play = new Playing(mods, Mover());
        var (map, one, two) = (play.Screen.Map, play.Arena.Alien.Id, play.Arena.Soldier.Id);
        var heard = Heard(play);
        play.Hear(Blast(Voxel(12, 10)), new UnitDied(one, -1), new UnitDied(two, -1), Out(play, one), Out(play, two), Blast(Voxel(14, 10), chained: true) with { Sound = new(29, null) },
            Falls(two, sound: 27), new UnitCasualtyNoticed(two, BattleCasualtyNotice.Killed) { Name = "Ann" }, Falls(one));
        Assert.False(Shown(play, one).IsOut);
        for (var guard = 0; guard < 50 && heard.Count < 2; guard++) play.Tick();
        // The second blast begins in the call that ends the first.
        Assert.Equal((true, true, true), (Shown(play, one).IsOut, Shown(play, two).IsOut, map.Explosions.Count != 0));
        for (var guard = 0; guard < 50 && map.Explosions.Count != 0; guard++) play.Tick();
        Assert.Equal([0, 1, 1], While2(() => heard.Count - 2));
        Assert.IsType<InfoboxState>(play.Top);
        Assert.Equal([22, 29, 27], heard);
        play.Click(100, 60);
        play.Finish();
        Assert.Equal([22, 29, 27, 26], heard);

        List<int> While2(Func<int> now)
        {
            var seen = new List<int>();
            for (; play.Top == play.Screen && seen.Count < 100; play.Tick()) seen.Add(now());
            return seen;
        }
    }

    /// <summary>The same from a real shot: what the host tells of a blast that kills beside an explosive is shown in the reference's order.</summary>
    [Fact]
    public void ARealBlastThatSetsAnotherOffIsShownBeforeItsVictimsBody()
    {
        var arena = Duel(gun: Rifle, clip: "damageType: 3\npower: 90\ndamageAlter: {RandomType: 3}");
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 100, Stamina = 100, Firing = 100 };
        (arena.Soldier.TimeUnits, arena.Soldier.Energy) = (100, 100);
        arena.Alien.Health = 5;
        arena.Map.SetExplosive(arena.Tile(16, 10), 60, 0);
        using var play = new Playing(mods, arena);
        var (map, body) = (play.Screen.Map, false);
        play.Pick("STR_SNAP_SHOT");
        play.ClickTile(15, 10);
        var shown = new List<string>();
        for (var guard = 0; guard < 800 && play.Screen.IsPlaying; guard++, play.Tick())
        {
            body |= map.Model.Items.Values.Any(item => item.ItemType == "ALIEN_CORPSE") || map.Model.Tile(At(15, 10))?.Items.Count > 0;
            shown.Add(map.Explosions.Count != 0 ? body ? "blast with body" : Shown(play, arena.Alien.Id).IsOut ? "second" : "first" : body ? "body" : "");
        }
        Assert.Equal(["first", "second", "body"], Runs(shown.Where(static now => now.Length != 0)).Select(static part => part.Value));
        AssertShowsTheBattle(play);
    }

    /// <summary>A unit that is stunned makes no sound; one that another takes the place of has no frames.</summary>
    [Fact]
    public void AStunnedAndAConvertedUnitGoDownToo()
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Alien.Id);
        var heard = Heard(play);
        map.Model.Apply(new BattleUnitsChanged(BattleFaction.Player, [Shown(play, id) with { Direction = 3 }]));
        play.Hear(new UnitKnockedOut(id, -1), new UnitCollapsed(id) { Frames = 2 });
        Assert.Equal([0, 1], While(play, () => map.Model.MotionOf(id) is { Motion: BattleMotion.Collapsing } motion ? motion.FallingPhase : -1).Where(static phase => phase >= 0).Distinct());
        Assert.Empty(heard);
        map.Model.SetMotion(id, BattleUnitMotion.Rest);
        play.Hear(Falls(id) with { Instant = false });
        Assert.All(While(play, () => Pose(play, id).Motion), static motion => Assert.Equal(BattleMotion.None, motion));
        Assert.Equal([26], heard);
        // One that went out of sight before it went down is only heard, in its time.
        map.Model.Apply(new BattleSightChanged(BattleFaction.Player, [], [], [id]));
        play.Hear(Falls(id, sound: 27));
        Assert.True(play.Screen.IsPlaying);
        Assert.Equal([26], heard);
        play.Finish();
        Assert.Equal([26, 27], heard);
    }

    /// <summary>A death that a press skips is heard, and one that has cried is not heard again.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APressDuringACollapseLeavesOneCry(bool begun)
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Alien.Id);
        var heard = Heard(play);
        play.Hear(Falls(id, frames: 3), Out(play, id));
        for (var guard = 0; begun && guard < 100 && heard.Count == 0; guard++) play.Tick();
        Assert.Equal(begun ? 1 : 0, heard.Count);
        play.Click(100, 60);
        Assert.Equal([26], heard);
        Assert.Equal((false, true, BattleMotion.None), (play.Screen.IsPlaying, Shown(play, id).IsOut, map.Model.MotionOf(id).Motion));
    }

    /// <summary>A unit that goes out of sight as it collapses has its own pose when it is seen again.</summary>
    [Fact]
    public void AUnitThatGoesOutOfSightAsItCollapsesLiesThereNoMore()
    {
        using var play = new Playing(mods, Mover());
        var (model, id) = (play.Screen.Map.Model, play.Arena.Alien.Id);
        var alien = Shown(play, id);
        play.Hear(new UnitCollapsed(id) { Frames = 2 }, new BattleSightChanged(BattleFaction.Player, [], [], [id]));
        for (var guard = 0; guard < 100 && model.MotionOf(id).Motion != BattleMotion.Collapsing; guard++) play.Tick();
        Assert.Equal(BattleMotion.Collapsing, model.MotionOf(id).Motion);
        play.Finish();
        Assert.False(model.Units.ContainsKey(id));
        model.Apply(new BattleSightChanged(BattleFaction.Player, [], [alien], []));
        Assert.Equal(BattleMotion.None, model.MotionOf(id).Motion);
    }

    /// <summary>What the host does and the client shows in the end is the same, played or with every projectile brought to its end.</summary>
    [Theory]
    [InlineData("damageType: 3\npower: 60\ndamageAlter: {RandomType: 3}", false)]
    [InlineData("damageType: 3\npower: 60\ndamageAlter: {RandomType: 3}", true)]
    [InlineData("damageType: 1\npower: 200\ndamageAlter: {RandomType: 3}", false)]
    [InlineData("damageType: 1\npower: 200\ndamageAlter: {RandomType: 3}", true)]
    [InlineData("damageType: 6\npower: 200\ndamageAlter: {RandomType: 3}", false)]
    public void ARealShotAndItsVictimsAreShownToTheirEnd(string clip, bool skipped)
    {
        var arena = Duel(gun: Rifle, clip: clip);
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 100, Stamina = 100, Firing = 100 };
        (arena.Soldier.TimeUnits, arena.Soldier.Energy) = (100, 100);
        arena.Alien.Health = 5;
        using var play = new Playing(mods, arena);
        var (map, impacts, falls) = (play.Screen.Map, 0, 0);
        play.Pick("STR_SNAP_SHOT");
        play.ClickTile(15, 10);
        for (var guard = 0; guard < 800 && (play.Screen.IsPlaying || play.Top != play.Screen); guard++)
        {
            if (map.Explosions.Count != 0) impacts++;
            // One that a blast took is not drawn while its body is not there yet.
            if (map.Model.MotionOf(arena.Alien.Id).Motion == BattleMotion.Collapsing || Shown(play, arena.Alien.Id).IsOut) falls++;
            if (skipped) play.Click(100, 60, Right);
            play.Tick();
        }
        Assert.True(arena.Alien.IsOut);
        Assert.True(impacts > 10 && falls > 2, $"{impacts} impacts, {falls} falls");
        Assert.Empty(map.Explosions);
        Assert.Equal(BattleMotion.None, map.Model.MotionOf(arena.Alien.Id).Motion);
        AssertShowsTheBattle(play);
    }

    /// <summary>ProjectileFlyBState::cancel and mapClick while an action runs: the right button brings the projectile in the air to its end, and no press hides a shot of the player's own.</summary>
    [Fact]
    public void NoPressHidesTheShotsOfTheUnitsOwnBurst()
    {
        (int Flights, int Ticks) Fire(Action<Playing>? press)
        {
            var arena = Armed();
            // It looks away, so that it turns first.
            arena.Soldier.Direction = 6;
            arena.Alien.Health = 200;
            using var play = new Playing(mods, arena);
            var (map, flights, ticks) = (play.Screen.Map, 0, 0);
            play.Pick("STR_AUTO_SHOT");
            play.ClickTile(15, 10);
            Projectile? last = null;
            for (; ticks < 2000 && play.Screen.IsPlaying; ticks++)
            {
                if (map.Projectile is { } flying && flying != last)
                {
                    flights++;
                    last = flying;
                }
                press?.Invoke(play);
                play.Tick();
            }
            Assert.False(play.Screen.IsPlaying);
            AssertShowsTheBattle(play);
            return (flights, ticks);
        }

        var watched = Fire(null);
        Assert.Equal(3, watched.Flights);
        Assert.Equal(watched, Fire(static play => play.Click(100, 60)));
        Assert.Equal(watched, Fire(static play => play.Click(100, 60, Middle)));
        Assert.Equal(watched, Fire(static play => play.Key("keyBattleKneel")));
        var hurried = Fire(static play => play.Click(100, 60, Right));
        Assert.Equal(3, hurried.Flights);
        Assert.True(hurried.Ticks < watched.Ticks, $"{hurried.Ticks} calls of {watched.Ticks}");
    }

    // ---- what begins and ends an attack ----

    /// <summary>ProjectileFlyBState::think goes back before every further shot, also when a victim's infobox was open since the one before.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFurtherShotGoesBackAlsoAfterAnInfobox(bool box)
    {
        using var play = new Playing(mods, Mover());
        var (map, id, other) = (play.Screen.Map, play.Arena.Soldier.Id, play.Arena.Alien.Id);
        var aimed = map.Camera.MapOffset;
        List<ICampaignEvent> events = [Shoots(id, last: false) with { Impact = 4 }, Blast(Voxel(18, 12)), new UnitDied(other, id), Falls(other), Out(play, other), Shoots(id) with { Impact = 4 }];
        if (box) events.Insert(5, new UnitCasualtyNoticed(other, BattleCasualtyNotice.Killed) { Name = "Ann" });
        play.Hear([.. events]);
        for (var guard = 0; guard < 100 && map.Projectile is not null; guard++) play.Tick();
        var ticks = 0;
        for (var guard = 0; guard < 200 && map.Projectile is null; guard++)
        {
            if (play.Top != play.Screen)
            {
                Assert.NotEqual(aimed, map.Camera.MapOffset);
                play.Click(100, 60);
                Assert.Same(play.Screen, play.Top);
                ticks = 0;
            }
            play.Tick();
            ticks++;
        }
        // The shot begins in the tick after the window, and its projectile a call later.
        Assert.True(ticks > 1);
        Assert.NotNull(map.Projectile);
        Assert.Equal(aimed, map.Camera.MapOffset);
    }

    /// <summary>The first shot of a unit's next attack is no further one of the attack before, so it flies in the call that begins it.</summary>
    [Fact]
    public void TheFirstShotOfALaterAttackIsNoFurtherOne()
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        play.Hear(Shoots(id) with { Impact = 4 });
        play.Finish();
        Assert.Equal((false, true), (play.Screen.IsPlaying, map.Projectile is null));
        play.Hear(Shoots(id) with { Impact = 4 });
        Assert.NotNull(map.Projectile);
    }

    /// <summary>A blow and a psi attack have the camera's place of their beginning too.</summary>
    [Theory]
    [InlineData("blow")]
    [InlineData("mind")]
    [InlineData("use")]
    public void TheCameraComesBackAfterABlowAndAPsiAttack(string attack)
    {
        using var play = new Playing(mods, Mover());
        var (map, id, other) = (play.Screen.Map, play.Arena.Soldier.Id, play.Arena.Alien.Id);
        var before = map.Camera.MapOffset;
        play.Hear(attack switch
        {
            "blow" => Strikes(id, other, Voxel(11, 10)),
            "mind" => Thinks(id, other, Voxel(11, 10), BattleAimKind.Panic, true),
            _ => new UnitPsiAttacked(id, 900, other, BattleAimKind.Use, true),
        }, Blast(Voxel(18, 12), chained: true));
        for (var guard = 0; guard < 50 && map.Explosions is not [{ Kind: BattleImpactKind.Blast }, ..]; guard++) play.Tick();
        Assert.NotEqual(before, map.Camera.MapOffset);
        play.Finish();
        Assert.Equal((false, before), (play.Screen.IsPlaying, map.Camera.MapOffset));
    }

    /// <summary>A unit whose burst something stopped lowers its weapon when another one acts or the turn ends.</summary>
    [Theory]
    [InlineData("nothing", true)]
    [InlineData("blow", false)]
    [InlineData("mind", false)]
    [InlineData("panic", false)]
    [InlineData("side", false)]
    [InlineData("turn", false)]
    public void WhatEndsAnAttackLowersTheWeaponOfAStoppedBurst(string next, bool up)
    {
        using var play = new Playing(mods, Mover());
        var (map, id, other) = (play.Screen.Map, play.Arena.Soldier.Id, play.Arena.Alien.Id);
        ICampaignEvent[] then = next switch
        {
            "nothing" => [],
            "blow" => [Strikes(other, id, Voxel(10, 10))],
            "mind" => [Thinks(other, id, Voxel(10, 10), BattleAimKind.Panic, false)],
            "panic" => [new UnitPanicked(other, true, false) { UnitType = "STR_ALIEN" }],
            "side" => [new BattleSideChanged(1, BattleFaction.Hostile)],
            _ => [new NextTurnScreenPushed(1, BattleFaction.Hostile)],
        };
        play.Hear([Shoots(id, last: false) with { Impact = 4 }, .. then, Lands(-1, Voxel(12, 10))]);
        Assert.Equal(BattleMotion.Aiming, Pose(play, id).Motion);
        for (var guard = 0; guard < 100 && map.Explosions.Count == 0 && play.Top == play.Screen; guard++) play.Tick();
        Assert.True(map.Explosions.Count != 0 || play.Top != play.Screen);
        Assert.Equal(up, Pose(play, id).Motion == BattleMotion.Aiming);
    }

    /// <summary>The state of an attack ends in a call after all it did, so the next one's blow begins a call later.</summary>
    [Theory]
    [InlineData("nothing", 1)]
    [InlineData("collapse", 4)]
    [InlineData("fall", 10)]
    public void TheNextAttackBeginsACallAfterADeathOrAFall(string what, int calls)
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (map, id, other) = (play.Screen.Map, play.Arena.Soldier.Id, play.Arena.Alien.Id);
        ICampaignEvent[] before = what switch
        {
            "nothing" => [],
            "collapse" => [Falls(other)],
            _ => [new UnitFell(other, At(15, 10, 1), At(15, 10))],
        };
        play.Hear([Lands(id, Voxel(12, 10), frames: 1), .. before, Strikes(id, other, Voxel(11, 10))]);
        for (var guard = 0; guard < 50 && map.Explosions.Count != 0; guard++) play.Tick();
        var count = 0;
        for (; count < 100 && map.Explosions.Count == 0; count++) play.Tick();
        Assert.Equal(calls, count);
    }

    /// <summary>The camera comes back from the shots of a unit that panicked in an earlier turn.</summary>
    [Fact]
    public void APanicIsOverWhenNothingIsLeftToShow()
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        var before = map.Camera.MapOffset;
        play.Hear(new UnitPanicked(id, true, false));
        for (var guard = 0; guard < 400 && (play.Screen.IsPlaying || play.Top != play.Screen); guard++) play.Tick();
        play.Tick();
        play.Hear(Shoots(id) with { Impact = 4 }, Blast(Voxel(18, 12)));
        play.Finish();
        Assert.Equal((false, before), (play.Screen.IsPlaying, map.Camera.MapOffset));
    }

    /// <summary>The shots of a unit that the side does not see leave the camera on that unit's own turn.</summary>
    [Theory]
    [InlineData(BattleFaction.Hostile, false)]
    [InlineData(BattleFaction.Player, true)]
    public void TheCameraStaysAfterAnUnseenUnitsAttackOnItsTurn(BattleFaction side, bool returns)
    {
        using var play = new Playing(mods, Mover());
        var map = play.Screen.Map;
        map.Model.Apply(new BattleSideChanged(2, side));
        map.Camera.CenterOnPosition(At(10, 10));
        var before = map.Camera.MapOffset;
        play.Hear(Shoots(-1) with { Impact = 4 }, Blast(Voxel(18, 12)));
        play.Finish();
        Assert.False(play.Screen.IsPlaying);
        Assert.Equal(returns, map.Camera.MapOffset == before);
    }

    /// <summary>Each thing that an impact may have done lets what is told after it show from the first call too.</summary>
    [Theory]
    [InlineData("hit")]
    [InlineData("burns")]
    [InlineData("controlled")]
    [InlineData("fire")]
    [InlineData("part")]
    [InlineData("door")]
    [InlineData("smoke")]
    [InlineData("floor")]
    [InlineData("sight")]
    [InlineData("dark")]
    [InlineData("items")]
    [InlineData("scripts")]
    [InlineData("message")]
    [InlineData("outcome")]
    public void AllThatAnImpactDidIsShownFromItsBeginning(string what)
    {
        using var play = new Playing(mods, Mover());
        var (id, at) = (play.Arena.Soldier.Id, At(12, 10));
        ICampaignEvent did = what switch
        {
            "hit" => new UnitHit(id, -1, 3, 7),
            "burns" => new UnitIgnited(id, 2),
            "controlled" => new UnitMindControlled(play.Arena.Alien.Id, id, BattleFaction.Player, 0),
            "fire" => new TileIgnited(at, 2),
            "part" => new TilePartChanged(at, BattleTilePart.ObjectPart, null),
            "door" => new TileDoorChanged(at, BattleTilePart.WestWall, true, false),
            "smoke" => new TileSmokeChanged(at, 3, 0),
            "floor" => new TileItemsChanged(at, []),
            "sight" => new BattleSightChanged(BattleFaction.Player, [], [], []),
            "dark" => new BattleDarkTerrainChanged(BattleFaction.Player, []),
            "items" => new BattleItemsChanged(BattleFaction.Player, [], []),
            "scripts" => new BattleScriptValuesChanged(BattleFaction.Player, null, [], [], [], []),
            "message" => new BattleMessageFlashed("STR_KEY", [], false),
            _ => new BattleOutcomePending(false, false, 0),
        };
        play.Hear(Blast(Voxel(12, 10)), did, new BattleUnitsChanged(BattleFaction.Player, [Shown(play, id) with { Values = Shown(play, id).Values! with { Health = 7 } }]));
        Assert.Equal((true, 7), (play.Screen.IsPlaying, Shown(play, id).Values!.Health));
    }

    /// <summary>What a walk set off is no longer the walk.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABlastAndADeathEndTheWalkThatTheyInterrupt(bool blast)
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (map, id, other) = (play.Screen.Map, play.Arena.Soldier.Id, play.Arena.Alien.Id);
        play.Hear(Go(id, At(10, 10), At(11, 10), 2), blast ? Blast(Voxel(12, 10)) : Falls(other, frames: 3));
        Assert.Equal(id, map.MovingUnitId);
        play.Tick(9);
        Assert.Equal((true, null), (play.Screen.IsPlaying, map.MovingUnitId));
    }

    /// <summary>Each value with the number of times it follows itself.</summary>
    private static List<(T Value, int Count)> Runs<T>(IEnumerable<T> values)
    {
        var runs = new List<(T Value, int Count)>();
        foreach (var value in values)
            if (runs is [.., var last] && Equals(last.Value, value)) runs[^1] = (value, last.Count + 1);
            else runs.Add((value, 1));
        return runs;
    }
}
