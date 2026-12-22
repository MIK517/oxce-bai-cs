using Oxce.Core.Options;
using Oxce.Formats.Yaml;

/// <summary>The app's user folder (ADR 0046): the resolver over the real file system and environment, chosen once at launch.</summary>
internal static class AppUserFolder
{
    /// <summary>Resolves the folder of <c>options.cfg</c> and the saves; <paramref name="forced"/> is the <c>-user</c> or <c>--user-folder=</c> argument, empty for none.</summary>
    public static UserFolderChoice? Resolve(string? forced)
    {
        var platform = OperatingSystem.IsWindows() ? UserFolderPlatform.Windows
            : OperatingSystem.IsMacOS() ? UserFolderPlatform.MacOS
            : UserFolderPlatform.Unix;
        // The reference asks the shell for these folders (SHGetSpecialFolderPathW, getpwuid); the environment comes first, the runtime's answer when it is unset.
        static string? Variable(string name) =>
            Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value
            : name switch
            {
                "LOCALAPPDATA" => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "USERPROFILE" or "HOME" => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                _ => null,
            };
        try
        {
            var environment = UserFolderEnvironment.For(platform, AppContext.BaseDirectory, Variable);
            var choice = UserFolderResolver.Resolve(environment, new PhysicalUserFolderFileSystem(), string.IsNullOrEmpty(forced) ? null : Path.GetFullPath(forced));
            Console.WriteLine($"User folder: {choice.Folder} ({choice.Source})");
            return choice;
        }
        catch (Exception error) when (error is UserFolderUnavailableException or ArgumentException or NotSupportedException or PathTooLongException)
        {
            Console.Error.WriteLine(error.Message);
            return null;
        }
    }
}
