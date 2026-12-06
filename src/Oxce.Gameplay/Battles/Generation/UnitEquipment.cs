using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles.Generation;

/// <summary>
/// Items units start a battle with: SavedBattleGame::initUnit (special built-in items, armor and unit built-in weapons,
/// weighted weapon sets, living weapons), createItemForUnit, createItemForTile and BattleUnit::addItem with its inventory
/// fitting. The reference's CreateUnit and CreateItem script hooks are tactical script bindings (Phase 7 branch 8).
/// </summary>
internal sealed class UnitEquipment
{
    /// <summary>RuleItem::AmmoSlotSelfUse.</summary>
    private const int SelfUse = -1;

    /// <summary>BattleUnit::SPEC_WEAPON_MAX.</summary>
    private const int SpecialWeaponMaximum = 4;

    private const string RightHand = "STR_RIGHT_HAND";
    private const string LeftHand = "STR_LEFT_HAND";

    private readonly BattleState _battle;
    private readonly RuntimeRuleCatalog _rules;
    private readonly RuntimeBattleEquipment _equipment;
    private readonly IRandomSource _random;

    public UnitEquipment(BattleState battle, RuntimeRuleCatalog rules, IRandomSource random)
    {
        _battle = battle;
        _rules = rules;
        _equipment = rules.Battle.Equipment;
        _random = random;
    }

    /// <summary>SavedBattleGame::initUnit for a unit just placed: its special built-in items, then its fixed items.</summary>
    public void InitUnit(BattleUnit unit, RuntimeBattleUnitRule? unitRule, string soldierType, int itemLevel = 0)
    {
        SetSpecialWeapon(unit, unitRule, soldierType);
        AddFixedItems(unit, Armor(unit.ArmorId).BuiltInWeapons);
        if (unitRule is not null) AddUnitRuleItems(unit, unitRule, itemLevel);
        // ModScript::CreateUnit on the armor, then ApplySoldierBonuses on each bonus of a soldier.
        _battle.Hooks.CreateUnit(_battle, unit);
        _battle.Hooks.ApplySoldierBonuses(_battle, unit);
    }

    /// <summary>initUnit's items of the unit's rules: its built-in weapon set of the item level, a weighted one, and a living weapon's.</summary>
    private void AddUnitRuleItems(BattleUnit unit, RuntimeBattleUnitRule unitRule, int itemLevel)
    {
        if (unitRule.BuiltInWeaponSets.Count != 0)
            AddFixedItems(unit, unitRule.BuiltInWeaponSets[Math.Min(itemLevel, unitRule.BuiltInWeaponSets.Count - 1)]);
        if (unitRule.WeightedBuiltInWeaponSets.Count != 0)
        {
            var weights = unitRule.WeightedBuiltInWeaponSets[Math.Min(itemLevel, unitRule.WeightedBuiltInWeaponSets.Count - 1)];
            var set = WorldAlienMissionGeneration.Choose(weights, _random);
            if (!_equipment.WeaponSets.TryGetValue(set, out var weapons))
                throw new MapGenerationException($"Unit {unit.UnitType} picks weapon set '{set}', which does not exist.");
            AddFixedItems(unit, weapons);
        }
        if (unitRule.LivingWeapon)
        {
            // The terrorist's weapon is its race without the "STR_" prefix and with the suffix _WEAPON.
            if (unitRule.Race.Length < 4) throw new MapGenerationException($"Living weapon unit {unit.UnitType} has a race shorter than four characters.");
            var weapon = unitRule.Race[4..] + "_WEAPON";
            if (_rules.Items.TryGet(weapon, out _) && CreateItemForUnit(weapon, unit) is { } item)
                unit.TurretType = item.BattleRule.TurretType;
        }
    }

    /// <summary>SavedBattleGame::createItemForUnit: a new item the unit takes, or null (its ID still used) when it fits nowhere.</summary>
    public BattleItem? CreateItemForUnit(string itemType, BattleUnit unit, bool fixedWeapon = false)
    {
        var item = NewItem(itemType);
        if (!AddItem(item, unit, allowSecondClip: false, allowAutoLoadout: fixedWeapon, allowUnloadedWeapons: fixedWeapon, allowInfinite: false, testMode: false))
        {
            // The C3 fallback can leave a deleted item in the unit's inventory, which the reference then reads freed.
            if (item.OwnerUnitId is not null)
                throw new MapGenerationException($"Item {itemType} was placed in an inventory section and then reported as not placed.");
            return null;
        }
        _battle.AddItem(item);
        _battle.Hooks.CreateItem(_battle, item, unit);
        return item;
    }

