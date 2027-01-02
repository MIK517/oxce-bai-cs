using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private string? LocateGenerationRegion(WorldPosition position)
    {
        var rules = campaign.Content.RuntimeRules;
        foreach (var state in campaign.RegionStates)
            if (WorldGeometry.InsideRegion(rules.Regions[state.Rule].Value, position)) return rules.Regions[state.Rule].Id;
        return null;
    }

    private void GenerateAlienBaseMission(int index)
    {
        var alienBase = _alienBases[index];
        var deployment = AlienBaseRule(alienBase);
        var missionName = WorldAlienMissionGeneration.Choose(deployment.GenMission, campaign.Random);
        if (missionName.Length == 0) return;
        var rules = campaign.Content.RuntimeRules;
        // GenerateSupplyMission throws for a mission that no rule defines, whatever the limit and the frequency say.
        if (!rules.AlienMissions.TryGet(missionName, out var handle))
            throw new UnsupportedTickException("Alien base generation references an undefined alien mission.");
        if (alienBase.GenMissionCount >= deployment.GenMissionLimit || !Percent(deployment.GenMissionFrequency)) return;
        var rule = rules.AlienMissions[handle].Value;
        // AlienMission::start reads the first wave unchecked (ADR 0045).
        if (!Enum.IsDefined(rule.Objective) || !Enum.IsDefined(rule.OperationType) || rule.Waves.Count == 0)
            throw new UnsupportedTickException("Alien base generation requires a valid mission objective, operation and first wave.");
        RequireGeneratedMissionSource(alienBase, deployment);
        string regionId;
        if (Percent(rule.TargetBaseOdds))
        {
            // The reference locates every base before it draws one, and reads each region unchecked.
            if (campaign.BaseStates.Count == 0) throw new UnsupportedTickException("Alien base mission has no player base to target.");
            var regions = new List<string>();
            foreach (var owner in campaign.BaseStates)
                regions.Add(LocateGenerationRegion(new(owner.Longitude, owner.Latitude)) ??
                    throw new UnsupportedTickException("Alien base mission cannot locate a player base region."));
            regionId = regions[campaign.Random.NextInclusive(0, regions.Count - 1)];
        }
        else if (rule.HasRegionWeights)
        {
            regionId = WorldAlienMissionGeneration.Choose(WorldAlienMissionGeneration.WeightsAt(rule.RegionWeights,
                unchecked((ulong)campaign.MonthsPassed), race: false), campaign.Random);
            if (regionId.Length == 0) throw new UnsupportedTickException("Alien base mission selects an empty region.");
        }
        else
            regionId = LocateGenerationRegion(alienBase.Position) ??
                throw new UnsupportedTickException("Alien base mission cannot locate its source base region.");
        if (!rules.Regions.TryGet(regionId, out var regionHandle))
            throw new UnsupportedTickException("Alien base mission references an undefined region.");
        var region = rules.Regions[regionHandle].Value;
        // setRegion follows exactly one missionRegion.
        if (region.MissionRegionId.Length != 0)
        {
            if (region.MissionRegion is not { } fallback)
                throw new UnsupportedTickException("Alien base mission references an undefined fallback region.");
            region = rules.Regions[fallback].Value;
            regionId = rules.Regions.GetExternalId(fallback);
        }
        if (rule.Objective == RuntimeMissionObjective.Site && (uint)rule.SpawnZone >= (uint)region.MissionZones.Count)
            throw new UnsupportedTickException("Alien base site mission has an invalid spawn zone.");
        var id = AllocateMissionId();
        var race = !deployment.GenMissionRaceFromAlienBase && rule.HasRaceWeights
            ? WorldAlienMissionGeneration.Choose(WorldAlienMissionGeneration.WeightsAt(rule.RaceWeights,
                unchecked((ulong)campaign.MonthsPassed), race: true), campaign.Random)
            : alienBase.Race;
        var area = -1;
        if (rule.Objective == RuntimeMissionObjective.Site)
        {
            var areas = region.MissionZones[rule.SpawnZone].Areas;
            if (areas.Count != 0) area = campaign.Random.NextInclusive(0, areas.Count - 1);
        }
        var countdown = WorldTrajectory.SpawnCountdown(checked((int)rule.Waves[0].SpawnTimer), campaign.Random);
        _alienBases[index] = alienBase with { GenMissionCount = checked(alienBase.GenMissionCount + 1) };
        _missions.Add(new AlienMissionSnapshot(id, missionName, regionId, race, 0, 0, countdown, 0, area)
        {
            AlienBase = new(WorldTargetKind.AlienBase, deployment.MarkerName, alienBase.Id,
                alienBase.Longitude, alienBase.Latitude),
        });
    }
}
