using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The inventory's flows for a whole unit (Phase 8 branch 4 S4 and S5, ADR 0056): <c>InventoryState::onClearInventory</c>, <c>onAutoequip</c>, <c>_createInventoryTemplate</c> and
/// <c>_applyInventoryTemplate</c>. They run before the first turn only: the reference hides their buttons in the battle (<c>_tu</c>).
/// </summary>
internal sealed partial class BattleInventory
{
    /// <summary>The most entries a layout that a client sends may have; far more than a unit can carry.</summary>
    internal const int MaximumLayoutItems = 1000;

    internal CampaignReason? AvailableBeforeBattle(int unitId, out BattleUnit? unit) =>
        Available(unitId, out unit) ?? (ChargesTimeUnits ? BattleInventoryReasons.BeforeBattleOnly : null);

    /// <summary><c>_createInventoryTemplate</c> for the viewer's own unit, before the battle; else null.</summary>
    internal IReadOnlyList<SoldierLayoutItem>? CopyLayout(BattleViewer viewer, int unitId) =>
        viewer.Faction == BattleFaction.Player && AvailableBeforeBattle(unitId, out var unit) is null ? LayoutOf(unit!) : null;

    /// <summary>
    /// What the unit carries as a layout (<c>_createInventoryTemplate</c>, <c>saveEquipmentLayout</c>, <c>EquipmentLayoutItem</c>). A fixed weapon is kept only for the ammunition it holds in
    /// its first slot; other items only when the mod lets them go on a craft.
    /// </summary>
    internal List<SoldierLayoutItem> LayoutOf(BattleUnit unit)
    {
        var entries = new List<SoldierLayoutItem>();
        foreach (var item in _input.OrderedInventoryOf(unit))
        {
            var rule = item.BattleRule;
            if (rule.Fixed ? !NeedsAmmoForSlot(item, 0) || item.AmmoSlots[0] is null : rule.IgnoreInCraftEquip) continue;
            var ammo = new string[BattleItem.AmmoSlotCount];
            for (var slot = 0; slot < ammo.Length; slot++)
                ammo[slot] = NeedsAmmoForSlot(item, slot) && item.AmmoSlots[slot] is { } id && _input.FindItem(id) is { } loaded ? loaded.ItemType : "";
            entries.Add(new SoldierLayoutItem(item.ItemType, item.Slot, item.SlotX, item.SlotY, ammo, item.FuseTimer, rule.Fixed));
        }
        return entries;
    }