    /// <summary>
    /// SavedBattleGame::createItemForTile: the item on the ground of a tile and its <c>createItem</c> script. <paramref name="initialize"/> false leaves the script to the caller (a spawned item
    /// runs it with its owner, after the previous owner is set).
    /// </summary>
    public BattleItem CreateItemForTile(string itemType, BattlePosition? tile, bool initialize = true)
    {
        var item = _battle.AddItemOnTile(NewItem(itemType), tile);
        if (initialize) _battle.Hooks.CreateItem(_battle, item, null);
        return item;
    }

    /// <summary>The ammunition item RuleItem::getVehicleClipAmmo names for a vehicle weapon, or null.</summary>
    public string? VehicleClipAmmo(string vehicleItem)
    {
        var rule = ItemRule(vehicleItem);
        var slot = rule.VehicleFixedAmmoSlot;
        if (slot < 0) return null;
        if (slot >= rule.CompatibleAmmo.Count)
            throw new MapGenerationException($"Vehicle item {vehicleItem} names ammo slot {slot}, which it does not have.");
        return rule.CompatibleAmmo[slot].Count == 0 ? null : _rules.Items.GetExternalId(rule.CompatibleAmmo[slot][0]);
    }

    /// <summary>RuleItem::getVehicleClipSize: the vehicle weapon's clip size when both it and its clip have one, else the clip's.</summary>
    public int VehicleClipSize(string vehicleItem)
    {
        var weapon = ItemRule(vehicleItem).ClipSize;
        if (VehicleClipAmmo(vehicleItem) is not { } clip) return weapon;
        var ammo = ItemRule(clip).ClipSize;
        return ammo > 0 && weapon > 0 ? weapon : ammo;
    }

    public RuntimeBattleItem BattleItemRule(string itemType) => _rules.TryGetBattleItem(itemType, out var rule)
        ? rule : throw new MapGenerationException($"Item {itemType} does not exist.");

    /// <summary>The BattleItem constructor with the battle's next item ID (<see cref="BattleState.ConstructItem"/>).</summary>
    private BattleItem NewItem(string itemType) => BattleState.ConstructItem(_rules, _battle.TakeItemId(), itemType);

    /// <summary>
    /// BattleUnit::setSpecialWeapon for a new unit: the unit's melee weapon, the armor's special weapon, a hostile unit's
    /// psi weapon, the soldier type's special weapon and the armor's self-destruct item, without duplicates.
    /// </summary>
    private void SetSpecialWeapon(BattleUnit unit, RuntimeBattleUnitRule? unitRule, string soldierType)
    {
        var armor = Armor(unit.ArmorId);
        var next = 0;
        // Mod::getItem without the required flag: an unknown unit melee or psi weapon is no special weapon.
        if (unitRule is not null && _rules.Items.TryGet(unitRule.MeleeWeapon, out _)) AddSpecialWeapon(unit, unitRule.MeleeWeapon, ref next);
        AddSpecialWeapon(unit, armor.SpecialWeapon, ref next);
        if (unitRule is not null && unit.OriginalFaction == BattleFaction.Hostile && _rules.Items.TryGet(unitRule.PsiWeapon, out _))
            AddSpecialWeapon(unit, unitRule.PsiWeapon, ref next);
        if (soldierType.Length != 0 && _equipment.SoldierSpecialWeapons.TryGetValue(soldierType, out var soldierWeapon))
            AddSpecialWeapon(unit, soldierWeapon, ref next);
        AddSpecialWeapon(unit, armor.SelfDestructItem, ref next);
    }

    /// <summary>
    /// <c>removeSpecialWeapons</c> then <c>setSpecialWeapon(save, false)</c>, for a unit whose armor changed in the next stage: the old special built-in items leave the battle (with the ammunition
    /// loaded in them) and the armor's, the soldier type's and the others are made again with new item IDs.
    /// </summary>
    public void ReplaceSpecialWeapons(BattleUnit unit, RuntimeBattleUnitRule? unitRule, string soldierType)
    {
        _battle.RemoveSpecialWeapons(unit);
        SetSpecialWeapon(unit, unitRule, soldierType);
    }

