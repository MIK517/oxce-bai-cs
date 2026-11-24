using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The attacks <c>AIModule::setupAttack</c> chooses between (S19 and S20): the psi attack, the blaster's waypoints, the sniper shot, the choice between melee and ranged, the grenade, the
/// melee attack and the projectile. Each reads and fills the unit's <see cref="ClassicAiMemory"/> (its attack and psi actions).
/// </summary>
internal interface IClassicAiAttacks
{
    /// <summary><c>psiAction</c> (S20): true when the unit will make a psi attack this turn.</summary>
    bool PsiAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory);

    /// <summary><c>wayPointAction</c> (S19b).</summary>
    void WayPointAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory);

    /// <summary><c>sniperAction</c> (S19): true when it chose an attack.</summary>
    bool SniperAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory);

    /// <summary><c>selectMeleeOrRanged</c> (S19).</summary>
    void SelectMeleeOrRanged(BattleState battle, BattleUnit unit, ClassicAiMemory memory);

    /// <summary><c>grenadeAction</c> (S19).</summary>
    void GrenadeAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory);

    /// <summary><c>meleeAction</c> (S19).</summary>
    void MeleeAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory);

    /// <summary><c>projectileAction</c> (S19).</summary>
    void ProjectileAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory);
}

/// <summary>The default seam with no attacks behind it (the pre-S19 fake; <see cref="ClassicAiAttacks"/> is the real one): a decider built on this refuses at its first attack, so none is installed in a running game.</summary>
internal sealed class UnportedClassicAiAttacks : IClassicAiAttacks
{
    private static NotSupportedException Refuse(string name) =>
        new($"The classic AI's {name} has no implementation behind this seam; the decider is not installed in a running game.");

    public bool PsiAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw Refuse("psiAction");

    public void WayPointAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw Refuse("wayPointAction");

    public bool SniperAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw Refuse("sniperAction");

