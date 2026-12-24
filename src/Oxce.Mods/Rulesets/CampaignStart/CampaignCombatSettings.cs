using System.Collections.ObjectModel;

namespace Oxce.Mods.Rulesets.CampaignStart;

/// <summary>
/// Global rules the battle's combat reads (<c>Mod::loadFile</c>), with the <c>Mod::Mod</c> defaults: the accuracy globals, close quarters
/// combat, the hit chance tables, the reaction fire thresholds, the AI use delays, and the extended options. Scalars layer per mod; a
/// <c>hitChancesTable</c> replaces the whole table. The damage ranges are in <see cref="CampaignInterceptionSettings"/>.
/// </summary>
public sealed record CampaignCombatSettings
{
    public static CampaignCombatSettings Default { get; } = new();

    /// <summary>Mod::getKneelBonusGlobal and getOneHandedPenaltyGlobal (<c>kneelBonusGlobal</c> 115, <c>oneHandedPenaltyGlobal</c> 80).</summary>
    public int KneelBonusGlobal { get; init; } = 115;
    public int OneHandedPenaltyGlobal { get; init; } = 80;

    /// <summary>Mod::getNoLOSAccuracyPenaltyGlobal (<c>noLOSAccuracyPenaltyGlobal</c>, -1 for none).</summary>
    public int NoLosAccuracyPenaltyGlobal { get; init; } = -1;

    /// <summary>Mod::getExplodeInventoryGlobal (<c>explodeInventoryGlobal</c>): the setting of primed grenades that has no value of its own.</summary>
    public int ExplodeInventoryGlobal { get; init; }

    /// <summary>
    /// Mod::getEnableCloseQuartersCombat (0 off, 1 on, 2 also for aliens), getCloseQuartersAccuracyGlobal, getCloseQuartersTuCostGlobal,
    /// getCloseQuartersEnergyCostGlobal and getCloseQuartersSneakUpGlobal.
    /// </summary>
    public int EnableCloseQuartersCombat { get; init; }
    public int CloseQuartersAccuracyGlobal { get; init; } = 100;
    public int CloseQuartersTuCostGlobal { get; init; } = 12;
    public int CloseQuartersEnergyCostGlobal { get; init; } = 8;
    public int CloseQuartersSneakUpGlobal { get; init; }

    /// <summary><c>Mod::AccuracyModConfig::peekDistance</c> (<c>realisticAccuracy.peekDistance</c>, 25): a line that ends this many voxels from its origin is a peek past cover and does not count against the exposure.</summary>
    public int PeekDistance { get; init; } = 25;

    /// <summary><c>Mod::AccuracyModConfig::suicideProtectionDistance</c> (<c>realisticAccuracy.suicideProtectionDistance</c>, 50): the voxels within which a player's shot that would hit cover near the shooter is protected.</summary>
    public int SuicideProtectionDistance { get; init; } = 50;

    /// <summary>The realistic accuracy's miss deviations for <c>battleRealisticShotDispersion</c> 0 (the reference's slot 0, which the mod's file cannot change).</summary>
    public RealisticSpread SpreadRealistic { get; init; } = new(13, 3, -2, 1, 4, 7, 1.2f, 0.65f);

    /// <summary>The same for <c>battleRealisticShotDispersion</c> 1 (the default, slot 1, which <c>realisticAccuracy</c> overrides).</summary>
    public RealisticSpread SpreadNormal { get; init; } = new(13, 3, -2, 1, 4, 7, 1.6f, 0.65f);

    /// <summary>
    /// Mod::getHitChancesTable by unit size: 40 distances of 61 accuracies (0 to 120 percent, step 2) each. A table entry without a
    /// <c>unitSize</c> or with another number of values is skipped (the reference logs it).
    /// </summary>
    public IReadOnlyDictionary<int, IReadOnlyList<int>> HitChancesTable { get; init; } = new ReadOnlyDictionary<int, IReadOnlyList<int>>(
        new Dictionary<int, IReadOnlyList<int>>());

    /// <summary>Mod::getAIReactionFireThreshold and getAIReactionFireThresholdCiv (<c>ai.reactionFireThreshold</c>, <c>reactionFireThresholdCiv</c>).</summary>
    public int ReactionFireThreshold { get; init; }
    public int ReactionFireThresholdCivilians { get; init; }

    /// <summary>Mod::getAITargetWeightAsHostile, AsHostileCivilians, AsFriendly and AsNeutral (<c>ai.targetWeightAs*</c>): the weights an armor does not set.</summary>
    public int AiTargetWeightAsHostile { get; init; } = 100;
    public int AiTargetWeightAsHostileCivilians { get; init; } = 50;
    public int AiTargetWeightAsFriendly { get; init; } = -200;
    public int AiTargetWeightAsNeutral { get; init; } = -100;

