using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The classic AI's attacks (S19): <c>selectMeleeOrRanged</c>, <c>meleeAction</c>, <c>projectileAction</c>, <c>sniperAction</c> and <c>grenadeAction</c> over <see cref="BattleState"/>'s
/// firing mode scoring, the blaster's <c>wayPointAction</c> (S19b) and the psi attack (S20, in <c>BattleAiPsi.cs</c>).
/// </summary>
internal sealed class ClassicAiAttacks : IClassicAiAttacks
{
    public bool PsiAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => battle.PsiActionOfAi(unit, memory);

    public void WayPointAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => battle.WayPointAction(unit, memory);

    public bool SniperAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => battle.SniperAction(unit, memory);

    public void SelectMeleeOrRanged(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => battle.SelectMeleeOrRanged(unit, memory);

    public void GrenadeAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => battle.GrenadeAction(unit, memory);

    public void MeleeAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => battle.MeleeAction(unit, memory);

    public void ProjectileAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => battle.ProjectileAction(unit, memory);
}

internal sealed partial class BattleState
{
    private static readonly BattleActionType[] FireModeOrder = [BattleActionType.AimedShot, BattleActionType.AutoShot, BattleActionType.SnapShot, BattleActionType.Throw];

    /// <summary>The cost of the action with the weapon, for the unit that owns the scratch cost (<c>BattleActionCost(type, unit, weapon)</c> reused).</summary>
    private void SetCost(BattleActionCost cost, BattleActionType type, BattleItem? weapon)
    {
        cost.Type = type;
        cost.Weapon = weapon;
        cost.UpdateTimeUnits(RequiredRules);
    }

    /// <summary><c>BattleActionCost::operator+=(RuleItemUseCost)</c>.</summary>
    private static void AddCost(BattleActionCost cost, RuntimeUseCost add)
    {
        cost.Time += add.Time;
        cost.Energy += add.Energy;
        cost.Morale += add.Morale;
        cost.Health += add.Health;
        cost.Stun += add.Stun;
        cost.Mana += add.Mana;
    }

    /// <summary>The cost of a throw of the grenade from the belt: the throw, and unless the fuse is already set four time units to take it and the priming.</summary>
    private void SetThrowCost(BattleActionCost cost, BattleUnit unit, BattleItem grenade)
    {
        SetCost(cost, BattleActionType.Throw, grenade);
        if (grenade.FuseEnabled) return;
        // Vanilla TUs for AI picking up grenade from belt.
        cost.Time += 4;
        AddCost(cost, unit.ActionCost(grenade.BattleRule.ActionCosts, BattleActionType.Prime));
    }

    /// <summary>The unit's wait outside its weapon's range: a unit rule's flag (a soldier has none), as <c>waitIfOutsideWeaponRange</c>.</summary>
    private static bool WaitsOutsideWeaponRange(BattleUnit unit) => unit.SoldierId is null && unit.UnitRule is { WaitIfOutsideWeaponRange: true };

    /// <summary><c>AIModule::getTurnCostTowards</c>: the turn's cost by the unit's strafe facing, which the reference keeps at -1 outside a strafe (so the turn counted is off by that).</summary>
    internal int TurnCostTowards(BattleUnit unit, BattlePosition target, BattlePosition? from = null)
    {
        var steps = Math.Abs(unit.FaceDirection - BattleGeometry.DirectionTo(from ?? unit.RequiredPosition, target));
        if (steps > 4) steps = 8 - steps;
        return steps * ArmorOf(unit).TurnCost;
    }

    private bool InMeleeRange(BattleUnit unit, BattleUnit target) =>
        ValidMeleeRange(unit.RequiredPosition, BattleGeometry.DirectionTo(unit.RequiredPosition, target.RequiredPosition), unit, target, out _);

    /// <summary>
    /// <c>AIModule::scoreFiringMode</c>: the weapon's accuracy for the mode at the target's distance (less the dropoff, none out of range) times the shots and the unit's time units over the
    /// mode's cost (a throw's includes the belt and the priming), 0 when the mode has no cost or, when asked, no line of fire (a throw or an arc is checked for its path).
    /// </summary>
    internal int ScoreFiringMode(BattleUnit unit, ClassicAiMemory memory, BattleActionType type, BattleItem? weapon, BattleUnit target, bool checkLineOfFire)
    {
        var actionTarget = target.RequiredPosition;
        return ScoreFiringMode(unit, memory, type, weapon, target, checkLineOfFire, ref actionTarget);
    }

