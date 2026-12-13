using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The realistic accuracy's half of <c>TileEngine</c> and <c>BattleUnit</c> (Phase 7 branch 8 S19b3): <c>checkVoxelExposure</c>, the share of a unit's cylinder a line of fire from a voxel
/// reaches, and <c>BattleUnit::distance3dToPositionPrecise</c>.
/// </summary>
internal sealed partial class BattleSight
{
    /// <summary><c>Mod::AccuracyModConfig::coverEfficiency</c>: the percentage of the accuracy the target's exposure scales, by <c>battleRealisticCoverEfficiency</c>.</summary>
    internal static readonly int[] CoverEfficiency = [0, 30, 50, 70, 100];

    /// <summary>The cover efficiency of the option's index, clamped to the table (one place for the shot, the cursor and the spotting units; branch audit X-L4).</summary>
    internal static int CoverEfficiencyOf(int option) => CoverEfficiency[Math.Clamp(option, 0, CoverEfficiency.Length - 1)];

    /// <summary>The origins a realistic exposure is measured from: the centre, and with off-centre shooting the left and right too (the centre first, whose values a better side overwrites).</summary>
    internal static IReadOnlyList<BattleActionOrigin> RealisticOrigins(bool offCentre) => offCentre ? OriginsCentreLeftRight : OriginsCentreOnly;

    private static readonly BattleActionOrigin[] OriginsCentreOnly = [BattleActionOrigin.Centre];
    private static readonly BattleActionOrigin[] OriginsCentreLeftRight = [BattleActionOrigin.Centre, BattleActionOrigin.Left, BattleActionOrigin.Right];

    /// <summary><c>AIModule.cpp</c>'s <c>EPSILON</c>: an exposure under it is no line of fire.</summary>
    internal const double AiEpsilon = 0.00001;

    /// <summary><c>checkVoxelExposure(&amp;origin, tile, _unit)</c> as the AI calls it: the default arguments (nothing collected, the simple mode).</summary>
    internal double AiExposure(BattlePosition originVoxel, int tile, BattleUnit unit) => CheckVoxelExposure(originVoxel, tile, unit, null, true);

    /// <summary>
    /// The target an action keeps after <c>getOriginVoxel</c>: with the realistic accuracy a shot that does not arc aims at the tile of the centre of the unit on the target tile (the AI reads the changed
    /// target of its origin action afterwards).
    /// </summary>
    internal BattlePosition OriginTarget(BattlePosition target, bool arcing) => _battle.Options.RealisticAccuracy && !arcing ? RealisticTarget(target) : target;

    /// <summary>BattleUnit::BIG_MAX_RADIUS.</summary>
    private const int BigMaxRadius = 15;

