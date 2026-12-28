using Oxce.Core.Graphics;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Mods;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>Game::run's input as the app turns the host's events into actions (Phase 8 branch 1 S14, ADR 0051).</summary>
public sealed class ScreenInputTests
{
    private const uint KeyA = 'a';
    private const uint KeyG = 'g';
    private const uint KeyU = 'u';

    [Fact]
    public void TheKeyTableKeepsTheSharedCodesAndMovesTheRestToSdl3sScancodeCodes()
    {
        foreach (var shared in new[] { 0, 8, 9, 13, 27, 32, 'a', 'z', '0', 127 })
        {
            Assert.Equal(shared, LegacyKeyCodes.ToSdl3(shared));
            Assert.Equal(shared, LegacyKeyCodes.ToLegacy(shared));
        }
        Assert.Equal(0x40000062, LegacyKeyCodes.ToSdl3(256)); // KP0
        Assert.Equal(0x40000059, LegacyKeyCodes.ToSdl3(257)); // KP1
        Assert.Equal(0x40000052, LegacyKeyCodes.ToSdl3(273)); // UP
        Assert.Equal(0x4000004B, LegacyKeyCodes.ToSdl3(280)); // PAGEUP
        Assert.Equal(0x4000003A, LegacyKeyCodes.ToSdl3(282)); // F1
        Assert.Equal(0x40000045, LegacyKeyCodes.ToSdl3(293)); // F12
        Assert.Equal(0x40000068, LegacyKeyCodes.ToSdl3(294)); // F13
        Assert.Equal(0x40000048, LegacyKeyCodes.ToSdl3(19)); // PAUSE
        Assert.Equal(0x400000E0, LegacyKeyCodes.ToSdl3(306)); // LCTRL
        // SDL 1.2's Windows key was LSUPER: it is what a GUI key writes back, and LMETA reads as the same key.
        Assert.Equal(0x400000E3, LegacyKeyCodes.ToSdl3(310));
        Assert.Equal(311, LegacyKeyCodes.ToLegacy(0x400000E3));
        // Every other row against SDL 1.2's SDLKey and SDL3's scancode keys (SDLK_SCANCODE_MASK | scancode).
        foreach (var (legacy, scancode) in new[]
        {
            (12, 0x9C),
            (258, 0x5A),
            (259, 0x5B),
            (260, 0x5C),
            (261, 0x5D),
            (262, 0x5E),
            (263, 0x5F),
            (264, 0x60),
            (265, 0x61),
            (266, 0x63),
            (267, 0x54),
            (268, 0x55),
            (269, 0x56),
            (270, 0x57),
            (271, 0x58),
            (272, 0x67),
            (274, 0x51),
            (275, 0x4F),
            (276, 0x50),
            (277, 0x49),
            (278, 0x4A),
            (279, 0x4D),
            (281, 0x4E),
            (283, 0x3B),
            (284, 0x3C),
            (285, 0x3D),
            (286, 0x3E),
            (287, 0x3F),
            (288, 0x40),
            (289, 0x41),
            (290, 0x42),
            (291, 0x43),
            (292, 0x44),
            (295, 0x69),
            (296, 0x6A),
            (300, 0x53),
            (301, 0x39),
            (302, 0x47),
            (303, 0xE5),
            (304, 0xE1),
            (305, 0xE4),
            (307, 0xE6),
            (308, 0xE2),
            (309, 0xE7),
            (312, 0xE7),
            (313, 0x101),
            (314, 0x65),
            (315, 0x75),
            (316, 0x46),
            (317, 0x9A),
            (319, 0x76),
            (320, 0x66),
            (322, 0x7A),
        })
        {
            Assert.Equal(0x40000000 | scancode, LegacyKeyCodes.ToSdl3(legacy));
        }
        Assert.Null(LegacyKeyCodes.ToSdl3(160)); // WORLD_0
        Assert.Null(LegacyKeyCodes.ToSdl3(318)); // BREAK
        Assert.Null(LegacyKeyCodes.ToLegacy(0x40000200));
        for (var legacy = 256; legacy <= 322; legacy++)
        {
            if (LegacyKeyCodes.ToSdl3(legacy) is { } code && legacy is not (309 or 310)) Assert.Equal(legacy, LegacyKeyCodes.ToLegacy(code));
        }
    }

