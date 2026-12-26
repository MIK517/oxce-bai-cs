using Oxce.Core.Random;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The base damage types of <c>Mod::Mod</c> the battle uses on its own (a walk burns floors with <c>DT_IN</c>), and the tile damage of
/// <c>TileEngine::hit</c>: <c>getTileFinalDamage(getRandomDamageForTile(power, damage))</c>.
/// </summary>
internal static class BattleDamageTypes
{
    /// <summary>The base <c>DT_IN</c>: <c>FireThreshold</c> 0, <c>ToTile</c> 0, <c>TileDamageMethod</c> 2, damage rolled in the fire damage range.</summary>
    public static RuntimeItemDamageRule Fire { get; } = RuntimeItemDamageRule.Predefined(RuntimeItemDamageRule.DamageIncendiary);

    /// <summary>The base <c>DT_SMOKE</c>: the smoke's damage to a unit in the environment's turn.</summary>
    public static RuntimeItemDamageRule Smoke { get; } = RuntimeItemDamageRule.Predefined(RuntimeItemDamageRule.DamageSmoke);

    /// <summary>getTileFinalDamage(getRandomDamageForTile(power, damage)).</summary>
    public static int TileDamage(RuntimeItemDamageRule type, IRandomSource random, int power, int damage) =>
        type.TileFinalDamage(type.RandomDamageForTile(power, damage, random), random);
}

