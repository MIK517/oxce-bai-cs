using System.Text.Json;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Bootstrap;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S12 (ADR 0038, ADR 0035 "Promotion"): the cost of promoting a tick on every staged campaign save. The
/// mechanism's own steps are timed (the shadow copy, the adoption of an unchanged shadow) and
/// one hour is played on a shadow and adopted, which must leave the campaign where a control that played the hour directly is.
/// The measurements go to artifacts/private-promotion-measurements.json.
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateStrategicPromotionTests
{
    // A day of a real mod costs too much with every five-second tick on a shadow (ADR 0058).
    public PrivateStrategicPromotionTests() => CampaignState.FiveSecondShare = CampaignState.RealModFiveSecondShare;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    [Fact]
    public void AdoptingAShadowOnEveryStagedSaveCostsLittleAndLeavesTheCampaignLikeAControl()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        Assert.SkipUnless(Directory.Exists(TestFixtures.RepositoryPath("fixtures", "private", "saves")), "Private saves are not staged.");
        var cacheDirectory = Directory.CreateTempSubdirectory("oxce-private-promotion-cache-");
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
                    var campaign = OxceSaveAdapter.LoadFile(file, content, new SplitMix64RandomSource(17), options).Campaign;
                    var control = OxceSaveAdapter.LoadFile(file, content, new SplitMix64RandomSource(17), options).Campaign;
                    List<double> shadowMilliseconds = [], adoptMilliseconds = [];
                    for (var run = 0; run < 3; run++)
                    {
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        var unchanged = campaign.CreateShadow();
                        shadowMilliseconds.Add(watch.Elapsed.TotalMilliseconds);
                        watch.Restart();
                        campaign.AdoptFrom(unchanged);
                        adoptMilliseconds.Add(watch.Elapsed.TotalMilliseconds);
                    }
                    // An unchanged shadow adopts to the same state.
                    StrategicWorldTestSupport.AssertSameState(control.Capture(), campaign.Capture());

                    // One hour played on a shadow and adopted is the hour played with no tick on a shadow.
                    var time = campaign.Time;
                    var shadow = campaign.CreateShadow();
                    var hour = new AdvanceCampaignTime(720) { SelectedSpeed = CampaignTimeSpeed.OneHour };
                    var shadowResult = shadow.Execute(hour);
                    var controlResult = StrategicWorldTestSupport.Direct(() => control.Execute(hour));
                    campaign.AdoptFrom(shadow);
                    Assert.Equal(controlResult.Events.Count, shadowResult.Events.Count);
                    StrategicWorldTestSupport.AssertSameState(control.Capture(), campaign.Capture());
                    Assert.NotEqual(time, campaign.Time);
                    Assert.Equal(control.Random.State, campaign.Random.State);

                    measurements.Add(new
                    {
                        Family = family,
                        Save = name,
                        ShadowCopyMilliseconds = Median(shadowMilliseconds),
                        AdoptionMilliseconds = Median(adoptMilliseconds),
                    });
                }
            }
            Assert.NotEmpty(measurements);
        }
        finally
        {
            cacheDirectory.Delete(recursive: true);
            var record = TestFixtures.RepositoryPath("artifacts", "private-promotion-measurements.json");
            Directory.CreateDirectory(Path.GetDirectoryName(record)!);
            File.WriteAllText(record, JsonSerializer.Serialize(measurements, Indented));
        }

        static double Median(List<double> values) => Math.Round(values.Order().ElementAt((values.Count - 1) / 2), 1);
    }
}
