using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>Map::drawTerrain and what it needs beside the units (<c>Map.Units.cs</c>): the shades, the animation's step and the obstacles' marks.</summary>
public sealed partial class Map
{
    /// <summary>Map's <c>_obstacleTimer</c>: how long what stopped a shot pulses, in milliseconds.</summary>
    public const int ObstacleInterval = 2500;

    /// <summary>SavedBattleGame::nextAnimFrame starts again here, a number that every length of an animation divides.</summary>
    private const int AnimationFrameLimit = 64 * 3 * 3 * 5 * 5 * 7 * 7;

    /// <summary>The shade of what the side has not discovered: black.</summary>
    private const int DarkShade = 16;

    /// <summary>What the fog of war adds to the shade of a tile that the side knows and does not see.</summary>
    private const int FogShade = 4;

    /// <summary>Map::NIGHT_VISION_SHADE: a tile up to this shade is bright enough without the night vision.</summary>
    private const int NightVisionShade = 4;

    /// <summary>Map::NIGHT_VISION_MAX_SHADE: the darkest that the night vision shows a tile far from every unit.</summary>
    private const int NightVisionMaxShade = 8;

    private const int Floor = (int)BattleTilePart.Floor;
    private const int WestWall = (int)BattleTilePart.WestWall;
    private const int NorthWall = (int)BattleTilePart.NorthWall;
    private const int ObjectPart = (int)BattleTilePart.ObjectPart;

    /// <summary>The obstacle's mark of the unit that stands on a tile (<c>Tile::setObstacle(4)</c>).</summary>
    private const int UnitObstacle = 4;

    private readonly MapTerrain _terrain;
    private readonly ItemSprite _itemSprite;
    private readonly WidgetTimer _obstacleTimer;
    private readonly Action _disableObstacles;
    private BattleSpriteSet? _cursorSprites;
    private BattleSpriteSet? _smokeSprites;
    private int _animationFrame;
    private bool _tileVisible;

    private static ReadOnlySpan<byte> ArrowBob => [0, 1, 2, 1, 0, 1, 2, 1];

    /// <summary>Map's <c>_animFrame</c>.</summary>
    public int AnimationFrame => _animationFrame;

    /// <summary>Map's <c>_showObstacles</c>: whether what stopped a shot pulses.</summary>
    public bool ShowsObstacles { get; private set; }

    /// <summary>BattlescapeState::getMouseOverIcons: over the panel the map has no cursor.</summary>
    public bool MouseOverIcons { get; set; }

    /// <summary>Map's <c>_nvColor</c>: the colour of the night vision, a group of the palette counted from 1, or 0 while it is off.</summary>
    public int NightVisionColor { get; set; }

    /// <summary>Map's <c>_fadeShade</c>: the darkest that the night vision shows a tile near one of the side's units.</summary>
    public int NightVisionFade { get; set; } = DarkShade;

    /// <summary>Map::animate: the next step of the animation, eight for a part of the terrain.</summary>
    public void Animate(bool redraw)
    {
        _animationFrame = (_animationFrame + 1) % AnimationFrameLimit;
        Model.Screen = Model.Screen with { AnimationFrame = _animationFrame };
        _terrain.Sync();
        _terrain.Animate();
        _vapor.Animate(Seedless);
        Breathe();
        if (redraw) Invalidate();
    }

    /// <summary>Tile::setObstacle for what stopped a shot; <see cref="EnableObstacles"/> shows it.</summary>
    public void MarkObstacles(IEnumerable<BattleObstacleView> obstacles)
    {
        ArgumentNullException.ThrowIfNull(obstacles);
        foreach (var obstacle in obstacles)
            if (IndexOf(obstacle.Position) is >= 0 and var tile) _terrain.MarkObstacle(tile, obstacle.Part is { } part ? (int)part : UnitObstacle);
    }

    /// <summary>Map::resetObstacles: takes every mark away.</summary>
    public void ResetObstacles()
    {
        _terrain.ResetObstacles();
        ShowsObstacles = false;
    }

    /// <summary>Map::enableObstacles: the marked parts pulse for <see cref="ObstacleInterval"/>.</summary>
    public void EnableObstacles()
    {
        ShowsObstacles = true;
        _obstacleTimer.Start();
    }

    /// <summary>Map::disableObstacles: the marks stay, but no longer pulse.</summary>
    public void DisableObstacles()
    {
        ShowsObstacles = false;
        _obstacleTimer.Stop();
    }

