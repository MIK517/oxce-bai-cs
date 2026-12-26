using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// What <c>AIModule::brutalThink</c> finds before its first phase (Phase 7 branch 6 S22): the locals of the target-selection loop that the phases read. The reach maps are ordered by
/// position as the reference's <c>std::map</c> are, and hold the time units left at each tile summed over (or, for the best friend, the highest of) the units that can reach it.
/// </summary>
internal sealed class BrutalThinkScan
{
    /// <summary><c>IAmPureMelee</c>: a melee unit with no ranged weapon or grenade, or one whose main hand weapon is a melee weapon.</summary>
    public bool PureMelee { get; set; }

    /// <summary><c>bam</c>: the run when the strafe option is on and the unit wants to run at the opening, else the walk; the think's three searches from the unit (the whole map, from the walk target and from the chosen tile) take it.</summary>
    public BattleActionMove MoveType { get; set; }

    /// <summary><c>checkedAttack</c>: phase 1's condition held, so the attack was checked (set by <see cref="BattleState.BrutalThinkAttackFromHere"/>; the end of the think reads it).</summary>
    public bool CheckedAttack { get; set; }

    /// <summary><c>contact</c>: the side the unit aims at has been seen this turn by the unit.</summary>
    public bool Contact { get; set; }

    /// <summary><c>immobile</c>: a turret (an armor that does not allow moving) or a unit with no energy; it skips everything about walking.</summary>
    public bool Immobile { get; set; }

    /// <summary><c>immobileEnemies</c>: some enemy cannot move (an armor that does not allow it, or no stamina).</summary>
    public bool ImmobileEnemies { get; set; }

    /// <summary><c>visibleToEnemy</c> and <c>visibleFromPosition</c>: an enemy sees the unit, and where that enemy stands.</summary>
    public bool VisibleToEnemy { get; set; }

    public BattlePosition VisibleFromPosition { get; set; }

    /// <summary><c>enemyFarAwayFromStart</c>: the enemy to walk to cannot reach the craft's start points.</summary>
    public bool EnemyFarAwayFromStart { get; set; }

    /// <summary><c>damagePotentialFromCurrentPosition</c>: the most damage the unit could do to one of its valid targets from where it stands.</summary>
    public float DamagePotentialFromCurrentPosition { get; set; }

    /// <summary><c>unitToWalkTo</c> and <c>shortestWalkingPath</c>: the enemy with the cheapest walk to where it is (or was last seen), and that cost (<see cref="int.MaxValue"/> for none).</summary>
    public BattleUnit? UnitToWalkTo { get; set; }

    public int ShortestWalkingPath { get; set; } = int.MaxValue;

    /// <summary><c>furthestPositionEnemyCanReach</c>, <c>closestDistanceofFurthestPosition</c> and <c>targetDistanceTofurthestReach</c>.</summary>
    public BattlePosition FurthestPositionEnemyCanReach { get; set; }

    public float ClosestDistanceOfFurthestPosition { get; set; } = float.MaxValue;
    public float TargetDistanceToFurthestReach { get; set; } = float.MaxValue;

    /// <summary><c>weaponRange</c> (the main hand weapon's reach with all the unit's time units) and <c>sweepMode</c> (a Leeroy Jenkins or a turret), which <c>BrutalThinkAttackFromHere</c> sets.</summary>
    public int WeaponRange { get; set; }

    public bool SweepMode { get; set; }

    /// <summary><c>enemyReachable</c>, <c>friendReachable</c> and <c>bestFriendReachable</c>.</summary>
    public SortedDictionary<BattlePosition, int> EnemyReachable { get; } = new(BattlePositionOrder.Instance);

    public SortedDictionary<BattlePosition, int> FriendReachable { get; } = new(BattlePositionOrder.Instance);
    public SortedDictionary<BattlePosition, int> BestFriendReachable { get; } = new(BattlePositionOrder.Instance);
}

internal sealed partial class BattleState
{
    /// <summary>The sum of a position map's value at a tile (<c>map[pos] += value</c>).</summary>
    private static void AddReach(SortedDictionary<BattlePosition, int> map, BattlePosition position, int value) =>
        map[position] = map.GetValueOrDefault(position) + value;

    /// <summary><c>Position::distance</c>, as a float.</summary>
    private static float TileDistance(BattlePosition one, BattlePosition other) => (float)Math.Sqrt(DistanceSquaredBetween(one, other));

