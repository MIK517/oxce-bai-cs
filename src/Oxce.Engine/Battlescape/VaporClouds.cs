using System.Runtime.InteropServices;
using Oxce.Core.Random;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>The reference's <c>Particle</c>: a bit of the vapour that a shot leaves, inside a tile, in 256ths of a voxel. Its numbers are as wide as there, since a script may give it any.</summary>
internal struct VaporParticle
{
    /// <summary>Particle::SubVoxelAccuracy.</summary>
    public const int Accuracy = 256;

    /// <summary>Particle::LayerAccuracy: the back and the front half of each level.</summary>
    public const int LayersOfLevel = 2;

    private const int TileWidth = Projectile.TileWidth * Accuracy, LevelHeight = Projectile.LevelHeight * Accuracy;

    private readonly byte _drift;
    private readonly short _accelerationX, _accelerationY, _accelerationZ;
    private short _x, _y, _z, _velocityX, _velocityY, _velocityZ;
    private byte _life, _layer;

    public VaporParticle(BattlePosition voxel, in BattleVaporParticle made)
    {
        _layer = (byte)(voxel.Z / Projectile.LevelHeight * LayersOfLevel);
        _x = (short)(voxel.X % Projectile.TileWidth * Accuracy + made.Offset.X);
        _y = (short)(voxel.Y % Projectile.TileWidth * Accuracy + made.Offset.Y);
        _z = (short)(voxel.Z % Projectile.LevelHeight * Accuracy + made.Offset.Z);
        (_velocityX, _velocityY, _velocityZ) = ((short)made.Velocity.X, (short)made.Velocity.Y, (short)made.Velocity.Z);
        (_accelerationX, _accelerationY, _accelerationZ) = ((short)made.Acceleration.X, (short)made.Acceleration.Y, (short)made.Acceleration.Z);
        (_drift, Color, _life) = ((byte)made.Drift, (byte)made.Color, (byte)made.Lifetime);
        Size = made.Density switch { < 100 => 3, < 125 => 2, < 150 => 1, _ => 0 };
    }

    /// <summary>The tint of the transparency tables.</summary>
    public byte Color { get; }

    /// <summary>How many of its four pixels it leaves out.</summary>
    public byte Size { get; }

    /// <summary>getLayerZ.</summary>
    public readonly int Layer => _layer;

    /// <summary>The level of opacity, 0 to 3, and the place on the screen from the tile's.</summary>
    public int Opacity { get; private set; }
    public int OffsetX { get; private set; }
    public int OffsetY { get; private set; }

    /// <summary>Particle::animate.</summary>
    /// <returns>False at the end of its life.</returns>
    public bool Animate(IRandomSource random)
    {
        _life--;
        _x = (short)(_x + random.NextInclusive(-_drift, _drift) + _velocityX);
        _y = (short)(_y + random.NextInclusive(-_drift, _drift) + _velocityY);
        _z = (short)(_z + random.NextInclusive(-_drift, _drift) + _velocityZ);
        (_velocityX, _velocityY, _velocityZ) = ((short)(_velocityX + _accelerationX), (short)(_velocityY + _accelerationY), (short)(_velocityZ + _accelerationZ));
        return _life != 0;
    }

    /// <summary>Particle::updateScreenPosition.</summary>
    /// <returns>The tiles and levels by which it has left its tile.</returns>
    public BattlePosition Place()
    {
        var left = new BattlePosition(Leave(ref _x, TileWidth), Leave(ref _y, TileWidth), Leave(ref _z, LevelHeight));
        // In the front half of the tile it is on the higher layer.
        _layer = (byte)((_layer + left.Z * LayersOfLevel) & 0xFE | (_x + _y > TileWidth ? 1 : 0));
        var (x, y, z) = (_x / Accuracy, _y / Accuracy, _z / Accuracy);
        OffsetX = x - y;
        OffsetY = x / 2 + y / 2 - z - _layer / LayersOfLevel * Projectile.LevelHeight;
        Opacity = Math.Min((_life + 7) / 10, 3);
        return left;

        static int Leave(ref short at, int size)
        {
            var tiles = (short)(at + size) / size - 1;
            at = (short)(at - tiles * size);
            return tiles;
        }
    }
}

/// <summary>Map's <c>_vaporParticles</c> and <c>_vaporParticlesInit</c>: the vapour over the map by the column of tiles. A new particle shows from the next step of the map's animation on.</summary>
/// <param name="width">The map's width.</param>
/// <param name="length">The map's length.</param>
/// <param name="tints">The number of tints that the content has.</param>
internal sealed class VaporClouds(int width, int length, Func<int> tints)
{
    private static readonly Comparison<VaporParticle> ByLayer = static (one, other) => one.Layer.CompareTo(other.Layer);

    /// <summary>A column's particles, sorted by their layer.</summary>
    private readonly List<VaporParticle>?[] _columns = new List<VaporParticle>?[width * length];
    private readonly List<(int Column, VaporParticle Particle)> _new = [];

    /// <summary>The particles that are drawn.</summary>
    public int Count { get; private set; }

    public bool IsEmpty => Count == 0;

    /// <summary>A particle that a projectile leaves at a voxel (<c>Map::addVaporParticle</c>); none of a tint that the content does not have.</summary>
    public void Add(BattlePosition voxel, in BattleVaporParticle made)
    {
        var particle = new VaporParticle(voxel, made);
        if (particle.Color >= tints()) return;
        var left = particle.Place();
        Add(voxel.X / Projectile.TileWidth + left.X, voxel.Y / Projectile.TileWidth + left.Y, particle);
    }

    private void Add(int x, int y, in VaporParticle particle)
    {
        if (x >= 0 && x < width && y >= 0 && y < length) _new.Add((y * width + x, particle));
    }

    /// <summary>The vapour's part of Map::animate.</summary>
    public void Animate(IRandomSource random)
    {
        if (Count != 0)
            for (var index = 0; index < _columns.Length; index++)
            {
                if (_columns[index] is not { Count: > 0 } column) continue;
                var kept = 0;
                var particles = CollectionsMarshal.AsSpan(column);
                foreach (ref var particle in particles)
                {
                    if (!particle.Animate(random)) continue;
                    var left = particle.Place();
                    if (left != default) Add(index % width + left.X, index / width + left.Y, particle);
                    else particles[kept++] = particle;
                }
                Count -= column.Count - kept;
                column.RemoveRange(kept, column.Count - kept);
                column.Sort(ByLayer);
            }
        foreach (var (index, particle) in _new)
        {
            var column = _columns[index] ??= [];
            var place = 0;
            while (place < column.Count && column[place].Layer < particle.Layer) place++;
            column.Insert(place, particle);
            Count++;
        }
        _new.Clear();
    }

    /// <summary>Map::getVaporParticle: the particles of a column from the layer <paramref name="first"/> to the one before <paramref name="end"/>.</summary>
    public ReadOnlySpan<VaporParticle> At(int x, int y, int first, int end)
    {
        if (_columns[y * width + x] is not { Count: > 0 } column) return default;
        var all = CollectionsMarshal.AsSpan(column);
        var from = 0;
        while (from < all.Length && all[from].Layer < first) from++;
        var to = from;
        while (to < all.Length && all[to].Layer < end) to++;
        return all[from..to];
    }
}
