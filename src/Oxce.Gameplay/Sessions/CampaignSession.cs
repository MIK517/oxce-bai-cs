using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Sessions;

/// <summary>
/// The host's session layer (ADR 0037): players attach to it, every command carries its sender, unit commands are
/// authorized before the simulation runs, and committed events reach every attached client. Single-player is one
/// session with one local player. The host clock (<see cref="Clock"/>) belongs to the session: its time advances run as
/// <see cref="PlayerId.Host"/> and are broadcast like any other command. The screen stack is a client concern.
/// </summary>
public sealed class CampaignSession
{
    private readonly IActorCommandTarget _commands;
    private readonly object _gate = new();
    private readonly List<Attachment> _attachments = [];
    private readonly List<string> _faults = [];
    private IUnitControllers? _controllers;
    private BattleUnitControllers? _ownership;
    private IBattleHostQueries? _battle;
    private ICampaignQueryProvider? _provider;
    private readonly Dictionary<PlayerId, IBattlePlayerQueries> _playerQueries = [];
    private bool _dispatching;
    private bool _hostLoop;
    private bool _worldEntered;
    private TimeSpan _dogfightElapsed;
    private volatile bool _busy;
    private long _revision;
    private SessionRun? _run;
    private ISessionCommandScheduler _scheduler = InlineSessionScheduler.Instance;
    private IBattleAiProgressQuery? _progress;
    private Dictionary<PlayerId, BattleViewer?> _snapshot = [];

    /// <summary>
    /// True from the submit of a background command (<see cref="SessionHandle.Submit"/>) until its run is completed on the frame thread (ADR 0043). Read with no
    /// lock: while it is true nothing on the frame thread may read the campaign, whose transaction gate the worker holds.
    /// </summary>
    public bool Busy => _busy;

    /// <summary>The background command that keeps the session <see cref="Busy"/>, for the frame thread; null for none.</summary>
    public ICampaignCommand? Running => _run?.Command;

