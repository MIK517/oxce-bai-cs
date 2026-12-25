using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The field of view of the battle (Phase 7 branch 4 S4): the line of fire templates sight reads, when the battle recomputes everyone's
/// sight, and the tile and spotting bookkeeping of <c>BattleUnit::addToVisibleTiles</c> and its siblings. The sight itself is
/// <see cref="BattleSight"/>.
/// </summary>
internal sealed partial class BattleField
{
    /// <summary>The line of fire templates (<c>Mod::getVoxelData</c>) the battle sees by; set when the battle is generated or restored.</summary>
    internal BattleVoxelData? VoxelData { get; set; }

    /// <summary>The sight of this battle, for one operation.</summary>
    internal BattleSight Sight() => new(this, _input, _output);

    internal BattlePeekViews PeekViews { get; } = new();

    /// <summary>TUO_IGNORE_SMALL: a unit below whose top pokes less than 2 voxels into the tile is not "in the way".</summary>
    internal const int OverlapIgnoreSmall = 26;

    /// <summary>
    /// Tile::getOverlappingUnit: the unit on the tile, or, when the tile has no floor and no object, the unit below whose top stands more than
    /// <paramref name="range"/> voxels above the base of its own tile (24, the default, is any voxel in this tile; see <see cref="OverlapIgnoreSmall"/>).
    /// </summary>
    internal BattleUnit? OverlappingUnit(int tile, int range = 24)
    {
        var standing = UnitOnTile(tile);
        if (standing is null && Map.TileBelow(tile) is var below and >= 0 && Map.HasNoFloor(tile) && Map.MapData(tile, BattleTilePart.ObjectPart) is null)
        {
            standing = UnitOnTile(below);
            if (standing is not null && standing.HeightOf(Rules) + standing.FloatHeightOf(Rules) - Map.TerrainLevel(below) <= range) standing = null;
        }
        return standing;
    }

    /// <summary>TileEngine::recalculateFOV: every unit with a tile sees again, tiles and units.</summary>
    internal void RecalculateFov()
    {
        Sight().RecalculateFov();
        _output.MarkChanged();
    }

    /// <summary>Tile::getLastExplored.</summary>
    internal int LastExplored(int tile, BattleFaction faction) => Map.LastExplored(tile, faction, _input.Turn);

    /// <summary>
    /// BattleUnit::addToVisibleTiles: the tile joins the unit's visible tiles; the faction explores it when it is that faction's turn
    /// (<c>Tile::setLastExplored</c>), and a player's unit adds one to its visibility. True if new to the unit.
    /// </summary>
    internal bool AddToVisibleTiles(BattleUnit unit, int tile)
    {
        NoteSide(unit.Faction, tile);
        if (_input.Side == unit.Faction) Map.SetLastExplored(tile, unit.Faction, _input.Turn);
        if (!unit.AddVisibleTile(tile)) return false;
        if (unit.Faction == BattleFaction.Player) Map.SetVisibility(tile, Map.Visibility(tile) + 1);
        return true;
    }

    /// <summary>BattleUnit::clearVisibleTiles: every tile the unit saw loses one from its visibility count (the map's), and the line of fire tiles go.</summary>
    internal void ClearVisibleTiles(BattleUnit unit)
    {
        NoteSightOf(unit, unit.Faction);
        foreach (var tile in unit.VisibleTiles)
        {
            // (The count is X-COM's, whichever side the unit is on now.)
            NoteSide(BattleFaction.Player, tile);
            Map.SetVisibility(tile, Map.Visibility(tile) - 1);
        }
        unit.ForgetVisibleTiles();
    }

    /// <summary><c>TileEngine::_visibilityCache</c>: the AI's tile sight between two tiles, not saved; reset when a door opens or closes and when terrain changes.</summary>
    private readonly Dictionary<long, bool> _visibilityCache = [];

    /// <summary>The trajectory of the tile line <see cref="HasTileSight"/> walks, kept to avoid one list per call.</summary>
    private readonly List<BattlePosition> _tileSightLine = [];

    /// <summary><c>TileEngine::resetVisibilityCache</c>.</summary>
    internal void ResetVisibilityCache() => _visibilityCache.Clear();

    /// <summary>
    /// <c>AIModule::hasTileSight</c>: whether a tile line from one tile to another is not stopped (an object that blocks less than ten light does not stop it), the
    /// ends raised a level when the unit's height reaches over the terrain; the result and that of each tile on the line are kept until the cache is reset.
    /// </summary>
    internal bool HasTileSight(BattleUnit unit, BattlePosition start, BattlePosition to)
    {
        if (start == to) return true;
        if (!Map.Contains(start) || !Map.Contains(to)) return false;
        var key = (long)Map.TileIndex(start) * Map.TileCount + Map.TileIndex(to);
        if (_visibilityCache.TryGetValue(key, out var known)) return known;
        var height = unit.HeightOf(Rules);
        if (-Map.TerrainLevel(Map.TileIndex(start)) + height - 24 > 0) start = start with { Z = start.Z + 1 };
        if (-Map.TerrainLevel(Map.TileIndex(to)) + height - 24 > 0) to = to with { Z = to.Z + 1 };
        // A raised end above the top level reads past the reference's visibility array: no tile sight (ADR 0042).
        if (!Map.Contains(start) || !Map.Contains(to)) return false;
        _tileSightLine.Clear();
        var result = Sight().CalculateLineTile(start, to, _tileSightLine, 10) <= 0;
        var target = Map.TileIndex(to);
        _visibilityCache.TryAdd((long)Map.TileIndex(start) * Map.TileCount + target, result);
        if (result)
            foreach (var position in _tileSightLine) _visibilityCache.TryAdd((long)Map.TileIndex(position) * Map.TileCount + target, true);
        return result;
    }

    /// <summary>
    /// What stops sight from working: a line of fire template the battle's map objects or units point past the end of LOFTEMPS.DAT (the
    /// reference reads it with <c>vector::at</c> and throws). Null when all are present.
    /// </summary>
    internal string? VoxelDataFault()
    {
        var rules = Rules;
        if (VoxelData is not { } voxels) return $"The battle has no {BattleVoxelData.VirtualPath}.";
        foreach (var set in Map.DataSets)
            for (var index = 0; index < set.Objects.Count; index++)
                for (var layer = 0; layer < BattleMapData.LoftLayers; layer++)
                    if (!voxels.Has(set.Objects[index].LoftId(layer)))
                        return $"Map data {set.Name} object {index} refers to line of fire template {set.Objects[index].LoftId(layer)}, which {BattleVoxelData.VirtualPath} lacks.";
        foreach (var unit in _input.Units)
        {
            if (unit.Armor?.Battle is not { } armor) continue;
            foreach (var template in armor.Loftemps)
                if (!voxels.Has(template))
                    return $"Armor {unit.ArmorId} refers to line of fire template {template}, which {BattleVoxelData.VirtualPath} lacks.";
            if (armor.Loftemps.Count < unit.ArmorSize * unit.ArmorSize)
                return $"Armor {unit.ArmorId} has {armor.Loftemps.Count} line of fire templates for its {unit.ArmorSize * unit.ArmorSize} tiles.";
        }
        return null;
    }
}
