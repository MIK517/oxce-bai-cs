using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>TextList</c> (TextList.cpp), first portion (S11a): the columns, the rows of <see cref="Text"/>
/// cells laid out as <c>addRow</c> lays them out (flooding, margin, alignment, word wrapping into physical rows,
/// dots, condensed columns, one height per row), the cell and row setters, and <c>draw</c> from the first visible
/// row. Scrolling, the arrow buttons and columns, selection, the selector, the scroll bar and the mouse handling are
/// S11b's (with <c>unpress</c>, <c>setArrowColor</c>, <c>setBorderColor</c>, <c>isMouseCursorOverMe</c>, and the parts of
/// the colour, contrast, palette and height setters that reach the buttons, scroll bar and selector); until then the
/// list stays at scroll 0.
/// </summary>
public class TextList : InteractiveSurface
{
    private readonly List<List<Text>> _texts = [];
    private readonly List<int> _rows = [];
    private readonly List<int> _columns = [];
    private readonly Dictionary<int, TextHorizontalAlign> _align = [];
    private RuntimeFont? _big;
    private RuntimeFont? _small;
    private RuntimeFont? _font;
    private RuntimeLanguage? _language;

    private bool _contrast;

    public TextList(int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
    }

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

    /// <summary>TextList::getScroll: the first visible physical row; S11b scrolls it.</summary>
    public int Scroll { get; private set; }

    /// <summary>TextList::getTexts: the text rows.</summary>
    public int TextRowCount => _texts.Count;

    /// <summary>TextList::getRowsDoNotUse: the physical rows, a wrapped text row counting once per line.</summary>
    public int PhysicalRowCount => _rows.Count;

    /// <summary>TextList::getLastRowIndex.</summary>
    public int LastRowIndex => _texts.Count - 1;

    /// <summary>The cell's <see cref="Text"/> (the reference's <c>_texts[row][column]</c>).</summary>
    public Text Cell(int row, int column) => _texts[row][column];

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
    }

    public override void SetPalette(IndexedPalette palette)
    {
        base.SetPalette(palette);
        foreach (var row in _texts)
            foreach (var text in row) text.SetPalette(palette);
    }

    /// <summary>TextList::initText: draws small.</summary>
    public override void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language)
    {
        _big = big;
        _small = small;
        _font = small;
        _language = language;
        UpdateVisible();
    }

    public void SetBig()
    {
        _font = _big;
        UpdateVisible();
    }

    public void SetSmall()
    {
        _font = _small;
        UpdateVisible();
    }

    public override void SetHeight(int height)
    {
        base.SetHeight(height);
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
            txt.InitText(_big!, _small!, _language!);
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
        Invalidate();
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

        Invalidate();
    }

    /// <summary>TextList::clearList (its scroll to the top is S11b's; the scroll is 0 until then).</summary>
    public void ClearList()
    {
        _texts.Clear();
        _rows.Clear();
        Invalidate();
    }

    /// <summary>TextList::draw: the text rows from the first visible physical row, a wrapped row starting above.</summary>
    public override void Draw()
    {
        base.Draw();
        if (_rows.Count == 0 || _font is null || Buffer is null) return;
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
    }
}
