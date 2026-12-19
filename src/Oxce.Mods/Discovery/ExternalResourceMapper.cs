using Oxce.Mods.Files;

namespace Oxce.Mods.Discovery;

internal static class ExternalResourceMapper
{
    public static bool TryMap(
        ModCandidate candidate,
        IReadOnlyList<string> roots,
        ModDiscoveryOptions options,
        out ModCandidate? mapped,
        out string? missingResource)
    {
        var layers = new List<VirtualFileLayer>();
        for (var index = 0; index < candidate.Metadata.ExternalResourceDirectories.Count; ++index)
        {
            var resource = candidate.Metadata.ExternalResourceDirectories[index];
            var resourceLayers = MapResource(
                resource,
                $"{candidate.Metadata.Id}:external:{index}",
                candidate.Metadata.Id,
                roots,
                options);

            if (resourceLayers.Count == 0)
            {
                mapped = null;
                missingResource = resource;
                return false;
            }

            // Each reference push_front makes earlier metadata entries higher priority.
            layers.InsertRange(0, resourceLayers);
        }

        layers.AddRange(candidate.Layers);
        mapped = layers.Count == candidate.Layers.Count ? candidate : new ModCandidate(candidate.Metadata, layers);
        missingResource = null;
        return true;
    }

    /// <summary>
    /// Maps the installation-wide <c>common</c> resources, which the reference engine maps once
    /// below every mod (<c>FileMap::setup</c> calls <c>VFS::map_common</c> before pushing mods).
    /// </summary>
    public static IReadOnlyList<VirtualFileLayer> MapCommon(
        IReadOnlyList<string> roots,
        ModDiscoveryOptions options)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(options);
        return MapResource("common", "common", modId: null, roots, options);
    }

    /// <summary>
    /// Maps one external resource name into its ZIP and directory layers, lowest priority first.
    /// The reference requires more than one mapped file per layer (<c>mapZip</c> and
    /// <c>mapPlainDir</c> both return <c>mapped_count &gt; 1</c>).
    /// </summary>
    private static List<VirtualFileLayer> MapResource(
        string resource,
        string layerIdPrefix,
        string? modId,
        IReadOnlyList<string> roots,
        ModDiscoveryOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        _ = VirtualPath.NormalizeDirectory(resource);
        var resourceLayers = new List<VirtualFileLayer>();

        var archivePath = roots.Select(root => Path.Combine(root, resource + ".zip")).FirstOrDefault(File.Exists)
            ?? (options.DataFolder is { } archiveFolder ? GameFolders.FindArchive(archiveFolder, options.WorkingFolder, resource) : null);
        if (archivePath is not null)
        {
            var archive = ZipArchiveIndex.Read(archivePath, options.ArchiveScan);
            var prefix = archive.ContainsPrefix(resource) ? resource : string.Empty;
            var provenance = new VirtualFileProvenance(
                $"{layerIdPrefix}:zip",
                modId,
                archivePath);
            var layer = archive.CreateLayer(prefix, provenance, ignoreRulesets: true);
            if (prefix.Length != 0 && layer.MappedFileCount <= 1)
            {
                layer = archive.CreateLayer(string.Empty, provenance, ignoreRulesets: true);
            }

            if (layer.MappedFileCount > 1)
            {
                resourceLayers.Add(layer);
            }
        }

        var directoryPath = roots.Select(root => Path.Combine(root, resource)).FirstOrDefault(Directory.Exists)
            ?? (options.DataFolder is { } dataFolder ? GameFolders.FindFolder(dataFolder, options.WorkingFolder, resource) : null);
        if (directoryPath is not null)
        {
            var scan = options.LayerScan;
            var layer = VirtualFileLayer.ScanDirectory(
                directoryPath,
                $"{layerIdPrefix}:directory",
                modId,
                new DirectoryScanOptions
                {
                    MaximumFiles = scan.MaximumFiles,
                    MaximumDepth = scan.MaximumDepth,
                    MaximumRelativePathLength = scan.MaximumRelativePathLength,
                    IgnoreRulesets = true,
                    CancellationToken = options.CancellationToken,
                });
            if (layer.MappedFileCount > 1)
            {
                resourceLayers.Add(layer);
            }
        }

        return resourceLayers;
    }
}