    /// <summary>
    /// The sum of the distances from <paramref name="who"/> to the enemies that hold a weapon (where they are, or where the unit's side last saw them unless the AI cheats), 0 when it sees one.
    /// </summary>
    private float DistanceToArmedEnemies(BattleUnit unit, BattleUnit who, bool cheats)
    {
        float distance = 0;
        foreach (var enemy in _units)
        {
            if (MainHandWeapon(enemy) is null || enemy.IsOut || enemy.Faction == unit.Faction) continue;
            var enemyPosition = cheats ? enemy.RequiredPosition : CoordsOfTile(enemy.TileLastSpottedBy[(int)who.Faction]);
            if (who.HasVisibleUnit(enemy)) return 0;
            distance = distance + TileDistance(who.RequiredPosition, enemyPosition);
        }
        return distance;
    }

    /// <summary>
    /// <c>AIModule::brutalThink</c>, from the start to the end of its target-selection loop: the unit waits for a team mate that should move first (a team mate in a doorway, unless the
    /// unit stands in one; else the one that reaches more tiles, or, when both run out of time units, the one closer to the enemies), which is the whole answer (true, the action a wait of the
    /// mate); otherwise the unit's picture of its enemies is filled in (<paramref name="scan"/>) and its charge cleared, and the phases (S23 on) read it. A target that is no longer where the
    /// unit's side thinks it is has its last known tile moved to the nearest tile nobody has looked at, or cleared. Differences (ADR 0042): a unit that has never thought has its time
    /// units "when checking" now, not those of its creation.
    /// </summary>
    internal bool BrutalThinkOpening(BattleUnit unit, BattleAiAction action, out BrutalThinkScan? scan)
    {
        scan = null;
        if (!UsesBrutalAi(unit)) throw new InvalidOperationException($"Unit {unit.Id} does not use the brutal AI.");
        var (_, memory) = BeginThink(unit, action);
        ReadThinkWeapon(unit, action, memory, true);

        // Step 1: Check whether we wait for someone else on our team to move first
        var myReachable = ReachableBy(unit, unit, out var ranOut, true).Count;
        memory.RanOutOfTimeUnits |= ranOut;
        var cheats = CheatsOnMovement(unit);
        var myPosition = unit.RequiredPosition;
        var iAmBlockingDoor = IsNextToDoor(Map.TileIndex(myPosition));
        // Only calculate distances if I'm not in a doorway. If I am in a doorway, priority is strictly based on position, not distance/reachability.
        var myDistance = iAmBlockingDoor ? 0 : DistanceToArmedEnemies(unit, unit, cheats);

        foreach (var ally in _units)
        {
            if (ally == unit || ally.IsOut || ally.Faction != unit.Faction || ally.DontReselect || !BattleSight.IsAiControlled(ally) || !AiThinksFor(ally)) continue;
            // If I am in a doorway, I have absolute priority to clear the choke point: I will not wait for any ally.
            if (iAmBlockingDoor) continue;
            // If I am not in a doorway, but an ally is, they must move first.
            if (IsNextToDoor(Map.TileIndex(ally.RequiredPosition)))
            {
                Wait(ally);
                return true;
            }

            var allyDistance = DistanceToArmedEnemies(unit, ally, cheats);
            var allyReachable = ReachableBy(unit, ally, out var allyRanOut).Count;
            if (!memory.RanOutOfTimeUnits)
            {
                if (myReachable < allyReachable)
                {
                    Wait(ally);
                    return true;
                }
            }
            else if (allyRanOut && myDistance > allyDistance)
            {
                Wait(ally);
                return true;
            }
        }

        void Wait(BattleUnit mate)
        {
            action.Type = BattleActionType.Wait;
            action.Number -= 1;
            NextUnitToSelect = mate;
        }

        // Create reachability and turn cost lists for the entire map.
        if (unit.Ai!.TimeUnitsWhenChecking != unit.TimeUnits)
        {
            memory.TimeUnitsToBreakLineOfSight = -1;
            memory.EnergyToBreakLineOfSight = -1;
        }
        scan = new BrutalThinkScan { FurthestPositionEnemyCanReach = myPosition, VisibleFromPosition = myPosition };
        var pureMelee = memory.Melee && !memory.Blaster && !memory.Rifle && !memory.Grenade;
        if (MainHandWeapon(unit) is { } mainHand && mainHand.Rule.BattleType == RuntimeBattleItem.MeleeBattleType) pureMelee = true;
        if (pureMelee) memory.AttackAction.Weapon = UtilityWeapon(unit, RuntimeBattleItem.MeleeBattleType);
        scan.PureMelee = pureMelee;
        // (`bam` is the run when the strafe option is on and the unit wants to run.)
        scan.MoveType = StrafeMoveType(unit);
        var nodes = memory.AllPathFindingNodes = AiPathfinder.FindReachableNodes(unit, new BattleActionCost(), true, bam: scan.MoveType).Nodes;
        scan.Contact = unit.TurnsSinceSeenBy[(int)AiTargetFactionOf(unit)] == 0;
        // Check if I'm a turret. In this case I can skip everything about walking.
        if (!ArmorOf(unit).AllowsMoving || unit.Energy == 0)
        {
            scan.Immobile = true;
            memory.AllowedToCheckAttack = true;
        }

        var faction = (int)unit.Faction;
        var campaign = RequiredRules.Campaign;
        var pathfinder = AiPathfinder;
        foreach (var target in _units)
        {
            if (target.IsOut) continue;
            if (IsAiAlly(unit, target) && target != unit)
            {
                pathfinder.IgnoreFriends = true;
                foreach (var (position, timeUnits) in ReachableByTracked(unit, target, memory, false, true, false))
                {
                    AddReach(scan.FriendReachable, position, timeUnits);
                    scan.BestFriendReachable[position] = Math.Max(scan.BestFriendReachable.GetValueOrDefault(position), timeUnits);
                }
                pathfinder.IgnoreFriends = false;
            }
            var targetPosition = target.RequiredPosition;
            if (!cheats && IsAiEnemy(unit, target))
            {
                if (target.TileLastSpottedBy[faction] == -1) target.TileLastSpottedBy[faction] = ClosestSpawnTile(unit, nodes);
                if (target.TileLastSpottedBy[faction] == -1) continue;
            }
            // Seems redundant but isn't. This is necessary because we also don't want to attack the units that we have mind-controlled.
            if (!IsAiEnemy(unit, target)) continue;
            if (BrutalValidTarget(unit, target))
                scan.DamagePotentialFromCurrentPosition = Math.Max(DamagePotential(unit, memory, myPosition, target, unit.TimeUnits, unit.Energy), scan.DamagePotentialFromCurrentPosition);
            foreach (var visible in target.VisibleUnits)
            {
                if (visible != unit.Id) continue;
                scan.VisibleToEnemy = true;
                scan.VisibleFromPosition = target.RequiredPosition;
                break;
            }
            if (!ArmorOf(target).AllowsMoving || target.Stats.Stamina == 0) scan.ImmobileEnemies = true;
            var turnsLastSeen = 0;
            if (!cheats && !VisibleToAnyFriend(unit, target))
            {
                turnsLastSeen = target.TurnsSinceSeenBy[faction];
                targetPosition = CoordsOfTile(target.TileLastSpottedBy[faction]);
                var targetTile = Map.TileIndex(targetPosition);
                var tileChecked = false;
                if (Map.LastExplored(targetTile, unit.Faction) == Turn && Map.Smoke(targetTile) == 0) tileChecked = true;
                else if (UnitOnTile(targetTile) is { } standing && standing.Faction == unit.Faction) tileChecked = true;
                else
                {
                    foreach (var ally in _units)
                    {
                        if (ally.IsOut || ally.Faction != unit.Faction) continue;
                        var averageSmoke = (float)((Map.Smoke(targetTile) + Map.Smoke(Map.TileIndex(ally.RequiredPosition))) / 2.0);
                        var minViewDistance = (float)(campaign.MaximumViewDistance / (1.0 + averageSmoke / 3.0));
                        if (Map.Shade(targetTile) > campaign.MaximumDarknessToSeeUnits && Map.Fire(targetTile) == 0)
                            minViewDistance = Math.Min(BattleSight.MaxViewDistance(ally.Vision.MaxViewDistanceAtDark, ArmorOf(target).CamouflageAtDark, ArmorOf(ally).AntiCamouflageAtDark),
                                minViewDistance);
                        if (Map.LastExplored(targetTile, unit.Faction) == Turn && TileDistance(targetPosition, ally.RequiredPosition) <= minViewDistance)
                        {
                            tileChecked = true;
                            break;
                        }
                    }
                }
                if (tileChecked && UnitOnTile(targetTile) is { } there && there.Faction == AiTargetFactionOf(unit) && !VisibleToAnyFriend(unit, there)) tileChecked = false;
                if (tileChecked)
                {
                    var newIndex = NewTileIdToLookForEnemy(unit, targetPosition, target);
                    target.TileLastSpottedBy[faction] = newIndex;
                    // We clear it for blind-shot in this case, as it makes no sense to still try and shoot there.
                    target.TileLastSpottedForBlindShotBy[faction] = -1;
                    if (newIndex == -1) continue;
                }
            }
            var isFarAwayFromStart = true;
            if (!target.HasPanickedLastTurn)
            {
                pathfinder.IgnoreFriends = true;
                foreach (var (position, timeUnits) in ReachableByTracked(unit, target, memory, false, true, false))
                {
                    if (Map.FloorSpecialType(Map.TileIndex(position)) == StartPointTile) isFarAwayFromStart = false;
                    AddReach(scan.EnemyReachable, position, timeUnits);
                }
                pathfinder.IgnoreFriends = false;
            }
            var currentWalkPath = TuCostToReachPosition(unit, targetPosition, nodes) + turnsLastSeen * MaxTimeUnitsOf(unit);
            var reachablePosition = ClosestPositionEnemyCouldReach(unit, memory, target);
            var distanceToReachable = TileDistance(myPosition, reachablePosition);
            if (distanceToReachable < scan.ClosestDistanceOfFurthestPosition)
            {
                scan.FurthestPositionEnemyCanReach = reachablePosition;
                scan.ClosestDistanceOfFurthestPosition = distanceToReachable;
                scan.TargetDistanceToFurthestReach = TileDistance(reachablePosition, targetPosition);
            }
            if (currentWalkPath < scan.ShortestWalkingPath)
            {
                scan.ShortestWalkingPath = currentWalkPath;
                scan.UnitToWalkTo = target;
                scan.EnemyFarAwayFromStart = isFarAwayFromStart;
            }
        }
        unit.Charging = null;
        return false;
    }

