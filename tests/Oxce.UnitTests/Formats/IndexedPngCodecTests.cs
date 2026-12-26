using System.Buffers.Binary;
using System.IO.Compression;
using Oxce.Formats.Binary;
using Oxce.Formats.Images;
using Xunit;

namespace Oxce.UnitTests.Formats;

public sealed class IndexedPngCodecTests
{
    [Fact]
    public void DecodePreservesPaletteIndexesAndNormalizesTransparentIndex()
    {
        var image = IndexedPngCodec.Decode(Reader(FixtureHex));

        Assert.Equal(3, image.Width);
        Assert.Equal(2, image.Height);
        Assert.Equal(new byte[] { 0, 1, 0, 3, 0, 1 }, image.Pixels.ToArray());
        Assert.Equal(4, image.Palette.Count);
        Assert.Equal(10, image.Palette[0].Red);
        Assert.Equal(0, image.Palette[2].Alpha);
    }

    [Fact]
    public void DecodeRejectsCrcMismatchAndPixelLimit()
    {
        var corrupt = Convert.FromHexString(FixtureHex);
        corrupt[20] ^= 1;

        Assert.Throws<InvalidDataException>(() => IndexedPngCodec.Decode(new BinaryDataReader(corrupt)));
        Assert.Throws<InvalidDataException>(() => IndexedPngCodec.Decode(Reader(FixtureHex), maxPixels: 5));
    }

    [Theory]
    [InlineData("")]
    [InlineData("89504E470D0A1A0A")]
    [InlineData("89504E470D0A1A0A00000000")]
    public void DecodeRejectsIncompletePng(string hex)
    {
        Assert.Throws<InvalidDataException>(() => IndexedPngCodec.Decode(Reader(hex)));
    }

    [Fact]
    public void GeneralDecoderUsesFileSignature()
    {
        var image = IndexedImageCodec.Decode(Reader(FixtureHex));

        Assert.Equal(3, image.Width);
        Assert.Equal(2, image.Height);
    }

    // Surface::loadImage takes an 8-bit grey image from lodepng, whose shades are the indices; the others are what the reference's SDL_image.dll gives for the same bytes.
    [Theory]
    [InlineData(8, "00010203", "010203", 0)]
    [InlineData(1, "00A0", "FF00FF", 255)]
    [InlineData(2, "006C", "55AAFF", 255)]
    [InlineData(4, "001230", "112233", 255)]
    [InlineData(16, "00010002000300", "010203", 255)]
    [InlineData(16, "01011002200330", "010306", 255)]
    public void AGreyImagesShadesAreItsIndices(int depth, string rows, string pixels, int alphaOfTheSecondColor)
    {
        var image = Decode(3, 1, depth, 0, rows);
        Assert.Equal(pixels, Convert.ToHexString(image.Pixels.Span));
        Assert.Equal((256, alphaOfTheSecondColor, alphaOfTheSecondColor == 0 ? 0 : 1), (image.Palette.Count, image.Palette[1].Alpha, image.Palette[1].Red));
    }

    [Fact]
    public void AGreyImagesTransparentShadeIsForLodepngAlone()
    {
        Assert.Equal([1, 2, 3], Decode(3, 1, 8, 0, "00010203", transparency: "0002").Pixels.ToArray());
        // The library makes a 16- or 32-bit surface of these, and of those with true colours or an alpha channel.
        Assert.Throws<InvalidDataException>(() => Decode(3, 1, 4, 0, "001230", transparency: "0002"));
        Assert.Throws<InvalidDataException>(() => Decode(1, 1, 8, 2, "00010203"));
        Assert.Throws<InvalidDataException>(() => Decode(1, 1, 8, 4, "000102"));
    }

    // IMG_LoadPNG_RW gives a 32-bit surface for them, which loadImage refuses; lodepng gives the indices of a whole 8-bit one.
    [Theory]
    [InlineData("FF00", true)]
    [InlineData("FFFF", true)]
    [InlineData("FF00FF00", false)]
    [InlineData("FF80", false)]
    public void AnIndexedImageLeftToTheLibraryHasOneWhollyTransparentColorAtMost(string transparency, bool taken)
    {
        // The second without its end.
        foreach (var file in new[] { Png(3, 1, 4, 3, "002330", Colors, transparency), Png(3, 1, 8, 3, "00020303", Colors, transparency)[..^12] })
        {
            if (taken) Assert.Equal([2, 3, 3], IndexedPngCodec.Decode(new BinaryDataReader(file)).Pixels.ToArray());
            else Assert.Throws<InvalidDataException>(() => IndexedPngCodec.Decode(new BinaryDataReader(file)));
        }
        Assert.Equal(3, Decode(3, 1, 8, 3, "00020202", Colors, transparency).Pixels.Length);
    }

