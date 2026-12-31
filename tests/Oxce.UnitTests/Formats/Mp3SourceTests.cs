using Oxce.Formats.Audio;
using Xunit;
using static Oxce.UnitTests.Formats.Mp3TestFile;
using static Oxce.UnitTests.Formats.WavePcmSourceTests;

namespace Oxce.UnitTests.Formats;

/// <summary>An MP3 file in pieces and whole (ADR 0057): its frames, its tags, and what a damaged or a hostile one may do.</summary>
public sealed class Mp3SourceTests
{
    /// <summary>The header, the bytes of the frame, its rate, channels and sample frames.</summary>
    public static TheoryData<uint, int, int, int, int> Frames => new()
    {
        // Layer III of each version, with padding and with a checksum.
        { 0xFFFB50C0, 208, 44_100, 1, 1_152 },
        { 0xFFFB5240, 209, 44_100, 2, 1_152 },
        { 0xFFFA94C0, 384, 48_000, 1, 1_152 },
        { 0xFFF35480, 120, 24_000, 2, 576 },
        // Shorter than the notes of an encoder would be.
        { 0xFFF314C0, 24, 24_000, 1, 576 },
        { 0xFFF31440, 24, 24_000, 2, 576 },
        { 0xFFE388C0, 576, 8_000, 1, 576 },
        // Layer II and I.
        { 0xFFFD8840, 576, 32_000, 2, 1_152 },
        { 0xFFF5E8C0, 1_440, 16_000, 1, 1_152 },
        { 0xFFFF6840, 288, 32_000, 2, 384 },
        { 0xFFF76AC0, 292, 16_000, 1, 384 },
    };

    [Theory]
    [MemberData(nameof(Frames))]
    public void AFrameOfEachVersionAndLayerHasItsLengthRateAndSamples(uint header, int length, int rate, int channels, int samples)
    {
        var file = Join(Enumerable.Repeat(Silence(header, length), 5));
        var audio = SoundFileCodec.Decode(file);
        Assert.Equal((rate, channels, 5 * samples), (audio.SampleRate, audio.Channels, audio.FrameCount));
        Assert.Equal(new short[audio.Samples.Length], audio.Samples.ToArray());
        // One byte more or less and no frame follows the first one, which leaves the last one or none.
        Assert.Equal(samples, SoundFileCodec.Decode(Join(Enumerable.Repeat(Silence(header, length + 1), 2))).FrameCount);
        Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(Join(Enumerable.Repeat(Silence(header, length - 1), 2))));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThePiecesAreTheSamplesOfTheWholeFileAlsoAfterItStartsAgain(bool seeks)
    {
        var file = Join([Tag(40_000), .. Tones(12)]);
        var whole = SoundFileCodec.Decode(file).Samples.ToArray();
        Assert.Equal(12 * ToneSamples, whole.Length);
        Assert.True(whole.Max(static sample => Math.Abs((int)sample)) > 100);
        var opened = new List<Opened>();
        using (var source = Assert.IsType<Mp3Source>(SoundFileCodec.OpenStream(() => Open(file, seeks, opened))))
        {
            Assert.Equal((44_100, 1), (source.SampleRate, source.Channels));
            Assert.Equal(whole, All(source, 1_000));
            Assert.Equal(0, source.Read(new short[1]));
            source.Rewind();
            Assert.Equal(whole, All(source, 7_001));
            // From the middle too, where the decoder still holds the end of the last frame.
            source.Rewind();
            source.Read(new short[3_000]);
            source.Rewind();
            Assert.Equal(whole, All(source, whole.Length + 1));
        }
        Assert.Equal(seeks ? 2 : 5, opened.Count);
        Assert.All(opened, static stream => Assert.True(stream.Closed));
    }

