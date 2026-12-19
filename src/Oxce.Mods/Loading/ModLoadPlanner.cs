using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Mods.Discovery;

namespace Oxce.Mods.Loading;

/// <summary>
/// The order the enabled mods load in, each after its masters (<c>FileMap::setup</c>). Strict mode refuses any mod whose engine or master version does not fit. Compatibility
/// follows the reference's start (<c>Options::updateMods</c>, <c>ModConfirmExtendedState::isModNotValid</c>): a master is not checked, nor is a mod that is only loaded below
/// another; an add-on that needs another engine makes the plan invalid, and one that needs a newer master is warned about and loaded.
/// </summary>
public static class ModLoadPlanner
{
    public static ModLoadPlan Create(
        ModCatalog catalog,
        ModActivationState activationState,
        ModEngineIdentity engineIdentity,
        IDiagnosticSink? diagnostics = null,
        InputValidationMode validationMode = InputValidationMode.Strict)
    {
        ArgumentNullException.ThrowIfNull(activationState);
        return Create(
            catalog,
            activationState.Activations,
            activationState.ActiveMasterId,
            engineIdentity,
            diagnostics,
            validationMode);
    }

    public static ModLoadPlan Create(
        ModCatalog catalog,
        IEnumerable<ModActivation> activations,
        string activeMasterId,
        ModEngineIdentity engineIdentity,
        IDiagnosticSink? diagnostics = null,
        InputValidationMode validationMode = InputValidationMode.Strict)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        validationMode.Validate();
        ArgumentNullException.ThrowIfNull(activations);
        ArgumentException.ThrowIfNullOrWhiteSpace(activeMasterId);
        ArgumentNullException.ThrowIfNull(engineIdentity);
        diagnostics ??= NullDiagnosticSink.Instance;
        var ordered = new List<ModCandidate>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var valid = true;
        var compatibility = validationMode == InputValidationMode.Compatibility;
        if (!catalog.TryGet(activeMasterId, out var activeMaster) || !activeMaster!.Metadata.IsMaster)
        {
            throw new ArgumentException(
                $"Active master '{activeMasterId}' is not an available master mod.",
                nameof(activeMasterId));
        }

        foreach (var activation in activations)
        {
            if (!activation.Enabled)
            {
                continue;
            }

            if (!catalog.TryGet(activation.Id, out var candidate))
            {
                diagnostics.Report(new DiagnosticEvent(
                    ModDiagnosticCodes.MissingActivation,
                    DiagnosticSeverity.Warning,
                    $"Enabled mod '{activation.Id}' is not available.",
                    context: new DiagnosticContext(ModId: activation.Id)));
                continue;
            }

            if (!candidate!.Metadata.CanActivate(activeMasterId))
            {
                diagnostics.Report(Diagnostic(
                    ModDiagnosticCodes.InactiveForMaster,
                    DiagnosticSeverity.Information,
                    $"Mod '{candidate.Metadata.Id}' cannot activate for master '{activeMasterId}'.",
                    candidate,
                    activeMasterId));
                continue;
            }

            var chain = new Stack<ModCandidate>();
            var current = candidate;
            while (true)
            {
                chain.Push(current);
                if (current.Metadata.MasterId.Length == 0)
                {
                    break;
                }

                current = catalog.Mods[current.Metadata.MasterId];
            }

            while (chain.TryPop(out var item))
            {
                if (!seen.Add(item.Metadata.Id))
                {
                    continue;
                }

                if (!compatibility)
                {
                    Check(item);
                }

                ordered.Add(item);
            }

            // Whatever its place: an add-on that a master builds on may already be in the order.
            if (compatibility && !candidate.Metadata.IsMaster)
            {
                Check(candidate);
            }
        }

        var groups = ordered.Select(candidate => new ModLoadGroup(
            candidate,
            Array.AsReadOnly(candidate.Layers.SelectMany(layer => layer.Rulesets)
                .OrderByDescending(entry => entry.SourcePath, StringComparer.Ordinal)
                .ToArray())));
        return new ModLoadPlan(groups, valid, validationMode, catalog.CommonLayers);

        void Check(ModCandidate item)
        {
            if (item.Metadata.RequiredMasterVersion is not null &&
                !activeMaster.Metadata.Version.Satisfies(item.Metadata.RequiredMasterVersion))
            {
                diagnostics.Report(Diagnostic(
                    ModDiagnosticCodes.RequiredMasterVersion,
                    compatibility ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error,
                    $"Mod '{item.Metadata.Id}' requires master version '{item.Metadata.RequiredMasterVersion.Text}', " +
                    $"but active master '{activeMasterId}' is version '{activeMaster.Metadata.Version.Text}'.",
                    item,
                    activeMasterId));
                valid &= compatibility;
            }

            if (!engineIdentity.Supports(item.Metadata))
            {
                diagnostics.Report(Diagnostic(
                    ModDiagnosticCodes.RequiredExtendedEngine,
                    DiagnosticSeverity.Error,
                    $"Mod '{item.Metadata.Id}' requires engine '{item.Metadata.RequiredExtendedEngine}' " +
                    $"version '{item.Metadata.RequiredExtendedVersion}', but the application provides " +
                    $"'{engineIdentity.Name}' version '{engineIdentity.Version}'.",
                    item,
                    item.Metadata.RequiredExtendedEngine));
                valid = false;
            }
        }
    }

    private static DiagnosticEvent Diagnostic(
        string code,
        DiagnosticSeverity severity,
        string message,
        ModCandidate candidate,
        string relatedId) => new(
            code,
            severity,
            message,
            context: new DiagnosticContext(
                LayerId: candidate.Layer.Provenance.LayerId,
                ModId: candidate.Metadata.Id,
                RelatedId: relatedId));
}
