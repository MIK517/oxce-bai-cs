using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>Isolated monthly arc phase, before mission and event scripts.</summary>
internal interface ICampaignWorldArcScripts
{
    CampaignCommandResult Schedule(int score, long funds);
}

/// <summary>Internal fixture seam, on a shadow.</summary>
internal sealed record ScheduleMonthlyWorldArcs(int Score, long Funds) : ICampaignCommand;

/// <summary>The article that GeoscapeState opens for one granted arc.</summary>
public sealed record CampaignArcUnlocked(string RuleId, string ArticleId) : ICampaignEvent;

internal sealed partial class CampaignWorld : ICampaignWorldArcScripts
{
    private void RegisterArcScripts(CampaignCapabilityRegistry registry)
    {
        registry.Operation<ICampaignWorldArcScripts>(this);
        registry.Command<ScheduleMonthlyWorldArcs>(command =>
            campaign.ExecuteOnShadow<ICampaignWorldArcScripts>(MonthlySchedulingPlace, world => world.Schedule(command.Score, command.Funds)));
    }

    CampaignCommandResult ICampaignWorldArcScripts.Schedule(int score, long funds)
    {
        var context = campaign.WorldScriptContext(score, funds, _strategy.MissionRuns);
        var eligible = campaign.Content.RuntimeRules.ArcScripts.Rules.Where(entry =>
            WorldScriptEligibility.Matches(entry.Value.Criteria, context)).ToArray();
        return RunArcScriptCommands(eligible, campaign.ArcResearch);
    }

    private CampaignCommandResult RunArcScriptCommands(
        RuntimeRule<RuntimeArcScriptRule>[] eligible, ICampaignArcResearch research)
    {
        // GeoscapeState collects all successful odds before granting any research.
        var relevant = eligible.Where(entry => Percent(entry.Value.Criteria.ExecutionOdds)).ToArray();
        var events = new List<ICampaignEvent>();
        foreach (var entry in relevant)
        {
            var rule = entry.Value;
            var enabled = 0;
            RuntimeRuleReference<ResearchRuleFamily>? first = null;
            foreach (var choice in rule.Sequential)
            {
                if (research.IsResearched(choice.Id)) enabled++;
                else first ??= choice;
            }
            var random = rule.Random.Where(choice => !research.IsResearched(choice.Rule.Id)).ToArray();
            enabled += rule.Random.Count - random.Length;

            if (rule.MaximumArcs == -1 || rule.MaximumArcs > enabled)
                if (first is { } sequential)
                {
                    events.Add(new CampaignArcUnlocked(sequential.Id, research.Grant(sequential.Id)));
                    enabled++;
                }
            if ((rule.MaximumArcs == -1 || rule.MaximumArcs > enabled) &&
                WorldScriptSelection.Choose(random, campaign.Random) is { } weighted)
                events.Add(new CampaignArcUnlocked(weighted.Id, research.Grant(weighted.Id)));
        }
        return new CampaignCommandResult(events);
    }
}
