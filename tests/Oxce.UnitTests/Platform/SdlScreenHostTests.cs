using Oxce.Core.Options;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Platform.Sdl;
using Oxce.Rendering;
using Oxce.UnitTests.Engine;
using Xunit;

namespace Oxce.UnitTests.Platform;

/// <summary>The SDL host of a screen app (Phase 8 branch 1 S13c): its window flags, the frame's place in pixels, the pointer's mapping.</summary>
public sealed class SdlScreenHostTests
{
    [Fact]
    public void WindowFlagsAlwaysAskForHighPixelDensityAndFollowTheMode()
    {
        Assert.Equal(0x2000UL, SdlScreenHost.WindowFlags(new ScreenWindowMode(false, false, false, 640, 400, null, false)));
        Assert.Equal(0x2031UL, SdlScreenHost.WindowFlags(new ScreenWindowMode(true, true, true, 640, 400, null, true)));
        Assert.Equal(0x2020UL, SdlScreenHost.WindowFlags(new ScreenWindowMode(false, false, true, 640, 400, null, false)));
    }

    [Fact]
    public void TheWindowsCloseAndThePlatformsQuitShortcutEndTheGame()
    {
        // CrossPlatform::isQuitShortcut turns the key into SDL_QUIT before any state sees it.
        var altF4 = GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, DesktopQuitShortcut.F4Key, InputKeyModifiers.LeftAlt);
        Assert.True(SdlScreenHost.EndsGame(GameInputEvent.Simple(GameInputEventKind.QuitRequested, 0, 1), DesktopPlatform.Other));
        Assert.True(SdlScreenHost.EndsGame(altF4, DesktopPlatform.Windows));
        Assert.False(SdlScreenHost.EndsGame(altF4, DesktopPlatform.MacOS));
        Assert.False(SdlScreenHost.EndsGame(altF4 with { Modifiers = InputKeyModifiers.None }, DesktopPlatform.Windows));
        Assert.True(SdlScreenHost.EndsGame(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, DesktopQuitShortcut.QKey, InputKeyModifiers.LeftGui), DesktopPlatform.MacOS));
    }

    [Fact]
    public void ANewWindowGetsItsMinimumSizeWhenResizableThenItsPosition()
    {
        Assert.Equal([SdlScreenHost.WindowStep.MinimumSize, SdlScreenHost.WindowStep.Position],
            SdlScreenHost.CreationSteps(new ScreenWindowMode(false, false, true, 640, 400, (1, 2), false)));
        Assert.Equal([SdlScreenHost.WindowStep.Centre],
            SdlScreenHost.CreationSteps(new ScreenWindowMode(false, true, false, 640, 400, null, true)));
        Assert.Empty(SdlScreenHost.CreationSteps(new ScreenWindowMode(false, false, false, 640, 400, null, false)));
    }

    [Fact]
    public void AModeChangeSetsFullscreenAndBackInAWindowItsBorderResizabilitySizeAndPosition()
    {
        Assert.Equal([SdlScreenHost.WindowStep.Fullscreen],
            SdlScreenHost.ModeSteps(new ScreenWindowMode(true, true, true, 640, 400, null, false)));
        Assert.Equal(
            [SdlScreenHost.WindowStep.Fullscreen, SdlScreenHost.WindowStep.Bordered, SdlScreenHost.WindowStep.Resizable,
                SdlScreenHost.WindowStep.Size, SdlScreenHost.WindowStep.MinimumSize, SdlScreenHost.WindowStep.Position],
            SdlScreenHost.ModeSteps(new ScreenWindowMode(false, false, true, 640, 400, (5, 6), false)));
        Assert.Equal(
            [SdlScreenHost.WindowStep.Fullscreen, SdlScreenHost.WindowStep.Bordered, SdlScreenHost.WindowStep.Resizable,
                SdlScreenHost.WindowStep.Size, SdlScreenHost.WindowStep.Centre],
            SdlScreenHost.ModeSteps(new ScreenWindowMode(false, true, false, 640, 400, null, true)));
    }

    [Fact]
    public void TheDisplayModesHaveEachSizeOnceInTheirOrder() =>
        // SDL has 1920x1080 at two refresh rates, and 640x480 in two pixel formats.
        Assert.Equal([(1920, 1080), (1920, 800), (640, 480)],
            SdlScreenHost.EachSizeOnce([(1920, 1080), (1920, 1080), (1920, 800), (640, 480), (640, 480)]));

    [Fact]
    public void TheTextureIsRecreatedOnlyWhenTheFramesSizeChanges()
    {
        Assert.True(SdlScreenHost.NeedsTexture(false, 0, 0, 320, 200));
        Assert.False(SdlScreenHost.NeedsTexture(true, 320, 200, 320, 200));
        Assert.True(SdlScreenHost.NeedsTexture(true, 320, 200, 640, 400));
        Assert.True(SdlScreenHost.NeedsTexture(true, 320, 200, 320, 240));
    }

    [Fact]
    public void TheDestinationIsMultipliedByThePixelDensity()
    {
        var fit = new DisplayFit(1000, 400, 2, 2, 0, 0, 180, 180, 0, 180);
        var rect = SdlScreenHost.ToPixels(fit, 1000, 400, 2000, 800);
        Assert.Equal((360f, 0f, 1280f, 800f), (rect.X, rect.Y, rect.W, rect.H));
        rect = SdlScreenHost.ToPixels(fit, 1000, 400, 1000, 400);
        Assert.Equal((180f, 0f, 640f, 400f), (rect.X, rect.Y, rect.W, rect.H));
    }

    [Fact]
    public void AFrameIsShownInTheHostWithoutTheGamesContentUntilEsc()
    {
        var surface = new IndexedSurface(160, 100);
        surface.SetPixel(159, 99, 9);
        var palette = IndexedPalette.CreateGrayscale();
        var app = SdlIndexedFramePresenter.CreateApp(surface, palette, 4, () => 0);
        Assert.Equal((640, 400), (app.WindowMode.Width, app.WindowMode.Height));
        app.BeginCycle();
        var frame = app.Compositor.Draw();
        Assert.Equal((160, 100, 9), (frame.Width, frame.Height, frame.GetPixel(159, 99)));
        Assert.Equal((0, 0, 640, 400), app.Placement.Destination);
        Assert.Equal(palette[9], app.Compositor.Palette[9]);
        app.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, DesktopQuitShortcut.EscapeKey, InputKeyModifiers.None));
        app.FlushInput();
        Assert.Empty(app.Compositor.States);
    }

    [Theory]
    [InlineData(0x202u, true)] // shown
    [InlineData(0x204u, true)] // exposed
    [InlineData(0x207u, true)] // pixel size changed
    [InlineData(0x20bu, true)] // restored
    [InlineData(0x2000u, true)] // render targets reset
    [InlineData(0x2001u, true)] // render device reset
    [InlineData(0x100u, false)] // quit
    [InlineData(0x300u, false)] // key down
    [InlineData(0x400u, false)] // mouse motion
    public void AnUnchangedFrameIsPresentedAgainOnlyAfterAnEventThatMayLoseIt(uint eventType, bool loses) =>
        Assert.Equal(loses, SdlScreenHost.LosesFrame(eventType));
}
