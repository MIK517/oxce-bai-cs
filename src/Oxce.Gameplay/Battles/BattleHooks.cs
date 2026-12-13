using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>The values <c>ModScript::HitUnit</c> may change: the damage, the body part and the side that take the hit.</summary>
internal readonly record struct BattleHitHookValues(int Damage, int BodyPart, int Side);

/// <summary>The values <c>ModScript::DamageUnit</c> may change: what the hit takes from the unit, as <c>BattleUnit::damage</c> accumulates it.</summary>
internal readonly record struct BattleDamageHookValues(int Health, int Armor, int Stun, int Time, int Energy, int Morale, int Wound, int Transform, int Mana);

/// <summary>The values <c>ModScript::DamageSpecialUnit</c> may change: the special effects of a hit (conversion, self-destruction, morale, fire, spotting).</summary>
internal readonly record struct BattleSpecialHookValues(bool Transform, int TransformChance, bool SelfDestruct, int SelfDestructChance, int MoraleLoss, int Fire,
    int AttackerTurnsSinceSpotted, int AttackerTurnsLeftSpottedForSnipers);

/// <summary>The values the reaction scripts (<c>ModScript::ReactionCommon</c>) may change: the chance of the reaction in percent and the distance between the units.</summary>
internal readonly record struct BattleReactionHookValues(int Chance, int Distance);

/// <summary>
/// What the reaction scripts read (<c>ModScript::ReactionCommon::Worker</c>): the unit that drew the reaction (<see cref="Target"/>), the unit that reacts and its weapon and
/// action, how many times it has reacted in this check, the action that drew the reaction (its weapon, type, the unit on its target tile and the move type of a walk:
/// 0 normal, 1 run, 2 strafe, 3 sneak) and the angle of the reacting unit to the target (0 in front to 4 behind).
/// </summary>
internal readonly record struct BattleReactionHookContext(BattleState Battle, BattleUnit Target, BattleUnit Unit, BattleItem Weapon, BattleActionType Type, int Count, BattleItem? OriginalWeapon,
    BattleActionType OriginalType, BattleUnit? OriginalTarget, int MoveType, int Arc);

/// <summary>
/// The values <c>ModScript::HealUnit</c> may change: the medikit action (the <see cref="Oxce.Gameplay.Contracts.BattleMedikitAction"/> flags), the body part and what the use gives
/// back (wounds, health, energy, stun, mana, morale, and the painkillers' strength in percent).
/// </summary>
internal record struct BattleHealing(int Action, int BodyPart, int WoundRecovery, int HealthRecovery, int EnergyRecovery, int StunRecovery, int ManaRecovery, int MoraleRecovery,
    int PainKillerPercent);

/// <summary>The values <c>ModScript::SkillUseUnit</c> may change: whether the action the skill chose goes on, and whether the skill's cost is spent now.</summary>
internal readonly record struct BattleSkillUseValues(bool ContinueAction, bool SpendCost);

/// <summary>
/// Which stat bonus is read, by the parser the reference runs it on: an item's six (<c>damageBonus</c>, <c>accuracyMultiplier</c>, <c>meleeMultiplier</c>, <c>throwMultiplier</c>,
/// <c>closeQuartersMultiplier</c>, <c>meleeBonus</c>), an armor's <c>meleeDodge</c> and <c>psiDefence</c>, the armor's six recoveries and the soldier bonus's six.
/// </summary>
internal enum BattleStatBonusKind
{
    Damage, Accuracy, MeleeMultiplier, Throw, CloseQuarters, MeleeBonus, MeleeDodge, PsiDefence,
    TimeRecovery, EnergyRecovery, MoraleRecovery, HealthRecovery, ManaRecovery, StunRecovery,
    SoldierTimeRecovery, SoldierEnergyRecovery, SoldierMoraleRecovery, SoldierHealthRecovery, SoldierManaRecovery, SoldierStunRecovery,
}

/// <summary>What a stat bonus script reads besides the external bonus (<c>BattleActionAttack::ReadOnly</c>): the unit, the weapon and the ammunition of the attack, its action type and its skill.</summary>
internal readonly record struct BattleBonusContext(BattleUnit? Unit, BattleItem? Weapon = null, BattleItem? Ammo = null, BattleActionType Type = BattleActionType.None,
    Oxce.Mods.Rulesets.Runtime.RuntimeSkillRule? Skill = null);

