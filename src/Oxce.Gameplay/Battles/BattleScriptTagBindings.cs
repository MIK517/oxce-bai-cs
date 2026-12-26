using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Api;
using Oxce.Scripting.Globals;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The tag getters of the battle's script object model (Phase 7 branch 6 S8): <c>BattleUnit</c> and <c>BattleItem</c> read their own values (the state the
/// battle saves) or the tag of their armor or item rule, a rule reads the initial value its content gave it, <c>RuleMod</c> the mod's global. A getter
/// names its tag by index; the campaign's tag table (<see cref="ScriptTagTable"/>) says which. The geoscape soldier's own values are the soldier's
/// personal state (<see cref="SoldierPersonalState.ScriptValues"/>), the geoscape game's and a country's the campaign's.
/// </summary>
internal static partial class BattleScriptBindings
{
    private static readonly string[] TagGetters =
    [
        "BattleGame.getTag", "BattleItem.getTag", "BattleUnit.getTag", "Country.getTag", "GeoscapeGame.getTag", "GeoscapeSoldier.getTag", "RuleArmor.getTag",
        "RuleCountry.getTag", "RuleItem.getTag", "RuleMod.getTag", "RuleResearch.getTag", "RuleSkill.getTag", "RuleSoldier.getTag", "RuleSoldierBonus.getTag",
    ];

    /// <summary>The owner of each tag type of the script API (<c>RuleItem</c> for <c>RuleItem.Tag</c>), by the type's ID.</summary>
    private static readonly Dictionary<ushort, string> TagOwners = ReferenceScriptApiCatalog.Instance.Types
        .Where(static type => type.Name.EndsWith(".Tag", StringComparison.Ordinal))
        .ToDictionary(static type => type.Id.Value, static type => type.Name[..^".Tag".Length]);

    private static void RegisterTags()
    {
        foreach (var name in TagGetters)
            Raw(name, static (host, declaration, args) => args[1] = ScriptRuntimeValue.FromScalar(TagValue(host, declaration, args)));
        // The write side: an object's own values, created by its first write (a unit's, an item's, the battle's, a country's, the geoscape game's and a soldier's), and
        // the values a rule or the mod holds in the campaign's tag table.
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
        RegisterOtherTagWrites();
    }

    private static void RegisterOtherTagWrites()
    {
        Raw("BattleGame.setTag", static (host, declaration, args) =>
        {
            if (args[0].Reference is BattleState battle && TagToSet(host, declaration, args, out var tag, out var type) is { } value)
            {
                (battle.ScriptValues ??= NewValues(host, type)).Set(tag.Qualified, value);
                battle.MarkChanged();
            }
        });
        Raw("GeoscapeGame.setTag", static (host, declaration, args) =>
        {
            if (args[0].Reference is CampaignState game && TagToSet(host, declaration, args, out var tag, out var type) is { } value)
            {
                host.Battle.CampaignLink?.ChangeCampaign(campaign =>
                {
                    if (ReferenceEquals(campaign, game)) campaign.SetScriptValue(host.Tags!.Catalog, type, tag.Qualified, value);
                });
                host.Battle.MarkChanged();
            }
        });
        Raw("Country.setTag", static (host, declaration, args) =>
        {
            if (args[0].Reference is CampaignState.CountryState country && TagToSet(host, declaration, args, out var tag, out var type) is { } value)
            {
                host.Battle.CampaignLink?.ChangeCampaign(_ => (country.ScriptValues ??= NewValues(host, type)).Set(tag.Qualified, value));
                host.Battle.MarkChanged();
            }
        });
        Raw("GeoscapeSoldier.setTag", static (host, declaration, args) =>
        {
            if (args[0].Reference is BattleScriptSoldier soldier && TagToSet(host, declaration, args, out var tag, out var type) is { } value)
                ChangeSoldier(host, soldier, personal => personal with { ScriptValues = WithValue(host, type, personal.ScriptValues, tag.Qualified, value) });
        });
        Raw("RuleMod.setTag", static (host, declaration, args) =>
        {
            if (args[0].Reference is RuntimeRuleCatalog && TagToSet(host, declaration, args, out var tag, out _) is { } value)
            {
                if (host.Battle.IsTrialCopy) return;
                host.Tags!.SetModValue(tag.Qualified, value);
                host.Battle.MarkChanged();
            }
        });
        Raw("RuleSkill.setTag", static (host, declaration, args) =>
        {
            if (args[0].Reference is RuntimeSkillRule skill && TagToSet(host, declaration, args, out var tag, out _) is { } value)
            {
                if (host.Battle.IsTrialCopy) return;
                host.Tags!.SetSkillValue(skill, tag.Qualified, value);
                host.Battle.MarkChanged();
            }
        });
    }

    /// <summary>A soldier's values with one written: the values are restored into the typed state, set and captured again (the list stays in tag order).</summary>
    private static IReadOnlyList<ScriptValueEntry> WithValue(BattleScriptHost host, ushort type, IReadOnlyList<ScriptValueEntry> entries, string qualified, int value)
    {
        var owner = host.Tags!.Catalog.Types.First(candidate => candidate.Id.Value == type).Id;
        if (!ScriptValueState.TryRestore(host.Tags.Catalog, owner, entries, out var state, out var error))
            throw new InvalidOperationException($"A soldier's saved tags no longer fit the content: {error}");
        state ??= new ScriptValueState(host.Tags.Catalog, owner);
        state.Set(qualified, value);
        return state.Capture();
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

    /// <summary>Whether the battle's script host provides this declaration (its name is bound).</summary>
    public static bool IsBound(ScriptBindingDeclaration declaration)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        return Handlers.ContainsKey(declaration.Name);
    }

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
            BattleScriptSoldier soldier when owner == "GeoscapeSoldier" => ValueOf(soldier.Soldier.Personal.ScriptValues, tag.Bare),
            RuntimeRuleCatalog when owner == "RuleMod" => tags.ModValue(tag.Qualified),
            BattleState battle when owner == "BattleGame" => battle.ScriptValues?.Get(tag.Qualified) ?? 0,
            CampaignState campaign when owner == "GeoscapeGame" => campaign.ScriptValue(tag.Qualified),
            CampaignState.CountryState country when owner == "Country" => country.ScriptValues?.Get(tag.Qualified) ?? 0,
            RuntimeCountryRule or RuntimeArmorRule or RuntimeItemRule or RuntimeSoldierRule or RuntimeSoldierBonusRule or RuntimeIdentityRule or RuntimeSkillRule or string => tags.RuleValue(receiver, tag.Qualified),
            _ => 0,
        };
    }

    /// <summary>(A lambda with the tag here would allocate for each call of any getTag.)</summary>
    private static int ValueOf(IReadOnlyList<ScriptValueEntry> entries, string tag)
    {
        for (var index = 0; index < entries.Count; index++)
            if (entries[index].TagName == tag) return entries[index].Value;
        return 0;
    }
}
