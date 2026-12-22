using Oxce.Core.Graphics;
using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleStartTests;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 3 S6b: the host loop opens a generated battle's screens above the geoscape, the screens cover the host clock, and
/// the turn-1 save of <c>BattlescapeState::init</c> is requested when the first turn starts.
/// </summary>
public sealed class GeoscapeBattleHostTests
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(80);

    internal static GeoscapeClient Client(CampaignState campaign, List<CampaignSaveKind> saves, out CampaignSession host, out SessionHandle local,
        Func<string, string>? localize = null, PlayerId? player = null, Func<CampaignSession, Action>? save = null,
        Func<CampaignSession, Func<CampaignUiSession>>? load = null, bool skipNextTurnScreen = false, ScreenContext? layer = null, Func<GeoscapeClientSetup, GeoscapeClientSetup>? adjust = null)
    {
        host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        local = host.Attach(player ?? PlayerId.Local);
        host.UseCampaign(campaign);
        var texture = new IndexedSurface(32, 32);
        texture.Clear(0x41);
        var assets = new GeoscapeAssets(IndexedPalette.CreateGrayscale(),
            new Dictionary<int, IndexedSurface> { [0] = texture, [1] = texture, [2] = texture },
            new Dictionary<int, IndexedSurface>(), RuntimeGlobeColors.Default);
        var setup = new GeoscapeClientSetup(CampaignUiSession.ForCampaign(local, local, local) with { BattleFeed = new BattleSessionFeed(local) },
            campaign.Content.RuntimeRules, assets, IndexedInterfaceFont.Create(), localize ?? (static text => text))
        {
            SaveRequested = (request, _) => saves.Add(request.Kind),
            Layer = layer ?? ScreenHarness.BattleLayer(),
            SkipNextTurnScreen = skipNextTurnScreen,
            Save = save?.Invoke(host),
            Load = load?.Invoke(host),
        };
        return new GeoscapeClient(adjust is null ? setup : adjust(setup));
    }

    private static CampaignState Briefing()
    {
        var (campaign, _) = Requested(Rules, "UFO_CRAFTED", [new("VEHICLE", 0), new("VEHICLE_B", 0)]);
        Started(campaign);
        return campaign;
    }

    internal static void Key(GeoscapeClient client, uint key, InputKeyModifiers modifiers = InputKeyModifiers.None) =>
        client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, modifiers));

    [Fact]
    public void TheHostLoopOpensTheBriefingAboveTheGeoscapeAndTheScreensCoverTheClock()
    {
        var saves = new List<CampaignSaveKind>();
        var campaign = Briefing();
        var client = Client(campaign, saves, out var host, out var local);
        using var session = local;
        Assert.Equal(0, client.Screens.Count);
        client.Tick(Step);
        ScreenHarness.LayerTop<BriefingState>(client.Screens);
        Assert.True(host.Clock.Covered);
        var time = campaign.QueryOverview().Time;
        for (var tick = 0; tick < 3; tick++) client.Tick(Step);
        Assert.Equal(time, campaign.QueryOverview().Time);
        // The same screen is not pushed again while it stays open.
        Assert.Equal(1, client.Screens.Count);
        Assert.Empty(saves);
    }

    [Fact]
    public void TheSkipNextTurnScreenOptionReachesTheFirstTurnsScreenWhichClosesItselfAfterItsDelay()
    {
        foreach (var skip in new[] { true, false })
        {
            var now = 0L;
            var campaign = Briefing();
            var client = Client(campaign, [], out _, out var local, skipNextTurnScreen: skip, layer: ScreenHarness.BattleLayer(clock: () => now));
            using var session = local;
            client.Tick(Step);
            Key(client, 13);
            client.Tick(Step);
            Key(client, 27);
            ScreenHarness.LayerTop<NextTurnState>(client.Screens);
            // skipNextTurnScreen: a screen without a message or an alert closes after its 500 ms; without the option it waits for a press.
            now = NextTurnState.Delay + 1;
            client.Tick(Step);
            client.Tick(Step);
            Assert.Equal(skip, client.Screens.Top is BattlescapeClient);
        }
    }

    [Fact]
    public void TheHostGivesTheBattleThePanicOptionTheBackgroundsFrequencyAndTheMastersVersion()
    {
        var client = Client(Briefing(), [], out _, out var local,
            layer: ScreenHarness.BattleLayer(new Dictionary<string, string> { ["STR_OPENXCOM"] = "OXCE {0}" }),
            adjust: static setup => setup with { HideUnseenPanics = true, HiddenMovementBackgroundChangeFrequency = 3, VersionDisplay = "7.5" });
        using var session = local;
        client.Tick(Step);
        var battle = client.BattleContext!;
        Assert.Equal((true, 3, "7.5"), (battle.HideUnseenPanics, battle.HiddenMovementBackgroundChangeFrequency, battle.VersionDisplay));
        Key(client, 13);
        client.Tick(Step);
        Key(client, 27);
        Assert.Equal("OXCE 7.5", ScreenHarness.LayerTop<NextTurnState>(client.Screens).Title.Content);
    }

    [Fact]
    public void NewOptionsReachTheOpenBattlesStringsOptionsAndLayer()
    {
        var layer = ScreenHarness.BattleLayer(new Dictionary<string, string> { ["STR_SAMPLE"] = "English" });
        var client = Client(Briefing(), [], out _, out var local, layer: layer);
        using var session = local;
        client.Tick(Step);
        var battle = client.BattleContext!;
        Assert.Equal((false, 1), (battle.HideUnseenPanics, battle.HiddenMovementBackgroundChangeFrequency));

        // OptionsBaseState::restart over the battle: the composition gives the layer's context its keys in place and the clients their strings.
        LayerScreenClient.UseOptions(layer, layer.Language!, UserOptions.Defaults.With("keyCancel", "8"));
        client.UseOptions(client.Setup with
        {
            Localize = static key => "DE " + key,
            SkipNextTurnScreen = true,
            HideUnseenPanics = true,
            HiddenMovementBackgroundChangeFrequency = 3,
        });
        Assert.Same(battle, client.BattleContext);
        Assert.Same(layer, client.Setup.Layer);
        Assert.Equal(("DE STR_SAMPLE", "DE STR_SAMPLE", 8), (client.Setup.Localize("STR_SAMPLE"), battle.Localize("STR_SAMPLE"), layer.Keys["keyCancel"]));
        Assert.Equal((true, true, 3), (battle.SkipNextTurnScreen, battle.HideUnseenPanics, battle.HiddenMovementBackgroundChangeFrequency));
    }

    [Fact]
    public void TheFirstTurnRequestsTheTurnOneSaveOnceAndTheBattlescapeFollows()
    {
        var saves = new List<CampaignSaveKind>();
        var campaign = Briefing();
        var client = Client(campaign, saves, out _, out var local);
        using var session = local;
        client.Tick(Step);
        Key(client, 13);
        client.Tick(Step);
        Assert.IsType<BattleInventoryScreen>(client.Screens.Top);
        Assert.Empty(saves);
        Key(client, 27);
        // The first turn's screen, which the briefing left under the inventory, shows over the battlescape.
        ScreenHarness.LayerTop<NextTurnState>(client.Screens);
        Key(client, ' ');
        Assert.IsType<BattlescapeClient>(client.Screens.Top);
        client.Tick(Step);
        client.Tick(Step);
        Assert.Equal([CampaignSaveKind.BattleTurnOne], saves);
    }

    [Fact]
    public void TheHostGivesTheBattlesWindowsAfterTheDebriefingTheSessionsQueriesTheBaseNamesAndTheBaseScreens()
    {
        var campaign = Briefing();
        campaign.BaseStates.Add(new CampaignState.BaseState(9, "BASE_B", 0, 0, [], [], [], [], 0, 0));
        var client = Client(campaign, [], out _, out var local);
        using var session = local;
        client.Tick(Step);
        Key(client, 13);
        client.Tick(Step);
        var after = Assert.IsType<BattleUiContext>(client.BattleContext).After;
        Assert.NotNull(after);
        // The storage warning after an event's OK is the first base's (GeoscapeEventState::btnOkClick's getBases()->front()), not the last or the report's.
        Assert.Equal(2, campaign.QueryOverview().Bases.Count);
        Assert.Equal(campaign.QueryOverview().Bases[0].Id, after.FirstBaseId());
        Assert.NotEqual(campaign.QueryOverview().Bases[1].Id, after.FirstBaseId());
        var owner = campaign.QueryOverview().Bases[0];
        Assert.NotEmpty(owner.Name);
        Assert.Equal((owner.Name, ""), (after.BaseName(owner.Id), after.BaseName(-1)));
        Assert.NotNull(after.Containment);
        Assert.NotNull(after.EventWindows);
        // The base screens open above the client on the base the report names.
        var depth = client.Screens.Count;
        after.OpenBase(owner.Id);
        Assert.Equal(depth + 1, client.Screens.Count);
        Assert.IsType<CampaignLogisticsClient>(client.Screens.Top);
    }

    [Fact]
    public void TheBattlesKeysOpenTheApplicationsMenusAlsoWhileTheAiTurnRuns()
    {
        var campaign = Briefing();
        List<(CampaignMenu, BattleMenuState?)> opened = [];
        var client = Client(campaign, [], out var host, out var local, adjust: setup => setup with { Menu = (menu, battle) => opened.Add((menu, battle)) });
        using var session = local;
        client.Tick(Step);
        Key(client, 13);
        client.Tick(Step);
        Key(client, 27);
        Key(client, ' ');
        client.Tick(Step);
        client.Tick(Step);
        var screen = Assert.IsType<BattlescapeClient>(client.Screens.Top);
        // The screens before the battlescape have no menu.
        Assert.Empty(opened);
        uint[] keys = [27, 0x4000003E, 0x4000003F, 0x40000042];
        CampaignMenu[] menus = [CampaignMenu.Pause, CampaignMenu.QuickSave, CampaignMenu.InstantSave, CampaignMenu.QuickLoad];
        foreach (var key in keys) Key(client, key);
        Assert.Equal(menus.Select(static menu => (menu, (BattleMenuState?)new BattleMenuState(0, PlayerTurn: true, Busy: false))), opened);
        Assert.Equal("", screen.Message);

        var scheduler = new ManualSessionScheduler();
        host.Scheduler = scheduler;
        opened.Clear();
        Key(client, 'e');
        Assert.True(screen.Model.EndTurnOpen);
        foreach (var key in keys) Key(client, key);
        Assert.Equal(menus, opened.Select(static menu => menu.Item1));
        Assert.All(opened, static menu => Assert.True(menu.Item2!.Busy));
        Assert.True(scheduler.RunNext());
        client.Tick(Step);
        Assert.False(local.Busy);
    }

    [Fact]
    public void TheBattlesOptionsKeyIsItsOwnAndTheMenusKnowItsDepthAndWhoseTurnItIs()
    {
        var campaign = Briefing();
        List<(CampaignMenu, BattleMenuState?)> opened = [];
        var layer = ScreenHarness.BattleLayer(options: UserOptions.Defaults.With("keyGeoOptions", "111").With("keyBattleOptions", "112"));
        var client = Client(campaign, [], out _, out var local, layer: layer, adjust: setup => setup with { Menu = (menu, battle) => opened.Add((menu, battle)) });
        using var session = local;
        client.Tick(Step);
        Key(client, 13);
        client.Tick(Step);
        Key(client, 27);
        Key(client, ' ');
        client.Tick(Step);
        client.Tick(Step);
        Assert.IsType<BattlescapeClient>(client.Screens.Top);
        Battle(campaign).Depth = 2;
        Battle(campaign).MarkChanged();
        client.Tick(Step);
        Key(client, 'o');
        // The options key is a button's: with Shift held it does nothing.
        Key(client, 'p', InputKeyModifiers.LeftShift);
        Assert.Empty(opened);
        Key(client, 'p');
        Assert.Equal((CampaignMenu.Pause, new BattleMenuState(2, PlayerTurn: true, Busy: false)), Assert.Single(opened));
        Battle(campaign).Side = BattleFaction.Hostile;
        Battle(campaign).MarkChanged();
        client.Tick(Step);
        opened.Clear();
        Key(client, 'p');
        Assert.Equal((CampaignMenu.Pause, new BattleMenuState(2, PlayerTurn: false, Busy: false)), Assert.Single(opened));
    }

    [Fact]
    public void TheGeoscapeClientKeepsTheBattleContextAndStatusWhileTheAiTurnRunsAndTheBattleScreenStaysUp()
    {
        var saves = new List<CampaignSaveKind>();
        var campaign = Briefing();
        var client = Client(campaign, saves, out var host, out var local);
        using var session = local;
        client.Tick(Step);
        Key(client, 13);
        client.Tick(Step);
        Key(client, 27);
        Key(client, ' ');
        client.Tick(Step);
        client.Tick(Step);
        var screen = Assert.IsType<BattlescapeClient>(client.Screens.Top);
        var scheduler = new ManualSessionScheduler();
        host.Scheduler = scheduler;
        Battle(campaign).Turn = 4;
        saves.Clear();
        var context = client.BattleContext;
        var status = client.Status;
        Assert.NotNull(context);

        Key(client, 'e');

        // Busy is not "no battle": a poll that read the busy session's null overview would drop the context and write the refusal as the status,
        // so every tick skips it; the screen stays and no autosave is asked for yet.
        Assert.True(local.Busy);
        for (var tick = 0; tick < 3; tick++) client.Tick(Step);
        Assert.Same(context, client.BattleContext);
        Assert.Equal(status, client.Status);
        Assert.Same(screen, client.Screens.Top);
        Assert.True(screen.Model.EndTurnOpen);
        Assert.Empty(saves);

        Assert.True(scheduler.RunNext());
        client.Tick(Step);
        Assert.False(local.Busy);
        Assert.Equal([CampaignSaveKind.BattleTurnOne], saves);
        Assert.Equal((BattleFaction.Player, 5), (Battle(campaign).Side, Battle(campaign).Turn));
    }

    private sealed record Background : IBackgroundCommand;

    /// <summary>
    /// The app's quick save and quick load go through <see cref="HostSaveGuard"/> (ADR 0043): while a background command runs, F5 and a confirmed F9 are refused before
    /// they read the campaign and the refusal is the geoscape's status line, as the app shows it; once the run is completed the save goes through.
    /// </summary>
    [Fact]
    public void TheAppsSaveAndLoadWhileARunIsOpenAreRefusedIntoTheGeoscapesStatus()
    {
        var saves = new List<CampaignSaveKind>();
        var (written, loaded) = (0, 0);
        var client = Client(Briefing(), saves, out var host, out var local,
            save: session => () => HostSaveGuard.Save(session, () => written++),
            load: session => () => HostSaveGuard.Load<CampaignUiSession>(session, () => { loaded++; throw new InvalidOperationException("loaded"); }));
        using var handle = local;
        var scheduler = new ManualSessionScheduler();
        host.Scheduler = scheduler;
        local.Submit(new Background());
        Assert.True(local.Busy);
        const string refused = SessionReasons.CommandRunning + ": the AI's turn is running; ";

        Key(client, 0x4000003E);
        Assert.Equal(refused + "save when it ends.", client.Status);
        Key(client, 0x40000042);
        Assert.Equal(refused + "load when it ends.", client.Status);
        Assert.Equal((0, 0), (written, loaded));

        Assert.True(scheduler.RunNext());
        Assert.True(local.Busy);
        Key(client, 0x4000003E);
        Assert.Equal(0, written);
        host.Pump(TimeSpan.Zero);
        Assert.False(local.Busy);
        Key(client, 0x4000003E);
        Assert.Equal("Campaign saved.", client.Status);
        Assert.Equal(1, written);
    }

    [Fact]
    public void TheGeoscapeDropsTheEventStreamWhileThereIsNoBattle()
    {
        // The port keeps the player's stream until it is taken and only a battle replays it: a campaign played on the geoscape must not grow it.
        var campaign = TestFixtures.CreateLogisticsCampaign(Requested(Rules, "UFO_CRAFTED", []).Campaign.Content, "Stream");
        var site = campaign.QueryBaseSites(true).First(static site => site.Longitude != 0 || site.Latitude != 0);
        campaign.Execute(new PlaceStartingBase(0, "Alpha", site.Longitude, site.Latitude));
        var client = Client(campaign, [], out var host, out var local);
        using var session = local;
        local.Execute(new SelectClockSpeed(CampaignTimeSpeed.OneMinute));
        var time = campaign.QueryOverview().Time;
        for (var step = 0; step < 20; step++)
        {
            host.Pump(SessionClock.GeoClock);
            client.Tick(SessionClock.GeoClock);
        }
        Assert.NotEqual(time, campaign.QueryOverview().Time);
        // At most the last tick's own step, heard after its poll, is left.
        Assert.InRange(local.TakeEvents().Count, 0, 1);
    }

    [Fact]
    public void TheHostPointsTheBattlesAutosaveRequestAndFeedAtTheSessionsOwn()
    {
        var saves = new List<CampaignSaveKind>();
        var campaign = Briefing();
        var client = Client(campaign, saves, out _, out var local);
        using var session = local;
        client.Tick(Step);
        Key(client, 13);
        client.Tick(Step);
        Key(client, 27);
        Key(client, ' ');
        client.Tick(Step);
        client.Tick(Step);
        Assert.Equal([CampaignSaveKind.BattleTurnOne], saves);
        // A turn another player ended reaches the screen through the feed the host attached: the next-turn screen of its side change opens.
        client.BattleContext!.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new NextTurnScreenPushed(2, BattleFaction.Player)]));
        client.Tick(Step);
        ScreenHarness.LayerTop<NextTurnState>(client.Screens);
        Key(client, ' ');
        client.Tick(Step);
        Assert.IsType<BattlescapeClient>(client.Screens.Top);
        // Turn 5 of X-COM asks for the autosave (every fifth turn), which the host answers as it answers turn 1's, and the turn another player ended asked for none.
        Battle(campaign).Turn = 4;
        Key(client, 'e');
        Assert.Equal([CampaignSaveKind.BattleTurnOne, CampaignSaveKind.BattleTurnOne], saves);
        Assert.Equal((BattleFaction.Player, 5), (Battle(campaign).Side, Battle(campaign).Turn));
    }

    [Fact]
    public void APlayerWhoControlsNoUnitOfTheBattleGetsTheSessionsRefusalAsTheStatusAndNoScreen()
    {
        var saves = new List<CampaignSaveKind>();
        var campaign = Briefing();
        var client = Client(campaign, saves, out _, out var local, player: new PlayerId(5));
        using var session = local;
        client.Tick(Step);
        Assert.Equal(0, client.Screens.Count);
        Assert.Equal(SessionReasons.PlayerHasNoSlot, client.Status);
    }

    [Fact]
    public void TheCampaignsBattlePreflightHaltsTheSessionClockAndAnAdvanceIsRefused()
    {
        // No advance during a battle, through the real clock path: the campaign's own `battle.in-progress` preflight (not a client's cover)
        // refuses the advance, which halts the clock until a speed is selected.
        var campaign = Briefing();
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        using var local = host.Attach(PlayerId.Local);
        var time = campaign.QueryOverview().Time;
        Assert.False(host.Clock.Covered);
        var step = host.Clock.Tick(SessionClock.GeoClock);
        Assert.Equal(0, step.Ticks);
        Assert.Contains("battle is in progress", step.BlockedReason, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(time, campaign.QueryOverview().Time);
        Assert.False(host.Clock.Running);
        // A manual advance of a halted clock is the session's refusal; after a speed is selected the rules refuse it again.
        Assert.Equal(SessionReasons.ClockHalted, Assert.IsType<CampaignActionBlocked>(Assert.Single(host.Clock.Advance(1).Events)).Code);
        host.Clock.Select(CampaignTimeSpeed.FiveSeconds);
        Assert.Contains("battle is in progress", host.Clock.Advance(1).Events.OfType<CampaignActionBlocked>().First().Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(time, campaign.QueryOverview().Time);
    }

    [Fact]
    public void ABattleUnitCommandFromAPlayerWhoDoesNotControlTheUnitIsRefusedBySessionAndNothingChanges()
    {
        var campaign = Briefing();
        campaign.Execute(new ConfirmBriefing());
        campaign.Execute(new StartFirstTurn());
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        host.UseCampaign(campaign);
        using var local = host.Attach(PlayerId.Local);
        using var guest = host.Attach(new PlayerId(7));
        var battle = campaign.GetQuery<IBattleQuery>()!.QueryBattle(BattleViewer.LocalPlayer)!;
        var unit = battle.Units.First(candidate => candidate.Faction == BattleFaction.Player && candidate.ControllerSlot == 0).Id;
        var before = campaign.GetQuery<IBattleViewQuery>()!.QuerySelection(BattleViewer.LocalPlayer)!.SelectedUnitId;
        Assert.Equal(SessionReasons.UnitNotControlled, Assert.IsType<CampaignActionBlocked>(Assert.Single(guest.Execute(new SelectUnit(unit)).Events)).Code);
        Assert.Equal(before, campaign.GetQuery<IBattleViewQuery>()!.QuerySelection(BattleViewer.LocalPlayer)!.SelectedUnitId);
        Assert.IsType<UnitSelected>(Assert.Single(local.Execute(new SelectUnit(unit)).Events));
    }

    [Fact]
    public void TheTurnOneSaveDoesNotDependOnATickSeeingThePhaseBetween()
    {
        // NextTurnState::close sets the autosave: confirming the briefing and closing the inventory between two ticks still saves once.
        var saves = new List<CampaignSaveKind>();
        var campaign = Briefing();
        var client = Client(campaign, saves, out _, out var local);
        using var session = local;
        client.Tick(Step);
        Key(client, 13);
        Key(client, 27);
        Assert.Equal([CampaignSaveKind.BattleTurnOne], saves);
        client.Tick(Step);
        client.Tick(Step);
        Assert.Equal([CampaignSaveKind.BattleTurnOne], saves);
    }

    [Fact]
    public void TheTurnOneSaveReloadsIntoTheSameBattlescapeWithoutAnotherSave()
    {
        // The two halves together: the host requests the save on the first turn, and a client over the reloaded save opens the battle.
        var saves = new List<CampaignSaveKind>();
        var campaign = Briefing();
        var client = Client(campaign, saves, out _, out var local);
        using var session = local;
        client.Tick(Step);
        Key(client, 13);
        Key(client, 27);
        Assert.Equal([CampaignSaveKind.BattleTurnOne], saves);
        var selected = campaign.GetQuery<IBattleViewQuery>()!.QuerySelection(BattleViewer.LocalPlayer)!.SelectedUnitId;
        var restored = CampaignState.Restore(campaign.Capture(), campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), TerrainFiles());
        var reloadedSaves = new List<CampaignSaveKind>();
        var reloaded = Client(restored, reloadedSaves, out _, out var again);
        using var secondSession = again;
        reloaded.Tick(Step);
        Assert.IsType<BattlescapeClient>(reloaded.Screens.Top);
        Assert.Equal(selected, reloaded.BattleContext!.Model.SelectedUnitId);
        reloaded.Tick(Step);
        Assert.Empty(reloadedSaves);
    }

    [Fact]
    public void ABriefingSavedAndReloadedKeepsItsLinesAndAClientsEmptyOnesDoNotReplaceThem()
    {
        // The save holds the lines the first open named; the client of the loaded save has no request to compose them from.
        var saves = new List<CampaignSaveKind>();
        var campaign = Requesting();
        static string Localize(string text) => text switch { "STR_CRAFT_" => "Craft: {0}", "STR_BASE_UC_" => "Base: {0}", _ => text };
        var client = Client(campaign, saves, out _, out var local, Localize);
        using var session = local;
        Key(client, 13);
        client.Tick(Step);
        ScreenHarness.LayerTop<BriefingState>(client.Screens);
        var named = campaign.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!;
        // BriefingState: tr("STR_CRAFT_").arg(craft name).
        Assert.StartsWith("Craft: ", named.CraftOrBaseName, StringComparison.Ordinal);
        Assert.DoesNotContain("{0}", named.CraftOrBaseName, StringComparison.Ordinal);
        var restored = CampaignState.Restore(campaign.Capture(), campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), TerrainFiles());
        var reloaded = Client(restored, [], out _, out var again, Localize);
        using var secondSession = again;
        reloaded.Tick(Step);
        ScreenHarness.LayerTop<BriefingState>(reloaded.Screens);
        var kept = restored.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!;
        Assert.Equal((named.TargetName, named.CraftOrBaseName), (kept.TargetName, kept.CraftOrBaseName));
    }

    [Fact]
    public void ABattleLoadedRunningOpensTheBattlescapeWithoutTheTurnOneSave()
    {
        var saves = new List<CampaignSaveKind>();
        var campaign = Briefing();
        campaign.Execute(new ConfirmBriefing());
        campaign.Execute(new StartFirstTurn());
        var client = Client(campaign, saves, out _, out var local);
        using var session = local;
        client.Tick(Step);
        Assert.IsType<BattlescapeClient>(client.Screens.Top);
        Assert.Empty(saves);
    }

    [Fact]
    public void ADeploymentRequestAsksToStartTheBattleAndOkStartsIt()
    {
        var (campaign, request) = Requested(Rules, "UFO_CRAFTED", [new("VEHICLE", 0), new("VEHICLE_B", 0)]);
        var popup = GeoscapeNotifications.DescribeAll(new DeploymentRequested(request), campaign.GetQuery<ICampaignWorldQuery>()!.QueryWorld(),
            static text => text, campaign.Content.RuntimeRules, 0).Single();
        var ok = Assert.Single(popup.Actions);
        Assert.IsType<StartBattle>(ok.Command);
        Assert.True(ok.OkKey);
    }

    private static CampaignState Requesting()
    {
        var (campaign, _) = Requested(Rules, "UFO_CRAFTED", [new("VEHICLE", 0), new("VEHICLE_B", 0)]);
        return campaign;
    }

    [Fact]
    public void OkOnTheStartPopupStartsTheBattleAndTheBriefingCarriesTheRequestsLines()
    {
        var saves = new List<CampaignSaveKind>();
        var campaign = Requesting();
        var client = Client(campaign, saves, out _, out var local);
        using var session = local;
        Assert.Equal("Start the battle", Assert.Single(client.Popups).Title);
        Key(client, 13);
        Assert.Empty(client.Popups);
        Assert.NotNull(campaign.GetQuery<IBattleQuery>()!.QueryBattle(BattleViewer.LocalPlayer));
        client.Tick(Step);
        ScreenHarness.LayerTop<BriefingState>(client.Screens);
        var briefing = campaign.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!;
        // BriefingState names the craft that landed, or the base; the request carried one of them.
        Assert.NotEqual("", briefing.CraftOrBaseName);
    }

    [Fact]
    public void ARefusedStartShowsTheReasonAndOffersTheRequestAgain()
    {
        var saves = new List<CampaignSaveKind>();
        var campaign = Requesting();
        campaign.BattleTerrainFiles = null;
        var client = Client(campaign, saves, out _, out var local);
        using var session = local;
        Key(client, 13);
        // The refusal comes first; once read, the start popup returns because the request still holds the clock.
        Assert.NotEqual("Start the battle", client.Popups[0].Title);
        Key(client, 13);
        Assert.Equal("Start the battle", Assert.Single(client.Popups).Title);
        Assert.Null(campaign.GetQuery<IBattleQuery>()!.QueryBattle(BattleViewer.LocalPlayer));
    }
}
