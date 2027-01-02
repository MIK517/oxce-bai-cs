using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private bool IsDirectSiteWave(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule)
    {
        var wave = rule.Waves[mission.NextWave];
        return !HasRetaliationTarget(mission, rule) &&
            wave.Ufo is null && !SuppressedSupplyWave(mission, rule, wave) &&
            (rule.Objective == RuntimeMissionObjective.Site && wave.Objective || wave.Deployment is { } deployment &&
             campaign.Content.RuntimeRules.AlienDeployments[deployment].Value.MarkerName.Length != 0);
    }

    private IReadOnlyList<MissionArea> DirectSiteAreas(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule)
    {
        var wave = rule.Waves[mission.NextWave];
        var rules = campaign.Content.RuntimeRules;
        var trajectory = rules.UfoTrajectories[wave.Trajectory!.Value].Value;
        var region = rules.Regions.GetRequiredValue(mission.RegionId);
        var zone = rule.SpawnZone == -1 ? trajectory.Zone(0) : rule.SpawnZone;
        var areas = WorldGeometry.MissionAreas(region, zone);
        if (mission.MissionSiteZoneArea == -1) return areas;
        if ((uint)mission.MissionSiteZoneArea >= (uint)areas.Count)
            throw new InvalidDataException("Direct mission site area is outside its spawn zone.");
        return [areas[mission.MissionSiteZoneArea]];
    }

    // A marker that is another kind of target's type name: Craft::load reads a saved destination of that type as a base,
    // a UFO or a waypoint, or renames STR_ALIEN_TERROR to STR_TERROR_SITE, so a target with it cannot be reloaded (ADR 0045).
    private static bool IsTargetKindMarker(string name) =>
        name is WorldTargetReference.UfoType or WorldTargetReference.WaypointType or WorldTargetReference.BaseType or "STR_ALIEN_TERROR";

    private const string SiteTargetKindMarkerReason = "Mission site marker is another kind of target's type name.";
    private const string SiteDurationReason = "Mission site duration is outside the supported range.";
    private const string DirectSiteWaveReason = "Direct mission site wave counters or trajectory are invalid.";
    private const string MissionSitePopulationReason = "World mission site population exceeds the supported limit.";
    private const string MissionSiteWeightsReason = "Mission site deployment or despawn event weights exceed the supported range.";
    private const int MaximumMissionSites = 100_000;

    private void SpawnDirectSite(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule)
    {
        var wave = rule.Waves[mission.NextWave];
        var areas = DirectSiteAreas(mission, rule);
        var area = areas[mission.MissionSiteZoneArea == -1 ? campaign.Random.NextInclusive(0, areas.Count - 1) : 0];
        if (wave.ObjectiveOnXcomBase)
        {
            var bases = DirectSiteBases(mission);
            if (bases.Count == 0) return;
            var owner = bases[bases.Count == 1 ? 0 : campaign.Random.NextInclusive(0, bases.Count - 1)];
            area = area with
            {
                LongitudeMinimum = owner.Longitude,
                LongitudeMaximum = owner.Longitude,
                LatitudeMinimum = owner.Latitude,
                LatitudeMaximum = owner.Latitude,
                Name = string.Empty,
            };
        }
        var rules = campaign.Content.RuntimeRules;
        var selected = SelectSiteDeployment(wave, rule, area);
        if (selected is not { } handle) return;
        var deployment = rules.AlienDeployments[handle].Value;
        var longitude = WorldGeometry.RandomDouble(campaign.Random, area.LongitudeMinimum, area.LongitudeMaximum);
        var latitude = WorldGeometry.RandomDouble(campaign.Random, area.LatitudeMinimum, area.LatitudeMaximum);
        var position = WorldPosition.Create(longitude, latitude);
        var (id, seconds) = SiteIdentityAndTimer(deployment);
        _sites.Add(new MissionSiteSnapshot(id, mission.RuleId, rules.AlienDeployments.GetExternalId(handle),
            mission.Race, position.Longitude, position.Latitude, seconds)
        {
            Texture = area.Texture,
            City = area.Name,
        });
    }

    private RuleHandle<AlienDeploymentRuleFamily>? SelectSiteDeployment(
        RuntimeMissionWave wave, RuntimeAlienMissionRule rule, MissionArea area)
    {
        var rules = campaign.Content.RuntimeRules;
        if (wave.Deployment is { } explicitDeployment) return explicitDeployment;
        if (rules.AlienDeployments.TryGet(rule.SiteTypeId, out var missionDeployment)) return missionDeployment;
        if (!rules.Campaign.Globe.Textures.TryGetValue(area.Texture, out var texture))
            throw new InvalidDataException($"Mission site texture {area.Texture} does not exist.");
        var weights = texture.Deployments;
        var id = weights.Count == 1 ? weights.First().Key :
            WorldAlienMissionGeneration.Choose(weights, campaign.Random, MissionSiteWeightsReason);
        if (id.Length == 0 || id == "\0") return null;
        return rules.AlienDeployments.TryGet(id, out var deployment) ? deployment
            : throw new InvalidDataException($"Mission site deployment {id} does not exist.");
    }

    /// <summary>
    /// <c>AlienMission::spawnMissionSite</c>'s number and timer of a new site, drawn in that order, with what the port refuses of
    /// a site that would be born: a marker that no save can name, a duration out of range and more sites than a save may hold.
    /// </summary>
    private (int Id, int Seconds) SiteIdentityAndTimer(RuntimeAlienDeploymentRule deployment)
    {
        if (_sites.Count >= MaximumMissionSites) throw new UnsupportedTickException(MissionSitePopulationReason);
        if (IsTargetKindMarker(deployment.MarkerName)) throw new UnsupportedTickException(SiteTargetKindMarkerReason);
        if (deployment.DurationMinimum < 0 || deployment.DurationMaximum < deployment.DurationMinimum ||
            deployment.DurationMaximum > int.MaxValue / 3600)
            throw new UnsupportedTickException(SiteDurationReason);
        var id = AllocateMarkerId(deployment.MarkerName);
        return (id, campaign.Random.NextInclusive(deployment.DurationMinimum, deployment.DurationMaximum) * 3600);
    }

    private List<CampaignState.BaseState> DirectSiteBases(AlienMissionSnapshot mission)
    {
        var rules = campaign.Content.RuntimeRules;
        var region = rules.Regions.GetRequiredValue(mission.RegionId);
        var rule = MissionRule(mission);
        if (rule.Objective is RuntimeMissionObjective.Retaliation or RuntimeMissionObjective.InstantRetaliation)
            return WorldRetaliation.Candidates(campaign.BaseStates, region, rule.Objective,
                false, rule.MultiUfoRetaliation,
                static owner => new(owner.Longitude, owner.Latitude), static owner => owner.RetaliationTarget);
        var result = new List<CampaignState.BaseState>();
        foreach (var owner in campaign.BaseStates)
            if (WorldGeometry.InsideRegion(region, new(owner.Longitude, owner.Latitude))) result.Add(owner);
        return result;
    }
}
