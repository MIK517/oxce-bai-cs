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
}
