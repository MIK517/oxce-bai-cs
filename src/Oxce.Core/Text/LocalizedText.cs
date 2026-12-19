using System.Globalization;

namespace Oxce.Core.Text;

/// <summary>
/// LocalizedText: a looked-up string whose <c>{0}</c>, <c>{1}</c>, ... markers <see cref="Arg(string)"/> replaces in
/// turn, the first call replacing <c>{0}</c>.
/// </summary>
public readonly record struct LocalizedText(string Text)
{
    private readonly int _nextArg;

    private LocalizedText(string text, int nextArg) : this(text) => _nextArg = nextArg;

    /// <summary>
    /// LocalizedText::arg: replaces every occurrence of the next marker (the search resuming after each value) and moves
    /// to the following marker, also when this one is absent. This is the non-const overload the reference's call sites
    /// take on their temporaries; the const one, which stays on an absent marker, is not ported.
    /// </summary>
    public LocalizedText Arg(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var current = Text ?? string.Empty;
        var marker = "{" + _nextArg.ToString(CultureInfo.InvariantCulture) + "}";
        var text = current.Contains(marker, StringComparison.Ordinal) ? UnicodeText.Replace(current, marker, value) : current;
        return new LocalizedText(text, _nextArg + 1);
    }

    /// <summary>An integer argument, written as the reference's stream writes it.</summary>
    public LocalizedText Arg(long value) => Arg(value.ToString(CultureInfo.InvariantCulture));

    public override string ToString() => Text ?? string.Empty;

    public static implicit operator string(LocalizedText text) => text.Text ?? string.Empty;
}
