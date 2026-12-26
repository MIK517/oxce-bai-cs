using Oxce.Core.Random;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>Map::drawUnit, with the unit that moves between tiles, and the units' part of Map::animate. What the debug mode shows of units that no one sees comes with Phase 8 branch 11.</summary>
public sealed partial class Map
{
    /// <summary>Position::TileZ: the height of a level in voxels.</summary>
    private const int LevelHeight = 24;

    /// <summary>The height of a floor's sprite.</summary>
    private const int FloorHeight = 16;

    private readonly UnitSprite _unitSprite;
    private readonly UnitBreath _breath;

    // Map::drawTerrain's backPos and frontPos.
    private static ReadOnlySpan<(int X, int Y)> BehindTile => _behindTile;
    private static ReadOnlySpan<(int X, int Y)> BeforeTile => _beforeTile;
    private static readonly (int X, int Y)[] _behindTile = [(0, -1), (-1, -1), (-1, 0)];
    private static readonly (int X, int Y)[] _beforeTile = [(-1, 1), (0, 1), (1, 1), (1, 0), (1, -1)];

    // calculateWalkingOffset's directions: a walk goes by two pixels across and one along for each phase.
    private static ReadOnlySpan<sbyte> StepX => [1, 1, 1, 0, -1, -1, -1, 0];
    private static ReadOnlySpan<sbyte> StepY => [1, 0, -1, -1, -1, 0, 1, 1];

    /// <summary>
    /// TileEngine::getMovingUnit: the unit whose walk is played (<c>UnitWalkBState</c>), which the tiles around it draw too. Any other unit in motion, as one that falls, is drawn in its own tiles alone. Its
    /// motion is the model's (<see cref="BattlePresentationModel.SetMotion"/>).
    /// </summary>
    public int? MovingUnitId { get; set; }

    /// <summary>The client's own draws, of the units' breath (<c>RNG::seedless</c>).</summary>
    public IRandomSource Seedless { get; set; } = new SplitMix64RandomSource((ulong)System.Diagnostics.Stopwatch.GetTimestamp());

    /// <summary>BattleUnit::startWalking's part of the breath: a unit that starts a step, also in the air, holds it.</summary>
    public void HoldBreath(int unitId) => _breath.Hold(unitId);

    /// <summary>Map::animate's loop over the units: whether a floor covers each, and its breath.</summary>
    private void Breathe()
    {
        foreach (var unit in Model.UnitViews)
            if (unit.Position is { } at) _breath.Animate(unit, Model.Depth > 0 && HasFloorAbove(at), Seedless);
    }

    /// <summary>A floor shows between the unit and the level that is looked at, so that its bubbles would lie over it.</summary>
    private bool HasFloorAbove(BattlePosition at)
    {
        for (var level = Math.Min(Camera.ViewLevel, Model.Height - 1); level > at.Z; level--)
            if (HasOwnFloor(IndexOf(at with { Z = level }))) return true;
        return false;
    }

