using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private const string OperationBaseAmbiguousReason = "Mission operation base identity is ambiguous.";
    private const string OperationBaseDeploymentReason = "Mission operation references an unavailable alien base deployment.";

    /// <summary>Whether the mission can bind any base that its start may draw: the debriefing's proof, as its outcomes draw anew.</summary>
    private string? MissionOperationReason(RuntimeAlienMissionRule rule, string selectedRegion)
    {
        if (rule.OperationType is RuntimeMissionOperationType.Space or RuntimeMissionOperationType.RegionNewBase) return null;
        var candidates = MissionOperationBases(rule, selectedRegion).ToArray();
        var identities = new HashSet<(string Marker, int Id)>();
        var duplicates = new HashSet<(string Marker, int Id)>();
        foreach (var candidate in _alienBases)
            if (!identities.Add((MarkerName(candidate.DeploymentId), candidate.Id)))
                duplicates.Add((MarkerName(candidate.DeploymentId), candidate.Id));
        foreach (var candidate in candidates)
            if (duplicates.Contains((MarkerName(candidate.DeploymentId), candidate.Id)))
                return OperationBaseAmbiguousReason;
        return null;
    }

    private IEnumerable<AlienBaseSnapshot> MissionOperationBases(RuntimeAlienMissionRule rule, string selectedRegion)
    {
        var regions = campaign.Content.RuntimeRules.Regions;
        var region = regions.GetRequiredValue(selectedRegion);
        if (region.MissionRegion is { } remap) region = regions[remap].Value;
        var regional = rule.OperationType is RuntimeMissionOperationType.RegionExistingBase or
            RuntimeMissionOperationType.RegionNewBaseIfNecessary;
        return regional ? _alienBases.Where(candidate => WorldGeometry.InsideRegion(region, candidate.Position)) : _alienBases;
    }

    private AlienMissionSnapshot InitializeMissionOperation(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule)
    {
        if (rule.OperationType == RuntimeMissionOperationType.Space || mission.AlienBase is not null) return mission;
        var (selected, spawn) = PlanMissionOperation(mission, rule);
        if (selected is not null)
        {
            if (!FirstOfItsNumber(selected, _alienBases)) throw new UnsupportedTickException(OperationBaseAmbiguousReason);
            var marker = MarkerName(selected.DeploymentId);
            return mission with { AlienBase = new(WorldTargetKind.AlienBase, marker, selected.Id, selected.Longitude, selected.Latitude) };
        }
        if (spawn is not { } point) return mission with { Interrupted = true };
        var deployment = campaign.Content.RuntimeRules.AlienDeployments[rule.OperationBaseType!.Value].Value;
        var alienBase = SpawnMissionAlienBase(mission, rule, rule.OperationBaseType!.Value, point);
        return mission with
        {
            AlienBase = new(WorldTargetKind.AlienBase, deployment.MarkerName, alienBase.Id,
                alienBase.Position.Longitude, alienBase.Position.Latitude),
        };
    }

    /// <summary>The mission names its base by marker and id, of which AlienMission::load takes the first match (ADR 0045).</summary>
    private bool FirstOfItsNumber(AlienBaseSnapshot selected, IEnumerable<AlienBaseSnapshot> bases)
    {
        var marker = MarkerName(selected.DeploymentId);
        return ReferenceEquals(bases.First(other => other.Id == selected.Id && MarkerName(other.DeploymentId) == marker), selected);
    }

    /// <summary>AlienMission::start: the types for the whole Earth read the region only where they make a new base.</summary>
    private static bool OperationReadsRegion(RuntimeAlienMissionRule rule, int alienBases) => rule.OperationType switch
    {
        RuntimeMissionOperationType.Space or RuntimeMissionOperationType.EarthExistingBase => false,
        RuntimeMissionOperationType.EarthNewBase or RuntimeMissionOperationType.EarthNewBaseIfNecessary => alienBases == 0,
        _ => true,
    };

    /// <summary>
    /// AlienMission::start's operation base, with every random draw but no change: an existing base chosen
    /// from the candidates, or the point a new base would be spawned at; neither means the mission is
    /// interrupted. <paramref name="born"/> are the bases that a forecast's step has made so far.
    /// </summary>
    private (AlienBaseSnapshot? Selected, WorldPosition? Spawn) PlanMissionOperation(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule,
        IReadOnlyList<AlienBaseSnapshot>? born = null)
    {
        // setRegion has already followed one remap. Avoid following a second one.
        var rules = campaign.Content.RuntimeRules;
        var regional = rule.OperationType is RuntimeMissionOperationType.RegionExistingBase or
            RuntimeMissionOperationType.RegionNewBaseIfNecessary;
        IEnumerable<AlienBaseSnapshot> bases = born is null ? _alienBases : _alienBases.Concat(born);
        var candidates = rule.OperationType == RuntimeMissionOperationType.RegionNewBase ? [] :
            (regional ? bases.Where(candidate => WorldGeometry.InsideRegion(rules.Regions.GetRequiredValue(mission.RegionId), candidate.Position)) : bases).ToArray();
        if (candidates.Length != 0) return (candidates[campaign.Random.NextInclusive(0, candidates.Length - 1)], null);
        if (rule.OperationType is RuntimeMissionOperationType.RegionExistingBase or RuntimeMissionOperationType.EarthExistingBase)
            return (null, null);
        // Mod::getDeployment throws for one that no rule defines.
        if (rule.OperationBaseType is not { } type) throw new UnsupportedTickException(OperationBaseDeploymentReason);
        var deployment = rules.AlienDeployments[type].Value;
        return (null, WorldOperationBaseSpawn.Select(rules.Regions.GetRequiredValue(mission.RegionId), rules.Campaign.Globe, rule.OperationSpawnZone,
            deployment.FakeUnderwaterSpawnChance, rules.Campaign.AllowAlienBasesOnWrongTextures, campaign.Random));
    }
}
