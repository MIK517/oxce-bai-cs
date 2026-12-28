using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine.Input;

namespace Oxce.Engine.Widgets;

/// <summary>Game::run's application state: how the loop runs while the window is minimised or without the focus.</summary>
public enum ScreenRunningState
{
    Running,

    /// <summary>The loop waits 100 ms between passes.</summary>
    Slowed,

    /// <summary>The loop waits 100 ms between passes and neither thinks nor draws.</summary>
    Paused,
}

/// <summary>Game::run's input (ADR 0051): the host's events turned into the actions the screens are handed.</summary>
public sealed partial class ScreenApp
{
    /// <summary>SDLK_F8 in SDL3 (Screen::handle's Alt+F8 in debug mode).</summary>
    public const uint F8Key = 0x40000041;

    // Game::run's kbFocusRun and stateRun, by pauseMode.
    private static readonly ScreenRunningState[] KeyboardFocusRun =
        [ScreenRunningState.Running, ScreenRunningState.Running, ScreenRunningState.Slowed, ScreenRunningState.Paused];

    private static readonly ScreenRunningState[] MinimizedRun =
        [ScreenRunningState.Slowed, ScreenRunningState.Paused, ScreenRunningState.Paused, ScreenRunningState.Paused];

    private readonly Func<uint> _ticks;
    private readonly LinkedList<Pending> _queued = new();
    private readonly List<Pending> _requeued = [];
    private readonly HashSet<(string Id, int Code)> _reportedKeys = [];
    private readonly List<string> _keyWarnings = [];
    private readonly List<InterfaceAction> _actions = [];
    private GameInputEvent? _heldKey;
    private ScreenState? _legacyKeyTop;
    private bool _dropText;
    private bool _keyRepeat;
    private bool _discardInput;
    private bool _stopped;
    private ScreenHostRequest _request;
    private bool _minimized;
    private uint _lastMouseMove;
    private double _throttledX;
    private double _throttledY;
    private float _wheel;

    /// <summary>The key options whose SDL 1.2 code the translation table lacks, each noted once (ADR 0051).</summary>
    public IReadOnlyList<string> KeyWarnings => _keyWarnings;

    /// <summary>Game::run's <c>runningState</c>, by <c>pauseMode</c> when the window is minimised or loses the focus.</summary>
    public ScreenRunningState RunningState { get; private set; }

    /// <summary>
    /// Game::run's <c>setVolume</c> under <c>backgroundMute</c>: <see langword="true"/> when the window is minimised or
    /// loses the focus; <see langword="false"/> when it has the focus again, whatever the option is by then, so that no
    /// game stays silent whose option was turned off meanwhile. <see cref="UseAudio"/> sets it.
    /// </summary>
    public Action<bool>? BackgroundMute { get; set; }

    /// <summary>Options::captureMouse: whether the host grabs the mouse in the window (SDL_WM_GrabInput).</summary>
    public bool MouseCaptured => Options.GetBool("captureMouse");

    private void ApplyInputOptions(UserOptions options)
    {
        Context.Keys = KeyBindings.FromOptions(options);
        foreach (var untranslated in Context.Keys.Untranslated)
        {
            if (!_reportedKeys.Add(untranslated)) continue;
            var warning = KeyBindings.Warning(untranslated);
            _keyWarnings.Add(warning);
            _diagnostics.Report(new DiagnosticEvent(KeyBindings.UntranslatedCode, DiagnosticSeverity.Warning, warning));
        }
        Context.KeyboardOn = options.GetInt("keyboardMode") switch
        {
            0 => false,
            1 => true,
            var mode => throw new NotSupportedException($"keyboardMode {mode}: only KEYBOARD_OFF (0) and KEYBOARD_ON (1) are ported; the virtual keyboard is not."),
        };
        PauseMode(options);
    }

    private static int PauseMode(UserOptions options) => options.GetInt("pauseMode") is var mode and >= 0 and <= 3
        ? mode
        : throw new NotSupportedException($"pauseMode {options.GetInt("pauseMode")}: the reference's tables have the modes 0 to 3.");

