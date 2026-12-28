using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>The ways of moving, the path's preview, the confirmed shot, the touch buttons, the names and the fatal wounds of <see cref="BattlescapeState"/>.</summary>
public sealed partial class BattlescapePlayTests
{
    private const string Moves = "    allowsRunning: true\n    allowsStrafing: true\n    allowsSneaking: true\n";

    private static UserOptions With(params (string Id, string Value)[] options) => options.Aggregate(UserOptions.Defaults, static (all, option) => all.With(option.Id, option.Value));

    private static Arena Mover(string gun = Rifle)
    {
        var arena = Duel(gun: gun, soldierExtra: Moves);
        (arena.Soldier.Stats, arena.Soldier.TimeUnits, arena.Soldier.Energy) = (arena.Soldier.Stats with { TimeUnits = 100, Stamina = 100, Firing = 100 }, 100, 100);
        return arena;
    }

    [Theory]
    [InlineData(InputKeyModifiers.None, true, BattleMoveType.Normal)]
    [InlineData(InputKeyModifiers.Control, true, BattleMoveType.RunOrStrafe)]
    [InlineData(InputKeyModifiers.Control | InputKeyModifiers.Alt, true, BattleMoveType.Run)]
    [InlineData(InputKeyModifiers.Alt, true, BattleMoveType.Sneak)]
    [InlineData(InputKeyModifiers.Control | InputKeyModifiers.Alt, false, BattleMoveType.Normal)]
    public void CtrlAndAltChooseTheWayOfMovingWithTheOption(InputKeyModifiers keys, bool strafe, BattleMoveType expected)
    {
        var (play, sent) = Listed(Mover(), With(("strafe", strafe ? "true" : "false")));
        using var _ = play;
        Hold(play, keys);
        play.ClickTile(12, 10);
        play.Finish();
        Assert.Equal(new WalkUnit(play.Arena.Soldier.Id, At(12, 10), expected) { StepLimit = 1 }, sent.OfType<WalkUnit>().First());
        Assert.Equal(At(12, 10), play.Arena.Soldier.Position);
        play.ClickTile(12, 13, Right);
        Assert.Equal(strafe && (keys & InputKeyModifiers.Control) != 0, Assert.Single(sent.OfType<TurnUnit>()).Turret);
    }

    [Fact]
    public void AFirstClickShowsThePathAndTheSameClickWalksIt()
    {
        var (play, sent) = Listed(Mover(), With(("battleNewPreviewPath", "2"), ("strafe", "true")));
        using var _ = play;
        var map = play.Screen.Map;
        play.ClickTile(13, 10);
        Assert.Equal((At(13, 10), BattleMoveType.Normal, 3), (map.Path!.Target, map.Path.Move, map.Path.Steps.Count));
        // Another tile, and another key, show another way.
        play.ClickTile(12, 10);
        Assert.Equal(At(12, 10), map.Path!.Target);
        Hold(play, InputKeyModifiers.Control);
        play.ClickTile(12, 10);
        Assert.Equal(BattleMoveType.Run, map.Path!.Move);
        Hold(play, InputKeyModifiers.Control | InputKeyModifiers.Alt);
        play.ClickTile(12, 10);
        Hold(play, InputKeyModifiers.Alt);
        play.ClickTile(12, 10);
        Assert.Equal(BattleMoveType.Sneak, map.Path!.Move);
        Assert.Empty(sent);
        // Shift is no part of the path: it goes with the click that walks.
        Hold(play, InputKeyModifiers.Alt | InputKeyModifiers.Shift);
        play.ClickTile(12, 10);
        Assert.Null(map.Path);
        Assert.Equal([new WalkUnit(play.Arena.Soldier.Id, At(12, 10), BattleMoveType.Sneak, true) { StepLimit = 1 }], sent);
        play.Finish();
        Assert.Equal(2, sent.Count);
        Assert.Equal(At(12, 10), play.Arena.Soldier.Position);
        // The unit's own tile has no path, and takes the shown one away.
        Hold(play, InputKeyModifiers.None);
        play.ClickTile(14, 10);
        Assert.NotNull(map.Path);
        play.ClickTile(12, 10);
        play.ClickTile(12, 10);
        Assert.Null(map.Path);
        Assert.Equal(2, sent.Count);
    }

