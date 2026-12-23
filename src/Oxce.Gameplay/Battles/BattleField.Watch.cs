using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The map's events (ADR 0055, "The event list", Phase 8 branch 3 S3). While a command of the runtime runs, the field is watched for the sides that a player
/// controls: every write of a tile first notes what the tile was, and <see cref="Settle"/> tells what differs, before the next event of the battle and at the
/// command's end. So what a rule writes several times (the smoke of a spreading fire, the sight that is cleared and found again) is one event with its final value,
/// placed among the other events where it happened, and nothing compares the whole map. An unwatched field (the generation, a load, a trial copy) tells nothing.
/// </summary>
internal sealed partial class BattleField
{
    private Watching? _watch;

    /// <summary>Starts to note what changes, for the sides given.</summary>
    internal void Watch(IReadOnlyCollection<BattleFaction> sides)
    {
        ArgumentNullException.ThrowIfNull(sides);
        // The notes of the last command are kept and emptied: they are arrays of the map's size.
        if (_lastWatch is not { } last || last.Map != Map || !last.Sides.Select(static side => side.Faction).SequenceEqual(sides)) _lastWatch = last = new Watching(this, sides);
        last.Forget();
        _watch = last;
    }

    private Watching? _lastWatch;

    /// <summary>Ends <see cref="Watch"/>; what was not settled is not told.</summary>
    internal void Unwatch() => _watch = null;

    /// <summary>Drops what was noted and not told (the events before it are dropped too).</summary>
    internal void ForgetNoted() => _watch?.Forget();

    /// <summary>
    /// Tells what changed since the last call: a <see cref="TilePartChanged"/> for each part, a <see cref="TileSmokeChanged"/> for each tile whose smoke or fire differs, the
    /// tiles' items (<see cref="IBattleFieldOutput.TellItems"/>), and then each side's changed tiles (<see cref="IBattleFieldOutput.SightChanged"/>).
    /// </summary>
    internal void Settle()
    {
        if (_watch is not { Settling: false } watch) return;
        watch.Settling = true;
        try
        {
            var content = watch.Content.TakeChanged();
            foreach (var (tile, before) in content)
            {
                var position = Map.PositionOf(tile);
                for (var part = BattleTilePart.Floor; part <= BattleTilePart.ObjectPart; part++)
                    if (Map.Part(tile, part) is var now && now != before.Part(part))
                        _output.Raise(new TilePartChanged(position, part, now.Id < 0 ? null : PartView(tile, part)));
                if (Map.Smoke(tile) != before.Smoke || Map.Fire(tile) != before.Fire) _output.Raise(new TileSmokeChanged(position, Map.Smoke(tile), Map.Fire(tile)));
            }
            var filled = _output.TellItems();
            var shades = watch.Shade.TakeChanged();
            var dark = new SortedSet<int>(watch.Doors);
            watch.Doors.Clear();
            foreach (var (tile, before) in content)
                if (before with { Smoke = 0, Fire = 0 } != ContentOf(Map, tile) with { Smoke = 0, Fire = 0 }) dark.Add(tile);
            foreach (var side in watch.Sides)
            {
                var changed = new SortedSet<int>();
                var above = new List<int>();
                foreach (var (tile, before) in side.Tiles.TakeChanged())
                {
                    changed.Add(tile);
                    if (before.Discovered != Map.DiscoveredFlags(tile, side.Faction) || before.LastExplored == 0) above.Add(tile);
                }
                var known = changed.ToHashSet();
                foreach (var (tile, _) in shades)
                {
                    if (KnowsAnything(side.Faction, tile)) changed.Add(tile);
                    AddDoorsLitBy(tile, side.Faction, changed);
                    above.Add(tile);
                }
                // The tile below has the shade of one that the side knows (BattleTileView.ShadeAbove).
                foreach (var tile in above)
                    if (tile - Map.Width * Map.Length is >= 0 and var below && Knows(side.Faction, tile, BattleTilePart.Floor) && KnowsAnything(side.Faction, below)) changed.Add(below);
                // A tile that had nothing to show is in no view, so the side does not have its shade: it is told whole. So is one whose terrain level changed with a part, known or not.
                foreach (var (tile, before) in content)
                    if (WasBare(side.Faction, tile, before) || before.Level != Map.TerrainLevel(tile) && KnowsAnything(side.Faction, tile)) changed.Add(tile);
                // The same for its first item, on a tile with nothing else to show (a tile whose last part went as the item came is one: what is there now counts).
                foreach (var tile in filled)
                    if (Knows(side.Faction, tile, BattleTilePart.Floor) && WasBare(side.Faction, tile, ContentOf(Map, tile))) changed.Add(tile);
                _output.SightChanged(side.Faction, changed, known);
                _output.DarkTerrainChanged(side.Faction, dark);
            }
        }
        finally
        {
            watch.Settling = false;
        }
    }

