using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S12 (ADR 0058): what only the forecasts of production, transfers and servicing looked at is checked where a tick
/// uses it, and a value that the tick does not use refuses nothing.
/// </summary>
public sealed class StrategicWorldProductionCheckTests
{
    private const string Negative = "Production rule contains an unsupported negative value.";
    private const string NegativeOutput = "Production item quantities cannot be negative.";

    private static RuntimeContent Content(string product, string more = "", int time = 1) => StrategicReadinessTestContent.Load(["strategic-world.rul"], $$"""
        items:
          - {type: SUPPLY, transferTime: 30}
          - {type: CAPTIVE_A, liveAlien: true}
          - {type: CAPTIVE_B, liveAlien: true}
        events: [{name: EVENT_A}, {name: EVENT_B}, {name: GIVES_SHIP, spawnedCraftType: SHIP}]
        manufacture:
          - {name: PRODUCT, time: {{time}}, {{product}}}
        facilities:
          - {type: SHOP, mapName: LOGISTICS, size: 1, workshops: 10}

        """ + more, extraRulesAfterOverlays: true);

    /// <summary>The next tick ends an hour in which <paramref name="amount"/> units of the product can be completed.</summary>
    private static CampaignSnapshot World(RuntimeContent content, int amount = 1, int? assigned = null, Func<BaseSnapshot, BaseSnapshot>? adjust = null, bool sell = false, bool fallback = false)
    {
        var snapshot = CreateSnapshot(content, "Production checks") with { Time = new(1, 1, 1, 1999, 1, 59, 55) };
        var owner = snapshot.Bases[0];
        owner = owner with
        {
            Crafts = [],
            Soldiers = [],
            Research = [],
            Transfers = [],
            Scientists = 0,
            Engineers = 0,
            Items = new Dictionary<string, int> { ["SUPPLY"] = 5 },
            Facilities = [.. owner.Facilities, new("SHOP", 5, 5, 0, 0, false, false, false)],
            Productions = [new("PRODUCT", assigned ?? amount, 0, amount, false, sell, fallback, new Dictionary<string, int>())],
        };
        return snapshot with { Bases = [(adjust ?? (static same => same))(owner)] };
    }

