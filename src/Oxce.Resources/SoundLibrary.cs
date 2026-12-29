using System.Collections.Concurrent;
using Oxce.Core.Diagnostics;
using Oxce.Formats.Audio;
using Oxce.Formats.Binary;
using Oxce.Formats.Containers;
using Oxce.Mods;
using Oxce.Mods.Files;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Resources;

public enum SoundStatus
{
    /// <summary>The sound has samples.</summary>
    Ready,

    /// <summary>The set has the index, but its entry of the CAT file holds no sound.</summary>
    Silent,

    /// <summary>No set has the sound.</summary>
    Missing,

    /// <summary>The file is damaged, or of a format without a decoder.</summary>
    NotDecodable,
}

/// <param name="Status">What became of the sound.</param>
/// <param name="Audio">The samples when the status is <see cref="SoundStatus.Ready"/>.</param>
public readonly record struct SoundLookup(SoundStatus Status, PcmAudioData? Audio = null);

public sealed record SoundLibraryOptions
{
    /// <summary>
    /// All sounds of 40k with Rosigma take 622 MiB decoded (3,357 of them, 190 KiB on average, the largest 10 MiB), those of 40k alone 318 MiB and an original game's 3 MiB. This holds about 700 of them, and one that is gone is decoded again in some milliseconds.
    /// </summary>
    public const long DefaultMaximumBytes = 128L * 1024 * 1024;

    /// <summary>What the cache of decoded samples may hold.</summary>
    public long MaximumBytes { get; init; } = DefaultMaximumBytes;

    /// <summary>The longest sound; a longer one is not decoded.</summary>
    public int MaximumSampleFrames { get; init; } = WavePcmCodec.DefaultMaximumSampleFrames;

    /// <summary>The largest sound file.</summary>
    public int MaximumFileBytes { get; init; } = BinaryDataReader.DefaultMaximumBytes;
}

/// <summary>
/// <c>Mod::getSound</c>: the sounds of the loaded content by set and index, decoded when they are first asked for and kept in a cache bounded by bytes (ADR 0057). Any thread may ask. A sound that is missing or cannot
/// be decoded is one diagnostic, and silent from then on.
/// </summary>
public sealed class SoundLibrary
{
    private readonly RuntimeSoundSets _sets;
    private readonly IDiagnosticSink _diagnostics;
    private readonly SoundLibraryOptions _options;
    private readonly Lock _gate = new();
    private readonly ByteBoundedCache<SourceKey> _cache;
    private readonly ConcurrentDictionary<(string Set, int Index), SoundStatus> _withoutSamples = new();
    private readonly ConcurrentDictionary<string, Lazy<CatArchive>> _archives = new(StringComparer.Ordinal);
    private long _hits;
    private long _misses;
    private long _loads;

    public SoundLibrary(RuntimeSoundSets sets, IDiagnosticSink? diagnostics = null, SoundLibraryOptions? options = null)
    {
        _sets = sets ?? throw new ArgumentNullException(nameof(sets));
        _diagnostics = diagnostics ?? NullDiagnosticSink.Instance;
        _options = options ?? new SoundLibraryOptions();
        ArgumentOutOfRangeException.ThrowIfNegative(_options.MaximumBytes, nameof(options));
        _cache = new ByteBoundedCache<SourceKey>(_options.MaximumBytes);
    }

    /// <summary>The sets the sounds are taken from.</summary>
    public RuntimeSoundSets Sets => _sets;

    public ResourceCacheTelemetry Telemetry
    {
        get
        {
            lock (_gate) return new ResourceCacheTelemetry(_hits, _misses, _loads, _cache.Evictions, 0, _cache.CurrentBytes, _cache.Count);
        }
    }

    /// <summary>Mod::getSoundByDepth: a sound of the battle, on land or under water.</summary>
    public SoundLookup LoadByDepth(int depth, int index) => Load(_sets.BattleSet(depth), index);

