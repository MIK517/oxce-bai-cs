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
/// <item>ST2: three game days, each timed with its allocation, ticks, promoted ticks (ADR 0035, "Promotion") and staged ticks.</item>
/// <item>ST1: the forecasts' headroom: one day played again with every forecast work bound divided by 2, 5, 10, 20 and so
/// on up to 10,000 (<see cref="ForecastLimits.WorkBoundDivisor"/>); the largest divisor the day still plays with is how far below
/// its bounds the campaign's peak charge stays.</item>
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
    private static readonly long[] Divisors = [2, 5, 10, 20, 50, 100, 200, 500, 1_000, 2_000, 5_000, 10_000];
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private sealed record Day(double Milliseconds, long AllocatedBytes, int Ticks, long PromotedTicks, long StagedTicks);

    [Fact]
    public void EveryStagedSavePlaysDaysAtTheOneDaySpeedAndKeepsItsForecastHeadroom()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        Assert.SkipUnless(Directory.Exists(TestFixtures.RepositoryPath("fixtures", "private", "saves")), "Private saves are not staged.");
        // Staging every tick would time the verification's own copies, not the game's.
        CampaignState.StageEveryTick = false;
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

                    var campaign = Load();
                    List<Day> days = [];
                    string? stop = null;
                    for (var day = 0; day < Days && stop is null; day++)
                    {
                        var (measured, reason) = PlayDay(campaign);
                        days.Add(measured);
                        stop = reason;
                    }

                    // The same first day with the bounds divided: the largest divisor that plays it is the headroom.
                    long headroom = 1;
                    string? limitedBy = null;
                    foreach (var divisor in Divisors)
                    {
                        ForecastLimits.WorkBoundDivisor = divisor;
                        try
                        {
                            var (_, reason) = PlayDay(Load());
                            if (reason is not null && reason.Contains("work limit", StringComparison.Ordinal))
                            {
                                limitedBy = reason;
                                break;
                            }
                            headroom = divisor;
                        }
                        finally { ForecastLimits.WorkBoundDivisor = 0; }
                    }

                    measurements.Add(new
                    {
                        Family = family,
                        Save = name,
                        Stop = stop,
                        Days = days,
                        // The first day pays the JIT; the later days are the steady state.
                        SteadyDayMilliseconds = days.Count > 1 ? Math.Round(days.Skip(1).Average(static d => d.Milliseconds), 1) : days[0].Milliseconds,
                        SteadyDayAllocatedMegabytes = Math.Round((days.Count > 1 ? days.Skip(1).Average(static d => d.AllocatedBytes) : days[0].AllocatedBytes) / 1048576.0, 1),
                        PromotedTicksPerDay = Math.Round(days.Average(static d => (double)d.PromotedTicks), 1),
                        ForecastHeadroomAtLeast = headroom,
                        ForecastHeadroomLimitedBy = limitedBy,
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

    /// <summary>One game day at the one-day speed, answering windows; the reason it stopped early, or null.</summary>
    private static (Day Day, string? Stop) PlayDay(CampaignState campaign)
    {
        var promoted = CampaignState.PromotedTicks;
        var staged = CampaignState.StagedTicksOnThisThread;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var ticks = 0;
        string? stop = null;
        for (var step = 0; ticks < TicksPerDay && step < 10_000; step++)
        {
            var result = campaign.Execute(new AdvanceCampaignTime(TicksPerDay - ticks) { SelectedSpeed = CampaignTimeSpeed.OneDay });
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
            CampaignState.PromotedTicks - promoted, CampaignState.StagedTicksOnThisThread - staged), stop);
    }
}
