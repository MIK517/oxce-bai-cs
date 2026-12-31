using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace Oxce.Formats.Audio;

/// <summary>
/// A sound font (SF2) made in memory of the instruments in a DLS file, which Windows and macOS have for MIDI music. DLS level 1 is read, and of level 2 what it shares with it. The values are those that <see cref="MidiSource"/>'s
/// synthesizer needs to sound as the file asks, also where it leaves the standard (ADR 0057, "As built in S11b").
/// </summary>
internal static class DlsSoundFont
{
    /// <summary>The largest file. The systems' have 3 to 4 MB.</summary>
    public const int MaximumFileBytes = 64 * 1024 * 1024;

    /// <summary>The largest sum of the samples: those of a file of the largest size with 8 bits.</summary>
    public const int MaximumSampleBytes = 2 * MaximumFileBytes;

    /// <summary>A loop that is shorter is written several times over, as the synthesizer runs out of a loop that is shorter than one of its steps. This one lasts for a sample of 22,050 Hz played nine octaves higher, which no key reaches but a large bend can.</summary>
    public const int MinimumLoopFrames = 256;

    /// <summary>The loudness for which times count that depend on it in DLS, since a sound font has no such times without modulators.</summary>
    private const int UsualVelocity = 100;

    // Of the synthesizer: it takes 40% of an attenuation, falls by 80.1 dB (9.226 nepers) in the time that DLS gives for 96 dB, and shortens the second envelope's attack by the velocity.
    private const double AttenuationFactor = 0.4;
    private const double SilenceDecibels = 96;
    private static readonly double FallTimecents = 1200 * Math.Log2(9.226 * 20 / Math.Log(10) / SilenceDecibels);
    private static readonly double AttackTimecents = 1200 * Math.Log2(144.0 / (145 - UsualVelocity));

    // The frames of silence that end each sample of a sound font.
    private const int SilentFrames = 46;

    // The shortest and the longest time of a sound font, 1 ms and about 100 s, and no time in DLS.
    private const int ShortestTime = -12_000;
    private const int LongestTime = 8_000;
    private const int NoTime = short.MinValue;

    // What the lists of a sound font can count to.
    private const int MaximumEntries = ushort.MaxValue;

    /// <param name="Font">The whole SF2 file.</param>
    /// <param name="Overlaps">For each region of the font's instruments, in their order, whether a key may sound more than once at a time. SF2 has no such mark.</param>
    public readonly record struct Converted(byte[] Font, IReadOnlyList<bool> Overlaps);

    /// <exception cref="InvalidDataException">The file is damaged, or has samples of a kind that DLS level 1 does not know.</exception>
    public static Converted Convert(ReadOnlyMemory<byte> dls)
    {
        var (instruments, waves, pool, name) = Read(dls);
        var font = new Writer(waves, pool);
        // The synthesizer knows a bank by one number, the coarse one, by which the variations of GS are told apart. Of two that only the fine one tells apart it plays the first.
        var seen = new HashSet<(int Bank, int Program)>();
        foreach (var instrument in instruments.OrderBy(static instrument => instrument.FineBank))
            if (instrument.Regions.Count != 0 && seen.Add((instrument.Bank, instrument.Program))) font.Add(instrument);
        return new Converted(font.ToArray(name), font.Overlaps);
    }

    private static (List<Instrument> Instruments, Dictionary<uint, Wave> Waves, uint[] Pool, string Name) Read(ReadOnlyMemory<byte> dls)
    {
        if (dls.Length < 12 || !dls.Span[..4].SequenceEqual("RIFF"u8) || !dls.Span[8..12].SequenceEqual("DLS "u8)) throw new InvalidDataException("The file has no DLS instruments.");
        var size = Number(dls.Span, 4);
        if (size < 4 || size > dls.Length - 8) throw Damaged("RIFF");
        var instruments = new List<Instrument>();
        var waves = new Dictionary<uint, Wave>();
        uint[]? pool = null;
        var name = "";
        foreach (var part in Parts(dls.Slice(12, (int)size - 4)))
        {
            switch (part.Id)
            {
                case "lins":
                    foreach (var instrument in Parts(part.Data)) if (instrument.Id == "ins ") Add(instruments, ReadInstrument(instrument.Data));
                    break;
                case "ptbl":
                    pool = ReadPool(part.Data.Span);
                    break;
                case "wvpl":
                    foreach (var wave in Parts(part.Data))
                    {
                        if (wave.Id != "wave") continue;
                        CheckCount(waves.Count);
                        // Only a second list of them could have one at the same place.
                        if (!waves.TryAdd((uint)wave.Offset, ReadWave(wave.Data))) throw Damaged("wvpl");
                    }
                    break;
                case "INFO":
                    name = ReadName(part.Data);
                    break;
            }
        }
        if (instruments.Count == 0) throw Damaged("lins");
        return (instruments, waves, pool ?? throw Damaged("ptbl"), name);
    }

