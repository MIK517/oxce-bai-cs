using Oxce.Engine.Menus;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The question before a save whose mods are not active is loaded (Phase 8 branch 2 S7).</summary>
public sealed class ConfirmLoadStateTests
{
    private readonly MenuApplication _application = new();
    private readonly ScreenHarness _harness = new(strings: ListLoadStateTests.Strings);

    [Fact]
    public void TheWindowIsTheReferencesLayoutInItsCategorysColours()
    {
        Open(OptionsOrigin.Menu);
        Assert.Equal(
        [
            "#0 confirmLoad Window 52,50 216x100 visible color=53 innerColor=0",
            "#1 confirmLoad TextButton 70,120 50x20 visible color=53 textColor=53 \"YES\"",
            "#2 confirmLoad TextButton 200,120 50x20 visible color=53 textColor=53 \"NO\"",
            "#3 confirmLoad Text 58,60 204x58 visible color=53 secondaryColor=53 \"MODS MISSING?\"",
        ], _harness.Dump().Split('\n').Where(static line => line.StartsWith('#')));
        _harness.MatchSnapshot(TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", "ConfirmLoad.png"));
    }

    [Fact]
    public void InABattleItIsInTheBattlesPaletteAndTheme()
    {
        var state = Open(OptionsOrigin.Battlescape, battleDepth: 0);
        Assert.Equal(_harness.Context.Content.GetPalette("PAL_BATTLESCAPE").Colors[100], state.Palette[100]);
        Assert.NotEqual(53, state.Window.Color);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void YesLoadsTheSaveInThisWindowsPlace(bool key)
    {
        var below = _harness.Push(context => new MainMenuState(context, _application));
        var state = Open(OptionsOrigin.Menu);
        if (key) _harness.Key("keyOk");
        else _harness.Click(state.Yes);
        Assert.Equal([below, Assert.IsType<LoadGameState>(_harness.Top)], _harness.Compositor.States);
        Assert.Equal(state.Palette[230], _harness.Top.Palette[230]);
        _harness.Advance(10, 12);
        Assert.Equal(["a.sav"], _application.Loaded);
    }

    [Fact]
    public void TheLoadHasTheQuestionsOrigin()
    {
        Open(OptionsOrigin.Battlescape, battleDepth: 0);
        _harness.Key("keyOk");
        // The battlescape category's textLoad; the geoscape's is 45.
        Assert.Equal(55, Assert.IsType<LoadGameState>(_harness.Top).Status.Color);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NoReturnsWithoutALoad(bool key)
    {
        var below = _harness.Push(context => new MainMenuState(context, _application));
        var state = Open(OptionsOrigin.Menu);
        if (key) _harness.Key("keyCancel");
        else _harness.Click(state.No);
        _harness.Advance(10, 12);
        Assert.Same(below, _harness.Top);
        Assert.Empty(_application.Loaded);
    }

    private ConfirmLoadState Open(OptionsOrigin origin, int? battleDepth = null)
    {
        var state = _harness.Push(context => new ConfirmLoadState(context, _application, origin, "a.sav", battleDepth));
        ErrorMessageStateTests.OpenWindow(_harness);
        return state;
    }
}
