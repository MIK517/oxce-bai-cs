using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// <c>AIModule::brutalScoreFiringMode</c>, the score with which the brutal AI judges a shot, a throw or a strike at a target: the damage after the target's armor and
/// damage type, the chance to hit, the shots the time units left allow, and the blast's worth. A score of 0 or less is an attack the unit would not make. Reaction fire asks
/// it with the line of fire checked and the reaction form (Phase 7 branch 5 S9); the AI's own turn asks it with all its parameters (branch 6 S22).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>
    /// brutalScoreFiringMode(action, target, true, true): the action's actor scores the action at the target. Only the actions a reaction can be (a hit or a shot) are scored; a throw
    /// is the AI's turn's (<see cref="BrutalScoreFiringMode"/>).
    /// </summary>
    internal float ReactionScore(BattleAimAction action, BattleUnit target)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(target);
        if (action.Type == BattleActionType.Throw) throw new ArgumentOutOfRangeException(nameof(action), "A reaction is never a throw.");
        var actionTarget = action.Target;
        var score = BrutalScoreFiringMode(action.Actor, null, action.Type, action.Weapon, ref actionTarget, target, true, true);
        action.Target = actionTarget; // (getOriginVoxel changes the reaction action's target)
        return score;
    }

    /// <summary>
    /// <c>AIModule::brutalScoreFiringMode(action, target, checkLOF, reactionCheck)</c>: the unit scores the attack of the type with the weapon at the target (<paramref name="actionTarget"/>
    /// is the action's own target tile, which the arc and the origin read). A type or a weapon that is missing, a mode the weapon has no cost for, an ammunition it lacks, a throw of anything but the
    /// grenade from the belt (and that only while <paramref name="memory"/> says the unit holds one, at a target not in a danger zone) or fewer than one shot score 0. Without
    /// <paramref name="checkLineOfFire"/> the target is judged where its side last saw it for a blind shot, and a direct shot needs the clear sight and the quick line of fire from the unit's
    /// tile; the reference's clear sight there goes to its default position, the tile (0, 0, 0) (the default, zero-initialised position), which is kept. A throw at a target whose blind shot tile is not known
    /// scores 0 where the reference faults on a tile that does not exist (ADR 0042). A <paramref name="reactionCheck"/> counts a reaction worth at least one point of damage.
    /// </summary>
    internal float BrutalScoreFiringMode(BattleUnit unit, ClassicAiMemory? memory, BattleActionType type, BattleItem? weapon, BattlePosition actionTarget, BattleUnit target,
        bool checkLineOfFire, bool reactionCheck = false) =>
        BrutalScoreFiringMode(unit, memory, type, weapon, ref actionTarget, target, checkLineOfFire, reactionCheck);

    /// <summary>
    /// <see cref="BrutalScoreFiringMode(BattleUnit, ClassicAiMemory?, BattleActionType, BattleItem?, BattlePosition, BattleUnit, bool, bool)"/> with the action's own target kept: with the realistic accuracy
    /// <c>getOriginVoxel</c> moves the target of a shot that does not arc to the tile of the centre of the unit on it (a 2x2 unit's), and the caller's action keeps it for the modes it scores next.
    /// </summary>
    internal float BrutalScoreFiringMode(BattleUnit unit, ClassicAiMemory? memory, BattleActionType type, BattleItem? weapon, ref BattlePosition actionTarget, BattleUnit target,
        bool checkLineOfFire, bool reactionCheck = false)
    {
        // Sanity check first, if the passed action has no type or weapon, return 0.
        if (type == BattleActionType.None || weapon is null) return 0;
        var combat = weapon.BattleRule.Combat;
        var campaign = RequiredRules.Campaign;

        // Get base accuracy for the action
        float accuracy = FiringAccuracy(unit, weapon, type);
        var originPosition = unit.RequiredPosition;
        var targetPosition = target.RequiredPosition;
        var targetTile = Map.TileIndex(targetPosition);
        var blindPosition = CoordsOfTile(target.TileLastSpottedForBlindShotBy[(int)unit.Faction]);
        var distanceSquared = DistanceSquaredBetween(originPosition, checkLineOfFire ? targetPosition : blindPosition);
        var distance = MathF.Sqrt(DistanceSquaredBetween(originPosition, targetPosition));
        int tuTotal = unit.TimeUnits, energyTotal = unit.Energy;
        float explosionMod = 1;

        accuracy = ExtenderDropoff(weapon, type, distance, accuracy);
        if (combat.NoLosAccuracyPenalty != -1)
        {
            // Whether the AI thinks the target is in its sight: within the distance it sees a unit on that tile (by day, or at dark on a dark tile that does not burn), less the smoke.
            var targetArmor = ArmorOf(target);
            var ownArmor = ArmorOf(unit);
            var viewDistance = BattleSight.MaxViewDistance(unit.Vision.MaxViewDistanceAtDay, targetArmor.CamouflageAtDay, ownArmor.AntiCamouflageAtDay);
            if (Map.Shade(targetTile) > campaign.MaximumDarknessToSeeUnits && Map.Fire(targetTile) == 0)
                viewDistance = BattleSight.MaxViewDistance(unit.Vision.MaxViewDistanceAtDark, targetArmor.CamouflageAtDark, ownArmor.AntiCamouflageAtDark);
            var minViewDistance = campaign.MaximumViewDistance / (1.0 + Map.Smoke(targetTile) / 3.0);
            viewDistance = Math.Min(viewDistance, (int)minViewDistance);
            if (distance > viewDistance) accuracy = (float)(accuracy * (combat.NoLosAccuracyPenalty / 100.0));
        }

        if (type != BattleActionType.Throw && IsOutOfRange(weapon, distanceSquared)) accuracy = 0;
        if (type == BattleActionType.Hit)
        {
            var attackVoxel = new BattlePosition(originPosition.X * BattleGeometry.VoxelsPerTile + 8 * unit.ArmorSize, originPosition.Y * BattleGeometry.VoxelsPerTile + 8 * unit.ArmorSize,
                originPosition.Z * BattleGeometry.VoxelsPerLevel);
            var arc = ArcDirection(BattleGeometry.DirectionTo(CentreVoxel(target), attackVoxel), target.Direction);
            var penalty = 1.0f - arc * ArmorOf(target).MeleeDodgeBackPenalty / 4.0f;
            var dodge = MeleeDodge(target);
            if (dodge * penalty < accuracy) accuracy -= dodge * penalty;
            else accuracy = 0.01f;
            // We can definitely assume we'll be facing the target
            var directionToLook = BattleGeometry.DirectionTo(originPosition, targetPosition);
            if (checkLineOfFire && !ValidMeleeRange(originPosition, directionToLook, unit, target, out _)) accuracy = 0;
        }
        else if (ShouldAvoidMeleeRange(unit, target) && distance < 2) accuracy = 0;

        float numberOfShots = type switch
        {
            BattleActionType.AimedShot => combat.Aimed.Shots,
            BattleActionType.SnapShot => combat.Snap.Shots,
            BattleActionType.AutoShot => combat.Auto.Shots,
            BattleActionType.Hit => combat.Melee.Shots,
            _ => 1,
        };

        var cost = unit.ActionCost(weapon.BattleRule.ActionCosts, type);
        int tuCost = cost.Time, energyCost = cost.Energy;
        // Return a score of zero if this firing mode doesn't exist for this weapon
        if (tuCost == 0) return 0;
        float damage = 0;
        BattleItem? damageAmmo = null;
        var damageType = weapon.Rule.Damage;
        // Need to include TU cost of getting grenade from belt + priming if we're checking throwing
        if (type == BattleActionType.Throw && weapon == GrenadeFromBelt(unit))
        {
            if (memory is not { Grenade: true }) return 0;
            if (Map.Dangerous(targetTile)) return 0;
            if (!weapon.FuseEnabled)
            {
                tuCost += GrenadeToHandMoveCost(weapon);
                tuCost += unit.ActionCost(weapon.BattleRule.ActionCosts, BattleActionType.Prime).Time;
            }
            // We don't have several shots but we can hit several targets at once
            var radius = ExplosionRadius(weapon, new BattleAttack(type, unit, weapon));
            if (!checkLineOfFire && blindPosition == InvalidPosition) return 0;
            explosionMod = BrutalExplosiveEfficacy(checkLineOfFire ? targetPosition : blindPosition, unit, radius, true);
            explosionMod *= GrenadeRiddingUrgency(unit, memory);
        }
        else
        {
            if (type == BattleActionType.Throw) return 0;
            // action->weapon->getAmmoForAction(type): the non-const form, which also needs one use's full spendPerShot.
            if (ActionIndex(type) is not { } index || AmmoForActionWithMessage(weapon, index, out _, out _) is not { } ammo) return 0;
            damageAmmo = ammo;
            damage = ammo.Rule.Power;
            var radius = ExplosionRadius(ammo, new BattleAttack(type, unit, memory?.AttackAction.Weapon, ammo));
            if (radius > 0) explosionMod *= BrutalExplosiveEfficacy(targetPosition, unit, radius, false);
            var ammoCombat = ammo.BattleRule.Combat;
            if (ammoCombat.ShotgunPellets > 0) numberOfShots *= ammoCombat.ShotgunPellets;
            damageType = ammo.Rule.Damage;
        }

        // The power bonus is mutually exclusive with the ammunition's damage, so that a laser's power does not count twice.
        var powerBonus = PowerBonus(weapon, new BattleAttack(type, unit, weapon, damageAmmo));
        if (powerBonus != 0) damage = powerBonus;

        var armor = ArmorOf(target);
        var sides = armor.Sides;
        var relevantArmor = type == BattleActionType.Throw ? sides[BattleUnit.SideUnder] : SideArmor(sides, SideFacingToPosition(target, originPosition));
        var damageRange = (float)(1.0 + campaign.Interception.DamageRange / 100.0);
        damage *= (uint)damageType.ResistType < (uint)armor.DamageModifiers.Count ? armor.DamageModifiers[damageType.ResistType] : 1f;
        float armorPreDamage = damageType.ArmorPreFinalDamage((int)damage, Random);
        damage = (damage * damageRange - relevantArmor) / 2.0f;
        // a reaction is worth at least one point of damage
        damage = reactionCheck ? Math.Max(1.0f, damage) : Math.Max(0.0f, damage);
        if (damage <= 0 && armorPreDamage <= 0) return 0;
        float damageTypeMod = 0;
        if (damage > 0)
        {
            var shot = (int)damage;
            damageTypeMod += damageType.HealthFinalDamage(shot, Random) / damage;
            damageTypeMod += damageType.WoundFinalDamage(shot, Random) / damage;
            damageTypeMod += damageType.StunFinalDamage(shot, Random) / (2 * damage);
            if (damageType.ArmorFinalDamage(shot, Random) > 0) damageTypeMod += damageType.ArmorFinalDamage(shot, Random) / (3 * damage);
            if (damageType.MoraleFinalDamage(shot, Random) > 0) damageTypeMod += damageType.MoraleFinalDamage(shot, Random) / (5 * damage);
            if (damageType.EnergyFinalDamage(shot, Random) > 0) damageTypeMod += damageType.EnergyFinalDamage(shot, Random) / (10 * damage);
            if (damageType.ManaFinalDamage(shot, Random) > 0) damageTypeMod += damageType.ManaFinalDamage(shot, Random) / (10 * damage);
            if (damageType.TimeFinalDamage(shot, Random) > 0) damageTypeMod += damageType.TimeFinalDamage(shot, Random) / (10 * damage);
            // a target already caught in a grenade's blast this turn is worth half
            if (target.Position is not null && Map.Dangerous(targetTile)) damage /= 2.0f;
        }
        else damageTypeMod = 1.0f / 3.0f;

        var attacks = (float)tuTotal / tuCost;
        if (energyCost > 0) attacks = Math.Min(attacks, (float)energyTotal / energyCost);
        numberOfShots *= attacks;
        if (numberOfShots < 1) return 0;

        accuracy /= 100.0f;
        // Apply a modifier for higher/lower hit-chance when closer/further from the target. But not for melee-attacks.
        if (type != BattleActionType.Hit && !Options.RealisticAccuracy)
        {
            if (accuracy > 0) accuracy += Math.Max(1 - accuracy, 0.0f) / distance;
            accuracy = Math.Min(1.0f, accuracy);
        }

        double targetQuality = 1;
        var originAction = new BattleAimAction(unit, type, weapon, actionTarget);
        var origin = Sight().OriginVoxel(originAction);
        actionTarget = originAction.Target;
        // Melee-attacks have their own validity check (above).
        if (type != BattleActionType.Hit)
        {
            var arcing = ArcingShot(weapon, type) || type == BattleActionType.Throw;
            if (arcing)
            {
                if (!ValidateArcingShot(new BattleAimAction(unit, type, weapon, actionTarget))) return 0;
            }
            else if (checkLineOfFire)
            {
                if (!Sight().CanTargetUnit(origin, targetTile, out _, unit)) return 0;
                if (Options.RealisticAccuracy)
                {
                    targetQuality = Sight().AiExposure(origin, targetTile, unit);
                    if (targetQuality < BattleSight.AiEpsilon) return 0;
                }
            }
            // The reference's clear sight goes to a position it never set: the tile (0, 0, 0).
            else if (!ClearSight(unit, originPosition, default) || !QuickLineOfFire(unit, originPosition, target, true, true)) return 0;
        }
        return (float)((damage + armorPreDamage) * accuracy * numberOfShots * explosionMod * targetQuality * damageTypeMod);
    }
}