    /// <summary>Map's constructor shows a path for traceAI, but BattlescapeGame reads battleNewPreviewPath.</summary>
    [Fact]
    public void TheTracesOfTheAiAskForNoPreview()
    {
        using var play = new Playing(mods, Mover(), With(("traceAI", "true")));
        play.ClickTile(12, 10);
        play.Finish();
        Assert.Equal(At(12, 10), play.Arena.Soldier.Position);
    }

    [Fact]
    public void ThePreviewFollowsTheUnitAndTheReserve()
    {
        using var play = new Playing(mods, Mover(), With(("battleNewPreviewPath", "2")));
        var map = play.Screen.Map;
        play.ClickTile(12, 10);
        var before = map.Path!.TimeUnitsCost;
        play.Click(play.Screen.KneelButton);
        play.Finish();
        Assert.Equal(before + 8, map.Path!.TimeUnitsCost);
        // 84 of 92 time units are left after the walk; half of them are not.
        play.Arena.Soldier.TimeUnits = 20;
        play.Click(play.Screen.ReserveKneelButton);
        Assert.Equal(20 - 8 - 4, map.Path!.Steps[0].TimeUnitsLeft);
    }

    [Fact]
    public void WhatEndsAnActionTakesThePreviewAwayFirst()
    {
        var arena = Mover();
        BattleAbortTests.Xcom(arena, 50, 12, 12);
        var (play, sent) = Listed(arena, With(("battleNewPreviewPath", "2"), ("strafe", "true")));
        using var _ = play;
        var screen = play.Screen;
        // The right button ends the preview and turns nothing.
        Shown();
        play.ClickTile(10, 13, Right);
        Assert.Null(screen.Map.Path);
        Assert.Empty(sent);
        play.ClickTile(10, 13, Right);
        Assert.Single(sent.OfType<TurnUnit>());
        play.Finish();
        Gone(() => play.ClickTile(13, 13, Middle));
        Gone(() => play.Click(screen.StatsButton));
        Assert.IsType<UnitInfoState>(play.Top);
        play.Key("keyCancel");
        // mapClick gets the right button over the panel too.
        Gone(() => play.Click(screen.StatsButton, Right));
        Gone(() => play.Key("keyBattleDeselectUnit"));
        Gone(() => play.Key("keyBattleNextUnit"));
        play.Commands.FollowSelection(arena.Soldier.Id);
        play.Tick();
        Gone(() => play.ClickTile(12, 12));
        play.ClickTile(10, 10);
        Assert.Equal(arena.Soldier.Id, play.Selected);
        Gone(() => play.Click(screen.RightHand.Picture));
        Assert.IsType<ActionMenuState>(play.Top);
        play.Key("keyCancel");
        // What does not end an action leaves it.
        Shown();
        play.Click(screen.CenterButton);
        play.Click(screen.ReserveSnapButton);
        Assert.NotNull(screen.Map.Path);
        play.Click(screen.InventoryButton);
        Assert.Null(screen.Map.Path);

        void Shown()
        {
            play.ClickTile(14, 11);
            Assert.NotNull(screen.Map.Path);
        }

        void Gone(Action act)
        {
            Shown();
            act();
            Assert.Null(screen.Map.Path);
        }
    }

    [Fact]
    public void AnotherSelectionAndAMoveUpTakeThePreviewAway()
    {
        var arena = Mover();
        var friend = BattleAbortTests.Xcom(arena, 50, 12, 12);
        arena.Put(10, 10, 0, BattleTilePart.Floor, GravLift);
        arena.Put(10, 10, 1, BattleTilePart.Floor, GravLift);
        using var play = new Playing(mods, arena, With(("battleNewPreviewPath", "2")));
        play.ClickTile(13, 10);
        Assert.NotNull(play.Screen.Map.Path);
        play.Commands.FollowSelection(friend.Id);
        play.Tick(2);
        Assert.Equal((friend.Id, null), (play.Selected, play.Screen.Map.Path));
        play.Commands.FollowSelection(arena.Soldier.Id);
        play.Tick(2);
        play.ClickTile(13, 10);
        play.Click(play.Screen.UnitUpButton);
        play.Finish();
        Assert.Equal((At(10, 10, 1), null), (arena.Soldier.Position, play.Screen.Map.Path));
    }

