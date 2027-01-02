using System.Text.Json;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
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
/// <item>ADR 0058: the same three days with no tick on a shadow (<see cref="CampaignState.NeverPromoted"/>, the control) and as the
/// game plays them (from ten minutes, and a five-second tick for an event). The two take turns, in unmeasured rounds until the
/// runtime has compiled nothing in two rounds in a row, and then in measured ones, and the round with the median time is kept; each
/// ends in the control's state with the control's events. Each day tells how many methods were compiled in it and how long the
/// garbage collector held it. A profiled day more tells what a promoted tick's steps and the test of the events cost.</item>
/// <item>The five-second ticks a day that an event promotes, by their event, at the longest speed and on one day at the shortest, at
/// which hunters look for targets in every tick.</item>
/// </list>
/// The measurements go to artifacts/private-one-day-measurements.json; nothing is asserted about their size.
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateStrategicOneDayTests
{
    // A day of a real mod costs too much with every five-second tick on a shadow (ADR 0058).
    public PrivateStrategicOneDayTests() => CampaignState.FiveSecondShare = CampaignState.RealModFiveSecondShare;

    private const int TicksPerDay = 17_280;
    private const int Days = 3;
    private const int QuietRounds = 2;
    private const int MaximumWarmupRounds = 40;
    // Beside other tests, which compile their own methods all the time, no round is quiet.
    private static readonly TimeSpan MaximumWarmup = TimeSpan.FromSeconds(15);
    private const int MeasuredRounds = 5;
    private static readonly CampaignTimeTrigger[] Levels = [CampaignState.NeverPromoted, CampaignState.PromotionLevel];
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private sealed record Day(double Milliseconds, long AllocatedBytes, int Ticks, long PromotedTicks, int CompiledMethods, double CollectorMilliseconds);

    /// <param name="Microseconds">The profiled day's time per call: of a promoted tick's steps, by name, and of the test of a five-second tick's events.</param>
    private sealed record Level(string From, List<Day> Days, double SteadyDayMilliseconds, double SteadyDayAllocatedMegabytes,
        double PromotedTicksPerDay, Dictionary<string, double> Microseconds);

    [Fact]
    public void EveryStagedSavePlaysDaysAtTheOneDaySpeedLikeItsControl()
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
                    List<int> warmup = [];
                    var warming = System.Diagnostics.Stopwatch.StartNew();
                    while (levels[^1].Count < MeasuredRounds)
                    {
                        var warm = levels[0].Count > 0 || warmup.Count == MaximumWarmupRounds || warming.Elapsed > MaximumWarmup || (warmup.Count >= QuietRounds && warmup[^QuietRounds..].All(static count => count == 0));
                        var compiledInRound = 0;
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
                                else if (stop is null) Assert.All(days, day => Assert.True(day.PromotedTicks >= 144));
                                compiledInRound += days.Sum(static day => day.CompiledMethods);
                                if (warm) levels[index].Add(days);
                            }
                            finally { CampaignState.PromotedFrom = CampaignState.PromotionLevel; }
                        }
                        if (!warm) warmup.Add(compiledInRound);
                    }

                    var fiveSecondEvents = CountedEvents(Load, control!, stop);

                    measurements.Add(new
                    {
                        Family = family,
                        Save = name,
                        Stop = stop,
                        WarmupCompiledMethods = warmup,
                        Levels = Levels.Select((from, index) => Measured(from, levels[index], ProfiledSteps(Load(), from))).ToList(),
                        FiveSecondEventsPerDay = fiveSecondEvents,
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

    /// <summary>The five-second ticks a day that an event promotes, by the event, at the longest and the shortest speed.</summary>
    private static Dictionary<string, Dictionary<string, double>> CountedEvents(Func<CampaignState> load, CampaignSnapshot control, string? stop)
    {
        Dictionary<string, Dictionary<string, double>> counted = [];
        foreach (var speed in new[] { CampaignTimeSpeed.OneDay, CampaignTimeSpeed.FiveSeconds })
        {
            Dictionary<FiveSecondEvent, int> record = [];
            CampaignState.FiveSecondEvents = record;
            var promoted = CampaignState.PromotedTicks;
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
                var due = record.Where(static pair => pair.Key != FiveSecondEvent.None).ToArray();
                // The other promoted ticks are the ten-minute and longer ones; a stop can refuse the last.
                Assert.InRange(CampaignState.PromotedTicks - promoted - due.Sum(static pair => pair.Value), (long)(days * 144) - 1, (long)(days * 144) + 1);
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
        return profile.Entries.Where(static entry => entry.Name == CampaignTimeProfile.FiveSecondEvents ||
                entry.Name.StartsWith(CampaignTimeProfile.PromotionPrefix, StringComparison.Ordinal))
            .ToDictionary(static entry => entry.Name.Replace(CampaignTimeProfile.PromotionPrefix, "", StringComparison.Ordinal),
                static entry => Math.Round(entry.Elapsed.TotalMicroseconds / entry.Calls, 2));
    }

    /// <summary>One game day, at the one-day speed unless another is given, answering windows; the reason it stopped early, or null.</summary>
    private static (Day Day, string? Stop) PlayDay(CampaignState campaign, List<ICampaignEvent>? events = null,
        CampaignTimeSpeed speed = CampaignTimeSpeed.OneDay)
    {
        var promoted = CampaignState.PromotedTicks;
        var compiled = System.Runtime.JitInfo.GetCompiledMethodCount();
        var collector = GC.GetTotalPauseDuration();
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
            CampaignState.PromotedTicks - promoted, (int)(System.Runtime.JitInfo.GetCompiledMethodCount() - compiled),
            Math.Round((GC.GetTotalPauseDuration() - collector).TotalMilliseconds, 1)), stop);
    }
}