    [Fact]
    public void ALouderFrameIsLouderAndTheLoudestIsCut()
    {
        var quiet = SoundFileCodec.Decode(Join(Tones(4, gain: 190))).Samples.ToArray();
        var loud = SoundFileCodec.Decode(Join(Tones(4, gain: 194))).Samples.ToArray();
        for (var index = 0; index < quiet.Length; index++) Assert.InRange(loud[index], quiet[index] * 2 - 1, quiet[index] * 2 + 1);
        var loudest = SoundFileCodec.Decode(Join(Tones(4, gain: 250))).Samples.ToArray();
        Assert.Equal((short.MinValue, short.MaxValue), (loudest.Min(), loudest.Max()));
    }

    [Fact]
    public void AChecksumIsNoSound()
    {
        var tone = Tone();
        byte[] checkedTone = [0xFF, 0xFA, .. tone[2..4], 0xAB, 0xCD, .. tone[4..^2]];
        Assert.Equal(SoundFileCodec.Decode(Join(tone, tone)).Samples.ToArray(), SoundFileCodec.Decode(Join(checkedTone, checkedTone)).Samples.ToArray());
    }

    [Fact]
    public void TagsAndAnythingElseBeforeBetweenAndBehindTheFramesAreNoSound()
    {
        var whole = SoundFileCodec.Decode(Join(Tones(6))).Samples.ToArray();
        byte[][] first = [Tone(), Tone(), Tone()];
        byte[] junk = [0, 0xFF, 0xFB, 0x50, 0xC0, 0xFF, 7]; // a header without a frame
        foreach (var file in new byte[][]
        {
            Join([Tag(0), Tag(300, footer: true), .. first, .. first]),
            Join([Tag(20), junk, .. first, .. first]),
            Join([.. first, Tag(33), .. first]),
            Join([.. first, junk, .. first]),
            // A frame that is none of the track's: another rate, and stereo.
            Join([.. first, Silence(0xFFFB54C0, 192), Silence(0xFFFB5000, 208), .. first]),
            Join([Silence(0xFFFB54C0, 192), .. first, .. first]),
            // No tags, by their version and by their size, though they begin like one.
            Join([[.. "ID3"u8, 0xFF, 0, 0, 0, 0, 2, 0], .. first, .. first]),
            Join([[.. "ID3"u8, 4, 0xFF, 0, 0, 0, 2, 0], .. first, .. first]),
            Join([[.. "ID3"u8, 4, 0, 0, 0, 0, 0, 0x80], .. first, .. first]),
            // The tags that end a file lie in the middle of files that were joined. What is in them may look like frames.
            Join([.. first, OldTag(), .. first, OldTag()]),
            Join([.. first, ApeTag(32 + 2 * ToneLength, isHeader: true), Tone(), Tone(), ApeTag(32 + 2 * ToneLength, isHeader: false), OldTag(), .. first]),
            Join([.. first, ApeTag(32, isHeader: false), .. first]),
            // Of a size that cannot be, only the header itself is passed over.
            Join([.. first, ApeTag(Mp3Source.MaximumTagBytes - 31, isHeader: true), .. first]),
            Join([.. first, ApeTag(uint.MaxValue, isHeader: true), .. first]),
            Join([.. first, [.. "LYRICSBEGIN"u8, 0xFF, 0xFB, 0x50, 0xC0, .. "LYRICSEND"u8], OldTag(), .. first]),
            Join([.. first, .. first, "TAG"u8.ToArray()]),
            Join([.. first, .. first, "APETAGEX"u8.ToArray()]),
        })
        {
            foreach (var seeks in new[] { true, false })
            {
                using var source = new Mp3Source(() => Open(file, seeks, []));
                Assert.Equal(whole, All(source, 999));
            }
        }
        // A single frame, at the end or before the last tag.
        Assert.Equal(ToneSamples, SoundFileCodec.Decode(Tone()).FrameCount);
        Assert.Equal(ToneSamples, SoundFileCodec.Decode(Join(Tone(), OldTag())).FrameCount);
        Assert.Equal(ToneSamples, SoundFileCodec.Decode(Join(Tone(), ApeTag(32, isHeader: false))).FrameCount);
        // A tag's footer belongs to it, so the last frame follows it at once and needs no other behind it.
        Assert.Equal(3 * ToneSamples, SoundFileCodec.Decode(Join(Tone(), Tone(), Tag(5, footer: true), Tone(), new byte[8])).FrameCount);
        Assert.Equal(3 * ToneSamples, SoundFileCodec.Decode(Join(Tone(), Tone(), OldTag(), Tone(), new byte[8])).FrameCount);
        Assert.Equal(3 * ToneSamples, SoundFileCodec.Decode(Join(Tone(), Tone(), ApeTag(32, isHeader: false), Tone(), new byte[8])).FrameCount);
    }

