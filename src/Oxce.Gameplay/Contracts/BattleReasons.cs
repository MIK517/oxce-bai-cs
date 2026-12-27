using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>The reasons the briefing and the first turn refuse; each names the branch that owns the missing work.</summary>
internal static class BattleFlowReasons
{
    internal static readonly CampaignReason NotInBriefing = new("battle.not-in-briefing",
        "The battle is past its briefing.");

    internal static readonly CampaignReason BriefingAlreadyOpen = new("battle.briefing-already-open",
        "The briefing has already named the mission.");

    internal static readonly CampaignReason NotBeforeFirstTurn = new("battle.not-before-first-turn",
        "The first turn starts when the pre-battle inventory closes after the briefing.");

    internal static readonly CampaignReason PreviewUnsupported = new("battle.preview-unsupported",
        "The craft deployment preview needs its own battle mode, which arrives with the craft screens (Phase 8).");

    internal static readonly CampaignReason ReinforcementsInvalid = new("battle.reinforcements-invalid",
        "A reinforcement wave that could deploy at the start or at the next change of turn would fail in the reference: the battle's reinforcements deployment, its units, race, alien item levels, item sets or weapon sets are missing from the mod, its data cannot be read or its quantity overflows, or the battle's block grids are too small for the map.");

    internal static readonly CampaignReason OutcomePending = new("battle.outcome-pending",
        "The battle is over (its outcome was recorded) and waits for FinishBattle, which runs the debriefing; no other battle command runs and the campaign is not saved until then.");

    internal static readonly CampaignReason NoOutcome = new(FinishBattle.NoOutcomeCode,
        "The battle has no recorded outcome to finish.");

    internal static readonly CampaignReason SaveOffTurnUnsupported = new("battle.save-off-turn-unsupported",
        "The reference saves no battle side (SavedBattleGame::save has no side) and loads every battle on X-COM's turn, and its pause menu saves only on X-COM's turn; a battle on a hostile or neutral side's turn, which a human plays, is not saved.");

    internal static readonly CampaignReason SaveAfterStartWavesUnsupported = new("battle.save-after-start-waves-unsupported",
        "A reinforcement wave of the first turn came when the briefing was confirmed; the reference saves only from the first turn on, and a save made now would run the wave again from the reloaded briefing, so the battle is not saved before the first turn starts.");

    internal static readonly CampaignReason TurnEndUnitUnknown = new("battle.end-turn-unit-unknown",
        "The unit that ends the turn is not a unit of the side on turn.");

    internal static readonly CampaignReason SpawnContentInvalid = new("battle.generation-failed",
        "A primed spawn item spawns a unit, but the mod lists no ten alien item levels for the battle's month.");

    internal static readonly CampaignReason LineOfFireDataInvalid = new("battle.line-of-fire-data-invalid",
        "A unit's armor or a map object refers to a line of fire template that LOFTEMPS.DAT lacks, where the reference's sight would throw.");

    internal static readonly CampaignReason AutoCombatOff = new("battle.auto-combat-off",
        "The AI plays none of the player's units: his switch (autoCombat) is off.");

    internal static readonly CampaignReason AutoCombatUnitPlayed = new("battle.auto-combat-unit-played",
        "The player plays the selected unit himself (it does not allow autoCombat): the AI goes on once he selects another.");

    internal static readonly CampaignReason EnvironmentalConditionItemUnknown = new("battle.environmental-condition-item-unknown",
        "The battle's environmental condition has a chance per turn but names no item of the mod as its weapon or ammunition; the reference would fail applying it.");
}

/// <summary>The reasons the melee attack command refuses (Phase 7 branch 5 S6).</summary>
internal static class BattleAttackReasons
{
    internal static readonly CampaignReason WeaponUnavailable = new("battle.attack-weapon-unavailable",
        "The weapon is not in the hand of the unit, or in its special weapons.");

    internal static readonly CampaignReason ActionNotOffered = new("battle.attack-action-not-offered",
        "The weapon does not offer this action to this unit (a hit costs no time units, or the weapon needs a psi skill or the mana feature the unit lacks).");

