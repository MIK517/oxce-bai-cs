namespace Oxce.Formats.Audio;

/// <summary>
/// A FLAC file read in pieces, by a decoder of the port's own that follows RFC 9639 (ADR 0057, "As built in S5"). A file that is cut ends with its last whole frame. A frame with a wrong checksum is silent for its time, and one that cannot be read is missing.
/// A file without the stream's information is refused, and so is a frame of another rate or number of channels.
/// </summary>
public sealed class FlacSource : PcmAudioSource
{
    /// <summary>What may lie before the first frame: ID3 tags, pictures and other notes, all together.</summary>
    public const int MaximumHeaderBytes = 64 * 1024 * 1024;

    /// <summary>
    /// The samples of all channels that may be decoded in frames which are then given up, less those that are heard: eight frames of the largest size. A frame of some forty bytes could otherwise cost half a million of them each time.
    /// </summary>
    public const int MaximumLostSamples = 1 << 22;

    private readonly Func<Stream> _open;
    private readonly FlacFrameDecoder _decoder = new();
    private Stream _file;
    private FlacBits _bits;
    private FlacFormat _format;
    private short[] _decoded = [];
    private int _decodedStart;
    private int _decodedEnd;
    private long _frames;
    private long _lost;

    /// <param name="open">Opens the file, once more for each <see cref="Rewind"/> if it cannot seek.</param>
    /// <exception cref="InvalidDataException">The file is no FLAC file, or what lies before its frames is damaged.</exception>
    public FlacSource(Func<Stream> open)
    {
        _open = open ?? throw new ArgumentNullException(nameof(open));
        _file = open();
        try
        {
            (_bits, _format) = Begin(_file);
        }
        catch
        {
            _file.Dispose();
            throw;
        }
    }

    public override int SampleRate => _format.SampleRate;

    public override int Channels => _format.Channels;

    /// <summary>Whether a file that begins with an ID3 tag is a FLAC file, which some programs write so.</summary>
    internal static bool IsBehindTag(FlacBits bits)
    {
        SkipTag(bits);
        return bits.Peek(4).StartsWith("fLaC"u8);
    }

    public override int Read(Span<short> destination)
    {
        var written = 0;
        while (written < destination.Length)
        {
            if (_decodedStart == _decodedEnd && !DecodeNext()) break;
            var count = Math.Min(_decodedEnd - _decodedStart, destination.Length - written);
            _decoded.AsSpan(_decodedStart, count).CopyTo(destination[written..]);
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
        (_decodedStart, _decodedEnd, _frames, _lost) = (0, 0, 0, 0);
        (_bits, var format) = Begin(_file);
        if (format != _format) throw new InvalidDataException("The FLAC file has changed.");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _file.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>From the file's first byte to its first frame.</summary>
    private static (FlacBits Bits, FlacFormat Format) Begin(Stream file)
    {
        var bits = new FlacBits(file);
        var passed = SkipTag(bits);
        if (!bits.Peek(4).StartsWith("fLaC"u8)) throw new InvalidDataException("The file is no FLAC file.");
        bits.Advance(4);
        FlacFormat? format = null;
        for (var isLast = false; !isLast;)
        {
            var kind = bits.Read(8);
            var length = (int)bits.Read(24);
            if (bits.IsPastEnd) throw new InvalidDataException("The FLAC file ends before its first frame.");
            passed += 4 + length;
            if (passed > MaximumHeaderBytes) throw new InvalidDataException($"The FLAC file has more than {MaximumHeaderBytes} bytes before its first frame.");
            isLast = (kind & 0x80) != 0;
            if ((kind & 0x7F) == 0 && format is null)
            {
                var block = bits.Peek(FlacFormat.Size);
                if (length < FlacFormat.Size || block.Length < FlacFormat.Size) throw new InvalidDataException("The information of the FLAC stream is cut.");
                format = FlacFormat.Read(block);
            }
            if (!bits.Skip(length)) throw new InvalidDataException("The FLAC file ends before its first frame.");
        }
        return (bits, format ?? throw new InvalidDataException("The FLAC file has no information of its stream."));
    }

    /// <summary>Goes over all tags that lie here, and tells how many bytes they had.</summary>
    private static long SkipTag(FlacBits bits)
    {
        const int tagBytes = 10;
        var passed = 0L;
        while (bits.Peek(tagBytes) is var tag && tag.Length >= tagBytes && tag.StartsWith("ID3"u8))
        {
            // Seven bits in each byte.
            var length = (tag[6] & 0x7F) << 21 | (tag[7] & 0x7F) << 14 | (tag[8] & 0x7F) << 7 | tag[9] & 0x7F;
            if (length > Mp3Source.MaximumTagBytes) throw new InvalidDataException($"The file has a tag of more than {Mp3Source.MaximumTagBytes} bytes.");
            passed += tagBytes + length;
            if (passed > MaximumHeaderBytes) throw new InvalidDataException($"The file has tags of more than {MaximumHeaderBytes} bytes before its first frame.");
            bits.Skip(tagBytes + length);
        }
        return passed;
    }

    private bool DecodeNext()
    {
        // The reference's decoder too reads nothing behind the frame that has the last sample.
        while ((_format.TotalFrames == 0 || _frames < _format.TotalFrames) && FindFrame(out var header))
        {
            _bits.BeginChecksum();
            _bits.Advance(header.Length);
            var isWhole = _decoder.Read(_bits, header);
            if (isWhole) _bits.Read(16);
            if (_bits.IsPastEnd) return false;
            var isIntact = isWhole && _bits.Checksum() == 0;
            var isLike = header.SampleRate == SampleRate && header.Channels == Channels;
            if (isIntact && !isLike) throw new InvalidDataException($"The FLAC file goes on with {header.Channels} channels and {header.SampleRate} Hz after {Channels} and {SampleRate} Hz.");
            var samples = header.BlockSize * header.Channels;
            if (!isWhole || !isLike)
            {
                _lost += samples;
                if (_lost > MaximumLostSamples) throw new InvalidDataException($"The FLAC file has frames of more than {MaximumLostSamples} samples that cannot be read.");
                continue;
            }
            _lost = Math.Max(0, _lost - samples);
            _frames += header.BlockSize;
            if (_decoded.Length < samples) _decoded = new short[samples];
            (_decodedStart, _decodedEnd) = (0, samples);
            if (isIntact)
            {
                _bits.EndFrame();
                _decoder.Convert(header, _decoded);
            }
            else
            {
                _decoded.AsSpan(0, samples).Clear();
            }
            return true;
        }
        return false;
    }

    /// <summary>Goes to the next header of a frame, over what is none.</summary>
    private bool FindFrame(out FlacFrameHeader header)
    {
        while (true)
        {
            var data = _bits.Peek(FlacFrameHeader.MaximumLength);
            if (FlacFrameHeader.TryRead(data, _format, out header)) return true;
            if (data.IsEmpty) return false;
            var next = data[1..].IndexOf((byte)0xFF);
            _bits.Advance(next < 0 ? data.Length : next + 1);
        }
    }
}
