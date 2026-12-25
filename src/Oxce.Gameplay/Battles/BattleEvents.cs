using System.Runtime.CompilerServices;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The battle's ordered event stream. A rule raises its event where the outcome happens, in the order the reference reaches it; a command empties the
/// sink when it starts and returns what it raised. Every state has a sink of its own: what a trial copy raises reaches nobody, and what is raised outside
/// a runtime command (the generator's explosions, the battlescape's opening falls) stays in the sink until the next command empties it, so no
/// command returns it. Where a handler's own event must follow the events of the rules it runs, it raises it through the sink.
/// What the map's component noted and has not told yet (<see cref="BattleField.Settle"/>) is raised first by whatever adds to the sink or reads it, and dropped when it is emptied.
/// </summary>
internal sealed class BattleEventSink(Func<int, bool, byte>? factionsSeeing = null, Func<BattlePosition, BattleTilePart, byte>? factionsKnowing = null,
    Func<BattlePosition, bool, byte>? factionsSeeingTile = null, Action? settle = null, Action? forget = null, Func<bool>? aiPlays = null)
{
    private readonly List<ICampaignEvent> _events = [];
    // A stamp lives as long as its event, by the event's identity: a batch can be filtered after later commands (a recording, a late join, a command answered within another).
    private readonly ConditionalWeakTable<ICampaignEvent, BattleEventStamp> _stamps = [];

    /// <summary>Raises <paramref name="battleEvent"/> after what was raised before it, stamped with who sees the units it names.</summary>
    public void Add(ICampaignEvent battleEvent)
    {
        ArgumentNullException.ThrowIfNull(battleEvent);
        settle?.Invoke();
        _events.Add(battleEvent);
        Stamp(battleEvent);
    }

    /// <summary>Raises <paramref name="battleEvent"/> at <paramref name="index"/> among what was raised (an event that comes before the ones its own action raised), stamped as <see cref="Add"/> does.</summary>
    public void Insert(int index, ICampaignEvent battleEvent)
    {
        ArgumentNullException.ThrowIfNull(battleEvent);
        settle?.Invoke();
        _events.Insert(index, battleEvent);
        Stamp(battleEvent);
    }

    /// <summary>
    /// Stamps an event this sink did not raise (a command's own result event) with who sees its units now, unless it is stamped or
    /// names no unit. A stamp stays with its event for as long as the event is kept and the battle is held, however many commands
    /// follow; what a filter returned in another form (<see cref="ShownTo"/>) is not stamped, so a kept event is filtered from its
    /// original.
    /// </summary>
    public void Stamp(ICampaignEvent battleEvent)
    {
        if (factionsSeeing is null || _stamps.TryGetValue(battleEvent, out _)) return;
        if (BattleEventAudience.PlaceOf(battleEvent) is var (place, part))
        {
            _stamps.Add(battleEvent, new BattleEventStamp(new Dictionary<int, byte>(), new Dictionary<int, byte>(), factionsKnowing?.Invoke(place, part) ?? 0));
            return;
        }
        if (BattleEventAudience.Named(battleEvent) is not { } named) return;
        var masks = new Dictionary<int, byte>();
        var owners = new Dictionary<int, byte>();
        foreach (var id in named.Ids)
        {
            if (id < 0) continue;
            masks[id] = factionsSeeing(id, named.Own);
            owners[id] = factionsSeeing(id, true);
        }
        _stamps.Add(battleEvent, new BattleEventStamp(masks, owners, path: PathMasks(battleEvent), aiPlays: aiPlays?.Invoke() ?? false));
    }

    /// <summary>For a shot, the factions that see the tile of each voxel of its path now, the side on turn all of it (a run of voxels in one tile is asked once); for a pellet, a landed hit, a strike or a psi attack, those that see the tile it is drawn at; null for any other event.</summary>
    private byte[]? PathMasks(ICampaignEvent battleEvent)
    {
        if (factionsSeeingTile is null || BattleEventAudience.PathOf(battleEvent) is not { } voxels) return null;
        var masks = new byte[voxels.Count];
        BattlePosition? tile = null;
        byte mask = 0;
        for (var index = 0; index < voxels.Count; index++)
        {
            var at = BattleGeometry.TileOfVoxel(voxels[index]);
            if (tile != at)
            {
                tile = at;
                mask = factionsSeeingTile(at, battleEvent is UnitFired);
            }
            masks[index] = mask;
        }
        return masks;
    }

    /// <summary>The stamp an event got when it was raised or stamped (who saw the units it names then), or null for none.</summary>
    internal BattleEventStamp? StampOf(ICampaignEvent battleEvent) => _stamps.TryGetValue(battleEvent, out var stamp) ? stamp : null;

    /// <summary>Stamps the events of a command's result.</summary>
    public void Stamp(IEnumerable<ICampaignEvent> battleEvents)
    {
        foreach (var battleEvent in battleEvents) Stamp(battleEvent);
    }

    /// <summary>
    /// The events as the viewer may see them (see <see cref="BattleEventAudience"/>): an event with no rule passes, one with a rule and
    /// no stamp is dropped, and a viewer of no side (null) sees no unit. The same list comes back when nothing changed.
    /// </summary>
    public IReadOnlyList<ICampaignEvent> ShownTo(IReadOnlyList<ICampaignEvent> events, Func<BattleViewer?> readViewer)
    {
        var read = false;
        BattleViewer? viewer = null;
        List<ICampaignEvent>? shown = null;
        for (var index = 0; index < events.Count; index++)
        {
            var original = events[index];
            ICampaignEvent? result = original;
            if (_stamps.TryGetValue(original, out var stamp))
            {
                if (!read)
                {
                    viewer = readViewer();
                    read = true;
                }
                var view = new BattleEventAudience.Viewing(
                    id => viewer is { } side && stamp.Sees(id, side.Faction), id => viewer is { } side && stamp.Owns(id, side.Faction),
                    viewer is { } placeSide && stamp.KnowsPlace(placeSide.Faction), viewer,
                    stamp.HasPath ? voxel => viewer is { } pathSide && stamp.KnowsPath(voxel, pathSide.Faction) : null, stamp.AiPlays);
                result = BattleEventAudience.Show(original, view);
            }
            else if (BattleEventAudience.IsFiltered(original)) result = null;
            if (!ReferenceEquals(result, original) && shown is null) shown = [.. events.Take(index)];
            if (shown is not null && result is not null) shown.Add(result);
        }
        return shown ?? events;
    }

    public int Count => Settled().Count;

    /// <summary>The events raised so far, in order.</summary>
    public IReadOnlyList<ICampaignEvent> All => Settled();

    /// <summary>The raised events of one type, in order.</summary>
    public IReadOnlyList<T> Of<T>() where T : ICampaignEvent => [.. Settled().OfType<T>()];

    private List<ICampaignEvent> Settled()
    {
        settle?.Invoke();
        return _events;
    }

    /// <summary>Forgets what was raised (a command starts with an empty sink); the stamps of events that somebody keeps stay.</summary>
    public void Clear()
    {
        forget?.Invoke();
        _events.Clear();
    }

    /// <summary>Takes the raised events and empties the sink.</summary>
    public IReadOnlyList<ICampaignEvent> Drain()
    {
        var taken = Settled().ToArray();
        _events.Clear();
        return taken;
    }
}