    [Fact]
    public void WhatTheEncoderAddedIsLeftOutSoThatATrackRepeatsWithoutAGap()
    {
        var tones = Tones(10);
        var plain = SoundFileCodec.Decode(Join(tones)).Samples.ToArray();
        // 576 of the encoder and 529 of every decoder before the sound, and 1,000 less those 529 behind it.
        var file = Join([Information(10, 576, 1_000), .. tones]);
        var expected = plain[(576 + 529)..(10 * ToneSamples - 1_000 + 529)];
        Assert.Equal(expected, SoundFileCodec.Decode(file).Samples.ToArray());
        Assert.Equal(expected, SoundFileCodec.Decode(Join([Information(10, 576, 1_000, "Lavc58.13", "Xing"), .. tones])).Samples.ToArray());
        Assert.Equal(expected, SoundFileCodec.Decode(Join([Information(10, 576, 1_000, fields: 1), .. tones])).Samples.ToArray());

        using (var source = new Mp3Source(() => Open(file, false, [])))
        {
            Assert.Equal(expected, All(source, 1_000));
            source.Rewind();
            Assert.Equal(expected, All(source, 1_000));
        }

        Assert.Equal(expected, SoundFileCodec.Decode(Join([Information(10, 576, 1_000, "Lavf58.13"), .. tones])).Samples.ToArray());
        Assert.Equal(expected, SoundFileCodec.Decode(Join([Information(10, 576, 1_000, "LAME3.100", fields: 3), .. tones])).Samples.ToArray());

        // Whoever the encoder is; without one, only the decoder's own delay is known.
        Assert.Equal(expected, SoundFileCodec.Decode(Join([Information(10, 576, 1_000, "Other"), .. tones])).Samples.ToArray());
        Assert.Equal(plain[529..], SoundFileCodec.Decode(Join([Information(10, 576, 1_000, ""), .. tones])).Samples.ToArray());
        // Without a number of frames, only the notes themselves are left out.
        Assert.Equal(plain, SoundFileCodec.Decode(Join([Information(10, 576, 1_000, fields: 0), .. tones])).Samples.ToArray());
        Assert.Equal(plain, SoundFileCodec.Decode(Join([Information(0, 576, 1_000), .. tones])).Samples.ToArray());
        Assert.Equal(plain, SoundFileCodec.Decode(Join([Information(10, 576, 1_000, "1234LAME3.100", fields: 0), .. tones])).Samples.ToArray());
        // The notes end with their frame, before those of LAME.
        var (small, silence) = (Silence(0xFFFB10C0, 104), Silence(0xFFFB10C0, 104));
        Information(10, 576, 1_000).AsSpan(4, 100).CopyTo(small.AsSpan(4));
        Assert.Equal(2 * ToneSamples - 529, SoundFileCodec.Decode(Join(small, silence, silence)).FrameCount);
        // Those of another kind are not known to the reference's decoder, so their frame is silent.
        var other = Silence(0xFFFB50C0, ToneLength);
        "VBRI"u8.CopyTo(other.AsSpan(36));
        Assert.Equal([.. new short[ToneSamples], .. plain], SoundFileCodec.Decode(Join([other, .. tones])).Samples.ToArray());
        // The notes lie behind the side information, which is longer for two channels and shorter for one of version 2.
        foreach (var (header, length, position, samples) in new[] { (0xFFFB5040u, 208, 36, 1_152), (0xFFF354C0u, 120, 13, 576) })
        {
            var (notes, sound) = (Silence(header, length), Silence(header, length));
            "Info"u8.CopyTo(notes.AsSpan(position));
            Assert.Equal(2 * samples, SoundFileCodec.Decode(Join(notes, sound, sound)).FrameCount);
        }
        // Layer II has no such frame.
        var second = Silence(0xFFFD8840, 576);
        "Info"u8.CopyTo(second.AsSpan(36));
        Assert.Equal(2 * 1_152, SoundFileCodec.Decode(Join(second, second)).FrameCount);
    }

