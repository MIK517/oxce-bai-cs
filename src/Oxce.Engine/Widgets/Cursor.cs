namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's game cursor (Cursor.cpp): a 9x13 pointer drawn over the frame in four shades from its base colour,
/// moved to the logical pointer by every mouse motion. <c>State::init</c> gives it the state's palette and cursor colour
/// (the compositor does, at the cycle that initialises the top).
/// </summary>
public sealed class Cursor : Surface
{
    public const int CursorWidth = 9;
    public const int CursorHeight = 13;

    public Cursor()
        : base(CursorWidth, CursorHeight)
    {
    }

    /// <summary>Cursor::getColor.</summary>
    public byte Color { get; private set; }

    /// <summary>Cursor::setColor.</summary>
    public override void SetColor(byte color)
    {
        Color = color;
        Invalidate();
    }

    /// <summary>Cursor::handle: a mouse motion moves the cursor to the floor of the logical pointer.</summary>
    public void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Kind != InterfaceActionKind.MouseMotion) return;
        MoveTo(action.PointerX, action.PointerY);
    }

    /// <summary>The cursor at the floor of a logical position: the pointer's, or while a map is dragged the place it is drawn at instead.</summary>
    internal void MoveTo(double x, double y)
    {
        SetX((int)Math.Floor(x));
        SetY((int)Math.Floor(y));
    }

    /// <summary>Cursor::draw: four nested pointer outlines, a shade up each, and the tip's pixel in the last shade.</summary>
    public override void Draw()
    {
        base.Draw();
        var buffer = Buffer!;
        var color = Color;
        int x1 = 0, y1 = 0, x2 = Width - 1, y2 = Height - 1;
        for (var i = 0; i < 4; ++i)
        {
            buffer.DrawLine(x1, y1, x1, y2, color);
            buffer.DrawLine(x1, y1, x2, Width - 1, color);
            x1++;
            y1 += 2;
            y2--;
            x2--;
            color = unchecked((byte)(color + 1));
        }
        SetPixel(4, 8, unchecked((byte)(color - 1)));
    }
}
