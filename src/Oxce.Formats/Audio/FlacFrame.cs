using System.Buffers.Binary;

namespace Oxce.Formats.Audio;

/// <summary>The stream's information, the first block of a FLAC file (RFC 9639, section 8.2).</summary>
/// <param name="TotalFrames">The sample frames of the file, or 0 where they are not known.</param>
internal readonly record struct FlacFormat(int SampleRate, int Channels, int BitsPerSample, long TotalFrames)
{
    public const int Size = 34;

    public static FlacFormat Read(ReadOnlySpan<byte> block)
    {
        // Behind the sizes of the blocks and the frames: 20 bits of the rate, 3 of the channels, 5 of the bits, 36 of the length.
        var packed = BinaryPrimitives.ReadUInt64BigEndian(block[10..]);
        var format = new FlacFormat((int)(packed >> 44), (int)(packed >> 41 & 7) + 1, (int)(packed >> 36 & 31) + 1, (long)(packed & 0xF_FFFF_FFFF));
        return format is { SampleRate: > 0 and <= PcmAudioSource.MaximumSampleRate, BitsPerSample: >= 4 }
            ? format
            : throw new InvalidDataException($"The FLAC format is outside supported bounds: {format.SampleRate} Hz, {format.BitsPerSample} bits.");
    }
}

/// <summary>The header of a frame (section 9.1).</summary>
/// <param name="Assignment">How the channels are stored: 8 to 10 for two of which one or both are made from their difference.</param>
internal readonly record struct FlacFrameHeader(int SampleRate, int Channels, int BitsPerSample, int BlockSize, int Assignment, int Length)
{
    /// <summary>The largest header: with a number of seven bytes, and two for each of the size and the rate.</summary>
    public const int MaximumLength = 16;

    public static bool TryRead(ReadOnlySpan<byte> data, FlacFormat format, out FlacFrameHeader header)
    {
        header = default;
        // 14 bits of the mark, one that is 0 and the kind of the number; the last bit of the fourth byte is 0 too.
        if (data.Length < 6 || data[0] != 0xFF || data[1] >> 1 != 0x7C || (data[3] & 1) != 0) return false;
        var (sizeCode, rateCode, assignment, bitsCode) = (data[2] >> 4, data[2] & 15, data[3] >> 4, data[3] >> 1 & 7);
        // The number of the frame or of its first sample, stored as UTF-8 does. It is not needed.
        var more = System.Numerics.BitOperations.LeadingZeroCount((uint)(byte)~data[4]) - 24;
        if (more is 1 or 8) return false;
        var length = 4 + Math.Max(more, 1);
        // No frame is so short that the bytes looked at here are not there.
        if (data.Length < length + 5) return false;
        for (var index = 5; index < length; index++) if (data[index] >> 6 != 2) return false;

        var size = sizeCode switch
        {
            0 => 0,
            1 => 192,
            <= 5 => 144 << sizeCode,
            6 => data[length++] + 1,
            7 => (data[length++] << 8 | data[length++]) + 1,
            _ => 1 << sizeCode,
        };
        var rate = rateCode switch
        {
            0 => format.SampleRate,
            1 => 88_200,
            2 => 176_400,
            3 => 192_000,
            4 => 8_000,
            5 => 16_000,
            6 => 22_050,
            7 => 24_000,
            8 => 32_000,
            9 => 44_100,
            10 => 48_000,
            11 => 96_000,
            12 => data[length++] * 1_000,
            13 => data[length++] << 8 | data[length++],
            14 => (data[length++] << 8 | data[length++]) * 10,
            _ => 0,
        };
        var bits = bitsCode switch { 0 => format.BitsPerSample, 1 => 8, 2 => 12, 4 => 16, 5 => 20, 6 => 24, 7 => 32, _ => 0 };
        if (size is 0 or > ushort.MaxValue || rate == 0 || bits == 0 || assignment > 10 || FlacBits.HeaderChecksum(data[..++length]) != 0) return false;
        header = new(rate, assignment < 8 ? assignment + 1 : 2, bits, size, assignment, length);
        return true;
    }
}

/// <summary>The samples of a frame (sections 9.2 and 10).</summary>
internal sealed class FlacFrameDecoder
{
    private readonly long[][] _channels = new long[PcmAudioSource.MaximumChannels][];

    /// <summary>Reads the subframes, up to the checksum of the frame.</summary>
    /// <returns>Whether they are such as the format has them.</returns>
    public bool Read(FlacBits bits, FlacFrameHeader header)
    {
        for (var channel = 0; channel < header.Channels; channel++)
        {
            ref var samples = ref _channels[channel];
            if (samples is null || samples.Length < header.BlockSize) samples = new long[header.BlockSize];
            // The difference of two channels has a bit more.
            var isDifference = channel == (header.Assignment == 9 ? 0 : 1) && header.Assignment >= 8;
            if (!ReadSubframe(bits, header.BitsPerSample + (isDifference ? 1 : 0), samples.AsSpan(0, header.BlockSize)) || bits.IsPastEnd) return false;
        }
        return bits.Align();
    }

