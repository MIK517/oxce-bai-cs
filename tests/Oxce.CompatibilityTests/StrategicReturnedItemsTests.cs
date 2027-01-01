using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S12: a command that returns items to the stores runs on the campaign itself, so a stock that cannot take them blocks
/// it before the first change, and the campaign goes on.
/// </summary>
public sealed class StrategicReturnedItemsTests
{
    private static RuntimeContent Content => StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-bases.rul"], """
        items:
          - {type: CLIP, clipSize: 1, costBuy: 1}
          - {type: CRATE, size: 1, costBuy: 1, costSell: 1}
          - {type: CRATE_TOO, size: 1, costBuy: 1}
          - {type: TANK, fixedWeapon: true, clipSize: 3, compatibleAmmo: [CLIP]}
          - {type: BAD_TANK, fixedWeapon: true, vehicleFixedAmmoSlot: 4}
        units:
          - {type: TANK, armor: VEHICLE_ARMOR}
          - {type: BAD_TANK, armor: VEHICLE_ARMOR}
        craftWeapons:
          - {type: GUN, ammoMax: 10, rearmRate: 1, launcher: LOCKED, clip: CLIP}
          - {type: BAD_GUN, ammoMax: 0, rearmRate: 0, launcher: LOCKED, clip: BULKY}
        manufacture:
          - {name: REFIT, time: 10, requiredItems: {SUPPLY: 1, SHIP: 1}, producedItems: {SUPPLY: 1}}
          - {name: REFUNDED, time: 10, refund: true, requiredItems: {SUPPLY: 1, BULKY: 2}, producedItems: {SUPPLY: 1}}
        facilities:
          - {type: SHOP, mapName: LOGISTICS, size: 1, workshops: 10}
          - {type: RETURNS, mapName: LOGISTICS, buildTime: 2, buildCostItems: {BULKY: {build: 3, refund: 2}}}
          - {type: OVER, mapName: LOGISTICS, buildTime: 2, buildOverFacilities: [RETURNS, STORE]}
          - {type: STORE, mapName: LOGISTICS, storage: 5}
          - {type: CROWD, mapName: LOGISTICS, personnel: 2000000000}
          - {type: WARD, mapName: LOGISTICS, buildTime: 2, personnel: 2000000000, buildOverFacilities: [VAST]}
          - {type: VAST, mapName: LOGISTICS, storage: 2000000000, personnel: 2000000000, psiLabs: 2000000000, aliens: 2000000000, trainingRooms: 2000000000, labs: 2000000000, workshops: 2000000000}
          - {type: DEPOT, mapName: LOGISTICS, storage: 30000000}

