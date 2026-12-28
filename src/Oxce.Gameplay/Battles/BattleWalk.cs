using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// Walking and flying (Phase 7 branch 4 S8): <c>BattlescapeGame::primaryAction</c>'s walk, <c>moveUpDown</c> and <c>UnitWalkBState</c> run to
/// their end. The reference's <c>think</c> is called once per animation tick: the port runs it as one loop whose cycles are the reference's
/// (a step starts in one cycle and is finished, with everything that follows it, at the start of the next; a turn eighth is one cycle), a step
/// collapsed into <see cref="WalkStep"/>. The reaction fire after a step (<see cref="CheckReactionFire"/>) pushes its states behind the walk, which runs them once it ended. No state of the walk refuses after it
/// has changed something (S11 retired the trial copy that used to run the command first).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>What a walk did, for the command's last event.</summary>
    internal readonly record struct BattleWalkResult(BattleWalkStop Stop, int Steps, int TimeUnitsSpent, int EnergySpent);

    /// <summary>
    /// <c>primaryAction</c>'s run, strafe and sneak flags: how the unit moves when a player asks for <paramref name="asked"/>. What its armor does not allow by its size is a normal
    /// walk. Refused for an armor that does not move at all, and for a value that is no way of moving.
    /// </summary>
    private CampaignReason? ResolveMove(BattleUnit unit, BattlePosition target, BattleMoveType asked, out BattleMoveType move)
    {
        move = BattleMoveType.Normal;
        var armor = ArmorOf(unit);
        if (!armor.AllowsMoving) return BattleMovementReasons.WalkNotAllowed;
        if (!Enum.IsDefined(asked)) return BattleMovementReasons.WalkMoveNotAllowed;
        // The path that a normal walk would take decides between the two.
        if (asked == BattleMoveType.RunOrStrafe)
            asked = new BattlePathfinder(this, RequiredRules).Calculate(unit, target, BattleActionMove.Normal).Count > 1 ? BattleMoveType.Run : BattleMoveType.Strafe;
        var small = !unit.IsBigUnit;
        var allowed = asked switch
        {
            BattleMoveType.Run => RuntimeBattleArmor.Allows(armor.AllowsRunning, small),
            BattleMoveType.Strafe => RuntimeBattleArmor.Allows(armor.AllowsStrafing, small),
            BattleMoveType.Sneak => RuntimeBattleArmor.Allows(armor.AllowsSneaking, small),
            _ => false,
        };
        if (allowed) move = asked;
        return null;
    }

    /// <summary>
    /// The walk command (<c>primaryAction</c>): the path to <paramref name="target"/> for the move type, then <see cref="RunWalk"/>. Refused, before
    /// any change, when the armor does not allow moving, there is no path, or the first step cannot be taken. Ordered events are
    /// raised through <see cref="Events"/>. <paramref name="stepLimit"/>, <paramref name="route"/>, <paramref name="keepsFacing"/> and <paramref name="spottedCount"/> are those of <see cref="WalkUnit"/>: a route is followed as it is.
    /// </summary>
    internal CampaignReason? Walk(int unitId, BattlePosition target, BattleMoveType asked, bool ignoreSpottedEnemies, int stepLimit = 0, IReadOnlyList<int>? route = null,
        bool keepsFacing = false, int spottedCount = 0)
    {
        var events = Events;
        if (SelectionUnit(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        if (unit.Position is null) return BattleSelectionReasons.UnitUnknown;
        // UnitWalkBState steps a unit that is standing, panicking or berserk; a panicking unit's flight goes through RunWalk(panic: true) from the panic
        // (HandlePanickingUnit), and the command refuses it (and any unit mid-action), since a walk that never reaches its end must not start.
        if (unit.Status != BattleUnitStatus.Standing) return BattleMovementReasons.WalkUnitBusy;
        if (!Contains(target)) return BattleMovementReasons.WalkTargetOutside;
        if (stepLimit < 0 || spottedCount < 0 || spottedCount > (route is null ? 0 : unit.UnitsSpottedThisTurn.Count) || keepsFacing && (route is null || asked != BattleMoveType.Strafe) || route is not null && (asked == BattleMoveType.RunOrStrafe || route.Count > Map.TileCount ||
                route.Any(static direction => direction is < 0 or > BattleUnit.DirectionDown)))
            return BattleMovementReasons.WalkRouteInvalid;
        // primaryAction sets the current action's run, strafe and sneak flags from what the armor allows before it plans the walk; moveUpDown reuses them (the action is the same object).
        var notAllowed = ResolveMove(unit, target, asked, out var move);
        // if running or shifting, ignore spotted enemies (i.e. don't stop)
        var ignore = ignoreSpottedEnemies || move == BattleMoveType.Run && RequiredRules.Campaign.ExtendedRunningCost;
        _currentActions[unit.Controller] = move == BattleMoveType.Strafe ? new(BattleActionMove.Normal, true, ignore) : new((BattleActionMove)move, false, ignore);
        if (notAllowed is not null) return notAllowed;
        var bam = (BattleActionMove)move;
        var pathfinder = new BattlePathfinder(this, RequiredRules);
        if (route is not null) pathfinder.Resume(route, keepsFacing && move == BattleMoveType.Strafe);
        else
        {
            pathfinder.Calculate(unit, target, bam);
            if (pathfinder.StartDirection == -1) return BattleMovementReasons.WalkNoPath;
        }
        var refusal = RunWalk(unit, pathfinder, bam, move == BattleMoveType.Strafe, ignore, events, playerTarget: target, stepLimit: stepLimit, continued: route is not null, spottedCount: spottedCount);
        // The explosions a unit that blows itself up pushed, and the reactions the walk drew, run behind the walk state; the falls they start follow.
        RunStates();
        if (refusal is null) ResolveFalls(raise: true);
        return refusal;
    }

    /// <summary>
    /// What each player's current action keeps from its last walk command, with which <c>moveUpDown</c> walks: the run or sneak, the strafe over it (<c>BattleAction::getMoveType</c>), which every
    /// turn command sets again (<c>secondaryAction</c>, true for a turret's turn alone), and <c>ignoreSpottedEnemies</c>. The reference's one client keeps one; the port keeps one per commanding
    /// player, the unit's controller (ADR 0045). Never saved: a loaded battle starts with a normal walk that stops.
    /// </summary>
    private readonly Dictionary<BattleController, CurrentAction> _currentActions = [];

    private readonly record struct CurrentAction(BattleActionMove Below, bool Strafe, bool IgnoreSpotted)
    {
        public BattleActionMove Move => Strafe ? BattleActionMove.Strafe : Below;
    }

    private void SetStrafeOf(BattleController player, bool strafe) => _currentActions[player] = _currentActions.GetValueOrDefault(player) with { Strafe = strafe };

    /// <summary>
    /// <c>BattlescapeGame::moveUpDown</c> behind the unit up and down buttons (<c>validateUpDown</c> first): a kneeling unit stands up, the path to
    /// the tile a level above or below is calculated, and the unit walks it. A path that is not there is a walk that ends where it started.
    /// </summary>
    internal CampaignReason? MoveUpDown(int unitId, bool up)
    {
        var events = Events;
        if (SelectionUnit(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        if (unit.Position is not { } position) return BattleSelectionReasons.UnitUnknown;
        if (unit.Status != BattleUnitStatus.Standing) return BattleMovementReasons.WalkUnitBusy;
        var pathfinder = new BattlePathfinder(this, RequiredRules);
        if (!pathfinder.ValidateUpDown(unit, position, up ? BattleUnit.DirectionUp : BattleUnit.DirectionDown)) return BattleMovementReasons.UpDownImpossible;
        var target = position with { Z = position.Z + (up ? 1 : -1) };
        if (!Contains(target)) return BattleMovementReasons.UpDownImpossible;
        // The kneel's result is not looked at: a unit that stays kneeling is stopped by the walk's own kneel.
        var kneelSpent = 0;
        var kneeled = false;
        // The kneel's reactions go to the back of the empty list (the first starts at once), and the walk state is pushed behind them: they play before the unit takes its step.
        if (unit.Kneeled && KneelUnit(unit.Id, out _, out var spent, raise: true) is null)
        {
            kneelSpent = spent;
            kneeled = true;
        }
        if (!ArmorOf(unit).AllowsMoving)
        {
            // The walk state aborts silently in think, after moveUpDown's kneel.
            if (!kneeled) return BattleMovementReasons.WalkNotAllowed;
            events.Add(new UnitWalkEnded(unit.Id, BattleWalkStop.Arrived, 0, kneelSpent, 0, RestingPosition(unit) ?? new BattlePosition(-1, -1, -1)));
            MarkChanged();
            RunStates();
            ResolveFalls(raise: true);
            return null;
        }
        // The walk is planned and run with the current action's flags: those of the last walk command (the reference's _currentAction keeps them), a normal walk before any.
        var current = _currentActions.GetValueOrDefault(unit.Controller);
        var bam = current.Move;
        pathfinder.Calculate(unit, target, bam);
        // The reactions of the kneel run first (the list's front); the walk state behind them then finds a unit that was shot out and pops.
        RunStates();
        var refusal = RunWalk(unit, pathfinder, bam, bam == BattleActionMove.Strafe, current.IgnoreSpotted, events, kneeled, kneelSpent, playerTarget: target);
        RunStates();
        if (refusal is null) ResolveFalls(raise: true);
        return refusal;
    }

    /// <summary>
    /// <c>UnitWalkBState</c> from <c>init</c> to the pop. Returns a refusal when the walk could not take its first step (nothing changed) or when
    /// it met something unsupported. A kneeling unit first stands up (<c>BattlescapeGame::kneel</c>). <paramref name="panic"/> is a panicking unit's
    /// flight: the time units it keeps for a shot are not asked. <paramref name="stepLimit"/> ends the walk between two steps, where nothing of it is left but its path, and
    /// <paramref name="continued"/> goes on from there: whole or in parts it is the same walk (ADR 0055).
    /// </summary>
    private CampaignReason? RunWalk(BattleUnit unit, BattlePathfinder pathfinder, BattleActionMove bam, bool strafeAction,
        bool ignoreSpotted, BattleEventSink events, bool kneeled = false, int kneelSpent = 0, bool panic = false,
        int finalFacing = -1, bool finalAction = false, bool desperate = false, BattlePosition? playerTarget = null, int stepLimit = 0, bool continued = false, int spottedCount = 0)
    {
        var sight = Sight();
        var armor = ArmorOf(unit);
        // UnitWalkBState::think pops first of all for an armor that may not move: the AI plans walks for a turret too, down a lift for one.
        if (!armor.AllowsMoving) return BattleMovementReasons.WalkNotAllowed;
        // (What was seen through a door that ended the part before is still to be judged.)
        var numUnitsSpotted = unit.UnitsSpottedThisTurn.Count - spottedCount;
        var startDirection = pathfinder.StartDirection;
        var beforeFirstStep = !continued && !strafeAction && startDirection != -1 && startDirection != unit.Direction;
        var falling = false;
        var fallingWhenStopped = false;
        var stepDone = false;
        var changed = kneeled;
        var preMovementCost = 0;
        var steps = 0;
        var timeUnitsSpent = kneelSpent;
        var energySpent = 0;
        var stop = BattleWalkStop.Arrived;
        CampaignReason? refusal = null;
        var size = unit.ArmorSize;
        // The explosions the proximity check starts: statePushNext puts them behind the walk state, which pops when it finds one.
        var proximity = new List<QueuedState>();

        // Where the unit stood up, at which the reactions to it aim (they wait for the walk's end).
        BattlePosition? stoodUpAt = null;
        BattleWalkRest? rest = null;

        // The action's result, or the warning of what is kept in reserve, which the battlescape shows.
        var result = "";

        // cancelCurentMove: a unit that stopped without a floor keeps falling first; otherwise the path is dropped and the state pops.
        bool Cancel(BattleWalkStop why, string warning = "")
        {
            // (A panicking unit's action is none of the player's, and popState warns of those alone.)
            if (warning.Length != 0 && !panic) result = warning;
            if (fallingWhenStopped && !falling)
            {
                falling = true;
                return false;
            }
            pathfinder.AbortPath();
            stop = why;
            return true;
        }

        bool Spotted() => !ignoreSpotted && !falling && !desperate && unit.Status != BattleUnitStatus.Panicking && numUnitsSpotted != unit.UnitsSpottedThisTurn.Count;

        // Whether the walk may end here for the step limit, with its path the only thing that the next command needs: no fall or jump goes on, every sighting has been judged, and nothing waits
        // for the end of the walk that would find the unit elsewhere if it went on (the reactions to its standing up do nothing once it has left the tile).
        // (A unit that has burnt its own floor can still step from over a ladder to a floor, also through a UFO's door, and waits to fall meanwhile.)
        // Before a UFO's door that is opening it may end in any case, as the player can still turn back there; the next command is told of a sighting through it.
        bool EndsAtStepLimit(bool atDoor = false)
        {
            if (stepLimit <= 0 || !atDoor && (steps < stepLimit || Spotted()) || pathfinder.StartDirection == -1 || fallingWhenStopped || _fallingUnits.Count != 0 ||
                _deferredBack is { Count: > 0 } && (stoodUpAt is not { } stood || BattleMap.Footprint(unit.Position!.Value, size).Contains(stood))) return false;
            stop = BattleWalkStop.StepLimit;
            rest = new BattleWalkRest(SlotOf(unit), (BattleMoveType)bam, pathfinder.Path) { KeepsFacing = pathfinder.StrafeMove, SpottedCount = Spotted() ? unit.UnitsSpottedThisTurn.Count - numUnitsSpotted : 0 };
            return true;
        }

        // One call of think(); true when the state is popped.
        bool Think()
        {
            if (unit.Kneeled)
            {
                if (KneelUnit(unit.Id, out _, out var spentOnKneel, raise: true) is { } kneelRefusal)
                {
                    pathfinder.AbortPath();
                    // Whatever kept it down, the result is the time units' (UnitWalkBState::think), over the reserve's warning.
                    refusal = kneelRefusal with { TextKey = BattleMovementReasons.TimeUnitsKey };
                    return true;
                }
                timeUnitsSpent += spentOnKneel;
                stoodUpAt = unit.Position;
                changed = true;
                return false;
            }
            if (unit.IsOut)
            {
                pathfinder.AbortPath();
                stop = BattleWalkStop.Incapacitated;
                return true;
            }

            if (stepDone)
            {
                // The step is over: unit moved from one tile to the other, update the tiles.
                stepDone = false;
                AfterWalkStep?.Invoke(unit);
                // updateSoldierInfo (the time units display's refresh) recomputes the selected unit's view on X-COM's turn (playableUnitSelected). The selection is client state and a command names
                // its unit (ADR 0037), so the walker of X-COM's faction stands in for it: the reference's walker on X-COM's turn is the selection (a panic selects its unit, autoCombat the AI unit it
                // moves, the port's AI units of X-COM's side, ADR 0042), and a unit of another faction is not X-COM's selection (branch audit C-L3).
                if (unit.Faction == BattleFaction.Player) sight.CalculateFov(unit);
                var position = unit.Position!.Value;
                fallingWhenStopped = unit.HaveNoFloorBelow && position.Z != 0 && unit.MovementType != MovementTypeFly;
                // We do not have any footing but "jump" from a ladder to reach the ledge.
                var ladderJump = position.Z != 0 && Map.HasLadder(Map.TileIndex(position with { Z = position.Z - 1 })) &&
                    unit.LastPosition == position with { Z = position.Z - 1 } && pathfinder.StartDirection != -1;
                falling = fallingWhenStopped && !ladderJump;
                if (falling)
                {
                    for (var x = size - 1; x >= 0; x--)
                        for (var y = size - 1; y >= 0; y--)
                        {
                            var below = new BattlePosition(position.X + x, position.Y + y, position.Z - 1);
                            if (!Contains(below) || Map.UnitAt(Map.TileIndex(below)) is null) continue;
                            // The unit falls onto another: UnitFallBState runs first (the path loses its next step, as the reference's does).
                            falling = false;
                            fallingWhenStopped = false;
                            pathfinder.DequeuePath();
                            AddFallingUnit(unit);
                            _reactionDuringFall = false;
                            ResolveFalls(raise: true);
                            // UnitFallBState: a unit that landed and drew a reaction aborts the walk's path.
                            if (_reactionDuringFall)
                            {
                                _reactionDuringFall = false;
                                pathfinder.AbortPath();
                            }
                            return false;
                        }
                }

                // if the unit burns floor tiles, burn floor tiles as long as we're not falling
                if (!falling && BurnsFloor(unit))
                {
                    BurnFloor(unit);
                    // (A unit that burnt a hole stays standing: gravity queued it, and its fall runs when the walk is over.)
                    if (unit.Status != BattleUnitStatus.Standing)
                    {
                        pathfinder.AbortPath();
                        return true;
                    }
                }
                foreach (var faction in Enum.GetValues<BattleFaction>())
                    if (faction != unit.Faction) SetSpotted(unit, faction, false);
                var change = CheckForProximityGrenades(unit, proximity);
                // Move our personal lighting with us, and update the unit visibility of everyone who can see the last and the present position.
                Field.CalculateLighting(change != 0 ? BattleLightLayer.Items : BattleLightLayer.Units, position, 2);
                sight.CalculateFov(position, 2, updateTiles: false);
                // If our friends have already passed, wake them up again (before the explosion ends the walk, as the reference's order is).
                var spottedByStep = Spotted();
                if (spottedByStep) ReactivateBrutalAllies(unit);
                if (change > 1)
                {
                    // popState: the walk is over; the explosion the check pushed runs behind it.
                    stop = BattleWalkStop.ProximityExplosion;
                    return true;
                }
                if (spottedByStep) return Cancel(BattleWalkStop.SpottedUnits);
                if (!falling && !fallingWhenStopped)
                {
                    // checkReactionFire: the reactors shoot once the walk ended; the unit got fired upon, stop walking.
                    if (CheckReactionFire(unit, playerTarget is { } destination ? new BattleReactionOrigin(BattleActionType.None, Target: destination, Move: bam) : new BattleReactionOrigin(BattleActionType.Walk, Move: bam))) return Cancel(BattleWalkStop.ReactionFire);
                }
            }

            // we are just standing around, shouldn't we be walking?
            if (unit.Status == BattleUnitStatus.Standing)
            {
                if (EndsAtStepLimit()) return true;
                var direction = pathfinder.StartDirection;
                if (falling) direction = BattleUnit.DirectionDown;
                if (direction == -1)
                {
                    // postPathProcedures: an AI unit's final facing, and the turn a hiding unit makes to look back (both free: the unit turns whole, with its field of view updated).
                    if (BattleSight.IsAiControlled(unit))
                    {
                        var facing = finalFacing;
                        if (finalAction) unit.DontReselect = true;
                        // A charging unit looks at its target (and strikes it when it is in reach); it makes no hiding turn.
                        if (!ChargeFacing(unit, ref facing) && unit.IsHiding)
                        {
                            facing = unit.Direction + 4;
                            unit.IsHiding = false;
                            unit.DontReselect = true;
                        }
                        if (facing != -1)
                        {
                            var (was, turret, turnPlace) = (unit.Direction, unit.DirectionTurret, events.Count);
                            unit.LookAt(facing & 7, false);
                            while (unit.Status == BattleUnitStatus.Turning)
                            {
                                unit.Turn(false);
                                sight.CalculateFov(unit);
                            }
                            RaiseFreeTurn(unit, was, turret, turnPlace, turretAlone: false);
                        }
                    }
                    Field.CalculateLighting(BattleLightLayer.Units, unit.Position);
                    sight.CalculateFov(unit);
                    // If our friends have already passed, wake them up again.
                    if (Spotted()) ReactivateBrutalAllies(unit);
                    if (!falling)
                    {
                        stop = BattleWalkStop.Arrived;
                        return true;
                    }
                    return false;
                }

                if (pathfinder.StrafeMove) unit.FaceDirection = unit.Direction;
                var step = pathfinder.GetTuCost(unit.Position!.Value, direction, unit, bam);
                int tu = step.Cost.Time, energy = step.Cost.Energy;
                if (!step.IsValid) return Cancel(BattleWalkStop.PathBlocked);
                if (tu > unit.TimeUnits) return Cancel(BattleWalkStop.NotEnoughTimeUnits, BattleMovementReasons.TimeUnitsKey);
                if (energy > unit.Energy) return Cancel(BattleWalkStop.NotEnoughEnergy, BattleMovementReasons.EnergyKey);
                // A panicking unit's flight keeps no reserve (getPanicHandled is false while the panics run).
                if (!falling && !panic)
                {
                    if (CheckReservedTimeUnits(unit, tu, energy, false) is { Allowed: false } kept) return Cancel(BattleWalkStop.ReservedTimeUnits, kept.Key);
                }

                // we are looking in the wrong way, turn first (unless strafing); turning during walking costs no tu
                if (direction != unit.Direction && direction < BattleUnit.DirectionUp && !pathfinder.StrafeMove)
                {
                    unit.LookAt(direction, false);
                    return false;
                }

                // now open doors (if any)
                if (direction < BattleUnit.DirectionUp)
                {
                    var place = events.Count;
                    var door = UnitOpensDoor(unit, false, direction);
                    if (door.Result == BattleDoorResult.ReservedTimeUnits) result = door.Warning;
                    if (door.Changed)
                    {
                        MarkChanged();
                        changed = true;
                        timeUnitsSpent += door.TimeUnitsSpent;
                        // (Before the door's own events and what it shows, ADR 0055.)
                        events.Insert(place, new UnitWalkOpenedDoor(unit.Id, door.Result, door.DoorsOpened, door.Centre, door.TimeUnitsSpent) { Sound = DoorSound(unit, door.Result) });
                    }
                    // A UFO door: the reference waits for it to open (the port opens it at once), then thinks again; a brutal AI unit that opened one reconsiders, and the walk ends.
                    if (door.Result == BattleDoorResult.UfoDoorOpened)
                    {
                        if (UsesBrutalAi(unit) && BattleSight.IsAiControlled(unit))
                        {
                            if (unit.Ai is { } doorAi) doorAi.WantToEndTurn = false;
                            pathfinder.AbortPath();
                            stop = BattleWalkStop.Reconsidered;
                            return true;
                        }
                        return EndsAtStepLimit(atDoor: true);
                    }
                }
                for (var x = size - 1; x >= 0; x--)
                    for (var y = size - 1; y >= 0; y--)
                    {
                        var ahead = step.Position with { X = step.Position.X + x, Y = step.Position.Y + y };
                        if (!Contains(ahead)) continue;
                        // Can't walk into units in this tile, or on top of other units sticking their head into this tile.
                        if (!falling && Field.OverlappingUnit(Map.TileIndex(ahead), BattleField.OverlapIgnoreSmall) is { } inTheWay && inTheWay != unit)
                            return Cancel(BattleWalkStop.UnitInTheWay);
                    }

                // now start moving
                direction = pathfinder.DequeuePath();
                if (falling) direction = BattleUnit.DirectionDown;
                // (The step comes before what it cost, ADR 0055.)
                var stepPlace = events.Count;
                if (unit.SpendTimeUnits(tu))
                {
                    timeUnitsSpent += tu;
                    if (unit.SpendEnergy(energy))
                    {
                        var from = unit.Position!.Value;
                        var walks = WalkStep(unit, direction, step.Position);
                        beforeFirstStep = false;
                        stepDone = true;
                        changed = true;
                        steps++;
                        energySpent += energy;
                        events.Insert(stepPlace, new UnitStepped(unit.Id, from, unit.Position!.Value, direction, tu, energy) { Sounds = StepSounds(unit, from, unit.Position!.Value, walks, bam) });
                    }
                }
                return false;
            }

            // turning during walking costs no tu
            if (unit.Status == BattleUnitStatus.Turning)
            {
                var paid = 0;
                var turnPlace = events.Count;
                if (beforeFirstStep)
                {
                    // except before the first step.
                    if (armor.TurnBeforeFirstStep)
                    {
                        var cost = unit.TurnCost(RequiredRules);
                        if (unit.SpendTimeUnits(cost)) paid = cost;
                    }
                    else preMovementCost++;
                }
                timeUnitsSpent += paid;
                unit.Turn(false);
                changed = true;
                events.Insert(turnPlace, new UnitWalkTurned(unit.Id, unit.Direction, paid));
                sight.CalculateFov(unit);
                if (Spotted())
                {
                    ReactivateBrutalAllies(unit);
                    // A unit that charges a target does not stop for the units it sees.
                    if (unit.Charging is not null) return false;
                    if (beforeFirstStep)
                    {
                        preMovementCost *= unit.TurnCost(RequiredRules);
                        if (unit.SpendTimeUnits(preMovementCost)) timeUnitsSpent += preMovementCost;
                    }
                    // Not hidden, are we.
                    unit.IsHiding = false;
                    unit.AbortTurn();
                    return Cancel(BattleWalkStop.SpottedUnits);
                }
            }
            return false;
        }

        // (A guard against a fault of the port's own: a step takes at most a look, four eighths of a turn, a door, the step and a level fallen, and a route may be as long as the map has tiles.)
        var limit = 64 + 16 * (Map.Width + Map.Length + Map.Height + pathfinder.PathLength);
        var holdsBack = HoldBackPushes();
        // UnitWalkBState::cancel (battleAutoEnd's cancelCurrentAction reaches the walk when it is the state in front): after its first step, on X-COM's side with the panics handled, the path is dropped.
        var outerCancel = _walkCancel;
        _walkCancel = () =>
        {
            if (!beforeFirstStep && Side == BattleFaction.Player && !PanicsRunning) pathfinder.AbortPath();
        };
        try
        {
            for (var cycle = 0; !Think(); cycle++)
                if (cycle > limit) throw new InvalidOperationException($"The walk of battle unit {unit.Id} does not end.");
        }
        finally
        {
            _walkCancel = outerCancel;
        }

        // The states the walk pushed (the explosion of a unit that blew itself up) run behind the walk state. BattlescapeGame::think pushes the fall state only once the list is empty:
        // a unit a burnt floor or a blast dropped falls after the explosions and the reactions the walk drew, which the caller runs and then resolves the falls.
        PushBehindRunning(proximity);
        RunStates();
        if (refusal is not null)
        {
            if (holdsBack) ReleaseBackPushes();
            return refusal;
        }
        changed |= _fallingUnits.Count != 0;
        // (The rest of a walk is no walk that could not start: it ends where the whole walk would.)
        if (!changed && !continued)
        {
            // Nothing happened: a walk that could not start is refused.
            var why = stop switch
            {
                BattleWalkStop.PathBlocked => BattleMovementReasons.WalkPathBlocked,
                BattleWalkStop.NotEnoughTimeUnits => BattleMovementReasons.WalkNotEnoughTimeUnits,
                BattleWalkStop.NotEnoughEnergy => BattleMovementReasons.WalkNotEnoughEnergy,
                BattleWalkStop.ReservedTimeUnits => BattleMovementReasons.WalkTimeUnitsReserved with { TextKey = result },
                BattleWalkStop.UnitInTheWay => BattleMovementReasons.WalkUnitInTheWay,
                _ => null,
            };
            if (why is not null)
            {
                if (holdsBack) ReleaseBackPushes();
                return why;
            }
        }
        if (stop == BattleWalkStop.SpottedUnits)
            events.Add(new UnitsSpotted(unit.Id, [.. unit.UnitsSpottedThisTurn.Skip(numUnitsSpotted)]));
        // (A unit a proximity blast took out has no tile: the walk ended where it lies.)
        events.Add(new UnitWalkEnded(unit.Id, stop, steps, timeUnitsSpent, energySpent, RestingPosition(unit) ?? new BattlePosition(-1, -1, -1)) { Result = result, Rest = rest });
        MarkChanged();
        // The reactions the walk drew go to the back of the list once the end of the walk is reported (the reference's walk state has popped): the caller runs them.
        if (holdsBack) ReleaseBackPushes();
        return null;
    }
}
