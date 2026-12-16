using Oxce.Core.Options;
using Oxce.Engine.Input;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>
/// ADR 0049's transition inside a stack of 640x400 clients (<see cref="ScreenNavigator"/>): an
/// <see cref="IIndexedLoopClient"/> hosting a <see cref="ScreenCompositor"/> of its own for the context. The client below
/// it, when given, becomes the compositor's bottom as a <see cref="LegacyClientState"/>, so a popup of the layer is drawn
/// over it in the compositor's legacy frame; a frame of the base resolution (no legacy screen under the topmost full
/// screen) is drawn doubled and centred in the 640x400 frame, cut at its edges. The host's pointer, in the 640x400 frame,
/// is mapped back by the same centring and halving. The client asks to exit once no state of the layer is left.
/// </summary>
public sealed class LayerScreenClient : IIndexedLoopClient
{
    private readonly IndexedSurface _frame = new(LegacyScreenState.FrameWidth, LegacyScreenState.FrameHeight);
    private long _drawn = -1;
    private long _revision;
    private double _wheel;

    /// <param name="context">The layer's context; the compositor made here becomes its screen (<see cref="ScreenContext.Screens"/>).</param>
    /// <param name="state">The first state of the layer.</param>
    /// <param name="below">The legacy client the state is drawn over, or null for a state that fills the frame.</param>
    public LayerScreenClient(ScreenContext context, ScreenState state, IIndexedLoopClient? below = null)
    {
        Context = context ?? throw new ArgumentNullException(nameof(context));
        ArgumentNullException.ThrowIfNull(state);
        Compositor = new ScreenCompositor(context)
        {
            // The legacy host shows the system pointer: the game cursor would be a second one.
            MouseActive = false,
        };
        if (below is not null) Compositor.Push(new LegacyClientState(context, below));
        Compositor.Push(state);
        Cycle();
    }

    /// <summary>
    /// The layer's context for a legacy host (the app's composition): the content and language, the options' interface
    /// options and key map, and a display of the default settings whose base resolution is the original 320x200, which
    /// the 640x400 frame doubles (the geoscape and battlescape bases stay 320x200 until the host draws the layer itself).
    /// </summary>
    public static ScreenContext CreateContext(RuntimePresentationContent content, RuntimeLanguage language, UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var context = new ScreenContext(content, language ?? throw new ArgumentNullException(nameof(language)))
        {
            Keys = KeyBindings.FromOptions(options),
        };
        context.Ui.Apply(options);
        var display = new Display(context, new DisplaySettings())
        {
            BaseWidth = ScreenContext.OriginalWidth,
            BaseHeight = ScreenContext.OriginalHeight,
        };
        display.ResetDisplay();
        return context;
    }

    public ScreenContext Context { get; }

    public ScreenCompositor Compositor { get; }

    /// <summary>The states of the layer, bottom first, without the legacy client below.</summary>
    public IReadOnlyList<ScreenState> States => [.. Compositor.States.Where(static state => state is not LegacyClientState)];

    public IndexedSurface Frame => _frame;

    public IndexedPalette Palette => Compositor.Palette;

    public long PresentationRevision => _revision;

    public bool ExitRequested
    {
        get
        {
            // Read on every tick of the navigator: a loop, not a query.
            foreach (var state in Compositor.States)
            {
                if (state is not LegacyClientState) return false;
            }
            return true;
        }
    }

    /// <summary>Called after each input the layer handled, for the client that opened it to read what the states hold.</summary>
    public Action? Handled { get; set; }

    /// <summary>A position of the 640x400 frame in the layer's logical coordinates: less the centring, halved.</summary>
    public (double X, double Y) ToLogical(double x, double y)
    {
        var (offsetX, offsetY) = Compositor.LegacyOffset;
        return ((x - offsetX) / 2, (y - offsetY) / 2);
    }

