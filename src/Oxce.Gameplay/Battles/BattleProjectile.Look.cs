using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>What a projectile's flight tells the client (Phase 8 branch 3 S5): the drawing values <c>Projectile</c>'s constructor picks and the display of the realistic accuracy's roll.</summary>
internal sealed partial class BattleProjectile
{
    /// <summary>
    /// The roll the accuracy made, for a client to show; null when no option shows it (<c>battleRealisticDisplayRolls</c> for X-COM's units, <c>battleRealisticDisplayOthersRolls</c> for the
    /// others), under the classic accuracy and for a shot at the shooter's own tile.
    /// </summary>
    public BattleAccuracyRoll? Roll { get; private set; }

    /// <summary>
    /// Projectile::Projectile: the ammunition's bullet sprite, vapour and speed, each with the weapon's where the ammunition leaves it at its "none" value (a vapour probability of 5 is one, as the reference tests it,
    /// though the rules' default is 15); a self-fed weapon's speed counts once. A throw shows its item.
    /// </summary>
    public BattleProjectileLook LookOf(BattleItem weapon, BattleItem ammo, bool cameraFollows)
    {
        // (The reference subtracts the origin's tile, not its voxel, so nearly every shot is reversed; an arcing shot has the target voxel 0, 0, 0 here.)
        if (_action.Type == BattleActionType.Throw)
            return new BattleProjectileLook(-1, weapon.ItemType, 0, 0, -1, 0, 0, _reversed, false, cameraFollows);
        var own = ammo.BattleRule.Presentation;
        var other = weapon.BattleRule.Presentation;
        var vapor = own.VaporAt(_battle.Depth);
        var otherVapor = other.VaporAt(_battle.Depth);
        return new BattleProjectileLook(own.BulletSprite != -1 ? own.BulletSprite : other.BulletSprite, "", own.BulletSpeed, ammo != weapon ? other.BulletSpeed : 0,
            vapor.Color != -1 ? vapor.Color : otherVapor.Color, vapor.Density != -1 ? vapor.Density : otherVapor.Density,
            vapor.Probability != 5 ? vapor.Probability : otherVapor.Probability, _reversed, ammo.BattleRule.Combat.ShotgunPellets != 0, cameraFollows)
        {
            WeaponType = weapon.ItemType,
            AmmoType = ammo.ItemType,
        };
    }

    private bool ShowsRolls => _action.Actor.Faction == BattleFaction.Player ? _battle.Options.RealisticDisplayRolls : _battle.Options.RealisticDisplayOthersRolls;
}
