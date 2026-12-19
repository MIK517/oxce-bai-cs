using Oxce.Gameplay.Campaigns.World;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 1 S1 (ADR 0048, part 1): a forecast that exhausts its work budget marks the tick instead of refusing it.
/// The real preflight stops at the budget, the tick is promoted, the shadow repeats the preflight without budgets and its
/// execution is adopted; a budget found at a stage recheck promotes the whole tick. Execution bounds stay refusals.
/// </summary>
public sealed class StrategicForecastBudgetTests
{
    private const string Counter = "budget-test";
    private const string HardRefusal = "Test hard refusal behind the budget.";
    private const string Budget = ForecastLimits.ArcScriptsWork;
    private const string UnprovenMark = "Test unproven mark at the stage recheck.";

    public enum Variant { Control, BudgetFirst, BudgetBeforeRefusal, BudgetAtStage, MarkThenBudgetAtStage }

    /// <summary>
    /// A month handler that numbers, draws and notifies. <see cref="Variant.BudgetFirst"/> has a check that exhausts a
    /// budget on every month tick unless the forecasts run unbudgeted; <see cref="Variant.BudgetBeforeRefusal"/> adds a hard
    /// refusal after it; <see cref="Variant.BudgetAtStage"/> exhausts the budget only at the stage recheck after the month
    /// handler ran.
    /// </summary>
    private static CampaignState Build(RuntimeContent content, CampaignSnapshot snapshot, Variant variant, List<bool>? unbudgeted = null)
    {
        var previous = CampaignState.TestCapabilities.Value;
        CampaignState.TestCapabilities.Value = campaign => [new DelegatedCampaignCapability(registry =>
        {
            if (variant is Variant.BudgetFirst or Variant.BudgetBeforeRefusal)
                registry.Preflight(9_990, "test budget", (_, highest) =>
                {
                    if (highest < CampaignTimeTrigger.OneMonth) return null;
                    unbudgeted?.Add(ForecastLimits.Unbudgeted);
                    return Exhausted() ? Budget : null;
                });
            if (variant == Variant.BudgetBeforeRefusal)
                registry.Preflight(9_991, "test hard refusal", static (_, highest) => highest >= CampaignTimeTrigger.OneMonth ? HardRefusal : null);
            if (variant == Variant.MarkThenBudgetAtStage)
                registry.Restriction(9_989, "test unproven mark", (_, highest, _) =>
                    highest < CampaignTimeTrigger.OneMonth && campaign.PeekNextId(Counter) != 1 ? UnprovenMark : null);
            if (variant is Variant.BudgetAtStage or Variant.MarkThenBudgetAtStage)
            {
                registry.StagePoint(CampaignTimeTrigger.OneMonth, "test month stage", static (_, highest) => highest >= CampaignTimeTrigger.OneMonth);
                registry.Preflight(9_992, "test late budget", (_, highest) =>
                {
                    if (highest >= CampaignTimeTrigger.OneMonth || campaign.PeekNextId(Counter) == 1) return null;
                    unbudgeted?.Add(ForecastLimits.Unbudgeted);
                    return Exhausted() ? Budget : null;
                });
            }
            registry.Timed(CampaignTimeTrigger.OneMonth, 9_000, "test month handler", effects =>
            {
                campaign.NextId(Counter);
                campaign.Random.NextInclusive(0, 1_000_000);
                effects.Notify(new CampaignActionBlocked("Test notification of the month handler."));
            });
        })];
        try { return CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(snapshot.RandomState)); }
        finally { CampaignState.TestCapabilities.Value = previous; }
    }

    // A charge past the bound and within the promoted shadow's lifted ceiling (or past it at a zero ceiling).
    private static bool Exhausted() => ForecastLimits.Budget(1_000) < 2_000;

    private static CampaignSnapshot MonthEnd(RuntimeContent content) =>
        CreateLifecycleSnapshot(content) with { Time = new CampaignTime(1, 31, 1, 1999, 23, 59, 55) };

    [Fact]
    public void EveryWorkLimitSentenceIsABudgetMarkButTheEndlessWaveBound()
    {
        Assert.Equal(58, ForecastLimits.BudgetMarkReasons.Count);
        Assert.All(ForecastLimits.BudgetMarkReasons, static reason => Assert.Contains("work limit.", reason, StringComparison.Ordinal));
        Assert.DoesNotContain("Immediate mission waves exceed the supported work limit.", ForecastLimits.BudgetMarkReasons);
        Assert.Contains(ForecastLimits.NewUfoRetargetingWork, ForecastLimits.BudgetMarkReasons);
    }

    [Theory]
    [InlineData(Variant.BudgetFirst)]
    [InlineData(Variant.BudgetAtStage)]
    public void AMonthTickPastABudgetIsPromotedAdoptedAndReloadsLikeTheControl(Variant variant)
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = MonthEnd(content);
        List<bool> unbudgeted = [];
        var promoted = Build(content, snapshot, variant, unbudgeted);
        var control = Build(content, snapshot, Variant.Control);
        var before = CampaignState.PromotedTicks;

        var result = promoted.Execute(new AdvanceCampaignTime(3));
        var expected = control.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(before + 1, CampaignState.PromotedTicks);
        Assert.Equivalent(expected.Events, result.Events, strict: true);
        Assert.DoesNotContain(result.Events, static e => e is CampaignActionBlocked { Reason: Budget });
        Assert.Equal(2, promoted.PeekNextId(Counter));
        Assert.Equivalent(control.Capture(), promoted.Capture(), strict: true);
        Assert.Equal(control.Random.State, promoted.Random.State);
        // The real preflight (or its stage shadow) met the budget; the promoted shadow ran the same check without it.
        Assert.Equal((true, true), (unbudgeted.Contains(false), unbudgeted.Contains(true)));
        Assert.False(ForecastLimits.Unbudgeted);

        var reloaded = Reload(content, promoted, snapshot.RandomState, "budget-promoted.sav");
        var controlReloaded = Reload(content, control, snapshot.RandomState, "budget-control.sav");
        AssertContinuesLike(controlReloaded, reloaded, 400);
    }

    [Fact]
    public void ARefusalBehindAnExhaustedBudgetRefusesTheTickOnTheShadowWithNothingChanged()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, MonthEnd(content), Variant.BudgetBeforeRefusal);
        var before = campaign.Capture();
        var promoted = CampaignState.PromotedTicks;

        var result = campaign.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(HardRefusal, Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
        Assert.Equal(promoted, CampaignState.PromotedTicks);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(1, campaign.PeekNextId(Counter));
        Assert.False(ForecastLimits.Unbudgeted);
    }

    [Fact]
    public void AnUnprovenMarkBeforeABudgetAtAStageRecheckStillRefusesTheTick()
    {
        // Audit S1-L3: a restriction that only marks, found at a stage recheck after the month ran, refuses the tick as it
        // did before S1, also when a budget mark follows it there; only the budget promotes.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, MonthEnd(content), Variant.MarkThenBudgetAtStage);
        var before = campaign.Capture();
        var promoted = CampaignState.PromotedTicks;

        var result = campaign.Execute(new AdvanceCampaignTime(3));

        Assert.Equal(UnprovenMark, Assert.IsType<CampaignActionBlocked>(result.Events[^1]).Reason);
        Assert.Equal(promoted, CampaignState.PromotedTicks);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void AWorldForecastPastItsBudgetIsPromotedAdoptedAndReloadsLikeTheControl()
    {
        // Every forecast budget divided to nothing: each world forecast that charges work exhausts it, and the half-hour
        // ticks of the landed UFO's mission run on promoted shadows that read the pass their own unbudgeted preflight built.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = CreateLifecycleSnapshot(content);
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(snapshot.RandomState));
        var control = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(snapshot.RandomState));
        const int ticks = 2 * 720;

        var promoted = CampaignState.PromotedTicks;
        AdvanceUnblocked(control, ticks);
        Assert.Equal(promoted, CampaignState.PromotedTicks);
        ForecastLimits.WorkBoundDivisor = long.MaxValue;
        try { AdvanceUnblocked(campaign, ticks); }
        finally { ForecastLimits.WorkBoundDivisor = 0; }
        Assert.True(CampaignState.PromotedTicks - promoted >= 4, $"{CampaignState.PromotedTicks - promoted} ticks were promoted.");
        Assert.Equivalent(control.Capture(), campaign.Capture(), strict: true);

        var reloaded = Reload(content, campaign, snapshot.RandomState, "budget-world.sav");
        AssertContinuesLike(control, reloaded, 720);
    }

    [Theory]
    [InlineData(Variant.BudgetFirst)]
    [InlineData(Variant.BudgetAtStage)]
    public void AShadowPastItsLiftedCeilingRefusesTheTickCleanlyAndTheCampaignGoesOn(Variant variant)
    {
        // Audit S1-H1: a forecast whose charge passes even the promoted shadow's ceiling (at its first preflight, or at a
        // stage recheck after the month ran on it) refuses the tick with nothing changed, rather than faulting the campaign.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, MonthEnd(content), variant);
        var before = campaign.Capture();
        var promoted = CampaignState.PromotedTicks;

        ForecastLimits.UnbudgetedCeilingOverride = 0;
        CampaignCommandResult result;
        try { result = campaign.Execute(new AdvanceCampaignTime(3)); }
        finally { ForecastLimits.UnbudgetedCeilingOverride = null; }

        // The zero ceiling exhausts the world's real forecasts on the shadow as well as the test's.
        Assert.True(ForecastLimits.IsBudgetMark(Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason));
        Assert.Equal(promoted, CampaignState.PromotedTicks);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.False(ForecastLimits.Unbudgeted);
        // The campaign is not faulted: with the ceiling back the same tick is promoted.
        Assert.DoesNotContain(campaign.Execute(new AdvanceCampaignTime(3)).Events,
            static e => e is CampaignActionBlocked blocked && ForecastLimits.IsBudgetMark(blocked.Reason));
        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
    }

    private static readonly long[] BudgetClasses = [1_000_000, 100_000_000, 10_000_000_000, 4096];

    /// <summary>
    /// Audit S1-M1 and S1-M4: a month-end world (the lifecycle's landed UFO and its crafts, an alien base, three mission
    /// scripts) run once undivided and then with each budget class divided down to every small budget. Every divided month
    /// tick that marks is promoted; its shadow runs the month and restages unbudgeted, and the campaign plays the next week
    /// like the control. The script count budget marks once the divisor brings it under the eligible scripts.
    /// </summary>
    [Fact]
    public void AMonthTickWhoseRealForecastsPassTheirBudgetsIsPromotedRestagedUnbudgetedAndPlaysLikeTheControl()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], """
            missionScripts:
              - {type: BUDGET_SCRIPT_A, missionWeights: {0: {MISSION_SCOUT: 1}}, regionWeights: {0: {REGION: 1}}}
              - {type: BUDGET_SCRIPT_B, missionWeights: {0: {MISSION_SCOUT: 1}}, regionWeights: {0: {REGION: 1}}}
              - {type: BUDGET_SCRIPT_C, missionWeights: {0: {STR_ALIEN_TERROR: 1}}, regionWeights: {0: {REGION: 1}}}
            defeatScore: -100000
            """, extraRulesAfterOverlays: true);
        // The lifecycle's landed UFO gives the half-hour forecasts work before the month; the month's new missions add more.
        var snapshot = MonthEnd(content);
        snapshot = snapshot with
        {
            World = snapshot.World with
            {
                AlienBases = [.. snapshot.World.AlienBases,
            new AlienBaseSnapshot(100, "ALIEN_BASE_DEPLOY", "RACE_A", 0.45, -0.3) { Discovered = true }]
            }
        };
        CampaignState Month()
        {
            var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(snapshot.RandomState));
            Assert.Empty(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<CampaignActionBlocked>());
            campaign.Execute(new AcknowledgeMonthlyReport());
            return campaign;
        }

        var promoted = CampaignState.PromotedTicks;
        var control = Month();
        Assert.Equal(promoted, CampaignState.PromotedTicks);
        Assert.True(control.Capture().World.Missions.Count >= 2);
        AdvanceUnblocked(control, 360);
        var stageMarks = ForecastLimits.StageBudgetMarks;
        HashSet<string> marked = [];
        // Each budget class (the campaign's 10^6, the world's 10^8, the spawn land search's 10^10, the script count's 4,096)
        // brought down to every small budget in turn: the fixture's charges are small counts.
        var divisors = BudgetClasses
            .SelectMany(static bound => Enumerable.Range(1, 64).Select(budget => bound / budget)).Append(long.MaxValue).Distinct();
        foreach (var divisor in divisors)
        {
            var marks = ForecastLimits.BudgetMarks;
            ForecastLimits.WorkBoundDivisor = divisor;
            CampaignState campaign;
            try { campaign = Month(); }
            finally { ForecastLimits.WorkBoundDivisor = 0; }
            if (ForecastLimits.BudgetMarks == marks) continue;
            marked.Add(ForecastLimits.LastBudgetMark!);
            AdvanceUnblocked(campaign, 360);
            Assert.Equivalent(control.Capture(), campaign.Capture(), strict: true);
        }
        Assert.Contains(ForecastLimits.MissionScriptsWork, marked);
        Assert.True(marked.Count >= 2, string.Join(", ", marked));
        // In this fixture the month's first preflight already charges each forecast at least what the recheck after the
        // month level does (it forecasts the month's new missions), so every mark comes before the stage point; a real
        // forecast marked only at the stage recheck is AMonthTickWhoseRealForecastPassesItsBudgetOnlyAtTheStageRecheck...
        Assert.Equal(stageMarks, ForecastLimits.StageBudgetMarks);
    }

    /// <summary>
    /// Audit S1-M4: a real forecast that exhausts its budget only at the month's stage recheck. The month's mission script
    /// creates an operation base whose deployment lists 3,500 generated missions; the first preflight sees no alien base,
    /// so its daily alien base activity check charges nothing, while the recheck after the month level charges the new
    /// base's generation choices, past a budget that every first-preflight charge (the base creation's ~2,800 the largest)
    /// fits. The tick is promoted from its start, its shadow runs and restages unbudgeted, and the adopted campaign equals
    /// the undivided control, reloads and plays the next day like it.
    /// </summary>
    [Fact]
    public void AMonthTickWhoseRealForecastPassesItsBudgetOnlyAtTheStageRecheckIsPromotedAndPlaysLikeTheControl()
    {
        const int generated = 3_500;
        var choices = string.Join(", ", Enumerable.Range(0, generated).Select(static i => $"GEN_{i}: 1"));
        var missions = string.Join("\n", Enumerable.Range(0, generated).Select(static i =>
            $"  - {{type: GEN_{i}, objective: 0, raceWeights: {{0: {{RACE_A: 1}}}}, waves: [{{ufo: no_object, count: 1, trajectory: TRAJ_PATROL, timer: 3000}}]}}"));
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], """
            regions:
              - type: OPERATION_REGION
                areas: [[0, 90, -20, 20]]
                missionZones:
                  - []
                  - [[8, 8, 2, 2], [12, 12, -2, -2]]
            alienDeployments:
              - type: OPERATION_BASE
                alienBase: true
                markerName: STR_ALIEN_BASE
                huntMissionMaxFrequency: 90
                genMissionFreq: 0
                genMission: {CHOICES}
            alienMissions:
            MISSIONS
              - type: CREATE_OPERATION
                objective: 0
                points: 13
                operationType: 2
                operationSpawnZone: 1
                operationBaseType: OPERATION_BASE
                raceWeights: {0: {RACE_A: 1}}
                waves:
                  - {ufo: no_object, count: 1, trajectory: TRAJ_PATROL, timer: 3000}
            missionScripts:
              - type: CREATE_OPERATION
                useTable: false
                startDelay: 30
                missionWeights: {0: {CREATE_OPERATION: 1}}
                regionWeights: {0: {OPERATION_REGION: 1}}
                raceWeights: {0: {RACE_A: 1}}
            """.Replace("{CHOICES}", "{" + choices + "}", StringComparison.Ordinal).Replace("MISSIONS", missions, StringComparison.Ordinal));
        Assert.Equal(generated, content.RuntimeRules.AlienDeployments[
            content.RuntimeRules.AlienDeployments.GetRequired("OPERATION_BASE")].Value.GenMission.Count);
        var snapshot = CreateSnapshot(content, "Stage recheck budget").WithNextId("STR_ALIEN_BASE", 11) with
        { RandomState = 17, Time = new CampaignTime(1, 31, 1, 1999, 23, 59, 55) };
        Assert.Empty(snapshot.World.AlienBases);
        var control = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));

        var promoted = CampaignState.PromotedTicks;
        var expected = control.Execute(new AdvanceCampaignTime(1));
        Assert.Equal(promoted, CampaignState.PromotedTicks);
        Assert.Single(control.Capture().World.AlienBases);
        var (marks, stageMarks) = (ForecastLimits.BudgetMarks, ForecastLimits.StageBudgetMarks);
        // The world budget (10^6 with fixture bounds) at 3,125: past the new base's daily charge, within the creation's.
        ForecastLimits.WorkBoundDivisor = 320;
        CampaignCommandResult result;
        try { result = campaign.Execute(new AdvanceCampaignTime(1)); }
        finally { ForecastLimits.WorkBoundDivisor = 0; }

        Assert.Equal((marks + 1, stageMarks + 1), (ForecastLimits.BudgetMarks, ForecastLimits.StageBudgetMarks));
        Assert.Equal(ForecastLimits.AlienBaseActivityAndSightChecksWork, ForecastLimits.LastBudgetMark);
        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
        Assert.Empty(result.Events.OfType<CampaignActionBlocked>());
        Assert.Equivalent(expected.Events, result.Events, strict: true);
        Assert.Equivalent(control.Capture(), campaign.Capture(), strict: true);
        Assert.Equal(control.Random.State, campaign.Random.State);
        Assert.False(ForecastLimits.Unbudgeted);

        control.Execute(new AcknowledgeMonthlyReport());
        campaign.Execute(new AcknowledgeMonthlyReport());
        var reloaded = Reload(content, campaign, 17, "budget-stage-promoted.sav");
        AssertContinuesLike(control, reloaded, 720);
    }

    [Fact]
    public async Task TheWorkBoundDivisorBelongsToTheAsyncFlowThatSetIt()
    {
        ForecastLimits.WorkBoundDivisor = 0;
        var work = ForecastLimits.Work;
        await Task.Run(() =>
        {
            ForecastLimits.WorkBoundDivisor = 10;
            Assert.Equal(work / 10, ForecastLimits.Work);
        }, TestContext.Current.CancellationToken);
        Assert.Equal(work, ForecastLimits.Work);
    }
}
