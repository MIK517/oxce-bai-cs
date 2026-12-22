namespace Oxce.Core.Options;

/// <summary>The file system questions the user folder's resolution asks, so that a test can answer them without touching a real folder (ADR 0046).</summary>
public interface IUserFolderFileSystem
{
    /// <summary>Whether a file exists at <paramref name="path"/>.</summary>
    bool FileExists(string path);

    /// <summary>Whether a folder exists at <paramref name="path"/> (<c>CrossPlatform::folderExists</c>).</summary>
    bool FolderExists(string path);

    /// <summary>Whether the existing file at <paramref name="path"/> can be opened for reading and writing.</summary>
    bool CanReadWriteFile(string path);

    /// <summary>
    /// Makes sure the folder exists (creating it and its parents, as <c>CrossPlatform::createFolder</c> does) and that a file can be written in it;
    /// false when it cannot be created or written (no permission, a file in the way). Reading is implied by writing a file the probe also reads back.
    /// </summary>
    bool TryEnsureWritableFolder(string path);
}

/// <summary>The operating system family the user folder's candidates follow.</summary>
public enum UserFolderPlatform
{
    /// <summary>Windows: <c>%LOCALAPPDATA%</c>.</summary>
    Windows,

    /// <summary>macOS: <c>~/Library/Application Support</c>.</summary>
    MacOS,

    /// <summary>Linux and the other Unix families: <c>$XDG_DATA_HOME</c>, else <c>~/.local/share</c>.</summary>
    Unix,
}

/// <summary>
/// The places the candidates are built from: the application's folder, the platform's per-user data folder and the home folder.
/// A base the system does not report is null and gives no candidate.
/// </summary>
public sealed record UserFolderEnvironment(string? ApplicationFolder, string? LocalDataFolder, string? HomeFolder)
{
    /// <summary>
    /// Reads the bases the way <c>CrossPlatform::findUserFolders</c> does on each family (the environment's <c>XDG_DATA_HOME</c> and home, the
    /// platform's own folders): <paramref name="getVariable"/> answers an environment variable (null when unset or empty).
    /// </summary>
    public static UserFolderEnvironment For(UserFolderPlatform platform, string? applicationFolder, Func<string, string?> getVariable)
    {
        ArgumentNullException.ThrowIfNull(getVariable);
        string? Variable(string name) => getVariable(name) is { Length: > 0 } value ? value : null;
        string? local;
        string? home;
        switch (platform)
        {
            case UserFolderPlatform.Windows:
                home = Variable("USERPROFILE");
                local = Variable("LOCALAPPDATA");
                break;
            case UserFolderPlatform.MacOS:
                home = Variable("HOME");
                // CrossPlatform.cpp:412-423 tests XDG_DATA_HOME before the Apple branch.
                local = Variable("XDG_DATA_HOME") ?? (home is null ? null : Join(home, "Library/Application Support"));
                break;
            default:
                home = Variable("HOME");
                local = Variable("XDG_DATA_HOME") ?? (home is null ? null : Join(home, ".local/share"));
                break;
        }
        return new UserFolderEnvironment(applicationFolder, local, home);
    }

    // Only the Unix and macOS bases are joined here, with the separator of those families.
    private static string Join(string folder, string child) => folder.TrimEnd('/') + "/" + child;
}

/// <summary>Why a folder was chosen.</summary>
public enum UserFolderSource
{
    /// <summary>A launch argument named it (<c>-user</c> of <c>Options::loadArgs</c>).</summary>
    LaunchArgument,

    /// <summary>The first usable candidate folder that already exists.</summary>
    ExistingFolder,

    /// <summary>No candidate held the file: the first candidate that could be created and written.</summary>
    FirstWritable,
}

/// <summary>The resolved user folder, which holds <c>options.cfg</c> and the saves, and why it was chosen.</summary>
public sealed record UserFolderChoice(string Folder, UserFolderSource Source)
{
    /// <summary>The options file's path in the folder.</summary>
    public string OptionsFilePath => JoinPath(Folder, UserFolderResolver.OptionsFileName);

    /// <summary>Whether a mod's ID, which is its author's text, names a folder in the user folder: nothing outside it and not the folder itself.</summary>
    public static bool IsFolderName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        // Windows drops the dots and spaces at a name's end, so a name of nothing else is the user folder.
        return !name.AsSpan().Trim(". ").IsEmpty && !name.AsSpan().ContainsAny('/', '\\', ':') && !name.Contains('\0', StringComparison.Ordinal);
    }

    /// <summary>
    /// The folder of a master mod's saves: <c>Options::getMasterUserFolder</c>'s <c>userFolder + masterMod + "/"</c> (Options.cpp:1466).
    /// </summary>
    /// <exception cref="InvalidDataException">The ID is no <see cref="IsFolderName">folder name</see>.</exception>
    public string MasterFolder(string masterId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(masterId);
        if (!IsFolderName(masterId)) throw new InvalidDataException($"'{masterId}' cannot name a folder in the user folder.");
        return JoinPath(Folder, masterId);
    }

    /// <summary>
    /// The path of a save the launch names: a bare file name (not <c>.</c> or <c>..</c>, no directory part) is a save in the master mod's folder;
    /// any other path is used as given.
    /// </summary>
    public string SavePath(string masterId, string destination)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        return Path.GetFileName(destination) == destination && destination is not ("." or "..")
            ? JoinPath(MasterFolder(masterId), destination)
            : Path.GetFullPath(destination);
    }

    internal static string JoinPath(string folder, string child) =>
        folder.EndsWith('/') || folder.EndsWith('\\') ? folder + child : folder + Path.DirectorySeparatorChar + child;
}

