using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// What a side's client knows of the map, set from its view and advanced by the events it is sent alone (ADR 0050's rule, ADR 0055's event list): after a command it must be what the
/// next view shows. It holds the tiles' parts, smoke, fire, items, shade, sight and last explored turn, the items the side is shown with their values, the units it sees with
/// theirs, and where these stand.
/// </summary>
internal sealed class BattleSideModel
{
    private sealed record Tile(Dictionary<BattleTilePart, BattleTilePartView> Parts, int Smoke, int Fire, IReadOnlyList<BattleTileItemView> Items, int Shade, bool Visible, int LastExplored)
    {
        /// <summary>Whether the tile is in the view for a unit alone.</summary>
        public bool IsBare => Parts.Count == 0 && Smoke == 0 && Fire == 0 && Items.Count == 0;

        public override string ToString() => $"{string.Join(',', Parts.OrderBy(static part => part.Key).Select(static part => $"{part.Key}={part.Value.DataSet}:{part.Value.ObjectIndex}"))} smoke {Smoke} fire {Fire} items {string.Join(',', Items.Select(static item => $"{item.ItemId}:{item.ItemType}"))} shade {Shade} visible {Visible} explored {LastExplored}";
    }

    private readonly BattleState _battle;
    private readonly BattleViewer _viewer;
    private readonly Dictionary<BattlePosition, Tile> _tiles;
    private sealed record Unit(string Values, bool IsOut, BattlePosition? Position);

    private readonly Dictionary<int, Unit> _units;
    private readonly Dictionary<BattlePosition, int> _standing = [];
    private readonly HashSet<BattlePosition> _bare;
    private readonly Dictionary<int, string> _items;

    public BattleSideModel(BattleState battle, BattleFaction side)
    {
        (_battle, _viewer) = (battle, new BattleViewer(side));
        _tiles = Tiles();
        _units = Units();
        foreach (var (id, unit) in _units) Stand(id, unit.Position);
        _bare = [.. _tiles.Where(static entry => entry.Value.IsBare).Select(static entry => entry.Key)];
        _items = Items();
    }

    /// <summary>Applies a command's events as the host's filter gives them to the side.</summary>
    public void Apply(CampaignState campaign, IReadOnlyList<ICampaignEvent> events)
    {
        var host = ((ICampaignQueryProvider)campaign).GetQuery<IBattleHostQueries>()!;
        foreach (var raised in host.FilterEvents(events, () => _viewer))
        {
            switch (raised)
            {
                // (A unit the side does not hold is told whole when its sight shows it.)
                case UnitStepped step:
                    Move(step.UnitId, step.To);
                    break;
                case UnitFell fall:
                    Move(fall.UnitId, fall.To);
                    break;
                case UnitRevived revived:
                    Move(revived.UnitId, revived.Position);
                    break;
                case BattleUnitsChanged units:
                    Assert.Equal(_viewer.Faction, units.Side);
                    foreach (var unit in units.Units)
                    {
                        Assert.True(_units.TryGetValue(unit.Id, out var was), $"Unit {unit.Id} changed, and was not shown.");
                        Assert.True(was.Values != Text(unit), $"Unit {unit.Id} is told again as it was.");
                        _units[unit.Id] = was with { Values = Text(unit), IsOut = unit.IsOut };
                        if (unit.IsOut) Move(unit.Id, null);
                    }
                    break;
                case TilePartChanged part when _tiles.TryGetValue(part.Position, out var tile):
                    var parts = tile.Parts.ToDictionary();
                    parts.Remove(part.Part);
                    if (part.Now is { } now) parts[part.Part] = now;
                    Put(part.Position, tile with { Parts = parts });
                    break;
                case TileSmokeChanged smoke when _tiles.TryGetValue(smoke.Position, out var tile):
                    Put(smoke.Position, tile with { Smoke = smoke.Smoke, Fire = smoke.Fire });
                    break;
                // (A known tile that was bare is not held: the side's sight tells it whole, with this item.)
                case TileItemsChanged items when _tiles.TryGetValue(items.Position, out var tile):
                    Put(items.Position, tile with { Items = items.Items });
                    break;
                case BattleItemsChanged items:
                    Assert.Equal(_viewer.Faction, items.Side);
                    foreach (var item in items.Items)
                    {
                        Assert.True(_items.GetValueOrDefault(item.ItemId) != Text(item), $"Item {item.ItemId} is told again as it was.");
                        _items[item.ItemId] = Text(item);
                    }
                    foreach (var id in items.HiddenItemIds) Assert.True(_items.Remove(id), $"Item {id} is hidden, and was not shown.");
                    break;
                case BattleSightChanged sight:
                    Assert.Equal(_viewer.Faction, sight.Side);
                    foreach (var view in sight.Tiles) Put(view.Position, From(view));
                    foreach (var id in sight.HiddenUnitIds)
                    {
                        Stand(id, null);
                        Assert.True(_units.Remove(id), $"Unit {id} is hidden, and was not shown.");
                    }
                    foreach (var unit in sight.ShownUnits)
                    {
                        Assert.True(_units.TryAdd(unit.Id, From(unit)), $"Unit {unit.Id} is shown twice.");
                        Stand(unit.Id, unit.Position);
                    }
                    break;
            }
            // A tile with nothing to show leaves the view with the unit that stood on it.
            foreach (var at in _bare.Where(at => !_standing.ContainsKey(at)).ToArray())
            {
                _bare.Remove(at);
                _tiles.Remove(at);
            }
        }
    }

