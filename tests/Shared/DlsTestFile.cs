using System.Buffers.Binary;
using System.Text;

namespace Oxce.TestSupport;

/// <summary>
/// A small file of DLS instruments made up by its parts, as those of the systems are read where they lie and never copied. The program 0 and the drums are a tone of 441 Hz at the key 69 that is held, and the program 1 the same an octave higher.
/// </summary>
internal sealed class DlsTestFile
{
    public const int Period = 100;
    public const int SampleFrames = 4 * Period;

    /// <summary>The bank of the drums.</summary>
    public const uint Drums = 0x8000_0000;

    /// <summary>One connection of an articulation, its value in whole units and not in 1/65,536 of them.</summary>
    public readonly record struct Connection(ushort Source, ushort Destination, double Value, ushort Control = 0);

    public sealed record Region(int Wave = 0)
    {
        public (int Low, int High) Keys { get; init; } = (0, 127);

        public (int Low, int High) Velocities { get; init; } = (0, 127);

        public int Group { get; init; }

        /// <summary>Whether a second note of a key leaves the first one sounding.</summary>
        public bool Overlaps { get; init; }

        public byte[]? Tuning { get; init; }

        public Connection[]? Articulation { get; init; }
    }

    public sealed record Instrument(uint Bank, int Program, params Region[] Regions)
    {
        public string Name { get; init; } = "Tone";

        public Connection[]? Articulation { get; init; }
    }

    public sealed record Wave(byte[] Data, int Bits = 16, int Rate = 44_100, byte[]? Tuning = null)
    {
        public int Format { get; init; } = 1;

        public int Channels { get; init; } = 1;
    }

    public List<Instrument> Instruments { get; } = [new(0, 0, new Region()), new(0, 1, new Region { Tuning = Tune(57, loopStart: Period, loopFrames: 2 * Period) }), new(Drums, 0, new Region())];

    public List<Wave> Waves { get; } = [new(Tone(), Tuning: Tune(69, loopStart: Period, loopFrames: 2 * Period))];

    /// <summary>Whether the articulations and regions are those of level 2.</summary>
    public bool Level2 { get; init; }

    /// <summary>A sine of 441 Hz at 44,100 Hz with 16 bits.</summary>
    public static byte[] Tone(int frames = SampleFrames, int period = Period)
    {
        var samples = new byte[2 * frames];
        for (var frame = 0; frame < frames; frame++) BinaryPrimitives.WriteInt16LittleEndian(samples.AsSpan(2 * frame), (short)(20_000 * Math.Sin(2 * Math.PI * frame / period)));
        return samples;
    }

    /// <summary>The part <c>wsmp</c>, with a loop where it has frames.</summary>
    public static byte[] Tune(int root, int cents = 0, double decibels = 0, int loopStart = 0, int loopFrames = 0, int loopKind = 0) =>
        [.. Number(20), .. Short(root), .. Short(cents), .. Number((int)Math.Round(decibels * 655_360)), .. Number(0), .. loopFrames == 0 ? Number(0) : [.. Number(1), .. Number(16), .. Number(loopKind), .. Number(loopStart), .. Number(loopFrames)]];

    public byte[] ToArray()
    {
        var waves = Waves.Select(static wave => List("wave",
            [.. Chunk("fmt ", [.. Short(wave.Format), .. Short(wave.Channels), .. Number(wave.Rate), .. Number(wave.Rate * wave.Channels * wave.Bits / 8), .. Short(wave.Channels * wave.Bits / 8), .. Short(wave.Bits)]),
                .. wave.Tuning is null ? [] : Chunk("wsmp", wave.Tuning), .. Chunk("data", wave.Data)])).ToArray();
        var places = new List<byte>();
        var place = 0;
        foreach (var wave in waves)
        {
            places.AddRange(Number(place));
            place += wave.Length;
        }
        return Riff([.. Chunk("colh", Number(Instruments.Count)), .. List("lins", [.. Instruments.SelectMany(Make)]), .. Chunk("ptbl", [.. Number(8), .. Number(waves.Length), .. places]),
            .. List("wvpl", [.. waves.SelectMany(static wave => wave)]), .. List("INFO", Chunk("INAM", "Made DLS\0"u8.ToArray()))]);
    }

    public static byte[] Riff(byte[] parts) => [.. "RIFF"u8, .. Number(parts.Length + 4), .. "DLS "u8, .. parts];

    public static byte[] List(string kind, byte[] parts) => Chunk("LIST", [.. Encoding.ASCII.GetBytes(kind), .. parts]);

    /// <summary>With the byte that fills an odd size up.</summary>
    public static byte[] Chunk(string id, byte[] data) => [.. Encoding.ASCII.GetBytes(id), .. Number(data.Length), .. data, .. new byte[data.Length % 2]];

    private byte[] Make(Instrument instrument) => List("ins ", [.. Chunk("insh", [.. Number(instrument.Regions.Length), .. Number((int)instrument.Bank), .. Number(instrument.Program)]),
        .. List("lrgn", [.. instrument.Regions.SelectMany(Make)]), .. Make(instrument.Articulation), .. List("INFO", Chunk("INAM", [.. Encoding.Latin1.GetBytes(instrument.Name), 0]))]);

    private byte[] Make(Region region) => List(Level2 ? "rgn2" : "rgn ", [.. Chunk("rgnh", [.. Short(region.Keys.Low), .. Short(region.Keys.High), .. Short(region.Velocities.Low), .. Short(region.Velocities.High), .. Short(region.Overlaps ? 1 : 0), .. Short(region.Group)]),
        .. region.Tuning is null ? [] : Chunk("wsmp", region.Tuning), .. Chunk("wlnk", [.. Short(0), .. Short(0), .. Number(1), .. Number(region.Wave)]), .. Make(region.Articulation)]);

    private byte[] Make(Connection[]? connections) => connections is null ? [] : List(Level2 ? "lar2" : "lart", Chunk(Level2 ? "art2" : "art1",
        [.. Number(8), .. Number(connections.Length), .. connections.SelectMany(static one => (byte[])[.. Short(one.Source), .. Short(one.Control), .. Short(one.Destination), .. Short(0), .. Number((int)Math.Round(one.Value * 65_536))])]));

    private static byte[] Number(int value) => SoundFontTestFile.Number(value);

    private static byte[] Short(int value) => [(byte)value, (byte)(value >> 8)];
}