/// <summary>No candidate folder could be created and written, or the one a launch argument forced could not.</summary>
public sealed class UserFolderUnavailableException(string message) : InvalidOperationException(message);

/// <summary>
/// Where <c>options.cfg</c> and the other dynamic user files live, chosen at launch (maintainer decision, 2026-12-08; ADR 0046). The
/// reference's <c>Options::setFolders</c> and <c>CrossPlatform::findUserFolders</c> (a list of candidates, an existing folder wins, else the
/// first folder that can be created, a <c>-user</c> argument forcing one) adapted to this priority list:
/// <list type="number">
/// <item>the <c>user</c> subfolder of the application folder (portable mode, the reference's <c>./user/</c> next to the binary);</item>
/// <item>the platform's per-user data folder, in an app-specific subfolder (<c>%LOCALAPPDATA%\oxce-bai-cs</c>, <c>$XDG_DATA_HOME/oxce-bai-cs</c>
/// or <c>~/.local/share/oxce-bai-cs</c>, <c>~/Library/Application Support/oxce-bai-cs</c>);</item>
/// <item>an app-specific subfolder of the home folder (<c>~/.oxce-bai-cs</c>, as the reference's old-style <c>~/.openxcom</c>), never the home itself.</item>
/// </list>
/// A candidate counts only when it can be created and written. The first that already exists wins (the reference's "an existing folder wins"; for the
/// application folder's <c>user</c> subfolder, so creating that folder next to the binary switches to portable mode); with none, the first writable one.
/// </summary>
public static class UserFolderResolver
{
    /// <summary>The options file's name.</summary>
    public const string OptionsFileName = "options.cfg";

    /// <summary>The portable folder's name inside the application folder (<c>user/</c> next to the binary, CrossPlatform.cpp:372 and :383-391).</summary>
    public const string PortableSubfolder = "user";

    /// <summary>The app-specific subfolder of the platform's data folder.</summary>
    public const string DataSubfolder = "oxce-bai-cs";

    /// <summary>The app-specific subfolder of the home folder.</summary>
    public const string HomeSubfolder = ".oxce-bai-cs";

    /// <summary>The candidates in priority order, a base that is absent skipped and a repeated folder kept once.</summary>
    public static IReadOnlyList<string> Candidates(UserFolderEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var list = new List<string>();
        void Add(string? folder)
        {
            if (!string.IsNullOrWhiteSpace(folder) && !list.Contains(folder, StringComparer.Ordinal)) list.Add(folder);
        }
        Add(Under(environment.ApplicationFolder, PortableSubfolder));
        Add(Under(environment.LocalDataFolder, DataSubfolder));
        Add(Under(environment.HomeFolder, HomeSubfolder));
        return list;
    }

    /// <summary>Chooses the folder; <paramref name="forced"/> is a launch argument's path, used as given (created when missing) or refused when it cannot be written.</summary>
    public static UserFolderChoice Resolve(UserFolderEnvironment environment, IUserFolderFileSystem fileSystem, string? forced = null)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        if (!string.IsNullOrWhiteSpace(forced))
        {
            return fileSystem.TryEnsureWritableFolder(forced)
                ? new UserFolderChoice(forced, UserFolderSource.LaunchArgument)
                : throw new UserFolderUnavailableException($"The user folder '{forced}' given on the command line cannot be created or written.");
        }
        var candidates = Candidates(environment);
        foreach (var candidate in candidates)
        {
            var file = UserFolderChoice.JoinPath(candidate, OptionsFileName);
            // The reference's test is the folder (Options.cpp:1241-1249). A folder that cannot be written, or an options file that cannot be
            // opened for reading and writing, passes the candidate over.
            if (fileSystem.FolderExists(candidate) && fileSystem.TryEnsureWritableFolder(candidate) && (!fileSystem.FileExists(file) || fileSystem.CanReadWriteFile(file)))
                return new UserFolderChoice(candidate, UserFolderSource.ExistingFolder);
        }
        foreach (var candidate in candidates)
        {
            if (fileSystem.TryEnsureWritableFolder(candidate))
                return new UserFolderChoice(candidate, UserFolderSource.FirstWritable);
        }
        throw new UserFolderUnavailableException(
            "No user folder can be created and written; tried " + (candidates.Count == 0 ? "no candidate" : string.Join(", ", candidates.Select(c => $"'{c}'")))
            + ". Pass --user-folder=<path>.");
    }

    private static string? Under(string? folder, string child) =>
        string.IsNullOrWhiteSpace(folder) ? null : Path.Combine(folder, child);
}
