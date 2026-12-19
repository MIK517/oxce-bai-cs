namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>ScrollBar</c> (ScrollBar.cpp): the bar between a <see cref="TextList"/>'s up and down buttons,
/// a track (the list's background darkened by a colour block) and a hollow thumb sized and placed by the list's visible
/// rows and scroll, dragged with the left button and scrolling the list by the wheel. A combo box's track is shifted a colour up
/// from <c>Palette::backPos</c> instead.
/// </summary>
public class ScrollBar : InteractiveSurface
{
    private readonly Surface _track;
    private readonly Surface _thumb;
    private TextList? _list;
    private Surface? _background;
    private bool _pressed;
    private int _offset;

    public ScrollBar(int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
        _track = new Surface(width - 2, height, x + 1, y);
        _thumb = new Surface(width, height, x, y);
    }

    /// <summary>ScrollBar::getColor.</summary>
    public byte Color { get; private set; }

    /// <summary>The high contrast flag, which the reference keeps and never reads.</summary>
    public bool HighContrast { get; private set; }

    /// <summary>The thumb's rectangle in the bar (<c>_thumbRect</c>, as the last draw left it).</summary>
    public int ThumbY { get; private set; }

    public int ThumbHeight { get; private set; }

    /// <summary>The track and thumb surfaces, blitted over the bar.</summary>
    public Surface Track => _track;

    public Surface Thumb => _thumb;

    public override void SetX(int x)
    {
        base.SetX(x);
        _track.SetX(x + 1);
        _thumb.SetX(x);
    }

    public override void SetY(int y)
    {
        base.SetY(y);
        _track.SetY(y);
        _thumb.SetY(y);
    }

    public override void SetHeight(int height)
    {
        base.SetHeight(height);
        _track.SetHeight(height);
        _thumb.SetHeight(height);
        Invalidate();
    }

    public override void SetColor(byte color) => Color = color;

    public override void SetHighContrast(bool contrast) => HighContrast = contrast;

    /// <summary>ScrollBar::setTextList: the list the bar shows and scrolls.</summary>
    public void SetTextList(TextList? list) => _list = list;

    /// <summary>ScrollBar::setBackground: the surface the track copies.</summary>
    public void SetBackground(Surface? background) => _background = background;

    public override void SetPalette(Rendering.IndexedPalette palette)
    {
        base.SetPalette(palette);
        _track.SetPalette(palette);
        _thumb.SetPalette(palette);
    }