    /// <summary>
    /// Whether a side knows a tile's part as the views show it (<see cref="BattleState.LevelView"/>): it discovered the part, or, for a side other than X-COM's, explored the tile. An object is
    /// discovered with the floor: nothing in the reference discovers it alone, and <c>Map::drawTerrain</c> shades it by the floor's flag.
    /// </summary>
    internal bool Knows(BattleFaction side, int tile, BattleTilePart part) =>
        side != BattleFaction.Player && Map.LastExplored(tile, side) > 0 || Map.IsDiscovered(tile, part == BattleTilePart.ObjectPart ? BattleTilePart.Floor : part, side);

    /// <summary>The tile's part as the views and events show it; the tile has one.</summary>
    internal BattleTilePartView PartView(int tile, BattleTilePart part)
    {
        var (id, set) = Map.Part(tile, part);
        return new BattleTilePartView(part, Map.DataSets[set].Name, id, Map.IsUfoDoorOpen(tile, part), ShadeBehind(tile, part));
    }

    /// <summary>
    /// The shade of the tile behind a door (<c>Map::getWallShade</c>), null for another part and at the map's edge. The reference takes the tile to the west of a north wall and the one to the north of a west wall,
    /// not those that the walls stand before.
    /// </summary>
    private int? ShadeBehind(int tile, BattleTilePart part)
    {
        if (part is not (BattleTilePart.WestWall or BattleTilePart.NorthWall) || Map.MapData(tile, part) is not ({ IsDoor: true } or { IsUfoDoor: true })) return null;
        var at = Map.PositionOf(tile);
        var behind = part == BattleTilePart.NorthWall ? Map.TileAt(at.X - 1, at.Y, at.Z) : Map.TileAt(at.X, at.Y - 1, at.Z);
        return behind < 0 ? null : Map.Shade(behind);
    }

    /// <summary><see cref="BattleTileView.ShadeAbove"/>.</summary>
    internal int? ShadeAbove(BattleFaction side, int tile) =>
        tile + Map.Width * Map.Length is var above && above < Map.TileCount && Knows(side, above, BattleTilePart.Floor) ? Map.Shade(above) : null;

    /// <summary>The doors that a tile's shade lights from behind (<see cref="ShadeBehind"/>) and that the side knows join the changed tiles.</summary>
    private void AddDoorsLitBy(int tile, BattleFaction side, SortedSet<int> changed)
    {
        var at = Map.PositionOf(tile);
        Add(Map.TileAt(at.X + 1, at.Y, at.Z), BattleTilePart.NorthWall);
        Add(Map.TileAt(at.X, at.Y + 1, at.Z), BattleTilePart.WestWall);

        void Add(int front, BattleTilePart part)
        {
            if (front >= 0 && Map.MapData(front, part) is { IsDoor: true } or { IsUfoDoor: true } && Knows(side, front, part)) changed.Add(front);
        }
    }

    /// <summary>
    /// Whether a unit of the side sees the tile now: <c>SavedBattleGame::isTileVisible</c>, which looks through the units' <c>getVisibleTiles</c>. X-COM's count of the tile
    /// (<c>Tile::getVisible</c>) is another thing: it stays above zero once a tile was seen.
    /// </summary>
    internal bool SeesTile(BattleFaction side, int tile)
    {
        foreach (var unit in _input.Units)
            if (unit.Faction == side && unit.HasVisibleTile(tile)) return true;
        return false;
    }

    /// <summary>
    /// The tile joins what the unit sees (<c>calculateTilesInFOV</c>): its side discovers its floor and the walls on its east and south, which belong to the tiles beside it.
    /// </summary>
    internal void Reveal(BattleUnit unit, int tile)
    {
        var faction = unit.Faction;
        AddToVisibleTiles(unit, tile);
        if (faction == BattleFaction.Player) Map.SetVisibility(tile, Map.Visibility(tile) + 1);
        Map.SetDiscovered(tile, BattleTilePart.Floor, true, faction);
        var position = Map.PositionOf(tile);
        if (Map.TileAt(position.X + 1, position.Y, position.Z) is var east and >= 0) Discover(east, BattleTilePart.WestWall, faction);
        if (Map.TileAt(position.X, position.Y + 1, position.Z) is var south and >= 0) Discover(south, BattleTilePart.NorthWall, faction);
    }

    private void Discover(int tile, BattleTilePart part, BattleFaction faction)
    {
        NoteSide(faction, tile);
        Map.SetDiscovered(tile, part, true, faction);
    }

    /// <summary>What a side sees through the unit is noted, before that changes: the unit's own side, or the one it is about to join.</summary>
    internal void NoteSightOf(BattleUnit unit, BattleFaction side)
    {
        if (_watch is null) return;
        foreach (var tile in unit.VisibleTiles) NoteSide(side, tile);
    }

    private void NoteSide(BattleFaction faction, int tile)
    {
        if (_watch is not { } watch) return;
        foreach (var side in watch.Sides)
            if (side.Faction == faction) side.Tiles.Note(tile);
    }

    private void NoteShade(int tile) => _watch?.Shade.Note(tile);

    private void SetPart(int tile, BattleTilePart part, int id, int set)
    {
        _watch?.Content.Note(tile);
        Map.SetPart(tile, part, id, set);
    }

