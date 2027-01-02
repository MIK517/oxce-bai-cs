using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>
/// The ordinary flying/landed UFO portion of GeoscapeState::time30Minutes: alien activity
/// and Base::detect/Craft::detect. Detection scripts execute through the bounded VM caller.
/// </summary>
internal sealed partial class CampaignWorld
{
    private void RegisterUfoDetection(CampaignCapabilityRegistry registry)
    {
        registry.Command<IgnoreUfoContact>(IgnoreContact);
        registry.Timed(CampaignTimeTrigger.ThirtyMinutes, CampaignTimeOrder.ThirtyMinutesWorldUfoDetection,
            "UFO activity and base detection", ProcessUfoHalfHour);
    }

    // Completed base radars, projected once per half-hour and reused across boundaries.
    private readonly List<WorldRadarFacility> _baseRadars = [];
    private readonly List<int> _baseRadarEnds = [];
    private Func<int, bool>? _percent;

    private void ProjectBaseRadars()
    {
        _baseRadars.Clear();
        _baseRadarEnds.Clear();
        var rules = campaign.Content.RuntimeRules;
        foreach (var owner in campaign.BaseStates)
        {
            foreach (var facility in owner.Facilities)
            {
                if (facility.BuildTime != 0) continue;
                var rule = rules.Facilities[facility.Rule].Value;
                _baseRadars.Add(new WorldRadarFacility(rule.RadarRange, rule.RadarChance, rule.Hyperwave));
            }
            _baseRadarEnds.Add(_baseRadars.Count);
        }
    }

    private void ProcessUfoHalfHour(CampaignState.TimeEffects effects)
    {
        var radarsProjected = false;
        List<WorldCraftRadar>? craftRadars = null;
        for (var index = 0; index < _ufos.Count; index++)
        {
            var ufo = _ufos[index];
            var mission = RequireUfoMission(ufo);
            if (ufo.Status is not (UfoStatus.Flying or UfoStatus.Landed)) continue;
            if (IsInstantRetaliation(mission)) continue;
            if (craftRadars is null)
            {
                // Refuelling and auto-patrol relaunch have already run in this half-hour.
                craftRadars = [];
                CollectCraftRadars(craftRadars);
            }
            var rules = campaign.Content.RuntimeRules;
            var ufoRule = rules.Ufos.GetRequiredValue(ufo.RuleId);
            ScoreUfoActivity(ufo, (long)ufoRule.MissionScore * (ufo.Status == UfoStatus.Landed ? 2 : 1), rules);
            if (!radarsProjected)
            {
                ProjectBaseRadars();
                radarsProjected = true;
            }
            var detected = DetectUfoFromBases(ufo, ufoRule);
            detected |= DetectUfoFromCrafts(ufo, ufoRule, craftRadars);
            if (!ufo.Detected && (detected & UfoDetectionResult.Radar) != 0)
            {
                var hyperwave = (detected & UfoDetectionResult.Hyperwave) == UfoDetectionResult.Hyperwave;
                var alert = !ufoRule.NoAlert && !_ignoredUfoContacts.Contains(ufo.Id);
                var markerId = alert && ufo.Id == 0 ? AllocateUfoId("STR_UFO") : ufo.Id;
                var landingId = alert && ufo.Status == UfoStatus.Landed && ufo.LandId == 0
                    ? AllocateUfoId("STR_LANDING_SITE") : ufo.LandId;
                _ufos[index] = ufo with { Id = markerId, LandId = landingId, Detected = true, HyperDetected = hyperwave };
                if (alert) effects.Notify(new UfoContactDetected(ufo.UniqueId, hyperwave) { Sound = ufo.Id == 0 ? ufoRule.AlertSound : -1 });
            }
            // A hunting UFO stays on the globe without radar until its hunt ends.
            else if (ufo.Detected && (detected & UfoDetectionResult.Radar) == 0 && !ufo.Hunting)
            {
                _ufos[index] = ufo with { Detected = false, HyperDetected = false };
                if (HasArrivalContactFollowers(ufo))
                    effects.Notify(new UfoContactLost(ufo.UniqueId) { MarkerId = ufo.Status == UfoStatus.Landed ? ufo.LandId : ufo.Id });
            }
            else if (ufo.Detected && detected == UfoDetectionResult.Hyperwave && !ufo.HyperDetected)
                _ufos[index] = ufo with { HyperDetected = true };
        }
    }

    /// <summary>The sums that an activity score may reach over scores that may or may not be given.</summary>
    private struct ActivityRange(long initial)
    {
        private long _minimum = initial;
        private long _maximum = initial;

        public bool Add(int score)
        {
            _minimum += Math.Min(0, score);
            _maximum += Math.Max(0, score);
            return _minimum >= int.MinValue && _maximum <= int.MaxValue;
        }

    }

