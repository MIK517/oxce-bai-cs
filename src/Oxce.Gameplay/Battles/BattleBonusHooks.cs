using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.PersonnelTactical;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The stat bonus hooks (Phase 7 branch 8 S5): the eight combat bonuses of items and armors and the twelve recoveries of armors and soldier bonuses, each a
/// <c>ModScript::BonusStatsCommon</c> parser (inputs <c>unit</c>, <c>external_bonuses</c>, <c>weapon</c>, <c>ammo</c>, <c>battle_action</c> and <c>skill</c>, the output <c>bonus</c>).
/// An owner whose bonus is written as coefficients and whose parser has no events is evaluated natively (<see cref="RuleStatBonus.Evaluate"/>, the result of the script the
/// reference generates); with events, the generated script (<see cref="RuleStatBonus.NativeSource"/>) runs between them in the owner's place, as the reference's
/// container does, so a global event reads the external bonus before the coefficients and the sum after them.
/// </summary>
internal sealed partial class BattleScriptHooks
{
    /// <summary>The parser and the section of the owner of each <see cref="BattleStatBonusKind"/>, in the enum's order.</summary>
    private static readonly (string Parser, string Section)[] BonusFamilies =
    [
        ("damageBonusBonusStats", "items"), ("accuracyMultiplierBonusStats", "items"), ("meleeMultiplierBonusStats", "items"), ("throwMultiplierBonusStats", "items"),
        ("closeQuartersMultiplierBonusStats", "items"), ("meleeBonusBonusStats", "items"), ("meleeDodgeBonusStats", "armors"), ("psiDefenceBonusStats", "armors"),
        ("timeRecoveryBonusStats", "armors"), ("energyRecoveryBonusStats", "armors"), ("moraleRecoveryBonusStats", "armors"), ("healthRecoveryBonusStats", "armors"),
        ("manaRecoveryBonusStats", "armors"), ("stunRecoveryBonusStats", "armors"),
        ("timeSoldierRecoveryBonusStats", "soldierBonuses"), ("energySoldierRecoveryBonusStats", "soldierBonuses"), ("moraleSoldierRecoveryBonusStats", "soldierBonuses"),
        ("healthSoldierRecoveryBonusStats", "soldierBonuses"), ("manaSoldierRecoveryBonusStats", "soldierBonuses"), ("stunSoldierRecoveryBonusStats", "soldierBonuses"),
    ];

    private readonly Dictionary<(string Parser, string Owner), BattleScript?> _bonusScripts = [];

    /// <summary>Whether each parser of <see cref="BonusFamilies"/> has global events, read once (a stat bonus is read in the AI's scoring loops).</summary>
    private readonly bool[] _bonusEvents;

    /// <summary>Whether the content binds a stat bonus script: an event of one of the twenty parsers, or an owner's bonus written as code.</summary>
    private static bool BindsStatBonus(BattleScriptRunner runner)
    {
        if (BonusFamilies.Any(family => runner.Plan(family.Parser) is not null)) return true;
        var rules = runner.Content.RuntimeRules;
        foreach (var artifact in runner.Content.Scripts)
            if (artifact.Scope == ContentScriptScope.StatBonus && BonusOf(rules, artifact.OwnerSection, artifact.ParserName, artifact.OwnerId) is { IsScript: true }) return true;
        return false;
    }

    /// <summary>The bonus a parser reads on an owner (the item's, the armor's or the soldier bonus's rule), or null when the owner or the parser is unknown.</summary>
    private static RuleStatBonus? BonusOf(RuntimeRuleCatalog rules, string section, string parser, string owner)
    {
        switch (section)
        {
            case "items" when rules.TryGetBattleItem(owner, out var item):
                var combat = item.Combat.StatBonuses;
                return parser switch
                {
                    "damageBonusBonusStats" => combat.Damage,
                    "meleeBonusBonusStats" => combat.Melee,
                    "accuracyMultiplierBonusStats" => combat.Accuracy,
                    "meleeMultiplierBonusStats" => combat.MeleeMultiplier,
                    "throwMultiplierBonusStats" => combat.Throw,
                    "closeQuartersMultiplierBonusStats" => combat.CloseQuarters,
                    _ => null,
                };
            case "armors" when rules.TryGetBattleArmor(owner, out var armor):
                var bonuses = armor.StatBonuses;
                return parser switch
                {
                    "psiDefenceBonusStats" => bonuses.PsiDefence,
                    "meleeDodgeBonusStats" => bonuses.MeleeDodge,
                    _ => RecoveryOf(bonuses.Recovery, parser),
                };
            case "soldierBonuses" when rules.SoldierBonuses.TryGet(owner, out var handle):
                return RecoveryOf(rules.SoldierBonuses[handle].Value.Recovery, parser);
            default:
                return null;
        }
    }

    private static RuleStatBonus? RecoveryOf(RecoveryStatBonuses recovery, string parser) => parser switch
    {
        "timeRecoveryBonusStats" or "timeSoldierRecoveryBonusStats" => recovery.Time,
        "energyRecoveryBonusStats" or "energySoldierRecoveryBonusStats" => recovery.Energy,
        "moraleRecoveryBonusStats" or "moraleSoldierRecoveryBonusStats" => recovery.Morale,
        "healthRecoveryBonusStats" or "healthSoldierRecoveryBonusStats" => recovery.Health,
        "manaRecoveryBonusStats" or "manaSoldierRecoveryBonusStats" => recovery.Mana,
        "stunRecoveryBonusStats" or "stunSoldierRecoveryBonusStats" => recovery.Stun,
        _ => null,
    };

    public int StatBonus(BattleState battle, BattleStatBonusKind kind, string owner, RuleStatBonus bonus, in BattleBonusContext context, int external)
    {
        var (parser, section) = BonusFamilies[(int)kind];
        // A coefficient bonus with no event around it is the native result; one written as code, or with events, runs.
        if (!bonus.IsScript && !_bonusEvents[(int)kind]) return bonus.Evaluate(context.Unit, external);
        var answers = battle.ThinkStatBonuses;
        var question = new BattleStatBonusQuestion(kind, owner, context, external);
        if (answers is not null && answers.TryGetValue(question, out var known)) return known;
        if (!_bonusScripts.TryGetValue((parser, owner), out var script))
            _bonusScripts[(parser, owner)] = script = bonus.IsScript ? _runner.Find(parser, section, owner) : _runner.Create(parser, NativeProgram(parser, bonus));
        if (script is null) throw new InvalidOperationException($"The {parser} script of {owner} ({section}) is not in the content.");
        Put(script, "unit", context.Unit);
        Put(script, "external_bonuses", external);
        Put(script, "weapon", context.Weapon);
        Put(script, "ammo", context.Ammo);
        Put(script, "battle_action", (int)context.Type);
        Put(script, "skill", context.Skill);
        script.Outputs[0] = ScriptRuntimeValue.FromScalar(external);
        script.Run(battle);
        var result = script.Outputs[0].Scalar;
        if (answers is not null) answers[question] = result;
        return result;
    }

    /// <summary>The program the reference generates from a bonus's coefficients, compiled for the parser.</summary>
    private static ScriptProgram NativeProgram(string parser, RuleStatBonus bonus) =>
        ScriptCompiler.Compile(bonus.NativeSource(), ScriptParserDefinition.FromCatalog(parser)).Program
            ?? throw new InvalidOperationException($"Could not compile the generated {parser} script.");
}
