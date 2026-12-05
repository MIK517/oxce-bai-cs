using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Api;
using Oxce.Scripting.Globals;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The tag getters of the battle's script object model (Phase 7 branch 6 S8): <c>BattleUnit</c> and <c>BattleItem</c> read their own values (the state the
/// battle saves) or the tag of their armor or item rule, a rule reads the initial value its content gave it, <c>RuleMod</c> the mod's global. A getter
/// names its tag by index; the content's tag table (<see cref="ScriptTagTable"/>) says which. A tag of the geoscape soldier's own values is left
/// out: the port keeps none for a soldier, so the battle refuses the script (<see cref="IsBound"/>).
/// </summary>
internal static partial class BattleScriptBindings
{
    private static readonly string[] TagGetters =
    [
        "BattleGame.getTag", "BattleItem.getTag", "BattleUnit.getTag", "Country.getTag", "GeoscapeGame.getTag", "GeoscapeSoldier.getTag", "RuleArmor.getTag",
        "RuleCountry.getTag", "RuleItem.getTag", "RuleMod.getTag", "RuleResearch.getTag", "RuleSkill.getTag", "RuleSoldier.getTag",
    ];

    /// <summary>The owner of each tag type of the script API (<c>RuleItem</c> for <c>RuleItem.Tag</c>), by the type's ID.</summary>
    private static readonly Dictionary<ushort, string> TagOwners = ReferenceScriptApiCatalog.Instance.Types
        .Where(static type => type.Name.EndsWith(".Tag", StringComparison.Ordinal))
        .ToDictionary(static type => type.Id.Value, static type => type.Name[..^".Tag".Length]);

    private static void RegisterTags()
    {
        foreach (var name in TagGetters)
            Raw(name, static (host, declaration, args) => args[1] = ScriptRuntimeValue.FromScalar(TagValue(host, declaration, args)));
        // The write side of the tags of the battle's units and items (the other owners' are S3): an object's own values, created by its first write.
        Raw("BattleUnit.setTag", static (host, declaration, args) =>
        {
            if (args[0].Reference is BattleUnit unit && TagToSet(host, declaration, args, out var tag, out var type) is { } value)
            {
                (unit.ScriptValues ??= NewValues(host, type)).Set(tag.Qualified, value);
                host.Battle.MarkChanged();
            }
        });
        Raw("BattleItem.setTag", static (host, declaration, args) =>
        {
            if (args[0].Reference is BattleItem item && TagToSet(host, declaration, args, out var tag, out var type) is { } value)
            {
                (item.ScriptValues ??= NewValues(host, type)).Set(tag.Qualified, value);
                host.Battle.MarkChanged();
            }
        });
    }

    /// <summary>The tag a <c>setTag</c> names and the value it sets; null when the host has no tags or no tag has the index.</summary>
    private static int? TagToSet(BattleScriptHost host, ScriptBindingDeclaration declaration, Span<ScriptRuntimeValue> args, out ScriptTagName tag, out ushort type)
    {
        type = declaration.Parameters[1].Type.Id.Value;
        tag = null!;
        if (host.Tags?.NameOf(type, args[1].Scalar) is not { } named) return null;
        tag = named;
        return args[2].Scalar;
    }

    private static ScriptValueState NewValues(BattleScriptHost host, ushort type) =>
        new(host.Tags!.Catalog, host.Tags.Catalog.Types.First(candidate => candidate.Id.Value == type).Id);

    /// <summary>Whether the battle's script host provides this declaration: its name is bound and, for a getter of the geoscape soldier's own tags, never.</summary>
    public static bool IsBound(ScriptBindingDeclaration declaration)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        if (!Handlers.ContainsKey(declaration.Name)) return false;
        return declaration.Name != "GeoscapeSoldier.getTag" || TagOwner(declaration) != "GeoscapeSoldier";
    }

    private static string TagOwner(ScriptBindingDeclaration declaration) =>
        TagOwners.GetValueOrDefault(declaration.Parameters[2].Type.Id.Value) ?? "";

    private static int TagValue(BattleScriptHost host, ScriptBindingDeclaration declaration, Span<ScriptRuntimeValue> args)
    {
        var receiver = args[0].Reference;
        if (receiver is null || host.Tags is not { } tags) return 0;
        var type = declaration.Parameters[2].Type.Id.Value;
        if (tags.NameOf(type, args[2].Scalar) is not { } tag) return 0;
        var owner = TagOwners.GetValueOrDefault(type);
        return receiver switch
        {
            BattleUnit unit when owner == "BattleUnit" => unit.ScriptValues?.Get(tag.Qualified) ?? 0,
            BattleUnit { Armor: { } armor } when owner == "RuleArmor" => tags.RuleValue(armor, tag.Qualified),
            BattleItem item when owner == "BattleItem" => item.ScriptValues?.Get(tag.Qualified) ?? 0,
            BattleItem { HasRule: true } item when owner == "RuleItem" => tags.RuleValue(item.Rule, tag.Qualified),
            BattleScriptSoldier { Rule: { } soldierRule } when owner == "RuleSoldier" => tags.RuleValue(soldierRule, tag.Qualified),
            RuntimeRuleCatalog when owner == "RuleMod" => tags.ModValue(tag.Qualified),
            BattleState battle when owner == "BattleGame" => battle.ScriptValues?.Get(tag.Qualified) ?? 0,
            CampaignState campaign when owner == "GeoscapeGame" => campaign.ScriptValue(tag.Qualified),
            CampaignState.CountryState country when owner == "Country" => country.ScriptValues?.Get(tag.Qualified) ?? 0,
            RuntimeCountryRule or RuntimeArmorRule or RuntimeItemRule or RuntimeSoldierRule or RuntimeIdentityRule or RuntimeSkillRule or string => tags.RuleValue(receiver, tag.Qualified),
            _ => 0,
        };
    }
}
