using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

internal sealed partial class BattleSight
{
    /// <summary>
    /// <c>TileEngine::visibleTilesFrom</c> (the brutal AI's peek): the tiles without a unit on them that the unit would see from a position looking in a direction, within the view cone
    /// (<paramref name="maxDistance"/> deep: the module's, cut by the performance option), by the tile lines of <see cref="CalculateLineTile"/>; with <paramref name="onlyNew"/> those the unit's
    /// side has not looked at this turn, and not the tiles with no floor when <paramref name="ignoreAirTiles"/>. The unit's own tile list is not touched.
    /// </summary>
    public HashSet<int> VisibleTilesFrom(BattleUnit unit, BattlePosition position, int direction, int maxDistance, bool onlyNew, bool ignoreAirTiles = true)
    {
        var visible = new HashSet<int>();
        var swap = direction is 0 or 4;
        if (unit.HeightOf(_rules) + unit.FloatHeightOf(_rules) + -_map.TerrainLevel(_map.TileIndex(position)) >= 24 + 4)
        {
            var above = _map.TileAt(position.X, position.Y, position.Z + 1);
            if (above >= 0 && _map.HasNoFloorOnly(above)) position = position with { Z = position.Z + 1 };
        }

        var trajectory = new List<BattlePosition>();
        var faction = unit.Faction;
        // Test all tiles within the view cone for visibility.
        for (var x = 0; x <= maxDistance; ++x)
        {
            int y1, y2;
            if ((direction & 1) != 0)
            {
                y1 = 0;
                y2 = maxDistance;
            }
            else
            {
                y1 = -x;
                y2 = x;
            }
            for (var y = y1; y <= y2; ++y)
            {
                var distanceSqr = x * x + y * y;
                // The reference traces every line and keeps the tiles only within the module's view distance.
                if (x > _maxViewDistance || y > _maxViewDistance || distanceSqr > _maxViewDistanceSq) continue;
                var test = new BattlePosition(position.X + FovSignX[direction] * (swap ? y : x), position.Y + FovSignY[direction] * (swap ? x : y), 0);
                for (var z = 0; z < _map.Height; z++)
                {
                    test = test with { Z = z };
                    var testTile = _map.TileAt(test.X, test.Y, test.Z);
                    if (testTile < 0) continue; // inside the map?
                    if (ignoreAirTiles && _map.HasNoFloorOnly(testTile)) continue;
                    // A large unit has "four pairs of eyes".
                    for (var xo = 0; xo < unit.ArmorSize; xo++)
                        for (var yo = 0; yo < unit.ArmorSize; yo++)
                        {
                            var start = new BattlePosition(position.X + xo, position.Y + yo, position.Z);
                            trajectory.Clear();
                            // Vision impacted something before reaching the tile: throw away the impact point.
                            if (CalculateLineTile(start, test, trajectory) > 127) trajectory.RemoveAt(trajectory.Count - 1);
                            foreach (var visited in trajectory)
                            {
                                var tile = _map.TileAt(visited.X, visited.Y, visited.Z);
                                if (_battle.UnitOnTile(tile) is not null) continue;
                                if (!onlyNew || _map.LastExplored(tile, faction) < _battle.Turn) visible.Add(tile);
                            }
                        }
                }
            }
        }
        return visible;
    }
}
