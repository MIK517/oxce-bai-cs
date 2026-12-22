using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>What a tile part answers a unit that wants through (<c>Tile::openDoor</c>'s -1, 0, 1 and 4).</summary>
internal enum BattleDoorAnswer
{
    /// <summary>No door the unit can open.</summary>
    None,

    /// <summary>A swinging door.</summary>
    Opens,

    /// <summary>A closed UFO door.</summary>
    UfoDoorOpens,

    NotEnoughTimeUnits,
}

/// <summary>
/// The map's doors (Phase 7 branch 4 S6): <c>Tile::openDoor</c>, <c>checkAdjacentDoors</c> and <c>closeUfoDoors</c>. What a unit pays for a door is
/// <see cref="BattleState.UnitOpensDoor"/>'s.
/// </summary>
internal sealed partial class BattleField
{
    /// <summary>
    /// <c>Tile::openDoor(part, unit, reserve, rClick, kneelReserved)</c> without its change (<see cref="OpenDoor"/>): what the part answers the unit (null for
    /// none, which pays nothing); <paramref name="canPay"/> is whether the unit has the time units.
    /// </summary>
    internal BattleDoorAnswer AskDoor(int tile, BattleTilePart part, BattleUnit? unit, bool canPay)
    {
        if (Map.MapData(tile, part) is not { } data) return BattleDoorAnswer.None;
        if (data.IsDoor)
        {
            // Double-wide units cannot open swinging doors.
            if (unit is { IsBigUnit: true }) return BattleDoorAnswer.None;
            if (!canPay) return BattleDoorAnswer.NotEnoughTimeUnits;
            // Another unit in the doorway keeps it shut (a big unit's other tiles do not count).
            if (UnitOnTile(tile) is { } blocker && blocker != unit && blocker.Position != Map.PositionOf(tile)) return BattleDoorAnswer.None;
            // A door whose alternative lies past its data set's end has no object to turn into (the reference reads out of range; ADR 0040).
            return (uint)data.AlternateMcd < (uint)Map.DataSets[Map.Part(tile, part).Set].Objects.Count ? BattleDoorAnswer.Opens : BattleDoorAnswer.None;
        }
        if (!data.IsUfoDoor || Map.HasDoorFrame(tile, part)) return BattleDoorAnswer.None;
        return canPay ? BattleDoorAnswer.UfoDoorOpens : BattleDoorAnswer.NotEnoughTimeUnits;
    }

    /// <summary>
    /// Opens the door that <see cref="AskDoor"/> found in the part: a swinging door moves to its alternative object, a UFO door's frame is set.
    /// </summary>
    internal void OpenDoor(int tile, BattleTilePart part)
    {
        var data = Map.MapData(tile, part)!;
        if (!data.IsDoor)
        {
            RaiseDoor(tile, part, open: true, swinging: false);
            Map.SetDoorFrame(tile, part, true);
            return;
        }
        RaiseDoor(tile, part, open: true, swinging: true);
        // The alternative goes to the part its own object type names, and then this part is emptied, as the reference's two calls do.
        var set = Map.Part(tile, part).Set;
        SetPart(tile, Map.DataSets[set].Objects[data.AlternateMcd].ObjectType, data.AlternateMcd, set);
        SetPart(tile, part, -1, -1);
    }

    /// <summary>
    /// <c>TileEngine::checkAdjacentDoors</c>: opens the UFO doors of the same part along the wall either side of the one at
    /// <paramref name="position"/> (a run of UFO door parts; one already open does not stop the run). Returns how many it opened and the
    /// door's centre, the starting position moved by half the net offset.
    /// </summary>
    internal (int Opened, BattlePosition Centre) OpenAdjacentDoors(BattlePosition position, BattleTilePart part)
    {
        var west = part == BattleTilePart.WestWall;
        var opened = 0;
        var offset = 0;
        foreach (var step in new[] { 1, -1 })
            for (var i = step; ; i += step)
            {
                var tile = west ? Map.TileAt(position.X, position.Y + i, position.Z) : Map.TileAt(position.X + i, position.Y, position.Z);
                if (tile < 0 || Map.MapData(tile, part) is not { IsUfoDoor: true }) break;
                var answer = AskDoor(tile, part, null, canPay: true);
                if (answer is not (BattleDoorAnswer.Opens or BattleDoorAnswer.UfoDoorOpens)) continue;
                OpenDoor(tile, part);
                // A part that is a swinging door too swings (Tile::openDoor asks that first), and is not counted as a UFO door opened.
                if (answer != BattleDoorAnswer.UfoDoorOpens) continue;
                opened++;
                offset += step;
            }
        offset /= 2; // the middle of the door
        return (opened, west ? position with { Y = position.Y + offset } : position with { X = position.X + offset });
    }

    /// <summary>
    /// <c>TileEngine::closeUfoDoors</c>: closes every open UFO door, except those a big unit stands in the doorway of (a big unit's tile whose
    /// open north wall has the unit's own tile north of it, or whose open west wall has it to the west, keeps that tile's doors). Returns the
    /// number of tiles' doors closed, as the reference does (a tile counts once whatever its doors). Branch 6's end of turn calls it, and
    /// recomputes the light and sight the closed doors change; the AI's tile sight cache is reset when a door closed.
    /// </summary>
    internal int CloseUfoDoors()
    {
        var closed = 0;
        for (var tile = 0; tile < Map.TileCount; tile++)
        {
            if (UnitOnTile(tile) is { IsBigUnit: true } big)
            {
                var position = Map.PositionOf(tile);
                var north = Map.TileAt(position.X, position.Y - 1, position.Z);
                var west = Map.TileAt(position.X - 1, position.Y, position.Z);
                if (Map.IsUfoDoorOpen(tile, BattleTilePart.NorthWall) && north >= 0 && Map.UnitAt(north) == big.Id ||
                    Map.IsUfoDoorOpen(tile, BattleTilePart.WestWall) && west >= 0 && Map.UnitAt(west) == big.Id)
                    continue;
            }
            // Tile::closeUfoDoor: the floor, west wall and north wall; only walls keep a frame here. A tile counts once.
            var any = false;
            foreach (var part in new[] { BattleTilePart.WestWall, BattleTilePart.NorthWall })
                if (Map.IsUfoDoorOpen(tile, part))
                {
                    RaiseDoor(tile, part, open: false, swinging: false);
                    Map.SetDoorFrame(tile, part, false);
                    any = true;
                }
            if (any) closed++;
        }
        if (closed > 0) ResetVisibilityCache();
        return closed;
    }

    /// <summary>
    /// The tiles and wall parts <c>unitOpensDoor</c> checks, for the unit tile (x, y) of its footprint; the right click adds the tiles beside
    /// the diagonal directions.
    /// </summary>
    internal static IEnumerable<(int X, int Y, BattleTilePart Part)> DoorChecks(int direction, int x, int y, bool rightClick)
    {
        const BattleTilePart west = BattleTilePart.WestWall;
        const BattleTilePart north = BattleTilePart.NorthWall;
        switch (direction)
        {
            case 0:
                yield return (0, 0, north);
                if (x != 0) yield return (0, -1, west);
                break;
            case 1:
                yield return (0, 0, north);
                yield return (1, -1, west);
                if (rightClick)
                {
                    yield return (1, 0, west);
                    yield return (1, 0, north);
                }
                break;
            case 2:
                yield return (1, 0, west);
                break;
            case 3:
                if (y == 0) yield return (1, 1, west);
                if (x == 0) yield return (1, 1, north);
                if (rightClick)
                {
                    yield return (1, 0, west);
                    yield return (0, 1, north);
                }
                break;
            case 4:
                yield return (0, 1, north);
                break;
            case 5:
                yield return (0, 0, west);
                yield return (-1, 1, north);
                if (rightClick)
                {
                    yield return (0, 1, west);
                    yield return (0, 1, north);
                }
                break;
            case 6:
                yield return (0, 0, west);
                if (y != 0) yield return (-1, 0, north);
                break;
            case 7:
                yield return (0, 0, west);
                yield return (0, 0, north);
                if (x != 0) yield return (-1, -1, west);
                if (y != 0) yield return (-1, -1, north);
                if (rightClick)
                {
                    yield return (0, -1, west);
                    yield return (-1, 0, north);
                }
                break;
        }
    }
}
