using System.Buffers.Binary;
using System.IO.Compression;

namespace Oxce.Mods.Files;

internal sealed record ZipEntryDescriptor(
    int Index,
    string EntryName,
    string OriginalPath,
    string CanonicalPath,
    long Length);

internal sealed class ZipArchiveIndex
{
    private ZipArchiveIndex(
        string archivePath,
        ZipEntryDescriptor[] entries,
        string[] topLevelDirectories,
        int rejectedEntryCount)
    {
        ArchivePath = archivePath;
        Entries = entries;
        TopLevelDirectories = topLevelDirectories;
        RejectedEntryCount = rejectedEntryCount;
    }

    public string ArchivePath { get; }

    public IReadOnlyList<ZipEntryDescriptor> Entries { get; }

    public IReadOnlyList<string> TopLevelDirectories { get; }

    public int RejectedEntryCount { get; }

    public static ZipArchiveIndex Read(string archivePath, ZipArchiveScanOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        options ??= new ZipArchiveScanOptions();
        options.Validate();
        var fullPath = Path.GetFullPath(archivePath);
        var archiveLength = new FileInfo(fullPath).Length;
        if (archiveLength > options.MaximumArchiveBytes)
        {
            throw new InvalidDataException(
                $"ZIP archive '{fullPath}' exceeds the {options.MaximumArchiveBytes}-byte compressed-size limit.");
        }

        using var input = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            FileOptions.SequentialScan);
        var methods = ReadCompressionMethods(input);
        input.Position = 0;
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: false);
        if (methods is not null && methods.Length != archive.Entries.Count) methods = null;
        if (archive.Entries.Count > options.MaximumEntries)
        {
            throw new InvalidDataException(
                $"ZIP archive '{fullPath}' exceeds the {options.MaximumEntries}-entry limit.");
        }

        var entries = new List<ZipEntryDescriptor>(archive.Entries.Count);
        var topLevelDirectories = new List<string>();
        var seenTopLevelDirectories = new HashSet<string>(StringComparer.Ordinal);
        var rejected = 0;
        long totalLength = 0;
        for (var index = 0; index < archive.Entries.Count; ++index)
        {
            var entry = archive.Entries[index];
            if (entry.Name.Length == 0)
            {
                var directoryName = entry.FullName.Replace('\\', '/').TrimEnd('/');
                if (directoryName.Length != 0 && !directoryName.Contains('/') &&
                    TryNormalizeEntry(directoryName, options, out var canonicalDirectory) &&
                    seenTopLevelDirectories.Add(canonicalDirectory!))
                {
                    topLevelDirectories.Add(directoryName);
                }

                continue;
            }

            // VFSLayer::mapZip leaves out what miniz cannot read: encrypted entries and methods other than stored and deflate.
            if (entry.IsEncrypted || methods is not null && methods[index] is not (StoredMethod or DeflateMethod))
            {
                continue;
            }

            if (!TryNormalizeEntry(entry.FullName, options, out var canonicalPath))
            {
                ++rejected;
                continue;
            }

            if (entry.Length > options.MaximumEntryBytes)
            {
                throw new InvalidDataException(
                    $"ZIP entry '{entry.FullName}' exceeds the {options.MaximumEntryBytes}-byte expanded-size limit.");
            }

            if (entry.Length > options.MaximumExpandedBytes - totalLength)
            {
                throw new InvalidDataException(
                    $"ZIP archive '{fullPath}' exceeds the {options.MaximumExpandedBytes}-byte expanded-size limit.");
            }

            totalLength += entry.Length;

            entries.Add(new ZipEntryDescriptor(
                index,
                entry.FullName,
                entry.FullName.Replace('\\', '/'),
                canonicalPath!,
                entry.Length));
        }

        return new ZipArchiveIndex(fullPath, entries.ToArray(), topLevelDirectories.ToArray(), rejected);
    }

    public VirtualFileLayer CreateLayer(
        string prefix,
        VirtualFileProvenance provenance,
        bool ignoreRulesets = false)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(provenance);
        var canonicalPrefix = prefix.Length == 0 ? string.Empty : VirtualPath.NormalizeDirectory(prefix) + "/";
        var prefixSegmentCount = prefix.Length == 0
            ? 0
            : prefix.Replace('\\', '/').TrimEnd('/').Count(static character => character == '/') + 1;
        var sources = Entries
            .Where(entry => canonicalPrefix.Length == 0 || entry.CanonicalPath.StartsWith(canonicalPrefix, StringComparison.Ordinal))
            .Select(entry =>
            {
                var relativePath = RemovePrefixSegments(entry.OriginalPath, prefixSegmentCount);
                return VirtualFileSource.FromZip(
                    relativePath,
                    $"{ArchivePath}!/{entry.EntryName.Replace('\\', '/')}",
                    ArchivePath,
                    entry.Index,
                    entry.EntryName);
            });
        return VirtualFileLayer.FromEntries(provenance, sources, ignoreRulesets);
    }

    private const ushort StoredMethod = 0;
    private const ushort DeflateMethod = 8;

    /// <summary>
    /// The compression method of each central directory record, in the order of <see cref="ZipArchive.Entries"/>, which does not
    /// expose it; null when the directory cannot be followed, and then every entry is kept.
    /// </summary>
    internal static ushort[]? ReadCompressionMethods(Stream input)
    {
        var length = input.Length;
        var tailLength = (int)Math.Min(length, 22 + ushort.MaxValue);
        if (tailLength < 22) return null;
        var tail = new byte[tailLength];
        input.Position = length - tailLength;
        input.ReadExactly(tail);
        var end = -1;
        for (var at = tailLength - 22; at >= 0; --at)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(at)) == 0x06054b50) { end = at; break; }
        }

        if (end < 0) return null;
        long count = BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(end + 10));
        long offset = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(end + 16));
        if (count == ushort.MaxValue || offset == uint.MaxValue)
        {
            // The ZIP64 end record, which the locator just before the end record points to.
            if (end < 20 || BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(end - 20)) != 0x07064b50) return null;
            var record = new byte[56];
            var recordAt = (long)BinaryPrimitives.ReadUInt64LittleEndian(tail.AsSpan(end - 12));
            if (recordAt < 0 || recordAt > length - record.Length) return null;
            input.Position = recordAt;
            input.ReadExactly(record);
            if (BinaryPrimitives.ReadUInt32LittleEndian(record) != 0x06064b50) return null;
            count = (long)BinaryPrimitives.ReadUInt64LittleEndian(record.AsSpan(32));
            offset = (long)BinaryPrimitives.ReadUInt64LittleEndian(record.AsSpan(48));
        }

        if (count < 0 || count > length / 46 || offset < 0 || offset > length) return null;
        var methods = new ushort[count];
        var header = new byte[46];
        input.Position = offset;
        for (var index = 0; index < count; ++index)
        {
            if (input.Position > length - header.Length) return null;
            input.ReadExactly(header);
            if (BinaryPrimitives.ReadUInt32LittleEndian(header) != 0x02014b50) return null;
            methods[index] = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(10));
            input.Position += BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(28)) +
                BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(30)) + BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(32));
        }

        return methods;
    }

    private static string RemovePrefixSegments(string path, int segmentCount)
    {
        var offset = 0;
        for (var index = 0; index < segmentCount; ++index)
        {
            offset = path.IndexOf('/', offset);
            if (offset < 0)
            {
                throw new InvalidDataException($"ZIP entry '{path}' does not contain its selected prefix.");
            }
            ++offset;
        }
        return path[offset..];
    }

    public bool ContainsPrefix(string prefix)
    {
        var canonicalPrefix = VirtualPath.NormalizeDirectory(prefix) + "/";
        return Entries.Any(entry => entry.CanonicalPath.StartsWith(canonicalPrefix, StringComparison.Ordinal));
    }

    private static bool TryNormalizeEntry(
        string entryName,
        ZipArchiveScanOptions options,
        out string? canonicalPath)
    {
        canonicalPath = null;
        var normalized = entryName.Replace('\\', '/');
        if (normalized.Length == 0 || normalized.Length > options.MaximumRelativePathLength ||
            normalized[0] == '/' || Path.IsPathRooted(normalized) || normalized.Contains(':'))
        {
            return false;
        }

        var segments = normalized.Split('/');
        if (segments.Length - 1 > options.MaximumDepth ||
            segments.Any(segment => segment.Length == 0 || segment is "." or ".." || segment.Contains('\0')))
        {
            return false;
        }

        try
        {
            canonicalPath = VirtualPath.NormalizeFile(normalized);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}

public sealed record ZipArchiveScanOptions
{
    public const int DefaultMaximumEntries = 100_000;
    public const long DefaultMaximumArchiveBytes = 4L * 1024 * 1024 * 1024;
    public const long DefaultMaximumEntryBytes = 2L * 1024 * 1024 * 1024;
    public const long DefaultMaximumExpandedBytes = 16L * 1024 * 1024 * 1024;

    public int MaximumEntries { get; init; } = DefaultMaximumEntries;

    public int MaximumDepth { get; init; } = DirectoryScanOptions.DefaultMaximumDepth;

    public int MaximumRelativePathLength { get; init; } = DirectoryScanOptions.DefaultMaximumRelativePathLength;

    public long MaximumArchiveBytes { get; init; } = DefaultMaximumArchiveBytes;

    public long MaximumEntryBytes { get; init; } = DefaultMaximumEntryBytes;

    public long MaximumExpandedBytes { get; init; } = DefaultMaximumExpandedBytes;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumEntries);
        ArgumentOutOfRangeException.ThrowIfNegative(MaximumDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumRelativePathLength);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumArchiveBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumEntryBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumExpandedBytes);
    }
}
