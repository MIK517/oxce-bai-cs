using System.Diagnostics;
using System.Reflection;
using Microsoft.Extensions.Logging;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Engine.Audio;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Extensions;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Loading;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Savegames.Oxce;
using Oxce.TestExtension;
using Oxce.Resources;
using Oxce.TestSupport;
using Oxce.UnitTests.Engine;
using Oxce.UnitTests.Extensions;
using Oxce.UnitTests.Formats;
using Oxce.UnitTests.Resources;
using Xunit;

namespace Oxce.UnitTests.App;

/// <summary>The game from its start screen to the main menu over a data folder of the public fixture (Phase 8 branch 2 S4).</summary>
public sealed class GameApplicationTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("oxce-application-").FullName;
    private readonly GameLog _log = new();
    private readonly StringWriter _console = new();
    private GameApplication? _game;
    private GameStart? _start;
    private uint _now;
    // The sound devices opened, with the options each was opened by; none for a game that is mute.
    private readonly List<(UserOptions Options, RecordingAudioDevice Device)> _devices = [];
    private readonly HeldLoads _soundLoads = new();
    private bool _noDevice;

    private string Data => Path.Combine(_root, "data");

    private string User => Path.Combine(_root, "user");

    private FileUserOptionsStore Saved => new(Path.Combine(User, "options.cfg"));

    private string[] Log => [.. GameLogReader.ReadAllLines(Path.Combine(User, "openxcom.log")).Select(static line => line[(line.IndexOf('\t', StringComparison.Ordinal) + 1)..])];

    public void Dispose()
    {
        DisposeGame();
        _log.Dispose();
        _console.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    // The game waits for its load without a limit. One that never ends must fail its test, not hang the run; the folder and the log it
    // still uses are then left. No campaign is open behind the start screen, so another thread may dispose of the game there.
    private void DisposeGame()
    {
        if (_game?.App.Compositor.Top is not StartState)
        {
            _game?.Dispose();
            return;
        }
        Exception? failure = null;
        var dispose = new Thread(() => failure = Record.Exception(_game.Dispose)) { IsBackground = true };
        dispose.Start();
        Assert.True(dispose.Join(TimeSpan.FromSeconds(180)), "The load did not end after it was cancelled.");
        Assert.Null(failure);
    }

    [Fact]
    public void TheGameLoadsBehindTheTerminalAndOpensTheMainMenu()
    {
        Install();
        var app = OpenLoading().App;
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
        Install("recommendedUserOptions:\n  FPS: 30\nfixedUserOptions:\n  strafe: true\n  oxceLinks: true\n  portAmbienceVolume: 5\n");
        var game = Open("-playIntro", "false", "-allowResize", "true", "-geoscapeScale", "1");
        game.App.HandleInput(GameInputEvent.Resize(0, 1, 1280, 800));
        game.App.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, 'g', InputKeyModifiers.Control, false));
        var captured = game.App.Options.GetBool("captureMouse");
        RunToMenu();
        var options = game.App.Options;
        // A mod can fix neither oxceLinks nor what is the player's alone.
        Assert.Equal(100, options.GetInt("portAmbienceVolume"));
        Assert.Equal(["strafe"], game.FixedOptions);
        Assert.False(options.GetBool("oxceLinks"));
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
    // The game's sprites and images, which a battle would miss first: those opened by name, a unit's offsets, and what modResources asks for.
    [InlineData("UFOGRAPH/X1.PCK", "FileRecord::at(UFOGRAPH/X1.PCK): requested file not found.")]
    [InlineData("UFOGRAPH/X1.TAB", "FileRecord::at(UFOGRAPH/X1.TAB): requested file not found.")]
    [InlineData("UFOGRAPH/MEDIBITS.DAT", "FileRecord::at(UFOGRAPH/MEDIBITS.DAT): requested file not found.")]
    [InlineData("GEOGRAPH/INTICON.PCK", "FileRecord::at(GEOGRAPH/INTICON.PCK): requested file not found.")]
    [InlineData("TERRAIN/BLANKS.PCK", "FileRecord::at(TERRAIN/BLANKS.PCK): requested file not found.")]
    [InlineData("UNITS/HANDOB.TAB", "FileRecord::at(UNITS/HANDOB.TAB): requested file not found.")]
    [InlineData("UNITS/SECTOID.TAB", "FileRecord::at(UNITS/sectoid.TAB): requested file not found.")]
    [InlineData("UNITS/FLOOROB.PCK", "Surface set FLOOROB.PCK not found.")]
    [InlineData("UFOGRAPH/TAC00.SCR", "FileRecord::at(UFOGRAPH/TAC00.SCR): requested file not found.")]
    [InlineData("GEODATA/INTERWIN.DAT", "FileRecord::at(GEODATA/INTERWIN.DAT): requested file not found.")]
    [InlineData("UFOGRAPH/UNIBORD.PCK", "Sprite UNIBORD.PCK not found")]
    [InlineData("GEOGRAPH/BACK06.SCR", "Sprite BACK06.SCR not found")]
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
    // Mod::modResources reads these before the menu, whatever lazyLoadResources says; any other set is read when it is asked for.
    [InlineData("HANDOB.PCK", "files: {5: broken.bmp}", true)]
    [InlineData("FLOOROB.PCK", "width: 4, height: 4, subX: 2, subY: 2, files: {5: broken.bmp}", true)]
    [InlineData("BIGOBS.PCK", "files: {5: broken.bmp}", true)]
    [InlineData("UNIBORD.PCK", "singleImage: true, files: {0: broken.bmp}", true)]
    [InlineData("HIT.PCK", "files: {5: broken.bmp}", false)]
    [InlineData("HANDOB.PCK", "files: {5: folder/}", false)]
    public void AModsBrokenImageStopsTheStartWhereTheReferenceReadsItThere(string type, string pack, bool stops)
    {
        Install($"extraSprites:\n  - {{type: {type}, {pack}}}\n");
        Write("standard/xcom1/broken.bmp", "broken");
        Write("standard/xcom1/folder/broken.bmp", "broken");
        Open();
        if (stops)
        {
            Assert.Contains("broken.bmp: ", RunToFailure().Output.Content, StringComparison.Ordinal);
            Assert.Contains(Log, static line => line.StartsWith("[ERROR]\tbroken.bmp: ", StringComparison.Ordinal));
            return;
        }
        RunToMenu();
        // A folder's image is left out with a line in the log.
        Assert.Equal(pack.Contains("folder", StringComparison.Ordinal), Log.Any(static line => line.StartsWith("[WARN]\tfolder/broken.bmp: ", StringComparison.Ordinal)));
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
        var pause = Assert.IsType<PauseState>(game.App.Compositor.Top);
        Assert.Equal((2, 20, GameVersion.Title), (game.App.Compositor.States.Count, pause.Window.X, pause.Version.Content));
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
        Click(Assert.IsType<PauseState>(game.App.Compositor.Top).Abandon);
        Settle();
        Assert.IsType<AbandonGameState>(game.App.Compositor.Top);
        var (content, left, host) = (game.Content, game.Session, game.Session.Host);
        Cycle(Key(13));
        Cycle();
        Assert.IsType<MainMenuState>(Assert.Single(game.App.Compositor.States));
        Assert.Null(game.Session);
        AssertClosed(left);
        Assert.Null(game.App.HostStep);
        Assert.Same(content, game.Content);

        Assert.Null(game.StartCampaign(CampaignDifficulty.Veteran, ironman: false));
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
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        var session = game.Session!;
        var first = session.Campaign.Capture().RandomState;
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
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
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        var campaign = game.Session!.Campaign;
        Assert.Equal(CampaignOptions.FromUserOptions(game.App.Options), campaign.Capture().Options);
        Assert.Equal(changed, campaign.UserOptions!.GetBool("canTransferCraftsWhileAirborne"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACampaignIsInTheLanguageChosenBeforeIt(bool load)
    {
        InstallCampaign();
        Write("common/Language/en-US.yml", "en-US:\n  STR_SAMPLE: \"English\"\n");
        Write("common/Language/de.yml", "de:\n  STR_SAMPLE: \"Deutsch\"\n");
        var game = Open();
        RunToMenu();
        if (load) WriteSave(game, "a.sav", "Alpha");
        Assert.Equal("English", game.Content!.Assets.Localize("STR_SAMPLE"));
        game.Options.Begin();
        game.Options.Set("language", "de");
        Assert.Equal(OptionsOutcome.Applied, game.Options.Apply(OptionsOrigin.Menu));
        Assert.Equal("de", Saved.Load().GetString("language"));
        if (load) Assert.Null(game.LoadCampaign("a.sav"));
        else Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        var setup = Setup(game.Session!);
        Assert.Equal(("Deutsch", "Deutsch"), (setup.Localize("STR_SAMPLE"), setup.Layer!.Language!.GetString("STR_SAMPLE").Text));
    }

    [Fact]
    public void AnIronmanCampaignIsNamedByItsFirstSaveAndLeftWithItsLast()
    {
        InstallCampaign();
        var game = Open();
        var menu = RunToMenu();
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(User, "xcom1")).FullName, "Mine.sav"), "another");
        Settle();
        Click(menu.NewGame);
        Settle();
        var choice = Assert.IsType<NewGameState>(game.App.Compositor.Top);
        Click(choice.Ironman);
        Click(choice.Ok);
        Settle();
        Assert.True(game.Ironman);
        // Not before the first base has its site and name.
        Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States));
        Place(game);
        var campaign = game.Session!.Campaign;
        var time = campaign.QueryOverview().Time;
        Settle();
        var list = Assert.IsType<ListSaveState>(game.App.Compositor.Top);
        Assert.Equal((2, time), (game.App.Compositor.States.Count, campaign.QueryOverview().Time));
        Cycle(Key(27));
        Assert.Same(list, game.App.Compositor.Top);
        ClickAt(60, list.List.GetRowY(0) + 2);
        Cycle(GameInputEvent.TextEntry(0, 1, "Mine"));
        Cycle(Key(13));
        Settle();
        // Another file of the name stays, and the game goes on.
        Assert.Equal(["Mine.sav", "Mine_.sav"], SaveFiles());
        Assert.Equal("Mine", campaign.Identity.Name);
        Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States));
        Assert.NotEqual(time, campaign.QueryOverview().Time);

        // An ironman campaign has no quick saves.
        foreach (var key in new uint[] { 0x4000003E, 0x4000003F, 0x40000042 }) Cycle(Key(key));
        Assert.Single(game.App.Compositor.States);
        Cycle(Key(27));
        Settle();
        var pause = Assert.IsType<PauseState>(game.App.Compositor.Top);
        Assert.Equal((false, false), (pause.Load.Visible, pause.Save.Visible));
        Click(pause.Abandon);
        Settle();
        var left = campaign.QueryOverview().Time;
        Cycle(Key(13));
        Assert.IsType<SaveGameState>(game.App.Compositor.Top);
        Settle();
        Assert.IsType<MainMenuState>(Assert.Single(game.App.Compositor.States));
        Assert.Null(game.Session);
        Assert.Equal(["Mine.sav", "Mine_.sav"], SaveFiles());
        Assert.Equal("another", File.ReadAllText(Path.Combine(User, "xcom1", "Mine.sav")));

        // The loaded campaign keeps its file.
        Assert.Null(game.LoadCampaign("Mine_.sav"));
        Assert.Equal((true, "Mine", left), (game.Ironman, game.Session!.Campaign.Identity.Name, game.Session.Campaign.QueryOverview().Time));
        Assert.Null(game.SaveCampaign(new SaveRequest(SaveKind.Ironman)));
        Assert.Equal(["Mine.sav", "Mine_.sav"], SaveFiles());
    }

    [Fact]
    public void ACampaignIsSavedFromThePauseMenuAndByTheKeysAndNamedByEachSave()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        Cycle();
        Place(game);
        Settle();
        // A campaign that is not ironman is not asked for its name.
        Assert.Single(game.App.Compositor.States);
        var campaign = game.Session!.Campaign;
        // A quick load without a quick save.
        Cycle(Key(0x40000042));
        Settle();
        Assert.Same(campaign, game.Session.Campaign);

        Cycle(Key(27));
        Settle();
        Click(Assert.IsType<PauseState>(game.App.Compositor.Top).Save);
        Settle();
        var list = Assert.IsType<ListSaveState>(game.App.Compositor.Top);
        ClickAt(60, list.List.GetRowY(0) + 2);
        // A key comes before its text, as the window sends them.
        Cycle(Key('a'), GameInputEvent.TextEntry(0, 1, "a:b"));
        Click(list.Save);
        Settle();
        // The list and the pause are gone.
        Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States));
        Assert.Equal((["a_b.sav"], "a:b"), (SaveFiles(), campaign.Identity.Name), Compare);

        Cycle(Key(0x4000003E)); // F5
        var saved = campaign.QueryOverview().Time;
        Settle();
        Assert.Equal((["_quick_.asav", "a_b.sav"], "_quick_.asav"), (SaveFiles(), campaign.Identity.Name), Compare);
        Assert.Equal("a:b", game.Saves!.List(automatic: false)[0].DisplayName);
        Cycle(Key(0x4000003F)); // F6
        Settle();
        Assert.Contains(SaveFiles(), static file => file.StartsWith("Instasave_2", StringComparison.Ordinal) && file.EndsWith(".sav", StringComparison.Ordinal));
        Assert.Equal(game.App.Context.Language!.GetString("STR_INSTA_SAVE").Text, campaign.Identity.Name);

        Cycle(Key(0x40000042)); // F9, without a question
        Assert.IsType<LoadGameState>(game.App.Compositor.Top);
        RunUntil(static top => top is LegacyLoopState);
        Assert.NotSame(campaign, game.Session!.Campaign);
        Assert.Equal((saved, "_quick_.asav"), (game.Session.Campaign.QueryOverview().Time, game.Session.Campaign.Identity.Name));

        static bool Compare((string[] Files, string Name) left, (string[] Files, string Name) right) => left.Files.SequenceEqual(right.Files) && left.Name == right.Name;
    }

    [Theory]
    [InlineData("", "a")]
    [InlineData("b", "ab")]
    public void ASaveOverARowOfTheListReplacesThatSavesFile(string typed, string name)
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        WriteSave(game, "other.sav", "Other");
        var path = WriteSave(game, "a.sav", "a");
        var (bytes, other) = (File.ReadAllBytes(path), File.ReadAllBytes(Path.Combine(User, "xcom1", "other.sav")));
        Assert.Null(game.LoadCampaign("other.sav"));
        Settle();
        Cycle(Key(27));
        Settle();
        Click(Assert.IsType<PauseState>(game.App.Compositor.Top).Save);
        Settle();
        var list = Assert.IsType<ListSaveState>(game.App.Compositor.Top);
        var row = game.Saves!.List(automatic: false).ToList().FindIndex(static save => save.FileName == "a.sav");
        ClickAt(60, list.List.GetRowY(row + 1) + 2);
        if (typed.Length != 0) Cycle(Key(typed[0]), GameInputEvent.TextEntry(0, 1, typed));
        Click(list.Save);
        Settle();
        Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States));
        Assert.Equal([name + ".sav", "other.sav"], SaveFiles());
        Assert.Equal(name, game.Session!.Campaign.Identity.Name);
        Assert.NotEqual(bytes, File.ReadAllBytes(Path.Combine(User, "xcom1", name + ".sav")));
        Assert.Equal(other, File.ReadAllBytes(Path.Combine(User, "xcom1", "other.sav")));
    }

    [Theory]
    // The 10th and the 20th, or every so many days passed; the slot is the day's.
    [InlineData(false, true, "0", "3", 9, "_autogeo_.asav")]
    [InlineData(false, true, "0", "3", 10, null)]
    [InlineData(false, true, "5", "3", 14, "_0_autogeo_.asav")]
    [InlineData(false, true, "5", "2", 14, "_1_autogeo_.asav")]
    [InlineData(false, false, "5", "2", 14, null)]
    [InlineData(true, false, "5", "2", 14, "a.sav")]
    [InlineData(true, true, "5", "2", 14, "a.sav")]
    public void TheDailySaveTakesItsFile(bool ironman, bool autosave, string frequency, string slots, int day, string? file)
    {
        InstallCampaign();
        var game = Open("-oxceGeoAutosaveFrequency", frequency, "-oxceGeoAutosaveSlots", slots);
        RunToMenu();
        var path = WriteSave(game, "a.sav", "Alpha", snapshot => snapshot with
        {
            Time = new CampaignTime(1, day, 1, 1999, 23, 59, 55),
            // A campaign whose calendar has begun.
            MonthsPassed = 0,
            DaysPassed = day,
            Identity = snapshot.Identity with { Ironman = ironman },
            Options = snapshot.Options with { Autosave = autosave },
        });
        var bytes = File.ReadAllBytes(path);
        Assert.Null(game.LoadCampaign("a.sav"));
        Settle();
        Assert.Equal(file is null || ironman ? ["a.sav"] : [file, "a.sav"], SaveFiles());
        Assert.Equal(!ironman, bytes.SequenceEqual(File.ReadAllBytes(path)));
        Assert.Equal(file is null || ironman ? "Alpha" : file, game.Session!.Campaign.Identity.Name);
    }

    [Theory]
    [InlineData(false, true, "_autogeo_.asav")]
    [InlineData(false, false, null)]
    [InlineData(true, false, "a.sav")]
    public void TheMonthlyReportsOkSavesThroughTheSameScreen(bool ironman, bool autosave, string? file)
    {
        InstallCampaign();
        // Slots are the daily save's only.
        var game = Open("-oxceGeoAutosaveFrequency", "9", "-oxceGeoAutosaveSlots", "3");
        RunToMenu();
        var path = WriteSave(game, "a.sav", "Alpha", snapshot => snapshot with
        {
            Time = new CampaignTime(1, 31, 1, 1999, 23, 59, 55),
            Identity = snapshot.Identity with { Ironman = ironman },
            Options = snapshot.Options with { Autosave = autosave },
            ResearchScores = [.. snapshot.ResearchScores.Select(static _ => 1000)],
        });
        var bytes = File.ReadAllBytes(path);
        Assert.Null(game.LoadCampaign("a.sav"));
        Settle();
        Assert.NotEmpty(game.Session!.Client.Popups);
        // The report's window has effects: a save now is refused with the reason and names nothing.
        Assert.StartsWith("The campaign was not saved: ", game.SaveCampaign(new SaveRequest(SaveKind.Quick)), StringComparison.Ordinal);
        Assert.Equal("Alpha", game.Session.Campaign.Identity.Name);
        for (var windows = 0; game.Session.Client.Popups.Count != 0 && windows < 20; windows++) Cycle(Key(13));
        Cycle();
        _now += 50;
        Cycle();
        Assert.Equal(file is not null, game.App.Compositor.Top is SaveGameState);
        Settle();
        Assert.Equal(file is null || ironman ? ["a.sav"] : [file, "a.sav"], SaveFiles());
        Assert.Equal(!ironman, bytes.SequenceEqual(File.ReadAllBytes(path)));
    }

    [Theory]
    // After a mission.
    [InlineData(CampaignSaveKind.Autosave, false, false, true, "_autogeo_.asav", 45)]
    [InlineData(CampaignSaveKind.Ironman, false, true, true, "Alpha.sav", 45)]
    // The battle's turn.
    [InlineData(CampaignSaveKind.BattleTurnOne, true, false, true, "_1_autobattle_.asav", 55)]
    [InlineData(CampaignSaveKind.BattleTurnOne, true, false, false, null, 55)]
    [InlineData(CampaignSaveKind.BattleTurnOne, true, true, false, "Alpha.sav", 55)]
    // A battle that ended the campaign.
    [InlineData(CampaignSaveKind.Ironman, true, true, false, "Alpha.sav", 55)]
    public void ASaveTheBattleAsksForIsOfItsKindInItsSectionsColours(CampaignSaveKind kind, bool inBattle, bool ironman, bool autosave, string? file, int color)
    {
        InstallCampaign();
        var game = Open("-autosaveSlots", "3");
        RunToMenu();
        File.Move(WriteSave(game, "a.sav", "Alpha", snapshot => snapshot with
        {
            Identity = snapshot.Identity with { Ironman = ironman },
            Options = snapshot.Options with { Autosave = autosave },
        }), Path.Combine(_root, "outside.sav"));
        _game!.Close();
        game = Open("-autosaveSlots", "3", "-load", Path.Combine(_root, "outside.sav"));
        RunUntil(static top => top is LegacyLoopState);
        var session = game.Session!;
        if (inBattle)
        {
            SetBattle(game);
        }
        Setup(session).SaveRequested!(new CampaignSaveRequested(kind), inBattle);
        if (file is null)
        {
            Assert.IsType<LegacyLoopState>(game.App.Compositor.Top);
            return;
        }
        Assert.Equal(color, Assert.IsType<SaveGameState>(game.App.Compositor.Top).Status.Color);
        for (var pass = 0; pass < 20 && game.App.Compositor.Top is SaveGameState; pass++) Cycle();
        Assert.Equal([file], SaveFiles());
    }

    [Fact]
    public void ASaveThatCannotBeMadeIsToldAndLoggedAndTheGameGoesOn()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        WriteSave(game, "a.sav", "Alpha");
        Assert.Null(game.LoadCampaign("a.sav"));
        Cycle();
        var session = game.Session!;
        using (var release = new ManualResetEventSlim(false))
        {
            session.Host.Scheduler = new HeldScheduler(release);
            using var other = session.Host.Attach(new PlayerId(2));
            other.Submit(new Background());
            Assert.Contains(SessionReasons.CommandRunning, game.SaveCampaign(new SaveRequest(SaveKind.Quick)), StringComparison.Ordinal);
            release.Set();
            session.Host.WaitForRun();
        }
        Assert.Equal((["a.sav"], "Alpha"), (SaveFiles(), session.Campaign.Identity.Name), static (left, right) => left.Item1.SequenceEqual(right.Item1) && left.Item2 == right.Item2);

        // A folder has the name.
        Directory.CreateDirectory(Path.Combine(User, "xcom1", "_quick_.asav"));
        Cycle(Key(0x4000003E));
        for (var pass = 0; pass < 20 && game.App.Compositor.Top is not ErrorMessageState; pass++) Cycle();
        Assert.StartsWith(game.App.Context.Language!.GetString("STR_SAVE_UNSUCCESSFUL").Text, Assert.IsType<ErrorMessageState>(game.App.Compositor.Top).Message.Content, StringComparison.Ordinal);
        Assert.Contains(Log, static line => line.StartsWith("[ERROR]\tThe campaign could not be saved: ", StringComparison.Ordinal));
        Settle();
        Cycle(Key(13));
        Assert.Same(session.Client, Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States)).Client);
        // The reference names the campaign before it writes.
        Assert.Equal("_quick_.asav", session.Campaign.Identity.Name);
    }

    [Fact]
    public void AnEndedCampaignReplacesNoSaveUntilItIsLeft()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        WriteSave(game, "a.sav", "Alpha");
        Assert.Null(game.LoadCampaign("a.sav"));
        Cycle();
        Assert.Null(game.SaveCampaign(new SaveRequest(SaveKind.Quick)));
        var before = Files();
        Assert.Equal(["_quick_.asav", "a.sav"], before.Keys);
        game.Session!.Campaign.EndCampaign(2);

        Cycle(Key(0x4000003E)); // F5
        AssertRefused();
        Cycle(Key(0x4000003F)); // F6
        AssertRefused();
        // The player's own save under another name: its file is not renamed either.
        Cycle(Key(27));
        Settle();
        Click(Assert.IsType<PauseState>(game.App.Compositor.Top).Save);
        Settle();
        var list = Assert.IsType<ListSaveState>(game.App.Compositor.Top);
        ClickAt(60, list.List.GetRowY(1) + 2);
        Cycle(GameInputEvent.TextEntry(0, 1, "b"));
        Cycle(Key(13));
        AssertRefused();
        Assert.Equal("_quick_.asav", game.Session.Campaign.Identity.Name);
        // An autosave that waited behind the window that ended the campaign is dropped without a message.
        Setup(game.Session).SaveRequested!(new CampaignSaveRequested(CampaignSaveKind.Autosave, Day: 3), false);
        Settle();
        Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States));
        Assert.Equal(before, Files());
        // The last good state is still there.
        Cycle(Key(0x40000042)); // F9
        RunUntil(static top => top is LegacyLoopState);
        Assert.Equal(0, game.Session.Campaign.Ending);

        SortedDictionary<string, string> Files() => new(SaveFiles().ToDictionary(static file => file, file => File.ReadAllText(Path.Combine(User, "xcom1", file))), StringComparer.Ordinal);

        void AssertRefused()
        {
            Assert.IsType<SaveGameState>(game.App.Compositor.Top);
            Settle();
            Assert.EndsWith(GameSession.EndedCode, Assert.IsType<ErrorMessageState>(game.App.Compositor.Top).Message.Content, StringComparison.Ordinal);
            Cycle(Key(13));
            Settle();
            Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States));
            // The clock's own words on an ended campaign, which take the keys.
            for (var windows = 0; game.Session.Client.Popups.Count != 0 && windows < 5; windows++) Cycle(Key(13));
            Assert.Empty(game.Session.Client.Popups);
        }
    }

    [Fact]
    public void AnIronmanCampaignsOwnSaveHoldsItsEnd()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        WriteSave(game, "a.sav", "Alpha", static snapshot => snapshot with { Identity = snapshot.Identity with { Ironman = true } });
        Assert.Null(game.LoadCampaign("a.sav"));
        Cycle();
        game.Session!.Campaign.EndCampaign(2);
        Setup(game.Session).SaveRequested!(new CampaignSaveRequested(CampaignSaveKind.Ironman), false);
        Settle();
        Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States));
        Assert.Equal(["a.sav"], SaveFiles());
        Assert.Equal(new LoadFailure(GameApplication.EndedCode, Unsupported: true), game.LoadCampaign("a.sav"));
    }

    [Theory]
    [InlineData(null, 20, 45)]
    [InlineData(0, 52, 55)]
    [InlineData(1, 52, 55)]
    public void AKeysMenuIsOfItsSection(int? depth, int x, int color)
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        WriteSave(game, "_quick_.asav", "Alpha");
        Assert.Null(game.LoadCampaign("_quick_.asav"));
        Cycle();
        // The aliens' turn.
        var battle = depth is { } at ? new BattleMenuState(at, PlayerTurn: false, Busy: true) : null;
        var open = Setup(game.Session!).Menu!;
        open(CampaignMenu.Pause, battle);
        var pause = Assert.IsType<PauseState>(game.App.Compositor.Top);
        Assert.Equal((x, battle is null, battle is null), (pause.Window.X, pause.Save.Visible, pause.Options.Visible));
        if (depth is { } level)
            Assert.Equal(game.Content!.Content.Presentation.GetPalette(level == 0 ? "PAL_BATTLESCAPE" : "PAL_BATTLESCAPE_1").Colors[1], pause.Palette[1]);
        game.App.Compositor.Pop();
        foreach (var menu in new[] { CampaignMenu.QuickSave, CampaignMenu.InstantSave })
        {
            open(menu, battle);
            Assert.Equal(color, Assert.IsType<SaveGameState>(game.App.Compositor.Top).Status.Color);
            game.App.Compositor.Pop();
        }
        open(CampaignMenu.QuickLoad, battle);
        Assert.Equal(color, Assert.IsType<LoadGameState>(game.App.Compositor.Top).Status.Color);
    }

    [Theory]
    [InlineData("given.sav")]
    [InlineData("../xcom1/given.sav")]
    [InlineData(null)]
    public void AnIronmanCampaignOfTheCommandLineKeepsItsFileOfTheMastersFolder(string? given)
    {
        InstallCampaign();
        var first = Open();
        RunToMenu();
        // Its name is not the file's.
        var written = WriteSave(first, "given.sav", "Alpha", static snapshot => snapshot with { Identity = snapshot.Identity with { Ironman = true } });
        first.Close();
        var game = Open("-load", given ?? written);
        RunUntil(static top => top is LegacyLoopState);
        var (session, bytes) = (game.Session!, File.ReadAllBytes(written));
        Settle();
        var revision = session.Host.Revision;
        Assert.Null(game.SaveCampaign(new SaveRequest(SaveKind.Ironman)));
        Assert.Equal(["given.sav"], SaveFiles());
        Assert.NotEqual(bytes, File.ReadAllBytes(written));
        // The name stays, so nothing a query shows has changed.
        Assert.Equal(("Alpha", revision), (session.Campaign.Identity.Name, session.Host.Revision));
    }

    [Fact]
    public void ASaveThatNamesTheCampaignMovesTheSessionsRevision()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        WriteSave(game, "a.sav", "Alpha");
        Assert.Null(game.LoadCampaign("a.sav"));
        Cycle();
        var revision = game.Session!.Host.Revision;
        Assert.Null(game.SaveCampaign(new SaveRequest(SaveKind.Quick)));
        Assert.Equal(("_quick_.asav", revision + 1), (game.Session.Campaign.QueryOverview().Name, game.Session.Host.Revision));
    }

    [Fact]
    public void TheExtensionsOfTheDataFolderAreLoadedOnceAndAttachedToEachCampaign()
    {
        InstallCampaign();
        ManagedExtensionHostTests.ExtensionInstallation.Install(Path.Combine(Data, "extensions"), "example.lifecycle", typeof(LifecycleExtension));
        var game = Open();
        RunToMenu();
        Assert.Equal(["initialized"], Steps());
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        game.Restart();
        RunToMenu();
        Assert.Equal(["initialized", "attached", "detached"], Steps());
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        game.Close();
        Assert.Equal(["initialized", "attached", "detached", "attached", "detached", "shut down"], Steps());

        string[] Steps() => [.. Log.Where(static line => line.Contains("TESTEXT002", StringComparison.Ordinal)).Select(static line => line[(line.LastIndexOf(": ", StringComparison.Ordinal) + 2)..])];
    }

    [Fact]
    public void ASaveIsLoadedFromTheMenusListAndItsFileStaysAsItIs()
    {
        InstallCampaign();
        var game = Open();
        var menu = RunToMenu();
        var saved = WriteSave(game, "a.sav", "Alpha");
        var bytes = File.ReadAllBytes(saved);
        Settle();
        Click(menu.Load);
        Settle();
        var list = Assert.IsType<ListLoadState>(game.App.Compositor.Top);
        Assert.Equal("Alpha", list.List.GetCellText(0, 0));
        ClickAt(60, list.List.GetRowY(0) + 2);
        Settle();
        Assert.Same(game.Session!.Client, Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States)).Client);
        var campaign = game.Session.Campaign;
        Assert.Equal(("Alpha", "First"), (campaign.Identity.Name, campaign.QueryOverview().Bases[0].Name));
        Assert.Equal((1.25, 0.5), (Math.Round(game.Session.Client.CurrentView.Longitude, 6), Math.Round(game.Session.Client.CurrentView.Latitude, 6)));
        var time = campaign.QueryOverview().Time;
        Settle();
        Assert.NotEqual(time, campaign.QueryOverview().Time);
        // Esc leaves it as it does a new campaign.
        Cycle(Key(27));
        Assert.IsType<PauseState>(game.App.Compositor.Top);
        game.Close();
        Assert.Equal([saved], Directory.GetFiles(Path.GetDirectoryName(saved)!));
        Assert.Equal(bytes, File.ReadAllBytes(saved));
    }

    [Theory]
    [InlineData("broken.sav", "name: x\n---\ncountries: [\n")]
    [InlineData("missing.sav", null)]
    [InlineData("other.sav", "name: x\nmods: [xcom2]\ntime: {}\n---\n{}\n")]
    public void ALoadThatFailsKeepsTheOpenCampaignAndTheFile(string file, string? text)
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        Cycle();
        var (session, content, states) = (game.Session!, game.Content, game.App.Compositor.States.ToArray());
        var path = Path.Combine(User, "xcom1", file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (text is not null) File.WriteAllText(path, text);
        var failure = game.LoadCampaign(file);
        Assert.False(failure!.Unsupported);
        Assert.NotEqual("", failure.Message);
        AssertUntouched(game, session, content, states);
        if (text is not null) Assert.Equal(text, File.ReadAllText(path));
        Assert.Equal(text is null ? [] : [path], Directory.GetFiles(Path.GetDirectoryName(path)!));
        Assert.Contains(Log, static line => line.StartsWith("[ERROR]\tThe save could not be loaded: ", StringComparison.Ordinal));
    }

    /// <summary>What a battle's screen and its terrain need, but for what is at <paramref name="fault"/>.</summary>
    private void InstallBattle(string? fault = null)
    {
        InstallCampaign();
        var rules = BattlePanelFixture.Rules([]).Replace("armors:\n", "armors:\n  - {type: STR_HULL, corpseBattle: [STR_BROKEN], loftempsSet: [0], spriteSheet: SMOKE.PCK, drawingRoutine: 4}\n", StringComparison.Ordinal) + """

            units:
              - {type: STR_TANK, race: STR_TANK, rank: STR_TANK, armor: STR_HULL, stats: {tu: 50, health: 30, stamina: 50}, standHeight: 16, kneelHeight: 16}
            """;
        Write("standard/xcom1/Ruleset/battle.rul", fault == "a picture of the panel" ? rules.Replace("type: Touch,", "type: Untouched,", StringComparison.Ordinal) : rules);
        var root = Path.Combine(Data, "standard", "xcom1");
        BattlePanelFixture.WriteImages(root, []);
        File.WriteAllBytes(Path.Combine(root, "GEODATA", "LOFTEMPS.DAT"), new byte[32 * 8]);
        // One object, which no tile has: loadMapResources reads every data set of the battle.
        File.WriteAllBytes(Path.Combine(root, "TERRAIN", "YARD.MCD"), new byte[62]);
        if (fault != "the terrain's PCK") File.WriteAllBytes(Path.Combine(root, "TERRAIN", "YARD.PCK"), [0, 255]);
        if (fault != "the terrain's TAB") File.WriteAllBytes(Path.Combine(root, "TERRAIN", "YARD.TAB"), [0, 0]);
    }

    private void WriteBattleSave(GameApplication game, int tanks = 1) =>
        WriteSave(game, "battle.sav", "Battle", snapshot => snapshot with
        {
            Battle = new BattleSnapshot(10, 10, 1, "STR_UFO_CRASH_RECOVERY")
            {
                Turn = 5,
                MapDataSets = ["YARD"],
                Units = [.. Enumerable.Range(0, tanks).Select(static index => new BattleUnitSnapshot(1_000_001 + index, "STR_TANK", "STR_HULL", BattleFaction.Player) { Position = new(3 + 2 * index, 3, 0), Controller = BattleController.Human(0) })],
            },
        });

    /// <summary>LoadGameState::think has the battlescape and its terrain's sprites in its try: what a mod lacks there fails the load, not the game.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("a picture of the panel")]
    [InlineData("the terrain's PCK")]
    [InlineData("the terrain's TAB")]
    public void ABattleThatCannotBeShownFailsTheLoadAndTheGameGoesOnFromTheMainMenu(string? fault)
    {
        InstallBattle(fault);
        var game = Open();
        RunToMenu();
        WriteSave(game, "plain.sav", "Plain");
        WriteBattleSave(game);
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        Cycle();
        var session = game.Session!;
        game.App.Compositor.Push(new LoadGameState(game.App.Context, game, OptionsOrigin.Geoscape, "battle.sav", game.App.Compositor.Top!.Palette));
        for (var pass = 0; pass < 12; pass++) Cycle();
        AssertClosed(session);
        if (fault is null)
        {
            Assert.IsType<BattlescapeState>(game.App.Compositor.Top);
            Assert.Equal("Battle", game.Session!.Campaign.Identity.Name);
            return;
        }

        var error = Assert.IsType<ErrorMessageState>(game.App.Compositor.Top);
        Assert.StartsWith("STR_LOAD_UNSUCCESSFUL", error.Message.Content, StringComparison.Ordinal);
        Assert.Contains(Log, static line => line.StartsWith("[ERROR]\tThe save could not be shown: ", StringComparison.Ordinal));
        Assert.Null(game.Session);
        Settle();
        Cycle(Key(13));
        Assert.Equal((320, 200), (game.App.Context.BaseWidth, game.App.Context.BaseHeight));
        Assert.IsType<MainMenuState>(Assert.Single(game.App.Compositor.States));
        Assert.Null(game.LoadCampaign("plain.sav"));
        Cycle();
        Assert.Equal("Plain", game.Session!.Campaign.Identity.Name);
    }

    /// <summary>A quick save while the aliens' turn is shown has X-COM's new turn, in which <c>autoCombatEachTurn</c> has ended the option: a load must not play it by the AI (ADR 0056).</summary>
    [Fact]
    public void ASaveOfABattleTakesWhatTheRulesDidToAutoCombatBeforeItIsShown()
    {
        InstallBattle();
        var game = Open();
        RunToMenu();
        WriteBattleSave(game);
        Assert.Null(game.LoadCampaign("battle.sav"));
        for (var pass = 0; pass < 12; pass++) Cycle();
        Assert.IsType<BattlescapeState>(game.App.Compositor.Top);
        game.App.Context.Ui.SetAutoCombat(true);
        Assert.True(game.App.Options.GetBool("autoCombat"));
        game.Session!.Client.BattleContext!.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new AutoCombatChanged(0, false)]));
        Assert.Null(game.SaveCampaign(new SaveRequest(SaveKind.Quick)));
        Assert.Equal((false, false), (game.App.Context.Ui.AutoCombat, game.App.Options.GetBool("autoCombat")));
    }

    public enum StepEnd { GoesOn, EndsTheBattle, Fails }

    /// <summary>The reference saves and loads between two steps of X-COM's AI: a key pressed during one waits for its end, also where the battle is over then or the rules threw (the branch audit's G-M2).</summary>
    [Theory]
    [InlineData(StepEnd.GoesOn, false)]
    [InlineData(StepEnd.GoesOn, true)]
    [InlineData(StepEnd.EndsTheBattle, false)]
    [InlineData(StepEnd.Fails, false)]
    [InlineData(StepEnd.Fails, true)]
    public void AQuickSaveOrLoadDuringAStepOfTheAiHappensAfterIt(StepEnd end, bool load)
    {
        InstallBattle();
        var game = Open();
        RunToMenu();
        // The step of a tank that is alone ends the turn, and without an alien the battle.
        WriteBattleSave(game, tanks: end == StepEnd.EndsTheBattle ? 1 : 2);
        Assert.Null(game.LoadCampaign("battle.sav"));
        for (var pass = 0; pass < 12; pass++) Cycle();
        var screen = Assert.IsType<BattlescapeState>(game.App.Compositor.Top);
        Assert.Null(game.SaveCampaign(new SaveRequest(SaveKind.Quick)));
        var file = Path.Combine(User, "xcom1", "_quick_.asav");
        if (!load) File.Delete(file);
        var session = game.Session!;
        var decider = new Decides(end == StepEnd.Fails);
        Battle(session.Campaign)!.AiDecider = decider;
        var scheduler = new ManualSessionScheduler();
        session.Host.Scheduler = scheduler;
        Assert.False(game.SaveWaits);
        game.App.Context.Ui.SetAutoCombat(true);
        for (var pass = 0; pass < 50 && !session.Host.Busy; pass++) Cycle();
        Assert.IsType<PlayAutoCombat>(session.Host.Running);
        Cycle(Key(load ? 0x40000042 : 0x4000003Eu));
        Settle();
        var waited = (game.SaveWaits, game.App.Compositor.Top is LoadGameState, game.App.Compositor.Top is SaveGameState, game.Session, File.Exists(file));
        // Before anything is asserted: the end of the game waits for a command that still runs, which would hang a test that failed.
        Assert.True(scheduler.RunNext());
        Assert.Equal((true, load, !load, session, load), waited);
        Assert.Equal(1, decider.Thinks);
        Assert.Equal(end == StepEnd.EndsTheBattle, session.Campaign.GetQuery<IBattleOutcomeQuery>()!.OutcomePending());
        _now += 50;
        Cycle();
        Assert.False(session.Host.Busy);
        Assert.Equal(load, !ReferenceEquals(session, game.Session));
        Assert.DoesNotContain(Log, static line => line.StartsWith("[ERROR]\t", StringComparison.Ordinal) && line.Contains(SessionReasons.CommandRunning, StringComparison.Ordinal));
        if (load) return;
        // A battle that is over, or that the rules have given up, is not saved, as at any other time, and that is told.
        Assert.Equal(end == StepEnd.GoesOn, File.Exists(file));
        if (end == StepEnd.GoesOn) Assert.Same(screen, game.App.Compositor.Top);
        else Assert.Contains(end == StepEnd.Fails ? "after an internal error" : "over", Assert.IsType<ErrorMessageState>(game.App.Compositor.Top).Message.Content, StringComparison.Ordinal);
    }

    /// <summary>Another player's end of the turn runs through the aliens' turn, in which both are refused (ADR 0054), as is any other command.</summary>
    [Fact]
    public void ASaveDoesNotWaitForAnotherCommand()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        Assert.False(game.SaveWaits);
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        Cycle();
        var scheduler = new ManualSessionScheduler();
        var host = game.Session!.Host;
        host.Scheduler = scheduler;
        using var other = host.Attach(new PlayerId(2));
        other.Submit(new Background());
        Assert.Equal((true, false), (host.Busy, game.SaveWaits));
        scheduler.RunNext();
        host.Pump(TimeSpan.Zero);
        Assert.Null(host.Running);
    }

    /// <summary>An AI that leaves its unit where it is, or throws.</summary>
    private sealed class Decides(bool throws) : IBattleAiDecider
    {
        public int Thinks { get; private set; }

        public void Think(BattleState battle, BattleAiAction action)
        {
            Thinks++;
            if (throws) throw new InvalidOperationException("The AI failed.");
            action.Type = BattleActionType.None;
            action.Target = action.Actor.RequiredPosition;
        }
    }

    /// <summary>The same at the end of <c>--campaign-sdl</c>, whose last save comes before the options are written.</summary>
    [Fact]
    public void TheCampaignCommandWritesTheOptionsAfterTheSaveThatChangesThem()
    {
        InstallBattle();
        var game = Open();
        RunToMenu();
        WriteBattleSave(game);
        using var extensions = ManagedExtensionHost.LoadFromDirectory(Path.Combine(_root, "extensions"), new DiagnosticCollector(), cancellationToken: TestContext.Current.CancellationToken);
        using var session = GameSession.Load(game.Content!, extensions, _log, SaveSlot.At(Path.Combine(User, "xcom1", "battle.sav"), game.Content!, _log));
        session.Show(game.App);
        for (var pass = 0; pass < 12; pass++) Cycle();
        Assert.IsType<BattlescapeState>(game.App.Compositor.Top);
        var code = CampaignSdlCommand.Play(game.App, session, AppUserFolder.Resolve(User)!, _log, () =>
        {
            game.App.Context.Ui.SetAutoCombat(true);
            session.Client.BattleContext!.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new AutoCombatChanged(0, false)]));
            return 0;
        });
        Assert.Equal((0, false, false), (code, game.App.Options.GetBool("autoCombat"), Saved.Load().GetBool("autoCombat")));
    }

    /// <summary>An exception out of the save's finish of a battle ends the command, but not before the options are written.</summary>
    [Fact]
    public void TheCampaignCommandWritesTheOptionsAlsoWhenTheSaveThrows()
    {
        InstallBattle();
        var game = Open();
        RunToMenu();
        WriteBattleSave(game);
        using var extensions = ManagedExtensionHost.LoadFromDirectory(Path.Combine(_root, "extensions"), new DiagnosticCollector(), cancellationToken: TestContext.Current.CancellationToken);
        using var session = GameSession.Load(game.Content!, extensions, _log, SaveSlot.At(Path.Combine(User, "xcom1", "battle.sav"), game.Content!, _log));
        session.Show(game.App);
        Assert.Throws<ObjectDisposedException>(() => CampaignSdlCommand.Play(game.App, session, AppUserFolder.Resolve(User)!, _log, () =>
        {
            game.App.Context.Ui.SetAutoCombat(true);
            // A closed session's save throws what no save's failure does.
            session.Dispose();
            return 0;
        }));
        Assert.True(Saved.Load().GetBool("autoCombat"));
    }

    [Fact]
    public void AnEndedCampaignIsRefusedByNameAndTheOpenOneGoesOn()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        WriteSave(game, "won.sav", "Won", static snapshot => snapshot with { Ending = 1 });
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        Cycle();
        var (session, content, states) = (game.Session!, game.Content, game.App.Compositor.States.ToArray());
        Assert.Equal(new LoadFailure(GameApplication.EndedCode, Unsupported: true), game.LoadCampaign("won.sav"));
        AssertUntouched(game, session, content, states);
    }

    [Fact]
    public void ALoadReplacesTheOpenCampaignUnlessItsAiIsRunning()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        WriteSave(game, "a.sav", "Alpha");
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        Cycle();
        var (session, content, states) = (game.Session!, game.Content, game.App.Compositor.States.ToArray());
        using (var release = new ManualResetEventSlim(false))
        {
            session.Host.Scheduler = new HeldScheduler(release);
            using var other = session.Host.Attach(new PlayerId(2));
            other.Submit(new Background());
            Assert.Contains(SessionReasons.CommandRunning, game.LoadCampaign("a.sav")!.Message, StringComparison.Ordinal);
            release.Set();
            session.Host.WaitForRun();
        }
        AssertUntouched(game, session, content, states);
        Assert.Null(game.LoadCampaign("a.sav"));
        AssertClosed(session);
        Assert.Equal("Alpha", game.Session!.Campaign.Identity.Name);
        Assert.NotNull(game.App.HostStep);
    }

    [Fact]
    public void ASaveWhoseModsAreNotActiveIsLoadedAfterTheQuestionWithTheActiveOnes()
    {
        InstallCampaign();
        var game = Open();
        var menu = RunToMenu();
        var path = WriteSave(game, "a.sav", "Alpha", static snapshot => snapshot with
        {
            Identity = snapshot.Identity with { ActiveMods = ["xcom1", "gone"] },
            // What the mod left in the campaign goes with it.
            Bases = [snapshot.Bases[0] with { Items = new Dictionary<string, int>(snapshot.Bases[0].Items) { ["GONE_ITEM"] = 3 } }],
        });
        Settle();
        Click(menu.Load);
        Settle();
        var list = Assert.IsType<ListLoadState>(game.App.Compositor.Top);
        ClickAt(60, list.List.GetRowY(0) + 2);
        Settle();
        Assert.IsType<ConfirmLoadState>(game.App.Compositor.Top);
        Assert.Null(game.Session);
        Cycle(Key(13));
        Settle();
        Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States));
        Assert.Equal(["xcom1"], game.Session!.Campaign.Identity.ActiveMods);
        Assert.DoesNotContain("GONE_ITEM", game.Session.Campaign.Capture().Bases[0].Items.Keys);
        Assert.Contains(Log, static line => line.Contains(OxceSaveAdapter.MissingRuleCode, StringComparison.Ordinal) && line.Contains("item GONE_ITEM", StringComparison.Ordinal));
        Assert.Contains(Log, static line => line.Contains(OxceSaveAdapter.InactiveModsCode, StringComparison.Ordinal) && line.Contains("gone", StringComparison.Ordinal));
        Assert.Contains("gone", File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void ALoadedCampaignPlaysWithTheOptionsAsTheyAreNow()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        WriteSave(game, "a.sav", "Alpha");
        var strafe = !game.App.Options.GetBool("strafe");
        game.App.ApplyOptions(game.App.Options.With("strafe", strafe ? "true" : "false"));
        Assert.Null(game.LoadCampaign("a.sav"));
        Assert.Equal((strafe, strafe), (game.Content!.Options.GetBool("strafe"), game.Session!.Campaign.UserOptions!.GetBool("strafe")));
    }

    [Theory]
    [InlineData(0, false, true, false, false, 0)]
    [InlineData(0, false, true, true, true, 0)]
    [InlineData(0, false, false, false, true, 0)]
    [InlineData(0, false, true, true, false, 1)]
    [InlineData(0, false, false, false, false, 1)]
    [InlineData(0, true, true, true, true, 1)]
    [InlineData(2, false, true, false, false, 2)]
    public void AnUnattendedRunFailsWhenTheCampaignOrTheSaveWasNotReached(int host, bool failed, bool campaign, bool loading, bool loaded, int expected) =>
        Assert.Equal(expected, GameCommand.SmokeResult(host, failed, campaign, loading, loaded));

    /// <summary>An unattended run takes Enter through what follows a battle; the debriefing and the windows after it stopped it for as long as it did not know them (the branch audit's X-M1).</summary>
    [Fact]
    public void AnUnattendedRunClosesWhatFollowsABattleAndNamesWhatStoppedIt()
    {
        foreach (var type in new[] { typeof(DebriefingState), typeof(CannotReequipState), typeof(PromotionsState), typeof(CommendationState), typeof(CommendationLateState), typeof(InfoboxState), typeof(InfoboxOKState) })
            Assert.True(GameCommand.SmokeClosesAfterBattle((ScreenState)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type)), type.Name);
        InstallCampaign();
        var game = Open();
        RunToMenu();
        Assert.Equal(nameof(MainMenuState), GameCommand.SmokeTop(game.App.Compositor.Top!));
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        Cycle();
        // The geoscape is what the run ends at.
        Assert.False(GameCommand.SmokeClosesAfterBattle(game.App.Compositor.Top!));
        Assert.Equal("LegacyLoopState with GeoscapeClient", GameCommand.SmokeTop(game.App.Compositor.Top!));
        game.App.Compositor.Push(ErrorMessageState.ForMenu(game.App.Context, "BROKEN", game.App.Compositor.Top!.Palette, OptionsOrigin.Geoscape));
        Assert.False(GameCommand.SmokeClosesAfterBattle(game.App.Compositor.Top!));
        Assert.Equal("ErrorMessageState \"BROKEN\"", GameCommand.SmokeTop(game.App.Compositor.Top!));
    }

    /// <summary>The menus have one limit for all of them; a battle has it anew whenever it shows something or its host is further, also where the clock wraps.</summary>
    [Fact]
    public void AnUnattendedRunEndsWhenItMakesNoProgress()
    {
        const uint start = uint.MaxValue - 100_000;
        static uint At(int seconds) => unchecked(start + (uint)(seconds * 1000));
        var limit = new GameCommand.SmokeLimit(start);
        Assert.False(limit.IsOver(At(199), null, null));
        Assert.True(limit.IsOver(At(200), null, null));
        limit = new(start);
        Assert.False(limit.IsOver(At(150), 4, null));
        Assert.False(limit.IsOver(At(349), 4, null));
        Assert.True(limit.IsOver(At(350), 4, null));
        Assert.False(limit.IsOver(At(351), 5, null));
        for (var percent = 0; percent < 5; percent++) Assert.False(limit.IsOver(At(500 + percent * 199), 5, new BattleAiProgress(BattleFaction.Hostile, -1, -1) { Percent = percent }));
        // Windows over the battle that come and go are none.
        Assert.False(limit.IsOver(At(1400), null, null));
        Assert.False(limit.IsOver(At(1450), 5, new BattleAiProgress(BattleFaction.Hostile, -1, -1) { Percent = 4 }));
        Assert.True(limit.IsOver(At(1496), null, null));
    }

    [Fact]
    public void AModIsActiveWhenItIsSwitchedOnInTheWholeList()
    {
        Install();
        Install(master: "xcom2", game: "TFTD");
        foreach (var (id, master) in new[] { ("foreign", "xcom2"), ("off", "xcom1") })
        {
            Directory.CreateDirectory(Path.Combine(User, "mods", id));
            File.WriteAllText(Path.Combine(User, "mods", id, "metadata.yml"), $"id: {id}\nname: {id}\nmaster: {master}\n");
            // A folder with its metadata alone is no mod.
            File.WriteAllText(Path.Combine(User, "mods", id, "readme.txt"), "text");
        }
        Saved.Save(UserOptions.Defaults, [new UserModEntry("xcom1", true), new UserModEntry("foreign", true), new UserModEntry("off", false)]);
        var game = Open();
        RunToMenu();
        Assert.Equal(["xcom1"], game.Content!.ActiveMods);
        Assert.True(game.IsModActive("xcom1"));
        Assert.True(game.IsModActive("foreign"));
        Assert.False(game.IsModActive("off"));
        Assert.False(game.IsModActive("gone"));
        Assert.False(game.IsModActive("XCOM1"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCommandLinesFileIsReadOutsideTheSavesFolderAndNothingIsWrittenThere(bool whole)
    {
        InstallCampaign();
        var first = Open();
        RunToMenu();
        var written = WriteSave(first, "a.sav", "Alpha");
        first.Close();
        var outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(outside);
        var file = Path.Combine(outside, "given.sav");
        File.Move(written, file);
        var bytes = File.ReadAllBytes(file);

        // The master's folder is <root>/user/xcom1.
        var game = Open("-load", whole ? file : "../../outside/given.sav");
        RunUntil(static top => top is LegacyLoopState);
        Assert.Equal("Alpha", game.Session!.Campaign.Identity.Name);
        Settle();
        // Nothing has a path but the load: the saves go to the master's folder.
        Cycle(Key(0x4000003E)); // F5
        Settle();
        Assert.ThrowsAny<ArgumentException>(() => game.Saves!.Delete("../../outside/given.sav"));
        Assert.ThrowsAny<ArgumentException>(() => game.Saves!.Exists("../../outside/given.sav"));
        game.Close();
        Assert.Equal([file], Directory.GetFileSystemEntries(outside));
        Assert.Equal(bytes, File.ReadAllBytes(file));
        Assert.Equal(["_quick_.asav"], SaveFiles());
    }

    [Fact]
    public void ContinueOpensTheLatestSave()
    {
        InstallCampaign();
        var first = Open();
        RunToMenu();
        File.SetLastWriteTimeUtc(WriteSave(first, "new.sav", "New"), new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(WriteSave(first, "old.sav", "Old"), new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        first.Close();
        var game = Open("-continue");
        RunUntil(static top => top is LegacyLoopState);
        Assert.Equal("New", game.Session!.Campaign.Identity.Name);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void ALoadTakesTheSavesRandomStateUnlessTheOptionAsksForANewOneOutsideIronman(bool option, bool ironman, bool fresh)
    {
        InstallCampaign();
        var game = Open(static () => 77, "-newSeedOnLoad", option ? "true" : "false");
        RunToMenu();
        WriteSave(game, "a.sav", "Alpha", snapshot => snapshot with { RandomState = 5, Identity = snapshot.Identity with { Ironman = ironman } });
        Assert.Null(game.LoadCampaign("a.sav"));
        Assert.Equal(fresh ? 77UL : 5UL, game.Session!.Campaign.Capture().RandomState);
    }

    [Fact]
    public void ASaveWithoutARandomStateTakesANewSeed()
    {
        InstallCampaign();
        var game = Open(static () => 77);
        RunToMenu();
        var path = WriteSave(game, "a.sav", "Alpha");
        var lines = File.ReadAllLines(path);
        var kept = lines.Where(static line => !line.StartsWith("rng:", StringComparison.Ordinal)).ToArray();
        Assert.Equal(lines.Length - 1, kept.Length);
        File.WriteAllLines(path, kept);
        Assert.Null(game.LoadCampaign("a.sav"));
        Assert.Equal(77UL, game.Session!.Campaign.Capture().RandomState);
    }

    /// <summary>The scripts of the battle's drawing are made with the content, over the tag table that its campaigns get, and what they leave out or what fails is in the game's log (ADR 0055).</summary>
    [Fact]
    public void TheBattlesPresentationScriptsShareTheCampaignsTagsAndWriteToTheLog()
    {
        InstallCampaign("extended:\n  scripts:\n    selectUnitSprite:\n      - new: unknown\n        offset: 1\n        code: |\n          var int r; unit.reduceByBravery r; return r;\n");
        var game = Open();
        RunToMenu();
        var content = game.Content!;
        var scripts = Assert.IsType<BattlePresentationScripts>(content.BattleScripts);
        Assert.Same(content.ScriptTags, scripts.Tags);
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        Assert.Same(scripts.Tags, game.Session!.Campaign.ScriptTags);
        Assert.Single(Log, static line => line.StartsWith("[WARN]\tThe global selectUnitSprite script 'unknown' at offset ", StringComparison.Ordinal) && line.EndsWith("BattleUnit.reduceByBravery is not known to the client.", StringComparison.Ordinal));
        // A restart loads the content anew, and its scripts with it.
        game.Restart();
        RunToMenu();
        Assert.NotSame(scripts, game.Content!.BattleScripts);
        Assert.Same(game.Content.ScriptTags, Assert.IsType<BattlePresentationScripts>(game.Content.BattleScripts).Tags);
    }

    [Fact]
    public void ARestartClosesTheCampaign()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        var tags = game.Session!.Campaign.ScriptTags;
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        Assert.Same(tags, game.Session!.Campaign.ScriptTags);
        var session = game.Session!;
        game.Restart();
        Assert.Null(game.Session);
        AssertClosed(session);
        Assert.Null(game.App.HostStep);
        RunToMenu();
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        Assert.NotSame(tags, game.Session!.Campaign.ScriptTags);
    }

    [Fact]
    public void TheOptionsAreSavedToTheFileAndCancelTakesTheSavedOnes()
    {
        Install();
        var game = Open();
        RunToMenu();
        game.Options.Begin();
        game.Options.Set("strafe", "true");
        game.Options.Set("geoscapeScale", "1");
        Assert.False(Saved.Load().GetBool("strafe"));
        Assert.Equal(OptionsOutcome.Applied, game.Options.Apply(OptionsOrigin.Menu));
        Assert.Equal((true, true, 480), (Saved.Load().GetBool("strafe"), game.App.Options.GetBool("strafe"), game.App.Context.BaseWidth));

        game.Options.Begin();
        game.Options.Set("strafe", "false");
        game.Options.Cancel(OptionsOrigin.Menu);
        Assert.Equal((true, true), (Saved.Load().GetBool("strafe"), game.App.Options.GetBool("strafe")));
    }

    [Fact]
    public void TheDisplayModesAreTheHostsAndNoneIsLogged()
    {
        Install();
        var game = Open();
        RunToMenu();
        Assert.Empty(game.GetDisplayModes());
        Assert.Contains("[WARN]\tCouldn't get display resolutions", Log);
        game.App.DisplayModes = static () => [(800, 600)];
        Assert.Equal((800, 600), Assert.Single(game.GetDisplayModes()));
    }

    [Theory]
    [InlineData(null, "", false)]
    [InlineData("", "-master xcom1", false)]
    [InlineData("folder", "", true)]
    [InlineData(null, "-master xcom1 -user folder", true)]
    public void AnUnattendedRunNeedsAUserFolderOfItsOwn(string? userFolder, string arguments, bool runs)
    {
        Assert.Equal(runs, GameCommand.HasSmokeFolder(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries), userFolder, _console));
        Assert.Equal(runs, _console.ToString().Length == 0);
    }

    // The program itself. Without the check these would change nothing of the player's either: the first prints the help, the second finds no installation.
    [Theory]
    [InlineData("--sdl-menu-smoke", "-help")]
    [InlineData("--campaign-sdl-smoke", "no-such-installation", "xcom1", "-")]
    public async Task BothUnattendedRunsOfTheProgramRefuseToStartWithoutAUserFolder(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "Oxce.App.dll"), .. arguments])
        {
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            WorkingDirectory = _root,
        };
        start.Environment["SDL_VIDEODRIVER"] = "dummy";
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = await process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.Contains("needs a user folder of its own", error, StringComparison.Ordinal);
        Assert.Equal((2, ""), (process.ExitCode, await output));
    }

    [Fact]
    public void TheModListIsTheLastStartsAndTheListItStoresIsLoadedByTheRestart()
    {
        Install();
        foreach (var (id, metadata) in new[]
                 {
                     ("addon", "master: xcom1\nauthor: someone\nrequiredMasterModVersion: \"99.0\"\n"),
                     ("future", "requiredExtendedVersion: \"99.0\"\n"),
                 })
        {
            Directory.CreateDirectory(Path.Combine(User, "mods", id));
            File.WriteAllText(Path.Combine(User, "mods", id, "metadata.yml"), $"id: {id}\nname: {id}\n{metadata}");
            File.WriteAllText(Path.Combine(User, "mods", id, "readme.txt"), "text");
        }
        var game = Open();
        RunToMenu();
        var mods = game.GetMods();
        Assert.Equal("Extended", mods.Engine);
        var addon = mods.Mods["addon"];
        Assert.Equal(("someone", "xcom1", "99.0", true), (addon.Author, addon.Master, addon.RequiredMasterVersion, addon.EngineOk));
        Assert.False(addon.IsParentMasterOk("xcom1"));
        Assert.True(mods.Mods["xcom1"].IsMaster);
        Assert.False(mods.Mods["future"].EngineOk);
        Assert.Equal(Saved.LoadMods(), mods.List);
        Assert.DoesNotContain(mods.List, static mod => mod.Id == "addon" && mod.Active);

        UserModEntry[] list = [.. mods.List.Where(static mod => mod.Id == "addon").Select(static mod => mod with { Active = true }), .. mods.List.Where(static mod => mod.Id != "addon")];
        game.SaveMods(list);
        Assert.Equal(list, Saved.LoadMods());
        game.Restart();
        RunToMenu();
        Assert.True(game.IsModActive("addon"));
        Assert.Contains("addon", game.Content!.ActiveMods);
        // The restart's repair puts the masters first again (Options::refreshMods).
        Assert.Equal([new("xcom1", true), new("addon", true), new("future", false)], game.GetMods().List);
    }

    [Fact]
    public void TheMenusAreHeardWithTheGamesSoundsAndARestartOpensTheDeviceAgain()
    {
        Install("constants:\n  buttonPress: 4\n  windowPopup: [2, 2, 2]\n  ufoFire: 3\n");
        InstallSounds();
        var game = Open("-audioSampleRate", "44100", "-backgroundMute", "true", "-StereoSound", "false", "-portOriginalSampleSpeed", "true", "-soundVolume", "42", "-uiVolume", "84", "-musicVolume", "128");
        Assert.False(game.Mute);
        var device = Assert.Single(_devices).Device;
        Assert.Equal(44100, _devices[0].Options.GetInt("audioSampleRate"));
        // StartState::init's Sound::stop and Music::stop, before there is anything to hear.
        Assert.Equal([new AudioCue(AudioCueKind.Stop, "", 0, null, 0, AudioCueOutcome.Played), new AudioCue(AudioCueKind.Stop, "", 0, AudioBus.Music, 0, AudioCueOutcome.Played)], game.Audio.Cues);
        var menu = RunToMenu();
        Settle();
        // One popup, though more than one pass was made since the window opened; it was read with the content, so it was heard at once.
        Assert.Equal(new AudioCue(AudioCueKind.Sound, "GEO.CAT", 2, AudioBus.UserInterface, 0, AudioCueOutcome.Played), Assert.Single(game.Audio.Cues.Skip(2)));
        Click(menu.Options);
        Settle();
        // The options' window opens without a popup.
        Assert.Equal([2, 4], game.Audio.Cues.Skip(2).Select(static cue => cue.Index));
        Assert.All(game.Audio.Cues, static cue => Assert.Equal(AudioCueOutcome.Played, cue.Outcome));
        Assert.Equal([(short)SoundLibraryTests.Ufo(2), (short)SoundLibraryTests.Ufo(4)], device.Played.Select(static played => played.FirstSample));
        Assert.Equal((false, RuntimeSoundFormat.Version10), (game.Audio.Stereo, game.Audio.SoundFormat));
        Assert.All(device.Played, static played => Assert.True(played.Options.OriginalSpeed));

        // The loop starts a sound that had to be loaded.
        game.Audio.Play("GEO.CAT", 9);
        Cycle();
        Assert.Equal(AudioCueOutcome.Loading, game.Audio.Cues[^1].Outcome);
        _soundLoads.Run();
        Cycle();
        Assert.Equal(AudioCueOutcome.Played, game.Audio.Cues[^1].Outcome);

        (double, double, double) Gains() => (128 * device.Gains[AudioBus.Effects], 128 * device.Gains[AudioBus.UserInterface], 128 * device.Gains[AudioBus.Music]);
        Assert.Equal((15, 48, 128), Gains());
        Cycle(GameInputEvent.Simple(GameInputEventKind.FocusLost, 0, 1));
        Assert.Equal((0, 0, 0), Gains());
        Cycle(GameInputEvent.Simple(GameInputEventKind.FocusGained, 0, 1));
        Assert.Equal((15, 48, 128), Gains());

        game.App.ApplyOptions(game.App.Options.With("audioSampleRate", "22050").With("StereoSound", "true").With("portOriginalSampleSpeed", "false"));
        Assert.Equal((true, false), (game.Audio.Stereo, game.Audio.OriginalSpeed));
        game.Restart();
        Assert.Equal(RuntimeSoundFormat.Automatic, game.Audio.SoundFormat);
        Cycle();
        Assert.Equal((2, true, 22050), (_devices.Count, device.Disposed, _devices[1].Options.GetInt("audioSampleRate")));
        Assert.Equal(AudioCueKind.Stop, game.Audio.Cues[^1].Kind);
        device = _devices[1].Device;
        Assert.Equal((15, 48, 128), Gains());
        RunToMenu();
        Settle();
        Assert.Equal(((short)SoundLibraryTests.Ufo(2), false), (Assert.Single(device.Played).FirstSample, device.Played[0].Options.OriginalSpeed));
        game.Close();
        Assert.True(device.Disposed);
    }

    [Fact]
    public void TheMainMenuPlaysItsInterfacesMusicAndAgainAfterARestart()
    {
        InstallStory();
        var game = Open();
        for (var start = 0; start < 2; start++)
        {
            if (start != 0) game.Restart();
            RunToMenu();
            _soundLoads.Run();
            Cycle();
            Assert.Equal([new AudioCue(AudioCueKind.Track, "GMSTORY", 0, AudioBus.Music, 0, AudioCueOutcome.Played, "GMSTORY")], game.Audio.Cues.Where(static cue => cue.Kind == AudioCueKind.Track).Skip(start));
            Assert.Single(_devices[start].Device.Streams);
        }
    }

    /// <summary>SelectMusicTrackState by its key over a campaign of the application: the clock stands under it and runs on after it, and the choice stays.</summary>
    [Fact]
    public void TheKeyOfTheMusicLetsThePlayerChooseATrackOfTheCampaignsGlobe()
    {
        InstallCampaign("musics:\n  - type: GMGEO1\n  - type: GMGEO2\n  - type: GMTACTIC\n");
        InstallSounds();
        foreach (var name in new[] { "gmgeo1", "gmgeo2", "gmtactic" }) WriteTrack(name + ".wav", SoundFileCodecTests.Wave(1, 2, 3));
        var game = Open();
        RunToMenu();
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        Cycle();
        Place(game);
        Settle();
        Hear();
        var playing = game.Audio.CurrentTrack;
        Assert.StartsWith("GMGEO", playing, StringComparison.Ordinal);
        var campaign = game.Session!.Campaign;

        var window = OpenTracks();
        Assert.Equal(["GMGEO1", "GMGEO2"], window.Tracks);
        Assert.Equal(window.Tracks.Select(track => track == playing), window.Tracks.Select((_, row) => window.List.Cell(row, 0).Color == window.List.SecondaryColor));
        var time = campaign.QueryOverview().Time;
        Settle();
        Assert.Equal(time, campaign.QueryOverview().Time);

        var chosen = window.Tracks.Single(track => track != playing);
        ClickAt(window.List.X + 20, window.List.GetRowY(window.Tracks.ToList().IndexOf(chosen)) + 3);
        Hear();
        Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States));
        Assert.Equal((chosen, AudioCueKind.LoopedTrack, AudioCueOutcome.Played), Last());
        var asked = AskedMusic();
        Settle();
        Assert.NotEqual(time, campaign.QueryOverview().Time);

        // The globe is on top again and asks for its own music, which leaves the choice.
        Click(OpenTracks().Cancel);
        Settle();
        Hear();
        Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States));
        Assert.Equal((chosen, asked), (game.Audio.CurrentTrack, AskedMusic()));

        int AskedMusic() => game.Audio.Cues.Count(static cue => cue.Bus == AudioBus.Music);

        void Hear()
        {
            _soundLoads.Run();
            Cycle();
        }

        (string, AudioCueKind, AudioCueOutcome) Last()
        {
            var cue = game.Audio.Cues.Last(static cue => cue.Bus == AudioBus.Music);
            return (game.Audio.CurrentTrack, cue.Kind, cue.Outcome);
        }

        SelectMusicTrackState OpenTracks()
        {
            Cycle(Key(unchecked((uint)game.App.Context.Keys["keySelectMusicTrack"])));
            Settle();
            return Assert.IsType<SelectMusicTrackState>(game.App.Compositor.Top);
        }
    }

    [Theory]
    [InlineData("0", RuntimeMusicFormat.Flac)]
    [InlineData("5", RuntimeMusicFormat.Wave)]
    public void TheGameOpensTheFileOfThePreferredMusicFormat(string preferred, RuntimeMusicFormat format)
    {
        InstallStory();
        var flac = new FlacTestFile();
        WriteTrack("gmstory.flac", [.. flac.Head(), .. flac.Frame(flac.Samples(192, 1), [new(1), new(1)])]);
        var game = Open("-preferredMusic", preferred);
        RunToMenu();
        bool Lacks(string name) => CampaignComposition.LacksMusic(game.Audio, game.Content!.Content.Presentation, game.App.Options, name);
        Assert.True(Lacks("GMSTORY"));
        Assert.False(Lacks("GMGEO"));
        Assert.EndsWith("; music: none; empty music buffers: 0", Describe(game), StringComparison.Ordinal);
        _soundLoads.Run();
        Cycle();
        Assert.Equal(format, game.Audio.MusicFormat);
        Assert.False(Lacks("GMSTORY"));
        Assert.EndsWith($"; music asked for: GMSTORY; music: GMSTORY, playing as {format}; empty music buffers: 0", Describe(game), StringComparison.Ordinal);
        game.Audio.StopMusic();
        Assert.True(Lacks("GMSTORY"));
        Assert.EndsWith("; music: GMSTORY, not playing; empty music buffers: 0", Describe(game), StringComparison.Ordinal);
    }

    [Fact]
    public void ATrackThatIsPassedOverOrDamagedReachesTheLog()
    {
        InstallStory();
        WriteTrack("gmstory.mod", "a module"u8.ToArray());
        WriteTrack("gmstory.ogg", "no sound"u8.ToArray());
        var game = Open();
        RunToMenu();
        _soundLoads.Run();
        Cycle();
        Assert.Equal(RuntimeMusicFormat.Wave, game.Audio.MusicFormat);
        // The first is told by the load, the second by the library when the track is opened.
        Assert.Contains(Log, static line => line.Contains("'SOUND/gmstory.mod' is passed over", StringComparison.Ordinal));
        Assert.Contains(Log, static line => line.Contains("'sound/gmstory.ogg') cannot be played", StringComparison.Ordinal));
    }

    /// <summary>MIDI music plays with the font of the player's folder that the option names, and without one it is told once and is nothing that an unattended run would miss.</summary>
    [Theory]
    [InlineData(true, "gmstory.mid")]
    [InlineData(false, "gmstory.mid")]
    // It is MIDI by its first bytes.
    [InlineData(true, "gmstory.ogg")]
    [InlineData(false, "gmstory.ogg")]
    public void MidiMusicPlaysWithTheSoundFontOfTheUsersFolder(bool there, string file)
    {
        InstallStory();
        File.Delete(Path.Combine(Data, "standard", "xcom1", "SOUND", "gmstory.wav"));
        WriteTrack(file, MidiTestFile.Make([0, 0x90, 69, 127, .. MidiTestFile.End(100)]));
        var game = Open("-portSoundFont", "made.sf2");
        var folder = Directory.CreateDirectory(Path.Combine(User, SoundFontFile.FolderName)).FullName;
        if (there) File.WriteAllBytes(Path.Combine(folder, "made.sf2"), new SoundFontTestFile().ToArray());
        Assert.Equal(there ? ["made.sf2"] : [], game.SoundFonts);
        RunToMenu();
        _soundLoads.Run();
        Cycle();
        var description = Describe(game);
        if (there) Assert.EndsWith($"; music: GMSTORY, playing as Midi with the instruments 'Made font' ({Path.Combine(folder, "made.sf2")}); empty music buffers: 0", description, StringComparison.Ordinal);
        else Assert.EndsWith("; music: none; empty music buffers: 0", description, StringComparison.Ordinal);
        Assert.Equal(there ? 0 : 1, Log.Count(static line => line.Contains("The option portSoundFont names an SF2 file", StringComparison.Ordinal)));
        Assert.False(CampaignComposition.LacksMusic(game.Audio, game.Content!.Content.Presentation, game.App.Options, "GMSTORY"));
        game.Audio.StopMusic();
        Assert.Equal(there, CampaignComposition.LacksMusic(game.Audio, game.Content!.Content.Presentation, game.App.Options, "GMSTORY"));
    }

    /// <summary>A damaged file under MIDI's name is missed by an unattended run also without instruments, as is one that is gone.</summary>
    [Fact]
    public void ADamagedTrackUnderMidisNameIsMissedWithoutInstruments()
    {
        InstallStory();
        File.Delete(Path.Combine(Data, "standard", "xcom1", "SOUND", "gmstory.wav"));
        WriteTrack("gmstory.mid", "no sound"u8.ToArray());
        var game = Open("-portSoundFont", "made.sf2");
        RunToMenu();
        _soundLoads.Run();
        Cycle();
        Assert.True(CampaignComposition.LacksMusic(game.Audio, game.Content!.Content.Presentation, game.App.Options, "GMSTORY"));
        // The tracks are listed by the names that the load has found.
        File.Delete(Path.Combine(Data, "standard", "xcom1", "SOUND", "gmstory.mid"));
        Assert.True(CampaignComposition.LacksMusic(game.Audio, game.Content!.Content.Presentation, game.App.Options, "GMSTORY"));
    }

    /// <summary>Without the option it is the system's instruments that MIDI music plays with.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MidiMusicPlaysWithTheSystemsInstrumentsByDefault(bool there)
    {
        InstallStory();
        File.Delete(Path.Combine(Data, "standard", "xcom1", "SOUND", "gmstory.wav"));
        WriteTrack("gmstory.mid", MidiTestFile.Make([0, 0x90, 69, 127, .. MidiTestFile.End(100)]));
        var path = Path.Combine(_root, "made.dls");
        File.WriteAllBytes(path, new DlsTestFile().ToArray());
        if (there) _systemInstruments = [path];
        var game = Open();
        Assert.Equal(there, game.HasSystemInstruments);
        RunToMenu();
        _soundLoads.Run();
        Cycle();
        Assert.EndsWith(there ? $"; music: GMSTORY, playing as Midi with the instruments 'Made DLS' ({path}); empty music buffers: 0" : "; music: none; empty music buffers: 0", Describe(game), StringComparison.Ordinal);
        Assert.Equal(there ? 0 : 1, Log.Count(static line => line.Contains("The system has none. The option portSoundFont names an SF2 file", StringComparison.Ordinal)));
    }

    /// <summary>What the tests replace is by itself what the system has, for the game and for the unattended runs.</summary>
    [Fact]
    public void TheSystemsInstrumentsAreLookedForWhereNobodyNamesOthers()
    {
        var system = SoundFontFile.FindSystemFiles();
        Install();
        var game = Open();
        RunToMenu();
        Assert.Equal(system, _foundInstruments);
        var library = CampaignComposition.LoadMusic(game.Content!.Content.Presentation, UserOptions.Defaults, User, mute: false, NullDiagnosticSink.Instance)!;
        library.SoundFont!.Load();
        Assert.Contains(library.SoundFont.Path, system.DefaultIfEmpty(""));
    }

    [Fact]
    public void AGameWithoutASoundDeviceLogsTheSameCuesAndLoadsNoSounds()
    {
        Install();
        _noDevice = true;
        var game = OpenLoading();
        Assert.True(game.Mute);
        Assert.True(Assert.IsType<StartState>(game.App.Compositor.Top).StartText.Mute);
        var menu = RunToMenu();
        Settle();
        Click(menu.Options);
        Settle();
        Assert.Equal([AudioCueKind.Stop, AudioCueKind.Stop, AudioCueKind.Sound, AudioCueKind.Sound], game.Audio.Cues.Select(static cue => cue.Kind));
        Assert.Equal(RuntimeInterfaceSounds.Default.ButtonPress, game.Audio.Cues[3].Index);
        Assert.All(game.Audio.Cues, static cue => Assert.Equal(AudioCueOutcome.Muted, cue.Outcome));
        // The fixture has no sound files, which a game with a device tells of.
        Assert.DoesNotContain(Log, static line => line.Contains("GEO.CAT", StringComparison.Ordinal));
        Click(((OptionsBaseState)game.App.Compositor.Top!).Audio);
        Assert.IsType<OptionsNoAudioState>(game.App.Compositor.Top);
    }

    [Fact]
    public void MissingSoundFilesAreToldInTheLogAndTheGameGoesOnInSilence()
    {
        Install();
        var game = Open();
        RunToMenu();
        Settle();
        Assert.Contains("[ERROR]\tOXCE-MOD-0043: GEO.CAT not found: SOUND/SAMPLE.CAT or SOUND/SOUND2.CAT required", Log);
        // Each of the interface's sounds is one line, at the load.
        Assert.Equal(4, Log.Count(static line => line.StartsWith("[WARN]\tOXCE-MOD-0043: Sound ", StringComparison.Ordinal)));
        Assert.Equal(AudioCueOutcome.Missing, game.Audio.Cues[^1].Outcome);
        Assert.Empty(_devices[0].Device.Played);
    }

    [Fact]
    public void ARestartForAnOptionKeepsItAndForgetsTheRequest()
    {
        Install();
        var game = Open();
        RunToMenu();
        game.Options.Begin();
        game.Options.Set("strafe", "true");
        game.Options.RestartNeeded = true;
        Assert.Equal(OptionsOutcome.Restart, game.Options.Apply(OptionsOrigin.Menu));
        game.Restart();
        Assert.False(game.Options.RestartNeeded);
        RunToMenu();
        Assert.True(game.App.Options.GetBool("strafe"));
    }

    [Fact]
    public void ClosingTheWindowWithTheOptionsOpenDropsTheDraftAndKeepsTheMouseCapture()
    {
        Install();
        var game = Open();
        RunToMenu();
        game.Options.Begin();
        game.Options.Set("strafe", "true");
        game.Options.Set("displayWidth", "800");
        game.Options.Set("captureMouse", "true");
        game.Close();
        var saved = Saved.Load();
        Assert.Equal((false, 640, true), (saved.GetBool("strafe"), saved.GetInt("displayWidth"), saved.GetBool("captureMouse")));
    }

    [Fact]
    public void ClosingTheWindowOnTheDisplaysQuestionLeavesTheNewDisplayInTheFile()
    {
        Install();
        var game = Open();
        RunToMenu();
        game.Options.Begin();
        game.Options.Set("displayWidth", "800");
        Assert.Equal(OptionsOutcome.ConfirmDisplay, game.Options.Apply(OptionsOrigin.Menu));
        // Saved by the OK, before the question, so a crash leaves it too.
        Assert.Equal(800, Saved.Load().GetInt("displayWidth"));
        game.Close();
        Assert.Equal(800, Saved.Load().GetInt("displayWidth"));
    }

    [Fact]
    public void TheOptionsReopenTheSameCampaign()
    {
        InstallCampaign();
        var game = Open();
        RunToMenu();
        Assert.Throws<InvalidOperationException>(game.ShowCampaign);
        Assert.Null(game.StartCampaign(CampaignDifficulty.Beginner, ironman: false));
        Cycle();
        var (session, content, shown) = (game.Session!, game.Content, game.App.Compositor.Top);
        game.App.Compositor.Push(new PauseState(game.App.Context, game));
        Cycle();
        game.Options.Begin();
        // The battlescape's base, which the geoscape opened again replaces by its own.
        game.Options.Set("battlescapeScale", "2");
        game.Options.Apply(OptionsOrigin.Battlescape);
        Assert.Equal(640, game.App.Context.BaseWidth);
        game.ShowCampaign();
        Cycle();
        Assert.Equal(320, game.App.Context.BaseWidth);
        Assert.NotSame(shown, Assert.Single(game.App.Compositor.States));
        // The campaign's content has the options in force, which the session's clients took.
        Assert.Equal((content!.Content, 2), (game.Content!.Content, game.Content.Options.GetInt("battlescapeScale")));
        AssertUntouched(game, session, game.Content, [.. game.App.Compositor.States]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOptionsOverARunningCampaignReachItWholeOrNotAtAll(bool inBattle)
    {
        InstallCampaign();
        Write("common/Language/en-US.yml", "en-US:\n  STR_SAMPLE: \"English\"\n");
        Write("common/Language/de.yml", "de:\n  STR_SAMPLE: \"Deutsch\"\n");
        // What the battle's own screen draws.
        Write("standard/xcom1/Ruleset/battle.rul", BattlePanelFixture.Rules([]));
        BattlePanelFixture.WriteImages(Path.Combine(Data, "standard", "xcom1"), []);
        var game = Open();
        RunToMenu();
        WriteSave(game, "a.sav", "Alpha");
        Assert.Null(game.LoadCampaign("a.sav"));
        Cycle();
        var session = game.Session!;
        var (campaign, setup) = (session.Campaign, Setup(session));
        if (inBattle)
        {
            SetBattle(game, played: true);
            session.Client.Tick(TimeSpan.Zero);
            Assert.Equal("English", session.Client.BattleContext!.Localize("STR_SAMPLE"));
            Cycle();
            Assert.IsType<BattlescapeState>(game.App.Compositor.Top);
        }
        object[] Clients() => [.. game.App.Compositor.States.Select(static state => state is LegacyLoopState loop ? (object)loop.Client : Assert.IsType<BattlescapeState>(state))];
        var shown = Clients();
        Assert.Equal(inBattle ? 2 : 1, shown.Length);
        Assert.Same(game.App.Context, setup.Layer);
        // The end of a battle releases its terrains' sprites.
        Assert.Equal(game.Content!.BattleSprites.ReleaseTerrains, setup.BattleEnded);
        var battle = Battle(campaign);
        var battleOptions = battle?.Options;
        Assert.Equal(inBattle, battle is not null);
        var (played, options, layer) = (campaign.UserOptions, campaign.Capture().Options, setup.Layer);
        var content = game.Content;

        // OK with what the application owns.
        var page = OpenOptions();
        Click(page.Video);
        var video = Assert.IsType<OptionsVideoState>(game.App.Compositor.Top);
        Click(video.Letterbox);
        game.Options.Set("displayWidth", "800");
        game.Options.Set("battleScrollSpeed", "9");
        Click(video.Ok);
        Assert.Equal((800, false, 9), (Saved.Load().GetInt("displayWidth"), Saved.Load().GetBool("keepAspectRatio"), game.App.Options.GetInt("battleScrollSpeed")));
        // No.
        Settle();
        var question = Assert.IsType<OptionsConfirmState>(game.App.Compositor.Top);
        question.No.MouseClick(InterfaceAction.MouseButton(false, 1, 0, 0));
        Cycle();
        Assert.Equal((640, false, 9), (Saved.Load().GetInt("displayWidth"), game.App.Options.GetBool("keepAspectRatio"), Saved.Load().GetInt("battleScrollSpeed")));
        AssertPlaysOn();

        page = OpenOptions();
        // autoCombat is taken in a battle too, whose switches stay.
        game.Options.Set("autoCombat", "true");

        // OK with the language, a key and an option of the campaign's: the host takes them, and the campaign's clients follow.
        game.Options.Set("language", "de");
        game.Options.Set("keyCancel", "8");
        game.Options.Set("battleScrollSpeed", "5");
        game.Options.Set("oxceShowETAMode", "2");
        game.Options.Set("mousewheelSpeed", "7");
        // OptionsBaseState::restart: a new BattlescapeState plays the battle's music again, and its view starts anew.
        Camera? camera = game.App.Compositor.States.OfType<BattlescapeState>().SingleOrDefault()?.Map.Camera;
        string[] Tracks() => [.. game.Audio.Cues.Where(static cue => cue.Bus == AudioBus.Music).Select(static cue => cue.Set)];
        game.Audio.PlayMusic("OTHER");
        camera?.ToggleShowSingleLayer();
        Click(page.Ok);
        Cycle();
        Assert.NotEqual(true, camera?.ShowSingleLayer);
        if (inBattle) Assert.Equal(["OTHER", "GMTACTIC"], Tracks()[^2..]);
        Assert.Equal(("de", "de", 5), (game.App.Options.GetString("language"), Saved.Load().GetString("language"), Saved.Load().GetInt("battleScrollSpeed")));
        Assert.Equal(("de", 8), (campaign.UserOptions!.GetString("language"), campaign.UserOptions.GetKey("keyCancel")));
        // The menus are gone, and the battle's screen and the geoscape below stay as they were.
        Assert.Equal(shown, Clients());
        Assert.Equal((session, campaign), (game.Session, session.Campaign));
        Assert.NotSame(content, game.Content);
        Assert.Same(game.App.Options, game.Content!.Options);
        // The layer's context is the same, so the windows open in it read the new language and keys too.
        Assert.Same(layer, Setup(session).Layer);
        Assert.Equal(("Deutsch", "Deutsch", 8), (Setup(session).Localize("STR_SAMPLE"), layer!.Language!.GetString("STR_SAMPLE").Text, layer.Keys["keyCancel"]));
        Assert.Same(battle, Battle(campaign));
        Assert.True(campaign.UserOptions.GetBool("autoCombat"));
        if (inBattle)
        {
            Assert.NotSame(battleOptions, battle!.Options);
            Assert.False(battle.Options.Pathing.AutoCombat);
        }
        // The geoscape's craft and target windows show the ETA as the advanced page sets it.
        Assert.Equal(2, Setup(session).ShowEtaMode);
        // The layer's widgets read its interface options live.
        Assert.Equal(7, layer.Ui.MousewheelSpeed);
        if (inBattle) Assert.Equal("Deutsch", session.Client.BattleContext!.Localize("STR_SAMPLE"));

        // Cancel with a file that differs from the options in force: the host takes the saved options and the clients follow them.
        var store = ((GameStart)typeof(GameApplication).GetField("_start", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(game)!).Options;
        store.Save(store.Load().With("language", "en-US").With("oxceShowETAMode", "1").With("mousewheelSpeed", "4"));
        page = OpenOptions();
        game.Audio.PlayMusic("OTHER");
        camera?.ToggleShowSingleLayer();
        Click(page.Cancel);
        Cycle();
        Assert.Equal(("en-US", 1), (campaign.UserOptions!.GetString("language"), campaign.UserOptions.GetInt("oxceShowETAMode")));
        Assert.Equal(("English", "English", 1), (Setup(session).Localize("STR_SAMPLE"), layer.Language!.GetString("STR_SAMPLE").Text, Setup(session).ShowEtaMode));
        Assert.Equal(4, layer.Ui.MousewheelSpeed);
        Assert.Equal(("en-US", 1), (game.Content!.Options.GetString("language"), game.Content.Options.GetInt("oxceShowETAMode")));
        if (inBattle) Assert.Equal("English", session.Client.BattleContext!.Localize("STR_SAMPLE"));
        // It leads back to the pause menu, and from there the same battlescape goes on with what plays, seen as before. The click closes the menu before the battlescape thinks and only then is
        // initialised, so the music holds here only that Cancel asks for no Remake; that new options alone play none is BattleHeardTests.OnlyTheOptionsOkPlaysTheBattlesMusicAgain's.
        Click(Assert.IsType<PauseState>(game.App.Compositor.Top).Cancel);
        Settle();
        Assert.Equal(shown, Clients());
        if (inBattle) Assert.Equal(("OTHER", true), (Tracks()[^1], camera!.ShowSingleLayer));

        OptionsBaseState OpenOptions()
        {
            setup.Menu!(CampaignMenu.Pause, inBattle ? new BattleMenuState(0, PlayerTurn: true, Busy: false) : null);
            Settle();
            Click(Assert.IsType<PauseState>(game.App.Compositor.Top).Options);
            return inBattle ? Assert.IsType<OptionsBattlescapeState>(game.App.Compositor.Top) : Assert.IsType<OptionsGeoscapeState>(game.App.Compositor.Top);
        }

        void AssertPlaysOn()
        {
            Assert.Equal(shown, Clients());
            Assert.Equal((session, campaign), (game.Session, session.Campaign));
            // The host took what the application owns too, which the campaign and its battle play the same with.
            Assert.Same(game.App.Options, game.Content!.Options);
            Assert.Equal(game.App.Options.GetInt("battleScrollSpeed"), campaign.UserOptions!.GetInt("battleScrollSpeed"));
            Assert.Equal(options, campaign.Options);
            Assert.Same(layer, Setup(session).Layer);
            Assert.Equal("English", Setup(session).Localize("STR_SAMPLE"));
            Assert.Same(battle, Battle(campaign));
            Assert.Equal(battleOptions, battle?.Options);
        }
    }

    private sealed record Running : IBackgroundCommand;

    /// <summary>
    /// Another player's end of a turn runs while this one, in the geoscape, has the options open: OK is refused with the draft kept and nothing applied or saved, and pressed again takes them whole. Options that the
    /// campaign has taken before such a turn began, as while the display is asked about, reach the geoscape in it, whose labels follow when the session answers again.
    /// </summary>
    [Fact]
    public void TheOptionsOverASessionAtWorkAreTakenWholeOnceItIsDone()
    {
        InstallCampaign();
        Write("common/Language/en-US.yml", "en-US:\n  STR_SAMPLE: \"English\"\n");
        Write("common/Language/de.yml", "de:\n  STR_SAMPLE: \"Deutsch\"\n");
        var game = Open();
        RunToMenu();
        WriteSave(game, "a.sav", "Alpha");
        Assert.Null(game.LoadCampaign("a.sav"));
        Cycle();
        var session = game.Session!;
        using var other = session.Host.Attach(new PlayerId(1));
        var (campaign, content, played, saved) = (session.Campaign, game.Content, session.Campaign.UserOptions, Saved.Load().GetString("language"));
        Setup(session).Menu!(CampaignMenu.Pause, null);
        Settle();
        Click(Assert.IsType<PauseState>(game.App.Compositor.Top).Options);
        var page = Assert.IsType<OptionsGeoscapeState>(game.App.Compositor.Top);
        game.Options.Set("language", "de");
        game.Options.Set("canSellLiveAliens", "true");
        game.Options.Set("displayWidth", "800");

        During(() =>
        {
            Click(page.Ok);
            Assert.EndsWith(SessionReasons.CommandRunning, Assert.IsType<ErrorMessageState>(game.App.Compositor.Top).Message.Content, StringComparison.Ordinal);
            Assert.Same(played, campaign.UserOptions);
            Assert.Same(content, game.Content);
            Assert.Equal(("en-US", saved, "English"), (game.App.Options.GetString("language"), Saved.Load().GetString("language"), Setup(session).Localize("STR_SAMPLE")));
            Assert.Equal(("de", "true"), (game.Options.Draft.GetString("language"), game.Options.Draft.Get("canSellLiveAliens")));
        });
        Settle();
        Cycle(Key(13));
        Assert.Same(page, game.App.Compositor.Top);

        Click(page.Ok);
        Settle();
        var question = Assert.IsType<OptionsConfirmState>(game.App.Compositor.Top);
        Assert.True(campaign.Options.CanSellLiveAliens);
        During(() =>
        {
            question.Yes.MouseClick(InterfaceAction.MouseButton(false, 1, 0, 0));
            Cycle();
            Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States));
            Assert.Equal(("de", "de", "Deutsch"), (campaign.UserOptions!.GetString("language"), Saved.Load().GetString("language"), Setup(session).Localize("STR_SAMPLE")));
            Assert.Same(game.App.Options, game.Content!.Options);
        });
        Cycle();
        Assert.Equal("", session.Client.Status);

        // The end of the game waits for a command that still runs, which would hang a test that failed.
        void During(Action act)
        {
            var scheduler = new ManualSessionScheduler();
            session.Host.Scheduler = scheduler;
            other.Submit(new Running());
            try
            {
                Assert.True(session.Host.Busy);
                act();
            }
            finally
            {
                scheduler.RunNext();
                session.Host.Pump(TimeSpan.Zero);
            }
            Assert.False(session.Host.Busy);
        }
    }

    [Fact]
    public void TheDefaultsOverARunningCampaignKeepTheModsFixedOptionsInTheHostAndTheSessionsContent()
    {
        InstallCampaign("fixedUserOptions:\n  strafe: true\n  oxceMaxEquipmentLayoutTemplates: 15\n  autoCombat: true\n");
        var game = Open();
        RunToMenu();
        WriteSave(game, "a.sav", "Alpha");
        Assert.Null(game.LoadCampaign("a.sav"));
        Cycle();
        var session = game.Session!;
        Assert.True(session.Campaign.UserOptions!.GetBool("strafe"));
        Assert.True(session.Campaign.UserOptions!.GetBool("autoCombat"));

        Setup(session).Menu!(CampaignMenu.Pause, null);
        Settle();
        Click(Assert.IsType<PauseState>(game.App.Compositor.Top).Options);
        Click(Assert.IsType<OptionsGeoscapeState>(game.App.Compositor.Top).Defaults);
        Settle();
        Click(Assert.IsType<OptionsDefaultsState>(game.App.Compositor.Top).Yes);
        Cycle();
        // The application's options lost the fixed value to the defaults, as the reference's globals do until the next load of the mods.
        Assert.False(game.App.Options.GetBool("strafe"));
        // The host and the session's content, which the quick load reads, both have it, and the fixed pass ends with Mod::loadAll's check.
        var played = session.Campaign.UserOptions!;
        var content = (GameContent)typeof(GameSession).GetField("_content", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session)!;
        Assert.Equal((true, true, 20), (played.GetBool("strafe"), content.Options.GetBool("strafe"), played.GetInt("oxceMaxEquipmentLayoutTemplates")));
        Assert.Same(content, game.Content);
        // But autoCombat, which the battle's key changes after the mods have fixed it, is the application's.
        Assert.Equal((false, false, false), (game.App.Options.GetBool("autoCombat"), played.GetBool("autoCombat"), content.Options.GetBool("autoCombat")));
    }

    [Fact]
    public void AnAutoCombatThatTheModsFixIsNotTurnedOnAgainByALoad()
    {
        InstallCampaign("fixedUserOptions:\n  strafe: true\n  autoCombat: true\n");
        var game = Open();
        RunToMenu();
        WriteSave(game, "a.sav", "Alpha");
        Assert.Null(game.LoadCampaign("a.sav"));
        Assert.True(game.Session!.Campaign.UserOptions!.GetBool("autoCombat"));
        // The battle's key.
        game.App.Context.Ui.SetAutoCombat(false);
        Assert.Null(game.LoadCampaign("a.sav"));
        Assert.Equal((false, true), (game.Session!.Campaign.UserOptions!.GetBool("autoCombat"), game.Session.Campaign.UserOptions!.GetBool("strafe")));
    }

    [Fact]
    public void TheFoldersAreTheGamesAndOnlyAnExistingOneIsOpened()
    {
        Install();
        Write("common/openxcom.png", "png");
        var opened = new List<string>();
        var game = Open();
        RunToMenu();
        var folders = game.GetFolders();
        Assert.Equal(new FolderPaths(Path.Combine(Data, "standard", "xcom1"), Path.Combine(Data, "common"), User, Path.Combine(User, "xcom1"), User), folders with
        {
            GameData = Path.GetFullPath(folders.GameData),
            EngineData = Path.GetFullPath(folders.EngineData),
        });
        // This run was given nothing to open them with.
        game.OpenFolder(User);
        Assert.Contains($"[INFO]\tThe folder is not opened in this run: '{User}'", Log);
        game.Close();

        game = Open(null, opened.Add);
        game.OpenFolder(User);
        var file = Path.Combine(User, "options.cfg");
        game.OpenFolder(file);
        game.OpenFolder("");
        // With a separator at the end, so that the shell takes no program of that name.
        game.OpenFolder(User + Path.DirectorySeparatorChar);
        Assert.Equal([User + Path.DirectorySeparatorChar, User + Path.DirectorySeparatorChar], opened);
        Assert.Contains($"[WARN]\tThere is no folder to open: '{file}'", Log);
        game.Close();

        game = Open(null, static _ => throw new System.ComponentModel.Win32Exception("no manager"));
        game.OpenFolder(User);
        Assert.Contains($"[WARN]\tThe folder '{User}' could not be opened: no manager", Log);
    }

    [Fact]
    public void AFolderWhoseFileIsMissingIsAnEmptyLine()
    {
        // Only the engine's file can be: no content loads without BACKPALS.DAT.
        Install();
        var game = Open();
        RunToMenu();
        var folders = game.GetFolders();
        Assert.Equal("", folders.EngineData);
        Assert.Equal(Path.Combine(Data, "standard", "xcom1"), Path.GetFullPath(folders.GameData));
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

    /// <summary>
    /// The full flow on the application's own composition (Phase 8 branch 2 S15): a mod switched and the restart, which releases the
    /// old content, a new campaign, its save, the options over it, the abandon, the load of the save and of a battle save.
    /// </summary>
    [Fact]
    public void TheFullFlowRunsFromTheMenuThroughTheRestartTheCampaignItsSaveAndItsLoads()
    {
        InstallCampaign();
        // The battle's voxel templates, which its load reads: one empty template.
        Write("standard/xcom1/GEODATA/LOFTEMPS.DAT", new string('\0', 32));
        Directory.CreateDirectory(Path.Combine(User, "mods", "addon"));
        File.WriteAllText(Path.Combine(User, "mods", "addon", "metadata.yml"), "id: addon\nname: addon\nmaster: xcom1\n");
        File.WriteAllText(Path.Combine(User, "mods", "addon", "readme.txt"), "text");
        var game = Open();
        var menu = RunToMenu();

        // The add-on switched on, and the restart.
        Settle();
        Click(menu.Mods);
        Settle();
        var mods = Assert.IsType<ModListState>(game.App.Compositor.Top);
        Assert.Equal("addon", mods.Shown[0]);
        ClickAt(mods.List.X + 20, mods.List.GetRowY(0) + 2);
        var old = ReleasedAfter(game, () => Click(mods.Ok));
        menu = RunToMenu();
        Assert.True(game.IsModActive("addon"));
        Assert.True(old(), "The content from before the restart is still held.");

        // A new campaign, its save from the pause menu.
        Settle();
        Click(menu.NewGame);
        Settle();
        Click(Assert.IsType<NewGameState>(game.App.Compositor.Top).Ok);
        Cycle();
        Place(game);
        Settle();
        var started = game.Session!.Campaign;
        // The scripts' tag table is the loaded content's: a load and another campaign have the same one, a restart makes another (ADR 0055).
        var tags = game.Content!.ScriptTags;
        Assert.Same(tags, started.ScriptTags);
        Pause();
        Click(Assert.IsType<PauseState>(game.App.Compositor.Top).Save);
        Settle();
        var list = Assert.IsType<ListSaveState>(game.App.Compositor.Top);
        ClickAt(60, list.List.GetRowY(0) + 2);
        Cycle(Key('f'), GameInputEvent.TextEntry(0, 1, "flow"));
        Click(list.Save);
        Settle();
        Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States));
        Assert.Equal(["flow.sav"], SaveFiles());

        // The options over it, which the campaign takes.
        var funds = game.App.Options.GetBool("showFundsOnGeoscape");
        Pause();
        Click(Assert.IsType<PauseState>(game.App.Compositor.Top).Options);
        Settle();
        var page = Assert.IsType<OptionsGeoscapeState>(game.App.Compositor.Top);
        Click(page.ShowFunds);
        Click(page.Ok);
        Settle();
        Assert.Equal(!funds, game.App.Options.GetBool("showFundsOnGeoscape"));
        Assert.Equal(!funds, started.UserOptions!.GetBool("showFundsOnGeoscape"));
        Assert.Same(started, game.Session!.Campaign);

        // The abandon, then the load of the save from the main menu.
        Abandon();
        menu = Assert.IsType<MainMenuState>(Assert.Single(game.App.Compositor.States));
        LoadFromMenu(menu, "flow");
        var loaded = game.Session!.Campaign;
        Assert.NotSame(started, loaded);
        Assert.Same(tags, loaded.ScriptTags);
        Assert.Equal(("flow", "Alpha"), (loaded.Identity.Name, loaded.QueryOverview().Bases[0].Name));
        Assert.Equal(!funds, loaded.UserOptions!.GetBool("showFundsOnGeoscape"));

        // A battle save: written from the loaded campaign with a battle, loaded from the menu after the abandon.
        SetBattle(game);
        game.Saves!.Write("battle.sav", loaded.Capture(), null, new OxceSaveWriteOptions());
        Abandon();
        menu = Assert.IsType<MainMenuState>(Assert.Single(game.App.Compositor.States));
        LoadFromMenu(menu, "flow", row: game.Saves.List(automatic: false).ToList().FindIndex(static save => save.FileName == "battle.sav"));
        var battle = Battle(game.Session!.Campaign);
        Assert.NotNull(battle);
        Assert.Equal((5, "STR_UFO_CRASH_RECOVERY"), (battle.Turn, battle.MissionType));
        game.Close();

        void Pause()
        {
            Cycle(Key(27));
            Settle();
        }

        void Abandon()
        {
            Pause();
            Click(Assert.IsType<PauseState>(game.App.Compositor.Top).Abandon);
            Settle();
            Assert.IsType<AbandonGameState>(game.App.Compositor.Top);
            Cycle(Key(13));
            Cycle();
            Assert.Null(game.Session);
            Settle();
        }

        void LoadFromMenu(MainMenuState from, string name, int row = 0)
        {
            Click(from.Load);
            Settle();
            var load = Assert.IsType<ListLoadState>(game.App.Compositor.Top);
            if (row == 0) Assert.Equal(name, load.List.GetCellText(0, 0));
            ClickAt(60, load.List.GetRowY(row) + 2);
            for (var pass = 0; pass < 200 && game.App.Compositor.Top is not LegacyLoopState; pass++) Settle();
            Assert.True(game.App.Compositor.Top is LegacyLoopState, game.App.Compositor.Top + string.Join("\n", Log.Where(static line => line.StartsWith("[ERROR]", StringComparison.Ordinal))));
            Settle();
            Assert.Same(game.Session!.Client, Assert.IsType<LegacyLoopState>(Assert.Single(game.App.Compositor.States)).Client);
        }
    }

    // The content in force before the action, held weakly: whether it was collected once the restart it starts is done.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static Func<bool> ReleasedAfter(GameApplication game, Action action)
    {
        // The rules and presentation every copy of GameContent shares, not one copy of the record.
        var content = new WeakReference(game.Content!.Content);
        action();
        return () =>
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            return !content.IsAlive;
        };
    }

    [Fact]
    public void ClosingTheWindowDuringTheLoadStopsItAndSavesTheOptions()
    {
        Install();
        // A fast machine has loaded the content by then, and the fixture has no sound files, which a game with a device tells of.
        _noDevice = true;
        var game = OpenLoading("-strafe", "true", "-allowResize", "true");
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
        // The menu, the list and the failure of a file that is no save.
        Assert.Equal(line is null ? 1 : 3, _game!.App.Compositor.States.Count);
        Assert.Equal(line is null ? 0 : 1, Log.Count(text => text.StartsWith("[INFO]\tLoading ", StringComparison.Ordinal) && text.Contains("save", StringComparison.Ordinal)));
        if (line is not null) Assert.Contains("[INFO]\t" + line, Log);
        Assert.Equal(LoadRequest.None, _game.TakeLoadRequest());
    }

    [Fact]
    public void ContinueWithoutASaveWaitsForTheFirstSaveThereIs()
    {
        InstallCampaign();
        var game = Open("-continue");
        RunToMenu();
        Assert.Equal(LoadRequest.None, game.TakeLoadRequest());
        WriteSave(game, "a.sav", "Alpha");
        Assert.Equal(LoadRequest.Newest, game.TakeLoadRequest());
        Assert.Equal(LoadRequest.None, game.TakeLoadRequest());
    }

    [Theory]
    [InlineData("", true, false)]
    [InlineData("-master xcom1", false, false)]
    [InlineData("-fpsCounter true", true, true)]
    public void TheIntroFollowsAChangeOfMasterSinceMasterAndTheFpsCounterIsRefusedInTheLog(string arguments, bool intro, bool fps)
    {
        Install();
        Open(arguments.Length == 0 ? [] : arguments.Split(' '));
        RunToMenu();
        Assert.Equal((intro, fps), (Log.Contains("[INFO]\t" + GameApplication.IntroCode), Log.Contains("[INFO]\t" + GameApplication.FpsCounterCode)));
    }

    [Fact]
    public void AMissingStringIsLoggedOnceOverARestart()
    {
        Install();
        var game = Open();
        RunToMenu();
        game.App.Context.Language!.GetString("STR_S16_NOT_THERE");
        game.Restart();
        RunToMenu();
        game.App.Context.Language!.GetString("STR_S16_NOT_THERE");
        game.Close();
        Assert.Single(Log, static line => line.Contains("STR_S16_NOT_THERE", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheGamesEndSavesTheOptionsButNotAfterACrash(bool crash)
    {
        Install();
        var game = Open();
        RunToMenu();
        File.Delete(Path.Combine(User, "options.cfg"));
        var code = GameCommand.Play(_start!, game, () => crash ? throw new InvalidOperationException("broken") : 7, out var crashed);
        Assert.Equal((crash ? 3 : 7, crash), (code, crashed));
        Assert.Equal(!crash, File.Exists(Path.Combine(User, "options.cfg")));
        Assert.Equal(crash ? 1 : 0, Directory.GetFiles(User, "crash-*.log").Length);
    }

    [Fact]
    public void TheWindowsIconIsTheDataFoldersOwn()
    {
        Directory.CreateDirectory(Path.Combine(_root, "icon", "common"));
        File.WriteAllBytes(Path.Combine(_root, "icon", "common", "openxcom.png"), [1, 2, 3]);
        Assert.Equal([1, 2, 3], GameCommand.ReadIcon(Path.Combine(_root, "icon")).ToArray());
        Assert.True(GameCommand.ReadIcon(Path.Combine(_root, "none")).IsEmpty);
        Assert.True(GameCommand.ReadIcon(null).IsEmpty);
    }

    [Fact]
    public void TheSavesAreTheActiveMastersInTheGamesLanguage()
    {
        Install();
        var game = OpenLoading();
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
        var folders = _game.GetFolders();
        Assert.Equal((User, "", User), (folders.User, folders.Saves, folders.Config));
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
        var game = OpenLoading("-oxceStartUpTextMode", textMode, "-preferredMusic", music);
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

    // None, so that a test does not depend on the system it runs on.
    private IReadOnlyList<string> _systemInstruments = [];
    private IReadOnlyList<string>? _foundInstruments;

    private GameApplication Open(params string[] arguments) => Open(seed: null, openFolder: null, arguments);

    private GameApplication Open(Func<ulong>? seed, params string[] arguments) => Open(seed, null, arguments);

    private GameApplication Open(Func<ulong>? seed, Action<string>? openFolder, params string[] arguments)
    {
        Create(seed, openFolder, arguments);
        Cycle();
        return _game!;
    }

    // The load started by the start screen's Init, but no Think, which alone publishes a load that has finished: a fast machine finishes
    // it within the first cycle, so what the terminal shows while it runs is seen only before that.
    private GameApplication OpenLoading(params string[] arguments)
    {
        Create(seed: null, openFolder: null, arguments);
        _game!.App.BeginCycle(null);
        _game.App.FlushInput();
        return _game;
    }

    private void Create(Func<ulong>? seed, Action<string>? openFolder, string[] arguments)
    {
        var start = GameStart.Begin(["-user", User, "-data", Data, .. arguments], _log, _console, _console, out _)!;
        _start = start;
        _game = new GameApplication(start, () => _now, _root, seed, openFolder, options =>
        {
            if (_noDevice) return null;
            _devices.Add((options, new RecordingAudioDevice()));
            return _devices[^1].Device;
        }, _soundLoads);
        _foundInstruments = _game.SystemInstruments;
        _game.SystemInstruments = _systemInstruments;
        _game.App.WindowSized(640, 400);
        _game.Open();
    }

    // The screen-harness fixture with the logistics fixture's world and a globe's textures.
    private void InstallCampaign(string rules = "")
    {
        Install(rules);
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

    /// <summary>What the application's composition gave the campaign's client.</summary>
    private static GeoscapeClientSetup Setup(GameSession session) =>
        (GeoscapeClientSetup)typeof(GeoscapeClient).GetField("_setup", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session.Client)!;

    private static BattleState? Battle(CampaignState campaign)
    {
        var battles = campaign.GetQuery<IBattleOutcomeQuery>()!;
        return (BattleState?)battles.GetType().GetProperty("Battle", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(battles);
    }

    /// <param name="game">The application with the campaign.</param>
    /// <param name="played">Whether the player has a unit in it; a battle without one opens no screen.</param>
    private static void SetBattle(GameApplication game, bool played = false)
    {
        var battles = game.Session!.Campaign.GetQuery<IBattleOutcomeQuery>()!;
        var battle = new BattleState("STR_UFO_CRASH_RECOVERY", "STR_NOT_THERE", new BattleMap(10, 10, 1), 0, 0, 20) { Rules = game.Content!.Content.RuntimeRules };
        typeof(BattleState).GetProperty(nameof(BattleState.Turn))!.SetValue(battle, 5);
        typeof(BattleState).GetProperty(nameof(BattleState.Phase))!.SetValue(battle, BattlePhase.InProgress);
        if (played) battle.AddUnit(new BattleUnit(1, BattleFaction.Player, BattleController.Human(0)) { Position = new BattlePosition(3, 3, 0) });
        battles.GetType().GetMethod("SetBattle", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(battles, [battle]);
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

    /// <summary>A save of a campaign with its first base, in the master's folder; the campaign is closed.</summary>
    private string WriteSave(GameApplication game, string file, string name, Func<CampaignSnapshot, CampaignSnapshot>? change = null)
    {
        var campaign = GameSession.CreateCampaign(game.Content!, name, 3);
        var site = campaign.QueryBaseSites(true).First(static site => site.Longitude != 0 || site.Latitude != 0);
        Assert.DoesNotContain(campaign.Execute(new PlaceStartingBase(0, "First", site.Longitude, site.Latitude)).Events, static e => e is CampaignActionBlocked);
        var snapshot = campaign.Capture();
        game.Saves!.Write(file, change?.Invoke(snapshot) ?? snapshot, null, new OxceSaveWriteOptions { GlobeView = new(1.25, 0.5, 1) });
        return Path.Combine(User, "xcom1", file);
    }

    private string[] SaveFiles() => [.. Directory.GetFiles(Path.Combine(User, "xcom1")).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    private void AssertUntouched(GameApplication game, GameSession session, GameContent? content, ScreenState[] states)
    {
        Assert.Same(session, game.Session);
        Assert.Same(content, game.Content);
        Assert.Equal(states, game.App.Compositor.States);
        Assert.NotNull(game.App.HostStep);
        // The session still runs.
        Settle();
        Assert.Same(session.Client, ((LegacyLoopState)game.App.Compositor.Top!).Client);
    }

    private sealed record Background : IBackgroundCommand;

    private sealed class HeldScheduler(ManualResetEventSlim release) : ISessionCommandScheduler
    {
        public void Start(Action work) => new ThreadSessionScheduler().Start(() =>
        {
            release.Wait(TimeSpan.FromSeconds(60));
            work();
        });
    }

    private void AssertClosed(GameSession session) => Assert.Throws<ObjectDisposedException>(() => session.Show(_game!.App));

    // The devices here are recorded, and SDL is not there on every machine that runs the tests.
    private static string Describe(GameApplication game) => CampaignComposition.DescribeSounds(game.Audio, driver: static () => "recorded");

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
        ClickAt(button.X + 5, button.Y + 5);
    }

    private void ClickAt(int logicalX, int logicalY)
    {
        var (x, y) = (2 * logicalX, 2 * logicalY);
        Cycle(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 1, x, y, 1, 1));
        Cycle(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerReleased, 0, 1, x, y, 1, 1));
    }

    private MainMenuState RunToMenu(bool covered = false)
    {
        RunUntil(top => covered ? top is ErrorMessageState : top is MainMenuState);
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
        // The worker runs beside the loop, as in the game. The limit is for a load that never ends: 0.7 s alone, up to 30 s for the first
        // load of the run when the full verify starts its suites together and gives this one the lower priority.
        var limit = TimeSpan.FromSeconds(180);
        var ended = SpinWait.SpinUntil(() =>
        {
            _now += 20;
            Cycle();
            return reached(_game!.App.Compositor.Top) || _game.App.Compositor.Top is StartState { Failed: true };
        }, limit);
        if (!ended)
        {
            var top = _game!.App.Compositor.Top;
            Assert.Fail($"The screen was not reached in {limit.TotalSeconds:F0} s. The top is {top}: {(top as StartState)?.Output.Content}\nThe log:\n{string.Join('\n', Log)}");
        }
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
        TestFixtures.WriteGameImages(Path.Combine(Data, "standard", master));
        Write($"standard/{master}/metadata.yml", $"id: {master}\nname: Fixture\nisMaster: true\nversion: {version}\nreservedSpace: 1000\n");
        Write($"standard/{master}/Ruleset/extra.rul", "marker: true\n" + rules);
        for (var index = 0; index < 9; index++) Write($"{game}/file{index}", "data");
        // GameFolders takes a common folder of at least six files.
        for (var index = 0; index < 6; index++) Write($"common/file{index}", "data");
        if (common is not null) Write("common/dont-touch.me", common);
    }

    // The DOS edition's files, whose sounds are known by their first samples.
    private void InstallSounds()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Data, "standard", "xcom1", "SOUND")).FullName;
        File.WriteAllBytes(Path.Combine(folder, "SOUND2.CAT"), SoundLibraryTests.Cat([.. Enumerable.Range(0, 14).Select(static sample => SoundLibraryTests.Raw((byte)sample))]));
        File.WriteAllBytes(Path.Combine(folder, "SOUND1.CAT"), SoundLibraryTests.Cat(SoundLibraryTests.Raw(60)));
    }

    // The main menu's music as a WAV file.
    private void InstallStory()
    {
        Install("musics:\n  - type: GMSTORY\ninterfaces:\n  - type: mainMenu\n    music: GMSTORY\n");
        InstallSounds();
        WriteTrack("gmstory.wav", SoundFileCodecTests.Wave(1, 2, 3));
    }

    private void WriteTrack(string name, byte[] data) => File.WriteAllBytes(Path.Combine(Data, "standard", "xcom1", "SOUND", name), data);

    private void Write(string path, string text)
    {
        var full = Path.Combine(Data, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }
}
