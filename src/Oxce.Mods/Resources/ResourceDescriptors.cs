using System.Collections.Frozen;
using System.Collections.ObjectModel;
using System.Threading;
using Oxce.Mods.Files;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Resources;

public readonly record struct ContentGenerationId
{
    public ContentGenerationId(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
        Value = value;
    }

    public long Value { get; }

    internal static ContentGenerationId Next() => new(Interlocked.Increment(ref _next));

    private static long _next;
}

public enum ResourceKind
{
    Binary,
    IndexedImage,
    Sprite,
    Sound,
    Palette,
    Font,
    Terrain,
    Music,
    Video,
}

public enum ResourceLoadPolicy
{
    Cache,
    Preload,
    Stream,
}

public readonly record struct ResourceHandle
{
    public ResourceHandle(ContentGenerationId generation, int index, ResourceKind kind)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        Generation = generation;
        Index = index;
        Kind = kind;
    }

    public ContentGenerationId Generation { get; }
    public int Index { get; }
    public ResourceKind Kind { get; }
}

/// <summary>
/// The cell a subdivided extra sprite takes from its image. ExtraSprites::loadSurfaceSet divides
/// the declared size into <c>subX</c> by <c>subY</c> cells and copies each from the loaded image;
/// cell pixels outside the image stay transparent.
/// </summary>
public readonly record struct ResourceSubFrame(int X, int Y, int Width, int Height);

public sealed record ResolvedResourceDescriptor(
    ResourceHandle Handle,
    string Id,
    ResourceKind Kind,
    string CanonicalPath,
    string SourcePath,
    VirtualFileProvenance Provenance,
    ResourceLoadPolicy LoadPolicy,
    int? RuntimeIndex,
    int Width,
    int Height,
    string OwnerSection,
    string OwnerId)
{
    /// <summary>Set for one cell of a subdivided image; the descriptor size is then the cell size.</summary>
    public ResourceSubFrame? SubFrame { get; init; }
}

public sealed record ResolvedResourceIndex(
    ResourceKind Kind,
    string SetId,
    string ModId,
    int DeclaredIndex,
    int RuntimeIndex,
    ResourceHandle Handle);

public sealed class ResolvedResourceCatalog
{
    // Subdivided extra sprites resolve one descriptor per cell (ExtraSprites::loadSurfaceSet), about 416,000 on Rosigma.
    // Kept as objects they held 166 MiB of the runtime content (audit ST9), so the catalog keeps a run of cells that
    // differ only in their handle, ID, runtime index and cell position as one block, and builds a cell's descriptor
    // when it is read. A cell a later declaration replaced, or one that breaks the run, stays an explicit descriptor.
    private readonly ResolvedResourceDescriptor?[] _explicit;
    private readonly CellBlock[] _blocks;
    private readonly Dictionary<string, CellBlock[]> _blocksByOwner;
    private readonly ReadOnlyDictionary<string, ResourceHandle> _handlesById;
    private readonly IndexRun[] _indexRuns;
    private readonly int[] _indexRunPositions;
    private readonly FrozenDictionary<(ResourceKind Kind, string SetId, string ModId), IndexRun[]> _indexes;

    /// <summary>Cells <see cref="Start"/>.. of one image: cell k is the template's cell moved k places, row by row.</summary>
    private sealed record CellBlock(int Start, int Count, ResolvedResourceDescriptor Template, int FirstColumn, int FirstRow, int Columns)
    {
        /// <exception cref="InvalidDataException">The cells do not follow from the first one.</exception>
        public static CellBlock Of(ResolvedResourceDescriptor first, int count, int columns) =>
            count > 1 && columns >= 0 && first is { RuntimeIndex: { } runtime, SubFrame: { Width: > 0, Height: > 0 } cell } && runtime <= int.MaxValue - count
                ? new CellBlock(first.Handle.Index, count, first, cell.X / cell.Width, cell.Y / cell.Height, columns)
                : throw new InvalidDataException("A run of sprite cells is not valid.");

        public int RuntimeIndexAt(int offset) => Template.RuntimeIndex!.Value + offset;