    internal static readonly CampaignReason KindUnknown = new("battle.attack-kind-unknown",
        "The attack kind is not one the battle knows (the hit, the throw, the shots, the launch, the mind control, the panic and the use are attacks; priming has its own commands).");

    internal static readonly CampaignReason PrimeIsItsOwnCommand = new("battle.attack-kind-is-prime-command",
        "Priming and unpriming are the PrimeItem and UnprimeItem commands, not attacks.");

    internal static readonly CampaignReason NotPerformed = new("battle.attack-not-performed",
        "The attack could not start: the unit cannot act, or the target tile is not on the map.");

    /// <summary>A refusal the reference words as a message key (<c>STR_THERE_IS_NO_ONE_THERE</c>, <c>STR_NOT_ENOUGH_TIME_UNITS</c>, ...): the key is the reason's text key.</summary>
    internal static CampaignReason ForMessage(string key) => new("battle.attack-refused", $"The attack is refused: {key}.") { TextKey = key };

    /// <summary>A strike at a unit in front that the weapon's ammunition stops, with the message's key.</summary>
    internal static CampaignReason StrikeWithoutAmmunition(string key) => new(Attack.StrikeWithoutAmmunitionCode, $"The weapon has no ammunition for the strike: {key}.") { TextKey = key };

    internal const string NoOneThere = "STR_THERE_IS_NO_ONE_THERE";
}

/// <summary>The reasons the shooting command refuses (Phase 7 branch 5 S7).</summary>
internal static class BattleShotReasons
{
    internal static readonly CampaignReason TargetOutside = new("battle.attack-target-outside", "The target tile is not on the map.");

    internal static readonly CampaignReason ShotNotOffered = new("battle.attack-action-not-offered",
        "The weapon does not offer this shot to this unit (it is no firearm, it has no cost for the shot, a launcher offers no aimed shot, or the unit lacks the psi skill or the mana feature the weapon needs).");

    internal static readonly CampaignReason WaypointsInvalid = new("battle.attack-waypoints-invalid",
        "A launch needs at least one waypoint, and no more than the weapon (or its ammunition) allows.");

    internal static readonly CampaignReason SprayNotOffered = new("battle.attack-spray-not-offered",
        "A spray needs an auto shot with a weapon that has spray waypoints, and no more waypoints than the weapon allows.");
}

/// <summary>The reasons the priming commands refuse (Phase 7 branch 5 S8).</summary>
internal static class BattlePrimeReasons
{
    internal static readonly CampaignReason NotOffered = new("battle.prime-action-not-offered",
        "The item does not offer this action to this unit: it has no fuse, no time cost or no action name for it, it is already primed (or not primed for the unprime), or the unit lacks the psi skill or the mana feature the item needs.");

    internal static readonly CampaignReason TurnsInvalid = new("battle.prime-turns-invalid",
        "An item with a settable fuse is primed for 0 to 23 turns (a priming skill's value is also -1 for the cancelled prime grenade menu, which primes nothing, or the 0 to 63 turns of a fixed fuse the action menu left in the action).");

    internal static readonly CampaignReason FuseTypeUnknown = new("battle.prime-fuse-type-unknown",
        "The item's fuse type is not a settable, instant or fixed (0 to 63 turns) fuse, so the item has no default fuse to prime it with.");
}

/// <summary>The reasons the reload key, the ready keys and the key that clears the left hand refuse; without a text key the reference does nothing and says nothing.</summary>
internal static class BattleHandKeyReasons
{
    internal const string NotEnoughTimeUnitsKey = "STR_NOT_ENOUGH_TIME_UNITS";

    internal static readonly CampaignReason NothingToReload = new("battle.reload-nothing-to-do",
        "No weapon in the unit's hands lacks ammunition that the unit carries and has the time units to load.");

    internal static readonly CampaignReason ItemKindUnknown = new("battle.ready-item-kind-unknown",
        "The kind of item to ready is not one of the eight.");

