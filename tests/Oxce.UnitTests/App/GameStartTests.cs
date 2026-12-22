using Microsoft.Extensions.Logging;
using Oxce.Core.Options;
using Oxce.Formats.Yaml;
using Xunit;

namespace Oxce.UnitTests.App;

/// <summary>The command line and the start before the first screen (<c>Options::init</c>, <c>showHelp</c>, <c>loadArgs</c>, <c>updateOptions</c>; Phase 8 branch 2 S2).</summary>
public sealed class GameStartTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("oxce-start-").FullName;
    private readonly GameLog _log = new();
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();

    private string Data => Path.Combine(_root, "data");

    private string User => Path.Combine(_root, "user");

    private string OptionsPath => Path.Combine(User, "options.cfg");

    private string LogText => File.ReadAllText(Path.Combine(User, "openxcom.log"));

    public void Dispose()
    {
        _log.Dispose();
        _output.Dispose();
        _error.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void TheArgumentsAreReadAsTheReferenceReadsThem()
    {
        var parsed = GameCommandLine.Parse(
            ["stray", "-DATA", "d1", "--data", "d2", "/user", "u", "-config", "c", "-master", "xcom2", "-displayWidth", "640", "-strafe", "-continue", "-", "--", "-load", "late"], _log);
        Assert.Equal(("d2", "u", "c", "xcom2"), (parsed.DataFolder, parsed.UserFolder, parsed.ConfigFolder, parsed.MasterId));
        // A value is taken whatever it looks like: -continue is strafe's here, and nothing after -- counts.
        Assert.False(parsed.LoadLastSave);
        Assert.Equal([new("displaywidth", "640"), new("strafe", "-continue")], parsed.Options.OrderBy(static pair => pair.Key, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("-cont", true, "")]
    [InlineData("--CONTINUE", true, "")]
    [InlineData("-load my.sav", true, "my.sav")]
    [InlineData("-load my.sav -continue", true, "my.sav")]
    // Without a value -load is an unknown option.
    [InlineData("-load", false, "")]
    public void ASaveToLoadIsKeptForTheMainMenu(string arguments, bool load, string save)
    {
        var parsed = GameCommandLine.Parse(arguments.Split(' '), _log);
        Assert.Equal((load, save), (parsed.LoadLastSave, parsed.LoadThisSave));
    }

    [Theory]
    [InlineData("-help", "Usage:", "")]
    [InlineData("/?", "Usage:", "")]
    [InlineData("-displayWidth 640 --Help", "Usage:", "")]
    [InlineData("-version", "OpenXcom Extended 8.6.1.0", "")]
    [InlineData("-continue stray", "", "Unknown parameter 'stray'")]
    [InlineData("-", "", "Unknown parameter '-'")]
    // -help is displayWidth's value, then nothing is left to show.
    [InlineData("-displayWidth -help", null, "")]
    [InlineData("-- stray", null, "")]
    public void TheHelpTheVersionAndAnUnknownParameterEndTheStart(string arguments, string? output, string error)
    {
        Assert.Equal(output is not null, GameCommandLine.ShowHelp(arguments.Split(' '), _output, _error));
        Assert.Contains(output ?? "", _output.ToString(), StringComparison.Ordinal);
        Assert.Equal(error, _error.ToString().Trim());
        if (output is null) Assert.Empty(_output.ToString());
    }

    [Fact]
    public void AStartThatEndsWithTheHelpTouchesNoFolder()
    {
        Assert.Null(Begin(out var exitCode, "-help"));
        Assert.Equal(0, exitCode);
        Assert.False(Directory.Exists(User));
    }

    [Fact]
    public void ASeparateConfigFolderIsRefused()
    {
        Assert.Null(Begin(out var exitCode, "-cfg", "elsewhere"));
        Assert.Equal(2, exitCode);
        Assert.Contains("-cfg is not supported", _error.ToString(), StringComparison.Ordinal);
        Assert.False(Directory.Exists(User));
    }

    [Fact]
    public void AFirstStartSavesTheDefaultsAndTheRefreshTheCommandLinesValues()
    {
        Install();
        var start = Begin(out _, "-displayWidth", "800", "-master", "xcom2")!;
        // updateOptions saves before it applies the command line.
        Assert.Equal(UserOptions.Defaults.GetInt("displayWidth"), Saved.Load().GetInt("displayWidth"));
        Assert.Equal([new("xcom1", true), new("xcom2", false)], Saved.LoadMods());
        Assert.Equal(800, start.Options.Load().GetInt("displayWidth"));

        Assert.Equal(["xcom2"], start.RefreshMods(_root, TestContext.Current.CancellationToken).ActiveMods);
        Assert.Equal(800, Saved.Load().GetInt("displayWidth"));
        Assert.Equal([new("xcom1", false), new("xcom2", true)], Saved.LoadMods());

        // After a restart the list the player saved counts, not -master, and the command line's value does not come back.
        start.Options.Save(start.Options.Load().With("displayWidth", "640"), [new("xcom1", true), new("xcom2", false)]);
        Assert.Equal(["xcom1"], start.RefreshMods(_root, TestContext.Current.CancellationToken).ActiveMods);
        Assert.Equal(640, Saved.Load().GetInt("displayWidth"));
    }

    [Fact]
    public void ASavedFileIsReadUnderTheCommandLineAndLeftUntilTheRefresh()
    {
        Install();
        Saved.Save(UserOptions.Defaults.With("displayWidth", "1024").With("strafe", "true"), [new("xcom2", true), new("xcom1", false)]);
        var start = Begin(out _, "-STRAFE", "false")!;
        Assert.True(Saved.Load().GetBool("strafe"));
        Assert.Equal((false, 1024), (start.Options.Load().GetBool("strafe"), start.Options.Load().GetInt("displayWidth")));
        Assert.Equal(["xcom2"], start.RefreshMods(_root, TestContext.Current.CancellationToken).ActiveMods);
    }

    [Fact]
    public void TheLogNamesTheVersionThePlatformAndTheFolders()
    {
        Install();
        Directory.CreateDirectory(User);
        File.WriteAllText(Path.Combine(User, "openxcom.log"), "the last game's");
        var start = Begin(out _, "-verboseLogging", "true", "-bogus")!;
        // verboseLogging from the command line counts, in a debug build too, whose own level has no verbose lines.
        _log.Write(LogLevel.Trace, "verbose");
        start.RefreshMods(_root, TestContext.Current.CancellationToken);
        string[] expected =
        [
            "[DEBUG]\tCommand line: user", "[DEBUG]\tCommand line: data", "[DEBUG]\tCommand line: verboselogging", "[WARN]\tUnknown option: bogus",
            "[INFO]\tVersion: OXCE .NET", "[INFO]\tPlatform: ", "[INFO]\tData folder is: " + Data, "[INFO]\tUser folder is: " + User, "[INFO]\tOptions loaded successfully.",
            "[VERB]\tverbose", $"[INFO]\tScanning standard mods in '{Data}'...", $"[INFO]\tScanning user mods in '{User}'...",
        ];
        var lines = LogText.TrimEnd('\n').Split('\n');
        Assert.Equal(expected.Length, lines.Length);
        Assert.All(expected.Zip(lines), static pair => Assert.StartsWith(pair.First, pair.Second[(pair.Second.IndexOf('\t', StringComparison.Ordinal) + 1)..], StringComparison.Ordinal));
        Assert.Equal(Path.Combine(User, "openxcom.log"), start.Log.Path);
    }

    [Fact]
    public void AUserFolderThatCannotBeUsedIsRefused()
    {
        File.WriteAllText(User, "a file in the folder's place");
        Assert.Null(Begin(out var exitCode));
        Assert.Equal(2, exitCode);
    }

    [Fact]
    public void ADataFolderThatIsNoPathIsRefusedBeforeTheUserFolderIsTouched()
    {
        Assert.Null(GameStart.Begin(["-user", User, "-data", "a\0b"], _log, _output, _error, out var exitCode));
        Assert.Equal(2, exitCode);
        Assert.Contains("is no folder", _error.ToString(), StringComparison.Ordinal);
        Assert.False(Directory.Exists(User));
    }

    [Fact]
    public void AnOptionsFileWithAnUnreadableValueIsLogged()
    {
        Directory.CreateDirectory(User);
        File.WriteAllText(OptionsPath, "options:\n  displayWidth: wide\n");
        Assert.NotNull(Begin(out _));
        Assert.Contains("[WARN]\t" + OptionsPath + ": the value of 'displayWidth' cannot be read", LogText, StringComparison.Ordinal);
    }

    [Fact]
    public void OptionsThatCannotBeSavedAreKeptInTheGame()
    {
        Install();
        Directory.CreateDirectory(OptionsPath);
        var start = Begin(out _, "-displayWidth", "800")!;
        Assert.Contains("[WARN]\tFailed to save " + OptionsPath, LogText, StringComparison.Ordinal);
        Assert.Equal(["xcom1"], start.RefreshMods(_root, TestContext.Current.CancellationToken).ActiveMods);
        Assert.Equal([new("xcom1", true), new("xcom2", false)], start.Options.LoadMods());
        Assert.Equal(800, start.Options.Load().GetInt("displayWidth"));
    }

    [Fact]
    public void AnOptionsFileThatCannotBeOpenedStopsTheStart()
    {
        Directory.CreateDirectory(User);
        using (new FileStream(OptionsPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Null(Begin(out var exitCode));
            Assert.Equal(2, exitCode);
        }

        Assert.Contains("cannot be read", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutDataOnlyAnApplicationFolderWithStandardAndCommonIsTheDataFolder()
    {
        Assert.Null(GameStart.FindDataFolder("", _root));
        Directory.CreateDirectory(Path.Combine(_root, "standard"));
        Assert.Null(GameStart.FindDataFolder("", _root));
        Directory.CreateDirectory(Path.Combine(_root, "common"));
        Assert.Equal(_root, GameStart.FindDataFolder("", _root));
        Assert.Equal(Path.GetFullPath("elsewhere"), GameStart.FindDataFolder("elsewhere", _root));
    }

    [Fact]
    public void WithoutADataFolderTheRefreshFailsWithTheReferencesMessage()
    {
        var start = GameStart.Begin(["-user", User], _log, _output, _error, out _, applicationFolder: _root)!;
        Assert.Null(start.DataFolder);
        // The folders and the options of a first start are there all the same, without a mod list.
        Assert.True(Directory.Exists(Path.Combine(User, "mods")));
        Assert.True(File.Exists(OptionsPath));
        Assert.Null(Saved.LoadMods());
        Assert.Equal("No X-COM installations found", Assert.Throws<InvalidDataException>(() => start.RefreshMods(_root, TestContext.Current.CancellationToken)).Message);
        Assert.Contains("[ERROR]\tNo X-COM installations found", LogText, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePortsOwnUserFolderCountsWithoutTheReferences()
    {
        var other = Path.Combine(_root, "other");
        Assert.Equal(other, GameStart.Begin(["-user", ""], _log, _output, _error, out _, _root, other)!.UserFolder.Folder);
        Assert.Equal(User, GameStart.Begin(["-user", User], _log, _output, _error, out _, _root, other)!.UserFolder.Folder);
    }

    private FileUserOptionsStore Saved => new(OptionsPath);

    private GameStart? Begin(out int exitCode, params string[] arguments) =>
        GameStart.Begin(["-user", User, "-data", Data, .. arguments], _log, _output, _error, out exitCode);

    private void Install()
    {
        foreach (var (master, game) in new[] { ("xcom1", "UFO"), ("xcom2", "TFTD") })
        {
            Write($"standard/{master}/metadata.yml", $"id: {master}\nisMaster: true\nversion: 1.0\nloadResources: [{game}]\n");
            Write($"standard/{master}/content.rul", "marker: true\n");
            for (var index = 0; index < 9; index++) Write($"{game}/file{index}", "data");
        }
    }

    private void Write(string path, string text)
    {
        var full = Path.Combine(Data, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }
}
