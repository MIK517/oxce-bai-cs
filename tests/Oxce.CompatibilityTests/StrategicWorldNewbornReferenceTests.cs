using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S15 (ADR 0058, "A newborn UFO is what the reference makes of it"): born crashed, with a negative shield capacity or
/// with a negative speed, which takes the ship off the globe's range in the reference's numbers.
/// </summary>
public sealed class StrategicWorldNewbornReferenceTests
{
    public StrategicWorldNewbornReferenceTests() => CampaignState.StageEveryTick = false;

    private static CampaignState Born(RuntimeContent content, ulong seed = 17, Func<CampaignSnapshot, CampaignSnapshot>? change = null) =>
        CampaignState.Restore((change ?? (static snapshot => snapshot))(StrategicWorldNewbornFirstArrivalTests.Snapshot(content, seed)), content,
            new SplitMix64RandomSource(seed));

    private static string Rule(string stats) => "ufos:\n  - {type: FIRST_ARRIVAL_UFO, " + stats + "}\n";

    private static int Score(CampaignState campaign) => campaign.Capture().Regions[0].ActivityAlien[^1];

    [Theory]
    // Computed apart from the port: the product and the quotient in unsigned 64 bits, the low 32 bits taken as an int.
    [InlineData(-5000, 100, -171_803_692)]
    [InlineData(2200, -50, -171_799_792)]
    [InlineData(1, -1, -171_798_692)]
    [InlineData(-2200, -50, 1100)]
    [InlineData(2200, 80, 1760)]
    [InlineData(2200, 97_612_893, 2_147_483_646)]
    [InlineData(2200, 97_612_894, -2_147_483_628)]
    [InlineData(2200, int.MaxValue, -22)]
    [InlineData(int.MaxValue, int.MaxValue, 987_842_478)]
    [InlineData(int.MinValue, int.MinValue, 1_030_792_151)]
    public void ASpeedIsTheOneOfTheReferences64BitBuild(int maximum, int percentage, int expected) =>
        Assert.Equal(expected, RuntimeUfoTrajectoryRule.ApplyPercentage(percentage, maximum));

    /// <summary>MovingTarget::move with Target's setters, written from the reference, its loops included.</summary>
    private static (double Longitude, double Latitude) ReferenceStep(double lon, double lat, double toLon, double toLat, double radians)
    {
        var dLon = Math.Sin(toLon - lon) * Math.Cos(toLat);
        var dLat = Math.Cos(lat) * Math.Sin(toLat) - Math.Sin(lat) * Math.Cos(toLat) * Math.Cos(toLon - lon);
        var length = Math.Sqrt(dLon * dLon + dLat * dLat);
        var speedLat = dLat / length * radians;
        var speedLon = dLon / length * radians / Math.Cos(lat + speedLat);
        Set(lon + speedLon);
        lat += speedLat;
        if (lat < -Math.PI / 2)
        {
            lat = -Math.PI - lat;
            Set(lon + Math.PI);
        }
        else if (lat > Math.PI / 2)
        {
            lat = Math.PI - lat;
            Set(lon - Math.PI);
        }
        return (lon, lat);

        void Set(double value)
        {
            lon = value;
            while (lon < 0) lon += 2 * Math.PI;
            while (lon >= 2 * Math.PI) lon -= 2 * Math.PI;
        }
    }

    [Theory]
    [InlineData(0.4, 0.2, -171_799_792)] // about -69 radians
    [InlineData(0.4, 50.0, -171_799_792)]
    [InlineData(3.0, -868.0, 2_147_483_647)]
    [InlineData(5.0, 1.5, -60_000)]
    [InlineData(0.4, 0.2, 3200)]
    [InlineData(0.4, 7.0, -5)]
    [InlineData(2.0, 1.5707963, 3200)] // beside the pole
    public void AStepKeepsTheReferencesOneFold(double longitude, double latitude, int speed)
    {
        var (from, to) = (new WorldPosition(longitude, latitude), new WorldPosition(1.0, 0.6));
        var radians = WorldGeometry.RadianSpeed(speed);
        if (speed == int.MaxValue) radians = 1.0; // the distance is never as long as the fastest step
        var moved = WorldGeometry.MoveRaw(from, to, radians, WorldGeometry.SpeedVector(from, to, radians), WorldGeometry.Distance(from, to));
        var expected = ReferenceStep(longitude, latitude, 1.0, 0.6, radians);
        Assert.Equal(expected.Longitude, moved.Longitude, 1e-9);
        Assert.Equal(expected.Latitude, moved.Latitude, 1e-9);
    }

