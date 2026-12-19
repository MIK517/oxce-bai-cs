using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>TextList.h's ArrowOrientation: the arrow columns' up and down, or left and right, shapes.</summary>
public enum ArrowOrientation { Vertical, Horizontal }

/// <summary>
/// The reference's <c>TextList</c> (TextList.cpp): the columns, the rows of <see cref="Text"/> cells laid out as
/// <c>addRow</c> lays them out, scrolling with the up and down buttons, the <see cref="ScrollBar"/>, the wheel and Page Up
/// and Down, the arrow columns, and selection over a background.
/// <see cref="ComboBox"/>'s list shifts its selector a colour up instead of darkening it.
/// </summary>
public class TextList : InteractiveSurface, IArrowScrollList
{
    private readonly List<ArrowButton> _arrowLeft = [];
    private readonly List<ArrowButton> _arrowRight = [];
    private int _arrowPos = -1;
    private ArrowOrientation _arrowType;
    private Action<InterfaceAction>? _leftClick;
    private Action<InterfaceAction>? _leftPress;
    private Action<InterfaceAction>? _leftRelease;
    private Action<InterfaceAction>? _rightClick;
    private Action<InterfaceAction>? _rightPress;
    private Action<InterfaceAction>? _rightRelease;

    private readonly List<List<Text>> _texts = [];
    private readonly List<int> _rows = [];
    private readonly List<int> _columns = [];
    private readonly Dictionary<int, TextHorizontalAlign> _align = [];
    private RuntimeFont? _big;
    private RuntimeFont? _small;
    private RuntimeFont? _font;
    private RuntimeLanguage? _language;
    private UiOptions _ui = new();

    private bool _contrast;

    public TextList(int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
        Up = new ArrowButton(ArrowShape.BigUp, 13, 14, X + Width + _scrollPos, Y);
        Up.SetVisible(false);
        Up.SetTextList(this);
        Down = new ArrowButton(ArrowShape.BigDown, 13, 14, X + Width + _scrollPos, Y + Height - 14);
        Down.SetVisible(false);
        Down.SetTextList(this);
        var h = Math.Max(Down.Y - Up.Y - Up.Height, 1);
        ScrollBar = new ScrollBar(Up.Width, h, X + Width + _scrollPos, Up.Y + Up.Height);
        ScrollBar.SetVisible(false);
        ScrollBar.SetTextList(this);
    }

    private int _scrollPos = 4;

    /// <summary>The list's up arrow button, beside its right edge (<c>_up</c>).</summary>
    public ArrowButton Up { get; }

    /// <summary>The list's down arrow button, beside its right edge at the bottom (<c>_down</c>).</summary>
    public ArrowButton Down { get; }

    /// <summary>The list's scroll bar between the up and down buttons (<c>_scrollbar</c>).</summary>
    public ScrollBar ScrollBar { get; }

    /// <summary>TextList::getScrollbarColor.</summary>
    public int ScrollbarColor => ScrollBar.Color;

    /// <summary>TextList::isScrollbarVisible.</summary>
    public bool IsScrollbarVisible => ScrollBar.Visible;

    public byte Color { get; private set; }

    public byte SecondaryColor { get; private set; }

    public bool WordWrap { get; set; }

    public bool Dot { get; set; }

    public bool DotFirstColumn { get; set; }

    public bool Condensed { get; set; }

    public bool Flooding { get; set; }

    public bool IgnoreSeparators { get; set; }

    public int Margin { get; set; }

    /// <summary>TextList::getVisibleRows.</summary>
    public int VisibleRows { get; private set; }

    /// <summary>TextList::getScroll: the first visible physical row.</summary>
    public int Scroll { get; private set; }

    /// <summary>TextList::getTexts: the text rows.</summary>
    public int TextRowCount => _texts.Count;

    /// <summary>TextList::getRowsDoNotUse: the physical rows, a wrapped text row counting once per line.</summary>
    public int PhysicalRowCount => _rows.Count;

    /// <summary>TextList::getLastRowIndex.</summary>
    public int LastRowIndex => _texts.Count - 1;

    /// <summary>The cell's <see cref="Text"/> (the reference's <c>_texts[row][column]</c>).</summary>
    public Text Cell(int row, int column) => _texts[row][column];

