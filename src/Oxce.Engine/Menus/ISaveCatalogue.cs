using Oxce.Core.Text;

namespace Oxce.Engine.Menus;

/// <summary>A save as the lists show it (<c>SaveInfo</c>).</summary>
/// <param name="FileName">The save's ID for <see cref="ISaveCatalogue"/>: its file's name, without a folder.</param>
/// <param name="DisplayName">The campaign's name, or what an automatic save is called.</param>
/// <param name="Reserved">A quick save or an autosave, which the game names itself.</param>
/// <param name="Timestamp">When it was written, in seconds since 1970 (UTC).</param>
/// <param name="Date">The local date, as <c>yyyy-MM-dd</c>.</param>
/// <param name="Time">The local time, as <c>HH:mm</c>.</param>
/// <param name="Details">The campaign's time, or the battle's mission and turn.</param>
/// <param name="ModIds">The mods it was played with, for the question before a save whose mods are not active.</param>
public sealed record SaveEntry(
    string FileName, string DisplayName, bool Reserved, long Timestamp, string Date, string Time, string Details, IReadOnlyList<string> ModIds);

/// <summary><c>SaveSort</c>: the <c>saveOrder</c> option's values.</summary>
public enum SaveOrder
{
    NameAscending,
    NameDescending,
    DateAscending,
    DateDescending,
}

/// <summary>The saves of the active master as the menu screens ask for them (ADR 0054); the app implements it.</summary>
public interface ISaveCatalogue
{
    /// <summary><c>SavedGame::getList</c>: the saves that can be read, the quick save and the autosaves first, each by file name. The others are logged.</summary>
    /// <param name="automatic">With the quick save and the autosaves.</param>
    IReadOnlyList<SaveEntry> List(bool automatic);

    /// <summary><c>SavedGame::QUICKSAVE</c>: the file of the quick save, whether there is one or not.</summary>
    string QuickSave { get; }

    /// <summary>Whether the file is there.</summary>
    bool Exists(string fileName);

    /// <summary><c>DeleteGameState::btnYesClick</c>: whether the file was deleted; the log has the reason of a failure.</summary>
    bool Delete(string fileName);

    /// <summary>
    /// <c>ListSaveState::saveGame</c>: the file for a save of the name, which is no existing file unless it is the replaced save's.
    /// A replaced save of another name is renamed to it first; when that fails it stays as it was and the new save is another file.
    /// </summary>
    /// <param name="name">What the player typed.</param>
    /// <param name="replaced">The file name of the save chosen in the list; null for a new one.</param>
    string TakeFile(string name, string? replaced);
}

/// <summary>The order of the lists of saves (<c>ListGamesState::sortList</c>).</summary>
public static class SaveList
{
    /// <summary>The saves in the option's order, the automatic ones first in each; a value the option does not have keeps the order.</summary>
    public static IReadOnlyList<SaveEntry> Sort(IReadOnlyList<SaveEntry> saves, SaveOrder order)
    {
        ArgumentNullException.ThrowIfNull(saves);
        var reserved = saves.OrderByDescending(static save => save.Reserved);
        return order switch
        {
            SaveOrder.NameAscending => [.. reserved.ThenBy(static save => save.DisplayName, NaturalOrder.Instance)],
            SaveOrder.NameDescending => [.. reserved.ThenByDescending(static save => save.DisplayName, NaturalOrder.Instance)],
            SaveOrder.DateAscending => [.. reserved.ThenBy(static save => save.Timestamp)],
            SaveOrder.DateDescending => [.. reserved.ThenByDescending(static save => save.Timestamp)],
            _ => saves,
        };
    }

    /// <summary><c>ListLoadState::init</c>'s save for <c>-continue</c>: the latest, the first of several in the list's order; null without one.</summary>
    public static SaveEntry? Newest(IReadOnlyList<SaveEntry> sorted)
    {
        ArgumentNullException.ThrowIfNull(sorted);
        SaveEntry? newest = null;
        foreach (var save in sorted)
        {
            if (save.Timestamp > (newest?.Timestamp ?? 0)) newest = save;
        }

        return newest;
    }
}
