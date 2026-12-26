using System.Reflection;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Gameplay;

/// <summary>Phase 7 branch 6 S29 (ADR 0043): a background command runs on the session's scheduler with the session busy until the frame thread completes the run.</summary>
public sealed class CampaignSessionRunTests
{
    private static readonly PlayerId First = new(1);
    private static readonly PlayerId Second = new(2);

    private sealed record Background : IBackgroundCommand;

    private sealed record Plain : ICampaignCommand;

    private sealed class Target : IActorCommandTarget
    {
        public List<ICampaignCommand> Executed { get; } = [];
        public Func<ICampaignCommand, CampaignCommandResult> OnExecute { get; set; } = _ => new([new UfoContactLost(7)]);
        public int ThreadId { get; private set; }

        public CampaignCommandResult Execute(ICampaignCommand command) => Execute(PlayerId.Local, command);

        public CampaignCommandResult Execute(PlayerId actor, ICampaignCommand command)
        {
            Executed.Add(command);
            ThreadId = Environment.CurrentManagedThreadId;
            return OnExecute(command);
        }
    }

    private sealed class Recorder : ISessionClient
    {
        public List<SessionEvents> Batches { get; } = [];

        /// <summary>The thread of the last call.</summary>
        public int ThreadId { get; private set; }

        public void OnEvents(SessionEvents batch)
        {
            ThreadId = Environment.CurrentManagedThreadId;
            Batches.Add(batch);
        }
    }

    private sealed class NoQueries : ICampaignQuery
    {
        public CampaignOverview QueryOverview() => throw new InvalidOperationException("read while busy");

        public CampaignStores QueryStores(int baseId) => throw new InvalidOperationException("read while busy");
    }

    private static string Code(CampaignCommandResult result) => Assert.IsType<CampaignActionBlocked>(Assert.Single(result.Events)).Code;

    /// <summary>
    /// The battle's host queries as a counting double: every call is a read of the battle; the controller table gives slot 1 an X-COM unit and the event filter passes
    /// the events.
    /// </summary>
    public class CountingBattle : DispatchProxy
    {
        private int _reads;

        public int Reads => Volatile.Read(ref _reads);

        public static IBattleHostQueries Create(out CountingBattle counter)
        {
            var proxy = Create<IBattleHostQueries, CountingBattle>();
            counter = (CountingBattle)(object)proxy;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Interlocked.Increment(ref _reads);
            return targetMethod!.Name switch
            {
                nameof(IBattleControllerQuery.QueryControllers) =>
                    (IReadOnlyList<BattleUnitController>)[new(1, BattleFaction.Player, 1), new(2, BattleFaction.Hostile, -1)],
                nameof(IBattleEventAudience.FilterEvents) => args![0],
                _ => targetMethod.ReturnType.IsValueType ? Activator.CreateInstance(targetMethod.ReturnType) : null,
            };
        }
    }

    private sealed class BattleProvider(IBattleHostQueries battle) : ICampaignQueryProvider
    {
        public TQuery? GetQuery<TQuery>() where TQuery : class => battle as TQuery;
    }

    /// <summary>Every member of a player's battle queries, called with default arguments; the answers of the <c>Query</c> methods and the inventory check.</summary>
    private static List<object?> ReadEverything(IBattlePlayerQueries queries) =>
    [
        .. typeof(IBattlePlayerQueries).GetMethods().Select(method => (method.Name, Answer: method.Invoke(queries,
                [.. method.GetParameters().Select(static p => p.ParameterType == typeof(string) ? "" : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null)])))
            .Where(static each => each.Name.StartsWith("Query", StringComparison.Ordinal) || each.Name == nameof(IBattlePlayerQueries.CheckInventoryMove))
            .Select(static each => each.Answer),
    ];