    /// <summary>Starts the work of background commands: inline by default (the command runs before the submit returns), a thread in the app, a manual queue in tests.</summary>
    public ISessionCommandScheduler Scheduler
    {
        get { lock (_gate) return _scheduler; }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            lock (_gate)
            {
                ThrowIfBusy();
                _scheduler = value;
            }
        }
    }

    internal void ThrowIfBusyUnlocked() => ThrowIfBusy();

    private int _frameThread;

    /// <summary>
    /// Binds <see cref="Pump"/> and <see cref="SessionHandle.Submit"/> to the calling thread, the host's frame thread: a call
    /// from any other thread then throws instead of racing the frame (audit UI7). A host loop binds it once; a session left
    /// unbound (tests that call from several threads on purpose) checks nothing.
    /// </summary>
    public void BindFrameThread() => Volatile.Write(ref _frameThread, Environment.CurrentManagedThreadId);

    private void ThrowIfOffFrameThread(string action)
    {
        var bound = Volatile.Read(ref _frameThread);
        if (bound != 0 && bound != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException($"{action} runs on the host's frame thread only.");
    }

    private void ThrowIfBusy()
    {
        if (_busy) throw new InvalidOperationException(SessionReasons.CommandRunning + ": " + SessionReasons.Running().Text);
    }

    /// <param name="stopwatch">Monotonic time for the clock's frame budget; the system stopwatch by default.</param>
    public CampaignSession(IActorCommandTarget commands, ICampaignQuery queries, Func<TimeSpan>? stopwatch = null)
    {
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        Queries = queries ?? throw new ArgumentNullException(nameof(queries));
        Clock = new SessionClock(new HostTarget(this), stopwatch ?? CreateStopwatch());
        // Commands a layer under the session originates (extensions) come back through it to be broadcast.
        if (commands is IHostRoutedCommands routed) routed.HostRoute = new HostTarget(this);
    }

    /// <summary>
    /// Composes a single-player session over a campaign (or any command target and queries) and attaches its player: the app's composition and the
    /// tests' (ADR 0053), so no client builds a session of its own. A target that does not take the actor gets the command without it.
    /// </summary>
    public static SessionHandle HostLocal(ICampaignCommandTarget commands, ICampaignQuery queries, Func<TimeSpan>? stopwatch = null, PlayerId? player = null)
    {
        ArgumentNullException.ThrowIfNull(commands);
        var session = new CampaignSession(commands as IActorCommandTarget ?? new IgnoreActor(commands), queries, stopwatch);
        if (queries is ICampaignQueryProvider provider) session.UseQueries(provider);
        return session.Attach(player ?? PlayerId.Local);
    }

    private sealed class IgnoreActor(ICampaignCommandTarget target) : IActorCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) => target.Execute(command);

        public CampaignCommandResult Execute(PlayerId actor, ICampaignCommand command) => target.Execute(command);
    }

    /// <summary>The players' commands and the host's own changes so far (<see cref="ISessionPort.Revision"/>).</summary>
    public long Revision => Interlocked.Read(ref _revision);

    /// <summary>The host changed what a query shows without a command (the campaign's name at a save): the revision moves, so every client refreshes (ADR 0037, rule 3).</summary>
    public void NoteHostChange() => Interlocked.Increment(ref _revision);

    /// <summary>The host clock: speed, pause policy and the time advances it sends.</summary>
    public SessionClock Clock { get; }

    /// <summary>
    /// Runs a command the host itself originates (the clock, extensions) as <see cref="PlayerId.Host"/> and broadcasts
    /// its events. Unit commands are refused: the host controls no unit.
    /// </summary>
    public CampaignCommandResult ExecuteAsHost(ICampaignCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        // Tested before the lock: a host-routed command the worker's own command originates must never wait on the frame thread.
        if (_busy) return Refuse(SessionReasons.Running());
        lock (_gate)
        {
            if (_dispatching)
                throw new InvalidOperationException("Commands cannot be submitted from a session event callback.");
            if (_busy) return Refuse(SessionReasons.Running());
            if (command is IClockCommand) return Refuse(SessionReasons.ClockFromHost());
            if (command is IUnitCommand unit) return Refuse(SessionReasons.NotControlled(PlayerId.Host, unit.UnitId));
            var result = _commands.Execute(PlayerId.Host, command);
            Broadcast(new SessionEvents(PlayerId.Host, command, result.Events));
            return result;
        }
    }

    private static Func<TimeSpan> CreateStopwatch()
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        return () => stopwatch.Elapsed;
    }

    private sealed class HostTarget(CampaignSession session) : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) => session.ExecuteAsHost(command);
    }

    internal ICampaignQuery Queries { get; }

    /// <summary>The battle's unit ownership. Without it every unit command is refused.</summary>
    public IUnitControllers? Controllers
    {
        get { lock (_gate) { ThrowIfBusy(); return _controllers; } }
        set { lock (_gate) { ThrowIfBusy(); _controllers = value; } }
    }

    /// <summary>
    /// Wires the session to the campaign's battle and typed queries: unit ownership comes from the battle's controller table
    /// (<paramref name="slotPlayer"/> maps a slot to its player; slot n is player n by default), each player's battle queries get the
    /// viewer from the slots it controls, and clients read the typed queries through their handle.
    /// </summary>
    public void UseCampaign(ICampaignQueryProvider campaign, Func<int, PlayerId>? slotPlayer = null)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        lock (_gate)
        {
            ThrowIfBusy();
            _provider = campaign;
            _progress = campaign.GetQuery<IBattleAiProgressQuery>();
            _battle = campaign.GetQuery<IBattleHostQueries>();
            _ownership = _battle is null ? null : new BattleUnitControllers(_battle, slotPlayer);
            _playerQueries.Clear();
            // A provider with no battle capability leaves the ownership a caller set on its own.
            if (_ownership is not null) _controllers = _ownership;
        }
    }

    /// <summary>
    /// Wires the typed queries only (the host clock and dogfight timer read the world and the interceptions from them): no battle, no unit
    /// ownership. For a bare campaign a client runs its own session over.
    /// </summary>
    public void UseQueries(ICampaignQueryProvider campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        lock (_gate)
        {
            ThrowIfBusy();
            _provider = campaign;
        }
    }

    internal TQuery? GetQuery<TQuery>() where TQuery : class
    {
        lock (_gate)
        {
            ThrowIfBusy();
            return _provider?.GetQuery<TQuery>();
        }
    }

    /// <summary>The battle queries of a player, or null when <see cref="UseCampaign"/> found no battle capability.</summary>
    internal IBattlePlayerQueries? BattleQueriesOf(PlayerId player)
    {
        lock (_gate)
        {
            if (_battle is not { } battle || _ownership is not { } ownership) return null;
            if (!_playerQueries.TryGetValue(player, out var queries))
                _playerQueries[player] = queries = new BattlePlayerQueries(battle, () => ownership.ViewerOf(player),
                    () => _busy, () => _snapshot.GetValueOrDefault(player), () => _progress, ownership.HasViewer(player));
            return queries;
        }
    }

    /// <summary>Clients detached because their callback threw, in order, for the host to report.</summary>
    public IReadOnlyList<string> Faults
    {
        get { lock (_gate) return _faults.ToArray(); }
    }

    /// <summary>The players currently attached, in attach order.</summary>
    public IReadOnlyList<PlayerId> Players
    {
        get { lock (_gate) return _attachments.Select(static a => a.Player).ToArray(); }
    }

    /// <summary>
    /// Attaches a player. The handle is that player's command target and query view; disposing it detaches the player.
    /// A player attaches once at a time.
    /// </summary>
    public SessionHandle Attach(PlayerId player, ISessionClient? client = null)
    {
        lock (_gate)
        {
            if (_attachments.Exists(a => a.Player == player))
                throw new InvalidOperationException($"{player} is already attached.");
            var attachment = new Attachment(player, client);
            _attachments.Add(attachment);
            return new SessionHandle(this, attachment);
        }
    }

    /// <summary>
    /// Sends a command as <paramref name="sender"/>; a background command runs on the scheduler with the session busy until the run is completed (ADR 0043), any
    /// other command runs now. Refusals and a command that ran now come back as a run that is already complete.
    /// </summary>
    internal SessionRun Submit(Attachment sender, ICampaignCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        ThrowIfOffFrameThread("Submitting a command");
        if (_busy) return SessionRun.Answered(Refuse(SessionReasons.Running()), command);
        lock (_gate)
        {
            if (command is not IBackgroundCommand) return SessionRun.Answered(Execute(sender, command), command);
            if (_dispatching)
                throw new InvalidOperationException("Commands cannot be submitted from a session event callback.");
            var actor = sender.Player;
            if (!_attachments.Contains(sender)) return SessionRun.Answered(Refuse(SessionReasons.NotAttached(actor)), command);
            if (command is IUnitCommand unit && Authorize(actor, unit) is { } refusal) return SessionRun.Answered(Refuse(refusal), command);
            var run = new SessionRun(this, sender, command);
            var snapshot = new Dictionary<PlayerId, BattleViewer?>();
            if (_ownership is { } ownership)
                foreach (var attachment in _attachments) snapshot[attachment.Player] = ownership.ViewerOf(attachment.Player);
            _snapshot = snapshot;
            _run = run;
            _busy = true;
            try
            {
                _scheduler.Start(() => RunWorker(run, actor));
            }
            catch
            {
                _busy = false;
                _run = null;
                throw;
            }
            return run;
        }
    }

    // Runs on the scheduler's thread and touches no session state but the run: the campaign's own gates cover everything else.
    private void RunWorker(SessionRun run, PlayerId actor)
    {
        try { run.Raw = _commands.Execute(actor, run.Command); }
        catch (Exception exception) { run.Error = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception); }
        finally { run.Finish(); }
    }

    /// <summary>
    /// Completes a finished run on the frame thread: the per-viewer filter, the broadcast, the sender's filtered result; the session is idle after. An exception
    /// that escaped stays on the run for its sender, and is recorded as a fault when the sender has detached.
    /// </summary>
    internal void CompleteRun(SessionRun run)
    {
        lock (_gate)
        {
            if (run.State != SessionRun.Finished) return;
            try
            {
                if (run.Error is null)
                {
                    // The viewers are read again now: the worker is done.
                    _busy = false;
                    try
                    {
                        var result = run.Raw!;
                        var actor = run.Sender!.Player;
                        Broadcast(new SessionEvents(actor, run.Command, result.Events));
                        var shown = ViewFor(actor, result.Events);
                        run.Shown = ReferenceEquals(shown, result.Events) ? result : new CampaignCommandResult(shown);
                    }
                    catch (Exception exception)
                    {
                        // A failure of the completion itself is the run's escaped exception: the sender takes it once, and the run never ends with no result.
                        run.Error = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception);
                    }
                }
                if (run.Error is { } error && run.Sender is { } sender && !_attachments.Contains(sender))
                    _faults.Add($"{sender.Player} detached: {error.SourceException.GetType().Name}: {error.SourceException.Message}");
            }
            finally
            {
                _busy = false;
                _run = null;
                _snapshot = [];
                run.Complete();
            }
        }
    }

    /// <summary>
    /// Blocks until the run in flight is done, completes it and returns the exception that escaped it, if any (the run's sender never takes it then). For an exit
    /// that must save after the worker, or dispose what the worker's lock guards.
    /// </summary>
    public Exception? WaitForRun()
    {
        SessionRun? run;
        lock (_gate) run = _run;
        if (run is null) return null;
        run.Done.Wait();
        CompleteRun(run);
        return run.Error?.SourceException;
    }

    internal CampaignCommandResult Execute(Attachment sender, ICampaignCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (_busy) return Refuse(SessionReasons.Running());
        lock (_gate)
        {
            if (_dispatching)
                throw new InvalidOperationException("Commands cannot be submitted from a session event callback.");
            if (_busy) return Refuse(SessionReasons.Running());
            var actor = sender.Player;
            if (!_attachments.Contains(sender)) return Refuse(SessionReasons.NotAttached(actor));
            if (command is IClockCommand clock) return ExecuteClock(sender, clock);
            if (command is IUnitCommand unit && Authorize(actor, unit) is { } refusal) return Refuse(refusal);
            var result = _commands.Execute(actor, command);
            Broadcast(new SessionEvents(actor, command, result.Events));
            // The sender's own answer is filtered for its viewer too: a reaction shot by a unit it has not spotted keeps its trajectory only.
            var shown = ViewFor(actor, result.Events);
            return ReferenceEquals(shown, result.Events) ? result : new CampaignCommandResult(shown);
        }
    }

    private CampaignCommandResult ExecuteClock(Attachment sender, IClockCommand command)
    {
        var actor = sender.Player;
        switch (command)
        {
            case SelectClockSpeed select:
                if (!Enum.IsDefined(select.Speed)) return Refuse(SessionReasons.SpeedInvalid(select.Speed));
                Clock.Select(select.Speed);
                return ClockChangedBy(actor, command);
            case ResetClockSpeed:
                Clock.Reset();
                return ClockChangedBy(actor, command);
            case InterruptClock:
                // A popup opened: neither timer of the geoscape thinks again until it is gone.
                Clock.Interrupt();
                _dogfightElapsed = TimeSpan.Zero;
                return new([]);
            case ReportClockCover cover:
                Clock.SetCovered(actor, cover.Covered);
                return new([]);
            case AdvanceClock advance:
                return Clock.Advance(advance.Ticks);
            default:
                return Refuse(SessionReasons.ClockRequestUnknown(command));
        }
    }

    private CampaignCommandResult ClockChangedBy(PlayerId actor, IClockCommand command)
    {
        CampaignCommandResult result = new([new ClockChanged(Clock.Speed, Clock.Running)]);
        Broadcast(new SessionEvents(actor, command, result.Events));
        return result;
    }

    /// <summary>Options::dogfightSpeed default.</summary>
    public static readonly TimeSpan DogfightClock = TimeSpan.FromMilliseconds(30);

    /// <summary>
    /// True once the host loop announces itself: it then calls <see cref="Pump"/> once per frame, and a client no longer pumps for
    /// itself (<see cref="SessionHandle.PumpWithoutHostLoop"/>).
    /// </summary>
    public bool HostLoopRunning
    {
        get { lock (_gate) return _hostLoop; }
        set { lock (_gate) _hostLoop = value; }
    }

    /// <summary>
    /// Whether the host lets time run: no player covers the geoscape, the world has been entered (the starting base is placed) and every
    /// interception window is minimized. (GeoscapeState::think waits on the same things.)
    /// </summary>
    public bool TimeCanRun
    {
        get { lock (_gate) return !_busy && !Clock.Covered && WorldReady() && !WindowsOpen(); }
    }

    /// <summary>
    /// One host frame (ADR 0037 rule 5): GeoscapeState::think's dogfight timer, then the geoscape clock. The host decides whether time
    /// runs; clients only report their cover. Every step is broadcast as a host command, and a client that asked for notices finds what
    /// the step left in <see cref="SessionHandle.TakeHostNotices"/>. A failure the transaction gate did not catch halts the clock
    /// (or the dogfight) and is posted as a notice instead of ending the session.
    /// </summary>
    public void Pump(TimeSpan elapsed)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);
        ThrowIfOffFrameThread("Pumping the session");
        lock (_gate)
        {
            if (_dispatching)
                throw new InvalidOperationException("The clock cannot be pumped from a session event callback.");
            // A run the worker has finished is completed here, before the frame's clients tick, and that is this frame's pump; while it works nothing reads the campaign.
            if (_busy)
            {
                CompleteRun(_run!);
                return;
            }
            // A dogfight step the clients will answer with a popup leaves no time for the clock this frame.
            if (!PumpDogfights(elapsed)) PumpClock(elapsed);
        }
    }

    /// <summary>
    /// The world has been entered: the starting base was placed at some point. A lost base does not take it back, so the clock still runs
    /// to the tick that finds no base (the campaign's end).
    /// </summary>
    private bool WorldReady() =>
        _worldEntered = _worldEntered || Queries.QueryOverview() is { Bases: { Count: > 0 } bases } && bases[0].IsPlaced;

    // A session nobody wired still reads the interceptions from its own queries when they can provide them.
    private ICampaignInterceptionQuery? InterceptionQuery() =>
        (_provider ?? Queries as ICampaignQueryProvider)?.GetQuery<ICampaignInterceptionQuery>();

    private bool WindowsOpen() => InterceptionQuery()?.QueryInterceptions().Any(static window => !window.Minimized) ?? false;

    /// <summary>One step of the dogfight timer; true when a refusal or a failure stopped it, which the clients show as a popup.</summary>
    private bool PumpDogfights(TimeSpan elapsed)
    {
        var query = InterceptionQuery();
        if (query is null || query.QueryInterceptions().Count == 0 || Clock.Covered)
        {
            _dogfightElapsed = TimeSpan.Zero;
            return false;
        }
        // A slow host does not bank more than one extra step.
        _dogfightElapsed = TimeSpan.FromTicks(Math.Min((_dogfightElapsed + elapsed).Ticks, DogfightClock.Ticks * 2));
        while (_dogfightElapsed >= DogfightClock && query.QueryInterceptions().Count != 0)
        {
            _dogfightElapsed -= DogfightClock;
            var command = new AdvanceInterceptions();
            CampaignCommandResult result;
            try
            {
                result = ExecuteAsHost(command);
            }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException or KeyNotFoundException or InvalidDataException or OverflowException)
            {
                _dogfightElapsed = TimeSpan.Zero;
                Post(new HostNotice(command, [], error.Message));
                return true;
            }
            Post(new HostNotice(command, result.Events, null));
            // A refused step waits for the players behind its popup, as a popup stops the timer. An ended interception raises no popup
            // and leaves the timer running for the windows that remain (Timer::think breaks only when the state is no longer on top).
            if (result.Events.OfType<CampaignActionBlocked>().Any())
            {
                _dogfightElapsed = TimeSpan.Zero;
                return true;
            }
        }
        return false;
    }

    private void PumpClock(TimeSpan elapsed)
    {
        if (!WorldReady() || WindowsOpen()) return;
        SessionClockStep step;
        try
        {
            step = Clock.Tick(elapsed);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or KeyNotFoundException or InvalidDataException or OverflowException)
        {
            // A failure after the transaction gate may leave the tick partly applied.
            var fault = "Time stopped after an internal error; load a save to continue. " + error.Message;
            Clock.Halt(fault);
            Post(new HostNotice(new AdvanceCampaignTime(0) { SelectedSpeed = Clock.Speed }, [], fault));
            return;
        }
        // GeoscapeState::timeAdvance redraws once its step ends or a popup interrupts it.
        if (step.Events.Count != 0 || step.Ticks > 0 && Clock.Owed == 0)
            Post(new HostNotice(new AdvanceCampaignTime(step.Ticks) { SelectedSpeed = Clock.Speed }, step.Events, null));
    }

    private void Post(HostNotice notice)
    {
        foreach (var attachment in _attachments)
        {
            if (attachment.Inbox is not { } inbox) continue;
            var shown = ViewFor(attachment.Player, notice.Events);
            inbox.Add(ReferenceEquals(shown, notice.Events) ? notice : notice with { Events = shown });
        }
    }

    internal IReadOnlyList<HostNotice> TakeNotices(Attachment attachment)
    {
        lock (_gate)
        {
            // The first call is the client's request for notices; none were kept for it before.
            if (attachment.Inbox is not { } inbox)
            {
                attachment.Inbox = [];
                return [];
            }
            var taken = inbox.ToArray();
            inbox.Clear();
            return taken;
        }
    }

    internal IReadOnlyList<SessionEvents> TakeEvents(Attachment attachment)
    {
        lock (_gate)
        {
            // As the notices: the first call asks for the stream, so a port nobody reads keeps nothing.
            if (attachment.Events is not { } events)
            {
                attachment.Events = [];
                return [];
            }
            var taken = events.ToArray();
            events.Clear();
            return taken;
        }
    }

    /// <summary>The clock as a value (ADR 0053); the campaign's time is read only while no command runs.</summary>
    internal SessionClockView ClockView()
    {
        var busy = _busy;
        var time = busy ? (CampaignTime?)null : Queries.QueryOverview().Time;
        return new(time, Clock.Speed, Clock.Running, Clock.HaltReason, TimeCanRun, busy);
    }

    internal bool IsAttached(Attachment attachment)
    {
        lock (_gate) return _attachments.Contains(attachment);
    }

    internal void Detach(Attachment attachment)
    {
        lock (_gate)
        {
            // A second dispose of a handle must not close what the player's next attachment has opened.
            if (!_attachments.Remove(attachment)) return;
            // A player that left no longer covers anything; its cover must not pause the others for good.
            Clock.SetCovered(attachment.Player, false);
            _left.Add(attachment.Player);
            CloseInventoriesOfLeft();
        }
    }

    /// <summary>The players that left while their open inventory could not be closed yet (from an event's callback, or while a command runs).</summary>
    private readonly List<PlayerId> _left = [];

    private void CloseInventoriesOfLeft()
    {
        if (_dispatching || _busy || _left.Count == 0) return;
        PlayerId[] left = [.. _left];
        _left.Clear();
        CloseInventories(left);
    }

    /// <summary>
    /// Closes every inventory that a player has open in the battle, as that player's own command (ADR 0056), and tells the players what came of it: the host does it before a save.
    /// It does nothing while a command runs, whose end of the turn closes them, and from an event's callback.
    /// </summary>
    public void CloseInventories() => CloseInventories(null);

    private void CloseInventories(IReadOnlyCollection<PlayerId>? players)
    {
        lock (_gate)
        {
            if (_busy || _dispatching || _battle is not { } battle || _ownership is not { } ownership) return;
            foreach (var unit in battle.QueryControllers())
            {
                if (!unit.InventoryOpen || ownership.ControllerOf(unit.UnitId) is not { } owner || players?.Contains(owner) == false) continue;
                var command = new CloseInventory(unit.UnitId);
                Broadcast(new SessionEvents(owner, command, _commands.Execute(owner, command).Events));
            }
        }
    }

    private static CampaignCommandResult Refuse(CampaignReason reason) => new([CampaignActionBlocked.From(reason)]);

    private CampaignReason? Authorize(PlayerId actor, IUnitCommand command)
    {
        if (_controllers is null) return SessionReasons.NoUnits();
        return _controllers.ControllerOf(command.UnitId) is { } controller
            ? controller == actor ? null : SessionReasons.NotControlled(actor, command.UnitId)
            : SessionReasons.Unknown(command.UnitId);
    }

    /// <summary>The events a player may see: the battle's filter for the player's viewer (null viewer: no unit), other events as they are.</summary>
    private IReadOnlyList<ICampaignEvent> ViewFor(PlayerId player, IReadOnlyList<ICampaignEvent> events) =>
        _battle is { } battle && _ownership is { } ownership ? battle.FilterEvents(events, () => ownership.ViewerOf(player)) : events;

    private void Broadcast(SessionEvents batch)
    {
        Dispatch(batch);
        CloseInventoriesOfLeft();
    }

    private void Dispatch(SessionEvents batch)
    {
        // A refusal changed nothing, so it is the sender's answer only (ADR 0037 rule 3).
        if (batch.Events.All(static e => e is CampaignActionBlocked)) return;
        // The revision counts the players' commands: the host's own (clock chunks, dogfight steps, extension commands) reach clients as notices once a step
        // ends, so a step split across frames is not drawn half done (GeoscapeState::timeAdvance draws once per step). It moves whatever the player's view
        // keeps of the batch; per-viewer revisions wait for multiplayer (ADR 0037).
        if (batch.Actor != PlayerId.Host) Interlocked.Increment(ref _revision);
        _dispatching = true;
        try
        {
            foreach (var attachment in _attachments.ToArray())
            {
                if (attachment.Client is null && attachment.Events is null) continue;
                // Each client hears the events its viewer may see; one with nothing left to hear is not called. The sender's command goes to
                // the sender (and to everyone for a host command), not to the other players.
                var shown = ViewFor(attachment.Player, batch.Events);
                // A command that is refused after it closed the sender's inventory has both to tell; the refusal is still the sender's alone.
                if (batch.Actor != PlayerId.Host && batch.Actor != attachment.Player && shown.Any(static e => e is CampaignActionBlocked))
                    shown = [.. shown.Where(static e => e is not CampaignActionBlocked)];
                if (shown.Count == 0) continue;
                var own = batch.Actor == attachment.Player || batch.Actor == PlayerId.Host;
                var heard = ReferenceEquals(shown, batch.Events) && (own || batch.Command is null) ? batch : new SessionEvents(batch.Actor, own ? batch.Command : null, shown);
                attachment.Events?.Add(heard);
                if (attachment.Client is not { } client) continue;
                try { client.OnEvents(heard); }
                catch (Exception exception)
                {
                    // A broken observer must not undo a committed command or starve the other clients.
                    _attachments.Remove(attachment);
                    Clock.SetCovered(attachment.Player, false);
                    _left.Add(attachment.Player);
                    _faults.Add($"{attachment.Player} detached: {exception.GetType().Name}: {exception.Message}");
                }
            }
        }
        finally { _dispatching = false; }
    }

    internal sealed class Attachment(PlayerId player, ISessionClient? client)
    {
        public PlayerId Player { get; } = player;
        public ISessionClient? Client { get; } = client;
        public List<HostNotice>? Inbox { get; set; }
        public List<SessionEvents>? Events { get; set; }
    }
}

