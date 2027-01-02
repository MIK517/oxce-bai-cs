using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 (ADR 0058, "The shape of a promoted tick"): every ten-minute and longer tick runs on a shadow that the
/// campaign adopts. The campaign checks what holds the clock, once before the tick; the shadow checks nothing beside what its
/// levels do. The test level "none" runs the same levels on the campaign itself.
/// </summary>
public sealed class StrategicLongerTickTests
{
    // The staged mode promotes the five-second ticks too, which here show what is not promoted.
    public StrategicLongerTickTests() => CampaignState.StageEveryTick = false;

    private const string Counter = "longer-tick-test";
    private static readonly CampaignTime MonthEnd = new(1, 31, 1, 1999, 23, 59, 55);
    private static readonly CampaignTime HalfHourEnd = new(5, 1, 1, 1999, 1, 29, 55);
    private static readonly CampaignTime TenMinutesEnd = new(5, 1, 1, 1999, 1, 9, 55);
    private static readonly CampaignTime FiveSecondsEnd = new(5, 1, 1, 1999, 1, 9, 45);

    private static RuntimeContent Content => StrategicReadinessTestContent.Load("strategic-world.rul");

    /// <summary>
    /// A campaign whose handlers of every level number, draw, notify and are traced, as is each preflight;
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
            registry.Preflight(9_900, "test trace", _ =>
            {
                trace?.Add($"{place} check");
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

    /// <summary>The check and the levels of a tick in their order, with the place where each ran.</summary>
    public static TheoryData<string, string[]> Shapes => new()
    {
        // GeoscapeState::timeAdvance (GeoscapeState.cpp:895-921): time1Month falls through to time5Seconds.
        { "month", ["campaign check", "shadow run 5", "shadow run 4", "shadow run 3", "shadow run 2", "shadow run 1", "shadow run 0"] },
        { "half hour", ["campaign check", "shadow run 2", "shadow run 1", "shadow run 0"] },
        { "ten minutes", ["campaign check", "shadow run 1", "shadow run 0"] },
        { "five seconds", ["campaign check", "campaign run 0"] },
    };

    private static CampaignTime Time(string tick) => tick switch
    {
        "month" => MonthEnd,
        "half hour" => HalfHourEnd,
        "ten minutes" => TenMinutesEnd,
        _ => FiveSecondsEnd,
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void ALongerTickRunsItsLevelsOnAShadowAfterTheOneCheckOfTheClock(string tick, string[] steps)
    {
        List<string> trace = [], directTrace = [];
        var campaign = Build(Time(tick), trace);
        var control = Build(Time(tick), directTrace);
        var promoted = CampaignState.PromotedTicks;

        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
        var direct = Direct(() => control.Execute(new AdvanceCampaignTime(1)).Events);
        // After a half hour the tests' own check (VerifyAfter) asks the clock and tries a day, an hour and a half hour.
        if (tick == "half hour")
            foreach (var played in new[] { trace, directTrace })
            {
                Assert.Equal(["campaign check", "shadow run 4", "shadow run 3", "shadow run 2"], played.TakeLast(4));
                played.RemoveRange(played.Count - 4, 4);
            }

        Assert.Equal(steps, trace);
        Assert.Equal(promoted + (tick == "five seconds" ? 0 : 1), CampaignState.PromotedTicks);
        // Without a shadow the same steps run on the campaign itself, with the same outcome.
        Assert.Equal(steps.Select(static step => step.Replace("shadow", "campaign", StringComparison.Ordinal)), directTrace);
        Assert.Equal(Described(direct), Described(events));
        AssertSameState(control.Capture(), campaign.Capture());
        Assert.Equal(control.Random.State, campaign.Random.State);
    }

    [Fact]
    public void AfterACommandTheTestsTryTheNextLevelsOnCopies()
    {
        // CampaignState.VerifyAfter, which the game does not run.
        List<string> trace = [];
        var campaign = Build(FiveSecondsEnd, trace);
        var before = campaign.Capture();
        campaign.Execute(new PrepareLogisticsQuote(before.Bases[0].Id, LogisticsOperation.Sell));
        Assert.Equal(["campaign check", "shadow run 4", "shadow run 3", "shadow run 2", "shadow run 1", "shadow run 0"], trace);
        AssertSameState(before, campaign.Capture());
    }

    [Theory]
    [InlineData(CampaignTimeTrigger.TenMinutes)]
    [InlineData(CampaignTimeTrigger.ThirtyMinutes)]
    [InlineData(CampaignTimeTrigger.OneHour)]
    [InlineData(CampaignTimeTrigger.OneDay)]
    public void AStateThatALevelCannotReadIsADefectAfterTheCommandThatLeftIt(CampaignTimeTrigger level)
    {
        CampaignState Trial(Exception error) => Build(FiveSecondsEnd, register: (_, own, registry) =>
            registry.Timed(level, 9_100, "test failure", _ => { if (!own) throw error; }));
        static void Command(CampaignState campaign) => campaign.Execute(new PrepareLogisticsQuote(campaign.Capture().Bases[0].Id, LogisticsOperation.Sell));

        Assert.Equal("Unreadable.", Assert.Throws<CampaignVerificationException>(() => Command(Trial(new InvalidDataException("Unreadable.")))).InnerException!.Message);
        // What a tick refuses by its rules is an answer.
        Command(Trial(new UnsupportedTickException("Unsupported.")));
        Command(Trial(new OverflowException()));
    }

    [Fact]
    public void ALinkToWhatIsGoneIsADefectAfterTheCommandThatLeftIt()
    {
        var campaign = Build(FiveSecondsEnd);
        campaign.BaseStates[0].RetaliationMissionId = 99;
        var error = Assert.Throws<CampaignVerificationException>(() => campaign.Execute(new PrepareLogisticsQuote(campaign.BaseStates[0].Id, LogisticsOperation.Sell)));
        Assert.Equal($"Base {campaign.BaseStates[0].Id} has a retaliation mission that is gone.", error.InnerException!.Message);
    }

    [Theory]
    [InlineData("half hour")]
    [InlineData("ten minutes")]
    [InlineData("five seconds")]
    public void WhatHoldsTheClockIsCheckedOnTheCampaignBeforeAnyTick(string tick)
    {
        List<string> trace = [];
        var campaign = Build(Time(tick), trace, static (_, own, registry) =>
            registry.Preflight(CampaignPreflightOrder.Landings - 3, "test hold", _ => own ? "Test hold." : null));
        AssertTimeRefused(campaign, "Test hold.");
        Assert.Empty(trace);
        Assert.Equal(
            [CampaignPreflightOrder.MonthlyReport, CampaignPreflightOrder.EventWindows, CampaignPreflightOrder.ContainmentDecision, CampaignPreflightOrder.Interceptions,
                CampaignPreflightOrder.Battle, CampaignPreflightOrder.Landings],
            [110, 112, 113, 120, 121, 122]);
    }

    [Theory]
    [InlineData("month", CampaignTimeTrigger.OneMonth)]
    [InlineData("month", CampaignTimeTrigger.ThirtyMinutes)]
    [InlineData("half hour", CampaignTimeTrigger.ThirtyMinutes)]
    public void WhatALevelOpensHoldsTheNextTickAndNotTheRestOfItsOwn(string tick, CampaignTimeTrigger level)
    {
        // GeoscapeState::popup pauses after the tick. Of the six checks of the game, the monthly report and the event window tell their own
        // tick by its time, interceptions and landings open in the last level, and no tick sets the containment decision or the battle:
        // none of them would hold the rest of a tick either (the record of S14).
        const string window = "test window";
        List<string> trace = [];
        var campaign = Build(Time(tick), trace, (owner, _, registry) =>
        {
            registry.Timed(level, 9_100, "test window", _ => owner.NextId(window));
            registry.Preflight(CampaignPreflightOrder.MonthlyReport - 1, "test window", _ => owner.PeekNextId(window) > 1 ? "Test window." : null);
        });
        campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Equal("shadow run 0", trace[^1]);
        Assert.Equal(2, campaign.PeekNextId(window));
        trace.Clear();
        AssertTimeRefused(campaign, "Test window.");
        Assert.Empty(trace);
    }

    [Theory]
    [InlineData(CampaignTimeTrigger.ThirtyMinutes)]
    [InlineData(CampaignTimeTrigger.TenMinutes)]
    [InlineData(CampaignTimeTrigger.FiveSeconds)]
    public void WhatALevelCannotRunRefusesTheWholeTickWithNothingChangedAndADefectStopsTheCampaign(CampaignTimeTrigger at)
    {
        // ADR 0058, "The shape of a promoted tick": the levels before it ran on the shadow alone.
        foreach (var error in new Exception[] { new OverflowException("Test overflow."), new SupportedRangeException("Test range."), new System.IO.InvalidDataException("Test data."), new UnsupportedTickException("Test case.") })
        {
            var fails = true;
            var campaign = Failing(() => fails ? error : null);
            AssertTimeRefused(campaign, error.GetType() == typeof(OverflowException) ? OutOfRange("the half hour's tick") : error.Message);
            fails = false;
            campaign.Execute(new AdvanceCampaignTime(1));
            Assert.Equal(4, campaign.PeekNextId(Counter));
        }
        var defect = Failing(static () => new NotSupportedException("Test defect."));
        Assert.Throws<NotSupportedException>(() => defect.Execute(new AdvanceCampaignTime(1)));
        Assert.Contains("Test defect.", defect.QueryFault(), StringComparison.Ordinal);

        // Without a shadow nothing can be put back, so the control says so and takes no more commands.
        var direct = Failing(static () => new UnsupportedTickException("Test case."));
        Direct(() => Assert.Throws<UnsupportedTickException>(() => direct.Execute(new AdvanceCampaignTime(1))));
        Assert.Contains("Test case.", direct.QueryFault(), StringComparison.Ordinal);

        CampaignState Failing(Func<Exception?> failure) => Build(HalfHourEnd, null, (_, _, registry) =>
            registry.Timed(at, 9_950, "test failure", _ => { if (failure() is { } error) throw error; }));
    }

    private static string OutOfRange(string place) => $"A number computed in {place} exceeds the supported range.";

    [Theory]
    [InlineData("funds", "the month's tick")]
    [InlineData("activity", "the month's tick")]
    [InlineData("months", "the month's tick")]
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
    [InlineData(0, "the five seconds' tick")]
    [InlineData(1, "the ten minutes' tick")]
    [InlineData(2, "the half hour's tick")]
    [InlineData(3, "the hour's tick")]
    [InlineData(4, "the day's tick")]
    [InlineData(5, "the month's tick")]
    public void AnOverflowInAHandlerNamesTheTicksLevel(int level, string place)
    {
        CampaignTime time = level switch
        {
            0 => FiveSecondsEnd,
            1 => TenMinutesEnd,
            2 => HalfHourEnd,
            3 => new(5, 1, 1, 1999, 1, 59, 55),
            4 => new(5, 1, 1, 1999, 23, 59, 55),
            _ => MonthEnd,
        };
        var largest = int.MaxValue;
        var campaign = Build(time, null, (_, _, registry) =>
            registry.Timed((CampaignTimeTrigger)Math.Min(level, 1), 9_100, "test overflow", _ => largest = checked(largest + 1)));
        PromotedFrom(level == 0 ? CampaignTimeTrigger.FiveSeconds : CampaignState.PromotionLevel, () =>
        {
            AssertTimeRefused(campaign, OutOfRange(place));
            return true;
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AShadowThatCannotBeMadeIsADefect(bool tenMinutes, bool overflow)
    {
        // Audit S2-M2: the shadow is restored from what the campaign has just captured, so no rule or save is judged there.
        Exception error = overflow ? new OverflowException("Test copy.") : new System.IO.InvalidDataException("Test copy.");
        var campaign = Build(tenMinutes ? TenMinutesEnd : HalfHourEnd, null, (_, own, registry) =>
        {
            registry.Restore(_ => { if (!own) throw error; });
            registry.Adopt("test copy", registry, static (_, _) => { });
        });
        AssertDefect(campaign, error);
    }

    private static void AssertDefect(CampaignState campaign, Exception error)
    {
        var before = campaign.Capture();
        Assert.Same(error, Assert.Throws(error.GetType(), () => campaign.Execute(new AdvanceCampaignTime(1))));
        Assert.Contains(error.Message, campaign.QueryFault(), StringComparison.Ordinal);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(before.RandomState, campaign.Random.State);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 5)]
    public void TheFirstShadowsOfACampaignAreComparedWithItAndEveryOneInTheStagedMode(bool staged, int expected)
    {
        CampaignState.StageEveryTick = staged;
        Assert.Equal(staged ? int.MaxValue : 2, CampaignState.ComparedShadows);
        var campaign = Build(HalfHourEnd);
        // From half hour to half hour, without the short ticks that the staged mode copies too.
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