    [Fact]
    public void AKeyHasSdl12sName()
    {
        string[] special =
        [
            "[0]", "[1]", "[2]", "[3]", "[4]", "[5]", "[6]", "[7]", "[8]", "[9]", "[.]", "[/]", "[*]", "[-]", "[+]", "enter", "equals",
            "up", "down", "right", "left", "insert", "home", "end", "page up", "page down",
            "f1", "f2", "f3", "f4", "f5", "f6", "f7", "f8", "f9", "f10", "f11", "f12", "f13", "f14", "f15", "unknown key", "unknown key", "unknown key",
            "numlock", "caps lock", "scroll lock", "right shift", "left shift", "right ctrl", "left ctrl", "right alt", "left alt", "right meta", "left meta",
            "left super", "right super", "alt gr", "compose", "help", "print screen", "sys req", "break", "menu", "power", "euro", "undo", "unknown key",
        ];
        Assert.Equal(special, Enumerable.Range(256, special.Length).Select(LegacyKeyCodes.GetName));
        int[] codes = [8, 9, 12, 13, 19, 27, 32, 33, 36, 38, 57, 64, 91, 96, 97, 122, 127, 160, 255];
        int[] unnamed = [-1, 0, 1, 37, 65, 90, 123, 128, 159, 100000];
        Assert.Equal(["backspace", "tab", "clear", "return", "pause", "escape", "space", "!", "$", "&", "9", "@", "[", "`", "a", "z", "delete", "world 0", "world 95"],
            codes.Select(LegacyKeyCodes.GetName));
        Assert.All(unnamed, static code => Assert.Equal("unknown key", LegacyKeyCodes.GetName(code)));
    }

    [Fact]
    public void TheActionMapTranslatesEveryKeyOptionAndUnbindsACodeTheTableLacks()
    {
        var keys = KeyBindings.FromOptions(UserOptions.Defaults.With("keyCancel", "160"));
        Assert.Equal(13, keys["keyOk"]);
        Assert.Equal(0x40000045, keys["keyScreenshot"]);
        Assert.Equal(0, keys["keyCancel"]);
        Assert.Equal([("keyCancel", 160)], keys.Untranslated);
        Assert.Throws<ArgumentException>(() => keys["mousewheelSpeed"]);

        Assert.True(keys.Is(InterfaceAction.KeyboardKey(true, 13), "keyOk"));
        Assert.True(keys.Is(InterfaceAction.KeyboardKey(false, 13), "keyOk"));
        Assert.False(keys.Is(InterfaceAction.KeyboardKey(true, 0), "keyCancel"));
        Assert.False(keys.Is(InterfaceAction.MouseButton(true, 1, 0, 0), "keyOk"));
        Assert.Empty(KeyBindings.Defaults.Untranslated);
    }

    [Fact]
    public void TheAppReportsAnUntranslatedKeyAndAMissingStringToTheLogOnce()
    {
        var diagnostics = new DiagnosticCollector();
        var options = UserOptions.Defaults.With("keyOk", "160");
        var content = WidgetsTests.SharedContext.Value.Content;
        var warnings = new LanguageWarnings(diagnostics);
        var app = new ScreenApp(content, options, static () => 0, o => content.LoadLanguage(o, "en-US", diagnostics, warnings), diagnostics);
        app.ApplyOptions(options);
        app.Context.Language!.GetString("STR_NO_SUCH_STRING");
        app.ApplyOptions(options);
        app.Context.Language!.GetString("STR_NO_SUCH_STRING");
        Assert.Equal([KeyBindings.UntranslatedCode, ModDiagnosticCodes.MissingString], diagnostics.Snapshot().Select(static item => item.Code));
        Assert.Equal(app.KeyWarnings[0], diagnostics.Snapshot()[0].Message);
    }