    private int IndexOf(BattlePosition at) => at.X >= 0 && at.X < Model.Width && at.Y >= 0 && at.Y < Model.Length && at.Z >= 0 && at.Z < Model.Height
        ? (at.Z * Model.Length + at.Y) * Model.Width + at.X : -1;

    /// <summary>Map::drawTerrain: the tiles from the lowest level up, from the back to the front, each from its floor to the front of the cursor.</summary>
    private void DrawTerrain(IndexedSurface surface)
    {
        _terrain.Sync();
        MeasureProjectile();
        FollowProjectile(surface);
        var (beginX, _) = Camera.ConvertScreenToMap(0, 0);
        var (_, beginY) = Camera.ConvertScreenToMap(surface.Width, 0);
        var (endX, _) = Camera.ConvertScreenToMap(surface.Width + _spriteWidth, surface.Height + _spriteHeight);
        var (_, endY) = Camera.ConvertScreenToMap(0, surface.Height + _spriteHeight);
        // The corners are those of the level shown: a level below shows two rows and columns more at the back.
        beginX = Math.Max(0, beginX - Camera.ViewLevel * 2);
        beginY = Math.Max(0, beginY - Camera.ViewLevel * 2);
        var (beginZ, endZ) = (0, Model.Height - 1);
        if (!Camera.ShowAllLayers) endZ = Math.Min(endZ, Camera.ViewLevel);
        if (Camera.ShowSingleLayer) (beginZ, endZ) = (Camera.ViewLevel, Camera.ViewLevel);

        var offset = Camera.MapOffset;
        var nightVision = NightVisionColor;
        for (var z = beginZ; z <= endZ; z++)
            for (var y = beginY; y < endY; y++)
                for (var x = beginX; x < endX; x++)
                {
                    var (screenX, screenY) = Camera.ConvertMapToScreen(new BattlePosition(x, y, z));
                    screenX += offset.X;
                    screenY += offset.Y;
                    if (screenX > -_spriteWidth && screenX < surface.Width + _spriteWidth && screenY > -_spriteHeight && screenY < surface.Height + _spriteHeight)
                        DrawTile(surface, new BattlePosition(x, y, z), screenX, screenY, nightVision, topLayer: z == endZ);
                }
        NightVisionColor = nightVision;

        // The path's numbers and its arrows once more, over everything.
        if (Path is not null)
            for (var z = beginZ; z <= endZ; z++)
                for (var x = beginX; x <= Math.Min(endX, Model.Width - 1); x++)
                    for (var y = beginY; y <= Math.Min(endY, Model.Length - 1); y++)
                    {
                        var (screenX, screenY) = Camera.ConvertMapToScreen(new BattlePosition(x, y, z));
                        screenX += offset.X;
                        screenY += offset.Y;
                        if (screenX > -_spriteWidth && screenX < surface.Width + _spriteWidth && screenY > -_spriteHeight && screenY < surface.Height + _spriteHeight)
                            DrawPathOverlay(surface, IndexOf(new BattlePosition(x, y, z)), z, screenX, screenY);
                    }
        DrawArrows(surface);
        DrawExplosions(surface);
    }

