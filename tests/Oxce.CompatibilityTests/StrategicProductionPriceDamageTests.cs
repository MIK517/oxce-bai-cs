using Oxce.TestSupport;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed partial class StrategicProductionPriceMetadataTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CurrentBuyPricesComposeNativeMetadataAndEventOrderWithoutMutation(bool global)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-detection-damage");
        var native = TestFixtures.Rows(oracle.RootElement, "conversionRows")
            .Single(row => row[0].GetInt32() == 20 && row[1].GetInt32() == 39)[2][3].GetInt32();
        var code = "var ptr RuleDamageType damage; var ptre RandomState random null; var ptr Time time; var int value; var int power; " +
            "geoscape_game.getTime time; time.getSecond value; if neq value 55; set cost_current 3; return cost_current; end; " +
            "item_rule.getTag value Tag.PRICE_BUY_TAG; if neq value -7; set cost_current 3; return cost_current; end; " +
            "item_rule.getPower power; item_rule.getDamageType damage; damage.getRandomDamage value power random; " +
            "if neq value 0; set cost_current 3; return cost_current; end; damage.getDamageToHealth value power; " +
            $"if neq value {native}; set cost_current 3; return cost_current; end; add cost_current value; return;";
        var events = global ? "" : "scripts:\n  buyCostItem:\n" +
            "    - {new: price-buy-before, offset: -1, code: 'add cost_current 1; return;'}\n" +
            "    - {new: price-buy-after, offset: 1, code: 'div cost_current 3; return;'}\n";
        var content = Load(global, code, "costBuy: 7\npower: 39\ndamageAlter: {ToHealth: 0.5}\ntags: {PRICE_BUY_TAG: -7}",
            extraExtended: "tags:\n  RuleItem: {PRICE_BUY_TAG: int}\n" + events, buying: true);
        var campaign = Reload(content, Create(content, snapshot => PriceStock(snapshot) with { Funds = [10_000] }), 81, "price-buy-before.sav");
        var before = campaign.Capture();
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(
            new PrepareLogisticsQuote(before.Bases[0].Id, LogisticsOperation.Purchase)).Events)).Quote;
        var row = Assert.Single(quote.Rows, row => row.RuleId == "PRICE_META_ITEM");
        Assert.Equal(global ? 7 + native : (8 + native) / 3, row.UnitCost);
        Assert.Null(row.UnavailableReason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        // The purchase is charged the scripted price the quote showed.
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)])).Events));
        Assert.Equal(before.Funds[^1] - row.UnitCost, campaign.Capture().Funds[^1]);
        Reload(content, campaign, 81, "price-buy-after.sav");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NullRandomDamagePreservesNativeShortCircuitAndCurrentPricePurity(bool global)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-detection-damage");
        var rows = TestFixtures.Rows(oracle.RootElement, "nullRandomDamage");
        Assert.Equal(0, oracle.RootElement.GetProperty("unusedRandomCalls").GetInt32());
        var code = "var ptr RuleDamageType damage; var ptr RuleDamageType absent null; var ptre RandomState random null; " +
            "var ptre RandomState copy; var int value; set copy random; item_rule.getDamageType damage; " +
            $"damage.getRandomDamage value 2147483647 copy; if neq value {rows[0].GetInt32()}; set cost_current 3; return cost_current; end; " +
            $"absent.getRandomDamage value -2147483648 random; if neq value {rows[1].GetInt32()}; set cost_current 3; return cost_current; end; " +
            $"absent.getRandomDamage value cost_current copy; if neq value {rows[2].GetInt32()}; set cost_current 3; return cost_current; end; return 7;";
        var content = Load(global, code, "damageAlter: {ToHealth: 1e100}");
        var campaign = Reload(content, Create(content, PriceStock), 81, "price-null-random-before.sav");
        var before = campaign.Capture();
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(
            new PrepareLogisticsQuote(before.Bases[0].Id, LogisticsOperation.Sell)).Events)).Quote;
        var row = Assert.Single(quote.Rows, row => row.RuleId == "PRICE_META_ITEM");
        Assert.Equal(7, row.UnitCost);
        Assert.Null(row.UnavailableReason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        AdvanceUnblocked(campaign, 1);
        var constant = Create(Load(global, "return 7;", "damageAlter: {ToHealth: 1e100}"), PriceStock);
        AdvanceUnblocked(constant, 1);
        Assert.Equal(constant.Capture().RandomState, campaign.Capture().RandomState);
        Assert.Equal(7, campaign.Capture().Funds[^1]);
        Reload(content, campaign, 81, "price-null-random-after.sav");
    }

    private static CampaignSnapshot PriceStock(CampaignSnapshot snapshot) => snapshot with
    {
        Bases = [snapshot.Bases[0] with
        {
            Items = new Dictionary<string, int>(snapshot.Bases[0].Items, StringComparer.Ordinal) { ["PRICE_META_ITEM"] = 1 },
        }],
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStepBoundRefusesAPurchaseWithNothingChanged(bool global)
    {
        var content = Load(global, "loop var i 2147483647; add cost_current 0; end; return;", buying: true);
        var campaign = Reload(content, Create(content, snapshot => PriceStock(snapshot) with { Funds = [10_000] }), 81, "price-buy-bound-before.sav");
        var before = campaign.Capture();
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(
            new PrepareLogisticsQuote(before.Bases[0].Id, LogisticsOperation.Purchase)).Events)).Quote;
        var row = Assert.Single(quote.Rows, row => row.RuleId == "PRICE_META_ITEM");
        Assert.Contains("limit", row.UnavailableReason!);
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)])).Events));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStepBoundRefusesTheQuoteTheSaleAndTheTickWithNothingChanged(bool global)
    {
        // The reference has no bound on a script; the port does, and a case it cannot run is refused before anything changes.
        TestFixtures.LoadVerifiedManifest("strategic-detection-damage");
        var content = Load(global, "loop var i 2147483647; add cost_current 0; end; return;");
        var campaign = Reload(content, Create(content, PriceStock), 81, "price-budget-before.sav");
        var before = campaign.Capture();
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(
            new PrepareLogisticsQuote(before.Bases[0].Id, LogisticsOperation.Sell)).Events)).Quote;
        var row = Assert.Single(quote.Rows, row => row.RuleId == "PRICE_META_ITEM");
        Assert.Contains("limit", row.UnavailableReason!);
        Assert.Equal(0, row.MaximumQuantity);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)])).Events));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Equal(0, Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount);
        Assert.Contains("limit", Assert.IsType<CampaignActionBlocked>(result.Events[^1]).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AZeroDivisorEndsThePriceScriptWithItsRegistersStandingInTheQuoteTheSaleAndTheTick(bool global)
    {
        // Script.cpp's executeBase logs the invalid operation and returns: the chain goes on and the output is read as it stands.
        TestFixtures.LoadVerifiedManifest("strategic-detection-damage");
        var content = Load(global, "add cost_current 5; div cost_current 0; add cost_current 100; return;");
        var campaign = Reload(content, Create(content, PriceStock), 81, "price-zero-divisor-before.sav");
        var before = campaign.Capture();
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(
            new PrepareLogisticsQuote(before.Bases[0].Id, LogisticsOperation.Sell)).Events)).Quote;
        var row = Assert.Single(quote.Rows, row => row.RuleId == "PRICE_META_ITEM");
        Assert.Null(row.UnavailableReason);
        Assert.Equal(12, row.UnitCost);
        var sold = Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)])).Events));
        Assert.Equal(before.Funds[^1] + 12, campaign.Capture().Funds[^1]);
        AssertPrice(content, 12);
    }

    private static readonly string[] PriceDamageReaders =
        ["getDamageToArmorPre", "getDamageToArmor", "getDamageToEnergy", "getDamageToHealth",
         "getDamageToItem", "getDamageToMana", "getDamageToMorale", "getDamageToStun",
         "getDamageToTile", "getDamageToTime", "getDamageToWound"];

    private const string PriceCustomDamage = """
        damageAlter:
          ToArmorPre: -0.125
          ToArmor: 0.375
          ToEnergy: -1.125
          ToHealth: 0.5
          ToItem: 1.25
          ToMana: -0.75
          ToMorale: 2.125
          ToStun: 0.025
          ToTile: -0.01
          ToTime: 0.1
          ToWound: 0.33333333
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PriceDamageConversionsPreserveNativeFloatTruncationAndNulls(bool global)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-detection-damage");
        var nulls = TestFixtures.Rows(oracle.RootElement, "nullConversions");
        Assert.Equal(PriceDamageReaders.Length, nulls.Length);
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "conversionRows"))
        {
            var type = row[0].GetInt32();
            var fields = type == 20 ? PriceCustomDamage : type == -1 ? "" : $"damageType: {type}";
            var code = "var ptr RuleDamageType damage; var ptr RuleDamageType absent null; var ptr RuleDamageType copy; " +
                $"var int power {row[1].GetInt32()}; var int value; item_rule.getDamageType damage; set copy damage; ";
            Assert.Equal(PriceDamageReaders.Length, row[2].GetArrayLength());
            for (var index = 0; index < PriceDamageReaders.Length; index++)
                code += $"copy.{PriceDamageReaders[index]} value power; if neq value {row[2][index].GetInt32()}; set cost_current 3; return cost_current; end; " +
                    $"absent.{PriceDamageReaders[index]} value 2147483647; if neq value {nulls[index].GetInt32()}; set cost_current 3; return cost_current; end; ";
            AssertPrice(Load(global, code + "return 7;", fields));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PriceArmorPercentAndFloatBoundaryOutputsMatchNative(bool global)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-detection-damage");
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "armorPercent"))
            AssertPrice(Load(global, "var ptr RuleDamageType damage; var int value; item_rule.getDamageType damage; " +
                "damage.getArmorEffectiveness value; return value;", $"damageAlter: {{ArmorEffectiveness: {row[0].GetRawText()}}}"), row[1].GetInt32());
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "floatBoundaries"))
            AssertPrice(Load(global, "var ptr RuleDamageType damage; var int value; item_rule.getDamageType damage; " +
                $"damage.getDamageToHealth value {row[0].GetInt32()}; return value;", $"damageAlter: {{ToHealth: {row[1].GetRawText()}}}"), row[2].GetInt32());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PriceDamageConversionsThatDoNotFitAnIntReadAsX86ConvertsThem(bool global)
    {
        TestFixtures.LoadVerifiedManifest("strategic-detection-damage");
        foreach (var (method, fields, power) in new[]
        {
            ("getDamageToHealth", "ToHealth: 1", "2147483647"),
            ("getDamageToHealth", "ToHealth: 1e100", "1"),
            ("getArmorEffectiveness", "ArmorEffectiveness: 1e100", ""),
            ("getDamageToHealth", "ToHealth: -2", "2147483647"),
        })
        {
            // The float that does not fit reads as the lowest int and the price goes on; a value in range is untouched.
            var code = "var ptr RuleDamageType damage; var int value; var int lowest -2147483647; item_rule.getDamageType damage; " +
                $"damage.{method} value {power}; sub lowest 1; if eq value lowest; return 7; end; return 3;";
            AssertPrice(Load(global, code, $"damageAlter: {{{fields}}}"));
        }
        AssertPrice(Load(global, "var ptr RuleDamageType damage; var int value; item_rule.getDamageType damage; " +
            "damage.getDamageToHealth value 100; if eq value 50; return 7; end; return 3;", "damageAlter: {ToHealth: 0.5}"));
    }

    [Fact]
    public void PriceRandomDamageReadsZeroWithoutAProfileOrAStateAndRefusesWithBoth()
    {
        // A state exists only through GeoscapeGame.getRandomState, which no strategic script can reach: the refusal is the helper's.
        Assert.Equal(0, WorldDetectionDamageQueries.RandomDamage("Price", null, new object()));
        Assert.Equal(0, WorldDetectionDamageQueries.RandomDamage("Price", new object(), null));
        Assert.Equal(0, WorldDetectionDamageQueries.RandomDamage("Price", null, null));
        Assert.Equal("Price random damage requires a null profile or null state.",
            Assert.Throws<UnsupportedTickException>(() => WorldDetectionDamageQueries.RandomDamage("Price", new object(), new object())).Reason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DamageProfileIdentityAndClassificationMatchNativePriceQueries(bool global)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-detection-damage");
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "rows"))
        {
            var type = row[0].GetInt32();
            var code = "var ptr RuleItem other; var ptr RuleItem absent null; var ptr RuleDamageType damage; " +
                "var ptr RuleDamageType same; var ptr RuleDamageType melee; var ptr RuleDamageType different; var ptr RuleDamageType missing; " +
                "var int value; rules.getRuleItem other \"PRICE_OTHER_DAMAGE\"; " +
                "item_rule.getDamageType damage; item_rule.getDamageType same; item_rule.getMeleeDamageType melee; " +
                "other.getDamageType different; absent.getDamageType missing; " +
                "if neq damage same; set cost_current 3; return cost_current; end; if eq damage melee; set cost_current 3; return cost_current; end; " +
                "if eq damage different; set cost_current 3; return cost_current; end; if neq missing null; set cost_current 3; return cost_current; end; ";
            foreach (var (method, index) in new[] { ("getRandomType", 2), ("getResistType", 3), ("isDirect", 4), ("isAreaOfEffect", 5), ("getArmorIgnore", 6) })
                code += $"damage.{method} value; if neq value {row[index].GetInt32()}; set cost_current 3; return cost_current; end; " +
                    $"missing.{method} value; if neq value 0; set cost_current 3; return cost_current; end; ";
            code += $"item_rule.isSingleTarget value; if neq value {row[8].GetInt32()}; set cost_current 3; return cost_current; end; return 7;";
            AssertPrice(Load(global, code, type == -1 ? "" : $"damageType: {type}", extraItems: "- {type: PRICE_OTHER_DAMAGE}"));
        }
    }
}