        public ResourceSubFrame SubFrameAt(int offset)
        {
            var cell = Template.SubFrame!.Value;
            if (Columns == 0) return cell with { X = (FirstColumn + offset) * cell.Width };
            var linear = (long)FirstRow * Columns + FirstColumn + offset;
            return cell with { X = (int)(linear % Columns) * cell.Width, Y = (int)(linear / Columns) * cell.Height };
        }

        public ResolvedResourceDescriptor DescriptorAt(int offset) => Template with
        {
            Handle = new ResourceHandle(Template.Handle.Generation, Start + offset, Template.Kind),
            Id = IdOf(Template.OwnerId, RuntimeIndexAt(offset)),
            RuntimeIndex = RuntimeIndexAt(offset),
            SubFrame = SubFrameAt(offset),
        };

        public static string IdOf(string ownerId, int runtimeIndex) => "sprite/" + ownerId + "/" + runtimeIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Index entries whose declared index, runtime index and handle all step by one.</summary>
    internal sealed record IndexRun(ResourceKind Kind, string SetId, string ModId, int FirstDeclared, int FirstRuntime, int FirstHandle,
        ResourceKind HandleKind, int Count);

    internal ResolvedResourceCatalog(
        ContentGenerationId generation,
        IEnumerable<ResolvedResourceDescriptor> descriptors,
        IEnumerable<ResolvedResourceIndex>? indexes = null,
        IReadOnlyDictionary<string, int>? modOffsets = null,
        IReadOnlyDictionary<string, int>? sharedSoundCounts = null,
        IReadOnlyDictionary<string, int>? sharedSpriteCounts = null,
        IReadOnlyDictionary<string, int>? modSizes = null)
        : this(generation, Runs(generation, descriptors.ToArray()), Runs(generation, indexes ?? []), modOffsets, sharedSoundCounts, sharedSpriteCounts, modSizes)
    {
    }

    /// <summary>The catalog of the runs of <see cref="DescriptorRuns"/> and <see cref="IndexRuns"/>, whose handles are of the generation and dense.</summary>
    internal ResolvedResourceCatalog(
        ContentGenerationId generation,
        IReadOnlyList<(ResolvedResourceDescriptor First, int Count, int Columns)> descriptors,
        IReadOnlyList<IndexRun> indexes,
        IReadOnlyDictionary<string, int>? modOffsets,
        IReadOnlyDictionary<string, int>? sharedSoundCounts,
        IReadOnlyDictionary<string, int>? sharedSpriteCounts,
        IReadOnlyDictionary<string, int>? modSizes)
    {
        Generation = generation;
        SharedSpriteCounts = new ReadOnlyDictionary<string, int>(
            new Dictionary<string, int>(sharedSpriteCounts ?? new Dictionary<string, int>(), StringComparer.Ordinal));
        ModOffsets = new ReadOnlyDictionary<string, int>(
            new Dictionary<string, int>(modOffsets ?? new Dictionary<string, int>(), StringComparer.Ordinal));
        ModSizes = new ReadOnlyDictionary<string, int>(
            new Dictionary<string, int>(modSizes ?? new Dictionary<string, int>(), StringComparer.Ordinal));
        SharedSoundCounts = new ReadOnlyDictionary<string, int>(
            new Dictionary<string, int>(sharedSoundCounts ?? new Dictionary<string, int>(), StringComparer.Ordinal));
        foreach (var run in descriptors)
        {
            if (run.First.Handle != new ResourceHandle(generation, Count, run.First.Kind))
                throw new ArgumentException("Resolved resource handles must be dense and generation-scoped.", nameof(descriptors));
            Count = checked(Count + run.Count);
        }
        _explicit = new ResolvedResourceDescriptor?[Count];
        _blocks = descriptors.Where(static run => run.Count > 1).Select(static run => CellBlock.Of(run.First, run.Count, run.Columns)).ToArray();
        _blocksByOwner = _blocks.GroupBy(static block => block.Template.OwnerId, StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => group.OrderBy(static block => block.Template.RuntimeIndex).ToArray(), StringComparer.Ordinal);
        var handlesById = new Dictionary<string, ResourceHandle>(StringComparer.Ordinal);
        _handlesById = new ReadOnlyDictionary<string, ResourceHandle>(handlesById);
        var unique = _blocksByOwner.Values.All(static blocks => blocks.Zip(blocks.Skip(1)).All(static pair => pair.First.RuntimeIndexAt(pair.First.Count - 1) < pair.Second.Template.RuntimeIndex));
        foreach (var (descriptor, _, _) in descriptors.Where(static run => run.Count == 1))
        {
            unique &= !TryGet(descriptor.Id, out _);
            handlesById.TryAdd(descriptor.Id, descriptor.Handle);
            _explicit[descriptor.Handle.Index] = descriptor;
        }
        if (!unique) throw new ArgumentException("Resolved resource descriptor IDs must be unique.", nameof(descriptors));
        Descriptors = new DescriptorList(this);

        _indexRuns = [.. indexes];
        _indexRunPositions = new int[_indexRuns.Length + 1];
        for (var run = 0; run < _indexRuns.Length; run++) _indexRunPositions[run + 1] = _indexRunPositions[run] + _indexRuns[run].Count;
        var byKey = _indexRuns.GroupBy(static run => (run.Kind, run.SetId, run.ModId))
            .ToDictionary(static group => group.Key, static group => group.OrderBy(static run => run.FirstDeclared).ToArray());
        foreach (var sorted in byKey.Values)
            for (var run = 1; run < sorted.Length; run++)
                if (sorted[run].FirstDeclared < sorted[run - 1].FirstDeclared + sorted[run - 1].Count)
                    throw new ArgumentException("Resolved resource indexes must be unique.", nameof(indexes));
        _indexes = byKey.ToFrozenDictionary();
        Indexes = new IndexList(this);
    }

