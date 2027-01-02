using System.Text;
using Oxce.Mods.Rulesets.Items;

namespace Oxce.Mods.Rulesets.EquipmentProduction;

/// <summary>
/// The manufacture rules that <c>Mod::afterLoad</c> (<c>Mod.cpp:2419-2443</c>) makes of the shortcuts: a copy of another rule in which
/// <c>RuleManufacture::breakDown</c> takes the products of further projects apart. ADR 0058, "Manufacture shortcuts are rules made at the load".
/// </summary>
internal static class ManufactureShortcuts
{
    /// <summary>A rule's property, the name it gives where one is meant, and what is wrong with it; no message where the name is of nothing.</summary>
    internal delegate void Refuse(TypedRule<ManufactureShortcutRule> shortcut, string property, string? id, string? message);

    internal const string NameReason = "Shortcut name conflicts with a manufacture rule.";
    internal const string TimeReason = "Manufacturing time must be greater than zero, also once its products are broken down.";
    internal const string EndlessReason = "The breakdown has no end, as its projects need each other's products.";

    private const int MaximumPasses = 1_000_000;

    /// <summary>The rules in the order they are made, by the bytes of their names as in a <c>std::map</c>. One that is refused is left out.</summary>
    internal static IReadOnlyList<TypedRule<ManufactureRule>> Make(EquipmentProductionRuleCatalog rules, ItemRuleCatalog items, Refuse? refuse = null)
    {
        if (rules.ManufactureShortcuts.Rules.Count == 0) return [];
        var made = new List<TypedRule<ManufactureRule>>();
        var byId = rules.Manufacture.Rules.ToDictionary(static rule => rule.Id, static rule => rule.Value, StringComparer.Ordinal);
        foreach (var shortcut in rules.ManufactureShortcuts.Rules.OrderBy(static rule => Encoding.UTF8.GetBytes(rule.Id), ByteOrder))
        {
            if (byId.ContainsKey(shortcut.Id))
            {
                refuse?.Invoke(shortcut, "name", shortcut.Id, NameReason);
                continue;
            }
            var found = byId.TryGetValue(shortcut.Value.StartFrom, out var source);
            if (!found) refuse?.Invoke(shortcut, "startFrom", shortcut.Value.StartFrom, null);
            foreach (var id in BrokenDown(shortcut))
            {
                // The new rule is in the map before it is broken down, so it may name itself.
                if (items.Items.TryGet(id, out _) && (id == shortcut.Id || byId.ContainsKey(id))) continue;
                refuse?.Invoke(shortcut, "breakDownItems", id, null);
                found = false;
            }
            if (!found) continue;
            if (BreakDown(shortcut, source!, byId, items) is not { } value)
            {
                refuse?.Invoke(shortcut, "breakDownItems", null, EndlessReason);
                continue;
            }
            if (value.Time <= 0)
            {
                refuse?.Invoke(shortcut, "time", null, TimeReason);
                continue;
            }
            byId.Add(shortcut.Id, value);
            made.Add(new TypedRule<ManufactureRule>(shortcut.Id, value, shortcut.CreationSource, shortcut.LastUpdateSource, new RuleCompatibilityData([])));
        }
        return made;
    }

    /// <summary>The entries that name something: <c>Mod::getRule</c> finds no rule of an empty one and no error, and nothing needs its item.</summary>
    private static IEnumerable<string> BrokenDown(TypedRule<ManufactureShortcutRule> shortcut) =>
        shortcut.Value.BreakDownItems.Where(static id => id is not ("" or "STR_NULL"));

    /// <summary><c>RuleManufacture::breakDown</c>, in numbers of 32 bits that wrap; null for one without an end.</summary>
    private static ManufactureRule? BreakDown(TypedRule<ManufactureShortcutRule> shortcut, ManufactureRule source,
        Dictionary<string, ManufactureRule> projects, ItemRuleCatalog items)
    {
        var order = new List<string>();
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        int Index(string id)
        {
            if (indices.TryGetValue(id, out var index)) return index;
            order.Add(id);
            return indices[id] = order.Count - 1;
        }
        // A craft that a project needs is no item of it (RuleManufacture::getRequiredItems): it stays with the rule that is
        // copied, and that of a project taken apart is lost.
        (int Item, int Quantity)[] Items(ManufactureRule rule) =>
            [.. rule.RequiredItems.Where(pair => items.Items.TryGet(pair.Key, out _)).Select(pair => (Index(pair.Key), pair.Value))];

        var own = Items(source);
        // As `this`, the new rule has the numbers so far, and the lists of its source until the end.
        var parts = BrokenDown(shortcut).Select(id => id == shortcut.Id
            ? (Item: Index(id), Rule: (ManufactureRule?)null, Needs: own)
            : (Item: Index(id), Rule: projects[id], Needs: Items(projects[id]))).ToArray();
        var counts = new int[order.Count];
        foreach (var (item, quantity) in own) counts[item] = quantity;
        var (space, time, cost) = (source.Space, source.Time, source.Cost);
        var requirements = new List<string>(source.Requirements.Distinct(StringComparer.Ordinal));
        var functions = new List<string>(source.RequiredBaseFunctions);

        // A pass depends on the counts alone, so one that gives counts seen before gives them for ever (Brent's search for a cycle).
        var seen = (int[])counts.Clone();
        var (passes, next) = (0, 1);
        bool again;
        do
        {
            again = false;
            foreach (var (item, rule, needs) in parts)
            {
                var count = counts[item];
                if (count <= 0) continue;
                counts[item] = 0;
                again = true;
                unchecked
                {
                    space = Math.Max(space, rule?.Space ?? space);
                    time += count * (rule?.Time ?? time);
                    cost += count * (rule?.Cost ?? cost);
                    foreach (var (needed, quantity) in needs) counts[needed] += count * quantity;
                }
                if (rule is null) continue;
                foreach (var id in rule.Requirements)
                    if (!requirements.Contains(id, StringComparer.Ordinal)) requirements.Add(id);
                foreach (var id in rule.RequiredBaseFunctions)
                    if (!functions.Contains(id, StringComparer.Ordinal)) functions.Add(id);
            }
            if (!again) break;
            if (++passes >= MaximumPasses || counts.AsSpan().SequenceEqual(seen)) return null;
            if (passes != next) continue;
            counts.CopyTo(seen, 0);
            next *= 2;
        }
        while (true);

        var required = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (id, quantity) in source.RequiredItems)
            if (!indices.TryGetValue(id, out var index)) required.Add(id, quantity);
            else if (counts[index] > 0) required.Add(id, counts[index]);
        for (var index = 0; index < counts.Length; index++)
            if (counts[index] > 0) required.TryAdd(order[index], counts[index]);
        return source with
        {
            Space = space,
            Time = time,
            Cost = cost,
            RequiredItems = EquipmentReadOnly.Dictionary(required),
            Requirements = shortcut.Value.BreakDownRequirements ? requirements.AsReadOnly() : source.Requirements,
            RequiredBaseFunctions = shortcut.Value.BreakDownRequiredBaseFunctions ? functions.AsReadOnly() : source.RequiredBaseFunctions,
        };
    }

    private static readonly Comparer<byte[]> ByteOrder =
        Comparer<byte[]>.Create(static (left, right) => left.AsSpan().SequenceCompareTo(right));
}
