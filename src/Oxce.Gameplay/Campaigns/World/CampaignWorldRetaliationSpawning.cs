using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private List<CampaignState.BaseState> RetaliationCandidates(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule)
    {
        var rules = campaign.Content.RuntimeRules;
        var region = rules.Regions.GetRequiredValue(mission.RegionId);
        return WorldRetaliation.Candidates(campaign.BaseStates, region, rule.Objective,
            rule.SkipScoutingPhase, rule.MultiUfoRetaliation,
            static owner => new(owner.Longitude, owner.Latitude), static owner => owner.RetaliationTarget);
    }

    private bool HasRetaliationTarget(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule)
    {
        if (rule.Objective is not (RuntimeMissionObjective.Retaliation or RuntimeMissionObjective.InstantRetaliation)) return false;
        var rules = campaign.Content.RuntimeRules;
        var region = rules.Regions.GetRequiredValue(mission.RegionId);
        foreach (var owner in campaign.BaseStates)
            if ((rule.Objective != RuntimeMissionObjective.Retaliation || rule.SkipScoutingPhase || owner.RetaliationTarget) &&
                WorldGeometry.InsideRegion(region, new(owner.Longitude, owner.Latitude))) return true;
        return false;
    }

    /// <summary>
    /// The wave that spawnUfo plays: an assault flies the assault run in place of the wave's own path, and with the mission's own
    /// UFO if it names one. What the reference reads of an assault without a check refuses the tick.
    /// </summary>
    private RuntimeMissionWave SpawnWave(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule)
    {
        var wave = rule.Waves[mission.NextWave];
        if (!HasRetaliationTarget(mission, rule)) return wave;
        if ((rule.SpawnUfo ?? wave.Ufo) is null) throw new UnsupportedTickException("Retaliation assault spawning requires a UFO rule.");
        var paths = campaign.Content.RuntimeRules.UfoTrajectories;
        // The wave's own path gives the place of birth; think reads it before spawnUfo.
        if (wave.Trajectory is not { } source || paths[source].Value.Waypoints.Count == 0)
            throw new UnsupportedTickException("Retaliation assault spawning requires a source trajectory.");
        if (!paths.TryGet(RuntimeUfoTrajectoryRule.RetaliationAssaultRun, out var assault) || paths[assault].Value.Waypoints.Count == 0)
            throw new UnsupportedTickException("Retaliation assault spawning requires the assault trajectory.");
        // The reference's defect (ADR 0045, S17a): the assault branch of spawnUfo never sets the ground timer. One born crashed needs none.
        if (paths[assault].Value.Altitude(0) == 0 &&
            campaign.Content.RuntimeRules.Ufos[(rule.SpawnUfo ?? wave.Ufo)!.Value].Value.StatsForRace(mission.Race).DamageMaximum > 0)
            throw new UnsupportedTickException("The retaliation assault trajectory starts on the ground, where the reference sets no ground timer.");
        return wave with
        {
            UfoType = rule.SpawnUfo is null ? wave.UfoType : rule.SpawnUfoId,
            Ufo = rule.SpawnUfo ?? wave.Ufo,
            TrajectoryId = RuntimeUfoTrajectoryRule.RetaliationAssaultRun,
            Trajectory = assault,
            HunterKillerPercentage = 0,
            HuntMode = 0,
            HuntBehavior = 0,
            Escort = false,
        };
    }

    private WorldPosition RetaliationSpawnPosition(AlienMissionSnapshot mission, RuntimeMissionWave original,
        RuntimeRegionRule region, RuntimeUfoRule ufo)
    {
        var trajectory = campaign.Content.RuntimeRules.UfoTrajectories[original.Trajectory!.Value].Value;
        return NormalizeWaypoint(trajectory.Altitude(0) == 0
            ? WorldGeometry.LandPoint(region, campaign.Content.RuntimeRules.Campaign.Globe,
                trajectory.Zone(0), ufo.FakeWaterLandingChance, campaign.Random)
            : WorldGeometry.RandomPoint(region, trajectory.Zone(0), -1, campaign.Random));
    }

    private bool InstantRetaliationWithoutTarget(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule) =>
        rule.Objective == RuntimeMissionObjective.InstantRetaliation && RetaliationCandidates(mission, rule).Count == 0;
}
