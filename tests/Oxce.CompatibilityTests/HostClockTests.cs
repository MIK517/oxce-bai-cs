using Oxce.Engine;
using Oxce.Engine.Geoscape;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Branch 6 S3 (B3): clock requests are commands with a sender, and the host pumps the clock and the dogfight timer, with no client
/// involved. GeoscapeState::think owns both timers in the reference.
/// </summary>
public sealed class HostClockTests
{
    private static readonly TimeSpan Dogfight = CampaignSession.DogfightClock;
    private static readonly TimeSpan Geo = SessionClock.GeoClock;

    private sealed class Heard(List<SessionEvents> sink) : ISessionClient
    {
        public void OnEvents(SessionEvents batch) => sink.Add(batch);
    }

    private static CampaignSession Host(CampaignState campaign)
    {
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        host.UseQueries(campaign);
        return host;
    }

    private static CampaignTime Time(CampaignState campaign) => campaign.Capture().Time;

    [Fact]
    public void TheHostStepsTheDogfightTimerWithNoClientAndTimeWaitsForTheOpenWindow()
    {
        var (_, campaign, world) = StrategicInterceptionTests.Create();
        StrategicInterceptionTests.Start(campaign, world);
        var host = Host(campaign);
        var time = Time(campaign);

        Assert.False(host.TimeCanRun);
        for (var step = 0; step < 10; step++) host.Pump(Dogfight);
        Assert.Equal(620, Assert.Single(world.QueryInterceptions()).Distance);
        Assert.Equal(time, Time(campaign));
        // The clock waits behind the window even for a long frame.
        host.Pump(Geo);
        Assert.Equal(time, Time(campaign));

        // Once every window is minimized the host lets time run.
        using var local = host.Attach(PlayerId.Local);
        Assert.Empty(local.Execute(new MinimizeInterception(Assert.Single(world.QueryInterceptions()).Number)).Events.OfType<CampaignActionBlocked>());
        Assert.True(host.TimeCanRun);
        host.Pump(Geo);
        Assert.NotEqual(time, Time(campaign));
    }

    [Fact]
    public void AnotherPlayersCoverPausesTheClockAndTheDogfightTimerAndLeavingReleasesIt()
    {
        var (_, campaign, world) = StrategicInterceptionTests.Create();
        StrategicInterceptionTests.Start(campaign, world);
        var host = Host(campaign);
        using var local = host.Attach(PlayerId.Local);
        var other = host.Attach(new PlayerId(2));

        Assert.Empty(other.Execute(new ReportClockCover(true)).Events);
        Assert.True(host.Clock.Covered);
        var distance = Assert.Single(world.QueryInterceptions()).Distance;
        for (var step = 0; step < 5; step++) host.Pump(Dogfight);
        Assert.Equal(distance, Assert.Single(world.QueryInterceptions()).Distance);

        // A cover is per player: the local player's release does not lift the other's.
        local.Execute(new ReportClockCover(false));
        Assert.True(host.Clock.Covered);
        other.Dispose();
        Assert.False(host.Clock.Covered);
        for (var step = 0; step < 3; step++) host.Pump(Dogfight);
        Assert.True(Assert.Single(world.QueryInterceptions()).Distance < distance);
    }

    [Fact]
    public void TwoClientsTickTheClockOnceBecauseTheHostPumpsAndNoClientDoes()
    {
        var (_, campaign, _) = StrategicInterceptionTests.Create();
        var host = Host(campaign);
        var heard = new List<SessionEvents>();
        using var first = host.Attach(PlayerId.Local, new Heard(heard));
        using var second = host.Attach(new PlayerId(2), new Heard(heard));
        // Each host step reaches both clients: two deliveries per time advance.
        int Advances() => heard.Count(static batch => batch.Events.Any(static e => e is CampaignTimeAdvanced)) / 2;

        // Without a host loop a client's tick is the frame (one pump per caller; with the loop running below, none).
        first.PumpWithoutHostLoop(Geo);
        Assert.Equal(1, Advances());
        // The first tick brought the craft to its UFO: a window opened, and time waits until it is minimized.
        first.Execute(new MinimizeInterception(1));

        host.HostLoopRunning = true;
        first.PumpWithoutHostLoop(Geo);
        second.PumpWithoutHostLoop(Geo);
        Assert.True(first.HostLoopRunning);
        Assert.Equal(1, Advances());
        host.Pump(Geo);
        Assert.Equal(2, Advances());
        host.Pump(TimeSpan.Zero);
        Assert.Equal(2, Advances());
    }

