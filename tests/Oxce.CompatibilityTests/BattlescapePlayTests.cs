using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.FixtureSupport;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>The battle played on <see cref="BattlescapeState"/> (Phase 8 branch 3 S17): clicks, buttons and keys through the application, a session and the rules. What is expected is the reference's <c>BattlescapeState.cpp</c>, <c>BattlescapeGame.cpp</c> and <c>ActionMenuState.cpp</c>.</summary>
public sealed partial class BattlescapePlayTests(BattleScreenMods mods) : IClassFixture<BattleScreenMods>
{
    private const string Rifle = "costAimed: {time: 30}\ncostSnap: {time: 20}\ncostAuto: {time: 40}\naccuracyAimed: 100\naccuracySnap: 100\naccuracyAuto: 100";
    private const byte Middle = 2, Right = 3;

    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_ACCURACY_SHORT"] = "ACC {0}",
        ["STR_TIME_UNITS_SHORT"] = "TU {0}",
        ["STR_MANA_SHORT"] = "MANA {0}",
        ["STR_TEST_FLASH"] = "ORDER {0} OF {1}",
        ["STR_TEST_COLD"] = "It is cold\nand dark",
    };

    private sealed class Playing : IDisposable
    {
        public Playing(BattleScreenMods mods, Arena arena, UserOptions? options = null, CampaignSession? existing = null, Func<ICampaignCommand, CampaignCommandResult?>? answer = null, bool select = true,
            OthersPlayPress press = OthersPlayPress.Skip, string changes = "")
        {
            Arena = arena;
            var session = existing ?? new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero);
            session.UseCampaign(arena.Campaign);
            Handle = session.Attach(PlayerId.Local);
            var ui = CampaignUiSession.ForCampaign(Handle, Handle, Handle);
            Target = new(ui.Commands, answer);
            var content = mods.With(arena.Campaign, changes, []);
            // Most tests press to get to the end of what others do.
            options = (options ?? UserOptions.Defaults).With(UserOptionCatalog.OthersPlayPressId, $"{(int)press}");
            var layer = ScreenHarness.BattleLayer(Strings, () => Now, content.Presentation, options: options);
            layer.Diagnostics = Reported;
            Context = new BattleUiContext(answer is null ? ui.Commands : Target, ui.Battle!, layer) { Feed = new BattleSessionFeed(Handle), Content = content.Screen };
            Context.AutosaveRequested = () => Saves.Add(Top);
            Context.Menu = (menu, state) => Menus.Add((menu, state));
            Assert.True(Context.Open());
            Context.Screens.Cycle();
            Screen = Assert.IsType<BattlescapeState>(Top);
            Move(100, 60);
            if (select) Assert.Equal(arena.Soldier.Id, Screen.Map.Model.Screen.SelectedUnitId);
        }

        public Arena Arena { get; }
        public SessionHandle Handle { get; }
        public Intercepting Target { get; }
        public BattleUiContext Context { get; }
        public BattlescapeState Screen { get; }
        public long Now { get; set; } = 1000;

        /// <summary>Whether what a release or a key opens thinks before its first init, as in the game; most tests count the steps without it.</summary>
        public bool ThinksAfterInput { get; set; }
        public List<object?> Saves { get; } = [];
        public List<(CampaignMenu Menu, BattleMenuState State)> Menus { get; } = [];
        public object? Top => Context.Screens.Top;
        public BattleViewModel Commands => Context.Model;
        public Cursor Cursor => Context.Layer.Screens!.Cursor;

        public int Selected => Screen.Map.Model.Screen.SelectedUnitId;

        /// <summary>The warning that is on the panel, or "".</summary>
        public string Warning => Screen.Warning.Visible ? Screen.Warning.Content : "";

        public void Tick(int steps = 1)
        {
            for (var step = 0; step < steps; step++)
            {
                Now += 16;
                Context.Screens.Tick(TimeSpan.FromMilliseconds(16));
            }
        }

        /// <summary>All that is shown of the last command.</summary>
        public void Finish()
        {
            for (var guard = 0; guard < 500 && Screen.IsPlaying && ReferenceEquals(Top, Screen); guard++) Tick();
            Tick();
        }

        public void Move(int x, int y)
        {
            var press = ScreenHarness.LayerPress(Context.Layer, x, y);
            Context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, press.X, press.Y, 1, 1, 0));
        }

        public void Down(int x, int y, byte button = 1)
        {
            Move(x, y);
            Context.Screens.HandleInput(ScreenHarness.LayerPress(Context.Layer, x, y) with { PointerButton = button });
        }

        public void Click(int x, int y, byte button = 1)
        {
            Down(x, y, button);
            Up(x, y, button);
        }

        public void Up(int x, int y, byte button = 1) =>
            Context.Screens.HandleInput(ScreenHarness.LayerPress(Context.Layer, x, y) with { Kind = GameInputEventKind.PointerReleased, PointerButton = button, PointerButtons = 0 }, ThinksAfterInput);

        public void Click(Surface surface, byte button = 1) => Click(surface.X + surface.Width / 2, surface.Y + surface.Height / 2, button);

        public void Key(string option, InputKeyModifiers modifiers = InputKeyModifiers.None)
        {
            var code = Context.Layer.Keys[option];
            Assert.NotEqual(0, code);
            Key(unchecked((uint)code), modifiers);
        }

        public void Key(uint key, InputKeyModifiers modifiers = InputKeyModifiers.None) => Context.Screens.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, modifiers), ThinksAfterInput);

        /// <summary>The place of a tile of the level shown on the screen.</summary>
        public (int X, int Y) PlaceOf(int x, int y)
        {
            for (var down = 6; down < Screen.Icons.Y - 6; down += 2)
                for (var across = 6; across < Screen.Map.Width - 6; across += 2)
                    if (Screen.Map.Camera.ConvertScreenToMap(across, down + 10) == (x, y)) return (across, down);
            throw new InvalidOperationException($"The tile {x}, {y} is not on the screen.");
        }

        public void ClickTile(int x, int y, byte button = 1)
        {
            var (across, down) = PlaceOf(x, y);
            Click(across, down, button);
        }

        /// <summary>Walks to a tile that the screen does not show.</summary>
        public void ClickTileUnseen(BattlePosition at)
        {
            var camera = Screen.Map.Camera;
            var offset = camera.MapOffset;
            camera.CenterOnPosition(at);
            var (across, down) = PlaceOf(at.X, at.Y);
            Move(across, down);
            Context.Screens.HandleInput(ScreenHarness.LayerPress(Context.Layer, across, down) with { PointerButton = 1 });
            Context.Screens.HandleInput(ScreenHarness.LayerPress(Context.Layer, across, down) with { Kind = GameInputEventKind.PointerReleased, PointerButton = 1, PointerButtons = 0 });
            camera.MapOffset = offset;
        }

        /// <summary>Opens the right hand's menu and chooses a line by its description.</summary>
        public void Pick(string description)
        {
            Click(Screen.RightHand.Picture);
            Click(Assert.Single(Assert.IsType<ActionMenuState>(Top).Items, item => item.Description.Content == description));
        }

        public void Hear(params ICampaignEvent[] events)
        {
            ReportsNothing = false;
            Context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, events));
            Tick();
        }

        /// <summary>What the screen reported for the log: nothing, as the model is the host's view at every start of a turn, unless the test tells the screen of events that no host raised.</summary>
        public DiagnosticCollector Reported { get; } = new();

        public bool ReportsNothing { get; set; } = true;

        public void Dispose()
        {
            Handle.Dispose();
            if (ReportsNothing) Assert.Empty(Reported.Snapshot().Select(static report => report.Message));
        }
    }

    private sealed class Intercepting(ICampaignCommandTarget inner, Func<ICampaignCommand, CampaignCommandResult?>? answer) : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) => answer?.Invoke(command) ?? inner.Execute(command);
    }

    private static Arena Armed(string gun = Rifle, string global = "")
    {
        var arena = Duel(gun: gun, global: global);
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 100, Stamina = 100, Firing = 100 };
        (arena.Soldier.TimeUnits, arena.Soldier.Energy) = (100, 100);
        return arena;
    }

    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    // ---- the map ----

    [Fact]
    public void TheBattleOpensOnTheSelectedUnitAndAClickWalksItStepByStepWithoutTheCursor()
    {
        using var play = new Playing(mods, Armed());
        var (map, soldier) = (play.Screen.Map, play.Arena.Soldier);
        Assert.Equal((At(10, 10), CursorType.Normal, 1, true), (map.Camera.CenterPosition, map.CursorType, map.CursorSize, play.Cursor.Visible));
        play.ClickTile(13, 10);
        // The host has walked a step; the screen begins to show it and takes no click yet.
        Assert.Equal(At(11, 10), soldier.Position);
        Assert.Equal(At(10, 10), map.Model.Units[soldier.Id].Position);
        Assert.Equal((true, CursorType.None, false), (play.Screen.IsPlaying, map.CursorType, play.Cursor.Visible));
        play.Tick(12);
        Assert.Equal((At(11, 10), At(11, 10)), (map.Model.Units[soldier.Id].Position, soldier.Position));
        play.Finish();
        Assert.Equal((At(13, 10), false, CursorType.Normal, true), (map.Model.Units[soldier.Id].Position, play.Screen.IsPlaying, map.CursorType, play.Cursor.Visible));
        // A walk leaves the camera, and so does a click on the unit itself.
        Assert.Equal(At(10, 10), map.Camera.CenterPosition);
        Assert.Equal((uint)soldier.TimeUnits, play.Screen.TimeUnits.Value);
    }

    [Fact]
    public void APressWhileTheUnitsOwnWalkIsShownDoesNothing()
    {
        using var play = new Playing(mods, Armed());
        var soldier = play.Arena.Soldier;
        play.ClickTile(14, 10);
        Assert.True(play.Screen.IsPlaying);
        play.Key("keyBattleKneel");
        Assert.True(play.Screen.IsPlaying);
        play.Finish();
        Assert.Equal((At(14, 10), false), (play.Screen.Map.Model.Units[soldier.Id].Position, soldier.Kneeled));
        play.Key("keyBattleKneel");
        Assert.True(soldier.Kneeled);
    }

    [Fact]
    public void TheRightButtonTurnsAndTheMiddleOneShowsWhatAUnitHolds()
    {
        using var play = new Playing(mods, Armed());
        play.ClickTile(10, 13, Right);
        play.Finish();
        Assert.Equal((4, At(10, 10)), (play.Arena.Soldier.Direction, play.Arena.Soldier.Position));
        play.ClickTile(10, 13, Middle);
        Assert.Equal(("", play.Screen), (play.Warning, play.Top));
        foreach (var (x, unit) in new[] { (15, play.Arena.Alien), (10, play.Arena.Soldier) })
        {
            play.ClickTile(x, 10, Middle);
            Assert.Equal(unit.Id, Assert.IsType<AlienInventoryState>(play.Top).Items.View!.UnitId);
            play.Key("keyCancel");
            Assert.Same(play.Screen, play.Top);
        }
    }

    [Fact]
    public void AClickOnAFriendSelectsItWithoutTheCameraAndOneOnAnEnemyDoesNothing()
    {
        var arena = Armed();
        var friend = BattleAbortTests.Xcom(arena, 50, 12, 12);
        using var play = new Playing(mods, arena);
        play.ClickTile(15, 10);
        Assert.Equal((arena.Soldier.Id, At(10, 10)), (play.Selected, arena.Soldier.Position));
        play.ClickTile(12, 12);
        Assert.Equal((friend.Id, At(10, 10)), (play.Selected, play.Screen.Map.Camera.CenterPosition));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnActionThatTheUnitCannotPayWarnsAsTheReference(bool whileWalking)
    {
        using var play = new Playing(mods, Armed());
        var soldier = play.Arena.Soldier;
        soldier.TimeUnits = whileWalking ? 5 : 1;
        play.ClickTile(14, 10);
        play.Finish();
        Assert.Equal(At(whileWalking ? 11 : 10, 10), soldier.Position);
        Assert.Equal("STR_NOT_ENOUGH_TIME_UNITS", play.Warning);
    }

    [Fact]
    public void TheReserveWarnsOfWhatItIsKeptFor()
    {
        using var play = new Playing(mods, Armed());
        play.Click(play.Screen.ReserveSnapButton);
        Assert.Equal((int)BattleActionType.SnapShot, play.Arena.Battle.TimeUnitsReserved);
        play.Arena.Soldier.TimeUnits = 26;
        play.ClickTile(14, 10);
        play.Finish();
        Assert.Equal((At(11, 10), "STR_TIME_UNITS_RESERVED_FOR_SNAP_SHOT"), (play.Arena.Soldier.Position, play.Warning));
    }

    // ---- the buttons and keys ----

    [Fact]
    public void TheUnitButtonsSelectAndCenterAndShiftKeepsTheCamera()
    {
        var arena = Armed();
        BattleAbortTests.Xcom(arena, 50, 14, 14);
        BattleAbortTests.Xcom(arena, 51, 6, 6);
        using var play = new Playing(mods, arena, UserOptions.Defaults.With("oxceThumbButtons", "true"));
        var (first, camera) = (arena.Soldier.Id, play.Screen.Map.Camera);
        play.Click(play.Screen.NextUnitButton);
        Assert.Equal((50, At(14, 14)), (play.Selected, camera.CenterPosition));
        play.Click(play.Screen.NextUnitButton, Right);
        Assert.Equal((first, At(10, 10)), (play.Selected, camera.CenterPosition));
        play.Key("keyBattleNextUnit", InputKeyModifiers.Shift);
        Assert.Equal((50, At(10, 10)), (play.Selected, camera.CenterPosition));
        play.Click(play.Screen.CenterButton);
        Assert.Equal(At(14, 14), camera.CenterPosition);
        // The thumb buttons: the host's 4 and 5 are SDL 1.2's 6 and 7.
        play.Down(100, 60, 5);
        Assert.Equal(first, play.Selected);
        play.Down(100, 60, 4);
        Assert.Equal(50, play.Selected);
        play.Context.Layer.Ui.ThumbButtons = false;
        play.Down(100, 60, 4);
        Assert.Equal(50, play.Selected);
        // Next and stop leaves the unit out of the round; the right button takes that back.
        play.Click(play.Screen.NextStopButton);
        Assert.Equal(51, play.Selected);
        play.Click(play.Screen.NextStopButton, Right);
        Assert.Equal(50, play.Selected);
    }

    /// <summary>btnNextStopRClick does all that it does inside its check of the undo unit. With none, or one that is out, the click is only the map's below the button (cancelCurrentAction), which takes one thing back.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GoingBackToNoUnitTakesBackOnlyWhatARightClickDoes(bool fallen)
    {
        var arena = Armed();
        if (fallen)
        {
            var other = BattleAbortTests.Xcom(arena, 50, 14, 14);
            (arena.Battle.UndoUnitId, other.Status) = (other.Id, BattleUnitStatus.Dead);
            Assert.Null(arena.Battle.SelectionView(BattleViewer.LocalPlayer).UndoUnitId);
        }
        using var play = new Playing(mods, arena, UserOptions.Defaults.With("battleConfirmFireMode", "true"));
        var camera = play.Screen.Map.Camera;
        camera.MapOffset = camera.MapOffset with { X = camera.MapOffset.X + 9 };
        var away = camera.MapOffset;
        play.Pick("STR_SNAP_SHOT");
        play.ClickTile(15, 10);
        Assert.Single(play.Commands.Waypoints);
        play.Click(play.Screen.NextStopButton, Right);
        Assert.Equal((0, true), (play.Commands.Waypoints.Count, play.Commands.Aiming is not null));
        play.Click(play.Screen.NextStopButton, Right);
        Assert.Equal((away, null, arena.Soldier.Id), (camera.MapOffset, play.Commands.Aiming, play.Selected));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheNextStopButtonsClicksAreSwappedByTheOption(bool swapped)
    {
        var sent = new List<ICampaignCommand>();
        using var play = new Playing(mods, Armed(), UserOptions.Defaults.With("oxceSwapDontReselectActions", swapped ? "true" : "false"), answer: command =>
        {
            sent.Add(command);
            return null;
        });
        void Skips(Action act, bool byDistance)
        {
            Assert.True(play.Arena.Campaign.Execute(new SelectUnit(play.Arena.Soldier.Id)).Events.Count != 0);
            play.Commands.FollowSelection(play.Arena.Soldier.Id);
            sent.Clear();
            act();
            Assert.Equal(byDistance, Assert.Single(sent.OfType<SkipUnit>()).ByDistance);
        }

        Skips(() => play.Click(play.Screen.NextStopButton), swapped);
        Skips(() => play.Click(play.Screen.NextStopButton, Middle), !swapped);
        Skips(() => play.Key("keyBattleDeselectUnit"), swapped);
    }

    [Fact]
    public void ThePanelsButtonsAndTheirKeysReachTheHost()
    {
        using var play = new Playing(mods, Armed());
        var (screen, battle, soldier) = (play.Screen, play.Arena.Battle, play.Arena.Soldier);
        play.Click(screen.KneelButton);
        play.Finish();
        Assert.True(soldier.Kneeled);
        play.Click(screen.ReserveAutoButton);
        Assert.Equal(((int)BattleActionType.AutoShot, true, false), (battle.TimeUnitsReserved, screen.ReserveAutoButton.Inverted, screen.ReserveNoneButton.Inverted));
        play.Key("keyBattleReserveNone");
        Assert.Equal(((int)BattleActionType.None, false, true), (battle.TimeUnitsReserved, screen.ReserveAutoButton.Inverted, screen.ReserveNoneButton.Inverted));
        play.Click(screen.ReserveAimedButton);
        Assert.Equal((int)BattleActionType.AimedShot, battle.TimeUnitsReserved);
        play.Click(screen.ReserveKneelButton);
        Assert.True(battle.KneelReserved);
        // The time units go by the right button or the key alone.
        play.Click(screen.ZeroTimeUnitsButton);
        Assert.True(soldier.TimeUnits > 0);
        play.Click(screen.ZeroTimeUnitsButton, Right);
        play.Tick();
        Assert.Equal((0, 0u), (soldier.TimeUnits, screen.TimeUnits.Value));

        play.Click(screen.MapUpButton);
        Assert.Equal(1, screen.Map.Camera.ViewLevel);
        play.Key("keyBattleLevelDown");
        Assert.Equal(0, screen.Map.Camera.ViewLevel);
        play.Click(screen.LayersButton);
        Assert.Equal((true, (uint)battle.Map.Height), (screen.Map.Camera.ShowAllLayers, screen.LayerNumber.Value));
        play.Click(screen.LayersButton);
        Assert.Equal((false, 1u), (screen.Map.Camera.ShowAllLayers, screen.LayerNumber.Value));

        play.Click(screen.MinimapButton);
        Assert.IsType<MiniMapState>(play.Top);
        // The key that opens it closes it.
        play.Key("keyBattleMap");
        Assert.Same(screen, play.Top);
        play.Key("keyBattleMap");
        Assert.IsType<MiniMapState>(play.Top);
        play.Key("keyCancel");
        Assert.Same(screen, play.Top);
        play.Click(screen.StatsButton);
        Assert.IsType<UnitInfoState>(play.Top);
        play.Key("keyCancel");
        Assert.Same(screen, play.Top);
        play.Key('b', InputKeyModifiers.Control);
        Assert.IsType<BriefingState>(play.Top);
        play.Key("keyCancel");
        Assert.Same(screen, play.Top);
        play.Key("keyGeoUfopedia");
        Assert.Equal(BattleViewModel.UfopaediaCode, play.Warning);
        play.Click(screen.OptionsButton);
        play.Key("keyQuickSave");
        Assert.Equal([(CampaignMenu.Pause, new BattleMenuState(0, true, false)), (CampaignMenu.QuickSave, new BattleMenuState(0, true, false))], play.Menus);
        // A key with Ctrl is no key of a button.
        play.Key("keyBattleInventory", InputKeyModifiers.Control);
        Assert.Same(screen, play.Top);
        play.Key("keyBattleInventory");
        Assert.IsType<InventoryState>(play.Top);
    }

    // ---- the action menu ----

    [Fact]
    public void TheHandsMenuHasALineForEachActionFromThePanelUp()
    {
        using var play = new Playing(mods, Armed());
        play.Click(play.Screen.RightHand.Picture);
        var menu = Assert.IsType<ActionMenuState>(play.Top);
        Assert.False(menu.IsScreen);
        Assert.Equal(["STR_THROW", "STR_AUTO_SHOT", "STR_SNAP_SHOT", "STR_AIMED_SHOT"], menu.Items.Select(static item => item.Description.Content));
        var shown = play.Context.Queries.QueryAimMenu(play.Arena.Soldier.Id, play.Commands.SelectedUnit!.RightHand!.Value.ItemId)!.Items;
        Assert.Equal(shown.Select(static item => $"ACC {item.Accuracy}%"), menu.Items.Select(static item => item.Accuracy.Content));
        Assert.Equal(shown.Select(static item => $"TU {item.TimeUnits}"), menu.Items.Select(static item => item.Cost.Content));
        // ActionMenuItem's 272x40 at x + 24 and y - 40 for each line, y 16 below the panel's top.
        Assert.Equal((play.Screen.Icons.X + 24, play.Screen.Icons.Y + 16, 272, 40), (menu.Items[0].X, menu.Items[0].Y, menu.Items[0].Width, menu.Items[0].Height));
        Assert.Equal(menu.Items[0].Y - 120, menu.Items[3].Y);
        // Every line is drawn before the pointer comes near it (ActionMenuItem::setAction).
        Assert.All(menu.Items, static item =>
        {
            item.Blit(new IndexedSurface(item.X + item.Width, item.Y + item.Height));
            Assert.True(item.Buffer!.Pixels.ToArray().Count(static pixel => pixel != 0) > item.Width * item.Height / 2);
        });
        Assert.Equal(BattlePanelFixture.MenuFill, menu.Items[1].FillColor);
        play.Move(menu.Items[1].X + 20, menu.Items[1].Y + 20);
        Assert.Equal(BattlePanelFixture.MenuFill - 3, menu.Items[1].FillColor);
        play.Move(menu.Items[2].X + 20, menu.Items[2].Y + 20);
        Assert.Equal((BattlePanelFixture.MenuFill, BattlePanelFixture.MenuFill - 3), (menu.Items[1].FillColor, menu.Items[2].FillColor));
        // The menu is over the battle: its keys do not reach it. The right button closes, as Escape and the hands' keys.
        play.Key("keyBattleKneel");
        Assert.False(play.Arena.Soldier.Kneeled);
        play.Down(5, 5, Right);
        Assert.Same(play.Screen, play.Top);
        foreach (var key in new[] { "keyCancel", "keyBattleUseLeftHand", "keyBattleUseRightHand" })
        {
            play.Key("keyBattleUseRightHand");
            Assert.IsType<ActionMenuState>(play.Top);
            play.Key(key);
            Assert.Same(play.Screen, play.Top);
            Assert.Null(play.Commands.Menu);
        }
    }

    [Theory]
    [InlineData("keyBattleActionItem1", BattleAimKind.AimedShot, CursorType.Aim)]
    [InlineData("keyBattleActionItem2", BattleAimKind.SnapShot, CursorType.Aim)]
    [InlineData("keyBattleActionItem3", BattleAimKind.AutoShot, CursorType.Aim)]
    [InlineData("keyBattleActionItem5", BattleAimKind.Throw, CursorType.Throw)]
    public void AMenusKeyAimsTheActionAndTheRightButtonEndsTheAim(string key, BattleAimKind kind, CursorType cursor)
    {
        using var play = new Playing(mods, Armed());
        play.Key("keyBattleUseRightHand");
        play.Key(key);
        Assert.Same(play.Screen, play.Top);
        Assert.Equal((kind, cursor, (BattleAimKind?)kind), (play.Commands.Aiming!.Value.Kind, play.Screen.Map.CursorType, play.Screen.Map.Aim?.Kind));
        play.ClickTile(12, 13, Right);
        Assert.Equal((CursorType.Normal, (BattleCursorAim?)null, 2), (play.Screen.Map.CursorType, play.Screen.Map.Aim, play.Arena.Soldier.Direction));
        // The hand's button ends an aim too, and opens no menu then.
        play.Key("keyBattleUseRightHand");
        play.Key(key);
        play.Click(play.Screen.RightHand.Picture);
        Assert.Same(play.Screen, play.Top);
        Assert.Null(play.Commands.Aiming);
    }

    [Fact]
    public void AShotStaysAimedAndARefusedOneSaysWhy()
    {
        using var play = new Playing(mods, Armed());
        play.Pick("STR_SNAP_SHOT");
        play.ClickTile(15, 10);
        Assert.Equal(80, play.Arena.Soldier.TimeUnits);
        play.Finish();
        Assert.Equal((CursorType.Aim, BattleAimKind.SnapShot), (play.Screen.Map.CursorType, play.Commands.Aiming!.Value.Kind));
        play.Arena.Soldier.TimeUnits = 5;
        play.ClickTile(15, 10);
        Assert.Equal((5, "STR_NOT_ENOUGH_TIME_UNITS"), (play.Arena.Soldier.TimeUnits, play.Warning));
    }

    [Fact]
    public void UnderInstantPrimeTheMenuPrimesAtOnceWithoutTheWindow()
    {
        var (arena, grenade) = BattleThrowingTests.Load();
        arena.Battle.Options = arena.Battle.Options with { InstantPrime = true };
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.RightHand.Picture);
        play.Key("keyBattleActionItem1");
        Assert.Same(play.Screen, play.Top);
        play.Finish();
        Assert.Equal((0, "STR_GRENADE_IS_ACTIVATED"), (grenade.FuseTimer, play.Warning));
    }

    [Fact]
    public void AGrenadeIsPrimedInItsWindowAndSaysSo()
    {
        var (arena, grenade) = BattleThrowingTests.Load();
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.RightHand.Picture);
        var menu = Assert.IsType<ActionMenuState>(play.Top);
        play.Key("keyBattleActionItem1");
        var window = Assert.IsType<PrimeGrenadeState>(play.Top);
        Assert.Equal(24, window.Buttons.Count);
        Assert.Equal((window.Buttons[0].X + 48, window.Buttons[0].Y + 25), (window.Buttons[10].X, window.Buttons[10].Y));
        // The right button closes this window alone.
        play.Down(5, 5, Right);
        Assert.Same(menu, play.Top);
        Assert.Equal(-1, grenade.FuseTimer);
        play.Key("keyBattleActionItem1");
        play.Click(((PrimeGrenadeState)play.Top!).Buttons[10]);
        Assert.Same(play.Screen, play.Top);
        play.Finish();
        Assert.Equal((10, "STR_GRENADE_IS_ACTIVATED"), (grenade.FuseTimer, play.Warning));
        play.Click(play.Screen.RightHand.Picture);
        play.Key("keyBattleActionItem2");
        play.Finish();
        Assert.Equal((-1, "STR_GRENADE_IS_DEACTIVATED"), (grenade.FuseTimer, play.Warning));
        // A number's key.
        play.Click(play.Screen.RightHand.Picture);
        play.Key("keyBattleActionItem1");
        play.Key('3');
        play.Finish();
        Assert.Equal(3, grenade.FuseTimer);
        // A throw that was done ends the aim.
        play.Pick("STR_THROW");
        Assert.Equal(CursorType.Throw, play.Screen.Map.CursorType);
        play.ClickTile(15, 10);
        play.Finish();
        Assert.Equal((null, CursorType.Normal), (grenade.OwnerUnitId, play.Screen.Map.CursorType));
    }

    [Fact]
    public void ALaunchTakesWaypointsAndItsButtonShowsWithTheFirst()
    {
        var (arena, _, clip) = BattleLaunchTests.Load();
        using var play = new Playing(mods, arena);
        play.Pick("STR_LAUNCH_MISSILE");
        Assert.Equal((CursorType.Waypoint, false), (play.Screen.Map.CursorType, play.Screen.LaunchButton.Visible));
        play.ClickTile(12, 10);
        play.ClickTile(14, 11);
        Assert.Equal([At(12, 10), At(14, 11)], play.Screen.Map.Waypoints);
        Assert.True(play.Screen.LaunchButton.Visible);
        play.ClickTile(14, 11, Right);
        Assert.Equal([At(12, 10)], play.Screen.Map.Waypoints);
        play.ClickTile(14, 11, Right);
        Assert.Equal((0, false, CursorType.Waypoint), (play.Screen.Map.Waypoints.Count, play.Screen.LaunchButton.Visible, play.Screen.Map.CursorType));
        play.ClickTile(13, 10);
        play.Click(play.Screen.LaunchButton);
        play.Finish();
        Assert.Equal((2, 0, false, CursorType.Normal), (clip.AmmoQuantity, play.Screen.Map.Waypoints.Count, play.Screen.LaunchButton.Visible, play.Screen.Map.CursorType));
    }

    [Theory]
    [InlineData(6, "    heal: 3\n    medikitTargetSelf: true\n", typeof(MedikitState))]
    [InlineData(7, "", typeof(ScannerState))]
    [InlineData(8, "", typeof(UnitInfoState))]
    public void AnItemsUseOpensItsScreen(int battleType, string more, Type screen)
    {
        var (arena, held) = BattleThrowingTests.Load(more: rules => BattleTestSupport.Replaced(rules, "- type: GRENADE\n    battleType: 4\n", $"- type: GRENADE\n    battleType: {battleType}\n    costUse: {{time: 10}}\n{more}"));
        held.HealQuantity = 3;
        using var play = new Playing(mods, arena);
        play.Click(play.Screen.RightHand.Picture);
        play.Key("keyBattleActionItem1");
        if (battleType == 8)
        {
            Assert.Equal(CursorType.Psi, play.Screen.Map.CursorType);
            play.ClickTile(15, 10);
        }
        Assert.IsType(screen, play.Top);
        Assert.True(play.Cursor.Visible);
        play.Key(27);
        Assert.Same(play.Screen, play.Top);
        play.Finish();
        // A medikit takes its time with each use of it.
        Assert.Equal((CursorType.Normal, battleType == 6 ? 100 : 90), (play.Screen.Map.CursorType, arena.Soldier.TimeUnits));
    }

    // ---- the turn ----

    private sealed class Walker(BattlePosition to) : IBattleAiDecider
    {
        public void Think(BattleState battle, BattleAiAction action)
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number == 1) (action.Type, action.Target) = (BattleActionType.Walk, to);
        }
    }

    private static Arena WithWalker()
    {
        var arena = Armed();
        // Nothing to answer the walk with.
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, Strength = 200 };
        (arena.Alien.TimeUnits, arena.Alien.Energy) = (60, 60);
        arena.Battle.AiDecider = new Walker(At(18, 10));
        return arena;
    }

    [Fact]
    public void TheEndOfTheTurnShowsEachSidesScreenAndWhatItsUnitsDid()
    {
        var arena = WithWalker();
        using var play = new Playing(mods, arena);
        var map = play.Screen.Map;
        map.Camera.CenterOnPosition(At(14, 10));
        play.Click(play.Screen.EndTurnButton);
        Assert.Equal((BattleFaction.Hostile, 1), (Assert.IsType<NextTurnState>(play.Top).Notice.Side, map.Model.Turn));
        Assert.Equal((At(15, 10), true), (map.Model.Units[arena.Alien.Id].Position, play.Cursor.Visible));
        play.Key(' ');
        for (var guard = 0; guard < 30 && map.Model.Units[arena.Alien.Id].Position == At(15, 10); guard++) play.Tick();
        Assert.Equal((At(16, 10), CursorType.None), (map.Model.Units[arena.Alien.Id].Position, map.CursorType));
        play.Finish();
        Assert.Equal(At(18, 10), map.Model.Units[arena.Alien.Id].Position);
        Assert.Equal((BattleFaction.Player, 2), (Assert.IsType<NextTurnState>(play.Top).Notice.Side, map.Model.Turn));
        play.Key(' ');
        play.Finish();
        // btnCenterClick, and the turn is the player's.
        Assert.Equal((At(10, 10), CursorType.Normal, true, arena.Soldier.Id), (map.Camera.CenterPosition, map.CursorType, play.Cursor.Visible, play.Selected));
        play.Key("keyBattleKneel");
        Assert.True(arena.Soldier.Kneeled);
    }

    /// <summary>ADR 0055, "The client model": an event that is missing costs a jump on the screen, not a wrong battle.</summary>
    [Fact]
    public void WhatNoEventToldIsTakenFromTheViewWhenThePlayersTurnHasOpenedAndGoesToTheLog()
    {
        var arena = WithWalker();
        using var play = new Playing(mods, arena) { ReportsNothing = false };
        var model = play.Screen.Map.Model;
        // As if the event that an item is gone were missing.
        model.Apply(new BattleItemsChanged(BattleFaction.Player, [model.Items.Values.First() with { ItemId = 999 }], []));
        EndTurn();
        Assert.Contains(999, model.Items.Keys);
        // The panics and what else the turn began with are shown first.
        play.Key(' ');
        play.Finish();
        Assert.DoesNotContain(999, model.Items.Keys);
        var report = Assert.Single(play.Reported.Snapshot());
        Assert.Equal((BattlescapeState.ModelDiffersCode, DiagnosticSeverity.Warning), (report.Code, report.Severity));
        Assert.Contains("in turn 2: no tiles, no units, 1 items (999).", report.Message, StringComparison.Ordinal);
        Assert.True(model.Take(BattlePresentationModel.From(play.Context.Queries)!).IsEmpty);
        // The next turn finds nothing.
        EndTurn();
        play.Key(' ');
        play.Finish();
        Assert.Equal((3, 1), (model.Turn, play.Reported.Snapshot().Count));

        void EndTurn()
        {
            play.Key("keyBattleEndTurn");
            play.Tick(2);
            Assert.Equal(BattleFaction.Hostile, Assert.IsType<NextTurnState>(play.Top).Notice.Side);
            play.Key(' ');
            play.Finish();
            Assert.Equal(BattleFaction.Player, Assert.IsType<NextTurnState>(play.Top).Notice.Side);
        }
    }

    [Fact]
    public void WhileTheHostThinksTheScreenStaysAndOnlyTheMenusOpen()
    {
        var arena = WithWalker();
        var scheduler = new ManualSessionScheduler();
        using var play = new Playing(mods, arena, existing: new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler });
        play.Key("keyBattleEndTurn");
        Assert.Same(play.Screen, play.Top);
        Assert.Equal((CursorType.None, 100u), (play.Screen.Map.CursorType, play.Screen.TimeUnits.Value));
        play.Tick(3);
        play.Key("keyBattleKneel");
        play.ClickTile(12, 10);
        play.Click(play.Screen.OptionsButton);
        play.Key("keyBattleOptions");
        Assert.Equal(Enumerable.Repeat((CampaignMenu.Pause, new BattleMenuState(0, true, true)), 2), play.Menus);
        Assert.Same(play.Screen, play.Top);
        while (scheduler.RunNext()) { }
        play.Tick(2);
        Assert.Equal(BattleFaction.Hostile, Assert.IsType<NextTurnState>(play.Top).Notice.Side);
        Assert.Equal((false, At(10, 10)), (arena.Soldier.Kneeled, arena.Soldier.Position));
    }

    [Fact]
    public void AnotherPlayersTurnIsShownWithItsInfoboxesAndNoSaveOfThisClients()
    {
        var arena = Armed();
        using var play = new Playing(mods, arena);
        play.Hear(new BattleSideChanged(3, BattleFaction.Player), new NextTurnScreenPushed(3, BattleFaction.Player), new UnitPanicked(arena.Alien.Id, false, false) { Position = At(20, 20) },
            new CampaignSaveRequested(CampaignSaveKind.BattleTurnOne, 3), new BugHuntModeActive());
        Assert.Equal(3, Assert.IsType<NextTurnState>(play.Top).Notice.Turn);
        play.Key(' ');
        play.Tick();
        Assert.Empty(play.Saves);
        Assert.IsType<InfoboxState>(play.Top);
        Assert.Equal(At(20, 20), play.Screen.Map.Camera.CenterPosition);
        Assert.Equal("", play.Screen.Debug.Content);
        play.Key(' ');
        play.Finish();
        Assert.Equal(("STR_BUG_HUNT_ACTIVATED", CursorType.Normal), (play.Screen.Debug.Content, play.Screen.Map.CursorType));
    }

    [Fact]
    public void ThisPlayersTurnAsksForTheSaveBeforeTheirScreen()
    {
        var arena = Armed();
        using var play = new Playing(mods, arena);
        play.Context.Feed!.OnEvents(new SessionEvents(PlayerId.Local, null, [new NextTurnScreenPushed(1, BattleFaction.Hostile), new NextTurnScreenPushed(2, BattleFaction.Player),
            new CampaignSaveRequested(CampaignSaveKind.BattleTurnOne, 2)]));
        play.Tick();
        Assert.IsType<NextTurnState>(play.Top);
        Assert.Empty(play.Saves);
        play.Key(' ');
        play.Tick();
        Assert.IsType<NextTurnState>(play.Top);
        Assert.Same(play.Screen, Assert.Single(play.Saves));
        // Once for each time it is asked.
        play.Key(' ');
        play.Finish();
        play.Hear(new NextTurnScreenPushed(3, BattleFaction.Player));
        Assert.IsType<NextTurnState>(play.Top);
        Assert.Single(play.Saves);
    }

    [Fact]
    public void FatalWoundsAskBeforeTheMissionEndsAndOnlyWhomTheyConcern()
    {
        using var play = new Playing(mods, Armed());
        play.Hear(new UnitKneeled(play.Arena.Alien.Id, true, 0), new EndMissionConfirmationAsked(2));
        play.Finish();
        Assert.Same(play.Screen, play.Top);
        play.Context.Feed!.OnEvents(new SessionEvents(PlayerId.Local, null, [new EndMissionConfirmationAsked(2)]));
        play.Tick();
        play.Click(Assert.IsType<ConfirmEndMissionState>(play.Top).Cancel);
        play.Tick(3);
        Assert.Same(play.Screen, play.Top);
        play.Context.Feed!.OnEvents(new SessionEvents(PlayerId.Local, null, [new EndMissionConfirmationAsked(2)]));
        play.Tick();
        play.Click(Assert.IsType<ConfirmEndMissionState>(play.Top).Ok);
        Assert.IsType<NextTurnState>(play.Top);
    }

    /// <summary>autoEndBattle after the player's own shot: requestEndTurn's window comes when the shot and the death have been shown.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FatalWoundsAskOnceTheShotThatEndsTheMissionHasBeenShown(bool ok)
    {
        var (arena, _, _) = BattleShootingTests.Load();
        arena.Battle.Options = arena.Battle.Options with { AutoEnd = true };
        arena.Alien.Health = 5;
        arena.Soldier.FatalWounds[0] = 2;
        var sent = new List<ICampaignCommand>();
        using var play = new Playing(mods, arena, answer: command =>
        {
            sent.Add(command);
            return null;
        });
        play.Pick("STR_SNAP_SHOT");
        play.ClickTile(15, 10);
        // The rules are through with it, and the screen still shows the shot.
        Assert.Equal(BattleUnitStatus.Dead, arena.Alien.Status);
        Assert.Contains(play.Commands.LastEvents, static raised => raised is EndMissionConfirmationAsked);
        play.Tick();
        Assert.Equal((play.Screen, true), (play.Top, play.Screen.IsPlaying));
        play.Finish();
        var window = Assert.IsType<ConfirmEndMissionState>(play.Top);
        Assert.False(play.Screen.IsPlaying);
        play.Click(ok ? window.Ok : window.Cancel);
        play.Tick(3);
        Assert.Equal(ok ? 1 : 0, sent.Count(static command => command is EndTurn));
        if (!ok) Assert.Equal((play.Screen, BattleFaction.Player, 1), (play.Top, arena.Battle.Side, arena.Battle.Turn));
    }

    // ---- the end ----

    [Fact]
    public void AnAbortedBattleEndsInTheDebriefingOnceTheHostTakesIt()
    {
        var refused = 1;
        using var play = new Playing(mods, BattleAbortTests.Areas(), answer: command => command is FinishBattle && refused-- > 0
            ? new CampaignCommandResult([new CampaignActionBlocked("later") { Code = "battle.later" }]) : null);
        play.Context.Layer.ChangedPalettes = new Dictionary<string, System.Collections.Immutable.ImmutableArray<Core.Graphics.Rgba32>> { ["PAL_GEOSCAPE"] = [] };
        play.Click(play.Screen.AbortButton);
        play.Click(Assert.IsType<AbortMissionState>(play.Top).Cancel);
        Assert.Same(play.Screen, play.Top);
        play.Key("keyBattleAbort");
        play.Click(Assert.IsType<AbortMissionState>(play.Top).Ok);
        play.Tick(5);
        // Refused once: the code is on the panel, nothing else can be done, and the next press tries again.
        Assert.Same(play.Screen, play.Top);
        Assert.Equal("battle.later", play.Warning);
        play.Key("keyBattleKneel");
        Assert.False(play.Arena.Soldier.Kneeled);
        play.Tick();
        Assert.IsType<DebriefingState>(play.Top);
        Assert.Empty(play.Context.Layer.ChangedPalettes);
        Assert.True(play.Cursor.Visible);
    }

    [Fact]
    public void ABattleThatAnotherPlayerFinishedGoesToItsDebriefing()
    {
        using var play = new Playing(mods, BattleAbortTests.Areas());
        Assert.NotEmpty(play.Arena.Campaign.Execute(new AbortMission(play.Arena.Soldier.Id)).Events);
        var finished = play.Arena.Campaign.Execute(new FinishBattle()).Events;
        play.Hear([.. finished]);
        Assert.IsType<DebriefingState>(play.Top);
    }

    // ---- the options ----

    [Fact]
    public void AnotherBaseResolutionFitsThePanelWhenTheScreenShowsAgain()
    {
        using var play = new Playing(mods, Armed());
        var (screen, layer) = (play.Screen, play.Context.Layer);
        play.Click(screen.RightHand.Picture);
        (layer.BaseWidth, layer.BaseHeight) = (640, 400);
        play.Key("keyCancel");
        Assert.Equal((640, 400, 160, 400 - screen.Icons.Height), (screen.Map.Width, screen.Map.Height, screen.Icons.X, screen.Icons.Y));
    }
}
