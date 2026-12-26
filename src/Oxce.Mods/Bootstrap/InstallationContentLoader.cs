using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Formats.Yaml;
using Oxce.Mods.Discovery;
using Oxce.Mods.Files;
using Oxce.Mods.Loading;
using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;

namespace Oxce.Mods.Bootstrap;

public enum InstallationLoadStage
{
    Discovery,
    Planning,
    CacheLookup,
    Parsing,
    Composition,
    TypeAndLink,
    ResourceResolution,
    ScriptCompilation,
    RuntimeRuleLinking,
    Completed,
}

public enum InstallationLoadFailureKind
{
    Cancelled,
    InvalidRequest,
    Discovery,
    Planning,
    ContentBuild,
}

public readonly record struct InstallationLoadProgress(InstallationLoadStage Stage);

public sealed record InstallationLoadFailure(
    InstallationLoadFailureKind Kind,
    InstallationLoadStage Stage,
    string Message);

public sealed class InstallationLoadRequest
{
    public InstallationLoadRequest(
        string installationRoot,
        string masterId,
        IEnumerable<string> activeMods,
        ModEngineIdentity engineIdentity,
        InputValidationMode validationMode = InputValidationMode.Strict)
    {
        InstallationRoot = installationRoot;
        MasterId = masterId;
        ActiveMods = Array.AsReadOnly(activeMods?.ToArray() ?? throw new ArgumentNullException(nameof(activeMods)));
        EngineIdentity = engineIdentity;
        ValidationMode = validationMode;
    }

    public string InstallationRoot { get; }
    public string MasterId { get; }
    public IReadOnlyList<string> ActiveMods { get; }
    public ModEngineIdentity EngineIdentity { get; }

    /// <summary>Strict (default) or reference-compatible handling of malformed input (ADR 0026).</summary>
    public InputValidationMode ValidationMode { get; }

    public static InstallationLoadRequest ForMasterAndAddOn(
        string installationRoot,
        string masterId,
        string addOnId,
        ModEngineIdentity engineIdentity,
        InputValidationMode validationMode = InputValidationMode.Strict) => new(
            installationRoot,
            masterId,
            addOnId == "-" ? [masterId] : [masterId, addOnId],
            engineIdentity,
            validationMode);

    /// <summary>The scanned mods of the game's start (<see cref="InstalledMods.CreateLoadRequest"/>); null for a developer command, which scans the installation's own <c>user/mods</c>.</summary>
    internal InstalledMods? Mods { get; init; }

    /// <summary>The folder of the compiled content cache: the player's, or the installation's <c>user</c> folder for a developer command.</summary>
    internal string UserFolder => Mods?.UserFolder ?? Path.Combine(ValidateAndGetRoot(), "user");

    internal string ValidateAndGetRoot()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(InstallationRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(MasterId);
        ArgumentNullException.ThrowIfNull(EngineIdentity);
        ValidationMode.Validate();
        if (ActiveMods.Count == 0 || !ActiveMods.Contains(MasterId, StringComparer.Ordinal))
            throw new ArgumentException("Active mods must contain the selected master.", nameof(ActiveMods));
        if (ActiveMods.Any(string.IsNullOrWhiteSpace) ||
            ActiveMods.Distinct(StringComparer.Ordinal).Count() != ActiveMods.Count)
            throw new ArgumentException("Active mod IDs must be distinct and non-empty.", nameof(ActiveMods));
        return Path.GetFullPath(InstallationRoot);
    }
}

public sealed class InstallationContentLoadOptions
{
    public int MaximumDiagnostics { get; init; } = 100_000;
    public bool RetainCompatibilityData { get; init; }
    public ContentSnapshotOptions Content { get; init; } = new();
    public CompiledContentCacheOptions Cache { get; init; } = new();

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumDiagnostics);
        ArgumentNullException.ThrowIfNull(Content);
        ArgumentNullException.ThrowIfNull(Cache);
        Content.Validate();
        Cache.Validate();
    }
}

public sealed record InstallationPlanResult(
    ModLoadPlan? Plan,
    IReadOnlyList<DiagnosticEvent> Diagnostics,
    int ReportedDiagnosticCount,
    int DroppedDiagnosticCount,
    InstallationLoadFailure? Failure)
{
    public bool IsSuccess => Plan is not null && Failure is null;

    public string DescribeFailure(int maximumDiagnostics = 25) =>
        InstallationFailureDescription.Format(Failure, Diagnostics, maximumDiagnostics);
}

