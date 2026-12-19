namespace Oxce.Core.Options;

/// <summary>An entry of the options file's <c>mods</c> sequence (<c>Options::mods</c>): a mod's ID and whether the player has it switched on.</summary>
public readonly record struct UserModEntry(string Id, bool Active);

/// <summary>
/// Where the user's options persist. The host gives its store to whatever reads or applies the options (the app's file in the user
/// folder, <see cref="InMemoryUserOptionsStore"/> in tests); the game reads <see cref="UserOptions"/> values and never a path (ADR 0046).
/// </summary>
public interface IUserOptionsStore
{
    /// <summary>The options as last saved, or <see cref="UserOptions.Defaults"/> when nothing was saved or the saved text is no readable options file; a file the store cannot open is an error.</summary>
    UserOptions Load();

    /// <summary>
    /// The saved mod list in its order, or null when the file gives none (no file, an old or unreadable one, an empty list) and the installed games decide
    /// (<c>Options::load</c>, <c>_setDefaultMods</c>). A list that breaks off at its first entry is empty, not null.
    /// </summary>
    IReadOnlyList<UserModEntry>? LoadMods();

    /// <summary>Persists the options, replacing what was saved; the saved mod list stays.</summary>
    void Save(UserOptions options);

    /// <summary>Persists the options and the mod list together, as <c>Options::save</c> does.</summary>
    void Save(UserOptions options, IReadOnlyList<UserModEntry> mods);
}

/// <summary>A store that keeps its options in memory and counts its saves.</summary>
public sealed class InMemoryUserOptionsStore : IUserOptionsStore
{
    private UserOptions _options;
    private IReadOnlyList<UserModEntry>? _mods;

    /// <summary>Creates a store holding the given options, the defaults when none are given, and the given mod list.</summary>
    public InMemoryUserOptionsStore(UserOptions? options = null, IReadOnlyList<UserModEntry>? mods = null)
    {
        _options = options ?? UserOptions.Defaults;
        _mods = mods;
    }

    /// <summary>How many times <see cref="Save"/> was called.</summary>
    public int SaveCount { get; private set; }

    /// <inheritdoc />
    public UserOptions Load() => _options;

    /// <inheritdoc />
    public IReadOnlyList<UserModEntry>? LoadMods() => _mods;

    /// <inheritdoc />
    public void Save(UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        SaveCount++;
    }

    /// <inheritdoc />
    public void Save(UserOptions options, IReadOnlyList<UserModEntry> mods)
    {
        ArgumentNullException.ThrowIfNull(mods);
        Save(options);
        _mods = mods.Count == 0 ? null : [.. mods];
    }
}
