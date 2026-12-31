using Oxce.Formats.Yaml;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// One of the campaign's equipment layouts (<c>SavedGame::_globalEquipmentLayout</c>, <c>_globalEquipmentLayoutName</c>, <c>_globalEquipmentLayoutArmor</c>): the name a player gave it, the armor it was
/// saved with ("" for none), which is shown and changes nothing in a battle, and its items. The three are independent, as in the reference.
/// </summary>
public sealed record GlobalEquipmentLayout(string Name, string ArmorId, IReadOnlyList<SoldierLayoutItem> Items)
{
    /// <summary>The layouts a campaign has (<c>SavedGame::MAX_EQUIPMENT_LAYOUT_TEMPLATES</c>), whatever <c>oxceMaxEquipmentLayoutTemplates</c> shows of them (ADR 0056).</summary>
    public const int Count = Oxce.Core.Options.ModUserOptions.MaxEquipmentLayoutTemplates;

    public static readonly GlobalEquipmentLayout Empty = new("", "", []);

    private bool IsUnused => Name.Length == 0 && ArmorId.Length == 0 && Items.Count == 0;

    /// <summary>
    /// <c>SavedGame::loadTemplates</c>'s equipment layouts, of a save's body or the starting base's <c>globalTemplates</c>. An entry whose item, section or ammunition the rules do not have, or that cannot be
    /// read, is left out and told, as a soldier's is (<see cref="SoldierNodeReader.ReadEquipmentLayout"/>); the armor is a name that is not looked up.
    /// </summary>
    public static IReadOnlyList<GlobalEquipmentLayout> Read(YamlMappingNode owner, RuntimeRuleCatalog rules, Action<string>? leftOut = null,
        Action<string>? damaged = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(rules);
        return Trimmed(Enumerable.Range(0, Count).Select(index => new GlobalEquipmentLayout(
            owner.ReadString(NameKey(index), ""), owner.ReadString(ArmorKey(index), ""), SoldierNodeReader.ReadEquipmentLayout(owner, rules, ItemsKey(index), leftOut, damaged))));
    }

    public static string ItemsKey(int index) => FormattableString.Invariant($"globalEquipmentLayout{index}");

    public static string NameKey(int index) => FormattableString.Invariant($"globalEquipmentLayoutName{index}");

    public static string ArmorKey(int index) => FormattableString.Invariant($"globalEquipmentLayoutArmor{index}");

    /// <summary>The layouts without the unused ones at the end, so that a campaign with none has an empty list.</summary>
    internal static IReadOnlyList<GlobalEquipmentLayout> Trimmed(IEnumerable<GlobalEquipmentLayout> layouts)
    {
        var all = layouts.ToList();
        return CampaignSnapshot.ReadOnly(all.Take(all.FindLastIndex(static layout => !layout.IsUnused) + 1));
    }
}

public sealed partial class CampaignState
{
    private readonly GlobalEquipmentLayout[] _globalEquipmentLayouts = [.. Enumerable.Repeat(GlobalEquipmentLayout.Empty, GlobalEquipmentLayout.Count)];

    /// <summary>The campaign's layouts, <see cref="GlobalEquipmentLayout.Count"/> of them, which all its players share.</summary>
    internal IReadOnlyList<GlobalEquipmentLayout> GlobalEquipmentLayouts
    {
        get => _globalEquipmentLayouts;
        init => RestoreGlobalLayouts(value);
    }

    internal void SetGlobalEquipmentLayout(int index, GlobalEquipmentLayout layout) => _globalEquipmentLayouts[index] = layout;

    private void RegisterEquipmentLayouts(CampaignCapabilityRegistry registry)
    {
        registry.Capture(snapshot => snapshot with { GlobalEquipmentLayouts = GlobalEquipmentLayout.Trimmed(_globalEquipmentLayouts) });
        registry.Restore(snapshot => RestoreGlobalLayouts(snapshot.GlobalEquipmentLayouts));
        registry.Adopt("equipment layouts", this, static (shadow, campaign) =>
            shadow._globalEquipmentLayouts.CopyTo(campaign._globalEquipmentLayouts, 0));
    }

    private void RestoreGlobalLayouts(IReadOnlyList<GlobalEquipmentLayout> layouts)
    {
        if (layouts.Count > GlobalEquipmentLayout.Count || layouts.Sum(static layout => (long)layout.Items.Count) > MaximumLogisticsLines)
            throw new InvalidDataException("The global equipment layouts exceed their supported size.");
        Array.Fill(_globalEquipmentLayouts, GlobalEquipmentLayout.Empty);
        for (var index = 0; index < layouts.Count; index++) _globalEquipmentLayouts[index] = layouts[index];
    }
}