    /// <summary>
    /// The plan's counting host query (ADR 0043 rule 3): from the submit until the frame thread completes the run, no battle query of any player, no command of a player
    /// or the host, no host read and no pump reads the battle; every query answers null (the inventory check its unavailable code), the viewer is the snapshot, and the
    /// battle is read again once the run is completed.
    /// </summary>
    [Fact]
    public void FromTheSubmitUntilTheRunIsCompletedNothingReadsTheBattle()
    {
        var battle = CountingBattle.Create(out var counter);
        var session = new CampaignSession(new Target(), new NoQueries());
        var scheduler = new ManualSessionScheduler();
        session.Scheduler = scheduler;
        using var one = session.Attach(First);
        using var two = session.Attach(Second);
        session.UseCampaign(new BattleProvider(battle));
        IBattlePlayerQueries[] players = [one.Battle!, two.Battle!];
        // Idle, the double sees the reads.
        Assert.Equal(new BattleViewer(BattleFaction.Player, 1), players[0].Viewer);
        foreach (var queries in players) ReadEverything(queries);
        Assert.True(counter.Reads > 0);

        var run = one.Submit(new Background());
        var atSubmit = counter.Reads;

        void WhileBusy(bool pump)
        {
            foreach (var queries in players)
            {
                Assert.True(queries.Busy);
                Assert.Equal(SessionReasons.CommandRunning, queries.Refusal?.Code);
                Assert.Null(queries.QueryRunProgress());
                Assert.All(ReadEverything(queries), static answer => Assert.True(answer is null or "battle.inventory-unit-unavailable", $"answered {answer}"));
            }
            Assert.Equal(new BattleViewer(BattleFaction.Player, 1), players[0].Viewer);
            Assert.Null(players[1].Viewer);
            Assert.Equal(SessionReasons.CommandRunning, Code(one.Execute(new KneelUnit(1))));
            Assert.Equal(SessionReasons.CommandRunning, Code(two.Execute(new KneelUnit(1))));
            Assert.Equal(SessionReasons.CommandRunning, Code(two.Submit(new EndTurn(1)).TryTake(out var again) ? again : null!));
            Assert.Equal(SessionReasons.CommandRunning, Code(session.ExecuteAsHost(new KneelUnit(1))));
            Assert.Throws<InvalidOperationException>(() => session.Controllers);
            Assert.Throws<InvalidOperationException>(() => one.GetQuery<IBattleAiProgressQuery>());
            Assert.False(session.TimeCanRun);
            if (pump) session.Pump(TimeSpan.FromMilliseconds(16));
            Assert.Equal(atSubmit, counter.Reads);
        }

        WhileBusy(pump: true);
        Assert.True(scheduler.RunNext());
        // Finished is not completed: still no read until the frame thread completes the run.
        WhileBusy(pump: false);

        session.Pump(TimeSpan.FromMilliseconds(16));
        Assert.False(session.Busy);
        Assert.True(run.TryTake(out _));
        var atCompletion = counter.Reads;
        ReadEverything(players[0]);
        Assert.True(counter.Reads > atCompletion);
    }

    [Fact]
    public void TheInlineSchedulerRunsABackgroundCommandBeforeTheSubmitReturnsAndTheSenderTakesItOnce()
    {
        var target = new Target();
        var session = new CampaignSession(target, new NoQueries());
        var client = new Recorder();
        using var one = session.Attach(First, client);

        var run = one.Submit(new Background());

        Assert.True(session.Busy);
        Assert.True(run.TryTake(out var result));
        Assert.IsType<UfoContactLost>(Assert.Single(result.Events));
        Assert.False(session.Busy);
        Assert.Single(client.Batches);
        Assert.False(run.TryTake(out _));
    }

    [Fact]
    public void ACommandThatIsNotABackgroundOneRunsAtOnceThroughSubmit()
    {
        var target = new Target();
        var session = new CampaignSession(target, new NoQueries());
        using var one = session.Attach(First);
        var scheduler = new ManualSessionScheduler();
        session.Scheduler = scheduler;

        var run = one.Submit(new Plain());

        Assert.False(session.Busy);
        Assert.Equal(0, scheduler.Pending);
        Assert.Single(target.Executed);
        Assert.True(run.TryTake(out _));
    }

