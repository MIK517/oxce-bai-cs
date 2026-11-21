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
