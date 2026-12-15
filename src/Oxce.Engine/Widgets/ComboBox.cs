using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>ComboBox</c> (ComboBox.cpp): a <see cref="TextButton"/> with a drawn arrow that opens a thin-bordered
/// <see cref="Window"/> holding a selectable, centred one-column <see cref="TextList"/> of the options, below the button
/// or above it. The open list is the screen's modal surface; a press outside it closes it.
/// </summary>
public class ComboBox : InteractiveSurface
{
    /// <summary>ComboBox::HORIZONTAL_MARGIN.</summary>
    public const int HorizontalMargin = 2;

    /// <summary>ComboBox::VERTICAL_MARGIN.</summary>
    public const int VerticalMargin = 3;

    /// <summary>ComboBox::MAX_ITEMS.</summary>
    public const int MaxItems = 10;

    /// <summary>ComboBox::BUTTON_WIDTH.</summary>
    public const int ButtonWidth = 14;

    /// <summary>ComboBox::TEXT_HEIGHT.</summary>
    public const int TextHeight = 8;

    private readonly ScreenState _state;
    private readonly bool _popupAboveButton;
    private Action<InterfaceAction>? _change;
    private RuntimeLanguage? _language;
    private bool _toggled;

    public ComboBox(ScreenState state, int width, int height, int x = 0, int y = 0, bool popupAboveButton = false)
        : base(width, height, x, y)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _popupAboveButton = popupAboveButton;
        Button = new TextButton(width, height, x, y);
        Button.SetComboBox(this);
        Arrow = new Surface(11, 8, x + width - ButtonWidth, y + 4);

        var popupHeight = MaxItems * TextHeight + VerticalMargin * 2;
        var popupY = PopupY(height, y, popupHeight, popupAboveButton);
        Window = new Window(state, width, popupHeight, x, popupY);
        Window.SetThinBorder();

        List = new TextList(width - HorizontalMargin * 2 - ButtonWidth + 1, popupHeight - (VerticalMargin * 2 + 2),
            x + HorizontalMargin, popupY + VerticalMargin);
        List.SetComboBox(this);
        List.SetColumns(List.Width);
        List.Selectable = true;
        List.SetBackground(Window);
        List.SetAlign(TextHorizontalAlign.Center);
        List.SetScrolling(true, 0);

