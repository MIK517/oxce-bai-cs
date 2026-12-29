using System.Buffers.Binary;
using Oxce.Engine.Audio;
using Oxce.Formats.Audio;
using Oxce.Formats.Binary;
using Xunit;

namespace Oxce.UnitTests.Formats;

/// <summary>A WAV file in pieces (ADR 0057): the samples of <see cref="WavePcmCodec"/>, and its refusals.</summary>
public sealed class WavePcmSourceTests
{
    private const ushort Pcm = 1;
    private const ushort Microsoft = 2;
    private const ushort Ima = 17;

    public static TheoryData<int, int, int, int, bool> Files()
    {
        var files = new TheoryData<int, int, int, int, bool>();
        foreach (var seeks in new[] { true, false })
        {
            // The encoding, channels, bits and blocks; the last of each are longer than what is read at once.
            files.Add(Pcm, 1, 8, 5, seeks);
            files.Add(Pcm, 2, 16, 20_001, seeks);
            files.Add(Pcm, 3, 16, 9_000, seeks);
            files.Add(Microsoft, 1, 4, 3, seeks);
            files.Add(Microsoft, 2, 4, 300, seeks);
            files.Add(Ima, 1, 4, 3, seeks);
            files.Add(Ima, 2, 4, 300, seeks);
        }
        return files;
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void ThePiecesAreTheSamplesOfTheWholeFileAlsoAfterItStartsAgain(int encoding, int channels, int bits, int blocks, bool seeks)
    {
        var file = File((ushort)encoding, channels, bits, blocks);
        var whole = WavePcmCodec.Decode(new BinaryDataReader(file));
        var opened = new List<Opened>();
        using (var source = new WavePcmSource(() => Open(file, seeks, opened)))
        {
            Assert.Equal((whole.SampleRate, whole.Channels), (source.SampleRate, source.Channels));
            Assert.Equal(whole.Samples.ToArray(), All(source, 1_000 * channels));
            Assert.Equal(0, source.Read(new short[channels]));
            source.Rewind();
            Assert.Equal(whole.Samples.ToArray(), All(source, 7_001 * channels));
            // From the middle too.
            source.Rewind();
            source.Read(new short[2 * channels]);
            source.Rewind();
            Assert.Equal(whole.Samples.ToArray(), All(source, whole.Samples.Length + channels));
        }
        Assert.Equal(seeks ? 1 : 4, opened.Count);
        Assert.All(opened, static stream => Assert.True(stream.Closed));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFileCutAnywhereIsRefusedAtOnceOrWhereItIsCut(bool seeks)
    {
        var file = File(Pcm, 2, 16, 50);
        for (var length = 0; length < file.Length; length++)
        {
            var cut = file[..length];
            Assert.Throws<InvalidDataException>(() => WavePcmCodec.Decode(new BinaryDataReader(cut)));
            var opened = new List<Opened>();
            Assert.Throws<InvalidDataException>(() =>
            {
                using var source = new WavePcmSource(() => Open(cut, seeks, opened));
                // Only an archive's entry comes this far, whose length is not known.
                Assert.False(seeks);
                All(source, 100);
            });
            Assert.True(Assert.Single(opened).Closed);
        }
    }

    public static TheoryData<string, int, int> Damages => new()
    {
        { "no RIFF", 0, 'X' },
        { "no WAVE", 8, 'X' },
        { "a RIFF size below its own", 4, 3 },
        { "a RIFF size past every bound", 7, 0xFF },
        { "a chunk past every bound", 19, 0xFF },
        { "samples past every bound", 43, 0xFF },
        { "no channel", 22, 0 },
        { "nine channels", 22, 9 },
        { "no rate", 24, 0 },
        { "a rate past the limit", 26, 0xFF },
        { "24 bits", 34, 24 },
        { "an unknown encoding", 20, 3 },
        { "a block that is no frame", 32, 5 },
        { "half a frame", 40, 6 },
        { "no samples", 40, 0 },
    };

    [Theory]
    [MemberData(nameof(Damages))]
    public void ADamagedHeaderIsRefusedAsTheWholeFileIs(string damage, int offset, int value)
    {
        var file = File(Pcm, 2, 16, 2);
        if (damage is "no rate" or "no samples" or "a RIFF size below its own") file.AsSpan(offset, 4).Clear();
        file[offset] = (byte)value;
        Assert.Throws<InvalidDataException>(() => WavePcmCodec.Decode(new BinaryDataReader(file)));
        foreach (var seeks in new[] { true, false })
        {
            var opened = new List<Opened>();
            Assert.Throws<InvalidDataException>(() => new WavePcmSource(() => Open(file, seeks, opened)));
            Assert.True(Assert.Single(opened).Closed);
        }
    }

    [Theory]
    // The RIFF size, then the samples' own size behind a RIFF size that is too small.
    [InlineData(4, 45)]
    [InlineData(40, 12)]
    public void ASizePastTheFileIsRefusedWhereItsLengthIsKnown(int offset, int size)
    {
        var file = File(Pcm, 1, 16, 4);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(4), 4);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(offset), size);
        Assert.Throws<InvalidDataException>(() => WavePcmCodec.Decode(new BinaryDataReader(file)));
        Assert.Throws<InvalidDataException>(() => new WavePcmSource(() => Open(file, true, [])));
        // An archive's entry is read as far as it goes.
        using var entry = new WavePcmSource(() => Open(file, false, []));
        if (offset == 4) Assert.Equal(4, All(entry, 10).Length);
        else Assert.Throws<InvalidDataException>(() => All(entry, 10));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OtherChunksArePassedOverUpToALimit(bool seeks)
    {
        var plain = File(Pcm, 1, 16, 3);
        // An odd size has a byte behind it, an empty data chunk counts as none, and so does a second format.
        byte[] file = [.. plain[..36], .. Chunk("LIST", 3), .. Chunk("data", 0), .. Chunk("fmt ", 16), .. plain[36..], .. Chunk("LIST", 4)];
        Assert.Equal(All(new WavePcmSource(() => new MemoryStream(plain)), 10), All(new WavePcmSource(() => Open(file, seeks, [])), 10));

        byte[] Tagged(int size) => [.. plain[..36], .. Chunk("LIST", size), .. plain[36..]];
        var fits = WavePcmSource.MaximumHeaderBytes - 36 - 8;
        Assert.Equal(3, All(new WavePcmSource(() => Open(Tagged(fits), seeks, [])), 10).Length);
        Assert.Contains("limit", Assert.Throws<InvalidDataException>(() => new WavePcmSource(() => Open(Tagged(fits + 2), seeks, []))).Message);
    }

    [Fact]
    public void SamplesBeforeTheirFormatAreRefused()
    {
        var plain = File(Pcm, 1, 16, 3);
        byte[] file = [.. plain[..12], .. plain[36..], .. plain[12..36]];
        Assert.Contains("before its format", Assert.Throws<InvalidDataException>(() => new WavePcmSource(() => new MemoryStream(file))).Message);
    }

    [Fact]
    public void AFormatIsNotBelievedToBeAsLongAsItSays()
    {
        var file = File(Pcm, 1, 16, 3);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(16), 256 * 1024 * 1024);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Throws<InvalidDataException>(() => new WavePcmSource(() => Open(file, false, [])));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 8 * 1024 * 1024);
    }

    [Fact]
    public void AShortEndlessTrackOfAnArchiveIsOpenedOnce()
    {
        var opened = new List<Opened>();
        var audio = new StreamedAudio(new WavePcmSource(() => Open(File(Pcm, 1, 16, 1), false, opened)), loopCount: -1);
        Assert.True(audio.Fill());
        Assert.True(audio.Fill());
        audio.Stop();
        Assert.Equal(2 * StreamedAudio.PieceFrames, audio.DecodedFrames);
        Assert.True(Assert.Single(opened).Closed);
    }

    [Fact]
    public void ADamagedBlockFurtherOnStopsTheSourceThere()
    {
        var file = File(Ima, 1, 4, 3_000);
        var start = file.AsSpan().IndexOf("data"u8) + 8;
        // The index of the first step of the last block.
        file[start + 2_999 * 12 + 2] = 89;
        using var source = new WavePcmSource(() => new MemoryStream(file));
        Assert.Equal(1_000, source.Read(new short[1_000]));
        Assert.Contains("step index", Assert.Throws<InvalidDataException>(() => All(source, 1_000)).Message);
    }

    [Fact]
    public void AFileInPiecesIsKnownByItsContent()
    {
        var opened = new List<Opened>();
        using (var source = SoundFileCodec.OpenStream(() => Open(SoundFileCodecTests.Wave(4, 5), true, opened)))
        {
            Assert.IsType<WavePcmSource>(source);
            Assert.Equal([4, 5], All(source, 9));
        }
        Assert.All(opened, static stream => Assert.True(stream.Closed));
        Assert.Contains("OggVorbis", Assert.Throws<InvalidDataException>(() => SoundFileCodec.OpenStream(static () => new MemoryStream([.. "OggS"u8]))).Message);
        Assert.Contains("no known", Assert.Throws<InvalidDataException>(() => SoundFileCodec.OpenStream(static () => new MemoryStream([1]))).Message);
    }

    /// <summary>Everything that is left, read in pieces of a size; only the last one is short.</summary>
    internal static short[] All(PcmAudioSource source, int size)
    {
        var samples = new List<short>();
        var piece = new short[size];
        int read;
        do
        {
            read = source.Read(piece);
            samples.AddRange(piece.AsSpan(0, read));
        }
        while (read == size);
        return [.. samples];
    }

    private static byte[] Chunk(string name, int size)
    {
        var chunk = new byte[8 + size + (size & 1)];
        System.Text.Encoding.ASCII.GetBytes(name, chunk);
        BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(4), size);
        return chunk;
    }

    /// <summary>A file of made-up data: frames of PCM, or blocks of ADPCM with two groups of samples for each channel.</summary>
    private static byte[] File(ushort encoding, int channels, int bits, int blocks)
    {
        var align = encoding switch { Pcm => channels * bits / 8, Ima => 12 * channels, _ => 15 * channels };
        var samplesPerBlock = encoding switch { Pcm => 0, Ima => 17, _ => 18 };
        byte[] extension = encoding switch
        {
            Pcm => [],
            Ima => [2, 0, (byte)samplesPerBlock, 0],
            // Two pairs of coefficients: 256, 0 and 512, -256.
            _ => [12, 0, (byte)samplesPerBlock, 0, 2, 0, 0, 1, 0, 0, 0, 2, 0, 0xFF],
        };
        var format = Chunk("fmt ", 16 + extension.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(8), encoding);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(10), (ushort)channels);
        BinaryPrimitives.WriteInt32LittleEndian(format.AsSpan(12), 22_050);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(20), (ushort)align);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(22), (ushort)bits);
        extension.CopyTo(format, 24);

        var data = Chunk("data", align * blocks);
        var random = new Random(7);
        random.NextBytes(data.AsSpan(8, align * blocks));
        for (var block = 0; encoding != Pcm && block < blocks; block++)
        {
            var bytes = data.AsSpan(8 + block * align, align);
            // A step index and a predictor that exist.
            for (var channel = 0; channel < channels; channel++)
            {
                if (encoding == Ima) bytes[4 * channel + 2] %= 89;
                else bytes[channel] %= 2;
            }
        }
        byte[] file = [.. "RIFF\0\0\0\0WAVE"u8, .. format, .. data];
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(4), file.Length - 8);
        return file;
    }

    internal static Opened Open(byte[] file, bool seeks, List<Opened> opened)
    {
        var stream = new Opened(file, seeks);
        opened.Add(stream);
        return stream;
    }

    /// <summary>A file, or an archive's entry, which cannot seek and gives a few bytes at a time.</summary>
    internal sealed class Opened(byte[] file, bool seeks) : MemoryStream(file)
    {
        public bool Closed { get; private set; }

        public override bool CanSeek => seeks;

        public override long Length => seeks ? base.Length : throw new NotSupportedException();

        public override long Position
        {
            get => seeks ? base.Position : throw new NotSupportedException();
            set => base.Position = seeks ? value : throw new NotSupportedException();
        }

        public override int Read(Span<byte> buffer) => base.Read(seeks ? buffer : buffer[..Math.Min(buffer.Length, 4_097)]);

        protected override void Dispose(bool disposing)
        {
            Closed = true;
            base.Dispose(disposing);
        }
    }
}
