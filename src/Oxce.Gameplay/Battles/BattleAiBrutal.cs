using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The brutal AI's targets and attacks in place (Phase 7 branch 6 S22): <c>brutalValidTarget</c>, <c>brutalSelectSpottedUnitForSniper</c> and <c>brutalExtendedFireModeChoice</c> over
/// <see cref="BattleState.BrutalScoreFiringMode"/>, <c>damagePotential</c>, <c>projectileMayHarmFriends</c>, <c>inRangeOfAnyFriend</c>, <c>maxExtenderRangeWith</c> and
/// <c>grenadeRiddingUrgency</c>. A helper takes the AI's unit as the first argument (the reference's <c>_unit</c>) and its <see cref="ClassicAiMemory"/> where the reference reads the module's fields.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>
    /// The time units the brutal AI counts for moving a grenade to the hand (<c>weapon->getMoveToCost(getInventoryLeftHand())</c>: the slot's cost to the left hand, 0 when free, else the item's
    /// move cost percentage of it, at least 1). A move with no cost entry is 0 (ADR 0042).
    /// </summary>
    private int GrenadeToHandMoveCost(BattleItem grenade) =>
        Inventory.Section(grenade.Slot) is { } from && Inventory.Section(LeftHand) is { } to && BattleInventory.MoveToCost(grenade, from, to) is { } move ? move : 0;

    private static readonly BattleActionType[] DamageActionTypes =
        [BattleActionType.AimedShot, BattleActionType.SnapShot, BattleActionType.AutoShot, BattleActionType.Throw, BattleActionType.Hit];

    /// <summary>
    /// <c>AIModule::brutalValidTarget</c>: an enemy that is not out, not ignored by the AI and not an ally, that the unit sees (the AI's cheat mode below 0, unless
    /// <paramref name="moveMode"/>), that the unit's side sees or the AI cheats for (mode 2 and over), or any (a move's or a psi attack's target counts the cheat mode as at least 0).
    /// </summary>
    internal bool BrutalValidTarget(BattleUnit unit, BattleUnit? target, bool moveMode = false, bool psiMode = false)
    {
        if (target is null || target.IsOut || IgnoredByAi(target) || IsAiAlly(unit, target)) return false;
        var mode = AiCheatModeOf(unit);
        if (psiMode) mode = Math.Max(mode, 0);
        if (mode < 0 && !moveMode) return unit.HasVisibleUnit(target) && IsAiEnemy(unit, target);
        if (mode < 2 || moveMode) return (VisibleToAnyFriend(unit, target) || mode >= 2) && IsAiEnemy(unit, target);
        return IsAiEnemy(unit, target);
    }

    /// <summary>
    /// <c>AIModule::maxExtenderRangeWith</c>: without <c>battleUFOExtenderAccuracy</c> the range of the unit's main hand weapon, 1 for a melee weapon and 0 without one (the time units do
    /// not change it); with it the highest range of a mode the unit can pay with fewer than the time units (the aimed, snap and auto ranges, the throw range of a grenade, 1 for a melee cost),
    /// at most the weapon's maximum range.
    /// </summary>
    internal int MaxExtenderRangeWith(BattleUnit unit, int timeUnits)
    {
        if (MainHandWeapon(unit) is not { } weapon) return 0;
        var combat = weapon.BattleRule.Combat;
        if (!Options.ExtenderAccuracy) return weapon.Rule.BattleType == RuntimeBattleItem.MeleeBattleType ? 1 : combat.MaxRange;
        var costs = weapon.BattleRule.ActionCosts;
        var highest = 0;
        // (the rule's cost must be positive, then the unit's own cost of the mode must be under the time units)
        bool Affordable(string key, BattleActionType type) => costs.Of(key).Cost.Time > 0 && unit.ActionCost(costs, type).Time < timeUnits;
        if (Affordable(RuntimeItemActionCosts.Aimed, BattleActionType.AimedShot)) highest = combat.Aimed.Range;
        if (Affordable(RuntimeItemActionCosts.Snap, BattleActionType.SnapShot)) highest = Math.Max(highest, combat.Snap.Range);
        if (Affordable(RuntimeItemActionCosts.Auto, BattleActionType.AutoShot)) highest = Math.Max(highest, combat.Auto.Range);
        if (weapon.Rule.BattleType == RuntimeBattleItem.GrenadeBattleType && Affordable(RuntimeItemActionCosts.Throw, BattleActionType.Throw)) highest = Math.Max(highest, combat.ThrowRange);
        if (Affordable(RuntimeItemActionCosts.Melee, BattleActionType.Hit)) highest = Math.Max(highest, 1);
        return Math.Min(highest, combat.MaxRange);
    }

    /// <summary>
    /// With <c>battleUFOExtenderAccuracy</c> the AI's own score loses accuracy past the mode's range and below the minimum range (<c>brutalScoreFiringMode</c> and <c>damagePotential</c>;
    /// a throw is never scored by it). The player's shots do it in <see cref="CalculateLimits"/>.
    /// </summary>
    internal float ExtenderDropoff(BattleItem weapon, BattleActionType type, float distance, float accuracy)
    {
        if (!Options.ExtenderAccuracy || type == BattleActionType.Throw) return accuracy;
        var combat = weapon.BattleRule.Combat;
        var upperLimit = type == BattleActionType.AimedShot ? combat.Aimed.Range : type == BattleActionType.AutoShot ? combat.Auto.Range : combat.Snap.Range;
        var lowerLimit = combat.MinRange;
        if (distance > upperLimit) accuracy -= (distance - upperLimit) * combat.Dropoff;
        else if (distance < lowerLimit) accuracy -= (lowerLimit - distance) * combat.Dropoff;
        return accuracy;
    }

    /// <summary>
    /// <c>AIModule::projectileMayHarmFriends</c>: a unit of the AI's side that is not out (not the unit itself) stands on a tile of the line from the start to the target, the start
    /// excluded.
    /// </summary>
    internal bool ProjectileMayHarmFriends(BattleUnit unit, BattlePosition start, BattlePosition target)
    {
        var trajectory = new List<BattlePosition>();
        Sight().CalculateLineTile(start, target, trajectory);
        foreach (var visited in trajectory)
        {
            if (visited == start || !Contains(visited)) continue;
            if (UnitOnTile(Map.TileIndex(visited)) is { } standing && IsAiAlly(unit, standing) && !standing.IsOut && standing != unit) return true;
        }
        return false;
    }

    /// <summary><c>AIModule::inRangeOfAnyFriend</c>: a unit of the unit's own side that is not out has a weapon range (with all its time units) greater than its distance to the position.</summary>
    internal bool InRangeOfAnyFriend(BattleUnit unit, BattlePosition position)
    {
        foreach (var ally in _units)
        {
            if (ally.IsOut || ally.Faction != unit.Faction) continue;
            if (MaxExtenderRangeWith(ally, MaxTimeUnitsOf(ally)) > MathF.Sqrt(DistanceSquaredBetween(ally.RequiredPosition, position))) return true;
        }
        return false;
    }

    /// <summary>
    /// <c>AIModule::grenadeRiddingUrgency</c>: a unit that holds a primed grenade (<paramref name="memory"/> says it has one) wants to be rid of it by the more the blast would hurt
    /// its own side where it stands (1 less the blast's worth for the units the unit sees); 1 for a unit that has none.
    /// </summary>
    internal float GrenadeRiddingUrgency(BattleUnit unit, ClassicAiMemory? memory)
    {
        if (memory is { Grenade: true } && GrenadeFromBelt(unit) is { FuseEnabled: true } grenade)
        {
            var radius = ExplosionRadius(grenade, new BattleAttack(BattleActionType.Throw, unit, grenade));
            return 1 + -1 * BrutalExplosiveEfficacy(unit.RequiredPosition, unit, radius, true, true);
        }
        return 1;
    }

    /// <summary>
    /// The weapons the brutal AI weighs (<c>damagePotential</c> and <c>brutalSelectSpottedUnitForSniper</c>): the right and the left hand's, the melee utility weapon, the special firearm and, when
    /// the unit holds one, the grenade from the belt.
    /// </summary>
    private List<BattleItem> BrutalWeapons(BattleUnit unit, ClassicAiMemory memory)
    {
        var weapons = new List<BattleItem>(5);
        if (HandWeapon(unit, RightHand) is { } right) weapons.Add(right);
        if (HandWeapon(unit, LeftHand) is { } left) weapons.Add(left);
        if (UtilityWeapon(unit, RuntimeBattleItem.MeleeBattleType) is { } melee) weapons.Add(melee);
        if (SpecialWeapon(unit, RuntimeBattleItem.FirearmBattleType) is { } special) weapons.Add(special);
        if (memory.Grenade && GrenadeFromBelt(unit) is { } grenade) weapons.Add(grenade);
        return weapons;
    }

    /// <summary>
    /// <c>AIModule::damagePotential</c>: the most damage the unit could do to the target standing where it is, from the position, with the time units and energy given: for each weapon and
    /// each of its modes the damage of one use (power after the target's armor and resistance, the chance to hit, the shots and the blast's worth) times as many uses as the unit can pay for
    /// (one for a throw) up to those that kill the target, with a tenth of the overkill and the damage of the uses left over (not for a throw). The best of the modes, and of the weapons.
    /// A shotgun's pellets count for no mode that has a shots setting (the reference overwrites them).
    /// </summary>
    internal float DamagePotential(BattleUnit unit, ClassicAiMemory memory, BattlePosition position, BattleUnit target, int timeUnitsTotal, int energyTotal)
    {
        float overall = 0;
        var weapons = BrutalWeapons(unit, memory);
        var targetPosition = target.RequiredPosition;
        var targetTile = Map.TileIndex(targetPosition);
        var distanceSquared = DistanceSquaredBetween(position, targetPosition);
        var distance = MathF.Sqrt(distanceSquared);
        var campaign = RequiredRules.Campaign;
        var belt = GrenadeFromBelt(unit);
        var armor = ArmorOf(target);
        foreach (var weapon in weapons)
        {
            float maxForWeapon = 0;
            var combat = weapon.BattleRule.Combat;
            foreach (var type in DamageActionTypes)
            {
                float explosionMod = 1;
                float numberOfShots = 1;
                float rawPower = 0;
                var cost = unit.ActionCost(weapon.BattleRule.ActionCosts, type);
                int tuCost = cost.Time, energyCost = cost.Energy;
                if (type == BattleActionType.Throw && weapon == belt)
                {
                    if (!memory.Grenade || Map.Dangerous(targetTile)) continue;
                    if (!belt!.FuseEnabled)
                    {
                        tuCost += GrenadeToHandMoveCost(belt);
                        tuCost += unit.ActionCost(belt.BattleRule.ActionCosts, BattleActionType.Prime).Time;
                    }
                    // We don't have several shots but we can hit several targets at once
                    var radius = ExplosionRadius(weapon, new BattleAttack(type, unit, weapon));
                    explosionMod = BrutalExplosiveEfficacy(targetPosition, unit, radius, true);
                    explosionMod *= GrenadeRiddingUrgency(unit, memory);
                }
                else
                {
                    if (type == BattleActionType.Throw) continue;
                    if (NonConstAmmoForAction(weapon, type) is not { } ammo) continue;
                    rawPower = ammo.Rule.Power;
                    var radius = ExplosionRadius(ammo, new BattleAttack(type, unit, memory.AttackAction.Weapon, ammo));
                    if (radius > 0) explosionMod *= BrutalExplosiveEfficacy(targetPosition, unit, radius, false);
                    if (ammo.BattleRule.Combat.ShotgunPellets > 0) numberOfShots *= ammo.BattleRule.Combat.ShotgunPellets;
                }

                // Get base accuracy for the action
                float accuracy = FiringAccuracy(unit, weapon, type);
                accuracy = ExtenderDropoff(weapon, type, distance, accuracy);
                if (combat.NoLosAccuracyPenalty != -1)
                {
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
                    var attackVoxel = new BattlePosition(position.X * BattleGeometry.VoxelsPerTile + 8 * unit.ArmorSize, position.Y * BattleGeometry.VoxelsPerTile + 8 * unit.ArmorSize,
                        position.Z * BattleGeometry.VoxelsPerLevel);
                    var arc = ArcDirection(BattleGeometry.DirectionTo(CentreVoxel(target), attackVoxel), target.Direction);
                    var penalty = 1.0f - arc * armor.MeleeDodgeBackPenalty / 4.0f;
                    var dodge = MeleeDodge(target);
                    if (dodge * penalty < accuracy) accuracy -= dodge * penalty;
                    else accuracy = 0.01f;
                    // We can definitely assume we'll be facing the target
                    if (!ValidMeleeRange(position, BattleGeometry.DirectionTo(position, targetPosition), unit, target, out _)) accuracy = 0;
                }
                else if (ShouldAvoidMeleeRange(unit, target) && distance < 2) accuracy = 0;

                numberOfShots = type switch
                {
                    BattleActionType.AimedShot => combat.Aimed.Shots,
                    BattleActionType.SnapShot => combat.Snap.Shots,
                    BattleActionType.AutoShot => combat.Auto.Shots,
                    BattleActionType.Hit => combat.Melee.Shots,
                    _ => numberOfShots,
                };

                // check next firing mode if current one doesn't exist for this weapon
                if (tuCost == 0) continue;
                var possibleActions = timeUnitsTotal / tuCost;
                if (energyCost > 0) possibleActions = Math.Min(possibleActions, energyTotal / energyCost);
                if (type == BattleActionType.Throw) possibleActions = Math.Min(possibleActions, 1);
                // If we don't have enough TU/Energy for even a single action, skip.
                if (possibleActions < 1) continue;

                if (NonConstAmmoForAction(weapon, type) is { } loaded) rawPower = Math.Max(rawPower, (float)loaded.Rule.Power);
                // Add power bonus for this specific action
                rawPower = Math.Max(rawPower, (float)PowerBonus(weapon, new BattleAttack(type, unit, weapon)));
                // If this specific action has no power, it won't contribute damage
                if (rawPower <= 0) continue;

                float relevantArmor = type == BattleActionType.Throw ? armor.Sides[BattleUnit.SideUnder] : SideArmor(armor.Sides, SideFacingToPosition(target, position));
                var damageType = weapon.Rule.Damage;
                var damageForCalculation = rawPower;
                damageForCalculation *= (uint)damageType.ResistType < (uint)armor.DamageModifiers.Count ? armor.DamageModifiers[damageType.ResistType] : 1f;
                float armorPreDamage = damageType.ArmorPreFinalDamage((int)damageForCalculation, Random);
                var damageRangeFactor = 1.0f + campaign.Interception.DamageRange / 100.0f;
                accuracy /= 100.0f;
                // Apply a modifier for higher/lower hit-chance when closer/further from the target. But not for melee-attacks.
                if (type != BattleActionType.Hit && !Options.RealisticAccuracy)
                {
                    if (accuracy > 0) accuracy += Math.Max(1 - accuracy, 0.0f) / distance;
                    accuracy = Math.Min(1.0f, accuracy);
                }
                var perExecution = (damageForCalculation * damageRangeFactor - relevantArmor) / 2.0f;
                perExecution *= accuracy * numberOfShots * explosionMod;
                perExecution = Math.Max(0.0f, perExecution + armorPreDamage / 3.0f);

                // How many actions it takes to kill this target (rounded up, so as not to underestimate).
                float health = target.Health;
                var actionsNeededToKill = 999;
                if (perExecution > 0) actionsNeededToKill = (int)MathF.Ceiling(health / perExecution);
                var actionsUsedOnTarget = Math.Min(possibleActions, actionsNeededToKill);
                var damageToTarget = perExecution * actionsUsedOnTarget;
                // Soft cap: damage up to the health counts fully, an overkill loosely.
                if (damageToTarget > health)
                {
                    var overkill = damageToTarget - health;
                    damageToTarget = health + overkill * 0.1f;
                }
                // Free time units: a kill with actions left over is worth those, but not a grenade, of which the unit has no endless supply.
                float remaining = 0;
                if (possibleActions > actionsUsedOnTarget && type != BattleActionType.Throw) remaining = (possibleActions - actionsUsedOnTarget) * perExecution;
                maxForWeapon = Math.Max(maxForWeapon, damageToTarget + remaining);
            }
            overall = Math.Max(overall, maxForWeapon);
        }
        return overall;
    }

    /// <summary>
    /// <c>weapon->getAmmoForAction(type)</c> on a non-const item, as <c>damagePotential</c> calls it: null when the clip holds fewer rounds than one use spends, rechargeable or not (the const form
    /// <c>AmmoForActionType</c> gives null only for an empty clip that does not recharge).
    /// </summary>
    private BattleItem? NonConstAmmoForAction(BattleItem weapon, BattleActionType type) =>
        ActionIndex(type) is { } index ? AmmoForActionWithMessage(weapon, index, out _, out _) : null;

    /// <summary>The armor of the side of a unit that faces the position (<c>getSideFacingToPosition</c>'s value); a unit that is out has only its underside.</summary>
    private static float SideArmor(IReadOnlyList<int> sides, int side) => side switch
    {
        -1 => sides[BattleUnit.SideUnder],
        1 => (sides[BattleUnit.SideLeft] + sides[BattleUnit.SideFront]) / 2.0f,
        3 => (sides[BattleUnit.SideLeft] + sides[BattleUnit.SideRear]) / 2.0f,
        5 => (sides[BattleUnit.SideRight] + sides[BattleUnit.SideRear]) / 2.0f,
        7 => (sides[BattleUnit.SideRight] + sides[BattleUnit.SideFront]) / 2.0f,
        0 => sides[BattleUnit.SideFront],
        2 => sides[BattleUnit.SideLeft],
        4 => sides[BattleUnit.SideRear],
        _ => sides[BattleUnit.SideRight],
    };

    /// <summary>
    /// <c>AIModule::brutalExtendedFireModeChoice</c>: of the modes the unit can pay for (aimed, auto, snap, a throw and a hit), the one whose <see cref="BrutalScoreFiringMode"/> against the aggro
    /// target is the best and above <paramref name="previousHighScore"/>; it becomes the attack action's type (the weapon is kept). The score is returned (the previous one when no mode beats it).
    /// </summary>
    internal float BrutalExtendedFireModeChoice(BattleUnit unit, ClassicAiMemory memory, BattleActionCost costAuto, BattleActionCost costSnap, BattleActionCost costAimed,
        BattleActionCost costThrow, BattleActionCost costHit, bool checkLineOfFire, float previousHighScore)
    {
        var options = new List<BattleActionType>(5);
        if (costAimed.HaveTimeUnits()) options.Add(BattleActionType.AimedShot);
        if (costAuto.HaveTimeUnits()) options.Add(BattleActionType.AutoShot);
        if (costSnap.HaveTimeUnits()) options.Add(BattleActionType.SnapShot);
        if (costThrow.HaveTimeUnits()) options.Add(BattleActionType.Throw);
        if (costHit.HaveTimeUnits()) options.Add(BattleActionType.Hit);

        var attack = memory.AttackAction;
        var chosen = attack.Type;
        var score = previousHighScore;
        // The tested action is one copy for every mode, and the realistic origin moves its target (the chosen action keeps the original).
        var testTarget = attack.Target;
        // first check our actions from the current tile
        foreach (var type in options)
        {
            var newScore = BrutalScoreFiringMode(unit, memory, type, attack.Weapon, ref testTarget, memory.AggroTarget!, checkLineOfFire);
            if (newScore <= score) continue;
            score = newScore;
            chosen = type;
        }
        attack.Type = chosen;
        return score;
    }

    /// <summary>
    /// <c>AIModule::brutalSelectSpottedUnitForSniper</c>: of the targets <see cref="BrutalValidTarget"/> takes, for each of the unit's weapons the mode with the best score
    /// (<see cref="BrutalExtendedFireModeChoice"/>, line of fire checked; the time units and energy to get out of the enemies' sight are added to every cost when a think found them) the best
    /// overall becomes the aggro target with its weapon, type and target; no score leaves the attack a rethink with the main hand weapon and no aggro target. As the reference's, the
    /// throw's cost is kept between the iterations and so counts the way out's cost more than once.
    /// </summary>
    internal bool BrutalSelectSpottedUnitForSniper(BattleUnit unit, ClassicAiMemory memory)
    {
        var attack = memory.AttackAction;
        memory.AggroTarget = null;
        var costThrow = memory.CostThrow;
        costThrow.Type = BattleActionType.Throw;
        costThrow.Weapon = GrenadeFromBelt(unit);
        costThrow.UpdateTimeUnits(RequiredRules);
        // We know we have a grenade, now we need to know if we have the time units to throw it
        if (costThrow.Weapon is { FuseEnabled: false } belt)
        {
            costThrow.Time += GrenadeToHandMoveCost(belt);
            AddCost(costThrow, unit.ActionCost(belt.BattleRule.ActionCosts, BattleActionType.Prime));
        }

        var weapons = BrutalWeapons(unit, memory);
        float bestScore = 0;
        var chosenType = attack.Type;
        var chosenWeapon = attack.Weapon;
        var chosenPosition = attack.Target;
        BattleUnit? chosenTarget = null;
        foreach (var other in _units)
        {
            if (!BrutalValidTarget(unit, other)) continue;
            foreach (var weapon in weapons)
            {
                // Get the time unit costs for each available attack type
                attack.Weapon = weapon;
                // Reset the others
                memory.AggroTarget = other;
                attack.Type = BattleActionType.Rethink;
                attack.Target = other.RequiredPosition;
                SetCost(memory.CostAuto, BattleActionType.AutoShot, weapon);
                SetCost(memory.CostSnap, BattleActionType.SnapShot, weapon);
                SetCost(memory.CostAimed, BattleActionType.AimedShot, weapon);
                SetCost(memory.CostMelee, BattleActionType.Hit, weapon);
                if (memory.TimeUnitsToBreakLineOfSight > 0)
                {
                    foreach (var cost in new[] { costThrow, memory.CostAuto, memory.CostSnap, memory.CostAimed, memory.CostMelee })
                    {
                        cost.Time += memory.TimeUnitsToBreakLineOfSight;
                        cost.Energy += memory.EnergyToBreakLineOfSight;
                    }
                }
                var score = BrutalExtendedFireModeChoice(unit, memory, memory.CostAuto, memory.CostSnap, memory.CostAimed, costThrow, memory.CostMelee, true, bestScore);
                if (score <= bestScore) continue;
                bestScore = score;
                chosenType = attack.Type;
                chosenWeapon = attack.Weapon;
                chosenPosition = attack.Target;
                chosenTarget = memory.AggroTarget;
            }
        }
        memory.AggroTarget = chosenTarget;
        attack.Type = chosenType;
        attack.Weapon = chosenWeapon;
        attack.Target = chosenPosition;
        if (bestScore == 0)
        {
            memory.AggroTarget = null;
            attack.Type = BattleActionType.Rethink;
            attack.Weapon = MainHandWeapon(unit, false);
        }
        return memory.AggroTarget is not null;
    }
}
