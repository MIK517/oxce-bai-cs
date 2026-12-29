using System.Buffers.Binary;
using System.Numerics;

namespace Oxce.Formats.Audio;

/// <summary>The bits of a Vorbis packet, the lowest of each byte first. Behind the packet's end all are 0 and <see cref="IsPastEnd"/> tells it, so whoever reads in a loop has to look at that.</summary>
internal sealed class VorbisBits(byte[] data, int length)
{
    /// <summary>The bytes that lie behind a packet, so that eight can be read at once.</summary>
    public const int PaddingBytes = 8;

    private readonly long _end = length * 8L;
    private long _position;

    public bool IsPastEnd { get; private set; }

    public long Remaining => _end - _position;

    /// <summary>The next 57 bits or more.</summary>
    public ulong Peek() => BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan((int)(_position >> 3))) >> (int)(_position & 7);

    public bool Skip(int count)
    {
        if (count <= Remaining)
        {
            _position += count;
            return true;
        }
        End();
        return false;
    }

    /// <summary>Goes behind the packet's end, for what ends it early.</summary>
    public void End() => (_position, IsPastEnd) = (_end, true);

    /// <summary>A number of up to 32 bits, or 0 if the packet ends before.</summary>
    public uint ReadUnsigned(int count)
    {
        var value = (uint)(Peek() & ((1UL << count) - 1));
        return Skip(count) ? value : 0;
    }

    /// <summary>A number of up to 31 bits, or 0 if the packet ends before.</summary>
    public int Read(int count) => (int)ReadUnsigned(count);

    public bool ReadFlag() => ReadUnsigned(1) != 0;

    /// <summary>The bits that a number needs; none for 0.</summary>
    public static int Width(int value) => 32 - BitOperations.LeadingZeroCount((uint)value);
}

/// <summary>What the codebooks of a file may take together, those of all its streams, less what the sound between them has paid for. An encoder's have some ten thousand entries.</summary>
internal sealed class VorbisCodebookBudget
{
    public const int MaximumEntries = 1 << 20;
    public const int MaximumNumbers = 1 << 22;

    private const int EntriesPaidByFrame = 1;
    private const int NumbersPaidByFrame = 4;

    private int _entries;
    private int _numbers;

    /// <summary>Lets sound pay for the codebooks of the streams so far, so that a file of many streams is not refused where each is heard for a quarter of a second or more.</summary>
    public void Pay(int frames)
    {
        _entries = Math.Max(0, _entries - EntriesPaidByFrame * frames);
        _numbers = Math.Max(0, _numbers - NumbersPaidByFrame * frames);
    }

    public void Take(int entries) => _entries = Take(_entries, entries, MaximumEntries, "entries");

    public void TakeNumbers(long numbers) => _numbers = Take(_numbers, numbers, MaximumNumbers, "numbers");

    private static int Take(int taken, long more, int limit, string name) =>
        taken + more <= limit ? (int)(taken + more) : throw new InvalidDataException($"The Vorbis codebooks have more than {limit} {name}.");
}

/// <summary>A codebook (Vorbis I, section 3): Huffman codes for its entries, and perhaps a vector of numbers for each entry.</summary>
internal sealed class VorbisCodebook
{
    private const int LongestCode = 32;
    private const int LongestTableBits = 10;

    // By the next bits: an entry with its code's length in the lowest six bits, or the complement of the node where longer codes go on, or 0 where the book has no code.
    private readonly int[] _table;
    // Two for each node, by the next bit: the complement of an entry, or a node.
    private readonly int[] _nodes;
    private readonly int _tableBits;
    private readonly float[] _numbers;

    public int Entries { get; }

    public int Dimensions { get; }

    /// <summary>Whether its entries stand for vectors. One without may only give numbers of entries.</summary>
    public bool HasVectors => _numbers.Length > 0;

