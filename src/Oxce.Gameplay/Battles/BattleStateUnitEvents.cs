using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The units' values as events (ADR 0055, "The event list", Phase 8 branch 3 S4b): what each watched side is shown of a unit beside its place (<see cref="BattleUnitsChanged"/>). They are joined like
/// the items': the setters of the shown values note their unit (<see cref="BattleChangeCounter.NoteUnit"/>), and the noted units, with those whose hands changed, are compared with what each side was
/// told last, before the battle's next event and at the command's end. Nothing is told outside a watched command.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>What a unit has in its hands.</summary>
    private readonly record struct HeldPair(BattleHeldItemView? Right, BattleHeldItemView? Left);

    /// <summary>What the watched command has told of the units so far.</summary>
    private sealed class UnitWatch
    {
        /// <summary>The units a side is shown, by ID, each as it was told last. (Its place may be older: the events of what a unit does tell it.)</summary>
        public required Dictionary<BattleFaction, Dictionary<int, BattleUnitView>> Told { get; init; }

        /// <summary>The tiles that a side is shown only for the unit standing on them.</summary>
        public required Dictionary<BattleFaction, HashSet<int>> BareStands { get; init; }

        public required Dictionary<int, HeldPair> Hands { get; set; }
        public required long HandsAt { get; set; }

        /// <summary>The units to look at in this settling.</summary>
        public SortedSet<int> Written { get; } = [];
    }

    private UnitWatch? _unitWatch;

    private void WatchUnits(IReadOnlyCollection<BattleFaction> sides)
    {
        var hands = HeldItems();
        _changes.TakeUnitWrites();
        _unitWatch = new UnitWatch
        {
            Told = sides.ToDictionary(static side => side,
                side => _units.Where(unit => IsShownTo(side, unit)).ToDictionary(static unit => unit.Id, unit => ViewOf(side, unit, hands))),
            BareStands = sides.ToDictionary(static side => side, BareStands),
            Hands = hands,
            HandsAt = _changes.ItemWrites,
        };
    }

    /// <summary>The units with something in a hand: the first item there in the order the unit got them, as <see cref="HandWeapon"/> finds it.</summary>
    private Dictionary<int, HeldPair> HeldItems()
    {
        var first = new Dictionary<(int Unit, bool Right), BattleItem>();
        foreach (var item in _items)
        {
            if (item.OwnerUnitId is not { } owner || item.Slot is not (RightHand or LeftHand)) continue;
            var hand = (owner, item.Slot == RightHand);
            if (!first.TryGetValue(hand, out var other) || item.ArrivalOrder < other.ArrivalOrder) first[hand] = item;
        }
        var hands = new Dictionary<int, HeldPair>();
        foreach (var ((unit, right), item) in first)
        {
            var held = new BattleHeldItemView(item.Id, item.ItemType);
            var pair = hands.GetValueOrDefault(unit);
            hands[unit] = right ? pair with { Right = held } : pair with { Left = held };
        }
        return hands;
    }

    /// <summary>A settling starts: the units written since the last one, and those whose hands changed.</summary>
    private void TakeWrittenUnits()
    {
        if (_unitWatch is not { } watch) return;
        watch.Written.Clear();
        watch.Written.UnionWith(_changes.TakeUnitWrites());
        TakeMovedBodies(watch, watch.HandsAt != _changes.ItemWrites);
        if (watch.HandsAt == _changes.ItemWrites) return;
        var (before, now) = (watch.Hands, HeldItems());
        (watch.Hands, watch.HandsAt) = (now, _changes.ItemWrites);
        foreach (var unit in before.Keys.Union(now.Keys))
            if (before.GetValueOrDefault(unit) != now.GetValueOrDefault(unit)) watch.Written.Add(unit);
    }

    /// <summary>A body is where it lies or who carries it is: the units whose bodies changed place with an item's write or their carrier's step are looked at too.</summary>
    private void TakeMovedBodies(UnitWatch watch, bool itemsWritten)
    {
        if (!itemsWritten && watch.Written.Count == 0) return;
        foreach (var item in _items)
            if (item.CorpseUnitId is { } body && (itemsWritten || item.OwnerUnitId is { } carrier && watch.Written.Contains(carrier))) watch.Written.Add(body);
    }

    /// <summary>A unit whose body may bear a mark (<see cref="MarkOf"/>) is among those written since the last settling.</summary>
    private bool WroteBodies => ShownMarks != RuntimeBodyMarks.None && _unitWatch is { } watch && watch.Written.Any(id => UnitById(id) is { IsOut: true });

    /// <summary>The unit as the side is shown it now, which it is about to be told.</summary>
    private BattleUnitView Told(BattleFaction side, BattleUnit unit)
    {
        var watch = _unitWatch!;
        return watch.Told[side][unit.Id] = ViewOf(side, unit, watch.Hands);
    }

    /// <summary>
    /// Tells a watched side what changed of the units it was shown before; <paramref name="hidden"/>: those it was just told it no longer sees, <paramref name="appeared"/>: it was told new ones. Either
    /// may be the carrier of a body, whose place a side knows by a carrier it sees.
    /// </summary>
    private void TellUnitValues(BattleFaction side, int[] hidden, bool appeared)
    {
        if (_unitWatch is not { } watch) return;
        var told = watch.Told[side];
        foreach (var id in hidden) told.Remove(id);
        List<BattleUnitView>? changed = null;
        IEnumerable<int> looked = watch.Written;
        if (appeared || hidden.Length != 0) looked = new SortedSet<int>(watch.Written.Concat(told.Values.Where(static view => view.IsOut).Select(static view => view.Id)));
        foreach (var id in looked)
        {
            if (!told.TryGetValue(id, out var was) || UnitById(id) is not { } unit) continue;
            var now = ViewOf(side, unit, watch.Hands);
            // Where a unit stands is told by the events of what it does.
            if (now with { Position = was.Position, Whereabouts = now.IsOut ? now.Whereabouts : was.Whereabouts } == was) continue;
            told[id] = now;
            (changed ??= []).Add(now);
        }
        if (changed is not null) Events.Add(new BattleUnitsChanged(side, changed.AsReadOnly()));
    }

    private static int SlotOf(BattleUnit unit) => unit.Controller.Kind == BattleControllerKind.Player ? unit.Controller.PlayerSlot : -1;

    /// <summary>The tiles under the units a side is shown that have nothing else to show it: they are in its view for the unit alone.</summary>
    private HashSet<int> BareStands(BattleFaction side)
    {
        var bare = new HashSet<int>();
        foreach (var unit in _units)
        {
            if (unit.IsOut || unit.Position is not { } position || !IsShownTo(side, unit)) continue;
            foreach (var covered in BattleMap.Footprint(position, unit.ArmorSize))
                if (Contains(covered) && Map.TileIndex(covered) is var tile && Field.IsBare(side, tile)) bare.Add(tile);
        }
        return bare;
    }

    /// <summary>Adds the tiles that entered the side's view with the unit that came to stand on them: the side has nothing of them, so they are told whole.</summary>
    private void TakeBareStands(BattleFaction side, SortedSet<int> tiles)
    {
        if (_unitWatch is not { } watch) return;
        var (before, now) = (watch.BareStands[side], BareStands(side));
        watch.BareStands[side] = now;
        foreach (var tile in now)
            if (!before.Contains(tile)) tiles.Add(tile);
    }
}
