using System.Buffers.Binary;
using System.Text;
using MeltySynth;

namespace Oxce.Formats.Audio;

/// <summary>
/// The instruments of a sound font (SF2), as <see cref="MidiSource"/> plays them. The file's chunks and lists are checked before MeltySynth reads them, whose reader follows any size that a file claims, also back and for ever
/// (ADR 0057, "The package reviewed in S11"). Any number of sources may share one.
/// </summary>
public sealed class SoundFontBank
{
    /// <summary>The largest file. The largest fonts of General MIDI in common use have about 210 MiB.</summary>
    public const long MaximumFileBytes = 256L * 1024 * 1024;

    // A zone names each of the 61 generators once at most.
    private const int MaximumZoneGenerators = 256;

    // The regions that a note is looked for in. An instrument with 16 loudnesses of each of 88 keys in stereo has 2,816.
    private const int MaximumPresetRegions = 16_384;

    // The voices that a note may start, each of which takes time, also when a later one of the same note replaces it. The synthesizer plays no more at once.
    private const int MaximumNoteVoices = 64;

    // The regions that are compared key by key, over all presets, as many of them may share one large instrument.
    private const int MaximumComparedRegions = 1_048_576;

    // Of a DLS file only: its instruments by their places, and the regions of which a key may sound more than once.
    private readonly Dictionary<(int Bank, int Program), Preset>? _places;
    private readonly HashSet<InstrumentRegion>? _overlapping;

    // What the synthesizer plays for a place that has nothing in the bank 0 either.
    private readonly Preset? _lowest;

    private SoundFontBank(SoundFont font, IReadOnlyList<bool>? overlaps)
    {
        (Font, Name) = (font, font.Info.BankName);
        if (overlaps is null) return;
        _places = font.Presets.ToDictionary(static preset => (preset.BankNumber, preset.PatchNumber));
        _lowest = font.Presets.MinBy(static preset => (preset.BankNumber, preset.PatchNumber));
        _overlapping = new(ReferenceEqualityComparer.Instance);
        // The converted font has the regions in the order in which they were written.
        foreach (var (region, overlapping) in font.Instruments.SelectMany(static instrument => instrument.Regions).Zip(overlaps, static (region, overlapping) => (region, overlapping)))
            if (overlapping) _overlapping.Add(region);
    }

    /// <summary>The name that the font gives itself.</summary>
    public string Name { get; }

    internal SoundFont Font { get; }

    /// <summary>Whether the instruments are those of a DLS file.</summary>
    internal bool IsDls => _places is not null;

    /// <summary>The presets with their places; those of the drums have the bank 128.</summary>
    internal IEnumerable<(string Name, int Bank, int Program)> Presets => Font.Presets.Select(static preset => (preset.Name, preset.BankNumber, preset.PatchNumber));

    /// <summary>Whether a note lets the earlier ones of its key and channel go, as DLS has it for all regions that do not say otherwise. The instrument is looked for as the synthesizer does. It allocates nothing, as it is asked for each note.</summary>
    /// <param name="bank">The bank, 128 more for the drums'.</param>
    /// <param name="program">The program.</param>
    /// <param name="key">The key of the note.</param>
    /// <param name="velocity">Its loudness.</param>
    /// <returns>Null when nothing sounds for the note.</returns>
    internal bool? EndsEarlierNotes(int bank, int program, int key, int velocity)
    {
        if (_places is null) return null;
        bool? ends = null;
        if (!_places.TryGetValue((bank, program), out var preset) && !_places.TryGetValue(bank < 128 ? (0, program) : (128, 0), out preset)) preset = _lowest!;
        var regions = preset.Regions;
        for (var at = 0; at < regions.Count; at++)
        {
            if (!regions[at].Contains(key, velocity)) continue;
            var inner = regions[at].Instrument.Regions;
            for (var part = 0; part < inner.Count; part++)
            {
                if (!inner[part].Contains(key, velocity)) continue;
                if (!_overlapping!.Contains(inner[part])) return true;
                ends = false;
            }
        }
        return ends;
    }