    /// <exception cref="InvalidDataException">The codebook is damaged or larger than the limits.</exception>
    public VorbisCodebook(VorbisBits bits, VorbisCodebookBudget budget)
    {
        if (bits.Read(24) != 0x564342) throw new InvalidDataException("A Vorbis codebook does not begin as one.");
        Dimensions = bits.Read(16);
        var entries = Entries = bits.Read(24);
        // Without dimensions a loop over an entry's numbers would never move on.
        if (Dimensions == 0 || entries == 0) throw new InvalidDataException("A Vorbis codebook has no entries or no dimensions.");
        budget.Take(entries);
        var lengths = ReadLengths(bits, entries);
        (_table, _nodes, _tableBits) = CreateCodes(lengths);
        _numbers = ReadNumbers(bits, entries, budget);
        if (bits.IsPastEnd) throw new InvalidDataException("A Vorbis codebook is cut.");
    }

    /// <summary>The entry of the next code, or -1 at the packet's end.</summary>
    public int Decode(VorbisBits bits)
    {
        var next = bits.Peek();
        var found = _table[next & ((1u << _tableBits) - 1)];
        if (found > 0) return bits.Skip(found & 63) ? found >> 6 : -1;
        if (found == 0)
        {
            bits.End();
            return -1;
        }
        var length = _tableBits;
        next >>= _tableBits;
        for (var node = ~found; ; node = found)
        {
            found = _nodes[2 * node + (int)(next & 1)];
            next >>= 1;
            length++;
            if (found < 0) return bits.Skip(length) ? ~found : -1;
        }
    }

    public ReadOnlySpan<float> Vector(int entry) => _numbers.AsSpan(entry * Dimensions, Dimensions);

    /// <summary>The length of each entry's code; 0 for one that is not used.</summary>
    private static byte[] ReadLengths(VorbisBits bits, int entries)
    {
        var isOrdered = bits.ReadFlag();
        var isSparse = !isOrdered && bits.ReadFlag();
        if (!isOrdered && bits.Remaining < entries * (isSparse ? 1L : 5L)) throw new InvalidDataException("A Vorbis codebook is cut.");
        var lengths = new byte[entries];
        if (!isOrdered)
        {
            for (var entry = 0; entry < entries; entry++)
                if (!isSparse || bits.ReadFlag()) lengths[entry] = (byte)(bits.Read(5) + 1);
            return lengths;
        }
        // How many there are of each length. Each turn is a longer one, so that it ends also where the packet has ended and all numbers are 0.
        var length = bits.Read(5) + 1;
        for (var entry = 0; entry < entries; length++)
        {
            var count = bits.Read(VorbisBits.Width(entries - entry));
            if (length > LongestCode || count > entries - entry) throw new InvalidDataException("The code lengths of a Vorbis codebook are damaged.");
            lengths.AsSpan(entry, count).Fill((byte)length);
            entry += count;
        }
        return lengths;
    }

