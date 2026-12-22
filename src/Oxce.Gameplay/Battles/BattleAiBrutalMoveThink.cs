using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

internal sealed partial class BattleState
{
    /// <summary>The walk target of the brutal think's last search from it (<c>targetNodes</c>) and the nodes it found; for the tests of the search's move type.</summary>
    internal (BattlePosition WalkTarget, IReadOnlyList<BattleReachableNode> Nodes)? LastBrutalTargetSearch { get; private set; }

    /// <summary><c>AIModule::MoveEvaluation</c>: what the brutal think keeps of a tile it scored.</summary>
    private struct BrutalMoveEvaluation
    {
        public int RemainingTimeUnits;
        public int LastStepCost;
        public float AttackPotential;
        public int VisibleTiles;
        public int BestDirection;
    }

    private bool NextToDoorAt(BattlePosition position) => Contains(position) && IsNextToDoor(Map.TileIndex(position));

    /// <summary>
    /// <c>AIModule::brutalThink</c> whole: the opening (a team mate to wait for), phase 1 (an attack from where the unit stands) and the movement. The decider of a running game for a unit that uses the brutal AI
    /// (<see cref="Think"/>); <c>ClassicThink</c> still refuses such a unit.
    /// </summary>
    internal void BrutalThink(BattleUnit unit, BattleAiAction action)
    {
        if (BrutalThinkOpening(unit, action, out var scan)) return;
        if (BrutalThinkAttackFromHere(unit, action, scan!)) return;
        BrutalThinkMove(unit, action, scan!);
    }

    /// <summary><c>std::max(a, b)</c>: <c>a &lt; b ? b : a</c>, so that a NaN <paramref name="b"/> (an exposure whose rays were all peeks) leaves <paramref name="a"/> where <see cref="Math.Max(float, float)"/> gives NaN.</summary>
    internal static float StdMax(float a, float b) => a < b ? b : a;