    /// <summary>
    /// SavedBattleGame::load's units' second pass, BattleUnit::setSpecialWeapon with updateFromSave: a unit the save gave
    /// special built-in items gets only the armor's self-destruct item it lacks (for older saves), which takes the first
    /// slot (the reference's index starts at 0; the item there stays owned, out of the unit's slots); a unit without any
    /// gets them as a new unit does (older saves kept none).
    /// </summary>
    public void RestoreSpecialWeapons(BattleUnit unit, RuntimeBattleUnitRule? unitRule, string soldierType)
    {
        if (unit.SpecialWeaponIds.Count == 0)
        {
            SetSpecialWeapon(unit, unitRule, soldierType);
            return;
        }
        var first = 0;
        AddSpecialWeapon(unit, Armor(unit.ArmorId).SelfDestructItem, ref first);
    }

    // setSpecialWeapon's addItem: the item goes into slot `next` (SPEC_WEAPON_MAX slots), unless the unit lacks the psi
    // skill it needs or already has one of its type.
    private void AddSpecialWeapon(BattleUnit unit, string itemType, ref int next)
    {
        if (itemType.Length == 0 || next >= SpecialWeaponMaximum) return;
        var rule = ItemRule(itemType);
        if (unit.Stats.PsiSkill <= 0 && BattleItemRule(itemType).PsiRequired) return;
        if (rule.BattleType is RuntimeBattleItem.FirearmBattleType or RuntimeBattleItem.MeleeBattleType && rule.ClipSize == 0)
            throw new MapGenerationException($"Weapon {itemType} is used as a special built-in weapon on unit {unit.UnitType} but doesn't have it's own ammo - give it a clipSize!");
        if (unit.SpecialWeaponIds.Exists(id => _battle.FindItem(id)?.ItemType == itemType)) return;
        // SavedBattleGame::createItemForUnitSpecialBuiltin: owned, in no inventory section.
        var item = NewItem(itemType);
        item.OwnerUnitId = unit.Id;
        item.IsSpecialWeapon = true;
        _battle.AddItem(item);
        // initItem runs before the unit keeps the item as a special weapon.
        _battle.Hooks.CreateItem(_battle, item, unit);
        if (next < unit.SpecialWeaponIds.Count) unit.SpecialWeaponIds[next] = item.Id;
        else unit.SpecialWeaponIds.Add(item.Id);
        next++;
    }

    /// <summary>SavedBattleGame::addFixedItems: the listed items as fixed weapons, ammunition after the rest.</summary>
    private void AddFixedItems(BattleUnit unit, IReadOnlyList<string> items)
    {
        foreach (var itemType in items)
            if (ItemRule(itemType).BattleType != RuntimeBattleItem.AmmoBattleType) CreateItemForUnit(itemType, unit, fixedWeapon: true);
        foreach (var itemType in items)
            if (ItemRule(itemType).BattleType == RuntimeBattleItem.AmmoBattleType) CreateItemForUnit(itemType, unit, fixedWeapon: true);
    }

