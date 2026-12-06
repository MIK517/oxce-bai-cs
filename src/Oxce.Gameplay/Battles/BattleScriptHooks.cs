using Oxce.Mods.Rulesets.Content;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// What <c>TileEngine::visible</c> and <c>isTileInLOS</c> hand the <c>visibilityUnit</c> script: the observer, the target unit (none for a tile alone), the
/// target tile, the distance in voxels, the largest distance in voxels and the unit's own largest in tiles, and the smoke and fire densities along the
/// line and near the observer.
/// </summary>
internal readonly record struct BattleVisibilityInputs(BattleState Battle, BattleUnit Viewer, BattleUnit? Target, int Tile, int Distance, int DistanceMax,
    int DistanceTargetMax, int Smoke, int Fire, int SmokeNearObserver, int FireNearObserver);

/// <summary>
/// The armor's <c>visibilityUnit</c> script and the mods' global events of that name (Phase 7 branch 6 S8), run in the reference's order (the events
/// before the script, the armor's script or the identity, the events after it) on the parser's inputs, for the unit that looks. A battle whose rules
/// bind none keeps <see cref="DefaultBattleHooks"/> (<see cref="For"/> is null). The script host binds every binding of the parser's group (Phase 7 branch 8
/// S3 closed the last ones, and <c>BattleScriptGameWriteBindingTests</c> checks it), so a script that runs never meets a binding the host lacks; a script
/// that runs too long is a defect and faults the battle. It runs on <see cref="BattleScriptRunner"/>, so an error of the script's own (a zero divisor) ends that
/// program only and the outputs stand (ADR 0045). The const combat hooks (Phase 7 branch 8 S4: the reactions, the target weight, the experience and the melee and
/// psi tries) run in the same class, <c>BattleCombatHooks.cs</c>, so one set of hooks serves a battle whatever families its content binds.
/// </summary>
internal sealed partial class BattleScriptHooks : IBattleHooks
{
    internal const string Parser = "visibilityUnit";

    private static readonly int Quality = BattleScriptRunner.InputIndex(Parser, "default_visibility");
    private static readonly int DistanceIn = BattleScriptRunner.InputIndex(Parser, "distance");
    private static readonly int DistanceMaxIn = BattleScriptRunner.InputIndex(Parser, "distance_max");
    private static readonly int DistanceTargetMaxIn = BattleScriptRunner.InputIndex(Parser, "distance_target_max");
    private static readonly int SmokeIn = BattleScriptRunner.InputIndex(Parser, "smoke_density");
    private static readonly int FireIn = BattleScriptRunner.InputIndex(Parser, "fire_density");
    private static readonly int SmokeNearIn = BattleScriptRunner.InputIndex(Parser, "smoke_density_near_observer");
    private static readonly int FireNearIn = BattleScriptRunner.InputIndex(Parser, "fire_density_near_observer");
    private static readonly int ObserverIn = BattleScriptRunner.InputIndex(Parser, "observer_unit");
    private static readonly int TargetIn = BattleScriptRunner.InputIndex(Parser, "target_unit");
    private static readonly int TileIn = BattleScriptRunner.InputIndex(Parser, "target_tile");
    private static readonly int RulesIn = BattleScriptRunner.InputIndex(Parser, "rules");

    private readonly BattleScriptRunner _runner;
    private readonly Dictionary<string, BattleScript?> _byArmor = new(StringComparer.Ordinal);

    private BattleScriptHooks(BattleScriptRunner runner)
    {
        _runner = runner;
        _bonusEvents = [.. BonusFamilies.Select(family => runner.Plan(family.Parser) is not null)];
    }

    /// <summary>The hooks that run the content's visibility scripts, or null when it has none.</summary>
    public static BattleScriptHooks? For(RuntimeContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var runner = new BattleScriptRunner(content);
        return Binds(runner, Parser, "armors") || CombatFamilies.Any(family => Binds(runner, family.Parser, family.Section)) || BindsStatBonus(runner) ? new BattleScriptHooks(runner) : null;
    }

    private static bool Binds(BattleScriptRunner runner, string parser, string section) =>
        runner.Plan(parser) is not null || runner.Content.Scripts.Any(artifact => artifact.OwnerSection == section && artifact.ParserName == parser);

    /// <summary>Every program of the content that can run for a unit of <paramref name="armors"/> (the reachable armors' scripts and the events'), with what it came from, for a message.</summary>
    public static IEnumerable<BattleScriptProgramRef> Programs(RuntimeContent content, HashSet<string> armors) => BattleScriptRunner.Programs(content, Parser, "armors", armors);

    public int VisibilityUnit(in BattleVisibilityInputs inputs, int quality)
    {
        var viewer = inputs.Viewer;
        viewer.EnsureBound(inputs.Battle.RequiredRules);
        var armorType = viewer.Armor?.Type ?? throw new InvalidOperationException($"Battle unit {viewer.Id} wears armor {viewer.ArmorId}, which does not exist.");
        if (!_byArmor.TryGetValue(armorType, out var script)) _byArmor[armorType] = script = _runner.Find(Parser, "armors", armorType);
        if (script is null) return quality;
        var host = inputs.Battle.ScriptHost ??= new BattleScriptHost(inputs.Battle, _runner.Tags);
        var values = script.Inputs;
        values[Quality] = ScriptRuntimeValue.FromScalar(quality);
        values[DistanceIn] = ScriptRuntimeValue.FromScalar(inputs.Distance);
        values[DistanceMaxIn] = ScriptRuntimeValue.FromScalar(inputs.DistanceMax);
        values[DistanceTargetMaxIn] = ScriptRuntimeValue.FromScalar(inputs.DistanceTargetMax);
        values[SmokeIn] = ScriptRuntimeValue.FromScalar(inputs.Smoke);
        values[FireIn] = ScriptRuntimeValue.FromScalar(inputs.Fire);
        values[SmokeNearIn] = ScriptRuntimeValue.FromScalar(inputs.SmokeNearObserver);
        values[FireNearIn] = ScriptRuntimeValue.FromScalar(inputs.FireNearObserver);
        values[ObserverIn] = ScriptRuntimeValue.FromReference(inputs.Viewer);
        values[TargetIn] = ScriptRuntimeValue.FromReference(inputs.Target);
        values[TileIn] = ScriptRuntimeValue.FromReference(host.Tile(inputs.Tile));
        values[RulesIn] = ScriptRuntimeValue.FromReference(inputs.Battle.RequiredRules);
        // The outputs: the visibility quality and the visibility mode tag (null; the engine reads only the first).
        script.Outputs[0] = ScriptRuntimeValue.FromScalar(quality);
        script.Outputs[1] = ScriptRuntimeValue.FromScalar(0);
        script.Run(inputs.Battle);
        return script.Outputs[0].Scalar;
    }
}
