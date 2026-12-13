using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private const string GeneratedWaveBoundary = "Immediate generated mission waves require creation-tick lifecycle forecasts.";

    /// <summary>
    /// A generated mission's wave the forecast cannot follow. The reference spawns it, and so does the execution when
    /// <see cref="CanRunOrdinaryUfoWave"/> holds, on a shadow (S15e); otherwise the boundary refuses as before.
    /// </summary>
    private string? GeneratedWaveUnproven(AlienMissionSnapshot step, RuntimeAlienMissionRule rule) =>
        CanRunOrdinaryUfoWave(step, rule) ? MarkUfoWave(GeneratedWaveBoundary) : OrdinaryWaveRefusal(step, rule, GeneratedWaveBoundary);

    private string? PrepareHuntingGeneratedWaveForecasts(CampaignTimeTrigger highest, IReadOnlySet<string>? research)
    {
        if (highest < CampaignTimeTrigger.TenMinutes) return null;
        long work = 0;
        _pass.CollectHuntingGeneratedWaves = true;
        try
        {
            foreach (var source in _alienBases)
            {
                if (++work > MaximumWorldWork) return AlienBaseWorkReason;
                if (highest >= CampaignTimeTrigger.OneDay && BaseDestroyedAfterDailyResearch(source, research)) continue;
                if (AlienBaseHuntingReason(source, AlienBaseRule(source), highest, ref work, out _) is { } reason) return reason;
            }
            return null;
        }
        finally { _pass.CollectHuntingGeneratedWaves = false; }
    }

    private string? PrepareDailyGeneratedWaveForecasts(CampaignTimeTrigger highest, IReadOnlySet<string>? research)
    {
        if (highest < CampaignTimeTrigger.OneDay) return null;
        long work = 0;
        foreach (var source in _alienBases)
        {
            if (++work > MaximumWorldWork) return AlienBaseWorkReason;
            if (BaseDestroyedAfterDailyResearch(source, research)) continue;
            var deployment = AlienBaseRule(source);
            if (source.GenMissionCount >= deployment.GenMissionLimit || deployment.GenMissionFrequency <= 0) continue;
            foreach (var choice in deployment.GenMission)
            {
                if (++work > MaximumWorldWork) return AlienBaseWorkReason;
                if (choice.Value == 0 || choice.Key.Length == 0 ||
                    !campaign.Content.RuntimeRules.AlienMissions.TryGet(choice.Key, out var handle)) continue;
                var rule = campaign.Content.RuntimeRules.AlienMissions[handle].Value;
                if (rule.Waves.Count == 0 || rule.Waves[0].SpawnTimer / 30 / 2 > 1 ||
                    rule.Objective is not (RuntimeMissionObjective.Score or RuntimeMissionObjective.Supply or RuntimeMissionObjective.Site or
                        RuntimeMissionObjective.Base or RuntimeMissionObjective.Infiltration or RuntimeMissionObjective.Retaliation or
                        RuntimeMissionObjective.InstantRetaliation)) continue;
                work += rule.Waves.Count;
                if (work > MaximumWorldWork) return AlienBaseWorkReason;
                if (!HasGeneratedCreationWave(rule)) continue;
                try
                {
                    if (AlienBaseGenerationReason(source, deployment, rule, ref work, choice.Key,
                        forecastImmediate: true) is { } reason) return reason;
                }
                catch (InvalidDataException error) { return error.Message; }
                catch (OverflowException) { return "Immediate generated mission fields exceed the supported range."; }
            }
        }
        return null;
    }

    private string? CollectGeneratedWaveForecasts(AlienBaseSnapshot source, RuntimeAlienDeploymentRule deployment,
        RuntimeAlienMissionRule rule, string missionId, string region, bool hunting, ref long work)
    {
        work += _alienBases.Count;
        if (work > MaximumWorldWork) return AlienBaseWorkReason;
        var matches = 0;
        foreach (var other in _alienBases)
            if (other.Id == source.Id && MarkerName(other.DeploymentId) == deployment.MarkerName) matches++;
        if (matches != 1) return "Immediate generated mission source identity is ambiguous.";
        var fromBase = hunting ? deployment.HuntMissionRaceFromAlienBase : deployment.GenMissionRaceFromAlienBase;
        var races = new List<string>();
        if (fromBase || !rule.HasRaceWeights) races.Add(source.Race);
        else
        {
            var weights = WorldAlienMissionGeneration.WeightsAt(rule.RaceWeights, unchecked((ulong)campaign.MonthsPassed), race: true);
            work += weights.Count;
            if (work > MaximumWorldWork) return AlienBaseWorkReason;
            foreach (var choice in weights)
                if (choice.Value != 0) races.Add(choice.Key);
        }
        // generateRace returns the empty string before its first timeline entry
        // (or for an empty weighted set). The UFO uses unmodified base stats;
        // AlienMission::load applies the reference interruption/race repair later.
        if (races.Count == 0) races.Add(string.Empty);
        foreach (var race in races)
        {
            if (++work > MaximumWorldWork) return AlienBaseWorkReason;
            // Zero is a private candidate identity, never allocated or persisted.
            // Generated missions have not existed during daily interruption.
            var initial = new AlienMissionSnapshot(0, missionId, region, race, 0, 0, 30, 0, -1)
            { AlienBase = new(WorldTargetKind.AlienBase, deployment.MarkerName, source.Id, source.Longitude, source.Latitude) };
            var consumesArea = false;
            foreach (var step in DueWaveSteps(initial, rule))
            {
                if (++work > MaximumWorldWork) return AlienBaseWorkReason;
                var wave = rule.Waves[step.NextWave];
                if (rule.Objective != RuntimeMissionObjective.Site || !wave.Objective) continue;
                consumesArea = true;
            }
            var areaCount = consumesArea
                ? campaign.Content.RuntimeRules.Regions[campaign.Content.RuntimeRules.Regions.GetRequired(region)]
                    .Value.MissionZones[rule.SpawnZone].Areas.Count : 0;
            if (areaCount > 256) return "Immediate generated site areas exceed the supported limit.";
            for (var area = 0; area < Math.Max(1, areaCount); area++)
            {
                var candidate = initial with { MissionSiteZoneArea = areaCount == 0 ? -1 : area };
                foreach (var step in DueWaveSteps(candidate, rule))
                {
                    if (++work > MaximumWorldWork) return AlienBaseWorkReason;
                    if (RetaliationWaveReason(step, rule, ref work) is { } retaliationReason) return retaliationReason;
                    var wave = SpawnWave(step, rule);
                    if (CanAdvanceNoObjectWave(step, rule)) continue;
                    if (IsDirectSiteWave(step, rule))
                    {
                        continue;
                    }
                    if (wave.Ufo is null || wave.Trajectory is not { } trajectory) return GeneratedWaveBoundary;
                    var path = campaign.Content.RuntimeRules.UfoTrajectories[trajectory].Value;
                    if (path.Waypoints.Count > 1 && path.Altitude(0) != 0 && path.Altitude(1) == 0)
                    {
                        var regionRule = campaign.Content.RuntimeRules.Regions[
                            campaign.Content.RuntimeRules.Regions.GetRequired(region)].Value;
                        if (!TryOrdinarySpawnPositions(step, rule, path, regionRule, out var origins) ||
                            !TryOrdinarySpawnDestinations(step, rule, path, regionRule, out var destinations))
                        {
                            if (GeneratedWaveUnproven(step, rule) is { } unproven) return unproven;
                            continue;
                        }
                        work += (long)origins.Count * destinations.Count;
                        if (work > MaximumWorldWork) return AlienBaseWorkReason;
                        if (TryNewbornInitialSpeed(path, campaign.Content.RuntimeRules.Ufos[wave.Ufo.Value].Value
                                .StatsForRace(step.Race).SpeedMaximum, out var speed) && FirstWaypointReachable(origins, destinations, speed))
                        {
                            work += NewbornLandingGeometryWork(destinations);
                            if (work > MaximumWorldWork) return AlienBaseWorkReason;
                        }
                    }
                    if (path.Waypoints.Count == 0) return GeneratedWaveBoundary;
                    if (!CanSpawnOrdinaryUfoWave(step, rule, requireHuntingForecast: false) &&
                        GeneratedWaveUnproven(step, rule) is { } unprovenWave) return unprovenWave;
                }
                (_pass.GeneratedWaveMissions ??= []).Add((candidate, hunting));
            }
        }
        return null;
    }

    private bool HasGeneratedCreationWave(RuntimeAlienMissionRule rule) =>
        rule.Objective is RuntimeMissionObjective.Base or RuntimeMissionObjective.Infiltration or
            RuntimeMissionObjective.Retaliation or RuntimeMissionObjective.InstantRetaliation ||
        rule.Waves.Any(wave => wave.Ufo is not null ||
        rule.Objective == RuntimeMissionObjective.Site && wave.Objective || wave.Deployment is { } deployment &&
        campaign.Content.RuntimeRules.AlienDeployments[deployment].Value.MarkerName.Length != 0);

    private MissionWaveForecastEnumerable MissionWaveForecasts(CampaignTimeTrigger highest,
        IReadOnlySet<string>? research, bool includeHunting = true) => new(this, highest, research, includeHunting);

    // This caller is reached by empty-world five-second ticks too. Keep the
    // composite traversal on the stack rather than allocating a yield iterator.
    private readonly struct MissionWaveForecastEnumerable(CampaignWorld world, CampaignTimeTrigger highest,
        IReadOnlySet<string>? research, bool includeHunting)
    {
        public Enumerator GetEnumerator() => new(world, highest, research, includeHunting);

        public struct Enumerator(CampaignWorld world, CampaignTimeTrigger highest,
            IReadOnlySet<string>? research, bool includeHunting)
        {
            private int _savedIndex = -1;
            private int _birthIndex = -1;
            public (AlienMissionSnapshot Mission, bool Generated, bool Hunting) Current { get; private set; }

            public bool MoveNext()
            {
                if (highest >= CampaignTimeTrigger.ThirtyMinutes && ++_savedIndex < world._missions.Count)
                {
                    Current = (world.MissionAfterDailyResearch(world._missions[_savedIndex], research), false, false);
                    return true;
                }
                if (world._pass.GeneratedWaveMissions is not { } births) return false;
                while (++_birthIndex < births.Count)
                {
                    var birth = births[_birthIndex];
                    if (!includeHunting && birth.Hunting) continue;
                    Current = (birth.Mission, true, birth.Hunting);
                    return true;
                }
                return false;
            }
        }
    }
}
