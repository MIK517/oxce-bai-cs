using System.Reflection;
using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Engine;
using Oxce.Engine.Audio;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Oxce.TestSupport;
using Oxce.UnitTests.Formats;
using Oxce.UnitTests.Gameplay;
using Oxce.UnitTests.Resources;
using Xunit;

namespace Oxce.UnitTests.Engine;

public sealed class GeoscapeClientTests
{
    private static readonly TimeSpan Step = SessionClock.GeoClock;

    [Fact]
    public void TimeWaitsForTheFirstBaseThenRunsAtTheSelectedSpeed()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Geoscape");
        var client = Client(campaign, content);
        Assert.False(client.TimeCanRun);
        var start = campaign.QueryOverview().Time;
        client.Tick(Step);
        Assert.Equal(start, campaign.QueryOverview().Time);

        // A new game starts with BuildNewBaseState for the starting base: no cancel, no base screens.
        Assert.True(client.PlacingBase);
        Key(client, 27);
        Key(client, 'b');
        Assert.Equal((true, false), (client.PlacingBase, client.BasesOpen));

        // An ocean click is refused; a land click names the base, then the world starts.
        var ocean = Ocean(campaign);
        client.View.Center(ocean.Longitude, ocean.Latitude);
        Click(client, 256, 200, 1);
        Assert.Equal("STR_XCOM_BASE_CANNOT_BE_BUILT", Assert.Single(client.Popups).Title);
        Key(client, 13);
        var site = campaign.QueryBaseSites(true).First(site => site.Longitude != 0 || site.Latitude != 0);
        client.View.Center(site.Longitude, site.Latitude);
        var revision = client.PresentationRevision;
        Click(client, 256, 200, 1);
        Assert.Equal("", client.BaseName);
        Key(client, 13);
        Assert.Equal("", client.BaseName);
        client.HandleInput(GameInputEvent.TextEntry(0, 0, "Alphx"));
        Key(client, 8);
        client.HandleInput(GameInputEvent.TextEntry(0, 0, "a"));
        Assert.Equal("Alpha", client.BaseName);
        Assert.False(client.TimeCanRun);
        Key(client, 13);
        Assert.Null(client.BaseName);
        Assert.Null(client.PlacingBase);
        Assert.True(client.PresentationRevision > revision);
        var placed = campaign.QueryOverview().Bases[0];
        Assert.Equal(("Alpha", true), (placed.Name, placed.IsPlaced));
        Assert.Equal(site.Longitude, placed.Longitude, 6);
        Assert.Equal(0, campaign.MonthsPassed);
        Assert.True(client.TimeCanRun);

