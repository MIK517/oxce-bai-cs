using Oxce.Engine.Menus;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The question before a save is deleted (Phase 8 branch 2 S7).</summary>
public sealed class DeleteGameStateTests
{
    private readonly MenuApplication _application = new();
    private readonly ScreenHarness _harness = new(strings: ListLoadStateTests.Strings);

    public DeleteGameStateTests() => _application.Saves.Entries.AddRange([ListLoadStateTests.Save("a.sav", "ALPHA", 1), ListLoadStateTests.Save("b.sav", "BETA", 2)]);

    [Fact]
    public void TheWindowIsTheReferencesLayoutInItsCategorysColours()
    {
        Open(OptionsOrigin.Menu);
        Assert.Equal(
        [
            "#0 confirmDelete Window 32,50 256x100 visible color=54 innerColor=0",
            "#1 confirmDelete TextButton 60,122 60x18 visible color=54 textColor=54 \"YES\"",
            "#2 confirmDelete TextButton 200,122 60x18 visible color=54 textColor=54 \"NO\"",
            "#3 confirmDelete Text 37,70 246x32 visible color=54 secondaryColor=54 \"DELETE?\"",
        ], _harness.Dump().Split('\n').Where(static line => line.StartsWith('#')));
        _harness.MatchSnapshot(TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", "DeleteGame.png"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void YesDeletesTheSaveAlone(bool key)
    {
        var below = _harness.Push(context => new MainMenuState(context, _application));
        var state = Open(OptionsOrigin.Menu);
        Assert.Empty(_application.Saves.Deleted);
        if (key) _harness.Key("keyOk");
        else _harness.Click(state.Yes);
        Assert.Same(below, _harness.Top);
        Assert.Equal(["a.sav"], _application.Saves.Deleted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NoDeletesNothing(bool key)
    {
        var below = _harness.Push(context => new MainMenuState(context, _application));
        var state = Open(OptionsOrigin.Menu);
        if (key) _harness.Key("keyCancel");
        else _harness.Click(state.No);
        Assert.Same(below, _harness.Top);
        Assert.Empty(_application.Saves.Deleted);
    }

    [Theory]
    [InlineData(OptionsOrigin.Geoscape, 34)]
    [InlineData(OptionsOrigin.Battlescape, 35)]
    public void AFailureIsToldInTheColoursOfTheOrigin(OptionsOrigin origin, int color)
    {
        _application.Saves.DeleteFails = true;
        Open(origin, origin == OptionsOrigin.Battlescape ? 0 : null);
        _harness.Key("keyOk");
        var message = Assert.IsType<ErrorMessageState>(_harness.Top);
        Assert.Equal(("NOT DELETED", (byte)color), (message.Message.Content, message.Window.Color));
    }

    private DeleteGameState Open(OptionsOrigin origin, int? battleDepth = null)
    {
        var state = _harness.Push(context => new DeleteGameState(context, _application, origin, "a.sav", battleDepth));
        ErrorMessageStateTests.OpenWindow(_harness);
        return state;
    }
}
