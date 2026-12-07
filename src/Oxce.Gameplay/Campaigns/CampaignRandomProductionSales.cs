namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// The production summary's sale (<c>ProductionCompleteState::lstSummaryClick</c>, <c>ProductionCompleteState.cpp:215-240</c>):
/// sells up to <paramref name="Quantity"/> of an item a production's random outputs gave, at the item's adjusted sell cost.
/// Only what the summary of a production that ended in this advance of time still offers can be sold (the reference's window
/// holds a copy of the production's list and shrinks it as it sells, and it is closed before time moves on). Each production
/// that ended opens its own window, so the offer is the project's, not the base's or the rule's: projects of one base that
/// ended in the same advance, even of the same rule, do not draw on each other's offers. A project is named by its rule
/// (<paramref name="ProductionRuleId"/>) and its place in the base's production list (<paramref name="ProjectIndex"/>,
/// from zero) as that list stood before the advance removed the finished projects.
/// </summary>
public sealed record SellRandomProducedItems(int BaseId, string ProductionRuleId, int ProjectIndex, string ItemId, int Quantity) : ICampaignCommand;

public sealed record RandomProducedItemsSold(int BaseId, string ProductionRuleId, int ProjectIndex, string ItemId, int Quantity, long Proceeds) : ICampaignEvent;

public sealed partial class CampaignState
{
    /// <summary>The quantities the open summaries offer, by base, project and item. Not saved: the window is not either.</summary>
    private Dictionary<(int BaseId, string RuleId, int Project, string ItemId), long> _randomSaleRights = [];

    /// <summary>A project that ended opens its summary, in the reference only when its rule has random outputs.</summary>
    private void OfferRandomProduction(BaseState owner, ProductionState production, int project)
    {
        if (_content.RuntimeRules.Manufacture[production.Rule].Value.RandomProducedItems.Count == 0) return;
        foreach (var pair in production.RandomProductionInfo)
        {
            // Each project opens one window, once: a second offer under one key would drop the first.
            if (!_randomSaleRights.TryAdd((owner.Id, _content.RuntimeRules.Manufacture.GetExternalId(production.Rule), project, pair.Key), pair.Value))
                throw new InvalidOperationException("A production summary was opened twice for one project.");
        }
    }

    private CampaignCommandResult SellRandomProduced(SellRandomProducedItems command)
    {
        if (command.Quantity < 0) return Blocked("A sale quantity cannot be negative.");
        var owner = FindBase(command.BaseId);
        var key = (owner.Id, command.ProductionRuleId, command.ProjectIndex, command.ItemId);
        if (!_randomSaleRights.TryGetValue(key, out var offered))
            return Blocked("No open production summary of this project offers this item.");
        // The reference ignores a name that is no item (getItem(name, false) is null).
        if (!_content.RuntimeRules.Items.TryGet(command.ItemId, out var item)) return new CampaignCommandResult([]);
        var rule = _content.RuntimeRules.Items[item].Value;
        // Items sold, moved or used in the meantime: the sale takes what the stores still hold.
        var count = (int)Math.Min(Math.Min(command.Quantity, offered), owner.Items.GetValueOrDefault(item));
        if (count <= 0) return new CampaignCommandResult([]);
        var price = ItemPrice(command.ItemId, rule, false, out var unavailable);
        if (unavailable is not null) return Blocked(unavailable);
        var proceeds = (long)price * count;
        if (!TryStageAccounting(proceeds, out var accounting)) return Blocked("Order accounting exceeds the supported range.");
        ChangeStock(owner.Items, item, -count);
        if (offered == count) _randomSaleRights.Remove(key);
        else _randomSaleRights[key] = offered - count;
        PublishAccounting(accounting);
        return new CampaignCommandResult([new RandomProducedItemsSold(owner.Id, command.ProductionRuleId, command.ProjectIndex, command.ItemId, count, proceeds)]);
    }
}
