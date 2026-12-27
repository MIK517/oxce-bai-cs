using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The list of saves and the name of a new one (Phase 8 branch 2 S8).</summary>
public sealed class ListSaveStateTests
{
    internal static readonly Dictionary<string, string> Strings = new(ListLoadStateTests.Strings)
    {
        ["STR_SELECT_SAVE_POSITION"] = "POSITION",
        ["STR_NEW_SAVED_GAME_SLOT"] = "NEW SAVE",
        ["STR_SAVE_GAME"] = "SAVE",
        ["STR_SAVING_GAME"] = "SAVING",
        ["STR_SAVE_UNSUCCESSFUL"] = "NOT SAVED",
        ["STR_LOAD_GAME"] = "LOAD",
        ["STR_ABANDON_GAME"] = "ABANDON",
        ["STR_SAVE_AND_ABANDON_GAME"] = "SAVE AND ABANDON",
        ["STR_GAME_OPTIONS"] = "GAME OPTIONS",
        ["STR_CANCEL_UC"] = "CANCEL",
        ["STR_OPTIONS_UC"] = "OPTIONS",
    };

    private readonly MenuApplication _application = new();
    private readonly ScreenHarness _harness = new(strings: Strings);

    public ListSaveStateTests() => _application.Saves.Entries.AddRange(
        [ListLoadStateTests.Save("b.sav", "BETA", 30), ListLoadStateTests.Save("a.sav", "ALPHA", 20)]);

