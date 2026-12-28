using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>Phase 8 branch 4 S12: the motion scanner's screen (<c>src/Battlescape/ScannerState.cpp</c>, <c>ScannerView.cpp</c>).</summary>
public sealed class ScannerStateTests
{
    private const byte Left = 1, Middle = 2, Right = 3;

    /// <summary>The middle of the view on the screen, where the cell of the unit itself begins.</summary>
    private const int CenterX = 56 + 68, CenterY = 24 + 68;

    private sealed record Shown(ScannerState Screen, BattleUiContext Battle, Arena Arena, long[] Now)
    {
        public object? Top => Battle.Screens.Top;

        public byte At(int x, int y)
        {
            var drawn = new IndexedSurface(ScreenContext.OriginalWidth, ScreenContext.OriginalHeight);
            Screen.Scan.Blit(drawn);
            return drawn.GetPixel(x, y);
        }

        /// <summary>The blob, counted from the first, or -1.</summary>
        public int BlobAt(int across, int down, int x = 8, int y = 8) => At(CenterX + across * 8 + x, CenterY + down * 8 + y) is not 0 and var pixel ? pixel - BattlePanelFixture.Blob : -1;
    }

    private static Shown Show(int direction = 2, int depth = 0, int height = 200, bool known = true, params (int X, int Y, int Z, int Frame)[] blips)
    {
        var arena = Duel();
        arena.Stand(arena.Soldier, 12, 9, 2);
        var now = new long[1];
        var battle = BattleScreenMods.Context(arena.Campaign, clock: () => now[0]);
        battle.Layer.BaseHeight = height;
        var at = arena.Soldier.Position!.Value;
        var model = new BattlePresentationModel(BattleViewer.LocalPlayer, battle.Queries.QueryBattle()! with { Depth = depth }, [], []);
        var screen = new ScannerState(battle, model, new ItemScanned(known ? arena.Soldier.Id : 9999, 70, direction, [.. blips.Select(blip => new BattleScanBlip(new(at.X + blip.X, at.Y + blip.Y, blip.Z), blip.Frame))]));
        battle.Screens.Push(screen);
        battle.Screens.Tick(TimeSpan.Zero);
        return new(screen, battle, arena, now);
    }

    [Fact]
    public void TheScreenIsLaidOutAsInTheReference()
    {
        var screen = Show().Screen;
        Assert.Equal(new Surface[] { screen.Background, screen.Scan, screen.Border }, screen.Surfaces);
        Assert.Equal([(0, 0, 320, 200), (56, 24, 152, 152), (0, 0, 320, 200)], screen.Surfaces.Select(static surface => (surface.X, surface.Y, surface.Width, surface.Height)));
        Assert.Equal((BattlePanelFixture.ScannerBackground, BattlePanelFixture.ScannerBorder, true), (screen.Background.Buffer!.GetPixel(5, 5), screen.Border.Buffer!.GetPixel(5, 5), screen.IsScreen));
    }

    [Theory]
    [InlineData(300, true)]
    [InlineData(302, false)]
    public void OverALargerBattlescapeTheRestOfItStaysInSight(int height, bool covers) => Assert.Equal(covers, Show(height: height).Screen.IsScreen);

    [Fact]
    public void ThePaletteIsThatOfTheDepth() => Assert.Equal(ScreenHarness.PublicContent.GetPalette("PAL_BATTLESCAPE_2").Colors[15], Show(depth: 2).Screen.Palette[15]);

    [Fact]
    public void ABlobLiesWhereTheUnitIsFromTheUserAndTheArrowOverAll()
    {
        // The last two are one above the other, of which the later is seen; the arrow lies over the user's own blob.
        var shown = Show(direction: 5, blips: [(-9, -9, 0, 0), (0, 0, 0, 5), (3, -2, 0, 2), (9, 9, 0, 3), (-5, 4, 0, 1), (-5, 4, 1, 4)]);
        Assert.Equal((7 + 5, 2, 4), (shown.BlobAt(0, 0), shown.BlobAt(3, -2), shown.BlobAt(-5, 4)));
        // Four pixels of a blob are of the cells around it; those at the edge are cut.
        Assert.Equal((-1, 2, 2, -1), (shown.BlobAt(3, -2, -1, 0), shown.BlobAt(3, -2, 0, 0), shown.BlobAt(3, -2, 15, 15), shown.BlobAt(3, -2, 16, 15)));
        Assert.Equal((0, 0, 0), (shown.At(56, 24) - BattlePanelFixture.Blob, shown.At(55, 24), shown.At(56 + 12, 24)));
        Assert.Equal((3, 0), (shown.At(207, 175) - BattlePanelFixture.Blob, shown.At(208, 175)));
        // Without the user's place only its arrow is known.
        shown = Show(known: false, blips: [(3, -2, 0, 2)]);
        Assert.Equal((9, -1), (shown.BlobAt(0, 0), shown.BlobAt(3, -2)));
    }