    /// <summary>
    /// <see cref="ReachableBy"/> where the module's <c>_ranOutOfTUs</c> is the flag (a cached answer can clear the reference's, but nothing reads the flag after the waiting step, so the units' answers are added to what the think's own search found), the
    /// answer a copy of the cached map's pairs.
    /// </summary>
    private List<(BattlePosition Position, int TimeUnits)> ReachableByTracked(BattleUnit unit, BattleUnit other, ClassicAiMemory memory, bool forceRecalculation, bool useMaxTimeUnits,
        bool pruneAirTiles)
    {
        var reach = ReachableBy(unit, other, out var ranOut, forceRecalculation, useMaxTimeUnits, pruneAirTiles);
        memory.RanOutOfTimeUnits |= ranOut;
        return [.. reach.Select(static pair => (pair.Key, pair.Value))];
    }

    /// <summary>
    /// <c>AIModule::closestPositionEnemyCouldReach</c>: walking back from where the enemy is (or was last seen) along the unit's cheapest path, the first position that costs less than the path to the
    /// enemy less one turn of the enemy's time units; the unit's own position when the enemy is not known, not on the path or the path is short.
    /// </summary>
    internal BattlePosition ClosestPositionEnemyCouldReach(BattleUnit unit, ClassicAiMemory memory, BattleUnit enemy)
    {
        var cheats = CheatsOnMovement(unit);
        if (!cheats && enemy.TileLastSpottedBy[(int)unit.Faction] == -1) return unit.RequiredPosition;
        var nodes = memory.AllPathFindingNodes;
        var enemyPosition = cheats ? enemy.RequiredPosition : CoordsOfTile(enemy.TileLastSpottedBy[(int)unit.Faction]);
        var at = NodeIndex(nodes, enemyPosition);
        var timeUnits = at >= 0 ? nodes[at].Cost.Time : 0;
        timeUnits -= MaxTimeUnitsOf(enemy);
        while (at >= 0 && nodes[at].PreviousPosition is { } previous)
        {
            if (nodes[at].Cost.Time < timeUnits) return nodes[at].Position;
            at = NodeIndex(nodes, previous);
        }
        return unit.RequiredPosition;
    }