    /// <summary>
    /// One event of the legacy host as <see cref="ScreenApp.HandleInput"/> turns it into actions, without its queue: the
    /// stack is initialised first, a repeated key press and the text events are dropped (no layer screen of the battle
    /// edits text), SDL3's buttons are SDL 1.2's and each wheel notch is a press and a release of 4 or 5.
    /// </summary>
    public void HandleInput(in GameInputEvent input)
    {
        Compositor.BeginCycle();
        switch (input.Kind)
        {
            case GameInputEventKind.PointerMoved:
                {
                    var (x, y) = ToLogical(input.X, input.Y);
                    Context.HeldButtons = ScreenApp.LegacyButtons(input.PointerButtons);
                    Send(InterfaceAction.MouseMotion(x, y, Context.HeldButtons, input.DeltaX / 2, input.DeltaY / 2));
                    break;
                }
            case GameInputEventKind.PointerPressed or GameInputEventKind.PointerReleased:
                {
                    var (x, y) = ToLogical(input.X, input.Y);
                    var button = ScreenApp.LegacyButton(input.PointerButton);
                    var down = input.Kind == GameInputEventKind.PointerPressed;
                    Context.HeldButtons = down ? Context.HeldButtons | InterfaceAction.ButtonMask(button) : Context.HeldButtons & ~InterfaceAction.ButtonMask(button);
                    Send(InterfaceAction.MouseButton(down, button, x, y, Context.HeldButtons));
                    break;
                }
            case GameInputEventKind.PointerWheel:
                {
                    var (x, y) = ToLogical(input.X, input.Y);
                    _wheel += input.DeltaY;
                    while (Math.Abs(_wheel) >= 1)
                    {
                        var button = _wheel > 0 ? Text.WheelUp : Text.WheelDown;
                        _wheel -= Math.Sign(_wheel);
                        Send(InterfaceAction.MouseButton(true, button, x, y, Context.HeldButtons));
                        Send(InterfaceAction.MouseButton(false, button, x, y, Context.HeldButtons));
                    }
                    break;
                }
            case GameInputEventKind.KeyPressed or GameInputEventKind.KeyReleased:
                Context.Modifiers = input.Modifiers;
                if (input.IsRepeat) break;
                Send(InterfaceAction.KeyboardKey(input.Kind == GameInputEventKind.KeyPressed, unchecked((int)input.KeyCode), input.Modifiers));
                break;
        }
        Handled?.Invoke();
        Redraw();
    }

    /// <summary>One pass of the host's loop: the cycle (a new top initialised) and the top's think.</summary>
    public void Tick(TimeSpan fixedInterval) => Cycle();

    private void Cycle()
    {
        Compositor.BeginCycle();
        Compositor.Think();
        Redraw();
    }

    // Game::run hands no more actions once the stack changed; the next one waits for the cycle that initialises the new top.
    private void Send(InterfaceAction action)
    {
        if (Compositor.Handle(action) == ScreenActionResult.Refused && Compositor.States.Count != 0)
        {
            Compositor.BeginCycle();
            Compositor.Handle(action);
        }
    }

    private void Redraw()
    {
        if (ExitRequested) return;
        Compositor.BeginCycle();
        var frame = Compositor.Draw();
        if (Compositor.Revision == _drawn) return;
        _drawn = Compositor.Revision;
        if (Compositor.LegacyFrame)
        {
            frame.Pixels.CopyTo(_frame.Pixels);
        }
        else
        {
            _frame.Clear();
            var (offsetX, offsetY) = Compositor.LegacyOffset;
            var target = _frame.Pixels;
            for (var ty = Math.Max(0, offsetY); ty < _frame.Height && ty < offsetY + 2 * frame.Height; ty++)
            {
                var row = frame.GetRow((ty - offsetY) / 2);
                for (var tx = Math.Max(0, offsetX); tx < _frame.Width && tx < offsetX + 2 * frame.Width; tx++)
                    target[ty * _frame.Width + tx] = row[(tx - offsetX) / 2];
            }
        }
        _revision++;
    }
}

/// <summary>
/// A legacy client below a <see cref="LayerScreenClient"/>: its frame and palette as the compositor's legacy screen. It
/// takes no input and does not think; the client is the one the layer's popup sits on.
/// </summary>
public sealed class LegacyClientState(ScreenContext context, IIndexedLoopClient client) : LegacyScreenState(context)
{
    public IIndexedLoopClient Client { get; } = client ?? throw new ArgumentNullException(nameof(client));

    public override IndexedPalette LegacyPalette => Client.Palette;

    public override void DrawLegacy(IndexedSurface frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var source = Client.Frame;
        if (source.Width == frame.Width && source.Height == frame.Height) source.Pixels.CopyTo(frame.Pixels);
        else frame.Blit(source, 0, 0, transparent: false);
    }
}
