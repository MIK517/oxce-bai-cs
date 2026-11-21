using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;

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

    /// <param name="stopwatch">Monotonic time for the clock's frame budget; the system stopwatch by default.</param>
    public CampaignSession(IActorCommandTarget commands, ICampaignQuery queries, Func<TimeSpan>? stopwatch = null)
    {
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        Queries = queries ?? throw new ArgumentNullException(nameof(queries));
        Clock = new SessionClock(new HostTarget(this), stopwatch ?? CreateStopwatch());
        // Commands a layer under the session originates (extensions) come back through it to be broadcast.
        if (commands is IHostRoutedCommands routed) routed.HostRoute = new HostTarget(this);
    }

    /// <summary>The host clock: speed, pause policy and the time advances it sends.</summary>
    public SessionClock Clock { get; }

    /// <summary>
    /// Runs a command the host itself originates (the clock, extensions) as <see cref="PlayerId.Host"/> and broadcasts
    /// its events. Unit commands are refused: the host controls no unit.
    /// </summary>
    public CampaignCommandResult ExecuteAsHost(ICampaignCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        lock (_gate)
        {
            if (_dispatching)
                throw new InvalidOperationException("Commands cannot be submitted from a session event callback.");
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
        get { lock (_gate) return _controllers; }
        set { lock (_gate) _controllers = value; }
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
            _provider = campaign;
            _battle = campaign.GetQuery<IBattleHostQueries>();
            _ownership = _battle is null ? null : new BattleUnitControllers(_battle, slotPlayer);
            _playerQueries.Clear();
            // A provider with no battle capability leaves the ownership a caller set on its own.
            if (_ownership is not null) _controllers = _ownership;
        }
    }

    internal TQuery? GetQuery<TQuery>() where TQuery : class
    {
        lock (_gate) return _provider?.GetQuery<TQuery>();
    }

    /// <summary>The battle queries of a player, or null when <see cref="UseCampaign"/> found no battle capability.</summary>
    internal IBattlePlayerQueries? BattleQueriesOf(PlayerId player)
    {
        lock (_gate)
        {
            if (_battle is not { } battle || _ownership is not { } ownership) return null;
            if (!_playerQueries.TryGetValue(player, out var queries))
                _playerQueries[player] = queries = new BattlePlayerQueries(battle, () => ownership.ViewerOf(player));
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

    internal CampaignCommandResult Execute(Attachment sender, ICampaignCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        lock (_gate)
        {
            if (_dispatching)
                throw new InvalidOperationException("Commands cannot be submitted from a session event callback.");
            var actor = sender.Player;
            if (!_attachments.Contains(sender)) return Refuse(SessionReasons.NotAttached(actor));
            if (command is IUnitCommand unit && Authorize(actor, unit) is { } refusal) return Refuse(refusal);
            var result = _commands.Execute(actor, command);
            Broadcast(new SessionEvents(actor, command, result.Events));
            // The sender's own answer is filtered for its viewer too: a reaction shot by a unit it has not spotted keeps its trajectory only.
            var shown = ViewFor(actor, result.Events);
            return ReferenceEquals(shown, result.Events) ? result : new CampaignCommandResult(shown);
        }
    }

    internal bool IsAttached(Attachment attachment)
    {
        lock (_gate) return _attachments.Contains(attachment);
    }

    internal void Detach(Attachment attachment)
    {
        lock (_gate)
        {
            _attachments.Remove(attachment);
            // A player that left no longer covers anything; its cover must not pause the others for good.
            Clock.SetCovered(attachment.Player, false);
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
        // A refusal changed nothing, so it is the sender's answer only (ADR 0037 rule 3).
        if (batch.Events.All(static e => e is CampaignActionBlocked)) return;
        _dispatching = true;
        try
        {
            foreach (var attachment in _attachments.ToArray())
            {
                if (attachment.Client is not { } client) continue;
                // Each client hears the events its viewer may see; one with nothing left to hear is not called. The sender's command goes to
                // the sender (and to everyone for a host command), not to the other players.
                var shown = ViewFor(attachment.Player, batch.Events);
                if (shown.Count == 0) continue;
                var own = batch.Actor == attachment.Player || batch.Actor == PlayerId.Host;
                var heard = ReferenceEquals(shown, batch.Events) && (own || batch.Command is null) ? batch : new SessionEvents(batch.Actor, own ? batch.Command : null, shown);
                try { client.OnEvents(heard); }
                catch (Exception exception)
                {
                    // A broken observer must not undo a committed command or starve the other clients.
                    _attachments.Remove(attachment);
                    Clock.SetCovered(attachment.Player, false);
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
    }
}

/// <summary>
/// One player's view of the session: commands are sent as that player and queries are read for that player. A
/// handle whose player was detached refuses every command.
/// </summary>
public sealed class SessionHandle : ICampaignCommandTarget, ICampaignQuery, ICampaignQueryProvider, IDisposable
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
    /// This player's battle queries, with the viewer fixed from the controller slots the player holds; null when the session
    /// was not wired to a campaign (<see cref="CampaignSession.UseCampaign"/>).
    /// </summary>
    public IBattlePlayerQueries? Battle => _session.BattleQueriesOf(Player);

    /// <summary>
    /// A typed host query (the strategic ones), or null when the session has none. Nothing that commands or chooses a viewer is
    /// handed out: the campaign, command targets and the battle's host queries (<see cref="Battle"/> is the player's own) are null.
    /// </summary>
    public TQuery? GetQuery<TQuery>() where TQuery : class =>
        _session.GetQuery<TQuery>() is { } query and not (CampaignState or ICampaignCommandTarget or IActorCommandTarget
            or IBattleControllerQuery or IBattleEventAudience or IBattleQuery or IBattleViewQuery or IBattleInventoryQuery or IBattleBriefingQuery)
            ? query
            : null;

    public CampaignOverview QueryOverview() => _session.Queries.QueryOverview();

    public CampaignStores QueryStores(int baseId) => _session.Queries.QueryStores(baseId);

    public void Dispose() => _session.Detach(_attachment);
}
