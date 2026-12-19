using Oxce.Engine.Input;

namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>InteractiveSurface</c> (InteractiveSurface.cpp): a surface that turns a screen's actions into
/// presses, releases, clicks, hovers and key presses and calls the handlers hooked to them. A handler is a delegate
/// bound to its screen, where the reference calls a member of the state it is handed.
/// </summary>
public class InteractiveSurface : Surface
{
    /// <summary>The key a handler for any key is hooked to (<c>SDLK_ANY</c>).</summary>
    public const int AnyKey = -1;

    /// <summary>SDL_BUTTON_LEFT.</summary>
    public const byte LeftButton = 1;

    /// <summary>SDL_BUTTON_RIGHT.</summary>
    public const byte RightButton = 3;

    private const int ButtonCount = 7;
    private const InputKeyModifiers BlockingModifiers = InputKeyModifiers.Control | InputKeyModifiers.Alt | InputKeyModifiers.Shift;

    private readonly Dictionary<byte, Action<InterfaceAction>> _click = [];
    private readonly Dictionary<byte, Action<InterfaceAction>> _press = [];
    private readonly Dictionary<byte, Action<InterfaceAction>> _release = [];
    private readonly Dictionary<int, Action<InterfaceAction>> _keyPress = [];
    private readonly Dictionary<int, Action<InterfaceAction>> _keyRelease = [];
    private Action<InterfaceAction>? _in;
    private Action<InterfaceAction>? _over;
    private Action<InterfaceAction>? _out;
    private uint _buttonsPressed;
    private bool _listButton;

    public InteractiveSurface(int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
    }

    public bool IsHovered { get; private set; }

    /// <summary>Whether key events reach the surface (InteractiveSurface::isFocused); focused from the start.</summary>
    public bool IsFocused { get; private set; } = true;

    public string Tooltip { get; set; } = string.Empty;

    /// <summary>InteractiveSurface::setTFTDMode: the alternate form uses a colour table instead of an inversion.</summary>
    public bool TftdMode { get; set; }

    /// <summary>InteractiveSurface::setVisible: a surface hidden this way is unpressed.</summary>
    public override void SetVisible(bool visible)
    {
        base.SetVisible(visible);
        if (!Visible) Unpress();
    }