    /// <summary>The descriptors in handle order, each run of cells as its first cell, the number of cells and the row length (0 when the run stays in one row).</summary>
    internal IEnumerable<(ResolvedResourceDescriptor First, int Count, int Columns)> DescriptorRuns =>
        _explicit.OfType<ResolvedResourceDescriptor>().Select(static descriptor => (First: descriptor, Count: 1, Columns: 0))
            .Concat(_blocks.Select(static block => (First: block.Template, block.Count, block.Columns)))
            .OrderBy(static run => run.First.Handle.Index);

    internal IReadOnlyList<IndexRun> IndexRuns => _indexRuns;

    private static List<(ResolvedResourceDescriptor, int, int)> Runs(ContentGenerationId generation, ResolvedResourceDescriptor[] all)
    {
        for (var index = 0; index < all.Length; index++)
            if (all[index].Handle != new ResourceHandle(generation, index, all[index].Kind))
                throw new ArgumentException("Resolved resource handles must be dense and generation-scoped.", nameof(all));
        List<(ResolvedResourceDescriptor, int, int)> runs = [];
        for (var index = 0; index < all.Length;)
        {
            var block = CellBlockAt(all, index);
            runs.Add((all[index], block?.Count ?? 1, block?.Columns ?? 0));
            index += block?.Count ?? 1;
        }
        return runs;
    }

    private static List<IndexRun> Runs(ContentGenerationId generation, IEnumerable<ResolvedResourceIndex> indexes)
    {
        List<IndexRun> runs = [];
        foreach (var entry in indexes)
        {
            if (entry.Handle.Generation != generation)
                throw new ArgumentException("Resolved resource indexes must name handles of the catalog's generation.", nameof(indexes));
            if (runs.Count != 0 && runs[^1] is var last && last.Kind == entry.Kind && last.SetId == entry.SetId &&
                last.ModId == entry.ModId && entry.Handle.Kind == last.HandleKind &&
                entry.DeclaredIndex == last.FirstDeclared + last.Count && entry.RuntimeIndex == last.FirstRuntime + last.Count &&
                entry.Handle.Index == last.FirstHandle + last.Count)
                runs[^1] = last with { Count = last.Count + 1 };
            else
                runs.Add(new IndexRun(entry.Kind, entry.SetId, entry.ModId, entry.DeclaredIndex, entry.RuntimeIndex, entry.Handle.Index, entry.Handle.Kind, 1));
        }
        return runs;
    }

