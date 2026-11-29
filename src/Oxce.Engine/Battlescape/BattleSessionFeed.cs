using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The battle client's <see cref="ISessionClient"/>: it keeps the events the session delivers that no command of this client caused (another player's command, with the viewer's filter
/// applied), so the battlescape can replay them as it replays its own. The events of this client's own commands come back in their results and are not kept twice.
/// </summary>
public sealed class BattleSessionFeed : ISessionClient
{
    private readonly object _gate = new();
    private readonly List<ICampaignEvent> _heard = [];

    public void OnEvents(SessionEvents batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        // The session hands a command to the sender and to everyone for a host command, and only the events to the other players.
        if (batch.Command is not null) return;
        lock (_gate) _heard.AddRange(batch.Events);
    }

    /// <summary>The events heard since the last call, in order.</summary>
    public IReadOnlyList<ICampaignEvent> Take()
    {
        lock (_gate)
        {
            var taken = _heard.ToArray();
            _heard.Clear();
            return taken;
        }
    }
}