    /// <summary>
    /// <c>brutalThink</c> from the end of its first phase (<c>AIModule.cpp:3563</c>) to its end: where to go. The unit that cannot see its enemy's side but is seen turns towards the one that sees it; a
    /// turret that has not spent time ends its turn; a unit with a grenade to prime (<c>allowPreprime</c>) primes it when it is out of sight (the prime at the end of the think, for a unit that wants to prime, never runs: the reference sets <c>wantToPrime</c> only when
    /// <c>saveDistance</c> is false and asks for it at the end). Every tile the unit can reach (the nodes of the think's search; the search from the tile nearest the enemy has an alternate start and
    /// leaves them alone) is then scored for an attack (the damage it could do from there with what is left),
    /// a peek (a direct one that sees a target in range, an indirect one that sees tiles nobody has looked at this turn), cover (great when no enemy can reach and see it, good and okay when one can) and
    /// a fallback; the best attack the unit can afford and return from, else a direct peek, a sweeping unit's fallback, the peek that keeps time units, the best cover, the fallback, decides where it walks
    /// (<paramref name="action"/> a walk, the number untouched), or it stays (a rethink when phase 1 did not check an attack, else the number is counted down and the action is none). The facing
    /// after the walk is towards the nearest target in sight there, or along the path to the enemy. Differences (ADR 0042): the reference's <c>unordered_map</c> of the scored tiles is walked in the order
    /// the nodes were scored, and an unarmed unit's weapon is worth 0 where the reference faults.
    /// </summary>
    internal void BrutalThinkMove(BattleUnit unit, BattleAiAction action, BrutalThinkScan scan)
    {
        var memory = unit.Ai!.Classic!;
        var sight = Sight();
        var cheats = CheatsOnMovement(unit);
        var faction = (int)unit.Faction;
        var myPosition = unit.RequiredPosition;
        var myTile = Map.TileIndex(myPosition);
        var mindControlled = unit.Faction != unit.OriginalFaction;
        var campaign = RequiredRules.Campaign;
        var ownArmor = ArmorOf(unit);
        var contact = scan.Contact;
        var pureMelee = scan.PureMelee;
        var sweepMode = scan.SweepMode;
        var unitToWalkTo = scan.UnitToWalkTo;
        var aiPerformance = Options.Pathing.AiPerformanceOptimization;

        // The reference's origin action carries the attack action's weapon (an arcing weapon takes the classic origin) and the type none.
        var weaponArcs = action.Weapon is { } originWeapon && ArcingShot(originWeapon, BattleActionType.None);
        var iHaveLof = false;
        var targetPosition = myPosition;
        if (unitToWalkTo is not null)
        {
            targetPosition = cheats ? unitToWalkTo.RequiredPosition : CoordsOfTile(unitToWalkTo.TileLastSpottedBy[faction]);
            var origin = sight.OriginVoxel(unit, BattleActionType.None, unitToWalkTo.RequiredPosition, BattleActionOrigin.Centre, myPosition, weaponArcs);
            if (targetPosition == unitToWalkTo.RequiredPosition)
            {
                var targetTile = Map.TileIndex(unitToWalkTo.RequiredPosition);
                iHaveLof = sight.CanTargetUnit(origin, targetTile, out _, unit);
                if (iHaveLof && Options.RealisticAccuracy && sight.AiExposure(origin, targetTile, unit) < BattleSight.AiEpsilon) iHaveLof = false;
            }
            iHaveLof = iHaveLof || ClearSight(unit, myPosition, targetPosition);
        }
        if (!cheats && scan.VisibleToEnemy && memory.VisibleEnemies == 0)
        {
            if (BattleGeometry.DirectionTo(myPosition, scan.VisibleFromPosition) != unit.Direction)
            {
                action.Type = BattleActionType.Turn;
                action.Target = scan.VisibleFromPosition;
                return;
            }
        }

        // Check if I'm a turret. In this case I can skip everything about walking.
        if (scan.Immobile && unit.Ai!.TimeUnitsWhenChecking == unit.TimeUnits)
        {
            action.Type = BattleActionType.None;
            unit.Ai!.WantToEndTurn = true;
            return;
        }

        var snapCost = BattleActionCost.For(RequiredRules, BattleActionType.SnapShot, unit, action.Weapon);
        var hitCost = BattleActionCost.For(RequiredRules, BattleActionType.Hit, unit, action.Weapon);
        // When I'm mind-controlled I should definitely be reckless.
        if (mindControlled) sweepMode = true;

        float bestAttackScore = 0, bestGreatCoverScore = 0, bestGoodCoverScore = 0, bestOkayCoverScore = 0, bestDirectPeakScore = 0, bestIndirectPeakScore = 0, bestFallbackScore = 0;
        BattlePosition bestAttackPosition = myPosition, bestGreatCoverPosition = myPosition, bestGoodCoverPosition = myPosition, bestOkayCoverPosition = myPosition;
        BattlePosition bestDirectPeakPosition = myPosition, bestIndirectPeakPosition = myPosition, bestFallbackPosition = myPosition;
        var saveDistance = true;
        foreach (var (reachablePosition, reachableTimeUnits) in scan.EnemyReachable)
        {
            if (reachableTimeUnits > 0 && Field.HasTileSight(unit, myPosition, reachablePosition))
            {
                saveDistance = false;
                break;
            }
        }
        if (unit.VisibleUnits.Count != 0 || contact) saveDistance = false;

        var wantToPrime = false;
        if (Options.AllowPreprime && memory.Grenade && GrenadeFromBelt(unit) is { FuseEnabled: false } preprime && !mindControlled && preprime.BattleRule.Combat.ExplodeInventory == 0)
        {
            if (saveDistance)
            {
                if (PrimeGrenadeNow(unit, preprime))
                {
                    action.Type = BattleActionType.Rethink;
                    action.Number -= 1;
                    return;
                }
            }
            else wantToPrime = true;
        }
        var myWeaponScore = MainHandWeapon(unit, true, false) is { } scoredWeapon ? AiItemPickUpScore(unit, scoredWeapon) : 0;
        if (saveDistance) ImproveItemization(unit, myWeaponScore);

        var winnerWasSpecialDoorCase = false;
        var shouldHaveLofAfterMove = false;
        var shouldEndTurnAfterMove = false;
        var peakDirection = unit.Direction;
        var lastStepCost = 0;
        var attackTimeUnits = snapCost.Time;
        var attackEnergy = snapCost.Energy;
        if (pureMelee)
        {
            // We want to go in anyways, regardless of whether we still can attack or not.
            attackTimeUnits = hitCost.Time;
            attackEnergy = hitCost.Energy;
        }
        var travelTarget = myPosition;
        var enemyHasHighGround = false;
        // The tiles are unique per node, so a list in the order the nodes were scored stands for the reference's map.
        var moveMap = new List<(int Tile, BrutalMoveEvaluation Move)>();
        var myMaxTimeUnits = MaxTimeUnitsOf(unit);
        if (unitToWalkTo is not null)
        {
            var attackDirection = targetPosition;
            var walkTarget = FurthestToGoTowards(unit, targetPosition, memory.AllPathFindingNodes);
            var targetNodes = AiPathfinder.FindReachableNodes(unit, new BattleActionCost(), true, walkTarget, bam: scan.MoveType).Nodes;
            // The search has an alternate start: the reference fills the pathfinder's other node array, so the think's nodes keep the costs and links from the unit.
            var nodes = memory.AllPathFindingNodes;
            float myTuDistFromTarget = TuCostToReachPosition(unit, memory.PositionAtStartOfTurn, targetNodes, null, true);
            LastBrutalTargetSearch = (walkTarget, targetNodes);
            var corpseTiles = CorpseTiles(nodes);
            var pathThroughLift = false;
            var pathToEnemyPositions = PositionsOnPathTo(targetPosition, nodes);
            foreach (var pathPosition in pathToEnemyPositions)
                if (Map.HasGravLiftFloor(Map.TileIndex(pathPosition))) pathThroughLift = true;
            if (pathThroughLift && targetPosition.Z > myPosition.Z && !mindControlled) enemyHasHighGround = true;

            var pathOfNode = new List<BattlePosition>();
            // How often each enemy's visible tiles hold a tile (the reference walks the list for every tile of every path of every node; the list does not change during the think).
            var visibleCounts = new Dictionary<int, Dictionary<int, int>>();
            foreach (var pu in nodes)
            {
                var pos = pu.Position;
                var tile = Map.TileIndex(pos);
                if (Map.HasNoFloorOnly(tile) && unit.MovementType != MovementTypeFly) continue;
                if (pu.Cost.Time > unit.TimeUnits || pu.Cost.Energy > unit.Energy) continue;
                var me = new BrutalMoveEvaluation();
                var tileAbove = Map.TileAbove(tile);
                var inDoors = tileAbove >= 0 && !Map.HasNoFloorOnly(tileAbove);
                var tileBelow = Map.TileBelow(tile);
                if (aiPerformance && Map.HasNoFloorOnly(tile) && !inDoors && tileBelow >= 0 && Map.HasNoFloorOnly(tileBelow)) continue;
                if (!IsPathSafeForProxies(unit, pos, nodes)) continue;
                var closestEnemyDistValid = float.MaxValue;
                var closestEnemyDistAssumed = float.MaxValue;
                var targetDist = TileDistance(pos, targetPosition);
                float cuddleAvoidModifier = 1;
                var avoidMeleeRange = false;
                var lineOfFire = false;
                var lineOfFireBeforeFriendCheck = false;
                var currLastStepCost = 0;
                float viewDistance = campaign.MaximumViewDistance;
                var maxSmoke = Map.Smoke(myTile);
                var remainingTimeUnits = unit.TimeUnits - pu.Cost.Time;
                me.RemainingTimeUnits = remainingTimeUnits;
                // The reference subtracts the energy cost from the time units here.
                var remainingEnergy = unit.TimeUnits - pu.Cost.Energy;
                var bestPeakDirectionFromPos = unit.Direction;
                var enemyShouldBeVisible = false;
                var currentAttackDirection = targetPosition;
                var walkToArmor = ArmorOf(unitToWalkTo);
                viewDistance = BattleSight.MaxViewDistance(unit.Vision.MaxViewDistanceAtDay, walkToArmor.CamouflageAtDay, ownArmor.AntiCamouflageAtDay);
                if (Map.Shade(tile) > campaign.MaximumDarknessToSeeUnits && Map.Fire(tile) == 0)
                    viewDistance = BattleSight.MaxViewDistance(unit.Vision.MaxViewDistanceAtDark, walkToArmor.CamouflageAtDark, ownArmor.AntiCamouflageAtDark);
                maxSmoke = Math.Max(Map.Smoke(Map.TileIndex(unitToWalkTo.RequiredPosition)), Math.Max(maxSmoke, Map.Smoke(tile)));
                viewDistance = Math.Min(viewDistance, (float)(campaign.MaximumViewDistance / (1.0 + maxSmoke / 3.0)));
                float highestDamage = 0;
                float exposureMod = 1.0f;
                var specialDoorCase = false;
                foreach (var other in _units)
                {
                    // (The reference reads the position first; a unit that is out has none here, and nothing reads it before the check.)
                    if (other.IsOut) continue;
                    var unitPosition = other.RequiredPosition;
                    if (!cheats && other.Faction != unit.Faction) unitPosition = CoordsOfTile(other.TileLastSpottedBy[faction]);
                    var unitDist = TileDistance(pos, unitPosition);
                    if (IsAiAlly(unit, other) && other != unit && unitPosition.Z == pos.Z && !mindControlled)
                    {
                        if (unitDist < 5 && QuickLineOfFire(unit, pos, other)) cuddleAvoidModifier = (float)(cuddleAvoidModifier + (1 - unitDist * 0.2));
                    }
                    if (IsAiAlly(unit, other)) continue;
                    if (!cheats && other.TileLastSpottedBy[faction] == -1) continue;
                    if (Field.HasTileSight(unit, pos, unitPosition))
                    {
                        lineOfFireBeforeFriendCheck = true;
                        bestPeakDirectionFromPos = BattleGeometry.DirectionTo(pos, unitPosition);
                        me.BestDirection = bestPeakDirectionFromPos;
                        if (TileDistance(pos, unitPosition) <= viewDistance)
                        {
                            if (unitPosition == other.RequiredPosition)
                            {
                                if (QuickLineOfFire(unit, pos, other)) enemyShouldBeVisible = true;
                            }
                            else if (ClearSight(unit, pos, targetPosition)) enemyShouldBeVisible = true;
                        }
                    }
                    if (unitDist < closestEnemyDistAssumed) closestEnemyDistAssumed = unitDist;
                    if (ShouldAvoidMeleeRange(unit, other) && unitDist < 2) avoidMeleeRange = true;
                    if (AiCheatModeOf(unit) < 0 && unitDist > viewDistance) continue;
                    if (!BrutalValidTarget(unit, other, true)) continue;
                    if (unitDist < closestEnemyDistValid) closestEnemyDistValid = unitDist;
                    var currentDamagePotential = DamagePotential(unit, memory, pos, other, remainingTimeUnits, remainingEnergy);
                    if (currentDamagePotential > highestDamage)
                    {
                        highestDamage = currentDamagePotential;
                        currentAttackDirection = unitPosition;
                    }
                    if (pureMelee || lineOfFire) continue;
                    var originTarget = other.RequiredPosition;
                    var otherTile = Map.TileIndex(originTarget);
                    var origin = sight.OriginVoxel(unit, BattleActionType.None, originTarget, BattleActionOrigin.Centre, pos, weaponArcs);
                    originTarget = sight.OriginTarget(originTarget, weaponArcs); // (getOriginVoxel changes the origin action's target)
                    if (action.Weapon is { } weapon && ArcingShot(weapon, BattleActionType.SnapShot))
                        lineOfFire = ValidateArcingShot(new BattleAimAction(unit, BattleActionType.None, weapon, originTarget), pos);
                    else
                        lineOfFire = sight.CanTargetUnit(origin, otherTile, out _, unit);
                    var throwAction = GrenadeThrowAction(unit, originTarget);
                    if (throwAction is not null && !lineOfFire && !Map.Dangerous(Map.TileIndex(originTarget))) lineOfFire = ValidateArcingShot(throwAction, pos);
                    if (lineOfFire && Options.RealisticAccuracy)
                    {
                        exposureMod = StdMax(exposureMod, (float)sight.AiExposure(origin, otherTile, unit));
                        if (exposureMod < BattleSight.AiEpsilon) lineOfFire = false;
                    }
                    if (!cheats && !lineOfFire) lineOfFire = ClearSight(unit, pos, unitPosition);
                    if (lineOfFire)
                    {
                        lineOfFireBeforeFriendCheck = true;
                        if (ProjectileMayHarmFriends(unit, pos, unitPosition)) lineOfFire = false;
                    }
                }
                var haveTimeUnitsToAttack = false;
                var outOfRangeForShortRangeWeapon = scan.WeaponRange < closestEnemyDistAssumed;
                if (!lineOfFire && pos != myPosition)
                {
                    if (pureMelee || cheats)
                    {
                        if ((BrutalValidTarget(unit, unitToWalkTo, true) || cheats) &&
                            ValidMeleeRange(pos, BattleGeometry.DirectionTo(pos, targetPosition), unit, unitToWalkTo, out _) &&
                            (memory.Melee || QuickLineOfFire(unit, pos, unitToWalkTo, false, !cheats)))
                            lineOfFire = true;
                    }
                }
                var shouldHaveBeenAbleToAttack = pos == myPosition && unit.Ai!.TimeUnitsWhenChecking == unit.TimeUnits;
                var realLineOfFire = lineOfFire;
                // Special case: our target is at a door and the tile we want to go to is too and they have a distance of 1. That means the target is blocking the door from the other side: we go there and open it.
                if (!lineOfFire)
                {
                    for (var x = 0; x < unit.ArmorSize; ++x)
                        for (var y = 0; y < unit.ArmorSize; ++y)
                        {
                            var checkPosition = new BattlePosition(pos.X + x, pos.Y + y, pos.Z);
                            if (NextToDoorAt(checkPosition) && targetDist < 1 + unit.ArmorSize && targetPosition.Z == checkPosition.Z)
                            {
                                if (NextToDoorAt(targetPosition) || pureMelee)
                                {
                                    shouldHaveBeenAbleToAttack = false;
                                    lineOfFire = true;
                                    realLineOfFire = false;
                                    attackTimeUnits += 8;
                                    specialDoorCase = true;
                                    remainingTimeUnits -= 8;
                                }
                            }
                        }
                }
                if (pu.Cost.Time <= unit.TimeUnits - attackTimeUnits && pu.Cost.Energy <= unit.Energy - attackEnergy) haveTimeUnitsToAttack = true;
                float attackScore = 0, greatCoverScore = 0, goodCoverScore = 0, okayCoverScore = 0, directPeakScore = 0, indirectPeakScore = 0, fallbackScore;
                var crossEnemyVision = 0;
                var pathInvolvesFalling = false;
                pathOfNode.Clear();
                foreach (var pathPosition in PositionsOnPathTo(pos, nodes, pathOfNode))
                {
                    if (Map.HasNoFloorOnly(Map.TileIndex(pathPosition)) && unit.MovementType != MovementTypeFly) pathInvolvesFalling = true;
                    if (pureMelee || sweepMode) continue;
                    foreach (var bu in _units)
                    {
                        if (!IsAiEnemy(unit, bu) || bu.IsOut) continue;
                        if (bu.ReactionScore < remainingTimeUnits * unit.Stats.Reactions / (double)unit.Stats.TimeUnits) continue;
                        if (TileDistance(pathPosition, bu.RequiredPosition) > viewDistance) continue;
                        if (TileDistance(pathPosition, bu.RequiredPosition) > MaxExtenderRangeWith(bu, bu.TimeUnits)) continue;
                        if (!visibleCounts.TryGetValue(bu.Id, out var counts))
                        {
                            // (sparse: a unit sees a small part of the map, and a map-sized array per enemy per think is a large object heap block)
                            counts = [];
                            foreach (var visible in bu.VisibleTiles) counts[visible] = counts.GetValueOrDefault(visible) + 1;
                            visibleCounts[bu.Id] = counts;
                        }
                        crossEnemyVision += counts.GetValueOrDefault(Map.TileIndex(pathPosition));
                    }
                }
                if (!memory.Blaster && lineOfFire && haveTimeUnitsToAttack && !shouldHaveBeenAbleToAttack && (highestDamage > 0 || specialDoorCase) && !enemyHasHighGround)
                {
                    if (MaxExtenderRangeWith(unit, unit.TimeUnits - pu.Cost.Time) >= closestEnemyDistValid || specialDoorCase || pureMelee)
                    {
                        if (crossEnemyVision > 1 || crossEnemyVision > 0 && contact) highestDamage = Math.Min(highestDamage, 1.0f);
                        if (specialDoorCase) highestDamage = 1;
                        attackScore = remainingTimeUnits * highestDamage;
                        me.AttackPotential = highestDamage;
                        if (Options.RealisticAccuracy && !specialDoorCase)
                        {
                            attackScore *= exposureMod;
                            me.AttackPotential *= exposureMod;
                        }
                        me.BestDirection = BattleGeometry.DirectionTo(pos, currentAttackDirection);
                        if (pu.PreviousPosition is { } previousStep)
                        {
                            var previousAt = NodeIndex(nodes, previousStep);
                            if (!IsPositionVisibleToEnemy(unit, previousStep) && previousAt >= 0) currLastStepCost = pu.Cost.Time - nodes[previousAt].Cost.Time;
                        }
                    }
                }
                me.LastStepCost = currLastStepCost;
                float tuDistFromTarget = TuCostToReachPosition(unit, pos, targetNodes, null, true);
                float walkToDist = myMaxTimeUnits + tuDistFromTarget;
                float visiblePath = 0;
                // Only add the visible path bonus for positions closer to the target than our current position, as otherwise we are unnecessarily prolonging the path.
                if (tuDistFromTarget < myTuDistFromTarget)
                {
                    foreach (var pathPosition in pathToEnemyPositions)
                        if (Field.HasTileSight(unit, pos, pathPosition)) visiblePath += 1;
                }
                if (!sweepMode && crossEnemyVision <= 1 && !enemyHasHighGround && haveTimeUnitsToAttack)
                {
                    if (myPosition != pos && enemyShouldBeVisible && !outOfRangeForShortRangeWeapon) directPeakScore = remainingTimeUnits;
                    else if (!pathInvolvesFalling && !cheats && (myMaxTimeUnits == unit.TimeUnits || IsNextToDoor(myTile)))
                    {
                        var viable = !Map.HasNoFloorOnly(tile);
                        if (pos.X == myPosition.X && pos.Y == myPosition.Y) viable = true;
                        else
                        {
                            foreach (var pathToEnemyPosition in pathToEnemyPositions)
                                if (pos == pathToEnemyPosition)
                                {
                                    viable = true;
                                    break;
                                }
                        }
                        if (viable)
                        {
                            var highestVisibleTiles = 0;
                            if (!aiPerformance)
                            {
                                for (var i = 0; i < 8; i++)
                                {
                                    float currentVisibleTiles = ScoreVisibleTiles(unit, VisibleTilesFrom(unit, pos, i));
                                    if (currentVisibleTiles > highestVisibleTiles)
                                    {
                                        highestVisibleTiles = (int)currentVisibleTiles;
                                        bestPeakDirectionFromPos = i;
                                    }
                                }
                                if (me.AttackPotential == 0) me.BestDirection = bestPeakDirectionFromPos;
                            }
                            if (!(bestPeakDirectionFromPos == unit.Direction || pos == myPosition))
                            {
                                if (aiPerformance)
                                {
                                    indirectPeakScore = visiblePath;
                                    me.VisibleTiles = (int)visiblePath;
                                }
                                else
                                {
                                    indirectPeakScore = highestVisibleTiles;
                                    if (visiblePath > 0) highestVisibleTiles *= 2;
                                    me.VisibleTiles = highestVisibleTiles;
                                    indirectPeakScore *= remainingTimeUnits;
                                }
                            }
                        }
                    }
                }
                float discoverThreat = 0;
                var validCover = true;
                if (aiPerformance)
                {
                    if (Map.HasNoFloorOnly(tile) && !inDoors && tileBelow >= 0 && Map.HasNoFloorOnly(tileBelow)) validCover = false;
                    var isNode = false;
                    foreach (var node in Map.Nodes)
                        if (node.Position == pos)
                        {
                            isNode = true;
                            break;
                        }
                    if (!isNode && CoverValue(unit, tile, unit, 3) == 0) validCover = false;
                }
                if (MainHandWeapon(unit) is not null && outOfRangeForShortRangeWeapon && IsPositionVisibleToEnemy(unit, pos, true)) validCover = false;
                if (!sweepMode && validCover)
                {
                    foreach (var (reachablePosition, reachableTimeUnits) in scan.EnemyReachable)
                        for (var x = 0; x < unit.ArmorSize; ++x)
                            for (var y = 0; y < unit.ArmorSize; ++y)
                            {
                                float currentThreat = reachableTimeUnits / (TileDistance(reachablePosition, pos) + 1);
                                var compare = new BattlePosition(pos.X + x, pos.Y + y, pos.Z);
                                if (currentThreat > discoverThreat && Field.HasTileSight(unit, compare, reachablePosition)) discoverThreat = currentThreat;
                            }
                    discoverThreat = Math.Max(0.0f, discoverThreat);
                    if (discoverThreat == 0)
                    {
                        if (!IsNextToDoor(tile) || contact) greatCoverScore = 100 / walkToDist;
                        else goodCoverScore = 100 / walkToDist;
                    }
                    else if (discoverThreat > 0)
                    {
                        var tieBreaker = 1 / walkToDist;
                        if (!outOfRangeForShortRangeWeapon && !pureMelee) tieBreaker *= -1;
                        if (!IsNextToDoor(tile) || contact) goodCoverScore = 100 / discoverThreat + tieBreaker;
                        else okayCoverScore = 100 / discoverThreat + tieBreaker;
                    }
                    else if (!lineOfFireBeforeFriendCheck) okayCoverScore = 100 / walkToDist;
                    if (discoverThreat == 0)
                    {
                        float highestPickupScore = 0;
                        foreach (var item in ItemsOnTile(pos))
                        {
                            var pickUpScore = AiItemPickUpScore(unit, item);
                            if (pickUpScore > myWeaponScore && pickUpScore > highestPickupScore) highestPickupScore = pickUpScore;
                        }
                        if (highestPickupScore > 0)
                        {
                            if (greatCoverScore > 0) greatCoverScore += highestPickupScore - myWeaponScore;
                            if (goodCoverScore > 0) goodCoverScore += highestPickupScore - myWeaponScore;
                            if (okayCoverScore > 0) okayCoverScore += highestPickupScore - myWeaponScore;
                        }
                    }
                }
                if ((discoverThreat == 0 || scan.ImmobileEnemies) && !contact && !pureMelee && !Map.Dangerous(tile) && Map.Fire(tile) == 0 && !IsNextToDoor(tile) &&
                    (pu.Cost.Time < memory.TimeUnitsToBreakLineOfSight || unit.Ai!.TimeUnitsWhenChecking != unit.TimeUnits))
                {
                    memory.TimeUnitsToBreakLineOfSight = pu.Cost.Time;
                    memory.EnergyToBreakLineOfSight = pu.Cost.Energy;
                    unit.Ai!.TimeUnitsWhenChecking = unit.TimeUnits;
                }
                fallbackScore = 100 / walkToDist;
                greatCoverScore /= cuddleAvoidModifier;
                goodCoverScore /= cuddleAvoidModifier;
                okayCoverScore /= cuddleAvoidModifier;
                fallbackScore /= cuddleAvoidModifier;
                var myTileDangerous = Map.Dangerous(myTile) || Map.Fire(myTile) != 0 && unit.AvoidsFire(RequiredRules);
                if (Map.Dangerous(tile) || Map.Fire(tile) != 0 && unit.AvoidsFire(RequiredRules))
                {
                    if (mindControlled && !(Map.FloorSpecialType(tile) == StartPointTile && unit.OriginalFaction == BattleFaction.Player))
                    {
                        greatCoverScore *= 10;
                        goodCoverScore *= 10;
                        okayCoverScore *= 10;
                        fallbackScore *= 10;
                    }
                    else
                    {
                        attackScore /= 2;
                        if (myTileDangerous)
                        {
                            greatCoverScore /= 10;
                            goodCoverScore /= 10;
                            okayCoverScore /= 10;
                            fallbackScore /= 10;
                        }
                        else
                        {
                            greatCoverScore = 0;
                            goodCoverScore = 0;
                            okayCoverScore = 0;
                            fallbackScore = 0;
                        }
                    }
                }
                var avoidDivider = 1.0f;
                foreach (var corpse in corpseTiles)
                    if (Field.HasTileSight(unit, pos, corpse)) avoidDivider += 1.0f;
                if (Map.HasGravLiftFloor(tile)) avoidDivider += 1.0f;
                greatCoverScore /= avoidDivider;
                goodCoverScore /= avoidDivider;
                okayCoverScore /= avoidDivider;

                var bonus = 100f;
                if (inDoors)
                {
                    var aboveArmor = Map.ArmorOf(Map.MapData(tileAbove, BattleTilePart.Floor)!);
                    if (contact) bonus += aboveArmor;
                    else bonus = (float)(bonus + Math.Max(20.0, aboveArmor / 5.0));
                }
                greatCoverScore *= bonus;
                goodCoverScore *= bonus;
                okayCoverScore *= bonus;
                // Avoid tiles from which the player can take me with them when retreating.
                if (mindControlled && Map.FloorSpecialType(tile) == StartPointTile && unit.OriginalFaction == BattleFaction.Player)
                {
                    greatCoverScore /= 10;
                    goodCoverScore /= 10;
                    okayCoverScore /= 10;
                    fallbackScore /= 10;
                }
                if (unit.Faction == unit.OriginalFaction)
                {
                    foreach (var bodyItem in ItemsOnTile(pos))
                    {
                        if (bodyItem.CorpseUnitId is { } bodyId && UnitById(bodyId) is { } body && body.Faction == unit.Faction)
                        {
                            greatCoverScore /= 2;
                            goodCoverScore /= 2;
                            okayCoverScore /= 2;
                        }
                    }
                }
                if (avoidMeleeRange)
                {
                    attackScore /= 2;
                    directPeakScore /= 10;
                    indirectPeakScore /= 10;
                }
                moveMap.Add((tile, me));
                if (attackScore > bestAttackScore)
                {
                    bestAttackScore = attackScore;
                    bestAttackPosition = pos;
                    shouldHaveLofAfterMove = realLineOfFire;
                    winnerWasSpecialDoorCase = specialDoorCase;
                    lastStepCost = currLastStepCost;
                    attackDirection = currentAttackDirection;
                }
                if (greatCoverScore > bestGreatCoverScore)
                {
                    bestGreatCoverScore = greatCoverScore;
                    bestGreatCoverPosition = pos;
                }
                if (goodCoverScore > bestGoodCoverScore)
                {
                    bestGoodCoverScore = goodCoverScore;
                    bestGoodCoverPosition = pos;
                }
                if (okayCoverScore > bestOkayCoverScore)
                {
                    bestOkayCoverScore = okayCoverScore;
                    bestOkayCoverPosition = pos;
                }
                if (directPeakScore > bestDirectPeakScore)
                {
                    bestDirectPeakScore = directPeakScore;
                    bestDirectPeakPosition = pos;
                    peakDirection = bestPeakDirectionFromPos;
                }
                if (indirectPeakScore > bestIndirectPeakScore)
                {
                    bestIndirectPeakScore = indirectPeakScore;
                    bestIndirectPeakPosition = pos;
                    peakDirection = bestPeakDirectionFromPos;
                }
                if (fallbackScore > bestFallbackScore)
                {
                    bestFallbackScore = fallbackScore;
                    bestFallbackPosition = pos;
                }
            }
            if (bestAttackPosition == myPosition) attackTimeUnits += TurnCostTowards(unit, attackDirection);
        }

        var haveTimeUnitsToAttackLater = false;
        var moveTimeUnits = TuCostToReachPosition(unit, bestAttackPosition, memory.AllPathFindingNodes);
        if (lastStepCost != 0) memory.TimeUnitsToBreakLineOfSight = lastStepCost;
        if (memory.TimeUnitsToBreakLineOfSight != -1) attackTimeUnits += memory.TimeUnitsToBreakLineOfSight;
        if (moveTimeUnits <= unit.TimeUnits - attackTimeUnits) haveTimeUnitsToAttackLater = true;
        if (bestAttackScore > 0 && !haveTimeUnitsToAttackLater && bestGreatCoverScore > 0) shouldHaveLofAfterMove = iHaveLof;
        else if (bestAttackScore > 0)
        {
            haveTimeUnitsToAttackLater = true;
            memory.TimeUnitsToBreakLineOfSight = -1;
            memory.EnergyToBreakLineOfSight = -1;
        }
        var newVisibleTilesDirect = ScoreVisibleTiles(unit, VisibleTilesFrom(unit, bestDirectPeakPosition, peakDirection));
        float bestPeekPreserveScore = -1.0f;
        var peekPreserveCompromise = myPosition;
        var indirectPeek = false;
        if (!contact && bestAttackScore <= 0)
        {
            var maxScout = 0;
            var minScout = int.MaxValue;
            var maxRemainingTimeUnits = 0;
            var minRemainingTimeUnits = myMaxTimeUnits;
            foreach (var (_, move) in moveMap)
            {
                maxScout = Math.Max(maxScout, move.VisibleTiles);
                minScout = Math.Min(minScout, move.VisibleTiles);
                maxRemainingTimeUnits = Math.Max(maxRemainingTimeUnits, move.RemainingTimeUnits);
                minRemainingTimeUnits = Math.Min(minRemainingTimeUnits, move.RemainingTimeUnits);
            }
            foreach (var (moveTile, move) in moveMap)
            {
                var scoutNorm = 1.0f;
                if (maxScout != minScout) scoutNorm = (move.VisibleTiles - minScout) / (float)(maxScout - minScout);
                var timeNorm = 1.0f;
                if (maxRemainingTimeUnits != minRemainingTimeUnits) timeNorm = (move.RemainingTimeUnits - minRemainingTimeUnits) / (float)(maxRemainingTimeUnits - minRemainingTimeUnits);
                var peekPreserveScore = scoutNorm * timeNorm;
                if (peekPreserveScore > bestPeekPreserveScore && move.VisibleTiles > 0)
                {
                    bestPeekPreserveScore = peekPreserveScore;
                    peekPreserveCompromise = Map.PositionOf(moveTile);
                    peakDirection = move.BestDirection;
                }
            }
        }
        if (bestAttackScore > 0 && haveTimeUnitsToAttackLater)
        {
            memory.AllowedToCheckAttack = true;
            travelTarget = bestAttackPosition;
        }
        else if (bestDirectPeakScore > 0 && newVisibleTilesDirect > 0 && haveTimeUnitsToAttackLater) travelTarget = bestDirectPeakPosition;
        else if (sweepMode && bestFallbackScore > 0)
        {
            travelTarget = bestFallbackPosition;
            shouldEndTurnAfterMove = true;
        }
        else if (bestPeekPreserveScore > 0 && scan.BestFriendReachable.GetValueOrDefault(peekPreserveCompromise) <= ReachValueAt(unit, peekPreserveCompromise, memory))
        {
            travelTarget = peekPreserveCompromise;
            indirectPeek = true;
        }
        else if (bestGreatCoverScore > 0)
        {
            travelTarget = bestGreatCoverPosition;
            if (!wantToPrime) shouldEndTurnAfterMove = true;
        }
        else if (bestGoodCoverScore > 0)
        {
            travelTarget = bestGoodCoverPosition;
            shouldEndTurnAfterMove = true;
        }
        else if (bestOkayCoverScore > 0)
        {
            travelTarget = bestOkayCoverPosition;
            shouldEndTurnAfterMove = true;
        }
        else if (bestFallbackScore > 0)
        {
            travelTarget = bestFallbackPosition;
            shouldEndTurnAfterMove = true;
        }

        if (travelTarget == myPosition && saveDistance)
        {
            if (wantToPrime && GrenadeFromBelt(unit) is { } grenade && PrimeGrenadeNow(unit, grenade))
            {
                action.Type = BattleActionType.Rethink;
                action.Number -= 1;
                return;
            }
            ImproveItemization(unit, myWeaponScore);
        }

        if (travelTarget != myPosition)
        {
            action.Target = FurthestToGoTowards(unit, travelTarget, memory.AllPathFindingNodes);
            action.Type = BattleActionType.Walk;
            action.Run = WantToRun(unit);
        }
        else
        {
            TryToPickUpGrenade(unit, myPosition);
            action.Target = myPosition;
            if (!scan.CheckedAttack) action.Type = BattleActionType.Rethink;
            else
            {
                action.Number -= 1;
                action.Type = BattleActionType.None;
            }
        }

        float shortestDist = 255;
        BattleUnit? unitToFaceTo = null;
        shouldHaveLofAfterMove |= winnerWasSpecialDoorCase;
        foreach (var target in _units)
        {
            if (!IsAiEnemy(unit, target) || target.IsOut) continue;
            if (!cheats && target.TileLastSpottedBy[faction] == -1) continue;
            var seenAt = target.RequiredPosition;
            if (!cheats) seenAt = CoordsOfTile(target.TileLastSpottedBy[faction]);
            var haveLof = shouldHaveLofAfterMove;
            if (Field.HasTileSight(unit, action.Target, seenAt)) haveLof = true;
            if (!cheats) haveLof = haveLof || ClearSight(unit, action.Target, seenAt);
            if (!haveLof)
            {
                var targetTile = Map.TileIndex(target.RequiredPosition);
                var origin = sight.OriginVoxel(unit, BattleActionType.None, target.RequiredPosition, BattleActionOrigin.Centre, myPosition, weaponArcs);
                haveLof = sight.CanTargetUnit(origin, targetTile, out _, unit);
                if (haveLof && Options.RealisticAccuracy && sight.AiExposure(origin, targetTile, unit) < BattleSight.AiEpsilon) haveLof = false;
            }
            if (!haveLof) continue;
            var currentDist = TileDistance(action.Target, seenAt);
            if (currentDist < shortestDist)
            {
                shortestDist = currentDist;
                unitToFaceTo = target;
            }
        }
        action.FinalFacing = -1;
        if (unitToFaceTo is not null && shouldHaveLofAfterMove)
        {
            var faceAt = cheats ? unitToFaceTo.RequiredPosition : CoordsOfTile(unitToFaceTo.TileLastSpottedBy[faction]);
            action.FinalFacing = BattleGeometry.DirectionTo(action.Target, faceAt);
            if (winnerWasSpecialDoorCase && travelTarget == myPosition)
            {
                action.Type = action.FinalFacing == unit.Direction ? BattleActionType.None : BattleActionType.Turn;
                action.Target = faceAt;
            }
        }
        else if (unitToWalkTo is not null)
        {
            var lookTarget = cheats ? unitToWalkTo.RequiredPosition : CoordsOfTile(unitToWalkTo.TileLastSpottedBy[faction]);
            var myNodes = AiPathfinder.FindReachableNodes(unit, new BattleActionCost(), true, action.Target, bam: scan.MoveType).Nodes;
            var lookAt = ClosestToGoTowards(unit, lookTarget, myNodes, action.Target);
            if (lookAt != action.Target) action.FinalFacing = BattleGeometry.DirectionTo(action.Target, lookAt);
        }
        if (indirectPeek) action.FinalFacing = peakDirection;
        if (unit.VisibleUnits.Count != 0 || contact || IsNextToDoor(myTile)) shouldEndTurnAfterMove = false;
        if (shouldEndTurnAfterMove) unit.Ai!.WantToEndTurn = true;
    }

