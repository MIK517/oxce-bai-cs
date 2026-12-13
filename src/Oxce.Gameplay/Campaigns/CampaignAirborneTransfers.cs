using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// <c>canTransferCraftsWhileAirborne</c>: a craft in the air changes base at once, with its crew, instead of
/// travelling as a transfer. Reference: <c>TransferItemsState</c> (the row's fuel rule <c>:171</c>, no cost
/// <c>:974</c>, <c>:1059</c>, <c>completeTransfer</c> <c>:554-640</c>) and <c>ConfirmDestinationState</c>
/// (<c>:69</c>, <c>btnTransferClick</c> <c>:425-493</c>). ADR 0045 records the one refusal the port adds, the undefined fuel limit of a craft with no positive maximum speed.
/// </summary>
public sealed partial class CampaignState
{
    private static bool IsAirborne(CraftState craft) => craft.Logistics is { Status: "STR_OUT" };

    /// <summary>The fuel the craft needs to reach a base from where it is (<c>Craft::getFuelLimit(Base*)</c>).</summary>
    private int FuelLimitTo(CraftState craft, BaseState destination)
    {
        var state = craft.Logistics!;
        var rule = _content.RuntimeRules.Crafts[craft.Rule].Value;
        if (!CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons, _content.RuntimeRules, out var speed))
            throw new InvalidDataException(WorldCommandReasons.SpeedRange);
        if (speed <= 0) throw new InvalidDataException(WorldCommandReasons.FuelLimitUndefined);
        return WorldFlight.FuelLimit(rule.RefuelItem is not null, speed,
            WorldGeometry.Distance(new(state.Longitude, state.Latitude), new(destination.Longitude, destination.Latitude)));
    }

    /// <summary>
    /// Why an airborne craft cannot be listed for a transfer to <paramref name="destination"/>: the option is off, its fuel limit is undefined
    /// (ADR 0045) or its speed range cannot be computed, or it lacks the fuel to reach the base (the screen does not list it). A craft in an
    /// interception may change base: its window follows it.
    /// </summary>
    internal string? AirborneTransferReason(BaseState destination, CraftState craft)
    {
        if (!Options.CanTransferCraftsWhileAirborne) return WorldCommandReasons.AirborneTransferOff;
        return FuelReason(destination, craft);
    }

    private string? FuelReason(BaseState destination, CraftState craft)
    {
        try { return craft.Logistics!.Fuel < FuelLimitTo(craft, destination) ? WorldCommandReasons.FuelToBase : null; }
        catch (InvalidDataException e) when (e.Message is WorldCommandReasons.FuelLimitUndefined or WorldCommandReasons.SpeedRange) { return e.Message; }
    }

    /// <summary>
    /// The hangar, quarters and stores checks of a craft changing base. The transfer screen (<paramref name="transferScreen"/>,
    /// <c>TransferItemsState::increaseByValue</c> <c>:927-935</c>) skips the quarters check for a crewless craft and the stores
    /// check for a craft that stores nothing; <c>btnTransferClick</c> <c>:430-441</c> has no such guards.
    /// </summary>
    internal string? CraftBaseCapacityReason(BaseState origin, BaseState destination, CraftState craft, bool transferScreen)
    {
        var rule = _content.RuntimeRules.Crafts[craft.Rule].Value;
        if (UsedHangars(destination, rule.HangarType) >= AvailableHangars(destination, rule.HangarType)) return WorldCommandReasons.NoDestinationHangar;
        // Craft::getNumTotalSoldiers: 0 for a craft rule that carries no units, whatever the soldiers' assignment says.
        var crew = rule.EffectiveMaximumUnits == 0 ? 0 : Crew(origin, _content.RuntimeRules.Crafts.GetExternalId(craft.Rule), craft.Id).Count();
        if ((!transferScreen || crew > 0) && crew > AvailableQuarters(destination) - UsedQuarters(destination))
            return WorldCommandReasons.NoCrewQuarters;
        if (Options.StorageLimitsEnforced && craft.Logistics is { } state)
        {
            var size = CraftLogistics.StoredSize(state, _content.RuntimeRules);
            if ((!transferScreen || size > 0) && StrategicLogisticsMath.StoresOverfull(AvailableStores(destination), UsedStores(destination), size))
                return WorldCommandReasons.NoCraftStorage;
        }
        return null;
    }

    /// <summary>
    /// The craft and its crew join <paramref name="destination"/> (a soldier leaves training and psi training as in a transfer, and keeps the craft).
    /// <paramref name="sendHome"/> is the destination screen's: the craft always heads for the new base. Otherwise (the transfer screen)
    /// it does only when its fuel is at the limit or it was already heading home.
    /// </summary>
    internal void MoveCraftToBase(BaseState origin, BaseState destination, CraftState craft, bool sendHome)
    {
        var rules = _content.RuntimeRules;
        var type = rules.Crafts.GetExternalId(craft.Rule);
        var state = craft.Logistics!;
        var rule = rules.Crafts[craft.Rule].Value;
        // Everything that can throw comes before the first change.
        if (!CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons, rules, out var speed))
            throw new InvalidDataException("Craft speed range was checked before the craft changed base.");
        var returning = state.Destination is { Kind: WorldTargetKind.Base } home && home.Id == origin.Id;
        var lowFuel = state.Fuel <= FuelLimitTo(craft, destination);
        foreach (var member in Crew(origin, type, craft.Id).ToList())
        {
            origin.Soldiers.Remove(member);
            destination.Soldiers.Add(member with { Personal = LeaveTraining(member.Personal!) });
        }
        origin.Crafts.Remove(craft);
        _handlers.Operation<ICampaignCraftRebase>().Rebased(type, craft.Id, origin.Id, destination.Id);
        var target = CampaignWorld.BaseReference(destination);
        if (sendHome)
            state = CampaignWorld.SetDestination(lowFuel ? state with { LowFuel = true } : state, speed, target);
        else if (lowFuel)
            state = CampaignWorld.SetDestination(state with { LowFuel = true }, speed, target);
        else if (returning)
            state = CampaignWorld.SetDestination(state with { LowFuel = false }, speed, target);
        destination.Crafts.Add(craft with { Logistics = state });
    }

    private static SoldierPersonalState LeaveTraining(SoldierPersonalState personal) => personal with
    {
        PsiTraining = false,
        Training = false,
        ReturnToTrainingWhenHealed = personal.Training || personal.ReturnToTrainingWhenHealed,
    };

    /// <summary>
    /// ConfirmDestinationState's Transfer button for a single craft sent to another base: null when the craft changed base,
    /// otherwise the reason. The button needs the option, another base and the pilots; the checks are the screen's own four.
    /// </summary>
    internal string? TransferCraftToBase(int baseId, string craftTypeId, int craftId, int destinationId, Func<BaseState, CraftState, string?> launchReason)
    {
        if (!Options.CanTransferCraftsWhileAirborne) return WorldCommandReasons.AirborneTransferOff;
        var origin = FindBase(baseId);
        var destination = FindBase(destinationId);
        var craft = origin.Crafts.Single(c => c.Id == craftId && _content.RuntimeRules.Crafts.GetExternalId(c.Rule) == craftTypeId);
        if (origin == destination) return WorldCommandReasons.SameBase;
        if (!destination.IsPlaced) return WorldCommandReasons.BaseUnplacedLogistics;
        if (launchReason(origin, craft) is { } launch) return launch;
        if (!HasRequiredPilots(origin, craft)) return WorldCommandReasons.NoPilots;
        if (CraftBaseCapacityReason(origin, destination, craft, transferScreen: false) is { } capacity) return capacity;
        if (FuelReason(destination, craft) is { } fuel) return fuel;
        MoveCraftToBase(origin, destination, craft, sendHome: true);
        return null;
    }
}
