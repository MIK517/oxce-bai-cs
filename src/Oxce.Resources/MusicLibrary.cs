using System.Collections.Concurrent;
using Oxce.Core.Diagnostics;
using Oxce.Formats.Audio;
using Oxce.Formats.Binary;
using Oxce.Formats.Containers;
using Oxce.Mods;
using Oxce.Mods.Files;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Resources;

/// <summary>
/// The music of the loaded content (ADR 0057, "The lookup goes on until a track opens"): which tracks a name stands for, and a track's first file that opens. A file that does not is one diagnostic and never tried again, and a track
/// without any other is gone, as the reference never had it. Any thread may ask.
/// </summary>
public sealed class MusicLibrary
{
    // The original one has 126 KiB.
    private const int MaximumCatBytes = 16 * 1024 * 1024;

    // TFTD's largest has 19 KiB.
    private const int MaximumMidiBytes = 4 * 1024 * 1024;

    private readonly RuntimeMusicTracks _tracks;
    private readonly IDiagnosticSink _diagnostics;
    // What cannot be played, and whether that is only for want of instruments.
    private readonly ConcurrentDictionary<string, bool> _failed = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _missing = new(StringComparer.Ordinal);

    /// <param name="tracks">The tracks with their files.</param>
    /// <param name="diagnostics">Is told of what cannot be played.</param>
    /// <param name="soundFont">The instruments of MIDI music and <c>GM.CAT</c>; without them their tracks are passed over.</param>
    public MusicLibrary(RuntimeMusicTracks tracks, IDiagnosticSink? diagnostics = null, SoundFontFile? soundFont = null)
    {
        SoundFont = soundFont;
        _tracks = tracks ?? throw new ArgumentNullException(nameof(tracks));
        _diagnostics = diagnostics ?? NullDiagnosticSink.Instance;
    }

    /// <summary>The sound font; null for none.</summary>
    public SoundFontFile? SoundFont { get; }

    /// <summary><c>Mod::getMusicTrackList</c>: the tracks that have a file which is not known to be damaged, in order.</summary>
    public IReadOnlyList<string> Tracks => [.. _tracks.Names.Where(IsThere)];

    /// <summary><c>Mod::getRandomMusic</c>: one of the tracks whose name has <paramref name="name"/> in it; with a number <c>Mod::getMusic</c>'s track of that name and number. Null when there is none.</summary>
    /// <param name="name">The name that is asked for.</param>
    /// <param name="number">The track's number, 0 for any.</param>
    /// <param name="random">A number from 0 to below its argument.</param>
    public string? Draw(string name, int number, Func<int, int> random)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(random);
        if (number != 0) return IsThere(name + Number(number)) ? name + Number(number) : null;
        string[] tracks = [.. _tracks.Names.Where(track => track.Contains(name, StringComparison.Ordinal) && IsThere(track))];
        return tracks.Length == 0 ? null : tracks[random(tracks.Length)];
    }

    /// <summary>Tells once of a name that no track has. One whose tracks have only MIDI is nothing new when the sound font was told as missing.</summary>
    public void ReportMissing(string name, int number)
    {
        if (SoundFont is not null && _tracks.Names.Any(track => (number == 0 ? track.Contains(name, StringComparison.Ordinal) : track == name + Number(number)) && _tracks.SourcesOf(track).All(source => _failed.GetValueOrDefault(PlaceOf(source))))) return;
        var track = number == 0 ? name : name + Number(number);
        if (_missing.TryAdd(track, true))
            _diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.MissingMusic, DiagnosticSeverity.Warning, $"Music {track} has no file that can be played"));
    }

    /// <summary>The track by its first file that opens; null when none does, and the track is gone then.</summary>
    /// <param name="track">The track.</param>
    /// <param name="begin">Takes the source, which is its own from then on. What it throws of a file counts as a file that does not open.</param>
    /// <param name="startsAgain">Asked by an AdLib track that is over, on the thread that reads it: whether it starts again (<c>Options::musicAlwaysLoop</c>).</param>
    public T? Open<T>(string track, Func<PcmAudioSource, T> begin, Func<bool>? startsAgain = null) where T : class
    {
        ArgumentNullException.ThrowIfNull(begin);
        foreach (var source in _tracks.SourcesOf(track))
        {
            var place = PlaceOf(source);
            if (_failed.ContainsKey(place)) continue;
            try
            {
                var isMidi = IsMidi(source);
                var font = isMidi ? SoundFont?.Load() : null;
                // The font has told of itself, once for all tracks.
                if (isMidi && font is null)
                {
                    _failed.TryAdd(place, true);
                    continue;
                }
                return begin(source.Format switch
                {
                    RuntimeMusicFormat.Adlib => OplSource.Open(ReadEntry(source), source.Normalization, startsAgain),
                    RuntimeMusicFormat.GeneralMidi => MidiSource.Open(GmCatMusicCodec.DecodeEntry(ReadEntry(source).Span), font!),
                    _ => isMidi ? OpenMidi(source.File, font!) : SoundFileCodec.OpenStream(source.File.OpenRead),
                });
            }
            // Whatever a decoder throws of a file: the next one is tried, and this one never again.
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                if (_failed.TryAdd(place, false))
                    _diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.UndecodableMusic, DiagnosticSeverity.Warning, $"Music track {track} ('{place}') cannot be played: {error.Message}"));
            }
        }
        return null;
    }

    /// <summary>Whether a file is passed over for want of instruments and not for damage: it is MIDI by what it holds. One that cannot be read is not.</summary>
    public static bool NeedsInstruments(RuntimeMusicSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        try
        {
            return IsMidi(source);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return false;
        }
    }

    private bool IsThere(string track) => _tracks.SourcesOf(track).Any(source => !_failed.ContainsKey(PlaceOf(source)));

    private static string PlaceOf(RuntimeMusicSource source) => source.CatEntry is { } entry ? $"{source.File.CanonicalPath}#{Number(entry)}" : source.File.CanonicalPath;

    /// <summary>An entry of <c>GM.CAT</c>, or a file that is MIDI by its first bytes, whatever its name is (<c>Mix_LoadMUS_RW</c>).</summary>
    private static bool IsMidi(RuntimeMusicSource source)
    {
        if (source.CatEntry is not null) return source.Format == RuntimeMusicFormat.GeneralMidi;
        Span<byte> mark = stackalloc byte[4];
        using var file = source.File.OpenRead();
        return file.ReadAtLeast(mark, mark.Length, throwOnEndOfStream: false) == mark.Length && mark.SequenceEqual("MThd"u8);
    }

    private static MidiSource OpenMidi(VirtualFileEntry file, SoundFontBank font)
    {
        using var stream = file.OpenRead();
        return MidiSource.Open(ReadWhole(stream).Span, font);
    }

    private static ReadOnlyMemory<byte> ReadWhole(Stream stream)
    {
        var reader = BinaryDataReader.FromStream(stream, MaximumMidiBytes);
        return reader.ReadMemory(reader.Remaining);
    }

    // CatFile::getRWops: the whole entry, with a name if it has one.
    private ReadOnlyMemory<byte> ReadEntry(RuntimeMusicSource source)
    {
        var entry = source.CatEntry!.Value;
        using var stream = source.File.OpenRead();
        var archive = CatArchive.Parse(BinaryDataReader.FromStream(stream, MaximumCatBytes), validationMode: _tracks.ValidationMode);
        return entry < archive.Entries.Count ? archive[entry].Data : throw new InvalidDataException("The CAT file does not have this entry any more.");
    }

    private static string Number(int number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
