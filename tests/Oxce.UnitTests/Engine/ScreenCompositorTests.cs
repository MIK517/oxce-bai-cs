using Oxce.Core.Graphics;
using Oxce.Core.Options;
using Oxce.Engine.Widgets;
using Oxce.Rendering;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The compositor and the display (Phase 8 branch 1 S13): Game.cpp's stack and drawing, Screen.cpp, Timer.cpp's slowTick.</summary>
public sealed class ScreenCompositorTests
{
    [Theory]
    [InlineData(0, 1920, 1080, false, 320, 200)]
    [InlineData(1, 1920, 1080, false, 480, 300)]
    [InlineData(2, 1920, 1080, false, 640, 400)]
    [InlineData(3, 1920, 1080, false, 640, 360)]
    [InlineData(4, 1920, 1080, false, 960, 540)]
    [InlineData(5, 1920, 1080, false, 1920, 1080)]
    [InlineData(5, 1920, 1080, true, 1920, 900)]
    [InlineData(6, 1920, 1080, false, 480, 270)]
    [InlineData(7, 1920, 1080, false, 384, 216)]
    [InlineData(8, 1920, 1080, false, 320, 200)]
    [InlineData(9, 3000, 2000, true, 375, 208)]
    [InlineData(10, 1920, 1080, false, 320, 200)]
    [InlineData(4, 1001, 641, true, 500, 267)]
    [InlineData(11, 1920, 1080, false, 320, 200)]
    [InlineData(-1, 1920, 1080, false, 320, 200)]
    public void UpdateScaleGivesTheReferenceSizesNeverUnder320By200(int type, int width, int height, bool nonSquare, int expectedWidth, int expectedHeight) =>
        Assert.Equal((expectedWidth, expectedHeight), Display.ScaleSize(type, width, height, nonSquare));

    [Fact]
    public void UpdateScaleChangesTheBaseResolutionOnlyWhenAsked()
    {
        var context = NewContext();
        var display = new Display(context, new DisplaySettings { DisplayWidth = 1280, DisplayHeight = 800, GeoscapeScale = 4, BattlescapeScale = 2 });
        Assert.Equal((1280, 800), (display.BaseWidth, display.BaseHeight));
        Assert.Equal((1280, 800), (context.BaseWidth, context.BaseHeight));

        display.UpdateBattlescapeScale(change: false);
        Assert.Equal((640, 400), display.BattlescapeBase);
        Assert.Equal(1280, display.BaseWidth);
        display.UpdateGeoscapeScale(change: true);
        Assert.Equal((640, 400), display.GeoscapeBase);
        Assert.Equal((640, 400), (display.BaseWidth, display.BaseHeight));
        // The context follows the base resolution at the reset, as ComboBox.SetDropdown reads it.
        Assert.Equal(800, context.BaseHeight);
        display.ResetDisplay();
        Assert.Equal((640, 400), (context.BaseWidth, context.BaseHeight));
        Assert.Equal((640, 400), (display.FrameWidth, display.FrameHeight));
        Assert.Equal(2.0, display.ScaleX);
    }

    [Fact]
    public void AWiderWindowGetsSideBandsWhichTheCursorEntersInAWindowByDefault()
    {
        var display = Reset(new DisplaySettings { DisplayWidth = 1000, DisplayHeight = 400 }, 320, 200);
        Assert.Equal((2.0, 2.0), (display.ScaleX, display.ScaleY));
        Assert.Equal((180, 180, 0, 0), (display.LeftBlackBand, display.RightBlackBand, display.TopBlackBand, display.BottomBlackBand));
        Assert.Equal((180, 0), (display.CursorLeftBlackBand, display.CursorTopBlackBand));
        Assert.Equal((10.0, 5.0), display.ToLogical(200, 10));

        // Fullscreen keeps the cursor out of the bands by default: the scale stays the window's over the frame.
        display = Reset(new DisplaySettings { DisplayWidth = 1001, DisplayHeight = 400, Fullscreen = true }, 320, 200);
        Assert.Equal((180, 181), (display.LeftBlackBand, display.RightBlackBand));
        Assert.Equal(0, display.CursorLeftBlackBand);
        Assert.Equal(1001 / 320.0, display.ScaleX);
        Assert.Equal((0.0, 5.0), display.ToLogical(0, 10));

        display = Reset(new DisplaySettings { DisplayWidth = 1000, DisplayHeight = 400, Borderless = true, CursorInBlackBandsInBorderlessWindow = true }, 320, 200);
        Assert.Equal(180, display.CursorLeftBlackBand);
        display = Reset(new DisplaySettings { DisplayWidth = 1000, DisplayHeight = 400, Borderless = true }, 320, 200);
        Assert.Equal(0, display.CursorLeftBlackBand);
    }