    [Fact]
    public void ABusySessionRefusesEveryOtherCommandAndTheHostsOwnBeforeAnyChange()
    {
        var target = new Target();
        var session = new CampaignSession(target, new NoQueries());
        var scheduler = new ManualSessionScheduler();
        session.Scheduler = scheduler;
        using var one = session.Attach(First);
        using var two = session.Attach(Second);

        var run = one.Submit(new Background());

        Assert.True(session.Busy);
        Assert.True(one.Busy);
        Assert.False(run.TryTake(out _));
        Assert.Equal(SessionReasons.CommandRunning, Code(two.Execute(new Plain())));
        Assert.Equal(SessionReasons.CommandRunning, Code(one.Execute(new SelectClockSpeed(CampaignTimeSpeed.FiveSeconds))));
        Assert.Equal(SessionReasons.CommandRunning, Code(session.ExecuteAsHost(new Plain())));
        Assert.Equal(SessionReasons.CommandRunning, Code(two.Submit(new Background()).TryTake(out var again) ? again : null!));
        Assert.False(session.TimeCanRun);
        Assert.Empty(target.Executed);

        Assert.True(scheduler.RunNext());
        // Finished is not completed: the session stays busy until the frame thread completes the run.
        Assert.True(session.Busy);
        Assert.Equal(SessionReasons.CommandRunning, Code(two.Execute(new Plain())));
        Assert.True(run.TryTake(out var result));
        Assert.IsType<UfoContactLost>(Assert.Single(result.Events));
        Assert.False(session.Busy);
        Assert.Single(target.Executed);
        Assert.IsType<UfoContactLost>(Assert.Single(two.Execute(new Plain()).Events));
    }

    [Fact]
    public void ABusySessionReadsNoCampaignAndAllowsAttachAndDetach()
    {
        var session = new CampaignSession(new Target(), new NoQueries());
        session.Scheduler = new ManualSessionScheduler();
        using var one = session.Attach(First);
        one.Submit(new Background());

        Assert.Throws<InvalidOperationException>(() => one.QueryOverview());
        Assert.Throws<InvalidOperationException>(() => one.QueryStores(0));
        Assert.Throws<InvalidOperationException>(() => one.GetQuery<ICampaignQuery>());
        Assert.Throws<InvalidOperationException>(() => session.Controllers);
        Assert.Throws<InvalidOperationException>(() => session.Scheduler = InlineSessionScheduler.Instance);
        using var two = session.Attach(Second);
        two.Dispose();
        Assert.Equal([First], session.Players);
    }

    [Fact]
    public void PumpCompletesAFinishedRunWithTheBroadcastAndTheSenderStillTakesItsResultOnce()
    {
        var target = new Target();
        var session = new CampaignSession(target, new NoQueries());
        var scheduler = new ManualSessionScheduler();
        session.Scheduler = scheduler;
        var heard = new Recorder();
        using var one = session.Attach(First);
        using var two = session.Attach(Second, heard);
        var run = one.Submit(new Background());

        // Pumped while the worker has not finished: nothing happens.
        session.Pump(TimeSpan.FromMilliseconds(16));
        Assert.True(session.Busy);
        Assert.Empty(heard.Batches);

        scheduler.RunNext();
        session.Pump(TimeSpan.FromMilliseconds(16));

        Assert.False(session.Busy);
        var batch = Assert.Single(heard.Batches);
        Assert.Equal(First, batch.Actor);
        Assert.Null(batch.Command);
        Assert.True(run.TryTake(out var result));
        Assert.IsType<UfoContactLost>(Assert.Single(result.Events));
        Assert.False(run.TryTake(out _));
        Assert.Single(heard.Batches);
    }

    [Fact]
    public void AnExceptionThatEscapedTheCommandIsRethrownOnceToTheSenderAndPumpNeverThrowsIt()
    {
        var target = new Target { OnExecute = _ => throw new InvalidOperationException("escaped") };
        var session = new CampaignSession(target, new NoQueries());
        var scheduler = new ManualSessionScheduler();
        session.Scheduler = scheduler;
        using var one = session.Attach(First);
        var run = one.Submit(new Background());
        scheduler.RunNext();

        session.Pump(TimeSpan.FromMilliseconds(16));

        Assert.False(session.Busy);
        Assert.Equal("escaped", Assert.Throws<InvalidOperationException>(() => run.TryTake(out _)).Message);
        Assert.False(run.TryTake(out _));
        Assert.Empty(session.Faults);
    }

    [Fact]
    public void AnExceptionWhoseSenderDetachedIsRecordedAsAFaultAndWaitForRunReturnsIt()
    {
        var target = new Target { OnExecute = _ => throw new InvalidOperationException("escaped") };
        var session = new CampaignSession(target, new NoQueries());
        var scheduler = new ManualSessionScheduler();
        session.Scheduler = scheduler;
        var one = session.Attach(First);
        one.Submit(new Background());
        scheduler.RunNext();
        one.Dispose();

        var escaped = session.WaitForRun();

        Assert.Equal("escaped", escaped?.Message);
        Assert.False(session.Busy);
        Assert.Contains("escaped", Assert.Single(session.Faults));
        Assert.Null(session.WaitForRun());
    }

