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
        foreach (var tile in TilesInView(unit, position, direction, maxDistance, ignoreAirTiles))
            if (IsPeekTile(tile, unit.Faction, onlyNew)) visible.Add(tile);
        return visible;
    }

    /// <summary><c>scoreVisibleTiles</c> of <see cref="VisibleTilesFrom"/>'s new tiles, without the set: how many turns ago the side last looked at each.</summary>
    public int ScoreNewTilesFrom(BattleUnit unit, BattlePosition position, int direction, int maxDistance)
    {
        var total = 0;
        foreach (var tile in TilesInView(unit, position, direction, maxDistance, ignoreAirTiles: true))
            if (IsPeekTile(tile, unit.Faction, onlyNew: true)) total += _battle.Turn - _map.LastExplored(tile, unit.Faction);
        return total;
    }

    private bool IsPeekTile(int tile, BattleFaction faction, bool onlyNew) =>
        _map.UnitAt(tile) is null && (!onlyNew || _map.LastExplored(tile, faction) < _battle.Turn);

    /// <summary>
    /// The tiles of the view cone's lines whatever stands on them, each once. They depend on the terrain only, so they are kept until it changes (<see cref="BattleMap.TerrainRevision"/>):
    /// the units of a side peek from the same tiles again and again in a turn.
    /// </summary>
    private int[] TilesInView(BattleUnit unit, BattlePosition position, int direction, int maxDistance, bool ignoreAirTiles)
    {
        var swap = direction is 0 or 4;
        if (unit.HeightOf(_rules) + unit.FloatHeightOf(_rules) + -_map.TerrainLevel(_map.TileIndex(position)) >= 24 + 4)
        {
            var above = _map.TileAt(position.X, position.Y, position.Z + 1);
            if (above >= 0 && _map.HasNoFloorOnly(above)) position = position with { Z = position.Z + 1 };
        }

        var views = _battle.PeekViews;
        var key = (_map.TileIndex(position), direction, maxDistance, unit.ArmorSize, ignoreAirTiles);
        if (views.TryGet(_map, key, out var known)) return known;
        views.Begin(_map);
        var trajectory = new List<BattlePosition>();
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
                            foreach (var visited in trajectory) views.See(_map.TileAt(visited.X, visited.Y, visited.Z));
                        }
                }
            }
        }
        return views.Keep(key);
    }
}

/// <summary>The kept answers of <see cref="BattleSight.VisibleTilesFrom"/>'s lines, dropped when the terrain changes or when they hold too many tiles.</summary>
internal sealed class BattlePeekViews
{
    private const int MaximumTiles = 4_000_000;

    private readonly Dictionary<(int Tile, int Direction, int MaxDistance, int Size, bool IgnoreAir), int[]> _views = [];
    private readonly List<int> _seen = [];
    private int[] _stamps = [];
    private int _stamp;
    private int _tiles;
    private BattleMap? _map;
    private int _revision;

    public bool TryGet(BattleMap map, (int, int, int, int, bool) key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out int[]? tiles)
    {
        if (_map != map || _revision != map.TerrainRevision || _tiles > MaximumTiles)
        {
            _views.Clear();
            _tiles = 0;
            (_map, _revision) = (map, map.TerrainRevision);
        }
        return _views.TryGetValue(key, out tiles);
    }

    public void Begin(BattleMap map)
    {
        if (_stamps.Length != map.TileCount) (_stamps, _stamp) = (new int[map.TileCount], 0);
        _stamp++;
        _seen.Clear();
    }

    public void See(int tile)
    {
        if (_stamps[tile] == _stamp) return;
        _stamps[tile] = _stamp;
        _seen.Add(tile);
    }

    public int[] Keep((int, int, int, int, bool) key)
    {
        var tiles = _seen.ToArray();
        _views.Add(key, tiles);
        _tiles += tiles.Length;
        return tiles;
    }
}