    [Fact]
    public void TheAppTakesTheActionMapAndTheKeyboardModeAndNotesAnUntranslatedKeyOnce()
    {
        var app = NewApp(UserOptions.Defaults.With("keyOk", "160").With("keyboardMode", "0"));
        Assert.Equal(0, app.Context.Keys["keyOk"]);
        Assert.False(app.Context.KeyboardOn);
        Assert.Single(app.KeyWarnings);
        app.ApplyOptions(UserOptions.Defaults.With("keyOk", "160"));
        Assert.True(app.Context.KeyboardOn);
        Assert.Single(app.KeyWarnings);
        app.ApplyOptions(UserOptions.Defaults);
        Assert.Equal(13, app.Context.Keys["keyOk"]);

        Assert.Throws<NotSupportedException>(() => NewApp(UserOptions.Defaults.With("keyboardMode", "2")));
        Assert.Throws<NotSupportedException>(() => NewApp(UserOptions.Defaults.With("pauseMode", "4")));
    }

    [Fact]
    public void AKeyPressTakesTheCharacterOfTheTextAfterItAndFurtherCodePointsComeAsUnknownKeys()
    {
        var (app, state) = Running();
        app.HandleInput(Key(KeyA, InputKeyModifiers.LeftShift));
        Assert.Empty(state.Actions);
        app.HandleInput(GameInputEvent.TextEntry(0, 1, "A\U0001F600"));
        app.HandleInput(Key(KeyA, InputKeyModifiers.None, released: true));
        Assert.Equal(["down 97 65 LeftShift", "down 0 128512 LeftShift", "up 97 0 None"], state.Keys());

        // A text without a key, and keys without a text: handed out at the next event or at the end of the poll.
        state.Actions.Clear();
        app.HandleInput(GameInputEvent.TextEntry(0, 1, "é"));
        app.HandleInput(Key(0x4000004B, InputKeyModifiers.None));
        app.HandleInput(Key(KeyA, InputKeyModifiers.LeftControl));
        Assert.Equal(["down 0 233 None", "down 1073741899 0 None"], state.Keys());
        app.FlushInput();
        Assert.Equal("down 97 0 LeftControl", state.Keys()[^1]);
    }

    [Fact]
    public void ARepeatedKeyIsDroppedWithItsTextUnlessAFocusedEditAskedForTheRepeat()
    {
        var (app, state) = Running();
        app.HandleInput(Key(KeyA, InputKeyModifiers.None, repeat: true));
        app.HandleInput(GameInputEvent.TextEntry(0, 1, "a"));
        app.FlushInput();
        Assert.Empty(state.Actions);

        app.Context.KeyRepeat!(true);
        app.HandleInput(Key(KeyA, InputKeyModifiers.None, repeat: true));
        app.HandleInput(GameInputEvent.TextEntry(0, 1, "a"));
        Assert.Equal(["down 97 97 None"], state.Keys());
        app.Context.KeyRepeat!(false);
        app.HandleInput(Key(KeyA, InputKeyModifiers.None, repeat: true));
        app.FlushInput();
        Assert.Single(state.Actions);
    }

    [Fact]
    public void AfterAStackChangeTheEventsWaitForTheNextCycleAndTheNewTopGetsTheMousePositionFirst()
    {
        var (app, first) = Running();
        var second = new RecordingState(app.Context);
        first.OnAction = action =>
        {
            if (action.Kind == InterfaceActionKind.MouseButtonDown) app.Compositor.Push(second);
        };
        app.HandleInput(Button(true, 1, 20, 30));
        app.HandleInput(Button(false, 1, 20, 30));
        app.HandleInput(Key(KeyA, InputKeyModifiers.None));
        app.FlushInput();
        app.HandleInput(GameInputEvent.PointerWheel(0, 1, 40, 50, 0, -1));
        Assert.Equal(["press 1 (10, 15)"], first.Mice());
        Assert.Empty(second.Actions);

        app.BeginCycle((60, 80));
        Assert.Equal(["move (30, 40) held 1", "release 1 (10, 15)", "press 5 (20, 25)", "release 5 (20, 25)"], second.Mice());
        Assert.Equal(["down 97 0 None"], second.Keys());
        Assert.Equal(["press 1 (10, 15)"], first.Mice());
    }