/// <summary>
/// One player's view of the session: commands are sent as that player and queries are read for that player. A
/// handle whose player was detached refuses every command.
/// </summary>
public sealed class SessionHandle : ISessionPort, ICampaignQuery, IDisposable
{
    private readonly CampaignSession _session;
    private readonly CampaignSession.Attachment _attachment;

    internal SessionHandle(CampaignSession session, CampaignSession.Attachment attachment)
    {
        _session = session;
        _attachment = attachment;
    }

    public PlayerId Player => _attachment.Player;

    public bool IsAttached => _session.IsAttached(_attachment);

    /// <summary>The session's host clock; clients inform it and never keep their own.</summary>
    public SessionClock Clock => _session.Clock;

    public CampaignCommandResult Execute(ICampaignCommand command) => _session.Execute(_attachment, command);

    /// <summary>
    /// Sends a command that may run on a worker (<see cref="IBackgroundCommand"/>, ADR 0043): the run stays open, and the session busy, until the frame thread takes
    /// its result (<see cref="SessionRun.TryTake"/>) or pumps the session. Any other command runs at once and comes back as a completed run.
    /// </summary>
    public SessionRun Submit(ICampaignCommand command) => _session.Submit(_attachment, command);

    IPendingCommand ISessionPort.Submit(ICampaignCommand command) => Submit(command);

