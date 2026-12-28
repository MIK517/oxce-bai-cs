using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles.Generation;

/// <summary>
/// The end of BattlescapeGenerator::deployXCOM: the craft's cargo on the craft inventory tile goes to the soldiers by
/// their equipment layouts (placeItemByLayout, reloadFixedWeaponsByLayout), ground weapons load (loadWeapons), extra
/// ammunition follows the layouts, and soldiers without a layout take the rest (<see cref="AutomaticEquipment"/>).
/// </summary>
internal sealed class XcomCargo
{
    /// <summary>BattleFuseType BFT_NONE.</summary>
    private const int NoFuse = -3;

    private readonly BattleState _battle;
    private readonly UnitEquipment _equipment;
    private readonly RuntimeRuleCatalog _rules;
    private readonly CampaignOptions _options;
    private readonly IReadOnlyDictionary<int, IReadOnlyList<SoldierLayoutItem>> _layouts;
    private readonly int _worldShade;

    private XcomCargo(BattleState battle, UnitEquipment equipment, RuntimeRuleCatalog rules, CampaignOptions options,
        IReadOnlyDictionary<int, IReadOnlyList<SoldierLayoutItem>> layouts, int worldShade)
    {
        _battle = battle;
        _equipment = equipment;
        _rules = rules;
        _options = options;
        _layouts = layouts;
        _worldShade = worldShade;
    }

    public static void Distribute(BattleState battle, UnitEquipment equipment, RuntimeRuleCatalog rules, CampaignOptions options,
        IReadOnlyDictionary<int, IReadOnlyList<SoldierLayoutItem>> layouts, int worldShade) =>
        new XcomCargo(battle, equipment, rules, options, layouts, worldShade).Run();

    private void Run()
    {
        // Units were placed, so the craft inventory tile exists.
        var tile = _battle.CraftInventoryTile ?? throw new MapGenerationException("The X-COM units have no craft inventory tile.");
        var items = TileItems(tile);
        foreach (var item in items)
        {
            item.XcomProperty = true;
            // Don't let the soldiers take extra ammo yet.
            if (Type(item) == RuntimeBattleItem.AmmoBattleType && !_options.AlternateCraftEquipmentManagement) continue;
            PlaceItemByLayout(item, items);
        }
        ReloadFixedWeaponsByLayout(tile);
        // Ammo loads in a predictable and moddable order (std::sort leaves equal load orders unspecified; the port keeps
        // the tile's order for them).
        LoadWeapons([.. TileItems(tile).OrderBy(item => item.BattleRule.LoadOrder)]);
        items = TileItems(tile);
        foreach (var item in items)
            if (Type(item) == RuntimeBattleItem.AmmoBattleType) PlaceItemByLayout(item, items);
        AutomaticEquipment.Equip(_battle, _equipment, _rules, [.. _battle.Units.Where(unit => Layout(unit).Count == 0)], TileItems(tile), _worldShade, !_options.DisableAutoEquip, _options.PreprimeGrenades);
    }

    /// <summary>Tile::getInventory: the items on the tile, in the order they arrived (creation order here).</summary>
    private List<BattleItem> TileItems(BattlePosition tile) => [.. _battle.Items.Where(item => item.Tile == tile)];

    private static bool OnGround(BattleItem item) => item.Slot == BattleState.GroundSlot;

    private static int Type(BattleItem item) => item.Rule.BattleType;

    private IReadOnlyList<SoldierLayoutItem> Layout(BattleUnit unit) =>
        unit.SoldierId is { } id && _layouts.TryGetValue(id, out var layout) ? layout : [];

