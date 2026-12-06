using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Api;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// A geoscape soldier as a script sees it (<c>const Soldier*</c>): the soldier the battle's campaign link resolves from a unit's <c>SoldierId</c>
/// (its type and personal state) and the soldier type's rule. One object per soldier, whose <see cref="Soldier"/> follows the campaign's state (a write through it, or a read
/// of the soldier from a unit, refreshes it), so a pointer a script holds sees its own writes.
/// </summary>
internal sealed class BattleScriptSoldier(int id, BattleSoldier soldier, RuntimeSoldierRule? rule)
{
    public int Id { get; } = id;

    public BattleSoldier Soldier { get; set; } = soldier;

    public RuntimeSoldierRule? Rule { get; } = rule;
}

internal sealed partial class BattleScriptHost
{
    /// <summary>
    /// The geoscape soldier of a unit (<c>BattleUnit::getGeoscapeSoldier</c>): null for a unit that is no soldier, for a battle without a campaign link
    /// and for an ID no soldier has. The battle holds only the soldier's ID, so the link (<see cref="IBattleCampaignLink.SoldierOf"/>) is the resolver.
    /// </summary>
    public BattleScriptSoldier? Soldier(BattleUnit unit)
    {
        if (unit.SoldierId is not { } id || Battle.CampaignLink?.SoldierOf(id) is not { } soldier) return null;
        // One object per soldier, so two reads of it compare equal in a script (`eq` on pointers is identity).
        if (_soldiers.TryGetValue(id, out var known) && known.Soldier.SoldierType == soldier.SoldierType)
        {
            known.Soldier = soldier;
            return known;
        }
        return _soldiers[id] = new BattleScriptSoldier(id, soldier, Rules.Soldiers.TryGet(soldier.SoldierType, out var handle) ? Rules.Soldiers[handle].Value : null);
    }

    private readonly Dictionary<int, BattleScriptSoldier> _soldiers = [];
}

/// <summary>
/// The script bindings of the rule objects and of the geoscape soldier (Phase 7 branch 6 S7). The rule getters are the strategic scripts' own
/// (<c>WorldDetectionRuleQueries</c>, <c>WorldDetectionTextQueries</c>, <c>WorldDetectionDamageQueries</c>, <c>WorldDetectionItemQueries</c>,
/// <c>WorldDetectionArmorLinks</c>): the script's <c>RuleItem</c> is <c>RuntimeItemRule</c>, <c>RuleArmor</c> <c>RuntimeArmorRule</c>, <c>RuleSoldier</c>
/// <c>RuntimeSoldierRule</c>, <c>RuleUnit</c> <c>RuntimeUnitRule</c>, <c>RuleInventory</c> <c>RuntimeInventoryRule</c>, <c>RuleDamageType</c>
/// <c>RuntimeItemDamageRule</c>, <c>RuleResearch</c> the topic's id, and <c>RuleMod</c> the catalog; the battle binds the same objects.
/// </summary>
internal static partial class BattleScriptBindings
{
    private static readonly string[] RuleOwners =
        ["RuleArmor.", "RuleDamageType.", "RuleInventory.", "RuleItem.", "RuleMod.", "RuleResearch.", "RuleSkill.", "RuleSoldier.", "RuleUnit."];

    private static readonly Dictionary<string, string> SoldierStatKeys = new(StringComparer.Ordinal)
    {
        ["Bravery"] = "bravery",
        ["Firing"] = "firing",
        ["Health"] = "health",
        ["ManaPool"] = "mana",
        ["Melee"] = "melee",
        ["PsiSkill"] = "psiSkill",
        ["PsiStrength"] = "psiStrength",
        ["Reactions"] = "reactions",
        ["Stamina"] = "stamina",
        ["Strength"] = "strength",
        ["Throwing"] = "throwing",
        ["TimeUnits"] = "tu",
    };

    private static void RegisterRules()
    {
        // Every rule getter a const visibility script reaches, but the tag getters (BattleScriptTagBindings binds them) and the mod's resource offsets (the loader's runtime sound and sprite sets).
        var names = Reachable(ReferenceScriptApiCatalog.Instance, "visibilityUnit").Select(static binding => binding.Name).Distinct(StringComparer.Ordinal).ToArray();
        foreach (var name in names)
        {
            if (!RuleOwners.Any(owner => name.StartsWith(owner, StringComparison.Ordinal)) || name.EndsWith(".getTag", StringComparison.Ordinal) ||
                name.Contains("Offset", StringComparison.Ordinal)) continue;
            var query = name;
            Raw(query, (host, _, args) => RuleQuery(host.Rules, query, args));
        }
    }

