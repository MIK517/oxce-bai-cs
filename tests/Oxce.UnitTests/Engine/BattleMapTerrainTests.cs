using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.FixtureSupport;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Rendering;
using Oxce.TestSupport;
using Oxce.UnitTests.Mods;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>
/// The terrain drawn by the map widget (<c>Map::drawTerrain</c>, <c>Tile::animate</c>; Phase 8 branch 3 S11), over a small terrain made here: each expected frame is the list of sprites that the reference draws,
/// in its order. <c>PrivateBattleMapTests</c> compares whole real battles with the reference's own drawing.
/// </summary>
[Collection(AllocationMeasurement.Name)]
public sealed partial class BattleMapTerrainTests
{
    private const byte Background = 77;

    // The objects of the data set ROOM, in its order; the numbers of their sprites are the frames' of its PCK.
    private const int Floor = 0, West = 1, North = 2, Back = 3, Front = 4, Moving = 5, SlidingDoor = 6, CraftDoor = 7, SwingingDoor = 8, Raised = 9, Lowered = 10, Patched = 11, Bare = 12;

    private const int FirstStep = 6;
    private const int SpriteCount = FirstStep + 8;

    private static readonly Lazy<BattleSprites> Sprites = new(static () =>
    {
        using var fixture = new TemporaryModFixture("""
            fontName: Font.dat
            armors:
              - {type: BLOCK, spriteSheet: BLOCK.PCK, drawingRoutine: 3}
            items:
              - {type: STR_LIGHT, floorSprite: 1}
              - {type: STR_HEAVY, floorSprite: 2}
              - {type: STR_NONE_SHOWN, floorSprite: -1}
              - {type: STR_MISSING, floorSprite: 9}
            extraSprites:
              - {type: Pathfinding, width: 768, height: 40, subX: 32, subY: 40, files: {0: path.png}}
              - {type: Projectiles, width: 210, height: 3, subX: 3, subY: 3, files: {0: bullets.png}}
            MCDPatches:
              - type: ROOM
                data:
                  - {MCDIndex: 11, bigWall: 9, specialType: 1}
              - type: SHORT
                data:
                  - {MCDIndex: 1, bigWall: 9}
            """);
        var root = Path.Combine(fixture.Root, "fixture");
        Write("TERRAIN/BLANKS", 1, 0);
        Write("TERRAIN/ROOM", SpriteCount, 0);
        Write("TERRAIN/SHORT", 1, 0);
        Write("UFOGRAPH/CURSOR", 17, 3);
        Write("UFOGRAPH/SMOKE", 24, 5);
        Write("UFOGRAPH/HIT", 12, 1);
        Write("UFOGRAPH/X1", 8, 2);
        Write("UNITS/FLOOROB", 3, 9);
        Write("UNITS/BLOCK", 64, 7);
        // Each arrow has a pixel of its own.
        var arrows = new IndexedSurface(24 * 32, 40);
        for (var frame = 0; frame < 24; frame++) arrows.SetPixel(frame * 32 + 1 + frame, 12, (byte)(frame % 12 * 16 + 5));
        File.WriteAllBytes(Path.Combine(root, "path.png"), ScreenHarness.EncodePng(arrows, new ScreenHarness().Compositor.Palette));
        var bullets = new IndexedSurface(210, 3);
        for (var frame = 0; frame < 70; frame++) (bullets.Pixels[frame * 3], bullets.Pixels[210 + frame * 3 + 1]) = ((byte)(20 + frame), (byte)(120 + frame));
        File.WriteAllBytes(Path.Combine(root, "bullets.png"), ScreenHarness.EncodePng(bullets, new ScreenHarness().Compositor.Palette));
        // Colours that the vapour's tints change into others.
        fixture.SetResourceConfig("vapour.rul", "transparencyLUTs: [{colors: [[4, 0, 1, 12], [0, 5, 0, 14]]}]\n");
        var palettes = RuntimePresentationContentTests.PalettesDat();
        var random = new Random(5);
        for (var index = 0; index < palettes.Length; index++) palettes[index] = (byte)random.Next(64);
        Directory.CreateDirectory(Path.Combine(root, "GEODATA"));
        File.WriteAllBytes(Path.Combine(root, "GEODATA", "PALETTES.DAT"), palettes);
        byte[][] records =
        [
            Record(0), Record(1), Record(2), Record(3), Record(4, (33, 6)), Record(-1), Record(-1, (30, 1)), Record(-1, (30, 1), (59, 1)), Record(5, (35, 1)),
            Record(0, (49, 2)), Record(0, (49, 254)), Record(3, (33, 7)), Record(SpriteCount),
        ];
        File.WriteAllBytes(Path.Combine(root, "TERRAIN", "ROOM.MCD"), [.. records.SelectMany(static record => record)]);
        File.WriteAllBytes(Path.Combine(root, "TERRAIN", "SHORT.MCD"), Record(0));
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content;
        var sprites = new BattleSprites(content.Presentation, content.BattleLook, hairBleach: true);
        // Read while the files are there.
        foreach (var name in new[] { "BLANKS.PCK", "CURSOR.PCK", "SMOKE.PCK", "HIT.PCK", "X1.PCK", "FLOOROB.PCK", "BLOCK.PCK", "Pathfinding", "Projectiles" }) sprites.Set(name).Frame(0);
        Assert.NotNull(sprites.Transparencies(0));
        for (var index = 0; index < records.Length; index++) sprites.TerrainObject("ROOM", index);
        Assert.Equal("MCD SHORT has no object 1", Assert.Throws<InvalidDataException>(() => sprites.TerrainObject("SHORT", 0)).Message);
        return sprites;

        void Write(string name, int count, int seed)
        {
            var path = Path.Combine(root, name + ".PCK");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var data = new List<byte>();
            for (var frame = 0; frame < count; frame++)
            {
                // Two pixels of its own, one in each half, and one that every sprite has, whose colour is the last one's drawn.
                data.Add(0);
                var at = 0;
                foreach (var position in (int[])[(8 + seed) * 32 + frame % 16, 20 * 32 + 20, (21 + seed + frame / 16) * 32 + 16 + frame % 16])
                {
                    for (var skip = position - at; skip > 0; skip -= 255) data.AddRange([254, (byte)Math.Min(skip, 255)]);
                    data.Add((byte)(((frame + seed) % 15 + 1) * 16 + 1 + frame % 3));
                    at = position + 1;
                }
                data.Add(255);
            }
            File.WriteAllBytes(path, [.. data]);
            var tab = new byte[count * 2];
            Array.Fill(tab, (byte)1);
            File.WriteAllBytes(Path.ChangeExtension(path, ".TAB"), tab);
        }
    });

