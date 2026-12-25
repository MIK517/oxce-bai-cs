using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// How a projectile looks and flies (<c>Projectile::Projectile</c>): the ammunition's values, with the weapon's where the ammunition has none.
/// <see cref="Sprite"/> is the first of the bullet's 35 particle frames in <c>Projectiles</c> or <c>UnderwaterProjectiles</c> (by the battle's depth), -1 for none;
/// a throw has none and shows its item instead, whose type is <see cref="ItemType"/> ("" for a shot). <see cref="VaporColor"/> is an index of the transparency tables (-1 for no vapour), with
/// the particles of a cloud and the chance in percent of one at each voxel. <see cref="Reversed"/> draws the particles from the last to the first. An <see cref="Instant"/> projectile is at its end as soon as it is
/// fired (<c>skipTrajectory</c> for ammunition with pellets), leaving only its vapour. <see cref="CameraFollows"/> is the weapon's <c>followProjectiles</c> for the action (Alt held is the client's own).
/// </summary>
public sealed record BattleProjectileLook(int Sprite, string ItemType, int AmmoSpeed, int WeaponSpeed, int VaporColor, int VaporDensity, int VaporProbability, bool Reversed, bool Instant, bool CameraFollows)
{
    /// <summary>The types of the weapon and of the ammunition, whose scripts make the particles of the vapour (<c>vaporParticleWeapon</c>, <c>vaporParticleAmmo</c>); "" for a throw.</summary>
    public string WeaponType { get; init; } = "";
    public string AmmoType { get; init; } = "";

    /// <summary>TileEngine::trajectoryStepSize: the length that one voxel of a trajectory stands for.</summary>
    public static float StepOf(IReadOnlyList<BattlePosition> path, int index)
    {
        ArgumentNullException.ThrowIfNull(path);
        if ((uint)index >= (uint)path.Count) return 0.0f;
        if (index > 2) return 0.5f * Distance(path[index], path[index - 2]);
        return index != 0 ? Distance(path[1], path[0]) : 0.0f;
    }

    private static float Distance(BattlePosition one, BattlePosition other)
    {
        var (x, y, z) = (one.X - other.X, one.Y - other.Y, one.Z - other.Z);
        return (float)Math.Sqrt(x * x + y * y + z * z);
    }

    /// <summary>
    /// The voxels the projectile moves in a frame: <c>Options::battleFireSpeed</c> with the ammunition's and the weapon's <c>bulletSpeed</c>, never under 1; for a throw
    /// <c>battleThrownSpeed</c>, or the fire speed when that is 0. The options are the client's.
    /// </summary>
    public int SpeedAt(int fireSpeed, int thrownSpeed) => Speed(ItemType.Length != 0, AmmoSpeed, WeaponSpeed, fireSpeed, thrownSpeed);

    internal static int Speed(bool thrown, int ammoSpeed, int weaponSpeed, int fireSpeed, int thrownSpeed) =>
        thrown ? thrownSpeed > 0 ? thrownSpeed : fireSpeed : Math.Max(1, Math.Max(1, fireSpeed + ammoSpeed) + weaponSpeed);
}

/// <summary>A stretch of a flight that a side does not see: so many voxels, after the first <paramref name="After"/> of those that it sees.</summary>
public readonly record struct BattleFlightGap(int After, int Voxels);

/// <summary>What tells the time of a flight of which a side sees nothing: the speeds of its look, whether it is a throw, whether it is at its end at once, and whether the camera would follow it.</summary>
public sealed record BattleUnseenFlight(int AmmoSpeed, int WeaponSpeed, bool Thrown, bool Instant, bool CameraFollows)
{
    /// <inheritdoc cref="BattleProjectileLook.SpeedAt"/>
    public int SpeedAt(int fireSpeed, int thrownSpeed) => BattleProjectileLook.Speed(Thrown, AmmoSpeed, WeaponSpeed, fireSpeed, thrownSpeed);
}

/// <summary>
/// What the drawing asks the host about one voxel of a flight (<c>Map::drawTerrain</c>): the height the shadow falls on under it (<c>TileEngine::castedShade</c>), and whether the shadow there and the
/// projectile itself are drawn, or an object part in front of them covers them (<c>isVoxelVisible</c>, which knows no side).
/// </summary>
public readonly record struct BattleVoxelCover(int ShadowZ, bool ShadowShown, bool Shown);

/// <summary>What a roll of the realistic accuracy came to, as <c>applyAccuracyRealistic</c> prints it.</summary>
public enum BattleAccuracyOutcome
{
    /// <summary>The action is not one the realistic accuracy rolls (a throw, a launch, an arcing, shotgun or spray shot): "Fallback to vanilla accuracy", with no number.</summary>
    Classic,
    Hit,
    Cover,

    /// <summary>The roll hit the cover, but every covered voxel was too close to the shooter or a friend: the shot misses instead.</summary>
    Protect,
    Miss,
}

/// <summary>
/// The roll of a shot under <c>battleRealisticAccuracy</c>, for the line that <c>battleRealisticDisplayRolls</c> (X-COM's shots) and <c>battleRealisticDisplayOthersRolls</c> show:
/// the share of the target that is exposed in percent (null when no visible unit was aimed at: the line then shows only <see cref="RawChance"/>), the chance to hit with the target's cover and
/// without it, the sniper bonus in both (0 for none) and the roll of 1 to 100.
/// </summary>
public sealed record BattleAccuracyRoll(int? Exposure, int CoveredChance, int RawChance, int SniperBonus, int Roll, BattleAccuracyOutcome Outcome);

/// <summary>
/// Something that stopped a line of fire (<c>Tile::setObstacle</c>), which <c>Map</c> pulses for 2.5 seconds: a part of the tile, or with <see cref="Part"/> null the unit that stands on it.
/// </summary>
public sealed record BattleObstacleView(BattlePosition Position, BattleTilePart? Part, int UnitId = -1);

/// <summary>
/// One of a shotgun's other pellets landed (<c>ProjectileFlyBState::think</c>, whose first pellet is <see cref="UnitFired"/>'s): the voxel, what it hit (<see cref="UnitFired.Impact"/>'s values), and
/// the first frame in <c>SMOKE.PCK</c> and number of frames of its hit animation. A pellet has no flight to show, and one that hit nothing or left the map raises nothing. Raised before what the pellet hits changes.
/// </summary>
public sealed record UnitPelletLanded(int UnitId, int ItemId, int AmmoItemId, BattlePosition Voxel, int Impact, int Sprite, int Frames) : ICampaignEvent;
