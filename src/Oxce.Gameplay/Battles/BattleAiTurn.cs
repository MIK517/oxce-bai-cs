using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// What the AI decided for one think: the fields of <c>BattleAction</c> that <c>handleAI</c> reads. The decision (S17 on) fills <see cref="Type"/>, the target, the
/// weapon and the flags; <see cref="Number"/> is the unit's action counter of this turn.
/// </summary>
internal sealed class BattleAiAction(BattleUnit actor, int number)
{
    public BattleUnit Actor { get; } = actor;

    /// <summary><c>BattleAction::number</c>: how many times the unit has thought this stretch (1 for the first).</summary>
    public int Number { get; set; } = number;

    /// <summary><c>BattleAction::type</c>; <see cref="BattleActionType.None"/> until the decision sets it.</summary>
    public BattleActionType Type { get; set; }

    public BattlePosition Target { get; set; }
    public BattleItem? Weapon { get; set; }

    /// <summary><c>BattleAction::kneel</c>: the unit kneels once it has turned.</summary>
    public bool Kneel { get; set; }

    /// <summary><c>BattleAction::ignoreSpottedEnemies</c>: a walk does not stop when it sees a unit.</summary>
    public bool IgnoreSpotted { get; set; }

    /// <summary><c>BattleAction::desperate</c>: an escape; the walk does not stop for the units it sees (the charge, S20's, is not carried by the seam yet).</summary>
    public bool Desperate { get; set; }

    /// <summary><c>BattleAction::finalFacing</c> (-1 for none) and <c>finalAction</c>: where the unit looks at the end of its walk, and that the walk was its last action of the turn.</summary>
    public int FinalFacing { get; set; } = -1;

    public bool FinalAction { get; set; }

    /// <summary><c>BattleAction::run</c>: the walk runs (<c>getMoveType</c> is <c>BAM_RUN</c>); the escape sets it where the armor allows running.</summary>
    public bool Run { get; set; }

    /// <summary><c>BattleAction::waypoints</c> of a launch.</summary>
    public List<BattlePosition> Waypoints { get; } = [];
}

/// <summary>
/// The AI's decision (<c>AIModule::think</c> and the brutal <c>brutalThink</c>): fills <paramref name="action"/> for the unit. The classic decision (<c>ClassicAiDecider</c>, S17 to S20) and the brutal one
/// (<see cref="BattleState.BrutalThink"/>, S21 to S25) are complete; a running game thinks with them by the unit's rules (<see cref="BattleState.AiDecider"/> is a test's).
/// </summary>
internal interface IBattleAiDecider
{
    void Think(BattleState battle, BattleAiAction action);
}

/// <summary>What a turn of the AI's unit did: whether it paid or turned anything, and the message of a turn it could not pay.</summary>
internal readonly record struct BattleAiTurnOutcome(bool Changed, string Result);

