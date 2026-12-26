using Oxce.Formats.Binary;
using Oxce.Formats.Images;
using Oxce.Mods.Files;
using Oxce.Rendering;
using Xunit;

namespace Oxce.UnitTests.Formats;

public sealed class IndexedImageCodecTests
{
    [Fact]
    public void RawDecodeCopiesVisiblePixelsAndConsumesOverscan()
    {
        var destination = Enumerable.Repeat((byte)9, 4).ToArray();
        var reader = Reader("010203040506");

        RawIndexedImageCodec.Decode(reader, destination);

        Assert.Equal(new byte[] { 1, 2, 3, 4 }, destination);
        reader.RequireEnd();
    }

    [Fact]
    public void SpkDecodeHandlesTransparentLiteralUnknownAndOverscanCommands()
    {
        var destination = Enumerable.Repeat((byte)99, 18).ToArray();
        var reader = Reader(
            "FFFF0200" +
            "FEFF0300010203040506" +
            "3412" +
            "FFFF0100" +
            "FEFF03000708090A0B0C" +
            "FFFF0100");

        SpkImageCodec.Decode(reader, destination);

        Assert.Equal(
            new byte[] { 0, 0, 0, 0, 1, 2, 3, 4, 5, 6, 0, 0, 7, 8, 9, 10, 11, 12 },
            destination);
        reader.RequireEnd();
    }

    [Theory]
    [InlineData("FF")]
    [InlineData("FFFF")]
    [InlineData("FEFF010001")]
    public void SpkDecodeRejectsTruncatedCommands(string hex)
    {
        var reader = Reader(hex);

        Assert.Throws<InvalidDataException>(() => SpkImageCodec.Decode(reader, new byte[8]));
    }

    [Fact]
    public void BdyDecodeClipsRunsAtRowsLikeTheReferenceSurface()
    {
        var destination = new byte[18];
        var reader = Reader(
            "0301020304" +
            "FC09" +
            "0705060708090AAABB" +
            "FB0B");

        BdyImageCodec.Decode(reader, destination, width: 6);

        Assert.Equal(
            new byte[] { 1, 2, 3, 4, 9, 9, 5, 6, 7, 8, 9, 10, 11, 11, 11, 11, 11, 11 },
            destination);
        reader.RequireEnd();
    }

    [Theory]
    [InlineData("81")]
    [InlineData("020102")]
    public void BdyDecodeRejectsTruncatedRuns(string hex)
    {
        var reader = Reader(hex);

        Assert.Throws<InvalidDataException>(() => BdyImageCodec.Decode(reader, new byte[8], width: 4));
    }

    [Fact]
    public void BdyDecodeRequiresWholeRows()
    {
        var reader = Reader(string.Empty);

        Assert.Throws<ArgumentException>(() => BdyImageCodec.Decode(reader, new byte[5], width: 4));
    }

    [Fact]
    public void PckDecodeUsesSixteenBitTabCountAndSequentialFrames()
    {
        var image = Reader("010102FE0203040506FF000708090A0B0C0D0E0F101112FF03FF");
        var offsets = Reader("000005000C00");

        var frames = PckSpriteSetCodec.Decode(image, offsets, width: 4, height: 3);

        Assert.Equal(3, frames.Count);
        Assert.Equal(new byte[] { 0, 0, 0, 0, 1, 2, 0, 0, 3, 4, 5, 6 }, frames[0]);
        Assert.Equal(new byte[] { 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18 }, frames[1]);
        Assert.Equal(new byte[12], frames[2]);
        offsets.RequireEnd();
        image.RequireEnd();
    }

    [Fact]
    public void PckDecodeRecognizesThirtyTwoBitTabAndTwoByteSingleFrameTab()
    {
        var pck = "0001FF0002FF0003FF";
        var tab32 = Reader("000000000300000006000000");
        var tab16Single = Reader("0000");

        var frames32 = PckSpriteSetCodec.Decode(Reader(pck), tab32, width: 1, height: 1);
        var frame16 = PckSpriteSetCodec.Decode(Reader("0009FF"), tab16Single, width: 1, height: 1);

        Assert.Equal(new byte[][] { [1], [2], [3] }, frames32);
        Assert.Equal(new byte[][] { [9] }, frame16);
    }

