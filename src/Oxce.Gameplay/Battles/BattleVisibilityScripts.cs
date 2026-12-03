using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Events;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// What <c>TileEngine::visible</c> and <c>isTileInLOS</c> hand the <c>visibilityUnit</c> script: the observer, the target unit (none for a tile alone), the
/// target tile, the distance in voxels, the largest distance in voxels and the unit's own largest in tiles, and the smoke and fire densities along the
/// line and near the observer.
/// </summary>
internal readonly record struct BattleVisibilityInputs(BattleState Battle, BattleUnit Viewer, BattleUnit? Target, int Tile, int Distance, int DistanceMax,
    int DistanceTargetMax, int Smoke, int Fire, int SmokeNearObserver, int FireNearObserver);

/// <summary>A program the visibility gate checks, and what it came from.</summary>
internal readonly record struct BattleScriptProgramRef(ScriptProgram Program, string Source);

/// <summary>
/// The armor's <c>visibilityUnit</c> script and the mods' global events of that name (Phase 7 branch 6 S8), run in the reference's order (the events
/// before the script, the armor's script or the identity, the events after it) on the parser's inputs, for the unit that looks. A battle whose rules
/// bind none keeps <see cref="DefaultBattleHooks"/> (<see cref="For"/> is null). Every program is checked when the battle starts, loads and takes a
/// command (<see cref="BattleState.VisibilityScriptRefusal(RuntimeContent)"/>), so a script that runs never meets a binding the host lacks; a script
/// that fails anyway (it runs too long) is a defect and faults the battle.
/// </summary>
internal sealed class BattleVisibilityScripts : IBattleHooks
{
    internal const string Parser = "visibilityUnit";

    private readonly RuntimeContent _content;
    private readonly ScriptEventPlan? _plan;
    private readonly Dictionary<string, Invocation?> _byArmor = new(StringComparer.Ordinal);
    private ScriptTagTable? _tags;
    private Invocation? _identity;

    private BattleVisibilityScripts(RuntimeContent content, ScriptEventPlan? plan)
    {
        _content = content;
        _plan = plan;
    }

    /// <summary>The hooks that run the content's visibility scripts, or null when it has none.</summary>
    public static BattleVisibilityScripts? For(RuntimeContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var plan = content.EventPlans.FirstOrDefault(static candidate => candidate.ParserName == Parser)?.Plan;
        if (plan is { Count: 0 }) plan = null;
        return plan is not null || content.Scripts.Any(static artifact => artifact.OwnerSection == "armors" && artifact.ParserName == Parser)
            ? new BattleVisibilityScripts(content, plan) : null;
    }

    /// <summary>
    /// Every program of the content that can run for a unit of <paramref name="armors"/> (the reachable armors' scripts and the events'), with
    /// what it came from, for a message.
    /// </summary>
    public static IEnumerable<BattleScriptProgramRef> Programs(RuntimeContent content, HashSet<string> armors)
    {
        var plan = content.EventPlans.FirstOrDefault(static candidate => candidate.ParserName == Parser)?.Plan;
        if (plan is { Count: > 0 })
            foreach (var global in plan.Before.Concat(plan.After))
                yield return new(global.Program, "the global event " + global.Name);
        foreach (var artifact in content.Scripts)
            if (artifact.OwnerSection == "armors" && artifact.ParserName == Parser && armors.Contains(artifact.OwnerId))
                yield return new(artifact.Program, "the armor " + artifact.OwnerId);
    }

    public int VisibilityUnit(in BattleVisibilityInputs inputs, int quality)
    {
        var viewer = inputs.Viewer;
        viewer.EnsureBound(inputs.Battle.RequiredRules);
        var invocation = InvocationFor(viewer.Armor?.Type ?? throw new InvalidOperationException($"Battle unit {viewer.Id} wears armor {viewer.ArmorId}, which does not exist."));
        if (invocation is null) return quality;
        var host = inputs.Battle.ScriptHost ??= new BattleScriptHost(inputs.Battle, _tags ??= new ScriptTagTable(_content));
        var providers = host.ProvidersFor(invocation, invocation.Programs);
        var kinds = invocation.Kinds;
        var values = invocation.Inputs;
        for (var index = 0; index < kinds.Length; index++)
            values[index] = kinds[index] switch
            {
                InputKind.Default => ScriptRuntimeValue.FromScalar(quality),
                InputKind.Distance => ScriptRuntimeValue.FromScalar(inputs.Distance),
                InputKind.DistanceMax => ScriptRuntimeValue.FromScalar(inputs.DistanceMax),
                InputKind.DistanceTargetMax => ScriptRuntimeValue.FromScalar(inputs.DistanceTargetMax),
                InputKind.Smoke => ScriptRuntimeValue.FromScalar(inputs.Smoke),
                InputKind.Fire => ScriptRuntimeValue.FromScalar(inputs.Fire),
                InputKind.SmokeNear => ScriptRuntimeValue.FromScalar(inputs.SmokeNearObserver),
                InputKind.FireNear => ScriptRuntimeValue.FromScalar(inputs.FireNearObserver),
                InputKind.Observer => ScriptRuntimeValue.FromReference(inputs.Viewer),
                InputKind.Target => ScriptRuntimeValue.FromReference(inputs.Target),
                InputKind.Tile => ScriptRuntimeValue.FromReference(host.Tile(inputs.Tile)),
                InputKind.Rules => ScriptRuntimeValue.FromReference(inputs.Battle.RequiredRules),
                _ => ScriptRuntimeValue.FromScalar(0),
            };
        // The outputs: the visibility quality and the visibility mode tag (null; the engine reads only the first).
        invocation.Initial[0] = ScriptRuntimeValue.FromScalar(quality);
        invocation.Initial[1] = ScriptRuntimeValue.FromScalar(0);
        if (invocation.Plan is null)
        {
            var outcome = ScriptVm.ExecuteWithInputs(invocation.Current, invocation.Initial, values, invocation.Outputs, invocation.Frame, hostBindings: providers);
            if (!outcome.Succeeded) Fail(outcome.FailureMessage ?? outcome.Status.ToString());
        }
        else
        {
            var outcome = ScriptEventRunner.Execute(invocation.Plan, invocation.Current, invocation.Initial, invocation.Outputs, invocation.Frame,
                hostBindings: providers, inputs: values);
            if (!outcome.Succeeded) Fail(outcome.FailureMessage ?? outcome.Status.ToString());
        }
        Array.Clear(values);
        return invocation.Outputs[0].Scalar;
    }

