using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

public sealed partial class CampaignState
{
    private static string? PossibleProductionTransfers(RuntimeManufactureRule rule, bool sell, int units, ref long work, out long count)
    {
        long perUnit = rule.SpawnedPersonType.Length == 0 ? 0 : 1;
        foreach (var material in rule.ProducedMaterials)
        {
            if (++work > ForecastLimits.Work) { count = 0; return ForecastLimits.ProductionArrivalsWork; }
            if (!sell && material.Item is not null && rule.TransferTimes.Count != 0 && rule.TransferTimes[0] > 0) perUnit++;
            if (material.Craft is not null && rule.TransferTimes.Count > 2 && rule.TransferTimes[2] > 0) perUnit += material.Quantity;
        }
        long randomEntries = 0;
        foreach (var set in rule.RandomProducedItems)
        {
            if (++work > ForecastLimits.Work) { count = 0; return ForecastLimits.ProductionArrivalsWork; }
            if (set.Weight > 0) randomEntries = Math.Max(randomEntries, set.Items.Count);
        }
        if (rule.TransferTimes.Count != 0 && rule.TransferTimes[0] > 0) perUnit += randomEntries;
        count = (long)Int128.Min(100_001, (Int128)perUnit * units);
        return null;
    }

    /// <summary>
    /// The arrivals of item-only productions need identities too. Within the hour the arrivals the hourly cleanup removes first
    /// give theirs up, as the execution numbers them; a day tick also queues research rewards before the productions, so it is
    /// bounded as a whole like the personnel arrivals.
    /// </summary>
    private string? ItemArrivalIdentityReason(long possible, CampaignTimeTrigger highest, ref long work)
    {
        if (highest >= CampaignTimeTrigger.OneDay)
            return ProductionPersonnelTransferCapacity(possible, highest, ref work)?.Replace("personnel", "item", StringComparison.Ordinal);
        long next = _nextIds.GetValueOrDefault("oxcePortTransfer", 1);
        foreach (var owner in _bases)
        {
            work += owner.Transfers.Count;
            if (work > ForecastLimits.Work) return ForecastLimits.ProductionArrivalsWork;
            var removesDelivered = owner.Transfers.Any(transfer => !transfer.Delivered && transfer.Hours <= 1);
            foreach (var transfer in owner.Transfers)
            {
                if (removesDelivered && (transfer.Delivered || transfer.Hours <= 1)) continue;
                next = Math.Max(next, transfer.Id == int.MaxValue ? int.MaxValue : (long)transfer.Id + 1);
            }
        }
        return next + possible > int.MaxValue ? "Production arrivals exhaust the transfer identity range." : null;
    }

    private string? ProductionPersonnelTransferCapacity(long possible, CampaignTimeTrigger highest, ref long work)
    {
        if (highest >= CampaignTimeTrigger.OneDay)
        {
            // Each primary/reward topic queues its item side effects at most
            // once per base in the daily handler. Bound all reachable kinds
            // without selecting a reward or depending on uncertain cancellation.
            foreach (var entry in _content.RuntimeRules.Research.Rules)
            {
                work += 1L + entry.Value.SpawnedItemList.Count;
                if (work > ForecastLimits.Work) return ForecastLimits.ProductionArrivalsWork;
                long births = entry.Value.SpawnedItem.Length != 0 && _content.RuntimeRules.Items.TryGet(entry.Value.SpawnedItem, out _) ? 1 : 0;
                births += entry.Value.SpawnedItemList.Count(id => _content.RuntimeRules.Items.TryGet(id, out _));
                possible += births * _bases.Count;
            }
        }
        work += _bases.Sum(owner => owner.Transfers.Count + (long)owner.Productions.Count + owner.Research.Count);
        if (work > ForecastLimits.Work) return ForecastLimits.ProductionArrivalsWork;
        // Reserve against the whole saved population. Do not rely on current
        // arrivals/notification cleanup creating capacity before later hooks.
        if (possible + _bases.Sum(owner => (long)owner.Transfers.Count) > 100_000)
            return "Production personnel arrivals exceed the supported population limit.";
        return possible > int.MaxValue - (long)NextTransferId()
            ? "Production arrivals exhaust the transfer identity range." : null;
    }
}
