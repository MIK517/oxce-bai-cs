using Oxce.Core.Graphics;
using Oxce.Engine;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>
/// Phase 8 branch 1 S16c: <see cref="LayerScreenClient"/>, ADR 0049's transition inside the legacy clients' stack. A full
/// screen's 320x200 frame doubled into the 640x400 frame, a popup drawn over the legacy client below in the compositor's
/// legacy frame, the pointer mapped back by the centring and the halving, keys and their repeats, and the exit once no
/// layer state is left.
/// </summary>
public sealed class LayerScreenClientTests
{
    /// <summary>A state with a 4x4 box of colour 7 at (10, 20), centred on the base, that records the logical position of each button press.</summary>
    private sealed class BoxState : ScreenState
    {
        public BoxState(ScreenContext context, bool popup) : base(context)
        {
            if (popup) ToggleScreen();
            var colors = new Rgba32[IndexedPalette.ColorCount];
            colors[7] = new Rgba32(0, 200, 0);
            // The legacy client's red has a colour of its own here, so its pixels show apart from the cleared frame.
            colors[9] = new Rgba32(200, 0, 0);
            SetStatePalette(colors, 0);
            Add(new FilledSurface(4, 4, 10, 20, 7));
            CenterAllSurfaces();
        }

        public List<(double X, double Y)> Presses { get; } = [];

        public List<int> Keys { get; } = [];

        public List<InterfaceAction> Actions { get; } = [];

        /// <summary>A state pushed by the first button press, as a button that opens a window does.</summary>
        public ScreenState? PushOnPress { get; set; }

        public override void Handle(InterfaceAction action)
        {
            base.Handle(action);
            Actions.Add(action);
            if (action.Kind == InterfaceActionKind.MouseButtonDown && PushOnPress is { } next)
            {
                PushOnPress = null;
                Context.Screens!.Push(next);
            }
            if (action.Kind == InterfaceActionKind.MouseButtonDown) Presses.Add((action.PointerX, action.PointerY));
            if (action.Kind == InterfaceActionKind.KeyDown) Keys.Add(action.Key);
        }
    }

    private sealed class FilledSurface : Surface
    {
        public FilledSurface(int width, int height, int x, int y, byte color) : base(width, height, x, y) => Buffer!.Clear(color);
    }

    /// <summary>A legacy client whose frame (640x400 unless given) is colour 3 (a red) of its own palette.</summary>
    private sealed class RedClient : IIndexedLoopClient
    {
        public RedClient(int width = 640, int height = 400)
        {
            Frame = new IndexedSurface(width, height);
            Frame.Clear(3);
            var colors = new Rgba32[IndexedPalette.ColorCount];
            colors[3] = new Rgba32(200, 0, 0);
            Palette = new IndexedPalette(colors);
        }

        public IndexedSurface Frame { get; }

        public IndexedPalette Palette { get; }

        public long PresentationRevision => 0;

        public bool ExitRequested => false;

        public int Inputs { get; private set; }

        public void HandleInput(in GameInputEvent input) => Inputs++;

        public void Tick(TimeSpan fixedInterval)
        {
        }
    }