    /// <inheritdoc/>
    public SessionClockView ClockView => _session.ClockView();

    /// <inheritdoc/>
    public IReadOnlyList<SessionEvents> TakeEvents() => _session.TakeEvents(_attachment);

    /// <summary>True while a background command runs: nothing may read the campaign through this handle, and clients keep their last view.</summary>
    public bool Busy => _session.Busy;

    /// <summary>
    /// The host's steps since the last call, in order: the first call asks for them and returns none. A client reads them once per tick
    /// and refreshes from its queries.
    /// </summary>
    public IReadOnlyList<HostNotice> TakeHostNotices() => _session.TakeNotices(_attachment);

    /// <inheritdoc/>
    public long Revision => _session.Revision;

    /// <summary>True when the host loop pumps the session; a client then never pumps.</summary>
    public bool HostLoopRunning => _session.HostLoopRunning;

    /// <summary>Whether the host lets time run now (<see cref="CampaignSession.TimeCanRun"/>).</summary>
    public bool TimeCanRun => _session.TimeCanRun;

    /// <summary>
    /// For a session no host loop pumps (a test, a client over a bare campaign): the client's tick is the frame, so each caller pumps
    /// once (two clients ticking without a host loop pump twice). With a host loop running it does nothing, so no client ticks the
    /// clock on top of the host.
    /// </summary>
    public void PumpWithoutHostLoop(TimeSpan elapsed)
    {
        if (!_session.HostLoopRunning && IsAttached) _session.Pump(elapsed);
    }

