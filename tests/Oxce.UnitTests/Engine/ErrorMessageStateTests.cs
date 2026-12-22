using Oxce.Core.Graphics;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary><see cref="ErrorMessageState"/>, the message every menu opens (Phase 8 branch 2 S4).</summary>
public sealed class ErrorMessageStateTests
{
    private static readonly Dictionary<string, string> Strings = new() { ["STR_OK"] = "OK" };

    private static readonly IndexedPalette Below = new([.. Enumerable.Range(0, 256).Select(static index => new Rgba32((byte)index, 1, 2))]);

    [Fact]
    public void TheMenusMessageHasTheReferencesLayoutInTheCategorysColours()
    {
        var harness = new ScreenHarness(strings: Strings);
        var state = harness.Push(context => ErrorMessageState.ForMenu(context, "IT FAILED", Below));
        OpenWindow(harness);
        Assert.Equal(
        [
            "#0 - Window 32,20 256x160 visible color=34 innerColor=0",
            "#1 - TextButton 100,154 120x18 visible color=34 textColor=34 \"OK\"",
            "#2 - Text 37,50 246x80 visible color=34 secondaryColor=34 \"IT FAILED\"",
        ], harness.Dump().Split('\n').Where(static line => line.StartsWith('#')));
        Assert.False(state.IsScreen);
        // The palette of the state below, with block 3 of BACKPALS.DAT at 224.
        var palette = harness.Compositor.Palette;
        Assert.Equal((Below[0], Below[223], Below[240], Below[255]), (palette[0], palette[223], palette[240], palette[255]));
        var block = harness.Context.Content.GetPalette("BACKPALS.DAT").Colors;
        for (var index = 0; index < 16; index++) Assert.Equal(block[48 + index], palette[(byte)(224 + index)]);
        harness.MatchSnapshot(TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", "ErrorMessage.png"));
    }

    [Theory]
    [InlineData("keyOk")]
    [InlineData("keyCancel")]
    [InlineData(null)]
    public void OkAndItsKeysClose(string? key)
    {
        var harness = new ScreenHarness(strings: Strings);
        var below = harness.Push(static context => new ErrorMessageState(context, "BELOW", Below, 1, "BACK01.SCR", 0));
        var state = harness.Push(static context => new ErrorMessageState(context, "ABOVE", Below, 1, "BACK01.SCR", 0));
        OpenWindow(harness);
        if (key is null) harness.Click(state.Ok);
        else harness.Key(key);
        Assert.Same(below, harness.Top);
    }

    [Fact]
    public void WithoutABlockTheMessageIsABattlesInHighContrast()
    {
        var harness = new ScreenHarness(strings: Strings);
        var plain = harness.Push(static context => new ErrorMessageState(context, "TEXT", Below, 256 + 7, "TAC00.SCR", 0, 9));
        OpenWindow(harness);
        Assert.Equal(((byte)7, (byte)7, (byte)9), (plain.Window.Color, plain.Message.Color, plain.Message.SecondaryColor));
        var normal = ScreenHarness.FrameHash(harness.Frame(), Below);
        harness.Compositor.Pop();

        harness.Push(static context => new ErrorMessageState(context, "TEXT", Below, 7, "TAC00.SCR", -1, 9));
        OpenWindow(harness);
        for (var index = 0; index < 256; index++) Assert.Equal(Below[(byte)index], harness.Compositor.Palette[(byte)index]);
        Assert.NotEqual(normal, ScreenHarness.FrameHash(harness.Frame(), Below));
    }

    /// <summary>The popup's steps, one for each pass at the most.</summary>
    internal static void OpenWindow(ScreenHarness harness)
    {
        for (var step = 0; step < 40; step++) harness.Advance(50);
    }
}
