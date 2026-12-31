using System.Text.Json;
using Oxce.Core.Random;
using Oxce.FixtureSupport;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldSiteTimerTests
{
    [Fact]
    public void TimerFollowerAndScoreBranchesMatchExtractedReference()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-timer");
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "rows"))
        {
            var actual = WorldSiteTimer.Advance(row[0].GetInt32(), row[1].GetBoolean(),
                row[2].GetBoolean(), row[3].GetInt32(), row[4].GetInt32());
            var encoded = JsonSerializer.SerializeToUtf8Bytes(new object[]
            {
                actual.Remove, actual.SecondsRemaining, actual.Score, actual.ReturnFollowers, actual.LostAlert
            });
            var expected = JsonSerializer.SerializeToUtf8Bytes(new object[]
            {
                row[5].GetBoolean(), row[6].GetInt32(), row[7].GetInt32(), row[8].GetBoolean(), row[9].GetInt32() != 0
            });
            Assert.Equal(CanonicalJson.Normalize(expected), CanonicalJson.Normalize(encoded));
        }
    }

    [Fact]
    public void CustomCountersMatchExtractedSavedGameMethods()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-timer");
        var actualRows = new List<object[]>();
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "counterRows"))
        {
            var name = row[0].GetString()!;
            var start = row[1].GetInt32();
            var operations = row[2].GetString()!;
            int? value = start < 0 ? null : start;
            foreach (var operation in operations)
                if (name.Length != 0)
                    value = CustomCounterValue.Apply(value, operation == '+');
            actualRows.Add([name, start, operations, value ?? -1]);
        }
        var expected = System.Text.Encoding.UTF8.GetBytes(oracle.RootElement.GetProperty("counterRows").GetRawText());
        var actual = JsonSerializer.SerializeToUtf8Bytes(actualRows);
        Assert.Equal(CanonicalJson.Normalize(expected), CanonicalJson.Normalize(actual));
    }

    [Fact]
    public void LiveSiteScoresCountsDownAndExpiresAcrossReload()
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-timer");
        var content = StrategicReadinessTestContent.Load(
            ["strategic-world.rul", "strategic-site-timer.rul"]);
        var snapshot = CreateSnapshot(content, "Site timer") with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 29, 55),
        };
        snapshot = WithSite(snapshot, "SITE_TIMER", 3600);
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        var before = campaign.Capture();
        AdvanceUnblocked(campaign, 1);
        var counted = campaign.Capture();
        Assert.Equal(1800, Assert.Single(counted.World.MissionSites).SecondsRemaining);
        Assert.Equal(before.Regions[0].ActivityAlien[^1] + 4, counted.Regions[0].ActivityAlien[^1]);
        Assert.Equal(before.Countries[0].ActivityAlien[^1] + 4, counted.Countries[0].ActivityAlien[^1]);

        campaign = Reload(content, campaign, 17, "site-countdown.sav");
        AdvanceUnblocked(campaign, 360);
        Assert.Equal(0, Assert.Single(campaign.Capture().World.MissionSites).SecondsRemaining);
        AdvanceUnblocked(campaign, 360);
        var expired = campaign.Capture();
        Assert.Empty(expired.World.MissionSites);
        Assert.Equal(before.Regions[0].ActivityAlien[^1] + 17, expired.Regions[0].ActivityAlien[^1]);
        Assert.Equal(before.Countries[0].ActivityAlien[^1] + 17, expired.Countries[0].ActivityAlien[^1]);
        Assert.Empty(Reload(content, campaign, 17, "site-expired.sav").Capture().World.MissionSites);
    }

    [Fact]
    public void FollowerHoldsExpiredSiteAndAnUnfollowedSitePopsItsDespawnEvent()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-timer.rul"]);
        var snapshot = CreateSnapshot(content, "Targeted site") with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 29, 55),
        };
        snapshot = WithSite(snapshot, "SITE_TIMER", 0);
        var site = Assert.Single(snapshot.World.MissionSites);
        var owner = snapshot.Bases[0];
        var craft = owner.Crafts[0];
        snapshot = snapshot with
        {
            Bases = [owner with
            {
                Crafts = [craft with { Logistics = craft.Logistics! with
                {
                    Status = "STR_OUT",
                    Longitude = 0.5,
                    Latitude = 0.3,
                    Destination = new(WorldTargetKind.MissionSite, "STR_TERROR_SITE", site.Id,
                        site.Longitude, site.Latitude),
                } }, .. owner.Crafts.Skip(1)]
            }, .. snapshot.Bases.Skip(1)]
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(0, Assert.Single(campaign.Capture().World.MissionSites).SecondsRemaining);

        var blockedSnapshot = WithSite(CreateSnapshot(content, "Guarded site") with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 29, 55),
        }, "SITE_DEPLOY", 0);
        // Branch 6 S5: an unfollowed site despawns, granting its research, and its despawn event pops at once.
        var despawned = CampaignState.Restore(blockedSnapshot, content, new SplitMix64RandomSource(17));
        var events = AssertEventTickRuns(despawned, popped: ["EVENT_DESPAWN"]);
        Assert.Equal("EVENT_DESPAWN", Assert.Single(events.OfType<CampaignEventOpened>()).Window.RuleId);
        Assert.Empty(despawned.Capture().World.MissionSites);
        Assert.Contains("UNLOCK", despawned.Capture().CompletedResearch);
        Assert.Equal(1, despawned.Capture().World.GeneratedEvents.GetValueOrDefault("EVENT_DESPAWN"));
        AssertTimeBlocked(despawned, CampaignState.EventWindowOpen);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("Site", false)]
    [InlineData("", true)]
    public void ForcedExpiryReturnsFollowerBeforeLandingAndPersists(string customName, bool unnamedBase)
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-timer");
        var content = StrategicReadinessTestContent.Load(
            ["strategic-world.rul", "strategic-site-timer.rul"]);
        var snapshot = WithSite(CreateSnapshot(content, "Forced site") with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 29, 55),
        }, "SITE_TIMER", 0);
        var site = Assert.Single(snapshot.World.MissionSites) with
        {
            MissionRuleId = "MISSION_SITE_FORCE",
            Longitude = 0.25,
            Latitude = 0.15,
            Name = customName,
        };
        snapshot = snapshot with { World = snapshot.World with { MissionSites = [site] } };
        var owner = snapshot.Bases[0];
        snapshot = snapshot with
        {
            Bases = [owner with
            {
                // The reference never reads a base's name when a follower returns to it (S15e).
                Name = unnamedBase ? "" : owner.Name,
                Crafts = [owner.Crafts[0] with { Logistics = owner.Crafts[0].Logistics! with
                {
                    Status = "STR_OUT", Takeoff = 0, Fuel = 50, Speed = 6000,
                    Longitude = site.Longitude, Latitude = site.Latitude,
                    Destination = new(WorldTargetKind.MissionSite, "STR_TERROR_SITE", site.Id,
                        site.Longitude, site.Latitude),
                } }, .. owner.Crafts.Skip(1)],
                Soldiers = [owner.Soldiers[0] with { Personal = owner.Soldiers[0].Personal! with
                {
                    CraftType = "SHIP", CraftId = 1,
                } }, .. owner.Soldiers.Skip(1)],
            }, .. snapshot.Bases.Skip(1)]
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Empty(result.Events.OfType<CampaignActionBlocked>());
        Assert.Single(result.Events.OfType<MissionSiteLost>());
        // Target::getName uses the custom name or localizes the marker with the ID.
        // The site is gone when the notification is consumed, so preserve both inputs.
        Assert.Equal(new MissionSiteLost(site.Id, "STR_TERROR_SITE", customName),
            result.Events.OfType<MissionSiteLost>().Single());
        var after = campaign.Capture();
        Assert.Empty(after.World.MissionSites);
        Assert.Equal(WorldTargetKind.Base, after.Bases[0].Crafts[0].Logistics!.Destination!.Kind);
        Assert.Equal(snapshot.Regions[0].ActivityAlien[^1] + 9, after.Regions[0].ActivityAlien[^1]);
        var reloaded = Reload(content, campaign, 17, "forced-site-expiry.sav").Capture();
        Assert.Empty(reloaded.World.MissionSites);
        Assert.Equal(WorldTargetKind.Base, reloaded.Bases[0].Crafts[0].Logistics!.Destination!.Kind);
    }

    [Fact]
    public void DespawnCountersApplyInReferenceOrderAndPersist()
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-timer");
        var content = StrategicReadinessTestContent.Load(
            ["strategic-world.rul", "strategic-site-timer.rul"]);
        var snapshot = WithSite(CreateSnapshot(content, "Site counters") with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 29, 55),
        }, "SITE_COUNTERS", 0);
        var counters = snapshot.NextIds.ToDictionary(static entry => entry.Key, static entry => entry.Value,
            StringComparer.Ordinal);
        counters["shared"] = 3;
        snapshot = snapshot with { NextIds = counters };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        AdvanceUnblocked(campaign, 1);
        var after = campaign.Capture();
        Assert.Empty(after.World.MissionSites);
        Assert.Equal(4, after.NextIds["shared"]);
        Assert.Equal(1, after.NextIds["all"]);
        Assert.Equal(1, after.NextIds["missing"]);
        var reloaded = Reload(content, campaign, 17, "site-counters.sav").Capture();
        Assert.Equal(after.NextIds.OrderBy(static entry => entry.Key, StringComparer.Ordinal),
            reloaded.NextIds.OrderBy(static entry => entry.Key, StringComparer.Ordinal));
        Assert.Empty(reloaded.World.MissionSites);
    }

    [Fact]
    public void CombinedSiteCountersOverflowBeforeTheTick()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-timer.rul"]);
        var snapshot = WithSite(CreateSnapshot(content, "Site counter overflow") with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 29, 55),
        }, "SITE_COUNTERS", 0);
        var site = Assert.Single(snapshot.World.MissionSites);
        var counters = snapshot.NextIds.ToDictionary(static entry => entry.Key, static entry => entry.Value,
            StringComparer.Ordinal);
        counters["shared"] = int.MaxValue - 2;
        snapshot = snapshot with
        {
            NextIds = counters,
            World = snapshot.World with { MissionSites = [site, site with { Id = site.Id + 1 }] },
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        var before = campaign.Capture();
        Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events,
            item => item is CampaignActionBlocked action && action.Reason.StartsWith("A number computed in the ", StringComparison.Ordinal));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Theory]
    [InlineData("FUEL_RESEARCH", false)]
    [InlineData("UNUSED_COUNTER_RULE", true)]
    public void DailyCounterPreflightOnlyReservesPossibleResearchSideEffects(
        string researchId, bool shouldBlock)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-timer.rul"]);
        var snapshot = WithSite(CreateSnapshot(content, "Site with daily research") with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 23, 59, 55),
        }, "SITE_COUNTERS", 0);
        var owner = snapshot.Bases[0];
        var counters = snapshot.NextIds.ToDictionary(static entry => entry.Key, static entry => entry.Value,
            StringComparer.Ordinal);
        counters["shared"] = int.MaxValue - 2;
        snapshot = snapshot with
        {
            NextIds = counters,
            Bases = [owner with { Research = [new ResearchProjectSnapshot(researchId, 0, 1, 1)] },
                .. snapshot.Bases.Skip(1)],
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        if (shouldBlock)
        {
            var before = campaign.Capture();
            Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events,
                item => item is CampaignActionBlocked action && action.Reason.StartsWith("A number computed in the ", StringComparison.Ordinal));
            Assert.Equivalent(before, campaign.Capture(), strict: true);
            return;
        }
        AdvanceUnblocked(campaign, 1);
        var after = campaign.Capture();
        Assert.Empty(after.World.MissionSites);
        Assert.Equal(int.MaxValue - 1, after.NextIds["shared"]);
    }

    [Fact]
    public void DailyResearchDecrementMakesSiteExpirySafe()
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-timer");
        var content = StrategicReadinessTestContent.Load(
            ["strategic-world.rul", "strategic-site-timer.rul"]);
        var snapshot = WithSite(CreateSnapshot(content, "Research before site counters") with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 23, 59, 55),
        }, "SITE_COUNTERS", 0);
        var owner = snapshot.Bases[0];
        var counters = snapshot.NextIds.ToDictionary(static entry => entry.Key, static entry => entry.Value,
            StringComparer.Ordinal);
        counters["shared"] = int.MaxValue - 1;
        snapshot = snapshot with
        {
            NextIds = counters,
            Bases = [owner with { Research = [new ResearchProjectSnapshot("COUNTER_DECREMENT", 0, 1, 1)] },
                .. snapshot.Bases.Skip(1)],
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        AdvanceUnblocked(campaign, 1);
        var after = campaign.Capture();
        Assert.Empty(after.World.MissionSites);
        Assert.Equal(int.MaxValue - 1, after.NextIds["shared"]);
        Assert.Equal(after.NextIds.OrderBy(static entry => entry.Key, StringComparer.Ordinal),
            Reload(content, campaign, 17, "daily-site-decrement.sav").Capture().NextIds
                .OrderBy(static entry => entry.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void DailyCounterPreflightDoesNotCreditResearchRemovedByAnEarlierBase()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-timer.rul"]);
        var snapshot = WithSite(CreateSnapshot(content, "Research removed before second base") with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 23, 59, 55),
        }, "SITE_COUNTERS", 0);
        var first = snapshot.Bases[0];
        var project = new ResearchProjectSnapshot("COUNTER_DECREMENT", 0, 1, 1);
        var counters = snapshot.NextIds.ToDictionary(static entry => entry.Key, static entry => entry.Value,
            StringComparer.Ordinal);
        counters["shared"] = int.MaxValue;
        snapshot = snapshot with
        {
            NextIds = counters,
            Bases = [first with { Research = [project] }, first with
            {
                Id = first.Id + 1, Name = "Beta", Longitude = 0.4, Latitude = 0.2,
                Crafts = [], Soldiers = [], Transfers = [], Research = [project]
            }],
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        var before = campaign.Capture();
        Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events,
            item => item is CampaignActionBlocked action && action.Reason.StartsWith("A number computed in the ", StringComparison.Ordinal));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void CombinedSiteActivityOverflowStopsBeforeTheTick()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-timer.rul"]);
        var snapshot = WithSite(CreateSnapshot(content, "Site activity overflow") with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 29, 55),
        }, "SITE_TIMER", 3600);
        snapshot = snapshot with
        {
            Regions = [snapshot.Regions[0] with { ActivityAlien = [int.MaxValue - 3] }, .. snapshot.Regions.Skip(1)]
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        var before = campaign.Capture();
        Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events,
            item => item is CampaignActionBlocked action && action.Reason.Contains("activity", StringComparison.OrdinalIgnoreCase));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void HourlyDiscoveryMatchesCapturedQueueAndContinuesCurrentTick()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-timer");
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-timer.rul"]);
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "discoveryRows"))
        {
            var snapshot = CreateSnapshot(content, "Site discovery") with
            {
                Time = new CampaignTime(1, 1, 1, 1999, 1, 59, 55),
            };
            snapshot = snapshot with
            {
                World = snapshot.World with
                {
                    MissionSites = row.GetProperty("before").EnumerateArray().Select((site, index) =>
                        new MissionSiteSnapshot(index + 1, "MISSION_SITE", "SITE_TIMER", "RACE_A", 0.2, 0.1,
                            site[1].GetInt32())
                        { Detected = site[0].GetBoolean() }).ToArray(),
                },
            };
            var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
            var result = campaign.Execute(new AdvanceCampaignTime(1));
            Assert.DoesNotContain(result.Events, item => item is CampaignActionBlocked);
            Assert.Equal(row.GetProperty("popups").GetInt32(), result.Events.OfType<MissionSiteDetected>().Count());
            var actual = JsonSerializer.SerializeToUtf8Bytes(campaign.Capture().World.MissionSites
                .Select(site => new object[] { site.Detected, site.SecondsRemaining + 1800 }));
            var expected = System.Text.Encoding.UTF8.GetBytes(row.GetProperty("after").GetRawText());
            Assert.Equal(CanonicalJson.Normalize(expected), CanonicalJson.Normalize(actual));
            Assert.Equal(snapshot.Regions[0].ActivityAlien[^1] + snapshot.World.MissionSites.Count * 4,
                campaign.Capture().Regions[0].ActivityAlien[^1]);
            Reload(content, campaign, 17, "site-discovered.sav");
        }
    }

    [Fact]
    public void DiscoveryPostponementOverflowStopsBeforeTimeOrDetectionChanges()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-timer.rul"]);
        var snapshot = WithSite(CreateSnapshot(content, "Discovery overflow") with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 59, 55),
        }, "SITE_TIMER", 0);
        var first = snapshot.World.MissionSites[0] with { Detected = false };
        snapshot = snapshot with
        {
            World = snapshot.World with
            {
                MissionSites = [first, first with { Id = first.Id + 1, SecondsRemaining = int.MaxValue - 3599 }],
            }
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        AssertTimeBlocked(campaign, OutOfRange("the hour's tick"));
    }

    [Fact]
    public void DiscoveryMinimumPreventsPrematureDespawnEffectsAndBatchStopsAfterNotificationTick()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-timer.rul"], "alienDeployments: [{type: SITE_DEPLOY, alertSound: 4}]\n", extraRulesAfterOverlays: true);
        var snapshot = WithSite(CreateSnapshot(content, "Discovery before expiry") with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 59, 55),
        }, "SITE_DEPLOY", 0);
        snapshot = snapshot with
        {
            World = snapshot.World with
            {
                MissionSites = [snapshot.World.MissionSites[0] with { Detected = false }],
            }
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        var result = campaign.Execute(new AdvanceCampaignTime(720));
        Assert.DoesNotContain(result.Events, item => item is CampaignActionBlocked);
        Assert.Equal(4, Assert.Single(result.Events.OfType<MissionSiteDetected>()).Sound);
        Assert.Equal(1, Assert.Single(result.Events.OfType<CampaignTimeAdvanced>()).Summary.TickCount);
        var site = Assert.Single(campaign.Capture().World.MissionSites);
        Assert.True(site.Detected);
        Assert.Equal(1800, site.SecondsRemaining);
        Assert.Equal(snapshot.Regions[0].ActivityAlien[^1] + 4, campaign.Capture().Regions[0].ActivityAlien[^1]);
    }

    private static CampaignSnapshot WithSite(CampaignSnapshot snapshot, string deployment, int seconds) =>
        snapshot with
        {
            World = snapshot.World with
            {
                MissionSites = [new MissionSiteSnapshot(1, "STR_ALIEN_TERROR", deployment,
                    "RACE_A", 0.2, 0.1, seconds) { Detected = true }]
            }
        };
}
