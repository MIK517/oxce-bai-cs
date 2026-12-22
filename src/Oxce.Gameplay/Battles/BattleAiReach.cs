using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary><c>PositionComparator</c>: the order of the reference's position maps, by X, then Y, then Z.</summary>
internal sealed class BattlePositionOrder : IComparer<BattlePosition>
{
    public static BattlePositionOrder Instance { get; } = new();

    public int Compare(BattlePosition one, BattlePosition other)
    {
        if (one.X != other.X) return one.X < other.X ? -1 : 1;
        if (one.Y != other.Y) return one.Y < other.Y ? -1 : 1;
        return one.Z == other.Z ? 0 : one.Z < other.Z ? -1 : 1;
    }
}

/// <summary>
/// The brutal AI's reach and cover (Phase 7 branch 6 S21): the helpers of <c>AIModule</c> that <c>brutalThink</c> and its moves read. A helper takes the AI's unit as the
/// first argument (the reference's <c>_unit</c>) and, where the reference reads <c>_allPathFindingNodes</c>, the node list it was given (the nodes of
/// <see cref="BattlePathfinder.FindReachableNodes"/>, cheapest first).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary><c>TileEngine::invalid</c> and what <c>getTileCoords(-1)</c> answers.</summary>
    private static readonly BattlePosition InvalidPosition = new(-1, -1, -1);

    private UnitEquipment AiEquipment => _pickUpEquipment ??= new UnitEquipment(this, RequiredRules, Seedless);

    /// <summary><c>SavedBattleGame::getTileCoords</c> of a tile the unit was last spotted on; the invalid position for none.</summary>
    private BattlePosition CoordsOfTile(int tile) => tile < 0 ? InvalidPosition : Map.PositionOf(tile);

    /// <summary>
    /// <c>BattleUnit::isCheatOnMovement</c>: the hostile side by the option <c>aiCheatMode</c>, or the unit rule's flag (a soldier has no rule). The AI of such a unit knows where
    /// its enemies are.
    /// </summary>
    internal bool CheatsOnMovement(BattleUnit unit) =>
        unit.Faction == BattleFaction.Hostile && Options.AiCheatMode > 0 || unit.SoldierId is null && unit.UnitRule is { IsCheatOnMovement: true };

    /// <summary>
    /// <c>BattleUnit::isAvoidMines</c>: a brutal unit that is not a Leeroy Jenkins and has not changed sides keeps off dangerous tiles when the option says so, an X-COM unit
    /// under the AI always.
    /// </summary>
    internal bool IsAvoidMines(BattleUnit unit) =>
        UsesBrutalAi(unit) && !IsLeeroyJenkins(unit) && unit.OriginalFaction == unit.Faction && (Options.AvoidMines || unit.Faction == BattleFaction.Player);

    /// <summary>
    /// <c>AIModule::getMaxTU</c>: the unit's time units (0 for a unit that is out) cut by its encumbrance and by 10 percent per wound. The reference adds the left leg's fatal wounds
    /// twice and never the right's, which is kept.
    /// </summary>
    internal int MaxTimeUnitsOf(BattleUnit unit)
    {
        var maxTimeUnits = 0;
        if (!unit.IsOut)
        {
            // Add to previous turn TU, if regen is less than normal unit need couple of turns to regen full bar.
            maxTimeUnits = unit.Stats.TimeUnits;
            var encumbrance = unit.Stats.Strength / (float)AiEquipment.CarriedWeight(unit);
            if (encumbrance < 1) maxTimeUnits = (int)(encumbrance * maxTimeUnits);
            // Each fatal wound to the left or right leg reduces the soldier's TUs by 10%.
            maxTimeUnits -= maxTimeUnits * ((unit.FatalWounds[LegLeft] + unit.FatalWounds[LegLeft]) * 10) / 100;
        }
        return maxTimeUnits;
    }

    /// <summary>
    /// <c>AIModule::getEnergyRecovery</c>: the energy a unit recovers a turn by its soldier's bonuses and, as the reference reads it, <paramref name="aiUnit"/>'s armor (the AI's own
    /// unit, not the one asked about). The recovery scripts run, as in <see cref="UpdateUnitStats"/>.
    /// </summary>
    internal int EnergyRecoveryOf(BattleUnit aiUnit, BattleUnit unit)
    {
        var recovery = 0;
        if (unit.SoldierId is { } soldierId && CampaignLink?.SoldierOf(soldierId) is { } soldier)
            foreach (var bonus in CampaignState.SoldierBonuses(soldier.Personal, RequiredRules))
                recovery += SoldierBonusRecovery(BattleStatBonusKind.SoldierEnergyRecovery, unit, RequiredRules.SoldierBonuses.GetExternalId(bonus),
                    RequiredRules.SoldierBonuses[bonus].Value.Recovery.Energy);
        // (The armor is the AI unit's, the bonus is read for the unit asked about.)
        var armor = ArmorOf(aiUnit);
        return Hooks.StatBonus(this, BattleStatBonusKind.EnergyRecovery, aiUnit.Armor!.Type, armor.StatBonuses.Recovery.Energy, new BattleBonusContext(unit), recovery);
    }

    /// <summary>
    /// <c>AIModule::getReachableBy</c>: the time units <paramref name="unit"/> would have left at each tile it can reach, from where it stands (an ally, or any unit when the AI
    /// cheats) or where the AI's side last saw it, with the time units it has or (<paramref name="useMaxTimeUnits"/>) all it could have; the tiles with no floor are left out
    /// when <paramref name="pruneAirTiles"/>. The answer is kept on the unit and given again for the same start and kind (<paramref name="forceRecalculation"/> asks again),
    /// whatever its time units are by then, as the reference does. A unit with no known place, or one outside the map (the reference faults), reaches nothing.
    /// Differences (ADR 0042): <paramref name="ranOutOfTimeUnits"/> is cleared on entry, where the reference only ever sets it, so a caller must pass a fresh flag; the
    /// answer is the cached dictionary itself, not a copy, so a caller reads a position that may be missing with <c>GetValueOrDefault</c> and never changes it.
    /// </summary>
    internal IReadOnlyDictionary<BattlePosition, int> ReachableBy(BattleUnit aiUnit, BattleUnit unit, out bool ranOutOfTimeUnits, bool forceRecalculation = false,
        bool useMaxTimeUnits = false, bool pruneAirTiles = false)
    {
        ranOutOfTimeUnits = false;
        var start = CoordsOfTile(unit.TileLastSpottedBy[(int)aiUnit.Faction]);
        if (CheatsOnMovement(aiUnit) || unit.Faction == aiUnit.Faction) start = unit.Position ?? InvalidPosition;
        if (start == InvalidPosition || !Contains(start)) return new SortedDictionary<BattlePosition, int>(BattlePositionOrder.Instance);
        if (unit.PositionOfUpdate == start && unit.MaxTimeUnitsOfUpdate == useMaxTimeUnits && !forceRecalculation)
        {
            ranOutOfTimeUnits = unit.RanOutOfTimeUnits;
            return unit.ReachablePositions;
        }
        var reachability = AiPathfinder.FindReachableNodes(unit, new BattleActionCost(unit), false, start, false, useMaxTimeUnits);
        ranOutOfTimeUnits = reachability.RanOutOfTimeUnits;
        var timeUnits = useMaxTimeUnits ? MaxTimeUnitsOf(unit) : unit.TimeUnits;
        var left = new SortedDictionary<BattlePosition, int>(BattlePositionOrder.Instance);
        foreach (var node in reachability.Nodes)
        {
            if (pruneAirTiles && Map.HasNoFloorOnly(Map.TileIndex(node.Position))) continue;
            left[node.Position] = timeUnits - node.Cost.Time;
        }
        unit.PositionOfUpdate = start;
        unit.MaxTimeUnitsOfUpdate = useMaxTimeUnits;
        unit.ReachablePositions = left;
        unit.RanOutOfTimeUnits = ranOutOfTimeUnits;
        return left;
    }

    /// <summary><c>AIModule::getSmokeFearMap</c>: the smoke on every tile that has some, by position.</summary>
    internal SortedDictionary<BattlePosition, int> SmokeFearMap()
    {
        var map = new SortedDictionary<BattlePosition, int>(BattlePositionOrder.Instance);
        for (var tile = 0; tile < Map.TileCount; tile++)
            if (Map.Smoke(tile) > 0) map[Map.PositionOf(tile)] = Map.Smoke(tile);
        return map;
    }

    /// <summary>
    /// <c>AIModule::getClosestSpawnTileId</c>: the first of the nodes that is a start point of the craft where no unit's side last saw a unit that is not out, as a tile index, or -1.
    /// </summary>
    internal int ClosestSpawnTile(BattleUnit unit, IReadOnlyList<BattleReachableNode> nodes)
    {
        foreach (var node in nodes)
        {
            var taken = false;
            foreach (var target in _units)
                if (!target.IsOut && CoordsOfTile(target.TileLastSpottedBy[(int)unit.Faction]) == node.Position)
                {
                    taken = true;
                    break;
                }
            if (taken) continue;
            var tile = Map.TileIndex(node.Position);
            if (Map.FloorSpecialType(tile) == StartPointTile) return tile;
        }
        return -1;
    }

    /// <summary>Where each position of the last list of nodes <see cref="PositionsOnPathTo"/> was given lies in it (a tile's index into the list, else -1), kept while the same list is asked.</summary>
    private int[]? _nodeIndexOfTile;

    private IReadOnlyList<BattleReachableNode>? _indexedNodes;

    private int NodeIndex(IReadOnlyList<BattleReachableNode> nodes, BattlePosition position)
    {
        if (!Contains(position)) return -1;
        var index = _nodeIndexOfTile;
        if (index is null || !ReferenceEquals(_indexedNodes, nodes))
        {
            if (index is null) _nodeIndexOfTile = index = Enumerable.Repeat(-1, Map.TileCount).ToArray();
            else if (_indexedNodes is not null)
                foreach (var old in _indexedNodes) index[Map.TileIndex(old.Position)] = -1;
            for (var i = 0; i < nodes.Count; i++) index[Map.TileIndex(nodes[i].Position)] = i;
            _indexedNodes = nodes;
        }
        return index[Map.TileIndex(position)];
    }

    /// <summary>
    /// <c>AIModule::getPositionsOnPathTo</c>: the positions of the cheapest path to a target, from the target back to (not including) where the search began; none for a position the
    /// nodes do not hold. They go to <paramref name="positions"/> when it is given (it is not cleared).
    /// </summary>
    internal List<BattlePosition> PositionsOnPathTo(BattlePosition target, IReadOnlyList<BattleReachableNode> nodes, List<BattlePosition>? positions = null)
    {
        positions ??= [];
        var at = NodeIndex(nodes, target);
        while (at >= 0 && nodes[at].PreviousPosition is { } previous)
        {
            positions.Add(nodes[at].Position);
            at = NodeIndex(nodes, previous);
        }
        return positions;
    }

    /// <summary><c>AIModule::clearSight</c>: no voxel stops a line between the middles of the two tiles (the unit itself does not). A tile outside the map (null in the reference) has none.</summary>
    internal bool ClearSight(BattleUnit unit, BattlePosition position, BattlePosition target)
    {
        if (!Contains(position) || !Contains(target)) return false;
        var origin = BattleGeometry.TileCentreVoxel(position, 12 - Map.TerrainLevel(Map.TileIndex(position)));
        var targetVoxel = BattleGeometry.TileCentreVoxel(target, 12 - Map.TerrainLevel(Map.TileIndex(target)));
        return Sight().CalculateLineVoxel(origin, targetVoxel, false, [], unit) == BattleVoxelType.Empty;
    }

    /// <summary>
    /// <c>AIModule::quickLineOfFire</c>: whether a line from the middle of a tile reaches a unit (every tile of it, a large unit's included) with the first thing it meets being a unit
    /// on the tile aimed at (or, <paramref name="beOkayWithFriendOfTarget"/>, a unit of the target's side). The unit on the tile, when an ally, and else the AI's own unit does not
    /// stop it; in <paramref name="fleeMode"/> nobody is ignored except at the unit's own tile. <paramref name="lastLocationMode"/> aims at where the target was last spotted
    /// (nothing when never). A tile outside the map has no line (the reference faults on its own tile).
    /// </summary>
    internal bool QuickLineOfFire(BattleUnit unit, BattlePosition position, BattleUnit target, bool beOkayWithFriendOfTarget = false, bool lastLocationMode = false,
        bool fleeMode = false)
    {
        if (!Contains(position)) return false;
        var tile = Map.TileIndex(position);
        var originVoxel = BattleGeometry.TileCentreVoxel(position, 12 - Map.TerrainLevel(tile));
        var targetPosition = target.Position ?? InvalidPosition;
        if (lastLocationMode)
        {
            if (target.TileLastSpottedBy[(int)unit.Faction] == -1) return false;
            targetPosition = CoordsOfTile(target.TileLastSpottedBy[(int)unit.Faction]);
        }
        BattleUnit? unitToIgnore = unit;
        if (UnitOnTile(tile) is { } onTile && IsAiAlly(unit, onTile)) unitToIgnore = onTile;
        // In fleeMode we don't ignore ourselves because otherwise we think we can take cover behind ourselves.
        if (fleeMode && position != unit.Position) unitToIgnore = null;
        var sight = Sight();
        var trajectory = new List<BattlePosition>();
        for (var x = 0; x < target.ArmorSize; ++x)
            for (var y = 0; y < target.ArmorSize; ++y)
            {
                var targetTilePosition = new BattlePosition(targetPosition.X + x, targetPosition.Y + y, targetPosition.Z);
                if (!Contains(targetTilePosition)) return false;
                var targetVoxel = BattleGeometry.TileCentreVoxel(targetTilePosition, 12 - Map.TerrainLevel(Map.TileIndex(targetTilePosition)));
                trajectory.Clear();
                if (sight.CalculateLineVoxel(originVoxel, targetVoxel, false, trajectory, unitToIgnore) != BattleVoxelType.Unit) continue;
                var firstTile = BattleGeometry.TileOfVoxel(trajectory[0]);
                if (BattleGeometry.TileOfVoxel(targetVoxel) == firstTile) return true;
                if (beOkayWithFriendOfTarget && Contains(firstTile) && UnitOnTile(Map.TileIndex(firstTile)) is { } friend && friend.Faction == target.Faction) return true;
            }
        return false;
    }

    /// <summary>
    /// <c>AIModule::isPositionVisibleToEnemy</c>: whether an enemy that is not out sees any tile the unit would stand on at the position: by the tiles it has in view, or in
    /// <paramref name="tileLineOfSightMode"/> by the tile sight of any of its tiles.
    /// </summary>
    internal bool IsPositionVisibleToEnemy(BattleUnit unit, BattlePosition position, bool tileLineOfSightMode = false)
    {
        foreach (var other in _units)
        {
            if (other.IsOut || !IsAiEnemy(unit, other)) continue;
            for (var x = 0; x < unit.ArmorSize; ++x)
                for (var y = 0; y < unit.ArmorSize; ++y)
                {
                    var check = new BattlePosition(position.X + x, position.Y + y, position.Z);
                    if (tileLineOfSightMode)
                    {
                        var otherPosition = other.Position ?? InvalidPosition;
                        for (var x2 = 0; x2 < other.ArmorSize; ++x2)
                            for (var y2 = 0; y2 < other.ArmorSize; ++y2)
                                if (Field.HasTileSight(unit, new BattlePosition(otherPosition.X + x2, otherPosition.Y + y2, otherPosition.Z), check)) return true;
                        continue;
                    }
                    if (!Contains(check)) continue;
                    var checkTile = Map.TileIndex(check);
                    foreach (var visible in other.VisibleTiles)
                        if (visible == checkTile) return true;
                }
        }
        return false;
    }

    /// <summary>The eight neighbours of <see cref="CoverValue"/> by direction, north first and clockwise.</summary>
    private static readonly (int X, int Y)[] CoverNeighbours = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];

    /// <summary>
    /// <c>AIModule::getCoverValue</c>: how well the unit <paramref name="bu"/> is covered on a tile from the enemies the AI's unit knows of: for each of the eight directions, the
    /// share of the enemies (by the inverse of their distance, a neighbouring direction at half) that lie that way times how much a step that way blocks (sight and, for a quality of
    /// 4 or more or when that blocks everything, a blast). A quality of 1 gives none when an enemy lies in an open direction, 2 when one lies right in it, and 0 asks for the tile above
    /// to have a floor; qualities under 3 give none next to a door. A tile with nothing to compare (no enemy known) is not a number, as the reference's.
    /// </summary>
    internal float CoverValue(BattleUnit unit, int tile, BattleUnit bu, int coverQuality)
    {
        if (tile < 0) return 0;
        if (coverQuality == 0)
        {
            var above = Map.TileAbove(tile);
            if (above >= 0 && Map.HasNoFloorOnly(above)) return 0;
        }
        if (coverQuality < 3 && IsNextToDoor(tile)) return 0;
        float cover = 0;
        var tileFrom = tile;
        var peakOver = -Map.TerrainLevel(tile) + bu.HeightOf(RequiredRules) - 24;
        if (peakOver > 0) tileFrom = Map.TileAbove(tile);
        if (tileFrom < 0) tileFrom = tile;
        var fromPosition = Map.PositionOf(tileFrom);
        var tilePosition = Map.PositionOf(tile);
        var cheats = CheatsOnMovement(unit);
        for (var direction = 0; direction <= 7; ++direction)
        {
            var inDirection = new BattlePosition(fromPosition.X + CoverNeighbours[direction].X, fromPosition.Y + CoverNeighbours[direction].Y, fromPosition.Z);
            if (!Contains(inDirection)) continue;
            var tileInDirection = Map.TileIndex(inDirection);
            float totalEnemies = 0;
            float enemiesInThisDirection = 0;
            float trueDirection = 0;
            foreach (var enemy in _units)
            {
                if (enemy.IsOut || !IsAiEnemy(unit, enemy)) continue;
                var lastSpotted = enemy.TileLastSpottedBy[(int)unit.Faction];
                if (!cheats && lastSpotted == -1) continue;
                var enemyPosition = cheats ? enemy.Position ?? InvalidPosition : CoordsOfTile(lastSpotted);
                var enemyDirection = BattleGeometry.DirectionTo(tilePosition, enemyPosition);
                int dx = tilePosition.X - enemyPosition.X, dy = tilePosition.Y - enemyPosition.Y, dz = tilePosition.Z - enemyPosition.Z;
                float distance = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (direction == enemyDirection)
                {
                    enemiesInThisDirection = (float)(enemiesInThisDirection + 1.0 / distance);
                    trueDirection = (float)(trueDirection + 1.0 / distance);
                }
                if (direction == enemyDirection - 1 || direction == 0 && enemyDirection == 7) enemiesInThisDirection = (float)(enemiesInThisDirection + 0.5 / distance);
                if (direction == enemyDirection + 1 || direction == 7 && enemyDirection == 0) enemiesInThisDirection = (float)(enemiesInThisDirection + 0.5 / distance);
                totalEnemies = (float)(totalEnemies + 2.0 / distance);
            }
            var directionCoverModifier = enemiesInThisDirection / totalEnemies;
            float coverFromDirection = 0;
            coverFromDirection = (float)(coverFromDirection + BattleBlockage.HorizontalBlockage(Map, tileInDirection, tileFrom, BattleBlockType.None) / 255.0);
            if (coverFromDirection >= 1 || coverQuality > 3)
                coverFromDirection = (float)(coverFromDirection + BattleBlockage.HorizontalBlockage(Map, tileInDirection, tileFrom, BattleBlockType.Damage) / 255.0);
            if (coverFromDirection > 0) cover += coverFromDirection * directionCoverModifier;
            else if (coverQuality == 1 && enemiesInThisDirection > 0) return 0;
            else if (coverQuality == 2 && trueDirection > 0) return 0;
        }
        return cover;
    }

    /// <summary>
    /// <c>TileEngine::isNextToDoor</c>: a door (or an open or closed UFO door) in the tile's north or west wall, or in the north wall of the tile to the south or the west wall of the
    /// tile to the east.
    /// </summary>
    internal bool IsNextToDoor(int tile)
    {
        if (tile < 0) return false;
        if (Map.IsDoor(tile, BattleTilePart.NorthWall) || Map.IsDoor(tile, BattleTilePart.WestWall) || IsUfoDoorPart(tile, BattleTilePart.NorthWall) || IsUfoDoorPart(tile, BattleTilePart.WestWall))
            return true;
        var position = Map.PositionOf(tile);
        var south = new BattlePosition(position.X, position.Y + 1, position.Z);
        if (Contains(south) && (Map.IsDoor(Map.TileIndex(south), BattleTilePart.NorthWall) || IsUfoDoorPart(Map.TileIndex(south), BattleTilePart.NorthWall))) return true;
        var east = new BattlePosition(position.X + 1, position.Y, position.Z);
        return Contains(east) && (Map.IsDoor(Map.TileIndex(east), BattleTilePart.WestWall) || IsUfoDoorPart(Map.TileIndex(east), BattleTilePart.WestWall));
    }

    private bool IsUfoDoorPart(int tile, BattleTilePart part) => Map.MapData(tile, part) is { IsUfoDoor: true };

    /// <summary><c>AIModule::highestCoverInRange</c>: the best cover (quality 3) of the nodes the unit can pay for with all its time units and its stamina.</summary>
    internal float HighestCoverInRange(BattleUnit unit, IReadOnlyList<BattleReachableNode> nodes)
    {
        float highest = 0;
        var maxTimeUnits = MaxTimeUnitsOf(unit);
        foreach (var node in nodes)
        {
            if (node.Cost.Time > maxTimeUnits || node.Cost.Energy > unit.Stats.Stamina) continue;
            var cover = CoverValue(unit, Map.TileIndex(node.Position), unit, 3);
            if (cover > highest) highest = cover;
        }
        return highest;
    }
}