    /// <summary>
    /// The start of Game::run's cycle: the compositor's (<see cref="ScreenCompositor.BeginCycle"/>); after it initialised a
    /// new top, the mouse position refreshed to it as a motion at <paramref name="windowPointer"/> (SDL_GetMouseState, in
    /// window coordinates; the last known position without one), the top alone handling it; then the events kept since the
    /// last stack change handed out in order until the stack changes again.
    /// </summary>
    public ScreenHostRequest BeginCycle((float X, float Y)? windowPointer = null)
    {
        var initialized = Compositor.Initialized;
        Compositor.BeginCycle();
        _stopped = false;
        if (!initialized && Compositor.Initialized)
        {
            if (windowPointer is { } pointer) PointerPosition = ToLogical((int)pointer.X, (int)pointer.Y);
            var refresh = InterfaceAction.MouseMotion(PointerPosition.X, PointerPosition.Y, Context.HeldButtons);
            Compositor.Top!.Handle(refresh);
            if (!Compositor.Initialized) _stopped = true;
        }
        var request = ScreenHostRequest.None;
        while (!_stopped && _queued.First is { } first)
        {
            _queued.RemoveFirst();
            if (first.Value.Action is { } action) Send(action);
            else request |= Dispatch(first.Value.Event);
            Requeue();
        }
        return TakeRequest(request);
    }

    /// <summary>
    /// One of the host's events, as Game::run polls it (the pointer in window coordinates). After a stack change, the
    /// event is kept for <see cref="BeginCycle"/>, as the reference breaks its poll and leaves the rest in SDL's queue.
    /// <list type="bullet">
    /// <item>A resize of a fullscreen window becomes the display's size (<see cref="WindowSized"/>); in a window it is
    /// ignored without <c>allowResize</c>, and with it (unless it is the display's size already: SDL3 sends no startup
    /// resize, so no first event is skipped) resizes the display and the states and is written back. An event whose size is
    /// no longer the window's (<see cref="WindowSize"/>) is late and dropped: the desktop's, handled after leaving fullscreen,
    /// would be saved as the window's. One that brings the size the host asked for late (<see cref="WindowSized"/>) is the
    /// display's only.</item>
    /// <item>Focus and minimise events keep <see cref="Focused"/> and <see cref="RunningState"/> by <c>pauseMode</c>, and
    /// call <see cref="BackgroundMute"/> under <c>backgroundMute</c>.</item>
    /// <item>Mouse events (dropped while <see cref="ScreenCompositor.MouseActive"/> is off) set the running state back,
    /// move the <see cref="Cursor"/> and become actions with SDL 1.2's buttons: SDL3's X1 and X2 (4 and 5) are 6 and 7,
    /// and each wheel notch is a press and a release of 4 (up) or 5 (down). With <c>oxceThrottleMouseMoveEvent</c>, a
    /// motion within that many milliseconds of the first held one is skipped and its delta added to the next.</item>
    /// <item>A key press is held until the next event: SDL3's text event after it gives its character
    /// (<see cref="InterfaceAction.Unicode"/>, SDL 1.2's <c>keysym.unicode</c>), each further code point a press of
    /// <c>SDLK_UNKNOWN</c>, as does a text without a key. A repeated press (SDL3 always repeats) is dropped with its text
    /// unless a focused text edit asked for the repeat (<see cref="ScreenContext.KeyRepeat"/>). Alt+Enter
    /// toggles <c>fullscreen</c> (written back, the windowed size coming back with the window) and resets the display;
    /// Ctrl+G toggles <c>captureMouse</c>, written back; in debug mode Alt+F8 cycles the slow speed and Ctrl+U the debug
    /// interface. The keys still reach the screens.</item>
    /// <item>A <see cref="LegacyLoopState"/> on top gets the events themselves, the pointer in its frame, repeated keys and
    /// texts included; a text whose key changed the top is dropped, as SDL 1.2 has both in one event.</item>
    /// </list>
    /// </summary>
    public ScreenHostRequest HandleInput(in GameInputEvent input)
    {
        // The poll after a state emptied the queue (ScreenContext.DiscardInput). The reference drops every event; here releases,
        // motions and the window's events stay, so no button stays held and no size or quit is lost (ADR 0054).
        if (_discardInput && input.Kind is GameInputEventKind.KeyPressed or GameInputEventKind.TextInput or GameInputEventKind.PointerPressed or GameInputEventKind.PointerWheel)
            return ScreenHostRequest.None;
        if (_stopped)
        {
            _queued.AddLast(new Pending(input, null));
            return ScreenHostRequest.None;
        }
        var request = Dispatch(input);
        Requeue();
        return TakeRequest(request);
    }