    [Theory]
    [InlineData(30, false)] // 150 seconds
    [InlineData(359, false)]
    [InlineData(400, true)] // 2,000 seconds: one half hour is over, 200 are left
    public void AUfoBornCrashedIsNotScoredNorFoundByARadarAndGoesWithItsTime(int timer, bool stays)
    {
        var content = StrategicWorldNewbornFirstArrivalTests.Content(false, firstAltitude: 0, groundTimer: timer, alerts: true, finalRules: Rule("damageMax: 0"));
        var campaign = Born(content, change: static snapshot => snapshot.WithFacility("RADAR_HYPER_TEST"));
        var before = Score(campaign);
        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
        Assert.Empty(events.OfType<CampaignActionBlocked>());
        Assert.Empty(events.OfType<UfoContactDetected>());
        var after = campaign.Capture();
        Assert.Equal((before, 4), (Score(campaign), after.NextIds["STR_UFO_UNIQUE"]));
        Assert.Equal(stays ? 3 : 0, after.World.Ufos.Count);
        Assert.Equal(stays ? 3 : 0, after.World.Missions.Sum(static mission => mission.LiveUfos));
        campaign = Reload(content, campaign, 17, "born-crashed.sav");
        if (!stays) return;
        Assert.All(after.World.Ufos, static ufo => Assert.Equal((UfoStatus.Crashed, 200, 0), (ufo.Status, ufo.SecondsRemaining, ufo.CrashId)));
        // Ufo::think puts a wreck on the globe; no radar told of it.
        AdvanceUnblocked(campaign, 1);
        Assert.All(campaign.Capture().World.Ufos, static ufo => Assert.True(ufo.Detected));
        AdvanceUnblocked(campaign, 358);
        Assert.Equal(3, campaign.Capture().World.Ufos.Count);
        AdvanceUnblocked(campaign, 1);
        Assert.Equal((0, before), (campaign.Capture().World.Ufos.Count, Score(campaign)));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(50, false)]
    public void ASupplyOnTheGroundHasNoSecondsAndPlaysOnlyWhereItIsBornCrashed(int damageMaximum, bool plays)
    {
        // The supply branch of spawnUfo sets no ground timer, whatever the path says; Ufo::think asserts that a landed UFO has one.
        var content = StrategicWorldNewbornFirstArrivalTests.Content(false, firstAltitude: 0, groundTimer: 400, objective: 5, spawnZone: 5,
            finalRules: Rule("damageMax: " + damageMaximum));
        var campaign = Born(content);
        if (!plays)
        {
            AssertTimeBlocked(campaign, "Alien mission wave spawning requires world simulation.");
            return;
        }
        AdvanceUnblocked(campaign, 1);
        var after = campaign.Capture();
        Assert.Equal((0, 4), (after.World.Ufos.Count, after.NextIds["STR_UFO_UNIQUE"]));
    }

    [Fact]
    public void ANegativeShieldCapacityGivesNoShield()
    {
        var content = StrategicWorldNewbornFirstArrivalTests.Content(true, finalRules: Rule("shieldCapacity: -5"));
        var campaign = Born(content);
        for (var tick = 0; tick < 3; tick++)
        {
            AdvanceUnblocked(campaign, 1);
            Assert.All(campaign.Capture().World.Ufos, static ufo => Assert.Equal(0, ufo.Shield));
            campaign = Reload(content, campaign, 17, "negative-shield.sav");
        }
    }

    [Fact]
    public void ANewbornWithANegativeSpeedArrivesOnlyWhereItAlreadyIs()
    {
        // Ufo::think moves it, and reachedDestination compares the coordinates: one without a way to go has no direction and stays.
        var campaign = Born(StrategicWorldNewbornFirstArrivalTests.Content(false, firstSpeedPercentage: -50));
        AdvanceUnblocked(campaign, 1);
        Assert.All(campaign.Capture().World.Ufos, static ufo => Assert.Equal((1, 1760), (ufo.TrajectoryPoint, ufo.Speed)));
        campaign = Born(StrategicWorldNewbornFirstArrivalTests.Content(true, firstSpeedPercentage: -50));
        AdvanceUnblocked(campaign, 1);
        Assert.All(campaign.Capture().World.Ufos, static ufo => Assert.Equal((0, -171_799_792), (ufo.TrajectoryPoint, ufo.Speed)));
    }

    [Fact]
    public void AUfoWithANegativeSpeedJumpsAboutWithTheReferencesNumbersAndPromotesNoTick()
    {
        var content = StrategicWorldNewbornFirstArrivalTests.Content(true, firstSpeedPercentage: -50);
        var campaign = Born(content);
        AdvanceUnblocked(campaign, 1);
        var promoted = CampaignState.PromotedTicks;
        var off = 0;
        for (var tick = 0; tick < 100; tick++)
        {
            var before = campaign.Capture().World.Ufos[0];
            var place = before.RawPoint ?? before.Position;
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture().World.Ufos[0];
            var expected = ReferenceStep(place.Longitude, place.Latitude, before.Destination!.Longitude, before.Destination.Latitude,
                WorldGeometry.RadianSpeed(before.Speed));
            var raw = after.RawPoint ?? after.Position;
            Assert.Equal(expected.Latitude, raw.Latitude, 1e-9);
            Assert.Equal(Math.Cos(expected.Longitude), Math.Cos(raw.Longitude), 1e-5);
            // The same point of the sphere.
            Assert.True(after.Position.IsNormalized);
            Assert.Equal(Math.Sin(raw.Latitude), Math.Sin(after.Latitude), 1e-9);
            Assert.Equal(Math.Cos(raw.Latitude) * Math.Cos(raw.Longitude), Math.Cos(after.Latitude) * Math.Cos(after.Longitude), 1e-9);
            Assert.Equal(raw.IsNormalized, after.RawPoint is null);
            if (after.RawPoint is not null) off++;
            Assert.Equal(0, after.TrajectoryPoint);
            if (tick % 20 == 0) campaign = Reload(content, campaign, campaign.Capture().RandomState, "off-the-globe.sav");
        }
        // Only the steps whose numbers end in range find it on the globe.
        Assert.True(off > 90, $"{off}");
        Assert.InRange(CampaignState.PromotedTicks - promoted, 0, 1); // the ten minutes' tick
    }

    /// <summary>A scout near (0.4, 0.2), in "REGION", with the same point of the sphere as the reference's numbers off the globe.</summary>
    private static CampaignSnapshot Scout(RuntimeContent content, bool raw, CampaignTime time, Func<UfoSnapshot, UfoSnapshot>? change = null)
    {
        var snapshot = CreateUfoTransitCampaign(content, time, "UFO_SCOUT", 0).Capture();
        var ufo = snapshot.World.Ufos[0];
        if (change is not null) ufo = change(ufo);
        if (raw) ufo = ufo with { Longitude = 0.4 + Math.PI, Latitude = Math.PI - 0.2 };
        return snapshot with { World = snapshot.World with { Ufos = [ufo] } };
    }

