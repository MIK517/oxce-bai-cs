using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The battle's changes of <c>BattlescapeGenerator::nextStage</c> (Phase 7 branch 7 S8a, <c>BattlescapeGenerator.cpp:251-528</c>), which draw nothing: the units that leave the battle or wait in
/// timeout, the banned armors, and the items sorted into the ones that move on, the two recovery lists and the ones that are removed. They run on a copy of the battle
/// (<see cref="BattleNextStage"/>).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>
    /// The first two loops and the banned armors of <c>nextStage</c>: living X-COM units drop the units they carry, a unit past its out threshold falls and leaves its body and inventory,
    /// every alien, civilian and (after an abort) X-COM unit outside the exit goes to timeout, and every unit leaves the map. Returns the aliens still fighting (<c>aliensAlive</c>).
    /// </summary>
    internal int NextStageUnits()
    {
        // Preventively drop all units from the soldiers' inventory (it makes the handling easier); and units that a script or a bug left with an unresolved stun or death state fall now.
        foreach (var unit in _units.ToArray())
        {
            if (unit.OriginalFaction == BattleFaction.Player && !unit.IsOut && unit.Position is { } at)
            {
                foreach (var item in InventoryOf(unit).Where(static item => item.CorpseUnitId is not null).ToArray()) ItemDrop(at, item, updateLight: false);
            }
            if (unit.IsOut || !unit.IsOutThresholdExceeded) continue;
            unit.InstaFalling();
            if (unit.Position is { } fallen) ItemDropInventory(fallen, unit, deleteFixedItems: false);
            // Spawn the body of the unit to recover; itemDrop leaves it on no tile for a unit on no tile.
            var corpses = CorpseItems(unit);
            for (var index = unit.ArmorSize * unit.ArmorSize - 1; index >= 0; index--)
            {
                // A mod whose armor lists too few corpses would crash the reference; the part leaves no body (ADR 0041, as the casualties and the debriefing do).
                if (index >= corpses.Count || corpses[index] is not { } corpseType) continue;
                var corpse = AddItemOnTile(ConstructItem(RequiredRules, TakeItemId(), corpseType), null);
                corpse.CorpseUnitId = unit.Id;
                Hooks.CreateItem(this, corpse, null);
                if (unit.Position is { } where) ItemDrop(where, corpse, updateLight: false);
            }
        }

        var aliensAlive = 0;
        // Send all enemy units, or the X-COM units not in the exit area (when aborted), to timeout.
        foreach (var unit in _units)
        {
            unit.ClearVisibleUnits();
            unit.ClearVisibleTiles(Map);
            if (unit.Status != BattleUnitStatus.Dead &&
                (unit.OriginalFaction == BattleFaction.Player && Aborted && !InNextStageExit(unit) || unit.OriginalFaction != BattleFaction.Player))
            {
                if (unit.OriginalFaction == BattleFaction.Hostile && !unit.IsOut)
                {
                    if (unit.OriginalFaction == unit.Faction && !unit.IsSurrendering) aliensAlive++;
                    else if (unit.Position is { } tile) ItemDropInventory(tile, unit, deleteFixedItems: false);
                }
                unit.GoToTimeOut();
                unit.Ai = null;
            }
            unit.Fire = 0;
            ClearTile(unit);
            unit.Position = null;
            unit.SavedPosition = new BattlePosition(-1, -1, -1);
        }
        SendBannedUnitsToTimeout();
        MarkChanged();
        return aliensAlive;
    }

    /// <summary>The exit test of <c>nextStage</c>: the unit stands, or lies (unconscious), on a tile whose floor is the exit area.</summary>
    private bool InNextStageExit(BattleUnit unit) =>
        InExitArea(unit, EndPointTile) || RestingPosition(unit) is { } at && Map.FloorSpecialType(Map.TileIndex(at)) == EndPointTile;

    /// <summary>
    /// "Send banned units to timeout": with a starting condition that forbids armors in the next stage, every banned X-COM unit but the first goes to timeout; the first goes too, unless
    /// all the X-COM units left are banned, when it is stunned instead so that the stage keeps a unit (the reference's own hack).
    /// </summary>
    private void SendBannedUnitsToTimeout()
    {
        if (StartingConditionId.Length == 0 || !RequiredRules.StartingConditions.TryGet(StartingConditionId, out var handle) ||
            RequiredRules.StartingConditions[handle].Value.ForbiddenArmorsInNextStage.Count == 0) return;
        BattleUnit? first = null;
        var everybodyInTimeout = true;
        foreach (var unit in _units)
        {
            if (unit.OriginalFaction != BattleFaction.Player || unit.Status is BattleUnitStatus.Dead or BattleUnitStatus.IgnoreMe) continue;
            if (!unit.BannedInNextStage)
            {
                everybodyInTimeout = false;
            }
            else if (first is null)
            {
                first = unit;
            }
            else
            {
                unit.GoToTimeOut();
                unit.Ai = null;
            }
        }
        if (first is null) return;
        if (everybodyInTimeout)
        {
            // healStun(-health * 3): the stun grows by three times the health; the unit's status is not resolved yet.
            first.StunLevel = Math.Max(0, first.StunLevel + first.Health * 3);
        }
        else
        {
            first.GoToTimeOut();
            first.Ai = null;
        }
    }

    /// <summary>
    /// The item sort of <c>nextStage</c>: what is not loaded ammo goes to one list with its ammunition. A recoverable item (or a soldier's body) that nobody holds and that is not primed goes
    /// home or on: all of it when no alien is left (or the chrono trigger wins), else by its tile (the entrance guaranteed, the exit on, any other tile conditional). A special weapon follows its
    /// owner when the owner is still in the game, an item whose owner is in timeout or fights for X-COM stays with the owner, and the rest is removed. The battle keeps the items that carry on;
    /// the recovery lists grow; the items that go to the next stage's craft tile are returned (<c>takeToNextStage</c>). Resets the turn counter.
    /// </summary>
    internal List<BattleItem> NextStageItems(int aliensAlive, Func<BattleItem, bool> researched)
    {
        ArgumentNullException.ThrowIfNull(researched);
        List<BattleItem> takeToNextStage = [], carry = [], removeFromGame = [], specialRemovedElsewhere = [];
        var autowin = ChronoTrigger >= ForceWin && Turn > TurnLimit;
        ResetTurnCounter();
        static bool Active(BattleUnit unit) => !unit.IsOut || unit.Status == BattleUnitStatus.Unconscious;
        bool Leaves(BattleUnit? unit) => unit is not null && (unit.OriginalFaction != BattleFaction.Player || unit.Status == BattleUnitStatus.Dead);
        foreach (var item in _items.ToArray())
        {
            // The ammo loaded into a weapon is handled with the weapon.
            if (item.IsAmmo) continue;
            var container = removeFromGame;
            var body = item.CorpseUnitId is { } bodyId ? UnitById(bodyId) : null;
            var owner = item.OwnerUnitId is { } ownerId ? UnitById(ownerId) : null;
            // A recoverable item, or the body of a soldier, that nobody holds; a primed grenade on the floor does not count.
            if ((body is { SoldierId: not null } || item.Rule.Recoverable) && owner is null && item.FuseTimer == -1)
            {
                if (aliensAlive == 0 || autowin)
                {
                    // Any corpses or unconscious units are put in the craft, as is any unresearched item; otherwise it comes with us to stage two.
                    container = Leaves(body) || !researched(item) ? _guaranteedRecovered : takeToNextStage;
                }
                else if (item.Tile is { } position)
                {
                    // On a tile at least: conditional recovery, but for the craft's floor (home) and the exit's (on, unless it is a body the soldiers do not take).
                    container = _conditionalRecovered;
                    var index = Map.TileIndex(position);
                    if (Map.MapData(index, BattleTilePart.Floor) is not null)
                    {
                        var special = Map.FloorSpecialType(index);
                        if (special == StartPointTile) container = _guaranteedRecovered;
                        else if (special == EndPointTile) container = Leaves(body) ? _conditionalRecovered : takeToNextStage;
                    }
                }
            }
            if (item.IsSpecialWeapon)
            {
                container = owner is not null && Active(owner) ? carry : specialRemovedElsewhere;
            }
            else if (owner is { Status: BattleUnitStatus.IgnoreMe } || owner is { Faction: BattleFaction.Player })
            {
                // A unit in timeout keeps its things, as does a soldier who already holds an item.
                container = carry;
            }
            // The ammunition goes where its weapon goes, and every tile link breaks (the tiles are about to disappear).
            foreach (var slot in item.AmmoSlots)
            {
                if (slot is not { } ammoId || ammoId == item.Id || ItemById(ammoId) is not { } ammo) continue;
                ammo.Tile = null;
                container.Add(ammo);
            }
            item.Tile = null;
            container.Add(item);
        }
        // Remove the special weapons of the units out of the game.
        foreach (var unit in _units)
        {
            if (!Active(unit)) unit.SpecialWeaponIds.Clear();
        }
        foreach (var item in removeFromGame) MoveToOwner(item, null);
        // Rebuild the items with only those that stay active in battle for the next stage.
        _items.Clear();
        _items.AddRange(carry);
        MarkChanged();
        return takeToNextStage;
    }

    /// <summary>SavedBattleGame::resetTurnCounter: before the game, the first turn, X-COM's side, no cheating.</summary>
    private void ResetTurnCounter()
    {
        Turn = 0;
        IsCheating = false;
        Side = BattleFaction.Player;
        IsBeforeGame = true;
    }

    /// <summary>
    /// The new stage's map takes the battle's place: the aggregate (units, items, counters, recovery lists) stays and the tiles, nodes and map data sets are the new ones.
    /// Runs on the stage's copy of the battle (the trial's, then the one adopted); the units stand on no tile when it runs.
    /// </summary>
    internal void ReplaceMap(BattleMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        Map = map;
        map.Changes = _changes;
        // The craft's pile was on the old map; the reference recomputes it after the new map is generated (S8b).
        CraftInventoryTile = null;
        map.TerrainSquishyness = Options.TerrainSquishyness;
        _aiPathfinder = null;
        MarkChanged();
    }
}

internal sealed partial class BattleUnit
{
    /// <summary>
    /// BattleUnit::goToTimeOut: the unit is out of the game. An X-COM unit left behind is also knocked out (stun at least 1 and its health), so that it does not count as a survivor when
    /// the later stage's X-COM units all die.
    /// </summary>
    internal void GoToTimeOut()
    {
        Status = BattleUnitStatus.IgnoreMe;
        if (OriginalFaction == BattleFaction.Player) StunLevel = Math.Max(Health, 1);
    }
}
