using System.Reflection;
using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Gameplay;

/// <summary>Phase 8 branch 1 S2 (ADR 0053): the session port a screen reaches the host through.</summary>
public sealed class SessionPortTests
{
    private static readonly PlayerId First = new(1);
    private static readonly PlayerId Second = new(2);
    private static readonly CampaignTime Noon = new(3, 14, 2, 1999, 12, 0, 0);

    private sealed record Background : IBackgroundCommand;

    private sealed record Plain : ICampaignCommand;

    private sealed class Target : IActorCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) => Execute(PlayerId.Local, command);

        public CampaignCommandResult Execute(PlayerId actor, ICampaignCommand command) => new([new UfoContactLost(actor.Value)]);
    }

    /// <summary>A campaign whose one base is placed at noon, so the world has been entered.</summary>
    private sealed class Overview : ICampaignQuery
    {
        public CampaignOverview QueryOverview() =>
            new(new(new Guid("8b0b8f2a-5f0e-4d43-9c49-0e0a5d1e2f01")), "test", Noon, 0, 0, 0, 0,
                [new(1, "Base", 0, 0, [], 0, 0, 0, 0, 0)]);

        public CampaignStores QueryStores(int baseId) => throw new InvalidOperationException("not read");
    }

    /// <summary>Answers every query interface with a proxy whose calls return defaults, and a class query with an object of its own.</summary>
    public class AnyQuery : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.ReturnType.IsValueType && targetMethod.ReturnType != typeof(void) ? Activator.CreateInstance(targetMethod.ReturnType) : null;
    }

    private sealed class EveryQuery : ICampaignQueryProvider
    {
        public TQuery? GetQuery<TQuery>() where TQuery : class =>
            typeof(TQuery).IsInterface ? DispatchProxy.Create<TQuery, AnyQuery>() : null;
    }

    private static object? Query(ISessionPort port, Type type) =>
        typeof(ICampaignQueryProvider).GetMethod(nameof(ICampaignQueryProvider.GetQuery))!.MakeGenericMethod(type).Invoke(port, null);

    [Fact]
    public void GetQueryAnswersOnlyTheRegisteredClientQueries()
    {
        var session = new CampaignSession(new Target(), new Overview());
        session.UseQueries(new EveryQuery());
        using var handle = session.Attach(First);
        ISessionPort port = handle;

        foreach (var type in SessionClientQueries.Types)
        {
            var query = Query(port, type);
            Assert.NotNull(query);
            Assert.IsAssignableFrom(type, query);
        }

        // The host's queries are not handed out, though the host publishes them: the battle's (the player's own come from Battle), the AI's progress,
        // command targets and an interface that merely derives from a registered one.
        foreach (var type in new[] { typeof(IBattleHostQueries), typeof(IBattleQuery), typeof(IBattleViewQuery), typeof(IBattleAiProgressQuery), typeof(IBattleOutcomeQuery),
                     typeof(ICampaignCommandTarget), typeof(IActorCommandTarget), typeof(IUnitControllers), typeof(IDerivedWorldQuery) })
            Assert.Null(Query(port, type));
    }

    public interface IDerivedWorldQuery : ICampaignWorldQuery;

    [Fact]
    public void ASubmittedBackgroundCommandIsPolledThroughThePendingResult()
    {
        var session = new CampaignSession(new Target(), new Overview());
        var scheduler = new ManualSessionScheduler();
        session.Scheduler = scheduler;
        using var handle = session.Attach(First);
        ISessionPort port = handle;

        var pending = port.Submit(new Background());
        Assert.True(pending.IsOpen);
        Assert.True(port.Busy);
        Assert.True(port.ClockView.Busy);
        Assert.False(pending.TryTake(out _));
        Assert.True(scheduler.RunNext());

        Assert.True(pending.TryTake(out var result));
        Assert.Equal(First.Value, Assert.IsType<UfoContactLost>(Assert.Single(result.Events)).UniqueId);
        Assert.False(pending.IsOpen);
        Assert.False(pending.TryTake(out _));
        Assert.False(port.Busy);

        // Another command, and a refusal while busy, come back answered.
        var plain = port.Submit(new Plain());
        Assert.False(plain.IsOpen);
        Assert.True(plain.TryTake(out _));
        var open = port.Submit(new Background());
        var refused = port.Submit(new Plain());
        Assert.True(refused.TryTake(out var refusal));
        Assert.Equal(SessionReasons.CommandRunning, Assert.IsType<CampaignActionBlocked>(Assert.Single(refusal.Events)).Code);
        Assert.True(scheduler.RunNext());
        Assert.True(open.TryTake(out _));
    }

    [Fact]
    public void AnAnsweredPendingCommandIsTakenOnce()
    {
        var pending = PendingCommands.Answered(new([new UfoContactLost(4)]));
        Assert.False(pending.IsOpen);
        Assert.True(pending.TryTake(out var result));
        Assert.Single(result.Events);
        Assert.False(pending.TryTake(out _));
    }

    [Fact]
    public void TheClockViewIsAValueOfTheHostClock()
    {
        var session = new CampaignSession(new Target(), new Overview());
        var scheduler = new ManualSessionScheduler();
        session.Scheduler = scheduler;
        using var one = session.Attach(First);
        using var two = session.Attach(Second);
        ISessionPort port = one;

        var idle = port.ClockView;
        Assert.Equal(new SessionClockView(Noon, CampaignTimeSpeed.FiveSeconds, true, null, true, false), idle);
        Assert.False(idle.Paused);

        Assert.Empty(Assert.IsType<CampaignCommandResult>(port.Execute(new SelectClockSpeed(CampaignTimeSpeed.OneHour))).Events.OfType<CampaignActionBlocked>());
        // Another player's cover pauses the clock for everyone; the view is a copy, so the one taken before does not change.
        two.Execute(new ReportClockCover(true));
        var covered = port.ClockView;
        Assert.Equal(CampaignTimeSpeed.OneHour, covered.Speed);
        Assert.False(covered.TimeCanRun);
        Assert.True(covered.Paused);
        Assert.True(idle.TimeCanRun);

        // While a command runs, the campaign's time is not read.
        two.Execute(new ReportClockCover(false));
        var pending = port.Submit(new Background());
        var busy = port.ClockView;
        Assert.Null(busy.Time);
        Assert.True(busy.Busy);
        Assert.True(busy.Paused);
        Assert.True(scheduler.RunNext());
        Assert.True(pending.TryTake(out _));
        Assert.Equal(Noon, port.ClockView.Time);

        // A halted clock is paused with its reason, though the host would let time run; a speed button resumes it.
        session.Clock.Halt("stopped");
        var halted = port.ClockView;
        Assert.Equal((false, "stopped", true, false), (halted.Running, halted.HaltReason, halted.TimeCanRun, halted.Busy));
        Assert.True(halted.Paused);
        port.Execute(new SelectClockSpeed(CampaignTimeSpeed.OneHour));
        Assert.Equal((true, null, false), (port.ClockView.Running, port.ClockView.HaltReason, port.ClockView.Paused));
    }

    [Fact]
    public void TheEventStreamIsKeptOnlyAfterItIsAskedForAndHoldsThePlayersView()
    {
        var session = new CampaignSession(new Target(), new Overview());
        using var one = session.Attach(First);
        using var two = session.Attach(Second);
        var port = one;

        // Nothing is kept before the first call, which asks for the stream.
        two.Execute(new Plain());
        Assert.Empty(port.TakeEvents());

        two.Execute(new Plain());
        one.Execute(new Plain());
        var heard = port.TakeEvents();
        Assert.Equal(2, heard.Count);
        // Another player's command is not shown, only its events; the player's own command is.
        Assert.Equal(Second, heard[0].Actor);
        Assert.Null(heard[0].Command);
        Assert.Equal(First, heard[1].Actor);
        Assert.IsType<Plain>(heard[1].Command);
        Assert.Empty(port.TakeEvents());

        // A refusal changes nothing, so it is not in anyone's stream.
        one.Dispose();
        Assert.Equal(SessionReasons.PlayerNotAttached, Assert.IsType<CampaignActionBlocked>(Assert.Single(one.Execute(new Plain()).Events)).Code);
        Assert.Empty(port.TakeEvents());
    }

    [Fact]
    public void TheBattleFeedOverAPortTellsWhoseEachBatchIs()
    {
        var session = new CampaignSession(new Target(), new Overview());
        using var one = session.Attach(First);
        using var two = session.Attach(Second);
        two.Execute(new Plain());

        // Asked for at construction: what came before is not kept, everything after is.
        var feed = new BattleSessionFeed(one);
        two.Execute(new Plain());
        one.Execute(new Plain());
        Assert.Equal([(Second, false), (First, true)], feed.Take().Select(batch => (batch.Actor, feed.IsOwn(batch))));
        Assert.Empty(feed.Take());
        Assert.Empty(one.TakeEvents());
    }

    private sealed record HostBattle : IBattleCommand;

    [Fact]
    public void TheBattleFeedKeepsTheHostsBattleCommandsAndDropsItsOtherSteps()
    {
        var session = new CampaignSession(new Target(), new Overview());
        using var one = session.Attach(First);
        var feed = new BattleSessionFeed(one);
        // The client did not send it, so nothing else tells it: a host's or an extension's battle command is shown like another player's.
        session.ExecuteAsHost(new HostBattle());
        var heard = Assert.Single(feed.Take());
        Assert.Equal((PlayerId.Host, false), (heard.Actor, feed.IsOwn(heard)));
        Assert.Equal(PlayerId.Host.Value, Assert.IsType<UfoContactLost>(Assert.Single(heard.Events)).UniqueId);
        session.ExecuteAsHost(new Plain());
        Assert.Empty(feed.Take());
    }
}
