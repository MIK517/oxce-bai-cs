using System.Globalization;
using Microsoft.Extensions.Logging;
using Oxce.Core.Random;
using Oxce.Engine.Menus;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Savegames.Oxce;

/// <summary>
/// The save files of one master (ADR 0054), the only place in the app that touches them: the list for the menus, the files' names,
/// and the reading and writing for <see cref="GameSession"/>.
/// </summary>
/// <param name="folder">The master's folder (<c>Options::getMasterUserFolder</c>); null when its ID cannot name one: it has no saves and none is written.</param>
/// <param name="masterId">The active master, whose saves are listed.</param>
/// <param name="log">Told of the files left out and of failures.</param>
/// <param name="language">The language of the list's texts, asked for at each list.</param>
/// <param name="clock">The local time of the dates; the system's by default.</param>
internal sealed class SaveCatalogue(string? folder, string masterId, GameLog log, Func<RuntimeLanguage> language, TimeProvider? clock = null) : ISaveCatalogue
{
    private static readonly string[] Months =
        ["STR_JAN", "STR_FEB", "STR_MAR", "STR_APR", "STR_MAY", "STR_JUN", "STR_JUL", "STR_AUG", "STR_SEP", "STR_OCT", "STR_NOV", "STR_DEC"];

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public IReadOnlyList<SaveEntry> List(bool automatic)
    {
        string[] files;
        try
        {
            files = Directory.Exists(folder) ? [.. Directory.EnumerateFileSystemEntries(folder).Select(static path => Path.GetFileName(path))] : [];
        }
        catch (Exception error) when (IsFileError(error))
        {
            log.Write(LogLevel.Error, $"The folder of the saves could not be read: {error.Message}");
            return [];
        }

        var saves = new List<SaveEntry>();
        if (automatic) Add(OxceSaveFiles.AutomaticExtension);
        Add(OxceSaveFiles.Extension);
        return saves;

        void Add(string extension)
        {
            foreach (var file in files.Where(file => Path.GetExtension(file).Equals(extension, StringComparison.OrdinalIgnoreCase))
                         .Order(StringComparer.OrdinalIgnoreCase).ThenBy(static file => file, StringComparer.Ordinal))
            {
                try
                {
                    var path = PathOf(file);
                    var header = OxceSaveHeader.ReadFile(path);
                    // getList asks _isCurrentGameType before anything of the save is described.
                    if (header.IsOf(masterId)) saves.Add(Describe(file, header, File.GetLastWriteTimeUtc(path)));
                    else log.Write(LogLevel.Debug, "skipping save from inactive master: " + file);
                }
                catch (Exception error) when (IsFileError(error) || error is InvalidDataException or YamlFormatException)
                {
                    log.Write(LogLevel.Error, $"{file}: {error.Message}");
                }
            }
        }
    }

    public string QuickSave => OxceSaveFiles.Quick;

    public bool Exists(string fileName) => folder is not null && File.Exists(PathOf(fileName));

    public bool Delete(string fileName)
    {
        try
        {
            var path = PathOf(fileName);
            // File.Delete says nothing of a file that is not there; the reference's deleteFile fails.
            if (!File.Exists(path)) throw new FileNotFoundException("There is no such file.");
            File.Delete(path);
            return true;
        }
        catch (Exception error) when (IsFileError(error))
        {
            log.Write(LogLevel.Error, $"The save '{fileName}' could not be deleted: {error.Message}");
            return false;
        }
    }

    /// <summary>
    /// <c>ListSaveState::saveGame</c>: the file for a save of the name, which is no existing file unless it is the replaced save's.
    /// A replaced save of another name is renamed to it first; when that fails it stays as it was and the new save is another file.
    /// </summary>
    /// <param name="name">What the player typed.</param>
    /// <param name="replaced">The file name of the save chosen in the list; null for a new one.</param>
    public string TakeFile(string name, string? replaced)
    {
        var file = OxceSaveFiles.ForName(name);
        if (folder is null || replaced == file) return file;
        for (var stem = OxceSaveFiles.Sanitize(name); Path.Exists(PathOf(file)); file = stem + OxceSaveFiles.Extension) stem += "_";
        if (replaced is null) return file;
        try
        {
            // The loop found the name free: without overwriting, a file another program makes in between survives.
            File.Move(PathOf(replaced), PathOf(file), overwrite: false);
        }
        catch (Exception error) when (IsFileError(error))
        {
            log.Write(LogLevel.Warning, $"The save '{replaced}' could not be renamed to '{file}': {error.Message}");
        }

        return file;
    }

    /// <summary><c>SAVE_INSTA</c>'s file at this second.</summary>
    public string InstantFile() => OxceSaveFiles.ForInstant(_clock.GetLocalNow().DateTime);

    /// <summary>
    /// The file name of <c>-load</c>'s path (<see cref="LoadNamed"/>) when that file is one of this folder's; null for a file
    /// elsewhere, which is never written.
    /// </summary>
    public string? NameInFolder(string path)
    {
        var full = Path.GetFullPath(Path.Combine(Folder, path));
        return string.Equals(Path.GetDirectoryName(full), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Folder)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ? Path.GetFileName(full) : null;
    }

