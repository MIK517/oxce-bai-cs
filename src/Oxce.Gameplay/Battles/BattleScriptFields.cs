using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Api;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Runtime;
using Oxce.Scripting.Types;

namespace Oxce.Gameplay.Battles;

/// <summary>A value that the host reads for the client: a getter and its constant argument (a tag, a slot, an index of <see cref="BattleScriptFields.Topics"/>), 0 without one.</summary>
internal sealed record BattleScriptField(ScriptBindingDeclaration Binding, int Argument);

/// <summary>
/// The scan of the presentation scripts at linking (ADR 0055): which of their bindings the client answers from its views, which it needs the host's value for (a field, told in <see cref="BattleScriptValuesView"/>), and
/// which programs cannot be run there and why. Host and client each make it from the same content, so a value is known by its place in the list. A getter with an argument that only the run knows gives a field for each value it can have.
/// </summary>
internal sealed class BattleScriptFields
{
    /// <summary>The seven kinds of program.</summary>
    internal static readonly string[] Parsers =
        ["selectUnitSprite", "recolorUnitSprite", "selectItemSprite", "recolorItemSprite", "selectMoveSoundUnit", "vaporParticleAmmo", "vaporParticleWeapon"];

    /// <summary>The one question about a unit's status that a unit at rest does not answer by its animation: its panic may wait for its turn.</summary>
    internal const string Standing = "BattleUnit.isStanding";

    /// <summary>The object types that a field can name, each by an ID or an index.</summary>
    private static readonly Dictionary<ushort, string> ReferenceTypes = ReferenceScriptApiCatalog.Instance.Types
        .Where(static type => type.Name is "BattleUnit" or "BattleItem" or "GeoscapeSoldier" or "RuleArmor" or "RuleInventory" or "RuleItem" or "RuleSoldier" or "RuleUnit")
        .ToDictionary(static type => type.Id.Value, static type => type.Name);

    private readonly ScriptTagTable _tags;
    private readonly List<BattleScriptField> _battle = [], _units = [], _items = [];
    private readonly Dictionary<(int Binding, int Argument), int> _places = [];
    private readonly List<string> _topics = [];
    private readonly Dictionary<ScriptProgram, string> _unsupported = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, int> _ruleIndexes = new(ReferenceEqualityComparer.Instance);

    private BattleScriptFields(ScriptTagTable tags)
    {
        _tags = tags;
        var content = tags.Content;
        foreach (var parser in Parsers)
        {
            foreach (var script in content.Scripts)
                if (script.ParserName == parser && script.Scope == ContentScriptScope.Rule) Scan(script.Program);
            if (content.EventPlans.FirstOrDefault(plan => plan.ParserName == parser)?.Plan is not { } events) continue;
            foreach (var script in events.Before.Concat(events.After)) Scan(script.Program);
        }
        Index(content.RuntimeRules.Armors.Rules);
        Index(content.RuntimeRules.Inventories.Rules);
        Index(content.RuntimeRules.Items.Rules);
        Index(content.RuntimeRules.Soldiers.Rules);
        Index(content.RuntimeRules.Units.Rules);

        void Index<T>(IReadOnlyList<RuntimeRule<T>> rules) where T : class
        {
            for (var index = 0; index < rules.Count; index++) _ruleIndexes[rules[index].Value] = index;
        }
    }

    /// <summary>The fields of a table's content, found once.</summary>
    public static BattleScriptFields Of(ScriptTagTable tags) => tags.BattleFields ??= new BattleScriptFields(tags);

    public IReadOnlyList<BattleScriptField> Battle => _battle;
    public IReadOnlyList<BattleScriptField> Units => _units;
    public IReadOnlyList<BattleScriptField> Items => _items;

    /// <summary>Whether the scripts read anything that the host has to tell.</summary>
    public bool Any => _battle.Count + _units.Count + _items.Count != 0;

    /// <summary>The research topics whose state a script asks for.</summary>
    public IReadOnlyList<string> Topics => _topics;

    /// <summary>Why a program cannot be run over the views, null for one that can.</summary>
    public string? Unsupported(ScriptProgram program) => _unsupported.GetValueOrDefault(program);

    /// <summary>A field's place among those of its kind of object, -1 for none.</summary>
    public int PlaceOf(ScriptBindingId binding, int argument) => _places.GetValueOrDefault((binding.Value, argument), -1);

    /// <summary>The kind of object a field names, null for a number.</summary>
    public static string? ReferenceOf(ScriptBindingDeclaration binding) => ReferenceTypes.GetValueOrDefault(binding.Parameters[1].Type.Id.Value);

    // ---- the scan ----

    private void Scan(ScriptProgram program)
    {
        var bindings = program.Bindings.ToDictionary(static binding => binding.Id.Value);
        var found = new List<BattleScriptField>();
        var topics = new List<string>();
        var asksTopics = false;
        string? otherTopic = null;
        foreach (var instruction in program.Instructions)
        {
            if (instruction.Operands.Count == 0 || instruction.Operands[0].Kind != ScriptOperandKind.Binding) continue;
            var binding = bindings[instruction.Operands[0].Scalar];
            if (binding.Name == "RuleMod.getRuleResearch" && instruction.Operands[^1] is { Kind: ScriptOperandKind.Text, Text: { } topic }) topics.Add(topic);
            else if (binding.Name is "RuleMod.getRuleResearch" or "RuleResearch.getLookup" or "RuleArmor.getRequiredResearch") otherTopic = binding.Name;
            asksTopics |= binding.Name == "GeoscapeGame.isResearched";
            if (BattleSceneScripts.Answers(binding.Name) || IsOfTheContent(binding.Name)) continue;
            if (Arguments(binding, instruction.Operands) is not { } arguments)
            {
                _unsupported[program] = $"{binding.Name} is not known to the client";
                return;
            }
            foreach (var argument in arguments) found.Add(new BattleScriptField(binding, argument));
        }
        if (asksTopics && otherTopic is not null)
        {
            _unsupported[program] = $"GeoscapeGame.isResearched of a topic from {otherTopic} is not known to the client";
            return;
        }
        foreach (var field in found) Add(field);
        if (!asksTopics) return;
        foreach (var topic in topics)
        {
            if (_topics.Contains(topic)) continue;
            _topics.Add(topic);
            Add(new BattleScriptField(program.Bindings.First(static binding => binding.Name == "GeoscapeGame.isResearched"), _topics.Count - 1));
        }
    }

