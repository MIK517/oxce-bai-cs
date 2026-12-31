using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Gameplay;

[Collection(AllocationMeasurement.Name)]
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

    [Theory]
    // GeoscapeState::time1Day reads the new day: the 10th and the 20th, or the days passed; other frequencies save never.
    [InlineData("0", 9, 30, true)]
    [InlineData("0", 19, 30, true)]
    [InlineData("0", 10, 30, false)]
    [InlineData("1", 5, 30, true)]
    [InlineData("10", 5, 29, true)]
    [InlineData("10", 9, 30, false)]
    [InlineData("11", 9, 32, false)]
    [InlineData("-1", 9, 32, false)]
    [InlineData(null, 9, 32, false)]
    public void TheDailySaveIsAskedForOnItsDays(string? frequency, int day, int daysPassed, bool due)
    {
        var content = LoadFixture();
        foreach (var (ironman, autosave) in new[] { (false, true), (false, false), (true, false) })
        {
            var snapshot = Create(content).Capture();
            snapshot = snapshot with
            {
                Time = new CampaignTime(1, day, 3, 1999, 23, 59, 55),
                DaysPassed = daysPassed,
                Identity = snapshot.Identity with { Ironman = ironman },
                Options = snapshot.Options with { Autosave = autosave },
            };
            var options = frequency is null ? null : UserOptions.Defaults.With("oxceGeoAutosaveFrequency", frequency);
            var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(0), userOptions: options);
            var requests = campaign.Execute(new AdvanceCampaignTime(2)).Events.OfType<CampaignSaveRequested>().ToArray();
            CampaignSaveRequested? expected = ironman ? new(CampaignSaveKind.Ironman) : autosave ? new(CampaignSaveKind.Autosave, Day: daysPassed + 1) : null;
            Assert.Equal(due && expected is not null ? [expected] : [], requests);
        }
    }

    [Fact]
    public void ARenamedCampaignKeepsTheRestOfItsIdentity()
    {
        var campaign = Create(LoadFixture());
        var identity = campaign.Identity;
        campaign.Rename("");
        Assert.Equal(identity with { Name = "" }, campaign.Identity);
        Assert.Equal("", campaign.Capture().Identity.Name);
        Assert.Throws<ArgumentNullException>(() => campaign.Rename(null!));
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
            Facilities = Array.AsReadOnly(new[] { facility with { X = 6 } }),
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
        // The handlers and their checks allocate nothing of their own; the copies of the longer ticks (ADR 0058) are measured below.
        CampaignState.PromotedFrom = CampaignState.NeverPromoted;
        var content = LoadFixture();
        var populated = CampaignFactory.Create(
            content, Request(), new SplitMix64RandomSource(7), new FixedClock());
        var snapshot = populated.Capture();
        // The class runs alone (the allocation collection): other tests' GCs and tier-up do not land bytes on this thread. GC.GetAllocatedBytesForCurrentThread counts whole allocation
        // contexts (up to 8 KiB), which the bound leaves room for.
        var campaign = CampaignState.Restore(snapshot with
        {
            Bases = snapshot.Bases.Select(state => state with { Crafts = [], Soldiers = [], Transfers = [] }).ToArray()
        }, content, new SplitMix64RandomSource(7));
        campaign.Execute(new AdvanceCampaignTime(1));
        // Up to the month boundary: the month tick opens the monthly report (branch 6 S3).
        var ticks = TicksBeforeMonth(campaign.Time);
        var allocatedBefore = AllocationMeasurement.Start();
        var result = campaign.Execute(new AdvanceCampaignTime(ticks));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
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

    [Theory]
    [InlineData(false, 16_384)]
    // The 48 half hours of a day each run on a copy of this small campaign: 6.1 MB measured 2026-12-31.
    [InlineData(true, 8_388_608)]
    public void PopulatedReadinessAdvanceHasABoundedPerDayAllocationBudget(bool promoted, long bytesPerDay)
    {
        // Measures unstaged ticks, also in a staging verification run (ADR 0035), without the tests' comparison of a new shadow.
        CampaignState.StageEveryTick = false;
        CampaignState.ComparedShadows = 0;
        if (!promoted) CampaignState.PromotedFrom = CampaignState.NeverPromoted;
        var campaign = CampaignFactory.Create(
            LoadFixture(), Request(), new SplitMix64RandomSource(7), new FixedClock());
        campaign.Execute(new AdvanceCampaignTime(1));
        var daysBefore = campaign.DaysPassed;
        // Up to the month boundary, whose tick has its own cost (branch 6 S3).
        var ticks = TicksBeforeMonth(campaign.Time);
        var allocatedBefore = AllocationMeasurement.Start();

        campaign.Execute(new AdvanceCampaignTime(ticks));

        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        var simulatedDays = campaign.DaysPassed - daysBefore;
        Assert.True(simulatedDays > 0);
        Assert.InRange(allocated, 0, bytesPerDay * (simulatedDays + 1));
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
