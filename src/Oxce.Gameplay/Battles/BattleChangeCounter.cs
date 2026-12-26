using System.Collections;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The battle's change counter (audit BA6): it only goes up, once for each mark (<see cref="BattleState.MarkChanged"/>) and for each value of the battle, its map, units and
/// items that a setter replaced by another one, marked or not. The rules compare two readings to know whether anything was written in between; a value put back counts as well.
/// Clients are told of changes by <see cref="BattleState.Revision"/>, which moves once for a command. Not counted: a search's results, the
/// sight's counters and lists (which a client sees as <see cref="Contracts.BattleTileView"/>'s <c>Visible</c>: a rule that changed only those and refused would go unnoticed), the state of a unit's AI module (<see cref="BattleAiState"/>, which only the AI's thinking and a hit write), the changes that a refused action
/// puts back (<see cref="BattleUnit.Status"/> between the values of a running action, <see cref="BattleItem.SetTrialFuse"/>), what only the creation or a load sets, and the
/// contents of lists and script values, whose writers mark the battle. The battle hands its counter to what it holds; a unit, item or map outside a battle has none.
/// </summary>
internal sealed class BattleChangeCounter
{
    public long Value { get; private set; }

    public void Count() => Value++;

    /// <summary>
    /// Moves with every write of an item and of the battle's list of items, the trial fuse included: the item events look at the items again when it moved
    /// (<see cref="BattleState"/>'s TellItems). It may move for a write that no client sees, never the other way round.
    /// </summary>
    public long ItemWrites { get; private set; }

    /// <summary>An item was written, or the battle's items or who holds them changed, which is counted elsewhere or not at all.</summary>
    public void NoteItem() => ItemWrites++;

    /// <summary>
    /// Moves when an item changes its owner, its inventory section or its arrival order, and when the battle's list of items changes: what a unit carries is worked out again when it moved
    /// (<see cref="BattleState.InventoryOf"/>). It may move for nothing, never the other way round.
    /// </summary>
    public long ItemPlaces { get; private set; }

    public void NoteItemPlace() => ItemPlaces++;

    /// <summary>The battle's list of items changed.</summary>
    public void NoteItemList()
    {
        NoteItemPlace();
        NoteItem();
    }

    /// <summary>
    /// The units of whom a value that a side is shown was written since <see cref="TakeUnitWrites"/>, or that changed sides or controller (<see cref="BattleState"/>'s TellUnitValues looks at them
    /// again). What a unit has in its hands is an item's write.
    /// </summary>
    private readonly HashSet<int> _unitWrites = [];

    public void NoteUnit(int unitId) => _unitWrites.Add(unitId);

    /// <summary>Takes the units written since the last call.</summary>
    public int[] TakeUnitWrites()
    {
        if (_unitWrites.Count == 0) return [];
        int[] written = [.. _unitWrites];
        _unitWrites.Clear();
        return written;
    }

    /// <summary>A property's setter: writes the value, and counts it when it is another one.</summary>
    public static void Set<T>(BattleChangeCounter? counter, ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        counter?.Count();
    }
}

/// <summary>A unit's values per faction, each write of which counts as a property's does (<see cref="BattleChangeCounter.Set"/>).</summary>
internal sealed class BattleCountedValues<T>(T initial) : IReadOnlyList<T>
{
    private readonly T[] _values = [initial, initial, initial];

    /// <summary>The counter of the battle that holds the unit, null before it is added to one.</summary>
    internal BattleChangeCounter? Changes { get; set; }

    public int Length => _values.Length;

    int IReadOnlyCollection<T>.Count => _values.Length;

    public T this[int index]
    {
        get => _values[index];
        set => BattleChangeCounter.Set(Changes, ref _values[index], value);
    }

    public void Fill(T value)
    {
        for (var index = 0; index < _values.Length; index++) this[index] = value;
    }

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_values).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
