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

/// <summary>The buttons of the units in sight, the night vision, the brightness and the keys with Ctrl and Alt (Phase 8 branch 3 S18).</summary>
public sealed partial class BattlescapePlayTests
{
    private const InputKeyModifiers Ctrl = InputKeyModifiers.Control;

    /// <summary>The alien at 15, 10 is seen by <paramref name="watchers"/> and nobody else.</summary>
    private static void Watch(Arena arena, params BattleUnit[] watchers)
    {
        foreach (var unit in arena.Battle.Units) unit.ClearVisibleUnits();
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, true);
        foreach (var unit in watchers) unit.AddToVisibleUnits(arena.Alien.Id);
        arena.Battle.MarkChanged();
    }

    // ---- btnVisibleUnitClick ----

    [Fact]
    public void AButtonOfAUnitInSightCentersOnItAndTheMapDoesNotGetTheClick()
    {
        var arena = Armed();
        Watch(arena, arena.Soldier);
        var (play, sent) = Listed(arena);
        using var _ = play;
        var (screen, camera) = (play.Screen, play.Screen.Map.Camera);
        Assert.Equal([true, false], screen.VisibleUnits.Take(2).Select(static unit => unit.Button.Visible));
        play.Click(screen.VisibleUnits[0].Button);
        Assert.Equal(At(15, 10), camera.CenterPosition);
        play.Click(screen.CenterButton);
        play.Key("keyBattleCenterEnemy1");
        Assert.Equal(At(15, 10), camera.CenterPosition);
        // The second has nobody.
        play.Click(screen.CenterButton);
        play.Key("keyBattleCenterEnemy2");
        Assert.Equal((At(10, 10), arena.Soldier.Id), (camera.CenterPosition, play.Selected));
        Assert.Empty(sent);
    }

    /// <summary>The event becomes SDL_NOEVENT, so that a surface below with the same key does not get it; a hidden button leaves it.</summary>
    [Fact]
    public void AButtonOfAUnitInSightKeepsItsKey()
    {
        var arena = Armed();
        Watch(arena, arena.Soldier);
        using var play = new Playing(mods, arena, With(("keyBattleShowLayers", "49")));
        play.Key("keyBattleCenterEnemy1");
        Assert.False(play.Screen.Map.Camera.ShowAllLayers);
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile));
        play.Finish();
        Assert.False(play.Screen.VisibleUnits[0].Button.Visible);
        play.Key("keyBattleCenterEnemy1");
        Assert.True(play.Screen.Map.Camera.ShowAllLayers);
    }

    [Theory]
    [InlineData(Right, false)]
    [InlineData(1, true)]
    public void TheRightButtonSelectsWhoSeesTheUnitWithTheMostTimeUnitsAndCentersAlsoWithShift(byte button, bool touched)
    {
        var arena = Armed();
        var (near, far) = (BattleAbortTests.Xcom(arena, 50, 12, 12), BattleAbortTests.Xcom(arena, 51, 6, 6));
        (near.TimeUnits, far.TimeUnits, arena.Soldier.TimeUnits) = (40, 60, 100);
        Watch(arena, near, far);
        using var play = new Playing(mods, arena, With(("oxceBattleTouchButtonsEnabled", "true")));
        play.Pick("STR_SNAP_SHOT");
        if (touched) play.Click(play.Screen.RightButton);
        Hold(play, InputKeyModifiers.Shift);
        play.Click(play.Screen.VisibleUnits[0].Button, button);
        Assert.Equal((51, At(6, 6), (object?)null, CursorType.Normal), (play.Selected, play.Screen.Map.Camera.CenterPosition, play.Commands.Aiming, play.Screen.Map.CursorType));
    }

    [Fact]
    public void AKeyStandsForTheRightButtonWhileThatIsTouched()
    {
        var arena = Armed();
        Watch(arena, BattleAbortTests.Xcom(arena, 50, 12, 12));
        using var play = new Playing(mods, arena, With(("oxceBattleTouchButtonsEnabled", "true")));
        play.Click(play.Screen.RightButton);
        play.Key("keyBattleCenterEnemy1");
        Assert.Equal((50, At(12, 12)), (play.Selected, play.Screen.Map.Camera.CenterPosition));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheRightButtonEndsAnAimOnlyWhenSomebodySeesTheUnit(bool seen)
    {
        var arena = Armed();
        BattleAbortTests.Xcom(arena, 50, 12, 12);
        // The unit that aims is the one that is selected again.
        Watch(arena, seen ? [arena.Soldier] : []);
        using var play = new Playing(mods, arena);
        play.Pick("STR_SNAP_SHOT");
        play.Screen.Map.Camera.CenterOnPosition(At(5, 5));
        play.Click(play.Screen.VisibleUnits[0].Button, Right);
        Assert.Equal((arena.Soldier.Id, seen, seen ? At(10, 10) : At(5, 5), ""), (play.Selected, play.Commands.Aiming is null, play.Screen.Map.Camera.CenterPosition, play.Warning));
        Assert.Equal(seen ? CursorType.Normal : CursorType.Aim, play.Screen.Map.CursorType);
    }

    /// <summary>cancelAllActions' removePreview and primaryAction's resetObstacles, also when the spotter is the unit that is selected.</summary>
    [Fact]
    public void TheRightButtonTakesThePreviewAndTheObstaclesAway()
    {
        var arena = Mover();
        Watch(arena, arena.Soldier);
        using var play = new Playing(mods, arena, With(("battleNewPreviewPath", "2")));
        var map = play.Screen.Map;
        play.ClickTile(12, 10);
        map.MarkObstacles([new(At(11, 10), BattleTilePart.Floor)]);
        map.EnableObstacles();
        play.Click(play.Screen.VisibleUnits[0].Button);
        Assert.Equal((true, true), (map.Path is not null, map.ShowsObstacles));
        play.Click(play.Screen.VisibleUnits[0].Button, Right);
        Assert.Equal((arena.Soldier.Id, null, false), (play.Selected, map.Path, map.ShowsObstacles));
    }

    /// <summary>The centring asks no allowButtons, the selection does.</summary>
    [Fact]
    public void WhileTheHostThinksTheButtonsStillCenter()
    {
        var arena = Armed();
        Watch(arena, BattleAbortTests.Xcom(arena, 50, 12, 12));
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = new ManualSessionScheduler() };
        using var play = new Playing(mods, arena, existing: session);
        play.Key("keyBattleEndTurn");
        Assert.True(play.Commands.EndTurnOpen);
        play.Click(play.Screen.VisibleUnits[0].Button, Right);
        Assert.Equal((arena.Soldier.Id, At(10, 10)), (play.Selected, play.Screen.Map.Camera.CenterPosition));
        // The client does not even ask, nor for the time units and the marker: a refusal would leave its code.
        play.Key(TextEdit.KeyDelete, Ctrl | InputKeyModifiers.Shift);
        var (across, down) = play.PlaceOf(10, 10);
        play.Move(across, down);
        play.Key('c', InputKeyModifiers.Alt);
        Assert.Equal("", play.Commands.Message);
        play.Click(play.Screen.VisibleUnits[0].Button);
        Assert.Equal(At(15, 10), play.Screen.Map.Camera.CenterPosition);
    }

    [Fact]
    public void AButtonOfAUnitThatIsCarriedCentersOnItsCarrier()
    {
        var arena = Armed();
        var friend = BattleAbortTests.Xcom(arena, 50, 12, 12);
        Watch(arena);
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false);
        friend.FatalWounds[1] = 1;
        using var play = new Playing(mods, arena);
        var model = play.Screen.Map.Model;
        play.Click(play.Screen.VisibleUnits[0].Button);
        Assert.Equal(At(12, 12), play.Screen.Map.Camera.CenterPosition);
        // Lifted: no place of its own, but its carrier's.
        model.Apply(new BattleUnitsChanged(BattleFaction.Player, [model.Units[50] with { IsOut = true, Position = null, Whereabouts = At(7, 7) }]));
        play.Click(play.Screen.VisibleUnits[0].Button);
        Assert.Equal(At(7, 7), play.Screen.Map.Camera.CenterPosition);
    }

    // ---- the vision and the light ----

    [Fact]
    public void TheNightVisionAndTheBrightnessTakeEachOthersPlaceAndAreKeptWithTheBattle()
    {
        using var play = new Playing(mods, Armed());
        var (map, battle) = (play.Screen.Map, play.Arena.Battle);
        play.Key("keyNightVisionToggle");
        Assert.Equal((new BattleMapVision(true, 0), true), (map.Vision, battle.ToggleNightVision));
        play.Key(TextEdit.KeyEnd, Ctrl);
        Assert.Equal((new BattleMapVision(false, 1), 1, false), (map.Vision, map.Model.Screen.DebugVision, battle.ToggleNightVision));
        play.Key(TextEdit.KeyEnd, Ctrl);
        Assert.Equal(new BattleMapVision(false, 2), map.Vision);
        play.Key(TextEdit.KeyEnd, Ctrl);
        Assert.Equal((new BattleMapVision(false, 0), 0), (map.Vision, map.Model.Screen.DebugVision));
        play.Key(TextEdit.KeyEnd, Ctrl);
        play.Key("keyNightVisionToggle");
        Assert.Equal((new BattleMapVision(true, 0), 0, true), (map.Vision, map.Model.Screen.DebugVision, battle.ToggleNightVision));
        // oxceToggleBrightnessType 0 keeps the brightness nowhere.
        Assert.Equal(0, battle.ToggleBrightness);
        using var again = new Playing(mods, play.Arena);
        Assert.Equal(new BattleMapVision(true, 0), again.Screen.Map.Vision);
    }

    /// <summary>handle's Ctrl and End asks no allowButtons, as the night vision's key does.</summary>
    [Fact]
    public void InAnotherSidesTurnTheViewsKeysWorkAndTheChoiceIsKeptAfterIt()
    {
        var (play, sent) = Listed(Armed(), NoAiList());
        using var _ = play;
        var (screen, camera) = (play.Screen, play.Screen.Map.Camera);
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile));
        play.Finish();
        play.Key("keyNightVisionToggle");
        play.Key("keyBattlePersonalLighting");
        Assert.False(screen.Map.Vision.NightVision);
        play.Key(TextEdit.KeyEnd, Ctrl);
        Assert.Equal(1, screen.Map.Vision.Brightness);
        // The host's side is X-COM's again, and what it did is still shown.
        Assert.Equal([new KeepMapVision(play.Arena.Soldier.Id, false, 1)], sent);
        // The time units are the player's only in their turn.
        play.Key(TextEdit.KeyDelete, Ctrl | InputKeyModifiers.Shift);
        play.Key('c', Ctrl);
        Assert.Equal((true, "STR_SINGLE_MAP_LAYER_ACTIVATED"), (camera.ShowSingleLayer, play.Warning));
        // What is played goes on.
        play.Hear(Enumerable.Range(0, 6).Select(ICampaignEvent (step) => new UnitStepped(play.Arena.Soldier.Id, At(10 + step, 10), At(11 + step, 10), 2, 4, 3)).ToArray());
        Assert.True(screen.IsPlaying);
        play.Key('c', Ctrl);
        Assert.Equal((false, true, "STR_SINGLE_MAP_LAYER_DEACTIVATED"), (camera.ShowSingleLayer, screen.IsPlaying, play.Warning));
        play.Finish();
        play.Hear(new BattleSideChanged(2, BattleFaction.Player));
        play.Finish();
        Assert.Single(sent);
    }

    /// <summary>persistToggles writes at the key's press, so the autosave of BattlescapeState::init has it, whether the key came while the host thought or while its turn was shown.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheAutosaveHasTheVisionChosenInAnotherSidesTurn(bool thinking)
    {
        var arena = WithWalker();
        arena.Battle.Options = arena.Battle.Options with { AutosaveFrequency = 1 };
        var scheduler = new ManualSessionScheduler();
        using var play = new Playing(mods, arena, existing: new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler });
        var saved = new List<bool>();
        play.Context.AutosaveRequested = () => saved.Add(arena.Battle.ToggleNightVision);
        play.Key("keyNightVisionToggle");
        Assert.True(arena.Battle.ToggleNightVision);
        play.Key("keyBattleEndTurn");
        if (thinking) play.Key(TextEdit.KeyEnd, Ctrl);
        while (scheduler.RunNext()) { }
        play.Tick(2);
        Assert.Equal(BattleFaction.Hostile, Assert.IsType<NextTurnState>(play.Top).Notice.Side);
        play.Key(' ');
        play.Tick();
        if (!thinking) play.Key(TextEdit.KeyEnd, Ctrl);
        play.Finish();
        Assert.Equal(BattleFaction.Player, Assert.IsType<NextTurnState>(play.Top).Notice.Side);
        Assert.Equal([false], saved);
    }

    [Fact]
    public void DuringTheUnitsOwnWalkAViewsKeyDoesNothing()
    {
        using var play = new Playing(mods, Armed());
        play.ClickTile(14, 10);
        play.Key("keyNightVisionHold");
        Assert.True(play.Screen.IsPlaying);
        play.Key('c', Ctrl);
        Assert.Equal((true, false), (play.Screen.IsPlaying, play.Screen.Map.Camera.ShowSingleLayer));
        // The two keys of the AI neither: C is that of the list.
        play.Key("keyToggleAutoPlay", Ctrl);
        Assert.Equal((play.Screen, false), (play.Top, play.Context.Layer.Ui.AutoCombat));
    }

    [Fact]
    public void ThePersonalLightGoesOffAndOnForTheWholeBattle()
    {
        var (play, sent) = Listed(Armed());
        using var _ = play;
        var (field, model) = (play.Arena.Battle.Field, play.Screen.Map.Model);
        // The arena starts without.
        Assert.False(field.PersonalLighting);
        play.Key("keyBattlePersonalLighting");
        play.Finish();
        Assert.Equal((true, true), (field.PersonalLighting, model.PersonalLight));
        play.Key("keyBattlePersonalLighting");
        play.Finish();
        Assert.Equal((false, false), (field.PersonalLighting, model.PersonalLight));
        Assert.Equal([new SetPersonalLight(play.Arena.Soldier.Id, true), new SetPersonalLight(play.Arena.Soldier.Id, false)], sent);
    }

    [Theory]
    [InlineData("8", true)]
    [InlineData("9", false)]
    public void ANightDarkerThanTheThresholdOpensWithTheNightVisionWhichIsKept(string threshold, bool on)
    {
        var arena = Armed();
        arena.Battle.GlobalShade = 9;
        using var play = new Playing(mods, arena, With(("oxceAutoNightVisionThreshold", threshold)));
        play.Tick();
        Assert.Equal((on, on), (play.Screen.Map.Vision.NightVision, arena.Battle.ToggleNightVision));
    }

    /// <summary>The options' screen puts a new BattlescapeState in the place of the old one: what the options keep nowhere is gone.</summary>
    [Fact]
    public void AfterTheOptionsTheVisionStartsAnew()
    {
        var arena = Armed();
        arena.Battle.GlobalShade = 9;
        using var play = new Playing(mods, arena);
        play.Key(TextEdit.KeyEnd, Ctrl);
        play.Screen.Init();
        Assert.Equal(new BattleMapVision(false, 1), play.Screen.Map.Vision);
        play.Context.Layer.Ui.Apply(UserOptions.Defaults);
        play.Screen.Remake();
        play.Screen.Init();
        Assert.Equal((new BattleMapVision(false, 0), 0), (play.Screen.Map.Vision, play.Screen.Map.Model.Screen.DebugVision));
        play.Context.Layer.Ui.Apply(With(("oxceAutoNightVisionThreshold", "3")));
        play.Screen.Remake();
        play.Screen.Init();
        Assert.Equal((new BattleMapVision(true, 0), true), (play.Screen.Map.Vision, arena.Battle.ToggleNightVision));
    }

    /// <summary>OptionsBaseState::btnCancelClick reads the saved options and goes back to the same BattlescapeState: nothing of the view starts anew.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AfterTheOptionsCancelTheViewIsAsItWas(bool nightVision)
    {
        var arena = Armed();
        arena.Battle.EnviroEffectsId = "STR_FOG";
        arena.Battle.GlobalShade = 9;
        using var play = new Playing(mods, arena, NoAiList());
        var (screen, context) = (play.Screen, play.Context.Layer);
        if (nightVision) play.Key("keyNightVisionToggle");
        else play.Key(TextEdit.KeyEnd, Ctrl);
        play.Tick(10);
        var map = screen.Map;
        play.Key('c', Ctrl);
        play.Click(screen.LayersButton);
        play.Key(TextEdit.KeyHome, Ctrl);
        var seen = View();
        Assert.Equal((new BattleMapVision(nightVision, nightVision ? 0 : 1), nightVision, true, true, 2u, 0), seen);
        // With this threshold a new BattlescapeState would turn the night vision on.
        context.Ui.Apply(With(("oxceAutoNightVisionThreshold", "3")));
        screen.Init();
        play.Tick(2);
        Assert.Equal(seen, View());

        (BattleMapVision, bool, bool, bool, uint, int) View() =>
            (map.Vision, map.NightVisionFade < 16, map.Camera.ShowSingleLayer, map.Camera.ShowAllLayers, screen.LayerNumber.Value, context.ChangedPalettes.Count);
    }

    /// <summary>oxceToggleBrightnessType 0 keeps nothing, whenever the brightness was chosen; while the host thinks, what it keeps is not known, and the view waits.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NewOptionsInAnotherSidesTurnLeaveNoVisionThatNoneKeeps(bool thinking)
    {
        var arena = Armed();
        var scheduler = new ManualSessionScheduler();
        using var play = new Playing(mods, arena, existing: new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler });
        if (thinking) play.Key("keyBattleEndTurn");
        else
        {
            play.Hear(new BattleSideChanged(1, BattleFaction.Hostile));
            play.Finish();
        }
        play.Key(TextEdit.KeyEnd, Ctrl);
        play.Context.Layer.Ui.Apply(UserOptions.Defaults);
        play.Screen.Remake();
        play.Screen.Init();
        Assert.Equal(new BattleMapVision(false, thinking ? 1 : 0), play.Screen.Map.Vision);
        while (scheduler.RunNext()) { }
        play.Tick(2);
        Assert.Equal((default, 0), (play.Screen.Map.Vision, play.Screen.Map.Model.Screen.DebugVision));
    }

    /// <summary>Map::Map: the night vision that is kept fades in from the night again.</summary>
    [Fact]
    public void AfterTheOptionsTheNightVisionFadesInAgain()
    {
        using var play = new Playing(mods, Armed());
        var map = play.Screen.Map;
        play.Key("keyNightVisionToggle");
        play.Tick(10);
        Assert.NotEqual((16, 0), (map.NightVisionFade, map.NightVisionColor));
        play.Context.Layer.Ui.Apply(UserOptions.Defaults);
        play.Screen.Remake();
        play.Screen.Init();
        Assert.Equal((new BattleMapVision(true, 0), 16, 0, false), (map.Vision, map.NightVisionFade, map.NightVisionColor, map.Model.Screen.NightVision));
    }

    /// <summary>The new BattlescapeState has a new Camera, the number of the levels and the environment's palettes from its constructor.</summary>
    [Fact]
    public void AfterTheOptionsTheLevelsAndThePalettesAreANewScreens()
    {
        var arena = Armed();
        arena.Battle.EnviroEffectsId = "STR_FOG";
        using var play = new Playing(mods, arena, NoAiList());
        var (screen, context) = (play.Screen, play.Context.Layer);
        var (camera, fog) = (screen.Map.Camera, screen.Palette);
        Assert.NotEmpty(context.ChangedPalettes);
        play.Key('c', Ctrl);
        play.Click(screen.LayersButton);
        play.Key(TextEdit.KeyHome, Ctrl);
        Assert.Equal((true, true, 2u, 0), (camera.ShowSingleLayer, camera.ShowAllLayers, screen.LayerNumber.Value, context.ChangedPalettes.Count));
        // Only the options' OK does it.
        screen.Init();
        Assert.True(camera.ShowSingleLayer);
        context.Ui.Apply(UserOptions.Defaults);
        screen.Remake();
        screen.Init();
        Assert.Equal((false, false, 1u), (camera.ShowSingleLayer, camera.ShowAllLayers, screen.LayerNumber.Value));
        Assert.NotEmpty(context.ChangedPalettes);
        Assert.Equal(fog.Colors, screen.Palette.Colors);
        Assert.All(screen.Surfaces, surface => Assert.Same(screen.Palette, surface.Palette));
    }

    [Fact]
    public void CtrlCDrawsTheMapAtOnce()
    {
        using var play = new Playing(mods, Armed(), NoAiList());
        play.Screen.Map.Invalidate(false);
        play.Key('c', Ctrl);
        Assert.True(play.Screen.Map.NeedsRedraw);
    }

    // ---- the keys ----

    [Fact]
    public void CtrlSIsTheQuickModeOfTheSideOnTurnAndTheAliensEndsWithTheirTurn()
    {
        using var play = new Playing(mods, Armed(), With(("battleXcomSpeed", "20"), ("battleAlienSpeed", "25")));
        var ui = play.Context.Layer.Ui;
        // Without Ctrl it is the key of the unit's page.
        play.Key('s');
        Assert.IsType<UnitInfoState>(play.Top);
        play.Key("keyCancel");
        Assert.Equal((20, 25), (ui.PlayerSpeed, ui.AlienSpeed));
        play.Key('s', Ctrl);
        Assert.Equal((1, 25, "STR_QUICK_MODE_ACTIVATED"), (ui.PlayerSpeed, ui.AlienSpeed, play.Warning));
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile));
        play.Finish();
        play.Key('s', Ctrl);
        Assert.Equal((1, 1, "STR_QUICK_MODE_ACTIVATED"), (ui.PlayerSpeed, ui.AlienSpeed, play.Warning));
        play.Key('s', Ctrl);
        Assert.Equal((1, 25, "STR_QUICK_MODE_DEACTIVATED"), (ui.PlayerSpeed, ui.AlienSpeed, play.Warning));
        play.Key('s', Ctrl);
        play.Hear(new NextTurnScreenPushed(1, BattleFaction.Neutral));
        Assert.Equal(1, ui.AlienSpeed);
        play.Key(' ');
        play.Tick(2);
        play.Hear(new BattleSideChanged(2, BattleFaction.Player), new NextTurnScreenPushed(2, BattleFaction.Player));
        play.Tick();
        Assert.Equal((1, 25), (ui.PlayerSpeed, ui.AlienSpeed));
        play.Key(' ');
        play.Tick(2);
        Assert.Same(play.Screen, play.Top);
        play.Key('s', Ctrl);
        Assert.Equal((20, "STR_QUICK_MODE_DEACTIVATED"), (ui.PlayerSpeed, play.Warning));
    }

    /// <summary>
    /// A keyboard sends Ctrl, Alt and Shift as presses of their own, and a wheel a press of a button. In the aliens' turn the cursor stays, so the wheel changes the level and the keys reach the screen; an action of the
    /// player's hides the cursor, and BattlescapeState::handle takes neither.
    /// </summary>
    [Fact]
    public void AModifierAndANotchOfTheWheelEndNothingThatIsShown()
    {
        using var play = new Playing(mods, Mover(), With(("battleXcomSpeed", "20"), ("battleAlienSpeed", "25")));
        var (screen, camera, ui) = (play.Screen, play.Screen.Map.Camera, play.Context.Layer.Ui);
        var (soldier, alien) = (play.Arena.Soldier.Id, play.Arena.Alien.Id);
        play.ClickTile(13, 10);
        Assert.True(screen.IsPlaying);
        var level = camera.ViewLevel;
        Modifiers();
        Wheel(1);
        Assert.Equal((true, level, At(10, 10)), (screen.IsPlaying, camera.ViewLevel, play.Screen.Map.Model.Units[soldier].Position));
        play.Key('x');
        play.Finish();

        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile), Go(alien, At(15, 10), At(14, 10), 6));
        Assert.True(screen.IsPlaying);
        Modifiers();
        level = camera.ViewLevel;
        Wheel(1);
        var up = camera.ViewLevel;
        Assert.True(screen.IsPlaying);
        Wheel(-1);
        Assert.Equal((true, level + 1, level), (screen.IsPlaying, up, camera.ViewLevel));
        // Ctrl and S as they are pressed.
        play.Key(0x400000E0, Ctrl);
        play.Key('s', Ctrl);
        Assert.Equal((true, 1), (screen.IsPlaying, ui.AlienSpeed));
        play.Key('x');
        Assert.False(screen.IsPlaying);

        void Modifiers()
        {
            foreach (var (key, held) in new[] { (0u, Ctrl), (1u, InputKeyModifiers.Shift), (2u, InputKeyModifiers.Alt), (4u, Ctrl), (5u, InputKeyModifiers.Shift), (6u, InputKeyModifiers.Alt) })
            {
                play.Key(0x400000E0 + key, held);
                Assert.True(screen.IsPlaying);
            }
        }

        void Wheel(float notches)
        {
            var at = ScreenHarness.LayerPress(play.Context.Layer, 100, 60);
            play.Context.Screens.HandleInput(GameInputEvent.PointerWheel(0, 1, at.X, at.Y, 0, notches));
        }
    }

    /// <summary>warningLongRaw for the player, warning for what is off and for the aliens' quick mode: 96 steps of 50 ms against 24.</summary>
    [Fact]
    public void WhatGoesOnIsSaidForLongerButForTheAliensQuickMode()
    {
        using var play = new Playing(mods, Armed(), NoAiList());
        Assert.Equal((true, false), (Stays('c'), Stays('c')));
        Assert.Equal((true, false), (Stays('s'), Stays('s')));
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile));
        play.Finish();
        Assert.False(Stays('s'));

        bool Stays(char key)
        {
            play.Key(key, Ctrl);
            Assert.NotEqual("", play.Warning);
            play.Tick(200);
            return play.Warning.Length != 0;
        }
    }

    [Fact]
    public void CtrlSWhileTheHostThinksIsTheAliens()
    {
        var arena = Armed();
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = new ManualSessionScheduler() };
        using var play = new Playing(mods, arena, existing: session);
        play.Key("keyBattleEndTurn");
        play.Key('s', Ctrl);
        Assert.Equal((false, true), (play.Context.Layer.Ui.QuickPlayer, play.Context.Layer.Ui.QuickAliens));
    }

    [Fact]
    public void AltCGivesAUnitOfTheSideTheNextMarkerAndCtrlBeforeIt()
    {
        var arena = Armed();
        var friend = BattleAbortTests.Xcom(arena, 50, 12, 12);
        using var play = new Playing(mods, arena, NoAiList());
        foreach (var marker in new[] { 1, 2, 3, 4, 0 })
        {
            Press(12, 12, InputKeyModifiers.Alt);
            Assert.Equal(marker, friend.CustomMarker);
        }
        Press(15, 10, InputKeyModifiers.Alt);
        Press(9, 12, InputKeyModifiers.Alt);
        Assert.All(arena.Battle.Units, static unit => Assert.Equal(0, unit.CustomMarker));
        Press(12, 12, InputKeyModifiers.Alt | Ctrl);
        Assert.Equal((0, true), (friend.CustomMarker, play.Screen.Map.Camera.ShowSingleLayer));

        void Press(int x, int y, InputKeyModifiers keys)
        {
            var (across, down) = play.PlaceOf(x, y);
            play.Move(across, down);
            play.Key('c', keys);
        }
    }

    [Fact]
    public void CtrlShiftDelTakesTheTimeUnitsOfThePlayersUnits()
    {
        var arena = Armed();
        var (friend, lying) = (BattleAbortTests.Xcom(arena, 50, 12, 12), BattleAbortTests.Xcom(arena, 51, 6, 6));
        (friend.TimeUnits, lying.TimeUnits, lying.Status, arena.Alien.TimeUnits) = (30, 20, BattleUnitStatus.Unconscious, 40);
        using var play = new Playing(mods, arena);
        play.Key(TextEdit.KeyDelete, Ctrl);
        play.Key(TextEdit.KeyDelete, InputKeyModifiers.Shift);
        Assert.Equal((100, 30), (arena.Soldier.TimeUnits, friend.TimeUnits));
        play.Key(TextEdit.KeyDelete, Ctrl | InputKeyModifiers.Shift);
        play.Finish();
        Assert.Equal((0, 0, 20, 40, 0u), (arena.Soldier.TimeUnits, friend.TimeUnits, lying.TimeUnits, arena.Alien.TimeUnits, play.Screen.TimeUnits.Value));
    }

    // ---- the host's side of the commands ----

    private static CampaignCommandResult Send(Arena arena, ICampaignCommand command) => arena.Campaign.Execute(command);

    private static string Code(CampaignCommandResult result) => Assert.IsType<CampaignActionBlocked>(Assert.Single(result.Events)).Code;

    [Fact]
    public void TheCommandsNeedAUnitOfTheSideOnTurnAndAValueThatExists()
    {
        var arena = Armed();
        var id = arena.Soldier.Id;
        arena.Battle.TogglePersonalLighting();
        foreach (var command in new Func<int, ICampaignCommand>[]
        {
            static unit => new SetPersonalLight(unit, false), static unit => new KeepMapVision(unit, true, 0), static unit => new MarkUnit(unit, At(10, 10)), static unit => new ClearAllTimeUnits(unit),
        })
        {
            foreach (var other in new[] { arena.Alien.Id, 9999, -1 }) Assert.Equal("battle.selection-unit-unknown", Code(Send(arena, command(other))));
            arena.Battle.Side = BattleFaction.Hostile;
            foreach (var any in new[] { arena.Alien.Id, id }) Assert.IsType<CampaignActionBlocked>(Assert.Single(Send(arena, command(any)).Events));
            arena.Battle.Side = BattleFaction.Player;
        }
        foreach (var brightness in new[] { -1, 3, int.MaxValue }) Assert.Equal("battle.selection-vision-unknown", Code(Send(arena, new KeepMapVision(id, true, brightness))));
        foreach (var at in new[] { At(-1, 0), At(0, 999), At(0, 0, 99), At(3, 3), At(15, 10) }) Assert.Equal("battle.selection-unit-unknown", Code(Send(arena, new MarkUnit(id, at))));
        Assert.Equal((true, false, 100, 0), (arena.Battle.Field.PersonalLighting, arena.Battle.ToggleNightVision, arena.Soldier.TimeUnits, arena.Soldier.CustomMarker));

        // A light that is as asked for is no change, nor are the vision's values once they are kept.
        var revision = arena.Battle.Revision;
        Assert.Empty(Send(arena, new SetPersonalLight(id, true)).Events);
        Assert.Empty(Send(arena, new KeepMapVision(id, false, 2)).Events);
        Assert.Equal(revision, arena.Battle.Revision);
        Assert.Equal(new UnitMarked(id, 1), Assert.Single(Send(arena, new MarkUnit(id, At(10, 10))).Events));
        // One that is out is no sender's hindrance, but takes no marker.
        arena.Soldier.Status = BattleUnitStatus.Unconscious;
        Assert.Equal("battle.selection-unit-unknown", Code(Send(arena, new MarkUnit(id, At(10, 10)))));
        Assert.Equal([new PersonalLightToggled(false)], Send(arena, new SetPersonalLight(id, false)).Events.OfType<PersonalLightToggled>());
    }

    [Fact]
    public void OnlyTheSendersUnitsGiveUpTheirTimeUnits()
    {
        var arena = Armed();
        arena.Battle.AddUnit(new BattleUnit(912, BattleFaction.Player, BattleController.Human(1)) { Stats = arena.Soldier.Stats, Health = 10, TimeUnits = 33, ArmorId = arena.Soldier.ArmorId });
        Assert.Equal([new TimeUnitsCleared(912)], Send(arena, new ClearAllTimeUnits(912)).Events.OfType<TimeUnitsCleared>());
        Assert.Equal((100, 0), (arena.Soldier.TimeUnits, arena.Battle.UnitById(912)!.TimeUnits));
    }

    /// <summary>Tile::getOverlappingUnit: over a tile without a floor the unit below that is taller than a level's 24 voxels.</summary>
    [Fact]
    public void AMarkerIsGivenToTheUnitWhoseTopReachesIntoTheTile()
    {
        foreach (var (height, marker) in new[] { (30, 1), (22, 0) })
        {
            var arena = Flat(soldierHeight: height);
            Send(arena, new MarkUnit(arena.Soldier.Id, At(10, 10, 1)));
            Assert.Equal(marker, arena.Soldier.CustomMarker);
        }
    }

    [Fact]
    public void AnEnvironmentCanKeepTheNightVisionOff()
    {
        foreach (var ignored in new[] { true, false })
        {
            var arena = Duel(more: rules => BattleTestSupport.Replaced(rules, "    armorTransformations: {ARMOR: SUIT}\n", $"    armorTransformations: {{ARMOR: SUIT}}\n    ignoreAutoNightVisionUserSetting: {(ignored ? "true" : "false")}\n"));
            (arena.Battle.EnviroEffectsId, arena.Battle.GlobalShade) = ("ENV_SUIT", 9);
            using var play = new Playing(mods, arena, With(("oxceAutoNightVisionThreshold", "8")));
            Assert.Equal(!ignored, play.Screen.Map.Vision.NightVision);
        }
    }

    /// <summary>handle's Ctrl and Home: _paletteResetRequested and init.</summary>
    [Fact]
    public void CtrlHomeGivesTheBattleTheGamesOwnColours()
    {
        using var play = new Playing(mods, Armed());
        var (context, screen) = (play.Context.Layer, play.Screen);
        var own = context.Content.GetPalette("PAL_BATTLESCAPE").Colors;
        context.ChangedPalettes = new Dictionary<string, System.Collections.Immutable.ImmutableArray<Oxce.Core.Graphics.Rgba32>> { ["PAL_BATTLESCAPE"] = context.Content.GetPalette("PAL_GEOSCAPE").Colors };
        screen.SetPaletteByDepth(0);
        Assert.NotEqual(own[5], screen.Palette[5]);
        play.Move(screen.KneelButton.X + 3, screen.KneelButton.Y + 3);
        Assert.NotEqual("", screen.Tooltip.Content);
        play.Key(TextEdit.KeyHome, Ctrl);
        Assert.Empty(context.ChangedPalettes);
        Assert.Equal((own[5], ""), (screen.Palette[5], screen.Tooltip.Content));
        Assert.All(screen.Surfaces, surface => Assert.Same(screen.Palette, surface.Palette));
    }

    // ---- what the host answers for the buttons ----

    [Fact]
    public void TheListsOfTheUnitsThatNeedHelpAreTheReferences()
    {
        // Whoever wears the aliens' armor loses health.
        var arena = Duel(alienExtra: "    recovery: {health: {flatOne: -1}}\n");
        BattleUnit Friend(int id, int x, int stun = 0, int fire = 0, int wounds = 0, bool silent = false)
        {
            var unit = BattleAbortTests.Xcom(arena, id, x, 4);
            (unit.Health, unit.StunLevel, unit.Fire, unit.DisableIndicators) = (40, stun, fire, silent);
            unit.FatalWounds[2] = wounds;
            return unit;
        }
        Friend(50, 1, fire: 2);
        Friend(51, 2, wounds: 1);
        Friend(52, 3, stun: 30);
        Friend(53, 4, stun: 29);
        var lying = Friend(54, 5, stun: 200, wounds: 1);
        lying.Status = BattleUnitStatus.Unconscious;
        Friend(55, 6, stun: 40, fire: 1, wounds: 1, silent: true);
        var dead = Friend(56, 7, wounds: 1);
        dead.Status = BattleUnitStatus.Dead;
        // Another that lies loses none, and one that does is an alien.
        var safe = new BattleUnit(58, BattleFaction.Player, BattleController.Human(0)) { Stats = arena.Soldier.Stats, Health = 40, ArmorId = arena.Soldier.ArmorId, Status = BattleUnitStatus.Unconscious };
        arena.Battle.AddUnit(safe);
        arena.Battle.AddUnit(new BattleUnit(1_000_059, BattleFaction.Hostile, BattleController.Ai) { Stats = arena.Soldier.Stats, Health = 40, ArmorId = arena.Alien.ArmorId, Status = BattleUnitStatus.Unconscious });
        // An alien under control is wounded like one of the side's own; a soldier under theirs is not.
        var turned = Friend(57, 8, stun: 40, wounds: 1);
        turned.Faction = BattleFaction.Hostile;
        Watch(arena, arena.Soldier);
        var info = arena.Battle.UnitInfo(BattleViewer.LocalPlayer, arena.Soldier.Id)!;
        Assert.Equal((1, arena.Alien.Id), (info.DirectlyVisibleCount, info.VisibleUnitIds[0]));
        Assert.Equal([51, 54], info.WoundedUnitIds);
        Assert.Equal([50, 51, 54], info.WoundedOrBurningUnitIds);
        Assert.Equal([54, 52], info.PassingOutUnitIds);
        Watch(arena);
        Assert.Equal(0, arena.Battle.UnitInfo(BattleViewer.LocalPlayer, arena.Soldier.Id)!.DirectlyVisibleCount);
    }
}
