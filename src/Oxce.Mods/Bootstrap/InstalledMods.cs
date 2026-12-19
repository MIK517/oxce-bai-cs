using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Mods.Discovery;
using Oxce.Mods.Loading;

namespace Oxce.Mods.Bootstrap;

/// <summary>
/// The mods the game can load and the player's list of them, as the game's start finds them (<c>Options::refreshMods</c>, <c>Options.cpp:937-1103</c>): the data folder's
/// <c>standard</c>, then the user folder's <c>mods</c>. The developer commands do not use it (ADR 0054).
/// </summary>
public sealed class InstalledMods
{
    private InstalledMods(string dataFolder, string userFolder, ModCatalog catalog, ModActivationState activation)
    {
        DataFolder = dataFolder;
        UserFolder = userFolder;
        Catalog = catalog;
        Activation = activation;
    }

    public string DataFolder { get; }

    public string UserFolder { get; }

    public ModCatalog Catalog { get; }

    /// <summary>The repaired list, as it was saved, and its active master.</summary>
    public ModActivationState Activation { get; }

    /// <summary>
    /// <c>Options::getActiveMods</c>: the IDs switched on that the active master allows, in the list's order. A mod of another master stays switched on in the list and is not loaded.
    /// </summary>
    public IReadOnlyList<string> ActiveMods => Activation.Activations
        .Where(activation => activation.Enabled && Catalog.Mods[activation.Id].Metadata.CanActivate(Activation.ActiveMasterId))
        .Select(static activation => activation.Id)
        .ToArray();