    /// <summary>InteractiveSurface::handle.</summary>
    public virtual void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!Visible || Hidden) return;

        action.Sender = this;
        if (action.Kind is InterfaceActionKind.MouseButtonDown or InterfaceActionKind.MouseButtonUp or InterfaceActionKind.MouseMotion)
            action.SetMouseAction(X, Y);

        if (action.IsMouseAction)
        {
            if (action.AbsoluteXMouse >= X && action.AbsoluteXMouse < X + Width
                && action.AbsoluteYMouse >= Y && action.AbsoluteYMouse < Y + Height)
            {
                if (!IsHovered)
                {
                    IsHovered = true;
                    MouseIn(action);
                }
                if (_listButton && action.Kind == InterfaceActionKind.MouseMotion)
                {
                    // SDL_GetMouseState: the buttons held now.
                    _buttonsPressed = action.HeldButtons;
                    for (byte button = 1; button <= ButtonCount; button++)
                    {
                        if (IsButtonPressed(button))
                        {
                            action.Button = button;
                            MousePress(action);
                        }
                    }
                }
                MouseOver(action);
            }
            else if (IsHovered)
            {
                IsHovered = false;
                MouseOut(action);
                if (_listButton && action.Kind == InterfaceActionKind.MouseMotion)
                {
                    for (byte button = 1; button <= ButtonCount; button++)
                    {
                        if (IsButtonPressed(button)) SetButtonPressed(button, false);
                        action.Button = button;
                        MouseRelease(action);
                    }
                }
            }
        }

        if (action.Kind == InterfaceActionKind.MouseButtonDown)
        {
            if (IsHovered && !IsButtonPressed(action.Button))
            {
                SetButtonPressed(action.Button, true);
                MousePress(action);
            }
        }
        else if (action.Kind == InterfaceActionKind.MouseButtonUp)
        {
            if (IsButtonPressed(action.Button))
            {
                SetButtonPressed(action.Button, false);
                MouseRelease(action);
                if (IsHovered) MouseClick(action);
            }
        }

        if (IsFocused)
        {
            if (action.Kind == InterfaceActionKind.KeyDown) KeyboardPress(action);
            else if (action.Kind == InterfaceActionKind.KeyUp) KeyboardRelease(action);
        }
    }

    /// <summary>InteractiveSurface::setFocus; <paramref name="modal"/> is for the widgets that take the screen's modal.</summary>
    public virtual void SetFocus(bool focus, bool modal = false) => IsFocused = focus;

    /// <summary>InteractiveSurface::unpress: a pressed surface gets a left-button release with no pointer.</summary>
    public virtual void Unpress()
    {
        if (!IsButtonPressed()) return;
        _buttonsPressed = 0;
        MouseRelease(InterfaceAction.MouseButton(false, 1, 0, 0));
    }

    /// <summary>Hooks a click of <paramref name="button"/> (0 for any); a null handler unhooks it.</summary>
    public void OnMouseClick(Action<InterfaceAction>? handler, byte button = 1) => Hook(_click, button, handler);

    public void OnMousePress(Action<InterfaceAction>? handler, byte button = 0) => Hook(_press, button, handler);

    public void OnMouseRelease(Action<InterfaceAction>? handler, byte button = 0) => Hook(_release, button, handler);

    public void OnMouseIn(Action<InterfaceAction>? handler) => _in = handler;

    public void OnMouseOver(Action<InterfaceAction>? handler) => _over = handler;

    public void OnMouseOut(Action<InterfaceAction>? handler) => _out = handler;

    /// <summary>Hooks a press of <paramref name="key"/> (<see cref="AnyKey"/> for any); the unknown key 0 is ignored.</summary>
    public void OnKeyboardPress(Action<InterfaceAction>? handler, int key = AnyKey)
    {
        if (key != 0) Hook(_keyPress, key, handler);
    }

    public void OnKeyboardRelease(Action<InterfaceAction>? handler, int key = AnyKey)
    {
        if (key != 0) Hook(_keyRelease, key, handler);
    }

    /// <summary>InteractiveSurface::setListButton: presses follow the held buttons as the pointer moves over it.</summary>
    public void SetListButton() => _listButton = true;

    public virtual void MousePress(InterfaceAction action) => CallButton(_press, action);

    public virtual void MouseRelease(InterfaceAction action) => CallButton(_release, action);

    public virtual void MouseClick(InterfaceAction action) => CallButton(_click, action);

    public virtual void MouseIn(InterfaceAction action) => _in?.Invoke(action);

    public virtual void MouseOver(InterfaceAction action) => _over?.Invoke(action);

    public virtual void MouseOut(InterfaceAction action) => _out?.Invoke(action);

    /// <summary>The any-key handler, then the key's own unless Ctrl, Alt or Shift is held.</summary>
    public virtual void KeyboardPress(InterfaceAction action) => CallKey(_keyPress, action);

    public virtual void KeyboardRelease(InterfaceAction action) => CallKey(_keyRelease, action);

    /// <summary>InteractiveSurface::isButtonPressed: <paramref name="button"/> 0 asks for any.</summary>
    protected bool IsButtonPressed(byte button = 0) =>
        button == 0 ? _buttonsPressed != 0 : (_buttonsPressed & InterfaceAction.ButtonMask(button)) != 0;

    /// <summary>InteractiveSurface::isButtonHandled: a handler for any button, or for <paramref name="button"/>.</summary>
    protected virtual bool IsButtonHandled(byte button = 0) =>
        _click.ContainsKey(0) || _press.ContainsKey(0) || _release.ContainsKey(0)
        || (button != 0 && (_click.ContainsKey(button) || _press.ContainsKey(button) || _release.ContainsKey(button)));

    protected void SetButtonPressed(byte button, bool pressed)
    {
        if (pressed) _buttonsPressed |= InterfaceAction.ButtonMask(button);
        else _buttonsPressed &= ~InterfaceAction.ButtonMask(button);
    }

    private static void Hook<TKey>(Dictionary<TKey, Action<InterfaceAction>> handlers, TKey key, Action<InterfaceAction>? handler)
        where TKey : notnull
    {
        if (handler is null) handlers.Remove(key);
        else handlers[key] = handler;
    }

    private static void CallButton(Dictionary<byte, Action<InterfaceAction>> handlers, InterfaceAction action)
    {
        // Looked up before either runs, as the reference finds both iterators first.
        handlers.TryGetValue(0, out var all);
        handlers.TryGetValue(action.Button, out var one);
        all?.Invoke(action);
        one?.Invoke(action);
    }

    private static void CallKey(Dictionary<int, Action<InterfaceAction>> handlers, InterfaceAction action)
    {
        handlers.TryGetValue(AnyKey, out var all);
        handlers.TryGetValue(action.Key, out var one);
        all?.Invoke(action);
        if (one is not null && (action.Modifiers & BlockingModifiers) == 0) one(action);
    }
}
