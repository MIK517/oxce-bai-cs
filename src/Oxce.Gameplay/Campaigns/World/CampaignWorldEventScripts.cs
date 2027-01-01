using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>Monthly subsystem seam. The caller supplies score/funds after monthly eligibility calculations.</summary>
internal interface ICampaignWorldEventScripts
{
    CampaignCommandResult Schedule(int score, long funds);
}

/// <summary>Internal fixture entry point, on a shadow; does not advance a month.</summary>
internal sealed record ScheduleMonthlyWorldEvents(int Score, long Funds) : ICampaignCommand;

internal sealed partial class CampaignWorld : ICampaignWorldEventScripts
{
    private void RegisterEventScripts(CampaignCapabilityRegistry registry)
    {
        registry.Operation<ICampaignWorldEventScripts>(this);
        registry.Command<ScheduleMonthlyWorldEvents>(command =>
            campaign.ExecuteOnShadow<ICampaignWorldEventScripts>(MonthlySchedulingPlace, world => world.Schedule(command.Score, command.Funds)));
    }

    CampaignCommandResult ICampaignWorldEventScripts.Schedule(int score, long funds)
    {
        var state = campaign.WorldScriptContext(score, funds, _strategy.MissionRuns);
        var eligible = campaign.Content.RuntimeRules.EventScripts.Rules
            .Where(entry => WorldScriptEligibility.Matches(entry.Value.Criteria, state)).ToArray();
        return RunEventScriptCommands(eligible, state.Month);
    }

    private CampaignCommandResult RunEventScriptCommands(RuntimeRule<RuntimeEventScriptRule>[] eligible, int month)
    {
        var relevant = eligible.Where(entry => Percent(entry.Value.Criteria.ExecutionOdds)).ToArray();
        foreach (var entry in relevant)
        {
            var selected = WorldEventScriptSelection.Select(entry.Value, month, _generatedEvents, campaign.Random);
            foreach (var choice in selected) ((ICampaignEventScheduling)this).Schedule(choice.Id);
        }
        ValidateEventHistory();
        return new CampaignCommandResult([]);
    }
}