    /// <summary>Mod::getAITargetWeightThreatThreshold (<c>ai.targetWeightThreatThreshold</c>): a target weighs more than this to count as a threat (spotters of a position).</summary>
    public int AiTargetWeightThreatThreshold { get; init; } = 50;

    /// <summary>Mod::getAIExtendedFireModeChoice and getAIDestroyBaseFacilities (<c>ai.extendedFireModeChoice</c>, <c>ai.destroyBaseFacilities</c>).</summary>
    public bool AiExtendedFireModeChoice { get; init; }
    public bool AiDestroyBaseFacilities { get; init; }

    /// <summary>Mod::getAIRespectMaxRange (<c>ai.respectMaxRange</c>): the classic AI does not shoot a target past its weapon's range.</summary>
    public bool AiRespectMaxRange { get; init; }

    /// <summary>Mod::getAIFireChoiceIntelCoeff and getAIFireChoiceAggroCoeff (<c>ai.fireChoiceIntelCoeff</c>, <c>fireChoiceAggroCoeff</c>): the random spread of a firing mode's score per point of missing intelligence, and the auto shot's bonus per point of aggression above 1 (percent).</summary>
    public int AiFireChoiceIntelCoeff { get; init; } = 5;
    public int AiFireChoiceAggroCoeff { get; init; } = 5;

    /// <summary>
    /// Mod::getAIUseDelayBlaster, Firearm, Grenade, Proxy, Melee, Psionic and Medikit (<c>ai.useDelay*</c>, the legacy <c>turnAIUseBlaster</c> and
    /// <c>turnAIUseGrenade</c>, and <c>ai.aiUseDelayProxy</c> as the reference spells it).
    /// </summary>
    public int AiUseDelayBlaster { get; init; } = 3;
    public int AiUseDelayFirearm { get; init; }
    public int AiUseDelayGrenade { get; init; } = 3;
    public int AiUseDelayProxy { get; init; } = 999;
    public int AiUseDelayMelee { get; init; }
    public int AiUseDelayPsionic { get; init; }
    public int AiUseDelayMedikit { get; init; } = 999;

    /// <summary>Mod::getTuRecoveryWakeUpNewTurn (<c>tuRecoveryWakeUpNewTurn</c>): the percentage of time units a unit that wakes up at the new turn recovers.</summary>
    public int TuRecoveryWakeUpNewTurn { get; init; } = 100;

    /// <summary>Mod::getSurrenderMode (<c>surrenderMode</c>, 0 off): 1 a panicking or berserk unit that can surrender does, 2 one that wants to, 3 one with empty hands that wants to.</summary>
    public int SurrenderMode { get; init; }

    /// <summary>Mod::getStunningImprovesMorale and getStatisticalBulletConservation.</summary>
    public bool StunningImprovesMorale { get; init; }
    public bool StatisticalBulletConservation { get; init; }

    /// <summary>
    /// Mod::EXTENDED_EXPERIENCE_AWARD_SYSTEM, EXTENDED_SPOT_ON_HIT_FOR_SNIPING (0 off, 1 spot on a hit, 2 also a unit that is out), EXTENDED_TERRAIN_MELEE
    /// (the first of 12 wall and object kinds a melee attack can hit, 0 off) and EXTENDED_UNDERWATER_THROW_FACTOR (percent, 0 off).
    /// </summary>
    public bool ExtendedExperienceAwardSystem { get; init; }
    public int ExtendedSpotOnHitForSniping { get; init; }
    public int ExtendedTerrainMelee { get; init; }
    public int ExtendedUnderwaterThrowFactor { get; init; }

    /// <summary>
    /// Mod::isManaFeatureEnabled and getManaUnlockResearch (<c>mana.enabled</c>, off, and <c>mana.unlockResearch</c>, none): a mana weapon is usable by X-COM's
    /// units only when the feature is on and its research, if any, is done.
    /// </summary>
    public bool ManaEnabled { get; init; }
    public string ManaUnlockResearch { get; init; } = "";

    /// <summary>Mod::isManaBarEnabled (<c>mana.battleUI</c>, off): the battle's panel has a bar for the mana when the feature is on and unlocked.</summary>
    public bool ManaBar { get; init; }

    /// <summary>The hit chance table of a unit size, or null.</summary>
    public IReadOnlyList<int>? HitChances(int unitSize) => HitChancesTable.GetValueOrDefault(unitSize);
}

/// <summary>
/// One slot of <c>Mod::AccuracyModConfig</c>'s deviations: voxels of deviation per 10 tiles of a shot's path for the distance, a one-handed weapon, kneeling and the aimed, snap and auto shots
/// (<c>distanceDeviation</c> and the others), and the horizontal and vertical spread coefficients (floats, as the reference holds them).
/// </summary>
public sealed record RealisticSpread(int Distance, int OneHand, int Kneel, int Aimed, int Snap, int Auto, float Horizontal, float Vertical);