    [Fact]
    public void PckDecodeWithoutTabReadsOneFrameAndLeavesFollowingData()
    {
        var image = Reader("000102FF000304FF");

        var frames = PckSpriteSetCodec.Decode(image, offsets: null, width: 2, height: 1);

        Assert.Equal(new byte[][] { [1, 2] }, frames);
        Assert.Equal(4, image.Remaining);
    }

    [Theory]
    [InlineData("", "00")]
    [InlineData("00", "0000")]
    [InlineData("00FE", "0000")]
    public void PckDecodeRejectsMalformedImages(string imageHex, string tabHex)
    {
        Assert.Throws<InvalidDataException>(
            () => PckSpriteSetCodec.Decode(Reader(imageHex), Reader(tabHex), width: 2, height: 2));
    }

    [Theory]
    [InlineData("00")]
    [InlineData("000000")]
    [InlineData("0000000000")]
    public void PckDecodeRejectsIncompleteTabEntries(string tabHex)
    {
        Assert.Throws<InvalidDataException>(
            () => PckSpriteSetCodec.Decode(Reader("00FF"), Reader(tabHex), width: 1, height: 1));
    }

    [Theory]
    // No image at all, a frame that ends after a pixel or in a transparent run, and a second frame that is missing.
    [InlineData("", "0100", "0000")]
    [InlineData("0005", "0100", "0500")]
    [InlineData("0005FE", "0100", "0500")]
    [InlineData("000506FF", "01000100", "0506|0000")]
    // Offsets with a byte too many.
    [InlineData("0005FF", "0100FF", "0500")]
    [InlineData("0005FF06FF", "0000000000", "0500")]
    public void PckDecodeInCompatibilityModeGivesWhatIsThere(string imageHex, string tabHex, string frames) =>
        Assert.Equal(frames.Split('|'), PckSpriteSetCodec.Decode(new BinaryDataReader(Convert.FromHexString(imageHex)), new BinaryDataReader(Convert.FromHexString(tabHex)),
            width: 2, height: 1, validationMode: Oxce.Core.Compatibility.InputValidationMode.Compatibility).Select(Convert.ToHexString));

    [Fact]
    public void PckDecodeLimitsExpandedSizeBeforeAllocatingFrames()
    {
        Assert.Throws<InvalidDataException>(
            () => PckSpriteSetCodec.Decode(
                Reader("00FF"),
                Reader("00000100"),
                width: 4,
                height: 4,
                maxDecodedBytes: 31));
    }

    // The expected pixels and colours are what the reference's SDL_image.dll (1.2.13, deps/lib/x64) gives for the same bytes.
    [Theory]
    [InlineData(3, 2, 8, 1, 3, 1, "C20102C1C50405", "0101 02 C5 04 05", "000102")]
    [InlineData(3, 2, 8, 1, 4, 1, "0102030904050609", "010203040506", "000102")]
    [InlineData(3, 2, 8, 1, 3, 0, "C10203040506", "C10203040506", "000102")]
    [InlineData(3, 2, 8, 1, 3, 1, "01C40705", "010707070705", "000102")]
    [InlineData(3, 2, 8, 1, 3, 1, "C009010203040506", "090909090909", "000102")]
    [InlineData(3, 2, 8, 1, 2, 1, "01020405", "010200040500", "000102")]
    [InlineData(3, 1, 8, 1, 3, 1, "010203080C212223", "010203", "212223")]
    [InlineData(10, 2, 1, 1, 2, 1, "AA805540", "0100010001000100000000010001000100010000", "000102")]
    [InlineData(10, 1, 1, 1, 2, 1, "AAC1C2", "01000100010001000100", "000102")]
    [InlineData(10, 1, 1, 2, 2, 1, "01020403", "00000000000200010302", "000102")]
    [InlineData(8, 1, 1, 4, 1, 1, "AA330F80", "0900030205040706", "000102")]
    [InlineData(8, 1, 1, 4, 3, 1, "010204030102040301020403", "0000000000040A03", "000102")]
    public void PcxDecodesAsTheReferencesLibrary(int width, int height, int bits, int planes, int bytesPerPlane, int encoding, string body, string pixels, string firstColor)
    {
        var image = IndexedImageCodec.Decode(new BinaryDataReader(Pcx(width, height, bits, planes, bytesPerPlane, encoding, Convert.FromHexString(body))));

        Assert.Equal((width, height, 0), (image.Width, image.Height, image.OriginalTransparentIndex));
        Assert.Equal(pixels.Replace(" ", "", StringComparison.Ordinal), Convert.ToHexString(image.Pixels.Span));
        Assert.Equal((firstColor, 0), ($"{image.Palette[0].Red:X2}{image.Palette[0].Green:X2}{image.Palette[0].Blue:X2}", image.Palette[0].Alpha));
    }

