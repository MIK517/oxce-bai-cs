namespace Oxce.UnitTests.Formats;

/// <summary>FLAC files made by hand from given samples, so that what is decoded has to be those samples again. Each frame may have any kind of subframe, whatever suits its samples.</summary>
internal sealed class FlacTestFile
{
    public int Channels { get; init; } = 2;

    public int Rate { get; init; } = 22_050;

    public int Bits { get; init; } = 16;

    public int BlockSize { get; init; } = 192;

    /// <summary>The length that the stream's information tells; 0 for none.</summary>
    public long Total { get; init; }

    /// <param name="Kind">As it is stored: 0 constant, 1 verbatim, 8 to 12 fixed, from 32 on predicted.</param>
    /// <param name="Unused">The low bits that all samples have as 0.</param>
    /// <param name="Partitions">The power of two of their number.</param>
    /// <param name="IsLong">Whether the parameters have 5 bits and not 4.</param>
    /// <param name="IsPlain">Whether every other partition has numbers of a fixed width.</param>
    /// <param name="Precision">The bits of a coefficient.</param>
    public sealed record Subframe(int Kind, int Unused = 0, int Partitions = 0, bool IsLong = false, bool IsPlain = false, int Precision = 12, int Shift = 9);

    /// <summary>Bits, the highest of each byte first.</summary>
    public sealed class Writer
    {
        private readonly List<byte> _bytes = [];
        private int _count;

        /// <summary>The bits that the last byte has left.</summary>
        public int Left => -_count & 7;

        public Writer Add(long value, int count)
        {
            for (var bit = count - 1; bit >= 0; bit--, _count++)
            {
                if (_count % 8 == 0) _bytes.Add(0);
                _bytes[^1] |= (byte)((value >> bit & 1) << 7 - _count % 8);
            }
            return this;
        }

        public Writer Add(ReadOnlySpan<byte> bytes)
        {
            foreach (var value in bytes) Add(value, 8);
            return this;
        }

        public Writer AddUnary(long zeros)
        {
            for (; zeros > 0; zeros--) Add(0, 1);
            return Add(1, 1);
        }

        public byte[] ToArray() => [.. _bytes];
    }

    public byte[] Information() => new Writer().Add(BlockSize, 16).Add(BlockSize, 16).Add(0, 24).Add(0, 24).Add(Rate, 20).Add(Channels - 1, 3).Add(Bits - 1, 5).Add(Total, 36).Add(new byte[16]).ToArray();

    public static byte[] Block(int kind, byte[] content, bool isLast = false) => [(byte)(kind | (isLast ? 0x80 : 0)), (byte)(content.Length >> 16), (byte)(content.Length >> 8), (byte)content.Length, .. content];

    /// <summary>What lies before the frames.</summary>
    public byte[] Head() => [.. "fLaC"u8, .. Block(0, Information(), isLast: true)];

    /// <summary>Samples of a curve with some noise, each channel by its own, the second one near to the first.</summary>
    public long[][] Samples(int count, int seed, int unused = 0)
    {
        var random = new Random(seed);
        var peak = (1L << Bits - 1) - 1;
        var channels = new long[Channels][];
        for (var channel = 0; channel < Channels; channel++)
        {
            var (step, noise) = (0.01 + 0.3 * random.NextDouble(), random.NextDouble() / 50);
            channels[channel] = [.. Enumerable.Range(0, count).Select(index => (long)(peak * (0.9 * Math.Sin(index * step) + noise * random.NextDouble())) >> unused << unused)];
            if (channel == 1) channels[1] = [.. channels[0].Zip(channels[1], static (first, second) => first - (first >> 4) + (second >> 5)).Select(sample => sample >> unused << unused)];
        }
        return channels;
    }

    /// <param name="assignment">How the channels are stored: 8 to 10 for the left one, the right one or the middle with the difference.</param>
    /// <param name="fields">Changes the fields of the header, which are the codes of the size, the rate and the bits, and the number.</param>
    /// <param name="spare">The bits behind the subframes.</param>
    public byte[] Frame(long[][] samples, Subframe[] subframes, int? assignment = null, (int Size, int Rate, int Bits, long Number)? fields = null, int spare = 0)
    {
        var size = samples[0].Length;
        var (sizeCode, rateCode, bitsCode, number) = fields ?? (7, 0, 0, 0);
        var stored = assignment ?? samples.Length - 1;
        var bits = new Writer().Add(0x7FFC, 15).Add(0, 1).Add(sizeCode, 4).Add(rateCode, 4).Add(stored, 4).Add(bitsCode, 3).Add(0, 1).Add(Number(number));
        if (sizeCode is 6 or 7) bits.Add(size - 1, sizeCode == 6 ? 8 : 16);
        if (rateCode is >= 12 and <= 14) bits.Add(rateCode == 12 ? Rate / 1_000 : rateCode == 13 ? Rate : Rate / 10, rateCode == 12 ? 8 : 16);
        bits.Add(Sum(bits.ToArray(), 8, 0x07), 8);
        if (stored >= 8)
        {
            var difference = samples[0].Zip(samples[1], static (left, right) => left - right).ToArray();
            samples = stored switch
            {
                8 => [samples[0], difference],
                9 => [difference, samples[1]],
                _ => [[.. samples[0].Zip(samples[1], static (left, right) => left + right >> 1)], difference],
            };
        }
        for (var channel = 0; channel < samples.Length; channel++) Add(bits, samples[channel], subframes[channel % subframes.Length], Bits + (stored == 9 && channel == 0 || stored is 8 or 10 && channel == 1 ? 1 : 0));
        return Close(bits.Add(spare, bits.Left).ToArray());
    }