    /// <summary>
    /// The priming of <c>brutalThink</c>: when the unit can pay the move of the grenade to its hand and the priming, it pays them and sets the fuse (to 0, so the time units are not spent for nothing).
    /// </summary>
    private bool PrimeGrenadeNow(BattleUnit unit, BattleItem grenade)
    {
        var prime = BattleActionCost.For(RequiredRules, BattleActionType.Prime, unit, grenade);
        var primeCost = prime.Time + GrenadeToHandMoveCost(grenade);
        if (primeCost > unit.TimeUnits) return false;
        unit.SpendTimeUnits(GrenadeToHandMoveCost(grenade));
        unit.SpendCost(prime);
        grenade.SetFuseTimer(0, grenade.BattleRule);
        return true;
    }

    /// <summary>
    /// <c>getReachableBy(_unit, _ranOutOfTUs, false, true)[position]</c>: the time units the unit would have left at the position by the tiles it could reach with all its time units (0 for none). The reference's
    /// <c>operator[]</c> inserts into the copy <c>getReachableBy</c> returns, so the unit's kept map is left alone.
    /// </summary>
    private int ReachValueAt(BattleUnit unit, BattlePosition position, ClassicAiMemory memory)
    {
        var reach = ReachableBy(unit, unit, out var ranOut, false, true);
        memory.RanOutOfTimeUnits |= ranOut;
        return reach.GetValueOrDefault(position);
    }
}
