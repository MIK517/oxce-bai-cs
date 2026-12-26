using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>The battle's map and sight component (<see cref="BattleField"/>), and what the battle gives it and takes from it.</summary>
internal sealed partial class BattleState : IBattleFieldInput, IBattleFieldOutput
{
    /// <summary>The map, its doors, light and sight; every change of a tile after the map's generation goes through it.</summary>
    internal BattleField Field { get; }

    public BattleMap Map => Field.Map;

    /// <summary>
    /// SavedBattleGame::isBeforeGame: true from generation until <c>resetUnitTiles</c> puts the units on their tiles (the first turn's start,
    /// or a load), while every unit is excluded from voxel lines.
    /// </summary>
    internal bool IsBeforeGame { get; set; } = true;

    /// <summary>The sight of this battle, for one operation.</summary>
    internal BattleSight Sight() => Field.Sight();

    /// <summary>Tile::getUnit: the unit standing on the tile (any tile of a big unit), or null.</summary>
    internal BattleUnit? UnitOnTile(int tile) => Field.UnitOnTile(tile);

    RuntimeRuleCatalog? IBattleFieldInput.Rules => Rules;
    BattleOptions IBattleFieldInput.Options => Options;
    bool IBattleFieldInput.IsBeforeGame => IsBeforeGame;
    BattleUnit? IBattleFieldInput.UnitById(int id) => UnitById(id);
    int IBattleFieldInput.TotalWeight(BattleItem item) => TotalWeight(item);

    int IBattleFieldInput.VisibilityQuality(BattleUnit viewer, BattleUnit? target, int tile, int distance, int distanceMax, int distanceTargetMax, int smoke,
        int fire, int smokeNear, int fireNear, int quality) =>
        Hooks.VisibilityUnit(new BattleVisibilityInputs(this, viewer, target, tile, distance, distanceMax, distanceTargetMax, smoke, fire, smokeNear, fireNear),
            quality);

    void IBattleFieldOutput.SetSpotted(BattleUnit unit, BattleFaction faction, bool spotted) => SetSpotted(unit, faction, spotted);
    void IBattleFieldOutput.CheckForReactivation(BattleUnit unit) => CheckForReactivation(unit);
    void IBattleFieldOutput.Raise(ICampaignEvent battleEvent) => Events.Add(battleEvent);
    void IBattleFieldOutput.MarkChanged() => MarkChanged();
}
