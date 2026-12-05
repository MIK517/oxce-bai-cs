using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Gameplay;

public sealed class CampaignFoundationTests
{
    [Theory]
    [InlineData(1999, 1, 30, false)]
    [InlineData(1999, 1, 31, true)]
    [InlineData(2000, 2, 29, true)]
    [InlineData(1999, 12, 31, true)]
    public void ReadinessAdvancesDailyAndRunsTheMonth(int year, int month, int day, bool monthly)
    {
        var content = LoadFixture();
        var original = Create(content);
        var snapshot = original.Capture() with
        {
            Time = new CampaignTime(1, day, month, year, 23, 59, 55),
            DaysPassed = 30,
            MonthsPassed = 2,
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(0));
        var result = campaign.Execute(new AdvanceCampaignTime(2));
        // Branch 6 S3: the month tick runs the day as well, then the monthly report pauses time.
        Assert.Equal(31, campaign.DaysPassed);
        Assert.Equal(monthly ? 3 : 2, campaign.MonthsPassed);
        var advanced = Assert.Single(result.Events.OfType<CampaignTimeAdvanced>());
        Assert.Empty(result.Events.OfType<CampaignActionBlocked>());
        Assert.Equal(monthly ? 1 : 0, result.Events.OfType<MonthlyReportReady>().Count());
        Assert.Equal(monthly ? 1 : 0, advanced.Summary.OneMonth);
        Assert.Equal(monthly ? 0 : 1, advanced.Summary.OneDay);
        snapshot.Time.Advance(out var expectedBoundary);
        Assert.Equal(monthly ? CampaignTimeTrigger.OneMonth : CampaignTimeTrigger.OneDay, expectedBoundary);
        Assert.Equal(monthly ? 1 : 2, advanced.Triggers.Count);
    }

    [Fact]
    public void FiveSecondCalendarMatchesReferenceTriggerPrecedenceAndLeapYear()
    {
        var time = new CampaignTime(7, 29, 2, 2000, 23, 59, 55);

        var next = time.Advance(out var trigger);

        Assert.Equal(new CampaignTime(1, 1, 3, 2000, 0, 0, 0), next);
        Assert.Equal(CampaignTimeTrigger.OneMonth, trigger);
    }

    [Fact]
    public void NewCampaignCreatesLinkedWorldAndExecutesValidatedCommands()
    {
        var content = LoadFixture();
        var campaign = Create(content);

        var initial = campaign.Capture();
        Assert.Equal(6_000_000, Assert.Single(initial.Funds));
        Assert.Equal("COUNTRY", Assert.Single(initial.Countries).RuleId);
        Assert.Equal("REGION", Assert.Single(initial.Regions).RuleId);
        var startingBase = Assert.Single(initial.Bases);
        Assert.Equal("FACILITY", Assert.Single(startingBase.Facilities).RuleId);
        Assert.Equal("CRAFT", Assert.Single(startingBase.Crafts).RuleId);
        Assert.Equal(3, Assert.Single(startingBase.Crafts).Id);
        Assert.Equal(3, startingBase.Soldiers.Count);
        Assert.Equal(5, startingBase.Items["ITEM"]);

        var placed = campaign.Execute(new PlaceStartingBase(0, "Alpha", 1.25, -0.5));
        Assert.IsType<StartingBasePlaced>(Assert.Single(placed.Events));
        var advanced = campaign.Execute(new AdvanceCampaignTime(12));
        var timeAdvanced = Assert.IsType<CampaignTimeAdvanced>(Assert.Single(advanced.Events));
        Assert.Equal(12, timeAdvanced.Summary.TickCount);
        Assert.Equal(12, timeAdvanced.Summary.FiveSeconds);
        Assert.Equal(7, campaign.Capture().Time.Minute);
        Assert.Throws<InvalidOperationException>(() =>
            campaign.Execute(new PlaceStartingBase(0, "Again", 1, 0)));
    }

