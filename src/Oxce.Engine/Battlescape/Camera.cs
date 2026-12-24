using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>Options::battleEdgeScroll (<c>ScrollType</c>).</summary>
public enum BattleEdgeScroll
{
    None,

    /// <summary>The map scrolls while the left button is held at the edge.</summary>
    Trigger,

    /// <summary>The map scrolls while the pointer is at the edge.</summary>
    Auto,
}

/// <summary>
/// The reference's <c>Camera</c> (Camera.cpp): where the battle's map is on the screen, which level is shown, and the scrolling by the
/// screen's edge and the keys. Positions on the screen are logical, of the battlescape's base resolution. This is per-player client
/// state and no part of the battle.
/// </summary>
/// <remarks>
/// <see cref="Up"/>, <see cref="Down"/>, <see cref="SetViewLevel"/> and <see cref="CenterOnPosition"/> call the map's <see cref="Map.Draw"/>, which does
/// nothing unless the map is invalid already. So, as in the reference, a new level is seen with the next frame of the tiles' animation or
/// the next move of the selector.
/// </remarks>
public sealed class Camera
{
    /// <summary>How near the edge the pointer scrolls the map.</summary>
    public const int ScrollBorder = 5;

    /// <summary>How near a corner it scrolls the map diagonally.</summary>
    public const int ScrollDiagonalEdge = 60;

    private const int VoxelsAcross = 16;
    private const int VoxelsUp = 24;

    private readonly Map _map;
    private readonly WidgetTimer _mouseTimer;
    private readonly WidgetTimer _keyTimer;
    private readonly int _spriteWidth;
    private readonly int _spriteHeight;
    private int _screenWidth;
    private int _screenHeight;
    private int _visibleMapHeight;
    private BattlePosition _offset = new(-250, 250, 0);
    private BattlePosition _center;
    private int _mouseX;
    private int _mouseY;
    private int _keyX;
    private int _keyY;
    private bool _triggered;

    /// <param name="spriteWidth">The width of a map sprite.</param>
    /// <param name="spriteHeight">The height of a map sprite.</param>
    /// <param name="mapSizeX">The map's size.</param>
    /// <param name="mapSizeY">The map's size.</param>
    /// <param name="mapSizeZ">The map's levels.</param>
    /// <param name="map">The map widget, whose size is the screen's.</param>
    /// <param name="mouseTimer">Runs while the mouse scrolls; the map thinks it.</param>
    /// <param name="keyTimer">Runs while the keys scroll.</param>
    internal Camera(int spriteWidth, int spriteHeight, int mapSizeX, int mapSizeY, int mapSizeZ, Map map, WidgetTimer mouseTimer, WidgetTimer keyTimer)
    {
        (_spriteWidth, _spriteHeight) = (spriteWidth, spriteHeight);
        (MapSizeX, MapSizeY, MapSizeZ) = (mapSizeX, mapSizeY, mapSizeZ);
        (_map, _mouseTimer, _keyTimer) = (map, mouseTimer, keyTimer);
        Resize();
    }

    public int MapSizeX { get; }

    public int MapSizeY { get; }

    public int MapSizeZ { get; }

    /// <summary>Camera::getViewLevel: the level shown.</summary>
    public int ViewLevel => _offset.Z;

    /// <summary>Camera::getMapOffset and setMapOffset: where the map's top corner is on the screen, and as Z the level shown.</summary>
    public BattlePosition MapOffset
    {
        get => _offset;
        set => _offset = value;
    }

    /// <summary>Camera::getCenterPosition: the tile in the middle of what the panel leaves of the screen, on the level shown; X and Y may lie one tile outside the map.</summary>
    public BattlePosition CenterPosition => _center with { Z = _offset.Z };

    /// <summary>Camera::getShowAllLayers: every level is drawn, not only those up to the one shown.</summary>
    public bool ShowAllLayers { get; private set; }

    /// <summary>Camera::getShowSingleLayer: only the level shown is drawn.</summary>
    public bool ShowSingleLayer { get; private set; }

    /// <summary>Whether the screen's edge scrolls the map now.</summary>
    public bool IsMouseScrolling => _mouseTimer.IsRunning;

    /// <summary>Whether the keys scroll the map now.</summary>
    public bool IsKeyScrolling => _keyTimer.IsRunning;

