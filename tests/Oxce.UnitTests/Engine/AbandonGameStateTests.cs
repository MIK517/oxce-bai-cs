using Oxce.Engine.Audio;
using Oxce.Engine.Menus;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>Leaving a campaign for the main menu (Phase 8 branch 2 S5).</summary>
public sealed class AbandonGameStateTests
{
    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_ABANDON_GAME_QUESTION"] = "ABANDON?",
        ["STR_YES"] = "YES",
        ["STR_NO"] = "NO",
        ["STR_OK"] = "OK",
    };

    private readonly MenuApplication _application = new();
    private readonly ScreenHarness _harness = new(strings: Strings);

    [Fact]
    public void TheWindowIsTheReferencesLayoutInItsCategorysColours()
    {
        var state = Open(OptionsOrigin.Geoscape);
        Assert.Equal(
        [
            "#0 genericWindow Window 20,20 216x160 visible color=41 innerColor=0",
            "#1 genericButton2 TextButton 38,140 50x20 visible color=42 textColor=42 \"YES\"",
            "#2 genericButton2 TextButton 168,140 50x20 visible color=42 textColor=42 \"NO\"",
            "#3 genericText Text 25,70 206x17 visible color=43 secondaryColor=43 \"ABANDON?\"",
        ], _harness.Dump().Split('\n').Where(static line => line.StartsWith('#')));
        Assert.False(state.IsScreen);
        _harness.MatchSnapshot(TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", "AbandonGame.png"));
    }

    [Fact]
    public void InABattleItIsCentredInTheBattlesPaletteAndHighContrast()
    {
        var geoscape = Open(OptionsOrigin.Geoscape);
        var state = _harness.Push(context => new AbandonGameState(context, _application, OptionsOrigin.Battlescape, battleDepth: 0));
        ErrorMessageStateTests.OpenWindow(_harness);
        Assert.Equal((52, 70, 200, 57), (state.Window.X, state.Yes.X, state.No.X, state.Title.X));
        var battle = _harness.Context.Content.GetPalette("PAL_BATTLESCAPE").Colors;
        Assert.Equal(battle[100], state.Palette[100]);
        Assert.NotEqual(geoscape.Palette[100], state.Palette[100]);
        // applyBattlescapeTheme's colour.
        Assert.Equal(((byte)44, (byte)44, (byte)44), (state.Window.Color, state.Yes.Color, state.Title.Color));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void YesOpensTheMainMenuAloneAndClosesTheCampaign(bool key)
    {
        var state = Open(OptionsOrigin.Geoscape);
        _harness.App.Display.BaseWidth = 400;
        _harness.App.Display.ResetDisplay();
        Assert.Equal(400, _harness.Context.BaseWidth);
        if (key) _harness.Key("keyOk");
        else _harness.Click(state.Yes);
        Assert.IsType<MainMenuState>(Assert.Single(_harness.Compositor.States));
        Assert.Equal((1, 320), (_application.Closes, _harness.Context.BaseWidth));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NoReturnsToTheGame(bool key)
    {
        var below = _harness.Push(context => new MainMenuState(context, _application));
        var state = Open(OptionsOrigin.Geoscape);
        if (key) _harness.Key("keyCancel");
        else _harness.Click(state.No);
        Assert.Same(below, _harness.Top);
        Assert.Equal(0, _application.Closes);
    }

    [Fact]
    public void AnIronmanCampaignIsLeftOnlyAfterItsSave()
    {
        _application.Ironman = true;
        _application.SaveFailure = "DISK FULL";
        var state = Open(OptionsOrigin.Battlescape);
        _harness.Click(state.Yes);
        Assert.IsType<SaveGameState>(_harness.Top);
        Assert.Equal(0, _application.Closes);
        _harness.Advance(10, 12);
        // The battle's own menu also saves with the geoscape's colours, as in the reference.
        Assert.Equal(34, Assert.IsType<ErrorMessageState>(_harness.Top).Window.Color);
        Assert.Equal((0, new SaveRequest(SaveKind.IronmanEnd)), (_application.Closes, Assert.Single(_application.Saved)));
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Key("keyOk");
        Assert.Same(state, _harness.Top);

        _application.SaveFailure = null;
        _harness.App.Display.BaseWidth = 400;
        _harness.App.Display.ResetDisplay();
        _harness.Click(state.Yes);
        _harness.Advance(10, 12);
        Assert.IsType<MainMenuState>(Assert.Single(_harness.Compositor.States));
        Assert.Equal((1, 320), (_application.Closes, _harness.Context.BaseWidth));
    }

    /// <summary>AbandonGameState::btnYesClick: also of an ironman campaign, which is saved first.</summary>
    [Theory]
    [InlineData(OptionsOrigin.Battlescape, false, true)]
    [InlineData(OptionsOrigin.Battlescape, true, true)]
    [InlineData(OptionsOrigin.Geoscape, false, false)]
    public void YesOverABattleStopsItsAmbience(OptionsOrigin origin, bool ironman, bool stops)
    {
        using var audio = new AudioService(static () => null);
        _harness.Context.Audio = audio;
        _application.Ironman = ironman;
        audio.LoopAmbience("BATTLE.CAT", 1);
        audio.AmbientVolume = 0.8;
        Open(origin);
        Assert.Equal(0.8, audio.AmbientVolume);
        _harness.Key("keyOk");
        Assert.Equal((stops ? 2 : 1, stops ? null : 0.8), (audio.Cues.Count(static cue => cue.Bus == AudioBus.Ambient), audio.AmbientVolume));
    }

    private AbandonGameState Open(OptionsOrigin origin)
    {
        var state = _harness.Push(context => new AbandonGameState(context, _application, origin));
        ErrorMessageStateTests.OpenWindow(_harness);
        return state;
    }
}
