namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>Frame</c> (Frame.cpp): a shaded border of a given thickness, its middle line in the colour, a
/// thick one outlined in the colour block's darkest shade, around a background colour.
/// </summary>
public class Frame(int width, int height, int x = 0, int y = 0) : Surface(width, height, x, y)
{
    private bool _contrast;

    public byte Color { get; private set; }

    /// <summary>Frame::getSecondaryColor: the background inside the border.</summary>
    public byte SecondaryColor { get; private set; }

    public int Thickness { get; private set; } = 5;

    public override void SetColor(byte color)
    {
        Color = color;
        Invalidate();
    }

    /// <summary>Frame::setBorderColor: the same as the colour.</summary>
    public override void SetBorderColor(byte color) => SetColor(color);

    public override void SetSecondaryColor(byte color)
    {
        SecondaryColor = color;
        Invalidate();
    }

    public override void SetHighContrast(bool contrast)
    {
        _contrast = contrast;
        Invalidate();
    }

    public void SetThickness(int thickness)
    {
        Thickness = thickness;
        Invalidate();
    }

    public override void Draw()
    {
        base.Draw();
        int x = 0, y = 0, w = Width, h = Height;
        var mul = _contrast ? 2 : 1;
        var color = unchecked((byte)(Color + (1 + Thickness) * mul / 2));
        var darkest = (byte)(Color / 16 * 16 + 15);
        for (var i = 0; i < Thickness; i++)
        {
            DrawRect(x, y, w, h, Thickness > 5 && (i == 0 || i == Thickness - 1) ? darkest : color);
            color = unchecked((byte)(i < Thickness / 2 ? color - mul : color + mul));
            x++;
            y++;
            w = w >= 2 ? w - 2 : 1;
            h = h >= 2 ? h - 2 : 1;
        }
        DrawRect(x, y, w, h, SecondaryColor);
    }
}