        """, extraRulesAfterOverlays: true);

    private static CampaignState Campaign(RuntimeContent content, string item, int held, string weapon, string vehicle = "TANK")
    {
        var snapshot = CreateSnapshot(content, "Returned items");
        var owner = snapshot.Bases[0];
        var ship = owner.Crafts.First(static craft => craft.RuleId == "SHIP");
        owner = owner with
        {
            Crafts = [ship with { Logistics = ship.Logistics! with
            {
                Status = "STR_READY",
                Weapons = [null, new(weapon, weapon == "GUN" ? 4 : 0)],
                Items = new Dictionary<string, int> { ["BULKY"] = 1 },
                Vehicles = [new(vehicle, 3)],
            } }],
            Soldiers = [.. owner.Soldiers.Take(1).Select(static soldier => soldier with { Personal = soldier.Personal! with { CraftType = "", CraftId = 0 } })],
            Engineers = 0,
            Items = new Dictionary<string, int> { ["SUPPLY"] = 5, [item] = held },
            Facilities = [.. owner.Facilities, new("SHOP", 1, 0, 0, 0, false, false, false), new("RETURNS", 0, 1, 0, 0, false, false, false),
                new("STORE", 1, 1, 0, 0, false, false, false)],
            Productions = [new("REFUNDED", 2, 0, 1, false, false, false, new Dictionary<string, int>())],
        };
        return CampaignState.Restore(snapshot with { Bases = [owner] }, content, new SplitMix64RandomSource(17));
    }

    private static ICampaignCommand Command(string kind, CampaignSnapshot snapshot)
    {
        var owner = snapshot.Bases[0];
        var craft = owner.Crafts[0].Id;
        return kind switch
        {
            "start" => new ConfigureProductionProject(owner.Id, "REFIT", 0, 1, Start: true),
            "cancel" => new ConfigureProductionProject(owner.Id, "REFUNDED", 0, 1, Cancel: true),
            "weapon" => new EquipCraftWeapon(owner.Id, "SHIP", craft, 1, ""),
            "vehicle" => new ChangeCraftVehicle(owner.Id, "SHIP", craft, "TANK", Add: false),
            "sell" => new PrepareLogisticsQuote(owner.Id, LogisticsOperation.Sell),
            // VEHICLE_ARMOR has no item, so the old armor's returns.
            "armor" => new EquipSoldierArmor(owner.Id, owner.Soldiers[0].Id, "VEHICLE_ARMOR"),
            "dismantle" => new DismantleCampaignFacility(owner.Id, 0, 1),
            _ => new BuildCampaignFacility(owner.Id, "OVER", 0, 1),
        };
    }

    [Theory]
    [InlineData("start", "BULKY", 1, "the start of a production")]
    [InlineData("start", "CLIP", 7, "the start of a production")]
    [InlineData("cancel", "BULKY", 2, "the refund of a production")]
    [InlineData("weapon", "LOCKED", 1, "the change of a craft's weapon")]
    [InlineData("weapon", "CLIP", 4, "the change of a craft's weapon")]
    [InlineData("vehicle", "TANK", 1, "the change of a craft's vehicles")]
    [InlineData("vehicle", "CLIP", 3, "the change of a craft's vehicles")]
    [InlineData("armor", "SUPPLY", 1, "the change of a soldier's armor")]
    [InlineData("dismantle", "BULKY", 2, "the refund of a facility")]
    [InlineData("build", "BULKY", 2, "the refund of a facility")]
    public void ACommandWhoseReturnedItemsPassAStockIsBlockedBeforeAnyChange(string kind, string item, int returned, string place)
    {
        var content = Content;
        var campaign = Campaign(content, item, int.MaxValue - returned + 1, "GUN");
        AssertBlocked(campaign, Command(kind, campaign.Capture()), OutOfRange(place));

        campaign = Campaign(content, item, int.MaxValue - returned, "GUN");
        Assert.Empty(campaign.Execute(Command(kind, campaign.Capture())).Events.OfType<CampaignActionBlocked>());
        var after = campaign.Capture().Bases[0];
        Assert.Equal(int.MaxValue, after.Items[item]);
        if (kind == "start") Assert.Equal((0, 4, 2), (after.Crafts.Count, after.Items["SUPPLY"], after.Productions.Count));
        if (kind == "cancel") Assert.Equal((2, 6, 0), (after.Engineers, after.Items["SUPPLY"], after.Productions.Count));
    }

    [Theory]
    [InlineData("start")]
    [InlineData("weapon")]
    [InlineData("sell")]
    public void ACommandThatCannotCountAWeaponsClipsIsBlockedBeforeAnyChange(string kind)
    {
        var campaign = Campaign(Content, "SUPPLY", 5, "BAD_GUN");
        if (kind == "sell")
        {
            // What the craft carries overfills the stores: the quote of a sale then lists it too.
            var snapshot = campaign.Capture();
            var owner = snapshot.Bases[0];
            owner = owner with { Crafts = [owner.Crafts[0] with { Logistics = owner.Crafts[0].Logistics! with { Items = new Dictionary<string, int> { ["BULKY"] = 1_000_000 } } }] };
            campaign = CampaignState.Restore(snapshot with { Bases = [owner], Options = snapshot.Options with { StorageLimitsEnforced = true } },
                Content, new SplitMix64RandomSource(17));
        }

        AssertBlocked(campaign, Command(kind, campaign.Capture()), "Craft weapon clip divisor must be positive.");
    }

    [Fact]
    public void ASaleOfACraftWhoseClipsCannotBeCountedIsBlockedBeforeAnyChange()
    {
        var campaign = Campaign(Content, "SUPPLY", 5, "BAD_GUN");
        var quote = Quoted(campaign);
        var row = Assert.Single(quote.Rows, static row => row.Kind == CampaignTransferKind.Craft);
        AssertBlocked(campaign, new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)]), "Craft weapon clip divisor must be positive.");

        row = Assert.Single(quote.Rows, static row => row.RuleId == "SUPPLY");
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)])).Events));
        Assert.Equal(4, campaign.Capture().Bases[0].Items["SUPPLY"]);
    }

    /// <summary>The size of the stores is asked where nothing can be refused, so clips that cannot be counted take no room.</summary>
    [Theory]
    [InlineData("dismantle", "BAD_GUN", "TANK")]
    [InlineData("build", "BAD_GUN", "TANK")]
    [InlineData("dismantle", "GUN", "BAD_TANK")]
    public void AStoreGoesWhereACraftsClipsCannotBeCounted(string kind, string weapon, string vehicle)
    {
        var campaign = Campaign(Content, "SUPPLY", 5, weapon, vehicle);
        // The clips of GUN and TANK have no size.
        Assert.Equal(Campaign(Content, "SUPPLY", 5, "GUN").QueryStores(0).UsedStores, campaign.QueryStores(0).UsedStores);
        var id = campaign.Capture().Bases[0].Id;
        ICampaignCommand command = kind == "dismantle" ? new DismantleCampaignFacility(id, 1, 1) : new BuildCampaignFacility(id, "OVER", 1, 1);
        Assert.Empty(campaign.Execute(command).Events.OfType<CampaignActionBlocked>());
        Assert.DoesNotContain(campaign.Capture().Bases[0].Facilities, static facility => facility.RuleId == "STORE");
        Assert.Null(campaign.QueryFault());
    }

    [Fact]
    public void AQuoteShowsQuartersPastTheRangeAsItsEnd()
    {
        var snapshot = Campaign(Content, "SUPPLY", 5, "GUN").Capture();
        var owner = snapshot.Bases[0];
        owner = owner with
        {
            Facilities = [.. owner.Facilities, new("CROWD", 2, 0, 0, 0, false, false, false), new("CROWD", 2, 1, 0, 0, false, false, false)],
        };
        var campaign = CampaignState.Restore(snapshot with { Bases = [owner] }, Content, new SplitMix64RandomSource(17));
        Assert.Equal(int.MaxValue, Quoted(campaign).AvailableQuarters);
    }

    /// <summary>The same campaign with crates of one unit each, in depots of 30,000,000 units.</summary>
    private static CampaignState Crated(int crates, int depots)
    {
        var snapshot = Campaign(Content, "CRATE", crates, "GUN").Capture();
        var owner = snapshot.Bases[0];
        owner = owner with { Facilities = [.. owner.Facilities, .. Enumerable.Range(0, depots).Select(static index => new FacilitySnapshot("DEPOT", 2, index, 0, 0, false, false, false))] };
        return CampaignState.Restore(snapshot with { Bases = [owner], Funds = [10_000_000_000], Options = snapshot.Options with { StorageLimitsEnforced = true } }, Content, new SplitMix64RandomSource(17));
    }

    [Fact]
    public void ASaleFromStoresPastTheReferencesRangeIsBlockedUntilTheyFit()
    {
        // Base::storesOverfull counts hundredths of a unit in an int, which ends at 21,474,836 units.
        var campaign = Crated(25_000_000, depots: 0);
        var quote = Quoted(campaign);
        var row = Assert.Single(quote.Rows, static row => row.RuleId == "CRATE");
        AssertBlocked(campaign, new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)]), "Sell or transfer enough items to bring stores within capacity.");
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 25_000_000)])).Events));
        Assert.False(campaign.Capture().Bases[0].Items.ContainsKey("CRATE"));
    }

    [Fact]
    public void APurchaseThatFillsStoresPastTheReferencesRangeIsTakenWhileItFits()
    {
        var campaign = Crated(25_000_000, depots: 1);
        var id = campaign.Capture().Bases[0].Id;
        var quote = Quoted(campaign, LogisticsOperation.Purchase);
        var row = Assert.Single(quote.Rows, static row => row.RuleId == "CRATE");
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 10)])).Events));
        Assert.Equal(10, Assert.Single(campaign.Capture().Bases[0].Transfers).Quantity);

        // Two purchases that fit one by one and not together.
        quote = Quoted(campaign, LogisticsOperation.Purchase);
        row = Assert.Single(quote.Rows, static row => row.RuleId == "CRATE");
        var other = Assert.Single(quote.Rows, static row => row.RuleId == "CRATE_TOO");
        Assert.InRange(row.MaximumQuantity, 3_000_000, 5_000_000);
        AssertBlocked(campaign, new SubmitLogisticsOrder(quote.Id, [new(row.Id, 3_000_000), new(other.Id, 3_000_000)]), "STR_NOT_ENOUGH_STORE_SPACE");
    }

    [Fact]
    public void QuartersAndStoresPastTheRangeAreShownAsItsEndAndAFacilityGoesWhereTheyAreEnough()
    {
        var snapshot = Campaign(Content, "SUPPLY", 5, "GUN").Capture();
        var owner = snapshot.Bases[0];
        owner = owner with
        {
            Facilities = [.. owner.Facilities, .. Enumerable.Range(0, 3).Select(static index => new FacilitySnapshot("VAST", 2, index, 0, 0, false, false, false))],
        };
        var campaign = CampaignState.Restore(snapshot with { Bases = [owner] }, Content, new SplitMix64RandomSource(17));
        var stores = campaign.QueryStores(0);
        Assert.Equal((int.MaxValue, int.MaxValue, 3), (stores.AvailableStores, stores.AvailableQuarters, stores.UsedQuarters));
        var quote = Quoted(campaign, LogisticsOperation.Purchase);
        Assert.Equal((int.MaxValue, int.MaxValue, 3), (quote.AvailableStores, quote.AvailableQuarters, quote.UsedQuarters));

        // Two are left, and the base's people need no more.
        Assert.Empty(campaign.Execute(new DismantleCampaignFacility(owner.Id, 2, 2)).Events.OfType<CampaignActionBlocked>());
        Assert.Equal(2, campaign.Capture().Bases[0].Facilities.Count(static facility => facility.RuleId == "VAST"));
        Assert.Empty(campaign.Execute(new BuildCampaignFacility(owner.Id, "WARD", 2, 1)).Events.OfType<CampaignActionBlocked>());
        Assert.Null(campaign.QueryFault());
    }

    [Fact]
    public void ItemsOnTheirWayPastTheRangeAreShownAsItsEnd()
    {
        // Two orders of clips, which take no room.
        var campaign = Crated(1, depots: 0);
        for (var order = 0; order < 2; order++)
        {
            var quote = Quoted(campaign, LogisticsOperation.Purchase);
            var row = Assert.Single(quote.Rows, static row => row.RuleId == "CLIP");
            Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 2_000_000_000)])).Events));
        }
        Assert.Equal(int.MaxValue, Assert.Single(campaign.QueryStores(0).Items, static item => item.RuleId == "CLIP").Incoming);
        // Time goes on with them: a limit on what is on its way stopped the campaign at the next copy (S19, finding R6-4).
        AdvanceUnblocked(campaign, 130);
        campaign = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(campaign.Capture()), Content, seed: 17, name: "past-the-range.sav").Campaign;
        Assert.Equal(4_000_000_000, campaign.Capture().Bases[0].Transfers.Sum(static transfer => (long)transfer.Quantity));
    }

    private static LogisticsQuote Quoted(CampaignState campaign, LogisticsOperation operation = LogisticsOperation.Sell) => Assert.IsType<LogisticsQuoted>(Assert.Single(
        campaign.Execute(new PrepareLogisticsQuote(campaign.Capture().Bases[0].Id, operation)).Events)).Quote;

    private static void AssertBlocked(CampaignState campaign, ICampaignCommand command, string reason)
    {
        var before = campaign.Capture();
        Assert.Equal(reason, Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(command).Events)).Reason);
        AssertSameState(before, campaign.Capture());
        Assert.Null(campaign.QueryFault());
    }
}
