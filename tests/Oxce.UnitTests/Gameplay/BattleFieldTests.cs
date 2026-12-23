using Oxce.Core.Random;
using Oxce.Formats.Binary;
using Oxce.Formats.Terrain;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Xunit;

namespace Oxce.UnitTests.Gameplay;

/// <summary>
/// The map and sight component without a battle (ADR 0055, Phase 8 branch 3 S2): it works from its stated input, the units' places, and answers through its
/// output. The rules themselves are tested over whole battles (<c>BattleDoorTests</c>, <c>BattleFireTests</c>, <c>BattleLightingTests</c>, <c>BattleSightTests</c>).
/// </summary>
public sealed class BattleFieldTests
{
    private const int Swing = 1, OpenSwing = 2, UfoDoor = 3, Grass = 4, BothDoors = 5;

    private sealed class World : IBattleFieldInput, IBattleFieldOutput
    {
        public List<BattleUnit> All { get; } = [];
        public List<ICampaignEvent> Raised { get; } = [];

        public RuntimeRuleCatalog? Rules => null;
        public BattleOptions Options { get; set; } = BattleOptions.Default;
        public BattleFaction Side { get; set; } = BattleFaction.Player;
        public int Turn => 3;
        public int GlobalShade => 0;
        public bool IsBeforeGame => false;
        public IReadOnlyList<BattleUnit> Units => All;
        public BattleUnit? UnitById(int id) => All.Find(unit => unit.Id == id);
        public IReadOnlyList<BattleItem> Items => [];
        public int ItemLight(BattleItem item) => 0;
        public int HeldLight(BattleUnit unit) => 0;
        public int TotalWeight(BattleItem item) => 0;
        public int VisibilityQuality(BattleUnit viewer, BattleUnit? target, int tile, int distance, int distanceMax, int distanceTargetMax, int smoke, int fire,
            int smokeNear, int fireNear, int quality) => quality;

        public void SetSpotted(BattleUnit unit, BattleFaction faction, bool spotted) => unit.SetSpottedBy(faction, spotted);
        public void CheckForReactivation(BattleUnit unit) { }
        public void Raise(ICampaignEvent battleEvent) => Raised.Add(battleEvent);
        public void SightChanged(BattleFaction side, IReadOnlyCollection<int> tiles, IReadOnlySet<int> known) => Told.Add((side, [.. tiles]));
        public void DarkTerrainChanged(BattleFaction side, IReadOnlyCollection<int> tiles) { }
        public IReadOnlyCollection<int> TellItems() => Filled;
        public int[] Filled { get; set; } = [];
        public List<(BattleFaction Side, int[] Tiles)> Told { get; } = [];
        public void MarkChanged() { }

        public BattleUnit Add(int id, BattlePosition at, int size = 1)
        {
            var unit = new BattleUnit(id, BattleFaction.Player, BattleController.Human(0)) { Position = at, ArmorSize = size };
            All.Add(unit);
            return unit;
        }
    }

    private static (BattleField Field, World World) Create()
    {
        static byte[] Record(params (int Offset, byte Value)[] values)
        {
            var record = new byte[McdTerrainCodec.RecordSize];
            foreach (var (offset, value) in values) record[offset] = value;
            return record;
        }
        var mcd = McdTerrainCodec.Decode(new BinaryDataReader(new[]
        {
            // Floor; a swinging west door that opens into object 2, a north wall; a UFO door in the west wall; grass that burns 5 turns;
            // a west wall that is a UFO door and a swinging one.
            Record(), Record((35, 1), (46, OpenSwing), (53, 1)), Record((53, 2)), Record((30, 1), (53, 1)), Record((45, 10), (57, 4)),
            Record((30, 1), (35, 1), (46, OpenSwing), (53, 1)),
        }.SelectMany(static record => record).ToArray()));
        var set = new BattleMapDataSet("TEST", [.. mcd.Records.Select(static record => new BattleMapData(record))]);
        var world = new World();
        return (new BattleField(new BattleMap(10, 10, 2, [set]), world, world, new BattleChangeCounter()), world);
    }

    private static int Tile(BattleField field, int x, int y, int z = 0) => field.Map.TileIndex(new BattlePosition(x, y, z));

