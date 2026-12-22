using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The realistic accuracy's half of <c>Projectile</c> (Phase 7 branch 8 S19b4): <c>applyAccuracyRealistic</c>, <c>shotNeedsProtection</c> and <c>calculateMissingTrajectoryRA</c>. A shot under
/// <c>battleRealisticAccuracy</c> rolls its chance to hit (the cursor's number with the cover and the sniper bonus) and aims at an exposed voxel of the target on a hit, at a voxel that covers it
/// on a hit to cover, and at a deviation round the visible part of it on a miss. A launch, a throw, an arcing shot, a shotgun's and a spray's shot keep the classic accuracy. The
/// display of the rolls (<c>battleRealisticDisplayRolls</c>) is <see cref="Roll"/>.
/// </summary>
internal sealed partial class BattleProjectile
{
    private const int TileXy = 16;
    private const int TileZ = 24;

    /// <summary>std::round: halves away from zero.</summary>
    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    private static int DistanceSquared(BattlePosition a, BattlePosition b)
    {
        var x = a.X - b.X;
        var y = a.Y - b.Y;
        var z = a.Z - b.Z;
        return x * x + y * y + z * z;
    }

    /// <summary>
    /// RNG::generate(min, max) of the reference. A range with the minimum above the maximum (a firing skill so high that the deviation turns negative) is a negative <c>int</c> that the
    /// reference's modulus converts to a huge unsigned number, so the draw is a value of the whole 32 bit range (ADR 0047).
    /// </summary>
    private int Generate(int minimum, int maximum) => minimum <= maximum ? _battle.Random.NextInclusive(minimum, maximum) : _battle.Random.NextInclusive(int.MinValue, int.MaxValue);

