using Oxce.Core.Text;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Engine.Widgets;

/// <summary>Text.h's TextHAlign.</summary>
public enum TextHorizontalAlign { Left, Center, Right }

/// <summary>Text.h's TextVAlign.</summary>
public enum TextVerticalAlign { Top, Middle, Bottom }

/// <summary>
/// The reference's <c>Text</c> (Text.cpp): a string drawn in the big or small font with alignment, word wrapping by
/// the language's rule, the colour tokens, inversion and high contrast, and wheel scrolling of text taller than the
/// widget.
/// </summary>
public class Text : InteractiveSurface
{
    /// <summary>SDL_BUTTON_WHEELUP and SDL_BUTTON_WHEELDOWN, the SDL 1.2 codes the actions keep.</summary>
    public const byte WheelUp = 4;
    public const byte WheelDown = 5;

    private readonly List<int> _processedText = [];
    private readonly List<int> _lineWidth = [];
    private readonly List<int> _lineHeight = [];
    private RuntimeFont? _big;
    private RuntimeFont? _small;
    private RuntimeFont? _fontOriginal;
    private RuntimeLanguage? _language;
    private bool _invert;
    private bool _contrast;
    private bool _indent;
    private bool _ignoreSeparators;
    private int _scrollY;

    public Text(int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
    }

    /// <summary>Text::getText: the string as set (UTF-16 here, UTF-8 in the reference).</summary>
    public string Content { get; private set; } = string.Empty;

    /// <summary>Text::getFont: the font drawn with, the small one when big text does not fit.</summary>
    public RuntimeFont? Font { get; private set; }

    public bool WordWrap { get; private set; }

    public bool Scrollable { get; set; }

    public TextHorizontalAlign Align { get; private set; }

    public TextVerticalAlign VerticalAlign { get; private set; }

    /// <summary>What <see cref="SetHighContrast"/> has set.</summary>
    public bool HighContrast => _contrast;

    public byte Color { get; private set; }

    public byte SecondaryColor { get; private set; }

    /// <summary>
    /// The live options <see cref="InitText"/> handed down (the screen's <see cref="ScreenContext.Ui"/>), options of the
    /// text's own before it.
    /// </summary>
    public UiOptions Ui { get; private set; } = new();

    /// <summary>Options::debugUi, read at draw time: the text's bounds drawn in colour 5.</summary>
    public bool DebugUi => Ui.DebugUi;

    /// <summary>
    /// The processed code points: the string with the line breaks and indents word wrapping inserted and a custom-format
    /// token at the end padded to its three code points with zeros.
    /// </summary>
    public IReadOnlyList<int> ProcessedText => _processedText;

    /// <summary>Text::getNumLines.</summary>
    public int LineCount => WordWrap ? _lineHeight.Count : 1;

    public void SetBig()
    {
        Font = _big;
        _fontOriginal = _big;
        ProcessText();
    }

    public void SetSmall()
    {
        Font = _small;
        _fontOriginal = _small;
        ProcessText();
    }

