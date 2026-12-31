namespace Oxce.Formats.Audio;

/// <summary>
/// An OGG Vorbis file read in pieces, by a decoder of the port's own that follows the Vorbis I specification (ADR 0057, "As built in S4b"). A file that is cut ends with its last whole page; what a damaged page held is missing.
/// A file without a Vorbis stream, with damaged headers or with more damage than the limits allow is refused, and so is a later stream of another rate or number of channels.
/// </summary>
public sealed class VorbisSource : PcmAudioSource
{
    /// <summary>
    /// The lines of the spectrum that may be decoded without a sample of them being heard, 64 blocks of the largest size: those of all blocks, of one more for each stream, and one for a packet without a block, less <see cref="LinesPaidByFrame"/> for each sample frame that is given. A file could otherwise hold its thread for minutes with packets that its positions cut away, or with streams that have no sound.
    /// </summary>
    public const int MaximumUnheardLines = 1 << 18;

    // A block gives about as many frames as it has lines, so that twice as much also pays for the start of a stream.
    private const int LinesPaidByFrame = 2;

    private readonly Func<Stream> _open;
    private readonly VorbisFormat _format;
    // The packets of a stream's first page with sound, which are read ahead.
    private readonly Queue<OggPacket> _ahead = new();
    private Stream _file;
    private OggPackets _packets;
    private VorbisDecoder _decoder;
    private short[] _decoded = [];
    private int _decodedStart;
    private int _decodedEnd;
    // The sample frames of the stream so far, as its pages count them, and those that its first page leaves out.
    private long _position;
    private long _skipped;
    // What the file has cost since it was begun, over all of its streams.
    private long _unheard;
    private VorbisCodebookBudget _codebooks = new();

    /// <param name="open">Opens the file, once more for each <see cref="Rewind"/> if it cannot seek.</param>
    /// <exception cref="InvalidDataException">The file has no Vorbis stream, or its headers are damaged.</exception>
    public VorbisSource(Func<Stream> open)
    {
        _open = open ?? throw new ArgumentNullException(nameof(open));
        _file = open();
        try
        {
            (_packets, _format, _decoder) = Begin();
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
        (_decodedStart, _decodedEnd) = (0, 0);
        (_packets, var format, _decoder) = Begin();
        Check(format);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _file.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>Begins the file. What it may cost begins anew too, so that a track which was played once can be repeated for ever.</summary>
    private (OggPackets Packets, VorbisFormat Format, VorbisDecoder Decoder) Begin()
    {
        (_unheard, _codebooks) = (0, new());
        var packets = new OggPackets(_file);
        if (!packets.NextStream()) throw new InvalidDataException("The OGG file has no Vorbis stream.");
        var (format, decoder) = BeginStream(packets);
        return (packets, format, decoder);
    }

    /// <summary>Reads the three headers of a stream and its first page with sound.</summary>
    private (VorbisFormat Format, VorbisDecoder Decoder) BeginStream(OggPackets packets)
    {
        var format = VorbisFormat.Read(Header());
        // The comments. What they tell is not needed.
        VorbisSetup.Open(Header(), 3);
        TakeLines(format.LongBlock / 2);
        var decoder = new VorbisDecoder(format, new VorbisSetup(Header(), format, _codebooks));

        // The first page tells by its position how many samples of its packets are no sound, unless it is the last one too, whose position is the end.
        _ahead.Clear();
        (_position, _skipped) = (0, 0);
        var (last, frames) = (0, 0L);
        while (packets.Next() is { } packet)
        {
            _ahead.Enqueue(packet);
            var length = decoder.BlockLength(packet);
            if (length > 0 && last > 0) frames += last / 4 + length / 4;
            if (length > 0) last = length;
            if (!packet.EndsPage) continue;
            if (packet.PageGranule != -1 && !packet.IsOnLastPage) (_position, _skipped) = (packet.PageGranule - frames, Math.Clamp(frames - packet.PageGranule, 0, frames));
            break;
        }
        return (format, decoder);

        OggPacket Header() => packets.Next() ?? throw new InvalidDataException("The Vorbis file ends in its headers.");
    }

    private void TakeLines(int lines)
    {
        _unheard += lines;
        if (_unheard > MaximumUnheardLines) throw new InvalidDataException($"The Vorbis file has more than {MaximumUnheardLines} lines without sound.");
    }

    private void Check(VorbisFormat format)
    {
        if (format.SampleRate != SampleRate || format.Channels != Channels) throw new InvalidDataException($"The OGG file goes on with {format.Channels} channels and {format.SampleRate} Hz after {Channels} and {SampleRate} Hz.");
    }

    private bool DecodeNext()
    {
        while (true)
        {
            if (!_ahead.TryDequeue(out var packet))
            {
                if (_packets.Next() is { } next)
                {
                    packet = next;
                }
                else
                {
                    if (!_packets.NextStream()) return false;
                    (var format, _decoder) = BeginStream(_packets);
                    Check(format);
                    continue;
                }
            }
            // Behind a loss the blocks on both sides of it lie over each other, as in the reference's decoder.
            TakeLines(Math.Max(_decoder.BlockLength(packet) / 2, 1));
            var frames = _decoder.Decode(packet);
            var start = (int)Math.Min(_skipped, frames);
            _skipped -= start;
            // The last page's position is the end of the sound, which its last block goes past.
            var end = packet is { IsOnLastPage: true, PageGranule: not -1 } ? (int)Math.Clamp(packet.PageGranule - _position, 0, frames) : frames;
            _position = packet is { EndsPage: true, PageGranule: not -1 } ? packet.PageGranule : _position + frames;
            if (start >= end) continue;
            _unheard = Math.Max(0, _unheard - LinesPaidByFrame * (end - start));
            _codebooks.Pay(end - start);
            Convert(start, end);
            return true;
        }
    }

    private void Convert(int start, int end)
    {
        var samples = _decoder.Samples;
        (_decodedStart, _decodedEnd) = (0, (end - start) * samples.Length);
        if (_decoded.Length < _decodedEnd) _decoded = new short[_decodedEnd];
        for (var channel = 0; channel < samples.Length; channel++)
        {
            var target = channel;
            foreach (var sample in samples[channel].AsSpan(start, end - start))
            {
                _decoded[target] = (short)Math.Clamp(MathF.Round(sample * 32_768f), short.MinValue, short.MaxValue);
                target += samples.Length;
            }
        }
    }
}
