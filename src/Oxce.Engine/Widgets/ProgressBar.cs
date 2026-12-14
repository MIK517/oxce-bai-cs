namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>ProgressBar</c> (ProgressBar.cpp): a border around a transparent inside filled from the left by
/// its value as a percentage of the inner width.
/// </summary>
public class ProgressBar(int width, int height, int x = 0, int y = 0) : Surface(width, height, x, y)
{
    /// <summary>ProgressBar::getColor: the fill's colour, 32 at start.</summary>
    public byte Color { get; private set; } = 32;

    /// <summary>The border's colour, 1 at start; 0 draws the border in the colour plus 4.</summary>
    public byte BorderColor { get; private set; } = 1;

    /// <summary>ProgressBar::getValue: the percentage filled, never negative.</summary>
    public int Value { get; private set; }

    public override void SetColor(byte color)
    {
        Color = color;
        Invalidate();
    }

    /// <summary>ProgressBar::setBorderColor: unlike the colour and the value, it does not redraw.</summary>
    public override void SetBorderColor(byte color) => BorderColor = color;

    public void SetValue(int value)
    {
        Value = value < 0 ? 0 : value;
        Invalidate();
    }

    /// <summary>
    /// ProgressBar::draw: the border, the inside cleared to 0, then the fill. The inner sizes are SDL_Rect's Uint16, so a
    /// bar under 2 pixels wraps them; the fill's width is the inner width times the value over 100, also as a Uint16.
    /// </summary>
    public override void Draw()
    {
        base.Draw();
        DrawRect(0, 0, Width, Height, BorderColor != 0 ? BorderColor : (byte)(Color + 4));
        var innerWidth = (ushort)(Width - 2);
        var innerHeight = (ushort)(Height - 2);
        DrawRect(1, 1, innerWidth, innerHeight, 0);
        DrawRect(1, 1, unchecked(innerWidth * Value / 100), innerHeight, Color);
    }
}
