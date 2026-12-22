using Oxce.Core.Graphics;
using Oxce.Core.Options;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The app's composition of the presentation (Phase 8 branch 1 S13c): Game.cpp's constructor and run loop without SDL.</summary>
public sealed class ScreenAppTests
{
    [Fact]
    public void TheContextClockIsTheSlowTickOnTheHostsTicks()
    {
        uint ticks = 1000;
        var app = NewApp(UserOptions.Defaults, () => ticks);
        // slowTick's first reading adds the shifted ticks less the unshifted ones: (16000 + 15000) >> 4.
        Assert.Equal(1937, app.Context.Clock());
        ticks = 1100;
        Assert.Equal(2037, app.Context.Clock());
        app.Clock.CycleSlowSpeed();
        ticks = 1200;
        Assert.Equal(2057, app.Context.Clock());
    }

    [Fact]
    public void OptionsAreAppliedAtStartAndOnAChangeWithTheLanguageReloadedAndWrittenBack()
    {
        var loads = new List<string>();
        var app = NewApp(UserOptions.Defaults.With("debugUi", "true"), loads: loads);
        Assert.True(app.Context.Ui.DebugUi);
        Assert.Equal("en-US", app.Context.Language!.Id);
        // Game::loadLanguages detects the language for an empty option and writes the id back.
        Assert.Equal("en-US", app.Options.GetString("language"));
        Assert.Equal([""], loads);

        app.ApplyOptions(UserOptions.Defaults.With("language", "en-US"));
        Assert.False(app.Context.Ui.DebugUi);
        Assert.Equal(["", "en-US"], loads);
    }

    [Fact]
    public void ADebugToggleFromInsideTheGameIsWrittenIntoTheSavedOptions()
    {
        var app = NewApp(UserOptions.Defaults);
        app.Compositor.ToggleDebugUi();
        Assert.True(app.Options.GetBool("debugUi"));
        app.Compositor.ToggleDebugUi();
        Assert.False(app.Options.GetBool("debugUi"));
    }

    [Fact]
    public void WithAllowResizeAResizeOfANewSizeResizesTheDisplayAndTheStatesNeverUnder320By200()
    {
        var app = NewApp(UserOptions.Defaults.With("allowResize", "true"));
        var state = new CountingState(app.Context);
        app.Compositor.Push(state);
        // SDL3 sends no startup resize: an event of the display's own size changes nothing, and none is skipped.
        app.HandleInput(GameInputEvent.Resize(0, 1, 640, 400));
        Assert.Equal(0, state.Resized);
        app.HandleInput(GameInputEvent.Resize(0, 1, 800, 500));
        Assert.Equal((800, 500), (app.Display.Settings.DisplayWidth, app.Display.Settings.DisplayHeight));
        Assert.Equal(1, state.Resized);

        app.HandleInput(GameInputEvent.Resize(0, 1, 800, 100));
        Assert.Equal((800, 200), (app.Display.Settings.DisplayWidth, app.Display.Settings.DisplayHeight));
        Assert.Equal(2, state.Resized);
        Assert.Equal((800, 200), (app.Options.GetInt("displayWidth"), app.Options.GetInt("displayHeight")));
        Assert.Equal((800, 200), (app.WindowMode.Width, app.WindowMode.Height));
    }

    [Fact]
    public void WithoutAllowResizeAWindowsResizeIsIgnored()
    {
        var app = NewApp(UserOptions.Defaults);
        var state = new CountingState(app.Context);
        app.Compositor.Push(state);
        app.HandleInput(GameInputEvent.Resize(0, 1, 1280, 800));
        Assert.Equal((640, 400), (app.Display.Settings.DisplayWidth, app.Display.Settings.DisplayHeight));
        Assert.Equal(640, app.Options.GetInt("displayWidth"));
        Assert.Equal(0, state.Resized);
    }