    [Fact]
    public void ATallerWindowGetsTopAndBottomBandsWithTheNonSquareRatioUnlessResizable()
    {
        var display = Reset(new DisplaySettings { DisplayWidth = 640, DisplayHeight = 600 }, 320, 200);
        Assert.Equal((100, 100, 0, 0), (display.TopBlackBand, display.BottomBlackBand, display.LeftBlackBand, display.RightBlackBand));
        Assert.Equal((100, 2.0), (display.CursorTopBlackBand, display.ScaleY));

        display = Reset(new DisplaySettings { DisplayWidth = 640, DisplayHeight = 600, NonSquarePixelRatio = true }, 320, 200);
        Assert.Equal((60, 60), (display.TopBlackBand, display.BottomBlackBand));
        display = Reset(new DisplaySettings { DisplayWidth = 640, DisplayHeight = 600, NonSquarePixelRatio = true, AllowResize = true }, 320, 200);
        Assert.Equal((100, 100), (display.TopBlackBand, display.BottomBlackBand));

        // The cursor outside the bands: the vertical scale stays the window's.
        display = Reset(new DisplaySettings { DisplayWidth = 640, DisplayHeight = 600, CursorInBlackBandsInWindow = false }, 320, 200);
        Assert.Equal((0, 3.0), (display.CursorTopBlackBand, display.ScaleY));

        // Without keepAspectRatio the frame stretches.
        display = Reset(new DisplaySettings { DisplayWidth = 640, DisplayHeight = 600, KeepAspectRatio = false }, 320, 200);
        Assert.Equal((0, 0, 2.0, 3.0), (display.TopBlackBand, display.LeftBlackBand, display.ScaleX, display.ScaleY));
        Assert.Equal((5.0, 5.0), display.ToLogical(10, 15));
    }

    [Fact]
    public void ResizeTakesTheWindowSizeOnlyWithAllowResize()
    {
        var context = NewContext();
        var display = new Display(context, new DisplaySettings { DisplayWidth = 640, DisplayHeight = 400, GeoscapeScale = 5 });
        var state = new ResizeState(context);
        display.Resize(1000, 100, [state]);
        Assert.Equal(640, display.Settings.DisplayWidth);
        Assert.Equal(0, state.Resized);

        display.Settings = display.Settings with { AllowResize = true };
        display.Resize(1000, 100, [state]);
        Assert.Equal((1000, 200), (display.Settings.DisplayWidth, display.Settings.DisplayHeight));
        Assert.Equal((1000, 200), display.GeoscapeBase);
        Assert.Equal((640, 400), (display.BaseWidth, display.BaseHeight));
        Assert.Equal(1, state.Resized);
        // Letterboxed by the height: 640x400 at half size, the cursor in the bands.
        Assert.Equal((0.5, 340), (display.ScaleX, display.LeftBlackBand));
    }

    [Fact]
    public void SettingsComeFromTheUserOptions()
    {
        var settings = DisplaySettings.FromOptions(UserOptions.Defaults.With("geoscapeScale", "3").With("cursorInBlackBandsInWindow", "false"));
        Assert.Equal(new DisplaySettings { GeoscapeScale = 3, CursorInBlackBandsInWindow = false }, settings);
    }

