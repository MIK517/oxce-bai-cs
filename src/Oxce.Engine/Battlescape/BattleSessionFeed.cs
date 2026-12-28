using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The player's event stream for the battle client (<see cref="ISessionPort.TakeEvents"/>, ADR 0053), read at each <see cref="Take"/> as a remote client will: what this
/// client's own commands caused and what another player's command, or a battle command of the host or an extension, did, with the viewer's filter applied.
/// </summary>
/// <remarks>The port keeps the stream until it is taken, so the geoscape takes and drops it while there is no battle.</remarks>
public sealed class BattleSessionFeed
{
    private readonly object _gate = new();
    private readonly List<SessionEvents> _heard = [];
    private readonly ISessionPort _port;
    private readonly Predicate<SessionEvents> _ends;

    /// <summary>A feed that reads <paramref name="port"/>'s event stream, asked for here so that every event from now on is kept.</summary>
    public BattleSessionFeed(ISessionPort port)
    {
        ArgumentNullException.ThrowIfNull(port);
        (_port, _ends) = (port, Ends);
        port.TakeEvents();
    }

    /// <summary>
    /// Told what the battle did to this player's <c>autoCombat</c> switch, by each batch that nobody shows: those of <see cref="Take()"/>, and those that an ending leaves out (<see cref="TakeToEnding"/>). Whoever shows
    /// the batches of <see cref="TakeToEnding"/> takes the change when it is shown, and tells of those that it drops (<see cref="TellAutoCombat"/>).
    /// </summary>
    internal Action<bool>? AutoCombatHeard { get; set; }

    /// <summary>Whether the batch is this client's own order to the switch: it knows that, and its player may have pressed again since.</summary>
    internal bool IsOwnSwitch(SessionEvents batch) => IsOwn(batch) && batch.Command is SetAutoCombat;

    /// <summary>Tells <see cref="AutoCombatHeard"/> of a batch that is not shown.</summary>
    internal void TellAutoCombat(SessionEvents batch)
    {
        if (AutoCombatHeard is not { } heard || IsOwnSwitch(batch)) return;
        foreach (var raised in batch.Events)
            if (raised is AutoCombatChanged changed) heard(changed.On);
    }

    /// <summary>Hears one batch of the stream.</summary>
    public void OnEvents(SessionEvents batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        // The host's own steps that are no battle command (the clock, an extension's change of the campaign) have nothing to show here.
        if (batch.Actor == PlayerId.Host && batch.Command is not IBattleCommand) return;
        lock (_gate) _heard.Add(batch);
    }

    /// <summary>Whether a command of this client caused the batch.</summary>
    public bool IsOwn(SessionEvents batch) => batch.Actor == _port.Player;

    /// <summary>The batches heard since the last call in the order the host ran their commands, this client's own too, for who shows none of them.</summary>
    public IReadOnlyList<SessionEvents> Take()
    {
        var taken = Take(static _ => false);
        foreach (var batch in taken) TellAutoCombat(batch);
        return taken;
    }

    /// <summary>
    /// <see cref="Take()"/>, but when another player finished a battle by one of the batches, the first such batch alone: whatever began before it is over too, a next stage as well, and what came after
    /// it belongs to the battles that followed and stays, for <see cref="BattleUiContext.ShowEndingsHeard"/>.
    /// </summary>
    public IReadOnlyList<SessionEvents> TakeToEnding()
    {
        var taken = Take(_ends);
        if (taken.Length <= 1 || !Ends(taken[^1])) return taken;
        foreach (var batch in taken[..^1]) TellAutoCombat(batch);
        return [taken[^1]];
    }

    /// <summary>Tells <see cref="AutoCombatHeard"/> of the batches that nobody has taken yet, which stay to be shown.</summary>
    internal void TellAutoCombatAhead()
    {
        foreach (var batch in _port.TakeEvents()) OnEvents(batch);
        SessionEvents[] waiting;
        lock (_gate) waiting = [.. _heard];
        foreach (var batch in waiting) TellAutoCombat(batch);
    }

    /// <summary>Whether another player finished a battle by the batch: its debriefing, or the end of the campaign. A next stage alone goes on.</summary>
    private bool Ends(SessionEvents batch) => !IsOwn(batch) && batch.Events.Any(static raised => raised is MissionDebriefed or CampaignEnded);

    private SessionEvents[] Take(Predicate<SessionEvents> last)
    {
        foreach (var batch in _port.TakeEvents()) OnEvents(batch);
        lock (_gate)
        {
            // Asked at each step of the application, nearly always with nothing heard.
            if (_heard.Count == 0) return [];
            var end = _heard.FindIndex(last);
            var taken = _heard.GetRange(0, end < 0 ? _heard.Count : end + 1).ToArray();
            _heard.RemoveRange(0, taken.Length);
            return taken;
        }
    }
}