    [Fact]
    public void TheWindowsActualSizeBecomesTheDisplaysAndInAWindowTheOptions()
    {
        var app = NewApp(UserOptions.Defaults.With("allowResize", "true"));
        var state = new CountingState(app.Context);
        app.Compositor.Push(state);
        app.WindowSized(1280, 800);
        Assert.Equal((1280, 800, 2.0), (app.Display.Settings.DisplayWidth, app.Display.Settings.DisplayHeight, app.Display.ScaleX));
        Assert.Equal(1280, app.Options.GetInt("displayWidth"));
        Assert.Equal(0, state.Resized);
    }

    [Fact]
    public void DesktopFullscreenTakesTheDesktopSizeWithoutSavingItAndTheWindowComesBackAtItsSize()
    {
        var app = NewApp(UserOptions.Defaults.With("allowResize", "true"));
        var state = new CountingState(app.Context);
        app.Compositor.Push(state);
        app.BeginCycle();
        Assert.Equal(ScreenHostRequest.WindowModeChanged, app.HandleInput(Key(ScreenApp.ReturnKey, InputKeyModifiers.LeftAlt)));
        app.HandleInput(GameInputEvent.Resize(0, 1, 1920, 1080));
        Assert.Equal((1920, 1080), (app.Display.Settings.DisplayWidth, app.Display.Settings.DisplayHeight));
        Assert.Equal(0, state.Resized);
        Assert.Equal((640, 400), (app.Options.GetInt("displayWidth"), app.Options.GetInt("displayHeight")));
        Assert.Equal((640, 400), (app.WindowMode.Width, app.WindowMode.Height));

        app.HandleInput(Key(ScreenApp.ReturnKey, InputKeyModifiers.LeftAlt));
        Assert.Equal((false, 640, 400), (app.WindowMode.Fullscreen, app.WindowMode.Width, app.WindowMode.Height));
        Assert.Equal((640, 400), (app.Display.Settings.DisplayWidth, app.Display.Settings.DisplayHeight));
    }

    [Fact]
    public void AltEnterTogglesFullscreenWritesItBackAndResetsTheDisplayButNotOnARepeat()
    {
        var app = NewApp(UserOptions.Defaults.With("displayWidth", "1000"));
        app.Display.BaseWidth = 320;
        app.Display.BaseHeight = 200;
        app.Display.ResetDisplay();
        Assert.Equal(180, app.Display.CursorLeftBlackBand);
        Assert.Equal(ScreenHostRequest.None, app.HandleInput(Key(ScreenApp.ReturnKey, InputKeyModifiers.None)));
        Assert.False(app.WindowMode.Fullscreen);
        Assert.Equal(ScreenHostRequest.WindowModeChanged, app.HandleInput(Key(ScreenApp.ReturnKey, InputKeyModifiers.RightAlt)));
        Assert.True(app.WindowMode.Fullscreen);
        Assert.True(app.Options.GetBool("fullscreen"));
        // The reset takes the fullscreen cursor option: the cursor stays out of the bands.
        Assert.Equal(0, app.Display.CursorLeftBlackBand);
        Assert.Equal(ScreenHostRequest.None, app.HandleInput(Key(ScreenApp.ReturnKey, InputKeyModifiers.LeftAlt, repeat: true)));
        Assert.True(app.WindowMode.Fullscreen);
        app.HandleInput(Key(ScreenApp.ReturnKey, InputKeyModifiers.LeftAlt));
        Assert.False(app.Options.GetBool("fullscreen"));
        Assert.Equal(ScreenHostRequest.None, app.HandleInput(Key(0x0d, InputKeyModifiers.LeftAlt, released: true)));
    }