    /// <summary>
    /// <c>AIModule::getNewTileIDToLookForEnemy</c>: of the tiles the enemy could have walked to from where it was last seen within the turns since, with all its time units each, the one that is
    /// cheapest to walk to plus the turn it was last looked at times its time units, skipping the tiles looked at this turn (unless it is the enemy's own); its tile index, or -1.
    /// </summary>
    internal int NewTileIdToLookForEnemy(BattleUnit unit, BattlePosition previousPosition, BattleUnit enemy)
    {
        var best = -1;
        var lowest = int.MaxValue;
        var maxTimeUnits = MaxTimeUnitsOf(enemy);
        foreach (var node in AiPathfinder.FindReachableNodes(enemy, new BattleActionCost(), true, previousPosition).Nodes)
        {
            var tile = Map.TileIndex(node.Position);
            var lastExplored = Field.LastExplored(tile, unit.Faction);
            if (lastExplored == Turn && UnitOnTile(tile) != enemy) continue;
            if (node.Cost.Time > enemy.TurnsSinceSeenBy[(int)unit.Faction] * maxTimeUnits) continue;
            var cost = node.Cost.Time + lastExplored * maxTimeUnits;
            if (cost >= lowest) continue;
            lowest = cost;
            best = tile;
        }
        return best;
    }
}