    /// <summary>A file that was joined or edited after its encoding. The expected numbers are those of the reference's mpg123.</summary>
    [Fact]
    public void WhatFollowsTheFramesThatTheEncoderCountedIsHeardWhole()
    {
        var tones = Tones(10);
        var plain = SoundFileCodec.Decode(Join(tones)).Samples.ToArray();
        // The counted frames lose what was added at both of their ends, also when nothing is left of them, and the others nothing.
        foreach (var (counted, delay, padding, start, end, length) in new[]
        {
            (5, 576, 1_000, 1_105, 5 * ToneSamples - 471, 9_944),
            (5, 576, 100, 1_105, 5 * ToneSamples, 10_415),
            (5, 576, 3_000, 1_105, 5 * ToneSamples - 2_471, 7_944),
            (1, 576, 1_000, 0, 0, 10_368),
            (1, 1_100, 0, 0, 0, 10_368),
            (2, 1_100, 1_300, 0, 0, 9_216),
            (20, 576, 1_000, 1_105, 10 * ToneSamples, 10_415),
        })
        {
            var decoded = SoundFileCodec.Decode(Join([Information(counted, delay, padding), .. tones])).Samples.ToArray();
            Assert.Equal(length, decoded.Length);
            Assert.Equal([.. plain[start..end], .. plain[Math.Min(counted * ToneSamples, plain.Length)..]], decoded);
        }

        // Two whole files: the notes of the second one are a frame without sound.
        var whole = Join([Information(10, 576, 1_000), .. tones]);
        var joined = Join(whole, whole);
        Assert.Equal(22_616, SoundFileCodec.Decode(joined).FrameCount);
        using var source = new Mp3Source(() => Open(joined, false, []));
        var first = All(source, 1_000);
        source.Rewind();
        Assert.Equal(first, All(source, 1_000));
        // A damaged frame counts as the encoder counted it.
        Assert.Equal(11_096, SoundFileCodec.Decode(Join([Information(11, 576, 1_000), Tone(mainDataBegin: 100), .. tones])).FrameCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFileCutAnywhereEndsBeforeTheCutFrameOrIsRefused(bool seeks)
    {
        var file = Join([Tag(12), .. Tones(3)]);
        var whole = SoundFileCodec.Decode(file).Samples.ToArray();
        for (var length = 0; length < file.Length; length++)
        {
            var cut = file[..length];
            var opened = new List<Opened>();
            var frames = Math.Max(0, length - 22) / ToneLength;
            if (frames == 0)
            {
                Assert.Throws<InvalidDataException>(() => new Mp3Source(() => Open(cut, seeks, opened)));
            }
            else
            {
                using var source = new Mp3Source(() => Open(cut, seeks, opened));
                Assert.Equal(whole[..(frames * ToneSamples)], All(source, 500));
            }
            Assert.True(Assert.Single(opened).Closed);
        }
    }

    [Fact]
    public void AFrameThatCannotBeDecodedIsSilentForItsTime()
    {
        var before = Tones(3);
        // More pairs of lines than a frame has, which NLayer writes past its array.
        var damaged = Tone(bigValues: 511);
        var audio = SoundFileCodec.Decode(Join([.. before, damaged, .. before]));
        // The decoder begins anew behind it, with nothing left of the frames before.
        var alone = SoundFileCodec.Decode(Join(before)).Samples.ToArray();
        var silence = new short[ToneSamples];
        Assert.Equal([.. alone, .. silence, .. alone], audio.Samples.ToArray());
        // A frame of layer I whose samples need more bytes than it has.
        var overfull = Silence(0xFFFF6840, 288);
        overfull.AsSpan(4).Fill(0xEE);
        Assert.Equal(3 * 384, SoundFileCodec.Decode(Join(Silence(0xFFFF6840, 288), overfull, Silence(0xFFFF6840, 288))).FrameCount);
        // The first frame needs data of one that is not there.
        Assert.Equal([.. silence, .. alone], SoundFileCodec.Decode(Join([Tone(mainDataBegin: 100), .. before])).Samples.ToArray());
    }

    [Fact]
    public void TheDamageIsBounded()
    {
        var tone = Tone();
        var damaged = Enumerable.Repeat(Tone(bigValues: 511), Mp3Source.MaximumLostFrames).ToArray();
        // The number is of those in a row.
        Assert.Equal((2 * damaged.Length + 3) * ToneSamples, SoundFileCodec.Decode(Join([tone, .. damaged, tone, .. damaged, tone])).FrameCount);
        Assert.Contains("in a row", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(Join([tone, .. damaged, damaged[0], tone]))).Message);

        var junk = new byte[Mp3Source.MaximumJunkBytes];
        Assert.Equal(4 * ToneSamples, SoundFileCodec.Decode(Join(tone, tone, junk, tone, tone)).FrameCount);
        Assert.Contains("without an MPEG", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(Join(tone, tone, junk, [0], tone, tone))).Message);
        Assert.Contains("without an MPEG", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(Join(Tag(0), junk, [0], tone, tone))).Message);

