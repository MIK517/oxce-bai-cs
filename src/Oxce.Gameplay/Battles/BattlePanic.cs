using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// Panic and berserk (Phase 7 branch 6 S11): <c>BattlescapeGame::handlePanickingPlayer</c> and <c>handlePanickingUnit</c> (the flight or the freeze of a panicking
/// unit, the berserk's start) and <c>UnitPanicBState</c> (the berserk's turns and up to ten shots, then the unit stands, loses its time units and gains 15 morale).
/// The status itself is set by <c>prepareMorale</c> (S10). While the panics run, <c>getPanicHandled</c> is false: the flight keeps no reserve and a berserk shot is
/// less accurate and aims at the tile's centre (the reference's flag is X-COM's alone; the port runs a human-played hostile or neutral side's panics the same way,
/// ADR 0042). The message box is presentation: <see cref="UnitPanicked"/> carries the message and the sound, which the host chooses without a draw (ADR 0057).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>The most shots a berserk unit takes (<c>UnitPanicBState::think</c>).</summary>
    private const int MaxBerserkShots = 10;

    /// <summary>How far a fleeing unit looks for a tile to run to, and how many tiles it tries (<c>handlePanickingUnit</c>).</summary>
    private const int FleeRange = 5;
    private const int FleeTries = 20;

    /// <summary>
    /// <c>handlePanickingPlayer</c> until it answers that all panicking is over: the first unit of the side (one that began on it too) that is panicking
    /// or berserk is handled, then the states it started run and the falls follow, as the battlescape thinks between two units. A human-played side's panics.
    /// </summary>
    internal void HandlePanics(BattleFaction side)
    {
        // getPanicHandled is battle-wide: false from the start of the panics to their end, for every shot and walk the battle runs meanwhile (a reaction shot included).
        PanicsRunning = true;
        try
        {
            for (var guard = 0; guard <= _units.Count; guard++)
            {
                BattleUnit? found = null;
                foreach (var unit in _units)
                {
                    if (unit.Faction == side && unit.OriginalFaction == side && unit.Status is BattleUnitStatus.Panicking or BattleUnitStatus.Berserk)
                    {
                        found = unit;
                        break;
                    }
                }
                if (found is null) return;
                HandlePanickingUnit(found);
                ResolveFalls(raise: true);
            }
            // Every unit leaves its panic standing, so a unit handled twice is a defect.
            throw new InvalidOperationException("A panicking unit was not handled.");
        }
        finally
        {
            PanicsRunning = false;
        }
    }

    /// <summary><c>!BattlescapeGame::getPanicHandled()</c>: the panics of the side are running. Not saved: the panics always run to their end inside one step.</summary>
    internal bool PanicsRunning { get; private set; }

    /// <summary>
    /// Whether the battle holds panics a loaded save left unhandled (<c>BattlescapeGame::init</c> handles them before the first command): set by the load, cleared when
    /// they ran. Not saved.
    /// </summary>
    internal bool PanicsPending { get; set; }

    /// <summary>
    /// <c>BattlescapeGame::handlePanickingUnit</c>: false for a unit that is not panicking or berserk. The unit becomes the selection; a panicking unit
    /// flees half of the time (it drops what is in its hands and walks to one of twenty tiles within five, trying lower levels after ten failures) and freezes
    /// otherwise; then <c>UnitPanicBState</c> ends the panic (a berserk unit shoots first). The walk and the states run to their end before it returns.
    /// </summary>
    internal bool HandlePanickingUnit(BattleUnit unit, bool aiTurn = false)
    {
        if (unit.Status is not (BattleUnitStatus.Panicking or BattleUnitStatus.Berserk)) return false;
        var was = PanicsRunning;
        // The reference's flag is the human side's panics alone: during the AI's turn it stays "handled" (full accuracy, the reserve kept, the turn and walk's reactions drawn).
        if (!aiTurn) PanicsRunning = true;
        try
        {
            RunPanic(unit);
            return true;
        }
        finally
        {
            PanicsRunning = was;
        }
    }

    /// <summary>
    /// <c>BattleUnit::getName</c> for a message: the string key of a unit that is no soldier (its type, or its race when the type has no <c>STR_</c>; the type again when it has no
    /// race, where the reference's name is empty), or the soldier's name with its stat string from the campaign.
    /// </summary>
    private (string Type, string Name) NameOf(BattleUnit unit)
    {
        if (unit.SoldierId is { } id) return ("", CampaignLink?.SoldierOf(id) is { } soldier ? SoldierNames.WithStats(soldier, RequiredRules, StatStringPsi()) : "");
        return (unit.UnitType.Contains("STR_", StringComparison.Ordinal) || unit.UnitRule is not { Race.Length: > 0 } rule ? unit.UnitType : rule.Race, "");
    }

    /// <summary><c>handlePanickingUnit</c>'s sound: one of the unit's rule's, or of the soldier's for its gender; null without any. An armor has none. Nothing is drawn from the game's stream (ADR 0057).</summary>
    private int? PanicSound(BattleUnit unit, bool berserk)
    {
        var equipment = RequiredRules.Battle.Equipment;
        var sounds = unit.SoldierId is null ? (berserk ? unit.UnitRule?.BerserkSounds : unit.UnitRule?.PanicSounds)
            : (berserk ? equipment.SoldierBerserkSounds : equipment.SoldierPanicSounds).GetValueOrDefault(unit.UnitType)?.For(unit.Gender == FemaleGender);
        return sounds is { Count: > 0 } ? DrawSound(sounds) : null;
    }

    private void RunPanic(BattleUnit unit)
    {
        var status = unit.Status;
        SelectedUnitId = unit.Id;
        var berserk = status == BattleUnitStatus.Berserk;
        var flee = RandomPercent(50);
        var flees = !berserk && flee;
        var (type, name) = NameOf(unit);
        Events.Add(new UnitPanicked(unit.Id, berserk, flees) { UnitType = type, Name = name, Gender = unit.Gender, Position = unit.RequiredPosition, Sound = PanicSound(unit, berserk) });
        if (flees)
        {
            if (HandWeapon(unit, RightHand) is { } right) ItemDrop(unit.RequiredPosition, right, true);
            if (HandWeapon(unit, LeftHand) is { } left) ItemDrop(unit.RequiredPosition, left, true);
            var origin = unit.RequiredPosition;
            var pathfinder = new BattlePathfinder(this, RequiredRules);
            var walked = false;
            for (var i = 0; i < FleeTries; i++)
            {
                var target = new BattlePosition(origin.X + Random.NextInclusive(-FleeRange, FleeRange), origin.Y + Random.NextInclusive(-FleeRange, FleeRange), origin.Z);
                // If we've had more than our fair share of failures, try going down, and still failing, further down.
                if (i >= 10 && target.Z > 0)
                {
                    target = target with { Z = target.Z - 1 };
                    if (i >= 15 && target.Z > 0) target = target with { Z = target.Z - 1 };
                }
                if (!Contains(target)) continue;
                pathfinder.Calculate(unit, target, BattleActionMove.Normal);
                if (pathfinder.StartDirection == -1) continue;
                // The panic state's constructor makes the unit stand (abortTurn) right after the walk state was pushed, before the walk thinks.
                unit.AbortTurn();
                walked = true;
                // A walk that cannot start (no time units or energy for the first step) changes nothing, as the reference's cancelled walk.
                RunWalk(unit, pathfinder, BattleActionMove.Normal, false, false, Events, panic: PanicsRunning);
                break;
            }
            // The panic state's constructor stands the unit up once, before the walk (above); with no walk it does so here. A walk that took the unit out leaves it out.
            if (!walked) unit.AbortTurn();
        }
        else
        {
            unit.AbortTurn();
        }
        // Time units can only be reset after everything else occurs: the panic state goes before the reactions the walk drew.
        PushFront(new PanicState(this, unit, berserk));
        RunStates();
    }

    /// <summary>
    /// <c>UnitPanicBState</c>: a berserk unit, while it is not out and has shot fewer than ten times, takes an auto shot, else a snap shot, else (by
    /// <c>extendedBerserkWithAimed</c>) an aimed shot with its main-hand weapon, at the nearest unit it sees or a random tile within six; it turns to the target
    /// first (paying for the turn if it can, and turning even if it cannot pay for the shot). Then the unit stands, loses its time units and gains 15 morale.
    /// </summary>
    private sealed class PanicState(BattleState battle, BattleUnit unit, bool berserking) : QueuedState
    {
        private int _shotsFired;

        public override void Init()
        {
        }

        public override void Think()
        {
            // A think that starts nothing is the reference's think that returns: it comes again, with one shot counted.
            while (!unit.IsOut && _shotsFired < MaxBerserkShots && berserking)
            {
                _shotsFired++;
                if (battle.StartBerserkShot(unit)) return;
            }
            if (!unit.IsOut) unit.AbortTurn();
            unit.TimeUnits = 0;
            MoraleChange(battle.ArmorOf(unit), unit, 15);
            battle.MarkChanged();
            battle.PopState();
        }
    }

    /// <summary>The berserk unit's shot (one pass of <c>UnitPanicBState::think</c>): true when a turn and a shot were pushed before the panic state.</summary>
    private bool StartBerserkShot(BattleUnit unit)
    {
        var weapon = MainHandWeapon(unit);
        var research = ResearchGate;
        var type = BattleActionType.AutoShot;
        var cost = BattleActionCost.For(RequiredRules, type, unit, weapon);
        // Make auto shots if possible.
        var canShoot = cost.Shortfall() == BattleActionShortfall.None && CanUseWeapon(research, weapon, unit, true, type).Usable;
        if (!canShoot)
        {
            type = BattleActionType.SnapShot;
            cost = BattleActionCost.For(RequiredRules, type, unit, weapon);
            canShoot = cost.Shortfall() == BattleActionShortfall.None && CanUseWeapon(research, weapon, unit, true, type).Usable;
        }
        // A unit with nothing in its hands: the reference reads the weapon's waypoints through a null pointer under rule 1 (undefined); the port goes on to the aimed shot, which it cannot pay for (ADR 0042).
        var aimedRule = RequiredRules.Campaign.ExtendedBerserkWithAimed;
        if (!canShoot && aimedRule > 0 && !(aimedRule == 1 && weapon is not null && CurrentWaypoints(weapon) != 0))
        {
            type = BattleActionType.AimedShot;
            cost = BattleActionCost.For(RequiredRules, type, unit, weapon);
            canShoot = cost.Shortfall() == BattleActionShortfall.None && CanUseWeapon(research, weapon, unit, true, type).Usable;
        }
        if (!canShoot || weapon is null) return false;

        // If we see enemies, shoot at the closest living one; otherwise shoot randomly.
        var origin = unit.RequiredPosition;
        BattlePosition target;
        if (unit.VisibleUnits.Count != 0)
        {
            target = origin;
            var distance = 255;
            foreach (var id in unit.VisibleUnits)
            {
                if (UnitById(id) is not { } seen) continue;
                // (a unit killed by an earlier shot of the burst is still on the list and keeps its position, as getPosition gives it)
                var seenAt = RestingPosition(seen) ?? new BattlePosition(-1, -1, -1);
                var near = Distance2d(origin, seenAt);
                if (near >= distance) continue;
                target = seenAt;
                distance = near;
            }
        }
        else
        {
            target = new BattlePosition(origin.X + Random.NextInclusive(-6, 6), origin.Y + Random.NextInclusive(-6, 6), origin.Z);
        }

        // Include the cost for facing the target.
        var turnCost = Math.Abs(unit.Direction - unit.DirectionTo(target));
        if (turnCost > 4) turnCost = 8 - turnCost;
        var place = Events.Count;
        unit.SpendTimeUnits(turnCost * unit.TurnCost(RequiredRules));
        var action = new BattleAimAction(unit, type, weapon, target) { PanicHandled = !PanicsRunning };
        PushFront(new FreeTurnState(this, unit, target, place));
        // Even if we don't have enough time units to turn and shoot, we still want to turn.
        if (cost.Shortfall() == BattleActionShortfall.None) PushNext(new ProjectileFlyState(this, action, cost));
        return true;
    }

    /// <summary>
    /// <c>UnitTurnBState</c> with <c>chargeTUs</c> off and no targeting: the unit turns to face the tile, an eighth at a time with the field of view updated
    /// after each, and pays nothing (the berserk's turn was paid for already). Its event goes to <paramref name="place"/>, before that payment.
    /// </summary>
    private sealed class FreeTurnState(BattleState battle, BattleUnit unit, BattlePosition target, int place) : QueuedState
    {
        public override void Init()
        {
            if (unit.IsOut)
            {
                battle.PopState();
                return;
            }
            if (unit.RequiredPosition != target) unit.LookAt(target, false);
        }

        public override void Think()
        {
            var sight = battle.Sight();
            var (body, turret) = (unit.Direction, unit.DirectionTurret);
            do
            {
                unit.Turn(false);
                sight.CalculateFov(unit);
            }
            while (unit.Status == BattleUnitStatus.Turning);
            battle.RaiseFreeTurn(unit, body, turret, place, turretAlone: false, atOnce: false);
            battle.PopState();
        }
    }
}
