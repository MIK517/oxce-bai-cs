using System.Collections.Frozen;
using System.Globalization;

namespace Oxce.Core.Options;

/// <summary>
/// The user's options: one text value for every option of <see cref="UserOptionCatalog"/>, and the saved entries the catalog does not know,
/// kept so that a save writes them back as the
/// reference does (<c>Options::save</c> keeps "undefined options, because they could be from a different fork"). An immutable value:
/// <see cref="With"/> returns a changed copy. These are host state, not campaign state (ADR 0046).
/// </summary>
public sealed class UserOptions
{
    private readonly FrozenDictionary<string, string> _values;

    private UserOptions(FrozenDictionary<string, string> values, FrozenDictionary<string, string> unrecognized)
    {
        _values = values;
        Unrecognized = unrecognized;
    }

    /// <summary>Every option at its default: the state of a user who has never saved options.</summary>
    public static UserOptions Defaults { get; } = new(
        UserOptionCatalog.All.ToFrozenDictionary(static info => info.Id, static info => info.Default, StringComparer.Ordinal),
        FrozenDictionary<string, string>.Empty);

    /// <summary>
    /// Whether the mods' recommended options were applied once (<c>oxceRecommendedOptionsWereSet</c>). Only the options screen's reset to
    /// defaults clears it again (<c>OptionsDefaultsState.cpp:93</c>).
    /// </summary>
    public bool RecommendedOptionsWereSet => GetBool(UserOptionCatalog.RecommendedOptionsWereSetId);

    /// <summary>The saved entries of the options file that are not in the catalog, by key, as text.</summary>
    public IReadOnlyDictionary<string, string> Unrecognized { get; }

    /// <summary>The text of an option.</summary>
    /// <exception cref="KeyNotFoundException">The catalog has no such option.</exception>
    public string Get(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return _values.TryGetValue(id, out var text) ? text : throw new KeyNotFoundException($"Unknown user option '{id}'.");
    }

    /// <summary>Every option's canonical text by key (the catalog's, without the unrecognized entries): what a reader of a text map, such as the battle's, takes.</summary>
    public IReadOnlyDictionary<string, string> ToTextMap() => _values;

    /// <summary>The value of a bool option.</summary>
    public bool GetBool(string id) => bool.Parse(GetTyped(id, UserOptionType.Boolean));

    /// <summary>The value of an int option.</summary>
    public int GetInt(string id) => int.Parse(GetTyped(id, UserOptionType.Number), CultureInfo.InvariantCulture);

    /// <summary>The key code of a key option (an SDL 1.2 key code).</summary>
    public int GetKey(string id) => int.Parse(GetTyped(id, UserOptionType.KeyBinding), CultureInfo.InvariantCulture);

    /// <summary>The value of a string option.</summary>
    public string GetString(string id) => GetTyped(id, UserOptionType.Text);

    /// <summary>
    /// A copy with one option changed. The text is read as a value of the option's type (<see cref="UserOptionCatalog.TryNormalize"/>) and
    /// held in its canonical form.
    /// </summary>
    /// <exception cref="ArgumentException">The catalog has no such option, or the text is no value of its type.</exception>
    public UserOptions With(string id, string text)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(text);
        if (!UserOptionCatalog.TryGet(id, out var info))
            throw new ArgumentException($"Unknown user option '{id}'.", nameof(id));
        if (!UserOptionCatalog.TryNormalize(info.Type, text, out var canonical))
            throw new ArgumentException($"'{text}' is not a {info.Type} value for user option '{id}'.", nameof(text));
        var values = new Dictionary<string, string>(_values, StringComparer.Ordinal) { [id] = canonical };
        return new UserOptions(values.ToFrozenDictionary(StringComparer.Ordinal), Unrecognized.ToFrozenDictionary(StringComparer.Ordinal));
    }

    /// <summary>A copy with the given options as <paramref name="source"/> has them.</summary>
    public UserOptions WithFrom(UserOptions source, IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(ids);
        var values = new Dictionary<string, string>(_values, StringComparer.Ordinal);
        foreach (var id in ids) values[id] = source.Get(id);
        return new UserOptions(values.ToFrozenDictionary(StringComparer.Ordinal), Unrecognized.ToFrozenDictionary(StringComparer.Ordinal));
    }

    /// <summary>A copy with the flag set or cleared.</summary>
    public UserOptions WithRecommendedOptionsWereSet(bool value) =>
        With(UserOptionCatalog.RecommendedOptionsWereSetId, value ? "true" : "false");

    /// <summary>A copy that keeps the given entries the catalog does not know (a key of the catalog is refused).</summary>
    public UserOptions WithUnrecognized(IReadOnlyDictionary<string, string> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        foreach (var key in entries.Keys)
            if (UserOptionCatalog.TryGet(key, out _))
                throw new ArgumentException($"'{key}' is a known user option.", nameof(entries));
        return new UserOptions(_values, entries.ToFrozenDictionary(StringComparer.Ordinal));
    }

    private string GetTyped(string id, UserOptionType type)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (!UserOptionCatalog.TryGet(id, out var info))
            throw new KeyNotFoundException($"Unknown user option '{id}'.");
        if (info.Type != type)
            throw new InvalidOperationException($"User option '{id}' is a {info.Type} option, not a {type} option.");
        return _values[id];
    }
}
