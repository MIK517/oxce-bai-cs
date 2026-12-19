using System.Globalization;
using System.Text;

namespace Oxce.Core.Text;

/// <summary>Unicode.h's helpers that <c>Language</c> and <c>Text</c> use: the text tokens, the code point checks and the number formats.</summary>
public static class UnicodeText
{
    /// <summary>Unicode::TOK_COLOR_FLIP, <c>{ALT}</c>: alternate between the primary and secondary colour.</summary>
    public const char ColorFlip = '\x01';

    /// <summary>Unicode::TOK_NL_SMALL, <c>{SMALLLINE}</c>: a line break and the small font from there.</summary>
    public const char SmallLine = '\x02';

    /// <summary>Unicode::TOK_CUSTOM_FORMAT, the custom text format tag.</summary>
    public const char CustomFormat = '\x1B';

    /// <summary>Unicode::TOK_NBSP, the non-breaking space.</summary>
    public const int NonBreakingSpace = 0xA0;

    /// <summary>Unicode::isLinebreak.</summary>
    public static bool IsLinebreak(int c) => c == '\n' || c == SmallLine;

    /// <summary>Unicode::isSpace: a blank, the non-breaking space included.</summary>
    public static bool IsSpace(int c) => c == ' ' || c == NonBreakingSpace;

    /// <summary>Unicode::isSeparator: a word separator.</summary>
    public static bool IsSeparator(int c) => c == '-' || c == '/';

    /// <summary>Unicode::isPrintable: visible to the user.</summary>
    public static bool IsPrintable(int c) => c > 32 && c != NonBreakingSpace;

    /// <summary>
    /// Unicode::convUtf8ToUtf32: the code points of UTF-8 bytes as the reference decodes them, without validation (a
    /// lead byte restarts the code point, a continuation byte shifts into it, and the code point is emitted at the end
    /// of the bytes, or before a byte that is no continuation when it is at most U+10FFFF).
    /// </summary>
    public static int[] ConvUtf8ToUtf32(ReadOnlySpan<byte> source)
    {
        var output = new List<int>(source.Length);
        var codepoint = 0u;
        for (var i = 0; i < source.Length;)
        {
            var ch = source[i];
            if (ch <= 0x7f) codepoint = ch;
            else if (ch <= 0xbf) codepoint = (codepoint << 6) | (uint)(ch & 0x3f);
            else if (ch <= 0xdf) codepoint = (uint)(ch & 0x1f);
            else if (ch <= 0xef) codepoint = (uint)(ch & 0x0f);
            else codepoint = (uint)(ch & 0x07);
            ++i;
            if (i == source.Length || ((source[i] & 0xc0) != 0x80 && codepoint <= 0x10ffff))
                output.Add(unchecked((int)codepoint));
        }
        return [.. output];
    }

    /// <summary>The code points of a string, as <see cref="ConvUtf8ToUtf32"/> gives them for its UTF-8 bytes.</summary>
    public static int[] ToCodePoints(string text) => ConvUtf8ToUtf32(Encoding.UTF8.GetBytes(text));

    /// <summary>Unicode::replace: every occurrence, the search resuming after each replacement.</summary>
    public static string Replace(string text, string find, string replacement)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrEmpty(find);
        ArgumentNullException.ThrowIfNull(replacement);
        var builder = new StringBuilder(text);
        for (var i = IndexOf(builder, find, 0); i >= 0; i = IndexOf(builder, find, i + replacement.Length))
            builder.Remove(i, find.Length).Insert(i, replacement);
        return builder.ToString();
    }

    /// <summary>A string for one line of one colour: each line break a space and each colour flip gone (the port's, for a status line and the screens without the layer's <c>Text</c>).</summary>
    public static string Flatten(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Replace('\n', ' ').Replace(SmallLine, ' ').Replace(ColorFlip.ToString(), "", StringComparison.Ordinal);
    }

    private static int IndexOf(StringBuilder builder, string find, int start) =>
        start > builder.Length ? -1 : builder.ToString().IndexOf(find, start, StringComparison.Ordinal);

    /// <summary>
    /// Unicode::formatNumber: thousands separated by non-breaking spaces; a one-byte currency symbol leads, a longer
    /// one (counted in UTF-8 bytes) trails, and the minus sign comes first.
    /// </summary>
    public static string FormatNumber(long value, string currency = "")
    {
        ArgumentNullException.ThrowIfNull(currency);
        var negative = value < 0;
        // The reference negates an int64_t; long.MinValue stays negative and prints its own minus sign.
        var digits = (negative ? unchecked(-value) : value).ToString(CultureInfo.InvariantCulture);
        var builder = new StringBuilder(digits);
        for (var spacer = digits.Length - 3; spacer > 0; spacer -= 3)
            builder.Insert(spacer, (char)NonBreakingSpace);
        if (currency.Length > 0)
        {
            if (Encoding.UTF8.GetByteCount(currency) > 1) builder.Append(currency);
            else builder.Insert(0, currency);
        }
        if (negative) builder.Insert(0, '-');
        return builder.ToString();
    }

    /// <summary>Unicode::formatFunding with the <c>extendedCurrencySymbol</c> constant (<c>$</c> by default).</summary>
    public static string FormatFunding(long funds, string currencySymbol) => FormatNumber(funds, currencySymbol);

    /// <summary>Unicode::formatPercentage.</summary>
    public static string FormatPercentage(int value) => value.ToString(CultureInfo.InvariantCulture) + "%";
}