    private static void RuleQuery(RuntimeRuleCatalog rules, string name, Span<ScriptRuntimeValue> args)
    {
        var receiver = args[0].Reference;
        if (WorldDetectionTextQueries.Supports(name))
        {
            args[1] = ScriptRuntimeValue.FromText(WorldDetectionTextQueries.Value(receiver));
            return;
        }
        if (WorldDetectionDamageQueries.Supports(name) || WorldDetectionDamageQueries.IsClassification(name))
        {
            // getDamageTo* is `float * int` converted to int (the x64 conversion); the classification getters are ints.
            Set(args, receiver is not RuntimeItemDamageRule damage ? 0
                : WorldDetectionDamageQueries.IsClassification(name) ? WorldDetectionDamageQueries.Classification(name, damage)
                : Truncate(WorldDetectionDamageQueries.Result(name, damage, args.Length > 2 ? args[2].Scalar : 0)));
            return;
        }
        if (WorldDetectionItemQueries.Supports(name))
        {
            // A null rule (an empty hand's weapon) answers 0, as the reference's null receiver does.
            Set(args, receiver is RuntimeItemRule item ? WorldDetectionItemQueries.Value(name, item) : 0);
            return;
        }
        if (WorldDetectionRuleQueries.Supports(name))
        {
            Set(args, receiver is null ? 0 : WorldDetectionRuleQueries.Value(name, receiver, rules));
            return;
        }
        switch (name)
        {
            case "RuleItem.getDamageType":
            case "RuleItem.getMeleeDamageType":
                args[1] = ScriptRuntimeValue.FromReference(receiver is RuntimeItemRule damageItem ? name == "RuleItem.getDamageType" ? damageItem.Damage : damageItem.MeleeDamage : null);
                break;
            case "RuleItem.hasCategory":
                Set(args, receiver is RuntimeItemRule categoryItem && categoryItem.Categories.Contains(args[2].Text ?? "") ? 1 : 0);
                break;
            case "RuleInventory.getMoveToCost":
                // `RuleInventory::getCost`: 0 for the slot itself, else the costs table's entry (a missing one or a null slot answers 0 here, where the reference's lookup is undefined).
                Set(args, receiver is RuntimeInventoryRule source && args[2].Reference is RuntimeInventoryRule target && !ReferenceEquals(source, target)
                    ? source.Costs.GetValueOrDefault(target.Id) : 0);
                break;
            case "RuleArmor.getArmor":
                Set(args, WorldDetectionRuleQueriesArmor(receiver as RuntimeArmorRule, args[2].Scalar));
                break;
            case "RuleArmor.getCorpseGeoscape":
            case "RuleArmor.getCorpseBattlescape":
            case "RuleArmor.getRequiredResearch":
                args[1] = ScriptRuntimeValue.FromReference(WorldDetectionArmorLinks.Value(name, receiver as RuntimeArmorRule, args.Length > 2 ? args[2].Scalar : 0, rules));
                break;
            case "RuleUnit.getSpawnUnit":
                args[1] = ScriptRuntimeValue.FromReference(receiver is RuntimeUnitRule { SpawnUnit: { } spawned } ? rules.Units[spawned].Value : null);
                break;
            case "RuleUnit.getLiveAlienGeoscape":
                args[1] = ScriptRuntimeValue.FromReference(receiver is RuntimeUnitRule { LiveAlien: { } live } ? rules.Items[live].Value : null);
                break;
            case "RuleUnit.getCivilianRecoveryItemType":
                args[1] = ScriptRuntimeValue.FromReference(receiver is RuntimeUnitRule { CivilianRecoveryItem: { } recovery } ? rules.Items[recovery].Value : null);
                break;
            case "RuleMod.getSmokeReduction":
                if (receiver is not null) Set(args, unchecked(args[1].Scalar * rules.Campaign.MaximumViewDistance) / 60);
                break;
            case "RuleMod.getRuleInventoryRightHand":
            case "RuleMod.getRuleInventoryLeftHand":
            case "RuleMod.getRuleInventoryBackpack":
            case "RuleMod.getRuleInventoryBelt":
            case "RuleMod.getRuleInventoryGround":
                args[1] = ScriptRuntimeValue.FromReference(receiver is null ? null : rules.Inventories.GetRequiredValue(WorldDetectionReferenceForecast.InventoryRole(name)!));
                break;
            case "RuleMod.getRuleInventory":
                args[1] = ScriptRuntimeValue.FromReference(receiver is null ? null : Lookup(rules.Inventories, args[2].Text));
                break;
            case "RuleMod.getRuleUnit":
                args[1] = ScriptRuntimeValue.FromReference(receiver is null ? null : Lookup(rules.Units, args[2].Text));
                break;
            case "RuleMod.getRuleItem":
                args[1] = ScriptRuntimeValue.FromReference(receiver is null || args[2].Text == "STR_NONE" ? null : Lookup(rules.Items, args[2].Text));
                break;
            case "RuleMod.getRuleArmor":
                args[1] = ScriptRuntimeValue.FromReference(receiver is null ? null : Lookup(rules.Armors, args[2].Text));
                break;
            case "RuleMod.getRuleSoldier":
                args[1] = ScriptRuntimeValue.FromReference(receiver is null ? null : Lookup(rules.Soldiers, args[2].Text));
                break;
            case "RuleMod.getRuleSkill":
                args[1] = ScriptRuntimeValue.FromReference(receiver is null ? null : Lookup(rules.Skills, args[2].Text));
                break;
            case "RuleMod.getRuleResearch":
                args[1] = ScriptRuntimeValue.FromReference(receiver is null ? null : ResearchId(rules, args[2].Text));
                break;
            case "RuleResearch.getNeededItem":
                var topic = receiver is string neededTopic ? rules.Research.GetRequiredValue(neededTopic) : null;
                args[1] = ScriptRuntimeValue.FromReference(topic is { NeedItem: true } && topic.NeededItem != "STR_NONE" ? Lookup(rules.Items, topic.NeededItem) : null);
                break;
            case "RuleResearch.getLookup":
                args[1] = ScriptRuntimeValue.FromReference(receiver is string researchId ? ResearchId(rules, rules.Research.GetRequiredValue(researchId).Lookup) : null);
                break;
            default:
                throw new InvalidOperationException($"Rule binding {name} has no handler.");
        }
    }