    [Fact]
    public void ABlobHasTwoPicturesInTurnAndTheArrowOne()
    {
        var shown = Show(blips: [(3, -2, 0, 5)]);
        Assert.Equal((5, 9), (shown.BlobAt(3, -2), shown.BlobAt(0, 0)));
        Assert.Equal(125, ScannerState.AnimationInterval);
        shown.Now[0] = ScannerState.AnimationInterval - 1;
        shown.Battle.Screens.Tick(TimeSpan.Zero);
        Assert.Equal(5, shown.BlobAt(3, -2));
        for (var step = 1; step <= 3; step++)
        {
            shown.Now[0] = step * ScannerState.AnimationInterval;
            shown.Battle.Screens.Tick(TimeSpan.Zero);
            Assert.Equal((5 + step % 2, 9), (shown.BlobAt(3, -2), shown.BlobAt(0, 0)));
        }
    }

    [Theory]
    [InlineData(Left, true)]
    [InlineData(Right, true)]
    [InlineData(Middle, false)]
    [InlineData((byte)0, true)]
    public void AClickOrTheKeyCloses(byte button, bool closes)
    {
        var shown = Show();
        if (button == 0) shown.Battle.Screens.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, unchecked((uint)shown.Battle.Layer.Keys["keyCancel"]), InputKeyModifiers.None));
        else
        {
            var press = ScreenHarness.LayerPress(shown.Battle.Layer, 100, 60) with { PointerButton = button };
            shown.Battle.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, press.X, press.Y, 1, 1, 0));
            shown.Battle.Screens.HandleInput(press);
            // The right button closes as it goes down, any other as it comes up.
            Assert.Equal(button != Right, ReferenceEquals(shown.Screen, shown.Top));
            shown.Battle.Screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButtons = 0 });
        }
        Assert.Equal(!closes, ReferenceEquals(shown.Screen, shown.Top));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AScannersUseOpensItWithWhatMovedAroundTheUser(bool maximize)
    {
        var (arena, _, _) = BattleItemUseTests.Use(BattleItemUseTests.Scanner);
        // Three tiles to the right and one below, in the third frame.
        arena.Stand(arena.Alien, 13, 11, 6);
        arena.Alien.MotionPoints = 13;
        var battle = BattleScreenMods.Context(arena.Campaign, options: UserOptions.Defaults.With("maximizeInfoScreens", maximize ? "true" : "false").With("battlescapeScale", "2"));
        Assert.True(battle.Open());
        Step(battle);
        var battlescape = Assert.IsType<BattlescapeState>(battle.Screens.Top);
        var hand = battlescape.RightHand.Picture;
        var press = ScreenHarness.LayerPress(battle.Layer, hand.X + 10, hand.Y + 10);
        battle.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, press.X, press.Y, 1, 1, 0));
        battle.Screens.HandleInput(press);
        battle.Screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButtons = 0 });
        battle.Screens.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, unchecked((uint)battle.Layer.Keys["keyBattleActionItem1"]), InputKeyModifiers.None));
        Step(battle);
        var screen = Assert.IsType<ScannerState>(battle.Screens.Top);
        Assert.Equal(maximize ? (0, 0) : (160, 100), (screen.Border.X, screen.Border.Y));
        var drawn = new IndexedSurface(battle.Layer.BaseWidth, battle.Layer.BaseHeight);
        screen.Scan.Blit(drawn);
        Assert.Equal((BattlePanelFixture.Blob + 2, BattlePanelFixture.Blob + 7 + arena.Soldier.Direction),
            (drawn.GetPixel(screen.Scan.X + 68 + 3 * 8 + 8, screen.Scan.Y + 68 + 8 + 8), drawn.GetPixel(screen.Scan.X + 68 + 4, screen.Scan.Y + 68 + 4)));
        battle.Screens.HandleInput(press with { PointerButton = Right });
        Assert.Same(battlescape, battle.Screens.Top);
        Assert.Equal((640, 400), (battle.Layer.BaseWidth, battle.Layer.BaseHeight));
    }
}
