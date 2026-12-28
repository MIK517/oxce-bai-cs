using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The dragging of the battle's map with a mouse button (<c>battleDragScrollButton</c>), which the reference has in <c>BattlescapeState</c>
/// (<c>mapPress</c>, <c>mapOver</c>, <c>mapClick</c>, <c>mapIn</c>, <c>stopScrolling</c> and the end of <c>handle</c>). The battle's screen hooks it to its map.
/// </summary>
/// <remarks>
/// While the map is dragged the system's pointer is put back to the middle after each motion and the game's cursor is drawn where the
/// player expects it: on the place it holds, or with <c>battleDragScrollInvert</c> where the drag began. Places here are the window's pixels, as
/// <see cref="InterfaceAction.DeltaX"/> and <c>dragScrollPixelTolerance</c> are; the display's scale makes them the map's.
/// <c>touchEnabled</c>, with which the reference leaves the pointer alone, is not ported (ADR 0051).
/// </remarks>
/// <param name="map">The map.</param>
/// <param name="restoreCursor">
/// The map's cursor after an inverted drag, which hides it: <c>BattlescapeGame::setupCursor</c>, and the normal cursor when nobody acts and it is the player's turn.
/// </param>
public sealed class MapDragScroll(Map map, Action restoreCursor)
{
    private readonly Map _map = map ?? throw new ArgumentNullException(nameof(map));
    private readonly Action _restoreCursor = restoreCursor ?? throw new ArgumentNullException(nameof(restoreCursor));
    private (int X, int Y) _pointerBefore;
    private (int X, int Y) _cursor;
    private bool _cursorKept;
    private BattlePosition _offsetBefore;
    private double _movedX;
    private double _movedY;
    private bool _overThreshold;
    private uint _started;

    /// <summary><c>_isMouseScrolling</c>: the drag button is down on the map.</summary>
    public bool IsScrolling { get; private set; }

    /// <summary><c>_isMouseScrolled</c>: the pointer moved meanwhile, so the button's release is no click.</summary>
    public bool IsScrolled { get; private set; }

    private ScreenContext Context => _map.Context;

    private UiOptions Options => Context.Ui;

    private Display Display => Context.Display ?? throw new InvalidOperationException("Dragging the map needs the application's display.");

    private bool ButtonHeld => (Context.HeldButtons & InterfaceAction.ButtonMask(unchecked((byte)Options.BattleDragScrollButton))) != 0;

    // Too short in time and way to be meant as a drag.
    private bool IsClick => !_overThreshold && unchecked((int)(Context.Ticks() - _started)) <= Options.DragScrollTimeTolerance;

