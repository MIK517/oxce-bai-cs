using Oxce.Formats.Audio;
using Oxce.UnitTests.Engine;
using Xunit;
using static Oxce.UnitTests.Formats.Mp3TestFile;
using static Oxce.UnitTests.Formats.VorbisTestFile;
using static Oxce.UnitTests.Formats.WavePcmSourceTests;

namespace Oxce.UnitTests.Formats;

/// <summary>An OGG Vorbis file in pieces and whole (ADR 0057): its samples, its pages and streams, and what a damaged or a hostile one may do.</summary>
public sealed class VorbisSourceTests
{
    // Twenty long blocks of 256 samples: each packet but the first one gives 128.
    private const int BlockFrames = 128;

    private static readonly VorbisTestFile Mono = new() { Channels = 1, Seed = 7, Residue = 1 };
    private static readonly byte[][] Blocks = Mono.Packets(20, [.. Enumerable.Repeat(true, 20)]);
    private static readonly List<byte[]> Plain = Mono.Pages(Blocks);
    private static readonly short[] PlainSamples = Decode(Plain);

    /// <summary>
    /// The channels, the seed, the kinds of the floor and the residue, whether each channel has its own, the powers of the block lengths; then the frames, the sum of all samples without their signs, and twelve samples from all over the file.
    /// The numbers are those of the reference's libvorbisfile (1.3.5) for the same files.
    /// </summary>
    public static TheoryData<int, int, int, int, bool, int, int, int, long, int[]> Setups => new()
    {
        { 1, 23, 1, 1, false, 6, 8, 1440, 3847935, [406, -10, -170, 1529, -1691, 211, -2, 489, -14267, -7698, 8076, -154] },
        { 2, 5, 1, 2, false, 6, 8, 1728, 3482362, [-123, 4050, 1, -8, -32, 0, 0, -20, 12, -2, 4, 2] },
        { 1, 6, 1, 0, false, 6, 6, 480, 749692, [-1, -5, 347, 32, 1965, 710, -96, 1940, 1609, -706, 6944, -470] },
        { 1, 7, 1, 2, false, 8, 13, 39616, 79109443, [5060, -1199, -2402, 53, 6, -7, -142, -79, 14, 116, -251, -2493] },
        { 2, 15, 1, 0, false, 7, 9, 2880, 25724426, [-5536, -31056, 151, -2549, 494, 217, 0, -213, 0, -16083, -610, -8744] },
        { 3, 7, 1, 2, false, 7, 11, 10080, 75661682, [-3979, 0, -5534, 274, 0, -2206, -1013, -2985, -63, 0, -167, 0] },
        { 6, 9, 1, 1, false, 6, 9, 3056, 21348091, [0, 5, 1001, 1174, 0, 2, 0, 169, -9, 405, 9678, -2294] },
        { 1, 8, 0, 1, false, 6, 8, 1440, 488774, [-34, -690, 1166, 0, 0, 0, 0, -363, 0, -879, 21, -65] },
        { 1, 9, 0, 2, false, 7, 10, 6112, 1797976, [-7, 0, -553, -557, 31, 0, 0, -15, 45, 0, 0, 0] },
        { 1, 17, 0, 0, false, 6, 7, 768, 193610, [0, 801, -76, -318, 670, 459, 0, 0, 0, 0, 48, -468] },
        { 2, 12, 1, 2, true, 8, 11, 10432, 24622986, [0, 3170, 0, -2937, 0, -1772, 0, -2844, 0, 6897, 0, 3452] },
        { 3, 11, 0, 1, true, 6, 9, 2720, 9594932, [-272, 0, 0, 0, 625, 0, 0, -893, 4449, -14154, 91, 0] },
    };