    /// <summary>
    /// <see cref="HandleInput"/> for an input that is not of the host's poll (a smoke run's script): what it asks of the host is returned by
    /// the next step the host runs, or by the one it is sent in.
    /// </summary>
    public void SendInput(in GameInputEvent input) => _request |= HandleInput(input);

    // A state asks the host for something from a handler or its think: the step that ran it returns it.
    private ScreenHostRequest TakeRequest(ScreenHostRequest request)
    {
        request |= _request;
        _request = ScreenHostRequest.None;
        return request;
    }

    /// <summary>
    /// The end of the host's poll: a key press still waiting for its text is handed out without a character, and a window that did not get
    /// the size asked for in time keeps the one it has (<see cref="WindowSized"/>).
    /// </summary>
    public ScreenHostRequest FlushInput()
    {
        _discardInput = false;
        _dropText = false;
        if (!_stopped && _heldKey is { } key)
        {
            _heldKey = null;
            Send(KeyAction(key, 0));
            Requeue();
        }
        if (!_stopped) EndSizeWait();
        return TakeRequest(ScreenHostRequest.None);
    }

    private ScreenHostRequest Dispatch(in GameInputEvent input)
    {
        // A dropped repeat's text is dropped until the next key or text event, whatever comes between.
        if (input.Kind is GameInputEventKind.KeyPressed or GameInputEventKind.KeyReleased)
        {
            _dropText = false;
            _legacyKeyTop = null;
        }
        if (input.Kind != GameInputEventKind.TextInput)
        {
            if (_heldKey is { } held)
            {
                _heldKey = null;
                Send(KeyAction(held, 0));
                if (_stopped)
                {
                    _requeued.Add(new Pending(input, null));
                    return ScreenHostRequest.None;
                }
            }
        }
        switch (input.Kind)
        {
            case GameInputEventKind.WindowResized:
                if (WindowSize?.Invoke() is { } actual && actual != (input.Width, input.Height)) return ScreenHostRequest.None;
                if (Display.Settings.Fullscreen) WindowSized(input.Width, input.Height);
                else if (!TakeAskedSize(input.Width, input.Height) && Display.Settings.AllowResize &&
                         (input.Width, input.Height) != (Display.Settings.DisplayWidth, Display.Settings.DisplayHeight))
                {
                    Display.Resize(input.Width, input.Height, Compositor.States);
                    KeepWindowedSize();
                }
                return ScreenHostRequest.None;
            case GameInputEventKind.FocusGained or GameInputEventKind.FocusLost:
                Focused = input.Kind == GameInputEventKind.FocusGained;
                // The window is not told of a release while another has the keyboard.
                if (!Focused) Context.HeldKeys.Clear();
                UpdateRunningState();
                if (LegacyTop) Send(InterfaceAction.FromEvent(input));
                return ScreenHostRequest.None;
            case GameInputEventKind.WindowMinimized or GameInputEventKind.WindowRestored:
                _minimized = input.Kind == GameInputEventKind.WindowMinimized;
                UpdateRunningState();
                return ScreenHostRequest.None;
            case GameInputEventKind.PointerMoved:
                return PointerMoved(input);
            case GameInputEventKind.PointerPressed or GameInputEventKind.PointerReleased:
                PointerButton(input);
                return ScreenHostRequest.None;
            case GameInputEventKind.PointerWheel:
                PointerWheel(input);
                return ScreenHostRequest.None;
            case GameInputEventKind.KeyPressed:
                return KeyPressed(input);
            case GameInputEventKind.KeyReleased:
                Context.Modifiers = input.Modifiers;
                Context.HeldKeys.Remove(input.KeyCode);
                Send(LegacyTop ? InterfaceAction.FromEvent(input) : KeyAction(input, 0));
                return ScreenHostRequest.None;
            case GameInputEventKind.TextInput:
                TextEntered(input);
                return ScreenHostRequest.None;
            default:
                return ScreenHostRequest.None;
        }
    }

    private bool LegacyTop => Compositor.Top is LegacyLoopState;

