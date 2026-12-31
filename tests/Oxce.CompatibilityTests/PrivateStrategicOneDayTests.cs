using System.Text.Json;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Bootstrap;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The 2026-12-13 audit's measurements (step 3), on every staged campaign save at the one-day speed, a headless player
/// answering every window:
/// <list type="bullet">
/// <item>ST2: three game days, each timed with its allocation, ticks and promoted ticks (ADR 0035, "Promotion").</item>
/// <item>ADR 0058: the same three days with no tick on a shadow (<see cref="CampaignState.NeverPromoted"/>, the control), as the
/// game plays them (from the half hour), and with every tick promoted from ten minutes (a number for the maintainer's decision
/// only). The levels take turns, in two unmeasured rounds for the JIT and then in measured ones, and the round with the
/// median time is kept; each ends in the control's state with the control's events. A profiled day more tells what a promoted tick's steps cost.</item>
/// <item>ST1 as a regression check (ADR 0048, part 1): one day played again with every forecast work budget divided by 2, 5,
/// 10, 20 and so on up to 10,000 (<see cref="ForecastLimits.WorkBoundDivisor"/>) until a tick preflight meets a budget, which
/// only a ten-minute or five-second tick can (ADR 0058), so a save need not. Each divided day must stop where the undivided day
/// stops: a tick past a budget is promoted, never refused. The largest divisor at which no preflight met a budget is the
/// save's headroom, recorded where one was met; the campaign budget's peak charge is at most the budget divided by it.</item>
/// <item>ADR 0058, the test of a five-second tick's events: the three days once more, unmeasured, and one at the shortest speed, at
/// which hunters look for targets in every tick. Each five-second tick is asked beside today's preflight, which may not refuse or mark
/// one that the test calls direct, budgets excepted; the ticks that it would promote are counted by their event.</item>
/// </list>
/// The measurements go to artifacts/private-one-day-measurements.json; nothing is asserted about their size.
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateStrategicOneDayTests
{
    // Real mods run with the production forecast work bounds (branch 6 S3).
    public PrivateStrategicOneDayTests() => Oxce.Gameplay.Campaigns.World.CampaignWorld.ProductionWorkBounds = true;

    private const int TicksPerDay = 17_280;
    private const int Days = 3;
    private const int WarmupRounds = 2;
    private const int MeasuredRounds = 5;
    private static readonly CampaignTimeTrigger[] Levels = [CampaignState.NeverPromoted, CampaignState.PromotionLevel, CampaignTimeTrigger.TenMinutes];
    private static readonly long[] Divisors = [2, 5, 10, 20, 50, 100, 200, 500, 1_000, 2_000, 5_000, 10_000];
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private sealed record Day(double Milliseconds, long AllocatedBytes, int Ticks, long PromotedTicks);

    /// <param name="PromotedTickMicroseconds">The profiled day's time per promoted tick, by the step's name.</param>
    private sealed record Level(string From, List<Day> Days, double SteadyDayMilliseconds, double SteadyDayAllocatedMegabytes,
        double PromotedTicksPerDay, Dictionary<string, double> PromotedTickMicroseconds);

    [Fact]
    public void EveryStagedSavePlaysDaysAtTheOneDaySpeedAndKeepsItsForecastHeadroom()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        Assert.SkipUnless(Directory.Exists(TestFixtures.RepositoryPath("fixtures", "private", "saves")), "Private saves are not staged.");
        // The staged mode's level, or comparing new shadows, would time the verification's own copies, not the game's.
        CampaignState.PromotedFrom = CampaignState.PromotionLevel;
        CampaignState.ComparedShadows = 0;
        var cacheDirectory = Directory.CreateTempSubdirectory("oxce-private-one-day-cache-");
        List<object> measurements = [];
        try
        {
            foreach (var (master, addon, family) in new[]
            {
                ("xcom1", "-", "vanilla-ufo"), ("xcom2", "-", "vanilla-tftd"), ("40k", "40k_ROSIGMA_edits", "modded/rosigma"),
            })
            {
                var request = InstallationLoadRequest.ForMasterAndAddOn(installation, master, addon, new("Extended", "8.6.1.0"));
                var loaded = InstallationContentLoader.Load(request, new() { Cache = new() { DirectoryPath = cacheDirectory.FullName } },
                    cancellationToken: TestContext.Current.CancellationToken);
                Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
                var content = loaded.Content!;
                var options = new OxceSaveLoadOptions(request.MasterId, request.ActiveMods.ToHashSet(StringComparer.Ordinal),
                    new Oxce.Formats.Yaml.YamlReadOptions { MaxBytes = 32 * 1024 * 1024, MaxNodes = 2_000_000 });
                var directory = TestFixtures.RepositoryPath("fixtures", "private", "saves", family);
                foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Where(static path => !PrivateBattleDeploymentSaveTests.IsGenerated(path))
                    .Where(path => Path.GetExtension(path) is ".sav" or ".asav").Order(StringComparer.Ordinal))
                {
                    var name = Path.GetRelativePath(directory, file).Replace('\\', '/');
                    if (name.StartsWith("battlescape/", StringComparison.Ordinal)) continue;
                    var label = family + "/" + name;
                    CampaignState Load() => OxceSaveAdapter.LoadFile(file, content, new SplitMix64RandomSource(17), options).Campaign;

                    var levels = Enumerable.Range(0, Levels.Length).Select(static _ => new List<List<Day>>()).ToArray();
                    string? stop = null;
                    CampaignSnapshot? control = null;
                    string[]? controlEvents = null;
                    for (var round = -WarmupRounds; round < MeasuredRounds; round++)
                        for (var index = 0; index < Levels.Length; index++)
                        {
                            CampaignState.PromotedFrom = Levels[index];
                            try
                            {
                                var campaign = Load();
                                List<ICampaignEvent> raised = [];
                                var (days, reason) = PlayDays(campaign, raised);
                                var events = StrategicWorldTestSupport.Described(raised).ToArray();
                                if (control is null) (stop, control, controlEvents) = (reason, campaign.Capture(), events);
                                Assert.True(reason == stop, $"{label} promoted from {Name(Levels[index])} stopped at '{reason}', not '{stop}'.");
                                Assert.Equal(controlEvents, events);
                                StrategicWorldTestSupport.AssertSameState(control, campaign.Capture());
                                if (Levels[index] == CampaignState.NeverPromoted) Assert.All(days, static day => Assert.Equal(0, day.PromotedTicks));
                                else if (stop is null) Assert.All(days, day => Assert.True(day.PromotedTicks >= (Levels[index] == CampaignTimeTrigger.TenMinutes ? 144 : 48)));
                                if (round >= 0) levels[index].Add(days);
                            }
                            finally { CampaignState.PromotedFrom = CampaignState.PromotionLevel; }
                        }

                    var fiveSecondEvents = CountedEvents(label, Load, control!, stop);

                    // The same first day with the budgets divided: it stops where the undivided day stops, by promotion past
                    // a budget, in the same state (audit S1-L4); the largest divisor at which no preflight met a budget is the
                    // headroom.
                    long headroom = 1;
                    long budgetMarksPastPeak = 0;
                    var undividedCampaign = Load();
                    var undivided = PlayDay(undividedCampaign).Stop;
                    var undividedState = undividedCampaign.Capture();
                    foreach (var divisor in Divisors)
                    {
                        var marks = ForecastLimits.BudgetMarks;
                        ForecastLimits.WorkBoundDivisor = divisor;
                        try
                        {
                            var divided = Load();
                            var (_, reason) = PlayDay(divided);
                            Assert.True(reason == undivided, $"{label} with the budgets divided by {divisor} stopped at '{reason}', not '{undivided}'.");
                            StrategicWorldTestSupport.AssertSameState(undividedState, divided.Capture());
                        }
                        finally { ForecastLimits.WorkBoundDivisor = 0; }
                        marks = ForecastLimits.BudgetMarks - marks;
                        budgetMarksPastPeak = marks;
                        if (marks != 0) break;
                        headroom = divisor;
                    }

                    measurements.Add(new
                    {
                        Family = family,
                        Save = name,
                        Stop = stop,
                        Levels = Levels.Select((from, index) => Measured(from, levels[index], ProfiledSteps(Load(), from))).ToList(),
                        FiveSecondEventsPerDay = fiveSecondEvents,
                        // Null where no short tick met a budget: no forecast that charges one ran.
                        ForecastHeadroomAtLeast = budgetMarksPastPeak > 0 ? headroom : (long?)null,
                        PeakCampaignBudgetChargeAtMost = budgetMarksPastPeak > 0 ? 1_000_000 / headroom : (long?)null,
                        BudgetMarksPastPeak = budgetMarksPastPeak,
                    });
                }
            }
            Assert.NotEmpty(measurements);
        }
        finally
        {
            cacheDirectory.Delete(recursive: true);
            var record = TestFixtures.RepositoryPath("artifacts", "private-one-day-measurements.json");
            Directory.CreateDirectory(Path.GetDirectoryName(record)!);
            File.WriteAllText(record, JsonSerializer.Serialize(measurements, Indented));
        }
    }

    /// <summary>The five-second ticks a day that the test of the events would promote, by the event, at the longest and the shortest speed.</summary>
    private static Dictionary<string, Dictionary<string, double>> CountedEvents(string label, Func<CampaignState> load, CampaignSnapshot control, string? stop)
    {
        Dictionary<string, Dictionary<string, double>> counted = [];
        foreach (var speed in new[] { CampaignTimeSpeed.OneDay, CampaignTimeSpeed.FiveSeconds })
        {
            var record = new CampaignState.FiveSecondEventRecord();
            CampaignState.FiveSecondEvents = record;
            try
            {
                var campaign = load();
                double days;
                if (speed == CampaignTimeSpeed.OneDay)
                {
                    var (played, reason) = PlayDays(campaign, []);
                    Assert.Equal(stop, reason);
                    StrategicWorldTestSupport.AssertSameState(control, campaign.Capture());
                    days = played.Sum(static day => (double)day.Ticks) / TicksPerDay;
                }
                else days = (double)PlayDay(campaign, speed: speed).Day.Ticks / TicksPerDay;
                Assert.True(record.Missed.Count == 0, $"{label}: the test of the events calls ticks direct for which today's preflight says {string.Join(" | ", record.Missed)}");
                // Every five-second tick is asked, but for those that a window or a choice holds.
                Assert.InRange(record.Ticks.Values.Sum(), 1, (int)Math.Ceiling(days * TicksPerDay) + 100);
                var due = record.Ticks.Where(static pair => pair.Key != Oxce.Gameplay.Campaigns.World.FiveSecondEvent.None).ToArray();
                counted[speed.ToString()] = due.OrderBy(static pair => pair.Key).ToDictionary(static pair => pair.Key.ToString(), pair => Math.Round(pair.Value / days, 1));
                counted[speed.ToString()]["All"] = Math.Round(due.Sum(static pair => pair.Value) / days, 1);
            }
            finally { CampaignState.FiveSecondEvents = null; }
        }
        return counted;
    }

    private static (List<Day> Days, string? Stop) PlayDays(CampaignState campaign, List<ICampaignEvent> events)
    {
        List<Day> days = [];
        string? stop = null;
        for (var day = 0; day < Days && stop is null; day++)
        {
            var (measured, reason) = PlayDay(campaign, events);
            days.Add(measured);
            stop = reason;
        }
        return (days, stop);
    }

    /// <summary>The later days are the steady state: the first holds what a save's first ticks owe (a month, overdue waves).</summary>
    private static Level Measured(CampaignTimeTrigger from, List<List<Day>> rounds, Dictionary<string, double> steps)
    {
        var days = rounds.OrderBy(Milliseconds).ElementAt(rounds.Count / 2);
        return new(Name(from), days, Math.Round(Milliseconds(days), 1),
            Math.Round(Steady(days).Average(static d => d.AllocatedBytes) / 1048576.0, 1), Math.Round(days.Average(static d => (double)d.PromotedTicks), 1), steps);

        static IEnumerable<Day> Steady(List<Day> days) => days.Count > 1 ? days.Skip(1) : days;
        static double Milliseconds(List<Day> days) => Steady(days).Average(static d => d.Milliseconds);
    }

    private static string Name(CampaignTimeTrigger from) => from == CampaignState.NeverPromoted ? "none" : from.ToString();

    private static Dictionary<string, double> ProfiledSteps(CampaignState campaign, CampaignTimeTrigger from)
    {
        var profile = new CampaignTimeProfile();
        campaign.TimeProfile = profile;
        CampaignState.PromotedFrom = from;
        try { PlayDay(campaign); }
        finally { CampaignState.PromotedFrom = CampaignState.PromotionLevel; }
        return profile.Entries.Where(static entry => entry.Name.StartsWith(CampaignTimeProfile.PromotionPrefix, StringComparison.Ordinal))
            .ToDictionary(static entry => entry.Name[CampaignTimeProfile.PromotionPrefix.Length..],
                static entry => Math.Round(entry.Elapsed.TotalMicroseconds / entry.Calls, 1));
    }

    /// <summary>One game day, at the one-day speed unless another is given, answering windows; the reason it stopped early, or null.</summary>
    private static (Day Day, string? Stop) PlayDay(CampaignState campaign, List<ICampaignEvent>? events = null,
        CampaignTimeSpeed speed = CampaignTimeSpeed.OneDay)
    {
        var promoted = CampaignState.PromotedTicks;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var ticks = 0;
        string? stop = null;
        for (var step = 0; ticks < TicksPerDay && step < 10_000; step++)
        {
            var result = campaign.Execute(new AdvanceCampaignTime(TicksPerDay - ticks) { SelectedSpeed = speed });
            events?.AddRange(result.Events);
            ticks += result.Events.OfType<CampaignTimeAdvanced>().SingleOrDefault()?.Summary.TickCount ?? 0;
            if (campaign.Ending != 0)
            {
                stop = "ended";
                break;
            }
            if (result.Events.OfType<CampaignActionBlocked>().LastOrDefault()?.Reason is { } reason &&
                !PrivateStrategicWorldTests.AnswerBranchFiveChoices(campaign, reason))
            {
                stop = reason;
                break;
            }
        }
        watch.Stop();
        return (new Day(Math.Round(watch.Elapsed.TotalMilliseconds, 1), GC.GetAllocatedBytesForCurrentThread() - allocated, ticks,
            CampaignState.PromotedTicks - promoted), stop);
    }
}