    /// <summary>
    /// BattleUnit::addItem. Test mode only keeps the section fitting from moving the item: as in the reference, a fixed
    /// weapon still takes its default slot and ammunition still loads into a hand weapon.
    /// </summary>
    public bool AddItem(BattleItem item, BattleUnit unit, bool allowSecondClip, bool allowAutoLoadout, bool allowUnloadedWeapons,
        bool allowInfinite, bool testMode)
    {
        var rightHand = Inventory(RightHand);
        var leftHand = Inventory(LeftHand);
        var placed = false;
        var rule = item.Rule;
        var battleRule = item.BattleRule;
        var armor = Armor(unit.ArmorId);
        var weight = 0;
        var player = unit.Faction == BattleFaction.Player;
        var standardPlayerUnit = player && armor.HasInventory;

        // Tanks and aliens don't care about weight or multiple items.
        if (standardPlayerUnit)
        {
            weight = CarriedWeight(unit, armor) + TotalWeight(item);
            if (rule.BattleType is not (RuntimeBattleItem.FirearmBattleType or RuntimeBattleItem.MeleeBattleType) && !allowInfinite)
            {
                var tally = 0;
                foreach (var carried in _battle.InventoryOf(unit))
                {
                    if (carried.ItemType != item.ItemType) continue;
                    if (!allowSecondClip || rule.BattleType != RuntimeBattleItem.AmmoBattleType || ++tally == 2) return false;
                }
            }
        }

        if (battleRule.Fixed)
        {
            // The default slot the rule names, or a hand.
            if (battleRule.DefaultInventorySlot.Length != 0)
            {
                var slot = Inventory(battleRule.DefaultInventorySlot);
                if (ItemAt(unit, slot, 0, 0) is null)
                {
                    MoveToOwner(item, unit);
                    item.Slot = slot.Id;
                    item.SlotX = battleRule.DefaultInventorySlotX;
                    item.SlotY = battleRule.DefaultInventorySlotY;
                    placed = true;
                }
            }
            if (!placed && (Fit(rightHand, item, unit, testMode) || Fit(leftHand, item, unit, testMode))) placed = true;
            if (placed)
            {
                item.XcomProperty = player;
                if (battleRule.TurretType > -1) unit.TurretType = battleRule.TurretType;
            }
            return placed;
        }

        // Only items the unit has the skill to use.
        if (unit.Stats.PsiSkill <= 0 && battleRule.PsiRequired) return false;
        if (battleRule.ManaRequired && player) return false;

        var keep = true;
        var ammoCase = rule.BattleType == RuntimeBattleItem.AmmoBattleType;
        if (rule.BattleType is RuntimeBattleItem.FirearmBattleType or RuntimeBattleItem.MeleeBattleType)
        {
            var loaded = HaveAnyAmmo(item) || !player || !armor.HasInventory || allowUnloadedWeapons;
            if (loaded && (unit.SoldierId is null || allowAutoLoadout))
            {
                // C1: the right hand, or the left for a unit that may hold two main weapons.
                if (Fit(rightHand, item, unit, testMode)) placed = true;
                if (!placed && (!player || armor.AllowTwoMainWeapons) && Fit(leftHand, item, unit, testMode)) placed = true;
            }
            // An unplaced weapon falls through to the ammunition case.
            ammoCase = !placed;
        }
        if (ammoCase)
        {
            // Aliens' and tanks' weapons get their ammo afterwards.
            var rightWeapon = HandWeapon(unit, RightHand);
            var leftWeapon = HandWeapon(unit, LeftHand);
            if (rightWeapon is not null && (rightWeapon.BattleRule.Fixed || !player || allowUnloadedWeapons) &&
                rightWeapon.IsWeaponWithAmmo && SetAmmoPreMission(rightWeapon, item))
                placed = true;
            else if (leftWeapon is not null && (leftWeapon.BattleRule.Fixed || !player || allowUnloadedWeapons) &&
                leftWeapon.IsWeaponWithAmmo && SetAmmoPreMission(leftWeapon, item))
                placed = true;
            else
            {
                // Don't take ammo for weapons we don't have.
                keep = !player;
                if (rightWeapon is not null && SlotForAmmo(rightWeapon, item.ItemType) != -1) keep = true;
                if (leftWeapon is not null && SlotForAmmo(leftWeapon, item.ItemType) != -1) keep = true;
            }
        }

        if (!placed && (rule.BattleType != RuntimeBattleItem.AmmoBattleType || keep))
        {
            if (rule.BattleType == RuntimeBattleItem.PsiAmpBattleType && unit.Faction == BattleFaction.Hostile)
            {
                // C2: hostiles hold a psi-amp.
                if (Fit(rightHand, item, unit, testMode) || Fit(leftHand, item, unit, testMode)) placed = true;
            }
            else if ((unit.SoldierId is null || allowAutoLoadout) && unit.Stats.Strength >= weight)
            {
                // D1: the item's default slot.
                if (standardPlayerUnit && battleRule.DefaultInventorySlot.Length != 0)
                {
                    var slot = Inventory(battleRule.DefaultInventorySlot);
                    if (slot.Type != RuntimeBattleInventory.Ground) placed = Fit(slot, item, unit, testMode);
                }
                // D2: the slot order of the item's first category that has one.
                if (!placed && standardPlayerUnit &&
                    battleRule.Categories.FirstOrDefault(_equipment.CategoryInventoryOrders.ContainsKey) is { } category)
                {
                    foreach (var name in _equipment.CategoryInventoryOrders[category])
                    {
                        var slot = Inventory(name);
                        if (slot.Type == RuntimeBattleInventory.Ground) continue;
                        placed = Fit(slot, item, unit, testMode);
                        if (placed) break;
                    }
                }
                if (!placed) placed = FitCheapest(item, unit, rightHand, leftHand, testMode);
                // C3: every slot section in list order; the item ends in the last that fits.
                if (!placed)
                    foreach (var slot in _equipment.Inventories)
                        if (slot.Type == RuntimeBattleInventory.Slot) placed = Fit(slot, item, unit, testMode);
            }
        }

        item.XcomProperty = player;
        return placed;
    }

