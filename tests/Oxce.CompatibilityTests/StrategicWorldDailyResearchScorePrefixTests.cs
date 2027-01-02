using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldDailyResearchScorePrefixTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void SignedDailyScorePrefixesMatchNativeOrderedCapacityAndReloads(int mode)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-hunting");
        var content = Content(mode);
        HashSet<int> seen = [];
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var initial = StrategicWorldDailyResearchQuantityTests.Snapshot(content, seed, false) with
            { ResearchScores = [mode == 0 ? int.MinValue + 2 : int.MaxValue - 2] };
            var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed));
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            var choice = after.CompletedResearch.Contains("EQUIV_A") ? 0 : 1;
            seen.Add(choice);
            var expected = TestFixtures.Rows(oracle.RootElement, "researchDailyScorePrefixRows").Single(row => row[0].GetInt32() == mode && row[1].GetInt32() == choice);
            Assert.Equal(expected[4].GetInt64(), (long)after.ResearchScores[^1] - initial.ResearchScores[^1]);
            Assert.Equal(expected[5].GetInt32() - 1, after.Bases[0].Items.GetValueOrDefault("SUPPLY"));
            Assert.Equal(expected[7].GetInt32(), after.NextIds["EQUIV_COUNTER"]);
            Assert.DoesNotContain("UNREACHED_AUTO", after.CompletedResearch);
            Assert.Equal("STR_OUT", after.Bases[0].Crafts[0].Logistics!.Status);
            Assert.True(Assert.Single(after.World.Ufos).Hunting);
            var control = CampaignState.Restore(after, content, new SplitMix64RandomSource(seed));
            campaign = ReloadRepeatedly(content, campaign, seed, "daily-score-prefix.sav", 3, after);
            AssertContinuesLike(control, campaign, 1);
            // The native extremes of the month's score on the way: a start from which they fit plays, one further does not.
            var (lowest, highest) = (expected[2].GetInt64(), expected[3].GetInt64());
            if (lowest < 0) AssertBoundary(initial, (int)(int.MinValue - lowest), -1);
            if (highest > 0) AssertBoundary(initial, (int)(int.MaxValue - highest), 1);
        }
        Assert.Equal(2, seen.Count);

        void AssertBoundary(CampaignSnapshot initial, int score, int further)
        {
            AdvanceUnblocked(At(score), 1);
            AssertTimeRefused(At(score + further), OutOfRange("the day's tick"));

            CampaignState At(int start) => CampaignState.Restore(initial with { ResearchScores = [start] }, content, new SplitMix64RandomSource(initial.RandomState));
        }
    }

    [Fact]
    public void FutureSiteAutomaticScoreDoesNotInflateTheDailyReservation()
    {
        TestFixtures.LoadVerifiedManifest("strategic-hunting");
        var content = StrategicWorldDailyResearchQuantityContextTests.Content(0);
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var initial = StrategicWorldDailyResearchQuantityTests.Snapshot(content, seed, true) with { ResearchScores = [int.MaxValue - 5] };
            var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed));
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            Assert.Equal(int.MaxValue, after.ResearchScores[^1]);
            Assert.Contains("SITE", after.CompletedResearch);
            Assert.DoesNotContain("SITE_AUTO", after.CompletedResearch);
            Assert.Empty(after.World.MissionSites);
            Assert.Equivalent(after, Reload(content, campaign, seed, "daily-before-site-score.sav").Capture(), strict: true);
        }
    }

    internal static RuntimeContent Content(int mode, string extra = "") =>
        StrategicWorldDailyResearchQuantityTests.Content(false, extra: extra,
            extraResearch: $"  - {{name: CORE, points: {(mode == 0 ? -4 : 4)}}}\n  - {{name: EQUIV_A, points: {(mode == 0 ? 3 : -3)}}}\n  - {{name: EQUIV_B, points: {(mode == 0 ? 2 : -2)}}}\n  - {{name: FUTURE_GATE, cost: 1}}\n  - {{name: UNREACHED_AUTO, cost: 0, points: 99, dependencies: [FUTURE_GATE]}}");
}
