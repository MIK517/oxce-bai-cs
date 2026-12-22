using Oxce.Core.Options;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The mod list and its question (Phase 8 branch 2 S14).</summary>
public sealed class ModListStateTests
{
    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_BASE_GAME"] = "BASE GAME",
        ["STR_YES"] = "YES",
        ["STR_NO"] = "NO",
        ["STR_OK"] = "OK",
        ["STR_CANCEL"] = "CANCEL",
        ["STR_OPEN_MODS_FOLDER"] = "FOLDER",
        ["STR_MODS"] = "MODS",
        ["STR_MODS_TOOLTIP"] = "V{0} BY {1}: {2}",
        ["STR_MASTER_MOD_VERSION_REQUIRED_QUESTION"] = "MASTER {0} NOT {1}",
        ["STR_OXCE_REQUIRED_QUESTION"] = "ENGINE {0}",
        ["STR_VERSION_REQUIRED_QUESTION"] = "VERSION {0}",
    };

    private readonly MenuApplication _application = new();
    private readonly List<(int X, int Y)> _warps = [];
    private ScreenHarness _harness = null!;

    private static ModEntry Mod(string id, bool master = false, string parent = "") =>
        new(id, id.ToUpperInvariant(), id + " text", id + " author", "1.0", id + "v", master, parent);

    [Fact]
    public void TheScreenIsTheReferencesLayoutInItsCategorysColours()
    {
        var state = Open();
        Assert.Equal(
        [
            "#0 window Window 0,0 320x200 visible color=100 innerColor=0",
            "#1 text Text 8,8 305x9 visible color=101 secondaryColor=102 \"BASE GAME\"",
        ], Lines().Take(2));
        Assert.Contains(Lines(), static line => line.StartsWith("#3 button2 TextButton 8,176 100x16 visible color=108", StringComparison.Ordinal));
        Assert.Contains(Lines(), static line => line.StartsWith("#7 button1 ComboBox 8,18 305x16", StringComparison.Ordinal));
        Assert.Equal("XCOM1", state.Masters.Button.Content);
        Assert.Equal(0, state.Masters.Selected);
        // The fixture's YES is 5 pixels wide: 2 more for its column, and 25 for the arrows.
        Assert.Equal(state.List.X + 288 - 32 + 1, state.List.ArrowsLeftEdge);
    }

    [Fact]
    public void TheListShowsTheAddOnsOfTheCurrentMasterInTheListsOrder()
    {
        var state = Open();
        Assert.Equal(["a", "b", "d", "e", "f"], state.Shown);
        Assert.Equal(["A", "", "YES"], Row(state, 0));
        Assert.Equal(["B", "", "NO"], Row(state, 1));
    }

    [Fact]
    public void TheMasterIsTheFirstActiveOneOfTheList()
    {
        var state = Open(list: [new("xcom2", false), new("xcom1", true), new("a", true)]);
        Assert.Equal(1, state.Masters.Selected);
        Assert.Equal("XCOM1", state.Masters.Button.Content);
    }

    [Fact]
    public void AClickSwitchesTheAddOnAndAnotherBack()
    {
        var state = Open();
        ClickRow(state, 1);
        Assert.Equal(["B", "", "YES"], Row(state, 1));
        Assert.True(state.Mods.Single(static mod => mod.Id == "b").Active);
        Assert.True(_application.Options.RestartNeeded);
        ClickRow(state, 1);
        Assert.False(state.Mods.Single(static mod => mod.Id == "b").Active);
        ClickRow(state, 0);
        Assert.Equal(["A", "", "NO"], Row(state, 0));
    }

    [Fact]
    public void AClickOnTheArrowsSwitchesNothing()
    {
        var state = Open();
        _harness.Frame();
        // Between the two arrows: no arrow takes it, and the list does not switch the row.
        _harness.Click(state.List.ArrowsLeftEdge + 11, state.List.GetRowY(1) + 2);
        Assert.Equal(["a", "b", "d", "e", "f"], state.Shown);
        Assert.False(_application.Options.RestartNeeded);
        Assert.False(state.Mods.Single(static mod => mod.Id == "b").Active);
    }

    [Theory]
    [InlineData(3, "MASTER 2.0 NOT 1.0", true)]
    [InlineData(2, "VERSION 9.0", false)]
    [InlineData(4, "ENGINE Other", false)]
    public void AnAddOnThatDoesNotFitIsAskedAbout(int row, string question, bool yes)
    {
        var state = Open();
        var id = state.Shown[row];
        ClickRow(state, row);
        var confirm = Assert.IsType<ModConfirmExtendedState>(_harness.Top);
        ErrorMessageStateTests.OpenWindow(_harness);
        Assert.Equal(question, confirm.Title.Content);
        Assert.Equal(yes, confirm.Yes.Visible);
        Assert.False(state.Mods.Single(mod => mod.Id == id).Active);
        _harness.Click(confirm.No);
        Assert.Same(state, _harness.Top);
        Assert.False(state.Mods.Single(mod => mod.Id == id).Active);
    }

    [Fact]
    public void YesSwitchesTheAddOnOnAndItsSwitchingOffIsNotAsked()
    {
        var state = Open();
        ClickRow(state, 3);
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Click(((ModConfirmExtendedState)_harness.Top).Yes);
        Assert.Same(state, _harness.Top);
        Assert.True(state.Mods.Single(static mod => mod.Id == "e").Active);
        ClickRow(state, 3);
        Assert.Same(state, _harness.Top);
        Assert.False(state.Mods.Single(static mod => mod.Id == "e").Active);
    }

    [Fact]
    public void AnotherMasterSwitchesTheMastersAndShowsItsAddOns()
    {
        var state = Open();
        ChooseMaster(state, 1);
        Assert.Same(state, _harness.Top);
        Assert.False(state.Mods.Single(static mod => mod.Id == "xcom1").Active);
        Assert.True(state.Mods.Single(static mod => mod.Id == "xcom2").Active);
        Assert.Equal(["a", "c", "d", "f"], state.Shown);
        Assert.True(_application.Options.RestartNeeded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMasterThisEngineCannotRunIsAskedAboutAndCancelKeepsTheOldOne(bool unfit)
    {
        var state = Open(xcom2EngineOk: !unfit);
        ChooseMaster(state, 1);
        if (!unfit)
        {
            Assert.Same(state, _harness.Top);
            return;
        }
        var confirm = Assert.IsType<ModConfirmExtendedState>(_harness.Top);
        ErrorMessageStateTests.OpenWindow(_harness);
        Assert.False(confirm.Yes.Visible);
        Assert.Equal("ENGINE Other", confirm.Title.Content);
        _harness.Click(confirm.No);
        Assert.Equal(0, state.Masters.Selected);
        Assert.Equal("XCOM1", state.Masters.Button.Content);
        Assert.True(state.Mods.Single(static mod => mod.Id == "xcom1").Active);
        Assert.False(_application.Options.RestartNeeded);
    }

    [Theory]
    [InlineData(true, 1, new[] { "a", "d", "b", "e", "f" })]
    [InlineData(true, 3, new[] { "d", "a", "b", "e", "f" })]
    [InlineData(false, 1, new[] { "a", "d", "b", "e", "f" })]
    [InlineData(false, 3, new[] { "a", "d", "e", "f", "b" })]
    public void TheArrowsMoveTheRowByOneOrToTheEnd(bool up, byte button, string[] expected)
    {
        var state = Open();
        var row = up ? 2 : 1;
        ClickArrow(up ? state.List.LeftArrow(row) : state.List.RightArrow(row), button);
        Assert.Equal(expected, state.Shown);
        Assert.True(_application.Options.RestartNeeded);
        // The hidden add-on keeps its place among the shown ones, which is the reference's insert before or after its neighbour.
        Assert.Equal(["xcom1", "xcom2"], state.Mods.Take(2).Select(static mod => mod.Id));
    }

    [Fact]
    public void TheFirstRowGoesNoHigherAndTheLastNoLower()
    {
        var state = Open();
        ClickArrow(state.List.LeftArrow(0));
        ClickArrow(state.List.RightArrow(4));
        Assert.Equal(["a", "b", "d", "e", "f"], state.Shown);
        Assert.False(_application.Options.RestartNeeded);
    }

    [Fact]
    public void ThePointerFollowsTheMovedRow()
    {
        var state = Open();
        _harness.Frame();
        var arrow = state.List.LeftArrow(2);
        var (x, y) = (arrow.X + arrow.Width / 2, arrow.Y + arrow.Height / 2);
        var height = state.List.GetTextHeight(1);
        ClickArrow(arrow);
        var display = _harness.App.Display;
        Assert.Equal((display.CursorLeftBlackBand + (int)(x * display.ScaleX), display.CursorTopBlackBand + (int)(y * display.ScaleY) - (int)(height * display.ScaleY)),
            Assert.Single(_warps));
        var down = state.List.RightArrow(1);
        (x, y) = (down.X + down.Width / 2, down.Y + down.Height / 2);
        height = state.List.GetTextHeight(2);
        ClickArrow(down);
        Assert.Equal(2, _warps.Count);
        Assert.Equal(Warped(x, y, height), _warps[1]);
    }

    [Fact]
    public void ARowMovedPastTheVisibleOnesScrollsTheList()
    {
        UserModEntry[] list = [new("xcom1", true), .. Enumerable.Range(0, 30).Select(static index => new UserModEntry("m" + index, false))];
        var state = Open(options: UserOptions.Defaults.With("changeValueByMouseWheel", "10"), list: list,
            extra: [.. Enumerable.Range(0, 30).Select(static index => Mod("m" + index))]);
        // The last visible row is cut by the list's bottom, where its arrows are not drawn: the wheel moves it.
        var last = state.List.VisibleRows - 1;
        var (x, y) = (state.List.ArrowsLeftEdge + 2, state.List.GetRowY(last) + 1);
        var toBottom = state.List.Y + state.List.Height - (state.List.GetRowY(last) + state.List.GetTextHeight(last));
        _harness.Wheel(x, y, -1);
        Assert.Equal(1, state.List.Scroll);
        Assert.Equal("m" + last, state.Shown[last + 1]);
        state.List.ScrollTo(5);
        _harness.Frame();
        var arrow = state.List.LeftArrow(5);
        var (upX, upY) = (arrow.X + arrow.Width / 2, arrow.Y + arrow.Height / 2);
        var toTop = state.List.GetRowY(5) - state.List.Y;
        ClickArrow(arrow);
        Assert.Equal(4, state.List.Scroll);
        Assert.Equal("m5", state.Shown[4]);
        // Both moves warped the pointer: down to the list's bottom, up to its top.
        Assert.Equal([Warped(x, y, toBottom), Warped(upX, upY, -toTop)], _warps);
    }

    // The window's point of a screen point moved by a distance, at the harness's scale.
    private (int X, int Y) Warped(int x, int y, int distance)
    {
        var display = _harness.App.Display;
        var moved = (int)(Math.Abs(distance) * display.ScaleY) * Math.Sign(distance);
        return (display.CursorLeftBlackBand + (int)(x * display.ScaleX), display.CursorTopBlackBand + (int)(y * display.ScaleY) + moved);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(10, true)]
    public void TheWheelOverTheArrowsMovesTheRowWhenItChangesValues(int wheel, bool moved)
    {
        var state = Open(options: UserOptions.Defaults.With("changeValueByMouseWheel", wheel.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        _harness.Wheel(state.List.ArrowsLeftEdge + 2, state.List.GetRowY(2) + 2, 1);
        Assert.Equal(moved ? ["a", "d", "b", "e", "f"] : ["a", "b", "d", "e", "f"], state.Shown);
        _harness.Wheel(state.List.ArrowsLeftEdge + 2, state.List.GetRowY(0) + 2, -1);
        Assert.Equal(moved ? ["d", "a", "b", "e", "f"] : ["a", "b", "d", "e", "f"], state.Shown);
    }

    [Fact]
    public void OkStoresTheListAndRestartsAfterAChange()
    {
        var state = Open();
        ClickRow(state, 1);
        _harness.Click(state.Ok);
        Assert.Equal(state.Mods, Assert.Single(_application.SavedMods));
        Assert.True(Assert.Single(_application.SavedMods).Single(static mod => mod.Id == "b").Active);
        Assert.Equal(1, _application.Restarts);
    }

    [Fact]
    public void OkWithoutAChangeStoresTheListAndCloses()
    {
        var state = Open();
        _harness.Key("keyOk");
        Assert.Single(_application.SavedMods);
        Assert.Equal(0, _application.Restarts);
        Assert.IsType<MainMenuState>(_harness.Top);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancelForgetsTheChanges(bool key)
    {
        var state = Open();
        ClickRow(state, 1);
        if (key) _harness.Key("keyCancel");
        else _harness.Click(state.Cancel);
        Assert.IsType<MainMenuState>(_harness.Top);
        Assert.Empty(_application.SavedMods);
        Assert.False(_application.Options.RestartNeeded);
        Assert.Equal(0, _application.Restarts);
    }

    [Fact]
    public void CancelTakesTheSavedOptionsAndKeepsTheWindow()
    {
        var state = Open();
        var strafe = UserOptions.Defaults.GetBool("strafe");
        var width = _harness.App.Options.GetInt("displayWidth") + 2;
        _harness.App.ApplyOptions(_harness.App.Options.With("strafe", strafe ? "false" : "true").With("displayWidth", width.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        _harness.Click(state.Cancel);
        Assert.Equal(strafe, _harness.App.Options.GetBool("strafe"));
        Assert.Equal(width, _harness.App.Options.GetInt("displayWidth"));
    }

    [Fact]
    public void TheQuestionIsTheReferencesLayoutInItsCategorysColours()
    {
        var state = Open();
        ClickRow(state, 2);
        var question = Assert.IsType<ModConfirmExtendedState>(_harness.Top);
        Assert.Equal(
        [
            "#0 confirmDefaults Window 32,50 256x100 visible color=65 innerColor=0",
            "#1 confirmDefaults TextButton 60,122 60x18 invisible hidden color=65 textColor=65 \"YES\"",
            "#2 confirmDefaults TextButton 200,122 60x18 visible hidden color=65 textColor=65 \"CANCEL\"",
            "#3 confirmDefaults Text 37,64 246x50 visible hidden color=65 secondaryColor=65 \"VERSION 9.0\"",
        ], Lines());
        Assert.Equal(WindowPopup.Both, question.Window.Popup);
        // _screen = false, which the window gives back once it has opened.
        ErrorMessageStateTests.OpenWindow(_harness);
        Assert.False(question.IsScreen);
        Assert.Equal((TextHorizontalAlign.Center, true), (question.Title.Align, question.Title.WordWrap));
        Assert.NotSame(question.No.Font, question.Title.Font);
    }

    [Fact]
    public void TheFolderButtonOpensTheUserFoldersMods()
    {
        var state = Open();
        _harness.Click(state.OpenFolder);
        Assert.Equal([Path.Combine("D:\\user", "mods")], _application.OpenedFolders);
    }

    [Fact]
    public void TheTooltipDescribesTheModUnderThePointer()
    {
        var state = Open();
        _harness.Move(20, state.List.GetRowY(1) + 2);
        Assert.Equal("Vbv BY b author: b text", state.Tooltip.Content);
        _harness.Move(20, 5);
        Assert.Equal("", state.Tooltip.Content);
        _harness.Move(20, state.Masters.Y + 4);
        Assert.Equal("Vxcom1v BY xcom1 author: xcom1 text", state.Tooltip.Content);
    }

    [Fact]
    public void TheMainMenusModsButtonOpensTheList()
    {
        Open();
        _harness.Key("keyCancel");
        var menu = Assert.IsType<MainMenuState>(_harness.Top);
        _harness.Click(menu.Mods);
        Assert.IsType<ModListState>(_harness.Top);
    }

    private ModListState Open(UserOptions? options = null, IReadOnlyList<UserModEntry>? list = null, bool xcom2EngineOk = true, ModEntry[]? extra = null)
    {
        _harness = new ScreenHarness(strings: Strings, options: options);
        _harness.Context.WarpMouse = (x, y) => _warps.Add((x, y));
        _application.Options = new GameOptions(_harness.App, () => UserOptions.Defaults, static _ => { });
        _application.Mods = new ModList(
            new[]
            {
                Mod("xcom1", master: true),
                Mod("xcom2", master: true) with { EngineOk = xcom2EngineOk, RequiredExtendedEngine = xcom2EngineOk ? "" : "Other" },
                Mod("a"),
                Mod("b", parent: "xcom1"),
                Mod("c", parent: "xcom2"),
                Mod("d") with { EngineOk = false, RequiredExtendedEngine = "Extended", RequiredExtendedVersion = "9.0" },
                Mod("e", parent: "xcom1") with { RequiredMasterVersion = "2.0", UnfitMasters = new HashSet<string> { "xcom1" } },
                Mod("f") with { EngineOk = false, RequiredExtendedEngine = "Other" },
            }.Concat(extra ?? []).ToDictionary(static mod => mod.Id),
            list ??
            [
                new("xcom1", true), new("xcom2", false), new("a", true), new("b", false), new("c", true), new("d", false), new("e", false),
                new("f", false),
            ],
            "Extended");
        _harness.Push(context => new MainMenuState(context, _application));
        ErrorMessageStateTests.OpenWindow(_harness);
        return _harness.Push(context => new ModListState(context, _application));
    }

    // The rows' arrows take their places when the list is drawn.
    private void ClickArrow(Surface arrow, byte button = 1)
    {
        _harness.Frame();
        _harness.Click(arrow, button);
    }

    private void ClickRow(ModListState state, int row) => _harness.Click(20, state.List.GetRowY(row) + 2);

    private void ChooseMaster(ModListState state, int index)
    {
        _harness.Click(state.Masters.Button);
        _harness.Click(20, state.Masters.List.GetRowY(index) + 2);
    }

    private static string[] Row(ModListState state, int row) => [.. Enumerable.Range(0, 3).Select(column => state.List.GetCellText(row, column))];

    private IEnumerable<string> Lines() => _harness.Dump().Split('\n').Where(static line => line.StartsWith('#'));
}
