using System.Runtime.ExceptionServices;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Sessions;

/// <summary>
/// Starts the work of a background command (<see cref="IBackgroundCommand"/>) for the session (ADR 0043). The work never touches the session's lock;
/// it ends by itself and the frame thread completes the run afterwards.
/// </summary>
public interface ISessionCommandScheduler
{
    void Start(Action work);
}

/// <summary>Runs the work before <see cref="ISessionCommandScheduler.Start"/> returns: the default, so every caller behaves as before the worker existed.</summary>
public sealed class InlineSessionScheduler : ISessionCommandScheduler
{
    public static InlineSessionScheduler Instance { get; } = new();

    public void Start(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        work();
    }
}

/// <summary>
/// Runs each piece of work on a dedicated background thread that carries the starting thread's execution context, so
/// <see cref="AsyncLocal{T}"/> test switches flow into the run. The thread's stack is 8 MB, no smaller than the frame thread's on any platform (the runtime's default is smaller than the main thread's on Linux and macOS), and the size is only reserved address space.
/// </summary>
public sealed class ThreadSessionScheduler : ISessionCommandScheduler
{
    private const int StackSize = 8 * 1024 * 1024;

    public void Start(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var context = ExecutionContext.Capture();
        var thread = new Thread(() =>
        {
            if (context is null) work();
            else ExecutionContext.Run(context, static state => ((Action)state!)(), work);
        }, StackSize)
        { IsBackground = true, Name = "Oxce session command" };
        thread.Start();
    }
}

/// <summary>
/// One background command in flight (<see cref="SessionHandle.Submit"/>): pending, then finished (the worker stored the raw result or the exception that
/// escaped), then completed (the frame thread filtered and broadcast it), then taken. The sender takes its result once with <see cref="TryTake"/>.
/// </summary>
public sealed class SessionRun : IPendingCommand
{
    internal const int Pending = 0, Finished = 1, Completed = 2, Taken = 3;

    private readonly CampaignSession? _session;
    private volatile int _state;
    internal ManualResetEventSlim Done { get; } = new(false);

    internal SessionRun(CampaignSession? session, CampaignSession.Attachment? sender, ICampaignCommand command, int state = Pending)
    {
        _session = session;
        Sender = sender;
        Command = command;
        _state = state;
        if (state != Pending) Done.Set();
    }

    internal CampaignSession.Attachment? Sender { get; }
    internal ICampaignCommand Command { get; }
    internal int State => _state;
    internal CampaignCommandResult? Raw { get; set; }
    internal ExceptionDispatchInfo? Error { get; set; }
    internal CampaignCommandResult? Shown { get; set; }
    internal Dictionary<PlayerId, BattleViewer?> Viewers { get; } = [];

    internal void Finish()
    {
        _state = Finished;
        Done.Set();
    }

    internal void Complete() => _state = Completed;

    /// <summary>The run's answer when it was refused or ran without a worker, as a run already completed.</summary>
    public static SessionRun Answered(CampaignCommandResult result, ICampaignCommand command) =>
        new(null, null, command, Completed) { Shown = result };

    /// <summary>True while the worker has not finished or the frame thread has not completed the run.</summary>
    public bool IsOpen => _state is Pending or Finished;

    /// <summary>
    /// The sender's result, once the run is complete (a finished run is completed here, on the calling frame thread): false before, and false after
    /// the result was taken. The exception that escaped the command is rethrown here, once.
    /// </summary>
    public bool TryTake(out CampaignCommandResult result)
    {
        result = default!;
        if (_state == Finished) _session!.CompleteRun(this);
        if (_state != Completed) return false;
        _state = Taken;
        if (Error is { } error) error.Throw();
        result = Shown!;
        return true;
    }
}
