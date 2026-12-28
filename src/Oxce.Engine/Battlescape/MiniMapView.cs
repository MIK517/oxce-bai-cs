using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>MiniMapView</c>: the battle's map from above, four pixels a tile, around the middle of the map's camera and up to its level, with the units that the side sees and the items on the ground. A left click or a
/// drag with <c>battleDragScrollButton</c> moves that camera.
/// </summary>
/// <remarks>What the side has not discovered is drawn black, as on the map, so that it hides what is below it. Places of the pointer are the window's pixels, as in <see cref="MapDragScroll"/>.</remarks>
public sealed class MiniMapView : InteractiveSurface
{
    private const int CellSize = 4, FrameCount = 3;
    private const int FirstScan = 35, FirstItem = 9;
    private const int UndiscoveredShade = 16, DarkestShade = 7;
    private const byte Black = 15;

    private readonly ScreenContext _context;
    private readonly BattleSprites _sprites;
    private readonly BattleSpriteSet _set;
    private readonly Camera _camera;
    private readonly Func<bool> _altHeld;
    private readonly int _emptySpace;

    /// <summary><c>Pathfinding::red</c>, the colour of a path that cannot be paid, as a group of the palette.</summary>
    private readonly int _redGroup;
    private readonly Dictionary<int, BattleHuntedUnit> _hunted = [];
    private BattlePresentationModel _model;
    private MapTerrain _terrain;
    private int _frame;

    private bool _scrolling, _scrolled, _overThreshold, _cursorKept;
    private (int X, int Y) _pointerBefore, _cursor;
    private BattlePosition _centerBefore;
    private double _movedX, _movedY, _scrollX, _scrollY;
    private uint _started;

    /// <param name="context">The screen's context.</param>
    /// <param name="sprites">The battle's sprites.</param>
    /// <param name="camera">The map's camera.</param>
    /// <param name="model">The battle as the map shows it.</param>
    /// <param name="hunted">The units that the side does not see, in a bug hunt.</param>
    /// <param name="altHeld">Whether Alt is held, by the keyboard or the battlescape's button for it.</param>
    /// <param name="width">The size.</param>
    /// <param name="height">The size.</param>
    /// <param name="x">The place.</param>
    /// <param name="y">The place.</param>
    internal MiniMapView(ScreenContext context, BattleSprites sprites, Camera camera, BattlePresentationModel model, IReadOnlyList<BattleHuntedUnit>? hunted, Func<bool> altHeld, int width, int height, int x, int y)
        : base(width, height, x, y)
    {
        (_context, _sprites, _set, _camera, _altHeld) = (context, sprites, sprites.Set("SCANG.DAT"), camera, altHeld);
        _emptySpace = context.Content.GetInterface("minimap").TryGetElement("emptySpace") is { Color: { } frame } ? frame : -1;
        _redGroup = Map.ColorGroup(context.Content.GetInterface("battlescape").TryGetElement("pathfinding")?.Border ?? Map.Red);
        Show(model, hunted);
    }

    /// <summary>The right button was clicked.</summary>
    internal Action? Dismissed { get; init; }

    private UiOptions Options => _context.Ui;

    private Display Display => _context.Display ?? throw new InvalidOperationException("Dragging the map needs the application's display.");

    private bool ButtonHeld => (_context.HeldButtons & InterfaceAction.ButtonMask(unchecked((byte)Options.BattleDragScrollButton))) != 0;

