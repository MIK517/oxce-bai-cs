using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S2 (ADR 0058, "The shape of a promoted tick"): every half-hour and longer tick runs on a shadow that the
/// campaign adopts. The campaign itself checks only what holds the clock; the shadow repeats the old preflight, runs the longer
/// levels, then the short check once on the state they left, then the ten-minute and five-second levels. The test level
/// "none" runs the same steps on the campaign itself.
/// </summary>
public sealed class StrategicLongerTickTests
{
    private const string Counter = "longer-tick-test";
    private static readonly CampaignTime MonthEnd = new(1, 31, 1, 1999, 23, 59, 55);
    private static readonly CampaignTime HalfHourEnd = new(5, 1, 1, 1999, 1, 29, 55);
    private static readonly CampaignTime TenMinutesEnd = new(5, 1, 1, 1999, 1, 9, 55);

    private static RuntimeContent Content => StrategicReadinessTestContent.Load("strategic-world.rul");

    /// <summary>
    /// A campaign whose handlers of every level number, draw, notify and are traced, as is each preflight with its highest level;
    /// "campaign" or "shadow" says where it ran, the first campaign built being the real one.
    /// </summary>
    private static CampaignState Build(CampaignTime time, List<string>? trace = null, Action<CampaignState, bool, CampaignCapabilityRegistry>? register = null)
    {
        var snapshot = CreateSnapshot(Content, "Longer ticks") with { Time = time, RandomState = 17 };
        CampaignState? real = null;
        var previous = CampaignState.TestCapabilities.Value;
        CampaignState.TestCapabilities.Value = campaign => [new DelegatedCampaignCapability(registry =>
        {
            real ??= campaign;
            var own = ReferenceEquals(real, campaign);
            var place = own ? "campaign" : "shadow";
            registry.Preflight(9_900, "test trace", (_, highest) =>
            {
                trace?.Add($"{place} check {(int)highest}");
                return null;
            });
            foreach (var level in Enum.GetValues<CampaignTimeTrigger>())
                registry.Timed(level, 9_000, "test handler", effects =>
                {
                    trace?.Add($"{place} run {(int)level}");
                    var drawn = campaign.Random.NextInclusive(0, 1_000_000);
                    effects.Notify(new CampaignActionBlocked($"{level} {campaign.NextId(Counter)} {drawn}"));
                });
            register?.Invoke(campaign, own, registry);
        })];
        try { return CampaignState.Restore(snapshot, Content, new SplitMix64RandomSource(17)); }
        finally { CampaignState.TestCapabilities.Value = previous; }
    }

    /// <summary>The checks and the levels of a tick in their order, with the place where each ran.</summary>
    public static TheoryData<string, string[]> Shapes => new()
    {
        // GeoscapeState::timeAdvance (GeoscapeState.cpp:895-921): time1Month falls through to time5Seconds. The month's recheck
        // (ADR 0035) stays until S11.
        { "month", ["shadow check 5", "shadow run 5", "shadow check 4", "shadow run 4", "shadow run 3", "shadow run 2", "shadow check 1", "shadow run 1", "shadow run 0"] },
        { "half hour", ["shadow check 2", "shadow run 2", "shadow check 1", "shadow run 1", "shadow run 0"] },
        { "ten minutes", ["campaign check 1", "campaign run 1", "campaign run 0"] },
    };

