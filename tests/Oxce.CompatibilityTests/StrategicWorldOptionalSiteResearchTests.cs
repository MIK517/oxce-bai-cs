using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldOptionalSiteResearchTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RandomDurationBirthsKeepActualGrantsInterruptionAndConditionalEventState(bool generated)
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        TestFixtures.LoadVerifiedManifest("strategic-site-timer");
        TestFixtures.LoadVerifiedManifest("strategic-alien-base-generation");
        var content = Content(generated, eventInterrupt: "BONUS");
        var seenExpired = false;
        var seenSurvived = false;
        for (ulong seed = 1; seed <= 32; seed++)
        {
            var initial = Snapshot(content, generated) with { RandomState = seed };
            var campaign = Reload(content, CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed)), seed, "optional-duration-before.sav");
            var control = CampaignState.Restore(initial with { World = initial.World with { MissionSites = [] } }, content, new SplitMix64RandomSource(seed));
            AdvanceUnblocked(control, 1);
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            var expired = after.World.MissionSites.Count != 2;
            Assert.Equal(expired, after.CompletedResearch.Contains("BONUS"));
            Assert.Equal(expired, Assert.Single(after.World.Missions).Interrupted);
            Assert.Equal(expired ? 2 : 1, after.ResearchDiary.Count);
            Assert.Equal("CORE", after.ResearchDiary[0].RuleId);
            if (expired) Assert.Equal("BONUS", after.ResearchDiary[1].RuleId);
            Assert.All(after.World.MissionSites, site => Assert.Equal(1800, site.SecondsRemaining));
            Assert.Empty(after.World.Events);
            Assert.Equal(control.Capture().RandomState, after.RandomState);
            Assert.Equivalent(control.Capture().World.MissionSites, after.World.MissionSites, strict: true);
            seenExpired |= expired;
            seenSurvived |= !expired;
            campaign = ReloadRepeatedly(content, campaign, seed, "optional-duration-after.sav", 3, after);
        }
        Assert.True(seenExpired);
        Assert.True(seenSurvived);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PossibleGrantCannotBypassADueEventAndNineDrawnDurationsPlay(bool generated)
    {
        var content = Content(generated, eventInterrupt: "BONUS");
        var initial = Snapshot(content, generated);
        AssertEventTickRuns(CampaignState.Restore(initial with { World = initial.World with { Events = [new GeoscapeEventSnapshot("NEWBORN_EVENT", 30)] } }, content, new SplitMix64RandomSource(17)), popped: []);
        content = Content(generated, count: 9);
        var campaign = CampaignState.Restore(Snapshot(content, generated), content, new SplitMix64RandomSource(17));
        AdvanceUnblocked(campaign, 1);
        // Nine sites are born; those that drew no hour expire in the same tick, and their grant is there.
        var after = campaign.Capture();
        Assert.Equal(initial.NextIds.GetValueOrDefault("RESEARCH_BORN_MARKER", 1) + 9, after.NextIds["RESEARCH_BORN_MARKER"]);
        Assert.InRange(after.World.MissionSites.Count, 1, 8);
        Assert.All(after.World.MissionSites, site => Assert.Equal(("RESEARCH_BORN_SITE", 1800), (site.DeploymentId, site.SecondsRemaining)));
        Assert.Equal(after.World.MissionSites.Count, after.World.MissionSites.Select(site => site.Id).Distinct().Count());
        Assert.Contains("BONUS", after.CompletedResearch);
    }

    internal static RuntimeContent Content(bool generated, string eventInterrupt = "", int count = 2) =>
        StrategicWorldSiteResearchDirectBirthTests.Content(duration: 0, maximumDuration: 1, generated: generated,
            interrupt: "BONUS", eventInterrupt: eventInterrupt, count: count);

    internal static CampaignSnapshot Snapshot(RuntimeContent content, bool generated) => generated
        ? StrategicWorldSiteResearchDirectBirthTests.GeneratedSnapshot(content)
        : StrategicWorldSiteResearchDirectBirthTests.Snapshot(content);
}
