using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>What is due in a five-second tick that needs more than movement (ADR 0058, "A five-second tick is promoted by a test of its events").</summary>
internal enum FiveSecondEvent
{
    /// <summary>Movement alone: the tick can run on the campaign itself.</summary>
    None,
    UfoWithoutDestination,
    /// <summary>A hunt begins, or its numbers are out of range.</summary>
    Hunt,
    /// <summary>A flying UFO's shield is out of range.</summary>
    UfoNumbers,
    UfoArrival,
    HunterAttack,
    UfoLift,
    /// <summary>The timer or the altitude of a UFO on the ground is not one that it can have.</summary>
    LandedUfoState,
    /// <summary>A crashed UFO's time is over, or a destroyed one is removed.</summary>
    UfoEnd,
    CraftLoss,
    /// <summary>A craft's shield, or in flight its speed, fuel or takeoff, is out of range.</summary>
    CraftNumbers,
    /// <summary>A craft comes home that a UFO without a waypoint to go back to has as its target.</summary>
    HuntedCraftReturn,
    Interception,
}

/// <summary>The test of a five-second tick's events, on the state the tick starts from.</summary>
internal interface IFiveSecondEvents
{
    /// <summary>
    /// The first event due in the tick, in the handlers' order, or <see cref="FiveSecondEvent.None"/>. Whatever is doubtful counts as
    /// due; how it ends is not asked. It changes and draws nothing.
    /// </summary>
    FiveSecondEvent DueEvent(CampaignTimeSpeed speed);
}

/// <summary>
/// The test follows <c>GeoscapeState::time5Seconds</c> pass by pass, on the state that each handler will see: a UFO is read as
/// <see cref="ProjectHunting"/> leaves it, a craft's destination as <see cref="LosesPursuit"/> leaves it, and a UFO that a craft reaches where the
/// UFO's own step puts it. No event of an earlier actor has to be followed, as the first one already promotes the tick. No
/// clause may hold for a state that lasts, or every tick would be promoted for as long as it does; ADR 0058 names the states left out.
/// </summary>
internal sealed partial class CampaignWorld : IFiveSecondEvents
{
    // The test's own buffers, empty between its calls: the UFOs as the retargeting leaves them, and where their steps put the first of them.
    private readonly List<UfoSnapshot> _eventUfos = [];
    private readonly List<WorldPosition> _eventUfoPositions = [];

    FiveSecondEvent IFiveSecondEvents.DueEvent(CampaignTimeSpeed speed)
    {
        try
        {
            if (DueRetargeting(speed) is var hunt and not FiveSecondEvent.None) return hunt;
            // A lost campaign moves nothing any more (MoveUfos).
            if (campaign.Ending == 2 || LosesLastBase) return FiveSecondEvent.None;
            foreach (var ufo in _eventUfos)
                if (DueUfoEvent(ufo) is var due and not FiveSecondEvent.None) return due;
            foreach (var owner in campaign.BaseStates)
                foreach (var craft in owner.Crafts)
                    if (DueCraftEvent(owner, craft) is var due and not FiveSecondEvent.None) return due;
            return FiveSecondEvent.None;
        }
        finally
        {
            _eventUfos.Clear();
            _eventUfoPositions.Clear();
            // ProjectHunting fills these. RetargetUfos clears its own use of them, but on a promoted tick it runs on the shadow.
            _huntingFacts.Clear();
            _huntingCandidates.Clear();
        }
    }

    // RetargetUfos. The missing destination comes first, as the start of an escort reads it.
    private FiveSecondEvent DueRetargeting(CampaignTimeSpeed speed)
    {
        var due = WorldHunting.RetargetDue(CampaignTimeTrigger.FiveSeconds, speed, campaign.Content.RuntimeRules.Campaign.HunterKillerFastRetarget);
        foreach (var ufo in _ufos)
        {
            var projected = ufo;
            if (ufo.Status == UfoStatus.Flying)
            {
                if (ufo.Destination is null) return FiveSecondEvent.UfoWithoutDestination;
                if (Retargets(ufo) && (ProjectHunting(ufo, due, out projected, out var alert) is not null || alert))
                    return FiveSecondEvent.Hunt;
            }
            _eventUfos.Add(projected);
        }
        return FiveSecondEvent.None;
    }

    // MoveUfos and RemoveDestroyedUfos.
    private FiveSecondEvent DueUfoEvent(UfoSnapshot ufo)
    {
        switch (ufo.Status)
        {
            case UfoStatus.Landed:
                if (ufo.SecondsRemaining == 5) return FiveSecondEvent.UfoLift;
                return HasInvalidLanding(ufo) ? FiveSecondEvent.LandedUfoState : FiveSecondEvent.None;
            case UfoStatus.Crashed when WorldCrashedUfo.FiveSeconds(ufo).Status == UfoStatus.Destroyed:
            case UfoStatus.Destroyed:
                return FiveSecondEvent.UfoEnd;
            case UfoStatus.Flying:
                break;
            default:
                return FiveSecondEvent.None;
        }
        if (!TryUfoShields(ufo, out _, out _)) return FiveSecondEvent.UfoNumbers;
        // An escort's arrival at its leader changes nothing.
        if (ufo.Escorting && !ufo.Hunting) return FiveSecondEvent.None;
        // Crafts move after the UFOs, so a hunted craft is still where it was.
        var (place, to, step) = (ufo.Place, UfoTargetPosition(ufo, _ufos.Count), WorldGeometry.RadianSpeed(ufo.Speed));
        var distance = WorldGeometry.Distance(place, to);
        // The step itself matters only where it may end the flight: within it, or for a speed below 0, which never closes a distance.
        if (step >= 0 && distance > step) return FiveSecondEvent.None;
        var moved = WorldGeometry.MoveRaw(place, to, step, WorldGeometry.SpeedVector(place, to, step), distance);
        if (!WorldGeometry.Arrives(moved, to, step, distance)) return FiveSecondEvent.None;
        if (!ufo.Hunting) return FiveSecondEvent.UfoArrival;
        return TryFindAttackedCraft(ufo, out _, out _) && !HunterAttackIsOpen ? FiveSecondEvent.HunterAttack : FiveSecondEvent.None;
    }

