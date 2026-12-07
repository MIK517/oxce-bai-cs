using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The production summary's sale (<c>ProductionCompleteState::lstSummaryClick</c>, <c>ProductionCompleteState.cpp:215-240</c>):
/// what a production's random outputs gave is sold at the item's adjusted sell cost, up to what the summary still offers
/// and the stores still hold, and only while that summary is open (until time moves on).
/// </summary>
public sealed class StrategicRandomProductionSaleTests
{
    private const int Stock = 7;
    private const int Offered = 4;
    private const int OfferedByB = 3;
    private const int Held = Stock + Offered;

    [Fact]
    public void SellsTheRequestedQuantityAtTheAdjustedSellCost()
    {
        var campaign = Campaign(Load(""));
        var before = campaign.Capture();
        var unit = SellRows(campaign).Single(row => row.RuleId == "SALE_ITEM").UnitCost;

        var sold = Assert.IsType<RandomProducedItemsSold>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(before.Bases[0].Id, "SALE_PRODUCT", 0, "SALE_ITEM", 3)).Events));

        var after = campaign.Capture();
        Assert.Equal((3, 3L * unit), (sold.Quantity, sold.Proceeds));
        Assert.Equal(Held - 3, after.Bases[0].Items["SALE_ITEM"]);
        Assert.Equal(before.Funds[^1] + 3L * unit, after.Funds[^1]);
        Assert.Equal(before.Incomes[^1] + 3L * unit, after.Incomes[^1]);
        // The summary shrinks as it sells: one is left of the four it offered.
        var rest = Assert.IsType<RandomProducedItemsSold>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(before.Bases[0].Id, "SALE_PRODUCT", 0, "SALE_ITEM", 3)).Events));
        Assert.Equal(1, rest.Quantity);
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(before.Bases[0].Id, "SALE_PRODUCT", 0, "SALE_ITEM", 1)).Events));
    }

    [Fact]
    public void RefusesWhatNoOpenSummaryOffers()
    {
        var campaign = Campaign(Load(""));
        var before = campaign.Capture();
        // An item no summary lists (the production's fixed SUPPLY of zero is listed, as the reference records it, and sells nothing).
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(before.Bases[0].Id, "SALE_PRODUCT", 0, "BULKY", 1)).Events));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        // The summary is closed before time moves on: nothing is offered after the next advance.
        AdvanceOne(campaign);
        var closed = campaign.Capture();
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(closed.Bases[0].Id, "SALE_PRODUCT", 0, "SALE_ITEM", 1)).Events));
        Assert.Equivalent(closed, campaign.Capture(), strict: true);
        // A base that does not exist is an argument error, as for the other commands.
        Assert.Throws<ArgumentException>(() => campaign.Execute(new SellRandomProducedItems(9999, "SALE_PRODUCT", 0, "SALE_ITEM", 1)));
    }

    [Fact]
    public void AProductionThatSellsItsFixedOutputsStillOffersItsRandomOnes()
    {
        // Production::step records the random outputs whether or not the fixed ones are sold.
        var campaign = Campaign(Load(""), sell: true);
        Assert.IsType<RandomProducedItemsSold>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(campaign.Capture().Bases[0].Id, "SALE_PRODUCT", 0, "SALE_ITEM", 1)).Events));
    }

    [Fact]
    public void SellsOnlyWhatTheStoresStillHold()
    {
        var campaign = Campaign(Load(""));
        var baseId = campaign.Capture().Bases[0].Id;
        var row = SellRows(campaign).Single(row => row.RuleId == "SALE_ITEM");
        var unit = row.UnitCost;
        // All but two are sold or disposed of in the meantime.
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(
            new PrepareLogisticsQuote(baseId, LogisticsOperation.Sell)).Events)).Quote;
        Assert.IsType<LogisticsOrderCompleted>(campaign.Execute(
            new SubmitLogisticsOrder(quote.Id, [new LogisticsSelection(row.Id, Held - 2)])).Events[0]);
        var sold = Assert.IsType<RandomProducedItemsSold>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "SALE_PRODUCT", 0, "SALE_ITEM", Held + 5)).Events));
        Assert.Equal((2, 2L * unit), (sold.Quantity, sold.Proceeds));
        Assert.DoesNotContain("SALE_ITEM", campaign.Capture().Bases[0].Items.Where(pair => pair.Value > 0).Select(pair => pair.Key));
        // Nothing is left in the stores: the reference sells nothing and changes nothing (two of the offer remain).
        var before = campaign.Capture();
        Assert.Empty(campaign.Execute(new SellRandomProducedItems(before.Bases[0].Id, "SALE_PRODUCT", 0, "SALE_ITEM", 1)).Events);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void AnItemNoSummaryListsAndANegativeQuantityChangeNothing()
    {
        var campaign = Campaign(Load(""));
        var before = campaign.Capture();
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(before.Bases[0].Id, "SALE_PRODUCT", 0, "NO_SUCH_ITEM", 1)).Events));
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(before.Bases[0].Id, "SALE_PRODUCT", 0, "SALE_ITEM", -1)).Events));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void EachProductionThatEndedOffersItsOwnRandomOutputs()
    {
        // Both productions of the base end in this advance, each opening its own summary window (ProductionCompleteState keeps
        // its own _randomProductionInfo and _index): a sale draws only on the offer of the production it names.
        var campaign = Campaign(Load(""), second: true);
        var baseId = campaign.Capture().Bases[0].Id;
        var unit = SellRows(campaign).Single(row => row.RuleId == "SALE_ITEM").UnitCost;
        Assert.Equal(Stock + Offered + OfferedByB, campaign.Capture().Bases[0].Items["SALE_ITEM"]);

        var first = Assert.IsType<RandomProducedItemsSold>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "SALE_PRODUCT", 0, "SALE_ITEM", 100)).Events));
        Assert.Equal(("SALE_PRODUCT", Offered, (long)Offered * unit), (first.ProductionRuleId, first.Quantity, first.Proceeds));
        // The first production's offer is spent; the second one's is whole, though the stores hold more than it offers.
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "SALE_PRODUCT", 0, "SALE_ITEM", 1)).Events));
        var second = Assert.IsType<RandomProducedItemsSold>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "SALE_PRODUCT_B", 1, "SALE_ITEM", 100)).Events));
        Assert.Equal(("SALE_PRODUCT_B", OfferedByB), (second.ProductionRuleId, second.Quantity));
        Assert.Equal(Stock, campaign.Capture().Bases[0].Items["SALE_ITEM"]);
        // A production that did not end offers nothing.
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "NO_SUCH_PRODUCT", 0, "SALE_ITEM", 1)).Events));
    }

    [Fact]
    public void AProjectIsNamedByItsPlaceInTheBasesList()
    {
        // One window per finished project: a sale names the project by rule and by its place in the list as the advance found
        // it, and sells the output of that project alone, keeping the other project's output in the stores. (A base cannot hold
        // two projects of one rule: the load refuses it, so the place is what names a project among different rules.)
        var campaign = Campaign(Load(""), second: true);
        var baseId = campaign.Capture().Bases[0].Id;
        var unit = SellRows(campaign).Single(row => row.RuleId == "SALE_ITEM").UnitCost;

        // The place and the rule must agree with the project that ended there.
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "SALE_PRODUCT_B", 0, "SALE_ITEM", 1)).Events));
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "SALE_PRODUCT", 1, "SALE_ITEM", 1)).Events));
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "SALE_PRODUCT", 2, "SALE_ITEM", 1)).Events));
        // Sell the second project's output and keep the first project's.
        var sold = Assert.IsType<RandomProducedItemsSold>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "SALE_PRODUCT_B", 1, "SALE_ITEM", 100)).Events));
        Assert.Equal((1, OfferedByB, (long)OfferedByB * unit), (sold.ProjectIndex, sold.Quantity, sold.Proceeds));
        Assert.Equal(Stock + Offered, campaign.Capture().Bases[0].Items["SALE_ITEM"]);
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "SALE_PRODUCT_B", 1, "SALE_ITEM", 1)).Events));
        // The first project's window still offers its own, and what is not sold stays in storage.
        var kept = Assert.IsType<RandomProducedItemsSold>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "SALE_PRODUCT", 0, "SALE_ITEM", 1)).Events));
        Assert.Equal((0, 1), (kept.ProjectIndex, kept.Quantity));
        Assert.Equal(Stock + Offered - 1, campaign.Capture().Bases[0].Items["SALE_ITEM"]);
    }

    [Fact]
    public void AScriptedSellCostPricesTheSale()
    {
        var plain = Campaign(Load(""));
        var scripted = Campaign(Load("add cost_current 11; return cost_current;"));
        var unit = SellRows(plain).Single(row => row.RuleId == "SALE_ITEM").UnitCost;
        var sold = Assert.IsType<RandomProducedItemsSold>(Assert.Single(scripted.Execute(
            new SellRandomProducedItems(scripted.Capture().Bases[0].Id, "SALE_PRODUCT", 0, "SALE_ITEM", 2)).Events));
        Assert.Equal(2L * (unit + 11), sold.Proceeds);
    }

    [Fact]
    public void AnUnsupportedPriceBindingRefusesTheSaleBeforeItsFirstChange()
    {
        var campaign = Campaign(Load("var ptr RuleArmor armor null; var int value; armor.getArmor value 0; return cost_current;"));
        var before = campaign.Capture();
        var blocked = Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(before.Bases[0].Id, "SALE_PRODUCT", 0, "SALE_ITEM", 2)).Events));
        Assert.Equal("Price script requires unsupported binding RuleArmor.getArmor.", blocked.Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void AScriptTheTickCannotRunRefusesTheSaleBeforeItsFirstChange()
    {
        var campaign = Campaign(Load("loop var i 2147483647; add cost_current 0; end; return cost_current;"));
        var before = campaign.Capture();
        var blocked = Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(before.Bases[0].Id, "SALE_PRODUCT", 0, "SALE_ITEM", 2)).Events));
        Assert.StartsWith("Price script failed: ", blocked.Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void TheOffersOfAPromotedTickSurviveItsAdoption()
    {
        // A production that sells an item with a sell price script marks its tick, which runs on a shadow whose offers the
        // campaign adopts with the rest of the state.
        var ticks = CampaignState.PromotedTicks;
        var campaign = Campaign(Load("add cost_current 11; return cost_current;", sold: true), sell: true);
        Assert.Equal(ticks + 1, CampaignState.PromotedTicks);
        var baseId = campaign.Capture().Bases[0].Id;
        var sold = Assert.IsType<RandomProducedItemsSold>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "SALE_PRODUCT", 0, "SALE_ITEM", 3)).Events));
        Assert.Equal(3, sold.Quantity);
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "SALE_PRODUCT", 1, "SALE_ITEM", 1)).Events));
        Assert.Equal(1, Assert.IsType<RandomProducedItemsSold>(Assert.Single(campaign.Execute(
            new SellRandomProducedItems(baseId, "SALE_PRODUCT", 0, "SALE_ITEM", 9)).Events)).Quantity);
    }

    [Fact]
    public void ABaseWithTwoProjectsOfOneRuleIsRefusedAtLoad()
    {
        // The reference loads such a save and plays both projects (Base::load has no duplicate check); the port refuses it.
        var content = Load("");
        var snapshot = CreateSnapshot(content, "Duplicate production");
        var project = new ProductionSnapshot("SALE_PRODUCT", 1, 0, 1, false, false, false, new Dictionary<string, int>());
        var duplicated = snapshot with { Bases = [snapshot.Bases[0] with { Productions = [project, project with { Assigned = 2 }] }] };
        Assert.Equal("A base cannot contain duplicate production projects.", Assert.Throws<InvalidDataException>(
            () => CampaignState.Restore(duplicated, content, new SplitMix64RandomSource(7))).Message);
    }

    private static RuntimeContent Load(string code, bool sold = false) =>
        StrategicReadinessTestContent.Load(["strategic-world.rul"], extraRules:
            "items:\n  - type: SALE_ITEM\n    costSell: 100\n" +
            (code.Length == 0 ? "" : $"    scripts:\n      sellCostItem: |\n        {code}\n") +
            $"manufacture:\n  - {{name: SALE_PRODUCT, time: 1, producedItems: {{{(sold ? "SALE_ITEM: 1" : "SUPPLY: 0")}}}, randomProducedItems: [[1, {{SALE_ITEM: {Offered}}}]]}}\n" +
            $"  - {{name: SALE_PRODUCT_B, time: 1, producedItems: {{SUPPLY: 0}}, randomProducedItems: [[1, {{SALE_ITEM: {OfferedByB}}}]]}}\n" +
            "facilities:\n  - {type: SALE_WORKSHOP, mapName: LOGISTICS, workshops: 2}\n");

    /// <summary>A base holding seven of the item whose production's last unit completes in the hour that is advanced here.</summary>
    private static CampaignState Campaign(RuntimeContent content, bool sell = false, bool second = false)
    {
        var snapshot = CreateSnapshot(content, "Random production sale");
        var baseState = snapshot.Bases[0];
        snapshot = snapshot with
        {
            Time = new(1, 1, 1, 1999, 1, 59, 55),
            Bases = [baseState with
            {
                Items = new Dictionary<string, int>(baseState.Items) { ["SALE_ITEM"] = Stock },
                Facilities = [.. baseState.Facilities, new("SALE_WORKSHOP", 1, 1, 0, 0, false, false, false)],
                Productions = second
                    ? [new("SALE_PRODUCT", 1, 0, 1, false, sell, false, new Dictionary<string, int>()),
                        new("SALE_PRODUCT_B", 1, 0, 1, false, false, false, new Dictionary<string, int>())]
                    : [new("SALE_PRODUCT", 1, 0, 1, false, sell, false, new Dictionary<string, int>())],
            }],
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7));
        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
        Assert.Equal(1, Assert.IsType<CampaignTimeAdvanced>(events[0]).Summary.OneHour);
        Assert.All(events.OfType<CampaignProductionProgress>(), progress => Assert.Equal("STR_PRODUCTION_COMPLETE", progress.StopReason));
        return campaign;
    }

    private static LogisticsRow[] SellRows(CampaignState campaign)
    {
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(
            new PrepareLogisticsQuote(campaign.Capture().Bases[0].Id, LogisticsOperation.Sell)).Events)).Quote;
        return [.. quote.Rows];
    }
}