    [Fact]
    public void SlowTickRunsSlowerByTheSpeedWithTheReferenceFirstReading()
    {
        uint ticks = 100;
        var clock = new SlowTickClock(() => ticks);
        // The first reading adds the unshifted start to its shifted copy: 100 + 1500 / 16.
        Assert.Equal(193u, clock.Now());
        ticks = 200;
        Assert.Equal(293u, clock.Now());
        clock.CycleSlowSpeed();
        Assert.Equal(5u, clock.GameSlowSpeed);
        ticks = 300;
        Assert.Equal(313u, clock.Now());
        clock.CycleSlowSpeed();
        Assert.Equal(15u, clock.GameSlowSpeed);
        ticks = 315;
        Assert.Equal(314u, clock.Now());
        clock.CycleSlowSpeed();
        Assert.Equal(1u, clock.GameSlowSpeed);
    }

    [Fact]
    public void TheTopStateIsInitialisedAtTheNextCycleAndAloneThinksAndHandles()
    {
        var context = NewContext();
        var stack = new ScreenCompositor(context);
        var bottom = new RecordingState(context, 1);
        var top = new RecordingState(context, 2);
        stack.Push(bottom);
        Assert.False(stack.Initialized);
        Assert.Equal(ScreenActionResult.Refused, stack.Handle(InterfaceAction.MouseButton(true, 1, 0, 0)));
        Assert.Equal(0, bottom.Handles);
        stack.BeginCycle();
        Assert.True(stack.Initialized);
        Assert.Equal(1, bottom.Inits);
        Assert.Equal(new Rgba32(1, 0, 0), stack.Palette[0]);
        Assert.Equal(bottom.Palette, stack.Palette);

        stack.Push(top);
        stack.BeginCycle();
        stack.BeginCycle();
        Assert.Equal((1, 1), (bottom.Inits, top.Inits));
        Assert.Equal(new Rgba32(2, 0, 0), stack.Palette[0]);
        stack.Think();
        Assert.Equal(ScreenActionResult.Handled, stack.Handle(InterfaceAction.MouseButton(true, 1, 0, 0)));
        Assert.Equal((0, 1, 0, 1), (bottom.Thinks, top.Thinks, bottom.Handles, top.Handles));

        // A state that pops itself stops the events until the revealed state is initialised again.
        top.PopOnHandle = stack;
        Assert.Equal(ScreenActionResult.StackChanged, stack.Handle(InterfaceAction.MouseButton(true, 1, 0, 0)));
        Assert.Equal(ScreenActionResult.Refused, stack.Handle(InterfaceAction.MouseButton(true, 1, 0, 0)));
        Assert.Equal((0, 2), (bottom.Handles, top.Handles));
        Assert.Same(bottom, stack.Top);
        stack.BeginCycle();
        Assert.Equal(2, bottom.Inits);
        Assert.Equal(new Rgba32(1, 0, 0), stack.Palette[0]);

        stack.SetState(top);
        Assert.Equal([top], stack.States);
        Assert.Throws<InvalidOperationException>(() => stack.Push(top));
        stack.Pop();
        Assert.Throws<InvalidOperationException>(stack.Pop);
        stack.BeginCycle();
        Assert.Null(stack.Top);
        stack.Think();
        Assert.Equal(ScreenActionResult.Refused, stack.Handle(InterfaceAction.MouseButton(true, 1, 0, 0)));
    }

    [Fact]
    public void APoppedStateReleasesItsTextEditsAtTheNextCycle()
    {
        var repeats = new List<bool>();
        var context = new ScreenContext(WidgetsTests.SharedContext.Value.Content) { KeyRepeat = repeats.Add };
        var stack = new ScreenCompositor(context);
        var state = new RecordingState(context, 1);
        var edit = new TextEdit(state, 10, 4);
        state.Add(edit);
        state.SetModal(edit);
        stack.Push(state);
        stack.BeginCycle();
        stack.Pop();
        Assert.Same(edit, state.Modal);
        stack.BeginCycle();
        Assert.Null(state.Modal);
        Assert.Equal([false], repeats);
    }