    /// <summary>Reads a whole font, whose samples stay in memory. A file of DLS instruments, as Windows and macOS have one, is made into a font first, which is checked like any other.</summary>
    /// <param name="file">The file, which can be sought. The caller closes it.</param>
    /// <exception cref="InvalidDataException">The file is damaged, too large or neither an SF2 font nor a DLS file.</exception>
    public static SoundFontBank Load(Stream file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (HasDlsHead(file))
        {
            var (converted, overlaps) = Convert(file);
            using var stream = new MemoryStream(converted, writable: false);
            return Load(stream, overlaps);
        }
        return Load(file, overlaps: null);
    }

    // Apart from what follows, so that the file is not held in memory any more while the converted font is read.
    private static DlsSoundFont.Converted Convert(Stream file)
    {
        if (file.Length > DlsSoundFont.MaximumFileBytes) throw new InvalidDataException($"The DLS file is larger than the limit of {DlsSoundFont.MaximumFileBytes / (1024 * 1024)} MiB.");
        var dls = new byte[file.Length];
        file.Position = 0;
        file.ReadExactly(dls);
        return DlsSoundFont.Convert(dls);
    }

    private static SoundFontBank Load(Stream file, IReadOnlyList<bool>? overlaps)
    {
        if (file.Length > MaximumFileBytes) throw new InvalidDataException($"The sound font is larger than the limit of {MaximumFileBytes / (1024 * 1024)} MiB.");
        Check(file);
        file.Position = 0;
        SoundFont font;
        try
        {
            font = new SoundFont(file);
        }
        catch (Exception error) when (error is ArgumentException or OverflowException or IndexOutOfRangeException or NotSupportedException or EndOfStreamException)
        {
            throw new InvalidDataException($"The sound font cannot be read: {error.Message}", error);
        }
        CheckRegions(font);
        return new SoundFontBank(font, overlaps);
    }

