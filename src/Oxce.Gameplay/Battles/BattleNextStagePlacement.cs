using Oxce.Core.Random;
using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The units part of <c>BattlescapeGenerator::nextStage</c> that works on the battle's own units (Phase 7 branch 7 S8b, <c>BattlescapeGenerator.cpp:624-702</c>): the X-COM units that are still in the game
/// placed on the new map, the selected unit, and the items that came along put on the craft tile.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary><c>SavedBattleGame::getReinforcementsMemory().clear()</c>: <c>deployAliens</c> resets the waves' memory at each stage.</summary>
    internal void ClearReinforcementsMemory()
    {
        if (_reinforcementsMemory.Count == 0) return;
        _reinforcementsMemory.Clear();
        MarkChanged();
    }

    /// <summary>
    /// Every X-COM unit that is not out gets a new turn (<c>prepareNewTurn(false)</c>: no damage, no panic) and a spawn node of the X-COM rank, else a place near a friend; the first one is the
    /// craft inventory tile and every one's inventory tile. Each unit forgets what the factions knew of it. Throws where the reference throws: no unit placed, or not all.
    /// </summary>
    internal void PlaceNextStageUnits(BattleRestoreCampaign? link, UnitEquipment equipment, IRandomSource random)
    {
        const int XcomNodeRank = 1;
        var placement = new BattlePlacement(this, random);
        var selectedFirstSoldier = false;
        var soldiersTotal = 0;
        var soldiersPlaced = 0;
        foreach (var unit in _units.ToArray())
        {
            if (unit.OriginalFaction == BattleFaction.Player && !unit.IsOut)
            {
                soldiersTotal++;
                unit.TurnsSinceStunned = byte.MaxValue;
                Array.Fill(unit.TurnsSinceSpotted, byte.MaxValue);
                Array.Fill(unit.TurnsLeftSpottedForSnipers, (byte)0);
                if (!selectedFirstSoldier && unit.SoldierId is not null)
                {
                    SelectedUnitId = unit.Id;
                    selectedFirstSoldier = true;
                }
                var node = placement.SpawnNode(XcomNodeRank, unit);
                if (node is not null) unit.Position = placement.TryPosition(unit, node.Position);
                if (node is not null && unit.Position is not null || node is null && placement.PlaceNearFriend(unit))
                {
                    soldiersPlaced++;
                    foreach (var covered in BattleMap.Footprint(unit.Position!.Value, unit.ArmorSize)) Map.SetUnitAt(Map.TileIndex(covered), unit.Id);
                    UpdateTileFloorState(unit);
                    CraftInventoryTile ??= unit.Position;
                    unit.InventoryTile = CraftInventoryTile;
                    // Reset the time units, regain energy and the like, but take no damage and go berserk at no time.
                    PrepareNewTurn(unit, equipment, link, fullProcess: false);
                }
            }
            for (var faction = 0; faction < unit.TurnsSinceSeenBy.Length; faction++)
            {
                unit.TurnsSinceSeenBy[faction] = byte.MaxValue;
                unit.TileLastSpottedBy[faction] = -1;
                unit.TileLastSpottedForBlindShotBy[faction] = -1;
            }
        }
        if (soldiersPlaced == 0) throw new MapGenerationException("Map generator encountered an error: no xcom units could be placed on the map.");
        if (soldiersPlaced < soldiersTotal)
            throw new MapGenerationException($"Map generator encountered an error: not all xcom units could be placed on the map. Placed: {soldiersPlaced} of {soldiersTotal}.");
        var selected = SelectedUnitId is { } id ? UnitById(id) : null;
        if (selected is null || selected.IsOut || selected.Faction != BattleFaction.Player)
            SelectedUnitId = SelectPlayerUnit(selected, 1, checkReselect: false, setReselect: false, checkInventory: false)?.Id;
        MarkChanged();
    }

    /// <summary>
    /// The items that go on (<c>takeToNextStage</c>) join the battle again; the ones on the ground (the soldiers' bodies and the floor items) lie on the craft inventory tile, and a body's unit
    /// lies there too (the position it keeps off the map).
    /// </summary>
    internal void PlaceTakenItems(IReadOnlyList<BattleItem> items)
    {
        var pile = CraftInventoryTile ?? throw new MapGenerationException("The new stage has no craft inventory tile for the items that came along.");
        foreach (var item in items)
        {
            AddItem(item);
            if (item.Slot != GroundSlot) continue;
            AddToTile(item, pile);
            if (item.CorpseUnitId is { } corpse && UnitById(corpse) is { } body) body.SavedPosition = pile;
        }
    }
}