    internal static readonly CampaignReason NoItem = new("battle.ready-item-none",
        "The unit neither carries nor stands on such an item (STR_NO_ITEM).")
    { TextKey = "STR_NO_ITEM" };

    internal static readonly CampaignReason ItemReady = new("battle.ready-item-in-hand",
        "The item is in the left hand, and it is primed or needs no priming.");

    internal static readonly CampaignReason HandEmpty = new("battle.left-hand-empty",
        "The left hand is empty.");

    internal static readonly CampaignReason NotEnoughTimeUnits = new("battle.hand-key-not-enough-time-units",
        "The unit lacks the time units or the room (STR_NOT_ENOUGH_TIME_UNITS).")
    { TextKey = NotEnoughTimeUnitsKey };
}

/// <summary>The refusals the battle's host layer gives: a faulted battle, an unknown command, the campaign's battle gates and the interim hostile reserve.</summary>
internal static class BattleHostReasons
{
    internal static readonly CampaignReason Faulted = new("battle.faulted",
        "The battle stopped after an internal error and refuses further commands; load the last save.");

    internal static readonly CampaignReason UnknownCommand = new("battle.command-unknown",
        "The battle does not know this command.");

    internal static readonly CampaignReason BattleInProgress = new("battle.in-progress",
        "A battle is in progress; the campaign continues after its debriefing.");

    internal static readonly CampaignReason NoBattleDeployment = new("battle.no-deployment",
        "The deployment request names no alien deployment to generate a battle from.");

    internal static readonly CampaignReason NoTerrainFiles = new("battle.no-terrain-files",
        "Battle generation needs the installation's terrain files, which the host has not attached.");

    /// <summary>Code of the reasons generation stops with (the reference throws or crashes there).</summary>
    internal const string GenerationFailedCode = "battle.generation-failed";
}

/// <summary>The reasons the item uses refuse (Phase 7 branch 6 S14).</summary>
internal static class BattleItemUseReasons
{
    internal static readonly CampaignReason NotAMedikit = new("battle.medikit-not-open",
        "The item is no medikit of the normal type: a medikit of a heal, stimulant or painkiller type is used at once by its use line.");

    internal static readonly CampaignReason ActionUnknown = new("battle.medikit-action-unknown",
        "The medikit action is none of the three (heal, stimulant, painkiller).");

    internal static readonly CampaignReason BodyPartUnknown = new("battle.medikit-body-part-unknown",
        "The body part to heal is not one of the six (0 head, 1 torso, 2 right arm, 3 left arm, 4 right leg, 5 left leg).");

    internal static readonly CampaignReason ProbeTargetNotAllowed = new("battle.mind-probe-target-not-allowed",
        "No unit of another faction that the player has spotted stands on the tile.");

    internal const string NoUsesLeft = "STR_NO_USES_LEFT";
}

/// <summary>The reasons the psi attack command refuses (Phase 7 branch 6 S13).</summary>
internal static class BattlePsiReasons
{
    internal static readonly CampaignReason TargetNotAllowed = new("battle.psi-target-not-allowed",
        "No unit the attacker may target with this psi action stands on the tile: nobody the attacker's side knows of, a unit the weapon's target matrix leaves out, an ally for a mind control, or a unit whose rules forbid a panic or a mind control.");
}

/// <summary>The reasons the skills refuse (Phase 7 branch 6 S15).</summary>
internal static class BattleSkillReasons
{
    internal static readonly CampaignReason NotOffered = new("battle.skill-not-offered",
        "The unit is no soldier, or the skill is not one of the first five the soldier offers (its soldier bonuses, a cost in time units or mana, and the psi skill it needs).");

    internal static readonly CampaignReason WeaponMismatch = new("battle.skill-weapon-mismatch",
        "The weapon is not the one the skill chooses for the unit (the named items, then the type of item the skill names, in the hands, the special weapons and the inventory).");

    internal static readonly CampaignReason ActionMismatch = new("battle.skill-action-mismatch",
        "The attack is not the action the skill targets.");

    internal const string NeedsItem = "STR_SKILL_NEEDS_ITEM";
}
