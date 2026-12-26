using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Api;
using Oxce.Scripting.Runtime;
using Oxce.Scripting.Types;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The ammunition, move cost and action cost queries of <c>BattleItem</c> and the inventory and special item lookups and loops of <c>BattleUnit</c>
/// (Phase 7 branch 6 S7, <c>BattleItem.cpp</c> and <c>BattleUnit.cpp</c> script wrappers). A loop is the compiler's pair of a hidden <c>.init</c>
/// (counter 0, limit the list's size) and the step (<c>.list</c>, which yields the item at the counter and advances it).
/// </summary>
internal static partial class BattleScriptBindings
{
    private static readonly ScriptTypeId InventoryType = ReferenceScriptApiCatalog.Instance.TryGetType("RuleInventory", out var inventory) ? inventory!.Id : default;
    private static readonly ScriptTypeId ItemRuleType = ReferenceScriptApiCatalog.Instance.TryGetType("RuleItem", out var itemRule) ? itemRule!.Id : default;

    private static BattleItem? ItemAt(BattleScriptHost host, int?[] ids, int slot) =>
        (uint)slot < (uint)ids.Length && ids[slot] is { } id ? host.Battle.ItemById(id) : null;

    private static void RegisterInventory()
    {
        // BattleItem::getAmmoForSlot(slot) is the raw loaded item (an empty clip included); an out of range slot is null.
        Ref<BattleItem>("BattleItem.getAmmoItem", (h, i, _) => ItemAt(h, i.AmmoSlots, 0));
        Ref<BattleItem>("BattleItem.getAmmoForSlot", (h, i, a) => ItemAt(h, i.AmmoSlots, a[2].Scalar));
        // The const form: the item feeding the action, null without a config, without ammunition or with it spent.
        Ref<BattleItem>("BattleItem.getAmmoForAction", (h, i, a) => h.Battle.AmmoForActionType(i, (BattleActionType)a[2].Scalar));
        // getRuleInventoryMoveToCostScript: 0 without a slot or a target; the reference reads past a costs table with no entry, which answers 0 here.
        Int<BattleItem>("BattleItem.getMoveToCost", (h, i, a) =>
            i.Slot.Length != 0 && a[2].Reference is RuntimeInventoryRule target && h.Battle.Inventory.Section(i.Slot) is { } from && h.Battle.Inventory.Section(target.Id) is { } to
                ? BattleInventory.MoveToCost(i, from, to) ?? 0 : 0);
        // getActionTUsScript: -1 without the unit.
        Raw("BattleItem.getActionCost.getTimeUnits", (_, _, a) =>
            Set(a, a[0].Reference is BattleItem item && a[2].Reference is BattleUnit unit ? unit.ActionCost(item.BattleRule.ActionCosts, (BattleActionType)a[3].Scalar).Time : -1));
        Int<BattleItem>("BattleItem.getFuseTimerDefault", (_, i, _) => BattleState.FuseTimerDefault(i.BattleRule), whenNull: -1);

        RegisterItemList("getInventoryItem", static (h, u) => h.Battle.OrderedInventoryOf(u).ToArray());
        RegisterItemList("getSpecialItem", static (h, u) => h.Battle.SpecialWeapons(u).ToArray());
    }

    /// <summary>
    /// <c>getInventoryItem</c>: by index (an out of range index is null), by item rule, by section, or by section and item rule (the first match in the unit's
    /// order); with the section or rule null nothing matches. <c>getSpecialItem</c> is the index form only.
    /// </summary>
    private static void RegisterItemList(string operation, Func<BattleScriptHost, BattleUnit, BattleItem[]> list)
    {
        var name = "BattleUnit." + operation;
        Raw(name, (host, declaration, args) =>
        {
            BattleItem? found = null;
            if (args[0].Reference is BattleUnit unit)
            {
                var items = list(host, unit);
                var parameters = declaration.Parameters;
                var (second, third, index) = (args[2].Reference, args.Length > 3 ? args[3].Reference : null, args[2].Scalar);
                if (parameters.Count == 4)
                    found = items.FirstOrDefault(item => InSection(item, second) && ReferenceEquals(item.Rule, third));
                else if (parameters[2].Type.Id == InventoryType)
                    found = items.FirstOrDefault(item => InSection(item, second));
                else if (parameters[2].Type.Id == ItemRuleType)
                    found = items.FirstOrDefault(item => ReferenceEquals(item.Rule, second));
                else if ((uint)index < (uint)items.Length)
                    found = items[index];
            }
            args[1] = ScriptRuntimeValue.FromReference(found);
        });
        Int<BattleUnit>(name + ".size", (h, u, _) => list(h, u).Length);
        Raw(name + ".init", (host, _, args) =>
        {
            args[1] = ScriptRuntimeValue.FromScalar(0);
            args[2] = ScriptRuntimeValue.FromScalar(args[0].Reference is BattleUnit unit ? list(host, unit).Length : 0);
        });
        Raw(name + ".list", (host, _, args) =>
        {
            var index = args[1].Scalar;
            if (args[0].Reference is not BattleUnit unit)
            {
                (args[1], args[2], args[3]) = (ScriptRuntimeValue.FromScalar(0), ScriptRuntimeValue.FromScalar(0), ScriptRuntimeValue.FromReference(null));
                return;
            }
            var items = list(host, unit);
            args[3] = ScriptRuntimeValue.FromReference((uint)index < (uint)items.Length ? items[index] : null);
            args[1] = ScriptRuntimeValue.FromScalar(unchecked(index + 1));
        });
    }

    private static bool InSection(BattleItem item, object? section) => section is RuntimeInventoryRule rule && item.Slot == rule.Id;
}
