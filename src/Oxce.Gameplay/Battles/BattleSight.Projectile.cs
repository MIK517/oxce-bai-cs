using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>What <c>Map::drawTerrain</c> asks the tile engine about a projectile (Phase 8 branch 3 S5), answered for a whole flight when it is fired.</summary>
internal sealed partial class BattleSight
{
    /// <summary>The cover of each voxel of a flight: where its shadow falls, and whether an object hides the shadow or the projectile.</summary>
    public IReadOnlyList<BattleVoxelCover> CoversOf(IReadOnlyList<BattlePosition> trajectory)
    {
        var withItems = new HashSet<int>();
        foreach (var item in _input.Items)
            if (item.Slot == BattleState.GroundSlot && item.Tile is { } at && _map.TileAt(at.X, at.Y, at.Z) is var tile and >= 0) withItems.Add(tile);
        var covers = new BattleVoxelCover[trajectory.Count];
        for (var index = 0; index < covers.Length; index++)
        {
            var voxel = trajectory[index];
            var shadow = CastedShade(voxel, withItems);
            covers[index] = new BattleVoxelCover(shadow, IsVoxelUncovered(voxel with { Z = shadow }), IsVoxelUncovered(voxel));
        }
        return Array.AsReadOnly(covers);
    }

    /// <summary>
    /// TileEngine::castedShade: the height of the first thing under the voxel (a part or a unit, whoever sees it), 0 for none. The tiles that hold nothing at all (<c>Tile::isVoid</c>, so neither smoke nor
    /// items) are passed whole: a unit that reaches up into such a tile from the one below takes the shadow at most at that tile's bottom.
    /// </summary>
    internal int CastedShade(BattlePosition voxel, IReadOnlySet<int> withItems)
    {
        var start = voxel.Z;
        var at = BattleGeometry.TileOfVoxel(voxel);
        while (_map.TileAt(at.X, at.Y, at.Z) is var tile and >= 0 && _map.HasNoPartsOrSmoke(tile) && !withItems.Contains(tile) && _map.UnitAt(tile) is null)
        {
            start = at.Z * TileZ;
            at = at with { Z = at.Z - 1 };
        }
        var z = start;
        for (; z > 0; z--)
            if (VoxelCheck(voxel with { Z = z }, null) != BattleVoxelType.Empty) break;
        return z;
    }

    /// <summary>
    /// TileEngine::isVoxelVisible: false when an object part stands between the voxel and the player's eye, from three voxels above it to the top of its level. Only objects can cover it. The point moves a voxel
    /// east and south with each voxel it rises, as the reference's does, so it can leave the tile.
    /// </summary>
    internal bool IsVoxelUncovered(BattlePosition voxel)
    {
        var start = voxel.Z + 3; // a slight adjustment
        if (start / TileZ != voxel.Z / TileZ) return true;
        var end = start / TileZ * TileZ + TileZ;
        var (x, y) = (voxel.X, voxel.Y);
        for (var z = start; z < end; z++)
        {
            if (VoxelCheck(new BattlePosition(x, y, z), null) == BattleVoxelType.Object) return false;
            if (VoxelCheck(new BattlePosition(++x, y, z), null) == BattleVoxelType.Object) return false;
            if (VoxelCheck(new BattlePosition(x, ++y, z), null) == BattleVoxelType.Object) return false;
        }
        return true;
    }
}