    [Theory]
    [MemberData(nameof(Setups))]
    public void TheSamplesAreThoseOfTheReferencesDecoder(int channels, int seed, int floor, int residue, bool isSplit, int shorter, int longer, int frames, long sum, int[] samples)
    {
        var made = new VorbisTestFile { Channels = channels, Seed = seed, Floor = floor, Residue = residue, IsSplit = isSplit, Blocks = (shorter, longer) };
        var audio = SoundFileCodec.Decode(made.File(made.Packets(16)));
        Assert.Equal((channels, 22_050, frames), (audio.Channels, audio.SampleRate, audio.FrameCount));
        var decoded = audio.Samples.ToArray();
        // The two decoders round in other places.
        for (var index = 0; index < samples.Length; index++) Assert.InRange(decoded[(index + 1L) * decoded.Length / 13], samples[index] - 1, samples[index] + 1);
        Assert.InRange(decoded.Sum(static sample => (long)Math.Abs((int)sample)), sum - sum / 10_000 - 2, sum + sum / 10_000 + 2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThePiecesAreTheSamplesOfTheWholeFileAlsoAfterItStartsAgain(bool seeks)
    {
        var made = new VorbisTestFile { Seed = 5 };
        var file = made.File(made.Packets(100));
        var whole = SoundFileCodec.Decode(file).Samples.ToArray();
        Assert.True(whole.Length > 10_000);
        var opened = new List<Opened>();
        using (var source = Assert.IsType<VorbisSource>(SoundFileCodec.OpenStream(() => Open(file, seeks, opened))))
        {
            Assert.Equal((22_050, 2), (source.SampleRate, source.Channels));
            Assert.Equal(whole, All(source, 1_000));
            Assert.Equal(0, source.Read(new short[2]));
            source.Rewind();
            Assert.Equal(whole, All(source, 7_002));
            // From the middle too, where the decoder still holds a block.
            source.Rewind();
            source.Read(new short[3_002]);
            source.Rewind();
            Assert.Equal(whole, All(source, whole.Length + 2));
        }
        Assert.Equal(seeks ? 2 : 5, opened.Count);
        Assert.All(opened, static stream => Assert.True(stream.Closed));
    }

    [Fact]
    public void ThePacketsReadAheadOfTheFirstPageAreForgottenWhenItStartsAgain()
    {
        var file = Join([.. Plain.Take(2), Page(0, 1_152, 2, Blocks[..10]), Page(4, 2_432, 3, Blocks[10..])]);
        using var source = new VorbisSource(() => new MemoryStream(file));
        Assert.Equal(200, source.Read(new short[200]));
        source.Rewind();
        Assert.Equal(PlainSamples, All(source, 300));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFileCutAnywhereEndsBeforeTheCutPageOrIsRefused(bool seeks)
    {
        var file = Join(Plain.Take(6));
        var ends = Plain.Take(6).Select((_, index) => Plain.Take(index + 1).Sum(static page => page.Length)).ToArray();
        for (var length = 0; length < file.Length; length++)
        {
            var cut = file[..length];
            var opened = new List<Opened>();
            var pages = ends.Count(end => end <= length);
            if (pages < 2)
            {
                Assert.Throws<InvalidDataException>(() => new VorbisSource(() => Open(cut, seeks, opened)));
            }
            else
            {
                using var source = new VorbisSource(() => Open(cut, seeks, opened));
                Assert.Equal(PlainSamples[..(Math.Max(pages - 3, 0) * BlockFrames)], All(source, 100));
            }
            Assert.True(Assert.Single(opened).Closed);
        }
    }

    /// <summary>The position of the first page with sound, which holds ten packets, and that of the last one; then what is left out at the start and how many frames are left.</summary>
    [Theory]
    [InlineData(1_152, 2_432, 0, 2_432)]
    [InlineData(1_102, 2_382, 50, 2_382)]
    [InlineData(652, 1_932, 500, 1_932)]
    [InlineData(-300, 980, 1_152, 1_280)]
    [InlineData(1_102, 2_300, 50, 2_300)] // both ends
    [InlineData(5_000, 6_280, 0, 2_432)] // cut out of a longer one
    [InlineData(5_000, 6_180, 0, 2_332)]
    [InlineData(1_152, 2_382, 0, 2_382)]
    [InlineData(1_152, 1_932, 0, 1_932)]
    [InlineData(1_152, 100, 0, 1_152)]
    [InlineData(1_152, 9_999, 0, 2_432)]
    [InlineData(1_152, -1, 0, 2_432)] // no position
    [InlineData(-1, 2_400, 0, 2_400)]
    [InlineData(long.MinValue, long.MaxValue, 1_152, 1_280)]
    [InlineData(long.MaxValue, long.MinValue, 0, 1_152)]
    public void ThePositionsOfThePagesCutTheStartAndTheEnd(long first, long last, int start, int frames)
    {
        var decoded = Decode([.. Plain.Take(2), Page(0, first, 2, Blocks[..10]), Page(4, last, 3, Blocks[10..])]);
        Assert.Equal(PlainSamples[start..(start + frames)], decoded);
    }

    [Fact]
    public void ThePositionOfAnOnlyPageCutsTheEnd()
    {
        Assert.Equal(PlainSamples[..2_000], Decode([.. Plain.Take(2), Page(4, 2_000, 2, Blocks)]));
        // One that does not say to be the last cuts the start.
        Assert.Equal(PlainSamples[432..], Decode([.. Plain.Take(2), Page(0, 2_000, 2, Blocks)]));
        // Nor does such a one cut the end behind another page.
        Assert.Equal(PlainSamples, Decode([.. Plain.Take(2), Page(0, 1_152, 2, Blocks[..10]), Page(0, 2_382, 3, Blocks[10..])]));
    }

    [Fact]
    public void APacketMayLieOnSeveralPages()
    {
        var packet = Join(Blocks[5], new byte[1_200]);
        byte[][] start = [.. Plain.Take(2), Page(0, 512, 2, [.. Blocks[..5], packet[..510]], isOpen: true)];
        var end = Page(5, 2_432, 4, [packet[765..], .. Blocks[6..]]);
        var middle = Page(1, -1, 3, [packet[510..765]], isOpen: true);
        Assert.Equal(PlainSamples, Decode([.. start, middle, end]));
        // One page of it lost, and the packet is; the blocks on both sides of it lie over each other then.
        var without = Decode([.. Plain.Take(2), Page(0, 512, 2, Blocks[..5]), Page(4, 2_304, 3, Blocks[6..])]);
        Assert.Equal(PlainSamples.Length - BlockFrames, without.Length);
        Assert.Equal(without, Decode([.. start, end]));
        // The rest of a packet that never began, and one that does not go on.
        Assert.Equal(without, Decode([.. Plain.Take(2), Page(0, 512, 2, Blocks[..5]), Page(5, 2_304, 3, Blocks[5..])]));
        Assert.Equal(without, Decode([.. start, Page(4, 2_304, 3, Blocks[6..])]));
    }

    [Fact]
    public void ADamagedPageIsMissingAndWhatIsNoPageIsPassedOver()
    {
        var damaged = Plain[8].ToArray();
        damaged[^1] ^= 1;
        var lost = Decode([.. Plain.Take(8), .. Plain.Skip(9)]);
        Assert.Equal(PlainSamples.Length - BlockFrames, lost.Length);
        Assert.Equal(PlainSamples[..(5 * BlockFrames)], lost[..(5 * BlockFrames)]);
        Assert.Equal(PlainSamples[(8 * BlockFrames)..], lost[(7 * BlockFrames)..]);
        Assert.Equal(lost, Decode([.. Plain.Take(8), damaged, .. Plain.Skip(9)]));
        // The pages behind it still tell where the sound is, so that the last one cuts the end as before.
        Assert.Equal(lost[..^50], Decode([.. Plain.Take(8), .. Plain.Skip(9).SkipLast(1), Page(4, 2_382, 21, Blocks[^1..])]));
        // Bytes that look like a page, also one of an unknown version.
        var other = Page(0, 768, 8, [Blocks[6]], version: 1);
        Assert.Equal(PlainSamples, Decode([.. Plain.Take(8), "OggOOggS"u8.ToArray(), other, new byte[3_000], .. Plain.Skip(8)]));

        // The number is of those in a row.
        var junk = new byte[96 * 1024];
        Assert.Equal(PlainSamples, Decode([.. Plain.Take(8), junk, Plain[8], junk, .. Plain.Skip(9)]));
        Assert.Contains("without an undamaged page", Assert.Throws<InvalidDataException>(() => Decode([.. Plain.Take(8), junk, [0], .. Plain.Skip(8)])).Message);
    }

    [Fact]
    public void DamagedPagesHaveALimit()
    {
        // Pages of the largest size, 65,307 bytes, with another page after each, which pays for 16 times its size. 1 MiB may be damaged.
        var damaged = Page(0, 0, 0, [new byte[255 * 255]], isOpen: true);
        damaged[^1] = 1;
        byte[] File(int count, byte[] between) => Join([.. Plain.Take(8), .. Enumerable.Repeat(damaged, count).SelectMany(page => new[] { page, between }), .. Plain.Skip(8)]);
        var (small, large) = (Page(0, 0, 0, [], stream: 5), Page(0, 0, 0, [new byte[5_000]], stream: 5));
        Assert.Equal((27, PlainSamples.Length), (small.Length, SoundFileCodec.Decode(File(16, small)).FrameCount));
        static string Refusal(byte[] file) => Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(file)).Message;
        Assert.Contains("damaged pages of more than", Refusal(File(17, small)));
        Assert.Equal(PlainSamples.Length, SoundFileCodec.Decode(File(40, large)).FrameCount);
        // No page pays for what comes later.
        Assert.Contains("damaged pages of more than", Refusal(Join([.. Enumerable.Repeat(large, 10), File(17, small)])));
        // It holds over the streams of a file, and again when it starts again.
        Assert.Contains("damaged pages of more than", Refusal(Join(File(9, small), File(9, small))));
        using var source = new VorbisSource(() => new MemoryStream(File(16, small)));
        for (var turn = 0; turn < 3; turn++, source.Rewind()) Assert.Equal(PlainSamples, All(source, 1_000));
        // Heads of large pages that lie in each other: some hundred bytes tell of a megabyte.
        var head = new byte[27];
        Array.Fill(head, (byte)255);
        "OggS\0"u8.CopyTo(head);
        Assert.Contains("damaged pages of more than", Refusal(Join([.. Plain.Take(8), .. Enumerable.Repeat(head, 40), new byte[70_000], .. Plain.Skip(8)])));
    }

    /// <summary>An archive's entry of some MiB could be gigabytes of them, which one read would sum up.</summary>
    [Fact]
    public void PagesWithoutAPacketOfTheSoundHaveALimit()
    {
        var other = Page(0, 0, 0, [new byte[255 * 255 - 1]], stream: 5);
        var fit = OggPackets.MaximumIdleBytes / other.Length;
        VorbisSource Made(int first, int second, int behind = 0) => new(() => new JoinedStream([.. Plain.Take(8), .. Enumerable.Repeat(other, first), Plain[8], .. Enumerable.Repeat(other, second), .. Plain.Skip(9), .. Enumerable.Repeat(other, behind)]));
        // Each packet of the sound begins the count anew.
        using (var source = Made(fit, 100)) Assert.Equal(PlainSamples, All(source, 1_000));
        using (var source = Made(fit + 1, 0)) Assert.Contains("without a packet", Assert.Throws<InvalidDataException>(() => All(source, 10_000)).Message);
        using (var source = Made(0, 0, fit + 1)) Assert.Contains("without a packet", Assert.Throws<InvalidDataException>(() => All(source, 10_000)).Message);
    }

    [Fact]
    public void WhatIsDecodedWithoutSoundHasALimit()
    {
        // Silent blocks of 4,096 lines, of which 64 may be decoded without a sample. The start of a stream counts as one.
        var made = new VorbisTestFile { Channels = 1, Blocks = (6, 13) };
        var headers = made.Headers();
        byte[] block = [0b1110];
        byte[][] start = [Page(2, 0, 0, [headers[0]]), Page(0, 0, 1, headers[1..])];
        static string Refusal(params IEnumerable<byte[]> pages) => Assert.Throws<InvalidDataException>(() => Decode(pages)).Message;

        // Pages that say to be the last one, whose position cuts all of the block away, or all but a sample.
        byte[][] Cut(int count, int frames = 0) => [.. start, .. Enumerable.Range(0, count).Select(index => Page(4, index * frames, 2 + index, [block])), Page(0, -1, 2 + count, [block])];
        Assert.Equal(4_096, Decode(Cut(62)).Length);
        Assert.Contains("lines without sound", Refusal(Cut(63)));
        Assert.Contains("lines without sound", Refusal(Cut(80, frames: 1)));
        // Streams behind each other without a block, and with some that are cut.
        IEnumerable<byte[]> Streams(int count) => [.. Enumerable.Repeat(start, count).SelectMany(static pages => pages), .. start, Page(0, -1, 2, [block, block])];
        Assert.Equal(4_096, Decode(Streams(61)).Length);
        Assert.Contains("lines without sound", Refusal(Streams(62)));
        Assert.Contains("lines without sound", Refusal([.. Cut(40).SkipLast(1), .. Cut(40)]));
        // Packets without a block are a line each, so that 979 pages of 255 fit beside the stream and two blocks.
        byte[][] Empty(int pages) => [.. start, Page(0, -1, 2, [block]), .. Enumerable.Range(0, pages).Select(static index => Page(0, -1, 3 + index, [.. Enumerable.Repeat<byte[]>([], 255)])), Page(0, -1, 3 + pages, [block])];
        Assert.Equal(4_096, Decode(Empty(979)).Length);
        Assert.Contains("lines without sound", Refusal(Empty(980)));
        // Those that are heard pay for themselves, a frame for two lines: with one, each of these streams would leave 256 of its 2,688.
        Assert.Equal(1_100 * PlainSamples.Length, Decode(Enumerable.Repeat(Plain, 1_100).SelectMany(static pages => pages)).Length);

        // But not for what comes later.
        Assert.Contains("lines without sound", Refusal([.. start, Page(0, -1, 2, [.. Enumerable.Repeat(block, 100)]), .. Enumerable.Range(0, 65).Select(index => Page(4, 0, 3 + index, [block]))]));

        // The limit is there again when the file starts again, and what was played once is played again.
        using var source = new VorbisSource(() => new MemoryStream(Join(Cut(40))));
        for (var turn = 0; turn < 4; turn++, source.Rewind()) Assert.Equal(4_096, All(source, 1_000).Length);
        using var refused = new VorbisSource(() => new MemoryStream(Join(Cut(63))));
        for (var turn = 0; turn < 2; turn++, refused.Rewind()) Assert.Throws<InvalidDataException>(() => refused.Read(new short[1]));
    }

    [Theory]
    [InlineData("entries", 1 << 18, 1)]
    [InlineData("numbers", 1 << 16, 16)]
    public void TheCodebooksOfAllStreamsHaveALimitThatSoundPaysFor(string name, int entries, int dimensions)
    {
        // A quarter of the limit for each stream, and a little more.
        var book = new Book([.. Enumerable.Repeat(int.Log2(entries), entries)], dimensions, dimensions > 1 ? 1 : 0, false, [1, 2], IsOrdered: true);
        var made = new VorbisTestFile { Channels = 1, Blocks = (6, 13), Change = (index, item) => index == 6 ? book : item };
        var headers = made.Headers();
        // Silent blocks, each of which but the first gives 4,096 frames.
        VorbisSource Open(params int[] blocks)
        {
            var file = Join(blocks.SelectMany(count => new[] { Page(2, 0, 0, [headers[0]]), Page(0, 0, 1, headers[1..]), Page(0, -1, 2, [.. Enumerable.Repeat<byte[]>([0b1110], count)]) }));
            return new(() => new MemoryStream(file));
        }
        using (var three = Open(1, 1, 1))
        {
            for (var turn = 0; turn < 3; turn++, three.Rewind()) Assert.Empty(All(three, 5_000));
        }
        using (var four = Open(1, 1, 1, 1)) Assert.Contains(name, Assert.Throws<InvalidDataException>(() => All(four, 5_000)).Message);
        // A long sound pays for the streams before it, and not for those behind it.
        using (var behind = Open(250, 1, 1, 1, 1)) Assert.Contains(name, Assert.Throws<InvalidDataException>(() => All(behind, 100_000)).Message);
        using var heard = Open(70, 70, 70, 70, 70, 70);
        Assert.Equal(6 * 69 * 4_096, All(heard, 100_000).Length);
        heard.Rewind();
        Assert.Equal(6 * 69 * 4_096, All(heard, 100_000).Length);
    }

    [Fact]
    public void PacketsWithoutSoundLeaveNoGap()
    {
        // Empty ones and a header.
        Assert.Equal(PlainSamples, Decode([.. Plain.Take(2), Page(0, 1_152, 2, [[], .. Blocks[..5], [], Mono.Headers()[1], .. Blocks[5..10]]), Page(4, 2_432, 3, Blocks[10..])]));
        // Nor do they count where the page's position cuts the start.
        Assert.Equal(PlainSamples[50..], Decode([.. Plain.Take(2), Page(0, 1_102, 2, [[], .. Blocks[..5], [], Mono.Headers()[1], .. Blocks[5..10]]), Page(4, 2_382, 3, Blocks[10..])]));
    }

    [Fact]
    public void APacketOfAModeThatIsNotThereIsPassedOver()
    {
        var made = new VorbisTestFile { Modes = 3 };
        var packets = made.Packets(6);
        var headers = made.Headers();
        byte[][] start = [Page(2, 0, 0, [headers[0]]), Page(0, 0, 1, headers[1..])];
        var plain = Decode([.. start, Page(0, -1, 2, packets)]);
        // The fourth mode, and a packet that ends in the number of its mode.
        Assert.Equal(plain, Decode([.. start, Page(0, -1, 2, [.. packets[..3], new Bits().Add(0, 1).Add(3, 2).Add(-1, 60).ToArray(), .. packets[3..]])]));
        Assert.NotEmpty(plain);
    }

    [Fact]
    public void ALongBlockThatEndsBeforeItsNeighboursIsPassedOver()
    {
        // The number of 33 modes has 6 bits, so that a packet of one byte has one bit left for the two.
        var made = new VorbisTestFile { Modes = 33 };
        var packets = made.Packets(6);
        var headers = made.Headers();
        byte[][] start = [Page(2, 0, 0, [headers[0]]), Page(0, 0, 1, headers[1..])];
        var plain = Decode([.. start, Page(0, -1, 2, packets)]);
        Assert.NotEmpty(plain);
        Assert.Equal(plain, Decode([.. start, Page(0, -1, 2, [.. packets[..3], [0b10], .. packets[3..]])]));
    }

    [Fact]
    public void StreamsBehindEachOtherAreOneTrackAndThoseBesideItArePassedOver()
    {
        var other = new VorbisTestFile { Channels = 1, Seed = 11, Residue = 1 };
        var pages = other.Pages(other.Packets(20), stream: 99);
        short[] both = [.. PlainSamples, .. Decode(pages)];
        Assert.NotEqual(PlainSamples.Length, both.Length);
        Assert.Equal(both, Decode([.. Plain, .. pages]));
        // The same number again, and a first part whose end is cut.
        Assert.Equal([.. PlainSamples, .. PlainSamples], Decode([.. Plain, .. Plain]));
        Assert.Equal([.. PlainSamples[..^BlockFrames], .. both[PlainSamples.Length..]], Decode([.. Plain.SkipLast(1), .. pages]));

        var begin = Page(2, 0, 0, [[1, 2, 3]], 5);
        var picture = Page(0, 9, 1, [[4, 4]], 5);
        Assert.Equal(both, Decode([begin, Plain[0], Page(2, 0, 0, [[9]], 6), Plain[1], picture, .. Plain.Skip(2).Take(5), picture, .. Plain.Skip(7), begin, picture, .. pages, begin, picture]));
        // Streams without a sound between them take nothing of the others.
        byte[][] silent = [.. pages.Take(2)];
        Assert.Equal(both, Decode([.. silent, .. Plain, .. silent, .. silent, .. pages, .. silent]));
        // The second part too may begin with two streams side by side.
        Assert.Equal(both, Decode([.. Plain, pages[0], begin, pages[1], picture, .. pages.Skip(2)]));
        Assert.Contains("no Vorbis stream", Assert.Throws<InvalidDataException>(() => Decode([begin, picture])).Message);
    }

    [Theory]
    [InlineData(2, 22_050)]
    [InlineData(1, 44_100)]
    public void AStreamOfAnotherFormatEndsTheTrack(int channels, int rate)
    {
        var other = new VorbisTestFile { Channels = channels, Rate = rate };
        var file = Join([.. Plain, .. other.Pages(other.Packets(3), stream: 99)]);
        using (var source = new VorbisSource(() => new MemoryStream(file)))
        {
            Assert.Equal(PlainSamples.Length, source.Read(new short[PlainSamples.Length]));
            Assert.Contains("goes on with", Assert.Throws<InvalidDataException>(() => source.Read(new short[1])).Message);
        }
        var files = new Queue<byte[]>([Join(Plain), other.File(other.Packets(3))]);
        using var changed = new VorbisSource(() => Open(files.Dequeue(), false, []));
        Assert.Contains("goes on with", Assert.Throws<InvalidDataException>(changed.Rewind).Message);
    }

    public static TheoryData<string, int, int[]?, int, int> Books => new()
    {
        // The words of the refusal; the book, its code lengths if they change, its dimensions and its kind.
        { "more codes than fit", 0, [1, 2, 2, 2], 2, 0 },
        { "does not use all", 0, [1, 2, 3], 2, 0 },
        { "does not use all", 6, [0, 0, 2, 0], 3, 0 },
        { "no entries", 6, [], 3, 0 },
        { "no dimensions", 6, null, 0, 0 },
        { "unknown kind 3", 6, null, 3, 3 },
        { "residue uses a codebook without vectors", 1, null, 4, 0 },
        { "too few entries for its classes", 0, null, 3, 0 },
        { "floor uses a codebook without vectors", 7, null, 2, 0 },
    };

    [Theory]
    [MemberData(nameof(Books))]
    public void ADamagedCodebookIsRefused(string message, int book, int[]? lengths, int dimensions, int kind)
    {
        var made = new VorbisTestFile { Change = (index, item) => index == book ? item with { Lengths = lengths ?? item.Lengths, Dimensions = dimensions, Kind = kind } : item };
        var file = made.File(made.Packets(3));
        WithinLimit.Run(() => Assert.Contains(message, Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(file)).Message), "The codebook is never read to its end.");
    }

    [Fact]
    public void AListOfCodeLengthsThatIsCutEnds()
    {
        // Behind the packet's end there are no entries of any length.
        var file = Join(Plain[0], Page(0, 0, 1, [Comments, new Bits().Add([5, .. "vorbis"u8]).Add(0, 8).Add(0x564342, 24).Add(1, 16).Add(9, 24).Add(1, 1).Add(3, 5).ToArray()]));
        WithinLimit.Run(() => Assert.Contains("code lengths", Assert.Throws<InvalidDataException>(() => new VorbisSource(() => new MemoryStream(file))).Message), "The list never ends.");
    }

    [Fact]
    public void ASilentChannelHasNoResidue()
    {
        // Three channels that know nothing of each other, the second one often silent, so that the third one's bits follow at once. The sums are those of the reference's decoder.
        var made = new VorbisTestFile { Channels = 3, Seed = 19, Floor = 0, Residue = 1, IsSplit = true, IsCoupled = false };
        AssertSums([467_474, 35_606, 380_073], made.File(made.Packets(16)));
    }

    /// <summary>The kinds of the floor and the residue, the bits of the loudness, the dimensions of the classes' book, the seed; then the sum of each channel by the reference's decoder.</summary>
    public static TheoryData<int, int, int, int, int, long[]> Sums => new()
    {
        // A silent channel beside a heard one in the same group.
        { 1, 1, 6, 2, 4, [367, 812_784, 59_634] },
        { 1, 0, 6, 2, 4, [352, 861_905, 70_711] },
        // The book has entries that stand for no classes, which end the packet.
        { 1, 1, 6, 1, 10, [125_037] },
        // The loudness of a floor of kind 0, which is no longer than 32 bits.
        { 0, 1, 6, 2, 5, [737_630] },
        { 0, 1, 30, 2, 5, [737_630] },
        { 0, 1, 36, 2, 5, [0] },
    };

    [Theory]
    [MemberData(nameof(Sums))]
    public void WhatEndsAPacketOrIsLeftOutIsThatOfTheReferencesDecoder(int floor, int residue, int loudness, int dimensions, int seed, long[] sums)
    {
        var made = new VorbisTestFile { Channels = sums.Length, Seed = seed, Floor = floor, Residue = residue, IsCoupled = false, AmplitudeBits = loudness, Change = (index, item) => index == 0 ? item with { Dimensions = dimensions } : item };
        AssertSums(sums, made.File(made.Packets(16)));
    }

    [Fact]
    public void AResidueWithoutBooksHasNoBitsInThePacket()
    {
        // Of three channels for themselves, so that what follows it would be read from other bits.
        var made = new VorbisTestFile { Channels = 3, Seed = 4, Floor = 0, Residue = 1, IsSplit = true, IsCoupled = false, EmptyResidue = 1 };
        AssertSums([0, 26_010, 232_933], made.File(made.Packets(16)));
    }

    [Fact]
    public void AFloorHasItsLimits()
    {
        foreach (var filter in new[] { (0, 22_050, 64), (9, 0, 64), (9, 22_050, 0) })
        {
            var made = new VorbisTestFile { Filter = filter };
            Assert.Contains("no order, rate or steps", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(made.File(made.Packets(3)))).Message);
        }
        // Three points for each partition, and the two ends.
        var most = new VorbisTestFile { Partitions = new int[21] };
        Assert.NotEqual(0, SoundFileCodec.Decode(most.File(most.Packets(3))).FrameCount);
        var more = new VorbisTestFile { Partitions = new int[22] };
        Assert.Contains("more than 65 points", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(more.File(more.Packets(3)))).Message);
    }

    [Fact]
    public void AFloorGoesOnBehindItsLastPointAndStaysInItsRange()
    {
        // The last point is the 32nd of 128 lines; the sum is that of the reference's decoder.
        var made = new VorbisTestFile { Channels = 1, Seed = 23, Residue = 1, LastPoint = 5 };
        var sum = SoundFileCodec.Decode(made.File(made.Packets(16))).Samples.ToArray().Sum(static sample => (long)Math.Abs((int)sample));
        Assert.InRange(sum, 8_142_345 - 1_440, 8_142_345 + 1_440);
        // Heights beyond the range: at both ends, where it has 86 steps and the packet 7 bits, and between them, of up to 255 where it has 128 or 86. The points between are reckoned with them, and what is drawn is limited.
        foreach (var (seed, first, last, loudness) in new[] { (10, 120, 20, 4_026_540), (38, 20, 120, 111_932) })
        {
            var ends = new VorbisTestFile { Channels = 1, Seed = seed, Residue = 1, Ends = (first, last) };
            AssertSums([loudness], ends.File(ends.Packets(16)));
        }
        // Without a point between them.
        var line = new VorbisTestFile { Channels = 1, Seed = 10, Residue = 1, Partitions = [], Ends = (20, 60) };
        AssertSums([68_747], line.File(line.Packets(16)));
        foreach (var (seed, sums) in new (int, long[])[] { (33, [14_750_641, 2_908_327]), (10, [17_834_198, 15_170_668]) })
        {
            var between = new VorbisTestFile { Seed = seed, Change = static (index, item) => index == 4 ? item with { Lengths = [.. Enumerable.Repeat(8, 256)] } : item };
            AssertSums(sums, between.File(between.Packets(16)));
        }
    }

    [Fact]
    public void ACodebookWithoutCodesEndsThePacketThatAsksForIt()
    {
        // The heights of the floor, so that no channel has any.
        var made = new VorbisTestFile { Channels = 1, Change = static (index, item) => index == 4 ? item with { Lengths = [0, 0] } : item };
        Assert.All(SoundFileCodec.Decode(made.File(made.Packets(9))).Samples.ToArray(), static sample => Assert.Equal(0, sample));
    }

    [Fact]
    public void ADamagedFirstHeaderIsRefused()
    {
        static string Refusal(VorbisTestFile made, int version = 0, Func<byte[], byte[]>? change = null)
        {
            var header = made.Identification(version);
            return Assert.Throws<InvalidDataException>(() => Decode([Page(2, 0, 0, [change?.Invoke(header) ?? header]), .. Plain.Skip(1)])).Message;
        }
        Assert.Contains("unknown version 1", Refusal(Mono, 1));
        foreach (var made in new VorbisTestFile[] { new() { Channels = 0 }, new() { Channels = 9 }, new() { Rate = 0 }, new() { Rate = PcmAudioSource.MaximumSampleRate + 1 }, new() { Rate = -1 } })
            Assert.Contains("outside supported bounds", Refusal(made));
        foreach (var blocks in new[] { (5, 8), (8, 14), (9, 8) }) Assert.Contains("blocks of a length", Refusal(new() { Blocks = blocks }));
        Assert.Contains("damaged", Refusal(Mono, change: static header => header[..^1]));
        // The bounds themselves are none.
        var largest = new VorbisTestFile { Channels = PcmAudioSource.MaximumChannels, Rate = PcmAudioSource.MaximumSampleRate, Blocks = (6, 13) };
        Assert.Equal((8, 384_000), SoundFileCodec.Decode(largest.File(largest.Packets(3))) is var audio ? (audio.Channels, audio.SampleRate) : default);
    }

    [Fact]
    public void TheHeadersHaveToBeThereWhole() => WithinLimit.Run(TheHeadersHaveToBeThereWholeHere, "A cut header holds its thread.");

    private static void TheHeadersHaveToBeThereWholeHere()
    {
        var headers = Mono.Headers();
        static void Refused(string message, params byte[][] packets) =>
            Assert.Contains(message, Assert.Throws<InvalidDataException>(() => Decode([Page(2, 0, 0, [packets[0]]), Page(0, 0, 1, packets[1..]), .. Plain.Skip(2)])).Message);
        Refused("header of the Vorbis file is missing", headers[0], headers[2], headers[1]);
        Refused("header of the Vorbis file is missing", headers[0], headers[1]);
        Refused("header of the Vorbis file is missing", headers[0], [3, 1, 2], headers[2]);
        Assert.Contains("ends in its headers", Assert.Throws<InvalidDataException>(() => Decode(Plain.Take(1))).Message);
        Assert.Contains("no samples", Assert.Throws<InvalidDataException>(() => Decode(Plain.Take(3))).Message);
        // Cut anywhere, the last one is refused, and never asks for more bytes than there are.
        for (var length = 0; length < headers[2].Length; length++) Refused("", headers[0], headers[1], headers[2][..length]);
    }

    [Fact]
    public void WhateverIsInTheFileItIsDecodedOrRefused() => WithinLimit.Run(WhateverIsInTheFileItIsDecodedOrRefusedHere, "A file holds its thread.");

    private static void WhateverIsInTheFileItIsDecodedOrRefusedHere()
    {
        // One bit of the setup is another, or some of the packets are; a fixed seed, so that it is the same each time.
        var random = new Random(8_505);
        var (decoded, refused) = (0, new HashSet<string>());
        for (var round = 0; round < 3_000; round++)
        {
            var made = new VorbisTestFile { Channels = 1 + round % 3, Seed = round % 16, Floor = round / 2 % 2, Residue = round % 3, IsSplit = round % 5 == 0 };
            var headers = made.Headers();
            var packets = made.Packets(5);
            var target = round % 4 == 0 ? packets[random.Next(5)] : headers[2];
            target[random.Next(round % 4 == 0 ? 0 : 7, target.Length)] ^= (byte)(1 << random.Next(8));
            var file = Join(Page(2, 0, 0, [headers[0]]), Page(0, 0, 1, headers[1..]), Page(0, 0, 2, packets), Page(4, 100_000, 3, packets));
            try
            {
                using var source = new VorbisSource(() => new MemoryStream(file));
                var first = All(source, 3_000);
                decoded += first.Length / source.Channels;
                source.Rewind();
                Assert.Equal(first, All(source, 3_000));
            }
            catch (InvalidDataException error)
            {
                refused.Add(error.Message);
            }
        }
        Assert.True(decoded > 100_000 && refused.Count > 10, $"{decoded}, {string.Join(' ', refused)}");
    }

    /// <summary>
    /// Every bit of a setup changed once. How many of them are refused pins each check of a header; one that is no longer made shows as another number or as another exception.
    /// </summary>
    [Theory]
    [InlineData(1, 0, false, 2_436)]
    [InlineData(2, 1, false, 2_453)]
    [InlineData(3, 2, true, 2_490)]
    public void ASetupWithOneOtherBitIsDecodedOrRefused(int channels, int seed, bool isSplit, int refusals) => WithinLimit.Run(() => ASetupWithOneOtherBitIsDecodedOrRefusedHere(channels, seed, isSplit, refusals), "A file holds its thread.");

    private static void ASetupWithOneOtherBitIsDecodedOrRefusedHere(int channels, int seed, bool isSplit, int refusals)
    {
        var made = new VorbisTestFile { Channels = channels, Seed = seed, Floor = seed % 2, IsSplit = isSplit };
        var (headers, packets, refused) = (made.Headers(), made.Packets(4), 0);
        var setup = headers[2];
        for (var bit = 0; bit < 8 * setup.Length; bit++)
        {
            setup[bit / 8] ^= (byte)(1 << bit % 8);
            var file = Join(Page(2, 0, 0, [headers[0]]), Page(0, 0, 1, headers[1..]), Page(4, 100_000, 2, packets));
            try
            {
                using var source = new VorbisSource(() => new MemoryStream(file));
                All(source, 3_000);
            }
            catch (InvalidDataException)
            {
                refused++;
            }
            setup[bit / 8] ^= (byte)(1 << bit % 8);
        }
        Assert.Equal(refusals, refused);
    }

    [Fact]
    public void NoHeaderAsksForMoreThanItsLimit() => WithinLimit.Run(NoHeaderAsksForMoreThanItsLimitHere, "A file holds its thread.");

    private static void NoHeaderAsksForMoreThanItsLimitHere()
    {
        static Bits Setup(int books) => new Bits().Add([5, .. "vorbis"u8]).Add(books - 1, 8);
        static Bits Ordered(Bits bits, int entries, int dimensions)
        {
            // All entries have a length of 24 or 32, told by one number.
            var width = 32 - int.LeadingZeroCount(entries);
            return bits.Add(0x564342, 24).Add(dimensions, 16).Add(entries, 24).Add(1, 1).Add(int.Log2(entries) - 1, 5).Add(entries, width);
        }
        static (string Message, long Bytes) Refusal(Bits setup)
        {
            var file = Join(Plain[0], Page(0, 0, 1, [Comments, setup.ToArray()]));
            // The tables that every file has.
            Assert.Throws<InvalidDataException>(() => new VorbisSource(() => new MemoryStream(file)));
            var before = GC.GetAllocatedBytesForCurrentThread();
            var message = Assert.Throws<InvalidDataException>(() => new VorbisSource(() => new MemoryStream(file))).Message;
            return (message, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        const int entries = 1 << 20;
        // A few bytes that tell of 16 million entries, and of a second book that is one too much.
        var most = Refusal(Ordered(Setup(1), 1 << 23, 1));
        Assert.Contains($"more than {entries} entries", most.Message);
        Assert.InRange(most.Bytes, 0, 1 << 20);
        Assert.Contains($"more than {entries} entries", Refusal(Ordered(Ordered(Setup(2), entries, 1).Add(0, 4), 1, 1)).Message);
        // Numbers: as many as there may be, and more, both of a kind that needs few bits for them.
        static Bits Numbers(int dimensions) => Ordered(Setup(1), 1 << 16, dimensions).Add(1, 4).Add(0, 32).Add(0, 32).Add(0, 4).Add(0, 1).Add(0, 64);
        Assert.Contains("numbers", Refusal(Numbers(65)).Message);
        Assert.DoesNotContain("numbers", Refusal(Numbers(64)).Message);
        // Lengths and numbers that the file does not have.
        var cut = Refusal(Setup(1).Add(0x564342, 24).Add(1, 16).Add(entries, 24).Add(0, 2).Add(0, 100));
        Assert.Contains("codebook is cut", cut.Message);
        Assert.InRange(cut.Bytes, 0, 1 << 20);
        // The codes of the entries take a part of what the numbers would.
        cut = Refusal(Ordered(Setup(1), 1 << 16, 32).Add(2, 4).Add(0, 73));
        Assert.Contains("codebook is cut", cut.Message);
        Assert.InRange(cut.Bytes, 0, 1 << 22);
    }

    [Fact]
    public void ALongPacketIsHeldUpToALimit()
    {
        // Comments with a picture, on pages of the largest size.
        List<byte[]> Tagged(int bytes)
        {
            var (comments, pages) = (Join(Comments, new byte[bytes - Comments.Length]), new List<byte[]> { Plain[0] });
            const int whole = 255 * 255;
            for (var start = 0; start < bytes; start += whole)
            {
                var isLast = bytes - start < whole;
                pages.Add(Page(start > 0 ? 1 : 0, isLast ? 0 : -1, pages.Count, isLast ? [comments[start..], Mono.Setup()] : [comments[start..(start + whole)]], isOpen: !isLast));
            }
            pages.AddRange(Blocks.Select((block, index) => Page(0, index * BlockFrames, pages.Count + index, [block])).ToArray());
            return pages;
        }
        const int limit = 16 * 1024 * 1024;
        Assert.Equal(PlainSamples, Decode(Tagged(limit)));
        Assert.Contains("a packet of more than", Assert.Throws<InvalidDataException>(() => Decode(Tagged(limit + 1))).Message);
    }

    [Fact]
    public void ASoundIsNoLongerThanItMayBe()
    {
        Assert.Equal(PlainSamples.Length, SoundFileCodec.Decode(Join(Plain), PlainSamples.Length).FrameCount);
        Assert.Contains("longer", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(Join(Plain), PlainSamples.Length - 1)).Message);
    }

    /// <summary>The samples of each channel without their signs.</summary>
    private static void AssertSums(long[] sums, byte[] file)
    {
        var samples = SoundFileCodec.Decode(file).Samples.ToArray();
        for (var channel = 0; channel < sums.Length; channel++)
            Assert.InRange(samples.Where((_, index) => index % sums.Length == channel).Sum(static sample => (long)Math.Abs((int)sample)), sums[channel] - 100, sums[channel] + 100);
    }

    private static short[] Decode(IEnumerable<byte[]> pages) => SoundFileCodec.Decode(Join(pages)).Samples.ToArray();
}
