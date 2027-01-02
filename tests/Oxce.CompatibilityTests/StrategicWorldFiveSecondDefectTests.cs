using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S4 (ADR 0058, "Why a direct five-second tick needs no proof"): what a five-second tick on the campaign itself could
/// fail at, or get wrong, though no check refused it. The windows of a removed craft are in <see cref="StrategicRemovedCraftInterceptionTests"/>.
/// </summary>
public sealed class StrategicWorldFiveSecondDefectTests
{
    private static readonly WorldTargetReference Base = new(WorldTargetKind.Base, WorldTargetReference.BaseType, 0, 0.2, 0.1);

    private static CampaignWorld World(CampaignState campaign) => (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;

    private static CraftLogisticsState Ship(CampaignState campaign, int id = 1) =>
        campaign.Capture().Bases[0].Crafts.Single(craft => craft.RuleId == "SHIP" && craft.Id == id).Logistics!;

    [Theory]
    [InlineData(int.MaxValue, "STR_REFUELLING")]
    [InlineData(int.MinValue, "STR_READY")] // the sum is far below the fuel
    public void ACraftWhoseFuelCapacityPassesThirtyTwoBitsComesHome(int bonus, string status)
    {
        // Craft::checkup only compares the fuel with the capacity (Craft.cpp:1170).
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], $$$"""
            crafts:
              - {type: SHIP, weapons: 2, fuelMax: {{{(bonus > 0 ? 100 : -100)}}}}
            craftWeapons:
              - {type: TANK, launcher: SUPPLY, ammoMax: 0, stats: {fuelMax: {{{bonus}}}}}
            """);
        var snapshot = CreateSnapshot(content, "Far too much fuel").WithCraft("SHIP", static craft => craft with
        {
            Logistics = craft.Logistics! with
            {
                Status = "STR_OUT",
                Fuel = 90,
                Speed = 6000,
                Longitude = 0.205,
                Latitude = 0.1,
                Weapons = [new CraftWeaponSnapshot("TANK", 0), null],
                Destination = Base,
            },
        });
        var campaign = CampaignState.Restore(snapshot with { Time = new(1, 1, 1, 1999, 1, 0, 5) }, content, new SplitMix64RandomSource(3));
        for (var tick = 0; tick < 5; tick++) AdvanceOne(campaign);
        Assert.Equal((status, 90, null), (Ship(campaign).Status, Ship(campaign).Fuel, Ship(campaign).Destination));
        Assert.Null(campaign.QueryFault());
    }

    [Fact]
    public void AUfoAndACraftFlyPastAPoleWhereOneStepJumpsOverTheCoordinateLimit()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var to = new WorldPosition(3.5, 1.5);
        var ufoStart = BesideThePole(to, 2200);
        var craftStart = BesideThePole(to, 6000);
        var campaign = CreateUfoTransitCampaign(content, new(1, 1, 1, 1999, 1, 0, 5), "UFO_SCOUT", 2200);
        var snapshot = campaign.Capture().WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with
            {
                Status = "STR_OUT",
                Fuel = 100,
                Speed = 6000,
                Longitude = craftStart.Longitude,
                Latitude = craftStart.Latitude,
                Destination = WorldTargetReference.ForWaypoint(1, to),
            },
        });
        snapshot = snapshot with
        {
            World = snapshot.World with
            {
                Waypoints = [new WaypointSnapshot(1, to.Longitude, to.Latitude)],
                Ufos = [snapshot.World.Ufos[0] with { Longitude = ufoStart.Longitude, Latitude = ufoStart.Latitude, Destination = WorldTargetReference.ForWaypoint(0, to) }],
            },
        };
        campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(3));
        AdvanceOne(campaign);
        // WorldGeometryTests compares these steps with the reference's formulas.
        Assert.Equal(WorldGeometry.Move(ufoStart, to, WorldGeometry.RadianSpeed(2200)), campaign.Capture().World.Ufos[0].Position);
        Assert.Equal(WorldGeometry.Move(craftStart, to, WorldGeometry.RadianSpeed(6000)), new(Ship(campaign).Longitude, Ship(campaign).Latitude));
        AdvanceOne(campaign);

        // A place from which the next step passes 4e-10 radians from the pole.
        static WorldPosition BesideThePole(WorldPosition to, int speed)
        {
            var step = WorldGeometry.RadianSpeed(speed);
            var latitude = Math.PI / 2 - step;
            for (var pass = 0; pass < 50; pass++)
                latitude = Math.PI / 2 - 4e-10 - WorldGeometry.SpeedVector(new(1.0, latitude), to, step).Latitude;
            Assert.True(Math.Abs(WorldGeometry.SpeedVector(new(1.0, latitude), to, step).Longitude) > WorldPosition.CoordinateLimit);
            return new(1.0, latitude);
        }
    }

    [Fact]
    public void ACraftThatFollowsADockedOneSavedFarOffTheGlobesRangeStandsAtItsFoldedPlaceAndDoesNotArrive()
    {
        // Target::load takes the numbers of a craft as they are, and MovingTarget::reachedDestination compares them so.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        const double far = 2_000_000;
        var place = new WorldPosition(far % (2 * Math.PI), 0.3);
        var snapshot = CreateSnapshot(content, "Far away");
        var owner = snapshot.Bases[0];
        var ship = owner.Crafts.Single(static craft => craft.RuleId == "SHIP");
        var docked = ship with { Id = 2, Logistics = ship.Logistics! with { Status = "STR_READY", Longitude = far, Latitude = 0.3, Destination = null } };
        var follower = ship with
        {
            Logistics = ship.Logistics! with
            {
                Status = "STR_OUT",
                Fuel = 100,
                Speed = 6000,
                Longitude = place.Longitude - 0.003,
                Latitude = 0.3,
                Destination = new(WorldTargetKind.Craft, "SHIP", 2, far, 0.3),
            },
        };
        var campaign = CampaignState.Restore(snapshot with
        {
            Time = new(1, 1, 1, 1999, 1, 0, 5),
            Bases = [owner with { Soldiers = [], Crafts = [follower, docked] }],
        }, content, new SplitMix64RandomSource(3));
        for (var tick = 0; tick < 4; tick++) AdvanceOne(campaign);
        var state = Ship(campaign);
        Assert.Equal((place.Longitude, place.Latitude), (state.Longitude, state.Latitude));
        // One that arrived at a docked craft would head for its base.
        Assert.Equal((WorldTargetKind.Craft, 2), (state.Destination!.Kind, state.Destination.Id));
    }

    [Fact]
    public void AHuntersAttackLeavesTheUfosAndCraftsOfTheOtherWindowsAsTheTicksLeftThem()
    {
        // GeoscapeState.cpp:989: the attack ends the other interceptions and sets nothing of their crafts but the order.
        var (content, created, _) = StrategicInterceptionTests.Create(shipRules: "    shieldCapacity: 1000\n    shieldRechargeInGeoscape: 125\n");
        var campaign = CampaignState.Restore(ThreeFights(created.Capture()), content, new SplitMix64RandomSource(7));
        var world = World(campaign);
        foreach (var (craft, ufo) in new[] { (1, 9), (2, 10) })
        {
            var index = campaign.BaseStates[0].Crafts.FindIndex(candidate => candidate.Id == craft && candidate.Logistics.Status == "STR_OUT");
            Assert.Empty(campaign.Execute(new MinimizeInterception(world.StartInterception(campaign.BaseStates[0], index, ufo, ufoIsAttacking: false))).Events);
        }
        Assert.Equal((1, 2), (Ship(campaign).InterceptionOrder, Ship(campaign, 2).InterceptionOrder));
        var opened = campaign.Capture();

        var ticks = 0;
        CampaignSnapshot before;
        IReadOnlyList<ICampaignEvent> events;
        do
        {
            before = campaign.Capture();
            events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
            Assert.InRange(++ticks, 1, 10);
        }
        while (!events.OfType<InterceptionStarted>().Any());
        Assert.True(Assert.Single(events.OfType<InterceptionStarted>()).UfoAttacking);
        Assert.Equal(3, Assert.Single(world.QueryInterceptions()).CraftId);

        // The ticks since the windows opened changed what the windows had seen: the first UFO took its next waypoint.
        Assert.NotEqual((opened.World.Ufos[0].Speed, opened.World.Ufos[0].Altitude), (before.World.Ufos[0].Speed, before.World.Ufos[0].Altitude));
        Assert.All([0, 1], index => Assert.NotEqual(opened.World.Ufos[index].Shield, before.World.Ufos[index].Shield));
        Assert.NotEqual(Ship(CampaignState.Restore(opened, content, new SplitMix64RandomSource(7))).Shield, Ship(campaign).Shield);

        // A reload drops the windows, so the same tick of a reloaded campaign has nothing to write back.
        var control = CampaignState.Restore(before, content, new SplitMix64RandomSource(7));
        Assert.Single(control.Execute(new AdvanceCampaignTime(1)).Events.OfType<InterceptionStarted>());
        var expected = control.Capture();
        AssertSameState(expected with
        {
            Bases = [expected.Bases[0] with
            {
                Crafts = [.. expected.Bases[0].Crafts.Select(static craft => craft.Id == 3 ? craft :
                    craft with { Logistics = craft.Logistics! with { InterceptionOrder = 0 } })],
            }],
        }, campaign.Capture());
    }

    /// <summary>Two crafts at their UFOs, of which the first is a few steps from its waypoint, and a hunter a few steps more from a third craft.</summary>
    private static CampaignSnapshot ThreeFights(CampaignSnapshot snapshot)
    {
        var owner = snapshot.Bases[0];
        var ship = owner.Crafts.Single(static craft => craft.RuleId == "SHIP");
        var step = WorldGeometry.RadianSpeed(1000);
        var ufo = snapshot.World.Ufos[0] with { RuleId = "UFO_SHIELD_TEST", Shield = 0, Destination = WorldTargetReference.ForWaypoint(0, new(0.4 + 1.5 * step, 0.2)) };
        var second = ufo with { UniqueId = 10, Id = 4, Longitude = 0.6, Destination = WorldTargetReference.ForWaypoint(0, new(2.0, 0.2)) };
        var hunter = second with
        {
            UniqueId = 11,
            Id = 5,
            Longitude = 1.2 + 3.5 * step,
            Hunting = true,
            OriginalWaypoint = new(1.0, 0.6),
            Destination = new(WorldTargetKind.Craft, "SHIP", 3, 1.2, 0.2),
        };
        return snapshot with
        {
            World = snapshot.World with { Missions = [snapshot.World.Missions[0] with { LiveUfos = 3 }], Ufos = [ufo, second, hunter] },
            Bases = [owner with
            {
                Soldiers = [],
                Crafts =
                [
                    ship with { Logistics = ship.Logistics! with { InterceptionOrder = 1 } },
                    ship with { Id = 2, Logistics = ship.Logistics! with { InterceptionOrder = 2, Longitude = 0.6, Destination = ship.Logistics.Destination! with { Id = 4, UniqueId = 10, Longitude = 0.6 } } },
                    ship with { Id = 3, Logistics = ship.Logistics! with { Longitude = 1.2, Speed = 0, Destination = null } },
                ],
            }],
        };
    }
}
