using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S18b: <c>canTransferCraftsWhileAirborne</c>. The transfer screen lists an airborne craft with the fuel to reach
/// the destination, free of charge, and moves it with its crew at once (<c>TransferItemsState.cpp:171, :554-640, :974</c>); the
/// destination screen's Transfer button does the same for one craft sent to another base (<c>ConfirmDestinationState.cpp:69, :425-493</c>).
/// </summary>
public sealed class StrategicAirborneTransferTests
{
    private const string Pilots = "crafts: [{type: SHIP, pilots: 1, soldiers: 2}]\n";

    private static readonly WorldPosition Beta = new(0.5, 0.1);

    /// <summary>Alpha holds SHIP 1 (crewed by its first soldier) and Beta is an empty copy of it, 0.3 radians east.</summary>
    private static (CampaignState Campaign, RuntimeContent Content) Build(bool option = true, string? extraRules = Pilots,
        Func<CampaignSnapshot, CampaignSnapshot>? change = null, int fuel = 100, bool crew = true, ulong seed = 31)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], extraRules, extraRulesAfterOverlays: true);
        var snapshot = CreateSnapshot(content, "Airborne").WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with { Status = "STR_READY", Fuel = fuel, Weapons = [], Items = new Dictionary<string, int>() },
        });
        var first = snapshot.Bases[0];
        first = first with
        {
            Soldiers = [.. first.Soldiers.Select((soldier, index) => soldier with
            {
                Personal = soldier.Personal! with
                {
                    CraftType = crew && index == 0 ? "SHIP" : "",
                    CraftId = crew && index == 0 ? 1 : 0,
                    Training = index == 0,
                    PsiTraining = index == 0,
                },
            })],
        };
        var second = first with
        {
            Id = 2,
            Name = "Beta",
            Longitude = Beta.Longitude,
            Latitude = Beta.Latitude,
            Crafts = [],
            Soldiers = [],
            Transfers = [],
        };
        snapshot = snapshot with
        {
            Options = snapshot.Options with { CanTransferCraftsWhileAirborne = option },
            Bases = [first, second],
        };
        if (change is not null) snapshot = change(snapshot);
        return (CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(seed)), content);
    }

    /// <summary>Stores are enforced, the craft carries a bulky item and Beta's stores are full.</summary>
    private static CampaignSnapshot FullStores(CampaignSnapshot snapshot)
    {
        var carrying = (snapshot with { Options = snapshot.Options with { StorageLimitsEnforced = true } })
            .WithCraft("SHIP", craft => craft with { Logistics = craft.Logistics! with { Items = new Dictionary<string, int> { ["BULKY"] = 1 } } });
        return carrying with
        {
            Bases = [carrying.Bases[0], carrying.Bases[1] with { Items = new Dictionary<string, int> { ["BULKY"] = 1000 } }],
        };
    }

    private static CraftSnapshot Ship(CampaignSnapshot snapshot, int baseId) =>
        snapshot.Bases.Single(owner => owner.Id == baseId).Crafts.Single(craft => craft.RuleId == "SHIP");

    private static void Launch(CampaignState campaign, double longitude = 0.3, double latitude = 0.1) => Assert.All(
        campaign.Execute(new DispatchCraftToWaypoint(0, "SHIP", 1, longitude, latitude)).Events, evt => Assert.IsNotType<CampaignActionBlocked>(evt));

    private static LogisticsQuote Quote(CampaignState campaign) => Assert.IsType<LogisticsQuoted>(Assert.Single(
        campaign.Execute(new PrepareLogisticsQuote(0, LogisticsOperation.Transfer, 2)).Events)).Quote;

    private static LogisticsRow ShipRow(LogisticsQuote quote) =>
        Assert.Single(quote.Rows, row => row.Kind == CampaignTransferKind.Craft && row.RuleId == "SHIP");

    private static IReadOnlyList<ICampaignEvent> Submit(CampaignState campaign, LogisticsQuote quote, LogisticsRow row) =>
        campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new LogisticsSelection(row.Id, 1)])).Events;

    private static int Limit(CampaignState campaign) => WorldFlight.FuelLimit(false, 6000, WorldGeometry.Distance(
        new(campaign.Capture().Bases[0].Longitude, campaign.Capture().Bases[0].Latitude), Beta));

    [Fact]
    public void TheTransferScreenListsAnAirborneCraftFreeOfChargeOnlyWithTheOption()
    {
        foreach (var option in new[] { false, true })
        {
            var (campaign, _) = Build(option);
            Launch(campaign);
            var quote = Quote(campaign);
            var row = ShipRow(quote);
            if (option)
            {
                Assert.Equal((1, 0, null), (row.MaximumQuantity, row.UnitCost, row.UnavailableReason));
                Assert.True(quote.Rows.Single(other => other.Kind == CampaignTransferKind.Craft && other.RuleId == "INTERCEPTOR").UnitCost > 0);
            }
            else
            {
                Assert.Equal((0, "Airborne craft cannot be transferred."), (row.MaximumQuantity, row.UnavailableReason));
            }
        }
        // A grounded craft is charged whatever the option says.
        var (grounded, _) = Build(true);
        Assert.True(ShipRow(Quote(grounded)).UnitCost > 0);
    }

    [Fact]
    public void AnAirborneCraftNeedsTheFuelToReachTheDestination()
    {
        var (campaign, _) = Build();
        var limit = Limit(campaign);
        Assert.InRange(limit, 1, 99);
        foreach (var (fuel, listed) in new[] { (limit - 1, false), (limit, true), (limit + 1, true) })
        {
            (campaign, _) = Build(fuel: fuel);
            Launch(campaign);
            var row = ShipRow(Quote(campaign));
            Assert.Equal(listed, row.MaximumQuantity == 1);
            Assert.Equal(listed ? null : "Not enough fuel to reach the destination base.", row.UnavailableReason);
        }
    }

    [Fact]
    public void AnAirborneCraftChangesBaseAtOnceWithItsCrewAndKeepsFlying()
    {
        var (campaign, content) = Build();
        Launch(campaign);
        var before = campaign.Capture();
        var quote = Quote(campaign);
        var events = Submit(campaign, quote, ShipRow(quote));

        Assert.Equal(new LogisticsOrderCompleted(0, LogisticsOperation.Transfer, 1), Assert.Single(events));
        var after = campaign.Capture();
        // The craft costs nothing; only getTotal's minimum of one is charged. No transfer is queued: the craft and its pilot are at Beta now.
        Assert.Equal(before.Funds[^1] - 1, after.Funds[^1]);
        Assert.Empty(after.Bases[1].Transfers);
        Assert.DoesNotContain(after.Bases[0].Crafts, craft => craft.RuleId == "SHIP");
        var moved = Ship(after, 2);
        var original = Ship(before, 0);
        // Not low on fuel and not returning: the destination is untouched, and so is the takeoff.
        Assert.Equal(original.Logistics, moved.Logistics);
        Assert.Equal("STR_OUT", moved.Logistics!.Status);
        Assert.Equal(WorldTargetKind.Waypoint, moved.Logistics.Destination!.Kind);
        var crew = Assert.Single(after.Bases[1].Soldiers);
        Assert.Equal(("SHIP", 1), (crew.Personal!.CraftType, crew.Personal.CraftId));
        // The pilot leaves training and remembers to return.
        Assert.Equal((false, false, true), (crew.Personal.Training, crew.Personal.PsiTraining, crew.Personal.ReturnToTrainingWhenHealed));
        Assert.DoesNotContain(after.Bases[0].Soldiers, soldier => soldier.Id == crew.Id);

        var reloaded = Reload(content, campaign, 31, "airborne-transfer.sav");
        AssertContinuesLike(campaign, reloaded, 24);
        Assert.Equal("STR_OUT", Ship(campaign.Capture(), 2).Logistics!.Status);
    }

    [Fact]
    public void ACraftAlreadyHeadingHomeHeadsForTheNewBase()
    {
        var (campaign, content) = Build();
        Launch(campaign);
        Assert.Empty(campaign.Execute(new RecallCraft(0, "SHIP", 1)).Events.OfType<CampaignActionBlocked>());
        Assert.Equal(0, Ship(campaign.Capture(), 0).Logistics!.Destination!.Id);
        var quote = Quote(campaign);
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(Submit(campaign, quote, ShipRow(quote))));

        var logistics = Ship(campaign.Capture(), 2).Logistics!;
        Assert.Equal((WorldTargetKind.Base, 2, false, 6000), (logistics.Destination!.Kind, logistics.Destination.Id, logistics.LowFuel, logistics.Speed));
        AssertContinuesLike(campaign, Reload(content, campaign, 31, "airborne-returning.sav"), 12);
    }

    [Fact]
    public void ACraftReturningLowOnFuelWithEnoughFuelForTheNewBaseHeadsThereWithTheFlagCleared()
    {
        var (probe, _) = Build();
        var (started, content) = Build(fuel: Limit(probe) + 50);
        Launch(started);
        Assert.Empty(started.Execute(new RecallCraft(0, "SHIP", 1)).Events.OfType<CampaignActionBlocked>());
        var snapshot = started.Capture();
        var lowFuel = snapshot with
        {
            Bases = [.. snapshot.Bases.Select(owner => owner with
            {
                Crafts = [.. owner.Crafts.Select(craft => craft with { Logistics = craft.Logistics! with { LowFuel = true } })],
            })],
        };
        var campaign = CampaignState.Restore(lowFuel, content, new SplitMix64RandomSource(31));
        var quote = Quote(campaign);
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(Submit(campaign, quote, ShipRow(quote))));

        var logistics = Ship(campaign.Capture(), 2).Logistics!;
        Assert.Equal((WorldTargetKind.Base, 2, false), (logistics.Destination!.Kind, logistics.Destination.Id, logistics.LowFuel));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void AtTheFuelLimitTheCraftIsLowOnFuelAndHeadsForTheNewBase(int excess, bool lowFuel)
    {
        var (probe, _) = Build();
        var (campaign, content) = Build(fuel: Limit(probe) + excess);
        Launch(campaign);
        var quote = Quote(campaign);
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(Submit(campaign, quote, ShipRow(quote))));

        var logistics = Ship(campaign.Capture(), 2).Logistics!;
        Assert.Equal(lowFuel, logistics.LowFuel);
        Assert.Equal(lowFuel ? WorldTargetKind.Base : WorldTargetKind.Waypoint, logistics.Destination!.Kind);
        AssertContinuesLike(campaign, Reload(content, campaign, 31, "airborne-fuel-limit.sav"), 12);
    }

    [Fact]
    public void ACraftChangingBaseStillNeedsAHangarQuartersAndStoresAtTheDestination()
    {
        foreach (var (name, expected, change) in new (string, string, Func<CampaignSnapshot, CampaignSnapshot>)[]
        {
            ("hangars", "No compatible destination hangar.", snapshot => snapshot with { Bases = [snapshot.Bases[0], snapshot.Bases[1] with { Facilities = [] }] }),
            ("quarters", "No living space for the crew.", snapshot => snapshot with { Bases = [snapshot.Bases[0], snapshot.Bases[1] with { Scientists = 1000 }] }),
            ("stores", "No storage space for craft cargo.", FullStores),
        })
        {
            var (campaign, _) = Build(change: change);
            Launch(campaign);
            var row = ShipRow(Quote(campaign));
            Assert.True(expected == row.UnavailableReason, name + ": " + row.UnavailableReason);
            Assert.Equal(0, row.MaximumQuantity);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACraftInAnInterceptionChangesBaseAndItsWindowFollowsIt(bool destinationScreen)
    {
        var (content, started, _) = StrategicInterceptionTests.Create(shipRules: "    soldiers: 1\n    pilots: 1\n", singlePilot: true);
        var snapshot = started.Capture();
        var first = snapshot.Bases[0];
        snapshot = snapshot with
        {
            Options = snapshot.Options with { CanTransferCraftsWhileAirborne = true },
            Bases = [first, first with { Id = 2, Name = "Beta", Longitude = 0.45, Latitude = 0.2, Crafts = [], Soldiers = [], Transfers = [] }],
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7));
        var world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;
        Assert.Equal(1, StrategicInterceptionTests.Start(campaign, world));
        Assert.Equal(0, Assert.Single(world.QueryInterceptions()).BaseId);

        if (destinationScreen)
        {
            Assert.IsType<CraftDestinationChanged>(Assert.Single(campaign.Execute(new TransferCraftToBase(0, "SHIP", 1, 2)).Events));
        }
        else
        {
            var quote = Quote(campaign);
            var row = ShipRow(quote);
            Assert.Equal((1, null), (row.MaximumQuantity, row.UnavailableReason));
            Assert.IsType<LogisticsOrderCompleted>(Assert.Single(Submit(campaign, quote, row)));
        }

        var after = campaign.Capture();
        Assert.Equal(1, after.Bases[1].Crafts.Count(craft => craft.RuleId == "SHIP"));
        // The window now belongs to the craft at its new base, and the next steps still find the craft and its pilot.
        Assert.Equal((1, 2, 1), (Assert.Single(world.QueryInterceptions()).Number, world.QueryInterceptions()[0].BaseId, world.QueryInterceptions()[0].CraftId));
        if (destinationScreen)
        {
            // The craft now heads for its new base, which ends the fight; the window reports the craft at that base.
            var ended = Assert.IsType<InterceptionEnded>(campaign.Execute(new AdvanceInterceptions()).Events[^1]);
            Assert.Equal((2, "SHIP", 1), (ended.BaseId, ended.CraftTypeId, ended.CraftId));
            return;
        }
        Assert.Equal([new InterceptionAction(1, InterceptionFact.Began)], campaign.Execute(new AdvanceInterceptions()).Events);
        for (var step = 0; step < 9; step++) Assert.Empty(campaign.Execute(new AdvanceInterceptions()).Events);
        Assert.Equal(2, Assert.Single(world.QueryInterceptions()).BaseId);
    }

    [Fact]
    public void FullStoresRefuseACraftOnlyWithTheStorageLimitsEnforced()
    {
        var (campaign, _) = Build(change: snapshot => FullStores(snapshot) with { Options = snapshot.Options with { StorageLimitsEnforced = false } });
        Launch(campaign);
        Assert.Equal((1, null), (ShipRow(Quote(campaign)).MaximumQuantity, ShipRow(Quote(campaign)).UnavailableReason));
        Assert.IsType<CraftDestinationChanged>(Assert.Single(campaign.Execute(new TransferCraftToBase(0, "SHIP", 1, 2)).Events));
    }

    // TransferItemsState::increaseByValue skips the quarters check of a crewless craft and the stores check of a craft that
    // stores nothing; ConfirmDestinationState::btnTransferClick has neither guard.
    [Fact]
    public void TheTransferScreenSkipsTheQuartersCheckOfACrewlessCraftButTheDestinationScreenDoesNot()
    {
        var (campaign, _) = Build(extraRules: null, crew: false, change: s => s with { Bases = [s.Bases[0], s.Bases[1] with { Scientists = 1000 }] });
        var row = ShipRow(Quote(campaign));
        Assert.Equal((1, null), (row.MaximumQuantity, row.UnavailableReason));
        Assert.Equal("No living space for the crew.", Assert.IsType<CampaignActionBlocked>(Assert.Single(
            campaign.Execute(new TransferCraftToBase(0, "SHIP", 1, 2)).Events)).Reason);
    }

    [Fact]
    public void ACraftThatCarriesNoUnitsCountsNoCrewEvenWithSoldiersAssignedToIt()
    {
        // Branch audit B-L2: Craft::getNumTotalSoldiers is 0 for a craft rule whose maximum unit limit is 0, whatever the soldiers'
        // assignment says, so the transfer screen skips the quarters check of such a craft as of a crewless one.
        var (campaign, _) = Build(extraRules: "crafts: [{type: SHIP, soldiers: 0, maxUnitsLimit: 0}]\n",
            change: s => s with { Bases = [s.Bases[0], s.Bases[1] with { Scientists = 1000 }] });
        Assert.Contains(campaign.Capture().Bases[0].Soldiers, soldier => soldier.Personal!.CraftType == "SHIP");
        var row = ShipRow(Quote(campaign));
        Assert.Equal((1, null), (row.MaximumQuantity, row.UnavailableReason));
    }

    [Fact]
    public void TheTransferScreenSkipsTheStoresCheckOfAnEmptyCraftButTheDestinationScreenDoesNot()
    {
        var (campaign, _) = Build(change: snapshot => FullStores(snapshot)
            .WithCraft("SHIP", craft => craft with { Logistics = craft.Logistics! with { Items = new Dictionary<string, int>() } }));
        var row = ShipRow(Quote(campaign));
        Assert.Equal((1, null), (row.MaximumQuantity, row.UnavailableReason));
        Assert.Equal("No storage space for craft cargo.", Assert.IsType<CampaignActionBlocked>(Assert.Single(
            campaign.Execute(new TransferCraftToBase(0, "SHIP", 1, 2)).Events)).Reason);
    }

    [Fact]
    public void ACraftWithNoPositiveMaximumSpeedHasAnUndefinedFuelLimit()
    {
        var (campaign, _) = Build(extraRules: "crafts: [{type: SHIP, pilots: 1, soldiers: 2, speedMax: 0}]",
            change: snapshot => snapshot.WithCraft("SHIP", craft => craft with { Logistics = craft.Logistics! with { Status = "STR_OUT" } }));
        var row = ShipRow(Quote(campaign));
        Assert.Equal((0, "Craft fuel limit is undefined without a positive maximum speed."), (row.MaximumQuantity, row.UnavailableReason));
        var before = campaign.Capture();
        Assert.Equal("Craft fuel limit is undefined without a positive maximum speed.", Assert.IsType<CampaignActionBlocked>(Assert.Single(
            campaign.Execute(new TransferCraftToBase(0, "SHIP", 1, 2)).Events)).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void AQueuedLandingConfirmationFollowsACraftThatChangesBase()
    {
        var (content, created) = StrategicLandingTests.Create();
        var snapshot = created.Capture();
        var first = snapshot.Bases[0];
        snapshot = snapshot with
        {
            Options = snapshot.Options with { CanTransferCraftsWhileAirborne = true },
            Bases = [first, first with { Id = 2, Name = "Beta", Longitude = 0.45, Latitude = 0.2, Crafts = [], Soldiers = [], Transfers = [] }],
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        var landings = campaign.GetQuery<ICampaignLandingQuery>()!;
        AssertLandingRequested(campaign);
        Assert.Equal(0, Assert.Single(landings.QueryLandingConfirmations()).BaseId);

        var quote = Quote(campaign);
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(Submit(campaign, quote, ShipRow(quote))));
        // The confirmation is still the craft's, now at Beta; it was not closed as stale.
        var kept = Assert.Single(landings.QueryLandingConfirmations());
        Assert.Equal((2, "SHIP", 1), (kept.BaseId, kept.CraftTypeId, kept.CraftId));
    }

    [Fact]
    public void TheDestinationScreensTransferSendsAGroundedCraftWithItsCrewToAnotherBase()
    {
        var (campaign, content) = Build();
        var before = campaign.Capture();
        var change = Assert.IsType<CraftDestinationChanged>(Assert.Single(campaign.Execute(new TransferCraftToBase(0, "SHIP", 1, 2)).Events));

        Assert.Equal((2, WorldTargetKind.Base, 2), (change.BaseId, change.Destination!.Kind, change.Destination.Id));
        var after = campaign.Capture();
        Assert.DoesNotContain(after.Bases[0].Crafts, craft => craft.RuleId == "SHIP");
        var logistics = Ship(after, 2).Logistics!;
        Assert.Equal(("STR_OUT", 60, 6000, false), (logistics.Status, logistics.Takeoff, logistics.Speed, logistics.LowFuel));
        var crew = Assert.Single(after.Bases[1].Soldiers);
        Assert.Equal((before.Bases[0].Soldiers[0].Id, false, true), (crew.Id, crew.Personal!.Training, crew.Personal.ReturnToTrainingWhenHealed));
        Assert.Equal(before.Funds, after.Funds);
        AssertContinuesLike(campaign, Reload(content, campaign, 31, "airborne-screen.sav"), 24);
    }

    [Fact]
    public void TheDestinationScreensTransferOfAnAirborneCraftOnTheLimitIsLowOnFuel()
    {
        var (probe, _) = Build();
        var (started, content) = Build(fuel: 1000);
        Launch(started);
        AdvanceOne(started);
        // The craft is still taking off, one tick in, with its fuel set to the limit.
        var snapshot = started.Capture();
        var campaign = CampaignState.Restore(snapshot with
        {
            Bases = [.. snapshot.Bases.Select(owner => owner with
            {
                Crafts = [.. owner.Crafts.Select(craft => craft with { Logistics = craft.Logistics! with { Fuel = Limit(probe) } })],
            })],
        }, content, new SplitMix64RandomSource(31));
        var takeoff = Ship(campaign.Capture(), 0).Logistics!.Takeoff;
        Assert.InRange(takeoff, 1, 59);
        Assert.IsType<CraftDestinationChanged>(Assert.Single(campaign.Execute(new TransferCraftToBase(0, "SHIP", 1, 2)).Events));
        var logistics = Ship(campaign.Capture(), 2).Logistics!;
        // returnToBase leaves an airborne craft's takeoff alone, and the limit marks it low on fuel.
        Assert.Equal(("STR_OUT", takeoff, true), (logistics.Status, logistics.Takeoff, logistics.LowFuel));
    }

    [Fact]
    public void TheDestinationScreensTransferRefusesWhatTheButtonOrItsFourChecksRefuse()
    {
        var (probe, _) = Build();
        var limit = Limit(probe);
        var cases = new (string Reason, Func<(CampaignState, RuntimeContent)> Build, int Destination)[]
        {
            ("Airborne craft cannot be transferred.", () => Build(option: false), 2),
            ("A transfer needs two different bases.", () => Build(), 0),
            (WorldCommandReasons.NoPilots, () => Build(crew: false), 2),
            ("No compatible destination hangar.", () => Build(change: s => s with { Bases = [s.Bases[0], s.Bases[1] with { Facilities = [] }] }), 2),
            ("No living space for the crew.", () => Build(change: s => s with { Bases = [s.Bases[0], s.Bases[1] with { Scientists = 1000 }] }), 2),
            ("No storage space for craft cargo.", () => Build(change: FullStores), 2),
            ("Not enough fuel to reach the destination base.", () => Build(fuel: limit - 1), 2),
        };
        foreach (var (reason, build, destination) in cases)
        {
            var (campaign, _) = build();
            var before = campaign.Capture();
            var blocked = Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new TransferCraftToBase(0, "SHIP", 1, destination)).Events));
            Assert.Equal(reason, blocked.Reason);
            Assert.Equivalent(before, campaign.Capture(), strict: true);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => Build().Campaign.Execute(new TransferCraftToBase(0, "SHIP", 1, 9)));
    }

    [Fact]
    public void TheConfirmScreenOffersTheTransferToASingleCraftSentToAnotherBase()
    {
        var (campaign, _) = Build();
        var world = campaign.GetQuery<ICampaignWorldQuery>()!.QueryWorld();
        Assert.True(world.CanTransferCraftsWhileAirborne);
        var ship = world.Crafts.Single(craft => craft.TypeId == "SHIP");
        var target = new WorldTargetReference(WorldTargetKind.Base, WorldTargetReference.BaseType, 2, Beta.Longitude, Beta.Latitude);
        var transfer = Oxce.Engine.Geoscape.GeoscapeScreens.Confirm(world, [Oxce.Engine.Geoscape.GeoscapeScreens.Key(ship)],
            new(target, null, "Beta"), true, static key => key);
        Assert.Contains(transfer.Actions, action => action.Command is TransferCraftToBase { DestinationBaseId: 2 });
        // Neither the own base, a wing, the option off nor a craft without its pilots offers it.
        var own = Oxce.Engine.Geoscape.GeoscapeScreens.Confirm(world, [Oxce.Engine.Geoscape.GeoscapeScreens.Key(ship)],
            new(target with { Id = 0 }, null, "Alpha"), true, static key => key);
        Assert.DoesNotContain(own.Actions, action => action.Command is TransferCraftToBase);
        var off = Oxce.Engine.Geoscape.GeoscapeScreens.Confirm(world with { CanTransferCraftsWhileAirborne = false },
            [Oxce.Engine.Geoscape.GeoscapeScreens.Key(ship)], new(target, null, "Beta"), true, static key => key);
        Assert.DoesNotContain(off.Actions, action => action.Command is TransferCraftToBase);
        var other = world.Crafts.First(craft => craft.TypeId != "SHIP");
        var wing = Oxce.Engine.Geoscape.GeoscapeScreens.Confirm(world,
            [Oxce.Engine.Geoscape.GeoscapeScreens.Key(ship), Oxce.Engine.Geoscape.GeoscapeScreens.Key(other)], new(target, null, "Beta"), true, static key => key);
        Assert.DoesNotContain(wing.Actions, action => action.Command is TransferCraftToBase);

        Assert.True(ship.PilotsAboard);
        var (crewless, _) = Build(crew: false);
        var worldWithoutPilots = crewless.GetQuery<ICampaignWorldQuery>()!.QueryWorld();
        var unmanned = worldWithoutPilots.Crafts.Single(craft => craft.TypeId == "SHIP");
        Assert.False(unmanned.PilotsAboard);
        var refused = Oxce.Engine.Geoscape.GeoscapeScreens.Confirm(worldWithoutPilots, [Oxce.Engine.Geoscape.GeoscapeScreens.Key(unmanned)],
            new(target, null, "Beta"), true, static key => key);
        Assert.DoesNotContain(refused.Actions, action => action.Command is TransferCraftToBase);
    }

    [Fact]
    public void TheOptionPersistsSeedsFromAReferenceSaveAndFollowsAFixedUserOption()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        Assert.False(new CampaignOptions().CanTransferCraftsWhileAirborne);
        Assert.Contains(CampaignOptions.Fields, static field => field is { IsUserOption: true, Key: "canTransferCraftsWhileAirborne" });
        var snapshot = CreateSnapshot(content, "Airborne option");
        var on = snapshot with { Options = snapshot.Options with { CanTransferCraftsWhileAirborne = true } };
        Assert.True(Reload(content, CampaignState.Restore(on, content, new SplitMix64RandomSource(3)), 3, "airborne-option.sav").Options.CanTransferCraftsWhileAirborne);

        var lines = OxceSaveAdapter.EmitNewCampaign(snapshot).Split('\n').ToList();
        var start = lines.FindIndex(line => line == "oxcePortOptions:");
        var end = lines.FindIndex(start + 1, line => line.Length == 0 || !line.StartsWith(' '));
        if (end < 0) end = lines.Count;
        lines.RemoveRange(start, end - start);
        lines.InsertRange(start, ["options:", "  canTransferCraftsWhileAirborne: true"]);
        Assert.True(TestFixtures.LoadLogisticsSave(string.Join('\n', lines), content, name: "reference-airborne-option.sav").Campaign.Options.CanTransferCraftsWhileAirborne);

        var fixedOn = new CampaignOptions().WithFixedUserOptions(new Dictionary<string, string> { ["canTransferCraftsWhileAirborne"] = "true" });
        Assert.True(fixedOn.CanTransferCraftsWhileAirborne);
        Assert.False(fixedOn.WithFixedUserOptions(new Dictionary<string, string> { ["canTransferCraftsWhileAirborne"] = "false" }).CanTransferCraftsWhileAirborne);
    }
}
