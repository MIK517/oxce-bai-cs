using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 3 S19: what the units do is played in frame time (<c>UnitWalkBState</c>, <c>UnitTurnBState</c>, <c>UnitFallBState</c>), and the player's walk goes a step a command, which the right click
/// ends. Each step of the application is a call of <c>handleState</c> here (<see cref="Paced"/>).
/// </summary>
public sealed partial class BattlescapePlayTests
{
    /// <summary>The speeds with which every tick of <see cref="Playing"/>, 16 milliseconds, is one call.</summary>
    private static UserOptions Paced(params (string Id, string Value)[] more) => With([("battleXcomSpeed", "16"), ("battleAlienSpeed", "16"), .. more]);

    private static BattleUnitView Shown(Playing play, int unit) => play.Screen.Map.Model.Units[unit];

    /// <summary>A unit's tile, direction, motion and phase as they are drawn.</summary>
    private static (BattlePosition At, int Direction, BattleMotion Motion, int Phase) Pose(Playing play, int unit)
    {
        var (view, motion) = (Shown(play, unit), play.Screen.Map.Model.MotionOf(unit));
        return (view.Position!.Value, view.Direction, motion.Motion, motion.WalkingPhase + motion.DiagonalPhase);
    }

    /// <summary>The poses of the next ticks while something is played, the last one at rest.</summary>
    private static List<(BattlePosition At, int Direction, BattleMotion Motion, int Phase)> Poses(Playing play, int unit)
    {
        var poses = new List<(BattlePosition, int, BattleMotion, int)>();
        while (play.Screen.IsPlaying && poses.Count < 300)
        {
            play.Tick();
            poses.Add(Pose(play, unit));
        }
        return poses;
    }

    private static UnitStepped Go(int unit, BattlePosition from, BattlePosition to, int direction, BattleStepSounds? sounds = null) => new(unit, from, to, direction, 4, 2) { Sounds = sounds };

    /// <summary>The model is what the host tells once everything is shown.</summary>
    private static void AssertShowsTheBattle(Playing play)
    {
        Assert.False(play.Screen.IsPlaying);
        Assert.Null(play.Screen.Map.MovingUnitId);
        Assert.True(play.Screen.Map.Model.Take(BattlePresentationModel.From(play.Context.Queries)!).IsEmpty);
    }

