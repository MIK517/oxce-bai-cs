using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld : ICampaignMissionResearchInterruption
{
    private const string InterruptResearchReason = "Alien mission interruption references undefined research.";

    string? ICampaignMissionResearchInterruption.ValidationReason(ref long work)
    {
        // A grant checks the links, then visits the missions again to interrupt those of its explicit topics.
        work += 2L * _missions.Count;
        if (work > CampaignState.MissionResearchForecast.MaximumWork) return StrategicLimitReasons.MissionResearchDiscoveryWork;
        var rules = campaign.Content.RuntimeRules;
        foreach (var mission in _missions)
        {
            var rule = rules.AlienMissions.GetRequiredValue(mission.RuleId);
            if (rule.InterruptResearchId.Length != 0 && rule.InterruptResearch is null)
                return InterruptResearchReason;
        }
        return null;
    }

    void ICampaignMissionResearchInterruption.Interrupt(IReadOnlyList<string> explicitTopics)
    {
        var topics = explicitTopics.ToHashSet(StringComparer.Ordinal);
        var rules = campaign.Content.RuntimeRules;
        for (var index = 0; index < _missions.Count; index++)
        {
            var mission = _missions[index];
            var rule = rules.AlienMissions.GetRequiredValue(mission.RuleId);
            if (topics.Contains(rule.InterruptResearchId)) _missions[index] = mission with { Interrupted = true };
        }
    }

    private void InterruptMissionsDaily(CampaignState.TimeEffects _)
    {
        var rules = campaign.Content.RuntimeRules;
        for (var index = 0; index < _missions.Count; index++)
        {
            var mission = _missions[index];
            var rule = rules.AlienMissions.GetRequiredValue(mission.RuleId);
            // The reference loads such a rule and throws here, at mod->getResearch(name, true).
            if (rule.InterruptResearchId.Length != 0 && rule.InterruptResearch is null)
                throw new UnsupportedTickException(InterruptResearchReason);
            if (!mission.Interrupted && rule.InterruptResearchId.Length != 0 &&
                campaign.HasCompletedResearch(rule.InterruptResearchId))
                _missions[index] = mission with { Interrupted = true };
        }
    }
}
