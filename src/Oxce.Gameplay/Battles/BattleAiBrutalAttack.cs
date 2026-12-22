using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The brutal AI's attacks from where the unit stands (Phase 7 branch 6 S23): <c>brutalThink</c>'s first phase and what it calls, <c>brutalPsiAction</c>, <c>brutalBlaster</c> with
/// <c>requiredWayPointCount</c>, <c>brutalGrenadeAction</c>, <c>blindFire</c>, <c>grenadeThrowAction</c> and <c>tryToPickUpGrenade</c>. A helper takes the AI's unit as the first argument
/// (the reference's <c>_unit</c>) and its <see cref="ClassicAiMemory"/> where the reference reads the module's fields.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary><c>BattleUnit::aiCheatMode</c>: the option for the hostile side, 0 for the others.</summary>
    private int AiCheatModeOf(BattleUnit unit) => unit.Faction == BattleFaction.Hostile ? Options.AiCheatMode : 0;

    /// <summary>
    /// <c>brutalThink</c> from its set up of the weapon range and the sweep mode to the end of its first phase: the attack from the current tile. A unit that may check attacks (a turret, one
    /// that has damage to do from here, or a blaster, a psi amp or a melee unit whatever it did before) tries a psi attack, a blaster, then (when allowed) the sniper's choice and a grenade, and
    /// the first that sets an action is carried out (<paramref name="action"/> filled, its number counted down, a throw's prime paid, a launch's waypoints copied, a shot's kneel decided); true
    /// when it was. Otherwise the unit may not check again this think and the phases of S24 go on (false).
    /// </summary>
    internal bool BrutalThinkAttackFromHere(BattleUnit unit, BattleAiAction action, BrutalThinkScan scan)
    {
        var memory = unit.Ai!.Classic!;
        scan.WeaponRange = MaxExtenderRangeWith(unit, MaxTimeUnitsOf(unit));
        scan.SweepMode = IsLeeroyJenkins(unit) || scan.Immobile;
        unit.Charging = null;

        // Phase 1: Check if you can attack anything from where you currently are
        var attack = memory.AttackAction;
        attack.Type = BattleActionType.Rethink;
        memory.PsiAction.Type = BattleActionType.None;
        if (unit.TimeUnits == MaxTimeUnitsOf(unit))
        {
            memory.PositionAtStartOfTurn = unit.RequiredPosition;
            if (scan.DamagePotentialFromCurrentPosition == 0 && !scan.Immobile) memory.AllowedToCheckAttack = false;
        }

        if (memory.AllowedToCheckAttack || memory.Blaster || UtilityWeapon(unit, RuntimeBattleItem.PsiAmpBattleType) is not null || scan.PureMelee)
        {
            scan.CheckedAttack = true;
            if (BrutalPsiAction(unit, memory) && memory.PsiAction.Type != BattleActionType.None)
            {
                var psi = memory.PsiAction;
                action.Type = psi.Type;
                action.Target = psi.Target;
                action.Number -= 1;
                action.Weapon = psi.Weapon;
                return true;
            }
            BrutalBlaster(unit, memory);
            if (memory.AllowedToCheckAttack)
            {
                if (attack.Type == BattleActionType.Rethink) BrutalSelectSpottedUnitForSniper(unit, memory);
                if (attack.Type == BattleActionType.Rethink && memory.Grenade) BrutalGrenadeAction(unit, memory);
            }
            if (attack.Type != BattleActionType.Rethink)
            {
                action.Type = attack.Type;
                action.Target = attack.Target;
                action.Weapon = attack.Weapon;
                action.Number -= 1;
                if (action.Weapon is { } thrown && action.Type == BattleActionType.Throw && thrown.Rule.BattleType == RuntimeBattleItem.GrenadeBattleType && !thrown.FuseEnabled)
                {
                    unit.SpendCost(BattleActionCost.For(RequiredRules, BattleActionType.Prime, unit, thrown));
                    // don't just spend the time units for nothing! If we already circumvent the API anyways, we might as well actually prime the damn thing!
                    thrown.SetFuseTimer(0, thrown.BattleRule);
                    unit.SpendTimeUnits(GrenadeToHandMoveCost(thrown));
                }
                if (action.Type == BattleActionType.Launch)
                {
                    action.Waypoints.Clear();
                    action.Waypoints.AddRange(attack.Waypoints);
                }
                else if (action.Type is BattleActionType.AimedShot or BattleActionType.AutoShot)
                {
                    var time = BattleActionCost.For(RequiredRules, action.Type, unit, action.Weapon).Time;
                    var wayOut = memory.TimeUnitsToBreakLineOfSight > 0 ? memory.TimeUnitsToBreakLineOfSight + BattleUnit.KneelUpCost : 0;
                    if (unit.TimeUnits >= BattleUnit.KneelDownCost + time + wayOut) action.Kneel = AllowsKneeling(unit) && !unit.Floating;
                }
                return true;
            }
        }
        memory.AllowedToCheckAttack = false;
        return false;
    }

    /// <summary>
    /// <c>AIModule::brutalPsiAction</c>: with a psi amp and the time units for one of its actions (the way out of the enemies' sight added), the best of the amp's use, panic and mind control
    /// against every unit of size 1 within its range, in sight when it asks for it, that is a valid target (the psi mode: armed civilians only, not one that panics or is berserk): the
    /// attack's calculation, capped at 55 and scaled to 1, a panic's by the victim's morale and bravery; a mind control or a panic only for a unit that can be. The best becomes the
    /// aggro target and the psi action; false when none was chosen.
    /// </summary>
    internal bool BrutalPsiAction(BattleUnit unit, ClassicAiMemory memory)
    {
        if (UtilityWeapon(unit, RuntimeBattleItem.PsiAmpBattleType) is not { } item) return false;
        var costs = memory.PsiCosts;
        var have = false;
        for (var j = 0; j < costs.Length; j++)
        {
            SetCost(costs[j], PsiAttackTypes[j], item);
            if (memory.TimeUnitsToBreakLineOfSight > 0)
            {
                costs[j].Time += memory.TimeUnitsToBreakLineOfSight;
                costs[j].Energy += memory.EnergyToBreakLineOfSight;
            }
            if (costs[j].Time > 0) have |= costs[j].HaveTimeUnits();
        }
        var losRequired = item.BattleRule.Combat.LosRequired;

        memory.AggroTarget = null;
        if (!have) return false;
        BattleUnit? best = null;
        float highestScore = 0;
        var typeToAttack = BattleActionType.None;
        foreach (var victim in _units)
        {
            // don't target tanks; civilians must be armed to be considered psi-targets
            if (victim.ArmorSize != 1 || victim.Position is null || MainHandWeapon(victim) is null && victim.Faction == BattleFaction.Neutral || losRequired && !unit.HasVisibleUnit(victim) ||
                !BrutalValidTarget(unit, victim, true, true))
                continue;
            if (IsOutOfRange(item, DistanceSquaredBetween(unit.RequiredPosition, victim.RequiredPosition))) continue;
            // No need to use psi against units that are already panicking or mind-controlled
            if (victim.Status is BattleUnitStatus.Panicking or BattleUnitStatus.Berserk) continue;
            for (var j = 0; j < costs.Length; j++)
            {
                // can't use this attack.
                if (!costs[j].HaveTimeUnits()) continue;
                var type = costs[j].Type;
                float score = PsiAttackCalculate(new BattleAttack(type, unit, item, item), victim);
                // low chance we hit this target.
                if (score < 0) continue;
                // when we rolled a 55 or higher on our test-attempt, we are guaranteed to hit which maximizes the successMod's impact on the final score
                score = Math.Min(score, 55.0f) / 55.0f;
                // different bonus per attack.
                if (type == BattleActionType.MindControl)
                {
                    // target cannot be mind controlled
                    if (victim.UnitRule is { CanBeMindControlled: false }) continue;
                }
                else if (type == BattleActionType.Panic)
                {
                    // target cannot be panicked
                    if (victim.UnitRule is { CanPanic: false }) continue;
                    score = (float)(score * (Math.Min(victim.Morale, 110 - victim.Stats.Bravery) / 100.0));
                }
                if (score <= highestScore) continue;
                highestScore = score;
                best = victim;
                typeToAttack = type;
            }
        }
        if (best is null) return false;
        memory.AggroTarget = best;
        memory.PsiAction.Type = typeToAttack;
        memory.PsiAction.Target = best.RequiredPosition;
        memory.PsiAction.Weapon = item;
        return true;
    }

    /// <summary>
    /// <c>AIModule::requiredWayPointCount</c>: the waypoints a guided missile needs to reach the position along the cheapest way of <paramref name="nodes"/>: one, and one more at each turn of
    /// direction, change of level or break in the tile line of sight from the last waypoint's tile (the path walked back from the target); 1 for a position the nodes do not hold.
    /// </summary>
    internal int RequiredWayPointCount(BattleUnit unit, BattlePosition to, IReadOnlyList<BattleReachableNode> nodes)
    {
        var at = NodeIndex(nodes, to);
        var lastDirection = -1;
        var directionChanges = 1;
        var lastWaypoint = at >= 0 ? nodes[at].Position : default;
        while (at >= 0 && nodes[at].PreviousPosition is { } previous)
        {
            var position = nodes[at].Position;
            var direction = BattleGeometry.DirectionTo(position, previous);
            var zChange = position.Z != previous.Z;
            var losBreak = !Field.HasTileSight(unit, previous, lastWaypoint);
            if (direction != lastDirection || zChange || losBreak)
            {
                ++directionChanges;
                lastWaypoint = position;
            }
            lastDirection = direction;
            at = NodeIndex(nodes, previous);
        }
        return directionChanges;
    }

    /// <summary>
    /// What a later search of the pathfinder does to <see cref="ClassicAiMemory.AllPathFindingNodes"/>: the reference's list holds pointers into the pathfinder's nodes, so a search with no alternate start
    /// gives the nodes it visits its costs and links (a node it does not visit keeps what an earlier search gave it), and the list stays in its order. The list is rebuilt that way (a new list: the
    /// node index is kept by the list's identity); the search's index of its tiles is a scratch array kept between calls.
    /// </summary>
    internal void ApplyLaterSearch(ClassicAiMemory memory, IReadOnlyList<BattleReachableNode> search)
    {
        var visited = _laterSearchIndexOfTile ??= Enumerable.Repeat(-1, Map.TileCount).ToArray();
        for (var i = 0; i < search.Count; i++) visited[Map.TileIndex(search[i].Position)] = i;
        var old = memory.AllPathFindingNodes;
        var changed = new BattleReachableNode[old.Count];
        for (var i = 0; i < old.Count; i++)
        {
            var index = Contains(old[i].Position) ? visited[Map.TileIndex(old[i].Position)] : -1;
            changed[i] = index >= 0 ? search[index] : old[i];
        }
        for (var i = 0; i < search.Count; i++) visited[Map.TileIndex(search[i].Position)] = -1;
        memory.AllPathFindingNodes = changed;
    }

    private int[]? _laterSearchIndexOfTile;

    /// <summary>The tiles a guided missile could reach on its way to the target, from the unit, with the whole map searched (the reference's search with a missile target); the list of the unit's own nodes follows it.</summary>
    private IReadOnlyList<BattleReachableNode> MissileNodes(BattleUnit unit, ClassicAiMemory memory, BattleUnit target)
    {
        var nodes = AiPathfinder.FindReachableNodes(unit, new BattleActionCost(), true, missileTarget: target).Nodes;
        ApplyLaterSearch(memory, nodes);
        return nodes;
    }

    /// <summary>
    /// <c>AIModule::brutalBlaster</c>: a unit with a launcher that holds waypoints (the special firearm too) and the time units for a launch (the way out added) picks, among the valid targets (the
    /// move mode) whose tile a missile's path reaches in no more waypoints than the weapon holds, the first whose blast is worth something (the loop ends at the first such target). A unit whose AI cheats (mode 0 and over) may also
    /// fire blind at a tile it saw an enemy on within a turn, when the blast is worth nothing less. The attack is a launch, its waypoints the corners of the missile's path, the last the target's tile
    /// (when the weapon holds more than the path needs), the first its target; one that needs more than the weapon holds, a launch that is not affordable or a way that does not exist is a rethink, a target
    /// on a start point is not bombed. A blind launch clears the remembered tile. A launcher with no ammunition for the launch has no target (the reference would crash).
    /// </summary>
    internal void BrutalBlaster(BattleUnit unit, ClassicAiMemory memory)
    {
        var attack = memory.AttackAction;
        if (SpecialWeapon(unit, RuntimeBattleItem.FirearmBattleType) is { } special && CurrentWaypoints(special) != 0)
        {
            if (!memory.Blaster) attack.Weapon = special;
            memory.Blaster = true;
        }
        if (!memory.Blaster) return;
        var weapon = attack.Weapon!;
        var cost = memory.CostLaunch;
        SetCost(cost, BattleActionType.Launch, weapon);
        if (memory.TimeUnitsToBreakLineOfSight > 0)
        {
            cost.Time += memory.TimeUnitsToBreakLineOfSight;
            cost.Energy += memory.EnergyToBreakLineOfSight;
        }
        var maxWaypoints = CurrentWaypoints(weapon);
        if (maxWaypoints == -1) maxWaypoints = int.MaxValue;
        // cannot make a launcher attack - consider some other behaviour, like running away, or standing motionless.
        if (!cost.HaveTimeUnits()) return;
        var launchIndex = ActionIndex(BattleActionType.Launch)!.Value;
        memory.AggroTarget = null;
        float highestScore = 0;
        foreach (var other in _units)
        {
            if (memory.AggroTarget is not null) break;
            if (other.IsOut || !BrutalValidTarget(unit, other, true, true)) continue;
            var path = MissileNodes(unit, memory, other);
            if (NodeIndex(path, other.RequiredPosition) >= 0 && RequiredWayPointCount(unit, other.RequiredPosition, path) <= maxWaypoints &&
                AmmoForActionWithMessage(weapon, launchIndex, out _, out _) is { } ammo)
            {
                var score = BrutalExplosiveEfficacy(other.RequiredPosition, unit, ExplosionRadius(ammo, new BattleAttack(BattleActionType.Launch, unit, weapon, ammo)), false);
                if (score > highestScore)
                {
                    highestScore = score;
                    memory.AggroTarget = other;
                }
            }
        }
        // consider blind-blastering too
        var blindMode = false;
        BattlePosition blindTarget = default;
        var faction = (int)unit.Faction;
        if (memory.AggroTarget is null && AiCheatModeOf(unit) >= 0)
        {
            foreach (var other in _units)
            {
                if (memory.AggroTarget is not null) break;
                if (other.TileLastSpottedForBlindShotBy[faction] == -1) continue;
                if (other.IsOut || !IsAiEnemy(unit, other) || BrutalValidTarget(unit, other, true, true) || other.TurnsSinceSeenBy[faction] >= 2) continue;
                var targetPosition = CoordsOfTile(other.TileLastSpottedForBlindShotBy[faction]);
                var path = MissileNodes(unit, memory, other);
                if (NodeIndex(path, targetPosition) < 0 || RequiredWayPointCount(unit, targetPosition, path) > maxWaypoints ||
                    AmmoForActionWithMessage(weapon, launchIndex, out _, out _) is not { } ammo)
                    continue;
                var score = BrutalExplosiveEfficacy(targetPosition, unit, ExplosionRadius(ammo, new BattleAttack(BattleActionType.Launch, unit, weapon, ammo)), false);
                // for blind-fire an efficacy of 0 is good enough
                if (score < highestScore) continue;
                highestScore = score;
                memory.AggroTarget = other;
                blindMode = true;
                blindTarget = targetPosition;
            }
        }
        if (memory.AggroTarget is not { } aggro) return;

        var missilePaths = MissileNodes(unit, memory, aggro);
        attack.Type = BattleActionType.Launch;
        SetCost(cost, BattleActionType.Launch, weapon);
        if (!cost.HaveTimeUnits())
        {
            attack.Type = BattleActionType.Rethink;
            return;
        }
        attack.Waypoints.Clear();
        var target = blindMode ? blindTarget : aggro.RequiredPosition;
        if (!Options.IgnoreDelay && Contains(target) && Map.FloorSpecialType(Map.TileIndex(target)) == StartPointTile)
        {
            // aborted out of pity: the reference returns with the launch's type and no waypoints (a crash for the launch that follows); here it is a rethink (ADR 0042).
            attack.Type = BattleActionType.Rethink;
            return;
        }
        var at = NodeIndex(missilePaths, target);
        if (at < 0)
        {
            attack.Type = BattleActionType.Rethink;
            return;
        }
        var unlimited = CurrentWaypoints(weapon) == -1;
        var lastDirection = -1;
        // The reference pushes at the front of a list: the waypoints are gathered from the target back and put in order of the walk.
        var waypoints = new List<BattlePosition>();
        while (missilePaths[at].PreviousPosition is { } previous)
        {
            var node = missilePaths[at];
            var direction = BattleGeometry.DirectionTo(node.Position, previous);
            var waypoint = node.Position;
            var waypointTile = Map.TileIndex(waypoint);
            if (unlimited && Map.MapData(waypointTile, BattleTilePart.ObjectPart) is not null)
            {
                var above = waypoint with { Z = waypoint.Z + 1 };
                // (Tile::hasNoFloor() is called without a save here: the tile's own floor only.)
                if (Contains(above) && Map.MapData(Map.TileIndex(above), BattleTilePart.ObjectPart) is null && Map.HasNoFloorOnly(Map.TileIndex(above))) waypoint = above;
            }
            var zChange = waypoint.Z != previous.Z;
            var losBreak = waypoints.Count != 0 && !Field.HasTileSight(unit, previous, waypoints[^1]);
            // If we have unlimited way-points for our blaster, we might as well put a way-point on every single node along the path
            if (unlimited || direction != lastDirection || zChange || losBreak) waypoints.Add(waypoint);
            lastDirection = direction;
            at = NodeIndex(missilePaths, previous);
        }
        waypoints.Reverse();
        if (waypoints.Count < maxWaypoints) waypoints.Add(target);
        attack.Waypoints.AddRange(waypoints);
        // The list is never empty here: a target with no previous node (the unit's own tile) still gets the target pushed, as the weapon holds at least one waypoint.
        attack.Target = waypoints[0];
        if (waypoints.Count > maxWaypoints) attack.Type = BattleActionType.Rethink;
        else if (blindMode) aggro.TileLastSpottedForBlindShotBy[faction] = -1;
    }

    /// <summary>
    /// <c>AIModule::brutalGrenadeAction</c>: a unit with a grenade on its belt (the primed one counts; an unprimed one costs the take and the priming too) looks, around each valid target (the move
    /// mode) not on a tile already thrown at, for the tile within the blast's radius on the target's level that it can pay a throw to (the turn towards it added) and that the arc reaches, whose
    /// blast is worth the most. A unit whose AI cheats (mode above 0) that finds none, while it is eager to be rid of its primed grenade (urgency above 1), throws at the farthest tile where it
    /// saw an enemy within a turn (the blast not a loss) it can reach. The throw becomes the attack, the unit no ranged or melee attacker, and the aggro target forgets where it was seen.
    /// </summary>
    internal void BrutalGrenadeAction(BattleUnit unit, ClassicAiMemory memory)
    {
        // do we have a grenade on our belt?
        if (GrenadeFromBelt(unit) is not { } grenade) return;
        var cost = new BattleActionCost(unit);
        SetThrowCost(cost, unit, grenade);
        var radius = ExplosionRadius(grenade, new BattleAttack(BattleActionType.Throw, unit, grenade));
        BattlePosition bestPosition = default;
        float bestScore = 0;
        var timeBefore = cost.Time;
        var throwAction = new BattleAimAction(unit, BattleActionType.Throw, grenade, default);
        foreach (var target in _units)
        {
            if (target.IsOut || !BrutalValidTarget(unit, target, true)) continue;
            var targetPosition = target.RequiredPosition;
            // We don't want to nade someone who's already been naded
            if (target.Position is not null && Map.Dangerous(Map.TileIndex(targetPosition))) continue;
            for (var x = 0; x < Map.Width; ++x)
            {
                for (var y = 0; y < Map.Length; ++y)
                {
                    var position = new BattlePosition(x, y, targetPosition.Z);
                    if (Distance2d(position, targetPosition) > radius) continue;
                    // take into account we might have to turn towards our target
                    cost.Time = timeBefore + TurnCostTowards(unit, position);
                    // do we have enough time units to prime and throw the grenade?
                    if (!cost.HaveTimeUnits()) continue;
                    throwAction.Target = position;
                    if (!ValidateArcingShot(throwAction)) continue;
                    var efficacy = BrutalExplosiveEfficacy(position, unit, radius, true, true);
                    if (efficacy <= bestScore) continue;
                    bestPosition = position;
                    bestScore = efficacy;
                }
            }
        }
        if (AiCheatModeOf(unit) > 0 && bestScore == 0 && GrenadeRiddingUrgency(unit, memory) > 1)
        {
            foreach (var target in _units)
            {
                if (target.IsOut || !IsAiEnemy(unit, target) || target.TurnsSinceSeenBy[(int)unit.Faction] > 1) continue;
                var blindTile = target.TileLastSpottedForBlindShotBy[(int)unit.Faction];
                if (blindTile == -1) continue;
                var position = CoordsOfTile(blindTile);
                if (Map.Dangerous(blindTile)) continue;
                cost.Time = timeBefore + TurnCostTowards(unit, position);
                if (!cost.HaveTimeUnits()) continue;
                throwAction.Target = position;
                if (!ValidateArcingShot(throwAction)) continue;
                if (BrutalExplosiveEfficacy(position, unit, radius, true, true) < 0) continue;
                var score = TileDistance(position, unit.RequiredPosition);
                if (score <= bestScore) continue;
                bestScore = score;
                bestPosition = position;
                memory.AggroTarget = target;
            }
        }
        if (bestScore <= 0) return;
        if (memory.AggroTarget is { } forgotten) forgotten.TileLastSpottedForBlindShotBy[(int)unit.Faction] = -1;
        var attack = memory.AttackAction;
        attack.Weapon = grenade;
        attack.Target = bestPosition;
        attack.Type = BattleActionType.Throw;
        memory.Rifle = false;
        memory.Melee = false;
    }

    /// <summary>
    /// <c>AIModule::blindFire</c> (the reference never calls it): for each enemy the unit's side no longer sees (not a valid target, a unit it remembers the tile of) and each weapon the unit holds
    /// (the hands', the melee utility weapon, the special firearm, the grenade from the belt), the mode <see cref="BrutalExtendedFireModeChoice"/> picks with no line of fire checked, aimed at the
    /// remembered tile; of these the one whose target stands nearest (five times as far when it was thrown at) becomes the attack, and the remembered tile is cleared. With none the attack is a rethink
    /// with the main hand weapon and no aggro target.
    /// </summary>
    internal void BlindFire(BattleUnit unit, ClassicAiMemory memory)
    {
        var attack = memory.AttackAction;
        var faction = (int)unit.Faction;
        var costThrow = memory.CostThrow;
        // We know we have a grenade, now we need to know if we have the time units to throw it
        costThrow.Type = BattleActionType.Throw;
        costThrow.Weapon = GrenadeFromBelt(unit);
        costThrow.UpdateTimeUnits(RequiredRules);
        if (costThrow.Weapon is { FuseEnabled: false } belt)
        {
            // Vanilla time units for the AI picking up a grenade from the belt.
            costThrow.Time += GrenadeToHandMoveCost(belt);
            AddCost(costThrow, unit.ActionCost(belt.BattleRule.ActionCosts, BattleActionType.Prime));
        }

        var weapons = new List<BattleItem>(5);
        if (HandWeapon(unit, RightHand) is { } right) weapons.Add(right);
        if (HandWeapon(unit, LeftHand) is { } left) weapons.Add(left);
        if (UtilityWeapon(unit, RuntimeBattleItem.MeleeBattleType) is { } melee) weapons.Add(melee);
        if (SpecialWeapon(unit, RuntimeBattleItem.FirearmBattleType) is { } special) weapons.Add(special);
        if (GrenadeFromBelt(unit) is { } grenade) weapons.Add(grenade);

        var spotted = new List<(BattleUnit Target, BattleActionType Type, BattleItem? Weapon)>();
        foreach (var other in _units)
        {
            if (other.TileLastSpottedForBlindShotBy[faction] == -1) continue;
            if (other.IsOut || !IsAiEnemy(unit, other) || BrutalValidTarget(unit, other, true)) continue;
            // Determine which firing mode to use based on how many hits we expect per turn and the unit's intelligence/aggression
            memory.AggroTarget = other;
            attack.Type = BattleActionType.Rethink;
            attack.Target = CoordsOfTile(other.TileLastSpottedForBlindShotBy[faction]);
            foreach (var weapon in weapons)
            {
                // Get the time unit costs for each available attack type
                attack.Weapon = weapon;
                SetCost(memory.CostAuto, BattleActionType.AutoShot, weapon);
                SetCost(memory.CostSnap, BattleActionType.SnapShot, weapon);
                SetCost(memory.CostAimed, BattleActionType.AimedShot, weapon);
                SetCost(memory.CostMelee, BattleActionType.Hit, weapon);
                BrutalExtendedFireModeChoice(unit, memory, memory.CostAuto, memory.CostSnap, memory.CostAimed, costThrow, memory.CostMelee, false, 0);
                if (attack.Type != BattleActionType.Rethink) spotted.Add((other, attack.Type, attack.Weapon));
            }
        }

        // Now that we have a list of valid targets, pick one and return.
        if (spotted.Count != 0)
        {
            float closest = 255;
            foreach (var (target, type, weapon) in spotted)
            {
                var distance = TileDistance(target.RequiredPosition, unit.RequiredPosition);
                // deprioritize naded targets but don't ignore them completely
                if (Map.Dangerous(Map.TileIndex(target.RequiredPosition))) distance *= 5;
                if (distance >= closest) continue;
                closest = distance;
                memory.AggroTarget = target;
                attack.Type = type;
                attack.Weapon = weapon;
                attack.Target = CoordsOfTile(target.TileLastSpottedForBlindShotBy[faction]);
            }
            // we blindFire only once per target, so doing so clears up the remembered position:
            if (memory.AggroTarget is { } aggro) aggro.TileLastSpottedForBlindShotBy[faction] = -1;
        }
        else
        {
            // Make sure we reset anything we might have changed while testing for targets
            memory.AggroTarget = null;
            attack.Type = BattleActionType.Rethink;
            attack.Weapon = MainHandWeapon(unit, false);
        }
    }

    /// <summary><c>AIModule::grenadeThrowAction</c>: a throw at the position of the grenade on the unit's belt when its fuse is set; none otherwise.</summary>
    internal BattleAimAction? GrenadeThrowAction(BattleUnit unit, BattlePosition position) =>
        GrenadeFromBelt(unit) is { FuseEnabled: true } grenade ? new BattleAimAction(unit, BattleActionType.Throw, grenade, position) : null;

    /// <summary>
    /// <c>AIModule::tryToPickUpGrenade</c>: a unit with an inventory takes every item lying on the tile whose fuse is set and that is an inventory item (as <c>takeItemFromGround</c> does). The
    /// reference walks the tile's list while taking from it (undefined behavior); the items are taken in the order they lay.
    /// </summary>
    internal void TryToPickUpGrenade(BattleUnit unit, BattlePosition position)
    {
        if (!ArmorOf(unit).HasInventory) return;
        foreach (var item in ItemsOnTile(position).ToArray())
        {
            if (item.FuseEnabled && item.BattleRule.IsInventoryItem) TakeItemFromGround(unit, item);
        }
    }
}
