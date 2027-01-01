using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S10 (ADR 0058): what only the forecasts of hunting, crafts and fuel looked at is checked where a craft does it, and
/// a value that the tick does not use refuses nothing.
/// </summary>
public sealed class StrategicWorldCraftCheckTests
{
    private const string HuntState = "UFO hunting or escort state requires a valid original waypoint.";
    private const string Speed = "Craft speed exceeds the supported range.";
    private const string Shield = "Craft geoscape shield stats exceed the supported range.";
    private const string WaypointIds = "Waypoint IDs are exhausted or collide with a saved waypoint.";

    private static readonly CampaignTime Start = new(1, 1, 1, 1999, 1, 0, 5);
    private static readonly WorldPosition Away = new(0.8, 0.3);

    private static RuntimeContent Content(string more = "") => StrategicReadinessTestContent.Load(["strategic-world.rul"], """
        craftWeapons:
          - {type: ENGINES, launcher: SUPPLY, ammoMax: 0, stats: {speedMax: 2147483647}}
          - {type: SHIELDS, launcher: SUPPLY, ammoMax: 0, stats: {shieldCapacity: 2147483647}}

        """ + more, finalRules: "crafts: [{type: SHIP, fuelMax: 1000, speedMax: 2000, refuelRate: 40, autoPatrol: true, score: 50}]\n");

