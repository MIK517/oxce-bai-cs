using System.Buffers.Binary;
using System.Text;

namespace Oxce.TestSupport;

/// <summary>
/// A small sound font (SF2) made up by its parts, since none is in the repository. Its presets 0 and 1 are the instruments 0 and 1, and the drums the second: a tone of 441 Hz at the key 69 that is held, and the same an octave higher.
/// </summary>
internal sealed class SoundFontTestFile
{
    private const int Period = 100;
    private const int SampleFrames = 4 * Period;

    private static readonly string[] ParameterLists = ["phdr", "pbag", "pmod", "pgen", "inst", "ibag", "imod", "igen", "shdr"];

    /// <summary>A generator with its value.</summary>
    public readonly record struct Generator(ushort Kind, short Value);

    public const ushort Release = 38;
    public const ushort CoarseTune = 51;
    public const ushort Instrument = 41;

    /// <summary>With <see cref="Range"/>, and before the other generators of a zone.</summary>
    public const ushort Keys = 43;

    /// <summary>As <see cref="Keys"/>, behind these.</summary>
    public const ushort Velocities = 44;

    public const ushort Sample = 53;
    public const ushort SampleModes = 54;

    /// <summary>The value of <see cref="Keys"/> and <see cref="Velocities"/>, both ends included.</summary>
    public static short Range(int low, int high) => (short)(low | high << 8);

    /// <summary>The parts of the three lists, to be changed before <see cref="ToArray"/>.</summary>
    public Dictionary<string, byte[]> Parts { get; } = new(StringComparer.Ordinal);

    public SoundFontTestFile(int loopFrames = 2 * Period)
    {
        Parts["ifil"] = [2, 0, 1, 0];
        Parts["INAM"] = Encoding.ASCII.GetBytes("Made font\0");
        var samples = new byte[2 * (SampleFrames + 46)];
        for (var frame = 0; frame < SampleFrames; frame++) BinaryPrimitives.WriteInt16LittleEndian(samples.AsSpan(2 * frame), (short)(20_000 * Math.Sin(2 * Math.PI * frame / Period)));
        Parts["smpl"] = samples;
        // Terminal entries end the lists.
        Parts["shdr"] = [.. Name("Tone"), .. Number(0), .. Number(SampleFrames), .. Number(Period), .. Number(Period + loopFrames), .. Number(44_100), 69, 0, 0, 0, 1, 0, .. new byte[46]];
        (Parts["pmod"], Parts["imod"]) = (new byte[10], new byte[10]);
        SetPresets([[[new(Instrument, 0)]], [[new(Instrument, 1)]], [[new(Instrument, 1)]]]);
        SetInstruments([[[new(SampleModes, 1), new(Sample, 0)]], [[new(CoarseTune, 12), new(SampleModes, 1), new(Sample, 0)]]]);
    }

    /// <summary>The instruments, each by its zones and their generators.</summary>
    public void SetInstruments(Generator[][][] instruments)
    {
        (Parts["ibag"], Parts["igen"]) = Zones(instruments);
        Parts["inst"] = List(instruments, static (index, zone) => [.. Name($"I{index}"), .. Short(zone)]);
    }

    /// <summary>The presets of the programs from 0 on, the third of the drums.</summary>
    public void SetPresets(Generator[][][] presets)
    {
        (Parts["pbag"], Parts["pgen"]) = Zones(presets);
        Parts["phdr"] = List(presets, static (index, zone) => [.. Name($"P{index}"), .. Short(index == 2 ? 0 : index), .. Short(index == 2 ? 128 : 0), .. Short(zone), .. new byte[12]]);
    }

    public byte[] ToArray()
    {
        byte[] lists = [.. List("INFO", Parts.Keys.Where(static id => id is "ifil" or "iver" || char.IsUpper(id[0]))), .. List("sdta", Parts.Keys.Where(static id => id is "smpl" or "sm24")), .. List("pdta", ParameterLists.Where(Parts.ContainsKey))];
        return [.. "RIFFsize"u8, .. "sfbk"u8, .. lists];

        byte[] List(string kind, IEnumerable<string> ids)
        {
            byte[] parts = [.. ids.SelectMany(id => Chunk(id, Parts[id]))];
            return Chunk("LIST", [.. Encoding.ASCII.GetBytes(kind), .. parts]);
        }
    }

    public static byte[] Chunk(string id, byte[] data) => [.. Encoding.ASCII.GetBytes(id), .. Number(data.Length), .. data];

    public static byte[] Number(int value) => [(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)];

    private static byte[] Short(int value) => [(byte)value, (byte)(value >> 8)];

    private static byte[] Name(string name) => Encoding.ASCII.GetBytes(name.PadRight(20, '\0'));

    private static byte[] List(Generator[][][] entries, Func<int, int, byte[]> entry)
    {
        var zone = 0;
        var list = new List<byte>();
        for (var index = 0; index <= entries.Length; index++)
        {
            list.AddRange(entry(index, zone));
            if (index < entries.Length) zone += entries[index].Length;
        }
        return [.. list];
    }

    private static (byte[] Bags, byte[] Generators) Zones(Generator[][][] entries)
    {
        var (bags, generators) = (new List<byte>(), new List<byte>());
        foreach (var zone in entries.SelectMany(static entry => entry))
        {
            bags.AddRange([.. Short(generators.Count / 4), 0, 0]);
            foreach (var (kind, value) in zone) generators.AddRange([.. Short(kind), .. Short(value)]);
        }
        bags.AddRange([.. Short(generators.Count / 4), 0, 0]);
        generators.AddRange(new byte[4]);
        return ([.. bags], [.. generators]);
    }
}

/// <summary>A standard MIDI file made of its tracks' bytes.</summary>
internal static class MidiTestFile
{
    /// <summary>The end of a track, after the ticks before it.</summary>
    public static byte[] End(int ticks) => [(byte)(ticks >> 7 | 0x80), (byte)(ticks & 0x7F), 0xFF, 0x2F, 0];

    /// <summary>With 100 ticks in a quarter, which last half a second: a tick has 220.5 sample frames.</summary>
    public static byte[] Make(params byte[][] tracks) => Make(1, 100, tracks);

    public static byte[] Make(int format, int division, params byte[][] tracks) =>
        [.. "MThd"u8, 0, 0, 0, 6, .. Big(format), .. Big(tracks.Length), .. Big(division), .. tracks.SelectMany(static track => Chunk("MTrk", track))];

    public static byte[] Chunk(string id, byte[] data) => [.. Encoding.ASCII.GetBytes(id), .. Big(data.Length >> 16), .. Big(data.Length), .. data];

    private static byte[] Big(int value) => [(byte)(value >> 8), (byte)value];
}