    /// <summary>
    /// <see cref="ScoreFiringMode(BattleUnit, ClassicAiMemory, BattleActionType, BattleItem?, BattleUnit, bool)"/> with the action's own target kept: the origin (with the realistic accuracy) moves the
    /// target of a shot that does not arc to the tile of the centre of the unit on it, and the caller's action keeps it for the modes it scores next.
    /// </summary>
    internal int ScoreFiringMode(BattleUnit unit, ClassicAiMemory memory, BattleActionType type, BattleItem? weapon, BattleUnit target, bool checkLineOfFire, ref BattlePosition actionTarget)
    {
        // Sanity check first, if the passed action has no type or weapon, return 0.
        if (type == BattleActionType.None || weapon is null) return 0;
        var combat = weapon.BattleRule.Combat;
        var accuracy = FiringAccuracy(unit, weapon, type);
        var distanceSquared = DistanceSquaredBetween(unit.RequiredPosition, target.RequiredPosition);
        var distance = (int)Math.Ceiling(Math.Sqrt((float)distanceSquared));
        var dropoff = CalculateLimits(weapon, type, out var upperLimit, out var lowerLimit, Options.ExtenderAccuracy, Depth);
        if (distance > upperLimit) accuracy -= (distance - upperLimit) * dropoff;
        else if (distance < lowerLimit) accuracy -= (lowerLimit - distance) * dropoff;
        if (type == BattleActionType.Throw ? IsOutOfThrowRange(weapon, distanceSquared, Depth) : IsOutOfRange(weapon, distanceSquared)) accuracy = 0;
        var shots = type switch
        {
            BattleActionType.AimedShot => combat.Aimed.Shots,
            BattleActionType.SnapShot => combat.Snap.Shots,
            BattleActionType.AutoShot => combat.Auto.Shots,
            _ => 1,
        };
        var timeUnits = unit.ActionCost(weapon.BattleRule.ActionCosts, type).Time;
        // Need to include TU cost of getting grenade from belt + priming if we're checking throwing.
        if (type == BattleActionType.Throw && memory.Grenade && GrenadeFromBelt(unit) is { } grenade)
            timeUnits = unit.ActionCost(grenade.BattleRule.ActionCosts, type).Time + 4 + unit.ActionCost(grenade.BattleRule.ActionCosts, BattleActionType.Prime).Time;
        // Return a score of zero if this firing mode doesn't exist for this weapon.
        if (timeUnits == 0) return 0;
        if (checkLineOfFire)
        {
            var targetPosition = target.RequiredPosition;
            var originAction = new BattleAimAction(unit, type, weapon, actionTarget);
            var origin = Sight().OriginVoxel(originAction);
            actionTarget = originAction.Target;
            if (ArcingShot(weapon, type) || type == BattleActionType.Throw)
            {
                var voxel = BattleGeometry.TileCentreVoxel(targetPosition, 1 - Map.TerrainLevel(Map.TileIndex(targetPosition)));
                if (!Sight().ValidateThrow(new BattleAimAction(unit, type, weapon, actionTarget), origin, voxel, Depth, out _, out _, false)) return 0;
            }
            else if (!Sight().CanTargetUnit(origin, Map.TileIndex(targetPosition), out _, unit, target)) return 0;
        }
        return accuracy * shots * unit.Stats.TimeUnits / timeUnits;
    }