public sealed record InstallationContentLoadResult(
    RuntimeContent? Content,
    ContentCompatibilityData? CompatibilityData,
    ContentBuildMeasurements? Measurements,
    IReadOnlyList<DiagnosticEvent> Diagnostics,
    int ReportedDiagnosticCount,
    int DroppedDiagnosticCount,
    InstallationLoadFailure? Failure,
    CompiledContentCacheStatus CacheStatus = CompiledContentCacheStatus.Disabled,
    string? CacheRejectionReason = null)
{
    public InstallationStartupMeasurements StartupMeasurements { get; init; } = InstallationStartupMeasurements.Empty;

    /// <summary>
    /// The layered virtual files the content was resolved against; runtime resource access
    /// uses it instead of rediscovering the installation. Null when loading failed.
    /// </summary>
    public VirtualFileCatalog? VirtualFiles { get; init; }

    /// <summary>ModInfo::getVersionDisplay of the active master (<c>Options::getActiveMasterInfo</c>); empty when loading failed.</summary>
    public string MasterVersionDisplay { get; init; } = "";

    public bool IsSuccess => Content is not null && Failure is null;

    public string DescribeFailure(int maximumDiagnostics = 25) =>
        InstallationFailureDescription.Format(Failure, Diagnostics, maximumDiagnostics);
}

public static class InstallationPlanBuilder
{
    public static InstallationPlanResult Create(
        InstallationLoadRequest request,
        IDiagnosticSink? diagnostics = null,
        int maximumDiagnostics = 100_000,
        IProgress<InstallationLoadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumDiagnostics);
        var collector = new DiagnosticCollector(maximumDiagnostics);
        IDiagnosticSink sink = diagnostics is null
            ? collector
            : new ForwardingDiagnosticSink(diagnostics, collector);
        var stage = InstallationLoadStage.Discovery;
        try
        {
            var root = request.ValidateAndGetRoot();
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new InstallationLoadProgress(stage));
            var discovery = request.Mods is not null ? null : ModDiscovery.Scan(
                [new ModScanLocation(Path.Combine(root, "standard")), new ModScanLocation(Path.Combine(root, "user", "mods"))],
                sink,
                new ModDiscoveryOptions
                {
                    ExternalResourceRoots = [root],
                    ValidationMode = request.ValidationMode,
                    CancellationToken = cancellationToken,
                });
            if (collector.HasSeverityAtLeast(DiagnosticSeverity.Error))
                return Failure(InstallationLoadFailureKind.Discovery, stage,
                    "Installation discovery reported one or more errors.");

            stage = InstallationLoadStage.Planning;
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new InstallationLoadProgress(stage));
            var catalog = request.Mods?.Catalog ?? ModCatalog.Create(discovery!, sink);
            var plan = ModLoadPlanner.Create(
                catalog,
                request.ActiveMods.Select(static id => new ModActivation(id, true)),
                request.MasterId,
                request.EngineIdentity,
                sink,
                request.ValidationMode);
            if (!plan.IsValid || collector.HasSeverityAtLeast(DiagnosticSeverity.Error))
                return Failure(InstallationLoadFailureKind.Planning, stage,
                    request.ValidationMode == InputValidationMode.Compatibility
                        ? "Incompatible mods are active. Please upgrade OpenXcom."
                        : "The selected mod set did not produce a valid load plan.");
            request.Mods?.CreateMasterFolders(sink);
            request.Mods?.ReportActiveMods(sink);
            return new InstallationPlanResult(
                plan, collector.Snapshot(), collector.ReportedCount, collector.DroppedCount, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Failure(InstallationLoadFailureKind.Cancelled, stage, "Installation loading was cancelled.");
        }
        catch (Exception exception) when (IsExpectedFailure(exception))
        {
            var kind = exception is ArgumentException && stage == InstallationLoadStage.Discovery
                ? InstallationLoadFailureKind.InvalidRequest
                : stage == InstallationLoadStage.Discovery
                    ? InstallationLoadFailureKind.Discovery
                    : InstallationLoadFailureKind.Planning;
            return Failure(kind, stage, exception.Message);
        }

        InstallationPlanResult Failure(
            InstallationLoadFailureKind kind,
            InstallationLoadStage failedStage,
            string message) => new(
                null,
                collector.Snapshot(),
                collector.ReportedCount,
                collector.DroppedCount,
                new InstallationLoadFailure(kind, failedStage, message));
    }

    private static bool IsExpectedFailure(Exception exception) => exception is
        ArgumentException or InvalidDataException or IOException or UnauthorizedAccessException or YamlFormatException;

    private sealed class ForwardingDiagnosticSink(IDiagnosticSink destination, IDiagnosticSink collector)
        : IDiagnosticSink
    {
        public void Report(DiagnosticEvent diagnostic)
        {
            destination.Report(diagnostic);
            collector.Report(diagnostic);
        }
    }
}