    [Fact]
    public void AUnitsPlaceIsOnEveryTileUnderItUntilItLeaves()
    {
        var (field, world) = Create();
        field.Map.SetPart(Tile(field, 5, 5), BattleTilePart.Floor, 0, 0);
        var tank = world.Add(7, new(4, 4, 0), size: 2);
        field.Occupy(tank);
        foreach (var (x, y) in new[] { (4, 4), (5, 4), (4, 5), (5, 5) }) Assert.Same(tank, field.UnitOnTile(Tile(field, x, y)));
        Assert.Null(field.UnitOnTile(Tile(field, 6, 4)));
        // One of its tiles has a floor.
        Assert.False(tank.HaveNoFloorBelow);

        // Another unit that takes one of the tiles keeps it when the first one leaves; the place itself is the caller's to change.
        var soldier = world.Add(8, new(5, 4, 0));
        field.Occupy(soldier);
        Assert.True(soldier.HaveNoFloorBelow);
        field.Leave(tank);
        Assert.Same(soldier, field.UnitOnTile(Tile(field, 5, 4)));
        foreach (var (x, y) in new[] { (4, 4), (4, 5), (5, 5) }) Assert.Null(field.UnitOnTile(Tile(field, x, y)));
        Assert.Equal(new BattlePosition(4, 4, 0), tank.Position);

        // A unit on no tile has floor, and names no tile.
        field.Leave(soldier);
        soldier.Position = null;
        field.Occupy(soldier);
        Assert.False(soldier.HaveNoFloorBelow);
        Assert.All(Enumerable.Range(0, field.Map.TileCount), tile => Assert.Null(field.UnitOnTile(tile)));
    }

    [Fact]
    public void ATileWithItsFirstItemIsToldWholeOnlyWhereNothingElseShowsIt()
    {
        var (field, world) = Create();
        var (bare, floored, unknown) = (Tile(field, 2, 2), Tile(field, 3, 2), Tile(field, 4, 2));
        field.Map.SetPart(floored, BattleTilePart.Floor, 0, 0);
        foreach (var tile in new[] { bare, floored }) field.Map.SetDiscovered(tile, BattleTilePart.Floor, true);
        field.Watch([BattleFaction.Player]);
        world.Filled = [bare, floored, unknown];
        field.Settle();
        Assert.Equal([bare], Assert.Single(world.Told).Tiles);
    }

    [Fact]
    public void ABigUnitAtTheMapsEdgeNamesOnlyTheTilesOnTheMap()
    {
        var (field, world) = Create();
        var tank = world.Add(7, new(9, 9, 0), size: 2);
        field.Occupy(tank);
        Assert.Equal([Tile(field, 9, 9)], Enumerable.Range(0, field.Map.TileCount).Where(tile => field.UnitOnTile(tile) == tank));
        field.Leave(tank);
        Assert.Null(field.UnitOnTile(Tile(field, 9, 9)));
    }

    [Fact]
    public void ANewMapReadsTheTerrainAsTheOptionsSay()
    {
        var (field, world) = Create();
        world.Options = BattleOptions.Default with { TerrainSquishyness = 3 };
        var map = new BattleMap(10, 10, 2, field.Map.DataSets);
        field.ReplaceMap(map);
        Assert.Same(map, field.Map);
        Assert.Equal(3, map.TerrainSquishyness);
    }

    [Fact]
    public void ANeighbourThatIsAlsoASwingingDoorSwingsUncountedAndTheRunGoesOn()
    {
        // Tile::openDoor asks isDoor before isUfoDoor, and checkAdjacentDoors counts the UFO doors alone.
        var (field, _) = Create();
        foreach (var (y, part) in new[] { (4, UfoDoor), (5, BothDoors), (6, UfoDoor), (7, UfoDoor) })
            field.Map.SetPart(Tile(field, 6, y), BattleTilePart.WestWall, part, 0);
        field.OpenDoor(Tile(field, 6, 4), BattleTilePart.WestWall);
        Assert.Equal((2, new BattlePosition(6, 5, 0)), field.OpenAdjacentDoors(new(6, 4, 0), BattleTilePart.WestWall));
        var both = Tile(field, 6, 5);
        Assert.Equal(((-1, -1), (OpenSwing, 0)), (field.Map.Part(both, BattleTilePart.WestWall), field.Map.Part(both, BattleTilePart.NorthWall)));
        Assert.True(field.Map.IsUfoDoorOpen(Tile(field, 6, 6), BattleTilePart.WestWall));
        Assert.True(field.Map.IsUfoDoorOpen(Tile(field, 6, 7), BattleTilePart.WestWall));
    }

