using System.Runtime.InteropServices;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The items' events (ADR 0055, "The event list", Phase 8 branch 3 S4): what lies on a tile (<see cref="TileItemsChanged"/>) and the items each watched side is shown, with their values
/// (<see cref="BattleItemsChanged"/>). They are joined like the map's: every write of an item moves a counter (<see cref="BattleChangeCounter.ItemWrites"/>), and only when it moved, or when a side comes to
/// know a tile with items, the items are compared with what was told last, before the battle's next event and at the command's end. Nothing is told outside a watched command.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>What a side is shown of an item.</summary>
    private readonly record struct ShownItem(string ItemType, int? OwnerUnitId, int Ammo, int Fuse, bool FuseEnabled, int Heal, int PainKiller, int Stimulant,
        int? Slot0, int? Slot1, int? Slot2, int? Slot3)
    {
        public static ShownItem Of(BattleItem item) => new(item.ItemType, item.OwnerUnitId, item.AmmoQuantity, item.FuseTimer, item.FuseEnabled, item.HealQuantity, item.PainKillerQuantity,
            item.StimulantQuantity, item.AmmoSlots[0], item.AmmoSlots[1], item.AmmoSlots[2], item.AmmoSlots[3]);

        public BattleItemView View(int id) => new(id, ItemType, OwnerUnitId, Ammo, Fuse, FuseEnabled, Heal, PainKiller, Stimulant,
            Array.AsReadOnly([Slot0 ?? -1, Slot1 ?? -1, Slot2 ?? -1, Slot3 ?? -1]));
    }

    /// <summary>What the watched command has told of the items so far.</summary>
    private sealed class ItemWatch
    {
        public long Writes { get; set; }

        /// <summary>The items were written since the last settling, so each side's are compared in this one.</summary>
        public bool Written { get; set; }

        public required Dictionary<BattlePosition, List<BattleTileItemView>> Lying { get; set; }
        public required Dictionary<BattleFaction, Dictionary<int, ShownItem>> Shown { get; init; }
    }

    private ItemWatch? _itemWatch;

    private void WatchItems(IReadOnlyCollection<BattleFaction> sides) => _itemWatch = new ItemWatch
    {
        Writes = _changes.ItemWrites,
        Lying = LyingItems(),
        Shown = sides.ToDictionary(static side => side, ShownItems),
    };

    /// <summary>The tile an item lies on, null for one that is carried, loaded or nowhere.</summary>
    private static BattlePosition? LiesAt(BattleItem item) => item.Slot == GroundSlot && item.OwnerUnitId is null ? item.Tile : null;

    /// <summary>The items on each tile that has any, in the tile's order (<see cref="ItemsOnTile"/>).</summary>
    private Dictionary<BattlePosition, List<BattleTileItemView>> LyingItems()
    {
        var lying = new Dictionary<BattlePosition, List<BattleTileItemView>>();
        foreach (var item in _items.Where(static item => LiesAt(item) is not null).OrderBy(static item => item.ArrivalOrder))
        {
            ref var onTile = ref CollectionsMarshal.GetValueRefOrAddDefault(lying, item.Tile!.Value, out _);
            (onTile ??= []).Add(new BattleTileItemView(item.Id, item.ItemType));
        }
        return lying;
    }

    /// <summary>
    /// The items a side is shown, by ID: what lies on a floor it knows (the test of the tile views), what its units carry, their built-in weapons too, and the ammunition loaded in any of these.
    /// What a unit of another side has in hand is not among them: its ID and type are in the unit's view (<see cref="BattleUnitView.RightHand"/>), its ammunition, fuse and charges stay hidden.
    /// </summary>
    private Dictionary<int, ShownItem> ShownItems(BattleFaction side)
    {
        var shown = new Dictionary<int, ShownItem>();
        var own = _units.Where(unit => unit.Faction == side).Select(static unit => unit.Id).ToHashSet();
        var loaded = new HashSet<int>();
        foreach (var item in _items)
        {
            if (!(item.OwnerUnitId is { } owner ? own.Contains(owner) : LiesAt(item) is { } at && Field.Knows(side, Map.TileIndex(at), BattleTilePart.Floor))) continue;
            shown[item.Id] = ShownItem.Of(item);
            foreach (var slot in item.AmmoSlots)
                if (slot is { } ammo && ammo != item.Id) loaded.Add(ammo);
        }
        if (loaded.Count == 0) return shown;
        foreach (var item in _items)
            if (loaded.Contains(item.Id)) shown[item.Id] = ShownItem.Of(item);
        return shown;
    }

    /// <summary>The items the viewer's side is shown, in the battle's order.</summary>
    internal IReadOnlyList<BattleItemView> ItemViews(BattleViewer viewer)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        var shown = ShownItems(viewer.Faction);
        return Array.AsReadOnly(_items.Where(item => shown.ContainsKey(item.Id)).Select(item => shown[item.Id].View(item.Id)).ToArray());
    }

    IReadOnlyCollection<int> IBattleFieldOutput.TellItems()
    {
        TakeWrittenUnits();
        if (_itemWatch is not { } watch) return [];
        watch.Written = watch.Writes != _changes.ItemWrites;
        if (!watch.Written) return [];
        watch.Writes = _changes.ItemWrites;
        var (before, now) = (watch.Lying, LyingItems());
        watch.Lying = now;
        var filled = new List<int>();
        foreach (var at in before.Keys.Union(now.Keys).OrderBy(Map.TileIndex))
        {
            var (had, has) = (before.GetValueOrDefault(at), now.GetValueOrDefault(at));
            if (had is not null && has is not null && had.SequenceEqual(has)) continue;
            Events.Add(new TileItemsChanged(at, has?.AsReadOnly() ?? (IReadOnlyList<BattleTileItemView>)[]));
            if (had is null) filled.Add(Map.TileIndex(at));
        }
        return filled;
    }

    /// <summary>Tells a watched side what changed of the items it is shown; <paramref name="found"/>: it was just told a tile with items, which it may not have known.</summary>
    private void TellItemValues(BattleFaction side, bool found)
    {
        if (_itemWatch is not { } watch || !(watch.Written || found)) return;
        var before = watch.Shown[side];
        var now = watch.Shown[side] = ShownItems(side);
        BattleItemView[] changed = [.. now.Where(entry => !before.TryGetValue(entry.Key, out var was) || was != entry.Value).OrderBy(static entry => entry.Key).Select(static entry => entry.Value.View(entry.Key))];
        int[] hidden = [.. before.Keys.Where(id => !now.ContainsKey(id)).Order()];
        if (changed.Length != 0 || hidden.Length != 0) Events.Add(new BattleItemsChanged(side, changed, hidden));
    }
}