    [Fact]
    public void TheNewSavesRowIsFirstAndTheAutomaticSavesAreLeftOut()
    {
        var state = Open();
        Assert.Equal("NEW SAVE BETA ALPHA", Names(state));
        Assert.Equal((50, 49, 49), (state.List.Cell(0, 0).Color, state.List.Cell(1, 0).Color, state.List.Cell(2, 0).Color));
        Assert.Equal([false], _application.Saves.Lists);
        Assert.Equal(("POSITION", "SAVE", 180, 80, true), (state.Title.Content, state.Save.Content, state.Cancel.X, state.Save.Width, state.Cancel.Visible));
        Assert.Equal((50, false), (state.Edit.Color, state.Edit.Visible));
        _harness.MatchSnapshot(TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", "ListSave.png"));
        // Nothing is chosen.
        _harness.Click(state.Save);
        Assert.Same(state, _harness.Top);
    }

    [Fact]
    public void InABattleTheFirstRowHasNoSecondColour()
    {
        var state = _harness.Push(context => new ListSaveState(context, _application, OptionsOrigin.Battlescape, battleDepth: 0));
        Assert.Equal(state.List.Cell(1, 0).Color, state.List.Cell(0, 0).Color);
    }

    [Theory]
    [InlineData(OptionsOrigin.Geoscape, 45)]
    [InlineData(OptionsOrigin.Battlescape, 55)]
    public void TheSavesLineHasTheSectionsColours(OptionsOrigin origin, int color)
    {
        var state = _harness.Push(context => new ListSaveState(context, _application, origin, origin == OptionsOrigin.Battlescape ? 1 : null));
        ErrorMessageStateTests.OpenWindow(_harness);
        ClickRow(state, 0);
        _harness.Click(state.Save);
        var saving = Assert.IsType<SaveGameState>(_harness.Top);
        Assert.Equal((color, state.Palette[1]), ((int)saving.Status.Color, saving.Palette[1]));
    }

    [Fact]
    public void AnIronmanCampaignCannotCancel()
    {
        _application.Ironman = true;
        var state = Open();
        Assert.Equal((false, 200, 60), (state.Cancel.Visible, state.Save.Width, state.Save.X));
        _harness.Key("keyCancel");
        Assert.Same(state, _harness.Top);
    }

    [Theory]
    [InlineData(TextEdit.KeyReturn)]
    [InlineData(TextEdit.KeyKeypadEnter)]
    [InlineData(0)]
    public void ANewSaveHasTheTypedName(int key)
    {
        _harness.Push(context => new MainMenuState(context, _application));
        _harness.Push(context => new PauseState(context, _application));
        var state = Open();
        ClickRow(state, 0);
        Assert.Equal(("", "", true, true), (state.List.GetCellText(0, 0), state.Edit.Content, state.Edit.Visible, state.Edit.IsFocused));
        Assert.Equal((state.List.GetColumnX(0), state.List.GetRowY(0)), (state.Edit.X, state.Edit.Y));
        Assert.False(state.List.Scrolling);
        _harness.Type("MINE");
        if (key == 0) _harness.Click(state.Save);
        else _harness.KeyCode((uint)key);
        Assert.IsType<SaveGameState>(_harness.Top);
        _harness.Advance(10, 12);
        Assert.Equal(new SaveRequest(SaveKind.Named) { Name = "MINE" }, Assert.Single(_application.Saved));
    }

    [Fact]
    public void AChosenSaveIsReplacedByItsFileAndAnotherChoiceGivesItsNameBack()
    {
        _harness.Push(context => new MainMenuState(context, _application));
        _harness.Push(context => new PauseState(context, _application));
        var state = Open();
        ClickRow(state, 1);
        Assert.Equal(("NEW SAVE  ALPHA", "BETA"), (Names(state), state.Edit.Content));
        ClickRow(state, 0);
        Assert.Equal((" BETA ALPHA", ""), (Names(state), state.Edit.Content));
        ClickRow(state, 2);
        Assert.Equal(("NEW SAVE BETA ", "ALPHA"), (Names(state), state.Edit.Content));
        _harness.Type("S");
        _harness.Click(state.Save);
        Assert.IsType<SaveGameState>(_harness.Top);
        _harness.Advance(10, 12);
        Assert.Equal(new SaveRequest(SaveKind.Named) { Name = "ALPHAS", Replaced = "a.sav" }, Assert.Single(_application.Saved));
    }

    [Fact]
    public void TheListIsNotSortedAfterAChoice()
    {
        var state = Open();
        ClickRow(state, 1);
        var order = _harness.App.Options.GetInt("saveOrder");
        _harness.Click(state.SortName);
        Assert.Equal(order, _harness.App.Options.GetInt("saveOrder"));
        Assert.Equal("NEW SAVE  ALPHA", Names(state));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARightClickDropsTheChoiceAndAsksToDeleteTheSave(bool deleted)
    {
        var state = Open();
        ClickRow(state, 1);
        ClickRow(state, 2, 3);
        Assert.IsType<DeleteGameState>(_harness.Top);
        Assert.Equal(("NEW SAVE BETA ALPHA", false, false, true), (Names(state), state.Edit.Visible, state.Edit.IsFocused, state.List.Scrolling));
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Key(deleted ? "keyOk" : "keyCancel");
        _harness.Cycle();
        Assert.Same(state, _harness.Top);
        Assert.Equal(deleted ? "NEW SAVE BETA" : "NEW SAVE BETA ALPHA", Names(state));
        // The reference saves over the save chosen before, under an empty name.
        _harness.Click(state.Save);
        Assert.Same(state, _harness.Top);
        Assert.Empty(_application.Saved);
        // The row for a new save is no save to delete.
        ClickRow(state, 0, 3);
        Assert.Same(state, _harness.Top);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMiddleClickChoosesNoRow(bool chosen)
    {
        _harness.Push(context => new MainMenuState(context, _application));
        _harness.Push(context => new PauseState(context, _application));
        var state = Open();
        if (chosen) ClickRow(state, 1);
        ClickRow(state, 2, 2);
        Assert.Same(state, _harness.Top);
        Assert.Equal((chosen ? "NEW SAVE  ALPHA" : "NEW SAVE BETA ALPHA", chosen ? "BETA" : "", chosen), (Names(state), state.Edit.Content, state.Edit.Visible));
        _harness.Click(state.Save);
        _harness.Advance(10, 12);
        // The save goes over the row that the left click chose, or nowhere.
        Assert.Equal(chosen ? [new SaveRequest(SaveKind.Named) { Name = "BETA", Replaced = "b.sav" }] : [], _application.Saved);
    }

    private static string Names(ListSaveState state) =>
        string.Join(' ', Enumerable.Range(0, state.List.TextRowCount).Select(row => state.List.GetCellText(row, 0)));

    private void ClickRow(ListSaveState state, int row, byte button = 1)
    {
        var y = state.List.GetRowY(row) + 2;
        _harness.Move(100, y);
        _harness.Click(100, y, button);
    }

    private ListSaveState Open()
    {
        var state = _harness.Push(context => new ListSaveState(context, _application, OptionsOrigin.Geoscape));
        ErrorMessageStateTests.OpenWindow(_harness);
        return state;
    }
}