/// <summary>
/// Fire, smoke and terrain destruction (Phase 7 branch 4 S9; the tiles' own changes are <see cref="BattleField"/>'s): the tile part of <c>TileEngine::hit</c> and <c>hitTile</c> (the code branch 5's explosions call), the burning of floors by a unit,
/// and <c>SavedBattleGame::prepareNewTurn</c>'s spread of fire and smoke as a routine for branch 6's end of turn. The hit's
/// <c>hitUnit</c> is <c>BattleDamage.cs</c>'s (S3). The environment's damage to units is the end of turn's (<c>BattleTurns.cs</c>). A destroyed part that explodes only leaves its explosive on the
/// tile (<c>Tile::setExplosive</c>); the explosion is <see cref="RunTerrainExplosions"/>'s (S5), which an <c>ExplosionBState</c> and the end of a turn run.
/// The animation offsets the reference draws for the fire and smoke sprites are presentation and draw nothing here.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>Tile::isVoid: no parts, no smoke and no items.</summary>
    internal bool TileIsVoid(int tile) => Map.HasNoPartsOrSmoke(tile) && !ItemsOnTile(Map.PositionOf(tile)).Any();

    /// <summary>
    /// SavedBattleGame::addDestroyedObjective: counts one more objective destroyed. When that is the last one the reference tells the player (a
    /// popup) or, with the option <c>battleAutoEnd</c> (off by default), ends a destroy mission (<see cref="AutoEndBattle"/>): the popup is presentation.
    /// </summary>
    internal void AddDestroyedObjective()
    {
        if (ObjectiveCount > 0 && ObjectivesDestroyed == ObjectiveCount) return;
        ObjectivesDestroyed++;
        if (AllObjectivesDestroyed && ObjectiveType == MustDestroyObjective) AutoEndBattle();
    }

    /// <summary>
    /// TileEngine::hitTile: whether the tile caught smoke (1) or fire (2) from a hit of this damage, or neither (0). Smoke from a damage at the
    /// type's smoke threshold replaces any fire; fire needs a tile that is not void with a floor or an object and no fire yet.
    /// </summary>
    internal int HitTile(int tile, int damage, RuntimeItemDamageRule type)
    {
        if (damage >= type.SmokeThreshold)
        {
            // Smoke from explosions always stays 6 to 14 turns.
            if (Map.Smoke(tile) < RequiredRules.Campaign.TooMuchSmokeThreshold && Map.TerrainLevel(tile) > -24)
            {
                Field.SetFire(tile, 0);
                Field.SetSmoke(tile, damage >= type.SmokeThreshold * 2
                    ? Random.NextInclusive(7, 15)
                    : Random.NextInclusive(7, 15) * (damage - type.SmokeThreshold) / type.SmokeThreshold);
                return 1;
            }
        }
        else if (damage >= type.FireThreshold)
        {
            if (!TileIsVoid(tile) && Map.Fire(tile) == 0 &&
                (Map.MapData(tile, BattleTilePart.Floor) is not null || Map.MapData(tile, BattleTilePart.ObjectPart) is not null))
            {
                Field.SetAlight(tile, damage >= type.FireThreshold * 2
                    ? Field.Fuel(tile) + 1
                    : Field.Fuel(tile) * (damage - type.FireThreshold) / type.FireThreshold + 1);
                Field.SetSmoke(tile, Math.Max(1, Math.Min(15 - Field.Flammability(tile) / 10, 12)));
                return 2;
            }
        }
        return 0;
    }

    /// <summary>
    /// <c>TileEngine::hit</c> at a voxel, for a hit of terrain with no weapon: the attacker only stays out of the voxel check
    /// (<see cref="Hit"/> with an attack of no action, weapon or ammunition).
    /// </summary>
    internal void HitTerrain(BattleUnit? attacker, BattlePosition voxel, int power, RuntimeItemDamageRule type) =>
        Hit(new BattleAttack(BattleActionType.None, attacker), voxel, power, type, false);

    /// <summary>
    /// <c>TileEngine::hit</c> at a voxel. What the voxel holds decides: a floor or an object first passes the hit to a body lying on the tile (an
    /// unconscious unit's item) that is still alive, else, like a wall, takes <see cref="HitTile"/>'s fire or smoke and the damage to the part (the
    /// base defense's module count and the objective count follow); a unit in the voxel takes the hit (<see cref="HitUnit"/>). Then, when the terrain
    /// changed or fire or smoke appeared, gravity on the tile, the light of the layer it changes and the field of view around it are updated. A destroyed
    /// part that explodes leaves its explosive on the tile for <see cref="RunTerrainExplosions"/>; a unit that blows itself up as it dies pushes its
    /// explosion on the list of states (<see cref="RunStates"/>). A terrain melee attack (<paramref name="terrainMeleeTilePart"/> above 0) strikes that part
    /// of the tile without a voxel check and never a body lying on it.
    /// </summary>
    internal void Hit(in BattleAttack attack, BattlePosition voxel, int power, RuntimeItemDamageRule type,
        bool rangeAttack, int terrainMeleeTilePart = 0)
    {
        ArgumentNullException.ThrowIfNull(type);
        var tilePosition = BattleGeometry.TileOfVoxel(voxel);
        if (!Contains(tilePosition) || power <= 0) return;
        var tile = Map.TileIndex(tilePosition);
        var sight = Sight();
        // Terrain melee strikes the part it named; no voxel is checked.
        var part = terrainMeleeTilePart > 0 ? (BattleVoxelType)terrainMeleeTilePart : sight.VoxelCheck(voxel, attack.Attacker);
        var damage = type.RandomDamage(power, RequiredRules.Campaign.Interception, Random);
        var finalDamage = BattleDamageTypes.TileDamage(type, Random, power, damage);
        var terrainChanged = false;
        var effect = 0;
        if (part is >= BattleVoxelType.Floor and <= BattleVoxelType.Object)
        {
            var tilePart = (BattleTilePart)(int)part;
            var bodyHit = false;
            if (terrainMeleeTilePart == 0 && part is BattleVoxelType.Floor or BattleVoxelType.Object)
            {
                // A body that is still alive takes the hit, and the terrain is spared.
                (bodyHit, effect) = HitUnitsInVoxel(attack, voxel, part, tile, tilePosition, damage, type, rangeAttack);
            }
            if (!bodyHit)
            {
                var data = Map.MapData(tile, tilePart)!;
                terrainChanged = finalDamage >= Map.ArmorOf(data);
                var module = part == BattleVoxelType.Object && MissionType == BaseDefenseMissionType && finalDamage >= Map.ArmorOf(data) && data.IsBaseModule;
                effect = HitTile(tile, damage, type);
                if (module) CountModuleLost(tilePosition);
                if (Field.DamagePart(tile, tilePart, finalDamage, ObjectiveType)) AddDestroyedObjective();
            }
        }
        else if (part == BattleVoxelType.Unit)
        {
            (_, effect) = HitUnitsInVoxel(attack, voxel, part, tile, tilePosition, damage, type, rangeAttack);
        }

        if (terrainChanged || effect != 0)
        {
            Field.ResetVisibilityCache();
            ApplyGravity(tilePosition);
            // A destroyed floor changes the sunlight of the column below it; fire and smoke that can block light change the fire layer.
            var layer = part == BattleVoxelType.Floor && tilePosition.Z > 0 ? BattleLightLayer.Ambient : BattleLightLayer.Fire;
            Field.CalculateLighting(layer, tilePosition, 1, true);
            sight.CalculateFov(tilePosition, 1, true, terrainChanged);
        }
        else
        {
            sight.CalculateFov(tilePosition, 1, false);
        }
    }

    private const string BaseDefenseMissionType = "STR_BASE_DEFENSE";

    /// <summary>BattleUnit's floor-burning abilities: <c>SPECAB_BURNFLOOR</c> and <c>SPECAB_BURN_AND_EXPLODE</c>.</summary>
    private bool BurnsFloor(BattleUnit unit) => SpecialAbilityOf(unit) >= 2;

    /// <summary>
    /// What <c>UnitWalkBState</c> and <c>UnitFallBState</c> do for a unit that burns floors once it stands still: ignite its tile (power 1) and hit
    /// the floor under it with <c>DT_IN</c> at the strength of the unit. The hole that may burn through the floor makes the unit fall later (gravity
    /// queues it). A part that explodes leaves its explosive for the next explosion or the end of the turn, as the reference does.
    /// </summary>
    private void BurnFloor(BattleUnit unit)
    {
        var position = unit.Position!.Value;
        var tile = Map.TileIndex(position);
        var voxel = BattleGeometry.TileCentreVoxel(position, -Map.TerrainLevel(tile));
        Field.Ignite(tile, 1, Random);
        HitTerrain(unit, voxel, unit.Stats.Strength, BattleDamageTypes.Fire);
    }

    /// <summary>The parts <c>prepareNewTurn</c> destroys when a tile's fire burns out: the object and the floor of a burnable object tile, or a burnable floor.</summary>
    private IEnumerable<BattleTilePart> BurnsOutParts(int tile)
    {
        if (Map.MapData(tile, BattleTilePart.ObjectPart) is { } item)
        {
            if (item.Flammable != 255 && Map.ArmorOf(item) != 255)
            {
                yield return BattleTilePart.ObjectPart;
                yield return BattleTilePart.Floor;
            }
        }
        else if (Map.MapData(tile, BattleTilePart.Floor) is { } floor && floor.Flammable != 255 && Map.ArmorOf(floor) != 255)
        {
            yield return BattleTilePart.Floor;
        }
    }

    /// <summary>
    /// <c>SavedBattleGame::prepareNewTurn</c>'s fire and smoke (branch 6's end of turn calls it): every burning tile that was not set alight this
    /// turn burns one turn less and spreads to its four neighbours that no wall shields (<see cref="BattleField.Ignite"/> at the strength of its smoke), or burns
    /// out, clearing its smoke, destroying its flammable object and floor and applying gravity; then every smoking tile that does not burn smokes one
    /// turn less and passes smoke to its neighbours, and a burning tile's smoke rises one level through a floorless tile and spreads sideways at half
    /// strength; and the smoke added this turn is averaged. <paramref name="environment"/> is called for every tile that still smokes after that
    /// (<c>Tile::applyEnvi</c>, the smoke's and fire's damage to the units, which branch 6 supplies); the units' own <c>calculateEnviDamage</c>, the
    /// AI's danger flags and the light and sight updates (<c>BattlescapeGame::endTurn</c>) are the caller's. A burn that destroys an exploding part
    /// leaves its explosive on the tile: the caller runs <see cref="RunTerrainExplosions"/> after the fire has spread, as <c>endTurn</c> does.
    /// Units that lose their floor are queued (<see cref="FallingUnits"/>); the caller resolves the falls.
    /// </summary>
    internal void SpreadFireAndSmoke(Action<int>? environment = null)
    {
        var onFire = new List<int>();
        for (var tile = 0; tile < Map.TileCount; tile++)
            if (Map.Fire(tile) > 0) onFire.Add(tile);
        if (onFire.Count == 0 && !Enumerable.Range(0, Map.TileCount).Any(tile => Map.Smoke(tile) > 0)) return;

        // first: fires spread
        foreach (var tile in onFire)
        {
            // if we haven't added fire here this turn
            if (Map.Overlaps(tile) != 0) continue;
            // reduce the fire timer
            Field.SetFire(tile, Map.Fire(tile) - 1);
            var position = Map.PositionOf(tile);
            if (Map.Fire(tile) != 0)
            {
                // propagate in four cardinal directions (0, 2, 4, 6)
                for (var direction = 0; direction <= 6; direction += 2)
                {
                    var next = Map.Neighbour(position, direction);
                    // if there's no wall blocking the path of the flames, attempt to set this tile on fire
                    if (next >= 0 && BattleBlockage.HorizontalBlockage(Map, tile, next, BattleBlockType.Damage) == 0) Field.Ignite(next, Map.Smoke(tile), Random);
                }
                continue;
            }
            // fire has burnt out: burn this tile, and any object in it, if it's not fireproof/indestructible.
            Field.SetSmoke(tile, 0);
            foreach (var part in BurnsOutParts(tile).ToArray())
                if (Field.DestroyPart(tile, part, ObjectiveType)) AddDestroyedObjective();
            ApplyGravity(position);
        }

        // prepare a list of tiles with smoke in them (smoke acts as fire intensity)
        var smoking = new List<int>();
        for (var tile = 0; tile < Map.TileCount; tile++)
            if (Map.Smoke(tile) > 0) smoking.Add(tile);

        // now make the smoke spread.
        foreach (var tile in smoking)
        {
            var position = Map.PositionOf(tile);
            if (Map.Fire(tile) == 0)
            {
                // reduce the smoke counter
                Field.SetSmoke(tile, Map.Smoke(tile) - 1);
                if (Map.Smoke(tile) == 0) continue;
                // spread in four cardinal directions as long as there are no walls blocking us
                for (var direction = 0; direction <= 6; direction += 2)
                {
                    var next = Map.Neighbour(position, direction);
                    if (next < 0 || BattleBlockage.HorizontalBlockage(Map, tile, next, BattleBlockType.Smoke) != 0) continue;
                    // only add smoke to empty tiles, or tiles with no fire, and smoke that was added this turn
                    if (Map.Smoke(next) == 0 || Map.Fire(next) == 0 && Map.Overlaps(next) != 0) Field.AddSmoke(next, Map.Smoke(tile));
                }
            }
            else
            {
                // smoke from fire spreads upwards one level if there's no floor blocking it, at half the intensity of the fire
                var above = Map.TileAt(position.X, position.Y, position.Z + 1);
                if (above >= 0 && Map.HasNoFloor(above)) Field.AddSmoke(above, Map.Smoke(tile) / 2);
                // then it spreads in the four cardinal directions.
                for (var direction = 0; direction <= 6; direction += 2)
                {
                    var next = Map.Neighbour(position, direction);
                    if (next >= 0 && BattleBlockage.HorizontalBlockage(Map, tile, next, BattleBlockType.Smoke) == 0) Field.AddSmoke(next, Map.Smoke(tile) / 2);
                }
            }
        }

        if (onFire.Count != 0 || smoking.Count != 0)
        {
            // average out the smoke added this turn (and let the caller apply its damage to the units)
            for (var tile = 0; tile < Map.TileCount; tile++)
            {
                if (Map.Smoke(tile) == 0) continue;
                Field.AverageSmoke(tile);
                if (Map.Smoke(tile) != 0) environment?.Invoke(tile);
                Map.SetOverlaps(tile, 0);
            }
        }
        MarkChanged();
    }
}
