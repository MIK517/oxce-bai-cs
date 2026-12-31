using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private const string ObjectiveBasePopulationReason = "Base objective population exceeds the supported limit.";
    private const string ObjectiveBaseTimerReason = "Base objective hunting timer cannot be negative.";
    private const string ObjectiveBaseMarkerReason = "Base objective marker is another kind of target's type name.";

    private static bool CompletesBaseObjective(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule, RuntimeMissionWave wave) =>
        rule.Objective == RuntimeMissionObjective.Base && !wave.ObjectiveOnTheLandingSite &&
        mission.NextWave + 1 == rule.Waves.Count && (ulong)mission.NextUfoCounter + 1 >= wave.UfoCount;

    private string? ObjectiveBaseSpawnReason(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule,
        CampaignTimeTrigger highest, ref long work)
    {
        try
        {
            var rules = campaign.Content.RuntimeRules;
            var region = rules.Regions.GetRequiredValue(mission.RegionId);
            var areas = WorldGeometry.MissionAreas(region, rule.SpawnZone);
            long geometry = 1;
            foreach (var polygon in rules.Campaign.Globe.Polygons) geometry += polygon.Points.Count;
            work += 100L * (2 * geometry + region.Areas.Count + 1);
            return ReserveObjectiveBase(rule, areas, highest, ref work);
        }
        catch (InvalidDataException error) { return error.Message; }
    }

    private string? ReserveObjectiveBase(RuntimeAlienMissionRule rule, IReadOnlyList<MissionArea> areas,
        CampaignTimeTrigger highest, ref long work, bool landing = false)
    {
        if (work > MaximumWorldWork) return ForecastLimits.BaseObjectiveCreationWork;
        var additional = 1;
        var pact = rule.Objective == RuntimeMissionObjective.Infiltration;
        if (pact)
        {
            // Each successful completion makes its country pending before the next mission runs.
            // Alternative sources cannot create more pact bases than there are eligible countries.
            additional = Math.Min(additional, _pass.InfiltrationCountries!.Count - _pass.PactBaseBirths);
            _pass.PactBaseBirths += additional;
        }
        _pass.ObjectiveBaseBirths += additional;
        if (_pass.ObjectiveBaseBirths > 100_000 - _alienBases.Count)
            return ObjectiveBasePopulationReason;
        if (ulong.MaxValue - _alienBaseBirthSequence < (ulong)_pass.ObjectiveBaseBirths)
            return "Base objective birth sequence is exhausted.";
        if (!landing) _pass.ObjectiveBasesBeforeHunting += additional;
        var rules = campaign.Content.RuntimeRules;
        var positions = new List<SpawnArea>();
        foreach (var area in areas)
        {
            work += 100L * (1 + (rule.SiteTypeId.Length != 0 ? 1 :
                rules.Campaign.Globe.Textures.TryGetValue(area.Texture, out var texture) ? 3L * texture.Deployments.Count : 1));
            if (work > MaximumWorldWork) return ForecastLimits.BaseObjectiveCreationWork;
            positions.Add(SpawnAreaBound(area));
            foreach (var candidate in ObjectiveBaseDeployments(rule, area))
            {
                var deployment = rules.AlienDeployments[candidate].Value;
                if (deployment.HuntMissionMaxFrequency < 0) return ObjectiveBaseTimerReason;
                if (IsTargetKindMarker(deployment.MarkerName)) return ObjectiveBaseMarkerReason;
            }
        }
        // Patrol discovery runs after these births, including delivered craft.
        foreach (var owner in campaign.BaseStates) work += owner.Crafts.Count + (long)owner.Transfers.Count;
        long scoreGeometry = campaign.RegionStates.Count + (long)campaign.CountryStates.Count;
        foreach (var state in campaign.RegionStates) scoreGeometry += rules.Regions[state.Rule].Value.Areas.Count;
        foreach (var state in campaign.CountryStates) scoreGeometry += rules.Countries[state.Rule].Value.Areas.Count;
        work += areas.Count * scoreGeometry;
        if (work > MaximumWorldWork) return ForecastLimits.BaseObjectiveCreationWork;
        (_pass.ObjectiveBaseScores ??= []).Add((positions, rule.Points));
        return null;
    }

    private RuleHandle<AlienDeploymentRuleFamily>[] ObjectiveBaseDeployments(RuntimeAlienMissionRule rule, MissionArea area)
    {
        var rules = campaign.Content.RuntimeRules;
        try
        {
            if (rule.SiteTypeId.Length != 0) return [rules.AlienDeployments.GetRequired(rule.SiteTypeId)];
            if (rules.Campaign.Globe.Textures.TryGetValue(area.Texture, out var texture) && texture.Deployments.Count != 0)
            {
                if (texture.Deployments.Count == 1) return [rules.AlienDeployments.GetRequired(texture.Deployments.First().Key)];
                if (WorldAlienMissionGeneration.Total(texture.Deployments) == 0)
                    throw new InvalidDataException("Base objective texture weights select an unavailable deployment.");
                return texture.Deployments.Where(pair => pair.Value != 0)
                    .Select(pair => rules.AlienDeployments.GetRequired(pair.Key)).ToArray();
            }
            return [rules.AlienDeployments.GetRequired("STR_ALIEN_BASE_ASSAULT")];
        }
        catch (KeyNotFoundException error) { throw new InvalidDataException("Base objective references an unavailable deployment.", error); }
    }

    private string? ObjectiveBasePatrolReason(CampaignTimeTrigger highest)
    {
        if (highest < CampaignTimeTrigger.TenMinutes || _pass.ObjectiveBasesBeforeHunting == 0) return null;
        long possibleCrafts = 0;
        foreach (var owner in campaign.BaseStates) possibleCrafts += owner.Crafts.Count + (long)owner.Transfers.Count;
        return possibleCrafts * (_alienBases.Count + (long)_pass.ObjectiveBasesBeforeHunting) > MaximumWorldWork
            ? ForecastLimits.BaseObjectivePatrolDiscoveryWork : null;
    }

    private bool CreatesLandingBase(UfoSnapshot ufo, AlienMissionSnapshot mission, RuntimeUfoTrajectoryRule trajectory)
    {
        var rules = campaign.Content.RuntimeRules;
        var rule = MissionRule(mission);
        var wave = MissionWaveIndex(ufo, mission, rule);
        return (uint)wave < (uint)rule.Waves.Count && ufo.TrajectoryPoint + 1 < trajectory.Waypoints.Count &&
            trajectory.Altitude(ufo.TrajectoryPoint + 1) == 0 &&
            WorldObjectiveBaseSpawn.CreatesOnLanding(rule, rule.Waves[wave], trajectory.Zone(ufo.TrajectoryPoint),
                LandingAllowed(ufo.Destination!.Position, rules.Ufos.GetRequiredValue(ufo.RuleId)),
                IsSiteConversion(ufo, mission, trajectory));
    }

    /// <summary>The bases that this tick's landings make, in the order of the flight pass.</summary>
    private string? LandingObjectiveBasesReason(CampaignTimeTrigger highest)
    {
        long work = 0;
        for (var index = 0; index < _ufos.Count; index++)
        {
            if (LandingObjectiveBaseReason(index, highest, ref work) is { } reason) return reason;
            if (EndsUfoFlightPass(index, highest)) break;
        }
        return null;
    }

    private string? LandingObjectiveBaseReason(int index, CampaignTimeTrigger highest, ref long work)
    {
        var ufo = SharedFlightAt(index, highest, out var distance);
        if (ufo.Hunting || ufo.Escorting || ufo.Status != UfoStatus.Flying || ufo.Destination is null ||
            distance > WorldGeometry.RadianSpeed(ufo.Speed)) return null;
        var mission = ForecastMission(ufo.MissionId, highest);
        if (mission.Interrupted) return null;
        var rules = campaign.Content.RuntimeRules;
        var trajectory = rules.UfoTrajectories.GetRequiredValue(ufo.TrajectoryId);
        if (!CreatesLandingBase(ufo, mission, trajectory)) return null;
        try
        {
            var position = ufo.Destination.Position;
            // MissionArea's default texture is zero, rather than the arrival texture.
            return ReserveObjectiveBase(MissionRule(mission),
                [new(position.Longitude, position.Longitude, position.Latitude, position.Latitude, 0, "")],
                highest, ref work, landing: true);
        }
        catch (InvalidDataException error) { return error.Message; }
    }

    private void CompleteBaseObjective(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule)
    {
        var rules = campaign.Content.RuntimeRules;
        var region = rules.Regions.GetRequiredValue(mission.RegionId);
        if (WorldObjectiveBaseSpawn.Select(rules, rule, region, campaign.Random) is { } selected)
            SpawnMissionAlienBase(mission, rule, selected.Deployment, selected.Position);
    }

    private AlienBaseSnapshot SpawnMissionAlienBase(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule,
        RuleHandle<AlienDeploymentRuleFamily> handle, WorldPosition raw, string pactCountry = "")
    {
        var rules = campaign.Content.RuntimeRules;
        var deployment = rules.AlienDeployments[handle].Value;
        // The mission may be one that a base sent in this tick, which no forecast sees. What a save could not hold refuses the tick.
        if (_alienBases.Count >= 100_000) throw new UnsupportedTickException(ObjectiveBasePopulationReason);
        if (deployment.HuntMissionMaxFrequency < 0) throw new UnsupportedTickException(ObjectiveBaseTimerReason);
        if (IsTargetKindMarker(deployment.MarkerName)) throw new UnsupportedTickException(ObjectiveBaseMarkerReason);
        var position = WorldPosition.Create(raw.Longitude, raw.Latitude);
        if (!position.IsNormalized) throw new UnsupportedTickException("A mission area can generate an invalid alien base position.");
        var alienBase = new AlienBaseSnapshot(AllocateMarkerId(deployment.MarkerName),
            rules.AlienDeployments.GetExternalId(handle), mission.Race, position.Longitude, position.Latitude)
        {
            PreservationKey = "alien-base:generated:" + checked(++_alienBaseBirthSequence)
                .ToString(System.Globalization.CultureInfo.InvariantCulture),
            StartMonth = campaign.MonthsPassed,
            PactCountryId = pactCountry,
            MinutesSinceLastHuntMissionGeneration = deployment.HuntMissionMaxFrequency,
        };
        _alienBases.Add(alienBase);
        if (rule.Objective != RuntimeMissionObjective.Infiltration) ScoreUfoActivity(position, rule.Points, rules);
        return alienBase;
    }
}
