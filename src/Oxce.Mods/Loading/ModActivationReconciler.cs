using Oxce.Core.Diagnostics;
using Oxce.Mods.Discovery;

namespace Oxce.Mods.Loading;

public sealed class ModActivationState
{
    internal ModActivationState(string activeMasterId, IEnumerable<ModActivation> activations)
    {
        ActiveMasterId = activeMasterId;
        Activations = Array.AsReadOnly(activations.ToArray());
    }

    public string ActiveMasterId { get; }

    public IReadOnlyList<ModActivation> Activations { get; }
}

/// <summary>
/// The saved mod list against the mods that are there (<c>Options::refreshMods</c>, <c>Options.cpp:975-1102</c>): a missing mod leaves the list, the masters come before the add-ons, a
/// new mod joins switched off (a master at the front, an add-on at the end) and exactly one master is active.
/// </summary>
public static class ModActivationReconciler
{
    /// <param name="catalog">The mods that can be loaded.</param>
    /// <param name="persistedActivations">The saved list; an ID named twice counts at its first place.</param>
    /// <param name="preferredMasterId"><c>_masterMod</c> as <c>-master</c> sets it: the only listed master that may be active. One that is not in the list yet is not chosen, as in the reference.</param>
    /// <param name="diagnostics">Receives what was repaired.</param>
    public static ModActivationState Reconcile(
        ModCatalog catalog,
        IEnumerable<ModActivation> persistedActivations,
        string? preferredMasterId = null,
        IDiagnosticSink? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(persistedActivations);
        diagnostics ??= NullDiagnosticSink.Instance;
        var mods = new List<ModActivation>();
        var misplacedMasters = new List<ModActivation>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var addOnFound = false;
        foreach (var activation in persistedActivations)
        {
            if (!catalog.Mods.TryGetValue(activation.Id, out var candidate))
            {
                Report(ModDiagnosticCodes.MissingActivation, DiagnosticSeverity.Trace, $"Removed persisted activation for unavailable mod '{activation.Id}'.", activation.Id);
                continue;
            }

            if (!seen.Add(activation.Id))
            {
                continue;
            }

            addOnFound |= !candidate.Metadata.IsMaster;
            var misplaced = candidate.Metadata.IsMaster && addOnFound;
            if (misplaced)
            {
                Report(ModDiagnosticCodes.MisplacedMaster, DiagnosticSeverity.Error, $"Master mod '{activation.Id}' stood after an add-on in the list; it was moved to the front.", activation.Id);
            }

            (misplaced ? misplacedMasters : mods).Add(activation);
        }

        // Each is inserted at the beginning, in ID order, so the last ID ends up first.
        foreach (var master in misplacedMasters.OrderBy(static activation => activation.Id, StringComparer.Ordinal))
        {
            mods.Insert(0, master);
        }

        string? activeMasterId = null;
        string? inactiveMasterId = null;
        foreach (var (id, candidate) in catalog.Mods.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            var index = mods.FindIndex(activation => string.Equals(activation.Id, id, StringComparison.Ordinal));
            if (index < 0)
            {
                var added = new ModActivation(id, false);
                if (!candidate.Metadata.IsMaster)
                {
                    mods.Add(added);
                    continue;
                }

                mods.Insert(0, added);
                inactiveMasterId ??= id;
                continue;
            }

            if (!candidate.Metadata.IsMaster)
            {
                continue;
            }

            var enabled = string.IsNullOrEmpty(preferredMasterId)
                ? mods[index].Enabled
                : string.Equals(id, preferredMasterId, StringComparison.Ordinal);
            if (enabled && activeMasterId is not null)
            {
                Report(ModDiagnosticCodes.MultipleActiveMasters, DiagnosticSeverity.Warning, $"Too many active masters; '{activeMasterId}' stays and '{id}' is switched off.", id);
                enabled = false;
            }
            else if (enabled)
            {
                activeMasterId = id;
            }
            else if (inactiveMasterId is null || id is "xcom1" or "xcom2")
            {
                // The standard masters are preferred to a third party's, which may be broken.
                inactiveMasterId = id;
            }

            mods[index] = new ModActivation(id, enabled);
        }

        if (activeMasterId is null)
        {
            if (inactiveMasterId is null)
            {
                const string message = "No X-COM installations found";
                diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.NoAvailableMaster, DiagnosticSeverity.Error, message));
                throw new InvalidDataException(message);
            }

            activeMasterId = inactiveMasterId;
            Report(ModDiagnosticCodes.MasterActivated, DiagnosticSeverity.Information, $"No master was active; '{activeMasterId}' was switched on.", activeMasterId);
            mods[mods.FindIndex(activation => string.Equals(activation.Id, activeMasterId, StringComparison.Ordinal))] = new ModActivation(activeMasterId, true);
        }

        return new ModActivationState(activeMasterId, mods);

        void Report(string code, DiagnosticSeverity severity, string message, string modId) =>
            diagnostics.Report(new DiagnosticEvent(code, severity, message, context: new DiagnosticContext(ModId: modId)));
    }
}
