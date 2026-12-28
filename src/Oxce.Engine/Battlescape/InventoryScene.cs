using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>The battle for the items' scripts, with what the host told of the items shown: of those on the ground, whose floor the side may not know, and of those carried as they are now.</summary>
internal sealed class InventoryScene(BattlePresentationModel model) : IBattleScriptScene
{
    private readonly IBattleScriptScene _battle = model;
    private Dictionary<int, BattleScriptItemValues> _items = [];
    private Dictionary<int, BattleScriptUnitValues> _units = [];
    private long _taken;

    public void Take(BattleScriptValuesView? items)
    {
        _items = items?.Items.ToDictionary(static item => item.ItemId) ?? [];
        _units = items?.Units.ToDictionary(static unit => unit.UnitId) ?? [];
        _taken++;
    }

    public int Width => _battle.Width;
    public int Length => _battle.Length;
    public int Height => _battle.Height;
    public int Turn => _battle.Turn;
    public BattleFaction Side => _battle.Side;
    public int Depth => _battle.Depth;
    public bool? PersonalLight => _battle.PersonalLight;
    public BattleScreenState Screen => _battle.Screen;
    public int SelectedUnitId => _battle.SelectedUnitId;
    public long Revision => _battle.Revision + _taken;
    public long MotionRevision => _battle.MotionRevision;
    public IReadOnlyList<int> ScriptBattleValues => _battle.ScriptBattleValues;
    public BattleScriptUnitValues? ScriptUnit(int unitId) => _units.GetValueOrDefault(unitId) ?? _battle.ScriptUnit(unitId);
    public BattleScriptItemValues? ScriptItem(int itemId) => _items.GetValueOrDefault(itemId) ?? _battle.ScriptItem(itemId);
    public BattleUnitView? Unit(int unitId) => _battle.Unit(unitId);
    public BattleUnitMotion MotionOf(int unitId) => _battle.MotionOf(unitId);
    public BattleTileView? Tile(BattlePosition position) => _battle.Tile(position);
    public BattleTileSight SightAt(BattlePosition position) => _battle.SightAt(position);
    public int? UnitOn(BattlePosition position) => _battle.UnitOn(position);
}