    [Fact]
    public void APcxWithoutItsPalettesMarkTakesTheFilesEnd()
    {
        var data = Pcx(3, 1, 8, 1, 3, 1, [1, 2, 3]);
        data = [.. data[..131], 7, 7, .. Enumerable.Range(0, 768).Select(static index => (byte)(200 - index % 150))];
        var palette = IndexedImageCodec.Decode(new BinaryDataReader(data)).Palette;
        Assert.Equal((200, 199, 198), (palette[0].Red, palette[0].Green, palette[0].Blue));
        Assert.Equal((197, 196, 195, 255), (palette[1].Red, palette[1].Green, palette[1].Blue, palette[1].Alpha));
    }

    // Three planes of 8 bits are a 24-bit image, which Surface::loadImage refuses; the library knows none of the others.
    [Theory]
    [InlineData(8, 3, 1, 5)]
    [InlineData(4, 1, 1, 5)]
    [InlineData(1, 5, 1, 5)]
    [InlineData(1, 0, 1, 5)]
    [InlineData(8, 1, 2, 5)]
    [InlineData(8, 1, 1, 3)]
    public void PcxOfAnotherKindIsRefused(int bits, int planes, int encoding, int version)
    {
        var data = Pcx(3, 1, bits, planes, 3, encoding, new byte[32]);
        data[1] = (byte)version;
        Assert.Throws<InvalidDataException>(() => IndexedImageCodec.Decode(new BinaryDataReader(data)));
    }

    [Fact]
    public void PcxIsBoundedAndNeedsItsPixels()
    {
        Assert.Throws<InvalidDataException>(() => IndexedImageCodec.Decode(new BinaryDataReader(Pcx(3, 2, 8, 1, 3, 1, [1, 2, 3]).AsMemory(0, 131))));
        Assert.Throws<InvalidDataException>(() => IndexedImageCodec.Decode(new BinaryDataReader(Pcx(3, 1, 8, 1, 3, 1, [1, 2, 0xC1]).AsMemory(0, 131))));
        Assert.Throws<InvalidDataException>(() => IndexedImageCodec.Decode(new BinaryDataReader(Pcx(3, 1, 8, 1, 3, 1, [1, 2, 3])), maxPixels: 2));
        Assert.Throws<InvalidDataException>(() => IndexedImageCodec.Decode(new BinaryDataReader(Pcx(0, 1, 8, 1, 2, 1, [1, 2]))));
    }

    // The expected pixels are what the reference's SDL_image.dll gives for the same bytes. Of the encodings, 1 is BI_RLE8 and 2 BI_RLE4.
    [Theory]
    [InlineData(10, 2, 1, 0, "A5C00000 0F400000", "00000000010101010001 01000100000100010101")]
    [InlineData(10, -2, 1, 0, "A5C00000 0F400000", "01000100000100010101 00000000010101010001")]
    [InlineData(3, 2, 4, 0, "12300000 45600000", "040506 010203")]
    [InlineData(4, 3, 8, 1, "0305 0109 0000 0003 010203 00 0000 0407 0001", "07070707 01020300 05050509")]
    [InlineData(4, 3, 8, 1, "0205 0002 0101 0109 0001", "00000000 00000009 05050000")]
    [InlineData(4, 3, 8, 1, "0405 0001", "00000000 00000000 05050505")]
    [InlineData(4, 2, 8, 1, "0605 0000 0407 0001", "07070707 05050505")]
    [InlineData(4, 2, 8, 1, "0000 0607 0001", "07070707 07070000")]
    [InlineData(3, 2, 8, 1, "0000 0607 0001", "070707 070700")]
    [InlineData(3, 2, 8, 1, "0000 0405 0001", "050505 000000")]
    [InlineData(4, 1, 8, 1, "0405 0000 0407 0000 0001", "05050505")]
    [InlineData(4, 2, 8, 1, "0006 010203040506 0001", "00000000 01020304")]
    [InlineData(4, -2, 8, 1, "0405 0000 0407 0001", "07070707 05050505")]
    [InlineData(4, 2, 8, 1, "0002 0900 0407 0001", "00000000 00000000")]
    [InlineData(5, 2, 4, 2, "0512 0000 0005 123450 00 0001", "0102030405 0102010201")]
    [InlineData(5, 2, 4, 2, "0003 1230 0212 0001", "0000000000 0102030102")]
    [InlineData(5, 2, 4, 2, "0112 0002 0201 0112 0001", "0000000100 0100000000")]
    [InlineData(4, 1, 4, 1, "0405 0001", "05050505")]
    [InlineData(4, 1, 8, 2, "0412 0001", "01020102")]
    public void BmpDecodesAsTheReferencesLibrary(int width, int height, int bits, int encoding, string body, string pixels)
    {
        var image = IndexedImageCodec.Decode(new BinaryDataReader(Bmp(width, height, bits, encoding, Bytes(body))));

        Assert.Equal((width, Math.Abs(height), 0), (image.Width, image.Height, image.OriginalTransparentIndex));
        Assert.Equal(pixels.Replace(" ", "", StringComparison.Ordinal), Convert.ToHexString(image.Pixels.Span));
        Assert.Equal((5, 4, 3, 255), (image.Palette[1].Red, image.Palette[1].Green, image.Palette[1].Blue, image.Palette[1].Alpha));
    }

