using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S16d: the research forecast of a tick's sites that cannot prove a case (a daily research phase with no
/// deterministic outcome, a wave it cannot enumerate) marks the tick, and a shadow plays the grants in the handlers' order.
/// </summary>
public sealed class StrategicWorldSiteResearchPromotionTests
{
    // The day's research has two free rewards of different shapes, so the daily phase has no deterministic stock; the site
    // that expires in the same tick grants SITE. The plain tick of the earlier test class runs the supported shape.
    [Fact]
    public void ADailyResearchPhaseWithNoDeterministicOutcomeRunsOnAShadowAndReloads()
    {
        var content = StrategicWorldDailyResearchWorldAlternativesTests.SiteContent(0,
            research: "  - {name: EQUIV_B, spawnedItemList: [SUPPLY]}");
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var campaign = CampaignState.Restore(StrategicWorldDailyResearchWorldAlternativesTests.SiteSnapshot(content, seed), content,
                new SplitMix64RandomSource(seed));
            AssertWaveTickPromoted(campaign);
            var after = campaign.Capture();
            Assert.Contains("SITE", after.CompletedResearch);
            Assert.Empty(after.World.MissionSites);
        }
    }

    // A due wave's spawn zone of 257 areas (all the one point of CITY_SPAWN) is more than the forecast enumerates, so the site
    // research cannot prove the wave's birth; the tick is marked and a shadow plays it. The control has 256 areas, which the
    // forecast proves and plays unmarked; the point is the same, so both end in the same state.
    [Fact]
    public void AWaveWhoseSpawnZoneHasMoreAreasThanTheForecastEnumeratesRunsTheSiteResearchOnAShadow()
    {
        var captures = new List<CampaignSnapshot>();
        foreach (var count in new[] { 256, 257 })
        {
            var content = WideContent(count);
            var campaign = CampaignState.Restore(WideSnapshot(content), content, new SplitMix64RandomSource(66));
            var promoted = CampaignState.PromotedTicks;
            AdvanceUnblocked(campaign, 1);
            Assert.Equal(count == 256 ? promoted : promoted + 1, CampaignState.PromotedTicks);
            var after = campaign.Capture();
            Assert.Single(after.World.Ufos);
            Assert.Empty(after.World.MissionSites);
            Assert.Equal("CORE", Assert.Single(after.ResearchDiary).RuleId);
            captures.Add(after);
            Reload(content, campaign, 66, "site-research-wide-wave.sav");
        }
        Assert.Equivalent(captures[0] with { World = captures[0].World with { Ufos = [] } },
            captures[1] with { World = captures[1].World with { Ufos = [] } }, strict: true);
    }

    private static RuntimeContent WideContent(int count, bool generated = false) => StrategicReadinessTestContent.Load(
        generated ? ["strategic-world.rul", "strategic-alien-base-generation.rul"] : ["strategic-world.rul"], $$"""
        research:
          - {name: UNLOCK, cost: 1}
          - {name: CORE, cost: 1}
        regions:
          - type: WIDE_REGION
            cost: 0
            areas: [[300, 310, -90, -80]]
            missionZones:
              - [[2, 28, -18, 18, 10]]
              - [[8, 8, 2, 2, 10, CITY_ALPHA], [12, 12, -2, -2, 10, CITY_BETA]]
              - [[22, 28, -8, 8, 11]]
              - [[362, 362, 2, 2, 10, CITY_WRAPPED]]
              - [{{string.Join(", ", Enumerable.Repeat("[10, 10, 8, 8, 10, CITY_SPAWN]", count))}}]
              - [[8, 8, 2, 2, 10, LANDING_POINT]]
              - [[8.01, 8.01, 2, 2, 10, DEPARTURE_POINT]]
        alienMissions:
          - type: CHAIN_wide
            interruptResearch: CORE
            waves:
              - {ufo: UFO_SPAWN, count: 1, trajectory: TRAJ_SPAWN_FIXED, timer: 0}
          - type: GEN_wide
            interruptResearch: CORE
            objective: 0
            regionWeights:
              0:
                WIDE_REGION: 1
            waves:
              - {ufo: UFO_SPAWN, count: 1, trajectory: TRAJ_SPAWN_FIXED, timer: 0}
        """ + "\n" + StrategicWorldSiteResearchTests.Deployment + """

          - type: GEN_WIDE_BASE
            alienBase: true
            markerName: STR_ALIEN_BASE
            points: 7
            genMission: {GEN_wide: 1}
            genMissionFreq: 100
            genMissionLimit: 1
        """);

    private static CampaignSnapshot WideSnapshot(RuntimeContent content)
    {
        var initial = StrategicWorldSiteResearchTests.Snapshot(content);
        return initial with
        {
            RandomState = 66,
            Bases = [initial.Bases[0] with { Research = [] }],
            World = initial.World with
            { Missions = [new(4, "CHAIN_wide", "WIDE_REGION", "RACE_A", 0, 0, 0, 0, -1)] },
        };
    }

    // The same for a daily mission an alien base generates: its immediate wave's zone has 257 areas, so the research forecast
    // cannot prove the generation. The control (256 areas) is proven and plays unmarked.
    [Fact]
    public void ADailyGeneratedWaveWhoseSpawnZoneHasMoreAreasThanTheForecastEnumeratesRunsTheSiteResearchOnAShadow()
    {
        var captures = new List<CampaignSnapshot>();
        foreach (var count in new[] { 256, 257 })
        {
            var content = WideContent(count, generated: true);
            var initial = StrategicWorldSiteResearchGenerationTests.Snapshot(content);
            initial = initial with
            {
                World = initial.World with
                { AlienBases = [initial.World.AlienBases[0] with { DeploymentId = "GEN_WIDE_BASE" }] },
            };
            var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
            var promoted = CampaignState.PromotedTicks;
            AdvanceUnblocked(campaign, 1);
            Assert.Equal(count == 256 ? promoted : promoted + 1, CampaignState.PromotedTicks);
            var after = campaign.Capture();
            Assert.Equal("CORE", Assert.Single(after.ResearchDiary).RuleId);
            Assert.Single(after.World.Ufos);
            Assert.Single(after.World.Missions);
            Assert.Equal(1, Assert.Single(after.World.AlienBases).GenMissionCount);
            captures.Add(after);
            Reload(content, campaign, 17, "site-research-wide-generated.sav");
        }
        Assert.Equivalent(captures[0], captures[1], strict: true);
    }
}
