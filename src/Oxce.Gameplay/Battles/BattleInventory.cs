using System.Collections.Immutable;
using System.Collections.ObjectModel;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>A checked inventory move: nothing has changed yet.</summary>
internal sealed record InventoryMove(BattleUnit Unit, BattleItem Item, RuntimeBattleInventory From, RuntimeBattleInventory To, int X, int Y, int Cost);

/// <summary>What <see cref="BattleInventory"/> reads of the battle: its phase and side, the units and the items with who carries them and where they lie. It writes the units and items it moves itself.</summary>
internal interface IBattleInventoryInput
{
    RuntimeRuleCatalog? Rules { get; }
    BattlePhase Phase { get; }
    BattleFaction Side { get; }

    IReadOnlyList<BattleUnit> Units { get; }

    BattleUnit? UnitById(int id);

    /// <summary>An item of the battle, or null.</summary>
    BattleItem? ItemById(int id);

    /// <summary>An item of the battle or of its recovery lists, or null.</summary>
    BattleItem? FindItem(int id);

    /// <summary>What the unit carries in its sections, by arrival (<see cref="BattleState.OrderedInventoryOf"/>).</summary>
    ImmutableArray<BattleItem> OrderedInventoryOf(BattleUnit unit);

    /// <summary>What lies on the tile, by arrival (<see cref="BattleState.ItemsOnTile"/>).</summary>
    IEnumerable<BattleItem> ItemsOnTile(BattlePosition tile);

    /// <summary>The item's weight with its ammunition's (<c>BattleItem::getTotalWeight</c>).</summary>
    int TotalWeight(BattleItem item);

    /// <summary>The unit's health goes down by itself (<c>BattleUnit::hasNegativeHealthRegen</c>).</summary>
    bool HasNegativeHealthRegen(BattleUnit unit);

    /// <summary>One of the item's shots, or its hit, has ammunition, or it takes none (<c>BattleItem::haveAnyAmmo</c>).</summary>
    bool HaveAnyAmmo(BattleItem item);

    /// <summary>The unit's name (<c>BattleUnit::getName</c>).</summary>
    BattleUnitNameView DisplayNameOf(BattleUnit unit);
}

/// <summary>What <see cref="BattleInventory"/> has the battle do: the order of the items, the danger of a dropped grenade, the gravity at the close.</summary>
internal interface IBattleInventoryOutput
{
    /// <summary>The next arrival number, for an item that joins a unit.</summary>
    long NextArrival();

    /// <summary>The item lies on the tile after the others (<c>Tile::addItem</c>).</summary>
    void AddToTile(BattleItem item, BattlePosition tile);

    /// <summary>The tiles in the blast of a live grenade dropped at a unit's feet are dangerous for the AI (<c>TileEngine::setDangerZone</c>).</summary>
    void SetDangerZone(BattlePosition tile, BattleItem grenade, BattleUnit dropper);

    /// <summary>What the unit carries, but for its fixed items, lies on the tile, the fuses that can be unprimed off (<c>TileEngine::itemDropInventory</c> with <c>unprimeItems</c>).</summary>
    void DropInventory(BattlePosition tile, BattleUnit unit);

    /// <summary>The unit, when it is a soldier, takes the best of the items, whatever its layout (<c>BattlescapeGenerator::autoEquip</c>).</summary>
    void AutoEquip(BattleUnit unit, IReadOnlyList<BattleItem> items);

    /// <summary>The unit and the items on the tile fall when nothing holds them (<c>TileEngine::applyGravity</c>); a unit's fall is queued.</summary>
    void ApplyGravity(BattlePosition? tile);

    void MarkChanged();
}

/// <summary>
/// The battle's inventory (audit BA1, ADR 0056): <c>Inventory::mouseClick</c>'s pick up and drop, <c>fitItem</c>, <c>overlapItems</c>,
/// <c>RuleInventory::fitItemInSlot</c>, <c>BattleItem::getMoveToCost</c>, <c>BattleItem::occupiesSlot</c>, <c>TileEngine::itemMoveInventory</c>,
/// the ammunition and the fuses (<c>BattleInventoryAmmo.cs</c>), the layouts, clearing and the automatic equipment (<c>BattleInventoryLayouts.cs</c>), <c>InventoryState::saveEquipmentLayout</c> and what the screen's destructor
/// settles (<see cref="Close"/>). It reads the battle through <see cref="IBattleInventoryInput"/>, changes the units' time units and the items' places,
/// ammunition and fuses, and answers through <see cref="IBattleInventoryOutput"/> and the map (<see cref="BattleField"/>: who stands on a tile, the light and
/// the sight at the close). The battle keeps the lists of the units and items and what each unit carries.
/// </summary>
internal sealed partial class BattleInventory
{
    private readonly IBattleInventoryInput _input;
    private readonly IBattleInventoryOutput _output;
    private readonly BattleField _field;

