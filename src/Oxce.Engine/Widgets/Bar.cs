namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>Bar</c> (Bar.cpp): a bordered bar as long as the maximum times the scale, filled to the value
/// and the second value in their colours, the second on top unless set otherwise.
/// </summary>
public class Bar(int width, int height, int x = 0, int y = 0) : Surface(width, height, x, y)
{
    public byte Color { get; private set; }

    public byte SecondaryColor { get; private set; }

    /// <summary>The border's colour; 0 draws it in the colour plus 4.</summary>
    public byte BorderColor { get; private set; }

    public double Scale { get; private set; }

    public double Max { get; private set; }

    public double Value { get; private set; }

    public double Value2 { get; private set; }

    public bool SecondValueOnTop { get; set; } = true;

    public override void SetColor(byte color)
    {
        Color = color;
        Invalidate();
    }

    public override void SetSecondaryColor(byte color)
    {
        SecondaryColor = color;
        Invalidate();
    }

    /// <summary>Bar::setBorderColor: does not invalidate, as the reference's does not.</summary>
    public override void SetBorderColor(byte color) => BorderColor = color;

    public void SetScale(double scale)
    {
        Scale = scale;
        Invalidate();
    }

    public void SetMax(double max)
    {
        Max = max;
        Invalidate();
    }

    /// <summary>Bar::setValue: a negative value is 0.</summary>
    public void SetValue(double value)
    {
        Value = value < 0.0 ? 0.0 : value;
        Invalidate();
    }

    public void SetValue2(double value)
    {
        Value2 = value < 0.0 ? 0.0 : value;
        Invalidate();
    }

    public override void Draw()
    {
        base.Draw();
        // SDL_Rect's sizes are Uint16, so the casts and the height's decrement wrap as the reference's do.
        ushort w = unchecked((ushort)(ToUInt16(Scale * Max) + 1));
        ushort h = unchecked((ushort)Height);
        DrawRect(0, 0, w, h, BorderColor != 0 ? BorderColor : unchecked((byte)(Color + 4)));
        // SDL_FillRect cuts the rectangle to the surface, so a bar that is too long keeps a border at its right end.
        w = (ushort)(Math.Min(w, Width) - 1);
        h = unchecked((ushort)(h - 2));
        DrawRect(0, 1, w, h, 0);
        var (first, firstColor, second, secondColor) = SecondValueOnTop
            ? (Value, Color, Value2, SecondaryColor)
            : (Value2, SecondaryColor, Value, Color);
        DrawRect(0, 1, ToUInt16(Scale * first), h, firstColor);
        DrawRect(0, 1, ToUInt16(Scale * second), h, secondColor);
    }

    private static ushort ToUInt16(double value) => unchecked((ushort)(long)value);
}