/// <summary>
/// Where the battle's rules would run a tactical script (<c>ModScript</c>), as one method per script. Each method gets what the script reads and the
/// values it may change, and returns the values to carry on with; the default returns them unchanged, which is the unscripted behaviour. The
/// reference runs the item's ammunition script (<c>*Ammo</c>) before the armor's, so a binding runs both before it answers. A slice that ports a
/// function calls the hook where the reference calls the script. The visibility family, the const combat hooks (reactions, target weight, experience, melee and psi
/// tries), the hit family, the stat bonus and recovery parsers, the heal and skill hooks, the new-turn scripts, the creation scripts and the return-from-mission scripts run (<c>BattleScriptHooks.cs</c>, <c>BattleCombatHooks.cs</c>, <c>BattleHitHooks.cs</c>, <c>BattleBonusHooks.cs</c>,
/// <c>BattleHealSkillHooks.cs</c>, <c>BattleNewTurnHooks.cs</c>, <c>BattleCreationHooks.cs</c>, <c>BattleReturnHooks.cs</c>).
/// </summary>
internal interface IBattleHooks
{
    /// <summary><c>ModScript::HitUnit</c> (<c>BattleUnit::damage</c>, after the side and the body part are picked).</summary>
    BattleHitHookValues HitUnit(BattleState battle, BattleUnit unit, in BattleAttack attack, int originalDamage, RuntimeItemDamageRule type, BattleHitHookValues values) => values;

    /// <summary><c>ModScript::DamageUnit</c> (what the hit does to the unit's stats, before it is applied).</summary>
    BattleDamageHookValues DamageUnit(BattleState battle, BattleUnit unit, in BattleAttack attack, int damage, int originalDamage, int bodyPart, int side, RuntimeItemDamageRule type,
        BattleDamageHookValues values) => values;

    /// <summary><c>ModScript::DamageSpecialUnit</c> (the effects that follow the damage, before they are applied).</summary>
    BattleSpecialHookValues DamageSpecialUnit(BattleState battle, BattleUnit unit, in BattleAttack attack, int damage, int originalDamage, int bodyPart, int side,
        RuntimeItemDamageRule type, BattleSpecialHookValues values) => values;

    /// <summary><c>ModScript::AwardExperience</c> (<c>TileEngine::awardExperience</c>): the experience multiplier, in percent, for the training mode.</summary>
    int AwardExperience(BattleState battle, BattleUnit attacker, BattleUnit target, BattleItem weapon, BattleActionType type, int multiplier, int trainingMode) => multiplier;

    /// <summary><c>ModScript::AiCalculateTargetWeight</c> (<c>AIModule::getTargetAttackWeight</c>, run on the armor of the unit that weighs): the weight of the target for the unit.</summary>
    int AiCalculateTargetWeight(BattleState battle, BattleUnit unit, BattleUnit target, int weight) => weight;

    /// <summary>
    /// <c>ModScript::ReactionWeaponAction</c> (<c>TileEngine::tryReaction</c>, run on the rules of the weapon of the action that drew the reaction, when it has one): the chance
    /// in percent of the reaction and the distance between the two units.
    /// </summary>
    BattleReactionHookValues ReactionWeaponAction(in BattleReactionHookContext context, BattleReactionHookValues values) => values;

    /// <summary><c>ModScript::ReactionUnitAction</c> (<c>TileEngine::tryReaction</c>, run on the armor of the unit that drew the reaction).</summary>
    BattleReactionHookValues ReactionUnitAction(in BattleReactionHookContext context, BattleReactionHookValues values) => values;

    /// <summary><c>ModScript::ReactionUnitReaction</c> (<c>TileEngine::tryReaction</c>, run on the armor of the unit that reacts).</summary>
    BattleReactionHookValues ReactionUnitReaction(in BattleReactionHookContext context, BattleReactionHookValues values) => values;

    /// <summary>
    /// <c>ModScript::VisibilityUnit</c> (<c>TileEngine::visible</c> and <c>isTileInLOS</c>, run on the viewer's armor): the visibility quality the
    /// <paramref name="inputs"/> were worked out to; the unit is seen above 0.
    /// </summary>
    int VisibilityUnit(in BattleVisibilityInputs inputs, int quality) => quality;

    /// <summary>
    /// <c>ModScript::TryMeleeAttackItem</c> (<c>TileEngine::meleeAttackCalculate</c>, run on the weapon's rules): the success of a melee attack, which the default script
    /// works out from a roll of 0 to 99 it draws (the worker takes no roll, <c>TileEngine.cpp:5162-5167</c>), the attacker's accuracy, the victim's dodge and its penalty for an attack from behind; a result above 0 hits.
    /// <paramref name="arc"/> is the attacker's angle to the victim's facing (0 in front to 4 behind).
    /// </summary>
    int TryMeleeAttackItem(BattleState battle, in BattleAttack attack, BattleUnit victim, int attackStrength, int defenseStrength, int arc, int defenseStrengthPenalty, int result) => result;

    /// <summary>
    /// Whether the weapon's <c>tryMeleeAttackItem</c> (<paramref name="psi"/> false) or <c>tryPsiAttackItem</c> runs a script (the weapon's own or the global events around the default). The
    /// default script draws the roll itself, so a battle that runs one asks first and draws no native roll: the hook then gets 0 for the result, and its script draws from the
    /// <c>random</c> it is handed (the battle's stream, ADR 0045).
    /// </summary>
    bool HasItemAttackScript(BattleItem weapon, bool psi) => false;

    /// <summary><c>ModScript::TryMeleeAttackUnit</c> (the victim's armor, run on the result of the item's script).</summary>
    int TryMeleeAttackUnit(BattleState battle, in BattleAttack attack, BattleUnit victim, int attackStrength, int defenseStrength, int result) => result;

