using Microsoft.Extensions.Logging;
using Oxce.Core.Options;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Formats.Yaml;
using Oxce.Mods.Loading;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.App;

/// <summary>The game from its start screen to the main menu over a data folder of the public fixture (Phase 8 branch 2 S4).</summary>
public sealed class GameApplicationTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("oxce-application-").FullName;
    private readonly GameLog _log = new();
    private readonly StringWriter _console = new();
    private GameApplication? _game;
    private uint _now;

    private string Data => Path.Combine(_root, "data");

    private string User => Path.Combine(_root, "user");

    private FileUserOptionsStore Saved => new(Path.Combine(User, "options.cfg"));

    private string[] Log => [.. File.ReadAllLines(Path.Combine(User, "openxcom.log")).Select(static line => line[(line.IndexOf('\t', StringComparison.Ordinal) + 1)..])];

    public void Dispose()
    {
        _game?.Dispose();
        _log.Dispose();
        _console.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void TheGameLoadsBehindTheTerminalAndOpensTheMainMenu()
    {
        Install();
        var app = Open().App;
        Assert.Same(RuntimePresentationContent.Empty, app.Context.Content);
        var start = Assert.IsType<StartState>(app.Compositor.Top);
        Assert.StartsWith("\n" + GameApplication.DosPath(Environment.ProcessPath, OperatingSystem.IsWindows()) + ">openxcom", start.Output.Content, StringComparison.Ordinal);
        var menu = RunToMenu();
        Assert.Equal("STR_OPENXCOM\u0002" + GameVersion.Title, menu.Title.Content);
        Assert.False(menu.UpdateInfo.Visible);
        Assert.Equal("xcom1", _game!.Content!.MasterId);
        Assert.Same(_game.Content.Content.Presentation, app.Context.Content);

        var log = Log;
        string[] order =
        [
            "[INFO]\tLoading data...", "[INFO]\tOXCE-MOD-0037: Active mods:", "[INFO]\tData loaded successfully.", "[INFO]\tLoading language...",
            "[INFO]\tLanguage loaded successfully.", "[INFO]\tOpenXcom started successfully!", "[INFO]\t" + GameApplication.IntroCode,
        ];
        Assert.Equal(order, log.Where(line => order.Contains(line)));

        _game.Quit();
        Assert.True(_game.QuitRequested);
        _game.Close();
        Assert.Equal("en-US", Saved.Load().GetString("language"));
    }

    [Fact]
    public void AModsOptionsCountAndWhatThePlayerDidToTheWindowMeanwhileStays()
    {
        Install("recommendedUserOptions:\n  FPS: 30\nfixedUserOptions:\n  strafe: true\n");
        var game = Open("-playIntro", "false", "-allowResize", "true", "-geoscapeScale", "1");
        game.App.HandleInput(GameInputEvent.Resize(0, 1, 1280, 800));
        game.App.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, 'g', InputKeyModifiers.Control, false));
        var captured = game.App.Options.GetBool("captureMouse");
        RunToMenu();
        var options = game.App.Options;
        Assert.Equal((1280, 800, 30, true), (options.GetInt("displayWidth"), options.GetInt("displayHeight"), options.GetInt("FPS"), options.GetBool("strafe")));
        Assert.True(captured);
        Assert.True(options.GetBool("captureMouse"));
        Assert.True(options.RecommendedOptionsWereSet);
        Assert.Equal((1280, 800), (game.App.Display.Settings.DisplayWidth, game.App.Display.Settings.DisplayHeight));
        Assert.Equal((480, 300), (game.App.Context.BaseWidth, game.App.Context.BaseHeight));
        Assert.DoesNotContain(Log, static line => line.Contains("menu.intro-unsupported", StringComparison.Ordinal));
        game.Close();
        Assert.Equal((1280, 30, true), (Saved.Load().GetInt("displayWidth"), Saved.Load().GetInt("FPS"), Saved.Load().RecommendedOptionsWereSet));
    }

    [Fact]
    public void WithoutTheGamesDataTheTerminalShowsTheReferencesMessageAndAKeyQuits()
    {
        Directory.CreateDirectory(Path.Combine(Data, "standard"));
        Directory.CreateDirectory(Path.Combine(Data, "common"));
        Open();
        var state = RunToFailure();
        Assert.Contains("ERROR: No X-COM installations found", state.Output.Content, StringComparison.Ordinal);
        Assert.Contains("More details here: " + _log.Path, state.Output.Content, StringComparison.Ordinal);
        Assert.Single(Log, static line => line.StartsWith("[ERROR]", StringComparison.Ordinal) && line.EndsWith("No X-COM installations found", StringComparison.Ordinal));
        _now += 200;
        Cycle(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, 'x', InputKeyModifiers.None, false));
        Assert.True(_game!.QuitRequested);
        _game.Close();
    }

    [Theory]
    [InlineData("Language/Small.bmp", "Font image is missing")]
    [InlineData("GEODATA/BACKPALS.DAT", "BACKPALS.DAT")]
    public void AMissingResourceOfTheMenuIsTheLoadsFailure(string file, string name)
    {
        Install();
        File.Delete(Path.Combine(Data, "standard", "xcom1", file));
        Open();
        var state = RunToFailure();
        Assert.Contains(name, state.Output.Content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Log, line => line.StartsWith("[ERROR]", StringComparison.Ordinal) && line.Contains(name, StringComparison.OrdinalIgnoreCase));
        Assert.Null(_game!.Content);
    }

    [Theory]
    [InlineData("items: 5\n", 1)]
    // An error the loader goes on after is a diagnostic, which is logged besides the message.
    [InlineData("items:\n  - override: STR_NONE\n", 2)]
    public void ABrokenRulesetIsNamedOnTheTerminalAndInTheLog(string rules, int errors)
    {
        Install(rules);
        Open();
        var state = RunToFailure();
        Assert.Contains("extra.rul at line", state.Output.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("did not reach", state.Output.Content, StringComparison.Ordinal);
        Assert.Equal(errors, Log.Count(static line => line.StartsWith("[ERROR]", StringComparison.Ordinal) && line.Contains("extra.rul", StringComparison.Ordinal)));
        Assert.DoesNotContain("[INFO]\tData loaded successfully.", Log);
    }

    [Fact]
    public void OptionsThePortCannotTakeStopTheStart()
    {
        Install();
        Assert.Contains("keyboardMode", Assert.Throws<NotSupportedException>(() => Open("-keyboardMode", "2")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARestartDropsTheContentAndLoadsTheSavedList()
    {
        Install();
        var game = Open("-allowResize", "true");
        RunToMenu();
        var first = game.Content;
        game.App.HandleInput(GameInputEvent.Resize(0, 1, 960, 600));
        game.Restart();
        Assert.Null(game.Content);
        Assert.Same(RuntimePresentationContent.Empty, game.App.Context.Content);
        Assert.StartsWith("\nRestarting...", Assert.IsType<StartState>(Assert.Single(game.App.Compositor.States)).Output.Content, StringComparison.Ordinal);
        Assert.Equal(960, Saved.Load().GetInt("displayWidth"));
        RunToMenu();
        Assert.NotSame(first, game.Content);
        Assert.Equal(960, game.App.Options.GetInt("displayWidth"));
        // The master is the same, so the intro is not played again.
        Assert.Single(Log, static line => line.Contains("menu.intro-unsupported", StringComparison.Ordinal));
    }

    [Fact]
    public void ClosingTheWindowDuringTheLoadStopsItAndSavesTheOptions()
    {
        Install();
        var game = Open("-strafe", "true", "-allowResize", "true");
        game.App.HandleInput(GameInputEvent.Resize(0, 1, 960, 600));
        game.Close();
        Assert.Null(game.Content);
        Assert.Equal((960, true), (Saved.Load().GetInt("displayWidth"), Saved.Load().GetBool("strafe")));
        Assert.DoesNotContain(Log, static line => line.StartsWith("[ERROR]", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("-load my.sav", null, "Loading saved game passed as parameter")]
    [InlineData("-continue", null, null)]
    [InlineData("-continue", "a.txt", null)]
    [InlineData("-continue", "a.sav", "Loading last saved game")]
    [InlineData("-continue", "_auto_.ASAV", "Loading last saved game")]
    [InlineData("-strafe true", "a.sav", null)]
    public void TheCommandLinesSaveIsAskedForOnce(string arguments, string? file, string? line)
    {
        Install();
        if (file is not null)
        {
            Directory.CreateDirectory(Path.Combine(User, "xcom1"));
            File.WriteAllText(Path.Combine(User, "xcom1", file), "");
        }
        Open(arguments.Split(' '));
        RunToMenu(covered: line is not null);
        Assert.Equal(line is null ? 1 : 2, _game!.App.Compositor.States.Count);
        Assert.Equal(line is null ? 0 : 1, Log.Count(text => text.StartsWith("[INFO]\tLoading ", StringComparison.Ordinal) && text.Contains("save", StringComparison.Ordinal)));
        if (line is not null) Assert.Contains("[INFO]\t" + line, Log);
        Assert.False(_game.TakeLoadRequest());
    }

    [Theory]
    [InlineData("8.6.0", "version: 8.6.0", null)]
    [InlineData("8.6.0", "other: 1", null)]
    [InlineData("8.5.9", "version: 9", "ERROR: The content of the 'standard' folder is too old!")]
    [InlineData("8.6", "version: 8.5.9.9", "ERROR: The content of the 'common' folder is too old!")]
    [InlineData("8.5", "version: 1", "ERROR: The content of the 'common' folder is too old!")]
    [InlineData("8.5", null, "ERROR: The content of the 'common' folder is too old!!")]
    [InlineData("8.6", "version: [", "ERROR: The content of the 'common' folder is too old!!")]
    public void AnOldOrBrokenDataFolderIsNamedInTheMenuAndLogged(string standard, string? common, string? problem)
    {
        Install(version: standard, common: common);
        Open();
        var menu = RunToMenu();
        Assert.Equal((problem is not null, problem ?? "STR_LATEST_VERSION_INFO"), (menu.UpdateInfo.Visible, menu.UpdateInfo.Content));
        if (problem is null) Assert.DoesNotContain(Log, static line => line.Contains("too old", StringComparison.Ordinal));
        else Assert.Contains("[ERROR]\t" + problem, Log);
        // An old standard folder is logged also when common's message replaces it.
        if (standard == "8.5") Assert.Contains("[ERROR]\tERROR: The content of the 'standard' folder is too old!", Log);
    }

    [Theory]
    [InlineData(null, "8.5", true)]
    [InlineData(null, "8.6.0", false)]
    [InlineData("8.6.0", "8.5", false)]
    [InlineData("8.5", "8.6.0", true)]
    public void TheStandardFolderIsCheckedByXcom1ElseByXcom2(string? ufo, string tftd, bool old)
    {
        if (ufo is not null) Install(version: ufo);
        Install(version: tftd, master: "xcom2", game: "TFTD");
        Open("-master", "xcom2");
        var menu = RunToMenu();
        Assert.Equal("xcom2", _game!.Content!.MasterId);
        Assert.Equal((old, old ? "ERROR: The content of the 'standard' folder is too old!" : "STR_LATEST_VERSION_INFO"), (menu.UpdateInfo.Visible, menu.UpdateInfo.Content));
    }

    [Theory]
    [InlineData("0", "0", 0, false)]
    [InlineData("1", "7", 1, false)]
    [InlineData("2", "8", 2, true)]
    public void TheTerminalTakesItsTextModeAndMusicFromTheOptions(string textMode, string music, int expectedMode, bool midi)
    {
        Install();
        // MUSIC_GM is 7 and MUSIC_MIDI 8 (Options.h).
        var game = Open("-oxceStartUpTextMode", textMode, "-preferredMusic", music);
        var expected = new StartScreenText(GameApplication.DosPath(Environment.ProcessPath, OperatingSystem.IsWindows()), GameVersion.Title,
            _log.Path!, Restart: false, expectedMode, Mute: false, midi);
        Assert.Equal(expected, Assert.IsType<StartState>(game.App.Compositor.Top).StartText);
        RunToMenu();
        game.Restart();
        Assert.Equal(expected with { Restart = true }, Assert.IsType<StartState>(game.App.Compositor.Top).StartText);
    }

    [Theory]
    [InlineData("8.6.0", "8.6.0.0", false)]
    [InlineData("8.5.9.9", "8.6.0.0", true)]
    [InlineData("10", "8.6.0.0", false)]
    [InlineData("8.6x", "8.6.0.0", false)]
    [InlineData("", "8.6.0.0", true)]
    public void AVersionIsComparedByItsFourNumbers(string version, string required, bool lower) =>
        Assert.Equal(lower, ModEngineIdentity.IsLower(version, required));

    [Theory]
    [InlineData(@"D:\Games\OpenXcom Extended\bin\game.exe", true, @"D:\GAMES\OPENXC~1\BIN")]
    [InlineData(@"C:\Exactly8\a.b\game.exe", true, @"C:\EXACTLY8\A.B")]
    [InlineData(@"C:\one\two\..\three\game.exe", true, @"C:\ONE\THREE")]
    [InlineData(@"C:\game.exe", true, @"C:\")]
    [InlineData(null, true, @"C:\GAMES\OPENXCOM")]
    [InlineData("/usr/bin/game", false, @"C:\GAMES\OPENXCOM")]
    public void TheTerminalsPromptIsTheFolderAsDosNamesIt(string? executable, bool windows, string expected) =>
        Assert.Equal(expected, GameApplication.DosPath(executable, windows));

    private GameApplication Open(params string[] arguments)
    {
        var start = GameStart.Begin(["-user", User, "-data", Data, .. arguments], _log, _console, _console, out _)!;
        _game = new GameApplication(start, () => _now, _root);
        _game.App.WindowSized(640, 400);
        _game.Open();
        Cycle();
        return _game;
    }

    private MainMenuState RunToMenu(bool covered = false)
    {
        RunUntil(top => top is MainMenuState || covered && top is ErrorMessageState);
        Cycle();
        return _game!.App.Compositor.States.OfType<MainMenuState>().Single();
    }

    private StartState RunToFailure()
    {
        RunUntil(static top => top is StartState { Failed: true });
        return (StartState)_game!.App.Compositor.Top!;
    }

    private void RunUntil(Func<ScreenState?, bool> reached)
    {
        // The worker runs beside the loop, as in the game.
        Assert.True(SpinWait.SpinUntil(() =>
        {
            _now += 20;
            Cycle();
            return reached(_game!.App.Compositor.Top) || _game.App.Compositor.Top is StartState { Failed: true };
        }, TimeSpan.FromSeconds(60)));
        Assert.True(reached(_game!.App.Compositor.Top), (_game.App.Compositor.Top as StartState)?.Output.Content);
    }

    private void Cycle(params GameInputEvent[] events)
    {
        var app = _game!.App;
        app.BeginCycle(null);
        foreach (var input in events) app.HandleInput(input);
        app.FlushInput();
        app.Think();
    }

    private void Install(string rules = "", string version = "8.6.0", string? common = "version: 8.6.0", string master = "xcom1", string game = "UFO")
    {
        var source = TestFixtures.PublicModsPath(Path.Combine("screen-harness", "fixture"));
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(Data, "standard", master, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        Write($"standard/{master}/metadata.yml", $"id: {master}\nname: Fixture\nisMaster: true\nversion: {version}\nreservedSpace: 1000\n");
        Write($"standard/{master}/Ruleset/extra.rul", "marker: true\n" + rules);
        for (var index = 0; index < 9; index++) Write($"{game}/file{index}", "data");
        // GameFolders takes a common folder of at least six files.
        for (var index = 0; index < 6; index++) Write($"common/file{index}", "data");
        if (common is not null) Write("common/dont-touch.me", common);
    }

    private void Write(string path, string text)
    {
        var full = Path.Combine(Data, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }
}