    /// <summary>The number of cells in a text row (the reference's <c>_texts[row].size()</c>).</summary>
    public int CellCount(int row) => _texts[row].Count;

    /// <summary>TextList::getCellText.</summary>
    public string GetCellText(int row, int column) => _texts[row][column].Content;

    /// <summary>TextList::setCellText.</summary>
    public void SetCellText(int row, int column, string text)
    {
        _texts[row][column].SetText(text);
        Invalidate();
    }

    /// <summary>TextList::setCellColor.</summary>
    public void SetCellColor(int row, int column, byte color)
    {
        _texts[row][column].SetColor(color);
        Invalidate();
    }

    /// <summary>TextList::setRowColor.</summary>
    public void SetRowColor(int row, byte color)
    {
        foreach (var text in _texts[row]) text.SetColor(color);
        Invalidate();
    }

    /// <summary>TextList::getColumnX.</summary>
    public int GetColumnX(int column) => X + _texts[0][column].X;

    /// <summary>TextList::getRowY.</summary>
    public int GetRowY(int row) => Y + _texts[row][0].Y;

    /// <summary>TextList::getTextHeight.</summary>
    public int GetTextHeight(int row) => _texts[row][0].GetTextHeight();

    /// <summary>TextList::getNumTextLines.</summary>
    public int GetNumTextLines(int row) => _texts[row][0].LineCount;

    /// <summary>TextList::setColumns.</summary>
    public void SetColumns(params int[] widths)
    {
        _columns.Clear();
        _columns.AddRange(widths);
    }

    /// <summary>TextList::setAlign: column -1 sets every column.</summary>
    public void SetAlign(TextHorizontalAlign align, int column = -1)
    {
        if (column == -1)
        {
            for (var i = 0; i < _columns.Count; ++i) _align[i] = align;
        }
        else
        {
            _align[column] = align;
        }
    }

    /// <summary>TextList::setColor: the existing cells too, and the colour of the cells added afterwards.</summary>
    public override void SetColor(byte color)
    {
        Color = color;
        Up.SetColor(color);
        Down.SetColor(color);
        ScrollBar.SetColor(color);
        foreach (var row in _texts)
            foreach (var text in row) text.SetColor(color);
    }

    /// <summary>TextList::setSecondaryColor: only the cells added afterwards.</summary>
    public override void SetSecondaryColor(byte color) => SecondaryColor = color;

    public override void SetHighContrast(bool contrast)
    {
        _contrast = contrast;
        foreach (var row in _texts)
            foreach (var text in row) text.SetHighContrast(contrast);
        ScrollBar.SetHighContrast(contrast);
    }

    public override void SetPalette(IndexedPalette palette)
    {
        base.SetPalette(palette);
        foreach (var button in _arrowLeft) button.SetPalette(palette);
        foreach (var button in _arrowRight) button.SetPalette(palette);
        _selector?.SetPalette(palette);
        Up.SetPalette(palette);
        Down.SetPalette(palette);
        ScrollBar.SetPalette(palette);
        foreach (var row in _texts)
            foreach (var text in row) text.SetPalette(palette);
    }

