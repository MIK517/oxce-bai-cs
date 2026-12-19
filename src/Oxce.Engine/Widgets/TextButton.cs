using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>TextButton</c> (TextButton.cpp): a bevelled button around a centred, word-wrapped small
/// <see cref="Text"/>, inverted while pressed or, in a group, while it is the group's selected button.
/// </summary>
public class TextButton : InteractiveSurface
{
    private readonly Text _text;
    private WidgetGroup<TextButton>? _group;
    private bool _contrast;
    private bool _geoscapeButton;
    private ComboBox? _comboBox;

    public TextButton(int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
        _text = new Text(width, height);
        _text.SetSmall();
        _text.SetAlign(TextHorizontalAlign.Center);
        _text.SetVerticalAlign(TextVerticalAlign.Middle);
        _text.SetWordWrap(true);
    }

    /// <summary>The label's colour (TextButton::setTextColor, an element's <c>color2</c>).</summary>
    public byte TextColor => _text.Color;

    /// <summary>TextButton::getColor.</summary>
    public byte Color { get; private set; }

    /// <summary>
    /// TextButton::soundPress: played when a button outside a group is pressed with a handled button other than the
    /// wheel. <c>State::add</c> hands every button <see cref="ScreenContext.ButtonPressSound"/>; the audio branch sets it.
    /// </summary>
    public Action? PressSound { get; set; }

    /// <summary>TextButton::getText.</summary>
    public string Content => _text.Content;

    /// <summary>TextButton::getFont.</summary>
    public RuntimeFont? Font => _text.Font;

    /// <summary>The label, for the screens' layouts and tests.</summary>
    public Text Label => _text;

    public WidgetGroup<TextButton>? Group => _group;

    /// <summary>TextButton::setColor: the bevel's base colour and the text's.</summary>
    public override void SetColor(byte color) => SetButtonColor(color);

    /// <summary>TextButton::setSecondaryColor: an element's <c>color2</c> is the text's colour.</summary>
    public override void SetSecondaryColor(byte color) => SetTextColor(color);

    /// <summary>TextButton::setTextColor.</summary>
    public void SetTextColor(byte color)
    {
        _text.SetColor(color);
        Invalidate();
    }

    public void SetBig()
    {
        _text.SetBig();
        Invalidate();
    }

    public void SetSmall()
    {
        _text.SetSmall();
        Invalidate();
    }

    public override void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language, UiOptions ui)
    {
        _text.InitText(big, small, language, ui);
        Invalidate();
    }

    /// <summary>TextButton::setHighContrast: the bevel's steps doubled.</summary>
    public override void SetHighContrast(bool contrast)
    {
        _contrast = contrast;
        _text.SetHighContrast(contrast);
        Invalidate();
    }

    public void SetText(string text)
    {
        _text.SetText(text);
        Invalidate();
    }

    /// <summary>TextButton::setGroup: <see langword="null"/> takes the button out of its group.</summary>
    public void SetGroup(WidgetGroup<TextButton>? group)
    {
        _group = group;
        Invalidate();
    }

    /// <summary>
    /// TextButton::setComboBox: the button toggles <paramref name="comboBox"/>'s list when pressed, handles the left
    /// button only, and its label moves 6 pixels left of the arrow; <see langword="null"/> unhooks it.
    /// </summary>
    public void SetComboBox(ComboBox? comboBox)
    {
        _comboBox = comboBox;
        _text.SetX(comboBox is null ? 0 : -6);
    }

    /// <summary>TextButton::isButtonHandled: a combo box's button handles the left button only.</summary>
    protected override bool IsButtonHandled(byte button = 0) =>
        _comboBox is not null ? button == LeftButton : base.IsButtonHandled(button);

    /// <summary>TextButton::setGeoscapeButton: the geoscape's buttons, with clipped corners and a lighter press.</summary>
    public void SetGeoscapeButton(bool geoscape) => _geoscapeButton = geoscape;

    public override void SetPalette(IndexedPalette palette)
    {
        base.SetPalette(palette);
        _text.SetPalette(palette);
    }

    public override void SetWidth(int width)
    {
        base.SetWidth(width);
        _text.SetWidth(width);
    }

    public override void SetHeight(int height)
    {
        base.SetHeight(height);
        _text.SetHeight(height);
    }

    /// <summary>TextButton::draw: five bevel rectangles, the press's inversion and the text.</summary>
    public override void Draw()
    {
        base.Draw();
        var mul = _contrast ? 2 : 1;
        var color = Color + (1 * mul);
        // SDL_Rect's sizes are Uint16, whose decrement wraps.
        int x = 0, y = 0;
        ushort w = unchecked((ushort)Width), h = unchecked((ushort)Height);
        for (var i = 0; i < 5; ++i)
        {
            DrawRect(x, y, w, h, unchecked((byte)color));
            if (i % 2 == 0)
            {
                x++;
                y++;
            }
            w--;
            h--;
            switch (i)
            {
                case 0:
                    color = Color + (5 * mul);
                    SetPixel(w, 0, unchecked((byte)color));
                    break;
                case 1:
                    color = Color + (2 * mul);
                    break;
                case 2:
                    color = Color + (4 * mul);
                    SetPixel(w + 1, 1, unchecked((byte)color));
                    break;
                case 3:
                    color = Color + (3 * mul);
                    break;
                case 4:
                    if (_geoscapeButton)
                    {
                        SetPixel(0, 0, Color);
                        SetPixel(1, 1, Color);
                    }
                    break;
            }
        }

        var press = _group is null ? IsButtonPressed() : ReferenceEquals(_group.Selected, this);
        if (press) Invert(unchecked((byte)(Color + ((_geoscapeButton ? 2 : 3) * mul))));
        _text.SetInvert(press);
        if (Buffer is { } buffer) _text.Blit(buffer);
    }

    /// <summary>
    /// TextButton::mousePress: a left press in a group selects this button and redraws the old selection and it; a handled
    /// button plays the press sound (outside a group, not the wheel), toggles its combo box's list and redraws; then the handlers run.
    /// </summary>
    public override void MousePress(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Button == LeftButton && _group is not null)
        {
            var old = _group.Selected;
            _group.Selected = this;
            old?.Draw();
            Draw();
        }
        if (IsButtonHandled(action.Button))
        {
            if (_group is null && action.Button != Text.WheelUp && action.Button != Text.WheelDown) PressSound?.Invoke();
            _comboBox?.Toggle(false, false);
            Draw();
        }
        base.MousePress(action);
    }

    /// <summary>TextButton::mouseRelease: a handled button redraws, then the handlers run.</summary>
    public override void MouseRelease(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (IsButtonHandled(action.Button)) Draw();
        base.MouseRelease(action);
    }

    /// <summary>TextButton::setColor called non-virtually, as <see cref="ToggleTextButton"/> does.</summary>
    protected void SetButtonColor(byte color)
    {
        Color = color;
        _text.SetColor(color);
        Invalidate();
    }

    /// <summary><c>InteractiveSurface::mousePress</c>, skipping this class's, as <see cref="ToggleTextButton"/> does.</summary>
    protected void InteractiveMousePress(InterfaceAction action) => base.MousePress(action);
}
