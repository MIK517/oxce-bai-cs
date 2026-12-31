using System.Buffers.Binary;
using System.Numerics;

namespace Oxce.Formats.Audio;

/// <summary>
/// The bits of a FLAC file, the highest of each byte first, with the checksum of the frame that is being read. Behind the file's end all bits are 0 and <see cref="IsPastEnd"/> tells of it.
/// </summary>
internal sealed class FlacBits(Stream file)
{
    /// <summary>What may lie between two undamaged frames, and so also the largest frame: the length of one has 24 bits in the stream's information.</summary>
    public const int MaximumBytesWithoutFrame = 16 * 1024 * 1024;

    private const int WindowBytes = 16 * 1024;

    private static readonly byte[] HeaderChecksums = CreateHeaderChecksums();
    private static readonly ushort[] FrameChecksums = CreateFrameChecksums();

    private readonly byte[] _window = new byte[WindowBytes];
    // The next byte for the held bits, and the end of the window.
    private int _next;
    private int _end;
    // The held bits begin at the highest one; those behind them are 0.
    private ulong _held;
    private int _heldBits;
    // The bytes of the window up to here are in the checksum, and in the number of bytes since the last frame.
    private int _summed;
    private ushort _sum;
    private int _passed;

    public bool IsPastEnd { get; private set; }

    /// <summary>A number of up to 32 bits.</summary>
    public uint Read(int bits)
    {
        if (bits == 0) return 0;
        if (_heldBits < bits && !Hold(bits)) return 0;
        var value = (uint)(_held >> (64 - bits));
        _held <<= bits;
        _heldBits -= bits;
        return value;
    }

    /// <summary>A number of up to 33 bits, the highest of which is its sign.</summary>
    public long ReadSigned(int bits)
    {
        if (bits == 0) return 0;
        var value = bits > 32 ? (long)Read(bits - 32) << 32 | Read(32) : Read(bits);
        return value << (64 - bits) >> (64 - bits);
    }

    /// <summary>The number of bits of value 0 before the next one of value 1, which is passed over too.</summary>
    public long ReadUnary()
    {
        for (var count = 0L; ;)
        {
            if (_heldBits == 0 && !Hold(1)) return 0;
            var zeros = BitOperations.LeadingZeroCount(_held);
            if (zeros < _heldBits)
            {
                // In two steps, since a shift by 64 does nothing.
                _held = _held << zeros << 1;
                _heldBits -= zeros + 1;
                return count + zeros;
            }
            count += _heldBits;
            (_held, _heldBits) = (0, 0);
        }
    }

    /// <summary>Goes on to the next whole byte.</summary>
    /// <returns>Whether the bits that were passed over are 0.</returns>
    public bool Align() => Read(_heldBits & 7) == 0;

    /// <summary>The next bytes, which stay; fewer at the file's end. What is left of a byte that was begun is passed over.</summary>
    public ReadOnlySpan<byte> Peek(int bytes)
    {
        Release();
        if (_end - _next < bytes) Fill(bytes);
        return _window.AsSpan(_next, _end - _next);
    }

    /// <summary>Passes over some of the bytes that <see cref="Peek"/> gave.</summary>
    public void Advance(int bytes) => _next += bytes;

    /// <summary>Begins the checksum of a frame at the next byte.</summary>
    public void BeginChecksum()
    {
        Sum();
        _sum = 0;
    }

    /// <summary>The checksum of all bytes since it was begun. It is 0 behind that of the frame itself. Only between whole bytes.</summary>
    public int Checksum()
    {
        Sum();
        return _sum;
    }

    /// <summary>Tells that an undamaged frame ends here, so that the bytes without one are counted anew.</summary>
    public void EndFrame()
    {
        Sum();
        _passed = 0;
    }

    /// <summary>Passes over bytes that are not looked at, by a seek where the file can. Only between whole bytes.</summary>
    /// <returns>Whether the file has them all.</returns>
    public bool Skip(int bytes)
    {
        // They count for no frame, nor does what tells of them.
        EndFrame();
        while (bytes > 0)
        {
            var held = Math.Min(Peek(1).Length, bytes);
            if (held == 0) return false;
            Advance(held);
            EndFrame();
            bytes -= held;
            // The window is empty, or nothing is left to pass over. A seek goes behind the file's end too.
            if (file.CanSeek) return file.Seek(bytes, SeekOrigin.Current) <= file.Length;
        }
        return true;
    }

    /// <summary>The checksum of a frame's header, which is 0 with that checksum behind it.</summary>
    public static byte HeaderChecksum(ReadOnlySpan<byte> header)
    {
        byte sum = 0;
        foreach (var value in header) sum = HeaderChecksums[sum ^ value];
        return sum;
    }

    private bool Hold(int bits)
    {
        while (_heldBits < bits)
        {
            if (_end - _next >= sizeof(ulong))
            {
                var bytes = (64 - _heldBits) / 8;
                var more = BinaryPrimitives.ReadUInt64BigEndian(_window.AsSpan(_next)) >> _heldBits;
                _heldBits += bytes * 8;
                _held |= more & ulong.MaxValue << (64 - _heldBits);
                _next += bytes;
            }
            else if (_next < _end || Fill(1))
            {
                _held |= (ulong)_window[_next++] << (56 - _heldBits);
                _heldBits += 8;
            }
            else
            {
                IsPastEnd = true;
                (_held, _heldBits) = (0, 0);
                return false;
            }
        }
        return true;
    }

    private void Release()
    {
        _next -= _heldBits / 8;
        (_held, _heldBits) = (0, 0);
    }

    /// <summary>Takes the bytes into the checksum of which bits were read.</summary>
    private void Sum()
    {
        var end = _next - _heldBits / 8;
        var sum = _sum;
        foreach (var value in _window.AsSpan(_summed, end - _summed)) sum = (ushort)(sum << 8 ^ FrameChecksums[sum >> 8 ^ value]);
        _sum = sum;
        _passed += end - _summed;
        _summed = end;
        if (_passed > MaximumBytesWithoutFrame) throw new InvalidDataException($"The FLAC file has more than {MaximumBytesWithoutFrame} bytes without an undamaged frame.");
    }

    /// <summary>Reads on until that many bytes lie behind the held ones, or to the file's end.</summary>
    private bool Fill(int bytes)
    {
        Sum();
        _window.AsSpan(_summed, _end - _summed).CopyTo(_window);
        (_next, _end, _summed) = (_next - _summed, _end - _summed, 0);
        var missing = bytes - (_end - _next);
        if (missing > 0) _end += file.ReadAtLeast(_window.AsSpan(_end), missing, throwOnEndOfStream: false);
        return _end - _next >= bytes;
    }

    private static byte[] CreateHeaderChecksums()
    {
        var table = new byte[256];
        for (var value = 0; value < table.Length; value++)
        {
            var sum = value;
            for (var bit = 0; bit < 8; bit++) sum = sum << 1 ^ (sum >> 7) * 0x107;
            table[value] = (byte)sum;
        }
        return table;
    }

    private static ushort[] CreateFrameChecksums()
    {
        var table = new ushort[256];
        for (var value = 0; value < table.Length; value++)
        {
            var sum = value << 8;
            for (var bit = 0; bit < 8; bit++) sum = sum << 1 ^ (sum >> 15) * 0x18005;
            table[value] = (ushort)sum;
        }
        return table;
    }
}