    /// <summary>BattlescapeGenerator::placeItemByLayout: the first soldier whose free layout slot wants the item takes it.</summary>
    private bool PlaceItemByLayout(BattleItem item, List<BattleItem> items)
    {
        if (!OnGround(item)) return false;
        var rule = item.BattleRule;
        foreach (var unit in _battle.Units)
        {
            foreach (var entry in Layout(unit))
            {
                // Fixed items are handled elsewhere.
                if (entry.Fixed || entry.ItemType != item.ItemType) continue;
                // Every cell the item covers must be free, not just its top left.
                var overlaps = false;
                for (var x = 0; x < rule.InventoryWidth && !overlaps; x++)
                    for (var y = 0; y < rule.InventoryHeight && !overlaps; y++)
                        overlaps = _equipment.ItemAt(unit, entry.Slot, x + entry.SlotX, y + entry.SlotY) is not null;
                if (overlaps) continue;
                var toLoad = LoadLayoutAmmo(item, entry, items, allowRemovalWhileIterating: true);
                // Only a weapon loaded with its layout ammo (if any) goes onto the soldier.
                if (toLoad == 0 || _equipment.HaveAnyAmmo(item))
                {
                    UnitEquipment.MoveToOwner(item, unit);
                    item.Slot = entry.Slot;
                    item.SlotX = entry.SlotX;
                    item.SlotY = entry.SlotY;
                    if (_options.IncludePrimeStateInSavedLayout && rule.FuseType != NoFuse) item.SetFuseTimer(entry.FuseTimer, rule);
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    /// Loads a layout entry's ammunition from the ground items into the weapon; returns how many slots stay unloaded.
    /// An ammo item matching a layout slot is tried once, whether or not it loads.
    /// </summary>
    private int LoadLayoutAmmo(BattleItem weapon, SoldierLayoutItem entry, List<BattleItem> items, bool allowRemovalWhileIterating)
    {
        var toLoad = entry.AmmoItems.Count(static ammo => ammo.Length != 0);
        if (toLoad == 0) return 0;
        foreach (var ammo in items)
        {
            if (!OnGround(ammo)) continue;
            var loaded = false;
            for (var slot = 0; slot < entry.AmmoItems.Count; slot++)
            {
                if (ammo.ItemType != entry.AmmoItems[slot]) continue;
                if (_equipment.SetAmmoPreMission(weapon, ammo))
                {
                    toLoad--;
                    loaded = true;
                }
                break;
            }
            if (toLoad == 0) break;
            // reloadFixedWeaponsByLayout walks the live tile inventory, which loading erases from; the reference then
            // reads past the shrunken vector.
            if (loaded && !allowRemovalWhileIterating)
                throw new MapGenerationException($"Fixed weapon {weapon.ItemType} loads several layout ammo items from the craft inventory tile.");
        }
        return toLoad;
    }

    /// <summary>BattlescapeGenerator::reloadFixedWeaponsByLayout: soldiers' fixed weapons take their layout ammo.</summary>
    private void ReloadFixedWeaponsByLayout(BattlePosition tile)
    {
        foreach (var unit in _battle.Units)
        {
            foreach (var entry in Layout(unit))
            {
                if (!entry.Fixed) continue;
                var weapon = _battle.InventoryOf(unit).FirstOrDefault(item => item.Slot == entry.Slot && item.SlotX == entry.SlotX &&
                    item.SlotY == entry.SlotY && item.ItemType == entry.ItemType);
                if (weapon is null) continue;
                LoadLayoutAmmo(weapon, entry, TileItems(tile), allowRemovalWhileIterating: false);
            }
        }
    }

    /// <summary>BattlescapeGenerator::loadWeapons: each unfixed weapon still lacking ammo loads from the ground items.</summary>
    private void LoadWeapons(List<BattleItem> items)
    {
        foreach (var weapon in items)
        {
            if (!weapon.IsWeaponWithAmmo || UnitEquipment.HaveAllAmmo(weapon) || weapon.BattleRule.Fixed) continue;
            foreach (var ammo in items)
                if (OnGround(ammo) && _equipment.SetAmmoPreMission(weapon, ammo) && UnitEquipment.HaveAllAmmo(weapon)) break;
        }
    }
}
