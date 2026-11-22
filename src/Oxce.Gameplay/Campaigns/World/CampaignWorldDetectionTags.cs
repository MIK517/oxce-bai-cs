using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Api;
using Oxce.Scripting.Globals;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private ScriptTagTable? _detectionTags;

    private bool DetectionTagSupported(ScriptBindingDeclaration binding)
    {
        if (binding.Name is not ("Ufo.getTag" or "Craft.getTag" or "RuleUfo.getTag" or
            "RuleItem.getTag" or "RuleArmor.getTag" or "RuleSoldier.getTag" or "RuleSkill.getTag" or "Country.getTag" or "RuleCountry.getTag" or "RuleCraft.getTag" or "RuleResearch.getTag" or "RuleMod.getTag" or "GeoscapeGame.getTag")) return false;
        var owner = binding.Parameters[2].Type.Id.Value;
        for (var index = 0; index < campaign.Content.Tags.Types.Count; index++)
        {
            var type = campaign.Content.Tags.Types[index];
            if (type.Id.Value != owner) continue;
            return binding.Name switch
            {
                "Ufo.getTag" => type.Name is "Ufo" or "RuleUfo",
                "Craft.getTag" => type.Name is "Craft" or "RuleCraft",
                "RuleSoldier.getTag" => type.Name == "RuleSoldier",
                "RuleSkill.getTag" => type.Name == "RuleSkill",
                "RuleItem.getTag" => type.Name == "RuleItem",
                "RuleArmor.getTag" => type.Name == "RuleArmor",
                "RuleUfo.getTag" => type.Name == "RuleUfo",
                "RuleCraft.getTag" => type.Name == "RuleCraft",
                "RuleResearch.getTag" => type.Name == "RuleResearch",
                "Country.getTag" => type.Name == "Country",
                "RuleCountry.getTag" => type.Name == "RuleCountry",
                "RuleMod.getTag" => type.Name == "RuleMod",
                "GeoscapeGame.getTag" => type.Name == "GeoscapeGame",
                _ => false,
            };
        }
        return false;
    }

    private ScriptBindingResult InvokeDetectionTag(ScriptBindingDeclaration binding, Span<ScriptRuntimeValue> args)
    {
        var value = 0;
        if (GetDetectionTagName(binding.Parameters[2].Type.Id.Value, args[2].Scalar) is { } tag)
        {
            var receiver = args[0].Reference;
            if (receiver is UfoSnapshot ufo)
            {
                if (tag.Owner == "RuleUfo")
                    value = DetectionRuleTag(campaign.Content.RuntimeRules.Ufos[
                        campaign.Content.RuntimeRules.Ufos.GetRequired(ufo.RuleId)].Value, tag.Qualified);
                else
                    for (var index = 0; index < ufo.ScriptValues.Count; index++)
                    {
                        var entry = ufo.ScriptValues[index];
                        if (entry.TagName == tag.Qualified || entry.TagName == tag.Bare) { value = entry.Value; break; }
                    }
            }
            else if (receiver is CampaignState.CraftState craft)
                value = tag.Owner == "RuleCraft" ? DetectionRuleTag(campaign.Content.RuntimeRules.Crafts[craft.Rule].Value, tag.Qualified)
                    : craft.ScriptValues?.Get(tag.Qualified) ?? 0;
            else if (receiver is CampaignState.CountryState country)
                value = country.ScriptValues?.Get(tag.Qualified) ?? 0;
            else if (receiver is CampaignState state)
                value = state.ScriptValue(tag.Qualified);
            else if (receiver is RuntimeRuleCatalog)
                value = _detectionTags!.ModValue(tag.Qualified);
            else if (receiver is string researchId && tag.Owner == "RuleResearch")
                value = DetectionRuleTag(researchId, tag.Qualified);
            else if (receiver is RuntimeUfoRule or RuntimeCraftRule or RuntimeCountryRule or RuntimeItemRule or RuntimeArmorRule or RuntimeSoldierRule or RuntimeIdentityRule or RuntimeSkillRule)
                value = DetectionRuleTag(receiver, tag.Qualified);
        }
        args[1] = ScriptRuntimeValue.FromScalar(value);
        return ScriptBindingResult.Success;
    }

    private ScriptTagName? GetDetectionTagName(ushort owner, int index) =>
        (_detectionTags ??= new ScriptTagTable(campaign.Content)).NameOf(owner, index);

    private int DetectionRuleTag(object owner, string name) => _detectionTags!.RuleValue(owner, name);
}