    private static CampaignState Restore(RuntimeContent content, CampaignSnapshot snapshot) => CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));

    private static CampaignSnapshot Played(RuntimeContent content, CampaignSnapshot snapshot)
    {
        var campaign = Restore(content, snapshot);
        AdvanceUnblocked(campaign, 1);
        return campaign.Capture();
    }

    [Theory]
    [InlineData("requiredItems: {SUPPLY: -1}, producedItems: {SUPPLY: 1}", Negative, true)]
    [InlineData("producedItems: {SUPPLY: -1}", NegativeOutput, false)]
    [InlineData("producedItems: {SUPPLY: 1}, randomProducedItems: [[1, {SUPPLY: -1}]]", NegativeOutput, false)]
    [InlineData("producedItems: {SUPPLY: 1}, randomProducedItems: [[0, {SUPPLY: 1}]]", StrategicLimitReasons.RandomProductionWeightsRange, false)]
    [InlineData("producedItems: {SUPPLY: 1}, randomProducedItems: [[-1, {SUPPLY: 1}]]", StrategicLimitReasons.RandomProductionWeightsRange, false)]
    [InlineData("producedItems: {SUPPLY: 1}, events: {EVENT_A: 2147483647, EVENT_B: 1}", StrategicLimitReasons.StrategicEventWeightsRange, false)]
    public void ASavedProjectOfAnInvalidRuleRefusesTheTickThatMeetsTheValue(string product, string reason, bool starts)
    {
        var content = Content(product);
        AssertTimeRefused(Restore(content, World(content, amount: 2)), reason);
        // What the next unit needs is not met by the last one, and a project without engineers meets nothing.
        if (starts) Assert.Equal(6, Played(content, World(content)).Bases[0].Items["SUPPLY"]);
        else AssertTimeRefused(Restore(content, World(content)), reason);
        Assert.Single(Played(content, World(content, assigned: 0)).Bases[0].Productions);
    }

    [Fact]
    public void ANegativeRandomOutputRefusesOnlyTheTickThatDrawsIt()
    {
        var content = Content("producedItems: {SUPPLY: 1}, randomProducedItems: [[1, {SUPPLY: -1}], [1, {SUPPLY: 1}]]");
        AssertTimeRefusedByItsDraws(content, World(content), NegativeOutput, static after => after.Bases[0].Items["SUPPLY"] == 7);
    }

    [Fact]
    public void ANegativeCostAndSpaceAndAnUnknownPersonPlayAsInTheReference()
    {
        // setFunds(funds - cost), for the second unit.
        var content = Content("producedItems: {SUPPLY: 1}, cost: -2147483648");
        var before = World(content, amount: 2);
        var paid = Played(content, before);
        Assert.Equal((before.Funds[^1] + 2147483648, before.Incomes[^1] + 2147483648, 7), (paid.Funds[^1], paid.Incomes[^1], paid.Bases[0].Items["SUPPLY"]));
        // A queued fallback with a negative space gets that much more of the workshops' ten.
        content = Content("producedItems: {SUPPLY: 1}, space: -2", time: 100);
        Assert.Equal(12, Assert.Single(Played(content, World(content, assigned: 0, fallback: true, adjust: static owner => owner with { Engineers = 20 })).Bases[0].Productions).Assigned);
        // Production::step makes nobody of a type that getSoldier does not find.
        content = Content("producedItems: {SUPPLY: 1}, spawnedPersonType: NOBODY");
        var after = Played(content, World(content)).Bases[0];
        Assert.Equal((0, 0, 6), (after.Productions.Count, after.Transfers.Count, after.Items["SUPPLY"]));
    }

    [Fact]
    public void AUnitThatTheAccountsCannotHoldRefusesTheTickAndAProjectThatStopsBeforeDoesNot()
    {
        var content = Content("requiredItems: {SUPPLY: 1}, producedItems: {CAPTIVE_A: 1}, cost: 10");
        var snapshot = World(content, amount: 2) with { Expenditures = [long.MaxValue] };
        AssertTimeRefused(Restore(content, snapshot), StrategicLimitReasons.ProductionAccountingRange);
        snapshot = World(content, amount: 2, adjust: static owner => owner with { Items = new Dictionary<string, int>() }) with { Expenditures = [long.MaxValue] };
        Assert.Empty(Played(content, snapshot).Bases[0].Productions);
    }

    [Theory]
    [InlineData("soldiers", "Soldier production exceeds the supported population limit.")]
    [InlineData("quarters", null)]
    [InlineData("captives", null)]
    public void OnlyTheSoldiersThatAProductionAddsHaveALimit(string kind, string? reason)
    {
        var content = Content(kind switch
        {
            "soldiers" => "producedItems: {SUPPLY: 0}, spawnedPersonType: RECRUIT",
            "quarters" => "producedItems: {SUPPLY: 0}, spawnedPersonType: STR_ENGINEER",
            _ => "producedItems: {CAPTIVE_A: 1}",
        });
        var recruit = CreateSnapshot(content, "Production checks").Bases[0].Soldiers.First(static soldier => soldier.RuleId == "RECRUIT");
        CampaignSnapshot At(int below) => World(content, amount: 2, adjust: owner => kind switch
        {
            "soldiers" => owner with { Soldiers = [.. Enumerable.Range(1, 100_000 - 1 - below).Select(id => recruit with { Id = id, PreservationKey = "", Personal = null })] },
            // Two engineers at work and the quarter of the project: two arrivals leave one more than before.
            "quarters" => owner with { Scientists = int.MaxValue - 3 - below },
            _ => owner with { Items = new Dictionary<string, int> { ["CAPTIVE_B"] = int.MaxValue - 1 - below } },
        });
        // Quarters and prisons in use have no range of their own: the whole project ends where a limit once stopped it.
        if (reason is null) Assert.Empty(Played(content, At(0)).Bases[0].Productions);
        else AssertTimeRefused(Restore(content, At(0)), reason);
        Assert.Empty(Played(content, At(1)).Bases[0].Productions);
    }

    [Theory]
    [InlineData("producedItems: {SUPPLY: 1}, transferTimes: [5]", "Production item arrivals exceed the supported population limit.")]
    [InlineData("producedItems: {SHIP: 1}, category: STR_CRAFT, transferTimes: [0, 0, 5]", "Production craft arrivals exceed the supported population limit.")]
    [InlineData("producedItems: {SUPPLY: 0}, spawnedPersonType: STR_SCIENTIST", "Production personnel arrivals exceed the supported population limit.")]
    public void AProductionSendsOnlyAsManyTransfersAsASaveCanHoldOfItems(string product, string reason)
    {
        var content = Content(product, "  - {type: ROOMS, mapName: LOGISTICS, size: 1, personnel: 200000}\n");
        CampaignSnapshot Sending(int held) => World(content, adjust: owner => owner with
        {
            Facilities = [.. owner.Facilities, new("ROOMS", 0, 5, 0, 0, false, false, false)],
            Transfers = [.. Enumerable.Range(1, held).Select(static id => new TransferSnapshot(id, 9, CampaignTransferKind.Item, "SUPPLY", 1))],
        });
        AssertTimeRefused(Restore(content, Sending(50_000)), reason);
        var campaign = Restore(content, Sending(49_999));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(50_000, campaign.Capture().Bases[0].Transfers.Count);
        Reload(content, campaign, 17, "production-transfers.sav");
    }

    [Fact]
    public void AnHourSendsEveryUnitUnderItsOwnNumber()
    {
        // The numbers alone: with a look at all transfers or crafts for each they were the same, and such an hour lasted for minutes.
        var content = Content("producedItems: {SUPPLY: 1}, transferTimes: [5]");
        var after = Played(content, World(content, amount: 49_999, adjust: static owner => owner with { Transfers = [new(7, 9, CampaignTransferKind.Item, "SUPPLY", 1)] }));
        Assert.Equal(Enumerable.Range(7, 50_000), after.Bases[0].Transfers.Select(static transfer => transfer.Id));
        Assert.Equal(50_007, after.NextIds["oxcePortTransfer"]);
        content = Content("producedItems: {SHIP: 1}, category: STR_CRAFT");
        var ship = CreateSnapshot(content, "Production checks").Bases[0].Crafts.First(static craft => craft.RuleId == "SHIP") with { Id = 7 };
        after = Played(content, World(content, amount: 49_999, adjust: owner => owner with { Crafts = [ship] }));
        Assert.Equal(Enumerable.Range(7, 50_000), after.Bases[0].Crafts.Select(static craft => craft.Id));
        Assert.Equal(50_007, after.NextIds["SHIP"]);
    }

    [Fact]
    public void ATransferAfterARuleLoweredTheCounterStillTakesAFreeNumber()
    {
        var content = Content("producedItems: {SUPPLY: 1}", """
            research:
              - {name: SENDS_A, cost: 1, spawnedItem: SUPPLY, decreaseCounter: [oxcePortTransfer]}
              - {name: SENDS_B, cost: 1, spawnedItem: SUPPLY, decreaseCounter: [oxcePortTransfer]}
            """);
        var snapshot = World(content, assigned: 0, adjust: static owner => owner with { Scientists = 0, Research = [new("SENDS_A", 1, 1, 1), new("SENDS_B", 1, 1, 1)] });
        snapshot = snapshot.WithNextId("oxcePortTransfer", 5) with { Time = new(1, 1, 1, 1999, 23, 59, 55) };
        // The day's transfers arrive in the hour of the same tick.
        var arrived = Assert.Single(Restore(content, snapshot).Execute(new AdvanceCampaignTime(1)).Events.OfType<SuppliesArrived>());
        Assert.Equal([5, 6], arrived.TransferIds);
    }

    [Theory]
    [InlineData("buyItem")]
    [InlineData("transformation")]
    [InlineData("clone")]
    [InlineData("buyCraft")]
    [InlineData("event")]
    public void ANumberThatACommandOrAnEventTookIsNotGivenAgainAfterARuleLoweredTheCounter(string taker)
    {
        // A production leaves the counter above all numbers; another giver takes one; a research lowers the counter to it, and the production goes on.
        // The ticks run on the campaign itself, which keeps what it knows of its counters. A shadow starts without that and searches again, so that
        // in the game all this has to come together in one tick.
        var craft = taker is "buyCraft" or "event";
        var counter = craft ? "SHIP" : "oxcePortTransfer";
        var content = Content(craft ? "producedItems: {SHIP: 1}, category: STR_CRAFT" : "producedItems: {SUPPLY: 1}, transferTimes: [30]", $$"""
              - {type: PADS, mapName: LOGISTICS, size: 1, crafts: 5}
            crafts:
              - {type: SHIP, costBuy: 1}
            research:
              - {name: LOWERS, cost: 1, decreaseCounter: [{{counter}}]}
            soldierTransformation:
              - {name: TO_ITEM, producedItem: SUPPLY, transferTime: 30, allowsLiveSoldiers: true, allowedSoldierTypes: [RECRUIT]}
              - {name: TO_CLONE, createsClone: true, transferTime: 30, allowsLiveSoldiers: true, allowedSoldierTypes: [RECRUIT]}
            """);
        var recruit = CreateSnapshot(content, "Production checks").Bases[0].Soldiers.First(static soldier => soldier.RuleId == "RECRUIT");
        recruit = recruit with { Personal = recruit.Personal! with { CraftType = "", CraftId = 0 } };
        var snapshot = World(content, amount: 2, assigned: 1, adjust: owner => owner with
        {
            Soldiers = [recruit],
            Research = [new("LOWERS", 1, 0, 1)],
            Facilities = [.. owner.Facilities, new("PADS", 0, 5, 0, 0, false, false, false)],
        });
        snapshot = snapshot.WithNextId(counter, 1) with
        {
            Time = new(1, 1, 1, 1999, 22, 59, 55),
            World = taker != "event" ? snapshot.World : snapshot.World with
            {
                Events = [new("GIVES_SHIP", 60) { PreservationKey = "event:generated:GIVES_SHIP:1" }],
                GeneratedEvents = new Dictionary<string, int> { ["GIVES_SHIP"] = 1 },
            },
        };
        var campaign = Restore(content, snapshot);
        Direct(() => campaign.Execute(new AdvanceCampaignTime(1)));
        var owner = campaign.Capture().Bases[0].Id;
        if (taker.StartsWith("buy", StringComparison.Ordinal))
        {
            var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(new PrepareLogisticsQuote(owner, LogisticsOperation.Purchase)).Events)).Quote;
            var row = quote.Rows.First(row => row.RuleId == (craft ? "SHIP" : "SUPPLY"));
            Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)])).Events));
        }
        else if (taker != "event")
            Assert.IsType<CampaignSoldierTransformed>(campaign.Execute(new TransformCampaignSoldier(owner, recruit.Id, taker == "clone" ? "TO_CLONE" : "TO_ITEM")).Events[0]);
        while (campaign.Time.Day == 1)
        {
            Direct(() => campaign.Execute(new AdvanceCampaignTime(360)));
            if (campaign.GetQuery<ICampaignEventWindowQuery>()!.QueryEventWindows().Count != 0) campaign.Execute(new AcknowledgeCampaignEvent());
        }
        var after = campaign.Capture();
        Assert.Contains("LOWERS", after.CompletedResearch);
        var ids = craft ? after.Bases[0].Crafts.Concat(after.Bases[0].Transfers.Select(static transfer => transfer.Craft).OfType<CraftSnapshot>()).Select(static held => held.Id)
            : after.Bases[0].Transfers.Select(static transfer => transfer.Id);
        Assert.Equal([1, 2, 3], ids.Order());
        Assert.Equal(4, after.NextIds[counter]);
        Reload(content, campaign, 17, "taken-number.sav");
    }

    [Fact]
    public void AnArrivalRefusesTheTickOnlyForAStockPastItsRange()
    {
        var content = Content("producedItems: {SUPPLY: 1}");
        CampaignSnapshot Arriving(int held, params TransferSnapshot[] transfers) => World(content, assigned: 0, adjust: owner => owner with
        { Items = new Dictionary<string, int> { ["SUPPLY"] = held }, Transfers = transfers });
        var supply = new TransferSnapshot(1, 1, CampaignTransferKind.Item, "SUPPLY", 1);
        AssertTimeRefused(Restore(content, Arriving(int.MaxValue, supply)), OutOfRange("the hour's tick"));
        Assert.Equal(int.MaxValue, Played(content, Arriving(int.MaxValue - 1, supply)).Bases[0].Items["SUPPLY"]);
        // A soldier without the state that a save gives may stand in a base, and so arrives in one.
        var recruit = CreateSnapshot(content, "Production checks").Bases[0].Soldiers.First(static soldier => soldier.RuleId == "RECRUIT") with { Personal = null };
        Assert.Equal(recruit.Id, Assert.Single(Played(content, Arriving(1, new TransferSnapshot(1, 1, CampaignTransferKind.Soldier, "RECRUIT", 1, recruit))).Bases[0].Soldiers).Id);
    }

    [Theory]
    [InlineData("rearm", "STR_REARMING", "Invalid craft weapon maintenance values.")]
    [InlineData("rearm", "STR_READY", null)]
    [InlineData("shield", "STR_READY", "Craft weapon bonuses exceed the supported capacity range.")]
    [InlineData("fuel", "STR_REFUELLING", "Craft maximum fuel cannot be negative.")]
    [InlineData("fuel", "STR_READY", null)]
    [InlineData("repair", "STR_REPAIRS", null)]
    [InlineData("facility", "", "Facility service values cannot be negative.")]
    [InlineData("facilityBuilding", "", null)]
    public void ServicingRefusesTheTickOnlyForAValueThatItUses(string kind, string status, string? reason)
    {
        var content = Content("producedItems: {SUPPLY: 1}", """
              - {type: GUNS, mapName: LOGISTICS, size: 1, ammoMax: 10, rearmRate: -1, buildTime: 9}
            craftWeapons:
              - {type: BAD_GUN, launcher: SUPPLY, ammoMax: -10, rearmRate: 4}
              - {type: BAD_SHIELD, launcher: SUPPLY, ammoMax: 0, stats: {shieldCapacity: 2147483647}}
            crafts:
              - {type: BAD_FUEL, fuelMax: -1, refuelRate: 40}
              - {type: BAD_REPAIR, fuelMax: 100, refuelRate: 40, damageMax: 100, repairRate: -3}
              - {type: SHIELDED, fuelMax: 100, refuelRate: 40, shieldCapacity: 10, weapons: 2}
            """);
        var facility = kind.StartsWith("facility", StringComparison.Ordinal);
        var type = kind switch { "fuel" => "BAD_FUEL", "repair" => "BAD_REPAIR", "shield" => "SHIELDED", _ => "SHIP" };
        var snapshot = World(content, assigned: 0, adjust: owner => facility
            ? owner with { Facilities = [.. owner.Facilities, new("GUNS", 0, 5, kind == "facility" ? 0 : 5, 0, false, false, false)] }
            : owner with
            {
                Crafts = [new(type, 3) { Logistics = new CraftLogisticsState(50, 20, status, kind switch
                {
                    "rearm" => [new("BAD_GUN", 0, true), null],
                    "shield" => [new("BAD_SHIELD", 0), null],
                    "fuel" or "repair" => [],
                    _ => [null, null],
                }, new Dictionary<string, int>(), []) { Longitude = owner.Longitude, Latitude = owner.Latitude } }],
            });
        if (reason is not null)
        {
            AssertTimeRefused(Restore(content, snapshot), reason);
            return;
        }
        var after = Played(content, snapshot).Bases[0];
        // Craft::repair subtracts the rate as it is.
        if (kind == "repair") Assert.Equal(23, Assert.Single(after.Crafts).Logistics!.Damage);
    }
}