    private static int WorldDetectionRuleQueriesArmor(RuntimeArmorRule? armor, int side) =>
        armor is not null && (uint)side < (uint)armor.Script.Sides.Count ? armor.Script.Sides[side] : 0;

    private static TProjection? Lookup<TFamily, TProjection>(RuntimeRuleFamily<TFamily, TProjection> family, string? id) where TProjection : class =>
        id is not null && id.Length != 0 && id != "\0" && family.TryGet(id, out var handle) ? family[handle].Value : null;

    private static string? ResearchId(RuntimeRuleCatalog rules, string? id) =>
        id is not null && id.Length != 0 && id != "\0" && rules.Research.TryGet(id, out var handle) ? rules.Research.GetExternalId(handle) : null;

    // ---- GeoscapeSoldier ----

    private static void RegisterSoldier()
    {
        Int<BattleScriptSoldier>("GeoscapeSoldier.getId", (_, s, _) => s.Id);
        Int<BattleScriptSoldier>("GeoscapeSoldier.getRank", (_, s, _) => s.Soldier.Personal.Rank);
        Int<BattleScriptSoldier>("GeoscapeSoldier.getGender", (_, s, _) => s.Soldier.Personal.Gender);
        Int<BattleScriptSoldier>("GeoscapeSoldier.getLook", (_, s, _) => s.Soldier.Personal.Look);
        Int<BattleScriptSoldier>("GeoscapeSoldier.getLookVariant", (_, s, _) => s.Soldier.Personal.LookVariant);
        Int<BattleScriptSoldier>("GeoscapeSoldier.getHealthMissing", (_, s, _) => s.Soldier.Personal.HealthMissing);
        Int<BattleScriptSoldier>("GeoscapeSoldier.getManaMissing", (_, s, _) => s.Soldier.Personal.ManaMissing);
        // getWoundRecoveryInt: the recovery in days, rounded up.
        Int<BattleScriptSoldier>("GeoscapeSoldier.getWoundRecovery", (_, s, _) => Truncate(Math.Ceiling(s.Soldier.Personal.Recovery)));
        Ref<BattleScriptSoldier>("GeoscapeSoldier.getRuleSoldier", (_, s, _) => s.Rule);
        foreach (var (name, key) in SoldierStatKeys)
        {
            Int<BattleScriptSoldier>("GeoscapeSoldier.Stats.get" + name, (_, s, _) => s.Soldier.Personal.CurrentStats.GetValueOrDefault(key));
            // The soldier bonus's own stats (applySoldierBonuses' soldier_bonus).
            Int<RuntimeSoldierBonusRule>("RuleSoldierBonus.Stats.get" + name, (_, bonus, _) => bonus.Stats.GetValueOrDefault(key));
            // The growth a returning soldier's statistics had (returnFromMissionUnit's statChange and statPrevious).
            Int<BattleScriptStatAdjustment>("StatAdjustment.get" + name, (_, adjustment, _) => adjustment.Get(key));
        }

        // A unit's soldier, rule and look: null, null and 0 for a unit that is no soldier.
        Ref<BattleUnit>("BattleUnit.getGeoscapeSoldier", (h, u, _) => h.Soldier(u));
        Ref<BattleUnit>("BattleUnit.getRuleSoldier", (h, u, _) => h.Soldier(u)?.Rule);
        Int<BattleUnit>("BattleUnit.getLook", (h, u, _) => h.Soldier(u)?.Soldier.Personal.Look ?? 0);
        Int<BattleUnit>("BattleUnit.getLookVariant", (h, u, _) => h.Soldier(u)?.Soldier.Personal.LookVariant ?? 0);
    }
}
