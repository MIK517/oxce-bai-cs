using System.Buffers.Binary;

namespace Oxce.Formats.Audio;

/// <summary>A packet of a logical stream of an OGG file.</summary>
/// <param name="Data">Its bytes, with some of value 0 behind them for <see cref="VorbisBits"/>.</param>
/// <param name="PageGranule">The position that the page tells on which the packet ends, or -1. It is the one behind the last packet that ends there.</param>
/// <param name="EndsPage">Whether no other packet ends on that page.</param>
/// <param name="IsOnLastPage">Whether that page says to be the stream's last one.</param>
internal readonly record struct OggPacket(byte[] Data, int Length, long PageGranule, bool EndsPage, bool IsOnLastPage);

/// <summary>
/// The pages of an OGG file and the packets of its Vorbis streams, one stream after the other (RFC 3533). A page counts only with the right checksum; what lies between the pages is passed over, up to a limit. Pages of other streams, such as pictures, are passed over too.
/// </summary>
internal sealed class OggPackets(Stream file)
{
    /// <summary>What may lie before a page that is none: a damaged page of the largest size, and half of one more.</summary>
    public const int MaximumJunkBytes = 96 * 1024;

    /// <summary>The largest packet, such as comments with a picture. The bytes are held as they are read, so that no packet takes more than the file has.</summary>
    public const int MaximumPacketBytes = 16 * 1024 * 1024;

    /// <summary>What a damaged file may cost: the bytes whose checksum was wrong, less <see cref="DamagePaidByPage"/> times those of the undamaged pages between them. Otherwise bytes that look like the starts of large pages would be summed up some thousand times.</summary>
    public const int MaximumDamagedBytes = 1024 * 1024;

    /// <summary>The undamaged pages that may follow each other without a packet of the stream. In an archive a small entry could otherwise be gigabytes of them.</summary>
    public const int MaximumIdleBytes = 64 * 1024 * 1024;

    private const int DamagePaidByPage = 16;
    private const long MaximumPosition = 1L << 60;
    private const int HeaderBytes = 27;
    private const int LongestPage = HeaderBytes + 255 + 255 * 255;

    private static readonly uint[] ChecksumTable = CreateChecksumTable();

    private readonly byte[] _window = new byte[LongestPage + 8 * 1024];
    private int _windowStart;
    private int _windowEnd;
    private long _damaged;
    private long _idle;

    // The page that is being read. It stays in the window until the next one is looked for.
    private int _pageLength;
    private bool _isPageOpen;
    private PageFlags _flags;
    private long _granule;
    private int _stream;
    private uint _sequence;
    private int _segment;
    private int _segmentEnd;
    private int _body;

    // The stream whose packets are given.
    private int _selected;
    private uint _expected;
    private bool _hasBegun;
    private bool _isAtNextStream;
    private bool _skipsPacket;
    private byte[] _packet = [];
    private int _packetLength;

    [Flags]
    private enum PageFlags : byte
    {
        Continued = 1,
        First = 2,
        Last = 4,
    }

    /// <summary>Goes to the next Vorbis stream of the file, over what is left of the one before.</summary>
    public bool NextStream()
    {
        while (_isAtNextStream || ReadPage())
        {
            _isAtNextStream = false;
            if ((_flags & PageFlags.First) == 0 || !_window.AsSpan(_body, _windowStart + _pageLength - _body).StartsWith("\u0001vorbis"u8)) continue;
            (_selected, _expected, _hasBegun, _isPageOpen) = (_stream, _sequence, false, true);
            (_packet, _packetLength) = ([], 0);
            Continue();
            return true;
        }
        return false;
    }

    /// <summary>The next packet of the stream; null at its end, or where the file is cut.</summary>
    public OggPacket? Next()
    {
        // At the first page of the next stream it stays there, however often it is asked.
        while (_isPageOpen || (!_isAtNextStream && NextPage()))
        {
            while (_segment < _segmentEnd)
            {
                // Segments of 255 bytes go on in the next one, which may lie on the next page.
                var (start, last) = (_body, 255);
                while (last == 255 && _segment < _segmentEnd) _body += last = _window[_segment++];
                var ends = last < 255;
                if (_skipsPacket)
                {
                    _skipsPacket = !ends;
                    continue;
                }
                Hold(_window.AsSpan(start, _body - start));
                if (!ends) break;
                var packet = new OggPacket(_packet, _packetLength, _granule, !HasPacketEnd(), (_flags & PageFlags.Last) != 0);
                (_packet, _packetLength) = ([], 0);
                _idle = 0;
                return packet;
            }
            _isPageOpen = false;
        }
        return null;
    }

    private bool HasPacketEnd() => _window.AsSpan(_segment, _segmentEnd - _segment).ContainsAnyExcept((byte)255);

    private void Hold(ReadOnlySpan<byte> part)
    {
        var length = _packetLength + part.Length;
        if (length > MaximumPacketBytes) throw new InvalidDataException($"The OGG file has a packet of more than {MaximumPacketBytes} bytes.");
        // At least twice as long as before, so that a long packet is not copied at each page.
        if (_packet.Length < length + VorbisBits.PaddingBytes) Array.Resize(ref _packet, Math.Max(length + VorbisBits.PaddingBytes, _packetLength * 2));
        part.CopyTo(_packet.AsSpan(_packetLength));
        _packetLength = length;
    }