    /// <summary>
    /// <c>SavedGame::save</c> and the move over the old file: the save is complete on the disk before it takes the name, so a
    /// failure leaves the old one.
    /// </summary>
    /// <param name="source">The document the campaign was loaded from, whose unknown values are kept; null for a new campaign.</param>
    /// <exception cref="IOException">The file could not be written, or not take its name: the message says where it is kept.</exception>
    /// <exception cref="UnauthorizedAccessException">The same.</exception>
    public void Write(string fileName, CampaignSnapshot campaign, OxceSaveDocument? source, OxceSaveWriteOptions options)
    {
        var path = PathOf(fileName);
        if (source is null) OxceSaveAdapter.WriteNewCampaignAtomic(path, campaign, options);
        else OxceSaveAdapter.RewriteLoadedCampaignAtomic(path, campaign, source, options);
    }

    /// <summary><c>SavedGame::load</c>.</summary>
    public LoadedOxceCampaign Load(string fileName, RuntimeContent content, IStatefulRandomSource random, OxceSaveLoadOptions options) =>
        OxceSaveAdapter.LoadFile(PathOf(fileName), content, random, options);

    /// <summary>
    /// The file of <c>-load</c>, which the player names: joined to the master's folder with the folders in it, or a whole path. It is
    /// only read; nothing else of the catalogue takes a path (ADR 0054).
    /// </summary>
    public LoadedOxceCampaign LoadNamed(string path, RuntimeContent content, IStatefulRandomSource random, OxceSaveLoadOptions options) =>
        OxceSaveAdapter.LoadFile(Path.Combine(Folder, path), content, random, options);

    private string PathOf(string fileName)
    {
        if (fileName is null or "" or "." or ".." || Path.GetFileName(fileName) != fileName)
            throw new ArgumentException($"'{fileName}' is no file name.", nameof(fileName));
        return Path.Combine(Folder, fileName);
    }

    private string Folder => folder ?? throw new IOException($"'{masterId}' cannot name a folder in the user folder.");

    // SavedGame::getSaveInfo after the header is read.
    private SaveEntry Describe(string file, OxceSaveHeader header, DateTime written)
    {
        var strings = language();
        var time = header.Time;

        // The slots' names end with the plain ones.
        string? automatic = file switch
        {
            OxceSaveFiles.Quick => Tr("STR_QUICK_SAVE_SLOT"),
            OxceSaveFiles.GeoscapeAutosave => Tr("STR_AUTO_SAVE_GEOSCAPE_SLOT"),
            _ when file.Contains(OxceSaveFiles.GeoscapeAutosave, StringComparison.Ordinal) =>
                strings.GetString("STR_AUTO_SAVE_GEOSCAPE_SLOT_WITH_NUMBER").Arg(Day()).Text,
            OxceSaveFiles.BattleAutosave => Tr("STR_AUTO_SAVE_BATTLESCAPE_SLOT"),
            _ when file.Contains(OxceSaveFiles.BattleAutosave, StringComparison.Ordinal) =>
                strings.GetString("STR_AUTO_SAVE_BATTLESCAPE_SLOT_WITH_NUMBER").Arg(header.Turn ?? 0).Text,
            _ => null,
        };

        string details;
        if (header.Turn is { } turn)
        {
            details = $"{Tr("STR_BATTLESCAPE")}: {Tr(header.Mission!)}, {strings.GetString("STR_TURN").Arg(turn).Text}";
        }
        else
        {
            // The reference reads past its table of months.
            if (time.Month is < 1 or > 12) throw new InvalidDataException($"The save's month is {time.Month}.");
            details = string.Create(CultureInfo.InvariantCulture,
                $"{Tr("STR_GEOSCAPE")}: {Day()} {Tr(Months[time.Month - 1])} {time.Year}, {time.Hour}:{time.Minute:00}");
        }

        if (header.Ironman) details += $" ({Tr("STR_IRONMAN")})";

        var utc = new DateTimeOffset(written, TimeSpan.Zero);
        var local = TimeZoneInfo.ConvertTime(utc, _clock.LocalTimeZone);
        return new SaveEntry(file, automatic ?? header.Name ?? Path.GetFileNameWithoutExtension(file), automatic is not null, utc.ToUnixTimeSeconds(),
            local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), local.ToString("HH:mm", CultureInfo.InvariantCulture), details,
            [.. header.Mods.Select(OxceSaveHeader.ModId)]);

        string Tr(string id) => strings.GetString(id).Text;

        // GameTime::getDayString.
        string Day() => strings.GetString(time.Day switch
        {
            1 or 21 or 31 => "STR_DATE_FIRST",
            2 or 22 => "STR_DATE_SECOND",
            3 or 23 => "STR_DATE_THIRD",
            _ => "STR_DATE_FOURTH",
        }).Arg(time.Day).Text;
    }

    private static bool IsFileError(Exception error) => error is IOException or UnauthorizedAccessException;
}

/// <summary>The file of a developer command's campaign, which its saves replace.</summary>
internal sealed record SaveSlot(SaveCatalogue Saves, string FileName)
{
    /// <summary>A file a developer command names, in any folder.</summary>
    /// <exception cref="InvalidDataException">The path names a folder.</exception>
    public static SaveSlot At(string path, GameContent content, GameLog log)
    {
        var full = Path.GetFullPath(path);
        if (Path.GetFileName(full).Length == 0 || Directory.Exists(full)) throw new InvalidDataException($"'{path}' is a folder, not a save file.");
        return new SaveSlot(new SaveCatalogue(Path.GetDirectoryName(full), content.MasterId, log, () => content.Assets.Language), Path.GetFileName(full));
    }
}