    [Fact]
    public void RestoreValidatesCompleteGraphBeforePublishing()
    {
        var content = LoadFixture();
        var campaign = CampaignFactory.Create(
            content, Request(), new SplitMix64RandomSource(7), new FixedClock());
        var snapshot = campaign.Capture();
        var facility = Assert.Single(Assert.Single(snapshot.Bases).Facilities);
        var invalidBase = Assert.Single(snapshot.Bases) with
        {
            Facilities = Array.AsReadOnly(new[] { facility, facility }),
        };
        var invalid = snapshot with { Bases = Array.AsReadOnly(new[] { invalidBase }) };

        Assert.Throws<InvalidDataException>(() =>
            CampaignState.Restore(invalid, content, new SplitMix64RandomSource(0)));

        var restored = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(0));
        Assert.Equivalent(snapshot, restored.Capture(), strict: true);
    }

    [Fact]
    public void FailedRestoreDoesNotPublishRandomState()
    {
        var content = LoadFixture();
        var campaign = CampaignFactory.Create(
            content, Request(), new SplitMix64RandomSource(7), new FixedClock());
        var snapshot = campaign.Capture();
        var random = new SplitMix64RandomSource(99);
        var previous = random.State;
        var invalid = snapshot with { Funds = Array.AsReadOnly(Array.Empty<long>()) };

        Assert.Throws<InvalidDataException>(() => CampaignState.Restore(invalid, content, random));
        Assert.Equal(previous, random.State);
    }

    [Fact]
    public void LongRunningTimeSimulationIsDeterministic()
    {
        var content = LoadFixture();
        var first = CampaignFactory.Create(content, Request(), new SplitMix64RandomSource(7), new FixedClock());
        var second = CampaignFactory.Create(content, Request(), new SplitMix64RandomSource(7), new FixedClock());

        first.Execute(new AdvanceCampaignTime(200_000));
        second.Execute(new AdvanceCampaignTime(200_000));

        Assert.Equivalent(first.Capture(), second.Capture(), strict: true);
        Assert.Equal(11, first.Capture().DaysPassed);
        Assert.Equal(18, first.Time.Hour);
    }

    [Fact]
    public void TimeAdvanceRetainsConstantSizeSummaryAndReplaysOrderedTriggers()
    {
        // Measures unstaged ticks, also in a staging verification run (ADR 0035).
        CampaignState.StageEveryTick = false;
        var content = LoadFixture();
        var populated = CampaignFactory.Create(
            content, Request(), new SplitMix64RandomSource(7), new FixedClock());
        var snapshot = populated.Capture();
        // GC.GetAllocatedBytesForCurrentThread counts whole allocation contexts, so one run can read up to a context
        // (8 KiB) above what the ticks allocate, depending on where the thread's context stood. The smallest of a few
        // identical runs is the ticks' own allocation; a per-tick allocation would raise every run.
        var allocated = long.MaxValue;
        CampaignState campaign = null!;
        CampaignCommandResult result = null!;
        int ticks = 0;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            campaign = CampaignState.Restore(snapshot with
            {
                Bases = snapshot.Bases.Select(state => state with { Crafts = [], Soldiers = [], Transfers = [] }).ToArray()
            }, content, new SplitMix64RandomSource(7));
            campaign.Execute(new AdvanceCampaignTime(1));
            // Up to the month boundary: the month tick is staged and opens the monthly report (branch 6 S3).
            ticks = TicksBeforeMonth(campaign.Time);
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            result = campaign.Execute(new AdvanceCampaignTime(ticks));
            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - allocatedBefore);
        }
        var advanced = Assert.Single(result.Events.OfType<CampaignTimeAdvanced>());
        Assert.Empty(result.Events.OfType<CampaignActionBlocked>());
        Assert.InRange(allocated, 0, 16_384);
        Assert.Equal(ticks, advanced.Summary.TickCount);
        Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<MonthlyReportReady>());
        var replayed = new int[Enum.GetValues<CampaignTimeTrigger>().Length];
        foreach (var trigger in advanced.Triggers) replayed[(int)trigger]++;
        foreach (var trigger in Enum.GetValues<CampaignTimeTrigger>())
            Assert.Equal(advanced.Summary.Count(trigger), replayed[(int)trigger]);
        Assert.Equal(advanced.Summary.TickCount, replayed.Sum());
    }

    [Fact]
    public void PopulatedReadinessAdvanceHasABoundedPerDayAllocationBudget()
    {
        // Measures unstaged ticks, also in a staging verification run (ADR 0035).
        CampaignState.StageEveryTick = false;
        var campaign = CampaignFactory.Create(
            LoadFixture(), Request(), new SplitMix64RandomSource(7), new FixedClock());
        campaign.Execute(new AdvanceCampaignTime(1));
        var daysBefore = campaign.DaysPassed;
        // Up to the month boundary, whose staged tick has its own cost (branch 6 S3).
        var ticks = TicksBeforeMonth(campaign.Time);
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();

        campaign.Execute(new AdvanceCampaignTime(ticks));

        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        var simulatedDays = campaign.DaysPassed - daysBefore;
        Assert.True(simulatedDays > 0);
        Assert.InRange(allocated, 0, 16_384L * (simulatedDays + 1));
    }

    /// <summary>Five-second ticks from <paramref name="time"/> up to, not including, the next month boundary.</summary>
    private static int TicksBeforeMonth(CampaignTime time)
    {
        var ticks = 0;
        while (true)
        {
            time = time.Advance(out var highest);
            if (highest == CampaignTimeTrigger.OneMonth) return ticks;
            ticks++;
        }
    }

    internal static RuntimeContent LoadFixture() =>
        ContentSnapshotBuilder.Build(TestFixtures.CreateRuntimeRuleLinkingPlan()).Content;

    internal static CampaignState Create(RuntimeContent content, NewCampaignRequest? request = null) =>
        CampaignFactory.Create(content, request ?? Request(), new SplitMix64RandomSource(42), new FixedClock());

    internal static NewCampaignRequest Request() => new(
        new CampaignId(Guid.Parse("11111111-2222-3333-4444-555555555555")),
        "Campaign",
        "runtime-master",
        ["runtime-master", "runtime-addon"],
        CampaignDifficulty.Beginner);

    internal sealed class FixedClock : ICampaignClock
    {
        public DateTimeOffset UtcNow => new(2026, 9, 2, 20, 0, 0, TimeSpan.Zero);
    }
}