    /// <summary>
    /// addItem's storage search: the non-hand section the item fits with the lowest move cost to the hand to optimize for
    /// (the left only when it alone is empty), ties broken by the cost to the other hand.
    /// </summary>
    private bool FitCheapest(BattleItem item, BattleUnit unit, RuntimeBattleInventory rightHand, RuntimeBattleInventory leftHand, bool testMode)
    {
        var bestPrimary = int.MaxValue;
        var bestSecondary = int.MaxValue;
        RuntimeBattleInventory? best = null;
        var optimizeForLeft = HandWeapon(unit, LeftHand) is null && HandWeapon(unit, RightHand) is not null;
        foreach (var slot in _equipment.Inventories)
        {
            if (slot.Type == RuntimeBattleInventory.Ground || slot.IsLeftHand || slot.IsRightHand) continue;
            if (!Fit(slot, item, unit, test: true)) continue;
            var costRight = Cost(slot, rightHand);
            var costLeft = Cost(slot, leftHand);
            var primary = optimizeForLeft ? costLeft : costRight;
            var secondary = optimizeForLeft ? costRight : costLeft;
            if (primary < bestPrimary || primary == bestPrimary && secondary < bestSecondary)
            {
                bestPrimary = primary;
                bestSecondary = secondary;
                best = slot;
            }
        }
        return best is { Type: RuntimeBattleInventory.Slot } && Fit(best, item, unit, testMode);
    }

    /// <summary>RuleInventory::getCost.</summary>
    private static int Cost(RuntimeBattleInventory from, RuntimeBattleInventory to)
    {
        if (ReferenceEquals(from, to)) return 0;
        return from.Costs.TryGetValue(to.Id, out var cost)
            ? cost : throw new MapGenerationException($"Inventory {from.Id} has no move cost to {to.Id}.");
    }

    /// <summary>BattleUnit::fitItemToInventory.</summary>
    private bool Fit(RuntimeBattleInventory slot, BattleItem item, BattleUnit unit, bool test = false)
    {
        var battleRule = item.BattleRule;
        // RuleItem::canBePlacedIntoInventorySection.
        if (battleRule.SupportedInventorySections.Count != 0 && slot.Type != RuntimeBattleInventory.Ground &&
            !battleRule.SupportedInventorySections.Contains(slot.Id))
            return false;
        if (slot.Type == RuntimeBattleInventory.Hand)
        {
            if (Overlaps(unit, item, slot, 0, 0)) return false;
            if (!test)
            {
                MoveToOwner(item, unit);
                item.Slot = slot.Id;
            }
            return true;
        }
        if (slot.Type != RuntimeBattleInventory.Slot) return false;
        foreach (var position in slot.Slots)
        {
            if (Overlaps(unit, item, slot, position.X, position.Y) || !FitsInSlot(slot, battleRule, position.X, position.Y)) continue;
            if (!test)
            {
                MoveToOwner(item, unit);
                item.Slot = slot.Id;
                item.SlotX = position.X;
                item.SlotY = position.Y;
            }
            return true;
        }
        return false;
    }

    /// <summary>
    /// <c>BattleUnit::fitItemToInventory</c> for a battle's pick-up: the item joins the end of the unit's inventory in the section when it fits
    /// (an item the unit already carries keeps its place in the order).
    /// </summary>
    public bool FitItemToInventory(BattleUnit unit, string slotId, BattleItem item)
    {
        var owned = item.OwnerUnitId == unit.Id;
        if (!Fit(Inventory(slotId), item, unit)) return false;
        if (!owned) item.ArrivalOrder = _battle.NextArrival();
        return true;
    }

