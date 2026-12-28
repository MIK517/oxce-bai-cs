namespace Oxce.UnitTests.Engine;

/// <summary>
/// The sounds' loads of an audio service, which wait until the test runs them on its own thread. The tests run on the thread pool's threads, so one that waits for the pool holds a thread that the load may need, and on a busy
/// machine the pool adds no other for many seconds.
/// </summary>
internal sealed class HeldLoads : TaskScheduler
{
    private readonly Queue<Task> _loads = new();

    public int Count => _loads.Count;

    public void Run()
    {
        while (_loads.TryDequeue(out var load)) TryExecuteTask(load);
    }

    protected override void QueueTask(Task task) => _loads.Enqueue(task);

    // The service waits for its loads when it is closed, and one that was never run has to end then. Run passes over it later.
    protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => TryExecuteTask(task);

    protected override IEnumerable<Task> GetScheduledTasks() => _loads;
}
