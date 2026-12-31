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
/// execution is adopted; a budget found at a stage recheck promotes the whole tick. Execution bounds stay refusals. Since
/// Phase 8 branch 6 (ADR 0058) only ten-minute and five-second ticks have a preflight with budgets: a longer one runs on a
/// shadow in any case, whose budgets are lifted.
/// </summary>
public sealed class StrategicForecastBudgetTests
{
    private const string Counter = "budget-test";
    private const string HardRefusal = "Test hard refusal behind the budget.";
    private const string Budget = ForecastLimits.ArcScriptsWork;
    private const string UnprovenMark = "Test unproven mark at the stage recheck.";

    public enum Variant { Control, BudgetFirst, BudgetBeforeRefusal, BudgetAtStage, MarkThenBudgetAtStage }

    /// <summary>
    /// A handler that numbers, draws and notifies. <see cref="Variant.BudgetFirst"/> has a check that exhausts a
    /// budget on every tick of the level unless the forecasts run unbudgeted; <see cref="Variant.BudgetBeforeRefusal"/> adds a hard
    /// refusal after it; <see cref="Variant.BudgetAtStage"/> exhausts the budget only at the stage recheck after the
    /// handler ran.
    /// </summary>
    private static CampaignState Build(RuntimeContent content, CampaignSnapshot snapshot, Variant variant, List<bool>? unbudgeted = null,
        CampaignTimeTrigger level = CampaignTimeTrigger.TenMinutes)
    {
        var previous = CampaignState.TestCapabilities.Value;
        CampaignState.TestCapabilities.Value = campaign => [new DelegatedCampaignCapability(registry =>
        {
            if (variant is Variant.BudgetFirst or Variant.BudgetBeforeRefusal)
                registry.Preflight(9_990, "test budget", (_, highest) =>
                {
                    if (highest < level) return null;
                    unbudgeted?.Add(ForecastLimits.Unbudgeted);
                    return Exhausted() ? Budget : null;
                });
            if (variant == Variant.BudgetBeforeRefusal)
                registry.Preflight(9_991, "test hard refusal", (_, highest) => highest >= level ? HardRefusal : null);
            if (variant == Variant.MarkThenBudgetAtStage)
                registry.Restriction(9_989, "test unproven mark", (_, highest, _) =>
                    highest < level && campaign.PeekNextId(Counter) != 1 ? UnprovenMark : null);
            if (variant is Variant.BudgetAtStage or Variant.MarkThenBudgetAtStage)
            {
                registry.StagePoint(level, "test stage", (_, highest) => highest >= level);
                registry.Preflight(9_992, "test late budget", (_, highest) =>
                {
                    if (highest >= level || campaign.PeekNextId(Counter) == 1) return null;
                    unbudgeted?.Add(ForecastLimits.Unbudgeted);
                    return Exhausted() ? Budget : null;
                });
            }
            registry.Timed(level, 9_000, "test handler", effects =>
            {
                campaign.NextId(Counter);
                campaign.Random.NextInclusive(0, 1_000_000);
                effects.Notify(new CampaignActionBlocked("Test notification of the handler."));
            });
        })];
        try { return CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(snapshot.RandomState)); }
        finally { CampaignState.TestCapabilities.Value = previous; }
    }

    // A charge past the bound and within the promoted shadow's lifted ceiling (or past it at a zero ceiling).
    private static bool Exhausted() => ForecastLimits.Budget(1_000) < 2_000;

    private static CampaignSnapshot TenMinutesEnd(RuntimeContent content) =>
        CreateLifecycleSnapshot(content) with { Time = new CampaignTime(1, 1, 1, 1999, 1, 9, 55) };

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
    public void AShortTickPastABudgetIsPromotedAdoptedAndReloadsLikeTheControl(Variant variant)
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = TenMinutesEnd(content);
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

    [Theory]
    [InlineData(Variant.BudgetFirst)]
    [InlineData(Variant.BudgetAtStage)]
    public void ALongerTickMeetsNoBudgetAsItIsPromotedByItsLevel(Variant variant)
    {
        // ADR 0058: the campaign checks only what holds the clock, and on the shadow every budget is lifted.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        List<bool> unbudgeted = [];
        var campaign = Build(content, MonthEnd(content), variant, unbudgeted, CampaignTimeTrigger.OneMonth);
        var control = Build(content, MonthEnd(content), Variant.Control, level: CampaignTimeTrigger.OneMonth);
        var (promoted, marks) = (CampaignState.PromotedTicks, ForecastLimits.BudgetMarks);

        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;

        Assert.Equal((promoted + 1, marks), (CampaignState.PromotedTicks, ForecastLimits.BudgetMarks));
        Assert.True(unbudgeted.Count > 0);
        Assert.All(unbudgeted, Assert.True);
        Assert.Equivalent(Direct(() => control.Execute(new AdvanceCampaignTime(1)).Events), events, strict: true);
        Assert.Equivalent(control.Capture(), campaign.Capture(), strict: true);
        Assert.False(ForecastLimits.Unbudgeted);
    }

    [Fact]
    public void ARefusalBehindAnExhaustedBudgetRefusesTheTickOnTheShadowWithNothingChanged()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, TenMinutesEnd(content), Variant.BudgetBeforeRefusal);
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
        // Audit S1-L3: a restriction that only marks, found at a stage recheck after the handler ran, refuses the tick as it
        // did before S1, also when a budget mark follows it there; only the budget promotes.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, TenMinutesEnd(content), Variant.MarkThenBudgetAtStage);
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
        // Every forecast budget divided to nothing: each world forecast that charges work exhausts it, and the ten-minute
        // ticks run on promoted shadows that read the pass their own unbudgeted preflight built, as the half-hour ones do anyway.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = CreateLifecycleSnapshot(content);
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(snapshot.RandomState));
        var control = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(snapshot.RandomState));
        const int ticks = 2 * 720;

        var promoted = CampaignState.PromotedTicks;
        AdvanceUnblocked(control, ticks);
        Assert.Equal(promoted + 4, CampaignState.PromotedTicks);
        promoted = CampaignState.PromotedTicks;
        var marks = ForecastLimits.BudgetMarks;
        ForecastLimits.WorkBoundDivisor = long.MaxValue;
        try { AdvanceUnblocked(campaign, ticks); }
        finally { ForecastLimits.WorkBoundDivisor = 0; }
        marks = ForecastLimits.BudgetMarks - marks;
        Assert.True(marks >= 4, $"{marks} ticks met a budget.");
        Assert.Equal(promoted + 4 + marks, CampaignState.PromotedTicks);
        Assert.Equivalent(control.Capture(), campaign.Capture(), strict: true);

        var reloaded = Reload(content, campaign, snapshot.RandomState, "budget-world.sav");
        AssertContinuesLike(control, reloaded, 720);
    }

    [Theory]
    [InlineData(Variant.BudgetFirst, CampaignTimeTrigger.TenMinutes)]
    [InlineData(Variant.BudgetAtStage, CampaignTimeTrigger.TenMinutes)]
    [InlineData(Variant.BudgetFirst, CampaignTimeTrigger.OneMonth)]
    [InlineData(Variant.BudgetAtStage, CampaignTimeTrigger.OneMonth)]
    public void AShadowPastItsLiftedCeilingRefusesTheTickCleanlyAndTheCampaignGoesOn(Variant variant, CampaignTimeTrigger level)
    {
        // Audit S1-H1: a forecast whose charge passes even the promoted shadow's ceiling (at its first preflight, or at a
        // stage recheck after the handler ran on it) refuses the tick with nothing changed, rather than faulting the campaign.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = Build(content, level == CampaignTimeTrigger.OneMonth ? MonthEnd(content) : TenMinutesEnd(content), variant, level: level);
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
    /// scripts) run once undivided and then with each budget class divided down to small budgets. No divided month tick meets
    /// one, as it is promoted by its level (ADR 0058) and its shadow runs, restages and executes unbudgeted; the ten-minute
    /// ticks of the next half hour do, and the campaign plays on like the control.
    /// </summary>
    [Fact]
    public void AMonthTickWhoseForecastsWouldPassTheirBudgetsMeetsNoneAndPlaysLikeTheControl()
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
        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
        Assert.True(control.Capture().World.Missions.Count >= 2);
        AdvanceUnblocked(control, 360);
        HashSet<string> marked = [];
        // Each budget class (the campaign's 10^6, the world's 10^8, the spawn land search's 10^10, the script count's 4,096)
        // brought down to small budgets in turn: the fixture's charges are small counts.
        var divisors = BudgetClasses
            .SelectMany(static bound => Enumerable.Range(0, 7).Select(shift => bound >> shift)).Append(long.MaxValue).Distinct();
        foreach (var divisor in divisors)
        {
            var marks = ForecastLimits.BudgetMarks;
            ForecastLimits.WorkBoundDivisor = divisor;
            CampaignState campaign;
            try
            {
                campaign = Month();
                Assert.Equal(marks, ForecastLimits.BudgetMarks);
                AdvanceUnblocked(campaign, 360);
            }
            finally { ForecastLimits.WorkBoundDivisor = 0; }
            if (ForecastLimits.BudgetMarks != marks) marked.Add(ForecastLimits.LastBudgetMark!);
            Assert.Equivalent(control.Capture(), campaign.Capture(), strict: true);
        }
        Assert.NotEmpty(marked);
    }

    /// <summary>
    /// Audit S1-M4: a real forecast that would exhaust its budget only at the month's stage recheck. The month's mission script
    /// creates an operation base whose deployment lists 3,500 generated missions; the first preflight sees no alien base,
    /// so its daily alien base activity check charges nothing, while the recheck after the month level charges the new
    /// base's generation choices, past a budget that every first-preflight charge (the base creation's ~2,800 the largest)
    /// fits. The tick is promoted by its level, so its shadow runs and restages unbudgeted and no budget is met; the adopted
    /// campaign equals a direct run, reloads and plays the next day like it.
    /// </summary>
    [Fact]
    public void AMonthTickWhoseForecastWouldPassItsBudgetOnlyAtTheStageRecheckPlaysLikeTheControl()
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
        var expected = Direct(() => control.Execute(new AdvanceCampaignTime(1)));
        Assert.Single(control.Capture().World.AlienBases);
        var (marks, stageMarks) = (ForecastLimits.BudgetMarks, ForecastLimits.StageBudgetMarks);
        // The world budget (10^6 with fixture bounds) at 3,125: past the new base's daily charge, within the creation's.
        ForecastLimits.WorkBoundDivisor = 320;
        CampaignCommandResult result;
        try { result = campaign.Execute(new AdvanceCampaignTime(1)); }
        finally { ForecastLimits.WorkBoundDivisor = 0; }

        Assert.Equal((marks, stageMarks), (ForecastLimits.BudgetMarks, ForecastLimits.StageBudgetMarks));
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