    [Fact]
    public void ADoorIsAskedWithoutAChangeAndThenOpened()
    {
        var (field, world) = Create();
        var (swing, ufo) = (Tile(field, 3, 3), Tile(field, 6, 6));
        field.Map.SetPart(swing, BattleTilePart.WestWall, Swing, 0);
        field.Map.SetPart(ufo, BattleTilePart.WestWall, UfoDoor, 0);
        field.Map.SetPart(Tile(field, 6, 7), BattleTilePart.WestWall, UfoDoor, 0);
        var soldier = world.Add(7, new(2, 3, 0));
        var tank = world.Add(8, new(0, 0, 0), size: 2);

        Assert.Equal(BattleDoorAnswer.None, field.AskDoor(swing, BattleTilePart.NorthWall, soldier, canPay: true));
        Assert.Equal(BattleDoorAnswer.None, field.AskDoor(swing, BattleTilePart.WestWall, tank, canPay: false));
        Assert.Equal(BattleDoorAnswer.NotEnoughTimeUnits, field.AskDoor(swing, BattleTilePart.WestWall, soldier, canPay: false));
        Assert.Equal(BattleDoorAnswer.Opens, field.AskDoor(swing, BattleTilePart.WestWall, soldier, canPay: true));
        Assert.Equal(BattleDoorAnswer.NotEnoughTimeUnits, field.AskDoor(ufo, BattleTilePart.WestWall, soldier, canPay: false));
        Assert.Equal(BattleDoorAnswer.UfoDoorOpens, field.AskDoor(ufo, BattleTilePart.WestWall, tank, canPay: true));
        Assert.Equal((Swing, 0), field.Map.Part(swing, BattleTilePart.WestWall));
        Assert.False(field.Map.IsUfoDoorOpen(ufo, BattleTilePart.WestWall));

        // A swinging door moves to the part of its alternative object; a UFO door gets its frame, and its neighbours with it.
        field.OpenDoor(swing, BattleTilePart.WestWall);
        Assert.Equal(((-1, -1), (OpenSwing, 0)), (field.Map.Part(swing, BattleTilePart.WestWall), field.Map.Part(swing, BattleTilePart.NorthWall)));
        field.OpenDoor(ufo, BattleTilePart.WestWall);
        Assert.Equal((1, new BattlePosition(6, 6, 0)), field.OpenAdjacentDoors(new(6, 6, 0), BattleTilePart.WestWall));
        Assert.Equal(BattleDoorAnswer.None, field.AskDoor(ufo, BattleTilePart.WestWall, soldier, canPay: true));
        Assert.Equal(2, field.CloseUfoDoors());
        Assert.False(field.Map.IsUfoDoorOpen(ufo, BattleTilePart.WestWall));
    }

    [Fact]
    public void AFireIsRaisedThroughTheOutputOnce()
    {
        var (field, world) = Create();
        var tile = Tile(field, 2, 2);
        field.Map.SetPart(tile, BattleTilePart.Floor, Grass, 0);
        field.Ignite(tile, 1000, new SplitMix64RandomSource(1));
        field.Ignite(tile, 1000, new SplitMix64RandomSource(1));
        field.SetAlight(tile, 2);
        Assert.Equal([new TileIgnited(new(2, 2, 0), 5)], world.Raised);
        Assert.Equal(2, field.Map.Fire(tile));
    }