    /// <summary>
    /// Projectile::applyAccuracyRealistic: the new target voxel from the accuracy. A shot at the shooter's own tile aims at the floor under the weapon, with a tiny variation (it draws twice
    /// and does not extend the line). Else the accuracy loses its dropoff by the distance in tiles (to the nearest voxel of a visible target unit, from the origin; to the target voxel
    /// of anything else, from the shooter's own origin), a share without sight of the target, and is rolled through the hit chance table of the target's size with the exposure of the
    /// unit scaled by the cover efficiency, plus half of an excess above 100 (<c>battleRealisticImprovedAimed</c>), against a draw of 1 to 100.
    /// </summary>
    internal void ApplyAccuracyRealistic(BattlePosition origin, ref BattlePosition target, double accuracy, bool keepRange, bool extendLine)
    {
        var targetTile = _map.TileAt(target.X / TileXy, target.Y / TileXy, target.Z / TileZ);
        if (targetTile < 0) return;
        var weapon = _action.Weapon;
        var type = _action.Type;
        var ammo = type is BattleActionType.Launch or BattleActionType.Throw ? null : _battle.AmmoForActionType(weapon, type);
        var isShotgun = ammo is not null && ammo.BattleRule.Combat.ShotgunPellets != 0 && ammo.Rule.Damage.IsDirect;
        // For any action incompatible with the realistic accuracy, the classic accuracy.
        if (type is BattleActionType.Launch or BattleActionType.Throw || BattleState.ArcingShot(weapon, type) || isShotgun || _action.SprayTargeting)
        {
            ApplyAccuracy(origin, ref target, accuracy, keepRange, extendLine);
            return;
        }

        var shooter = _action.Actor;
        var options = _battle.Options;
        var combat = _rules.Campaign.Combat;
        var targetSize = 1;
        var hasLos = false;
        var exposure = 0.0;
        int distanceVoxels;
        var coverEfficiency = BattleSight.CoverEfficiencyOf(options.RealisticCoverEfficiency);
        var coverCoefficient = coverEfficiency / 100.0;
        var exposed = new List<BattlePosition>();
        var covered = new List<BattlePosition>();

        var targetUnit = _battle.Field.OverlappingUnit(targetTile);
        if (targetUnit is not null && targetUnit == shooter)
        {
            // Trying to shoot yourself? Target the floor under the weapon with tiny variations.
            var x = origin.X + Generate(-1, 1);
            var y = origin.Y + Generate(-1, 1);
            target = new BattlePosition(x, y, shooter.RequiredPosition.Z * TileZ);
            return;
        }

        if (targetUnit is not null && targetUnit.IsVisibleToPlayer(_rules))
        {
            // Get the distance and the exposure.
            targetTile = _map.TileIndex(targetUnit.RequiredPosition);
            targetSize = targetUnit.ArmorSize;
            exposure = _sight.CheckVoxelExposure(origin, targetTile, shooter, exposed, false, covered);
            distanceVoxels = _sight.DistanceToPositionPrecise(targetUnit, origin) - shooter.RadiusVoxels(_rules);
        }
        else
        {
            // Get the distance to the target tile (Position::distance is a float, and the difference truncates into an int).
            var tempOrigin = _sight.OriginVoxel(_action, shooter.RequiredPosition);
            distanceVoxels = (int)((float)Math.Sqrt(DistanceSquared(tempOrigin, target)) - shooter.RadiusVoxels(_rules));
        }
        var exposedCount = exposed.Count;
        var distance = (double)distanceVoxels / TileXy;

        // Apply the distance limits.
        var dropoff = BattleState.CalculateLimits(weapon, type, out var upperLimit, out var lowerLimit, options.ExtenderAccuracy, _battle.Depth);
        var accuracyLoss = 0.0;
        if (Round(distance) > upperLimit) accuracyLoss = dropoff * (distance - upperLimit) / 100;
        else if (Round(distance) < lowerLimit) accuracyLoss = dropoff * (lowerLimit - distance) / 100;
        accuracy = Math.Max(0.0, accuracy - accuracyLoss);

        // Apply the penalty for having no line of sight to the target.
        var noLosAccuracyPenalty = weapon.BattleRule.Combat.NoLosAccuracyPenalty;
        if (noLosAccuracyPenalty != -1)
        {
            var tile = _map.TileAt(target.X / TileXy, target.Y / TileXy, target.Z / TileZ);
            if (tile >= 0)
            {
                // The line of sight to a unit can be told only if it stands on the target tile.
                hasLos = _battle.UnitOnTile(tile) is not null ? _sight.Visible(shooter, tile) : _sight.IsTileInLos(_action, tile, false);
                if (!hasLos) accuracy = accuracy * noLosAccuracyPenalty / 100;
            }
        }

        var snipingBonus = accuracy > 1.0 ? Round((accuracy * 100 - 100) / 2) : 0;
        var isSniperShot = snipingBonus > 0;
        var isTargetObject = _map.MapData(targetTile, BattleTilePart.ObjectPart) is not null;

        // Now convert the values to integers.
        var accuracyInteger = Round(100 * accuracy);
        var distanceInteger = Math.Max(Round(distance), 1);
        var table = combat.HitChances(targetSize);
        var rawChanceToHit = BattleState.HitChance(distanceInteger, accuracyInteger, table);
        var coveredChanceToHit = rawChanceToHit;

        // Apply the exposure.
        if (exposedCount > 0 && coverEfficiency != 0)
        {
            accuracyInteger = Round(100 * (accuracy * coverCoefficient * exposure + accuracy * (1 - coverCoefficient)));
            coveredChanceToHit = BattleState.HitChance(distanceInteger, accuracyInteger, table);
        }

        if (options.RealisticImprovedAimed && isSniperShot)
        {
            rawChanceToHit += snipingBonus;
            coveredChanceToHit += snipingBonus;
        }

        var accuracyCheck = Generate(1, 100);
        var hitSuccessful = accuracyCheck <= coveredChanceToHit;
        var hitToCover = !hitSuccessful && accuracyCheck <= rawChanceToHit;
        var hitNoSuicide = false;

        // Calculate the final target point.
        if (hitSuccessful && exposedCount > 0) target = exposed[Generate(0, exposedCount - 1)]; // "hitting" a visible unit: a random exposed voxel
        else if (hitSuccessful && targetUnit is not null)
        {
            // "Hitting" a hidden unit: the middle of its voxel's tile.
            target = new BattlePosition(target.X - (target.X % TileXy - TileXy / 2), target.Y - (target.Y % TileXy - TileXy / 2), target.Z - (target.Z % TileZ - TileZ / 2));
        }
        else if (hitSuccessful && isTargetObject)
        {
            // "Hitting" a tile with an object: just leave it as it is.
        }
        else if (hitSuccessful) target = target with { X = target.X + Generate(-3, 3), Y = target.Y + Generate(-3, 3) }; // "hitting" an empty tile: some deviation in the XY plane (the Z one leads to obvious misses)
        else if (hitToCover && covered.Count > 0)
        {
            // "Hitting" the cover.
            if (ShotNeedsProtection(origin, covered, shooter.Faction, distanceVoxels))
            {
                hitNoSuicide = true;
                target = CalculateMissingTrajectory(origin, target, shooter, targetUnit, distanceVoxels, exposed);
            }
            else target = covered[Generate(0, covered.Count - 1)]; // a random covered voxel
        }
        else target = CalculateMissingTrajectory(origin, target, shooter, targetUnit, distanceVoxels, exposed); // we missed: a line of fire with a realistic deviation

        if (ShowsRolls)
        {
            var outcome = hitSuccessful ? BattleAccuracyOutcome.Hit : hitNoSuicide ? BattleAccuracyOutcome.Protect : hitToCover ? BattleAccuracyOutcome.Cover : BattleAccuracyOutcome.Miss;
            Roll = new BattleAccuracyRoll(targetUnit is not null && targetUnit.IsVisibleToPlayer(_rules) ? Round(exposure * 100) : null, coveredChanceToHit, rawChanceToHit,
                options.RealisticImprovedAimed && isSniperShot ? snipingBonus : 0, accuracyCheck, outcome);
        }

        if (extendLine)
        {
            double maxRange = keepRange ? distanceVoxels : 16 * 1000; // 1000 tiles
            if (type == BattleActionType.Hit) maxRange = 46; // up to 2 tiles diagonally (as in the case of reaper against reaper)
            ExtendLine(origin, ref target, maxRange);
        }
    }

