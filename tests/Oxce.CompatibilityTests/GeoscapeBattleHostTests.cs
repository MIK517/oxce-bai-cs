using System.Reflection;
using Oxce.Core.Graphics;
using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Audio;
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
using Oxce.Resources;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 3 S6b: the host loop opens a generated battle's screens above the geoscape, the screens cover the host clock, and
/// the turn-1 save of <c>BattlescapeState::init</c> is requested when the first turn starts.
/// </summary>
public sealed class GeoscapeBattleHostTests
{
    /// <summary>keyBattleEndTurn's default.</summary>
    private const uint EndTurnKey = 8;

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
        var content = BattleScreenMods.Shared.Of(campaign);
        var setup = new GeoscapeClientSetup(CampaignUiSession.ForCampaign(local, local, local) with { BattleFeed = new BattleSessionFeed(local) },
            campaign.Content.RuntimeRules, assets, IndexedInterfaceFont.Create(), localize ?? (static text => text))
        {
            SaveRequested = (request, _) => saves.Add(request.Kind),
            Layer = layer ?? Layer(campaign),
            BattleContent = content.Screen,
            SkipNextTurnScreen = skipNextTurnScreen,
            Save = save?.Invoke(host),
            Load = load?.Invoke(host),
        };
        var client = new GeoscapeClient(adjust is null ? setup : adjust(setup));
        // The application shows the geoscape as the bottom of its stack.
        client.Setup.Layer!.Screens!.Push(new LegacyLoopState(client.Setup.Layer, client));
        return client;
    }

    /// <summary>The application's context with the pictures of the campaign's battle.</summary>
    private static ScreenContext Layer(CampaignState campaign, IReadOnlyDictionary<string, string>? strings = null, Func<long>? clock = null, UserOptions? options = null) =>
        ScreenHarness.BattleLayer(strings, clock, BattleScreenMods.Shared.Of(campaign).Presentation, options: options);

    private static CampaignState Briefing()
    {
        var (campaign, _) = Requested(Rules, "UFO_CRAFTED", [new("VEHICLE", 0), new("VEHICLE_B", 0)]);
        Started(campaign);
        return campaign;
    }

    internal static void Key(GeoscapeClient client, uint key, InputKeyModifiers modifiers = InputKeyModifiers.None) =>
        client.Battle.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, modifiers));

    [Fact]
    public void TheHostLoopOpensTheBriefingAboveTheGeoscapeAndTheScreensCoverTheClock()
    {
        var saves = new List<CampaignSaveKind>();
        var campaign = Briefing();
        var client = Client(campaign, saves, out var host, out var local);
        using var session = local;
        Assert.Equal(0, client.Battle.Count);
        client.Pass(Step);
        ScreenHarness.LayerTop<BriefingState>(client.Battle);
        Assert.True(host.Clock.Covered);
        var time = campaign.QueryOverview().Time;
        for (var tick = 0; tick < 3; tick++) client.Pass(Step);
        Assert.Equal(time, campaign.QueryOverview().Time);
        // The same screen is not pushed again while it stays open.
        Assert.Equal(1, client.Battle.Count);
        Assert.Empty(saves);
    }

    [Fact]
    public void TheSkipNextTurnScreenOptionReachesTheFirstTurnsScreenWhichClosesItselfAfterItsDelay()
    {
        foreach (var skip in new[] { true, false })
        {
            var now = 0L;
            var campaign = Briefing();
            var client = Client(campaign, [], out _, out var local, skipNextTurnScreen: skip, layer: Layer(campaign, clock: () => now));
            using var session = local;
            client.Pass(Step);
            Key(client, 13);
            client.Pass(Step);
            Key(client, 27);
            ScreenHarness.LayerTop<NextTurnState>(client.Battle);
            // skipNextTurnScreen: a screen without a message or an alert closes after its 500 ms; without the option it waits for a press.
            now = NextTurnState.Delay + 1;
            client.Pass(Step);
            client.Pass(Step);
            Assert.Equal(skip, client.Battle.Top is BattlescapeState);
        }
    }

    [Fact]
    public void TheHostGivesTheBattleThePanicOptionTheBackgroundsFrequencyAndTheMastersVersion()
    {
        var campaign = Briefing();
        var client = Client(campaign, [], out _, out var local,
            layer: Layer(campaign, new Dictionary<string, string> { ["STR_OPENXCOM"] = "OXCE {0}" }),
            adjust: static setup => setup with { HideUnseenPanics = true, HiddenMovementBackgroundChangeFrequency = 3, VersionDisplay = "7.5" });
        using var session = local;
        client.Pass(Step);
        var battle = client.BattleContext!;
        Assert.Equal((true, 3, "7.5"), (battle.HideUnseenPanics, battle.HiddenMovementBackgroundChangeFrequency, battle.VersionDisplay));
        Key(client, 13);
        client.Pass(Step);
        Key(client, 27);
        Assert.Equal("OXCE 7.5", ScreenHarness.LayerTop<NextTurnState>(client.Battle).Title.Content);
    }

    [Fact]
    public void NewOptionsReachTheOpenBattlesStringsOptionsAndLayer()
    {
        var campaign = Briefing();
        var layer = Layer(campaign, new Dictionary<string, string> { ["STR_SAMPLE"] = "English" });
        var client = Client(campaign, [], out _, out var local, layer: layer);
        using var session = local;
        client.Pass(Step);
        var battle = client.BattleContext!;
        Assert.Equal((false, 1), (battle.HideUnseenPanics, battle.HiddenMovementBackgroundChangeFrequency));

        // OptionsBaseState::restart over the battle: the application's context has its keys already and the composition gives the clients their strings.
        client.UseOptions(client.Setup with
        {
            Localize = static key => "DE " + key,
            SkipNextTurnScreen = true,
            HideUnseenPanics = true,
            HiddenMovementBackgroundChangeFrequency = 3,
        });
        Assert.Same(battle, client.BattleContext);
        Assert.Same(layer, client.Setup.Layer);
        Assert.Equal(("DE STR_SAMPLE", "DE STR_SAMPLE"), (client.Setup.Localize("STR_SAMPLE"), battle.Localize("STR_SAMPLE")));
        Assert.Equal((true, true, 3), (battle.SkipNextTurnScreen, battle.HideUnseenPanics, battle.HiddenMovementBackgroundChangeFrequency));
    }

    [Fact]
    public void TheFirstTurnRequestsTheTurnOneSaveOnceAndTheBattlescapeFollows()
    {
        var saves = new List<CampaignSaveKind>();
        var campaign = Briefing();
        var client = Client(campaign, saves, out _, out var local);
        using var session = local;
        client.Pass(Step);
        Key(client, 13);
        client.Pass(Step);
        Assert.IsType<InventoryState>(client.Battle.Top);
        Assert.Empty(saves);
        Key(client, 27);
        // The first turn's screen, which the briefing left under the inventory, shows over the battlescape.
        ScreenHarness.LayerTop<NextTurnState>(client.Battle);
        Key(client, ' ');
        Assert.IsType<BattlescapeState>(client.Battle.Top);
        client.Pass(Step);
        client.Pass(Step);
        Assert.Equal([CampaignSaveKind.BattleTurnOne], saves);
    }

    [Fact]
    public void TheHostGivesTheBattlesWindowsAfterTheDebriefingTheSessionsQueriesTheBaseNamesAndTheBaseScreens()
    {
        var campaign = Briefing();
        campaign.BaseStates.Add(new CampaignState.BaseState(9, "BASE_B", 0, 0, [], [], [], [], 0, 0));
        var loads = 0;
        var client = Client(campaign, [], out _, out var local, load: _ => () => throw new InvalidOperationException("load " + ++loads));
        using var session = local;
        client.Pass(Step);
        Key(client, 13);
        client.Pass(Step);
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
        var depth = client.Battle.Count;
        after.OpenBase(owner.Id);
        Assert.Equal(depth + 1, client.Battle.Count);
        var bases = Assert.IsType<CampaignLogisticsClient>(client.Battle.Top);
        // A load would replace the campaign under the battle's windows: there is none, although the host has one.
        Key(client, 0x40000042);
        Key(client, 'y');
        Assert.Equal(0, loads);
        Assert.Same(bases, client.Battle.Top);
        // Closed, they show the battle's window again.
        for (var guard = 0; guard < 5 && client.Battle.Top is CampaignLogisticsClient; guard++) Key(client, 27);
        Assert.Equal(depth, client.Battle.Count);
        Assert.IsType<InventoryState>(client.Battle.Top);
    }

    [Fact]
    public void TheBattlesKeysOpenTheApplicationsMenusAlsoWhileTheAiTurnRuns()
    {
        var campaign = Briefing();
        List<(CampaignMenu, BattleMenuState?)> opened = [];
        var client = Client(campaign, [], out var host, out var local, adjust: setup => setup with { Menu = (menu, battle) => opened.Add((menu, battle)) });
        using var session = local;
        client.Pass(Step);
        Key(client, 13);
        client.Pass(Step);
        Key(client, 27);
        Key(client, ' ');
        client.Pass(Step);
        client.Pass(Step);
        var screen = Assert.IsType<BattlescapeState>(client.Battle.Top);
        // The screens before the battlescape have no menu.
        Assert.Empty(opened);
        uint[] keys = [27, 0x4000003E, 0x4000003F, 0x40000042];
        CampaignMenu[] menus = [CampaignMenu.Pause, CampaignMenu.QuickSave, CampaignMenu.InstantSave, CampaignMenu.QuickLoad];
        foreach (var key in keys) Key(client, key);
        Assert.Equal(menus.Select(static menu => (menu, (BattleMenuState?)new BattleMenuState(0, PlayerTurn: true, Busy: false))), opened);
        Assert.Equal("", client.BattleContext!.Model.Message);

        var scheduler = new ManualSessionScheduler();
        host.Scheduler = scheduler;
        opened.Clear();
        Key(client, EndTurnKey);
        Assert.True(client.BattleContext!.Model.EndTurnOpen);
        foreach (var key in keys) Key(client, key);
        Assert.Equal(menus, opened.Select(static menu => menu.Item1));
        Assert.All(opened, static menu => Assert.True(menu.Item2!.Busy));
        Assert.True(scheduler.RunNext());
        client.Pass(Step);
        Assert.False(local.Busy);
    }

    [Fact]
    public void TheBattlesOptionsKeyIsItsOwnAndTheMenusKnowItsDepthAndWhoseTurnItIs()
    {
        var campaign = Briefing();
        List<(CampaignMenu, BattleMenuState?)> opened = [];
        Battle(campaign).Depth = 2;
        var layer = Layer(campaign, options: UserOptions.Defaults.With("keyGeoOptions", "111").With("keyBattleOptions", "112"));
        var client = Client(campaign, [], out _, out var local, layer: layer, adjust: setup => setup with { Menu = (menu, battle) => opened.Add((menu, battle)) });
        using var session = local;
        client.Pass(Step);
        Key(client, 13);
        client.Pass(Step);
        Key(client, 27);
        Key(client, ' ');
        client.Pass(Step);
        client.Pass(Step);
        Assert.IsType<BattlescapeState>(client.Battle.Top);
        Key(client, 'o');
        // The options key is a button's: with Shift held it does nothing.
        Key(client, 'p', InputKeyModifiers.LeftShift);
        Assert.Empty(opened);
        Key(client, 'p');
        Assert.Equal((CampaignMenu.Pause, new BattleMenuState(2, PlayerTurn: true, Busy: false)), Assert.Single(opened));
        client.BattleContext!.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new BattleSideChanged(1, BattleFaction.Hostile)]));
        client.Pass(Step);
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
        client.Pass(Step);
        Key(client, 13);
        client.Pass(Step);
        Key(client, 27);
        Key(client, ' ');
        client.Pass(Step);
        client.Pass(Step);
        var screen = Assert.IsType<BattlescapeState>(client.Battle.Top);
        var scheduler = new ManualSessionScheduler();
        host.Scheduler = scheduler;
        Battle(campaign).Turn = 4;
        saves.Clear();
        var context = client.BattleContext;
        var status = client.Status;
        Assert.NotNull(context);

        Key(client, EndTurnKey);

        // Busy is not "no battle": a poll that read the busy session's null overview would drop the context and write the refusal as the status,
        // so every tick skips it; the screen stays and no autosave is asked for yet.
        Assert.True(local.Busy);
        for (var tick = 0; tick < 3; tick++) client.Pass(Step);
        Assert.Same(context, client.BattleContext);
        Assert.Equal(status, client.Status);
        Assert.Same(screen, client.Battle.Top);
        Assert.True(client.BattleContext!.Model.EndTurnOpen);
        Assert.Empty(saves);

        Assert.True(scheduler.RunNext());
        client.Pass(Step);
        Assert.False(local.Busy);
        ShowXcomsTurn(client);
        Assert.Equal([CampaignSaveKind.BattleTurnOne], saves);
        Assert.Equal((BattleFaction.Player, 5), (Battle(campaign).Side, Battle(campaign).Turn));
    }

    /// <summary>Plays the run on to X-COM's screen, below which the turn's save is asked for.</summary>
    private static void ShowXcomsTurn(GeoscapeClient client)
    {
        for (var guard = 0; guard < 200; guard++)
        {
            if (client.Battle.Top is NextTurnState { Notice.Side: BattleFaction.Player }) return;
            if (client.Battle.Top is BattlescapeState) client.Pass(Step);
            else Key(client, ' ');
        }
        Assert.Fail("X-COM's turn was not shown.");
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
        // The port keeps the player's stream until it is taken and only a battle shows it: a campaign played on the geoscape must not grow it.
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
            client.Pass(SessionClock.GeoClock);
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
        client.Pass(Step);
        Key(client, 13);
        client.Pass(Step);
        Key(client, 27);
        Key(client, ' ');
        client.Pass(Step);
        client.Pass(Step);
        Assert.Equal([CampaignSaveKind.BattleTurnOne], saves);
        // A turn another player ended reaches the screen through the feed the host attached: the next-turn screen of its side change opens.
        client.BattleContext!.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new NextTurnScreenPushed(2, BattleFaction.Player)]));
        client.Pass(Step);
        ScreenHarness.LayerTop<NextTurnState>(client.Battle);
        Key(client, ' ');
        client.Pass(Step);
        Assert.IsType<BattlescapeState>(client.Battle.Top);
        // Turn 5 of X-COM asks for the autosave (every fifth turn), which the host answers as it answers turn 1's, and the turn another player ended asked for none.
        Battle(campaign).Turn = 4;
        Key(client, EndTurnKey);
        ShowXcomsTurn(client);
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
        client.Pass(Step);
        Assert.Equal(0, client.Battle.Count);
        Assert.Equal(SessionReasons.PlayerHasNoSlot, client.Status);
    }

    [Fact]
    public void APlayerWithoutAUnitEntersTheWorldWhenTheLoadedBattleIsOver()
    {
        var campaign = Briefing();
        campaign.Execute(new ConfirmBriefing());
        campaign.Execute(new StartFirstTurn());
        var client = Client(campaign, [], out _, out var local, player: new PlayerId(5));
        using var session = local;
        client.Pass(Step);
        Assert.Equal((SessionReasons.PlayerHasNoSlot, false), (client.Status, client.Idle));
        var unit = Battle(campaign).Units.First(static unit => unit.Faction == BattleFaction.Player).Id;
        Assert.Contains(campaign.Execute(new AbortMission(unit)).Events, static raised => raised is BattleOutcomePending);
        Assert.Contains(campaign.Execute(new FinishBattle()).Events, static raised => raised is MissionDebriefed);
        client.Pass(Step);
        Assert.Equal("", client.Status);
        Assert.True(client.Idle);
    }

    [Fact]
    public void ABattleOnAGeoscapeWithoutTheApplicationsContextIsRefusedByName()
    {
        // The geoscape is built before the application shows it (ShowOn).
        var campaign = Briefing();
        var shown = Client(campaign, [], out _, out var local);
        using var session = local;
        var client = new GeoscapeClient(shown.Setup with { Layer = null });
        Assert.Contains("GeoscapeClientSetup.Layer", Assert.Throws<InvalidOperationException>(() => client.Tick(Step)).Message, StringComparison.Ordinal);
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
        client.Pass(Step);
        Key(client, 13);
        Key(client, 27);
        Assert.Equal([CampaignSaveKind.BattleTurnOne], saves);
        client.Pass(Step);
        client.Pass(Step);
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
        client.Pass(Step);
        Key(client, 13);
        Key(client, 27);
        Assert.Equal([CampaignSaveKind.BattleTurnOne], saves);
        var selected = campaign.GetQuery<IBattleViewQuery>()!.QuerySelection(BattleViewer.LocalPlayer)!.SelectedUnitId;
        var restored = CampaignState.Restore(campaign.Capture(), campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), TerrainFiles());
        var reloadedSaves = new List<CampaignSaveKind>();
        var reloaded = Client(restored, reloadedSaves, out _, out var again);
        using var secondSession = again;
        reloaded.Pass(Step);
        Assert.IsType<BattlescapeState>(reloaded.Battle.Top);
        Assert.Equal(selected, reloaded.BattleContext!.Model.SelectedUnitId);
        reloaded.Pass(Step);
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
        client.Pass(Step);
        ScreenHarness.LayerTop<BriefingState>(client.Battle);
        var named = campaign.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!;
        // BriefingState: tr("STR_CRAFT_").arg(craft name).
        Assert.StartsWith("Craft: ", named.CraftOrBaseName, StringComparison.Ordinal);
        Assert.DoesNotContain("{0}", named.CraftOrBaseName, StringComparison.Ordinal);
        var restored = CampaignState.Restore(campaign.Capture(), campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), TerrainFiles());
        var reloaded = Client(restored, [], out _, out var again, Localize);
        using var secondSession = again;
        reloaded.Pass(Step);
        ScreenHarness.LayerTop<BriefingState>(reloaded.Battle);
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
        client.Pass(Step);
        Assert.IsType<BattlescapeState>(client.Battle.Top);
        Assert.Empty(saves);
    }

    [Fact]
    public void ALoadedBattleIsShownWithTheGeoscapeAtItsOwnBaseResolutionAndTheGeoscapeGetsItsBackAtTheEnd()
    {
        var campaign = Briefing();
        campaign.Execute(new ConfirmBriefing());
        campaign.Execute(new StartFirstTurn());
        // battlescapeScale 2: 640x400, twice the geoscape's.
        var layer = Layer(campaign, options: UserOptions.Defaults.With("battlescapeScale", "2"));
        var ended = 0;
        var client = Client(campaign, [], out var host, out var local, layer: layer, adjust: setup => setup with { BattleEnded = () => ended++ });
        using var session = local;
        (int, int) Base() => (layer.Display!.BaseWidth, layer.Display.BaseHeight);
        var stack = layer.Screens!;
        // LoadGameState: setState(GeoscapeState), then pushState(BattlescapeState), before either is initialised.
        client.ShowOn(layer);
        Assert.Equal(2, stack.States.Count);
        Assert.Same(client, Assert.IsType<LegacyLoopState>(stack.States[0]).Client);
        var screen = Assert.IsType<BattlescapeState>(client.Battle.Top);
        Assert.Equal((640, 400), Base());
        Assert.True(host.Clock.Covered);
        // Shown again, as after the options, the battle is not opened twice.
        client.ShowOn(layer);
        Assert.Same(screen, client.Battle.Top);
        Assert.Equal(2, stack.States.Count);

        Key(client, 'a');
        ScreenHarness.LayerTop<AbortMissionState>(client.Battle);
        Assert.Equal(((640, 400), 0), (Base(), ended));
        Key(client, 13);
        client.Pass(Step);
        // DebriefingState's constructor.
        Assert.IsType<DebriefingState>(client.Battle.Top);
        Assert.Equal(((320, 200), 1), (Base(), ended));
        Assert.True(host.Clock.Covered);
        for (var guard = 0; guard < 10 && client.Battle.Count != 0; guard++) Key(client, 13);
        Assert.Same(client, Assert.IsType<LegacyLoopState>(Assert.Single(stack.States)).Client);
        client.Pass(Step);
        Assert.Equal(((320, 200), 1), (Base(), ended));
        Assert.Null(client.BattleContext);
        Assert.False(client.BasesOpen);
        Assert.Equal("", client.Status + string.Join('|', client.Popups.SelectMany(static popup => popup.Lines)));
        Assert.False(host.Clock.Covered);
    }

    /// <summary><c>State::setWindowBackground</c>: a research of the campaign, or any in its debug mode, changes the debriefing's background; one that the rules do not have never does.</summary>
    [Theory]
    [InlineData(false, false, true, "BACK_HARNESS")]
    [InlineData(true, false, true, "BACK01.SCR")]
    [InlineData(false, true, true, "BACK01.SCR")]
    [InlineData(false, true, false, "BACK_HARNESS")]
    public void TheDebriefingsBackgroundFollowsTheCampaignsResearch(bool researched, bool debug, bool ruled, string background)
    {
        var (campaign, _) = Requested(Rules + (ruled ? "\nresearch:\n  - {name: STR_NEW_BACKGROUND, cost: 1, points: 1}\n" : ""), "UFO_CRAFTED", [new("VEHICLE", 0), new("VEHICLE_B", 0)],
            adjust: snapshot => snapshot with { DebugMode = debug, CompletedResearch = [.. snapshot.CompletedResearch, .. researched ? ["STR_NEW_BACKGROUND"] : Array.Empty<string>()] });
        Started(campaign);
        campaign.Execute(new ConfirmBriefing());
        campaign.Execute(new StartFirstTurn());
        var layer = Layer(campaign);
        var client = Client(campaign, [], out _, out var local, layer: layer);
        using var session = local;
        client.ShowOn(layer);
        Key(client, 'a');
        Key(client, 13);
        client.Pass(Step);
        Assert.Same(layer.Content.GetSurface(background), Assert.IsType<DebriefingState>(client.Battle.Top).Window.Background);
    }

    /// <summary>A mod's background asks the host for a research, which a session at work does not answer: what another player's finish leads to waits for it.</summary>
    [Fact]
    public void AnotherPlayersFinishHeardWhileTheSessionIsAtWorkOpensTheDebriefingAfterIt()
    {
        var campaign = Briefing();
        campaign.Execute(new ConfirmBriefing());
        campaign.Execute(new StartFirstTurn());
        var layer = Layer(campaign);
        var client = Client(campaign, [], out var host, out var local, layer: layer);
        using var session = local;
        client.ShowOn(layer);
        client.Pass(Step);
        var screen = Assert.IsType<BattlescapeState>(client.Battle.Top);
        var soldier = Battle(campaign).Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut);
        var heard = campaign.Execute(new AbortMission(soldier.Id)).Events.Concat(campaign.Execute(new FinishBattle()).Events).ToArray();
        Assert.Contains(heard, static raised => raised is MissionDebriefed);
        var end = BattleTestSupport.Occupy(host, local);
        client.BattleContext!.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, heard));
        for (var step = 0; step < 3; step++) client.Battle.Tick(Step);
        Assert.Same(screen, client.Battle.Top);
        end();
        client.Battle.Tick(Step);
        Assert.IsType<DebriefingState>(client.Battle.Top);
    }

    /// <summary>A client over a campaign whose battle this player has aborted: its debriefing is open.</summary>
    private static GeoscapeClient Debriefed(out CampaignState campaign, out CampaignSession host, out SessionHandle local)
    {
        campaign = Briefing();
        campaign.Execute(new ConfirmBriefing());
        campaign.Execute(new StartFirstTurn());
        var layer = Layer(campaign);
        var client = Client(campaign, [], out host, out local, layer: layer);
        client.ShowOn(layer);
        Key(client, 'a');
        Key(client, 13);
        client.Pass(Step);
        Assert.IsType<DebriefingState>(client.Battle.Top);
        return client;
    }

    [Fact]
    public void TheGlobesMusicComesBackAfterTheBattlesLastWindow()
    {
        var client = Debriefed(out var campaign, out _, out var local);
        using var session = local;
        using var audio = new AudioService(static () => null);
        client.Setup.Layer!.Audio = audio;
        for (var battle = 0; battle < 2; battle++)
        {
            for (var guard = 0; guard < 10 && client.Battle.Count != 0; guard++) Key(client, 13);
            client.Pass(Step);
            Assert.Equal("GMGEO", audio.Cues[^1].Set);
            if (battle != 0) break;
            // The next one begins straight from the globe, and is over without a debriefing.
            ((CampaignBattles)campaign.GetQuery<IBattleQuery>()!).SetBattle(Battle(Briefing()));
            client.Pass(Step);
            Assert.True(client.BasesOpen);
            audio.PlayMusic("BATTLE");
            ((CampaignBattles)campaign.GetQuery<IBattleQuery>()!).SetBattle(null);
            while (client.Battle.Count != 0) client.Setup.Layer!.Screens!.Pop();
        }
        Assert.Equal(["GMGEO", "BATTLE", "GMGEO"], audio.Cues.Where(static cue => cue.Set is "GMGEO" or "BATTLE").Select(static cue => cue.Set));
    }

    /// <summary>What is left of a base defense's sounds ends when a battle opens (Phase 8 branch 5 S13).</summary>
    [Fact]
    public void ABattleEndsTheSoundsOfTheDefensesThatAreStillToCome()
    {
        var client = Debriefed(out var campaign, out _, out var local);
        using var session = local;
        using var audio = new AudioService(static () => null);
        client.Setup.Layer!.Audio = audio;
        for (var guard = 0; guard < 10 && client.Battle.Count != 0; guard++) Key(client, 13);
        client.Pass(Step);
        typeof(GeoscapeClient).GetMethod("Notify", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(client,
            [new ICampaignEvent[] { new BaseDefenseFired(1, 0, "", BaseDefenseShotResult.Hit, 31, 32) }, false]);
        client.Pass(TimeSpan.FromMilliseconds(750));
        Assert.Equal(31, audio.Cues[^1].Index);
        ((CampaignBattles)campaign.GetQuery<IBattleQuery>()!).SetBattle(Battle(Briefing()));
        client.Pass(TimeSpan.FromMilliseconds(400));
        Assert.True(client.BasesOpen);
        ((CampaignBattles)campaign.GetQuery<IBattleQuery>()!).SetBattle(null);
        while (client.Battle.Count != 0) client.Setup.Layer!.Screens!.Pop();
        client.Pass(TimeSpan.FromSeconds(5));
        Assert.DoesNotContain(audio.Cues, static cue => cue.Index == 32);
    }

    /// <summary>A sound of a fight that waits for its samples is not heard over a battle's screens, neither the start's nor a shot's (Phase 8 branch 5 S13).</summary>
    [Theory]
    [InlineData(false, AudioCueOutcome.Missing)]
    [InlineData(true, AudioCueOutcome.Dropped)]
    public void ASoundOfAFightThatIsReadyWhenABattleHasOpenedIsDropped(bool opens, AudioCueOutcome outcome)
    {
        var client = Debriefed(out var campaign, out _, out var local);
        using var session = local;
        var loads = new BattleHeardTests.Held();
        using var audio = new AudioService(static () => new BattleHeardTests.Device(), loads: loads);
        client.Setup.Layer!.Audio = audio;
        // No set has any sound here: one that is looked for is missing.
        audio.SetContent(new SoundLibrary(client.Setup.Layer.Content.LoadSoundSets(UserOptions.Defaults)), RuntimeInterfaceSounds.Default with { DogfightStart = [30] });
        for (var guard = 0; guard < 10 && client.Battle.Count != 0; guard++) Key(client, 13);
        client.Pass(Step);
        typeof(GeoscapeClient).GetMethod("Notify", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(client,
            [new ICampaignEvent[] { new InterceptionAction(1, InterceptionFact.Began), new InterceptionAction(1, InterceptionFact.CraftFired, 31) }, false]);
        if (opens)
        {
            ((CampaignBattles)campaign.GetQuery<IBattleQuery>()!).SetBattle(Battle(Briefing()));
            client.Pass(Step);
            Assert.True(client.BasesOpen);
        }
        loads.Run();
        audio.Update();
        Assert.Equal([(30, outcome), (31, outcome)], audio.Cues.Where(static cue => cue.Index is 30 or 31).Select(static cue => (cue.Index, cue.Outcome)));
    }

    /// <summary>
    /// Another player confirms the next landing while this one reads its debriefing: the second battle opens for it once the last window of the first is gone, and not before.
    /// </summary>
    [Fact]
    public void ABattleThatFollowsWhileTheDebriefingIsOpenOpensAfterItsLastWindow()
    {
        var client = Debriefed(out var campaign, out var host, out var local);
        using var session = local;
        var first = client.BattleContext;
        ((CampaignBattles)campaign.GetQuery<IBattleQuery>()!).SetBattle(Battle(Briefing()));
        for (var step = 0; step < 3; step++) client.Pass(Step);
        Assert.IsType<DebriefingState>(client.Battle.Top);
        // Its windows cover the geoscape as before, whatever has followed.
        Assert.True(client.BasesOpen);
        Assert.False(client.TimeCanRun);
        client.ShowOn(client.Setup.Layer!);
        Assert.IsType<DebriefingState>(client.Battle.Top);
        for (var guard = 0; guard < 10 && client.Battle.Count != 0; guard++) Key(client, 13);
        client.Pass(Step);
        ScreenHarness.LayerTop<BriefingState>(client.Battle);
        Assert.NotSame(first, client.BattleContext);
        Assert.True(host.Clock.Covered);
    }

    /// <summary>
    /// What another player did while a menu covers this one's battlescape: he finished the battle, and began and finished more. Each debriefing is shown, the first in the battlescape's place and the others after its windows.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheEndingsHeardWithTheEndOfTheBattleOnTheScreenAreShownAfterIt(bool staged)
    {
        var campaign = Briefing();
        campaign.Execute(new ConfirmBriefing());
        campaign.Execute(new StartFirstTurn());
        var layer = Layer(campaign);
        var client = Client(campaign, [], out _, out var local, layer: layer);
        using var session = local;
        client.ShowOn(layer);
        client.Pass(Step);
        Assert.IsType<BattlescapeState>(client.Battle.Top);
        var soldier = Battle(campaign).Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut);
        var aborted = campaign.Execute(new AbortMission(soldier.Id)).Events;
        var finished = campaign.Execute(new FinishBattle()).Events;
        var first = Assert.Single(finished.OfType<MissionDebriefed>()).Report;
        var second = first with { DestroyBase = true, SoldiersCommended = [], DeadSoldiersCommended = [], EventOpened = false, Title = "SECOND" };
        void Heard(params ICampaignEvent[] events) => client.BattleContext!.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, events));
        Heard([.. aborted]);
        // A next stage that began meanwhile is over with the battle.
        if (staged) Heard(new BattleStarted("STR_UFO_CRASH_RECOVERY", "UFO_CRAFTED"));
        Heard([.. finished]);
        Heard(new BattleStarted("STR_UFO_CRASH_RECOVERY", "UFO_CRAFTED"));
        Heard(new MissionDebriefed(second));
        client.Pass(Step);
        Assert.Same(first, Assert.IsType<DebriefingState>(client.Battle.Top).Report);
        for (var guard = 0; guard < 10 && client.Battle.Count != 0; guard++) Key(client, 13);
        Assert.Equal(0, client.Battle.Count);
        client.Pass(Step);
        Assert.Same(second, Assert.IsType<DebriefingState>(client.Battle.Top).Report);
        Key(client, 13);
        client.Pass(Step);
        Assert.Equal((0, false, null), (client.Battle.Count, client.BasesOpen, client.BattleContext));
    }

    /// <summary>
    /// Two battles that other players begin and end while this one reads its debriefing: their debriefings open one after the other once its last window is gone, and before a battle that runs by then. One that ends
    /// the campaign shows its ending in the same way.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [InlineData(false, true)]
    public void TheEndingsHeardWhileTheDebriefingIsOpenAreShownAfterItsLastWindow(bool another, bool ends = false)
    {
        var client = Debriefed(out var campaign, out var host, out var local);
        using var session = local;
        var own = Assert.IsType<DebriefingState>(client.Battle.Top).Report;
        var plain = own with { DestroyBase = true, SoldiersCommended = [], DeadSoldiersCommended = [], EventOpened = false };
        MissionDebriefReport[] reports = [plain with { Title = "SECOND" }, plain with { Title = "THIRD" }];
        foreach (var report in reports)
        {
            client.BattleContext!.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new BattleStarted("STR_UFO_CRASH_RECOVERY", "UFO_CRAFTED")]));
            client.BattleContext!.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new MissionDebriefed(report)]));
        }
        var ended = new CampaignEnded(2) { Cutscene = "loseVideo" };
        if (ends) client.BattleContext!.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [ended]));
        // What this player's own command led to was shown when it ran.
        client.BattleContext!.Feed!.OnEvents(new SessionEvents(PlayerId.Local, null, [new MissionDebriefed(own)]));
        if (another) ((CampaignBattles)campaign.GetQuery<IBattleQuery>()!).SetBattle(Battle(Briefing()));
        client.Pass(Step);
        Assert.Same(own, Assert.IsType<DebriefingState>(client.Battle.Top).Report);
        for (var guard = 0; guard < 10 && client.Battle.Count != 0; guard++) Key(client, 13);
        Assert.Equal(0, client.Battle.Count);
        var end = BattleTestSupport.Occupy(host, local);
        client.Pass(Step);
        Assert.Equal(0, client.Battle.Count);
        end();
        client.Pass(Step);
        foreach (var report in reports)
        {
            Assert.Same(report, Assert.IsType<DebriefingState>(client.Battle.Top).Report);
            Assert.True(client.BasesOpen);
            Assert.True(host.Clock.Covered);
            Key(client, 13);
        }
        if (ends)
        {
            Assert.Same(ended, Assert.IsType<BattleEndingScreen>(client.Battle.Top).Ended);
            Key(client, 13);
        }
        client.Pass(Step);
        if (another) ScreenHarness.LayerTop<BriefingState>(client.Battle);
        else Assert.Equal((0, false, null), (client.Battle.Count, client.BasesOpen, client.BattleContext));
    }

    /// <summary>Another player's end of a turn in a battle that followed: the base screens over the first one's last windows answer a key with the refusal, and take it when the turn is done.</summary>
    [Theory]
    [InlineData(27u)]
    [InlineData((uint)'s')]
    public void AKeyInTheBaseScreensOverTheLastWindowsIsRefusedWhileTheSessionIsAtWork(uint key)
    {
        var client = Debriefed(out var campaign, out var host, out var local);
        using var session = local;
        client.BattleContext!.After!.OpenBase(campaign.QueryOverview().Bases[0].Id);
        var bases = Assert.IsType<CampaignLogisticsClient>(client.Battle.Top);
        var before = bases.PresentationRevision;
        var end = BattleTestSupport.Occupy(host, local);
        Key(client, key);
        Assert.Same(bases, client.Battle.Top);
        Assert.Equal((SessionReasons.CommandRunning, false), (bases.Message, bases.ExitRequested));
        Assert.Null(bases.Screen);
        Assert.True(bases.PresentationRevision > before);
        client.Pass(Step);
        end();
        client.Pass(Step);
        Assert.Equal("", bases.Message);
        Key(client, key);
        if (key == 27) Assert.IsType<DebriefingState>(client.Battle.Top);
        else Assert.NotNull(bases.Screen);
    }

    /// <summary>The same in the geoscape, which this player is in while another plays the battle: what asks the host waits, and nothing throws.</summary>
    [Fact]
    public void WhatAsksTheHostInTheGeoscapeIsRefusedWhileTheSessionIsAtWork()
    {
        var client = Debriefed(out _, out var host, out var local);
        using var session = local;
        for (var guard = 0; guard < 10 && client.Battle.Count != 0; guard++) Key(client, 13);
        client.Pass(Step);
        Assert.False(client.BasesOpen);
        void Refused(Action act)
        {
            var end = BattleTestSupport.Occupy(host, local);
            act();
            Assert.Equal(SessionReasons.CommandRunning, client.Status);
            client.Tick(Step);
            Assert.Equal(SessionReasons.CommandRunning, client.Status);
            end();
            client.Tick(Step);
            Assert.Equal("", client.Status);
        }
        var other = BattleTestSupport.Occupy(host, local);
        foreach (var key in "acdeghijklmopqrstuvwxyz0123456789.,+-\t") client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, InputKeyModifiers.None));
        other();
        client.Tick(Step);
        while (client.Popups.Count != 0) Press(27);
        void Press(uint key) => client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, InputKeyModifiers.None));
        void Globe() => client.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, 200, 200, 1, 1));

        Refused(() => Press('b'));
        Refused(() => Press('f'));
        Refused(() => Press('n'));
        // The press on a window of an interception, which this campaign has none of.
        Refused(() => typeof(GeoscapeClient).GetMethod("ExecuteInterception", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(client, [new RestoreInterception(1)]));
        Assert.Equal((0, null), (client.Popups.Count, client.PlacingBase));
        Press('f');
        Refused(() => Press(13));
        Assert.Single(client.Popups);
        Press(13);
        Assert.Empty(client.Popups);
        Press('n');
        Assert.False(client.PlacingBase);
        Refused(Globe);
        Assert.Empty(client.Popups);
    }

    /// <summary>Options that reach the geoscape while another player's command runs count at once, and what the geoscape names is named again when the host answers.</summary>
    [Fact]
    public void NewOptionsNameTheGeoscapeAgainOnceTheSessionIsDone()
    {
        var client = Debriefed(out _, out var host, out var local);
        using var session = local;
        for (var guard = 0; guard < 10 && client.Battle.Count != 0; guard++) Key(client, 13);
        client.Pass(Step);
        Assert.False(client.BasesOpen);
        // Another player's window has the time stand still, which would ask for the world too.
        using var other = host.Attach(new PlayerId(1));
        other.Execute(new ReportClockCover(true));
        client.Tick(Step);
        client.Tick(Step);
        var world = client.World;
        var end = BattleTestSupport.Occupy(host, local);
        client.UseOptions(client.Setup with { Localize = static key => "DE " + key, ShowEtaMode = 2 });
        Assert.Equal(("DE STR_SAMPLE", 2), (client.Setup.Localize("STR_SAMPLE"), client.Setup.ShowEtaMode));
        client.Tick(Step);
        Assert.Same(world, client.World);
        end();
        // The command moved nothing: only the options ask for the world again.
        client.Tick(Step);
        Assert.NotSame(world, client.World);
        world = client.World;
        client.Tick(Step);
        Assert.Same(world, client.World);
    }

    [Fact]
    public void TheBriefingHasTheGeoscapesBaseResolutionAndItsOkTheBattlescapes()
    {
        var campaign = Briefing();
        var layer = Layer(campaign, options: UserOptions.Defaults.With("battlescapeScale", "2"));
        var client = Client(campaign, [], out _, out var local, layer: layer);
        using var session = local;
        client.Pass(Step);
        ScreenHarness.LayerTop<BriefingState>(client.Battle);
        Assert.Equal(320, layer.BaseWidth);
        Key(client, 13);
        Assert.IsType<InventoryState>(client.Battle.Top);
        Assert.Equal(640, layer.BaseWidth);
    }

    // BattlescapeState::resize, whose state is on the stack from the inventory before the first turn on.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheBattlesScreensFollowAResizedWindow(bool firstTurn)
    {
        var campaign = Briefing();
        campaign.Execute(new ConfirmBriefing());
        if (firstTurn) campaign.Execute(new StartFirstTurn());
        // battlescapeScale 4: half the window's size.
        var layer = Layer(campaign, options: UserOptions.Defaults.With("battlescapeScale", "4").With("allowResize", "true"));
        var client = Client(campaign, [], out _, out var local, layer: layer);
        using var session = local;
        client.Pass(Step);
        Assert.Equal(firstTurn, client.Battle.Top is BattlescapeState);
        Assert.Equal(!firstTurn, client.Battle.Top is InventoryState);
        Assert.Equal((320, 200), (layer.BaseWidth, layer.BaseHeight));
        layer.Display!.Resize(1000, 600, layer.Screens!.States);
        Assert.Equal((500, 300), (layer.BaseWidth, layer.BaseHeight));
        // The inventory stays in the middle.
        if (client.Battle.Top is InventoryState inventory) Assert.Equal((90, 50, 90, 50), (inventory.Items.X, inventory.Items.Y, inventory.Background.X, inventory.Background.Y));
    }

    // InventoryState's constructor and destructor with maximizeInfoScreens.
    [Theory]
    [InlineData(true, 320)]
    [InlineData(false, 640)]
    public void TheInventoryIsShownAtTheOriginalBaseResolutionWithTheMaximizeOption(bool maximize, int width)
    {
        var campaign = Briefing();
        var layer = Layer(campaign, options: UserOptions.Defaults.With("battlescapeScale", "2").With("maximizeInfoScreens", maximize ? "true" : "false"));
        var client = Client(campaign, [], out _, out var local, layer: layer);
        using var session = local;
        client.Pass(Step);
        Key(client, 13);
        Assert.IsType<InventoryState>(client.Battle.Top);
        Assert.Equal(width, layer.BaseWidth);
        Key(client, 27);
        // The turn's screen is made at the battlescape's.
        Assert.Equal((640, 640), (layer.BaseWidth, ScreenHarness.LayerTop<NextTurnState>(client.Battle).Background.Width));
        Key(client, ' ');
        // A battle in progress, too, for a unit that has an inventory.
        Assert.True(client.BattleContext!.Model.Select(Battle(campaign).Units.First(static unit => unit.SoldierId is not null).Id));
        Key(client, 'i');
        Assert.IsType<InventoryState>(client.Battle.Top);
        Assert.Equal(width, layer.BaseWidth);
        Key(client, 27);
        Assert.IsType<BattlescapeState>(client.Battle.Top);
        Assert.Equal(640, layer.BaseWidth);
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
        client.Pass(Step);
        ScreenHarness.LayerTop<BriefingState>(client.Battle);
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
