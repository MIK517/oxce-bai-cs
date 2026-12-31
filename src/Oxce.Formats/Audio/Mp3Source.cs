using System.Buffers.Binary;
using NLayer;

namespace Oxce.Formats.Audio;

/// <summary>
/// An MP3 file read in pieces, or one of layer I or II. The frames are found here and each is decoded by NLayer's <see cref="MpegFrameDecoder"/>; its own reader of files is not used, since a damaged one can hold it for ever (ADR 0057, "Packages").
/// As the reference's decoder does, it goes on behind tags and what else lies between the frames, is silent for the time of a damaged frame, and ends before a last frame that is cut. A file without frames, or with more damage than the limits allow, is refused.
/// </summary>
public sealed class Mp3Source : PcmAudioSource
{
    /// <summary>The largest tag, such as one with a picture.</summary>
    public const int MaximumTagBytes = 16 * 1024 * 1024;

    /// <summary>The tags that may lie in a row without a frame, in an archive's small entry too, which could otherwise be gigabytes of them.</summary>
    public const int MaximumTagsBytes = 4 * MaximumTagBytes;

    /// <summary>What may lie in a row without a frame of the track: other bytes, and frames of another rate or number of channels. It holds behind the last tag of a file too.</summary>
    public const int MaximumJunkBytes = 64 * 1024;

    /// <summary>How many frames that cannot be decoded may follow each other, each silent for its time. A file that begins in the middle of a stream has a few, which need data of the frames before them.</summary>
    public const int MaximumLostFrames = 64;

    // The samples by which every decoder of layer III is late; an encoder's own delay does not count them.
    private const int DecoderDelay = 529;

    // NLayer fills tables that all decoders share when they are first used, without a lock.
    private static readonly Lock DecoderGate = new();

    private readonly Func<Stream> _open;
    private MpegFrameDecoder _decoder = new();
    private readonly Mp3Frame _frame = new();
    private readonly Mp3FrameHeader _format;
    // Holds the longest frame (2,881 bytes: layer II of version 2.5 with 160,000 bits a second at 8,000 Hz) and the start of the next one.
    private readonly byte[] _window = new byte[16 * 1024];
    private readonly float[] _decoded = new float[2 * 1_152];
    private Stream _file;
    private int _windowStart;
    private int _windowEnd;
    private int _decodedStart;
    private int _decodedEnd;
    private int _lost;
    private bool _beginsFree;
    // The sample frames decoded so far. Of those that the encoder's notes count, only the ones from the start to the end of the sound are heard; all that follow them are.
    private long _position;
    private long _counted;
    private long _soundStart;
    private long _soundEnd;

    /// <param name="open">Opens the file, once more for each <see cref="Rewind"/> if it cannot seek.</param>
    /// <exception cref="InvalidDataException">The file has no frames.</exception>
    public Mp3Source(Func<Stream> open)
    {
        _open = open ?? throw new ArgumentNullException(nameof(open));
        _file = open();
        try
        {
            _format = Begin();
        }
        catch
        {
            _file.Dispose();
            throw;
        }
    }

    public override int SampleRate => _format.SampleRate;

    public override int Channels => _format.Channels;

    public override int Read(Span<short> destination)
    {
        var written = 0;
        while (written < destination.Length)
        {
            if (_decodedStart == _decodedEnd && !DecodeNext()) break;
            var count = Math.Min(_decodedEnd - _decodedStart, destination.Length - written);
            for (var index = 0; index < count; index++) destination[written + index] = (short)Math.Clamp(MathF.Round(_decoded[_decodedStart + index] * 32_768f), short.MinValue, short.MaxValue);
            _decodedStart += count;
            written += count;
        }
        return written;
    }

