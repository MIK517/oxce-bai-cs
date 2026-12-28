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
        return data.StartsWith("ID3"u8) || IsMp3Frame(data) ? SoundFileFormat.Mp3 : SoundFileFormat.Unknown;
    }

    /// <summary>The samples of a whole file.</summary>
    /// <exception cref="InvalidDataException">The file is damaged, too long or of a format without a decoder.</exception>
    public static PcmAudioData Decode(ReadOnlyMemory<byte> data, int maxSampleFrames = WavePcmCodec.DefaultMaximumSampleFrames) => Identify(data.Span) switch
    {
        SoundFileFormat.Wave => WavePcmCodec.Decode(new BinaryDataReader(data, Math.Max(data.Length, 1)), maxSampleFrames),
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
            SoundFileFormat.Unknown => throw new InvalidDataException("The file is of no known sound format."),
            var format => throw new InvalidDataException($"There is no decoder for the sound format {format}."),
        };
    }

    // The header of an MPEG audio frame: the sync bits, a layer, a bit rate and a sample rate that exist.
    private static bool IsMp3Frame(ReadOnlySpan<byte> data) =>
        data.Length >= 4 && data[0] == 0xFF && (data[1] & 0xF0) == 0xF0 && (data[1] & 0x06) != 0 && (data[2] & 0xF0) is not (0 or 0xF0) && (data[2] & 0x0C) != 0x0C;
}