    /// <summary>Gives each entry in turn the lowest code of its length that is free, and refuses lengths that leave codes over or need more than there are.</summary>
    private static (int[] Table, int[] Nodes, int TableBits) CreateCodes(byte[] lengths)
    {
        var used = lengths.Length - lengths.AsSpan().Count((byte)0);
        if (used == 0) return ([0], [], 0);
        var longest = lengths.Max();
        // One entry alone needs no code, but has one of a bit, whose value does not matter.
        if (used == 1 && longest == 1)
        {
            var only = Array.IndexOf(lengths, (byte)1) << 6 | 1;
            return ([only, only], [], 1);
        }

        // As the lowest codes are taken first, what is free is at most one branch at each depth, and a deeper one is lower. A branch is told by its code, whose first bit is the highest of 32.
        var branches = new uint[LongestCode + 1];
        var free = 1L;
        var codes = new uint[lengths.Length];
        for (var entry = 0; entry < lengths.Length; entry++)
        {
            int length = lengths[entry];
            if (length == 0) continue;
            var depth = 63 - BitOperations.LeadingZeroCount((ulong)free & ((2UL << length) - 1));
            if (depth < 0) throw new InvalidDataException("A Vorbis codebook has more codes than fit.");
            free &= ~(1L << depth);
            codes[entry] = branches[depth];
            // Its first code is the entry's; at each bit below the branch the other half is free.
            for (var below = depth + 1; below <= length; below++)
            {
                branches[below] = codes[entry] | 1u << (LongestCode - below);
                free |= 1L << below;
            }
        }
        if (free != 0) throw new InvalidDataException("A Vorbis codebook does not use all of its codes.");

        // All codes are used, so there is one node less than there are entries.
        var tableBits = Math.Min((int)longest, LongestTableBits);
        var table = new int[1 << tableBits];
        var nodes = new int[2 * used];
        var nodeCount = 0;
        for (var entry = 0; entry < lengths.Length; entry++)
        {
            int length = lengths[entry];
            if (length == 0) continue;
            // The first bit of the code is the lowest one of the packet.
            var code = ReverseBits(codes[entry]);
            if (length <= tableBits)
            {
                for (var slot = code; slot < table.Length; slot += 1u << length) table[slot] = entry << 6 | length;
                continue;
            }
            ref var branch = ref table[code & ((1u << tableBits) - 1)];
            if (branch == 0) branch = ~nodeCount++;
            var node = ~branch;
            for (var bit = tableBits; bit < length - 1; bit++)
            {
                ref var child = ref nodes[2 * node + (int)(code >> bit & 1)];
                // The first node is never a child, so 0 is none.
                if (child == 0) child = nodeCount++;
                node = child;
            }
            nodes[2 * node + (int)(code >> (length - 1) & 1)] = ~entry;
        }
        return (table, nodes, tableBits);
    }

    private static uint ReverseBits(uint value)
    {
        var reversed = 0u;
        for (var bit = 0; bit < 32; bit++) reversed |= (value >> bit & 1) << (31 - bit);
        return reversed;
    }

    /// <summary>The vectors of all entries, one behind the other; none for a book without them.</summary>
    private float[] ReadNumbers(VorbisBits bits, int entries, VorbisCodebookBudget budget)
    {
        var kind = bits.Read(4);
        if (kind == 0) return [];
        if (kind > 2) throw new InvalidDataException($"A Vorbis codebook has vectors of the unknown kind {kind}.");
        budget.TakeNumbers((long)entries * Dimensions);
        var minimum = ReadFloat(bits);
        var step = ReadFloat(bits);
        var width = bits.Read(4) + 1;
        var isSequence = bits.ReadFlag();
        // Of the first kind the entries are all combinations of a few values, of the second each has its own.
        var values = kind == 1 ? CountValues(entries, Dimensions) : entries * Dimensions;
        if (bits.Remaining < (long)values * width) throw new InvalidDataException("A Vorbis codebook is cut.");
        var multiplicands = new int[values];
        foreach (ref var multiplicand in multiplicands.AsSpan()) multiplicand = bits.Read(width);

        var numbers = new float[entries * Dimensions];
        for (var entry = 0; entry < entries; entry++)
        {
            var (last, rest) = (0f, entry);
            for (var dimension = 0; dimension < Dimensions; dimension++)
            {
                var index = kind == 1 ? rest % values : entry * Dimensions + dimension;
                rest /= values;
                var number = multiplicands[index] * step + minimum + last;
                if (isSequence) last = number;
                numbers[entry * Dimensions + dimension] = number;
            }
        }
        return numbers;
    }

    /// <summary>The largest number of values whose combinations are no more than the entries.</summary>
    private static int CountValues(int entries, int dimensions)
    {
        for (var values = 1; ; values++)
        {
            var combinations = 1L;
            for (var dimension = 0; dimension < dimensions && combinations <= entries; dimension++) combinations *= values + 1;
            if (combinations > entries) return values;
        }
    }

    /// <summary>A number with 21 bits, an exponent of 10 and a sign.</summary>
    private static float ReadFloat(VorbisBits bits)
    {
        var value = bits.ReadUnsigned(32);
        var number = Math.ScaleB((double)(value & 0x1FFFFF), (int)(value >> 21 & 0x3FF) - 788);
        return (float)((value & 0x80000000) != 0 ? -number : number);
    }
}
