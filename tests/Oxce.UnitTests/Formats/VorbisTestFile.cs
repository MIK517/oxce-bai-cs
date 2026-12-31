using System.Buffers.Binary;

namespace Oxce.UnitTests.Formats;

/// <summary>
/// OGG Vorbis files made by hand, so that no encoder and no sound of others is needed. As every code of a codebook is used, a packet of any bits is a sound: the setup is made up from a seed, and so are the packets.
/// </summary>
internal sealed class VorbisTestFile
{
    private const int Stream = 77;

    public int Channels { get; init; } = 2;

    public int Rate { get; init; } = 22_050;

    /// <summary>The powers of two of the two block lengths.</summary>
    public (int Short, int Long) Blocks { get; init; } = (6, 8);

    public int Floor { get; init; } = 1;

    public int Residue { get; init; } = 2;

    public bool IsCoupled { get; init; } = true;

    /// <summary>Whether each channel has a floor and a residue for itself, of the other kinds for the odd ones.</summary>
    public bool IsSplit { get; init; }

    /// <summary>The modes: one for short blocks, and copies of the one for long blocks, so that the number of a mode has more bits.</summary>
    public int Modes { get; init; } = 2;

    public int Seed { get; init; }

    /// <summary>The order, the rate and the steps of floor 0; by the seed and the file's rate for null.</summary>
    public (int Order, int Rate, int Steps)? Filter { get; init; }

    /// <summary>The bits of floor 0's loudness, a multiple of 6. The first channel's is the same with any of them.</summary>
    public int AmplitudeBits { get; init; } = 6;

    /// <summary>The kind of the residue whose classes have no books, so that it tells nothing but them; null for none.</summary>
    public int? EmptyResidue { get; init; }

    /// <summary>The classes of the partitions of floor 1: 0 has three points and 1 has two.</summary>
    public int[] Partitions { get; init; } = [0, 1, 0];

    /// <summary>The heights of the first channel at both ends of floor 1; by chance for null.</summary>
    public (int First, int Last)? Ends { get; init; }

    /// <summary>The power of two of the last point of floor 1; the number of lines of a long block for null.</summary>
    public int? LastPoint { get; init; }

    /// <summary>Changes a book before it is written.</summary>
    public Func<int, Book, Book> Change { get; init; } = static (_, book) => book;

    /// <summary>The bits of a packet, the lowest of each byte first.</summary>
    public sealed class Bits
    {
        private readonly List<byte> _bytes = [];
        private int _count;

        public Bits Add(long value, int count)
        {
            for (var bit = 0; bit < count; bit++, _count++)
            {
                if (_count % 8 == 0) _bytes.Add(0);
                _bytes[^1] |= (byte)((value >> bit & 1) << _count % 8);
            }
            return this;
        }

        public Bits Add(ReadOnlySpan<byte> bytes)
        {
            foreach (var value in bytes) Add(value, 8);
            return this;
        }

        public byte[] ToArray() => [.. _bytes];
    }

    /// <param name="Lengths">Of each entry's code; 0 for one that is not used.</param>
    /// <param name="Minimum">What is added to each value, in steps.</param>
    /// <param name="Scale">The steps are of 1/1,024, times two by this power.</param>
    /// <param name="Kind">1 for vectors of combined values, 2 for vectors of their own, 0 for none.</param>
    public sealed record Book(int[] Lengths, int Dimensions, int Kind = 0, bool IsSequence = false, int[]? Values = null, bool IsOrdered = false, int Minimum = -7, int Scale = 0)
    {
        public void Write(Bits bits)
        {
            bits.Add(0x564342, 24).Add(Dimensions, 16).Add(Lengths.Length, 24).Add(IsOrdered ? 1 : 0, 1);
            if (IsOrdered)
            {
                bits.Add(Lengths[0] - 1, 5);
                for (var (entry, length) = (0, Lengths[0]); entry < Lengths.Length; length++)
                {
                    var count = Lengths.Count(item => item == length);
                    bits.Add(count, 32 - int.LeadingZeroCount(Lengths.Length - entry));
                    entry += count;
                }
            }
            else
            {
                var isSparse = Lengths.Contains(0);
                bits.Add(isSparse ? 1 : 0, 1);
                foreach (var length in Lengths)
                {
                    if (isSparse) bits.Add(length > 0 ? 1 : 0, 1);
                    if (length > 0) bits.Add(length - 1, 5);
                }
            }
            bits.Add(Kind, 4);
            if (Kind == 0) return;
            bits.Add((Minimum < 0 ? 1L << 31 : 0) | 778L + Scale << 21 | (long)Math.Abs(Minimum), 32).Add(778L + Scale << 21 | 1, 32).Add(3, 4).Add(IsSequence ? 1 : 0, 1);
            foreach (var value in Values!) bits.Add(value, 4);
        }
    }

    public byte[][] Headers() => [Identification(), Comments, Setup()];

