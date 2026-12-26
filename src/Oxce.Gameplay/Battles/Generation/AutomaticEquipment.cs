using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles.Generation;

/// <summary><c>BattlescapeGenerator::autoEquip</c>, for the soldiers without a layout as a battle starts and for the one unit of the inventory's button (<c>InventoryState::onAutoequip</c>).</summary>
internal static class AutomaticEquipment
{
    /// <summary>ItemDamageType DT_SMOKE.</summary>
    private const int Smoke = 9;

    /// <summary>
    /// The soldiers among <paramref name="candidates"/>, strongest first, take the heaviest-first ground items one best-scoring item per pass until nobody takes anything (std::sort's order for equal
    /// strengths and weights is unspecified; the port keeps the order given). Then the grenades they carry are primed, by the user option. Returns the items given to carry, in order.
    /// Trying an item for its score loads ammunition into a hand weapon with an empty slot for it, as in the reference. The reference then also places the best item when it is one just loaded, which
    /// puts one clip in two places; here it is given with that, and is the unit's item of the pass (ADR 0056).
    /// </summary>
    public static IReadOnlyList<BattleItem> Equip(BattleState battle, UnitEquipment equipment, RuntimeRuleCatalog rules, IReadOnlyList<BattleUnit> candidates,
        IReadOnlyList<BattleItem> groundItems, int worldShade, bool allowAutoLoadout, int preprimeGrenades)
    {
        var units = candidates.Where(unit => equipment.HasInventory(unit) && unit.SoldierId is not null).OrderByDescending(static unit => unit.Stats.Strength).ToArray();
        var items = groundItems.OrderByDescending(equipment.TotalWeight).ToArray();
        List<BattleItem> given = [];
        bool someoneGotSomething;
        do
        {
            someoneGotSomething = false;
            foreach (var unit in units)
            {
                BattleItem? best = null;
                var highest = -1.0;
                foreach (var candidate in items)
                {
                    if (Type(candidate) == RuntimeBattleItem.FlareBattleType && worldShade <= rules.Campaign.MaximumDarknessToSeeUnits) continue;
                    var rule = candidate.BattleRule;
                    if (rule.InventoryHeight == 0 || rule.InventoryWidth == 0 || candidate.Slot != BattleState.GroundSlot) continue;
                    var score = Score(battle, equipment, unit, candidate);
                    if (equipment.AddItem(candidate, unit, allowSecondClip: true, allowAutoLoadout, allowUnloadedWeapons: true,
                            allowInfinite: true, testMode: true) && score > highest)
                    {
                        highest = score;
                        best = candidate;
                    }
                }
                if (best is { IsAmmo: true })
                {
                    someoneGotSomething = true;
                }
                else if (best is not null && equipment.AddItem(best, unit, allowSecondClip: true, allowAutoLoadout, allowUnloadedWeapons: true,
                        allowInfinite: true, testMode: false))
                {
                    someoneGotSomething = true;
                    given.Add(best);
                }
            }
        } while (someoneGotSomething);

        if (preprimeGrenades > 0)
            foreach (var unit in units)
                foreach (var item in battle.InventoryOf(unit))
                    if (IsPrimed(item, preprimeGrenades)) item.SetFuseTimer(0, item.BattleRule);
        return given;
    }

    private static int Type(BattleItem item) => item.Rule.BattleType;

    /// <summary>Ammo for an item the unit has doubles the score; more of a kind lowers it.</summary>
    private static double Score(BattleState battle, UnitEquipment equipment, BattleUnit unit, BattleItem candidate)
    {
        var type = Type(candidate);
        var count = 0;
        var baseScore = 1.0;
        foreach (var carried in battle.InventoryOf(unit))
        {
            if (equipment.SlotForAmmo(carried, candidate.ItemType) != -1) baseScore = 2.0;
            else if (type == Type(carried))
            {
                if (type is RuntimeBattleItem.FirearmBattleType or RuntimeBattleItem.MeleeBattleType or RuntimeBattleItem.MindProbeBattleType or RuntimeBattleItem.PsiAmpBattleType or RuntimeBattleItem.ScannerBattleType) count += 10;
                else if (carried.Rule.Name == candidate.Rule.Name) count++;
            }
        }
        return baseScore / (1.0 + count);
    }

    /// <summary><c>Options::preprimeGrenades</c>: 1 the smoke grenades, 2 all but the proximity grenades, 3 those too.</summary>
    private static bool IsPrimed(BattleItem item, int preprimeGrenades) => Type(item) switch
    {
        RuntimeBattleItem.GrenadeBattleType => preprimeGrenades >= 2 || item.Rule.Damage.ResistType == Smoke,
        RuntimeBattleItem.ProximityGrenadeBattleType => preprimeGrenades >= 3,
        _ => false,
    };
}