    /// <summary>TextList::initText: draws small.</summary>
    public override void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language, UiOptions ui)
    {
        _big = big;
        _small = small;
        _font = small;
        _language = language;
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        NewSelector();
        UpdateVisible();
    }

    public void SetBig()
    {
        _font = _big;
        NewSelector();
        UpdateVisible();
    }

    public void SetSmall()
    {
        _font = _small;
        NewSelector();
        UpdateVisible();
    }

    public override void SetHeight(int height)
    {
        base.SetHeight(height);
        SetY(Y);
        ScrollBar.SetHeight(Math.Max(Down.Y - Up.Y - Up.Height, 1));
        UpdateVisible();
    }

    /// <summary>TextList::addRow: one cell per column (one empty cell when no text is given).</summary>
    public void AddRow(params string[] cells)
    {
        var font = _font ?? throw new InvalidOperationException("TextList.AddRow before InitText.");
        var cols = cells.Length;
        var ncols = cols > 0 ? cols : 1;
        var temp = new List<Text>(ncols);
        int rowX = 0, rowY = 0, rows = 1, rowHeight = 0;
        if (_texts.Count != 0)
        {
            var last = _texts[^1][0];
            rowY = last.Y + last.Height + font.Spacing;
        }

        for (var i = 0; i < ncols; ++i)
        {
            var width = Flooding ? 340 : Column(i);
            var txt = new Text(width, font.Height, Margin + rowX, rowY);
            if (Palette is not null) txt.SetPalette(Palette);
            txt.InitText(_big!, _small!, _language!, _ui);
            txt.SetColor(Color);
            txt.SetSecondaryColor(SecondaryColor);
            var align = _align.GetValueOrDefault(i);
            if (align != TextHorizontalAlign.Left) txt.SetAlign(align);
            txt.SetHighContrast(_contrast);
            if (font == _big) txt.SetBig(); else txt.SetSmall();
            if (cols > 0) txt.SetText(cells[i]);
            var vmargin = font.Height - txt.GetTextHeight();
            if (WordWrap && txt.GetTextWidth() > txt.Width)
            {
                txt.SetWordWrap(true, true, IgnoreSeparators);
                rows = Math.Max(rows, txt.LineCount);
            }

            rowHeight = Math.Max(rowHeight, txt.GetTextHeight() + vmargin);

            if (Dot && (!DotFirstColumn || i == 0))
            {
                var buf = txt.Content;
                var w = txt.GetTextWidth();
                // Unsigned in the reference: the loop ends when the width reaches the column's.
                while ((uint)w < (uint)Column(i))
                {
                    if (align != TextHorizontalAlign.Right)
                    {
                        var fill = i < cols - 1 ? '.' : ' ';
                        w += font.GetChar(fill).Width + font.Spacing;
                        buf += fill;
                    }

                    if (align != TextHorizontalAlign.Left)
                    {
                        var fill = i > 0 ? '.' : ' ';
                        w += font.GetChar(fill).Width + font.Spacing;
                        buf = fill + buf;
                    }
                }

                txt.SetText(buf);
            }

            temp.Add(txt);
            rowX += Condensed ? txt.GetTextWidth() : Column(i);
        }

        // As the reference: only the given cells get the row's height.
        for (var i = 0; i < cols; ++i) temp[i].SetHeight(rowHeight);

        _texts.Add(temp);
        for (var i = 0; i < rows; ++i) _rows.Add(_texts.Count - 1);

        // The arrow buttons, positioned on the screen, not in the list.
        if (_arrowPos != -1)
        {
            var vertical = _arrowType == ArrowOrientation.Vertical;
            var a1 = new ArrowButton(vertical ? ArrowShape.SmallUp : ArrowShape.SmallLeft, 11, 8, X + _arrowPos, Y, () => Up.Clock());
            a1.SetListButton();
            if (Palette is not null) a1.SetPalette(Palette);
            a1.SetColor(Up.Color);
            a1.OnMouseClick(_leftClick, 0);
            a1.OnMousePress(_leftPress);
            a1.OnMouseRelease(_leftRelease);
            _arrowLeft.Add(a1);
            var a2 = new ArrowButton(vertical ? ArrowShape.SmallDown : ArrowShape.SmallRight, 11, 8, X + _arrowPos + 12, Y, () => Up.Clock());
            a2.SetListButton();
            if (Palette is not null) a2.SetPalette(Palette);
            a2.SetColor(Up.Color);
            a2.OnMouseClick(_rightClick, 0);
            a2.OnMousePress(_rightPress);
            a2.OnMouseRelease(_rightRelease);
            _arrowRight.Add(a2);
        }

        Invalidate();
        UpdateArrows();
    }

    /// <summary>TextList::removeLastRow.</summary>
    public void RemoveLastRow()
    {
        if (_texts.Count != 0) _texts.RemoveAt(_texts.Count - 1);
        if (_rows.Count != 0)
        {
            var toRemove = _rows[^1];
            while (_rows.Count != 0 && _rows[^1] == toRemove) _rows.RemoveAt(_rows.Count - 1);
        }

        if (_arrowPos != -1)
        {
            if (_arrowLeft.Count != 0) _arrowLeft.RemoveAt(_arrowLeft.Count - 1);
            if (_arrowRight.Count != 0) _arrowRight.RemoveAt(_arrowRight.Count - 1);
        }

        Invalidate();
        UpdateArrows();
    }

    /// <summary>TextList::setScrolling's flag.</summary>
    public bool Scrolling { get; set; } = true;

    /// <summary>Options::mousewheelSpeed, read live from the options <see cref="InitText"/> gave.</summary>
    public int MousewheelSpeed => _ui.MousewheelSpeed;

    /// <summary>TextList::scrollUp: one row (or <paramref name="howMany"/>, or the wheel's speed) up, or to the top.</summary>
    public void ScrollUp(bool toMax, bool scrollByWheel = false) => ScrollUp(toMax, scrollByWheel, 1);

    public void ScrollUp(bool toMax, bool scrollByWheel, int howMany)
    {
        if (!Scrolling) return;
        if (_rows.Count > VisibleRows && Scroll > 0)
        {
            if (toMax) ScrollTo(0);
            else ScrollTo(Scroll - Math.Min(scrollByWheel ? MousewheelSpeed : howMany, Scroll));
        }
    }

    /// <summary>TextList::scrollDown: one row (or <paramref name="howMany"/>, or the wheel's speed) down, or to the bottom.</summary>
    public void ScrollDown(bool toMax, bool scrollByWheel = false) => ScrollDown(toMax, scrollByWheel, 1);

    public void ScrollDown(bool toMax, bool scrollByWheel, int howMany)
    {
        if (!Scrolling) return;
        if (_rows.Count > VisibleRows && Scroll < _rows.Count - VisibleRows)
        {
            if (toMax) ScrollTo(_rows.Count - VisibleRows);
            else ScrollTo(Scroll + (scrollByWheel ? MousewheelSpeed : howMany));
        }
    }

    /// <summary>TextList::scrollTo: clamped to the last full page, drawn at once (the arrows' update comes with them).</summary>
    public void ScrollTo(int scroll)
    {
        if (!Scrolling) return;
        if (_rows.Count <= VisibleRows) return;
        // The reference's scroll is a size_t: a negative one wraps and goes to the last page.
        Scroll = scroll < 0 ? _rows.Count - VisibleRows : Math.Min(scroll, _rows.Count - VisibleRows);
        Draw();
        UpdateArrows();
    }

    /// <summary>TextList::setScrolling: the flag, and the buttons' distance from the right edge.</summary>
    public void SetScrolling(bool scrolling, int scrollPos = 4)
    {
        Scrolling = scrolling;
        if (scrollPos != _scrollPos)
        {
            _scrollPos = scrollPos;
            Up.SetX(X + Width + _scrollPos);
            Down.SetX(X + Width + _scrollPos);
            ScrollBar.SetX(X + Width + _scrollPos);
        }
    }

    /// <summary>TextList::setX: the buttons follow.</summary>
    public override void SetX(int x)
    {
        base.SetX(x);
        Up.SetX(X + Width + _scrollPos);
        Down.SetX(X + Width + _scrollPos);
        ScrollBar.SetX(X + Width + _scrollPos);
        _selector?.SetX(X);
    }

    /// <summary>TextList::setY: the up button at the top, the down button 14 pixels above the bottom.</summary>
    public override void SetY(int y)
    {
        base.SetY(y);
        Up.SetY(Y);
        Down.SetY(Y + Height - 14);
        ScrollBar.SetY(Up.Y + Up.Height);
        _selector?.SetY(Y);
    }

    /// <summary>
    /// Options::changeValueByMouseWheel, read as <see cref="MousewheelSpeed"/> is: non-zero keeps the wheel off the arrow columns.
    /// </summary>
    public int ChangeValueByMouseWheel => _ui.ChangeValueByMouseWheel;

    /// <summary>TextList::getArrowsLeftEdge and getArrowsRightEdge (0 until the arrow columns set them).</summary>
    public int ArrowsLeftEdge { get; private set; }

    public int ArrowsRightEdge { get; private set; }

    private int _noScrollLeftEdge;
    private int _noScrollRightEdge;

    /// <summary>TextList::setNoScrollArea: screen x range where the wheel does not scroll (only with a right edge above 0).</summary>
    public void SetNoScrollArea(int left, int right)
    {
        _noScrollLeftEdge = left;
        _noScrollRightEdge = right;
    }

    /// <summary>TextList::isInsideNoScrollArea.</summary>
    public bool IsInsideNoScrollArea(double x)
    {
        // The reference takes an int: the pointer is truncated at the call.
        var xi = (int)x;
        return _noScrollRightEdge > 0 && _noScrollLeftEdge <= xi && xi <= _noScrollRightEdge;
    }

    /// <summary>
    /// The reference reads <c>_rows[_scroll]</c> unchecked; a scroll left past the rows (by <c>removeLastRow</c> on the
    /// last page) is refused.
    /// </summary>
    private void RequireScrollInRows()
    {
        if (Scroll >= _rows.Count)
            throw new NotSupportedException("TextList: the scroll is past the rows (rows removed while scrolled), which the reference reads past _rows.");
    }

    /// <summary>The reference reads <c>_arrowLeft[i]</c> unchecked; a row added before the arrow column was set has none.</summary>
    private void RequireArrows(int row)
    {
        if (row >= _arrowLeft.Count)
            throw new NotSupportedException("TextList: a row without arrow buttons (added before SetArrowColumn), which the reference reads past _arrowLeft.");
    }

    /// <summary>TextList::handle: the list, its buttons and scroll bar, the arrows of the rows on screen, then Page Up and Down.</summary>
    public override void Handle(InterfaceAction action)
    {
        base.Handle(action);
        Up.Handle(action);
        Down.Handle(action);
        ScrollBar.Handle(action);
        if (_arrowPos != -1 && _rows.Count != 0)
        {
            RequireScrollInRows();
            var startArrowIdx = _rows[Scroll];
            // The arrows of a first, partly visible text row are off the screen.
            if (Scroll > 0 && _rows[Scroll] == _rows[Scroll - 1]) ++startArrowIdx;
            var endArrowIdx = _rows[Scroll] + 1;
            var endRow = Math.Min(_rows.Count, Scroll + VisibleRows);
            for (var i = Scroll + 1; i < endRow; ++i)
                if (_rows[i] != _rows[i - 1]) ++endArrowIdx;
            for (var i = startArrowIdx; i < endArrowIdx; ++i)
            {
                RequireArrows(i);
                _arrowLeft[i].Handle(action);
                _arrowRight[i].Handle(action);
            }
        }

        // Scrolling by keyboard. The reference tests the screen before the key; both are side-effect free.
        if (action.Kind == InterfaceActionKind.KeyDown && action.Key is KeyPageDown or KeyPageUp && _rows.Count > VisibleRows
            && (RequireScreenTest() || IsMouseCursorOverMe()))
        {
            if (action.Key == KeyPageDown) ScrollDown(false, false, VisibleRows);
            else ScrollUp(false, false, VisibleRows);
        }
    }

    /// <summary>SDLK_PAGEUP and SDLK_PAGEDOWN as the actions carry them (SDL3's codes).</summary>
    public const int KeyPageUp = 0x4000004b;

    public const int KeyPageDown = 0x4000004e;

    /// <summary>State::hasOnlyOneScrollableTextList of the screen the list was added to, which <see cref="ScreenState.Add(Surface)"/> sets.</summary>
    public Func<bool>? HasOnlyOneScrollableTextList { get; set; }

    /// <summary>
    /// State::getCursorX and getCursorY: the game cursor, which <see cref="ScreenState.Add(Surface)"/> hooks to the context's
    /// (<see cref="ScreenContext.CursorPosition"/>, the compositor's <see cref="Cursor"/>).
    /// </summary>
    public Func<(int X, int Y)>? CursorPosition { get; set; }

    private bool RequireScreenTest() => (HasOnlyOneScrollableTextList
        ?? throw new InvalidOperationException("TextList: Page Up or Down on a list not added to a screen, whose state the reference reads."))();

    /// <summary>TextList::isMouseCursorOverMe: the cursor inside the list, its edges included.</summary>
    public bool IsMouseCursorOverMe()
    {
        var (cx, cy) = (CursorPosition
            ?? throw new NotSupportedException("TextList: Page Up or Down with several scrollable lists reads the game cursor, which a list off a screen lacks."))();
        return !(cx < X || cx > X + Width || cy < Y || cy > Y + Height);
    }

    /// <summary>TextList::mousePress: the wheel scrolls by the wheel speed outside the arrows' edges and the no-scroll area.</summary>
    public override void MousePress(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var allowScroll = true;
        if (ChangeValueByMouseWheel != 0)
            allowScroll = action.AbsoluteXMouse < ArrowsLeftEdge || action.AbsoluteXMouse > ArrowsRightEdge;
        if (IsInsideNoScrollArea(action.AbsoluteXMouse)) allowScroll = false;
        if (allowScroll)
        {
            if (action.Button == Text.WheelUp) ScrollUp(false, true);
            else if (action.Button == Text.WheelDown) ScrollDown(false, true);
        }

        if (!Selectable || _selRow < _rows.Count) base.MousePress(action);
    }

    /// <summary>TextList::setArrowColumn: a left and right arrow per row at <paramref name="pos"/> right of the list; -1 turns them off.</summary>
    public void SetArrowColumn(int pos, ArrowOrientation type)
    {
        _arrowPos = pos;
        _arrowType = type;
        if (pos == -1)
        {
            ArrowsLeftEdge = 0;
            ArrowsRightEdge = 0;
            return;
        }

        ArrowsLeftEdge = X + _arrowPos;
        ArrowsRightEdge = ArrowsLeftEdge + 12 + 11;
    }

    /// <summary>The row's left (up) and right (down) arrow buttons.</summary>
    public ArrowButton LeftArrow(int row) => _arrowLeft[row];

    public ArrowButton RightArrow(int row) => _arrowRight[row];

    /// <summary>TextList::onLeftArrowClick, Press and Release, and the right ones: kept for later rows and set on the existing.</summary>
    public void OnLeftArrowClick(Action<InterfaceAction>? handler)
    {
        _leftClick = handler;
        foreach (var button in _arrowLeft) button.OnMouseClick(handler, 0);
    }

    public void OnLeftArrowPress(Action<InterfaceAction>? handler)
    {
        _leftPress = handler;
        foreach (var button in _arrowLeft) button.OnMousePress(handler);
    }

    public void OnLeftArrowRelease(Action<InterfaceAction>? handler)
    {
        _leftRelease = handler;
        foreach (var button in _arrowLeft) button.OnMouseRelease(handler);
    }

    public void OnRightArrowClick(Action<InterfaceAction>? handler)
    {
        _rightClick = handler;
        foreach (var button in _arrowRight) button.OnMouseClick(handler, 0);
    }

    public void OnRightArrowPress(Action<InterfaceAction>? handler)
    {
        _rightPress = handler;
        foreach (var button in _arrowRight) button.OnMousePress(handler);
    }

    public void OnRightArrowRelease(Action<InterfaceAction>? handler)
    {
        _rightRelease = handler;
        foreach (var button in _arrowRight) button.OnMouseRelease(handler);
    }

    /// <summary>The arrow colour (an element's <c>border</c>), read from the up button.</summary>
    public byte ArrowColor => Up.Color;

    /// <summary>TextList::setArrowColor: the up and down buttons and the scroll bar.</summary>
    public void SetArrowColor(byte color)
    {
        Up.SetColor(color);
        Down.SetColor(color);
        ScrollBar.SetColor(color);
    }

    /// <summary>TextList::setBorderColor: the up and down buttons and the scroll bar.</summary>
    public override void SetBorderColor(byte color) => SetArrowColor(color);

    /// <summary>State::applyBattlescapeTheme's list part: the theme's border as the arrow colour (an unset one is 255).</summary>
    public override void ApplyBattlescapeTheme(RuntimeInterfaceElement element, Func<RuntimeImage> background)
    {
        ArgumentNullException.ThrowIfNull(element);
        SetArrowColor(unchecked((byte)(element.Border ?? int.MaxValue)));
    }

    /// <summary>TextList::unpress: the arrow columns too.</summary>
    public override void Unpress()
    {
        base.Unpress();
        foreach (var button in _arrowLeft) button.Unpress();
        foreach (var button in _arrowRight) button.Unpress();
    }

    private Surface? _selector;
    private Surface? _background;
    private int _selRow;

    /// <summary>TextList::setSelectable: the row under the cursor is highlighted, and only a row gets the clicks.</summary>
    public bool Selectable { get; set; }

    /// <summary>The highlight under the selected row (<c>_selector</c>), made with the fonts.</summary>
    public Surface? Selector => _selector;

    /// <summary>TextList::setBackground: the surface the selector copies and darkens.</summary>
    public void SetBackground(Surface background)
    {
        _background = background;
        ScrollBar.SetBackground(background);
    }

    /// <summary>TextList::getSelectedRow: the text row under the cursor, or -1 (the reference's unsigned -1).</summary>
    public int SelectedRow => _rows.Count == 0 || _selRow >= _rows.Count ? -1 : _rows[_selRow];

    private void NewSelector()
    {
        _selector = new Surface(Width, _font!.Height + _font.Spacing, X, Y);
        if (Palette is not null) _selector.SetPalette(Palette);
        _selector.SetVisible(false);
    }

    /// <summary>
    /// TextList::mouseOver: a selectable list picks the physical row under the cursor (in logical coordinates, without
    /// the reference's y scale) and shows the selector there over a copy of the background darkened by a colour block
    /// (a combo box's list shifts it a colour up, from <c>Palette::backPos</c>), half height where the row is cut by the
    /// list's edge.
    /// </summary>
    public override void MouseOver(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (Selectable)
        {
            // The reference dereferences both unchecked.
            if (_font is null || _selector is null)
                throw new InvalidOperationException("TextList: a selectable list under the cursor before InitText (or after SetBig without a big font), where the reference dereferences a null font.");
            var rowHeight = _font.Height + _font.Spacing;
            _selRow = Math.Max(0, Scroll + (int)Math.Floor(action.RelativeYMouse / rowHeight));
            if (_selRow < _rows.Count)
            {
                var selText = _texts[_rows[_selRow]][0];
                var y = Y + selText.Y;
                var actualHeight = selText.Height + _font.Spacing;
                if (y < Y || y + actualHeight > Y + Height) actualHeight /= 2;
                if (y < Y) y = Y;
                if (_selector.Height != actualHeight)
                {
                    _selector = new Surface(Width, actualHeight, X, y);
                    if (Palette is not null) _selector.SetPalette(Palette);
                }

                _selector.SetY(y);
                // The reference copies a null background unchecked.
                _selector.Copy(_background ?? throw new InvalidOperationException("TextList: a selectable list without a background, which the reference's selector copies unchecked."));
                if (_contrast) _selector.Buffer?.OffsetColorBlocks(-5, 16);
                else if (ComboBox is not null) _selector.Buffer?.OffsetColors(+1, BackPos);
                else _selector.Buffer?.OffsetColorBlocks(-10, 16);
                _selector.SetVisible(true);
            }
            else
            {
                _selector.SetVisible(false);
            }
        }

        base.MouseOver(action);
    }

    /// <summary>TextList::mouseOut: hides the selector.</summary>
    public override void MouseOut(InterfaceAction action)
    {
        if (Selectable) _selector?.SetVisible(false);
        base.MouseOut(action);
    }

    /// <summary>TextList::mouseRelease: a selectable list only on a row.</summary>
    public override void MouseRelease(InterfaceAction action)
    {
        if (!Selectable || _selRow < _rows.Count) base.MouseRelease(action);
    }

    /// <summary>
    /// TextList::mouseClick: a selectable list only on a row, where a combo box's list selects the physical row with the
    /// left button and closes.
    /// </summary>
    public override void MouseClick(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!Selectable)
        {
            base.MouseClick(action);
        }
        else if (_selRow < _rows.Count)
        {
            base.MouseClick(action);
            if (ComboBox is not null && action.Button == LeftButton)
            {
                ComboBox.SetSelected(_selRow);
                ComboBox.Toggle(false, true);
            }
        }
    }

    /// <summary>Palette::backPos, the first colour a combo box's selector and scroll track are shifted from.</summary>
    internal const int BackPos = 224;

    /// <summary>TextList::getComboBox: the combo box whose dropdown the list is, if any.</summary>
    public ComboBox? ComboBox { get; private set; }

    /// <summary>TextList::setComboBox.</summary>
    public void SetComboBox(ComboBox? comboBox) => ComboBox = comboBox;

    /// <summary>TextList::think: the buttons' scroll timers too.</summary>
    public override void Think()
    {
        base.Think();
        Up.Think();
        Down.Think();
        ScrollBar.Think();
        foreach (var button in _arrowLeft) button.Think();
        foreach (var button in _arrowRight) button.Think();
    }

    /// <summary>TextList::blit: the selector, the list, the arrows of the rows on screen, the buttons and the scroll bar.</summary>
    public override void Blit(IndexedSurface target)
    {
        if (Visible && !Hidden) _selector?.Blit(target);
        base.Blit(target);
        if (Visible && !Hidden)
        {
            if (_arrowPos != -1 && _rows.Count != 0)
            {
                if (_font is null)
                    throw new InvalidOperationException("TextList: arrows drawn without a font, which the reference dereferences unchecked.");
                RequireScrollInRows();
                var y = Y;
                for (var row = Scroll; row > 0 && _rows[row] == _rows[row - 1]; --row) y -= _font.Height + _font.Spacing;
                var maxY = Y + Height;
                for (var i = _rows[Scroll]; i < _texts.Count && i < _rows[Scroll] + VisibleRows && y < maxY; ++i)
                {
                    RequireArrows(i);
                    _arrowLeft[i].SetY(y);
                    _arrowRight[i].SetY(y);
                    // Only the arrows of rows whose first line is on screen.
                    if (y >= Y)
                    {
                        _arrowLeft[i].Blit(target);
                        _arrowRight[i].Blit(target);
                    }

                    y += _texts[i].Count != 0 ? _texts[i][0].Height + _font.Spacing : _font.Height + _font.Spacing;
                }
            }

            Up.Blit(target);
            Down.Blit(target);
            ScrollBar.Blit(target);
        }
    }

    /// <summary>TextList::updateArrows: the buttons show while the rows outnumber the visible ones.</summary>
    private void UpdateArrows()
    {
        Up.SetVisible(_rows.Count > VisibleRows);
        Down.SetVisible(_rows.Count > VisibleRows);
        ScrollBar.SetVisible(_rows.Count > VisibleRows);
        ScrollBar.Invalidate();
        // As the reference: blitted onto the list's own buffer at its screen position (only its draw shows).
        if (Buffer is not null) ScrollBar.Blit(Buffer);
    }

    /// <summary>TextList::clearList: scrolls to the top first.</summary>
    public void ClearList()
    {
        ScrollUp(true, false);
        _texts.Clear();
        _rows.Clear();
        Invalidate();
    }

    /// <summary>TextList::draw: the text rows from the first visible physical row, a wrapped row starting above.</summary>
    public override void Draw()
    {
        base.Draw();
        if (_rows.Count == 0 || _font is null || Buffer is null) return;
        RequireScrollInRows();
        var y = 0;
        for (var row = Scroll; row > 0 && _rows[row] == _rows[row - 1]; --row)
            y -= _font.Height + _font.Spacing;
        for (var i = _rows[Scroll]; i < _texts.Count && i < _rows[Scroll] + VisibleRows; ++i)
        {
            foreach (var text in _texts[i])
            {
                text.SetY(y);
                text.Blit(Buffer);
            }

            y += _texts[i].Count != 0 ? _texts[i][0].Height + _font.Spacing : _font.Height + _font.Spacing;
        }
    }

    /// <summary>
    /// <c>_columns[i]</c>, which TextList.cpp reads unchecked: a cell past the columns is refused where it is read, so a
    /// flooded, condensed row without dots, which reads no column, is kept.
    /// </summary>
    private int Column(int i) => i < _columns.Count
        ? _columns[i]
        : throw new NotSupportedException("TextList.AddRow: more cells than columns, which the reference reads past _columns.");

    /// <summary>TextList::updateVisible: the reference dereferences the font whenever the height is positive.</summary>
    private void UpdateVisible()
    {
        VisibleRows = 0;
        if (_font is null)
        {
            if (Height > 0)
                throw new InvalidOperationException("TextList: the visible rows before InitText (or SetBig without a big font), where the reference dereferences a null font.");
            return;
        }

        for (var y = 0; y < Height; y += _font.Height + _font.Spacing) VisibleRows++;
        UpdateArrows();
    }
}