    [Fact]
    public void TheFrameIsDrawnFromTheLastFullScreenUpAtTheBaseResolution()
    {
        var context = NewContext();
        var stack = new ScreenCompositor(context);
        var below = new RecordingState(context, 1);
        below.Add(new FilledSurface(4, 4, 0, 0, 7));
        var screen = new RecordingState(context, 2);
        screen.Add(new FilledSurface(2, 2, 0, 0, 8));
        var popup = new RecordingState(context, 3);
        popup.Add(new FilledSurface(1, 1, 1, 1, 9));
        popup.ToggleScreen();
        stack.Push(below);
        stack.Push(screen);
        stack.Push(popup);
        // Nothing is drawn before the first cycle initialises the top.
        Assert.Equal(0, stack.Draw().GetPixel(0, 0));
        stack.BeginCycle();

        var frame = stack.Draw();
        Assert.Equal((320, 200), (frame.Width, frame.Height));
        Assert.Equal((8, 9, 0), (frame.GetPixel(0, 0), frame.GetPixel(1, 1), frame.GetPixel(3, 3)));

        // With no full screen the bottom state is drawn too.
        screen.ToggleScreen();
        frame = stack.Draw();
        Assert.Equal((8, 9, 7), (frame.GetPixel(0, 0), frame.GetPixel(1, 1), frame.GetPixel(3, 3)));
        Assert.Same(frame, stack.Draw());

        context.BaseWidth = 400;
        var resized = stack.Draw();
        Assert.NotSame(frame, resized);
        Assert.Equal(400, resized.Width);
        Assert.Equal(7, resized.GetPixel(3, 3));
    }

    [Fact]
    public void AnUninitialisedStackDrawsNothingNewAndAReusedFrameIsCleared()
    {
        var context = NewContext();
        var stack = new ScreenCompositor(context);
        var first = new RecordingState(context, 1);
        var square = new FilledSurface(2, 2, 0, 0, 7);
        first.Add(square);
        stack.Push(first);
        stack.BeginCycle();
        var frame = stack.Draw();
        Assert.Equal(7, frame.GetPixel(1, 1));
        var revision = stack.Revision;

        // A pushed state is not drawn until the next cycle has initialised it: the last frame stays.
        var second = new RecordingState(context, 2);
        second.Add(new FilledSurface(1, 1, 5, 5, 9));
        stack.Push(second);
        Assert.Same(frame, stack.Draw());
        Assert.Equal((7, 0, revision), (frame.GetPixel(1, 1), frame.GetPixel(5, 5), stack.Revision));
        stack.BeginCycle();
        Assert.Equal(9, stack.Draw().GetPixel(5, 5));

        // The frame is cleared before each drawing: a hidden surface's pixels go back to 0.
        stack.Pop();
        stack.BeginCycle();
        square.Hidden = true;
        Assert.Equal((0, 0), (stack.Draw().GetPixel(1, 1), frame.GetPixel(5, 5)));
    }

    [Fact]
    public void InitPushesThePaletteAndUnpressesTheTopsButtonsAndRedrawTextIsTheTopsOnly()
    {
        var context = NewContext();
        var stack = new ScreenCompositor(context);
        var bottom = new RecordingState(context, 1);
        var bottomText = new CountingText();
        bottom.Add(bottomText);
        var top = new RecordingState(context, 2);
        var topText = new CountingText();
        top.Add(topText);
        var button = new PressedSurface();
        top.Add(button);
        stack.Push(bottom);
        stack.Push(top);
        button.Press();
        Assert.True(button.IsPressed);
        stack.BeginCycle();
        Assert.False(button.IsPressed);

        stack.RedrawText();
        Assert.Equal((0, 1), (bottomText.Draws, topText.Draws));

        // A state's direct init (as BuildFacilitiesState calls its parent's) changes the screen palette too.
        var revision = stack.Revision;
        bottom.Init();
        Assert.Same(bottom.Palette, stack.Palette);
        Assert.Equal(revision + 1, stack.Revision);
        stack.SetPalette(bottom.Palette);
        Assert.Equal(revision + 1, stack.Revision);
        context.ScreenPalette!(top.Palette);
        Assert.Same(top.Palette, stack.Palette);
        Assert.Equal(revision + 2, stack.Revision);
    }

