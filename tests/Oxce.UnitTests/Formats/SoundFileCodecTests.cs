using System.Buffers.Binary;
using Oxce.Formats.Audio;
using Xunit;

namespace Oxce.UnitTests.Formats;

public sealed class SoundFileCodecTests
{
    [Theory]
    [InlineData("524946460000000057415645", SoundFileFormat.Wave)]
    [InlineData("4F67675300", SoundFileFormat.OggVorbis)]
    [InlineData("664C614300", SoundFileFormat.Flac)]
    [InlineData("4944330300", SoundFileFormat.Mp3)]
    [InlineData("FFFB9064", SoundFileFormat.Mp3)]
    [InlineData("FFE38864", SoundFileFormat.Mp3)] // version 2.5
    [InlineData("FFEB9064", SoundFileFormat.Unknown)] // a version that does not exist
    [InlineData("FFFB9066", SoundFileFormat.Unknown)] // an emphasis that does not exist
    [InlineData("FFF99064", SoundFileFormat.Unknown)] // no layer: AAC
    [InlineData("FFFB0064", SoundFileFormat.Unknown)] // no bit rate
    [InlineData("FFFBF064", SoundFileFormat.Unknown)] // a bit rate that does not exist
    [InlineData("FFFB9C64", SoundFileFormat.Unknown)] // a sample rate that does not exist
    [InlineData("FFFB90", SoundFileFormat.Unknown)]
    [InlineData("", SoundFileFormat.Unknown)]
    public void TheFormatIsToldByTheContent(string hex, SoundFileFormat expected) => Assert.Equal(expected, SoundFileCodec.Identify(Convert.FromHexString(hex)));

    [Fact]
    public void AWaveIsDecodedAndAFileOfNoKnownFormatIsRefused()
    {
        var audio = SoundFileCodec.Decode(Wave(1, -2));
        Assert.Equal((22_050, 1), (audio.SampleRate, audio.Channels));
        Assert.Equal([1, -2], audio.Samples.ToArray());
        Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(Wave(1, -2), maxSampleFrames: 1));
        Assert.Contains("no known", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(default)).Message);
    }

    /// <summary>A sound of many channels has no more samples than one of two, since a small file can tell of a great many.</summary>
    [Theory]
    [InlineData(1, 192, 192)]
    [InlineData(2, 192, 192)]
    [InlineData(3, 192, 288)]
    [InlineData(8, 192, 768)]
    public void TheSamplesOfAllChannelsCountForTheLongestSound(int channels, int frames, int limit)
    {
        var made = new FlacTestFile { Channels = channels, Total = frames };
        byte[] flac = [.. made.Head(), .. made.Frame(made.Samples(frames, 1), [.. Enumerable.Repeat(new FlacTestFile.Subframe(1), channels)])];
        var wave = Wave(new short[frames * channels]);
        wave[22] = (byte)channels;
        foreach (var file in new[] { flac, wave })
        {
            Assert.Equal((frames, channels), (SoundFileCodec.Decode(file, limit).FrameCount, channels));
            Assert.Contains("longer", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(file, limit - 1)).Message);
        }
    }

    /// <summary>A mono WAV file of 16-bit samples at 22,050 Hz.</summary>
    internal static byte[] Wave(params short[] samples)
    {
        var file = new byte[44 + samples.Length * 2];
        "RIFF"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(4), file.Length - 8);
        "WAVEfmt "u8.CopyTo(file.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(24), 22_050);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(28), 44_100);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(34), 16);
        "data"u8.CopyTo(file.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(40), samples.Length * 2);
        for (var index = 0; index < samples.Length; index++) BinaryPrimitives.WriteInt16LittleEndian(file.AsSpan(44 + index * 2), samples[index]);
        return file;
    }
}
