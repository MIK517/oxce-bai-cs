using System.Collections.Concurrent;
using Oxce.FixtureSupport;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Mods;

/// <summary>The scheduler of the load's parallel loop, which must not wait for a turn on a busy thread pool.</summary>
public sealed class WaiterRunsTaskSchedulerTests
{
    [Fact]
    public void ALoopWhoseHelpersNeverGetAThreadIsFinishedByItsCaller()
    {
        var queued = new ConcurrentQueue<Action>();
        var done = new ConcurrentBag<int>();
        Run(() => Parallel.ForEach(Items(100), new ParallelOptions { TaskScheduler = new WaiterRunsTaskScheduler(queued.Enqueue) }, done.Add));
        Assert.Equal(Enumerable.Range(0, 100), done.Order());
        // The loop did ask for help; a helper that gets its thread after the end does nothing.
        Assert.NotEmpty(queued);
        foreach (var helper in queued) helper();
        Assert.Equal(100, done.Count);
    }

    [Fact]
    public void ALoopOnThePoolDoesEachItemOnceAndGivesItsErrors()
    {
        var options = new ParallelOptions { TaskScheduler = new WaiterRunsTaskScheduler() };
        var done = new ConcurrentBag<int>();
        Run(() => Parallel.ForEach(Items(1000), options, done.Add));
        Assert.Equal(Enumerable.Range(0, 1000), done.Order());
        AggregateException? error = null;
        Run(() => error = Assert.Throws<AggregateException>(() => Parallel.ForEach(Items(100), options, static item =>
        {
            if (item == 50) throw new InvalidDataException("item 50");
        })));
        Assert.Equal("item 50", Assert.IsType<InvalidDataException>(Assert.Single(error!.InnerExceptions)).Message);
    }

    [Fact]
    public void TheStartsImagesAreReadOnIt()
    {
        using var fixture = new TemporaryModFixture("extraSprites:\n  - type: BIGOBS.PCK\n    files:\n      0: Folder/\n");
        TestFixtures.WriteGameImages(fixture.ModRoot);
        RuntimePresentationResourcesTests.Write(fixture, "Folder/broken.bmp", [1, 2, 3]);
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content.Presentation;
        // The loop opens the sets as it goes, so the warning of an unreadable image comes from inside one of its tasks.
        var schedulers = new ConcurrentQueue<TaskScheduler>();
        content.ImageWarning = _ => schedulers.Enqueue(TaskScheduler.Current);
        Run(content.RequireGameResources);
        Assert.IsType<WaiterRunsTaskScheduler>(Assert.Single(schedulers));
    }

    // Read one at a time, as the load's images are; a list or a range would be divided by its indexes.
    private static IEnumerable<int> Items(int count)
    {
        for (var item = 0; item < count; item++) yield return item;
    }

    // On a thread of its own, as the application's load, and so that a loop that hangs fails the test instead of the run.
    private static void Run(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => error = Record.Exception(action)) { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "The loop waits for a helper that never started.");
        Assert.Null(error);
    }
}