    /// <summary>cancelAllActions comes before the walk, once validateUpDown passed: what cannot be paid has ended the action all the same, and a way that is not there ends nothing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AMoveUpThatCannotBePaidEndsThePreviewAndTheAim(bool up)
    {
        // The soldier flies, and below the lowest level is no way.
        var arena = Mover();
        using var play = new Playing(mods, arena, With(("battleNewPreviewPath", "2")));
        play.ClickTile(13, 10);
        Assert.NotNull(play.Screen.Map.Path);
        arena.Soldier.TimeUnits = 1;
        play.Click(up ? play.Screen.UnitUpButton : play.Screen.UnitDownButton);
        Assert.Equal((At(10, 10), up), (arena.Soldier.Position, play.Screen.Map.Path is null));
        if (!up) play.ClickTile(13, 10, Right);
        play.Pick("STR_SNAP_SHOT");
        play.Click(up ? play.Screen.UnitUpButton : play.Screen.UnitDownButton);
        Assert.Equal((At(10, 10), up ? CursorType.Normal : CursorType.Aim), (arena.Soldier.Position, play.Screen.Map.CursorType));
    }

    /// <summary>secondaryAction during an aim, which only the touched right button reaches: the turret alone, and the aim goes on.</summary>
    [Fact]
    public void ATouchedRightButtonDuringAnAimTurnsTheTurretAlone()
    {
        var arena = Mover();
        (arena.Soldier.TurretType, arena.Soldier.DirectionTurret) = (0, 2);
        var (play, sent) = Listed(arena, With(("oxceBattleTouchButtonsEnabled", "true")));
        using var _ = play;
        play.Pick("STR_SNAP_SHOT");
        play.Click(play.Screen.RightButton);
        play.ClickTile(10, 13);
        play.Finish();
        Assert.Equal(new TurnUnit(arena.Soldier.Id, At(10, 13), Turret: false, Aiming: true), Assert.Single(sent.OfType<TurnUnit>()));
        Assert.Equal((2, 4, 98, CursorType.Aim), (arena.Soldier.Direction, arena.Soldier.DirectionTurret, arena.Soldier.TimeUnits, play.Screen.Map.CursorType));
        play.ClickTile(10, 13, Right);
        play.ClickTile(13, 10);
        play.Finish();
        Assert.False(sent.OfType<TurnUnit>().Last().Aiming);
    }

    /// <summary>popState: a turn that ends without a result ends the aim of a throw or a launch with its waypoints, also when there was nothing to turn.</summary>
    [Theory]
    [InlineData(true, 10, 13, 4)]
    [InlineData(true, 13, 10, 2)]
    [InlineData(false, 10, 13, 4)]
    [InlineData(false, 13, 10, 2)]
    public void ATurnDuringTheAimOfAThrowOrALaunchEndsTheAim(bool launch, int x, int y, int direction)
    {
        var (play, sent) = Listed(Lobber(launch), With(("oxceBattleTouchButtonsEnabled", "true")));
        using var _ = play;
        var (screen, soldier) = (play.Screen, play.Arena.Soldier);
        Aim(play, launch);
        play.Click(screen.RightButton);
        play.ClickTile(x, y);
        play.Finish();
        Assert.True(Assert.Single(sent.OfType<TurnUnit>()).Aiming);
        Assert.Equal((2, direction, 100 - (direction - 2)), (soldier.Direction, soldier.DirectionTurret, soldier.TimeUnits));
        Assert.Equal((null, CursorType.Normal, 0, false), (play.Commands.Aiming, screen.Map.CursorType, screen.Map.Waypoints.Count, screen.LaunchButton.Visible));
    }