    /// <summary>An MCD record that shows one sprite, or with -1 the eight steps.</summary>
    private static byte[] Record(int sprite, params (int Offset, byte Value)[] fields)
    {
        var record = new byte[62];
        for (var step = 0; step < 8; step++) record[step] = (byte)(sprite < 0 ? FirstStep + step : sprite);
        foreach (var (offset, value) in fields) record[offset] = value;
        return record;
    }

    private readonly record struct Blit(IndexedSurface Sprite, int Shade = 0, int Y = 0, bool Half = false, int Color = 0, BattlePosition At = default);

    private static Blit Terrain(int sprite, int shade = 0, int y = 0, bool half = false, int color = 0, BattlePosition at = default) => new(Sprites.Value.Terrain("ROOM").Frame(sprite)!, shade, y, half, color, at);

    private static Blit Of(string set, int frame, int shade = 0, int y = 0, int color = 0, BattlePosition at = default) => new(Sprites.Value.Set(set).Frame(frame)!, shade, y, false, color, at);

    private static BattleTilePartView Part(BattleTilePart part, int index, bool open = false, int? behind = null) => new(part, "ROOM", index, open, behind);

    private static BattleTileView Tile(BattlePosition at, int shade, params BattleTilePartView[] parts) => new(at, parts, 0, 0, [], null, shade) { FloorKnown = true };

    private static BattlePresentationModel Model(BattleTileView[] tiles, BattleDarkTerrain? dark = null, int depth = 0, BattleUnitView[]? units = null, int turn = 3) =>
        new(BattleViewer.LocalPlayer, new BattleOverview("STR_MISSION", "STR_DEPLOYMENT", 4, 4, 2, turn, BattleFaction.Player, 0, 0, units ?? []) { Depth = depth, MapBackgroundColor = Background },
            [new BattleLevelView(0, 4, 4, 2, tiles, 0)], [], dark);

    /// <summary>The black shapes on the map of <see cref="Model"/>, with nothing where none is given.</summary>
    private static BattleDarkTerrain Dark(BattleDarkPart[]? parts = null, BattleDarkItem[]? items = null, BattleTileSight[]? sight = null) => new(["ROOM"],
        parts ?? Enumerable.Repeat(BattleDarkPart.None, 32 * 4).ToArray(), items ?? Enumerable.Repeat(BattleDarkItem.None, 32).ToArray(), sight ?? new BattleTileSight[32]);

    private static Map NewMap(BattlePresentationModel model, ScreenHarness? harness = null)
    {
        var map = new Map((harness ?? new ScreenHarness()).Context, Sprites.Value, new PlainBattleScripts(), model, false, 320, 200);
        map.Init();
        map.SetCursorType(CursorType.None);
        map.Camera.CenterOnPosition(new(1, 1, 0));
        return map;
    }

    private static Map NewMap(params BattleTileView[] tiles) => NewMap(Model(tiles));

    private static void AssertDraws(Map map, params Blit[] blits)
    {
        var expected = new IndexedSurface(map.Width, map.Height);
        expected.Clear(Background);
        foreach (var blit in blits)
        {
            var (x, y) = map.Camera.ConvertMapToScreen(blit.At);
            expected.BlitShaded(blit.Sprite, x + map.Camera.MapOffset.X, y + map.Camera.MapOffset.Y + blit.Y, blit.Shade, blit.Half, blit.Color - 1);
        }
        map.Invalidate();
        map.Draw();
        var actual = map.Buffer!;
        for (var y = 0; y < map.Height; y++)
            for (var x = 0; x < map.Width; x++)
                if (expected.GetPixel(x, y) != actual.GetPixel(x, y)) Assert.Fail($"({x}, {y}): expected {expected.GetPixel(x, y)}, drawn {actual.GetPixel(x, y)}");
    }

