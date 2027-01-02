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
        // What a save could not hold refuses the tick.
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