    /// <summary>The bytes of a frame with their checksum.</summary>
    public static byte[] Close(byte[] frame)
    {
        var sum = Sum(frame, 16, 0x8005);
        return [.. frame, (byte)(sum >> 8), (byte)sum];
    }

    /// <summary>The header alone, with its checksum behind it.</summary>
    public static byte[] Header(params byte[] bytes) => [.. bytes, (byte)Sum(bytes, 8, 0x07)];

    /// <summary>A number as UTF-8 stores a character, of up to 36 bits.</summary>
    public static byte[] Number(long value)
    {
        if (value < 0x80) return [(byte)value];
        var more = 1;
        while (value >> 6 * more + 6 - more != 0) more++;
        return [(byte)(0xFF80 >> more | (int)(value >> 6 * more)), .. Enumerable.Range(1, more).Select(index => (byte)(0x80 | value >> 6 * (more - index) & 0x3F))];
    }

    private static void Add(Writer bits, long[] samples, Subframe subframe, int width)
    {
        bits.Add(0, 1).Add(subframe.Kind, 6).Add(subframe.Unused > 0 ? 1 : 0, 1);
        if (subframe.Unused > 0) bits.AddUnary(subframe.Unused - 1);
        width -= subframe.Unused;
        samples = [.. samples.Select(sample => sample >> subframe.Unused)];
        if (subframe.Kind < 8)
        {
            foreach (var sample in subframe.Kind == 0 ? samples[..1] : samples) bits.Add(sample, width);
            return;
        }
        int[][] differences = [[], [1], [2, -1], [3, -3, 1], [4, -6, 4, -1]];
        var isFixed = subframe.Kind < 32;
        var random = new Random(subframe.Kind);
        // The first two foresee a line, the others change it a little.
        int[] coefficients = isFixed ? differences[subframe.Kind - 8]
            : [.. Enumerable.Range(0, subframe.Kind - 31).Select(index => index switch { 0 => 2 << subframe.Shift, 1 => -(1 << subframe.Shift), _ => random.Next(-2, 3) }).Select(value => Math.Clamp(value, -(1 << subframe.Precision - 1), (1 << subframe.Precision - 1) - 1))];
        var order = coefficients.Length;
        foreach (var sample in samples[..order]) bits.Add(sample, width);
        if (!isFixed)
        {
            bits.Add(subframe.Precision - 1, 4).Add(subframe.Shift, 5);
            foreach (var coefficient in coefficients) bits.Add(coefficient, subframe.Precision);
        }
        var residual = samples.Select((sample, index) => index < order ? 0 : sample - (coefficients.Select((value, place) => value * samples[index - 1 - place]).Sum() >> (isFixed ? 0 : subframe.Shift))).ToArray();
        bits.Add(subframe.IsLong ? 1 : 0, 2).Add(subframe.Partitions, 4);
        var (partitions, parameterBits) = (1 << subframe.Partitions, subframe.IsLong ? 5 : 4);
        for (var partition = 0; partition < partitions; partition++)
        {
            var start = Math.Max(order, partition * samples.Length / partitions);
            var part = residual[start..Math.Max(start, (partition + 1) * samples.Length / partitions)];
            var most = part.Select(static value => value < 0 ? ~value : value).DefaultIfEmpty().Max();
            var needed = most == 0 ? 0 : 65 - System.Numerics.BitOperations.LeadingZeroCount((ulong)most);
            if (subframe.IsPlain && partition % 2 == 0)
            {
                // No bits at all for a partition of zeros.
                needed = part.All(static value => value == 0) ? 0 : Math.Max(needed, 1);
                bits.Add(-1, parameterBits).Add(needed, 5);
                foreach (var value in part) bits.Add(value, needed);
                continue;
            }
            var parameter = Math.Clamp(needed - 3, 0, (1 << parameterBits) - 2);
            bits.Add(parameter, parameterBits);
            foreach (var value in part)
            {
                var folded = value << 1 ^ value >> 63;
                bits.AddUnary(folded >> parameter).Add(folded, parameter);
            }
        }
    }

    private static int Sum(ReadOnlySpan<byte> bytes, int width, int polynomial)
    {
        var sum = 0;
        foreach (var value in bytes)
        {
            sum ^= value << width - 8;
            for (var bit = 0; bit < 8; bit++) sum = (sum << 1 ^ (sum >> width - 1) * polynomial) & (1 << width) - 1;
        }
        return sum;
    }
}