    [Fact]
    public void TheThreadSchedulerRunsTheCommandOnAnotherThreadAndWaitForRunCompletesIt()
    {
        var target = new Target();
        var session = new CampaignSession(target, new NoQueries()) { Scheduler = new ThreadSessionScheduler() };
        var heard = new Recorder();
        using var one = session.Attach(First);
        using var two = session.Attach(Second, heard);
        var run = one.Submit(new Background());

        Assert.Null(session.WaitForRun());

        Assert.NotEqual(Environment.CurrentManagedThreadId, target.ThreadId);
        // The clients hear it on the thread that completes the run, not on the worker's (ISessionClient).
        Assert.Equal(Environment.CurrentManagedThreadId, heard.ThreadId);
        Assert.False(session.Busy);
        Assert.Single(heard.Batches);
        Assert.True(run.TryTake(out _));
    }

    private sealed class FundingHost : ICampaignQueryProvider, ICampaignFundingQuery
    {
        public IReadOnlyList<CampaignCountryFunding> QueryFunding() => [new("STR_USA", 600, 0)];

        public TQuery? GetQuery<TQuery>() where TQuery : class => this as TQuery;
    }

    /// <summary>
    /// Audit UI7: a typed query a client cached at attach refuses at once while a worker holds the command, instead of
    /// waiting for the campaign's lock on the frame thread, and answers again once the run is completed.
    /// </summary>
    [Fact]
    public void ACachedTypedQueryRefusesWhileTheWorkerRunsAndAnswersAfterwards()
    {
        using var release = new ManualResetEventSlim(false);
        var target = new Target
        {
            OnExecute = _ =>
            {
                if (!release.Wait(TimeSpan.FromSeconds(60))) throw new TimeoutException("the test never released the worker");
                return new([new UfoContactLost(7)]);
            },
        };
        var session = new CampaignSession(target, new NoQueries()) { Scheduler = new ThreadSessionScheduler() };
        session.UseCampaign(new FundingHost());
        using var one = session.Attach(First);
        var funding = one.GetQuery<ICampaignFundingQuery>()!;
        Assert.Equal(600, Assert.Single(funding.QueryFunding()).Funding);
        try
        {
            one.Submit(new Background());
            var refused = Assert.Throws<InvalidOperationException>(() => funding.QueryFunding());
            Assert.StartsWith(SessionReasons.CommandRunning, refused.Message, StringComparison.Ordinal);
        }
        finally { release.Set(); }
        Assert.Null(session.WaitForRun());
        Assert.Equal(600, Assert.Single(funding.QueryFunding()).Funding);
    }

    /// <summary>Audit UI7: a session bound to its frame thread refuses a pump or a submit from any other thread.</summary>
    [Fact]
    public void ASessionBoundToItsFrameThreadRefusesAPumpOrSubmitFromAnotherThread()
    {
        var session = new CampaignSession(new Target(), new NoQueries());
        using var one = session.Attach(First);
        session.BindFrameThread();
        Assert.True(one.Submit(new Plain()).TryTake(out _));
        // A thread of its own: a pool thread could be the test's own thread.
        (Exception? Pump, Exception? Submit) other = default;
        var thread = new Thread(() => other = (
            Record.Exception(() => session.Pump(TimeSpan.FromMilliseconds(16))),
            Record.Exception(() => one.Submit(new Plain()))));
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        Assert.Equal("Pumping the session runs on the host's frame thread only.", Assert.IsType<InvalidOperationException>(other.Pump).Message);
        Assert.Equal("Submitting a command runs on the host's frame thread only.", Assert.IsType<InvalidOperationException>(other.Submit).Message);
    }

    private static readonly AsyncLocal<string?> Switch = new();

    [Fact]
    public void AnAsyncLocalSwitchTheSenderSetIsSeenByTheCommandOnTheWorker()
    {
        string? seen = null;
        var target = new Target { OnExecute = _ => { seen = Switch.Value; return new([new UfoContactLost(7)]); } };
        var session = new CampaignSession(target, new NoQueries()) { Scheduler = new ThreadSessionScheduler() };
        using var one = session.Attach(First);
        Switch.Value = "on";
        try
        {
            one.Submit(new Background());
            Assert.Null(session.WaitForRun());
        }
        finally { Switch.Value = null; }

        Assert.Equal("on", seen);
    }

