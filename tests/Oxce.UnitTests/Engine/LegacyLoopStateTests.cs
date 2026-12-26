using Oxce.Core.Graphics;
using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The active legacy state and the application's fixed step (Phase 8 branch 2 S3, ADR 0054).</summary>
public sealed class LegacyLoopStateTests
{
    private uint _now = 1000;

    [Fact]
    public void EachFixedStepPumpsTheHostThenTicksTheClientAndAtMostEightRun()
    {
        var (app, client) = Running();
        app.HostStep = interval => client.Log.Add($"host {interval.Ticks}");
        // The first pass starts the count.
        app.Think();
        Assert.Empty(client.Log);
        _now += 35;
        app.Think();
        Assert.Equal(["host 166666", "tick 166666", "host 166666", "tick 166666"], client.Log);
        // What is left of the time counts for the next pass.
        _now += 15;
        app.Think();
        Assert.Equal((6, 3), (client.Log.Count, app.Steps));
        _now += 5000;
        app.Think();
        Assert.Equal(11, app.Steps);
        app.Think();
        Assert.Equal(11, app.Steps);
        // Timer::gameSlowSpeed slows the geoscape's timers too.
        app.Clock.CycleSlowSpeed();
        _now += 20u * (uint)app.Clock.GameSlowSpeed;
        app.Think();
        Assert.Equal(12, app.Steps);
    }

    [Fact]
    public void AStateAboveStopsTheClientNotTheHostAndTheClientIsToldWhenItIsBack()
    {
        var (app, client) = Running();
        app.Think();
        Assert.Equal(1, client.Reveals);
        var hosts = 0;
        app.HostStep = _ => hosts++;
        var legacy = Assert.IsType<LegacyLoopState>(app.Compositor.Top);
        Assert.False(legacy.Covered);
        app.Compositor.Push(new Menu(app.Context));
        Assert.True(legacy.Covered);
        _now += 34;
        app.BeginCycle();
        app.HandleInput(Key('b'));
        app.FlushInput();
        app.Think();
        Assert.Equal((2, 0), (hosts, client.Log.Count));
        legacy.Tick(ScreenApp.FixedStep);
        Assert.Empty(client.Log);

        app.Compositor.Pop();
        app.BeginCycle();
        Assert.Equal(2, client.Reveals);
        client.Log.Clear();
        _now += 17;
        app.Think();
        Assert.Equal((3, "tick 166666"), (hosts, Assert.Single(client.Log)));
    }