    /// <summary>popState's actionFailed: a turn that could not be paid leaves the aim, also after some of its eighths.</summary>
    [Theory]
    [InlineData(true, 0, 2)]
    [InlineData(true, 1, 3)]
    [InlineData(false, 0, 2)]
    [InlineData(false, 1, 3)]
    public void ATurnThatCannotBePaidLeavesTheAimOfAThrowOrALaunch(bool launch, int timeUnits, int direction)
    {
        using var play = new Playing(mods, Lobber(launch), With(("oxceBattleTouchButtonsEnabled", "true")));
        var map = play.Screen.Map;
        Aim(play, launch);
        play.Arena.Soldier.TimeUnits = timeUnits;
        play.Click(play.Screen.RightButton);
        play.ClickTile(10, 13);
        play.Finish();
        Assert.Equal((direction, "STR_NOT_ENOUGH_TIME_UNITS"), (play.Arena.Soldier.DirectionTurret, play.Warning));
        Assert.Equal((launch ? CursorType.Waypoint : CursorType.Throw, launch ? 2 : 0, launch), (map.CursorType, map.Waypoints.Count, play.Screen.LaunchButton.Visible));
    }

    /// <summary>cancelCurrentAction takes the mark of a throw to confirm, and only without one the aim.</summary>
    [Fact]
    public void ATurnDuringAConfirmedThrowTakesTheMarkBeforeTheAim()
    {
        using var play = new Playing(mods, Lobber(launch: false), With(("oxceBattleTouchButtonsEnabled", "true"), ("battleConfirmFireMode", "true")));
        var map = play.Screen.Map;
        Aim(play, launch: false);
        play.ClickTile(14, 10);
        Assert.Single(map.Waypoints);
        play.Click(play.Screen.RightButton);
        play.ClickTile(10, 13);
        play.Finish();
        Assert.Equal((0, CursorType.Throw), (map.Waypoints.Count, map.CursorType));
        play.ClickTile(10, 13);
        play.Finish();
        Assert.Equal(CursorType.Normal, map.CursorType);
    }

    /// <summary>A skill's throw: the host's aim ends too. One that was chosen during another aim with a result keeps that result, which every turn then ends with, so the aim stays.</summary>
    [Theory]
    [InlineData(100)]
    [InlineData(8)]
    public void ATurnDuringTheAimOfASkillsThrowEndsItUnlessTheSkillLeftAResult(int timeUnits)
    {
        var (arena, _) = BattleSkillTests.Open(BattleSkillTests.Aim + "  - type: SKILL_THROW\n    targetMode: 6\n    battleType: 1\n    costUse: {time: 9}\n");
        var (play, sent) = Listed(arena, With(("oxceBattleTouchButtonsEnabled", "true")));
        using var _ = play;
        play.Click(play.Screen.SkillsButton);
        play.Key("keyBattleActionItem1");
        arena.Soldier.TimeUnits = timeUnits;
        play.Click(play.Screen.SkillsButton);
        play.Key("keyBattleActionItem2");
        Assert.Equal((BattleAimKind.Throw, "SKILL_THROW"), (play.Commands.Aiming?.Kind, play.Commands.AimingSkill));
        sent.Clear();
        play.Click(play.Screen.RightButton);
        play.ClickTile(13, 10);
        play.Finish();
        var ended = timeUnits == 100;
        Assert.Equal((ended ? null : BattleAimKind.Throw, ended ? 1 : 0), (play.Commands.Aiming?.Kind, sent.OfType<CancelAction>().Count()));
        Assert.Equal(ended ? "" : "STR_NOT_ENOUGH_TIME_UNITS", play.Commands.MessageKey);
    }

    /// <summary>A soldier with a turret and a launcher or a grenade in the hand.</summary>
    private static Arena Lobber(bool launch)
    {
        var arena = launch ? BattleLaunchTests.Load().Arena : BattleThrowingTests.Load().Arena;
        (arena.Soldier.TurretType, arena.Soldier.DirectionTurret) = (0, 2);
        return arena;
    }

    private static void Aim(Playing play, bool launch)
    {
        play.Pick(launch ? "STR_LAUNCH_MISSILE" : "STR_THROW");
        if (!launch) return;
        play.ClickTile(12, 10);
        play.ClickTile(14, 11);
    }