    /// <summary>The next page of the stream.</summary>
    private bool NextPage()
    {
        while (ReadPage())
        {
            var isFirst = (_flags & PageFlags.First) != 0;
            // The first pages of all streams that lie side by side come before any other page, so a later one begins the next part of a file that was joined.
            if (isFirst && _hasBegun)
            {
                _isAtNextStream = true;
                return false;
            }
            _hasBegun |= !isFirst;
            if (_stream != _selected || isFirst) continue;
            Continue();
            return _isPageOpen = true;
        }
        return false;
    }

    /// <summary>Begins the page. A packet is lost whose parts are not on pages that follow each other.</summary>
    private void Continue()
    {
        var isContinued = (_flags & PageFlags.Continued) != 0;
        if (_sequence != _expected || (_packetLength > 0 && !isContinued)) (_packet, _packetLength) = ([], 0);
        _expected = _sequence + 1;
        _skipsPacket = isContinued && _packetLength == 0;
    }

    /// <summary>Goes to the next page of any stream, and has the whole of it in the window.</summary>
    private bool ReadPage()
    {
        _windowStart += _pageLength;
        _pageLength = 0;
        for (var junk = 0; ;)
        {
            if (!Fill(HeaderBytes)) return false;
            if (_window.AsSpan(_windowStart).StartsWith("OggS"u8) && IsPage()) return true;
            var next = _window.AsSpan(_windowStart + 1, _windowEnd - _windowStart - 1).IndexOf((byte)'O');
            var passed = next < 0 ? _windowEnd - _windowStart : next + 1;
            _windowStart += passed;
            junk += passed;
            if (junk > MaximumJunkBytes) throw new InvalidDataException($"The OGG file has more than {MaximumJunkBytes} bytes without an undamaged page.");
        }
    }

    private bool IsPage()
    {
        var segments = _window[_windowStart + 26];
        // The version is 0.
        if (_window[_windowStart + 4] != 0 || !Fill(HeaderBytes + segments)) return false;
        var length = HeaderBytes + segments;
        foreach (var bytes in _window.AsSpan(_windowStart + HeaderBytes, segments)) length += bytes;
        if (!Fill(length)) return false;
        var page = _window.AsSpan(_windowStart, length);
        if (Checksum(page) != BinaryPrimitives.ReadUInt32LittleEndian(page[22..]))
        {
            _damaged += length;
            if (_damaged > MaximumDamagedBytes) throw new InvalidDataException($"The OGG file has damaged pages of more than {MaximumDamagedBytes} bytes.");
            return false;
        }
        _damaged = Math.Max(0, _damaged - (long)DamagePaidByPage * length);
        _idle += length;
        if (_idle > MaximumIdleBytes) throw new InvalidDataException($"The OGG file has more than {MaximumIdleBytes} bytes of pages without a packet of its sound.");
        _pageLength = length;
        _flags = (PageFlags)page[5];
        // Bounded, so that whoever counts with it has room.
        _granule = Math.Clamp(BinaryPrimitives.ReadInt64LittleEndian(page[6..]), -MaximumPosition, MaximumPosition);
        _stream = BinaryPrimitives.ReadInt32LittleEndian(page[14..]);
        _sequence = BinaryPrimitives.ReadUInt32LittleEndian(page[18..]);
        _segment = _windowStart + HeaderBytes;
        _segmentEnd = _body = _segment + segments;
        return true;
    }

    /// <summary>Whether that many bytes are in the window, read now if they are not.</summary>
    private bool Fill(int bytes)
    {
        if (_windowEnd - _windowStart >= bytes) return true;
        if (_window.Length - _windowStart < bytes)
        {
            _window.AsSpan(_windowStart, _windowEnd - _windowStart).CopyTo(_window);
            (_windowStart, _windowEnd) = (0, _windowEnd - _windowStart);
        }
        _windowEnd += file.ReadAtLeast(_window.AsSpan(_windowEnd), bytes - (_windowEnd - _windowStart), throwOnEndOfStream: false);
        return _windowEnd - _windowStart >= bytes;
    }

    /// <summary>The checksum of a page, whose own four bytes count as 0.</summary>
    internal static uint Checksum(ReadOnlySpan<byte> page)
    {
        var sum = 0u;
        for (var index = 0; index < page.Length; index++) sum = sum << 8 ^ ChecksumTable[(sum >> 24) ^ (index is >= 22 and < 26 ? 0u : page[index])];
        return sum;
    }

    private static uint[] CreateChecksumTable()
    {
        var table = new uint[256];
        for (var value = 0u; value < 256; value++)
        {
            var sum = value << 24;
            for (var bit = 0; bit < 8; bit++) sum = sum << 1 ^ ((sum >> 31) * 0x04C11DB7);
            table[value] = sum;
        }
        return table;
    }
}
