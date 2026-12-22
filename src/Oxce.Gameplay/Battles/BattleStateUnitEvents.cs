using Oxce.Gameplay.Contracts;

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
        if (watch.HandsAt == _changes.ItemWrites) return;
        var (before, now) = (watch.Hands, HeldItems());
        (watch.Hands, watch.HandsAt) = (now, _changes.ItemWrites);
        foreach (var unit in before.Keys.Union(now.Keys))
            if (before.GetValueOrDefault(unit) != now.GetValueOrDefault(unit)) watch.Written.Add(unit);
    }

    /// <summary>The unit as the side is shown it now, which it is about to be told.</summary>
    private BattleUnitView Told(BattleFaction side, BattleUnit unit)
    {
        var watch = _unitWatch!;
        return watch.Told[side][unit.Id] = ViewOf(side, unit, watch.Hands);
    }

    /// <summary>Tells a watched side what changed of the units it was shown before; <paramref name="hidden"/>: those it was just told it no longer sees.</summary>
    private void TellUnitValues(BattleFaction side, IReadOnlyList<int> hidden)
    {
        if (_unitWatch is not { } watch) return;
        var told = watch.Told[side];
        foreach (var id in hidden) told.Remove(id);
        List<BattleUnitView>? changed = null;
        foreach (var id in watch.Written)
            if (told.TryGetValue(id, out var was) && UnitById(id) is { } unit && !IsAsTold(was, side, unit, watch.Hands.GetValueOrDefault(id))) (changed ??= []).Add(Told(side, unit));
        if (changed is not null) Events.Add(new BattleUnitsChanged(side, changed.AsReadOnly()));
    }

    /// <summary>Whether the side was told the unit's values as they are (its place is not one).</summary>
    private static bool IsAsTold(BattleUnitView told, BattleFaction side, BattleUnit unit, HeldPair hands)
    {
        if (told.Faction != unit.Faction || told.IsOut != unit.IsOut || told.ControllerSlot != SlotOf(unit) || told.Fire != unit.Fire ||
            told.RightHand != hands.Right || told.LeftHand != hands.Left || told.Values is null != (unit.Faction != side)) return false;
        return told.Values is not { } values || values.TimeUnits == unit.TimeUnits && values.Energy == unit.Energy && values.Health == unit.Health && values.Stun == unit.StunLevel &&
            values.Morale == unit.Morale && values.Mana == unit.Mana && values.FatalWounds.SequenceEqual(unit.FatalWounds) && values.Armor.SequenceEqual(unit.CurrentArmor);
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
