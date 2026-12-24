using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The player's event stream for the battle client (<see cref="ISessionPort.TakeEvents"/>, ADR 0053), read at each <see cref="Take"/> as a remote client will: it keeps the events
/// that no command of this client caused (another player's command, or a battle command of the host or an extension, with the viewer's filter applied), so the battlescape can
/// replay them as it replays its own. The events of this client's own commands come back in their results and are not kept twice.
/// </summary>
/// <remarks>The port keeps the stream until it is taken, so the geoscape takes and drops it while there is no battle.</remarks>
public sealed class BattleSessionFeed
{
    private readonly object _gate = new();
    private readonly List<SessionEvents> _heard = [];
    private readonly ISessionPort _port;

    /// <summary>A feed that reads <paramref name="port"/>'s event stream, asked for here so that every event from now on is kept.</summary>
    public BattleSessionFeed(ISessionPort port)
    {
        ArgumentNullException.ThrowIfNull(port);
        _port = port;
        port.TakeEvents();
    }

    /// <summary>Hears one batch of the stream.</summary>
    public void OnEvents(SessionEvents batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        // The host's own steps that are no battle command (the clock, an extension's change of the campaign) have nothing to replay here.
        if (batch.Actor == PlayerId.Host && batch.Command is not IBattleCommand) return;
        lock (_gate) _heard.Add(batch);
    }

    /// <summary>The events of other players' and the host's commands heard since the last call, in order; those of this client's own are dropped.</summary>
    public IReadOnlyList<ICampaignEvent> Take() => [.. TakeAll().Where(batch => !IsOwn(batch)).SelectMany(static batch => batch.Events)];

    /// <summary>Whether a command of this client caused the batch.</summary>
    internal bool IsOwn(SessionEvents batch) => batch.Actor == _port.Player;

    /// <summary>The batches heard since the last call in the order the host ran their commands, this client's own too: what <see cref="BattlePresentationModel"/> is advanced by.</summary>
    internal IReadOnlyList<SessionEvents> TakeAll()
    {
        foreach (var batch in _port.TakeEvents()) OnEvents(batch);
        lock (_gate)
        {
            var taken = _heard.ToArray();
            _heard.Clear();
            return taken;
        }
    }
}
