using System.Buffers.Binary;

namespace Oxce.UnitTests.Formats;

/// <summary>A track of the AdLib player with one sample, and the CAT file that such tracks lie in.</summary>
internal static class AdlibTestTrack
{
    /// <summary>A note that sounds from the first tick on until the track is over 100 steps later.</summary>
    public static byte[] Ending => Make([0, 0xB0, 7, 127, 0, 0x90, 60, 127, 100, 0xFF]);

    /// <summary>The same with an end that starts it again by itself.</summary>
    public static byte[] Looping => Make([0, 0xB0, 7, 127, 0, 0x90, 60, 127, 100, 0xC0, 0x7E, 1]);

    /// <param name="instruments">The bytes of each instrument from the delay before its first command on.</param>
    public static byte[] Make(params byte[][] instruments) => Make([], instruments);

    public static byte[] Make(byte[][] subtracks, byte[][] instruments)
    {
        // No title, a step in every tick or two, and a loud sample that is held.
        List<byte> track = [0, 150, 1, 0x21, 0x21, 0x20, 0, 0xF0, 0xF0, 0x0F, 0x0F, 0, 0, 0, .. new byte[13], (byte)subtracks.Length];
        foreach (var subtrack in subtracks) Add(subtrack);
        track.Add((byte)instruments.Length);
        for (var index = 0; index < instruments.Length; index++) Add([(byte)index, .. instruments[index]]);
        return [.. track];

        void Add(byte[] part)
        {
            track.AddRange([(byte)(part.Length + 4), (byte)((part.Length + 4) >> 8), 0, 0]);
            track.AddRange(part);
        }
    }

    public static byte[] Cat(params byte[][] tracks)
    {
        var table = new byte[8 * tracks.Length];
        var offset = table.Length;
        for (var index = 0; index < tracks.Length; index++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(table.AsSpan(8 * index), offset);
            BinaryPrimitives.WriteInt32LittleEndian(table.AsSpan(8 * index + 4), tracks[index].Length);
            offset += tracks[index].Length;
        }
        return [.. table, .. tracks.SelectMany(static track => track)];
    }
}