    /// <summary>The samples of the last frame, interleaved, with 16 bits.</summary>
    public void Convert(FlacFrameHeader header, Span<short> target)
    {
        if (header.Assignment >= 8) Restore(header.Assignment, _channels[0].AsSpan(0, header.BlockSize), _channels[1]);
        var (up, down) = (Math.Max(16 - header.BitsPerSample, 0), Math.Max(header.BitsPerSample - 16, 0));
        for (var channel = 0; channel < header.Channels; channel++)
        {
            var place = channel;
            foreach (var sample in _channels[channel].AsSpan(0, header.BlockSize))
            {
                target[place] = (short)(sample << up >> down);
                place += header.Channels;
            }
        }
    }

    /// <summary>Makes the left and the right channel of what is stored.</summary>
    private static void Restore(int assignment, Span<long> first, Span<long> second)
    {
        for (var index = 0; index < first.Length; index++)
        {
            var (one, two) = (first[index], second[index]);
            (first[index], second[index]) = assignment switch
            {
                8 => (one, one - two),
                9 => (one + two, two),
                // The middle has lost its lowest bit, which is that of the difference.
                _ => ((one << 1 | two & 1) + two >> 1, (one << 1 | two & 1) - two >> 1),
            };
        }
    }

    private static bool ReadSubframe(FlacBits bits, int width, Span<long> samples)
    {
        if (bits.Read(1) != 0) return false;
        var kind = (int)bits.Read(6);
        // Low bits that are 0 in all samples are left out.
        var unused = bits.Read(1) != 0 ? bits.ReadUnary() + 1 : 0;
        if (unused >= width) return false;
        width -= (int)unused;
        switch (kind)
        {
            case 0:
                samples.Fill(bits.ReadSigned(width));
                break;
            case 1:
                foreach (ref var sample in samples) sample = bits.ReadSigned(width);
                break;
            case >= 8 and <= 12:
                if (!ReadStart(bits, width, kind - 8, samples) || !ReadResidual(bits, kind - 8, samples)) return false;
                PredictFixed(kind - 8, samples);
                break;
            case >= 32:
                if (!ReadPredicted(bits, width, kind - 31, samples)) return false;
                break;
            default:
                return false;
        }
        if (unused > 0) foreach (ref var sample in samples) sample <<= (int)unused;
        return true;
    }

    /// <summary>The first samples, which are stored as they are.</summary>
    private static bool ReadStart(FlacBits bits, int width, int order, Span<long> samples)
    {
        if (order > samples.Length) return false;
        foreach (ref var sample in samples[..order]) sample = bits.ReadSigned(width);
        return true;
    }

    private static bool ReadPredicted(FlacBits bits, int width, int order, Span<long> samples)
    {
        if (!ReadStart(bits, width, order, samples)) return false;
        var precision = (int)bits.Read(4) + 1;
        var shift = (int)bits.ReadSigned(5);
        if (precision == 16 || shift < 0) return false;
        // The first one is for the sample just before; they are turned round, so that they lie as the samples do.
        Span<long> coefficients = stackalloc long[order];
        for (var index = order - 1; index >= 0; index--) coefficients[index] = bits.ReadSigned(precision);
        if (!ReadResidual(bits, order, samples)) return false;
        for (var index = order; index < samples.Length; index++)
        {
            var before = samples.Slice(index - order, order);
            var sum = 0L;
            for (var place = 0; place < coefficients.Length; place++) sum += coefficients[place] * before[place];
            samples[index] += sum >> shift;
        }
        return true;
    }

    private static void PredictFixed(int order, Span<long> samples)
    {
        for (var index = order; index < samples.Length; index++)
        {
            samples[index] += order switch
            {
                0 => 0,
                1 => samples[index - 1],
                2 => 2 * samples[index - 1] - samples[index - 2],
                3 => 3 * (samples[index - 1] - samples[index - 2]) + samples[index - 3],
                _ => 4 * (samples[index - 1] + samples[index - 3]) - 6 * samples[index - 2] - samples[index - 4],
            };
        }
    }

    /// <summary>What the prediction has missed, for the samples behind the first ones (section 9.2.7).</summary>
    private static bool ReadResidual(FlacBits bits, int order, Span<long> samples)
    {
        var kind = bits.Read(2);
        if (kind > 1) return false;
        var parameterBits = 4 + (int)kind;
        var partitions = 1 << (int)bits.Read(4);
        var length = samples.Length / partitions;
        if (length * partitions != samples.Length || length < order) return false;
        for (var partition = 0; partition < partitions; partition++)
        {
            var part = samples.Slice(partition * length, length)[(partition == 0 ? order : 0)..];
            var parameter = (int)bits.Read(parameterBits);
            if (parameter == (1 << parameterBits) - 1)
            {
                // Numbers of a fixed width.
                var width = (int)bits.Read(5);
                foreach (ref var sample in part) sample = bits.ReadSigned(width);
            }
            else
            {
                foreach (ref var sample in part)
                {
                    var folded = bits.ReadUnary() << parameter | bits.Read(parameter);
                    // The lowest bit is the sign.
                    sample = folded >> 1 ^ -(folded & 1);
                }
            }
            if (bits.IsPastEnd) return false;
        }
        return true;
    }
}
