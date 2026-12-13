using System.Reflection;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Oxce.Scripting.Api;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Price invocation setup is cached per item and parser. Repeated prices, refusals and the
/// script/event failure wording must not depend on whether the setup was already built.
/// </summary>
public sealed class StrategicPriceInvocationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepeatedQuotesReuseSetupWithIdenticalResults(bool global)
    {
        var content = Load(global, "var int count; loop var country geoscape_game.getCountries.list; add count 1; end; " +
            "add cost_current count; add cost_current 5; return cost_current;");
        var campaign = Campaign(content);
        var first = PriceRows(campaign);
        var second = PriceRows(campaign);
        Assert.Equal(first, second);
        Assert.All(first.Where(row => row.RuleId != "PRICE_CACHE_PLAIN" || global), row => Assert.Null(row.UnavailableReason));
        // The unscripted item keeps its adjusted price unless the global event applies to it too.
        var plain = first.Single(row => row.RuleId == "PRICE_CACHE_PLAIN");
        var scripted = first.Single(row => row.RuleId == "PRICE_CACHE_A");
        Assert.Equal(global, plain.UnitCost == scripted.UnitCost);
        Assert.Equal(first.Single(row => row.RuleId == "PRICE_CACHE_B").UnitCost, scripted.UnitCost);
    }

    [Fact]
    public void ModOffsetBindingsRunInAPriceScriptAsTheBattleScriptsRunThem()
    {
        // The content has no shared sprite set, so the index moves by the named mod's offset (a mod no list names is added as it stands).
        var content = Load(false, "var int moved 5; rules.getSpriteOffsetBasebits moved 1000; set cost_current moved; return cost_current;");
        var row = PriceRows(Campaign(content)).Single(row => row.RuleId == "PRICE_CACHE_A");
        Assert.Null(row.UnavailableReason);
        Assert.Equal(1005, row.UnitCost);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMissingInventoryRoleIsRefusedEveryTime(bool global)
    {
        // The content has no right hand: Mod::getInventoryRightHand dereferences the missing rule, the port refuses the price (ADR 0045).
        var content = Load(global, "var ptr RuleInventory hand; rules.getRuleInventoryRightHand hand; return cost_current;");
        var campaign = Campaign(content);
        for (var attempt = 0; attempt < 2; attempt++)
            Assert.Equal("Price script requires missing inventory STR_RIGHT_HAND.",
                PriceRows(campaign).Single(row => row.RuleId == "PRICE_CACHE_A").UnavailableReason);
    }

    [Fact]
    public void EveryBindingAPriceOrCountryScriptCanCallRuns()
    {
        // Branch audit X-H1: the price and country host had no provider for the armor's side and links, the battle's game and tile (a null local)
        // nor an editable local's bindings (a const parser's `var ptre` local is null); the reference runs them all.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"]);
        var campaign = Campaign(content);
        var supported = typeof(CampaignState).GetMethod("PriceBindingSupported", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var catalog = ReferenceScriptApiCatalog.Instance;
        foreach (var parser in new[] { "buyCostItem", "sellCostItem", "newMonthCountry" })
        {
            var bindings = catalog.Bindings.Where(binding => binding.ParserGroups.Contains(parser)).ToArray();
            Assert.Equal(256, bindings.Length);
            Assert.Empty(bindings.Where(binding => !(bool)supported.Invoke(campaign, [binding])!).Select(static binding => binding.Name));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArmorSidesAndLinksAndNullLocalsAnswerAsTheReference(bool global)
    {
        // Armor::getArmor and its links, a null BattleGame and Tile, Position arithmetic and an editable null local's random state and tag.
        string Check(string call, int expected) => $"{call}; if neq value {expected}; return 1; end; ";
        var code = "var ptr RuleArmor armor; var ptr RuleItem item; var ptr RuleItem expected; var ptr RuleResearch research; var int value; " +
            "var ptr BattleGame battle; var ptr Tile tile; var ptre GeoscapeGame game; var ptre RandomState random; var Position at; " +
            "rules.getRuleArmor armor \"PRICE_ARMOR\"; " +
            Check("armor.getArmor value 0", 11) + Check("armor.getArmor value 2", 12) + Check("armor.getArmor value 6", 0) +
            "armor.getCorpseGeoscape item; rules.getRuleItem expected \"PRICE_CACHE_B\"; if neq item expected; return 2; end; " +
            "armor.getCorpseBattlescape item 1; rules.getRuleItem expected \"PRICE_CACHE_PLAIN\"; if neq item expected; return 3; end; " +
            "armor.getCorpseBattlescape item 4; if neq item null; return 4; end; " +
            "armor.getRequiredResearch research; research.getPoints value; if neq value 7; return 5; end; " +
            "set value 9; battle.getTurn value; if neq value 0; return 6; end; battle.getTile tile 0 0 0; if neq tile null; return 7; end; " +
            "set value 9; tile.getDistanceTile value tile; if neq value -1; return 8; end; " +
            "game.getRandomState random; set value 100; random.randomChance value; if neq value 0; return 9; end; " +
            "set at 1 2 3; at.addY 5; at.getY value; if neq value 7; return 10; end; " +
            "set cost_current 4242; return cost_current;";
        var armor = "armors:\n  - type: PRICE_ARMOR\n    size: 2\n    corpseBattle: [PRICE_CACHE_A, PRICE_CACHE_PLAIN, PRICE_CACHE_A, PRICE_CACHE_A]\n    corpseGeo: PRICE_CACHE_B\n" +
            "    loftempsSet: [0, 0, 0, 0]\n    requires: PRICE_ARMOR_TOPIC\n    frontArmor: 11\n    sideArmor: 12\n" +
            "research:\n  - name: PRICE_ARMOR_TOPIC\n    cost: 1\n    points: 7\n";
        var row = PriceRows(Campaign(Load(global, code, armor))).Single(row => row.RuleId == "PRICE_CACHE_A");
        Assert.Null(row.UnavailableReason);
        Assert.Equal(4242, row.UnitCost);
    }

    [Theory]
    [InlineData(false, "Price script failed: ")]
    [InlineData(true, "Price event failed: ")]
    public void FailureWordingFollowsTheInvocationKind(bool global, string prefix)
    {
        // The step bound is the failure left: a zero divisor ends the program and the price goes on (the reference's error rule).
        var content = Load(global, "loop var i 2147483647; add cost_current 0; end; return cost_current;");
        var campaign = Campaign(content);
        for (var attempt = 0; attempt < 2; attempt++)
            Assert.StartsWith(prefix, PriceRows(campaign).Single(row => row.RuleId == "PRICE_CACHE_B").UnavailableReason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AZeroDivisorEndsTheProgramAndTheQuoteKeepsItsRegisters(bool global)
    {
        var baseline = PriceRows(Campaign(Load(global, "return cost_current;"))).Single(row => row.RuleId == "PRICE_CACHE_B");
        var content = Load(global, "add cost_current 5; div cost_current 0; add cost_current 100; return cost_current;");
        var row = PriceRows(Campaign(content)).Single(row => row.RuleId == "PRICE_CACHE_B");
        Assert.Null(row.UnavailableReason);
        Assert.Equal(baseline.UnitCost + 5, row.UnitCost);
    }

    private static RuntimeContent Load(bool global, string code, string extra = "")
    {
        var script = $"    scripts:\n      buyCostItem: |\n        {code}\n";
        var rules = "items:\n" +
            "  - type: PRICE_CACHE_A\n    costBuy: 10\n" + (global ? "" : script) +
            "  - type: PRICE_CACHE_B\n    costBuy: 10\n" + (global ? "" : script) +
            "  - type: PRICE_CACHE_PLAIN\n    costBuy: 10\n" +
            (global ? $"extended:\n  scripts:\n    buyCostItem:\n      - new: price-cache\n        offset: 1\n        code: |\n          {code}\n" : "");
        return StrategicReadinessTestContent.Load(["strategic-world.rul"], extraRules: rules + extra);
    }

    private static CampaignState Campaign(RuntimeContent content) =>
        CampaignState.Restore(CreateSnapshot(content, "Price invocation cache"), content, new SplitMix64RandomSource(7));

    private static LogisticsRow[] PriceRows(CampaignState campaign)
    {
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(
            new PrepareLogisticsQuote(campaign.Capture().Bases[0].Id, LogisticsOperation.Purchase)).Events)).Quote;
        return [.. quote.Rows.Where(row => row.RuleId.StartsWith("PRICE_CACHE_", StringComparison.Ordinal))];
    }
}