    [Fact]
    public void ATileIsDrawnFromItsFloorToTheFrontOfTheCursor()
    {
        var at = new BattlePosition(1, 1, 0);
        var tile = Tile(at, 3, Part(BattleTilePart.Floor, Floor), Part(BattleTilePart.WestWall, West), Part(BattleTilePart.NorthWall, North), Part(BattleTilePart.ObjectPart, Back)) with
        {
            Items = [new(1, "STR_LIGHT"), new(2, "STR_HEAVY", Top: true)],
            Smoke = 1,
            TerrainLevel = -4,
        };
        var map = NewMap(tile);
        map.SetCursorType(CursorType.Normal);
        PointAt(map, at);
        // The north wall's left half is the west wall's.
        Blit[] behind = [Terrain(0, 3, at: at), Of("CURSOR.PCK", 0, at: at), Terrain(1, 3, at: at), Terrain(2, 3, half: true, at: at)];
        var smoke = Of("SMOKE.PCK", 8 + tile.AnimationOffset, 3, at: at);
        AssertDraws(map, [.. behind, Terrain(3, 3, at: at), Of("FLOOROB.PCK", 2, 3, -4, at: at), smoke, Of("CURSOR.PCK", 3, at: at)]);

        // The item lies before the object, where they overlap.
        AssertDraws(NewMap(tile with { Parts = [tile.Parts[3]], Smoke = 0, TerrainLevel = 0 }), Terrain(3, 3, at: at), Of("FLOOROB.PCK", 2, 3, at: at));

        // A wall on the tile's east or south is drawn after what stands on the tile; without a west wall the north one is whole.
        map = NewMap(tile with { Parts = [tile.Parts[0], tile.Parts[2], Part(BattleTilePart.ObjectPart, Front)] });
        AssertDraws(map, Terrain(0, 3, at: at), Terrain(2, 3, at: at), Of("FLOOROB.PCK", 2, 3, -4, at: at), smoke, Terrain(4, 3, at: at));
        // A west wall without a sprite now leaves the north one whole as well.
        map = NewMap(tile with { Parts = [Part(BattleTilePart.WestWall, Bare), tile.Parts[2]], Items = [], Smoke = 0 });
        AssertDraws(map, Terrain(2, 3, at: at));
    }

    [Fact]
    public void TheObjectsRecordAndItsPatchSayHowItIsDrawn()
    {
        var at = new BattlePosition(1, 1, 0);
        AssertDraws(NewMap(Tile(at, 0, Part(BattleTilePart.Floor, Raised))), Terrain(0, 0, -2, at: at));
        // The offset is a signed byte.
        AssertDraws(NewMap(Tile(at, 0, Part(BattleTilePart.Floor, Lowered))), Terrain(0, 0, 2, at: at));
        var look = Sprites.Value.TerrainObject("ROOM", Patched).Look;
        Assert.Equal((9, true, true), (look.BigWall, look.IsBackObject, look.OpensAtOnce));
        for (var wall = 0; wall < 12; wall++) Assert.Equal(wall is < 6 or 9, (look with { BigWall = wall }).IsBackObject);
        Assert.Throws<ArgumentOutOfRangeException>(() => Sprites.Value.TerrainObject("ROOM", 13));
    }

    [Fact]
    public void AnItemIsDrawnWithItsFloorSprite()
    {
        var at = new BattlePosition(1, 1, 0);
        AssertDraws(NewMap(Tile(at, 2) with { Items = [new(1, "STR_NONE_SHOWN", Top: true)] }));
        var missing = NewMap(Tile(at, 2) with { Items = [new(1, "STR_MISSING", Top: true)] });
        missing.Invalidate();
        Assert.Equal("Image missing in 'FLOOROB.PCK' for item 'STR_MISSING'", Assert.Throws<InvalidOperationException>(missing.Draw).Message);
    }

    [Fact]
    public void WhatTheSideDoesNotKnowIsBlack()
    {
        // The wall of the second tile and the door of the third are known, their floors are not.
        BattlePosition dark = new(0, 0, 0), wall = new(1, 0, 0), door = new(2, 0, 0), known = new(3, 0, 0);
        var parts = Enumerable.Repeat(BattleDarkPart.None, 4 * 4 * 2 * 4).ToArray();
        (parts[0], parts[3]) = (new(0, false, Floor), new(0, false, Front));
        (parts[4], parts[5], parts[6]) = (new(0, false, Floor), new(0, false, West), new(0, false, North));
        (parts[8], parts[9]) = (new(0, false, Floor), new(0, false, SwingingDoor));
        // What the view says of a known floor counts, not what was dark once.
        parts[12] = new(0, false, Floor);
        var map = NewMap(Model([
            Tile(wall, 4, Part(BattleTilePart.WestWall, West)) with { FloorKnown = false }, Tile(door, 4, Part(BattleTilePart.WestWall, SwingingDoor, behind: 9)) with { FloorKnown = false },
            Tile(known, 4, Part(BattleTilePart.ObjectPart, Back))], Dark(parts)));
        AssertDraws(map, Terrain(0, 16, at: dark), Terrain(4, 16, at: dark), Terrain(0, 16, at: wall), Terrain(1, 16, at: wall), Terrain(2, 16, half: true, at: wall),
            Terrain(0, 16, at: door), Terrain(5, 4, at: door), Terrain(3, 4, at: known));

        // The next view knows more.
        var now = Model([Tile(dark, 1, Part(BattleTilePart.Floor, Floor))], Dark());
        map.Model.Take(now);
        AssertDraws(map, Terrain(0, 1, at: dark));
    }

