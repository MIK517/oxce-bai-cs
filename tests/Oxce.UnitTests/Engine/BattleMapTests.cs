using System.Globalization;
using Oxce.Core.Graphics;
using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.FixtureSupport;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The battle's camera and the map widget's frame (Camera.cpp, Map.cpp, BattlescapeState's drag scrolling; Phase 8 branch 3 S10).</summary>
public sealed class BattleMapTests
{
    private const byte Middle = 2;

    private static readonly Lazy<BattleSprites> Sprites = new(static () => NewSprites(null));

    // The first of BLANKS.PCK is an empty frame of 32x40, or a mod's image of another size.
    private static BattleSprites NewSprites((int Width, int Height)? size)
    {
        using var fixture = new TemporaryModFixture("fontName: Font.dat\n" + (size is { } image
            ? $"extraSprites:\n  - {{type: BLANKS.PCK, width: {image.Width}, height: {image.Height}, files: {{0: blank.png}}}}\n"
            : ""));
        if (size is { } frame)
        {
            File.WriteAllBytes(Path.Combine(fixture.Root, "fixture", "blank.png"),
                ScreenHarness.EncodePng(new IndexedSurface(frame.Width, frame.Height), new ScreenHarness().Compositor.Palette));
        }
        foreach (var (file, data) in new[] { ("TERRAIN/BLANKS.PCK", new byte[] { 0, 255 }), ("TERRAIN/BLANKS.TAB", [1, 1]), ("UFOGRAPH/CURSOR.PCK", [0, 255]), ("UFOGRAPH/CURSOR.TAB", [1, 1]) })
        {
            var path = Path.Combine(fixture.Root, "fixture", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, data);
        }
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content;
        var sprites = new BattleSprites(content.Presentation, content.BattleLook, hairBleach: true);
        // Read while the files are there.
        Assert.NotNull(sprites.Set("CURSOR.PCK").Frame(0));
        var blank = sprites.Set("BLANKS.PCK").Frame(0);
        Assert.NotNull(blank);
        Assert.Equal(size ?? (32, 40), (blank.Width, blank.Height));
        return sprites;
    }

    /// <summary>
    /// The hashes are of the reference's own Camera.cpp, driven by <c>fixtures/reference-probes/camera/camera_probe.cpp</c> through the calls that
    /// <see cref="Drive"/> makes (<c>tools/capture-camera-reference.ps1</c>).
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void TheCameraDoesWhatTheReferencesDoes(int seed)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("battle-camera");
        var runs = oracle.RootElement.GetProperty("runs");
        Assert.Equal(7, runs.GetArrayLength());
        var run = runs.EnumerateArray().Single(run => run.GetProperty("seed").GetInt32() == seed);
        int Value(string name) => run.GetProperty(name).GetInt32();
        var hash = Drive((uint)seed, Value("width"), Value("height"), run.GetProperty("scale").GetDouble(), (Value("sizeX"), Value("sizeY"), Value("sizeZ")),
            Value("edgeScroll"), Value("dragButton"), Value("speed"), (Value("spriteWidth"), Value("spriteHeight")));
        Assert.Equal(run.GetProperty("hash").GetString(), hash.ToString("X16", CultureInfo.InvariantCulture));
    }

    private static ulong Drive(uint seed, int width, int height, double scale, (int X, int Y, int Z) size, int edge, int drag, int speed, (int Width, int Height) sprite)
    {
        var random = seed;
        var hash = 14695981039346656037UL;
        var context = new ScreenHarness().Context;
        context.HeldButtons = 0;
        (context.Ui.BattleEdgeScroll, context.Ui.BattleDragScrollButton, context.Ui.BattleScrollSpeed) = (edge, drag, speed);
        var map = NewMap(context, size, width, height, sprites: sprite == (32, 40) ? null : NewSprites(sprite));
        var camera = map.Camera;
        // An action takes the pointer from the surface that handles it.
        var taker = new InteractiveSurface(1, 1);
        string[] keys = ["", "keyBattleLeft", "keyBattleRight", "keyBattleUp", "keyBattleDown", "keyBattleReload"];
        for (var step = 0; step < 20000; step++)
        {
            var (mouseX, mouseY) = (Place((int)(width * scale)) / scale, Place((int)(height * scale)) / scale);
            switch (Next(16))
            {
                case 0:
                    context.HeldButtons = (uint)Next(8);
                    break;
                case 1:
                    var press = Button(true, 5);
                    camera.MousePress(press);
                    Add(press.Button);
                    break;
                case 2:
                    var release = Button(false, 3);
                    camera.MouseRelease(release);
                    Add(release.Button);
                    break;
                case 3 or 4 or 5:
                    camera.MouseOver(Taken(InterfaceAction.MouseMotion(mouseX, mouseY)));
                    break;
                case 6:
                    camera.KeyboardPress(InterfaceAction.KeyboardKey(true, context.Keys[keys[Between(1, 5)]]));
                    break;
                case 7:
                    camera.KeyboardRelease(InterfaceAction.KeyboardKey(false, context.Keys[keys[Between(1, 5)]]));
                    break;
                case 8:
                    for (var i = 0; camera.IsMouseScrolling && i < 3; i++) camera.ScrollMouse();
                    break;
                case 9:
                    for (var i = 0; camera.IsKeyScrolling && i < 3; i++) camera.ScrollKey();
                    break;
                case 10:
                    switch (Next(3))
                    {
                        case 0: camera.Up(); break;
                        case 1: camera.Down(); break;
                        default: camera.SetViewLevel(Between(-2, size.Z + 1)); break;
                    }
                    break;
                case 11:
                    camera.CenterOnPosition(new(Between(-5, size.X + 5), Between(-5, size.Y + 5), Next(size.Z)), Next(2) != 0);
                    break;
                case 12:
                    camera.JumpXY(Between(-40, 40), Between(-40, 40));
                    break;
                case 13:
                    camera.ScrollXY(Between(-90, 90), Between(-90, 90), Next(2) != 0);
                    break;
                case 14:
                    map.SetCursorType(Next(4) == 0 ? CursorType.None : CursorType.Normal);
                    break;
                default:
                    switch (Next(6))
                    {
                        case 0: camera.StopKeyScrolling(); break;
                        case 1: camera.StopMouseScrolling(); break;
                        case 2: map.Draw(); break;
                        case 3: Add(camera.ToggleShowAllLayers()); break;
                        case 4: camera.ToggleShowSingleLayer(); break;
                        default: camera.MapOffset = new(Between(-900, 900), Between(-900, 900), camera.ViewLevel); break;
                    }
                    break;
            }
            AddPosition(camera.MapOffset);
            AddPosition(camera.CenterPosition);
            Add((camera.IsMouseScrolling ? 1 : 0) + (camera.IsKeyScrolling ? 2 : 0) + (map.NeedsRedraw ? 4 : 0) + (camera.ShowAllLayers ? 8 : 0) + (camera.ShowSingleLayer ? 16 : 0));
            AddPair((map.SelectorPosition.X, map.SelectorPosition.Y));
            AddPair(camera.ConvertScreenToMap(Between(-50, width + 50), Between(-50, height + 50)));
            AddPair(camera.ConvertVoxelToScreen(new(Between(-40, size.X * 16), Between(-40, size.Y * 16), Between(-60, size.Z * 24))));
            var tile = new BattlePosition(Between(-3, size.X + 2), Between(-3, size.Y + 2), Between(-1, size.Z));
            var (flags, unitSize) = (Next(4), Next(4));
            Add(camera.IsOnScreen(tile, (flags & 1) != 0, unitSize, (flags & 2) != 0) ? 1 : 0);

            InterfaceAction Taken(InterfaceAction action)
            {
                taker.Handle(action);
                return action;
            }

            InterfaceAction Button(bool down, int last) => Taken(InterfaceAction.MouseButton(down, (byte)Between(1, last), mouseX, mouseY));
        }
        return hash;

        int Next(int bound)
        {
            random = unchecked(random * 1103515245u + 12345u);
            return (int)((random >> 8) % (uint)bound);
        }

        int Between(int low, int high) => low + Next(high - low + 1);

        int Place(int length) => Next(4) switch { 0 => Next(70), 1 => length - 70 + Next(75), 2 => Between(-10, 10), _ => Next(length) };

        void Add(int value)
        {
            for (var at = 0; at < 4; at++) hash = unchecked((hash ^ (byte)(value >> (8 * at))) * 1099511628211UL);
        }

        void AddPair((int X, int Y) pair)
        {
            Add(pair.X);
            Add(pair.Y);
        }

        void AddPosition(BattlePosition at)
        {
            AddPair((at.X, at.Y));
            Add(at.Z);
        }
    }

    [Fact]
    public void ATileIsPutInTheMiddleOfWhatThePanelLeaves()
    {
        var map = NewMap(new ScreenHarness().Context, (50, 50, 4));
        Assert.Equal((new BattlePosition(-250, 250, 0), 320, 56), (map.Camera.MapOffset, map.IconWidth, map.IconHeight));

        map.Camera.CenterOnPosition(new(10, 12, 2));

        // Tiles are 32x16 on the screen and a level is 24 higher: the tile's corner at (-32, 128) goes to (160, 72).
        Assert.Equal((-32, 128), map.Camera.ConvertMapToScreen(new(10, 12, 2)));
        Assert.Equal((new BattlePosition(192, -56, 2), new BattlePosition(10, 12, 2)), (map.Camera.MapOffset, map.Camera.CenterPosition));
        // The middle of the tile's floor at its ground, and 24 voxels are one level.
        Assert.Equal((160 + 16, 72 + 20 + 8), map.Camera.ConvertVoxelToScreen(new(10 * 16 + 8, 12 * 16 + 8, 2 * 24)));
        // At most one tile outside the map; the level is taken as it is.
        map.Camera.CenterOnPosition(new(80, -7, 9));
        Assert.Equal(new BattlePosition(50, -1, 9), map.Camera.CenterPosition);
    }

    [Fact]
    public void TheMapDrawsItsBackgroundWhenItIsInvalidAndStartsWithTheModelsMap()
    {
        var context = new ScreenHarness().Context;
        var map = NewMap(context, (20, 30, 3), background: 77);
        Assert.Equal((20, 30, 3), (map.Camera.MapSizeX, map.Camera.MapSizeY, map.Camera.MapSizeZ));
        map.Draw();
        Assert.Equal(0, map.Buffer!.GetPixel(0, 0));

        map.Invalidate();
        map.Draw();
        Assert.False(map.NeedsRedraw);
        Assert.All(map.Buffer.Pixels.ToArray(), static pixel => Assert.Equal(77, pixel));

        // A level is drawn at once only when the map was invalid already.
        map.Buffer.SetPixel(3, 3, 1);
        map.Camera.Up();
        Assert.Equal((1, 1), (map.Camera.ViewLevel, map.Buffer.GetPixel(3, 3)));
        map.Invalidate();
        map.Camera.Down();
        Assert.Equal((0, 77, false), (map.Camera.ViewLevel, map.Buffer.GetPixel(3, 3), map.NeedsRedraw));
    }

    [Theory]
    [InlineData(0, "Projectiles")]
    [InlineData(2, "UnderwaterProjectiles")]
    public void InitMakesTheArrowAndPicksTheProjectilesOfTheDepth(int depth, string set)
    {
        var map = NewMap(new ScreenHarness().Context, (10, 10, 1), depth: depth);
        map.Init();
        Assert.Same(Sprites.Value.Set(set), map.Projectiles);
        string[] rows =
        [
            "  #####  ", "  #ooo#  ", "  #ooo#  ", "###ooo###", "#ooooooo#", " #ooooo# ", "  #ooo#  ", "   #o#   ", "    #    ",
        ];
        for (var y = 0; y < 9; y++)
            Assert.Equal(rows[y].Select(static c => c switch { 'o' => (byte)16, '#' => (byte)15, _ => (byte)0 }), map.Arrow!.GetRow(y).ToArray());
    }

    [Fact]
    public void OnlyTheNormalCursorHasASize()
    {
        var map = NewMap(new ScreenHarness().Context, (10, 10, 1));
        Assert.Equal((CursorType.Normal, 1), (map.CursorType, map.CursorSize));
        map.SetCursorType(CursorType.Normal, 2);
        Assert.Equal(2, map.CursorSize);
        map.SetCursorType(CursorType.Aim, 2);
        Assert.Equal((CursorType.Aim, 1), (map.CursorType, map.CursorSize));
    }

    [Fact]
    public void ANewBaseResolutionKeepsTheMiddleOfTheMap()
    {
        var map = NewMap(new ScreenHarness().Context, (50, 50, 4));
        map.Camera.CenterOnPosition(new(20, 21, 1));
        var offset = map.Camera.MapOffset;

        map.Resize(427, 266, 320, 200);

        Assert.Equal((427, 266), (map.Width, map.Height));
        Assert.Equal(offset with { X = offset.X + 53, Y = offset.Y + 33 }, map.Camera.MapOffset);
        // The camera has the new size: the same tile is centred at the new middle.
        map.Camera.CenterOnPosition(new(20, 21, 1));
        Assert.Equal((213, 105), (map.Camera.MapOffset.X + map.Camera.ConvertMapToScreen(new(20, 21, 1)).X, map.Camera.MapOffset.Y + map.Camera.ConvertMapToScreen(new(20, 21, 1)).Y));
    }

    [Fact]
    public void AnInformationScreensBaseMovesTheMapAsTheReferencesDoes()
    {
        // The map has 640x400, and the open inventory the base of 320x200 (maximizeInfoScreens): BattlescapeState::resize takes the base's change.
        var map = NewMap(new ScreenHarness().Context, (50, 50, 4), 640, 400);
        var offset = map.Camera.MapOffset;
        map.Resize(800, 500, 320, 200);
        Assert.Equal((800, 500), (map.Width, map.Height));
        Assert.Equal(offset with { X = offset.X + 240, Y = offset.Y + 150 }, map.Camera.MapOffset);
    }

    [Fact]
    public void ASoundComesFromTheSideWhereItsTileIs()
    {
        var map = NewMap(new ScreenHarness().Context, (50, 50, 4));
        map.Camera.MapOffset = new(160, 0, 0);
        // 16 pixels a half tile, 80 degrees for 160 pixels.
        Assert.Equal((360, 368, 352, 440, 280), (map.SoundAngle(0), map.SoundAngle(1), map.SoundAngle(-1), map.SoundAngle(30), map.SoundAngle(-30)));
        map.Camera.MapOffset = new(145, 0, 0);
        Assert.Equal(352, map.SoundAngle(0)); // 360 - 7.5, cut
    }

    [Fact]
    public void AMapNeedsThePanelsSize()
    {
        using var fixture = new TemporaryModFixture("fontName: Font.dat\ninterfaces:\n  - type: battlescape\n    elements:\n      - id: icons\n        color: 3\n");
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content.Presentation;
        Assert.Contains("icons", Assert.Throws<InvalidOperationException>(() => NewMap(new ScreenContext(content), (10, 10, 1))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePointerMovesTheSelectorAndTheMapUnderItToo()
    {
        var (harness, state) = Running();
        var map = state.Map;
        map.Camera.CenterOnPosition(new(10, 10, 0));
        map.Draw();
        harness.Move(176, 88);
        Assert.Equal((new BattlePosition(10, 10, 0), true), (map.SelectorPosition, map.NeedsRedraw));
        map.Draw();
        harness.Move(178, 89);
        Assert.False(map.NeedsRedraw);

        // Two tiles down the screen; the pointer stays.
        map.Camera.ScrollXY(0, -32, false);
        Assert.Equal((new BattlePosition(12, 12, 0), true), (map.SelectorPosition, map.NeedsRedraw));
    }

    [Fact]
    public void TheEdgeScrollsTheMapEveryFifteenMilliseconds()
    {
        var (harness, state) = Running(("battleScrollSpeed", "10"));
        var camera = state.Map.Camera;
        camera.CenterOnPosition(new(25, 25, 0));
        var start = camera.MapOffset;

        harness.Move(2, 100);
        harness.Advance(14);
        Assert.Equal(start, camera.MapOffset);
        harness.Advance(1, cycles: 2);
        Assert.Equal(start with { X = start.X + 10 }, camera.MapOffset);
        // One step however long the pass was.
        harness.Advance(100, cycles: 2);
        Assert.Equal(start with { X = start.X + 20 }, camera.MapOffset);

        harness.Move(100, 80);
        harness.Advance(100);
        Assert.Equal(start with { X = start.X + 20 }, camera.MapOffset);
    }

    [Fact]
    public void AKeyScrollsTheMapWhileItIsHeldAndTheWheelChangesTheLevel()
    {
        var (harness, state) = Running();
        var camera = state.Map.Camera;
        camera.CenterOnPosition(new(25, 25, 0));
        var start = camera.MapOffset;
        var down = GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, (uint)harness.Context.Keys["keyBattleDown"], InputKeyModifiers.None);

        harness.Cycle(down);
        harness.Advance(15);
        harness.Advance(15);
        harness.Cycle(down with { Kind = GameInputEventKind.KeyReleased });
        harness.Advance(15);
        Assert.Equal(start with { Y = start.Y - 16 }, camera.MapOffset);

        harness.Wheel(160, 80, 1);
        Assert.Equal(1, camera.ViewLevel);
        harness.Wheel(160, 80, -1);
        Assert.Equal(0, camera.ViewLevel);
    }

    [Fact]
    public void ATriggeredEdgeScrollIsNoClickOnTheMap()
    {
        var (harness, state) = Running(("battleEdgeScroll", "1"));
        var camera = state.Map.Camera;
        camera.CenterOnPosition(new(25, 25, 0));
        var start = camera.MapOffset;
        harness.Move(317, 100);
        harness.Advance(15);
        Assert.Equal(start, camera.MapOffset);

        harness.Press(317, 100);
        harness.Advance(15);
        harness.Release(317, 100);
        harness.Advance(15);
        Assert.Equal(start with { X = start.X - 8 }, camera.MapOffset);
        // The handler of every button gets it twice, for any button and for none, as the reference's.
        Assert.Equal([0, 0], state.Clicks);

        state.Clicks.Clear();
        harness.Click(100, 100);
        Assert.Equal([1], state.Clicks);
    }

    // The window is 640x400 over 320x200: two of its pixels are one of the map's.
    [Fact]
    public void ADragTakesTheMapAndTheCursorWithThePointer()
    {
        var (harness, state) = Dragging();
        var (map, cursor) = (state.Map, harness.Compositor.Cursor);
        var start = map.Camera.MapOffset;
        harness.Press(100, 60, Middle);
        Assert.True(state.Drag.IsScrolling);

        Motion(harness, 21, -10);
        Assert.Equal(start with { X = start.X + 10, Y = start.Y - 5 }, map.Camera.MapOffset);
        // The system's pointer goes to the middle of what the panel leaves, and the cursor is drawn where the map was taken.
        Assert.Equal([(320, 200 - 28)], state.Warps);
        Assert.Equal((110, 55), (cursor.X, cursor.Y));
        var selected = map.SelectorPosition;
        Assert.Equal(map.Camera.ConvertScreenToMap(110, 55 + 10), (selected.X, selected.Y));

        // The motion that the warp itself makes.
        Motion(harness, 0, 0);
        Assert.Single(state.Warps);
        Assert.Equal((110, 55), (cursor.X, cursor.Y));
        Assert.Equal(selected, map.SelectorPosition);

        // The odd pixel of before counts.
        Motion(harness, 1, 0);
        Assert.Equal(start with { X = start.X + 11, Y = start.Y - 5 }, map.Camera.MapOffset);

        harness.Release(160, 86, Middle);
        Assert.Equal((222, 110), state.Warps[^1]);
        Assert.Equal((false, 0), (state.Drag.IsScrolling, state.Clicks.Count));
        Assert.Equal(map.Camera.ConvertScreenToMap(111, 55 + 10), (map.SelectorPosition.X, map.SelectorPosition.Y));
    }

    // 320x200 in a window of another shape: bands of 80 at the sides, bands of 100 above and below, or no bands and three pixels for one down the screen.
    [Theory]
    [InlineData(800, 400, true, 2, 80, 0)]
    [InlineData(640, 600, true, 2, 0, 100)]
    [InlineData(640, 600, false, 3, 0, 0)]
    public void ADragCountsTheWindowsBandsAndTheScaleOfEachAxis(int width, int height, bool keepAspectRatio, int scaleY, int left, int top)
    {
        var (harness, state) = Dragging(("displayWidth", $"{width}"), ("displayHeight", $"{height}"), ("keepAspectRatio", keepAspectRatio ? "true" : "false"));
        var (map, cursor, display) = (state.Map, harness.Compositor.Cursor, harness.App.Display);
        Assert.Equal((2.0, (double)scaleY, left, top), (display.ScaleX, display.ScaleY, display.CursorLeftBlackBand, display.CursorTopBlackBand));
        var start = map.Camera.MapOffset;
        harness.Press(100, 60, Middle);
        Motion(harness, 20, 30);
        Assert.Equal([(width / 2, height / 2 - 28)], state.Warps);
        Assert.Equal(start with { X = start.X + 10, Y = start.Y + 30 / scaleY }, map.Camera.MapOffset);
        Assert.Equal((110, 60 + 30 / scaleY), (cursor.X, cursor.Y));
        harness.Release(100, 60, Middle);
        Assert.Equal((left + 110 * 2, top + 60 * scaleY + 30), state.Warps[^1]);

        // The cursor stops at the picture's first and last pixels, not at the window's.
        harness.Press(20, 20, Middle);
        Motion(harness, -100, -50 * scaleY);
        Assert.Equal((0, 0), (cursor.X, cursor.Y));
        harness.Release(100, 60, Middle);
        Assert.Equal((left, top), state.Warps[^1]);
        harness.Press(300, 124, Middle);
        Motion(harness, 100, 100 * scaleY);
        Assert.Equal((319, 199), (cursor.X, cursor.Y));
        harness.Release(100, 60, Middle);
        Assert.Equal((left + 319 * 2, top + 199 * scaleY), state.Warps[^1]);
    }

    [Fact]
    public void ANewDragTakesTheCursorFromWhereItBegins()
    {
        var (harness, _) = Dragging();
        harness.Press(100, 60, Middle);
        Motion(harness, 40, 0);
        harness.Release(120, 60, Middle);
        harness.Press(50, 30, Middle);
        Motion(harness, 0, 20);
        Assert.Equal((50, 40), (harness.Compositor.Cursor.X, harness.Compositor.Cursor.Y));
    }

    [Fact]
    public void TheMapsHandlersAreCalledBesideTheCamera()
    {
        var (harness, state) = Running();
        var calls = new List<string>();
        var key = harness.Context.Keys["keyBattleLeft"];
        state.Map.OnMouseRelease(_ => calls.Add("release"));
        state.Map.OnKeyboardPress(_ => calls.Add("press " + state.Map.Camera.IsKeyScrolling), key);
        state.Map.OnKeyboardRelease(_ => calls.Add("up " + state.Map.Camera.IsKeyScrolling), key);
        harness.Click(100, 60);
        harness.Key("keyBattleLeft");
        Assert.Equal(["release", "press False", "up True"], calls);
        Assert.False(state.Map.Camera.IsKeyScrolling);
    }

    [Fact]
    public void AnInvertedDragMovesTheMapAgainstThePointerAndHidesTheMapsCursor()
    {
        var (harness, state) = Dragging(("battleDragScrollInvert", "true"));
        var map = state.Map;
        var start = map.Camera.MapOffset;
        harness.Press(100, 60, Middle);
        Motion(harness, 40, -20);
        Assert.Equal(start with { X = start.X - 20, Y = start.Y + 10 }, map.Camera.MapOffset);
        Assert.Equal((CursorType.None, 0), (map.CursorType, state.Restored));
        Assert.Equal((100, 60), (harness.Compositor.Cursor.X, harness.Compositor.Cursor.Y));

        harness.Release(160, 86, Middle);
        Assert.Equal((1, 0), (state.Restored, state.Clicks.Count));
        Assert.Equal((200, 120), state.Warps[^1]);
        Assert.Equal(CursorType.Normal, map.CursorType);
    }

    [Fact]
    public void AnInvertedDragLeavesTheSelectorUnderThePointer()
    {
        var (harness, state) = Dragging(("battleDragScrollInvert", "true"));
        harness.Press(100, 60, Middle);
        Motion(harness, 40, -20);
        // The motion's own place, (320 + 40, 172 - 20) in the window, and a quarter of a sprite.
        Assert.Equal(state.Map.Camera.ConvertScreenToMap(180, 76 + 10), (state.Map.SelectorPosition.X, state.Map.SelectorPosition.Y));
    }

    [Fact]
    public void FractionsOfAPixelAddUp()
    {
        var (harness, state) = Dragging();
        var start = state.Map.Camera.MapOffset;
        harness.Press(100, 60, Middle);
        for (var motion = 0; motion < 5; motion++) Motion(harness, 0.75f, -0.75f);
        // 3.75 of the window's pixels, two of which are one of the map's.
        Assert.Equal(start with { X = start.X + 1, Y = start.Y - 1 }, state.Map.Camera.MapOffset);
        Motion(harness, 0.25f, -0.25f);
        Assert.Equal(start with { X = start.X + 2, Y = start.Y - 2 }, state.Map.Camera.MapOffset);
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(-10, true)]
    [InlineData(11, false)]
    [InlineData(-11, false)]
    public void TheWayDownTheScreenCountsForAClickToo(int pixels, bool click)
    {
        var (harness, state) = Dragging();
        harness.Press(100, 60, Middle);
        Motion(harness, 0, pixels);
        harness.Release(100, 60, Middle);
        Assert.Equal(click ? [Middle] : [], state.Clicks);
    }

    [Fact]
    public void AShortDragAfterALongOneIsAClickAgain()
    {
        var (harness, state) = Dragging();
        harness.Press(100, 60, Middle);
        Motion(harness, 40, 0);
        harness.Release(100, 60, Middle);
        Assert.Empty(state.Clicks);
        harness.Press(100, 60, Middle);
        Motion(harness, 4, 0);
        harness.Release(100, 60, Middle);
        Assert.Equal([Middle], state.Clicks);
    }

    [Theory]
    [InlineData(5, 300, true)] // 10 pixels and 300 ms are the options' tolerances
    [InlineData(5, 301, false)]
    [InlineData(6, 0, false)]
    public void AShortDragIsAClick(int times, uint milliseconds, bool click)
    {
        var (harness, state) = Dragging();
        // The time is the system's, whatever the debug speed.
        harness.App.Clock.CycleSlowSpeed();
        harness.Press(100, 60, Middle);
        for (var motion = 0; motion < times; motion++) Motion(harness, 2, 0);
        harness.Advance(milliseconds);
        harness.Release(160, 86, Middle);
        Assert.Equal(click ? [Middle] : [], state.Clicks);
        Assert.False(state.Drag.IsScrolling);
        // The click is where the cursor was drawn, not where the system's pointer was.
        if (click) Assert.Equal((105.0, 60.0), state.LastClick);
    }

    [Fact]
    public void AClickOfTheDragButtonWithoutAMotionIsOneHoweverLong()
    {
        var (harness, state) = Dragging();
        harness.Press(100, 60, Middle);
        Motion(harness, 40, 0);
        harness.Release(100, 60, Middle);
        Assert.Empty(state.Clicks);
        harness.Press(100, 60, Middle);
        harness.Advance(5000);
        harness.Release(100, 60, Middle);
        Assert.Equal([Middle], state.Clicks);
    }

    [Theory]
    [InlineData(false, 400, 2)]
    [InlineData(true, 400, 2)]
    [InlineData(false, 600, 3)]
    [InlineData(true, 600, 3)]
    public void TheWayPastTheMapsEdgeDoesNotCountForTheWayBack(bool invert, int height, int scaleY)
    {
        var (harness, state) = Dragging(("battleDragScrollInvert", invert ? "true" : "false"), ("displayHeight", $"{height}"), ("keepAspectRatio", "false"));
        var camera = state.Map.Camera;
        var sign = invert ? -1 : 1;
        camera.CenterOnPosition(new(0, 0, 0));
        camera.ScrollXY(0, 0, false);
        var start = camera.MapOffset;
        harness.Press(100, 60, Middle);
        Motion(harness, 0, sign * 80 * scaleY);
        var edge = camera.MapOffset;
        // 80 were asked for; the map was at its edge.
        Assert.InRange(edge.Y - start.Y, -16, 16);
        Assert.NotEqual(start.Y, edge.Y);
        Motion(harness, 0, sign * -20 * scaleY);
        Assert.Equal(edge with { Y = edge.Y - 20 }, camera.MapOffset);
    }

    [Fact]
    public void TheCursorStaysInThePictureWhileTheMapGoesOn()
    {
        var (harness, state) = Dragging();
        harness.Press(300, 60, Middle);
        Motion(harness, 200, 0);
        // The last of the map's pixels: 640 less one of them.
        Assert.Equal(319, harness.Compositor.Cursor.X);
        Motion(harness, -20, 0);
        Assert.Equal(309, harness.Compositor.Cursor.X);
    }

    [Fact]
    public void AReleaseThatNoScreenHeardOfEndsTheDrag()
    {
        var (harness, state) = Dragging();
        var start = state.Map.Camera.MapOffset;
        // Short: the map goes back.
        harness.Press(100, 60, Middle);
        Motion(harness, 8, 0);
        Assert.NotEqual(start, state.Map.Camera.MapOffset);
        Motion(harness, 8, 0, held: 0);
        Assert.Equal((start, false), (state.Map.Camera.MapOffset, state.Drag.IsScrolling));
        Assert.Equal((208, 120), state.Warps[^1]);

        // Long: it stays, and another button's click is one.
        harness.Context.HeldButtons = 0;
        state.Map.SetButtonsPressed(Middle, false);
        harness.Press(100, 60, Middle);
        Motion(harness, 80, 0);
        var moved = state.Map.Camera.MapOffset;
        harness.Context.HeldButtons = 0;
        harness.Click(100, 60);
        Assert.Equal((moved, false), (state.Map.Camera.MapOffset, state.Drag.IsScrolling));
        Assert.Equal([1], state.Clicks);
    }

    [Fact]
    public void OtherButtonsDoNothingDuringADragAndTheMapsEdgeAndKeysDoNotStart()
    {
        var (harness, state) = Dragging();
        harness.Press(100, 60, Middle);
        harness.Click(100, 60, 3);
        Assert.Equal((0, true), (state.Clicks.Count, state.Drag.IsScrolling));
        harness.Cycle(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, (uint)harness.Context.Keys["keyBattleLeft"], InputKeyModifiers.None));
        Assert.False(state.Map.Camera.IsKeyScrolling);
        harness.Cycle(GameInputEvent.PointerWheel(0, 1, 200, 120, 0, 1));
        Assert.Equal((0, true), (state.Map.Camera.ViewLevel, state.Drag.IsScrolling));

        // The pointer came back to the map from elsewhere: the drag is over, and the button can be pressed again.
        state.Drag.In();
        Assert.False(state.Drag.IsScrolling);
        harness.Press(60, 40, Middle);
        Assert.True(state.Drag.IsScrolling);
        // No drag was finished since, so the cursor is still kept where the first began.
        Motion(harness, 20, 0);
        Assert.Equal((110, 60), (harness.Compositor.Cursor.X, harness.Compositor.Cursor.Y));
        state.Drag.Clear();
        Assert.False(state.Drag.IsScrolling);
    }

    [Fact]
    public void AScreenWithoutADisplayCannotBeDragged()
    {
        var context = new ScreenContext(ScreenHarness.PublicContent, new ScreenHarness().Context.Language);
        context.Ui.BattleDragScrollButton = Middle;
        var drag = new MapDragScroll(NewMap(context, (10, 10, 1)), static () => { });
        Assert.Throws<InvalidOperationException>(() => drag.Press(InterfaceAction.MouseButton(true, Middle, 5, 5)));
    }

    [Fact]
    public void TheModelHasTheMapsColour()
    {
        var model = NewModel((4, 4, 1), 0, 15);
        Assert.False(model.Take(NewModel((4, 4, 1), 0, 9)).IsEmpty);
        Assert.Equal(9, model.MapBackgroundColor);
        Assert.True(model.Take(NewModel((4, 4, 1), 0, 9)).IsEmpty);
    }

    private static BattlePresentationModel NewModel((int X, int Y, int Z) size, int depth, int background) =>
        new(BattleViewer.LocalPlayer, new BattleOverview("STR_MISSION", "STR_DEPLOYMENT", size.X, size.Y, size.Z, 1, BattleFaction.Player, 0, 0, []) { Depth = depth, MapBackgroundColor = background }, [], []);

    private static Map NewMap(ScreenContext context, (int X, int Y, int Z) size, int width = 320, int height = 200, int depth = 0, int background = 15, BattleSprites? sprites = null) =>
        new(context, sprites ?? Sprites.Value, new PlainBattleScripts(), NewModel(size, depth, background), false, width, height);

    private static (ScreenHarness Harness, MapState State) Running(params (string Id, string Value)[] options)
    {
        var harness = new ScreenHarness(options: options.Aggregate(UserOptions.Defaults, static (all, option) => all.With(option.Id, option.Value)));
        harness.Move(160, 80);
        var state = harness.Push(static context => new MapState(context));
        return (harness, state);
    }

    private static (ScreenHarness Harness, MapState State) Dragging(params (string Id, string Value)[] options)
    {
        var (harness, state) = Running([("battleDragScrollButton", "2"), .. options]);
        harness.Context.WarpMouse = (x, y) => state.Warps.Add((x, y));
        state.Map.Camera.CenterOnPosition(new(25, 25, 0));
        return (harness, state);
    }

    /// <summary>A motion by so many of the window's pixels from the middle, where the drag puts the pointer.</summary>
    private static void Motion(ScreenHarness harness, float x, float y, uint held = 2)
    {
        var window = harness.App.Display.Settings;
        harness.Cycle(GameInputEvent.PointerMotion(0, 1, window.DisplayWidth / 2 + x, window.DisplayHeight / 2 - 28 + y, x, y, held));
    }

    /// <summary>A screen of the map alone, hooked to its dragging as the battle's screen is.</summary>
    private sealed class MapState : ScreenState
    {
        public MapState(ScreenContext context)
            : base(context)
        {
            Map = NewMap(context, (50, 50, 4));
            Drag = new MapDragScroll(Map, () =>
            {
                Restored++;
                Map.SetCursorType(CursorType.Normal);
            });
            Add(Map);
            Map.Init();
            Map.OnMouseOver(Drag.Over);
            Map.OnMousePress(Drag.Press);
            Map.OnMouseClick(action =>
            {
                if (Drag.Click(action)) return;
                Clicks.Add(action.Button);
                LastClick = (action.AbsoluteXMouse, action.AbsoluteYMouse);
            }, 0);
            Map.OnMouseIn(_ => Drag.In());
        }

        public Map Map { get; }

        public MapDragScroll Drag { get; }

        public int Restored { get; private set; }

        public List<byte> Clicks { get; } = [];

        public (double X, double Y) LastClick { get; private set; }

        public List<(int X, int Y)> Warps { get; } = [];

        public override void Handle(InterfaceAction action)
        {
            base.Handle(action);
            Drag.Handled();
        }
    }
}
