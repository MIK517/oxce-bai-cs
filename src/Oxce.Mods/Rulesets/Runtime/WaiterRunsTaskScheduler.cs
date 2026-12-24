namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>
/// The thread pool for a <see cref="Parallel"/> loop called from a thread of its own, as the application's load is. The loop ends by
/// waiting for every helper it queued. The default scheduler lets only a pool thread take such a helper back, so when the pool is
/// busy the caller waits for its turn there with all the work done. Here the waiting thread runs a helper that has not started,
/// which then finds nothing left to do.
/// </summary>
public sealed class WaiterRunsTaskScheduler : TaskScheduler
{
    private readonly Action<Action> _queue;

    /// <param name="queue">Runs an action on another thread, at any time or never; null for the thread pool.</param>
    public WaiterRunsTaskScheduler(Action<Action>? queue = null) =>
        _queue = queue ?? (static action => ThreadPool.UnsafeQueueUserWorkItem(static state => state(), action, preferLocal: false));

    // A task that a waiter ran first is not run again: TryExecuteTask refuses it.
    protected override void QueueTask(Task task) => _queue(() => TryExecuteTask(task));

    protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => TryExecuteTask(task);

    // For debuggers only; the queue keeps the tasks.
    protected override IEnumerable<Task> GetScheduledTasks() => [];
}