    /// <summary>
    /// <c>AIModule::extendedFireModeChoice</c>: of the modes the unit can pay for (aimed, auto, snap and the throw's cost when one is given), the one with the best score, each drawn 50% to 150% less
    /// by the unit's intelligence and an auto shot raised by its aggression above 1; it sets the attack action's type (a rethink when none scores).
    /// </summary>
    private void ExtendedFireModeChoice(BattleUnit unit, ClassicAiMemory memory, bool checkLineOfFire, BattleActionCost? costThrow)
    {
        var attack = memory.AttackAction;
        var combat = RequiredRules.Campaign.Combat;
        var chosen = BattleActionType.Rethink;
        var score = 0;
        var testTarget = attack.Target; // (the one tested action's target, which the realistic origin moves)
        foreach (var type in FireModeOrder)
        {
            var cost = type switch
            {
                BattleActionType.AimedShot => memory.CostAimed,
                BattleActionType.AutoShot => memory.CostAuto,
                BattleActionType.SnapShot => memory.CostSnap,
                _ => costThrow,
            };
            if (cost is null || !cost.HaveTimeUnits()) continue;
            var weapon = attack.Weapon;
            if (type == BattleActionType.Throw)
            {
                if (!memory.Grenade) continue;
                weapon = GrenadeFromBelt(unit);
            }
            var newScore = ScoreFiringMode(unit, memory, type, weapon, memory.AggroTarget!, checkLineOfFire, ref testTarget);
            // Add a random factor to the firing mode score based on intelligence: an intelligence of 10 decreases it to 0.
            var spread = combat.AiFireChoiceIntelCoeff * Math.Max(10 - IntelligenceOf(unit), 0);
            newScore = newScore * (100 + Random.NextInclusive(-spread, spread)) / 100;
            // More aggressive units get a bonus for auto shots: below 1 it lowers the score, above 1 it raises it.
            if (type == BattleActionType.AutoShot) newScore = newScore * (100 + (unit.Aggression - 1) * combat.AiFireChoiceAggroCoeff) / 100;
            if (newScore <= score) continue;
            score = newScore;
            chosen = type;
        }
        attack.Type = chosen;
    }

    /// <summary>
    /// <c>AIModule::selectSpottedUnitForSniper</c>: of the valid targets the unit's side has spotted for snipers, those it has an attack for (the firing mode choice with line of fire checked, a
    /// throw too when it holds a grenade), one at random becomes the aggro target with its attack; none leaves the attack a rethink with the main hand weapon.
    /// </summary>
    internal bool SelectSpottedUnitForSniper(BattleUnit unit, ClassicAiMemory memory)
    {
        var attack = memory.AttackAction;
        memory.AggroTarget = null;
        var weapon = attack.Weapon;
        SetCost(memory.CostAuto, BattleActionType.AutoShot, weapon);
        SetCost(memory.CostSnap, BattleActionType.SnapShot, weapon);
        SetCost(memory.CostAimed, BattleActionType.AimedShot, weapon);
        var costThrow = memory.CostThrow;
        costThrow.Type = BattleActionType.None;
        costThrow.Weapon = null;
        costThrow.ClearTimeUnits();
        // Only want to check throwing if we have a grenade.
        BattleItem? grenade = null;
        if (memory.Grenade && GrenadeFromBelt(unit) is { } belt)
        {
            grenade = belt;
            SetThrowCost(costThrow, unit, belt);
        }

        memory.SniperTargets.Clear();
        memory.SniperTypes.Clear();
        foreach (var other in _units)
        {
            if (!ValidAiTarget(unit, other, true, true) || other.TurnsLeftSpottedForSnipers[(int)unit.Faction] == 0) continue;
            // Determine which firing mode to use based on how many hits we expect per turn and the unit's intelligence/aggression.
            memory.AggroTarget = other;
            attack.Type = BattleActionType.Rethink;
            attack.Target = other.RequiredPosition;
            ExtendedFireModeChoice(unit, memory, true, costThrow);
            if (attack.Type == BattleActionType.Rethink) continue;
            memory.SniperTargets.Add(other);
            memory.SniperTypes.Add(attack.Type);
        }

        if (memory.SniperTargets.Count != 0)
        {
            // Now that we have a list of valid targets, pick one.
            var pick = Random.NextInclusive(0, memory.SniperTargets.Count - 1);
            var target = memory.SniperTargets[pick];
            memory.AggroTarget = target;
            attack.Target = target.RequiredPosition;
            attack.Type = memory.SniperTypes[pick];
            attack.Weapon = attack.Type == BattleActionType.Throw ? grenade : weapon;
        }
        else
        {
            // Make sure we reset anything we might have changed while testing for targets.
            memory.AggroTarget = null;
            attack.Type = BattleActionType.Rethink;
            attack.Weapon = MainHandWeapon(unit, false);
        }
        return memory.AggroTarget is not null;
    }

