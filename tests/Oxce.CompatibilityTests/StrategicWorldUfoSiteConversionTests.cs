using System.Globalization;
using System.Text.Json;
using Oxce.Core.Random;
using Oxce.FixtureSupport;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldUfoSiteConversionTests
{
    private static RuntimeContent Load(string? overlay = null) => StrategicReadinessTestContent.Load(
        ["strategic-world.rul", "strategic-site-spawn.rul", "strategic-ufo-site-conversion.rul"],
        // The fixture's VEHICLE item is a vehicle only with its unit; a save's vehicle without one is left out.
        extraRules: "items: [{type: VEHICLE, fixedWeapon: true}]\nunits: [{type: VEHICLE, armor: ARMOR}]\n" + overlay);

    private static CampaignSnapshot Snapshot(RuntimeContent content, bool landing = false, bool custom = false, bool respawn = false)
    {
        var snapshot = CreateSnapshot(content, "UFO site conversion");
        return snapshot.WithNextId("DIRECT_MARKER", 7) with
        {
            Time = new(1, 1, 1, 1999, 1, 0, 0),
            RandomState = 0,
            World = snapshot.World with
            {
                Missions = [new AlienMissionSnapshot(4, respawn ? landing ? "UFO_SITE_RESPAWN_LANDING" : "UFO_SITE_RESPAWN" :
                    landing ? "UFO_SITE_AT_LANDING" : "UFO_SITE_CONVERSION",
                    "SITE_SPAWN_REGION", "RACE_A", 1, 0, 1500, 1, 0)],
                Ufos = [new UfoSnapshot(9, custom ? "UFO_SITE_CUSTOM" : "UFO_SCOUT", 4, "UFO_SITE_CONVERSION", 0, 0.25, 0.15,
                    UfoStatus.Flying, WorldAltitudes.Low)
                {
                    Speed = 2200, MissionWaveNumber = 0, Detected = true, Id = 3,
                    Destination = WorldTargetReference.ForWaypoint(0, new(0.25, 0.15)),
                }],
            },
        };
    }

    [Fact]
    public void SelectedObjectiveConversionMatchesCapturedSiteAndStopsFollowingTicks()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-spawn");
        var content = Load();
        var count = 0;
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "conversionRows"))
        {
            count++;
            var landing = row[0].GetBoolean();
            var respawn = row[1].GetBoolean();
            var initial = Snapshot(content, landing, row[2].GetBoolean(), respawn);
            var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
            var result = campaign.Execute(new AdvanceCampaignTime(10));
            Assert.Equal(1, Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount);
            Assert.IsType<MissionSiteDetected>(result.Events[1]);
            var after = campaign.Capture();
            var site = Assert.Single(after.World.MissionSites);
            var ufo = Assert.Single(after.World.Ufos);
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[]
            {
                site.Longitude.ToString("F9", CultureInfo.InvariantCulture),
                site.Latitude.ToString("F9", CultureInfo.InvariantCulture), site.SecondsRemaining,
                after.RandomState - (landing ? 402UL : 0), 1, site.CustomDeploymentId,
                site.UfoUniqueId != 0, ufo.Status == UfoStatus.IgnoreMe ? "ignore" : "destroyed",
            });
            var expected = JsonSerializer.SerializeToUtf8Bytes(row.EnumerateArray().Skip(3).ToArray());
            Assert.Equal(CanonicalJson.Normalize(expected), CanonicalJson.Normalize(actual));
            Assert.True(site.Detected);
            Assert.Equal(7, site.Id);
            Assert.Equal("CITY", site.City);
            Assert.Equal(10, site.Texture);
            Assert.Equal(initial.Regions[0].ActivityAlien[^1] + 5, after.Regions[0].ActivityAlien[^1]);
            Assert.Equal(1, Assert.Single(after.World.Missions).LiveUfos);
            var restored = Reload(content, campaign, 17, "ufo-converted.sav");
            AdvanceOne(restored);
            if (respawn)
            {
                Assert.Equal(UfoStatus.IgnoreMe, Assert.Single(restored.Capture().World.Ufos).Status);
                Assert.Equal(9, Assert.Single(restored.Capture().World.MissionSites).UfoUniqueId);
                Assert.Equal(1, Assert.Single(restored.Capture().World.Missions).LiveUfos);
            }
            else
            {
                Assert.Empty(restored.Capture().World.Ufos);
                Assert.Equal(0, Assert.Single(restored.Capture().World.Missions).LiveUfos);
            }
        }
        Assert.Equal(8, count);
    }

    [Fact]
    public void AConversionAreaPastThePoleIsBoundedByTheGlobeAndTheSiteIsBornFolded()
    {
        // The zone's latitudes run from 85 to 100 degrees: Target's setters fold the part past the pole (S16a).
        var content = Load("regions:\n  - type: SITE_POLAR_REGION\n    areas: [[0, 60, -20, 20]]\n    missionZones:\n" +
            "      - [[10, 20, 85, 100, 10, CITY]]\n");
        var initial = Snapshot(content);
        initial = initial with
        {
            World = initial.World with { Missions = [initial.World.Missions[0] with { RegionId = "SITE_POLAR_REGION" }] },
        };
        var campaign = CampaignState.Restore(initial, content, new FixedUnitRandom(0.75));
        Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events, item => item is MissionSiteDetected);
        var site = Assert.Single(campaign.Capture().World.MissionSites);
        // The zone's longitudes run from 10 to 20 degrees and every draw is three quarters of the way: 17.5 and 96.25.
        AssertFoldedPastThePole(site.Longitude, site.Latitude, 17.5, 96.25);
        Reload(content, campaign, 17, "ufo-converted-past-the-pole.sav");
    }

    [Theory]
    [InlineData("STR_UFO", "Mission site marker is another kind of target's type name.")]
    [InlineData("STR_WAY_POINT", "Mission site marker is another kind of target's type name.")]
    public void AConvertedSiteWhoseMarkerIsATargetKindIsRefused(string marker, string reason)
    {
        // Craft::load reads a destination of a kind's type name as that kind (decided, ADR 0045, S16a).
        var content = Load($"alienDeployments:\n  - {{type: UFO_NAMESPACE_SITE, markerName: {marker}, duration: [2, 2]}}\n" +
            "alienMissions:\n  - type: UFO_SITE_NAMESPACE\n    objective: 3\n    points: 5\n    siteType: UFO_NAMESPACE_SITE\n" +
            "    spawnZone: 0\n    waves: [{ufo: UFO_SCOUT, count: 1, trajectory: UFO_SITE_CONVERSION, timer: 3000, objective: true}]\n");
        var initial = Snapshot(content);
        initial = initial with
        {
            World = initial.World with { Missions = [initial.World.Missions[0] with { RuleId = "UFO_SITE_NAMESPACE" }] },
        };
        AssertTimeBlocked(CampaignState.Restore(initial, content, new QuarterChoices()), reason);
    }

    [Theory]
    [InlineData("STR_LANDING_SITE")]
    [InlineData("STR_CRASH_SITE")]
    [InlineData("STR_UFO_UNIQUE")]
    public void AConvertedSiteInAUfoIdNamespaceRunsOnAShadowAndReloads(string marker)
    {
        // The site's identity comes from the counter the UFOs draw from (S16b).
        var content = Load($"alienDeployments:\n  - {{type: UFO_NAMESPACE_SITE, markerName: {marker}, duration: [2, 2]}}\n" +
            "alienMissions:\n  - type: UFO_SITE_NAMESPACE\n    objective: 3\n    points: 5\n    siteType: UFO_NAMESPACE_SITE\n" +
            "    spawnZone: 0\n    waves: [{ufo: UFO_SCOUT, count: 1, trajectory: UFO_SITE_CONVERSION, timer: 3000, objective: true}]\n");
        var initial = Snapshot(content);
        initial = initial with
        {
            World = initial.World with { Missions = [initial.World.Missions[0] with { RuleId = "UFO_SITE_NAMESPACE" }] },
        };
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        AssertWaveTickPromoted(campaign);
        Assert.Equal(1, Assert.Single(campaign.Capture().World.MissionSites).Id);
        Reload(content, campaign, 17, "ufo-converted-in-ufo-namespace.sav");
    }

    [Fact]
    public void AConvertedSiteWithAnEmptyMarkerDrawsFromTheEmptyIdCounterAndReloads()
    {
        // SavedGame::getId("") is a key like another (S16c): the site takes 1 and the counter 2.
        var content = Load("alienDeployments:\n  - {type: UFO_NAMESPACE_SITE, markerName: '', duration: [2, 2]}\n" +
            "alienMissions:\n  - type: UFO_SITE_NAMESPACE\n    objective: 3\n    points: 5\n    siteType: UFO_NAMESPACE_SITE\n" +
            "    spawnZone: 0\n    waves: [{ufo: UFO_SCOUT, count: 1, trajectory: UFO_SITE_CONVERSION, timer: 3000, objective: true}]\n");
        var initial = Snapshot(content);
        initial = initial with
        {
            World = initial.World with { Missions = [initial.World.Missions[0] with { RuleId = "UFO_SITE_NAMESPACE" }] },
        };
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events, item => item is MissionSiteDetected);
        Assert.Equal(1, Assert.Single(campaign.Capture().World.MissionSites).Id);
        Assert.Equal(2, campaign.Capture().NextIds[""]);
        Reload(content, campaign, 17, "ufo-converted-empty-marker.sav");
    }

    [Fact]
    public void ConvertedDormantUfoReactivatesAfterSiteExpiryAndReload()
    {
        var content = Load();
        var campaign = CampaignState.Restore(Snapshot(content, respawn: true), content, new QuarterChoices());
        Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events, item => item is MissionSiteDetected);
        var converted = Reload(content, campaign, 17, "converted-dormant.sav").Capture();
        var dormant = Assert.Single(converted.World.Ufos);
        Assert.Equal(UfoStatus.IgnoreMe, dormant.Status);
        Assert.Equal(WorldAltitudes.Ground, dormant.Altitude);
        Assert.Equal(0, dormant.Speed);
        var due = converted with
        {
            Time = new(1, 1, 1, 1999, 1, 29, 55),
            World = converted.World with { MissionSites = [converted.World.MissionSites[0] with { SecondsRemaining = 0 }] },
        };
        var restored = CampaignState.Restore(due, content, new QuarterChoices());
        AdvanceOne(restored);
        var after = restored.Capture();
        Assert.Empty(after.World.MissionSites);
        var lifted = Assert.Single(after.World.Ufos);
        Assert.Equal(UfoStatus.Flying, lifted.Status);
        Assert.Equal(WorldAltitudes.VeryLow, lifted.Altitude);
        Assert.Equal(1100, lifted.Speed);
        Assert.NotEqual(dormant.Position, lifted.Position);
        Assert.Equal(1, Assert.Single(after.World.Missions).LiveUfos);
        Reload(content, restored, 17, "converted-reactivated.sav");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CustomDeploymentUsesEffectiveRaceStatsAndOptionalLookup(bool missing)
    {
        var content = Load(overlay: missing ? "ufos:\n  - type: UFO_SITE_MISSING\n    speedMax: 2200\n    damageMax: 50\n    missionCustomDeploy: MISSING_CUSTOM\n" : null);
        if (missing) Assert.Equal("MISSING_CUSTOM", content.RuntimeRules.Ufos[
            content.RuntimeRules.Ufos.GetRequired("UFO_SITE_MISSING")].Value.Stats.MissionCustomDeployment);
        var snapshot = Snapshot(content, custom: true);
        if (missing) snapshot = snapshot with
        { World = snapshot.World with { Ufos = [snapshot.World.Ufos[0] with { RuleId = "UFO_SITE_MISSING" }] } };
        if (!missing) snapshot = snapshot with
        { World = snapshot.World with { Missions = [snapshot.World.Missions[0] with { Race = "RACE_B" }] } };
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events, item => item is MissionSiteDetected);
        var site = Assert.Single(campaign.Capture().World.MissionSites);
        Assert.Equal(missing ? string.Empty : "RULE_DEPLOY", site.CustomDeploymentId);
        Assert.Equal("DIRECT_DEPLOY", site.DeploymentId);
        Assert.Equal(7200, site.SecondsRemaining);
        Assert.Equal(7, site.Id);
        Reload(content, campaign, 17, "ufo-custom-deployment.sav");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ConversionIdAndScoreFailuresAreAtomic(bool marker)
    {
        var content = Load();
        var snapshot = Snapshot(content);
        snapshot = marker ? snapshot.WithNextId("DIRECT_MARKER", int.MaxValue) : snapshot with
        { Regions = [snapshot.Regions[0] with { ActivityAlien = [int.MaxValue - 4] }, .. snapshot.Regions.Skip(1)] };
        AssertTimeBlocked(CampaignState.Restore(snapshot, content, new QuarterChoices()), marker
            ? OutOfRange("the five seconds' tick")
            : "UFO alien activity exceeds the supported range.");
    }

    [Fact]
    public void CombinedTickConversionFollowsCapturedCounterOrder()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-spawn");
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "counterConversionRows"))
        {
            var birth = row[0].GetBoolean();
            var decrease = row[1].GetBoolean();
            var overlay = "alienDeployments:\n  - type: EXPIRING_COUNTER\n    markerName: OTHER_MARKER\n" +
                "    counterDespawn: DIRECT_MARKER\n" + (decrease ? "    decreaseCounterAll: DIRECT_MARKER\n" : "");
            var content = Load(overlay);
            var initial = Snapshot(content);
            initial = initial with
            {
                Time = new(1, 1, 1, 1999, 1, 29, 55),
                World = initial.World with
                {
                    Missions = birth ? [.. initial.World.Missions,
                        new AlienMissionSnapshot(5, "DIRECT_OVERRIDE", "SITE_SPAWN_REGION", "RACE_A", 0, 0, 30, 0, 0)] :
                        initial.World.Missions,
                    MissionSites = [new MissionSiteSnapshot(1, "DIRECT_OVERRIDE", "EXPIRING_COUNTER", "RACE_A", 0.2, 0.1, 0)
                    { Detected = true }],
                },
            };
            var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
            // A birth and a decrease in one tick, whose ids the forecast reserves apart, were marked (S16b); a shadow plays every half hour.
            var promoted = CampaignState.PromotedTicks;
            var result = campaign.Execute(new AdvanceCampaignTime(1));
            Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
            Assert.Contains(result.Events, item => item is MissionSiteDetected);
            var after = campaign.Capture();
            var converted = after.World.MissionSites[^1];
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[]
            {
                birth, decrease, birth ? after.World.MissionSites[0].Id : 0, converted.Id, after.NextIds["DIRECT_MARKER"],
            });
            TestFixtures.AssertJsonEqual(row, actual);
            Assert.Equal(7200, converted.SecondsRemaining); // Created after the site timer pass.
            Assert.Equal(initial.Regions[0].ActivityAlien[^1] + 3 + 5 + (birth ? 4 : 0), after.Regions[0].ActivityAlien[^1]);
            Reload(content, campaign, 17, "combined-ufo-site-counter-order.sav");
        }
    }

    [Fact]
    public void ConvertedSiteAfterAnExpiryDecreaseDrawsBelowAProducedCraftOnAShadow() => ConvertedSiteAfterProducedCraft(both: true);

    [Fact]
    public void ConvertedSiteWhoseDrawRepeatsAProducedCraftIsRefused() => ConvertedSiteAfterProducedCraft(both: false);

    private static void ConvertedSiteAfterProducedCraft(bool both)
    {
        // The counter starts at 7 (the conversion snapshot): the production draws the craft's 7, the expiring site decreases
        // the counter and the converted site draws below it, a number that nothing holds (S16c).
        var overlay =
            "crafts:\n" +
            "  - {type: DIRECT_MARKER, damageMax: 100, fuelMax: 0, allowLanding: false}\n" +
            "facilities:\n" +
            "  - {type: CONVERSION_WORKSHOP, mapName: LOGISTICS, workshops: 1}\n" +
            "manufacture:\n" +
            "  - {name: CONVERSION_PRODUCT, category: STR_CRAFT, time: 1, producedItems: {DIRECT_MARKER: 1}}\n" +
            "alienDeployments:\n" +
            "  - type: EXPIRING_COUNTER\n" +
            "    markerName: OTHER_MARKER\n" +
            "    decreaseCounterDespawn: DIRECT_MARKER\n" +
            (both ? "    decreaseCounterAll: DIRECT_MARKER\n" : string.Empty);
        var content = Load(overlay);
        var initial = Snapshot(content);
        initial = initial with
        {
            Time = new(1, 1, 1, 1999, 1, 59, 55),
            Bases = [initial.Bases[0] with
            {
                Facilities = [.. initial.Bases[0].Facilities, new("CONVERSION_WORKSHOP", 5, 5, 0, 0, false, false, false)],
                Productions = [new("CONVERSION_PRODUCT", 1, 0, 1, false, false, false, new Dictionary<string, int>())],
            }],
            World = initial.World with
            {
                MissionSites = [new MissionSiteSnapshot(1, "DIRECT_OVERRIDE", "EXPIRING_COUNTER", "RACE_A", 0.2, 0.1, 0)
                { Detected = true }],
            },
        };
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        if (!both)
        {
            // One decrease brings the counter back to the craft's 7: the converted site would draw the craft's number,
            // which the allocation refuses (S16c).
            AssertTimeBlocked(campaign, IdentityHeld("DIRECT_MARKER", 7));
            return;
        }
        AssertWaveTickPromoted(campaign);
        var after = campaign.Capture();
        Assert.Equal("7/6/7", string.Join(",", after.Bases[0].Crafts.Where(craft => craft.RuleId == "DIRECT_MARKER").Select(craft => craft.Id)) +
            "/" + string.Join(",", after.World.MissionSites.Select(site => site.Id)) + "/" + after.NextIds["DIRECT_MARKER"]);
        Reload(content, campaign, 17, "converted-site-below-produced-craft.sav");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DailyConversionForecastIncludesResearchMarkerChanges(bool collision)
    {
        const string overlay = "research:\n  - name: SHIFT_MARKER\n    cost: 1\n    increaseCounter: [DIRECT_MARKER]\n";
        var content = Load(overlay: overlay);
        var initial = Snapshot(content).WithNextId("DIRECT_MARKER", 1);
        initial = initial with
        {
            Time = new(1, 1, 1, 1999, 23, 59, 55),
            Bases = [initial.Bases[0] with { Research = [new ResearchProjectSnapshot("SHIFT_MARKER", 0, 1, 1)] }],
            World = initial.World with
            {
                MissionSites = [new MissionSiteSnapshot(collision ? 2 : 3, "DIRECT_OVERRIDE", "DIRECT_DEPLOY", "RACE_A", 0.2, 0.1, 3600)
                { Detected = true }],
            },
        };
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        if (collision)
        {
            AssertTimeBlocked(campaign, IdentityHeld("DIRECT_MARKER", 2));
            return;
        }
        Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events, item => item is MissionSiteDetected);
        Assert.Equal(2, campaign.Capture().World.MissionSites[^1].Id);
        Reload(content, campaign, 17, "daily-converted-site.sav");
    }

    [Fact]
    public void ExpiryCounterCannotOverflowALaterConversionMarker()
    {
        const string overlay = "alienDeployments:\n  - type: EXPIRING_COUNTER\n    markerName: OTHER_MARKER\n    counterDespawn: DIRECT_MARKER\n";
        var content = Load(overlay: overlay);
        var initial = Snapshot(content).WithNextId("DIRECT_MARKER", int.MaxValue - 1);
        initial = initial with
        {
            Time = new(1, 1, 1, 1999, 1, 29, 55),
            World = initial.World with
            {
                MissionSites = [new MissionSiteSnapshot(1, "DIRECT_OVERRIDE", "EXPIRING_COUNTER", "RACE_A", 0.2, 0.1, 0)
                { Detected = true }],
            },
        };
        AssertTimeBlocked(CampaignState.Restore(initial, content, new QuarterChoices()),
            OutOfRange("the half hour's tick"));
    }

    [Fact]
    public void SuppressedRespawnConversionEndsThePassBeforeAnUnrelatedGuardedLanding()
    {
        var content = Load();
        var snapshot = Snapshot(content);
        snapshot = snapshot with
        {
            World = snapshot.World with
            {
                Missions = [snapshot.World.Missions[0] with { RuleId = "UFO_SITE_SUPPRESSED", RegionId = "SITE_EMPTY" }],
                MissionSites = [new MissionSiteSnapshot(8, "DIRECT_OVERRIDE", "DIRECT_DEPLOY", "RACE_A", 0.2, 0.1, 7200)
                { Detected = true }],
            },
        };
        snapshot = snapshot.WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with
            {
                Status = "STR_OUT",
                Takeoff = 0,
                Speed = 6000,
                Longitude = 0.2,
                Latitude = 0.1,
                Destination = new(WorldTargetKind.MissionSite, "DIRECT_MARKER", 8, 0.2, 0.1),
            },
        });
        var owner = snapshot.Bases[0];
        snapshot = snapshot with
        {
            Bases = [owner with { Soldiers =
            [owner.Soldiers[0] with { Personal = owner.Soldiers[0].Personal! with { CraftType = "SHIP", CraftId = 1 } },
                .. owner.Soldiers.Skip(1)] }, .. snapshot.Bases.Skip(1)],
        };
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        AdvanceOne(campaign);
        var after = campaign.Capture();
        Assert.Equal(UfoStatus.Destroyed, Assert.Single(after.World.Ufos).Status);
        Assert.Single(after.World.MissionSites); // No new site or dormant link was created.
        Assert.Equivalent(snapshot.Bases[0].Crafts, after.Bases[0].Crafts, strict: true);
        Assert.Equal(snapshot.Regions[0].ActivityAlien[^1] + 5, after.Regions[0].ActivityAlien[^1]);
        Reload(content, campaign, 17, "suppressed-conversion.sav");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyDormantConversionsRechargeAndAllowLaterUfoMovement(bool respawn)
    {
        const string overlay = "ufos:\n  - type: UFO_SITE_SHIELDS\n    speedMax: 2200\n    damageMax: 50\n" +
            "    shieldCapacity: 10\n    shieldRechargeInGeoscape: 100\n";
        var content = Load(overlay: overlay);
        var snapshot = Snapshot(content, respawn: respawn);
        var later = snapshot.World.Ufos[0] with
        {
            UniqueId = 10,
            Id = 4,
            TrajectoryId = "TRAJ_PATROL",
            TrajectoryPoint = 0,
            Longitude = 0.4,
            Latitude = 0.2,
            Destination = WorldTargetReference.ForWaypoint(0, new(1, 0.6)),
        };
        snapshot = snapshot with
        {
            World = snapshot.World with
            {
                Missions = [snapshot.World.Missions[0] with { LiveUfos = 2 }],
                Ufos = [snapshot.World.Ufos[0] with { RuleId = "UFO_SITE_SHIELDS", Shield = 0 }, later],
            },
        };
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        var result = campaign.Execute(new AdvanceCampaignTime(10));
        Assert.Equal(1, Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount);
        Assert.IsType<MissionSiteDetected>(result.Events[1]);
        var after = campaign.Capture();
        Assert.Equal(respawn ? 1 : 0, after.World.Ufos[0].Shield);
        Assert.Equal(respawn ? WorldGeometry.Move(later.Position, later.Destination.Position,
            WorldGeometry.RadianSpeed(later.Speed)) : later.Position, after.World.Ufos[1].Position);
        Assert.Equal(2, Assert.Single(after.World.Missions).LiveUfos);
        Reload(content, campaign, 17, "conversion-fallthrough.sav");
    }

    [Fact]
    public void SuppressedSiteConversionMatchesCapturedTerminalOutcome()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-spawn");
        var content = Load();
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "suppressedConversionRows"))
        {
            var respawn = row[0].GetBoolean();
            var snapshot = Snapshot(content);
            snapshot = snapshot with
            {
                World = snapshot.World with
                {
                    Missions = [snapshot.World.Missions[0] with
                    { RuleId = respawn ? "UFO_SITE_SUPPRESSED" : "UFO_SITE_SUPPRESSED_NO_RESPAWN", RegionId = "SITE_EMPTY" }],
                },
            };
            var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
            AdvanceOne(campaign);
            var after = campaign.Capture();
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[]
            {
                respawn, Assert.Single(after.World.Ufos).Status == UfoStatus.Destroyed ? "destroyed" : "ignore",
                after.World.MissionSites.Count, 1, after.RandomState,
            });
            TestFixtures.AssertJsonEqual(row, actual);
            Assert.Equal(snapshot.Regions[0].ActivityAlien[^1] + 5, after.Regions[0].ActivityAlien[^1]);
            Reload(content, campaign, 17, "suppressed-captured-conversion.sav");
        }
    }

    private static CampaignSnapshot Following(CampaignSnapshot snapshot, int units, WorldPosition position)
    {
        snapshot = snapshot.WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with
            {
                Status = "STR_OUT",
                Takeoff = 0,
                Fuel = 300,
                Speed = 100,
                Longitude = position.Longitude,
                Latitude = position.Latitude,
                Items = new Dictionary<string, int>(),
                Vehicles = units == 1 ? [new CraftVehicleSnapshot("VEHICLE", 0) { Size = 1, PreservationKey = craft.PreservationKey + ":vehicle:0" }] : [],
                Destination = new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, 3, 0.25, 0.15) { UniqueId = 9 },
            },
        });
        var owner = snapshot.Bases[0];
        return snapshot with
        {
            Bases = [owner with
            {
                Soldiers = owner.Soldiers.Select((soldier, index) => soldier with
                {
                    Personal = soldier.Personal! with
                    { CraftType = units == 2 && index < 2 ? "SHIP" : "", CraftId = units == 2 && index < 2 ? 1 : 0 },
                }).ToArray(),
            }, .. snapshot.Bases.Skip(1)],
        };
    }

    [Fact]
    public void FollowerTransfersMatchCapturedUnitsAndDormancy()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-spawn");
        var content = Load();
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "followerConversionRows"))
        {
            var respawn = row[0].GetBoolean();
            var units = row[1].GetInt32();
            var initial = Following(Snapshot(content, respawn: respawn), units, new(1, 0.6));
            var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
            Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events, item => item is MissionSiteDetected);
            var after = campaign.Capture();
            var state = after.Bases[0].Crafts.Single(craft => craft.RuleId == "SHIP").Logistics!;
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[]
            {
                respawn, units, state.Destination?.Kind == WorldTargetKind.MissionSite, state.Destination?.Kind == WorldTargetKind.Base,
            });
            TestFixtures.AssertJsonEqual(row, actual);
            if (units > 0)
            {
                var site = Assert.Single(after.World.MissionSites);
                Assert.Equal(site.Id, state.Destination!.Id);
                Assert.Equal("DIRECT_MARKER", state.Destination.TypeId);
                Assert.Equal(site.Position, state.Destination.Position);
                Assert.Equal(6000, state.Speed);
            }
            if (!respawn) Assert.Equal(new WorldPosition(1, 0.6), new(state.Longitude, state.Latitude));
            Reload(content, campaign, 17, "converted-craft-followers.sav");
        }
    }

    [Fact]
    public void AFollowerThatIsNotOutTakesOffForTheSite()
    {
        // Craft::setDestination starts its takeoff, and Craft::think asks no status. Only a save holds one.
        var content = Load();
        var initial = Following(Snapshot(content, respawn: true), 1, new(1, 0.6))
            .WithCraft("SHIP", craft => craft with { Logistics = craft.Logistics! with { Status = "STR_READY" } });
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        AdvanceUnblocked(campaign, 1);
        var after = campaign.Capture();
        var state = after.Bases[0].Crafts.Single(static craft => craft.RuleId == "SHIP").Logistics!;
        // The crafts move after the UFOs, so the first of the 60 ticks is over.
        Assert.Equal(("STR_READY", 59, WorldTargetKind.MissionSite), (state.Status, state.Takeoff, state.Destination!.Kind));
        Assert.Equal(new WorldPosition(1, 0.6), new(state.Longitude, state.Latitude));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFollowerOfAnUnnamedBaseIsRedirectedLikeANamedBasesFollower(bool respawn)
    {
        // A forecast once refused a follower of an unnamed base; the reference never reads the base's name (S15e).
        var content = Load();
        var initial = Following(Snapshot(content, respawn: respawn), 1, new(1, 0.6));
        var named = CampaignState.Restore(initial, content, new QuarterChoices());
        var unnamed = CampaignState.Restore(initial with { Bases = [initial.Bases[0] with { Name = "" }, .. initial.Bases.Skip(1)] },
            content, new QuarterChoices());
        var expected = named.Execute(new AdvanceCampaignTime(1)).Events;
        var events = unnamed.Execute(new AdvanceCampaignTime(1)).Events;
        Assert.DoesNotContain(events, static item => item is CampaignActionBlocked);
        Assert.Equal(expected.Select(static item => item.GetType()), events.Select(static item => item.GetType()));
        var capture = named.Capture();
        Assert.Equivalent(capture with { Bases = [capture.Bases[0] with { Name = "" }, .. capture.Bases.Skip(1)] }, unnamed.Capture(), strict: true);
        Assert.Equal(WorldTargetKind.MissionSite, unnamed.Capture().Bases[0].Crafts.Single(craft => craft.RuleId == "SHIP").Logistics!.Destination!.Kind);
        Reload(content, unnamed, 17, "unnamed-follower-conversion.sav");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DormantFollowerLandingStopsBeforeConversionButTerminalTransferProceeds(bool respawn)
    {
        var content = Load();
        var initial = Following(Snapshot(content, landing: true, respawn: respawn), 2, new(0.25, 0.15));
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        if (respawn)
        {
            // Branch 5 S6: the follower is redirected to the respawned site and may ask to land there.
            Assert.DoesNotContain(campaign.Execute(new AdvanceCampaignTime(1)).Events, item => item is CampaignActionBlocked);
            Assert.Equal(WorldTargetKind.MissionSite,
                campaign.Capture().Bases[0].Crafts.Single(craft => craft.RuleId == "SHIP").Logistics!.Destination!.Kind);
            return;
        }
        Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events, item => item is MissionSiteDetected);
        Assert.Equal(WorldTargetKind.MissionSite, campaign.Capture().Bases[0].Crafts.Single(craft => craft.RuleId == "SHIP").Logistics!.Destination!.Kind);
        var next = Reload(content, campaign, 17, "terminal-follower-transfer.sav");
        AssertLandingRequested(next);
    }

    [Fact]
    public void FuelReturnPrecedesConversionFollowerTransfer()
    {
        var content = Load(overlay: "alienDeployments: [{type: DIRECT_DEPLOY, alertSound: 4}]\n");
        var initial = Following(Snapshot(content, landing: true, respawn: true), 2, new(0.25, 0.15));
        initial = initial with { Time = new(1, 1, 1, 1999, 1, 9, 55) };
        initial = initial.WithCraft("SHIP", craft => craft with { Logistics = craft.Logistics! with { Fuel = 1 } });
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Contains(result.Events, item => item is CraftLowFuel);
        Assert.Contains(result.Events, item => item is MissionSiteDetected { Sound: 4 });
        Assert.Equal(WorldTargetKind.Base, campaign.Capture().Bases[0].Crafts.Single(craft => craft.RuleId == "SHIP").Logistics!.Destination!.Kind);
        Reload(content, campaign, 17, "fuel-before-converted-follower.sav");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NonLandingCraftStillTransferToConvertedSites(bool suppressEquipment)
    {
        var content = Load(overlay: suppressEquipment ? null : "crafts:\n  - type: SHIP\n    allowLanding: false\n");
        var initial = Following(Snapshot(content, landing: true, respawn: true), 2, new(0.25, 0.15));
        initial = initial with { Options = initial.Options with { SuppressLandingWithoutEquipment = suppressEquipment } };
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events, item => item is MissionSiteDetected);
        // The reference first transfers units, then the ordinary arrival caller recalls
        // a craft unable to deploy. It produces no lost-UFO notification.
        Assert.Equal(WorldTargetKind.Base, campaign.Capture().Bases[0].Crafts.Single(craft => craft.RuleId == "SHIP").Logistics!.Destination!.Kind);
        Reload(content, campaign, 17, "nonlanding-converted-follower.sav");
    }

    [Fact]
    public void DamagedConversionsOverrideCapturedTransientCrashStatus()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-spawn");
        var content = Load();
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "damagedConversionRows"))
        {
            var unmanned = row[0].GetBoolean();
            var hunt = row[1].GetInt32();
            var damage = row[2].GetInt32();
            var respawn = row[3].GetBoolean();
            // This intermediate state has no callback before conversion replaces it.
            Assert.Equal(damage >= 50 || !unmanned && hunt != 1 && damage > 25, row[4].GetBoolean());
            var initial = Snapshot(content, respawn: respawn);
            initial = initial with
            {
                World = initial.World with
                {
                    Ufos = [initial.World.Ufos[0] with
                    { RuleId = unmanned ? "UFO_SITE_UNMANNED" : "UFO_SCOUT", Damage = damage, HuntBehavior = hunt }],
                },
            };
            var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
            Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events, item => item is MissionSiteDetected);
            var after = campaign.Capture();
            var ufo = Assert.Single(after.World.Ufos);
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[]
            {
                ufo.Status == UfoStatus.IgnoreMe ? "ignore" : "destroyed", after.World.MissionSites.Count,
            });
            var expected = JsonSerializer.SerializeToUtf8Bytes(row.EnumerateArray().Skip(5).ToArray());
            Assert.Equal(CanonicalJson.Normalize(expected), CanonicalJson.Normalize(actual));
            Assert.Equal(damage, ufo.Damage);
            Assert.Equal(WorldAltitudes.Ground, ufo.Altitude);
            Assert.Equal(respawn ? 9 : 0, Assert.Single(after.World.MissionSites).UfoUniqueId);
            Reload(content, campaign, 17, "damaged-converted-ufo.sav");
        }
    }

    [Theory]
    [InlineData(26)]
    [InlineData(50)]
    public void OrdinaryDamagedGroundArrivalCrashesInsteadOfConverting(int damage)
    {
        var content = Load();
        var initial = Snapshot(content);
        CampaignSnapshot Arrive(int value)
        {
            var campaign = CampaignState.Restore(initial with
            {
                World = initial.World with
                {
                    Missions = [initial.World.Missions[0] with { MissionSiteZoneArea = -1 }],
                    Ufos = [initial.World.Ufos[0] with { Damage = value }],
                },
            }, content, new QuarterChoices());
            AdvanceOne(campaign);
            return campaign.Capture();
        }
        var healthy = Arrive(0);
        var damaged = Arrive(damage);
        var landed = Assert.Single(healthy.World.Ufos);
        Assert.Equal(UfoStatus.Landed, landed.Status);
        Assert.Equal(landed with { Status = UfoStatus.Crashed, Damage = damage }, Assert.Single(damaged.World.Ufos));
        Assert.Empty(damaged.World.MissionSites);
        Assert.Equal(healthy.RandomState, damaged.RandomState);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TerminalArrivalSkipsLaterConversionsAndAllCraftLandings(bool terminalFirst)
    {
        var content = Load();
        var initial = Following(Snapshot(content, landing: true, respawn: true), 2, new(0.25, 0.15));
        var terminal = initial.World.Ufos[0] with
        {
            UniqueId = 10,
            Id = 4,
            TrajectoryPoint = 2,
            Destination = WorldTargetReference.ForWaypoint(0, new(0.25, 0.15)),
        };
        initial = initial with
        {
            World = initial.World with
            {
                Missions = [initial.World.Missions[0] with { LiveUfos = 2 }],
                Ufos = terminalFirst ? [terminal, initial.World.Ufos[0]] : [initial.World.Ufos[0], terminal],
            },
        };
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.DoesNotContain(result.Events, item => item is CampaignActionBlocked);
        var after = campaign.Capture();
        Assert.Equal(terminalFirst ? 0 : 1, after.World.MissionSites.Count);
        Assert.Equal(UfoStatus.Destroyed, after.World.Ufos[terminalFirst ? 0 : 1].Status);
        Assert.Equal(terminalFirst ? UfoStatus.Flying : UfoStatus.IgnoreMe, after.World.Ufos[terminalFirst ? 1 : 0].Status);
        var craft = after.Bases[0].Crafts.Single(item => item.RuleId == "SHIP").Logistics!;
        Assert.Equal(terminalFirst ? WorldTargetKind.Ufo : WorldTargetKind.MissionSite, craft.Destination!.Kind);
        Assert.Equal(new WorldPosition(0.25, 0.15), new(craft.Longitude, craft.Latitude));
        Reload(content, campaign, 17, "terminal-skips-converted-landing.sav");
    }

    [Fact]
    public void EarlierTerminalArrivalDoesNotReserveSkippedConversionScoreOrMarker()
    {
        var content = Load();
        var initial = Snapshot(content, respawn: true).WithNextId("DIRECT_MARKER", int.MaxValue);
        var terminal = initial.World.Ufos[0] with { UniqueId = 10, Id = 4, TrajectoryPoint = 2 };
        initial = initial with
        {
            Time = new(1, 1, 1, 1999, 1, 29, 55),
            Regions = [initial.Regions[0] with { ActivityAlien = [int.MaxValue - 6] }, .. initial.Regions.Skip(1)],
            World = initial.World with
            {
                Missions = [initial.World.Missions[0] with { LiveUfos = 2 }],
                Ufos = [terminal, initial.World.Ufos[0]],
            },
        };
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        AdvanceOne(campaign);
        var after = campaign.Capture();
        Assert.Empty(after.World.MissionSites);
        Assert.Equal(int.MaxValue, after.Regions[0].ActivityAlien[^1]);
        Assert.Equal(int.MaxValue, after.NextIds["DIRECT_MARKER"]);
        Reload(content, campaign, 17, "skipped-conversion-capacity.sav");
    }

    private sealed class QuarterChoices : IStatefulRandomSource
    {
        public ulong State { get; set; }
        public void Restore(ulong state) => State = state;
        public int NextExclusive(int maximum) { State++; return 0; }
        public uint NextUInt32() { State++; return 0; }
        public ulong NextUInt64() { State++; return 0; }
        public int NextInclusive(int minimum, int maximum) { State++; return minimum; }
        public double NextUnit() { State++; return 0.25; }
    }
}
