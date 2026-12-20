using Oxce.Core.Options;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The menu over the running game (Phase 8 branch 2 S8).</summary>
public sealed class PauseStateTests
{
    private readonly MenuApplication _application = new();
    private readonly ScreenHarness _harness = new(strings: ListSaveStateTests.Strings);

    [Fact]
    public void TheWindowIsTheReferencesLayoutInItsCategorysColours()
    {
        var state = Open();
        Assert.Equal(
        [
            "#0 window Window 20,20 216x160 visible color=56 innerColor=0",
            "#1 button TextButton 38,52 180x18 visible color=57 textColor=58 \"LOAD\"",
            "#2 button TextButton 38,74 180x18 visible color=57 textColor=58 \"SAVE\"",
            "#3 button TextButton 38,96 180x18 visible color=57 textColor=58 \"ABANDON\"",
            "#4 button TextButton 38,122 180x18 visible color=57 textColor=58 \"GAME OPTIONS\"",
            "#5 button TextButton 38,150 180x18 visible color=57 textColor=58 \"CANCEL\"",
            "#6 text Text 25,32 206x17 visible color=59 secondaryColor=59 \"OPTIONS\"",
            "#7 text Text 20,11 216x9 visible color=59 secondaryColor=59 \"OXCE .NET 1.0.0\"",
        ], _harness.Dump().Split('\n').Where(static line => line.StartsWith('#')));
        Assert.False(state.IsScreen);
        _harness.MatchSnapshot(TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", "Pause.png"));
    }

    [Theory]
    // The player's turn; a side that is not his; something that still runs.
    [InlineData(false, true, false, true, true, true, true)]
    [InlineData(false, false, false, true, false, true, true)]
    [InlineData(false, true, true, true, false, true, false)]
    [InlineData(true, true, false, false, false, true, true)]
    [InlineData(true, false, false, false, false, false, true)]
    [InlineData(true, true, true, false, false, false, false)]
    public void InABattleWhatCannotBeDoneNowIsHidden(bool ironman, bool playerTurn, bool busy, bool load, bool save, bool abandon, bool options)
    {
        _application.Ironman = ironman;
        var geoscape = Open();
        var state = Open(new BattleMenuState(0, playerTurn, busy));
        Assert.Equal((load, save, abandon, options, true), (state.Load.Visible, state.Save.Visible, state.Abandon.Visible, state.Options.Visible, state.Cancel.Visible));
        Assert.Equal((52, 70), (state.Window.X, state.Load.X));
        Assert.Equal(_harness.Context.Content.GetPalette("PAL_BATTLESCAPE").Colors[100], state.Palette[100]);
        Assert.NotEqual(geoscape.Palette[100], state.Palette[100]);
        // applyBattlescapeTheme's colour.
        Assert.Equal(((byte)44, (byte)44), (state.Window.Color, state.Title.Color));
    }

    [Theory]
    [InlineData(false, "ABANDON")]
    [InlineData(true, "SAVE AND ABANDON")]
    public void AnIronmanCampaignIsSavedWhenItIsLeft(bool ironman, string abandon)
    {
        _application.Ironman = ironman;
        var state = Open();
        Assert.Equal((!ironman, !ironman, abandon), (state.Load.Visible, state.Save.Visible, state.Abandon.Content));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachButtonOpensItsScreenInTheSameSection(bool inBattle)
    {
        var state = Open(inBattle ? new BattleMenuState(0, PlayerTurn: true, Busy: false) : null);
        var x = inBattle ? 52 : 20;
        _harness.Click(state.Load);
        Assert.Equal(state.Palette[100], Assert.IsType<ListLoadState>(_harness.Top).Palette[100]);
        _harness.Compositor.Pop();
        _harness.Click(state.Save);
        Assert.Equal(state.Palette[100], Assert.IsType<ListSaveState>(_harness.Top).Palette[100]);
        _harness.Compositor.Pop();
        _harness.Click(state.Abandon);
        Assert.Equal(x, Assert.IsType<AbandonGameState>(_harness.Top).Window.X);
        _harness.Compositor.Pop();
        _application.Options = new GameOptions(_harness.App, static () => UserOptions.Defaults, static _ => { });
        _harness.Click(state.Options);
        // The section's own page, with a draft begun.
        OptionsBaseState page = inBattle ? Assert.IsType<OptionsBattlescapeState>(_harness.Top) : Assert.IsType<OptionsGeoscapeState>(_harness.Top);
        Assert.Equal((inBattle ? OptionsOrigin.Battlescape : OptionsOrigin.Geoscape, state.Palette[100]), (page.Origin, page.Palette[100]));
        Assert.Equal(640, _application.Options.Draft.GetInt("displayWidth"));
        _harness.Click(page.Cancel);
        Assert.Same(state, _harness.Top);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(1)]
    public void TheScreensItOpensHaveItsSectionAndItsBattlesDepth(int? depth)
    {
        var origin = depth is null ? OptionsOrigin.Geoscape : OptionsOrigin.Battlescape;
        var state = Open(depth is { } level ? new BattleMenuState(level, PlayerTurn: true, Busy: false) : null);
        Check(state.Load, context => new ListLoadState(context, _application, origin, depth), static opened => opened.Window);
        Check(state.Save, context => new ListSaveState(context, _application, origin, depth), static opened => opened.Window);
        _application.Options = new GameOptions(_harness.App, static () => UserOptions.Defaults, static _ => { });
        _application.Options.Begin();
        if (depth is null) Check(state.Options, context => new OptionsGeoscapeState(context, _application, origin, depth), static opened => opened.Window);
        else Check(state.Options, context => new OptionsBattlescapeState(context, _application, origin, depth), static opened => opened.Window);
        Check(state.Abandon, context => new AbandonGameState(context, _application, origin, depth), static opened => opened.Window);

        void Check<T>(TextButton button, Func<ScreenContext, T> expected, Func<T, Window> window) where T : ScreenState
        {
            var wanted = _harness.Push(expected);
            _harness.Cycle();
            var colors = (window(wanted).Color, window(wanted).X, wanted.Palette[1], wanted.Palette[15], wanted.Palette[100]);
            _harness.Compositor.Pop();
            _harness.Cycle();
            _harness.Click(button);
            var opened = Assert.IsType<T>(_harness.Top);
            _harness.Cycle();
            Assert.Equal(colors, (window(opened).Color, window(opened).X, opened.Palette[1], opened.Palette[15], opened.Palette[100]));
            _harness.Compositor.Pop();
            _harness.Cycle();
        }
    }

    [Theory]
    [InlineData(false, "keyCancel")]
    [InlineData(false, "keyGeoOptions")]
    [InlineData(true, "keyCancel")]
    [InlineData(true, "keyBattleOptions")]
    [InlineData(false, null)]
    public void CancelAndTheKeyThatOpenedItCloseIt(bool inBattle, string? key)
    {
        var harness = new ScreenHarness(strings: ListSaveStateTests.Strings, options: UserOptions.Defaults.With("keyGeoOptions", "111").With("keyBattleOptions", "112"));
        var below = harness.Push(context => new MainMenuState(context, _application));
        var state = harness.Push(context => new PauseState(context, _application, inBattle ? new BattleMenuState(0, true, false) : null));
        ErrorMessageStateTests.OpenWindow(harness);
        // The other section's key is not its own.
        harness.Key(inBattle ? "keyGeoOptions" : "keyBattleOptions");
        Assert.Same(state, harness.Top);
        if (key is null) harness.Click(state.Cancel);
        else harness.Key(key);
        Assert.Same(below, harness.Top);
    }

    private PauseState Open(BattleMenuState? battle = null)
    {
        var state = _harness.Push(context => new PauseState(context, _application, battle));
        ErrorMessageStateTests.OpenWindow(_harness);
        return state;
    }
}
