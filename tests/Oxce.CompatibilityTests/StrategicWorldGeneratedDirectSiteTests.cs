using System.Globalization;
using System.Text.Json;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed partial class StrategicWorldAlienBaseGenerationTests
{
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 5)]
    [InlineData(true, 5)]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    public void GeneratedDeploymentWavesCreateAndExpireSitesWithoutUfosAtBothCallers(bool hunting, int objective)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-spawn");
        TestFixtures.LoadVerifiedManifest("strategic-alien-base-generation");
        TestFixtures.LoadVerifiedManifest("strategic-alien-base-hunt-generation");
        var native = TestFixtures.Rows(oracle.RootElement, "cases").Single(row => row.GetProperty("name").GetString() == "selected")
            .GetProperty("site");
        var content = GeneratedDirectSiteContent(hunting, objective: objective);
        HashSet<string> cities = [];
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var initial = GeneratedDirectSiteSnapshot(content, seed, hunting).WithNextId("DIRECT_MARKER", 7);
            var campaign = Reload(content, CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed)),
                seed, "generated-direct-before.sav");
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            var site = Assert.Single(after.World.MissionSites);
            cities.Add(site.City);
            TestFixtures.AssertJsonEqual(new object[]
                { native[0].GetString()!, native[5].GetString()!, native[6].GetInt32() }, JsonSerializer.SerializeToUtf8Bytes(new object[] { site.DeploymentId, site.Race, site.Texture }));
            Assert.Equal(7, site.Id);
            Assert.False(site.Detected);
            var originalTimer = site.SecondsRemaining + (hunting ? 0 : 1800);
            Assert.InRange(originalTimer, 7200, 10800);
            Assert.Equal(0, originalTimer % 3600);
            if (site.City == "CITY_SELECTED")
            {
                Assert.Equal(native[1].GetString(), site.Longitude.ToString("F9", CultureInfo.InvariantCulture));
                Assert.Equal(native[2].GetString(), site.Latitude.ToString("F9", CultureInfo.InvariantCulture));
            }
            else
            {
                Assert.Equal("CITY", site.City);
                Assert.InRange(site.Longitude, 0.1, 0.3);
                Assert.InRange(site.Latitude, -0.2, 0.2);
            }
            Assert.Empty(after.World.Ufos);
            if (hunting) Assert.Equal((1, 0), (Assert.Single(after.World.Missions).NextWave, after.World.Missions[0].LiveUfos));
            else Assert.Empty(after.World.Missions);
            Assert.Equal(hunting ? 0 : 1, after.World.AlienBases[0].GenMissionCount);
            Assert.Equal(initial.Regions[0].ActivityAlien[^1] + (hunting ? 0 : 4), after.Regions[0].ActivityAlien[^1]);
            campaign = Reload(content, campaign, seed, "generated-direct-born.sav");
            AdvanceUnblocked(campaign, 3000);
            Reload(content, campaign, seed, "generated-direct-expired.sav");
            Assert.Empty(campaign.Capture().World.MissionSites);
        }
        Assert.Equal(2, cities.Count);
    }

    [Fact]
    public void DailyGeneratedDirectSiteReservesMarkerAndActivityBeforeMutation()
    {
        var content = GeneratedDirectSiteContent();
        var initial = GeneratedDirectSiteSnapshot(content, 41);
        AssertTimeBlocked(CampaignState.Restore(initial.WithNextId("DIRECT_MARKER", int.MaxValue), content,
            new SplitMix64RandomSource(41)), "Mission site marker IDs are exhausted or collide with a saved target.");
        var limited = initial with
        { Regions = [initial.Regions[0] with { ActivityAlien = [int.MaxValue - 3] }, .. initial.Regions.Skip(1)] };
        AssertTimeBlocked(CampaignState.Restore(limited, content, new SplitMix64RandomSource(41)),
            "UFO alien activity exceeds the supported range.");
    }

    [Fact]
    public void OptionalGeneratedNegativeSiteCannotSupplyActivityHeadroom()
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        var content = GeneratedDirectSiteContent();
        var initial = GeneratedDirectSiteSnapshot(content, 41) with
        {
            World = new()
            {
                AlienBases = [new(2, "GENERATED_DIRECT_NEGATIVE_BASE", "RACE_A", 0.2, 0.1),
                    new(3, "GENERATED_DIRECT_BASE", "RACE_A", 0.6, 0.1)],
            },
        };
        initial = initial with
        { Regions = [initial.Regions[0] with { ActivityAlien = [int.MaxValue] }, .. initial.Regions.Skip(1)] };
        AssertTimeBlocked(CampaignState.Restore(initial, content, new SplitMix64RandomSource(41)),
            "UFO alien activity exceeds the supported range.");
    }

    [Fact]
    public void HuntingGeneratedZeroTimerSiteStopsOnlyWhenItsPayloadWouldExecute()
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        var content = GeneratedDirectSiteContent(hunting: true, deployment: "GENERATED_DIRECT_ZERO_EVENT");
        var initial = GeneratedDirectSiteSnapshot(content, 41, hunting: true) with
        { Time = new(1, 1, 1, 1999, 0, 9, 55) };
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(41));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(0, Assert.Single(campaign.Capture().World.MissionSites).SecondsRemaining);
        campaign = Reload(content, campaign, 41, "late-zero-site-born.sav");
        AdvanceUnblocked(campaign, 239);
        campaign = Reload(content, campaign, 41, "late-zero-site-before-payload.sav");
        AssertEventTickRuns(campaign, popped: ["EVENT_DESPAWN"]);

        content = GeneratedDirectSiteContent(deployment: "GENERATED_DIRECT_ZERO_EVENT");
        AssertEventTickRuns(CampaignState.Restore(GeneratedDirectSiteSnapshot(content, 41), content,
            new SplitMix64RandomSource(41)), popped: ["EVENT_DESPAWN"]);
    }

    [Fact]
    public void ASiteBornAndDespawnedInOneTickRunsItsDespawnPayloadStaged()
    {
        // Branch 6 S5 audit: the site is born by the half-hour mission handler and despawns in the site handler of the
        // same tick; its despawn payload runs on the staged shadow first.
        var content = GeneratedDirectSiteContent(deployment: "GENERATED_DIRECT_ZERO_EVENT");
        var events = AssertEventTickRuns(CampaignState.Restore(GeneratedDirectSiteSnapshot(content, 41), content, new SplitMix64RandomSource(41)), popped: ["EVENT_DESPAWN"]);
        Assert.Equal("EVENT_DESPAWN", Assert.Single(events.OfType<CampaignEventOpened>()).Window.RuleId);

        content = GeneratedDirectSiteContent(deployment: "GENERATED_DIRECT_ZERO_EVENT", despawnEvent: "BAD_DESPAWN_EVENT");
        var campaign = CampaignState.Restore(GeneratedDirectSiteSnapshot(content, 41), content, new SplitMix64RandomSource(41));
        var before = campaign.Capture();
        AssertTimeBlocked(campaign, "Strategic event item 'STR_BOGUS' is not defined.");
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        AssertTimeBlocked(campaign, "Strategic event item 'STR_BOGUS' is not defined.");
    }

    [Theory]
    [InlineData(false, 5)]
    [InlineData(true, 5)]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    public void GeneratedDeploymentAndUfoChainsReserveTogetherAndCompose(bool hunting, int objective)
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        TestFixtures.LoadVerifiedManifest("strategic-wave-chain");
        var content = GeneratedDirectSiteContent(hunting, objective: objective, chain: true);
        var initial = GeneratedDirectSiteSnapshot(content, 41, hunting, chain: true);
        var campaign = Reload(content, CampaignState.Restore(initial, content, new SplitMix64RandomSource(41)),
            41, "generated-supply-chain-before.sav");
        AdvanceUnblocked(campaign, 1);
        var after = campaign.Capture();
        Assert.Equal(2, after.World.MissionSites.Count);
        Assert.Single(after.World.Ufos);
        Assert.Equal((3, 1), (Assert.Single(after.World.Missions).NextWave, after.World.Missions[0].LiveUfos));
        Assert.Equal(initial.Regions[0].ActivityAlien[^1] + (hunting ? 0 : 11), after.Regions[0].ActivityAlien[^1]);
        campaign = Reload(content, campaign, 41, "generated-supply-chain-born.sav");
        for (var day = 0; day < 3; day++)
        {
            AdvanceUnblocked(campaign, 17_280);
            campaign = Reload(content, campaign, 41, $"generated-supply-chain-day-{day}.sav");
        }
        Assert.Empty(campaign.Capture().World.Ufos);
        Assert.Empty(campaign.Capture().World.Missions);
        Assert.Empty(campaign.Capture().World.MissionSites);
        AssertTimeBlocked(CampaignState.Restore(initial.WithNextId("DIRECT_MARKER", int.MaxValue - 1), content,
            new SplitMix64RandomSource(41)), "Mission site marker IDs are exhausted or collide with a saved target.");
        AssertTimeBlocked(CampaignState.Restore(initial.WithNextId("STR_UFO_UNIQUE", int.MaxValue), content,
            new SplitMix64RandomSource(41)), "UFO unique IDs are exhausted or collide with a saved UFO.");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void GeneratedDeploymentRaceChoicesShareTheLastMarkerId(bool hunting, bool chain)
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        var content = GeneratedDirectSiteContent(hunting, chain: chain, alternatives: true);
        var count = chain ? 2 : 1;
        var initial = GeneratedDirectSiteSnapshot(content, 41, hunting, chain).WithNextId("DIRECT_MARKER", int.MaxValue - count);
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(41));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(Enumerable.Range(int.MaxValue - count, count), campaign.Capture().World.MissionSites.Select(site => site.Id));
        Reload(content, campaign, 41, "generated-direct-alternative-last-id.sav");
        AssertTimeBlocked(CampaignState.Restore(initial.WithNextId("DIRECT_MARKER", int.MaxValue - count + 1), content,
            new SplitMix64RandomSource(41)), "Mission site marker IDs are exhausted or collide with a saved target.");
        var twoSources = initial with
        {
            World = initial.World with
            {
                AlienBases = [initial.World.AlienBases[0], new(3, "GENERATED_DIRECT_BASE", "RACE_A", chain ? 0.2 : 0.6, 0.1)
                { MinutesSinceLastHuntMissionGeneration = hunting ? 5390 : 0 }],
            },
        };
        AssertTimeBlocked(CampaignState.Restore(twoSources, content, new SplitMix64RandomSource(41)),
            "Mission site marker IDs are exhausted or collide with a saved target.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratedSelectedDirectChainsKeepOneAreaAcrossWavesAndReload(bool hunting)
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        TestFixtures.LoadVerifiedManifest("strategic-alien-base-generation");
        var content = GeneratedDirectSiteContent(hunting, objective: 3, chain: true);
        HashSet<int> areas = [];
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var initial = GeneratedDirectSiteSnapshot(content, seed, hunting, chain: true)
                .WithNextId("DIRECT_MARKER", int.MaxValue - 2);
            var campaign = Reload(content, CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed)),
                seed, "selected-direct-chain-before.sav");
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            var mission = Assert.Single(after.World.Missions);
            areas.Add(mission.MissionSiteZoneArea);
            Assert.Equal(2, after.World.MissionSites.Count);
            Assert.All(after.World.MissionSites, site =>
            {
                Assert.Equal(mission.MissionSiteZoneArea == 0 ? "CITY_ALPHA" : "CITY_BETA", site.City);
                Assert.Equal(Degrees(mission.MissionSiteZoneArea == 0 ? 8 : 12), site.Longitude);
                Assert.Equal(Degrees(mission.MissionSiteZoneArea == 0 ? 2 : -2), site.Latitude);
            });
            campaign = Reload(content, campaign, seed, "selected-direct-chain-born.sav");
            // The second hidden site receives hourly postponement before discovery.
            AdvanceUnblocked(campaign, 4000);
            Reload(content, campaign, seed, "selected-direct-chain-expired.sav");
            Assert.Empty(campaign.Capture().World.MissionSites);
            Assert.Empty(campaign.Capture().World.Missions);
        }
        Assert.Equal(Enumerable.Range(0, 2), areas.Order());
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(3, false)]
    [InlineData(0, true)]
    [InlineData(3, true)]
    public void GeneratedDirectActivityReservesExclusiveChoicesAndSeparateSources(int objective, bool repeatSite)
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        var content = GeneratedDirectSiteContent(objective: objective, alternatives: true, repeatSite: repeatSite);
        var count = repeatSite ? 2 : 1;
        var points = count * 4;
        var initial = GeneratedDirectSiteSnapshot(content, 41);
        initial = initial with { Regions = [initial.Regions[0] with { ActivityAlien = [int.MaxValue - points] }, .. initial.Regions.Skip(1)] };
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(41));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(int.MaxValue, campaign.Capture().Regions[0].ActivityAlien[^1]);
        Reload(content, campaign, 41, "generated-direct-exclusive-activity.sav");
        AssertTimeBlocked(CampaignState.Restore(initial with
        { Regions = [initial.Regions[0] with { ActivityAlien = [int.MaxValue - points + 1] }, .. initial.Regions.Skip(1)] },
            content, new SplitMix64RandomSource(41)), "UFO alien activity exceeds the supported range.");
        var twoSources = initial with
        {
            Regions = [initial.Regions[0] with { ActivityAlien = [int.MaxValue - 2 * points] }, .. initial.Regions.Skip(1)],
            World = initial.World with { AlienBases = [initial.World.AlienBases[0], new(3, "GENERATED_DIRECT_BASE", "RACE_A", 0.6, 0.1)] },
        };
        campaign = CampaignState.Restore(twoSources, content, new SplitMix64RandomSource(41));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(2 * count, campaign.Capture().World.MissionSites.Count);
        Assert.Equal(int.MaxValue, campaign.Capture().Regions[0].ActivityAlien[^1]);
        AssertTimeBlocked(CampaignState.Restore(twoSources with
        { Regions = [twoSources.Regions[0] with { ActivityAlien = [int.MaxValue - 2 * points + 1] }, .. twoSources.Regions.Skip(1)] },
            content, new SplitMix64RandomSource(41)), "UFO alien activity exceeds the supported range.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratedSelectedDirectSitesRejectUnsafeDurationsBeforeMutation(bool hunting)
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        foreach (var deployment in new[] { "DIRECT_NEGATIVE_DURATION", "DIRECT_OVERFLOW_DURATION" })
        {
            var content = GeneratedDirectSiteContent(hunting, deployment, objective: 3);
            AssertTimeBlocked(CampaignState.Restore(GeneratedDirectSiteSnapshot(content, 41, hunting), content,
                new SplitMix64RandomSource(41)), "Direct mission site duration is outside the supported range.");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratedMixedRaceChoicesShareActivityAcrossUfosAndSites(bool hunting)
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        TestFixtures.LoadVerifiedManifest("strategic-wave-chain");
        foreach (var objective in new[] { 0, 3 })
        {
            var content = GeneratedDirectSiteContent(hunting, objective: objective, chain: true, alternatives: true);
            var initial = GeneratedDirectSiteSnapshot(content, 41, hunting, chain: true);
            var points = hunting ? 0 : 11;
            var limited = initial with
            { Regions = [initial.Regions[0] with { ActivityAlien = [int.MaxValue - points] }, .. initial.Regions.Skip(1)] };
            var campaign = CampaignState.Restore(limited, content, new SplitMix64RandomSource(41));
            AdvanceUnblocked(campaign, 1);
            Assert.Equal(int.MaxValue, campaign.Capture().Regions[0].ActivityAlien[^1]);
            Assert.Equal(2, campaign.Capture().World.MissionSites.Count);
            Assert.Single(campaign.Capture().World.Ufos);
            campaign = Reload(content, campaign, 41, "mixed-race-activity-at-capacity.sav");
            AdvanceUnblocked(campaign, 1);
            if (!hunting)
                AssertTimeBlocked(CampaignState.Restore(limited with
                { Regions = [limited.Regions[0] with { ActivityAlien = [int.MaxValue - points + 1] }, .. limited.Regions.Skip(1)] },
                    content, new SplitMix64RandomSource(41)), "UFO alien activity exceeds the supported range.");
            campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(41));
            AdvanceUnblocked(campaign, 1);
            for (var day = 0; day < 3; day++)
            {
                AdvanceUnblocked(campaign, 17_280);
                campaign = Reload(content, campaign, 41, $"mixed-race-activity-day-{day}.sav");
            }
            Assert.Empty(campaign.Capture().World.MissionSites);
            Assert.Empty(campaign.Capture().World.Ufos);
            Assert.Empty(campaign.Capture().World.Missions);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void GeneratedExpiryCountersReserveCompleteChainsAcrossRaceAlternatives(int count)
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        TestFixtures.LoadVerifiedManifest("strategic-alien-base-generation");
        var content = GeneratedDirectSiteContent(deployment: "DIRECT_ZERO_COUNTERS", alternatives: true, directCount: count);
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var initial = GeneratedDirectSiteSnapshot(content, seed)
                .WithNextId("shared", int.MaxValue - 2 * count)
                .WithNextId("DIRECT_MARKER", int.MaxValue - 2 * count);
            var campaign = Reload(content, CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed)),
                seed, "generated-expiry-capacity-before.sav");
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            Assert.Empty(after.World.MissionSites);
            Assert.Empty(after.World.Missions);
            Assert.Equal(int.MaxValue, after.NextIds["shared"]);
            Assert.Equal(int.MaxValue, after.NextIds["DIRECT_MARKER"]);
            Reload(content, campaign, seed, "generated-expiry-capacity-after.sav");
            AssertTimeBlocked(CampaignState.Restore(initial.WithNextId("shared", int.MaxValue - 2 * count + 1), content,
                new SplitMix64RandomSource(seed)), "Mission site custom counter exceeds the supported range.");
            var twoSources = initial with
            {
                World = initial.World with
                {
                    AlienBases = [initial.World.AlienBases[0], new(3, "GENERATED_DIRECT_BASE", "RACE_A", 0.6, 0.1)],
                },
            };
            AssertTimeBlocked(CampaignState.Restore(twoSources.WithNextId("DIRECT_MARKER", 1), content,
                new SplitMix64RandomSource(seed)), "Mission site custom counter exceeds the supported range.");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HuntingDirectSiteIdsFollowEarlierSavedExpiryCounters(bool decrease)
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        TestFixtures.LoadVerifiedManifest("strategic-alien-base-hunt-generation");
        var content = GeneratedDirectSiteContent(hunting: true, expiryShift: decrease ? -1 : 1);
        var shiftedId = decrease ? 4 : 6;
        var initial = GeneratedDirectSiteSnapshot(content, 41, hunting: true).WithNextId("DIRECT_MARKER", 5);
        initial = initial with
        {
            World = initial.World with
            {
                MissionSites = [new(3, "DIRECT_OVERRIDE", "GENERATED_EXPIRY_SHIFT", "RACE_A", 0.2, 0.1, 0) { Detected = true },
                    new(shiftedId, "DIRECT_OVERRIDE", "DIRECT_DEPLOY", "RACE_A", 0.2, 0.1, 10_000) { Detected = true }],
            },
        };
        AssertTimeBlocked(CampaignState.Restore(initial, content, new SplitMix64RandomSource(41)),
            "Mission site marker IDs are exhausted or collide with a saved target.");
        foreach (var counter in decrease ? new[] { 1, 5 } : new[] { 5 })
        {
            var safe = initial.WithNextId("DIRECT_MARKER", counter) with
            {
                World = initial.World with
                { MissionSites = [initial.World.MissionSites[0], initial.World.MissionSites[1] with { Id = 8 }] },
            };
            var campaign = Reload(content, CampaignState.Restore(safe, content, new SplitMix64RandomSource(41)),
                41, "hunting-expiry-shift-before.sav");
            AdvanceUnblocked(campaign, 1);
            var site = Assert.Single(campaign.Capture().World.MissionSites, site => !site.Detected);
            Assert.Equal(Math.Max(1, counter + (decrease ? -1 : 1)), site.Id);
            Reload(content, campaign, 41, "hunting-expiry-shift-after.sav");
        }
    }

    [Fact]
    public void LateHuntingCannotReuseSurvivingDailyBirthIdAfterExpiryDecreases()
    {
        // The expiring saved site (id 3) lies in the forecast window although it expires before the hunting birth, so this
        // tick is stopped by the window, a conservative named refusal, not by the S16c mark (those are tested below).
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        TestFixtures.LoadVerifiedManifest("strategic-alien-base-hunt-generation");
        var content = GeneratedDirectSiteContent(hunting: true, expiryShift: -1, bothCallers: true);
        var initial = GeneratedDirectSiteSnapshot(content, 41, hunting: true).WithNextId("DIRECT_MARKER", 5) with
        {
            Time = new(1, 1, 1, 1999, 23, 59, 55),
        };
        initial = initial with
        {
            World = initial.World with
            { MissionSites = [new(3, "DIRECT_OVERRIDE", "GENERATED_EXPIRY_SHIFT", "RACE_A", 0.2, 0.1, 0) { Detected = true }] },
        };
        AssertTimeBlocked(CampaignState.Restore(initial, content, new SplitMix64RandomSource(41)),
            "Mission site marker IDs are exhausted or collide with a saved target.");
        var safe = initial with { World = initial.World with { MissionSites = [] } };
        var campaign = CampaignState.Restore(safe, content, new SplitMix64RandomSource(41));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(2, campaign.Capture().World.MissionSites.Count);
        Assert.Equal(5, campaign.Capture().World.MissionSites[0].Id);
        Assert.Equal(6, campaign.Capture().World.MissionSites[1].Id);
        Reload(content, campaign, 41, "daily-and-hunting-site-ids.sav");
        content = GeneratedDirectSiteContent(hunting: true, expiryShift: -1, bothCallers: true,
            deployment: "DIRECT_ZERO_COUNTERS");
        campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(41));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(6, Assert.Single(campaign.Capture().World.MissionSites).Id);
        Reload(content, campaign, 41, "expired-daily-and-hunting-site-ids.sav");
    }

    [Fact]
    public void LateHuntingCannotReuseProducedCraftIdAfterExpiryDecreases()
    {
        // As above: the expiring saved site is in the forecast window, which refuses before the S16c mark matters.
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        TestFixtures.LoadVerifiedManifest("strategic-research-production");
        var content = GeneratedDirectSiteContent(hunting: true, expiryShift: -1, produceMarkerCraft: true);
        var initial = GeneratedDirectSiteSnapshot(content, 41, hunting: true).WithNextId("DIRECT_MARKER", 5) with
        { Time = new(1, 1, 1, 1999, 23, 59, 55) };
        initial = initial with
        {
            Bases = [initial.Bases[0] with
            {
                Facilities = [.. initial.Bases[0].Facilities, new("GENERATED_MARKER_WORKSHOP", 5, 5, 0, 0, false, false, false)],
                Productions = [new("GENERATED_MARKER_PRODUCT", 1, 0, 1, false, false, false, new Dictionary<string, int>())],
            }],
            World = initial.World with
            { MissionSites = [new(3, "DIRECT_OVERRIDE", "GENERATED_EXPIRY_SHIFT", "RACE_A", 0.2, 0.1, 0) { Detected = true }] },
        };
        AssertTimeBlocked(CampaignState.Restore(initial, content, new SplitMix64RandomSource(41)),
            "Mission site marker IDs are exhausted or collide with a saved target.");
        var safe = initial with { World = initial.World with { MissionSites = [] } };
        var campaign = CampaignState.Restore(safe, content, new SplitMix64RandomSource(41));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(5, Assert.Single(campaign.Capture().Bases[0].Crafts, craft => craft.RuleId == "DIRECT_MARKER").Id);
        Assert.Equal(6, Assert.Single(campaign.Capture().World.MissionSites).Id);
        Reload(content, campaign, 41, "produced-craft-and-hunting-site.sav");
    }

    private static CampaignSnapshot ExpiringSites(CampaignSnapshot initial, int count) => initial with
    {
        World = initial.World with
        {
            MissionSites = [.. Enumerable.Range(3, count).Select(id =>
                new MissionSiteSnapshot(id, "DIRECT_OVERRIDE", "GENERATED_EXPIRY_SHIFT", "RACE_A", 0.2, 0.1, 0) { Detected = true })],
        },
    };

    private static CampaignSnapshot MarkerWorkshop(CampaignSnapshot initial) => initial with
    {
        Bases = [initial.Bases[0] with
        {
            Facilities = [.. initial.Bases[0].Facilities, new("GENERATED_MARKER_WORKSHOP", 5, 5, 0, 0, false, false, false)],
            Productions = [new("GENERATED_MARKER_PRODUCT", 1, 0, 1, false, false, false, new Dictionary<string, int>())],
        }],
    };

    [Fact]
    public void LateHuntingAfterTwoExpiryDecreasesDrawsBelowTheNewbornDailyBirthOnAShadow()
    {
        // The daily birth draws 5 and two expiring sites decrease the counter to 4 before the late hunting birth draws 4: the
        // forecast cannot follow the order, so the tick is marked and the allocation's check finds no collision (S16c). The
        // fixture with one expiring site draws 5 twice and is refused above, where the birth is.
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        TestFixtures.LoadVerifiedManifest("strategic-alien-base-hunt-generation");
        var content = GeneratedDirectSiteContent(hunting: true, expiryShift: -1, bothCallers: true);
        var initial = ExpiringSites(GeneratedDirectSiteSnapshot(content, 41, hunting: true).WithNextId("DIRECT_MARKER", 5), 2) with
        {
            Time = new(1, 1, 1, 1999, 23, 59, 55),
        };
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(41));
        AssertWaveTickPromoted(campaign);
        var sites = campaign.Capture().World.MissionSites.Where(site => site.DeploymentId == "DIRECT_DEPLOY").ToArray();
        Assert.Equal([4, 5], sites.Select(site => site.Id).Order());
        Reload(content, campaign, 41, "daily-and-hunting-site-ids-below.sav");
    }

    [Fact]
    public void LateHuntingWhoseDrawRepeatsTheNewbornDailyBirthIsRefused()
    {
        // One expiring site brings the counter back to the daily birth's 5, which the hunting birth would draw. The tick is
        // marked and played on the shadow, where the forecast window sees the daily birth as a saved site and refuses before
        // the allocation's own check does (S16c).
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        TestFixtures.LoadVerifiedManifest("strategic-alien-base-hunt-generation");
        var content = GeneratedDirectSiteContent(hunting: true, expiryShift: -1, bothCallers: true);
        var initial = ExpiringSites(GeneratedDirectSiteSnapshot(content, 41, hunting: true).WithNextId("DIRECT_MARKER", 5), 1) with
        {
            Time = new(1, 1, 1, 1999, 23, 59, 55),
        };
        AssertTimeBlocked(CampaignState.Restore(initial, content, new SplitMix64RandomSource(41)),
            "Mission site marker IDs are exhausted or collide with a saved target.");
    }

    [Fact]
    public void LateHuntingAfterTwoExpiryDecreasesDrawsBelowAProducedCraftOnAShadow()
    {
        // The craft production draws 5 (it precedes the world's births in the tick) and the two decreases bring the hunting
        // site's draw to 4, not onto the craft's number.
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        TestFixtures.LoadVerifiedManifest("strategic-research-production");
        var content = GeneratedDirectSiteContent(hunting: true, expiryShift: -1, produceMarkerCraft: true);
        var initial = MarkerWorkshop(ExpiringSites(
            GeneratedDirectSiteSnapshot(content, 41, hunting: true).WithNextId("DIRECT_MARKER", 5), 2)) with
        {
            Time = new(1, 1, 1, 1999, 23, 59, 55),
        };
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(41));
        AssertWaveTickPromoted(campaign);
        var after = campaign.Capture();
        Assert.Equal(5, Assert.Single(after.Bases[0].Crafts, craft => craft.RuleId == "DIRECT_MARKER").Id);
        Assert.Equal(4, Assert.Single(after.World.MissionSites, site => site.DeploymentId == "DIRECT_DEPLOY").Id);
        Reload(content, campaign, 41, "produced-craft-and-hunting-site-below.sav");
    }

    [Fact]
    public void ACraftHeadingForASiteOfTheNameAndIdOfAnotherCraftReloadsHeadingForThatCraft()
    {
        // Craft::finishLoading resolves a destination among all crafts after Craft::load has read it among the sites and
        // bases, so a site and a craft of one type name and id redirect a craft heading for the site to the other craft
        // (Craft.cpp:281-302). The restore classifies the same way. A world birth that would make such a pair is refused
        // (the allocation's check); a craft born after a site, by production, an event or a transfer, has no refusal channel
        // and the pair reloads as the reference's does (S16c, ADR 0045).
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        TestFixtures.LoadVerifiedManifest("strategic-research-production");
        var content = GeneratedDirectSiteContent(produceMarkerCraft: true);
        var initial = GeneratedDirectSiteSnapshot(content, 41);
        var site = new MissionSiteSnapshot(5, "DIRECT_OVERRIDE", "DIRECT_DEPLOY", "RACE_A", 0.2, 0.1, 10_000) { Detected = true };
        initial = initial with
        {
            Bases = [initial.Bases[0] with { Crafts = [.. initial.Bases[0].Crafts, new("DIRECT_MARKER", 5)
            {
                Logistics = CraftLogistics.Purchase(content.RuntimeRules.Crafts.GetRequiredValue("DIRECT_MARKER"), content.RuntimeRules,
                    initial.Bases[0].Longitude, initial.Bases[0].Latitude),
            }] }],
            World = initial.World with { MissionSites = [site] },
        };
        var target = new WorldTargetReference(WorldTargetKind.MissionSite, "DIRECT_MARKER", 5, site.Longitude, site.Latitude);
        initial = initial.WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with { Status = "STR_OUT", Destination = target },
        });
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(41));
        Assert.Equal(WorldTargetKind.MissionSite, Assert.Single(campaign.Capture().Bases[0].Crafts, craft => craft.RuleId == "SHIP").Logistics!.Destination!.Kind);
        var reloaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(campaign.Capture()), content, 41, "craft-and-site-of-one-id.sav").Campaign;
        Assert.Equal(WorldTargetKind.Craft, Assert.Single(reloaded.Capture().Bases[0].Crafts, craft => craft.RuleId == "SHIP").Logistics!.Destination!.Kind);
        Assert.Equal(5, Assert.Single(reloaded.Capture().World.MissionSites).Id);
    }

    private static RuntimeContent GeneratedDirectSiteContent(bool hunting = false, string deployment = "DIRECT_DEPLOY",
        int objective = 0, bool chain = false, bool alternatives = false, bool repeatSite = false, int directCount = 1, int expiryShift = 0,
        bool bothCallers = false, bool produceMarkerCraft = false, string despawnEvent = "EVENT_DESPAWN") =>
        StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-spawn.rul"], $$$"""
            events:
              - name: BAD_DESPAWN_EVENT
                everyItemList: [STR_BOGUS]
            crafts:
              - {type: GENERATED_DIRECT_CRAFT, speedMax: 2000, damageMax: 100, fuelMax: 1000, soldiers: 0, allowLanding: false, patrolWithoutFuel: true}
              {{{(produceMarkerCraft ? "- {type: DIRECT_MARKER, damageMax: 100, fuelMax: 0, allowLanding: false}" : "")}}}
            alienDeployments:
              - type: GENERATED_EXPIRY_SHIFT
                markerName: GENERATED_EXPIRY_MARKER
                duration: [0, 0]
                {{{(expiryShift > 0 ? "counterDespawn: DIRECT_MARKER" : expiryShift < 0 ? "decreaseCounterDespawn: DIRECT_MARKER" : "")}}}
              - type: GENERATED_DIRECT_BASE
                markerName: STR_ALIEN_BASE
                genMission: {GENERATED_DIRECT_MISSION: 1}
                genMissionFreq: {{{(hunting && !bothCallers ? 0 : 100)}}}
                genMissionLimit: 1
                genMissionRaceFromAlienBase: {{{!alternatives}}}
                huntMissionRaceFromAlienBase: {{{!alternatives}}}
                baseDetectionRange: {{{(hunting ? 500 : 0)}}}
                baseDetectionChance: 100
                huntMissionMaxFrequency: 5400
                huntMissionWeights: {0: {GENERATED_DIRECT_MISSION: 1}}
              - type: GENERATED_DIRECT_ZERO_EVENT
                markerName: GENERATED_ZERO_MARKER
                duration: [0, 0]
                despawnEvents: {{{{despawnEvent}}}: 1}
              - type: GENERATED_DIRECT_NEGATIVE_BASE
                markerName: STR_ALIEN_BASE
                genMission: {GENERATED_DIRECT_NEGATIVE_MISSION: 1}
                genMissionFreq: 50
                genMissionLimit: 1
            alienMissions:
              - type: GENERATED_DIRECT_MISSION
                objective: {{{objective}}}
                {{{(alternatives ? "raceWeights: {0: {RACE_A: 1, RACE_B: 1}}" : "")}}}
                spawnZone: {{{(objective == 3 && chain ? 1 : 0)}}}
                regionWeights: {{{(chain ? "{0: {REGION: 1}}" : "{0: {SITE_SPAWN_REGION: 1}}")}}}
                waves:
                  - {ufo: {{{deployment}}}, count: {{{directCount}}}, trajectory: DIRECT_SITE, timer: 0, objective: {{{objective == 3}}}}
                  {{{(chain ? "- {ufo: UFO_SCOUT, count: 1, trajectory: TRAJ_SPAWN_FIXED, timer: 0}\n      - {ufo: DIRECT_DEPLOY, count: 1, trajectory: DIRECT_SITE, timer: 0}" : "")}}}
                  {{{(repeatSite ? "- {ufo: DIRECT_DEPLOY, count: 1, trajectory: DIRECT_SITE, timer: 0}" : "")}}}
              - type: GENERATED_DIRECT_NEGATIVE_MISSION
                objective: 0
                spawnZone: 1
                regionWeights: {0: {REGION: 1}}
                waves: [{ufo: DIRECT_NEGATIVE, count: 1, trajectory: DIRECT_SITE, timer: 0}]
            {{{(produceMarkerCraft ? "facilities: [{type: GENERATED_MARKER_WORKSHOP, mapName: LOGISTICS, workshops: 1}]\nmanufacture: [{name: GENERATED_MARKER_PRODUCT, category: STR_CRAFT, time: 1, producedItems: {DIRECT_MARKER: 1}}]" : "")}}}
            """);

    private static CampaignSnapshot GeneratedDirectSiteSnapshot(RuntimeContent content, ulong seed, bool hunting = false, bool chain = false)
    {
        var initial = CreateSnapshot(content, "Generated deployment sites") with
        {
            RandomState = seed,
            Time = hunting ? new(1, 1, 1, 1999, 0, 29, 55) : new(1, 1, 1, 1999, 23, 59, 55),
            World = new()
            {
                AlienBases = [new(2, "GENERATED_DIRECT_BASE", "RACE_A", chain ? 0.2 : 0.6, 0.1)
                { MinutesSinceLastHuntMissionGeneration = hunting ? 5390 : 0 }]
            },
        };
        if (!hunting) return initial;
        var owner = initial.Bases[0];
        return initial with
        {
            Bases = [owner with
            {
                Crafts = [new("GENERATED_DIRECT_CRAFT", 1)
                {
                    Logistics = CraftLogistics.LoadStarting(content.RuntimeRules.Crafts[
                        content.RuntimeRules.Crafts.GetRequired("GENERATED_DIRECT_CRAFT")].Value, null) with
                    {
                        Status = "STR_OUT", Longitude = chain ? 0.2 : 0.6, Latitude = 0.1, Fuel = 1000, Weapons = [],
                    },
                }],
                Soldiers = [],
            }],
        };
    }
}
