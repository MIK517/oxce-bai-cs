namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// The production summary's sale (<c>ProductionCompleteState::lstSummaryClick</c>, <c>ProductionCompleteState.cpp:215-240</c>):
/// sells up to <paramref name="Quantity"/> of an item a production's random outputs gave, at the item's adjusted sell cost.
/// Only what the summary of a production that ended in this advance of time still offers can be sold (the reference's window
/// holds a copy of the production's list and shrinks it as it sells, and it is closed before time moves on). Each production
/// that ended opens its own window, so the offer is the production's (<paramref name="ProductionRuleId"/>), not the base's:
/// two productions of one base that ended in the same advance do not draw on each other's offers. (Two projects of the
/// same rule at one base share a window here; the reference opens two, and their sum is what they offer together.)
/// </summary>
public sealed record SellRandomProducedItems(int BaseId, string ProductionRuleId, string ItemId, int Quantity) : ICampaignCommand;

public sealed record RandomProducedItemsSold(int BaseId, string ProductionRuleId, string ItemId, int Quantity, long Proceeds) : ICampaignEvent;

public sealed partial class CampaignState
{
    /// <summary>The quantities the open summaries offer, by base and item. Not saved: the window is not either.</summary>
    private Dictionary<(int BaseId, string RuleId, string ItemId), long> _randomSaleRights = [];

    /// <summary>A production that ended opens its summary, in the reference only when its rule has random outputs.</summary>
    private void OfferRandomProduction(BaseState owner, ProductionState production)
    {
        if (_content.RuntimeRules.Manufacture[production.Rule].Value.RandomProducedItems.Count == 0) return;
        foreach (var pair in production.RandomProductionInfo)
        {
            var key = (owner.Id, _content.RuntimeRules.Manufacture.GetExternalId(production.Rule), pair.Key);
            _randomSaleRights[key] = _randomSaleRights.GetValueOrDefault(key) + pair.Value;
        }
    }

    private CampaignCommandResult SellRandomProduced(SellRandomProducedItems command)
    {
        if (command.Quantity < 0) return Blocked("A sale quantity cannot be negative.");
        var owner = FindBase(command.BaseId);
        var key = (owner.Id, command.ProductionRuleId, command.ItemId);
        if (!_randomSaleRights.TryGetValue(key, out var offered))
            return Blocked("No open production summary of this base offers this item.");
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
        return new CampaignCommandResult([new RandomProducedItemsSold(owner.Id, command.ProductionRuleId, command.ItemId, count, proceeds)]);
    }
}
