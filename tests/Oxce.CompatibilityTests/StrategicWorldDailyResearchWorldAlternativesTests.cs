using System.Text.Json;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldDailyResearchWorldAlternativesTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void EachRewardLeavesItsNativeStateAndDiary(int mode)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-hunting");
        using var diary = TestFixtures.ReadVerifiedExpected("strategic-research-diary-execution");
        var content = StrategicWorldResearchStockAlternativesTests.Content(false, 2, otherPoints: mode == 0 ? 2 : 1, rewardLookup: mode == 1, extraResearch: "  - {name: UNLOCK, cost: 1}");
        HashSet<int> choices = [];
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var campaign = CampaignState.Restore(StrategicWorldResearchStockAlternativesTests.Snapshot(content, seed), content, new SplitMix64RandomSource(seed));
            var before = campaign.Capture();
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            var choice = after.CompletedResearch.Contains("EQUIV_A") ? 0 : 1;
            choices.Add(choice);
            var row = TestFixtures.Rows(oracle.RootElement, "researchScopedRewardRows").Single(row => row[0].GetInt32() == mode && row[1].GetInt32() == choice);
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[] { mode, choice, after.CompletedResearch.Contains("EQUIV_Z"),
                after.Bases[0].Items.GetValueOrDefault("SUPPLY") + 1, QueuedTransfers(before, after), after.NextIds["EQUIV_COUNTER"], after.ResearchScores[^1] - before.ResearchScores[^1] });
            TestFixtures.AssertJsonEqual(row, actual);
            var expectedDiary = TestFixtures.Rows(diary.RootElement, "stockScopeRows").Single(row => row[0].GetInt32() == mode && row[1].GetInt32() == choice);
            Assert.Equal(expectedDiary[2].EnumerateArray().Select(entry => entry.GetString()), after.ResearchDiary.Select(entry => entry.RuleId));
            campaign = ReloadRepeatedly(content, campaign, seed, "daily-world-alternatives.sav", 3, after);
        }
        Assert.Equal(2, choices.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void DailyExactAlternativesComposeWithLaterSiteResearch(int mode)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-hunting");
        var content = SiteContent(mode);
        HashSet<int> choices = [];
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var campaign = CampaignState.Restore(SiteSnapshot(content, seed), content, new SplitMix64RandomSource(seed));
            var before = campaign.Capture();
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            var choice = after.CompletedResearch.Contains("EQUIV_A") ? 0 : 1;
            choices.Add(choice);
            var row = TestFixtures.Rows(oracle.RootElement, "researchDailySiteAlternativeRows").Single(row => row[0].GetInt32() == mode && row[1].GetInt32() == choice);
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[] { mode, choice, after.Bases[0].Items.GetValueOrDefault("SUPPLY"), after.NextIds["EQUIV_COUNTER"],
                after.ResearchScores[^1] - before.ResearchScores[^1], after.CompletedResearch.Contains("SITE_AUTO") ? 1 : 0, after.CompletedResearch.Contains("EQUIV_A") ? 1 : 0,
                after.CompletedResearch.Contains("EQUIV_B") ? 1 : 0, after.CompletedResearch.Contains("EQUIV_Z") ? 1 : 0 });
            TestFixtures.AssertJsonEqual(row, actual);
            Assert.Contains("SITE", after.CompletedResearch);
            Assert.Empty(after.World.MissionSites);
            var expectedDiary = new List<string> { "CORE", choice == 0 ? "EQUIV_A" : "EQUIV_B" };
            if (mode == 1 && choice == 0) expectedDiary.Add("EQUIV_Z");
            expectedDiary.Add("SITE");
            if (choice == 0) expectedDiary.Add("SITE_AUTO");
            Assert.Equal(expectedDiary, after.ResearchDiary.Select(entry => entry.RuleId));
            var control = CampaignState.Restore(after, content, new SplitMix64RandomSource(seed));
            campaign = ReloadRepeatedly(content, campaign, seed, "daily-alternative-site.sav", 3, after);
            AssertContinuesLike(control, campaign, 1);
        }
        Assert.Equal(2, choices.Count);
    }

    internal static Oxce.Mods.Rulesets.Content.RuntimeContent SiteContent(int mode, string extra = "", string research = "") =>
        StrategicWorldResearchStockAlternativesTests.Content(false, 2, otherPoints: mode == 0 ? 2 : 1, rewardLookup: mode == 1,
            extra: StrategicWorldSiteResearchTests.Deployment.Replace("unlockedResearchOnDespawn: CORE", "unlockedResearchOnDespawn: SITE", StringComparison.Ordinal) + "\n" + extra,
            extraResearch: "  - {name: UNLOCK, cost: 1}\n  - {name: SITE, cost: 1, points: 3}\n  - {name: SITE_AUTO, cost: 0, points: 0, dependencies: [SITE, EQUIV_A]}\n" + research);

    internal static CampaignSnapshot SiteSnapshot(Oxce.Mods.Rulesets.Content.RuntimeContent content, ulong seed)
    {
        var initial = StrategicWorldResearchStockAlternativesTests.Snapshot(content, seed);
        return initial with { World = initial.World with { MissionSites = StrategicWorldSiteResearchTests.Snapshot(content).World.MissionSites } };
    }
}
