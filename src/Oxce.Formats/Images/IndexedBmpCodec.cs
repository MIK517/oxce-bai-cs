using System.Buffers.Binary;
using Oxce.Core.Graphics;
using Oxce.Formats.Binary;

namespace Oxce.Formats.Images;

/// <summary>
/// Indexed BMP images as SDL_image 1.2.13 reads them (<c>IMG_bmp.c</c>): 1, 4 and 8 bits a pixel, and run-length encoded rows, whose encoding (BI_RLE8 or BI_RLE4) counts whatever the bits say.
/// Any other encoding is read as none. The planes and the number of colours count for nothing: the palette is the 256 colours after the header, which run on into the pixels when the file has fewer.
/// </summary>
public static class IndexedBmpCodec
{
    private const int Os2HeaderSize = 12;
    private const int PaletteSize = 256;
    private const uint RunLength8 = 1;
    private const uint RunLength4 = 2;

    public const int DefaultMaximumPixels = 16 * 1024 * 1024;

    public static IndexedImageData Decode(
        BinaryDataReader input,
        int maxPixels = DefaultMaximumPixels)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentOutOfRangeException.ThrowIfNegative(maxPixels);
        var data = input.ReadMemory(input.Remaining).Span;
        if (data.Length < 14 + Os2HeaderSize || data[0] != 'B' || data[1] != 'M')
        {
            throw new InvalidDataException("Input does not have a supported BMP header.");
        }

        var pixelOffset = ReadNonNegativeInt32(data[10..], "pixel offset");
        var dibSize = ReadNonNegativeInt32(data[14..], "DIB header size");
        // The fields of any other header than OS/2's are where Windows' has them, whatever its size.
        var os2 = dibSize == Os2HeaderSize;
        if (!os2 && data.Length < 54)
        {
            throw new InvalidDataException("BMP DIB header is truncated.");
        }

        var width = os2 ? BinaryPrimitives.ReadUInt16LittleEndian(data[18..]) : BinaryPrimitives.ReadInt32LittleEndian(data[18..]);
        var storedHeight = os2 ? BinaryPrimitives.ReadUInt16LittleEndian(data[20..]) : BinaryPrimitives.ReadInt32LittleEndian(data[22..]);
        if (width <= 0 || storedHeight == 0 || storedHeight == int.MinValue)
        {
            throw new InvalidDataException("BMP dimensions are outside supported bounds.");
        }

        var height = Math.Abs(storedHeight);
        var pixelCount = checked(width * height);
        if (pixelCount > maxPixels)
        {
            throw new InvalidDataException(
                $"BMP declares {pixelCount} pixels, exceeding the {maxPixels}-pixel limit.");
        }

        var bits = BinaryPrimitives.ReadUInt16LittleEndian(data[(os2 ? 24 : 28)..]);
        var compression = os2 ? 0 : BinaryPrimitives.ReadUInt32LittleEndian(data[30..]);
        if (bits is not (1 or 4 or 8))
        {
            throw new InvalidDataException("Only indexed BMP images of 1, 4 or 8 bits are supported.");
        }

        var encoded = compression is RunLength8 or RunLength4;
        var rowStride = (int)(((long)width * bits + 31) / 32 * 4);
        // The last row's padding may be missing, but for 8 bits, whose rows are read with it.
        var lastRow = bits == 8 ? rowStride : (int)(((long)width * bits + 7) / 8);
        if (pixelOffset > data.Length || !encoded && pixelOffset + ((long)rowStride * (height - 1)) + lastRow > data.Length)
        {
            throw new InvalidDataException("BMP pixel data is truncated.");
        }

        var palette = new Rgba32[PaletteSize];
        for (var index = 0; index < PaletteSize; index++)
        {
            var offset = 14L + dibSize + (index * (os2 ? 3 : 4));
            palette[index] = new Rgba32(At(data, offset + 2), At(data, offset + 1), At(data, offset));
        }

        palette[0] = palette[0] with { Alpha = 0 };
        var pixels = new byte[pixelCount];
        if (encoded) ReadRuns(data[pixelOffset..], pixels, width, height, compression == RunLength8);
        for (var y = 0; !encoded && y < height; y++)
        {
            var sourceY = storedHeight < 0 ? y : height - 1 - y;
            var source = data.Slice(pixelOffset + (sourceY * rowStride), lastRow);
            var row = pixels.AsSpan(y * width, width);
            if (bits == 8) source[..width].CopyTo(row);
            else
            {
                // The first pixel is in a byte's highest bits.
                for (var x = 0; x < width; x++) row[x] = (byte)(source[x * bits / 8] >> (8 - bits - (x * bits % 8)) & ((1 << bits) - 1));
            }
        }

        return new IndexedImageData(width, height, pixels, palette, originalTransparentIndex: 0);

        // What a palette lacks at the file's end is black.
        static byte At(ReadOnlySpan<byte> data, long offset) => offset < data.Length ? data[(int)offset] : (byte)0;
    }

    /// <summary>
    /// <c>readRlePixels</c>: from the bottom row up, whatever the sign of the height. What runs past a row's end goes on in the padding and the row below it, as in the library's surface; what falls
    /// outside the image is left out, and the encoding must reach its end mark.
    /// </summary>
    private static void ReadRuns(ReadOnlySpan<byte> data, Span<byte> pixels, int width, int height, bool eightBits)
    {
        var pitch = (width + 3L) & ~3L;
        var (row, column, read) = (height - 1L, 0L, 0);
        while (true)
        {
            int count = Next(data);
            if (count != 0)
            {
                var value = Next(data);
                Write(pixels, value, default, count);
                continue;
            }
            count = Next(data);
            switch (count)
            {
                case 0:
                    (row, column) = (row - 1, 0);
                    break;
                case 1:
                    return;
                case 2:
                    column += Next(data);
                    row -= Next(data);
                    break;
                default:
                    var length = eightBits ? count : (count + 1) / 2;
                    // A literal run is padded to an even number of bytes.
                    if (length + (length & 1) > data.Length - read) throw Truncated();
                    Write(pixels, 0, data.Slice(read, length), count);
                    read += length + (length & 1);
                    break;
            }
        }

        byte Next(ReadOnlySpan<byte> data) => read < data.Length ? data[read++] : throw Truncated();

        void Write(Span<byte> pixels, byte repeated, ReadOnlySpan<byte> literal, int count)
        {
            var start = row * pitch + column;
            column += count;
            if (start + count <= 0 || start >= pitch * height) return;
            for (var index = 0; index < count; index++)
            {
                var value = literal.IsEmpty ? repeated : literal[eightBits ? index : index / 2];
                if (!eightBits) value = (byte)((index & 1) == 0 ? value >> 4 : value & 0x0F);
                var at = start + index;
                if (at >= 0 && at < pitch * height && at % pitch < width) pixels[(int)(at / pitch * width + at % pitch)] = value;
            }
        }

        static InvalidDataException Truncated() => new("BMP run-length encoded pixels are truncated.");
    }

    private static int ReadNonNegativeInt32(ReadOnlySpan<byte> data, string name)
    {
        var value = BinaryPrimitives.ReadInt32LittleEndian(data);
        if (value < 0)
        {
            throw new InvalidDataException($"BMP {name} is outside supported bounds.");
        }

        return value;
    }
}