    /// <summary>
    /// Projectile::shotNeedsProtection: removes from the covered voxels those a player's shot should not be sent at (within the suicide protection distance of the origin, a splash weapon's, or
    /// a voxel of a friend); true when none is left. Only the player's side is protected, a forced shot and a close target are not.
    /// </summary>
    internal bool ShotNeedsProtection(BattlePosition origin, List<BattlePosition> coveredVoxels, BattleFaction faction, int distanceVoxels)
    {
        if (faction != BattleFaction.Player) return false;
        if (coveredVoxels.Count == 0) return true; // doesn't matter, just return from here
        if (_action.CtrlPressed) return false; // don't protect forced shots (the raw Ctrl, whatever Options::forceFire says)
        var ammo = _battle.AmmoForActionType(_action.Weapon, _action.Type);
        var isSplashDamage = ammo is not null && !ammo.Rule.Damage.IsDirect;
        var protectionDistance = _rules.Campaign.Combat.SuicideProtectionDistance;
        if (distanceVoxels < protectionDistance) return false; // don't protect against a close target

        var protectionDistanceSquared = protectionDistance * protectionDistance;
        var unprotected = new List<BattlePosition>(coveredVoxels.Count);
        foreach (var voxel in coveredVoxels)
        {
            if (DistanceSquared(origin, voxel) > protectionDistanceSquared) unprotected.Add(voxel); // a far voxel: the protection is removed
            else
            {
                if (isSplashDamage) continue; // suicide protection
                var tile = _map.TileAt(voxel.X / TileXy, voxel.Y / TileXy, voxel.Z / TileZ);
                if (tile >= 0 && _battle.Field.OverlappingUnit(tile) is { } victim && victim.Faction == faction) continue; // friendly fire protection
                unprotected.Add(voxel);
            }
        }
        coveredVoxels.Clear();
        coveredVoxels.AddRange(unprotected);
        return coveredVoxels.Count == 0; // no safe voxels found
    }

