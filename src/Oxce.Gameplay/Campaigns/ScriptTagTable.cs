using System.Collections.Frozen;
using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Globals;

namespace Oxce.Gameplay.Campaigns;

/// <summary>A tag as a <c>getTag</c> binding names it: the qualified name (<c>Tag.X</c>), the bare name, and the owner type's name (<c>RuleItem</c>).</summary>
internal sealed record ScriptTagName(string Qualified, string Bare, string Owner);

/// <summary>
/// What a <c>getTag</c> binding reads that is not an object's own values: the tag a script's tag index names (the content's tag catalog), the
/// initial values the rules give each owner (<c>tags:</c> of an item, an armor, a soldier, a skill, a research topic, a craft, a UFO, a country) and the
/// mod's globals (<c>extended: globals</c>), read from the content once. The strategic detection scripts and the battle's scripts share it.
/// <para>
/// The reference keeps a script's writes to <c>RuleMod</c> and <c>RuleSkill</c> tags in the <c>Mod</c>, which lives until the mod list changes. So a host makes one table with
/// its loaded content and gives it to every campaign it creates or loads over that content (ADR 0055): a write survives the next battle, a load and a new campaign, and two
/// hosts with a table each do not see each other's. A campaign that is given none has its own.
/// </para>
/// </summary>
public sealed class ScriptTagTable
{
    private readonly Dictionary<(ushort Owner, int Index), ScriptTagName> _names = [];
    private readonly Dictionary<RuntimeSkillRule, Dictionary<string, int>> _writtenSkillTags = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, int> _modTags = new(StringComparer.Ordinal);

    public ScriptTagTable(RuntimeContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        Content = content;
        Catalog = content.Tags;
        Resources = content.Resources;
        var types = content.Tags.Types.ToDictionary(static type => type.Id, static type => type.Name);
        foreach (var tag in content.Tags.Tags)
            _names.Add((tag.OwnerType.Value, tag.Index),
                new ScriptTagName(tag.Name, tag.Name.StartsWith("Tag.", StringComparison.Ordinal) ? tag.Name[4..] : tag.Name, types[tag.OwnerType]));
        var rules = content.RuntimeRules;
        var ruleTags = new Dictionary<object, Dictionary<string, int>>(new OwnerComparer());
        foreach (var initial in content.InitialValues)
        {
            object? owner = null;
            if (initial.OwnerSection == "extended" && initial.OwnerId == "globals")
            {
                _modTags[initial.TagName] = initial.Value;
                continue;
            }
            if (initial.OwnerSection == "ufos" && rules.Ufos.TryGet(initial.OwnerId, out var ufo))
                owner = rules.Ufos[ufo].Value;
            if (initial.OwnerSection == "crafts" && rules.Crafts.TryGet(initial.OwnerId, out var craft))
                owner = rules.Crafts[craft].Value;
            if (initial.OwnerSection == "research" && rules.Research.TryGet(initial.OwnerId, out var research))
                owner = rules.Research.GetExternalId(research);
            if (initial.OwnerSection == "items" && rules.Items.TryGet(initial.OwnerId, out var item))
                owner = rules.Items[item].Value;
            if (initial.OwnerSection == "armors" && rules.Armors.TryGet(initial.OwnerId, out var armor))
                owner = rules.Armors[armor].Value;
            if (initial.OwnerSection == "soldiers" && rules.Soldiers.TryGet(initial.OwnerId, out var soldier))
                owner = rules.Soldiers[soldier].Value;
            if (initial.OwnerSection == "soldierBonuses" && rules.SoldierBonuses.TryGet(initial.OwnerId, out var bonus))
                owner = rules.SoldierBonuses[bonus].Value;
            if (initial.OwnerSection == "skills" && rules.Skills.TryGet(initial.OwnerId, out var skill))
                owner = rules.Skills[skill].Value;
            if (initial.OwnerSection == "countries" && rules.Countries.TryGet(initial.OwnerId, out var country))
                owner = rules.Countries[country].Value;
            if (owner is null) continue;
            if (!ruleTags.TryGetValue(owner, out var values)) ruleTags.Add(owner, values = new(StringComparer.Ordinal));
            values[initial.TagName] = initial.Value;
        }
        RuleTags = ruleTags.ToFrozenDictionary(static pair => pair.Key, static pair => pair.Value.ToFrozenDictionary(StringComparer.Ordinal), new OwnerComparer());
    }