    /// <summary><c>AIModule::sniperAction</c>: an attack on an enemy spotted for the unit; the target counts as visible, or the unit might not shoot.</summary>
    internal bool SniperAction(BattleUnit unit, ClassicAiMemory memory)
    {
        if (!SelectSpottedUnitForSniper(unit, memory)) return false;
        memory.VisibleEnemies = Math.Max(memory.VisibleEnemies, 1);
        return true;
    }

    /// <summary>
    /// <c>AIModule::selectMeleeOrRanged</c>: a unit with both weapons strikes when its odds draw (10, more for a melee weapon's damage past 50, less for each other visible enemy, adjusted by
    /// its aggression, and only while it keeps two thirds of its health), taking the melee weapon and the tiles reachable with the hit kept back; else it keeps its ranged weapon.
    /// </summary>
    internal void SelectMeleeOrRanged(BattleUnit unit, ClassicAiMemory memory)
    {
        var attack = memory.AttackAction;
        var range = attack.Weapon;
        var melee = UtilityWeapon(unit, RuntimeBattleItem.MeleeBattleType);
        if (melee is null || !HaveAnyAmmo(melee))
        {
            // No idea how we got here, but melee is definitely out of the question.
            memory.Melee = false;
            return;
        }
        if (range is null || !HaveAnyAmmo(range))
        {
            memory.Rifle = false;
            return;
        }

        var meleeOdds = 10;
        var ammo = AmmoForActionWithMessage(melee, MeleeActionIndex, out _, out _);
        var power = PowerBonus(melee, new BattleAttack(BattleActionType.Hit, unit, melee, ammo));
        var damage = ReduceByResistance(ArmorOf(memory.AggroTarget!), power, melee.Rule.Damage.ResistType);
        if (damage > 50) meleeOdds += (damage - 50) / 2;
        if (memory.VisibleEnemies > 1) meleeOdds -= 20 * (memory.VisibleEnemies - 1);
        if (meleeOdds > 0 && unit.Health >= 2 * unit.Stats.Health / 3)
        {
            if (unit.Aggression == 0) meleeOdds -= 20;
            else if (unit.Aggression > 1) meleeOdds += 10 * unit.Aggression;
            if (RandomPercent(meleeOdds))
            {
                memory.Rifle = false;
                attack.Weapon = melee;
                memory.ReachableWithAttack = (memory.Pathfinder ??= AiPathfinder).FindReachable(unit,
                    BattleActionCost.For(RequiredRules, BattleActionType.Hit, unit, melee), out _);
                return;
            }
        }
        memory.Melee = false;
    }

    /// <summary><c>AIModule::meleeAttack</c>: the unit turns to its target and the attack becomes a hit with the melee weapon.</summary>
    private void MeleeAttack(BattleUnit unit, ClassicAiMemory memory)
    {
        var aggro = memory.AggroTarget!;
        var position = aggro.RequiredPosition;
        var (body, turret, place) = (unit.Direction, unit.DirectionTurret, Events.Count);
        unit.LookAt(new BattlePosition(position.X + unit.ArmorSize - 1, position.Y + unit.ArmorSize - 1, position.Z), false);
        while (unit.Status == BattleUnitStatus.Turning) unit.Turn(false);
        RaiseFreeTurn(unit, body, turret, place, turretAlone: false);
        memory.AttackAction.Target = position;
        memory.AttackAction.Type = BattleActionType.Hit;
        memory.AttackAction.Weapon = UtilityWeapon(unit, RuntimeBattleItem.MeleeBattleType);
    }

