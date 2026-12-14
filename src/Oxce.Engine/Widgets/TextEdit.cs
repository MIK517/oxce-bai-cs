using System.Text;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>TextEdit.h's <c>TextEditConstraint</c>: the characters a text edit accepts.</summary>
public enum TextEditConstraint { None, NumericPositive, Numeric }

/// <summary>
/// The reference's <c>TextEdit</c> (TextEdit.cpp): a <see cref="Text"/> the player types into, with a blinking caret
/// while focused. Focused, it takes the screen's modal unless told otherwise, and a mouse press outside it drops the
/// focus. <see cref="ScreenContext.KeyboardOn"/> chooses between typing at the caret and the arrow keys' character
/// picker (<c>KEYBOARD_OFF</c>).
/// </summary>
public class TextEdit : InteractiveSurface
{
    /// <summary>SDL keycodes TextEdit::keyboardPress reads.</summary>
    public const int KeyBackspace = 0x08, KeyReturn = 0x0D, KeyEscape = 0x1B, KeyDelete = 0x7F, KeyHome = 0x4000004A,
        KeyEnd = 0x4000004D, KeyRight = 0x4000004F, KeyLeft = 0x40000050, KeyDown = 0x40000051, KeyUp = 0x40000052,
        KeyKeypadEnter = 0x40000058;

    private readonly ScreenState _state;
    private readonly Text _text;
    private readonly Text _caret;
    private readonly WidgetTimer _timer;
    private readonly List<int> _value = [];
    private bool _blink = true;
    private bool _modal = true;
    private Action<InterfaceAction>? _change;
    private Action<InterfaceAction>? _enter;

    public TextEdit(ScreenState state, int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        base.SetFocus(false);
        _text = new Text(width, height);
        _timer = new WidgetTimer(100, () => _state.Context.Clock());
        _caret = new Text(16, 17);
        _caret.SetText("|");
    }

    /// <summary>TextEdit::getText.</summary>
    public string Content
    {
        get
        {
            var builder = new StringBuilder();
            foreach (var c in _value) builder.Append(char.ConvertFromUtf32(c));
            return builder.ToString();
        }
    }

    /// <summary>The caret's index in the value (<c>_caretPos</c>).</summary>
    public int CaretPosition { get; private set; }

    /// <summary>The character the arrow keys pick under <c>KEYBOARD_OFF</c> (<c>_char</c>), <c>A</c> at start.</summary>
    public int PickedCharacter { get; private set; } = 'A';

    /// <summary>Whether the caret (or the picked character) shows now (<c>_blink</c>).</summary>
    public bool CaretShown => _blink;

    public TextEditConstraint Constraint { get; set; }

    /// <summary>TextEdit::setDrawBackground: a text edit with an enter handler fills itself with its colour.</summary>
    public bool DrawBackground { get; set; } = true;

    /// <summary>The text drawn, for the screens' layouts and tests.</summary>
    public Text Label => _text;

    /// <summary>The caret, a <c>|</c> in the text's font.</summary>
    public Text Caret => _caret;

    /// <summary>TextEdit::getColor.</summary>
    public byte Color => _text.Color;

    /// <summary>TextEdit::getSecondaryColor.</summary>
    public byte SecondaryColor => _text.SecondaryColor;

    /// <summary>TextEdit::handle: a mouse press outside a modally focused edit drops the focus.</summary>
    public override void Handle(InterfaceAction action)
    {
        base.Handle(action);
        if (IsFocused && _modal && action.Kind == InterfaceActionKind.MouseButtonDown
            && (action.AbsoluteXMouse < X || action.AbsoluteXMouse >= X + Width
                || action.AbsoluteYMouse < Y || action.AbsoluteYMouse >= Y + Height))
        {
            SetFocus(false);
        }
    }

    /// <summary>
    /// TextEdit::setFocus: taking the focus puts the caret at the end, starts the blink and the key repeat and, when
    /// <paramref name="modal"/>, makes the edit the screen's modal surface; losing it undoes them.
    /// </summary>
    public override void SetFocus(bool focus, bool modal = true)
    {
        _modal = modal;
        if (focus == IsFocused) return;
        Invalidate();
        base.SetFocus(focus);
        if (IsFocused)
        {
            _state.Context.KeyRepeat?.Invoke(true);
            CaretPosition = _value.Count;
            _blink = true;
            _timer.Start();
            if (_modal) _state.SetModal(this);
        }
        else
        {
            _blink = false;
            _timer.Stop();
            _state.Context.KeyRepeat?.Invoke(false);
            if (_modal) _state.SetModal(null);
        }
    }

