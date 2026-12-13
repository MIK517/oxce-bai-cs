using System.Buffers.Binary;
using Oxce.Formats.Audio;
using Oxce.Formats.Binary;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateWavePcmCorpusTests
{
    [Theory]
    [InlineData(1, 2_097, "PCM")]
    [InlineData(2, 203, "Microsoft ADPCM")]
    [InlineData(17, 3, "IMA ADPCM")]
    public void SuppliedModWaveFilesDecodeWithinBounds(int encoding, int minimumCount, string description)
    {
        var privateMods = TestFixtures.RequirePrivateMods();

        var decodedCount = 0;
        TestFixtures.ForEachCorpusFile(TestFixtures.CorpusFiles("*.wav", privateMods), path =>
        {
            var input = BinaryDataReader.FromFile(path);
            if (ReadEncoding(input) != encoding)
            {
                return;
            }

            input.Seek(0);
            var audio = WavePcmCodec.Decode(input);
            Assert.Equal(checked(audio.FrameCount * audio.Channels), audio.Samples.Length);
            decodedCount++;
        });

        Assert.True(
            decodedCount >= minimumCount,
            $"Expected the supplied {description} WAV corpus; decoded {decodedCount} files.");
    }

    private static ushort ReadEncoding(BinaryDataReader input)
    {
        var data = input.ReadMemory(input.Remaining).Span;
        var position = 12;
        while (position <= data.Length - 8)
        {
            var size = BinaryPrimitives.ReadUInt32LittleEndian(data[(position + 4)..]);
            if (data.Slice(position, 4).SequenceEqual("fmt "u8))
            {
                if (size < 2 || size > int.MaxValue || position + 8L + size > data.Length)
                {
                    throw new InvalidDataException($"WAV fmt chunk is malformed at offset {position}.");
                }

                return BinaryPrimitives.ReadUInt16LittleEndian(data[(position + 8)..]);
            }

            position = checked(position + 8 + (int)size + ((int)size & 1));
        }

        throw new InvalidDataException("WAV input does not contain a fmt chunk.");
    }
}
