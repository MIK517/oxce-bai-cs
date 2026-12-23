using System.Buffers.Binary;
using System.IO.Compression;
using Oxce.Core.Graphics;
using Oxce.Formats.Binary;

namespace Oxce.Formats.Images;

/// <summary>
/// PNG images that <c>Surface::loadImage</c> takes as 8-bit ones: lodepng reads those of 8 bits a pixel, indexed or grey, and SDL_image 1.2.13 (libpng) the rest and what lodepng refuses. An image with true
/// colours, or one that lodepng leaves to the library with more than one transparent colour, a half-transparent one or a transparent shade of grey, is no 8-bit surface there and is refused.
/// </summary>
public static class IndexedPngCodec
{
    private const int Grey = 0;
    private const int Indexed = 3;

    public const int DefaultMaximumPixels = 16 * 1024 * 1024;
    private const uint Ihdr = 0x49484452;
    private const uint Plte = 0x504c5445;
    private const uint Idat = 0x49444154;
    private const uint Trns = 0x74524e53;
    private const uint Iend = 0x49454e44;
    private static ReadOnlySpan<byte> Signature => [137, 80, 78, 71, 13, 10, 26, 10];
    private static ReadOnlySpan<int> PassStartX => [0, 4, 0, 2, 0, 1, 0];
    private static ReadOnlySpan<int> PassStartY => [0, 0, 4, 0, 2, 0, 1];
    private static ReadOnlySpan<int> PassStepX => [8, 8, 4, 4, 2, 2, 1];
    private static ReadOnlySpan<int> PassStepY => [8, 8, 8, 4, 4, 2, 2];

    public static IndexedImageData Decode(
        BinaryDataReader input,
        int maxPixels = DefaultMaximumPixels)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentOutOfRangeException.ThrowIfNegative(maxPixels);
        var encoded = input.ReadMemory(input.Remaining);
        var data = encoded.Span;
        if (data.Length < Signature.Length || !data[..Signature.Length].SequenceEqual(Signature))
        {
            throw new InvalidDataException("Input does not have a valid PNG signature.");
        }

        var position = Signature.Length;
        var width = 0;
        var height = 0;
        var bitDepth = 0;
        var colorType = Indexed;
        var interlace = 0;
        byte[]? paletteBytes = null;
        byte[]? transparency = null;
        using var compressed = new MemoryStream();
        var sawHeader = false;
        var sawEnd = false;
        while (position < data.Length)
        {
            // The library reads no further than the pixels need, so what is broken after them is not looked at.
            if (data.Length - position < 12)
            {
                if (compressed.Length != 0) break;
                throw new InvalidDataException("PNG contains a truncated chunk header.");
            }

            var lengthWord = BinaryPrimitives.ReadUInt32BigEndian(data[position..]);
            if (lengthWord > int.MaxValue)
            {
                if (compressed.Length != 0) break;
                throw new InvalidDataException("PNG chunk length exceeds supported bounds.");
            }

            var length = (int)lengthWord;
            if (length > data.Length - position - 12)
            {
                if (compressed.Length != 0) break;
                throw new InvalidDataException("PNG contains a truncated chunk.");
            }

            var chunkEnd = position + 12 + length;
            var type = BinaryPrimitives.ReadUInt32BigEndian(data[(position + 4)..]);
            var chunkData = data.Slice(position + 8, length);
            var expectedCrc = BinaryPrimitives.ReadUInt32BigEndian(data[(position + 8 + length)..]);
            if (ComputeCrc(data.Slice(position + 4, length + 4)) != expectedCrc)
            {
                if (compressed.Length != 0) break;
                throw new InvalidDataException("PNG chunk CRC does not match its contents.");
            }

            switch (type)
            {
                case Ihdr:
                    if (sawHeader || length != 13)
                    {
                        throw new InvalidDataException("PNG must contain one 13-byte IHDR chunk.");
                    }

                    width = ReadDimension(chunkData, "width");
                    height = ReadDimension(chunkData[4..], "height");
                    bitDepth = chunkData[8];
                    colorType = chunkData[9];
                    if (colorType is not (Grey or Indexed) || bitDepth is not (1 or 2 or 4 or 8) && (colorType, bitDepth) != (Grey, 16))
                    {
                        throw new InvalidDataException("Only indexed or greyscale PNG images are supported.");
                    }

                    if (chunkData[10] != 0 || chunkData[11] != 0 || chunkData[12] > 1)
                    {
                        throw new InvalidDataException("PNG uses an unsupported compression, filter, or interlace method.");
                    }

                    interlace = chunkData[12];
                    var pixelCount = checked(width * height);
                    if (pixelCount > maxPixels)
                    {
                        throw new InvalidDataException(
                            $"PNG declares {pixelCount} pixels, exceeding the {maxPixels}-pixel limit.");
                    }

                    sawHeader = true;
                    break;
                case Plte:
                    EnsureAfterHeader(sawHeader, "PLTE");
                    if (length == 0 || length % 3 != 0 || length > 256 * 3)
                    {
                        throw new InvalidDataException("PNG palette must contain between 1 and 256 RGB entries.");
                    }

                    paletteBytes = chunkData.ToArray();
                    break;
                case Trns:
                    EnsureAfterHeader(sawHeader, "tRNS");
                    if (length > 256)
                    {
                        throw new InvalidDataException("PNG palette transparency contains more than 256 entries.");
                    }

                    transparency = chunkData.ToArray();
                    break;
                case Idat:
                    EnsureAfterHeader(sawHeader, "IDAT");
                    compressed.Write(chunkData);
                    break;
                case Iend:
                    sawEnd = true;
                    break;
            }

            position = chunkEnd;
            if (sawEnd)
            {
                break;
            }
        }

