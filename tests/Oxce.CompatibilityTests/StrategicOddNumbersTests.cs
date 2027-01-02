using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S19: odd numbers of a mod that a command, a new campaign or a soldier's template brought into the campaign, where the
/// next ten-minute tick's copy refused them and the campaign stopped. Each is played as the reference plays it or refused at its source.
/// </summary>
public sealed class StrategicOddNumbersTests
{
    private const string Rules = """
        research:
          - {name: PAID, cost: -100}
        facilities:
          - {type: LAB, mapName: LOGISTICS, labs: 10}
          - {type: GARAGE, mapName: LOGISTICS, personnel: 100}
        items:
          - {type: LATE, costBuy: 1, transferTime: -2147483648}
          - {type: FLAT, fixedWeapon: true, battleType: 1, clipSize: -1}
        units:
          - {type: FLAT, armor: FLAT_ARMOR}
        armors:
          - {type: FLAT_ARMOR, size: 0, corpseGeo: CORPSE}
        soldiers:
          - type: ODD
            armor: ARMOR
            costBuy: 1
            transferTime: -2147483648
            soldierNames: [SoldierName/test.nam]
            minStats: {tu: 50}
            maxStats: {tu: 50}
            spawnedSoldier:
              replacedArmor: NO_ARMOR
              transformedArmor: NO_ARMOR
              diary: {commendations: [{commendationName: STR_MEDAL_ORIGINAL8_NAME, decorationLevel: -2}]}

        """;

    private static RuntimeContent Content(string rules = Rules) =>
        StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-bases.rul"], rules, extraRulesAfterOverlays: true);