    [Fact]
    public void AWalkTakesACallToStartAndEightForEachStepWithoutAPauseBetweenThem()
    {
        var (play, sent) = Listed(Mover(), Paced());
        using var _ = play;
        var id = play.Arena.Soldier.Id;
        play.ClickTile(12, 10);
        var poses = Poses(play, id);
        // The host takes the second step when the first one's animation ends.
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 0, 1, 2, 3, 4, 5, 6, 7, 0], poses.Select(static pose => pose.Phase));
        Assert.Equal([10, 10, 10, 10, 11, 11, 11, 11, 11, 11, 11, 11, 12, 12, 12, 12, 12], poses.Select(static pose => pose.At.X));
        Assert.All(poses.SkipLast(1), static pose => Assert.Equal(BattleMotion.Walking, pose.Motion));
        Assert.Equal((At(12, 10), 2, BattleMotion.None, 0), poses[^1]);
        Assert.Equal([new WalkUnit(id, At(12, 10)) { StepLimit = 1 }, new WalkUnit(id, At(12, 10)) { StepLimit = 1, Route = [2] }], sent.Cast<WalkUnit>(), static (one, other) =>
            one with { Route = null } == other with { Route = null } && (one.Route ?? []).SequenceEqual(other.Route ?? []));
        AssertShowsTheBattle(play);
    }

    /// <summary>What a step cost and showed is told when it has ended, and nothing of the next one before.</summary>
    [Fact]
    public void TheTimeUnitsAreThoseOfTheStepsThatWereShown()
    {
        using var play = new Playing(mods, Mover(), Paced());
        play.ClickTile(12, 10);
        play.Tick(8);
        Assert.Equal((100u, 96), (play.Screen.TimeUnits.Value, play.Arena.Soldier.TimeUnits));
        play.Tick();
        Assert.Equal((96u, 92), (play.Screen.TimeUnits.Value, play.Arena.Soldier.TimeUnits));
        play.Finish();
        Assert.Equal(92u, play.Screen.TimeUnits.Value);
    }

    [Theory]
    [InlineData("battleXcomSpeed", true)]
    [InlineData("battleAlienSpeed", false)]
    public void EachSideHasItsSpeed(string option, bool soldier)
    {
        // Three ticks are the first that make 40 milliseconds.
        using var play = new Playing(mods, Mover(), Paced((option, "40")));
        play.Screen.Map.Camera.CenterOnPosition(At(12, 10));
        play.Hear(soldier ? Go(play.Arena.Soldier.Id, At(10, 10), At(11, 10), 2) : Go(play.Arena.Alien.Id, At(15, 10), At(14, 10), 6));
        Assert.InRange(Poses(play, 1).Count, 24, 27);
        play.Hear(soldier ? Go(play.Arena.Alien.Id, At(15, 10), At(14, 10), 6) : Go(play.Arena.Soldier.Id, At(10, 10), At(11, 10), 2));
        Assert.Equal(9, Poses(play, 1).Count);
    }

    [Theory]
    [InlineData(1, 1, 11, 9, 16, 8)]
    [InlineData(1, 0, 10, 9, 8, 4)]
    // BattleUnit::keepWalking's middles of a unit of 2x2.
    [InlineData(2, 0, 10, 9, 8, 8)]
    [InlineData(2, 1, 11, 9, 16, 5)]
    [InlineData(2, 2, 11, 10, 8, 1)]
    [InlineData(2, 3, 11, 11, 16, 1)]
    [InlineData(2, 4, 10, 11, 8, 1)]
    [InlineData(2, 5, 9, 11, 16, 12)]
    [InlineData(2, 6, 9, 10, 8, 8)]
    [InlineData(2, 7, 9, 9, 16, 16)]
    public void ADiagonalStepTakesTwiceAsLongAndALargeUnitChangesItsTileElsewhere(int size, int direction, int x, int y, int phases, int middle)
    {
        using var play = new Playing(mods, Mover(), Paced());
        var id = play.Arena.Soldier.Id;
        if (size == 2) play.Screen.Map.Model.Apply(new BattleUnitsChanged(BattleFaction.Player, [Shown(play, id) with { Look = Shown(play, id).Look! with { Size = 2 } }]));
        play.Hear(Go(id, At(10, 10), At(x, y), direction));
        var poses = Poses(play, id);
        Assert.Equal([.. Enumerable.Range(0, phases), 0], poses.Select(static pose => pose.Phase));
        Assert.Equal(middle, poses.FindIndex(pose => pose.At == At(x, y)));
        var motion = play.Screen.Map.Model.MotionOf(id);
        Assert.Equal((BattleMotion.None, default, default), (motion.Motion, motion.Destination, motion.LastPosition));
    }

    [Fact]
    public void AStepIsDrawnBetweenItsTilesAndItsUnitIsTheMovingOne()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        map.Model.SetMotion(id, map.Model.MotionOf(id) with { BreathInhaleFrame = 1 });
        // Up through the air: BattleUnit::startWalking keeps the direction, and the unit floats while it moves.
        play.Hear(Go(id, At(10, 10), At(10, 10, 1), 8));
        play.Tick(3);
        var motion = map.Model.MotionOf(id);
        Assert.Equal((BattleMotion.Flying, 2, 8, At(10, 10, 1), At(10, 10), -1), (motion.Motion, motion.WalkingPhase, motion.VerticalDirection, motion.Destination, motion.LastPosition, motion.BreathInhaleFrame));
        Assert.Equal((id, 2, true), (map.MovingUnitId, Shown(play, id).Direction, Shown(play, id).Floating));
        play.Tick(2);
        Assert.Equal((At(10, 10, 1), 1), (Shown(play, id).Position, map.Camera.ViewLevel));
        play.Tick(4);
        Assert.Equal((false, 0), (Shown(play, id).Floating, map.Model.MotionOf(id).VerticalDirection));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AFlyerWalksWhereThereIsGround(bool walksFrom, bool walksTo)
    {
        using var play = new Playing(mods, Mover(), Paced());
        var id = play.Arena.Soldier.Id;
        play.Hear(Go(id, At(10, 10), At(11, 10), 2, new BattleStepSounds(-1, -1, -1, walksFrom, walksTo, true, BattleMoveKind.Normal, 0, 0)));
        var poses = Poses(play, id);
        BattleMotion Of(bool walks) => walks ? BattleMotion.Walking : BattleMotion.Flying;
        Assert.Equal((Of(walksFrom), Of(walksTo)), (poses[3].Motion, poses[4].Motion));
    }

    [Fact]
    public void AUnitThatStrafesWalksSidewaysAndFacesAsBefore()
    {
        using var play = new Playing(mods, Mover(), Paced(("strafe", "true")));
        var soldier = play.Arena.Soldier;
        soldier.Direction = 0;
        play.Screen.Map.Model.Take(BattlePresentationModel.From(play.Context.Queries)!);
        Hold(play, InputKeyModifiers.Control);
        play.ClickTile(11, 10);
        var poses = Poses(play, soldier.Id);
        Assert.Equal([2, 2, 2, 2, 2, 2, 2, 2, 0], poses.Select(static pose => pose.Direction));
        AssertShowsTheBattle(play);
    }

    [Fact]
    public void ATurnInAWalkLooksFirstThenTurnsAnEighthACall()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var id = play.Arena.Soldier.Id;
        play.ClickTile(10, 12);
        var poses = Poses(play, id);
        // lookAt, two eighths, startWalking, and the two steps.
        Assert.Equal([2, 3, 4, 4], poses.Take(4).Select(static pose => pose.Direction));
        Assert.Equal([BattleMotion.Turning, BattleMotion.Turning, BattleMotion.None, BattleMotion.Walking], poses.Take(4).Select(static pose => pose.Motion));
        Assert.Equal(3 + 1 + 16, poses.Count);
        AssertShowsTheBattle(play);
    }

    /// <summary>UnitWalkBState looks the new way in the call that ends the step before.</summary>
    [Fact]
    public void ATurnAfterAStepNeedsNoCallToLook()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var id = play.Arena.Soldier.Id;
        play.Hear(Go(id, At(10, 10), At(11, 10), 2), new UnitWalkTurned(id, 3, 0), Turned(play, id, 3), Go(id, At(11, 10), At(12, 11), 3));
        var poses = Poses(play, id);
        Assert.Equal([2, 3, 3], poses.Skip(8).Take(3).Select(static pose => pose.Direction));
        Assert.Equal((BattleMotion.Walking, 0), (poses[10].Motion, poses[10].Phase));
        Assert.Equal(9 + 1 + 17, poses.Count);
    }

    /// <summary>STATUS_TURNING from BattleUnit::lookAt to the eighth that ends the turn, for the body and for a turret; a press ends it too.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AUnitTurnsFromTheFirstLookToTheLastEighth(bool turret, bool pressed)
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (model, id) = (play.Screen.Map.Model, play.Arena.Soldier.Id);
        play.Hear(new UnitTurned(id, 5, 3, 0, BattleTurnStop.Arrived) { Turret = turret });
        Assert.Equal(BattleMotion.Turning, model.MotionOf(id).Motion);
        if (pressed) play.Key('x');
        else Assert.Equal([BattleMotion.Turning, BattleMotion.Turning, BattleMotion.Turning], While(play, () => model.MotionOf(id).Motion));
        Assert.Equal((false, BattleMotion.None), (play.Screen.IsPlaying, model.MotionOf(id).Motion));
        // In a walk, that a press ends at the look.
        play.Hear(new UnitWalkTurned(id, 6, 0), Go(id, At(10, 10), At(9, 10), 6));
        play.Tick();
        Assert.Equal(BattleMotion.Turning, model.MotionOf(id).Motion);
        play.Key('x');
        Assert.Equal((false, BattleMotion.None), (play.Screen.IsPlaying, model.MotionOf(id).Motion));
    }

    private static BattleUnitsChanged Turned(Playing play, int unit, int direction) => new(BattleFaction.Player, [Shown(play, unit) with { Direction = direction }]);

    [Theory]
    // From the east: the shorter way round, and four eighths clockwise.
    [InlineData(10, 13, new[] { 3, 4 })]
    [InlineData(10, 7, new[] { 1, 0 })]
    [InlineData(7, 10, new[] { 3, 4, 5, 6 })]
    [InlineData(7, 7, new[] { 1, 0, 7 })]
    public void ATurnGoesAnEighthACallAndShowsItsEndWithTheLast(int x, int y, int[] directions)
    {
        using var play = new Playing(mods, Mover(), Paced());
        play.ClickTile(x, y, Right);
        Assert.Equal((true, CursorType.None), (play.Screen.IsPlaying, play.Screen.Map.CursorType));
        play.Tick(directions.Length - 1);
        Assert.Equal(100u, play.Screen.TimeUnits.Value);
        play.Tick();
        Assert.Equal((uint)play.Arena.Soldier.TimeUnits, play.Screen.TimeUnits.Value);
        Assert.NotEqual(100, play.Arena.Soldier.TimeUnits);
        AssertShowsTheBattle(play);
        // The same turn once more, seen at each call.
        play.Arena.Soldier.Direction = 2;
        play.Screen.Map.Model.Take(BattlePresentationModel.From(play.Context.Queries)!);
        play.ClickTile(x, y, Right);
        Assert.Equal(directions, Poses(play, play.Arena.Soldier.Id).Select(static pose => pose.Direction));
    }

    [Theory]
    [InlineData(1, false, 4, 4)]
    [InlineData(1, true, 2, 4)]
    [InlineData(-1, false, 4, 2)]
    public void ATurretTurnsAlongOrAlone(int turret, bool alone, int direction, int turretDirection)
    {
        using var play = new Playing(mods, Mover(), Paced());
        var id = play.Arena.Soldier.Id;
        var view = Shown(play, id);
        play.Screen.Map.Model.Apply(new BattleUnitsChanged(BattleFaction.Player, [view with { TurretDirection = 2, Look = view.Look! with { TurretType = turret } }]));
        play.Hear(new UnitTurned(id, 4, 2, 0, BattleTurnStop.Arrived) { Turret = alone });
        play.Finish();
        Assert.Equal((direction, turretDirection), (Shown(play, id).Direction, Shown(play, id).TurretDirection));
    }

    [Fact]
    public void AFreeTurnAtOnceIsNotPlayed()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var id = play.Arena.Soldier.Id;
        play.Hear(new UnitTurned(id, 5, 3, 0, BattleTurnStop.Arrived) { AtOnce = true }, Turned(play, id, 5));
        Assert.Equal((false, 5), (play.Screen.IsPlaying, Shown(play, id).Direction));
        play.Hear(new UnitTurned(id, 2, 3, 0, BattleTurnStop.Arrived), Turned(play, id, 2));
        Assert.True(play.Screen.IsPlaying);
    }

    [Theory]
    [InlineData(SwingDoorCost)]
    [InlineData(UfoDoorCost)]
    public void AWalkGoesThroughASwingingDoorAtOnceAndWaitsForAUfosDoorToOpen(int door)
    {
        var arena = Mover();
        for (var y = 7; y <= 13; y++) arena.Put(12, y, 0, BattleTilePart.WestWall, door);
        arena.See();
        using var play = new Playing(mods, arena, Paced(), select: false);
        var sounds = new List<int>();
        play.Context.PlaySound = cue => sounds.Add(cue.Sound);
        play.ClickTile(12, 10);
        play.Tick(9);
        Assert.Equal((At(11, 10), true), (Shown(play, arena.Soldier.Id).Position, play.Screen.IsPlaying));
        if (door == SwingDoorCost)
        {
            Assert.Equal(BattleMotion.Walking, Pose(play, arena.Soldier.Id).Motion);
            Assert.Equal(8, Poses(play, arena.Soldier.Id).Count);
        }
        else
        {
            // Six steps of the map's animation, of a tenth of a second each.
            var standing = Poses(play, arena.Soldier.Id).TakeWhile(static pose => pose.Motion == BattleMotion.None).Count();
            Assert.InRange(standing, 31, 45);
        }
        Assert.Contains(door == SwingDoorCost ? 3 : 20, sounds);
        AssertShowsTheBattle(play);
    }

    [Fact]
    public void AFallGoesDownALevelInEightCallsAndAUnitThatMakesRoomGoesAsideFirst()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        map.Model.Apply(new UnitStepped(id, At(10, 10), At(10, 10, 3), 8, 0, 0));
        play.Hear(new UnitFell(id, At(10, 10, 3), At(10, 10, 1)));
        var poses = Poses(play, id);
        Assert.Equal([3, 3, 3, 2, 2, 2, 2, 2, 2, 2, 2, 1, 1, 1, 1, 1, 1], poses.Select(static pose => pose.At.Z));
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 0, 1, 2, 3, 4, 5, 6, 7, 0, 0], poses.Select(static pose => pose.Phase));
        Assert.Equal((BattleMotion.Flying, null, 0), (poses[0].Motion, map.MovingUnitId, map.Camera.ViewLevel));
        play.Hear(new UnitFell(id, At(10, 10, 1), At(9, 11, 0)));
        poses = Poses(play, id);
        Assert.Equal((At(9, 11, 1), 5, BattleMotion.Walking), (poses[8].At, poses[8].Direction, poses[8].Motion));
        Assert.Equal((At(9, 11), 2, 16 + 8 + 1), (poses[^1].At, poses[^1].Direction, poses.Count));
    }

    [Fact]
    public void AStepOffTheScreenTakesTwoCallsAtTheApplicationsPace()
    {
        using var play = new Playing(mods, Mover(), With(("battleXcomSpeed", "40")));
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        map.Camera.CenterOnPosition(At(29, 29));
        Assert.False(map.Camera.IsOnScreen(At(10, 10), true, 0, true));
        play.ClickTileUnseen(At(13, 10));
        var poses = Poses(play, id);
        // The first call comes at the speed of the option, the six of the three steps as fast as the application runs.
        Assert.InRange(poses.Count, 7, 9);
        Assert.Equal([11, 11, 12, 12, 13, 13], poses.TakeLast(6).Select(static pose => pose.At.X));
        AssertShowsTheBattle(play);
    }

    [Fact]
    public void TheSoundsOfAStepComeWithTheirPhasesFromTheirPlace()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (map, id) = (play.Screen.Map, play.Arena.Soldier.Id);
        var heard = new List<(int Phase, BattleSoundCue Cue)>();
        play.Context.PlaySound = cue => heard.Add((map.Model.MotionOf(id).WalkingPhase, cue));
        play.Hear(Go(id, At(10, 10), At(11, 10), 2, new BattleStepSounds(-1, 1, 2, true, true, false, BattleMoveKind.Normal, 100, 15)));
        play.Finish();
        // Phase 3 is on the tile that the unit leaves, phase 7 on the other.
        Assert.Equal([(3, new BattleSoundCue(102, map.SoundAngle(0))), (7, new BattleSoundCue(105, map.SoundAngle(1)))], heard);
        heard.Clear();
        // The unit's own sound comes with the end of the cycle.
        play.Hear(Go(id, At(11, 10), At(12, 10), 2, new BattleStepSounds(33, 1, 2, true, true, false, BattleMoveKind.Normal, 100, 15)));
        play.Finish();
        Assert.Equal([(0, new BattleSoundCue(33, map.SoundAngle(2)))], heard);
        heard.Clear();
        play.Hear(new BattleSoundHeard(new BattleSound(7, null)));
        Assert.Equal([new BattleSoundCue(7, 360)], heard.Select(static entry => entry.Cue));
        heard.Clear();
        // Nobody hears a step off the screen, nor one that a press has ended.
        map.Camera.CenterOnPosition(At(29, 29));
        play.Hear(Go(id, At(12, 10), At(13, 10), 2, new BattleStepSounds(33, 1, 2, true, true, false, BattleMoveKind.Normal, 100, 15)));
        play.Finish();
        map.Camera.CenterOnPosition(At(13, 10));
        play.Hear(Go(id, At(13, 10), At(14, 10), 2, new BattleStepSounds(33, 1, 2, true, true, false, BattleMoveKind.Normal, 100, 15)));
        play.Key("keyBattleKneel");
        Assert.Empty(heard);
    }

    // ---- the cancelled walk ----

    [Fact]
    public void TheRightClickEndsTheWalkOnceTheStepIsDone()
    {
        var (play, sent) = Listed(Mover(), Paced());
        using var _ = play;
        var soldier = play.Arena.Soldier;
        play.ClickTile(14, 10);
        play.Tick(11);
        play.Click(100, 60, Right);
        Assert.Equal((At(12, 10), At(11, 10), true), (soldier.Position, Shown(play, soldier.Id).Position, play.Screen.IsPlaying));
        play.Finish();
        Assert.Equal((At(12, 10), 92), (soldier.Position, soldier.TimeUnits));
        Assert.Equal([null, 3, 0], sent.Cast<WalkUnit>().Select(static walk => walk.Route?.Count));
        AssertShowsTheBattle(play);
        // Neither the right click nor the walk before counts for the next one.
        play.ClickTile(14, 10);
        play.Finish();
        Assert.Equal((At(14, 10), 2), (soldier.Position, soldier.Direction));
    }

    /// <summary>UnitWalkBState::cancel: it "would allow turning without spending any TUs".</summary>
    [Fact]
    public void TheRightClickDoesNothingWhileTheUnitTurnsBeforeItsFirstStep()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var soldier = play.Arena.Soldier;
        play.ClickTile(10, 12);
        play.Tick(2);
        play.Click(100, 60, Right);
        play.Finish();
        Assert.Equal(At(10, 12), soldier.Position);
        // With the first step it counts.
        play.ClickTile(12, 12);
        play.Tick(5);
        Assert.Equal(BattleMotion.Walking, Pose(play, soldier.Id).Motion);
        play.Click(100, 60, Right);
        play.Finish();
        Assert.Equal(At(11, 12), soldier.Position);
    }

    [Fact]
    public void NoOtherPressChangesTheWalk()
    {
        var (play, sent) = Listed(Mover(), Paced());
        using var _ = play;
        play.ClickTile(13, 12);
        play.Tick(3);
        play.Click(100, 60);
        Assert.Equal((true, At(11, 11)), (play.Screen.IsPlaying, play.Arena.Soldier.Position));
        play.Finish();
        Assert.Equal(At(13, 12), play.Arena.Soldier.Position);
        Assert.Equal(3, sent.Count);
        AssertShowsTheBattle(play);
        Assert.Equal(BattleUnitMotion.Rest with { FloorAbove = false }, play.Screen.Map.Model.MotionOf(play.Arena.Soldier.Id));
    }

    [Fact]
    public void TheRightClickEndsWhatAnotherPlayerOrSideDoesAtOnce()
    {
        using var play = new Playing(mods, Mover(), Paced());
        play.Hear(Go(play.Arena.Alien.Id, At(15, 10), At(14, 10), 6), Go(play.Arena.Alien.Id, At(14, 10), At(13, 10), 6));
        play.Tick(3);
        play.Click(100, 60, Right);
        Assert.Equal((false, At(13, 10)), (play.Screen.IsPlaying, Shown(play, play.Arena.Alien.Id).Position));
    }

    [Fact]
    public void TheShiftKeyAndTheTargetGoWithEveryStep()
    {
        var (play, sent) = Listed(Mover(), Paced(("strafe", "true")));
        using var _ = play;
        Hold(play, InputKeyModifiers.Shift | InputKeyModifiers.Alt);
        play.ClickTile(13, 10);
        Hold(play, InputKeyModifiers.None);
        play.Finish();
        Assert.Equal(3, sent.Count);
        Assert.All(sent.Cast<WalkUnit>(), walk => Assert.Equal((At(13, 10), true, BattleMoveType.Sneak, 1), (walk.Target, walk.IgnoreSpottedEnemies, walk.Move, walk.StepLimit)));
    }

    [Fact]
    public void AWalkWaitsUnderAnOpenWindowAndGoesOnAfterIt()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var soldier = play.Arena.Soldier;
        play.ClickTile(13, 10);
        play.Tick(4);
        play.Context.Layer.Screens!.Push(new InfoboxState(play.Context.Layer, "wait", 0));
        play.Tick(5);
        Assert.Equal(At(11, 10), soldier.Position);
        play.Key(' ');
        play.Tick();
        Assert.Same(play.Screen, play.Top);
        play.Finish();
        Assert.Equal(At(13, 10), soldier.Position);
        AssertShowsTheBattle(play);
    }

    [Fact]
    public void AWalkWhoseNextStepIsRefusedEndsWhereTheUnitStands()
    {
        var steps = 0;
        using var play = new Playing(mods, Mover(), Paced(), answer: command =>
            command is WalkUnit && ++steps == 2 ? new CampaignCommandResult([new CampaignActionBlocked("later") { Code = "battle.test" }]) : null);
        play.ClickTile(14, 10);
        play.Finish();
        Assert.Equal((At(11, 10), 2, ""), (play.Arena.Soldier.Position, steps, play.Warning));
        AssertShowsTheBattle(play);
        // A right click turns the unit again.
        play.ClickTile(11, 13, Right);
        play.Finish();
        Assert.Equal(4, play.Arena.Soldier.Direction);
    }

    /// <summary>A turn later in the walk is free in any case, so the click counts, for after the step (ADR 0055).</summary>
    [Fact]
    public void TheRightClickCountsInATurnAfterTheFirstStep()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var soldier = play.Arena.Soldier;
        play.ClickTile(12, 13);
        Assert.True(play.Screen.IsPlaying);
        for (var guard = 0; guard < 100 && (Shown(play, soldier.Id).Position == At(10, 10) || Pose(play, soldier.Id).Motion != BattleMotion.None); guard++) play.Tick();
        // Between two steps, in the turn to the next one.
        Assert.True(play.Screen.IsPlaying);
        var before = Shown(play, soldier.Id).Position;
        play.Click(100, 60, Right);
        play.Finish();
        Assert.Equal(1, Math.Max(Math.Abs(soldier.Position!.Value.X - before!.Value.X), Math.Abs(soldier.Position.Value.Y - before.Value.Y)));
        Assert.NotEqual(At(12, 13), soldier.Position);
        AssertShowsTheBattle(play);
    }

    /// <summary>The buttons of the units in sight follow each step: not before it was shown, and not only at the walk's end.</summary>
    [Fact]
    public void AnEnemyThatAStepShowsGetsItsButtonAfterThatStep()
    {
        var arena = Mover();
        arena.Stand(arena.Alien, 14, 8, 6);
        arena.Put(12, 9, 0, BattleTilePart.ObjectPart, Wall);
        arena.See();
        Assert.False(Arena.Sees(arena.Soldier, arena.Alien));
        using var play = new Playing(mods, arena, Paced(), select: false);
        Hold(play, InputKeyModifiers.Shift);
        play.ClickTile(14, 10);
        var told = 0;
        while (!Arena.Sees(arena.Soldier, arena.Alien) && told++ < 100) play.Tick();
        var seenFrom = arena.Soldier.Position;
        var shown = 0;
        while (!play.Screen.VisibleUnits[0].Button.Visible && shown++ < 100) play.Tick();
        Assert.InRange(shown, 7, 9);
        Assert.Equal((seenFrom, true), (Shown(play, arena.Soldier.Id).Position, play.Screen.IsPlaying));
    }

    [Fact]
    public void AStepEndsInThePoseThatTheHostToldAndAKneelInAWalkTakesTheNextStepsStart()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var id = play.Arena.Soldier.Id;
        play.Screen.Map.Model.Apply(new BattleUnitsChanged(BattleFaction.Player, [Shown(play, id) with { Floating = true, Kneeled = true }]));
        play.Hear(Go(id, At(10, 10), At(11, 10), 2), new UnitKneeled(id, false, 0), Go(id, At(11, 10), At(12, 10), 2));
        play.Tick();
        Assert.Equal((false, false), (Shown(play, id).Floating, Shown(play, id).Kneeled));
        Assert.Equal(17, Poses(play, id).Count);
        Assert.True(Shown(play, id).Floating);
        play.Screen.Map.Model.Apply(new BattleUnitsChanged(BattleFaction.Player, [Shown(play, id) with { Kneeled = true }]));
        play.Hear(Go(id, At(12, 10), At(13, 10), 2));
        play.Finish();
        Assert.True(Shown(play, id).Kneeled);
    }

    [Fact]
    public void ADoorThatATurnOpensAtOnceIsHeard()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var heard = new List<int>();
        play.Context.PlaySound = cue => heard.Add(cue.Sound);
        play.Hear(new UnitTurned(play.Arena.Soldier.Id, 2, 0, 4, BattleTurnStop.NoTurn, BattleDoorResult.Opened) { Sound = new BattleSound(3, 0) });
        Assert.Equal([3], heard);
    }

    /// <summary>A walk to the end shows the host's battle, on every kind of ground, whatever is pressed meanwhile.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheEndOfAWalkIsTheHosts(bool pressed)
    {
        var arena = Mover();
        arena.Put(12, 10, 0, BattleTilePart.Floor, RampLow);
        arena.Put(13, 10, 0, BattleTilePart.Floor, RampHigh);
        arena.Put(14, 10, 1, BattleTilePart.Floor, Floor);
        arena.Soldier.Kneeled = true;
        arena.See();
        using var play = new Playing(mods, arena, Paced(), select: false);
        play.Screen.Map.Camera.Up();
        play.ClickTile(14, 10);
        if (pressed) play.Key("keyBattleKneel");
        play.Finish();
        Assert.Equal((At(14, 10, 1), 1), (arena.Soldier.Position, play.Screen.Map.Camera.ViewLevel));
        AssertShowsTheBattle(play);
    }

    // ---- what the audit found ----

    /// <summary>A wall of UFO doors beside the soldier, which the soldier opens with the right click.</summary>
    private Playing AtAnOpeningDoor()
    {
        var arena = Mover();
        for (var y = 7; y <= 13; y++) arena.Put(11, y, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.See();
        var play = new Playing(mods, arena, Paced(), select: false);
        play.ClickTile(13, 10, Right);
        play.Finish();
        Assert.True(arena.Soldier.TimeUnits < 100);
        return play;
    }

    /// <summary>TileEngine::unitOpensDoor's 3: whoever opened the door, and only the one on the way.</summary>
    [Theory]
    [InlineData(12, 10, true)]
    [InlineData(10, 8, false)]
    public void AWalkWaitsForTheDoorThatTheRightClickOpenedAndForNoOther(int x, int y, bool waits)
    {
        using var play = AtAnOpeningDoor();
        play.ClickTile(x, y);
        var poses = Poses(play, play.Arena.Soldier.Id);
        if (waits) Assert.InRange(poses.TakeWhile(static pose => pose.Motion == BattleMotion.None).Count(), 25, 45);
        else Assert.Equal(3 + 1 + 16, poses.Count);
        AssertShowsTheBattle(play);
    }

    [Fact]
    public void AWalkThatComesToAnOpeningDoorStopsBeforeIt()
    {
        using var play = AtAnOpeningDoor();
        var id = play.Arena.Soldier.Id;
        play.Hear(Go(id, At(9, 10), At(10, 10), 2), Go(id, At(10, 10), At(11, 10), 2));
        Assert.InRange(Poses(play, id).Skip(8).TakeWhile(static pose => pose.Motion == BattleMotion.None).Count(), 15, 40);
    }

    /// <summary>A brutal unit that opens a door drops its walk, and the next one waits.</summary>
    [Theory]
    [InlineData(BattleDoorResult.UfoDoorOpened, true)]
    [InlineData(BattleDoorResult.ReservedTimeUnits, false)]
    public void AWalkAfterTheOneThatOpenedTheDoorWaitsToo(BattleDoorResult result, bool waits)
    {
        using var play = AtAnOpeningDoor();
        var id = play.Arena.Alien.Id;
        var opened = new UnitWalkOpenedDoor(id, result, 7, At(11, 10), 6);
        if (waits) play.Hear(opened, new UnitWalkEnded(id, BattleWalkStop.Reconsidered, 0, 6, 0, At(11, 12)), Go(id, At(11, 12), At(10, 12), 6));
        else play.Hear(opened, Go(id, At(11, 12), At(10, 12), 6));
        var standing = Poses(play, id).TakeWhile(static pose => pose.Motion == BattleMotion.None).Count();
        // The door that could not be paid stands open to the unit at once (unitOpensDoor's 5).
        if (waits) Assert.InRange(standing, 25, 45);
        else Assert.InRange(standing, 0, 1);
    }

    /// <summary>A soldier whose way goes through a wall of UFO doors at 12, which nobody has opened.</summary>
    private static Arena BeforeDoors(int x = 12)
    {
        var arena = Mover();
        for (var y = 0; y < 30; y++) arena.Put(x, y, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.See();
        return arena;
    }

    private static void TickToTheDoor(Playing play)
    {
        for (var guard = 0; guard < 100 && !play.Screen.Map.IsDoorOpening(At(11, 10), 2, 1); guard++) play.Tick();
        play.Tick(5);
        Assert.Equal((true, At(11, 10), At(11, 10)), (play.Screen.IsPlaying, play.Arena.Soldier.Position, Shown(play, play.Arena.Soldier.Id).Position));
    }

    /// <summary>UnitWalkBState::cancel while the unit waits for the door: it is open, and the unit stands before it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheRightClickWhileAUfoDoorOpensKeepsTheUnitOutside(bool firstStep)
    {
        var arena = BeforeDoors();
        if (firstStep) arena.Stand(arena.Soldier, 11, 10, 2);
        arena.See();
        using var play = new Playing(mods, arena, Paced(), select: false);
        play.ClickTile(14, 10);
        TickToTheDoor(play);
        play.Click(100, 60, Right);
        // Nothing waits for the door any more.
        play.Tick(2);
        Assert.Equal((false, At(11, 10)), (play.Screen.IsPlaying, arena.Soldier.Position));
        AssertShowsTheBattle(play);
    }

    /// <summary>Without a right click the unit goes on when the door is open, and no other press takes it through before.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWalkThroughAUfoDoorGoesOnWhenItIsOpen(bool pressed)
    {
        var arena = BeforeDoors();
        using var play = new Playing(mods, arena, Paced(), select: false);
        Hold(play, InputKeyModifiers.Shift);
        play.ClickTile(13, 10);
        TickToTheDoor(play);
        // The panel has what the step and the door cost.
        Assert.InRange(arena.Soldier.TimeUnits, 1, 95);
        Assert.Equal((uint)arena.Soldier.TimeUnits, play.Screen.TimeUnits.Value);
        if (pressed) play.Click(100, 60);
        Assert.InRange(Poses(play, arena.Soldier.Id).TakeWhile(static pose => pose.Motion == BattleMotion.None).Count(), 15, 40);
        Assert.False(play.Screen.Map.IsDoorOpening(At(11, 10), 2, 1));
        Assert.Equal(At(13, 10), arena.Soldier.Position);
        AssertShowsTheBattle(play);
    }

    /// <summary>
    /// A difference that ADR 0055 has: of a door that the unit opened before its walk the client learns with the first step, which the host has taken then, so the click ends the walk behind the door only.
    /// </summary>
    [Fact]
    public void TheRightClickAtADoorThatWasOpenedBeforeTheWalkLetsTheFirstStepBeTaken()
    {
        var arena = BeforeDoors();
        arena.Stand(arena.Soldier, 11, 10, 2);
        arena.See();
        using var play = new Playing(mods, arena, Paced(), select: false);
        Hold(play, InputKeyModifiers.Shift);
        play.Hear([.. Send(arena, new TurnUnit(arena.Soldier.Id, At(12, 10))).Events]);
        Assert.True(play.Screen.Map.IsDoorOpening(At(11, 10), 2, 1));
        play.ClickTile(14, 10);
        play.Tick(3);
        Assert.Equal((At(12, 10), At(11, 10)), (arena.Soldier.Position, Shown(play, arena.Soldier.Id).Position));
        play.Click(100, 60, Right);
        play.Finish();
        Assert.Equal(At(12, 10), arena.Soldier.Position);
        AssertShowsTheBattle(play);
    }

    /// <summary>The door on the way of a turned unit's first step: the turn would be free, so the click does nothing.</summary>
    [Fact]
    public void TheRightClickDoesNothingAtADoorBeforeTheFirstStepOfAWalkThatTurned()
    {
        var arena = BeforeDoors();
        arena.Stand(arena.Soldier, 11, 10, 6);
        arena.See();
        using var play = new Playing(mods, arena, Paced(), select: false);
        Hold(play, InputKeyModifiers.Shift);
        play.ClickTile(13, 10);
        TickToTheDoor(play);
        play.Click(100, 60, Right);
        play.Finish();
        Assert.Equal(At(13, 10), arena.Soldier.Position);
    }

    /// <summary>Another player's walk that begins with a turn, shown before this player's next step is sent: the click is for the own walk, which has taken its first step.</summary>
    [Fact]
    public void InTheTurnOfAnotherUnitTheRightClickEndsThePlayersWalk()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (soldier, other) = (play.Arena.Soldier, play.Arena.Alien.Id);
        play.ClickTile(14, 10);
        play.Hear(new UnitWalkTurned(other, 7, 0), new UnitWalkTurned(other, 0, 0), Go(other, At(15, 10), At(15, 9), 0), new UnitWalkEnded(other, BattleWalkStop.Arrived, 1, 4, 2, At(15, 9)));
        for (var guard = 0; guard < 100 && play.Screen.Map.MovingUnitId != other; guard++) play.Tick();
        Assert.Equal((other, BattleMotion.None), (play.Screen.Map.MovingUnitId, Pose(play, other).Motion));
        play.Click(100, 60, Right);
        play.Finish();
        Assert.Equal(At(11, 10), soldier.Position);
    }

    /// <summary>The swinging door that a step went through says nothing of the next one's.</summary>
    [Fact]
    public void AfterASwingingDoorTheWalkStillWaitsForAnother()
    {
        using var play = AtAnOpeningDoor();
        var id = play.Arena.Alien.Id;
        play.Hear(new UnitWalkOpenedDoor(id, BattleDoorResult.Opened, 1, At(12, 12), 4), Go(id, At(12, 12), At(11, 12), 6), Go(id, At(11, 12), At(10, 12), 6));
        Assert.InRange(Poses(play, id).SkipWhile(static pose => pose.Motion == BattleMotion.None).SkipWhile(static pose => pose.Motion != BattleMotion.None)
            .TakeWhile(static pose => pose.Motion == BattleMotion.None).Count(), 10, 40);
    }

    /// <summary>A walk that the other side's turn ended is none that the click could cancel: it ends what that side does.</summary>
    [Fact]
    public void InTheOtherSidesTurnTheRightClickEndsWhatItDoes()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var other = play.Arena.Alien.Id;
        play.ClickTile(14, 10);
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile), Go(other, At(15, 10), At(14, 10), 6), Go(other, At(14, 10), At(13, 10), 6));
        for (var guard = 0; guard < 100 && play.Screen.Map.MovingUnitId != other; guard++) play.Tick();
        play.Tick(2);
        play.Click(100, 60, Right);
        Assert.Equal((false, At(13, 10)), (play.Screen.IsPlaying, Shown(play, other).Position));
    }

    /// <summary>One door, beside the second row of the unit's tiles.</summary>
    [Fact]
    public void ALargeUnitWaitsForTheDoorBesideItsSecondRow()
    {
        var arena = Mover();
        arena.Put(11, 10, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.See();
        using var play = new Playing(mods, arena, Paced(), select: false);
        play.ClickTile(13, 10, Right);
        play.Finish();
        var id = arena.Alien.Id;
        play.Screen.Map.Model.Apply(new BattleUnitsChanged(BattleFaction.Player, [Shown(play, id) with { Look = Shown(play, id).Look! with { Size = 2 } }]));
        play.Hear(Go(id, At(9, 9), At(10, 9), 2));
        Assert.InRange(Poses(play, id).TakeWhile(static pose => pose.Motion == BattleMotion.None).Count(), 20, 45);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void ALargeUnitWaitsForTheDoorBeforeAnyOfItsTiles(int size, bool waits)
    {
        using var play = AtAnOpeningDoor();
        var id = play.Arena.Alien.Id;
        play.Screen.Map.Model.Apply(new BattleUnitsChanged(BattleFaction.Player, [Shown(play, id) with { Look = Shown(play, id).Look! with { Size = size } }]));
        play.Hear(Go(id, At(9, 11), At(10, 11), 2));
        Assert.Equal(waits, Poses(play, id).TakeWhile(static pose => pose.Motion == BattleMotion.None).Count() > 20);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AUnitOnStairsWaitsForTheDoorAbove(bool stairs)
    {
        var arena = Mover();
        arena.Put(11, 10, 1, BattleTilePart.WestWall, UfoDoorCost);
        // The stairs under the soldier make the right click reach the door; without them the walk is another's, from the plain floor.
        arena.Put(10, 10, 0, BattleTilePart.Floor, RampHigh);
        arena.See();
        using var play = new Playing(mods, arena, Paced(), select: false);
        play.ClickTile(13, 10, Right);
        play.Finish();
        Assert.True(arena.Soldier.TimeUnits < 100);
        if (stairs) play.Hear(Go(arena.Soldier.Id, At(10, 10), At(11, 10, 1), 2));
        else
        {
            arena.Put(10, 10, 0, BattleTilePart.Floor, Floor);
            play.Screen.Map.Model.Take(BattlePresentationModel.From(play.Context.Queries)!);
            play.Hear(Go(arena.Soldier.Id, At(10, 10), At(11, 10), 2));
        }
        Assert.Equal(stairs, Poses(play, arena.Soldier.Id).TakeWhile(static pose => pose.Motion == BattleMotion.None).Count() > 20);
    }

    [Fact]
    public void ASwingingDoorOpenedFromRestStartsTheStepInTheSameCall()
    {
        var arena = Mover();
        arena.Put(11, 10, 0, BattleTilePart.WestWall, SwingDoorCost);
        arena.See();
        using var play = new Playing(mods, arena, Paced(), select: false);
        play.ClickTile(11, 10);
        Assert.Equal(1 + 8, Poses(play, arena.Soldier.Id).Count);
        AssertShowsTheBattle(play);
    }

    /// <summary>UnitWalkBState::_beforeFirstStep is before the walk's first step, whatever was shown between two of them.</summary>
    [Fact]
    public void AfterAnotherUnitsWalkTheRightClickStillEndsThePlayersInATurn()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (map, soldier, other) = (play.Screen.Map, play.Arena.Soldier, play.Arena.Alien.Id);
        play.ClickTile(12, 13);
        play.Hear(Go(other, At(15, 10), At(14, 10), 6), new UnitWalkEnded(other, BattleWalkStop.Arrived, 1, 4, 2, At(14, 10)));
        for (var guard = 0; guard < 100 && map.MovingUnitId != other; guard++) play.Tick();
        for (var guard = 0; guard < 100 && map.MovingUnitId != soldier.Id; guard++) play.Tick();
        Assert.Equal((soldier.Id, BattleMotion.None), (map.MovingUnitId, Pose(play, soldier.Id).Motion));
        // The host has taken the step that the turn leads to.
        var next = soldier.Position;
        Assert.NotEqual(At(12, 13), next);
        play.Click(100, 60, Right);
        play.Finish();
        Assert.Equal((next, next), (soldier.Position, Shown(play, soldier.Id).Position));
    }

    [Fact]
    public void TheRightClickDoesNothingBeforeTheFirstStepOfALaterWalk()
    {
        using var play = new Playing(mods, Mover(), Paced());
        play.ClickTile(13, 10);
        play.Finish();
        play.ClickTile(13, 12);
        play.Tick(2);
        play.Click(100, 60, Right);
        play.Finish();
        Assert.Equal(At(13, 12), play.Arena.Soldier.Position);
    }

    /// <summary>Another player's end of the turn between two steps: the next step waits while the host is busy, and is not sent in the next turn.</summary>
    [Theory]
    [InlineData(20)]
    // The host has finished in the call that ends the step, and the client has not heard of it yet.
    [InlineData(8)]
    public void AWalkEndsWithTheTurnItBeganIn(int ticks)
    {
        var arena = Mover();
        var scheduler = new ManualSessionScheduler();
        var sent = new List<ICampaignCommand>();
        using var play = new Playing(mods, arena, Paced(), new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler }, command =>
        {
            sent.Add(command);
            return null;
        });
        play.ClickTile(14, 10);
        // Not through the screen, as another client's would come.
        var run = play.Handle.Submit(new EndTurn(arena.Soldier.Id));
        play.Tick(ticks);
        Assert.True(play.Screen.IsPlaying);
        Assert.Single(sent.OfType<WalkUnit>());
        while (scheduler.RunNext())
        {
        }
        Assert.True(run.TryTake(out _));
        for (var guard = 0; guard < 400 && (play.Screen.IsPlaying || play.Top != play.Screen); guard++)
        {
            play.Tick();
            if (play.Top != play.Screen) play.Key(' ');
        }
        play.Finish();
        Assert.Equal((2, BattleFaction.Player), (arena.Battle.Turn, arena.Battle.Side));
        Assert.Equal(At(11, 10), arena.Soldier.Position);
        Assert.Single(sent.OfType<WalkUnit>());
    }

    /// <summary>BattlescapeGame::handleState invalidates the map at each call; its own animation would draw only each sixth of these ticks.</summary>
    [Fact]
    public void EveryCallDrawsTheMapAnew()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var map = play.Screen.Map;
        var seen = new List<bool>();
        play.ClickTile(12, 10);
        while (play.Screen.IsPlaying)
        {
            map.Invalidate(false);
            map.Buffer!.SetPixel(0, 0, 77);
            play.Tick();
            // The camera draws at once when it takes the walker's level.
            seen.Add(map.NeedsRedraw || map.Buffer.GetPixel(0, 0) != 77);
        }
        Assert.Equal(Enumerable.Repeat(true, 17), seen);
        // A press, too, before a window comes over the map.
        play.Hear(new UnitTurned(play.Arena.Soldier.Id, 6, 4, 0, BattleTurnStop.Arrived), new NextTurnScreenPushed(1, BattleFaction.Hostile));
        play.Tick();
        map.Invalidate(false);
        play.Key("keyBattleKneel");
        Assert.NotSame(play.Screen, play.Top);
        Assert.Equal((6, true), (Shown(play, play.Arena.Soldier.Id).Direction, map.NeedsRedraw));
    }

    // ---- the edge of the screen ----

    /// <summary>Moves the map until the tile is as far across as asked, seen from the left edge.</summary>
    private static void ShiftTo(Camera camera, BattlePosition at, Func<Camera, bool> fits)
    {
        camera.CenterOnPosition(at);
        for (var guard = 0; guard < 400 && !fits(camera); guard++) camera.MapOffset = camera.MapOffset with { X = camera.MapOffset.X - 1 };
        Assert.True(fits(camera));
    }

    private static bool AtTheEdge(Camera camera, BattlePosition at) => camera.IsOnScreen(at, true, 0, true) && !camera.IsOnScreen(at, true, 0, false);

    /// <summary>UnitWalkBState::think: a unit just outside takes the whole cycle (onScreenBoundary), at the application's pace, unheard (onScreen).</summary>
    [Fact]
    public void AStepAtTheEdgeOfTheScreenIsWholeButFastAndUnheard()
    {
        using var play = new Playing(mods, Mover(), Paced(("battleXcomSpeed", "40")));
        var (camera, id) = (play.Screen.Map.Camera, play.Arena.Soldier.Id);
        ShiftTo(camera, At(10, 10), static moved => AtTheEdge(moved, At(10, 10)) && AtTheEdge(moved, At(11, 10)));
        var heard = 0;
        play.Context.PlaySound = _ => heard++;
        var offset = camera.MapOffset;
        play.Hear(Go(id, At(10, 10), At(11, 10), 2, new BattleStepSounds(-1, 1, 2, true, true, false, BattleMoveKind.Normal, 100, 15)));
        var poses = Poses(play, id);
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 0], poses.TakeLast(9).Select(static pose => pose.Phase));
        Assert.InRange(poses.Count, 9, 12);
        Assert.Equal((0, offset), (heard, camera.MapOffset));
    }

    [Fact]
    public void AnEnemysStepAtTheEdgeOfTheScreenIsCenteredOn()
    {
        using var play = new Playing(mods, Mover(), Paced());
        var (camera, id) = (play.Screen.Map.Camera, play.Arena.Alien.Id);
        ShiftTo(camera, At(14, 10), static moved => AtTheEdge(moved, At(14, 10)) && AtTheEdge(moved, At(15, 10)));
        play.Hear(Go(id, At(15, 10), At(14, 10), 6));
        play.Finish();
        Assert.True(camera.IsOnScreen(At(14, 10), true, 0, false));
    }

    /// <summary>UnitWalkBState::think asks for the pace again before each look.</summary>
    [Fact]
    public void ATurnOffTheScreenGoesAtTheApplicationsPace()
    {
        using var play = new Playing(mods, Mover(), Paced(("battleXcomSpeed", "80")));
        var (camera, id) = (play.Screen.Map.Camera, play.Arena.Soldier.Id);
        ICampaignEvent[] turns = [new UnitWalkTurned(id, 3, 0), new UnitWalkTurned(id, 4, 0), new UnitWalkTurned(id, 5, 0), new UnitWalkTurned(id, 6, 0)];
        ShiftTo(camera, At(10, 10), static moved => AtTheEdge(moved, At(10, 10)));
        play.Hear(turns);
        // Five calls, of which the first has the option's pace, that is five ticks.
        Assert.InRange(Poses(play, id).Count, 8, 10);
        // After a step that leaves the screen: the call that ends it looks round.
        ShiftTo(camera, At(10, 10), static moved => moved.IsOnScreen(At(10, 10), true, 0, false) && AtTheEdge(moved, At(9, 10)));
        play.Hear([Go(id, At(10, 10), At(9, 10), 6), .. turns]);
        Assert.InRange(Poses(play, id).SkipWhile(static pose => pose.Phase != 7).SkipWhile(static pose => pose.Phase == 7).Count(), 4, 6);
    }

    // ---- the client's memory of a walk ----

    /// <summary>A walk that is over, and one that the host refused, is none that a later right click could cancel.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AfterTheWalkTheRightClickEndsWhatAnotherDoes(int refused)
    {
        var steps = 0;
        using var play = new Playing(mods, Mover(), Paced(), answer: command =>
            command is WalkUnit && ++steps == refused ? new CampaignCommandResult([new CampaignActionBlocked("later") { Code = "battle.test" }]) : null);
        play.ClickTile(12, 10);
        play.Finish();
        play.Hear(Go(play.Arena.Alien.Id, At(15, 10), At(14, 10), 6), Go(play.Arena.Alien.Id, At(14, 10), At(13, 10), 6));
        play.Tick(3);
        play.Click(100, 60, Right);
        Assert.Equal((false, At(13, 10)), (play.Screen.IsPlaying, Shown(play, play.Arena.Alien.Id).Position));
    }

    [Fact]
    public void ARefusedNextStepIsSaidAsAnyRefusal()
    {
        var steps = 0;
        using var play = new Playing(mods, Mover(), Paced(), answer: command =>
            command is WalkUnit && ++steps == 2 ? new CampaignCommandResult([new CampaignActionBlocked("later") { Code = "battle.test-unsupported" }]) : null);
        play.ClickTile(14, 10);
        play.Finish();
        Assert.Contains("battle.test-unsupported", play.Warning, StringComparison.Ordinal);
    }

    [Fact]
    public void TheEndOfAnothersWalkIsNotThatOfThePlayers()
    {
        using var play = new Playing(mods, Mover(), Paced());
        play.ClickTile(14, 10);
        play.Hear(new UnitWalkEnded(play.Arena.Alien.Id, BattleWalkStop.Arrived, 1, 4, 2, At(15, 10)));
        play.Finish();
        Assert.Equal(At(14, 10), play.Arena.Soldier.Position);
        AssertShowsTheBattle(play);
    }
}