    private static GameInputEvent Press(float x, float y) =>
        GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x, y, 1, 1);

    [Fact]
    public void AFullScreenIsDrawnDoubledAndTheFramesPointerIsHalvedBack()
    {
        var context = ScreenHarness.BattleLayer();
        var state = new BoxState(context, popup: false);
        var client = new LayerScreenClient(context, state, new RedClient());
        // The legacy client below is not drawn: the full screen is the first drawn state, a 320x200 frame doubled into 640x400.
        Assert.False(client.Compositor.LegacyFrame);
        Assert.Equal((640, 400), (client.Frame.Width, client.Frame.Height));
        Assert.Same(client.Compositor.Palette, client.Palette);
        for (var y = 38; y < 50; y++)
            for (var x = 18; x < 30; x++)
                Assert.True((x is >= 20 and < 28 && y is >= 40 and < 48 ? 7 : 0) == client.Frame.GetPixel(x, y), $"pixel ({x}, {y})");
        // A press at (21, 41) of the frame is (10.5, 20.5) of the layer.
        client.HandleInput(Press(21, 41));
        Assert.Equal((10.5, 20.5), Assert.Single(state.Presses));
        Assert.Equal((10.5, 20.5), client.ToLogical(21, 41));
        // SDL3's fractions of a pixel are cut, as SDL 1.2 has none.
        client.HandleInput(Press(21.9f, 41.4f));
        Assert.Equal((10.5, 20.5), state.Presses[^1]);
        Assert.False(client.ExitRequested);
        Assert.Equal([state], client.States);
    }

    [Fact]
    public void APopupIsDrawnOverTheLegacyClientBelowInItsPalette()
    {
        var context = ScreenHarness.BattleLayer();
        var below = new RedClient();
        var state = new BoxState(context, popup: true);
        var client = new LayerScreenClient(context, state, below);
        Assert.True(client.Compositor.LegacyFrame);
        // The legacy client's red is the nearest colour of the popup's palette; the box is doubled over it.
        var red = ScreenCompositor.NearestColorTable(below.Palette, client.Palette)[3];
        Assert.Equal(red, client.Frame.GetPixel(0, 0));
        Assert.Equal(red, client.Frame.GetPixel(639, 399));
        Assert.Equal(7, client.Frame.GetPixel(20, 40));
        Assert.Equal(7, client.Frame.GetPixel(27, 47));
        Assert.Equal(red, client.Frame.GetPixel(28, 48));
        // The legacy client takes no input while the layer is above it.
        client.HandleInput(Press(30, 30));
        Assert.Equal(0, below.Inputs);
        Assert.Equal((15, 15), Assert.Single(state.Presses));
    }

    [Fact]
    public void AWiderBaseIsCentredAndCutAtTheFramesEdges()
    {
        var context = ScreenHarness.BattleLayer();
        (context.Display!.BaseWidth, context.Display.BaseHeight) = (400, 200);
        context.Display.ResetDisplay();
        var state = new BoxState(context, popup: false);
        var client = new LayerScreenClient(context, state);
        // The 800-pixel-wide doubled frame is cut 80 pixels on each side; the box, centred by 40, is at (50, 20) of the layer.
        Assert.Equal((-80, 0), client.Compositor.LegacyOffset);
        Assert.Equal(7, client.Frame.GetPixel(2 * 50 - 80, 40));
        Assert.Equal(0, client.Frame.GetPixel(2 * 50 - 81, 40));
        client.HandleInput(Press(20, 40));
        Assert.Equal((50, 20), Assert.Single(state.Presses));
    }

    [Fact]
    public void ButtonsAndTheWheelAreSdl12sAndMotionIsHalved()
    {
        var context = ScreenHarness.BattleLayer();
        var state = new BoxState(context, popup: true);
        var client = new LayerScreenClient(context, state, new RedClient());
        // SDL3's button 4 (X1) is SDL 1.2's 6, after the wheel's 4 and 5, in the press and in the held mask.
        client.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, 40, 60, 4, 1));
        var press = Assert.Single(state.Actions);
        Assert.Equal((InterfaceActionKind.MouseButtonDown, (byte)6, InterfaceAction.ButtonMask(6)), (press.Kind, press.Button, press.HeldButtons));
        state.Actions.Clear();
        client.HandleInput(GameInputEvent.PointerMotion(0, 0, 42, 64, 2, 4, 1u << 3));
        var motion = Assert.Single(state.Actions);
        Assert.Equal((InterfaceActionKind.MouseMotion, 21.0, 32.0, 1.0, 2.0, InterfaceAction.ButtonMask(6)), (motion.Kind, motion.PointerX, motion.PointerY, motion.DeltaX, motion.DeltaY, motion.HeldButtons));
        state.Actions.Clear();
        client.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerReleased, 0, 0, 40, 60, 4, 1));
        Assert.Equal((InterfaceActionKind.MouseButtonUp, (byte)6, 0u), (state.Actions[0].Kind, state.Actions[0].Button, state.Actions[0].HeldButtons));
        state.Actions.Clear();
        // Each whole wheel notch is a press and a release of 4 (up) or 5 (down); a half notch waits for the next.
        client.HandleInput(GameInputEvent.PointerWheel(0, 0, 40, 60, 0, 1.5f));
        client.HandleInput(GameInputEvent.PointerWheel(0, 0, 40, 60, 0, 0.5f));
        client.HandleInput(GameInputEvent.PointerWheel(0, 0, 40, 60, 0, -1));
        Assert.Equal(
            [(InterfaceActionKind.MouseButtonDown, Text.WheelUp), (InterfaceActionKind.MouseButtonUp, Text.WheelUp),
             (InterfaceActionKind.MouseButtonDown, Text.WheelUp), (InterfaceActionKind.MouseButtonUp, Text.WheelUp),
             (InterfaceActionKind.MouseButtonDown, Text.WheelDown), (InterfaceActionKind.MouseButtonUp, Text.WheelDown)],
            state.Actions.Select(static action => (action.Kind, action.Button)));
        Assert.All(state.Actions, static action => Assert.Equal((20.0, 30.0), (action.PointerX, action.PointerY)));
    }

    [Fact]
    public void AnActionAfterAStackChangeInTheSameEventReachesTheNewTop()
    {
        var context = ScreenHarness.BattleLayer();
        var state = new BoxState(context, popup: true);
        var client = new LayerScreenClient(context, state, new RedClient());
        var opened = new BoxState(context, popup: true);
        state.PushOnPress = opened;
        // A wheel notch is a press and a release in one host event: the press opens a window, and the release, refused by
        // the changed stack, reaches the window once the cycle has initialised it (Game::run's next poll).
        client.HandleInput(GameInputEvent.PointerWheel(0, 0, 40, 60, 0, 1));
        Assert.Equal([InterfaceActionKind.MouseButtonDown], state.Actions.Select(static action => action.Kind));
        Assert.Equal([InterfaceActionKind.MouseButtonUp], opened.Actions.Select(static action => action.Kind));
    }

    [Fact]
    public void ALegacyFrameOfAnotherSizeIsBlittedAtTheTopLeftUnderAPopup()
    {
        var context = ScreenHarness.BattleLayer();
        var below = new RedClient(320, 200);
        var client = new LayerScreenClient(context, new BoxState(context, popup: true), below);
        var red = ScreenCompositor.NearestColorTable(below.Palette, client.Palette)[3];
        Assert.Equal(9, red);
        Assert.Equal(red, client.Frame.GetPixel(319, 199));
        Assert.NotEqual(red, client.Frame.GetPixel(320, 200));
    }

    [Fact]
    public void TheRevisionMovesOnlyWithTheFrameOrThePalette()
    {
        // The host uploads and presents a frame per revision: a window that stands still asks for none.
        var context = ScreenHarness.BattleLayer();
        var state = new BoxState(context, popup: true);
        var below = new RedClient();
        var client = new LayerScreenClient(context, state, below);
        client.Tick(TimeSpan.Zero);
        var still = client.PresentationRevision;
        client.Tick(TimeSpan.Zero);
        client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, 'k', InputKeyModifiers.None));
        Assert.Equal(still, client.PresentationRevision);

        // The client below changes.
        below.Frame.SetPixel(0, 0, 0);
        client.Tick(TimeSpan.Zero);
        Assert.Equal(still + 1, client.PresentationRevision);
        Assert.NotEqual(client.Frame.GetPixel(0, 0), client.Frame.GetPixel(1, 0));

        // Only the palette changes: the same indices are other colours.
        state.SetStatePalette([new Rgba32(0, 0, 250)], 7);
        context.ScreenPalette!(state.Palette);
        client.Tick(TimeSpan.Zero);
        Assert.Equal((still + 2, new Rgba32(0, 0, 250)), (client.PresentationRevision, client.Palette[7]));
    }

    [Fact]
    public void KeysReachTheTopWithoutTheirRepeatsAndTheClientExitsWhenNoLayerStateIsLeft()
    {
        var context = ScreenHarness.BattleLayer();
        var state = new BoxState(context, popup: true);
        var client = new LayerScreenClient(context, state, new RedClient());
        var handled = 0;
        client.Handled = () => handled++;
        client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, 'k', InputKeyModifiers.None));
        client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, 'k', InputKeyModifiers.None) with { IsRepeat = true });
        client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyReleased, 0, 0, 0, 'k', InputKeyModifiers.None));
        Assert.Equal(['k'], state.Keys);
        Assert.Equal(3, handled);
        // The state pops itself: only the legacy client is left, so the client asks to leave the stack.
        context.Screens!.Pop();
        Assert.True(client.ExitRequested);
        Assert.Empty(client.States);
        var navigator = new ScreenNavigator();
        var below = new RedClient();
        navigator.Push(below);
        var popup = new BoxState(context, popup: true);
        var layer = new LayerScreenClient(context, popup, below);
        navigator.Push(layer);
        context.Screens!.Pop();
        navigator.Tick(TimeSpan.Zero);
        Assert.Same(below, navigator.Top);
    }
}
