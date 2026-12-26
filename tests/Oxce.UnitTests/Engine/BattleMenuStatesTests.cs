using System.Globalization;
using System.Reflection;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Widgets;
using Oxce.FixtureSupport;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The windows over the battlescape's panel (Phase 8 branch 3 S17), with the places and colours of the reference's <c>PrimeGrenadeState.cpp</c> and <c>ActionMenuItem.cpp</c>. <c>BattlescapePlayTests</c> plays with them.</summary>
public sealed class BattleMenuStatesTests
{
    [Fact]
    public void TheFuseWindowHasItsTwentyFourNumbersInPlace()
    {
        var harness = new ScreenHarness(BattlePanelFixture.Load([]).Content, strings: new Dictionary<string, string> { ["STR_SET_TIMER"] = "TIMER" });
        var window = harness.Push(static context => new PrimeGrenadeState(context, 0, static _ => { }));
        Assert.False(window.IsScreen);
        Assert.Equal((65, 45, 192, 93), Place(window.Background));
        Assert.Equal((65, 37, 192, 27), Place(window.Frame));
        Assert.Equal(((65, 44, 192, 24), "TIMER"), (Place(window.Title), window.Title.Content));
        Assert.Equal(Enumerable.Range(0, 24).Select(static index => (66 + index % 8 * 24, 64 + index / 8 * 25, 22, 22)), window.Buttons.Select(Place));
        // Each number is on the stack after its button, one pixel right and three down.
        foreach (var (button, index) in window.Buttons.Select(static (button, index) => (button, index)))
        {
            var number = Assert.IsType<Text>(window.Surfaces[window.Surfaces.ToList().IndexOf(button) + 1]);
            Assert.Equal(((button.X + 1, button.Y + 3, 20, 20), index.ToString(CultureInfo.InvariantCulture)), (Place(number), number.Content));
        }
        var frame = harness.Frame();
        // grenadeBackground's color between the buttons, border around one, color2 in it.
        Assert.Equal((60, 62, 61), (frame.GetPixel(88, 134), frame.GetPixel(66, 64), frame.GetPixel(67, 65)));
    }

    [Fact]
    public void TheFuseWindowIsInTheMiddleAtTheBottomOfALargerScreen()
    {
        var harness = new ScreenHarness(BattlePanelFixture.Load([]).Content, baseWidth: 640, baseHeight: 360);
        var window = harness.Push(static context => new PrimeGrenadeState(context, 0, static _ => { }));
        // centerAllSurfaces and lowerAllSurfaces: half of what the screen has more than 320x200, and half of that again downwards.
        Assert.Equal((65 + 160, 45 + 80 + 40, 192, 93), Place(window.Background));
        Assert.Equal((66 + 160, 64 + 80 + 40, 22, 22), Place(window.Buttons[0]));
    }

    [Theory]
    [InlineData('0', 0)]
    [InlineData('1', 1)]
    [InlineData('2', 2)]
    [InlineData('3', 3)]
    [InlineData('4', -1)]
    [InlineData('q', 0)]
    [InlineData(27, -2)]
    public void TheFuseWindowsKeysAreTheFirstFourNumbersAndQAndCancel(int key, int expected)
    {
        var harness = new ScreenHarness(BattlePanelFixture.Load([]).Content);
        var chosen = new List<int>();
        var dismissed = 0;
        harness.Push(static context => new BattleTestScreen(context));
        var window = harness.Push(context => new PrimeGrenadeState(context, 0, chosen.Add, () => dismissed++));
        harness.KeyCode((uint)key);
        // -1: nothing; -2: closed without a choice. The screen below stays in any case.
        Assert.Equal(expected == -1, ReferenceEquals(harness.Compositor.Top, window));
        Assert.Equal(expected == -1 ? 2 : 1, harness.Compositor.States.Count);
        Assert.Equal(expected < 0 ? [] : [expected], chosen);
        Assert.Equal(expected == -2 ? 1 : 0, dismissed);
    }

    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 12)]
    public void AMenusLineChangesItsColourUnderThePointerByTheGame(bool tftd, int by)
    {
        using var fixture = new TemporaryModFixture($"interfaces:\n  - type: battlescape\n    elements:\n      - {{id: actionMenu, color: 5, color2: 112, border: 97, TFTDMode: {(tftd ? "true" : "false")}}}\n");
        var look = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content.Presentation.GetInterface("battlescape").GetElement("actionMenu");
        var line = (ActionMenuItem)Activator.CreateInstance(typeof(ActionMenuItem), BindingFlags.Instance | BindingFlags.NonPublic, null, new object?[] { 2, 10, 160, look, null }, null)!;
        Assert.Equal((34, 80, 272, 40), Place(line));
        var pointer = InterfaceAction.MouseMotion(0, 0);
        line.MouseIn(pointer);
        Assert.Equal(112 - by, line.FillColor);
        line.MouseOut(pointer);
        Assert.Equal(112, line.FillColor);
        Assert.Equal((10, 13, 140, 13, 210, 13), (line.Description.X, line.Description.Y, line.Accuracy.X, line.Accuracy.Y, line.Cost.X, line.Cost.Y));
    }

    /// <summary>ActionMenuState::init: an item that offers nothing.</summary>
    [Fact]
    public void AMenuWithoutALineClosesAtOnce()
    {
        var harness = new ScreenHarness(BattlePanelFixture.Load([]).Content);
        var dismissed = 0;
        var below = harness.Push(static context => new BattleTestScreen(context));
        var none = Array.CreateInstance(typeof(ActionMenuState).Assembly.GetType("Oxce.Engine.Battlescape.BattleMenuLine", throwOnError: true)!, 0);
        harness.Compositor.Push((ActionMenuState)Activator.CreateInstance(typeof(ActionMenuState), BindingFlags.Instance | BindingFlags.NonPublic, null,
            [harness.Context, none, 0, 160, 0, (Action<ActionMenuState, int>)((_, _) => { }), (Action)(() => dismissed++)], null)!);
        harness.Compositor.BeginCycle();
        Assert.Equal((below, 1), (harness.Compositor.Top, dismissed));
    }

    private static (int X, int Y, int Width, int Height) Place(Surface surface) => (surface.X, surface.Y, surface.Width, surface.Height);

    private sealed class BattleTestScreen(ScreenContext context) : ScreenState(context);
}
