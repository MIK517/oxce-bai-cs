using System.Text.Json;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldDailyResearchQuantityTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VariableDailyQuantitiesComposeWithFuelAndLaterSiteResearch(bool withSite)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-hunting");
        var content = Content(withSite);
        HashSet<int> seen = [];
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var initial = Snapshot(content, seed, withSite);
            var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed));
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            var choice = after.CompletedResearch.Contains("EQUIV_A") ? 0 : 1;
            seen.Add(choice);
            var expected = TestFixtures.Rows(oracle.RootElement, "researchDailyQuantityRows").Single(row => row[0].GetInt32() == choice && row[1].GetInt32() == (withSite ? 1 : 0));
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[] { choice, withSite ? 1 : 0, after.Bases[0].Items.GetValueOrDefault("SUPPLY"),
                QueuedTransfers(initial, after), after.NextIds["EQUIV_COUNTER"], after.ResearchScores[^1] - initial.ResearchScores[^1], after.CompletedResearch.Contains("SITE_AUTO") ? 1 : 0 });
            TestFixtures.AssertJsonEqual(expected, actual);
            Assert.Equal("STR_OUT", after.Bases[0].Crafts[0].Logistics!.Status);
            Assert.True(Assert.Single(after.World.Ufos).Hunting);
            Assert.Empty(after.World.MissionSites);
            var control = CampaignState.Restore(after, content, new SplitMix64RandomSource(seed));
            campaign = ReloadRepeatedly(content, campaign, seed, "daily-variable-quantities.sav", 3, after);
            AssertContinuesLike(control, campaign, 1);
        }
        Assert.Equal(2, seen.Count);
    }

    [Fact]
    public void RewardsWithDifferentArrivalsRunOnAShadow()
    {
        TestFixtures.LoadVerifiedManifest("strategic-hunting");
        var content = Content(false, extraResearch: "  - {name: EQUIV_B, spawnedItemList: [SUPPLY]}");
        var campaign = CampaignState.Restore(Snapshot(content, 17, false), content, new SplitMix64RandomSource(17));
        AssertTimePromoted(campaign);
    }

    internal static RuntimeContent Content(bool withSite, int minimum = 2, int maximum = 3, string extra = "", string extraResearch = "") =>
        StrategicWorldResearchStockAlternativesTests.Content(false, minimum, otherCount: maximum,
            extra: (withSite ? StrategicWorldSiteResearchTests.Deployment.Replace("unlockedResearchOnDespawn: CORE", "unlockedResearchOnDespawn: SITE", StringComparison.Ordinal) : "") + "\n" + extra,
            extraResearch: "  - {name: UNLOCK, cost: 1}\n  - {name: SITE, cost: 1, points: 3}\n  - {name: SITE_AUTO, cost: 0, points: 0, dependencies: [SITE], needItem: true, neededItem: SUPPLY}\n" + extraResearch);

    internal static CampaignSnapshot Snapshot(RuntimeContent content, ulong seed, bool withSite)
    {
        var initial = StrategicWorldResearchStockAlternativesTests.Snapshot(content, seed);
        return withSite ? initial with { World = initial.World with { MissionSites = StrategicWorldSiteResearchTests.Snapshot(content).World.MissionSites } } : initial;
    }
}
