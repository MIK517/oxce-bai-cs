namespace Oxce.Gameplay.Campaigns.World;

/// <summary>A hunter-killer chose another craft to hunt; the window tells of it.</summary>
public sealed record UfoStartedHunting(int UniqueId, string CraftTypeId, int CraftId) : ICampaignEvent
{
    /// <summary>The sound of <c>GEO.CAT</c> of it (<c>huntAlertSound</c>), or -1. The reference plays it at once, not when the window opens.</summary>
    public int Sound { get; init; } = -1;
}

/// <summary>The same for a craft that pursues this UFO itself, of which no window tells (<c>oxceGeoSuppressRedundantHKAlert</c>): only the sound is left, and there is no event without one.</summary>
/// <param name="Sound">The sound of <c>GEO.CAT</c>.</param>
public sealed record UfoHuntHeard(int Sound) : IPassingCampaignEvent;

internal sealed partial class CampaignWorld
{
    private const string HuntStateReason = "UFO hunting or escort state requires a valid original waypoint.";
    // Execution has its own buffer: daily/hourly handlers may change the craft population
    // and state after preflight. Each hunter replaces the contents before selection.
    private readonly List<WorldHuntCraft> _huntingCandidates = [];

    private void RegisterHunting(CampaignCapabilityRegistry registry)
    {
        // The retargeting input forecast leaves what it cannot bound to a shadow run (S14).
        registry.Restriction(CampaignPreflightOrder.WorldSimulation + 2, "UFO retargeting inputs",
            (_, _, _) => _pass.RetargetingInputsUnproven ? ForecastLimits.RetargetingInputsUnproven : null);
        registry.Timed(CampaignTimeTrigger.TenMinutes, CampaignTimeOrder.TenMinutesWorldUfoRetarget,
            "UFO hunting and escort retargeting", effects => RetargetUfos(effects, due: true));
        registry.Timed(CampaignTimeTrigger.FiveSeconds, CampaignTimeOrder.FiveSecondsWorldUfoRetarget,
            "fast UFO retargeting and target repair", effects => RetargetUfos(effects,
                WorldHunting.RetargetDue(CampaignTimeTrigger.FiveSeconds, effects.SelectedSpeed,
                    campaign.Content.RuntimeRules.Campaign.HunterKillerFastRetarget)));
    }

    private string? HuntingReason(CampaignTimeTrigger highest, CampaignTimeSpeed speed)
    {
        _pass.BeginHunting();
        var due = WorldHunting.RetargetDue(highest, speed, campaign.Content.RuntimeRules.Campaign.HunterKillerFastRetarget);
        long work = 0;
        foreach (var saved in _ufos)
        {
            var ufo = UfoAfterTimedTransitions(saved, highest);
            if (!Retargets(ufo)) continue;
            if (_pass.HuntingCraftForecast is null && (due && ufo.HunterKiller || highest >= CampaignTimeTrigger.OneHour && ufo.Hunting))
            {
                if (ForecastHuntingCrafts(highest, ref work) is { } craftReason)
                    return craftReason;
            }
            if (ProjectHunting(ufo, highest, due, forecastFuel: true, ref work, out _, out _) is { } reason)
                return reason;
        }
        return null;
    }

    /// <summary>The UFO as the retargeting leaves it, for execution and the test of its events: on the campaign's own state, without a budget.</summary>
    private string? ProjectHunting(UfoSnapshot ufo, bool due, out UfoSnapshot projected, out bool alert)
    {
        long work = 0;
        return ProjectHunting(ufo, CampaignTimeTrigger.FiveSeconds, due, forecastFuel: false, ref work, out projected, out alert);
    }

