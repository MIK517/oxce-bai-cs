using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Oxce.Core.Options;
using Oxce.Formats.Yaml;
using Oxce.Mods.Bootstrap;
using Oxce.Mods.Discovery;

/// <summary>
/// The game's start up to its first screen (<c>Options::init</c>, <c>Options.cpp:883-933</c>): the folders, the options with the command line's values, and the log.
/// </summary>
internal sealed class GameStart
{
    private string? _master;

    private GameStart(GameArguments arguments, UserFolderChoice userFolder, string? dataFolder, SessionUserOptionsStore options, GameLog log)
    {
        Arguments = arguments;
        UserFolder = userFolder;
        DataFolder = dataFolder;
        Options = options;
        Log = log;
        _master = arguments.MasterId;
    }

    public GameArguments Arguments { get; }

    public UserFolderChoice UserFolder { get; }

    /// <summary>The folder with <c>standard</c> and <c>common</c>; null when there is none, which <see cref="RefreshMods"/> refuses.</summary>
    public string? DataFolder { get; }

    public SessionUserOptionsStore Options { get; }

    public GameLog Log { get; }

    /// <summary>The start, or null with the exit code when the game does not start: after the help, or with a folder or an options file it cannot use.</summary>
    /// <param name="arguments">The command line without the program's name.</param>
    /// <param name="log">The log, not open yet.</param>
    /// <param name="output">The console.</param>
    /// <param name="error">The console's error stream.</param>
    /// <param name="exitCode">0 after the help and for an unknown parameter, as in the reference.</param>
    /// <param name="applicationFolder">The data folder without <c>-data</c>; the application's own by default.</param>
    /// <param name="userFolderArgument">The port's own <c>--user-folder=</c>, which <c>-user</c> replaces.</param>
    public static GameStart? Begin(IReadOnlyList<string> arguments, GameLog log, TextWriter output, TextWriter error, out int exitCode,
        string? applicationFolder = null, string? userFolderArgument = null)
    {
        exitCode = 0;
        if (GameCommandLine.ShowHelp(arguments, output, error)) return null;
        var parsed = GameCommandLine.Parse(arguments, log);
        exitCode = 2;
        if (parsed.ConfigFolder.Length != 0)
        {
            error.WriteLine("-cfg is not supported: options.cfg is in the user folder, which -user names (ADR 0046).");
            return null;
        }

        string? dataFolder;
        try
        {
            dataFolder = FindDataFolder(parsed.DataFolder, applicationFolder ?? AppContext.BaseDirectory);
        }
        catch (Exception failure) when (failure is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error.WriteLine($"-data '{parsed.DataFolder}' is no folder: {failure.Message}");
            return null;
        }

        if (AppUserFolder.Resolve(parsed.UserFolder.Length != 0 ? parsed.UserFolder : userFolderArgument) is not { } userFolder) return null;
        // setFolders: the player finds the folder also when the start fails for want of the game's data.
        InstalledMods.CreateModsFolder(userFolder.Folder, log.Diagnostics);
        SessionUserOptionsStore options;
        try
        {
            options = LoadOptions(parsed, userFolder, dataFolder, log);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"'{userFolder.OptionsFilePath}' cannot be read: {failure.Message}");
            return null;
        }

        OpenLog(log, userFolder, dataFolder, options.Load());
        exitCode = 0;
        return new GameStart(parsed, userFolder, dataFolder, options, log);
    }

    /// <summary>ADR 0054: <c>-data</c>, else the application's folder when it has <c>standard</c> and <c>common</c>, else none.</summary>
    internal static string? FindDataFolder(string argument, string applicationFolder) =>
        argument.Length != 0 ? Path.GetFullPath(argument)
        : Directory.Exists(Path.Combine(applicationFolder, "standard")) && Directory.Exists(Path.Combine(applicationFolder, "common"))
            ? Path.GetFullPath(applicationFolder)
            : null;

    /// <summary>The log in the user folder with the lines of <c>Options::init</c>; the developer commands open theirs here too.</summary>
    public static void OpenLog(GameLog log, UserFolderChoice userFolder, string? dataFolder, UserOptions options)
    {
        log.Open(Path.Combine(userFolder.Folder, GameLog.FileName), GameLog.MinimumLevel(options.GetBool("verboseLogging")));
        log.Write(LogLevel.Information, $"Version: {GameVersion.Display}");
        log.Write(LogLevel.Information, $"Platform: {RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}");
        log.Write(LogLevel.Information, $"Data folder is: {dataFolder ?? "(none)"}");
        log.Write(LogLevel.Information, $"User folder is: {userFolder.Folder}");
        log.Write(LogLevel.Information, "Options loaded successfully.");
    }

    /// <summary>
    /// <c>refreshMods</c> over the start's folders and options, which it saves with the command line's values. <c>-master</c> counts until the first refresh that succeeds;
    /// a restart follows the saved list (<c>Options::reload</c>).
    /// </summary>
    /// <param name="workingFolder">The last place for the game's own files; null for the process's working directory.</param>
    /// <param name="cancellationToken">Stops the scan.</param>
    /// <exception cref="InvalidDataException">The start fails with this message.</exception>
    public InstalledMods RefreshMods(string? workingFolder = null, CancellationToken cancellationToken = default)
    {
        if (DataFolder is null)
        {
            const string message = "No X-COM installations found";
            Log.Write(LogLevel.Error, message);
            throw new InvalidDataException(message);
        }

        Log.Write(LogLevel.Information, $"Scanning standard mods in '{DataFolder}'...");
        Log.Write(LogLevel.Information, $"Scanning user mods in '{UserFolder.Folder}'...");
        var mods = InstalledMods.Refresh(DataFolder, UserFolder.Folder, Options, _master, Log.Diagnostics, workingFolder, cancellationToken);
        _master = null;
        return mods;
    }

    // updateOptions: a first start saves the defaults before the command line's values are in them.
    private static SessionUserOptionsStore LoadOptions(GameArguments arguments, UserFolderChoice userFolder, string? dataFolder, GameLog log)
    {
        var file = new FileUserOptionsStore(userFolder.OptionsFilePath);
        if (!File.Exists(userFolder.OptionsFilePath))
        {
            try
            {
                if (dataFolder is null)
                {
                    file.Save(UserOptions.Defaults);
                }
                else
                {
                    var mods = GameFolders.DefaultMods(dataFolder, userFolder.Folder, Environment.CurrentDirectory);
                    file.Save(UserOptions.Defaults, mods.Select(static mod => new UserModEntry(mod.Id, mod.Enabled)).ToArray());
                }
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                log.Write(LogLevel.Warning, $"Failed to save {userFolder.OptionsFilePath}: {failure.Message}");
            }
        }

        var saved = file.Read();
        if (saved.Problem is { } problem) log.Write(LogLevel.Warning, problem);
        return new SessionUserOptionsStore(file, UserOptionArguments.Apply(saved.Options, arguments.Options), saved.Mods);
    }
}