    /// <summary>RuleInventory::fitItemInSlot for a slot section: every cell the item covers is one of the section's.</summary>
    private static bool FitsInSlot(RuntimeBattleInventory slot, RuntimeBattleItem rule, int x, int y)
    {
        var total = rule.InventoryWidth * rule.InventoryHeight;
        var found = 0;
        foreach (var cell in slot.Slots)
        {
            if (found >= total) break;
            if (cell.X >= x && cell.X < x + rule.InventoryWidth && cell.Y >= y && cell.Y < y + rule.InventoryHeight) found++;
        }
        return found == total;
    }

    /// <summary>Inventory::overlapItems for a section that is not the ground.</summary>
    private bool Overlaps(BattleUnit unit, BattleItem item, RuntimeBattleInventory slot, int x, int y)
    {
        var rule = item.BattleRule;
        foreach (var carried in _battle.InventoryOf(unit))
        {
            if (carried.Id == item.Id || carried.Slot != slot.Id) continue;
            if (slot.Type == RuntimeBattleInventory.Hand) return true;
            var carriedRule = carried.BattleRule;
            if (!(x >= carried.SlotX + carriedRule.InventoryWidth || x + rule.InventoryWidth <= carried.SlotX ||
                y >= carried.SlotY + carriedRule.InventoryHeight || y + rule.InventoryHeight <= carried.SlotY))
                return true;
        }
        return false;
    }

    /// <summary>BattleItem::moveToOwner: the item leaves its tile and goes to the unit (or to no owner).</summary>
    public static void MoveToOwner(BattleItem item, BattleUnit? unit) => BattleState.MoveToOwner(item, unit?.Id);

    /// <summary>BattleUnit::hasInventory.</summary>
    public bool HasInventory(BattleUnit unit) => Armor(unit.ArmorId).HasInventory;

    public BattleItem? ItemAt(BattleUnit unit, string slot, int x, int y) => ItemAt(unit, Inventory(slot), x, y);

    /// <summary>BattleUnit::getItem(slot, x, y): the carried item covering a cell of a section.</summary>
    private BattleItem? ItemAt(BattleUnit unit, RuntimeBattleInventory slot, int x, int y)
    {
        foreach (var carried in _battle.InventoryOf(unit))
        {
            if (carried.Slot != slot.Id) continue;
            if (slot.Type == RuntimeBattleInventory.Hand) return carried;
            var rule = carried.BattleRule;
            if (x >= carried.SlotX && x < carried.SlotX + rule.InventoryWidth && y >= carried.SlotY && y < carried.SlotY + rule.InventoryHeight)
                return carried;
        }
        return null;
    }

    /// <summary>BattleUnit::getRightHandWeapon and getLeftHandWeapon.</summary>
    private BattleItem? HandWeapon(BattleUnit unit, string hand) => _battle.InventoryOf(unit).FirstOrDefault(item => item.Slot == hand);

    /// <summary>BattleItem::setAmmoPreMission: loads the ammo into its slot when the slot is empty.</summary>
    public bool SetAmmoPreMission(BattleItem weapon, BattleItem ammo)
    {
        var slot = SlotForAmmo(weapon, ammo.ItemType);
        if (slot < 0 || weapon.AmmoSlots[slot] is not null) return false;
        // BattleItem::setAmmoForSlot: the ammo leaves its owner and section.
        if (weapon.IsWeaponWithAmmo && weapon.AmmoSlots[slot] != weapon.Id)
        {
            weapon.AmmoSlots[slot] = ammo.Id;
            MoveToOwner(ammo, null);
            ammo.Slot = "";
            ammo.IsAmmo = true;
        }
        return true;
    }

    /// <summary>RuleItem::getSlotForAmmo: the first slot whose compatible ammo lists the item, or -1.</summary>
    public int SlotForAmmo(BattleItem weapon, string ammoType) => SlotForAmmo(_rules, weapon.Rule, ammoType);

    /// <inheritdoc cref="SlotForAmmo(BattleItem, string)"/>
    internal static int SlotForAmmo(RuntimeRuleCatalog rules, RuntimeItemRule weapon, string ammoType)
    {
        var compatible = weapon.CompatibleAmmo;
        for (var slot = 0; slot < Math.Min(compatible.Count, BattleItem.AmmoSlotCount); slot++)
            foreach (var handle in compatible[slot])
                if (rules.Items.GetExternalId(handle) == ammoType) return slot;
        return -1;
    }