    [Fact]
    public void ABlackShapeGoesOnceTheSideKnowsWhatIsThere()
    {
        BattlePosition walled = new(1, 1, 0), bare = new(3, 1, 0);
        var parts = Enumerable.Repeat(BattleDarkPart.None, 4 * 4 * 2 * 4).ToArray();
        foreach (var at in new[] { walled, bare })
            for (var part = 0; part < 3; part++) parts[(at.Y * 4 + at.X) * 4 + part] = new(0, false, part);
        // The shape of the known wall is there too: a side may come to know it after it was told the shapes.
        var map = NewMap(Model([Tile(walled, 4, Part(BattleTilePart.WestWall, West)) with { FloorKnown = false, KnownWalls = BattleKnownWalls.West }], Dark(parts)));
        Blit[] others = [Terrain(0, 16, at: bare), Terrain(1, 16, at: bare), Terrain(2, 16, half: true, at: bare)];
        AssertDraws(map, [Terrain(0, 16, at: walled), Terrain(1, 16, at: walled), Terrain(2, 16, half: true, at: walled), .. others]);

        // The wall is destroyed, and the side is told.
        map.Model.Apply(new TilePartChanged(walled, BattleTilePart.WestWall, null));
        AssertDraws(map, [Terrain(0, 16, at: walled), Terrain(2, 16, at: walled), .. others]);

        // The side finds a wall's place empty, then the whole tile.
        Discover(new(false, false, 0, BattleKnownWalls.West));
        AssertDraws(map, Terrain(0, 16, at: walled), Terrain(2, 16, at: walled), Terrain(0, 16, at: bare), Terrain(2, 16, at: bare));
        Discover(new(false, false, 0, BattleKnownWalls.West | BattleKnownWalls.North));
        AssertDraws(map, Terrain(0, 16, at: walled), Terrain(2, 16, at: walled), Terrain(0, 16, at: bare));
        Discover(new(true, true, 3));
        AssertDraws(map, Terrain(0, 16, at: walled), Terrain(2, 16, at: walled));

        void Discover(BattleTileSight sight) => map.Model.Apply(new BattleSightChanged(BattleFaction.Player, [], [], []) { BareTiles = [new(bare, sight)] });
    }

    [Fact]
    public void AnItemOnAnUnknownFloorIsABlackShape()
    {
        BattlePosition at = new(1, 1, 0);
        var parts = Enumerable.Repeat(BattleDarkPart.None, 4 * 4 * 2 * 4).ToArray();
        (parts[5 * 4], parts[5 * 4 + 3]) = (new(0, false, Floor), new(0, false, Back));
        var items = Enumerable.Repeat(BattleDarkItem.None, 32).ToArray();
        items[5] = new(2, -4);
        // The fog of the tile before does not colour it, and it lies before the object.
        var map = NewMap(Model([], Dark(parts, items)));
        AssertDraws(map, Terrain(0, 16, at: at), Terrain(3, 16, at: at), Of("FLOOROB.PCK", 2, 16, -4, at: at));
        // A wall that the side knows there changes nothing.
        var wall = Tile(at, 3, Part(BattleTilePart.NorthWall, North)) with { FloorKnown = false, KnownWalls = BattleKnownWalls.North };
        map.Model.Apply(new BattleSightChanged(BattleFaction.Player, [wall], [], []));
        AssertDraws(map, Terrain(0, 16, at: at), Terrain(2, 16, at: at), Terrain(3, 16, at: at), Of("FLOOROB.PCK", 2, 16, -4, at: at));
        // With the floor the side is shown the items themselves.
        map.Model.Apply(new BattleSightChanged(BattleFaction.Player, [Tile(at, 3, Part(BattleTilePart.Floor, Floor))], [], []));
        AssertDraws(map, Terrain(0, 3, at: at));
        items[5] = new(9, 0);
        map = NewMap(Model([], Dark(parts, items)));
        map.Invalidate();
        Assert.Equal("Image 9 missing in 'FLOOROB.PCK'", Assert.Throws<InvalidOperationException>(map.Draw).Message);
    }

    [Theory]
    [InlineData(12, 3, 8)]
    [InlineData(6, 3, 6)]
    [InlineData(12, null, 12)]
    [InlineData(12, 11, 12)]
    public void ADoorHasSomeOfTheLightBehindIt(int shade, int? behind, int expected)
    {
        var at = new BattlePosition(1, 1, 0);
        foreach (var door in new[] { SwingingDoor, SlidingDoor })
        {
            var sprite = door == SwingingDoor ? 5 : FirstStep;
            AssertDraws(NewMap(Tile(at, shade, Part(BattleTilePart.NorthWall, door, behind: behind))), Terrain(sprite, expected, at: at));
        }
        AssertDraws(NewMap(Tile(at, shade, Part(BattleTilePart.NorthWall, North, behind: behind))), Terrain(2, shade, at: at));
    }