    private static CampaignState Restore(RuntimeContent content, CampaignSnapshot snapshot) =>
        CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(81));

    /// <summary>The ship alone in the base, without weapons, with one soldier aboard, and no UFO but those given.</summary>
    private static CampaignSnapshot World(RuntimeContent content, CampaignTime time, Func<CraftLogisticsState, CraftLogisticsState>? ship = null, params UfoSnapshot[] ufos)
    {
        var snapshot = CreateUfoTransitCampaign(content, time).Capture();
        var owner = snapshot.Bases[0];
        snapshot = snapshot with
        {
            Bases = [owner with { Crafts = [owner.Crafts.Single(static craft => craft.RuleId == "SHIP")], Transfers = [], Productions = [], Research = [],
                Soldiers = [owner.Soldiers[0] with { Personal = owner.Soldiers[0].Personal! with { CraftType = "SHIP", CraftId = 1 } }] }],
            World = snapshot.World with { Missions = [snapshot.World.Missions[0] with { LiveUfos = ufos.Length }], Ufos = ufos },
        };
        return snapshot.WithCraft("SHIP", craft => craft with
        {
            Logistics = (ship ?? (static state => state))(craft.Logistics! with
            {
                Status = "STR_READY",
                Damage = 0,
                Fuel = 500,
                Takeoff = 0,
                Weapons = [null, null],
                Items = new Dictionary<string, int>(),
                Vehicles = [],
                IsAutoPatrolling = false,
                Destination = null,
            }),
        });
    }

    private static CraftLogisticsState Fly(CraftLogisticsState state) => state with { Status = "STR_OUT", Speed = 1000, Longitude = Away.Longitude, Latitude = Away.Latitude };

    private static CampaignSnapshot WithShips(CampaignSnapshot snapshot, Func<CraftSnapshot, CraftSnapshot> second)
    {
        var owner = snapshot.Bases[0];
        return snapshot with { Bases = [owner with { Crafts = [owner.Crafts[0], second(owner.Crafts[0] with { Id = 2 })] }] };
    }

    private static WorldTargetReference ToShip(int id) => new(WorldTargetKind.Craft, "SHIP", id, Away.Longitude, Away.Latitude);

    /// <summary>A UFO in a battle that has ship 1 as its target: nothing projects it, and a save may hold it.</summary>
    private static UfoSnapshot Follower(RuntimeContent content, bool waypoint) => CreateUfoTransitCampaign(content, Start).Capture().World.Ufos[0] with
    {
        Status = UfoStatus.IgnoreMe,
        HunterKiller = true,
        Hunting = true,
        OriginalWaypoint = waypoint ? new(1.0, 0.6) : null,
        Destination = ToShip(1),
    };

    [Fact]
    public void ACraftThatIsOutIsAskedItsNumbersWhereItFliesAndOneInTheHangarIsNot()
    {
        var content = Content();
        foreach (var weapon in new[] { "ENGINES", "SHIELDS" })
        {
            CraftLogisticsState Arm(CraftLogisticsState state) => state with { Weapons = [new(weapon, 0), new(weapon, 0)], IsAutoPatrolling = true };
            AssertTimeRefused(Restore(content, World(content, Start, state => Arm(Fly(state)))), weapon == "ENGINES" ? Speed : Shield);
            var docked = Restore(content, World(content, Start, Arm));
            // A shield is recharged in the hangar too.
            if (weapon == "SHIELDS") AssertTimeRefused(docked, Shield);
            else AdvanceUnblocked(docked, 1);
        }
    }

    [Fact]
    public void ACraftThatEscortsItselfStaysWhereItIsAndBurnsItsFuel()
    {
        // Craft::think flies to its own place; the port refused it before S10.
        var content = Content();
        var campaign = Restore(content, World(content, new(1, 1, 1, 1999, 1, 9, 50), static state => Fly(state) with { Destination = ToShip(1) }));
        AdvanceUnblocked(campaign, 1);
        var state = campaign.Capture().Bases[0].Crafts[0].Logistics!;
        Assert.Equal((Away, 500), (new(state.Longitude, state.Latitude), state.Fuel));
        AdvanceUnblocked(campaign, 1);
        state = campaign.Capture().Bases[0].Crafts[0].Logistics!;
        Assert.Equal((Away, WorldTargetKind.Craft), (new(state.Longitude, state.Latitude), state.Destination!.Kind));
        // Its own speed is its leader's (Craft::getFuelConsumption with an escort speed).
        Assert.Equal(500 - WorldFlight.FuelConsumption(false, 2000, 1000, 1000), state.Fuel);
    }

    [Theory]
    [InlineData(7, 0.1)]
    [InlineData(0.3, 2)]
    public void APatrolPointOffTheGlobeIsPutOnItWhereTheCraftIsLaunchedAgain(double longitude, double latitude)
    {
        var content = Content();
        CraftLogisticsState Patrol(CraftLogisticsState state) => state with { IsAutoPatrolling = true, AutoPatrolLongitude = longitude, AutoPatrolLatitude = latitude };
        // In flight and in the hangar nothing reads it.
        AdvanceUnblocked(Restore(content, World(content, Start, state => Patrol(Fly(state)))), 1);
        AdvanceUnblocked(Restore(content, World(content, Start, Patrol)), 1);
        var campaign = Restore(content, World(content, new(1, 1, 1, 1999, 1, 29, 55), state => Patrol(state) with { Status = "STR_REFUELLING", Fuel = 990 }));
        AdvanceUnblocked(campaign, 1);
        var after = campaign.Capture();
        var waypoint = Assert.Single(after.World.Waypoints).Position;
        // Waypoint::setLongitude and setLatitude.
        Assert.Equal(WorldPosition.Fold(longitude, latitude), waypoint);
        Assert.True(waypoint.IsNormalized);
        Assert.Equal(("STR_OUT", waypoint), (after.Bases[0].Crafts[0].Logistics!.Status, after.Bases[0].Crafts[0].Logistics!.Destination!.Position));
        Reload(content, campaign, 81, "off-globe-patrol.sav");
    }

    [Theory]
    [InlineData("speed", Speed)]
    [InlineData("waypoint", WaypointIds)]
    public void ALaunchAsksTheCraftsSpeedAndTheWaypointsNumberAndNoOtherCraftDoes(string condition, string reason)
    {
        var content = Content();
        CampaignSnapshot At(string status, int fuel)
        {
            var snapshot = World(content, new(1, 1, 1, 1999, 1, 29, 55), state => state with
            {
                Status = status,
                Fuel = fuel,
                IsAutoPatrolling = true,
                AutoPatrolLongitude = 0.3,
                AutoPatrolLatitude = 0.1,
                Weapons = condition == "speed" ? [new("ENGINES", 0), null] : [null, null],
            });
            return condition == "waypoint" ? snapshot.WithNextId(WorldTargetReference.WaypointType, int.MaxValue) : snapshot;
        }
        AssertTimeRefused(Restore(content, At("STR_REFUELLING", 990)), reason);
        // One that is not full yet could be launched by no draw of this tick; the forecast reserved a number for it.
        AdvanceUnblocked(Restore(content, At("STR_REFUELLING", 100)), 1);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void OnlyACraftThatComesHomeNeedsTheWaypointOfEveryUfoThatFollowsIt(bool waypoint, bool home)
    {
        var content = Content();
        var campaign = Restore(content, World(content, Start, state => Fly(state) with
        {
            Longitude = home ? 0.2 : Away.Longitude,
            Latitude = home ? 0.1 : Away.Latitude,
            Destination = new(WorldTargetKind.Base, WorldTargetReference.BaseType, 0, 0.2, 0.1),
        }, Follower(content, waypoint)));
        if (home && !waypoint)
        {
            AssertTimeRefused(campaign, HuntState);
            return;
        }
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(!home, campaign.Capture().World.Ufos[0].Hunting);
    }

    private static CraftLogisticsState Destroy(CraftLogisticsState state) => Fly(state) with { Damage = 10_000 };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADestroyedCraftNeedsTheWaypointOfEveryUfoThatFollowsIt(bool waypoint)
    {
        var content = Content();
        var campaign = Restore(content, World(content, Start, Destroy, Follower(content, waypoint)));
        if (!waypoint)
        {
            AssertTimeRefused(campaign, HuntState);
            return;
        }
        AdvanceUnblocked(campaign, 1);
        Assert.Empty(campaign.Capture().Bases[0].Crafts);
        Assert.Equal(new WorldPosition(1.0, 0.6), campaign.Capture().World.Ufos[0].Destination!.Position);
    }

    [Fact]
    public void ACraftInTheHangarThatFollowsADestroyedOneNeedsASpeedToReturnWith()
    {
        // One that is out is asked where it flies itself.
        var content = Content();
        CampaignSnapshot With(bool follows) => WithShips(World(content, Start, Destroy), craft => craft with
        {
            Logistics = craft.Logistics! with { Status = "STR_READY", Damage = 0, Weapons = [new("ENGINES", 0), null], Destination = follows ? ToShip(1) : null },
        });
        AssertTimeRefused(Restore(content, With(true)), Speed);
        AdvanceUnblocked(Restore(content, With(false)), 1);
    }

    [Theory]
    [InlineData("count")]
    [InlineData("activity")]
    public void TheLossOfACraftRefusesTheTickWhoseCountsWouldPassTheRange(string counted)
    {
        var content = Content();
        var snapshot = World(content, Start, static state => Destroy(state) with { Longitude = 0.2, Latitude = 0.1 });
        CampaignSnapshot At(int value) => counted == "count" ? snapshot with { World = snapshot.World with { CraftLostDogfight = value } } : snapshot with
        {
            Regions = [.. snapshot.Regions.Select(region => region with { ActivityXcom = [.. region.ActivityXcom.SkipLast(1), value] })],
        };
        var refused = counted == "count" ? int.MaxValue : int.MinValue;
        AssertTimeRefused(Restore(content, At(refused)), OutOfRange("the five seconds' tick"));
        AdvanceUnblocked(Restore(content, At(counted == "count" ? refused - 1 : refused + 50)), 1);
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(0, false)]
    public void ATransfersNumberIsAskedOnlyForACrewMemberWhoIsEvacuated(int chance, bool refused)
    {
        var content = Content($"crewEmergencyEvacuationSurvivalChance: {chance}\npilotsEmergencyEvacuationSurvivalChance: {chance}\n");
        var snapshot = World(content, Start, Destroy).WithNextId("oxcePortTransfer", int.MaxValue);
        Assert.Contains(snapshot.Bases[0].Soldiers, static soldier => soldier.Personal is { CraftType: "SHIP", CraftId: 1 });
        var campaign = Restore(content, snapshot);
        if (refused) AssertTimeRefused(campaign, "Transfer identity range is exhausted.");
        else AdvanceUnblocked(campaign, 1);
    }

    [Theory]
    [InlineData("hunter", HuntState)]
    [InlineData("follower", Speed)]
    [InlineData("none", null)]
    public void AProductionThatUsesACraftUpRefusesTheTickAndDoesNotStopItsProject(string follows, string? reason)
    {
        // The project's next unit takes the ship. Its refusal is no shortage, for which the project would stop with a message.
        var content = Content("""
            manufacture: [{name: TAKES_SHIP, time: 1, requiredItems: {SHIP: 1}, producedItems: {SUPPLY: 1}}]
            facilities: [{type: TAKES_WORKSHOP, mapName: LOGISTICS, workshops: 1}]

            """);
        var hunter = Follower(content, waypoint: false) with { Status = UfoStatus.Landed, Altitude = WorldAltitudes.Ground, SecondsRemaining = 1000, LandId = 1 };
        var snapshot = World(content, new(1, 1, 1, 1999, 1, 59, 55), null, follows == "hunter" ? [hunter] : []);
        if (follows == "follower") snapshot = WithShips(snapshot, static craft => craft with { Logistics = craft.Logistics! with { Status = "STR_READY", Weapons = [new("ENGINES", 0), null], Destination = ToShip(1) } });
        var owner = snapshot.Bases[0];
        snapshot = snapshot with
        {
            Bases = [owner with
            {
                Facilities = [.. owner.Facilities, new("TAKES_WORKSHOP", 1, 1, 0, 0, false, false, false)],
                Productions = [new("TAKES_SHIP", 1, 0, 2, false, false, false, new Dictionary<string, int>())],
            }],
        };
        var campaign = Restore(content, snapshot);
        if (reason is not null)
        {
            AssertTimeRefused(campaign, reason);
            return;
        }
        AdvanceUnblocked(campaign, 1);
        Assert.Empty(campaign.Capture().Bases[0].Crafts);
    }
}
