using Oxce.Core.Options;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The list of saves and the choice of one to load (Phase 8 branch 2 S7).</summary>
public sealed class ListLoadStateTests
{
    internal static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_CANCEL"] = "CANCEL",
        ["STR_RIGHT_CLICK_TO_DELETE"] = "RIGHT CLICK",
        ["STR_NAME"] = "NAME",
        ["STR_DATE"] = "DATE",
        ["STR_DETAILS"] = "DETAILS:{0}",
        ["STR_SELECT_GAME_TO_LOAD"] = "SELECT",
        ["STR_ORIGINAL_XCOM"] = "ORIGINAL",
        ["STR_YES"] = "YES",
        ["STR_NO"] = "NO",
        ["STR_OK"] = "OK",
        ["STR_LOADING_GAME"] = "LOADING",
        ["STR_LOAD_UNSUCCESSFUL"] = "NOT LOADED",
        ["STR_DELETE_UNSUCCESSFUL"] = "NOT DELETED",
        ["STR_MISSING_CONTENT_PROMPT"] = "MODS MISSING?",
        ["STR_IS_IT_OK_TO_DELETE_THE_SAVED_GAME"] = "DELETE?",
        // The main menu under the list.
        ["STR_OPENXCOM"] = "OPENXCOM{0}",
    };

    private readonly MenuApplication _application = new();
    private readonly ScreenHarness _harness = new(strings: Strings);

    public ListLoadStateTests() => _application.Saves.Entries.AddRange(
    [
        Save("quick", "QUICK", 10, reserved: true, date: "2026-01-10"),
        Save("b.sav", "BETA", 30, date: "2026-01-30", details: "IN A BATTLE"),
        Save("a.sav", "ALPHA", 20, date: "2026-01-20"),
    ]);

    internal static SaveEntry Save(string file, string name, long timestamp, bool reserved = false, string date = "D", string details = "", params string[] mods) =>
        new(file, name, reserved, timestamp, date, "12:00", details, mods.Length == 0 ? ["xcom1"] : mods);

    [Fact]
    public void TheListIsTheReferencesLayoutInItsCategorysColours()
    {
        Open();
        Assert.Equal(
        [
            "#0 window Window 0,0 320x200 visible color=46 innerColor=0",
            "#1 button TextButton 180,172 80x16 visible color=52 textColor=52 \"CANCEL\"",
            "#2 text Text 5,7 310x17 visible color=47 secondaryColor=48 \"SELECT\"",
            "#3 text Text 5,23 310x9 visible color=47 secondaryColor=48 \"RIGHT CLICK\"",
            "#4 text Text 16,32 150x9 visible color=47 secondaryColor=48 \"NAME\"",
            "#5 text Text 204,32 110x9 visible color=47 secondaryColor=48 \"DATE\"",
            "#6 list TextList 8,42 288x112 visible color=49 secondaryColor=50 arrowColor=51 "
                + "\"QUICK|2026-01-10|12:00 / BETA|2026-01-30|12:00 / ALPHA|2026-01-20|12:00\"",
            "#7 text Text 16,156 288x16 visible color=47 secondaryColor=48 \"DETAILS:\"",
        ], _harness.Dump().Split('\n').Where(static line => line.StartsWith('#')).Take(8));
        Assert.Contains("#10 button TextButton 60,172 80x16 visible color=52 textColor=52 \"ORIGINAL\"", _harness.Dump(), StringComparison.Ordinal);
        _harness.MatchSnapshot(TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", "ListLoad.png"));
    }

    [Fact]
    public void TheArrowsStandBehindTheHeadersAndTheAutomaticSavesHaveTheSecondColour()
    {
        var state = Open();
        Assert.Equal((16 + state.NameHeader.GetTextWidth() + 5, 204 + state.DateHeader.GetTextWidth() + 5), (state.SortName.X, state.SortDate.X));
        Assert.Equal((50, 49), (state.List.Cell(0, 0).Color, state.List.Cell(1, 0).Color));
        Assert.Equal([true], _application.Saves.Lists);
    }

    [Fact]
    public void InABattleTheListIsInTheBattlesThemeWithoutTheSecondColour()
    {
        var geoscape = Open();
        var state = _harness.Push(context => new ListLoadState(context, _application, OptionsOrigin.Battlescape, battleDepth: 0));
        ErrorMessageStateTests.OpenWindow(_harness);
        Assert.NotEqual(geoscape.Palette[100], state.Palette[100]);
        Assert.Equal(_harness.Context.Content.GetPalette("PAL_BATTLESCAPE").Colors[100], state.Palette[100]);
        Assert.Equal(state.List.Cell(1, 0).Color, state.List.Cell(0, 0).Color);
        Assert.NotEqual(46, state.Window.Color);
    }

    [Fact]
    public void AHeadersArrowSortsTheSameListAndKeepsTheOrderInTheOptions()
    {
        var state = Open();
        Assert.Equal((ArrowShape.None, ArrowShape.SmallDown), (state.SortName.Shape, state.SortDate.Shape));
        AssertOrder(state.SortDate, "QUICK BETA ALPHA", null);
        _harness.Click(state.SortDate);
        AssertOrder(state.SortDate, "QUICK ALPHA BETA", ArrowShape.SmallUp);
        Assert.Equal(2, _harness.App.Options.GetInt("saveOrder"));
        _harness.Click(state.SortName);
        AssertOrder(state.SortName, "QUICK ALPHA BETA", ArrowShape.SmallUp);
        Assert.Equal((0, ArrowShape.None), (_harness.App.Options.GetInt("saveOrder"), state.SortDate.Shape));
        _harness.Click(state.SortName);
        AssertOrder(state.SortName, "QUICK BETA ALPHA", ArrowShape.SmallDown);
        Assert.Equal(1, _harness.App.Options.GetInt("saveOrder"));
        _harness.Click(state.SortDate);
        Assert.Equal((2, ArrowShape.SmallUp), (_harness.App.Options.GetInt("saveOrder"), state.SortDate.Shape));
        _harness.Click(state.SortDate);
        Assert.Equal(3, _harness.App.Options.GetInt("saveOrder"));
        // The files are read once.
        Assert.Single(_application.Saves.Lists);

        void AssertOrder(ArrowButton arrow, string names, ArrowShape? shape)
        {
            Assert.Equal(names, Names(state));
            if (shape is { } expected) Assert.Equal(expected, arrow.Shape);
        }
    }

    [Fact]
    public void TheSavedOrderIsTheListsAndAnUnknownOneKeepsTheFiles()
    {
        var harness = new ScreenHarness(strings: Strings, options: UserOptions.Defaults.With("saveOrder", "0"));
        Assert.Equal("QUICK ALPHA BETA", Names(harness.Push(context => new ListLoadState(context, _application, OptionsOrigin.Menu))));
        harness = new ScreenHarness(strings: Strings, options: UserOptions.Defaults.With("saveOrder", "9"));
        var state = harness.Push(context => new ListLoadState(context, _application, OptionsOrigin.Menu));
        Assert.Equal(("QUICK BETA ALPHA", ArrowShape.None, ArrowShape.None), (Names(state), state.SortName.Shape, state.SortDate.Shape));
    }

    [Fact]
    public void TheDetailsAreOfTheSaveUnderThePointer()
    {
        var state = Open();
        Hover(state, 1);
        Assert.Equal("DETAILS:IN A BATTLE", state.Details.Content);
        Hover(state, 2);
        Assert.Equal("DETAILS:", state.Details.Content);
        Hover(state, 1);
        // Below the last row, then outside.
        _harness.Move(60, 140);
        Assert.Equal("DETAILS:", state.Details.Content);
        Hover(state, 1);
        _harness.Move(60, 190);
        Assert.Equal("DETAILS:", state.Details.Content);
    }

    [Fact]
    public void ALeftClickLoadsTheSaveOfItsRow()
    {
        var state = Open();
        ClickRow(state, 2);
        Assert.IsType<LoadGameState>(_harness.Top);
        _harness.Advance(10, 12);
        Assert.Equal(["a.sav"], _application.Loaded);
    }

    [Theory]
    [InlineData((byte)2)]
    [InlineData((byte)4)]
    public void AnotherButtonDoesNothing(byte button)
    {
        var state = Open();
        ClickRow(state, 1, button);
        Assert.Same(state, _harness.Top);
    }

    [Fact]
    public void AClickBelowTheSavesDoesNothing()
    {
        var state = Open();
        _harness.Click(60, 140);
        _harness.Click(60, 140, 3);
        Assert.Same(state, _harness.Top);
    }

    [Fact]
    public void ARightClickAsksToDeleteAndTheListIsReadAgain()
    {
        var state = Open();
        ClickRow(state, 1, 3);
        ErrorMessageStateTests.OpenWindow(_harness);
        Assert.IsType<DeleteGameState>(_harness.Top);
        Assert.Empty(_application.Saves.Deleted);
        _harness.Key("keyOk");
        _harness.Cycle();
        Assert.Same(state, _harness.Top);
        Assert.Equal(["b.sav"], _application.Saves.Deleted);
        Assert.Equal("QUICK ALPHA", Names(state));
        Assert.Empty(_application.Loaded);
    }

    [Theory]
    [InlineData("xcom1 addon", false)]
    [InlineData("xcom1 gone", true)]
    [InlineData("gone xcom1", true)]
    public void ASaveWithAModThatIsNotActiveIsAskedAbout(string mods, bool asked)
    {
        _application.ActiveMods.Add("addon");
        _application.Saves.Entries.Clear();
        _application.Saves.Entries.Add(Save("a.sav", "ALPHA", 1, mods: mods.Split(' ')));
        ClickRow(Open(), 0);
        Assert.Equal(asked, _harness.Top is ConfirmLoadState);
        Assert.Equal(!asked, _harness.Top is LoadGameState);
    }

    [Fact]
    public void WhatTheListOpensHasItsOriginAndTheBattlesDepth()
    {
        _application.Saves.Entries.Add(Save("c.sav", "GAMMA", 5, mods: ["xcom1", "gone"]));
        var depth = _harness.Context.Content.GetPalette("PAL_BATTLESCAPE_2").Colors;
        // The battlescape category's textLoad and, after a failure, its message's colour.
        ClickRow(OpenInBattle(), 1);
        Assert.Equal(55, Assert.IsType<LoadGameState>(_harness.Top).Status.Color);

        ClickRow(OpenInBattle(), 3);
        var question = Assert.IsType<ConfirmLoadState>(_harness.Top);
        Assert.NotEqual(53, question.Window.Color);
        Assert.Equal(depth[100], question.Palette[100]);
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Key("keyOk");
        Assert.Equal(55, Assert.IsType<LoadGameState>(_harness.Top).Status.Color);

        ClickRow(OpenInBattle(), 1, 3);
        var deletion = Assert.IsType<DeleteGameState>(_harness.Top);
        Assert.NotEqual(54, deletion.Window.Color);
        Assert.Equal(depth[100], deletion.Palette[100]);

        _harness.Click(OpenInBattle().Original);
        Assert.Equal(35, Assert.IsType<ErrorMessageState>(_harness.Top).Window.Color);

        _harness.Push(context => new ListLoadState(context, _application, OptionsOrigin.Battlescape, battleDepth: 2, request: LoadRequest.CommandLineFile));
        Assert.Equal(55, Assert.IsType<LoadGameState>(_harness.Top).Status.Color);

        ListLoadState OpenInBattle()
        {
            var state = _harness.Push(context => new ListLoadState(context, _application, OptionsOrigin.Battlescape, battleDepth: 2));
            ErrorMessageStateTests.OpenWindow(_harness);
            return state;
        }
    }

    [Fact]
    public void AListWithoutSortingKeepsItsOrder()
    {
        var state = _harness.Push(context => new UnsortedList(context, _application));
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Click(state.SortDate);
        _harness.Click(state.SortName);
        Assert.Equal(("QUICK BETA ALPHA", 3), (Names(state), _harness.App.Options.GetInt("saveOrder")));
    }

    private sealed class UnsortedList : ListGamesState
    {
        public UnsortedList(ScreenContext context, IGameApplication application)
            : base(context, application, OptionsOrigin.Menu, firstValidRow: 0, automatic: true, battleDepth: null) => DisableSort();
    }

    [Fact]
    public void TheOriginalSavesAreRefusedByName()
    {
        var state = Open();
        _harness.Click(state.Original);
        Assert.Equal("Not available yet: " + ListLoadState.OriginalCode, Assert.IsType<ErrorMessageState>(_harness.Top).Message.Content);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CancelReturns(bool key)
    {
        var below = _harness.Push(context => new MainMenuState(context, _application));
        var state = Open();
        if (key) _harness.Key("keyCancel");
        else _harness.Click(state.Cancel);
        Assert.Same(below, _harness.Top);
    }

    [Fact]
    public void ContinueLoadsTheLatestSaveBehindAHiddenListThatIsShownAfterAFailure()
    {
        _application.LoadFailure = new LoadFailure("BROKEN");
        var state = _harness.Push(context => new ListLoadState(context, _application, OptionsOrigin.Menu, request: LoadRequest.Newest));
        Assert.IsType<LoadGameState>(_harness.Top);
        Assert.True(state.IsScreen);
        Assert.All(state.Surfaces, static surface => Assert.True(surface.Hidden));
        _harness.Advance(10, 12);
        Assert.Equal(["b.sav"], _application.Loaded);
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Key("keyOk");
        ErrorMessageStateTests.OpenWindow(_harness);
        // Once: the list stays.
        Assert.Same(state, _harness.Top);
        Assert.All(state.Surfaces, static surface => Assert.False(surface.Hidden));
        Assert.Single(_application.Loaded);
    }

    [Fact]
    public void ContinueAsksAboutMissingModsAndNoShowsTheList()
    {
        _application.Saves.Entries.Add(Save("c.sav", "GAMMA", 40, mods: ["xcom1", "gone"]));
        var state = _harness.Push(context => new ListLoadState(context, _application, OptionsOrigin.Menu, request: LoadRequest.Newest));
        ErrorMessageStateTests.OpenWindow(_harness);
        Assert.IsType<ConfirmLoadState>(_harness.Top);
        _harness.Key("keyCancel");
        ErrorMessageStateTests.OpenWindow(_harness);
        Assert.Same(state, _harness.Top);
        Assert.False(state.List.Hidden);
        Assert.Empty(_application.Loaded);
    }

    [Fact]
    public void ContinueWithoutASaveShowsTheList()
    {
        _application.Saves.Entries.Clear();
        var state = _harness.Push(context => new ListLoadState(context, _application, OptionsOrigin.Menu, request: LoadRequest.Newest));
        ErrorMessageStateTests.OpenWindow(_harness);
        Assert.Same(state, _harness.Top);
        Assert.False(state.List.Hidden);
    }

    [Fact]
    public void TheCommandLinesFileIsLoadedWithoutAQuestionAlsoWithoutSaves()
    {
        _application.Saves.Entries.Clear();
        var state = _harness.Push(context => new ListLoadState(context, _application, OptionsOrigin.Menu, request: LoadRequest.CommandLineFile));
        Assert.IsType<LoadGameState>(_harness.Top);
        Assert.True(state.IsScreen);
        Assert.True(state.Window.Hidden);
        _harness.Advance(10, 12);
        Assert.Equal([null], _application.Loaded);
    }

    private ListLoadState Open()
    {
        var state = _harness.Push(context => new ListLoadState(context, _application, OptionsOrigin.Menu));
        ErrorMessageStateTests.OpenWindow(_harness);
        return state;
    }

    private void Hover(ListLoadState state, int row) => _harness.Move(60, state.List.GetRowY(row) + 2);

    private void ClickRow(ListLoadState state, int row, byte button = 1) => _harness.Click(60, state.List.GetRowY(row) + 2, button);

    private static string Names(ListGamesState state) =>
        string.Join(' ', Enumerable.Range(0, state.List.TextRowCount).Select(row => state.List.GetCellText(row, 0)));
}