/// <summary>
/// The AI turn driver (Phase 7 branch 6 S16): <c>BattlescapeGame::think</c>'s AI side and <c>handleAI</c> (next AI unit, the action counter, the rethink, <c>dontReselect</c>,
/// <c>wantToEndTurn</c>, the panic before the think, the walk, the turn, the attacks, <c>BA_WAIT</c>), <c>BattleUnit::think</c>'s <c>reloadAmmo</c>,
/// <c>resetUnitHitStates</c> and <c>checkForReactivation</c>. The whole side's turn runs inside the end turn command; the states a unit's action pushes run to their end
/// before the next think, as the reference's do (its list empties before <c>think</c> runs the AI).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>
    /// The AI's decision when a test or a host sets one; none in a running game, which thinks with the brutal decision (<see cref="BrutalThink"/>) for a unit that uses the brutal AI
    /// (<see cref="UsesBrutalAi"/>) and with the classic one (<see cref="ClassicDecider"/>) for the others, as <c>AIModule::think</c> does.
    /// </summary>
    internal IBattleAiDecider? AiDecider { get; set; }

    /// <summary>The AI's turn runs for the AI-controlled units of a human-played side only: a unit a player slot controls is never selected, waited for or reactivated (<see cref="RunAiUnitsOfHumanSide"/>).</summary>
    internal bool AiUnitsOnly { get; set; }

    /// <summary>
    /// Whether the AI's selection takes the unit: always on a side the AI plays, and on a human-played side only for a unit whose controller is the AI. In an <c>autoCombat</c> step it takes all of the player's units,
    /// also those that he plays himself (<see cref="RunAutoCombat"/>).
    /// </summary>
    private bool AiThinksFor(BattleUnit unit) => _autoCombat is { } player ? unit.Controller == player : !AiUnitsOnly || unit.Controller.Kind == BattleControllerKind.Ai;

    private ClassicAiDecider? _classicDecider;

    private volatile BattleAiProgress? _aiProgress;

    /// <summary>The progress of the AI turn being run (<see cref="RunAiTurn"/>), published with a volatile write for a reader on another thread; null between turns.</summary>
    internal BattleAiProgress? AiProgress => _aiProgress;

    private void PublishAiProgress()
    {
        var total = 0;
        var done = 0;
        foreach (var unit in _units)
        {
            if (unit.IsOut || unit.Faction != Side || !AiThinksFor(unit)) continue;
            total++;
            if (unit.DontReselect) done++;
        }
        _aiProgress = new BattleAiProgress(Side, total, done) { Percent = AiPercent() };
    }

    /// <summary><c>BattlescapeGame::think</c>'s progress: 100 less the mean of what is left of the time units, in percent, of the side's units, 0 for one that has done its turn.</summary>
    private int AiPercent()
    {
        var (units, left) = (0, 0);
        foreach (var unit in _units)
        {
            if (unit.IsOut || unit.Faction != Side || !AiThinksFor(unit)) continue;
            units++;
            if (!unit.DontReselect && unit.Stats.TimeUnits > 0) left += unit.TimeUnits * 100 / unit.Stats.TimeUnits;
        }
        return 100 - (units == 0 ? 0 : left / units);
    }

    /// <summary>The side on turn is the AI's alone, whose turn is told (<see cref="AiUnitSelected"/>). A side that a player plays with some units of the AI's among them has no hidden movement, which the reference has no case of.</summary>
    private bool _aiPlays;

    private int _toldAiPercent;

    private void TellAiUnit(bool centers = false)
    {
        _toldAiPercent = AiPercent();
        Events.Add(new AiUnitSelected(SelectedUnitId ?? -1, Side, _toldAiPercent, centers));
    }

    /// <summary>The AI goes on with another unit, or with none: whoever sees the unit has it in the middle of the map.</summary>
    private void SelectAiUnit(BattleUnit? unit, bool centers = true)
    {
        SelectedUnitId = unit?.Id;
        if (_autoCombat is { } player) Events.Add(unit is null ? new AutoCombatFinished(player.PlayerSlot) : new UnitSelected(unit.Id, _autoCombatSaves) { Centers = centers });
        else if (_aiPlays) TellAiUnit(centers && unit is not null);
    }

    /// <summary>The classic AI over the moves and attacks of S18 to S20.</summary>
    private ClassicAiDecider ClassicDecider => _classicDecider ??= new ClassicAiDecider(new ClassicAiMoves(new ClassicAiAttacks()));

    /// <summary><c>BattlescapeGame::_AIActionCounter</c>.</summary>
    private int _aiActionCounter;

    /// <summary><c>BattlescapeGame::_playedAggroSound</c>: a unit that charges is heard once in its actions, wherever it is.</summary>
    private bool _playedAggroSound;

    /// <summary><c>BattlescapeGame::_nextUnitToSelect</c>, which a <see cref="BattleActionType.Wait"/> selects (never cleared, as the reference's).</summary>
    internal BattleUnit? NextUnitToSelect { get; set; }

    /// <summary>
    /// The AI's turn of the side on turn: <c>BattlescapeGame::think</c> repeated until no unit of the side can be selected, which is where the reference pushes the end of the
    /// turn (the caller runs it next). A unit that panics is handled first, then its action.
    /// </summary>
    internal void RunAiTurn()
    {
        _aiPlays = !AiUnitsOnly;
        try { RunAiTurnCore(); }
        finally { _aiProgress = null; }
    }

    private void RunAiTurnCore()
    {
        var limit = 64 * (_units.Count + 1) * (Map.Width + Map.Length + Map.Height);
        for (var guard = 0; ; guard++)
        {
            if (guard > limit) throw new InvalidOperationException("The AI's turn does not end.");
            // A request for the end of the turn (battleAutoEnd's: the last objective of a destroy mission) leaves a 0 in the list: the AI gets no further action.
            if (EndTurnRequested) return;
            // think: the falls first.
            ResolveFalls(raise: true);
            ResetUnitHitStates();
            var selected = SelectedUnitId is { } id ? UnitById(id) : null;
            if (selected is null)
            {
                // popState: the selected unit went out (or none is selected): the counter starts over for the next one.
                _aiActionCounter = 0;
                selected = SelectPlayerUnit(null, 1, true, false, false);
                // (think has no centring for the first unit of a turn, popState for the one after a unit that went out.)
                SelectAiUnit(selected, centers: guard > 0);
                if (selected is null) return;
                continue;
            }
            if (HandlePanickingUnit(selected, aiTurn: true)) continue;
            PublishAiProgress();
            if (HandleAi(selected)) return;
            if (_aiPlays && AiPercent() != _toldAiPercent) TellAiUnit();
        }
    }

    /// <summary><c>SavedBattleGame::resetUnitHitStates</c>.</summary>
    private void ResetUnitHitStates()
    {
        foreach (var unit in _units) unit.HitState = false;
    }

    /// <summary>BattleUnit::isBrutal.</summary>
    internal bool UsesBrutalAi(BattleUnit unit) => unit.UsesBrutalAi(RequiredRules, Options.Pathing);

    /// <summary>
    /// <c>BattlescapeGame::handleAI</c>: one think of the selected unit and the action it decided. True when no unit is left to select, which ends the turn.
    /// </summary>
    private bool HandleAi(BattleUnit unit)
    {
        // The unit just woke up from being stunned, say: it has no AI routine yet.
        var ai = unit.Ai ??= new BattleAiState(unit.OriginalFaction, unit.TimeUnits);
        var brutal = UsesBrutalAi(unit);
        var wantsToEnd = WantsToEndTurn(unit);
        if (unit.TimeUnits <= 5 && !brutal || unit.TimeUnits < 1 || wantsToEnd) unit.DontReselect = true;
        // The stun check keeps the original behaviour that the AI does not attack after waking up, even with full time units.
        if (_aiActionCounter >= 2 || unit.DontReselect || !BattleSight.IsAiControlled(unit) || unit.TurnsSinceStunned == 0 && !brutal)
        {
            var next = SelectPlayerUnit(unit, 1, true, wantsToEnd, false);
            SelectAiUnit(next);
            _aiActionCounter = 0;
            return next is null;
        }

        SetSpotted(unit, BattleFaction.Player, false);
        // Might need this to populate the visible units of a newly created alien; it also hides the units that killed the one spotting them.
        var sight = Sight();
        sight.CalculateFov(unit.RequiredPosition, 1, updateTiles: false);
        _aiActionCounter++;
        if (_aiActionCounter == 1) (unit.IsHiding, _playedAggroSound) = (false, false);

        var action = new BattleAiAction(unit, _aiActionCounter);
        Think(unit, action);
        // Nothing came to mind: think again; and again nothing means the unit skips its turn.
        if (action.Type == BattleActionType.Rethink) Think(unit, action);
        if (action.Type == BattleActionType.Rethink) ai.WantToEndTurn = true;
        // BattleAction::tuBefore: a state of the action that pops with the unit's time units unchanged makes it want to end its turn (popState).
        var tuBefore = unit.TimeUnits;
        _aiActionCounter = action.Number;

        // A unit with no weapon, no ammunition for it, or one it cannot use here looks for one on the ground (a walk to it replaces the action).
        var weapon = MainHandWeapon(unit, true, false);
        var pickUpWeaponsMoreActively = unit.PickUpWeaponsMoreActively || brutal;
        var weaponPickedUp = false;
        var walkToItem = false;
        if (weapon is null || !HaveAnyAmmo(weapon) && !ReloadAmmo(unit, true) || !CanBeUsedInCurrentEnvironment(weapon))
        {
            if (unit.OriginalFaction != BattleFaction.Player || BattleSight.IsAiControlled(unit))
            {
                if (unit.OriginalFaction == BattleFaction.Hostile && unit.VisibleUnits.Count == 0 || pickUpWeaponsMoreActively)
                    weaponPickedUp = FindItem(unit, action, pickUpWeaponsMoreActively, out walkToItem);
            }
        }
        if (pickUpWeaponsMoreActively && weaponPickedUp)
        {
            // You have just picked up a weapon: use it if you can.
            ai.WeaponPickedUp = true;
            Think(unit, action);
        }

        if (unit.Charging is not null && !_playedAggroSound && unit.UnitRule is { AggroSounds.Count: > 0 } charging)
        {
            _playedAggroSound = true;
            if (SoundAt(DrawSound(charging.AggroSounds, unit.Id), unit.Position) is { } cry) Events.Add(new UnitCried(unit.Id, cry));
        }

        var ended = false;
        switch (action.Type)
        {
            case BattleActionType.Walk:
                AiWalk(unit, action, tuBefore, walkToItem);
                break;
            case BattleActionType.Turn:
                AiTurn(unit, action.Target, action.Type, action.Kneel);
                NoteNoChange(unit, tuBefore, action.Type);
                break;
            case BattleActionType.SnapShot or BattleActionType.AutoShot or BattleActionType.AimedShot or BattleActionType.Throw or BattleActionType.Hit or
                BattleActionType.MindControl or BattleActionType.Use or BattleActionType.Panic or BattleActionType.Launch:
                AiAttack(unit, action, tuBefore);
                break;
            case BattleActionType.None:
                // Idle: the turn state is pushed, and with an empty list its init runs at once. A unit that does not turn is done there (the door, the reactivation it may cause, the pop), and the
                // selection that follows reads the flag the reactivation cleared; a unit that turns has its turn run after the selection.
                ai.WantToEndTurn = true;
                _aiActionCounter = 0;
                var idleTurns = unit.RequiredPosition != action.Target && unit.DirectionTo(action.Target) != unit.Direction;
                if (!idleTurns) AiTurn(unit, action.Target, action.Type, action.Kneel);
                var other = SelectPlayerUnit(unit, 1, true, WantsToEndTurn(unit), false);
                SelectAiUnit(other);
                ended = other is null;
                if (idleTurns) AiTurn(unit, action.Target, action.Type, action.Kneel);
                break;
            case BattleActionType.Wait:
                SelectAiUnit(NextUnitToSelect is { } mate && AiThinksFor(mate) ? mate : SelectPlayerUnit(unit, 1, true, false, false));
                break;
        }
        MarkChanged();
        return ended;
    }

    /// <summary>
    /// <c>BattleUnit::think</c>: the unit reloads, heals itself once a turn (<c>medikit_think</c>: every wound, then stun and energy), and the decision fills the action.
    /// </summary>
    private void Think(BattleUnit unit, BattleAiAction action)
    {
        ReloadAmmo(unit, false);
        if (!unit.AiMedikitUsed)
        {
            // Only performed once per turn.
            unit.AiMedikitUsed = true;
            while (MedikitThink(unit, BattleMedikitType.Heal)) { }
            while (MedikitThink(unit, BattleMedikitType.Stimulant)) { }
        }
        _thinkBonuses = [];
        try
        {
            if (AiDecider is not null) AiDecider.Think(this, action);
            else if (UsesBrutalAi(unit)) BrutalThink(unit, action);
            else ClassicDecider.Think(this, action);
        }
        finally
        {
            _thinkBonuses = null;
        }
    }

    /// <summary>
    /// <c>BattleUnit::reloadAmmo</c>: a hand's weapon that lacks ammunition takes the compatible item of the unit's inventory that is cheapest to load (with the mod's extended
    /// reload cost, the move to the hand too); true when it was loaded. <paramref name="justCheckIfICould"/> does not stop the reference from spending the time units and loading, as
    /// it does here: the flag only makes the last compatible item the choice (at the cheapest one's cost) and returns true when some ammunition was found though the time units
    /// could not be paid. <see cref="HandleAi"/>'s gate asks it that way, so the gate reloads.
    /// </summary>
    internal bool ReloadAmmo(BattleUnit unit, bool justCheckIfICould) => ReloadAmmo(unit, justCheckIfICould, out _);

    /// <summary><see cref="ReloadAmmo(BattleUnit, bool)"/>, with what was loaded and what it cost; null when nothing was.</summary>
    private bool ReloadAmmo(BattleUnit unit, bool justCheckIfICould, out (BattleItem Weapon, BattleItem Ammo, int Slot, int Cost)? loaded)
    {
        loaded = null;
        for (var hand = 0; hand < 2; hand++)
        {
            var weapon = HandWeapon(unit, hand == 0 ? RightHand : LeftHand);
            if (weapon is null || !weapon.IsWeaponWithAmmo || UnitEquipment.HaveAllAmmo(weapon)) continue;
            // A non-melee weapon with no ammunition and 15 or more time units: we might need to look for ammunition.
            BattleItem? ammo = null;
            var tuCost = unit.TimeUnits + 1;
            var slotAmmo = 0;
            foreach (var item in OrderedInventoryOf(unit))
            {
                var slot = UnitEquipment.SlotForAmmo(RequiredRules, weapon.Rule, item.ItemType);
                if (slot == -1 || weapon.AmmoSlots[slot] is not null) continue;
                var temp = 0;
                // A move with no cost entry is 0 (ADR 0042: the reference reads past the end of its cost map).
                if (RequiredRules.Campaign.ExtendedItemReloadCost && Inventory.Section(item.Slot) is { Type: not RuntimeBattleInventory.Hand } from &&
                    Inventory.Section(weapon.Slot) is { } to && BattleInventory.MoveToCost(item, from, to) is { } move)
                    temp = move;
                temp += weapon.BattleRule.Combat.TimeUnitsToLoad[slot];
                if (temp < tuCost)
                {
                    tuCost = temp;
                    ammo = item;
                    slotAmmo = slot;
                }
                if (justCheckIfICould) ammo = item;
            }
            if (ammo is not null && unit.SpendTimeUnits(tuCost))
            {
                Inventory.SetAmmoForSlot(weapon, slotAmmo, ammo);
                loaded = (weapon, ammo, slotAmmo, tuCost);
                return true;
            }
            if (ammo is not null && justCheckIfICould) return true;
        }
        return false;
    }

    /// <summary>
    /// <c>handleAI</c>'s walk: the path to the target; a unit that has none and was walking to an item marks the tile dangerous so that it does not try it again this turn,
    /// else (nowhere to go) wants to end its turn. The walk and what it drew then run.
    /// </summary>
    private void AiWalk(BattleUnit unit, BattleAiAction action, int tuBefore, bool walkToItem)
    {
        if (Contains(action.Target))
        {
            var pathfinder = new BattlePathfinder(this, RequiredRules);
            var move = action.Run ? BattleActionMove.Run : BattleActionMove.Normal;
            // The path is found as a normal walk unless the brutal AI wants to run under the strafe option (handleAI's own test); the steps are paid by the action's move type (UnitWalkBState).
            pathfinder.Plan(unit, action.Target, AiPlanMove(unit));
            if (pathfinder.StartDirection != -1)
            {
                // The unit is told about the units it sees only through the walk's own stop; a refusal here is a first step that could not be paid.
                WarnOf(unit, RunWalk(unit, pathfinder, move, false, action.IgnoreSpotted, Events, finalFacing: action.FinalFacing, finalAction: action.FinalAction, desperate: action.Desperate));
                RunStates();
                NoteNoChange(unit, tuBefore, action.Type);
                return;
            }
        }
        // Impossible to walk to this tile: when it was the way to an item, the item is not tried again this turn; else the unit has nowhere to go.
        if (walkToItem && Contains(action.Target)) Map.SetDangerous(Map.TileIndex(action.Target), true);
        else unit.Ai!.WantToEndTurn = true;
    }

    /// <summary>
    /// <c>handleAI</c>'s attack: the cost is worked out, the unit turns when it does not face the target (a psi attack does not turn), then the state of the action runs:
    /// the hit, the psi attack or the projectile.
    /// </summary>
    private void AiAttack(BattleUnit unit, BattleAiAction action, int tuBefore)
    {
        var weapon = action.Weapon ?? throw new InvalidOperationException($"The AI's {action.Type} of unit {unit.Id} names no weapon.");
        var cost = OwnActionCost(action.Type, unit, weapon);
        if (action.Type is BattleActionType.MindControl or BattleActionType.Panic or BattleActionType.Use)
        {
            var psi = new PsiAttackState(this, unit, weapon, action.Type, action.Target, cost);
            PushNext(psi);
            RunStates();
            if (!psi.Performed) WarnOf(unit, psi.Result);
            NoteNoChange(unit, tuBefore, action.Type);
            return;
        }
        // Only add the turn when the unit really has to turn: a pop with no change in time units would read as an invalid action.
        var turned = new BattleAiTurnOutcome(false, "");
        if (unit.DirectionTo(action.Target) != unit.Direction)
        {
            turned = AiTurn(unit, action.Target, action.Type, action.Kneel);
            // The turn state pops first: a turn that paid nothing already reads as an action that did nothing.
            NoteNoChange(unit, tuBefore, action.Type);
        }
        if (action.Type == BattleActionType.Hit)
        {
            WarnOf(unit, StrikeMelee(unit, weapon, action.Target, 0, cost));
        }
        else
        {
            var aim = new BattleAimAction(unit, action.Type, weapon, action.Target);
            aim.Waypoints.AddRange(action.Waypoints);
            WarnOf(unit, RunProjectileAction(unit, weapon, AimKindOf(action.Type), aim, turned));
        }
        NoteNoChange(unit, tuBefore, action.Type);
    }

    /// <summary>
    /// <c>getWantToEndTurn</c>: the unit's AI wants it, or the unit is not brutal and woke up this turn (<c>AIModule::getWantToEndTurn</c>); a unit without an AI module never does.
    /// </summary>
    private bool WantsToEndTurn(BattleUnit unit) =>
        unit.Ai is { } ai && (ai.WantToEndTurn || !UsesBrutalAi(unit) && unit.TurnsSinceStunned == 0);

    /// <summary>
    /// <c>popState</c>'s AI bookkeeping: a state of the AI's action that ends with the actor's time units as they were before the action (and is neither idle nor waiting) makes
    /// the unit want to end its turn.
    /// </summary>
    private static void NoteNoChange(BattleUnit unit, int tuBefore, BattleActionType type)
    {
        if (unit.TimeUnits == tuBefore && type is not (BattleActionType.None or BattleActionType.Wait) && unit.Ai is { } ai) ai.WantToEndTurn = true;
    }

    /// <summary>
    /// <c>UnitTurnBState</c> as <c>handleAI</c> pushes it (it charges time units, and the action is not targeting, so a turret unit turns with its body): <c>init</c> looks at the
    /// target; a unit that does not turn opens the door in front of it when the action is none (and wakes itself up when that shows it more); <c>think</c> pays and takes each eighth
    /// (the reserve asked on the unit's own side's turn, the field of view updated), stops for a unit it has not seen this turn when the action is none (its brutal allies are
    /// told) and, once it faces the target, kneels when the action says so (the reactions that draws run).
    /// </summary>
    internal BattleAiTurnOutcome AiTurn(BattleUnit unit, BattlePosition target, BattleActionType type, bool kneel)
    {
        if (unit.IsOut) return new(false, "");
        var changed = false;
        var result = "";
        var turns = unit.RequiredPosition != target && unit.DirectionTo(target) != unit.Direction;
        var spent = 0;
        var eighths = 0;
        var stop = BattleTurnStop.NoTurn;
        var door = BattleDoorAttempt.None;
        // The turn's event comes before what the turn or its door changed and before the kneel (ADR 0055).
        var place = Events.Count;
        if (!turns)
        {
            if (type == BattleActionType.None)
            {
                // Try to open a door; seeing more tiles afterwards means it was opened and the unit shall proceed.
                var tilesBefore = unit.VisibleTiles.Count;
                door = UnitOpensDoor(unit, true, -1);
                if (BattleSight.IsAiControlled(unit) && unit.VisibleTiles.Count > tilesBefore) CheckForReactivation(unit);
                if (door.Result == BattleDoorResult.NotEnoughTimeUnits) result = "STR_NOT_ENOUGH_TIME_UNITS";
                changed = door.Changed;
            }
        }
        else
        {
            unit.LookAt(target, turret: false);
            var sight = Sight();
            var cost = unit.TurnCost(RequiredRules);
            while (true)
            {
                if (unit.Faction == Side && !PanicsRunning && !CheckReservedTimeUnits(unit, cost, 0, false).Allowed)
                {
                    unit.AbortTurn();
                    stop = BattleTurnStop.ReservedTimeUnits;
                    break;
                }
                if (!unit.SpendTimeUnits(cost))
                {
                    result = "STR_NOT_ENOUGH_TIME_UNITS";
                    unit.AbortTurn();
                    stop = BattleTurnStop.NotEnoughTimeUnits;
                    break;
                }
                spent += cost;
                var spotted = unit.UnitsSpottedThisTurn.Count;
                unit.Turn(turret: false);
                eighths++;
                changed = true;
                sight.CalculateFov(unit);
                if (unit.Faction == Side && !PanicsRunning && type == BattleActionType.None && unit.UnitsSpottedThisTurn.Count > spotted)
                {
                    ReactivateBrutalAllies(unit);
                    unit.AbortTurn();
                    stop = BattleTurnStop.SpottedUnits;
                    break;
                }
                if (unit.Status == BattleUnitStatus.Standing)
                {
                    stop = BattleTurnStop.Arrived;
                    break;
                }
            }
            if (stop == BattleTurnStop.Arrived && kneel && !unit.Floating && !unit.Kneeled)
            {
                var kneelCost = unit.KneelChangeCost;
                var kneelPlace = Events.Count;
                if (unit.SpendTimeUnits(kneelCost))
                {
                    unit.Kneel(!unit.Kneeled);
                    Events.Insert(kneelPlace, new UnitKneeled(unit.Id, unit.Kneeled, kneelCost));
                    // Kneeling or standing up can reveal new terrain or units.
                    sight.CalculateFov(unit.RequiredPosition, 1, updateTiles: false);
                    CheckReactionFire(unit, new BattleReactionOrigin(BattleActionType.Kneel));
                    changed = true;
                }
            }
        }
        if (eighths != 0 || door.Changed)
            Events.Insert(place, new UnitTurned(unit.Id, unit.Direction, eighths, spent + door.TimeUnitsSpent, stop, door.Result, door.DoorsOpened, door.Centre) { Sound = DoorSound(unit, door.Result) });
        WarnOf(unit, result);
        RunStates();
        return new(changed, result);
    }

    /// <summary>The loop the walk, turn and sight share: a unit saw one it had not seen this turn, so the brutal units of its side, which already passed, think again.</summary>
    internal void ReactivateBrutalAllies(BattleUnit unit)
    {
        foreach (var other in _units)
        {
            if (other.IsOut || other.Ai is null || other.Faction != unit.Faction || !UsesBrutalAi(other) || !AiThinksFor(other)) continue;
            CheckForReactivation(other);
        }
    }

    /// <summary>
    /// <c>BattleUnit::checkForReactivation</c>: a unit that wanted to end its turn thinks again when it has the time units for some attack (the shots and the hit of a weapon in
    /// its hands, its melee or firearm special weapon, or the grenade it could throw) or can still move.
    /// </summary>
    internal void CheckForReactivation(BattleUnit unit)
    {
        var can = CanAttack(unit, HandWeapon(unit, RightHand)) || CanAttack(unit, HandWeapon(unit, LeftHand)) ||
            CanAttack(unit, UtilityWeapon(unit, RuntimeBattleItem.MeleeBattleType)) || CanAttack(unit, SpecialWeapon(unit, RuntimeBattleItem.FirearmBattleType)) ||
            CanAttack(unit, GrenadeFromBelt(unit));
        if (!can && !(unit.Ai is not null && IsAnyMovementPossible(unit))) return;
        if (unit.Ai is { } ai) ai.WantToEndTurn = false;
        unit.DontReselect = false;
    }

    /// <summary>Whether the unit can pay for the snap shot, the hit, the aimed shot, the auto shot or the throw of the weapon (a missing weapon pays for none).</summary>
    private bool CanAttack(BattleUnit unit, BattleItem? weapon)
    {
        if (weapon is null) return false;
        var rules = RequiredRules;
        return BattleActionCost.For(rules, BattleActionType.SnapShot, unit, weapon).HaveTimeUnits() || BattleActionCost.For(rules, BattleActionType.Hit, unit, weapon).HaveTimeUnits() ||
            BattleActionCost.For(rules, BattleActionType.AimedShot, unit, weapon).HaveTimeUnits() || BattleActionCost.For(rules, BattleActionType.AutoShot, unit, weapon).HaveTimeUnits() ||
            BattleActionCost.For(rules, BattleActionType.Throw, unit, weapon).HaveTimeUnits();
    }

    /// <summary>
    /// <c>BattleUnit::getGrenadeFromBelt</c>: the strongest grenade or proximity grenade in the unit's inventory whose use delay has passed (a brutal unit takes none that does no
    /// random damage).
    /// </summary>
    private BattleItem? GrenadeFromBelt(BattleUnit unit)
    {
        BattleItem? best = null;
        var brutal = UsesBrutalAi(unit);
        foreach (var item in OrderedInventoryOf(unit))
        {
            if (brutal && item.Rule.Damage.RandomType == RuntimeItemDamageRule.RandomNone) continue;
            if (item.Rule.BattleType is not (RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.ProximityGrenadeBattleType)) continue;
            if (Turn >= item.BattleRule.Combat.AiUseDelay && (best is null || item.Rule.Power > best.Rule.Power)) best = item;
        }
        return best;
    }

    /// <summary><c>AIModule::isAnyMovementPossible</c>: the unit can reach any tile besides its own (with all its time units and energy; as a run when the strafe option is on and it wants to).</summary>
    internal bool IsAnyMovementPossible(BattleUnit unit) =>
        AiPathfinder.FindReachableNodes(unit, new BattleActionCost(unit), false, null, true, bam: StrafeMoveType(unit)).Nodes.Count > 1;
}
