using System.Globalization;
using System.Text;

namespace Oxce.Core.Text;

/// <summary>
/// <c>Unicode::naturalCompare</c>: names in the order a person expects, as Windows' <c>StrCmpLogicalW</c> gives it and the same
/// on every system (ADR 0054). Punctuation comes before digits and digits before letters; a run of digits counts by its number;
/// case, accents, leading zeros, hyphens and apostrophes decide only between names that are otherwise the same.
/// </summary>
public sealed class NaturalOrder : IComparer<string>
{
    // Windows' order of the punctuation that counts, with the symbols of the game's font (Font.dat) among it.
    private const string Punctuation = " !\"#$%&()*,./:;?@[\\]^_`{|}~¡¦¨¯´¸¿¢£¤¥+<=>±«»§©¬®°µ¶·";

    private static readonly CompareInfo Letters = CultureInfo.InvariantCulture.CompareInfo;

    public static NaturalOrder Instance { get; } = new();

    private NaturalOrder()
    {
    }

    public int Compare(string? x, string? y)
    {
        if (x is null || y is null) return string.CompareOrdinal(x, y);
        var (i, j, zeros) = (0, 0, 0);
        while (true)
        {
            while (i < x.Length && IsMinor(x[i])) i++;
            while (j < y.Length && IsMinor(y[j])) j++;
            if (i == x.Length || j == y.Length)
            {
                if (i < x.Length || j < y.Length) return i < x.Length ? 1 : -1;
                break;
            }

            var kind = Kind(x[i]);
            var order = kind.CompareTo(Kind(y[j]));
            if (order != 0) return order;
            if (kind == 1)
            {
                order = CompareNumbers(x, ref i, y, ref j, ref zeros);
            }
            else if (kind == 2)
            {
                order = Letters.Compare(TakeLetters(x, ref i), TakeLetters(y, ref j), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
            }
            else
            {
                order = Punctuation.IndexOf(x[i++], StringComparison.Ordinal).CompareTo(Punctuation.IndexOf(y[j++], StringComparison.Ordinal));
            }

            if (order != 0) return order;
        }

        var tie = Letters.Compare(WithoutMinor(x), WithoutMinor(y), CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);
        if (tie == 0) tie = zeros;
        if (tie == 0) tie = x.Count(IsMinor).CompareTo(y.Count(IsMinor));
        return tie != 0 ? tie : string.CompareOrdinal(x, y);
    }

    private static bool IsMinor(char c) => c is '-' or '\'';

    private static int Kind(char c) => char.IsAsciiDigit(c) ? 1 : Punctuation.Contains(c, StringComparison.Ordinal) ? 0 : 2;

    // More leading zeros come first, but only between names that are otherwise the same.
    private static int CompareNumbers(string x, ref int i, string y, ref int j, ref int zeros)
    {
        var (first, firstZeros) = TakeNumber(x, ref i);
        var (second, secondZeros) = TakeNumber(y, ref j);
        if (zeros == 0) zeros = secondZeros.CompareTo(firstZeros);
        return first.Length != second.Length ? first.Length.CompareTo(second.Length) : string.CompareOrdinal(first, second);
    }

    private static (string Digits, int Zeros) TakeNumber(string text, ref int index)
    {
        var start = index;
        while (index < text.Length && char.IsAsciiDigit(text[index])) index++;
        var digits = text[start..index].TrimStart('0');
        return (digits, index - start - digits.Length);
    }

    private static string TakeLetters(string text, ref int index)
    {
        var letters = new StringBuilder();
        for (; index < text.Length && (IsMinor(text[index]) || Kind(text[index]) == 2); index++)
        {
            if (!IsMinor(text[index])) letters.Append(text[index]);
        }

        return letters.ToString();
    }

    private static string WithoutMinor(string text) => string.Concat(text.Where(static c => !IsMinor(c)));
}