    /// <summary><c>onClearInventory</c>: everything but the fixed items goes to the ground, unprimed.</summary>
    internal CampaignReason? PlanClear(int unitId, out Func<IReadOnlyList<ICampaignEvent>>? clear)
    {
        clear = null;
        if (AvailableBeforeBattle(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        clear = () =>
        {
            _output.DropInventory(BattleState.TileOf(unit)!.Value, unit);
            _output.MarkChanged();
            return [new InventoryCleared(unit.Id)];
        };
        return null;
    }

    /// <summary><c>onAutoequip</c>: the unit takes what is useful from the ground, to what it carries; one that is no soldier takes nothing.</summary>
    internal CampaignReason? PlanAutoEquip(int unitId, out Func<IReadOnlyList<ICampaignEvent>>? equip)
    {
        equip = null;
        if (AvailableBeforeBattle(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        equip = () =>
        {
            _output.AutoEquip(unit, [.. _input.ItemsOnTile(BattleState.TileOf(unit)!.Value)]);
            _output.MarkChanged();
            return [new InventoryAutoEquipped(unit.Id)];
        };
        return null;
    }

    /// <summary>The layout that a client sent, checked entry by entry (<see cref="CheckLayout"/>), then applied (<see cref="ApplyLayout"/>) but for the items that may not be at the place it says (<see cref="MayBeAt"/>): they stay on the ground.</summary>
    internal CampaignReason? PlanLayout(int unitId, IReadOnlyList<SoldierLayoutItem>? layout, out Func<IReadOnlyList<ICampaignEvent>>? apply)
    {
        apply = null;
        if (AvailableBeforeBattle(unitId, out var found) is { } closed) return closed;
        if (CheckLayout(layout) is { } invalid) return invalid;
        var unit = found!;
        apply = () =>
        {
            // A fixed weapon's place is only compared, with the one that it has.
            SoldierLayoutItem[] allowed = [.. layout!.Where(MayBeAt).Select(entry => !entry.Fixed && CellIn(Section(entry.Slot)!, entry.SlotX, entry.SlotY) is var (x, y) ? entry with { SlotX = x, SlotY = y } : entry)];
            return Take(unit, allowed, missing: allowed.Length != layout!.Count);
        };
        return null;
    }

    /// <summary>
    /// What can be asked for of a layout that the host stored (<c>loadGlobalLayout</c>, <c>btnApplyPersonalTemplateClick</c>). <c>EquipmentLayoutItem::load</c> leaves out an entry whose item or section the
    /// mod does not have, so it is not told; neither is one on the ground, where its item stays.
    /// </summary>
    internal SoldierLayoutItem[] Known(IReadOnlyList<SoldierLayoutItem> stored) =>
        [.. stored.Where(entry => Rules.TryGetBattleItem(entry.ItemType, out _) && Section(entry.Slot) is { Type: not RuntimeBattleInventory.Ground })];

    /// <summary>The unit drops all it can and takes the layout's items (<see cref="ApplyLayout"/>).</summary>
    internal IReadOnlyList<ICampaignEvent> Take(BattleUnit unit, IReadOnlyList<SoldierLayoutItem> layout, bool missing = false)
    {
        missing |= ApplyLayout(unit, layout);
        _output.MarkChanged();
        return [new InventoryLayoutApplied(unit.Id, missing)];
    }

    /// <summary>
    /// What <c>_applyInventoryTemplate</c> takes for granted of a layout that its own code made (ADR 0056). An item's place (<see cref="MayBeAt"/>) and its ammunition's slot are no refusal, since a battle can hold
    /// an item where changed rules no longer let it be.
    /// </summary>
    private CampaignReason? CheckLayout(IReadOnlyList<SoldierLayoutItem>? layout)
    {
        if (layout is null || layout.Count > MaximumLayoutItems) return BattleInventoryReasons.LayoutSize;
        foreach (var entry in layout)
        {
            if (entry?.ItemType is not { } type || !Rules.TryGetBattleItem(type, out var rule) || rule.Fixed != entry.Fixed)
                return BattleInventoryReasons.LayoutItemUnknown;
            if (Section(entry.Slot ?? "") is not { } section) return BattleInventoryReasons.SlotUnknown;
            if (section.Type == RuntimeBattleInventory.Ground) return BattleInventoryReasons.LayoutGround;
            if (entry.AmmoItems is not { Count: <= BattleItem.AmmoSlotCount } ammo || ammo.Any(static wanted => wanted is null)) return BattleInventoryReasons.WrongAmmunition;
            if (entry.FuseTimer < -1) return BattleInventoryReasons.LayoutFuse;
        }
        return null;
    }

    /// <summary>
    /// Whether the rules let the entry's item be at its place, as a move by hand asks. It is asked of a client's layout only: one that the host stored is placed unasked, as in the reference and as a new
    /// battle does (<c>placeItemByLayout</c>). A fixed weapon stays where it is, so its place is only compared.
    /// </summary>
    private bool MayBeAt(SoldierLayoutItem entry) => entry.Fixed || Rules.TryGetBattleItem(entry.ItemType, out var rule) && Section(entry.Slot) is { } section &&
        CanBePlaced(rule, section) && FitsInSlot(section, rule, entry.SlotX, entry.SlotY);

    private static string WantedAmmo(SoldierLayoutItem entry, int slot) => slot < entry.AmmoItems.Count ? entry.AmmoItems[slot] : "";

    /// <summary>
    /// <c>_applyInventoryTemplate</c>: the unit drops all it can, then takes the layout's items from the ground one by one: an item with the layout's ammunition in it, else one of the type (an empty one
    /// is preferred) that is reloaded with ammunition from the ground. An item whose place is taken by then stays on the ground. A fixed weapon stays where it is and is only reloaded. True when an item
    /// or its ammunition was not found, or a load does not put the ammunition into its slot.
    /// </summary>
    private bool ApplyLayout(BattleUnit unit, IReadOnlyList<SoldierLayoutItem> layout)
    {
        var tile = BattleState.TileOf(unit)!.Value;
        _output.DropInventory(tile, unit);
        var missing = false;
        foreach (var entry in layout)
        {
            var section = Section(entry.Slot)!;
            var ammo = new BattleItem?[BattleItem.AmmoSlotCount];
            BattleItem? weapon = null;
            var found = false;
            foreach (var item in _input.ItemsOnTile(tile).ToArray())
            {
                // The right ammunition is remembered for a weapon that has to be reloaded.
                var isAmmo = false;
                for (var slot = 0; slot < ammo.Length; slot++)
                {
                    if (ammo[slot] is not null || WantedAmmo(entry, slot) != item.ItemType) continue;
                    ammo[slot] = item;
                    isAmmo = true;
                }
                if (isAmmo || entry.Fixed || item.ItemType != entry.ItemType) continue;
                if (found = Matches(item, entry, ref weapon)) break;
            }
            if (entry.Fixed)
                foreach (var item in _input.OrderedInventoryOf(unit))
                {
                    if (!item.BattleRule.Fixed || (item.Slot, item.SlotX, item.SlotY, item.ItemType) != (entry.Slot, entry.SlotX, entry.SlotY, entry.ItemType)) continue;
                    if (found = Matches(item, entry, ref weapon)) break;
                }
            if (!found && weapon is not null) found = Reload(unit, tile, weapon, entry, ammo);
            if (!found)
            {
                missing = true;
                continue;
            }
            if (entry.Fixed || Overlaps(unit, weapon!, section, entry.SlotX, entry.SlotY)) continue;
            Relocate(unit, weapon!, section, entry.SlotX, entry.SlotY);
            weapon!.SetFuseTimer(entry.FuseTimer, weapon.BattleRule);
        }
        return missing;
    }

    /// <summary>Whether the item has the entry's ammunition in it; it is the <paramref name="weapon"/> then, and else is kept as one to reload, unless an empty one was found before.</summary>
    private bool Matches(BattleItem item, SoldierLayoutItem entry, ref BattleItem? weapon)
    {
        var matches = true;
        for (var slot = 0; slot < BattleItem.AmmoSlotCount; slot++)
        {
            if (!NeedsAmmoForSlot(item, slot)) continue;
            var loaded = item.AmmoSlots[slot] is { } id ? _input.FindItem(id)?.ItemType ?? "" : "";
            if (loaded == WantedAmmo(entry, slot)) continue;
            if (weapon is null || weapon.AmmoSlots[slot] is not null) weapon = item;
            matches = false;
        }
        if (matches) weapon = item;
        return matches;
    }

    /// <summary>The weapon takes the ammunition found for the entry and its own goes to the ground; false, with nothing changed, when some was not found or
    /// is for a slot that a load does not put it in (<c>getSlotForAmmo</c>): one clip could be found for two slots.</summary>
    private bool Reload(BattleUnit unit, BattlePosition tile, BattleItem weapon, SoldierLayoutItem entry, BattleItem?[] ammo)
    {
        for (var slot = 0; slot < ammo.Length; slot++)
            if (WantedAmmo(entry, slot) is { Length: > 0 } wanted && (ammo[slot] is null || UnitEquipment.SlotForAmmo(Rules, weapon.Rule, wanted) != slot)) return false;
        for (var slot = 0; slot < ammo.Length; slot++)
        {
            // (TileEngine::itemDrop drops no fixed item: such ammunition is gone.)
            if (!NeedsAmmoForSlot(weapon, slot) || SetAmmoForSlot(weapon, slot, ammo[slot]) is not { BattleRule.Fixed: false } old) continue;
            Relocate(unit, old, RequiredSection(BattleState.GroundSlot), 0, 0);
            _output.ApplyGravity(tile);
        }
        return true;
    }
}
