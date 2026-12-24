using System.Runtime.InteropServices;
using Oxce.Core.Graphics;

namespace Oxce.Rendering;

public static class IndexedFrameConverter
{
    public const int RgbaBytesPerPixel = 4;

    public static void ConvertToRgba32(
        IndexedSurface surface,
        IndexedPalette palette,
        Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(palette);
        var requiredLength = checked(surface.Pixels.Length * RgbaBytesPerPixel);
        if (destination.Length != requiredLength)
        {
            throw new ArgumentException(
                $"RGBA destination must contain exactly {requiredLength} bytes.",
                nameof(destination));
        }

        var pixels = surface.Pixels;
        var colors = palette.Colors;
        var target = MemoryMarshal.Cast<byte, Rgba32>(destination);
        for (var index = 0; index < pixels.Length; ++index) target[index] = colors[pixels[index]];
    }
}
