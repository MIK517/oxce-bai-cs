using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>The way <c>takeItemFromGround</c> ends: success, else why not (the reference's 0 to 3).</summary>
internal enum BattleTake
{
    Success,
    NotEnoughTimeUnits,
    NotEnoughSpace,
    CouldNotFit,
}

/// <summary>
/// The AI's pick-up (Phase 7 branch 6 S16 part 2): <c>BattlescapeGame::findItem</c>, <c>surveyItems</c>, <c>worthTaking</c>, <c>takeItemFromGround</c> and <c>takeItem</c>, with
/// <c>AIModule::getItemPickUpScore</c>, <c>tuCostToReachPosition</c> and <c>hasTileSight</c> (and the tile sight cache they use) as the pick-up needs them.
/// </summary>
internal sealed partial class BattleState
{
    private const string BeltSlot = "STR_BELT";
    private const string BackPackSlot = "STR_BACK_PACK";

    /// <summary><c>TileEngine::_visibilityCache</c>: the AI's tile sight between two tiles, not saved; reset when a door opens or closes and when terrain changes.</summary>
    private readonly Dictionary<long, bool> _visibilityCache = [];

    /// <summary>The trajectory of the tile line <see cref="HasTileSight"/> walks, kept to avoid one list per call.</summary>
    private readonly List<BattlePosition> _tileSightLine = [];

    private readonly List<BattleItem> _pickUpCandidates = [];
    private readonly List<float> _pickUpScores = [];
    private UnitEquipment? _pickUpEquipment;

    /// <summary><c>TileEngine::resetVisibilityCache</c>.</summary>
    internal void ResetVisibilityCache() => _visibilityCache.Clear();

    /// <summary><c>BattleItem::canBeUsedInCurrentEnvironment</c>: water-only items need depth, land-only items need none.</summary>
    internal bool CanBeUsedInCurrentEnvironment(BattleItem item) =>
        Depth == 0 ? !item.Rule.WaterOnly : !item.BattleRule.Combat.LandOnly;

    /// <summary>
    /// <c>AIModule::hasTileSight</c>: whether a tile line from one tile to another is not stopped (an object that blocks less than ten light does not stop it), the
    /// ends raised a level when the unit's height reaches over the terrain; the result and that of each tile on the line are kept until the cache is reset.
    /// </summary>
    internal bool HasTileSight(BattleUnit unit, BattlePosition start, BattlePosition to)
    {
        if (start == to) return true;
        if (!Contains(start) || !Contains(to)) return false;
        var key = (long)Map.TileIndex(start) * Map.TileCount + Map.TileIndex(to);
        if (_visibilityCache.TryGetValue(key, out var known)) return known;
        var height = unit.HeightOf(RequiredRules);
        if (-Map.TerrainLevel(Map.TileIndex(start)) + height - 24 > 0) start = start with { Z = start.Z + 1 };
        if (-Map.TerrainLevel(Map.TileIndex(to)) + height - 24 > 0) to = to with { Z = to.Z + 1 };
        // A raised end above the top level reads past the reference's visibility array: no tile sight (ADR 0042).
        if (!Contains(start) || !Contains(to)) return false;
        _tileSightLine.Clear();
        var result = Sight().CalculateLineTile(start, to, _tileSightLine, 10) <= 0;
        var target = Map.TileIndex(to);
        _visibilityCache.TryAdd((long)Map.TileIndex(start) * Map.TileCount + target, result);
        if (result)
            foreach (var position in _tileSightLine) _visibilityCache.TryAdd((long)Map.TileIndex(position) * Map.TileCount + target, true);
        return result;
    }

    /// <summary>
    /// <c>AIModule::tuCostToReachPosition</c>: the time units (or energy) to the node at the position, or to the nearest node (within 3 tiles, on its level, in tile sight of
    /// it; a node on a floorless tile only for a flyer, and only when the position has none) when the position has no node of its own; 10000 for none.
    /// </summary>
    internal int TuCostToReachPosition(BattleUnit unit, BattlePosition position, IReadOnlyList<BattleReachableNode> nodes, BattleUnit? actor = null,
        bool forceExactPosition = false, bool energyInsteadOfTu = false)
    {
        var closest = 3f;
        var cost = 10000;
        if (!Contains(position)) return cost;
        var positionTile = Map.TileIndex(position);
        actor ??= unit;
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (position == node.Position) return node.Cost.Time;
            if (forceExactPosition || position.Z != node.Position.Z) continue;
            // Tile::hasNoFloor() is called without a save here: the tile's own floor only, not the form that reads the tile below.
            if (!Map.HasNoFloorOnly(positionTile) && Map.HasNoFloorOnly(Map.TileIndex(node.Position)) && actor.MovementType != MovementTypeFly) continue;
            int dx = position.X - node.Position.X, dy = position.Y - node.Position.Y, dz = position.Z - node.Position.Z;
            var distance = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
            if (distance < closest && HasTileSight(unit, node.Position, position))
            {
                closest = distance;
                cost = energyInsteadOfTu ? node.Cost.Energy : node.Cost.Time;
            }
        }
        return cost;
    }

    /// <summary>
    /// <c>AIModule::getItemPickUpScore</c>: a classic unit takes the item's attraction; a brutal one scores the weapons and ammunition it can use by their sell cost, scaled by
    /// how far the weight would take it over what its strength carries (0 for an item of no use to it).
    /// </summary>
    internal float AiItemPickUpScore(BattleUnit unit, BattleItem item)
    {
        if (!UsesBrutalAi(unit)) return item.BattleRule.Combat.Attraction;
        if (!CanUseWeapon(ResearchGate, item, unit, false, BattleActionType.SnapShot).Usable) return 0;
        var valid = false;
        var type = item.Rule.BattleType;
        if (HaveAnyAmmo(item) || item == MainHandWeapon(unit, true, false))
            valid = type is RuntimeBattleItem.FirearmBattleType or RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.MeleeBattleType;
        if (type == RuntimeBattleItem.AmmoBattleType)
        {
            foreach (var carried in InventoryOf(unit))
                if (carried.Rule.BattleType == RuntimeBattleItem.FirearmBattleType && UnitEquipment.SlotForAmmo(RequiredRules, carried.Rule, item.ItemType) != -1) valid = true;
        }
        if (!valid) return 0;
        float score = item.Rule.CostSell;
        var mainHandWeight = MainHandWeapon(unit) is { } main ? main.Rule.Weight : 0;
        _pickUpEquipment ??= new UnitEquipment(this, RequiredRules, Seedless);
        var encumbrance = unit.Stats.Strength / (float)(_pickUpEquipment.CarriedWeight(unit) - mainHandWeight + item.Rule.Weight);
        if (encumbrance < 1) score *= encumbrance;
        return score;
    }

    private BattlePathfinder? _aiPathfinder;

    /// <summary>
    /// The one pathfinder of the AI's searches, as the reference's <c>_save->getPathfinding()</c> (a node per tile, made once for the battle and again when its options change). A search
    /// that measures routes (<see cref="BattlePathfinder.Plan(BattleUnit, BattlePosition, BattleActionMove, int)"/>) and one that lists the reachable tiles finish with it before the next starts;
    /// <see cref="AiWalk"/> keeps its own, because its path outlives the doors, sights and reactions of the steps.
    /// </summary>
    internal BattlePathfinder AiPathfinder => _aiPathfinder ??= new BattlePathfinder(this, RequiredRules);

    /// <summary>
    /// <c>BattlescapeGame::findItem</c>: a unit that is not a terrorist (or one that picks up weapons actively) looks for the best item it can reach and, when it is worth taking,
    /// takes it if it stands on it (dropping a weapon it cannot use for one that has ammunition) or turns the action into a walk to it. True when an item was picked up.
    /// <paramref name="walkToItem"/> is whether the action became a walk to an item.
    /// </summary>
    internal bool FindItem(BattleUnit unit, BattleAiAction action, bool pickUpWeaponsMoreActively, out bool walkToItem)
    {
        walkToItem = false;
        // Terrorists don't have hands.
        if (unit.UnitRule?.Rank == "STR_LIVE_TERRORIST" && !pickUpWeaponsMoreActively) return false;
        var nodes = AiPathfinder.FindReachableNodes(unit, new BattleActionCost(), true).Nodes;
        var target = SurveyItems(unit, pickUpWeaponsMoreActively, nodes);
        if (target is null || !WorthTaking(unit, target, pickUpWeaponsMoreActively)) return false;
        var targetTile = target.Tile!.Value;
        if (targetTile == unit.RequiredPosition)
        {
            // An item with ammunition for a unit whose weapon has none: it drops its own before picking the other up.
            var mainHand = MainHandWeapon(unit, true, false);
            if (HaveAnyAmmo(target) && mainHand is not null || mainHand is not null && !CanBeUsedInCurrentEnvironment(mainHand))
            {
                if (unit.TimeUnits >= 2)
                {
                    ItemDrop(unit.RequiredPosition, mainHand!, updateLight: true);
                    var drop = new BattleActionCost(unit) { Time = 2 };
                    SpendActionCost(drop);
                }
            }
            if (TakeItemFromGround(unit, target) == BattleTake.Success)
            {
                // Since we overrule what the AI wanted, we must allow more turns.
                unit.Ai!.WantToEndTurn = false;
                // If it isn't loaded or it is ammo, try to load our weapon.
                if (!HaveAnyAmmo(target)) ReloadAmmo(unit, false);
                // In the stock rules only a flare glows and takeItem has no place for one, so the branch cannot run there (it can only for a mod's glowing item of a kind takeItem takes); it is ported as the reference has it and has no test of its own.
                if (GlowRange(target) is not null)
                {
                    CalculateLighting(BattleLightLayer.Items, unit.RequiredPosition);
                    Sight().CalculateFov(unit.RequiredPosition, VisibilityUpdateRange(target), updateTiles: false);
                }
                return true;
            }
        }
        else if (UnitOnTile(Map.TileIndex(targetTile)) is not { IsOut: false })
        {
            // If we're not standing on it, we should try to get to it.
            action.Target = targetTile;
            action.Type = BattleActionType.Walk;
            walkToItem = true;
            unit.Ai!.WantToEndTurn = false;
            if (pickUpWeaponsMoreActively)
            {
                // Don't end the turn after walking 1-2 tiles: pick up a weapon and shoot.
                action.FinalAction = false;
                action.Desperate = false;
                unit.IsHiding = false;
            }
        }
        return false;
    }

    /// <summary>
    /// <c>BattlescapeGame::surveyItems</c>: among the items lying on the ground that the unit wants (dropped on an alien turn unless it picks up actively, on a tile not marked
    /// dangerous, free of other units), the one with the best score over the time units to reach it; a tile nothing can enter is marked dangerous.
    /// </summary>
    private BattleItem? SurveyItems(BattleUnit unit, bool pickUpWeaponsMoreActively, IReadOnlyList<BattleReachableNode> nodes)
    {
        _pickUpCandidates.Clear();
        _pickUpScores.Clear();
        foreach (var item in _items)
        {
            if (OwnerIgnored(item)) continue;
            var score = AiItemPickUpScore(unit, item);
            if (score <= 0 || !(item.DroppedOnAlienTurn || pickUpWeaponsMoreActively)) continue;
            if (item.Slot != GroundSlot || item.Tile is not { } tile || Map.Dangerous(Map.TileIndex(tile))) continue;
            _pickUpCandidates.Add(item);
            _pickUpScores.Add(score);
        }
        BattleItem? best = null;
        var maxWorth = 0f;
        for (var i = 0; i < _pickUpCandidates.Count; i++)
        {
            var item = _pickUpCandidates[i];
            var position = item.Tile!.Value;
            var tile = Map.TileIndex(position);
            if (UnitOnTile(tile) is { } standing && standing != unit) continue;
            if (Map.Dangerous(tile)) continue;
            var tuCost = TuCostToReachPosition(unit, position, nodes);
            var worth = 0f;
            if (tuCost < 10000) worth = _pickUpScores[i] / (tuCost + 1);
            if (worth <= maxWorth) continue;
            if (Map.TimeUnitCost(tile, BattleTilePart.ObjectPart, unit.MovementType) == 255)
            {
                // Full pathfinding is done later; this is a small optimisation.
                Map.SetDangerous(tile, true);
                continue;
            }
            maxWorth = worth;
            best = item;
        }
        return best;
    }

    /// <summary>
    /// <c>BattlescapeGame::worthTaking</c>: no unit seen (or a unit that picks up actively), a weapon that has ammunition or ammunition the unit carries a weapon for, ammunition
    /// a weapon of the unit takes, and room for it; an active picker takes whatever has a score, another only what is close (which is never, by the default scores).
    /// </summary>
    private bool WorthTaking(BattleUnit unit, BattleItem item, bool pickUpWeaponsMoreActively)
    {
        var worth = 0f;
        if (unit.VisibleUnits.Count == 0 || pickUpWeaponsMoreActively)
        {
            worth = AiItemPickUpScore(unit, item);
            // It's always going to be worth while to try and take a blaster launcher, apparently.
            if (item.Rule.BattleType == RuntimeBattleItem.FirearmBattleType && CurrentWaypoints(item) == 0)
            {
                // We only want weapons that have ammunition, or weapons that we have ammunition for.
                var ammoFound = true;
                if (!HaveAnyAmmo(item))
                {
                    ammoFound = false;
                    foreach (var carried in InventoryOf(unit))
                        if (carried.Rule.BattleType == RuntimeBattleItem.AmmoBattleType && UnitEquipment.SlotForAmmo(RequiredRules, item.Rule, carried.ItemType) != -1)
                        {
                            ammoFound = true;
                            break;
                        }
                }
                if (!ammoFound) return false;
            }
            if (item.Rule.BattleType == RuntimeBattleItem.AmmoBattleType)
            {
                // The ammunition has to suit a weapon the unit has.
                var weaponFound = false;
                foreach (var carried in InventoryOf(unit))
                    if (carried.Rule.BattleType == RuntimeBattleItem.FirearmBattleType && UnitEquipment.SlotForAmmo(RequiredRules, carried.Rule, item.ItemType) != -1)
                    {
                        weaponFound = true;
                        break;
                    }
                if (!weaponFound) return false;
            }
        }
        // The reference's score is an int here: a fraction of a point is lost.
        var worthToTake = (int)worth;
        if (worthToTake != 0 && FreeSlots(unit) < item.BattleRule.InventoryHeight * item.BattleRule.InventoryWidth) return false;
        if (pickUpWeaponsMoreActively) return worthToTake > 0;
        // Anything the unit does not stand on needs more than a score of 6 (never, by the default scores).
        return worthToTake - Distance2d(unit.RequiredPosition, item.Tile!.Value) * 2 > 5;
    }

    /// <summary>The reference's "bad logic" for room: 25 cells less the area of everything carried.</summary>
    private int FreeSlots(BattleUnit unit)
    {
        var free = 25;
        foreach (var carried in InventoryOf(unit)) free -= carried.BattleRule.InventoryHeight * carried.BattleRule.InventoryWidth;
        return free;
    }

    /// <summary>
    /// <c>BattlescapeGame::takeItemFromGround</c>: not enough time units (fewer than 6), no room, the item does not fit, or taken (<see cref="TakeItem"/>).
    /// </summary>
    internal BattleTake TakeItemFromGround(BattleUnit unit, BattleItem item)
    {
        if (unit.TimeUnits < 6) return BattleTake.NotEnoughTimeUnits;
        if (FreeSlots(unit) < item.BattleRule.InventoryHeight * item.BattleRule.InventoryWidth) return BattleTake.NotEnoughSpace;
        return TakeItem(unit, item) ? BattleTake.Success : BattleTake.CouldNotFit;
    }

    /// <summary>
    /// <c>BattlescapeGame::takeItem</c>: ammunition loads a weapon in a hand that lacks it (paying the load, with the mod's extended reload cost) or goes to the belt; grenades go to the
    /// belt, firearms and melee weapons to an empty right hand, medikits and scanners to the backpack, a mind probe to an empty left hand; each pays its move cost.
    /// </summary>
    private bool TakeItem(BattleUnit unit, BattleItem item)
    {
        var right = HandWeapon(unit, RightHand);
        var left = HandWeapon(unit, LeftHand);
        var equipment = _pickUpEquipment ??= new UnitEquipment(this, RequiredRules, Seedless);
        switch (item.Rule.BattleType)
        {
            case RuntimeBattleItem.AmmoBattleType:
                return ReloadFromGround(unit, right, item) || ReloadFromGround(unit, left, item) || Equip(unit, equipment, BeltSlot, item);
            case RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.ProximityGrenadeBattleType:
                return Equip(unit, equipment, BeltSlot, item);
            case RuntimeBattleItem.FirearmBattleType or RuntimeBattleItem.MeleeBattleType:
                return right is null && Equip(unit, equipment, RightHand, item);
            case RuntimeBattleItem.MedikitBattleType or RuntimeBattleItem.ScannerBattleType:
                return Equip(unit, equipment, BackPackSlot, item);
            case RuntimeBattleItem.MindProbeBattleType:
                return left is null && Equip(unit, equipment, LeftHand, item);
            default:
                return false;
        }
    }

    /// <summary>takeItem's <c>reloadWeapon</c>: the ammunition goes into the weapon's empty slot for it when the unit can pay the load.</summary>
    private bool ReloadFromGround(BattleUnit unit, BattleItem? weapon, BattleItem ammo)
    {
        if (weapon is null || !weapon.IsWeaponWithAmmo || UnitEquipment.HaveAllAmmo(weapon)) return false;
        var slot = UnitEquipment.SlotForAmmo(RequiredRules, weapon.Rule, ammo.ItemType);
        if (slot == -1) return false;
        var cost = new BattleActionCost(unit);
        // A move with no cost entry is 0 (ADR 0042: the reference reads past the end of its cost map).
        if (RequiredRules.Campaign.ExtendedItemReloadCost && Section(ammo.Slot) is { } from && Section(weapon.Slot) is { } to && MoveToCost(ammo, from, to) is { } move)
            cost.Time += move;
        cost.Time += weapon.BattleRule.Combat.TimeUnitsToLoad[slot];
        if (!cost.HaveTimeUnits() || weapon.AmmoSlots[slot] is not null) return false;
        SetAmmoForSlot(weapon, slot, ammo);
        SpendActionCost(cost);
        return true;
    }

    /// <summary>takeItem's <c>equipItem</c>: the item goes into the section when the unit can pay its move cost there and it fits.</summary>
    private bool Equip(BattleUnit unit, UnitEquipment equipment, string slotId, BattleItem item)
    {
        var cost = new BattleActionCost(unit);
        // A move with no cost entry is 0 (ADR 0042), which haveTU refuses as no action: the item is not taken.
        if (Section(item.Slot) is { } from && Section(slotId) is { } to && MoveToCost(item, from, to) is { } move) cost.Time += move;
        if (!cost.HaveTimeUnits() || !equipment.FitItemToInventory(unit, slotId, item)) return false;
        SpendActionCost(cost);
        return true;
    }

    /// <summary><c>BattleActionCost::spendTU</c> without the message: the cost is paid when the actor can.</summary>
    private static bool SpendActionCost(BattleActionCost cost)
    {
        if (!cost.HaveTimeUnits()) return false;
        cost.Actor!.SpendCost(cost);
        return true;
    }
}
