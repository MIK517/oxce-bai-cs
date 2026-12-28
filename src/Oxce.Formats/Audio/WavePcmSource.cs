using System.Buffers.Binary;

namespace Oxce.Formats.Audio;

/// <summary>
/// A WAV file read in pieces, of the encodings and with the limits of <see cref="WavePcmCodec"/>. A file that is cut is refused at once where its length is known, else (an archive's entry) when the cut is reached.
/// </summary>
public sealed class WavePcmSource : PcmAudioSource
{
    /// <summary>What may lie before the samples, such as a picture among the tags.</summary>
    public const int MaximumHeaderBytes = 16 * 1024 * 1024;

    // The fields of a format and its extension, whose size has 16 bits.
    private const int MaximumFormatBytes = 18 + ushort.MaxValue;
    private const int PieceBytes = 16 * 1024;

    private readonly Func<Stream> _open;
    private readonly WavePcmCodec.WaveFormat _format;
    private readonly long _dataStart;
    private readonly long _dataBytes;
    private readonly byte[] _encoded;
    private readonly short[] _decoded;
    private Stream _file;
    private long _remainingBytes;
    private int _decodedStart;
    private int _decodedEnd;

    /// <param name="open">Opens the file, once more for each <see cref="Rewind"/> if it cannot seek.</param>
    /// <exception cref="InvalidDataException">The file is damaged or of an encoding without a decoder.</exception>
    public WavePcmSource(Func<Stream> open)
    {
        _open = open ?? throw new ArgumentNullException(nameof(open));
        _file = open();
        try
        {
            (_format, _dataStart, _dataBytes) = ReadHeader(_file);
            _ = WavePcmCodec.CountFrames(_format, _dataBytes);
        }
        catch
        {
            _file.Dispose();
            throw;
        }
        _remainingBytes = _dataBytes;
        var blocks = Math.Max(1, PieceBytes / _format.BlockAlignment);
        _encoded = new byte[blocks * _format.BlockAlignment];
        _decoded = new short[blocks * _format.SamplesPerBlock * _format.Channels];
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
        (_decodedStart, _decodedEnd) = (0, 0);
        if (_file.CanSeek)
        {
            _file.Position = _dataStart;
        }
        else
        {
            _file.Dispose();
            _file = _open();
            Skip(_file, _dataStart);
        }
        _remainingBytes = _dataBytes;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _file.Dispose();
        base.Dispose(disposing);
    }

    private bool DecodeNext()
    {
        if (_remainingBytes == 0) return false;
        var encoded = _encoded.AsSpan(0, (int)Math.Min(_encoded.Length, _remainingBytes));
        Fill(_file, encoded);
        _remainingBytes -= encoded.Length;
        WavePcmCodec.DecodeBlocks(_format, encoded, _decoded);
        (_decodedStart, _decodedEnd) = (0, (int)WavePcmCodec.CountFrames(_format, encoded.Length) * _format.Channels);
        return true;
    }

    /// <summary>The chunks as <see cref="WavePcmCodec.Decode"/> takes them: the first format and the first data that is not empty.</summary>
    private static (WavePcmCodec.WaveFormat Format, long DataStart, long DataBytes) ReadHeader(Stream file)
    {
        // Of a stream that cannot seek the length is not known for certain.
        long? length = file.CanSeek ? file.Length : null;
        Span<byte> header = stackalloc byte[12];
        Fill(file, header);
        if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..].SequenceEqual("WAVE"u8)) throw new InvalidDataException("Input does not have a RIFF/WAVE header.");
        // A size that is too small is known from mods, see the codec.
        var riffSize = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        if (riffSize is < 4 or > int.MaxValue || 8L + riffSize > length) throw new InvalidDataException("RIFF/WAVE data is truncated or outside supported bounds.");

        WavePcmCodec.WaveFormat? format = null;
        var position = 12L;
        var chunk = header[..8];
        while (true)
        {
            if (position == length) throw new InvalidDataException("RIFF/WAVE input requires fmt and non-empty data chunks.");
            Fill(file, chunk);
            position += chunk.Length;
            long size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            if (size > int.MaxValue) throw new InvalidDataException("RIFF/WAVE chunk size is outside supported bounds.");
            if (position + size > length) throw new InvalidDataException("RIFF/WAVE chunk data is truncated.");
            var read = 0;
            if (chunk[..4].SequenceEqual("data"u8) && size != 0)
            {
                // Data before its format would have to be sought back to, which an archive's entry cannot do. No writer puts it there.
                if (format is null) throw new InvalidDataException("RIFF/WAVE data lies before its format.");
                return (format, position, size);
            }
            if (chunk[..4].SequenceEqual("fmt "u8) && format is null)
            {
                var fields = new byte[Math.Min(size, MaximumFormatBytes)];
                Fill(file, fields);
                read = fields.Length;
                format = WavePcmCodec.ReadFormat(fields);
            }
            var end = position + size + (size & 1);
            if (end > MaximumHeaderBytes) throw new InvalidDataException($"RIFF/WAVE data begins behind the limit of {MaximumHeaderBytes} bytes.");
            Skip(file, end - position - read);
            position = end;
        }
    }

    private static void Fill(Stream file, Span<byte> destination)
    {
        if (file.ReadAtLeast(destination, destination.Length, throwOnEndOfStream: false) != destination.Length) throw new InvalidDataException("RIFF/WAVE data is truncated.");
    }

    private static void Skip(Stream file, long bytes)
    {
        if (file.CanSeek)
        {
            file.Position += bytes;
            return;
        }
        var skipped = new byte[(int)Math.Min(bytes, PieceBytes)];
        for (; bytes > 0; bytes -= Math.Min(bytes, skipped.Length)) Fill(file, skipped.AsSpan(0, (int)Math.Min(bytes, skipped.Length)));
    }
}