    /// <summary>
    /// Projectile::calculateMissingTrajectoryRA: a voxel to send a missing shot at: round the centre of the exposed part of the target (or the target voxel when none is exposed, lowered for a
    /// big unit or a splash weapon), deviated by the shot's type, the distance, the weapon, kneeling and the shooter's skill, 10 tries of each of 5 growing deviations; the first that is
    /// behind the centre, inside the circle and misses (a line that ends on another unit or outside the target's box, for a target unit; any line for no unit, outside the virtual box).
    /// Else the floor under the target.
    /// </summary>
    internal BattlePosition CalculateMissingTrajectory(BattlePosition origin, BattlePosition target, BattleUnit shooter, BattleUnit? targetUnit, int distanceVoxels, List<BattlePosition> exposedVoxels)
    {
        var isCtrlPressed = _action.CtrlPressed;
        var isPlayer = shooter.Faction == BattleFaction.Player;
        var combat = _rules.Campaign.Combat;
        var exposedCount = exposedVoxels.Count;
        var targetTile = _map.TileAt(target.X / TileXy, target.Y / TileXy, target.Z / TileZ);

        var targetSize = 1;
        var heightRange = 12; // targeting an empty terrain tile uses this size for the fire deviation
        var unitRadius = 4; // and this radius
        var targetMinHeight = target.Z - target.Z % TileZ - (targetTile >= 0 ? _map.TerrainLevel(targetTile) : 0);
        var unitMinX = target.X - unitRadius - 1;
        var unitMinY = target.Y - unitRadius - 1;
        var unitMaxX = target.X + unitRadius + 1;
        var unitMaxY = target.Y + unitRadius + 1; // the "virtual" unit's bounds for targeting an empty tile
        if (targetUnit is not null)
        {
            // Finding the boundaries of the target unit.
            targetMinHeight += targetUnit.FloatHeightOf(_rules);
            heightRange = !targetUnit.IsOut ? targetUnit.HeightOf(_rules) : 12;
            unitRadius = targetUnit.RadiusVoxels(_rules);
            targetSize = targetUnit.ArmorSize;
            var centreX = targetUnit.RequiredPosition.X * TileXy + 8 * targetSize;
            var centreY = targetUnit.RequiredPosition.Y * TileXy + 8 * targetSize;
            unitMinX = centreX - unitRadius - 1;
            unitMinY = centreY - unitRadius - 1;
            unitMaxX = centreX + unitRadius + 1;
            unitMaxY = centreY + unitRadius + 1;
        }
        var targetMaxHeight = targetMinHeight + heightRange;

        var visibleCenter = target; // no exposed voxels? Use the initial target point as the unit's centre
        if (exposedCount != 0)
        {
            // Find the centre of the exposed part: the arithmetic mean of all the exposed voxels.
            long sumX = 0, sumY = 0, sumZ = 0;
            foreach (var voxel in exposedVoxels)
            {
                sumX += voxel.X;
                sumY += voxel.Y;
                sumZ += voxel.Z;
            }
            visibleCenter = new BattlePosition(Round((double)sumX / exposedCount), Round((double)sumY / exposedCount), Round((double)sumZ / exposedCount));
        }

        // Lower the aim for big units or with explosive weapons.
        var ammo = _battle.AmmoForActionType(_action.Weapon, _action.Type);
        var isSplashDamage = ammo is not null && !ammo.Rule.Damage.IsDirect;
        if (!isCtrlPressed && targetUnit is not null && (targetSize == 2 || isSplashDamage)) visibleCenter = visibleCenter with { Z = visibleCenter.Z - heightRange / 3 };

        var spread = _battle.Options.RealisticShotDispersion == 0 ? combat.SpreadRealistic : combat.SpreadNormal; // (the reference indexes an array of two)
        var shotTypeDeviation = _action.Type switch
        {
            BattleActionType.AimedShot => spread.Aimed,
            BattleActionType.SnapShot => spread.Snap,
            _ => spread.Auto,
        };
        var oneHandWeaponDeviation = _action.Weapon.Rule.TwoHanded ? 0 : spread.OneHand; // less dispersion with two-handers
        var kneelDeviation = shooter.Kneeled ? spread.Kneel : 0;
        var accuracyDeviation = (50 - shooter.Stats.Firing) / 10;
        var distanceDeviationCoefficient = (double)distanceVoxels / (10 * TileXy);
        var deviation = (int)((spread.Distance + oneHandWeaponDeviation + kneelDeviation + shotTypeDeviation + accuracyDeviation * 2) * distanceDeviationCoefficient);

        // Modify the horizontal and vertical deviations (float arithmetic, as the reference's coefficients are floats).
        var horizontalDeviation = (int)MathF.Round(deviation * spread.Horizontal, MidpointRounding.AwayFromZero);
        var verticalDeviation = (int)MathF.Round(deviation * spread.Vertical, MidpointRounding.AwayFromZero);

        var trajectory = new List<BattlePosition>();
        for (var i = 0; i < 5; ++i) // the maximum possible additional deviation is 5, in case you're extremely unlucky
        {
            for (var j = 0; j < 10; ++j) // randomly try to "shoot" at different points round the centre of the visible part
            {
                // (The reference stores the sums in a Position's Sint16 members.)
                var deviate = visibleCenter;
                deviate = deviate with { X = BattleSight.Wrap16(deviate.X + Generate(-horizontalDeviation, horizontalDeviation)) };
                deviate = deviate with { Y = BattleSight.Wrap16(deviate.Y + Generate(-horizontalDeviation, horizontalDeviation)) };
                deviate = deviate with { Z = BattleSight.Wrap16(deviate.Z + Generate(-verticalDeviation, verticalDeviation)) };

                // A point in an invalid tile.
                if (_map.TileAt(deviate.X / TileXy, deviate.Y / TileXy, deviate.Z / TileZ) < 0) continue;
                // A point between the shooter and the target is no good: it must be close to the normal of the line of sight, or behind the target.
                if (DistanceSquared(origin, deviate) < DistanceSquared(origin, visibleCenter)) continue;
                // Remove the diagonal skew.
                var skewX = visibleCenter.X - deviate.X;
                var skewY = visibleCenter.Y - deviate.Y;
                if (skewX * skewX + skewY * skewY > horizontalDeviation * horizontalDeviation) continue;

                trajectory.Clear();
                var test = _sight.CalculateLineVoxel(origin, deviate, false, trajectory, shooter);

                // Skip a trajectory that hits near the shooter, to prevent destroying cover or blowing the shooter up with an explosive weapon.
                if (isPlayer && !isCtrlPressed && trajectory.Count > 0 && distanceVoxels > TileXy &&
                    DistanceSquared(origin, trajectory[0]) < combat.SuicideProtectionDistance * combat.SuicideProtectionDistance) continue; // no suicides please

                if (targetUnit is not null && test != BattleVoxelType.Unit || targetUnit is null && test == BattleVoxelType.Unit) return deviate; // we successfully missed the target
                if (targetUnit is not null && trajectory.Count > 0)
                {
                    var impact = trajectory[0];
                    if (impact.X >= unitMinX && impact.X <= unitMaxX && impact.Y >= unitMinY && impact.Y <= unitMaxY && impact.Z >= targetMinHeight && impact.Z <= targetMaxHeight)
                        continue; // we hit our target, which is not what we want
                    return deviate;
                }
                if (deviate.X >= unitMinX && deviate.X <= unitMaxX && deviate.Y >= unitMinY && deviate.Y <= unitMaxY && deviate.Z >= targetMinHeight && deviate.Z <= targetMaxHeight)
                    continue; // we hit our virtual target, which is not what we want
                return deviate;
            }

            // Tried to miss many times but failed? Increase the deviation slightly and try again.
            ++horizontalDeviation;
            ++verticalDeviation;
        }

        // Can't miss after even more tries? Shoot at the ground under the target and call it a day.
        return target with { Z = target.Z - target.Z % TileZ };
    }
}
