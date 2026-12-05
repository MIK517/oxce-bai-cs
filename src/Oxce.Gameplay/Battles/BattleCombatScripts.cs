using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// What the combat code (Phase 7 branch 5) would run scripts for. The stat bonuses of items and armors are evaluated natively as
/// <see cref="RuleStatBonus"/> when written as coefficients; the combat hooks and any bonus written as code are tactical script bindings
/// (Phase 7 branch 8), so a battle that binds one is refused where <c>battle.visibility-script-binding-unsupported</c> is: at the briefing, at the first
/// turn and for every command of a running battle (a loaded battle still loads).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>The unit-side combat hooks, owned by armors: <c>ModScript</c>'s hit, damage, melee, reaction and experience parsers.</summary>
    private static readonly string[] CombatUnitHooks =
    [
        "hitUnit", "damageUnit", "damageSpecialUnit", "tryMeleeAttackUnit", "tryPsiAttackUnit", "reactionUnitAction", "reactionUnitReaction", "aiCalculateTargetWeight", "awardExperience", "healUnit",
    ];

    /// <summary>The item-side combat hooks, owned by items: the ammunition forms of the hit and damage hooks, the melee attack and the reaction weapon.</summary>
    private static readonly string[] CombatItemHooks =
    [
        "hitUnitAmmo", "damageUnitAmmo", "damageSpecialUnitAmmo", "tryMeleeAttackItem", "tryPsiAttackItem", "reactionWeaponAction",
    ];

    /// <summary>The stat bonus parsers of an item (<c>RuleItem</c>) and of an armor (<c>psiDefence</c> and <c>meleeDodge</c>).</summary>
    private static readonly string[] ItemBonusParsers =
    [
        "damageBonusBonusStats", "meleeBonusBonusStats", "accuracyMultiplierBonusStats", "meleeMultiplierBonusStats", "throwMultiplierBonusStats",
        "closeQuartersMultiplierBonusStats",
    ];

    private static readonly string[] ArmorBonusParsers = ["psiDefenceBonusStats", "meleeDodgeBonusStats"];

    /// <summary>
    /// The armors and item types a command of the battle can bring into play, computed from the rules: the armors and spawn units (<c>BattleUnit::_spawnUnit</c>,
    /// set from the unit rule, a save or an infecting hit) of the units that are not removed and the items held, and from each, transitively, what a command can
    /// create: an item's <c>spawnUnit</c>, <c>spawnItem</c> and <c>zombieUnit</c> (with the zombie units by armor and by type), a unit type's <c>spawnUnit</c>,
    /// built-in weapons, melee and psi weapons and the armor a unit created from it wears here (<see cref="UnitRule"/>: the environment's transformation of the
    /// rule's armor, if any), an armor's corpse items, built-in, special and self-destruct items, and a firearm's compatible ammunition. The scripts of a unit
    /// or an item that appears during a command run for it as for one that was there (<c>ConvertUnit</c>, <c>SpawnNewUnit</c>, <c>SpawnNewItem</c>, the
    /// corpses), so the checks that refuse a script look at all of them.
    /// </summary>
    internal (HashSet<string> Armors, HashSet<string> Items) ReachableRules(RuntimeRuleCatalog rules)
    {
        var armors = new HashSet<string>(StringComparer.Ordinal);
        var items = new HashSet<string>(StringComparer.Ordinal);
        var unitTypes = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<(char Kind, string Id)>();
        void Armor(string id)
        {
            if (id.Length != 0 && armors.Add(id)) pending.Push(('a', id));
        }
        void Item(string id)
        {
            if (id.Length != 0 && items.Add(id)) pending.Push(('i', id));
        }
        void UnitType(string id)
        {
            if (id.Length != 0 && unitTypes.Add(id)) pending.Push(('u', id));
        }

        foreach (var unit in _units)
        {
            if (unit.Status == BattleUnitStatus.IgnoreMe) continue;
            Armor(unit.ArmorId);
            UnitType(unit.SpawnUnit);
        }
        foreach (var item in _items) Item(item.ItemType);
        // The units a reinforcement wave of the battle's deployment may bring (any wave, whenever it comes): a group's custom unit type or the race's units, and the
        // groups' item sets.
        var race = ReinforcementsRace.Length != 0 && rules.AlienRaces.TryGet(ReinforcementsRace, out var raceHandle) ? rules.AlienRaces[raceHandle].Value : null;
        foreach (var wave in ReinforcementWaves())
            foreach (var data in wave.Data)
            {
                if (data.CustomUnitType.Length != 0) UnitType(data.CustomUnitType);
                else if (race is not null)
                {
                    foreach (var member in race.Members) UnitType(member);
                    foreach (var set in race.RandomMembers)
                        foreach (var member in set) UnitType(member);
                }
                foreach (var set in data.ItemSets)
                    foreach (var item in set) Item(item);
                foreach (var set in data.ExtraRandomItems)
                    foreach (var item in set) Item(item);
            }
        while (pending.Count != 0)
        {
            var (kind, id) = pending.Pop();
            switch (kind)
            {
                case 'a':
                    if (rules.Armors.TryGet(id, out var armorHandle))
                        foreach (var corpse in rules.Armors[armorHandle].Value.Script.CorpseBattle)
                            if (corpse is { } corpseItem) Item(rules.Items.GetExternalId(corpseItem));
                    if (rules.TryGetBattleArmor(id, out var armor))
                    {
                        foreach (var builtIn in armor.BuiltInWeapons) Item(builtIn);
                        Item(armor.SpecialWeapon);
                        Item(armor.SelfDestructItem);
                    }
                    break;
                case 'i':
                    if (!rules.TryGetBattleItem(id, out var rule)) break;
                    Item(rule.SpawnItem);
                    UnitType(rule.SpawnUnit);
                    UnitType(rule.Combat.ZombieUnit);
                    foreach (var named in rule.Combat.ZombieUnitsByMaleArmor.Values.Concat(rule.Combat.ZombieUnitsByFemaleArmor.Values).Concat(rule.Combat.ZombieUnitsByType.Values))
                        UnitType(named);
                    foreach (var ammo in rule.Combat.CompatibleAmmo.SelectMany(static slot => slot)) Item(ammo);
                    break;
                default:
                    if (rules.TryGetBattleUnit(id, out var unitRule))
                    {
                        UnitType(unitRule.SpawnUnit);
                        Item(unitRule.MeleeWeapon);
                        Item(unitRule.PsiWeapon);
                        foreach (var set in unitRule.BuiltInWeaponSets)
                            foreach (var weapon in set) Item(weapon);
                        foreach (var set in unitRule.WeightedBuiltInWeaponSets)
                            foreach (var weapon in set.Keys) Item(weapon);
                    }
                    // Every unit a command creates from a unit type goes through UnitRule, which puts it in the environment's transformation of the rule's armor
                    // (a missing target is UnitRule's error when the unit is created; the gate skips it).
                    if (rules.Units.TryGet(id, out var unitHandle) && rules.Units[unitHandle].Value.Armor is { } unitArmor)
                    {
                        var worn = rules.Armors.GetExternalId(unitArmor);
                        if (ArmorTransformations is null || !ArmorTransformations.TryGetValue(worn, out var transformed)) Armor(worn);
                        else if (rules.Armors.TryGet(transformed, out _)) Armor(transformed);
                    }
                    break;
            }
        }
        return (armors, items);
    }

    /// <summary>
    /// A combat script or a stat bonus written as code that the battle's units or items would run, or a global event of either: refused with
    /// <c>battle.combat-script-unsupported</c> or <c>battle.stat-bonus-script-unsupported</c> (null when none). Armors and items are those of the battle and
    /// everything a command can create from them (<see cref="ReachableRules"/>). (A firearm that takes a psi amplifier as ammunition fires a psi attack
    /// since S13 of branch 6 and is no longer refused.)
    /// </summary>
    internal CampaignReason? CombatScriptRefusal(RuntimeContent content) => CombatScriptRefusal(content, ReachableRules(content.RuntimeRules));

    /// <summary><see cref="CombatScriptRefusal(RuntimeContent)"/> for the reachable armors and items the caller already computed.</summary>
    internal CampaignReason? CombatScriptRefusal(RuntimeContent content, (HashSet<string> Armors, HashSet<string> Items) reachable)
    {
        if (CombatUnitHooks.Concat(CombatItemHooks).Any(parser => HasEventPlan(content, parser))) return BattleFlowReasons.CombatScriptUnsupported;
        if (SkillScriptRefusal(content)) return BattleFlowReasons.CombatScriptUnsupported;
        if (ItemBonusParsers.Concat(ArmorBonusParsers).Any(parser => HasEventPlan(content, parser))) return BattleFlowReasons.StatBonusScriptUnsupported;
        var unitHooks = new HashSet<string>(CombatUnitHooks, StringComparer.Ordinal);
        var itemHooks = new HashSet<string>(CombatItemHooks, StringComparer.Ordinal);
        var armorsWithHooks = new HashSet<string>(StringComparer.Ordinal);
        var itemsWithHooks = new HashSet<string>(StringComparer.Ordinal);
        foreach (var artifact in content.Scripts)
        {
            if (artifact.OwnerSection == "armors" && unitHooks.Contains(artifact.ParserName)) armorsWithHooks.Add(artifact.OwnerId);
            else if (artifact.OwnerSection == "items" && itemHooks.Contains(artifact.ParserName)) itemsWithHooks.Add(artifact.OwnerId);
        }
        var rules = content.RuntimeRules;
        var armorBonus = false;
        var itemBonus = false;
        var (armorIds, itemTypes) = reachable;
        foreach (var armorId in armorIds)
        {
            if (armorsWithHooks.Contains(armorId)) return BattleFlowReasons.CombatScriptUnsupported;
            armorBonus |= rules.TryGetBattleArmor(armorId, out var armor) &&
                (armor.StatBonuses.PsiDefence.IsScript || armor.StatBonuses.MeleeDodge.IsScript);
        }
        foreach (var itemType in itemTypes)
        {
            if (itemsWithHooks.Contains(itemType)) return BattleFlowReasons.CombatScriptUnsupported;
            itemBonus |= rules.TryGetBattleItem(itemType, out var rule) && rule.Combat.StatBonuses.AnyScript;
        }
        if (armorBonus || itemBonus) return BattleFlowReasons.StatBonusScriptUnsupported;
        return null;
    }

    /// <summary>
    /// The skill script (<c>skillUseUnit</c>, S15): a global event of the parser, or a skill that a soldier of the battle offers (the soldier rule's skills) with a script of its own. A skill of a soldier
    /// type with no soldier in the battle brings nothing in.
    /// </summary>
    private bool SkillScriptRefusal(RuntimeContent content)
    {
        if (HasEventPlan(content, SkillUseHook)) return true;
        HashSet<string>? scripted = null;
        foreach (var artifact in content.Scripts)
            if (artifact.OwnerSection == "skills" && artifact.ParserName == SkillUseHook) (scripted ??= new HashSet<string>(StringComparer.Ordinal)).Add(artifact.OwnerId);
        if (scripted is null) return false;
        foreach (var unit in _units)
            if (SoldierSkills(unit) is { } skills)
                foreach (var handle in skills)
                    if (scripted.Contains(content.RuntimeRules.Skills.GetExternalId(handle))) return true;
        return false;
    }

    private const string SkillUseHook = "skillUseUnit";

    /// <summary>
    /// The script gate of a running battle's command: <see cref="VisibilityScriptRefusal(RuntimeContent)"/>, then <see cref="CombatScriptRefusal(RuntimeContent)"/>,
    /// with the reachable armors and items computed once for both. Ahead of them come the fixed user options the battle does not play (<see cref="AutoCombatRefusal"/>,
    /// <see cref="FixedOptionRefusal"/>), so a loaded save under such a mod takes no command, as the briefing and the end turn refuse it.
    /// </summary>
    internal CampaignReason? ScriptRefusal(RuntimeContent content)
    {
        if (AutoCombatRefusal(content) is { } autoCombat) return autoCombat;
        if (FixedOptionRefusal(content) is { } fixedOption) return fixedOption;
        var reachable = ReachableRules(content.RuntimeRules);
        return VisibilityScriptRefusal(content, reachable.Armors) ?? CombatScriptRefusal(content, reachable) ?? HealthRecoveryScriptRefusal(content, reachable.Armors) ??
            CreationScriptRefusal(content, reachable);
    }

    /// <summary>
    /// A hit reads the target's health recovery (<see cref="HasNegativeHealthRegen"/>, for the murderer rule): an armor of the battle written as code, a soldier bonus of a
    /// soldier in it written as code, or the global events of the health recovery; the reference runs them, and recovery scripts are branch 8's. The soldiers come from
    /// <paramref name="soldiers"/> (the briefing's and the first turn's campaign) or the link.
    /// </summary>
    internal CampaignReason? HealthRecoveryScriptRefusal(RuntimeContent content, HashSet<string> armors, Func<int, BattleSoldier?>? soldiers = null)
    {
        var rules = content.RuntimeRules;
        if (HasEventPlan(content, "healthRecoveryBonusStats")) return BattleFlowReasons.TurnRecoveryScriptUnsupported;
        foreach (var armorId in armors)
            if (rules.TryGetBattleArmor(armorId, out var armor) && armor.StatBonuses.Recovery.Health.IsScript) return BattleFlowReasons.TurnRecoveryScriptUnsupported;
        foreach (var unit in _units)
        {
            if (unit.SoldierId is not { } soldierId || (soldiers is null ? CampaignLink?.SoldierOf(soldierId) : soldiers(soldierId)) is not { } soldier) continue;
            foreach (var bonus in CampaignState.SoldierBonuses(soldier.Personal, RequiredRules))
                if (HasEventPlan(content, "healthSoldierRecoveryBonusStats") || RequiredRules.SoldierBonuses[bonus].Value.Recovery.Health.IsScript)
                    return BattleFlowReasons.TurnRecoveryScriptUnsupported;
        }
        return null;
    }
}