    public byte[] Identification(int version = 0) => new Bits().Add([1, .. "vorbis"u8]).Add(version, 32).Add(Channels, 8).Add(Rate, 32).Add(0, 32).Add(0, 32).Add(0, 32).Add(Blocks.Short, 4).Add(Blocks.Long, 4).Add(1, 1).ToArray();

    public static byte[] Comments => [3, .. "vorbis"u8, 1, 0, 0, 0, (byte)'x', 0, 0, 0, 0, 1];

    /// <summary>Eight codebooks, a floor of each kind, three residues, a mapping and a mode for each block length.</summary>
    public byte[] Setup()
    {
        var random = new Random(Seed);
        var bits = new Bits().Add([5, .. "vorbis"u8]);
        // The heights of floor 1 are mostly low, so that its lines have to be larger.
        var scale = Floor == 1 && !IsSplit ? 6 : 0;
        // The classes of a residue, vectors of both kinds, and the heights of floor 1 with their choices.
        Book[] books =
        [
            new(Codes(random, 9, false), 2),
            new(Codes(random, 81, true), 4, 1, false, Numbers(random, 3), Scale: scale),
            new(Codes(random, 40, false), 2, 2, true, Numbers(random, 80), Scale: scale),
            new([.. Codes(random, 17, false).Order()], 1, 1, false, Numbers(random, 17), IsOrdered: true, Scale: scale),
            new([.. Codes(random, 60, false), 0, 0, 0], 1),
            new(Codes(random, 16, false), 1),
            // One entry alone.
            new([0, 0, 1, 0], 3, 2, false, Numbers(random, 12)),
            // The angles of floor 0, which go up from 0 to about 3.
            new(Codes(random, 32, false), 2, 2, true, [.. Numbers(random, 64).Select(static number => number / 2)], Minimum: 4, Scale: 5),
        ];
        bits.Add(books.Length - 1, 8);
        for (var index = 0; index < books.Length; index++) Change(index, books[index]).Write(bits);
        bits.Add(0, 6).Add(0, 16);

        // Floor 0: order, rate, steps, bits and offset of the amplitude, books.
        var filter = Filter ?? (9 + Seed % 2, Rate, 64);
        bits.Add(1, 6).Add(0, 16).Add(filter.Order, 8).Add(filter.Rate, 16).Add(filter.Steps, 16).Add(AmplitudeBits, 6).Add(1, 8).Add(1, 4).Add(7, 8).Add(7, 8);
        // Floor 1: partitions of two classes, the first with a choice of four books, of which one is none.
        bits.Add(1, 16).Add(Partitions.Length, 5);
        foreach (var partition in Partitions) bits.Add(partition, 4);
        if (Partitions.Length > 0) bits.Add(2, 3).Add(2, 2).Add(5, 8).Add(5, 8).Add(0, 8).Add(6, 8).Add(5, 8);
        if (Partitions.Contains(1)) bits.Add(1, 3).Add(0, 2).Add(5, 8);
        var width = LastPoint ?? Blocks.Long - 1;
        bits.Add(Seed & 3, 2).Add(width, 4);
        foreach (var point in Enumerable.Range(1, (1 << width) - 1).OrderBy(_ => random.Next()).Take(Partitions.Sum(static partition => 3 - partition))) bits.Add(point, width);

        // The three residues: partitions of 8 or 24 lines, which the reference's decoder wants to begin at the first of the channels that share them, three classes with one, two and no passes.
        bits.Add(2, 6);
        for (var kind = 0; kind < 3; kind++)
        {
            bits.Add(kind, 16).Add(Channels, 24).Add(1_000, 24).Add(Channels > 2 ? 23 : 7, 24).Add(2, 6).Add(0, 8);
            if (kind == EmptyResidue) bits.Add(0, 12);
            else bits.Add(1, 3).Add(0, 1).Add(2, 3).Add(1, 1).Add(1, 5).Add(0, 3).Add(0, 1).Add(1, 8).Add(2, 8).Add(3, 8);
        }

        var groups = IsSplit ? Channels : 1;
        bits.Add(0, 6).Add(0, 16).Add(groups > 1 ? 1 : 0, 1);
        if (groups > 1) bits.Add(groups - 1, 4);
        var isCoupled = IsCoupled && Channels > 1;
        bits.Add(isCoupled ? 1 : 0, 1);
        if (isCoupled)
        {
            var channelBits = 32 - int.LeadingZeroCount(Channels - 1);
            bits.Add(Channels - 2, 8);
            for (var channel = 1; channel < Channels; channel++) bits.Add(channel - 1, channelBits).Add(channel, channelBits);
        }
        bits.Add(0, 2);
        if (groups > 1) for (var channel = 0; channel < Channels; channel++) bits.Add(channel, 4);
        for (var group = 0; group < groups; group++) bits.Add(0, 8).Add((Floor + group) % 2, 8).Add((Residue + group) % 3, 8);
        bits.Add(Modes - 1, 6).Add(0, 41);
        for (var mode = 1; mode < Modes; mode++) bits.Add(1, 1).Add(0, 40);
        return bits.Add(1, 1).ToArray();
    }