    /// <summary>ScrollBar::handle: while pressed, a motion or press scrolls the list to the thumb under the cursor.</summary>
    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.Handle(action);
        if (_pressed && action.Kind is InterfaceActionKind.MouseMotion or InterfaceActionKind.MouseButtonDown)
        {
            var list = RequireList();
            var cursorY = (int)(action.AbsoluteYMouse - Y);
            // fmath's Clamp: max then min, so it never throws.
            var y = Math.Min(Math.Max(cursorY + _offset, 0), Height - ThumbHeight + 1);
            var scale = (double)list.PhysicalRowCount / Height;
            list.ScrollTo((int)RoundHalfAway(y * scale));
        }
    }

    /// <summary>ScrollBar::blit: the bar, its track and thumb, redrawn at every blit.</summary>
    public override void Blit(Rendering.IndexedSurface target)
    {
        base.Blit(target);
        if (Visible && !Hidden)
        {
            _track.Blit(target);
            _thumb.Blit(target);
            Invalidate();
        }
    }

    /// <summary>ScrollBar::mousePress: the left button grabs the thumb (at the cursor, or centred on it off the thumb); the wheel scrolls.</summary>
    public override void MousePress(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.MousePress(action);
        if (action.Button == LeftButton)
        {
            var cursorY = (int)(action.AbsoluteYMouse - Y);
            _offset = cursorY >= ThumbY && cursorY < ThumbY + ThumbHeight ? ThumbY - cursorY : -ThumbHeight / 2;
            _pressed = true;
        }
        else if (action.Button == Text.WheelUp)
        {
            RequireList().ScrollUp(false, true);
        }
        else if (action.Button == Text.WheelDown)
        {
            RequireList().ScrollDown(false, true);
        }
    }

    /// <summary>ScrollBar::mouseRelease: the left button lets the thumb go.</summary>
    public override void MouseRelease(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.MouseRelease(action);
        if (action.Button == LeftButton)
        {
            _pressed = false;
            _offset = 0;
        }
    }

    /// <summary>ScrollBar::draw: the track, then the thumb.</summary>
    public override void Draw()
    {
        base.Draw();
        DrawTrack();
        DrawThumb();
    }

    private TextList RequireList() =>
        _list ?? throw new InvalidOperationException("ScrollBar without a text list, which the reference dereferences unchecked.");

    private void DrawTrack()
    {
        if (_background is null) return;
        _track.Copy(_background);
        if (RequireList().ComboBox is not null) _track.Buffer?.OffsetColors(+1, TextList.BackPos);
        else _track.Buffer?.OffsetColorBlocks(-5, 16);
    }

    /// <summary>ScrollBar::drawThumb: a bevelled hollow square; the rectangle's sizes are SDL_Rect's Uint16.</summary>
    private void DrawThumb()
    {
        var list = RequireList();
        var thumbW = (ushort)_thumb.Width;
        if (list.PhysicalRowCount == 0)
        {
            // TextList::clearList leaves the bar of an overflowing list visible. The reference then divides by the 0 rows and
            // converts infinity and NaN to integers (undefined); the thumb fills the bar (ADR 0049).
            ThumbY = 0;
            ThumbHeight = ushort.MaxValue;
        }
        else
        {
            var scale = (double)Height / list.PhysicalRowCount;
            ThumbY = (int)Math.Floor(list.Scroll * scale);
            ThumbHeight = (ushort)(int)Math.Ceiling(list.VisibleRows * scale);
        }

        _thumb.Buffer?.Clear();
        int sx = 0, sy = ThumbY;
        ushort sw = thumbW, sh = (ushort)ThumbHeight;
        sw--;
        sh--;
        _thumb.DrawRect(sx, sy, sw, sh, (byte)(Color + 2));
        sx++;
        sy++;
        _thumb.DrawRect(sx, sy, sw, sh, (byte)(Color + 5));
        sw--;
        sh--;
        _thumb.DrawRect(sx, sy, sw, sh, (byte)(Color + 4));

        _thumb.SetPixel(0, ThumbY, (byte)(Color + 1));
        _thumb.SetPixel(0, ThumbY + ThumbHeight - 1, (byte)(Color + 4));
        _thumb.SetPixel(thumbW - 1, ThumbY, (byte)(Color + 4));

        // Hollow it out.
        if (sh - 4 > 0)
        {
            sx++;
            sy++;
            sw -= 3;
            sh -= 3;
            _thumb.DrawRect(sx, sy, sw, sh, (byte)(Color + 5));
            sx++;
            sy++;
            _thumb.DrawRect(sx, sy, sw, sh, (byte)(Color + 2));
            sw--;
            sh--;
            _thumb.DrawRect(sx, sy, sw, sh, 0);

            _thumb.SetPixel(2 + thumbW - 1 - 4, ThumbY + 2 + ThumbHeight - 1 - 4, (byte)(Color + 1));
            _thumb.SetPixel(2, ThumbY + 2 + ThumbHeight - 1 - 4, (byte)(Color + 4));
            _thumb.SetPixel(2 + thumbW - 1 - 4, ThumbY + 2, (byte)(Color + 4));
        }
    }

    /// <summary>fmath's Round: half away from zero.</summary>
    private static double RoundHalfAway(double x) => x < 0.0 ? Math.Ceiling(x - 0.5) : Math.Floor(x + 0.5);
}
