using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>GeoscapeState::time5Seconds craft pursuit and target-loss handling.</summary>
internal sealed partial class CampaignWorld
{

    private CampaignCommandResult DispatchTarget(DispatchCraftToTarget command)
    {
        ArgumentNullException.ThrowIfNull(command.Target);
        var (owner, index) = FindCraft(command.BaseId, command.CraftTypeId, command.CraftId);
        var craft = owner.Crafts[index];
        if (DispatchReason(owner, craft) is { } reason) return Blocked(reason);
        var target = command.Target;
        if (DestinationReason(target, out var resolved) is { } destinationReason) return Blocked(destinationReason);
        if (target.Kind == WorldTargetKind.Craft && target.Id == craft.Id && target.TypeId == command.CraftTypeId)
            return Blocked(WorldCommandReasons.TargetSelf);
        if (target.Kind == WorldTargetKind.Base && target.Id != owner.Id)
            return Blocked(WorldCommandReasons.ForeignBase);
        var state = craft.Logistics;
        var rule = campaign.Content.RuntimeRules.Crafts[craft.Rule].Value;
        CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons, campaign.Content.RuntimeRules, out var speed);
        owner.Crafts[index] = craft with
        {
            Logistics = SetDestination(state with { IsAutoPatrolling = state.IsAutoPatrolling && !rule.AutoPatrol },
                speed, resolved),
        };
        return new([new CraftDestinationChanged(owner.Id, command.CraftTypeId, craft.Id, resolved)]);
    }

    /// <summary>Resolves a visible destination to the reference a craft stores.</summary>
    private string? DestinationReason(WorldTargetReference target, out WorldTargetReference resolved)
    {
        resolved = target;
        if (!Enum.IsDefined(target.Kind)) return WorldCommandReasons.TargetKind;
        if (target.Kind == WorldTargetKind.Ufo && target.UniqueId <= 0)
            return WorldCommandReasons.UfoIdentity;
        if (Resolve(target) is not { } found || !IsVisibleTarget(found))
            return WorldCommandReasons.TargetGone;
        resolved = found.Kind switch
        {
            WorldTargetKind.Ufo => found with { TypeId = WorldTargetReference.UfoType, Id = TargetUfo(found)!.Id },
            WorldTargetKind.Base => found with { TypeId = WorldTargetReference.BaseType },
            WorldTargetKind.Waypoint => found with { TypeId = WorldTargetReference.WaypointType },
            _ => found,
        };
        return null;
    }

    private UfoSnapshot? TargetUfo(WorldTargetReference reference)
    {
        foreach (var ufo in _ufos)
            if (reference.UniqueId > 0 ? ufo.UniqueId == reference.UniqueId : ufo.Id == reference.Id) return ufo;
        return null;
    }

    private CampaignState.CraftState? TargetCraft(WorldTargetReference reference)
    {
        foreach (var owner in campaign.BaseStates)
            foreach (var craft in owner.Crafts)
                if (craft.Id == reference.Id && campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule) == reference.TypeId)
                    return craft;
        return null;
    }

    private AlienBaseSnapshot? TargetAlienBase(WorldTargetReference reference)
    {
        foreach (var alienBase in _alienBases)
            if (FollowsAlienBase(reference, alienBase)) return alienBase;
        return null;
    }

    private bool IsVisibleTarget(WorldTargetReference reference) => reference.Kind switch
    {
        WorldTargetKind.Ufo => TargetUfo(reference) is { Detected: true, Status: not (UfoStatus.Destroyed or UfoStatus.IgnoreMe) },
        WorldTargetKind.Craft => TargetCraft(reference)?.Logistics is { Status: "STR_OUT" },
        WorldTargetKind.Base => campaign.BaseStates.Any(owner => owner.Id == reference.Id && owner.IsPlaced),
        WorldTargetKind.MissionSite => _sites.Any(site => site.Id == reference.Id && site.Detected &&
            MarkerName(site.DeploymentId) == reference.TypeId),
        WorldTargetKind.AlienBase => _alienBases.Any(alienBase => alienBase.Id == reference.Id && alienBase.Discovered &&
            MarkerName(alienBase.DeploymentId) == reference.TypeId),
        WorldTargetKind.Waypoint => true, // Resolve already checked existence.
        _ => false,
    };

    private bool CanLand(CampaignState.BaseState owner, CampaignState.CraftState craft, CraftLogisticsState state)
    {
        if (!campaign.Content.RuntimeRules.Crafts[craft.Rule].Value.AllowLanding ||
            campaign.Options.SuppressLandingWithoutEquipment && state.Items.Count == 0) return false;
        if (state.Vehicles.Count != 0) return true;
        var type = campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule);
        return owner.Soldiers.Any(soldier => soldier.Personal is { } personal &&
            personal.CraftType == type && personal.CraftId == craft.Id);
    }

    // Arrivals need no refusal since branch 5 S4-S6: a flying UFO opens an interception and a landing
    // target queues a confirmation. Only a craft told to escort itself is refused.
    private string? CraftArrivalReason(CampaignState.CraftState craft, CraftLogisticsState state) =>
        state.Destination is { Kind: WorldTargetKind.Craft } escort && escort.Id == craft.Id &&
        escort.TypeId == campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule) ? WorldCommandReasons.TargetSelf : null;

    /// <summary>
    /// Whether a craft has to give its destination up: it is gone, or is a UFO out of sight. It then returns to its base or
    /// patrols where it is (<see cref="RepairCraftPursuit"/>).
    /// </summary>
    private bool LosesPursuit(WorldTargetReference target, out UfoSnapshot? ufo, out WorldPosition position, out bool exists, out bool returnHome)
    {
        exists = TryGetCraftDestinationPosition(target, out position);
        ufo = target.Kind == WorldTargetKind.Ufo ? TargetUfo(target) : null;
        returnHome = ufo?.Status is UfoStatus.Destroyed or UfoStatus.IgnoreMe ||
            ufo is { Detected: false, Status: UfoStatus.Landed, TrajectoryId: RuntimeUfoTrajectoryRule.RetaliationAssaultRun } ||
            !exists && target.Kind != WorldTargetKind.Waypoint;
        return !exists || target.Kind == WorldTargetKind.Ufo &&
            (ufo is null || !ufo.Detected || ufo.Status is UfoStatus.Destroyed or UfoStatus.IgnoreMe);
    }

    private CraftLogisticsState RepairCraftPursuit(CampaignState.BaseState owner, CampaignState.CraftState craft,
        CraftLogisticsState state, CampaignState.TimeEffects effects)
    {
        if (state.Destination is not { } target ||
            !LosesPursuit(target, out var ufo, out var targetPosition, out var exists, out var returnHome)) return state;
        CraftLogistics.TryEffectiveSpeedMaximum(campaign.Content.RuntimeRules.Crafts[craft.Rule].Value,
            state.Weapons, campaign.Content.RuntimeRules, out var maximum);
        var offersLastPosition = ufo is { Detected: false } && !(ufo.TrajectoryId == RuntimeUfoTrajectoryRule.RetaliationAssaultRun &&
            ufo.Status is UfoStatus.Landed or UfoStatus.Destroyed);
        effects.Notify(new CraftTargetLost(owner.Id, campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule),
            craft.Id, exists ? target with { Longitude = targetPosition.Longitude, Latitude = targetPosition.Latitude } : target, returnHome)
        {
            OffersLastPosition = offersLastPosition,
        });
        if (returnHome) return SetDestination(state, maximum, BaseReference(owner));
        return state with
        {
            Destination = null,
            Speed = maximum / 2,
            SpeedRadian = WorldGeometry.RadianSpeed(maximum / 2),
            SpeedLongitude = 0,
            SpeedLatitude = 0
        };
    }

    /// <summary>
    /// The craft pass reaching a UFO that is not flying, a mission site, an alien base or a craft. A craft
    /// that may land queues a landing confirmation; otherwise it returns home where the reference does.
    /// </summary>
    private CraftLogisticsState ArriveAtWorldTarget(CampaignState.BaseState owner, CampaignState.CraftState craft,
        CraftLogisticsState state, WorldTargetReference destination, CampaignState.TimeEffects effects)
    {
        var returnHome = false;
        switch (destination.Kind)
        {
            case WorldTargetKind.Craft:
                returnHome = TargetCraft(destination)?.Logistics.Status != "STR_OUT";
                break;
            case WorldTargetKind.Ufo when TargetUfo(destination) is { Status: UfoStatus.Landed or UfoStatus.Crashed or UfoStatus.Destroyed } ufo:
                if (CanLand(owner, craft, state))
                {
                    if (!CraftInDogfight(owner.Id, campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule), craft.Id))
                        QueueLanding(owner, craft, destination, ufo.Position, -1, effects);
                }
                else returnHome = ufo.Status != UfoStatus.Landed;
                break;
            case WorldTargetKind.MissionSite when _sites.Find(site => site.Id == destination.Id &&
                MarkerName(site.DeploymentId) == destination.TypeId) is { } site:
                if (CanLand(owner, craft, state)) QueueLanding(owner, craft, destination, site.Position, site.Texture, effects);
                else returnHome = true;
                break;
            case WorldTargetKind.AlienBase when TargetAlienBase(destination) is { Discovered: true } alienBase:
                if (CanLand(owner, craft, state)) QueueLanding(owner, craft, destination, alienBase.Position, -1, effects);
                else returnHome = true;
                break;
        }
        if (!returnHome) return state;
        CraftLogistics.TryEffectiveSpeedMaximum(campaign.Content.RuntimeRules.Crafts[craft.Rule].Value,
            state.Weapons, campaign.Content.RuntimeRules, out var maximum);
        return SetDestination(state, maximum, BaseReference(owner));
    }
}
