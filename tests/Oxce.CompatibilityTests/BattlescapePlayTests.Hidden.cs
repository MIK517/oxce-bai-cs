using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Menus;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 3 S22: the turn that the AI plays for another side, with the message that hides the map (<c>Map::draw</c>, <c>BattlescapeMessage</c>, <c>Map::refreshAIProgress</c>), the camera and the time of what is
/// not seen; and S21b, the sounds of a medikit, a mind probe and a priming.
/// </summary>
public sealed partial class BattlescapePlayTests
{
    private static AiUnitSelected At(Playing play, bool seen, int progress = 0, bool centers = false) => new(seen ? play.Arena.Alien.Id : -1, BattleFaction.Hostile, progress, centers);

    private static BattleSightChanged Hides(int unit) => new(BattleFaction.Player, [], [], [unit]);

    /// <summary>The aliens' turn, which the AI plays, at a unit that is not seen.</summary>
    private static Playing Hidden(BattleScreenMods mods, Arena? arena = null)
    {
        var play = new Playing(mods, arena ?? Mover(), Paced());
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile), At(play, seen: false));
        Assert.Equal((true, false), (play.Screen.Map.IsHidden, play.Screen.IsPlaying));
        return play;
    }

    // ---- the message ----

    [Fact]
    public void TheMapIsHiddenInTheAisTurnWhileItsUnitIsNotSeen()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (map, id) = (play.Screen.Map, play.Arena.Alien.Id);
        var alien = Shown(play, id);
        Assert.False(map.IsHidden);
        // A side that a player plays tells of no unit of the AI's.
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile));
        Assert.False(map.IsHidden);
        play.Hear(At(play, seen: false));
        Assert.True(map.IsHidden);
        play.Hear(At(play, seen: true));
        Assert.False(map.IsHidden);
        play.Hear(Hides(id));
        Assert.True(map.IsHidden);
        // It comes into sight again; another unit that does leaves the map hidden.
        play.Hear(new BattleSightChanged(BattleFaction.Player, [], [alien], []) { AiUnitId = id });
        Assert.False(map.IsHidden);
        play.Hear(At(play, seen: false));
        play.Hear(new BattleSightChanged(BattleFaction.Player, [], [alien], []));
        Assert.True(map.IsHidden);
        // A side after it that a player plays has none of the AI's again.
        play.Hear(new BattleSideChanged(1, BattleFaction.Neutral));
        Assert.False(map.IsHidden);
        play.Hear(At(play, seen: false));
        // The next side is X-COM's.
        play.Hear(new BattleSideChanged(2, BattleFaction.Player));
        Assert.False(map.IsHidden);
        // On its own turn nothing is hidden, whoever the AI plays there.
        play.Hear(At(play, seen: false));
        Assert.False(map.IsHidden);
    }

    /// <summary>_projectileInFOV and _explosionInFOV: the map comes for a shot of a unit that is not seen where the shot is, and for its impact, and goes again.</summary>
    [Fact]
    public void AShotOutOfTheDarkShowsTheMapWhereItIsSeen()
    {
        using var play = Hidden(mods);
        var map = play.Screen.Map;
        var shot = Shoots(-1) with { Gaps = [new(0, 12), new(14, 6)] };
        play.Hear(shot, Lands(-1, Voxel(12, 10)));
        var seen = While(play, () => (map.IsHidden, map.Projectile is { IsSeen: true } flying ? flying.Position.X - 168 : -1, map.Explosions.Count));
        // Twelve voxels in the dark at six a call, fourteen in sight, six in the dark and the last six, and then the impact's three frames.
        Assert.Equal([(true, -1, 0), (true, -1, 0), (false, 0, 0), (false, 6, 0), (false, 12, 0), (true, -1, 0), (false, 18, 0), (false, -1, 1), (false, -1, 1), (false, -1, 1)], seen);
        Assert.True(map.IsHidden);
        play.Hear(Blast(Voxel(14, 10)));
        Assert.All(While(play, () => map.IsHidden), Assert.False);
        Assert.True(map.IsHidden);
    }

    /// <summary>Map::setUnitDying: a unit of X-COM's that turns and collapses is shown, not another side's and not one that a blast took.</summary>
    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(false, false, false, false)]
    public void TheMapShowsAUnitOfTheSidesThatDies(bool own, bool instant, bool pressed, bool shows)
    {
        using var play = Hidden(mods);
        var (map, id) = (play.Screen.Map, own ? play.Arena.Soldier.Id : play.Arena.Alien.Id);
        play.Hear(Falls(id, frames: instant ? 0 : 2), Out(play, id));
        Assert.True(play.Screen.IsPlaying);
        if (pressed) play.Click(100, 60);
        else Assert.All(While(play, () => map.IsHidden), hidden => Assert.Equal(!shows, hidden));
        Assert.Equal((false, true), (play.Screen.IsPlaying, map.IsHidden));
    }

    /// <summary>Map::draw asks for the visible flag of the AI's unit, which is out with its last frame: the map is hidden for the two calls after it.</summary>
    [Fact]
    public void TheMapGoesWhenTheAisUnitIsOut()
    {
        using var play = Hidden(mods);
        var (map, id) = (play.Screen.Map, play.Arena.Alien.Id);
        play.Hear(At(play, seen: true), Falls(id, frames: 3), Out(play, id));
        var seen = Runs(While(play, () => (Shown(play, id).IsOut, map.IsHidden)));
        Assert.Equal([(false, false), (true, true)], seen.Select(static part => part.Value));
        Assert.True(map.IsHidden);
    }

    /// <summary>Map::refreshAIProgress, and handleAI's camera on the next unit, each a frame of the application; nothing else of a unit that is not seen takes one.</summary>
    [Fact]
    public void TheAisProgressAndItsNextUnitAreShownOneAfterTheOther()
    {
        using var play = Hidden(mods);
        var (map, away) = (play.Screen.Map, At(3, 3));
        map.Camera.CenterOnPosition(away);
        play.Hear(At(play, false, 10), At(play, false, 10), At(play, false, 40), At(play, true, 40), At(play, true, 50), At(play, true, 60, centers: true), At(play, false, 70), At(play, false, 70));
        var shown = new List<(int, bool, BattlePosition)>();
        for (var tick = 0; tick < 6; tick++, play.Tick()) shown.Add((map.Model.AiPercent, map.IsHidden, map.Camera.CenterPosition));
        Assert.Equal([(10, true, away), (40, true, away), (40, false, away), (60, false, At(15, 10)), (70, true, At(15, 10)), (70, true, At(15, 10))], shown);
        Assert.False(play.Screen.IsPlaying);
        // One that the side saw when the AI chose it and that is gone since.
        map.Camera.CenterOnPosition(away);
        play.Hear(Hides(play.Arena.Alien.Id), At(play, true, 80, centers: true));
        Assert.Equal((true, away), (map.IsHidden, map.Camera.CenterPosition));
    }

    /// <summary>handleAI runs when all states are done: the attack before it is over, with the camera's way back after a reaction, and so is a walk that the side has not seen the end of.</summary>
    [Fact]
    public void TheAisNextUnitComesWhenTheAttackAndTheWalkBeforeItAreOver()
    {
        using var play = Hidden(mods);
        var (map, soldier, alien) = (play.Screen.Map, play.Arena.Soldier.Id, play.Arena.Alien.Id);
        map.Camera.CenterOnPosition(At(3, 3));
        play.Hear(Shoots(soldier, last: false), At(play, true, 10, centers: true), Shoots(soldier));
        for (var guard = 0; guard < 100 && map.Model.AiPercent == 0; guard++) play.Tick();
        Assert.Equal((At(15, 10), BattleMotion.None), (map.Camera.CenterPosition, Pose(play, soldier).Motion));
        play.Tick(2);
        Assert.Equal((true, At(15, 10)), (map.Projectile is not null, map.Camera.CenterPosition));
        play.Finish();
        foreach (var next in new ICampaignEvent[] { At(play, false, 50), new BattleSoundHeard(null) { Time = new(5, 16) } })
        {
            play.Hear(Go(alien, At(15, 10), At(14, 10), 6), next, new BattleSoundHeard(new(1, 0)) { Time = new(5, 16) });
            Assert.Equal(alien, map.MovingUnitId);
            while (map.Model.MotionOf(alien).Motion != BattleMotion.None || map.Model.Units[alien].Position == At(15, 10)) play.Tick();
            Assert.Equal((true, null), (play.Screen.IsPlaying, map.MovingUnitId));
            play.Finish();
            play.Hear(Go(alien, At(14, 10), At(15, 10), 2));
            play.Finish();
        }
    }

    // ---- the time of what is not seen ----

    /// <summary>ProjectileFlyBState flies on whether X-COM sees it or not, as fast as the player's options say, with its sounds at both ends.</summary>
    [Theory]
    [InlineData(20, 0, 0, false, false, 4)]
    [InlineData(20, 4, 0, false, false, 2)]
    [InlineData(20, 0, -5, false, false, 20)]
    [InlineData(20, 0, 0, true, false, 2)]
    [InlineData(20, 0, 0, false, true, 1)]
    public void AShotThatIsNotSeenTakesItsTime(int voxels, int ammo, int weapon, bool thrown, bool instant, int calls)
    {
        using var play = new Playing(mods, Mover(), Paced(("battleFireSpeed", "6"), ("battleThrownSpeed", "12")));
        var (map, heard, camera) = (play.Screen.Map, Heard(play), play.Screen.Map.Camera.MapOffset);
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile), At(play, seen: false));
        var shot = new UnitFired(-1, -1, -1, thrown ? BattleAimKind.Throw : BattleAimKind.SnapShot, [], 4)
        {
            Gaps = [new(0, voxels)],
            Unseen = new(ammo, weapon, thrown, instant, true),
            FireSound = new(3, 0),
            LandingSound = thrown ? new(4, 1) : null,
            IsLast = true,
        };
        play.Hear(shot);
        Assert.Equal([3], heard);
        Assert.Equal(Enumerable.Repeat((true, 1), calls), While(play, () => (map.IsHidden, heard.Count)));
        Assert.Equal(thrown ? [3, 4] : [3], heard);
        Assert.Null(map.Projectile);
        // The next shot of a burst begins in a call of its own, and a press ends both where the camera is.
        play.Hear(shot with { IsLast = false }, shot);
        Assert.Equal(2 * calls + 1, While(play, () => 0).Count);
        play.Hear(shot);
        play.Click(100, 60);
        Assert.Equal((false, camera), (play.Screen.IsPlaying, map.Camera.MapOffset));
    }

    /// <summary>UnitDieBState of a unit that is not seen: it turns, cries as it falls and lies there; and an impact's frames.</summary>
    [Fact]
    public void ADeathThatIsNotSeenIsHeardOnceTheUnitHasTurned()
    {
        using var play = new Playing(mods, Mover());
        var heard = Heard(play);
        List<int> Calls(BattleSoundHeard fallen)
        {
            heard.Clear();
            play.Tick(10);
            play.Hear(fallen);
            return While(play, () => heard.Count);
        }

        var falls = new UnitCollapsed(-1) { Turns = 3, Frames = 2 }.Time;
        Assert.Equal(new BattleUnseenTime(5, 100, 3), falls);
        // Three eighths of 33 milliseconds, the cry after a tenth of a second, and four tenths more, at 16 a tick.
        var silent = Calls(new BattleSoundHeard(new(26, 0)) { Time = falls });
        Assert.InRange(silent.Count(static count => count == 0), 12, 17);
        Assert.InRange(silent.Count(static count => count == 1), 24, 29);
        Assert.InRange(Calls(new BattleSoundHeard(new(26, 0)) { Time = falls with { Turns = 0 } }).Count(static count => count == 0), 1, 7);
        // An impact is heard as it begins.
        var hit = Calls(new BattleSoundHeard(new(21, 0)) { Time = new(3, 50) });
        Assert.InRange(hit.Count, 9, 12);
        Assert.All(hit, static count => Assert.Equal(1, count));
        // A press leaves one cry, before it and after it.
        foreach (var ticks in new[] { 0, 25 })
        {
            heard.Clear();
            play.Hear(new BattleSoundHeard(new(26, 0)) { Time = falls });
            play.Tick(ticks);
            play.Click(100, 60);
            Assert.Equal((false, 26), (play.Screen.IsPlaying, Assert.Single(heard)));
        }
    }

    /// <summary>ExplosionBState::init has done what the hit did when it begins, and the shooter lowers its weapon after it, also where the tile is not seen.</summary>
    [Fact]
    public void WhatAnImpactOutOfSightDidShowsWithItAndTheWeaponGoesDownAfterIt()
    {
        using var play = new Playing(mods, Mover());
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        var hurt = Shown(play, id) with { Values = Shown(play, id).Values! with { Health = 7 } };
        play.Hear(Shoots(id) with { Impact = 4 }, new BattleSoundHeard(new(21, 0)) { Time = new(3, 16) }, new BattleUnitsChanged(BattleFaction.Player, [hurt]), new BattleSoundHeard(null) { Time = new(9, 16) });
        for (var guard = 0; guard < 100 && map.Projectile is not null; guard++) play.Tick();
        Assert.Equal((7, BattleMotion.Aiming), (Shown(play, id).Values!.Health, Pose(play, id).Motion));
        play.Tick(3);
        Assert.Equal((true, BattleMotion.None), (play.Screen.IsPlaying, Pose(play, id).Motion));
        // The next blow begins in a call of its own, as after an impact that is seen.
        play.Finish();
        play.Hear(new BattleSoundHeard(null) { Time = new(3, 16) }, Strikes(id, play.Arena.Alien.Id, Voxel(11, 10)));
        Assert.Equal([0, 0, 0, 0, 1, 1], While(play, () => map.Explosions.Count));
    }

    /// <summary>ExplosionBState has all the pellets of a shotgun in one list: those that hit in sight show with the first, which does not, and the state is over with the last of them.</summary>
    [Theory]
    [InlineData(3, 3)]
    [InlineData(2, 5)]
    [InlineData(5, 3)]
    public void ThePelletsThatAreSeenAreShownToTheirEndWithAFirstOneThatIsNot(int first, int frames)
    {
        using var play = Hidden(mods);
        var map = play.Screen.Map;
        ICampaignEvent[] hits = [new BattleSoundHeard(new(21, 0)) { Time = new(first, 16) }, new UnitPelletLanded(-1, -1, -1, Voxel(13, 10), 4, 2, frames), new UnitPelletLanded(-1, -1, -1, Voxel(14, 10), 4, 2, 3)];
        play.Hear(hits);
        var seen = While(play, () => (string.Join(' ', map.Explosions.Select(static sprite => sprite.Frame)), map.IsHidden));
        Assert.Equal(Enumerable.Range(0, Math.Max(first, frames)).Select(call => (string.Join(' ', new[] { (2, frames), (2, 3) }.Where(pellet => call < pellet.Item2).Select(pellet => pellet.Item1 + call)), call >= frames)), seen);
        Assert.Equal((0, true), (map.Explosions.Count, map.IsHidden));
        play.Hear(hits);
        Assert.Equal((2, false), (map.Explosions.Count, map.IsHidden));
        play.Click(100, 60);
        Assert.Equal((false, 0, true), (play.Screen.IsPlaying, map.Explosions.Count, map.IsHidden));
    }

    /// <summary>A blow or a mind's attack of which the side sees a unit but not the place has nothing to show there, and takes its time.</summary>
    [Fact]
    public void AnAttackWhoseTileIsNotSeenTakesItsTime()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (id, heard) = (play.Arena.Soldier.Id, Heard(play));
        play.Hear(Strikes(id, -1, null) with { Time = new(5, 16) });
        Assert.Equal([1, 1, 1, 1, 1], While(play, () => heard.Count));
        Assert.Equal([23, 24], heard);
        play.Hear(new UnitPsiAttacked(-1, -1, id, BattleAimKind.Panic, false) { Time = new(7, 16) });
        Assert.Equal(7, While(play, () => 0).Count);
        // At its own interval.
        play.Hear(Strikes(id, -1, null) with { Time = new(2, 160) });
        Assert.InRange(While(play, () => 0).Count, 18, 21);
    }

    /// <summary>handleAI has the camera on its unit from the beginning, so one that comes out of the dark is on the screen for what it does there.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCameraGoesToTheAisUnitThatComesIntoSight(bool pressed)
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (map, id, away) = (play.Screen.Map, play.Arena.Alien.Id, At(3, 3));
        var alien = Shown(play, id);
        BattleSightChanged Comes(BattlePosition at, bool ais = true) => new(BattleFaction.Player, [], [alien with { Position = at }], []) { AiUnitId = ais ? id : null };
        void Hide(BattlePosition camera)
        {
            play.Hear(new BattleSideChanged(1, BattleFaction.Hostile), Hides(id), At(play, seen: false));
            map.Camera.CenterOnPosition(camera);
        }

        void Hear(params ICampaignEvent[] events)
        {
            play.Hear(events);
            if (pressed && play.Screen.IsPlaying) play.Click(100, 60);
            play.Finish();
        }

        Hide(away);
        play.Hear(Comes(At(15, 10)));
        Assert.Equal((At(15, 10), false), (map.Camera.CenterPosition, map.IsHidden));
        // Another unit that is seen leaves it.
        Hide(away);
        Hear(Comes(At(15, 10), ais: false));
        Assert.Equal(away, map.Camera.CenterPosition);
        // On the screen the level is all that changes, as at a step.
        Hide(At(14, 10));
        var offset = map.Camera.MapOffset;
        Hear(Comes(At(15, 10, 1)));
        Assert.Equal((1, offset.X, offset.Y), (map.Camera.ViewLevel, map.Camera.MapOffset.X, map.Camera.MapOffset.Y));
        // What an impact lights waits for its end, and the camera comes back from a reaction to the unit that it answered.
        Hide(away);
        play.Hear(Lands(-1, Voxel(4, 3)), Comes(At(15, 10)));
        Assert.Equal((1, away), (map.Explosions.Count, map.Camera.CenterPosition));
        Hear();
        Assert.Equal(At(15, 10), map.Camera.CenterPosition);
        Hide(away);
        Assert.False(map.Camera.IsOnScreen(At(15, 10), unitWalking: false, 0, boundary: false));
        Hear(Shoots(play.Arena.Soldier.Id, last: false), Comes(At(15, 10)), Shoots(play.Arena.Soldier.Id));
        Assert.True(map.Camera.IsOnScreen(At(15, 10), unitWalking: false, 0, boundary: false));
        // From where the unit is on the screen it comes back to the same place, on the unit's level, wherever the attack has taken it meanwhile.
        BattlePosition Returns(BattlePosition from)
        {
            Hide(from);
            play.Hear(Shoots(play.Arena.Soldier.Id, last: false), Comes(At(15, 10, 1)), Shoots(play.Arena.Soldier.Id));
            Assert.True(play.Screen.IsPlaying);
            map.Camera.CenterOnPosition(At(12, 10));
            Hear();
            return map.Camera.MapOffset;
        }

        Assert.Equal(offset with { Z = 1 }, Returns(At(14, 10)));
        // And to the unit where it is not, though the attack had it on the screen.
        var returned = Returns(away);
        map.Camera.CenterOnPosition(At(15, 10, 1));
        Assert.Equal(map.Camera.MapOffset, returned);
    }

    // ---- a turn of the AI's from the host ----

    /// <summary>The arena of <see cref="WithWalker"/> with the alien behind the soldier's back, where it walks unseen.</summary>
    private static Arena WithSneaker()
    {
        var arena = WithWalker();
        arena.Stand(arena.Alien, 4, 10, 6);
        arena.See();
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false);
        arena.Battle.AiDecider = new Walker(At(2, 10));
        return arena;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWholeTurnOfTheAisShowsTheMapForAUnitThatIsSeenAndTheMessageForOneThatIsNot(bool seen)
    {
        var arena = seen ? WithWalker() : WithSneaker();
        using var play = new Playing(mods, arena, Paced());
        var map = play.Screen.Map;
        play.Click(play.Screen.EndTurnButton);
        Assert.Equal(BattleFaction.Hostile, Assert.IsType<NextTurnState>(play.Top).Notice.Side);
        play.Key(' ');
        var hidden = new List<bool>();
        var progress = new List<int>();
        for (; ReferenceEquals(play.Top, play.Screen) && hidden.Count < 300; play.Tick())
        {
            hidden.Add(map.IsHidden);
            progress.Add(map.Model.AiPercent);
        }
        Assert.Equal(!seen, hidden[0]);
        // Once the AI has no unit left there is none to see.
        Assert.True(hidden[^1]);
        if (!seen) Assert.All(hidden, Assert.True);
        else Assert.True(hidden.Count(static now => !now) > 20);
        // Four time units a step of the sixty, and then the unit is done.
        Assert.Equal(progress.Order(), progress);
        Assert.Equal(100, progress[^1]);
        Assert.Equal(BattleFaction.Player, Assert.IsType<NextTurnState>(play.Top).Notice.Side);
        play.Key(' ');
        play.Tick();
        Assert.Equal((false, At(10, 10)), (map.IsHidden, map.Camera.CenterPosition));
        AssertShowsTheBattle(play);
        Assert.Equal(play.Context.HiddenMovementBackground, map.MessageBackground());
        // (NextTurnState draws another at each turn of X-COM's.)
        for (var guard = 0; guard < 100 && play.Context.HiddenMovementBackground == "TAC00.SCR"; guard++)
        {
            play.Hear(new NextTurnScreenPushed(2, BattleFaction.Player));
            play.Key(' ');
        }

        Assert.Equal("BACK_HARNESS", map.MessageBackground());
    }

    /// <summary>A press goes on to the next window of the turn: an infobox comes at its step, and what follows it waits for it.</summary>
    [Fact]
    public void APressInTheAisTurnGoesOnToTheNextInfoboxAndToTheTurnsEnd()
    {
        using var play = Hidden(mods);
        var (map, id) = (play.Screen.Map, play.Arena.Alien.Id);
        play.Hear(At(play, true, 10), Go(id, At(15, 10), At(14, 10), 6), new UnitPanicked(id, false, false) { UnitType = "ALIEN", Position = At(14, 10) }, Go(id, At(14, 10), At(13, 10), 6), At(play, false, 100),
            new BattleSideChanged(2, BattleFaction.Player), new NextTurnScreenPushed(2, BattleFaction.Player));
        Assert.True(play.Screen.IsPlaying);
        play.Click(100, 60);
        Assert.IsType<InfoboxState>(play.Top);
        Assert.Equal((At(14, 10), false), (Shown(play, id).Position, map.IsHidden));
        play.Key(' ');
        play.Tick(2);
        Assert.Equal((play.Screen, true), (play.Top, play.Screen.IsPlaying));
        play.Click(100, 60);
        Assert.Equal((At(13, 10), BattleFaction.Player), (Shown(play, id).Position, Assert.IsType<NextTurnState>(play.Top).Notice.Side));
    }

    /// <summary>A decision that shows the screen what the host has told so far, as the frames do while the host thinks on another thread.</summary>
    private sealed class Watcher(Action watch) : IBattleAiDecider
    {
        public void Think(BattleState battle, BattleAiAction action)
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number == 1 && action.Actor.Faction == BattleFaction.Hostile) (action.Type, action.Target) = (BattleActionType.Walk, At(18, 10));
            watch();
        }
    }

    [Fact]
    public void WhileTheHostThinksTheMessageTellsHowFarItIs()
    {
        var arena = WithWalker();
        var scheduler = new ManualSessionScheduler();
        using var play = new Playing(mods, arena, existing: new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler });
        var map = play.Screen.Map;
        var seen = new List<(bool, int, byte)>();
        arena.Battle.AiDecider = new Watcher(() =>
        {
            play.Tick(10);
            map.Draw();
            seen.Add((map.IsHidden, map.Message.Bar.Value, map.Message.Bar.Color));
        });
        play.Key("keyBattleEndTurn");
        play.Tick(2);
        Assert.False(map.IsHidden);
        while (scheduler.RunNext()) { }
        Assert.Equal([(true, 0, 33), (true, 20, 33)], seen);
        play.Tick();
        Assert.IsType<NextTurnState>(play.Top);
        Assert.Null(map.Thinking);
        Assert.False(map.IsHidden);
    }

    /// <summary>Draws that let the frames go on in the middle of what the host works out.</summary>
    private sealed class WatchedDraws(IRandomSource inner, Action watch) : IRandomSource
    {
        public int NextExclusive(int exclusiveMaximum)
        {
            watch();
            return inner.NextExclusive(exclusiveMaximum);
        }

        public int NextInclusive(int minimum, int maximum)
        {
            watch();
            return inner.NextInclusive(minimum, maximum);
        }

        public double NextUnit()
        {
            watch();
            return inner.NextUnit();
        }
    }

    /// <summary>Between the turns of two sides the host tells no progress, and the message stays as it was.</summary>
    [Fact]
    public void TheMessageStaysBetweenTheTurnsOfTwoSidesWhileTheHostThinks()
    {
        var arena = WithWalker();
        var scheduler = new ManualSessionScheduler();
        using var play = new Playing(mods, arena, existing: new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler });
        var map = play.Screen.Map;
        var between = new List<(bool, BattleFaction?)>();
        var watching = false;
        arena.Battle.AiDecider = new Watcher(() =>
        {
            play.Tick();
            watching = true;
        });
        arena.Battle.Random = new WatchedDraws(arena.Battle.Random, () =>
        {
            if (!watching || arena.Battle.AiProgress is not null) return;
            Assert.Null(play.Commands.RunProgress);
            play.Tick();
            between.Add((map.IsHidden, map.Thinking?.Side));
        });
        play.Key("keyBattleEndTurn");
        while (scheduler.RunNext()) { }
        Assert.NotEmpty(between);
        Assert.All(between, static seen => Assert.Equal((true, BattleFaction.Hostile), seen));
        play.Tick();
        Assert.Null(map.Thinking);
    }

    // ---- S21b: the sounds of the items ----

    /// <summary>A medikit is heard as it is used in its window, and not again when the battlescape hears of it; any other one when it is shown.</summary>
    [Fact]
    public void AMedikitIsHeardOnceWhereItIsUsed()
    {
        using var play = new Playing(mods, Mover(), answer: static command => command is UseMedikit use
            ? new CampaignCommandResult([new MedikitUsed(use.UnitId, use.ItemId, use.UnitId, use.Action, use.BodyPart, false, true) { Sound = new(31, null) }]) : null);
        var (id, cues) = (play.Arena.Soldier.Id, new List<BattleSoundCue>());
        play.Context.PlaySound = cues.Add;
        var view = new BattleMedikitView(id, "SOLDIER", 5, 9, 0, 50, 10, 20, [1, 0, 0, 0, 0, 0], 3, 2, 1);
        play.Context.Feed!.OnEvents(new SessionEvents(PlayerId.Local, null, [new MedikitOpened(id, 7, id, view)]));
        play.Tick();
        play.Key('1');
        Assert.Equal([new BattleSoundCue(31, Map.MiddleAngle)], cues);
        play.Context.Feed.OnEvents(new SessionEvents(PlayerId.Local, new UseMedikit(id, 7, BattleMedikitAction.Heal), [new MedikitUsed(id, 7, id, BattleMedikitAction.Heal, 0, false, true) { Sound = new(31, null) }]));
        play.Key(27);
        play.Tick(2);
        Assert.Equal(play.Screen, play.Top);
        Assert.Single(cues);
        play.Hear(new MedikitUsed(id, 7, id, BattleMedikitAction.Heal, 0, false, true) { Sound = new(32, null) });
        Assert.Equal(32, cues[^1].Sound);
        Assert.Equal(2, cues.Count);
    }

    [Fact]
    public void APrimingAndAMindProbeAreHeardByTheirSide()
    {
        using var play = new Playing(mods, Mover());
        var (id, alien, heard) = (play.Arena.Soldier.Id, play.Arena.Alien.Id, Heard(play));
        play.Hear(new ItemPrimed(id, 7, 1) { Sound = new(33, null) }, new ItemUnprimed(id, 7) { Sound = new(34, null) });
        play.Finish();
        Assert.Equal([33, 34], heard);
        // The cry of a unit that charges in sight is heard from its place.
        BattleSoundCue? cry = null;
        play.Context.PlaySound = cue => cry = cue;
        play.Hear(new UnitCried(alien, new(37, 5)));
        Assert.Equal((new BattleSoundCue(37, play.Screen.Map.SoundAngle(5)), false), (cry, play.Screen.IsPlaying));
        Assert.NotEqual(Map.MiddleAngle, cry!.Value.Angle);
        play.Context.PlaySound = cue => heard.Add(cue.Sound);
        var page = new BattleUnitStatsView(alien, new("", "ALIEN"), "", 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, [1, 1, 1, 1, 1], [1, 1, 1, 1, 1]);
        // Another player's shows its page to that player alone.
        play.Hear(new MindProbed(id, 7, alien, page) { Sound = new(35, 5) });
        play.Finish();
        Assert.Equal(play.Screen, play.Top);
        play.Context.Feed!.OnEvents(new SessionEvents(PlayerId.Local, null, [new MindProbed(id, 7, alien, page) { Sound = new(36, 5) }]));
        play.Tick();
        Assert.NotEqual(play.Screen, play.Top);
        Assert.Equal([33, 34, 35, 36], heard);
    }
}
