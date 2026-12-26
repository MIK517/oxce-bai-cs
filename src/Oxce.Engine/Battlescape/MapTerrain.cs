using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The state of <c>Tile</c> that only the drawing has: each part's object with its sprites and the step of its animation, and the marks of what stopped a shot. It follows the model's tiles
/// (<see cref="Sync"/>), and the parts that the side does not know come from <see cref="BattlePresentationModel.DarkTerrain"/>, so that they keep their step when they are discovered. Such a part counts only while the side does not know what is in its place.
/// </summary>
internal sealed class MapTerrain
{
    public const int PartCount = 4;

    private const byte DoorClosed = 0;
    private const byte DoorOpening = 1;
    private const byte DoorOpen = 7;
    private const byte StepCount = 8;

    /// <summary>The step at which a craft's door is open at once.</summary>
    private const byte CraftDoorEnd = 3;

    private readonly BattlePresentationModel _model;
    private readonly BattleSprites _sprites;
    private readonly TerrainSprites?[] _objects;
    private readonly byte[] _steps;
    private readonly byte[] _obstacles;
    private readonly BattleTileView?[] _seen;
    private readonly BattleTileSight[] _known;

    /// <summary>The parts whose object is a black shape.</summary>
    private readonly bool[] _black;
    private BattleDarkTerrain? _dark;
    private int _darkRevision;
    private int _revision = -1;

    public MapTerrain(BattlePresentationModel model, BattleSprites sprites)
    {
        (_model, _sprites) = (model, sprites);
        _objects = new TerrainSprites?[model.TileCount * PartCount];
        _steps = new byte[_objects.Length];
        _obstacles = new byte[model.TileCount];
        _seen = new BattleTileView?[model.TileCount];
        _known = new BattleTileSight[model.TileCount];
        _black = new bool[_objects.Length];
    }

    /// <summary>The object of a part, null for none.</summary>
    public TerrainSprites? Object(int tile, int part) => _objects[tile * PartCount + part];

    /// <summary>Tile's <c>currentFrame</c> of a part: the step of its animation.</summary>
    public int Step(int tile, int part) => _steps[tile * PartCount + part];

    /// <summary>Tile::isObstacle and getObstacle: a bit for each part, the fifth for the unit.</summary>
    public int Obstacles(int tile) => _obstacles[tile];

    public void MarkObstacle(int tile, int part) => _obstacles[tile] |= (byte)(1 << part);

    public void ResetObstacles() => Array.Clear(_obstacles);

    /// <summary>Takes over what changed in the model since the last call.</summary>
    public void Sync()
    {
        if (_revision == _model.TerrainRevision) return;
        if (_model.TileCount != _seen.Length) throw new InvalidOperationException("The map of the battle has another size: the next stage of a mission needs another Map.");
        var all = _revision < 0 || _darkRevision != _model.DarkRevision;
        (_revision, _dark, _darkRevision) = (_model.TerrainRevision, _model.DarkTerrain, _model.DarkRevision);
        for (var tile = 0; tile < _seen.Length; tile++)
        {
            var view = _model.TileAt(tile);
            var known = _model.SightAt(tile);
            if (!all && ReferenceEquals(view, _seen[tile]) && known == _known[tile]) continue;
            (_seen[tile], _known[tile]) = (view, known);
            Update(tile, view);
        }
    }

    /// <summary>Tile::animate over the map: a part goes on by a step, a UFO's door only while it opens, and the step of a part that is gone stays.</summary>
    public void Animate()
    {
        for (var cell = 0; cell < _objects.Length; cell++)
        {
            if (_objects[cell] is not { Look: var look }) continue;
            var step = _steps[cell];
            if (look.IsUfoDoor && step is DoorClosed or DoorOpen) continue;
            step++;
            if (look is { IsUfoDoor: true, OpensAtOnce: true } && step == CraftDoorEnd) step = DoorOpen;
            _steps[cell] = step == StepCount ? (byte)0 : step;
        }
    }

    /// <summary>Whether a part is a UFO's door that stands between closed and open.</summary>
    public bool IsDoorOpening(int tile, int part) => Step(tile, part) is > DoorClosed and < DoorOpen && Object(tile, part) is { Look.IsUfoDoor: true };

    private void Update(int tile, BattleTileView? view)
    {
        for (var part = 0; part < PartCount; part++)
        {
            var cell = tile * PartCount + part;
            if (view is not null && TryFind(view, part, out var shown)) Put(cell, _sprites.TerrainObject(shown.DataSet, shown.ObjectIndex), shown.Open, black: false);
            else if (!_known[tile].Knows((BattleTilePart)part) && _dark is { } dark && dark.Parts.Span[cell] is { DataSet: >= 0 } hidden)
                Put(cell, _sprites.TerrainObject(dark.DataSets[hidden.DataSet], hidden.ObjectIndex), hidden.Open, black: true);
            else (_objects[cell], _black[cell]) = (null, false);
        }
    }

    /// <summary>The part of a tile's view, by its place without a loop that allocates.</summary>
    public static bool TryFind(BattleTileView view, int part, out BattleTilePartView found)
    {
        var parts = view.Parts;
        for (var index = 0; index < parts.Count; index++)
        {
            if ((int)parts[index].Part != part) continue;
            found = parts[index];
            return true;
        }
        found = default;
        return false;
    }

    /// <summary>Tile::setMapData keeps the step of the part before; openDoor and closeUfoDoor set a UFO door's, and one that is open when the side is first shown it stands at its last (<c>Tile::load</c>), also where its black shape was closed.</summary>
    private void Put(int cell, TerrainSprites now, bool open, bool black)
    {
        var opens = ReferenceEquals(_objects[cell], now) && _black[cell] == black;
        (_objects[cell], _black[cell]) = (now, black);
        if (!now.Look.IsUfoDoor) return;
        if (!open) _steps[cell] = DoorClosed;
        else if (_steps[cell] == DoorClosed) _steps[cell] = opens ? DoorOpening : DoorOpen;
    }
}
