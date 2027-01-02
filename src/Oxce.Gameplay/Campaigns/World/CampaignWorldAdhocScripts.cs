using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>Tagged mission scheduling, called by an event's payload.</summary>
internal interface ICampaignWorldAdhocScripts
{
    /// <summary>
    /// Runs the scripts of the event's tags. With <paramref name="proveEveryDraw"/> they are first proved for every draw: a debriefing
    /// runs its event on the campaign itself, where nothing may fail any more (ADR 0058). A tick's payload runs on a shadow.
    /// </summary>
    CampaignCommandResult Schedule(string eventRuleId, int score, long funds, bool proveEveryDraw = false);
}

/// <summary>Internal fixture seam, on a shadow.</summary>
internal sealed record ScheduleAdhocWorldMissions(string EventRuleId, int Score, long Funds) : ICampaignCommand;

internal sealed partial class CampaignWorld : ICampaignWorldAdhocScripts
{
    private void RegisterAdhocScripts(CampaignCapabilityRegistry registry)
    {
        registry.Operation<ICampaignWorldAdhocScripts>(this);
        registry.Command<ScheduleAdhocWorldMissions>(command =>
            campaign.ExecuteOnShadow<ICampaignWorldAdhocScripts>(MonthlySchedulingPlace,
                world => world.Schedule(command.EventRuleId, command.Score, command.Funds)));
    }

    CampaignCommandResult ICampaignWorldAdhocScripts.Schedule(string eventRuleId, int score, long funds, bool proveEveryDraw)
    {
        var events = campaign.Content.RuntimeRules.Events;
        if (!events.TryGet(eventRuleId, out var eventHandle))
            return Blocked($"Event rule '{eventRuleId}' is unavailable.");
        var eventTags = events[eventHandle].Value.AdhocMissionScriptTags;
        if (eventTags.Count == 0) return new CampaignCommandResult([]);

        var state = campaign.WorldScriptContext(score, funds, _strategy.MissionRuns);
        var available = campaign.Content.RuntimeRules.AdhocScripts.Rules.Where(entry =>
            // GeoscapeState breaks after its first script tag, even if later tags also match.
            entry.Value.AdhocTags.Count != 0 &&
            eventTags.Contains(entry.Value.AdhocTags[0], StringComparer.Ordinal) &&
            WorldScriptEligibility.Matches(entry.Value.Criteria, state) && HasRunsLeft(entry)).ToArray();
        if (proveEveryDraw && MissionScriptReason(available, state.Month) is { } reason) return Blocked(reason);
        return RunMissionScriptCommands(available, state.Month);
    }
}
