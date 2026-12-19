using Microsoft.Extensions.Logging;
using Oxce.Core.Options;

/// <summary>What the game's command line asks for (<c>Options::loadArgs</c>); an argument given twice counts at its last place.</summary>
internal sealed record GameArguments
{
    /// <summary><c>-data</c>; empty when it was not given.</summary>
    public string DataFolder { get; init; } = "";

    /// <summary><c>-user</c>; empty when it was not given.</summary>
    public string UserFolder { get; init; } = "";

    /// <summary><c>-cfg</c> or <c>-config</c>, which the start refuses.</summary>
    public string ConfigFolder { get; init; } = "";

    /// <summary><c>-master</c>: the only listed master that may be active at the first start.</summary>
    public string MasterId { get; init; } = "";

    /// <summary><c>-continue</c> or <c>-load</c> (<c>getLoadLastSave</c>).</summary>
    public bool LoadLastSave { get; init; }

    /// <summary><c>-load</c>'s file in the master's folder; empty for the last save (<c>getLoadThisSave</c>).</summary>
    public string LoadThisSave { get; init; } = "";

    /// <summary>Every other <c>-KEY VALUE</c> by its key in lower case (<see cref="UserOptionArguments"/>).</summary>
    public IReadOnlyDictionary<string, string> Options { get; init; } = new Dictionary<string, string>();
}

/// <summary>The reference's command line (<c>Options.cpp:711-854</c>); the port's own commands are <c>Program</c>'s.</summary>
internal static class GameCommandLine
{
    /// <summary><c>showHelp</c>: prints the help, the version or an argument that belongs to nothing; true when the game does not start.</summary>
    public static bool ShowHelp(IReadOnlyList<string> arguments, TextWriter output, TextWriter error)
    {
        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            if (!IsOption(argument))
            {
                error.WriteLine($"Unknown parameter '{argument}'");
                return true;
            }

            if (argument == "--") break;
            switch (NameOf(argument))
            {
                case "help" or "?":
                    output.Write(Help);
                    return true;
                case "version":
                    output.WriteLine(GameVersion.Display);
                    return true;
                case "cont" or "continue":
                    break;
                default:
                    // Its value.
                    index++;
                    break;
            }
        }

        return false;
    }

    /// <summary><c>loadArgs</c>: a value is taken whatever it looks like; an option without one is logged and ignored.</summary>
    public static GameArguments Parse(IReadOnlyList<string> arguments, GameLog log)
    {
        var result = new GameArguments();
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            if (!IsOption(argument)) continue;
            if (argument == "--") break;
            var name = NameOf(argument);
            if (name is "cont" or "continue")
            {
                result = result with { LoadLastSave = true };
                continue;
            }

            if (index + 1 >= arguments.Count)
            {
                log.Write(LogLevel.Warning, $"Unknown option: {name}");
                continue;
            }

            var value = arguments[++index];
            log.Write(LogLevel.Debug, $"Command line: {name} -> {value}");
            switch (name)
            {
                case "data":
                    result = result with { DataFolder = value };
                    break;
                case "user":
                    result = result with { UserFolder = value };
                    break;
                case "cfg" or "config":
                    result = result with { ConfigFolder = value };
                    break;
                case "master":
                    result = result with { MasterId = value };
                    break;
                case "load":
                    result = result with { LoadLastSave = true, LoadThisSave = value };
                    break;
                default:
                    options[name] = value;
                    break;
            }
        }

        return result with { Options = options };
    }

    private static bool IsOption(string argument) => argument.Length > 1 && argument[0] is '-' or '/';

    private static string NameOf(string argument) =>
        UserOptionArguments.ToLower(argument[1] == '-' && argument.Length > 2 ? argument[2..] : argument[1..]);

    private static string Help => $"""
        {GameVersion.Display}
        Usage: Oxce.App [OPTION]...

        -data PATH
                use PATH as the Data Folder instead of the application's folder

        -user PATH
                use PATH as the User Folder instead of auto-detecting

        -master MOD
                set MOD to the current master mod (eg. -master xcom2)

        -KEY VALUE
                override option KEY with VALUE (eg. -displayWidth 640)

        -continue
                load last save

        -load FILENAME
                load the specified FILENAME (from the corresponding master mod subfolder)

        -version
                show version number

        -help
        -?
                show command-line help

        """;
}
