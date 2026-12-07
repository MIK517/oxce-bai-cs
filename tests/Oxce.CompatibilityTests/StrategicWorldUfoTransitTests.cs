using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>Ufo::think and GeoscapeState::time5Seconds before mission arrival.</summary>
public sealed class StrategicWorldUfoTransitTests
{
    [Fact]
    public void RestoredUfoMovesThroughThreeReferenceStepsAndSaveReload()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0));
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-world");
        var row = Assert.Single(TestFixtures.Rows(oracle.RootElement, "movement"),
            candidate => candidate[0].GetInt32() == 3200);

        AssertStep(campaign, row, 0);
        var reloaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(campaign.Capture()),
            content, seed: 41, name: "ufo-transit.sav").Campaign;
        AssertStep(reloaded, row, 1);
        AssertStep(reloaded, row, 2);
        Assert.Equal(0, Assert.Single(reloaded.Capture().World.Ufos).Shield);

        static void AssertStep(CampaignState current, System.Text.Json.JsonElement expected, int step)
        {
            AdvanceOne(current);
            var ufo = Assert.Single(current.Capture().World.Ufos);
            Assert.InRange(Math.Abs(expected[5 + step * 2].GetDouble() - ufo.Longitude), 0, 1e-12);
            Assert.InRange(Math.Abs(expected[6 + step * 2].GetDouble() - ufo.Latitude), 0, 1e-12);
            Assert.Equal("STR_SOUTH_EAST", ufo.Direction);
        }
    }

    [Fact]
    public void SiteArrivalConvertsWhileOrdinaryHalfHourTransitScoresActivity()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0));
        var snapshot = campaign.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        var ufoRule = content.RuntimeRules.Ufos[content.RuntimeRules.Ufos.GetRequired(ufo.RuleId)].Value;
        Assert.Equal(1, ufoRule.MissionScore); // RuleUfo's reference default
        // The UFO belongs to the mission's last wave, so AlienMission::think leaves the countdown alone.
        Assert.Equal(content.RuntimeRules.AlienMissions[content.RuntimeRules.AlienMissions.GetRequired(
            Assert.Single(snapshot.World.Missions).RuleId)].Value.Waves.Count,
            Assert.Single(snapshot.World.Missions).NextWave);
        var near = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with
            {
                Missions = [Assert.Single(snapshot.World.Missions) with { RuleId = "MISSION_SITE", NextWave = 1, MissionSiteZoneArea = 0 }],
                // The selected ground objective arrival now creates a visible site.
                Ufos = [ufo with { Longitude = 0.99999, Latitude = 0.6, MissionWaveNumber = 0,
                    TrajectoryId = "TRAJ_PATROL", TrajectoryPoint = 1 }],
            },
        }, content, new SplitMix64RandomSource(42));
        Assert.Contains(near.Execute(new AdvanceCampaignTime(1)).Events, item => item is MissionSiteDetected);
        Assert.True(Assert.Single(near.Capture().World.MissionSites).Detected);
        Assert.Equal(UfoStatus.Destroyed, Assert.Single(near.Capture().World.Ufos).Status);

        var boundary = CampaignState.Restore(snapshot with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 29, 55),
        }, content, new SplitMix64RandomSource(43));
        var before = boundary.Capture();

        AdvanceOne(boundary);

        Assert.Equal(0, Assert.Single(boundary.Capture().World.Ufos).TrajectoryPoint);
        Assert.NotEqual(ufo.Position, Assert.Single(boundary.Capture().World.Ufos).Position);
        var after = boundary.Capture();
        Assert.Equal(before.World.Missions[0].SpawnCountdown, Assert.Single(after.World.Missions).SpawnCountdown);
        Assert.Equal(ufoRule.MissionScore, Assert.Single(after.Regions).ActivityAlien[^1] -
            Assert.Single(before.Regions).ActivityAlien[^1]);
        Assert.Equal(ufoRule.MissionScore, Assert.Single(after.Countries).ActivityAlien[^1] -
            Assert.Single(before.Countries).ActivityAlien[^1]);
    }

    [Fact]
    public void OrdinaryUfoCrossesTwoTenMinuteBoundariesWithoutRetargeting()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 9, 55),
            ufoRuleId: "UFO_SCOUT", speed: 2200);
        var restored = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(campaign.Capture()),
            content, seed: 67, name: "ufo-ten-minute.sav").Campaign;
        var before = restored.Capture();
        var ufo = Assert.Single(before.World.Ufos);
        Assert.Equal("UFO_SCOUT", ufo.RuleId);
        Assert.False(ufo.HunterKiller);
        var expected = WorldGeometry.Move(ufo.Position, ufo.Destination!.Position,
            WorldGeometry.RadianSpeed(ufo.Speed));

        AdvanceOne(restored);

        Assert.Equal(new CampaignTime(1, 1, 1, 1999, 1, 10, 0), restored.Capture().Time);
        Assert.Equal(expected, Assert.Single(restored.Capture().World.Ufos).Position);
        Assert.Equal(before.World.Missions, restored.Capture().World.Missions);
        Assert.Equal(before.RandomState, restored.Capture().RandomState);
        var firstDistance = WorldGeometry.Distance(expected, ufo.Destination.Position);

        var second = restored.Execute(new AdvanceCampaignTime(120));

        Assert.Equal(120, Assert.IsType<CampaignTimeAdvanced>(Assert.Single(second.Events)).Summary.TickCount);
        Assert.Equal(new CampaignTime(1, 1, 1, 1999, 1, 20, 0), restored.Capture().Time);
        var after = Assert.Single(restored.Capture().World.Ufos);
        Assert.False(after.Detected);
        var distanceAdvanced = firstDistance - WorldGeometry.Distance(after.Position, ufo.Destination.Position);
        var step = WorldGeometry.RadianSpeed(ufo.Speed);
        Assert.InRange(distanceAdvanced, 119 * step, 121 * step);
        Assert.Equal(before.RandomState, restored.Capture().RandomState);
    }

    [Fact]
    public void PreviouslyDetectedOrdinaryUfoLosesContactAndScoresAtHalfHour()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 29, 55),
            ufoRuleId: "UFO_SCOUT", speed: 2200);
        var snapshot = campaign.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        campaign = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with
            {
                Ufos = [ufo with { Detected = true, HyperDetected = true, Id = 7 }],
            },
        }, content, new SplitMix64RandomSource(81));
        var before = campaign.Capture();

        AdvanceOne(campaign);

        var after = campaign.Capture();
        var moved = Assert.Single(after.World.Ufos);
        Assert.False(moved.Detected);
        Assert.False(moved.HyperDetected);
        Assert.Equal(7, moved.Id);
        Assert.Equal(3, Assert.Single(after.Regions).ActivityAlien[^1] -
            Assert.Single(before.Regions).ActivityAlien[^1]);
        Assert.Equal(3, Assert.Single(after.Countries).ActivityAlien[^1] -
            Assert.Single(before.Countries).ActivityAlien[^1]);
    }

    [Fact]
    public void InstantRetaliationUfoSkipsHalfHourScoringAndDetection()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 29, 55),
            ufoRuleId: "UFO_SCOUT", speed: 2200,
            missionRuleId: "MISSION_INSTANT_RETALIATION", missionWaveNumber: 0);
        campaign = CampaignState.Restore(campaign.Capture().WithFacility("RADAR_HYPER_TEST"), content,
            new SplitMix64RandomSource(83));
        var before = campaign.Capture();

        AdvanceOne(campaign);

        var after = campaign.Capture();
        Assert.NotEqual(Assert.Single(before.World.Ufos).Position, Assert.Single(after.World.Ufos).Position);
        Assert.False(Assert.Single(after.World.Ufos).Detected);
        Assert.Equal(Assert.Single(before.Regions).ActivityAlien, Assert.Single(after.Regions).ActivityAlien);
        Assert.Equal(Assert.Single(before.Countries).ActivityAlien, Assert.Single(after.Countries).ActivityAlien);
    }

    [Fact]
    public void AirborneWaypointArrivalUsesSavedTrajectoryAndContinuesAfterReload()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0),
            ufoRuleId: "UFO_SCOUT", speed: 2200, missionRuleId: "MISSION_AIRBORNE_FLAGS",
            trajectoryId: "TRAJ_AIRBORNE", missionWaveNumber: 0);
        var baseId = campaign.Capture().Bases[0].Id;
        Assert.IsType<CraftDestinationChanged>(Assert.Single(campaign.Execute(
            new DispatchCraftToWaypoint(baseId, "SHIP", 1, 0.5, 0.1)).Events));
        var snapshot = campaign.Capture();
        var source = Assert.Single(snapshot.World.Ufos);
        var sourceDestination = source.Destination!;
        var mission = Assert.Single(snapshot.World.Missions);
        var missionRule = content.RuntimeRules.AlienMissions[
            content.RuntimeRules.AlienMissions.GetRequired(mission.RuleId)].Value;
        var currentWave = missionRule.Waves[source.MissionWaveNumber];
        var savedTrajectory = content.RuntimeRules.UfoTrajectories[
            content.RuntimeRules.UfoTrajectories.GetRequired(source.TrajectoryId)].Value;
        Assert.True(currentWave.Objective);
        Assert.True(currentWave.ObjectiveOnTheLandingSite);
        Assert.True(currentWave.ObjectiveOnXcomBase);
        Assert.NotEqual(currentWave.TrajectoryId, source.TrajectoryId);
        Assert.NotEqual(missionRule.SpawnZone, savedTrajectory.Zone(1));
        var craftBefore = Assert.Single(snapshot.Bases[0].Crafts,
            craft => craft.RuleId == "SHIP").Logistics!;
        var arriving = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with
            {
                Missions = [mission with { MissionSiteZoneArea = 0 }],
                Ufos = [source with
                {
                    Longitude = sourceDestination.Longitude,
                    Latitude = sourceDestination.Latitude,
                    LandId = 7,
                }],
            },
        }, content, new SplitMix64RandomSource(69));
        var before = arriving.Capture();
        var expectedRandom = new SplitMix64RandomSource(before.RandomState);
        var region = content.RuntimeRules.Regions[content.RuntimeRules.Regions.GetRequired("REGION")].Value;
        _ = WorldGeometry.RandomPoint(region, 3, -1, expectedRandom); // reference's discarded selection
        var rawDestination = WorldGeometry.RandomPoint(region, 3, -1, expectedRandom);
        var expectedDestination = WorldPosition.Create(rawDestination.Longitude, rawDestination.Latitude);
        var expectedSpeedRadian = WorldGeometry.RadianSpeed(1760);
        var expectedVector = WorldGeometry.SpeedVector(sourceDestination.Position,
            expectedDestination, expectedSpeedRadian);

        AdvanceOne(arriving);

        var afterArrival = arriving.Capture();
        var ufo = Assert.Single(afterArrival.World.Ufos);
        Assert.Equal(1, ufo.TrajectoryPoint);
        Assert.Equal(WorldAltitudes.Low, ufo.Altitude);
        Assert.Equal(1760, ufo.Speed);
        Assert.Equal(0, ufo.LandId);
        Assert.Equal(sourceDestination.Position, ufo.Position);
        Assert.Equal(expectedDestination, ufo.Destination!.Position);
        Assert.True(rawDestination.Longitude >= 2 * Math.PI);
        Assert.True(ufo.Destination.Longitude < 2 * Math.PI);
        Assert.Equal(expectedSpeedRadian, ufo.SpeedRadian);
        Assert.Equal(expectedVector.Longitude, ufo.SpeedLongitude);
        Assert.Equal(expectedVector.Latitude, ufo.SpeedLatitude);
        Assert.Equal(WorldAltitudes.Direction(expectedVector.Longitude, expectedVector.Latitude), ufo.Direction);
        Assert.Equal(UfoStatus.Flying, ufo.Status);
        Assert.Equal(0, ufo.Shield);
        Assert.Equal(expectedRandom.State, afterArrival.RandomState);
        Assert.Equal(before.World.Missions, afterArrival.World.Missions);
        Assert.Equal(craftBefore.Takeoff - 1, Assert.Single(afterArrival.Bases[0].Crafts,
            craft => craft.RuleId == "SHIP").Logistics!.Takeoff);

        var reloaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(afterArrival),
            content, seed: 70, name: "ufo-airborne-waypoint.sav").Campaign;
        var expectedPosition = WorldGeometry.Move(ufo.Position, expectedDestination,
            WorldGeometry.RadianSpeed(ufo.Speed));

        AdvanceOne(reloaded);

        Assert.Equal(expectedPosition, Assert.Single(reloaded.Capture().World.Ufos).Position);
    }

    [Fact]
    public void ObjectiveWaveArrivalUsesSelectedAreaBeforeFutureSiteConsequences()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0),
            ufoRuleId: "UFO_SCOUT", speed: 2200, missionRuleId: "MISSION_AIRBORNE_FLAGS",
            trajectoryId: "TRAJ_AIRBORNE_SPAWN", missionWaveNumber: 0);
        var snapshot = campaign.Capture();
        var mission = Assert.Single(snapshot.World.Missions);
        var ufo = Assert.Single(snapshot.World.Ufos);
        var destination = ufo.Destination!;
        var arriving = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with
            {
                Missions = [mission with { MissionSiteZoneArea = 0 }],
                Ufos = [ufo with
                {
                    Longitude = destination.Longitude,
                    Latitude = destination.Latitude,
                }],
            },
        }, content, new SplitMix64RandomSource(73));

        var random = new SplitMix64RandomSource(snapshot.RandomState);
        var region = content.RuntimeRules.Regions[content.RuntimeRules.Regions.GetRequired("REGION")].Value;
        var expected = WorldGeometry.MissionSiteLandPoint(region, content.RuntimeRules.Campaign.Globe, 0, 0, 20, random);
        expected = WorldGeometry.MissionSiteLandPoint(region, content.RuntimeRules.Campaign.Globe, 0, 0, 20, random);
        AdvanceOne(arriving);
        var after = arriving.Capture();
        Assert.Equal(WorldPosition.Create(expected.Longitude, expected.Latitude), Assert.Single(after.World.Ufos).Destination!.Position);
        Assert.Equal(1, after.World.Ufos[0].TrajectoryPoint);
        Assert.Equal(random.State, after.RandomState);
        Assert.Empty(after.World.MissionSites);
        Reload(content, arriving, 73, "selected-arrival.sav");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LaterTrajectoryPointCrossesTenMinuteBoundaryOutsideBaseSightRange(bool destroyed)
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 9, 55),
            ufoRuleId: "UFO_SCOUT", speed: 2200);
        var snapshot = campaign.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        var restored = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with
            {
                Ufos = [ufo with
                {
                    TrajectoryPoint = 2,
                    Status = destroyed ? UfoStatus.Destroyed : UfoStatus.Flying,
                }],
            },
        }, content, new SplitMix64RandomSource(68));

        AdvanceOne(restored);
        var after = restored.Capture();
        Assert.False(after.Bases[0].RetaliationTarget);
        Assert.Equal(snapshot.RandomState, after.RandomState);
        if (destroyed)
        {
            Assert.Empty(after.World.Ufos);
            Assert.Equal(0, Assert.Single(after.World.Missions).LiveUfos);
        }
        else Assert.NotEqual(ufo.Position, Assert.Single(after.World.Ufos).Position);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FinalOrInterruptedWaypointArrivalDefersCleanupAndCraftMovement(bool interrupted)
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0));
        var baseId = campaign.Capture().Bases[0].Id;
        Assert.IsType<CraftDestinationChanged>(Assert.Single(campaign.Execute(
            new DispatchCraftToWaypoint(baseId, "SHIP", 1, 0.5, 0.1)).Events));
        var snapshot = campaign.Capture();
        var mission = Assert.Single(snapshot.World.Missions);
        var ufo = Assert.Single(snapshot.World.Ufos);
        var trajectory = content.RuntimeRules.UfoTrajectories[
            content.RuntimeRules.UfoTrajectories.GetRequired(ufo.TrajectoryId)].Value;
        var arriving = ufo with
        {
            Longitude = 0.99999,
            Latitude = 0.6,
            TrajectoryPoint = interrupted ? 0 : trajectory.Waypoints.Count - 1,
            Detected = true,
        };
        var restored = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with
            {
                Missions = [mission with { Interrupted = interrupted }],
                Ufos = [arriving],
            },
        }, content, new SplitMix64RandomSource(56));
        var continuous = CampaignState.Restore(restored.Capture(), content,
            new SplitMix64RandomSource(59));
        var craftBefore = Assert.Single(restored.Capture().Bases[0].Crafts,
            craft => craft.RuleId == "SHIP").Logistics!;

        AdvanceOne(restored);

        var afterArrival = restored.Capture();
        var stopped = Assert.Single(afterArrival.World.Ufos);
        Assert.Equal(UfoStatus.Destroyed, stopped.Status);
        Assert.Equal(1.0, stopped.Longitude);
        Assert.Equal(0.6, stopped.Latitude);
        Assert.Equal(0, stopped.Speed);
        Assert.Equal("STR_NONE_UC", stopped.Direction);
        Assert.False(stopped.Detected);
        Assert.Equal(-1, stopped.Shield);
        Assert.Equal(1, Assert.Single(afterArrival.World.Missions).LiveUfos);
        Assert.Equal(craftBefore, Assert.Single(afterArrival.Bases[0].Crafts,
            craft => craft.RuleId == "SHIP").Logistics);
        Assert.Single(afterArrival.World.Waypoints);

        var reloaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(afterArrival),
            content, seed: 57, name: "ufo-final-arrival.sav").Campaign;
        AdvanceOne(reloaded);

        Assert.Empty(reloaded.Capture().World.Ufos);
        Assert.Equal(0, Assert.Single(reloaded.Capture().World.Missions).LiveUfos);
        Assert.Equal(craftBefore.Takeoff - 1, Assert.Single(reloaded.Capture().Bases[0].Crafts,
            craft => craft.RuleId == "SHIP").Logistics!.Takeoff);

        var twoTicks = continuous.Execute(new AdvanceCampaignTime(2));
        Assert.Equal(2, Assert.IsType<CampaignTimeAdvanced>(Assert.Single(twoTicks.Events)).Summary.TickCount);
        Assert.Empty(continuous.Capture().World.Ufos);
        Assert.Equal(0, Assert.Single(continuous.Capture().World.Missions).LiveUfos);
        Assert.Equal(craftBefore.Takeoff - 1, Assert.Single(continuous.Capture().Bases[0].Crafts,
            craft => craft.RuleId == "SHIP").Logistics!.Takeoff);
    }

    [Fact]
    public void FinalArrivalStopsProcessingLaterUfosInTheSameTick()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0));
        var snapshot = campaign.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        var lastPoint = content.RuntimeRules.UfoTrajectories[
            content.RuntimeRules.UfoTrajectories.GetRequired(ufo.TrajectoryId)].Value.Waypoints.Count - 1;
        var arriving = ufo with { Longitude = 0.99999, Latitude = 0.6, TrajectoryPoint = lastPoint };
        var later = ufo with { UniqueId = 10, Id = 4 };
        var restored = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with
            {
                Missions = [Assert.Single(snapshot.World.Missions) with { LiveUfos = 2 }],
                Ufos = [arriving, later],
            },
        }, content, new SplitMix64RandomSource(58));

        restored.Execute(new AdvanceCampaignTime(1));

        var after = restored.Capture();
        Assert.Equal(UfoStatus.Destroyed, after.World.Ufos[0].Status);
        Assert.Equal(later.Position, after.World.Ufos[1].Position);
        Assert.Equal(2, Assert.Single(after.World.Missions).LiveUfos);
    }

    [Fact]
    public void AnEarlierTerminalArrivalEndsThePassBeforeALaterUnsupportedGroundArrival()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0),
            ufoRuleId: "UFO_SCOUT", missionRuleId: "MISSION_SITE", trajectoryId: "TRAJ_SITE", missionWaveNumber: 0);
        var snapshot = campaign.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        var lastPoint = content.RuntimeRules.UfoTrajectories[
            content.RuntimeRules.UfoTrajectories.GetRequired(ufo.TrajectoryId)].Value.Waypoints.Count - 1;
        var arriving = ufo with { Longitude = 0.99999, Latitude = 0.6, TrajectoryPoint = lastPoint };
        var later = ufo with
        {
            UniqueId = 10,
            Id = 4,
            // Land inside the region, as in StrategicWorldUfoLandingTests.
            Longitude = Degrees(8.02),
            Latitude = Degrees(2),
            Destination = ufo.Destination! with { Longitude = Degrees(8.02), Latitude = Degrees(2) },
            TrajectoryId = "TRAJ_LANDING_ZERO",
            TrajectoryPoint = 0,
        };
        // Select an ordinary ground arrival whose zero ground timer is still invalid.
        CampaignState Restored() => CampaignState.Restore(snapshot with
        {
            World = snapshot.World with
            {
                Missions = [Assert.Single(snapshot.World.Missions) with { LiveUfos = 2, MissionSiteZoneArea = -1 }],
                Ufos = [arriving, later],
            },
        }, content, new SplitMix64RandomSource(62));
        var restored = Restored();
        var control = Restored();

        // The forecast refused this tick conservatively; the shadow runs it as the reference does: the earlier arrival
        // destroys its UFO and ends the flight pass, so the later ground arrival is never reached.
        AdvanceOne(restored);
        var after = restored.Capture();
        Assert.Equal(UfoStatus.Destroyed, after.World.Ufos[0].Status);
        Assert.Equal(later.Position, after.World.Ufos[1].Position);
        // The promoted tick is deterministic, and what it adopted survives a save: the reloaded campaign meets the later
        // arrival's refusal on the next tick as a second, never-saved run of the same tick does.
        AdvanceOne(control);
        Assert.Equivalent(control.Capture(), after, strict: true);
        var reloaded = Reload(content, restored, 62, "terminal-arrival-promoted.sav");
        AssertTimeBlocked(control, "UFO waypoint arrival requires mission simulation.");
        AssertTimeBlocked(reloaded, "UFO waypoint arrival requires mission simulation.");
        Assert.Equivalent(control.Capture(), reloaded.Capture(), strict: true);
    }

    [Theory]
    [InlineData("hunter", "UFO hunting or escort state requires a valid original waypoint.")]
    [InlineData("shield", "UFO shield arithmetic exceeds the supported range.")]
    [InlineData("speed", "UFO speed is invalid.")]
    public void UnsupportedUfoStateReportsItsPreflightReason(string condition, string reason)
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0));
        var snapshot = campaign.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        ufo = condition switch
        {
            "hunter" => ufo with { HunterKiller = true, Hunting = true, OriginalWaypoint = null },
            "shield" => ufo with { Shield = -2 },
            "speed" => ufo with { Speed = -1 },
            _ => throw new ArgumentOutOfRangeException(nameof(condition)),
        };
        var restored = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with { Ufos = [ufo] },
        }, content, new SplitMix64RandomSource(51));

        AssertTimeBlocked(restored, reason);
    }

    [Fact]
    public void RaceDerivedShieldCapacityInitializesOnTheFirstFlyingTick()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0));
        var snapshot = campaign.Capture();
        var mission = Assert.Single(snapshot.World.Missions);
        var restored = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with { Missions = [mission with { Race = "RACE_B" }] },
        }, content, new SplitMix64RandomSource(63));

        AdvanceOne(restored);
        Assert.Equal(2, Assert.Single(restored.Capture().World.Ufos).Shield);
    }

    [Fact]
    public void MissingMissionLinkIsRejectedForOrdinarySave()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0));
        var snapshot = campaign.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);

        var error = Assert.Throws<InvalidDataException>(() => CampaignState.Restore(snapshot with
        {
            World = snapshot.World with { Ufos = [ufo with { MissionId = 999 }] },
        }, content, new SplitMix64RandomSource(52)));
        Assert.Equal("Unknown UFO mission; the save is corrupt.", error.Message);
    }

    [Fact]
    public void MissionWaveOutsideRestoredRuleLoadsAndStopsAtArrival()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0));
        var snapshot = campaign.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        var mission = Assert.Single(snapshot.World.Missions);
        var waveCount = content.RuntimeRules.AlienMissions[
            content.RuntimeRules.AlienMissions.GetRequired(mission.RuleId)].Value.Waves.Count;

        // Ufo::load accepts the stale wave; only ufoReachedWaypoint would read it.
        var outside = ufo with { MissionWaveNumber = waveCount };
        var flying = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with { Ufos = [outside] },
        }, content, new SplitMix64RandomSource(71));
        AdvanceOne(flying);

        var arriving = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with
            {
                Ufos = [outside with { Longitude = outside.Destination!.Longitude, Latitude = outside.Destination.Latitude }],
            },
        }, content, new SplitMix64RandomSource(72));
        AssertTimeBlocked(arriving, "UFO waypoint arrival requires mission simulation.");

        // Control: the same arrival with the UFO's own wave advances to its next point.
        var control = CampaignState.Restore(arriving.Capture() with
        {
            World = arriving.Capture().World with
            {
                Ufos = [Assert.Single(arriving.Capture().World.Ufos) with { MissionWaveNumber = ufo.MissionWaveNumber }],
            },
        }, content, new SplitMix64RandomSource(73));
        AdvanceOne(control);
        Assert.Equal(1, Assert.Single(control.Capture().World.Ufos).TrajectoryPoint);
    }

    [Fact]
    public void InvalidRegionalWaypointIsRejectedBeforeTimeOrRandomStateChanges()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world-invalid-area.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0),
            ufoRuleId: "UFO_SCOUT", speed: 2200, missionRuleId: "MISSION_INVALID_AREA",
            trajectoryId: "TRAJ_INVALID_AREA", missionWaveNumber: 0);
        var snapshot = campaign.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        var destination = ufo.Destination!;
        var arriving = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with
            {
                Ufos = [ufo with
                {
                    Longitude = destination.Longitude,
                    Latitude = destination.Latitude,
                }],
            },
        }, content, new SplitMix64RandomSource(72));
        var before = arriving.Capture();

        var error = Assert.Throws<InvalidDataException>(() => arriving.Execute(new AdvanceCampaignTime(1)));

        Assert.Equal("A mission area can generate an invalid UFO waypoint.", error.Message);
        Assert.Equivalent(before, arriving.Capture(), strict: true);
    }

    [Fact]
    public void MissingMissionLinkInPreCampaignStateReportsItsPreflightReason()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0));
        var snapshot = campaign.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        var restored = CampaignState.Restore(snapshot with
        {
            MonthsPassed = -1,
            World = snapshot.World with { Ufos = [ufo with { MissionId = 999 }] },
        }, content, new SplitMix64RandomSource(53));

        AssertTimeBlocked(restored, "UFO mission link requires world simulation.");
    }

    [Fact]
    public void DestroyedUfoReleasesItsMissionAndCompletedMissionExpires()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0));
        var snapshot = campaign.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        var destroyed = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with { Ufos = [ufo with { Status = UfoStatus.Destroyed }] },
        }, content, new SplitMix64RandomSource(47));

        destroyed.Execute(new AdvanceCampaignTime(1));
        Assert.Empty(destroyed.Capture().World.Ufos);
        Assert.Equal(0, Assert.Single(destroyed.Capture().World.Missions).LiveUfos);

        destroyed.Execute(new AdvanceCampaignTime(359));
        Assert.Empty(destroyed.Capture().World.Missions);

        var malformed = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with
            {
                Missions = [Assert.Single(snapshot.World.Missions) with { LiveUfos = 0 }],
                Ufos = [ufo with { Status = UfoStatus.Destroyed }],
            },
        }, content, new SplitMix64RandomSource(48));
        AssertTimeBlocked(malformed, "Destroyed UFO count exceeds its mission's live count.");
    }

    [Fact]
    public void TerminalArrivalRechecksRestoredMissionLiveCountBeforeCleanup()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0));
        var snapshot = campaign.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        var lastPoint = content.RuntimeRules.UfoTrajectories[
            content.RuntimeRules.UfoTrajectories.GetRequired(ufo.TrajectoryId)].Value.Waypoints.Count - 1;
        var restored = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with
            {
                Missions = [Assert.Single(snapshot.World.Missions) with { LiveUfos = 0 }],
                Ufos = [ufo with { Longitude = 0.99999, Latitude = 0.6, TrajectoryPoint = lastPoint }],
            },
        }, content, new SplitMix64RandomSource(64));

        AdvanceOne(restored);
        Assert.Equal(UfoStatus.Destroyed, Assert.Single(restored.Capture().World.Ufos).Status);
        AssertTimeBlocked(restored, "Destroyed UFO count exceeds its mission's live count.");
    }
}