    /// <summary>BattlescapeState::mapPress, for a press that is not on the panel.</summary>
    public void Press(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Button != Options.BattleDragScrollButton) return;
        (IsScrolling, IsScrolled) = (true, false);
        _pointerBefore = ToWindow(Display, action);
        _offsetBefore = _map.Camera.MapOffset;
        if (!Options.BattleDragScrollInvert && !_cursorKept) (_cursor, _cursorKept) = (_pointerBefore, true);
        (_movedX, _movedY) = (0, 0);
        _overThreshold = false;
        _started = Context.Ticks();
    }

    /// <summary>BattlescapeState::mapOver: a motion with the button down moves the map.</summary>
    public void Over(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!IsScrolling || action.Kind != InterfaceActionKind.MouseMotion) return;
        if (!ButtonHeld)
        {
            ReleaseMissed(action);
            return;
        }
        // The reference keeps SDL from reporting the pointer's return to the middle; SDL3 reports it, as a motion of nothing.
        if (action.DeltaX == 0 && action.DeltaY == 0)
        {
            ShowCursor();
            return;
        }

        IsScrolled = true;
        var (width, height) = (Display.Settings.DisplayWidth, Display.Settings.DisplayHeight);
        Context.WarpMouse?.Invoke(width / 2, height / 2 - _map.IconHeight / 2);

        _movedX += action.DeltaX;
        _movedY += action.DeltaY;
        _overThreshold |= Math.Abs(_movedX) > Options.DragScrollPixelTolerance || Math.Abs(_movedY) > Options.DragScrollPixelTolerance;

        // The whole way since the press, from where the map was then.
        var camera = _map.Camera;
        var sign = Options.BattleDragScrollInvert ? -1 : 1;
        var last = camera.MapOffset;
        camera.MapOffset = _offsetBefore;
        var (scrollX, scrollY) = (sign * (int)(_movedX / Display.ScaleX), sign * (int)(_movedY / Display.ScaleY));
        camera.ScrollXY(scrollX, scrollY, true);
        var (wentX, wentY) = (camera.MapOffset.X - _offsetBefore.X, camera.MapOffset.Y - _offsetBefore.Y);
        // The way past the map's edge does not count for the way back.
        if ((scrollX, scrollY) != (wentX, wentY)) (_movedX, _movedY) = (sign * (int)(wentX * Display.ScaleX), sign * (int)(wentY * Display.ScaleY));

        if (Options.BattleDragScrollInvert)
        {
            _map.SetCursorType(CursorType.None);
        }
        else
        {
            _cursor = (Follow(_cursor.X, camera.MapOffset.X - last.X, Display.ScaleX, Display.CursorLeftBlackBand, width),
                Follow(_cursor.Y, camera.MapOffset.Y - last.Y, Display.ScaleY, Display.CursorTopBlackBand, height));
        }
        ShowCursor();
    }

    /// <summary>The start of BattlescapeState::mapClick.</summary>
    /// <returns>Whether the click was the drag's, or came during one, and is none on the map.</returns>
    public bool Click(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!IsScrolling) return false;
        if (action.Button != Options.BattleDragScrollButton)
        {
            if (ButtonHeld) return true;
            ReleaseMissed(action);
            return false;
        }
        IsScrolling = false;
        if (IsClick) IsScrolled = false;
        Stop(action);
        return IsScrolled;
    }

    /// <summary>BattlescapeState::mapIn: the pointer came to the map from the panel or another screen.</summary>
    public void In()
    {
        IsScrolling = false;
        _map.SetButtonsPressed(unchecked((byte)Options.BattleDragScrollButton), false);
    }

    /// <summary>BattlescapeState::clearMouseScrollingState.</summary>
    public void Clear() => IsScrolling = false;

    /// <summary>BattlescapeState::handle, after the surfaces had the action: the selector stays under the cursor that is drawn, not under the system's pointer.</summary>
    public void Handled()
    {
        if (!IsScrolling || Options.BattleDragScrollInvert) return;
        var (x, y) = Display.ToLogical(_cursor.X, _cursor.Y);
        _map.SetSelectorPosition((int)x, (int)y);
    }

    // The button was released where no screen heard of it.
    private void ReleaseMissed(InterfaceAction action)
    {
        if (IsClick) _map.Camera.MapOffset = _offsetBefore;
        (IsScrolling, IsScrolled) = (false, false);
        Stop(action);
    }

    // BattlescapeState::stopScrolling: the system's pointer goes where the cursor was drawn, and the action with it.
    private void Stop(InterfaceAction action)
    {
        var (x, y) = Options.BattleDragScrollInvert ? _pointerBefore : _cursor;
        Context.WarpMouse?.Invoke(x, y);
        var pointer = Display.ToLogical(x, y);
        action.MovePointer(pointer.X, pointer.Y);
        if (Options.BattleDragScrollInvert) _restoreCursor();
        else _map.SetSelectorPosition((int)pointer.X, (int)pointer.Y);
        _cursorKept = false;
    }

    private void ShowCursor()
    {
        var (x, y) = Options.BattleDragScrollInvert ? _pointerBefore : _cursor;
        var pointer = Display.ToLogical(x, y);
        Context.Screens?.Cursor.MoveTo(pointer.X, pointer.Y);
    }

    /// <summary>The place of the window's pixel that an action's pointer is on.</summary>
    internal static (int X, int Y) ToWindow(Display display, InterfaceAction action) =>
        ((int)Math.Round(action.PointerX * display.ScaleX) + display.CursorLeftBlackBand,
            (int)Math.Round(action.PointerY * display.ScaleY) + display.CursorTopBlackBand);

    // The cursor goes with the map, within the picture. The reference's Round is away from zero at a half.
    private static int Follow(int cursor, int moved, double scale, int band, int size)
    {
        var place = cursor + (int)Math.Round(moved * scale, MidpointRounding.AwayFromZero);
        var last = size - band - (int)Math.Round(scale, MidpointRounding.AwayFromZero);
        return Math.Min(Math.Max(place, band), last);
    }
}