    // A pointer event in the legacy frame's pixels: its motion too, which the old host's renderer scaled.
    private InterfaceAction LegacyPointer(in GameInputEvent input, double deltaX, double deltaY)
    {
        var fit = Placement;
        var (x, y) = fit.ToFrame((int)input.X, (int)input.Y);
        return InterfaceAction.FromEvent(input with
        {
            X = (float)x,
            Y = (float)y,
            DeltaX = (float)deltaX,
            DeltaY = (float)deltaY,
        });
    }

    private void UpdateRunningState()
    {
        var mode = PauseMode(Options);
        var running = _minimized ? MinimizedRun[mode] : !Focused ? KeyboardFocusRun[mode] : ScreenRunningState.Running;
        RunningState = running;
        var background = _minimized || !Focused;
        if (!background || Options.GetBool("backgroundMute")) BackgroundMute?.Invoke(background);
    }

    private ScreenHostRequest PointerMoved(in GameInputEvent input)
    {
        double deltaX = input.DeltaX, deltaY = input.DeltaY;
        var throttle = Options.GetInt("oxceThrottleMouseMoveEvent");
        if (throttle > 0)
        {
            var last = _ticks();
            if (_lastMouseMove == 0) _lastMouseMove = last;
            if (unchecked(last - _lastMouseMove) < (uint)throttle)
            {
                _throttledX += deltaX;
                _throttledY += deltaY;
                return ScreenHostRequest.None;
            }
            _lastMouseMove = 0;
            deltaX += _throttledX;
            deltaY += _throttledY;
            (_throttledX, _throttledY) = (0, 0);
        }
        if (!Compositor.MouseActive) return ScreenHostRequest.None;
        RunningState = ScreenRunningState.Running;
        PointerPosition = ToLogical((int)input.X, (int)input.Y);
        Context.HeldButtons = LegacyButtons(input.PointerButtons);
        var action = InterfaceAction.MouseMotion(PointerPosition.X, PointerPosition.Y, Context.HeldButtons, deltaX, deltaY);
        Compositor.Cursor.Handle(action);
        if (LegacyTop)
        {
            var fit = Placement;
            action = LegacyPointer(input, deltaX / fit.ScaleX, deltaY / fit.ScaleY);
        }
        Send(action);
        return ScreenHostRequest.None;
    }

    private void PointerButton(in GameInputEvent input)
    {
        if (!Compositor.MouseActive) return;
        RunningState = ScreenRunningState.Running;
        PointerPosition = ToLogical((int)input.X, (int)input.Y);
        var button = LegacyButton(input.PointerButton);
        var down = input.Kind == GameInputEventKind.PointerPressed;
        Context.HeldButtons = down ? Context.HeldButtons | InterfaceAction.ButtonMask(button) : Context.HeldButtons & ~InterfaceAction.ButtonMask(button);
        _actions.Add(LegacyTop
            ? LegacyPointer(input, 0, 0)
            : InterfaceAction.MouseButton(down, button, PointerPosition.X, PointerPosition.Y, Context.HeldButtons));
        SendAll();
    }

    private void PointerWheel(in GameInputEvent input)
    {
        if (!Compositor.MouseActive) return;
        RunningState = ScreenRunningState.Running;
        PointerPosition = ToLogical((int)input.X, (int)input.Y);
        if (LegacyTop)
        {
            Send(LegacyPointer(input, input.DeltaX, input.DeltaY));
            return;
        }
        _wheel += input.DeltaY;
        // A notch per whole step; SDL3's fractional (smooth) steps add up.
        while (Math.Abs(_wheel) >= 1)
        {
            var button = _wheel > 0 ? Text.WheelUp : Text.WheelDown;
            _wheel -= Math.Sign(_wheel);
            _actions.Add(InterfaceAction.MouseButton(true, button, PointerPosition.X, PointerPosition.Y, Context.HeldButtons));
            _actions.Add(InterfaceAction.MouseButton(false, button, PointerPosition.X, PointerPosition.Y, Context.HeldButtons));
        }
        SendAll();
    }

