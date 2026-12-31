using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// Turning a unit towards a tile (<c>BattlescapeGame::secondaryAction</c>, the right click: <c>UnitTurnBState</c>): the unit turns one eighth
/// at a time, paying its armor's turn cost for each, until it faces the tile, runs out of time units or reserved time units, or sees a unit
/// it had not seen this turn. A unit that already faces the tile tries the door in front of it (<c>unitOpensDoor</c>): a swinging door or a
/// UFO door in the tiles its direction looks at opens for the door's time units. <see cref="Turret"/> is Ctrl with the option <c>strafe</c>, which is the player's own: the
/// client asks and the host takes it, as with the way of a walk. A unit with a turret then turns that alone, for one time unit an eighth. <see cref="Aiming"/> is a turn while the player aims
/// (<c>BattleAction::targeting</c>): it turns a turret alone too, and it asks for no reserve, tries no door and does not stop at a new sighting.
/// </summary>
public sealed record TurnUnit(int UnitId, BattlePosition Target, bool Turret = false, bool Aiming = false) : IBattleCommand, IUnitCommand;

/// <summary>
/// The kneel button (<c>BattlescapeState::btnKneelClick</c>, <c>BattlescapeGame::kneel</c>): the unit kneels, or stands up when it kneels,
/// for the time units the change costs.
/// </summary>
public sealed record KneelUnit(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary>
/// How a unit moves along a path (<c>BattleActionMove</c> without the guided missile), as a player asks for it: what the armor does not allow is a normal walk
/// (<c>BattlescapeGame::primaryAction</c>).
/// </summary>
public enum BattleMoveType
{
    Normal = 0,
    Run = 1,
    Strafe = 2,
    Sneak = 3,

    /// <summary>Ctrl alone: a run over a path of more than one step, else a strafe.</summary>
    RunOrStrafe = 4,
}

/// <summary>
/// Walking, or flying, to a tile (<c>BattlescapeGame::primaryAction</c>'s "start walking" and <c>UnitWalkBState</c>): the path is calculated for the
/// move type, and the unit follows it to its end or until something stops it (a unit newly spotted, running out of time units or energy, the reserved
/// time units, a unit in the way). <see cref="IgnoreSpottedEnemies"/> is Shift: the walk does not stop on a newly spotted unit (a run with
/// <c>extendedRunningCost</c> ignores them as well).
/// </summary>
public sealed record WalkUnit(int UnitId, BattlePosition Target, BattleMoveType Move = BattleMoveType.Normal, bool IgnoreSpottedEnemies = false)
    : IBattleCommand, IUnitCommand
{
    /// <summary>
    /// How many steps the command takes at most, for a client that walks a tile a command so that the player can cancel between them (ADR 0055); 0 for the whole walk. What a step
    /// started ends in it: a fall, a jump from a ladder to a ledge, and the steps until a new sighting has stopped the walk or what waits for its end has run may follow in the same command.
    /// It also ends before the step for which it opened a UFO's door, so that the player can cancel while the door opens.
    /// </summary>
    public int StepLimit { get; init; }

    /// <summary>
    /// The rest of a walk that a <see cref="StepLimit"/> ended, as <see cref="UnitWalkEnded.Rest"/> told it: the directions (0-7, 8 up, 9 down), first step first. The unit follows them without
    /// a new plan, and a turn costs nothing. None left is a walk that the player cancelled (<c>UnitWalkBState::cancel</c>): it ends where the unit stands. Null plans the way to <see cref="Target"/>, which stays the
    /// walk's target for every step. The unit's checks are those of any walk.
    /// </summary>
    public IReadOnlyList<int>? Route { get; init; }

    /// <summary><see cref="BattleWalkRest.KeepsFacing"/> of the rest that <see cref="Route"/> is; only with a route and <see cref="BattleMoveType.Strafe"/>.</summary>
    public bool KeepsFacing { get; init; }

    /// <summary><see cref="BattleWalkRest.SpottedCount"/> of the rest that <see cref="Route"/> is; 0 without a route, and never more than the unit has spotted this turn.</summary>
    public int SpottedCount { get; init; }

    /// <summary>Whether a refusal of a walk found a way and only its first step could not be made. The reference's walk has begun then, and ends at once.</summary>
    /// <param name="code">The refusal's code.</param>
    public static bool FoundWay(string code) => code == BattleMovementReasons.WalkPathBlocked.Code || code == BattleMovementReasons.WalkNotEnoughTimeUnits.Code || code == BattleMovementReasons.WalkNotEnoughEnergy.Code ||
        code == BattleMovementReasons.WalkTimeUnitsReserved.Code || code == BattleMovementReasons.WalkUnitInTheWay.Code;
}

/// <summary>The unit up and down buttons (<c>BattlescapeGame::moveUpDown</c>): a flying unit, or one on a ladder or a lift, moves one level.</summary>
public sealed record MoveUnitUpDown(int UnitId, bool Up) : IBattleCommand, IUnitCommand;

/// <summary>Why a walk ended.</summary>
public enum BattleWalkStop
{
    /// <summary>The unit followed its path to the end.</summary>
    Arrived,

    /// <summary>A step or a turn showed the unit one it had not seen this turn, so the walk stopped there.</summary>
    SpottedUnits,

    /// <summary>The unit could not pay the next step's time units.</summary>
    NotEnoughTimeUnits,

    /// <summary>The unit could not pay the next step's energy.</summary>
    NotEnoughEnergy,

    /// <summary>The next step would have used the time units reserved for the unit's weapon or kneeling.</summary>
    ReservedTimeUnits,

    /// <summary>The next step is impossible (the cost the pathfinding gives is invalid).</summary>
    PathBlocked,

    /// <summary>Another unit stands where the next step goes.</summary>
    UnitInTheWay,

    /// <summary>The unit is out of action.</summary>
    Incapacitated,

    /// <summary>A step set off a proximity grenade or a death trap next to the unit, and the walk ended there (Phase 7 branch 5 S8).</summary>
    ProximityExplosion,

    /// <summary>The step drew reaction fire (<c>UnitWalkBState</c>: unit got fired upon, stop walking); the reactions run once the walk ended (Phase 7 branch 5 S9).</summary>
    ReactionFire,

    /// <summary>A brutal AI unit opened a UFO door on its way and dropped the walk to think again (<c>UnitWalkBState</c>).</summary>
    Reconsidered,

    /// <summary>The steps that the command asked for are taken (<see cref="WalkUnit.StepLimit"/>), and <see cref="UnitWalkEnded.Rest"/> has the others.</summary>
    StepLimit,
}

/// <summary>
/// What is left of a walk after the steps that a command asked for: <see cref="Move"/>, <see cref="Directions"/>, <see cref="KeepsFacing"/> and <see cref="SpottedCount"/> are the <see cref="WalkUnit.Move"/>,
/// <see cref="WalkUnit.Route"/>, <see cref="WalkUnit.KeepsFacing"/> and <see cref="WalkUnit.SpottedCount"/> of the command that goes on. The way of moving is the one that the unit walks with, never <see cref="BattleMoveType.RunOrStrafe"/>. <see cref="PlayerSlot"/> is the player whose unit it is, who
/// alone is told, as the way leads over tiles that the side may not know.
/// </summary>
public sealed record BattleWalkRest(int PlayerSlot, BattleMoveType Move, IReadOnlyList<int> Directions)
{
    /// <summary>A strafe to the next tile that takes a longer way round: the unit keeps its facing all the way (<c>Pathfinding::getStrafeMove</c>).</summary>
    public bool KeepsFacing { get; init; }

    /// <summary>How many enemies the unit has first seen through the door that it opened, which stops the walk after the next step (<c>_numUnitsSpotted</c>).</summary>
    public int SpottedCount { get; init; }
}

/// <summary>One step of a walk: a tile in a direction (0-7, 8 up, 9 down), what it cost and where the unit stands afterwards (a step down stairs or off an edge differs from the neighbour tile).</summary>
public sealed record UnitStepped(int UnitId, BattlePosition From, BattlePosition To, int Direction, int TimeUnitsSpent, int EnergySpent) : ICampaignEvent
{
    /// <summary>What the sounds of the step's phases follow from.</summary>
    public BattleStepSounds? Sounds { get; init; }
}

/// <summary>A turn of one eighth during a walk: the direction now and the time units it cost (turning is free except before the first step).</summary>
public sealed record UnitWalkTurned(int UnitId, int Direction, int TimeUnitsSpent) : ICampaignEvent;

/// <summary>A door opened on the way: what happened, how many door parts opened, where light and sight were updated and the time units it cost.</summary>
public sealed record UnitWalkOpenedDoor(int UnitId, BattleDoorResult Door, int DoorsOpened, BattlePosition? DoorCentre, int TimeUnitsSpent) : ICampaignEvent
{
    /// <summary>The door's sound (<c>DOOR_OPEN</c>, <c>SLIDING_DOOR_OPEN</c>), which is heard of an unseen unit too; null when none opened.</summary>
    public BattleSound? Sound { get; init; }
}

/// <summary>
/// A unit moved by gravity (<c>UnitFallBState</c>), without a sound: it fell, or it stepped aside from under a falling unit. A fall is straight down, a level at a time, and the step aside, when X or Y differ, comes
/// before it. Raised when the unit has landed, before what its landing does (or its death there).
/// </summary>
public sealed record UnitFell(int UnitId, BattlePosition From, BattlePosition To) : ICampaignEvent;

/// <summary>The units a walker saw for the first time this turn (the walk stopped there unless it ignores them).</summary>
public sealed record UnitsSpotted(int UnitId, IReadOnlyList<int> Spotted) : ICampaignEvent;

/// <summary>
/// A walk ended: why, how many steps it took and what it cost in all (the kneel, the doors, the turns before the first step and the steps). <c>Position</c> is the tile the unit stands on, or lies
/// on when it is out (a <see cref="BattleWalkStop.ProximityExplosion"/> can take the unit out); it is (-1, -1, -1) only for a unit that has no tile at all to report.
/// </summary>
public sealed record UnitWalkEnded(int UnitId, BattleWalkStop Stop, int Steps, int TimeUnitsSpent, int EnergySpent, BattlePosition Position) : ICampaignEvent
{
    /// <summary>The language key that the battlescape warns with (<c>BattleAction::result</c>, or the reserve's own warning), or "". The unit's own side alone is told.</summary>
    public string Result { get; init; } = "";

    /// <summary>The way that is left after a <see cref="BattleWalkStop.StepLimit"/>, else null.</summary>
    public BattleWalkRest? Rest { get; init; }
}

/// <summary>Why a turn ended.</summary>
public enum BattleTurnStop
{
    /// <summary>The unit faces the tile.</summary>
    Arrived,

    /// <summary>The unit already faced the tile (or stands on it): nothing happened.</summary>
    NoTurn,

    /// <summary>A step of the turn showed the unit one it had not seen this turn, so the turn stopped there.</summary>
    SpottedUnits,

    /// <summary>The unit could not pay the next eighth.</summary>
    NotEnoughTimeUnits,

    /// <summary>Paying the next eighth would have used the time units reserved for the unit's weapon or kneeling.</summary>
    ReservedTimeUnits,
}

/// <summary>
/// A unit turned (possibly not all the way): its direction now, the eighths it turned and the time units it paid. A unit that did not turn
/// may have tried a door: <see cref="Door"/> says what happened, <see cref="DoorsOpened"/> how many door parts opened and
/// <see cref="DoorCentre"/> where light and sight were updated; the time units it paid are those of the door.
/// </summary>
public sealed record UnitTurned(int UnitId, int Direction, int Eighths, int TimeUnitsSpent, BattleTurnStop Stop,
    BattleDoorResult Door = BattleDoorResult.None, int DoorsOpened = 0, BattlePosition? DoorCentre = null) : ICampaignEvent
{
    /// <summary>The door's sound, as <see cref="UnitWalkOpenedDoor.Sound"/>.</summary>
    public BattleSound? Sound { get; init; }

    /// <summary>As <see cref="UnitWalkEnded.Result"/>.</summary>
    public string Result { get; init; } = "";

    /// <summary>The turret turned (or was to turn) alone: <see cref="Direction"/> is the turret's, and the body stays as it was. Otherwise <see cref="Direction"/> is the body's,
    /// and a turret turns along by the same eighths, so that it keeps its angle to the body.</summary>
    public bool Turret { get; init; }

    /// <summary>The unit faces the other way at once, as before a reaction or between the shots of a spray, instead of an eighth at a time (<c>UnitTurnBState</c>).</summary>
    public bool AtOnce { get; init; }
}

/// <summary>A unit kneeled or stood up (<see cref="Kneeling"/> is whether it kneels now), paying <see cref="TimeUnitsSpent"/>.</summary>
public sealed record UnitKneeled(int UnitId, bool Kneeling, int TimeUnitsSpent) : ICampaignEvent;

/// <summary>The reasons turning and kneeling refuse.</summary>
internal static class BattleMovementReasons
{
    /// <summary>The reference's results of a turn, a step or a kneel that the unit cannot pay.</summary>
    internal const string TimeUnitsKey = "STR_NOT_ENOUGH_TIME_UNITS", EnergyKey = "STR_NOT_ENOUGH_ENERGY";

    internal static readonly CampaignReason TurnTargetOutside = new("battle.turn-target-outside-map",
        "The tile to turn towards lies outside the map.");

    internal static readonly CampaignReason TurnTimeUnitsReserved = new("battle.turn-time-units-reserved",
        "Turning would use the time units reserved for the unit's weapon or for kneeling.");

    internal static readonly CampaignReason TurnNotEnoughTimeUnits = new("battle.turn-not-enough-time-units",
        "The unit has not enough time units to turn.")
    { TextKey = TimeUnitsKey };

    internal static readonly CampaignReason KneelNotAllowed = new("battle.kneel-not-allowed",
        "The unit's armor does not allow kneeling.");

    internal static readonly CampaignReason KneelFloating = new("battle.kneel-floating",
        "A floating unit cannot kneel.");

    internal static readonly CampaignReason KneelTimeUnitsReserved = new("battle.kneel-time-units-reserved",
        "Changing stance would use the time units reserved for the unit's weapon or for kneeling.");

    internal static readonly CampaignReason KneelNotEnoughTimeUnits = new("battle.kneel-not-enough-time-units",
        "The unit has not enough time units to change its stance.")
    { TextKey = TimeUnitsKey };

    internal static readonly CampaignReason WalkTargetOutside = new("battle.walk-target-outside-map",
        "The tile to walk to lies outside the map.");

    internal static readonly CampaignReason WalkNotAllowed = new("battle.walk-not-allowed",
        "The unit's armor does not allow moving.");

    internal static readonly CampaignReason WalkMoveNotAllowed = new("battle.walk-move-not-allowed",
        "The way of moving is none of those that a player can ask for.");

    internal static readonly CampaignReason WalkNoPath = new("battle.walk-no-path",
        "There is no path to the tile.");

    internal static readonly CampaignReason WalkRouteInvalid = new("battle.walk-route-invalid",
        "The step limit is below zero, or the rest of the walk is none that the host tells: a direction that does not exist, more steps than the map has tiles, a way of moving that is not decided, a facing kept without a strafe, or a number of enemies seen that the unit has not seen this turn.");

    internal static readonly CampaignReason WalkPathBlocked = new("battle.walk-blocked",
        "The first step of the path cannot be taken.");

    internal static readonly CampaignReason WalkNotEnoughTimeUnits = new("battle.walk-not-enough-time-units",
        "The unit has not enough time units for the first step.")
    { TextKey = TimeUnitsKey };

    internal static readonly CampaignReason WalkNotEnoughEnergy = new("battle.walk-not-enough-energy",
        "The unit has not enough energy for the first step.")
    { TextKey = EnergyKey };

    internal static readonly CampaignReason WalkTimeUnitsReserved = new("battle.walk-time-units-reserved",
        "The first step would use the time units reserved for the unit's weapon or for kneeling.");

    internal static readonly CampaignReason WalkUnitBusy = new("battle.walk-unit-not-standing",
        "The unit is not standing: it is turning, walking, falling, or in the middle of another action, which a walk does not resume. (A panicking or berserk unit is refused too: the panics run before a command, but a loaded save can hold one the load did not handle, at the first turn or for a unit whose side is not the one on turn.)");

    internal static readonly CampaignReason WalkUnitInTheWay = new("battle.walk-unit-in-the-way",
        "Another unit stands where the first step goes.");

    internal static readonly CampaignReason UpDownImpossible = new("battle.up-down-impossible",
        "The unit cannot move up or down from where it is.");
}
