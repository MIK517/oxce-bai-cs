using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// The end turn button (<c>BattlescapeGame::requestEndTurn</c>): the side on turn ends its turn, and the battle runs every side change up to the next
/// side a human plays (X-COM's, or a hostile or neutral side a second slot controls), with the end of each turn, each unit's start of turn, the
/// environmental conditions and the panics (Phase 7 branch 6 S11). <see cref="UnitId"/> names a live unit of the sending slot on the side on turn (any of
/// them, as for the reserve buttons: the reference needs no unit). The fatal wounds confirmation (<c>ConfirmEndMissionState</c>) is the client's.
/// </summary>
public sealed record EndTurn(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary>
/// A unit's panic or berserk was handled (<c>BattlescapeGame::handlePanickingUnit</c>): the unit panicked (<see cref="Berserk"/> false) or went berserk, and a
/// panicking unit that does not freeze flees (<see cref="Flees"/>: it dropped what it held in its hands and tried to run).
/// </summary>
public sealed record UnitPanicked(int UnitId, bool Berserk, bool Flees) : ICampaignEvent;