    private static CampaignTime Time(string tick) => tick switch
    {
        "month" => MonthEnd,
        "half hour" => HalfHourEnd,
        _ => TenMinutesEnd,
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void ALongerTickRunsItsLevelsOnAShadowWithTheShortCheckOnceAfterTheHalfHour(string tick, string[] steps)
    {
        // The staged mode stages the ten-minute tick too, which is not what this shows.
        CampaignState.StageEveryTick = false;
        List<string> trace = [], directTrace = [];
        var campaign = Build(Time(tick), trace);
        var control = Build(Time(tick), directTrace);
        var promoted = CampaignState.PromotedTicks;

        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
        var direct = Direct(() => control.Execute(new AdvanceCampaignTime(1)).Events);

        Assert.Equal(steps, trace);
        Assert.Equal(promoted + (tick == "ten minutes" ? 0 : 1), CampaignState.PromotedTicks);
        // Without a shadow the same steps run on the campaign itself, with the same outcome.
        Assert.Equal(steps.Select(static step => step.Replace("shadow", "campaign", StringComparison.Ordinal)), directTrace);
        Assert.Equivalent(direct, events, strict: true);
        Assert.Equivalent(control.Capture(), campaign.Capture(), strict: true);
        Assert.Equal(control.Random.State, campaign.Random.State);
    }

    [Fact]
    public void AnEventsPayloadIsFollowedByTheShortCheckOnlyOnce()
    {
        CampaignState.StageEveryTick = false;
        List<string> trace = [];
        var campaign = Build(HalfHourEnd, trace, static (_, _, registry) =>
            registry.StagePoint(CampaignTimeTrigger.ThirtyMinutes, "test payload", static (_, _) => true));
        campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Equal(["shadow check 2", "shadow run 2", "shadow check 1", "shadow run 1", "shadow run 0"], trace);
    }

    [Fact]
    public void WhatHoldsTheClockIsCheckedOnTheCampaignBeforeAShadowIsMade()
    {
        List<string> trace = [];
        var campaign = Build(HalfHourEnd, trace, static (_, own, registry) =>
            registry.Preflight(CampaignPreflightOrder.LastOfTheClock - 1, "test hold", (_, _) => own ? "Test hold." : null));
        AssertTimeRefused(campaign, "Test hold.");
        Assert.Empty(trace);
        Assert.Equal(
            [CampaignPreflightOrder.MonthlyReport, CampaignPreflightOrder.EventWindows, CampaignPreflightOrder.ContainmentDecision, CampaignPreflightOrder.Interceptions,
                CampaignPreflightOrder.Battle, CampaignPreflightOrder.Landings, CampaignPreflightOrder.DestroyedCrafts],
            [110, 112, 113, 120, 121, 122, CampaignPreflightOrder.LastOfTheClock]);
    }

    [Fact]
    public void ACheckAfterThoseOfTheClockRunsOnTheShadowAlone()
    {
        List<bool> asked = [];
        var campaign = Build(HalfHourEnd, null, (_, own, registry) =>
            registry.Preflight(CampaignPreflightOrder.LastOfTheClock + 1, "test check", (_, _) =>
            {
                asked.Add(own);
                return "Test refusal.";
            }));
        AssertTimeRefused(campaign, "Test refusal.");
        Assert.Equal([false], asked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AMarkOfTheClocksChecksIsIgnoredOnTheCampaign(bool budget)
    {
        // CraftRemoval.PlanReason charges a budget there until S5, and the checks after the mark must still be asked.
        const string hold = "Test hold behind the mark.";
        var held = false;
        var campaign = Build(HalfHourEnd, null, (_, own, registry) =>
        {
            const int order = CampaignPreflightOrder.LastOfTheClock - 2;
            if (budget) registry.Preflight(order, "test mark", (_, _) => own ? ForecastLimits.CraftTargetRemovalWork : null);
            else registry.Restriction(order, "test mark", (_, _, _) => own ? "Test mark." : null);
            registry.Preflight(order + 1, "test hold", (_, _) => own && held ? hold : null);
        });
        var (promoted, marks) = (CampaignState.PromotedTicks, ForecastLimits.BudgetMarks);
        held = true;
        AssertTimeRefused(campaign, hold);
        held = false;

        Assert.Equal(1, Assert.IsType<CampaignTimeAdvanced>(campaign.Execute(new AdvanceCampaignTime(1)).Events[0]).Summary.TickCount);

        Assert.Equal((promoted + 1, marks), (CampaignState.PromotedTicks, ForecastLimits.BudgetMarks));
    }

    [Theory]
    [InlineData(CampaignTimeTrigger.ThirtyMinutes)]
    [InlineData(CampaignTimeTrigger.TenMinutes)]
    public void AnOverflowOrInvalidDataInAShadowsPreflightRefusesTheTick(CampaignTimeTrigger at)
    {
        // At the tick's start and at the short check: no preflight of the campaign met it before (ADR 0058, "The shape of a promoted tick").
        foreach (var error in new Exception[] { new OverflowException("Test overflow."), new SupportedRangeException("Test range."), new System.IO.InvalidDataException("Test data."), new UnsupportedTickException("Test case.") })
            AssertTimeRefused(Build(HalfHourEnd, null, (_, _, registry) =>
                registry.Preflight(9_950, "test failure", (_, highest) => highest == at ? throw error : null)),
                error.GetType() == typeof(OverflowException) ? OutOfRange("the half hour's tick") : error.Message);
        var defect = Build(HalfHourEnd, null, (_, _, registry) =>
            registry.Preflight(9_950, "test failure", (_, highest) => highest == at ? throw new NotSupportedException("Test defect.") : null));
        Assert.Throws<NotSupportedException>(() => defect.Execute(new AdvanceCampaignTime(1)));
        Assert.Contains("Test defect.", defect.QueryFault(), StringComparison.Ordinal);
    }

    private static string OutOfRange(string place) => $"A number computed in {place} exceeds the supported range.";

    [Theory]
    [InlineData("funds", "the month's scheduling")]
    [InlineData("activity", "the month's scheduling")]
    [InlineData("months", "the month's scheduling")]
    [InlineData("days", "the month's tick")]
    [InlineData("days", "the day's tick")]
    public void AnOverflowOfTheCampaignsOwnNumbersRefusesTheTickWithASentenceOfThePort(string number, string place)
    {
        // Audit S2-M1: checked arithmetic says only that an operation overflowed. The reference's signed overflow is undefined.
        var snapshot = CreateSnapshot(Content, "Longer ticks") with
        { Time = place == "the day's tick" ? new(5, 1, 1, 1999, 23, 59, 55) : MonthEnd, RandomState = 17, MonthsPassed = 1 };
        snapshot = number switch
        {
            "funds" => snapshot with { Funds = [long.MaxValue] },
            "activity" => snapshot with { Regions = [.. snapshot.Regions.Select(static region => region with { ActivityXcom = [int.MinValue], ActivityAlien = [1] })] },
            "months" => snapshot with { MonthsPassed = int.MaxValue },
            _ => snapshot with { DaysPassed = int.MaxValue },
        };
        AssertTimeRefused(CampaignState.Restore(snapshot, Content, new SplitMix64RandomSource(17)), OutOfRange(place));
    }

    [Theory]
    [InlineData(1, "the ten minutes' tick")]
    [InlineData(2, "the half hour's tick")]
    [InlineData(3, "the hour's tick")]
    [InlineData(4, "the day's tick")]
    [InlineData(5, "the month's tick")]
    public void AnOverflowInAHandlerNamesTheTicksLevel(int level, string place)
    {
        CampaignTime time = level switch
        {
            1 => TenMinutesEnd,
            2 => HalfHourEnd,
            3 => new(5, 1, 1, 1999, 1, 59, 55),
            4 => new(5, 1, 1, 1999, 23, 59, 55),
            _ => MonthEnd,
        };
        var largest = int.MaxValue;
        var campaign = Build(time, null, (_, _, registry) =>
        {
            // The ten-minute tick is promoted by a mark.
            registry.Restriction(9_940, "test mark", static (_, _, _) => "Test mark.");
            registry.Timed(CampaignTimeTrigger.TenMinutes, 9_100, "test overflow", _ => largest = checked(largest + 1));
        });
        AssertTimeRefused(campaign, OutOfRange(place));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AShadowThatCannotBeMadeIsADefect(bool marked, bool overflow)
    {
        // Audit S2-M2: the shadow is restored from what the campaign has just captured, so no rule or save is judged there.
        Exception error = overflow ? new OverflowException("Test copy.") : new System.IO.InvalidDataException("Test copy.");
        var campaign = Build(marked ? TenMinutesEnd : HalfHourEnd, null, (_, own, registry) =>
        {
            if (marked) registry.Restriction(9_940, "test mark", static (_, _, _) => "Test mark.");
            registry.Restore(_ => { if (!own) throw error; });
            registry.Adopt("test copy", registry, static (_, _) => { });
        });
        AssertDefect(campaign, error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AnExceptionOfAShadowsPreflightThatTheCampaignPassedIsADefect(int kind)
    {
        // Audit S2-M2: like a reason there (StrategicPromotionTests), for a tick that only a mark promoted.
        Exception error = kind switch
        {
            0 => new OverflowException("Test failure."),
            1 => new System.IO.InvalidDataException("Test failure."),
            _ => new UnsupportedTickException("Test failure."),
        };
        CampaignState Marked(bool budget) => Build(TenMinutesEnd, null, (_, own, registry) =>
        {
            if (budget) registry.Preflight(9_940, "test budget", static (_, _) => ForecastLimits.Budget(1_000) < 2_000 ? ForecastLimits.ArcScriptsWork : null);
            else registry.Restriction(9_940, "test mark", static (_, _, _) => "Test mark.");
            registry.Preflight(9_950, "test failure", (_, _) => own ? null : throw error);
        });
        AssertDefect(Marked(budget: false), error);
        // The campaign's preflight stopped at a budget, so the shadow is the first to ask the check behind it.
        AssertTimeRefused(Marked(budget: true), kind == 0 ? OutOfRange("the ten minutes' tick") : error.Message);
    }

    private static void AssertDefect(CampaignState campaign, Exception error)
    {
        var before = campaign.Capture();
        Assert.Same(error, Assert.Throws(error.GetType(), () => campaign.Execute(new AdvanceCampaignTime(1))));
        Assert.Contains(error.Message, campaign.QueryFault(), StringComparison.Ordinal);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(before.RandomState, campaign.Random.State);
        Assert.False(ForecastLimits.Unbudgeted);
    }

    [Fact]
    public void ABudgetPastItsLiftedCeilingOnlyOnWhatTheHalfHourLeftRefusesTheTick()
    {
        // Audit S2-M4: the charge passes a thousand times the bound, but only at the short check; the first preflight and every
        // other forecast stay within theirs.
        var charge = 2_000L * ForecastLimits.UnbudgetedCeiling;
        List<CampaignTimeTrigger> charged = [];
        var campaign = Build(HalfHourEnd, null, (owner, _, registry) =>
            registry.Preflight(9_950, "test short budget", (_, highest) =>
            {
                if (owner.PeekNextId(Counter) == 1) return null;
                charged.Add(highest);
                return charge > ForecastLimits.Budget(1_000) ? ForecastLimits.ArcScriptsWork : null;
            }));
        AssertTimeRefused(campaign, ForecastLimits.ArcScriptsWork);
        Assert.Equal([CampaignTimeTrigger.TenMinutes], charged);
        charge = 2_000;
        Assert.Equal(1, Assert.IsType<CampaignTimeAdvanced>(campaign.Execute(new AdvanceCampaignTime(1)).Events[0]).Summary.TickCount);
    }

    [Fact]
    public void TheShortCheckSeesWhatTheLongerLevelsLeftAndRefusesTheTickWithNothingChanged()
    {
        const string refusal = "Test refusal of what the half hour left.";
        var refuses = true;
        static bool Changed(CampaignState campaign) => campaign.PeekNextId(Counter) > 1;
        var campaign = Build(HalfHourEnd, null, (owner, _, registry) =>
            registry.Preflight(9_950, "test short check", (_, highest) => refuses && highest == CampaignTimeTrigger.TenMinutes && Changed(owner) ? refusal : null));
        AssertTimeRefused(campaign, refusal);
        refuses = false;
        campaign.Execute(new AdvanceCampaignTime(1));
        Assert.True(Changed(campaign));
    }

    [Fact]
    public void WithoutAShadowMarksAreIgnoredAndTheBudgetsLiftedOnEveryTick()
    {
        // Both ticks of the ten minutes to the half hour: a marked one would be promoted, a plain budget would stop the control.
        List<bool> lifted = [];
        void Marked(CampaignState owner, bool own, CampaignCapabilityRegistry registry)
        {
            registry.Restriction(9_950, "test mark", static (_, _, _) => "Test mark.");
            registry.Timed(CampaignTimeTrigger.TenMinutes, 9_100, "test budget", _ => lifted.Add(ForecastLimits.Unbudgeted));
            registry.Preflight(9_960, "test budget", static (_, _) => ForecastLimits.Budget(1_000) < 2_000 ? ForecastLimits.ArcScriptsWork : null);
        }
        var time = HalfHourEnd with { Minute = 19 };
        var (campaign, control) = (Build(time, null, Marked), Build(time, null, Marked));
        Direct(() => Advance(control));
        Assert.Equal([true, true], lifted);
        Assert.False(ForecastLimits.Unbudgeted);
        var promoted = CampaignState.PromotedTicks;
        Advance(campaign);
        Assert.Equal(promoted + 121, CampaignState.PromotedTicks);
        Assert.Equivalent(control.Capture(), campaign.Capture(), strict: true);

        // Every tick pauses, as the test handlers notify.
        static void Advance(CampaignState campaign)
        {
            for (var tick = 0; tick < 121; tick++) Assert.IsType<CampaignTimeAdvanced>(campaign.Execute(new AdvanceCampaignTime(1)).Events[0]);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithoutAShadowARefusalAfterTheLongerLevelsStopsTheCampaign(bool budget)
    {
        // Nothing can be put back, so the control says so and takes no more commands; before the tick it is a refusal as ever.
        var reason = budget ? ForecastLimits.ArcScriptsWork : "Test refusal.";
        var level = CampaignTimeTrigger.TenMinutes;
        var campaign = Build(HalfHourEnd, null, (_, _, registry) => registry.Preflight(9_950, "test refusal", (_, highest) => highest == level ? reason : null));
        var failure = Direct(() => Assert.Throws<InvalidOperationException>(() => campaign.Execute(new AdvanceCampaignTime(1))));
        Assert.Equal($"A tick run without a shadow was refused after its longer levels: {reason}", failure.Message);
        Assert.Equal(failure.Message, campaign.QueryFault());
        Assert.False(ForecastLimits.Unbudgeted);

        level = CampaignTimeTrigger.ThirtyMinutes;
        var refused = Build(HalfHourEnd, null, (_, _, registry) => registry.Preflight(9_950, "test refusal", (_, highest) => highest == level ? reason : null));
        Direct(() => AssertTimeRefused(refused, reason));
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 5)]
    public void TheFirstShadowsOfACampaignAreComparedWithItAndEveryOneInTheStagedMode(bool staged, int expected)
    {
        CampaignState.StageEveryTick = staged;
        Assert.Equal(2, CampaignState.ComparedShadows);
        var campaign = Build(HalfHourEnd);
        // From half hour to half hour, without the ten-minute ticks that the staged mode copies too.
        for (var tick = 0; tick < 5; tick++)
        {
            var before = CampaignState.ShadowComparisons;
            campaign.Execute(new AdvanceCampaignTime(1));
            Assert.Equal(tick < expected ? 1 : 0, CampaignState.ShadowComparisons - before);
            typeof(CampaignState).GetProperty(nameof(CampaignState.Time))!.SetValue(campaign, HalfHourEnd);
        }
    }

    [Fact]
    public void AShadowThatDiffersFromItsCampaignIsADefect()
    {
        var campaign = Build(HalfHourEnd, null, static (_, own, registry) =>
        {
            if (own) return;
            registry.Restore(static _ => { });
            registry.Adopt("test defect", registry, static (_, _) => { });
            registry.Capture(static snapshot => snapshot with { Warned = true });
        });
        Assert.Contains("differs from a new shadow copy", Assert.Throws<InvalidOperationException>(() => campaign.Execute(new AdvanceCampaignTime(1))).Message, StringComparison.Ordinal);
    }
}