    /// <summary>
    /// <c>AIModule::meleeAction</c>: a hit on the aggro target when it is in reach; else the nearest valid target within 20 tiles (or next to the unit) that the unit can walk up to with the time
    /// units and energy it has beside the hit becomes the one it charges (a walk to the point beside it), and it strikes at once if that already is in reach.
    /// </summary>
    internal void MeleeAction(BattleUnit unit, ClassicAiMemory memory)
    {
        var cost = memory.CostMelee;
        SetCost(cost, BattleActionType.Hit, UtilityWeapon(unit, RuntimeBattleItem.MeleeBattleType));
        // Cannot make a melee attack: consider some other behaviour, like running away, or standing motionless.
        if (!cost.HaveTimeUnits()) return;
        if (memory.AggroTarget is { IsOut: false } known && InMeleeRange(unit, known))
        {
            MeleeAttack(unit, memory);
            return;
        }
        var chargeReserve = Math.Min(unit.TimeUnits - cost.Time, 2 * (unit.Energy - cost.Energy));
        var distance = chargeReserve / 4 + 1;
        memory.AggroTarget = null;
        foreach (var other in _units)
        {
            if (other.Position is not { } position) continue;
            var newDistance = Distance2d(unit.RequiredPosition, position);
            if (newDistance > 20 || !ValidAiTarget(unit, other, true, true)) continue;
            // Pick the closest living unit that we can move to.
            if ((newDistance < distance || newDistance == 1) && !other.IsOut && (newDistance == 1 || SelectPointNearTarget(unit, memory, other, chargeReserve)))
            {
                memory.AggroTarget = other;
                memory.AttackAction.Type = BattleActionType.Walk;
                unit.Charging = other;
                distance = newDistance;
            }
        }
        if (memory.AggroTarget is { } charged && InMeleeRange(unit, charged)) MeleeAttack(unit, memory);
    }

    /// <summary>
    /// <c>AIModule::projectileAction</c>: the firing mode against the aggro target. A mode whose blast would not be worth it is dropped; with the mod's extended choice (and no wait outside the
    /// range) the choice scores them; else with the mod's max range respected a target out of range gets none; else close targets get the auto shot, far ones the aimed shot and the rest the
    /// snap shot first, each when the unit can pay for it.
    /// </summary>
    internal void ProjectileAction(BattleUnit unit, ClassicAiMemory memory)
    {
        var attack = memory.AttackAction;
        var aggro = memory.AggroTarget!;
        attack.Target = aggro.RequiredPosition;
        var distance = Distance2d(unit.RequiredPosition, attack.Target);
        attack.Type = BattleActionType.Rethink;
        var weapon = attack.Weapon;
        SetCost(memory.CostAuto, BattleActionType.AutoShot, weapon);
        SetCost(memory.CostSnap, BattleActionType.SnapShot, weapon);
        SetCost(memory.CostAimed, BattleActionType.AimedShot, weapon);
        TestEffect(unit, memory, memory.CostAuto);
        TestEffect(unit, memory, memory.CostSnap);
        TestEffect(unit, memory, memory.CostAimed);

        // Is the unit willingly waiting outside of weapon's range (e.g. a ninja camouflaged in ambush)?
        var waits = WaitsOutsideWeaponRange(unit);
        var combat = RequiredRules.Campaign.Combat;
        // Note: the extended choice also checks the weapon's max range.
        if (!waits && combat.AiExtendedFireModeChoice)
        {
            ExtendedFireModeChoice(unit, memory, false, null);
            return;
        }
        if (!waits && combat.AiRespectMaxRange && IsOutOfRange(weapon!, BattleSight.DistanceSquared(unit, attack.Target))) return;

        // vanilla
        if (distance < 4)
        {
            if (memory.CostAuto.HaveTimeUnits()) attack.Type = BattleActionType.AutoShot;
            else if (memory.CostSnap.HaveTimeUnits()) attack.Type = BattleActionType.SnapShot;
            else if (memory.CostAimed.HaveTimeUnits()) attack.Type = BattleActionType.AimedShot;
            return;
        }
        if (distance > 12)
        {
            if (memory.CostAimed.HaveTimeUnits())
            {
                attack.Type = BattleActionType.AimedShot;
                return;
            }
            if (distance < 20 && memory.CostSnap.HaveTimeUnits())
            {
                attack.Type = BattleActionType.SnapShot;
                return;
            }
        }
        if (memory.CostSnap.HaveTimeUnits()) attack.Type = BattleActionType.SnapShot;
        else if (memory.CostAimed.HaveTimeUnits()) attack.Type = BattleActionType.AimedShot;
        else if (memory.CostAuto.HaveTimeUnits()) attack.Type = BattleActionType.AutoShot;
    }

    /// <summary><c>projectileAction</c>'s <c>testEffect</c>: a mode with no ammunition, or a blast the explosive efficacy finds not worth it, is not paid for.</summary>
    private void TestEffect(BattleUnit unit, ClassicAiMemory memory, BattleActionCost cost)
    {
        if (!cost.HaveTimeUnits()) return;
        if (ActionIndex(cost.Type) is not { } index || AmmoForActionWithMessage(cost.Weapon!, index, out _, out _) is not { } ammo)
        {
            cost.ClearTimeUnits();
            return;
        }
        var radius = ExplosionRadius(ammo, new BattleAttack(cost.Type, unit, cost.Weapon, ammo));
        if (radius != 0 && ExplosiveEfficacy(memory.AttackAction.Target, unit, radius, memory.Difficulty) == 0) cost.ClearTimeUnits();
    }