    /// <summary>Map::drawUnit: what the tile <paramref name="at"/> shows of the unit on or below the tile <paramref name="unitAt"/>, which is another one only for a unit that moves.</summary>
    /// <param name="surface">The map's surface.</param>
    /// <param name="unitAt">The tile whose unit is drawn; it may lie outside the map.</param>
    /// <param name="at">The tile that is drawn.</param>
    /// <param name="x">The place of the tile that is drawn.</param>
    /// <param name="y">The place of the tile that is drawn.</param>
    /// <param name="topLayer">The tile is on the highest level shown.</param>
    /// <param name="moverMayLeave">The moving unit is looked for above the tile too: it may just have gone up from it.</param>
    private void DrawUnit(IndexedSurface surface, BattlePosition unitAt, BattlePosition at, int x, int y, bool topLayer, bool moverMayLeave = false)
    {
        var tile = IndexOf(unitAt);
        if (tile < 0) return;
        var found = OverlappingUnit(tile, unitAt.Z);
        var fromAbove = false;
        if (found is null && moverMayLeave && unitAt.Z + 1 < Model.Height && !HasFloor(tile + LevelTiles, unitAt.Z + 1) && Model.UnitAt(tile + LevelTiles) is { } leaving && leaving == MovingUnitId)
            (found, fromAbove) = (Model.Units.GetValueOrDefault(leaving), true);
        if (found is not { Position: { } stands, Look: { } look } unit) return;
        var fromBelow = !fromAbove && Model.UnitAt(tile) != unit.Id;
        var motion = Model.MotionOf(unit.Id);
        var moves = motion.IsMoving;
        if (!moves && (unitAt != at || fromAbove)) return;

        // Of a unit from below only the part inside the tile, and else as much above it as no other tile draws.
        var (above, below) = (FloorHeight, 0);
        if (fromBelow) below = -FloorHeight / 2;
        else if (topLayer) above = 2 * FloorHeight;
        else if (unitAt.Z + 1 < Model.Height && OverlappingUnit(tile + LevelTiles, unitAt.Z + 1)?.Id == unit.Id) above = -FloorHeight / 2;
        // One that moves stays inside the tile's width, as the tiles beside it draw the rest.
        var beside = moves ? 0 : _spriteWidth / 2;
        var mask = new SurfaceRegion(x - beside, y - above, x + _spriteWidth + beside, y + _spriteHeight + below);
        var (offsetX, offsetY) = (unitAt.X - stands.X, unitAt.Y - stands.Y);
        if (moves && !TryMaskMoving(ref mask, unit.Direction, unitAt, at, Beside(motion.Destination), Beside(motion.LastPosition), fromAbove, topLayer, x, y)) return;

        var walk = WalkingOffset(stands, unit.Direction, look.Size, motion);
        int shade;
        if (moves)
        {
            var lowest = Math.Min(stands.Z, motion.Destination.Z);
            var start = MixedShade(stands, stands.Z == lowest ? walk.TerrainLevel : 0);
            var end = MixedShade(motion.Destination, motion.Destination.Z == lowest ? walk.TerrainLevel : 0);
            shade = Interpolate(start, end, walk.Phase, 16);
        }
        else
        {
            shade = MixedShade(fromBelow ? at with { Z = at.Z - 1 } : at, walk.TerrainLevel);
            if (ShowsObstacles && (_terrain.Obstacles(tile) & 1 << UnitObstacle) != 0) shade = ShadePulse(shade);
        }
        // On top of what ReShade makes of it, so that a unit on an undiscovered floor is no black shape then.
        if (Model.Screen.DebugVision == 1) shade = Math.Min(NightVisionShade, shade);
        var (unitX, unitY) = Camera.ConvertMapToScreen(unitAt with { Z = unitAt.Z + (fromAbove ? 1 : fromBelow ? -1 : 0) });
        _unitSprite.Draw(surface, unit, motion, offsetX + offsetY * 2, unitX + Camera.MapOffset.X + walk.X, unitY + Camera.MapOffset.Y + walk.Y, shade, mask, Model.Screen is { Alt: true, Ctrl: false }, _animationFrame);

        BattlePosition Beside(BattlePosition of) => new(of.X + offsetX, of.Y + offsetY, of.Z);
    }

    /// <summary>
    /// The part of a moving unit that a tile draws, so that what stands before the unit hides it wherever it is between its two tiles: false for none. <paramref name="to"/> and <paramref name="from"/> are where
    /// the step leads and began for the part of the unit that is drawn.
    /// </summary>
    private bool TryMaskMoving(ref SurfaceRegion mask, int direction, BattlePosition unitAt, BattlePosition at, BattlePosition to, BattlePosition from, bool fromAbove, bool topLayer, int x, int y)
    {
        // The tile is below the unit, which does not come from it.
        if (fromAbove && from != unitAt) return false;
        // Straight up or down.
        if (SameColumn(from, to)) return at == unitAt;
        var half = _spriteWidth / 2;
        var left = mask with { Left = mask.Left - half, Right = mask.Right - half };
        var right = mask with { Left = mask.Left + half, Right = mask.Right + half };
        if (SameColumn(to, at))
        {
            if (direction == 7) return false;
            if (direction is 0 or 1) mask = mask.Intersect(right);
            else if (direction is 5 or 6) mask = mask.Intersect(left);
            return true;
        }
        if (SameColumn(from, at))
        {
            if (direction == 3) return false;
            if (direction is 1 or 2) mask = mask.Intersect(left);
            else if (direction is 4 or 5) mask = mask.Intersect(right);
            return true;
        }
        // The upper of two levels draws it.
        if (!topLayer && (to.Z > at.Z || from.Z > at.Z)) return false;
        // On its way east or west the unit crosses the corner of the tile between.
        BattlePosition leftOf = at with { X = at.X - 1 }, rightOf = at with { Y = at.Y - 1 };
        if (!(direction == 1 && (to == rightOf || from == leftOf) || direction == 5 && (to == leftOf || from == rightOf))) return false;
        mask = new SurfaceRegion(x, y - 2 * FloorHeight, x + _spriteWidth, y + _spriteHeight);
        return true;

        static bool SameColumn(BattlePosition one, BattlePosition other) => one.X == other.X && one.Y == other.Y;
    }

