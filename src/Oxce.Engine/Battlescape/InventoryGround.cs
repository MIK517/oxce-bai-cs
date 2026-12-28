using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The ground of the inventory as the client lays it out (<c>Inventory::arrangeGround</c>, ADR 0056, "The screen holds what the reference's screen holds"): the rules know what lies on a tile and in which
/// order, and no more. The items lie in pages of the ground's cells beside each other, equal ones on one pile; what the quick search does not find has no place.
/// </summary>
/// <param name="slotsX">The columns of a page.</param>
/// <param name="slotsY">The rows.</param>
public sealed class InventoryGround(int slotsX, int slotsY)
{
    // A mod's ground may begin at the edge of the screen: it then has one cell, where the reference divides by 0.
    private readonly int _slotsX = Math.Max(1, slotsX), _slotsY = Math.Max(1, slotsY);

    /// <summary>The items that were on the ground when it was arranged; null for one that is not shown.</summary>
    private readonly Dictionary<int, (int X, int Y)?> _places = [];

    /// <summary>The first column shown (<c>_groundOffset</c>).</summary>
    public int Offset { get; private set; }

    /// <summary>The columns that the items take (<c>_xMax</c>).</summary>
    public int Width { get; private set; }

    public int SlotsX => _slotsX;
    public int SlotsY => _slotsY;

    /// <summary>The page shown and the number of pages, as the section's label tells them. As in the reference, items that fill the last page have an empty one after it.</summary>
    public int Page => 1 + Offset / _slotsX;
    public int Pages => 1 + Width / _slotsX;

    /// <summary>The item's column, counted from the first page's, and row; null for one that is not shown.</summary>
    public (int X, int Y)? PlaceOf(int itemId) => _places.GetValueOrDefault(itemId);

    /// <summary>Whether the ground was arranged with all of these items; one that left it needs a place no more.</summary>
    public bool Knows(IReadOnlyList<BattleInventoryItemView> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        foreach (var id in _places.Keys.Except(items.Select(static item => item.ItemId)).ToArray()) _places.Remove(id);
        return items.All(item => _places.ContainsKey(item.ItemId));
    }

    /// <summary>
    /// Whether an item may be put down with its upper left corner in a cell: it stays within the cell's page (<c>RuleInventory::fitItemInSlot</c>) and lies over no other of the
    /// <paramref name="items"/> on the ground (<c>Inventory::overlapItems</c>).
    /// </summary>
    public bool CanLie(BattleInventoryItemView item, int x, int y, IReadOnlyList<BattleInventoryItemView> items)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(items);
        if (x % _slotsX + item.Width > _slotsX || y + item.Height > _slotsY) return false;
        foreach (var other in items)
            if (other.ItemId != item.ItemId && PlaceOf(other.ItemId) is { } place && x < place.X + other.Width && x + item.Width > place.X && y < place.Y + other.Height && y + item.Height > place.Y) return false;
        return true;
    }

    /// <summary>The player put an item down: it lies there until the ground is arranged again. The columns that the items take do not grow by it, as in the reference.</summary>
    public void Place(int itemId, int x, int y) => _places[itemId] = (x, y);

    /// <summary>The first page is shown (<c>setSelectedUnit</c>'s reset).</summary>
    public void Reset() => Offset = 0;

    /// <summary>Shows the next page (above 0), after the last the first, or the page before (below 0), before the first the last.</summary>
    public void Turn(int step)
    {
        if (step > 0)
        {
            Offset = Width >= Offset + _slotsX ? Offset + _slotsX : 0;
        }
        else if (step < 0)
        {
            Offset -= _slotsX;
            if (Offset < 0)
                while (Width >= Offset + _slotsX) Offset += _slotsX;
        }
    }

    /// <summary>
    /// Lays the items out: type after type by the mod's list order, each pile in the first free place from the left. A place is looked for from half a page before the last column taken, so that equal things
    /// stay together, and not again where an item of the size found none.
    /// </summary>
    /// <param name="items">The items on the ground in the tile's order (<see cref="BattleInventoryView.Ground"/>).</param>
    /// <param name="listOrder">An item type's place in the mod's list. Of two types with the same, the one that lies first comes first.</param>
    /// <param name="isFound">Whether the quick search finds an item.</param>
    public void Arrange(IReadOnlyList<BattleInventoryItemView> items, Func<string, int> listOrder, Func<BattleInventoryItemView, bool> isFound)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(listOrder);
        ArgumentNullException.ThrowIfNull(isFound);
        _places.Clear();
        Width = 0;
        foreach (var item in items) _places[item.ItemId] = null;

        // Without a width an item is invisible.
        var types = items.Where(static item => item.Width > 0).GroupBy(static item => item.ItemType, StringComparer.Ordinal).OrderBy(type => listOrder(type.Key)).ToArray();
        var starts = new int[1 + types.Select(type => SizeOf(type.First()).Height).DefaultIfEmpty().Max(), 1 + types.Select(type => SizeOf(type.First()).Width).DefaultIfEmpty().Max()];
        var taken = new List<bool[]>();
        foreach (var type in types)
        {
            var (width, height) = SizeOf(type.First());
            foreach (var pile in type.GroupBy(static item => item.StackItemId))
            {
                // One that is not found ends its type, as in the reference: a later pile may hold other ammunition, whose category would be found.
                if (!isFound(pile.First())) break;
                var (x, y) = (Math.Max(Width - _slotsX / 2, starts[height, width]), 0);
                while (!IsFree(x, y, width, height))
                {
                    if (++y <= _slotsY - height) continue;
                    (x, y) = (x + 1, 0);
                }
                Width = Math.Max(Width, x + width);
                for (var column = x; column < x + width; column++) Array.Fill(ColumnAt(column), true, y, height);
                foreach (var item in pile) _places[item.ItemId] = (x, y);

                // There is no place further left for an item that is not smaller.
                var next = height * 2 > _slotsY ? x + width : x;
                for (var rows = height; rows < starts.GetLength(0); rows++)
                    for (var columns = width; columns < starts.GetLength(1); columns++) starts[rows, columns] = Math.Max(next, starts[rows, columns]);
            }
        }

        // An item larger than a page takes a whole one, where the reference looks for its place for ever.
        (int Width, int Height) SizeOf(BattleInventoryItemView item) => (Math.Min(item.Width, _slotsX), Math.Clamp(item.Height, 0, _slotsY));

        // No item lies across two pages.
        bool IsFree(int x, int y, int width, int height)
        {
            if (x % _slotsX + width > _slotsX) return false;
            for (var column = x; column < x + width; column++)
                if (ColumnAt(column).AsSpan(y, height).Contains(true)) return false;
            return true;
        }

        bool[] ColumnAt(int column)
        {
            while (taken.Count <= column) taken.Add(new bool[_slotsY]);
            return taken[column];
        }
    }
}
