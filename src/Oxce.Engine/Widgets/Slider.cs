using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>Slider</c> (Slider.cpp): a <see cref="Frame"/> track between a "-" and a "+" <see cref="Text"/>
/// with a 10-pixel <see cref="TextButton"/> as the thumb, dragged with the left button over a value range.
/// </summary>
public class Slider : InteractiveSurface
{
    private const int Thickness = 5;
    private const int Textness = 8;

    private readonly Text _txtMinus;
    private readonly Text _txtPlus;
    private readonly Frame _frame;
    private int _min;
    private int _max = 100;
    private int _minX;
    private int _maxX;
    private int _offsetX;
    private bool _pressed;
    private Action<InterfaceAction>? _change;

    public Slider(int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
        _txtMinus = new Text(Textness, height - 2, x - 1, y);
        _txtPlus = new Text(Textness, height - 2, x + width - Textness, y);
        _frame = new Frame(width - Textness * 2, Thickness, x + Textness, y + (height - Thickness) / 2);
        Button = new TextButton(10, height, x, y);
        _frame.SetThickness(Thickness);
        _txtMinus.SetAlign(TextHorizontalAlign.Center);
        _txtMinus.SetVerticalAlign(TextVerticalAlign.Middle);
        _txtMinus.SetText("-");
        _txtPlus.SetAlign(TextHorizontalAlign.Center);
        _txtPlus.SetVerticalAlign(TextVerticalAlign.Middle);
        _txtPlus.SetText("+");
        _minX = _frame.X;
        _maxX = _frame.X + _frame.Width - Button.Width;
        SetValue(0);
    }

    /// <summary>The thumb (<c>_button</c>), never handed actions (the reference's call is commented out).</summary>
    public TextButton Button { get; }

    /// <summary>The track (<c>_frame</c>).</summary>
    public Frame Track => _frame;

    /// <summary>Slider::getValue.</summary>
    public int Value { get; private set; }

    /// <summary>The thumb's position along the track, 0 to 1 (<c>_pos</c>).</summary>
    public double Position { get; private set; }

    /// <summary>Slider::getColor: the thumb's.</summary>
    public byte Color => Button.Color;

    public override void SetX(int x)
    {
        base.SetX(x);
        _txtMinus.SetX(x - 1);
        _txtPlus.SetX(x + Width - Textness);
        _frame.SetX(X + Textness);
        _minX = _frame.X;
        _maxX = _frame.X + _frame.Width - Button.Width;
        // The reference passes the double position to setValue(int), truncated.
        SetValue((int)Position);
    }

    /// <summary>Slider::setY: the thumb keeps its x.</summary>
    public override void SetY(int y)
    {
        base.SetY(y);
        _txtMinus.SetY(y);
        _txtPlus.SetY(y);
        _frame.SetY(Y + (Height - Thickness) / 2);
        Button.SetY(Y);
    }

    public override void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language, UiOptions ui)
    {
        _txtMinus.InitText(big, small, language, ui);
        _txtPlus.InitText(big, small, language, ui);
        Button.InitText(big, small, language, ui);
    }

    public override void SetHighContrast(bool contrast)
    {
        _txtMinus.SetHighContrast(contrast);
        _txtPlus.SetHighContrast(contrast);
        _frame.SetHighContrast(contrast);
        Button.SetHighContrast(contrast);
    }

    public override void SetColor(byte color)
    {
        _txtMinus.SetColor(color);
        _txtPlus.SetColor(color);
        _frame.SetColor(color);
        Button.SetColor(color);
    }

    public override void SetPalette(IndexedPalette palette)
    {
        base.SetPalette(palette);
        _txtMinus.SetPalette(palette);
        _txtPlus.SetPalette(palette);
        _frame.SetPalette(palette);
        Button.SetPalette(palette);
    }

    /// <summary>
    /// Slider::handle: while pressed, a motion or press puts the thumb under the cursor (kept at the grab offset and
    /// clamped to the track), sets the value it rounds to, and calls the change handler.
    /// </summary>
    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.Handle(action);
        if (_pressed && action.Kind is InterfaceActionKind.MouseMotion or InterfaceActionKind.MouseButtonDown)
        {
            if (_maxX == _minX)
                throw new NotSupportedException("Slider: a drag on a track exactly as wide as the thumb, where the reference converts 0/0 to an int.");
            var cursorX = (int)action.AbsoluteXMouse;
            // fmath's Clamp: max then min.
            double buttonX = Math.Min(Math.Max(cursorX + _offsetX, _minX), _maxX);
            var pos = (buttonX - _minX) / (_maxX - _minX);
            SetValue(_min + (int)RoundHalfAway((_max - _min) * pos));
            _change?.Invoke(action);
        }
    }

    /// <summary>Slider::setPosition: the thumb at the fraction of the track, floored.</summary>
    public void SetPosition(double pos)
    {
        Position = pos;
        Button.SetX((int)Math.Floor(_minX + (_maxX - _minX) * pos));
    }

    /// <summary>Slider::setRange: the value clamped again to the new range.</summary>
    public void SetRange(int min, int max)
    {
        _min = min;
        _max = max;
        SetValue(Value);
    }

    /// <summary>Slider::setValue: clamped to the range either way round (0 for an empty range) and the thumb placed.</summary>
    public void SetValue(int value)
    {
        if (_min == _max)
        {
            Value = 0;
            SetPosition(0.0);
            return;
        }
        Value = _min < _max ? Math.Min(Math.Max(value, _min), _max) : Math.Min(Math.Max(value, _max), _min);
        SetPosition((double)(Value - _min) / (_max - _min));
    }

    /// <summary>Slider::blit: the box, then the "-", "+", track and thumb while visible.</summary>
    public override void Blit(IndexedSurface target)
    {
        base.Blit(target);
        if (Visible && !Hidden)
        {
            _txtMinus.Blit(target);
            _txtPlus.Blit(target);
            _frame.Blit(target);
            Button.Blit(target);
        }
    }

    /// <summary>Slider::mousePress: a left press grabs the thumb where it is pressed, or by its middle off it.</summary>
    public override void MousePress(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.MousePress(action);
        if (action.Button == LeftButton)
        {
            _pressed = true;
            var cursorX = (int)action.AbsoluteXMouse;
            _offsetX = cursorX >= Button.X && cursorX < Button.X + Button.Width ? Button.X - cursorX : -Button.Width / 2;
        }
    }

    /// <summary>Slider::mouseRelease: a left release lets go.</summary>
    public override void MouseRelease(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.MouseRelease(action);
        if (action.Button == LeftButton)
        {
            _pressed = false;
            _offsetX = 0;
        }
    }

    /// <summary>Slider::onChange: called on every drag step.</summary>
    public void OnChange(Action<InterfaceAction>? handler) => _change = handler;

    /// <summary>fmath's Round: half away from zero.</summary>
    private static double RoundHalfAway(double x) => x < 0.0 ? Math.Ceiling(x - 0.5) : Math.Floor(x + 0.5);
}
