using Oxce.Core.Options;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The main menu and the menus' message over it (Phase 8 branch 2 S4).</summary>
public sealed class MainMenuStateTests
{
    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_OPENXCOM"] = "OPENXCOM{0}",
        ["STR_NEW_GAME"] = "NEW GAME",
        ["STR_NEW_BATTLE"] = "NEW BATTLE",
        ["STR_LOAD_SAVED_GAME"] = "LOAD",
        ["STR_OPTIONS"] = "OPTIONS",
        ["STR_MODS"] = "MODS",
        ["STR_QUIT"] = "QUIT",
        ["STR_UPDATE"] = "UPDATE",
        ["STR_LATEST_VERSION_INFO"] = "LATEST",
        ["STR_OK"] = "OK",
    };

    private readonly MenuApplication _application = new();

    [Fact]
    public void TheMenuIsTheReferencesLayoutInItsCategorysColours()
    {
        var harness = new ScreenHarness(strings: Strings);
        var state = Open(harness);
        var lines = harness.Dump().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("stack MainMenuState", lines[0]);
        Assert.Equal(
        [
            "#0 window Window 32,20 256x160 visible color=30 innerColor=0",
            "#1 button TextButton 64,90 92x20 visible color=31 textColor=32 \"NEW GAME\"",
            "#2 button TextButton 164,90 92x20 visible color=31 textColor=32 \"NEW BATTLE\"",
            "#3 button TextButton 64,118 92x20 visible color=31 textColor=32 \"LOAD\"",
            "#4 button TextButton 164,118 92x20 visible color=31 textColor=32 \"OPTIONS\"",
            "#5 button TextButton 64,146 92x20 visible color=31 textColor=32 \"MODS\"",
            "#6 button TextButton 164,146 92x20 visible color=31 textColor=32 \"QUIT\"",
            "#7 button TextButton 209,27 72x16 invisible color=31 textColor=32 \"UPDATE\"",
            "#8 text Text 0,11 320x17 invisible color=33 secondaryColor=33 \"LATEST\"",
            "#9 text Text 32,45 256x30 visible color=33 secondaryColor=33 \"OPENXCOM 1.0\u0002OXCE .NET 1.0.0\"",
        ], lines.Where(static line => line[0] == '#'));
        Assert.True(state.IsScreen);
        harness.MatchSnapshot(SnapshotPath("MainMenu.png"));
    }

    [Fact]
    public void EachButtonWithoutItsScreenShowsItsRefusalAndOkReturns()
    {
        var harness = new ScreenHarness(strings: Strings);
        var state = Open(harness);
        foreach (var (button, code) in new[]
                 {
                     (state.NewBattle, MainMenuState.NewBattleCode), (state.Mods, MainMenuState.ModsCode),
                 })
        {
            harness.Click(button);
            ErrorMessageStateTests.OpenWindow(harness);
            var message = Assert.IsType<ErrorMessageState>(harness.Top);
            Assert.Equal("Not available yet: " + code, message.Message.Content);
            harness.Click(message.Ok);
            Assert.Same(state, harness.Top);
        }
        Assert.Equal(0, _application.Quits);
    }

    [Fact]
    public void OptionsOpensTheVideoPageOverANewDraft()
    {
        var harness = new ScreenHarness(strings: Strings);
        _application.Options = new GameOptions(harness.App, static () => UserOptions.Defaults, static _ => { });
        var state = Open(harness);
        Assert.Throws<InvalidOperationException>(() => _application.Options.Draft);
        harness.Click(state.Options);
        var page = Assert.IsType<OptionsVideoState>(harness.Top);
        Assert.Equal(2, harness.Compositor.States.Count);
        Assert.Equal(640, _application.Options.Draft.GetInt("displayWidth"));
        harness.Click(page.Cancel);
        Assert.Same(state, harness.Top);
    }

    [Fact]
    public void NewGameOpensTheDifficulties()
    {
        var harness = new ScreenHarness(strings: Strings);
        var state = Open(harness);
        harness.Click(state.NewGame);
        Assert.IsType<NewGameState>(harness.Top);
        Assert.Equal(2, harness.Compositor.States.Count);
    }

    [Fact]
    public void QuitAsksTheApplicationAndNoKeyDoes()
    {
        var harness = new ScreenHarness(strings: Strings);
        var state = Open(harness);
        harness.Key("keyCancel");
        harness.Key("keyOk");
        Assert.Same(state, harness.Top);
        Assert.Equal(0, _application.Quits);
        harness.Click(state.Quit);
        Assert.Equal(1, _application.Quits);
    }

    [Fact]
    public void AnOldDataFolderIsWarnedAboutInTheUpdateLine()
    {
        _application.View = _application.View with { DataProblem = "ERROR: OLD" };
        var state = Open(new ScreenHarness(strings: Strings));
        Assert.Equal(("ERROR: OLD", (byte)81, true, false), (state.UpdateInfo.Content, state.UpdateInfo.Color, state.UpdateInfo.Visible, state.Update.Visible));
    }

    [Fact]
    public void LoadOpensTheListOfSaves()
    {
        var harness = new ScreenHarness(strings: Strings);
        harness.Click(Open(harness).Load);
        ErrorMessageStateTests.OpenWindow(harness);
        Assert.False(Assert.IsType<ListLoadState>(harness.Top).List.Hidden);
        Assert.Empty(_application.Loaded);
    }

    [Theory]
    [InlineData(LoadRequest.Newest, "a.sav")]
    [InlineData(LoadRequest.CommandLineFile, null)]
    public void ASaveOfTheCommandLineIsLoadedOnceThroughTheList(LoadRequest request, string? file)
    {
        _application.Request = request;
        _application.LoadFailure = new LoadFailure("BROKEN");
        _application.Saves.Entries.Add(ListLoadStateTests.Save("a.sav", "ALPHA", 1));
        var harness = new ScreenHarness(strings: Strings);
        harness.Push(context => new MainMenuState(context, _application));
        ErrorMessageStateTests.OpenWindow(harness);
        Assert.Equal([file], _application.Loaded);
        Assert.IsType<ErrorMessageState>(harness.Top);
        harness.Key("keyOk");
        ErrorMessageStateTests.OpenWindow(harness);
        harness.Key("keyCancel");
        ErrorMessageStateTests.OpenWindow(harness);
        Assert.IsType<MainMenuState>(harness.Top);
        Assert.Single(_application.Loaded);
    }

    [Fact]
    public void AResizeGivesTheMenuTheGeoscapesNewBaseAndKeepsItCentred()
    {
        // SCALE_SCREEN_DIV_2: the base follows the window.
        var harness = new ScreenHarness(strings: Strings, options: UserOptions.Defaults.With("geoscapeScale", "4").With("allowResize", "true"));
        harness.App.Display.UpdateGeoscapeScale(change: true);
        harness.App.Display.ResetDisplay();
        var state = Open(harness);
        Assert.Equal((320, 32), (harness.Context.BaseWidth, state.Window.X));
        harness.App.HandleInput(GameInputEvent.Resize(0, 1, 840, 600));
        harness.Cycle();
        Assert.Equal((420, 300), (harness.App.Display.BaseWidth, harness.App.Display.BaseHeight));
        Assert.Equal((82, 70), (state.Window.X, state.Window.Y));
        Assert.Equal((114, 140), (state.NewGame.X, state.NewGame.Y));
    }

    private MainMenuState Open(ScreenHarness harness)
    {
        var state = harness.Push(context => new MainMenuState(context, _application));
        ErrorMessageStateTests.OpenWindow(harness);
        return state;
    }

    private static string SnapshotPath(string name) =>
        TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", name);
}
