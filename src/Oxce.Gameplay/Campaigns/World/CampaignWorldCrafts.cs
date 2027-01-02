using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>Send a ready craft to a new globe waypoint, as in GeoscapeCraftState.</summary>
public sealed record DispatchCraftToWaypoint(int BaseId, string CraftTypeId, int CraftId,
    double Longitude, double Latitude)
    : ICampaignCommand;

/// <summary>Dispatch to a visible target using stable identity rather than marker coordinates.</summary>
public sealed record DispatchCraftToTarget(int BaseId, string CraftTypeId, int CraftId,
    WorldTargetReference Target) : ICampaignCommand;

/// <summary>Recall an airborne craft to its owner base.</summary>
public sealed record RecallCraft(int BaseId, string CraftTypeId, int CraftId) : ICampaignCommand;

/// <summary>Patrol at the craft's current location and remember it for automatic relaunch.</summary>
public sealed record PatrolCraft(int BaseId, string CraftTypeId, int CraftId) : ICampaignCommand;

/// <summary>
/// ConfirmDestinationState's Transfer button: a single craft sent to another base changes base at once, with its crew, and heads
/// for it (<c>canTransferCraftsWhileAirborne</c>). Reports <see cref="CraftDestinationChanged"/> from the craft's new base.
/// </summary>
public sealed record TransferCraftToBase(int BaseId, string CraftTypeId, int CraftId, int DestinationBaseId) : ICampaignCommand;

public sealed record CraftDestinationChanged(int BaseId, string CraftTypeId, int CraftId,
    WorldTargetReference? Destination)
    : ICampaignEvent
{
    /// <summary>Whether it is the first craft of a wing sent to a target and is still to take off (<c>Craft::isTakingOff</c>), which <c>ConfirmDestinationState</c> lets be heard.</summary>
    public bool TakesOff { get; init; }
}

public sealed record CraftArrivedAtWaypoint(int BaseId, string CraftTypeId, int CraftId, int WaypointId)
    : ICampaignEvent;

public sealed record CraftLowFuel(int BaseId, string CraftTypeId, int CraftId) : ICampaignEvent;

/// <summary>The craft stopped pursuit; the last position can be confirmed as a new waypoint.</summary>
public sealed record CraftTargetLost(int BaseId, string CraftTypeId, int CraftId,
    WorldTargetReference Target, bool ReturningToBase) : ICampaignEvent
{
    /// <summary>
    /// GeoscapeState::time5Seconds opens GeoscapeCraftState at the UFO's last position: the pursued
    /// UFO left radar (even when it was also destroyed or ignored), except a retaliation assault run
    /// that landed or was destroyed.
    /// </summary>
    public bool OffersLastPosition { get; init; }
}

/// <summary>
/// Craft-only world operations. Reference: Craft::setDestination, think, returnToBase,
/// consumeFuel and GeoscapeState::time5Seconds/time10Minutes at 4df3a5e.
/// </summary>
internal sealed partial class CampaignWorld
{
    private readonly HashSet<int> _followedWaypointIds = [];
    private readonly HashSet<(string TypeId, int Id)> _returnedCraftTargets = [];

    private void RegisterCraftOperations(CampaignCapabilityRegistry registry)
    {
        registry.Command<DispatchCraftToWaypoint>(Dispatch);
        registry.Command<DispatchCraftToTarget>(DispatchTarget);
        registry.Command<RecallCraft>(Recall);
        registry.Command<TransferCraftToBase>(TransferToBase);
        registry.Command<PatrolCraft>(Patrol);
        registry.Command<DispatchCraftWing>(DispatchWing);
        registry.Timed(CampaignTimeTrigger.FiveSeconds, CampaignTimeOrder.FiveSecondsWorldCrafts,
            "world craft movement", MoveCrafts);
        registry.Timed(CampaignTimeTrigger.TenMinutes, CampaignTimeOrder.TenMinutesWorldCraftFuel,
            "world craft fuel", ConsumeCraftFuel);
        registry.Timed(CampaignTimeTrigger.ThirtyMinutes, CampaignTimeOrder.ThirtyMinutesAutoPatrol,
            "world craft auto-patrol", RelaunchAutoPatrol);
    }

