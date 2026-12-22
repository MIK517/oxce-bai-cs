using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Api;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Campaigns;

public sealed partial class CampaignState
{
    private static bool PriceValueCopy(ScriptBindingDeclaration binding) =>
        binding.Name == "set" && binding.Parameters.Count == 2 &&
        binding.Parameters[0].Writable && binding.Parameters[0].Type.IsRegister &&
        binding.Parameters[0].Type.IsReference == binding.Parameters[1].Type.IsReference &&
        !binding.Parameters[1].Type.IsRegister && binding.Parameters[0].Type.Id == binding.Parameters[1].Type.Id;

    private bool PriceTagSupported(ScriptBindingDeclaration binding) =>
        binding.Name is "RuleItem.getTag" or "RuleResearch.getTag" or "RuleMod.getTag" or "GeoscapeGame.getTag" or
            "RuleArmor.getTag" or "RuleSkill.getTag" or "RuleSoldier.getTag" or "Country.getTag" or "RuleCountry.getTag" &&
        _content.Tags.Types.Any(type => type.Id.Value == binding.Parameters[2].Type.Id.Value &&
            binding.Name == type.Name + ".getTag");

    private ScriptBindingResult InvokePriceTag(ScriptBindingDeclaration binding, Span<ScriptRuntimeValue> args)
    {
        var result = 0;
        // The rules' values are the table's, so a battle script's write to a mod's or a skill's tag is read here too.
        if (ScriptTags.NameOf(binding.Parameters[2].Type.Id.Value, args[2].Scalar) is { } tag)
        {
            var receiver = args[0].Reference;
            result = receiver switch
            {
                PriceItemReference item when tag.Owner == "RuleItem" => ScriptTags.RuleValue(item.Rule, tag.Qualified),
                string research when tag.Owner == "RuleResearch" => ScriptTags.RuleValue(research, tag.Qualified),
                RuntimeRuleCatalog when tag.Owner == "RuleMod" => ScriptTags.ModValue(tag.Qualified),
                RuntimeArmorRule armor when tag.Owner == "RuleArmor" => ScriptTags.RuleValue(armor, tag.Qualified),
                RuntimeSkillRule skill when tag.Owner == "RuleSkill" => ScriptTags.RuleValue(skill, tag.Qualified),
                RuntimeSoldierRule soldier when tag.Owner == "RuleSoldier" => ScriptTags.RuleValue(soldier, tag.Qualified),
                CountryState country when tag.Owner == "Country" => country.ScriptValues?.Get(tag.Qualified) ?? 0,
                RuntimeCountryRule countryRule when tag.Owner == "RuleCountry" => ScriptTags.RuleValue(countryRule, tag.Qualified),
                CampaignState state when tag.Owner == "GeoscapeGame" => state.ScriptValue(tag.Qualified),
                _ => 0,
            };
        }
        args[1] = ScriptRuntimeValue.FromScalar(result);
        return ScriptBindingResult.Success;
    }
}