    /// <summary>The player's folder for mods (<c>setFolders</c>), created once at the start, before the options are read and any mod is looked for.</summary>
    public static void CreateModsFolder(string userFolder, IDiagnosticSink diagnostics)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userFolder);
        ArgumentNullException.ThrowIfNull(diagnostics);
        CreateFolder(userFolder, "mods", diagnostics);
    }

    /// <summary>
    /// Scans both folders, repairs the saved list (the installed games' masters when there is none) and saves it with the options.
    /// </summary>
    /// <param name="dataFolder">The folder with <c>standard</c> and <c>common</c>.</param>
    /// <param name="userFolder">The player's folder, searched before the data folder for the game's own files.</param>
    /// <param name="store">The options file.</param>
    /// <param name="preferredMasterId">The <c>-master</c> argument at the first start; null after a restart (<c>Options::reload</c>).</param>
    /// <param name="diagnostics">Receives every mod that was left out and every repair.</param>
    /// <param name="workingFolder">The last place for the game's own files; null for the process's working directory, as in the reference.</param>
    /// <param name="cancellationToken">Stops the scan.</param>
    /// <exception cref="InvalidDataException">No master can be loaded, or a mod's <c>metadata.yml</c> cannot be read: the start fails and the saved list stays.</exception>
    public static InstalledMods Refresh(
        string dataFolder,
        string userFolder,
        IUserOptionsStore store,
        string? preferredMasterId = null,
        IDiagnosticSink? diagnostics = null,
        string? workingFolder = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(userFolder);
        ArgumentNullException.ThrowIfNull(store);
        diagnostics ??= NullDiagnosticSink.Instance;
        dataFolder = Path.GetFullPath(dataFolder);
        userFolder = Path.GetFullPath(userFolder);
        workingFolder = Path.GetFullPath(workingFolder ?? Environment.CurrentDirectory);

        var errors = new FirstErrorSink(diagnostics);
        var discovery = ModDiscovery.Scan(
            [
                new ModScanLocation(Path.Combine(dataFolder, "standard"))
                {
                    ArchivePath = Path.Combine(dataFolder, "standard.zip"),
                    IsRequired = false,
                    StandardModsOnly = true,
                },
                new ModScanLocation(Path.Combine(userFolder, "mods"))
                {
                    ArchivePath = Path.Combine(userFolder, "mods.zip"),
                    IsRequired = false,
                },
            ],
            errors,
            new ModDiscoveryOptions
            {
                ExternalResourceRoots = [userFolder],
                DataFolder = dataFolder,
                WorkingFolder = workingFolder,
                ValidationMode = InputValidationMode.Compatibility,
                CancellationToken = cancellationToken,
            });
        var catalog = ModCatalog.Create(discovery, errors);
        if (errors.Message is { } message)
        {
            throw new InvalidDataException(message);
        }

        var saved = store.LoadMods()?.Select(static mod => new ModActivation(mod.Id, mod.Active)) ?? GameFolders.DefaultMods(dataFolder, userFolder, workingFolder);
        var activation = ModActivationReconciler.Reconcile(catalog, saved, preferredMasterId, diagnostics);
        try
        {
            store.Save(store.Load(), activation.Activations.Select(static mod => new UserModEntry(mod.Id, mod.Enabled)).ToArray());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ReportNotWritten("the options file", exception, diagnostics);
        }

        return new InstalledMods(dataFolder, userFolder, catalog, activation);
    }

    /// <summary>The request that loads the active mods with the reference's checks and, once they pass, creates the masters' folders.</summary>
    public InstallationLoadRequest CreateLoadRequest(ModEngineIdentity engineIdentity) =>
        new(DataFolder, Activation.ActiveMasterId, ActiveMods, engineIdentity, InputValidationMode.Compatibility) { Mods = this };

    /// <summary><c>userSplitMasters</c>: one folder in the user folder for each master, for its saves.</summary>
    internal void CreateMasterFolders(IDiagnosticSink diagnostics)
    {
        foreach (var mod in Catalog.Mods.Values.Where(static mod => mod.Metadata.IsMaster).OrderBy(static mod => mod.Metadata.Id, StringComparer.Ordinal))
        {
            CreateFolder(UserFolder, mod.Metadata.Id, diagnostics);
        }
    }

    /// <summary>The end of <c>updateMods</c>: the active mods and their versions, for the log, once the checks have passed.</summary>
    internal void ReportActiveMods(IDiagnosticSink diagnostics)
    {
        diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.ActiveMods, DiagnosticSeverity.Information, "Active mods:"));
        foreach (var id in ActiveMods)
        {
            diagnostics.Report(new DiagnosticEvent(
                ModDiagnosticCodes.ActiveMods, DiagnosticSeverity.Information, $"- {id} v{Catalog.Mods[id].Metadata.VersionDisplay}", context: new DiagnosticContext(ModId: id)));
        }
    }

    private static void CreateFolder(string parent, string name, IDiagnosticSink diagnostics)
    {
        // A mod's ID is the mod author's text: it names a folder in the user folder and nothing outside it.
        if (name is "" or "." or ".." || name.AsSpan().ContainsAny('/', '\\', ':') || name.Contains('\0', StringComparison.Ordinal))
        {
            diagnostics.Report(new DiagnosticEvent(
                ModDiagnosticCodes.UserFolderNotWritten, DiagnosticSeverity.Warning, $"'{name}' cannot name a folder in the user folder."));
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.Combine(parent, name));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ReportNotWritten($"the folder '{name}'", exception, diagnostics);
        }
    }

    private static void ReportNotWritten(string what, Exception exception, IDiagnosticSink diagnostics) => diagnostics.Report(new DiagnosticEvent(
        ModDiagnosticCodes.UserFolderNotWritten, DiagnosticSeverity.Warning, $"Could not write {what} in the user folder: {exception.Message}"));

    private sealed class FirstErrorSink(IDiagnosticSink destination) : IDiagnosticSink
    {
        public string? Message { get; private set; }

        public void Report(DiagnosticEvent diagnostic)
        {
            if (diagnostic.Severity >= DiagnosticSeverity.Error)
            {
                Message ??= diagnostic.Message;
            }

            destination.Report(diagnostic);
        }
    }
}