    private static void Fail(string failure) => throw new InvalidOperationException($"The visibilityUnit script failed: {failure}.");

    private Invocation? InvocationFor(string armorType) =>
        _byArmor.TryGetValue(armorType, out var cached) ? cached : _byArmor[armorType] = InvocationBuiltFor(armorType);

    /// <summary>The first run of an armor's script: its program with the events around it (a separate method, so that a run that finds it cached allocates no closure).</summary>
    private Invocation? InvocationBuiltFor(string armorType)
    {
        var artifact = _content.Scripts.FirstOrDefault(candidate => candidate.OwnerSection == "armors" && candidate.OwnerId == armorType && candidate.ParserName == Parser);
        if (artifact is null) return _plan is null ? null : _identity ??= Build(IdentityProgram());
        return Build(artifact.Program);
    }

    private static ScriptProgram IdentityProgram() =>
        ScriptCompiler.Compile("return current_visibility visibility_mode;", ScriptParserDefinition.FromCatalog(Parser)).Program
            ?? throw new InvalidOperationException("Could not compile the identity visibility script.");

    private Invocation Build(ScriptProgram current)
    {
        var programs = new List<ScriptProgram>();
        if (_plan is not null) programs.AddRange(_plan.Before.Select(static item => item.Program));
        programs.Add(current);
        if (_plan is not null) programs.AddRange(_plan.After.Select(static item => item.Program));
        var inputs = current.Registers.Where(static register => register.IsInput).Select(static register => register.Name switch
        {
            "default_visibility" => InputKind.Default,
            "distance" => InputKind.Distance,
            "distance_max" => InputKind.DistanceMax,
            "distance_target_max" => InputKind.DistanceTargetMax,
            "smoke_density" => InputKind.Smoke,
            "fire_density" => InputKind.Fire,
            "smoke_density_near_observer" => InputKind.SmokeNear,
            "fire_density_near_observer" => InputKind.FireNear,
            "observer_unit" => InputKind.Observer,
            "target_unit" => InputKind.Target,
            "target_tile" => InputKind.Tile,
            "rules" => InputKind.Rules,
            _ => InputKind.None,
        }).ToArray();
        var frame = new ScriptExecutionFrame();
        foreach (var program in programs) frame.Prepare(program);
        return new Invocation(current, _plan, programs, inputs, frame);
    }

    private enum InputKind
    {
        None,
        Default,
        Distance,
        DistanceMax,
        DistanceTargetMax,
        Smoke,
        Fire,
        SmokeNear,
        FireNear,
        Observer,
        Target,
        Tile,
        Rules,
    }

    /// <summary>One armor's script with its events, the order of its programs and the buffers a run reuses.</summary>
    private sealed class Invocation(ScriptProgram current, ScriptEventPlan? plan, IReadOnlyList<ScriptProgram> programs, InputKind[] kinds, ScriptExecutionFrame frame)
    {
        public ScriptProgram Current { get; } = current;
        public ScriptEventPlan? Plan { get; } = plan;
        public IReadOnlyList<ScriptProgram> Programs { get; } = programs;
        public InputKind[] Kinds { get; } = kinds;
        public ScriptExecutionFrame Frame { get; } = frame;
        public ScriptRuntimeValue[] Inputs { get; } = new ScriptRuntimeValue[kinds.Length];
        public ScriptRuntimeValue[] Initial { get; } = new ScriptRuntimeValue[2];
        public ScriptRuntimeValue[] Outputs { get; } = new ScriptRuntimeValue[2];
    }
}
