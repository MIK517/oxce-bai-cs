using Microsoft.Extensions.Logging;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Extensions;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Loading;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestExtension;
using Oxce.TestSupport;
using Oxce.UnitTests.Extensions;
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
    public void ANewCampaignIsOpenedFromTheMenuLeftByEscAndOpenedAgainWithAnotherSeed()
    {
        InstallCampaign();
        var seeds = new Queue<ulong>([7, 8]);
        var game = Open(seeds.Dequeue);
        var menu = RunToMenu();
        Settle();
        Click(menu.NewGame);
        Settle();
        var choice = Assert.IsType<NewGameState>(game.App.Compositor.Top);
        Assert.Equal(CampaignDifficulty.Experienced, choice.Difficulty);
        Click(choice.Difficulties[2]);
        Click(choice.Ok);
        Cycle();
        Assert.Same(game.Session!.Client, Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States)).Client);
        var first = game.Session.Campaign;
        // startingBaseVeteran's soldiers; the name waits for the first save.
        Assert.Equal((CampaignDifficulty.Veteran, "", false, 4), (first.Capture().Difficulty, first.Identity.Name, game.Ironman, first.Capture().Bases[0].Soldiers.Count));
        Assert.NotNull(game.App.HostStep);

        // Esc does nothing while the first base has no site (BuildNewBaseState without Cancel).
        Cycle(Key(27));
        Assert.Single(game.App.Compositor.States);
        Place(game);
        Cycle(Key(27));
        Settle();
        var abandon = Assert.IsType<AbandonGameState>(game.App.Compositor.Top);
        Assert.Equal((2, 20), (game.App.Compositor.States.Count, abandon.Window.X));
        var time = first.QueryOverview().Time;
        Settle();
        Assert.Equal(time, first.QueryOverview().Time);
        Cycle(Key(27));
        Cycle();
        Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States));
        Settle();
        Assert.NotEqual(time, first.QueryOverview().Time);
        Cycle(Key(27));
        Settle();
        var (content, left, host) = (game.Content, game.Session, game.Session.Host);
        Cycle(Key(13));
        Cycle();
        Assert.IsType<MainMenuState>(Assert.Single(game.App.Compositor.States));
        Assert.Null(game.Session);
        AssertClosed(left);
        Assert.Null(game.App.HostStep);
        Assert.Same(content, game.Content);

        Assert.Null(game.StartCampaign(CampaignDifficulty.Veteran));
        Assert.NotSame(host, game.Session!.Host);
        Assert.NotEqual(first.Identity.Id, game.Session.Campaign.Identity.Id);
        Assert.Empty(seeds);
        var last = game.Session;
        game.Close();
        Assert.Null(game.Session);
        AssertClosed(last);
        Assert.Empty(Directory.EnumerateFiles(User, "*.sav", SearchOption.AllDirectories));
    }

    [Fact]
    public void TwoCampaignsOfTheGameHaveDifferentSeeds()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner));
        var session = game.Session!;
        var first = session.Campaign.Capture().RandomState;
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner));
        Assert.NotEqual(first, game.Session!.Campaign.Capture().RandomState);
        AssertClosed(session);
        // After a crash the application is only disposed.
        session = game.Session;
        game.Dispose();
        AssertClosed(session);
    }

    [Fact]
    public void ANewCampaignTakesTheOptionsAsTheyAreWhenItStarts()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        var changed = !game.App.Options.GetBool("canTransferCraftsWhileAirborne");
        game.App.ApplyOptions(game.App.Options.With("canTransferCraftsWhileAirborne", changed ? "true" : "false"));
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner));
        var campaign = game.Session!.Campaign;
        Assert.Equal(CampaignOptions.FromUserOptions(game.App.Options), campaign.Capture().Options);
        Assert.Equal(changed, campaign.UserOptions!.GetBool("canTransferCraftsWhileAirborne"));
    }

    [Fact]
    public void AnIronmanCampaignIsNotLeftFromTheGeoscape()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner));
        Assert.False(game.Ironman);
        // No menu opens one before S8.
        var snapshot = game.Session!.Campaign.Capture();
        game.CloseCampaign();
        var campaign = CampaignState.Restore(snapshot with { Identity = snapshot.Identity with { Ironman = true } }, game.Content!.Content, new SplitMix64RandomSource(1));
        using var extensions = ManagedExtensionHost.LoadFromDirectory(Path.Combine(_root, "none"), new DiagnosticCollector(), cancellationToken: TestContext.Current.CancellationToken);
        var session = GameSession.Open(game.Content, extensions, _log, campaign, save: null);
        typeof(GameApplication).GetProperty(nameof(GameApplication.Session))!.SetValue(game, session);
        session.Show(game.App);
        Assert.True(game.Ironman);
        game.App.Compositor.Push(new AbandonGameState(game.App.Context, game, OptionsOrigin.Geoscape));
        Settle();
        Cycle(Key(13));
        Settle();
        Assert.Contains(AbandonGameState.IronmanCode, Assert.IsType<ErrorMessageState>(game.App.Compositor.Top).Message.Content, StringComparison.Ordinal);
        Assert.Same(session, game.Session);
        game.CloseCampaign();
    }

    [Fact]
    public void TheExtensionsOfTheDataFolderAreLoadedOnceAndAttachedToEachCampaign()
    {
        InstallCampaign();
        ManagedExtensionHostTests.ExtensionInstallation.Install(Path.Combine(Data, "extensions"), "example.lifecycle", typeof(LifecycleExtension));
        var game = Open();
        RunToMenu();
        Assert.Equal(["initialized"], Steps());
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner));
        game.Restart();
        RunToMenu();
        Assert.Equal(["initialized", "attached", "detached"], Steps());
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner));
        game.Close();
        Assert.Equal(["initialized", "attached", "detached", "attached", "detached", "shut down"], Steps());

        string[] Steps() => [.. Log.Where(static line => line.Contains("TESTEXT002", StringComparison.Ordinal)).Select(static line => line[(line.LastIndexOf(": ", StringComparison.Ordinal) + 2)..])];
    }

    [Fact]
    public void ARestartClosesTheCampaign()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner));
        var session = game.Session!;
        game.Restart();
        Assert.Null(game.Session);
        AssertClosed(session);
        Assert.Null(game.App.HostStep);
        RunToMenu();
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner));
    }

    [Fact]
    public void RulesThatCannotStartACampaignAreNamedOverTheDifficultiesAndLogged()
    {
        Install();
        var game = Open();
        var menu = RunToMenu();
        Settle();
        Click(menu.NewGame);
        Settle();
        Cycle(Key(13));
        Settle();
        var message = Assert.IsType<ErrorMessageState>(game.App.Compositor.Top);
        Assert.Equal("A new campaign requires at least one geographic country.", message.Message.Content);
        Assert.Equal(3, game.App.Compositor.States.Count);
        Assert.Null(game.Session);
        Assert.Contains(Log, static line => line.StartsWith("[ERROR]\tThe campaign could not be opened: ", StringComparison.Ordinal));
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
    [InlineData("-load my.sav", null, "", "Loading saved game passed as parameter")]
    [InlineData("-continue", null, "", null)]
    [InlineData("-continue", "a.txt", "", null)]
    [InlineData("-continue", "a.sav", "", "Loading last saved game")]
    [InlineData("-continue", "a.sav", "name: [\n---\n", null)]
    [InlineData("-continue", "a.sav", "mods: [xcom2]\n---\n", null)]
    [InlineData("-continue", "_auto_.ASAV", "mods: [xcom1]\n---\n", "Loading last saved game")]
    [InlineData("-strafe true", "a.sav", "", null)]
    public void TheCommandLinesSaveIsAskedForOnce(string arguments, string? file, string text, string? line)
    {
        Install();
        if (file is not null)
        {
            Directory.CreateDirectory(Path.Combine(User, "xcom1"));
            File.WriteAllText(Path.Combine(User, "xcom1", file), text);
        }
        Open(arguments.Split(' '));
        RunToMenu(covered: line is not null);
        Assert.Equal(line is null ? 1 : 2, _game!.App.Compositor.States.Count);
        Assert.Equal(line is null ? 0 : 1, Log.Count(text => text.StartsWith("[INFO]\tLoading ", StringComparison.Ordinal) && text.Contains("save", StringComparison.Ordinal)));
        if (line is not null) Assert.Contains("[INFO]\t" + line, Log);
        Assert.False(_game.TakeLoadRequest());
    }

    [Fact]
    public void TheSavesAreTheActiveMastersInTheGamesLanguage()
    {
        Install();
        var game = Open();
        Assert.Null(game.Saves);
        RunToMenu();
        Directory.CreateDirectory(Path.Combine(User, "xcom1"));
        File.WriteAllText(Path.Combine(User, "xcom1", "_quick_.asav"), "mods: [xcom1]\n---\n");
        Assert.Equal(game.App.Context.Language!.GetString("STR_QUICK_SAVE_SLOT").Text, Assert.Single(game.Saves!.List(automatic: true)).DisplayName);
        game.Restart();
        Assert.Null(game.Saves);
    }

    [Fact]
    public void AMasterWhoseIdNamesNoFolderHasNoSaves()
    {
        Install();
        TestFixtures.CopyDirectory(Path.Combine(Data, "standard", "xcom1"), Path.Combine(User, "mods", "outside"));
        File.WriteAllText(Path.Combine(User, "mods", "outside", "metadata.yml"), "id: ../outside\nname: Fixture\nisMaster: true\nversion: 8.6.0\nreservedSpace: 1000\n");
        Directory.CreateDirectory(Path.Combine(_root, "outside"));
        File.WriteAllText(Path.Combine(_root, "outside", "a.sav"), "mods: [../outside]\n---\n");
        Saved.Save(UserOptions.Defaults, [new UserModEntry("../outside", true), new UserModEntry("xcom1", false)]);
        Open("-continue");
        RunToMenu();
        Assert.Equal("../outside", _game!.Content!.MasterId);
        Assert.Empty(_game.Saves!.List(automatic: true));
        Assert.Contains(Log, static line => line.Contains("'../outside' cannot name a folder", StringComparison.Ordinal));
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

    private GameApplication Open(params string[] arguments) => Open(null, arguments);

    private GameApplication Open(Func<ulong>? seed, params string[] arguments)
    {
        var start = GameStart.Begin(["-user", User, "-data", Data, .. arguments], _log, _console, _console, out _)!;
        _game = new GameApplication(start, () => _now, _root, seed);
        _game.App.WindowSized(640, 400);
        _game.Open();
        Cycle();
        return _game;
    }

    // The screen-harness fixture with the logistics fixture's world and a globe's textures.
    private void InstallCampaign()
    {
        Install();
        var logistics = TestFixtures.PublicModsPath(Path.Combine("strategic-logistics", "logistics"));
        TestFixtures.CopyDirectory(Path.Combine(logistics, "SoldierName"), Path.Combine(Data, "standard", "xcom1", "SoldierName"));
        File.Copy(Path.Combine(logistics, "Ruleset", "logistics.rul"), Path.Combine(Data, "standard", "xcom1", "Ruleset", "logistics.rul"));
        // Thirty-nine textures of 32x32 pixels.
        Write("standard/xcom1/GEOGRAPH/TEXTURE.DAT", new string('A', 39 * 32 * 32));
        Write("standard/xcom1/Ruleset/globe.rul", """
            startingDifficulty: 1
            extraSprites:
              - type: GlobeMarkers
                width: 320
                height: 200
                subX: 4
                subY: 4
                files: {0: Resources/back.bmp}
            """);
    }

    private static void Place(GameApplication game)
    {
        var campaign = game.Session!.Campaign;
        var site = campaign.QueryBaseSites(true).First(static site => site.Longitude != 0 || site.Latitude != 0);
        game.Session.Client.View.Center(site.Longitude, site.Latitude);
        // The globe's middle in its 640x400 frame, then the name.
        game.Session.Client.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, 256, 200, 1, 1));
        game.Session.Client.HandleInput(GameInputEvent.TextEntry(0, 0, "Alpha"));
        game.Session.Client.HandleInput(Key(13));
        Assert.Equal("Alpha", campaign.QueryOverview().Bases[0].Name);
    }

    private void AssertClosed(GameSession session) => Assert.Throws<ObjectDisposedException>(() => session.Show(_game!.App));

    private static GameInputEvent Key(uint key) => GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, key, InputKeyModifiers.None, false);

    // Two seconds: the window's popup, and the clock's steps.
    private void Settle()
    {
        for (var pass = 0; pass < 40; pass++)
        {
            _now += 50;
            Cycle();
        }
    }

    // The window is twice the base resolution.
    private void Click(Surface button)
    {
        var (x, y) = (2 * (button.X + 5), 2 * (button.Y + 5));
        Cycle(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 1, x, y, 1, 1));
        Cycle(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerReleased, 0, 1, x, y, 1, 1));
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