    /// <summary>
    /// TileEngine::checkVoxelExposure (without its debug dump): how exposed the unit on the tile is to a line from the origin voxel, as the share (0 to 1) of the
    /// voxels of its cylinder the lines reach, every second height and every voxel of the radius (a simple mode, forced for the unit under AI control, only those a divider selects). The
    /// voxels reached are added to <paramref name="exposedVoxels"/>. A unit that exposes under a tenth is looked at again from the near and far points of its top or bottom, for 0.05 each.
    /// A line that ends within the peek distance of its origin does not count against the exposure.
    /// A line that something else stops (not a peek) adds the voxel it stopped at to <paramref name="coveredVoxels"/> (S19b4: the miss that hits cover).
    /// </summary>
    internal double CheckVoxelExposure(BattlePosition originVoxel, int tile, BattleUnit? excludeUnit, List<BattlePosition>? exposedVoxels, bool isSimpleMode,
        List<BattlePosition>? coveredVoxels = null)
    {
        if (excludeUnit is not null && IsAiControlled(excludeUnit)) isSimpleMode = true;
        var targetUnit = _battle.UnitOnTile(tile);
        if (targetUnit is null || targetUnit == excludeUnit) return 0; // no unit in this tile (even if it elevated and appearing in it), or self
        var targetPosition = targetUnit.RequiredPosition;
        var targetVoxel = new BattlePosition(targetPosition.X * TileXy, targetPosition.Y * TileXy, targetPosition.Z * TileZ);
        var targetFloatHeight = targetUnit.FloatHeightOf(_rules);
        var targetMinHeight = targetVoxel.Z - _map.TerrainLevel(tile) + targetFloatHeight;
        var heightRange = !targetUnit.IsOut ? targetUnit.HeightOf(_rules) : 12;
        var targetMaxHeight = targetMinHeight + heightRange;
        var unitRadius = targetUnit.RadiusVoxels(_rules);
        var targetSize = targetUnit.ArmorSize;
        targetVoxel = targetVoxel with { X = targetVoxel.X + 8 * targetSize, Y = targetVoxel.Y + 8 * targetSize }; // centre of the unit
        var minX = targetVoxel.X - unitRadius - 1;
        var minY = targetVoxel.Y - unitRadius - 1;
        var maxX = targetVoxel.X + unitRadius + 1;
        var maxY = targetVoxel.Y + unitRadius + 1;

        // The slice's points, in view space: sliceTargets[unitRadius] stays (0, 0).
        Span<int> sliceX = stackalloc int[2 * BigMaxRadius + 1];
        Span<int> sliceY = stackalloc int[2 * BigMaxRadius + 1];
        var relativeX = targetVoxel.X - originVoxel.X;
        var relativeY = targetVoxel.Y - originVoxel.Y;
        for (var testRadius = unitRadius; testRadius > 0; testRadius--)
        {
            var normal = testRadius / Math.Sqrt((double)(relativeX * relativeX + relativeY * relativeY));
            var x = FloorToInt(relativeY * normal + 0.5);
            var y = FloorToInt(-relativeX * normal + 0.5);
            sliceX[unitRadius - testRadius] = x;
            sliceY[unitRadius - testRadius] = y;
            sliceX[unitRadius + testRadius] = -x;
            sliceY[unitRadius + testRadius] = -y;
        }
        var frontX = sliceX[0];
        var frontY = sliceY[0];

        var total = 0;
        var visible = 0;
        // A floating unit's bottom is above the voxels below it; heights 0 and 1 of a tile cannot be checked.
        var bottomHeight = targetMinHeight + 1;
        var floorElevation = targetMinHeight % TileZ;
        if (floorElevation < 2) bottomHeight = targetMinHeight - floorElevation + 2;
        var simplifyDivider = targetSize == 2 ? 4 : Math.Max(unitRadius, 1); // (a radius of 0 divides by zero in the reference, ADR 0047)
        var peekDistanceSquared = _rules.Campaign.Combat.PeekDistance * _rules.Campaign.Combat.PeekDistance;
        var trajectory = new List<BattlePosition>(1);

        // Whether the line from the origin to the voxel hits the unit within its box; null when it hits something else, which counts unless it was a peek.
        bool? Scan(BattlePosition scanVoxel, out bool peek)
        {
            trajectory.Clear();
            var test = CalculateLineVoxel(originVoxel, scanVoxel, false, trajectory, excludeUnit);
            peek = trajectory.Count > 0 && VoxelDistanceSquared(originVoxel, trajectory[0]) <= peekDistanceSquared;
            if (test == BattleVoxelType.Unit)
            {
                var impact = trajectory[0];
                if (impact.X >= minX && impact.X <= maxX && impact.Y >= minY && impact.Y <= maxY && impact.Z >= targetMinHeight + 1 && impact.Z <= targetMaxHeight) return true;
                return false;
            }
            return test == BattleVoxelType.Empty ? null : false;
        }

        for (var height = targetMaxHeight; height >= bottomHeight; height -= 2)
        {
            for (var j = 0; j <= unitRadius * 2; j++)
            {
                if (isSimpleMode && (height + j) % simplifyDivider != 0) continue; // scan every N-th voxel
                total++;
                var scanVoxel = new BattlePosition(Wrap16(targetVoxel.X + sliceX[j]), Wrap16(targetVoxel.Y + sliceY[j]), height);
                switch (Scan(scanVoxel, out var peek))
                {
                    case true:
                        visible++;
                        exposedVoxels?.Add(scanVoxel);
                        break;
                    case false:
                        if (peek) total--;
                        else if (trajectory.Count > 0) coveredVoxels?.Add(trajectory[0]);
                        break;
                    default: // nothing in the way of the line, or a peek
                        total--;
                        break;
                }
            }
            // An additional bottom layer for a unit of an odd height.
            if (targetFloatHeight > 1 && heightRange % 2 == 0 && height - bottomHeight == 1) height++;
        }
        var exposure = (double)visible / total;
        if (exposure < 0.1)
        {
            // The near and far parts of the cylinder: aiming from above, the top back and the bottom front points; from below, the bottom back and the top front.
            var aimFromAbove = originVoxel.Z > targetMaxHeight;
            var aimFromBelow = originVoxel.Z < targetMinHeight + 1;
            if (!aimFromAbove && !aimFromBelow) return exposure; // aiming horizontally, no further voxels can be seen
            // The front and back scan points (the slice's first point turned a quarter), the near one first.
            var nearHeight = aimFromBelow ? targetMaxHeight : targetMinHeight + 1;
            var farHeight = aimFromBelow ? targetMinHeight + 1 : targetMaxHeight;
            var near = new BattlePosition(Wrap16(targetVoxel.X + frontY), Wrap16(targetVoxel.Y - frontX), nearHeight);
            var far = new BattlePosition(Wrap16(targetVoxel.X - frontY), Wrap16(targetVoxel.Y + frontX), farHeight);
            foreach (var scanVoxel in (ReadOnlySpan<BattlePosition>)[near, far])
            {
                var scan = Scan(scanVoxel, out var peek);
                if (scan == false && !peek && trajectory.Count > 0) coveredVoxels?.Add(trajectory[0]);
                if (scan != true) continue;
                exposure += 0.05;
                exposedVoxels?.Add(scanVoxel);
            }
        }
        return exposure;
    }

