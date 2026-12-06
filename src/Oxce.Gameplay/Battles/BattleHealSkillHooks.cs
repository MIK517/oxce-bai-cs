using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The last two combat hooks (Phase 7 branch 8 S7): <c>healUnit</c> (the target's armor, <c>TileEngine::medikitUse</c>, <c>TileEngine.cpp:5421-5435</c>: the nine values of the use) and
/// <c>skillUseUnit</c> (the skill's own script, <c>TileEngine::skillUse</c>, <c>:5531-5534</c>: whether the skill's action goes on and whether its cost is spent now), each with the global events of its
/// parser around it, the inputs by the catalog's names and the outputs as the engine's values stand before the script.
/// </summary>
internal sealed partial class BattleScriptHooks
{
    private const string HealParser = "healUnit", SkillUseParser = "skillUseUnit";

    public BattleHealing HealUnit(BattleState battle, in BattleAttack attack, BattleUnit target, BattleHealing healing)
    {
        var script = ArmorScript(battle, HealParser, target);
        if (script is null) return healing;
        Put(script, "actor", attack.Attacker);
        Put(script, "item", attack.Weapon);
        Put(script, "battle_game", battle);
        Put(script, "target", target);
        Put(script, "battle_action", (int)attack.Type);
        Put(script, "rules", battle.RequiredRules);
        Span<int> outputs = [healing.Action, healing.BodyPart, healing.WoundRecovery, healing.HealthRecovery, healing.EnergyRecovery, healing.StunRecovery, healing.ManaRecovery,
            healing.MoraleRecovery, healing.PainKillerPercent];
        RunOutputs(script, battle, outputs);
        return new(outputs[0], outputs[1], outputs[2], outputs[3], outputs[4], outputs[5], outputs[6], outputs[7], outputs[8]);
    }

    public BattleSkillUseValues SkillUseUnit(BattleState battle, BattleUnit actor, BattleItem? weapon, RuntimeSkillRule skill, BattleActionType type, bool haveTimeUnits, BattleSkillUseValues values)
    {
        var script = ScriptOf(SkillUseParser, "skills", skill.Id);
        if (script is null) return values;
        Put(script, "actor", actor);
        Put(script, "item", weapon);
        Put(script, "battle_game", battle);
        Put(script, "skill", skill);
        Put(script, "battle_action", (int)type);
        Put(script, "have_tu", haveTimeUnits ? 1 : 0);
        Put(script, "rules", battle.RequiredRules);
        Span<int> outputs = [values.ContinueAction ? 1 : 0, values.SpendCost ? 1 : 0];
        RunOutputs(script, battle, outputs);
        return new(outputs[0] != 0, outputs[1] != 0);
    }
}
