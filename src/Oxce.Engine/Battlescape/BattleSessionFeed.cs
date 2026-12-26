using Oxce.Gameplay.Campaigns;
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
        // The host's own steps that are no battle command (the clock, an extension's change of the campaign) have nothing to show here.
        if (batch.Actor == PlayerId.Host && batch.Command is not IBattleCommand) return;
        lock (_gate) _heard.Add(batch);
    }

    /// <summary>Whether a command of this client caused the batch.</summary>
    public bool IsOwn(SessionEvents batch) => batch.Actor == _port.Player;

    /// <summary>The batches heard since the last call in the order the host ran their commands, this client's own too: what <see cref="BattlePresentationModel"/> is advanced by.</summary>
    public IReadOnlyList<SessionEvents> Take()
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
