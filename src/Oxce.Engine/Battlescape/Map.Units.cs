using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>Map::drawUnit of a unit that stands. The one that moves, which lies on several tiles, comes with Phase 8 branch 3 S14, and what the debug mode shows of units that no one sees with branch 11.</summary>
public sealed partial class Map
{
    /// <summary>Position::TileZ: the height of a level in voxels.</summary>
    private const int LevelHeight = 24;

    /// <summary>The height of a floor's sprite.</summary>
    private const int FloorHeight = 16;

    private readonly UnitSprite _unitSprite;

    /// <summary>Map::drawUnit for the tile's own unit, or for the one below it where nothing is between them.</summary>
    private void DrawUnit(IndexedSurface surface, int tile, BattlePosition at, int x, int y, bool topLayer)
    {
        if (OverlappingUnit(tile, at.Z) is not { Position: { } stands, Look: { } look } unit) return;
        var motion = Model.MotionOf(unit.Id);
        if (motion.Motion is BattleMotion.Walking or BattleMotion.Flying)
            throw new NotSupportedException($"The drawing of a unit that moves ({unit.Id}) is not ported (Map::drawUnit, Phase 8 branch 3 S14).");
        var fromBelow = stands.Z != at.Z;

        // Of a unit from below only the part inside the tile, and else as much above it as no other tile draws.
        var (above, below) = (FloorHeight, 0);
        if (fromBelow) below = -FloorHeight / 2;
        else if (topLayer) above = 2 * FloorHeight;
        else if (at.Z + 1 < Model.Height && OverlappingUnit(tile + LevelTiles, at.Z + 1)?.Id == unit.Id) above = -FloorHeight / 2;
        var mask = new SurfaceRegion(x - _spriteWidth / 2, y - above, x + _spriteWidth * 3 / 2, y + _spriteHeight + below);

        // A large unit stands as high as the highest of its tiles.
        var terrainLevel = 0;
        for (var row = 0; row < look.Size; row++)
            for (var column = 0; column < look.Size; column++)
                if (IndexOf(new BattlePosition(stands.X + column, stands.Y + row, stands.Z)) is >= 0 and var under) terrainLevel = Math.Min(terrainLevel, Model.TileAt(under)?.TerrainLevel ?? 0);

        var shade = fromBelow ? MixedShade(tile - LevelTiles, terrainLevel) : MixedShade(tile, terrainLevel);
        if (ShowsObstacles && (_terrain.Obstacles(tile) & 1 << UnitObstacle) != 0) shade = ShadePulse(shade);
        // On top of what ReShade makes of it, so that a unit on an undiscovered floor is no black shape then.
        if (Model.Screen.DebugVision == 1) shade = Math.Min(NightVisionShade, shade);
        var (_, unitY) = Camera.ConvertMapToScreen(new BattlePosition(0, 0, fromBelow ? -1 : 0));
        _unitSprite.Draw(surface, unit, motion, at.X - stands.X + (at.Y - stands.Y) * 2, x, y + unitY + terrainLevel, shade, mask, Model.Screen is { Alt: true, Ctrl: false }, _animationFrame);
    }

    private int LevelTiles => Model.Width * Model.Length;

    /// <summary>Tile::getOverlappingUnit with <c>TUO_ALWAYS</c>, however short the unit below is. A unit that the player is not shown stands in no one's way here, as the client knows nothing of it.</summary>
    private BattleUnitView? OverlappingUnit(int tile, int level)
    {
        if (Model.TileAt(tile)?.UnitId is { } own) return Model.Units.GetValueOrDefault(own);
        if (level == 0 || _terrain.Object(tile, ObjectPart) is not null || _terrain.Object(tile, Floor) is { Look.HasNoFloor: false }) return null;
        // What stands at the very top of the tile below is a floor as well.
        if (Model.TileAt(tile - LevelTiles) is not { UnitId: { } id } below || below.TerrainLevel == -LevelHeight) return null;
        return Model.Units.GetValueOrDefault(id);
    }

    /// <summary>The shade of a unit whose feet stand in <paramref name="lower"/>, between that tile's shade and the one's above, the higher it stands the more.</summary>
    private int MixedShade(int lower, int terrainLevel)
    {
        var step = Math.Clamp(-terrainLevel, 0, LevelHeight);
        var view = Model.TileAt(lower);
        var shade = Model.SightAt(lower).FloorKnown ? ReShade(view) : DarkShade;
        var above = view?.ShadeAbove is { } known ? ReShade(known, view.Position) : DarkShade;
        return (shade * (LevelHeight - step) + above * step) / LevelHeight;
    }
}
