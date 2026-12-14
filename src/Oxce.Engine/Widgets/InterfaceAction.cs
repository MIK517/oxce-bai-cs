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
/// it. The pointer is already in the screen's logical coordinates (the display's scaling is S13's and S14's), so the
/// absolute position is the event's and the relative one subtracts the handling surface's position.
/// </summary>
public sealed class InterfaceAction
{
    private InterfaceAction(InterfaceActionKind kind) => Kind = kind;

    public InterfaceActionKind Kind { get; }

    /// <summary>The mouse button (1 left, 2 middle, 3 right, as SDL numbers them); a list button rewrites it.</summary>
    public byte Button { get; internal set; }

    /// <summary>The buttons held while the pointer moves, one bit per button (<c>SDL_BUTTON(n)</c> is bit n-1).</summary>
    public uint HeldButtons { get; private init; }

    /// <summary>The key's SDL code; 0 is <c>SDLK_UNKNOWN</c>.</summary>
    public int Key { get; private init; }

    public InputKeyModifiers Modifiers { get; private init; }

    /// <summary>The pointer in logical coordinates; -1 for an action without one.</summary>
    public double PointerX { get; private init; } = -1;

    public double PointerY { get; private init; } = -1;

    /// <summary>Action::getSender: the last surface that handled the action.</summary>
    public InteractiveSurface? Sender { get; internal set; }

    /// <summary>Action::isMouseAction: set when a surface took the pointer position.</summary>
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

    public static InterfaceAction MouseMotion(double x, double y, uint heldButtons = 0) =>
        new(InterfaceActionKind.MouseMotion) { PointerX = x, PointerY = y, HeldButtons = heldButtons };

    public static InterfaceAction KeyboardKey(bool down, int key, InputKeyModifiers modifiers = InputKeyModifiers.None) =>
        new(down ? InterfaceActionKind.KeyDown : InterfaceActionKind.KeyUp) { Key = key, Modifiers = modifiers };

    /// <summary>An event no surface reacts to (Action over any other SDL event).</summary>
    public static InterfaceAction Other() => new(InterfaceActionKind.Other);

    /// <summary>The bit of <paramref name="button"/> in <see cref="HeldButtons"/> (<c>SDL_BUTTON</c>).</summary>
    public static uint ButtonMask(byte button) => button == 0 ? 0 : 1u << (button - 1);

    /// <summary>Action::setMouseAction: the pointer becomes this action's, relative to the surface at the position.</summary>
    internal void SetMouseAction(int surfaceX, int surfaceY)
    {
        _surfaceX = surfaceX;
        _surfaceY = surfaceY;
        IsMouseAction = true;
    }
}