    /// <summary>Audio packets of made-up bits, whose blocks are long and short in turns of their own.</summary>
    /// <param name="isLong">The lengths of the blocks; by chance for null.</param>
    public byte[][] Packets(int count, bool[]? isLong = null)
    {
        var random = new Random(Seed + 1);
        isLong ??= [.. Enumerable.Range(0, count).Select(_ => random.Next(3) != 0)];
        var packets = new byte[count][];
        var heightBits = 8 - ((Seed & 3) + 1) / 2;
        for (var index = 0; index < count; index++)
        {
            var bits = new Bits().Add(0, 1).Add(isLong[index] ? 1 : 0, 32 - int.LeadingZeroCount(Modes - 1));
            if (isLong[index]) bits.Add(index > 0 && isLong[index - 1] ? 1 : 0, 1).Add(index + 1 < count && isLong[index + 1] ? 1 : 0, 1);
            // The first channel has a floor. The heights at both ends fit the smallest of the four ranges.
            if (Floor == 1) bits.Add(1, 1).Add(Ends?.First ?? random.Next(64), heightBits).Add(Ends?.Last ?? random.Next(64), heightBits);
            else AddAmplitude(bits, random.Next(1, 64));
            var data = new byte[random.Next(1, 250)];
            random.NextBytes(data);
            packets[index] = bits.Add(data).ToArray();
        }
        return packets;

        void AddAmplitude(Bits bits, int amplitude)
        {
            for (var count = 0; count < AmplitudeBits; count += 6) bits.Add(amplitude, 6);
        }
    }

    /// <summary>A file with each header and each packet on a page of its own, and the positions that they have.</summary>
    /// <param name="end">The position of the last page; that of its samples for null.</param>
    public byte[] File(byte[][] packets, long? end = null, int stream = Stream) => Mp3TestFile.Join(Pages(packets, end, stream));

    public List<byte[]> Pages(byte[][] packets, long? end = null, int stream = Stream)
    {
        var headers = Headers();
        List<byte[]> pages = [Page(2, 0, 0, [headers[0]], stream), Page(0, 0, 1, headers[1..], stream)];
        var (position, last) = (0L, 0);
        for (var index = 0; index < packets.Length; index++)
        {
            var length = 1 << ((packets[index][0] & 2) != 0 ? Blocks.Long : Blocks.Short);
            if (last > 0) position += last / 4 + length / 4;
            last = length;
            var isLast = index == packets.Length - 1;
            pages.Add(Page(isLast ? 4 : 0, isLast ? end ?? position : position, 2 + index, [packets[index]], stream));
        }
        return pages;
    }

    /// <summary>A page.</summary>
    /// <param name="flags">1: it goes on with a packet; 2: the first one; 4: the last one.</param>
    /// <param name="packets">What lies on it, which ends there.</param>
    /// <param name="isOpen">Whether the last packet, of a multiple of 255 bytes, goes on.</param>
    public static byte[] Page(int flags, long position, int number, byte[][] packets, int stream = Stream, bool isOpen = false, byte version = 0)
    {
        var laces = packets.SelectMany((packet, index) => Enumerable.Repeat((byte)255, packet.Length / 255).Concat(isOpen && index == packets.Length - 1 ? [] : [(byte)(packet.Length % 255)])).ToArray();
        byte[] page = [.. "OggS"u8, version, (byte)flags, .. new byte[20], (byte)laces.Length, .. laces, .. packets.SelectMany(static packet => packet)];
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(6), position);
        BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(14), stream);
        BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(18), number);
        BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(22), Checksum(page));
        return page;
    }

    private static uint Checksum(byte[] page)
    {
        var sum = 0u;
        foreach (var value in page)
        {
            sum ^= (uint)value << 24;
            for (var bit = 0; bit < 8; bit++) sum = (sum >> 31) != 0 ? sum << 1 ^ 0x04C11DB7 : sum << 1;
        }
        return sum;
    }

    /// <summary>Code lengths that use every code, by cutting codes in two at random; some are longer than the decoder's table.</summary>
    private static int[] Codes(Random random, int count, bool hasUnused)
    {
        var lengths = new List<int> { 0 };
        while (lengths.Count < count)
        {
            var index = count > 30 && lengths.Count < 16 ? lengths.Count - 1 : random.Next(lengths.Count);
            lengths.Add(++lengths[index]);
        }
        return [.. lengths.OrderBy(_ => random.Next()), .. hasUnused ? [0, 0] : Array.Empty<int>()];
    }

    private static int[] Numbers(Random random, int count) => [.. Enumerable.Range(0, count).Select(_ => random.Next(16))];
}
