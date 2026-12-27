using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// The player's <c>autoCombat</c> switch (ADR 0056): the key's (<c>keyToggleAutoPlay</c>), and the one that a client sends when its option changes in the options. <see cref="UnitId"/> names a unit of
/// the sending slot, dead or alive.
/// </summary>
public sealed record SetAutoCombat(int UnitId, bool On) : IBattleCommand, IUnitCommand;

/// <summary>
/// A player's switch was set: by his command, when that changed it, or by the rules, at the opening of a battle (<c>autoCombatEachCombat</c> off) and at a new turn (<c>autoCombatEachTurn</c> off), also when it was
/// off. The reference writes the option itself, so his client does. A loaded battle tells nothing: <see cref="BattleAutoCombatView.On"/> has what the load left.
/// </summary>
public sealed record AutoCombatChanged(int PlayerSlot, bool On) : ICampaignEvent;

/// <summary>Whether the AI may play the unit (<c>setAllowAutoCombat</c>) and whether it then charges (<c>setLeeroyJenkins</c>), from the battle's list of <c>SoldiersAIState</c>; null leaves a flag as it is. The soldier keeps his own flags.</summary>
public sealed record SetUnitAutoCombat(int UnitId, bool? Allowed = null, bool? LeeroyJenkins = null) : IBattleCommand, IUnitCommand;

/// <summary>A unit's flags are these now. The unit's whole side hears it.</summary>
public sealed record UnitAutoCombatChanged(int UnitId, bool Allowed, bool LeeroyJenkins) : ICampaignEvent;

/// <summary>
/// One think of the AI that plays the player's units (<c>BattlescapeGame::think</c>): the selected unit's panic or its next action, or, when it is done, the selection of another
/// (<see cref="UnitSelected"/>). <see cref="UnitId"/> is the unit that the client has selected; with <see cref="Selected"/> false it has none, any unit of the slot names the sender, and the slot's first unit
/// that may still be selected is. A unit that the player plays himself is refused and not skipped. Once no unit can be selected (<see cref="AutoCombatFinished"/>) the turn ends without a confirmation; while
/// another player of the side still has one it does not, and he or an <see cref="EndTurn"/> ends it.
/// </summary>
public sealed record PlayAutoCombat(int UnitId, bool Selected = true) : IBattleCommand, IUnitCommand, IBackgroundCommand;

/// <summary>The AI found no unit of the player's to go on with: he has none selected.</summary>
public sealed record AutoCombatFinished(int PlayerSlot) : ICampaignEvent;

/// <summary>The AI's action for a player's unit did nothing: <paramref name="Reason"/> is the message's key, which <c>popState</c> warns with. The unit's whole side hears it, as <see cref="UnitAttackStopped"/>; a client warns of its own units.</summary>
public sealed record AiActionStopped(int UnitId, string Reason) : ICampaignEvent;

/// <summary>A player's switch, whether the units' own flags count (<c>autoCombatControlPerUnit</c>), and his units that are not out, in the battle's order (<c>SoldiersAIState</c>'s list).</summary>
public sealed record BattleAutoCombatView(bool On, bool PerUnit, IReadOnlyList<BattleAutoCombatUnit> Units);

/// <summary>A unit's flags, and whether the AI plays it now (<c>isAIControlled</c>).</summary>
/// <param name="UnitId">The unit.</param>
/// <param name="Allowed">Whether the AI may play it.</param>
/// <param name="LeeroyJenkins">Whether it charges then.</param>
/// <param name="AiPlays">Whether the AI plays it now.</param>
/// <param name="Name">The soldier's name, not his callsign, with a stat string that is one letter shorter than elsewhere; the string of any other unit's.</param>
/// <param name="Rank">The key of its rank (<c>getRankString</c>).</param>
public sealed record BattleAutoCombatUnit(int UnitId, bool Allowed, bool LeeroyJenkins, bool AiPlays, BattleUnitNameView Name, string Rank);
