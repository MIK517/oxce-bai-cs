using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Oxce.Rendering;

/// <summary>
/// Managed representation of the engine's canonical 8-bit indexed surface.
/// Platform backends convert these indices and a 256-color palette for display.
/// </summary>
public sealed class IndexedSurface
{
    private readonly byte[] _pixels;

    public IndexedSurface(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Width = width;
        Height = height;
        _pixels = new byte[checked(width * height)];
    }

    private IndexedSurface(int width, int height, byte[] pixels) => (Width, Height, _pixels) = (width, height, pixels);

    /// <summary>A surface over an image's own pixels, to draw from without a second copy: drawing on it would change the image.</summary>
    public static IndexedSurface Over(int width, int height, ReadOnlyMemory<byte> pixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (pixels.Length != checked(width * height)) throw new ArgumentException("The pixels must fill the surface.", nameof(pixels));
        return new IndexedSurface(width, height, MemoryMarshal.TryGetArray(pixels, out var array) && array.Offset == 0 && array.Array!.Length == pixels.Length ? array.Array : pixels.ToArray());
    }

    public int Width { get; }

    public int Height { get; }

    public Span<byte> Pixels => _pixels;

    public Span<byte> GetRow(int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return _pixels.AsSpan(checked(y * Width), Width);
    }

    public byte GetPixel(int x, int y)
    {
        ValidateCoordinates(x, y);
        return _pixels[checked((y * Width) + x)];
    }

    public void SetPixel(int x, int y, byte color)
    {
        ValidateCoordinates(x, y);
        _pixels[checked((y * Width) + x)] = color;
    }

    public void Clear(byte color = 0) => _pixels.AsSpan().Fill(color);

    public void FillRectangle(int x, int y, int width, int height, byte color)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        var left = Math.Max(x, 0);
        var top = Math.Max(y, 0);
        var right = Math.Min((long)x + width, Width);
        var bottom = Math.Min((long)y + height, Height);
        if (left >= right || top >= bottom)
        {
            return;
        }