    /// <summary>The run of cells that starts at <paramref name="start"/>, when at least two cells form one.</summary>
    private static CellBlock? CellBlockAt(ResolvedResourceDescriptor[] all, int start)
    {
        var template = all[start];
        if (template is not { Kind: ResourceKind.Sprite, SubFrame: { } first, RuntimeIndex: { } runtime } ||
            first.Width <= 0 || first.Height <= 0 || first.X % first.Width != 0 || first.Y % first.Height != 0 ||
            template.Width != first.Width || template.Height != first.Height ||
            template.Id != CellBlock.IdOf(template.OwnerId, runtime))
            return null;
        var block = new CellBlock(start, 1, template, first.X / first.Width, first.Y / first.Height, 0);
        for (var offset = 1; start + offset < all.Length && runtime + offset > runtime; offset++)
        {
            var next = all[start + offset];
            if (next.SubFrame is not { } cell || next.RuntimeIndex != runtime + offset ||
                next.Kind != template.Kind || next.LoadPolicy != template.LoadPolicy || next.Width != template.Width ||
                next.Height != template.Height || next.CanonicalPath != template.CanonicalPath ||
                next.SourcePath != template.SourcePath || next.OwnerSection != template.OwnerSection ||
                next.OwnerId != template.OwnerId || !Equals(next.Provenance, template.Provenance) ||
                cell.Width != first.Width || cell.Height != first.Height)
                break;
            var candidate = block with { Count = offset + 1 };
            if (candidate.Columns == 0 && cell != candidate.SubFrameAt(offset))
            {
                // The first wrap to the next row's first cell fixes the row length.
                if (cell.X != 0 || cell.Y != (block.FirstRow + 1) * first.Height) break;
                candidate = candidate with { Columns = block.FirstColumn + offset };
            }
            if (cell != candidate.SubFrameAt(offset) || next.Id != CellBlock.IdOf(template.OwnerId, runtime + offset)) break;
            block = candidate;
        }
        return block.Count >= 2 ? block : null;
    }

    private ResolvedResourceDescriptor DescriptorAt(int index)
    {
        if (_explicit[index] is { } descriptor) return descriptor;
        var block = BlockAt(index);
        return block.DescriptorAt(index - block.Start);
    }

    private CellBlock BlockAt(int index)
    {
        int low = 0, high = _blocks.Length - 1;
        while (low <= high)
        {
            var middle = (low + high) >>> 1;
            var block = _blocks[middle];
            if (index < block.Start) high = middle - 1;
            else if (index >= block.Start + block.Count) low = middle + 1;
            else return block;
        }
        throw new InvalidOperationException("A resource descriptor is neither explicit nor in a cell block.");
    }

    private ResourceKind KindAt(int index) => _explicit[index]?.Kind ?? BlockAt(index).Template.Kind;

    private int Count { get; }

    public ContentGenerationId Generation { get; }

    /// <summary>Every descriptor in handle order; a cell of a block is built when it is read.</summary>
    public IReadOnlyList<ResolvedResourceDescriptor> Descriptors { get; }

    public IReadOnlyList<ResolvedResourceIndex> Indexes { get; }

    public ResolvedResourceDescriptor this[ResourceHandle handle]
    {
        get
        {
            Validate(handle);
            return DescriptorAt(handle.Index);
        }
    }

    /// <summary>Each mod's sprite and sound offset (ModData::offset): reserved space times 1000, in load order.</summary>
    public IReadOnlyDictionary<string, int> ModOffsets { get; }