    private static CampaignState Campaign(RuntimeContent content)
    {
        var snapshot = CreateSnapshot(content, "Odd numbers");
        var owner = snapshot.Bases[0];
        return CampaignState.Restore(snapshot with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 23, 40, 0),
            Funds = [1_000_000],
            Bases = [owner with
            {
                Scientists = 5,
                Items = new Dictionary<string, int>(owner.Items) { ["FLAT"] = 2 },
                Facilities = [.. owner.Facilities, new("LAB", 1, 0, 0, 0, false, false, false), new("GARAGE", 2, 0, 0, 0, false, false, false)],
            }],
        }, content, new SplitMix64RandomSource(17));
    }

    private static string StartingCraft(string craft, string stores) => $$"""
        items: [{type: KIT, battleType: 6}]
        startingBaseVeteran:
          facilities: [{type: STORES, x: 0, y: 0}]
          items: {{{stores}}}
          crafts:
            - {type: SHIP, id: 1, {{craft}}}

        """;

    [Theory]
    [InlineData("fuel: -1", "Craft logistics values exceed their supported range.")]
    [InlineData("damage: -1", "Craft logistics values exceed their supported range.")]
    [InlineData("weapons: [{type: FIXED, ammo: -1}]", "Craft weapon ammunition cannot be negative.")]
    [InlineData("vehicles: [{type: VEHICLE, ammo: 0, spaceOccupied: -1}]", "Vehicle dimensions must be nonnegative.")]
    [InlineData("items: {SUPPLY: -1}", "Craft item quantities must be positive.")]
    public void ANewCampaignRefusesAStartingCraftThatNoCopyCouldTake(string craft, string reason)
    {
        // Finding R9-2: the campaign started and stopped ten minutes later.
        var content = Content(StartingCraft(craft, "BULKY: 3"));
        Assert.Equal(reason, Assert.Throws<InvalidDataException>(() => TestFixtures.CreateLogisticsCampaign(content, "Odd", CampaignDifficulty.Veteran)).Message);
    }

    [Fact]
    public void AStartingQuantityOfZeroIsNoEntry()
    {
        var content = Content(StartingCraft("items: {KIT: 1, SUPPLY: 0}", "SUPPLY: 0, BULKY: 3"));
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Zero", CampaignDifficulty.Veteran);
        campaign.Execute(new PlaceStartingBase(0, "Alpha", 0.2, 0.1));
        var owner = campaign.Capture().Bases[0];
        Assert.Equal(new Dictionary<string, int> { ["BULKY"] = 3 }, owner.Items.ToDictionary());
        Assert.Equal(new Dictionary<string, int> { ["KIT"] = 1 }, Assert.Single(owner.Crafts).Logistics!.Items.ToDictionary());
        AdvanceUnblocked(campaign, 130);
    }

    [Fact]
    public void AResearchProjectOfANegativeCostEndsOnTheNextDay()
    {
        // Finding R9-4.
        var campaign = Campaign(Content());
        Assert.Empty(campaign.Execute(new ConfigureResearchProject(0, "PAID", 1)).Events.OfType<CampaignActionBlocked>());
        Assert.Equal(0, Assert.Single(campaign.Capture().Bases[0].Research).Cost);
        AdvanceUnblocked(campaign, 239);
        Assert.Single(campaign.Capture().Bases[0].Research);
        campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Empty(campaign.Capture().Bases[0].Research);
        Assert.Contains("PAID", campaign.Capture().CompletedResearch);
    }

    [Fact]
    public void AnOddSoldierTemplateAndTheSmallestTransferTimeArePlayed()
    {
        // Finding R9-8: Soldier::load finds no armor for an unknown name; a transfer's hours count down from one above the smallest number.
        var content = Content();
        var campaign = Campaign(content);
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(new PrepareLogisticsQuote(0, LogisticsOperation.Purchase)).Events)).Quote;
        int Row(string id) => Assert.Single(quote.Rows, row => row.RuleId == id).Id;
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(Row("LATE"), 1), new(Row("ODD"), 1)])).Events));
        var bought = campaign.Capture().Bases[0].Transfers;
        Assert.Equal([int.MinValue + 1, int.MinValue + 1], bought.Select(static transfer => transfer.Hours));
        var personal = bought.Single(static transfer => transfer.Soldier is not null).Soldier!.Personal!;
        Assert.Equal(("", "", 0), (personal.ReplacedArmor, personal.TransformedArmor, Assert.Single(personal.Commendations).DecorationLevel));
        AdvanceUnblocked(campaign, 130);
        Reload(content, campaign, 17, "odd-template.sav");
    }

    [Fact]
    public void AVehicleOfAnArmorOfSizeZeroIsLoaded()
    {
        // Finding R9-8.
        var content = Content();
        var campaign = Campaign(content);
        var craft = campaign.Capture().Bases[0].Crafts.First(static craft => craft.RuleId == "SHIP");
        Assert.Empty(campaign.Execute(new ChangeCraftVehicle(0, "SHIP", craft.Id, "FLAT", Add: true)).Events.OfType<CampaignActionBlocked>());
        Assert.Equal(0, Assert.Single(campaign.Capture().Bases[0].Crafts.First(static craft => craft.RuleId == "SHIP").Logistics!.Vehicles).Size);
        AdvanceUnblocked(campaign, 130);
        Reload(content, campaign, 17, "flat-vehicle.sav");
    }

    [Theory]
    [InlineData("months")]
    [InlineData("days")]
    [InlineData("counter")]
    [InlineData("funding")]
    public void AStateThatIsNoCampaignIsInvalidData(string kind)
    {
        // Finding R9-9: the other types are no refusal of a tick, whose shadow is judged by the same function.
        var content = Content();
        var snapshot = CreateSnapshot(content, "No campaign");
        snapshot = kind switch
        {
            "months" => snapshot with { MonthsPassed = -2 },
            "days" => snapshot with { DaysPassed = -1 },
            "counter" => snapshot.WithNextId("STR_UFO", 0),
            _ => snapshot with { Countries = [.. snapshot.Countries.Select(static country => country with { Funding = [] })] },
        };
        Assert.Throws<InvalidDataException>(() => CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17)));
    }

    private const string Armed = """
        items:
          - {type: SHELLS, battleType: 2, clipSize: 30}
          - {type: ROUNDS, battleType: 2, clipSize: 20}
          - {type: HWP_CANNON, fixedWeapon: true, battleType: 1, compatibleAmmo: [SHELLS]}
          - {type: HWP_BELTS, fixedWeapon: true, battleType: 1, clipSize: 60, compatibleAmmo: [ROUNDS]}
          - {type: HWP_LASER, fixedWeapon: true, battleType: 1, clipSize: 12, vehicleFixedAmmoSlot: -1, compatibleAmmo: [SHELLS]}
        units:
          - {type: HWP_CANNON, armor: VEHICLE_ARMOR}
          - {type: HWP_BELTS, armor: VEHICLE_ARMOR}
          - {type: HWP_LASER, armor: VEHICLE_ARMOR}
        crafts:
          - {type: SHIP, weapons: 2, soldiers: 20, vehicles: 8, maxHWPUnitsLimit: 8}
        craftWeapons:
          - {type: SHELL_GUN, launcher: SUPPLY, clip: SHELLS, ammoMax: 100, rearmRate: 50}
        facilities:
          - {type: TURRET, mapName: LOGISTICS, defense: 10, ammoMax: 10, rearmRate: 4, ammoItem: SHELLS}
          - {type: LAB, mapName: LOGISTICS, labs: 10}
        research:
          - {name: SHELLS, cost: 10, needItem: true, destroyItem: true}

        """;

    /// <summary>A campaign at 1:59:55, before a full hour, with the given stock.</summary>
    private static CampaignState Stocked(RuntimeContent content, Dictionary<string, int> items, Func<BaseSnapshot, BaseSnapshot>? adjust = null)
    {
        var snapshot = CreateSnapshot(content, "Stock") with { Time = new CampaignTime(1, 1, 1, 1999, 1, 59, 55) };
        var owner = snapshot.Bases[0] with { Items = items, Scientists = 5, Transfers = [], Productions = [], Research = [] };
        return CampaignState.Restore(snapshot with { Bases = [(adjust ?? (static same => same))(owner)] }, content, new SplitMix64RandomSource(17));
    }

    private static CraftLogisticsState Ship(CampaignState campaign) =>
        campaign.Capture().Bases[0].Crafts.First(static craft => craft.RuleId == "SHIP").Logistics!;

    private static Func<BaseSnapshot, BaseSnapshot> WithShip(Func<CraftLogisticsState, CraftLogisticsState> change) => owner =>
    {
        var index = owner.Crafts.ToList().FindIndex(static craft => craft.RuleId == "SHIP");
        return owner with { Crafts = [.. owner.Crafts.Select((craft, at) => at == index ? craft with { Logistics = change(craft.Logistics!) } : craft)] };
    };

    [Theory]
    [InlineData("HWP_CANNON", "SHELLS", 30, 30)] // as the standard tanks: no size of its own
    [InlineData("HWP_BELTS", "ROUNDS", 60, 3)]
    [InlineData("HWP_LASER", "SHELLS", 12, 0)]
    public void AVehicleIsLoadedWithTheRoundsOfItsClipsWhichItsBattleGets(string vehicle, string clip, int rounds, int taken)
    {
        // RuleItem::getVehicleClipSize and getVehicleClipsLoaded.
        var content = Content(Armed);
        var campaign = Stocked(content, new() { [vehicle] = 1, [clip] = 40 });
        var craft = campaign.Capture().Bases[0].Crafts.First(static craft => craft.RuleId == "SHIP");
        Assert.Empty(campaign.Execute(new ChangeCraftVehicle(0, "SHIP", craft.Id, vehicle, Add: true)).Events.OfType<CampaignActionBlocked>());
        Assert.Equal(rounds, Assert.Single(Ship(campaign).Vehicles).Ammo);
        Assert.Equal(40 - taken, campaign.Capture().Bases[0].Items[clip]);
        Assert.Equal(rounds, Assert.Single(Ship(Reload(content, campaign, 17, "loaded-vehicle.sav")).Vehicles).Ammo);
        Assert.Empty(campaign.Execute(new ChangeCraftVehicle(0, "SHIP", craft.Id, vehicle, Add: false)).Events.OfType<CampaignActionBlocked>());
        Assert.Equal(40, campaign.Capture().Bases[0].Items[clip]);
    }

    [Fact]
    public void ALoadGivesAVehicleThatThisPortLoadedWithNothingItsRounds()
    {
        // Before Phase 8 branch 6 S19b the command took the clips and left the vehicle empty, and the saves hold it.
        var content = Content(Armed);
        var made = "created:" + CreateSnapshot(content, "Stock").Identity.Id + ":vehicle:";
        CraftVehicleSnapshot Saved(string rule, int ammo, string key) => new(rule, ammo) { Size = 1, SpaceOccupied = 1, PreservationKey = key };
        var campaign = Stocked(content, [], WithShip(state => state with
        {
            Vehicles = [Saved("HWP_CANNON", 0, made + "1"), Saved("HWP_CANNON", 7, made + "2"), Saved("HWP_CANNON", 0, "loaded:3"), Saved("HWP_LASER", 0, made + "4")],
        }));
        var repaired = Ship(campaign).Vehicles.Select(static vehicle => vehicle.Ammo).ToArray();
        // One that the reference saved empty stays so, and one without clips has none to lose.
        Assert.Equal([30, 7, 0, 0], repaired);
        AdvanceUnblocked(campaign, 130);
        Assert.Equal(repaired, Ship(campaign).Vehicles.Select(static vehicle => vehicle.Ammo));
    }

    [Theory]
    [InlineData(10, 10, false, -5)]
    [InlineData(7, 2, true, 0)]
    [InlineData(3, 0, true, 0)] // the reference goes to -2 (ADR 0045)
    public void AFacilityWhoseAmmunitionIsOwedGivesItsRoundsBackAndTheHourPasses(int loaded, int left, bool told, int stock)
    {
        // BaseFacility::rearm: a full one asks for nothing; else the smaller stock is "used", and ItemContainer::removeItem erases its entry.
        var content = Content(Armed);
        var campaign = Stocked(content, new() { ["SHELLS"] = -5 },
            owner => owner with { Facilities = [.. owner.Facilities, new("TURRET", 1, 0, 0, loaded, false, false, false)] });
        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
        Assert.Empty(events.OfType<CampaignActionBlocked>());
        Assert.Equal(told, events.OfType<FacilityServiceMessage>().Any());
        var owner = campaign.Capture().Bases[0];
        Assert.Equal(left, owner.Facilities.Single(static facility => facility.RuleId == "TURRET").Ammo);
        Assert.Equal(stock != 0, owner.Items.ContainsKey("SHELLS"));
        Assert.Equal(stock, owner.Items.GetValueOrDefault("SHELLS"));
        AdvanceUnblocked(campaign, 1500);
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(0)]
    public void ACraftWhoseAmmunitionIsOwedSaysThatItIsMissingAndGoesOn(int stock)
    {
        // Craft::rearm: every stock not above 0 names the clip and ends the weapon's rearming.
        var content = Content(Armed);
        var campaign = Stocked(content, stock == 0 ? [] : new() { ["SHELLS"] = stock }, WithShip(static state => state with
        {
            Status = "STR_REARMING",
            Weapons = [new CraftWeaponSnapshot("SHELL_GUN", 40, Rearming: true), null],
        }));
        var message = Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<CraftArrivalServiceMessage>());
        Assert.Equal(("STR_NOT_ENOUGH_ITEM_TO_REARM_CRAFT_AT_BASE", "SHELLS"), (message.Message, message.ItemId));
        Assert.Equal(new CraftWeaponSnapshot("SHELL_GUN", 40), Ship(campaign).Weapons[0]);
        AdvanceUnblocked(campaign, 720);
        Assert.NotEqual("STR_REARMING", Ship(campaign).Status);
        Assert.Equal(stock, campaign.Capture().Bases[0].Items.GetValueOrDefault("SHELLS"));
    }

    [Fact]
    public void ResearchThatNeedsAnItemStartsFromAnyStockThatIsNotZero()
    {
        // ResearchInfoState asks nothing more than the list does, and removeItem(.., 1) erases an entry below 0.
        foreach (var (stock, left) in new[] { (-3, 0), (3, 2) })
        {
            var campaign = Stocked(Content(Armed), new() { ["SHELLS"] = stock }, static owner => owner with { Facilities = [.. owner.Facilities, new("LAB", 1, 0, 0, 0, false, false, false)] });
            Assert.Empty(campaign.Execute(new ConfigureResearchProject(0, "SHELLS", 1)).Events.OfType<CampaignActionBlocked>());
            var owner = campaign.Capture().Bases[0];
            Assert.Equal("SHELLS", Assert.Single(owner.Research).RuleId);
            Assert.Equal((left != 0, left), (owner.Items.ContainsKey("SHELLS"), owner.Items.GetValueOrDefault("SHELLS")));
        }
        Assert.NotEmpty(Stocked(Content(Armed), []).Execute(new ConfigureResearchProject(0, "SHELLS", 1)).Events.OfType<CampaignActionBlocked>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASaleFromFullStoresCountsWhatIsOwedAgainstWhatACraftHolds(bool arriving)
    {
        // SellState adds the stores, the crafts and the arrivals, whatever their sign, and cleanUpContainer takes the sold from all three.
        var content = Content(Armed);
        var snapshot = Stocked(content, arriving ? [] : new() { ["SHELLS"] = -5 }, WithShip(state => state with
        {
            Status = "STR_READY",
            Items = arriving ? new Dictionary<string, int> { ["BULKY"] = 100_000 } : new Dictionary<string, int> { ["SHELLS"] = 10, ["BULKY"] = 100_000 },
        })).Capture();
        // The same where both numbers are on their way.
        if (arriving) snapshot = snapshot with
        {
            Bases = [snapshot.Bases[0] with
            { Transfers = [new(1, 5, CampaignTransferKind.Item, "SHELLS", -5), new(2, 5, CampaignTransferKind.Item, "SHELLS", 10)] }, .. snapshot.Bases.Skip(1)],
        };
        var campaign = CampaignState.Restore(snapshot with { Options = snapshot.Options with { StorageLimitsEnforced = true } }, content, new SplitMix64RandomSource(17));
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(new PrepareLogisticsQuote(0, LogisticsOperation.Sell)).Events)).Quote;
        var row = Assert.Single(quote.Rows, static row => row.RuleId == "SHELLS");
        Assert.Equal((5, 5), (row.Owned, row.MaximumQuantity));
        var bulky = Assert.Single(quote.Rows, static row => row.RuleId == "BULKY");
        Assert.Empty(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 5), new(bulky.Id, 100_000)])).Events.OfType<CampaignActionBlocked>());
        Assert.DoesNotContain("SHELLS", campaign.Capture().Bases[0].Items.Keys);
        Assert.DoesNotContain("SHELLS", Ship(campaign).Items.Keys);
        Assert.Empty(campaign.Capture().Bases[0].Transfers);
    }
}
