using System.Diagnostics;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>Waits for another thread that never ends when the code is wrong: that must fail its test and not hang the run. No test passes or fails by how long a wait takes otherwise.</summary>
internal static class WithinLimit
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(180);

    /// <summary>Runs what may never return on a thread that is left behind then.</summary>
    public static void Run(Action action, string what)
    {
        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(action)) { IsBackground = true };
        thread.Start();
        Join(thread, what);
        Assert.Null(failure);
    }

    /// <summary>Runs a wait, and lets what it waits for happen only when it is waiting.</summary>
    public static void RunBefore(Action wait, Action release, string what)
    {
        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(wait)) { IsBackground = true };
        thread.Start();
        var since = Stopwatch.StartNew();
        while ((thread.ThreadState & System.Threading.ThreadState.WaitSleepJoin) == 0)
        {
            Assert.True(thread.IsAlive, "It did not wait.");
            Check(since, what);
            Thread.Yield();
        }
        release();
        Join(thread, what);
        Assert.Null(failure);
    }

    public static void Join(Thread thread, string what) => Assert.True(thread.Join(Limit), what);

    public static void Wait(ManualResetEventSlim signal, string what) => Assert.True(signal.Wait(Limit, TestContext.Current.CancellationToken), what);

    /// <summary>For a loop over what another thread does.</summary>
    public static void Check(Stopwatch since, string what) => Assert.True(since.Elapsed < Limit, what);
}