    /// <summary>
    /// The offset of the mod that a rule's index names (<c>Mod::loadOffsetNode</c>): the first mod's for <c>master</c>, and an error for one that is not loaded, whose index would fall among the
    /// first mod's. An index that no rule set names none. A catalog without resolved resources has no offsets, and its content is not used.
    /// </summary>
    /// <exception cref="InvalidDataException">No such mod is loaded.</exception>
    internal int IndexOffset(RuleIndexReference reference) => ModOffsets.TryGetValue(reference.ModId, out var offset) ? offset
        : reference.ModId.Length == 0 || reference.ModId == "master" || ModOffsets.Count == 0 ? 0
        : throw new InvalidDataException($"A sprite or sound index of the rules names an unknown mod: '{{index: {reference.Index}, mod: {reference.ModId}}}'.");

    /// <summary>The indices that each mod reserves (ModData::size): reserved space times 1000.</summary>
    internal IReadOnlyDictionary<string, int> ModSizes { get; }

    /// <summary>The size of the mod whose offset <see cref="IndexOffset"/> gives; no limit for a catalog without resolved resources.</summary>
    internal int IndexLimit(RuleIndexReference reference)
    {
        if (ModSizes.TryGetValue(reference.ModId, out var size)) return size;
        // The master is the one mod at offset 0, as every mod reserves at least 1000.
        return ModSizes.Where(mod => ModOffsets[mod.Key] == 0).Select(static mod => mod.Value).DefaultIfEmpty(int.MaxValue).First();
    }

    /// <summary>
    /// SoundSet::getMaxSharedSounds per sound set: the sounds every mod shares; a mod's sound index at or above it is
    /// offset into the mod's range (Mod::loadOffsetNode).
    /// </summary>
    public IReadOnlyDictionary<string, int> SharedSoundCounts { get; }

    /// <summary>
    /// <c>SurfaceSet::getMaxSharedFrames</c> per sprite set: the frames every mod shares; the battle's script offsets
    /// (<c>RuleMod.getSpriteOffset*</c>) move a sprite index at or above it into a mod's range.
    /// </summary>
    public IReadOnlyDictionary<string, int> SharedSpriteCounts { get; }