    // MoveCrafts, by RepairCraftPursuit, CraftThink and the arrival handling. The arrival itself is no event: a craft that waits over a
    // landed UFO, escorts another or fights in a minimized window arrives in every tick.
    private FiveSecondEvent DueCraftEvent(CampaignState.BaseState owner, CampaignState.CraftState craft)
    {
        var rules = campaign.Content.RuntimeRules;
        var rule = rules.Crafts[craft.Rule].Value;
        var state = craft.Logistics;
        if (IsLostCraft(state, rule)) return FiveSecondEvent.CraftLoss;
        if (!CraftLogistics.TryEffectiveGeoscapeShields(rule, state.Weapons, rules, out _, out _)) return FiveSecondEvent.CraftNumbers;
        if (!Flies(state)) return FiveSecondEvent.None;
        var from = new WorldPosition(state.Longitude, state.Latitude);
        if (AirborneCraftReason(state, rule, out var maximum) is not null) return FiveSecondEvent.CraftNumbers;
        if (state.Destination is not { } destination) return FiveSecondEvent.None;
        var speed = state.Speed;
        if (LosesPursuit(destination, out var target, out var to, out _, out var returnHome))
        {
            if (!returnHome) return FiveSecondEvent.None;
            (destination, to, speed) = (BaseReference(owner), new(owner.Longitude, owner.Latitude), maximum);
        }
        if (destination.Kind == WorldTargetKind.Base)
            return WorldGeometry.ReachedDestination(StepCraft(from, to, speed, state.Takeoff, out _), to) &&
                HasHunterWithoutWaypoint(rules.Crafts.GetExternalId(craft.Rule), craft.Id)
                ? FiveSecondEvent.HuntedCraftReturn : FiveSecondEvent.None;
        if (target is not { Status: UfoStatus.Flying }) return FiveSecondEvent.None;
        var index = UfoIndex(target.UniqueId);
        to = UfoPositionAfterStep(index);
        return WorldGeometry.ReachedDestination(StepCraft(from, to, speed, state.Takeoff, out _), to) &&
            OpensInterception(owner, craft, _eventUfos[index]) ? FiveSecondEvent.Interception : FiveSecondEvent.None;
    }

    // The reference stops the hunters of a craft that came home, whatever their state (SavedGame::stopHuntingXcomCraft).
    private bool HasHunterWithoutWaypoint(string craftTypeId, int craftId)
    {
        foreach (var ufo in _eventUfos)
            if (FollowsCraft(ufo.Destination, craftTypeId, craftId) && ufo.OriginalWaypoint is not { IsNormalized: true }) return true;
        return false;
    }

    /// <summary>Where the UFO's destination is when MoveUfos moves the UFO at <paramref name="index"/>: the UFOs before it have made their step.</summary>
    private WorldPosition UfoTargetPosition(UfoSnapshot ufo, int index)
    {
        var destination = ufo.Destination!;
        if (!ufo.Hunting && !ufo.Escorting) return destination.Position;
        if (destination.Kind == WorldTargetKind.Ufo && TargetUfo(destination) is { } leader)
            return UfoIndex(leader.UniqueId) is var ahead && ahead < index ? EarlierUfoPosition(ahead) : leader.Place;
        if (destination.Kind == WorldTargetKind.Craft && TargetCraft(destination) is { } craft)
            return new(craft.Logistics.Longitude, craft.Logistics.Latitude);
        return destination.Position;
    }

    // Off the globe in the reference's numbers, as the step of an escort that follows this one starts from them.
    private WorldPosition UfoPositionAfterStep(int index)
    {
        var ufo = _eventUfos[index];
        if (ufo.Status != UfoStatus.Flying) return ufo.Place;
        var (place, to, step) = (ufo.Place, UfoTargetPosition(ufo, index), WorldGeometry.RadianSpeed(ufo.Speed));
        return WorldGeometry.MoveRaw(place, to, step, WorldGeometry.SpeedVector(place, to, step), WorldGeometry.Distance(place, to));
    }

    // In list order, so that a chain of escorts of any length needs no recursion of its length.
    private WorldPosition EarlierUfoPosition(int index)
    {
        while (_eventUfoPositions.Count <= index) _eventUfoPositions.Add(UfoPositionAfterStep(_eventUfoPositions.Count));
        return _eventUfoPositions[index];
    }
}
