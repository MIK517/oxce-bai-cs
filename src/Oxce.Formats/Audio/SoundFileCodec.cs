using System.Buffers;
using Oxce.Formats.Binary;

namespace Oxce.Formats.Audio;

public enum SoundFileFormat
{
    Unknown,
    Wave,
    OggVorbis,
    Flac,
    Mp3,
}

/// <summary>A sound file of a mod, whose decoder is chosen by the file's content and not by its name, as <c>Mix_LoadWAV_RW</c> does.</summary>
public static class SoundFileCodec
{
    /// <summary>The format that the first bytes of a file tell.</summary>
    public static SoundFileFormat Identify(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith("RIFF"u8)) return SoundFileFormat.Wave;
        if (data.StartsWith("OggS"u8)) return SoundFileFormat.OggVorbis;
        if (data.StartsWith("fLaC"u8)) return SoundFileFormat.Flac;
        return data.StartsWith("ID3"u8) || Mp3FrameHeader.TryRead(data, out _) ? SoundFileFormat.Mp3 : SoundFileFormat.Unknown;
    }

    /// <summary>The samples of a whole file.</summary>
    /// <param name="data">The file.</param>
    /// <param name="maxSampleFrames">The longest sound of one or two channels. One of more has only as many samples as one of two.</param>
    /// <exception cref="InvalidDataException">The file is damaged, too long or of no known format.</exception>
    public static PcmAudioData Decode(ReadOnlyMemory<byte> data, int maxSampleFrames = WavePcmCodec.DefaultMaximumSampleFrames) => Identify(data.Span) switch
    {
        SoundFileFormat.Wave => WavePcmCodec.Decode(new BinaryDataReader(data, Math.Max(data.Length, 1)), maxSampleFrames),
        SoundFileFormat.OggVorbis or SoundFileFormat.Flac or SoundFileFormat.Mp3 => ReadAll(OpenWhole(data), maxSampleFrames),
        _ => throw new InvalidDataException("The file is of no known sound format."),
    };

    /// <summary>A sound file read in pieces.</summary>
    /// <param name="open">Opens the file; it is asked more than once.</param>
    /// <exception cref="InvalidDataException">The file is damaged or of no known format.</exception>
    public static PcmAudioSource OpenStream(Func<Stream> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        SoundFileFormat format;
        using (var file = open())
        {
            var bits = new FlacBits(file);
            format = Identify(bits.Peek(4));
            // One behind an ID3 tag is an MP3 file's by its first bytes.
            if (format == SoundFileFormat.Mp3 && FlacSource.IsBehindTag(bits)) format = SoundFileFormat.Flac;
        }
        return format switch
        {
            SoundFileFormat.Wave => new WavePcmSource(open),
            SoundFileFormat.OggVorbis => new VorbisSource(open),
            SoundFileFormat.Flac => new FlacSource(open),
            SoundFileFormat.Mp3 => new Mp3Source(open),
            _ => throw new InvalidDataException("The file is of no known sound format."),
        };
    }

    /// <summary>The limit of a sound that is held in memory. The samples of all channels count, since some KiB can tell of hundreds of MiB.</summary>
    internal static void CheckLength(long frames, int channels, int maxSampleFrames)
    {
        if (frames > maxSampleFrames || frames * channels > 2L * maxSampleFrames)
            throw new InvalidDataException($"The sound is longer than the limit of {maxSampleFrames} sample frames, or of twice as many samples in all channels.");
    }

    private static PcmAudioSource OpenWhole(ReadOnlyMemory<byte> data)
    {
        var file = data.ToArray();
        return OpenStream(() => new MemoryStream(file, writable: false));
    }

    /// <summary>All samples of a source, which is closed after it.</summary>
    private static PcmAudioData ReadAll(PcmAudioSource source, int maxSampleFrames)
    {
        using (source)
        {
            var samples = new ArrayBufferWriter<short>();
            var piece = 4_096 * source.Channels;
            int read;
            do
            {
                read = source.Read(samples.GetSpan(piece)[..piece]);
                samples.Advance(read);
                CheckLength(samples.WrittenCount / source.Channels, source.Channels, maxSampleFrames);
            }
            while (read == piece);
            if (samples.WrittenCount == 0) throw new InvalidDataException("The sound has no samples.");
            return new PcmAudioData(samples.WrittenSpan.ToArray(), source.SampleRate, source.Channels);
        }
    }
}