    [Fact]
    public void TheClientGetsTheHostsEventsInItsFrame()
    {
        var (app, client) = Running(UserOptions.Defaults.With("displayWidth", "1280").With("displayHeight", "800"));
        app.HandleInput(GameInputEvent.PointerMotion(7, 1, 101, 41, 6, -4, 1));
        Assert.Equal((50.5f, 20.5f, 3f, -2f, 1u), Pointer(client.Events[0]));
        Assert.Equal((25, 10), (app.Compositor.Cursor.X, app.Compositor.Cursor.Y));
        // SDL3's own button number, and one event for a wheel of two and a half notches.
        app.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 1, 1279, 799, 4, 2));
        Assert.Equal((GameInputEventKind.PointerPressed, (byte)4, 639.5f, 399.5f),
            (client.Events[1].Kind, client.Events[1].PointerButton, client.Events[1].X, client.Events[1].Y));
        app.HandleInput(GameInputEvent.PointerWheel(0, 1, 20, 10, 0, 2.5f));
        Assert.Equal((GameInputEventKind.PointerWheel, 10f, 5f, 2.5f), (client.Events[2].Kind, client.Events[2].X, client.Events[2].Y, client.Events[2].DeltaY));
        // Keys at once, with their repeats and texts; the focus too.
        app.HandleInput(Key('n'));
        Assert.Equal(4, client.Events.Count);
        app.HandleInput(GameInputEvent.TextEntry(0, 1, "n"));
        app.HandleInput(Key('n', repeat: true));
        app.HandleInput(GameInputEvent.TextEntry(0, 1, "n"));
        app.HandleInput(Key('n') with { Kind = GameInputEventKind.KeyReleased });
        app.HandleInput(GameInputEvent.Simple(GameInputEventKind.FocusLost, 0, 1));
        Assert.Equal(["KeyPressed", "TextInput", "KeyPressed repeat", "TextInput", "KeyReleased", "FocusLost"],
            client.Events.Skip(3).Select(static e => e.Kind + (e.IsRepeat ? " repeat" : "")));
        Assert.False(app.Focused);
        app.FlushInput();
        Assert.Equal(9, client.Events.Count);
        // Game::run's own keys act and still reach the client.
        Assert.Equal(ScreenHostRequest.WindowModeChanged, app.HandleInput(Key(ScreenApp.ReturnKey, InputKeyModifiers.LeftAlt)));
        Assert.Equal(ScreenApp.ReturnKey, client.Events[^1].KeyCode);
        Assert.Equal(ScreenHostRequest.None, app.HandleInput(Key(ScreenApp.ReturnKey, InputKeyModifiers.LeftAlt, repeat: true)));
    }

    [Fact]
    public void AThrottledMotionKeepsItsWholeWay()
    {
        var (app, client) = Running(UserOptions.Defaults.With("oxceThrottleMouseMoveEvent", "10"));
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 10, 10, 2, 1, 0));
        Assert.Empty(client.Events);
        _now += 10;
        app.HandleInput(GameInputEvent.PointerMotion(0, 1, 15, 13, 3, 2, 0));
        Assert.Equal((15f, 13f, 5f, 3f, 0u), Pointer(Assert.Single(client.Events)));
    }

    [Fact]
    public void ANewTopGetsThePointersPositionInTheClientsFrame()
    {
        var app = NewApp(UserOptions.Defaults);
        var client = new Recorder();
        app.Display.UpdateGeoscapeScale(change: true);
        app.Display.ResetDisplay();
        app.Compositor.Push(new LegacyLoopState(app.Context, client));
        app.BeginCycle((300, 120));
        Assert.Equal((300f, 120f, 0f, 0f, 0u), Pointer(Assert.Single(client.Events)));
    }

    [Fact]
    public void TheRefreshedPointerHasTheLegacyOffsetAndTheHeldButtons()
    {
        // A base of 280x180 sits 40, 20 inside the 640x400 frame, which the window of that size shows as it is.
        var (app, client) = Running();
        (app.Display.BaseWidth, app.Display.BaseHeight) = (280, 180);
        app.Display.ResetDisplay();
        app.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 1, 300, 120, 2, 1));
        app.Compositor.Push(new Menu(app.Context));
        app.BeginCycle((300, 120));
        app.Compositor.Pop();
        client.Events.Clear();
        app.BeginCycle((300, 120));
        Assert.Equal((40, 20), app.Compositor.LegacyOffset);
        Assert.Equal((300f, 120f, 0f, 0f, 2u), Pointer(Assert.Single(client.Events)));
    }

    [Fact]
    public void TheClientIsToldTheModifiersHeldWhenTheStateAboveIsGone()
    {
        var (app, client) = Running();
        app.Compositor.Push(new Menu(app.Context));
        app.BeginCycle();
        app.HandleInput(Key(0x400000E0, InputKeyModifiers.LeftControl));
        app.Compositor.Pop();
        app.BeginCycle();
        Assert.Equal(InputKeyModifiers.LeftControl, client.Held);
    }

    [Fact]
    public void AKeyThatOpensAStateDoesNotTypeItsTextIntoIt()
    {
        var (app, client) = Running();
        var menu = new Menu(app.Context);
        client.OnInput = input =>
        {
            if (input is { Kind: GameInputEventKind.KeyPressed, KeyCode: 'n' }) app.Compositor.Push(menu);
        };
        app.HandleInput(Key('n'));
        app.HandleInput(GameInputEvent.TextEntry(0, 1, "n"));
        app.HandleInput(Key('n') with { Kind = GameInputEventKind.KeyReleased });
        app.HandleInput(Key('m'));
        app.HandleInput(GameInputEvent.TextEntry(0, 1, "m"));
        app.FlushInput();
        app.BeginCycle();
        app.FlushInput();
        Assert.Equal(["KeyUp n 0", "KeyDown m 109"], menu.Keys);
        Assert.Equal('n', (char)Assert.Single(client.Events).KeyCode);
    }

    [Fact]
    public void TheCharactersLeftOfATextWhoseFirstClosedTheStateAboveReachTheClient()
    {
        var (app, client) = Running();
        app.Compositor.Push(new Menu(app.Context) { ClosesOnKey = true });
        app.BeginCycle();
        app.HandleInput(GameInputEvent.TextEntry(0, 1, "ab"));
        app.BeginCycle();
        Assert.Equal("b", Assert.Single(client.Events, static e => e.Kind == GameInputEventKind.TextInput).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheStateLeavesWhenTheClientAsksToExit(bool byInput)
    {
        var (app, client) = Running();
        app.Think();
        if (byInput) client.OnInput = _ => client.Exit = true;
        else client.OnTick = () => client.Exit = true;
        _now += 100;
        if (byInput) app.HandleInput(Key(27));
        app.Think();
        Assert.Empty(app.Compositor.States);
        // The other steps of the pass tick nothing.
        Assert.Equal(byInput ? 0 : 1, client.Log.Count);
    }

    [Fact]
    public void AClientThatExitsUnderAStateItOpenedLeavesOnceThatIsGone()
    {
        var (app, client) = Running();
        client.OnInput = _ =>
        {
            if (client.Exit) return;
            client.Exit = true;
            app.Compositor.Push(new Menu(app.Context));
        };
        app.HandleInput(Key('x'));
        Assert.Equal(2, app.Compositor.States.Count);
        app.BeginCycle();
        app.Think();
        app.Compositor.Pop();
        app.BeginCycle();
        _now += 17;
        app.Think();
        Assert.Empty(app.Compositor.States);
    }

    [Fact]
    public void TheScreenFollowsTheClientsPaletteAndTheCursorItsNearestColours()
    {
        var (app, client) = Running();
        var first = client.Palette;
        Assert.Equal(first[77], app.Compositor.Palette[77]);
        client.Frame.Clear(40);
        Assert.Equal(40, app.Compositor.Draw().GetPixel(639, 399));

        // Four greys from white at 100, which the cursor takes; the rest is black.
        var colors = new Rgba32[IndexedPalette.ColorCount];
        Array.Fill(colors, new Rgba32(0, 0, 0));
        for (var shade = 0; shade < 4; shade++)
        {
            var grey = (byte)(255 - 48 * shade);
            colors[100 + shade] = new Rgba32(grey, grey, grey);
        }
        client.Palette = new IndexedPalette(colors);
        client.Frame.Clear(102);
        var frame = app.Compositor.Draw();
        Assert.Equal(client.Palette[102], app.Compositor.Palette[102]);
        // The same indices: nothing is remapped while the client's palette is the screen's.
        Assert.Equal(102, frame.GetPixel(639, 399));
        Assert.Equal(100, app.Compositor.Cursor.Color);
        Assert.Equal(100, app.Context.CursorColor);

        // Under another state the screen's palette is that one's.
        var menu = new Menu(app.Context);
        app.Compositor.Push(menu);
        app.BeginCycle();
        client.Palette = first;
        app.Compositor.Draw();
        Assert.Equal(100, app.Context.CursorColor);
        app.Compositor.Pop();
        app.BeginCycle();
        Assert.Equal(first[77], app.Compositor.Palette[77]);
    }

    [Fact]
    public void AStateNotYetInitialisedHasItsClientsPaletteAndDoesNotTick()
    {
        var (app, below) = Running();
        app.Think();
        var colors = new Rgba32[IndexedPalette.ColorCount];
        Array.Fill(colors, new Rgba32(9, 8, 7));
        var client = new Recorder { Palette = new IndexedPalette(colors) };
        var state = new LegacyLoopState(app.Context, client);
        // A window opened over the state in the same event takes the palette.
        Assert.Equal(new Rgba32(9, 8, 7), state.Palette[77]);
        below.OnTick = () => app.Compositor.Push(state);
        _now += 51;
        app.Think();
        // Three steps, of which the first opened it.
        Assert.Equal((1, 0), (below.Log.Count, client.Log.Count));
        app.BeginCycle();
        Assert.Equal(1, client.Reveals);
        _now += 17;
        app.Think();
        Assert.Single(client.Log);
    }

    [Fact]
    public void TheClosedCallbackRunsOnceTheStateHasLeftTheStack()
    {
        var (app, below) = Running();
        var client = new Recorder();
        var tops = new List<IIndexedLoopClient>();
        app.Compositor.Push(new LegacyLoopState(app.Context, client) { Closed = () => tops.Add(((LegacyLoopState)app.Compositor.Top!).Client) });
        app.BeginCycle();
        client.OnInput = _ => client.Exit = true;
        app.HandleInput(Key('x'));
        Assert.Same(below, Assert.Single(tops));
    }

    [Fact]
    public void AClientsFrameOfAnotherSizeIsCopiedToTheTopLeft()
    {
        var app = NewApp(UserOptions.Defaults);
        var client = new Recorder { Frame = new IndexedSurface(320, 200) };
        client.Frame.Clear(3);
        // Colour 0 is copied as well.
        client.Frame.SetPixel(5, 5, 0);
        var frame = new IndexedSurface(LegacyScreenState.FrameWidth, LegacyScreenState.FrameHeight);
        frame.Clear(7);
        new LegacyLoopState(app.Context, client).DrawLegacy(frame);
        Assert.Equal((3, 0, 3, 7, 7), (frame.GetPixel(0, 0), frame.GetPixel(5, 5), frame.GetPixel(319, 199), frame.GetPixel(320, 199), frame.GetPixel(319, 200)));
    }

    // BattlescapeState::resize: a scale that divides the screen follows the window, a fixed one stays, and a state without a hook leaves the base alone.
    [Theory]
    [InlineData(DisplayScaleType.Screen, true, 900, 500, 100, 50)]
    [InlineData(DisplayScaleType.ScreenDiv2, true, 450, 250, 50, 25)]
    [InlineData(DisplayScaleType.Scale2X, true, 640, 400, 0, 0)]
    [InlineData(DisplayScaleType.Screen, false, 800, 450, 0, 0)]
    public void AStateOfTheBattleTakesTheBaseResolutionOfTheResizedWindow(DisplayScaleType scale, bool battle, int width, int height, int deltaX, int deltaY)
    {
        var (app, _) = Running(UserOptions.Defaults.With("displayWidth", "800").With("displayHeight", "450").With("allowResize", "true")
            .With("battlescapeScale", ((int)scale).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        app.Display.UpdateBattlescapeScale(change: false);
        app.Display.UseBase(static display => display.BattlescapeBase);
        var above = new Menu(app.Context);
        Func<Display, (int, int)?>? resized = battle ? static display => display.ResizedBattlescapeBase : null;
        // Two of the battle's screens, as the inventory over the battlescape: the base changes once and what is above both moves by it.
        LegacyLoopState[] states = [.. Enumerable.Range(0, 2).Select(_ => new LegacyLoopState(app.Context, new Recorder()) { ResizedBase = resized })];
        app.Display.Resize(900, 500, [.. app.Compositor.States, .. states, above]);
        Assert.Equal((width, height, (deltaX, deltaY)), (app.Context.BaseWidth, app.Context.BaseHeight, above.Moved));
    }

    [Fact]
    public void TheCursorTakesTheShadesNearestToTheGeoscapeCursorsInItsPalette()
    {
        var content = ScreenHarness.PublicContent;
        var app = new ScreenApp(content, UserOptions.Defaults, () => _now);
        // The four shades from white at 100, the geoscape cursor's own at 200.
        var colors = new Rgba32[IndexedPalette.ColorCount];
        Array.Fill(colors, new Rgba32(1, 2, 3));
        for (var shade = 0; shade < 4; shade++)
        {
            var grey = (byte)(255 - 48 * shade);
            colors[100 + shade] = new Rgba32(grey, grey, grey);
            colors[200 + shade] = content.GetPalette("PAL_GEOSCAPE").Colors[content.Constants.GeoscapeCursor + shade];
        }
        app.Compositor.Push(new LegacyLoopState(app.Context, new Recorder { Palette = new IndexedPalette(colors) }));
        app.BeginCycle();
        Assert.Equal((200, 200), (app.Compositor.Cursor.Color, app.Context.CursorColor));
    }

    private static (float X, float Y, float DeltaX, float DeltaY, uint Buttons) Pointer(GameInputEvent input)
    {
        Assert.Equal(GameInputEventKind.PointerMoved, input.Kind);
        return (input.X, input.Y, input.DeltaX, input.DeltaY, input.PointerButtons);
    }

    private static GameInputEvent Key(uint key, InputKeyModifiers modifiers = InputKeyModifiers.None, bool repeat = false) =>
        GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, key, modifiers, repeat);

    private (ScreenApp App, Recorder Client) Running(UserOptions? options = null)
    {
        var app = NewApp(options ?? UserOptions.Defaults);
        app.Display.UpdateGeoscapeScale(change: true);
        app.Display.ResetDisplay();
        var client = new Recorder();
        app.Compositor.Push(new LegacyLoopState(app.Context, client));
        app.BeginCycle();
        client.Events.Clear();
        return (app, client);
    }

    private ScreenApp NewApp(UserOptions options) => new(RuntimePresentationContent.Empty, options, () => _now);

    private sealed class Menu(ScreenContext context) : ScreenState(context)
    {
        public List<string> Keys { get; } = [];

        public bool ClosesOnKey { get; init; }

        public (int X, int Y) Moved { get; private set; }

        public override void Resize(ref int deltaX, ref int deltaY) => Moved = (deltaX, deltaY);

        public override void Handle(InterfaceAction action)
        {
            if (action.Kind is not (InterfaceActionKind.KeyDown or InterfaceActionKind.KeyUp)) return;
            Keys.Add($"{action.Kind} {(char)action.Key} {action.Unicode}");
            if (ClosesOnKey) PopState();
        }
    }

    private sealed class Recorder : IIndexedLoopClient, IRevealedScreen
    {
        public List<string> Log { get; } = [];

        public List<GameInputEvent> Events { get; } = [];

        public Action<GameInputEvent>? OnInput { get; set; }

        public Action? OnTick { get; set; }

        public bool Exit { get; set; }

        public int Reveals { get; private set; }

        public IndexedSurface Frame { get; init; } = new(LegacyScreenState.FrameWidth, LegacyScreenState.FrameHeight);

        public IndexedPalette Palette { get; set; } = IndexedPalette.CreateGrayscale();

        public long PresentationRevision => 0;

        public bool ExitRequested => Exit;

        public void HandleInput(in GameInputEvent input)
        {
            Events.Add(input);
            OnInput?.Invoke(input);
        }

        public void Tick(TimeSpan fixedInterval)
        {
            Log.Add($"tick {fixedInterval.Ticks}");
            OnTick?.Invoke();
        }

        public InputKeyModifiers Held { get; private set; }

        public void Revealed() => Reveals++;

        public void Revealed(InputKeyModifiers held)
        {
            Held = held;
            Revealed();
        }
    }
}
