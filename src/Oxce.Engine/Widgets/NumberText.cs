using System.Globalization;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>NumberText</c> (NumberText.cpp): an unsigned number in built-in 3x5 digits, optionally with a
/// shaded border, offset to the colour.
/// </summary>
public class NumberText : Surface
{
    private static readonly string[] DigitRows =
    [
        "111101101101111", "010110010010111", "111001111100111", "111001111001111", "101101111001001",
        "111100111001111", "111100111101111", "111001001001001", "111101111101111", "111101111001111",
    ];

    private static readonly IndexedSurface[] Digits = BuildDigits();
    private static readonly IndexedSurface[] BorderedDigits = BuildBorderedDigits();

    public NumberText(int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
    }

    public uint Value { get; private set; }

    public byte Color { get; private set; }

    /// <summary>NumberText::setBordered: does not invalidate, as the reference's does not.</summary>
    public bool Bordered { get; set; }

    public void SetValue(uint value)
    {
        Value = value;
        Invalidate();
    }

    public override void SetColor(byte color)
    {
        Color = color;
        Invalidate();
    }

    /// <summary>NumberText::draw: the digits four pixels apart (a bordered digit too), then every pixel offset by the colour.</summary>
    public override void Draw()
    {
        base.Draw();
        var buffer = Buffer;
        if (buffer is null) return;
        var x = 0;
        Span<char> digits = stackalloc char[10];
        Value.TryFormat(digits, out var count, provider: CultureInfo.InvariantCulture);
        foreach (var digit in digits[..count])
        {
            buffer.BlitShaded((Bordered ? BorderedDigits : Digits)[digit - '0'], x, 0, 0);
            x += 3 + 1;
        }
        if (Color != 0) buffer.OffsetColors(Color);
    }

    private static IndexedSurface[] BuildDigits()
    {
        var digits = new IndexedSurface[10];
        for (var i = 0; i < 10; i++)
        {
            digits[i] = new IndexedSurface(3, 5);
            for (var p = 0; p < 15; p++)
            {
                if (DigitRows[i][p] == '1') digits[i].SetPixel(p % 3, p / 3, 1);
            }
        }
        return digits;
    }

    /// <summary>The bordered digits: shade 11 in the corners, 8 in the four cardinals, the digit in the middle.</summary>
    private static IndexedSurface[] BuildBorderedDigits()
    {
        var bordered = new IndexedSurface[10];
        for (var i = 0; i < 10; i++)
        {
            var surface = new IndexedSurface(5, 7);
            for (var j = 0; j <= 2; j += 2)
            {
                for (var k = 0; k <= 2; k += 2) surface.BlitShaded(Digits[i], j, k, 11);
            }
            for (var z = 0; z <= 2; z += 2)
            {
                surface.BlitShaded(Digits[i], z, 1, 8);
                surface.BlitShaded(Digits[i], 1, z, 8);
            }
            surface.BlitShaded(Digits[i], 1, 1, 0);
            bordered[i] = surface;
        }
        return bordered;
    }
}