    /// <summary>
    /// <c>(int)floor(value)</c> as the reference's x64 build computes it: a NaN or a value out of the range of an int becomes <see cref="int.MinValue"/> (the C++ conversion is undefined there;
    /// .NET would give 0 for a NaN, ADR 0047). A shooter straight above or below a target unit has no horizontal distance to it and its slice offsets are NaN.
    /// </summary>
    internal static int FloorToInt(double value)
    {
        var floor = Math.Floor(value);
        return double.IsNaN(floor) || floor < int.MinValue || floor > int.MaxValue ? int.MinValue : (int)floor;
    }

    /// <summary>The store into a <c>Position</c>'s <c>Sint16</c> member: the low 16 bits of the sum, signed (ADR 0047). A slice offset of <see cref="int.MinValue"/> keeps the target's own coordinate.</summary>
    internal static int Wrap16(int value) => unchecked((short)value);

    /// <summary>The squared distance between two voxels.</summary>
    private static int VoxelDistanceSquared(BattlePosition a, BattlePosition b)
    {
        var x = a.X - b.X;
        var y = a.Y - b.Y;
        var z = a.Z - b.Z;
        return x * x + y * y + z * z;
    }

    /// <summary>
    /// BattleUnit::distance3dToPositionPrecise: the distance in voxels from the unit's bounding box (its radius around the centre of its tiles, from its floor to its top) to a voxel: the
    /// vertical gap when the voxel is above or below the box, the horizontal one past the radius, the two together past a corner, 0 inside.
    /// </summary>
    internal int DistanceToPositionPrecise(BattleUnit unit, BattlePosition voxel)
    {
        var position = unit.RequiredPosition;
        var centreX = position.X * TileXy + 8 * unit.ArmorSize;
        var centreY = position.Y * TileXy + 8 * unit.ArmorSize;
        var radius = unit.RadiusVoxels(_rules);
        var bottom = position.Z * TileZ + unit.FloatHeightOf(_rules) - _map.TerrainLevel(_map.TileIndex(position));
        var top = bottom + unit.HeightOf(_rules);
        var isAbove = voxel.Z > top;
        var isBelow = voxel.Z < bottom;
        var isInside = voxel.X >= centreX - radius && voxel.X <= centreX + radius && voxel.Y >= centreY - radius && voxel.Y <= centreY + radius;
        if (isInside && isAbove) return voxel.Z - top;
        if (isInside && isBelow) return bottom - voxel.Z;
        if (isInside) return 0;
        var dx = centreX - voxel.X;
        var dy = centreY - voxel.Y;
        var horizontal = (int)Math.Ceiling(Math.Sqrt(dx * dx + dy * dy)) - radius;
        if (!isAbove && !isBelow) return horizontal;
        var vertical = isAbove ? voxel.Z - top : bottom - voxel.Z;
        return (int)Math.Ceiling(Math.Sqrt(horizontal * horizontal + vertical * vertical));
    }
}