    [Fact]
    public void ASpeedRequestIsACommandWithASenderThatEveryClientHearsAndAnInvalidOrDetachedOneIsRefused()
    {
        var (_, campaign, _) = StrategicInterceptionTests.Create();
        var host = Host(campaign);
        var heard = new List<SessionEvents>();
        using var observer = host.Attach(new PlayerId(2), new Heard(heard));
        var sender = host.Attach(PlayerId.Local);

        var result = sender.Execute(new SelectClockSpeed(CampaignTimeSpeed.OneHour));
        Assert.Equal(new ClockChanged(CampaignTimeSpeed.OneHour, true), Assert.Single(result.Events));
        Assert.Equal(CampaignTimeSpeed.OneHour, host.Clock.Speed);
        var batch = Assert.Single(heard);
        Assert.Equal(PlayerId.Local, batch.Actor);
        Assert.Null(batch.Command);

        var invalid = Assert.IsType<CampaignActionBlocked>(Assert.Single(sender.Execute(new SelectClockSpeed((CampaignTimeSpeed)99)).Events));
        Assert.Equal(SessionReasons.ClockSpeedInvalid, invalid.Code);
        Assert.Equal(CampaignTimeSpeed.OneHour, host.Clock.Speed);

        sender.Execute(new ResetClockSpeed());
        Assert.Equal(CampaignTimeSpeed.FiveSeconds, host.Clock.Speed);

        // The host runs its own clock: a clock request from the host is refused, and a detached sender's too.
        Assert.Equal(SessionReasons.ClockCommandFromHost, Assert.IsType<CampaignActionBlocked>(
            Assert.Single(host.ExecuteAsHost(new SelectClockSpeed(CampaignTimeSpeed.OneDay)).Events)).Code);
        sender.Dispose();
        Assert.Equal(SessionReasons.PlayerNotAttached, Assert.IsType<CampaignActionBlocked>(
            Assert.Single(sender.Execute(new SelectClockSpeed(CampaignTimeSpeed.OneDay)).Events)).Code);
        Assert.Equal(CampaignTimeSpeed.FiveSeconds, host.Clock.Speed);
    }

    [Fact]
    public void AManualAdvanceFollowsTheHostPolicy()
    {
        var (_, campaign, _) = StrategicInterceptionTests.Create();
        var host = Host(campaign);
        using var local = host.Attach(PlayerId.Local);
        using var other = host.Attach(new PlayerId(2));
        var start = Time(campaign);

        other.Execute(new ReportClockCover(true));
        Assert.Equal(SessionReasons.ClockCovered, Assert.IsType<CampaignActionBlocked>(Assert.Single(local.Execute(new AdvanceClock(12)).Events)).Code);
        Assert.Equal(start, Time(campaign));
        other.Execute(new ReportClockCover(false));
        Assert.Contains(local.Execute(new AdvanceClock(12)).Events, static e => e is CampaignTimeAdvanced);
        Assert.NotEqual(start, Time(campaign));

        host.Clock.Halt("stopped");
        Assert.Equal(SessionReasons.ClockHalted, Assert.IsType<CampaignActionBlocked>(Assert.Single(local.Execute(new AdvanceClock(12)).Events)).Code);
        // A speed button resumes a halted clock, whoever presses it.
        other.Execute(new SelectClockSpeed(CampaignTimeSpeed.FiveSeconds));
        Assert.True(host.Clock.Running);
    }

