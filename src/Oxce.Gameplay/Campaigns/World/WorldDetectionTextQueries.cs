using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>Immutable native rule identity readers shared by execution and text forecasts.</summary>
internal static class WorldDetectionTextQueries
{
    internal static bool Supports(string name) => name is "RuleItem.getType" or "RuleArmor.getType" or
        "RuleCraft.getType" or "RuleSkill.getType" or "RuleSoldier.getType" or "RuleUnit.getType" or "RuleInventory.getId";

    internal static string Value(object? receiver) => receiver switch
    {
        null => "",
        RuntimeItemRule item => item.Type,
        RuntimeArmorRule armor => armor.Type,
        RuntimeCraftRule craft => craft.Type,
        RuntimeSkillRule skill => skill.Id, // Native RuleSoldier.getType also receives RuleSkill.
        RuntimeUnitRule unit => unit.Type,
        RuntimeInventoryRule inventory => inventory.Id,
        _ => throw new InvalidOperationException("Detection text receiver was not preflighted."),
    };
}