    /// <summary>The content the table was read from; its rules' tags are kept by the rule objects of this content.</summary>
    internal RuntimeContent Content { get; }

    /// <summary>What the content's presentation scripts read of a battle, found when it is first asked for (<see cref="Battles.BattleScriptFields.Of"/>).</summary>
    internal Battles.BattleScriptFields? BattleFields { get; set; }

    /// <summary>The content's tag catalog, from which a script's first write to an object's tags creates its values.</summary>
    internal ScriptTagCatalog Catalog { get; }

    /// <summary>The tag a script's tag value names, for the tag type of the binding's third parameter; null for an index no tag has.</summary>
    internal ScriptTagName? NameOf(ushort ownerType, int index) => _names.GetValueOrDefault((ownerType, index));

    /// <summary>
    /// The values the rules give their tags. Nothing changes them, as the presentation scripts read them while a frame is drawn and the host's worker may run scripts (ADR 0043, rule 3). A write to a skill's tag
    /// (<see cref="SetSkillValue"/>) is kept apart; no script gets a skill that it may write to, as in the reference, whose scripts have every <c>RuleSkill</c> const.
    /// </summary>
    internal FrozenDictionary<object, FrozenDictionary<string, int>> RuleTags { get; }

    /// <summary>The value of a rule's tag (0 for a rule that gives none): <paramref name="owner"/> is the rule's runtime object (a research topic's is its ID).</summary>
    internal int RuleValue(object owner, string qualified)
    {
        if (owner is RuntimeSkillRule skill && _writtenSkillTags.TryGetValue(skill, out var written) && written.TryGetValue(qualified, out var value)) return value;
        return RuleTags.TryGetValue(owner, out var values) ? values.GetValueOrDefault(qualified) : 0;
    }

    /// <summary>The mod's global value of a tag (<c>RuleMod::getTag</c>).</summary>
    internal int ModValue(string qualified) => _modTags.GetValueOrDefault(qualified);

    /// <summary>
    /// A script's write to a skill's tag (<c>RuleSkill.setTag</c>, the only rule's that a script can write): the table keeps it for as long as the table lives (the reference's values live in the
    /// <c>Mod</c>, are never saved and are not reloaded with a game), and every reader of the table sees it.
    /// </summary>
    internal void SetSkillValue(RuntimeSkillRule owner, string qualified, int value)
    {
        if (!_writtenSkillTags.TryGetValue(owner, out var values)) _writtenSkillTags.Add(owner, values = new(StringComparer.Ordinal));
        values[qualified] = value;
    }

    /// <summary>A script's write to the mod's global tag (<c>RuleMod.setTag</c>), kept as <see cref="SetSkillValue"/> keeps a skill's.</summary>
    internal void SetModValue(string qualified, int value) => _modTags[qualified] = value;

    /// <summary>The content's resources, which the mod's sprite and sound offsets read (<c>RuleMod.getSpriteOffset*</c>).</summary>
    internal ResolvedResourceCatalog Resources { get; }

    /// <summary>Rule objects are the same object wherever they are read, so they compare by reference; a research topic is its ID, which compares by value.</summary>
    private sealed class OwnerComparer : IEqualityComparer<object>
    {
        public new bool Equals(object? x, object? y) => x is string a && y is string b ? string.Equals(a, b, StringComparison.Ordinal) : ReferenceEquals(x, y);

        public int GetHashCode(object value) => value is string text ? StringComparer.Ordinal.GetHashCode(text) : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    }
}
