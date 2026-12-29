using System.Buffers.Binary;
using NLayer;

namespace Oxce.Formats.Audio;

/// <summary>The four bytes before a frame of MPEG audio, of any version and layer whose length they tell; not the "free" bit rate, whose frames have no length.</summary>
internal readonly record struct Mp3FrameHeader(uint Bits)
{
    // In thousands of bits a second, by the four bits of the header: layer I, II and III of version 1, then layer I and the two others of version 2 and 2.5.
    private static readonly int[][] BitRates =
    [
        [0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448],
        [0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384],
        [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320],
        [0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256],
        [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160],
    ];

    // What stays the same through a track: the sync, the version, the layer and the sample rate. The channels are compared by their number.
    private const uint SameBits = 0xFFFE0C00;

    public const int Size = 4;

    public MpegVersion Version => ((Bits >> 19) & 3) switch { 0 => MpegVersion.Version25, 2 => MpegVersion.Version2, _ => MpegVersion.Version1 };

    public MpegLayer Layer => ((Bits >> 17) & 3) switch { 1 => MpegLayer.LayerIII, 2 => MpegLayer.LayerII, _ => MpegLayer.LayerI };

    public bool HasCrc => (Bits & 0x10000) == 0;

    public int BitRateIndex => (int)(Bits >> 12) & 0xF;

    public int BitRate => BitRates[Version == MpegVersion.Version1 ? Layer switch { MpegLayer.LayerI => 0, MpegLayer.LayerII => 1, _ => 2 } : Layer == MpegLayer.LayerI ? 3 : 4][BitRateIndex] * 1000;

    public int SampleRateIndex => (int)(Bits >> 10) & 3;

    public int SampleRate => (SampleRateIndex switch { 0 => 44_100, 1 => 48_000, _ => 32_000 }) / (Version switch { MpegVersion.Version1 => 1, MpegVersion.Version2 => 2, _ => 4 });

    public MpegChannelMode ChannelMode => (MpegChannelMode)((Bits >> 6) & 3);

    public int ChannelModeExtension => (int)(Bits >> 4) & 3;

    public int Channels => ChannelMode == MpegChannelMode.Mono ? 1 : 2;

    /// <summary>The sample frames of the frame.</summary>
    public int SampleCount => Layer switch
    {
        MpegLayer.LayerI => 384,
        MpegLayer.LayerIII when Version != MpegVersion.Version1 => 576,
        _ => 1_152,
    };

    /// <summary>The bytes of the frame with its header.</summary>
    public int Length
    {
        get
        {
            var padding = (int)(Bits >> 9) & 1;
            return Layer == MpegLayer.LayerI ? (12 * BitRate / SampleRate + padding) * 4 : SampleCount / 8 * BitRate / SampleRate + padding;
        }
    }

    /// <summary>The bytes of a layer III frame between its header and its samples.</summary>
    public int SideInformationLength => (Version == MpegVersion.Version1, Channels) switch { (true, 2) => 32, (false, 1) => 9, _ => 17 };

    public static bool TryRead(ReadOnlySpan<byte> data, out Mp3FrameHeader header)
    {
        header = data.Length < Size ? default : new(BinaryPrimitives.ReadUInt32BigEndian(data));
        return header.Bits >> 21 == 0x7FF && ((header.Bits >> 19) & 3) != 1 && ((header.Bits >> 17) & 3) != 0 && header.BitRateIndex is not (0 or 15) && header.SampleRateIndex != 3 && (header.Bits & 3) != 2;
    }

    /// <summary>Whether the header is one but for its bit rate, which it does not tell.</summary>
    public static bool IsOfFreeBitRate(ReadOnlySpan<byte> data) => data.Length >= Size && (data[2] & 0xF0) == 0 && TryRead([data[0], data[1], (byte)(data[2] | 0x10), data[3]], out _);

    /// <summary>Whether a frame may be of the same track, whose rate and channels do not change.</summary>
    public bool IsLike(Mp3FrameHeader other) => ((Bits ^ other.Bits) & SameBits) == 0 && Channels == other.Channels;
}

/// <summary>A whole frame as NLayer's decoder reads it.</summary>
internal sealed class Mp3Frame : IMpegFrame
{
    private Mp3FrameHeader _header;
    private ReadOnlyMemory<byte> _data;
    private int _position;
    private ulong _bucket;
    private int _bits;

    public int SampleRate => _header.SampleRate;

    public int SampleRateIndex => _header.SampleRateIndex;

    public int FrameLength => _header.Length;

    public int BitRate => _header.BitRate;

    public MpegVersion Version => _header.Version;

    public MpegLayer Layer => _header.Layer;

    public MpegChannelMode ChannelMode => _header.ChannelMode;

    public int ChannelModeExtension => _header.ChannelModeExtension;

    public int SampleCount => _header.SampleCount;

    public int BitRateIndex => _header.BitRateIndex;

    public bool IsCopyrighted => (_header.Bits & 8) != 0;

    public bool HasCrc => _header.HasCrc;

    public bool IsCorrupted => false;

    public void Set(Mp3FrameHeader header, ReadOnlyMemory<byte> data)
    {
        (_header, _data) = (header, data);
        Reset();
    }

    /// <summary>Back to what follows the header and its checksum, which nobody compares.</summary>
    public void Reset() => (_position, _bucket, _bits) = (Mp3FrameHeader.Size + (HasCrc ? 2 : 0), 0, 0);

    public int ReadBits(int bitCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(bitCount, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bitCount, 32);
        for (; _bits < bitCount; _bits += 8)
        {
            if (_position == _data.Length) throw new InvalidDataException("An MPEG audio frame is too short for its samples.");
            _bucket = _bucket << 8 | _data.Span[_position++];
        }
        _bits -= bitCount;
        return (int)(_bucket >> _bits & (1UL << bitCount) - 1);
    }
}
