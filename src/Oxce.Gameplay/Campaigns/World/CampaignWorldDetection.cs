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
        // A detection script runs on a shadow (ADR 0035, "Promotion"); its inputs are not forecast.
        registry.Restriction(CampaignPreflightOrder.WorldSimulation + 1, "detection scripts",
            (_, highest, _) => DetectionScriptsMayRun(highest) ? "Detection scripts are not proven by a forecast." : null);
        registry.Timed(CampaignTimeTrigger.ThirtyMinutes, CampaignTimeOrder.ThirtyMinutesWorldUfoDetection,
            "UFO activity and base detection", ProcessUfoHalfHour);
    }

    private string? UfoHalfHourReason(CampaignTimeTrigger highest, IReadOnlySet<string>? guaranteedResearch)
    {
        var halfHour = highest >= CampaignTimeTrigger.ThirtyMinutes;
        // time30Minutes reads each UFO's mission before its status switch, so a UFO of any status without one crashes the
        // reference there; a shadow runs the tick and ProcessUfoHalfHour stops it (S15b).
        if (halfHour)
            foreach (var any in _ufos)
                if (FindMission(any.MissionId) is null)
                    MarkUfoMovement(UfoMissionLinkReason);
        var hasUfoWork = false;
        for (var index = 0; index < _ufos.Count; index++)
        {
            var ufo = _ufos[index];
            if (halfHour && ufo.Status is UfoStatus.Flying or UfoStatus.Landed ||
                ufo.Detected && ufo.LandId == 0 && ArrivesOnGround(ufo, highest))
            {
                hasUfoWork = true;
                break;
            }
        }
        var dailyBases = highest >= CampaignTimeTrigger.OneDay && _alienBases.Count != 0;
        if (!hasUfoWork && !dailyBases && _pass.ObjectiveBaseScores is not { Count: > 0 })
            return CanAllocateUfoMarkerIds(_pass.PossibleHuntMarkerIds)
                ? null : "UFO contact marker IDs are exhausted or collide with a saved UFO.";
        var regionTotals = campaign.RegionStates.Select(static state => new ActivityRange(state.ActivityAlien[^1])).ToArray();
        var countryTotals = campaign.CountryStates.Select(static state => new ActivityRange(state.ActivityAlien[^1])).ToArray();
        if (dailyBases)
            foreach (var alienBase in _alienBases)
                if (!BaseDestroyedAfterDailyResearch(alienBase, guaranteedResearch) && CheckActivityScore(alienBase.Position, AlienBaseRule(alienBase).Points,
                        regionTotals, countryTotals, certain: _pass.PossibleDailyBaseDeletions?.Contains((alienBase.DeploymentId, alienBase.Id)) != true) is { } reason)
                    return reason;
        if (_pass.ObjectiveBaseScores is not null)
        {
            foreach (var (positions, points) in _pass.ObjectiveBaseScores)
                if (CheckPossibleActivity(positions, points, regionTotals, countryTotals) is { } reason)
                    return reason;
        }
        // Marker capacity is reserved for every contact that could be made, whatever the
        // radar coverage: only exhausted ID ranges can block, and they never occur in play.
        var possibleMarkerIds = 0;
        var possibleLandingIds = 0;
        foreach (var ufo in _ufos)
        {
            if (ufo.Status == UfoStatus.IgnoreMe)
            {
                var lifted = UfoAfterTimedTransitions(ufo, highest);
                // This UFO misses the half-hour detection pass, but can land in the
                // later five-second flight pass using its existing detected flag.
                if (lifted.Status == UfoStatus.Flying && lifted.Detected && lifted.LandId == 0 &&
                    ArrivesOnGround(lifted, highest) && LandingAllowed(lifted.Destination!.Position,
                        campaign.Content.RuntimeRules.Ufos[
                            campaign.Content.RuntimeRules.Ufos.GetRequired(lifted.RuleId)].Value))
                    possibleLandingIds++;
                continue;
            }
            if (ufo.Status is not (UfoStatus.Flying or UfoStatus.Landed)) continue;
            var mission = FindMission(ufo.MissionId);
            if (mission is null)
            {
                // Only a save before the first month loads such a UFO; the half-hour execution stops there (S15b).
                MarkUfoMovement(UfoMissionLinkReason);
                continue;
            }
            var rule = campaign.Content.RuntimeRules.Ufos[
                campaign.Content.RuntimeRules.Ufos.GetRequired(ufo.RuleId)].Value;
            // GeoscapeState::time30Minutes skips instant retaliation UFOs before
            // activity, detection, and hidden-contact accounting.
            if (halfHour && !IsInstantRetaliation(mission))
            {
                var reason = CheckHalfHourUfo(ufo.RuleId, ufo.Position, regionTotals, countryTotals,
                    ufo.Status == UfoStatus.Landed ? 2 : 1);
                if (reason is not null) return reason;
                if (!ufo.Detected && !rule.NoAlert && !_ignoredUfoContacts.Contains(ufo.Id))
                {
                    if (ufo.Id == 0 && !PlannedHuntMarker(ufo)) possibleMarkerIds++;
                    if (ufo.Status == UfoStatus.Landed && ufo.LandId == 0) possibleLandingIds++;
                }
            }
            // Half-hour detection precedes landing in this tick. Even a noAlert UFO
            // can become detected here and receive a landing marker on arrival.
            if (ufo.LandId == 0 && (ufo.Detected || halfHour) && ArrivesOnGround(ufo, highest) &&
                LandingAllowed(ufo.Destination!.Position, rule))
                possibleLandingIds++;
        }
        if (!CanAllocateUfoMarkerIds(possibleMarkerIds + _pass.PossibleHuntMarkerIds))
            return "UFO contact marker IDs are exhausted or collide with a saved UFO.";
        return CanAllocateUfoMarkerIds(possibleLandingIds, landing: true)
            ? null : "UFO landing marker IDs are exhausted or collide with a saved UFO.";
    }

    private bool CanAllocateUfoMarkerIds(int count, bool landing = false)
    {
        if (count == 0) return true;
        var first = campaign.PeekNextId(landing ? "STR_LANDING_SITE" : "STR_UFO");
        var afterLast = (long)first + count;
        if (afterLast > int.MaxValue) return false;
        foreach (var ufo in _ufos)
            if ((landing ? ufo.LandId : ufo.Id) >= first && (landing ? ufo.LandId : ufo.Id) < afterLast)
                return false;
        return true;
    }

    /// <summary>The activity range for one half-hour UFO.</summary>
    private string? CheckHalfHourUfo(string ruleId, WorldPosition position,
        ActivityRange[] regionTotals, ActivityRange[] countryTotals, int scoreMultiplier = 1)
    {
        var rules = campaign.Content.RuntimeRules;
        var ufoRule = rules.Ufos.GetRequiredValue(ruleId);
        var score = (long)ufoRule.MissionScore * scoreMultiplier;
        if (score is < int.MinValue or > int.MaxValue)
            return ForecastLimits.UfoAlienActivityRange;
        return CheckActivityScore(position, (int)score, regionTotals, countryTotals);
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
            ScoreUfoActivity(ufo.Position, checked(ufoRule.MissionScore * (ufo.Status == UfoStatus.Landed ? 2 : 1)), rules);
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
            else if (ufo.Detected && detected == UfoDetectionResult.None)
                _ufos[index] = ufo with { Detected = false, HyperDetected = false };
            else if (ufo.Detected && detected == UfoDetectionResult.Hyperwave && !ufo.HyperDetected)
                _ufos[index] = ufo with { HyperDetected = true };
        }
    }

    private string? CheckActivityScore(WorldPosition position, int score, ActivityRange[] regionTotals, ActivityRange[] countryTotals, bool certain = true)
    {
        var rules = campaign.Content.RuntimeRules;
        for (var index = 0; index < campaign.RegionStates.Count; index++)
        {
            var region = campaign.RegionStates[index];
            if (!WorldGeometry.InsideRegion(rules.Regions[region.Rule].Value, position)) continue;
            if (!regionTotals[index].Add(score, certain))
                return ForecastLimits.UfoAlienActivityRange;
            break;
        }
        for (var index = 0; index < campaign.CountryStates.Count; index++)
        {
            var country = campaign.CountryStates[index];
            if (!WorldGeometry.InsideCountry(rules.Countries[country.Rule].Value, position)) continue;
            if (!countryTotals[index].Add(score, certain))
                return ForecastLimits.UfoAlienActivityRange;
            break;
        }
        return null;
    }

    private struct ActivityRange(long initial)
    {
        private long _minimum = initial;
        private long _maximum = initial;

        public bool Add(int score, bool certain)
        {
            _minimum += certain ? score : Math.Min(0, score);
            _maximum += certain ? score : Math.Max(0, score);
            return _minimum >= int.MinValue && _maximum <= int.MaxValue;
        }

    }

    private string? CheckPossibleActivity(IReadOnlyList<SpawnArea> positions, int score, ActivityRange[] regions, ActivityRange[] countries)
    {
        var regionHits = new bool[regions.Length];
        var countryHits = new bool[countries.Length];
        var rules = campaign.Content.RuntimeRules;
        foreach (var position in positions)
        {
            if (position.Radius != 0)
            {
                // A rectangle may cross score boundaries: every region and country could take the award.
                Array.Fill(regionHits, true);
                Array.Fill(countryHits, true);
                break;
            }
            for (var index = 0; index < regions.Length; index++)
                if (WorldGeometry.InsideRegion(rules.Regions[campaign.RegionStates[index].Rule].Value, position.Center))
                { regionHits[index] = true; break; }
            for (var index = 0; index < countries.Length; index++)
                if (WorldGeometry.InsideCountry(rules.Countries[campaign.CountryStates[index].Rule].Value, position.Center))
                { countryHits[index] = true; break; }
        }
        // Never credit an uncertain negative score as overflow headroom.
        for (var index = 0; index < regions.Length; index++)
            if (regionHits[index] && !regions[index].Add(score, certain: false)) return ForecastLimits.UfoAlienActivityRange;
        for (var index = 0; index < countries.Length; index++)
            if (countryHits[index] && !countries[index].Add(score, certain: false)) return ForecastLimits.UfoAlienActivityRange;
        return null;
    }

    private void ScoreUfoActivity(WorldPosition position, int score, RuntimeRuleCatalog rules)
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

    private static int AddActivity(int total, int score) =>
        (long)total + score is var sum and >= int.MinValue and <= int.MaxValue
            ? (int)sum : throw new SupportedRangeException(ForecastLimits.UfoAlienActivityRange);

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
