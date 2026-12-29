using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// The end turn button (<c>BattlescapeGame::requestEndTurn</c>): the side on turn ends its turn, and the battle runs every side change up to the next
/// side a human plays (X-COM's, or a hostile or neutral side a second slot controls), with the end of each turn, each unit's start of turn, the
/// environmental conditions and the panics (Phase 7 branch 6 S11). <see cref="UnitId"/> names a unit of the sending slot on the side on turn (any of
/// them, dead or alive, as for the reserve buttons: the reference needs no unit). The fatal wounds confirmation (<c>ConfirmEndMissionState</c>) is the client's.
/// </summary>
public sealed record EndTurn(int UnitId) : IBattleCommand, IUnitCommand, IBackgroundCommand;

/// <summary>
/// A unit's panic or berserk was handled (<c>BattlescapeGame::handlePanickingUnit</c>): the unit panicked (<see cref="Berserk"/> false) or went berserk, and a
/// panicking unit that does not freeze flees (<see cref="Flees"/>: it dropped what it held in its hands and tried to run). X-COM's viewers get it for every unit, as the
/// reference shows its infobox for every unit (ADR 0042, "The panic message"): for one they do not see, <see cref="Seen"/> is false, the flight is left out and the unit is named
/// by its type alone (<see cref="UnitId"/> -1, but for X-COM's own soldier).
/// </summary>
public sealed record UnitPanicked(int UnitId, bool Berserk, bool Flees) : ICampaignEvent
{
    /// <summary>The key that names a non-soldier (<c>BattleUnit::getName</c>: its type, or its race for a type without <c>STR_</c>), empty for a soldier.</summary>
    public string UnitType { get; init; } = "";

    /// <summary>The soldier's name, empty for any other unit.</summary>
    public string Name { get; init; } = "";

    /// <summary>Where the unit was when its panic was handled: the camera centres there before the infobox. Null only for an event made without it.</summary>
    public BattlePosition? Position { get; init; }

    /// <summary>
    /// The sound of the panic (or berserk) that the host chose among the unit's rule's, or its soldier's, as an index of <c>BATTLE.CAT</c>, heard from the middle; every viewer hears the same one, also one that does not see the unit
    /// (ADR 0057). Null when the rules have none, -1 when they name none (<c>panicSound: -1</c>). Both are silent, but with <c>noAlienPanicMessages</c> an unseen unit's panic is a short pause unless this is null.
    /// </summary>
    public int? Sound { get; init; }

    /// <summary>The viewer sees the unit (<c>BattleUnit::getVisible</c>), which <c>noAlienPanicMessages</c> asks; the host's filter clears it.</summary>
    public bool Seen { get; init; } = true;

    /// <summary><c>BattleUnit::getGender</c> (0 male, 1 female): the infobox's message has a form for each.</summary>
    public int Gender { get; init; }
}

/// <summary>
/// The AI plays its side's turn and is at this unit now (<c>SavedBattleGame::getSelectedUnit</c> in <c>BattlescapeGame::handleAI</c>), -1 for one that the viewer's side does not see or for none. The map is hidden behind
/// the message of the hidden movement unless the unit is seen (<c>Map::draw</c>). A unit that comes into sight later is told by <see cref="BattleSightChanged.AiUnitId"/>. It is raised when a side's turn begins that no
/// player plays, at each selection, and when the <paramref name="Progress"/> changed.
/// </summary>
/// <param name="UnitId">The unit.</param>
/// <param name="Side">The side on turn.</param>
/// <param name="Progress">How much of their time units the side's units have used, in percent (<c>Map::refreshAIProgress</c>), as X-COM's screen shows it.</param>
/// <param name="Centers">The camera goes to the unit.</param>
public sealed record AiUnitSelected(int UnitId, BattleFaction Side, int Progress, bool Centers = false) : ICampaignEvent;

/// <summary>A unit of the AI's that charges cries (<c>aggroSound</c>, <c>handleAI</c>), once in its actions. A side that does not see it gets the sound alone (<see cref="BattleSoundHeard"/>).</summary>
public sealed record UnitCried(int UnitId, BattleSound Sound) : ICampaignEvent;

/// <summary>What the infobox of a psi attack that succeeded says (<see cref="PsiAttackNoticed"/>).</summary>
public enum BattlePsiNotice
{
    /// <summary>STR_IS_UNDER_ALIEN_CONTROL, with the victim's name.</summary>
    AlienControl,

    /// <summary>STR_MORALE_ATTACK_SUCCESSFUL.</summary>
    MoraleAttack,

    /// <summary>STR_MIND_CONTROL_SUCCESSFUL.</summary>
    MindControl,

    /// <summary>STR_MIND_CONTROL_SUCCESSFUL_ALT, for an alien that a weapon turns into a civilian (<c>convertToCivilian</c>).</summary>
    MindControlToCivilian,
}

/// <summary>
/// The infobox of a psi attack that succeeded (<c>BattlescapeGame::psiAttackMessage</c>): the victim, which is named only when the aliens control it (else -1). It is shown on X-COM's screen, seen or not, so
/// X-COM's viewers alone get it.
/// </summary>
public sealed record PsiAttackNoticed(int UnitId, BattlePsiNotice Notice) : ICampaignEvent
{
    /// <summary>As <see cref="UnitPanicked.UnitType"/>.</summary>
    public string UnitType { get; init; } = "";

    /// <summary>The soldier's name, empty for any other unit.</summary>
    public string Name { get; init; } = "";

    /// <summary><c>BattleUnit::getGender</c> (0 male, 1 female).</summary>
    public int Gender { get; init; }
}

/// <summary>What a death's or a collapse's infobox says (<see cref="UnitCasualtyNoticed"/>).</summary>
public enum BattleCasualtyNotice
{
    /// <summary>STR_HAS_DIED_FROM_A_FATAL_WOUND.</summary>
    FatalWound,

    /// <summary>STR_HAS_BECOME_UNCONSCIOUS.</summary>
    Unconscious,

    /// <summary>STR_HAS_BEEN_KILLED, under the option <c>battleNotifyDeath</c>.</summary>
    Killed,
}

/// <summary>
/// The notice of a unit of X-COM's that went out (<c>UnitDieBState::think</c>'s last frame, and <c>convertInfected</c> under <c>battleNotifyDeath</c>): it died of a fatal wound, fell
/// unconscious, or was killed. It is shown on X-COM's screen whoever controls the unit, so X-COM's viewers alone get it.
/// </summary>
public sealed record UnitCasualtyNoticed(int UnitId, BattleCasualtyNotice Notice) : ICampaignEvent
{
    /// <summary>As <see cref="UnitPanicked.UnitType"/>.</summary>
    public string UnitType { get; init; } = "";

    /// <summary>The soldier's name, empty for any other unit.</summary>
    public string Name { get; init; } = "";

    /// <summary><c>BattleUnit::getGender</c> (0 male, 1 female).</summary>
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