    public bool TryGet(string id, out ResourceHandle handle)
    {
        if (_handlesById.TryGetValue(id, out handle)) return true;
        // A cell's ID is sprite/<set>/<runtime index>.
        var slash = id.LastIndexOf('/');
        if (id.StartsWith("sprite/", StringComparison.Ordinal) && slash > 7 &&
            int.TryParse(id.AsSpan(slash + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var runtime) &&
            _blocksByOwner.TryGetValue(id[7..slash], out var blocks))
        {
            foreach (var block in blocks)
            {
                var offset = runtime - block.Template.RuntimeIndex!.Value;
                if (offset < 0 || offset >= block.Count || CellBlock.IdOf(block.Template.OwnerId, runtime) != id) continue;
                handle = new ResourceHandle(Generation, block.Start + offset, block.Template.Kind);
                return true;
            }
        }
        handle = default;
        return false;
    }

    public bool TryResolveIndex(
        ResourceKind kind,
        string setId,
        string modId,
        int declaredIndex,
        out ResolvedResourceIndex? resolved)
    {
        resolved = null;
        if (!_indexes.TryGetValue((kind, setId, modId), out var runs)) return false;
        int low = 0, high = runs.Length - 1;
        while (low <= high)
        {
            var middle = (low + high) >>> 1;
            var run = runs[middle];
            if (declaredIndex < run.FirstDeclared) high = middle - 1;
            else if (declaredIndex >= run.FirstDeclared + run.Count) low = middle + 1;
            else
            {
                resolved = IndexEntry(run, declaredIndex - run.FirstDeclared);
                return true;
            }
        }
        return false;
    }

    private ResolvedResourceIndex IndexEntry(IndexRun run, int offset) =>
        new(run.Kind, run.SetId, run.ModId, run.FirstDeclared + offset, run.FirstRuntime + offset,
            new ResourceHandle(Generation, run.FirstHandle + offset, run.HandleKind));

    private ResolvedResourceIndex IndexAt(int position)
    {
        var run = Array.BinarySearch(_indexRunPositions, position);
        if (run < 0) run = ~run - 1;
        return IndexEntry(_indexRuns[run], position - _indexRunPositions[run]);
    }

    private sealed class DescriptorList(ResolvedResourceCatalog catalog) : IReadOnlyList<ResolvedResourceDescriptor>
    {
        public int Count => catalog.Count;

        public ResolvedResourceDescriptor this[int index] =>
            (uint)index < (uint)catalog.Count ? catalog.DescriptorAt(index) : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<ResolvedResourceDescriptor> GetEnumerator()
        {
            for (var index = 0; index < catalog.Count; index++) yield return catalog.DescriptorAt(index);
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class IndexList(ResolvedResourceCatalog catalog) : IReadOnlyList<ResolvedResourceIndex>
    {
        public int Count => catalog._indexRunPositions[^1];

        public ResolvedResourceIndex this[int index] =>
            (uint)index < (uint)Count ? catalog.IndexAt(index) : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<ResolvedResourceIndex> GetEnumerator()
        {
            foreach (var run in catalog._indexRuns)
                for (var offset = 0; offset < run.Count; offset++) yield return catalog.IndexEntry(run, offset);
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public ResourceHandle GetRequired(string id) => TryGet(id, out var handle)
        ? handle
        : throw new KeyNotFoundException($"Resolved resource '{id}' was not found.");

    public void Validate(ResourceHandle handle)
    {
        if (handle.Generation != Generation)
        {
            throw new InvalidOperationException(
                $"Resource handle belongs to content generation {handle.Generation.Value}, not {Generation.Value}.");
        }
        if ((uint)handle.Index >= (uint)Count || KindAt(handle.Index) != handle.Kind)
        {
            throw new ArgumentOutOfRangeException(nameof(handle), "Resource handle is outside its descriptor catalog.");
        }
    }

    public static ResolvedResourceCatalog FromPaths(
        VirtualFileCatalog files,
        IEnumerable<(string Id, string Path, ResourceKind Kind, ResourceLoadPolicy Policy)> resources)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(resources);
        var generation = ContentGenerationId.Next();
        var descriptors = resources.Select((resource, index) =>
        {
            var entry = files.GetRequired(resource.Path);
            return new ResolvedResourceDescriptor(
                new ResourceHandle(generation, index, resource.Kind),
                resource.Id,
                resource.Kind,
                entry.CanonicalPath,
                entry.SourcePath,
                entry.Provenance,
                resource.Policy,
                null,
                0,
                0,
                "direct",
                resource.Id);
        });
        return new ResolvedResourceCatalog(generation, descriptors);
    }
}

public sealed record ResourceResolutionOptions
{
    /// <summary>
    /// A guard against runaway rulesets, not a content limit: every cell of a subdivided extra
    /// sprite is its own descriptor (ExtraSprites::loadSurfaceSet makes a surface per frame), and
    /// large mods reach about 300,000 (40k with ROSIGMA).
    /// </summary>
    public const int DefaultMaximumDescriptors = 1_000_000;
    public const int DefaultMaximumDimension = 32_768;

    public int MaximumDescriptors { get; init; } = DefaultMaximumDescriptors;
    public int MaximumDimension { get; init; } = DefaultMaximumDimension;
    public IReadOnlyDictionary<string, int> SharedSpriteCounts { get; init; } =
        new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(StringComparer.Ordinal));
    public IReadOnlyDictionary<string, int> SharedSoundCounts { get; init; } =
        new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(StringComparer.Ordinal));
    public CancellationToken CancellationToken { get; init; }

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumDescriptors);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumDimension);
        if (SharedSpriteCounts.Any(static pair => pair.Value < 0) ||
            SharedSoundCounts.Any(static pair => pair.Value < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(SharedSpriteCounts), "Shared resource counts cannot be negative.");
        }
    }
}

public sealed record ResourceResolutionResult(
    ResolvedResourceCatalog Catalog,
    IReadOnlyList<ResolvedResourceIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}

public sealed record ResolvedResourceIssue(
    string Code,
    string Message,
    string OwnerSection,
    string OwnerId,
    string Path,
    RuleOperationSource Source);