    /// <summary>
    /// <c>AIModule::grenadeAction</c>: when the unit can pay the throw of its belt's grenade (with the turn towards the target), it throws at the aggro target if the blast is worth it, else at the
    /// node of best efficacy; a proximity grenade is thrown beside the target (the tile that is nearest the unit first) so it is not thrown back, the first tile the throw can reach taking it. A
    /// grenade thrown makes the attack a throw and the unit no melee or ranged attacker this turn.
    /// </summary>
    internal void GrenadeAction(BattleUnit unit, ClassicAiMemory memory)
    {
        // Do we have a grenade on our belt?
        if (GrenadeFromBelt(unit) is not { } grenade) return;
        var action = memory.GrenadeAttack;
        var cost = memory.CostThrow;
        SetThrowCost(cost, unit, grenade);
        var aggro = memory.AggroTarget!;
        // Take into account that we might have to turn towards our target.
        cost.Time += TurnCostTowards(unit, aggro.RequiredPosition);
        // Do we have enough TUs to prime and throw the grenade?
        if (!cost.HaveTimeUnits()) return;
        var radius = ExplosionRadius(grenade, new BattleAttack(BattleActionType.Throw, unit, grenade, grenade));
        if (ExplosiveEfficacy(aggro.RequiredPosition, unit, radius, memory.Difficulty, true) != 0) action.Target = aggro.RequiredPosition;
        else if (!NodeOfBestEfficacy(unit, action, radius)) return;

        var target = action.Target;
        var sideShifts = 1;
        Span<int> shiftX = stackalloc int[4], shiftY = stackalloc int[4], shiftDistance = stackalloc int[4];
        if (grenade.Rule.BattleType == RuntimeBattleItem.ProximityGrenadeBattleType)
        {
            // Let's try to not throw the proxy below X-COM's feet, otherwise they'll just throw it straight back.
            sideShifts = 0;
            if (target.X < Map.Width - 1) AddShift(unit, target, 1, 0, shiftX, shiftY, shiftDistance, ref sideShifts);
            if (target.Y < Map.Length - 1) AddShift(unit, target, 0, 1, shiftX, shiftY, shiftDistance, ref sideShifts);
            if (target.X > 0) AddShift(unit, target, -1, 0, shiftX, shiftY, shiftDistance, ref sideShifts);
            if (target.Y > 0) AddShift(unit, target, 0, -1, shiftX, shiftY, shiftDistance, ref sideShifts);
        }
        else (shiftX[0], shiftY[0]) = (0, 0);

        var sight = Sight();
        var throwAction = new BattleAimAction(unit, BattleActionType.Throw, grenade, target);
        var originVoxel = sight.OriginVoxel(throwAction);
        for (var i = 0; i < sideShifts; i++)
        {
            var landing = new BattlePosition(target.X + shiftX[i], target.Y + shiftY[i], target.Z);
            var voxel = BattleGeometry.TileCentreVoxel(landing, 2 - Map.TerrainLevel(Map.TileIndex(landing)));
            // Are we within range?
            if (!sight.ValidateThrow(throwAction, originVoxel, voxel, Depth, out _, out _, false)) continue;
            memory.AttackAction.Weapon = grenade;
            memory.AttackAction.Target = landing;
            memory.AttackAction.Type = BattleActionType.Throw;
            memory.Rifle = false;
            memory.Melee = false;
            break;
        }
    }