    /// <summary>Text::initText: keeps the fonts and the language and draws small.</summary>
    public override void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language, UiOptions ui)
    {
        _big = big;
        _small = small;
        _language = language;
        Ui = ui ?? throw new ArgumentNullException(nameof(ui));
        SetSmall();
    }

    /// <summary>Text::setText: big text that does not fit falls back to small, unless it ends in a full stop.</summary>
    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Content = text;
        Font = _fontOriginal;
        ProcessText();
        if (text.Length != 0 && Font == _big && (GetTextWidth() > Width || GetTextHeight() > Height) && text[^1] != '.')
        {
            Font = _small;
            ProcessText();
        }
    }

    /// <summary>Text::setWordWrap: processes again only when a setting changes.</summary>
    public void SetWordWrap(bool wrap, bool indent = false, bool ignoreSeparators = false)
    {
        if (wrap == WordWrap && indent == _indent && ignoreSeparators == _ignoreSeparators) return;
        WordWrap = wrap;
        _indent = indent;
        _ignoreSeparators = ignoreSeparators;
        ProcessText();
    }

    public void SetInvert(bool invert)
    {
        _invert = invert;
        Invalidate();
    }

    public override void SetHighContrast(bool contrast)
    {
        _contrast = contrast;
        Invalidate();
    }

    public void SetAlign(TextHorizontalAlign align)
    {
        Align = align;
        Invalidate();
    }

    public void SetVerticalAlign(TextVerticalAlign align)
    {
        VerticalAlign = align;
        Invalidate();
    }

    /// <summary>Text::setColor: the primary and the secondary colour.</summary>
    public override void SetColor(byte color)
    {
        Color = color;
        SecondaryColor = color;
        Invalidate();
    }

    public override void SetSecondaryColor(byte color)
    {
        SecondaryColor = color;
        Invalidate();
    }

    /// <summary>Text::getTextHeight: one line's height, or all of them for -1.</summary>
    public int GetTextHeight(int line = -1)
    {
        if (line != -1) return _lineHeight[line];
        var height = 0;
        foreach (var lineHeight in _lineHeight) height += lineHeight;
        return height;
    }

    /// <summary>Text::getTextWidth: one line's width, or the widest for -1.</summary>
    public int GetTextWidth(int line = -1)
    {
        if (line != -1) return _lineWidth[line];
        var width = 0;
        foreach (var lineWidth in _lineWidth) width = Math.Max(width, lineWidth);
        return width;
    }

    /// <summary>
    /// Text::processText: measures each line and, with word wrapping, breaks a line at its last space or separator
    /// (or before the letter, for a language wrapping letters), keeping the first line's indentation and indenting
    /// wrapped lines when asked.
    /// </summary>
    private void ProcessText()
    {
        if (Font is null || _language is null) return;
        _processedText.Clear();
        _processedText.AddRange(UnicodeText.ToCodePoints(Content));
        _lineWidth.Clear();
        _lineHeight.Clear();
        _scrollY = 0;

        int width = 0, word = 0;
        int space = 0, textIndentation = 0;
        var start = true;
        var font = Font;
        var wrapping = _language.Wrapping;
        var str = _processedText;
        for (var c = 0; c <= str.Count; c++)
        {
            if (c == str.Count || UnicodeText.IsLinebreak(str[c]))
            {
                _lineWidth.Add(width);
                _lineHeight.Add(font.GetCharSize('\n').Height);
                start = true;
                width = 0;
                word = 0;
                if (c == str.Count) break;
                if (str[c] == UnicodeText.SmallLine) font = _small!;
            }
            else if (UnicodeText.IsSpace(str[c]) || (!_ignoreSeparators && UnicodeText.IsSeparator(str[c])))
            {
                if (c == textIndentation) textIndentation++;
                space = c;
                start = start && word == 0;
                width += font.GetCharSize(str[c]).Width;
                word = 0;
            }
            else if (str[c] == UnicodeText.CustomFormat)
            {
                if (c + 3 > str.Count)
                {
                    while (str.Count < c + 3) str.Add(0);
                    str[c + 1] = 0;
                    str[c + 2] = 0;
                }
                c += 2;
            }
            else if (str[c] != UnicodeText.ColorFlip)
            {
                var charWidth = font.GetCharSize(str[c]).Width;
                width += charWidth;
                word += charWidth;
                if (WordWrap && width >= Width && (!start || wrapping == TextWrapping.Letters))
                {
                    var indentLocation = c;
                    if (wrapping == TextWrapping.Words || UnicodeText.IsSpace(str[c]))
                    {
                        width -= word;
                        indentLocation = space;
                        if (UnicodeText.IsSpace(str[space]))
                        {
                            width -= font.GetCharSize(str[space]).Width;
                            str[space] = '\n';
                        }
                        else
                        {
                            str.Insert(space + 1, '\n');
                            indentLocation++;
                        }
                    }
                    else if (wrapping == TextWrapping.Letters)
                    {
                        str.Insert(c, '\n');
                        width -= charWidth;
                    }
                    if (textIndentation > 0)
                    {
                        for (var i = 0; i < textIndentation; i++) str.Insert(indentLocation + 1, '\t');
                        indentLocation += textIndentation;
                    }
                    if (_indent)
                    {
                        str.Insert(indentLocation + 1, '\t');
                        width += font.GetCharSize('\t').Width;
                    }
                    _lineWidth.Add(width);
                    _lineHeight.Add(font.GetCharSize('\n').Height);
                    if (wrapping == TextWrapping.Words) width = word;
                    else if (wrapping == TextWrapping.Letters) width = 0;
                    start = true;
                }
            }
        }
        Invalidate();
    }

    /// <summary>Text::getLineX: where a line starts by the alignment and the language's direction.</summary>
    private int GetLineX(int line)
    {
        var font = Font!;
        if (_language!.Direction == TextDirection.RightToLeft)
        {
            return Align switch
            {
                TextHorizontalAlign.Left => Width - 1,
                TextHorizontalAlign.Center => Width - (int)Math.Ceiling((Width + font.Spacing - _lineWidth[line]) / 2.0),
                _ => _lineWidth[line],
            };
        }
        return Align switch
        {
            TextHorizontalAlign.Center => (int)Math.Ceiling((Width + font.Spacing - _lineWidth[line]) / 2.0),
            TextHorizontalAlign.Right => Width - 1 - _lineWidth[line],
            _ => 0,
        };
    }

    /// <summary>
    /// Text::draw: each glyph's pixels shifted to the colour (times three in high contrast, mirrored around 3 when
    /// inverted), the colour tokens switching between the primary, the secondary and a custom colour.
    /// </summary>
    public override void Draw()
    {
        base.Draw();
        if (Content.Length == 0 || Font is null) return;
        if (DebugUi)
        {
            DrawRect(0, 0, Width, Height, 5);
            DrawRect(1, 1, Width - 2, Height - 2, 0);
        }

        var font = Font;
        var color = (int)Color;
        var isAltColor = false;
        var height = GetTextHeight();
        var line = 0;
        int y;
        if (Scrollable && Height - height < 0)
        {
            y = _scrollY;
        }
        else
        {
            y = VerticalAlign switch
            {
                TextVerticalAlign.Middle => (int)Math.Ceiling((Height - height) / 2.0),
                TextVerticalAlign.Bottom => Height - height,
                _ => 0,
            };
        }
        var x = GetLineX(line);
        var mul = _contrast ? 3 : 1;
        var dir = _language!.Direction == TextDirection.RightToLeft ? -1 : 1;
        var mid = _invert ? 3 : 0;
        var s = _processedText;
        for (var c = 0; c < s.Count; c++)
        {
            var ch = s[c];
            if (UnicodeText.IsSpace(ch) || ch == '\t')
            {
                x += dir * font.GetCharSize(ch).Width;
            }
            else if (UnicodeText.IsLinebreak(ch))
            {
                line++;
                y += font.GetCharSize(ch).Height;
                x = GetLineX(line);
                if (ch == UnicodeText.SmallLine) font = _small!;
            }
            else if (ch == UnicodeText.ColorFlip)
            {
                color = isAltColor ? Color : SecondaryColor;
                isAltColor = !isAltColor;
            }
            else if (ch == UnicodeText.CustomFormat)
            {
                var op = s[c + 1];
                var arg = s[c + 2];
                if (op == 'C')
                {
                    color = arg;
                    isAltColor = false;
                }
                else if (op == 'c' && arg == 'P')
                {
                    color = Color;
                    isAltColor = false;
                }
                else if (op == 'c' && arg == 'S')
                {
                    color = SecondaryColor;
                    isAltColor = true;
                }
                c += 2;
            }
            else
            {
                if (dir < 0) x += dir * font.GetCharSize(ch).Width;
                DrawGlyph(font, font.GetChar(ch), x, y, color, mul, mid);
                if (dir > 0) x += dir * font.GetCharSize(ch).Width;
            }
        }
    }

    /// <summary>Text::mousePress: the wheel scrolls a scrollable text taller than the widget by a font line.</summary>
    public override void MousePress(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.MousePress(action);
        if (!Scrollable || action.Button is not (WheelUp or WheelDown) || Font is null) return;
        var scrollArea = Height - GetTextHeight();
        if (scrollArea >= 0) return;
        var scrollAmount = Font.Height + Font.Spacing;
        if (action.Button == WheelDown) scrollAmount = -scrollAmount;
        _scrollY = Math.Clamp(_scrollY + scrollAmount, scrollArea, 0);
        Invalidate();
    }

    /// <summary>The PaletteShift shader over a glyph's rectangle: a non-zero pixel becomes off + src * mul + 2 (mid - src).</summary>
    private void DrawGlyph(RuntimeFont font, RuntimeFontGlyph glyph, int x, int y, int color, int mul, int mid)
    {
        var buffer = Buffer;
        if (buffer is null) return;
        var image = font.Images[glyph.Image].Image;
        for (var gy = 0; gy < glyph.Height; gy++)
        {
            var ty = y + gy;
            if ((uint)ty >= (uint)Height) continue;
            for (var gx = 0; gx < glyph.Width; gx++)
            {
                var tx = x + gx;
                if ((uint)tx >= (uint)Width) continue;
                int src = image.GetPixel(glyph.X + gx, glyph.Y + gy);
                if (src == 0) continue;
                var inverseOffset = mid != 0 ? 2 * (mid - src) : 0;
                buffer.SetPixel(tx, ty, unchecked((byte)(color + src * mul + inverseOffset)));
            }
        }
    }
}
