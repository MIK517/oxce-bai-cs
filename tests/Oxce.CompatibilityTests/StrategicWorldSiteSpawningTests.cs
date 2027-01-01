using System.Globalization;
using System.Text.Json;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldSiteSpawningTests
{
    private static readonly int[] ChainIds = [7, 8, 9];
    private static readonly int[] ChainTimers = [5400, 5400, 9000];
    [Fact]
    public void ExplicitDeploymentAndSelectedAreaMatchCapturedCreation()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-spawn");
        var content = Load();
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "cases"))
        {
            var name = row.GetProperty("name").GetString();
            if (name is not ("override" or "selected")) continue;
            var selected = name == "selected";
            var snapshot = Snapshot(content, selected ? "DIRECT_SELECTED" : "DIRECT_OVERRIDE", selected ? 1 : -1)
                .WithNextId("DIRECT_MARKER", 7);
            var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
            AdvanceOne(campaign);
            var after = campaign.Capture();
            var site = Assert.Single(after.World.MissionSites);
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[]
            {
                site.DeploymentId,
                site.Longitude.ToString("F9", CultureInfo.InvariantCulture),
                site.Latitude.ToString("F9", CultureInfo.InvariantCulture),
                site.Id, site.SecondsRemaining + 1800, site.Race, site.Texture, site.City,
            });
            TestFixtures.AssertJsonEqual(row.GetProperty("site"), actual);
            Assert.Equal((ulong)row.GetProperty("calls").GetInt32(), after.RandomState);
            Assert.False(site.Detected);
            Assert.Empty(after.World.Ufos);
            Assert.Empty(after.World.Missions);
            Assert.Equal(snapshot.Regions[0].ActivityAlien[^1] + 4, after.Regions[0].ActivityAlien[^1]);
            Assert.Equal(snapshot.Countries[0].ActivityAlien[^1] + 4, after.Countries[0].ActivityAlien[^1]);
            Reload(content, campaign, 17, "direct-site-created.sav");
        }
    }

    [Fact]
    public void ImmediateSitesReserveSharedMarkersAndScoreInWaveOrder()
    {
        var content = Load();
        var snapshot = Snapshot(content, "DIRECT_CHAIN").WithNextId("DIRECT_MARKER", 7).WithNextId("RULE_MARKER", 9);
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        AdvanceOne(campaign);
        var after = campaign.Capture();
        Assert.Equal(ChainIds, after.World.MissionSites.Select(site => site.Id));
        Assert.Equal(ChainTimers, after.World.MissionSites.Select(site => site.SecondsRemaining));
        Assert.Equal(snapshot.Regions[0].ActivityAlien[^1] + 15, after.Regions[0].ActivityAlien[^1]);
        Assert.Empty(after.World.Missions);
        Assert.Equal(14UL, after.RandomState); // Four draws per site, plus each zero-timer follow-up.
        Reload(content, campaign, 17, "direct-site-chain.sav");
    }

    [Fact]
    public void WhitespaceMarkerNameIsANonemptyIdNamespace()
    {
        // Native AlienMission::think tests markerName.empty(); SavedGame::getId keys keep
        // whitespace. Only an empty name lacks an ID namespace.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-spawn.rul"], """
            alienDeployments:
              - {type: WHITESPACE_MARKER_SITE, markerName: ' ', duration: [2, 2]}
            alienMissions:
              - type: WHITESPACE_MARKER_MISSION
                objective: 3
                spawnZone: 0
                waves: [{ufo: WHITESPACE_MARKER_SITE, count: 1, trajectory: DIRECT_SITE, timer: 3000, objective: true}]
            """);
        var initial = CreateSnapshot(content, "Whitespace site marker") with
        {
            RandomState = 17,
            Time = new(1, 1, 1, 1999, 1, 29, 55),
            World = new() { Missions = [new(4, "WHITESPACE_MARKER_MISSION", "SITE_SPAWN_REGION", "RACE_A", 0, 0, 0, 0, -1)] },
        };
        var campaign = CampaignState.Restore(initial.WithNextId(" ", 5), content, new SplitMix64RandomSource(17));
        AdvanceOne(campaign);
        var after = campaign.Capture();
        var site = Assert.Single(after.World.MissionSites);
        Assert.Equal(("WHITESPACE_MARKER_SITE", 5), (site.DeploymentId, site.Id));
        Assert.Equal(6, after.NextIds[" "]);
        Reload(content, campaign, 17, "whitespace-marker-site.sav");
    }

    [Theory]
    [InlineData("DIRECT_NEGATIVE_DURATION")]
    [InlineData("DIRECT_OVERFLOW_DURATION")]
    public void UnsafeDurationsStopBeforeAnyTickMutation(string mission)
    {
        var content = Load();
        var campaign = CampaignState.Restore(Snapshot(content, mission), content, new QuarterChoices());
        AssertTimeBlocked(campaign, "Mission site duration is outside the supported range.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WholeChainMarkerAndActivityReservationsBlockAtomically(bool marker)
    {
        var content = Load();
        var snapshot = Snapshot(content, "DIRECT_CHAIN");
        if (marker) snapshot = snapshot.WithNextId("DIRECT_MARKER", int.MaxValue - 1);
        else snapshot = snapshot with { Regions = [snapshot.Regions[0] with { ActivityAlien = [int.MaxValue - 10] }] };
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        AssertTimeBlocked(campaign, marker ? OutOfRange("the half hour's tick") :
            "UFO alien activity exceeds the supported range.");
    }

    [Fact]
    public void RuleAndTerrainDeploymentChoicesMatchCapturedReference()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-spawn");
        var content = Load();
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "cases"))
        {
            var name = row.GetProperty("name").GetString();
            if (name is not ("rule" or "terrain")) continue;
            var snapshot = Snapshot(content, name == "rule" ? "DIRECT_RULE" : "DIRECT_TERRAIN")
                .WithNextId(name == "rule" ? "RULE_MARKER" : "DIRECT_MARKER", 7);
            var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
            AdvanceOne(campaign);
            var after = campaign.Capture();
            var site = Assert.Single(after.World.MissionSites);
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[]
            {
                site.DeploymentId, site.Longitude.ToString("F9", CultureInfo.InvariantCulture),
                site.Latitude.ToString("F9", CultureInfo.InvariantCulture), site.Id,
                site.SecondsRemaining + 1800, site.Race, site.Texture, site.City,
            });
            TestFixtures.AssertJsonEqual(row.GetProperty("site"), actual);
            Assert.Equal((ulong)row.GetProperty("calls").GetInt32(), after.RandomState);
            Reload(content, campaign, 17, "terrain-site.sav");
        }
    }

    [Fact]
    public void SingleZeroWeightStillSpawnsAndEmptyOrAllZeroTablesSuppressWithoutDraws()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-spawn");
        var content = Load();
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "cases"))
        {
            var name = row.GetProperty("name").GetString();
            if (name is not ("single-zero" or "all-zero" or "empty-terrain" or "null-choice")) continue;
            var region = name switch
            {
                "single-zero" => "SITE_SINGLE_ZERO",
                "all-zero" => "SITE_ALL_ZERO",
                "null-choice" => "SITE_NULL_CHOICE",
                _ => "SITE_EMPTY",
            };
            var campaign = CampaignState.Restore(Snapshot(content, "DIRECT_TERRAIN", region: region)
                .WithNextId("DIRECT_MARKER", 7), content, new QuarterChoices());
            AdvanceOne(campaign);
            var after = campaign.Capture();
            Assert.Equal((ulong)row.GetProperty("calls").GetInt32(), after.RandomState);
            if (name == "single-zero") Assert.Equal("DIRECT_DEPLOY", Assert.Single(after.World.MissionSites).DeploymentId);
            else Assert.Empty(after.World.MissionSites);
            Assert.Empty(after.World.Missions);
            Reload(content, campaign, 17, "empty-terrain.sav");
        }
    }

    private static RuntimeContent Load() => StrategicReadinessTestContent.Load(
        ["strategic-world.rul", "strategic-site-spawn.rul"]);

    private static CampaignSnapshot Snapshot(RuntimeContent content, string mission, int area = -1, string region = "SITE_SPAWN_REGION")
    {
        var snapshot = CreateSnapshot(content, "Direct mission sites");
        return snapshot with
        {
            RandomState = 0,
            Time = new CampaignTime(1, 1, 1, 1999, 1, 29, 55),
            World = snapshot.World with
            {
                Missions = [new AlienMissionSnapshot(4, mission, region, "RACE_A", 0, 0, 0, 0, area)],
            },
        };
    }

    [Theory]
    [InlineData("SITE_MISSING_TEXTURE", "Mission site texture 99 does not exist.")]
    [InlineData("SITE_OVERFLOW_WEIGHTS", "Mission site deployment or despawn event weights exceed the supported range.")]
    public void MalformedTerrainChoicesFailBeforeTickMutation(string region, string reason)
    {
        var content = Load();
        var campaign = CampaignState.Restore(Snapshot(content, "DIRECT_TERRAIN", region: region),
            content, new QuarterChoices());
        AssertTimeRefused(campaign, reason);
    }

    [Theory]
    [InlineData("deployment", "Mission site deployment MISSING_DEPLOY does not exist.")]
    [InlineData("trajectory", "Direct mission site wave counters or trajectory are invalid.")]
    [InlineData("timer", "Direct mission site wave counters or trajectory are invalid.")]
    public void ASiteWaveWhoseRulesCannotBeFollowedIsRefused(string fault, string reason)
    {
        var overlay = "globe:\n  textures:\n    - {id: 36, deployments: {" + (fault == "deployment" ? "MISSING_DEPLOY" : "DIRECT_DEPLOY") + ": 1}}\n" +
            "regions:\n  - type: SITE_FAULT_REGION\n    missionZones:\n      - [[10, 10, 5, 5, 36]]\n" +
            "alienMissions:\n  - type: DIRECT_FAULT\n    objective: 3\n    spawnZone: 0\n    waves:\n" +
            $"      - {{ufo: UNKNOWN_DIRECT_UFO, count: 1, trajectory: {(fault == "trajectory" ? "MISSING_TRAJECTORY" : "DIRECT_SITE")}, timer: 0, objective: true}}\n" +
            $"      - {{ufo: UNKNOWN_DIRECT_UFO, count: 1, trajectory: DIRECT_SITE, timer: {(fault == "timer" ? "4294967280" : "3000")}, objective: true}}\n";
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-spawn.rul"], extraRules: overlay);
        AssertTimeRefused(CampaignState.Restore(Snapshot(content, "DIRECT_FAULT", region: "SITE_FAULT_REGION"), content, new QuarterChoices()), reason);
    }

    [Theory]
    [InlineData(99_999)]
    [InlineData(100_000)]
    public void ASiteBeyondAHundredThousandIsRefused(int sites)
    {
        var content = Load();
        var initial = Snapshot(content, "DIRECT_OVERRIDE").WithNextId("DIRECT_MARKER", 1_000_000);
        initial = initial with
        {
            World = initial.World with
            {
                MissionSites = [.. Enumerable.Range(1, sites).Select(static id =>
                    new MissionSiteSnapshot(id, "DIRECT_OVERRIDE", "DIRECT_DEPLOY", "RACE_A", 1.5, 1.2, 360_000) { Detected = true })],
            },
        };
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        var blocked = campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<CampaignActionBlocked>().Select(static item => item.Reason);
        Assert.Equal(sites < 100_000 ? [] : ["World mission site population exceeds the supported limit."], blocked);
        Assert.Equal(100_000, campaign.Capture().World.MissionSites.Count);
    }

    [Fact]
    public void ASiteWhoseMissionCounterNumberASiteOfItsMarkerHoldsIsRefused()
    {
        var content = LoadUfoNamespaceSite("ALIEN_MISSIONS", "");
        var initial = Snapshot(content, "DIRECT_UFO_NAMESPACE").WithNextId("ALIEN_MISSIONS", 7);
        initial = initial with
        {
            World = initial.World with
            { MissionSites = [new MissionSiteSnapshot(7, "DIRECT_UFO_NAMESPACE", "UFO_NAMESPACE_SITE", "RACE_A", 1.0, 1.0, 100_000)] },
        };
        AssertTimeRefused(CampaignState.Restore(initial, content, new QuarterChoices()), IdentityHeld("ALIEN_MISSIONS", 7));
    }

    [Fact]
    public void ZeroWeightMissingChoiceIsUnreachableAndExplicitTypeIgnoresMissingTexture()
    {
        var content = Load();
        foreach (var scenario in new[] { ("DIRECT_TERRAIN", "SITE_ZERO_MISSING", "DIRECT_DEPLOY"),
                     ("DIRECT_RULE", "SITE_MISSING_TEXTURE", "RULE_DEPLOY") })
        {
            var campaign = CampaignState.Restore(Snapshot(content, scenario.Item1, region: scenario.Item2),
                content, new QuarterChoices());
            AdvanceOne(campaign);
            Assert.Equal(scenario.Item3, Assert.Single(campaign.Capture().World.MissionSites).DeploymentId);
            Reload(content, campaign, 17, "explicit-site-texture.sav");
        }
    }

    [Fact]
    public void TheWeightedTailIsReachableAndOnlyItsScoreIsOutOfRange()
    {
        var content = Load();
        var campaign = CampaignState.Restore(Snapshot(content, "DIRECT_TERRAIN"), content, new QuarterChoices(true));
        AdvanceOne(campaign);
        var after = campaign.Capture();
        Assert.Equal("RULE_DEPLOY", Assert.Single(after.World.MissionSites).DeploymentId);
        Assert.Equal(12600, after.World.MissionSites[0].SecondsRemaining);
        var snapshot = Snapshot(content, "DIRECT_TERRAIN");
        snapshot = snapshot with { Regions = [snapshot.Regions[0] with { ActivityAlien = [int.MaxValue - 5] }] };
        AssertTimeBlocked(CampaignState.Restore(snapshot, content, new QuarterChoices(true)), "UFO alien activity exceeds the supported range.");
        campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        AdvanceOne(campaign);
        Assert.Equal("DIRECT_DEPLOY", Assert.Single(campaign.Capture().World.MissionSites).DeploymentId);
    }

    private sealed class QuarterChoices(bool maximum = false) : IStatefulRandomSource
    {
        public ulong State { get; private set; }
        public void Restore(ulong state) => State = state;
        public int NextInclusive(int minimum, int upper) { State++; return maximum ? upper : minimum; }
        public int NextExclusive(int maximum) => NextInclusive(0, maximum - 1);
        public double NextUnit() { State++; return 0.25; }
    }

    [Fact]
    public void PlayerBaseSitesMatchCapturedSingleMultipleAndSuppressedChoices()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-spawn");
        var content = Load();
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "cases"))
        {
            var name = row.GetProperty("name").GetString();
            if (name is not ("base" or "multiple-bases" or "missing-base")) continue;
            var snapshot = Snapshot(content, "DIRECT_BASE").WithNextId("DIRECT_MARKER", 7);
            var owner = snapshot.Bases[0];
            if (name == "multiple-bases") snapshot = snapshot with
            {
                Bases = [owner, owner with { Id = 2, Name = "Beta", Longitude = 0.4, Crafts = [], Soldiers = [] }],
            };
            if (name == "missing-base") snapshot = snapshot with { Bases = [owner with { Longitude = 2 }] };
            var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
            AdvanceOne(campaign);
            var after = campaign.Capture();
            var actual = JsonSerializer.SerializeToUtf8Bytes(after.World.MissionSites.Count == 0 ? [] : new object[]
            {
                after.World.MissionSites[0].DeploymentId,
                after.World.MissionSites[0].Longitude.ToString("F9", CultureInfo.InvariantCulture),
                after.World.MissionSites[0].Latitude.ToString("F9", CultureInfo.InvariantCulture),
                after.World.MissionSites[0].Id, after.World.MissionSites[0].SecondsRemaining + 1800,
                after.World.MissionSites[0].Race, after.World.MissionSites[0].Texture, after.World.MissionSites[0].City,
            });
            TestFixtures.AssertJsonEqual(row.GetProperty("site"), actual);
            Assert.Equal((ulong)row.GetProperty("calls").GetInt32(), after.RandomState);
            Assert.Empty(after.World.Missions);
            Reload(content, campaign, 17, "base-site.sav");
        }
    }

    [Fact]
    public void MissingBaseSuppressesEvenInvalidDurationAndMultipleChoicesCanSelectLastBase()
    {
        var content = Load();
        var snapshot = Snapshot(content, "DIRECT_BASE_ZERO");
        snapshot = snapshot with { Bases = [snapshot.Bases[0] with { Longitude = 2 }] };
        var absent = CampaignState.Restore(snapshot, content, new QuarterChoices());
        AdvanceOne(absent);
        Assert.Empty(absent.Capture().World.MissionSites);
        Assert.Equal(1UL, absent.Capture().RandomState);

        snapshot = Snapshot(content, "DIRECT_BASE");
        var owner = snapshot.Bases[0];
        snapshot = snapshot with
        {
            Bases = [owner, owner with { Id = 2, Name = "Beta", Longitude = 0.4, Crafts = [], Soldiers = [] },
                owner with { Id = 3, Name = "Outside", Longitude = 2, Crafts = [], Soldiers = [] }],
        };
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices(true));
        AdvanceOne(campaign);
        var site = Assert.Single(campaign.Capture().World.MissionSites);
        Assert.Equal(0.4, site.Longitude);
        Assert.Equal(owner.Latitude, site.Latitude);
        Assert.Equal(string.Empty, site.City);
        Assert.Equal(5UL, campaign.Capture().RandomState);
        Reload(content, campaign, 17, "last-base-site.sav");
    }

    [Fact]
    public void MaximumIntegerSiteScoreIsForecastAsARealChoice()
    {
        var content = Load();
        var snapshot = Snapshot(content, "DIRECT_BASE_MAX_SCORE");
        snapshot = snapshot with { Regions = [snapshot.Regions[0] with { ActivityAlien = [1] }] };
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        AssertTimeBlocked(campaign, "UFO alien activity exceeds the supported range.");
    }

    [Fact]
    public void SiteCreatedAfterHourlyPassIsDetectedNextHourAcrossReload()
    {
        var content = Load();
        var snapshot = Snapshot(content, "DIRECT_OVERRIDE") with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 59, 55),
        };
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        AdvanceOne(campaign);
        Assert.False(Assert.Single(campaign.Capture().World.MissionSites).Detected);
        campaign = Reload(content, campaign, 17, "site-awaiting-detection.sav");
        var result = campaign.Execute(new AdvanceCampaignTime(720));
        Assert.Single(result.Events.OfType<MissionSiteDetected>());
        Assert.DoesNotContain(result.Events, item => item is CampaignActionBlocked);
        Assert.Equal(720, Assert.Single(result.Events.OfType<CampaignTimeAdvanced>()).Summary.TickCount);
        var site = Assert.Single(campaign.Capture().World.MissionSites);
        Assert.True(site.Detected);
        Assert.Equal(1800, site.SecondsRemaining);
        Reload(content, campaign, 17, "new-site-detected.sav");
    }

    [Fact]
    public void SuppressedTerrainChoiceCannotSupplyNegativeScoreHeadroomForLaterWave()
    {
        var content = Load();
        var snapshot = Snapshot(content, "DIRECT_NULL_CHAIN", region: "SITE_NULL_CHOICE") with
        {
            Regions = [Snapshot(content, "DIRECT_NULL_CHAIN").Regions[0] with { ActivityAlien = [int.MaxValue] }],
        };
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        AssertTimeBlocked(campaign, "UFO alien activity exceeds the supported range.");
    }

    [Fact]
    public void ExistingNegativeSiteScoresBeforeNewPositiveSites()
    {
        var content = Load();
        var snapshot = Snapshot(content, "DIRECT_CHAIN").WithNextId("DIRECT_MARKER", 7).WithNextId("RULE_MARKER", 9);
        snapshot = snapshot with
        {
            Regions = [snapshot.Regions[0] with { ActivityAlien = [int.MaxValue - 14] }],
            World = snapshot.World with
            {
                MissionSites = [new MissionSiteSnapshot(1, "DIRECT_OVERRIDE", "DIRECT_NEGATIVE", "RACE_A", 0.2, 0.1, 3600)
                { Detected = true }],
            },
        };
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        AdvanceOne(campaign);
        Assert.Equal(int.MaxValue - 3, campaign.Capture().Regions[0].ActivityAlien[^1]);
        Assert.Equal(4, campaign.Capture().World.MissionSites.Count);
        Reload(content, campaign, 17, "existing-site-score-order.sav");
    }

    [Fact]
    public void AThousandWavesOfATableWithoutWeightsMakeNoSite()
    {
        var weights = string.Join(", ", Enumerable.Range(0, 1000).Select(index => $"MISSING_{index}: 0"));
        var overlay = $"globe:\n  textures:\n    - {{id: 36, deployments: {{{weights}}}}}\n" +
            "regions:\n  - type: SITE_LARGE_EMPTY\n    missionZones:\n      - [[10, 10, 5, 5, 36]]\n" +
            "alienMissions:\n  - type: DIRECT_LARGE_EMPTY\n    objective: 3\n    spawnZone: 0\n" +
            "    waves: [{ufo: UNKNOWN_DIRECT_UFO, count: 1000, trajectory: DIRECT_SITE, timer: 0, objective: true}]\n";
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-spawn.rul"], extraRules: overlay);
        var campaign = CampaignState.Restore(Snapshot(content, "DIRECT_LARGE_EMPTY", region: "SITE_LARGE_EMPTY"),
            content, new QuarterChoices());
        AdvanceOne(campaign);
        Assert.Empty(campaign.Capture().World.MissionSites);
    }

    [Fact]
    public void AnEmptyMarkerDrawsFromTheEmptyIdCounterAndReloads()
    {
        const string overlay = "alienDeployments:\n  - type: EMPTY_MARKER\n    markerName: ''\n    duration: [2, 2]\n" +
            "alienMissions:\n  - type: DIRECT_EMPTY_MARKER\n    objective: 3\n    spawnZone: 0\n" +
            "    waves: [{ufo: EMPTY_MARKER, count: 1, trajectory: DIRECT_SITE, timer: 3000, objective: true}]\n";
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-spawn.rul"], extraRules: overlay);
        var campaign = CampaignState.Restore(Snapshot(content, "DIRECT_EMPTY_MARKER"), content, new QuarterChoices());
        AdvanceOne(campaign);
        Assert.Equal(1, Assert.Single(campaign.Capture().World.MissionSites).Id);
        Assert.Equal(2, campaign.Capture().NextIds[""]);
        Reload(content, campaign, 17, "site-empty-marker.sav");
    }

    [Fact]
    public void ASiteAreaPastThePoleIsBoundedByTheGlobeAndTheSiteIsBornFolded()
    {
        // The zone's latitudes run from 85 to 100 degrees: Target's setters fold the part past the pole (S16a).
        var overlay = "regions:\n  - type: SITE_POLAR_REGION\n    areas: [[0, 60, -20, 20]]\n    missionZones:\n" +
            "      - [[10, 20, 85, 100, 10, CITY]]\n";
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-spawn.rul"], extraRules: overlay);
        var snapshot = Snapshot(content, "DIRECT_SELECTED", region: "SITE_POLAR_REGION").WithNextId("DIRECT_MARKER", 7);
        var campaign = CampaignState.Restore(snapshot, content, new FixedUnitRandom(0.75));
        AdvanceOne(campaign);
        var site = Assert.Single(campaign.Capture().World.MissionSites);
        // Every draw is three quarters of the way: longitude 17.5 and latitude 96.25 degrees, folded to 83.75 on the far meridian.
        AssertFoldedPastThePole(site.Longitude, site.Latitude, 17.5, 96.25);
        Assert.Equal(7, site.Id);
        Reload(content, campaign, 17, "direct-site-past-the-pole.sav");
    }

    [Theory]
    [InlineData("STR_UFO")]
    [InlineData("STR_BASE")]
    [InlineData("STR_WAY_POINT")]
    [InlineData("STR_ALIEN_TERROR")]
    public void ASiteWhoseMarkerIsAnotherKindOfTargetIsRefused(string marker)
    {
        // Craft::load reads a saved destination of a kind's type name as that kind (decided, ADR 0045, S16a).
        var content = LoadUfoNamespaceSite(marker, "");
        AssertTimeBlocked(CampaignState.Restore(Snapshot(content, "DIRECT_UFO_NAMESPACE"), content, new QuarterChoices()),
            "Mission site marker is another kind of target's type name.");
    }

    [Theory]
    [InlineData("decreaseCounterAll: STR_UFO_UNIQUE", "STR_UFO_UNIQUE")]
    [InlineData("decreaseCounterDespawn: STR_UFO", "STR_UFO")]
    [InlineData("decreaseCounterFailure: STR_UFO_UNIQUE", "STR_UFO_UNIQUE")]
    public void ASiteThatDecreasesACounterOfTheUfoIdentitiesPlays(string counters, string counter)
    {
        // Only a UFO that draws the number of a living one is refused (AWaveUfoWhoseNumberADecreaseRepeatsIsRefusedWhereItIsBorn).
        var content = LoadUfoNamespaceSite("DIRECT_MARKER", counters);
        var campaign = CampaignState.Restore(Snapshot(content, "DIRECT_UFO_NAMESPACE").WithNextId(counter, 5), content, new QuarterChoices());
        AdvanceOne(campaign);
        Assert.Equal(4, campaign.Capture().NextIds[counter]);
        Reload(content, campaign, 17, "direct-site-ufo-decrease.sav");
    }

    [Fact]
    public void AWaveUfoWhoseNumberADecreaseRepeatsIsRefusedWhereItIsBorn()
    {
        var content = LoadUfoNamespaceSite("DIRECT_MARKER", "decreaseCounterAll: STR_UFO_UNIQUE");
        var initial = Snapshot(content, "DIRECT_UFO_NAMESPACE").WithNextId("STR_UFO_UNIQUE", 2);
        initial = initial with
        {
            World = initial.World with
            {
                Missions = [.. initial.World.Missions,
                    new AlienMissionSnapshot(5, "MISSION_SCOUT", "REGION", "RACE_A", 0, 0, 60, 0, -1),
                    new AlienMissionSnapshot(6, "DIRECT_UFO_NAMESPACE", "SITE_SPAWN_REGION", "RACE_A", 1, 1, 100000, 1, -1)],
                Ufos = [new UfoSnapshot(1, "UFO_SCOUT", 6, "DIRECT_SITE", 0, 1.0, 1.0, UfoStatus.Flying, WorldAltitudes.High) { Id = 5 }],
            },
        };
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        AdvanceUnblocked(campaign, 360);
        Assert.Equal(1, campaign.Capture().NextIds["STR_UFO_UNIQUE"]);
        AssertTimeBlocked(campaign, "A new STR_UFO_UNIQUE identity 1 is already held by another UFO.");
    }

    private static RuntimeContent LoadUfoNamespaceSite(string marker, string counters) => StrategicReadinessTestContent.Load(
        ["strategic-world.rul", "strategic-site-spawn.rul"], extraRules:
        $"alienDeployments:\n  - {{type: UFO_NAMESPACE_SITE, markerName: {marker}, duration: [0, 0], {counters}}}\n" +
        "alienMissions:\n  - type: DIRECT_UFO_NAMESPACE\n    objective: 3\n    spawnZone: 0\n" +
        "    waves: [{ufo: UFO_NAMESPACE_SITE, count: 1, trajectory: DIRECT_SITE, timer: 3000, objective: true}]\n");

    [Theory]
    [InlineData("STR_UFO_UNIQUE", "", "STR_UFO_UNIQUE", 6)]
    [InlineData("STR_LANDING_SITE", "", "STR_LANDING_SITE", 6)]
    [InlineData("STR_CRASH_SITE", "", "STR_CRASH_SITE", 6)]
    [InlineData("ALIEN_MISSIONS", "", "ALIEN_MISSIONS", 6)]
    [InlineData("DIRECT_MARKER", "counterDespawn: STR_UFO_UNIQUE", "STR_UFO_UNIQUE", 6)]
    [InlineData("DIRECT_MARKER", "decreaseCounterAll: STR_CRASH_SITE", "STR_CRASH_SITE", 4)]
    public void ASiteInTheIdNamespaceOfUfosRunsOnAShadowAndReloads(string marker, string counters, string counter, int expected)
    {
        // The site and the UFOs draw their identities from one counter, as in the reference (S16b). The counter starts at 5: the site's draw or the increase moves it
        // to 6, the decrease to 4 (SavedGame::increaseCustomCounter, decreaseCustomCounter).
        var content = LoadUfoNamespaceSite(marker, counters);
        var campaign = CampaignState.Restore(Snapshot(content, "DIRECT_UFO_NAMESPACE").WithNextId(counter, 5), content,
            new QuarterChoices());
        AssertWaveTickPromoted(campaign);
        Assert.Equal(expected, campaign.Capture().NextIds[counter]);
        Reload(content, campaign, 17, "direct-site-ufo-namespace.sav");
    }

    [Theory]
    [InlineData("STR_LANDING_SITE")]
    [InlineData("STR_CRASH_SITE")]
    [InlineData("STR_UFO_UNIQUE")]
    public void ASiteWhoseDrawnIdentityIsHeldByASavedUfoIsBornAndTheUfoKeepsItsNumber(string marker)
    {
        // A UFO's unique, landing or crash number is not a target identity of the marker (Ufo.cpp:324-327, 365-371: a UFO is
        // always STR_UFO, the other numbers only name it), so the reference repeats the number and so does the port.
        var content = LoadUfoNamespaceSite(marker, "");
        var initial = Snapshot(content, "DIRECT_UFO_NAMESPACE");
        var ufo = new UfoSnapshot(marker == "STR_UFO_UNIQUE" ? 1 : 9, "UFO_SCOUT", 5, "DIRECT_SITE", 0, 1.0, 1.0,
            UfoStatus.Flying, WorldAltitudes.High)
        {
            Id = 5,
            LandId = marker == "STR_LANDING_SITE" ? 1 : 0,
            CrashId = marker == "STR_CRASH_SITE" ? 1 : 0,
        };
        // The UFO belongs to a second mission whose first wave is far off.
        initial = initial with
        {
            World = initial.World with
            {
                Missions = [.. initial.World.Missions, new AlienMissionSnapshot(5, "DIRECT_UFO_NAMESPACE", "SITE_SPAWN_REGION", "RACE_A", 1, 1, 100000, 1, -1)],
                Ufos = [ufo],
            },
        };
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        AssertWaveTickPromoted(campaign);
        var after = campaign.Capture();
        // The zero-hour site is born and expires in the tick; the counter shows its draw.
        Assert.Equal(2, after.NextIds[marker]);
        var kept = Assert.Single(after.World.Ufos);
        Assert.Equal(ufo.UniqueId, kept.UniqueId);
        Reload(content, campaign, 17, "direct-site-held-ufo-number.sav");
    }

    [Fact]
    public void AWaveUfoWhoseUniqueIdTheMarkedSiteShiftedOntoASavedUfoIsRefusedWhereItIsBorn()
    {
        // The zero-hour site of marker STR_UFO_UNIQUE draws unique id 1 first, so the wave UFO of the next mission draws 2,
        // which a saved UFO has.
        var content = LoadUfoNamespaceSite("STR_UFO_UNIQUE", "");
        var initial = Snapshot(content, "DIRECT_UFO_NAMESPACE");
        var held = new UfoSnapshot(2, "UFO_SCOUT", 6, "DIRECT_SITE", 0, 1.0, 1.0, UfoStatus.Flying, WorldAltitudes.High) { Id = 5 };
        initial = initial with
        {
            World = initial.World with
            {
                Missions = [.. initial.World.Missions,
                    new AlienMissionSnapshot(5, "MISSION_SCOUT", "REGION", "RACE_A", 0, 0, 0, 0, -1),
                    new AlienMissionSnapshot(6, "DIRECT_UFO_NAMESPACE", "SITE_SPAWN_REGION", "RACE_A", 1, 1, 100000, 1, -1)],
                Ufos = [held],
            },
        };
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        AssertTimeBlocked(campaign, "A new STR_UFO_UNIQUE identity 2 is already held by another UFO.");
    }

    [Fact]
    public void ASiteWhoseMarkerIdentityAWaveUfoShiftedOntoASavedSiteIsRefusedWhereItIsBorn()
    {
        // The scout's wave UFO draws unique id 1 first, so the zero-hour site of marker STR_UFO_UNIQUE draws 2,
        // which a saved site of that marker has.
        var content = LoadUfoNamespaceSite("STR_UFO_UNIQUE", "");
        var initial = Snapshot(content, "DIRECT_UFO_NAMESPACE");
        initial = initial with
        {
            World = initial.World with
            {
                Missions =
                [
                    new AlienMissionSnapshot(5, "MISSION_SCOUT", "REGION", "RACE_A", 0, 0, 0, 0, -1),
                    .. initial.World.Missions,
                    new AlienMissionSnapshot(6, "DIRECT_UFO_NAMESPACE", "SITE_SPAWN_REGION", "RACE_A", 1, 1, 100000, 1, -1),
                ],
                MissionSites = [new MissionSiteSnapshot(2, "DIRECT_UFO_NAMESPACE", "UFO_NAMESPACE_SITE", "RACE_A", 1.0, 1.0, 100000)],
            },
        };
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        AssertTimeBlocked(campaign, "A new STR_UFO_UNIQUE identity 2 is already held by another target.");
    }

    [Fact]
    public void ZeroHourCreationConsumesCapturedDrawsThenExpiresWithoutDiscovery()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-site-spawn");
        var row = TestFixtures.Rows(oracle.RootElement, "cases").Single(item => item.GetProperty("name").GetString() == "zero-duration");
        var content = Load();
        var campaign = CampaignState.Restore(Snapshot(content, "DIRECT_ZERO_DURATION").WithNextId("DIRECT_MARKER", 7),
            content, new QuarterChoices());
        AdvanceOne(campaign);
        var after = campaign.Capture();
        Assert.Empty(after.World.MissionSites);
        Assert.Empty(after.World.Missions);
        Assert.Equal((ulong)row.GetProperty("calls").GetInt32(), after.RandomState);
        Assert.Equal(row.GetProperty("site")[3].GetInt32() + 1, after.NextIds["DIRECT_MARKER"]);
        Assert.Equal(0, row.GetProperty("site")[4].GetInt32());
        Reload(content, campaign, 17, "zero-hour-site-deleted.sav");
    }

    [Fact]
    public void ZeroHourChainsAllocateAllIdsBeforeDespawnCountersAndUsePenalties()
    {
        var content = Load();
        var snapshot = Snapshot(content, "DIRECT_ZERO_CHAIN");
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        AdvanceOne(campaign);
        var after = campaign.Capture();
        Assert.Equal(3, Assert.Single(after.World.MissionSites).Id);
        Assert.Equal(6, after.NextIds["DIRECT_MARKER"]);
        Assert.Equal(5, after.NextIds["shared"]);
        Assert.Equal(snapshot.Regions[0].ActivityAlien[^1] + 22, after.Regions[0].ActivityAlien[^1]);
        Assert.Equal(14UL, after.RandomState);
        Reload(content, campaign, 17, "zero-hour-site-chain.sav");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ZeroHourCounterReservationsIncludeBirthIdAllocation(bool markerNamespace)
    {
        var content = Load();
        var snapshot = Snapshot(content, "DIRECT_ZERO_COUNTERS")
            .WithNextId(markerNamespace ? "DIRECT_MARKER" : "shared", int.MaxValue - 1);
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        AssertTimeBlocked(campaign, OutOfRange("the half hour's tick"));
    }

    [Fact]
    public void ExclusiveZeroHourDeploymentsCountOnlyTheDrawnOnesIncreases()
    {
        TestFixtures.LoadVerifiedManifest("strategic-site-spawn");
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-spawn.rul"], """
            globe:
              textures:
                - {id: 200, deployments: {EXPIRY_TWO: 1, EXPIRY_ONE: 1}}
            regions:
              - type: EXPIRY_REGION
                missionZones: [[[11.459155902616464, 11.459155902616464, 5.7295779513082321, 5.7295779513082321, 200]]]
            alienDeployments:
              - {type: EXPIRY_TWO, markerName: EXPIRY_MARKER, duration: [0, 0], counterDespawn: shared, counterFailure: shared}
              - {type: EXPIRY_ONE, markerName: EXPIRY_MARKER, duration: [0, 0], counterAll: shared}
            """);
        HashSet<int> increases = [];
        for (ulong seed = 1; seed <= 16; seed++)
        {
            var initial = (Snapshot(content, "DIRECT_TERRAIN", region: "EXPIRY_REGION") with { RandomState = seed })
                .WithNextId("shared", int.MaxValue - 2);
            var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed));
            AdvanceOne(campaign);
            var after = campaign.Capture();
            Assert.Empty(after.World.MissionSites);
            increases.Add(after.NextIds["shared"] - initial.NextIds["shared"]);
            Reload(content, campaign, seed, "exclusive-expiry-counter.sav");
            campaign = CampaignState.Restore(initial.WithNextId("shared", int.MaxValue - 1), content, new SplitMix64RandomSource(seed));
            if (after.NextIds["shared"] == int.MaxValue) AssertTimeBlocked(campaign, OutOfRange("the half hour's tick"));
            else AdvanceOne(campaign);
        }
        Assert.Equal(2, increases.Count);
        Assert.Contains(1, increases);
        Assert.Contains(2, increases);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyTheDrawnDurationsScoreCanBeOutOfRange(bool maximum)
    {
        var content = Load();
        var snapshot = Snapshot(content, "DIRECT_MIXED_DURATION");
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices(maximum));
        AdvanceOne(campaign);
        var after = campaign.Capture();
        Assert.Equal(snapshot.Regions[0].ActivityAlien[^1] + (maximum ? 4 : 9), after.Regions[0].ActivityAlien[^1]);
        Assert.Equal(maximum ? 1 : 0, after.World.MissionSites.Count);
        var guarded = CampaignState.Restore(snapshot with
        {
            Regions = [snapshot.Regions[0] with { ActivityAlien = [int.MaxValue - 8] }],
        }, content, new QuarterChoices(maximum));
        if (maximum) AdvanceOne(guarded);
        else AssertTimeBlocked(guarded, "UFO alien activity exceeds the supported range.");
    }

    [Fact]
    public void DailyResearchCannotShiftMarkerAllocationIntoAnExistingSite()
    {
        const string overlay = "research:\n  - name: SHIFT_MARKER\n    cost: 1\n    increaseCounter: [DIRECT_MARKER]\n";
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-spawn.rul"], extraRules: overlay);
        var snapshot = Snapshot(content, "DIRECT_OVERRIDE").WithNextId("DIRECT_MARKER", 1);
        snapshot = snapshot with
        {
            Time = new(1, 1, 1, 1999, 23, 59, 55),
            Bases = [snapshot.Bases[0] with { Research = [new ResearchProjectSnapshot("SHIFT_MARKER", 0, 1, 1)] }],
            World = snapshot.World with
            {
                MissionSites = [new MissionSiteSnapshot(2, "DIRECT_OVERRIDE", "DIRECT_DEPLOY", "RACE_A", 0.2, 0.1, 3600)
                { Detected = true }],
            },
        };
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        AssertTimeBlocked(campaign, IdentityHeld("DIRECT_MARKER", 2));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DailyMarkerCounterRangesAllowFreeIdsAndRejectShiftedCollisions(bool decrease, bool collision)
    {
        var overlay = "research:\n  - name: SHIFT_MARKER\n    cost: 1\n    " +
            (decrease ? "decreaseCounter" : "increaseCounter") + ": [DIRECT_MARKER]\n";
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-spawn.rul"], extraRules: overlay);
        var selectedId = decrease ? 1 : 2;
        var snapshot = Snapshot(content, "DIRECT_OVERRIDE").WithNextId("DIRECT_MARKER", decrease ? 2 : 1);
        snapshot = snapshot with
        {
            Time = new(1, 1, 1, 1999, 23, 59, 55),
            Bases = [snapshot.Bases[0] with { Research = [new ResearchProjectSnapshot("SHIFT_MARKER", 0, 1, 1)] }],
            World = snapshot.World with
            {
                MissionSites = [new MissionSiteSnapshot(collision ? selectedId : 3, "DIRECT_OVERRIDE", "DIRECT_DEPLOY", "RACE_A", 0.2, 0.1, 3600)
                { Detected = true }],
            },
        };
        var campaign = CampaignState.Restore(snapshot, content, new QuarterChoices());
        if (collision)
        {
            AssertTimeBlocked(campaign, IdentityHeld("DIRECT_MARKER", selectedId));
            return;
        }
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.DoesNotContain(result.Events, item => item is CampaignActionBlocked);
        Assert.Equal(selectedId, campaign.Capture().World.MissionSites[1].Id);
        Assert.Equal(selectedId + 1, campaign.Capture().NextIds["DIRECT_MARKER"]);
        Reload(content, campaign, 17, "research-shifted-free-marker.sav");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NewZeroHourSiteGrantsOwnedResearchAndStopsBeforeUnavailableInstantPayload(bool research)
    {
        var overlay = "alienDeployments:\n  - type: DIRECT_ZERO_COUNTERS\n    " +
            (research ? "unlockedResearchOnDespawn: UNLOCK\n" : "despawnEvents: {INSTANT: 1}\n");
        var content = StrategicReadinessTestContent.Load(
            ["strategic-world.rul", "strategic-site-expiry.rul", "strategic-site-spawn.rul"], extraRules: overlay);
        var initial = Snapshot(content, "DIRECT_ZERO_COUNTERS");
        var campaign = CampaignState.Restore(initial, content, new QuarterChoices());
        if (!research)
        {
            AssertEventTickRuns(campaign, popped: ["INSTANT"]);
            return;
        }
        AdvanceUnblocked(campaign, 1);
        var after = campaign.Capture();
        Assert.Contains("UNLOCK", after.CompletedResearch);
        Assert.Equal("UNLOCK", Assert.Single(after.ResearchDiary).RuleId);
        Assert.Empty(after.World.MissionSites);
        Assert.Equal(initial.NextIds.GetValueOrDefault("shared", 1) + 2, after.NextIds["shared"]);
        Assert.Equal(initial.NextIds.GetValueOrDefault("DIRECT_MARKER", 1) + 2, after.NextIds["DIRECT_MARKER"]);
        Assert.Equivalent(after, Reload(content, campaign, 17, "newborn-research-counters.sav").Capture(), strict: true);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(100)]
    public void ASavedAreaThatItsSpawnZoneDoesNotHaveIsRefused(int area)
    {
        // A save's missionSiteZone is read as it is; AlienMission::spawnUfo then reads past the zone's areas.
        var content = Load();
        AssertTimeRefused(CampaignState.Restore(Snapshot(content, "DIRECT_SELECTED", area), content, new QuarterChoices()), "Direct mission site area is outside its spawn zone.");
    }
}
