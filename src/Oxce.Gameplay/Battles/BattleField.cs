using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// What <see cref="BattleField"/> reads of the battle: the units with their places, the light their things give, whose turn it is and the values that the
/// sight and light rules ask for. The field changes none of it but the units' sight lists, spotting fields and floor state, which are its results.
/// </summary>
internal interface IBattleFieldInput
{
    RuntimeRuleCatalog? Rules { get; }
    BattleOptions Options { get; }
    BattleFaction Side { get; }
    int Turn { get; }
    int GlobalShade { get; }

    /// <summary>The units stand on no tile yet, so they are left out of voxel lines (<see cref="BattleState.IsBeforeGame"/>).</summary>
    bool IsBeforeGame { get; }

    /// <summary>The units in the battle's order; the field reads where each stands (<see cref="BattleUnit.Position"/>).</summary>
    IReadOnlyList<BattleUnit> Units { get; }

    BattleUnit? UnitById(int id);

    /// <summary>The battle's items, for the light of those on the ground.</summary>
    IReadOnlyList<BattleItem> Items { get; }

    /// <summary>The light an item gives where it lies: a glowing flare's range or a burning body's fire, 0 for none.</summary>
    int ItemLight(BattleItem item);

    /// <summary>The light of what the unit holds in its hands, 0 for none.</summary>
    int HeldLight(BattleUnit unit);

    /// <summary>The weight a throw is measured by (<c>BattleItem::getTotalWeight</c>).</summary>
    int TotalWeight(BattleItem item);

    /// <summary><c>ModScript::VisibilityUnit</c>: the visibility quality after the viewer's armor script (<see cref="IBattleHooks.VisibilityUnit"/>).</summary>
    int VisibilityQuality(BattleUnit viewer, BattleUnit? target, int tile, int distance, int distanceMax, int distanceTargetMax, int smoke, int fire,
        int smokeNear, int fireNear, int quality);
}

/// <summary>What <see cref="BattleField"/> tells the battle: what changed on the map and for each side.</summary>
internal interface IBattleFieldOutput
{
    /// <summary>A unit is spotted by a side from now on.</summary>
    void SetSpotted(BattleUnit unit, BattleFaction faction, bool spotted);

    /// <summary>The unit saw units that it had not seen this turn.</summary>
    void CheckForReactivation(BattleUnit unit);

    /// <summary>An event of the map, raised where the change happens.</summary>
    void Raise(ICampaignEvent battleEvent);

    /// <summary>
    /// Tells what changed of the items lying on tiles (<see cref="TileItemsChanged"/>), after the map's own changes and before what each side sees. The tiles that had none and have some now,
    /// which a side may not have in its view yet.
    /// </summary>
    IReadOnlyCollection<int> TellItems();

    /// <summary>
    /// What a watched side is shown of these tiles changed (in index order, none when only its units may have); <paramref name="known"/> are those of them of which it knows or sees something else than before,
    /// which counts for a tile with nothing to show too.
    /// </summary>
    void SightChanged(BattleFaction side, IReadOnlyCollection<int> tiles, IReadOnlySet<int> known);

    /// <summary>The parts or doors of these tiles changed, and perhaps their black shapes for a watched side that does not know them (<see cref="BattleDarkTerrainChanged"/>).</summary>
    void DarkTerrainChanged(BattleFaction side, IReadOnlyCollection<int> tiles);

    void MarkChanged();
}

/// <summary>
/// The battle's map and sight (audit BA1, ADR 0055): the part of <c>TileEngine</c> that knows no command, with the <c>Tile</c> functions that change a tile. It
/// owns the map (<see cref="Map"/>), its doors, light, field of view and the sight queries (<see cref="Sight"/>), and is the one place that writes the map's
/// parts, door frames, smoke, fire and unit places once the map is generated or loaded. It reads the battle through <see cref="IBattleFieldInput"/>, the
/// units' places above all, and answers through <see cref="IBattleFieldOutput"/>.
/// </summary>
internal sealed partial class BattleField
{
    private readonly IBattleFieldInput _input;
    private readonly IBattleFieldOutput _output;
    private readonly BattleChangeCounter _changes;

    public BattleField(BattleMap map, IBattleFieldInput input, IBattleFieldOutput output, BattleChangeCounter changes)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(changes);
        _input = input;
        _output = output;
        _changes = changes;
        Map = map;
        map.Changes = changes;
    }

    public BattleMap Map { get; private set; }

    private RuntimeRuleCatalog Rules => _input.Rules ?? throw new InvalidOperationException("The battle has no rules.");

    /// <summary>The next stage's map takes the place of the battle's: it counts its changes with the battle's counter, and the AI's tile sight starts anew.</summary>
    internal void ReplaceMap(BattleMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        (_watch, _lastWatch) = (null, null);
        Map = map;
        map.Changes = _changes;
        map.TerrainSquishyness = _input.Options.TerrainSquishyness;
        ResetVisibilityCache();
    }

    /// <summary>Tile::getUnit: the unit standing on the tile (any tile of a big unit), or null.</summary>
    internal BattleUnit? UnitOnTile(int tile) => Map.UnitAt(tile) is { } id ? _input.UnitById(id) : null;

    /// <summary>
    /// The tiles under the unit's place name it, whoever stood there (<c>BattleUnit::setTile</c>), and its floor state is updated. A unit on no tile has floor.
    /// </summary>
    internal void Occupy(BattleUnit unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (unit.Position is { } position)
            foreach (var covered in BattleMap.Footprint(position, unit.ArmorSize))
                if (Map.Contains(covered)) Map.SetUnitAt(Map.TileIndex(covered), unit.Id);
        UpdateTileFloorState(unit);
    }

    /// <summary>The tiles under the unit's place name it no more (the start of <c>BattleUnit::setTile</c>); the unit keeps its place until the caller changes it.</summary>
    internal void Leave(BattleUnit unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (unit.Position is not { } position) return;
        foreach (var covered in BattleMap.Footprint(position, unit.ArmorSize))
            if (Map.Contains(covered) && Map.UnitAt(Map.TileIndex(covered)) == unit.Id) Map.SetUnitAt(Map.TileIndex(covered), null);
    }

    /// <summary>
    /// BattleUnit::updateTileFloorState: whether nothing holds the unit up. A big unit has floor when any of its tiles does; a small
    /// one has none when its tile has none and no ladder. A unit on no tile has floor.
    /// </summary>
    internal void UpdateTileFloorState(BattleUnit unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (unit.Position is not { } position)
        {
            unit.HaveNoFloorBelow = false;
            return;
        }
        unit.HaveNoFloorBelow = true;
        if (unit.IsBigUnit)
        {
            var last = unit.ArmorSize - 1;
            for (var x = last; x >= 0; x--)
                for (var y = last; y >= 0; y--)
                {
                    var covered = position with { X = position.X + x, Y = position.Y + y };
                    if (Map.Contains(covered) && !Map.HasNoFloor(covered))
                    {
                        unit.HaveNoFloorBelow = false;
                        return;
                    }
                }
        }
        else unit.HaveNoFloorBelow &= Map.HasNoFloor(position) && !Map.HasLadder(Map.TileIndex(position));
    }
}