public static class InstallationContentLoader
{
    public static InstallationContentLoadResult Load(
        InstallationLoadRequest request,
        InstallationContentLoadOptions? options = null,
        IProgress<InstallationLoadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        options ??= new InstallationContentLoadOptions();
        options.Validate();
        var measurements = new StartupMeasurementCollector();
        var collector = new DiagnosticCollector(options.MaximumDiagnostics);
        var stage = InstallationLoadStage.Discovery;
        var relay = new ContentProgressRelay(progress, value => stage = value);
        InstallationPlanResult plan;
        using (measurements.Measure(InstallationStartupStage.DiscoveryAndPlanning))
        {
            plan = InstallationPlanBuilder.Create(
                request, collector, options.MaximumDiagnostics, relay, cancellationToken);
        }
        if (!plan.IsSuccess)
            return Failure(plan.Failure!);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            stage = InstallationLoadStage.CacheLookup;
            progress?.Report(new InstallationLoadProgress(stage));
            if (HasOutdatedChryssalid(plan.Plan!.VirtualFiles))
            {
                collector.Report(new DiagnosticEvent(ModDiagnosticCodes.OutdatedGameData, DiagnosticSeverity.Error, "Version 1.0 data detected"));
                return Failure(new InstallationLoadFailure(InstallationLoadFailureKind.ContentBuild, stage,
                    "Invalid CHRYS.PCK, please patch your X-COM data to the latest version"));
            }
            var contentOptions = options.Content with
            {
                RetainAuditArtifact = false,
                CancellationToken = cancellationToken,
                Progress = relay,
            };
            var cacheOptions = options.Cache.Resolve(request.UserFolder);
            string? cacheKey = null;
            if (cacheOptions.DirectoryPath is not null)
            {
                using (measurements.Measure(InstallationStartupStage.CacheKey))
                    cacheKey = CompiledContentCache.ComputeKey(request, plan.Plan!, contentOptions, cancellationToken);
            }
            var cached = cacheKey is null
                ? CompiledContentCacheReadResult.Miss(CompiledContentCacheStatus.Disabled)
                : CompiledContentCache.TryRead(
                    cacheKey, plan.Plan!, cacheOptions, contentOptions, measurements, cancellationToken);
            if (cached.Content is not null)
            {
                foreach (var diagnostic in cached.Diagnostics)
                {
                    collector.Report(diagnostic);
                }
                stage = InstallationLoadStage.Completed;
                progress?.Report(new InstallationLoadProgress(stage));
                return new InstallationContentLoadResult(
                    cached.Content,
                    options.RetainCompatibilityData ? cached.CompatibilityData : null,
                    ContentBuildMeasurements.Empty,
                    collector.Snapshot(),
                    collector.ReportedCount,
                    collector.DroppedCount,
                    null,
                    cached.Status,
                    cached.RejectionReason)
                { StartupMeasurements = measurements.Snapshot(), VirtualFiles = plan.Plan!.VirtualFiles, MasterVersionDisplay = MasterVersion(plan.Plan, request.MasterId) };
            }
            ContentSnapshot snapshot;
            using (measurements.Measure(InstallationStartupStage.FreshBuild))
                snapshot = ContentSnapshotBuilder.Build(plan.Plan!, collector, options: contentOptions);
            if (!snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked) ||
                collector.HasSeverityAtLeast(DiagnosticSeverity.Error))
            {
                return new InstallationContentLoadResult(
                    null,
                    null,
                    snapshot.Measurements,
                    collector.Snapshot(),
                    collector.ReportedCount,
                    collector.DroppedCount,
                    new InstallationLoadFailure(
                        InstallationLoadFailureKind.ContentBuild,
                        stage,
                        "Installation content did not reach the runtime-linked stage."),
                    cached.Status,
                    cached.RejectionReason)
                { StartupMeasurements = measurements.Snapshot() };
            }