    /// <summary>
    /// A tile of Map::drawTerrain. The colour of the night vision is the fog's while a tile under the fog is drawn, and the next tile's shade is still taken with it, as in the reference.
    /// </summary>
    private void DrawTile(IndexedSurface surface, BattlePosition at, int x, int y, int nightVision, bool topLayer)
    {
        var tile = IndexOf(at);
        var view = Model.TileAt(tile);
        var sight = Model.SightAt(tile);
        var floorKnown = sight.FloorKnown;
        var obstacles = _terrain.Obstacles(tile);
        int tileShade;
        int obstacleShade;
        var fogShade = 0;
        if (Context.Ui.BattleFogOfWar > 0)
        {
            fogShade = FogShade;
            _tileVisible = Context.Ui.BattleFogOfWar == 1 ? sight.LastExplored == Model.Turn : sight.Visible;
            if (_tileVisible)
            {
                tileShade = floorKnown ? ReShade(sight.Shade, at) : ReShade(view);
                NightVisionColor = nightVision;
                obstacleShade = ShowsObstacles && obstacles != 0 ? ShadePulse(tileShade) : tileShade;
            }
            else if (floorKnown)
            {
                tileShade = Math.Min(15, ReShade(sight.Shade, at) + fogShade);
                NightVisionColor = Context.Ui.BattleFogOfWarColor;
                obstacleShade = ShowsObstacles && obstacles != 0 ? ShadePulse(tileShade) + fogShade : tileShade;
            }
            else
            {
                NightVisionColor = nightVision;
                tileShade = obstacleShade = DarkShade;
            }
        }
        else if (floorKnown)
        {
            tileShade = ReShade(sight.Shade, at);
            obstacleShade = ShowsObstacles && obstacles != 0 ? ShadePulse(tileShade) : tileShade;
        }
        else
        {
            tileShade = obstacleShade = DarkShade;
        }

        DrawPart(Floor, tileShade);
        var cursor = CursorType != CursorType.None && _selectorX > at.X - CursorSize && _selectorY > at.Y - CursorSize && _selectorX < at.X + 1 && _selectorY < at.Y + 1 && !MouseOverIcons;
        if (cursor) DrawCursor(surface, at.Z, Model.UnitAt(tile) is not null, x, y, front: false);

        // The unit that moves lies on several tiles, and each of them draws its part of it, first what is behind the tile's walls.
        var nearMover = MovingUnitId is { } mover && Model.Units.TryGetValue(mover, out var moving) && moving.Position is { } around && Math.Abs(around.X - at.X) <= 2 && Math.Abs(around.Y - at.Y) <= 2;
        if (nearMover)
            foreach (var (across, along) in BehindTile) DrawUnit(surface, new(at.X + across, at.Y + along, at.Z), at, x, y, topLayer);
        if (_terrain.Object(tile, WestWall) is not null) DrawPart(WestWall, WallShade(tile, view, floorKnown, WestWall) + (_tileVisible ? 0 : fogShade));
        if (_terrain.Object(tile, NorthWall) is not null)
            DrawPart(NorthWall, WallShade(tile, view, floorKnown, NorthWall) + (_tileVisible ? 0 : fogShade), _terrain.Object(tile, WestWall)?.Frame(_terrain.Step(tile, WestWall)) is not null);
        var back = _terrain.Object(tile, ObjectPart)?.Look.IsBackObject == true;
        if (back) DrawPart(ObjectPart, tileShade);
        if (floorKnown && view is not null) DrawTopItem(surface, view, x, y, tileShade);
        else if (!floorKnown && Model.DarkTerrain is { } dark && dark.Items.Span[tile] is var item && item != BattleDarkItem.None)
        {
            if (item.Sprite >= 0) surface.BlitShaded(_sprites.FloorItem(item.Sprite), x, y + item.TerrainLevel, tileShade);
            DrawMark(surface, item.Mark, x, y + item.TerrainLevel, tileShade);
        }

        if (Projectile is { IsSeen: true }) DrawProjectile(surface, at, tileShade);
        if (!_vapor.IsEmpty) DrawVapor(surface, at, x, y, front: false, topLayer);
        DrawUnit(surface, at, at, x, y, topLayer, nearMover);
        if (nearMover)
            foreach (var (across, along) in BeforeTile) DrawUnit(surface, new(at.X + across, at.Y + along, at.Z), at, x, y, topLayer);
        if (view is { Smoke: > 0, FloorKnown: true }) DrawSmoke(surface, view, x, y, tileShade);
        if (!_vapor.IsEmpty) DrawVapor(surface, at, x, y, front: true, topLayer);
        if (floorKnown) DrawPathArrow(surface, tile, at.Z, x, y, over: false);
        if (!back) DrawPart(ObjectPart, tileShade);
        if (cursor)
        {
            DrawCursor(surface, at.Z, Model.UnitAt(tile) is not null, x, y, front: true);
            if (at.Z == Camera.ViewLevel && CursorType >= CursorType.Aim) DrawAim(surface, at, x, y);
        }
        if (Waypoints.Count != 0) DrawWaypoints(surface, at, x, y);

        void DrawPart(int part, int shade, bool half = false)
        {
            if (_terrain.Object(tile, part) is not { } drawn || drawn.Frame(_terrain.Step(tile, part)) is not { } sprite) return;
            surface.BlitShaded(sprite, x, y - drawn.Look.YOffset, (obstacles & 1 << part) != 0 ? obstacleShade : shade, half, ColorGroup(NightVisionColor));
        }
    }

    /// <summary>The colour of <c>Surface::blitRaw</c>, counted from 1 with 0 for the sprite's own, as <see cref="IndexedSurface"/> has it.</summary>
    private static int ColorGroup(int color) => color == 0 ? -1 : color - 1 & 15;