    private static bool HasDlsHead(Stream file)
    {
        Span<byte> head = stackalloc byte[12];
        file.Position = 0;
        return file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) == head.Length && head[..4].SequenceEqual("RIFF"u8) && head[8..].SequenceEqual("DLS "u8);
    }

    // What a note may cost: MidiSource bounds the notes alone.
    private static void CheckRegions(SoundFont font)
    {
        var voices = new Dictionary<Instrument, int>(ReferenceEqualityComparer.Instance);
        foreach (var instrument in font.Instruments)
            voices[instrument] = MostAtOnce([.. instrument.Regions.Select(static region => new Area(region.KeyRangeStart, region.KeyRangeEnd, region.VelocityRangeStart, region.VelocityRangeEnd, 1))]);
        var compared = 0L;
        foreach (var preset in font.Presets)
        {
            // One of an instrument without any is looked at for each note too.
            var regions = preset.Regions.Sum(static region => Math.Max(1L, region.Instrument.Regions.Count));
            if (regions > MaximumPresetRegions)
                throw new InvalidDataException($"The preset '{preset.Name}' of the sound font has more than {MaximumPresetRegions} regions.");
            // The most voices of each instrument are never fewer than a note starts, and mostly few enough. They are more where the instruments have keys of their own, as in a drum kit with one for each drum.
            if (MostAtOnce([.. preset.Regions.Select(region => new Area(region.KeyRangeStart, region.KeyRangeEnd, region.VelocityRangeStart, region.VelocityRangeEnd, voices[region.Instrument]))]) <= MaximumNoteVoices) continue;
            compared += regions;
            if (compared > MaximumComparedRegions) throw new InvalidDataException($"The presets of the sound font have more than {MaximumComparedRegions} regions to compare.");
            if (MostAtOnce([.. preset.Regions.SelectMany(static region => region.Instrument.Regions, static (region, inner) => new Area(Math.Max(region.KeyRangeStart, inner.KeyRangeStart), Math.Min(region.KeyRangeEnd, inner.KeyRangeEnd),
                Math.Max(region.VelocityRangeStart, inner.VelocityRangeStart), Math.Min(region.VelocityRangeEnd, inner.VelocityRangeEnd), 1))]) > MaximumNoteVoices)
                throw new InvalidDataException($"The preset '{preset.Name}' of the sound font has more than {MaximumNoteVoices} regions for one note.");
        }
    }

    // The largest sum of the areas that cover one key and velocity. It is reached at the lowest key of one of them, so that the time is that of 128 keys times the areas at most.
    private static int MostAtOnce(Area[] areas)
    {
        var most = 0;
        Span<int> steps = stackalloc int[129];
        foreach (var key in areas.Select(static area => area.LowKey).Where(static key => key <= 127).Distinct())
        {
            steps.Clear();
            foreach (var area in areas)
            {
                if (key < area.LowKey || key > area.HighKey || area.LowVelocity > Math.Min(area.HighVelocity, 127)) continue;
                steps[area.LowVelocity] += area.Voices;
                steps[Math.Min(area.HighVelocity, 127) + 1] -= area.Voices;
            }
            var sum = 0;
            foreach (var step in steps) most = Math.Max(most, sum += step);
        }
        return most;
    }

    // The three lists that MeltySynth reads, in its order, each with whole chunks that fill it, so that its reader only goes forward and allocates no more than there is.
    private static void Check(Stream file)
    {
        using var reader = new BinaryReader(file, Encoding.Latin1, leaveOpen: true);
        try
        {
            file.Position = 0;
            if (ReadId(reader) != "RIFF") throw new InvalidDataException("The file is no sound font.");
            reader.ReadUInt32();
            if (ReadId(reader) != "sfbk") throw new InvalidDataException("The file is no sound font.");
            foreach (var kind in new[] { "INFO", "sdta", "pdta" })
            {
                if (ReadId(reader) != "LIST") throw Damaged(kind);
                long size = reader.ReadUInt32();
                var end = file.Position + size;
                if (end > file.Length || ReadId(reader) != kind) throw Damaged(kind);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                while (file.Position < end) CheckChunk(reader, end, seen);
            }
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("The sound font is cut.", error);
        }
    }

    private static void CheckChunk(BinaryReader reader, long end, HashSet<string> seen)
    {
        var id = ReadId(reader);
        long size = reader.ReadUInt32();
        var next = reader.BaseStream.Position + size;
        // MeltySynth reads four bytes of a version, whatever its size, and knows no odd sizes.
        if (next > end || size % 2 != 0 || id is "ifil" or "iver" && size != 4 || !seen.Add(id)) throw Damaged(id);
        // Each list tells where its entry's part of the next one begins. MeltySynth takes the parts as they are, so that overlapping ones would grow to billions.
        switch (id)
        {
            case "phdr": CheckRising(24, 38, ushort.MaxValue); break;
            case "inst": CheckRising(20, 22, ushort.MaxValue); break;
            case "pbag" or "ibag": CheckRising(0, 4, MaximumZoneGenerators); break;
        }
        reader.BaseStream.Position = next;

        void CheckRising(int offset, int entryBytes, int maximumStep)
        {
            var list = reader.ReadBytes((int)size);
            for (var at = entryBytes; at + entryBytes <= list.Length; at += entryBytes)
            {
                var step = BinaryPrimitives.ReadUInt16LittleEndian(list.AsSpan(at + offset)) - BinaryPrimitives.ReadUInt16LittleEndian(list.AsSpan(at + offset - entryBytes));
                if (step < 0 || step > maximumStep) throw Damaged(id);
            }
        }
    }

    // Four bytes, which are fewer at the end of the file.
    private static string ReadId(BinaryReader reader) => reader.ReadBytes(4) is { Length: 4 } id ? Encoding.Latin1.GetString(id) : throw new EndOfStreamException();

    /// <summary>The keys and velocities that a region is played for, both ends included, with the voices that it starts.</summary>
    private readonly record struct Area(int LowKey, int HighKey, int LowVelocity, int HighVelocity, int Voices);

    private static InvalidDataException Damaged(string id) => new($"The sound font is damaged in its part '{id}'.");
}