    public override void Rewind()
    {
        if (_file.CanSeek)
        {
            _file.Position = 0;
        }
        else
        {
            _file.Dispose();
            _file = _open();
        }
        if (!Begin().IsLike(_format)) throw new InvalidDataException("The MPEG audio file has changed.");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _file.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>From the file's first byte to its first frame of sound.</summary>
    private Mp3FrameHeader Begin()
    {
        (_windowStart, _windowEnd, _decodedStart, _decodedEnd, _lost) = (0, 0, 0, 0, 0);
        (_position, _counted, _soundStart, _soundEnd) = (0, 0, 0, 0);
        // A new one, since its Reset leaves some of what a damaged frame may read.
        _decoder = new();
        if (!FindFrame(null, out var first)) throw NoFrames("The file has no MPEG audio frames");
        if (first.Layer == MpegLayer.LayerIII && ReadInformation(first)) _windowStart += first.Length;
        return first;
    }

    private bool DecodeNext()
    {
        while (FindFrame(_format, out var header))
        {
            _frame.Set(header, _window.AsMemory(_windowStart, header.Length));
            _windowStart += header.Length;
            if (Decode() > 0)
            {
                _lost = 0;
            }
            else
            {
                if (++_lost > MaximumLostFrames) throw new InvalidDataException($"More than {MaximumLostFrames} MPEG audio frames in a row cannot be decoded.");
                _decoded.AsSpan().Clear();
            }
            var (start, end) = (0, header.SampleCount);
            if (_position < _counted)
            {
                start = (int)Math.Clamp(_soundStart - _position, 0, end);
                end = (int)Math.Clamp(_soundEnd - _position, 0, end);
            }
            _position += header.SampleCount;
            if (start >= end) continue;
            (_decodedStart, _decodedEnd) = (start * Channels, end * Channels);
            return true;
        }
        return false;
    }

    /// <summary>The samples of the frame, or 0 for one that is damaged or needs data of a frame that is not there.</summary>
    private int Decode()
    {
        lock (DecoderGate)
        {
            try
            {
                return _decoder.DecodeFrame(_frame, _decoded, 0);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // The decoder does not check what it reads, and leaves its arrays' bounds in more than one way.
                _decoder.Reset();
                return 0;
            }
        }
    }

    /// <summary>Goes to the next frame, over tags and what is none, and has the whole of it in the window.</summary>
    /// <param name="like">The track's frames; null for the first one, which has to be followed by another of its kind or by the end.</param>
    /// <param name="header">The frame's.</param>
    /// <returns>False at the end of the file and at a last frame that is cut.</returns>
    private bool FindFrame(Mp3FrameHeader? like, out Mp3FrameHeader header)
    {
        var tags = 0L;
        for (var junk = 0; ; _windowStart++)
        {
            while (SkipTag() is > 0 and var bytes)
                if ((tags += bytes) > MaximumTagsBytes) throw new InvalidDataException($"The file has more than {MaximumTagsBytes} bytes of tags without an MPEG audio frame.");
            header = default;
            if (!Fill(Mp3FrameHeader.Size)) return false;
            if (Mp3FrameHeader.TryRead(_window.AsSpan(_windowStart, _windowEnd - _windowStart), out header) && (like is not { } format || header.IsLike(format)))
            {
                // A frame that follows the last one needs no other proof.
                if (like is not null && junk == 0) return Fill(header.Length);
                if (IsFollowed(header)) return true;
            }
            if (like is null && junk == 0) _beginsFree = Mp3FrameHeader.IsOfFreeBitRate(_window.AsSpan(_windowStart, _windowEnd - _windowStart));
            if (++junk > MaximumJunkBytes) throw like is null ? NoFrames($"The file has more than {MaximumJunkBytes} bytes without an MPEG audio frame")
                : new InvalidDataException($"The file has more than {MaximumJunkBytes} bytes without an MPEG audio frame like its first one.");
        }
    }

    private InvalidDataException NoFrames(string message) => new($"{message}{(_beginsFree ? "; it begins with one of the \"free\" bit rate, which is not read" : "")}.");

    private bool IsFollowed(Mp3FrameHeader header)
    {
        if (!Fill(header.Length)) return false;
        return !Fill(header.Length + Mp3FrameHeader.Size) || IsAtLastTags(header.Length)
            || (Mp3FrameHeader.TryRead(_window.AsSpan(_windowStart + header.Length, Mp3FrameHeader.Size), out var next) && next.IsLike(header));
    }

    /// <summary>The tags that are written behind the last frame.</summary>
    private bool IsAtLastTags(int offset)
    {
        Fill(offset + 8);
        var data = _window.AsSpan(_windowStart, _windowEnd - _windowStart)[offset..];
        return data.StartsWith("TAG"u8) || data.StartsWith("APETAGEX"u8) || data.StartsWith("LYRICSBE"u8);
    }