    private CampaignCommandResult Dispatch(DispatchCraftToWaypoint command)
    {
        var position = new WorldPosition(command.Longitude, command.Latitude);
        if (!position.IsNormalized) throw new ArgumentOutOfRangeException(nameof(command));
        var (owner, index) = FindCraft(command.BaseId, command.CraftTypeId, command.CraftId);
        var craft = owner.Crafts[index];
        var state = craft.Logistics;
        if (DispatchReason(owner, craft) is { } reason) return Blocked(reason);
        var rule = campaign.Content.RuntimeRules.Crafts[craft.Rule].Value;
        CraftLogistics.TryEffectiveSpeedMaximum(rule, state!.Weapons, campaign.Content.RuntimeRules, out var speed);
        if (!CanAllocateWaypointIds(1)) return Blocked(WaypointIdReason);
        var id = campaign.NextId(WorldTargetReference.WaypointType);
        var waypoint = new WaypointSnapshot(id, position.Longitude, position.Latitude);
        _waypoints.Add(waypoint);
        var destination = WorldTargetReference.ForWaypoint(id, position);
        // ConfirmDestinationState::btnOkClick cancels auto-patrol only for crafts that can use it.
        owner.Crafts[index] = craft with
        {
            Logistics = Launch(state with { IsAutoPatrolling = state.IsAutoPatrolling && !rule.AutoPatrol },
                speed, destination),
        };
        return new CampaignCommandResult([new CraftDestinationChanged(owner.Id, command.CraftTypeId,
            craft.Id, destination)]);
    }

    private string? DispatchReason(CampaignState.BaseState owner, CampaignState.CraftState craft) =>
        LaunchReason(owner, craft) ?? ArmorReason(owner, craft) ?? ItemsReason(craft) ?? PilotsReason(owner, craft);