    [Fact]
    public void TheWindowModeTakesTheSavedPositionInARootWindowElseCentresABorderlessOne()
    {
        var options = UserOptions.Defaults.With("rootWindowedMode", "true").With("windowedModePositionX", "30").With("windowedModePositionY", "40");
        var mode = NewApp(options.With("allowResize", "true")).WindowMode;
        Assert.Equal(new ScreenWindowMode(false, false, true, 640, 400, (30, 40), false), mode);
        // The root window comes before the borderless one's centring.
        mode = NewApp(options.With("borderless", "true")).WindowMode;
        Assert.Equal((false, (ValueTuple<int, int>?)(30, 40)), (mode.Centered, mode.Position));
        Assert.Null(NewApp(options.With("fullscreen", "true")).WindowMode.Position);
        mode = NewApp(UserOptions.Defaults.With("borderless", "true")).WindowMode;
        Assert.Equal((true, true, (ValueTuple<int, int>?)null), (mode.Borderless, mode.Centered, mode.Position));
        Assert.False(NewApp(UserOptions.Defaults).WindowMode.Centered);
    }

    [Fact]
    public void AFrameIsDueOnceTheFpsOptionsTimeHasPassedWithTheInactiveLimitWithoutFocus()
    {
        var app = NewApp(UserOptions.Defaults);
        // Game::_timeUntilNextFrame is an int: 1000 / 60 - 16 is 0.67, truncated to 0.
        Assert.False(app.FrameDue(15));
        Assert.True(app.FrameDue(16));
        Assert.False(app.FrameDue(31));
        app.HandleInput(GameInputEvent.Simple(GameInputEventKind.FocusLost, 0, 1));
        Assert.False(app.FrameDue(48));
        Assert.True(app.FrameDue(49));
        app.HandleInput(GameInputEvent.Simple(GameInputEventKind.FocusGained, 0, 1));
        Assert.True(app.FrameDue(65));

        // A whole rest of 1 ms still waits: 1000 / 40 is 25.
        var whole = NewApp(UserOptions.Defaults.With("FPS", "40"));
        Assert.False(whole.FrameDue(24));
        Assert.True(whole.FrameDue(25));
    }

    [Fact]
    public void NoFpsLimitHoldsWithoutTheFocusTooAndAnInactiveLimitOfZeroIsNone()
    {
        // Game::run tests FPS first, then picks FPSInactive, by whose 0 it divides.
        foreach (var options in new[] { UserOptions.Defaults.With("FPS", "0"), UserOptions.Defaults.With("FPSInactive", "0") })
        {
            var app = NewApp(options);
            app.HandleInput(GameInputEvent.Simple(GameInputEventKind.FocusLost, 0, 1));
            Assert.True(app.FrameDue(0));
            Assert.True(app.FrameDue(0));
        }
        var focused = NewApp(UserOptions.Defaults.With("FPS", "0"));
        Assert.True(focused.FrameDue(0));
        Assert.True(focused.FrameDue(0));
        Assert.False(NewApp(UserOptions.Defaults.With("FPSInactive", "0")).FrameDue(0));
    }

    [Fact]
    public void AfterAStackChangeThePointerIsMappedByTheNewTopsKindOfFrame()
    {
        var app = NewApp(UserOptions.Defaults.With("displayWidth", "1000"));
        app.Display.BaseWidth = 300;
        app.Display.BaseHeight = 180;
        app.Display.ResetDisplay();
        app.Compositor.Push(new BlankLegacyState(app.Context));
        app.BeginCycle((350, 120));
        app.Compositor.Draw();
        Assert.Equal((75.0, 50.0), app.PointerPosition);
        var logical = app.Display.ToLogical(350, 120);
        Assert.NotEqual((75.0, 50.0), logical);

        // The refresh motion and the kept events reach the new top before any frame of it is drawn.
        var state = new CountingState(app.Context);
        app.Compositor.SetState(state);
        app.BeginCycle((350, 120));
        Assert.Equal(logical, Assert.Single(state.Pointers));
        app.Compositor.Draw();

        app.Compositor.SetState(new BlankLegacyState(app.Context));
        app.BeginCycle((350, 120));
        Assert.Equal((75.0, 50.0), app.PointerPosition);
    }