    [Fact]
    public void ResizeRecomputesTheBattlescapeBaseAndFloorsTheWidthAndPassesTheDeltasUp()
    {
        var context = NewContext();
        var display = new Display(context, new DisplaySettings { AllowResize = true, BattlescapeScale = 5, GeoscapeScale = 5 });
        var lower = new DeltaState(context, 10);
        var upper = new DeltaState(context, 0);
        display.Resize(100, 500, [lower, upper]);
        Assert.Equal((320, 500), (display.Settings.DisplayWidth, display.Settings.DisplayHeight));
        Assert.Equal((320, 500), display.BattlescapeBase);
        Assert.Equal((0, 10), (lower.SeenX, upper.SeenX));
    }

    [Fact]
    public void SlowTickKeepsTheLastTickShiftedIn32Bits()
    {
        // Past 2^28 ms the shifted tick no longer fits the reference's Uint32 old_time: the next difference jumps.
        uint ticks = 1u << 28;
        var clock = new SlowTickClock(() => ticks);
        clock.Now();
        var before = clock.Now();
        ticks++;
        var after = clock.Now();
        Assert.Equal((ulong)(1u << 28) + 1, after - (ulong)before);
    }

    private static Display Reset(DisplaySettings settings, int baseWidth, int baseHeight)
    {
        var display = new Display(NewContext(), settings) { BaseWidth = baseWidth, BaseHeight = baseHeight };
        display.ResetDisplay();
        return display;
    }

    private static ScreenContext NewContext() => new(WidgetsTests.SharedContext.Value.Content);

    private sealed class DeltaState(ScreenContext context, int change) : ScreenState(context)
    {
        public int SeenX { get; private set; }

        public override void Resize(ref int deltaX, ref int deltaY)
        {
            SeenX = deltaX;
            deltaX += change;
        }
    }

    private sealed class CountingText() : Text(10, 10)
    {
        public int Draws { get; private set; }

        public override void Draw() => Draws++;
    }

    private sealed class PressedSurface() : InteractiveSurface(1, 1)
    {
        public bool IsPressed { get; private set; }

        public void Press() => IsPressed = true;

        public override void Unpress()
        {
            base.Unpress();
            IsPressed = false;
        }
    }

    private sealed class ResizeState(ScreenContext context) : ScreenState(context)
    {
        public int Resized { get; private set; }

        public override void Resize(ref int deltaX, ref int deltaY) => Resized++;
    }

    private sealed class RecordingState : ScreenState
    {
        public RecordingState(ScreenContext context, byte red) : base(context)
        {
            var colors = new Rgba32[IndexedPalette.ColorCount];
            colors[0] = new Rgba32(red, 0, 0);
            SetStatePalette(colors, 0);
        }

        public int Inits { get; private set; }

        public int Thinks { get; private set; }

        public int Handles { get; private set; }

        public ScreenCompositor? PopOnHandle { get; set; }

        public override void Init()
        {
            base.Init();
            Inits++;
        }

        public override void Think() => Thinks++;

        public override void Handle(InterfaceAction action)
        {
            Handles++;
            if (PopOnHandle is { } stack)
            {
                PopOnHandle = null;
                stack.Pop();
            }
        }
    }

    private sealed class FilledSurface : Surface
    {
        public FilledSurface(int width, int height, int x, int y, byte color) : base(width, height, x, y) => Buffer!.Clear(color);
    }
}
