using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The client's model of a side (<see cref="BattlePresentationModel"/>), set from its view and advanced by the events it is sent alone (ADR 0050's rule, ADR 0055's event list): after a command it must
/// be what the next view shows. It also checks what the client does not mind: that nothing is told again as it was, and that only what was shown is hidden.
/// </summary>
internal sealed class BattleSideModel
{
    private readonly BattleState _battle;
    private readonly BattleViewer _viewer;

    public BattleSideModel(BattleState battle, BattleFaction side)
    {
        (_battle, _viewer) = (battle, new BattleViewer(side));
        Model = Seen();
    }

    /// <summary>What the client knows.</summary>
    public BattlePresentationModel Model { get; }

    /// <summary>Applies a command's events as the host's filter gives them to the side.</summary>
    public void Apply(CampaignState campaign, IReadOnlyList<ICampaignEvent> events)
    {
        var host = ((ICampaignQueryProvider)campaign).GetQuery<IBattleHostQueries>()!;
        foreach (var raised in host.FilterEvents(events, () => _viewer))
        {
            switch (raised)
            {
                case BattleUnitsChanged units:
                    Assert.Equal(_viewer.Faction, units.Side);
                    foreach (var unit in units.Units)
                    {
                        Assert.True(Model.Units.TryGetValue(unit.Id, out var was), $"Unit {unit.Id} changed, and was not shown.");
                        // Where a unit stands is not told here, so a place alone is no change; where the body of one that is out lies is.
                        Assert.True(was != unit with { Position = was.Position, Whereabouts = unit.IsOut ? unit.Whereabouts : was.Whereabouts }, $"Unit {unit.Id} is told again as it was.");
                    }
                    break;
                case BattleItemsChanged items:
                    Assert.Equal(_viewer.Faction, items.Side);
                    foreach (var item in items.Items) Assert.True(Model.Items.GetValueOrDefault(item.ItemId) != item, $"Item {item.ItemId} is told again as it was.");
                    foreach (var id in items.HiddenItemIds) Assert.True(Model.Items.ContainsKey(id), $"Item {id} is hidden, and was not shown.");
                    break;
                case BattleScriptValuesChanged values:
                    Assert.Equal(_viewer.Faction, values.Side);
                    Assert.False(values.Battle is null && values.Units.Count + values.Items.Count + values.HiddenUnitIds.Count + values.HiddenItemIds.Count == 0);
                    break;
                case BattleSightChanged sight:
                    Assert.Equal(_viewer.Faction, sight.Side);
                    foreach (var id in sight.HiddenUnitIds) Assert.True(Model.Units.ContainsKey(id), $"Unit {id} is hidden, and was not shown.");
                    foreach (var unit in sight.ShownUnits) Assert.False(Model.Units.ContainsKey(unit.Id), $"Unit {unit.Id} is shown twice.");
                    break;
            }
            Model.Apply(raised);
        }
    }

    /// <summary>Whether the model is what the side's view shows now.</summary>
    public void AssertIsTheView(string where = "")
    {
        var told = Seen();
        told.Take(Model);
        var view = Seen();
        var different = Model.Take(view);
        Assert.True(different.IsEmpty, $"{where}{_viewer.Faction}: {different.Tiles.Count} tiles, {different.Units.Count} units and {different.Items.Count} items differ from the view" +
            $"{(different.Battle ? $", and the battle's turn {told.Turn}, side {told.Side} or light {told.PersonalLight}" : "")}. " + string.Join("; ", [
                .. different.Tiles.Take(3).Select(at => $"{at}: told [{Text(told.Tile(at))}], the view has [{Text(view.Tile(at))}]"),
                .. different.Units.Take(3).Select(id => $"told [{Text(told.Units.GetValueOrDefault(id))}], the view has [{Text(view.Units.GetValueOrDefault(id))}]"),
                .. different.Items.Take(3).Select(id => $"told [{told.Items.GetValueOrDefault(id)}], the view has [{view.Items.GetValueOrDefault(id)}]")]));
    }

    private BattlePresentationModel Seen() => new(_viewer, _battle.Overview(_viewer), Enumerable.Range(0, _battle.Height).Select(level => _battle.LevelView(_viewer, level)!), _battle.ItemViews(_viewer),
        _battle.DarkTerrain(_viewer), _battle.ScriptValuesView(_viewer));

    /// <summary>(A record's own text prints its lists as their type.)</summary>
    private static string Text(BattleTileView? tile) => tile is null ? "" : $"{tile} {string.Join(',', tile.Parts)} {string.Join(',', tile.Items)}";

    private static string Text(BattleUnitView? unit) => unit is null ? "" : $"{unit} {(unit.Values is { } values ? $"wounds {string.Join(',', values.FatalWounds)} armor {string.Join(',', values.Armor)}" : "")}";
}
