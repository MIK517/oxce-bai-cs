using Oxce.Core.Random;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The changes of the map's tiles (Phase 7 branch 4 S9): <c>Tile::ignite</c>, <c>addSmoke</c>, <c>setFire</c>, <c>setSmoke</c>, <c>damage</c> and <c>destroy</c>.
/// The hits, blasts and turns that ask for them are the battle's (<c>BattleFire.cs</c>, <c>BattleExplosions.cs</c>).
/// </summary>
internal sealed partial class BattleField
{
    private const int NoFlammability = 255;

    /// <summary>Tile::getFlammability: the lowest flammability of the tile's parts (255 when it has none).</summary>
    internal int Flammability(int tile)
    {
        var flammability = NoFlammability;
        for (var part = BattleTilePart.Floor; part <= BattleTilePart.ObjectPart; part++)
            if (Map.MapData(tile, part) is { } data && data.Flammable < flammability) flammability = data.Flammable;
        return flammability;
    }

    /// <summary>Tile::getFuel: the highest fuel of the tile's parts.</summary>
    internal int Fuel(int tile)
    {
        var fuel = 0;
        for (var part = BattleTilePart.Floor; part <= BattleTilePart.ObjectPart; part++)
            if (Map.MapData(tile, part) is { } data && data.Fuel > fuel) fuel = data.Fuel;
        return fuel;
    }

    /// <summary>Tile::setFire: the turns the tile burns, kept in 0 to 255.</summary>
    internal void SetFire(int tile, int fire) => Map.SetFire(tile, Math.Clamp(fire, 0, 255));

    /// <summary>
    /// Tile::setFire for a hit or a blast that sets the tile alight (<c>TileEngine::hitTile</c>, the fire part of <c>explode</c>): a tile that was not
    /// burning and now is raises <see cref="TileIgnited"/>, as <see cref="Ignite"/> does.
    /// </summary>
    internal void SetAlight(int tile, int fire)
    {
        var burning = Map.Fire(tile) != 0;
        SetFire(tile, fire);
        if (!burning && Map.Fire(tile) != 0) _output.Raise(new TileIgnited(Map.PositionOf(tile), Map.Fire(tile)));
    }

    /// <summary>Tile::setSmoke: the turns the tile smokes, kept in 0 to 255.</summary>
    internal void SetSmoke(int tile, int smoke) => Map.SetSmoke(tile, Math.Clamp(smoke, 0, 255));

    /// <summary>
    /// Tile::ignite: a tile that can burn catches fire with the chance <c>power - flammability / 10 + 15</c> percent (the roll is drawn first) when it
    /// has fuel, burning fuel + 1 turns (a <c>Uint8</c>) with a smoke that tells the fire's strength.
    /// </summary>
    internal void Ignite(int tile, int power, IRandomSource random)
    {
        ArgumentNullException.ThrowIfNull(random);
        var flammability = Flammability(tile);
        if (flammability == NoFlammability) return;
        power = Math.Max(power - flammability / 10 + 15, 0);
        if (!(RandomChance.Percent(random, power) && Fuel(tile) != 0)) return;
        if (Map.Fire(tile) != 0) return;
        Map.SetSmoke(tile, 15 - Math.Clamp(flammability / 10, 1, 12));
        Map.SetOverlaps(tile, 1);
        Map.SetFire(tile, unchecked((byte)(Fuel(tile) + 1)));
        _output.Raise(new TileIgnited(Map.PositionOf(tile), Map.Fire(tile)));
    }

    /// <summary>
    /// Tile::addSmoke: a tile that does not burn takes smoke (kept in 1 to 15 while nothing else added smoke this turn, otherwise summed as a
    /// <c>Uint8</c> to be averaged by <see cref="AverageSmoke"/>) and counts the overlap.
    /// </summary>
    internal void AddSmoke(int tile, int smoke)
    {
        if (Map.Fire(tile) != 0) return;
        Map.SetSmoke(tile, Map.Overlaps(tile) == 0 ? Math.Clamp(Map.Smoke(tile) + smoke, 1, 15) : unchecked((byte)(Map.Smoke(tile) + smoke)));
        Map.AddOverlap(tile);
    }

    /// <summary>
    /// Tile::destroy: the part is removed and replaced by its destroyed form (the object's <c>dieMCD</c>, of the same data set and of the part
    /// the destroyed object belongs to), a high explosive part marks the tile with its explosive, and a floor on the ground level that is gone
    /// becomes scorched earth. Returns whether the part was the mission's objective. A grav lift is never destroyed. A <c>dieMCD</c> past the
    /// data set is not applied (the reference throws; ADR 0040), and so is a missing scorched earth object.
    /// </summary>
    internal bool DestroyPart(int tile, BattleTilePart part, int objectiveType)
    {
        var objective = false;
        var set = Map.Part(tile, part).Set;
        if (Map.MapData(tile, part) is { } original)
        {
            if (original.IsGravLift) return false;
            objective = original.SpecialType == objectiveType;
            var dead = DestroyedForm(tile, part, original);
            Map.SetPart(tile, part, -1, -1);
            if (dead is not null) Map.SetPart(tile, dead.ObjectType, original.DieMcd, set);
            if (original.Explosive != 0) Map.SetExplosive(tile, original.Explosive, original.ExplosiveType);
        }
        if (part == BattleTilePart.Floor && Map.PositionOf(tile).Z == 0 && Map.MapData(tile, BattleTilePart.Floor) is null &&
            Map.DataSets.Count != 0 && Map.DataSets[0].Objects.Count > 1)
            Map.SetPart(tile, BattleTilePart.Floor, 1, 0);
        return objective;
    }

    /// <summary>The part's destroyed form (<c>dieMCD</c>, of the part's data set), or null for none or one past the data set's end (ADR 0040).</summary>
    internal BattleMapData? DestroyedForm(int tile, BattleTilePart part, BattleMapData data)
    {
        if (data.DieMcd == 0) return null;
        var objects = Map.DataSets[Map.Part(tile, part).Set].Objects;
        return (uint)data.DieMcd < (uint)objects.Count ? objects[data.DieMcd] : null;
    }

    /// <summary>Tile::damage: a part whose armor the power reaches is destroyed. Returns whether that destroyed the objective.</summary>
    internal bool DamagePart(int tile, BattleTilePart part, int power, int objectiveType) =>
        power >= (Map.MapData(tile, part) is { } struck ? Map.ArmorOf(struck) : 0) && DestroyPart(tile, part, objectiveType);

    /// <summary>Tile::prepareNewTurn without the environment's damage: smoke added this turn is averaged over its overlaps.</summary>
    internal void AverageSmoke(int tile)
    {
        var overlaps = Map.Overlaps(tile);
        if (overlaps != 0 && Map.Smoke(tile) != 0 && Map.Fire(tile) == 0)
            Map.SetSmoke(tile, Math.Clamp(Map.Smoke(tile) / overlaps - 1, 0, 15));
    }

    /// <summary>
    /// <c>Tile::setDiscovered</c> of a script (<c>makeDiscovered</c>): the player's side knows the part from now on, and with a floor both walls.
    /// </summary>
    internal void MakeDiscovered(int tile, BattleTilePart part) => Map.SetDiscovered(tile, part, true);
}