        if (!sawHeader || compressed.Length == 0 || colorType == Indexed && paletteBytes is null)
        {
            throw new InvalidDataException("PNG is missing required IHDR, PLTE, or IDAT data.");
        }

        var inflatedLength = GetInflatedLength(width, height, bitDepth, interlace);
        var inflated = new byte[inflatedLength];
        compressed.Position = 0;
        using (var inflater = new ZLibStream(compressed, CompressionMode.Decompress, leaveOpen: true))
        {
            if (inflater.ReadAtLeast(inflated, inflatedLength, throwOnEndOfStream: false) != inflatedLength)
            {
                throw new InvalidDataException("PNG pixel data is truncated.");
            }
            // lodepng refuses an image with too many pixels, of which the library reads those it needs.
            sawEnd &= inflater.ReadByte() == -1;
        }

        // More transparencies than colours, or a grey image's of another length than a shade's, are an error to lodepng; the library leaves them out.
        var fitting = transparency is null || (colorType == Indexed ? transparency.Length <= paletteBytes!.Length / 3 : transparency.Length == 2);
        var byLodepng = bitDepth == 8 && sawEnd && fitting;
        if (!fitting) transparency = null;
        if (colorType == Grey && !byLodepng && transparency is not null)
        {
            throw new InvalidDataException("A greyscale PNG image with a transparent shade is not an 8-bit one.");
        }

        // IMG_LoadPNG_RW: one wholly transparent colour is the surface's colour key; with any other transparency the image is expanded to 32 bits.
        if (colorType == Indexed && !byLodepng && transparency is not null &&
            (transparency.Any(static alpha => alpha is not (0 or byte.MaxValue)) || transparency.Count(static alpha => alpha == 0) > 1))
        {
            throw new InvalidDataException("An indexed PNG image with several transparent colours or a half-transparent one is not an 8-bit one.");
        }