    [Fact]
    public void TheBaseFrameIsPlacedBetweenTheDisplaysBandsAndThePointerMappedByIt()
    {
        var app = NewApp(UserOptions.Defaults.With("displayWidth", "1000"));
        app.Display.BaseWidth = 320;
        app.Display.BaseHeight = 200;
        app.Display.ResetDisplay();
        app.Compositor.Push(new CountingState(app.Context));
        app.Compositor.BeginCycle();
        Assert.Equal((320, 200), (app.Compositor.Draw().Width, app.Compositor.Draw().Height));
        Assert.Equal((180, 0, 640, 400), app.Placement.Destination);
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 200, 10, 0, 0, 0));
        Assert.Equal((10.0, 5.0), app.PointerPosition);
    }

    [Fact]
    public void ALegacyFrameIsPlacedByItsOwnBandsAndThePointerMappedThroughTheCentringAndDoubling()
    {
        var app = NewApp(UserOptions.Defaults.With("displayWidth", "1000"));
        app.Display.BaseWidth = 300;
        app.Display.BaseHeight = 180;
        app.Display.ResetDisplay();
        app.Compositor.Push(new BlankLegacyState(app.Context));
        app.Compositor.BeginCycle();
        var frame = app.Compositor.Draw();
        Assert.True(app.Compositor.LegacyFrame);
        Assert.Equal((640, 400), (frame.Width, frame.Height));
        // 640x400 in 1000x400: side bands of 180, which the cursor enters in a window by default.
        Assert.Equal((180, 0, 640, 400), app.Placement.Destination);
        Assert.Equal((75.0, 50.0), app.ToLogical(350, 120));
        app.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 1, 350, 120, 1, 1));
        Assert.Equal((75.0, 50.0), app.PointerPosition);

        // Without the cursor in the bands, the frame's scale is the window's over 640 and no band is subtracted.
        var fit = Display.Fit(new DisplaySettings { DisplayWidth = 1000, DisplayHeight = 400, CursorInBlackBandsInWindow = false }, 640, 400);
        Assert.Equal((180, 0, 640, 400), fit.Destination);
        Assert.Equal((1000 / 640.0, 1.0, 0), (fit.ScaleX, fit.ScaleY, fit.CursorLeft));
        Assert.Equal((320.0, 100.0), fit.ToFrame(500, 100));
    }

    [Fact]
    public void ALateResizeEventOfTheFullscreenWindowIsNotSavedAsTheWindowsSize()
    {
        var app = NewApp(UserOptions.Defaults.With("allowResize", "true"));
        var state = new CountingState(app.Context);
        app.Compositor.Push(state);
        app.BeginCycle();
        var window = (Width: 640, Height: 400);
        app.WindowSize = () => window;
        app.HandleInput(Key(ScreenApp.ReturnKey, InputKeyModifiers.LeftAlt));
        window = (1920, 1080);
        app.WindowSized(1920, 1080);
        app.HandleInput(Key(ScreenApp.ReturnKey, InputKeyModifiers.LeftAlt));
        window = (640, 400);
        app.WindowSized(640, 400);
        var resized = state.Resized;
        // The desktop's size, queued before the window came back.
        app.HandleInput(GameInputEvent.Resize(0, 1, 1920, 1080));
        Assert.Equal((640, 400), (app.Options.GetInt("displayWidth"), app.Options.GetInt("displayHeight")));
        Assert.Equal((640, 400, resized), (app.Display.Settings.DisplayWidth, app.Display.Settings.DisplayHeight, state.Resized));
        // The window's own size is taken.
        window = (800, 500);
        app.HandleInput(GameInputEvent.Resize(0, 1, 800, 500));
        Assert.Equal((800, 500, resized + 1), (app.Options.GetInt("displayWidth"), app.Options.GetInt("displayHeight"), state.Resized));
    }

    [Fact]
    public void TheEventsOfASizeTheHostAskedForAreNotThePlayers()
    {
        var app = NewApp(UserOptions.Defaults.With("allowResize", "true"));
        var state = new CountingState(app.Context);
        app.Compositor.Push(state);
        app.BeginCycle();
        app.ChangeOptions(app.Options.With("displayWidth", "800").With("displayHeight", "500"), battle: false);
        app.WindowSized(640, 400, settled: false);
        // The frame fits the window as it is; the options have the size asked for.
        Assert.Equal((640, 800, 800), (app.Display.Settings.DisplayWidth, app.WindowMode.Width, app.Options.GetInt("displayWidth")));
        // On its way to the size, then there.
        app.HandleInput(GameInputEvent.Resize(0, 1, 700, 450));
        Assert.Equal((700, 800, 0), (app.Display.Settings.DisplayWidth, app.Options.GetInt("displayWidth"), state.Resized));
        app.HandleInput(GameInputEvent.Resize(0, 1, 800, 500));
        Assert.Equal((800, 800, 0), (app.Display.Settings.DisplayWidth, app.Options.GetInt("displayWidth"), state.Resized));
        // The next one is the player's.
        app.HandleInput(GameInputEvent.Resize(0, 1, 900, 560));
        Assert.Equal((900, 900, 1), (app.Display.Settings.DisplayWidth, app.Options.GetInt("displayWidth"), state.Resized));
    }

    [Theory]
    [InlineData(true, 640, 400)]
    [InlineData(false, 640, 400)]
    // The system gave the window a size of its own at once.
    [InlineData(true, 780, 480)]
    [InlineData(false, 780, 480)]
    public void ARefusedSizeEndsWithTheWindowsOwnWithoutAnEvent(bool resizable, int width, int height)
    {
        var (app, state, pass) = WaitForASize(resizable, (width, height));
        pass(2000, null);
        Assert.Equal((width, 800), (app.Display.Settings.DisplayWidth, app.Options.GetInt("displayWidth")));
        // An OK meanwhile that asks for no other window goes on drawing by the window's size.
        app.ChangeOptions(app.Options.With("keepAspectRatio", "false"), battle: false);
        Assert.Equal((width, height, 800), (app.Display.Settings.DisplayWidth, app.Display.Settings.DisplayHeight, app.WindowMode.Width));
        pass(1, null);
        AssertSize(app, width, height);
        Assert.Equal(0, state.Resized);
        app.ChangeOptions(app.Options.With("keepAspectRatio", "true"), battle: false);
        AssertSize(app, width, height);
    }

    [Fact]
    public void ADragDuringTheWaitCountsWhenItEnds()
    {
        var (app, state, pass) = WaitForASize(resizable: true, (640, 400));
        pass(1500, (900, 560));
        Assert.Equal((900, 800, 0), (app.Display.Settings.DisplayWidth, app.Options.GetInt("displayWidth"), state.Resized));
        pass(501, null);
        AssertSize(app, 900, 560);
        Assert.Equal(1, state.Resized);
        app.ChangeOptions(app.Options.With("keepAspectRatio", "false"), battle: false);
        AssertSize(app, 900, 560);
    }

    [Fact]
    public void TheSizeAskedForIsTakenAfterTheWaitToo()
    {
        // The event waited in the queue while the loop stood still.
        var (app, state, pass) = WaitForASize(resizable: true, (640, 400));
        pass(60000, (800, 500));
        AssertSize(app, 800, 500);
        Assert.Equal(0, state.Resized);

        // The player cannot resize this window, so it is the system that does, however late.
        (app, state, pass) = WaitForASize(resizable: false, (640, 400));
        pass(2001, null);
        AssertSize(app, 640, 400);
        pass(60000, (800, 500));
        AssertSize(app, 800, 500);
        Assert.Equal(0, state.Resized);
    }

    // An application whose host asked for 800x500 and read another size, and a pass of the host's loop after some time with the window resized.
    private static (ScreenApp App, CountingState State, Action<uint, (int Width, int Height)?> Pass) WaitForASize(bool resizable, (int Width, int Height) window)
    {
        var now = 1000u;
        var app = NewApp(UserOptions.Defaults.With("allowResize", resizable ? "true" : "false"), () => now);
        app.WindowSize = () => window;
        var state = new CountingState(app.Context);
        app.Compositor.Push(state);
        app.BeginCycle();
        app.ChangeOptions(app.Options.With("displayWidth", "800").With("displayHeight", "500"), battle: false);
        app.WindowSized(window.Width, window.Height, settled: false);
        return (app, state, (passed, size) =>
        {
            now += passed;
            app.BeginCycle();
            if (size is { } taken)
            {
                window = taken;
                app.HandleInput(GameInputEvent.Resize(0, 1, taken.Width, taken.Height));
            }
            app.FlushInput();
        }
        );
    }

    // The frame, the window the host is asked for and the options are of one size.
    private static void AssertSize(ScreenApp app, int width, int height) => Assert.Equal(
        ((width, height), (width, height), (width, height)),
        ((app.Display.Settings.DisplayWidth, app.Display.Settings.DisplayHeight), (app.WindowMode.Width, app.WindowMode.Height),
            (app.Options.GetInt("displayWidth"), app.Options.GetInt("displayHeight"))));

    [Fact]
    public void ALateWindowAfterFullscreenKeepsItsSavedSize()
    {
        var app = NewApp(UserOptions.Defaults);
        app.HandleInput(Key(ScreenApp.ReturnKey, InputKeyModifiers.LeftAlt));
        app.WindowSized(1920, 1080);
        app.HandleInput(Key(ScreenApp.ReturnKey, InputKeyModifiers.LeftAlt));
        // Still the desktop's.
        app.WindowSized(1920, 1080, settled: false);
        Assert.Equal((640, 400), (app.Options.GetInt("displayWidth"), app.Options.GetInt("displayHeight")));
        app.HandleInput(GameInputEvent.Resize(0, 1, 640, 400));
        Assert.Equal((640, 400), (app.Display.Settings.DisplayWidth, app.Display.Settings.DisplayHeight));
    }

    private static GameInputEvent Key(uint key, InputKeyModifiers modifiers, bool released = false, bool repeat = false) =>
        GameInputEvent.Key(released ? GameInputEventKind.KeyReleased : GameInputEventKind.KeyPressed, 0, 1, 0, key, modifiers, repeat);

    private static ScreenApp NewApp(UserOptions options, Func<uint>? ticks = null, List<string>? loads = null) =>
        new(WidgetsTests.SharedContext.Value.Content, options, ticks ?? (() => 0), o =>
        {
            loads?.Add(o.GetString("language"));
            return RuntimeLanguage.Load(o.GetString("language"), o.GetInt("wordwrap"), "pt-BR", _ => [], _ => false,
                new Dictionary<string, IReadOnlyDictionary<string, string>>());
        });

    private sealed class CountingState(ScreenContext context) : ScreenState(context)
    {
        public int Resized { get; private set; }

        public List<(double X, double Y)> Pointers { get; } = [];

        public override void Resize(ref int deltaX, ref int deltaY) => Resized++;

        public override void Handle(InterfaceAction action)
        {
            if (action.Kind == InterfaceActionKind.MouseMotion) Pointers.Add((action.PointerX, action.PointerY));
            base.Handle(action);
        }
    }

    private sealed class BlankLegacyState(ScreenContext context) : LegacyScreenState(context)
    {
        public override IndexedPalette LegacyPalette { get; } = new(new Rgba32[IndexedPalette.ColorCount]);

        public override void DrawLegacy(IndexedSurface frame) => frame.Clear(0);
    }
}