    /// <summary>Whether the model is what the side's view shows now.</summary>
    public void AssertIsTheView(string where = "")
    {
        var view = Tiles();
        var different = _tiles.Keys.Union(view.Keys).Where(at => _tiles.GetValueOrDefault(at)?.ToString() != view.GetValueOrDefault(at)?.ToString()).ToArray();
        Assert.True(different.Length == 0, $"{where}{_viewer.Faction}: {different.Length} tiles differ from the view. " + string.Join("; ",
            different.Take(3).Select(at => $"{at}: told [{_tiles.GetValueOrDefault(at)}], the view has [{view.GetValueOrDefault(at)}]")));
        var units = Units();
        var moved = _units.Keys.Union(units.Keys).Where(id => _units.GetValueOrDefault(id) != units.GetValueOrDefault(id)).ToArray();
        Assert.True(moved.Length == 0, $"{where}{_viewer.Faction}: {moved.Length} units differ from the view. " + string.Join("; ",
            moved.Take(3).Select(id => $"{id}: told [{_units.GetValueOrDefault(id)}], the view has [{units.GetValueOrDefault(id)}]")));
        var standing = Enumerable.Range(0, _battle.Height).SelectMany(level => _battle.LevelView(_viewer, level)!.Tiles).Where(static tile => tile.UnitId is not null)
            .Select(static tile => (tile.Position, tile.UnitId!.Value)).ToHashSet();
        Assert.True(standing.SetEquals(_standing.Select(static entry => (entry.Key, entry.Value))), $"{where}{_viewer.Faction}: the units stand elsewhere. Told [" +
            string.Join(' ', _standing.Select(static entry => (entry.Key, entry.Value)).Except(standing)) + "], the view has [" +
            string.Join(' ', standing.Except(_standing.Select(static entry => (entry.Key, entry.Value)))) + "].");
        var shown = Items();
        var others = _items.Keys.Union(shown.Keys).Where(id => _items.GetValueOrDefault(id) != shown.GetValueOrDefault(id)).ToArray();
        Assert.True(others.Length == 0, $"{where}{_viewer.Faction}: {others.Length} items differ from the view. " + string.Join("; ",
            others.Take(3).Select(id => $"told [{_items.GetValueOrDefault(id)}], the view has [{shown.GetValueOrDefault(id)}]")));
    }

    private void Put(BattlePosition at, Tile tile)
    {
        _tiles[at] = tile;
        if (tile.IsBare) _bare.Add(at);
        else _bare.Remove(at);
    }

    private void Move(int id, BattlePosition? to)
    {
        if (!_units.TryGetValue(id, out var unit)) return;
        _units[id] = unit with { Position = to };
        Stand(id, to);
    }

    /// <summary>(The unit's size is its armor's, which the client has in the rules.)</summary>
    private void Stand(int id, BattlePosition? at)
    {
        foreach (var left in _standing.Where(entry => entry.Value == id).Select(static entry => entry.Key).ToArray()) _standing.Remove(left);
        if (at is not { } position) return;
        foreach (var covered in BattleMap.Footprint(position, _battle.UnitById(id)!.ArmorSize)) _standing[covered] = id;
    }

    private static Tile From(BattleTileView view) =>
        new(view.Parts.ToDictionary(static part => part.Part), view.Smoke, view.Fire, view.Items, view.Shade, view.Visible, view.LastExplored);

    private Dictionary<BattlePosition, Tile> Tiles() => Enumerable.Range(0, _battle.Height).SelectMany(level => _battle.LevelView(_viewer, level)!.Tiles)
        .Select(static view => (view.Position, Tile: From(view))).ToDictionary(static entry => entry.Position, static entry => entry.Tile);

    /// <summary>(The record's own text prints the ammunition list as its type.)</summary>
    private static string Text(BattleItemView item) => $"{item} {string.Join(',', item.AmmoItemIds)}";

    private Dictionary<int, string> Items() => _battle.ItemViews(_viewer).ToDictionary(static item => item.ItemId, Text);

    private Dictionary<int, Unit> Units() => _battle.Overview(_viewer).Units.ToDictionary(static unit => unit.Id, From);

    private static Unit From(BattleUnitView view) => new(Text(view), view.IsOut, view.Position);

    /// <summary>What <see cref="BattleUnitsChanged"/> tells: all of the view but where the unit is.</summary>
    private static string Text(BattleUnitView unit) => $"{unit.Faction} slot {unit.ControllerSlot} out {unit.IsOut} fire {unit.Fire} right {unit.RightHand} left {unit.LeftHand} " +
        (unit.Values is not { } values ? "" : $"{values} wounds {string.Join(',', values.FatalWounds)} armor {string.Join(',', values.Armor)}");
}
