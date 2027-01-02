using System.Collections;
using System.Reflection;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S4 and S5 (ADR 0058, "A five-second tick is promoted by a test of its events"): each clause of the test, and the
/// states that last, for which it may not ask for a promotion. The private saves' days count its events
/// (<see cref="PrivateStrategicOneDayTests"/>).
/// </summary>
public sealed class StrategicWorldFiveSecondEventTests
{
    // The staged mode promotes the ticks without an event too.
    public StrategicWorldFiveSecondEventTests() => CampaignState.StageEveryTick = false;

    private static readonly WorldPosition Alpha = new(0.2, 0.1);
    private static readonly WorldPosition UfoStart = new(0.4, 0.2);
    private static readonly double UfoStep = WorldGeometry.RadianSpeed(2200);
    private static readonly double CraftStep = WorldGeometry.RadianSpeed(6000);

    private static RuntimeContent Content(string extraRules = "", bool fast = true) =>
        StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-hunting.rul"],
            "hunterKillerFastRetarget: " + (fast ? "true" : "false") + "\n" + (extraRules.Contains("crafts:", StringComparison.Ordinal) ? "" :
                "crafts: [{type: SHIP, fuelMax: 1000, weapons: 2}]\n") + extraRules, extraRulesAfterOverlays: true);

    /// <summary>One UFO of the rule "HUNTER" on its way to its waypoint, and one craft in the hangar.</summary>
    private static CampaignSnapshot Start(RuntimeContent content)
    {
        var snapshot = CreateUfoTransitCampaign(content, new(1, 1, 1, 1999, 1, 0, 5), "HUNTER", 2200).Capture();
        var owner = snapshot.Bases[0];
        var ship = owner.Crafts.Single(static craft => craft.RuleId == "SHIP");
        return snapshot with
        {
            Bases = [owner with
            {
                Crafts = [ship with { Logistics = ship.Logistics! with { Status = "STR_READY", Fuel = 1000, Weapons = [] } }],
                Soldiers = [], Transfers = [], Productions = [], Research = [],
            }],
        };
    }

    private static CampaignSnapshot With(CampaignSnapshot snapshot, Func<UfoSnapshot, UfoSnapshot> ufo) =>
        WithUfos(snapshot, ufo(snapshot.World.Ufos[0]));

    private static CampaignSnapshot WithUfos(CampaignSnapshot snapshot, params UfoSnapshot[] ufos) => snapshot with
    {
        World = snapshot.World with { Missions = [snapshot.World.Missions[0] with { LiveUfos = ufos.Length }], Ufos = ufos },
    };

    private static CampaignSnapshot Ship(CampaignSnapshot snapshot, Func<CraftLogisticsState, CraftLogisticsState> change) =>
        snapshot.WithCraft("SHIP", craft => craft with { Logistics = change(craft.Logistics!) });

    private static CampaignSnapshot Flying(CampaignSnapshot snapshot, WorldPosition from, WorldTargetReference? to) => Ship(snapshot, state => state with
    {
        Status = "STR_OUT",
        Speed = 6000,
        Longitude = from.Longitude,
        Latitude = from.Latitude,
        Destination = to,
    });

    private static WorldTargetReference Target(UfoSnapshot ufo) =>
        new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, ufo.Id, ufo.Longitude, ufo.Latitude) { UniqueId = ufo.UniqueId };

    private static WorldTargetReference ShipAt(WorldPosition place) => new(WorldTargetKind.Craft, "SHIP", 1, place.Longitude, place.Latitude);

    private static WorldTargetReference Home => new(WorldTargetKind.Base, WorldTargetReference.BaseType, 0, Alpha.Longitude, Alpha.Latitude);

    private static CampaignState Restore(RuntimeContent content, CampaignSnapshot snapshot) =>
        CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(81));

    private static FieldInfo Field(string name) => typeof(CampaignWorld).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static List<UfoSnapshot> Ufos(CampaignState campaign) =>
        (List<UfoSnapshot>)Field("_ufos").GetValue(campaign.GetQuery<ICampaignInterceptionQuery>())!;

    /// <summary>Asks twice, which changes and draws nothing.</summary>
    private static FiveSecondEvent Due(CampaignState campaign, CampaignTimeSpeed speed = CampaignTimeSpeed.FiveSeconds)
    {
        var before = campaign.Capture();
        var due = campaign.DueFiveSecondEvent(speed);
        Assert.Equal(due, campaign.DueFiveSecondEvent(speed));
        AssertSameState(before, campaign.Capture());
        return due;
    }

    /// <summary>No event is due, and the tick runs on the campaign itself; a shadow would play it alike.</summary>
    private static IReadOnlyList<ICampaignEvent> AssertDirect(CampaignState campaign, CampaignTimeSpeed speed = CampaignTimeSpeed.FiveSeconds)
    {
        Assert.Equal(FiveSecondEvent.None, Due(campaign, speed));
        var promoted = CampaignState.PromotedTicks;
        var events = campaign.Execute(new AdvanceCampaignTime(1) { SelectedSpeed = speed }).Events;
        Assert.Equal(promoted, CampaignState.PromotedTicks);
        Assert.Equal(1, Assert.Single(events.OfType<CampaignTimeAdvanced>()).Summary.TickCount);
        Assert.Empty(events.OfType<CampaignActionBlocked>());
        return events;
    }

    [Fact]
    public void AFlyingUfoIsAskedForItsDestinationItsNumbersAndItsArrival()
    {
        var content = Content();
        var start = Start(content);
        AssertDirect(Restore(content, start));
        // A load gives every UFO a destination, so this one is taken away from the live state.
        var campaign = Restore(content, start);
        var ufos = Ufos(campaign);
        ufos[0] = ufos[0] with { Destination = null };
        Assert.Equal(FiveSecondEvent.UfoWithoutDestination, Due(campaign));
        // These last for as long as the UFO flies, and their step cannot fail.
        AssertDirect(Restore(content, With(start, static ufo => ufo with { Speed = -1 })));
        AssertDirect(Restore(content, With(start, static ufo => ufo with { Shield = -2 })));
        AssertDirect(Restore(content, With(start, static ufo => ufo with { Latitude = 5 })));
        // No step of a negative speed is as long as the distance, but a UFO at its destination has nowhere to go.
        Assert.Equal(FiveSecondEvent.UfoArrival, Due(Restore(content, With(start, static ufo => ufo with
        { Speed = -1, Destination = WorldTargetReference.ForWaypoint(0, UfoStart) }))));
        foreach (var (steps, due) in new[] { (0.99, FiveSecondEvent.UfoArrival), (1.01, FiveSecondEvent.None) })
            Assert.Equal(due, Due(Restore(content, With(start, ufo => ufo with
            {
                Destination = WorldTargetReference.ForWaypoint(0, new(UfoStart.Longitude, UfoStart.Latitude + steps * UfoStep)),
            }))));
    }

    [Fact]
    public void AUfoWithoutAMissionIsAskedForNothingUntilItArrives()
    {
        // It may load before the first month and flies on.
        var content = Content();
        var start = Start(content) with { MonthsPassed = -1 };
        start = start with { World = start.World with { Missions = [], Ufos = [start.World.Ufos[0] with { MissionId = 0 }] } };
        AssertDirect(Restore(content, start));
        Assert.Equal(FiveSecondEvent.UfoArrival, Due(Restore(content, start with
        {
            World = start.World with { Ufos = [start.World.Ufos[0] with { Destination = WorldTargetReference.ForWaypoint(0, UfoStart) }] },
        })));
    }

    [Theory]
    [InlineData("shieldCapacity: -1", true, FiveSecondEvent.None)]
    [InlineData("shieldCapacity: 1, raceBonus: {RACE_A: {shieldCapacity: 2147483647}}", true, FiveSecondEvent.UfoNumbers)]
    [InlineData("shieldCapacity: 1, raceBonus: {RACE_A: {shieldCapacity: 2147483646}}", true, FiveSecondEvent.None)]
    [InlineData("shieldCapacity: 10, shieldRechargeInGeoscape: 1, raceBonus: {RACE_A: {shieldRechargeInGeoscape: 2147483647}}", true, FiveSecondEvent.UfoNumbers)]
    // A shield that its recharge takes past the range.
    [InlineData("shieldCapacity: 2147483647, shieldRechargeInGeoscape: 1000", true, FiveSecondEvent.UfoNumbers)]
    // A UFO without a mission has no race's bonus.
    [InlineData("shieldCapacity: 2147483647, shieldRechargeInGeoscape: 1000", false, FiveSecondEvent.UfoNumbers)]
    [InlineData("shieldCapacity: 1, raceBonus: {RACE_A: {shieldCapacity: 2147483647}}", false, FiveSecondEvent.None)]
    public void AFlyingUfoIsAskedForTheShieldOfItsRuleAndOfItsRace(string rule, bool mission, object due)
    {
        var content = Content("ufos: [{type: HUNTER, " + rule + "}]\n");
        var start = With(Start(content), static ufo => ufo with { Shield = 2147483640 });
        Assert.Equal("RACE_A", start.World.Missions[0].Race);
        if (!mission) start = start with { MonthsPassed = -1, World = start.World with { Missions = [], Ufos = [start.World.Ufos[0] with { MissionId = 0 }] } };
        var campaign = Restore(content, start);
        Assert.Equal((FiveSecondEvent)due, Due(campaign));
        if ((FiveSecondEvent)due == FiveSecondEvent.None) AssertDirect(campaign);
    }

    [Theory]
    [InlineData(UfoStatus.Landed, 10, "STR_GROUND", FiveSecondEvent.None)]
    [InlineData(UfoStatus.Landed, 5, "STR_GROUND", FiveSecondEvent.UfoLift)]
    [InlineData(UfoStatus.Landed, 0, "STR_GROUND", FiveSecondEvent.LandedUfoState)]
    [InlineData(UfoStatus.Landed, -5, "STR_GROUND", FiveSecondEvent.LandedUfoState)]
    [InlineData(UfoStatus.Landed, 12, "STR_GROUND", FiveSecondEvent.LandedUfoState)]
    [InlineData(UfoStatus.Landed, 10, "STR_LOW_UC", FiveSecondEvent.LandedUfoState)]
    [InlineData(UfoStatus.Crashed, 1800, "STR_GROUND", FiveSecondEvent.None)]
    [InlineData(UfoStatus.Crashed, 0, "STR_GROUND", FiveSecondEvent.UfoEnd)]
    [InlineData(UfoStatus.Destroyed, 0, "STR_GROUND", FiveSecondEvent.UfoEnd)]
    [InlineData(UfoStatus.IgnoreMe, 0, "STR_GROUND", FiveSecondEvent.None)] // in a battle
    public void AUfoOnTheGroundIsAskedForItsEndItsLiftAndItsState(object status, int seconds, string altitude, object due)
    {
        var content = Content();
        var campaign = Restore(content, With(Start(content), ufo => ufo with
        {
            Status = (UfoStatus)status,
            SecondsRemaining = Math.Max(seconds, 0),
            Altitude = altitude,
            Speed = 0,
            LandId = (UfoStatus)status == UfoStatus.Landed ? 1 : 0,
            CrashId = (UfoStatus)status == UfoStatus.Crashed ? 1 : 0,
            TrajectoryId = "TRAJ_LANDING",
        }));
        // A load refuses a timer below 0.
        if (seconds < 0) Ufos(campaign)[0] = Ufos(campaign)[0] with { SecondsRemaining = seconds };
        Assert.Equal((FiveSecondEvent)due, Due(campaign));
    }

    private static UfoSnapshot Hunter(UfoSnapshot ufo, WorldPosition craft) => ufo with
    {
        HunterKiller = true,
        Hunting = true,
        OriginalWaypoint = new(1.0, 0.6),
        Destination = ShipAt(craft),
    };

    [Fact]
    public void AHuntThatBeginsIsAnEventAndOneThatGoesOnIsNone()
    {
        var content = Content();
        var place = new WorldPosition(UfoStart.Longitude + 10 * UfoStep, UfoStart.Latitude);
        var seen = Flying(With(Start(content), static ufo => ufo with { HunterKiller = true }), place, null);
        Assert.Equal(FiveSecondEvent.Hunt, Due(Restore(content, seen)));
        // The targets are looked for in these ticks only at the two shortest speeds, and only with the rule.
        AssertDirect(Restore(content, seen), CampaignTimeSpeed.FiveMinutes);
        var slow = Content(fast: false);
        Assert.Equal(FiveSecondEvent.None, Due(Restore(slow, seen)));
        AssertDirect(Restore(content, With(seen, ufo => Hunter(ufo, place))));
        // The projection refuses a hunter without its waypoint, for as long as it hunts.
        Assert.Equal(FiveSecondEvent.Hunt, Due(Restore(content, With(seen, ufo => Hunter(ufo, place) with { OriginalWaypoint = null }))));

        // What the projection caches of the crafts must not outlive the question.
        var campaign = Restore(content, seen);
        var world = campaign.GetQuery<ICampaignInterceptionQuery>()!;
        Assert.Equal(FiveSecondEvent.Hunt, Due(campaign));
        foreach (var name in new[] { "_huntingCandidates", "_huntingFacts", "_eventUfos", "_eventUfoPositions" })
            Assert.Empty((ICollection)Field(name).GetValue(world)!);
    }

    [Fact]
    public void AHunterAtItsCraftAttacksUnlessTheCraftHasNoDamageCapacityOrAnotherAttackIsOpen()
    {
        var content = Content();
        var place = new WorldPosition(UfoStart.Longitude, UfoStart.Latitude + 0.5 * UfoStep);
        var start = Flying(Start(content), place, null);
        start = With(Ship(start, static state => state with { Speed = 0 }), ufo => Hunter(ufo, place) with { HuntMode = 1 });
        var campaign = Restore(content, start);
        Assert.Equal(FiveSecondEvent.HunterAttack, Due(campaign));
        AssertInterceptionStarts(campaign, ufoAttacking: true);

        // The port loses no craft without a damage capacity, and none is attacked. (With hunt mode 0 the projection refuses it.)
        var undamageable = Content("crafts: [{type: SHIP, fuelMax: 1000, damageMax: 0}]\n");
        AssertDirect(Restore(undamageable, start));

        // Another hunter's window is open, so this one waits beside its craft, tick after tick.
        var owner = start.Bases[0];
        var second = owner.Crafts[0] with { Id = 2, Logistics = owner.Crafts[0].Logistics! with { Longitude = 1.5 } };
        var other = start.World.Ufos[0] with
        {
            UniqueId = 10,
            Id = 4,
            Longitude = 1.5,
            Latitude = place.Latitude,
            Destination = new(WorldTargetKind.Craft, "SHIP", 2, 1.5, place.Latitude),
        };
        campaign = Restore(content, WithUfos(start, start.World.Ufos[0], other) with { Bases = [owner with { Crafts = [owner.Crafts[0], second] }] });
        var world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;
        Assert.Equal(FiveSecondEvent.HunterAttack, Due(campaign));
        world.StartInterception(campaign.BaseStates[0], 1, 10, ufoIsAttacking: true);
        Assert.Equal(FiveSecondEvent.None, Due(campaign));
    }

    [Theory]
    [InlineData("TRAJ_PATROL", 0, false)]
    [InlineData("TRAJ_PATROL", 0, true)]
    [InlineData("TRAJ_LANDING", 0, false)]
    [InlineData("TRAJ_LANDING", 1, false)] // the next point is on the ground
    [InlineData("TRAJ_LANDING", 3, false)] // the last point
    public void AHunterAtACraftThatItsFightDestroyedGoesOnWithItsMissionAsAtAWaypoint(string trajectory, int point, bool interrupted)
    {
        // GeoscapeState::time5Seconds: the hunter attacks a craft that lives, and at a destroyed one it falls through to ufoReachedWaypoint.
        var content = Content();
        var place = new WorldPosition(UfoStart.Longitude, UfoStart.Latitude + 0.5 * UfoStep);
        var start = Flying(Start(content), place, null);
        start = Ship(start, static state => state with { Speed = 0, Damage = 100 });
        start = With(start, ufo => ufo with { TrajectoryId = trajectory, TrajectoryPoint = point, HunterKiller = true, HuntMode = 1 });
        start = start with { World = start.World with { Missions = [start.World.Missions[0] with { Interrupted = interrupted }] } };
        var campaign = Restore(content, With(start, ufo => Hunter(ufo, place) with { HuntMode = 1 }));
        // The same UFO without the hunt, at a waypoint where the craft is.
        var control = Restore(content, With(start, ufo => ufo with { Destination = WorldTargetReference.ForWaypoint(0, place) }));
        foreach (var played in new[] { campaign, control })
        {
            var events = played.Execute(new AdvanceCampaignTime(1)).Events;
            Assert.Empty(events.OfType<CampaignActionBlocked>());
            Assert.Empty(events.OfType<InterceptionStarted>());
        }
        var (after, expected) = (campaign.Capture(), control.Capture());
        Assert.Equal(expected.RandomState, after.RandomState);
        Assert.Equivalent(expected.World.Missions, after.World.Missions, strict: true);
        var ufo = Assert.Single(after.World.Ufos);
        Assert.True(ufo.TrajectoryPoint == point + 1 || ufo.Status == UfoStatus.Destroyed);
        // A destroyed UFO keeps its target, which nothing reads; one that flies on or lands has a waypoint again.
        if (ufo.Status == UfoStatus.Destroyed) ufo = ufo with { Hunting = false, Destination = expected.World.Ufos[0].Destination };
        var like = Assert.Single(expected.World.Ufos);
        // Ufo::think sets the speed of one that arrives to 0, but not a hunter's, whose next point on the ground then leaves it as it is.
        if (ufo.Status == UfoStatus.Landed)
        {
            Assert.Equal((0, start.World.Ufos[0].Speed), (like.Speed, ufo.Speed));
            Assert.NotEqual(0, Math.Abs(ufo.SpeedLongitude) + Math.Abs(ufo.SpeedLatitude));
            like = like with { Speed = ufo.Speed, SpeedRadian = ufo.SpeedRadian, SpeedLongitude = ufo.SpeedLongitude, SpeedLatitude = ufo.SpeedLatitude, Direction = ufo.Direction };
        }
        Assert.Equivalent(like, ufo with { OriginalWaypoint = null }, strict: true);
        AdvanceUnblocked(campaign, 400);
        Assert.DoesNotContain(campaign.Capture().Bases[0].Crafts, static craft => craft.RuleId == "SHIP");
    }

    [Fact]
    public void AHunterStaysWithACraftThatHasNoDamageCapacity()
    {
        // Such a craft is neither attacked nor lost in the port (ADR 0058), so the hunt has no end and the tick no event.
        var content = Content("crafts: [{type: SHIP, fuelMax: 1000, weapons: 2, damageMax: 0}]\n");
        var place = new WorldPosition(UfoStart.Longitude, UfoStart.Latitude + 0.5 * UfoStep);
        var start = With(Ship(Flying(Start(content), place, null), static state => state with { Speed = 0 }), ufo => Hunter(ufo, place) with { HuntMode = 1 });
        var campaign = Restore(content, start);
        Assert.Equal(FiveSecondEvent.None, Due(campaign));
        AdvanceUnblocked(campaign, 3);
        var ufo = Assert.Single(campaign.Capture().World.Ufos);
        Assert.Equal((true, start.World.Ufos[0].TrajectoryPoint), (ufo.Hunting, ufo.TrajectoryPoint));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHuntingUfoStaysOnTheGlobeWithoutRadarUntilItsHuntEnds(bool hunting)
    {
        var content = Content("crafts: [{type: SHIP, fuelMax: 1000, weapons: 2, radarRange: 0, sightRange: 0}]\n");
        var place = new WorldPosition(UfoStart.Longitude + 10 * UfoStep, UfoStart.Latitude);
        var start = Flying(Start(content), place, null) with { Time = new(1, 1, 1, 1999, 1, 29, 55) };
        start = With(start, ufo => (hunting ? Hunter(ufo, place) : ufo) with { Detected = true });
        var campaign = Restore(content, start);
        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
        var ufo = Assert.Single(campaign.Capture().World.Ufos);
        Assert.Equal((hunting, hunting), (ufo.Hunting, ufo.Detected));
        Assert.Empty(events.OfType<UfoContactLost>());
    }

    [Theory]
    [InlineData(0.5, 3, FiveSecondEvent.HunterAttack)]
    [InlineData(3, 0.5, FiveSecondEvent.None)]
    public void AHunterIsAtItsCraftWhereTheCraftIsNowAndNotWhereTheHunterSawIt(double live, double seen, object due)
    {
        // Crafts move after the UFOs, so a hunter's target is one step older than the craft.
        var content = Content();
        WorldPosition Off(double steps) => new(UfoStart.Longitude, UfoStart.Latitude + steps * UfoStep);
        var start = With(Flying(Start(content), Off(live), null), ufo => Hunter(ufo, Off(seen)) with { HuntMode = 1 });
        // A load aims the hunter anew, as looking for targets does, for which these ticks have no time on a slow clock.
        var campaign = Restore(content, start);
        Ufos(campaign)[0] = Ufos(campaign)[0] with { Destination = ShipAt(Off(seen)) };
        Assert.Equal((FiveSecondEvent)due, Due(campaign, CampaignTimeSpeed.OneHour));
        var events = campaign.Execute(new AdvanceCampaignTime(1) { SelectedSpeed = CampaignTimeSpeed.OneHour }).Events;
        Assert.Equal((FiveSecondEvent)due == FiveSecondEvent.HunterAttack, events.OfType<InterceptionStarted>().Any());
    }

    [Fact]
    public void AHunterThatTurnsBackIsReadAsItsNewTargetLeavesIt()
    {
        // Its craft is home, so it takes its waypoint again in the tick in which it moves, and arrives there.
        var content = Content();
        var start = With(Start(content), static ufo => Hunter(ufo, Alpha) with { OriginalWaypoint = new(0.4, 0.2 + 0.5 * UfoStep) });
        Assert.Equal(FiveSecondEvent.UfoArrival, Due(Restore(content, start)));
        Assert.Equal(FiveSecondEvent.None, Due(Restore(content, start), CampaignTimeSpeed.OneHour));
    }

    [Theory]
    [InlineData(1, FiveSecondEvent.Interception)]
    [InlineData(-1, FiveSecondEvent.None)]
    public void ACraftMeetsAnEscortWhereItsLeaderHasTakenIt(int order, object due)
    {
        // The escort is at its leader. A leader before it in the list has moved when the escort follows it, one after it has not.
        var content = Content();
        var start = Start(content);
        var leader = start.World.Ufos[0];
        var escort = leader with
        {
            UniqueId = 10,
            Id = 4,
            HunterKiller = true,
            Escort = true,
            Escorting = true,
            OriginalWaypoint = new(1.0, 0.6),
            Destination = Target(leader),
            Detected = true,
        };
        var moved = WorldGeometry.Move(UfoStart, leader.Destination!.Position, UfoStep);
        // On the leader's way, one craft's step from its next place at most, and farther from its present one.
        var ahead = new WorldPosition(moved.Longitude + 0.8 * CraftStep * Math.Cos(0.6), moved.Latitude + 0.8 * CraftStep * Math.Sin(0.6));
        Assert.True(WorldGeometry.Distance(ahead, moved) < CraftStep && WorldGeometry.Distance(ahead, UfoStart) > CraftStep);
        var campaign = Restore(content, Flying(order > 0 ? WithUfos(start, leader, escort) : WithUfos(start, escort, leader), ahead, Target(escort)));
        Assert.Equal((FiveSecondEvent)due, Due(campaign, CampaignTimeSpeed.OneHour));
        var events = campaign.Execute(new AdvanceCampaignTime(1) { SelectedSpeed = CampaignTimeSpeed.OneHour }).Events;
        Assert.Equal((FiveSecondEvent)due == FiveSecondEvent.Interception, events.OfType<InterceptionStarted>().Any());
    }

    [Fact]
    public void AnInterceptionOpensOnlyForACraftThatHasTakenOffAndIsFastEnough()
    {
        var content = Content();
        var start = Start(content);
        var near = new WorldPosition(UfoStart.Longitude, UfoStart.Latitude - 0.2 * CraftStep);
        var chase = With(start, static ufo => ufo with { Detected = true });
        chase = Flying(chase, near, Target(chase.World.Ufos[0]));
        var campaign = Restore(content, chase);
        Assert.Equal(FiveSecondEvent.Interception, Due(campaign));
        AssertInterceptionStarts(campaign, ufoAttacking: false);

        // Minimized, the fight goes on for hours, and the craft reaches its UFO in every tick.
        Assert.Empty(campaign.Execute(new MinimizeInterception(1)).Events);
        for (var tick = 0; tick < 3; tick++) AssertDirect(campaign);

        // It takes off beside its UFO, up to a minute, and does not move.
        campaign = Restore(content, Ship(chase, static state => state with { Takeoff = 1 }));
        AssertDirect(campaign);
        Assert.Equal(FiveSecondEvent.Interception, Due(campaign));

        // Slower than its UFO it follows it.
        var slow = Content("crafts: [{type: SHIP, fuelMax: 1000, speedMax: 2199}]\n");
        AssertDirect(Restore(slow, chase));

        // The UFO is read as its new target leaves it: an escort that begins takes its rule's speed.
        slow = Content("crafts: [{type: SHIP, fuelMax: 1000, speedMax: 1500, undetectable: true}]\n");
        var escort = chase.World.Ufos[0] with { Speed = 1000, HunterKiller = true, Escort = true };
        var leader = escort with { UniqueId = 10, Id = 4, HunterKiller = false, Escort = false, Longitude = 1.0 };
        Assert.Equal(FiveSecondEvent.Interception, Due(Restore(slow, WithUfos(chase, escort)))); // no leader
        AssertDirect(Restore(slow, WithUfos(chase, escort, leader)));
    }

    [Fact]
    public void ACraftThatWaitsOrEscortsArrivesInEveryTickAndIsNoEvent()
    {
        var content = Content();
        var start = With(Start(content), static ufo => ufo with
        {
            Status = UfoStatus.Landed,
            SecondsRemaining = 1000,
            Altitude = WorldAltitudes.Ground,
            Speed = 0,
            LandId = 1,
            Detected = true,
            TrajectoryId = "TRAJ_LANDING",
        });
        var over = Flying(start, UfoStart, Target(start.World.Ufos[0]));
        var campaign = Restore(content, over);
        for (var tick = 0; tick < 3; tick++) AssertDirect(campaign);

        var owner = start.Bases[0];
        var leader = Flying(start, new(0.8, 0.3), null).Bases[0].Crafts[0];
        var escort = leader with { Id = 2, Logistics = leader.Logistics! with { Destination = ShipAt(new(0.8, 0.3)) } };
        campaign = Restore(content, start with { Bases = [owner with { Crafts = [leader, escort] }] });
        for (var tick = 0; tick < 3; tick++) AssertDirect(campaign);

        // An escort arrives at its leader on the ground in every tick too.
        var above = start.World.Ufos[0];
        campaign = Restore(content, WithUfos(start, above, above with
        {
            UniqueId = 10,
            Id = 4,
            Status = UfoStatus.Flying,
            SecondsRemaining = 0,
            Altitude = WorldAltitudes.High,
            LandId = 0,
            Speed = 2200,
            HunterKiller = true,
            Escort = true,
            Escorting = true,
            OriginalWaypoint = new(1.0, 0.6),
            Destination = Target(above),
        }));
        for (var tick = 0; tick < 3; tick++) AssertDirect(campaign);

        // A waypoint is reached once; the arrival needs nothing that the test has not read.
        campaign = Restore(content, Flying(start with { World = start.World with { Waypoints = [new WaypointSnapshot(1, 0.8, 0.3)] } },
            new(0.8, 0.3), WorldTargetReference.ForWaypoint(1, new(0.8, 0.3))));
        Assert.Single(AssertDirect(campaign).OfType<CraftArrivedAtWaypoint>());
    }

    [Fact]
    public void ACraftIsAskedForItsLossAndItsNumbers()
    {
        var content = Content("""
            crafts: [{type: SHIP, fuelMax: 1000, weapons: 2}]
            craftWeapons:
              - {type: SHIELDS, launcher: SUPPLY, ammoMax: 0, stats: {shieldCapacity: 2147483647}}
              - {type: ENGINES, launcher: SUPPLY, ammoMax: 0, stats: {speedMax: 2147483647}}
              - {type: DRAIN, launcher: SUPPLY, ammoMax: 0, stats: {shieldCapacity: -50}}
            """);
        var docked = Start(content);
        var flying = Flying(docked, new(0.8, 0.3), null);
        AssertDirect(Restore(content, flying));
        Assert.Equal(FiveSecondEvent.CraftLoss, Due(Restore(content, Ship(docked, static state => state with { Damage = 100, Status = "STR_REPAIRS" }))));
        Assert.Equal(FiveSecondEvent.CraftNumbers, Due(Restore(content, Ship(docked, static state => state with { Weapons = [new("SHIELDS", 0), new("SHIELDS", 0)] }))));
        // A shield capacity below 0 lasts as long as the weapon, and there is nothing to recharge.
        foreach (var drained in new[] { docked, flying })
            AssertDirect(Restore(content, Ship(drained, static state => state with { Weapons = [new("DRAIN", 0), null] })));
        Func<CraftLogisticsState, CraftLogisticsState>[] inFlight =
        [
            static state => state with { Weapons = [new("ENGINES", 0), null] },
            static state => state with { Fuel = -1 },
            static state => state with { Takeoff = -1 },
        ];
        // The first step puts it on the globe.
        AssertDirect(Restore(content, Ship(flying, static state => state with { Longitude = 7, Destination = Home })));
        foreach (var change in inFlight)
        {
            // A load refuses some of them, so the live state is changed. In the hangar none of them is read in these ticks.
            // One that is not out flies if a save gives it a destination.
            foreach (var (snapshot, due) in new[] { (flying, FiveSecondEvent.CraftNumbers), (docked, FiveSecondEvent.None),
                (Ship(docked, static state => state with { Destination = Home }), FiveSecondEvent.CraftNumbers) })
            {
                var campaign = Restore(content, snapshot);
                var crafts = campaign.BaseStates[0].Crafts;
                crafts[0] = crafts[0] with { Logistics = change(crafts[0].Logistics) };
                Assert.Equal(due, campaign.DueFiveSecondEvent(CampaignTimeSpeed.FiveSeconds));
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AComingHomeIsAnEventOnlyWithAHunterThatHasNoWaypointToGoBackTo(bool targetGone)
    {
        // A craft whose UFO is lost to it turns back to its base first: one that has just taken off is there at once, without a step.
        var content = Content();
        var start = Start(content);
        // The projection refuses one that flies. One in a battle, whose hunt a save may still name, is not projected.
        var follower = Hunter(start.World.Ufos[0], Alpha) with { Status = UfoStatus.IgnoreMe, OriginalWaypoint = null };
        var lost = start.World.Ufos[0] with { UniqueId = 10, Id = 4, Status = UfoStatus.IgnoreMe, Detected = true };
        CampaignSnapshot At(WorldPosition from, UfoSnapshot ufo) =>
            Ship(Flying(WithUfos(start, ufo, lost), from, targetGone ? Target(lost) : Home), state => state with { Takeoff = targetGone ? 5 : 0 });

        var campaign = Restore(content, At(Alpha, follower));
        Assert.Equal(FiveSecondEvent.HuntedCraftReturn, Due(campaign));
        Assert.Equal(FiveSecondEvent.None, Due(Restore(content, At(Alpha, follower with { OriginalWaypoint = new(1.0, 0.6) }))));
        // A waypoint off the globe is none.
        campaign = Restore(content, At(Alpha, follower));
        var ufos = Ufos(campaign);
        ufos[0] = ufos[0] with { OriginalWaypoint = new(7, 0.6) };
        Assert.Equal(FiveSecondEvent.HuntedCraftReturn, campaign.DueFiveSecondEvent(CampaignTimeSpeed.FiveSeconds));

        // It comes home by a step; the one that turns back takes the full speed of its rule for it.
        CampaignSnapshot Near(double steps) => Ship(At(new(Alpha.Longitude, Alpha.Latitude - steps * CraftStep), follower), state =>
            state with { Takeoff = 0, Speed = targetGone ? 1000 : 6000 });
        var fast = Content("crafts: [{type: SHIP, fuelMax: 1000, speedMax: 6000}]\n");
        Assert.Equal(FiveSecondEvent.HuntedCraftReturn, Due(Restore(fast, Near(0.9))));
        Assert.Equal(FiveSecondEvent.None, Due(Restore(fast, Near(1.1))));
        // Far from home it is a state that lasts for the whole flight.
        Assert.Equal(FiveSecondEvent.None, Due(Restore(content, At(new(0.8, 0.3), follower))));
        Assert.Equal(FiveSecondEvent.None, Due(Restore(content, At(Alpha, follower with { Hunting = false }))));

        campaign = Restore(content, At(Alpha, start.World.Ufos[0]));
        AssertDirect(campaign);
        Assert.Equal("STR_READY", campaign.Capture().Bases[0].Crafts[0].Logistics!.Status);
    }

    [Fact]
    public void ALostCampaignMovesNothing()
    {
        var content = Content();
        var arriving = With(Start(content), static ufo => ufo with { Destination = WorldTargetReference.ForWaypoint(0, UfoStart) });
        Assert.Equal(FiveSecondEvent.UfoArrival, Due(Restore(content, arriving)));
        Assert.Equal(FiveSecondEvent.None, Due(Restore(content, arriving with { Ending = 2 })));
        Assert.Equal(FiveSecondEvent.UfoArrival, Due(Restore(content, arriving with { Ending = 1 }))); // a won one goes on
        var baseless = Restore(content, arriving);
        baseless.RemoveBase(baseless.BaseStates[0]);
        AssertDirect(baseless);
        Assert.Equal(2, baseless.Capture().Ending);
    }

    [Fact]
    public void ATickWithAnEventRunsOnAShadowAndOneWithoutOnTheCampaign()
    {
        var content = Content();
        Dictionary<FiveSecondEvent, int> counted = [];
        CampaignState.FiveSecondEvents = counted;
        try
        {
            var arriving = With(Start(content), static ufo => ufo with { Destination = WorldTargetReference.ForWaypoint(0, UfoStart) });
            var (campaign, control) = (Restore(content, arriving), Restore(content, arriving));
            var promoted = CampaignState.PromotedTicks;
            var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
            Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
            Assert.Equal(Described(Direct(() => control.Execute(new AdvanceCampaignTime(1)).Events)), Described(events));
            AssertSameState(control.Capture(), campaign.Capture());
            // Asked again for each tick, on the state that the last one left.
            AdvanceUnblocked(campaign, 3);
            Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
            Assert.Equal([(FiveSecondEvent.None, 3), (FiveSecondEvent.UfoArrival, 1)], counted.OrderBy(static pair => pair.Key).Select(static pair => (pair.Key, pair.Value)));
            // A longer tick asks nothing, and what holds the clock comes first: here the report of the month.
            var month = Restore(content, arriving with { Time = new(1, 31, 1, 1999, 23, 59, 55) });
            AdvanceUnblocked(month, 1);
            AssertTimeRefused(month, CampaignState.MonthlyReportOpen);
            Assert.Equal(4, counted.Values.Sum());
        }
        finally { CampaignState.FiveSecondEvents = null; }
    }

    [Fact]
    public void AskingAllocatesNothingInAPlainTick()
    {
        var content = Content();
        var campaign = Restore(content, Flying(With(Start(content), static ufo => ufo with { Detected = true }), new(0.8, 0.3),
            Target(Start(content).World.Ufos[0])));
        for (var pass = 0; pass < 100; pass++) campaign.DueFiveSecondEvent(CampaignTimeSpeed.FiveSeconds);
        // The least of several, as the runtime may compile a method anew beside one of them.
        var bytes = Enumerable.Range(0, 5).Min(_ =>
            AllocatedBytes(() => { for (var pass = 0; pass < 1000; pass++) campaign.DueFiveSecondEvent(CampaignTimeSpeed.FiveSeconds); }));
        Assert.Equal(0, bytes);
    }
}