/// <summary>A unit as the stat bonuses read it (<c>statDataMap</c>'s getters on a <c>BattleUnit</c>).</summary>
internal sealed partial class BattleUnit : IStatBonusUnit
{
    public int BaseStat(StatBonusBaseStat stat) => stat switch
    {
        StatBonusBaseStat.TimeUnits => Stats.TimeUnits,
        StatBonusBaseStat.Stamina => Stats.Stamina,
        StatBonusBaseStat.Health => Stats.Health,
        StatBonusBaseStat.Bravery => Stats.Bravery,
        StatBonusBaseStat.Reactions => Stats.Reactions,
        StatBonusBaseStat.Firing => Stats.Firing,
        StatBonusBaseStat.Throwing => Stats.Throwing,
        StatBonusBaseStat.Strength => Stats.Strength,
        StatBonusBaseStat.PsiStrength => Stats.PsiStrength,
        StatBonusBaseStat.PsiSkill => Stats.PsiSkill,
        StatBonusBaseStat.Melee => Stats.Melee,
        StatBonusBaseStat.Mana => Stats.Mana,
        _ => throw new ArgumentOutOfRangeException(nameof(stat)),
    };

    /// <summary>BattleUnit::getFatalWounds: the wounds of every body part.</summary>
    public int FatalWoundCount => FatalWounds.Sum();

    /// <summary>BattleUnit::getRankInt.</summary>
    public int RankInt => Rank;
}
