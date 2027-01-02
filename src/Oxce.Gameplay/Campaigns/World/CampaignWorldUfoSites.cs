using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private bool IsSiteConversion(UfoSnapshot ufo, AlienMissionSnapshot mission, RuntimeUfoTrajectoryRule trajectory)
    {
        var rule = MissionRule(mission);
        var wave = MissionWaveIndex(ufo, mission, rule);
        return !mission.Interrupted && (uint)wave < (uint)rule.Waves.Count &&
            ufo.TrajectoryPoint + 1 < trajectory.Waypoints.Count && trajectory.Altitude(ufo.TrajectoryPoint + 1) == 0 &&
            mission.MissionSiteZoneArea != -1 && rule.Waves[wave].Objective &&
            trajectory.Zone(ufo.TrajectoryPoint) == rule.SpawnZone;
    }

    private MissionArea UfoSiteArea(UfoSnapshot ufo, AlienMissionSnapshot mission, WorldPosition landing)
    {
        var rules = campaign.Content.RuntimeRules;
        var rule = MissionRule(mission);
        var region = rules.Regions.GetRequiredValue(mission.RegionId);
        var area = SelectedMissionArea(region, rule.SpawnZone, mission.MissionSiteZoneArea);
        return rule.Waves[MissionWaveIndex(ufo, mission, rule)].ObjectiveOnTheLandingSite
            ? area with
            {
                LongitudeMinimum = landing.Longitude,
                LongitudeMaximum = landing.Longitude,
                LatitudeMinimum = landing.Latitude,
                LatitudeMaximum = landing.Latitude,
            } : area;
    }

    private UfoSnapshot ConvertUfoToSite(UfoSnapshot arrived, AlienMissionSnapshot mission, CampaignState.TimeEffects effects)
    {
        var rules = campaign.Content.RuntimeRules;
        var rule = MissionRule(mission);
        if (rule.Objective != RuntimeMissionObjective.Infiltration) ScoreUfoActivity(arrived.Position, rule.Points, rules);
        var wave = rule.Waves[MissionWaveIndex(arrived, mission, rule)] with { Deployment = null };
        var area = UfoSiteArea(arrived, mission, arrived.Position);
        var selected = SelectSiteDeployment(wave, rule, area);
        if (selected is { } handle)
        {
            var deployment = rules.AlienDeployments[handle].Value;
            var position = WorldPosition.Create(
                WorldGeometry.RandomDouble(campaign.Random, area.LongitudeMinimum, area.LongitudeMaximum),
                WorldGeometry.RandomDouble(campaign.Random, area.LatitudeMinimum, area.LatitudeMaximum));
            var (id, seconds) = SiteIdentityAndTimer(deployment);
            var custom = rules.Ufos.GetRequiredValue(arrived.RuleId).StatsForRace(mission.Race).MissionCustomDeployment;
            _sites.Add(new MissionSiteSnapshot(id, mission.RuleId, rules.AlienDeployments.GetExternalId(handle),
                mission.Race, position.Longitude, position.Latitude, seconds)
            {
                Texture = area.Texture,
                City = area.Name,
                Detected = true,
                CustomDeploymentId = rules.AlienDeployments.TryGet(custom, out _) ? custom : string.Empty,
                UfoUniqueId = rule.RespawnUfoAfterSiteDespawn ? arrived.UniqueId : 0,
            });
            TransferUfoSiteFollowers(arrived, _sites[^1], rule.RespawnUfoAfterSiteDespawn);
            effects.Notify(new MissionSiteDetected(id, deployment.MarkerName) { Sound = deployment.AlertSound });
            if (rule.RespawnUfoAfterSiteDespawn) return arrived with { Status = UfoStatus.IgnoreMe };
        }
        return arrived with { Status = UfoStatus.Destroyed };
    }
}