    // The library knows no 2-bit image; the others end before their pixels or their end mark, or, with 8 bits, before their padding.
    [Theory]
    [InlineData(4, 1, 2, 0, 0, "1B000000")]
    [InlineData(3, 2, 4, 0, 0, "12300000 45")]
    [InlineData(4, 3, 8, 1, 0, "0405 02")]
    [InlineData(4, 1, 8, 1, 0, "0405")]
    [InlineData(4, 1, 8, 1, 0, "0405 00")]
    [InlineData(4, 1, 8, 1, 0, "0405 0002 01")]
    [InlineData(4, 1, 8, 1, 0, "0003 010203")]
    [InlineData(4, 1, 8, 1, 0, "")]
    [InlineData(3, 1, 4, 0, 0, "12")]
    [InlineData(3, 1, 8, 0, 0, "010203")]
    [InlineData(70000, 70000, 8, 1, 0, "0001")]
    public void ABrokenBmpIsRefused(int width, int height, int bits, int encoding, int colors, string body)
    {
        var refused = Record.Exception(() => IndexedImageCodec.Decode(new BinaryDataReader(Bmp(width, height, bits, encoding, Bytes(body), colors))));
        Assert.True(refused is InvalidDataException or OverflowException, refused?.ToString());
    }

    // As above, from the library: any other encoding is none, a colour beyond the file's stays, and only 8-bit rows need their padding.
    [Theory]
    [InlineData(3, 1, 4, 3, 0, "12300000", "010203")]
    [InlineData(3, 1, 8, 99, 0, "01020300", "010203")]
    [InlineData(3, 1, 4, 0, 3, "12F00000", "01020F")]
    [InlineData(3, 1, 8, 0, 3, "0102F000", "0102F0")]
    [InlineData(4, 1, 8, 1, 3, "04F0 0001", "F0F0F0F0")]
    [InlineData(3, 1, 4, 0, 0, "1230", "010203")]
    [InlineData(3, 2, 4, 0, 0, "12300000 4560", "040506010203")]
    [InlineData(3, 1, 1, 0, 0, "A0", "010001")]
    public void WhatTheLibraryDoesNotAskOfABmpIsNoFault(int width, int height, int bits, int encoding, int colors, string body, string pixels) =>
        Assert.Equal(pixels, Convert.ToHexString(IndexedImageCodec.Decode(new BinaryDataReader(Bmp(width, height, bits, encoding, Bytes(body), colors))).Pixels.Span));

    [Theory]
    [InlineData(26, 0)]
    [InlineData(26, 3)]
    // The number of colours, 257.
    [InlineData(47, 1)]
    public void ABmpsPlanesAndNumberOfColorsCountForNothing(int at, byte value)
    {
        var data = Bmp(3, 1, 8, 0, [1, 2, 3, 0], 0);
        (data[at], data[46]) = (value, (byte)(at == 47 ? 1 : 0));
        Assert.Equal([1, 2, 3], IndexedImageCodec.Decode(new BinaryDataReader(data)).Pixels.ToArray());
    }

    [Fact]
    public void ABmpsPaletteIsThe256ColorsAfterTheHeaderAsFarAsTheFileGoes()
    {
        var palette = IndexedImageCodec.Decode(new BinaryDataReader(Bmp(3, 1, 8, 0, [1, 2, 3, 0], 3))).Palette;
        Assert.Equal(256, palette.Count);
        // The fourth colour is the pixels' own bytes, and the file ends there.
        Assert.Equal([(8, 7, 6), (3, 2, 1), (0, 0, 0)], palette.Skip(2).Take(3).Select(static color => ((int)color.Red, (int)color.Green, (int)color.Blue)));
    }

