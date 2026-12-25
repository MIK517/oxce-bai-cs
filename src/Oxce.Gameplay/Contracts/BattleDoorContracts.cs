namespace Oxce.Gameplay.Contracts;

/// <summary>What a unit's try at a door did (the result of <c>TileEngine::unitOpensDoor</c>).</summary>
public enum BattleDoorResult
{
    /// <summary>-1: no door to open (or one the unit cannot open: a big unit at a swinging door, a unit standing in the doorway).</summary>
    None,

    /// <summary>0: a swinging door opened.</summary>
    Opened,

    /// <summary>1: a UFO door (and the UFO doors next to it) opened. The reference animates this over frames; the port opens it at once.</summary>
    UfoDoorOpened,

    /// <summary>4: the unit has not enough time units (or energy) for the door; nothing changed.</summary>
    NotEnoughTimeUnits,

    /// <summary>5: opening it would break the time units reserved for the unit's weapon or kneeling; the door is open but nothing was paid.</summary>
    ReservedTimeUnits,
}

/// <summary>Where a unit looks for a door on its way: the rules open it there, and a client waits there for a UFO's to open.</summary>
public static class BattleDoorChecks
{
    /// <summary>
    /// The tiles and wall parts <c>unitOpensDoor</c> checks, for the unit tile (x, y) of its footprint; the right click adds the tiles beside
    /// the diagonal directions.
    /// </summary>
    public static IEnumerable<(int X, int Y, BattleTilePart Part)> Of(int direction, int x, int y, bool rightClick)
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