        var pixels = DecodePixels(inflated, width, height, bitDepth, interlace, colorType == Grey);
        // lodepng gives the shades of a grey image as they are, with the palette the file has, if any; the library makes a grey palette.
        var palette = colorType == Indexed ? DecodePalette(paletteBytes!, transparency, 1 << bitDepth)
            : !byLodepng ? [.. Enumerable.Range(0, 256).Select(static shade => new Rgba32((byte)shade, (byte)shade, (byte)shade))]
            : paletteBytes is null ? new Rgba32[256] : DecodePalette(paletteBytes, null, 256);
        var transparentIndex = NormalizeTransparentIndex(pixels, palette, byLodepng);
        return new IndexedImageData(width, height, pixels, palette, transparentIndex);
    }

    private static byte[] DecodePixels(
        byte[] inflated,
        int width,
        int height,
        int bitDepth,
        int interlace,
        bool grey)
    {
        var pixels = new byte[checked(width * height)];
        var position = 0;
        var passCount = interlace == 0 ? 1 : 7;
        for (var pass = 0; pass < passCount; pass++)
        {
            var startX = interlace == 0 ? 0 : PassStartX[pass];
            var startY = interlace == 0 ? 0 : PassStartY[pass];
            var stepX = interlace == 0 ? 1 : PassStepX[pass];
            var stepY = interlace == 0 ? 1 : PassStepY[pass];
            var passWidth = GetPassSize(width, startX, stepX);
            var passHeight = GetPassSize(height, startY, stepY);
            if (passWidth == 0 || passHeight == 0)
            {
                continue;
            }

            var pixelBytes = Math.Max(1, bitDepth / 8);
            var rowBytes = checked((passWidth * bitDepth + 7) / 8);
            var previous = new byte[rowBytes];
            var current = new byte[rowBytes];
            for (var passY = 0; passY < passHeight; passY++)
            {
                var filter = inflated[position++];
                inflated.AsSpan(position, rowBytes).CopyTo(current);
                position += rowBytes;
                Unfilter(current, previous, filter, pixelBytes);
                for (var passX = 0; passX < passWidth; passX++)
                {
                    // A shade of fewer bits is stretched to 8, and one of 16 keeps its higher byte. An index beyond the palette stays.
                    var sample = bitDepth == 16 ? current[passX * 2] : ReadPackedSample(current, passX, bitDepth);
                    if (grey && bitDepth < 8) sample = (byte)(sample * (255 / ((1 << bitDepth) - 1)));
                    var x = startX + (passX * stepX);
                    var y = startY + (passY * stepY);
                    pixels[checked((y * width) + x)] = sample;
                }

                (previous, current) = (current, previous);
            }
        }

        return pixels;
    }

    private static void Unfilter(Span<byte> row, ReadOnlySpan<byte> previous, byte filter, int pixelBytes)
    {
        for (var index = 0; index < row.Length; index++)
        {
            var left = index < pixelBytes ? 0 : row[index - pixelBytes];
            var above = previous[index];
            var upperLeft = index < pixelBytes ? 0 : previous[index - pixelBytes];
            row[index] = filter switch
            {
                0 => row[index],
                1 => unchecked((byte)(row[index] + left)),
                2 => unchecked((byte)(row[index] + above)),
                3 => unchecked((byte)(row[index] + ((left + above) / 2))),
                4 => unchecked((byte)(row[index] + Paeth(left, above, upperLeft))),
                _ => throw new InvalidDataException($"PNG uses unknown scanline filter {filter}."),
            };
        }
    }

    private static int Paeth(int left, int above, int upperLeft)
    {
        var estimate = left + above - upperLeft;
        var leftDistance = Math.Abs(estimate - left);
        var aboveDistance = Math.Abs(estimate - above);
        var upperLeftDistance = Math.Abs(estimate - upperLeft);
        return leftDistance <= aboveDistance && leftDistance <= upperLeftDistance
            ? left
            : aboveDistance <= upperLeftDistance ? above : upperLeft;
    }

    private static byte ReadPackedSample(ReadOnlySpan<byte> row, int x, int bitDepth)
    {
        var bit = checked(x * bitDepth);
        var shift = 8 - bitDepth - (bit & 7);
        return (byte)((row[bit >> 3] >> shift) & ((1 << bitDepth) - 1));
    }

    private static Rgba32[] DecodePalette(byte[] bytes, byte[]? transparency, int most)
    {
        var palette = new Rgba32[Math.Min(bytes.Length / 3, most)];
        for (var index = 0; index < palette.Length; index++)
        {
            palette[index] = new Rgba32(
                bytes[index * 3],
                bytes[(index * 3) + 1],
                bytes[(index * 3) + 2],
                transparency is not null && index < transparency.Length ? transparency[index] : byte.MaxValue);
        }

        return palette;
    }

    private static int NormalizeTransparentIndex(byte[] pixels, Rgba32[] palette, bool byLodepng)
    {
        var transparent = Array.FindIndex(palette, color => color.Alpha == 0);
        // The surface's palette has 256 colours, and loadImage takes the first after the file's for the transparent one when all of the file's are opaque.
        var cleared = transparent < 0 && byLodepng ? palette.Length : transparent;
        for (var index = 0; cleared > 0 && index < pixels.Length; index++)
        {
            if (pixels[index] == cleared)
            {
                pixels[index] = 0;
            }
        }

        return Math.Max(transparent, 0);
    }

    private static int GetInflatedLength(int width, int height, int bitDepth, int interlace)
    {
        var total = 0;
        var passCount = interlace == 0 ? 1 : 7;
        for (var pass = 0; pass < passCount; pass++)
        {
            var passWidth = interlace == 0 ? width : GetPassSize(width, PassStartX[pass], PassStepX[pass]);
            var passHeight = interlace == 0 ? height : GetPassSize(height, PassStartY[pass], PassStepY[pass]);
            if (passWidth != 0 && passHeight != 0)
            {
                total = checked(total + (passHeight * (1 + ((passWidth * bitDepth + 7) / 8))));
            }
        }

        return total;
    }

    private static int GetPassSize(int size, int start, int step) =>
        size <= start ? 0 : ((size - start - 1) / step) + 1;

    private static int ReadDimension(ReadOnlySpan<byte> data, string name)
    {
        var value = BinaryPrimitives.ReadUInt32BigEndian(data);
        if (value == 0 || value > int.MaxValue)
        {
            throw new InvalidDataException($"PNG {name} is outside supported bounds.");
        }

        return (int)value;
    }

    private static void EnsureAfterHeader(bool sawHeader, string chunk)
    {
        if (!sawHeader)
        {
            throw new InvalidDataException($"PNG {chunk} chunk appears before IHDR.");
        }
    }

    private static uint ComputeCrc(ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xedb88320u);
            }
        }

        return ~crc;
    }
}
