using System.Buffers.Binary;
using Oxce.Core.Graphics;
using Oxce.Formats.Binary;

namespace Oxce.Formats.Images;

/// <summary>PCX images with one plane of 8 bits or one to four planes of 1 bit, as SDL_image 1.2's <c>IMG_LoadPCX_RW</c> gives them to <c>Surface::loadImage</c>.</summary>
public static class IndexedPcxCodec
{
    public const int DefaultMaximumPixels = 16 * 1024 * 1024;

    private const int HeaderSize = 128;
    private const int HeaderPaletteOffset = 16;
    private const int PaletteSize = 256 * 3;
    private const byte PaletteMark = 12;
    private const byte RunMark = 0xC0;

    /// <summary><c>IMG_isPCX</c>: ZSoft's mark, version 5, and rows that are run-length encoded or stored.</summary>
    internal static bool HasSignature(ReadOnlySpan<byte> data) => data.Length >= HeaderSize && data[0] == 10 && data[1] == 5 && data[2] <= 1;

    public static IndexedImageData Decode(BinaryDataReader input, int maxPixels = DefaultMaximumPixels)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentOutOfRangeException.ThrowIfNegative(maxPixels);
        var data = input.ReadMemory(input.Remaining).Span;
        if (!HasSignature(data)) throw new InvalidDataException("Input does not have a supported PCX header.");
        var bits = data[3];
        int planes = data[65];
        var width = ReadUInt16(data, 8) - ReadUInt16(data, 4) + 1;
        var height = ReadUInt16(data, 10) - ReadUInt16(data, 6) + 1;
        if (width <= 0 || height <= 0) throw new InvalidDataException("PCX dimensions are outside supported bounds.");
        if ((long)width * height > maxPixels) throw new InvalidDataException($"PCX declares {(long)width * height} pixels, exceeding the {maxPixels}-pixel limit.");
        if (!(bits == 8 && planes == 1 || bits == 1 && planes is >= 1 and <= 4)) throw new InvalidDataException("Only PCX images with 8-bit indices are supported.");

        var bytesPerPlane = ReadUInt16(data, 66);
        var row = new byte[planes * bytesPerPlane];
        var pixels = new byte[width * height];
        var position = HeaderSize;
        // A run goes on over the end of a row; one of no bytes goes on to the image's end, as the library's counter passes 0.
        long run = 0;
        byte value = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < row.Length; x++)
            {
                if (data[2] == 0)
                {
                    row[x] = Next(data);
                    continue;
                }
                if (run == 0)
                {
                    value = Next(data);
                    run = 1;
                    if (value >= RunMark)
                    {
                        run = value - RunMark;
                        if (run == 0) run = long.MaxValue;
                        value = Next(data);
                    }
                }
                row[x] = value;
                run--;
            }
            var target = pixels.AsSpan(y * width, width);
            if (bits == 8) row.AsSpan(0, Math.Min(width, row.Length)).CopyTo(target);
            else Combine(row, bytesPerPlane, planes, target);
        }
        return new IndexedImageData(width, height, pixels, bits == 8 ? ReadPalette(data, position) : ReadHeaderPalette(data, planes), originalTransparentIndex: 0);

        byte Next(ReadOnlySpan<byte> bytes) =>
            position < bytes.Length ? bytes[position++] : throw new InvalidDataException("PCX pixel data is truncated.");
    }

    // The library leaves out the padding by the bit's number and not by its place, so the pixels of the last byte are its low bits.
    private static void Combine(ReadOnlySpan<byte> row, int bytesPerPlane, int planes, Span<byte> target)
    {
        for (var plane = 0; plane < planes; plane++)
        {
            var x = 0;
            for (var index = 0; index < bytesPerPlane; index++)
            {
                for (var bit = 7; bit >= 0; bit--)
                {
                    if (index * 8 + bit >= target.Length) continue;
                    target[x++] |= (byte)((row[plane * bytesPerPlane + index] >> bit & 1) << plane);
                }
            }
        }
    }

    // After the pixels, behind the first byte of 12; without one, the last 768 bytes of the file.
    private static Rgba32[] ReadPalette(ReadOnlySpan<byte> data, int position)
    {
        var mark = data[position..].IndexOf(PaletteMark);
        return ReadColors(data[(mark >= 0 ? position + mark + 1 : Math.Max(data.Length - PaletteSize, 0))..], 256);
    }

    private static Rgba32[] ReadHeaderPalette(ReadOnlySpan<byte> data, int planes) => ReadColors(data[HeaderPaletteOffset..], 1 << planes);

    private static Rgba32[] ReadColors(ReadOnlySpan<byte> data, int count)
    {
        var palette = new Rgba32[256];
        Array.Fill(palette, new Rgba32(0, 0, 0));
        for (var index = 0; index < count && index * 3 + 2 < data.Length; index++)
            palette[index] = new Rgba32(data[index * 3], data[index * 3 + 1], data[index * 3 + 2]);
        palette[0] = palette[0] with { Alpha = 0 };
        return palette;
    }

    private static int ReadUInt16(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
}