    /// <summary>btnNextSoldierClick asks for the right button with the touch buttons, for its key too: the event's state lies where the button's number is (ADR 0055).</summary>
    [Fact]
    public void TheTouchedRightButtonOnTheNextUnitsButtonGoesBack()
    {
        var arena = Mover();
        BattleAbortTests.Xcom(arena, 50, 12, 12);
        BattleAbortTests.Xcom(arena, 51, 12, 14);
        using var play = new Playing(mods, arena, With(("oxceBattleTouchButtonsEnabled", "true"), ("keyBattlePrevUnit", "112")));
        var (screen, next) = (play.Screen, play.Screen.NextUnitButton);
        Assert.Equal((50, 51), (After(() => play.Click(next)), After(() => play.Click(next, Right))));
        play.Click(screen.RightButton);
        Assert.Equal((51, 51), (After(() => play.Click(next)), After(() => play.Key("keyBattleNextUnit"))));
        // With Shift too, and the key of the previous unit asks for no button.
        Assert.Equal((51, 51), (After(() => play.Key("keyBattleNextUnit", InputKeyModifiers.Shift)), After(() => play.Key("keyBattlePrevUnit"))));
        play.Click(screen.MiddleButton);
        Assert.Equal((50, 50), (After(() => play.Click(next)), After(() => play.Key("keyBattleNextUnit"))));

        int After(Action act)
        {
            play.Commands.FollowSelection(arena.Soldier.Id);
            play.Tick(2);
            act();
            return play.Selected;
        }
    }

    [Fact]
    public void TheSpecialWeaponTakesThePreviewAwayAndASkillOnlyWhenItIsChosen()
    {
        var options = With(("battleNewPreviewPath", "2"), ("oxceBattleTouchButtonsEnabled", "true"));
        using (var play = new Playing(mods, BattleModelCombatTests.WithFist().Arena, options))
        {
            play.ClickTile(12, 10);
            Assert.NotNull(play.Screen.Map.Path);
            play.Click(play.Screen.SpecialButton);
            Assert.IsType<ActionMenuState>(play.Top);
            Assert.Null(play.Screen.Map.Path);
            play.Key("keyCancel");
            // The touched middle button asks for the article.
            play.Click(play.Screen.MiddleButton);
            play.Click(play.Screen.SpecialButton);
            Assert.Equal((play.Screen, BattleViewModel.UfopaediaCode), (play.Top, play.Warning));
            // Its key asks for it too, and opens the menu without the button.
            play.Key("keyBattleUseSpecial");
            Assert.Equal(play.Screen, play.Top);
            play.Click(play.Screen.MiddleButton);
            play.Key("keyBattleUseSpecial");
            Assert.IsType<ActionMenuState>(play.Top);
        }
        using var skilled = new Playing(mods, BattleModelItemUseTests.WithSkill(BattleSkillTests.Aim).Arena, options);
        skilled.ClickTile(12, 10);
        skilled.Click(skilled.Screen.SkillsButton);
        Assert.NotNull(skilled.Screen.Map.Path);
        skilled.Key("keyBattleActionItem1");
        Assert.NotNull(skilled.Commands.Aiming);
        Assert.Null(skilled.Screen.Map.Path);
    }