    /// <summary>A sound that needs no reading: one whose samples are in the cache, or that has none. A frame loop asks here first and has the rest loaded elsewhere.</summary>
    public bool TryGetLoaded(string set, int index, out SoundLookup sound)
    {
        ArgumentNullException.ThrowIfNull(set);
        if (_withoutSamples.TryGetValue((set, index), out var status))
        {
            sound = new SoundLookup(status);
            return true;
        }
        if (_sets.Find(set, index) is { } source)
        {
            lock (_gate)
            {
                if (_cache.TryGet(SourceKey.Of(source), out var cached))
                {
                    _hits++;
                    sound = new SoundLookup(SoundStatus.Ready, (PcmAudioData)cached!);
                    return true;
                }
            }
        }
        sound = default;
        return false;
    }

    /// <summary>A sound with its samples, read and decoded on this thread unless they are in the cache.</summary>
    public SoundLookup Load(string set, int index)
    {
        if (TryGetLoaded(set, index, out var loaded)) return loaded;
        if (_sets.Find(set, index) is not { } source)
            return Without(SoundStatus.Missing, ModDiagnosticCodes.MissingSound, $"Sound {index} in {set} not found");

        lock (_gate) _misses++;
        PcmAudioData? audio;
        try
        {
            audio = Decode(source);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or OverflowException)
        {
            return Without(SoundStatus.NotDecodable, ModDiagnosticCodes.UndecodableSound, $"Sound {index} in {set} ('{source.File.CanonicalPath}') cannot be played: {error.Message}");
        }
        if (audio is null) return Without(SoundStatus.Silent);

        lock (_gate)
        {
            _loads++;
            // Another thread may have decoded it meanwhile.
            var key = SourceKey.Of(source);
            if (_cache.TryGet(key, out var winner)) audio = (PcmAudioData)winner!;
            else _cache.Add(key, audio, (long)audio.Samples.Length * sizeof(short));
        }
        return new SoundLookup(SoundStatus.Ready, audio);

        SoundLookup Without(SoundStatus status, string? code = null, string message = "")
        {
            if (_withoutSamples.TryAdd((set, index), status) && code is not null)
                _diagnostics.Report(new DiagnosticEvent(code, DiagnosticSeverity.Warning, message));
            return new SoundLookup(status);
        }
    }

    /// <summary>The samples, or null for an entry of a CAT file that is not there or has less than a sound's header after its name (<c>SoundSet::loadCatByIndex</c>).</summary>
    private PcmAudioData? Decode(RuntimeSoundSource source)
    {
        if (source.CatEntry is not { } index) return SoundFileCodec.Decode(Read(source.File), _options.MaximumSampleFrames);
        var archive = _archives.GetOrAdd(source.File.CanonicalPath, _ => new Lazy<CatArchive>(() =>
            CatArchive.Parse(new BinaryDataReader(Read(source.File), _options.MaximumFileBytes), validationMode: _sets.ValidationMode))).Value;
        if (index < 0 || index >= archive.Entries.Count) return null;
        var entry = archive[index].Data.Span;
        return entry.IsEmpty || entry.Length - 1 - entry[0] < CatSoundCodec.MinimumSoundBytes ? null : CatSoundCodec.DecodeEntry(entry, source.Variant, _options.MaximumSampleFrames);
    }

    private ReadOnlyMemory<byte> Read(VirtualFileEntry file)
    {
        using var stream = file.OpenRead();
        var reader = BinaryDataReader.FromStream(stream, _options.MaximumFileBytes);
        return reader.ReadMemory(reader.Remaining);
    }

    /// <summary>What a decoded sound is kept by, so that two indices of one source share its samples.</summary>
    private readonly record struct SourceKey(string Path, int CatEntry, XcomSoundVariant Variant)
    {
        public static SourceKey Of(RuntimeSoundSource source) => new(source.File.CanonicalPath, source.CatEntry ?? -1, source.Variant);
    }
}
