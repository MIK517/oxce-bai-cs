namespace Oxce.Engine.Widgets;

/// <summary>ArrowShape (ArrowButton.h).</summary>
public enum ArrowShape { None, BigUp, BigDown, SmallUp, SmallDown, SmallLeft, SmallRight }

/// <summary>The list an arrow button scrolls (TextList's <c>scrollUp</c> and <c>scrollDown</c>; S11's TextList).</summary>
public interface IArrowScrollList
{
    void ScrollUp(bool toMax, bool scrollByWheel = false);

    void ScrollDown(bool toMax, bool scrollByWheel = false);
}

/// <summary>
/// The reference's <c>ArrowButton</c> (ArrowButton.cpp): an <see cref="ImageButton"/> drawing a bevel and an arrow,
/// which scrolls its list every 50 ms while the left button holds it, to the end on a right click and a step on the
/// wheel.
/// </summary>
public class ArrowButton : ImageButton
{
    private readonly WidgetTimer _timer;
    private IArrowScrollList? _list;

    /// <param name="clock">
    /// The timer's clock until <see cref="ScreenState.Add(Surface)"/> sets <see cref="Clock"/> to
    /// <see cref="ScreenContext.Clock"/>; the tick count without one.
    /// </param>
    public ArrowButton(ArrowShape shape, int width, int height, int x = 0, int y = 0, Func<long>? clock = null)
        : base(width, height, x, y)
    {
        Shape = shape;
        Clock = clock ?? (static () => Environment.TickCount64);
        _timer = new WidgetTimer(50, () => Clock());
    }

    /// <summary>The scroll timer's clock (<c>slowTick</c>); a screen's <see cref="ScreenContext.Clock"/> once added.</summary>
    public Func<long> Clock { get; set; }

    public ArrowShape Shape { get; private set; }

    public bool IsScrolling => _timer.IsRunning;

    public override void SetColor(byte color)
    {
        base.SetColor(color);
        Invalidate();
    }

    public void SetShape(ArrowShape shape)
    {
        Shape = shape;
        Invalidate();
    }

    /// <summary>ArrowButton::setTextList.</summary>
    public void SetTextList(IArrowScrollList? list) => _list = list;

    /// <summary>ArrowButton::isButtonHandled: with a list, the left and right buttons only.</summary>
    protected override bool IsButtonHandled(byte button = 0) =>
        _list is not null ? button is LeftButton or RightButton : base.IsButtonHandled(button);

    /// <summary>ArrowButton::draw.</summary>
    public override void Draw()
    {
        base.Draw();
        var c = Color;
        int x = 0, y = 0, w = Width - 1, h = Height - 1;
        DrawRect(x, y, w, h, B(c + 2));
        x++;
        y++;
        DrawRect(x, y, w, h, B(c + 5));
        w--;
        h--;
        DrawRect(x, y, w, h, B(c + 4));
        SetPixel(0, 0, B(c + 1));
        SetPixel(0, Height - 1, B(c + 4));
        SetPixel(Width - 1, 0, B(c + 4));

        var color = c + 1;
        switch (Shape)
        {
            case ArrowShape.BigUp:
                DrawRect(5, 8, 3, 3, B(color));
                Triangle(2, 7, 9, -1, color);
                break;
            case ArrowShape.BigDown:
                DrawRect(5, 3, 3, 3, B(color));
                Triangle(2, 6, 9, 1, color);
                break;
            case ArrowShape.SmallUp:
                Triangle(1, 5, 9, -1, color + 2);
                Triangle(2, 5, 7, -1, color);
                break;
            case ArrowShape.SmallDown:
                Triangle(1, 2, 9, 1, color + 2);
                Triangle(2, 2, 7, 1, color);
                break;
            case ArrowShape.SmallLeft:
                SideTriangle(2, color + 2, right: false);
                SideTriangle(3, color, right: false);
                break;
            case ArrowShape.SmallRight:
                SideTriangle(7, color + 2, right: true);
                SideTriangle(6, color, right: true);
                break;
        }
    }

    /// <summary>ArrowButton::think: the scroll timer.</summary>
    public override void Think() => _timer.Think(Scroll);

    /// <summary>ArrowButton::mousePress: with a list, the left button starts the scroll timer and the wheel scrolls a step.</summary>
    public override void MousePress(InterfaceAction action)
    {
        base.MousePress(action);
        if (_list is null) return;
        if (action.Button == LeftButton) _timer.Start();
        else if (action.Button == Text.WheelUp) _list.ScrollUp(false, true);
        else if (action.Button == Text.WheelDown) _list.ScrollDown(false, true);
    }

    /// <summary>ArrowButton::mouseRelease: the left button stops the scroll timer.</summary>
    public override void MouseRelease(InterfaceAction action)
    {
        base.MouseRelease(action);
        if (_list is not null && action.Button == LeftButton) _timer.Stop();
    }

    /// <summary>ArrowButton::mouseClick: a right click scrolls a big arrow's list to the end.</summary>
    public override void MouseClick(InterfaceAction action)
    {
        base.MouseClick(action);
        if (_list is null || action.Button != RightButton) return;
        if (Shape == ArrowShape.BigUp) _list.ScrollUp(true);
        else if (Shape == ArrowShape.BigDown) _list.ScrollDown(true);
    }

    /// <summary>ArrowButton::scroll: a big arrow scrolls its list a step (the reference's unchecked list).</summary>
    private void Scroll()
    {
        if (Shape == ArrowShape.BigUp) RequireList().ScrollUp(false);
        else if (Shape == ArrowShape.BigDown) RequireList().ScrollDown(false);
    }

    private IArrowScrollList RequireList() =>
        _list ?? throw new InvalidOperationException("An arrow button without a list cannot scroll.");

    private static byte B(int color) => unchecked((byte)color);

    // Rows narrowing by 2 from width w, each a pixel up (step -1) or down (step 1), the last 1 wide.
    private void Triangle(int x, int y, int w, int step, int color)
    {
        for (; w > 1; w -= 2)
        {
            DrawRect(x, y, w, 1, B(color));
            x++;
            y += step;
        }
        DrawRect(x, y, w, 1, B(color));
    }

    // Columns 2 wide, growing by 2 in height from 1 at row 4, moving away from the point; the last 1 wide.
    private void SideTriangle(int x, int color, bool right)
    {
        int y = 4, h = 1;
        for (; h < 5; h += 2)
        {
            DrawRect(x, y, 2, h, B(color));
            x += right ? -2 : 2;
            y--;
        }
        if (right) x++;
        DrawRect(x, y, 1, h, B(color));
    }
}
