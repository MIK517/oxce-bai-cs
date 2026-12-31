namespace Oxce.UnitTests.Formats;

/// <summary>Files of MPEG audio made by hand, so that no encoder and no sound of others is needed.</summary>
internal static class Mp3TestFile
{
    /// <summary>The bytes of a <see cref="Tone"/> frame: layer III, 64,000 bits a second at 44,100 Hz, mono.</summary>
    public const int ToneLength = 208;

    public const int ToneSamples = 1_152;

    /// <summary>A frame whose samples are all 0, but for what the header says.</summary>
    public static byte[] Silence(uint header, int length)
    {
        var frame = new byte[length];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(frame, header);
        return frame;
    }

    /// <summary>A frame with one line of the spectrum in each of its two halves.</summary>
    /// <param name="gain">The loudness; 4 more are twice as loud.</param>
    /// <param name="bigValues">The pairs of lines that it says to have; more than 288 do not fit.</param>
    /// <param name="mainDataBegin">How many bytes before the frame its data begin.</param>
    public static byte[] Tone(int gain = 190, int bigValues = 1, int mainDataBegin = 0)
    {
        var bits = new List<int>();
        void Add(int value, int count)
        {
            for (var bit = count - 1; bit >= 0; bit--) bits.Add(value >> bit & 1);
        }
        Add(mainDataBegin, 9);
        Add(0, 9); // private bits and the shared scale factors
        for (var half = 0; half < 2; half++)
        {
            Add(3, 12); // the bits of the samples
            Add(bigValues, 9);
            Add(gain, 8);
            Add(0, 5); // no scale factors, a long block
            Add(1, 5); // the first table for each region
            Add(1, 5);
            Add(1, 5);
            Add(0, 10);
        }
        // The pair 1, 0 is "01" in the first table; then its sign.
        Add(0b010, 3);
        Add(0b010, 3);
        var frame = Silence(0xFFFB50C0, ToneLength);
        for (var bit = 0; bit < bits.Count; bit++) frame[4 + bit / 8] |= (byte)(bits[bit] << 7 - bit % 8);
        return frame;
    }

    /// <summary>The frame without sound that an encoder puts first.</summary>
    /// <param name="frames">How many frames follow.</param>
    public static byte[] Information(int frames, int delay, int padding, string encoder = "LAME3.100", string name = "Info", int fields = 0xF)
    {
        var frame = Silence(0xFFFB50C0, ToneLength);
        var position = 4 + 17;
        void Text(string text) => position += System.Text.Encoding.ASCII.GetBytes(text, frame.AsSpan(position));
        void Number(int value)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(position), value);
            position += 4;
        }
        Text(name);
        Number(fields);
        if ((fields & 1) != 0) Number(frames);
        if ((fields & 2) != 0) Number(1);
        if ((fields & 4) != 0) position += 100;
        if ((fields & 8) != 0) Number(1);
        Text(encoder);
        // The name has nine bytes.
        position += 21 - encoder.Length;
        frame[position] = (byte)(delay >> 4);
        frame[position + 1] = (byte)(delay << 4 | padding >> 8);
        frame[position + 2] = (byte)padding;
        return frame;
    }

    /// <summary>An ID3v2 tag with that many bytes in it.</summary>
    public static byte[] Tag(int bytes, bool footer = false)
    {
        var tag = new byte[10 + bytes + (footer ? 10 : 0)];
        TagHeader(bytes, footer).CopyTo(tag, 0);
        return tag;
    }

    public static byte[] TagHeader(int bytes, bool footer = false) =>
        [.. "ID3"u8, 4, 0, (byte)(footer ? 0x10 : 0), (byte)(bytes >> 21 & 0x7F), (byte)(bytes >> 14 & 0x7F), (byte)(bytes >> 7 & 0x7F), (byte)(bytes & 0x7F)];

    /// <summary>The 32 bytes of an APE tag's header, or of its footer.</summary>
    /// <param name="size">The bytes of the tag without its header.</param>
    public static byte[] ApeTag(uint size, bool isHeader) =>
        [.. "APETAGEX"u8, 0xD0, 7, 0, 0, (byte)size, (byte)(size >> 8), (byte)(size >> 16), (byte)(size >> 24), 1, 0, 0, 0, 0, 0, 0, (byte)(isHeader ? 0xA0 : 0x80), .. new byte[8]];

    public static byte[] Join(params IEnumerable<byte[]> parts) => [.. parts.SelectMany(static part => part)];
}
