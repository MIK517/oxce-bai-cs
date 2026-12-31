using System.Collections.Frozen;
using System.Globalization;

namespace Oxce.Core.Options;

/// <summary>
/// The catalog of user options the port holds: every option the reference registers (the table of <c>UserOptionCatalog.Entries.cs</c>, checked
/// against the captured oracle, see ADR 0046), the flag that records that the mods' recommended options were applied included, and after them
/// the options that only the port has.
/// </summary>
public static partial class UserOptionCatalog
{
    /// <summary>The key of the flag option that records that the mods' recommended options were applied (<c>oxceRecommendedOptionsWereSet</c>, <c>Options.cpp:372</c>).</summary>
    public const string RecommendedOptionsWereSetId = "oxceRecommendedOptionsWereSet";

    /// <summary>What a press does while others play in a battle: 0 nothing, as in the reference, 1 speeds their movement up, 2 goes on to the next window (ADR 0055).</summary>
    public const string OthersPlayPressId = "portOthersPlayPress";

    /// <summary>
    /// The instruments of MIDI music (ADR 0057): empty for the system's, the name of a file in the user folder's <c>SoundFonts</c>, or a whole path. No mod sets it, as the game opens
    /// what it names.
    /// </summary>
    public const string SoundFontId = "portSoundFont";

    /// <summary>How much of the reference's volume a battle's ambience has, in percent (ADR 0057).</summary>
    public const string AmbienceVolumeId = "portAmbienceVolume";

    /// <summary>Whether sound and music files are heard at the speed that the reference's conversion of their rate gives them, and not at their own (ADR 0057).</summary>
    public const string OriginalSampleSpeedId = "portOriginalSampleSpeed";

    /// <summary>The options that the reference does not have. They come last, so that the load of the reference's own options stops where it does there.</summary>
    public static IReadOnlyList<UserOptionInfo> PortOnly { get; } =
    [
        new(OthersPlayPressId, UserOptionType.Number, "1", "STR_BATTLESCAPE", "PORT_OTHERS_PLAY_PRESS", UserOptionOwner.Port),
        new(SoundFontId, UserOptionType.Text, "", "PORT_AUDIO", "PORT_SOUND_FONT", UserOptionOwner.Port) { PlayerOnly = true },
        new(AmbienceVolumeId, UserOptionType.Number, "100", "PORT_AUDIO", "PORT_AMBIENCE_VOLUME", UserOptionOwner.Port) { PlayerOnly = true },
        new(OriginalSampleSpeedId, UserOptionType.Boolean, "false", "PORT_AUDIO", "PORT_ORIGINAL_SAMPLE_SPEED", UserOptionOwner.Port) { PlayerOnly = true },
    ];

    private static readonly FrozenDictionary<string, UserOptionInfo> ById;

    static UserOptionCatalog()
    {
        All = [.. Entries, .. PortOnly];
        ById = All.ToFrozenDictionary(static entry => entry.Id, StringComparer.Ordinal);
    }

    /// <summary>Every option of the catalog: the reference's in its registration order, then <see cref="PortOnly"/>.</summary>
    public static IReadOnlyList<UserOptionInfo> All { get; }

    /// <summary>Finds an option by its key; the keys are case sensitive.</summary>
    public static bool TryGet(string id, out UserOptionInfo info)
    {
        ArgumentNullException.ThrowIfNull(id);
        return ById.TryGetValue(id, out info!);
    }

    /// <summary>
    /// Reads a text as a value of a type the way the reference's YAML load reads a scalar (<c>readVal(default)</c>, rapidyaml's
    /// <c>read</c>, <c>c4/yml/node.hpp:1610-1650</c> and <c>c4/charconv.hpp</c>): one leading <c>+</c> is skipped; a bool is
    /// <c>true</c>, <c>false</c>, <c>True</c>, <c>False</c>, <c>TRUE</c> or <c>FALSE</c> or any integer (non-zero is true); an int or a key is an
    /// integer in decimal or with a <c>0x</c>, <c>0b</c> or <c>0o</c> prefix (either case), with an optional <c>-</c>, that wraps at 32 bits
    /// instead of overflowing; a string is any text, the empty one included. Returns the canonical text, or false when the text is no value
    /// of the type.
    /// </summary>
    public static bool TryNormalize(UserOptionType type, string text, out string canonical)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (type == UserOptionType.Text)
        {
            canonical = text;
            return true;
        }

        var digits = text.StartsWith('+') ? text[1..] : text;
        switch (type)
        {
            case UserOptionType.Boolean:
                switch (digits)
                {
                    case "true" or "True" or "TRUE":
                        canonical = "true";
                        return true;
                    case "false" or "False" or "FALSE":
                        canonical = "false";
                        return true;
                }

                if (TryReadInt(digits, out var flag))
                {
                    canonical = flag != 0 ? "true" : "false";
                    return true;
                }

                break;
            default:
                if (TryReadInt(digits, out var number))
                {
                    canonical = number.ToString(CultureInfo.InvariantCulture);
                    return true;
                }

                break;
        }

        canonical = string.Empty;
        return false;
    }

    // c4::atoi (charconv.hpp:1454-1497): an optional '-', then digits in the base the 0x, 0b or 0o prefix says; wraps at 32 bits.
    private static bool TryReadInt(string text, out int value)
    {
        value = 0;
        if (text.Length == 0)
            return false;
        var start = 0;
        var sign = 1;
        if (text[0] == '-')
        {
            if (text.Length == 1)
                return false;
            start = 1;
            sign = -1;
        }

        var radix = 10;
        if (text[start] == '0' && text.Length > start + 1)
        {
            switch (text[start + 1])
            {
                case 'x' or 'X':
                    radix = 16;
                    start += 2;
                    break;
                case 'b' or 'B':
                    radix = 2;
                    start += 2;
                    break;
                case 'o' or 'O':
                    radix = 8;
                    start += 2;
                    break;
                default:
                    start++;
                    break;
            }

            if (start >= text.Length)
                return false;
        }

        var result = 0;
        for (var index = start; index < text.Length; index++)
        {
            var c = text[index];
            var digit = c is >= '0' and <= '9' ? c - '0' : c is >= 'a' and <= 'f' ? c - 'a' + 10 : c is >= 'A' and <= 'F' ? c - 'A' + 10 : int.MaxValue;
            if (digit >= radix)
                return false;
            result = unchecked((result * radix) + digit);
        }

        value = unchecked(result * sign);
        return true;
    }
}