    [Fact]
    public void AWatchedFieldTellsWhatDiffersOnceAndInTheOrderOfTheMapsEvents()
    {
        var (field, world) = Create();
        var (door, grass, still) = (Tile(field, 3, 3), Tile(field, 2, 2), Tile(field, 7, 7));
        field.Map.SetPart(door, BattleTilePart.WestWall, Swing, 0);
        field.Map.SetPart(grass, BattleTilePart.Floor, Grass, 0);
        // Not watched: nothing is told.
        field.SetSmoke(still, 3);
        field.OpenDoor(door, BattleTilePart.WestWall);
        field.Settle();
        Assert.Empty(world.Raised);
        Assert.Empty(world.Told);

        field.Map.SetPart(door, BattleTilePart.WestWall, Swing, 0);
        field.Map.SetPart(door, BattleTilePart.NorthWall, -1, -1);
        field.Watch([BattleFaction.Player]);
        field.SetSmoke(still, 9);
        field.SetSmoke(still, 3);
        field.SetSmoke(grass, 2);
        field.SetSmoke(grass, 4);
        field.SetFire(grass, 1);
        field.DestroyPart(grass, BattleTilePart.Floor, -1);
        field.OpenDoor(door, BattleTilePart.WestWall);
        Assert.Equal([new TileDoorChanged(new(3, 3, 0), BattleTilePart.WestWall, true, true)], world.Raised);
        field.Settle();
        // The grass burned away to scorched earth (the first set's object 1); the tile written back to what it was is not told.
        Assert.Equal(
        [
            new TilePartChanged(new(2, 2, 0), BattleTilePart.Floor, new BattleTilePartView(BattleTilePart.Floor, "TEST", 1)), new TileSmokeChanged(new(2, 2, 0), 4, 1),
        ], world.Raised.Skip(1).Take(2));
        Assert.Equal(3, world.Raised.Count(static raised => raised is TilePartChanged));
        field.Settle();
        Assert.Equal(5, world.Raised.Count);

        // What was noted before the sink was emptied is dropped, and so is what a finished command left.
        field.SetSmoke(still, 5);
        field.ForgetNoted();
        field.Settle();
        field.SetSmoke(still, 6);
        field.Unwatch();
        field.Settle();
        field.Watch([BattleFaction.Player]);
        field.Settle();
        Assert.Equal(5, world.Raised.Count);
    }

    [Fact]
    public void AWatchedSideIsToldTheTilesItsUnitsSeeAndNoLongerSee()
    {
        var (field, world) = Create();
        // (Another side than X-COM's, whose count grows by two for each tile seen and falls by one, as the reference's does.)
        var alien = new BattleUnit(7, BattleFaction.Hostile, BattleController.Human(1)) { Position = new(2, 2, 0), ArmorSize = 1 };
        world.All.Add(alien);
        var (tile, east, south) = (Tile(field, 4, 4), Tile(field, 5, 4), Tile(field, 4, 5));
        field.Map.SetPart(tile, BattleTilePart.Floor, 0, 0);
        field.Watch([BattleFaction.Hostile]);
        field.Reveal(alien, tile);
        field.Settle();
        // The walls on the east and the south belong to the tiles beside it.
        Assert.Equal([tile, east, south], Assert.Single(world.Told).Tiles);
        Assert.True(field.Map.IsDiscovered(east, BattleTilePart.WestWall, BattleFaction.Hostile) && field.Map.IsDiscovered(south, BattleTilePart.NorthWall, BattleFaction.Hostile));
        Assert.False(field.Map.IsDiscovered(east, BattleTilePart.Floor, BattleFaction.Hostile));
        // Cleared and seen again: nothing changed for the side.
        field.ClearVisibleTiles(alien);
        field.Reveal(alien, tile);
        field.Settle();
        Assert.Empty(world.Told[^1].Tiles);
        field.ClearVisibleTiles(alien);
        field.Settle();
        Assert.Equal([tile], world.Told[^1].Tiles);
    }

    [Fact]
    public void ASeenTileIsExploredOnTheTurnOfItsUnitsSideOnly()
    {
        var (field, world) = Create();
        var soldier = world.Add(7, new(2, 2, 0));
        var (first, second) = (Tile(field, 4, 4), Tile(field, 5, 5));
        Assert.True(field.AddToVisibleTiles(soldier, first));
        Assert.False(field.AddToVisibleTiles(soldier, first));
        world.Side = BattleFaction.Hostile;
        Assert.True(field.AddToVisibleTiles(soldier, second));
        Assert.Equal((3, 0), (field.Map.LastExplored(first, BattleFaction.Player), field.Map.LastExplored(second, BattleFaction.Player)));
        Assert.Equal((1, 1), (field.Map.Visibility(first), field.Map.Visibility(second)));
        // What the unit forgets, its side sees no more; the tile stays explored.
        field.ClearVisibleTiles(soldier);
        Assert.Empty(soldier.VisibleTiles);
        Assert.Equal((0, 0, 3), (field.Map.Visibility(first), field.Map.Visibility(second), field.Map.LastExplored(first, BattleFaction.Player)));
    }
}