    /// <summary>The bytes of the tag that begins here, or 0. Files that were joined have tags in their middle too.</summary>
    private int TagLength()
    {
        const int id3Bytes = 10;
        const int apeBytes = 32;
        Fill(apeBytes);
        var tag = _window.AsSpan(_windowStart, _windowEnd - _windowStart);
        if (tag.StartsWith("TAG"u8)) return 128;
        if (tag.StartsWith("APETAGEX"u8))
        {
            // A header tells the bytes behind it; a footer those before it, which are passed already. A size that cannot be is left to the search for frames.
            var isHeader = tag.Length >= apeBytes && (tag[23] & 0x20) != 0;
            var size = isHeader ? BinaryPrimitives.ReadUInt32LittleEndian(tag[12..]) : 0;
            return size <= MaximumTagBytes - apeBytes ? apeBytes + (int)size : apeBytes;
        }
        if (tag.Length < id3Bytes || !tag.StartsWith("ID3"u8) || tag[3] == 0xFF || tag[4] == 0xFF || ((tag[6] | tag[7] | tag[8] | tag[9]) & 0x80) != 0) return 0;
        // Seven bits in each byte; a footer repeats the header.
        var bytes = id3Bytes + (tag[6] << 21 | tag[7] << 14 | tag[8] << 7 | tag[9]) + ((tag[5] & 0x10) != 0 ? id3Bytes : 0);
        return bytes <= MaximumTagBytes ? bytes : throw new InvalidDataException($"The file has a tag of more than {MaximumTagBytes} bytes.");
    }

    /// <summary>Goes over the tag that begins here, and tells how many bytes it says to have; 0 for none.</summary>
    private int SkipTag()
    {
        var length = TagLength();
        var bytes = length;
        if (bytes == 0) return 0;
        var held = Math.Min(bytes, _windowEnd - _windowStart);
        _windowStart += held;
        bytes -= held;
        if (_file.CanSeek)
        {
            _file.Position += bytes;
            return length;
        }
        while (bytes > 0)
        {
            // The window is empty here.
            var read = _file.Read(_window, 0, Math.Min(bytes, _window.Length));
            if (read == 0) break;
            bytes -= read;
        }
        return length;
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
        _windowEnd += _file.ReadAtLeast(_window.AsSpan(_windowEnd), bytes - (_windowEnd - _windowStart), throwOnEndOfStream: false);
        return _windowEnd - _windowStart >= bytes;
    }

    /// <summary>
    /// Whether the first frame holds no sound but the encoder's notes ("Xing" or "Info"). If they count the frames, what the encoder and the decoder added before and behind the sound is left out, so that a track repeats without a gap.
    /// </summary>
    private bool ReadInformation(Mp3FrameHeader header)
    {
        var frame = _window.AsSpan(_windowStart, header.Length);
        var notes = frame[Math.Min(Mp3FrameHeader.Size + header.SideInformationLength, frame.Length)..];
        if (notes.Length < 8 || (!notes.StartsWith("Xing"u8) && !notes.StartsWith("Info"u8))) return false;
        // The number of frames, of bytes, a table and the quality, each only if its flag is set.
        var fields = notes[7];
        notes = notes[8..];
        if ((fields & 1) == 0 || notes.Length < 4) return true;
        _counted = (long)BinaryPrimitives.ReadUInt32BigEndian(notes) * header.SampleCount;
        var encoder = 4 + ((fields & 2) != 0 ? 4 : 0) + ((fields & 4) != 0 ? 100 : 0) + ((fields & 8) != 0 ? 4 : 0);
        var (delay, padding) = (0, 0);
        // The encoder's name, whichever it is, then what it added.
        if (notes.Length >= encoder + 24 && notes[encoder] != 0)
        {
            notes = notes[encoder..];
            delay = notes[21] << 4 | notes[22] >> 4;
            padding = (notes[22] & 0xF) << 8 | notes[23];
        }
        // The decoder's delay moves the sound into what was added behind it, or past the last counted frame, which ends it then.
        _soundStart = delay + DecoderDelay;
        _soundEnd = _counted - padding + DecoderDelay;
        return true;
    }
}