    private void Add(BattleScriptField field)
    {
        var list = field.Binding.Name.Split('.')[0] switch { "BattleItem" => _items, "BattleUnit" or "GeoscapeSoldier" => _units, _ => _battle };
        if (_places.TryAdd((field.Binding.Id.Value, field.Argument), list.Count)) list.Add(field);
    }

    /// <summary>The bindings that read the rules or compute: the client runs the battle's own handlers over the content.</summary>
    internal static bool IsOfTheContent(string name) => name is "set" or "add" or "sub" or "mul" or "muldiv" || name.StartsWith("Position.", StringComparison.Ordinal) || name.StartsWith("RandomState.", StringComparison.Ordinal) ||
        name.StartsWith("Rule", StringComparison.Ordinal) && BattleScriptBindings.TryGet(name, out _) &&
        // A script's write to the mod's tag is made on the host. (To a rule's there is none: ScriptTagTable.RuleTags.)
        name != "RuleMod.getTag";

    /// <summary>The arguments that a call of the binding can have as a field: none for null, when it is none.</summary>
    private IEnumerable<int>? Arguments(ScriptBindingDeclaration binding, IReadOnlyList<ScriptOperand> operands)
    {
        var (name, parameters) = (binding.Name, binding.Parameters);
        if (!BattleScriptBindings.TryGet(name, out _) || parameters.Count is < 2 or > 3) return null;
        var owner = name[..name.IndexOf('.', StringComparison.Ordinal)];
        var getter = name[(name.LastIndexOf('.') + 1)..];
        if (owner is not ("BattleUnit" or "BattleItem" or "BattleGame" or "GeoscapeGame" or "GeoscapeSoldier" or "Time" or "RuleMod") ||
            !(getter.StartsWith("get", StringComparison.Ordinal) || getter.StartsWith("is", StringComparison.Ordinal) || getter is "size" or "difficultyLevel")) return null;
        if (parameters[1].Type.Id != ScriptPrimitiveTypes.Scalar && ReferenceOf(binding) is null) return null;
        if (parameters.Count == 2) return [0];
        // The topics are known when the whole program is.
        if (name == "GeoscapeGame.isResearched") return [];
        var argument = operands[3];
        if (argument.Kind == ScriptOperandKind.Scalar) return [argument.Scalar];
        if (argument.Kind != ScriptOperandKind.Register) return null;
        return getter switch
        {
            "getTag" => _tags.Catalog.Tags.Where(tag => tag.OwnerType.Value == parameters[2].Type.Id.Value).Select(static tag => tag.Index),
            "getArmor" or "getArmorMax" => Enumerable.Range(0, BattleUnit.ArmorSides),
            "getFatalwounds" or "getFatalwoundsMax" => Enumerable.Range(0, BattleScriptBindings.BodyPartMax),
            "getAmmoForSlot" => Enumerable.Range(0, AmmoSlots),
            "getAmmoForAction" => Enum.GetValues<BattleActionType>().Cast<int>(),
            _ => null,
        };
    }

    private const int AmmoSlots = 4;

    // ---- the host's side ----

    /// <summary>A field's value for an object, by the handler that the battle's own scripts have: a number, or for another object its ID or index, -1 for none.</summary>
    public int Read(BattleScriptHost host, BattleScriptField field, object receiver, ScriptRuntimeValue[] scratch)
    {
        var binding = field.Binding;
        if (binding.Name == Standing) return ((BattleUnit)receiver).StandsOrActs ? 1 : 0;
        var campaign = host.Battle.CampaignLink?.Campaign;
        var owner = binding.Name[..binding.Name.IndexOf('.', StringComparison.Ordinal)] switch
        {
            "GeoscapeSoldier" => host.Soldier((BattleUnit)receiver),
            "GeoscapeGame" => campaign,
            "Time" => campaign?.Time,
            "RuleMod" => host.Rules,
            _ => receiver,
        };
        scratch[0] = ScriptRuntimeValue.FromReference(owner);
        scratch[1] = default;
        scratch[2] = binding.Name == "GeoscapeGame.isResearched" ? ScriptRuntimeValue.FromReference(_topics[field.Argument]) : ScriptRuntimeValue.FromScalar(field.Argument);
        BattleScriptBindings.TryGet(binding.Name, out var handler);
        handler(host, binding, scratch);
        if (ReferenceOf(binding) is null) return scratch[1].Scalar;
        return scratch[1].Reference switch
        {
            null => -1,
            BattleUnit unit => unit.Id,
            BattleItem item => item.Id,
            BattleScriptSoldier => 0,
            var rule => _ruleIndexes.GetValueOrDefault(rule, -1),
        };
    }
}