    /// <summary>
    /// <c>AIModule::wayPointAction</c>: with the time units for a launch, the first valid target (known to the unit or its allies, danger assessed, civilians counted) whose tile a guided
    /// missile can fly to and whose blast the explosive efficacy finds worth it becomes the aggro target. Its waypoints are then the corners of the missile's path (<see
    /// cref="BattlePathfinder.CalculateMissile"/>): a tile before an obstacle in the line from the last waypoint, or the target's tile where the line meets the target; at most what the
    /// weapon allows (6 plus twice the difficulty for any number). The launch is at the first waypoint; a path that does not end in a waypoint at the target makes the attack a rethink.
    /// </summary>
    internal void WayPointAction(BattleUnit unit, ClassicAiMemory memory)
    {
        var attack = memory.AttackAction;
        var weapon = attack.Weapon!;
        var cost = memory.CostLaunch;
        SetCost(cost, BattleActionType.Launch, weapon);
        // Cannot make a launcher attack: consider some other behaviour, like running away, or standing motionless. (The reference prices the launch a
        // second time for its action once a target is chosen, which cannot differ.)
        if (!cost.HaveTimeUnits()) return;
        var launchIndex = ActionIndex(BattleActionType.Launch)!.Value;
        var pathfinder = memory.Pathfinder ??= AiPathfinder;
        memory.AggroTarget = null;
        foreach (var other in _units)
        {
            if (memory.AggroTarget is not null) break;
            if (other.Position is not { } position || !ValidAiTarget(unit, other, true, true)) continue;
            pathfinder.PlanMissile(unit, position, other);
            // An unloaded launcher is a crash in the reference; here it has no target to launch at.
            if (pathfinder.StartDirection != -1 && AmmoForActionWithMessage(weapon, launchIndex, out _, out _) is { } ammo &&
                ExplosiveEfficacy(position, unit, ExplosionRadius(ammo, new BattleAttack(BattleActionType.Launch, unit, weapon, ammo)), memory.Difficulty) != 0)
                memory.AggroTarget = other;
            pathfinder.AbortPath();
        }
        if (memory.AggroTarget is not { } aggro) return;

        attack.Type = BattleActionType.Launch;
        attack.Waypoints.Clear();
        var maxWaypoints = CurrentWaypoints(weapon);
        if (maxWaypoints == -1) maxWaypoints = 6 + memory.Difficulty * 2;
        var lastWayPoint = unit.RequiredPosition;
        var lastPosition = lastWayPoint;
        var current = lastWayPoint;
        var sight = Sight();
        pathfinder.PlanMissile(unit, aggro.RequiredPosition, aggro);
        var direction = pathfinder.DequeuePath();
        while (direction != -1 && attack.Waypoints.Count < maxWaypoints)
        {
            lastPosition = current;
            current = BattleGeometry.Step(current, direction);
            var hit = sight.CalculateLineVoxel(BattleGeometry.TileCentreVoxel(current, MissileVoxelHeight), BattleGeometry.TileCentreVoxel(lastWayPoint, MissileVoxelHeight), false, null, unit);
            if (hit > BattleVoxelType.Empty && hit < BattleVoxelType.Unit)
            {
                attack.Waypoints.Add(lastPosition);
                lastWayPoint = lastPosition;
            }
            else if (hit == BattleVoxelType.Unit && Contains(current) && Field.OverlappingUnit(Map.TileIndex(current)) == aggro)
            {
                attack.Waypoints.Add(current);
                lastWayPoint = current;
            }
            direction = pathfinder.DequeuePath();
        }
        // The reference reads the front of an empty list here; with no waypoint there is nothing to launch at, and the attack is a rethink below.
        if (attack.Waypoints.Count != 0) attack.Target = attack.Waypoints[0];
        if (lastWayPoint != aggro.RequiredPosition) attack.Type = BattleActionType.Rethink;
    }

    /// <summary>The height of the voxel a missile's waypoint line is traced between, in a tile (16 of its 24).</summary>
    private const int MissileVoxelHeight = 16;

    /// <summary>A side shift of a proximity grenade's target, kept in the order of distance from the unit (a stable insertion sort of at most four).</summary>
    private static void AddShift(BattleUnit unit, BattlePosition target, int x, int y, Span<int> shiftX, Span<int> shiftY, Span<int> shiftDistance, ref int count)
    {
        var distance = BattleSight.DistanceSquared(unit, new BattlePosition(target.X + x, target.Y + y, target.Z));
        var at = count++;
        while (at > 0 && shiftDistance[at - 1] > distance)
        {
            (shiftX[at], shiftY[at], shiftDistance[at]) = (shiftX[at - 1], shiftY[at - 1], shiftDistance[at - 1]);
            at--;
        }
        (shiftX[at], shiftY[at], shiftDistance[at]) = (x, y, distance);
    }
}
