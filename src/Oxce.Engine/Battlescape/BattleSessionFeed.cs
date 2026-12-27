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
    public IReadOnlyList<SessionEvents> Take() => Take(static _ => false);

    /// <summary>
    /// <see cref="Take()"/>, but when another player finished a battle by one of the batches, the first such batch alone: whatever began before it is over too, a next stage as well, and what came after
    /// it belongs to the battles that followed and stays, for <see cref="BattleUiContext.ShowEndingsHeard"/>.
    /// </summary>
    public IReadOnlyList<SessionEvents> TakeToEnding()
    {
        var taken = Take(Ends);
        return taken.Length > 1 && Ends(taken[^1]) ? [taken[^1]] : taken;
    }

    /// <summary>Whether another player finished a battle by the batch: its debriefing, or the end of the campaign. A next stage alone goes on.</summary>
    private bool Ends(SessionEvents batch) => !IsOwn(batch) && batch.Events.Any(static raised => raised is MissionDebriefed or CampaignEnded);

    private SessionEvents[] Take(Predicate<SessionEvents> last)
    {
        foreach (var batch in _port.TakeEvents()) OnEvents(batch);
        lock (_gate)
        {
            var end = _heard.FindIndex(last);
            var taken = _heard.GetRange(0, end < 0 ? _heard.Count : end + 1).ToArray();
            _heard.RemoveRange(0, taken.Length);
            return taken;
        }
    }
}
