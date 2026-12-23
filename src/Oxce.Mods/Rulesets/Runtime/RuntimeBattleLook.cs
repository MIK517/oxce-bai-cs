namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>
/// What the battlescape's drawing reads of the rules: how things look, and nothing that a battle is decided by, so that the screens do not depend on the battle's rules.
/// </summary>
public sealed class RuntimeBattleLook
{
    private readonly RuntimeRuleCatalog _rules;
    private readonly RuntimePresentationContent _presentation;

    internal RuntimeBattleLook(RuntimeRuleCatalog rules, RuntimePresentationContent presentation) => (_rules, _presentation) = (rules, presentation);

    /// <summary>The battle's sprites and sounds of the <c>constants</c> section.</summary>
    public RuntimeBattlePresentation Constants => _rules.Battle.Presentation;

    /// <summary>An item's sprites and sounds.</summary>
    public RuntimeItemPresentation Item(string itemType) => _rules.BattleItem(itemType).Presentation;

    /// <summary>MapDataSet::loadData's objects of a terrain's data set, with the rules' patch.</summary>
    public IReadOnlyList<RuntimeTerrainObject> TerrainObjects(string dataSet) => _presentation.LoadTerrainObjects(dataSet, _rules.Battle.McdPatches.GetValueOrDefault(dataSet));
}