    [Fact]
    public void ACompletionThatFailsEndsTheRunWithTheExceptionForItsSenderAndNeverWithNoResult()
    {
        // A command whose result has no event list breaks the broadcast on the frame thread: the sender takes that failure once, and the session is idle after.
        var target = new Target { OnExecute = _ => new(null!) };
        var session = new CampaignSession(target, new NoQueries());
        var scheduler = new ManualSessionScheduler();
        session.Scheduler = scheduler;
        using var one = session.Attach(First);
        var run = one.Submit(new Background());
        scheduler.RunNext();

        session.Pump(TimeSpan.FromMilliseconds(16));

        Assert.False(session.Busy);
        Assert.False(run.IsOpen);
        Assert.Throws<ArgumentNullException>(() => run.TryTake(out _));
        Assert.False(run.TryTake(out _));
    }

    /// <summary>
    /// The no-wait guarantees on real threads (ADR 0043 rule 3): while a worker holds the command, the frame thread's pump, readiness, busy flag and every other command
    /// return at once, and the command's own host-routed command (an extension's) is refused at once on the worker instead of waiting for the frame thread.
    /// </summary>
    [Fact]
    public void WhileAWorkerHoldsTheCommandTheFrameThreadsCallsAndTheWorkersHostRoutedCommandReturnAtOnce()
    {
        using var started = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        CampaignSession session = null!;
        CampaignCommandResult? hostRouted = null;
        var target = new Target
        {
            OnExecute = _ =>
            {
                // The worker's own command originates a host command, as an extension does: the session is busy, so the answer is a refusal and no wait.
                hostRouted = session.ExecuteAsHost(new Plain());
                started.Set();
                if (!release.Wait(TimeSpan.FromSeconds(60))) throw new TimeoutException("the test never released the worker");
                return new([new UfoContactLost(7)]);
            },
        };
        session = new CampaignSession(target, new NoQueries()) { Scheduler = new ThreadSessionScheduler() };
        var heard = new Recorder();
        using var one = session.Attach(First);
        using var two = session.Attach(Second, heard);
        try
        {
            var run = one.Submit(new Background());
            Assert.True(started.Wait(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken));
            Assert.Equal(SessionReasons.CommandRunning, Code(hostRouted!));

            // Each call is made from another thread, so a lock-order regression fails here instead of hanging the run. A thread of its
            // own: beside the other tests a turn on the thread pool can take longer than the limit.
            Exception? failure = null;
            var calls = new Thread(() => failure = Record.Exception(() =>
            {
                session.Pump(TimeSpan.FromMilliseconds(16));
                Assert.True(session.Busy);
                Assert.False(session.TimeCanRun);
                Assert.True(two.Busy);
                Assert.Equal(SessionReasons.CommandRunning, Code(two.Execute(new Plain())));
                Assert.Equal(SessionReasons.CommandRunning, Code(session.ExecuteAsHost(new Plain())));
                Assert.Throws<InvalidOperationException>(() => two.QueryOverview());
            }))
            {
                IsBackground = true,
            };
            calls.Start();
            // A call that waited for the worker times out here instead of hanging the run.
            Assert.True(calls.Join(TimeSpan.FromSeconds(30)));
            Assert.Null(failure);
            Assert.False(run.TryTake(out _));
        }
        finally { release.Set(); }

        Assert.Null(session.WaitForRun());
        Assert.False(session.Busy);
        Assert.Single(heard.Batches);
    }

    [Fact]
    public void ARefusalTheWorkersCommandAnswersIsTheRunsResultAndIsNotBroadcast()
    {
        // The battle runtime's guard answers a faulted battle with an ordinary refusal result: it reaches the sender as the run's result.
        var target = new Target { OnExecute = _ => new([new CampaignActionBlocked("The battle stopped.") { Code = "battle.faulted" }]) };
        var session = new CampaignSession(target, new NoQueries());
        var scheduler = new ManualSessionScheduler();
        session.Scheduler = scheduler;
        var heard = new Recorder();
        using var one = session.Attach(First);
        using var two = session.Attach(Second, heard);
        var run = one.Submit(new Background());
        scheduler.RunNext();
        session.Pump(TimeSpan.FromMilliseconds(16));

        Assert.True(run.TryTake(out var result));
        Assert.Equal("battle.faulted", Code(result));
        Assert.False(session.Busy);
        Assert.Empty(heard.Batches);
    }
}
