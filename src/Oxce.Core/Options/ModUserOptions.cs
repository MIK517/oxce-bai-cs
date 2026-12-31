using System.Globalization;

namespace Oxce.Core.Options;

/// <summary>
/// What the loaded mods do to the user's options once the content has loaded (<c>Mod::loadAll</c>, <c>Mod.cpp:2443-2479</c>): the recommended options applied once under
/// <c>oxceRecommendedOptionsWereSet</c>, then the fixed options at every load, each followed by a save of the user's options (ADR 0046).
/// </summary>
public static class ModUserOptions
{
    /// <summary><c>SavedGame::MAX_EQUIPMENT_LAYOUT_TEMPLATES</c> (<c>SavedGame.h:119</c>), the limit of <c>oxceMaxEquipmentLayoutTemplates</c>.</summary>
    public const int MaxEquipmentLayoutTemplates = 50;

    /// <summary>The two keys the recommended pass erases before it loads (<c>Mod.cpp:2445-2446</c>).</summary>
    public static IReadOnlySet<string> RemovedRecommended { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "maximizeInfoScreens", "oxceModValidationLevel",
    };

    /// <summary>
    /// The six keys the fixed pass erases before it loads (<c>Mod.cpp:2464-2469</c>), so a mod can recommend the last four but not fix them: the player's own settings
    /// (<c>oxceLinks</c>, <c>oxceUpdateCheck</c>, <c>maximizeInfoScreens</c>, <c>oxceModValidationLevel</c>, <c>oxceAutoNightVisionThreshold</c>) and the craft equipment management.
    /// </summary>
    public static IReadOnlySet<string> RemovedFixed { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "oxceLinks", "oxceUpdateCheck", "maximizeInfoScreens", "oxceModValidationLevel", "oxceAutoNightVisionThreshold", "oxceAlternateCraftEquipmentManagement",
    };

    /// <summary>
    /// The three steps of <c>Mod::loadAll</c> over the store: with recommended options and the flag clear, the recommended options are applied, the flag set and the options saved;
    /// with fixed options, they are applied and the options saved again (so a fixed value stays in the file after its mod is removed); then the options not visible in the GUI are
    /// validated, in the returned value only. The result is what a new campaign and every battle read.
    /// </summary>
    public static UserOptions Apply(IUserOptionsStore store, IReadOnlyDictionary<string, string> recommended, IReadOnlyDictionary<string, string> fixedOptions)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(recommended);
        ArgumentNullException.ThrowIfNull(fixedOptions);
        var options = store.Load();
        if (recommended.Count != 0 && !options.RecommendedOptionsWereSet)
        {
            options = Load(options, recommended, RemovedRecommended).WithRecommendedOptionsWereSet(true);
            store.Save(options);
        }
        if (fixedOptions.Count != 0)
        {
            options = Load(options, fixedOptions, RemovedFixed);
            store.Save(options);
        }
        return CheckTemplates(options);
    }

    // Mod::loadAll's check after the fixed options.
    private static UserOptions CheckTemplates(UserOptions options)
    {
        var templates = EquipmentLayoutTemplates(options);
        return templates == options.GetInt(EquipmentLayoutTemplatesId) ? options : options.With(EquipmentLayoutTemplatesId, templates.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>What an <c>oxceMaxEquipmentLayoutTemplates</c> that is not 10 to 50 in tens counts as (<c>Mod.cpp:2483</c>).</summary>
    public const int DefaultEquipmentLayoutTemplates = 20;

    private const string EquipmentLayoutTemplatesId = "oxceMaxEquipmentLayoutTemplates";

    /// <summary><c>oxceMaxEquipmentLayoutTemplates</c> as it counts.</summary>
    public static int EquipmentLayoutTemplates(UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var templates = options.GetInt(EquipmentLayoutTemplatesId);
        return templates is < 10 or > MaxEquipmentLayoutTemplates || templates % 10 != 0 ? DefaultEquipmentLayoutTemplates : templates;
    }

    /// <summary>
    /// The fixed pass of <see cref="Apply"/> over options in hand, without a store: what the host is given when the options screens change the options of a running campaign,
    /// whose draft may have lost a fixed value to the defaults.
    /// </summary>
    public static UserOptions WithFixed(UserOptions options, IReadOnlyDictionary<string, string> fixedOptions)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(fixedOptions);
        return fixedOptions.Count == 0 ? options : CheckTemplates(Load(options, fixedOptions, RemovedFixed));
    }

    /// <summary>
    /// <c>OptionInfo::load(map, false)</c> for every option with a category that is not a key binding or the player's alone, over a map without the removed keys: a bool is read as <c>boolalpha</c> reads it
    /// (the case-sensitive <c>true</c> prefix, anything else false), an int through a decimal stream (its leading digits, 0 without any), a string as it is; a key of the map that
    /// no such option has is ignored.
    /// </summary>
    private static UserOptions Load(UserOptions options, IReadOnlyDictionary<string, string> map, IReadOnlySet<string> removed)
    {
        foreach (var info in UserOptionCatalog.All)
        {
            if (info.Type == UserOptionType.KeyBinding || info.Category.Length == 0 || info.PlayerOnly || removed.Contains(info.Id) || !map.TryGetValue(info.Id, out var text)) continue;
            options = options.With(info.Id, info.Type switch
            {
                UserOptionType.Boolean => ReadBoolean(text) ? "true" : "false",
                UserOptionType.Number => ReadInteger(text).ToString(System.Globalization.CultureInfo.InvariantCulture),
                _ => text,
            });
        }
        return options;
    }

    /// <summary><c>ss &gt;&gt; std::boolalpha &gt;&gt; b</c>: leading classic-locale whitespace, then the case-sensitive <c>true</c> prefix; a failed read, and an empty text (where the reference leaves the bool uninitialized), are false.</summary>
    public static bool ReadBoolean(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var span = text.AsSpan();
        var start = 0;
        while (start < span.Length && span[start] is ' ' or '\t' or '\n' or '\r' or '\f' or '\v') start++;
        return span[start..].StartsWith("true", StringComparison.Ordinal);
    }

    /// <summary><c>ss &gt;&gt; std::dec &gt;&gt; i</c>: leading whitespace, an optional sign and decimal digits; a failed read stores 0 and an out-of-range value the nearest limit.</summary>
    public static int ReadInteger(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var span = text.AsSpan();
        var index = 0;
        while (index < span.Length && span[index] is ' ' or '\t' or '\n' or '\r' or '\f' or '\v') index++;
        var negative = index < span.Length && span[index] == '-';
        if (index < span.Length && span[index] is '-' or '+') index++;
        long magnitude = 0;
        var digits = 0;
        for (; index < span.Length && char.IsAsciiDigit(span[index]); index++, digits++)
            magnitude = Math.Min(magnitude * 10 + (span[index] - '0'), (long)int.MaxValue + 1);
        if (digits == 0) return 0;
        return (int)Math.Clamp(negative ? -magnitude : magnitude, int.MinValue, int.MaxValue);
    }
}