    /// <summary>InterceptState::lstCraftsLeftClick's allowStart plus the port's speed guard.</summary>
    private string? LaunchReason(CampaignState.BaseState owner, CampaignState.CraftState craft)
    {
        var state = craft.Logistics;
        if (!owner.IsPlaced) return WorldCommandReasons.BaseUnplaced;
        // InterceptState::lstCraftsLeftClick: a READY craft always starts. An airborne craft,
        // or any craft under craftLaunchAlways, starts only while it is not returning for
        // fuel or after completing its mission.
        if (state.Status != "STR_READY")
        {
            if (state.Status != "STR_OUT" && !campaign.Options.CraftLaunchAlways)
                return WorldCommandReasons.NotReady;
            if (IsReturningHome(state)) return ReturningReason;
        }
        var rule = campaign.Content.RuntimeRules.Crafts[craft.Rule].Value;
        return CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons, campaign.Content.RuntimeRules, out _)
            ? null : SpeedRangeReason;
    }

    // ConfirmDestinationState::btnOkClick checks armor, cargo, then pilots.
    private string? ArmorReason(CampaignState.BaseState owner, CampaignState.CraftState craft) =>
        campaign.HasAllowedArmorsOnboard(owner, craft) ? null : WorldCommandReasons.ArmorForbidden;

    private string? ItemsReason(CampaignState.CraftState craft) =>
        CraftLogistics.TooManyItemsOnboard(craft.Logistics, campaign.Content.RuntimeRules.Crafts[craft.Rule].Value,
            campaign.Content.RuntimeRules) ? WorldCommandReasons.TooManyItems : null;

    private string? PilotsReason(CampaignState.BaseState owner, CampaignState.CraftState craft) =>
        campaign.HasRequiredPilots(owner, craft) ? null : WorldCommandReasons.NoPilots;

    /// <summary>Craft::getLowFuel or getMissionComplete: the craft is already heading home.</summary>
    private static bool IsReturningHome(CraftLogisticsState state) => state.LowFuel || state.MissionComplete;

    private const string ReturningReason = WorldCommandReasons.Returning;

    private CampaignCommandResult Patrol(PatrolCraft command)
    {
        var (owner, index) = FindCraft(command.BaseId, command.CraftTypeId, command.CraftId);
        var craft = owner.Crafts[index];
        if (craft.Logistics is not { Status: "STR_OUT" } state)
            return Blocked(WorldCommandReasons.NotAirborne);
        if (IsReturningHome(state)) return Blocked(ReturningReason);
        var rule = campaign.Content.RuntimeRules.Crafts[craft.Rule].Value;
        if (!CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons,
                campaign.Content.RuntimeRules, out var speedMaximum))
            return Blocked(SpeedRangeReason);
        // Craft::setDestination(0) halves the maximum speed, which can legally be zero.
        var speed = speedMaximum / 2;
        owner.Crafts[index] = craft with
        {
            Logistics = state with
            {
                Destination = null,
                Speed = speed,
                SpeedRadian = WorldGeometry.RadianSpeed(speed),
                SpeedLongitude = 0,
                SpeedLatitude = 0,
                // GeoscapeCraftState::btnPatrolClick only touches auto-patrol when the rule allows it.
                IsAutoPatrolling = rule.AutoPatrol || state.IsAutoPatrolling,
                AutoPatrolLongitude = rule.AutoPatrol ? state.Longitude : state.AutoPatrolLongitude,
                AutoPatrolLatitude = rule.AutoPatrol ? state.Latitude : state.AutoPatrolLatitude,
            },
        };
        return new CampaignCommandResult([new CraftDestinationChanged(owner.Id, command.CraftTypeId,
            craft.Id, null)]);
    }

    private CampaignCommandResult TransferToBase(TransferCraftToBase command)
    {
        var (owner, index) = FindCraft(command.BaseId, command.CraftTypeId, command.CraftId);
        if (!campaign.BaseStates.Any(baseState => baseState.Id == command.DestinationBaseId))
            throw new ArgumentOutOfRangeException(nameof(command));
        var craft = owner.Crafts[index];
        var reason = campaign.TransferCraftToBase(command.BaseId, command.CraftTypeId, command.CraftId, command.DestinationBaseId,
            (baseState, state) => LaunchReason(baseState, state));
        if (reason is not null) return Blocked(reason);
        var destination = campaign.BaseStates.Single(baseState => baseState.Id == command.DestinationBaseId);
        return new CampaignCommandResult([new CraftDestinationChanged(destination.Id, command.CraftTypeId, craft.Id,
            destination.Crafts.Single(c => c.Id == craft.Id && c.Rule == craft.Rule).Logistics.Destination)]);
    }

    private CampaignCommandResult Recall(RecallCraft command)
    {
        var (owner, index) = FindCraft(command.BaseId, command.CraftTypeId, command.CraftId);
        var craft = owner.Crafts[index];
        var state = craft.Logistics;
        if (state is not { Status: "STR_OUT" }) return Blocked(WorldCommandReasons.NotAirborne);
        // GeoscapeCraftState hides its commands while the craft is already heading home.
        if (IsReturningHome(state)) return Blocked(ReturningReason);
        var rule = campaign.Content.RuntimeRules.Crafts[craft.Rule].Value;
        if (!CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons,
                campaign.Content.RuntimeRules, out var speed))
            return Blocked(SpeedRangeReason);
        var destination = BaseReference(owner);
        // GeoscapeCraftState::btnBaseClick cancels auto-patrol only for crafts that can use it.
        owner.Crafts[index] = craft with
        {
            Logistics = SetDestination(state with { IsAutoPatrolling = state.IsAutoPatrolling && !rule.AutoPatrol },
                speed, destination),
        };
        return new CampaignCommandResult([new CraftDestinationChanged(owner.Id, command.CraftTypeId,
            craft.Id, destination)]);
    }

    private (CampaignState.BaseState Owner, int Index) FindCraft(int baseId, string craftTypeId, int craftId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(craftTypeId);
        if (!campaign.BaseStates.Any(baseState => baseState.Id == baseId))
            throw new ArgumentOutOfRangeException(nameof(baseId));
        if (!TryFindCraft(baseId, craftTypeId, craftId, out var owner, out var index))
            throw new ArgumentOutOfRangeException(nameof(craftId));
        return (owner, index);
    }

    private bool TryFindCraft(int baseId, string craftTypeId, int craftId,
        out CampaignState.BaseState owner, out int index)
    {
        var bases = campaign.BaseStates;
        for (var baseIndex = 0; baseIndex < bases.Count; baseIndex++)
        {
            if (bases[baseIndex].Id != baseId) continue;
            owner = bases[baseIndex];
            for (index = 0; index < owner.Crafts.Count; index++)
            {
                var craft = owner.Crafts[index];
                if (craft.Id == craftId &&
                    campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule) == craftTypeId)
                    return true;
            }
        }
        owner = null!;
        index = -1;
        return false;
    }

    /// <summary>
    /// Why the craft pass cannot move a craft that flies, or null. Whatever it names the test of a five-second tick's events names
    /// too (<see cref="DueCraftEvent"/>), as no later check stops a tick on the campaign itself. A craft in its base needs none of it.
    /// </summary>
    private string? AirborneCraftReason(CraftLogisticsState state, RuntimeCraftRule rule, out int speedMaximum)
    {
        if (!CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons, campaign.Content.RuntimeRules, out speedMaximum))
            return SpeedRangeReason;
        return state.Fuel < 0 || state.Takeoff < 0 ? "Airborne craft fuel or takeoff state is out of range." : null;
    }

    /// <summary>
    /// Whether <c>Craft::think</c> moves the craft: it asks no status, so one that is not out and has a destination, as only a save can
    /// hold it, takes off and flies too. It keeps its status until it comes home.
    /// </summary>
    private static bool Flies(CraftLogisticsState state) => state.Status == "STR_OUT" || state.Destination is not null;

    private const string WaypointIdReason = WorldCommandReasons.WaypointIds;

    private bool CanAllocateWaypointIds(int count)
    {
        if (count == 0) return true;
        var first = campaign.PeekNextId(WorldTargetReference.WaypointType);
        var afterLast = (long)first + count;
        if (afterLast > int.MaxValue) return false;
        foreach (var waypoint in _waypoints)
            if (waypoint.Id >= first && waypoint.Id < afterLast) return false;
        return true;
    }

    /// <summary>
    /// Craft::isDestroyed as the craft pass applies it: GeoscapeState::time5Seconds removes a destroyed
    /// craft in any status. The port keeps its exception for incomplete rules with non-positive damageMax.
    /// </summary>
    private bool IsLostCraft(CraftLogisticsState state, RuntimeCraftRule rule)
    {
        // An undamaged craft is never lost (a positive limit is required); skip the weapon bonus lookup.
        if (state.Damage <= 0) return false;
        var damageMaximum = CraftLogistics.EffectiveDamageMaximum(state, rule, campaign.Content.RuntimeRules);
        return damageMaximum > 0 && state.Damage >= damageMaximum;
    }

    /// <summary>
    /// Craft::setDestination: one that is not out takes off for 60 five-second ticks, and none flies on where it is at half its speed.
    /// The status stays; the player's orders set it (<see cref="Launch"/>).
    /// </summary>
    internal static CraftLogisticsState SetDestination(CraftLogisticsState state, int speedMaximum, WorldTargetReference? destination)
    {
        var speed = destination is null ? speedMaximum / 2 : speedMaximum;
        return state with
        {
            Destination = destination,
            Takeoff = state.Status == "STR_OUT" ? state.Takeoff : CraftLogisticsState.TakeoffTicks,
            Speed = speed,
            SpeedRadian = WorldGeometry.RadianSpeed(speed),
            SpeedLongitude = 0,
            SpeedLatitude = 0,
        };
    }

    /// <summary>A craft sent out: its destination, or a patrol where it is, and the status (ConfirmDestinationState::btnOkClick).</summary>
    internal static CraftLogisticsState Launch(CraftLogisticsState state, int speedMaximum, WorldTargetReference? destination) =>
        SetDestination(state, speedMaximum, destination) with { Status = "STR_OUT" };

    private const string SpeedRangeReason = WorldCommandReasons.SpeedRange;

    private void MoveCrafts(CampaignState.TimeEffects effects)
    {
        // UFO movement runs at order 100; a terminal arrival returns from the reference
        // handler before craft movement at order 200. Cleanup follows at order 300.
        _returnedCraftTargets.Clear();
        if (_ufoArrivalEndedTick) return;
        var bases = campaign.BaseStates;
        for (var baseIndex = 0; baseIndex < bases.Count; baseIndex++)
        {
            var owner = bases[baseIndex];
            for (var index = 0; index < owner.Crafts.Count; index++)
            {
                var craft = owner.Crafts[index];
                var state = craft.Logistics;
                var rule = campaign.Content.RuntimeRules.Crafts[craft.Rule].Value;
                if (IsLostCraft(state, rule))
                {
                    LoseDestroyedCraft(owner, index--);
                    continue;
                }
                WorldTargetReference? arrival = null;
                if (Flies(state))
                {
                    if (AirborneCraftReason(state, rule, out _) is { } reason) throw new UnsupportedTickException(reason);
                    var destinationBefore = state.Destination;
                    state = RepairCraftPursuit(owner, craft, state, effects);
                    if (destinationBefore is not null) ReleaseInterceptionCraft(owner, craft, destinationBefore);
                    // Craft::think: takeoff, movement and the return-to-base checkup.
                    if (!_ufoIsAttackingThisTick)
                    {
                        state = CraftThink(craft, state, out arrival, out var returned);
                        if (returned) _returnedCraftTargets.Add((campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule), craft.Id));
                    }
                }
                // The reference recharges grounded craft too, after think/checkup and before the
                // arrival handling. A terminal UFO arrival skips this whole pass; a hunter-killer
                // attack skips the shields and arrivals of the craft after it.
                if (!_ufoIsAttackingThisTick)
                {
                    if (!CraftLogistics.TryEffectiveGeoscapeShields(rule, state.Weapons, campaign.Content.RuntimeRules,
                            out var capacity, out var recharge))
                        throw new UnsupportedTickException("Craft geoscape shield stats exceed the supported range.");
                    state = CraftServicing.RechargeGeoscapeShield(state, capacity, recharge, campaign.Random);
                }
                if (arrival is { } reached && !_ufoIsAttackingThisTick)
                {
                    if (reached.Kind == WorldTargetKind.Waypoint)
                    {
                        if (!CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons, campaign.Content.RuntimeRules, out var maximum))
                            throw new UnsupportedTickException(SpeedRangeReason);
                        state = SetDestination(state, maximum, null);
                        if (!state.IsAutoPatrolling)
                            effects.Notify(new CraftArrivedAtWaypoint(owner.Id,
                                campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule), craft.Id,
                                reached.Id));
                    }
                    else if (reached.Kind == WorldTargetKind.Ufo && TargetUfo(reached) is { Status: UfoStatus.Flying } flying)
                    {
                        if (!ReferenceEquals(state, craft.Logistics)) owner.Crafts[index] = craft with { Logistics = state };
                        ArriveAtFlyingUfo(owner, index, UfoIndex(flying.UniqueId));
                        continue;
                    }
                    else
                    {
                        state = ArriveAtWorldTarget(owner, craft, state, reached, effects);
                    }
                }
                if (!ReferenceEquals(state, craft.Logistics)) owner.Crafts[index] = craft with { Logistics = state };
            }
        }
        StopHuntingReturnedCrafts();
        // GeoscapeState::time5Seconds deletes waypoints without followers. Gather the
        // followers once so cleanup does not rescan every craft for every waypoint.
        if (_waypoints.Count == 0) return;
        _followedWaypointIds.Clear();
        for (var baseIndex = 0; baseIndex < bases.Count; baseIndex++)
        {
            var crafts = bases[baseIndex].Crafts;
            for (var craftIndex = 0; craftIndex < crafts.Count; craftIndex++)
                if (crafts[craftIndex].Logistics.Destination is { Kind: WorldTargetKind.Waypoint } destination)
                    _followedWaypointIds.Add(destination.Id);
        }
        for (var index = _waypoints.Count - 1; index >= 0; index--)
            if (!_followedWaypointIds.Contains(_waypoints[index].Id)) _waypoints.RemoveAt(index);
    }

    /// <summary>
    /// Craft::think: takes off or moves one step toward the destination; reaching the home base runs the
    /// checkup. A reached destination other than the base is returned for the caller's arrival handling.
    /// </summary>
    private CraftLogisticsState CraftThink(CampaignState.CraftState craft, CraftLogisticsState state,
        out WorldTargetReference? arrival, out bool returnedToBase)
    {
        arrival = null;
        returnedToBase = false;
        var takingOff = state.Takeoff > 0;
        if (takingOff)
            state = state with { Takeoff = state.Takeoff - 1 };
        if (state.Destination is not { } destination || !TryGetCraftDestinationPosition(destination, out var to)) return state;
        var from = new WorldPosition(state.Longitude, state.Latitude);
        if (!takingOff)
        {
            var moved = StepCraft(from, to, state.Speed, takeoff: 0, out var vector);
            state = state with
            {
                Longitude = moved.Longitude,
                Latitude = moved.Latitude,
                SpeedRadian = WorldGeometry.RadianSpeed(state.Speed),
                SpeedLongitude = vector.Longitude,
                SpeedLatitude = vector.Latitude,
            };
        }
        if (!WorldGeometry.ReachedDestination(new WorldPosition(state.Longitude, state.Latitude), to)) return state;
        if (destination.Kind == WorldTargetKind.Base)
        {
            returnedToBase = true;
            return CheckupOnReturn(state, craft, campaign.Content.RuntimeRules);
        }
        arrival = destination;
        return state;
    }

    /// <summary>A craft's place after its step to <paramref name="to"/>; one that still takes off stays where it is.</summary>
    private static WorldPosition StepCraft(WorldPosition from, WorldPosition to, int speed, int takeoff, out (double Longitude, double Latitude) vector)
    {
        vector = default;
        if (takeoff > 0) return from;
        var speedRadian = WorldGeometry.RadianSpeed(speed);
        vector = WorldGeometry.SpeedVector(from, to, speedRadian);
        return WorldGeometry.Move(from, to, speedRadian, vector);
    }

    private void StopHuntingReturnedCrafts()
    {
        if (_returnedCraftTargets.Count == 0) return;
        // Native stops each returned craft's hunters immediately after think.
        // UFO positions/speeds are unchanged by the reset; later craft flight
        // reads those fields only. Batch before UFO cleanup to scan each UFO once.
        for (var index = 0; index < _ufos.Count; index++)
        {
            var ufo = _ufos[index];
            if (ufo.Destination is not { Kind: WorldTargetKind.Craft } target ||
                !_returnedCraftTargets.Contains((target.TypeId, target.Id))) continue;
            // SavedGame::stopHuntingXcomCraft asks no state of the UFO, and reads the waypoint without a guard.
            if (ufo.OriginalWaypoint is not { IsNormalized: true }) throw new UnsupportedTickException(HuntStateReason);
            var restored = WorldHunting.Restore(ufo);
            var speed = WorldGeometry.RadianSpeed(restored.Speed);
            var vector = WorldGeometry.SpeedVector(restored.Place, restored.Destination!.Position, speed);
            _ufos[index] = restored with
            {
                SpeedRadian = speed,
                SpeedLongitude = vector.Longitude,
                SpeedLatitude = vector.Latitude,
            };
        }
    }

    private bool TryGetCraftDestinationPosition(WorldTargetReference destination, out WorldPosition position)
    {
        if (destination.Kind == WorldTargetKind.Base)
        {
            foreach (var owner in campaign.BaseStates)
                if (owner.Id == destination.Id)
                {
                    position = new(owner.Longitude, owner.Latitude);
                    return true;
                }
        }
        else if (destination.Kind == WorldTargetKind.Waypoint)
        {
            foreach (var waypoint in _waypoints)
                if (waypoint.Id == destination.Id)
                {
                    position = waypoint.Position;
                    return true;
                }
        }
        else if (destination.Kind == WorldTargetKind.Ufo && TargetUfo(destination) is { } ufo)
        {
            // Craft::reachedDestination compares a UFO's own numbers, also those off the globe, which no craft has.
            position = ufo.Place;
            return true;
        }
        else if (destination.Kind == WorldTargetKind.Craft && TargetCraft(destination)?.Logistics is { } craft)
        {
            position = new(craft.Longitude, craft.Latitude);
            return true;
        }
        else if (destination.Kind is WorldTargetKind.MissionSite or WorldTargetKind.AlienBase &&
            Resolve(destination) is { } site)
        {
            position = site.Position;
            return true;
        }
        position = default;
        return false;
    }

    private static CraftLogisticsState CheckupOnReturn(CraftLogisticsState state, CampaignState.CraftState craft,
        RuntimeRuleCatalog rules)
    {
        var arrived = CraftLogistics.Arrive(state, rules.Crafts[craft.Rule].Value, rules,
            state.Longitude, state.Latitude);
        return arrived with
        {
            Destination = null,
            LowFuel = false,
            MissionComplete = false,
            Takeoff = 0,
            InterceptionOrder = 0,
            Speed = 0,
            SpeedRadian = 0,
            SpeedLongitude = 0,
            SpeedLatitude = 0,
        };
    }

    private void ConsumeCraftFuel(CampaignState.TimeEffects effects)
    {
        var bases = campaign.BaseStates;
        for (var baseIndex = 0; baseIndex < bases.Count; baseIndex++)
        {
            var owner = bases[baseIndex];
            for (var index = 0; index < owner.Crafts.Count; index++)
            {
                var craft = owner.Crafts[index];
                if (craft.Logistics is not { Status: "STR_OUT" } state) continue;
                state = AdvanceCraftFuel(owner, craft, state, out var refund);
                if (refund != 0)
                    campaign.CraftFuelStock.Refund(owner.Id, campaign.Content.RuntimeRules.Crafts[craft.Rule].Value.RefuelItem!.Value, refund);
                if (!craft.Logistics.LowFuel && state.LowFuel && !state.IsAutoPatrolling)
                    effects.Notify(new CraftLowFuel(owner.Id,
                        campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule), craft.Id));
                if (!ReferenceEquals(state, craft.Logistics)) owner.Crafts[index] = craft with { Logistics = state };
                DiscoverAlienBasesFromCraft(craft.Rule, state);
            }
        }
    }

    private CraftLogisticsState AdvanceCraftFuel(CampaignState.BaseState owner, CampaignState.CraftState craft,
        CraftLogisticsState state, out int fuelItemChange)
    {
        fuelItemChange = 0;
        var rule = campaign.Content.RuntimeRules.Crafts[craft.Rule].Value;
        if (!CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons,
                campaign.Content.RuntimeRules, out var speedMaximum))
            throw new UnsupportedTickException(SpeedRangeReason);
        var escortSpeed = 0;
        if (state.Destination is { Kind: WorldTargetKind.Craft } escort)
        {
            if (TargetCraft(escort)?.Logistics is { } leader && WorldGeometry.Distance(new(state.Longitude, state.Latitude),
                    new(leader.Longitude, leader.Latitude)) < WorldGeometry.Nautical(campaign.Content.RuntimeRules.Campaign.EscortRange))
                escortSpeed = leader.Speed;
        }
        // Native free patrol returns before setFuel; a zero burn with a
        // destination still caps an overfilled tank and refunds item fuel.
        if (state.Destination is not null || !rule.PatrolWithoutFuel)
        {
            var consumption = WorldFlight.FuelConsumption(rule.RefuelItem is not null, speedMaximum, state.Speed, escortSpeed);
            var result = CraftLogistics.SetFuel(state, rule, campaign.Content.RuntimeRules, checked(state.Fuel - consumption));
            state = result.State;
            fuelItemChange = result.FuelItemChange;
        }
        // Craft::getFuelLimit divides by zero here, so its C++ result is undefined.
        // Keep the craft stationary and recallable instead of inventing a low-fuel return.
        if (speedMaximum > 0 && !state.LowFuel && state.Fuel <= WorldFlight.FuelLimit(
                rule.RefuelItem is not null, speedMaximum,
                WorldGeometry.Distance(new(state.Longitude, state.Latitude), new(owner.Longitude, owner.Latitude))))
            state = SetDestination(state with { LowFuel = true }, speedMaximum, BaseReference(owner));
        return state;
    }

    internal static WorldTargetReference BaseReference(CampaignState.BaseState owner) =>
        new(WorldTargetKind.Base, WorldTargetReference.BaseType, owner.Id, owner.Longitude, owner.Latitude);

    private void RelaunchAutoPatrol(CampaignState.TimeEffects effects)
    {
        foreach (var (baseId, craftTypeId, craftId) in effects.AutoPatrolCandidates)
        {
            if (!TryFindCraft(baseId, craftTypeId, craftId, out var owner, out var index)) continue;
            var craft = owner.Crafts[index];
            if (craft.Logistics is not { Status: "STR_READY", IsAutoPatrolling: true } state) continue;
            var rule = campaign.Content.RuntimeRules.Crafts[craft.Rule].Value;
            if (!CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons,
                    campaign.Content.RuntimeRules, out var speed))
                throw new UnsupportedTickException(SpeedRangeReason);
            if (!CanAllocateWaypointIds(1))
                throw new UnsupportedTickException(WaypointIdReason);
            var waypointId = campaign.NextId(WorldTargetReference.WaypointType);
            // Waypoint::setLongitude and setLatitude put a saved point that is off the globe on it.
            var position = WorldPosition.Fold(state.AutoPatrolLongitude, state.AutoPatrolLatitude);
            _waypoints.Add(new WaypointSnapshot(waypointId, position.Longitude, position.Latitude));
            owner.Crafts[index] = craft with
            {
                Logistics = Launch(state, speed, WorldTargetReference.ForWaypoint(waypointId, position)),
            };
        }
        effects.AutoPatrolCandidates.Clear();
    }

    private static CampaignCommandResult Blocked(string reason) =>
        new([CampaignActionBlocked.From(WorldCommandReasons.For(reason))]);
}
