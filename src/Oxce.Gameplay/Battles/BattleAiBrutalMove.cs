using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The brutal AI's movement helpers (Phase 7 branch 6 S24): <c>furthestToGoTowards</c>, <c>closestToGoTowards</c>, <c>isPathToPositionSave</c>, <c>getCorpseTiles</c>, <c>wantToRun</c>,
/// <c>scoreVisibleTiles</c> with <c>TileEngine::visibleTilesFrom</c>, and <c>improveItemization</c>. A helper takes the AI's unit first, as the reference's <c>_unit</c>. The reference's
/// <c>getPeakPosition</c> and <c>IsEnemyExposedEnough</c> have no caller in <c>brutalThink</c> and are not ported.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>
    /// <c>AIModule::wantToRun</c>: under <c>Options::strafe</c> (a mod can fix it on), a unit whose armor allows running and whose energy per time unit is more than the run's energy per time
    /// cost (<c>getMoveCostRun</c>) wants to run.
    /// </summary>
    internal bool WantToRun(BattleUnit unit)
    {
        var armor = ArmorOf(unit);
        if (!Options.Strafe || !RuntimeBattleArmor.Allows(armor.AllowsRunning, true)) return false;
        var run = armor.StepCosts.Run;
        return unit.TimeUnits > 0 && (float)unit.Energy / unit.TimeUnits > (float)run.Energy / run.Time;
    }

    /// <summary><c>BattlescapeGame::handleAI</c>'s plan of a walk: the path is found as a run (<c>BAM_RUN</c>) when <c>Options::strafe</c> is on and the brutal unit wants to run, else as a normal walk.</summary>
    internal BattleActionMove AiPlanMove(BattleUnit unit) => Options.Strafe && UsesBrutalAi(unit) && WantToRun(unit) ? BattleActionMove.Run : BattleActionMove.Normal;

    /// <summary>The move type of the AI's whole-map search and its brutal unit's walks: <c>BAM_RUN</c> when <c>Options::strafe</c> is on and the unit wants to run, else <c>BAM_NORMAL</c>.</summary>
    internal BattleActionMove StrafeMoveType(BattleUnit unit) => Options.Strafe && WantToRun(unit) ? BattleActionMove.Run : BattleActionMove.Normal;

    /// <summary>
    /// <c>AIModule::furthestToGoTowards</c> (the plain mode; no caller of the brutal think asks for the encircle one): the node nearest to the target (the node itself when the list has it; else the
    /// closest on the target's level, or one level apart when the floor between is open), walked back along its path to the first the unit can pay with the time units it has left (less the
    /// kneel's rising) and its energy. The unit's own position for an empty list or a target outside the map.
    /// </summary>
    internal BattlePosition FurthestToGoTowards(BattleUnit unit, BattlePosition target, IReadOnlyList<BattleReachableNode> nodes)
    {
        var time = unit.TimeUnits;
        var energy = unit.Energy;
        // We need to consider the cost of standing up.
        if (unit.Kneeled) time -= BattleUnit.KneelUpCost;
        var at = NearestNode(target, nodes, wholeNumbers: true);
        if (at < 0) return unit.RequiredPosition;
        while ((nodes[at].Cost.Time > time || nodes[at].Cost.Energy > energy) && nodes[at].PreviousPosition is { } previous)
        {
            // A link to a tile that is not in the list (a later search of another kind gave it) ends the walk back where it stands.
            var before = NodeIndex(nodes, previous);
            if (before < 0) break;
            at = before;
        }
        return nodes[at].Position;
    }

    /// <summary>
    /// <c>AIModule::closestToGoTowards</c>: the node nearest to the target, walked back along its path to the node right after <paramref name="from"/> (with <paramref name="peakMode"/> to the first
    /// that the tile sight from <paramref name="from"/> reaches the previous node of); <paramref name="from"/> for an empty list.
    /// </summary>
    internal BattlePosition ClosestToGoTowards(BattleUnit unit, BattlePosition target, IReadOnlyList<BattleReachableNode> nodes, BattlePosition from, bool peakMode = false)
    {
        var at = NearestNode(target, nodes);
        if (at < 0) return from;
        while (nodes[at].PreviousPosition is { } previous && previous != from)
        {
            if (peakMode && HasTileSight(unit, from, previous)) return nodes[at].Position;
            var before = NodeIndex(nodes, previous);
            if (before < 0) break;
            at = before;
        }
        return nodes[at].Position;
    }

    /// <summary>
    /// The node of <c>furthestToGoTowards</c> and <c>closestToGoTowards</c>: the one at the target, else the first of the nearest by the distance (whole numbers for the first, as the reference
    /// declares them) among those a floor does not separate from the target by more than a level. -1 for none.
    /// </summary>
    private int NearestNode(BattlePosition target, IReadOnlyList<BattleReachableNode> nodes, bool wholeNumbers = false)
    {
        if (!Contains(target)) return -1;
        var found = -1;
        var closest = 255f;
        var targetTile = Map.TileIndex(target);
        for (var i = 0; i < nodes.Count; i++)
        {
            var position = nodes[i].Position;
            if (target == position) return i;
            // If we want to get close to the target it must be on the same layer.
            if (target.Z != position.Z)
            {
                if (target.Z > position.Z)
                {
                    var aboveNode = Map.TileAbove(Map.TileIndex(position));
                    if (!Map.HasNoFloorOnly(targetTile) && aboveNode >= 0 && !Map.HasNoFloorOnly(aboveNode)) continue;
                }
                if (target.Z < position.Z)
                {
                    var aboveTarget = Map.TileAbove(targetTile);
                    if (aboveTarget >= 0 && !Map.HasNoFloorOnly(aboveTarget) && !Map.HasNoFloorOnly(Map.TileIndex(position))) continue;
                }
            }
            var distance = wholeNumbers ? (int)TileDistance(target, position) : TileDistance(target, position);
            if (distance < closest)
            {
                closest = distance;
                found = i;
            }
        }
        return found;
    }

    /// <summary>
    /// <c>AIModule::isPathToPositionSave</c>, as its <c>saveForProxies</c> answers it (its return value is always true): walking back along the cheapest path to the position, a unit that avoids
    /// mines finds a primed explosive with a random damage (not a hidden one, not "none") near a step (within a tile of any of the unit's tiles on it) that the blast reaches (the horizontal blockage
    /// is less than its power) and would hurt it by half its health and stun or more, as it is armored; a step that has no tile sight to the one before it (on the same level) is a closed door
    /// that the path would open and makes the path safe again up to there.
    /// </summary>
    internal bool IsPathSafeForProxies(BattleUnit unit, BattlePosition target, IReadOnlyList<BattleReachableNode> nodes)
    {
        var safe = true;
        var at = NodeIndex(nodes, target);
        if (at < 0) return safe;
        var avoidMines = IsAvoidMines(unit);
        var armor = ArmorOf(unit);
        var campaign = RequiredRules.Campaign;
        while (nodes[at].PreviousPosition is { } previous)
        {
            var stepPosition = nodes[at].Position;
            if (avoidMines)
            {
                var step = Map.TileIndex(stepPosition);
                for (var x = -1; x <= 1; ++x)
                    for (var y = -1; y <= 1; ++y)
                        for (var x2 = 0; x2 < unit.ArmorSize; ++x2)
                            for (var y2 = 0; y2 < unit.ArmorSize; ++y2)
                            {
                                var check = new BattlePosition(stepPosition.X + x + x2, stepPosition.Y + y + y2, stepPosition.Z);
                                if (!Contains(check)) continue;
                                foreach (var item in ItemsOnTile(check))
                                {
                                    if (!item.FuseEnabled || item.Rule.Damage.RandomType == RuntimeItemDamageRule.RandomNone || item.BattleRule.Combat.HiddenOnMinimap) continue;
                                    // The reference's "tileToCheck != tile || tileToCheck == tile" is always true.
                                    if (BattleBlockage.HorizontalBlockage(Map, Map.TileIndex(check), step, BattleBlockType.Damage) >= item.Rule.Power) continue;
                                    float damage = item.Rule.Power;
                                    damage *= (uint)item.Rule.Damage.ResistType < (uint)armor.DamageModifiers.Count ? armor.DamageModifiers[item.Rule.Damage.ResistType] : 1f;
                                    var damageRange = 1.0f + campaign.Interception.DamageRange / 100.0f;
                                    damage = (damage * damageRange - armor.Sides[BattleUnit.SideUnder]) / 2.0f;
                                    // Take into account that large units get hit multiple times.
                                    damage *= unit.ArmorSize * unit.ArmorSize;
                                    if (damage * 2.0 > unit.Health - unit.StunLevel) safe = false;
                                }
                            }
            }
            // If we can't see the previous node despite being on the same level, the only plausible reason is a closed door; it would pop open, so any proxies seen before would not be
            // triggered and the path is safe up until the door.
            if (stepPosition.Z == previous.Z && !HasTileSight(unit, stepPosition, previous)) safe = true;
            at = NodeIndex(nodes, previous);
            if (at < 0) break;
        }
        return safe;
    }

    /// <summary><c>AIModule::getCorpseTiles</c>: the position of every item of a unit's body (a corpse) lying on a node's tile, once per item.</summary>
    internal List<BattlePosition> CorpseTiles(IReadOnlyList<BattleReachableNode> nodes)
    {
        var corpses = new List<BattlePosition>();
        foreach (var node in nodes)
            foreach (var item in ItemsOnTile(node.Position))
                if (item.CorpseUnitId is not null) corpses.Add(node.Position);
        return corpses;
    }

    /// <summary><c>AIModule::scoreVisibleTiles</c>: the turns since the unit's side looked at each tile, summed.</summary>
    internal int ScoreVisibleTiles(BattleUnit unit, IEnumerable<int> tiles)
    {
        var total = 0;
        foreach (var tile in tiles) total += Turn - Map.LastExplored(tile, unit.Faction);
        return total;
    }

    /// <summary>
    /// <c>TileEngine::visibleTilesFrom</c> for the brutal AI's peek: the tiles the unit's side has not looked at this turn that it would see from the position looking the direction, with no
    /// air tile and no unit on it. With the performance option the view is cut by the map's size and the side's units.
    /// </summary>
    internal HashSet<int> VisibleTilesFrom(BattleUnit unit, BattlePosition position, int direction) =>
        Sight().VisibleTilesFrom(unit, position, direction, PeekDistance(unit), onlyNew: true);

    /// <summary><see cref="ScoreVisibleTiles"/> of <see cref="VisibleTilesFrom"/>.</summary>
    internal int ScorePeek(BattleUnit unit, BattlePosition position, int direction) =>
        Sight().ScoreNewTilesFrom(unit, position, direction, PeekDistance(unit));

    private int PeekDistance(BattleUnit unit)
    {
        var maxDistance = RequiredRules.Campaign.MaximumViewDistance;
        if (Options.Pathing.AiPerformanceOptimization)
        {
            var myUnits = 0;
            foreach (var other in _units)
                if (other.Faction == unit.Faction && !other.IsOut) ++myUnits;
            var scaleFactor = (float)60 * 60 * 4 * 30 / (Map.TileCount * myUnits);
            maxDistance = Math.Min(60, maxDistance);
            if (scaleFactor < 1) maxDistance = (int)(maxDistance * scaleFactor);
        }
        return maxDistance;
    }

    /// <summary>
    /// <c>AIModule::improveItemization</c>: a unit with an inventory that stands on an item better than the one it holds (by <c>getItemPickUpScore</c>) drops the main hand weapon (for 2 time
    /// units, when it can pay them) and takes the best, then takes up whatever it can carry of the ammunition for its weapon and the grenades on the tile. True when something was taken.
    /// </summary>
    internal bool ImproveItemization(BattleUnit unit, float currentItemScore)
    {
        if (!HasInventory(unit)) return false;
        var picked = false;
        var position = unit.RequiredPosition;
        var onTile = ItemsOnTile(position);
        if (!onTile.Any()) return false;
        float highest = 0;
        BattleItem? best = null;
        foreach (var item in onTile)
        {
            var score = AiItemPickUpScore(unit, item);
            if (score > currentItemScore && score > highest)
            {
                highest = score;
                best = item;
            }
        }
        if (best is not null)
        {
            if (MainHandWeapon(unit) is { } mainHand)
            {
                var drop = new BattleActionCost(unit) { Time = 2 };
                if (SpendActionCost(drop)) ItemDrop(position, mainHand, updateLight: true);
            }
            if (TakeItemFromGround(unit, best) == BattleTake.Success) picked = true;
        }
        bool additional;
        do
        {
            additional = false;
            BattleItem? toPick = null;
            // The list is not changed while it is walked: the item is taken after the loop.
            foreach (var item in ItemsOnTile(position))
            {
                if (item.Rule.Weight + AiEquipment.CarriedWeight(unit) > unit.Stats.Strength) continue;
                var useful = false;
                if (item.Rule.BattleType == RuntimeBattleItem.AmmoBattleType && MainHandWeapon(unit) is { } weapon &&
                    UnitEquipment.SlotForAmmo(RequiredRules, weapon.Rule, item.ItemType) != -1) useful = true;
                if (item.Rule.BattleType == RuntimeBattleItem.GrenadeBattleType) useful = true;
                if (!useful) continue;
                toPick = item;
                break;
            }
            if (toPick is not null && TakeItemFromGround(unit, toPick) == BattleTake.Success)
            {
                picked = true;
                additional = true;
            }
        } while (additional);
        return picked;
    }
}
