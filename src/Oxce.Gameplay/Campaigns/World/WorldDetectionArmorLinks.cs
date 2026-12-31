using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>
/// Armor::ScriptRegister rule links: getCorpseGeoscape, both getCorpseBattlescape
/// overloads and getRequiredResearch. Items are runtime item rules and research is
/// its external ID, matching RuleMod.getRuleItem/getRuleResearch.
/// </summary>
internal static class WorldDetectionArmorLinks
{
    internal static bool Supports(string name) => name is
        "RuleArmor.getCorpseGeoscape" or "RuleArmor.getCorpseBattlescape" or "RuleArmor.getRequiredResearch";

    /// <summary>The no-argument getCorpseBattlescape reads part zero.</summary>
    internal static object? Value(string name, RuntimeArmorRule? armor, int part, RuntimeRuleCatalog rules)
    {
        if (armor is null) return null;
        return name switch
        {
            "RuleArmor.getCorpseGeoscape" => Item(armor.CorpseGeoscape, rules),
            "RuleArmor.getCorpseBattlescape" => (uint)part < (uint)armor.Script.CorpseBattle.Count
                ? Item(armor.Script.CorpseBattle[part], rules) : null,
            "RuleArmor.getRequiredResearch" => armor.Script.RequiredResearch is { } research
                ? rules.Research.GetExternalId(research) : null,
            _ => throw new UnsupportedTickException("Detection armor link has no handler."),
        };
    }

    private static RuntimeItemRule? Item(RuleHandle<ItemRuleFamily>? handle, RuntimeRuleCatalog rules) =>
        handle is { } item ? rules.Items[item].Value : null;
}
