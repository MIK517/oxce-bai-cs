using Oxce.Formats.Audio;
using Xunit;
using static Oxce.UnitTests.Formats.FlacTestFile;
using static Oxce.UnitTests.Formats.Mp3TestFile;
using static Oxce.UnitTests.Formats.WavePcmSourceTests;

namespace Oxce.UnitTests.Formats;

/// <summary>A FLAC file in pieces and whole (ADR 0057): the samples that it was made from, what lies around its frames, and what a damaged or a hostile one may do.</summary>
public sealed class FlacSourceTests
{
    private const int Size = 192;

    private static readonly FlacTestFile Mono = new() { Channels = 1 };
    private static readonly long[][][] Sound = [.. Enumerable.Range(0, 8).Select(static index => Mono.Samples(Size, index))];
    private static readonly byte[][] Frames = [.. Sound.Select(static samples => Mono.Frame(samples, [new(9)]))];
    private static readonly short[] Plain = [.. Sound.SelectMany(static samples => samples[0]).Select(static sample => (short)sample)];

    public static TheoryData<int, int, int> Kinds()
    {
        var data = new TheoryData<int, int, int>();
        // The kind of the subframes, the bits of a sample, the power of two of the partitions.
        foreach (var kind in new[] { 1, 8, 9, 10, 11, 12 }) foreach (var bits in new[] { 4, 8, 12, 16, 20, 24, 32 }) data.Add(kind, bits, kind % 4);
        for (var order = 1; order <= 32; order++) data.Add(31 + order, order % 2 == 0 ? 16 : 24, order % 3);
        data.Add(41, 32, 1);
        data.Add(33, 5, 0);
        return data;
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void TheSamplesAreThoseThatTheFileWasMadeFrom(int kind, int bits, int partitions)
    {
        // Two channels side by side, and as the left one, the right one or the middle with the difference, which has a bit more.
        foreach (var assignment in new[] { 1, 8, 9, 10 })
        {
            foreach (var (isLong, isPlain) in new[] { (false, false), (true, false), (false, true), (true, true) })
            {
                // At 32 bits the numbers of a fixed width would need more than the 31 that there are.
                if (isPlain && bits == 32) continue;
                var made = new FlacTestFile { Bits = bits };
                var samples = made.Samples(Size, kind);
                AssertSamples(made, samples, made.Frame(samples, [new(kind, 0, partitions, isLong, isPlain), new(kind == 1 ? 9 : 1)], assignment));
                AssertSamples(made, samples, made.Frame(samples, [new(9), new(kind, 0, partitions, isLong, isPlain)], assignment));
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(8)]
    public void EveryChannelHasItsOwnSubframe(int channels)
    {
        var made = new FlacTestFile { Channels = channels };
        var samples = made.Samples(Size, 3, unused: 3);
        // The three low bits are 0 in all samples, of which one, two or three are left out.
        AssertSamples(made, samples, made.Frame(samples, [new(10), new(1, 3), new(35, 2), new(8, 1), new(12, 3)]));
        long[][] still = [.. samples.Select(static channel => Enumerable.Repeat(channel[7], channel.Length).ToArray())];
        AssertSamples(made, still, made.Frame(still, [new(0), new(0, 3), new(9, 0, 0, false, true)]));
    }

    [Theory]
    [InlineData(1, 192)]
    [InlineData(2, 576)]
    [InlineData(3, 1_152)]
    [InlineData(4, 2_304)]
    [InlineData(5, 4_608)]
    [InlineData(6, 1)]
    [InlineData(6, 256)]
    [InlineData(7, 5_000)]
    [InlineData(7, 65_535)]
    [InlineData(8, 256)]
    [InlineData(9, 512)]
    [InlineData(10, 1_024)]
    [InlineData(11, 2_048)]
    [InlineData(12, 4_096)]
    [InlineData(13, 8_192)]
    [InlineData(14, 16_384)]
    [InlineData(15, 32_768)]
    public void AFrameTellsItsSize(int code, int size)
    {
        var samples = Mono.Samples(size, 5);
        AssertSamples(Mono, samples, Mono.Frame(samples, [new(1)], fields: (code, 0, 0, 0)));
    }

    [Theory]
    [InlineData(1, 88_200)]
    [InlineData(2, 176_400)]
    [InlineData(3, 192_000)]
    [InlineData(4, 8_000)]
    [InlineData(5, 16_000)]
    [InlineData(6, 22_050)]
    [InlineData(7, 24_000)]
    [InlineData(8, 32_000)]
    [InlineData(9, 44_100)]
    [InlineData(10, 48_000)]
    [InlineData(11, 96_000)]
    [InlineData(12, 37_000)]
    [InlineData(13, 12_345)]
    [InlineData(14, 384_000)]
    public void AFrameTellsItsRate(int code, int rate)
    {
        var made = new FlacTestFile { Channels = 1, Rate = rate };
        AssertSamples(made, Sound[0], made.Frame(Sound[0], [new(9)], fields: (7, code, 0, 0)));
        // One of another rate is no part of the track.
        var file = Join(Mono.Head(), Frames[0], made.Frame(Sound[1], [new(9)], fields: (7, code, 0, 0)));
        if (rate == Mono.Rate) Assert.Equal(2 * Size, SoundFileCodec.Decode(file).FrameCount);
        else Assert.Contains("goes on with", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(file)).Message);
    }

    [Theory]
    [InlineData(1, 8)]
    [InlineData(2, 12)]
    [InlineData(4, 16)]
    [InlineData(5, 20)]
    [InlineData(6, 24)]
    [InlineData(7, 32)]
    public void AFrameTellsItsBits(int code, int bits)
    {
        // Also others than the stream's information does.
        var made = new FlacTestFile { Channels = 1, Bits = bits };
        var samples = made.Samples(Size, 4);
        var decoded = SoundFileCodec.Decode(Join(Mono.Head(), Frames[0], made.Frame(samples, [new(9)], fields: (7, 0, code, 1)))).Samples.ToArray();
        Assert.Equal([.. Plain[..Size], .. Expected(made, samples)], decoded);
    }

    [Theory]
    [InlineData(0x7F, 1)]
    [InlineData(0x80, 2)]
    [InlineData(0x7FF, 2)]
    [InlineData(0xFFFF, 3)]
    [InlineData(0x1FFFFF, 4)]
    [InlineData(0x3FFFFFF, 5)]
    [InlineData(0x7FFFFFFF, 6)]
    [InlineData(0xFFFFFFFFF, 7)]
    public void AFrameHasANumberOfUpToSevenBytes(long number, int bytes)
    {
        Assert.Equal(bytes, Number(number).Length);
        AssertSamples(Mono, Sound[0], Mono.Frame(Sound[0], [new(9)], fields: (7, 13, 0, number)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThePiecesAreTheSamplesOfTheWholeFileAlsoAfterItStartsAgain(bool seeks)
    {
        var made = new FlacTestFile();
        // Longer than the window that it is read in.
        var file = Join([made.Head(), .. Enumerable.Range(0, 100).Select(index => made.Frame(made.Samples(Size, index), [new(9), new(36)], 10))]);
        var whole = SoundFileCodec.Decode(file).Samples.ToArray();
        Assert.Equal((true, 100 * Size * 2), (file.Length > 40_000, whole.Length));
        var opened = new List<Opened>();
        using (var source = Assert.IsType<FlacSource>(SoundFileCodec.OpenStream(() => Open(file, seeks, opened))))
        {
            Assert.Equal((22_050, 2), (source.SampleRate, source.Channels));
            Assert.Equal(whole, All(source, 1_000));
            Assert.Equal(0, source.Read(new short[2]));
            source.Rewind();
            Assert.Equal(whole, All(source, 7_002));
            source.Rewind();
            source.Read(new short[3_002]);
            source.Rewind();
            Assert.Equal(whole, All(source, whole.Length + 2));
        }
        Assert.Equal(seeks ? 2 : 5, opened.Count);
        Assert.All(opened, static stream => Assert.True(stream.Closed));

        var files = new Queue<byte[]>([Join(Mono.Head(), Frames[0]), file]);
        using var changed = new FlacSource(() => Open(files.Dequeue(), false, []));
        Assert.Contains("has changed", Assert.Throws<InvalidDataException>(changed.Rewind).Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFileCutAnywhereEndsBeforeTheCutFrameOrIsRefused(bool seeks)
    {
        var head = Mono.Head();
        var file = Join([head, .. Frames.Take(3)]);
        for (var length = 0; length < file.Length; length++)
        {
            var cut = file[..length];
            var opened = new List<Opened>();
            if (length < head.Length)
            {
                Assert.Throws<InvalidDataException>(() => new FlacSource(() => Open(cut, seeks, opened)));
            }
            else
            {
                using var source = new FlacSource(() => Open(cut, seeks, opened));
                var frames = Enumerable.Range(1, 3).Count(count => head.Length + Frames.Take(count).Sum(static frame => frame.Length) <= length);
                Assert.Equal(Plain[..(frames * Size)], All(source, 100));
            }
            Assert.True(Assert.Single(opened).Closed);
        }
    }

    [Theory]
    [InlineData(0, 8)]
    [InlineData(1, 1)]
    [InlineData(192, 1)]
    [InlineData(193, 2)]
    [InlineData(1_536, 8)]
    [InlineData(0xF_FFFF_FFFF, 8)]
    public void NothingIsReadBehindTheFrameWithTheLastSample(long total, int frames)
    {
        var head = new FlacTestFile { Channels = 1, Total = total }.Head();
        using var source = new FlacSource(() => new MemoryStream(Join([head, .. Frames])));
        // As much each time that the track plays.
        for (var turn = 0; turn < 3; turn++, source.Rewind()) Assert.Equal(Plain[..(frames * Size)], All(source, 1_000));
        // A frame that is silent counts as one that is heard.
        var damaged = Frames[0].ToArray();
        damaged[^4] ^= 1;
        Assert.Equal([.. new short[Size], .. Plain[Size..(frames * Size)]], Decode([head, damaged, .. Frames[1..]]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFileCutInABlockBeforeItsFramesIsRefused(bool seeks)
    {
        // A picture that is longer than the window, and an information with more than is known of it.
        foreach (var last in new[] { Block(6, new byte[40_000], isLast: true), Block(0, [.. Mono.Information(), .. new byte[20_000]], isLast: true) })
        {
            var file = Join("fLaC"u8.ToArray(), Block(0, Mono.Information()), last);
            foreach (var missing in new[] { 1, 900, 19_000, last.Length - 4 })
            {
                var opened = new List<Opened>();
                Assert.Contains("ends before its first frame", Assert.Throws<InvalidDataException>(() => new FlacSource(() => Open(file[..^missing], seeks, opened))).Message);
                Assert.True(Assert.Single(opened).Closed);
            }
            // One that ends just behind it is whole, though it has no sound.
            using var source = new FlacSource(() => Open(file, seeks, []));
            Assert.Empty(All(source, 100));
        }
    }

    [Fact]
    public void AFileCutInTheHeadOfItsTagIsRefused()
    {
        for (var length = 0; length <= 10; length++)
        {
            var cut = Tag(50)[..length];
            Assert.Contains("no FLAC file", Assert.Throws<InvalidDataException>(() => new FlacSource(() => new MemoryStream(cut))).Message);
            Assert.Throws<InvalidDataException>(() => SoundFileCodec.OpenStream(() => new MemoryStream(cut)));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhatLiesBeforeTheFramesIsPassedOver(bool seeks)
    {
        short[] Read(params IEnumerable<byte[]> parts)
        {
            var file = Join([.. parts, .. Frames]);
            using var source = SoundFileCodec.OpenStream(() => Open(file, seeks, []));
            Assert.IsType<FlacSource>(source);
            return All(source, 1_000);
        }
        var mark = "fLaC"u8.ToArray();
        var information = Block(0, Mono.Information());
        // A picture that is longer than the window, a kind that is not known, one without a byte, and a second information.
        Assert.Equal(Plain, Read(mark, information, Block(6, new byte[50_000]), Block(99, [1, 2]), Block(1, []), Block(0, new FlacTestFile { Rate = 8_000 }.Information(), isLast: true)));
        Assert.Equal(Plain, Read(mark, Block(4, new byte[9]), information, Block(1, new byte[3], isLast: true)));
        Assert.Equal(Plain, Read(mark, Block(0, [.. Mono.Information(), 1, 2], isLast: true)));
        // More than what may lie between two frames, though not more than 64 MiB.
        var large = Block(6, new byte[0xFFFFFF]);
        // The four bytes before each block count too.
        var rest = FlacSource.MaximumHeaderBytes - information.Length - 3 * large.Length - 4;
        Assert.Equal(Plain, Read(mark, information, large, large, large, Block(1, new byte[rest], isLast: true)));
        Assert.Contains("bytes before its first frame", Assert.Throws<InvalidDataException>(() => Read(mark, information, large, large, large, Block(1, new byte[rest + 1], isLast: true))).Message);
        // Nor do blocks without a byte count as what is no frame, however many there are.
        Assert.Equal(Plain, Read([mark, information, .. Enumerable.Repeat(Block(1, []), FlacBitsLimit / 4 + 1_000), Block(1, [], isLast: true)]));
        // ID3 tags, which make it an MP3 file by its first bytes.
        Assert.Equal(Plain, Read(Tag(50), Tag(40_000), Mono.Head()));
        // Only seven bits of each byte of its length count.
        var tag = Tag(50);
        for (var index = 6; index < 10; index++) tag[index] |= 0x80;
        Assert.Equal(Plain, Read(tag, Mono.Head()));
        Assert.Contains("tag of more than", Assert.Throws<InvalidDataException>(() => new FlacSource(() => Open(TagHeader(FlacSource.MaximumHeaderBytes), seeks, []))).Message);
    }

    [Fact]
    public void AllTagsBeforeTheFramesCountTogether()
    {
        // Ten bytes before each tag, and four before the 34 of the information.
        var large = Tag(Mp3Source.MaximumTagBytes);
        var rest = FlacSource.MaximumHeaderBytes - 3 * large.Length - 10 - 38;
        FlacSource Made(int last) => new(() => new JoinedStream([large, large, large, Tag(last), Mono.Head(), .. Frames]));
        using (var source = Made(rest)) Assert.Equal(Plain, All(source, 1_000));
        Assert.Contains("bytes before its first frame", Assert.Throws<InvalidDataException>(() => Made(rest + 1)).Message);
        Assert.Contains("tags of more than", Assert.Throws<InvalidDataException>(() => Made(rest + 39)).Message);
        // The first look at a file that begins with tags stops there too.
        Assert.Contains("tags of more than", Assert.Throws<InvalidDataException>(() => SoundFileCodec.OpenStream(() => new JoinedStream(Enumerable.Repeat(large, 100)))).Message);
    }

    [Fact]
    public void AFileWithoutItsInformationIsRefused()
    {
        static string Refusal(params byte[][] parts) => Assert.Throws<InvalidDataException>(() => new FlacSource(() => new MemoryStream(Join([.. parts, .. Frames])))).Message;
        var mark = "fLaC"u8.ToArray();
        Assert.Contains("no FLAC file", Refusal("fLaX"u8.ToArray()));
        Assert.Contains("no information", Refusal(mark, Block(4, new byte[34], isLast: true)));
        Assert.Contains("is cut", Refusal(mark, Block(0, Mono.Information()[..33], isLast: true)));
        foreach (var made in new FlacTestFile[] { new() { Rate = 0 }, new() { Rate = PcmAudioSource.MaximumSampleRate + 1 }, new() { Bits = 3 } }) Assert.Contains("outside supported bounds", Refusal(made.Head()));
    }

    [Fact]
    public void AFrameWithAWrongSumIsSilentForItsTime()
    {
        var damaged = Frames[3].ToArray();
        damaged[^4] ^= 1;
        Assert.Equal([.. Plain[..(3 * Size)], .. new short[Size], .. Plain[(4 * Size)..]], Decode([Mono.Head(), .. Frames[..3], damaged, .. Frames[4..]]));
        // One of another kind that is damaged too is none.
        var other = new FlacTestFile();
        damaged = other.Frame(other.Samples(Size, 1), [new(9)]);
        damaged[^4] ^= 1;
        Assert.Equal(Plain, Decode([Mono.Head(), .. Frames[..3], damaged, .. Frames[3..]]));
        damaged[^4] ^= 1;
        Assert.Contains("goes on with 2 channels", Assert.Throws<InvalidDataException>(() => Decode([Mono.Head(), .. Frames[..3], damaged])).Message);
    }

    [Fact]
    public void AFrameThatCannotBeReadIsMissing()
    {
        static void AssertMissing(byte[] damaged) => Assert.Equal(Plain, Decode([Mono.Head(), .. Frames[..3], damaged, .. Frames[3..]]));
        // Headers with a right sum: the mark, the bits that are 0, and the codes that stand for nothing. Behind each lies a silent subframe.
        foreach (var header in new byte[][]
        {
            [0xFF, 0xFA, 0x10, 0, 0], [0xFF, 0xF0, 0x10, 0, 0], [0xFE, 0xF8, 0x10, 0, 0], [0xFF, 0xF8, 0x10, 1, 0], [0xFF, 0xF8, 0x00, 0, 0], [0xFF, 0xF8, 0x1F, 0, 0], [0xFF, 0xF8, 0x10, 0xB0, 0], [0xFF, 0xF8, 0x10, 0x06, 0],
            [0xFF, 0xF8, 0x10, 0, 0x80], [0xFF, 0xF8, 0x10, 0, 0xFF], [0xFF, 0xF8, 0x10, 0, 0xC2, 0x00], [0xFF, 0xF8, 0x70, 0, 0, 0xFF, 0xFF], [0xFF, 0xF8, 0x1D, 0, 0, 0, 0],
        }) AssertMissing(Close([.. Header(header), 0, 0, 0]));
        byte[] whole = Close([.. Header(0xFF, 0xF8, 0x10, 0, 0), 0, 0, 0]);
        Assert.Equal([.. Plain, .. new short[Size]], Decode([Mono.Head(), .. Frames, whole]));
        // An unknown way to store two channels, which are both there, the second one with a bit more.
        AssertMissing(Close([.. Header(0xFF, 0xF8, 0x10, 0xB0, 0), .. new byte[7]]));
        whole[5] ^= 1;
        AssertMissing(whole);

        // Subframes, in frames of 192 samples of 16 bits: a first bit that is not 0, reserved kinds, as many unused bits as there are, coefficients of a precision or a shift that does not exist, a reserved kind of residual, and partitions that do not fit.
        static byte[] Made(Func<Writer, Writer> write)
        {
            var bits = write(new Writer().Add(Header(0xFF, 0xF8, 0x10, 0, 0)));
            return Close(bits.Add(0, bits.Left).Add(new byte[8]).ToArray());
        }
        AssertMissing(Made(static bits => bits.Add(1, 1).Add(0, 7).Add(0, 16)));
        foreach (var kind in new[] { 2, 7, 13, 31 }) AssertMissing(Made(bits => bits.Add(kind << 1, 8)));
        AssertMissing(Made(static bits => bits.Add(1, 8).AddUnary(15)));
        AssertMissing(Made(static bits => bits.Add(32 << 1, 8).Add(0, 16).Add(15, 4).Add(0, 5).Add(0, 16).Add(0, 6)));
        AssertMissing(Made(static bits => bits.Add(32 << 1, 8).Add(0, 16).Add(3, 4).Add(-1, 5).Add(0, 4).Add(0, 6)));
        foreach (var kind in new[] { 2, 3 }) AssertMissing(Made(bits => bits.Add(8 << 1, 8).Add(kind, 2)));
        AssertMissing(Made(static bits => bits.Add(8 << 1, 8).Add(0, 2).Add(7, 4)));
        AssertMissing(Mono.Frame(Sound[3], [new(36, 0, 6)]));
        // More first samples than there are, and bits behind the last subframe.
        AssertMissing(Close([.. Header(0xFF, 0xF8, 0x60, 0, 0, 2), 12 << 1, .. new byte[12]]));
        AssertMissing(Mono.Frame([[0]], [new(8, IsPlain: true)], spare: 1));
    }

    [Fact]
    public void WhatIsNoFrameIsPassedOverUpToALimit()
    {
        byte[] marks = [0xFF, 0xFF, 0xF8, 0xFF, 0xF8, 0x10, 0xFF];
        Assert.Equal(Plain, Decode([Mono.Head(), marks, .. Frames[..3], new byte[70_000], marks, .. Frames[3..], "TAG"u8.ToArray(), new byte[125]]));
        // The number is of those in a row, with the frames that are damaged.
        var junk = new byte[FlacBitsLimit - 1_000];
        Assert.Equal(Plain, Decode([Mono.Head(), .. Frames[..3], junk, Frames[3], junk, .. Frames[4..]]));
        Assert.Contains("without an undamaged frame", Assert.Throws<InvalidDataException>(() => Decode([Mono.Head(), .. Frames[..3], junk, new byte[20_000], .. Frames[3..]])).Message);
        var made = new FlacTestFile { Channels = 8, BlockSize = 65_535 };
        var damaged = made.Frame([.. Enumerable.Repeat(new long[65_535], 8)], [new(1)]);
        damaged[^1] ^= 1;
        // Each has 2 bytes more than 1 MiB, so 16 are over the limit already.
        byte[] Damaged(int count) => Join([made.Head(), .. Enumerable.Repeat(damaged, count)]);
        Assert.Equal(15 * 65_535, SoundFileCodec.Decode(Damaged(15)).FrameCount);
        Assert.Contains("without an undamaged frame", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(Damaged(17))).Message);
        // A number that never ends.
        var endless = new Writer().Add(Header(0xFF, 0xF8, 0x10, 0, 0)).Add(8 << 1, 8).Add(0, 10).ToArray();
        Assert.Contains("without an undamaged frame", Assert.Throws<InvalidDataException>(() => Decode([Mono.Head(), endless, junk, new byte[20_000]])).Message);
    }

    [Fact]
    public void FramesThatAreGivenUpHaveALimit()
    {
        // The largest one, of 8 channels, the last of which is of no known kind. Eight of them may be decoded, and as many again for each that is heard.
        var made = new FlacTestFile { Channels = 8, BlockSize = 65_535 };
        long[][] silence = [.. Enumerable.Repeat(new long[65_535], 8)];
        var heard = made.Frame(silence, [new(0)]);
        var lost = made.Frame(silence, [.. Enumerable.Repeat(new Subframe(0), 7), new(2)]);
        byte[][] Lost(int count) => [.. Enumerable.Repeat(lost, count)];
        static string Refusal(params IEnumerable<byte[]> parts) => Assert.Throws<InvalidDataException>(() => Decode(parts)).Message;
        using (var source = new FlacSource(() => new MemoryStream(Join([made.Head(), .. Lost(8), heard, .. Lost(1), heard]))))
        {
            for (var turn = 0; turn < 3; turn++, source.Rewind()) Assert.Equal(2 * 65_535 * 8, All(source, 80_000).Length);
        }
        Assert.Contains("cannot be read", Refusal([made.Head(), .. Lost(9), heard]));
        Assert.Contains("cannot be read", Refusal([made.Head(), .. Lost(8), heard, .. Lost(2), heard]));
        // What was heard before pays for nothing.
        Assert.Contains("cannot be read", Refusal([made.Head(), .. Enumerable.Repeat(heard, 5), .. Lost(9)]));
    }

    private const int FlacBitsLimit = 16 * 1024 * 1024;

    private static short[] Decode(params IEnumerable<byte[]> parts) => SoundFileCodec.Decode(Join(parts)).Samples.ToArray();

    private static void AssertSamples(FlacTestFile made, long[][] samples, byte[] frame)
    {
        // Twice, so that the end of the frame is right too.
        var audio = SoundFileCodec.Decode(Join(made.Head(), frame, frame));
        Assert.Equal((made.Rate, made.Channels), (audio.SampleRate, audio.Channels));
        var expected = Expected(made, samples);
        Assert.Equal([.. expected, .. expected], audio.Samples.ToArray());
    }

    /// <summary>The samples side by side with 16 bits: the highest ones of more, and with 0 behind fewer.</summary>
    private static short[] Expected(FlacTestFile made, long[][] samples) =>
        [.. Enumerable.Range(0, samples[0].Length).SelectMany(index => samples.Select(channel => (short)(made.Bits > 16 ? channel[index] >> made.Bits - 16 : channel[index] << 16 - made.Bits)))];
}
