using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The const combat hooks (Phase 7 branch 8 S4): <c>reactionWeaponAction</c> (the weapon of the action that drew the reaction), <c>reactionUnitAction</c> (the armor of the unit that
/// drew it), <c>reactionUnitReaction</c> (the armor of the unit that reacts), <c>aiCalculateTargetWeight</c> (the armor of the unit that weighs), <c>awardExperience</c> (the armor of the
/// target), and the melee and psi tries, each as the weapon's script and then the victim's armor's (<c>tryMeleeAttackItem</c> and <c>tryPsiAttackItem</c> on the weapon, <c>tryMeleeAttackUnit</c>
/// and <c>tryPsiAttackUnit</c> on the victim's armor). Each runs on <see cref="BattleScriptRunner"/> with the parser's inputs by the catalog's names and the output as the engine's value
/// stands before it; a battle whose rules bind none of them makes no run and no draw. The <c>RandomState</c> a try's item script is handed is the battle's stream (ADR 0045, D7).
/// </summary>
internal sealed partial class BattleScriptHooks
{
    private const string ReactionWeapon = "reactionWeaponAction", ReactionAction = "reactionUnitAction", ReactionReaction = "reactionUnitReaction", TargetWeight = "aiCalculateTargetWeight",
        Experience = "awardExperience", MeleeItem = "tryMeleeAttackItem", MeleeUnit = "tryMeleeAttackUnit", PsiItem = "tryPsiAttackItem", PsiUnit = "tryPsiAttackUnit";

    /// <summary>The parsers of the const combat hooks and the section of the owner that scripts them (items for the weapon's, armors for the unit's).</summary>
    private static readonly (string Parser, string Section)[] CombatFamilies =
    [
        (ReactionWeapon, "items"), (ReactionAction, "armors"), (ReactionReaction, "armors"), (TargetWeight, "armors"), (Experience, "armors"), (MeleeItem, "items"), (MeleeUnit, "armors"),
        (PsiItem, "items"), (PsiUnit, "armors"), (HealParser, "armors"), (SkillUseParser, "skills"), (HitArmor, "armors"), (HitAmmo, "items"), (DamageArmor, "armors"), (DamageAmmo, "items"), (SpecialArmor, "armors"), (SpecialAmmo, "items"),
        (NewTurnUnitParser, "armors"), (NewTurnItemParser, "items"), (CreateUnitParser, "armors"), (CreateItemParser, "items"), (SoldierBonusesParser, "soldierBonuses"), (ReturnParser, "armors"),
    ];

    private readonly Dictionary<(string Parser, string Owner), BattleScript?> _owned = [];

    private BattleScript? ScriptOf(string parser, string section, string owner)
    {
        if (!_owned.TryGetValue((parser, owner), out var script)) _owned[(parser, owner)] = script = _runner.Find(parser, section, owner);
        return script;
    }

    /// <summary>The script of the parser for the unit's armor (with the events around it), or null when neither is bound.</summary>
    private BattleScript? ArmorScript(BattleState battle, string parser, BattleUnit unit)
    {
        unit.EnsureBound(battle.RequiredRules);
        var armorType = unit.Armor?.Type ?? throw new InvalidOperationException($"Battle unit {unit.Id} wears armor {unit.ArmorId}, which does not exist.");
        return ScriptOf(parser, "armors", armorType);
    }

    private static void Put(BattleScript script, string name, int value) => script.Inputs[BattleScriptRunner.InputIndex(script.Parser, name)] = ScriptRuntimeValue.FromScalar(value);

    private static void Put(BattleScript script, string name, object? value) => script.Inputs[BattleScriptRunner.InputIndex(script.Parser, name)] = ScriptRuntimeValue.FromReference(value);

    /// <summary>Runs the script on the one output's starting value and returns what it ended with.</summary>
    private static int Run(BattleScript script, BattleState battle, int output)
    {
        Put(script, "rules", battle.RequiredRules);
        script.Outputs[0] = ScriptRuntimeValue.FromScalar(output);
        script.Run(battle);
        return script.Outputs[0].Scalar;
    }

    // ---- reactions ----

    public BattleReactionHookValues ReactionWeaponAction(in BattleReactionHookContext context, BattleReactionHookValues values) =>
        context.OriginalWeapon is { } weapon ? Reaction(ScriptOf(ReactionWeapon, "items", weapon.ItemType), context, values) : values;

    public BattleReactionHookValues ReactionUnitAction(in BattleReactionHookContext context, BattleReactionHookValues values) =>
        Reaction(ArmorScript(context.Battle, ReactionAction, context.Target), context, values);

    public BattleReactionHookValues ReactionUnitReaction(in BattleReactionHookContext context, BattleReactionHookValues values) =>
        Reaction(ArmorScript(context.Battle, ReactionReaction, context.Unit), context, values);

    /// <summary>
    /// <c>ModScript::ReactionCommon::Worker</c>: the chance the script ends with is the reaction's (the distance is an input only). The script reads the unit that drew the reaction
    /// (<c>action_unit</c>), the reacting unit, its weapon and action, the action that drew the reaction (its weapon, type, skill, the unit on its target tile and the move type) and the arc.
    /// </summary>
    private static BattleReactionHookValues Reaction(BattleScript? script, in BattleReactionHookContext context, BattleReactionHookValues values)
    {
        if (script is null) return values;
        Put(script, "distance", values.Distance);
        Put(script, "action_unit", context.Target);
        Put(script, "reaction_unit", context.Unit);
        Put(script, "reaction_weapon", context.Weapon);
        Put(script, "reaction_battle_action", (int)context.Type);
        Put(script, "reaction_count", context.Count);
        Put(script, "weapon", context.OriginalWeapon);
        Put(script, "skill", context.Battle.ActionSkillOf(context.Target));
        Put(script, "battle_action", (int)context.OriginalType);
        Put(script, "action_target", context.OriginalTarget);
        Put(script, "move", context.MoveType);
        Put(script, "arc_to_action_unit", context.Arc);
        Put(script, "battle_game", context.Battle);
        return values with { Chance = Run(script, context.Battle, values.Chance) };
    }

    // ---- the AI's target weight and the experience ----

    public int AiCalculateTargetWeight(BattleState battle, BattleUnit unit, BattleUnit target, int weight)
    {
        var script = ArmorScript(battle, TargetWeight, unit);
        if (script is null) return weight;
        Put(script, "default_target_weight", weight);
        Put(script, "ai_unit", unit);
        Put(script, "target_unit", target);
        Put(script, "battle_game", battle);
        return Run(script, battle, weight);
    }

    public int AwardExperience(BattleState battle, BattleUnit attacker, BattleUnit target, BattleItem weapon, BattleActionType type, int multiplier, int trainingMode)
    {
        var script = ArmorScript(battle, Experience, target);
        if (script is null) return multiplier;
        Put(script, "experience_type", trainingMode);
        Put(script, "attacker", attacker);
        Put(script, "unit", target);
        Put(script, "weapon", weapon);
        Put(script, "battle_action", (int)type);
        return Run(script, battle, multiplier);
    }

    // ---- the melee and psi tries ----

    public bool HasItemAttackScript(BattleItem weapon, bool psi) => ScriptOf(psi ? PsiItem : MeleeItem, "items", weapon.ItemType) is not null;

    public int TryMeleeAttackItem(BattleState battle, in BattleAttack attack, BattleUnit victim, int attackStrength, int defenseStrength, int roll, int arc, int defenseStrengthPenalty, int result)
    {
        var script = ScriptOf(MeleeItem, "items", attack.Weapon!.ItemType);
        if (script is null) return result;
        Put(script, "arc_to_attacker", arc);
        Put(script, "defense_strength_penalty", defenseStrengthPenalty);
        return RunTry(script, battle, attack, victim, attackStrength, defenseStrength, result);
    }

    public int TryPsiAttackItem(BattleState battle, in BattleAttack attack, BattleUnit victim, int attackStrength, int defenseStrength, int roll, int distance, int distanceReduction, int result)
    {
        var script = ScriptOf(PsiItem, "items", attack.Weapon!.ItemType);
        if (script is null) return result;
        Put(script, "distance", distance);
        Put(script, "distance_strength_reduction", distanceReduction);
        return RunTry(script, battle, attack, victim, attackStrength, defenseStrength, result);
    }

    public int TryMeleeAttackUnit(BattleState battle, in BattleAttack attack, BattleUnit victim, int attackStrength, int defenseStrength, int result) =>
        ArmorScript(battle, MeleeUnit, victim) is { } script ? RunTry(script, battle, attack, victim, attackStrength, defenseStrength, result) : result;

    public int TryPsiAttackUnit(BattleState battle, in BattleAttack attack, BattleUnit victim, int attackStrength, int defenseStrength, int result) =>
        ArmorScript(battle, PsiUnit, victim) is { } script ? RunTry(script, battle, attack, victim, attackStrength, defenseStrength, result) : result;

    /// <summary>The inputs the four tries share: the weapon, the attacker, the victim, the skill of the action, both strengths and the action; the item scripts get the stream as <c>random</c>.</summary>
    private int RunTry(BattleScript script, BattleState battle, in BattleAttack attack, BattleUnit victim, int attackStrength, int defenseStrength, int result)
    {
        Put(script, "item", attack.Weapon);
        Put(script, "attacker", attack.Attacker);
        Put(script, "victim", victim);
        Put(script, "skill", battle.ActionSkillOf(attack.Attacker));
        Put(script, "attack_strength", attackStrength);
        Put(script, "defense_strength", defenseStrength);
        Put(script, "battle_action", (int)attack.Type);
        Put(script, "battle_game", battle);
        if (script.Parser is MeleeItem or PsiItem) Put(script, "random", (battle.ScriptHost ??= new BattleScriptHost(battle, _runner.Tags)).RandomState);
        return Run(script, battle, result);
    }
}
