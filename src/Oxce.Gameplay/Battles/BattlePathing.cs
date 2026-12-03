using Oxce.Gameplay.Contracts;
using static Oxce.Gameplay.Battles.BattleBigWalls;

namespace Oxce.Gameplay.Battles;

/// <summary>Pathfinding's big wall types (<c>BIGWALL_*</c>): an object part's <see cref="BattleMapData.BigWall"/>.</summary>
internal static class BattleBigWalls
{
    public const int BigWallBlock = 1;
    public const int BigWallNesw = 2;
    public const int BigWallNwse = 3;
    public const int BigWallWest = 4;
    public const int BigWallNorth = 5;
    public const int BigWallEast = 6;
    public const int BigWallSouth = 7;
    public const int BigWallEastAndSouth = 8;
    public const int BigWallWestAndNorth = 9;
}

/// <summary>
/// The wall checks of <c>Pathfinding::isBlockedDirection</c> and <c>isBlocked</c>:
/// west and north walls, big walls in the object part and the neighbouring tiles' facing big walls, impassable wall
/// parts and, for a guided missile, doors that are not open. The floor part (units in the way, falling) belongs to pathfinding (Phase 7 branch 4); no direction here asks
/// for it (<see cref="BattlePathfinder"/> adds it). <c>strictBlockedChecking</c> is a parameter, off by default.
/// </summary>
internal static class BattlePathing
{
    /// <summary>Pathfinding::INVALID_MOVE_COST.</summary>
    public const int InvalidMoveCost = 255;

    private enum Part { WestWall, NorthWall, BigWall }

    /// <summary>Whether something blocks a move from the tile in a direction (0 north, clockwise to 7 north-west).</summary>
    public static bool IsBlockedDirection(BattleMap map, int movementType, BattlePosition start, int direction, bool strict = false, bool missile = false)
    {
        var north = start with { Y = start.Y - 1 };
        var east = start with { X = start.X + 1 };
        var south = start with { Y = start.Y + 1 };
        var west = start with { X = start.X - 1 };
        bool Blocked(BattlePosition position, Part part, int exclusion = 0) => IsBlocked(map, movementType, position, part, exclusion, missile);
        return direction switch
        {
            0 => Blocked(start, Part.NorthWall) || strict && Blocked(north, Part.BigWall, BigWallNorth),
            1 => Blocked(start, Part.NorthWall) || Blocked(north with { X = start.X + 1 }, Part.WestWall) || Blocked(east, Part.WestWall) ||
                Blocked(east, Part.NorthWall) || Blocked(east, Part.BigWall, BigWallNesw) || Blocked(north, Part.BigWall, BigWallNesw),
            2 => Blocked(east, Part.WestWall) || strict && Blocked(east, Part.BigWall, BigWallEast),
            3 => Blocked(east, Part.WestWall) || Blocked(south, Part.NorthWall) || Blocked(south with { X = start.X + 1 }, Part.NorthWall) ||
                Blocked(south with { X = start.X + 1 }, Part.WestWall) || Blocked(east, Part.BigWall, BigWallNwse) ||
                Blocked(south, Part.BigWall, BigWallNwse),
            4 => Blocked(south, Part.NorthWall) || strict && Blocked(south, Part.BigWall, BigWallSouth),
            5 => Blocked(start, Part.WestWall) || Blocked(south, Part.WestWall) || Blocked(south, Part.NorthWall) ||
                Blocked(south, Part.BigWall, BigWallNesw) || Blocked(west, Part.BigWall, BigWallNesw) ||
                Blocked(south with { X = start.X - 1 }, Part.NorthWall),
            6 => Blocked(start, Part.WestWall) || strict && Blocked(west, Part.BigWall, BigWallWest),
            7 => Blocked(start, Part.WestWall) || Blocked(start, Part.NorthWall) || Blocked(west, Part.NorthWall) ||
                Blocked(north, Part.WestWall) || Blocked(north, Part.BigWall, BigWallNwse) || Blocked(west, Part.BigWall, BigWallNwse),
            _ => false,
        };
    }

    /// <summary>Pathfinding::isBlocked for a wall or big wall part; outside the map is blocked. A missile's path is also blocked by a door that is not open.</summary>
    private static bool IsBlocked(BattleMap map, int movementType, BattlePosition position, Part part, int bigWallExclusion, bool missile)
    {
        if (!map.Contains(position)) return true;
        var tile = map.TileIndex(position);
        var bigWall = map.MapData(tile, BattleTilePart.ObjectPart)?.BigWall ?? 0;
        if (part == Part.BigWall) return bigWall != 0 && bigWall <= BigWallNwse && bigWall != bigWallExclusion;
        var (wallPart, own, neighbourOffset, facing) = part == Part.WestWall
            ? (BattleTilePart.WestWall, BigWallWest, position with { X = position.X - 1 }, BigWallEast)
            : (BattleTilePart.NorthWall, BigWallNorth, position with { Y = position.Y - 1 }, BigWallSouth);
        if (bigWall == own || bigWall == BigWallWestAndNorth) return true;
        if (!map.Contains(neighbourOffset)) return true;
        var neighbour = map.MapData(map.TileIndex(neighbourOffset), BattleTilePart.ObjectPart)?.BigWall ?? 0;
        if (neighbour == facing || neighbour == BigWallEastAndSouth) return true;
        // missiles can't pathfind through closed doors.
        if (missile && map.MapData(tile, wallPart) is { } door && (door.IsDoor || door.IsUfoDoor && !map.IsUfoDoorOpen(tile, wallPart))) return true;
        return map.TimeUnitCost(tile, wallPart, movementType) == InvalidMoveCost;
    }
}
