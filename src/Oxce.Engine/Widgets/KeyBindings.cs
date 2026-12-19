using Oxce.Core.Options;
using Oxce.Engine.Input;

namespace Oxce.Engine.Widgets;

/// <summary>
/// ADR 0051's action map: every key option of the user options (<c>keyOk</c>, <c>keyCancel</c>, <c>keyBattleEndTurn</c>
/// …) as the SDL3 key code the host's events carry, translated from the option's SDL 1.2 code by
/// <see cref="LegacyKeyCodes"/>. A screen hooks or asks for an action by its option, never for a raw code. A code the
/// table lacks stays in the options unchanged and binds nothing here (<see cref="Untranslated"/>).
/// </summary>
public sealed class KeyBindings
{
    /// <summary>The diagnostic code of <see cref="Warning"/>.</summary>
    public const string UntranslatedCode = "OXCE-UI-0001";

    private readonly Dictionary<string, int> _keys;

    private KeyBindings(Dictionary<string, int> keys, IReadOnlyList<(string Id, int Code)> untranslated)
    {
        _keys = keys;
        Untranslated = untranslated;
    }

    /// <summary>The bindings of <see cref="UserOptions.Defaults"/>.</summary>
    public static KeyBindings Defaults { get; } = FromOptions(UserOptions.Defaults);

    /// <summary>The key options whose SDL 1.2 code the table lacks, in the catalog's order.</summary>
    public IReadOnlyList<(string Id, int Code)> Untranslated { get; }

    /// <summary>What the app tells the player about one of <see cref="Untranslated"/> (ADR 0051: reported once).</summary>
    public static string Warning((string Id, int Code) untranslated) =>
        $"Key option {untranslated.Id}: SDL 1.2 key code {untranslated.Code} has no SDL3 key; the key is unbound.";

    public static KeyBindings FromOptions(UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var keys = new Dictionary<string, int>(StringComparer.Ordinal);
        var untranslated = new List<(string, int)>();
        foreach (var info in UserOptionCatalog.All)
        {
            if (info.Type != UserOptionType.KeyBinding) continue;
            var legacy = options.GetKey(info.Id);
            if (LegacyKeyCodes.ToSdl3(legacy) is { } code) keys[info.Id] = code;
            else
            {
                keys[info.Id] = 0;
                untranslated.Add((info.Id, legacy));
            }
        }
        return new KeyBindings(keys, untranslated);
    }

    /// <summary>The SDL3 key code of the key option <paramref name="optionId"/>; 0 when unbound or untranslated.</summary>
    /// <exception cref="ArgumentException">The id names no key option.</exception>
    public int this[string optionId] => _keys.TryGetValue(optionId, out var code)
        ? code
        : throw new ArgumentException($"'{optionId}' is not a key option.", nameof(optionId));

    /// <summary>Whether <paramref name="action"/> is a key press or release of the key option <paramref name="optionId"/>.</summary>
    public bool Is(InterfaceAction action, string optionId)
    {
        ArgumentNullException.ThrowIfNull(action);
        var code = this[optionId];
        return code != 0 && action.Kind is InterfaceActionKind.KeyDown or InterfaceActionKind.KeyUp && action.Key == code;
    }
}
