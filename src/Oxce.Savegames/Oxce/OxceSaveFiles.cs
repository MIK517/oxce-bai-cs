using System.Globalization;
using Oxce.Core.Options;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Savegames.Oxce;

/// <summary>The names of the save files (<c>SaveGameState</c>'s constructors, <c>CrossPlatform::sanitizeFilename</c>), without a folder.</summary>
public static class OxceSaveFiles
{
    /// <summary>The extension of the player's own saves.</summary>
    public const string Extension = ".sav";

    /// <summary>The extension of the quick save and the autosaves.</summary>
    public const string AutomaticExtension = ".asav";

    /// <summary><c>SavedGame::QUICKSAVE</c>.</summary>
    public const string Quick = "_quick_.asav";

    /// <summary><c>SavedGame::AUTOSAVE_GEOSCAPE</c>: the only geoscape autosave, or the end of each slot's name.</summary>
    public const string GeoscapeAutosave = "_autogeo_.asav";

    /// <summary><c>SavedGame::AUTOSAVE_BATTLESCAPE</c>: the only battle autosave, or the end of each slot's name.</summary>
    public const string BattleAutosave = "_autobattle_.asav";

    /// <summary><c>SAVE_AUTO_GEOSCAPE</c>: one of <c>oxceGeoAutosaveSlots</c> in turn, or the only file.</summary>
    /// <param name="options">The user's options.</param>
    /// <param name="day">The campaign's days passed for the daily save; 0 for the save after a month or a mission.</param>
    public static string ForGeoscape(UserOptions options, int day)
    {
        ArgumentNullException.ThrowIfNull(options);
        var (frequency, slots) = (options.GetInt("oxceGeoAutosaveFrequency"), options.GetInt("oxceGeoAutosaveSlots"));
        return frequency > 0 && slots is >= 2 and <= 10 && day > 0 ? Slot(day, frequency, slots, GeoscapeAutosave) : GeoscapeAutosave;
    }

    /// <summary>
    /// <c>SAVE_AUTO_BATTLESCAPE</c>: one of <c>autosaveSlots</c> in turn, or the only file. An <c>autosaveFrequency</c> of 0, by
    /// which the reference divides, gives the only file.
    /// </summary>
    public static string ForBattle(UserOptions options, int turn)
    {
        ArgumentNullException.ThrowIfNull(options);
        var (frequency, slots) = (options.GetInt("autosaveFrequency"), options.GetInt("autosaveSlots"));
        return turn > 0 && slots is >= 2 and <= 10 && frequency != 0 ? Slot(turn, frequency, slots, BattleAutosave) : BattleAutosave;
    }

    /// <summary><c>SAVE_INSTA</c>: a file of its own for each second.</summary>
    /// <param name="now">The local time.</param>
    public static string ForInstant(DateTime now) =>
        "Instasave_" + now.ToString("yyyy'-'MM'-'dd'_'HH'-'mm'-'ss", CultureInfo.InvariantCulture) + Extension;

    /// <summary>The file of a save the player names, and of an ironman campaign (<c>SAVE_IRONMAN</c>).</summary>
    public static string ForName(string name) => Sanitize(name) + Extension;

    /// <summary>
    /// The file of a save the campaign or the battle asked a developer command for, or null for none. An ironman campaign has its one
    /// save; the battle's turn save is otherwise its autosave when the <c>autosave</c> option is on (<c>BattlescapeState::init</c>).
    /// </summary>
    /// <param name="request">What was asked for.</param>
    /// <param name="ironman">Whether the campaign has one save only.</param>
    /// <param name="autosave">The <c>autosave</c> option.</param>
    /// <param name="campaignFile">The campaign's own file.</param>
    /// <param name="options">The user's options, for the slots.</param>
    /// <param name="turn">The battle's turn.</param>
    public static string? ForRequest(CampaignSaveRequested request, bool ironman, bool autosave, string campaignFile, UserOptions options, int turn)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(campaignFile);
        return request.Kind switch
        {
            CampaignSaveKind.Ironman => campaignFile,
            CampaignSaveKind.BattleTurnOne => ironman ? campaignFile : autosave ? ForBattle(options, turn) : null,
            _ => ForGeoscape(options, request.Day),
        };
    }

    /// <summary><c>CrossPlatform::sanitizeFilename</c>: the characters a file name cannot have become underscores.</summary>
    public static string Sanitize(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return string.Concat(name.Select(static c => c is '<' or '>' or ':' or '*' or '|' or '"' or '\'' or '/' or '?' or '\0' or '\\' ? '_' : c));
    }

    private static string Slot(int count, int frequency, int slots, string name) =>
        string.Create(CultureInfo.InvariantCulture, $"_{count / frequency % slots}{name}");
}