    public BattleInventory(IBattleInventoryInput input, IBattleInventoryOutput output, BattleField field)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(field);
        _input = input;
        _output = output;
        _field = field;
    }

    private RuntimeRuleCatalog Rules => _input.Rules ?? throw new InvalidOperationException("The battle has no rules.");

    internal RuntimeBattleInventory? Section(string id) =>
        Rules.Battle.Equipment.Inventories.FirstOrDefault(inventory => inventory.Id == id);

    private RuntimeBattleInventory? Ground() =>
        Section(BattleState.GroundSlot);

    /// <summary>The inventory screen is open to a unit: after the briefing, in the battle on X-COM's turn, for a live X-COM unit on the map with an inventory.</summary>
    internal CampaignReason? Available(int unitId, out BattleUnit? unit)
    {
        unit = null;
        if (_input.Phase == BattlePhase.Briefing || _input.Phase == BattlePhase.InProgress && _input.Side != BattleFaction.Player)
            return BattleInventoryReasons.Unavailable;
        unit = _input.UnitById(unitId);
        if (unit is null || unit.Faction != BattleFaction.Player || unit.IsOut || unit.Position is null ||
            unit.Armor?.Battle is not { } armor || !armor.HasInventory)
        {
            unit = null;
            return BattleInventoryReasons.UnitUnavailable;
        }
        return null;
    }

    /// <summary>Whether the moves cost time units: the battle's inventory does (<c>_tu</c>), the pre-battle one does not.</summary>
    internal bool ChargesTimeUnits => _input.Phase == BattlePhase.InProgress;

    /// <summary>BattleItem::occupiesSlot(x, y) and occupiesSlot(x, y, item) for an item in the section: a held item fills its hand; a grid item its rectangle.</summary>
    private static bool Occupies(BattleItem holder, RuntimeBattleInventory slot, int x, int y, BattleItem? other)
    {
        if (holder.Slot != slot.Id || other is not null && other.Id == holder.Id) return false;
        if (slot.Type == RuntimeBattleInventory.Hand) return true;
        var rule = holder.BattleRule;
        if (other is null)
            return x >= holder.SlotX && x < holder.SlotX + rule.InventoryWidth && y >= holder.SlotY && y < holder.SlotY + rule.InventoryHeight;
        var otherRule = other.BattleRule;
        return !(x >= holder.SlotX + rule.InventoryWidth || x + otherRule.InventoryWidth <= holder.SlotX ||
            y >= holder.SlotY + rule.InventoryHeight || y + otherRule.InventoryHeight <= holder.SlotY);
    }

    /// <summary>BattleUnit::getItem(slot, x, y) for a section that is not the ground.</summary>
    internal BattleItem? ItemAt(BattleUnit unit, RuntimeBattleInventory slot, int x, int y) =>
        _input.OrderedInventoryOf(unit).FirstOrDefault(candidate => Occupies(candidate, slot, x, y, null));

    /// <summary>Inventory::overlapItems for a section that is not the ground.</summary>
    internal bool Overlaps(BattleUnit unit, BattleItem item, RuntimeBattleInventory slot, int x, int y) =>
        _input.OrderedInventoryOf(unit).Any(candidate => Occupies(candidate, slot, x, y, item));

    /// <summary>RuleInventory::fitItemInSlot for a hand or a grid section: every cell of the item's rectangle is a slot.</summary>
    internal static bool FitsInSlot(RuntimeBattleInventory slot, RuntimeBattleItem item, int x, int y)
    {
        if (slot.Type != RuntimeBattleInventory.Slot) return true;
        var total = item.InventoryWidth * item.InventoryHeight;
        var found = 0;
        foreach (var cell in slot.Slots)
        {
            if (found >= total) break;
            if (cell.X >= x && cell.X < x + item.InventoryWidth && cell.Y >= y && cell.Y < y + item.InventoryHeight) found++;
        }
        return found == total;
    }

    /// <summary>RuleInventory::checkSlotInPosition: a hand has one cell, 0 and 0, whatever a client names.</summary>
    private static (int X, int Y) CellIn(RuntimeBattleInventory slot, int x, int y) => slot.Type == RuntimeBattleInventory.Hand ? (0, 0) : (x, y);

    /// <summary>RuleItem::canBePlacedIntoInventorySection: no list allows every section; the ground is always allowed.</summary>
    internal static bool CanBePlaced(RuntimeBattleItem item, RuntimeBattleInventory slot) =>
        item.SupportedInventorySections.Count == 0 || slot.Type == RuntimeBattleInventory.Ground || item.SupportedInventorySections.Contains(slot.Id);

    /// <summary>
    /// BattleItem::getMoveToCost: the cost between two sections (none within one), free stays free, a drop from a hand costs the
    /// section's cost, else the item's move cost percentage (at least 1). Null when the table has no entry (the reference reads past it).
    /// </summary>
    internal static int? MoveToCost(BattleItem item, RuntimeBattleInventory from, RuntimeBattleInventory to)
    {
        int cost;
        if (from.Id == to.Id) cost = 0;
        else if (!from.Costs.TryGetValue(to.Id, out cost)) return null;
        if (cost == 0) return 0;
        if (from.Type == RuntimeBattleInventory.Hand && to.Type == RuntimeBattleInventory.Ground) return cost;
        return Math.Max(1, cost * item.InventoryMoveCostPercent / 100);
    }

    private static bool IsHeld(BattleUnit unit, BattleItem item) =>
        item.OwnerUnitId == unit.Id && item.Slot.Length != 0 && !item.IsSpecialWeapon;

    private static bool IsOnTileOf(BattleUnit unit, BattleItem item) =>
        item.OwnerUnitId is null && item.Tile is { } tile && tile == BattleState.TileOf(unit) && item.Slot == BattleState.GroundSlot;

    /// <summary>
    /// The pick-up and drop of <c>Inventory::mouseClick</c>, checked: the item must be the unit's or lie on its tile and not be
    /// fixed; the section must exist and take the item; a grid or hand position must be free and fit (an occupied position with a weapon
    /// that takes ammo is a load, see the overload with the Shift key); the move must be affordable in the battle. The ground takes any item at once, and a
    /// ground weapon named by the drop loads it (<c>ontoItemId</c>). An enabled grenade dropped where a unit stands sets the danger zone (<see cref="Relocate"/>).
    /// </summary>
    internal CampaignReason? PlanMove(int unitId, int itemId, string slotId, int x, int y, out InventoryMove? move) =>
        PlanMove(unitId, itemId, slotId, x, y, false, out move, out _);

    /// <summary>
    /// <see cref="PlanMove(int, int, string, int, int, out InventoryMove?)"/> with the Shift key, and the load a drop on a weapon that takes the item as ammunition makes
    /// instead (<paramref name="load"/>: it applies the load and returns its events; <paramref name="move"/> is then null).
    /// </summary>
    internal CampaignReason? PlanMove(int unitId, int itemId, string slotId, int x, int y, bool shift, out InventoryMove? move,
        out Func<IReadOnlyList<ICampaignEvent>>? load, int? ontoItemId = null)
    {
        move = null;
        load = null;
        if (Available(unitId, out var unit) is { } closed) return closed;
        var item = _input.ItemById(itemId);
        if (item is null || !IsHeld(unit!, item) && !IsOnTileOf(unit!, item)) return BattleInventoryReasons.ItemUnknown;
        var itemRule = item.BattleRule;
        if (itemRule.Fixed) return BattleInventoryReasons.ItemFixed;
        if (Section(slotId) is not { } to) return BattleInventoryReasons.SlotUnknown;
        var from = Section(item.Slot) ?? Ground()!;
        if (to.Type == RuntimeBattleInventory.Ground)
        {
            x = 0;
            y = 0;
            // Inventory::mouseClick: the ground item under the drop (_selUnit->getItem(ground, x, y)) that is not stackable with the dropped item and is a
            // weapon with ammunition takes it as a load ("Put item in weapon"); a stackable item or none is a plain drop.
            if (ontoItemId is { } ontoId)
            {
                var onto = _input.ItemById(ontoId);
                if (onto is null || !IsOnTileOf(unit!, onto)) return BattleInventoryReasons.ItemUnknown;
                if (onto.Id != item.Id && !CanBeStacked(onto, item))
                    return onto.IsWeaponWithAmmo ? PlanLoad(unit!, item, onto, shift, out load) : BattleInventoryReasons.NoRoom;
            }
        }
        else
        {
            (x, y) = CellIn(to, x, y);
            if (!CanBePlaced(itemRule, to)) return BattleInventoryReasons.SectionUnsupported;
            if (ItemAt(unit!, to, x, y) is { } target && target.Id != item.Id)
                return target.IsWeaponWithAmmo ? PlanLoad(unit!, item, target, shift, out load) : BattleInventoryReasons.NoRoom;
            if (Overlaps(unit!, item, to, x, y) || !FitsInSlot(to, itemRule, x, y)) return BattleInventoryReasons.NoRoom;
        }
        // The cost is read only where it is charged (the reference's `!_tu || spendTimeUnits(...)`).
        var cost = 0;
        if (ChargesTimeUnits)
        {
            if (MoveToCost(item, from, to) is not { } charged) return BattleInventoryReasons.CostUnknown;
            if (charged > unit!.TimeUnits) return BattleInventoryReasons.NotEnoughTimeUnits;
            cost = charged;
        }
        move = new InventoryMove(unit!, item, from, to, x, y, cost);
        return null;
    }

    /// <summary>Inventory::canBeStacked: the same item rules and, slot by slot, either no ammunition on both or the same ammunition type and quantity.</summary>
    private bool CanBeStacked(BattleItem a, BattleItem b)
    {
        if (a.ItemType != b.ItemType) return false;
        for (var slot = 0; slot < BattleItem.AmmoSlotCount; slot++)
        {
            var ammoA = a.AmmoSlots[slot] is { } idA ? _input.FindItem(idA) : null;
            var ammoB = b.AmmoSlots[slot] is { } idB ? _input.FindItem(idB) : null;
            if (ammoA is not null && ammoB is not null)
            {
                if (ammoA.ItemType != ammoB.ItemType || ammoA.AmmoQuantity != ammoB.AmmoQuantity) return false;
            }
            else if (ammoA is not null || ammoB is not null)
            {
                return false;
            }
        }
        // Neither is primed, neither carries a unit, and a medikit has the same charges.
        return a.FuseTimer == -1 && b.FuseTimer == -1 && a.CorpseUnitId is null && b.CorpseUnitId is null &&
            a.PainKillerQuantity == b.PainKillerQuantity && a.HealQuantity == b.HealQuantity && a.StimulantQuantity == b.StimulantQuantity;
    }

    private static int RuleBattleType(BattleItem item) =>
        item.HasRule ? item.Rule.BattleType : 0;

    /// <summary>
    /// TileEngine::itemMoveInventory: to the ground the item leaves its owner and lies on the unit's tile (<see cref="TileOf"/>; an unconscious unit it
    /// is lands there); from the ground (or from nowhere) it joins the unit (and an unconscious unit it is leaves the map); between
    /// sections only the section and position change. The time units are spent first, as the reference does.
    /// </summary>
    internal void ApplyMove(InventoryMove move)
    {
        var (unit, item, _, to, x, y, cost) = move;
        unit.TimeUnits -= cost;
        Relocate(unit, item, to, x, y);
        _output.MarkChanged();
    }

    /// <summary><c>Inventory::moveItem</c> (<c>TileEngine::itemMoveInventory</c>): the item takes the section and position, leaving or joining the unit and its tile as the sections say. Nothing is charged.</summary>
    private void Relocate(BattleUnit unit, BattleItem item, RuntimeBattleInventory to, int x, int y)
    {
        if (to.Id != item.Slot)
        {
            if (to.Type == RuntimeBattleInventory.Ground)
            {
                var tile = BattleState.TileOf(unit)!.Value;
                // TileEngine::itemMoveInventory: a live grenade with a blast dropped where a unit stands sets the danger zone, and that dropper (the unit
                // on the tile) learns the tile as a clue (updateEnemyKnowledge).
                var dropper = _field.UnitOnTile(_field.Map.TileIndex(tile));
                if (dropper is not null && item.Rule is { BattleType: RuntimeBattleItem.GrenadeBattleType } grenadeRule && item.FuseEnabled &&
                    grenadeRule.Damage.ResistType != RuntimeItemDamageRule.DamageNone)
                    _output.SetDangerZone(tile, item, dropper);
                dropper?.UpdateEnemyKnowledge(_field.Map.TileIndex(tile));
                BattleState.MoveToOwner(item, null);
                _output.AddToTile(item, tile);
                if (item.CorpseUnitId is { } corpse && _input.UnitById(corpse) is { Status: BattleUnitStatus.Unconscious } lying)
                    lying.Position = tile;
            }
            else if (item.Slot.Length == 0 || item.Slot == BattleState.GroundSlot)
            {
                BattleState.MoveToOwner(item, unit.Id);
                item.ArrivalOrder = _output.NextArrival();
                item.DroppedOnAlienTurn = false;
                if (item.CorpseUnitId is { } corpse && _input.UnitById(corpse) is { Status: BattleUnitStatus.Unconscious } carried)
                    carried.Position = null;
            }
        }
        item.Slot = to.Id;
        item.SlotX = x;
        item.SlotY = y;
    }

    internal BattleItem? HandItem(BattleUnit unit, bool right)
    {
        foreach (var item in _input.OrderedInventoryOf(unit))
            if (Section(item.Slot) is { } section && (right ? section.IsRightHand : section.IsLeftHand)) return item;
        return null;
    }

    private static RuntimeItemRule? ItemRule(BattleItem item) =>
        item.HasRule ? item.Rule : null;

    /// <summary>
    /// The Ctrl click of <c>Inventory::mouseClick</c>. A carried item drops to the ground. A ground item is tried in the smart
    /// choice's cheapest section (when asked), else its default section, the first of its category's inventory order, and the
    /// vanilla section for its battle type; then the alphabetical order of all sections. With the mod's extended slot sorting the last fallback follows the list order.
    /// </summary>
    internal CampaignReason? PlanAutoPlace(int unitId, int itemId, bool smart, out InventoryMove? result)
    {
        result = null;
        if (Available(unitId, out var unit) is { } closed) return closed;
        var item = _input.ItemById(itemId);
        if (item is null || !IsHeld(unit!, item) && !IsOnTileOf(unit!, item)) return BattleInventoryReasons.ItemUnknown;
        var itemRule = item.BattleRule;
        if (itemRule.Fixed) return BattleInventoryReasons.ItemFixed;
        var ground = Ground();
        if (ground is null) return BattleInventoryReasons.SlotUnknown;
        if (item.Slot != BattleState.GroundSlot) return PlanMove(unitId, itemId, ground.Id, 0, 0, out result);

        // The plan is made on a copy of the choice only: the reference moves the item as soon as a section takes it, so the move itself
        // is applied by the caller through the returned plan.
        var warning = BattleInventoryReasons.NoRoom;
        var sections = Rules.Battle.Equipment.Inventories.Where(static section => section.Type != RuntimeBattleInventory.Ground)
            .OrderBy(static section => section.Id, StringComparer.Ordinal).ToArray();
        var from = Section(item.Slot) ?? ground;
        RuntimeBattleInventory? chosen = null;
        InventoryMove? Try(RuntimeBattleInventory slot)
        {
            if (!CanBePlaced(itemRule, slot))
            {
                warning = BattleInventoryReasons.SectionUnsupported;
                return null;
            }
            var maxX = slot.Slots.Count == 0 ? 0 : Math.Max(0, slot.Slots.Max(static cell => cell.X));
            var maxY = slot.Slots.Count == 0 ? 0 : Math.Max(0, slot.Slots.Max(static cell => cell.Y));
            for (var y = 0; y <= maxY; y++)
                for (var x = 0; x <= maxX; x++)
                {
                    if (Overlaps(unit!, item, slot, x, y) || !FitsInSlot(slot, itemRule, x, y)) continue;
                    var cost = 0;
                    if (ChargesTimeUnits)
                    {
                        if (MoveToCost(item, from, slot) is not { } charged)
                        {
                            warning = BattleInventoryReasons.CostUnknown;
                            continue;
                        }
                        if (charged > unit!.TimeUnits)
                        {
                            warning = BattleInventoryReasons.NotEnoughTimeUnits;
                            continue;
                        }
                        cost = charged;
                    }
                    return new InventoryMove(unit!, item, from, slot, x, y, cost);
                }
            return null;
        }

        if (smart)
        {
            var right = Section("STR_RIGHT_HAND");
            var left = Section("STR_LEFT_HAND");
            var rightItem = HandItem(unit!, right: true);
            var leftItem = HandItem(unit!, right: false);
            var cheapest = int.MaxValue;
            foreach (var section in sections)
            {
                if (Try(section) is null) continue;
                if (right is null || left is null) return BattleInventoryReasons.SlotUnknown;
                if (!HandCost(section, right, out var toRight) || !HandCost(section, left, out var toLeft)) return BattleInventoryReasons.CostUnknown;
                var cost = Math.Min(toRight, toLeft);
                if (section.IsLeftHand && rightItem is not null && ItemRule(rightItem) is { BlockingBothHands: true } ||
                    section.IsRightHand && leftItem is not null && ItemRule(leftItem) is { BlockingBothHands: true })
                    continue;
                if (section.IsLeftHand && rightItem is not null && ItemRule(rightItem) is { TwoHanded: true } ||
                    section.IsRightHand && leftItem is not null && ItemRule(leftItem) is { TwoHanded: true })
                    cost += 10;
                if (cost <= cheapest)
                {
                    cheapest = cost;
                    chosen = section;
                }
            }
            if (chosen is null)
            {
                // No section: the item "moves" to the ground it lies on, which costs nothing and changes nothing.
                return null;
            }
            if (Try(chosen) is { } direct)
            {
                result = direct;
                return null;
            }
        }
        else
        {
            InventoryMove? placed = null;
            if (itemRule.DefaultInventorySlot.Length != 0 && Section(itemRule.DefaultInventorySlot) is { Type: not RuntimeBattleInventory.Ground } preferred)
                placed = Try(preferred);
            if (placed is null)
                foreach (var name in CategoryInvOrder(itemRule))
                {
                    if (Section(name) is not { } section || section.Type == RuntimeBattleInventory.Ground) continue;
                    if ((placed = Try(section)) is not null) break;
                }
            if (placed is null)
            {
                var vanilla = (RuleBattleType(item)) switch
                {
                    1 => "STR_RIGHT_HAND",
                    8 or 9 or 3 or 11 => "STR_LEFT_HAND",
                    _ => itemRule.InventoryHeight > 2 ? "STR_BACK_PACK" : "STR_BELT",
                };
                if (Section(vanilla) is { } section && section.Type != RuntimeBattleInventory.Ground) placed = Try(section);
            }
            if (placed is null)
                foreach (var section in Rules.Campaign.ExtendedInventorySlotSorting
                    ? Rules.Battle.Equipment.Inventories.Where(static section => section.Type != RuntimeBattleInventory.Ground) : sections)
                    if ((placed = Try(section)) is not null) break;
            if (placed is not null)
            {
                result = placed;
                return null;
            }
        }
        return warning;
    }

    /// <summary>RuleInventory::getCost to a hand: 0 within the hand; a section without the entry is false (the reference reads past its table; refused as cost-unknown).</summary>
    private static bool HandCost(RuntimeBattleInventory section, RuntimeBattleInventory hand, out int cost)
    {
        cost = 0;
        return section.Id == hand.Id || section.Costs.TryGetValue(hand.Id, out cost);
    }

    private IEnumerable<string> CategoryInvOrder(RuntimeBattleItem item)
    {
        foreach (var category in item.Categories)
            if (Rules.Battle.Equipment.CategoryInventoryOrders.TryGetValue(category, out var order)) return order;
        return [];
    }

    /// <summary>InventoryState::saveEquipmentLayout: each X-COM soldier's unit keeps its inventory as the soldier's layout (<see cref="LayoutOf"/>).</summary>
    internal IReadOnlyDictionary<int, IReadOnlyList<SoldierLayoutItem>> SaveEquipmentLayout()
    {
        var layouts = new Dictionary<int, IReadOnlyList<SoldierLayoutItem>>();
        foreach (var unit in _input.Units)
            if (unit.SoldierId is { } soldier) layouts[soldier] = LayoutOf(unit);
        return layouts;
    }

    /// <summary>
    /// InventoryState's destructor, as the inventory closes: gravity on the tile of the unit it was open for (the reference's selected unit; none when there is no unit or it is off the
    /// map), the items' light (a flare dropped or picked up), then everyone's field of view. The falls that gravity queues are the caller's to resolve.
    /// </summary>
    internal void Close(int? unitId)
    {
        _output.ApplyGravity(unitId is { } chosen ? _input.UnitById(chosen)?.Position : null);
        _field.CalculateLighting(BattleLightLayer.Items);
        _field.RecalculateFov();
    }

    /// <summary>The unit's inventory screen as the owning faction sees it. <paramref name="research"/> decides which names it tells.</summary>
    internal BattleInventoryView? ViewOf(BattleResearchGate research, BattleViewer viewer, int unitId)
    {
        ArgumentNullException.ThrowIfNull(research);
        if (viewer.Faction != BattleFaction.Player || Available(unitId, out var unit) is not null) return null;
        // A battle just loaded may not have asked for the armor yet.
        unit!.EnsureBound(Rules);
        // The costs go by the section and the item's percentage, so that hundreds of items share a few lists.
        var costs = new Dictionary<(string Slot, int Percent), ReadOnlyDictionary<string, int>>();
        var piles = new Dictionary<string, List<BattleItem>>(StringComparer.Ordinal);
        var ground = GroundViews();
        var slots = Rules.Battle.Equipment.Inventories.Select(static section => new BattleInventorySlotView(section.Id, section.Type,
            section.Slots.Select(static cell => new BattleInventoryCell(cell.X, cell.Y)).ToArray())).ToArray();
        return new BattleInventoryView(unitId, unit.TimeUnits, ChargesTimeUnits, slots, _input.OrderedInventoryOf(unit).Select(item => View(item) with { StackItemId = PileOf(item)?.Id ?? 0 }).ToArray(), ground)
        {
            Strength = unit.Stats.Strength,
            ArmorWeight = unit.Armor!.Battle.Weight,
            ArmorId = unit.ArmorId,
            Summoned = unit.SummonedPlayerUnit,
        };

        BattleInventoryItemView View(BattleItem item)
        {
            var rule = item.BattleRule;
            var loaded = new List<string>();
            for (var slot = 0; slot < item.AmmoSlots.Length; slot++)
                loaded.Add(item.IsWeaponWithAmmo && item.AmmoSlots[slot] is { } id && id != item.Id && _input.FindItem(id) is { } ammo ? ammo.ItemType : "");
            return new BattleInventoryItemView(item.Id, item.ItemType, item.Slot, item.SlotX, item.SlotY, rule.InventoryWidth, rule.InventoryHeight,
                item.FuseTimer, item.AmmoQuantity, loaded.AsReadOnly(), rule.Fixed)
            {
                Name = NameOf(item, research),
                Researched = IsResearched(item, research),
                AmmoNames = AmmoNamesOf(item, research),
                Ammo = AmmoShownOf(item),
                RoundsLeft = item.Rule.BattleType == RuntimeBattleItem.AmmoBattleType && (rule.AmmoRechargeable || BattleState.AmmoQuantityOf(item) != 0) ? BattleState.AmmoQuantityOf(item) : null,
                BodyName = item.CorpseUnitId is { } body && _input.UnitById(body) is { Status: BattleUnitStatus.Unconscious } unconscious ? _input.DisplayNameOf(unconscious) : null,
                SearchNames = SearchNamesOf(item, research),
                Weight = _input.TotalWeight(item),
                FuseEnabled = item.FuseEnabled,
                HealQuantity = item.HealQuantity,
                PainKillerQuantity = item.PainKillerQuantity,
                StimulantQuantity = item.StimulantQuantity,
                MoveCosts = CostsOf(item),
                Stackable = CanBeStacked(item, item),
                HasAnyAmmo = _input.HaveAnyAmmo(item),
                FuseSettable = item.FuseTimer == -1 && unit.Options.FuseTypeOf(rule) == BattleState.SetFuseType && rule.ActionCosts.Of(RuntimeItemActionCosts.Prime).Cost.Time > 0,
            };
        }

        BattleInventoryItemView[] GroundViews()
        {
            return [.. _input.ItemsOnTile(BattleState.TileOf(unit)!.Value).Select(item =>
            {
                var first = PileOf(item);
                if (first is null)
                {
                    if (!piles.TryGetValue(item.ItemType, out var firsts)) piles.Add(item.ItemType, firsts = []);
                    firsts.Add(first = item);
                }
                return View(item) with { StackItemId = first.Id, Body = BodyOf(item) };
            })];
        }

        BattleItem? PileOf(BattleItem item) => piles.GetValueOrDefault(item.ItemType)?.Find(first => CanBeStacked(item, first));

        ReadOnlyDictionary<string, int> CostsOf(BattleItem item)
        {
            if (Section(item.Slot) is not { } from) return ReadOnlyDictionary<string, int>.Empty;
            var key = (from.Id, item.InventoryMoveCostPercent);
            if (costs.TryGetValue(key, out var known)) return known;
            var to = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var section in Rules.Battle.Equipment.Inventories)
                if (MoveToCost(item, from, section) is { } cost) to.Add(section.Id, cost);
            return costs[key] = to.AsReadOnly();
        }
    }

    /// <summary>The name that the inventory gives an item: an alien artifact's until all of its research is done.</summary>
    private string NameOf(BattleItem item, BattleResearchGate research) => IsResearched(item, research) ? item.Rule.Name : "STR_ALIEN_ARTIFACT";

    private bool IsResearched(BattleItem item, BattleResearchGate research) =>
        research.DebugMode || item.Rule.Requirements.All(requirement => research.IsResearched(Rules.Research.GetExternalId(requirement)));

    /// <summary>What <c>InventoryState::invMouseOver</c> adds to the item's name: of the ammunition that it needs, has and that is researched.</summary>
    private ReadOnlyCollection<string> AmmoNamesOf(BattleItem item, BattleResearchGate research)
    {
        if (!item.IsWeaponWithAmmo || !IsResearched(item, research)) return ReadOnlyCollection<string>.Empty;
        List<string>? names = null;
        for (var slot = 0; slot < item.AmmoSlots.Length; slot++)
            if (NeedsAmmoForSlot(item, slot) && item.AmmoSlots[slot] is { } id && _input.FindItem(id) is { } ammo && ammo.BattleRule.NameAsAmmo.Length != 0 && IsResearched(ammo, research))
                (names ??= []).Add(ammo.BattleRule.NameAsAmmo);
        return names?.AsReadOnly() ?? ReadOnlyCollection<string>.Empty;
    }

    /// <summary>The ammunition that <c>InventoryState::invMouseOver</c> and <c>think</c> show of the item, null where they show none.</summary>
    private ReadOnlyCollection<BattleInventoryAmmoView>? AmmoShownOf(BattleItem item)
    {
        var ownRounds = item.Rule.ClipSize > 0;
        if (!item.IsWeaponWithAmmo && (!ownRounds || item.Rule.BattleType == RuntimeBattleItem.AmmoBattleType) || !_input.HaveAnyAmmo(item)) return null;
        var shown = new List<BattleInventoryAmmoView>();
        for (var slot = 0; slot < item.AmmoSlots.Length; slot++)
            if ((NeedsAmmoForSlot(item, slot) || slot == 0 && ownRounds) && item.AmmoSlots[slot] is { } id && (id == item.Id ? item : _input.FindItem(id)) is { } ammo)
                shown.Add(new BattleInventoryAmmoView(ammo.Id, ammo.ItemType, BattleState.AmmoQuantityOf(ammo)));
        return shown.AsReadOnly();
    }

    /// <summary>The second half of <c>Inventory::isInSearchString</c>: the categories count only for an item whose own article exists and is open.</summary>
    private ReadOnlyCollection<string> SearchNamesOf(BattleItem item, BattleResearchGate research)
    {
        var battle = Rules.Battle;
        if (!battle.Articles.Contains(item.ItemType) || battle.ArticleResearch.TryGetValue(item.ItemType, out var article) && !article.IsOpen(research.IsResearched, research.DebugMode)) return ReadOnlyCollection<string>.Empty;
        var names = new List<string>(item.BattleRule.Categories);
        foreach (var slot in item.AmmoSlots)
            if (slot is { } id && id != item.Id && _input.FindItem(id) is { } ammo) names.AddRange(ammo.BattleRule.Categories);
        return names.AsReadOnly();
    }

    /// <summary>The body's state as <c>Inventory::drawItems</c> asks for it: of an unconscious unit whose marks no script turned off.</summary>
    private BattleInventoryBodyView? BodyOf(BattleItem item) =>
        item.CorpseUnitId is { } id && _input.UnitById(id) is { Status: BattleUnitStatus.Unconscious, DisableIndicators: false } unit
            ? new BattleInventoryBodyView(unit.Fire > 0, unit.FatalWoundCount, _input.HasNegativeHealthRegen(unit)) : null;
}