    [Theory]
    // Seen now and in this turn; seen before in this turn; seen in an earlier one.
    [InlineData(1, true, 3, false)]
    [InlineData(1, false, 3, false)]
    [InlineData(1, true, 2, true)]
    [InlineData(2, true, 2, false)]
    [InlineData(2, false, 3, true)]
    public void TheFogOfWarDarkensAndColoursWhatTheSideDoesNotSee(int option, bool visible, int explored, bool fogged)
    {
        var harness = new ScreenHarness();
        (harness.Context.Ui.BattleFogOfWar, harness.Context.Ui.BattleFogOfWarColor) = (option, 5);
        var at = new BattlePosition(1, 1, 0);
        var tile = Tile(at, 3, Part(BattleTilePart.Floor, Floor), Part(BattleTilePart.WestWall, West)) with { Visible = visible, LastExplored = explored, Items = [new(1, "STR_LIGHT", Top: true)], Smoke = 1 };
        var (shade, color) = fogged ? (7, 5) : (3, 0);
        // The item keeps its colour.
        AssertDraws(NewMap(Model([tile]), harness), Terrain(0, shade, color: color, at: at), Terrain(1, shade, color: color, at: at), Of("FLOOROB.PCK", 1, shade, at: at),
            Of("SMOKE.PCK", 8 + tile.AnimationOffset, shade, color: color, at: at));
        // No darker than 15, but a wall is.
        if (fogged)
            foreach (var (wall, index) in new[] { (BattleTilePart.WestWall, West), (BattleTilePart.NorthWall, North) })
                AssertDraws(NewMap(Model([tile with { Shade = 4, Items = [], Smoke = 0, Parts = [Part(wall, index)] }]), harness), Terrain(index, 8, color: 5, at: at));
    }

    [Fact]
    public void TheFogsColourPassesToTheShadeOfTheNextTile()
    {
        // Map::reShade is asked before the colour is set back, so a dark tile after a fogged one is lit as with the night vision (8 at most).
        var harness = new ScreenHarness();
        (harness.Context.Ui.BattleFogOfWar, harness.Context.Ui.BattleFogOfWarColor) = (2, 5);
        BattlePosition fogged = new(0, 0, 0), empty = new(1, 0, 0), next = new(2, 0, 0), last = new(3, 0, 0);
        var tiles = new[]
        {
            Tile(fogged, 12, Part(BattleTilePart.Floor, Floor)), Tile(empty, 12, Part(BattleTilePart.Floor, Floor)) with { Visible = true },
            Tile(next, 12, Part(BattleTilePart.Floor, Floor)) with { Visible = true }, Tile(last, 12, Part(BattleTilePart.Floor, Floor)),
        };
        AssertDraws(NewMap(Model(tiles), harness), Terrain(0, 15, color: 5, at: fogged), Terrain(0, 8, at: empty), Terrain(0, 12, at: next), Terrain(0, 15, color: 5, at: last));
        // A tile with nothing to show passes it on if the side knows it and does not see it, and ends it otherwise.
        foreach (var (known, visible, shade) in new[] { (true, false, 8), (true, true, 12), (false, false, 12) })
        {
            var sight = new BattleTileSight[32];
            (sight[0], sight[1]) = (new(true, false, 1), new(known, visible, 1));
            AssertDraws(NewMap(Model([tiles[2]], Dark(sight: sight)), harness), Terrain(0, shade, at: next));
            // The side is told when that changes.
            var map = NewMap(Model([tiles[2]], Dark(sight: [new(true, false, 1), .. new BattleTileSight[31]])), harness);
            map.Model.Apply(new BattleSightChanged(BattleFaction.Player, [], [], []) { BareTiles = [new(empty, new(true, false, 1))] });
            AssertDraws(map, Terrain(0, 8, at: next));
            map.Model.Apply(new BattleSightChanged(BattleFaction.Player, [], [], []) { BareTiles = [new(empty, sight[1])] });
            AssertDraws(map, Terrain(0, shade, at: next));
        }
        // The walls of a fogged tile are shaded with the fog's own colour set.
        var walled = NewMap(Model([Tile(fogged, 12, Part(BattleTilePart.Floor, Floor), Part(BattleTilePart.WestWall, West))]), harness);
        AssertDraws(walled, Terrain(0, 15, color: 5, at: fogged), Terrain(1, 12, color: 5, at: fogged));
        Assert.Equal(0, walled.NightVisionColor);
    }

    [Fact]
    public void TheNightVisionLightsWhatIsNearTheSidesUnitsAndTheRestALittle()
    {
        BattlePosition near = new(1, 1, 0), bright = new(2, 1, 0), far = new(3, 3, 0);
        var units = new[]
        {
            new BattleUnitView(1, BattleFaction.Player, new(0, 0, 1)) { DarkViewDistance = 2 }, new BattleUnitView(2, BattleFaction.Hostile, new(3, 3, 0)),
            new BattleUnitView(3, BattleFaction.Player, null) { DarkViewDistance = 30 },
        };
        var tiles = new[] { Tile(near, 14, Part(BattleTilePart.Floor, Floor)), Tile(bright, 4, Part(BattleTilePart.Floor, Floor)), Tile(far, 14, Part(BattleTilePart.Floor, Floor)) };
        var map = NewMap(Model(tiles, units: units));
        (map.NightVisionColor, map.NightVisionFade) = (7, 5);
        AssertDraws(map, Terrain(0, 5, color: 7, at: near), Terrain(0, 4, color: 7, at: bright), Terrain(0, 8, color: 7, at: far));
        map.NightVisionFade = 16;
        AssertDraws(map, Terrain(0, 14, color: 7, at: near), Terrain(0, 4, color: 7, at: bright), Terrain(0, 8, color: 7, at: far));
        Assert.Equal(7, map.NightVisionColor);
        // Map::reShade asks for the debug vision first, one above 0: a save may have any number.
        map.Model.Screen = new BattleScreenState(0, DebugVision: -1);
        AssertDraws(map, Terrain(0, 14, color: 7, at: near), Terrain(0, 4, color: 7, at: bright), Terrain(0, 8, color: 7, at: far));
        map.Model.Screen = new BattleScreenState(0, DebugVision: 1);
        AssertDraws(map, Terrain(0, 7, color: 7, at: near), Terrain(0, 2, color: 7, at: bright), Terrain(0, 7, color: 7, at: far));
        map.Model.Screen = new BattleScreenState(0, DebugVision: 2);
        AssertDraws(map, Terrain(0, 0, color: 7, at: near), Terrain(0, 0, color: 7, at: bright), Terrain(0, 0, color: 7, at: far));
    }