    private sealed class Faulty(CampaignState campaign, Func<ICampaignCommand, bool> fault, Type error) : IActorCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) => Execute(PlayerId.Host, command);

        public CampaignCommandResult Execute(PlayerId actor, ICampaignCommand command) =>
            fault(command) ? throw (Exception)Activator.CreateInstance(error, "boom")! : campaign.Execute(command);
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(InvalidDataException))]
    [InlineData(typeof(OverflowException))]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(KeyNotFoundException))]
    public void AFailureInAHostStepHaltsTheClockOrTheDogfightAndReachesTheClientAsANotice(Type error)
    {
        var (_, campaign, world) = StrategicInterceptionTests.Create();
        var host = new CampaignSession(new Faulty(campaign, static command => command is AdvanceCampaignTime, error), campaign, static () => TimeSpan.Zero);
        host.UseQueries(campaign);
        using var local = host.Attach(PlayerId.Local);
        Assert.Empty(local.TakeHostNotices());

        host.Pump(Geo);
        Assert.False(host.Clock.Running);
        Assert.Contains("boom", host.Clock.HaltReason);
        var notice = Assert.Single(local.TakeHostNotices());
        Assert.Equal(host.Clock.HaltReason, notice.Fault);
        Assert.Empty(local.TakeHostNotices());

        // A failing dogfight step is a notice too and does not halt the clock.
        StrategicInterceptionTests.Start(campaign, world);
        var dogfightHost = new CampaignSession(new Faulty(campaign, static command => command is AdvanceInterceptions, error), campaign, static () => TimeSpan.Zero);
        dogfightHost.UseQueries(campaign);
        using var watcher = dogfightHost.Attach(PlayerId.Local);
        watcher.TakeHostNotices();
        dogfightHost.Pump(Dogfight);
        var failed = Assert.Single(watcher.TakeHostNotices());
        Assert.IsType<AdvanceInterceptions>(failed.Command);
        Assert.Equal("boom", failed.Fault);
        Assert.True(dogfightHost.Clock.Running);
    }

    [Fact]
    public void ANoticeHoldsTheEventsOfAStepAndAClientThatNeverAskedKeepsNone()
    {
        var (_, campaign, world) = StrategicInterceptionTests.Create();
        StrategicInterceptionTests.Start(campaign, world);
        var host = Host(campaign);
        using var asking = host.Attach(PlayerId.Local);
        using var silent = host.Attach(new PlayerId(2));
        asking.TakeHostNotices();

        host.Pump(Dogfight);
        var notice = Assert.Single(asking.TakeHostNotices());
        Assert.IsType<AdvanceInterceptions>(notice.Command);
        Assert.Null(notice.Fault);
        host.Pump(Dogfight);
        Assert.Empty(silent.TakeHostNotices());
    }

    private sealed class Answering(CampaignState campaign, Func<ICampaignCommand, CampaignCommandResult?> answer) : IActorCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) => Execute(PlayerId.Host, command);

        public CampaignCommandResult Execute(PlayerId actor, ICampaignCommand command) => answer(command) ?? campaign.Execute(command);
    }

    [Fact]
    public void ASessionNobodyWiredStillStepsTheDogfightsAndHoldsTheClockForAnOpenWindow()
    {
        var (_, campaign, world) = StrategicInterceptionTests.Create();
        StrategicInterceptionTests.Start(campaign, world);
        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        var time = Time(campaign);

        Assert.False(host.TimeCanRun);
        for (var step = 0; step < 10; step++) host.Pump(Dogfight);
        Assert.Equal(620, Assert.Single(world.QueryInterceptions()).Distance);
        host.Pump(Geo);
        Assert.Equal(time, Time(campaign));
    }

    [Fact]
    public void APopupOpeningDropsTheDogfightRemainderSoNoStepRunsBeneathIt()
    {
        var (_, campaign, world) = StrategicInterceptionTests.Create();
        StrategicInterceptionTests.Start(campaign, world);
        var host = Host(campaign);
        using var local = host.Attach(PlayerId.Local);
        var part = TimeSpan.FromMilliseconds(20);

        host.Pump(part);
        local.Execute(new InterruptClock());
        host.Pump(part);
        Assert.Equal(640, Assert.Single(world.QueryInterceptions()).Distance);
        host.Pump(part);
        Assert.Equal(638, Assert.Single(world.QueryInterceptions()).Distance);
    }

    [Fact]
    public void ARefusedDogfightStepLeavesTheClockNoTimeThatFrame()
    {
        var (_, campaign, world) = StrategicInterceptionTests.Create();
        StrategicInterceptionTests.Start(campaign, world);
        var refuse = true;
        var host = new CampaignSession(new Answering(campaign, command => refuse && command is AdvanceInterceptions
            ? new([CampaignActionBlocked.From(SessionReasons.Covered())]) : null), campaign, static () => TimeSpan.Zero);
        host.UseQueries(campaign);
        using var local = host.Attach(PlayerId.Local);
        local.Execute(new MinimizeInterception(1));
        var time = Time(campaign);

        host.Pump(Geo);
        Assert.Equal(time, Time(campaign));
        refuse = false;
        host.Pump(Geo);
        Assert.NotEqual(time, Time(campaign));
    }

    [Fact]
    public void AnInterceptionThatEndsDoesNotResetTheDogfightTimer()
    {
        var (_, campaign, world) = StrategicInterceptionTests.Create();
        StrategicInterceptionTests.Start(campaign, world);
        var steps = 0;
        // An ended window raises an event but no popup: the timer goes on with the windows that remain.
        var host = new CampaignSession(new Answering(campaign, command =>
        {
            if (command is not AdvanceInterceptions) return null;
            steps++;
            return new([new InterceptionWaiting(1, "STR_UNABLE_TO_ENGAGE_DEPTH")]);
        }), campaign, static () => TimeSpan.Zero);
        host.UseQueries(campaign);

        host.Pump(Dogfight * 2);
        Assert.Equal(2, steps);
    }

    private sealed class SwitchedQueries(ICampaignQuery inner) : ICampaignQuery
    {
        public bool NoBases { get; set; }

        public CampaignOverview QueryOverview() => NoBases ? inner.QueryOverview() with { Bases = [] } : inner.QueryOverview();

        public CampaignStores QueryStores(int baseId) => inner.QueryStores(baseId);
    }

    [Fact]
    public void TimeWaitsForTheStartingBaseAndKeepsRunningOnceTheWorldWasEntered()
    {
        var content = StrategicReadinessTestContent.Load();
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "World");
        var queries = new SwitchedQueries(campaign);
        var host = new CampaignSession(campaign, queries, static () => TimeSpan.Zero);
        var time = Time(campaign);

        Assert.False(host.TimeCanRun);
        host.Pump(Geo);
        Assert.Equal(time, Time(campaign));

        var start = campaign.QueryBaseSites(true).First(site => site.Longitude != 0 || site.Latitude != 0);
        Assert.IsType<StartingBasePlaced>(Assert.Single(campaign.Execute(new PlaceStartingBase(0, "Alpha", start.Longitude, start.Latitude)).Events));
        Assert.True(host.TimeCanRun);
        host.Pump(Geo);
        Assert.NotEqual(time, Time(campaign));

        // A lost base does not take the world back: the clock still runs to the tick that finds no base.
        queries.NoBases = true;
        Assert.True(host.TimeCanRun);
    }

    private sealed record StrangeRequest : IClockCommand;

    [Fact]
    public void AnUnknownClockRequestIsRefusedWithAClassifiedReason()
    {
        var (_, campaign, _) = StrategicInterceptionTests.Create();
        var host = Host(campaign);
        using var local = host.Attach(PlayerId.Local);

        var refused = Assert.IsType<CampaignActionBlocked>(Assert.Single(local.Execute(new StrangeRequest()).Events));
        Assert.Equal(SessionReasons.ClockRequestUnknownCode, refused.Code);
    }

    private static GeoscapeClient ClientOver(Oxce.Mods.Rulesets.Content.RuntimeContent content, CampaignState campaign, IActorCommandTarget commands)
    {
        var session = CampaignUiSession.ForCampaign(campaign, campaign, commands);
        return StrategicWorldGeoscapeScenarioTests.Client(content, session, static () => { },
            static () => throw new InvalidOperationException("No save to load."));
    }

    [Fact]
    public void AFailedDogfightStepShowsInTheClientsStatusLine()
    {
        var (content, campaign, world) = StrategicInterceptionTests.Create();
        StrategicInterceptionTests.Start(campaign, world);
        var client = ClientOver(content, campaign, new Answering(campaign, static command =>
            command is AdvanceInterceptions ? throw new InvalidOperationException("boom") : null));

        client.Tick(Dogfight);
        Assert.Equal("boom", client.Status);
        Assert.Empty(client.Popups);
    }

    [Fact]
    public void ARefusedDogfightStepOpensAPopupInTheClient()
    {
        var (content, campaign, world) = StrategicInterceptionTests.Create();
        StrategicInterceptionTests.Start(campaign, world);
        var client = ClientOver(content, campaign, new Answering(campaign, static command =>
            command is AdvanceInterceptions ? new([CampaignActionBlocked.From(SessionReasons.Covered())]) : null));

        Assert.Empty(client.Popups);
        client.Tick(Dogfight);
        Assert.Single(client.Popups);
    }
}