    // RuleRegion::insideRegion and RuleCountry::insideCountry find none for a UFO off the globe.
    private void ScoreUfoActivity(UfoSnapshot ufo, long score, RuntimeRuleCatalog rules)
    {
        if (ufo.RawPoint is null) ScoreUfoActivity(ufo.Position, score, rules);
    }

    private void ScoreUfoActivity(WorldPosition position, long score, RuntimeRuleCatalog rules)
    {
        foreach (var region in campaign.RegionStates)
            if (WorldGeometry.InsideRegion(rules.Regions[region.Rule].Value, position))
            {
                region.ActivityAlien[^1] = AddActivity(region.ActivityAlien[^1], score);
                break;
            }
        foreach (var country in campaign.CountryStates)
            if (WorldGeometry.InsideCountry(rules.Countries[country.Rule].Value, position))
            {
                country.ActivityAlien[^1] = AddActivity(country.ActivityAlien[^1], score);
                break;
            }
    }

    private bool UfoActivityFits(UfoSnapshot ufo, long score)
    {
        if (ufo.RawPoint is not null) return true;
        var rules = campaign.Content.RuntimeRules;
        var region = campaign.RegionStates.FirstOrDefault(state => WorldGeometry.InsideRegion(rules.Regions[state.Rule].Value, ufo.Position));
        var country = campaign.CountryStates.FirstOrDefault(state => WorldGeometry.InsideCountry(rules.Countries[state.Rule].Value, ufo.Position));
        return Fits(region?.ActivityAlien[^1] ?? 0) && Fits(country?.ActivityAlien[^1] ?? 0);

        bool Fits(int total) => total + score is >= int.MinValue and <= int.MaxValue;
    }

    private static int AddActivity(int total, long score) =>
        total + score is var sum and >= int.MinValue and <= int.MaxValue
            ? (int)sum : throw new SupportedRangeException(StrategicLimitReasons.UfoAlienActivityRange);

    private UfoDetectionResult DetectUfoFromBases(UfoSnapshot ufo, RuntimeUfoRule ufoRule)
    {
        var detected = UfoDetectionResult.None;
        var visibility = WorldAltitudes.Visibility(ufoRule.DefaultVisibility, ufo.Altitude);
        var radars = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_baseRadars);
        var percent = _percent ??= Percent;
        var start = 0;
        for (var index = 0; index < campaign.BaseStates.Count; index++)
        {
            var owner = campaign.BaseStates[index];
            var end = _baseRadarEnds[index];
            var distance = WorldGeometry.XcomDistance(WorldGeometry.Distance(
                new WorldPosition(owner.Longitude, owner.Latitude), ufo.Position));
            var caller = WorldDetection.BaseScriptInputs(radars[start..end], distance, visibility, ufo.Detected, percent);
            var (type, chance) = RunDetectionScript(ufo, caller);
            if (Percent(chance)) detected |= type;
            start = end;
        }
        return detected;
    }

    private UfoDetectionResult DetectUfoFromCrafts(UfoSnapshot ufo, RuntimeUfoRule ufoRule,
        List<WorldCraftRadar> crafts)
    {
        var detected = UfoDetectionResult.None;
        var visibility = WorldAltitudes.Visibility(ufoRule.DefaultVisibility, ufo.Altitude);
        foreach (var craft in crafts)
        {
            var distance = WorldGeometry.XcomDistance(WorldGeometry.Distance(craft.Position, ufo.Position));
            var caller = WorldDetection.CraftScriptInputs(craft.Range, craft.Chance, distance, visibility, ufo.Detected);
            var (type, chance) = RunDetectionScript(ufo, caller, craft.Craft);
            if (Percent(chance)) detected |= type;
        }
        return detected;
    }

    /// <summary>GeoscapeState::updateActiveCrafts: airborne crafts that are not destroyed.</summary>
    private void CollectCraftRadars(List<WorldCraftRadar> sources)
    {
        var rules = campaign.Content.RuntimeRules;
        foreach (var owner in campaign.BaseStates)
        {
            foreach (var craft in owner.Crafts)
            {
                if (craft.Logistics is not { Status: "STR_OUT" } state) continue;
                var rule = rules.Crafts[craft.Rule].Value;
                if (CraftLogistics.IsDestroyed(state, rule, rules)) continue;
                CraftLogistics.EffectiveRadar(rule, state.Weapons, rules, out var range, out var chance);
                sources.Add(new WorldCraftRadar(new WorldPosition(state.Longitude, state.Latitude), range, chance, craft));
            }
        }
    }

    private readonly record struct WorldCraftRadar(WorldPosition Position, int Range, int Chance, CampaignState.CraftState Craft);

    private bool Percent(int chance) => RandomChance.Percent(campaign.Random, chance);

    private bool IsInstantRetaliation(AlienMissionSnapshot mission)
    {
        var rules = campaign.Content.RuntimeRules.AlienMissions;
        return rules.GetRequiredValue(mission.RuleId).Objective ==
            RuntimeMissionObjective.InstantRetaliation;
    }
}
