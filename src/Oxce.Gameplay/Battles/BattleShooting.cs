using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// Shooting (Phase 7 branch 5 S7): <c>BattlescapeGame::primaryAction</c>'s targeting part for the aimed, snap and auto shots, <c>UnitTurnBState</c> in its targeting form,
/// and <c>ProjectileFlyBState</c> for the shots (the checks of <c>init</c>, close quarters combat, the target voxel, <c>createNewProjectile</c> for a straight or an arcing
/// shot, <c>think</c>'s impact, the shotgun's pellets, the statistics and the end of the action). The projectile's flight is collapsed: a shot flies and lands within one
/// <c>think</c>, and the explosion of its impact is the next state of the list. The throw is S8's first part (<see cref="ThrowAction"/> and the throw branches here), the launch the rest of S8, the reaction shot S9's, the AI's shot branch 6's.
/// User options at their defaults: realistic accuracy and off-centre shooting are off.
/// </summary>
internal sealed partial class BattleState
{
    private static readonly (int X, int Y)[] SurroundingTiles = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];

    /// <summary>The direction offsets a failed close quarters check turns the shot by (down, up, left 90, left 45, right 45, right 90).</summary>
    private static readonly int[] CloseQuartersFailedResults = [0, 0, 6, 7, 1, 2];

    /// <summary>
    /// ActionMenuState's constructor for a shot: a firearm the unit can shoot with (<see cref="WeaponShoots"/>) with a cost for the shot; a launcher (a weapon with waypoints)
    /// offers the launch in place of the aimed shot, and no shot whose ammunition slot it shares with the launch.
    /// </summary>
    private bool WeaponOffersShot(BattleResearchGate research, BattleUnit unit, BattleItem weapon, BattleAimKind kind) =>
        weapon.Rule.BattleType == RuntimeBattleItem.FirearmBattleType && WeaponShoots(research, unit, weapon) && FirearmOffers(weapon, kind);

    /// <summary>The menu's rule for a firearm (shared by <see cref="AimMenu"/> and the shooting command): the launcher offers the launch and no aimed shot, and no shot of the slot it launches from.</summary>
    private bool FirearmOffers(BattleItem weapon, BattleAimKind kind)
    {
        var battleRule = weapon.BattleRule;
        var costs = battleRule.ActionCosts;
        var launcher = CurrentWaypoints(weapon) != 0;
        var slotLauncher = battleRule.ActionAmmoSlots[0];
        return kind switch
        {
            BattleAimKind.AutoShot => (!launcher || slotLauncher != battleRule.ActionAmmoSlots[1]) && costs.Of(RuntimeItemActionCosts.Auto).Cost.Time > 0,
            BattleAimKind.SnapShot => (!launcher || slotLauncher != battleRule.ActionAmmoSlots[2]) && costs.Of(RuntimeItemActionCosts.Snap).Cost.Time > 0,
            BattleAimKind.Launch => launcher,
            BattleAimKind.AimedShot => !launcher && costs.Of(RuntimeItemActionCosts.Aimed).Cost.Time > 0,
            _ => false,
        };
    }

    /// <summary>
    /// A shot with a weapon in the hand of a unit of the side on turn: <c>ActionMenuState::handleAction</c>'s checks (the weapon is held, offers the shot and is usable:
    /// research, depth, psi, hands), then <c>primaryAction</c>, which pushes the targeting turn and the projectile state with no further check. The unit turns to the
    /// target, each eighth paying its time units (the reserve is not asked), then <c>ProjectileFlyBState</c> checks the time units, the ammunition, the range and the line of
    /// fire, pays, and fires the weapon's shots. A check that fails after the unit turned stops the action with <see cref="UnitAttackStopped"/>; one that fails with nothing
    /// changed (the unit already faced the target) is a refusal. The states, the explosions and deaths they start and the falls then run
    /// (<see cref="RunStates"/>, <see cref="ResolveFalls(bool)"/>). The reactions the shot draws run with them (S9).
    /// </summary>
    internal CampaignReason? ShootAction(BattleResearchGate research, int unitId, int itemId, BattleAimKind kind, BattlePosition target, bool forceFire,
        IReadOnlyList<BattlePosition>? sprayWaypoints = null)
    {
        ArgumentNullException.ThrowIfNull(research);
        if (SelectionUnit(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        if (unit.Position is null) return BattleSelectionReasons.UnitUnknown;
        if (WeaponOf(unit, itemId) is not { } weapon) return BattleAttackReasons.WeaponUnavailable;
        if (kind is not (BattleAimKind.AutoShot or BattleAimKind.SnapShot or BattleAimKind.AimedShot) || !SkillRuns(unit) && !WeaponOffersShot(research, unit, weapon, kind))
            return BattleShotReasons.ShotNotOffered;
        var type = AimType(kind);
        // handleAction's research and canUseWeapon checks, which the click of an aim a skill chosen during another aim left after them skips (ProjectileFlyBState asks neither).
        if (!UseChecksWaived(unit) && CanUseWeapon(research, weapon, unit, false, type) is { Usable: false } usable) return BattleAttackReasons.ForMessage(usable.Message);
        // primaryAction's spray targeting: the waypoints of an auto shot with a weapon that has spray waypoints (the first is the action's target).
        var spray = sprayWaypoints is { Count: > 0 };
        if (spray)
        {
            if (kind != BattleAimKind.AutoShot || sprayWaypoints!.Count > weapon.BattleRule.Combat.SprayWaypoints)
                return BattleShotReasons.SprayNotOffered;
            if (sprayWaypoints.Any(waypoint => !Contains(waypoint))) return BattleShotReasons.TargetOutside;
            target = sprayWaypoints[0];
        }
        if (!Contains(target)) return BattleShotReasons.TargetOutside;

        // (Ctrl force-fires only under Options::forceFire.)
        var action = new BattleAimAction(unit, type, weapon, target) { ForceFire = forceFire && Options.ForceFire, CtrlPressed = forceFire };
        if (spray)
        {
            action.SprayTargeting = true;
            action.Waypoints.AddRange(SprayVoxels(sprayWaypoints!, ActionConfig(weapon, ActionIndex(BattleActionType.AutoShot)!.Value).Shots));
        }
        return RunProjectileAction(unit, weapon, kind, action);
    }

    /// <summary>
    /// A throw of an item in the hand of a unit of the side on turn: <c>ActionMenuState::handleAction</c> (a throw needs neither research nor <c>canUseWeapon</c>) and
    /// <c>primaryAction</c>, which pushes the targeting turn and the projectile state with no further check, as for a shot. <c>ProjectileFlyBState</c> then checks the time
    /// units and the throwing range (<c>validThrowRange</c>), finds the arc and lets the item leave the unit; the item lands, or its fuse blows it up where it lands.
    /// </summary>
    internal CampaignReason? ThrowAction(int unitId, int itemId, BattlePosition target, bool forceFire)
    {
        if (SelectionUnit(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        if (unit.Position is null) return BattleSelectionReasons.UnitUnknown;
        if (WeaponOf(unit, itemId) is not { } weapon) return BattleAttackReasons.WeaponUnavailable;
        var battleRule = weapon.BattleRule;
        // The menu's throw line: an item that is not fixed with a time cost for the throw.
        if (!SkillRuns(unit) && (battleRule.Fixed || battleRule.ActionCosts.Of(RuntimeItemActionCosts.Throw).Cost.Time <= 0)) return BattleShotReasons.ShotNotOffered;
        if (!Contains(target)) return BattleShotReasons.TargetOutside;
        return RunProjectileAction(unit, weapon, BattleAimKind.Throw, new BattleAimAction(unit, BattleActionType.Throw, weapon, target) { ForceFire = forceFire && Options.ForceFire, CtrlPressed = forceFire });
    }

    /// <summary>
    /// A launch with a weapon in the hand of a unit of the side on turn (<c>ActionMenuState::handleAction</c>, <c>primaryAction</c>'s waypoint placing and
    /// <c>BattlescapeGame::launchAction</c>): the menu offers the launch, the unit may use the weapon (research, depth, hands), and the waypoints are tiles on the map, no more than
    /// <c>getCurrentWaypoints</c> allows (-1 is any number); the time units and the ammunition are checked before anything else (the unit does not turn for a launch it cannot
    /// pay). The unit turns to the first waypoint; the missile flies from the unit to it, and from each waypoint to the next
    /// (<c>ProjectileFlyBState</c>'s waypoint cascade) until the last one, where it explodes. The time units are paid once, by the first leg; the ammunition is spent at the end.
    /// </summary>
    /// <summary>The menu checks the launch beforehand (<c>ActionMenuState::btnActionMenuItemClick</c>, before the unit turns): the time units, then the ammunition.</summary>
    internal CampaignReason? LaunchPrecheck(BattleUnit unit, BattleItem weapon)
    {
        var launchCost = OwnActionCost(BattleActionType.Launch, unit, weapon);
        if (launchCost.Shortfall() is var shortfall && shortfall != BattleActionShortfall.None)
            return shortfall == BattleActionShortfall.NoAction ? BattleAttackReasons.ActionNotOffered : BattleAttackReasons.ForMessage(ShortfallMessage(shortfall));
        if (AmmoForActionWithMessage(weapon, ActionIndex(BattleActionType.Launch)!.Value, out var ammoMessage, out _) is null)
            return BattleAttackReasons.ForMessage(ammoMessage);
        return null;
    }

    internal CampaignReason? LaunchAction(BattleResearchGate research, int unitId, int itemId, IReadOnlyList<BattlePosition>? waypoints)
    {
        ArgumentNullException.ThrowIfNull(research);
        if (SelectionUnit(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        if (unit.Position is null) return BattleSelectionReasons.UnitUnknown;
        if (WeaponOf(unit, itemId) is not { } weapon) return BattleAttackReasons.WeaponUnavailable;
        if (!SkillRuns(unit) && !WeaponOffersShot(research, unit, weapon, BattleAimKind.Launch)) return BattleShotReasons.ShotNotOffered;
        // handleAction's checks, which the launch of an aim a skill chosen during another aim left skips (ProjectileFlyBState tests the time units and the ammunition after the turn).
        if (!UseChecksWaived(unit))
        {
            var usable = CanUseWeapon(research, weapon, unit, false, BattleActionType.Launch);
            if (!usable.Usable) return BattleAttackReasons.ForMessage(usable.Message);
            if (LaunchPrecheck(unit, weapon) is { } unready) return unready;
        }
        var allowed = CurrentWaypoints(weapon);
        if (waypoints is not { Count: > 0 } || allowed != -1 && waypoints.Count > allowed) return BattleShotReasons.WaypointsInvalid;
        if (waypoints.Any(waypoint => !Contains(waypoint))) return BattleShotReasons.TargetOutside;

        var action = new BattleAimAction(unit, BattleActionType.Launch, weapon, waypoints[0]);
        action.Waypoints.AddRange(waypoints);
        return RunProjectileAction(unit, weapon, BattleAimKind.Launch, action);
    }

    /// <summary>
    /// The states <c>primaryAction</c> pushes for a shot or a throw (the turn to the front, the projectile state to the back), their run, and the outcome of the command:
    /// the events, a refusal when nothing changed, or <see cref="UnitAttackStopped"/> when the action stopped after something did.
    /// </summary>
    private CampaignReason? RunProjectileAction(BattleUnit unit, BattleItem weapon, BattleAimKind kind, BattleAimAction action, BattleAiTurnOutcome? aiTurn = null)
    {
        var target = action.Target;
        var cost = OwnActionCost(action.Type, unit, weapon);
        // The AI turned the unit beforehand (<c>handleAI</c> pushes the full turn state, not the targeting one, before the projectile state).
        var turn = aiTurn is null ? new TargetTurnState(this, unit, target) : null;
        var flight = new ProjectileFlyState(this, action, cost) { Commanded = true };
        // The projectile state goes to the back of the list, the targeting turn to its front (first of all turn towards the target).
        if (turn is null)
        {
            PushBack(flight);
        }
        else
        {
            _states.Add(flight);
            PushFront(turn);
        }
        RunStates();
        var turnChanged = turn?.Changed ?? aiTurn!.Value.Changed;

        if (!flight.Fired)
        {
            var reason = flight.Result.Length != 0 ? flight.Result : turn?.Result ?? aiTurn!.Value.Result;
            if (!turnChanged && !flight.Touched)
                return reason.Length == 0 ? BattleAttackReasons.NotPerformed : BattleAttackReasons.ForMessage(reason);
            Events.Add(new UnitAttackStopped(unit.Id, weapon.Id, kind, reason) { Obstacles = ObstaclesKnownTo(unit.Faction, flight.Obstacles) });
            MarkChanged();
            ResolveFalls(raise: true);
            return null;
        }
        // popState shows the action's result whatever the outcome: a failed close quarters check, or the line of fire a later shot of the burst did not find.
        if (flight.Result.Length != 0) Events.Add(new UnitAttackStopped(unit.Id, weapon.Id, kind, flight.Result));
        MarkChanged();
        ResolveFalls(raise: true);
        return null;
    }

    /// <summary>
    /// The spray's targets (<c>primaryAction</c>): the shots spaced evenly along the waypoints, in voxels at the middle of each tile, the last element of the list used first
    /// (the first waypoint) and each later shot taking the one before it.
    /// </summary>
    private static List<BattlePosition> SprayVoxels(IReadOnlyList<BattlePosition> tiles, int shots)
    {
        var centres = tiles.Select(static tile => BattleGeometry.TileCentreVoxel(tile)).ToList();
        var count = centres.Count;
        var voxels = new List<BattlePosition>();
        for (var i = shots - 1; i > 0; --i)
        {
            // Evenly space shots along the waypoints according to the number of waypoints and the number of shots.
            var index = Math.Max(0, Math.Min(count - 1, i * (count - 1) / (shots - 1)));
            var previous = centres[index];
            var next = centres[Math.Min(count - 1, index + 1)];
            var part = i * (count - 1) % (shots - 1);
            voxels.Add(new BattlePosition(previous.X + (next.X - previous.X) * part / (shots - 1), previous.Y + (next.Y - previous.Y) * part / (shots - 1),
                previous.Z + (next.Z - previous.Z) * part / (shots - 1)));
        }
        voxels.Add(centres[0]);
        return voxels;
    }

    /// <summary>
    /// <c>UnitTurnBState</c> for a targeting turn (the action is targeting, so a turret unit turns only its turret): <c>init</c> looks at the target, and <c>think</c> pays and
    /// takes each eighth with the field of view updated; the reserve is not asked, a unit that cannot pay stops with <c>STR_NOT_ENOUGH_TIME_UNITS</c> (the shot then follows).
    /// </summary>
    private sealed class TargetTurnState(BattleState battle, BattleUnit unit, BattlePosition target) : QueuedState
    {
        private bool _turret;
        private int _eighths;
        private int _spent;
        private int _place;

        /// <summary>Whether the unit paid or turned anything.</summary>
        public bool Changed { get; private set; }

        /// <summary>BattleAction::result: the message of a turn that could not be paid.</summary>
        public string Result { get; private set; } = "";

        public override void Init()
        {
            if (unit.IsOut)
            {
                battle.PopState();
                return;
            }
            // If the unit has a turret and we are turning during targeting, then only the turret turns.
            _turret = unit.TurretType != -1;
            if (unit.RequiredPosition != target) unit.LookAt(target, _turret);
            if (unit.Status != BattleUnitStatus.Turning) battle.PopState();
        }

        public override void Think()
        {
            var sight = battle.Sight();
            _place = battle.Events.Count;
            while (true)
            {
                var timeUnits = _turret ? 1 : unit.TurnCost(battle.RequiredRules);
                if (!unit.SpendTimeUnits(timeUnits))
                {
                    Result = "STR_NOT_ENOUGH_TIME_UNITS";
                    unit.AbortTurn();
                    Done(BattleTurnStop.NotEnoughTimeUnits);
                    return;
                }
                Changed = true;
                ++_eighths;
                _spent += timeUnits;
                unit.Turn(_turret);
                sight.CalculateFov(unit);
                if (unit.Status == BattleUnitStatus.Standing)
                {
                    Done(BattleTurnStop.Arrived);
                    return;
                }
            }
        }

        /// <summary>The turn is over: what the unit turned and paid is reported when it did anything, before what the turn showed (ADR 0055).</summary>
        private void Done(BattleTurnStop stop)
        {
            if (_eighths != 0) battle.Events.Insert(_place, new UnitTurned(unit.Id, _turret ? unit.DirectionTurret : unit.Direction, _eighths, _spent, stop) { Turret = _turret });
            battle.PopState();
        }
    }

    /// <summary>
    /// <c>ProjectileFlyBState</c> for the aimed, snap and auto shots. <c>init</c> checks the time units, the ammunition and the range, runs close quarters combat, finds the target
    /// voxel (<see cref="ChooseTargetVoxel"/>) and creates the first projectile; <c>think</c> lets the projectile land (an <see cref="ExplosionState"/> goes in front, then the
    /// hit's statistics, the shotgun's pellets), creates the next shot of the burst, and at the end checks for reactions and turns the unit back.
    /// </summary>
    private sealed class ProjectileFlyState(BattleState battle, BattleAimAction action, BattleActionCost cost, int range = 0, BattlePosition? originTile = null) : QueuedState
    {
        private readonly BattleUnit _unit = action.Actor;

        /// <summary>The tile the projectile starts from: the unit's, or for a later leg of a launch the waypoint it left.</summary>
        private readonly BattlePosition _origin = originTile ?? action.Actor.RequiredPosition;
        private BattleItem? _ammo;
        private BattlePosition? _targetVoxel;
        private BattlePosition? _originVoxel;
        private BattleProjectile? _projectile;
        private BattleVoxelType _impact = BattleVoxelType.Empty;
        private bool _initialized;

        /// <summary>Whether a shot left the weapon.</summary>
        public bool Fired { get; private set; }

        /// <summary><c>ProjectileFlyBState::cancel</c>: when the battle auto-ends with every alien down, the burst's remaining shots are not fired.</summary>
        public override void Cancel()
        {
            if (battle.AllEnemiesNeutralized) action.AutoShotCounter = 1000;
        }

        /// <summary><c>targetFloor</c>: a launch leg whose waypoint is the tile it starts from aims at the floor.</summary>
        public bool TargetFloor { get; init; }

        /// <summary>
        /// Whether the state changed the battle before it stopped: close quarters combat drew from the battle's random source (a candidate reached the sneak up roll,
        /// whatever the rolls gave), the spray's turn changed the unit's direction or turret direction, or a shot's deviation was drawn before it found nothing.
        /// </summary>
        public bool Touched { get; private set; }

        /// <summary>What stopped the first shot or throw of X-COM's unit on its turn (<c>Map::enableObstacles</c>); empty when it was fired or stopped before it was aimed.</summary>
        public IReadOnlyList<BattleObstacle> Obstacles { get; private set; } = [];

        /// <summary>Whether a command runs the attack and reports how it stopped (<see cref="UnitAttackStopped"/>); a panicking unit's shot tells its obstacles itself.</summary>
        public bool Commanded { get; init; }

        /// <summary>The obstacles that the search for the first shot's line meets; null when none are marked: on another side's turn, and for a reaction (the AI's scan of a unit, <c>canTargetUnit</c>, and its arcs, <c>validateThrow</c>, mark nothing).</summary>
        private List<BattleObstacle>? _metObstacles;

        /// <summary>BattleAction::result: why the shot did not start.</summary>
        public string Result => action.Result;

        private int ConfigIndex => BattleState.ActionIndex(action.Type) ?? throw new InvalidOperationException("The action is not a shot.");

        public override void Init()
        {
            if (_initialized) return;
            _initialized = true;

            var weapon = action.Weapon;
            // A unit that is not of the side on turn reacts (reactionShoot): no message is shown for it.
            var reactionShoot = _unit.Faction != battle.Side;
            if (!battle.Contains(action.Target)) // invalid target position
            {
                battle.PopState();
                return;
            }

            // test TU only on the first launch waypoint or a normal shot
            if (range == 0 && cost.Shortfall() is var shortfall && shortfall != BattleActionShortfall.None)
            {
                action.Result = ShortfallMessage(shortfall);
                battle.PopState();
                return;
            }

            var throwing = action.Type == BattleActionType.Throw;
            if (!throwing)
            {
                _ammo = battle.AmmoForActionWithMessage(weapon, ConfigIndex, out var message, out _);
                if (_ammo is null)
                {
                    if (!reactionShoot) action.Result = message;
                    battle.PopState();
                    return;
                }
            }

            if (_unit.IsOut || _unit.IsOutThresholdExceeded)
            {
                // something went wrong - we can't shoot when dead or unconscious, or if we're about to fall over.
                battle.PopState();
                return;
            }

            // reaction fire: the unit that acted must still stand on the target tile, and the reactor turns to it for free
            if (reactionShoot && !battle.StartReaction(_unit, action.Target))
            {
                battle.PopState();
                return;
            }

            if (throwing)
            {
                var targetTile = battle.Map.TileIndex(action.Target);
                if (!battle.Sight().ValidThrowRange(action, battle.Sight().OriginVoxel(action), targetTile, battle.Depth))
                {
                    action.Result = "STR_OUT_OF_RANGE";
                    battle.PopState();
                    return;
                }
                // An item thrown at a tile whose floor is 24 high (a full block) lands on the level above.
                if (battle.Map.TerrainLevel(targetTile) == -24 && action.Target.Z + 1 < battle.Map.Height)
                    action.Target = action.Target with { Z = action.Target.Z + 1 };
            }
            else if (BattleState.IsOutOfRange(weapon, BattleSight.DistanceSquared(_unit, action.Target)))
            {
                action.Result = "STR_OUT_OF_RANGE";
                battle.PopState();
                return;
            }

            CloseQuartersCombat();

            var isPlayer = battle.Side == BattleFaction.Player;
            _metObstacles = isPlayer && !reactionShoot ? [] : null;
            // (A throw's arc is found from the action's target: its target voxel only marks obstacles and turns the drawing.)
            if (!throwing && (action.Type == BattleActionType.Launch || action.ForceFire && isPlayer || !action.PanicHandled))
            {
                // target nothing, targets the middle of the tile (a launch: a little above it, or the floor); the origin voxel is the unit's, or the middle of the waypoint's tile
                // (the reference sets the origin voxel of a later leg from the last flight's end, and init then overwrites it with this one).
                var choice = battle.ChooseTargetVoxel(action, _origin, TargetFloor);
                _targetVoxel = choice.Voxel;
                _originVoxel = choice.OriginVoxel;
            }
            else if (!BattleState.ArcingShot(weapon, action.Type))
            {
                // aim at the centre of the unit, the object, the walls or the floor (in that priority); if there is no line of fire to the centre, try elsewhere
                _targetVoxel = battle.ChooseTargetVoxel(action, _origin, obstacles: _metObstacles).Voxel;
            }

            if (CreateNewProjectile())
            {
                if (range == 0) _unit.SpendCost(cost);
                _unit.UpdateEnemyKnowledge(battle.Map.TileIndex(_unit.RequiredPosition));
            }
            else if (_metObstacles is not null)
            {
                Obstacles = _metObstacles;
                if (!Commanded && battle.ObstaclesKnownTo(_unit.Faction, Obstacles) is { Length: > 0 } known)
                    battle.Events.Add(new UnitAttackStopped(_unit.Id, weapon.Id, KindOf(action.Type), "") { Obstacles = known });
            }
            _metObstacles = null;
        }

        /// <summary>
        /// The close quarters check (the mod's <c>enableCloseQuartersCombat</c>): an enemy next to the unit that can strike it and sees it (or, with the sneak up chance, may not) makes
        /// the unit roll a melee check; a failed one spends the enemy's time units and energy and turns the shot to a random neighbouring tile, or the floor or ceiling.
        /// </summary>
        private void CloseQuartersCombat()
        {
            var combat = battle.RequiredRules.Campaign.Combat;
            var ignoresThreat = battle.ArmorOf(_unit).IgnoresMeleeThreat ?? false;
            if (combat.EnableCloseQuartersCombat == 0 || action.Type is BattleActionType.Throw or BattleActionType.Launch || _unit.TurretType != -1 || ignoresThreat) return;
            var targets = new List<BattleUnit>();
            for (var direction = 0; direction < 8; direction++)
            {
                var checkPosition = new BattlePosition(_origin.X + SurroundingTiles[direction].X, _origin.Y + SurroundingTiles[direction].Y, _origin.Z);
                if (!battle.Contains(checkPosition)) continue;
                var candidate = battle.UnitOnTile(battle.Map.TileIndex(checkPosition));
                var checkDirection = BattleGeometry.DirectionTo(checkPosition, _unit.RequiredPosition);
                if (candidate is null || _unit.Faction == candidate.Faction || !(battle.ArmorOf(candidate).CreatesMeleeThreat ?? true) ||
                    candidate.TimeUnits < combat.CloseQuartersTuCostGlobal || candidate.Energy < combat.CloseQuartersEnergyCostGlobal ||
                    !battle.ValidMeleeRange(candidate.RequiredPosition, checkDirection, candidate, _unit, out _) ||
                    // civilians don't inhibit the player, and the player doesn't inhibit civilians
                    _unit.Faction == BattleFaction.Player && candidate.Faction == BattleFaction.Neutral ||
                    _unit.Faction == BattleFaction.Neutral && candidate.Faction == BattleFaction.Player) continue;
                // From here the random stream moves (the sneak up roll, then each target's melee check): a stop after it is a change, not a refusal.
                Touched = true;
                if (RandomChance.Percent(battle.Random, combat.CloseQuartersSneakUpGlobal))
                {
                    if (_unit.Faction == BattleFaction.Hostile)
                    {
                        // the X-COM or civilian victim does not see the attacker and cannot defend itself
                        if (!candidate.HasVisibleUnit(_unit)) continue;
                    }
                    else if (_unit.TurnsSinceSpotted[(int)BattleFaction.Hostile] > 1)
                    {
                        // the aliens (as a collective) are not aware of the attacker and cannot defend themselves
                        continue;
                    }
                }
                targets.Add(candidate);
            }

            foreach (var defender in targets)
            {
                var attack = new BattleAttack(BattleActionType.CloseQuarters, _unit, action.Weapon, action.Weapon);
                if (battle.MeleeAttack(attack, defender, 0)) continue;

                // failed the check, roll again to see the result
                if (battle.Side == BattleFaction.Player) action.Result = "STR_FAILED_CQB_CHECK";
                var roll = battle.Random.NextInclusive(0, 5);
                var newTarget = _unit.RequiredPosition;
                if (roll == 1) newTarget = newTarget with { Z = newTarget.Z + 1 };
                else if (roll > 1)
                {
                    var facing = (_unit.Direction + CloseQuartersFailedResults[roll]) % 8;
                    newTarget = new BattlePosition(newTarget.X + SurroundingTiles[facing].X, newTarget.Y + SurroundingTiles[facing].Y, newTarget.Z);
                }
                // make sure the new target is in bounds, else fire at our feet
                if (!battle.Contains(newTarget)) newTarget = _unit.RequiredPosition;

                // turn to look at the new target
                var place = battle.Events.Count;
                action.Target = newTarget;
                _unit.LookAtAndTurn(newTarget);

                // we're done, spend time units and energy; and don't check the remaining candidates anymore
                defender.SpendTimeUnits(combat.CloseQuartersTuCostGlobal);
                defender.SpendEnergy(combat.CloseQuartersEnergyCostGlobal);
                battle.Events.Insert(place, new UnitCloseQuartersFailed(_unit.Id, defender.Id, newTarget, _unit.TurretType != -1 ? _unit.DirectionTurret : _unit.Direction,
                    combat.CloseQuartersTuCostGlobal, combat.CloseQuartersEnergyCostGlobal));
                Touched = true;
                break;
            }
        }

        /// <summary>ProjectileFlyBState::createNewProjectile for a shot: the trajectory (or the arc of an arcing shot) with the shooter's accuracy; it fails with no line of fire.</summary>
        private bool CreateNewProjectile()
        {
            ++action.AutoShotCounter;
            var weapon = action.Weapon;
            if (action.SprayTargeting)
            {
                // Special handling for "spray" auto attack, get target positions from the action's waypoints, starting from the back; just spraying, so the middle of the tile.
                _targetVoxel = action.Waypoints[^1];
                var targetPosition = BattleGeometry.TileOfVoxel(_targetVoxel.Value);
                // The waypoint is possibly out of range of the gun, so move the voxel to the max range of the gun if it is.
                var distanceSquared = BattleSight.DistanceSquared(_unit, targetPosition);
                if (BattleState.IsOutOfRange(weapon, distanceSquared))
                {
                    var actorPosition = _unit.RequiredPosition;
                    var maxRange = weapon.BattleRule.Combat.MaxRange;
                    var distance = (int)Math.Ceiling(MathF.Sqrt(distanceSquared));
                    var tile = new BattlePosition(actorPosition.X + (targetPosition.X - actorPosition.X) * maxRange / distance,
                        actorPosition.Y + (targetPosition.Y - actorPosition.Y) * maxRange / distance, actorPosition.Z + (targetPosition.Z - actorPosition.Z) * maxRange / distance);
                    _targetVoxel = BattleGeometry.TileCentreVoxel(tile);
                    targetPosition = tile;
                }

                // Turn at the end (to a potentially modified target position).
                var (facing, turnPlace) = ((_unit.Direction, _unit.DirectionTurret), battle.Events.Count);
                _unit.LookAtAndTurn(targetPosition);
                if ((_unit.Direction, _unit.DirectionTurret) != facing) Touched = true;
                battle.RaiseFreeTurn(_unit, facing.Direction, facing.DirectionTurret, turnPlace, turretAlone: _unit.TurretType != -1);
                action.Waypoints.RemoveAt(action.Waypoints.Count - 1);
            }

            var projectile = new BattleProjectile(battle, battle.RequiredRules, action, _origin, _targetVoxel ?? default);
            // berserking units are half as accurate
            var accuracy = battle.FiringAccuracy(_unit, weapon, action.Type) / (action.PanicHandled ? 100.0 : 200.0);
            // The deviation's draws come before the result of some paths that then find nothing (a forced arcing shot): a stop after a draw is a change, not a refusal.
            var drawn = (battle.Random as IStatefulRandomSource)?.State;
            if (action.Type == BattleActionType.Throw)
            {
                var thrown = Throw(projectile, accuracy);
                if (!thrown && (battle.Random as IStatefulRandomSource)?.State != drawn) Touched = true;
                return thrown;
            }

            BattleVoxelType impact;
            bool lineOfFire;
            if (BattleState.ArcingShot(weapon, action.Type))
            {
                impact = projectile.CalculateThrow(accuracy, _metObstacles);
                lineOfFire = impact != BattleVoxelType.Empty && impact != BattleVoxelType.OutOfBounds;
            }
            else
            {
                // (No target voxel is no line of fire: the reference's invalid voxel ends in nothing, whatever the deviation.)
                impact = _targetVoxel is null ? BattleVoxelType.Empty
                    : _originVoxel is { } originVoxel ? projectile.CalculateTrajectory(accuracy, originVoxel, false) : projectile.CalculateTrajectory(accuracy);
                // (A launch needs no hit: its waypoints are in the air.)
                lineOfFire = _targetVoxel is not null && (impact != BattleVoxelType.Empty || action.Type == BattleActionType.Launch);
            }

            if (!lineOfFire)
            {
                // no line of fire
                if ((battle.Random as IStatefulRandomSource)?.State != drawn) Touched = true;
                if (action.PanicHandled) action.Result = BattleState.ArcingShot(weapon, action.Type) ? "STR_NO_TRAJECTORY" : "STR_NO_LINE_OF_FIRE";
                _unit.AbortTurn();
                battle.PopState();
                return false;
            }

            _projectile = projectile;
            _impact = impact;
            // set the soldier in an aiming position, and we have a lift-off
            _unit.Status = BattleUnitStatus.Aiming;
            // (A launch spends its ammunition at the last impact, and is no shot for the statistics.)
            var place = battle.Events.Count;
            if (action.Type != BattleActionType.Launch)
            {
                battle.SpendAmmoForAction(weapon, ConfigIndex);
                _unit.Statistics = _unit.Statistics with { ShotsFiredCounter = _unit.Statistics.ShotsFiredCounter + 1 };
            }
            Fired = true;
            // The shot comes before the round it spent (ADR 0055).
            battle.Events.Insert(place, Flight(projectile, _ammo!, impact) with
            {
                FireSound = FireSound(projectile),
                IsLast = action.Type == BattleActionType.Launch ? action.Waypoints.Count <= 1 || impact != BattleVoxelType.Empty : NoMoreShotsToShoot(),
            });
            return true;
        }

        /// <summary>The event of the projectile that leaves: its flight, its look and what lies under and before each of its voxels.</summary>
        private UnitFired Flight(BattleProjectile projectile, BattleItem ammo, BattleVoxelType impact)
        {
            var weapon = action.Weapon;
            BattlePosition[] trajectory = [.. projectile.Trajectory];
            // (A throw has no action configuration, so the camera follows it.)
            var follows = BattleState.ActionIndex(action.Type) is not { } index || BattleState.ActionConfig(weapon, index).FollowProjectiles;
            return new UnitFired(_unit.Id, weapon.Id, ammo.Id, KindOf(action.Type), trajectory, (int)impact)
            {
                Look = projectile.LookOf(weapon, ammo, follows),
                Covers = battle.Sight().CoversOf(trajectory),
                Roll = projectile.Roll,
            };
        }

        /// <summary>
        /// The shot's sound: one of the ammunition's, or one of the weapon's when that is none (no list, or <c>fireSound: -1</c>), picked without a draw from the game's stream (<see cref="DrawSound"/>), so that the play does
        /// not depend on how many sounds a rule lists (the reference draws one there, <c>RuleItem::getRandomSound</c>; ADR 0055). It comes from where the flight starts, an arcing shot's from the unit.
        /// </summary>
        private BattleSound? FireSound(BattleProjectile projectile)
        {
            var sound = battle.DrawSound(_ammo!.BattleRule.Presentation.FireSounds);
            if (sound == -1) sound = battle.DrawSound(action.Weapon.BattleRule.Presentation.FireSounds);
            return SoundAt(sound, BattleState.ArcingShot(action.Weapon, action.Type) ? _unit.RequiredPosition : BattleGeometry.TileOfVoxel(projectile.Trajectory[0]));
        }

        /// <summary>
        /// The throw part of <c>createNewProjectile</c>: the arc with the throwing accuracy; an item that finds a place to land leaves the unit's hands (a hostile unit's grenade is
        /// primed with its default fuse, a flare's light moves out of the unit, vanilla gives throwing experience for any throw); one that does not stops the action with
        /// <c>STR_UNABLE_TO_THROW_HERE</c> and no cost.
        /// </summary>
        private bool Throw(BattleProjectile projectile, double accuracy)
        {
            var weapon = action.Weapon;
            var impact = projectile.CalculateThrow(accuracy, _metObstacles);
            if (impact == BattleVoxelType.OutOfBounds)
            {
                // unable to throw here
                action.Result = "STR_UNABLE_TO_THROW_HERE";
                cost.ClearTimeUnits();
                battle.PopState();
                return false;
            }

            var place = battle.Events.Count;
            var equipment = weapon.BattleRule;
            if (_unit.Faction != BattleFaction.Player && weapon.Rule.BattleType is RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.ProximityGrenadeBattleType)
                weapon.SetFuseTimer(BattleState.FuseTimerDefault(equipment), equipment);
            BattleState.MoveToOwner(weapon, null);
            if (battle.GlowRange(weapon) is { } glow)
            {
                battle.Field.CalculateLighting(BattleLightLayer.Units, _unit.RequiredPosition);
                battle.Sight().CalculateFov(_unit.RequiredPosition, glow, updateTiles: false);
            }
            // vanilla compatibility (throwing anything anywhere gives throwing experience)
            if (!battle.RequiredRules.Campaign.Combat.ExtendedExperienceAwardSystem) BattleState.AddExperience(_unit, TrainingKind.Throwing);

            _projectile = projectile;
            _impact = impact;
            Fired = true;
            // The throw comes before the item that left the hand and the light that went with it (ADR 0055).
            battle.Events.Insert(place, Flight(projectile, weapon, impact) with
            {
                FireSound = SoundAt(battle.Constants.ItemThrowSound, _unit.RequiredPosition),
                LandingSound = SoundAt(battle.Constants.ItemDropSound, LandingOf(projectile)),
                IsLast = true,
            });
            return true;
        }

        /// <summary>The tile a throw ends on.</summary>
        private BattlePosition LandingOf(BattleProjectile projectile)
        {
            var landing = BattleGeometry.TileOfVoxel(BattleSight.PositionFromEnd(projectile.Trajectory, BattleSight.ItemDropVoxelOffset));
            // The reference steps back from a tile just past the map's edge (ProjectileFlyBState.cpp:688-695, with its `>`); kept for parity, CalculateThrow reports OutOfBounds first.
            if (landing.Y > battle.Map.Length) landing = landing with { Y = landing.Y - 1 };
            if (landing.X > battle.Map.Width) landing = landing with { X = landing.X - 1 };
            return landing;
        }

        /// <summary>The impact of a throw: the item lands where it ends (its fuse may make it explode at once) and the light and the sight around it are updated.</summary>
        private void ThrowImpact(BattleProjectile projectile)
        {
            var weapon = action.Weapon;
            var trajectory = projectile.Trajectory;
            _projectile = null;
            var landing = LandingOf(projectile);

            var rule = weapon.Rule;
            if (battle.FuseThrowEvent(weapon))
            {
                if (rule.BattleType is RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.ProximityGrenadeBattleType)
                {
                    // it's a hot grenade to explode immediately
                    battle.PushFront(new ExplosionState(battle, battle.RequiredRules, new BattleAttack(BattleActionType.Throw, _unit, weapon, weapon),
                        BattleSight.PositionFromEnd(trajectory, BattleSight.ItemDropVoxelOffset), BattleSight.PositionFromEnd(trajectory, BattleSight.ItemDropVoxelOffset - 2),
                        null, false, 0, 0));
                }
                else
                {
                    battle.RemoveItem(weapon);
                }
            }
            else
            {
                battle.ItemDrop(landing, weapon, updateLight: true);
                // An AI unit's grenade marks the danger zone around where it landed, whoever stands there (ItemDrop sets it for a grenade that lands on a unit).
                if (BattleSight.IsAiControlled(_unit) && rule.BattleType is RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.ProximityGrenadeBattleType)
                    battle.SetDangerZone(landing, battle.ExplosionRadius(weapon, new BattleAttack(BattleActionType.Throw, _unit, weapon, weapon)), _unit);
            }
        }

        private static BattleAimKind KindOf(BattleActionType type) => type switch
        {
            BattleActionType.Throw => BattleAimKind.Throw,
            BattleActionType.AutoShot => BattleAimKind.AutoShot,
            BattleActionType.SnapShot => BattleAimKind.SnapShot,
            BattleActionType.AimedShot => BattleAimKind.AimedShot,
            BattleActionType.Launch => BattleAimKind.Launch,
            _ => throw new InvalidOperationException("The action is not a shot."),
        };

        /// <summary>BattleItem::haveNextShotsForAction: the shots fired so far are fewer than the action's.</summary>
        private bool HaveNextShots() => action.Type != BattleActionType.Throw && action.AutoShotCounter < BattleState.ActionConfig(action.Weapon, ConfigIndex).Shots;

        /// <summary>The lambda <c>noMoreShotsToShoot</c> of think.</summary>
        private bool NoMoreShotsToShoot() => !HaveNextShots() || battle.AmmoForActionWithMessage(action.Weapon, ConfigIndex, out _, out _) is null;

        public override void Think()
        {
            // The reference's think runs once per animation frame: a projectile that was just created flies on the next one, and the state thinks again after an
            // impact that pushed nothing; here those frames follow each other until the state hands over to another one or pops itself.
            while (true)
            {
                if (_projectile is null)
                {
                    var hasFloor = !_unit.HaveNoFloorBelow;
                    var unitCanFly = _unit.MovementType == MovementTypeFly;
                    if (HaveNextShots() && !_unit.IsOut && BattleState.AmmoQuantityOf(_ammo!) != 0 && (hasFloor || unitCanFly))
                    {
                        // the next shot of the burst
                        if (!CreateNewProjectile()) return;
                    }
                    else
                    {
                        Finish();
                        return;
                    }
                }
                Impact(_projectile!);
                if (!battle.IsFront(this)) return;
            }
        }

        /// <summary>The end of the action: the reaction check (<see cref="CheckReactionFire"/>), the unit stops aiming, and an infected unit turns.</summary>
        private void Finish()
        {
            if (battle.FallingUnits.Count == 0 && action.PanicHandled)
            {
                // checkReactionFire(unit, action): the reactions go to the back of the list, behind this state.
                battle.CheckReactionFire(_unit, new BattleReactionOrigin(action.Type, action.Weapon, action.Target));
            }
            if (!_unit.IsOut) _unit.AbortTurn();
            battle.ConvertInfected();
            battle.PopState();
        }

        private static float DistanceOf(List<BattlePosition> trajectory)
        {
            var distance = 0f;
            for (var index = 1; index < trajectory.Count; index++) distance += BattleSight.TrajectoryStepSize(trajectory, index);
            return distance;
        }

        /// <summary>The projectile ended its flight: the explosion of the impact goes in front of this state, with the statistics and the shotgun's extra pellets.</summary>
        private void Impact(BattleProjectile projectile)
        {
            if (action.Type == BattleActionType.Throw)
            {
                ThrowImpact(projectile);
                return;
            }
            var rules = battle.RequiredRules;
            var weapon = action.Weapon;
            var ammo = _ammo!;
            var trajectory = projectile.Trajectory;
            var attack = new BattleAttack(action.Type, _unit, weapon, ammo);
            var distance = DistanceOf(trajectory);
            _projectile = null;

            if (action.Type == BattleActionType.Launch && action.Waypoints.Count > 1 && _impact == BattleVoxelType.Empty)
            {
                // launch the next projectile in the waypoint cascade: from the waypoint it reached to the next one, with the range flown so far (the leg pays nothing and spends nothing)
                var origin = action.Waypoints[0];
                action.Waypoints.RemoveAt(0);
                action.Target = action.Waypoints[0];
                battle.PushNext(new ProjectileFlyState(battle, action, cost, (int)(range + distance), origin) { TargetFloor = origin == action.Target });
                return;
            }

            if (battle.UnitOnTile(battle.Map.TileIndex(action.Target)) is { } aimedAt && aimedAt != _unit)
                aimedAt.Statistics = aimedAt.Statistics with { ShotAtCounter = aimedAt.Statistics.ShotAtCounter + 1 };
            if (action.Type == BattleActionType.Launch) battle.SpendAmmoForAction(weapon, ConfigIndex);

            if (_impact != BattleVoxelType.OutOfBounds)
            {
                var ammoCombat = ammo.BattleRule.Combat;
                var ammoRule = ammo.Rule;
                var shotgun = ammoCombat.ShotgunPellets != 0 && ammoRule.Damage.IsDirect;
                var offset = 0;
                // explosions impact not inside the voxel but two steps back (projectiles generally move 2 voxels at a time)
                if (battle.ExplosionRadius(ammo, attack) != 0 && _impact != BattleVoxelType.Unit) offset = -2;

                battle.PushFront(new ExplosionState(battle, rules, attack, BattleSight.PositionFromEnd(trajectory, offset),
                    BattleSight.PositionFromEnd(trajectory, offset - 2), null, NoMoreShotsToShoot(), shotgun ? 0 : (int)(range + distance), 0));

                if (_impact == BattleVoxelType.Unit) ProjectileHitUnit(BattleSight.PositionFromEnd(trajectory, offset));

                // remember the unit's original experience, used for nerfing below
                _unit.RememberExperience();

                // special shotgun behaviour: trace extra projectile paths, and add bullet hits at their termination points
                if (shotgun) FirePellets(ammo, attack, projectile, offset);

                // nerf the unit's experience (gained via extra shotgun bullets)
                _unit.NerfExperience();
            }
            else if (NoMoreShotsToShoot())
            {
                _unit.Status = BattleUnitStatus.Standing;
            }
        }

        private void FirePellets(BattleItem ammo, in BattleAttack attack, BattleProjectile first, int offset)
        {
            var weapon = action.Weapon;
            var rules = battle.RequiredRules;
            var ammoCombat = ammo.BattleRule.Combat;
            var weaponCombat = weapon.BattleRule.Combat;
            var behavior = ammoCombat.ShotgunBehavior;
            var spread = ammoCombat.ShotgunSpread;
            var choke = weaponCombat.ShotgunChoke;
            var firstPelletImpact = BattleSight.PositionFromEnd(first.Trajectory, -2);
            var originalTarget = _targetVoxel ?? default;
            var target = originalTarget;
            var sight = battle.Sight();
            for (var i = 1; i < ammoCombat.ShotgunPellets; i++)
            {
                if (behavior == 1)
                {
                    // use the impact location to determine the spread (instead of the originally targeted voxel), as long as it is not the origin
                    target = firstPelletImpact != sight.OriginVoxel(action, _origin) ? firstPelletImpact : originalTarget;
                }

                var pellet = new BattleProjectile(battle, rules, action, _origin, target);
                // let it trace to the point where it hits
                var secondaryImpact = behavior == 1
                    // pellet spread based on the spread and choke values
                    ? pellet.CalculateTrajectory(Math.Max(0.0, (1.0 - spread / 100.0) * choke / 100.0))
                    // pellet spread based on the spread and the firing accuracy with the diminishing formula (the vanilla one when the spread is 100)
                    : pellet.CalculateTrajectory(Math.Max(0.0, battle.FiringAccuracy(_unit, weapon, action.Type) / 100.0 - i * 5.0 * spread / 100.0));
                if (secondaryImpact == BattleVoxelType.Empty || secondaryImpact == BattleVoxelType.OutOfBounds) continue;

                // as above: the shot is at the end of its path, and a hit goes in
                var at = BattleSight.PositionFromEnd(pellet.Trajectory, offset);
                var hit = ammo.BattleRule.Presentation.Hit;
                battle.Events.Add(new UnitPelletLanded(_unit.Id, weapon.Id, ammo.Id, at, (int)secondaryImpact, hit.Sprite, hit.Frames));
                if (secondaryImpact == BattleVoxelType.Unit) ProjectileHitUnit(at);
                var pelletDistance = DistanceOf(pellet.Trajectory);
                var power = weaponCombat.IgnoreAmmoPower
                    ? (int)(battle.PowerBonus(weapon, attack) - weaponCombat.PowerRangeReductionAt(pelletDistance))
                    : (int)(battle.PowerBonus(ammo, attack) - ammoCombat.PowerRangeReductionAt(pelletDistance));
                battle.Hit(attack, at, power, ammo.Rule.Damage, true);
            }
        }

        /// <summary>
        /// ProjectileFlyBState::projectileHitUnit: the unit the shot hit counts it, a shot at a friend counts for both, and a hit on the aimed unit counts as landed, long-range
        /// or low accuracy by the accuracy the shot had at that distance. The victim's tile becomes known to the shooter's enemies.
        /// </summary>
        private void ProjectileHitUnit(BattlePosition position)
        {
            var victim = battle.Field.OverlappingUnit(battle.Map.TileIndex(BattleGeometry.TileOfVoxel(position)));
            var targetVictim = battle.UnitOnTile(battle.Map.TileIndex(action.Target)); // who we were aiming at (not necessarily who we hit)
            if (victim is null || victim.IsOut) return;
            victim.Statistics = victim.Statistics with { HitCounter = victim.Statistics.HitCounter + 1 };
            if (_unit.OriginalFaction == BattleFaction.Player && victim.OriginalFaction == BattleFaction.Player)
            {
                victim.Statistics = victim.Statistics with { ShotByFriendlyCounter = victim.Statistics.ShotByFriendlyCounter + 1 };
                _unit.Statistics = _unit.Statistics with { ShotFriendlyCounter = _unit.Statistics.ShotFriendlyCounter + 1 };
            }
            if (victim == targetVictim) // hit our target
            {
                // (distance3dToUnitSq: the squared distance of the two positions, a big unit's far corner not counted.)
                var from = _unit.RequiredPosition;
                var to = victim.RequiredPosition;
                var distanceSquared = (from.X - to.X) * (from.X - to.X) + (from.Y - to.Y) * (from.Y - to.Y) + (from.Z - to.Z) * (from.Z - to.Z);
                var distance = (int)Math.Ceiling(MathF.Sqrt(distanceSquared));
                var accuracy = battle.FiringAccuracy(_unit, action.Weapon, action.Type);
                var dropoff = BattleState.CalculateLimits(action.Weapon, action.Type, out var upperLimit, out var lowerLimit, battle.Options.ExtenderAccuracy, battle.Depth);
                if (distance > upperLimit) accuracy -= (distance - upperLimit) * dropoff;
                else if (distance < lowerLimit) accuracy -= (lowerLimit - distance) * dropoff;
                if (accuracy < 0) accuracy = 0;
                var statistics = _unit.Statistics with { ShotsLandedCounter = _unit.Statistics.ShotsLandedCounter + 1 };
                if (distance > 30) statistics = statistics with { LongDistanceHitCounter = statistics.LongDistanceHitCounter + 1 };
                if (accuracy < distance) statistics = statistics with { LowAccuracyHitCounter = statistics.LowAccuracyHitCounter + 1 };
                _unit.Statistics = statistics;
            }
            // the victim's tile becomes known to the units that see it shot at
            var turnBefore = victim.TurnsSinceSeenBy[(int)_unit.Faction];
            victim.UpdateEnemyKnowledge(battle.Map.TileIndex(victim.RequiredPosition));
            // A victim seen again tells the brutal units of every side.
            if (turnBefore != victim.TurnsSinceSeenBy[(int)_unit.Faction])
                foreach (var other in battle.Units)
                    if (!other.IsOut && other.Ai is not null && battle.UsesBrutalAi(other)) battle.CheckForReactivation(other);
        }
    }
}
