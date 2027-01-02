using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Gameplay;

/// <summary>Phase 7 branch 6 S29 (ADR 0043): the app's save, load and exit around a session whose background command may be running (<see cref="HostSaveGuard"/>).</summary>
public sealed class HostSaveGuardTests
{
    private sealed record Background : IBackgroundCommand;

    private sealed class Target(Func<CampaignCommandResult> execute) : IActorCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) => execute();

        public CampaignCommandResult Execute(PlayerId actor, ICampaignCommand command) => execute();
    }

    private sealed class NoQueries : ICampaignQuery
    {
        public CampaignOverview QueryOverview() => throw new InvalidOperationException("read");

        public CampaignStores QueryStores(int baseId) => throw new InvalidOperationException("read");
    }

    private static CampaignCommandResult Contact() => new([new UfoContactLost(7)]);

    [Fact]
    public void ASaveOrLoadWhileTheSessionIsBusyIsRefusedWithoutRunningAndRunsOnceTheRunIsCompleted()
    {
        var session = new CampaignSession(new Target(Contact), new NoQueries());
        var scheduler = new ManualSessionScheduler();
        session.Scheduler = scheduler;
        using var one = session.Attach(new PlayerId(1));
        var (saved, loaded) = (0, 0);
        one.Submit(new Background());

        var save = Assert.Throws<InvalidOperationException>(() => HostSaveGuard.Save(session, () => saved++));
        var load = Assert.Throws<InvalidOperationException>(() => HostSaveGuard.Load(session, () => ++loaded));
        Assert.Equal($"{SessionReasons.CommandRunning}: the AI's turn is running; save when it ends.", save.Message);
        Assert.Equal($"{SessionReasons.CommandRunning}: the AI's turn is running; load when it ends.", load.Message);
        // Finished is not completed: still refused.
        scheduler.RunNext();
        Assert.Throws<InvalidOperationException>(() => HostSaveGuard.Save(session, () => saved++));
        Assert.Equal((0, 0), (saved, loaded));

        session.Pump(TimeSpan.FromMilliseconds(16));
        HostSaveGuard.Save(session, () => saved++);
        Assert.Equal(1, HostSaveGuard.Load(session, () => ++loaded));
        // No session attached yet (the app's load at start): never busy.
        HostSaveGuard.Save(null, () => saved++);
        Assert.Equal((2, 1), (saved, loaded));
    }

    [Fact]
    public void TheCloseWaitsForTheRunOnItsWorkerAndCompletesItBeforeTheSave()
    {
        using var started = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        var finished = false;
        var target = new Target(() =>
        {
            started.Set();
            if (!release.Wait(TimeSpan.FromSeconds(60))) throw new TimeoutException("the test never released the worker");
            finished = true;
            return Contact();
        });
        var session = new CampaignSession(target, new NoQueries()) { Scheduler = new ThreadSessionScheduler() };
        using var one = session.Attach(new PlayerId(1));
        var seen = new List<(bool Finished, bool Busy)>();
        one.Submit(new Background());
        Assert.True(started.Wait(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken));

        // The exit runs on another thread while the worker still holds the command; the save sees the run done and completed. A thread
        // of its own: beside the other tests a turn on the thread pool can take longer than the limits here.
        Exception? failure = null;
        var close = new Thread(() => failure = Record.Exception(() => Assert.Null(HostSaveGuard.Close(session, () => seen.Add((Volatile.Read(ref finished), session.Busy))))))
        {
            IsBackground = true,
        };
        close.Start();
        // The close blocks on the held worker: it cannot end before the release.
        var early = close.Join(TimeSpan.FromMilliseconds(200));
        Assert.False(early, $"The close did not wait for the run: {failure?.ToString() ?? "it returned"}");
        release.Set();
        Assert.True(close.Join(TimeSpan.FromSeconds(30)));

        Assert.Null(failure);
        Assert.Equal([(true, false)], seen);
        Assert.False(session.Busy);
    }

    [Fact]
    public void NoSaveFollowsAnExceptionThatEscapedTheRunAndARefusedSaveIsReported()
    {
        var session = new CampaignSession(new Target(static () => throw new InvalidOperationException("escaped")), new NoQueries());
        var scheduler = new ManualSessionScheduler();
        session.Scheduler = scheduler;
        using var one = session.Attach(new PlayerId(1));
        var saved = 0;
        one.Submit(new Background());
        scheduler.RunNext();

        Assert.Equal("The running command failed and no save was written: InvalidOperationException: escaped", HostSaveGuard.Close(session, () => saved++));
        Assert.Equal(0, saved);
        Assert.False(session.Busy);

        // With no run, the save runs; a save the campaign refuses (a pending acknowledgement) is the line to report.
        Assert.Null(HostSaveGuard.Close(session, () => saved++));
        Assert.Equal(1, saved);
        Assert.Equal("The campaign was not saved", HostSaveGuard.Close(session, static () => throw new InvalidOperationException("The campaign was not saved")));
        // A file that cannot be written is told too, not thrown past the exit.
        Assert.Equal("kept in a.bak", HostSaveGuard.Close(session, static () => throw new IOException("kept in a.bak")));
        Assert.Equal("denied", HostSaveGuard.Close(session, static () => throw new UnauthorizedAccessException("denied")));
        // So is a campaign too large to be read again, which the writer does not write.
        Assert.Equal("too large", HostSaveGuard.Close(session, static () => throw new FormatException("too large")));
        Assert.Null(HostSaveGuard.Close(null, null));
    }

    [Fact]
    public void TheCloseFinishesABattleBeforeTheSaveAndAFinishThatIsRefusedWritesNoSave()
    {
        var order = new List<string>();
        Assert.Null(HostSaveGuard.Close(null, () => order.Add("save"), () =>
        {
            order.Add("finish");
            return null;
        }));
        Assert.Equal(["finish", "save"], order);

        order.Clear();
        var line = HostSaveGuard.Close(null, () => order.Add("save"), () =>
        {
            order.Add("finish");
            return "battle.generation-failed";
        });
        Assert.Equal("The battle could not be finished and no save was written: battle.generation-failed", line);
        Assert.Equal(["finish"], order);

        // With no save to write there is nothing to finish for.
        Assert.Null(HostSaveGuard.Close(null, null, () => throw new InvalidOperationException("must not run")));
    }
}
