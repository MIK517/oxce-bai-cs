namespace Oxce.Core.Options;

/// <summary>The <c>-KEY VALUE</c> arguments over loaded options (<c>OptionInfo::load</c> of a map, <c>OptionInfo.cpp:131-169</c>).</summary>
public static class UserOptionArguments
{
    /// <summary>
    /// The options with every value of <paramref name="arguments"/>, keyed by the option's ID in lower case; a key that names no option does nothing. The values are read
    /// as a C++ stream reads them, not as <c>options.cfg</c> is: <c>1</c> and <c>True</c> are no <c>true</c>, an unreadable value is false or 0 and not the default, and
    /// a key option may hold a modifier key until the file is read again.
    /// </summary>
    public static UserOptions Apply(UserOptions options, IReadOnlyDictionary<string, string> arguments)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(arguments);
        foreach (var info in UserOptionCatalog.All)
        {
            if (!arguments.TryGetValue(ToLower(info.Id), out var text)) continue;
            options = options.With(info.Id, info.Type switch
            {
                UserOptionType.Boolean => ModUserOptions.ReadBoolean(text) ? "true" : "false",
                UserOptionType.Text => text,
                _ => ModUserOptions.ReadInteger(text).ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
        }

        return options;
    }

    /// <summary><c>tolower</c> of the C locale: ASCII letters only.</summary>
    public static string ToLower(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Concat(text.Select(static c => char.IsAsciiLetterUpper(c) ? (char)(c + 32) : c));
    }
}