    /// <summary>
    /// Map::calculateWalkingOffset: how far from its tile a unit is drawn, the terrain level included, how high it stands there and how far its step is, of 16. The unit is on the tile it left until the middle of the
    /// step (<c>BattleUnit::keepWalking</c>) and then on the one it goes to, so that the offset starts again on the other side.
    /// </summary>
    private (int X, int Y, int TerrainLevel, int Phase) WalkingOffset(BattlePosition stands, int direction, int size, in BattleUnitMotion motion)
    {
        if (!motion.IsMoving)
        {
            var level = TerrainLevel(stands, size);
            return (0, level, level, 0);
        }
        var phase = motion.WalkingPhase + motion.DiagonalPhase;
        var end = 8 + 8 * (direction % 2);
        var middle = size > 1 ? direction switch { 0 or 6 or 7 => end, 5 => 12, 1 => 5, _ => 1 } : end / 2;
        var (x, y) = (0, 0);
        if (motion.VerticalDirection != 0) (middle, end) = (4, 8);
        else
        {
            var gone = phase < middle ? phase : phase - end;
            (x, y) = (gone * 2 * StepX[direction], -gone * StepY[direction]);
        }

        // Between the levels of the two tiles, counted from the level that the unit is on.
        var arrives = phase >= middle;
        var from = arrives ? motion.LastPosition : stands;
        var to = motion.Destination;
        var (fromLevel, toLevel) = (TerrainLevel(from, size), TerrainLevel(to, size));
        if (from.Z > to.Z)
        {
            if (arrives) fromLevel -= LevelHeight * (from.Z - to.Z);
            else toLevel += LevelHeight * (from.Z - to.Z);
        }
        else if (from.Z < to.Z)
        {
            if (arrives) fromLevel = LevelHeight * (to.Z - from.Z) - Math.Abs(fromLevel);
            else toLevel = -LevelHeight * (to.Z - from.Z) + Math.Abs(toLevel);
        }
        var between = Interpolate(fromLevel, toLevel, phase, end);
        return (x, y + between, between, end == 16 ? phase : phase * 2);
    }

    /// <summary>Map::getTerrainLevel: a large unit stands as high as the highest of its tiles.</summary>
    private int TerrainLevel(BattlePosition at, int size)
    {
        var highest = 0;
        for (var row = 0; row < size; row++)
            for (var column = 0; column < size; column++)
                if (IndexOf(new BattlePosition(at.X + column, at.Y + row, at.Z)) is >= 0 and var tile) highest = Math.Min(highest, TerrainLevel(tile));
        return highest;
    }

    /// <summary>
    /// Tile::getTerrainLevel. A tile of which the side knows no part may still have black shapes, as stairs that a unit is seen to climb. The level in its view does not count then: the model holds a tile that lost
    /// its last part as it was, and no event but that part's tells of it.
    /// </summary>
    private int TerrainLevel(int tile) => Model.TileAt(tile) is { Parts.Count: > 0 } view ? view.TerrainLevel : Math.Min(_terrain.Object(tile, Floor)?.Look.TerrainLevel ?? 0, _terrain.Object(tile, ObjectPart)?.Look.TerrainLevel ?? 0);

    private int LevelTiles => Model.Width * Model.Length;

    private bool HasOwnFloor(int tile) => _terrain.Object(tile, Floor) is { Look.HasNoFloor: false };

    /// <summary>Tile::hasNoFloor, the other way round: what stands at the very top of the tile below is a floor as well.</summary>
    private bool HasFloor(int tile, int level) => HasOwnFloor(tile) || level > 0 && TerrainLevel(tile - LevelTiles) == -LevelHeight;

    /// <summary>Tile::getOverlappingUnit with <c>TUO_ALWAYS</c>, however short the unit below is. A unit that the player is not shown stands in no one's way here, as the client knows nothing of it.</summary>
    private BattleUnitView? OverlappingUnit(int tile, int level)
    {
        if (Model.UnitAt(tile) is { } own) return Model.Units.GetValueOrDefault(own);
        if (level == 0 || _terrain.Object(tile, ObjectPart) is not null || Model.UnitAt(tile - LevelTiles) is not { } id || HasFloor(tile, level)) return null;
        return Model.Units.GetValueOrDefault(id);
    }

    /// <summary>getMixedTileShade: the shade of a unit whose feet stand in the tile <paramref name="lower"/>, between that tile's shade and the one's above, the higher it stands the more.</summary>
    private int MixedShade(BattlePosition lower, int terrainLevel) => Interpolate(ShadeOf(lower), ShadeOf(lower with { Z = lower.Z + 1 }), -terrainLevel, LevelHeight);

    private int ShadeOf(BattlePosition at) => IndexOf(at) is >= 0 and var tile && Model.SightAt(tile) is { FloorKnown: true } known ? ReShade(known.Shade, at) : DarkShade;

    /// <summary>fmath.h's Interpolate.</summary>
    private static int Interpolate(int from, int to, int step, int steps)
    {
        step = Math.Clamp(step, 0, steps);
        return (from * (steps - step) + to * step) / steps;
    }
}
