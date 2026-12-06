using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The hit family (Phase 7 branch 8 S6, <c>BattleUnit::damage</c>, <c>BattleUnit.cpp:1837-2104</c>): <c>hitUnit</c> (the damage, body part and side that take the hit), <c>damageUnit</c> (the nine
/// values the hit takes from the unit) and <c>damageSpecialUnit</c> (the conversion, self-destruction, morale, fire and spotting that follow it), each as the damage item's script
/// (<c>hitUnitAmmo</c>, <c>damageUnitAmmo</c>, <c>damageSpecialUnitAmmo</c>, when the attack has a damage item) and then the victim's armor's, on the same outputs, so the armor's script reads
/// what the ammunition's left. Each run has the global events of its own parser around it. These parsers bind no <c>RandomState</c>, so the stream of ADR 0045 (D7) is the engine's own draws only.
/// </summary>
internal sealed partial class BattleScriptHooks
{
    private const string HitArmor = "hitUnit", HitAmmo = "hitUnitAmmo", DamageArmor = "damageUnit", DamageAmmo = "damageUnitAmmo", SpecialArmor = "damageSpecialUnit",
        SpecialAmmo = "damageSpecialUnitAmmo";

    public BattleHitHookValues HitUnit(BattleState battle, BattleUnit unit, in BattleAttack attack, int originalDamage, RuntimeItemDamageRule type, BattleHitHookValues values)
    {
        var (ammo, armor) = HitScripts(battle, HitAmmo, HitArmor, unit, attack);
        if (ammo is null && armor is null) return values;
        Span<int> outputs = [values.Damage, values.BodyPart, values.Side];
        if (ammo is not null)
        {
            PutHit(ammo, battle, unit, attack, originalDamage, type);
            RunOutputs(ammo, battle, outputs);
        }
        if (armor is not null)
        {
            PutHit(armor, battle, unit, attack, originalDamage, type);
            RunOutputs(armor, battle, outputs);
        }
        return new(outputs[0], outputs[1], outputs[2]);
    }

    public BattleDamageHookValues DamageUnit(BattleState battle, BattleUnit unit, in BattleAttack attack, int damage, int originalDamage, int bodyPart, int side, RuntimeItemDamageRule type,
        BattleDamageHookValues values)
    {
        var (ammo, armor) = HitScripts(battle, DamageAmmo, DamageArmor, unit, attack);
        if (ammo is null && armor is null) return values;
        Span<int> outputs = [values.Health, values.Armor, values.Stun, values.Time, values.Energy, values.Morale, values.Wound, values.Transform, values.Mana];
        if (ammo is not null)
        {
            PutHit(ammo, battle, unit, attack, originalDamage, type);
            PutPlace(ammo, "currPower", damage, bodyPart, side);
            RunOutputs(ammo, battle, outputs);
        }
        if (armor is not null)
        {
            PutHit(armor, battle, unit, attack, originalDamage, type);
            PutPlace(armor, "currPower", damage, bodyPart, side);
            RunOutputs(armor, battle, outputs);
        }
        return new(outputs[0], outputs[1], outputs[2], outputs[3], outputs[4], outputs[5], outputs[6], outputs[7], outputs[8]);
    }

    public BattleSpecialHookValues DamageSpecialUnit(BattleState battle, BattleUnit unit, in BattleAttack attack, int damage, int originalDamage, int bodyPart, int side,
        RuntimeItemDamageRule type, BattleSpecialHookValues values)
    {
        var (ammo, armor) = HitScripts(battle, SpecialAmmo, SpecialArmor, unit, attack);
        if (ammo is null && armor is null) return values;
        // The catalog has the conversion and the self-destruction as writable inputs and the other six as the outputs; the engine reads back the six only (the conversion is gated on the
        // ammunition's zombie unit and the self-destruction on its chance alone).
        Span<int> outputs = [values.TransformChance, values.SelfDestructChance, values.MoraleLoss, values.Fire, values.AttackerTurnsSinceSpotted, values.AttackerTurnsLeftSpottedForSnipers];
        if (ammo is not null) RunSpecial(ammo, battle, unit, attack, damage, originalDamage, bodyPart, side, type, values, outputs);
        if (armor is not null) RunSpecial(armor, battle, unit, attack, damage, originalDamage, bodyPart, side, type, values, outputs);
        return values with
        {
            TransformChance = outputs[0],
            SelfDestructChance = outputs[1],
            MoraleLoss = outputs[2],
            Fire = outputs[3],
            AttackerTurnsSinceSpotted = outputs[4],
            AttackerTurnsLeftSpottedForSnipers = outputs[5],
        };
    }

    private static void RunSpecial(BattleScript script, BattleState battle, BattleUnit unit, in BattleAttack attack, int damage, int originalDamage, int bodyPart, int side,
        RuntimeItemDamageRule type, BattleSpecialHookValues values, Span<int> outputs)
    {
        PutHit(script, battle, unit, attack, originalDamage, type);
        PutPlace(script, "health_damage", damage, bodyPart, side);
        Put(script, "transform", values.Transform ? 1 : 0);
        Put(script, "self_destruct", values.SelfDestruct ? 1 : 0);
        RunOutputs(script, battle, outputs);
    }

    /// <summary>The damage item's script (when the attack has one) and the victim's armor's, each with the events around it, or null when its parser binds nothing for it.</summary>
    private (BattleScript? Ammo, BattleScript? Armor) HitScripts(BattleState battle, string ammoParser, string armorParser, BattleUnit unit, in BattleAttack attack) =>
        (attack.DamageItem is { } item ? ScriptOf(ammoParser, "items", item.ItemType) : null, ArmorScript(battle, armorParser, unit));

    /// <summary>The inputs the three parsers share (<c>ModScript::HitUnit::Worker</c> and its two siblings).</summary>
    private static void PutHit(BattleScript script, BattleState battle, BattleUnit unit, in BattleAttack attack, int originalDamage, RuntimeItemDamageRule type)
    {
        Put(script, "unit", unit);
        Put(script, "damaging_item", attack.DamageItem);
        Put(script, "weapon_item", attack.Weapon);
        Put(script, "attacker", attack.Attacker);
        Put(script, "battle_game", battle);
        // An attack of none (a chain explosion or fire the skill user set off) has no skill rules, as BattleActionAttack::skill_rules is null for it (ExplosionBState.cpp:480).
        Put(script, "skill", attack.Type == BattleActionType.None ? null : battle.ActionSkillOf(attack.Attacker));
        Put(script, "orig_power", originalDamage);
        Put(script, "damaging_type", type.ResistType);
        Put(script, "battle_action", (int)attack.Type);
        Put(script, "rules", battle.RequiredRules);
    }

    private static void PutPlace(BattleScript script, string power, int damage, int bodyPart, int side)
    {
        Put(script, power, damage);
        Put(script, "part", bodyPart);
        Put(script, "side", side);
    }

    /// <summary>Runs the script on the outputs as they stand and leaves what it ended with in them, for the next script of the chain.</summary>
    private static void RunOutputs(BattleScript script, BattleState battle, Span<int> outputs)
    {
        for (var index = 0; index < outputs.Length; index++) script.Outputs[index] = ScriptRuntimeValue.FromScalar(outputs[index]);
        script.Run(battle);
        for (var index = 0; index < outputs.Length; index++) outputs[index] = script.Outputs[index].Scalar;
    }
}