    private static Instrument ReadInstrument(ReadOnlyMemory<byte> data)
    {
        (uint Bank, uint Program)? place = null;
        var regions = new List<Region>();
        Articulation? articulation = null;
        var name = "";
        foreach (var part in Parts(data))
        {
            switch (part.Id)
            {
                case "insh":
                    Require(part, 12);
                    place = (Number(part.Data.Span, 4), Number(part.Data.Span, 8));
                    break;
                case "lrgn":
                    foreach (var region in Parts(part.Data)) if (region.Id is "rgn " or "rgn2") Add(regions, ReadRegion(region.Data));
                    break;
                case "lart" or "lar2":
                    articulation = ReadArticulation(part.Data);
                    break;
                case "INFO":
                    name = ReadName(part.Data);
                    break;
            }
        }
        if (place is not var (bank, program)) throw Damaged("insh");
        // The highest bit is the drums'.
        return new Instrument(name, (int)(bank >> 8 & 0x7F) + (bank >> 31 != 0 ? 128 : 0), (int)(bank & 0x7F), (int)(program & 0x7F), articulation ?? new Articulation(), regions);
    }

    private static Region ReadRegion(ReadOnlyMemory<byte> data)
    {
        ushort[]? head = null;
        uint? cue = null;
        Tuning? tuning = null;
        Articulation? articulation = null;
        foreach (var part in Parts(data))
        {
            switch (part.Id)
            {
                case "rgnh":
                    Require(part, 12);
                    head = MemoryMarshal.Cast<byte, ushort>(part.Data.Span[..12]).ToArray();
                    break;
                case "wlnk":
                    Require(part, 12);
                    cue = Number(part.Data.Span, 8);
                    break;
                case "wsmp":
                    tuning = ReadTuning(part);
                    break;
                case "lart" or "lar2":
                    articulation = ReadArticulation(part.Data);
                    break;
            }
        }
        if (head is null || head[0] > head[1] || head[1] > 127 || head[2] > head[3] || head[3] > 127) throw Damaged("rgnh");
        return new Region((head[0], head[1]), (head[2], head[3]), (head[4] & 1) != 0, head[5], cue ?? throw Damaged("wlnk"), tuning, articulation);
    }

    private static Tuning ReadTuning(Part part)
    {
        Require(part, 20);
        var data = part.Data.Span;
        var (size, loops) = (Number(data, 0), Number(data, 16));
        // A key that there is not counts as the highest, for some files may name one where it does not matter.
        var tuning = new Tuning(Math.Min((int)BinaryPrimitives.ReadUInt16LittleEndian(data[4..]), 127), BinaryPrimitives.ReadInt16LittleEndian(data[6..]), (int)Number(data, 8), 0, 0, false);
        if (loops == 0) return tuning;
        if (size < 20 || size > data.Length - 16) throw Damaged("wsmp");
        var loop = data.Slice((int)size, 16);
        var (start, length) = (Number(loop, 8), Number(loop, 12));
        if (start > int.MaxValue || length > int.MaxValue) throw Damaged("wsmp");
        // The second kind of level 2 goes on behind the loop when the key is let go.
        return tuning with { LoopStart = (int)start, LoopFrames = (int)length, EndsWithKey = Number(loop, 4) == 1 };
    }

