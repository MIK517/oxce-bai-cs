using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// The end turn button (<c>BattlescapeGame::requestEndTurn</c>): the side on turn ends its turn, and the battle runs every side change up to the next
/// side a human plays (X-COM's, or a hostile or neutral side a second slot controls), with the end of each turn, each unit's start of turn, the
/// environmental conditions and the panics (Phase 7 branch 6 S11). <see cref="UnitId"/> names a live unit of the sending slot on the side on turn (any of
/// them, as for the reserve buttons: the reference needs no unit). The fatal wounds confirmation (<c>ConfirmEndMissionState</c>) is the client's.
/// </summary>
public sealed record EndTurn(int UnitId) : IBattleCommand, IUnitCommand, IBackgroundCommand;

/// <summary>
/// A unit's panic or berserk was handled (<c>BattlescapeGame::handlePanickingUnit</c>): the unit panicked (<see cref="Berserk"/> false) or went berserk, and a
/// panicking unit that does not freeze flees (<see cref="Flees"/>: it dropped what it held in its hands and tried to run).
/// </summary>
public sealed record UnitPanicked(int UnitId, bool Berserk, bool Flees) : ICampaignEvent
{
    /// <summary>The unit rule's type key for a non-soldier (the infobox names an alien by its localized type), empty for a soldier, whose name the campaign holds and the battle has no copy of.</summary>
    public string UnitType { get; init; } = "";

    /// <summary><c>BattleUnit::getGender</c> (0 male, 1 female): the infobox's message has a form for each.</summary>
    public int Gender { get; init; }
}

/// <summary>
/// <c>NextTurnState</c> was pushed for the side that is now on turn (<c>BattlescapeGame::endTurn</c> pushes it at every side's start but the neutral side's, which it
/// follows only when the battle is complete, and not at all when the end check finished the battle first). What the end of the previous side's turn did (the terrain
/// explosions and deaths after the side change) happened before it; the conditions, reinforcements and panics that follow come after it. It names no unit, so every viewer gets it.
/// </summary>
public sealed record NextTurnScreenPushed(int Turn, BattleFaction Side) : ICampaignEvent;

/// <summary>
/// The mission is over by the option <c>battleAutoEnd</c> with every alien down, but <paramref name="Soldiers"/> soldiers of X-COM still have fatal wounds
/// (<c>BattlescapeGame::requestEndTurn</c> raises <c>ConfirmEndMissionState</c>): the turn goes on until the client sends <see cref="EndTurn"/> (the window's OK button) or
/// plays on (its Cancel). It names no unit, so every viewer gets it.
/// </summary>
public sealed record EndMissionConfirmationAsked(int Soldiers) : ICampaignEvent;

/// <summary>X-COM's turn started with bug hunt mode on (<c>NextTurnState::checkBugHuntMode</c>, then <c>BattlescapeState::bugHuntMessage</c>): the battlescape shows "STR_BUG_HUNT_ACTIVATED".</summary>
public sealed record BugHuntModeActive : ICampaignEvent;

/// <summary>
/// The zero time units button (<c>BattlescapeState::btnZeroTUsClick</c>, <c>BattleUnit::clearTimeUnits</c>): the unit gives up its time units. <see cref="UnitId"/> names a live
/// unit of the side on turn, as the selection commands do (the reference clears the selected unit's).
/// </summary>
public sealed record ClearTimeUnits(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary>A unit's time units were cleared by <see cref="ClearTimeUnits"/>; its own side's event.</summary>
public sealed record TimeUnitsCleared(int UnitId) : ICampaignEvent;

/// <summary>
/// The environment hurt someone of <paramref name="Faction"/> when its turn began (<c>NextTurnState::applyEnvironmentalConditionToFaction</c> returning true): the next-turn
/// screen shows the condition's <paramref name="Message"/> (a string key; may be empty) in its <paramref name="Color"/>. It names no unit, so every viewer gets it.
/// </summary>
public sealed record EnvironmentalConditionApplied(BattleFaction Faction, string Message, int Color) : ICampaignEvent;
