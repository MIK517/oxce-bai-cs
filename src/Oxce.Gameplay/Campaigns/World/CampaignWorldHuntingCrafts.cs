using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    /// <summary>
    /// The craft states the retargeting callers read. A case the forecast cannot bound (<see cref="ForecastLimits.RetargetingInputsUnproven"/>)
    /// marks the tick and leaves the crafts as they stand: the shadow run reads the real states, and what it cannot run stops
    /// with an <see cref="UnsupportedTickException"/>.
    /// </summary>
    private string? ForecastHuntingCrafts(CampaignTimeTrigger highest, ref long work, SiteResearchItemForecast? beforeSites = null)
    {
        var reason = ForecastExactHuntingCrafts(highest, ref work, beforeSites);
        if (reason != ForecastLimits.RetargetingInputsUnproven) return reason;
        _pass.RetargetingInputsUnproven = true;
        _pass.HuntingCraftForecast = [];
        _pass.HuntingCraftSources = [];
        var rules = campaign.Content.RuntimeRules;
        foreach (var owner in campaign.BaseStates)
        {
            work += 1L + owner.Crafts.Count;
            if (work > MaximumWorldWork) return ForecastLimits.UfoRetargetingWork;
            _pass.HuntingCraftSources.Add(owner.Id, new List<CampaignState.CraftState>(owner.Crafts));
            foreach (var craft in owner.Crafts)
            {
                if (craft.Logistics is not { } state) return "Craft servicing requires resolved craft state.";
                _pass.HuntingCraftForecast.Add((rules.Crafts.GetExternalId(craft.Rule), craft.Id), state);
            }
        }
        if (beforeSites is not null)
        {
            // The stores as they stand now, with no uncertainty: not the stores at the refuel caller (S15 reads this). The
            // flight-fuel refund bound reads them as exact, so a marked tick can be refused or accepted on stocks the hour
            // changes first; the shadow's checked arithmetic stops what cannot run, and a refund bound that cannot is S15's.
            beforeSites.Stocks = campaign.BaseStates.ToDictionary(owner => owner.Id, owner => new Dictionary<RuleHandle<ItemRuleFamily>, int>(owner.Items));
            beforeSites.Uncertainty = [];
        }
        return null;
    }

    private string? ForecastExactHuntingCrafts(CampaignTimeTrigger highest, ref long work, SiteResearchItemForecast? beforeSites)
    {
        _pass.HuntingCraftForecast = [];
        _pass.HuntingCraftSources = [];
        var rules = campaign.Content.RuntimeRules;
        var researchMayChangeStocks = false;
        if (highest >= CampaignTimeTrigger.OneDay)
            foreach (var baseState in campaign.BaseStates)
            {
                work += baseState.Research.Count;
                if (work > MaximumWorldWork) return ForecastLimits.UfoRetargetingWork;
                researchMayChangeStocks |= baseState.Research.Any(project => (long)project.Spent + project.Assigned >= project.Cost);
            }
        if (highest >= CampaignTimeTrigger.OneDay && campaign.ResearchPreflight.HasDisabledDailyProjects(ref work))
            researchMayChangeStocks = true;
        DailyResearchStockForecast? researchStocks = beforeSites?.Research;
        if (researchStocks is not null) researchMayChangeStocks = false;
        if (researchMayChangeStocks)
        {
            var supported = campaign.ResearchPreflight.TryForecastDailyStocks(ref work, out var forecast);
            if (forecast.UnavailableReason is { } researchReason) return researchReason;
            if (supported)
            {
                researchStocks = forecast;
                researchMayChangeStocks = false;
            }
        }
        if (researchMayChangeStocks && work <= MaximumWorldWork)
        {
            var supported = TryDailyResearchProjection(out var worldStocks);
            // Failed branches also consume the caller's shared work budget.
            work += _pass.DailyResearchProjectionWork;
            if (supported)
            {
                researchStocks = worldStocks;
                researchMayChangeStocks = false;
            }
        }
        if (work > MaximumWorldWork) return ForecastLimits.UfoRetargetingWork;
        Dictionary<int, Dictionary<RuleHandle<ItemRuleFamily>, int>> baseStocks = [];
        Dictionary<int, Dictionary<RuleHandle<ItemRuleFamily>, int>> baseUncertainty = [];
        foreach (var owner in campaign.BaseStates)
        {
            Dictionary<RuleHandle<ItemRuleFamily>, int>? stocks = null;
            work += 1L + owner.Crafts.Count + owner.Items.Count + owner.Transfers.Count;
            if (work > MaximumWorldWork) return ForecastLimits.UfoRetargetingWork;
            if (highest >= CampaignTimeTrigger.ThirtyMinutes) stocks = new(owner.Items);
            if (researchStocks?.StockChanges.GetValueOrDefault(owner.Id) is { } changes)
                foreach (var change in changes)
                {
                    var item = rules.Items.GetRequired(change.Key);
                    var quantity = (long)stocks!.GetValueOrDefault(item) + change.Value;
                    if (quantity is < 0 or > int.MaxValue) return ForecastLimits.ResearchRefundsStockRange;
                    stocks![item] = (int)quantity;
                }
            var sources = new List<CampaignState.CraftState>(owner.Crafts);
            _pass.HuntingCraftSources.Add(owner.Id, sources);
            foreach (var craft in owner.Crafts)
                if (craft.Logistics is null) return "Craft servicing requires resolved craft state.";
            Dictionary<RuleHandle<ItemRuleFamily>, int>? uncertainty = highest >= CampaignTimeTrigger.OneHour ? [] : null;
            if (highest >= CampaignTimeTrigger.OneHour &&
                ForecastHuntingHourlyInputs(owner, sources, stocks!, highest, researchMayChangeStocks,
                    researchStocks?.Arrivals.GetValueOrDefault(owner.Id),
                    researchStocks?.ArrivalUncertainty.GetValueOrDefault(owner.Id), uncertainty!, ref work) is { } inputReason)
                return inputReason;
            if (stocks is not null) baseStocks.Add(owner.Id, stocks);
            if (uncertainty?.Count > 0) baseUncertainty.Add(owner.Id, uncertainty);
        }
        if (highest >= CampaignTimeTrigger.OneHour &&
            campaign.ProductionPreflight.ForecastStocks(_pass.HuntingCraftSources, baseStocks, baseUncertainty,
                researchStocks?.NextTransferId, researchMayChangeStocks,
                researchStocks is { CounterChangesAreCommon: true } ? researchStocks.CounterChanges : null, highest, ref work) is { } productionReason)
            return productionReason;
        foreach (var owner in campaign.BaseStates)
        {
            var sources = _pass.HuntingCraftSources[owner.Id];
            var stocks = baseStocks.GetValueOrDefault(owner.Id);
            Dictionary<RuleHandle<ItemRuleFamily>, int>? minimumStocks = null;
            if (baseUncertainty.TryGetValue(owner.Id, out var uncertainty) && uncertainty.Count != 0)
            {
                work += stocks!.Count + (long)uncertainty.Count;
                if (work > MaximumWorldWork) return ForecastLimits.UfoRetargetingWork;
                minimumStocks = new(stocks);
                foreach (var item in uncertainty) minimumStocks[item.Key] = stocks.GetValueOrDefault(item.Key) - item.Value;
            }
            foreach (var craft in sources)
            {
                if (ForecastHuntingCraftState(owner, craft, highest, stocks, out var state) is { } reason) return reason;
                if (minimumStocks is not null)
                {
                    work += 1L + craft.Logistics!.Weapons.Count * 3L;
                    if (work > MaximumWorldWork) return ForecastLimits.UfoRetargetingWork;
                    if (ForecastHuntingCraftState(owner, craft, highest, minimumStocks, out var lower) is { } lowerReason) return lowerReason;
                    if (!lower.Weapons.SequenceEqual(state.Weapons) || (lower with { Weapons = state.Weapons }) != state)
                        return ForecastLimits.RetargetingInputsUnproven;
                }
                _pass.HuntingCraftForecast.Add((rules.Crafts.GetExternalId(craft.Rule), craft.Id), state);
            }
        }
        if (beforeSites is not null)
        {
            // Site research runs after servicing/deliveries/production/refuelling,
            // but before forced follower returns, fuel consumption and retargeting.
            beforeSites.Stocks = baseStocks;
            beforeSites.Uncertainty = baseUncertainty;
            return null;
        }
        if (highest < CampaignTimeTrigger.TenMinutes) return null;
        // Every relaunch precedes fuel use. Fuel itself runs in saved craft order;
        // an earlier leader's return can change its speed before a later escort burns fuel.
        foreach (var owner in campaign.BaseStates)
            foreach (var craft in _pass.HuntingCraftSources[owner.Id])
            {
                if (++work > MaximumWorldWork) return ForecastLimits.UfoRetargetingWork;
                var key = (rules.Crafts.GetExternalId(craft.Rule), craft.Id);
                var state = _pass.HuntingCraftForecast[key];
                var returnHome = false;
                // Daily base removal and half-hour site expiry return followers
                // before the ten-minute fuel and hunter target-selection callers.
                if (state.Destination is { Kind: WorldTargetKind.MissionSite } siteTarget && highest >= CampaignTimeTrigger.ThirtyMinutes)
                {
                    work += _sites.Count;
                    if (work > MaximumWorldWork) return ForecastLimits.UfoRetargetingWork;
                    returnHome = ReturnsFromSiteBeforeMovement(siteTarget, highest);
                }
                if (state.Destination is { Kind: WorldTargetKind.AlienBase } baseTarget && highest >= CampaignTimeTrigger.OneDay)
                {
                    work += _alienBases.Count;
                    if (work > MaximumWorldWork) return ForecastLimits.UfoRetargetingWork;
                    returnHome = _alienBases.Any(alienBase => FollowsAlienBase(baseTarget, alienBase) &&
                        BaseDestroyedAfterDailyResearch(alienBase, _pass.DailyResearchForecast));
                }
                if (state.Status != "STR_OUT" && !returnHome) continue;
                // The reference reads no base name and no normalization. A position the forecast cannot bound leaves the craft to the shadow;
                // an STR_OUT craft is refused earlier by CraftMovementReason, so this is reached by a craft returning home from a site or base.
                if (!new WorldPosition(state.Longitude, state.Latitude).IsNormalized) return ForecastLimits.RetargetingInputsUnproven;
                work += state.Weapons.Count * 5L;
                if (work > MaximumWorldWork) return ForecastLimits.UfoRetargetingWork;
                if (!CraftLogistics.TryEffectiveSpeedMaximum(rules.Crafts[craft.Rule].Value, state.Weapons, rules, out var maximum))
                    return SpeedRangeReason;
                if (returnHome) state = SetDestination(state, maximum, BaseReference(owner)) with { Status = state.Status };
                if (FlightFuelStateReason(state, rules.Crafts[craft.Rule].Value) is { } fuelReason) return fuelReason;
                _pass.HuntingCraftForecast[key] = state.Status == "STR_OUT"
                    ? AdvanceCraftFuel(owner, craft, state, _pass.HuntingCraftForecast) : state;
            }
        return null;
    }

    private CampaignState.CraftState? ForecastHuntingTarget(WorldTargetReference target)
    {
        if (_pass.HuntingCraftForecast is null) return TargetCraft(target);
        if (_pass.HuntingCraftForecast.GetValueOrDefault((target.TypeId, target.Id)) is not { } state) return null;
        return new(campaign.Content.RuntimeRules.Crafts.GetRequired(target.TypeId), target.Id) { Logistics = state };
    }

    /// <summary>Pure craft state at the native retarget caller, before five-second movement.</summary>
    private string? ForecastHuntingCraftState(CampaignState.BaseState owner, CampaignState.CraftState craft,
        CampaignTimeTrigger highest, Dictionary<RuleHandle<ItemRuleFamily>, int>? fuelStocks, out CraftLogisticsState state)
    {
        state = craft.Logistics!;
        var rules = campaign.Content.RuntimeRules;
        var rule = rules.Crafts[craft.Rule].Value;
        if (highest < CampaignTimeTrigger.ThirtyMinutes || state.Status == "STR_OUT") return null;
        if (state.Status != "STR_REFUELLING") return null;
        if (rule.RefuelRate < 0 || (long)state.Fuel + rule.RefuelRate > int.MaxValue ||
            !CraftLogistics.TryEffectiveServiceCapacities(rule, state.Weapons, rules, out var capacities) ||
            capacities.FuelMaximum < 0 ||
            (long)state.Fuel + rule.RefuelRate - capacities.FuelMaximum + state.ExcessFuel > int.MaxValue ||
            rule.RefuelItem is not null && state.Fuel < capacities.FuelMaximum &&
            (long)state.Fuel + rule.RefuelRate > capacities.FuelMaximum && rule.RefuelRate <= 0)
            return ForecastLimits.CraftServiceCapacityRange;
        var result = CraftLogistics.Refuel(state, rule, rules,
            rule.RefuelItem is { } item ? fuelStocks!.GetValueOrDefault(item) : 0);
        if (rule.RefuelItem is { } fuelItem && result.FuelItemChange != 0)
        {
            var quantity = (long)fuelStocks!.GetValueOrDefault(fuelItem) + result.FuelItemChange;
            if (quantity is < 0 or > int.MaxValue) return "Craft refuelling stock exceeds the supported range.";
            fuelStocks![fuelItem] = (int)quantity;
        }
        state = result.State;
        if (result.MissingFuel || state.Status != "STR_READY" || !state.IsAutoPatrolling || !rule.AutoPatrol) return null;
        if (!new WorldPosition(state.Longitude, state.Latitude).IsNormalized ||
            !new WorldPosition(state.AutoPatrolLongitude, state.AutoPatrolLatitude).IsNormalized)
            return ForecastLimits.RetargetingInputsUnproven;
        if (!CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons, rules, out var maximum)) return SpeedRangeReason;
        // The temporary destination supplies coordinates only; preflight allocates no waypoint identity.
        state = SetDestination(state, maximum, WorldTargetReference.ForWaypoint(0,
            new(state.AutoPatrolLongitude, state.AutoPatrolLatitude)));
        return null;
    }
}
