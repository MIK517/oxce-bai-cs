using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Oxce.Scripting.Api;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Events;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The one runner of every tactical script (Phase 7 branch 8 S1, <c>ScriptWorker::execute</c> with global events, <c>Script.h:781-807</c>): the owner's script of a
/// parser (an armor's, an item's, a skill's or a soldier bonus's) or the parser's default script (the identity when it has none) when only events are bound, the mods' global events of the parser before and
/// after it in offset order, the parser's inputs by the catalog's register names and the output registers set, carried from program to program and read back.
/// A family keeps one <see cref="BattleScript"/> per owner (programs are built once, so a run allocates nothing), fills <see cref="BattleScript.Inputs"/> by
/// <see cref="InputIndex"/> and <see cref="BattleScript.Outputs"/> by the parser's output order, and reads the outputs after <see cref="BattleScript.Run"/>.
/// </summary>
internal sealed class BattleScriptRunner(ScriptTagTable tags)
{
    /// <summary>
    /// What a battle script run does on an error. The reference's worker logs an invalid operation (a zero divisor) and returns with the registers as they stand, so
    /// the run counts as completed and its chain goes on (<see cref="ScriptExecutionOptions.ContinueOnRuntimeError"/>). The step bound, which the reference does
    /// not have, still fails the run (ADR 0045).
    /// </summary>
    internal static readonly ScriptExecutionOptions Options = new() { ContinueOnRuntimeError = true };

    private readonly Dictionary<string, ScriptProgram> _identities = [];

    /// <summary>The tag names and values the <c>getTag</c> getters read and the rules' <c>setTag</c> writes: the campaign's table.</summary>
    public ScriptTagTable Tags { get; } = tags ?? throw new ArgumentNullException(nameof(tags));

    public RuntimeContent Content => Tags.Content;

    /// <summary>The position of a parser's input in <see cref="BattleScript.Inputs"/> (the catalog's order), by the name the script sees it under.</summary>
    public static int InputIndex(string parser, string name)
    {
        var inputs = Parser(parser).Inputs;
        for (var index = 0; index < inputs.Count; index++)
            if (inputs[index].Name == name) return index;
        throw new ArgumentException($"The parser {parser} has no input {name}.", nameof(name));
    }

    /// <summary>The names of a parser's inputs, in the order of <see cref="BattleScript.Inputs"/>.</summary>
    public static IReadOnlyList<string> InputNames(string parser) => Parser(parser).Inputs.Select(static input => input.Name).ToArray();

    private static ScriptParserDeclaration Parser(string parser) =>
        ReferenceScriptApiCatalog.Instance.TryGetParser(parser, out var declaration)
            ? declaration! : throw new ArgumentException($"Unknown script parser {parser}.", nameof(parser));

    /// <summary>
    /// The script a parser runs for an owner: the owner's program with the events around it, or the parser's default script (the identity when it has none) between the events when the owner has none; null
    /// when the parser binds neither. <paramref name="section"/> and <paramref name="ownerId"/> name the owner (<c>armors</c> and the armor's type).
    /// </summary>
    public BattleScript? Find(string parser, string section, string ownerId)
    {
        var plan = Plan(parser);
        var artifact = Content.Scripts.FirstOrDefault(candidate => candidate.OwnerSection == section && candidate.OwnerId == ownerId && candidate.ParserName == parser);
        if (artifact is null && plan is null) return null;
        return new BattleScript(this, parser, plan, artifact?.Program ?? DefaultOf(parser) ?? IdentityOf(parser));
    }

    /// <summary>The script of a parser whose owner's program is <paramref name="current"/> (the program the reference generates from a coefficient bonus), with the events around it.</summary>
    public BattleScript Create(string parser, ScriptProgram current) => new(this, parser, Plan(parser), current);

    /// <summary>The script of these events and program, or of the parser's default for none.</summary>
    public BattleScript Create(string parser, ScriptEventPlan? plan, ScriptProgram? current) => new(this, parser, plan, current ?? DefaultOf(parser) ?? IdentityOf(parser));

    /// <summary>The global events of a parser, or null when it has none.</summary>
    public ScriptEventPlan? Plan(string parser)
    {
        var plan = Content.EventPlans.FirstOrDefault(candidate => candidate.ParserName == parser)?.Plan;
        return plan is { Count: > 0 } ? plan : null;
    }

    /// <summary>The parser's default script (<c>setDefault</c>, such as the item's roll of <c>tryMeleeAttackItem</c>), which the reference runs for an owner with no script of its own; null when it has none.</summary>
    private ScriptProgram? DefaultOf(string parser) =>
        Content.Scripts.FirstOrDefault(candidate => candidate.Scope == ContentScriptScope.Default && candidate.ParserName == parser)?.Program;

    /// <summary>The identity of a parser, compiled once for every owner that has no script.</summary>
    private ScriptProgram IdentityOf(string parser) => _identities.TryGetValue(parser, out var program) ? program : _identities[parser] = Identity(parser);

    /// <summary>The script that returns every output as it stands, which runs between the events of an owner that has no script.</summary>
    private static ScriptProgram Identity(string parser)
    {
        var outputs = Parser(parser).Outputs.Select(static output => output.Name);
        return ScriptCompiler.Compile("return " + string.Join(" ", outputs) + ";", ScriptParserDefinition.FromCatalog(parser)).Program
            ?? throw new InvalidOperationException($"Could not compile the identity script of {parser}.");
    }
}

