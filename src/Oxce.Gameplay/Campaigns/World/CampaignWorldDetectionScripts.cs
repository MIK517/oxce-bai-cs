using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting;
using Oxce.Scripting.Api;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Events;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private readonly Dictionary<(string Rule, bool Craft), DetectionScript> _detectionScripts = [];
    private readonly Dictionary<bool, ScriptProgram> _detectionDefaults = [];
    private readonly ScriptExecutionFrame _detectionFrame = new();
    private readonly ScriptRuntimeValue[] _detectionInputs = new ScriptRuntimeValue[DetectionInputCount];

    /// <summary>The larger of the two detection parsers' input counts in the catalog (branch audit A-L3: the base's 9, the craft's 8), so a catalog change resizes the buffer.</summary>
    internal static readonly int DetectionInputCount = Math.Max(InputCountOf("detectUfoFromBase"), InputCountOf("detectUfoFromCraft"));

    private static int InputCountOf(string parser) => ReferenceScriptApiCatalog.Instance.TryGetParser(parser, out var declaration)
        ? declaration!.Inputs.Count : throw new InvalidOperationException($"The script catalog has no parser {parser}.");
    private readonly ScriptRuntimeValue[] _detectionOutputs = new ScriptRuntimeValue[2];

    /// <summary>The reference's error mode: a runtime error ends one program and the chain goes on (ADR 0045).</summary>
    private static readonly ScriptExecutionOptions DetectionOptions = new() { ContinueOnRuntimeError = true };

    private static readonly DetectionScript IdentityDetectionScript = new(null, null, null, ScriptHostBindings.Empty, []);

    private DetectionScript GetDetectionScript(string ruleId, bool fromCraft)
    {
        var key = (ruleId, fromCraft);
        if (_detectionScripts.TryGetValue(key, out var cached)) return cached;
        var built = BuildDetectionScript(ruleId, fromCraft);
        _detectionScripts.Add(key, built);
        return built;
    }

    private DetectionScript BuildDetectionScript(string ruleId, bool fromCraft)
    {
        var rules = campaign.Content.RuntimeRules;
        var rule = rules.Ufos.GetRequiredValue(ruleId);
        var parser = fromCraft ? "detectUfoFromCraft" : "detectUfoFromBase";
        var artifact = rule.Scripts.Select(handle => rules.Scripts[handle].Value.Artifact)
            .FirstOrDefault(candidate => candidate.ParserName == parser);
        var plan = campaign.Content.EventPlans.FirstOrDefault(candidate => candidate.ParserName == parser)?.Plan;
        if (artifact is null && (plan is null || plan.Count == 0))
        {
            return IdentityDetectionScript;
        }
        if (!_detectionDefaults.TryGetValue(fromCraft, out var fallback))
        {
            fallback = ScriptCompiler.Compile("return detection_type detection_chance;",
                ScriptParserDefinition.FromCatalog(parser)).Program
                ?? throw new InvalidOperationException("Could not compile identity detection script.");
            _detectionDefaults.Add(fromCraft, fallback);
        }
        var program = artifact?.Program ?? fallback;
        // The reference bounds neither a script nor an event chain; ours does, and a tick that meets a bound is refused (ADR 0045).
        var reason = plan is not null && plan.Count + 1 > ScriptLimits.DefaultMaximumEventExecutions
            ? "Detection script exceeds the supported event execution limit." : null;
        var builder = new ScriptHostBindingsBuilder();
        HashSet<int> providers = [];
        foreach (var candidate in (plan?.Before.Select(item => item.Program) ?? [])
            .Append(program).Concat(plan?.After.Select(item => item.Program) ?? []))
        {
            foreach (var binding in candidate.Bindings)
            {
                if (!DetectionBindingSupported(binding))
                {
                    reason ??= $"Detection script requires unsupported binding {binding.Name}.";
                    continue;
                }
                if (!providers.Add(binding.Id.Value)) continue;
                if (DetectionTagSupported(binding)) _ = GetDetectionTagName(binding.Parameters[2].Type.Id.Value, 0);
                builder.Add(binding.Id, (_, arguments) => InvokeDetectionBinding(binding, arguments));
            }
            _detectionFrame.Prepare(candidate);
        }
        return new DetectionScript(program, plan, reason, builder.Build(),
            program.Registers.Where(static register => register.IsInput).Select(static register => register.Name).ToArray());
    }

    private bool? _anyDetectionScript;

    /// <summary>Whether any UFO rule has a detection script that is not the identity (content is immutable, so once).</summary>
    private bool AnyDetectionScript => _anyDetectionScript ??= campaign.Content.RuntimeRules.Ufos.Rules.Any(entry =>
        !ReferenceEquals(GetDetectionScript(entry.Id, false), IdentityDetectionScript) ||
        !ReferenceEquals(GetDetectionScript(entry.Id, true), IdentityDetectionScript));

    /// <summary>
    /// Whether this tick may run a detection script that is not the identity: the half-hour pass of a campaign with a base
    /// (<c>Base::detect</c>, <c>Craft::detect</c>) with a flying or landed UFO, or a mission that can spawn one.
    /// </summary>
    private bool DetectionScriptsMayRun(CampaignTimeTrigger highest)
    {
        if (highest < CampaignTimeTrigger.ThirtyMinutes || campaign.BaseStates.Count == 0 || !AnyDetectionScript) return false;
        // A month's handlers can create the missions and UFOs its half-hour pass then detects (a mark found only after a
        // stage point would be a refusal), so a month tick is marked whenever a script could run.
        if (highest >= CampaignTimeTrigger.OneMonth) return true;
        var rules = campaign.Content.RuntimeRules;
        // A day's handler (GenerateSupplyMission, from an alien base) can create the mission whose first wave spawns in the
        // same tick's half-hour pass, so a day tick with an alien base looks at every UFO rule as well.
        IEnumerable<string> ruleIds = _missions.Count != 0 || (highest >= CampaignTimeTrigger.OneDay && _alienBases.Count != 0)
            ? rules.Ufos.Rules.Select(static entry => entry.Id)
            : _ufos.Where(static ufo => ufo.Status is UfoStatus.Flying or UfoStatus.Landed).Select(static ufo => ufo.RuleId).Distinct();
        foreach (var id in ruleIds)
            if (!ReferenceEquals(GetDetectionScript(id, false), IdentityDetectionScript) ||
                !ReferenceEquals(GetDetectionScript(id, true), IdentityDetectionScript)) return true;
        return false;
    }

    private (UfoDetectionResult Type, int Chance) RunDetectionScript(
        UfoSnapshot ufo, WorldUfoDetectionInputs caller, CampaignState.CraftState? craft = null)
    {
        var script = GetDetectionScript(ufo.RuleId, craft is not null);
        if (script.Program is not { } program) return (caller.Type, caller.Chance);
        if (script.Unavailable is not null) throw new UnsupportedTickException(script.Unavailable);
        var rules = campaign.Content.RuntimeRules;
        var ufoRule = rules.Ufos.GetRequiredValue(ufo.RuleId);
        var bonus = UfoRaceBonus(ufoRule, ufo);
        _detectionUfoStats = ufoRule.Stats;
        _detectionUfoBonus = bonus;
        _detectionDamageMaximum = unchecked(ufoRule.Stats.DamageMaximum + bonus.DamageMaximum);
        _detectionShieldCapacity = unchecked(ufoRule.Stats.ShieldCapacity + bonus.ShieldCapacity);
        var inputIndex = 0;
        foreach (var inputName in script.InputNames)
        {
            _detectionInputs[inputIndex++] = inputName switch
            {
                "already_tracked" => ScriptRuntimeValue.FromScalar(caller.AlreadyTracked ? 1 : 0),
                "distance" => ScriptRuntimeValue.FromScalar(caller.Distance),
                "radar_total_strength" => ScriptRuntimeValue.FromScalar(caller.RadarTotalStrength),
                "radar_max_distance" => ScriptRuntimeValue.FromScalar(caller.RadarMaxDistance),
                "hyperwave_total_strength" => ScriptRuntimeValue.FromScalar(caller.HyperwaveTotalStrength),
                "hyperwave_max_distance" => ScriptRuntimeValue.FromScalar(caller.HyperwaveMaxDistance),
                "ufo" => ScriptRuntimeValue.FromReference(ufo),
                "craft" => ScriptRuntimeValue.FromReference(craft),
                "geoscape_game" => ScriptRuntimeValue.FromReference(campaign),
                "rules" => ScriptRuntimeValue.FromReference(campaign.Content.RuntimeRules),
                _ => throw new InvalidOperationException("Unknown detection caller input."),
            };
        }
        _detectionOutputs[0] = ScriptRuntimeValue.FromScalar((int)caller.Type);
        _detectionOutputs[1] = ScriptRuntimeValue.FromScalar(caller.Chance);
        try
        {
            var inputs = _detectionInputs.AsSpan(0, inputIndex);
            if (script.Plan is { } plan)
            {
                var outcome = ScriptEventRunner.Execute(plan, program, _detectionOutputs, _detectionOutputs,
                    _detectionFrame, DetectionOptions, script.Providers, inputs: inputs);
                if (!outcome.Succeeded) throw new UnsupportedTickException($"Detection event failed: {outcome.FailureMessage}");
            }
            else
            {
                var outcome = ScriptVm.ExecuteWithInputs(program, _detectionOutputs, inputs, _detectionOutputs, _detectionFrame,
                    DetectionOptions, script.Providers);
                if (!outcome.Succeeded) throw new UnsupportedTickException($"Detection script failed: {outcome.FailureMessage}");
            }
            return ((UfoDetectionResult)_detectionOutputs[0].Scalar, _detectionOutputs[1].Scalar);
        }
        finally { Array.Clear(_detectionInputs); Array.Clear(_detectionOutputs); }
    }

    private sealed record DetectionScript(ScriptProgram? Program, ScriptEventPlan? Plan, string? Unavailable,
        ScriptHostBindings Providers, string[] InputNames);
}
