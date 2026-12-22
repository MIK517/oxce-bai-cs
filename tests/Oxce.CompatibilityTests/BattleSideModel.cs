using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// What a side's client knows of the map, set from its view and advanced by the events it is sent alone (ADR 0050's rule, ADR 0055's event list): after a command it must be what the
/// next view shows. It holds the tiles' parts, smoke, fire, items, shade, sight and last explored turn, the items the side is shown with their values, and which units it sees; the units on
/// tiles and their values have events of their own.
/// </summary>
internal sealed class BattleSideModel
{
    private sealed record Tile(Dictionary<BattleTilePart, BattleTilePartView> Parts, int Smoke, int Fire, IReadOnlyList<BattleTileItemView> Items, int Shade, bool Visible, int LastExplored)
    {
        public bool IsBare => Parts.Count == 0 && Smoke == 0 && Fire == 0 && Items.Count == 0;

        public override string ToString() => $"{string.Join(',', Parts.OrderBy(static part => part.Key).Select(static part => $"{part.Key}={part.Value.DataSet}:{part.Value.ObjectIndex}"))} smoke {Smoke} fire {Fire} items {string.Join(',', Items.Select(static item => $"{item.ItemId}:{item.ItemType}"))} shade {Shade} visible {Visible} explored {LastExplored}";
    }

    private readonly BattleState _battle;
    private readonly BattleViewer _viewer;
    private readonly Dictionary<BattlePosition, Tile> _tiles;
    private readonly HashSet<int> _units;
    private readonly Dictionary<int, string> _items;

    public BattleSideModel(BattleState battle, BattleFaction side)
    {
        (_battle, _viewer) = (battle, new BattleViewer(side));
        _tiles = Tiles();
        _units = Units();
        _items = Items();
    }

    /// <summary>Applies a command's events as the host's filter gives them to the side.</summary>
    public void Apply(CampaignState campaign, IReadOnlyList<ICampaignEvent> events)
    {
        var host = ((ICampaignQueryProvider)campaign).GetQuery<IBattleHostQueries>()!;
        foreach (var raised in host.FilterEvents(events, () => _viewer))
            switch (raised)
            {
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
                    foreach (var unit in sight.ShownUnits) Assert.True(_units.Add(unit.Id), $"Unit {unit.Id} is shown twice.");
                    foreach (var id in sight.HiddenUnitIds) Assert.True(_units.Remove(id), $"Unit {id} is hidden, and was not shown.");
                    break;
            }
    }

    /// <summary>Whether the model is what the side's view shows now.</summary>
    public void AssertIsTheView(string where = "")
    {
        var view = Tiles();
        var different = _tiles.Keys.Union(view.Keys).Where(at => _tiles.GetValueOrDefault(at)?.ToString() != view.GetValueOrDefault(at)?.ToString()).ToArray();
        Assert.True(different.Length == 0, $"{where}{_viewer.Faction}: {different.Length} tiles differ from the view. " + string.Join("; ",
            different.Take(3).Select(at => $"{at}: told [{_tiles.GetValueOrDefault(at)}], the view has [{view.GetValueOrDefault(at)}]")));
        Assert.Equal(Units().Order(), _units.Order());
        var shown = Items();
        var others = _items.Keys.Union(shown.Keys).Where(id => _items.GetValueOrDefault(id) != shown.GetValueOrDefault(id)).ToArray();
        Assert.True(others.Length == 0, $"{where}{_viewer.Faction}: {others.Length} items differ from the view. " + string.Join("; ",
            others.Take(3).Select(id => $"told [{_items.GetValueOrDefault(id)}], the view has [{shown.GetValueOrDefault(id)}]")));
    }

    private void Put(BattlePosition at, Tile tile)
    {
        if (tile.IsBare) _tiles.Remove(at);
        else _tiles[at] = tile;
    }

    private static Tile From(BattleTileView view) =>
        new(view.Parts.ToDictionary(static part => part.Part), view.Smoke, view.Fire, view.Items, view.Shade, view.Visible, view.LastExplored);

    private Dictionary<BattlePosition, Tile> Tiles() => Enumerable.Range(0, _battle.Height).SelectMany(level => _battle.LevelView(_viewer, level)!.Tiles)
        .Select(static view => (view.Position, Tile: From(view))).Where(static entry => !entry.Tile.IsBare).ToDictionary(static entry => entry.Position, static entry => entry.Tile);

    /// <summary>(The record's own text prints the ammunition list as its type.)</summary>
    private static string Text(BattleItemView item) => $"{item} {string.Join(',', item.AmmoItemIds)}";

    private Dictionary<int, string> Items() => _battle.ItemViews(_viewer).ToDictionary(static item => item.ItemId, Text);

    /// <summary>(The events' test of a seen unit, which the views take over in S8: an always visible armor counts for X-COM.)</summary>
    private HashSet<int> Units() => [.. _battle.Units.Where(unit => _viewer.Faction == BattleFaction.Player ? unit.IsVisibleToPlayer(_battle.RequiredRules)
        : BattleState.Sees(_viewer.Faction, unit)).Select(static unit => unit.Id)];
}