    public void SelectMeleeOrRanged(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw Refuse("selectMeleeOrRanged");

    public void GrenadeAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw Refuse("grenadeAction");

    public void MeleeAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw Refuse("meleeAction");

    public void ProjectileAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw Refuse("projectileAction");
}

/// <summary>The classic AI's moves (S18): <c>setupEscape</c>, <c>setupAmbush</c>, <c>setupAttack</c>, <c>setupPatrol</c> and <c>findFirePoint</c>, each in <see cref="BattleState"/>.</summary>
internal sealed class ClassicAiMoves(IClassicAiAttacks attacks) : IClassicAiMoves
{
    public void SetupEscape(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => battle.SetupEscape(unit, memory);

    public void SetupAmbush(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => battle.SetupAmbush(unit, memory);

    public void SetupAttack(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => battle.SetupAttack(unit, memory, attacks);

    public void SetupPatrol(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => battle.SetupPatrol(unit, memory);

    public bool FindFirePoint(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => battle.FindFirePoint(unit, memory);
}

internal sealed partial class BattleState
{
    private const int TileSearchSide = 11;
    private const int TileSearchCount = TileSearchSide * TileSearchSide;
    private readonly List<int> _patrolCandidates = [];

    /// <summary>The offsets of <c>SavedBattleGame::_tileSearch</c> (11x11 around a unit, x then y by index).</summary>
    private static int TileSearchX(int index) => index % TileSearchSide - TileSearchSide / 2;

    private static int TileSearchY(int index) => index / TileSearchSide - TileSearchSide / 2;

    /// <summary><c>SavedBattleGame::getTileSearch</c> copied and shuffled (<c>RNG::shuffle</c>): the 11x11 offsets around a unit in a random order, as indices into <see cref="TileSearchX"/>.</summary>
    private int[] ShuffledTileSearch(ClassicAiMemory memory)
    {
        var order = memory.TileSearchOrder;
        for (var i = 0; i < order.Length; i++) order[i] = i;
        for (var i = order.Length - 1; i > 0; i--)
        {
            var j = Random.NextInclusive(0, i);
            (order[i], order[j]) = (order[j], order[i]);
        }
        return order;
    }

    /// <summary>TileEngine::faceWindow: the direction of a see-through wall at the position, or -1.</summary>
    internal int FaceWindow(BattlePosition position)
    {
        bool Window(BattlePosition at, BattleTilePart part) => Map.Contains(at) && Map.MapData(Map.TileIndex(at), part) is { } data && data.Block(1) == 0;
        if (Window(position, BattleTilePart.NorthWall)) return 0;
        if (Window(position with { X = position.X + 1 }, BattleTilePart.WestWall)) return 2;
        if (Window(position with { Y = position.Y + 1 }, BattleTilePart.NorthWall)) return 4;
        if (Window(position, BattleTilePart.WestWall)) return 6;
        return -1;
    }

    /// <summary>The voxel a unit shoots from when it stands at a position: the tile's centre, the unit's top less its eyes and a rifle's four.</summary>
    private BattlePosition RifleOriginAt(BattleUnit unit, BattlePosition position) =>
        new(position.X * BattleGeometry.VoxelsPerTile + 8, position.Y * BattleGeometry.VoxelsPerTile + 8,
            position.Z * BattleGeometry.VoxelsPerLevel + unit.HeightOf(RequiredRules) + unit.FloatHeightOf(RequiredRules) - Map.TerrainLevel(Map.TileIndex(position)) - 4);

    /// <summary>
    /// <c>AIModule::setupEscape</c>: the best tile to withdraw to among the last cover, the 11x11 square around the unit in random order and then random tiles anywhere near, scored by
    /// the distance from the nearest target, the units that would see it, fire and danger; the search stops at the first score above 100 and only reachable tiles count. No tile at all
    /// leaves the action a rethink. The unit's last cover (<c>lastCover</c>) is never set by the reference, so its branch is not carried.
    /// </summary>
    internal void SetupEscape(BattleUnit unit, ClassicAiMemory memory)
    {
        const int exposurePenalty = 10, firePenalty = 40, systematic = 100, desperate = 110, fastPass = 100, currentTilePreference = 15;
        var escape = memory.EscapeAction;
        var position = unit.RequiredPosition;
        var spottingMe = AiSpottingUnits(unit, position);
        SelectNearestTarget(unit, memory);
        memory.EscapeTimeUnits = 0;
        var aggro = memory.AggroTarget;
        var dist = aggro is null ? 0 : Distance2d(position, aggro.RequiredPosition);
        var bestTileScore = -100000;
        var bestTile = new BattlePosition(0, 0, 0);
        var run = false;
        var canRun = RuntimeBattleArmor.Allows(ArmorOf(unit).AllowsRunning, false);
        var search = ShuffledTileSearch(memory);
        var pathfinder = memory.Pathfinder ??= new BattlePathfinder(this, RequiredRules);
        var tries = -1;
        var coverFound = false;
        while (tries < 150 && !coverFound)
        {
            var target = position;
            escape.Run = canRun && (tries & 1) != 0;
            var score = 0;
            // The first try stays where we are (the reference continues to the last cover, which it never sets).
            if (tries is >= 0 and < 121)
            {
                // Looking for cover.
                target = target with { X = target.X + TileSearchX(search[tries]), Y = target.Y + TileSearchY(search[tries]) };
                score = systematic;
                if (target == position)
                {
                    if (spottingMe > 0) target = target with { X = target.X + Random.NextInclusive(-20, 20), Y = target.Y + Random.NextInclusive(-20, 20) };
                    else score += currentTilePreference;
                }
            }
            else if (tries >= 121)
            {
                score = desperate;
                target = new BattlePosition(position.X + Random.NextInclusive(-10, 10), position.Y + Random.NextInclusive(-10, 10), position.Z + Random.NextInclusive(-1, 1));
                if (target.Z < 0) target = target with { Z = 0 };
                else if (target.Z >= Map.Height) target = target with { Z = position.Z };
            }
            escape.Target = target;
            tries++;

            var onMap = Contains(target);
            var distanceFromTarget = aggro is null ? 0 : Distance2d(aggro.RequiredPosition, target);
            if (dist >= distanceFromTarget) score -= (distanceFromTarget - dist) * 10;
            else score += (distanceFromTarget - dist) * 10;
            if (!onMap) score = -100001; // No, you cannot quit the battlefield by running off the map.
            else
            {
                var tile = Map.TileIndex(target);
                // Just ignore unreachable tiles.
                if (!ListContains(memory.Reachable, tile)) continue;
                var spotters = AiSpottingUnits(unit, target);
                if (memory.SpottingEnemies != 0 || spotters != 0)
                {
                    // That is for giving away our position.
                    if (memory.SpottingEnemies <= spotters) score -= (1 + spotters - memory.SpottingEnemies) * exposurePenalty;
                    else score += (memory.SpottingEnemies - spotters) * exposurePenalty;
                }
                if (Map.Dangerous(tile)) score -= systematic;
                if (Map.Fire(tile) != 0) score -= firePenalty;
            }

            if (onMap && score > bestTileScore)
            {
                // The time units to the tile.
                pathfinder.Calculate(unit, target, escape.Run ? BattleActionMove.Run : BattleActionMove.Normal);
                if (target == position || pathfinder.StartDirection != -1)
                {
                    bestTileScore = score;
                    bestTile = target;
                    run = escape.Run;
                    memory.EscapeTimeUnits = target == position ? 1 : pathfinder.TotalTimeUnitCost;
                }
                pathfinder.AbortPath();
                if (bestTileScore > fastPass) coverFound = true; // Good enough, go.
            }
        }
        escape.Target = bestTile;
        escape.Run = run;
        // No tile at all: do something, just do not look dumbstruck.
        escape.Type = bestTileScore <= -100000 ? BattleActionType.Rethink : BattleActionType.Walk;
    }

    /// <summary>
    /// <c>AIModule::setupAmbush</c>: of the nodes within ten tiles on the unit's level that it can reach and the nearest known enemy cannot see (nor can any spotter), but which that enemy can walk
    /// to, the one with the best score (100 less the time units to walk there, 25 more behind a window; the first above 80 is taken); the unit will face where it expects the enemy to appear
    /// first, found by walking the enemy along its path in thought. No node leaves the action a rethink and no time units.
    /// </summary>
    internal void SetupAmbush(BattleUnit unit, ClassicAiMemory memory)
    {
        const int systematic = 100, coverBonus = 25, fastPass = 80;
        var ambush = memory.AmbushAction;
        ambush.Type = BattleActionType.Rethink;
        var bestScore = 0;
        memory.AmbushTimeUnits = 0;
        if (!SelectClosestKnownEnemy(unit, memory)) return;
        var aggro = memory.AggroTarget!;
        var sight = Sight();
        var origin = sight.SightOriginVoxel(aggro);
        var position = unit.RequiredPosition;
        var pathfinder = memory.Pathfinder ??= new BattlePathfinder(this, RequiredRules);
        var path = memory.PathBuffer;
        path.Clear();
        // Node positions give map makers a good degree of control over how the units use the environment.
        foreach (var node in Map.Nodes)
        {
            if (node.IsDummy) continue;
            var nodePosition = node.Position;
            if (!Contains(nodePosition) || Distance2d(nodePosition, position) > 10 || nodePosition.Z != position.Z) continue;
            var tile = Map.TileIndex(nodePosition);
            if (Map.Dangerous(tile) || !ListContains(memory.ReachableWithAttack, tile)) continue;
            // Make sure we cannot be seen here.
            if (sight.CanTargetUnit(origin, tile, out _, aggro, unit) || AiSpottingUnits(unit, nodePosition) != 0) continue;
            pathfinder.Calculate(unit, nodePosition, BattleActionMove.Normal);
            var ambushTimeUnits = pathfinder.TotalTimeUnitCost;
            // Make sure we can move here.
            if (pathfinder.StartDirection == -1) continue;
            var score = systematic - ambushTimeUnits;
            // Make sure our enemy can reach here too.
            pathfinder.Calculate(aggro, nodePosition, BattleActionMove.Normal);
            if (pathfinder.StartDirection == -1) continue;
            // Ideally we would be behind some cover, like a window or a low wall.
            if (FaceWindow(nodePosition) != -1) score += coverBonus;
            if (score <= bestScore) continue;
            pathfinder.CopyPathTo(path);
            bestScore = score;
            memory.AmbushTimeUnits = nodePosition == position ? 1 : ambushTimeUnits;
            ambush.Target = nodePosition;
            if (bestScore > fastPass) break;
        }

        if (bestScore <= 0) return;
        ambush.Type = BattleActionType.Walk;
        // 4 below the unit's top: 2 is the eyes and 2 below that the rifle.
        origin = RifleOriginAt(unit, ambush.Target);
        var current = aggro.RequiredPosition;
        // Hypothetically walk the target through the path.
        for (var tries = path.Count; tries > 0; tries--)
        {
            var direction = path[^1];
            path.RemoveAt(path.Count - 1);
            current = pathfinder.GetTuCost(current, direction, aggro, BattleActionMove.Normal).Position;
            // Do a virtual fire calculation: if we can virtually fire at the hypothetical target, we know which way to face.
            if (Contains(current) && sight.CanTargetUnit(origin, Map.TileIndex(current), out _, unit, aggro))
            {
                ambush.FinalFacing = BattleGeometry.DirectionTo(ambush.Target, current);
                break;
            }
        }
    }

    /// <summary>
    /// <c>AIModule::setupAttack</c>: a psi attack (it ends the setup at once), the blaster's waypoints or a sniper shot for the enemies it knows of, then for the enemies it sees the
    /// choice of melee or ranged, a grenade, a melee attack and a shot; when none is set up and its side is spotted (or it feels lucky) it looks for a fire point.
    /// </summary>
    internal void SetupAttack(BattleUnit unit, ClassicAiMemory memory, IClassicAiAttacks attacks)
    {
        memory.AttackAction.Type = BattleActionType.Rethink;
        memory.PsiAction.Type = BattleActionType.None;
        var sniperAttack = false;
        // If enemies are known to us but not necessarily visible, we can attack them with a blaster launcher or psi or a sniper attack.
        if (memory.KnownEnemies != 0)
        {
            // The unit will make a psionic attack this turn: save some time with other calculations.
            if (attacks.PsiAction(this, unit, memory)) return;
            if (memory.Blaster) attacks.WayPointAction(this, unit, memory);
            // Soldiers under mind control lack unit rules. Do not always act on spotter information unless the modder says so.
            else if (unit.UnitRule is { } rule && RandomPercent(rule.SniperPercentage)) sniperAttack = attacks.SniperAction(this, unit, memory);
        }

        // If we can see someone, that makes them a viable target for regular attacks (skipped when the sniper action chose an attack).
        if (!sniperAttack && SelectNearestTarget(unit, memory) != 0)
        {
            // If we have both types of weapon, make a determination on which to use.
            if (memory.Melee && memory.Rifle) attacks.SelectMeleeOrRanged(this, unit, memory);
            if (memory.Grenade) attacks.GrenadeAction(this, unit, memory);
            if (memory.Melee) attacks.MeleeAction(this, unit, memory);
            if (memory.Rifle) attacks.ProjectileAction(this, unit, memory);
        }

        if (memory.AttackAction.Type != BattleActionType.Rethink) return;
        // If enemies can see us, or if we are feeling lucky, we can try to spot the enemy.
        if (memory.SpottingEnemies != 0 || unit.Aggression < Random.NextInclusive(0, 3)) FindFirePoint(unit, memory);
    }

    /// <summary>
    /// <c>AIModule::findFirePoint</c>: of the tiles within five of the unit in random order that it can reach with its attack kept back, the first it can walk to and shoot the nearest known
    /// enemy from, scored 100 less ten per spotter, plus the time units left on arrival and ten for a spot outside the enemy's view sector (and, with the mod's extended choice, scaled by
    /// closeness for a weapon out of range); above 125 is taken at once and above 70 is a fire point (the attack becomes a walk there, facing the enemy).
    /// </summary>
    internal bool FindFirePoint(BattleUnit unit, ClassicAiMemory memory)
    {
        if (!SelectClosestKnownEnemy(unit, memory)) return false;
        const int systematic = 100, fastPass = 125;
        var aggro = memory.AggroTarget!;
        var attack = memory.AttackAction;
        var search = ShuffledTileSearch(memory);
        var waitIfOutsideWeaponRange = WaitsOutsideWeaponRange(unit);
        var extended = RequiredRules.Campaign.Combat.AiExtendedFireModeChoice;
        var sight = Sight();
        var pathfinder = memory.Pathfinder ??= new BattlePathfinder(this, RequiredRules);
        var position = unit.RequiredPosition;
        var aggroTile = Map.TileIndex(aggro.RequiredPosition);
        var bestScore = 0;
        attack.Type = BattleActionType.Rethink;
        foreach (var index in search)
        {
            var pos = new BattlePosition(position.X + TileSearchX(index), position.Y + TileSearchY(index), position.Z);
            if (!Contains(pos) || !ListContains(memory.ReachableWithAttack, Map.TileIndex(pos))) continue;
            if (!sight.CanTargetUnit(RifleOriginAt(unit, pos), aggroTile, out _, unit)) continue;
            pathfinder.Calculate(unit, pos, BattleActionMove.Normal);
            // Can move here.
            if (pathfinder.StartDirection == -1) continue;
            var score = systematic - AiSpottingUnits(unit, pos) * 10;
            score += unit.TimeUnits - pathfinder.TotalTimeUnitCost;
            if (!aggro.CheckViewSector(pos)) score += 10;
            // Extended behaviour: with a limited-range weapon, the score rises for getting closer to the target and falls for further.
            if (!waitIfOutsideWeaponRange && extended)
            {
                var distanceSquared = DistanceSquaredBetween(position, aggro.RequiredPosition);
                var distanceToTarget = (int)Math.Ceiling(Math.Sqrt((float)distanceSquared));
                if (attack.Weapon is { } weapon && IsOutOfRange(weapon, distanceSquared))
                {
                    var proposed = Math.Max(Distance2d(pos, aggro.RequiredPosition), 1);
                    score = score * distanceToTarget / proposed;
                }
            }
            if (score <= bestScore) continue;
            bestScore = score;
            attack.Target = pos;
            attack.FinalFacing = BattleGeometry.DirectionTo(pos, aggro.RequiredPosition);
            if (score > fastPass) break;
        }
        if (bestScore <= 70) return false;
        attack.Type = BattleActionType.Walk;
        return true;
    }

    /// <summary>
    /// <c>AIModule::setupPatrol</c>: a unit that reached its node frees it, takes it as where it came from and peeks through a window; a unit with no node starts from the nearest on its level
    /// that fits it; then up to five tries at a node to walk to. In a base defense a small hostile unit with a snap shot that damages tiles shoots the base module near its node (or walks to the
    /// nearest unallocated target node); otherwise the patrol node is a scout's or a guard's. A node it cannot walk to is dropped. The action is a walk to the node, or a rethink.
    /// </summary>
    internal void SetupPatrol(BattleUnit unit, ClassicAiMemory memory)
    {
        var ai = unit.Ai ?? throw new InvalidOperationException($"Battle unit {unit.Id} has no AI module.");
        var patrol = memory.PatrolAction;
        var nodes = Map.Nodes;
        var position = unit.RequiredPosition;
        if (ai.ToNode >= 0 && position == nodes[ai.ToNode].Position)
        {
            // Destination reached: head off to the next patrol node.
            ai.FromNode = ai.ToNode;
            nodes[ai.ToNode].Allocated = false;
            ai.ToNode = -1;
            // Take a peek through a window before walking to the next node.
            var direction = FaceWindow(position);
            if (direction != -1 && direction != unit.Direction)
            {
                unit.LookAt(direction, false);
                while (unit.Status == BattleUnitStatus.Turning) unit.Turn(false);
            }
        }

        if (ai.FromNode < 0)
        {
            // Assume the closest node is the from node: on the same level to avoid strange things, and the node has to match the unit's size or it will freeze.
            var closest = 1000000;
            foreach (var node in nodes)
            {
                if (node.IsDummy) continue;
                var distance = DistanceSquaredBetween(position, node.Position);
                if (position.Z == node.Position.Z && distance < closest && ((node.Type & BattleNode.TypeSmall) == 0 || unit.ArmorSize == 1))
                {
                    ai.FromNode = node.Id;
                    closest = distance;
                }
            }
        }

        var triesLeft = 5;
        while (ai.ToNode < 0 && triesLeft != 0)
        {
            triesLeft--;
            // Look for a new node to walk towards.
            var scout = true;
            if (MissionType != BaseDefenseMissionType)
            {
                // After the cheat turn or if the morale is low, everyone moves out of the UFO and scouts; anyone standing in fire should probably move too.
                scout = IsCheating || ai.FromNode < 0 || nodes[ai.FromNode].Rank == 0 || Map.Fire(Map.TileIndex(position)) != 0;
            }
            // In base defense missions the smaller aliens walk towards target nodes, or if there, shoot the objects around them.
            else if (unit.ArmorSize == 1 && unit.OriginalFaction == BattleFaction.Hostile && CanShootBaseObjects(memory.AttackAction.Weapon))
            {
                var weapon = memory.AttackAction.Weapon!;
                var from = ai.FromNode >= 0 ? nodes[ai.FromNode] : null;
                // Can I shoot an object?
                if (from is { Reserved: 5 } && CanUseWeapon(ResearchGate, weapon, unit, false, BattleActionType.SnapShot).Usable && BaseModuleTilesLeft(from.Position) > 0)
                {
                    // Scan this room for objects to destroy.
                    var x = position.X / 10 * 10;
                    var y = position.Y / 10 * 10;
                    for (var i = x; i < x + 9; i++)
                    {
                        for (var j = y; j < y + 9; j++)
                        {
                            var module = new BattlePosition(i, j, 1);
                            if (!Contains(module) || Map.MapData(Map.TileIndex(module), BattleTilePart.ObjectPart) is not { IsBaseModule: true }) continue;
                            patrol.Target = module;
                            patrol.Weapon = weapon;
                            patrol.Type = BattleActionType.SnapShot;
                            memory.FoundBaseModuleToDestroy = RequiredRules.Campaign.Combat.AiDestroyBaseFacilities;
                            return;
                        }
                    }
                }
                else
                {
                    // Find the closest high value target which is not already allocated.
                    var closest = 1000000;
                    foreach (var node in nodes)
                    {
                        if (node.IsDummy) continue;
                        var onNode = Contains(node.Position) ? UnitOnTile(Map.TileIndex(node.Position)) : null;
                        if (onNode is not null && onNode.Faction == unit.Faction) continue;
                        if (node.Reserved != 5 || node.Allocated || BaseModuleTilesLeft(node.Position) <= 0) continue;
                        var distance = DistanceSquaredBetween(position, node.Position);
                        if (ai.ToNode < 0 || distance < closest && node.Id != ai.FromNode)
                        {
                            ai.ToNode = node.Id;
                            closest = distance;
                        }
                    }
                }
            }

            if (ai.ToNode < 0)
            {
                ai.ToNode = PatrolNode(scout, unit, ai.FromNode);
                if (ai.ToNode < 0) ai.ToNode = PatrolNode(!scout, unit, ai.FromNode);
            }

            if (ai.ToNode >= 0)
            {
                var pathfinder = memory.Pathfinder ??= new BattlePathfinder(this, RequiredRules);
                pathfinder.Calculate(unit, nodes[ai.ToNode].Position, BattleActionMove.Normal);
                if (pathfinder.StartDirection == -1) ai.ToNode = -1;
                pathfinder.AbortPath();
            }
        }

        if (ai.ToNode >= 0)
        {
            nodes[ai.ToNode].Allocated = true;
            patrol.Type = BattleActionType.Walk;
            patrol.Target = nodes[ai.ToNode].Position;
        }
        else patrol.Type = BattleActionType.Rethink;
    }

    /// <summary>The base defense's test of a weapon the AI can shoot objects with: a snap shot with accuracy, no arc and ammunition (with no arc either) that damages tiles directly.</summary>
    private bool CanShootBaseObjects(BattleItem? weapon)
    {
        if (weapon is null || weapon.Rule.Accuracy.Snap == 0 || weapon.BattleRule.Combat.ArcingShot) return false;
        if (AmmoForActionWithMessage(weapon, SnapActionIndex, out _, out _) is not { } ammo) return false;
        return !ammo.BattleRule.Combat.ArcingShot && ammo.Rule.Damage.IsDirect && ammo.Rule.Damage.Conversions.Tile > 0.01f;
    }

    /// <summary><c>getModuleMap()[x / 10][y / 10].second</c>: the base module tiles left in the 10x10 block of the position.</summary>
    private int BaseModuleTilesLeft(BattlePosition position) =>
        position.X / 10 < BaseModules.Length && position.Y / 10 < BaseModules[position.X / 10].Length ? BaseModules[position.X / 10][position.Y / 10].Remaining : 0;

    /// <summary>
    /// <c>SavedBattleGame::getPatrolNode</c>: a node for the unit to patrol to, as an ID or -1. A scout roams over all nodes and picks one at random; a guard looks at the nodes linked from
    /// <paramref name="fromNode"/> and takes the most desirable (a big guard with none scouts instead). A node must not be a dummy, desirable (or the scout's), fit the unit's size and
    /// flight, be unallocated, not dangerous, free to stand on, not burning (nor, for the hostile side, hit by a blast), not the node it came from (for a scout) and not on the map's edge.
    /// A unit that came from no node is lost: it starts from a random one.
    /// </summary>
    internal int PatrolNode(bool scout, BattleUnit unit, int fromNode)
    {
        var nodes = Map.Nodes;
        if (fromNode < 0)
        {
            var any = false;
            foreach (var node in nodes) any |= !node.IsDummy;
            if (!any) return -1;
            // The unit got lost.
            do fromNode = Random.NextInclusive(0, nodes.Count - 1);
            while (nodes[fromNode].IsDummy);
        }

        var from = nodes[fromNode];
        var candidates = _patrolCandidates;
        candidates.Clear();
        var preferred = -1;
        // Scouts roam all over while all others shuffle around to adjacent nodes at most.
        var end = scout ? nodes.Count : from.Links.Count;
        for (var i = 0; i < end; i++)
        {
            if (!scout && from.Links[i] < 1) continue;
            var id = scout ? i : from.Links[i];
            if (id >= nodes.Count) continue;
            var n = nodes[id];
            // For non-scouts a node with a desirability above 0.
            if (n.IsDummy || n.Flags <= 0 && n.Rank <= 0 && !scout) continue;
            if ((n.Type & BattleNode.TypeSmall) != 0 && unit.IsBigUnit) continue;
            if ((n.Type & BattleNode.TypeFlying) != 0 && unit.MovementType != MovementTypeFly) continue;
            // Allocated, or an alien was shot there: stupid behaviour like that.
            if (n.Allocated || (n.Type & BattleNode.TypeDangerous) != 0) continue;
            if (!Contains(n.Position) || BattlePlacement.TryPosition(Map, unit, n.Position) is null) continue;
            var tile = Map.TileIndex(n.Position);
            // You are not a firefighter; aliens do not run into a grenade blast.
            if (Map.Fire(tile) != 0 || unit.Faction == BattleFaction.Hostile && Map.Dangerous(tile)) continue;
            // Scouts push forward.
            if (scout && id == fromNode || n.Position.X <= 0 || n.Position.Y <= 0) continue;
            if (preferred < 0 || PreferredOver(unit, nodes[preferred], n)) preferred = id;
            candidates.Add(id);
        }

        if (candidates.Count == 0)
            // Move, dammit.
            return unit.IsBigUnit && !scout ? PatrolNode(true, unit, fromNode) : -1;
        // A scout picks a random destination; a guard patrols to the highest value unoccupied node that is not the one it came from.
        return scout ? candidates[Random.NextInclusive(0, candidates.Count - 1)] : preferred;
    }

    /// <summary>The guard's preference as the reference writes it (<c>SavedBattleGame::getPatrolNode</c>): its first clause (the unit's rank clause) implies the last, so the flags alone decide.</summary>
    private static bool PreferredOver(BattleUnit unit, BattleNode preferred, BattleNode candidate) =>
        unit.Rank >= 0 && unit.Rank < AlienDeployment.NodeRanks.Length && preferred.Rank == AlienDeployment.NodeRanks[unit.Rank][0] && preferred.Flags < candidate.Flags ||
        preferred.Flags < candidate.Flags;

    /// <summary>
    /// <c>AIModule::getNodeOfBestEfficacy</c>: of the nodes beyond <paramref name="radius"/> and within 20 tiles that the unit can throw at, the one an explosion would catch the most
    /// opposing units at (a unit it knows of counts one, one of its friends or a civilian's friends minus two; at least three), set as the action's target; false when none.
    /// </summary>
    internal bool NodeOfBestEfficacy(BattleUnit unit, BattleAiAction action, int radius)
    {
        var bestScore = 2;
        var sight = Sight();
        var originVoxel = sight.SightOriginVoxel(unit);
        var position = unit.RequiredPosition;
        var intelligence = IntelligenceOf(unit);
        foreach (var node in Map.Nodes)
        {
            if (node.IsDummy || !Contains(node.Position)) continue;
            var dist = Distance2d(node.Position, position);
            var tile = Map.TileIndex(node.Position);
            if (dist > 20 || dist <= radius || !sight.CanTargetTile(originVoxel, tile, (int)BattleTilePart.Floor, out _, unit)) continue;
            var nodePoints = 0;
            foreach (var other in _units)
            {
                if (other.IsOut || other.Position is not { } otherPosition || Distance2d(node.Position, otherPosition) >= radius) continue;
                if (!sight.CanTargetTile(sight.SightOriginVoxel(other), tile, (int)BattleTilePart.Floor, out _, other)) continue;
                if (unit.Faction == BattleFaction.Hostile && other.Faction != BattleFaction.Hostile || unit.Faction == BattleFaction.Neutral && other.Faction == BattleFaction.Hostile)
                {
                    if (other.TurnsSinceSpotted[(int)unit.Faction] <= intelligence) nodePoints++;
                }
                else nodePoints -= 2;
            }
            if (nodePoints <= bestScore) continue;
            bestScore = nodePoints;
            action.Target = node.Position;
        }
        return bestScore > 2;
    }
}
