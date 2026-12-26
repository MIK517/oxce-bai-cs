using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>The time units a side keeps for a shot (<c>btnReserveClick</c>'s four buttons: none, snap, aimed and auto).</summary>
public enum BattleReserveKind
{
    None,
    SnapShot,
    AimedShot,
    AutoShot,
}

/// <summary>
/// A reserve button of the battlescape (<c>BattlescapeState::btnReserveClick</c> calling <c>BattlescapeGame::setTUReserved</c>): the saved time unit reserve becomes
/// <see cref="Kind"/>. <see cref="UnitId"/> names a unit of the sending slot (the selected one, or, with none selected, any of its units, even one that is out:
/// the reference needs no unit, only that the buttons are allowed, <c>allowButtons</c>). As with <see cref="SelectUnit"/>, only the side-owning slot writes the saved reserve (ADR 0039).
/// </summary>
public sealed record SetTimeUnitReserve(int UnitId, BattleReserveKind Kind) : IBattleCommand, IUnitCommand;

/// <summary>The kneel reserve button (<c>btnReserveKneelClick</c>): the saved <c>kneelReserved</c> is flipped. Written by the side-owning slot like <see cref="SetTimeUnitReserve"/>.</summary>
public sealed record ToggleKneelReserve(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary>
/// The right click on the unit's numbers (<c>btnStatsClick</c>, <c>SavedBattleGame::setNameDisplay</c>): the battlescape shows the soldiers' names with their stat strings, or their
/// callsigns. It is the whole battle's and is saved with it, so every player of X-COM's side may set it, in X-COM's turn, with a unit of theirs.
/// </summary>
public sealed record SetNameDisplay(int UnitId, bool Names) : IBattleCommand, IUnitCommand;

/// <summary>The battlescape shows the soldiers' names now, or their callsigns.</summary>
public sealed record NameDisplayChanged(int UnitId, bool Names) : ICampaignEvent;

/// <summary>
/// The personal light's key (<c>btnPersonalLightingClick</c>, <c>TileEngine::togglePersonalLighting</c>): the light of all X-COM's units goes on or off, for the whole battle. It says which, so that
/// two players who press at once ask for the same. <see cref="UnitId"/> names a unit of the sending slot, as in <see cref="SetTimeUnitReserve"/>. <see cref="PersonalLightToggled"/> follows a change.
/// </summary>
public sealed record SetPersonalLight(int UnitId, bool On) : IBattleCommand, IUnitCommand;

/// <summary>
/// <c>Map::persistToggles</c>: a player's night vision and brightness (<c>_debugVisionMode</c>, 0 to 2) as the player last set them. They change only how that player's map is drawn; the host keeps
/// them where <c>oxceToggleNightVisionType</c> and <c>oxceToggleBrightnessType</c> say, for the next time the battle opens. <see cref="UnitId"/> names a unit of the sending slot.
/// </summary>
public sealed record KeepMapVision(int UnitId, bool NightVision, int Brightness) : IBattleCommand, IUnitCommand;

/// <summary>
/// Alt and C over the map: the unit of X-COM's side on the tile, or the one whose top reaches into it (<c>Tile::getOverlappingUnit</c>), takes the next of four markers, or none after the last
/// (<c>BattleUnit::setCustomMarker</c>). It is saved with the unit. <see cref="UnitId"/> names a unit of the sending slot.
/// </summary>
public sealed record MarkUnit(int UnitId, BattlePosition Position) : IBattleCommand, IUnitCommand;

/// <summary>A unit's custom marker now, 0 for none.</summary>
public sealed record UnitMarked(int UnitId, int Marker) : ICampaignEvent;

/// <summary>
/// Ctrl, Shift and Del: the units of the side on turn that are not out give up their time units (<c>BattleUnit::clearTimeUnits</c>), those of the sending slot, which <see cref="UnitId"/> names.
/// A <see cref="TimeUnitsCleared"/> for each follows.
/// </summary>
public sealed record ClearAllTimeUnits(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary>
/// The hand buttons' first step (<c>btnLeftHandItemClick</c>, <c>btnRightHandItemClick</c>: <c>setActiveLeftHand</c>, <c>setActiveRightHand</c>): the unit's active hand becomes the one clicked.
/// It picks the weapon of a unit with two of equal cost (<c>getMainHandWeapon</c>) and is saved.
/// </summary>
public sealed record SetActiveHand(int UnitId, bool RightHand) : IBattleCommand, IUnitCommand;

/// <summary>
/// The hand buttons' right click (<c>toggleRightHandForReactions</c>, <c>toggleLeftHandForReactions</c>): without <see cref="Ctrl"/> the hand becomes the preferred one for reactions, or stops being it
/// and the hand's reactions are enabled; with it the preferred flag is dropped if it was this hand's and the hand's reactions are disabled or enabled again. Saved with the unit.
/// </summary>
public sealed record ToggleHandForReactions(int UnitId, bool RightHand, bool Ctrl) : IBattleCommand, IUnitCommand;

/// <summary>A hand's reaction flags were toggled: the unit's preferred hand now, and whether each hand's reactions are disabled.</summary>
public sealed record HandForReactionsChanged(int UnitId, string PreferredHand, bool LeftDisabled, bool RightDisabled) : ICampaignEvent;

/// <summary>A unit's active hand was set.</summary>
public sealed record ActiveHandChanged(int UnitId, bool RightHand) : ICampaignEvent;

/// <summary>A reserve was set: the reserve now in force for the side and whether the saved battle was written (the side-owning slot's command) or not.</summary>
public sealed record TimeUnitReserveChanged(int UnitId, BattleReserveKind Kind, bool KneelReserved, bool Saved) : ICampaignEvent;