    /// <summary>
    /// This player's battle queries, with the viewer fixed from the controller slots the player holds; null when the session
    /// was not wired to a campaign (<see cref="CampaignSession.UseCampaign"/>).
    /// </summary>
    public IBattlePlayerQueries? Battle => _session.BattleQueriesOf(Player);

    /// <summary>
    /// A typed host query registered for clients (<see cref="SessionClientQueries.Types"/>, ADR 0053), or null when the session has none or the
    /// type is not registered: the campaign, command targets and the battle's host queries (<see cref="Battle"/> is the player's own) are never
    /// handed out. A busy session refuses the call whatever the type.
    /// </summary>
    /// <remarks>
    /// The campaign's queries take its transaction lock, which the worker holds for a whole AI turn (ADR 0043): an interface
    /// query is handed out behind a proxy that refuses every call while the session is busy, as <see cref="QueryOverview"/>
    /// does, so a client that reads it then fails at once instead of stalling its frame (audit UI7).
    /// </remarks>
    public TQuery? GetQuery<TQuery>() where TQuery : class =>
        _session.GetQuery<TQuery>() is { } query && SessionClientQueries.Allows(typeof(TQuery))
            ? SessionQueryProxy<TQuery>.Create(_session, query)
            : null;

    public CampaignOverview QueryOverview()
    {
        _session.ThrowIfBusyUnlocked();
        return _session.Queries.QueryOverview();
    }