    /// <summary>
    /// <c>ModScript::TryPsiAttackItem</c> (<c>TileEngine::psiAttackCalculate</c>, run on the weapon's rules): the success of a psi attack, which the default script works
    /// out from the attacker's psi accuracy, the roll (0 to 55 drawn for it), the victim's defence (30 plus its armor's psi defence) and the accuracy lost to the
    /// distance (<paramref name="distance"/> in voxels, <paramref name="distanceReduction"/> the weapon's psi accuracy range reduction); a result above 0 succeeds.
    /// </summary>
    int TryPsiAttackItem(BattleState battle, in BattleAttack attack, BattleUnit victim, int attackStrength, int defenseStrength, int distance, int distanceReduction, int result) => result;

    /// <summary><c>ModScript::TryPsiAttackUnit</c> (the victim's armor, run on the result of the item's script).</summary>
    int TryPsiAttackUnit(BattleState battle, in BattleAttack attack, BattleUnit victim, int attackStrength, int defenseStrength, int result) => result;

    /// <summary><c>ModScript::HealUnit</c> (the target's armor, <c>TileEngine::medikitUse</c>): the values the use applies, as the medikit's rules gave them.</summary>
    BattleHealing HealUnit(BattleState battle, in BattleAttack attack, BattleUnit target, BattleHealing healing) => healing;

    /// <summary>
    /// <c>ModScript::SkillUseUnit</c> (<c>TileEngine::skillUse</c>, the skill's own script): the actor, the weapon the skill chose (null for none), the skill, the action it targets, and whether the
    /// actor can pay the skill's cost (<c>haveTU</c>), with the values the script may change.
    /// </summary>
    BattleSkillUseValues SkillUseUnit(BattleState battle, BattleUnit actor, BattleItem? weapon, RuntimeSkillRule skill, BattleActionType type, bool haveTimeUnits, BattleSkillUseValues values) => values;

    /// <summary><c>ModScript::NewTurnUnit</c> (<c>SavedBattleGame::newTurnUpdateScripts</c>, run on the armor of each unit in play): the turn and the side whose turn begins; the script acts by writing the battle.</summary>
    void NewTurnUnit(BattleState battle, BattleUnit unit, int turn, int side)
    {
    }

    /// <summary><c>ModScript::NewTurnItem</c> (<c>SavedBattleGame::newTurnUpdateScripts</c>, run on the rules of each item whose owner is in play).</summary>
    void NewTurnItem(BattleState battle, BattleItem item, int turn, int side)
    {
    }

    /// <summary><c>ModScript::CreateUnit</c> (<c>SavedBattleGame::initUnit</c>, run on the armor of the unit after its built-in items): the script acts by writing the battle.</summary>
    void CreateUnit(BattleState battle, BattleUnit unit)
    {
    }

    /// <summary><c>ModScript::ApplySoldierBonuses</c> (<c>SavedBattleGame::initUnit</c>, run on each soldier bonus of a soldier's unit after <see cref="CreateUnit"/>).</summary>
    void ApplySoldierBonuses(BattleState battle, BattleUnit unit)
    {
    }

    /// <summary><c>ModScript::CreateItem</c> (<c>SavedBattleGame::initItem</c>, run on the rules of an item just made, for <paramref name="unit"/> when it has one).</summary>
    void CreateItem(BattleState battle, BattleItem item, BattleUnit? unit)
    {
    }

    /// <summary>
    /// <c>ModScript::ReturnFromMissionUnit</c> (<c>BattleUnit::postMissionProcedures</c>, run on the armor of a returning soldier's unit): the growth of the statistics so far (<paramref name="change"/>) and
    /// the statistics before it (<paramref name="previous"/>) by statistic key, the losses of the battle, and the values the script may change.
    /// </summary>
    BattleReturnValues ReturnFromMissionUnit(BattleState battle, BattleUnit unit, IReadOnlyDictionary<string, int> change, IReadOnlyDictionary<string, int> previous, int manaLossOriginal,
        int healthLossOriginal, BattleReturnValues values) => values;

    /// <summary>
    /// <c>RuleStatBonus::getBonus</c> (a stat bonus parser, such as <c>damageBonusBonusStats</c>): the bonus of <paramref name="owner"/> (the item's type, the armor's type or the soldier
    /// bonus's name) for what <paramref name="context"/> reads, from <paramref name="external"/> (an item's power, a recovery the soldier bonuses summed, else 0). The default
    /// evaluates the coefficients; a battle that binds a script or global events of the parser runs them (the coefficients between the events when the owner has no script).
    /// </summary>
    int StatBonus(BattleState battle, BattleStatBonusKind kind, string owner, Oxce.Mods.Rulesets.RuleStatBonus bonus, in BattleBonusContext context, int external) => bonus.Evaluate(context.Unit, external);
}

/// <summary>The hooks of a battle with no script bound: every method answers with the values it was given.</summary>
internal sealed class DefaultBattleHooks : IBattleHooks
{
    public static readonly DefaultBattleHooks Instance = new();

    private DefaultBattleHooks()
    {
    }
}