        Key(client, '2');
        Assert.Equal(CampaignTimeSpeed.OneMinute, client.Time.Speed);
        var before = campaign.QueryOverview().Time;
        client.Tick(Step);
        var after = campaign.QueryOverview().Time;
        Assert.Equal((before.Minute + 1) % 60, after.Minute);
        Assert.Equal(before.Second, after.Second);
    }

    [Fact]
    public void AFirstBaseOnAFixedSiteOnlyAsksForItsNameAndIsOnTheGlobeMeanwhile()
    {
        var content = FixedBaseContent("{lon: -1.0, lat: 0.25}");
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Fixed");
        var unnamed = campaign.QueryOverview().Bases[0];
        Assert.Equal((false, true), (unnamed.IsPlaced, unnamed.IsLocated));
        Assert.Equal(Math.Tau - 1.0, unnamed.Longitude, 12);
        // No land there: the rules' site is not checked.
        Assert.NotNull(campaign.QueryBaseSite(unnamed.Longitude, unnamed.Latitude, true).UnavailableReason);
        var client = Client(campaign, content);
        Assert.Equal(("", null), (client.BaseName, client.PlacingBase));
        Assert.Equal(unnamed.Longitude, Assert.Single(client.World.Bases).Longitude);
        Assert.False(client.TimeCanRun);
        Assert.Equal(-1, campaign.MonthsPassed);
        client.HandleInput(GameInputEvent.TextEntry(0, 0, "Alpha"));
        Key(client, 13);
        Assert.Equal((null, null), (client.BaseName, client.PlacingBase));
        var named = campaign.QueryOverview().Bases[0];
        Assert.Equal(("Alpha", unnamed.Longitude, unnamed.Latitude), (named.Name, named.Longitude, named.Latitude));
        Assert.Equal(0, campaign.MonthsPassed);
        Assert.True(client.TimeCanRun);
    }

    private sealed record Running : IBackgroundCommand;

    /// <summary>A name given while the session is at work stays in its window, with the refusal as the status, until it is given again.</summary>
    [Fact]
    public void ANameWaitsWhileTheSessionIsAtWork()
    {
        var content = FixedBaseContent("{lon: -1.0, lat: 0.25}");
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Fixed");
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        using var local = host.Attach(PlayerId.Local);
        host.UseCampaign(campaign);
        var client = Client(campaign, content, adjust: _ => CampaignUiSession.ForCampaign(local, local, local));
        client.HandleInput(GameInputEvent.TextEntry(0, 0, "Alpha"));
        var scheduler = new ManualSessionScheduler();
        host.Scheduler = scheduler;
        local.Submit(new Running());
        Key(client, 13);
        Assert.Equal(("Alpha", SessionReasons.CommandRunning), (client.BaseName, client.Status));
        Assert.True(scheduler.RunNext());
        host.Pump(TimeSpan.Zero);
        client.Tick(Step);
        Assert.Equal(("Alpha", ""), (client.BaseName, client.Status));
        Key(client, 13);
        Assert.Null(client.BaseName);
        Assert.Equal("Alpha", campaign.QueryOverview().Bases[0].Name);
    }

    [Fact]
    public void AFirstBaseWithItsSiteAndNameStartsTheWorldAtOnce()
    {
        var content = FixedBaseContent("{lon: 1.0, lat: 0.25, name: Home, fakeUnderwater: true, crafts: [{type: SHIP}]}");
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Fixed");
        var first = campaign.Capture().Bases[0];
        Assert.Equal(("Home", 1.0, 0.25, true), (first.Name, first.Longitude, first.Latitude, first.FakeUnderwater));
        Assert.Equal((1.0, 0.25), (first.Crafts[0].Logistics!.Longitude, first.Crafts[0].Logistics!.Latitude));
        var client = Client(campaign, content);
        Assert.Equal((null, null, 0), (client.BaseName, client.PlacingBase, campaign.MonthsPassed));
        Assert.True(client.TimeCanRun);
    }

    [Fact]
    public void AFirstBaseWithANameAloneIsPlacedAndNamedByThePlayer()
    {
        var content = FixedBaseContent("{name: Home}");
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Fixed");
        Assert.Equal("", campaign.QueryOverview().Bases[0].Name);
        var client = Client(campaign, content);
        Assert.Equal((null, true, -1), (client.BaseName, client.PlacingBase, campaign.MonthsPassed));
    }

    [Theory]
    [InlineData("{lon: 1.0}", 1.0, 0)]
    [InlineData("{lat: 0.25}", 0, 0.25)]
    // A whole turn on the equator is a site too, as the reference keeps the longitude as it is.
    [InlineData("{lon: 6.283185307179586}", 6.283185307179586, 0)]
    [InlineData("{lon: -12.566370614359172}", 6.283185307179586, 0)]
    public void AFirstBaseOnTheEquatorOrThePrimeMeridianHasItsSite(string startingBase, double longitude, double latitude)
    {
        var content = FixedBaseContent(startingBase);
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Fixed");
        var first = campaign.QueryOverview().Bases[0];
        Assert.True(first.IsLocated);
        Assert.InRange(first.Longitude, 0, Math.BitDecrement(Math.Tau));
        Assert.Equal(longitude, first.Longitude, 12);
        Assert.Equal(latitude, first.Latitude);
        var client = Client(campaign, content);
        Assert.Equal(("", null), (client.BaseName, client.PlacingBase));
        Assert.Single(client.World.Bases);
    }

    [Theory]
    [InlineData("{lon: 1, lat: 2}")]
    [InlineData("{lon: .nan, lat: 0.25}")]
    [InlineData("{lon: .inf, lat: 0.25}")]
    public void ASiteOffTheGlobeStartsNoCampaign(string startingBase)
    {
        var content = FixedBaseContent(startingBase);
        Assert.Contains("no place on the globe", Assert.Throws<InvalidDataException>(() => TestFixtures.CreateLogisticsCampaign(content, "Fixed")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EscOpensTheApplicationsMenuWhenItHasOne()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        List<(CampaignMenu, BattleMenuState?)> opened = [];
        var client = Client(Placed(content), content, save: static () => Assert.Fail("The menus save."), menu: (menu, battle) => opened.Add((menu, battle)));
        // The options key is a button's (InteractiveSurface::keyboardPress): with Ctrl, Alt or Shift held it does nothing.
        foreach (var held in new[] { InputKeyModifiers.LeftShift, InputKeyModifiers.RightControl, InputKeyModifiers.LeftAlt }) Key(client, 27, held);
        Assert.Empty(opened);
        Key(client, 27);
        Key(client, 0x4000003E); // F5
        Key(client, 0x4000003F); // F6
        Key(client, 0x40000042); // F9
        Assert.Equal([(CampaignMenu.Pause, null), (CampaignMenu.QuickSave, null), (CampaignMenu.InstantSave, null), (CampaignMenu.QuickLoad, null)], opened);
        Assert.False(client.ExitRequested);
        // The reference's base screens have no quick saves.
        Key(client, 'b');
        Key(client, 0x4000003E);
        Key(client, 0x40000042);
        Key(client, 27);
        // A popup takes the keys.
        Key(client, 'i');
        Key(client, 0x4000003E);
        Assert.Equal(4, opened.Count);
        client = Client(Placed(content), content);
        Key(client, 27);
        Assert.True(client.ExitRequested);
    }

    [Fact]
    public void TheMenusKeysAreTheOptions()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        List<CampaignMenu> opened = [];
        var options = UserOptions.Defaults.With("keyGeoOptions", "111").With("keyQuickSave", "112").With("keyInstaSave", "0").With("keyQuickLoad", "49");
        var layer = new ScreenHarness(options: options).Context;
        var client = Client(Placed(content), content, menu: (menu, _) => opened.Add(menu), layer: layer);
        // Esc, F5, F6 and F9 are no keys of the menus now; an unbound option is not the key 0. A bound key comes before the port's own (1: the speed).
        foreach (var key in new uint[] { 27, 0x4000003E, 0x4000003F, 0x40000042, 0, 'o', 'p', '1' }) Key(client, key);
        Assert.Equal([CampaignMenu.Pause, CampaignMenu.QuickSave, CampaignMenu.QuickLoad], opened);
    }

    /// <summary>The logistics fixture whose starting base has also what <paramref name="startingBase"/> says.</summary>
    internal static RuntimeContent FixedBaseContent(string startingBase)
    {
        var root = Directory.CreateTempSubdirectory("oxce-fixed-base-").FullName;
        try
        {
            TestFixtures.CopyDirectory(TestFixtures.PublicModsPath("strategic-logistics"), root);
            File.WriteAllText(Path.Combine(root, TestFixtures.LogisticsModId, "Ruleset", "z-fixed.rul"), $"startingBase: {startingBase}\n");
            return ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(root, TestFixtures.LogisticsModId)).Content;
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private sealed class Heard(List<SessionEvents> sink) : ISessionClient
    {
        public void OnEvents(SessionEvents batch) => sink.Add(batch);
    }

    [Fact]
    public void AHostedClientSharesTheHostClockAndAnotherPlayersCoverPausesIt()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = Placed(content);
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        var heard = new List<SessionEvents>();
        using var observer = host.Attach(new PlayerId(2), new Heard(heard));
        using var local = host.Attach(PlayerId.Local);
        var texture = new IndexedSurface(32, 32);
        texture.Clear(0x41);
        var assets = new GeoscapeAssets(IndexedPalette.CreateGrayscale(),
            new Dictionary<int, IndexedSurface> { [0] = texture, [1] = texture, [2] = texture },
            new Dictionary<int, IndexedSurface>(), RuntimeGlobeColors.Default);
        var client = new GeoscapeClient(new GeoscapeClientSetup(CampaignUiSession.ForCampaign(campaign, local, local),
            content.RuntimeRules, assets, IndexedInterfaceFont.Create(), static text => text));

        // Another attachment changes the host's speed: the client's view is this host's clock, not a default.
        observer.Execute(new SelectClockSpeed(CampaignTimeSpeed.OneHour));
        Assert.Equal(CampaignTimeSpeed.OneHour, client.Time.Speed);
        Assert.Equal(local.ClockView, client.Time);
        observer.Execute(new SelectClockSpeed(CampaignTimeSpeed.FiveSeconds));
        heard.Clear();
        var before = campaign.QueryOverview().Time;
        client.Tick(Step);
        Assert.NotEqual(before, campaign.QueryOverview().Time);
        Assert.All(heard, batch => Assert.Equal(PlayerId.Host, batch.Actor));
        Assert.NotEmpty(heard);

        host.Clock.SetCovered(new PlayerId(2), true);
        var paused = campaign.QueryOverview().Time;
        for (var step = 0; step < 3; step++) client.Tick(Step);
        Assert.Equal(paused, campaign.QueryOverview().Time);
        host.Clock.SetCovered(new PlayerId(2), false);
        client.Tick(Step);
        Assert.NotEqual(paused, campaign.QueryOverview().Time);
    }

    [Fact]
    public void AClientBehindAHostLoopLeavesTheClockToTheHostAndSendsItsRequestsAsCommands()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = Placed(content);
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        var heard = new List<SessionEvents>();
        using var observer = host.Attach(new PlayerId(2), new Heard(heard));
        using var local = host.Attach(PlayerId.Local);
        var texture = new IndexedSurface(32, 32);
        texture.Clear(0x41);
        var assets = new GeoscapeAssets(IndexedPalette.CreateGrayscale(),
            new Dictionary<int, IndexedSurface> { [0] = texture, [1] = texture, [2] = texture },
            new Dictionary<int, IndexedSurface>(), RuntimeGlobeColors.Default);
        var client = new GeoscapeClient(new GeoscapeClientSetup(CampaignUiSession.ForCampaign(campaign, local, local),
            content.RuntimeRules, assets, IndexedInterfaceFont.Create(), static text => text));
        host.HostLoopRunning = true;

        // The client's tick does not run the clock; the host's pump does.
        var before = campaign.QueryOverview().Time;
        client.Tick(Step);
        Assert.Equal(before, campaign.QueryOverview().Time);
        host.Pump(Step);
        Assert.NotEqual(before, campaign.QueryOverview().Time);
        client.Tick(Step);

        // A speed key is a clock command: the other client hears the change, with the sender's command withheld.
        heard.Clear();
        Key(client, '4');
        Assert.Equal(CampaignTimeSpeed.ThirtyMinutes, host.Clock.Speed);
        Assert.Equal(new ClockChanged(CampaignTimeSpeed.ThirtyMinutes, true), Assert.IsType<ClockChanged>(Assert.Single(Assert.Single(heard).Events)));
        Assert.Null(Assert.Single(heard).Command);
    }

    [Fact]
    public void AHostedClientReportsItsCoverToTheHostClock()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Cover");
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        using var local = host.Attach(PlayerId.Local);
        var texture = new IndexedSurface(32, 32);
        texture.Clear(0x41);
        var assets = new GeoscapeAssets(IndexedPalette.CreateGrayscale(),
            new Dictionary<int, IndexedSurface> { [0] = texture, [1] = texture, [2] = texture },
            new Dictionary<int, IndexedSurface>(), RuntimeGlobeColors.Default);
        var client = new GeoscapeClient(new GeoscapeClientSetup(CampaignUiSession.ForCampaign(campaign, local, local),
            content.RuntimeRules, assets, IndexedInterfaceFont.Create(), static text => text));
        // Starting base placement: the world is not entered, so the geoscape is covered.
        client.Tick(Step);
        Assert.True(host.Clock.Covered);
        // Esc is ignored, 'b' opens the base screens: they cover it too, though the client stops ticking the clock.
        Key(client, 27);
        Key(client, 'b');
        client.Tick(Step);
        Assert.True(host.Clock.Covered);
    }

    private static GeoscapeClient Hosted(CampaignState campaign, RuntimeContent content, CampaignSession host,
        SessionHandle local, Func<CampaignUiSession>? load = null)
    {
        var texture = new IndexedSurface(32, 32);
        texture.Clear(0x41);
        var assets = new GeoscapeAssets(IndexedPalette.CreateGrayscale(),
            new Dictionary<int, IndexedSurface> { [0] = texture, [1] = texture, [2] = texture },
            new Dictionary<int, IndexedSurface>(), RuntimeGlobeColors.Default);
        return new GeoscapeClient(new GeoscapeClientSetup(CampaignUiSession.ForCampaign(campaign, local, local),
            content.RuntimeRules, assets, IndexedInterfaceFont.Create(), static text => text)
        {
            Load = load,
        });
    }

    [Fact]
    public void AnotherPlayersCommandMovesTheRevisionAndTheGeoscapeRefreshesFromItsQueries()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = Placed(content);
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        using var other = host.Attach(new PlayerId(2));
        using var local = host.Attach(PlayerId.Local);
        var client = Hosted(campaign, content, host, local);
        // The other player's cover stops the host's steps, so no host notice refreshes the geoscape.
        host.Clock.SetCovered(new PlayerId(2), true);
        client.Tick(Step);
        var world = client.World;
        client.Tick(Step);
        Assert.Same(world, client.World);

        var revision = local.Revision;
        other.Execute(new SelectClockSpeed(CampaignTimeSpeed.OneHour));
        Assert.Equal(revision + 1, local.Revision);
        client.Tick(Step);
        Assert.NotSame(world, client.World);
        // A refusal changed nothing: the revision stays.
        other.Execute(new SelectClockSpeed((CampaignTimeSpeed)99));
        Assert.Equal(revision + 1, local.Revision);
    }

    [Fact]
    public void TheHostsClockStepsDoNotMoveTheRevisionSoAStepSplitAcrossFramesIsNotDrawnHalfDone()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = Placed(content);
        // Each frame takes longer than the clock's budget, so a one-day step is split across frames with time still owed.
        var now = TimeSpan.Zero;
        var host = new CampaignSession(campaign, campaign, () => now += TimeSpan.FromSeconds(1));
        using var local = host.Attach(PlayerId.Local);
        var client = Hosted(campaign, content, host, local);
        local.Execute(new SelectClockSpeed(CampaignTimeSpeed.OneDay));
        client.Tick(Step);
        var revision = local.Revision;
        var before = campaign.QueryOverview().Time;
        var world = client.World;
        client.Tick(Step);
        Assert.NotEqual(before, campaign.QueryOverview().Time);
        Assert.True(host.Clock.Owed > 0);
        Assert.Equal(revision, local.Revision);
        // No notice yet (the step is not done): the geoscape keeps the view of the step's start.
        Assert.Same(world, client.World);
    }

    [Fact]
    public void ALoadWithoutASessionPortIsRefusedAndTheRunningSessionKeepsItsClock()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = Placed(content);
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        using var local = host.Attach(PlayerId.Local);
        var client = Hosted(campaign, content, host, local, () => CampaignUiSession.ForCampaign(campaign, campaign, campaign));
        client.Tick(Step);
        Key(client, '3');
        Key(client, 0x40000042);
        Assert.Contains("session port", client.Status, StringComparison.Ordinal);
        Assert.Equal((false, CampaignTimeSpeed.FiveMinutes), (host.Clock.Covered, client.Time.Speed));
        Assert.Equal(local.ClockView, client.Time);
    }

    [Fact]
    public void HostLocalAttachesTheGivenPlayer()
    {
        var campaign = Placed(CampaignLogisticsTests.LoadFixture());
        using var port = CampaignSession.HostLocal(campaign, campaign, player: new PlayerId(3));
        Assert.Equal(new PlayerId(3), port.Player);
        Assert.True(port.IsAttached);
    }

    [Fact]
    public void AGeoscapeWithoutASessionPortIsRefused()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = Placed(content);
        var assets = new GeoscapeAssets(IndexedPalette.CreateGrayscale(), new Dictionary<int, IndexedSurface>(),
            new Dictionary<int, IndexedSurface>(), RuntimeGlobeColors.Default);
        var error = Assert.Throws<ArgumentException>(() => new GeoscapeClient(new GeoscapeClientSetup(
            CampaignUiSession.ForCampaign(campaign, campaign, campaign), content.RuntimeRules, assets, IndexedInterfaceFont.Create(), static text => text)));
        Assert.Contains("session port", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void APopupCoversTheHostClockUntilItIsClosedAndALoadReleasesTheCover()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = Placed(content);
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        using var local = host.Attach(PlayerId.Local);
        var client = Hosted(campaign, content, host, local, () => CampaignUiSession.ForCampaign(campaign, local, local));
        client.Tick(Step);
        Assert.False(host.Clock.Covered);

        Key(client, 'i');
        Assert.Single(client.Popups);
        client.Tick(Step);
        Assert.True(host.Clock.Covered);
        Key(client, 27);
        client.Tick(Step);
        Assert.False(host.Clock.Covered);

        // A load replaces the session: the cover the base screens held is released at once.
        Key(client, 'b');
        client.Tick(Step);
        Assert.True(host.Clock.Covered);
        Key(client, 0x40000042);
        Key(client, 'y');
        Assert.False(host.Clock.Covered);
    }

    [Fact]
    public void PopupsAndModesAreScreensOnTheStackAndTheClockCoverFollowsThem()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = Placed(content);
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        using var local = host.Attach(PlayerId.Local);
        var client = Hosted(campaign, content, host, local, () => CampaignUiSession.ForCampaign(campaign, local, local));
        client.Tick(Step);
        Assert.Equal(0, client.Screens.Count);
        Assert.False(client.Screens.Covers(client.Screens.Root!));
        Assert.True(client.TimeCanRun);

        // A popup is a translucent screen above the globe; closing it removes the screen.
        Key(client, 'i');
        Assert.Equal(1, client.Screens.Count);
        Assert.True(client.Screens.Covers(client.Screens.Root!));
        Assert.False(client.TimeCanRun);
        Assert.Equal(client.Screens.Top, client.Screens.Visible[^1]);
        Key(client, 27);
        Assert.Equal(0, client.Screens.Count);
        Assert.True(client.TimeCanRun);

        // The base screens sit above the globe too, and a site choice waits for them to close.
        Key(client, 'b');
        Assert.True(client.BasesOpen);
        Assert.Equal(1, client.Screens.Count);
        Assert.True(client.Screens.Covers(client.Screens.Root!));
        // A site choice that starts while the base screens are up waits for them: it is not pushed above them.
        client.BeginBasePlacement();
        Assert.NotNull(client.PlacingBase);
        Assert.Equal(1, client.Screens.Count);
        Key(client, 27);
        Assert.False(client.BasesOpen);
        Assert.Equal(1, client.Screens.Count);
        Assert.False(client.PlacingBase);
    }

    [Fact]
    public void BasePlacementAndNamingCoverTheHostClock()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Geoscape");
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        using var local = host.Attach(PlayerId.Local);
        var client = Hosted(campaign, content, host, local);
        client.Tick(Step);
        Assert.True(client.PlacingBase);
        Assert.True(host.Clock.Covered);
        Assert.Equal(1, client.Screens.Count);

        var site = campaign.QueryBaseSites(true).First(site => site.Longitude != 0 || site.Latitude != 0);
        client.View.Center(site.Longitude, site.Latitude);
        Click(client, 256, 200, 1);
        Assert.NotNull(client.BaseName);
        client.Tick(Step);
        Assert.True(host.Clock.Covered);
        Assert.Equal(2, client.Screens.Count);
        client.HandleInput(GameInputEvent.TextEntry(0, 0, "Alpha"));
        Key(client, 13);
        client.Tick(Step);
        Assert.Null(client.PlacingBase);
        Assert.False(host.Clock.Covered);
    }

    [Fact]
    public void PopupsQueueStopTimeAndApplyTheirButtons()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = Placed(content);
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(
            new PrepareLogisticsQuote(campaign.QueryOverview().Bases[0].Id, LogisticsOperation.Purchase)).Events)).Quote;
        var supply = quote.Rows.First(row => row.RuleId == "SUPPLY");
        Assert.IsType<LogisticsOrderCompleted>(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(supply.Id, 1)])).Events[0]);
        var client = Client(campaign, content);
        Key(client, '5');
        for (var step = 0; step < 200 && client.Popups.Count == 0; step++) client.Tick(Step);

        var popup = Assert.Single(client.Popups);
        Assert.Equal("STR_ITEMS_ARRIVING", popup.Title);
        Assert.False(client.TimeCanRun);
        var paused = campaign.QueryOverview().Time;
        for (var step = 0; step < 5; step++) client.Tick(Step);
        Assert.Equal(paused, campaign.QueryOverview().Time);

        // ItemsArrivingState binds OK to Esc; Enter belongs to "Go to base".
        Assert.IsType<BaseIntent>(Assert.Single(popup.Actions, action => action.OkKey).Intent);
        Key(client, 27);
        Assert.Empty(client.Popups);
        Assert.True(client.TimeCanRun);
        Assert.Equal(CampaignTimeSpeed.OneHour, client.Time.Speed);
        client.Tick(Step);
        Assert.NotEqual(paused, campaign.QueryOverview().Time);
    }

    [Fact]
    public void QuickSaveAndConfirmedQuickLoadOnlyFromTheGlobe()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = Placed(content);
        var saves = 0;
        var loads = 0;
        var client = Client(campaign, content, save: () => saves++, load: () =>
        {
            loads++;
            return Hosted(campaign);
        });

        Key(client, 0x4000003E);
        Assert.Equal(1, saves);
        // A popup takes the keys: nothing is saved or loaded behind it.
        Key(client, 'i');
        Key(client, 0x4000003E);
        Key(client, 0x40000042);
        Assert.Equal((1, 0), (saves, loads));
        Key(client, 27);
        Key(client, 0x40000042);
        Assert.Equal(1, loads);
        Assert.Equal("Campaign loaded.", client.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AQuickLoadDropsTheSavesTheOldCampaignAskedFor(bool load)
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var snapshot = Placed(content).Capture();
        var campaign = CampaignState.Restore(snapshot with
        {
            Time = new CampaignTime(1, 9, 1, 1999, 23, 59, 55),
            Options = snapshot.Options with { Autosave = true },
        }, content, new SplitMix64RandomSource(0), userOptions: UserOptions.Defaults);
        var loaded = Placed(content);
        List<CampaignSaveRequested> asked = [];
        var client = Client(campaign, content, load: () => Hosted(loaded), requested: asked.Add);
        for (var tick = 0; tick < 100 && campaign.QueryOverview().Time.Day == 9; tick++) client.Tick(TimeSpan.FromMilliseconds(30));
        Assert.Equal(10, campaign.QueryOverview().Time.Day);
        Assert.Empty(asked);
        if (load) Key(client, 0x40000042);
        client.Tick(TimeSpan.FromMilliseconds(1));
        Assert.Equal(load ? 0 : 1, asked.Count);
    }

    [Fact]
    public void GlobeInputRotatesZoomsCentresAndSelects()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = Placed(content);
        var client = Client(campaign, content);
        var view = client.View;

        client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, 0x4000004F, InputKeyModifiers.None));
        client.Tick(TimeSpan.FromMilliseconds(30));
        client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyReleased, 0, 0, 0, 0x4000004F, InputKeyModifiers.None));
        client.Tick(TimeSpan.FromMilliseconds(30));
        Assert.Equal(3 * 0.09, view.CenterLongitude, 12);

        client.HandleInput(GameInputEvent.PointerWheel(0, 0, 256, 200, 0, 1));
        Assert.Equal(1, view.Zoom);
        Key(client, '-');
        Assert.Equal(0, view.Zoom);
        Assert.True(view.TryUnproject(300, 200, out var longitude, out _));
        Click(client, 300, 200, 3);
        Assert.Equal(longitude, view.CenterLongitude, 12);

        // Speed buttons on the right.
        Click(client, 600, 64 + 18 * 3 + 5, 1);
        Assert.Equal(CampaignTimeSpeed.ThirtyMinutes, client.Time.Speed);

        var owner = client.World.Bases[0];
        view.Center(owner.Longitude, owner.Latitude);
        Key(client, '.');
        Assert.Equal(WorldTargetKind.Base, client.Selected!.Kind);
        // MultipleTargetsState::popupTarget opens a base's InterceptState.
        Key(client, 13);
        Assert.Equal("STR_LAUNCH_INTERCEPTION", Assert.Single(client.Popups).Title);
        Key(client, 27);
        Assert.Empty(client.Popups);
        var (x, y) = view.Project(owner.Longitude, owner.Latitude);
        Click(client, x, y, 1);
        Assert.Equal("STR_LAUNCH_INTERCEPTION", Assert.Single(client.Popups).Title);
    }

    [Fact]
    public void ThePortsLinesAreLookedUpInTheGeoscapesLanguage()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        Dictionary<string, string> french = new(StringComparer.Ordinal) { ["PORT_SAVE_UNAVAILABLE"] = "Sauvegarde indisponible." };
        var client = Client(Placed(content), content, localize: key => french.GetValueOrDefault(key, key));
        Key(client, 0x4000003E);
        Assert.Equal("Sauvegarde indisponible.", client.Status);
        Key(client, 0x40000042);
        Assert.Equal("Loading is unavailable here.", client.Status);
    }

    [Fact]
    public void BaseScreensCannotAdvanceTimeAndFailuresStayInTheSession()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = Placed(content);
        Exception failure = new IOException("Disk full.");
        var client = Client(campaign, content, save: () => throw failure,
            load: () => throw new FileNotFoundException("No quick save."));
        var start = campaign.QueryOverview().Time;
        Key(client, 'b');
        Key(client, ' ');
        Assert.Equal(start, campaign.QueryOverview().Time);
        client.Tick(Step);
        Assert.Equal(start, campaign.QueryOverview().Time);
        Key(client, 27);

        Key(client, 0x4000003E);
        Assert.Equal("Disk full.", client.Status);
        failure = new FormatException("Too large.");
        Key(client, 0x4000003E);
        Assert.Equal("Too large.", client.Status);
        Key(client, 0x40000042);
        Assert.Equal("No quick save.", client.Status);
        Assert.Empty(client.Popups);
        Assert.False(client.ExitRequested);
    }

    [Fact]
    public void AnInternalTimeFailureHaltsTheClockInsteadOfEndingTheSession()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var campaign = Placed(content);
        var failing = new FailingCommands(campaign);
        var assets = new GeoscapeAssets(IndexedPalette.CreateGrayscale(), new Dictionary<int, IndexedSurface>(),
            new Dictionary<int, IndexedSurface>(), RuntimeGlobeColors.Default);
        using var port = CampaignSession.HostLocal(failing, campaign, static () => TimeSpan.Zero);
        var client = new GeoscapeClient(new GeoscapeClientSetup(CampaignUiSession.ForCampaign(port, port, port),
            content.RuntimeRules, assets, IndexedInterfaceFont.Create(), static text => text));
        failing.Fail = true;
        client.Tick(Step);
        Assert.False(client.Time.Running);
        Assert.Contains("internal error", client.Time.HaltReason, StringComparison.Ordinal);
    }

    private sealed class FailingCommands(CampaignState campaign) : ICampaignCommandTarget
    {
        public bool Fail { get; set; }

        public CampaignCommandResult Execute(ICampaignCommand command) => Fail && command is AdvanceCampaignTime
            ? throw new InvalidOperationException("Monthly world preflight failed after calendar advancement.")
            : campaign.Execute(command);
    }

    private static (double Longitude, double Latitude) Ocean(CampaignState campaign)
    {
        for (var latitude = -1.2; latitude <= 1.2; latitude += 0.1)
            for (var longitude = 0.05; longitude < Math.Tau; longitude += 0.1)
                if (campaign.QueryBaseSite(longitude, latitude, true).UnavailableReason == "STR_XCOM_BASE_CANNOT_BE_BUILT")
                    return (longitude, latitude);
        throw new InvalidOperationException("The fixture globe has no ocean.");
    }

    [Fact]
    public void AStateAboveTheGeoscapeStopsTimeAndTheGlobeStandsStillWhenItIsBack()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var client = Client(Placed(content), content);
        var longitude = client.View.CenterLongitude;
        client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, 0x4000004F, InputKeyModifiers.None));
        client.Tick(TimeSpan.FromMilliseconds(50));
        Assert.NotEqual(longitude, client.View.CenterLongitude);
        client.Cover();
        Assert.False(client.Time.TimeCanRun);

        // The arrow was released in the other state, which the geoscape never hears of.
        client.Revealed();
        longitude = client.View.CenterLongitude;
        client.Tick(TimeSpan.FromMilliseconds(50));
        Assert.Equal(longitude, client.View.CenterLongitude);
        Assert.True(client.Time.TimeCanRun);
    }

    [Fact]
    public void AGlobeDraggedWhenAStateOpenedAboveItIsNotDraggedWhenItIsBack()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var client = Client(Placed(content), content);
        var motion = GameInputEvent.PointerMotion(0, 0, 220, 200, 20, 0, 2);
        Click(client, 200, 200, 2);
        var longitude = client.View.CenterLongitude;
        client.HandleInput(motion);
        Assert.NotEqual(longitude, client.View.CenterLongitude);
        client.Revealed(InputKeyModifiers.None);
        longitude = client.View.CenterLongitude;
        client.HandleInput(motion);
        Assert.Equal(longitude, client.View.CenterLongitude);
    }

    [Theory]
    [InlineData(true, InputKeyModifiers.None, LandingAnswer.No)]
    [InlineData(true, InputKeyModifiers.LeftControl, LandingAnswer.Patrol)]
    [InlineData(false, InputKeyModifiers.LeftControl, LandingAnswer.Patrol)]
    public void CtrlIsWhatIsHeldWhenTheStateAboveIsGone(bool before, InputKeyModifiers held, LandingAnswer answer)
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var landing = new Landing();
        var client = Client(Placed(content), content, adjust: session => session with { Landings = landing, Commands = landing });
        var popup = Assert.Single(client.Popups);
        if (before) client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, 0x400000E0, InputKeyModifiers.LeftControl));
        var frame = client.Frame.Pixels.ToArray();
        client.Revealed(held);
        // ConfirmLandingState's button reads No or Patrol by the key.
        Assert.Equal(before == (held != InputKeyModifiers.None), frame.AsSpan().SequenceEqual(client.Frame.Pixels));
        Assert.NotNull(popup.Actions[^1].ControlAlternative);
        // The lowest button of the window.
        for (var y = GeoscapeClient.Height - 1; y >= 0 && landing.Answers.Count == 0; y--) Click(client, 256, y, 1);
        Assert.Equal(answer, Assert.Single(landing.Answers).Answer);
    }

    [Theory]
    [InlineData(InputKeyModifiers.None)]
    [InlineData(InputKeyModifiers.LeftShift)]
    public void ShiftIsWhatIsHeldWhenTheStateAboveIsGone(InputKeyModifiers held)
    {
        var content = CampaignLogisticsTests.LoadFixture();
        // The veteran's starting base has craft.
        var client = Client(Placed(content, CampaignDifficulty.Veteran), content);
        Key(client, 'i');
        client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, 0x400000E1, InputKeyModifiers.LeftShift));
        client.Revealed(held);
        var list = client.Popups[0];
        Assert.IsType<InterceptRowIntent>(list.Actions[0].Intent);
        // The list's highest button.
        for (var y = 0; y < GeoscapeClient.Height && client.Popups.Count != 0 && ReferenceEquals(list, client.Popups[0]); y++) Click(client, 256, y, 1);
        // Shift marks the craft for the wing and the list stays; without it the craft chooses its destination.
        Assert.Equal(held == InputKeyModifiers.None, client.SelectingWing is not null);
    }

    [Fact]
    public void TheTopOfTheGeoscapesOwnStackIsToldThatTheStateAboveIsGone()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var client = Client(Placed(content), content);
        var screen = new Told();
        client.Screens.Push(screen);
        client.Revealed(InputKeyModifiers.LeftShift);
        Assert.Equal([InputKeyModifiers.LeftShift], screen.Held);
    }

    [Fact]
    public void ANewCampaignStartsWithTheFirstGlobeMusicAndTheGlobePlaysAgainWhenItIsTheTopAgain()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        using var audio = new AudioService(static () => null);
        var client = Client(TestFixtures.CreateLogisticsCampaign(content, "Geoscape"), content, layer: Layer(audio));
        client.Tick(Step);
        // The first base is not placed yet, which covers the globe.
        Assert.Equal(["GMGEO"], Names(audio));

        client = Client(Placed(content), content, layer: Layer(audio));
        for (var step = 0; step < 3; step++) client.Tick(Step);
        audio.PlayMusic("OTHER");
        for (var step = 0; step < 3; step++) client.Tick(Step);
        Assert.Equal(["GMGEO", "OTHER"], Names(audio));
        // GeoscapeState::init, when the application's state above is gone and when a window of its own is.
        client.Revealed();
        client.Tick(Step);
        Key(client, 'i');
        client.Tick(Step);
        audio.PlayMusic("OTHER");
        client.Tick(Step);
        Assert.Equal(["GMGEO", "OTHER", "GMGEO", "OTHER"], Names(audio));
        Key(client, 27);
        client.Tick(Step);
        Assert.Equal(["GMGEO", "OTHER", "GMGEO", "OTHER", "GMGEO"], Names(audio));
    }

    [Theory]
    [InlineData(false, false, "GMGEO1")]
    [InlineData(true, false, "GMGEO2")]
    // A campaign with a base whose world is refused has begun all the same.
    [InlineData(true, true, "GMGEO2")]
    public void OnlyTheGlobeBeforeTheFirstBaseHasTheFirstTrack(bool placed, bool refused, string track)
    {
        using var game = new SoundLibraryTests.Game("musics:\n  - type: GMGEO1\n  - type: GMGEO2\n");
        foreach (var name in new[] { "gmgeo1", "gmgeo2" }) game.Write($"SOUND/{name}.wav", SoundFileCodecTests.Wave(1, 2, 3));
        var loads = new HeldLoads();
        using var audio = new AudioService(static () => new RecordingAudioDevice(), random: static count => count - 1, loads: loads, decode: static _ => { });
        audio.SetContent(null, RuntimeInterfaceSounds.Default, MusicLibraryTests.Library(game));
        var content = CampaignLogisticsTests.LoadFixture();
        var client = Client(placed ? Placed(content) : TestFixtures.CreateLogisticsCampaign(content, "Geoscape"), content, layer: Layer(audio),
            adjust: session => refused ? session with { Commands = new RefusedWorld(session.Commands) } : session);
        Assert.Equal(placed && !refused, client.Idle);
        client.Tick(Step);
        AudioServiceTests.Settle(audio, loads);
        Assert.Equal(track, audio.CurrentTrack);
    }

    [Fact]
    public void AWindowsOwnMusicEndsWithTheNextWindowOfTheQueueButNotWithAPushedOne()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        using var audio = new AudioService(static () => null);
        var client = Client(Placed(content), content, layer: Layer(audio));
        client.Tick(Step);
        GeoscapePopup Window(string music, GeoscapePopup? next = null) => new("WINDOW", [], [new("OK", OkKey: true, CancelKey: true) { Next = next }]) { Music = music };
        foreach (var window in new[] { Window("EVENT", next: Window("")), Window(""), Window("GMLOSE") }) Queue(client, window);
        client.Tick(Step);
        Assert.Equal(["GMGEO", "EVENT"], Names(audio));
        // The window that OK pushed covers the globe without a gap.
        Key(client, 27);
        client.Tick(Step);
        Assert.Equal((3, 2), (client.Popups.Count, Names(audio).Length));
        // The next of the queue opens from the globe.
        Key(client, 27);
        client.Tick(Step);
        Assert.Equal(["GMGEO", "EVENT", "GMGEO"], Names(audio));
        Key(client, 27);
        client.Tick(Step);
        audio.PlayMusic("MENU");
        // The window is the top again when the menu above it is gone.
        client.Revealed();
        client.Tick(Step);
        Key(client, 27);
        client.Tick(Step);
        Assert.Equal(["GMGEO", "EVENT", "GMGEO", "GMLOSE", "MENU", "GMLOSE", "GMGEO"], Names(audio));
    }

    [Fact]
    public void AWindowThatIsQueuedBehindTheBaseScreensIsHeardOnceTheyAreGone()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        using var audio = new AudioService(static () => null);
        var client = Client(Placed(content), content, layer: Layer(audio));
        client.Tick(Step);
        Key(client, 'b');
        Queue(client, new("WINDOW", [], [new("OK", OkKey: true, CancelKey: true)]) { Music = "EVENT" });
        client.Tick(Step);
        Assert.True(client.BasesOpen);
        audio.PlayMusic("OTHER");
        client.Tick(Step);
        Assert.Equal(["GMGEO", "OTHER"], Names(audio));
        // GeoscapeState::init and then its think, which opens the window.
        Key(client, 27);
        client.Tick(Step);
        Assert.False(client.BasesOpen);
        Assert.Equal(["GMGEO", "OTHER", "GMGEO", "EVENT"], Names(audio));
    }

    [Fact]
    public void AWindowBelowTheInterceptListIsTheTopAgainWithoutTheGlobeBetweenThem()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        using var audio = new AudioService(static () => null);
        var client = Client(Placed(content), content, layer: Layer(audio));
        client.Tick(Step);
        var target = new WorldTargetReference(WorldTargetKind.Ufo, WorldTargetReference.UfoType, 1, 1, 1);
        Queue(client, new("WINDOW", [], [new("INTERCEPT", OkKey: true) { Intent = new InterceptIntent(target) }, new("CANCEL", CancelKey: true)]) { Music = "EVENT" });
        client.Tick(Step);
        Key(client, 13);
        client.Tick(Step);
        Assert.Equal(2, client.Popups.Count);
        audio.PlayMusic("OTHER");
        Key(client, 27);
        client.Tick(Step);
        Assert.Equal("WINDOW", Assert.Single(client.Popups).Title);
        // State::init of the window alone.
        Assert.Equal(["GMGEO", "EVENT", "OTHER", "EVENT"], Names(audio));
    }

    [Fact]
    public void ACampaignThatIsLoadedOverTheGlobeStartsItsMusicAgain()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        using var audio = new AudioService(static () => null);
        var loaded = Placed(content);
        var client = Client(Placed(content), content, load: () => Hosted(loaded), layer: Layer(audio));
        client.Tick(Step);
        audio.PlayMusic("GMINTER");
        client.Tick(Step);
        Key(client, 0x40000042);
        client.Tick(Step);
        Assert.Equal("Campaign loaded.", client.Status);
        Assert.Equal(["GMGEO", "GMINTER", "GMGEO"], Names(audio));
    }

    [Fact]
    public void ADogfightHasItsMusicFromItsStartUntilTheGlobeIsTheTopAgainWithoutOne()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        using var audio = new AudioService(static () => null);
        var dogfights = new Dogfights();
        var client = Client(Placed(content), content, layer: Layer(audio), adjust: session => session with { Interceptions = dogfights });
        client.Tick(Step);
        dogfights.Windows = [Dogfights.Of(1)];
        Again();
        Assert.Equal(["GMGEO", "GMINTER"], Names(audio));
        // The same one goes on, also in another slot, and the globe under a window is initialised with it.
        audio.PlayMusic("OTHER");
        dogfights.Windows = [Dogfights.Of(1) with { Number = 2 }];
        Again();
        Assert.Equal(3, Names(audio).Length);
        client.Revealed();
        client.Tick(Step);
        Assert.Equal(["GMGEO", "GMINTER", "OTHER", "GMINTER"], Names(audio));
        // Another one starts beside it.
        audio.PlayMusic("OTHER");
        dogfights.Windows = [Dogfights.Of(1), Dogfights.Of(2)];
        Again();
        Assert.Equal("GMINTER", Names(audio)[^1]);
        // Its end alone changes nothing.
        dogfights.Windows = [];
        Again();
        Assert.Equal("GMINTER", Names(audio)[^1]);
        client.Revealed();
        client.Tick(Step);
        Assert.Equal("GMGEO", Names(audio)[^1]);

        void Again()
        {
            // Anything that makes the client ask again.
            Key(client, '1');
            Key(client, '2');
            client.Tick(Step);
        }
    }

    private static ScreenContext Layer(AudioService audio)
    {
        var layer = ScreenHarness.BattleLayer();
        layer.Audio = audio;
        return layer;
    }

    // As GeoscapeState::popup, whose windows wait for the globe.
    private static void Queue(GeoscapeClient client, GeoscapePopup window) =>
        typeof(GeoscapeClient).GetMethod("Enqueue", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(client, [window, null, false]);

    private static string[] Names(AudioService audio) => [.. audio.Cues.Where(static cue => cue.Bus == AudioBus.Music).Select(static cue => cue.Set)];

    private sealed class RefusedWorld(ICampaignCommandTarget commands) : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) =>
            command is EnterCampaignWorld ? new([new CampaignActionBlocked("refused")]) : commands.Execute(command);
    }

    private sealed class Dogfights : ICampaignInterceptionQuery
    {
        public IReadOnlyList<CampaignInterception> Windows { get; set; } = [];

        public static CampaignInterception Of(int craft) => new(craft, 1, "STR_INTERCEPTOR", craft, 9, false, InterceptionMode.Standoff, 640, 560, "", false, false, false, [], []);

        public IReadOnlyList<CampaignInterception> QueryInterceptions() => Windows;
    }

    private sealed class Landing : ICampaignLandingQuery, ICampaignCommandTarget
    {
        public List<AnswerLanding> Answers { get; } = [];

        public IReadOnlyList<CampaignLandingConfirmation> QueryLandingConfirmations() =>
            [new(4, 1, "STR_INTERCEPTOR", 2, new WorldTargetReference(WorldTargetKind.Ufo, "STR_UFO", 9, 0, 0), 3, 3, 0)];

        public CampaignDeploymentRequest? QueryDeploymentRequest() => null;

        public CampaignCommandResult Execute(ICampaignCommand command)
        {
            if (command is AnswerLanding answer) Answers.Add(answer);
            return new([]);
        }
    }

    private sealed class Told : IIndexedLoopClient, IRevealedScreen
    {
        public List<InputKeyModifiers> Held { get; } = [];

        public IndexedSurface Frame { get; } = new(GeoscapeClient.Width, GeoscapeClient.Height);

        public IndexedPalette Palette { get; } = IndexedPalette.CreateGrayscale();

        public long PresentationRevision => 0;

        public bool ExitRequested => false;

        public void HandleInput(in GameInputEvent input)
        {
        }

        public void Tick(TimeSpan fixedInterval)
        {
        }

        public void Revealed() => throw new InvalidOperationException("The geoscape tells the held keys.");

        public void Revealed(InputKeyModifiers held) => Held.Add(held);
    }

    private static CampaignState Placed(RuntimeContent content, CampaignDifficulty difficulty = CampaignDifficulty.Beginner)
    {
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Geoscape", difficulty);
        // A base at exactly (0, 0) is hidden like Base::getMarker does, so place it elsewhere.
        var site = campaign.QueryBaseSites(true).First(site => site.Longitude != 0 || site.Latitude != 0);
        campaign.Execute(new PlaceStartingBase(0, "Alpha", site.Longitude, site.Latitude));
        return campaign;
    }

    private static GeoscapeClient Client(CampaignState campaign, RuntimeContent content, Action? save = null,
        Func<CampaignUiSession>? load = null, Func<string, string>? localize = null,
        Func<CampaignUiSession, CampaignUiSession>? adjust = null, Action<CampaignMenu, BattleMenuState?>? menu = null, ScreenContext? layer = null, Action<CampaignSaveRequested>? requested = null)
    {
        var texture = new IndexedSurface(32, 32);
        texture.Clear(0x41);
        var assets = new GeoscapeAssets(IndexedPalette.CreateGrayscale(),
            new Dictionary<int, IndexedSurface> { [0] = texture, [1] = texture, [2] = texture },
            new Dictionary<int, IndexedSurface>(), RuntimeGlobeColors.Default);
        return new GeoscapeClient(new GeoscapeClientSetup(adjust is null ? Hosted(campaign) : adjust(Hosted(campaign)), content.RuntimeRules, assets, IndexedInterfaceFont.Create(),
            localize ?? (static text => text))
        {
            Save = save,
            Load = load,
            Menu = menu,
            SaveRequested = requested is null ? null : (request, _) => requested(request),
            Layer = layer,
        });
    }

    /// <summary>The app's composition for a campaign (ADR 0053): a single-player session whose port the geoscape gets.</summary>
    private static CampaignUiSession Hosted(CampaignState campaign)
    {
        var port = CampaignSession.HostLocal(campaign, campaign, static () => TimeSpan.Zero);
        return CampaignUiSession.ForCampaign(port, port, port);
    }

    private static void Key(GeoscapeClient client, uint key, InputKeyModifiers modifiers = InputKeyModifiers.None) =>
        client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, modifiers));

    private static void Click(GeoscapeClient client, int x, int y, byte button) =>
        client.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x, y, button, 1));
}