    [Fact]
    public void WhatStoppedAShotPulsesForTwoAndAHalfSeconds()
    {
        var now = 1000L;
        var harness = new ScreenHarness();
        harness.Context.Clock = () => now;
        var at = new BattlePosition(1, 1, 0);
        var map = NewMap(Model([Tile(at, 9, Part(BattleTilePart.Floor, Floor), Part(BattleTilePart.WestWall, West))]), harness);
        map.MarkObstacles([new(at, BattleTilePart.WestWall), new(new(-1, 0, 0), BattleTilePart.Floor), new(new(0, 0, 9), null)]);
        AssertDraws(map, Terrain(0, 9, at: at), Terrain(1, 9, at: at));
        map.EnableObstacles();
        foreach (var shade in new[] { 5, 7, 9, 7, 5, 7, 9, 7, 5 })
        {
            AssertDraws(map, Terrain(0, 9, at: at), Terrain(1, shade, at: at));
            map.Animate(false);
        }
        now += Map.ObstacleInterval - 1;
        map.Think();
        Assert.True(map.ShowsObstacles);
        now++;
        map.Think();
        Assert.False(map.ShowsObstacles);
        // The marks stay until they are taken away.
        map.EnableObstacles();
        AssertDraws(map, Terrain(0, 9, at: at), Terrain(1, 7, at: at));
        map.ResetObstacles();
        Assert.False(map.ShowsObstacles);
        map.EnableObstacles();
        AssertDraws(map, Terrain(0, 9, at: at), Terrain(1, 9, at: at));

        // Under the fog the pulse is four darker, and a bright tile's starts at 2.
        (harness.Context.Ui.BattleFogOfWar, harness.Context.Ui.BattleFogOfWarColor) = (2, 0);
        map = NewMap(Model([Tile(at, 9, Part(BattleTilePart.Floor, Floor))]), harness);
        map.MarkObstacles([new(at, BattleTilePart.Floor)]);
        map.EnableObstacles();
        AssertDraws(map, Terrain(0, 9, at: at));
        harness.Context.Ui.BattleFogOfWar = 0;
        map = NewMap(Model([Tile(at, 0, Part(BattleTilePart.Floor, Floor))]), harness);
        map.MarkObstacles([new(at, BattleTilePart.Floor)]);
        map.EnableObstacles();
        AssertDraws(map, Terrain(0, 0, at: at));
        map.Animate(false);
        AssertDraws(map, Terrain(0, 2, at: at));
        // An obstacle's wall has the tile's shade also while nothing pulses, not the door's.
        map = NewMap(Model([Tile(at, 12, Part(BattleTilePart.WestWall, SwingingDoor, behind: 1))]), harness);
        map.MarkObstacles([new(at, BattleTilePart.WestWall)]);
        AssertDraws(map, Terrain(5, 12, at: at));
    }

    [Fact]
    public void EachPartMovesByItsOwnSteps()
    {
        BattlePosition moving = new(1, 1, 0), closed = new(2, 1, 0), open = new(3, 1, 0), craft = new(1, 2, 0);
        var map = NewMap(Tile(moving, 0, Part(BattleTilePart.Floor, Moving)), Tile(closed, 0, Part(BattleTilePart.WestWall, SlidingDoor)), Tile(open, 0, Part(BattleTilePart.WestWall, SlidingDoor, open: true)),
            Tile(craft, 0, Part(BattleTilePart.NorthWall, CraftDoor)));
        for (var step = 0; step < 10; step++)
        {
            Assert.Equal(step, map.AnimationFrame);
            AssertSteps(step % 8, 0, 7, 0);
            map.Animate(false);
        }
        Assert.False(map.NeedsRedraw);
        map.Animate(true);
        Assert.True(map.NeedsRedraw);

        // A door that opens starts at its second sprite, and stays at the last; a craft's leaves out those between.
        map.Model.Apply(new TileDoorChanged(closed, BattleTilePart.WestWall, true, false));
        map.Model.Apply(new TileDoorChanged(craft, BattleTilePart.NorthWall, true, false));
        map.Model.Apply(new TileDoorChanged(open, BattleTilePart.WestWall, false, false));
        AssertSteps(3, 1, 0, 1);
        foreach (var (door, craftDoor) in new[] { (2, 2), (3, 7), (4, 7), (5, 7), (6, 7), (7, 7), (7, 7) })
        {
            map.Animate(false);
            AssertSteps((map.AnimationFrame) % 8, door, 0, craftDoor);
        }

        void AssertSteps(int floor, int first, int second, int third) => AssertDraws(map, Terrain(FirstStep + floor, at: moving), Terrain(FirstStep + first, at: closed), Terrain(FirstStep + second, at: open),
            Terrain(FirstStep + third, at: craft));
    }