    /// <summary>psiButtonAction leaves the preview, and cancelCurrentAction takes it away before the aim.</summary>
    [Fact]
    public void AnAimOverAPreviewEndsAfterIt()
    {
        var (arena, _) = BattleModelItemUseTests.Holding(BattleModelItemUseTests.Amp);
        var special = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Soldier.Id, Slot = "", IsSpecialWeapon = true };
        arena.Battle.AddItem(special);
        arena.Soldier.SpecialWeaponIds.Add(special.Id);
        using var play = new Playing(mods, arena, With(("battleNewPreviewPath", "2")));
        play.ClickTile(12, 10);
        play.Click(play.Screen.PsiButton);
        Assert.NotNull(play.Screen.Map.Path);
        play.Click(play.Screen.RightHand.Picture);
        Assert.Equal((play.Screen, null, CursorType.Psi), (play.Top, play.Screen.Map.Path, play.Screen.Map.CursorType));
        play.Click(play.Screen.RightHand.Picture);
        Assert.Equal((play.Screen, CursorType.Normal), (play.Top, play.Screen.Map.CursorType));
    }

    [Fact]
    public void TheTouchButtonsTakeNothingInAnotherSidesTurn()
    {
        using var play = new Playing(mods, Mover(), With(("oxceBattleTouchButtonsEnabled", "true")));
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile));
        play.Finish();
        play.Click(play.Screen.CtrlButton);
        play.Tick();
        Assert.Equal((false, false), (play.Screen.CtrlButton.Inverted, play.Screen.Map.Model.Screen.Ctrl));
    }

    [Fact]
    public void TheEndOfTheTurnTakesThePreviewAway()
    {
        using var play = new Playing(mods, Mover(), With(("battleNewPreviewPath", "2")));
        play.ClickTile(12, 10);
        play.Key("keyBattleEndTurn");
        Assert.Null(play.Screen.Map.Path);
    }

    /// <summary>The host tells the way as far as the side knows its tiles (ADR 0055), and the walk takes two clicks, also where that is no step at all.</summary>
    [Theory]
    [InlineData(13, 2)]
    [InlineData(11, 0)]
    public void AWayIntoTheUnknownIsShownAsFarAsItIsKnown(int unknown, int steps)
    {
        var (play, sent) = Listed(Mover(), With(("battleNewPreviewPath", "2")));
        using var _ = play;
        play.Arena.Battle.Map.SetDiscovered(play.Arena.Battle.Map.TileIndex(At(unknown, 10)), BattleTilePart.Floor, false, BattleFaction.Player);
        play.ClickTile(13, 10);
        Assert.Empty(sent);
        Assert.Equal((steps, 2), (play.Screen.Map.Path!.Steps.Count, play.Screen.Map.Path.GoesOn));
        play.ClickTile(13, 10);
        Assert.Single(sent.OfType<WalkUnit>());
    }

    [Fact]
    public void AShotIsConfirmedByASecondClickOnItsTile()
    {
        var (play, sent) = Listed(Mover("sprayWaypoints: 3\n" + Rifle), With(("battleConfirmFireMode", "true")));
        using var _ = play;
        var map = play.Screen.Map;
        play.Pick("STR_SNAP_SHOT");
        play.ClickTile(14, 10);
        play.ClickTile(15, 10);
        Assert.Equal([At(15, 10)], map.Waypoints);
        Assert.Empty(sent.OfType<Attack>());
        // The right button takes the mark away before the aim.
        play.ClickTile(15, 10, Right);
        Assert.Equal((0, CursorType.Aim), (map.Waypoints.Count, map.CursorType));
        play.ClickTile(15, 10);
        play.ClickTile(15, 10);
        play.Finish();
        Assert.Equal(At(15, 10), Assert.Single(sent.OfType<Attack>()).Target);
        Assert.Equal((0, CursorType.Aim), (map.Waypoints.Count, map.CursorType));
        play.ClickTile(15, 10, Right);
        // A spray does not fire at its last waypoint by itself: a click more does, without a waypoint of its own.
        play.Pick("STR_AUTO_SHOT");
        Hold(play, InputKeyModifiers.Control | InputKeyModifiers.Shift);
        play.ClickTile(15, 10);
        Hold(play, InputKeyModifiers.None);
        play.ClickTile(15, 11);
        play.ClickTile(14, 11);
        Assert.Equal(3, map.Waypoints.Count);
        Assert.Single(sent.OfType<Attack>());
        play.ClickTile(13, 11);
        Assert.Equal([At(15, 10), At(15, 11), At(14, 11)], sent.OfType<Attack>().Last().SprayWaypoints);
    }

    /// <summary>primaryAction reaches the psi actions before it asks for the confirmation.</summary>
    [Theory]
    [InlineData(BattleAimKind.Panic)]
    [InlineData(BattleAimKind.MindControl)]
    public void APsiAttackIsNotConfirmed(BattleAimKind kind)
    {
        var (arena, _) = BattleModelItemUseTests.Holding(BattleModelItemUseTests.Amp);
        var (play, sent) = Listed(arena, With(("battleConfirmFireMode", "true")));
        using var _1 = play;
        play.Click(play.Screen.RightHand.Picture);
        play.Key(kind == BattleAimKind.MindControl ? "keyBattleActionItem3" : "keyBattleActionItem2");
        Assert.Equal(kind, play.Commands.Aiming?.Kind);
        play.ClickTile(15, 10);
        Assert.Equal((kind, At(15, 10)), Assert.Single(sent.OfType<Attack>()) is var attack ? (attack.Kind, attack.Target) : default);
    }

    /// <summary>primaryAction reaches a mind probe before it asks for the confirmation.</summary>
    [Fact]
    public void AMindProbeIsNotConfirmed()
    {
        var (arena, _) = BattleThrowingTests.Load(more: static rules => BattleTestSupport.Replaced(rules, "- type: GRENADE\n    battleType: 4\n", "- type: GRENADE\n    battleType: 8\n    costUse: {time: 10}\n"));
        var (play, sent) = Listed(arena, With(("battleConfirmFireMode", "true")));
        using var _ = play;
        play.Click(play.Screen.RightHand.Picture);
        play.Key("keyBattleActionItem1");
        if (play.Commands.Aiming?.Kind != BattleAimKind.Use) play.Pick("STR_USE_MIND_PROBE");
        play.ClickTile(15, 10);
        Assert.Single(sent.OfType<Attack>());
    }

    /// <summary>A medikit's skill during an aim leaves an aim that only turns the unit: primaryAction's last branch, after the confirmation.</summary>
    [Fact]
    public void AnAimThatOnlyTurnsIsConfirmed()
    {
        var (arena, _) = BattleSkillTests.Open(BattleSkillTests.Aim + "  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n");
        BattleSkillTests.CarryKit(arena, "MED");
        var (play, sent) = Listed(arena, With(("battleConfirmFireMode", "true")));
        using var _ = play;
        play.Click(play.Screen.SkillsButton);
        play.Key("keyBattleActionItem1");
        play.Click(play.Screen.SkillsButton);
        play.Key("keyBattleActionItem2");
        if (play.Top != play.Screen) play.Key("keyCancel");
        Assert.Equal(BattleAimKind.Use, play.Commands.Aiming?.Kind);
        sent.Clear();
        play.ClickTile(10, 12);
        Assert.Empty(sent.OfType<Attack>());
        play.ClickTile(10, 12);
        Assert.True(Assert.Single(sent.OfType<Attack>()).TurnOnly);
    }

    [Fact]
    public void TheRightButtonOnTheNumbersTurnsTheNamesOnAndOff()
    {
        var (play, sent) = Listed(Mover());
        using var _ = play;
        Assert.False(play.Arena.Battle.NameDisplay);
        play.Click(play.Screen.StatsButton, Right);
        Assert.True(play.Arena.Battle.NameDisplay);
        play.Click(play.Screen.StatsButton, Right);
        Assert.Equal([new SetNameDisplay(play.Arena.Soldier.Id, true), new SetNameDisplay(play.Arena.Soldier.Id, false)], sent);
        // Another player's choice shows here too.
        play.Hear([.. play.Arena.Campaign.Execute(new SetNameDisplay(play.Arena.Soldier.Id, true)).Events]);
        play.Finish();
        play.Click(play.Screen.StatsButton, Right);
        Assert.False(play.Arena.Battle.NameDisplay);
    }

    [Fact]
    public void CtrlAndFNameTheWoundedParts()
    {
        var arena = Mover();
        (arena.Soldier.FatalWounds[0], arena.Soldier.FatalWounds[3], arena.Soldier.FatalWounds[4]) = (1, 2, 1);
        using var play = new Playing(mods, arena);
        play.Key('f');
        Assert.Same(play.Screen, play.Top);
        play.Key('f', InputKeyModifiers.Control);
        Assert.Equal("STR_FATAL_WOUNDS\n\nSTR_HEAD\nSTR_LEFT_ARM\nSTR_RIGHT_LEG", Assert.IsType<InfoboxState>(play.Top).Text.Content);
    }

    [Fact]
    public void TheTouchButtonsStandForTheKeysAndTheMouseButtons()
    {
        var (play, sent) = Listed(Mover(), With(("oxceBattleTouchButtonsEnabled", "true"), ("strafe", "true")));
        using var _ = play;
        var screen = play.Screen;
        Assert.True(screen.CtrlButton.Visible && screen.MiddleButton.Visible);
        play.Click(screen.CtrlButton);
        play.Click(screen.ShiftButton);
        play.Tick();
        Assert.Equal((true, false, true, true, false), (screen.CtrlButton.Inverted, screen.AltButton.Inverted, screen.ShiftButton.Inverted, screen.Map.Model.Screen.Ctrl, screen.Map.Model.Screen.Alt));
        Assert.Empty(sent);
        play.ClickTile(12, 10);
        play.Finish();
        Assert.Equal(new WalkUnit(play.Arena.Soldier.Id, At(12, 10), BattleMoveType.RunOrStrafe, true) { StepLimit = 1 }, sent[0]);
        play.Click(screen.CtrlButton);
        play.Click(screen.ShiftButton);
        play.Click(screen.AltButton);
        play.ClickTile(13, 10);
        play.Finish();
        Assert.Equal(BattleMoveType.Sneak, sent.OfType<WalkUnit>().Last().Move);
        // The left button is the right one, or the middle one, never both.
        play.Click(screen.RightButton);
        play.ClickTile(13, 13);
        play.Finish();
        Assert.Single(sent.OfType<TurnUnit>());
        play.Click(screen.RightHand.Picture);
        Assert.Single(sent.OfType<ToggleHandForReactions>());
        // The hands' keys follow them too.
        play.Key("keyBattleUseRightHand");
        play.Key("keyBattleUseLeftHand");
        Assert.Equal([true, true, false], sent.OfType<ToggleHandForReactions>().Select(static toggle => toggle.RightHand));
        play.Click(screen.MiddleButton);
        Assert.Equal((false, true), (screen.RightButton.Inverted, screen.MiddleButton.Inverted));
        play.Key("keyBattleUseRightHand");
        Assert.Equal((screen, BattleViewModel.UfopaediaCode), (play.Top, play.Warning));
        play.Click(screen.RightHand.Picture);
        Assert.Equal((screen, BattleViewModel.UfopaediaCode), (play.Top, play.Warning));
        play.Click(screen.RightButton);
        Assert.Equal((true, false), (screen.RightButton.Inverted, screen.MiddleButton.Inverted));
        // The numbers ask for the real button.
        play.Click(screen.StatsButton);
        Assert.IsType<UnitInfoState>(play.Top);
    }

    [Fact]
    public void TheTouchButtonsGoWithTheTurnAndComeBackWithTheNext()
    {
        var written = new List<(string, string)>();
        using var play = new Playing(mods, Mover(), With(("oxceBattleTouchButtonsEnabled", "true")));
        var (screen, ui) = (play.Screen, play.Context.Layer.Ui);
        ui.OptionWritten = (id, value) => written.Add((id, value));
        play.Click(screen.AltButton);
        play.Key("keyBattleEndTurn");
        Assert.Equal((false, false, true), (screen.CtrlButton.Visible, screen.AltButton.Inverted, ui.TouchButtons));
        for (var guard = 0; guard < 50 && !(ReferenceEquals(play.Top, screen) && !screen.IsPlaying && screen.CtrlButton.Visible); guard++)
        {
            play.Key(' ');
            play.Tick();
        }
        Assert.True(screen.CtrlButton.Visible);
        Assert.Empty(written);
        // The player's own choice is kept in the option.
        screen.ShowTouchButtons(BattlescapeState.TouchButtonsChange.Toggle);
        Assert.False(screen.CtrlButton.Visible);
        screen.ShowTouchButtons(BattlescapeState.TouchButtonsChange.Restore);
        Assert.False(screen.CtrlButton.Visible);
        screen.ShowTouchButtons(BattlescapeState.TouchButtonsChange.Toggle);
        Assert.True(screen.CtrlButton.Visible);
        Assert.Equal([("oxceBattleTouchButtonsEnabled", "false"), ("oxceBattleTouchButtonsEnabled", "true")], written);
    }

    [Fact]
    public void ARefusedEndOfTheTurnLeavesTheTouchButtons()
    {
        using var play = new Playing(mods, Mover(), With(("oxceBattleTouchButtonsEnabled", "true")), answer: static command => command is EndTurn
            ? new([new Oxce.Gameplay.Campaigns.CampaignActionBlocked("no") { Code = "battle.end-turn-unavailable" }]) : null);
        play.Key("keyBattleEndTurn");
        play.Tick();
        Assert.True(play.Screen.CtrlButton.Visible);
    }
}
