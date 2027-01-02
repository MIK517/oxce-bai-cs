using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>Ordered determineAlienMissions caller, run by the month (Phase 6 branch 6). It runs on a shadow (ADR 0058).</summary>
internal interface ICampaignWorldScheduling
{
    CampaignCommandResult Schedule();

    /// <summary>The first month's scheduling and accounts, for a campaign whose entry is pending.</summary>
    CampaignCommandResult Enter();
}

/// <summary>Subsystem acceptance seam after month advancement; does not advance the calendar.</summary>
internal sealed record ScheduleWorldScripts : ICampaignCommand;

/// <summary>Enters the strategic world after first-base placement, like GeoscapeState::init.</summary>
public sealed record EnterCampaignWorld : ICampaignCommand;

internal sealed partial class CampaignWorld : ICampaignWorldScheduling
{
    /// <summary>The place that an overflow in a scheduling command names.</summary>
    private const string MonthlySchedulingPlace = "the month's scheduling";

    private void RegisterWorldScheduling(CampaignCapabilityRegistry registry)
    {
        registry.Operation<ICampaignWorldScheduling>(this);
        registry.Command<EnterCampaignWorld>(_ => EnterWorld());
        registry.Timed(CampaignTimeTrigger.OneMonth, CampaignTimeOrder.MonthWorldScheduling,
            "monthly world scheduling", effects =>
            {
                foreach (var notification in ((ICampaignWorldScheduling)this).Schedule().Events) effects.Notify(notification);
            });
        registry.Command<ScheduleWorldScripts>(_ =>
            campaign.ExecuteOnShadow<ICampaignWorldScheduling>(MonthlySchedulingPlace, static world => world.Schedule()));
    }

    private CampaignCommandResult EnterWorld()
    {
        var calendar = campaign.InitialWorldCalendar;
        if (!calendar.IsPending) return new([]);
        var result = campaign.ExecuteOnShadow<ICampaignWorldScheduling>("the start of the first month", static world => world.Enter());
        // The open quotes are the campaign's own, which an adoption leaves as they are.
        if (!calendar.IsPending) calendar.ExpireQuotes();
        return result;
    }

    CampaignCommandResult ICampaignWorldScheduling.Enter()
    {
        var calendar = campaign.InitialWorldCalendar;
        var inputs = campaign.WorldSchedulingInputs(isNewMonth: true, schedulingMonth: 0);
        var entry = calendar.Prepare();
        // Legacy month -1 UFOs bypass load validation. Entering month zero must not
        // turn an accepted legacy snapshot into a corrupt mission/trajectory graph.
        var rules = campaign.Content.RuntimeRules;
        var missionIds = _missions.Select(mission => mission.Id).ToHashSet();
        foreach (var ufo in _ufos)
            if (!missionIds.Contains(ufo.MissionId) ||
                !rules.UfoTrajectories.TryGet(ufo.TrajectoryId, out var trajectory) ||
                (uint)ufo.TrajectoryPoint >= (uint)rules.UfoTrajectories[trajectory].Value.Waypoints.Count)
                return Blocked("Initial world entry requires a valid UFO mission and trajectory.");
        calendar.Begin(entry);
        var result = RunWorldScheduling(inputs);
        // Reference charges full maintenance except HQ personnel AFTER scheduling.
        calendar.Finish(entry);
        return result;
    }

    CampaignCommandResult ICampaignWorldScheduling.Schedule() => RunWorldScheduling(campaign.WorldSchedulingInputs(isNewMonth: true));

    /// <summary>
    /// The arc, mission and event scripts and, after the first month, the alien bases. What a draw leads to is checked where it
    /// is used, so a case that no draw reaches refuses nothing.
    /// </summary>
    private CampaignCommandResult RunWorldScheduling(WorldSchedulingInputs inputs)
    {
        var rules = campaign.Content.RuntimeRules;
        var month = campaign.MonthsPassed;
        // Score/funds stay fixed for the entire caller; research and counters are live at each phase.
        var notifications = RunArcScriptCommands(rules.ArcScripts.Rules.Where(Matches<RuntimeArcScriptRule>(static rule => rule.Criteria)).ToArray(),
            campaign.ArcResearch).Events;
        RunMissionScriptCommands(rules.MissionScripts.Rules.Where(Matches<RuntimeMissionScriptRule>(static rule => rule.Criteria))
            .Where(HasRunsLeft).ToArray(), month);
        RunEventScriptCommands(rules.EventScripts.Rules.Where(Matches<RuntimeEventScriptRule>(static rule => rule.Criteria)).ToArray(), month);
        if (month > 0) RunAlienBaseMonthly(month);
        return new(notifications);

        Func<RuntimeRule<TRule>, bool> Matches<TRule>(Func<TRule, RuntimeScriptCriteria> criteria) where TRule : notnull
        {
            var context = campaign.WorldScriptContext(inputs.Score, inputs.Funds, _strategy.MissionRuns);
            return entry => WorldScriptEligibility.Matches(criteria(entry.Value), context);
        }
    }

    private bool HasRunsLeft(RuntimeRule<RuntimeMissionScriptRule> entry) =>
        entry.Value.MaximumRuns == -1 || entry.Value.MaximumRuns > _strategy.MissionsRun(entry.Value.VariableName);
}
