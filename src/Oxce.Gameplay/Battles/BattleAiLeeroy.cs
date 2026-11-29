using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The classic AI's mindless charge (Phase 7 branch 6 S20): <c>AIModule::dont_think</c> with <c>selectNearestTargetLeeroy</c>, <c>selectPointNearTargetLeeroy</c> and
/// <c>meleeActionLeeroy</c>, and the charge's melee attack at the end of a walk (<c>UnitWalkBState::postPathProcedures</c>). A Leeroy Jenkins unit runs around and charges the
/// nearest visible enemy; its path ignores its time units, the dangerous tiles and the target's melee dodge.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>
    /// <c>AIModule::dont_think</c>: the unit takes its melee weapon (it can strike when the weapon is one it can use for a hit), and with the nearest visible enemy it can reach it charges, running
    /// when its armor allows and its energy is over 40 percent of its stamina; with no one to charge it patrols (no charge, no reserve).
    /// </summary>
    private void DontThink(BattleUnit unit, BattleAiAction action, BattleAiState ai, ClassicAiMemory memory, IClassicAiMoves moves)
    {
        memory.Melee = false;
        action.Weapon = UtilityWeapon(unit, RuntimeBattleItem.MeleeBattleType);
        if (action.Weapon is { } weapon)
        {
            if (weapon.Rule.BattleType == RuntimeBattleItem.MeleeBattleType)
            {
                if (CanUseWeapon(ResearchGate, weapon, unit, false, BattleActionType.Hit).Usable) memory.Melee = true;
            }
            else action.Weapon = null;
        }

        var canRun = memory.Melee && RuntimeBattleArmor.Allows(ArmorOf(unit).AllowsRunning, false) && unit.Energy > unit.Stats.Stamina * 0.4f;
        var visibleEnemiesToAttack = SelectNearestTargetLeeroy(unit, memory, canRun);
        if (visibleEnemiesToAttack > 0 && memory.Melee)
        {
            MeleeActionLeeroy(unit, memory, canRun);
            var attack = memory.AttackAction;
            action.Type = attack.Type;
            action.Run = attack.Run;
            action.Target = attack.Target;
            // If this is a firepoint action, set our facing.
            action.FinalFacing = attack.FinalFacing;
        }
        else
        {
            moves.SetupPatrol(this, unit, memory);
            unit.Charging = null;
            ai.Reserve = BattleActionType.None;
            action.Type = memory.PatrolAction.Type;
            action.Target = memory.PatrolAction.Target;
        }
    }

    /// <summary><c>AIModule::selectNearestTargetLeeroy</c>: as <see cref="SelectNearestTarget"/>, a target is valid when <see cref="SelectPointNearTargetLeeroy"/> finds a point it can be struck from.</summary>
    internal int SelectNearestTargetLeeroy(BattleUnit unit, ClassicAiMemory memory, bool canRun)
    {
        var tally = 0;
        memory.ClosestDistance = 100;
        memory.AggroTarget = null;
        var sight = Sight();
        foreach (var other in _units)
        {
            if (!ValidAiTarget(unit, other, true, true) || other.Position is not { } position || !sight.Visible(unit, Map.TileIndex(position))) continue;
            tally++;
            var distance = Distance2d(unit.RequiredPosition, position);
            if (distance >= memory.ClosestDistance) continue;
            if (!SelectPointNearTargetLeeroy(unit, memory, other, canRun)) continue;
            var direction = BattleGeometry.DirectionTo(memory.AttackAction.Target, position);
            if (!ValidMeleeRange(memory.AttackAction.Target, direction, unit, other, out _)) continue;
            memory.ClosestDistance = distance;
            memory.AggroTarget = other;
        }
        return memory.AggroTarget is not null ? tally : 0;
    }

    /// <summary>
    /// <c>AIModule::selectPointNearTargetLeeroy</c>: of the tiles around the target (a level above and below too) from which the unit could strike it and fit, the one with the shortest
    /// path (a run when asked) with no limit of time units, whatever dangers lie there and whatever the target's melee dodge; it becomes the attack action's target.
    /// </summary>
    internal bool SelectPointNearTargetLeeroy(BattleUnit unit, ClassicAiMemory memory, BattleUnit target, bool canRun)
    {
        var size = unit.ArmorSize;
        var sizeTarget = target.ArmorSize;
        var found = false;
        var distance = 1000;
        var targetPosition = target.RequiredPosition;
        var pathfinder = memory.Pathfinder ??= AiPathfinder;
        for (var z = -1; z <= 1; z++)
        {
            for (var x = -size; x <= sizeTarget; x++)
            {
                for (var y = -size; y <= sizeTarget; y++)
                {
                    if (x == 0 && y == 0) continue;
                    var check = new BattlePosition(targetPosition.X + x, targetPosition.Y + y, targetPosition.Z + z);
                    if (!Contains(check)) continue;
                    var direction = BattleGeometry.DirectionTo(check, targetPosition);
                    if (!ValidMeleeRange(check, direction, unit, target, out _) || BattlePlacement.TryPosition(Map, unit, check) is null) continue;
                    // Disregard the unit's time units.
                    pathfinder.Plan(unit, check, canRun ? BattleActionMove.Run : BattleActionMove.Normal, 100000);
                    if (pathfinder.StartDirection != -1 && pathfinder.PathLength < distance)
                    {
                        memory.AttackAction.Target = check;
                        found = true;
                        distance = pathfinder.PathLength;
                    }
                    pathfinder.AbortPath();
                }
            }
        }
        return found;
    }

    /// <summary>
    /// <c>AIModule::meleeActionLeeroy</c>: a hit on the aggro target when it is in reach; else the nearest valid target (or one next to the unit) that has a point to be struck from becomes the one it
    /// charges (a walk, running when it can), and it strikes at once if that already is in reach. No time units are asked: the unit charges even when it cannot pay for the hit.
    /// </summary>
    internal void MeleeActionLeeroy(BattleUnit unit, ClassicAiMemory memory, bool canRun)
    {
        if (memory.AggroTarget is { IsOut: false } known && InMeleeRange(unit, known))
        {
            MeleeAttack(unit, memory);
            return;
        }
        var distance = 1000;
        memory.AggroTarget = null;
        foreach (var other in _units)
        {
            if (other.Position is not { } position) continue;
            var newDistance = Distance2d(unit.RequiredPosition, position);
            if (!ValidAiTarget(unit, other, true, true)) continue;
            // Pick the closest living unit.
            if ((newDistance < distance || newDistance == 1) && !other.IsOut && (newDistance == 1 || SelectPointNearTargetLeeroy(unit, memory, other, canRun)))
            {
                memory.AggroTarget = other;
                memory.AttackAction.Type = BattleActionType.Walk;
                memory.AttackAction.Run = canRun;
                unit.Charging = other;
                distance = newDistance;
            }
        }
        if (memory.AggroTarget is { } charged && InMeleeRange(unit, charged)) MeleeAttack(unit, memory);
    }

    /// <summary>
    /// <c>UnitWalkBState::postPathProcedures</c>' charge: a unit charging a target looks at it, and when it now has it in melee reach it strikes (the hit state goes behind the walk) and the charge is
    /// over. True when the unit was charging, which leaves no hiding turn. A target the battle has no place for any more ends the charge before it begins.
    /// </summary>
    private bool ChargeFacing(BattleUnit unit, ref int facing)
    {
        if (unit.Charging is not { } charging) return false;
        // A target that is out (shot dead on the walk) keeps the position it lay at, a carried one has (-1, -1, -1); no tile holds it, so no strike is in range and the charge goes on.
        var position = RestingPosition(charging) ?? new BattlePosition(-1, -1, -1);
        facing = BattleGeometry.DirectionTo(unit.RequiredPosition, position);
        if (!ValidMeleeRange(unit.RequiredPosition, facing, unit, charging, out _)) return true;
        var weapon = UtilityWeapon(unit, RuntimeBattleItem.MeleeBattleType);
        unit.Charging = null;
        // The reference pushes the melee state with a null weapon too and its init pops it at once; here no state is pushed (the same result, bar the pop's bookkeeping, and no AI setter
        // reaches a charging unit that lost its melee weapon on the walk).
        if (weapon is not null)
            PushBack(new MeleeAttackState(this, unit, weapon, position, 0, BattleActionCost.For(RequiredRules, BattleActionType.Hit, unit, weapon)));
        return true;
    }
}