    [Theory]
    // 9 and 200 are beyond the four colours.
    [InlineData(8, "000109C8", "0109C8")]
    // The first index after an opaque palette is what loadImage takes for the transparent one,
    [InlineData(8, "00010405", "010005")]
    // but not in an image that the library reads.
    [InlineData(4, "001450", "010405")]
    public void AnIndexBeyondThePaletteIsKept(int depth, string rows, string pixels) =>
        Assert.Equal(pixels, Convert.ToHexString(Decode(3, 1, depth, 3, rows, Colors).Pixels.Span));

    [Fact]
    public void WhatFollowsTheImageIsNotRead()
    {
        var data = Png(3, 1, 8, 3, "00010203", Colors);
        foreach (var file in new[] { [.. data, .. "junk"u8], data[..^12], data[..^6], [.. data[..^12], .. "junkjunkjunkjunk"u8], [.. data[..^1], 0] })
            Assert.Equal([1, 2, 3], IndexedPngCodec.Decode(new BinaryDataReader(file)).Pixels.ToArray());
        // A row too many, more transparencies than colours, and more colours than the bits can name.
        Assert.Equal([1, 2, 3], Decode(3, 1, 8, 3, "0001020300010203", Colors).Pixels.ToArray());
        Assert.Equal([1, 2, 3], Decode(3, 1, 8, 3, "00010203", Colors, "FFFF00FF00").Pixels.ToArray());
        Assert.Equal(2, Decode(3, 1, 1, 3, "00A0", Colors).Palette.Count);
    }

    [Theory]
    [InlineData("00010203")]
    [InlineData("0001020300")]
    [InlineData("")]
    public void AnImageWithoutAllItsPixelsIsRefusedAsInvalid(string rows) => Assert.Throws<InvalidDataException>(() => Decode(3, 2, 8, 3, rows, Colors));

    private const string Colors = "0A0B0C0D0E0F101112131415";

    private static IndexedImageData Decode(int width, int height, int depth, int colorType, string rows, string? palette = null, string? transparency = null) =>
        IndexedPngCodec.Decode(new BinaryDataReader(Png(width, height, depth, colorType, rows, palette, transparency)));

    /// <summary>A PNG file with the given filtered rows.</summary>
    internal static byte[] Png(int width, int height, int depth, int colorType, string rows, string? palette = null, string? transparency = null)
    {
        using var pixels = new MemoryStream();
        using (var deflater = new ZLibStream(pixels, CompressionLevel.Optimal, leaveOpen: true)) deflater.Write(Convert.FromHexString(rows));
        return [137, 80, 78, 71, 13, 10, 26, 10, .. Chunk("IHDR"u8, [0, 0, 0, (byte)width, 0, 0, 0, (byte)height, (byte)depth, (byte)colorType, 0, 0, 0]),
            .. palette is null ? [] : Chunk("PLTE"u8, Convert.FromHexString(palette)), .. transparency is null ? [] : Chunk("tRNS"u8, Convert.FromHexString(transparency)),
            .. Chunk("IDAT"u8, pixels.ToArray()), .. Chunk("IEND"u8, [])];
    }

    private static byte[] Chunk(ReadOnlySpan<byte> type, byte[] data)
    {
        byte[] body = [.. type, .. data];
        var crc = uint.MaxValue;
        foreach (var value in body)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) * 0xedb88320u);
        }
        var chunk = new byte[body.Length + 8];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        body.CopyTo(chunk, 4);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(body.Length + 4), ~crc);
        return chunk;
    }

    private const string FixtureHex =
        "89504E470D0A1A0A0000000D4948445200000003000000020803000000AAAA9628" +
        "0000000C504C54450A141E28323C46505A646E78C64877DF0000000474524E53" +
        "FFFF00FFFE0CBB0B00000013494441547801010800F7FF00000102000302010026" +
        "000A8D712C090000000049454E44AE426082";

    private static BinaryDataReader Reader(string hex) => new(Convert.FromHexString(hex));
}