    /// <summary>
    /// The item level of an alien or civilian: <c>Mod::getAlienItemLevels().at(alien item level).at(RNG::generate(0, 9))</c>,
    /// where the reference throws for a missing month or a short row.
    /// </summary>
    public int DrawItemLevel(int? monthRow = null)
    {
        var levels = _rules.Campaign.AlienItemLevels;
        var month = monthRow ?? _battle.AlienItemLevel;
        if (month < 0 || month >= levels.Count || levels[month].Count < 10)
            throw new MapGenerationException($"The mod has no ten alien item levels for month {month}.");
        return levels[month][_random.NextInclusive(0, 9)];
    }

    /// <summary>BattleItem::haveAnyAmmo: loaded (an empty clip counts) for its aimed, auto or snap shot, or its hit for melee.</summary>
    public bool HaveAnyAmmo(BattleItem item)
    {
        if (!item.IsWeaponWithAmmo) return true;
        return item.Rule.BattleType == RuntimeBattleItem.MeleeBattleType
            ? AmmoForAction(item, BattleState.MeleeActionIndex) is not null
            : AmmoForAction(item, BattleState.AimedActionIndex) is not null || AmmoForAction(item, BattleState.AutoActionIndex) is not null || AmmoForAction(item, BattleState.SnapActionIndex) is not null;
    }

    /// <summary>BattleItem::haveAllAmmo: every ammo slot holds something (the weapon itself for a slot that takes none).</summary>
    public static bool HaveAllAmmo(BattleItem item) => item.AmmoSlots.All(static slot => slot is not null);

    /// <summary>BattleItem::getAmmoForAction (const): the item feeding an action, null when unloaded or spent.</summary>
    private BattleItem? AmmoForAction(BattleItem item, int action)
    {
        var slot = item.BattleRule.ActionAmmoSlots[action];
        if (slot == SelfUse) return item;
        if (slot < 0 || slot >= BattleItem.AmmoSlotCount)
            throw new MapGenerationException($"Item {item.ItemType} names ammo slot {slot}.");
        if (item.AmmoSlots[slot] is not { } id) return null;
        var ammo = id == item.Id ? item : Find(id);
        // getAmmoQuantity: an item with no clip size (-1) never runs dry.
        return ammo.Rule.ClipSize != -1 && ammo.AmmoQuantity == 0 && !ammo.BattleRule.AmmoRechargeable ? null : ammo;
    }

    /// <summary>BattleItem::getTotalWeight: the item and the ammo loaded in it.</summary>
    public int TotalWeight(BattleItem item)
    {
        var weight = item.Rule.Weight;
        foreach (var slot in item.AmmoSlots)
            if (slot is { } id && id != item.Id) weight += Find(id).Rule.Weight;
        return weight;
    }

    /// <summary>BattleUnit::getCarriedWeight.</summary>
    public int CarriedWeight(BattleUnit unit) => CarriedWeight(unit, Armor(unit.ArmorId));

    private int CarriedWeight(BattleUnit unit, RuntimeBattleArmor armor) =>
        Math.Max(0, armor.Weight + _battle.InventoryOf(unit).Sum(TotalWeight));

    private BattleItem Find(int id) => _battle.Items.First(item => item.Id == id);

    public RuntimeItemRule ItemRule(string itemType) => _rules.Items.TryGet(itemType, out var handle)
        ? _rules.Items[handle].Value : throw new MapGenerationException($"Item {itemType} does not exist.");

    private RuntimeBattleArmor Armor(string armorId) => _rules.TryGetBattleArmor(armorId, out var armor)
        ? armor : throw new MapGenerationException($"Armor {armorId} does not exist.");

    /// <summary>Mod::getInventory with the required flag (it throws in the reference too: the AI's pick-up reaches it for the belt and the backpack, which a mod must define).</summary>
    private RuntimeBattleInventory Inventory(string id) => _equipment.Inventories.FirstOrDefault(inventory => inventory.Id == id)
        ?? throw new MapGenerationException($"Inventory {id} does not exist.");
}
