using System.Reflection;
using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>Phase 8 branch 4 S13: the battle's map from above (<c>src/Battlescape/MiniMapState.cpp</c>, <c>MiniMapView.cpp</c>), and the host's answer that a bug hunt shows.</summary>
public sealed class MiniMapStateTests
{
    private const byte Left = 1, Middle = 2, Right = 3;
    private const byte Black = 15;

    /// <summary>The minimap's frames of the arena's floor and crate, counted from the 35th.</summary>
    private const int FloorScan = 5, CrateScan = 9;
    private const int FloorColor = BattlePanelFixture.Scan + 35 + FloorScan, CrateColor = BattlePanelFixture.Scan + 35 + CrateScan;

    /// <summary>The fixture's first group for red, and what the item's three pictures and a unit's first are in it.</summary>
    private const int Red = 32;

    private static readonly Dictionary<string, string> Strings = new() { ["STR_LEVEL_SHORT"] = "L{0}" };

    private static Arena Scanned() => Duel(terrain: static files =>
    {
        Terrain(files);
        var records = files["TERRAIN/TESTSET.MCD"];
        records[Floor * 62 + 20] = FloorScan;
        records[Crate * 62 + 20] = CrateScan;
    });

    private static BattleItem Lay(Arena arena, int x, int y, string type = "GRENADE") => arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), type), new(x, y, 0));

    private static void Discover(Arena arena, int x, int y, int z, bool known) => arena.Map.SetDiscovered(arena.Tile(x, y, z), BattleTilePart.Floor, known, BattleFaction.Player);

    private sealed class Playing
    {
        private uint _ticks;

        public Playing(Arena? arena = null, UserOptions? options = null, string changes = "", ISessionCommandScheduler? scheduler = null, (int X, int Y, int Z)? at = null, bool open = true)
        {
            Arena = arena ?? Scanned();
            Context = BattleScreenMods.Context(Arena.Campaign, strings: Strings, options: options, changes: changes, scheduler: scheduler);
            Context.Layer.Ticks = () => _ticks;
            Context.Layer.WarpMouse = (x, y) => Warps.Add((x, y));
            Assert.True(Context.Open());
            Step(Context);
            Battlescape = Assert.IsType<BattlescapeState>(Top);
            var (x, y, z) = at ?? (10, 10, 0);
            Camera.CenterOnPosition(new(x, y, z));
            if (open) Open();
        }

        public Arena Arena { get; }
        public BattleUiContext Context { get; }
        public BattlescapeState Battlescape { get; }
        public MiniMapState Screen { get; private set; } = null!;
        public List<(int X, int Y)> Warps { get; } = [];
        public object? Top => Context.Screens.Top;
        public Camera Camera => Battlescape.Map.Camera;
        public (int X, int Y, int Z) Center => (Camera.CenterPosition.X, Camera.CenterPosition.Y, Camera.CenterPosition.Z);

        public void Open()
        {
            Key("keyBattleMap");
            Screen = Assert.IsType<MiniMapState>(Top);
        }

        public void Key(string id) => Context.Screens.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, unchecked((uint)Context.Layer.Keys[id]), InputKeyModifiers.None));

        public void Changed()
        {
            Arena.Battle.MarkChanged();
            Step(Context);
        }

        /// <summary>A pixel of a tile, which the strokes around the middle leave free.</summary>
        public int At(int x, int y)
        {
            var center = Camera.CenterPosition;
            return Context.Screens.Frame.GetPixel(48 + (x - center.X + 27) * 4 + 1, 16 + (y - center.Y + 18) * 4 + 1);
        }

        public void Press(int x, int y, byte button)
        {
            var press = ScreenHarness.LayerPress(Context.Layer, x, y) with { PointerButton = button };
            Context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, press.X, press.Y, 1, 1, 0));
            Context.Screens.HandleInput(press with { PointerButtons = 1u << button - 1 });
        }

        public void Release(int x, int y, byte button) => Context.Screens.HandleInput(ScreenHarness.LayerPress(Context.Layer, x, y) with
        {
            Kind = GameInputEventKind.PointerReleased,
            PointerButton = button,
            PointerButtons = 0,
        });

        public void Click(int x, int y, byte button = Left)
        {
            Press(x, y, button);
            Release(x, y, button);
        }

        /// <summary>A way of the pointer in the window's pixels, two for one of the screen's.</summary>
        public void Move(float x, float y, byte held = Middle)
        {
            var from = ScreenHarness.LayerPress(Context.Layer, 160, 100);
            Context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, from.X + x, from.Y + y, x, y, held == 0 ? 0 : 1u << held - 1));
        }

        /// <summary>Where the game's cursor is drawn.</summary>
        public (int X, int Y) Cursor => ((int)Context.Layer.Screens!.Cursor.X, (int)Context.Layer.Screens.Cursor.Y);

        public void Wait(int ticks) => _ticks += (uint)ticks;
    }

    // ---- the screen ----

    [Fact]
    public void TheScreenIsLaidOutAsInTheReference()
    {
        var play = new Playing();
        var screen = play.Screen;
        Assert.Equal(new Surface[] { screen.Background, screen.View, screen.UpButton, screen.DownButton, screen.OkButton, screen.Level }, screen.Surfaces);
        Assert.Equal([(0, 0, 320, 200), (48, 16, 221, 148), (24, 62, 18, 20), (24, 88, 18, 20), (275, 145, 32, 32), (281, 75, 28, 16)],
            screen.Surfaces.Select(static surface => (surface.X, surface.Y, surface.Width, surface.Height)));
        Assert.Equal((BattlePanelFixture.MinimapBorder, true), (screen.Background.Buffer!.GetPixel(5, 5), screen.IsScreen));
        Assert.Equal((screen.Context.Content.GetFont("FONT_BIG"), (byte)103, true, "L0"), (screen.Level.Font, screen.Level.Color, screen.Level.HighContrast, screen.Level.Content));
    }

    [Theory]
    [InlineData(300, true)]
    [InlineData(302, false)]
    public void WithMuchRoomAroundItTheBattlescapeIsShownBehind(int height, bool screen)
    {
        var play = new Playing(open: false);
        play.Context.Layer.BaseHeight = height;
        var state = new MiniMapState(play.Context, play.Camera, play.Battlescape.Map.Model, static () => false);
        Assert.Equal(screen, state.IsScreen);
        Assert.Equal((screen ? BattlePanelFixture.MinimapBorder : (byte)255, BattlePanelFixture.MinimapBorder), (state.Background.Buffer!.GetPixel(46, 14), state.Background.Buffer!.GetPixel(45, 13)));
        Assert.Equal((screen ? BattlePanelFixture.MinimapBorder : (byte)255, BattlePanelFixture.MinimapBorder), (state.Background.Buffer!.GetPixel(268, 164), state.Background.Buffer!.GetPixel(269, 165)));
    }

    [Fact]
    public void ThePaletteIsThatOfTheDepth()
    {
        var play = new Playing(open: false);
        var model = new BattlePresentationModel(BattleViewer.LocalPlayer, play.Context.Queries.QueryBattle()! with { Depth = 2 }, [], []);
        Assert.Equal(ScreenHarness.PublicContent.GetPalette("PAL_BATTLESCAPE_2").Colors[15], new MiniMapState(play.Context, play.Camera, model, static () => false).Palette[15]);
    }

    [Theory]
    [InlineData(true, 320)]
    [InlineData(false, 640)]
    public void ItIsShownAtTheOriginalBaseResolutionWithTheMaximizeOption(bool maximize, int width)
    {
        var play = new Playing(options: UserOptions.Defaults.With("battlescapeScale", "2").With("maximizeInfoScreens", maximize ? "true" : "false"));
        Assert.Equal(width, play.Context.Layer.BaseWidth);
        play.Key("keyCancel");
        Assert.Equal((play.Battlescape, 640), (play.Top, play.Context.Layer.BaseWidth));
    }

    [Fact]
    public void TheButtonsAndTheWheelChangeTheLevel()
    {
        var play = new Playing();
        Assert.Equal(2, play.Camera.MapSizeZ);
        play.Click(33, 72);
        Assert.Equal(("L1", 1), (play.Screen.Level.Content, play.Camera.ViewLevel));
        play.Click(33, 72);
        Assert.Equal(("L1", 1), (play.Screen.Level.Content, play.Camera.ViewLevel));
        play.Click(33, 98);
        Assert.Equal(("L0", 0), (play.Screen.Level.Content, play.Camera.ViewLevel));
        play.Click(33, 98);
        Assert.Equal(("L0", 0), (play.Screen.Level.Content, play.Camera.ViewLevel));
        // Anywhere, also off the map.
        Wheel(5, 1);
        Assert.Equal(("L1", 1), (play.Screen.Level.Content, play.Camera.ViewLevel));
        Wheel(150, -1);
        Assert.Equal(("L0", 0), (play.Screen.Level.Content, play.Camera.ViewLevel));

        void Wheel(int x, int by) => play.Context.Screens.HandleInput(GameInputEvent.PointerWheel(0, 0, x * 2, 200, 0, by));
    }

    [Theory]
    [InlineData("ok")]
    [InlineData("right")]
    [InlineData("keyCancel")]
    [InlineData("keyBattleMap")]
    public void ItsButtonsAndKeysCloseItAndTheCameraStays(string how)
    {
        var play = new Playing();
        play.Click(48 + 27 * 4 + 22, 16 + 18 * 4 + 1);
        Assert.Equal((15, 10, 0), play.Center);
        // Off the map the right button does nothing.
        play.Click(10, 10, Right);
        Assert.Same(play.Screen, play.Top);
        if (how == "ok") play.Click(290, 160);
        else if (how == "right") play.Click(100, 100, Right);
        else play.Key(how);
        Assert.Equal((play.Battlescape, (15, 10, 0)), (play.Top, play.Center));
    }

    // ---- what it draws ----

    [Fact]
    public void TheTerrainIsDrawnByItsLightAndBlackWhereTheSideHasNotSeenTheFloor()
    {
        var arena = Scanned();
        arena.Put(12, 12, 0, BattleTilePart.ObjectPart, Crate);
        foreach (var x in new[] { 11, 12, 13, 14 }) Discover(arena, x, 12, 0, true);
        Discover(arena, 14, 12, 0, false);
        arena.Clear(13, 12, 0, BattleTilePart.Floor);
        var play = new Playing(arena);
        // The crate is over its floor; a tile without either is black.
        Assert.Equal((FloorColor, CrateColor, Black, Black), (play.At(11, 12), play.At(12, 12), play.At(13, 12), play.At(14, 12)));
    }

    [Fact]
    public void AFrameThatTheSetHasNotDrawsNothing()
    {
        var arena = Duel(terrain: static files =>
        {
            Terrain(files);
            files["TERRAIN/TESTSET.MCD"][Floor * 62 + 20] = 200;
        });
        Discover(arena, 12, 12, 0, true);
        Assert.Equal(Black, new Playing(arena).At(12, 12));
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(12, 7)]
    public void TheDarkIsNoDarkerThanSevenShades(int shade, int drawn)
    {
        var arena = Scanned();
        arena.Battle.GlobalShade = shade;
        arena.Relight();
        Discover(arena, 20, 20, 0, true);
        Assert.Equal(FloorColor + drawn, new Playing(arena).At(20, 20));
    }

    [Fact]
    public void TheLevelsUpToTheCamerasAreShown()
    {
        var arena = Scanned();
        arena.Put(12, 12, 1, BattleTilePart.ObjectPart, Crate);
        arena.Put(13, 12, 1, BattleTilePart.Floor, Floor);
        foreach (var x in new[] { 11, 12, 13 })
            for (var z = 0; z < 2; z++) Discover(arena, x, 12, z, z == 0 || x == 12);
        var play = new Playing(arena);
        Assert.Equal((FloorColor, FloorColor, FloorColor), (play.At(11, 12), play.At(12, 12), play.At(13, 12)));
        play.Click(33, 72);
        // What is not discovered above hides what is below.
        Assert.Equal((FloorColor, CrateColor, Black), (play.At(11, 12), play.At(12, 12), play.At(13, 12)));
    }

    [Fact]
    public void AUnitIsDrawnByItsSideAndTurnsThroughThreePictures()
    {
        var arena = Scanned();
        var play = new Playing(arena);
        var strokes = new List<int>();
        for (var step = 0; step < 4; step++)
        {
            var frame = step % 3;
            Assert.Equal((BattlePanelFixture.Scan + frame, BattlePanelFixture.Scan + 3 + frame), (play.At(10, 10), play.At(15, 10)));
            strokes.Add(play.Context.Screens.Frame.GetPixel(48 + 109 - 4, 16 + 73 - 4));
            // Not before its time.
            Pass(play, MiniMapState.AnimationInterval - 1);
            Assert.Equal(BattlePanelFixture.Scan + frame, play.At(10, 10));
            Pass(play, 1);
        }
        Assert.Equal([1, 4, 7, 1], strokes);
        // The four strokes, each of three pixels, now in the second picture's colour.
        foreach (var across in new[] { -1, 1 })
            foreach (var down in new[] { -1, 1 })
                for (var way = 2; way <= 4; way++) Assert.Equal(4, play.Context.Screens.Frame.GetPixel(48 + 109 + across * way, 16 + 73 + down * way));
        arena.Alien.Faction = BattleFaction.Neutral;
        play.Changed();
        Assert.InRange(play.At(15, 10), BattlePanelFixture.Scan + 6, BattlePanelFixture.Scan + 8);
    }

    private static void Pass(Playing play, int milliseconds)
    {
        var now = play.Context.Layer.Clock() + milliseconds;
        play.Context.Layer.Clock = () => now;
        play.Context.Screens.Tick(TimeSpan.FromMilliseconds(milliseconds));
    }

    [Theory]
    [InlineData(BattleFaction.Hostile, 24)]
    [InlineData(BattleFaction.Player, 12)]
    [InlineData(BattleFaction.Neutral, 12)]
    public void ABigUnitHasAPictureForEachOfItsTiles(BattleFaction faction, int first)
    {
        var arena = Flat(bigAlien: true);
        arena.Alien.Faction = faction;
        var play = new Playing(arena);
        for (var frame = 0; frame < 2; frame++)
        {
            var expected = Enumerable.Range(BattlePanelFixture.Scan + first + frame * 4, 4).Select(color => faction == BattleFaction.Neutral ? Red + color % 16 : color);
            Assert.Equal(expected, [play.At(15, 10), play.At(16, 10), play.At(15, 11), play.At(16, 11)]);
            Pass(play, MiniMapState.AnimationInterval);
        }
    }

    [Fact]
    public void ItemsAreMarkedAndRedWhenOneIsPrimed()
    {
        const int mark = BattlePanelFixture.Scan + 9;
        var arena = Scanned();
        foreach (var x in new[] { 11, 12, 13, 14 }) Discover(arena, x, 12, 0, true);
        Lay(arena, 11, 12);
        Lay(arena, 12, 12);
        Lay(arena, 12, 12).FuseTimer = 0;
        Lay(arena, 13, 12, "CLIP");
        Lay(arena, 14, 12);
        Discover(arena, 14, 12, 0, false);
        Assert.Equal((mark, Red + mark % 16, mark, (int)Black), At(new Playing(arena)));
        // What the mod hides is no mark, and does not make another's red.
        Lay(arena, 13, 12).FuseTimer = 2;
        Assert.Equal((FloorColor, FloorColor, mark, (int)Black), At(new Playing(arena, changes: "items:\n  - {type: GRENADE, hiddenOnMinimap: true}\n")));
        // The colour is the mod's.
        Assert.Equal((mark, 64 + mark % 16, 64 + mark % 16, (int)Black), At(new Playing(arena, changes: "interfaces:\n  - type: battlescape\n    elements:\n      - {id: pathfinding, color: 4, color2: 10, border: 5}\n")));

        static (int, int, int, int) At(Playing play) => (play.At(11, 12), play.At(12, 12), play.At(13, 12), play.At(14, 12));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    public void AltShowsTheSpaceOutsideTheMapAndThePasswordTurnsThatAround(bool alt, bool password, bool shown)
    {
        // The reference has the word only as a hash, so no test can give the option.
        var play = new Playing(open: false);
        if (password) typeof(UiOptions).GetProperty(nameof(UiOptions.HasDebugPassword))!.SetValue(play.Context.Layer.Ui, true);
        play.Camera.CenterOnPosition(new(0, 0, 0));
        var screen = new MiniMapState(play.Context, play.Camera, play.Battlescape.Map.Model, () => alt);
        screen.View.Draw();
        // Column -1 and row -1, and the map's first tile.
        Assert.Equal(shown ? BattlePanelFixture.Scan + BattlePanelFixture.EmptySpace : Black, screen.View.Buffer!.GetPixel(26 * 4 + 1, 17 * 4));
        Assert.NotEqual(BattlePanelFixture.Scan + BattlePanelFixture.EmptySpace, screen.View.Buffer!.GetPixel(27 * 4 + 3, 18 * 4 + 3));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AltIsTheKeyOrTheBattlescapesTouchButton(bool touch)
    {
        const int empty = BattlePanelFixture.Scan + BattlePanelFixture.EmptySpace;
        var play = new Playing(options: UserOptions.Defaults.With("oxceBattleTouchButtonsEnabled", "true"), at: (0, 0, 0), open: false);
        play.Open();
        Assert.Equal(Black, Outside());
        if (touch)
        {
            play.Key("keyCancel");
            var button = play.Battlescape.AltButton;
            play.Click(button.X + button.Width / 2, button.Y + button.Height / 2);
            play.Open();
        }
        else
        {
            play.Context.Layer.Modifiers = InputKeyModifiers.Alt;
        }
        Assert.Equal(empty, Outside());

        int Outside()
        {
            play.Screen.View.Draw();
            return play.Screen.View.Buffer!.GetPixel(26 * 4 + 1, 17 * 4);
        }
    }

    [Fact]
    public void ThePasswordIsComparedByItsHash()
    {
        Assert.False(new Playing(open: false).Context.Layer.Ui.HasDebugPassword);
        const string hash = "5ebe2294ecd0e0f08eab7690d2a6ee69";
        Assert.True(UiOptions.IsDebugPassword("secret", hash));
        Assert.False(UiOptions.IsDebugPassword("Secret", hash));
        Assert.False(UiOptions.IsDebugPassword("secret"));
    }

    // ---- the pointer ----

    [Fact]
    public void AClickCentresTheMapOnItsTileAndStaysOnTheMap()
    {
        var play = new Playing(at: (10, 10, 1));
        play.Click(48 + 27 * 4 + 13, 16 + 18 * 4 - 7);
        Assert.Equal((13, 8, 1), play.Center);
        play.Click(49, 17);
        Assert.InRange(play.Center.X, -1, 0);
        Assert.InRange(play.Center.Y, -1, 0);
    }

    [Theory]
    [InlineData(false, Middle)]
    [InlineData(true, Middle)]
    [InlineData(false, Right)]
    [InlineData(false, Left)]
    public void ADragMovesTheMap(bool invert, byte button)
    {
        var play = new Playing(options: Dragging(invert, button));
        play.Press(158, 90, button);
        play.Move(-40, 24, button);
        Assert.Equal((316, 180), play.Warps[^1]);
        // 20 and 12 of the screen's pixels: five tiles and three.
        var moved = invert ? (5, 13, 0) : (15, 7, 0);
        Assert.Equal(moved, play.Center);
        // The pointer comes back to where it was; nothing moves by it.
        play.Move(0, 0, button);
        Assert.Equal(moved, play.Center);
        play.Release(158, 90, button);
        Assert.Equal((moved, play.Screen), (play.Center, play.Top));
        // The pointer is where the cursor was drawn, which with the inverted drag never left.
        Assert.Equal(invert ? (316, 180) : (276, 204), play.Warps[^1]);
        play.Move(-40, 0, 0);
        Assert.Equal(moved, play.Center);
    }

    private static UserOptions Dragging(bool invert = false, byte button = Middle) =>
        UserOptions.Defaults.With("battleDragScrollInvert", invert ? "true" : "false").With("battleDragScrollButton", $"{button}");

    [Theory]
    [InlineData(0, 301, false)]
    [InlineData(8, 0, false)]
    [InlineData(8, 301, true)]
    [InlineData(11, 0, true)]
    public void AShortDragIsAClick(int way, int ticks, bool drag)
    {
        var play = new Playing(options: Dragging(button: Right));
        play.Press(158, 90, Right);
        play.Move(-way, 0, Right);
        Assert.Equal((way == 0 ? 10 : 11, 10, 0), play.Center);
        play.Wait(ticks);
        play.Release(158, 90, Right);
        // The map is back, and the right button closes it.
        Assert.Equal((drag ? play.Screen : play.Battlescape, drag ? (11, 10, 0) : (10, 10, 0)), (play.Top, play.Center));
    }

    [Theory]
    [InlineData(0, -11, 1)]
    [InlineData(-6, 0, 2)]
    [InlineData(0, -6, 2)]
    public void TheToleranceIsOfTheWholeWayAndOfEachAxis(int x, int y, int motions)
    {
        var play = new Playing(options: Dragging(button: Right));
        play.Press(158, 90, Right);
        for (var motion = 0; motion < motions; motion++) play.Move(x, y, Right);
        play.Release(158, 90, Right);
        Assert.Equal((play.Screen, x == 0 ? (10, 11, 0) : (11, 10, 0)), (play.Top, play.Center));
    }

    [Theory]
    [InlineData(1000, 400, true, 2, 180, 0)]
    [InlineData(640, 800, true, 2, 0, 200)]
    [InlineData(640, 800, false, 4, 0, 0)]
    public void ADragCountsTheWindowsBandsAndTheScaleOfEachAxis(int width, int height, bool keepAspectRatio, int scaleY, int left, int top)
    {
        var play = new Playing(options: Dragging().With("displayWidth", $"{width}").With("displayHeight", $"{height}").With("keepAspectRatio", keepAspectRatio ? "true" : "false"), at: (10, 10, 1));
        var display = play.Context.Layer.Display!;
        Assert.Equal((2.0, (double)scaleY, left, top), (display.ScaleX, display.ScaleY, display.CursorLeftBlackBand, display.CursorTopBlackBand));
        play.Press(158, 90, Middle);
        play.Move(-40, 24);
        Assert.Equal((left + 158 * 2, top + 90 * scaleY), play.Warps[^1]);
        // On the level that it began on.
        Assert.Equal((15, scaleY == 2 ? 7 : 8, 1), play.Center);
        play.Release(158, 90, Middle);
        Assert.Equal((left + 158 * 2 - 40, top + 90 * scaleY + 24), play.Warps[^1]);
        // The cursor stops at the edges of the minimap.
        play.Press(158, 90, Middle);
        for (var step = 0; step < 4; step++) play.Move(-100, 80);
        play.Release(158, 90, Middle);
        Assert.Equal((left + 48 * 2, top + (16 + 148) * scaleY), play.Warps[^1]);
        play.Press(158, 90, Middle);
        for (var step = 0; step < 4; step++) play.Move(100, -80);
        play.Release(158, 90, Middle);
        Assert.Equal((left + (48 + 221) * 2, top + 16 * scaleY), play.Warps[^1]);
    }

    [Theory]
    [InlineData(false, 138, 102)]
    [InlineData(true, 158, 90)]
    public void TheCursorIsDrawnWhereTheDragHasItAndNotWhereThePointerIs(bool invert, int x, int y)
    {
        var play = new Playing(options: Dragging(invert));
        play.Press(158, 90, Middle);
        play.Move(-40, 24);
        Assert.Equal((x, y), play.Cursor);
        // Nor when the pointer returns.
        play.Move(0, 0);
        Assert.Equal((x, y), play.Cursor);
    }

    [Fact]
    public void AMotionPastTheMapsEdgeForgetsTheScaleAsInTheReference()
    {
        var play = new Playing(options: Dragging());
        play.Press(158, 90, Middle);
        play.Move(40, 40);
        Assert.Equal((5, 5, 0), play.Center);
        // Not counted, but what was counted is now four pixels a tile, not eight.
        play.Move(100, 0);
        Assert.Equal((0, 5, 0), play.Center);
        play.Move(0, 100);
        Assert.Equal((5, 0, 0), play.Center);
        play.Move(-8, -8);
        Assert.Equal((6, 6, 0), play.Center);
    }

    [Fact]
    public void AnotherButtonDoesNothingDuringADrag()
    {
        var play = new Playing(options: Dragging());
        play.Press(158, 90, Middle);
        play.Move(-40, 0);
        var press = ScreenHarness.LayerPress(play.Context.Layer, 60, 20) with { PointerButtons = 0b011 };
        play.Context.Screens.HandleInput(press);
        play.Context.Screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButtons = 0b010 });
        Assert.Equal((15, 10, 0), play.Center);
        play.Move(-8, 0);
        Assert.Equal((16, 10, 0), play.Center);
    }

    [Theory]
    [InlineData(8, 10)]
    [InlineData(40, 15)]
    public void AReleaseThatNoScreenHeardOfEndsTheDrag(int way, int x)
    {
        var play = new Playing(options: Dragging());
        play.Press(158, 90, Middle);
        play.Move(-way, 0);
        play.Move(-40, 0, 0);
        Assert.Equal((x, 10, 0), play.Center);
        play.Move(-40, 0);
        Assert.Equal((x, 10, 0), play.Center);
        // Found by another button's click, which then is one.
        play = new Playing(options: Dragging());
        play.Press(158, 90, Middle);
        play.Move(-way, 0);
        play.Context.Layer.HeldButtons = 0;
        var press = ScreenHarness.LayerPress(play.Context.Layer, 200, 50);
        play.Context.Screens.HandleInput(press);
        play.Context.Screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButtons = 0 });
        // The click is where the cursor was drawn, not where the pointer is: at (154, 90) or (138, 90).
        Assert.Equal((way == 8 ? 9 : 10, 10, 0), play.Center);
    }

    [Fact]
    public void ThePointersReturnToTheMapEndsADragAndAPressOfTheRightButton()
    {
        var play = new Playing(options: Dragging());
        play.Press(158, 90, Middle);
        Go(10, 10, Middle);
        Go(158, 90, Middle);
        play.Move(-40, 0);
        Assert.Equal((10, 10, 0), play.Center);
        // That drag was never finished, so the cursor is still kept where it began.
        play.Release(158, 90, Middle);
        play.Press(100, 60, Middle);
        play.Move(-40, 0);
        play.Release(100, 60, Middle);
        Assert.Equal((276, 180), play.Warps[^1]);
        play.Press(158, 90, Right);
        Go(10, 10, Right);
        Go(158, 90, Right);
        play.Release(158, 90, Right);
        Assert.Same(play.Screen, play.Top);

        void Go(int x, int y, byte held) => play.Context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, x * 2, y * 2, 1, 1, 1u << held - 1));
    }

    [Fact]
    public void TheWayPastTheMapsEdgeDoesNotCountForTheWayBack()
    {
        var play = new Playing(options: Dragging());
        play.Press(158, 90, Middle);
        // To the column -1 and no farther: from the tenth, eleven tiles of eight of the window's pixels.
        play.Move(88, 0);
        var edge = play.Center.X;
        Assert.InRange(edge, -1, 0);
        play.Move(100, 0);
        play.Move(100, 0);
        play.Move(-24, 0);
        Assert.Equal(2, play.Center.X);
        // The rows as well: the first is the tenth less ten, or eleven for the row -1.
        play.Move(0, 88);
        play.Move(0, 100);
        play.Move(0, -24);
        Assert.Equal(2, play.Center.Y);
        // And the far edge: from the second column 28 tiles to the thirtieth.
        play.Move(-100, 0);
        play.Move(-100, 0);
        play.Move(-24, 0);
        Assert.InRange(play.Center.X, 29, 30);
        play.Move(-100, 0);
        play.Move(24, 0);
        Assert.Equal(27, play.Center.X);
        // Of the rows too.
        play.Move(0, -100);
        play.Move(0, -100);
        play.Move(0, -24);
        Assert.InRange(play.Center.Y, 29, 30);
        play.Move(0, -100);
        play.Move(0, 24);
        Assert.Equal(27, play.Center.Y);
    }

    [Fact]
    public void TheCursorStaysOnTheMap()
    {
        var play = new Playing(options: Dragging());
        play.Press(158, 90, Middle);
        for (var step = 0; step < 4; step++) play.Move(-100, 80);
        play.Release(158, 90, Middle);
        Assert.Equal((48 * 2, (16 + 148) * 2), play.Warps[^1]);
        play.Press(158, 90, Middle);
        for (var step = 0; step < 6; step++) play.Move(100, -80);
        play.Release(158, 90, Middle);
        Assert.Equal(((48 + 221) * 2, 16 * 2), play.Warps[^1]);
    }

    // ---- the host's battle ----

    [Fact]
    public void ItShowsAnotherPlayersChange()
    {
        var play = new Playing();
        play.Arena.Stand(play.Arena.Soldier, 9, 10, 2);
        play.Changed();
        Assert.Equal((FloorColor, BattlePanelFixture.Scan), (play.At(10, 10), play.At(9, 10)));
        play.Arena.Battle.BughuntMode = true;
        play.Arena.Battle.SetTile(play.Arena.Alien, new(27, 25, 0));
        play.Arena.Forget();
        play.Changed();
        Assert.Equal(BattlePanelFixture.Scan + 3, play.At(27, 25));
        play.Arena.Battle.SetTile(play.Arena.Alien, new(26, 25, 0));
        play.Changed();
        Assert.Equal((Black, BattlePanelFixture.Scan + 3), (play.At(27, 25), play.At(26, 25)));
    }

    [Fact]
    public void OpenedAfterAnotherPlayersChangeItShowsThatToo()
    {
        var play = new Playing(open: false);
        // The battlescape has not heard of it yet.
        play.Arena.Stand(play.Arena.Soldier, 9, 10, 2);
        play.Arena.Battle.MarkChanged();
        play.Open();
        play.Screen.Think();
        Assert.Equal((FloorColor, BattlePanelFixture.Scan), (play.At(10, 10), play.At(9, 10)));
    }

    [Fact]
    public void ItClosesWhenAnotherPlayerFinishedTheBattle()
    {
        var play = new Playing();
        typeof(CampaignBattles).GetMethod("SetBattle", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(play.Arena.Campaign.GetQuery<IBattleQuery>(), [null]);
        // Only its own step: the battlescape below has its own way out.
        play.Screen.Think();
        Assert.NotSame(play.Screen, play.Top);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 0)]
    [InlineData(0, 1, 0)]
    [InlineData(0, 0, 1)]
    public void ItClosesWhenTheMapIsAnotherStages(int wider, int longer, int higher)
    {
        var play = new Playing(open: false);
        // The camera of the stage before.
        var (map, timer) = (play.Battlescape.Map, new WidgetTimer(1, static () => 0));
        var camera = (Camera)Activator.CreateInstance(typeof(Camera), BindingFlags.NonPublic | BindingFlags.Instance, null,
            [32, 40, map.Camera.MapSizeX + wider, map.Camera.MapSizeY + longer, map.Camera.MapSizeZ + higher, map, timer, timer], null)!;
        var screen = new MiniMapState(play.Context, camera, map.Model, static () => false);
        play.Context.Screens.Push(screen);
        play.Arena.Battle.MarkChanged();
        screen.Think();
        Assert.Equal(wider + longer + higher == 0, ReferenceEquals(screen, play.Top));
    }

    [Fact]
    public void WhileTheHostRunsAnotherCommandItStays()
    {
        var scheduler = new ManualSessionScheduler();
        var play = new Playing(scheduler: scheduler);
        var run = Assert.IsAssignableFrom<ISessionPort>(play.Context.Commands).Submit(new EndTurn(play.Arena.Soldier.Id));
        Assert.True(play.Context.Queries.Busy);
        Step(play.Context);
        Assert.Same(play.Screen, play.Top);
        // Closed, it opens again only when the host is done.
        play.Key("keyBattleMap");
        play.Key("keyBattleMap");
        Assert.Same(play.Battlescape, play.Top);
        Assert.True(scheduler.RunNext());
        Assert.True(run.TryTake(out _));
    }

    /// <summary>The map asks at each pass whether the battle has changed, which cost a list of all its units.</summary>
    [Fact]
    public void ToAskAtEachPassWhetherTheBattleHasChangedAllocatesNothing()
    {
        var play = new Playing();
        var queries = play.Context.Queries;
        Assert.NotNull(queries.QueryBattleRevision());
        Assert.Equal((0L, 0L), (Least(() => queries.QueryBattleRevision()), Least(play.Screen.Think)));
    }

    /// <summary>The battlescape and the inventory before the battle take what was heard at each pass, which is nearly always nothing.</summary>
    [Fact]
    public void ToHearNothingAtEachPassAllocatesNothing()
    {
        var context = new Playing().Context;
        var feed = context.Feed!;
        Assert.Empty(feed.TakeToEnding());
        Assert.Equal(0L, Least(() => feed.TakeToEnding()));
    }

    private static long Least(Action pass)
    {
        var least = long.MaxValue;
        for (var round = 0; round < 5; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var time = 0; time < 20; time++) pass();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        return least;
    }

    [Fact]
    public void ABugHuntTellsXComOfTheLivingUnitsThatItDoesNotSee()
    {
        var arena = Flat(bigAlien: true);
        var battles = arena.Campaign.GetQuery<IBattleViewQuery>()!;
        var viewer = BattleViewer.LocalPlayer;
        arena.Forget();
        Assert.Null(battles.QueryBugHunt(viewer));
        arena.Battle.BughuntMode = true;
        var alien = new BattleHuntedUnit(new(15, 10, 0), BattleFaction.Hostile, 2);
        Assert.Contains(alien, battles.QueryBugHunt(viewer)!);
        Assert.DoesNotContain(battles.QueryBugHunt(viewer)!, static unit => unit.Faction == BattleFaction.Player);
        Assert.Null(battles.QueryBugHunt(viewer with { Faction = BattleFaction.Hostile }));
        Assert.Throws<ArgumentOutOfRangeException>(() => battles.QueryBugHunt(viewer with { Faction = (BattleFaction)9 }));
        var play = new Playing(arena);
        // Though the tile is black; each of its tiles has its picture.
        Assert.Equal([104, 105, 106, 107], new[] { play.At(15, 10), play.At(16, 10), play.At(15, 11), play.At(16, 11) });
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        Assert.DoesNotContain(alien, battles.QueryBugHunt(viewer)!);
        arena.Alien.Status = BattleUnitStatus.Standing;
        arena.See();
        Assert.True(Arena.Sees(arena.Soldier, arena.Alien));
        Assert.DoesNotContain(alien, battles.QueryBugHunt(viewer)!);
    }
}