        // So it is behind a tag that ends the file: a track is heard whole before the refusal.
        Assert.Equal(2 * ToneSamples, SoundFileCodec.Decode(Join(tone, tone, OldTag(), junk)).FrameCount);
        using (var track = new Mp3Source(() => Open(Join(tone, tone, OldTag(), junk, [0, 0, 0, 0]), true, [])))
        {
            Assert.Equal(2 * ToneSamples, track.Read(new short[2 * ToneSamples]));
            Assert.Contains("without an MPEG", Assert.Throws<InvalidDataException>(() => track.Read(new short[1])).Message);
        }

        // Frames of another rate or number of channels are passed over like that, and too many of them end the track.
        foreach (var other in new[] { Silence(0xFFFB54C0, 192), Silence(0xFFFB5000, 208) })
        {
            var fit = Mp3Source.MaximumJunkBytes / other.Length;
            Assert.Equal(4 * ToneSamples, SoundFileCodec.Decode(Join([tone, tone, .. Enumerable.Repeat(other, fit), tone, tone])).FrameCount);
            Assert.Contains("like its first one", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(Join([tone, tone, .. Enumerable.Repeat(other, fit + 1), tone, tone]))).Message);
        }
        // Without their length the frames cannot be found.
        foreach (var length in new[] { 300, Mp3Source.MaximumJunkBytes })
            Assert.Contains("\"free\" bit rate", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(Join(Tag(0), Silence(0xFFFB00C0, length), new byte[length]))).Message);
        Assert.DoesNotContain("free", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(Join(Tag(0), new byte[300]))).Message);

        // An APE tag may have as many bytes, and the frames in it are none.
        var pictures = Join(ApeTag(Mp3Source.MaximumTagBytes - 32, isHeader: true), new byte[Mp3Source.MaximumTagBytes - 32]);
        foreach (var seeks in new[] { true, false })
        {
            using var source = new Mp3Source(() => Open(Join(tone, pictures, tone), seeks, []));
            Assert.Equal(2 * ToneSamples, All(source, 5_000).Length);
        }

        var largest = Tag(Mp3Source.MaximumTagBytes - 10);
        foreach (var seeks in new[] { true, false })
        {
            using var source = new Mp3Source(() => Open(Join(largest, tone, tone), seeks, []));
            Assert.Equal(2 * ToneSamples, All(source, 5_000).Length);
            // Nothing is read of a larger one.
            Assert.Contains("tag", Assert.Throws<InvalidDataException>(() => new Mp3Source(() => Open(Join(TagHeader(Mp3Source.MaximumTagBytes - 9), tone, tone), seeks, []))).Message);
        }

        // Four of these may follow each other, and not a byte more.
        Mp3Source Tagged(int count, params byte[][] more) => new(() => new JoinedStream([tone, tone, .. Enumerable.Repeat(largest, count), .. more, tone, .. Enumerable.Repeat(largest, count), tone]));
        using (var source = Tagged(4)) Assert.Equal(4 * ToneSamples, All(source, 5_000).Length);
        using (var source = Tagged(4, Tag(0))) Assert.Contains("bytes of tags", Assert.Throws<InvalidDataException>(() => All(source, 5_000)).Message);

        var three = Join(tone, tone, tone);
        Assert.Equal(3 * ToneSamples, SoundFileCodec.Decode(three, 3 * ToneSamples).FrameCount);
        Assert.Contains("longer", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(three, 3 * ToneSamples - 1)).Message);
        // Nothing but the encoder's notes.
        Assert.Contains("no samples", Assert.Throws<InvalidDataException>(() => SoundFileCodec.Decode(Information(0, 0, 0))).Message);
    }

    [Fact]
    public void AFileThatIsAnotherOneWhenItIsOpenedAgainIsRefused()
    {
        var files = new Queue<byte[]>([Join(Tone(), Tone()), Join(Silence(0xFFFB5000, 208), Silence(0xFFFB5000, 208))]);
        using var source = new Mp3Source(() => Open(files.Dequeue(), false, []));
        Assert.Contains("changed", Assert.Throws<InvalidDataException>(source.Rewind).Message);
    }

    [Fact]
    public void WhateverIsInTheFramesTheyAreDecodedOrRefused()
    {
        // Frames of every version and layer with made-up data; a fixed seed, so that it is the same each time.
        var random = new Random(8_504);
        var kinds = Frames.ToArray();
        var decoded = 0;
        for (var round = 0; round < 600; round++)
        {
            var kind = kinds[round % kinds.Length];
            // The bits for the stereo and the checksum leave the length.
            var header = kind.Data.Item1 ^ (uint)random.Next(4) << 4 ^ (uint)random.Next(2) << 16;
            var frames = new List<byte[]>();
            for (var index = 0; index < 8; index++)
            {
                var frame = new byte[kind.Data.Item2];
                random.NextBytes(frame);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(frame, header);
                // Often without a need for the frames before.
                if (random.Next(2) == 0) frame[4] = 0;
                frames.Add(frame);
            }
            try
            {
                var file = Join(frames);
                using var source = new Mp3Source(() => Open(file, true, []));
                var first = All(source, 5_000);
                decoded += first.Length / source.Channels;
                // The damage is heard alike each time.
                source.Rewind();
                Assert.Equal(first, All(source, 5_000));
            }
            catch (InvalidDataException)
            {
            }
        }
        Assert.True(decoded > 100_000, $"{decoded}");
    }

    /// <summary>An ID3v1 tag, whose text may look like a frame.</summary>
    private static byte[] OldTag() => [.. "TAG"u8, .. Tone()[..125]];

    private static byte[][] Tones(int count, int gain = 190) => [.. Enumerable.Repeat(Tone(gain), count)];
}
