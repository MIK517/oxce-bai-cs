using System.Reflection;
using System.Text;
using Microsoft.Extensions.Logging;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Extensions;
using Oxce.FixtureSupport;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Oxce.UnitTests.Engine;
using Oxce.UnitTests.Gameplay;
using Oxce.UnitTests.Mods;
using Xunit;

namespace Oxce.UnitTests.App;

/// <summary>The campaign the application opens, pumps and closes, and the application over the loaded content (Phase 8 branch 2 S3).</summary>
public sealed class GameSessionTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("oxce-session-").FullName;
    private readonly ManagedExtensionHost _extensions;
    private readonly GameLog _log = new();
    private readonly GameContent _content = Content();
    private uint _now;

    public GameSessionTests() => _extensions = ManagedExtensionHost.LoadFromDirectory(Path.Combine(_root, "extensions"), new DiagnosticCollector());

    private string SavePath => Path.Combine(_root, "game.sav");

    private SaveSlot Save => SaveSlot.At(SavePath, _content, _log);

    public void Dispose()
    {
        _extensions.Dispose();
        _log.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void TheApplicationPumpsTheSessionAndTimeStandsStillBehindAMenu()
    {
        var app = _content.CreateApp(() => _now, new DiagnosticCollector());
        using var session = GameSession.Open(_content, _extensions, _log, Placed(), Save);
        session.Show(app);
        Assert.Same(session.Client, Assert.IsType<LegacyLoopState>(Assert.Single(app.Compositor.States)).Client);
        // Screen::updateScale with the geoscape's scale.
        Assert.Equal((320, 200), (app.Context.BaseWidth, app.Context.BaseHeight));
        Pass(app, 0);
        Assert.False(session.Host.HostLoopRunning);
        var start = Time(session);
        Run(app);
        Assert.True(session.Host.HostLoopRunning);
        var running = Time(session);
        Assert.NotEqual(start, running);

        app.Compositor.Push(new Menu(app.Context));
        Run(app);
        Assert.Equal(running, Time(session));
        Assert.False(session.Client.Time.TimeCanRun);
        app.Compositor.Pop();
        Run(app);
        Assert.NotEqual(running, Time(session));
    }

    [Theory]
    [InlineData("{lon: 1.0, lat: 0.25}", 1.0, 0.86)]
    // btnOkClick centres the globe whenever the base has a site, before it looks at the name.
    [InlineData("{lon: 1.0, lat: 0.25, name: Home}", 1.0, 0.86)]
    [InlineData("{name: Home}", 0, 0)]
    [InlineData("{}", 0, 0)]
    public void ANewCampaignLooksBelowABaseWhoseSiteTheRulesGive(string startingBase, double longitude, double latitude)
    {
        var rules = GeoscapeClientTests.FixedBaseContent(startingBase);
        var content = _content with { Content = rules, ScriptTags = new ScriptTagTable(rules) };
        using var session = GameSession.Open(content, _extensions, _log, GameSession.CreateCampaign(content, "", 1), save: null);
        var view = session.Client.CurrentView;
        Assert.Equal((longitude, latitude, 0), (view.Longitude, Math.Round(view.Latitude, 12), view.Zoom));
    }

    [Fact]
    public void TheCoverIsReportedBeforeTheFirstStepUnderAMenu()
    {
        var app = _content.CreateApp(() => _now, new DiagnosticCollector());
        using var session = GameSession.Open(_content, _extensions, _log, Placed(), Save);
        session.Show(app);
        Pass(app, 0);
        var moved = 0;
        for (var round = 0; round < 60; round++)
        {
            // The first step tells the host that the menu is gone, the others run its clock.
            var before = Time(session);
            Pass(app, 100);
            var running = Time(session);
            if (running != before) moved++;
            app.Compositor.Push(new Menu(app.Context));
            Pass(app, 100);
            Assert.Equal(running, Time(session));
            app.Compositor.Pop();
        }
        Assert.NotEqual(0, moved);
    }

    [Fact]
    public void TheBaseResolutionIsTheGeoscapeScales()
    {
        var content = _content with { Options = _content.Options.With("geoscapeScale", "2").With("battlescapeScale", "1") };
        var app = content.CreateApp(() => _now, new DiagnosticCollector());
        using var session = GameSession.Open(content, _extensions, _log, Placed(), Save);
        session.Show(app);
        Assert.Equal((640, 400), (app.Context.BaseWidth, app.Context.BaseHeight));
    }

    // GeoscapeState::resize: a scale that divides the screen follows the window, but not while there is a battle.
    [Theory]
    [InlineData(4, false, false, 500, 300)]
    [InlineData(4, true, false, 320, 200)]
    [InlineData(4, false, true, 320, 200)]
    [InlineData(1, false, false, 480, 300)]
    public void TheGeoscapesBaseResolutionFollowsAResizedWindowWithoutABattle(int scale, bool battle, bool busy, int width, int height)
    {
        var content = _content with { Options = _content.Options.With("geoscapeScale", scale.ToString(System.Globalization.CultureInfo.InvariantCulture)).With("allowResize", "true") };
        var app = content.CreateApp(() => _now, new DiagnosticCollector());
        var campaign = Placed();
        using var session = GameSession.Open(content, _extensions, _log, campaign, Save);
        session.Show(app);
        if (battle)
        {
            var battles = campaign.GetQuery<IBattleOutcomeQuery>()!;
            var running = new BattleState("STR_UFO_CRASH_RECOVERY", "STR_NOT_THERE", new BattleMap(10, 10, 1), 0, 0, 20) { Rules = _content.Content.RuntimeRules };
            battles.GetType().GetMethod("SetBattle", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(battles, [running]);
        }
        var scheduler = new ManualSessionScheduler();
        using var other = session.Host.Attach(new PlayerId(1));
        if (busy)
        {
            session.Host.Scheduler = scheduler;
            other.Submit(new Background());
            Assert.True(session.Host.Busy);
        }
        app.Display.Resize(1000, 600, app.Compositor.States);
        var after = (app.Context.BaseWidth, app.Context.BaseHeight);
        if (busy)
        {
            // Before the assertion: the session's end waits for the run.
            Assert.True(scheduler.RunNext());
            session.Host.Pump(TimeSpan.Zero);
        }
        Assert.Equal((width, height), after);
    }

    private sealed record Background : IBackgroundCommand;

    [Theory]
    [InlineData(false, true, "_autogeo_.asav")]
    [InlineData(false, false, null)]
    [InlineData(true, false, "game.sav")]
    public void TheMonthlyReportsOkWritesTheAutosaveOrTheIronmanSave(bool ironman, bool autosave, string? file)
    {
        var snapshot = Placed().Capture();
        snapshot = snapshot with
        {
            Time = new CampaignTime(1, 31, 1, 1999, 23, 59, 55),
            Identity = snapshot.Identity with { Ironman = ironman },
            Options = snapshot.Options with { Autosave = autosave },
            // A month the council does not end the game for, which asks for no autosave.
            ResearchScores = [.. snapshot.ResearchScores.Select(static _ => 1000)],
        };
        var app = _content.CreateApp(() => _now, new DiagnosticCollector());
        using var session = GameSession.Open(_content, _extensions, _log, CampaignState.Restore(snapshot, _content.Content, new SplitMix64RandomSource(5)), Save);
        session.Show(app);
        Pass(app, 0);
        Run(app);
        Assert.NotEmpty(session.Client.Popups);
        for (var windows = 0; session.Client.Popups.Count != 0 && windows < 20; windows++) app.HandleInput(Key(13));
        Assert.Empty(Directory.GetFiles(_root));
        Run(app);
        Assert.Equal("", session.Client.Status);
        Assert.Equal(file is null ? [] : [file], Directory.GetFiles(_root).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData(7, "_1_autobattle_.asav")]
    [InlineData(10, "_2_autobattle_.asav")]
    public void TheBattlesAutosaveTakesTheSlotOfItsTurn(int turn, string file)
    {
        var content = _content with { Options = _content.Options.With("autosaveSlots", "3") };
        var campaign = Placed(content);
        using var session = GameSession.Open(content, _extensions, _log, campaign, Save);
        var battles = campaign.GetQuery<IBattleOutcomeQuery>()!;
        var battle = new BattleState("STR_UFO_CRASH_RECOVERY", "STR_NOT_THERE", new BattleMap(10, 10, 1), 0, 0, 20) { Rules = content.Content.RuntimeRules };
        typeof(BattleState).GetProperty(nameof(BattleState.Turn))!.SetValue(battle, turn);
        battles.GetType().GetMethod("SetBattle", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(battles, [battle]);
        var setup = (GeoscapeClientSetup)typeof(GeoscapeClient).GetField("_setup", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session.Client)!;
        setup.SaveRequested!(new CampaignSaveRequested(CampaignSaveKind.BattleTurnOne), true);
        Assert.Equal([file], Directory.GetFiles(_root).Select(Path.GetFileName));
    }

    [Fact]
    public void ACampaignLeftInItsBattleReleasesTheTerrainsSprites()
    {
        var session = GameSession.Open(_content, _extensions, _log, Placed(), Save);
        var terrains = (System.Collections.IDictionary)typeof(BattleSprites).GetField("_terrains", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_content.BattleSprites)!;
        terrains.Add("ROCKS", null);
        session.Dispose();
        Assert.Empty(terrains);
    }

    [Fact]
    public void ABattleWhoseOutcomeIsRecordedIsDebriefedBeforeTheSaveAtTheExit()
    {
        var campaign = Placed();
        var session = GameSession.Open(_content, _extensions, _log, campaign, Save);
        var battles = campaign.GetQuery<IBattleOutcomeQuery>()!;
        var battle = new BattleState("STR_UFO_CRASH_RECOVERY", "STR_NOT_THERE", new BattleMap(10, 10, 1), 0, 0, 20) { Rules = _content.Content.RuntimeRules };
        battles.GetType().GetMethod("SetBattle", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(battles, [battle]);
        typeof(BattleState).GetProperty(nameof(BattleState.PendingOutcome), BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(battle, new BattleOutcome(false, false, 1));
        // The save alone refuses a campaign with a pending outcome.
        Assert.NotNull(campaign.QuerySaveRefusal());
        Assert.Null(session.SaveAndClose());
        Assert.Null(campaign.Capture().Battle);
        Assert.True(File.Exists(SavePath));
    }

    [Fact]
    public void TheSessionRunsTheAiOnAThreadAndIsPumpedByTheWindowsThreadAlsoAfterALoad()
    {
        var app = _content.CreateApp(() => _now, new DiagnosticCollector());
        using var session = GameSession.Open(_content, _extensions, _log, Placed(), Save);
        session.Show(app);
        Pass(app, 0);
        Check(session.Host);
        var first = session.Host;
        app.HandleInput(Key(0x4000003E)); // F5
        app.HandleInput(Key(0x40000042)); // F9
        Assert.NotSame(first, session.Host);
        Check(session.Host);

        static void Check(CampaignSession host)
        {
            Assert.IsType<ThreadSessionScheduler>(host.Scheduler);
            Exception? thrown = null;
            var other = new Thread(() => thrown = Record.Exception(() => host.Pump(ScreenApp.FixedStep)));
            other.Start();
            other.Join();
            Assert.IsType<InvalidOperationException>(thrown);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOptionsAndTheCampaignAreSavedAtTheEndOfTheGameButNotAfterACrash(bool crash)
    {
        var user = AppUserFolder.Resolve(Path.Combine(_root, "user"))!;
        var app = _content.CreateApp(() => _now, new DiagnosticCollector());
        using var session = GameSession.Open(_content, _extensions, _log, Placed(), Save);
        session.Show(app);
        var code = CampaignSdlCommand.Play(app, session, user, _log, () =>
        {
            app.HandleInput(Key('g', InputKeyModifiers.LeftControl));
            return crash ? throw new InvalidOperationException("broken") : 7;
        });
        Assert.Equal(crash ? 3 : 7, code);
        Assert.Equal((!crash, !crash), (File.Exists(user.OptionsFilePath), File.Exists(SavePath)));
        if (!crash) Assert.True(new FileUserOptionsStore(user.OptionsFilePath).Read().Options.GetBool("captureMouse"));
        Assert.Equal(crash ? 1 : 0, Directory.GetFiles(user.Folder, "crash-*.log").Length);
    }

    [Fact]
    public void TheSetOptionsActionGivesTheCampaignItsOptionsAndMovesTheSessionsRevisionOnce()
    {
        using var session = GameSession.Open(_content, _extensions, _log, Placed(), Save);
        var revision = session.Host.Revision;
        var options = UserOptions.Defaults.With("canSellLiveAliens", "true");
        Assert.Null(session.SetOptions(options));
        Assert.Same(options, session.Campaign.UserOptions);
        Assert.True(session.Campaign.Options.CanSellLiveAliens);
        Assert.Equal(revision + 1, session.Host.Revision);
        session.Dispose();
        Assert.Throws<ObjectDisposedException>(() => session.SetOptions(UserOptions.Defaults));
    }

    [Fact]
    public void AnAutoCombatWrittenInABattleIsTheNextOnesOnceTheHostIsFree()
    {
        using var release = new ManualResetEventSlim(false);
        var app = _content.CreateApp(() => _now, new DiagnosticCollector());
        using var session = GameSession.Open(_content, _extensions, _log, Placed(), Save);
        session.Show(app);
        // An option that the campaign has otherwise than the application, as one that a mod fixes.
        session.SetOptions(UserOptions.Defaults.With("canSellLiveAliens", "true").With("autoCombat", "true"));
        Pass(app, 100);
        app.Context.Ui.ToggleDebugUi();
        Pass(app, 100);
        Assert.True(session.Campaign.UserOptions!.GetBool("autoCombat"));
        app.Context.Ui.SetAutoCombat(true);
        Pass(app, 100);
        var scheduler = session.Host.Scheduler;
        session.Host.Scheduler = new HeldScheduler(release);
        using var other = session.Host.Attach(new PlayerId(2));
        other.Submit(new Background());
        app.Context.Ui.SetAutoCombat(false);
        Pass(app, 100);
        Assert.True(session.Campaign.UserOptions!.GetBool("autoCombat"));
        release.Set();
        session.Host.WaitForRun();
        var revision = session.Host.Revision;
        Pass(app, 100);
        Pass(app, 100);
        // By which the host's other clients see that something changed.
        Assert.Equal(revision + 1, session.Host.Revision);
        Assert.Equal((false, true), (session.Campaign.UserOptions!.GetBool("autoCombat"), session.Campaign.UserOptions!.GetBool("canSellLiveAliens")));
        session.Host.Scheduler = scheduler;
        // Nothing that comes later moves the session again.
        var options = session.Campaign.UserOptions;
        Pass(app, 100);
        Assert.Same(options, session.Campaign.UserOptions);
        // A quick load has it too, with the options that the campaign has otherwise.
        var campaign = session.Campaign;
        app.HandleInput(Key(0x4000003E)); // F5
        app.HandleInput(Key(0x40000042)); // F9
        Assert.NotSame(campaign, session.Campaign);
        Assert.Equal((false, true), (session.Campaign.UserOptions!.GetBool("autoCombat"), session.Campaign.UserOptions!.GetBool("canSellLiveAliens")));
    }

    [Fact]
    public void ASaveThatCannotTakeItsNameAtTheExitIsKeptAndToldAndLogged()
    {
        var user = AppUserFolder.Resolve(Path.Combine(_root, "user"))!;
        var logPath = Path.Combine(_root, "openxcom.log");
        _log.Open(logPath, LogLevel.Information);
        var app = _content.CreateApp(() => _now, new DiagnosticCollector());
        using var session = GameSession.Open(_content, _extensions, _log, Placed(), Save);
        var saved = Time(session);
        session.Show(app);
        // A folder under the save's name cannot be replaced on any system.
        Directory.CreateDirectory(SavePath);
        Assert.Equal(7, CampaignSdlCommand.Play(app, session, user, _log, static () => 7));
        Assert.Contains(GameLogReader.ReadAllLines(logPath), static line => line.Contains("[ERROR]", StringComparison.Ordinal) && line.Contains("kept in 'game.sav.bak'", StringComparison.Ordinal));
        using var again = GameSession.Load(_content, _extensions, _log, SaveSlot.At(SavePath + ".bak", _content, _log));
        Assert.Equal(saved, Time(again));
    }

    [Fact]
    public void ADeveloperCommandsPathMustNameAFile()
    {
        // The exception Run reports before the window opens.
        Assert.Throws<InvalidDataException>(() => SaveSlot.At(_root + Path.DirectorySeparatorChar, _content, _log));
        Assert.Throws<InvalidDataException>(() => SaveSlot.At(Path.Combine(_root, "none") + Path.DirectorySeparatorChar, _content, _log));
        Assert.Throws<InvalidDataException>(() => SaveSlot.At(_root, _content, _log));
        Assert.Equal("game.sav", Save.FileName);
    }

    [Fact]
    public void ASessionSavedAndClosedIsOpenedAgainFromItsFileInTheSameApplication()
    {
        var app = _content.CreateApp(() => _now, new DiagnosticCollector());
        var session = GameSession.Open(_content, _extensions, _log, Placed(), Save);
        session.Show(app);
        Pass(app, 0);
        Run(app);
        session.Client.View.Center(1.25, 0.5);
        app.HandleInput(Key(27));
        Assert.Empty(app.Compositor.States);
        var saved = Time(session);
        Assert.Null(session.SaveAndClose());
        Assert.Null(app.HostStep);
        Assert.Throws<ObjectDisposedException>(() => session.Show(app));
        Assert.Throws<ObjectDisposedException>(() => session.SaveAndClose());

        using var again = GameSession.Load(_content, _extensions, _log, Save);
        Assert.Equal(saved, Time(again));
        Assert.Equal((1.25, 0.5), (Math.Round(again.Client.CurrentView.Longitude, 6), Math.Round(again.Client.CurrentView.Latitude, 6)));
        again.Show(app);
        Pass(app, 0);
        Run(app);
        Assert.NotEqual(saved, Time(again));
    }

    [Fact]
    public void AQuickLoadReplacesTheCampaignAndTheApplicationPumpsTheLoadedOne()
    {
        var app = _content.CreateApp(() => _now, new DiagnosticCollector());
        using var session = GameSession.Open(_content, _extensions, _log, Placed(), Save);
        session.Show(app);
        Pass(app, 0);
        app.HandleInput(Key(0x4000003E)); // F5
        Assert.True(File.Exists(SavePath));
        var (campaign, host, saved) = (session.Campaign, session.Host, Time(session));
        Run(app);
        app.HandleInput(Key(0x40000042)); // F9
        Assert.NotSame(campaign, session.Campaign);
        Assert.NotSame(host, session.Host);
        Assert.Equal(saved, Time(session));
        Assert.Same(_content.ScriptTags, campaign.ScriptTags);
        Assert.Same(_content.ScriptTags, session.Campaign.ScriptTags);
        var left = campaign.QueryOverview().Time;
        Run(app);
        Assert.NotEqual(saved, Time(session));
        Assert.Equal(left, campaign.QueryOverview().Time);
    }

    [Fact]
    public void ACampaignWithoutAFileIsClosedWithoutASave()
    {
        var session = GameSession.Open(_content, _extensions, _log, Placed(), save: null);
        Assert.Null(session.SaveAndClose());
        Assert.Empty(Directory.GetFiles(_root));
        Assert.ThrowsAny<IOException>(() => GameSession.Load(_content, _extensions, _log, Save));
    }

    /// <summary>The run waits for the test before it touches the session.</summary>
    private sealed class HeldScheduler(ManualResetEventSlim release) : ISessionCommandScheduler
    {
        public void Start(Action work) => new ThreadSessionScheduler().Start(() =>
        {
            release.Wait(TimeSpan.FromSeconds(60));
            work();
        });
    }

    [Fact]
    public void ClosingACampaignWaitsForTheRunOnItsWorker()
    {
        using var release = new ManualResetEventSlim(false);
        var session = GameSession.Open(_content, _extensions, _log, Placed(), save: null);
        session.Host.Scheduler = new HeldScheduler(release);
        using var other = session.Host.Attach(new PlayerId(2));
        other.Submit(new Background());
        Assert.True(session.Host.Busy);
        var closing = new Thread(session.Dispose);
        closing.Start();
        try
        {
            Assert.False(closing.Join(TimeSpan.FromMilliseconds(300)));
        }
        finally
        {
            release.Set();
            Assert.True(closing.Join(TimeSpan.FromSeconds(60)));
        }
        Assert.False(session.Host.Busy);
    }

    [Fact]
    public void TheApplicationTakesTheLoadedLanguageAndLogsAKeyItCannotBindOnce()
    {
        var log = new DiagnosticCollector();
        var content = _content with { Options = _content.Options.With("keyCancel", "160"), LanguageWarnings = CampaignComposition.CreateLanguageWarnings(log) };
        var app = content.CreateApp(() => _now, log);
        Assert.Same(content.Assets.Language, app.Context.Language);
        Assert.Contains("keyCancel", Assert.Single(app.KeyWarnings), StringComparison.Ordinal);
        Assert.Equal(KeyBindings.UntranslatedCode, Assert.Single(log.Snapshot()).Code);
        app.ApplyOptions(app.Options.With("debugUi", "true"));
        Assert.Same(content.Assets.Language, app.Context.Language);
        // Another language option is loaded, with the same warnings object.
        app.ApplyOptions(app.Options.With("wordwrap", "1"));
        Assert.NotSame(content.Assets.Language, app.Context.Language);
        Assert.Single(log.Snapshot());
        app.Context.Language!.GetString("STR_NOT_THERE");
        Assert.Single(log.Snapshot(), static e => e.Message.Contains("STR_NOT_THERE", StringComparison.Ordinal));
    }

    [Fact]
    public void AnOptionThatIsNotPortedEndsTheCommandWithItsReasonInTheLog()
    {
        var path = Path.Combine(_root, GameLog.FileName);
        _log.Open(path, GameLog.MinimumLevel(false));
        Assert.Null(CampaignSdlCommand.CreateApp(_content with { Options = _content.Options.With("keyboardMode", "2") }, _log));
        _log.Dispose();
        Assert.Contains("keyboardMode", File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void TheOptionsChangedFromInsideTheGameAreSavedAtTheExitWithTheModListKept()
    {
        var path = Path.Combine(_root, "options.cfg");
        var store = new FileUserOptionsStore(path);
        store.Save(UserOptions.Defaults, [new UserModEntry("xcom1", true)]);
        var app = _content.CreateApp(() => _now, new DiagnosticCollector());
        app.HandleInput(Key('g', InputKeyModifiers.LeftControl));
        app.WindowSized(800, 500);
        GameContent.SaveOptions(app.Options, store, _log);
        var saved = store.Read();
        Assert.Equal((true, "en-US"), (saved.Options.GetBool("captureMouse"), saved.Options.GetString("language")));
        Assert.Equal(app.Options.GetInt("displayWidth"), saved.Options.GetInt("displayWidth"));
        Assert.Equal([new UserModEntry("xcom1", true)], saved.Mods);

        // A file that cannot be written is logged and nothing more: here a folder has its name.
        _log.Open(Path.Combine(_root, GameLog.FileName), GameLog.MinimumLevel(false));
        var blocked = Path.Combine(_root, "blocked.cfg");
        Directory.CreateDirectory(blocked);
        GameContent.SaveOptions(app.Options, new FileUserOptionsStore(blocked), _log);
        _log.Dispose();
        Assert.Contains("Failed to save the options", File.ReadAllText(Path.Combine(_root, GameLog.FileName)), StringComparison.Ordinal);
    }

    [Fact]
    public void TheWindowsIconIsTheLayeredFilesOpenxcomPng()
    {
        using var fixture = new TemporaryModFixture("constants: {}");
        Assert.True(GameContent.ReadIcon(TestFixtures.CreatePlan(fixture.Root).VirtualFiles).IsEmpty);
        RuntimePresentationResourcesTests.Write(fixture, "openxcom.png", Encoding.ASCII.GetBytes("icon"));
        Assert.Equal("icon"u8.ToArray(), GameContent.ReadIcon(TestFixtures.CreatePlan(fixture.Root).VirtualFiles).ToArray());
    }

    [Fact]
    public void TheDeveloperCommandsRefuseASaveWithAModThatIsNotActive()
    {
        var snapshot = Placed().Capture();
        Save.Saves.Write(Save.FileName, snapshot with { Identity = snapshot.Identity with { ActiveMods = [TestFixtures.LogisticsModId, "gone"] } }, null, new OxceSaveWriteOptions());
        Assert.Contains("gone", Assert.Throws<InvalidDataException>(() => GameSession.Load(_content, _extensions, _log, Save)).Message, StringComparison.Ordinal);
    }

    private void Pass(ScreenApp app, uint milliseconds)
    {
        _now += milliseconds;
        app.BeginCycle();
        app.FlushInput();
        app.Think();
    }

    // Two and a half seconds of the loop.
    private void Run(ScreenApp app)
    {
        for (var pass = 0; pass < 25; pass++) Pass(app, 100);
    }

    private static CampaignTime Time(GameSession session) => session.Campaign.QueryOverview().Time;

    private static GameInputEvent Key(uint key, InputKeyModifiers modifiers = InputKeyModifiers.None) =>
        GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, key, modifiers);

    private CampaignState Placed(GameContent? content = null)
    {
        var campaign = GameSession.CreateCampaign(content ?? _content, "Session", 42);
        var site = campaign.QueryBaseSites(true).First(static site => site.Longitude != 0 || site.Latitude != 0);
        Assert.Empty(campaign.Execute(new PlaceStartingBase(0, "Alpha", site.Longitude, site.Latitude)).Events.OfType<CampaignActionBlocked>());
        return campaign;
    }

    private static GameContent Content()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var warnings = CampaignComposition.CreateLanguageWarnings(new DiagnosticCollector());
        var options = UserOptions.Defaults.With("language", "en-US");
        return new GameContent(content, new CampaignUiAssets(IndexedInterfaceFont.Create(), content.Presentation.LoadLanguage(options, "en-US", warnings: warnings)),
            options, TestFixtures.LogisticsModId, [TestFixtures.LogisticsModId])
        {
            LanguageWarnings = warnings,
            Geoscape = new GeoscapeAssets(IndexedPalette.CreateGrayscale(), new Dictionary<int, IndexedSurface>(), new Dictionary<int, IndexedSurface>(), RuntimeGlobeColors.Default),
        };
    }

    private sealed class Menu(ScreenContext context) : ScreenState(context);
}