    private UiOptions Options => _map.Context.Ui;

    // SDL_GetMouseState & SDL_BUTTON(Options::battleDragScrollButton).
    private bool DragButtonHeld => (_map.Context.HeldButtons & InterfaceAction.ButtonMask(unchecked((byte)Options.BattleDragScrollButton))) != 0;

    /// <summary>Camera::mousePress: a left press starts the triggered edge scroll; otherwise the wheel changes the level, not while the middle button drags the map.</summary>
    public void MousePress(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Button == InteractiveSurface.LeftButton && Options.BattleEdgeScroll == (int)BattleEdgeScroll.Trigger)
        {
            _triggered = true;
            MouseOver(action);
        }
        else if (Options.BattleDragScrollButton != MiddleButton || !DragButtonHeld)
        {
            if (action.Button == Text.WheelUp) Up();
            else if (action.Button == Text.WheelDown) Down();
        }
    }

    /// <summary>Camera::mouseRelease: the left button ends the triggered edge scroll, and at the edge the release is no click on the map.</summary>
    public void MouseRelease(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Button != InteractiveSurface.LeftButton || Options.BattleEdgeScroll != (int)BattleEdgeScroll.Trigger) return;
        (_mouseX, _mouseY) = (0, 0);
        _mouseTimer.Stop();
        _triggered = false;
        var (x, y) = (action.AbsoluteXMouse, action.AbsoluteYMouse);
        if ((x < ScrollBorder && x > 0) || x > _screenWidth - ScrollBorder || (y < ScrollBorder && y > 0) || y > _screenHeight - ScrollBorder)
        {
            action.Button = 0;
        }
    }

    /// <summary>Camera::mouseOver: near an edge the map scrolls, diagonally near a corner.</summary>
    public void MouseOver(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_map.CursorType == CursorType.None) return;
        if (Options.BattleEdgeScroll != (int)BattleEdgeScroll.Auto && !_triggered) return;

        // The reference compares the window's pixels with the scaled edges.
        var (x, y) = (action.AbsoluteXMouse, action.AbsoluteYMouse);
        var speed = Options.BattleScrollSpeed;
        if (x < ScrollBorder && x >= 0)
        {
            _mouseX = speed;
            _mouseY = y < ScrollDiagonalEdge && y >= 0 ? speed / 2 : y > _screenHeight - ScrollDiagonalEdge ? -speed / 2 : 0;
        }
        else if (x > _screenWidth - ScrollBorder)
        {
            _mouseX = -speed;
            _mouseY = y <= ScrollDiagonalEdge && y >= 0 ? speed / 2 : y > _screenHeight - ScrollDiagonalEdge ? -speed / 2 : 0;
        }
        else if (x != 0)
        {
            _mouseX = 0;
        }

        if (y < ScrollBorder && y >= 0) ScrollVertically(speed);
        else if (y > _screenHeight - ScrollBorder) ScrollVertically(-speed);
        else if (y != 0 && _mouseX == 0) _mouseY = 0;

        StartOrStop(_mouseTimer, _keyTimer, _mouseX != 0 || _mouseY != 0);

        void ScrollVertically(int vertical)
        {
            _mouseY = vertical;
            if (x < ScrollDiagonalEdge && x >= 0) _mouseX = speed;
            else if (x > _screenWidth - ScrollDiagonalEdge) _mouseX = -speed;
            else return;
            _mouseY /= 2;
        }
    }

    /// <summary>Camera::keyboardPress: a scroll key scrolls the map while it is held.</summary>
    public void KeyboardPress(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        ScrollKey(action, Options.BattleScrollSpeed);
    }

    /// <summary>Camera::keyboardRelease.</summary>
    public void KeyboardRelease(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        ScrollKey(action, 0);
    }

    private void ScrollKey(InterfaceAction action, int speed)
    {
        if (_map.CursorType == CursorType.None) return;
        var keys = _map.Context.Keys;
        if (keys.Is(action, "keyBattleLeft")) _keyX = speed;
        else if (keys.Is(action, "keyBattleRight")) _keyX = -speed;
        else if (keys.Is(action, "keyBattleUp")) _keyY = speed;
        else if (keys.Is(action, "keyBattleDown")) _keyY = -speed;
        StartOrStop(_keyTimer, _mouseTimer, _keyX != 0 || _keyY != 0);
    }

    // A timer does not start while the other runs or the map is dragged.
    private void StartOrStop(WidgetTimer timer, WidgetTimer other, bool scrolls)
    {
        if (scrolls)
        {
            if (!timer.IsRunning && !other.IsRunning && !DragButtonHeld) timer.Start();
        }
        else if (timer.IsRunning)
        {
            timer.Stop();
        }
    }

    /// <summary>Camera::scrollMouse: a step of the edge scroll.</summary>
    public void ScrollMouse() => ScrollXY(_mouseX, _mouseY, true);

    /// <summary>Camera::scrollKey: a step of the keys' scroll.</summary>
    public void ScrollKey() => ScrollXY(_keyX, _keyY, true);

    /// <summary>Camera::scrollXY: moves the map on the screen, then back until a tile of it is in the middle.</summary>
    public void ScrollXY(int x, int y, bool redraw)
    {
        Move(x, y);
        while (true)
        {
            FindCenter();
            if (_center.X < 0) Move(-1, -1);
            else if (_center.X > MapSizeX - 1) Move(1, 1);
            else if (_center.Y < 0) Move(1, -1);
            else if (_center.Y > MapSizeY - 1) Move(-1, 1);
            else break;
        }
        _map.RefreshSelectorPosition();
        if (redraw) _map.Invalidate();
    }

    /// <summary>Camera::jumpXY: moves the map without a limit (a shot that the camera follows, a resize).</summary>
    public void JumpXY(int x, int y)
    {
        Move(x, y);
        FindCenter();
    }

    private void Move(int x, int y) => _offset = _offset with { X = _offset.X + x, Y = _offset.Y + y };

    private void FindCenter()
    {
        var (x, y) = ConvertScreenToMap(_screenWidth / 2, _visibleMapHeight / 2);
        _center = _center with { X = x, Y = y };
    }

    /// <summary>Camera::up: the level above, the map moved so that the place in the middle stays.</summary>
    public void Up()
    {
        if (_offset.Z >= MapSizeZ - 1) return;
        _offset = _offset with { Y = _offset.Y + _spriteHeight * 3 / 5, Z = _offset.Z + 1 };
        _map.Draw();
    }

    /// <summary>Camera::down.</summary>
    public void Down()
    {
        if (_offset.Z <= 0) return;
        _offset = _offset with { Y = _offset.Y - _spriteHeight * 3 / 5, Z = _offset.Z - 1 };
        _map.Draw();
    }

    /// <summary>Camera::setViewLevel: another level at the same place of the screen.</summary>
    public void SetViewLevel(int level)
    {
        _offset = _offset with { Z = Math.Clamp(level, 0, MapSizeZ - 1) };
        _map.Draw();
    }

    /// <summary>Camera::centerOnPosition: the tile, at most one outside the map, in the middle of what the panel leaves of the screen, on its own level.</summary>
    public void CenterOnPosition(BattlePosition position, bool redraw = true)
    {
        _center = position with { X = Math.Clamp(position.X, -1, MapSizeX), Y = Math.Clamp(position.Y, -1, MapSizeY) };
        var (x, y) = ConvertMapToScreen(_center);
        _offset = new BattlePosition(-(x - _screenWidth / 2), -(y - _visibleMapHeight / 2), _center.Z);
        if (redraw) _map.Draw();
    }

    /// <summary>Camera::convertScreenToMap: the tile of the level shown at a place of the screen, at most one outside the map.</summary>
    public (int X, int Y) ConvertScreenToMap(int screenX, int screenY)
    {
        // Half a tile's height more for each level above the ground.
        screenY += -_spriteWidth / 2 + _offset.Z * ((_spriteHeight + _spriteWidth / 4) / 2);
        // The place on the diamond of the map, then the row and column.
        var y = -screenX + _offset.X + 2 * screenY - 2 * _offset.Y;
        var x = screenY - _offset.Y - y / 4 - _spriteWidth / 4;
        return (Math.Clamp(x / (_spriteWidth / 4), -1, MapSizeX), Math.Clamp(y / _spriteWidth, -1, MapSizeY));
    }

    /// <summary>Camera::convertMapToScreen: where a tile's sprite is, from the map's top corner (without <see cref="MapOffset"/>).</summary>
    public (int X, int Y) ConvertMapToScreen(BattlePosition position) =>
        (position.X * (_spriteWidth / 2) - position.Y * (_spriteWidth / 2),
            position.X * (_spriteWidth / 4) + position.Y * (_spriteWidth / 4) - position.Z * ((_spriteHeight + _spriteWidth / 4) / 2));

    /// <summary>Camera::convertVoxelToScreen: where a voxel is on the screen (with <see cref="MapOffset"/>).</summary>
    public (int X, int Y) ConvertVoxelToScreen(BattlePosition voxel)
    {
        var tile = new BattlePosition(voxel.X / VoxelsAcross, voxel.Y / VoxelsAcross, voxel.Z / VoxelsUp);
        var (x, y) = ConvertMapToScreen(tile);
        double across = voxel.X - tile.X * VoxelsAcross;
        double along = voxel.Y - tile.Y * VoxelsAcross;
        double up = voxel.Z - tile.Z * VoxelsUp;
        x += (int)(across - along) + _spriteWidth / 2;
        y += (int)(_spriteHeight / 2.0 + across / 2.0 + along / 2.0 - up);
        return (x + _offset.X, y + _offset.Y);
    }

    /// <summary>Camera::toggleShowAllLayers.</summary>
    /// <returns>What the layers' button shows: 2 for all of them, 1 for those up to the level shown.</returns>
    public int ToggleShowAllLayers()
    {
        ShowAllLayers = !ShowAllLayers;
        return ShowAllLayers ? 2 : 1;
    }

    /// <summary>The levels as a new Camera shows them: up to the view level.</summary>
    internal void ResetLayers() => (ShowAllLayers, ShowSingleLayer) = (false, false);

    /// <summary>Camera::toggleShowSingleLayer.</summary>
    public void ToggleShowSingleLayer() => ShowSingleLayer = !ShowSingleLayer;

    /// <summary>Camera::isOnScreen: whether a tile is on the screen, or for a walking unit whether any of it is and not only behind the panel.</summary>
    /// <param name="position">The tile.</param>
    /// <param name="unitWalking">Whether to count a unit that is partly on the screen.</param>
    /// <param name="unitSize">0 for a small unit, 1 for one of 2x2.</param>
    /// <param name="boundary">For a walking unit: counts one just outside too, whose sprite is about to be seen.</param>
    public bool IsOnScreen(BattlePosition position, bool unitWalking, int unitSize, bool boundary)
    {
        var (x, y) = ConvertMapToScreen(position);
        int placeX = _spriteWidth / 2, placeY = _spriteHeight - _spriteWidth / 4;
        int sizeX = _spriteWidth / 2, sizeY = _spriteHeight / 2;
        if (unitSize > 0)
        {
            placeY -= _spriteWidth / 4;
            sizeX = _spriteWidth * unitSize;
            sizeY = _spriteWidth * unitSize / 2;
        }
        x += _offset.X + placeX;
        y += _offset.Y + placeY;
        if (!unitWalking) return x >= 0 && x <= _screenWidth - 10 && y >= 0 && y <= _screenHeight - 10;
        if (boundary)
        {
            sizeX += _spriteWidth;
            sizeY += _spriteWidth / 2;
        }
        if (x < 0 - sizeX || x >= _screenWidth + sizeX || y < 0 - sizeY || y >= _screenHeight + sizeY) return false;
        if (y < _screenHeight - _map.IconHeight + sizeY) return true;
        // Beside the panel, which is in the middle of the bottom.
        var side = (_screenWidth - _map.IconWidth) / 2;
        return side > 1 && (x < side + sizeX || x >= _screenWidth - side - sizeX);
    }

    /// <summary>Camera::resize: takes the map widget's size.</summary>
    public void Resize() => (_screenWidth, _screenHeight, _visibleMapHeight) = (_map.Width, _map.Height, _map.Height - _map.IconHeight);

    /// <summary>Camera::stopKeyScrolling: the timer alone, as the end of the turn asks; a key still held scrolls again with the next key event.</summary>
    public void StopKeyScrolling() => _keyTimer.Stop();

    /// <summary>Camera::stopMouseScrolling.</summary>
    public void StopMouseScrolling() => _mouseTimer.Stop();

    private const int MiddleButton = 2;
}