        for (var row = top; row < bottom; row++)
        {
            GetRow(row).Slice(left, checked((int)right - left)).Fill(color);
        }
    }

    public void DrawLine(int x1, int y1, int x2, int y2, byte color)
    {
        var deltaX = Math.Abs((long)x2 - x1);
        var stepX = x1 < x2 ? 1 : -1;
        var deltaY = -Math.Abs((long)y2 - y1);
        var stepY = y1 < y2 ? 1 : -1;
        var error = deltaX + deltaY;
        while (true)
        {
            SetPixelIfVisible(x1, y1, color);
            if (x1 == x2 && y1 == y2)
            {
                return;
            }

            var doubledError = error * 2;
            if (doubledError >= deltaY)
            {
                error += deltaY;
                x1 += stepX;
            }

            if (doubledError <= deltaX)
            {
                error += deltaX;
                y1 += stepY;
            }
        }
    }

    public void FillCircle(int centerX, int centerY, int radius, byte color)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        var top = Math.Max((long)centerY - radius, 0);
        var bottom = Math.Min((long)centerY + radius, Height - 1L);
        var radiusSquared = (double)radius * radius;
        for (var y = top; y <= bottom; y++)
        {
            var deltaY = y - centerY;
            var halfWidth = (long)Math.Floor(Math.Sqrt(radiusSquared - ((double)deltaY * deltaY)));
            var left = Math.Max((long)centerX - halfWidth, 0);
            var right = Math.Min((long)centerX + halfWidth, Width - 1L);
            if (left <= right)
            {
                GetRow((int)y).Slice((int)left, checked((int)(right - left + 1))).Fill(color);
            }
        }
    }

    public void FillPolygon(ReadOnlySpan<IndexedPoint> points, byte color)
    {
        if (points.Length < 3)
        {
            throw new ArgumentException("A filled polygon requires at least three points.", nameof(points));
        }

        const int stackIntersectionLimit = 128;
        double[]? rented = null;
        var intersections = points.Length <= stackIntersectionLimit
            ? stackalloc double[points.Length]
            : (rented = ArrayPool<double>.Shared.Rent(points.Length)).AsSpan(0, points.Length);
        try
        {
            FillPolygon(points, color, intersections);
        }
        finally
        {
            if (rented is not null) ArrayPool<double>.Shared.Return(rented);
        }
    }

    public void FillPolygon(ReadOnlySpan<IndexedPoint> points, byte color, Span<double> intersections)
    {
        if (points.Length < 3)
        {
            throw new ArgumentException("A filled polygon requires at least three points.", nameof(points));
        }
        if (intersections.Length < points.Length)
        {
            throw new ArgumentException("Polygon intersection scratch must match the point count.",
                nameof(intersections));
        }

        var minimumY = points[0].Y;
        var maximumY = points[0].Y;
        for (var index = 1; index < points.Length; index++)
        {
            minimumY = Math.Min(minimumY, points[index].Y);
            maximumY = Math.Max(maximumY, points[index].Y);
        }

        var top = Math.Max(minimumY, 0);
        var bottom = Math.Min(maximumY, Height - 1);
        for (var y = top; y <= bottom; y++)
        {
            var intersectionCount = 0;
            for (var index = 0; index < points.Length; index++)
            {
                var first = points[index];
                var second = points[(index + 1) % points.Length];
                if ((first.Y <= y && second.Y > y) || (second.Y <= y && first.Y > y))
                {
                    intersections[intersectionCount++] = first.X
                        + (((double)y - first.Y) * (second.X - first.X) / (second.Y - first.Y));
                }
            }

            intersections[..intersectionCount].Sort();
            for (var index = 0; index + 1 < intersectionCount; index += 2)
            {
                var left = Math.Max((long)Math.Ceiling(intersections[index]), 0);
                var right = Math.Min((long)Math.Floor(intersections[index + 1]), Width - 1L);
                if (left <= right)
                {
                    GetRow(y).Slice((int)left, checked((int)(right - left + 1))).Fill(color);
                }
            }
        }
    }

    /// <summary>
    /// SDL_gfx texturedPolygonMT, as Surface::drawTexturedPolygon uses it: scanlines from the
    /// polygon's top to bottom take 16.16 fixed-point edge intersections, and each span (its ends
    /// swapped when reversed) copies the texture tiled in screen space at
    /// <c>((x - dx) mod w, (y + dy) mod h)</c>. Colour 0 is the texture's colour key and is skipped.
    /// </summary>
    /// <param name="scratch">At least one element per point.</param>
    public void FillTexturedPolygon(ReadOnlySpan<IndexedPoint> points, IndexedSurface texture, int textureDx,
        int textureDy, Span<int> scratch)
    {
        ArgumentNullException.ThrowIfNull(texture);
        if (points.Length < 3) return;
        if (scratch.Length < points.Length)
            throw new ArgumentException("Polygon intersection scratch must match the point count.", nameof(scratch));
        var minimumY = points[0].Y;
        var maximumY = points[0].Y;
        for (var index = 1; index < points.Length; index++)
        {
            minimumY = Math.Min(minimumY, points[index].Y);
            maximumY = Math.Max(maximumY, points[index].Y);
        }
        for (var y = Math.Max(minimumY, 0); y <= Math.Min(maximumY, Height - 1); y++)
        {
            var count = 0;
            for (var index = 0; index < points.Length; index++)
            {
                var previous = points[index == 0 ? points.Length - 1 : index - 1];
                var current = points[index];
                int y1, y2, x1, x2;
                if (previous.Y < current.Y) (y1, y2, x1, x2) = (previous.Y, current.Y, previous.X, current.X);
                else if (previous.Y > current.Y) (y1, y2, x1, x2) = (current.Y, previous.Y, current.X, previous.X);
                else continue;
                if ((y >= y1 && y < y2) || (y == maximumY && y > y1 && y <= y2))
                    scratch[count++] = unchecked(65536 * (y - y1) / (y2 - y1) * (x2 - x1) + 65536 * x1);
            }
            scratch[..count].Sort();
            var row = GetRow(y);
            var textureRow = texture.GetRow(Modulo(y + textureDy, texture.Height));
            for (var index = 0; index + 1 < count; index += 2)
            {
                var left = scratch[index] + 1;
                left = (left >> 16) + ((left & 32768) >> 15);
                var right = scratch[index + 1] - 1;
                right = (right >> 16) + ((right & 32768) >> 15);
                if (left > right) (left, right) = (right, left);
                left = Math.Max(left, 0);
                right = Math.Min(right, Width - 1);
                for (var x = left; x <= right; x++)
                {
                    var color = textureRow[Modulo(x - textureDx, texture.Width)];
                    if (color != 0) row[x] = color;
                }
            }
        }

        static int Modulo(int value, int divisor)
        {
            var result = value % divisor;
            return result < 0 ? result + divisor : result;
        }
    }

    public void Blit(IndexedSurface source, int destinationX, int destinationY, bool transparent = true)
    {
        ArgumentNullException.ThrowIfNull(source);
        var sourceLeft = Math.Max(0, -destinationX);
        var sourceTop = Math.Max(0, -destinationY);
        var copyWidth = Math.Min(source.Width - sourceLeft, Width - Math.Max(destinationX, 0));
        var copyHeight = Math.Min(source.Height - sourceTop, Height - Math.Max(destinationY, 0));
        if (copyWidth <= 0 || copyHeight <= 0)
        {
            return;
        }

        var targetX = Math.Max(destinationX, 0);
        var targetY = Math.Max(destinationY, 0);
        for (var y = 0; y < copyHeight; y++)
        {
            var sourceRow = source.GetRow(sourceTop + y).Slice(sourceLeft, copyWidth);
            var targetRow = GetRow(targetY + y).Slice(targetX, copyWidth);
            if (!transparent)
            {
                sourceRow.CopyTo(targetRow);
                continue;
            }

            for (var x = 0; x < sourceRow.Length; x++)
            {
                if (sourceRow[x] != 0)
                {
                    targetRow[x] = sourceRow[x];
                }
            }
        }
    }

    public void BlitShaded(
        IndexedSurface source,
        int destinationX,
        int destinationY,
        int shade,
        bool rightHalfOnly = false,
        int replacementColorGroup = -1)
    {
        ArgumentNullException.ThrowIfNull(source);
        BlitShaded(
            source,
            0,
            0,
            source.Width,
            source.Height,
            destinationX,
            destinationY,
            shade,
            rightHalfOnly,
            replacementColorGroup);
    }

    public void BlitShaded(
        IndexedSurface source,
        int sourceX,
        int sourceY,
        int sourceWidth,
        int sourceHeight,
        int destinationX,
        int destinationY,
        int shade,
        bool rightHalfOnly = false,
        int replacementColorGroup = -1)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(sourceX);
        ArgumentOutOfRangeException.ThrowIfNegative(sourceY);
        ArgumentOutOfRangeException.ThrowIfNegative(sourceWidth);
        ArgumentOutOfRangeException.ThrowIfNegative(sourceHeight);
        if (sourceX > source.Width - sourceWidth || sourceY > source.Height - sourceHeight)
        {
            throw new ArgumentException("Source rectangle extends beyond the source surface.", nameof(sourceWidth));
        }

        if (replacementColorGroup is < -1 or > 15)
        {
            throw new ArgumentOutOfRangeException(nameof(replacementColorGroup));
        }

        var firstSourceX = rightHalfOnly ? sourceX + (sourceWidth / 2) : sourceX;
        // The columns that fall inside this surface.
        var firstX = Math.Max(firstSourceX, sourceX - destinationX);
        var width = Math.Min(sourceX + sourceWidth, Width - destinationX + sourceX) - firstX;
        if (width <= 0) return;
        for (var y = sourceY; y < sourceY + sourceHeight; y++)
        {
            var targetY = destinationY + y - sourceY;
            if ((uint)targetY >= (uint)Height)
            {
                continue;
            }

            ShadeRow(source.GetRow(y).Slice(firstX, width), GetRow(targetY).Slice(destinationX + firstX - sourceX, width), shade, replacementColorGroup);
        }
    }

    /// <summary>The same for the part of the sprite inside <paramref name="mask"/>.</summary>
    public void BlitShaded(IndexedSurface source, int destinationX, int destinationY, int shade, SurfaceRegion mask)
    {
        ArgumentNullException.ThrowIfNull(source);
        var part = mask.Intersect(new SurfaceRegion(destinationX, destinationY, destinationX + source.Width, destinationY + source.Height));
        if (!part.IsEmpty) BlitShaded(source, part.Left - destinationX, part.Top - destinationY, part.Right - part.Left, part.Bottom - part.Top, part.Left, part.Top, shade);
    }

    /// <summary>
    /// The pixels of <c>helper::StandardShade</c> and, with a colour group, <c>helper::ColorReplace</c>: 0 is transparent, and a shade that leaves the pixel's group is black (15).
    /// </summary>
    private static void ShadeRow(ReadOnlySpan<byte> source, Span<byte> target, int shade, int group)
    {
        var x = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var low = Vector128.Create((byte)(group < 0 ? 0xff : 0x0f));
            var color = Vector128.Create((byte)(group < 0 ? 0 : group << 4));
            var add = Vector128.Create(unchecked((byte)shade));
            var high = Vector128.Create((byte)0xf0);
            var black = Vector128.Create((byte)0x0f);
            for (; x <= source.Length - Vector128<byte>.Count; x += Vector128<byte>.Count)
            {
                var pixels = Vector128.Create(source.Slice(x, Vector128<byte>.Count));
                var transparent = Vector128.Equals(pixels, Vector128<byte>.Zero);
                if (transparent == Vector128<byte>.AllBitsSet) continue;
                var kept = pixels & low;
                var shaded = kept + add;
                var inGroup = Vector128.Equals((shaded ^ kept) & high, Vector128<byte>.Zero);
                var result = Vector128.ConditionalSelect(inGroup, shaded | color, black);
                var under = target.Slice(x, Vector128<byte>.Count);
                Vector128.ConditionalSelect(transparent, Vector128.Create(under), result).CopyTo(under);
            }
        }
        for (; x < source.Length; x++)
        {
            if (source[x] == 0) continue;
            var kept = group < 0 ? source[x] : (byte)(source[x] & 0x0f);
            var shaded = unchecked((byte)(kept + shade));
            target[x] = ((shaded ^ kept) & 0xf0) != 0 ? (byte)0x0f : group < 0 ? shaded : (byte)(group << 4 | shaded);
        }
    }

    public IndexedSurface Crop(int x, int y, int width, int height)
    {
        var result = new IndexedSurface(width, height);
        result.Blit(this, -x, -y, transparent: false);
        return result;
    }

    public void OffsetColors(int offset, int minimum = -1, int maximum = -1, int multiplier = 1)
    {
        ArgumentOutOfRangeException.ThrowIfZero(multiplier);

        for (var index = 0; index < _pixels.Length; index++)
        {
            var pixel = _pixels[index];
            if (pixel == 0)
            {
                continue;
            }

            var shifted = offset > 0 ? pixel * multiplier + offset : (pixel + offset) / multiplier;
            if (minimum != -1 && shifted < minimum)
            {
                shifted = minimum;
            }
            else if (maximum != -1 && shifted > maximum)
            {
                shifted = maximum;
            }

            _pixels[index] = unchecked((byte)shifted);
        }
    }

    public void OffsetColorBlocks(int offset, int blockSize, int multiplier = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(blockSize);
        ArgumentOutOfRangeException.ThrowIfZero(multiplier);

        for (var index = 0; index < _pixels.Length; index++)
        {
            var pixel = _pixels[index];
            if (pixel == 0)
            {
                continue;
            }

            var minimum = pixel / blockSize * blockSize;
            var maximum = minimum + blockSize;
            var shifted = offset > 0 ? pixel * multiplier + offset : (pixel + offset) / multiplier;
            _pixels[index] = unchecked((byte)Math.Clamp(shifted, minimum, maximum));
        }
    }

    public void InvertColors(byte midpoint)
    {
        for (var index = 0; index < _pixels.Length; index++)
        {
            var pixel = _pixels[index];
            if (pixel != 0)
            {
                _pixels[index] = unchecked((byte)(pixel + (2 * (midpoint - pixel))));
            }
        }
    }

    private void SetPixelIfVisible(int x, int y, byte color)
    {
        if ((uint)x < (uint)Width && (uint)y < (uint)Height)
        {
            _pixels[checked((y * Width) + x)] = color;
        }
    }

    private void ValidateCoordinates(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Width);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
    }
}

public readonly record struct IndexedPoint(int X, int Y);

/// <summary><c>GraphSubset</c>: a rectangle of a surface, without its right column and bottom row; it may reach outside.</summary>
public readonly record struct SurfaceRegion(int Left, int Top, int Right, int Bottom)
{
    public bool IsEmpty => Left >= Right || Top >= Bottom;

    public SurfaceRegion Intersect(SurfaceRegion other) => new(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));
}