        Toggle(true, false);
    }

    /// <summary>The button showing the selection (<c>_button</c>); <c>State::add</c> gives it the press sound.</summary>
    public TextButton Button { get; }

    /// <summary>The drawn arrow at the button's right (<c>_arrow</c>).</summary>
    public Surface Arrow { get; }

    /// <summary>The dropdown's window (<c>_window</c>).</summary>
    public Window Window { get; }

    /// <summary>The dropdown's list (<c>_list</c>); <c>State::add</c> gives its buttons the screen's clock.</summary>
    public TextList List { get; }

    /// <summary>ComboBox::getColor.</summary>
    public byte Color { get; private set; }

    /// <summary>ComboBox::getSelected: the selected option, -1 for none (the reference's unsigned -1).</summary>
    public int Selected { get; private set; }

    /// <summary>
    /// ComboBox::getHoveredListIdx: the row under the cursor in the open list, or the selection. With the list open and
    /// no row under the cursor the selection is returned: the reference widens <c>getSelectedRow</c>'s unsigned -1 to a
    /// 64-bit <c>size_t</c> that is not -1 and returns 4294967295, which its caller indexes out of range (ADR 0049).
    /// </summary>
    public int HoveredListIndex
    {
        get
        {
            var hovered = List.Visible ? List.SelectedRow : -1;
            return hovered == -1 ? Selected : hovered;
        }
    }

    private static int PopupY(int buttonHeight, int buttonY, int popupHeight, bool popupAboveButton) =>
        popupAboveButton ? buttonY - popupHeight : buttonY + buttonHeight;

    public override void SetX(int x)
    {
        base.SetX(x);
        Button.SetX(x);
        Arrow.SetX(x + Width - ButtonWidth);
        Window.SetX(x);
        List.SetX(x + HorizontalMargin);
    }

    public override void SetY(int y)
    {
        base.SetY(y);
        Button.SetY(y);
        Arrow.SetY(y + 4);
        var popupY = PopupY(Height, y, Window.Height, _popupAboveButton);
        Window.SetY(popupY);
        List.SetY(popupY + VerticalMargin);
    }

    public override void SetPalette(IndexedPalette palette)
    {
        base.SetPalette(palette);
        Button.SetPalette(palette);
        Arrow.SetPalette(palette);
        Window.SetPalette(palette);
        List.SetPalette(palette);
    }

    /// <summary>ComboBox::initText: the language for translated options, and the button's and list's fonts.</summary>
    public override void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language, UiOptions ui)
    {
        _language = language;
        Button.InitText(big, small, language, ui);
        List.InitText(big, small, language, ui);
    }

    /// <summary>ComboBox::setBackground: the dropdown window's.</summary>
    public void SetBackground(RuntimeImage? background) => Window.SetBackground(background);

    /// <summary>ComboBox::setColor: the arrow redrawn, and the button, window and list.</summary>
    public override void SetColor(byte color)
    {
        Color = color;
        DrawArrow();
        Button.SetColor(color);
        Window.SetColor(color);
        List.SetColor(color);
    }

    public override void SetHighContrast(bool contrast)
    {
        Button.SetHighContrast(contrast);
        Window.SetHighContrast(contrast);
        List.SetHighContrast(contrast);
    }

    /// <summary>The list's arrow colour.</summary>
    public byte ArrowColor => List.ArrowColor;

    /// <summary>ComboBox::setArrowColor: the list's arrow buttons and scroll bar.</summary>
    public void SetArrowColor(byte color) => List.SetArrowColor(color);

    /// <summary>State::applyBattlescapeTheme's combo box part: the theme's border as the arrow colour (an unset one is 255).</summary>
    public override void ApplyBattlescapeTheme(RuntimeInterfaceElement element, Func<RuntimeImage> background)
    {
        ArgumentNullException.ThrowIfNull(element);
        SetArrowColor(unchecked((byte)(element.Border ?? int.MaxValue)));
    }

    /// <summary>ComboBox::setText: the button's text, whatever the selection.</summary>
    public void SetText(string text) => Button.SetText(text);

    /// <summary>ComboBox::setSelected: the button shows the option's text when there is such an option.</summary>
    public void SetSelected(int selected)
    {
        Selected = selected;
        if ((uint)selected < (uint)List.TextRowCount) Button.SetText(List.GetCellText(selected, 0));
    }

    /// <summary>
    /// ComboBox::setDropdown: the dropdown sized for at most <see cref="MaxItems"/> options of the button's font, fewer
    /// while it would pass the bottom of the 200-pixel screen centred in the base height.
    /// </summary>
    public void SetDropdown(int options)
    {
        var items = Math.Min(options, MaxItems);
        var font = Button.Font ?? throw new InvalidOperationException("ComboBox: the dropdown sized before InitText, where the reference dereferences a null font.");
        var h = font.Height + font.Spacing;
        if (h <= 0)
            throw new NotSupportedException("ComboBox: a dropdown of a font with no row height, where the reference loops forever.");
        var dy = (_state.Context.BaseHeight - ScreenContext.OriginalHeight) / 2;
        while (Window.Y + items * h + VerticalMargin * 2 > ScreenContext.OriginalHeight + dy) items--;
        if (items < 0)
            throw new NotSupportedException("ComboBox: a dropdown starting past the screen's bottom, where the reference resizes its window and list to negative sizes.");

        var popupHeight = items * h + VerticalMargin * 2;
        var popupY = PopupY(Height, Y, popupHeight, _popupAboveButton);
        Window.SetY(popupY);
        Window.SetHeight(popupHeight);
        List.SetY(popupY + VerticalMargin);
        List.SetHeight(items * h);
    }

    /// <summary>ComboBox::setOptions: the dropdown sized, the list refilled (translated or raw) and the selection shown.</summary>
    public void SetOptions(IReadOnlyList<string> options, bool translate)
    {
        ArgumentNullException.ThrowIfNull(options);
        SetDropdown(options.Count);
        List.ClearList();
        foreach (var option in options)
        {
            if (translate)
            {
                var language = _language ?? throw new InvalidOperationException("ComboBox: options translated before InitText, where the reference dereferences a null language.");
                List.AddRow(language.GetString(option).ToString());
            }
            else
            {
                List.AddRow(option);
            }
        }
        SetSelected(Selected);
    }

    /// <summary>ComboBox::blit: the list invalidated, then the button, arrow, window and list while visible.</summary>
    public override void Blit(IndexedSurface target)
    {
        base.Blit(target);
        List.Invalidate();
        if (Visible && !Hidden)
        {
            Button.Blit(target);
            Arrow.Blit(target);
            Window.Blit(target);
            List.Blit(target);
        }
    }

    /// <summary>
    /// ComboBox::handle: the button, the list and the box get the action; a press outside the box and its open dropdown
    /// closes it; a list click that closed it calls the change handler.
    /// </summary>
    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!Visible || Hidden) return;
        Button.Handle(action);
        List.Handle(action);
        base.Handle(action);
        var topY = Math.Min(Y, Window.Y);
        if (Window.Visible && action.Kind == InterfaceActionKind.MouseButtonDown
            && (action.AbsoluteXMouse < X || action.AbsoluteXMouse >= X + Width
                || action.AbsoluteYMouse < topY || action.AbsoluteYMouse >= topY + Height + Window.Height))
        {
            Toggle(false, false);
        }
        if (_toggled)
        {
            _change?.Invoke(action);
            _toggled = false;
        }
    }

    public override void Think()
    {
        Button.Think();
        Arrow.Think();
        Window.Think();
        List.Think();
        base.Think();
    }

    /// <summary>
    /// ComboBox::toggle: opens or closes the dropdown as the screen's modal surface; a close by a list click
    /// (<paramref name="listClick"/>) marks the change; an open list scrolls to put the selection mid-list.
    /// </summary>
    public void Toggle(bool first, bool listClick)
    {
        Window.SetVisible(!Window.Visible);
        List.SetVisible(!List.Visible);
        _state.SetModal(Window.Visible ? this : null);
        if (!first && !Window.Visible) _toggled = listClick;
        if (List.Visible)
        {
            var half = List.VisibleRows / 2;
            // Unsigned in the reference: a negative selection other than -1 is past every row.
            if ((uint)Selected < (uint)half || Selected == -1) List.ScrollTo(0);
            else List.ScrollTo(Selected - half);
        }
    }

    /// <summary>ComboBox::onChange: called when a list click picks an option.</summary>
    public void OnChange(Action<InterfaceAction>? handler) => _change = handler;

    public void OnListMouseIn(Action<InterfaceAction>? handler) => List.OnMouseIn(handler);

    public void OnListMouseOut(Action<InterfaceAction>? handler) => List.OnMouseOut(handler);

    public void OnListMouseOver(Action<InterfaceAction>? handler) => List.OnMouseOver(handler);

    /// <summary>ComboBox::drawArrow: two nested triangles, the outer two colours lighter, skipping colour 256's wrap.</summary>
    private void DrawArrow()
    {
        Arrow.Buffer?.Clear();
        var color = Color + 1;
        if (color == 256) color++;
        DrawTriangle(1, 9, unchecked((byte)(color + 2)));
        DrawTriangle(2, 7, unchecked((byte)color));
    }

    private void DrawTriangle(int x, int w, byte color)
    {
        var y = 2;
        for (; w > 1; w -= 2)
        {
            Arrow.DrawRect(x, y, w, 1, color);
            x++;
            y++;
        }
        Arrow.DrawRect(x, y, w, 1, color);
    }
}