    /// <summary>
    /// TextEdit's destructor, for the screen that closes: the key repeat off and the screen's modal cleared, in case the
    /// edit was left focused.
    /// </summary>
    public void Release()
    {
        _state.Context.KeyRepeat?.Invoke(false);
        _state.SetModal(null);
    }

    public void SetBig()
    {
        _text.SetBig();
        _caret.SetBig();
    }

    public void SetSmall()
    {
        _text.SetSmall();
        _caret.SetSmall();
    }

    public override void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language, UiOptions ui)
    {
        _text.InitText(big, small, language, ui);
        _caret.InitText(big, small, language, ui);
    }

    /// <summary>TextEdit::setText: the value replaced and the caret put at its end.</summary>
    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        // Unicode::convUtf8ToUtf32 of a well-formed string; a lone surrogate throws ArgumentException (ADR 0049).
        _value.Clear();
        for (var i = 0; i < text.Length; i += char.IsSurrogatePair(text, i) ? 2 : 1) _value.Add(char.ConvertToUtf32(text, i));
        CaretPosition = _value.Count;
        Invalidate();
    }

    public void SetWordWrap(bool wrap) => _text.SetWordWrap(wrap);

    public void SetInvert(bool invert)
    {
        _text.SetInvert(invert);
        _caret.SetInvert(invert);
    }

    public override void SetHighContrast(bool contrast)
    {
        _text.SetHighContrast(contrast);
        _caret.SetHighContrast(contrast);
    }

    public void SetAlign(TextHorizontalAlign align) => _text.SetAlign(align);

    public void SetVerticalAlign(TextVerticalAlign align) => _text.SetVerticalAlign(align);

    /// <summary>TextEdit::setColor: the text's and the caret's.</summary>
    public override void SetColor(byte color)
    {
        _text.SetColor(color);
        _caret.SetColor(color);
    }

    /// <summary>TextEdit::setSecondaryColor: the text's only.</summary>
    public override void SetSecondaryColor(byte color) => _text.SetSecondaryColor(color);

    public override void SetPalette(IndexedPalette palette)
    {
        base.SetPalette(palette);
        _text.SetPalette(palette);
        _caret.SetPalette(palette);
    }

    /// <summary>TextEdit::think: the blink timer.</summary>
    public override void Think() => _timer.Think(Blink);

    /// <summary>TextEdit::blink.</summary>
    public void Blink()
    {
        _blink = !_blink;
        Invalidate();
    }

    /// <summary>
    /// TextEdit::draw: the value (with the picked character while it blinks under <c>KEYBOARD_OFF</c>) over a fill of the
    /// colour when the edit has an enter handler, then the caret after the characters before it while it blinks.
    /// </summary>
    public override void Draw()
    {
        base.Draw();
        var shown = Content;
        if (!_state.Context.KeyboardOn && IsFocused && _blink) shown += char.ConvertFromUtf32(PickedCharacter);
        _text.SetText(shown);
        if (_enter is not null && DrawBackground) DrawRect(0, 0, Width, Height, Color);
        if (Buffer is not { } buffer) return;
        _text.Blit(buffer);
        if (!_state.Context.KeyboardOn || !IsFocused || !_blink) return;

        var x = _text.Align switch
        {
            TextHorizontalAlign.Center => (_text.Width - _text.GetTextWidth()) / 2,
            TextHorizontalAlign.Right => _text.Width - _text.GetTextWidth(),
            _ => 0,
        };
        // The font is read per character, as the reference does: a caret at 0 draws without one.
        for (var i = 0; i < CaretPosition; ++i) x += RequireFont().GetCharSize(_value[i]).Width;
        _caret.SetX(x);
        _caret.SetY(_text.VerticalAlign switch
        {
            TextVerticalAlign.Middle => (int)Math.Ceiling((Height - _text.GetTextHeight()) / 2.0),
            TextVerticalAlign.Bottom => Height - _text.GetTextHeight(),
            _ => 0,
        });
        _caret.Blit(buffer);
    }

    /// <summary>
    /// TextEdit::mousePress: a left press focuses the edit, or on a focused one puts the caret before the character
    /// whose left half is under the pointer.
    /// </summary>
    public override void MousePress(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Button == LeftButton)
        {
            if (!IsFocused)
            {
                SetFocus(true);
            }
            else
            {
                // Logical coordinates: the reference's getXScale() is 1 here.
                var mouseX = action.RelativeXMouse;
                double w = 0;
                var c = 0;
                foreach (var character in _value)
                {
                    if (mouseX <= w) break;
                    w += (double)RequireFont().GetCharSize(character).Width / 2;
                    if (mouseX <= w) break;
                    c++;
                    w += (double)RequireFont().GetCharSize(character).Width / 2;
                }
                CaretPosition = c;
            }
        }
        base.MousePress(action);
    }

    /// <summary>
    /// TextEdit::keyboardPress: the picker's keys under <c>KEYBOARD_OFF</c>; otherwise the caret's keys, Backspace and
    /// Delete, Escape clearing the value and then entering, Enter leaving the edit when it has a value or an enter handler,
    /// and any other key inserting its character when the constraint allows it and it fits the width. The change handler
    /// runs after every key, the enter handler after an enter.
    /// </summary>
    public override void KeyboardPress(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var enterPressed = false;
        if (!_state.Context.KeyboardOn)
        {
            switch (action.Key)
            {
                case KeyUp:
                    PickedCharacter++;
                    if (PickedCharacter > '~') PickedCharacter = ' ';
                    break;
                case KeyDown:
                    PickedCharacter--;
                    if (PickedCharacter < ' ') PickedCharacter = '~';
                    break;
                case KeyLeft:
                    if (_value.Count > 0) _value.RemoveAt(_value.Count - 1);
                    break;
                case KeyRight:
                    if (!ExceedsMaxWidth(PickedCharacter)) _value.Add(PickedCharacter);
                    break;
            }
        }
        else
        {
            switch (action.Key)
            {
                case KeyLeft:
                    if (CaretPosition > 0) CaretPosition--;
                    break;
                case KeyRight:
                    if (CaretPosition < _value.Count) CaretPosition++;
                    break;
                case KeyHome:
                    CaretPosition = 0;
                    break;
                case KeyEnd:
                    CaretPosition = _value.Count;
                    break;
                case KeyBackspace:
                    if (CaretPosition > 0)
                    {
                        _value.RemoveAt(CaretPosition - 1);
                        CaretPosition--;
                    }
                    break;
                case KeyDelete:
                    if (CaretPosition < _value.Count) _value.RemoveAt(CaretPosition);
                    break;
                case KeyEscape or KeyReturn or KeyKeypadEnter:
                    if (action.Key == KeyEscape)
                    {
                        _value.Clear();
                        CaretPosition = 0;
                    }
                    if (_value.Count > 0 || _enter is not null)
                    {
                        enterPressed = true;
                        SetFocus(false);
                    }
                    break;
                default:
                    var c = action.Unicode;
                    if (IsValidChar(c) && !ExceedsMaxWidth(c))
                    {
                        _value.Insert(CaretPosition, c);
                        CaretPosition++;
                    }
                    break;
            }
        }
        Invalidate();
        _change?.Invoke(action);
        if (enterPressed) _enter?.Invoke(action);
        base.KeyboardPress(action);
    }

    /// <summary>TextEdit::onChange: called after every key press.</summary>
    public void OnChange(Action<InterfaceAction>? handler) => _change = handler;

    /// <summary>TextEdit::onEnter: called when Enter or Escape leaves the edit; it also turns on the background fill.</summary>
    public void OnEnter(Action<InterfaceAction>? handler) => _enter = handler;

    /// <summary>TextEdit::exceedsMaxWidth: the value plus <paramref name="c"/>, by the font's widths, wider than the edit.</summary>
    private bool ExceedsMaxWidth(int c)
    {
        var font = RequireFont();
        var w = font.GetCharSize(c).Width;
        foreach (var character in _value) w += font.GetCharSize(character).Width;
        return w > Width;
    }

    /// <summary>
    /// TextEdit::isValidChar: digits for a positive number; digits, or a sign first while the value has none, for a
    /// signed one; otherwise printable ASCII and anything from U+00A0 on.
    /// </summary>
    private bool IsValidChar(int c) => Constraint switch
    {
        TextEditConstraint.NumericPositive => c is >= '0' and <= '9',
        TextEditConstraint.Numeric when CaretPosition > 0 => c is >= '0' and <= '9',
        TextEditConstraint.Numeric => c is >= '0' and <= '9' or '+' or '-' && (_value.Count == 0 || (_value[0] != '+' && _value[0] != '-')),
        _ => c is >= ' ' and <= '~' or >= 160,
    };

    private RuntimeFont RequireFont() =>
        _text.Font ?? throw new InvalidOperationException("TextEdit: a character measured before InitText, where the reference dereferences a null font.");
}
