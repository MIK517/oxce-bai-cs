using System.Text.Json;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;
using static Oxce.CompatibilityTests.StrategicWorldDailyResearchWorldAlternativesTests;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldDailyResearchSiteAlternativeAcceptanceTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public void SiteEventsRequireInterruptionOnEveryDailyResearchPath(int mode, bool guaranteed)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-hunting");
        var rows = TestFixtures.Rows(oracle.RootElement, "researchDailySiteAlternativeRows").Where(row => row[0].GetInt32() == mode).ToArray();
        Assert.Equal(2, rows.Select(row => row[5].GetInt32()).Distinct().Count());
        var content = SiteContent(mode, "    despawnEvents: {SITE_EVENT: 1}\nevents:\n  - {name: SITE_EVENT, interruptResearch: " + (guaranteed ? "SITE" : "SITE_AUTO") + "}");
        if (!guaranteed)
        {
            var campaign = Reload(content, CampaignState.Restore(SiteSnapshot(content, 17), content, new SplitMix64RandomSource(17)), 17, "daily-site-event-guard.sav");
            AssertEventTickRuns(campaign, popped: ["SITE_EVENT"]);
            return;
        }
        HashSet<bool> outcomes = [];
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var campaign = CampaignState.Restore(SiteSnapshot(content, seed), content, new SplitMix64RandomSource(seed));
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            outcomes.Add(after.CompletedResearch.Contains("SITE_AUTO"));
            Assert.Contains("SITE", after.CompletedResearch);
            Assert.Empty(after.World.MissionSites);
            Assert.Empty(after.World.Events);
            campaign = ReloadRepeatedly(content, campaign, seed, "daily-site-suppressed-event.sav", 3, after);
        }
        Assert.Equal(2, outcomes.Count);
    }

    [Fact]
    public void SiteGrantKeepsEachDailyPathsActiveProjects()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-hunting");
        var content = SiteContent(0, research: "  - {name: EQUIV_A, disables: [ACTIVE]}\n  - {name: SITE, reenables: [ACTIVE]}\n  - {name: ACTIVE, cost: 0, points: 2, dependencies: [SITE]}");
        HashSet<int> choices = [];
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var initial = SiteSnapshot(content, seed);
            initial = initial with { Bases = [initial.Bases[0] with { Research = [.. initial.Bases[0].Research, new("ACTIVE", 0, 0, 5)] }] };
            var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed));
            var before = campaign.Capture();
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            var choice = after.CompletedResearch.Contains("EQUIV_A") ? 0 : 1;
            choices.Add(choice);
            var row = TestFixtures.Rows(oracle.RootElement, "researchDailySiteActiveRows").Single(row => row[0].GetInt32() == choice);
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[] { choice, after.Bases[0].Research.Count, after.CompletedResearch.Contains("ACTIVE") ? 1 : 0,
                after.ResearchRuleStatus.GetValueOrDefault("ACTIVE"), after.ResearchScores[^1] - before.ResearchScores[^1], after.NextIds["EQUIV_COUNTER"] });
            TestFixtures.AssertJsonEqual(row, actual);
            Assert.Equal(choice == 0, after.ResearchDiary.Any(entry => entry.RuleId == "ACTIVE"));
            campaign = ReloadRepeatedly(content, campaign, seed, "daily-site-active-project.sav", 3, after);
        }
        Assert.Equal(2, choices.Count);
    }

    [Fact]
    public void DailySiteResearchScoreCapacityChecksEveryPathBeforeMutation()
    {
        TestFixtures.LoadVerifiedManifest("strategic-hunting");
        var content = SiteContent(0);
        var initial = SiteSnapshot(content, 17) with { ResearchScores = [int.MaxValue - 5] };
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        AssertTimeBlocked(campaign, "Mission research score exceeds the supported range.");
        initial = initial with { ResearchScores = [int.MaxValue - 6] };
        campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        AdvanceUnblocked(campaign, 1);
        Assert.InRange(campaign.Capture().ResearchScores[^1], int.MaxValue - 1, int.MaxValue);
        Reload(content, campaign, 17, "daily-site-score-capacity.sav");
    }

    [Fact]
    public void AFullResearchDiaryRefusesTheSitesGrantInTheDaysTick()
    {
        TestFixtures.LoadVerifiedManifest("strategic-hunting");
        var content = SiteContent(1);
        var initial = SiteSnapshot(content, 17) with { ResearchDiarySequence = ulong.MaxValue - 4 };
        AssertTimeRefusedByItsDraws(content, initial, "Mission research diary exceeds its supported population or identity range.",
            static after => !after.CompletedResearch.Contains("SITE_AUTO"));
    }
}