/// <summary>One owner's script of a parser with its events, the order of its programs and the buffers a run reuses.</summary>
internal sealed class BattleScript
{
    private readonly BattleScriptRunner _runner;
    private readonly ScriptProgram _current;
    private readonly ScriptEventPlan? _plan;
    private readonly string[] _inputNames;
    private readonly Dictionary<string, int> _inputIndices;
    private readonly int[] _slots;
    private readonly ScriptRuntimeValue[] _mapped;
    private readonly ScriptExecutionFrame _frame = new();

    internal BattleScript(BattleScriptRunner runner, string parser, ScriptEventPlan? plan, ScriptProgram current)
    {
        _runner = runner;
        Parser = parser;
        _plan = plan;
        _current = current;
        var programs = new List<ScriptProgram>();
        if (plan is not null) programs.AddRange(plan.Before.Select(static item => item.Program));
        programs.Add(current);
        if (plan is not null) programs.AddRange(plan.After.Select(static item => item.Program));
        Programs = programs;
        foreach (var program in programs) _frame.Prepare(program);
        _inputNames = [.. BattleScriptRunner.InputNames(parser)];
        _inputIndices = _inputNames.Select(static (name, index) => (name, index)).ToDictionary(static pair => pair.name, static pair => pair.index, StringComparer.Ordinal);
        _slots = [.. current.Registers.Where(static register => register.IsInput).Select(register => Array.IndexOf(_inputNames, register.Name))];
        _mapped = new ScriptRuntimeValue[_slots.Length];
        Inputs = new ScriptRuntimeValue[_inputNames.Length];
        Outputs = new ScriptRuntimeValue[current.Outputs.Count];
    }

    public string Parser { get; }

    /// <summary>
    /// <see cref="BattleScriptRunner.InputIndex"/> resolved once per script (branch audit A-L2): a hook fills its inputs by name on every run, the stat bonus's from the AI's scoring loops, so the
    /// catalog lookup and the scan of the parser's names are not repeated per input.
    /// </summary>
    public int InputIndex(string name) => _inputIndices.TryGetValue(name, out var index) ? index : throw new ArgumentException($"The parser {Parser} has no input {name}.", nameof(name));

    /// <summary>The programs of the run in order: the events before, the script, the events after.</summary>
    public IReadOnlyList<ScriptProgram> Programs { get; }

    /// <summary>The parser's inputs, set before a run by <see cref="BattleScriptRunner.InputIndex"/>; a run clears them.</summary>
    public ScriptRuntimeValue[] Inputs { get; }

    /// <summary>The output registers: the values the run starts with before it, the values it ended with after it.</summary>
    public ScriptRuntimeValue[] Outputs { get; }

    /// <summary>
    /// <c>ScriptWorker::execute</c>: the programs run in order on the inputs and the outputs, and the outputs are what the last one left. A program's runtime error
    /// ends that program only (<see cref="BattleScriptRunner.Options"/>); a run that fails otherwise (past the step bound) is a defect and throws, which faults the battle.
    /// </summary>
    public void Run(BattleState battle)
    {
        ArgumentNullException.ThrowIfNull(battle);
        var host = battle.ScriptHost ??= new BattleScriptHost(battle, _runner.Tags);
        var providers = host.ProvidersFor(this, Programs);
        for (var index = 0; index < _slots.Length; index++) _mapped[index] = _slots[index] < 0 ? default : Inputs[_slots[index]];
        ScriptExecutionStatus status;
        string? failure;
        if (_plan is null)
        {
            var outcome = ScriptVm.ExecuteWithInputs(_current, Outputs, _mapped, Outputs, _frame, BattleScriptRunner.Options, providers);
            (status, failure) = (outcome.Status, outcome.FailureMessage);
        }
        else
        {
            var outcome = ScriptEventRunner.Execute(_plan, _current, Outputs, Outputs, _frame, BattleScriptRunner.Options, providers, inputs: _mapped);
            (status, failure) = (outcome.Status, outcome.FailureMessage);
        }
        Array.Clear(_mapped);
        Array.Clear(Inputs);
        if (status != ScriptExecutionStatus.Completed) throw new InvalidOperationException($"The {Parser} script failed: {failure ?? status.ToString()}.");
    }

    /// <summary>What of its inputs an answer of <see cref="RunEach"/> depended on, for a script that asks (<see cref="Follow"/>).</summary>
    public ScriptInfluence? Influence => _frame.Influence;

    /// <summary>From now on <see cref="Influence"/> follows these inputs and bindings.</summary>
    public void Follow(Func<string, byte> ofInput, Func<string, byte> ofBinding) => _frame.Influence = new ScriptInfluence(Programs, ofInput, ofBinding);

    /// <summary>The place in <see cref="Programs"/> of the program that <see cref="RunEach"/> runs, or that ended it.</summary>
    public int Running { get; private set; }

    /// <summary>
    /// The run with the providers given, for the presentation scripts: null when every program completed, else why one did not. They run one by one, so that <see cref="Running"/> says which, also when a handler throws.
    /// </summary>
    public string? RunEach(ScriptHostBindings providers)
    {
        for (var index = 0; index < _slots.Length; index++) _mapped[index] = _slots[index] < 0 ? default : Inputs[_slots[index]];
        Array.Clear(Inputs);
        Influence?.Start();
        for (Running = 0; Running < Programs.Count; Running++)
        {
            var outcome = ScriptVm.ExecuteWithInputs(Programs[Running], Outputs, _mapped, Outputs, _frame, BattleScriptRunner.Options, providers);
            if (outcome.Status != ScriptExecutionStatus.Completed) return outcome.FailureMessage ?? outcome.Status.ToString();
        }
        return null;
    }
}
