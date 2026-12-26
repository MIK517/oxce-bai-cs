using System.Collections.Immutable;
using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>The battle's inventory component (<see cref="BattleInventory"/>), what the battle gives it and takes from it, and the order of the items that a unit carries or that lie on a tile.</summary>
internal sealed partial class BattleState : IBattleInventoryInput, IBattleInventoryOutput
{
    /// <summary>The inventory's rules: the moves, the ammunition, the layout and the close.</summary>
    internal BattleInventory Inventory { get; }

    private long _arrivalSequence;

    /// <summary>The next arrival number: Tile::addItem and BattleUnit::getInventory().push_back append.</summary>
    internal long NextArrival() => ++_arrivalSequence;

    /// <summary>
    /// Tile::addItem: the item lies on the tile after the others; one that carries a unit swaps places with the first when the tile
    /// holds others (the floor drawing optimisation). The tile's items are renumbered in their new order.
    /// </summary>
    internal void AddToTile(BattleItem item, BattlePosition tile)
    {
        var list = ItemsOnTile(tile).Where(other => other.Id != item.Id).ToList();
        item.Tile = tile;
        list.Add(item);
        if (item.CorpseUnitId is not null && list.Count > 1) (list[0], list[^1]) = (list[^1], list[0]);
        foreach (var member in list) member.ArrivalOrder = NextArrival();
    }

    /// <summary>BattleUnit::getInventory in the reference's order: the items in sections, by arrival (creation order until moved).</summary>
    internal ImmutableArray<BattleItem> OrderedInventoryOf(BattleUnit unit) => Inventories(unit).Arrived;

    /// <summary>Tile::getInventory in the reference's order: the items lying on the tile.</summary>
    internal IEnumerable<BattleItem> ItemsOnTile(BattlePosition tile) =>
        _items.Where(item => item.Tile == tile && item.Slot == GroundSlot).OrderBy(static item => item.ArrivalOrder);

    /// <summary>BattleUnit::getTile: the craft inventory tile before the first turn (<see cref="BattleUnit.InventoryTile"/>), else the unit's own.</summary>
    internal static BattlePosition? TileOf(BattleUnit unit) => unit.InventoryTile ?? unit.Position;

    RuntimeRuleCatalog? IBattleInventoryInput.Rules => Rules;
    BattleUnit? IBattleInventoryInput.UnitById(int id) => UnitById(id);
    BattleItem? IBattleInventoryInput.ItemById(int id) => ItemById(id);
    BattleItem? IBattleInventoryInput.FindItem(int id) => FindItem(id);
    ImmutableArray<BattleItem> IBattleInventoryInput.OrderedInventoryOf(BattleUnit unit) => OrderedInventoryOf(unit);
    IEnumerable<BattleItem> IBattleInventoryInput.ItemsOnTile(BattlePosition tile) => ItemsOnTile(tile);
    int IBattleInventoryInput.TotalWeight(BattleItem item) => TotalWeight(item);
    bool IBattleInventoryInput.HasNegativeHealthRegen(BattleUnit unit) => HasNegativeHealthRegen(unit);
    bool IBattleInventoryInput.HaveAnyAmmo(BattleItem item) => HaveAnyAmmo(item);

    /// <summary>The unit's inventory as the viewer sees it, with what the content's scripts read of its items.</summary>
    internal BattleInventoryView? InventoryView(BattleResearchGate research, BattleViewer viewer, int unitId) =>
        Inventory.ViewOf(research, viewer, unitId) is { } view ? view with { ItemScripts = ScriptValuesOf(viewer.Faction, view.Carried.Concat(view.Ground).Select(static item => item.ItemId)) } : null;

    long IBattleInventoryOutput.NextArrival() => NextArrival();
    void IBattleInventoryOutput.AddToTile(BattleItem item, BattlePosition tile) => AddToTile(item, tile);
    void IBattleInventoryOutput.SetDangerZone(BattlePosition tile, BattleItem grenade, BattleUnit dropper) =>
        SetDangerZone(tile, ExplosionRadius(grenade, new BattleAttack(BattleActionType.Throw, dropper, grenade, grenade)), dropper);
    void IBattleInventoryOutput.DropInventory(BattlePosition tile, BattleUnit unit) => ItemDropInventory(tile, unit, deleteFixedItems: false, unprimeItems: true);

    void IBattleInventoryOutput.AutoEquip(BattleUnit unit, IReadOnlyList<BattleItem> items)
    {
        var preprime = (CampaignLink?.Campaign?.Options ?? new CampaignOptions()).PreprimeGrenades;
        // The items join the end of the unit's inventory in the order it takes them.
        foreach (var item in AutomaticEquipment.Equip(this, AiEquipment, RequiredRules, [unit], items, GlobalShade, allowAutoLoadout: true, preprime))
            if (item.OwnerUnitId == unit.Id) item.ArrivalOrder = NextArrival();
    }

    void IBattleInventoryOutput.ApplyGravity(BattlePosition? tile) => ApplyGravity(tile);
    void IBattleInventoryOutput.MarkChanged() => MarkChanged();
}
