using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Formats.Yaml;
using Oxce.Mods.Files;
using Oxce.Mods.Metadata;

namespace Oxce.Mods.Discovery;

public static class ModDiscovery
{
    public static ModDiscoveryResult ScanDirectory(
        string modsDirectory,
        IDiagnosticSink? diagnostics = null,
        ModDiscoveryOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modsDirectory);
        return Scan([new ModScanLocation(modsDirectory)], diagnostics, options);
    }

    /// <summary>
    /// Scans the locations in order as one set of mods: an ID found again is skipped, in whichever location it is, and the external resources are mapped after the last
    /// location (<c>Options::refreshMods</c>: <c>scanModDir</c> per location, then <c>checkModsDependencies</c>).
    /// </summary>
    public static ModDiscoveryResult Scan(
        IReadOnlyList<ModScanLocation> locations,
        IDiagnosticSink? diagnostics = null,
        ModDiscoveryOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(locations);
        diagnostics ??= NullDiagnosticSink.Instance;
        options ??= new ModDiscoveryOptions();
        options.Validate();
        var mods = new List<ModCandidate>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var rejected = 0;
        foreach (var location in locations)
        {
            ScanLocation(location, ids, mods, ref rejected, diagnostics, options);
        }

        return MapExternalResources(mods, rejected, diagnostics, options);
    }

    private static void ScanLocation(
        ModScanLocation location,
        HashSet<string> ids,
        List<ModCandidate> mods,
        ref int rejected,
        IDiagnosticSink diagnostics,
        ModDiscoveryOptions options)
    {
        var compatibility = options.ValidationMode == InputValidationMode.Compatibility;
        var leftOut = LeftOut(options);
        var root = Path.GetFullPath(location.DirectoryPath);
        var directoryExists = Directory.Exists(root);
        if (!directoryExists && location.IsRequired)
        {
            throw new DirectoryNotFoundException($"Mod directory '{root}' was not found.");
        }

        var files = directoryExists ? Directory.EnumerateFiles(root).Order(StringComparer.Ordinal).ToArray() : [];
        if (location.StandardModsOnly)
        {
            foreach (var file in files)
            {
                ReportInvalidStandardMod(file, diagnostics);
                ++rejected;
            }

            files = [];
        }

        // The ZIP of the whole folder (mods.zip) comes before the folder, whatever is in it. The reference opens every file of the folder as a ZIP, whatever its name; strict
        // mode takes those named so.
        var archives = files
            .Where(path => compatibility || IsNamedZip(path))
            .Prepend(location.ArchivePath)
            .OfType<string>()
            .Where(File.Exists)
            .ToArray();
        if (archives.Count(IsNamedZip) > options.MaximumArchives)
        {
            throw new InvalidDataException(
                $"Mod directory '{root}' exceeds the {options.MaximumArchives}-archive limit.");
        }

        var directories = directoryExists
            ? Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal).ToArray()
            : [];

        // The reference scans archives before directories, so a duplicate directory mod cannot
        // replace an already-discovered ZIP mod with the same ID.
        foreach (var archivePath in archives)
        {
            options.CancellationToken.ThrowIfCancellationRequested();
            try
            {
                var archive = ZipArchiveIndex.Read(archivePath, options.ArchiveScan);
                if (archive.RejectedEntryCount != 0)
                {
                    Report(
                        diagnostics,
                        ModDiagnosticCodes.UnsafeArchiveEntry,
                        DiagnosticSeverity.Warning,
                        $"Ignored {archive.RejectedEntryCount} unsafe or unsupported path(s) in ZIP archive '{Path.GetFileName(archivePath)}'.",
                        archivePath,
                        Path.GetFileNameWithoutExtension(archivePath));
                }

                var prefixes = FindModPrefixes(archive);
                if (prefixes.Count == 0)
                {
                    Report(
                        diagnostics,
                        ModDiagnosticCodes.MissingMetadata,
                        DiagnosticSeverity.Warning,
                        $"No top-level metadata.yml was found in ZIP archive '{Path.GetFileName(archivePath)}'.",
                        archivePath,
                        Path.GetFileNameWithoutExtension(archivePath));
                    ++rejected;
                    continue;
                }

                foreach (var prefix in prefixes)
                {
                    options.CancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        // The reference maps the files before it reads the metadata, so a mod of one file is left out whatever its metadata is.
                        if (compatibility && CountFiles(archive, prefix) <= 1)
                        {
                            throw ModLeftOutException.WithoutContent(prefix.Length == 0 ? Path.GetFileName(archivePath) : prefix);
                        }

                        var candidate = ReadArchiveCandidate(archive, prefix, diagnostics, options);
                        if (!TryAdd(candidate, ids, mods, diagnostics, leftOut))
                        {
                            ++rejected;
                        }
                    }
                    catch (Exception exception) when (IsDiscoveryFailure(exception))
                    {
                        var modName = prefix.Length == 0 ? Path.GetFileName(archivePath) : prefix;
                        Report(
                            diagnostics,
                            ModDiagnosticCodes.InvalidMetadata,
                            exception is ModMetadataRootException or ModLeftOutException ? leftOut : DiagnosticSeverity.Error,
                            $"Could not load metadata for ZIP mod '{modName}': {exception.Message}",
                            $"{archivePath}!/{(prefix.Length == 0 ? string.Empty : prefix + "/")}metadata.yml",
                            modName);
                        ++rejected;
                    }
                }
            }
            catch (Exception exception) when (IsDiscoveryFailure(exception))
            {
                Report(
                    diagnostics,
                    ModDiagnosticCodes.InvalidArchive,
                    leftOut,
                    $"Could not load mod ZIP '{Path.GetFileName(archivePath)}': {exception.Message}",
                    archivePath,
                    Path.GetFileNameWithoutExtension(archivePath));
                ++rejected;
            }
        }

        foreach (var directory in directories)
        {
            options.CancellationToken.ThrowIfCancellationRequested();
            var fallbackId = Path.GetFileName(directory);
            if (location.StandardModsOnly && !GameFolders.StandardMods.Contains(fallbackId))
            {
                ReportInvalidStandardMod(directory, diagnostics);
                ++rejected;
                continue;
            }

            string? metadataPath;
            try
            {
                metadataPath = FindMetadataPath(directory);
            }
            catch (Exception exception) when (IsDiscoveryFailure(exception))
            {
                // A link to a folder that is gone, or a folder the player may not read.
                Report(
                    diagnostics,
                    ModDiagnosticCodes.MissingMetadata,
                    leftOut,
                    $"Could not read mod directory '{fallbackId}': {exception.Message}",
                    directory,
                    fallbackId);
                ++rejected;
                continue;
            }

            if (metadataPath is null)
            {
                Report(
                    diagnostics,
                    ModDiagnosticCodes.MissingMetadata,
                    DiagnosticSeverity.Warning,
                    $"No metadata.yml was found in mod directory '{fallbackId}'.",
                    directory,
                    fallbackId);
                ++rejected;
                continue;
            }

            var readingMetadata = false;
            try
            {
                // mapPlainDir maps a folder of more than one file only, subfolders included.
                var layerScan = WithCancellation(options.LayerScan, options.CancellationToken);
                if (compatibility && !VirtualFileLayer.EnumerateFiles(directory, layerScan).Skip(1).Any())
                {
                    throw ModLeftOutException.WithoutContent(fallbackId);
                }

                readingMetadata = true;
                var metadata = ModMetadataReader.ReadFile(
                    metadataPath,
                    directory,
                    diagnostics,
                    options.MetadataYaml);
                RequireId(metadata);
                readingMetadata = false;
                var layer = VirtualFileLayer.ScanDirectory(
                    directory,
                    fallbackId,
                    metadata.Id,
                    layerScan);
                if (!TryAdd(new ModCandidate(metadata, layer), ids, mods, diagnostics, leftOut))
                {
                    ++rejected;
                }
            }
            catch (Exception exception) when (IsDiscoveryFailure(exception))
            {
                var source = exception is YamlFormatException yamlException
                    ? yamlException.Span
                    : FileStart(metadataPath);
                diagnostics.Report(new DiagnosticEvent(
                    ModDiagnosticCodes.InvalidMetadata,
                    readingMetadata && exception is not (ModMetadataRootException or ModLeftOutException) ? DiagnosticSeverity.Error : leftOut,
                    $"Could not load metadata for mod directory '{fallbackId}': {exception.Message}",
                    source,
                    new DiagnosticContext(LayerId: fallbackId, ModId: fallbackId)));
                ++rejected;
            }
        }

        EnsureModLimit(mods.Count, root, options.MaximumMods);
    }

    private static ModDiscoveryResult MapExternalResources(
        List<ModCandidate> mods,
        int rejected,
        IDiagnosticSink diagnostics,
        ModDiscoveryOptions options)
    {
        var resolved = new List<ModCandidate>(mods.Count);
        var resourceRoots = options.ExternalResourceRoots.Select(Path.GetFullPath).ToArray();
        foreach (var candidate in mods)
        {
            options.CancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (ExternalResourceMapper.TryMap(candidate, resourceRoots, options, out var mapped, out var missingResource))
                {
                    resolved.Add(mapped!);
                    continue;
                }

                Report(
                    diagnostics,
                    ModDiagnosticCodes.MissingExternalResource,
                    DiagnosticSeverity.Warning,
                    $"Mod '{candidate.Metadata.Id}' requires external resource '{missingResource}', but no usable directory or ZIP was found.",
                    candidate.Metadata.Path,
                    candidate.Metadata.Id);
                ++rejected;
            }
            catch (Exception exception) when (IsDiscoveryFailure(exception) || exception is ArgumentException)
            {
                Report(
                    diagnostics,
                    ModDiagnosticCodes.MissingExternalResource,
                    LeftOut(options),
                    $"Could not map external resources for mod '{candidate.Metadata.Id}': {exception.Message}",
                    candidate.Metadata.Path,
                    candidate.Metadata.Id);
                ++rejected;
            }
        }

        return new ModDiscoveryResult(
            resolved,
            rejected,
            () => ExternalResourceMapper.MapCommon(resourceRoots, options));
    }

    /// <summary>The severity of a mod that is left out: the reference logs it and starts, strict mode fails.</summary>
    private static DiagnosticSeverity LeftOut(ModDiscoveryOptions options) =>
        options.ValidationMode == InputValidationMode.Compatibility ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error;

    private static bool IsNamedZip(string path) => string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase);

    // A single-mod ZIP has the prefix "", so the layer is named after the archive.
    private static int CountFiles(ZipArchiveIndex archive, string prefix) =>
        archive.CreateLayer(prefix, new VirtualFileProvenance(archive.ArchivePath, null, archive.ArchivePath)).MappedFileCount;

    /// <summary>The list, the save and the user folder name a mod by its ID, so one without is left out (ADR 0054); the reference loads it under the empty name.</summary>
    private static void RequireId(ModMetadata metadata)
    {
        if (string.IsNullOrWhiteSpace(metadata.Id))
        {
            throw new ModLeftOutException("its 'id' is empty.");
        }
    }

    private static void ReportInvalidStandardMod(string path, IDiagnosticSink diagnostics) => Report(
        diagnostics,
        ModDiagnosticCodes.InvalidStandardMod,
        DiagnosticSeverity.Warning,
        $"'{Path.GetFileName(path)}' is no standard mod; the folder is for the game's own mods only. Skipped.",
        path,
        Path.GetFileName(path));

    private static DirectoryScanOptions WithCancellation(
        DirectoryScanOptions source,
        CancellationToken cancellationToken) => new()
        {
            MaximumFiles = source.MaximumFiles,
            MaximumDepth = source.MaximumDepth,
            MaximumRelativePathLength = source.MaximumRelativePathLength,
            IgnoreRulesets = source.IgnoreRulesets,
            CancellationToken = cancellationToken,
        };

    private static ModCandidate ReadArchiveCandidate(
        ZipArchiveIndex archive,
        string prefix,
        IDiagnosticSink diagnostics,
        ModDiscoveryOptions options)
    {
        var metadataPath = prefix.Length == 0
            ? "metadata.yml"
            : $"{VirtualPath.NormalizeDirectory(prefix)}/metadata.yml";
        var descriptor = archive.Entries.Last(entry => string.Equals(
            entry.CanonicalPath,
            metadataPath,
            StringComparison.Ordinal));
        var sourcePath = $"{archive.ArchivePath}!/{descriptor.EntryName.Replace('\\', '/')}";
        var metadataSource = VirtualFileSource.FromZip(
            "metadata.yml",
            sourcePath,
            archive.ArchivePath,
            descriptor.Index,
            descriptor.EntryName);
        var fallbackId = prefix.Length == 0
            ? Path.GetFileNameWithoutExtension(archive.ArchivePath)
            : prefix;
        var modPath = prefix.Length == 0
            ? archive.ArchivePath
            : Path.Combine(archive.ArchivePath, prefix);
        using var metadataStream = metadataSource.OpenRead();
        var metadata = ModMetadataReader.Read(
            metadataStream,
            sourcePath,
            modPath,
            diagnostics,
            options.MetadataYaml);
        RequireId(metadata);
        var layer = archive.CreateLayer(
            prefix,
            new VirtualFileProvenance($"zip:{Path.GetFileName(archive.ArchivePath)}:{fallbackId}", metadata.Id, modPath));
        // In compatibility mode the count before files that collide in case is the reference's (mapZip's mapped_count), done already.
        if (options.ValidationMode != InputValidationMode.Compatibility && layer.Entries.Count() + layer.Rulesets.Count <= 1)
        {
            throw new InvalidDataException($"ZIP mod '{fallbackId}' does not contain any content beyond metadata.yml.");
        }

        return new ModCandidate(metadata, layer);
    }

    private static List<string> FindModPrefixes(ZipArchiveIndex archive)
    {
        if (archive.Entries.Any(entry => string.Equals(entry.CanonicalPath, "metadata.yml", StringComparison.Ordinal)))
        {
            return [string.Empty];
        }

        var prefixes = new List<string>();
        foreach (var prefix in archive.TopLevelDirectories)
        {
            var canonicalPrefix = VirtualPath.NormalizeDirectory(prefix);
            if (!archive.Entries.Any(entry => string.Equals(
                entry.CanonicalPath,
                $"{canonicalPrefix}/metadata.yml",
                StringComparison.Ordinal)))
            {
                continue;
            }

            prefixes.Add(prefix);
        }

        return prefixes;
    }

    private static bool TryAdd(
        ModCandidate candidate,
        HashSet<string> ids,
        List<ModCandidate> mods,
        IDiagnosticSink diagnostics,
        DiagnosticSeverity duplicateSeverity)
    {
        if (ids.Add(candidate.Metadata.Id))
        {
            mods.Add(candidate);
            return true;
        }

        Report(
            diagnostics,
            ModDiagnosticCodes.DuplicateId,
            duplicateSeverity,
            $"Mod ID '{candidate.Metadata.Id}' is already mapped; skipping '{candidate.Metadata.Path}'.",
            candidate.Metadata.Path,
            candidate.Metadata.Id);
        return false;
    }

    private static string? FindMetadataPath(string directory) => Directory.EnumerateFiles(directory)
        .Where(path => string.Equals(Path.GetFileName(path), "metadata.yml", StringComparison.OrdinalIgnoreCase))
        .Order(StringComparer.Ordinal)
        .LastOrDefault();

    private static void EnsureModLimit(int count, string root, int maximum)
    {
        if (count > maximum)
        {
            throw new InvalidDataException($"Mod directory '{root}' exceeds the {maximum}-mod limit.");
        }
    }

    /// <summary>A mod that cannot be used though its metadata can be read: it is left out and the start goes on.</summary>
    private sealed class ModLeftOutException(string message) : IOException(message)
    {
        public static ModLeftOutException WithoutContent(string mod) => new($"'{mod}' holds no file beside its metadata.");
    }

    private static bool IsDiscoveryFailure(Exception exception) =>
        exception is YamlFormatException or InvalidDataException or IOException or UnauthorizedAccessException;

    private static void Report(
        IDiagnosticSink diagnostics,
        string code,
        DiagnosticSeverity severity,
        string message,
        string sourcePath,
        string modId) => diagnostics.Report(new DiagnosticEvent(
            code,
            severity,
            message,
            FileStart(sourcePath),
            new DiagnosticContext(LayerId: modId, ModId: modId)));

    private static SourceSpan FileStart(string path) => new(
        path,
        new SourcePosition(1, 1, 0),
        new SourcePosition(1, 1, 0));
}
