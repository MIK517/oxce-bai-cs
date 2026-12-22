using System.Collections.ObjectModel;

namespace Oxce.Mods.Files;

public sealed class VirtualFileLayer
{
    private readonly ReadOnlyDictionary<string, VirtualFileEntry> _resources;
    private readonly ReadOnlyDictionary<string, IReadOnlyList<string>> _directories;

    private VirtualFileLayer(
        VirtualFileProvenance provenance,
        Dictionary<string, VirtualFileEntry> resources,
        List<VirtualFileEntry> rulesets,
        Dictionary<string, IReadOnlyList<string>> directories,
        int mappedFileCount)
    {
        Provenance = provenance;
        _resources = new ReadOnlyDictionary<string, VirtualFileEntry>(resources);
        Rulesets = rulesets.AsReadOnly();
        _directories = new ReadOnlyDictionary<string, IReadOnlyList<string>>(directories);
        MappedFileCount = mappedFileCount;
    }

    public VirtualFileProvenance Provenance { get; }

    public IReadOnlyList<VirtualFileEntry> Rulesets { get; }

    internal IEnumerable<VirtualFileEntry> Entries => _resources.Values;

    // The reference's mapZip/mapPlainDir threshold counts files before canonical keys collide.
    internal int MappedFileCount { get; }

    public static VirtualFileLayer FromEntries(
        VirtualFileProvenance provenance,
        IEnumerable<VirtualFileSource> sources,
        bool ignoreRulesets = false)
    {
        ArgumentNullException.ThrowIfNull(provenance);
        ArgumentNullException.ThrowIfNull(sources);
        var resources = new Dictionary<string, VirtualFileEntry>(StringComparer.Ordinal);
        var rulesets = new List<VirtualFileEntry>();
        var mappedFileCount = 0;

        foreach (var source in sources)
        {
            ArgumentNullException.ThrowIfNull(source);
            var originalPath = VirtualPath.NormalizeFileSpelling(source.RelativePath);
            var canonicalPath = VirtualPath.NormalizeFile(originalPath);
            var entry = source.CreateEntry(originalPath, canonicalPath, provenance);
            if (IsRuleset(canonicalPath))
            {
                if (!ignoreRulesets)
                {
                    rulesets.Add(entry);
                    ++mappedFileCount;
                }

                continue;
            }

            resources[canonicalPath] = entry;
            ++mappedFileCount;
        }

        var directorySets = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (var canonicalPath in resources.Keys)
        {
            var separator = canonicalPath.LastIndexOf('/');
            var directory = separator < 0 ? string.Empty : canonicalPath[..separator];
            var basename = canonicalPath[(separator + 1)..];
            if (!directorySets.TryGetValue(directory, out var names))
            {
                names = new SortedSet<string>(StringComparer.Ordinal);
                directorySets.Add(directory, names);
            }

            names.Add(basename);
        }

        var directories = directorySets.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<string>)pair.Value.ToArray(),
            StringComparer.Ordinal);
        return new VirtualFileLayer(provenance, resources, rulesets, directories, mappedFileCount);
    }

    public static VirtualFileLayer ScanDirectory(
        string directory,
        string layerId,
        string? modId = null,
        DirectoryScanOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        options ??= new DirectoryScanOptions();
        options.Validate();
        var root = Path.GetFullPath(directory);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"Virtual file layer directory '{root}' was not found.");
        }

        var files = EnumerateFiles(root, options).ToList();
        files.Sort((left, right) => StringComparer.Ordinal.Compare(left.RelativePath, right.RelativePath));
        return FromEntries(
            new VirtualFileProvenance(layerId, modId, root),
            files,
            options.IgnoreRulesets);
    }

    /// <summary>
    /// The files below a folder in no order (<c>ls_r</c>). Junctions and symbolic links are followed as in the reference, except one to a folder above it, whose files are there already.
    /// </summary>
    internal static IEnumerable<VirtualFileSource> EnumerateFiles(string directory, DirectoryScanOptions options)
    {
        var root = Path.GetFullPath(directory);
        // The real folders are those the path goes through once its links are resolved, the innermost last.
        var pending = new Stack<(string Path, int Depth, string[] RealFolders)>();
        var count = 0;
        pending.Push((root, 0, [LinkTarget(root) ?? root]));
        while (pending.Count != 0)
        {
            options.CancellationToken.ThrowIfCancellationRequested();
            var current = pending.Pop();
            foreach (var child in EnumerateEntries(current.Path))
            {
                options.CancellationToken.ThrowIfCancellationRequested();
                var attributes = File.GetAttributes(child);
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    var target = (attributes & FileAttributes.ReparsePoint) != 0 ? LinkTarget(child) : null;
                    if (target is not null && current.RealFolders.Any(folder => IsWithin(folder, target)))
                    {
                        continue;
                    }

                    if (current.Depth >= options.MaximumDepth)
                    {
                        throw new InvalidDataException(
                            $"Virtual file layer '{root}' exceeds the {options.MaximumDepth}-level directory limit.");
                    }

                    pending.Push((child, current.Depth + 1, [.. current.RealFolders, target ?? Path.Combine(current.RealFolders[^1], Path.GetFileName(child))]));
                    continue;
                }

                var relativePath = Path.GetRelativePath(root, child);
                if (relativePath.Length > options.MaximumRelativePathLength)
                {
                    throw new InvalidDataException(
                        $"Virtual file path exceeds the {options.MaximumRelativePathLength}-character limit.");
                }

                if (++count > options.MaximumFiles)
                {
                    throw new InvalidDataException(
                        $"Virtual file layer '{root}' exceeds the {options.MaximumFiles}-file limit.");
                }

                yield return new VirtualFileSource(relativePath, Path.GetFullPath(child));
            }
        }

        options.CancellationToken.ThrowIfCancellationRequested();
    }

    private static string? LinkTarget(string directory) => Directory.ResolveLinkTarget(directory, returnFinalTarget: true)?.FullName;

    private static bool IsWithin(string folder, string ancestor)
    {
        var relative = Path.GetRelativePath(ancestor, folder);
        return !Path.IsPathRooted(relative) && relative.Split(Path.DirectorySeparatorChar)[0] != "..";
    }

    private static IEnumerable<string> EnumerateEntries(string directory)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(directory);
        }
        catch (DirectoryNotFoundException) when ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
        {
            // A link to a folder that is gone: the reference lists nothing there.
            return [];
        }
    }

    public bool TryGet(string relativePath, out VirtualFileEntry? entry) =>
        _resources.TryGetValue(VirtualPath.NormalizeFile(relativePath), out entry);

    internal bool TryGetCanonical(string canonicalPath, out VirtualFileEntry? entry) =>
        _resources.TryGetValue(canonicalPath, out entry);

    public IReadOnlyList<string> List(string relativeDirectory)
    {
        var canonicalDirectory = VirtualPath.NormalizeDirectory(relativeDirectory);
        return _directories.TryGetValue(canonicalDirectory, out var names) ? names : Array.Empty<string>();
    }

    private static bool IsRuleset(string canonicalPath) =>
        canonicalPath.EndsWith(".rul", StringComparison.Ordinal);
}
