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
    /// <exception cref="InvalidDataException">The file is damaged, too long or of a format without a decoder.</exception>
    public static PcmAudioData Decode(ReadOnlyMemory<byte> data, int maxSampleFrames = WavePcmCodec.DefaultMaximumSampleFrames) => Identify(data.Span) switch
    {
        SoundFileFormat.Wave => WavePcmCodec.Decode(new BinaryDataReader(data, Math.Max(data.Length, 1)), maxSampleFrames),
        SoundFileFormat.OggVorbis or SoundFileFormat.Mp3 => ReadAll(OpenWhole(data), maxSampleFrames),
        SoundFileFormat.Unknown => throw new InvalidDataException("The file is of no known sound format."),
        var format => throw new InvalidDataException($"There is no decoder for the sound format {format}."),
    };

    /// <summary>A sound file read in pieces.</summary>
    /// <param name="open">Opens the file; it is asked more than once.</param>
    /// <exception cref="InvalidDataException">The file is damaged or of a format without a decoder.</exception>
    public static PcmAudioSource OpenStream(Func<Stream> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        Span<byte> start = stackalloc byte[4];
        int read;
        using (var file = open()) read = file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        return Identify(start[..read]) switch
        {
            SoundFileFormat.Wave => new WavePcmSource(open),
            SoundFileFormat.OggVorbis => new VorbisSource(open),
            SoundFileFormat.Mp3 => new Mp3Source(open),
            SoundFileFormat.Unknown => throw new InvalidDataException("The file is of no known sound format."),
            var format => throw new InvalidDataException($"There is no decoder for the sound format {format}."),
        };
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
                if (samples.WrittenCount / source.Channels > maxSampleFrames) throw new InvalidDataException($"The sound is longer than the limit of {maxSampleFrames} sample frames.");
            }
            while (read == piece);
            if (samples.WrittenCount == 0) throw new InvalidDataException("The sound has no samples.");
            return new PcmAudioData(samples.WrittenSpan.ToArray(), source.SampleRate, source.Channels);
        }
    }
}