    [Fact]
    public void ADoorThatOpenedUnseenStandsOpenWhenItIsDiscovered()
    {
        var at = new BattlePosition(1, 1, 0);
        foreach (var black in new[] { false, true })
        {
            var parts = Enumerable.Repeat(BattleDarkPart.None, 4 * 4 * 2 * 4).ToArray();
            parts[5 * 4 + 1] = new(0, black, SlidingDoor);
            var map = NewMap(Model([], Dark(parts)));
            AssertDraws(map, Terrain(FirstStep + (black ? 7 : 0), 16, at: at));
            var door = Tile(at, 0, Part(BattleTilePart.WestWall, SlidingDoor, open: true));
            map.Model.Apply(new BattleSightChanged(BattleFaction.Player, [door], [], []));
            AssertDraws(map, Terrain(FirstStep + 7, at: at));
            // What the side sees open afterwards does open.
            map.Model.Apply(new TileDoorChanged(at, BattleTilePart.WestWall, false, false));
            AssertDraws(map, Terrain(FirstStep, at: at));
            map.Model.Apply(new TileDoorChanged(at, BattleTilePart.WestWall, true, false));
            AssertDraws(map, Terrain(FirstStep + 1, at: at));
        }
    }

    [Fact]
    public void AnotherPartGoesOnFromTheStepOfTheOneBefore()
    {
        var at = new BattlePosition(1, 1, 0);
        var map = NewMap(Tile(at, 0, Part(BattleTilePart.Floor, Floor), Part(BattleTilePart.ObjectPart, Back)));
        for (var step = 0; step < 3; step++) map.Animate(false);
        map.Model.Apply(new TilePartChanged(at, BattleTilePart.Floor, Part(BattleTilePart.Floor, Moving)));
        AssertDraws(map, Terrain(FirstStep + 3, at: at), Terrain(3, at: at));
        // While there is none, the step stands still.
        map.Model.Apply(new TilePartChanged(at, BattleTilePart.Floor, null));
        for (var step = 0; step < 2; step++) map.Animate(false);
        AssertDraws(map, Terrain(3, at: at));
        map.Model.Apply(new TilePartChanged(at, BattleTilePart.Floor, Part(BattleTilePart.Floor, Moving)));
        AssertDraws(map, Terrain(FirstStep + 3, at: at), Terrain(3, at: at));
    }

    [Fact]
    public void TheAnimationGoesOnFromTheSavesAndStartsAgainAtItsEnd()
    {
        var overview = new BattleOverview("STR_MISSION", "STR_DEPLOYMENT", 4, 4, 2, 1, BattleFaction.Player, 0, 0, []) { AnimationFrame = 705598 };
        var map = NewMap(new BattlePresentationModel(BattleViewer.LocalPlayer, overview, [], []));
        Assert.Equal(705598, map.AnimationFrame);
        map.Animate(false);
        // The scripts read it as getAnimFrame.
        Assert.Equal((705599, 705599), (map.AnimationFrame, map.Model.Screen.AnimationFrame));
        map.Animate(false);
        Assert.Equal((0, 0), (map.AnimationFrame, map.Model.Screen.AnimationFrame));
    }

    [Fact]
    public void SmokeAndFireHaveFourFrames()
    {
        var at = new BattlePosition(1, 1, 0);
        var smoke = Tile(at, 6) with { Smoke = 15 };
        var fire = smoke with { Fire = 2 };
        var (inSmoke, below, onFire) = (NewMap(smoke), NewMap(Model([smoke], depth: 1)), NewMap(fire));
        for (var step = 0; step < 9; step++)
        {
            AssertDraws(inSmoke, Of("SMOKE.PCK", 8 + 2 + (step / 2 + smoke.AnimationOffset) % 4, 6, at: at));
            AssertDraws(below, Of("SMOKE.PCK", 2 + (step / 2 + smoke.AnimationOffset) % 4, 6, at: at));
            AssertDraws(onFire, Of("SMOKE.PCK", (step / 2 + fire.AnimationOffset) % 4, at: at));
            foreach (var map in new[] { inSmoke, below, onFire }) map.Animate(false);
        }
    }