            if (cacheKey is not null)
            {
                using (measurements.Measure(InstallationStartupStage.CacheWrite))
                    if (CompiledContentCache.TryWrite(cacheKey, snapshot, cacheOptions, cancellationToken) is { } reason)
                        collector.Report(new DiagnosticEvent(ModDiagnosticCodes.CompiledCacheNotWritten, DiagnosticSeverity.Warning,
                            $"The compiled content could not be cached, so the next start builds it again: {reason}"));
            }
            stage = InstallationLoadStage.Completed;
            progress?.Report(new InstallationLoadProgress(stage));
            return new InstallationContentLoadResult(
                snapshot.Content,
                options.RetainCompatibilityData ? snapshot.CompatibilityData : null,
                snapshot.Measurements,
                collector.Snapshot(),
                collector.ReportedCount,
                collector.DroppedCount,
                null,
                cached.Status,
                cached.RejectionReason)
            { StartupMeasurements = measurements.Snapshot(), VirtualFiles = plan.Plan!.VirtualFiles, MasterVersionDisplay = MasterVersion(plan.Plan, request.MasterId) };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Failure(new InstallationLoadFailure(
                InstallationLoadFailureKind.Cancelled, stage, "Installation loading was cancelled."));
        }
        catch (Exception exception) when (exception is
            ArgumentException or InvalidDataException or IOException or UnauthorizedAccessException or
            YamlFormatException)
        {
            return Failure(new InstallationLoadFailure(
                InstallationLoadFailureKind.ContentBuild, stage, exception.Message));
        }

        InstallationContentLoadResult Failure(InstallationLoadFailure failure) => new(
            null,
            null,
            null,
            collector.Snapshot(),
            collector.ReportedCount,
            collector.DroppedCount,
            failure,
            CompiledContentCacheStatus.Disabled)
        { StartupMeasurements = measurements.Snapshot() };
    }

    /// <summary>
    /// Mod::loadBattlescapeResources: the chryssalid's sprites of the game's version 1.0 lack frame 225. The reference stops there
    /// while loading, so the port does before it reads a rule or its cache.
    /// </summary>
    private static bool HasOutdatedChryssalid(VirtualFileCatalog files) =>
        files.TryGet("UNITS/CHRYS.PCK", out _) && files.TryGet("UNITS/CHRYS.TAB", out var offsets) && SharedResourceInputs.ReadTabCount(offsets!, files.ValidationMode) <= 225;

    /// <summary>Options::getActiveMasterInfo: the active master itself, not a master it builds on (which the plan loads before it).</summary>
    private static string MasterVersion(ModLoadPlan plan, string masterId) =>
        plan.Groups.FirstOrDefault(group => string.Equals(group.Mod.Metadata.Id, masterId, StringComparison.Ordinal))?.Mod.Metadata.VersionDisplay ?? "";

    private sealed class ContentProgressRelay(
        IProgress<InstallationLoadProgress>? destination,
        Action<InstallationLoadStage> stageChanged) :
        IProgress<InstallationLoadProgress>, IProgress<ContentBuildProgress>
    {
        public void Report(InstallationLoadProgress value)
        {
            stageChanged(value.Stage);
            destination?.Report(value);
        }

        public void Report(ContentBuildProgress value)
        {
            if (value.Stage == ContentBuildProgressStage.Completed) return;
            var stage = value.Stage switch
            {
                ContentBuildProgressStage.Parsing => InstallationLoadStage.Parsing,
                ContentBuildProgressStage.Composition => InstallationLoadStage.Composition,
                ContentBuildProgressStage.TypeAndLink => InstallationLoadStage.TypeAndLink,
                ContentBuildProgressStage.ResourceResolution => InstallationLoadStage.ResourceResolution,
                ContentBuildProgressStage.ScriptCompilation => InstallationLoadStage.ScriptCompilation,
                ContentBuildProgressStage.RuntimeRuleLinking => InstallationLoadStage.RuntimeRuleLinking,
                _ => throw new ArgumentOutOfRangeException(nameof(value)),
            };
            Report(new InstallationLoadProgress(stage));
        }
    }
}

internal static class InstallationFailureDescription
{
    public static string Format(
        InstallationLoadFailure? failure,
        IReadOnlyList<DiagnosticEvent> diagnostics,
        int maximumDiagnostics)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumDiagnostics);
        var lines = new List<string>();
        if (failure is not null) lines.Add($"{failure.Kind} during {failure.Stage}: {failure.Message}");
        lines.AddRange(diagnostics
            .Where(static item => item.Severity >= DiagnosticSeverity.Error)
            .Take(maximumDiagnostics)
            .Select(static item => $"{item.Code}: {item.Message}"));
        return string.Join(Environment.NewLine, lines);
    }
}