    [Theory]
    [InlineData(3, 2, 8, "01020300 04050600", "040506010203")]
    [InlineData(3, 2, 4, "12300000 45600000", "040506010203")]
    [InlineData(10, 1, 1, "A5C00000", "01000100000100010101")]
    public void ABmpWithAnOs2HeaderHasShortSizesAndColorsOfThreeBytes(int width, int height, int bits, string body, string pixels)
    {
        var palette = Enumerable.Range(0, 1 << bits).SelectMany(static color => new[] { (byte)(color * 3), (byte)(color * 3 + 1), (byte)(color * 3 + 2) }).ToArray();
        byte[] data = [.. "BM"u8, 0, 0, 0, 0, 0, 0, 0, 0, .. BitConverter.GetBytes(26 + palette.Length), 12, 0, 0, 0, (byte)width, 0, (byte)height, 0, 1, 0, (byte)bits, 0, .. palette, .. Bytes(body)];
        var image = IndexedImageCodec.Decode(new BinaryDataReader(data));
        Assert.Equal((width, height, pixels), (image.Width, image.Height, Convert.ToHexString(image.Pixels.Span)));
        Assert.Equal((5, 4, 3), (image.Palette[1].Red, image.Palette[1].Green, image.Palette[1].Blue));
    }

    private static byte[] Bytes(string hex) => Convert.FromHexString(hex.Replace(" ", "", StringComparison.Ordinal));

    /// <summary>A BMP file whose palette's blue, green and red bytes count up from 0 by threes of a colour.</summary>
    private static byte[] Bmp(int width, int height, int bits, int encoding, byte[] body, int colors = 0)
    {
        var header = new byte[54];
        var palette = Enumerable.Range(0, colors == 0 ? 1 << bits : colors).SelectMany(static color => new byte[] { (byte)(color * 3), (byte)(color * 3 + 1), (byte)(color * 3 + 2), 0 }).ToArray();
        (header[0], header[1], header[26], header[28], header[30]) = ((byte)'B', (byte)'M', 1, (byte)bits, (byte)encoding);
        foreach (var (at, value) in new[] { (10, 54 + palette.Length), (14, 40), (18, width), (22, height), (46, colors) })
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(at), value);
        return [.. header, .. palette, .. body];
    }

    /// <summary>A PCX file whose palettes count up from 0; its least column and row are 5 and 7, which move nothing.</summary>
    internal static byte[] Pcx(int width, int height, int bits, int planes, int bytesPerPlane, int encoding, byte[] body)
    {
        var header = new byte[128];
        (header[0], header[1], header[2], header[3]) = (10, 5, (byte)encoding, (byte)bits);
        (header[4], header[6], header[8], header[10]) = (5, 7, (byte)(5 + width - 1), (byte)(7 + height - 1));
        for (var index = 0; index < 48; index++) header[16 + index] = (byte)index;
        (header[65], header[66]) = ((byte)planes, (byte)bytesPerPlane);
        return [.. header, .. body, 12, .. Enumerable.Range(0, 768).Select(static index => (byte)index)];
    }

    [Fact]
    public void CatalogEntryStreamsIntoBoundedDecoderAndIndexedSurface()
    {
        var root = Path.Combine(Path.GetTempPath(), $"oxce-image-codec-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, "GEOGRAPH"));
        try
        {
            File.WriteAllBytes(
                Path.Combine(root, "GEOGRAPH", "fixture.spk"),
                Convert.FromHexString("FEFF020001020304"));
            var layer = VirtualFileLayer.ScanDirectory(root, "fixture");
            var catalog = new VirtualFileCatalog([layer]);
            var entry = catalog.GetRequired("geograph/FIXTURE.SPK");
            using var stream = entry.OpenRead();
            var reader = BinaryDataReader.FromStream(stream, maxBytes: 8);
            var surface = new IndexedSurface(2, 2);

            SpkImageCodec.Decode(reader, surface.Pixels);

            Assert.Equal(new byte[] { 1, 2, 3, 4 }, surface.Pixels.ToArray());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static BinaryDataReader Reader(string hex) => new(Convert.FromHexString(hex));
}