    // Too short in time and way to be meant as a drag.
    private bool IsClick => !_overThreshold && unchecked((int)(_context.Ticks() - _started)) <= Options.DragScrollTimeTolerance;

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_model), nameof(_terrain))]
    internal void Show(BattlePresentationModel model, IReadOnlyList<BattleHuntedUnit>? hunted)
    {
        (_model, _terrain) = (model, new MapTerrain(model, _sprites));
        _hunted.Clear();
        foreach (var unit in hunted ?? [])
            for (var y = unit.Position.Y; y < unit.Position.Y + unit.Size; y++)
                for (var x = unit.Position.X; x < unit.Position.X + unit.Size; x++)
                    _hunted[IndexOf(x, y, unit.Position.Z)] = unit;
        Invalidate();
    }

    /// <summary>MiniMapView::animate.</summary>
    internal void Animate()
    {
        _frame = (_frame + 1) % FrameCount;
        Invalidate();
    }

    /// <summary>MiniMapView::up and down.</summary>
    /// <returns>The level shown now.</returns>
    internal int ChangeLevel(int by)
    {
        _camera.SetViewLevel(_camera.ViewLevel + by);
        Invalidate();
        return _camera.ViewLevel;
    }

    public override void Draw()
    {
        base.Draw();
        if (Buffer is not { } surface) return;
        surface.FillRectangle(0, 0, Width, Height, Black);
        _terrain.Sync();
        var center = _camera.CenterPosition;
        var (left, top) = (center.X - Width / CellSize / 2, center.Y - Height / CellSize / 2);
        var empty = _altHeld() != Options.HasDebugPassword ? _set.Frame(_emptySpace) : null;
        for (var level = 0; level <= center.Z; level++)
            for (var y = 0; y < Height; y += CellSize)
                for (var x = 0; x < Width; x += CellSize)
                {
                    var (column, row) = (left + x / CellSize, top + y / CellSize);
                    if (column >= 0 && column < _model.Width && row >= 0 && row < _model.Length) DrawTile(surface, column, row, level, x, y);
                    else if (empty is not null) surface.BlitShaded(empty, x, y, 0);
                }
        DrawMiddle(surface);
    }

    private void DrawTile(IndexedSurface surface, int column, int row, int level, int x, int y)
    {
        var tile = IndexOf(column, row, level);
        var sight = _model.SightAt(tile);
        var shade = sight.FloorKnown ? Math.Min(sight.Shade, DarkestShade) : UndiscoveredShade;
        for (var part = 0; part < MapTerrain.PartCount; part++)
            if (_terrain.Object(tile, part) is { Look.MiniMapIndex: not 0 and var scan }) Blit(FirstScan + scan, shade);

        if (_model.UnitAt(tile) is { } id && _model.Units.GetValueOrDefault(id) is { Position: { } at } unit) DrawUnit(at, unit.Faction, unit.Look?.Size ?? 1);
        else if (_hunted.TryGetValue(tile, out var hunted)) DrawUnit(hunted.Position, hunted.Faction, hunted.Size);

        if (_model.TileAt(tile) is { Items: { Count: > 0 } items } && ItemsOn(items) is { Any: true } lying) Blit(FirstItem + _frame, 0, lying.Primed ? _redGroup : -1);

        // BattleUnit::getMiniMapSpriteIndex.
        void DrawUnit(BattlePosition position, BattleFaction faction, int size)
        {
            var first = (faction, size) switch
            {
                (BattleFaction.Hostile, 1) => 3,
                (BattleFaction.Hostile, _) => 24,
                (BattleFaction.Neutral, 1) => 6,
                (_, 1) => 0,
                _ => 12,
            };
            Blit(first + (row - position.Y) * size + column - position.X + _frame * size * size, 0, size > 1 && faction == BattleFaction.Neutral ? _redGroup : -1);
        }

        void Blit(int frame, int darker, int group = -1)
        {
            if (_set.Frame(frame) is { } picture) surface.BlitShaded(picture, x, y, darker, replacementColorGroup: group);
        }
    }

    /// <summary>Whether an item that the mod shows on the minimap is among them, and whether one of those is primed.</summary>
    private (bool Any, bool Primed) ItemsOn(IReadOnlyList<BattleTileItemView> items)
    {
        var any = false;
        for (var index = 0; index < items.Count; index++)
        {
            if (_sprites.Item(items[index].ItemType).HiddenOnMinimap) continue;
            any = true;
            if (_model.Items.GetValueOrDefault(items[index].ItemId) is { Primed: true }) return (true, true);
        }
        return (any, false);
    }

    /// <summary>The four strokes around the middle.</summary>
    private void DrawMiddle(IndexedSurface surface)
    {
        const int near = CellSize / 2;
        var (x, y) = (Width / 2 - 1, Height / 2 - 1);
        var color = (byte)(1 + _frame * 3);
        for (var across = -1; across <= 1; across += 2)
            for (var down = -1; down <= 1; down += 2)
                surface.DrawLine(x + across * CellSize, y + down * CellSize, x + across * near, y + down * near, color);
    }

    private int IndexOf(int x, int y, int level) => (level * _model.Length + y) * _model.Width + x;

    public override void MousePress(InterfaceAction action)
    {
        base.MousePress(action);
        if (action.Button != Options.BattleDragScrollButton) return;
        (_scrolling, _scrolled) = (true, false);
        _pointerBefore = MapDragScroll.ToWindow(Display, action);
        _centerBefore = _camera.CenterPosition;
        if (!Options.BattleDragScrollInvert && !_cursorKept) (_cursor, _cursorKept) = (_pointerBefore, true);
        (_movedX, _movedY, _scrollX, _scrollY) = (0, 0, 0, 0);
        _overThreshold = false;
        _started = _context.Ticks();
    }

    public override void MouseClick(InterfaceAction action)
    {
        base.MouseClick(action);
        if (_scrolling)
        {
            if (action.Button == Options.BattleDragScrollButton)
            {
                _scrolling = false;
                Stop(action);
                if (IsClick)
                {
                    _scrolled = false;
                    Center(_centerBefore);
                }
                if (_scrolled) return;
            }
            else
            {
                if (ButtonHeld) return;
                ReleaseMissed(action);
            }
        }
        if (action.Button == RightButton) Dismissed?.Invoke();
        else if (action.Button == LeftButton)
            Center(new(_camera.CenterPosition.X + (int)action.RelativeXMouse / CellSize - Width / 2 / CellSize, _camera.CenterPosition.Y + (int)action.RelativeYMouse / CellSize - Height / 2 / CellSize, _camera.ViewLevel));
    }

    public override void MouseOver(InterfaceAction action)
    {
        base.MouseOver(action);
        if (!_scrolling || action.Kind != InterfaceActionKind.MouseMotion) return;
        if (!ButtonHeld)
        {
            ReleaseMissed(action);
            return;
        }
        // The pointer's return to where the drag began, which the reference keeps SDL from reporting.
        if (action.DeltaX == 0 && action.DeltaY == 0)
        {
            ShowCursor();
            return;
        }

        _scrolled = true;
        _context.WarpMouse?.Invoke(_pointerBefore.X, _pointerBefore.Y);
        _movedX += action.DeltaX;
        _movedY += action.DeltaY;
        _overThreshold |= Math.Abs(_movedX) > Options.DragScrollPixelTolerance || Math.Abs(_movedY) > Options.DragScrollPixelTolerance;

        var sign = Options.BattleDragScrollInvert ? 1 : -1;
        Center(new(Scrolled(ref _scrollX, sign * action.DeltaX, _centerBefore.X, Display.ScaleX, _camera.MapSizeX), Scrolled(ref _scrollY, sign * action.DeltaY, _centerBefore.Y, Display.ScaleY, _camera.MapSizeY), _camera.ViewLevel));

        if (!Options.BattleDragScrollInvert)
            _cursor = (Follow(_cursor.X, action.DeltaX, X, Width, Display.ScaleX, Display.CursorLeftBlackBand), Follow(_cursor.Y, action.DeltaY, Y, Height, Display.ScaleY, Display.CursorTopBlackBand));
        ShowCursor();

        // The way past the map's edge does not count for the way back. There the reference forgets the display's scale, so that the map jumps on toward the edge; kept as it is.
        static int Scrolled(ref double scroll, double by, int before, double scale, int size)
        {
            scroll += by;
            var now = (int)(before + scroll / scale / CellSize);
            if (now >= -1 && now <= size) return now;
            scroll -= by;
            return before + (int)scroll / CellSize;
        }

        // The cursor stays on the view.
        static int Follow(int cursor, double by, int place, int size, double scale, int band) => Math.Clamp(cursor + (int)by, Round(place * scale) + band, Round((place + size) * scale) + band);

        static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
    }

    public override void MouseIn(InterfaceAction action)
    {
        base.MouseIn(action);
        _scrolling = false;
        SetButtonPressed(RightButton, false);
    }

    private void Center(BattlePosition position)
    {
        _camera.CenterOnPosition(position);
        Invalidate();
    }

    // The button was released where no screen heard of it.
    private void ReleaseMissed(InterfaceAction action)
    {
        if (IsClick) Center(_centerBefore);
        (_scrolling, _scrolled) = (false, false);
        Stop(action);
    }

    // MiniMapView::stopScrolling: the system's pointer goes where the cursor was drawn, and the action with it.
    private void Stop(InterfaceAction action)
    {
        if (!Options.BattleDragScrollInvert)
        {
            _context.WarpMouse?.Invoke(_cursor.X, _cursor.Y);
            var pointer = Display.ToLogical(_cursor.X, _cursor.Y);
            action.MovePointer(pointer.X, pointer.Y);
        }
        _cursorKept = false;
    }

    private void ShowCursor()
    {
        var (x, y) = Options.BattleDragScrollInvert ? _pointerBefore : _cursor;
        var pointer = Display.ToLogical(x, y);
        _context.Screens?.Cursor.MoveTo(pointer.X, pointer.Y);
    }
}
