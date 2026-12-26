using Oxce.Gameplay.Contracts;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The values that the content's presentation scripts read (<see cref="BattleScriptFields"/>, ADR 0055, Phase 8 branch 3 S12), as a view and as an event. They are told where the units' and items' values are: when anything of
/// the battle was written or a side came to see or lost something, all of them are read again and compared with what the side was told last. A battle whose content has no such script does none of it.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>A side's values; an object whose values are as they were keeps its record.</summary>
    private sealed record ShownScriptValues(int[] Battle, Dictionary<int, BattleScriptUnitValues> Units, Dictionary<int, BattleScriptItemValues> Items)
    {
        public static ShownScriptValues None { get; } = new([], [], []);
    }

    /// <summary>What the watched command has told of the scripts' values so far, and the battle's change counter then.</summary>
    private Dictionary<BattleFaction, (ShownScriptValues Told, long At)>? _scriptWatch;

    private readonly ScriptRuntimeValue[] _fieldScratch = new ScriptRuntimeValue[3];

    /// <summary>The fields of the content's scripts, null without a campaign or without any.</summary>
    private BattleScriptFields? ScriptFields => (ScriptHost?.Tags ?? CampaignLink?.Campaign?.ScriptTags) is { } tags && BattleScriptFields.Of(tags) is { Any: true } fields ? fields : null;

    private void WatchScriptValues(IReadOnlyCollection<BattleFaction> sides)
    {
        var hands = _unitWatch!.Hands;
        _scriptWatch = ScriptFields is { } fields
            ? sides.ToDictionary(static side => side, side => (ScriptValuesOf(fields, side, hands, _itemWatch!.Shown[side].Keys, ShownScriptValues.None), _changes.Value)) : null;
    }

    /// <summary>The values that the viewer's scripts read, null for content whose scripts read none.</summary>
    internal BattleScriptValuesView? ScriptValuesView(BattleViewer viewer)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        if (ScriptFields is not { } fields) return null;
        var values = ScriptValuesOf(fields, viewer.Faction, HeldItems(), ShownItems(viewer.Faction).Keys, ShownScriptValues.None);
        return new BattleScriptValuesView(Array.AsReadOnly(values.Battle), Array.AsReadOnly([.. values.Units.Values]), Array.AsReadOnly([.. values.Items.Values]));
    }

    /// <summary>The values of some items, of their ammunition and of the units that they are, for a viewer that is shown them another way than on the map; null for content whose scripts read none.</summary>
    private BattleScriptValuesView? ScriptValuesOf(BattleFaction side, IEnumerable<int> items)
    {
        if (ScriptFields is not { } fields) return null;
        var values = ScriptValuesOf(fields, side, HeldItems(), items, ShownScriptValues.None, itemsAlone: true);
        return new BattleScriptValuesView([], Array.AsReadOnly([.. values.Units.Values]), Array.AsReadOnly([.. values.Items.Values]));
    }

    private ShownScriptValues ScriptValuesOf(BattleScriptFields fields, BattleFaction side, Dictionary<int, HeldPair> hands, IEnumerable<int> shownItems, ShownScriptValues told, bool itemsAlone = false)
    {
        var host = ScriptHost ??= new BattleScriptHost(this, CampaignLink!.Campaign!.ScriptTags);
        var battle = itemsAlone ? [] : Read(fields.Battle, this, told.Battle);
        var units = new Dictionary<int, BattleScriptUnitValues>();
        var items = new Dictionary<int, BattleScriptItemValues>();
        // The items a script can start from or come to: those shown, those in the hands of the units seen, and the ammunition in them.
        var wanted = new HashSet<int>(shownItems);
        foreach (var unit in _units)
        {
            if (itemsAlone || !IsShownTo(side, unit)) continue;
            if (hands.TryGetValue(unit.Id, out var held))
            {
                if (held.Right is { } right) wanted.Add(right.ItemId);
                if (held.Left is { } left) wanted.Add(left.ItemId);
            }
            if (fields.Units.Count == 0) continue;
            units[unit.Id] = UnitValues(unit, null);
        }
        if (fields.Items.Count == 0) return new ShownScriptValues(battle, units, items);
        foreach (var item in _items)
            if (wanted.Contains(item.Id))
                foreach (var slot in item.AmmoSlots)
                    if (slot is { } ammo) wanted.Add(ammo);
        foreach (var item in _items)
        {
            if (!wanted.Contains(item.Id)) continue;
            var was = told.Items.GetValueOrDefault(item.Id);
            var values = Read(fields.Items, item, was?.Values as int[]);
            items[item.Id] = was is not null && ReferenceEquals(was.Values, values) && was.ItemType == item.ItemType ? was : new BattleScriptItemValues(item.Id, item.ItemType, values);
            if (item.CorpseUnitId is { } id && !units.ContainsKey(id) && UnitById(id) is { } body && !IsShownTo(side, body)) units[id] = UnitValues(body, ViewOf(side, body, hands));
        }
        return new ShownScriptValues(battle, units, items);

        BattleScriptUnitValues UnitValues(BattleUnit unit, BattleUnitView? body)
        {
            unit.EnsureBound(RequiredRules);
            var was = told.Units.GetValueOrDefault(unit.Id);
            var values = Read(fields.Units, unit, was?.Values as int[]);
            return was is not null && ReferenceEquals(was.Values, values) && was.Body == body ? was : new BattleScriptUnitValues(unit.Id, values, body);
        }

        // The array that was told, when its values are still the same.
        int[] Read(IReadOnlyList<BattleScriptField> list, object receiver, int[]? was)
        {
            int[]? now = was is null || was.Length != list.Count ? new int[list.Count] : null;
            for (var index = 0; index < list.Count; index++)
            {
                var value = fields.Read(host, list[index], receiver, _fieldScratch);
                if (now is null && was![index] != value) now = [.. was];
                if (now is not null) now[index] = value;
            }
            return now ?? was!;
        }
    }

    /// <summary>Tells a watched side the values that changed; <paramref name="shownOthers"/>: it sees other units or tiles with items than before.</summary>
    private void TellScriptValues(BattleFaction side, bool shownOthers)
    {
        if (_scriptWatch is not { } watch || ScriptFields is not { } fields || watch[side] is var (told, at) && at == _changes.Value && !shownOthers) return;
        var now = ScriptValuesOf(fields, side, _unitWatch!.Hands, _itemWatch!.Shown[side].Keys, told);
        watch[side] = (now, _changes.Value);
        BattleScriptUnitValues[] units = [.. now.Units.Values.Where(unit => !ReferenceEquals(told.Units.GetValueOrDefault(unit.UnitId), unit))];
        BattleScriptItemValues[] items = [.. now.Items.Values.Where(item => !ReferenceEquals(told.Items.GetValueOrDefault(item.ItemId), item))];
        int[] hiddenUnits = [.. told.Units.Keys.Where(id => !now.Units.ContainsKey(id)).Order()];
        int[] hiddenItems = [.. told.Items.Keys.Where(id => !now.Items.ContainsKey(id)).Order()];
        var battle = ReferenceEquals(told.Battle, now.Battle) ? null : now.Battle;
        if (battle is null && units.Length + items.Length + hiddenUnits.Length + hiddenItems.Length == 0) return;
        Events.Add(new BattleScriptValuesChanged(side, battle, units, items, hiddenUnits, hiddenItems));
    }
}
