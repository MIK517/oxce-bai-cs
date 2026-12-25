using Oxce.Core.Random;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The reference's <c>Projectile</c> as the client has it: a shot or a throw on the way that the host has worked out, of which the player is shown the voxels that the side saw. Of those that it did not see
/// (<see cref="UnitFired.Gaps"/>) only their number is told, and the projectile is not shown while it passes them.
/// </summary>
public sealed class Projectile
{
    /// <summary>Position::TileXY and TileZ.</summary>
    internal const int TileWidth = 16, LevelHeight = 24;

    /// <summary>The vapour's directions are those of the way from so many voxels behind the projectile to as many before it.</summary>
    private const int VaporReach = 4;

    private readonly UnitFired _shot;
    private readonly int _speed;
    private readonly float _distanceMax;
    private readonly Action<Projectile> _leaveVapor;
    private float _distance;

    /// <summary>For each voxel of the whole way its number among those that the side saw, or for one that it did not the complement of the one before; null when it saw all.</summary>
    private readonly int[]? _seen;
    private readonly int _length;
    private int _at;

    /// <param name="shot">The shot, with its look and at least one voxel, or with the length of a way that is not seen.</param>
    /// <param name="speed">The voxels that it moves in a call (<see cref="BattleProjectileLook.SpeedAt"/>).</param>
    /// <param name="cameraFollows">Whether the map goes with it.</param>
    /// <param name="leaveVapor">Asked at every voxel of a projectile with vapour.</param>
    internal Projectile(UnitFired shot, int speed, bool cameraFollows, Action<Projectile> leaveVapor)
    {
        (_shot, _speed, CameraFollows, _leaveVapor) = (shot, Math.Max(1, speed), cameraFollows, leaveVapor);
        for (var index = 0; index < shot.Trajectory.Count; index++) _distanceMax += BattleProjectileLook.StepOf(shot.Trajectory, index);
        _length = shot.Trajectory.Count;
        if (shot.Gaps.Count == 0) return;
        foreach (var gap in shot.Gaps) _length += gap.Voxels;
        // Nothing is told of the way before the first voxel and after the last but how many there are, so its length is that of the voxels between them.
        var voxelLength = VoxelLength(shot.Trajectory);
        foreach (var gap in shot.Gaps)
        {
            if (gap.After == 0) _distance += gap.Voxels * voxelLength;
            if (gap.After == 0 || gap.After == shot.Trajectory.Count) _distanceMax += gap.Voxels * voxelLength;
        }
        _seen = new int[_length];
        var (at, seen) = (0, 0);
        foreach (var gap in shot.Gaps)
        {
            while (seen < gap.After) _seen[at++] = seen++;
            for (var voxel = 0; voxel < gap.Voxels; voxel++) _seen[at++] = ~Math.Max(0, seen - 1);
        }
        while (at < _length) _seen[at++] = seen++;
    }

