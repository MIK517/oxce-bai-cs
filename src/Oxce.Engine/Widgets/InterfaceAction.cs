using Oxce.Engine.Input;

namespace Oxce.Engine.Widgets;

/// <summary>The SDL events <c>InteractiveSurface::handle</c> tells apart.</summary>
public enum InterfaceActionKind
{
    MouseButtonDown,
    MouseButtonUp,
    MouseMotion,
    KeyDown,
    KeyUp,
    Other,
}

/// <summary>
/// The reference's <c>Action</c> (Action.cpp) in logical coordinates: one input event as the surfaces of a screen see
/// it. The pointer is already in the screen's logical coordinates (<see cref="ScreenApp.ToLogical"/>), so the
/// absolute position is the event's and the relative one subtracts the handling surface's position.
/// </summary>
public sealed class InterfaceAction
{
    private InterfaceAction(InterfaceActionKind kind) => Kind = kind;

    public InterfaceActionKind Kind { get; private set; }

    /// <summary>The mouse button (1 left, 2 middle, 3 right, as SDL numbers them); a list button rewrites it.</summary>
    public byte Button { get; internal set; }

    /// <summary>The buttons held while the pointer moves, one bit per button (<c>SDL_BUTTON(n)</c> is bit n-1).</summary>
    public uint HeldButtons { get; private init; }

    /// <summary>The key's SDL code; 0 is <c>SDLK_UNKNOWN</c>.</summary>
    public int Key { get; private init; }

    public InputKeyModifiers Modifiers { get; private init; }

    /// <summary>The key's character as UTF-32 (SDL 1.2's <c>keysym.unicode</c>); 0 for none. The app fills it from SDL3's text input.</summary>
    public int Unicode { get; private init; }

    /// <summary>The pointer in logical coordinates; -1 for an action without one.</summary>
    public double PointerX { get; private set; } = -1;

    public double PointerY { get; private set; } = -1;

    /// <summary>
    /// A mouse motion's <c>xrel</c> and <c>yrel</c>, in the window's pixels as SDL gives them and as <c>dragScrollPixelTolerance</c> counts them.
    /// Who moves something by them adds them up first and then divides by the display's scale (<see cref="Display.ScaleX"/>), as the
    /// reference does with <c>getXScale</c>, so that no part of a pixel is lost (ADR 0051).
    /// </summary>
    public double DeltaX { get; private init; }

    public double DeltaY { get; private init; }

    /// <summary>
    /// The host's event as it came, with the pointer in the 640x400 legacy frame: only for the top
    /// <see cref="LegacyLoopState"/>, whose client reads events instead of actions. No surface reacts to such an action.
    /// </summary>
    public GameInputEvent? Source { get; private init; }

    /// <summary>Action::getSender: the last surface that handled the action.</summary>
    public InteractiveSurface? Sender { get; internal set; }

    /// <summary>
    /// Action::isMouseAction: set when a surface took the pointer position. The reference asks whether the pointer's x is -1
    /// instead, so it takes a mouse event one pixel left of the frame for none; the port goes by the action (ADR 0049).
    /// </summary>
    public bool IsMouseAction { get; private set; }

    public double AbsoluteXMouse => IsMouseAction ? PointerX : -1;

    public double AbsoluteYMouse => IsMouseAction ? PointerY : -1;

    public double RelativeXMouse => IsMouseAction ? PointerX - _surfaceX : -1;

    public double RelativeYMouse => IsMouseAction ? PointerY - _surfaceY : -1;

    private int _surfaceX;
    private int _surfaceY;

    public static InterfaceAction MouseButton(bool down, byte button, double x, double y, uint heldButtons = 0) =>
        new(down ? InterfaceActionKind.MouseButtonDown : InterfaceActionKind.MouseButtonUp)
        {
            Button = button,
            PointerX = x,
            PointerY = y,
            HeldButtons = heldButtons,
        };

    /// <param name="deltaX">The motion's <c>xrel</c> in window pixels, with the motions a throttle skipped added.</param>
    public static InterfaceAction MouseMotion(double x, double y, uint heldButtons = 0, double deltaX = 0, double deltaY = 0) =>
        new(InterfaceActionKind.MouseMotion) { PointerX = x, PointerY = y, HeldButtons = heldButtons, DeltaX = deltaX, DeltaY = deltaY };

    /// <param name="unicode">
    /// 0 or a Unicode scalar value; a surrogate or a value past U+10FFFF, which SDL3's text input never gives, throws
    /// <see cref="ArgumentOutOfRangeException"/> (ADR 0049), where SDL 1.2's 16-bit <c>unicode</c> could carry a surrogate.
    /// </param>
    public static InterfaceAction KeyboardKey(bool down, int key, InputKeyModifiers modifiers = InputKeyModifiers.None, int unicode = 0)
    {
        if (unicode != 0 && !System.Text.Rune.IsValid(unicode))
            throw new ArgumentOutOfRangeException(nameof(unicode), unicode, "A key's character must be a Unicode scalar value.");
        return new(down ? InterfaceActionKind.KeyDown : InterfaceActionKind.KeyUp) { Key = key, Modifiers = modifiers, Unicode = unicode };
    }

    /// <summary>An event no surface reacts to (Action over any other SDL event).</summary>
    public static InterfaceAction Other() => new(InterfaceActionKind.Other);

    /// <summary>The surfaces below do not react to the event any more (<c>SDL_NOEVENT</c>).</summary>
    internal void Consume() => Kind = InterfaceActionKind.Other;

    /// <summary>The action that hands <paramref name="source"/> to a legacy client.</summary>
    internal static InterfaceAction FromEvent(in GameInputEvent source) => new(InterfaceActionKind.Other) { Source = source };

    /// <summary>The bit of <paramref name="button"/> in <see cref="HeldButtons"/> (<c>SDL_BUTTON</c>).</summary>
    public static uint ButtonMask(byte button) => button == 0 ? 0 : 1u << (button - 1);

    /// <summary>Action::setMouseAction with another place than the event's: what the handlers after this one take for the pointer's.</summary>
    internal void MovePointer(double x, double y) => (PointerX, PointerY) = (x, y);

    /// <summary>Action::setMouseAction: the pointer becomes this action's, relative to the surface at the position.</summary>
    internal void SetMouseAction(int surfaceX, int surfaceY)
    {
        _surfaceX = surfaceX;
        _surfaceY = surfaceY;
        IsMouseAction = true;
    }
}