    private ScreenHostRequest KeyPressed(in GameInputEvent input)
    {
        Context.Modifiers = input.Modifiers;
        Context.HeldKeys.Add(input.KeyCode);
        if (LegacyTop)
        {
            _legacyKeyTop = Compositor.Top;
            if (input.IsRepeat)
            {
                Send(InterfaceAction.FromEvent(input));
                return ScreenHostRequest.None;
            }
        }
        else if (input.IsRepeat && !_keyRepeat)
        {
            _dropText = true;
            return ScreenHostRequest.None;
        }
        var request = ScreenHostRequest.None;
        var ctrl = (input.Modifiers & InputKeyModifiers.Control) != 0;
        var alt = (input.Modifiers & InputKeyModifiers.Alt) != 0;
        var debug = Options.GetBool("debug");
        if (debug && alt && input.KeyCode == F8Key) Clock.CycleSlowSpeed();
        if (alt && input.KeyCode == ReturnKey)
        {
            var fullscreen = !Display.Settings.Fullscreen;
            Display.Settings = fullscreen
                ? Display.Settings with { Fullscreen = true }
                : Display.Settings with { Fullscreen = false, DisplayWidth = _windowedWidth, DisplayHeight = _windowedHeight };
            Options = Options.With("fullscreen", fullscreen ? "true" : "false");
            Display.ResetDisplay();
            request |= ScreenHostRequest.WindowModeChanged;
        }
        if (ctrl && input.KeyCode == 'g')
        {
            Options = Options.With("captureMouse", MouseCaptured ? "false" : "true");
            request |= ScreenHostRequest.MouseCaptureChanged;
        }
        // Ctrl+N's notes (branch 10) and Ctrl+T's test screen (branch 11) push screens of later branches; they are not bound yet.
        else if (debug && ctrl && input.KeyCode == 'u')
        {
            Compositor.ToggleDebugUi();
        }
        if (LegacyTop) Send(InterfaceAction.FromEvent(input));
        else _heldKey = input;
        return request;
    }

    private void TextEntered(in GameInputEvent input)
    {
        if (_dropText)
        {
            _dropText = false;
            return;
        }
        if (_legacyKeyTop is { } taker && !ReferenceEquals(taker, Compositor.Top)) return;
        if (LegacyTop)
        {
            Send(InterfaceAction.FromEvent(input));
            return;
        }
        var text = input.Text ?? string.Empty;
        var held = _heldKey;
        _heldKey = null;
        var first = true;
        foreach (var rune in text.EnumerateRunes())
        {
            _actions.Add(first && held is { } key
                ? KeyAction(key, rune.Value)
                : InterfaceAction.KeyboardKey(true, 0, Context.Modifiers, rune.Value));
            first = false;
        }
        SendAll();
    }

    private static InterfaceAction KeyAction(in GameInputEvent input, int unicode) =>
        InterfaceAction.KeyboardKey(input.Kind == GameInputEventKind.KeyPressed, unchecked((int)input.KeyCode), input.Modifiers, unicode);

    private void SendAll()
    {
        for (var index = 0; index < _actions.Count; index++)
        {
            if (_stopped)
            {
                // The rest of this event's actions go before the events kept after it.
                for (var rest = index; rest < _actions.Count; rest++) _requeued.Add(new Pending(default, _actions[rest]));
                break;
            }
            Send(_actions[index]);
        }
        _actions.Clear();
    }

    // Game::run's dispatch: Screen::handle and the cursor are the app's; the top state is the compositor's.
    private void Send(InterfaceAction action)
    {
        var result = Compositor.Handle(action);
        if (result == ScreenActionResult.Handled || Compositor.States.Count == 0) return;
        _stopped = true;
        if (result == ScreenActionResult.Refused) _requeued.Add(new Pending(default, action));
    }

    // What one step held back, in its order, goes before the events already kept.
    private void Requeue()
    {
        for (var index = _requeued.Count - 1; index >= 0; index--) _queued.AddFirst(_requeued[index]);
        _requeued.Clear();
    }

    /// <summary>An SDL3 button as SDL 1.2 numbers it: 1 to 3 the same, X1 and X2 (4 and 5) and above two up, past the wheel's 4 and 5.</summary>
    public static byte LegacyButton(byte button) => button >= 4 ? unchecked((byte)(button + 2)) : button;

    /// <summary>SDL3's held-button mask as SDL 1.2's: each button's bit moved as <see cref="LegacyButton"/> moves it.</summary>
    public static uint LegacyButtons(uint buttons)
    {
        var legacy = 0u;
        for (var bit = 0; bit < 30; bit++)
        {
            if ((buttons & (1u << bit)) != 0) legacy |= InterfaceAction.ButtonMask(LegacyButton((byte)(bit + 1)));
        }
        return legacy;
    }

    private readonly record struct Pending(GameInputEvent Event, InterfaceAction? Action);
}
