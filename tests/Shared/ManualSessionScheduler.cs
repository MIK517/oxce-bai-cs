using Oxce.Gameplay.Sessions;

namespace Oxce.TestSupport;

/// <summary>A scheduler that holds the work until the test runs it, so a test can pin the session's busy state between the submit and the run (ADR 0043).</summary>
internal sealed class ManualSessionScheduler : ISessionCommandScheduler
{
    private readonly Queue<Action> _work = new();

    public int Pending => _work.Count;

    public void Start(Action work) => _work.Enqueue(work);

    /// <summary>Runs the oldest piece of work on the calling thread; false when none waits.</summary>
    public bool RunNext()
    {
        if (!_work.TryDequeue(out var work)) return false;
        work();
        return true;
    }
}