    [Fact]
    public void AStackChangeInsideOneEventKeepsItsLaterActionsBeforeTheLaterEvents()
    {
        var (app, first) = Running();
        var second = new RecordingState(app.Context);
        first.OnAction = action =>
        {
            if (action.Kind == InterfaceActionKind.MouseButtonDown) app.Compositor.Push(second);
        };
        app.HandleInput(GameInputEvent.PointerWheel(0, 1, 40, 50, 0, 2));
        app.HandleInput(Button(true, 3, 40, 50));
        Assert.Equal(["press 4 (20, 25)"], first.Mice());
        app.BeginCycle();
        Assert.Equal(["move (20, 25)", "release 4 (20, 25)", "press 4 (20, 25)", "release 4 (20, 25)", "press 3 (20, 25)"], second.Mice());
    }

    [Fact]
    public void MouseButtonsTakeSdl12sNumbersAndTheWheelANotchPerWholeStep()
    {
        Assert.Equal(new byte[] { 1, 2, 3, 6, 7, 8 }, new byte[] { 1, 2, 3, 4, 5, 6 }.Select(ScreenApp.LegacyButton).ToArray());
        Assert.Equal(0b1100001u, ScreenApp.LegacyButtons(0b11001));

        var (app, state) = Running();
        app.HandleInput(Button(true, 4, 2, 2));
        Assert.Equal(InterfaceAction.ButtonMask(6), app.Context.HeldButtons);
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 4, 6, 1, 1, 0b1000));
        app.HandleInput(Button(false, 4, 2, 2));
        Assert.Equal(0u, app.Context.HeldButtons);
        app.HandleInput(GameInputEvent.PointerWheel(0, 1, 0, 0, 0, 0.5f));
        app.HandleInput(GameInputEvent.PointerWheel(0, 1, 0, 0, 0, 0.5f));
        Assert.Equal(["press 6 (1, 1)", "move (2, 3) held 32", "release 6 (1, 1)", "press 4 (0, 0)", "release 4 (0, 0)"], state.Mice());

        state.Actions.Clear();
        app.Compositor.MouseActive = false;
        Assert.False(app.Compositor.Cursor.Visible);
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 4, 6, 0, 0, 0));
        app.HandleInput(Button(true, 1, 2, 2));
        Assert.Empty(state.Actions);
    }

    [Fact]
    public void AHiddenCursorStillGetsTheMouseAndAShownOneDoesNotSwitchItOn()
    {
        // Game::_mouseActive is apart from the cursor's visibility: a video or a walk hides the cursor alone, and a click still skips it.
        var (app, state) = Running();
        app.Compositor.Cursor.SetVisible(false);
        Assert.True(app.Compositor.MouseActive);
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 4, 6, 0, 0, 0));
        app.HandleInput(Button(true, 1, 4, 6));
        app.HandleInput(GameInputEvent.PointerWheel(0, 1, 4, 6, 0, 1));
        Assert.Equal(["move (2, 3)", "press 1 (2, 3)", "press 4 (2, 3)", "release 4 (2, 3)"], state.Mice());

        state.Actions.Clear();
        app.Compositor.MouseActive = false;
        app.Compositor.Cursor.SetVisible(true);
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 4, 6, 0, 0, 0));
        app.HandleInput(Button(false, 1, 4, 6));
        app.HandleInput(GameInputEvent.PointerWheel(0, 1, 4, 6, 0, 1));
        Assert.Empty(state.Actions);
        app.Compositor.Cursor.SetVisible(false);
        app.Compositor.MouseActive = true;
        Assert.True(app.Compositor.Cursor.Visible);
    }

    [Fact]
    public void TheThrottleSkipsMotionsWithinItsTimeAndAddsTheirDeltaToTheNext()
    {
        uint ticks = 100;
        var app = NewApp(UserOptions.Defaults.With("oxceThrottleMouseMoveEvent", "10"), () => ticks);
        var state = Start(app);
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 4, 4, 1, 2, 0));
        ticks = 109;
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 6, 6, 3, 4, 0));
        Assert.Empty(state.Actions);
        ticks = 110;
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 8, 8, 5, 6, 0));
        var motion = Assert.Single(state.Actions);
        Assert.Equal((4.0, 4.0, 9.0, 12.0), (motion.PointerX, motion.PointerY, motion.DeltaX, motion.DeltaY));
        Assert.Equal((4, 4), (app.Compositor.Cursor.X, app.Compositor.Cursor.Y));
    }

    /// <summary>SDL_GetKeyState, which SDL empties when the window loses the keyboard.</summary>
    [Fact]
    public void TheKeysThatAreDownAreKnownUntilTheirReleaseOrTheFocusGoes()
    {
        var (app, _) = Running();
        app.HandleInput(Key(' ', InputKeyModifiers.None));
        app.HandleInput(Key(' ', InputKeyModifiers.None, repeat: true));
        Assert.Equal((true, false), (app.Context.IsHeld("keyNightVisionHold"), app.Context.IsHeld("keyNightVisionToggle")));
        app.HandleInput(Key(' ', InputKeyModifiers.Shift, released: true));
        Assert.False(app.Context.IsHeld("keyNightVisionHold"));
        app.HandleInput(Key(' ', InputKeyModifiers.None));
        app.HandleInput(GameInputEvent.Simple(GameInputEventKind.FocusLost, 0, 1));
        Assert.False(app.Context.IsHeld("keyNightVisionHold"));
    }

    [Fact]
    public void ThePauseModeSlowsOrPausesTheLoopAndTheBackgroundMuteFollowsTheFocus()
    {
        var mutes = new List<bool>();
        var app = NewApp(UserOptions.Defaults.With("pauseMode", "2").With("backgroundMute", "true"));
        app.BackgroundMute = mutes.Add;
        Start(app);
        app.HandleInput(GameInputEvent.Simple(GameInputEventKind.FocusLost, 0, 1));
        Assert.Equal(ScreenRunningState.Slowed, app.RunningState);
        app.HandleInput(GameInputEvent.Simple(GameInputEventKind.WindowMinimized, 0, 1));
        Assert.Equal(ScreenRunningState.Paused, app.RunningState);
        // A mouse event sets it running again, as the reference's regain on mouse-over does.
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 4, 4, 0, 0, 0));
        Assert.Equal(ScreenRunningState.Running, app.RunningState);
        app.HandleInput(GameInputEvent.Simple(GameInputEventKind.WindowRestored, 0, 1));
        Assert.Equal(ScreenRunningState.Slowed, app.RunningState);
        app.HandleInput(GameInputEvent.Simple(GameInputEventKind.FocusGained, 0, 1));
        Assert.Equal(ScreenRunningState.Running, app.RunningState);
        Assert.Equal([true, true, true, false], mutes);
        // Turned off while the window is in the background, the option still ends the silence that it began.
        app.HandleInput(GameInputEvent.Simple(GameInputEventKind.FocusLost, 0, 1));
        app.ApplyOptions(app.Options.With("backgroundMute", "false"));
        app.HandleInput(GameInputEvent.Simple(GameInputEventKind.FocusGained, 0, 1));
        Assert.Equal([true, true, true, false, true, false], mutes);

        var plain = NewApp(UserOptions.Defaults);
        plain.BackgroundMute = _ => throw new InvalidOperationException();
        plain.HandleInput(GameInputEvent.Simple(GameInputEventKind.FocusLost, 0, 1));
        Assert.Equal(ScreenRunningState.Running, plain.RunningState);
        plain.HandleInput(GameInputEvent.Simple(GameInputEventKind.WindowMinimized, 0, 1));
        Assert.Equal(ScreenRunningState.Slowed, plain.RunningState);
    }

    [Fact]
    public void CtrlGTogglesTheMouseCaptureAndTheDebugKeysWorkOnlyInDebugMode()
    {
        var (app, state) = Running();
        Assert.Equal(ScreenHostRequest.MouseCaptureChanged, app.HandleInput(Key(KeyG, InputKeyModifiers.LeftControl)));
        Assert.True(app.MouseCaptured);
        app.HandleInput(Key(KeyG, InputKeyModifiers.RightControl));
        Assert.False(app.Options.GetBool("captureMouse"));
        app.HandleInput(Key(KeyU, InputKeyModifiers.LeftControl));
        app.HandleInput(Key(ScreenApp.F8Key, InputKeyModifiers.LeftAlt));
        Assert.False(app.Context.Ui.DebugUi);
        Assert.Equal(1u, app.Clock.GameSlowSpeed);

        app.ApplyOptions(app.Options.With("debug", "true"));
        app.HandleInput(Key(KeyU, InputKeyModifiers.LeftControl));
        app.HandleInput(Key(ScreenApp.F8Key, InputKeyModifiers.LeftAlt));
        app.FlushInput();
        Assert.True(app.Options.GetBool("debugUi"));
        Assert.Equal(5u, app.Clock.GameSlowSpeed);
        // The keys still reach the screen.
        Assert.Equal(6, state.Keys().Count);
    }

    [Fact]
    public void TheCursorIsDrawnInFourShadesAndTakesTheTopsColourAndPalette()
    {
        var cursor = new Cursor();
        cursor.SetColor(10);
        cursor.Draw();
        var buffer = cursor.Buffer!;
        Assert.Equal(10, buffer.GetPixel(0, 0));
        Assert.Equal(10, buffer.GetPixel(0, 12));
        Assert.Equal(10, buffer.GetPixel(8, 8));
        Assert.Equal(11, buffer.GetPixel(1, 2));
        Assert.Equal(11, buffer.GetPixel(7, 8));
        Assert.Equal(12, buffer.GetPixel(2, 10));
        Assert.Equal(13, buffer.GetPixel(3, 9));
        Assert.Equal(13, buffer.GetPixel(4, 8));
        Assert.Equal(0, buffer.GetPixel(8, 0));

        var app = NewApp(UserOptions.Defaults);
        var state = new RecordingState(app.Context);
        var colors = new Rgba32[IndexedPalette.ColorCount];
        state.SetCustomPalette(colors, 200);
        app.Compositor.Push(state);
        app.BeginCycle((20, 40));
        // The refresh at a new top goes to the state alone, as the reference's; a motion moves the cursor.
        Assert.Equal((0, 0), state.CursorPosition());
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 20, 40, 0, 0, 0));
        Assert.Equal(200, app.Compositor.Cursor.Color);
        Assert.Same(state.Palette, app.Compositor.Cursor.Palette);
        // State::setModPalette: a palette set after init, by any state, goes to the cursor at once.
        var other = new RecordingState(app.Context);
        other.SetCustomPalette(colors, 100);
        Assert.Same(other.Palette, app.Compositor.Cursor.Palette);
        state.SetCustomPalette(colors, 200);
        Assert.Same(state.Palette, app.Compositor.Cursor.Palette);
        Assert.Equal((20, 40), state.CursorPosition());
        var frame = app.Compositor.Draw();
        Assert.Equal(200, frame.GetPixel(20, 40));
        Assert.Equal(203, frame.GetPixel(24, 48));
        app.Compositor.MouseActive = false;
        Assert.Equal(0, app.Compositor.Draw().GetPixel(20, 40));
    }

    [Fact]
    public void AListOnAScreenReadsTheCursorAndTheLiveWheelOptions()
    {
        var app = NewApp(UserOptions.Defaults.With("mousewheelSpeed", "5").With("changeValueByMouseWheel", "1"));
        var state = Start(app);
        var list = new TextList(20, 10, 100, 0);
        state.Add(list);
        Assert.Equal((5, 1), (list.MousewheelSpeed, list.ChangeValueByMouseWheel));
        app.ApplyOptions(app.Options.With("mousewheelSpeed", "2"));
        Assert.Equal(2, list.MousewheelSpeed);
        Assert.False(list.IsMouseCursorOverMe());
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 220, 10, 0, 0, 0));
        Assert.True(list.IsMouseCursorOverMe());

        var combo = new ComboBox(state, 40, 10, 0, 0);
        state.Add(combo);
        Assert.Equal((110, 5), combo.List.CursorPosition!());

        app.ApplyOptions(app.Options.With("dragScrollPixelTolerance", "7").With("dragScrollTimeTolerance", "200")
            .With("battleDragScrollButton", "3").With("geoDragScrollButton", "1"));
        Assert.Equal((7, 200, 3, 1), (app.Context.Ui.DragScrollPixelTolerance, app.Context.Ui.DragScrollTimeTolerance, app.Context.Ui.BattleDragScrollButton, app.Context.Ui.GeoDragScrollButton));
    }

    [Fact]
    public void ActionsRefusedBeforeTheFirstCycleComeBackInTheirOrder()
    {
        var app = NewApp(UserOptions.Defaults);
        app.Display.BaseWidth = 320;
        app.Display.BaseHeight = 200;
        app.Display.ResetDisplay();
        var state = new RecordingState(app.Context);
        app.Compositor.Push(state);
        app.HandleInput(GameInputEvent.PointerWheel(0, 1, 40, 50, 0, 2));
        app.HandleInput(Key(KeyA, InputKeyModifiers.None));
        app.HandleInput(Button(true, 1, 40, 50));
        app.BeginCycle();
        Assert.Equal(["move (20, 25)", "press 4 (20, 25)", "release 4 (20, 25)", "press 4 (20, 25)", "release 4 (20, 25)", "key", "press 1 (20, 25)"],
            state.Actions.Select(static a => a.Kind is InterfaceActionKind.KeyDown ? "key" : null).Zip(state.Actions)
                .Select(p => p.First ?? RecordingState.Mouse(p.Second)).ToList());
    }

    [Fact]
    public void TheModifiersOfTheLastKeyEventGoToTheTextWithoutAKey()
    {
        var (app, state) = Running();
        app.HandleInput(Key(KeyA, InputKeyModifiers.LeftControl));
        Assert.Equal(InputKeyModifiers.LeftControl, app.Context.Modifiers);
        app.HandleInput(Key(KeyA, InputKeyModifiers.LeftShift, released: true));
        Assert.Equal(InputKeyModifiers.LeftShift, app.Context.Modifiers);
        app.HandleInput(GameInputEvent.TextEntry(0, 1, "x"));
        Assert.Equal("down 0 120 LeftShift", state.Keys()[^1]);
    }

    [Fact]
    public void ADroppedRepeatsTextStaysDroppedAcrossOtherEvents()
    {
        var (app, state) = Running();
        app.HandleInput(Key(KeyA, InputKeyModifiers.None, repeat: true));
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 4, 4, 0, 0, 0));
        app.HandleInput(GameInputEvent.TextEntry(0, 1, "a"));
        app.FlushInput();
        Assert.Empty(state.Keys());
    }

    [Fact]
    public void ARepeatedAltEnterTogglesTheFullscreenWhileAFocusedEditAskedForTheRepeat()
    {
        var (app, _) = Running();
        app.Context.KeyRepeat!(true);
        Assert.Equal(ScreenHostRequest.WindowModeChanged, app.HandleInput(Key(ScreenApp.ReturnKey, InputKeyModifiers.LeftAlt, repeat: true)));
        Assert.True(app.Options.GetBool("fullscreen"));
    }

    [Theory]
    [InlineData(1, ScreenRunningState.Running, ScreenRunningState.Paused)]
    [InlineData(3, ScreenRunningState.Paused, ScreenRunningState.Paused)]
    public void ThePauseModesOneAndThreeTakeTheirRows(int mode, ScreenRunningState unfocused, ScreenRunningState minimized)
    {
        var app = NewApp(UserOptions.Defaults.With("pauseMode", mode.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        app.HandleInput(GameInputEvent.Simple(GameInputEventKind.FocusLost, 0, 1));
        Assert.Equal(unfocused, app.RunningState);
        app.HandleInput(GameInputEvent.Simple(GameInputEventKind.FocusGained, 0, 1));
        app.HandleInput(GameInputEvent.Simple(GameInputEventKind.WindowMinimized, 0, 1));
        Assert.Equal(minimized, app.RunningState);
    }

    private static (ScreenApp App, RecordingState State) Running()
    {
        var app = NewApp(UserOptions.Defaults);
        return (app, Start(app));
    }

    private static RecordingState Start(ScreenApp app)
    {
        app.Display.BaseWidth = 320;
        app.Display.BaseHeight = 200;
        app.Display.ResetDisplay();
        var state = new RecordingState(app.Context);
        app.Compositor.Push(state);
        app.BeginCycle();
        state.Actions.Clear();
        return state;
    }

    private static GameInputEvent Key(uint key, InputKeyModifiers modifiers, bool released = false, bool repeat = false) =>
        GameInputEvent.Key(released ? GameInputEventKind.KeyReleased : GameInputEventKind.KeyPressed, 0, 1, 0, key, modifiers, repeat);

    private static GameInputEvent Button(bool down, byte button, float x, float y) =>
        GameInputEvent.PointerButtonChange(down ? GameInputEventKind.PointerPressed : GameInputEventKind.PointerReleased, 0, 1, x, y, button, 1);

    private static ScreenApp NewApp(UserOptions options, Func<uint>? ticks = null) =>
        new(WidgetsTests.SharedContext.Value.Content, options, ticks ?? (() => 0), o =>
            RuntimeLanguage.Load("en-US", o.GetInt("wordwrap"), "pt-BR", _ => [], _ => false,
                new Dictionary<string, IReadOnlyDictionary<string, string>>()));

    private sealed class RecordingState(ScreenContext context) : ScreenState(context)
    {
        public List<InterfaceAction> Actions { get; } = [];

        public Action<InterfaceAction>? OnAction { get; set; }

        public override void Handle(InterfaceAction action)
        {
            Actions.Add(action);
            OnAction?.Invoke(action);
            base.Handle(action);
        }

        public List<string> Keys() => Actions
            .Where(static a => a.Kind is InterfaceActionKind.KeyDown or InterfaceActionKind.KeyUp)
            .Select(static a => $"{(a.Kind == InterfaceActionKind.KeyDown ? "down" : "up")} {a.Key} {a.Unicode} {a.Modifiers}")
            .ToList();

        public List<string> Mice() => Actions
            .Where(static a => a.Kind is InterfaceActionKind.MouseButtonDown or InterfaceActionKind.MouseButtonUp or InterfaceActionKind.MouseMotion)
            .Select(Mouse)
            .ToList();

        public static string Mouse(InterfaceAction a) => a.Kind switch
        {
            InterfaceActionKind.MouseMotion => $"move ({a.PointerX}, {a.PointerY})" + (a.HeldButtons != 0 ? $" held {a.HeldButtons}" : ""),
            InterfaceActionKind.MouseButtonDown => $"press {a.Button} ({a.PointerX}, {a.PointerY})",
            _ => $"release {a.Button} ({a.PointerX}, {a.PointerY})",
        };
    }
}