    /// <summary>The length of one voxel of a line, as its ends have it; 1 without two of them.</summary>
    private static float VoxelLength(IReadOnlyList<BattlePosition> way)
    {
        if (way.Count < 2) return 1;
        var (x, y, z) = (way[^1].X - way[0].X, way[^1].Y - way[0].Y, way[^1].Z - way[0].Z);
        var steps = Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z)));
        return steps == 0 ? 1 : (float)Math.Sqrt(x * x + y * y + z * z) / steps;
    }

    /// <summary>Whether the side sees it where it is now (Map's <c>_projectileInFOV</c>).</summary>
    public bool IsSeen => IsSeenAt(0);

    internal bool IsSeenAt(int offset) => IndexAt(offset) >= 0;

    public BattleProjectileLook Look => _shot.Look!;

    /// <summary>The weapon, or what is thrown.</summary>
    public int ItemId => _shot.ItemId;

    /// <summary>Map::getFollowProjectile.</summary>
    public bool CameraFollows { get; }

    /// <summary>Projectile::getPosition: the voxel it is at.</summary>
    public BattlePosition Position => PositionAt(0);

    /// <summary>Projectile::getPosition with an offset, which stops at both ends; for a voxel that the side does not see the last one before it that it does.</summary>
    public BattlePosition PositionAt(int offset) => _shot.Trajectory[IndexAt(offset) is var index && index < 0 ? ~index : index];

    /// <summary>What covers the voxel at an offset, and where its shadow falls.</summary>
    internal BattleVoxelCover CoverAt(int offset) => _shot.Covers[IndexAt(offset)];

    internal static BattlePosition TileOf(BattlePosition voxel) => new(voxel.X / TileWidth, voxel.Y / TileWidth, voxel.Z / LevelHeight);

    private int IndexAt(int offset) => Math.Clamp(_at + offset, 0, _length - 1) is var at && _seen is null ? at : _seen[at];

    /// <summary>Projectile::move.</summary>
    /// <returns>False at the end of the way.</returns>
    public bool Move()
    {
        for (var step = 0; step < _speed; step++)
        {
            if (_at + 1 >= _length) return false;
            _at++;
            if (IndexAt(0) is var seen && seen < 0) continue;
            _distance += BattleProjectileLook.StepOf(_shot.Trajectory, seen);
            if (Look.VaporColor != -1) _leaveVapor(this);
        }
        return true;
    }

    /// <summary>Projectile::skipTrajectory.</summary>
    public void Skip()
    {
        while (Move())
        {
        }
    }

    /// <summary>Projectile::addVaporCloud, with the client's own draws: the particles that it leaves at its voxel, if it leaves any there.</summary>
    internal void AddVapor(VaporClouds vapor, IBattleSceneScripts scripts, IRandomSource random)
    {
        if (random.NextInclusive(0, 99) >= Look.VaporProbability) return;
        const int accuracy = VaporParticle.Accuracy;
        var (from, to) = (PositionAt(-VaporReach), PositionAt(VaporReach));
        var way = new BattlePosition((to.X - from.X) * accuracy, (to.Y - from.Y) * accuracy, (to.Z - from.Z) * accuracy);
        BattlePosition forward, right, up;
        if (way == default) (forward, right, up) = (new(accuracy, 0, 0), new(0, accuracy, 0), new(0, 0, accuracy));
        else if (way is { X: 0, Y: 0 }) (forward, right, up) = (new(0, 0, accuracy), new(0, accuracy, 0), new(-accuracy, 0, 0));
        else
        {
            forward = Normalized(way);
            right = Normalized(Cross(new(0, 0, accuracy), forward));
            up = Cross(forward, right);
        }
        var cloud = new BattleVaporCloud(_shot.ItemId, Look.WeaponType, _shot.AmmoItemId, Look.AmmoType, Look.VaporDensity, (int)(_distance * accuracy), (int)(_distanceMax * accuracy), forward, right, up);
        for (var number = 0; number < Look.VaporDensity; number++)
        {
            var density = random.NextInclusive(48, 224);
            var start = new BattleVaporParticle(Look.VaporColor, default, default, default, accuracy / 2, density, random.NextInclusive(32, 44));
            var made = scripts.Vapor(cloud, number, start, random);
            if (made.Color >= 0) vapor.Add(Position, made);
        }
    }

    /// <summary>VectNormalize of fmath.h, to the length of a voxel.</summary>
    private static BattlePosition Normalized(BattlePosition of)
    {
        const int scale = VaporParticle.Accuracy;
        var dot = ((long)of.X * of.X + (long)of.Y * of.Y + (long)of.Z * of.Z) / scale;
        if (dot <= 0) return default;
        var length = (long)Math.Sqrt(dot * scale);
        return new((int)((long)of.X * scale / length), (int)((long)of.Y * scale / length), (int)((long)of.Z * scale / length));
    }

    /// <summary>VectCrossProduct of fmath.h, of two that are a voxel long.</summary>
    private static BattlePosition Cross(BattlePosition a, BattlePosition b)
    {
        const int scale = VaporParticle.Accuracy;
        return new((a.Y * b.Z - a.Z * b.Y) / scale, (a.Z * b.X - a.X * b.Z) / scale, (a.X * b.Y - a.Y * b.X) / scale);
    }
}
