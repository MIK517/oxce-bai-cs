using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>Alien-base activity and discovery, after the daily player-base loop.</summary>
internal sealed partial class CampaignWorld
{
    // The world forecasts' shared work budget (ForecastLimits.Work is the campaign forecasts'): a bound on the
    // forecasts' own work and the worst case they admit.
    private static long MaximumWorldWork => ForecastLimits.Budget(FixtureWorkBounds ? 1_000_000 : 100_000_000);

    private static readonly AsyncLocal<bool?> ProductionWorkBoundsOnThisFlow = new();

    /// <summary>
    /// Test-only: the forecast work bounds at the sizes the fixture tests were calibrated with (1,000,000 checks), so those
    /// tests keep small workloads. The test assemblies set it for the process.
    /// </summary>
    internal static bool FixtureWorkBoundsEverywhere { get; set; }

    /// <summary>Test-only: the production bounds on this async flow, for tests that load real mods.</summary>
    internal static bool ProductionWorkBounds
    {
        get => ProductionWorkBoundsOnThisFlow.Value == true;
        set => ProductionWorkBoundsOnThisFlow.Value = value;
    }

    private static bool FixtureWorkBounds => FixtureWorkBoundsEverywhere && !ProductionWorkBounds;

    private void RegisterAlienBaseOperations(CampaignCapabilityRegistry registry)
    {
        registry.Timed(CampaignTimeTrigger.OneDay, CampaignTimeOrder.DayWorldAlienBases,
            "alien base activity and facility discovery", ProcessAlienBasesDaily);
        registry.Timed(CampaignTimeTrigger.TenMinutes, CampaignTimeOrder.TenMinutesWorldAlienBaseHunting,
            "alien base hunting timers", AdvanceAlienBaseHunting);
    }

    private RuntimeAlienDeploymentRule AlienBaseRule(AlienBaseSnapshot alienBase) =>
        campaign.Content.RuntimeRules.AlienDeployments[
            campaign.Content.RuntimeRules.AlienDeployments.GetRequired(alienBase.DeploymentId)].Value;

    private void ProcessAlienBasesDaily(CampaignState.TimeEffects effects)
    {
        DestroyAlienBasesDaily();
        var rules = campaign.Content.RuntimeRules;
        foreach (var alienBase in _alienBases)
            ScoreUfoActivity(alienBase.Position, AlienBaseRule(alienBase).Points, rules);

        for (var index = 0; index < _alienBases.Count; index++) GenerateAlienBaseMission(index);
        for (var index = 0; index < _alienBases.Count; index++)
        {
            var alienBase = _alienBases[index];
            if (alienBase.Discovered) continue;
            foreach (var owner in campaign.BaseStates)
            {
                var distance = WorldGeometry.Distance(new(owner.Longitude, owner.Latitude), alienBase.Position);
                foreach (var facility in owner.Facilities)
                {
                    var rule = rules.Facilities[facility.Rule].Value;
                    if (WorldAlienBaseSight.FacilityChance(distance, rule.SightRange, rule.SightChance,
                            facility.BuildTime) is not { } chance || !Percent(chance)) continue;
                    alienBase = alienBase with { Discovered = true };
                    _alienBases[index] = alienBase;
                    effects.Notify(new AlienBaseDiscovered(alienBase.Id, alienBase.DeploymentId));
                    // Reference intentionally continues through the remaining facilities.
                }
            }
        }
    }

    private void DiscoverAlienBasesFromCraft(RuleHandle<CraftRuleFamily> craftRule, CraftLogisticsState state)
    {
        if (_alienBases.Count == 0 || state.Destination is not null) return;
        var rules = campaign.Content.RuntimeRules;
        if (!CraftLogistics.TryEffectiveSightRange(rules.Crafts[craftRule].Value, state.Weapons, rules, out var range))
            throw new UnsupportedTickException("Craft weapon sight bonuses exceed the supported range.");
        if (range <= 0) return;
        for (var index = 0; index < _alienBases.Count; index++)
        {
            var alienBase = _alienBases[index];
            var distance = WorldGeometry.Distance(new(state.Longitude, state.Latitude), alienBase.Position);
            // RNG precedes the discovered flag check in the reference.
            if (WorldAlienBaseSight.CraftChance(distance, range) is { } chance && Percent(chance) && !alienBase.Discovered)
                _alienBases[index] = alienBase with { Discovered = true };
        }
    }
}