    public CampaignStores QueryStores(int baseId)
    {
        _session.ThrowIfBusyUnlocked();
        return _session.Queries.QueryStores(baseId);
    }

    public void Dispose() => _session.Detach(_attachment);
}

/// <summary>
/// The query interfaces a client may read through <see cref="SessionHandle.GetQuery{TQuery}"/> (ADR 0053): an allow-list, so a query added to the
/// campaign stays the host's until it is registered here. None of them commands or chooses a battle viewer; the player's battle queries come
/// from <see cref="SessionHandle.Battle"/>.
/// </summary>
public static class SessionClientQueries
{
    public static IReadOnlyList<Type> Types { get; } =
    [
        typeof(ICampaignQuery),
        typeof(ICampaignReadinessQuery),
        typeof(ICampaignResearchProductionQuery),
        typeof(ICampaignFundingQuery),
        typeof(ICampaignMonthlyReportQuery),
        typeof(ICampaignEventWindowQuery),
        typeof(IContainmentQuery),
        typeof(Campaigns.World.ICampaignWorldQuery),
        typeof(Campaigns.World.ICampaignLandingQuery),
        typeof(Campaigns.World.ICampaignMissionInfoQuery),
        typeof(Campaigns.World.ICampaignBaseDefenseQuery),
        typeof(Campaigns.World.ICampaignInterceptionQuery),
    ];

    /// <summary>True when <paramref name="query"/> is one of <see cref="Types"/> exactly (a derived or implementing type is not).</summary>
    public static bool Allows(Type query) => Types.Contains(query);
}