    private static Wave ReadWave(ReadOnlyMemory<byte> data)
    {
        Part? format = null;
        ReadOnlyMemory<byte>? samples = null;
        Tuning? tuning = null;
        foreach (var part in Parts(data))
        {
            switch (part.Id)
            {
                case "fmt ":
                    Require(part, 16);
                    format = part;
                    break;
                case "data":
                    samples = part.Data;
                    break;
                case "wsmp":
                    tuning = ReadTuning(part);
                    break;
            }
        }
        if (format is not { } found) throw Damaged("fmt ");
        var head = found.Data.Span;
        var (tag, channels, rate, bits) = (BinaryPrimitives.ReadUInt16LittleEndian(head), BinaryPrimitives.ReadUInt16LittleEndian(head[2..]), Number(head, 4), BinaryPrimitives.ReadUInt16LittleEndian(head[14..]));
        if (tag != 1 || channels != 1 || bits is not (8 or 16) || rate is 0 or > 192_000)
            throw new InvalidDataException($"The DLS file has samples that are not read: format {tag}, {channels} channels, {bits} bits, {rate} Hz.");
        return new Wave((int)rate, bits, samples ?? throw Damaged("data"), tuning);
    }

    private static uint[] ReadPool(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8) throw Damaged("ptbl");
        var (size, count) = (Number(data, 0), Number(data, 4));
        if (size < 8 || size > data.Length || count > (data.Length - size) / 4) throw Damaged("ptbl");
        var pool = new uint[count];
        for (var index = 0; index < pool.Length; index++) pool[index] = Number(data, (int)size + 4 * index);
        return pool;
    }

    private static Articulation ReadArticulation(ReadOnlyMemory<byte> data)
    {
        var articulation = new Articulation();
        foreach (var part in Parts(data))
        {
            if (part.Id is not ("art1" or "art2")) continue;
            Require(part, 8);
            var blocks = part.Data.Span;
            var (size, count) = (Number(blocks, 0), Number(blocks, 4));
            if (size < 8 || size > blocks.Length || count > (blocks.Length - size) / 12) throw Damaged(part.Id);
            for (var index = 0; index < count; index++)
            {
                var block = blocks.Slice((int)size + 12 * index, 12);
                articulation.Take(BinaryPrimitives.ReadUInt16LittleEndian(block), BinaryPrimitives.ReadUInt16LittleEndian(block[2..]), BinaryPrimitives.ReadUInt16LittleEndian(block[4..]), BinaryPrimitives.ReadInt32LittleEndian(block[8..]));
            }
        }
        return articulation;
    }

    private static string ReadName(ReadOnlyMemory<byte> info)
    {
        foreach (var part in Parts(info))
        {
            if (part.Id != "INAM") continue;
            var text = part.Data.Span[..Math.Min(part.Data.Length, 255)];
            var end = text.IndexOf((byte)0);
            return string.Concat(Encoding.Latin1.GetString(end < 0 ? text : text[..end]).Select(static letter => letter is >= ' ' and <= '~' ? letter : '?')).Trim();
        }
        return "";
    }

    // The chunks of a list, whose id is the kind of a list where one lies in it. Each must lie inside it.
    private static IEnumerable<Part> Parts(ReadOnlyMemory<byte> list)
    {
        for (var at = 0L; at + 8 <= list.Length;)
        {
            var id = Encoding.Latin1.GetString(list.Span.Slice((int)at, 4));
            var size = Number(list.Span, (int)at + 4);
            if (size > list.Length - at - 8) throw Damaged(id);
            var data = list.Slice((int)at + 8, (int)size);
            if (id == "LIST")
            {
                if (size < 4) throw Damaged(id);
                (id, data) = (Encoding.Latin1.GetString(data.Span[..4]), data[4..]);
            }
            yield return new Part(id, (int)at, data);
            at += 8 + size + size % 2;
        }
    }

    private static void Add<T>(List<T> list, T entry)
    {
        CheckCount(list.Count);
        list.Add(entry);
    }

    private static void CheckCount(long count)
    {
        if (count >= MaximumEntries) throw new InvalidDataException("The DLS file has more instruments, or parts of them, than a sound font can have.");
    }

    private static void Require(Part part, int bytes)
    {
        if (part.Data.Length < bytes) throw Damaged(part.Id);
    }

    private static uint Number(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt32LittleEndian(data[at..]);

    private static InvalidDataException Damaged(string id) => new($"The DLS file is damaged in its part '{id}'.");

    private readonly record struct Part(string Id, int Offset, ReadOnlyMemory<byte> Data);

    private sealed record Instrument(string Name, int Bank, int FineBank, int Program, Articulation Articulation, List<Region> Regions);

    /// <param name="Keys">The keys that it is played for, both ends included.</param>
    /// <param name="Velocities">The same of the velocities.</param>
    /// <param name="Overlaps">Whether a second note of the same key and channel leaves the first one sounding (F_RGN_OPTION_SELFNONEXCLUSIVE).</param>
    /// <param name="Group">A note ends the others of its group; 0 for none.</param>
    /// <param name="Cue">Its sample's number in the pool.</param>
    /// <param name="Tuning">In place of the sample's; null for the sample's.</param>
    /// <param name="Articulation">In place of the instrument's; null for the instrument's.</param>
    private sealed record Region((int Low, int High) Keys, (int Low, int High) Velocities, bool Overlaps, int Group, uint Cue, Tuning? Tuning, Articulation? Articulation);

    /// <param name="Root">The key at which the sample has its own rate.</param>
    /// <param name="Cents">What it is tuned higher by.</param>
    /// <param name="Gain">In 1/655,360 dB.</param>
    /// <param name="LoopStart">The loop's first frame.</param>
    /// <param name="LoopFrames">Its length; 0 without one.</param>
    /// <param name="EndsWithKey">Whether what lies behind the loop follows when the key is let go.</param>
    private sealed record Tuning(int Root, int Cents, int Gain, int LoopStart, int LoopFrames, bool EndsWithKey);

    private sealed record Wave(int Rate, int Bits, ReadOnlyMemory<byte> Data, Tuning? Tuning)
    {
        public int Frames => Data.Length / (Bits / 8);
    }

    /// <summary>The connections of level 1, by their destination, with its defaults. The values are in 1/65,536 of cents, timecents or tenths of a percent.</summary>
    private sealed class Articulation
    {
        private const ushort None = 0;
        private const ushort Lfo = 1;
        private const ushort Velocity = 2;
        private const ushort Key = 3;
        private const ushort SecondEnvelope = 5;

        private readonly Dictionary<(ushort Source, ushort Destination), int> _values = [];

        // One that a controller scales is left out: the synthesizer has its own vibrato by the modulation wheel.
        public void Take(ushort source, ushort control, ushort destination, int value)
        {
            if (control == None && source <= SecondEnvelope && destination < 0x400) _values[(source, destination)] = value;
        }

        /// <summary>What a key more or less changes the pitch by, in cents. The whole range of 128 keys has 12,800.</summary>
        public int KeyCents => Limit(Value(Key, 0x003, 12_800) / 128, 0, 1_200);

        /// <summary>All of them, also those that a sound font has as its own defaults, since a region's replace its instrument's.</summary>
        public IEnumerable<(int Kind, int Value)> Generators()
        {
            var (frequency, delay) = (Limit(Value(None, 0x104, -851.32), -16_000, 4_500), Time(Value(None, 0x105, -7_972.63)));
            // One oscillator in DLS is both of a sound font.
            yield return (21, delay);
            yield return (22, frequency);
            yield return (23, delay);
            yield return (24, frequency);
            yield return (6, Limit(Value(Lfo, 0x003, 0), -12_000, 12_000));
            // Tenths of a decibel. The synthesizer hears only a positive one, and the sign only turns the wave.
            yield return (13, Limit(Math.Abs(Value(Lfo, 0x001, 0)), 0, 960));
            yield return (17, Limit(Value(None, 0x004, 0), -500, 500));

            yield return (34, Time(WithVelocity(0x206)));
            yield return Decay(0x207, FallTimecents, 36);
            yield return KeyToDecay(0x207, 40);
            // A level is a share of the 96 dB, not of the amplitude.
            yield return (37, Limit((1_000 - Value(None, 0x20A, 1_000)) * SilenceDecibels / 100, 0, 10 * (int)SilenceDecibels));
            yield return (38, Time(Value(None, 0x209, NoTime) + FallTimecents));

            yield return (26, Time(WithVelocity(0x30A) + AttackTimecents));
            yield return Decay(0x30B, 0, 28);
            yield return KeyToDecay(0x30B, 32);
            yield return (29, Limit(1_000 - Value(None, 0x30E, 1_000), 0, 1_000));
            yield return (30, Time(Value(None, 0x30D, NoTime)));
            yield return (7, Limit(Value(SecondEnvelope, 0x003, 0), -12_000, 12_000));
        }

        private double Value(ushort source, ushort destination, double otherwise)
        {
            if (!_values.TryGetValue((source, destination), out var value)) return otherwise;
            // No time at all.
            return value == int.MinValue ? NoTime : value / 65_536.0;
        }

        private double WithVelocity(ushort destination) => Value(None, destination, NoTime) + Value(Velocity, destination, 0) * UsualVelocity / 128;

        // DLS counts from the key 0 on, and a sound font from the key 60.
        private (int, int) Decay(ushort destination, double more, int kind) => (kind, Time(Value(None, destination, NoTime) + Value(Key, destination, 0) * 60 / 128 + more));

        private (int, int) KeyToDecay(ushort destination, int kind) => (kind, Limit(-Value(Key, destination, 0) / 128, -1_200, 1_200));

        private static int Time(double timecents) => Limit(timecents, ShortestTime, LongestTime);
    }

    private static int Limit(double value, int low, int high) => (int)Math.Round(Math.Clamp(value, low, high), MidpointRounding.AwayFromZero);

    /// <summary>A sample as the font has it, with the frames of silence behind it. A short loop is there <paramref name="More"/> times more, each up to <paramref name="LoopEnd"/>.</summary>
    private readonly record struct Piece(Wave Wave, int LoopEnd, int LoopFrames, int More)
    {
        public int Frames => Wave.Frames + More * LoopFrames;
    }

    /// <summary>The lists of the sound font, as they grow. The samples, which are nearly all of it, are only written into the file, once its size is known.</summary>
    private sealed class Writer(Dictionary<uint, Wave> waves, uint[] pool)
    {
        private readonly List<Piece> _samples = [];
        private readonly ArrayBufferWriter<byte> _sampleHeads = new();
        private readonly ArrayBufferWriter<byte> _presets = new();
        private readonly ArrayBufferWriter<byte> _presetZones = new();
        private readonly ArrayBufferWriter<byte> _presetGenerators = new();
        private readonly ArrayBufferWriter<byte> _instruments = new();
        private readonly ArrayBufferWriter<byte> _zones = new();
        private readonly ArrayBufferWriter<byte> _generators = new();
        private readonly Dictionary<uint, int> _starts = [];
        private readonly Dictionary<(uint Cue, int LoopStart, int LoopFrames), int> _heads = [];
        private readonly List<bool> _overlaps = [];
        private long _sampleFrames;

        public IReadOnlyList<bool> Overlaps => _overlaps;

        public void Add(Instrument instrument)
        {
            var index = _instruments.WrittenCount / 22;
            Name(_presets, instrument.Name);
            Shorts(_presets, instrument.Program, instrument.Bank, Count(_presetZones, 4), 0, 0, 0, 0, 0, 0);
            Shorts(_presetZones, Count(_presetGenerators, 4), 0);
            Shorts(_presetGenerators, 41, index);

            Name(_instruments, instrument.Name);
            Shorts(_instruments, Count(_zones, 4));
            Shorts(_zones, Count(_generators, 4), 0);
            foreach (var (kind, value) in instrument.Articulation.Generators()) Shorts(_generators, kind, value);
            foreach (var region in instrument.Regions) Add(region, region.Articulation ?? instrument.Articulation);
        }

        public byte[] ToArray(string name)
        {
            // The entries that end the lists. The ends of the generators and modulators are not read.
            _presets.Write(new byte[24]);
            Shorts(_presets, Count(_presetZones, 4), 0, 0, 0, 0, 0, 0);
            Shorts(_presetZones, Count(_presetGenerators, 4), 0);
            _instruments.Write(new byte[20]);
            Shorts(_instruments, Count(_zones, 4));
            Shorts(_zones, Count(_generators, 4), 0);
            _presetGenerators.Write(new byte[4]);
            _generators.Write(new byte[4]);
            _sampleHeads.Write(new byte[46]);
            var bank = Encoding.ASCII.GetBytes(name.PadRight(name.Length + 2 - name.Length % 2, '\0'));

            var sampleBytes = (int)(2 * _sampleFrames);
            var first = new ArrayBufferWriter<byte>();
            first.Write("RIFF\0\0\0\0sfbk"u8);
            List(first, "INFO", ("ifil", new byte[] { 2, 0, 1, 0 }), ("INAM", bank));
            Head(first, "LIST", 4 + 8 + sampleBytes);
            first.Write("sdta"u8);
            Head(first, "smpl", sampleBytes);
            var last = new ArrayBufferWriter<byte>();
            List(last, "pdta", ("phdr", _presets.WrittenMemory), ("pbag", _presetZones.WrittenMemory), ("pmod", new byte[10]), ("pgen", _presetGenerators.WrittenMemory), ("inst", _instruments.WrittenMemory), ("ibag", _zones.WrittenMemory), ("imod", new byte[10]), ("igen", _generators.WrittenMemory), ("shdr", _sampleHeads.WrittenMemory));
            var file = new byte[first.WrittenCount + sampleBytes + last.WrittenCount];
            first.WrittenSpan.CopyTo(file);
            last.WrittenSpan.CopyTo(file.AsSpan(first.WrittenCount + sampleBytes));
            BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(4), file.Length - 8);
            var samples = file.AsSpan(first.WrittenCount, sampleBytes);
            foreach (var piece in _samples) samples = Write(piece, samples);
            return file;
        }

        private void Add(Region region, Articulation articulation)
        {
            if (region.Cue >= pool.Length || !waves.TryGetValue(pool[region.Cue], out var wave)) throw Damaged("wlnk");
            // The region's replaces the sample's as a whole.
            var tuning = region.Tuning ?? wave.Tuning ?? new Tuning(60, 0, 0, 0, 0, false);
            if (tuning.LoopStart > wave.Frames - tuning.LoopFrames) throw Damaged("wsmp");
            var sample = SampleOf(pool[region.Cue], wave, tuning);

            Shorts(_zones, Count(_generators, 4), 0);
            Shorts(_generators, 43, region.Keys.Low | region.Keys.High << 8);
            Shorts(_generators, 44, region.Velocities.Low | region.Velocities.High << 8);
            if (region.Articulation is not null) foreach (var (kind, value) in articulation.Generators()) Shorts(_generators, kind, value);
            Shorts(_generators, 48, Limit(-tuning.Gain / 65_536.0 / AttenuationFactor, short.MinValue, short.MaxValue));
            // A pitch that follows the keys by more or less than a semitone does so from the key 0 on in DLS, and from the root in a sound font.
            Shorts(_generators, 52, Limit(tuning.Cents + tuning.Root * (articulation.KeyCents - 100), short.MinValue, short.MaxValue));
            Shorts(_generators, 56, articulation.KeyCents);
            Shorts(_generators, 58, tuning.Root);
            Shorts(_generators, 57, region.Group & 0x7F);
            Shorts(_generators, 54, tuning.LoopFrames == 0 ? 0 : tuning.EndsWithKey ? 3 : 1);
            Shorts(_generators, 53, sample);
            _overlaps.Add(region.Overlaps);
        }

        private int SampleOf(uint cue, Wave wave, Tuning tuning)
        {
            var key = (cue, tuning.LoopStart, tuning.LoopFrames);
            if (_heads.TryGetValue(key, out var head)) return head;
            int start, frames, loopFrames;
            if (tuning.LoopFrames is > 0 and < MinimumLoopFrames)
            {
                var more = (MinimumLoopFrames - 1) / tuning.LoopFrames;
                var piece = new Piece(wave, tuning.LoopStart + tuning.LoopFrames, tuning.LoopFrames, more);
                (start, frames, loopFrames) = (Add(piece), piece.Frames, (more + 1) * tuning.LoopFrames);
            }
            else
            {
                if (!_starts.TryGetValue(cue, out start))
                {
                    start = Add(new Piece(wave, 0, 0, 0));
                    _starts.Add(cue, start);
                }
                (frames, loopFrames) = (wave.Frames, tuning.LoopFrames);
            }
            head = Count(_sampleHeads, 46);
            _heads.Add(key, head);
            Name(_sampleHeads, "");
            Span<byte> numbers = stackalloc byte[26];
            numbers.Clear();
            BinaryPrimitives.WriteInt32LittleEndian(numbers, start);
            BinaryPrimitives.WriteInt32LittleEndian(numbers[4..], start + frames);
            BinaryPrimitives.WriteInt32LittleEndian(numbers[8..], start + tuning.LoopStart);
            BinaryPrimitives.WriteInt32LittleEndian(numbers[12..], start + tuning.LoopStart + loopFrames);
            BinaryPrimitives.WriteInt32LittleEndian(numbers[16..], wave.Rate);
            numbers[20] = 60;
            numbers[24] = 1;
            _sampleHeads.Write(numbers);
            return head;
        }

        // Its first frame. Many regions may each want a copy of one long sample.
        private int Add(Piece piece)
        {
            var start = _sampleFrames;
            _sampleFrames += piece.Frames + SilentFrames;
            if (2 * _sampleFrames > MaximumSampleBytes) throw new InvalidDataException($"The DLS file has more than {MaximumSampleBytes / (1024 * 1024)} MiB of samples.");
            _samples.Add(piece);
            return (int)start;
        }

        // What is left of the space behind the piece, whose silence is there already.
        private static Span<byte> Write(Piece piece, Span<byte> space)
        {
            var (wave, end) = (piece.Wave, piece.LoopEnd);
            space = Write(wave, 0, end, space);
            for (var time = 0; time < piece.More; time++) space = Write(wave, end - piece.LoopFrames, piece.LoopFrames, space);
            return Write(wave, end, wave.Frames - end, space)[(2 * SilentFrames)..];
        }

        private static Span<byte> Write(Wave wave, int first, int frames, Span<byte> space)
        {
            var data = wave.Data.Span.Slice(first * (wave.Bits / 8), frames * (wave.Bits / 8));
            if (wave.Bits == 16) data.CopyTo(space);
            else for (var frame = 0; frame < frames; frame++) BinaryPrimitives.WriteInt16LittleEndian(space[(2 * frame)..], (short)(data[frame] - 128 << 8));
            return space[(2 * frames)..];
        }

        private static int Count(ArrayBufferWriter<byte> list, int entryBytes)
        {
            var count = list.WrittenCount / entryBytes;
            CheckCount(count - 1);
            return (int)count;
        }

        private static void Shorts(ArrayBufferWriter<byte> list, params ReadOnlySpan<int> values)
        {
            foreach (var value in values)
            {
                BinaryPrimitives.WriteInt16LittleEndian(list.GetSpan(2), (short)value);
                list.Advance(2);
            }
        }

        private static void Name(ArrayBufferWriter<byte> list, string name) => list.Write(Encoding.ASCII.GetBytes(name[..Math.Min(name.Length, 19)].PadRight(20, '\0')));

        private static void List(ArrayBufferWriter<byte> font, string kind, params ReadOnlySpan<(string Id, ReadOnlyMemory<byte> Data)> parts)
        {
            var size = 4;
            foreach (var (_, data) in parts) size += 8 + (int)data.Length;
            Head(font, "LIST", size);
            font.Write(Encoding.ASCII.GetBytes(kind));
            foreach (var (id, data) in parts)
            {
                Head(font, id, (int)data.Length);
                font.Write(data.Span);
            }
        }

        private static void Head(ArrayBufferWriter<byte> font, string id, int bytes)
        {
            font.Write(Encoding.ASCII.GetBytes(id));
            Shorts(font, bytes, bytes >> 16);
        }
    }
}