    private void ChangeSmoke(int tile, int smoke)
    {
        _watch?.Content.Note(tile);
        Map.SetSmoke(tile, smoke);
    }

    private void ChangeFire(int tile, int fire)
    {
        _watch?.Content.Note(tile);
        Map.SetFire(tile, fire);
    }

    /// <summary>A door part opens or closes: told before a swinging door's parts change, so what follows is its other form.</summary>
    private void RaiseDoor(int tile, BattleTilePart part, bool open, bool swinging)
    {
        if (_watch is not { } watch) return;
        _output.Raise(new TileDoorChanged(Map.PositionOf(tile), part, open, swinging));
        // (The event first settles what came before the door.)
        watch.Doors.Add(tile);
    }

    private bool KnowsAnything(BattleFaction side, int tile) =>
        Map.DiscoveredFlags(tile, side) != 0 || side != BattleFaction.Player && Map.LastExplored(tile, side) > 0 || Map.UnitAt(tile) is not null;

    /// <summary>Whether a side has nothing of the tile but a unit that stands on it: no part it knows, no smoke or fire (items are not looked at).</summary>
    internal bool IsBare(BattleFaction side, int tile) => WasBare(side, tile, ContentOf(Map, tile));

    private bool WasBare(BattleFaction side, int tile, in TileContent before)
    {
        for (var part = BattleTilePart.Floor; part <= BattleTilePart.ObjectPart; part++)
            if (before.Part(part).Id >= 0 && Knows(side, tile, part)) return false;
        return before is { Smoke: 0, Fire: 0 } || !Knows(side, tile, BattleTilePart.Floor);
    }

    /// <summary>What lies on a tile for whoever knows it.</summary>
    private readonly record struct TileContent((int Id, int Set) Floor, (int Id, int Set) West, (int Id, int Set) North, (int Id, int Set) Object, int Level, int Smoke, int Fire)
    {
        public (int Id, int Set) Part(BattleTilePart part) => part switch
        {
            BattleTilePart.Floor => Floor,
            BattleTilePart.WestWall => West,
            BattleTilePart.NorthWall => North,
            _ => Object,
        };
    }

    private static TileContent ContentOf(BattleMap map, int tile) => new(map.Part(tile, BattleTilePart.Floor), map.Part(tile, BattleTilePart.WestWall),
        map.Part(tile, BattleTilePart.NorthWall), map.Part(tile, BattleTilePart.ObjectPart), map.TerrainLevel(tile), map.Smoke(tile), map.Fire(tile));

    /// <summary>What a side knows of a tile: the discovered parts, whether a unit of it sees the tile, the turn it last explored it.</summary>
    private readonly record struct SideTile(int Discovered, bool Visible, int LastExplored);

    /// <summary>The tiles written since the last call of <see cref="TakeChanged"/> and what each was before its first write.</summary>
    private sealed class Noted<T>(int tiles, Func<int, T> read) where T : struct, IEquatable<T>
    {
        private readonly bool[] _noted = new bool[tiles];
        private readonly T[] _before = new T[tiles];
        private readonly List<int> _tiles = [];

        public void Note(int tile)
        {
            if (_noted[tile]) return;
            _noted[tile] = true;
            _before[tile] = read(tile);
            _tiles.Add(tile);
        }

        /// <summary>The noted tiles that differ from what they were, in the order they were first written; the notes start anew.</summary>
        public List<(int Tile, T Before)> TakeChanged()
        {
            if (_tiles.Count == 0) return [];
            var changed = new List<(int, T)>();
            foreach (var tile in _tiles)
                if (!read(tile).Equals(_before[tile])) changed.Add((tile, _before[tile]));
            Forget();
            return changed;
        }

        public void Forget()
        {
            foreach (var tile in _tiles) _noted[tile] = false;
            _tiles.Clear();
        }
    }

    /// <summary>The notes of one watched command.</summary>
    private sealed class Watching
    {
        public Watching(BattleField field, IReadOnlyCollection<BattleFaction> sides)
        {
            var map = Map = field.Map;
            Content = new(map.TileCount, tile => ContentOf(map, tile));
            Shade = new(map.TileCount, map.Shade);
            Sides = [.. sides.Select(side => (side, new Noted<SideTile>(map.TileCount,
                tile => new SideTile(map.DiscoveredFlags(tile, side), field.SeesTile(side, tile), map.LastExplored(tile, side)))))];
        }

        public BattleMap Map { get; }
        public Noted<TileContent> Content { get; }
        public Noted<int> Shade { get; }
        public IReadOnlyList<(BattleFaction Faction, Noted<SideTile> Tiles)> Sides { get; }

        /// <summary>The tiles whose doors opened or closed: an open UFO door has another black shape.</summary>
        public HashSet<int> Doors { get; } = [];
        public bool Settling { get; set; }

        public void Forget()
        {
            Content.Forget();
            Shade.Forget();
            Doors.Clear();
            foreach (var side in Sides) side.Tiles.Forget();
        }
    }
}
