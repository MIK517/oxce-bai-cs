using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private void AdvanceAlienBaseHunting(CampaignState.TimeEffects _)
    {
        // The native range-for retains its original end: bases appended by a
        // generated mission are first considered by the next hunting caller.
        var count = _alienBases.Count;
        for (var index = 0; index < count; index++)
        {
            var alienBase = _alienBases[index];
            var deployment = AlienBaseRule(alienBase);
            if (deployment.BaseDetectionRange <= 0) continue;
            var timer = checked(alienBase.MinutesSinceLastHuntMissionGeneration + 10);
            _alienBases[index] = alienBase with { MinutesSinceLastHuntMissionGeneration = timer };
            if (timer < deployment.HuntMissionMaxFrequency) continue;
            var started = false;
            foreach (var owner in campaign.BaseStates)
            {
                foreach (var craft in owner.Crafts)
                {
                    var state = craft.Logistics;
                    var rule = campaign.Content.RuntimeRules.Crafts[craft.Rule].Value;
                    if (!WorldAlienBaseHunting.Eligible(state, rule.Undetectable,
                            CraftLogistics.EffectiveDamageMaximum(state, rule, campaign.Content.RuntimeRules),
                            alienBase.Position, deployment.BaseDetectionRange) || !Percent(deployment.BaseDetectionChance)) continue;
                    var mission = WorldAlienMissionGeneration.Choose(WorldAlienBaseHunting.Weights(deployment.HuntMissions,
                        unchecked((ulong)campaign.MonthsPassed)), campaign.Random);
                    if (mission.Length != 0)
                    {
                        GenerateHuntingMission(alienBase, deployment, mission);
                        _alienBases[index] = _alienBases[index] with { MinutesSinceLastHuntMissionGeneration = 0 };
                        started = true;
                        break;
                    }
                    // Empty choices do not reset the timer or break the craft loop.
                }
                if (started) break;
            }
        }
    }

    /// <summary>
    /// What a mission needs of the base that sends it: room in the list, and to be the first base of its marker and id, as a
    /// mission names its base by these and <c>AlienMission::load</c> takes the first match (ADR 0045).
    /// </summary>
    private void RequireGeneratedMissionSource(AlienBaseSnapshot source, RuntimeAlienDeploymentRule deployment)
    {
        if (_missions.Count >= 100_000) throw new UnsupportedTickException(StrategicLimitReasons.AlienMissionIdsOrPopulationLimit);
        // A save holds no two bases of one deployment and id.
        foreach (var other in _alienBases)
            if (other.Id == source.Id && MarkerName(other.DeploymentId) == deployment.MarkerName)
            {
                if (other.DeploymentId == source.DeploymentId) return;
                throw new UnsupportedTickException("Immediate generated mission source identity is ambiguous.");
            }
    }

    private void GenerateHuntingMission(AlienBaseSnapshot source, RuntimeAlienDeploymentRule deployment, string missionName)
    {
        var rules = campaign.Content.RuntimeRules;
        // Mod::getAlienMission throws for a mission that no rule defines; a mission without waves reads past its wave list (ADR 0045).
        if (!rules.AlienMissions.TryGet(missionName, out var handle))
            throw new UnsupportedTickException("Alien base hunting references an undefined mission.");
        var rule = rules.AlienMissions[handle].Value;
        if (!Enum.IsDefined(rule.Objective) || !Enum.IsDefined(rule.OperationType) || rule.Waves.Count == 0)
            throw new UnsupportedTickException("Alien base hunting requires a valid mission and first wave.");
        RequireGeneratedMissionSource(source, deployment);
        var regionId = LocateGenerationRegion(source.Position) ??
            throw new UnsupportedTickException("Alien base hunting cannot locate its source region.");
        var region = rules.Regions.GetRequiredValue(regionId);
        if (region.MissionRegionId.Length != 0)
        {
            if (region.MissionRegion is not { } remap)
                throw new UnsupportedTickException("Alien base hunting references an undefined fallback region.");
            region = rules.Regions[remap].Value;
            regionId = rules.Regions.GetExternalId(remap);
        }
        if (rule.Objective == RuntimeMissionObjective.Site && (uint)rule.SpawnZone >= (uint)region.MissionZones.Count)
            throw new UnsupportedTickException("Alien base hunting site mission has an invalid spawn zone.");
        var id = AllocateMissionId();
        var race = !deployment.HuntMissionRaceFromAlienBase && rule.HasRaceWeights
            ? WorldAlienMissionGeneration.Choose(WorldAlienMissionGeneration.WeightsAt(rule.RaceWeights,
                unchecked((ulong)campaign.MonthsPassed), race: true), campaign.Random) : source.Race;
        var area = -1;
        if (rule.Objective == RuntimeMissionObjective.Site)
        {
            var areas = region.MissionZones[rule.SpawnZone].Areas;
            if (areas.Count != 0) area = campaign.Random.NextInclusive(0, areas.Count - 1);
        }
        var countdown = WorldTrajectory.SpawnCountdown(checked((int)rule.Waves[0].SpawnTimer), campaign.Random);
        var created = new AlienMissionSnapshot(id, missionName, regionId, race, 0, 0, countdown, 0, area)
        { AlienBase = new(WorldTargetKind.AlienBase, deployment.MarkerName, source.Id, source.Longitude, source.Latitude) };
        var index = _missions.Count;
        _missions.Add(created);
        _missions[index] = ThinkMission(created, rule, index);
    }
}

/// <summary>Reference baseHunting craft eligibility and generateHuntMission reverse timeline.</summary>
internal static class WorldAlienBaseHunting
{
    public static bool Eligible(CraftLogisticsState state, bool undetectable, long damageMaximum,
        WorldPosition alienBase, int range) => state.Status == "STR_OUT" && state.Damage < damageMaximum &&
        !undetectable && !state.LowFuel && !state.MissionComplete &&
        WorldGeometry.Distance(new(state.Longitude, state.Latitude), alienBase) < WorldGeometry.Nautical(range);

    public static IReadOnlyDictionary<string, ulong> Weights(IReadOnlyList<RuntimeWeightedTimeline> timeline, ulong month)
    {
        for (var index = timeline.Count - 1; index >= 0; index--)
            if (month >= timeline[index].FirstMonth) return timeline[index].Weights;
        throw new InvalidDataException("Alien base hunting timeline has no entry for the current month.");
    }
}