    [Theory]
    [InlineData("half-hour")]
    [InlineData("lift")]
    public void NoRegionContainsAUfoOffTheGlobe(string what)
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        foreach (var raw in new[] { false, true })
        {
            var initial = what == "lift" ? Scout(content, raw, new(1, 1, 1, 1999, 1, 0, 5), static ufo => ufo with
            {
                Status = UfoStatus.Landed,
                Altitude = WorldAltitudes.Ground,
                SecondsRemaining = 5,
                LandId = 1,
            }) : Scout(content, raw, new(1, 1, 1, 1999, 1, 29, 55));
            var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(3));
            var loaded = campaign.Capture().World.Ufos[0];
            Assert.Equal(raw, loaded.RawPoint is not null);
            Assert.Equal(new WorldPosition(0.4, 0.2), loaded.Position, WithinRounding);
            var before = Score(campaign);
            AdvanceUnblocked(campaign, 1);
            Assert.Equal(raw ? 0 : what == "lift" ? 2 : 3, Score(campaign) - before);
            if (what == "lift") AssertAimed(campaign.Capture().World.Ufos[0]);
        }
    }

    // MovingTarget::calculateSpeed, from the numbers of the place where the UFO stands.
    private static void AssertAimed(UfoSnapshot ufo) =>
        Assert.Equal(WorldGeometry.SpeedVector(ufo.Place, ufo.Destination!.Position, ufo.SpeedRadian), (ufo.SpeedLongitude, ufo.SpeedLatitude));

    [Fact]
    public void AHunterOffTheGlobeAimsFromItsNumbersWhenItsCraftIsGone()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var initial = Scout(content, raw: false, new(1, 1, 1, 1999, 1, 0, 5), static ufo => ufo with
        {
            // On the ground nothing but the return of its craft ends its hunt.
            Status = UfoStatus.Landed,
            Altitude = WorldAltitudes.Ground,
            SecondsRemaining = 10_000,
            LandId = 1,
            Speed = 1000,
            Latitude = 0.2 + 3 * Math.PI,
            HunterKiller = true,
            Hunting = true,
            OriginalWaypoint = new(1.0, 0.6),
            Destination = new(WorldTargetKind.Craft, "SHIP", 1, 0.2, 0.1),
        });
        // Its craft comes home in this tick (SavedGame::stopHuntingXcomCraft).
        var campaign = CampaignState.Restore(initial.WithCraft("SHIP", static craft => craft with
        {
            Logistics = craft.Logistics! with { Status = "STR_OUT", Fuel = 300, Weapons = [], Takeoff = 0, Speed = 6000, Destination = new(WorldTargetKind.Base, WorldTargetReference.BaseType, 0, 0.2, 0.1) },
        }), content, new SplitMix64RandomSource(3));
        AdvanceUnblocked(campaign, 1);
        var ufo = campaign.Capture().World.Ufos[0];
        Assert.Equal((false, WorldTargetKind.Waypoint), (ufo.Hunting, ufo.Destination!.Kind));
        Assert.NotNull(ufo.RawPoint);
        AssertAimed(ufo);
        ufo = WorldHunting.RestoreAndAim(ufo with { RawPoint = new(0.4 + Math.PI, Math.PI - 0.2), OriginalWaypoint = new(1.0, 0.6) });
        AssertAimed(ufo);
    }

    [Fact]
    public void AUfoThatBreaksOffItsFightMovesByItsNumbers()
    {
        var (content, campaign, _) = StrategicInterceptionTests.Create(longitude: 0.4, latitude: 0.2 + 4 * Math.PI,
            extraRules: "\n  - {type: SLOW, launcher: SUPPLY, ammoMax: 0, stats: {speedMax: -5000}}\nufos: [{type: UFO_SCOUT, breakOffTime: 1}]\n");
        // The craft is slower than the UFO (2200), which breaks off at once.
        campaign = CampaignState.Restore(campaign.Capture().WithCraft("SHIP", static craft => craft with { Logistics = craft.Logistics! with { Weapons = [new("SLOW", 0), null] } }),
            content, new SplitMix64RandomSource(7));
        StrategicInterceptionTests.Start(campaign, (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!);
        for (var step = 0; step < 3000; step++)
        {
            var before = campaign.Capture().World.Ufos[0];
            Assert.Empty(campaign.Execute(new AdvanceInterceptions()).Events.OfType<CampaignActionBlocked>());
            var after = campaign.Capture().World.Ufos[0];
            if (after.Position == before.Position) continue;
            var expected = ReferenceStep(before.Place.Longitude, before.Place.Latitude, 1.0, 0.6, WorldGeometry.RadianSpeed(after.Speed));
            Assert.Equal(new WorldPosition(expected.Longitude, expected.Latitude), after.Place, WithinRounding);
            return;
        }
        Assert.Fail("The UFO did not move.");
    }

    [Fact]
    public void ACraftFollowsAUfoOffTheGlobeWithoutAnInterceptionUntilItsFuelSendsItHome()
    {
        // MovingTarget::reachedDestination compares the numbers as they are, and Target::setLatitude folds the craft's. The UFO's own
        // short steps bring its latitude nearer by half a turn each, so it takes 20,000 of them here.
        var (content, campaign, _) = StrategicInterceptionTests.Create(latitude: 0.2 + 20_000 * Math.PI);
        var start = campaign.Capture();
        campaign = CampaignState.Restore(start with { World = start.World with { Ufos = [start.World.Ufos[0] with { Speed = 1 }] } }, content, new SplitMix64RandomSource(7));
        var (promoted, ticks, fuel) = (CampaignState.PromotedTicks, 0, Ship(campaign).Fuel);
        while (!Ship(campaign).LowFuel)
        {
            Assert.True(ticks < 100_000);
            if (ticks % 120 == 1) Assert.Equal(FiveSecondEvent.None, campaign.DueFiveSecondEvent(CampaignTimeSpeed.FiveSeconds));
            var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
            Assert.DoesNotContain(events, static item => item is InterceptionStarted or CampaignActionBlocked or CraftTargetLost);
            ticks++;
            if (Ship(campaign).LowFuel) break;
            var ufo = campaign.Capture().World.Ufos[0];
            Assert.NotNull(ufo.RawPoint);
            Assert.Equal(ufo.Position, new(Ship(campaign).Longitude, Ship(campaign).Latitude), WithinRounding);
        }
        Assert.True(Ship(campaign).Fuel < fuel);
        Assert.Equal(WorldTargetKind.Base, Ship(campaign).Destination!.Kind);
        // Only the longer levels are promoted, not each tick.
        Assert.InRange(CampaignState.PromotedTicks - promoted, 0, ticks / 120 + 1);
        for (var tick = 0; Ship(campaign).Status == "STR_OUT"; tick++)
        {
            Assert.True(tick < 1000);
            AdvanceUnblocked(campaign, 1);
        }
    }

    [Fact]
    public void ACraftReachesAUfoWhoseStepPutsItOnTheGlobeAgain()
    {
        var (_, campaign, _) = StrategicInterceptionTests.Create(longitude: 0.4 + Math.PI, latitude: Math.PI - 0.2);
        Assert.NotNull(campaign.Capture().World.Ufos[0].RawPoint);
        Assert.Equal(FiveSecondEvent.Interception, campaign.DueFiveSecondEvent(CampaignTimeSpeed.FiveSeconds));
        Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<InterceptionStarted>());
        Assert.Null(campaign.Capture().World.Ufos[0].RawPoint);
    }

    [Theory]
    [InlineData(UfoStatus.Landed)]
    [InlineData(UfoStatus.Crashed)]
    public void ACraftWaitsOverAUfoThatStandsOffTheGlobe(UfoStatus status)
    {
        // Without an arrival it neither asks for its landing nor, over a wreck, flies home.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var initial = Scout(content, raw: true, new(1, 1, 1, 1999, 1, 0, 5), ufo => ufo with { Status = status, Altitude = WorldAltitudes.Ground, SecondsRemaining = 10_000, LandId = 1, Detected = true });
        var campaign = CampaignState.Restore(initial.WithCraft("SHIP", static craft => craft with
        {
            Logistics = craft.Logistics! with
            {
                Status = "STR_OUT",
                Fuel = 300,
                Weapons = [],
                Speed = 6000,
                Longitude = 0.4,
                Latitude = 0.2,
                Destination = new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, 3, 0.4, 0.2) { UniqueId = 9 },
            },
        }), content, new SplitMix64RandomSource(3));
        AdvanceUnblocked(campaign, 10);
        Assert.Equal((WorldTargetKind.Ufo, new WorldPosition(0.4, 0.2)), (Ship(campaign).Destination!.Kind, new(Math.Round(Ship(campaign).Longitude, 9), Math.Round(Ship(campaign).Latitude, 9))));
    }

    [Fact]
    public void TheLastPositionOfAUfoLostOffTheGlobeIsOnIt()
    {
        // GeoscapeState::time5Seconds gives it to the craft by a waypoint, whose setters fold it.
        var (content, campaign, _) = StrategicInterceptionTests.Create(latitude: 0.2 + 4 * Math.PI);
        var start = campaign.Capture();
        campaign = CampaignState.Restore(start with { World = start.World with { Ufos = [start.World.Ufos[0] with { Detected = false }] } }, content, new SplitMix64RandomSource(7));
        var lost = Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<CraftTargetLost>());
        Assert.True(lost.Target.Position.IsNormalized);
        Assert.Equal(campaign.Capture().World.Ufos[0].Position, lost.Target.Position, WithinRounding);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(50, false)]
    public void AUfoThatLandsWithoutATimerPlaysOnlyWhereItHasNoDamageCapacity(int damageMaximum, bool plays)
    {
        // ufoReachedWaypoint's setAltitude crashes it, and Ufo::think asserts the time of a landed one only.
        var content = StrategicWorldNewbornFirstArrivalTests.Content(false, groundTimer: 0, arrivalAltitude: 0, finalRules: Rule("damageMax: " + damageMaximum));
        var campaign = Born(content);
        if (!plays)
        {
            AssertTimeBlocked(campaign, "UFO waypoint arrival requires mission simulation.");
            return;
        }
        AdvanceUnblocked(campaign, 1);
        Assert.All(campaign.Capture().World.Ufos, static ufo => Assert.Equal((UfoStatus.Crashed, 0, 1), (ufo.Status, ufo.SecondsRemaining, ufo.TrajectoryPoint)));
        Assert.NotEmpty(campaign.Capture().World.Ufos);
        campaign = Reload(content, campaign, campaign.Capture().RandomState, "landed-without-time.sav");
        Assert.Equal(FiveSecondEvent.UfoEnd, campaign.DueFiveSecondEvent(CampaignTimeSpeed.FiveSeconds));
        AdvanceUnblocked(campaign, 1);
        Assert.Empty(campaign.Capture().World.Ufos);
    }

    [Fact]
    public void AUfoThatArrivesIsOnTheGlobeAgain()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var initial = Scout(content, raw: true, new(1, 1, 1, 1999, 1, 0, 5), static ufo => ufo with { Speed = 2200, Destination = WorldTargetReference.ForWaypoint(0, new(0.4, 0.2001)) });
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(3));
        AdvanceUnblocked(campaign, 1);
        var ufo = campaign.Capture().World.Ufos[0];
        Assert.Equal((1, null, new WorldPosition(0.4, 0.2001)), (ufo.TrajectoryPoint, ufo.RawPoint, ufo.Position));
    }

    private static readonly IEqualityComparer<WorldPosition> WithinRounding = EqualityComparer<WorldPosition>.Create(
        static (left, right) => Math.Abs(left.Longitude - right.Longitude) < 1e-9 && Math.Abs(left.Latitude - right.Latitude) < 1e-9, static _ => 0);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoRegionGivesTheScoreOfAUfoShotDownOffTheGlobe(bool raw)
    {
        var (_, campaign, world) = raw ? StrategicInterceptionTests.Create(ufoDamage: 24, longitude: 0.4 + Math.PI, latitude: Math.PI - 0.2, extraRules: Scored)
            : StrategicInterceptionTests.Create(ufoDamage: 24, extraRules: Scored);
        var before = campaign.Capture().Regions[0].ActivityXcom[^1];
        StrategicInterceptionTests.FightToTheEnd(campaign, world, StrategicInterceptionTests.Start(campaign, world));
        Assert.Equal(raw ? 0 : 5, campaign.Capture().Regions[0].ActivityXcom[^1] - before);
        AdvanceUnblocked(campaign, 1);
    }

    private const string Scored = "\nufos: [{type: UFO_SCOUT, score: 5}]\n";

    [Fact]
    public void AnEscortTakesOverTheNumbersOfItsLeader()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-hunting.rul"]);
        var initial = Scout(content, raw: true, new(1, 1, 1, 1999, 1, 29, 55), static ufo => ufo with
        { Status = UfoStatus.Landed, Altitude = WorldAltitudes.Ground, SecondsRemaining = 10_000, LandId = 1 });
        var leader = initial.World.Ufos[0];
        var escort = leader with
        {
            UniqueId = 10,
            Id = 4,
            Longitude = 0.4,
            Latitude = 0.2001,
            Status = UfoStatus.Flying,
            Altitude = WorldAltitudes.High,
            SecondsRemaining = 0,
            LandId = 0,
            Speed = 2200,
            HunterKiller = true,
            Escort = true,
            Escorting = true,
            OriginalWaypoint = new(1.0, 0.6),
            Destination = new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, leader.Id, 0.4, 0.2) { UniqueId = leader.UniqueId },
        };
        var campaign = CampaignState.Restore(initial with
        {
            World = initial.World with { Ufos = [leader, escort], Missions = [initial.World.Missions[0] with { LiveUfos = 2 }] },
        }, content, new SplitMix64RandomSource(3));
        AdvanceUnblocked(campaign, 1);
        var after = campaign.Capture().World.Ufos;
        // Its setters fold the leader's latitude once more, which is enough here.
        Assert.Equal(new WorldPosition(0.4, 0.2), after[0].Position, WithinRounding);
        Assert.Equal(after[0].Position, after[1].Position, WithinRounding);
        Assert.Null(after[1].RawPoint);
        // For a leader farther away it is not.
        leader = leader with { Longitude = 0.4, Latitude = 0.2 + 4 * Math.PI };
        campaign = CampaignState.Restore(initial with
        {
            World = initial.World with { Ufos = [leader, escort], Missions = [initial.World.Missions[0] with { LiveUfos = 2 }] },
        }, content, new SplitMix64RandomSource(3));
        AdvanceUnblocked(campaign, 1);
        after = campaign.Capture().World.Ufos;
        Assert.Equal(-3 * Math.PI - 0.2, after[1].RawPoint!.Value.Latitude, 1e-9);
        Assert.Equal(after[0].Position, after[1].Position, WithinRounding);
        Reload(content, campaign, 3, "escort-off-the-globe.sav");
        // One that is born to its leader has the numbers that Target's setters make of the leader's.
        var born = WorldHunting.InitializeEscort(escort with { Escorting = false }, requested: true, 2200, campaign.Capture().World.Ufos);
        Assert.Equal(-3 * Math.PI - 0.2, born.RawPoint!.Value.Latitude, 1e-9);
        // A leader that the save does not hold leaves its place, which Waypoint's setters take.
        var alone = initial with { World = initial.World with { Ufos = [escort with { Destination = escort.Destination! with { Latitude = Math.PI - 0.2, Longitude = 0.4 + Math.PI } }], Missions = [initial.World.Missions[0]] } };
        Assert.Equal(new WorldPosition(0.4, 0.2), CampaignState.Restore(alone, content, new SplitMix64RandomSource(3)).Capture().World.Ufos[0].Destination!.Position, WithinRounding);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACraftDoesNotMeetAnEscortWhoseLeaderIsOffTheGlobe(bool leaderFirst)
    {
        // The escort keeps its leader's numbers, so the test of the events expects it there and not at the folded point, where the craft is.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-hunting.rul"]);
        var initial = Scout(content, raw: false, new(1, 1, 1, 1999, 1, 0, 5), static ufo => ufo with
        { Status = UfoStatus.Landed, Altitude = WorldAltitudes.Ground, SecondsRemaining = 10_000, LandId = 1, Latitude = 0.2 + 4 * Math.PI });
        var leader = initial.World.Ufos[0];
        var escort = leader with
        {
            UniqueId = 10,
            Id = 4,
            Status = UfoStatus.Flying,
            Altitude = WorldAltitudes.High,
            SecondsRemaining = 0,
            LandId = 0,
            Speed = 2200,
            Detected = true,
            Escort = true,
            Escorting = true,
            OriginalWaypoint = new(1.0, 0.6),
            Destination = new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, leader.Id, 0.4, 0.2) { UniqueId = leader.UniqueId },
        };
        var campaign = CampaignState.Restore((initial with
        {
            World = initial.World with { Ufos = leaderFirst ? [leader, escort] : [escort, leader], Missions = [initial.World.Missions[0] with { LiveUfos = 2 }] },
        }).WithCraft("SHIP", static craft => craft with
        {
            Logistics = craft.Logistics! with
            {
                Status = "STR_OUT",
                Fuel = 300,
                Speed = 6000,
                Longitude = 0.4,
                Latitude = 0.2,
                Destination = new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, 4, 0.4, 0.2) { UniqueId = 10 },
            },
        }), content, new SplitMix64RandomSource(3));
        var promoted = CampaignState.PromotedTicks;
        for (var tick = 0; tick < 10; tick++)
        {
            Assert.Equal(FiveSecondEvent.None, campaign.DueFiveSecondEvent(CampaignTimeSpeed.FiveSeconds));
            Assert.DoesNotContain(campaign.Execute(new AdvanceCampaignTime(1)).Events, static item => item is InterceptionStarted or CampaignActionBlocked or CraftTargetLost);
            Assert.NotNull(campaign.Capture().World.Ufos.Single(static ufo => ufo.Id == 4).RawPoint);
            Assert.Equal(WorldTargetKind.Ufo, Ship(campaign).Destination!.Kind);
        }
        Assert.Equal(promoted, CampaignState.PromotedTicks);
    }

    [Fact]
    public void ASaveHoldsTheReferencesNumbersAndRefusesOnlyDamagedOnes()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var initial = Scout(content, raw: true, new(1, 1, 1, 1999, 1, 0, 5));
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(3));
        var yaml = OxceSaveAdapter.EmitNewCampaign(campaign.Capture());
        var latitude = (Math.PI - 0.2).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("lat: " + latitude, yaml, StringComparison.Ordinal);
        // Ufo::load makes a waypoint of the place where a save names no target.
        campaign = CampaignState.Restore(initial with { World = initial.World with { Ufos = [initial.World.Ufos[0] with { Destination = null }] } },
            content, new SplitMix64RandomSource(3));
        Assert.True(campaign.Capture().World.Ufos[0].Destination!.Position.IsNormalized);
        foreach (var (value, accepted) in new[] { (1e12, true), (-1e12, true), (1.1e12, false), (double.NaN, false), (double.PositiveInfinity, false) })
        {
            var ufo = initial.World.Ufos[0] with { Latitude = value };
            var damaged = initial with { World = initial.World with { Ufos = [ufo] } };
            if (accepted) AdvanceUnblocked(CampaignState.Restore(damaged, content, new SplitMix64RandomSource(3)), 1);
            else Assert.Throws<InvalidDataException>(() => CampaignState.Restore(damaged, content, new SplitMix64RandomSource(3)));
        }
        Assert.Throws<InvalidDataException>(() => CampaignState.Restore(initial with
        { World = initial.World with { Ufos = [initial.World.Ufos[0] with { Longitude = double.NaN }] } }, content, new SplitMix64RandomSource(3)));
    }

    [Fact]
    public void AHunterWithANegativeMaximumFliesAwayFromItsCraft()
    {
        // Ufo::setTargetedXcomCraft computes in int, without the trajectory's function.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-hunting.rul"], """
            hunterKillerFastRetarget: true
            crafts: [{type: SHIP, fuelMax: 1000}]
            ufos: [{type: HUNTER, speedMax: -2000, huntSpeed: 150}]
            """, extraRulesAfterOverlays: true);
        var snapshot = CreateUfoTransitCampaign(content, new(1, 1, 1, 1999, 1, 0, 5), "HUNTER", 2200).Capture();
        snapshot = (snapshot with { World = snapshot.World with { Ufos = [snapshot.World.Ufos[0] with { HunterKiller = true }] } })
            .WithCraft("SHIP", static craft => craft with
            { Logistics = craft.Logistics! with { Status = "STR_OUT", Fuel = 1000, Weapons = [], Longitude = 0.41, Latitude = 0.2, Destination = null } });
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(3));
        AdvanceUnblocked(campaign, 1);
        var hunter = campaign.Capture().World.Ufos[0];
        Assert.Equal((true, -3000), (hunter.Hunting, hunter.Speed));
        Assert.True(hunter.Longitude < 0.4);
        AdvanceUnblocked(campaign, 5);
        Assert.True(campaign.Capture().World.Ufos[0].Longitude < hunter.Longitude);
    }

    /// <summary>A craft in the hangar that only a save can hold: it has a destination.</summary>
    private static CampaignState DockedWith(RuntimeContent content, WorldTargetReference destination, int takeoff, Func<CampaignSnapshot, CampaignSnapshot>? change = null)
    {
        var snapshot = CreateUfoTransitCampaign(content, new(1, 1, 1, 1999, 1, 0, 5)).Capture().WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with { Status = "STR_REFUELLING", Fuel = 300, Weapons = [], Speed = 6000, Takeoff = takeoff, Destination = destination, IsAutoPatrolling = false },
        });
        return CampaignState.Restore((change ?? (static value => value))(snapshot), content, new SplitMix64RandomSource(3));
    }

    private static CraftLogisticsState Ship(CampaignState campaign) => campaign.Capture().Bases[0].Crafts.Single(static craft => craft.RuleId == "SHIP").Logistics!;

    [Fact]
    public void ACraftThatIsNotOutFliesToItsDestinationWithTheStatusItHas()
    {
        // Craft::think asks no status. The fuel and the radar do: GeoscapeState::time10Minutes, SavedGame's active crafts.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var place = new WorldPosition(0.2, 0.1 + 2.5 * WorldGeometry.RadianSpeed(6000));
        var campaign = DockedWith(content, WorldTargetReference.ForWaypoint(1, place), 60, snapshot => snapshot with
        { World = snapshot.World with { Waypoints = [new(1, place.Longitude, place.Latitude)] } });
        var promoted = CampaignState.PromotedTicks;
        AdvanceUnblocked(campaign, 60);
        Assert.Equal(promoted, CampaignState.PromotedTicks);
        Assert.Equal((0, 0.1), (Ship(campaign).Takeoff, Ship(campaign).Latitude));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(0.1 + WorldGeometry.RadianSpeed(6000), Ship(campaign).Latitude, 1e-9);
        // A save on the way: Craft::load starts the takeoff again, as it finds none left and a craft that is not out.
        campaign = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(campaign.Capture()), content, seed: 3, name: "docked-in-flight.sav").Campaign;
        Assert.Equal(("STR_REFUELLING", 60, 6000), (Ship(campaign).Status, Ship(campaign).Takeoff, Ship(campaign).Speed));
        AdvanceUnblocked(campaign, 61);
        Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<CraftArrivedAtWaypoint>());
        // Craft::setDestination(0) halves the speed and, for one that is not out, starts the takeoff.
        var state = Ship(campaign);
        Assert.Equal(("STR_REFUELLING", 3000, 60, null), (state.Status, state.Speed, state.Takeoff, state.Destination));
        AdvanceUnblocked(campaign, 130);
        Assert.Equal((place.Latitude, 300), (Ship(campaign).Latitude, Ship(campaign).Fuel));
        Reload(content, campaign, 3, "docked-away.sav");
        // Craft::finishLoading sets a craft as the destination last, so its takeoff begins again whatever the save says.
        campaign = DockedWith(content, new(WorldTargetKind.Craft, "INTERCEPTOR", 1, 0.2, 0.1), 30);
        campaign = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(campaign.Capture()), content, seed: 3, name: "docked-escort.sav").Campaign;
        Assert.Equal(60, Ship(campaign).Takeoff);
    }

    [Fact]
    public void AShadowKeepsTheSpeedOfACraftThatIsNotOut()
    {
        // Only a load sets its destination, and with it the speed, again; a shadow is none.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = DockedWith(content, WorldTargetReference.ForWaypoint(1, new(1.0, 0.6)), 0, static snapshot => snapshot with
        { Time = new(1, 1, 1, 1999, 1, 9, 55), World = snapshot.World with { Waypoints = [new(1, 1.0, 0.6)] } });
        campaign = CampaignState.Restore(campaign.Capture().WithCraft("SHIP", static craft => craft with { Logistics = craft.Logistics! with { Speed = 500 } }), content, new SplitMix64RandomSource(3));
        var promoted = CampaignState.PromotedTicks;
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
        Assert.Equal(500, Ship(campaign).Speed);
    }

    [Theory]
    // Craft::load sets a destination that it finds, which gives the full speed by the rules of today, and reads the takeoff after it.
    [InlineData("STR_OUT", "waypoint", 0, false, 6000, 0)]
    [InlineData("STR_OUT", "waypoint", 20, false, 6000, 20)]
    [InlineData("STR_READY", "waypoint", 0, false, 6000, 60)]
    [InlineData("STR_READY", "waypoint", 20, false, 6000, 20)]
    [InlineData("STR_OUT", "base", 0, false, 6000, 0)]
    // One that is gone sets nothing, and a craft on patrol has none.
    [InlineData("STR_OUT", "gone", 0, false, 500, 0)]
    [InlineData("STR_READY", "gone", 0, false, 500, 0)]
    [InlineData("STR_OUT", "none", 0, false, 500, 0)]
    // One in the battlescape stands still, but for a craft as its target, which finishLoading sets last.
    [InlineData("STR_OUT", "waypoint", 0, true, 0, 0)]
    [InlineData("STR_READY", "waypoint", 0, true, 0, 60)]
    [InlineData("STR_OUT", "craft", 0, true, 6000, 0)]
    [InlineData("STR_READY", "craft", 20, false, 6000, 60)]
    // Craft::load has a branch of its own for each kind of target.
    [InlineData("STR_READY", "ufo", 0, false, 6000, 60)]
    [InlineData("STR_READY", "site", 0, false, 6000, 60)]
    [InlineData("STR_READY", "alien base", 0, false, 6000, 60)]
    // The weapons and their bonuses are read before the destination.
    [InlineData("STR_OUT", "waypoint armed", 0, false, 6500, 0)]
    public void ALoadGivesACraftItsDestinationAnew(string status, string target, int takeoff, bool inBattlescape, int speed, int loadedTakeoff)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], finalRules: "craftWeapons: [{type: FAST, ammoMax: 0, launcher: SUPPLY, stats: {speedMax: 500}}]");
        var snapshot = CreateUfoTransitCampaign(content, new(1, 1, 1, 1999, 1, 0, 5)).Capture();
        snapshot = (snapshot with
        {
            World = snapshot.World with
            {
                Waypoints = [new(1, 1.0, 0.6)],
                MissionSites = [new MissionSiteSnapshot(5, "MISSION_SITE", "SITE_DEPLOY", "RACE_A", 1.0, 0.6, 100_000) { Detected = true }],
                AlienBases = [new AlienBaseSnapshot(6, "ALIEN_BASE_DEPLOY", "RACE_A", 1.0, 0.6) { Discovered = true }],
            },
        }).WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with
            {
                Status = status,
                Fuel = 300,
                Weapons = target == "waypoint armed" ? [new("FAST", 0), null] : [],
                Speed = 500,
                Takeoff = takeoff,
                InBattlescape = inBattlescape,
                Destination = target switch
                {
                    "waypoint" or "waypoint armed" => WorldTargetReference.ForWaypoint(1, new(1.0, 0.6)),
                    "ufo" => new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, 3, 0.4, 0.2) { UniqueId = 9 },
                    "site" => new(WorldTargetKind.MissionSite, "STR_TERROR_SITE", 5, 1.0, 0.6),
                    "alien base" => new(WorldTargetKind.AlienBase, "STR_ALIEN_BASE", 6, 1.0, 0.6),
                    "gone" => WorldTargetReference.ForWaypoint(2, new(1.0, 0.6)),
                    "base" => new(WorldTargetKind.Base, WorldTargetReference.BaseType, 0, 0.2, 0.1),
                    "craft" => new(WorldTargetKind.Craft, "INTERCEPTOR", 1, 0.2, 0.1),
                    _ => null,
                },
            },
        });
        var loaded = Ship(TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(snapshot), content, seed: 3, name: "given-anew.sav").Campaign);
        Assert.Equal((speed, loadedTakeoff, target is "gone" or "none"), (loaded.Speed, loaded.Takeoff, loaded.Destination is null));
        if (speed >= 6000) Assert.Equal(WorldGeometry.RadianSpeed(speed), loaded.SpeedRadian);
    }

    [Theory]
    [InlineData("STR_READY", 0, 6000, 60)]
    [InlineData("STR_READY", 20, 6000, 20)]
    [InlineData("STR_OUT", 0, 6000, 0)]
    public void ALoadGivesACraftInATransferItsWayHomeAnew(string status, int takeoff, int speed, int loadedTakeoff)
    {
        // Transfer::load calls Craft::load. Only an edited save has such a craft.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = CreateSnapshot(content, "Craft in a transfer");
        var owner = snapshot.Bases[0];
        var ship = owner.Crafts.Single(static craft => craft.RuleId == "SHIP");
        ship = ship with
        {
            Logistics = ship.Logistics with
            { Status = status, Weapons = [], Speed = 500, Takeoff = takeoff, Destination = new(WorldTargetKind.Base, WorldTargetReference.BaseType, 0, 0.2, 0.1) },
        };
        snapshot = snapshot with
        {
            Bases = [owner with { Crafts = [.. owner.Crafts.Where(static craft => craft.RuleId != "SHIP")], Transfers = [new(700, 5, CampaignTransferKind.Craft, "SHIP", 1, Craft: ship)] },
                .. snapshot.Bases.Skip(1)],
        };
        var loaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(snapshot), content, seed: 3, name: "transferred-craft.sav").Campaign;
        var state = Assert.Single(loaded.Capture().Bases[0].Transfers).Craft!.Logistics;
        Assert.Equal((speed, WorldGeometry.RadianSpeed(speed), loadedTakeoff), (state.Speed, state.SpeedRadian, state.Takeoff));
    }

    [Fact]
    public void AControlThatALoadWouldChangeIsComparedAsItWasPlayed()
    {
        // The helper of the save tests: the control plays on itself, as a copy made from its capture would have lost what a save loses.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var control = DockedWith(content, new(WorldTargetKind.Base, WorldTargetReference.BaseType, 0, 0.2, 0.1), 30);
        control = CampaignState.Restore(control.Capture().WithCraft("SHIP", static craft => craft with { Logistics = craft.Logistics! with { Speed = 500 } }),
            content, new SplitMix64RandomSource(17));
        var before = control.Capture().Time;
        AssertContinuesLike(control, Reload(content, control, 17, "changed-control.sav"), 2);
        Assert.NotEqual(before, control.Capture().Time);
    }

    [Fact]
    public void ACraftThatIsNotOutComesHomeWhereItsTargetIsLost()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        // The UFO is out of sight: the craft stays where it is. One that is in a battle sends it home.
        foreach (var gone in new[] { false, true })
        {
            var campaign = DockedWith(content, new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, 3, 0.4, 0.2) { UniqueId = 9 }, 0, snapshot => snapshot with
            { World = snapshot.World with { Ufos = [snapshot.World.Ufos[0] with { Status = gone ? UfoStatus.IgnoreMe : UfoStatus.Flying }] } });
            var lost = Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<CraftTargetLost>());
            Assert.Equal(gone, lost.ReturningToBase);
            var state = Ship(campaign);
            // At home it arrives in the same tick, which Craft::checkup ends.
            Assert.Null(state.Destination);
            Assert.Equal((gone ? "STR_READY" : "STR_REFUELLING", gone ? 0 : 3000, gone ? 0 : 59), (state.Status, state.Speed, state.Takeoff));
        }
    }

    [Fact]
    public void ACraftThatIsNotOutFightsTheUfoItReaches()
    {
        var (content, campaign, _) = StrategicInterceptionTests.Create(ufoDamage: 24);
        campaign = CampaignState.Restore(campaign.Capture().WithCraft("SHIP", static craft => craft with { Logistics = craft.Logistics! with { Status = "STR_READY" } }),
            content, new SplitMix64RandomSource(7));
        var world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;
        Assert.Equal(FiveSecondEvent.Interception, campaign.DueFiveSecondEvent(CampaignTimeSpeed.FiveSeconds));
        var started = Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<InterceptionStarted>());
        StrategicInterceptionTests.FightToTheEnd(campaign, world, started.Interception);
        Assert.Equal(("STR_READY", 60, WorldTargetKind.Base), (Ship(campaign).Status, Ship(campaign).Takeoff, Ship(campaign).Destination!.Kind));
        Assert.Equal(UfoStatus.Destroyed, campaign.Capture().World.Ufos[0].Status);
        AdvanceUnblocked(campaign, 1);
        Reload(content, campaign, campaign.Capture().RandomState, "docked-fight.sav");
        AdvanceUnblocked(campaign, 360);
    }

    [Fact]
    public void ACraftThatIsNotOutLandsAtItsSiteAndGoesHomeForARefusal()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = DockedWith(content, new(WorldTargetKind.MissionSite, "STR_TERROR_SITE", 5, 0.2, 0.1), 0, static snapshot => snapshot with
        {
            Bases = [snapshot.Bases[0] with
            {
                Soldiers = [.. snapshot.Bases[0].Soldiers.Select(static soldier => soldier with
                { Personal = soldier.Personal! with { CraftType = "SHIP", CraftId = 1 } })],
            }, .. snapshot.Bases.Skip(1)],
            World = snapshot.World with
            { MissionSites = [new MissionSiteSnapshot(5, "MISSION_SITE", "SITE_DEPLOY", "RACE_A", 0.2, 0.1, 100_000) { Detected = true }] },
        });
        var request = AssertLandingRequested(campaign);
        Assert.Empty(campaign.Execute(new AnswerLanding(request.Confirmation, LandingAnswer.No)).Events.OfType<CampaignActionBlocked>());
        var state = Ship(campaign);
        Assert.Equal(("STR_REFUELLING", 60, WorldTargetKind.Base), (state.Status, state.Takeoff, state.Destination!.Kind));
        AdvanceUnblocked(campaign, 1);
        Assert.Null(Ship(campaign).Destination);
    }
}
