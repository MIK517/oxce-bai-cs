namespace Oxce.Gameplay.Campaigns;

/// <summary>A SavedGame::increase/decreaseCustomCounter call in reference order.</summary>
internal readonly record struct CustomCounterChange(string Name, bool Increase);

/// <summary>Gameplay-owned custom counters stored in the save's ids mapping.</summary>
internal interface ICampaignCustomCounters
{
    string? CapacityReason(IReadOnlyList<CustomCounterChange> changes);
    void Apply(CustomCounterChange change);
}

internal static class CustomCounterValue
{
    internal static int Apply(int? current, bool increase) => increase
        ? checked((current ?? 1) + 1)
        : Math.Max(1, (current ?? 1) - 1);
}

public sealed partial class CampaignState : ICampaignCustomCounters
{
    internal ICampaignCustomCounters CustomCounters => _handlers.Operation<ICampaignCustomCounters>();

    string? ICampaignCustomCounters.CapacityReason(IReadOnlyList<CustomCounterChange> changes)
    {
        const string capacityReason = "Mission site custom counter exceeds the supported range.";
        if (changes.Count == 0) return null;
        var projected = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var change in changes)
            if (change.Name.Length != 0 && !projected.ContainsKey(change.Name))
                projected.Add(change.Name, _nextIds.GetValueOrDefault(change.Name, 1));

        foreach (var change in changes)
        {
            if (change.Name.Length == 0) continue;
            var current = projected[change.Name];
            var next = change.Increase ? current + 1 : Math.Max(1, current - 1);
            if (next > int.MaxValue) return capacityReason;
            projected[change.Name] = next;
        }
        return null;
    }

    void ICampaignCustomCounters.Apply(CustomCounterChange change)
    {
        if (change.Name.Length == 0) return;
        _nextIds[change.Name] = CustomCounterValue.Apply(
            _nextIds.TryGetValue(change.Name, out var current) ? current : null, change.Increase);
    }
}