    // Only a forecast compares its work with a budget (ADR 0058, "No budgets and no marks").
    private string? ProjectHunting(UfoSnapshot ufo, CampaignTimeTrigger highest, bool due, bool forecastFuel,
        ref long work, out UfoSnapshot projected, out bool alert)
    {
        projected = ufo;
        alert = false;
        if (ufo.Hunting || ufo.Escorting)
        {
            if (ufo.OriginalWaypoint is not { IsNormalized: true }) return HuntStateReason;
            var valid = ufo.Hunting
                ? ufo.Destination is { Kind: WorldTargetKind.Craft } craft &&
                    (forecastFuel ? ForecastHuntingTarget(craft) : TargetCraft(craft)) is not null
                : ufo.Destination is { Kind: WorldTargetKind.Ufo } target && TargetUfo(target) is not null;
            if (!valid) projected = WorldHunting.Restore(projected);
        }
        if (!due || !ufo.HunterKiller) return null;
        var rules = campaign.Content.RuntimeRules;
        var rule = rules.Ufos.GetRequiredValue(ufo.RuleId);
        work += _missions.Count;
        if (forecastFuel && work > MaximumWorldWork) return ForecastLimits.UfoRetargetingWork;
        var mission = FindMission(ufo.MissionId);
        // A UFO without a mission loads only before the first month, with the stats of its rule and no race bonus
        // (Ufo.cpp:62); only the escort search reads the mission in the reference (GeoscapeState.cpp:1707) (S15b).
        var bonus = mission is null ? Oxce.Mods.Rulesets.Runtime.RuntimeUfoStats.Empty : rule.RaceBonus(mission.Race);
        if (mission is null && !forecastFuel && ufo.Escort && !ufo.Hunting && !ufo.Escorting) return UfoMissionLinkReason;
        var maximum = (long)rule.Stats.SpeedMaximum + bonus.SpeedMaximum;
        var radar = (long)rule.Stats.RadarRange + bonus.RadarRange;
        if (maximum is < 0 or > int.MaxValue || radar is < int.MinValue or > int.MaxValue)
            return ForecastLimits.UfoHuntingStatsRange;
        var crafts = forecastFuel ? _pass.HuntingCandidates : _huntingCandidates;
        var factsCache = forecastFuel ? _pass.HuntingFacts : _huntingFacts;
        crafts.Clear();
        foreach (var owner in campaign.BaseStates)
        {
            if (++work > MaximumWorldWork && forecastFuel) return ForecastLimits.UfoRetargetingWork;
            foreach (var craft in forecastFuel ? _pass.HuntingCraftSources![owner.Id] : owner.Crafts)
            {
                if (++work > MaximumWorldWork && forecastFuel) return ForecastLimits.UfoRetargetingWork;
                var state = craft.Logistics;
                var craftRule = rules.Crafts[craft.Rule].Value;
                if (forecastFuel) state = _pass.HuntingCraftForecast!.GetValueOrDefault(
                    (rules.Crafts.GetExternalId(craft.Rule), craft.Id), state);
                var original = projected.Hunting && projected.Destination is { } destination &&
                    destination.TypeId == rules.Crafts.GetExternalId(craft.Rule) && destination.Id == craft.Id;
                var facts = HuntingFactsFor(craft, state, craftRule, factsCache);
                var damageMaximum = facts.DamageMaximum;
                var active = state.Status == "STR_OUT" && state.Damage < damageMaximum;
                if (!active && !original) continue;
                if (!ReadHuntingSpeed(ref facts, craftRule))
                    return SpeedRangeReason;
                var ignored = WorldHunting.IsIgnored(state.LowFuel, state.MissionComplete);
                var attraction = 0;
                if (!ignored && (original || !craftRule.Undetectable))
                {
                    if (!ReadHuntingCapacity(ref facts, craftRule) ||
                        damageMaximum is < int.MinValue or > int.MaxValue ||
                        !WorldHunting.TryAttraction(ufo.HuntMode, craftRule.AllowLanding, facts.Units,
                            facts.Speed, state.Damage, (int)damageMaximum, out attraction))
                        return "Craft hunter attraction exceeds the supported range.";
                }
                var reference = facts.Reference ??= new WorldTargetReference(WorldTargetKind.Craft, rules.Crafts.GetExternalId(craft.Rule),
                    craft.Id, state.Longitude, state.Latitude);
                factsCache[craft] = facts;
                crafts.Add(new(reference, reference.Position, attraction, ignored, craftRule.Undetectable, active));
            }
        }
        var selected = WorldHunting.Select(projected, (int)radar, crafts);
        crafts.Clear();
        if (selected is not null)
        {
            var original = projected.Hunting ? projected.Destination : null;
            if (original?.TypeId != selected.TypeId || original.Id != selected.Id)
            {
                if (!WorldHunting.TryHunt(projected, selected, (int)maximum, rule.HuntSpeed, out projected))
                    return ForecastLimits.UfoHuntSpeedRange;
                projected = projected with { Detected = true };
                alert = true;
            }
        }
        else if (projected.Hunting) projected = WorldHunting.Restore(projected);
        if (ufo.Escort && !projected.Hunting && !projected.Escorting)
        {
            work += _ufos.Count;
            if (forecastFuel && work > MaximumWorldWork) return ForecastLimits.UfoRetargetingWork;
            foreach (var target in _ufos)
            {
                if (target.MissionId != ufo.MissionId || target.HunterKiller) continue;
                projected = WorldHunting.Escort(projected,
                    new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, target.Id, target.Longitude, target.Latitude)
                    { UniqueId = target.UniqueId }, (int)maximum);
                break;
            }
        }
        return null;
    }

    private void RetargetUfos(CampaignState.TimeEffects effects, bool due)
    {
        try { RetargetUfosCore(effects, due); }
        finally
        {
            _huntingFacts.Clear();
            _huntingCandidates.Clear();
        }
    }

    private static bool Retargets(UfoSnapshot ufo) => ufo.Status == UfoStatus.Flying && (ufo.HunterKiller || ufo.Hunting || ufo.Escorting);

    private void RetargetUfosCore(CampaignState.TimeEffects effects, bool due)
    {
        for (var index = 0; index < _ufos.Count; index++)
        {
            var ufo = _ufos[index];
            if (!Retargets(ufo)) continue;
            if (ProjectHunting(ufo, due, out var projected, out var alert) is { } reason)
                throw new UnsupportedTickException(reason);
            if (alert)
            {
                if (projected.Id == 0) projected = projected with { Id = AllocateUfoId("STR_UFO") };
                var craft = TargetCraft(projected.Destination!)!;
                var sound = campaign.Content.RuntimeRules.Ufos.GetRequiredValue(projected.RuleId).HuntAlertSound;
                if (!campaign.Options.SuppressRedundantHunterAlert || !FollowsUfo(craft.Logistics.Destination, projected))
                    effects.Notify(new UfoStartedHunting(projected.UniqueId, projected.Destination!.TypeId,
                        projected.Destination.Id)
                    { Sound = sound });
                else if (sound != -1) effects.Notify(new UfoHuntHeard(sound));
            }
            _ufos[index] = projected;
        }
    }

    private int UfoIndex(int uniqueId)
    {
        for (var index = 0; index < _ufos.Count; index++)
            if (_ufos[index].UniqueId == uniqueId) return index;
        return -1;
    }

    private static bool SameTargetCoordinates(WorldTargetReference target, double longitude, double latitude) =>
        BitConverter.DoubleToInt64Bits(target.Longitude) == BitConverter.DoubleToInt64Bits(longitude) &&
        BitConverter.DoubleToInt64Bits(target.Latitude) == BitConverter.DoubleToInt64Bits(latitude);
}
