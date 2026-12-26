using System.Globalization;
using Oxce.Core.Graphics;
using Oxce.Core.Options;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Platform.Sdl;
using Oxce.Rendering;
using Xunit;

namespace Oxce.UnitTests.Platform;

/// <summary>When a frame is another than the one the window shows, and so presented: each thing it is judged by alone, then the host's own loop.</summary>
public sealed class ShownFrameTests
{
    private static readonly FramePlace Place = new(10, 20, 640, 400, 660, 440);
    private static readonly IndexedPalette Gray = IndexedPalette.CreateGrayscale();

    private static (ShownFrame Shown, IndexedSurface Frame) Show(int width = 8, int height = 4)
    {
        var (shown, frame) = (new ShownFrame(), new IndexedSurface(width, height));
        Assert.True(shown.Take(frame, Gray, Place));
        Assert.False(shown.Take(frame, Gray, Place));
        return (shown, frame);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(7, 3)]
    public void APixelDrawnInTheSameSurfaceIsAnotherFrameOnce(int x, int y)
    {
        // The compositor returns one surface for every frame, as the battle's map animates in it.
        var (shown, frame) = Show();
        frame.SetPixel(x, y, 1);
        Assert.True(shown.Take(frame, Gray, Place));
        Assert.False(shown.Take(frame, Gray, Place));
        frame.SetPixel(x, y, 0);
        Assert.True(shown.Take(frame, Gray, Place));
        Assert.False(shown.Take(frame, Gray, Place));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(255)]
    public void AnotherPaletteIsAnotherFrameAndAnEqualOneIsNot(int index)
    {
        var (shown, frame) = Show();
        var changed = Gray.WithColors(index, [new Rgba32(1, 2, 3)]);
        Assert.True(shown.Take(frame, changed, Place));
        Assert.False(shown.Take(frame, new IndexedPalette(changed.Colors), Place));
        Assert.True(shown.Take(frame, Gray, Place));
    }

    [Fact]
    public void AFrameOfAnotherSizeIsAnotherEvenWithAsManyPixels()
    {
        var (shown, _) = Show();
        var turned = new IndexedSurface(4, 8);
        Assert.True(shown.Take(turned, Gray, Place));
        Assert.False(shown.Take(turned, Gray, Place));
        var larger = new IndexedSurface(8, 8);
        Assert.True(shown.Take(larger, Gray, Place));
        Assert.False(shown.Take(larger, Gray, Place));
        larger.SetPixel(7, 7, 1);
        Assert.True(shown.Take(larger, Gray, Place));
        var lower = new IndexedSurface(8, 2);
        Assert.True(shown.Take(lower, Gray, Place));
        Assert.False(shown.Take(lower, Gray, Place));
    }

    [Fact]
    public void AFrameAtAnotherPlaceIsAnother()
    {
        var (shown, frame) = Show();
        foreach (var place in new[]
        {
            Place with { X = 11 }, Place with { Y = 21 }, Place with { Width = 320 }, Place with { Height = 200 }, Place with { OutputWidth = 700 }, Place with { OutputHeight = 480 },
        })
        {
            Assert.True(shown.Take(frame, Gray, place), place.ToString());
            Assert.False(shown.Take(frame, Gray, place), place.ToString());
            Assert.True(shown.Take(frame, Gray, Place), place.ToString());
        }
    }

    [Fact]
    public void ALostFrameIsShownAgainOnce()
    {
        var (shown, frame) = Show();
        shown.Lose();
        Assert.True(shown.Take(frame, Gray, Place));
        Assert.False(shown.Take(frame, Gray, Place));
    }

    [Fact]
    public void TheHostPresentsAChangedOrLostFrameOnceAndAnIdleScreenNever()
    {
        // SDL's own library is beside the tests only where a pinned one is staged for the application, on Windows; the tests above need none.
        Assert.SkipUnless(OperatingSystem.IsWindows() && File.Exists(Path.Combine(AppContext.BaseDirectory, "SDL3.dll")), "SDL3.dll is not staged beside the tests.");
        // No window on the screen. SDL reads the variables when it is first used, and nothing else in these tests opens its video.
        Environment.SetEnvironmentVariable("SDL_VIDEO_DRIVER", "dummy");
        Environment.SetEnvironmentVariable("SDL_RENDER_DRIVER", "software");
        var surface = new IndexedSurface(320, 200);
        var app = SdlIndexedFramePresenter.CreateApp(surface, Gray, 2, SdlScreenHost.Ticks);
        var changed = Gray.WithColors(0, [new Rgba32(1, 2, 3)]);
        (string Name, Action Change, int Presented)[] steps =
        [
            ("start", static () => { }, 1),
            ("idle", static () => { }, 0),
            ("pixel", () => surface.SetPixel(319, 199, 9), 1),
            ("palette", () => app.Compositor.SetPalette(changed), 1),
            ("equal palette", () => app.Compositor.SetPalette(new IndexedPalette(changed.Colors)), 0),
            // The window moves and keeps its size: SDL's event is all that tells it.
            ("moved", () => Move(40), 1),
            ("idle after", static () => { }, 0),
        ];
        var presented = new List<(string, int)>();
        var (pass, before) = (0, 0);
        // Without a limit of frames every pass draws; a window's event may take one more to arrive.
        const int passes = 5;
        SdlScreenHost host = null!;
        host = new SdlScreenHost(app, new SdlWindowOptions("test") { MaximumRunTime = TimeSpan.FromSeconds(30) })
        {
            WindowOpened = () => Move(20),
            ExitRequested = () =>
            {
                if (pass % passes == 0)
                {
                    if (pass != 0) presented.Add((steps[pass / passes - 1].Name, host.PresentedFrames - before));
                    if (pass / passes == steps.Length) return true;
                    before = host.PresentedFrames;
                    steps[pass / passes].Change();
                }
                pass++;
                return false;
            },
        };
        host.Run(TestContext.Current.CancellationToken);

        Assert.Equal("dummy", host.LastRunDiagnostics!.VideoDriver);
        Assert.Equal(steps.Select(static step => (step.Name, step.Presented)), presented);

        void Move(int x) => app.ChangeOptions(app.Options.With("FPS", "0").With("rootWindowedMode", "true").With("windowedModePositionX", x.ToString(CultureInfo.InvariantCulture)), battle: false);
    }
}