    [Fact]
    public void TheCursorIsABoxOrACrosshair()
    {
        BattlePosition free = new(1, 1, 0), taken = new(2, 2, 0);
        var map = NewMap(Tile(taken, 0) with { UnitId = 5 });
        map.Model.Apply(new BattleSightChanged(BattleFaction.Player, [], [new BattleUnitView(5, BattleFaction.Hostile, taken)], []));
        map.SetCursorType(CursorType.Normal);
        PointAt(map, free);
        AssertDraws(map, Of("CURSOR.PCK", 0, at: free), Of("CURSOR.PCK", 3, at: free));
        map.MouseOverIcons = true;
        AssertDraws(map);
        map.MouseOverIcons = false;
        PointAt(map, taken);
        for (var step = 0; step < 10; step++)
        {
            map.SetCursorType(CursorType.Throw);
            AssertDraws(map, Of("CURSOR.PCK", step % 2, at: taken), Of("CURSOR.PCK", 3 + step % 2, at: taken), Of("CURSOR.PCK", 15 + step / 4 % 2, at: taken));
            map.SetCursorType(CursorType.Aim);
            AssertDraws(map, Of("CURSOR.PCK", 7 + step / 2 % 4, at: taken));
            map.Animate(false);
        }
        PointAt(map, free);
        AssertDraws(map, Of("CURSOR.PCK", 6, at: free));

        // The big one covers the next tiles to the east and south too.
        map.SetCursorType(CursorType.Normal, 2);
        AssertDraws(map, [.. new[] { free, new(2, 1, 0), new(1, 2, 0), taken }.SelectMany(static at => new[] { Of("CURSOR.PCK", 0, at: at), Of("CURSOR.PCK", 3, at: at) })]);
        // Above the level shown there is none.
        map.SetCursorType(CursorType.Aim);
        map.Camera.ToggleShowAllLayers();
        AssertDraws(map, Of("CURSOR.PCK", 6, at: free));
        map.Camera.ToggleShowAllLayers();
        // Below the level shown the box is blue.
        map.Camera.SetViewLevel(1);
        PointAt(map, free with { Z = 1 });
        var above = free with { Z = 1 };
        AssertDraws(map, Of("CURSOR.PCK", 2, at: free), Of("CURSOR.PCK", 5, at: free), Of("CURSOR.PCK", 6, at: above));
        // A unit that has just flown there counts before the side's sight has told the air.
        map.Model.Apply(new UnitStepped(5, taken, above, 0, 0, 0));
        AssertDraws(map, Of("CURSOR.PCK", 2, at: free), Of("CURSOR.PCK", 5, at: free), Of("CURSOR.PCK", 7 + map.AnimationFrame / 2 % 4, at: above));
    }

    [Fact]
    public void TheLevelsUpToTheOneShownAreDrawnFromTheLowest()
    {
        BattlePosition low = new(1, 1, 0), high = new(1, 1, 1);
        var map = NewMap(Tile(low, 0, Part(BattleTilePart.Floor, Floor)), Tile(high, 0, Part(BattleTilePart.Floor, Moving)));
        Blit first = Terrain(0, at: low), second = Terrain(FirstStep, at: high);
        AssertDraws(map, first);
        map.Camera.ToggleShowAllLayers();
        AssertDraws(map, first, second);
        map.Camera.ToggleShowSingleLayer();
        AssertDraws(map, first);
        map.Camera.SetViewLevel(1);
        AssertDraws(map, second);
        map.Camera.ToggleShowSingleLayer();
        map.Camera.ToggleShowAllLayers();
        AssertDraws(map, first, second);
    }

    [Fact]
    public void ATileBelowTheLevelShownIsDrawnInTheScreensCornerToo()
    {
        BattlePosition low = new(1, 1, 0);
        var map = NewMap(Tile(low, 0, Part(BattleTilePart.Floor, Floor)));
        map.Camera.SetViewLevel(1);
        var (x, y) = map.Camera.ConvertMapToScreen(low);
        map.Camera.MapOffset = new(-x - 16, -y - 16, 1);
        AssertDraws(map, Terrain(0, at: low));
        Assert.Contains(map.Buffer!.Pixels.ToArray(), static pixel => pixel != Background);
    }

    [Fact]
    public void AStepAndAFrameAllocateNothing()
    {
        var harness = new ScreenHarness();
        (harness.Context.Ui.BattleFogOfWar, harness.Context.Ui.BattleFogOfWarColor) = (2, 5);
        var tiles = Enumerable.Range(0, 16).Select(static index => Tile(new(index % 4, index / 4, 0), 12, Part(BattleTilePart.Floor, Moving), Part(BattleTilePart.WestWall, SwingingDoor, behind: 3), Part(BattleTilePart.ObjectPart, Front)) with
        {
            Smoke = 3,
            Visible = index % 2 == 0,
            Items = [new(index, "STR_LIGHT", Top: true)],
        }).ToArray();
        var map = NewMap(Model(tiles, units: [new BattleUnitView(1, BattleFaction.Player, new(0, 0, 0)) { DarkViewDistance = 2 }]), harness);
        map.SetCursorType(CursorType.Normal);
        PointAt(map, new(1, 1, 0));
        for (var step = 0; step < 16; step++) Frame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var step = 0; step < 16; step++) Frame();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Frame()
        {
            map.Animate(true);
            map.Draw();
        }
    }

    [Fact]
    public void TheOptionsOfTheFogAreTaken()
    {
        var ui = new ScreenHarness(options: UserOptions.Defaults.With("oxceFOW", "2").With("oxceFOWColor", "9")).Context.Ui;
        Assert.Equal((2, 9), (ui.BattleFogOfWar, ui.BattleFogOfWarColor));
    }

    /// <summary>Puts the pointer over the middle of a tile's floor on the level shown.</summary>
    private static void PointAt(Map map, BattlePosition at)
    {
        var (x, y) = map.Camera.ConvertMapToScreen(at);
        map.SetSelectorPosition(x + map.Camera.MapOffset.X + 16, y + map.Camera.MapOffset.Y + 22);
        Assert.Equal(at, map.SelectorPosition);
    }
}