    /// <summary>The item that a tile shows (ItemSprite::draw), without the colour of the night vision.</summary>
    private void DrawTopItem(IndexedSurface surface, BattleTileView view, int x, int y, int shade)
    {
        var items = view.Items;
        for (var index = 0; index < items.Count; index++)
        {
            if (!items[index].Top) continue;
            _itemSprite.Draw(surface, items[index].ItemId, items[index].ItemType, x, y + view.TerrainLevel, shade, _animationFrame);
            if (Model.Items.TryGetValue(items[index].ItemId, out var item)) DrawMark(surface, item.Mark, x, y + view.TerrainLevel, shade);
            return;
        }
    }

    /// <summary>What is wrong with the unconscious unit whose body lies there.</summary>
    private void DrawMark(IndexedSurface surface, BattleBodyMark mark, int x, int y, int shade)
    {
        if (mark != BattleBodyMark.None) surface.BlitShaded(_sprites.BodyMark(mark, Model.EnviroEffectsId), x, y, shade);
    }

    private void DrawSmoke(IndexedSurface surface, BattleTileView view, int x, int y, int tileShade)
    {
        // A fire has the first four frames and is never dark.
        var (frame, shade) = view.Fire != 0 ? (0, 0) : (_sprites.SmokeFrame(view.Smoke, Model.Depth), tileShade);
        frame += (_animationFrame / 2 % 4 + view.AnimationOffset) % 4;
        if ((_smokeSprites ??= _sprites.Set("SMOKE.PCK")).Frame(frame) is { } sprite) surface.BlitShaded(sprite, x, y, shade, replacementColorGroup: ColorGroup(NightVisionColor));
    }

    /// <summary>The box around the tile under the pointer, its back before the walls and its front over all: red, yellow over a unit, a crosshair to aim, and blue on the levels below the one shown.</summary>
    private void DrawCursor(IndexedSurface surface, int level, bool unit, int x, int y, bool front)
    {
        if (level > Camera.ViewLevel) return;
        int frame;
        if (level < Camera.ViewLevel) frame = front ? 5 : 2;
        else if (CursorType == CursorType.Aim) frame = unit ? 7 + _animationFrame / 2 % 4 : 6;
        else frame = (front ? 3 : 0) + (unit ? _animationFrame % 2 : 0);
        if ((_cursorSprites ??= _sprites.Set("CURSOR.PCK")).Frame(frame) is { } sprite) surface.BlitShaded(sprite, x, y, 0);
    }

    /// <summary>Map::getWallShade: a door that the side knows has some of the light behind it, also while the side does not know its floor.</summary>
    private int WallShade(int tile, BattleTileView? view, bool floorKnown, int part)
    {
        if (_terrain.Object(tile, part)?.Look is { IsDoor: true } or { IsUfoDoor: true } && view is not null && MapTerrain.TryFind(view, part, out var wall))
            return Math.Min(ReShade(view), wall.ShadeBehind + 5 ?? DarkShade);
        return floorKnown ? ReShade(view) : DarkShade;
    }

    /// <summary>getShadePulseForFrame: what stopped a shot goes brighter and darker.</summary>
    private int ShadePulse(int shade) => Math.Clamp(shade, 2, 7) + ArrowBob[_animationFrame % 8] * 2 - 2;

    /// <summary>Map::reShade: the tile's shade, or what the night vision or the debug vision (<see cref="BattleScreenState.DebugVision"/>) makes of it.</summary>
    private int ReShade(BattleTileView? view) => view is null ? DarkShade : ReShade(view.Shade, view.Position); // The tile of a wall, or one whose floor the side does not know. What is in the air is shaded by SightAt.

    private int ReShade(int shade, BattlePosition at)
    {
        if (Model.Screen.DebugVision is > 0 and var debug) return debug == 1 ? shade / 2 : 0;
        if (NightVisionColor == 0 || shade <= NightVisionShade) return shade;
        foreach (var unit in Model.UnitViews)
        {
            if (unit is not { DarkViewDistance: { } distance, Position: { } position } || unit.Faction != Model.Viewer.Faction) continue;
            var (x, y) = (position.X - at.X, position.Y - at.Y);
            if (x * x + y * y <= distance * distance) return Math.Min(NightVisionFade, shade);
        }
        return Math.Min(NightVisionMaxShade, shade);
    }
}
