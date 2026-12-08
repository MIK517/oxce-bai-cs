namespace Oxce.Core.Options;

/// <summary>
/// Where the user's options persist. The host gives its store to whatever reads or applies the options (the app's file in the user
/// folder, <see cref="InMemoryUserOptionsStore"/> in tests); the game reads <see cref="UserOptions"/> values and never a path (ADR 0046).
/// </summary>
public interface IUserOptionsStore
{
    /// <summary>The options as last saved, or <see cref="UserOptions.Defaults"/> when nothing was saved or the saved text is no readable options file; a file the store cannot open is an error.</summary>
    UserOptions Load();

    /// <summary>Persists the options, replacing what was saved.</summary>
    void Save(UserOptions options);
}

/// <summary>A store that keeps its options in memory and counts its saves.</summary>
public sealed class InMemoryUserOptionsStore : IUserOptionsStore
{
    private UserOptions _options;

    /// <summary>Creates a store holding the given options, the defaults when none are given.</summary>
    public InMemoryUserOptionsStore(UserOptions? options = null) => _options = options ?? UserOptions.Defaults;

    /// <summary>How many times <see cref="Save"/> was called.</summary>
    public int SaveCount { get; private set; }

    /// <inheritdoc />
    public UserOptions Load() => _options;

    /// <inheritdoc />
    public void Save(UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        SaveCount++;
    }
}
