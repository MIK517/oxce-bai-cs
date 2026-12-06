using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// What the battle can bring into play (<see cref="ReachableRules"/>) and the script gate of a running battle's command. Every combat script runs on the hooks since Phase 7 branch 8 S7
/// (<see cref="BattleScriptHooks"/>), so the combat refusal is gone; the creation scripts (S9) are the gate that is left.
/// </summary>
internal sealed partial class BattleState
{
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
    /// The script gate of a running battle's command: the creation scripts' (<see cref="CreationScriptRefusal(RuntimeContent, (HashSet{string}, HashSet{string}))"/>).
    /// Ahead of it come the fixed user options the battle does not play (<see cref="AutoCombatRefusal"/>,
    /// <see cref="FixedOptionRefusal"/>), so a loaded save under such a mod takes no command, as the briefing and the end turn refuse it.
    /// </summary>
    internal CampaignReason? ScriptRefusal(RuntimeContent content)
    {
        if (AutoCombatRefusal(content) is { } autoCombat) return autoCombat;
        if (FixedOptionRefusal(content) is { } fixedOption) return fixedOption;
        return CreationScriptRefusal(content, ReachableRules(content.RuntimeRules));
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
