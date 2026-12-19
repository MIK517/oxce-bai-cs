using System.Text;
using Oxce.Core.Graphics;
using Oxce.Core.Text;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>Widgets 3 (Phase 8 branch 1 S11a and S11b): TextList.cpp and ScrollBar.cpp.</summary>
public sealed class WidgetTextListTests
{
    [Fact]
    public void AddRowPlacesCellsByColumnsAndMarginAndStacksRows()
    {
        var list = NewList(20, 10);
        list.SetColumns(5, 7);
        list.Margin = 1;
        list.AddRow("A", "B");
        list.AddRow("B", "A");
        Assert.Equal(1, list.Cell(0, 0).X);
        Assert.Equal(6, list.Cell(0, 1).X);
        Assert.Equal(5, list.Cell(0, 0).Width);
        Assert.Equal(7, list.Cell(0, 1).Width);
        var small = WidgetsTests.Small;
        Assert.Equal(list.Cell(0, 0).Height + small.Spacing, list.Cell(1, 0).Y);
        Assert.Equal(2, list.TextRowCount);
        Assert.Equal(1, list.LastRowIndex);
        Assert.Equal("A", list.GetCellText(1, 1));
        Assert.Equal(list.X + 6, list.GetColumnX(1));
    }

    [Fact]
    public void CondensedColumnsFollowTheTextWidth()
    {
        var list = NewList(20, 10);
        list.SetColumns(9, 9);
        list.Condensed = true;
        list.AddRow("AB", "A");
        Assert.Equal(list.Cell(0, 0).GetTextWidth(), list.Cell(0, 1).X);
    }

    [Fact]
    public void FloodingCellsAre340Wide()
    {
        var list = NewList(20, 10);
        list.SetColumns(4);
        list.Flooding = true;
        list.AddRow("A");
        Assert.Equal(340, list.Cell(0, 0).Width);
    }

    [Fact]
    public void WrappedRowsCountOncePerLineAndRemoveTogether()
    {
        var list = NewList(20, 10);
        list.SetColumns(4);
        list.WordWrap = true;
        list.AddRow("A");
        list.AddRow("A A A");
        Assert.Equal(2, list.TextRowCount);
        Assert.True(list.PhysicalRowCount > 2);
        Assert.Equal(list.GetNumTextLines(1), list.PhysicalRowCount - 1);
        list.RemoveLastRow();
        Assert.Equal(1, list.TextRowCount);
        Assert.Equal(1, list.PhysicalRowCount);
        list.ClearList();
        Assert.Equal(0, list.PhysicalRowCount);
    }

    [Fact]
    public void DotsFillToTheColumnWidthAndTheLastColumnGetsSpaces()
    {
        var list = NewList(30, 10);
        list.SetColumns(8, 6);
        list.Dot = true;
        list.AddRow("A", "B");
        Assert.StartsWith("A.", list.GetCellText(0, 0), StringComparison.Ordinal);
        Assert.StartsWith("B ", list.GetCellText(0, 1), StringComparison.Ordinal);
        list.SetAlign(TextHorizontalAlign.Right, 0);
        list.AddRow("A", "B");
        Assert.EndsWith(" A", list.GetCellText(1, 0), StringComparison.Ordinal);
    }

    [Fact]
    public void VisibleRowsCountTheFontLinesThatStartInTheHeight()
    {
        var list = NewList(20, 5);
        var line = WidgetsTests.Small.Height + WidgetsTests.Small.Spacing;
        Assert.Equal((5 + line - 1) / line, list.VisibleRows);
        list.SetHeight(1);
        Assert.Equal(1, list.VisibleRows);
    }

    [Fact]
    public void DrawBlitsTheVisibleRowsAndColorSetsTheCells()
    {
        var list = NewList(4, 2);
        list.SetColumns(4);
        list.AddRow("A");
        list.SetColor(7);
        Assert.Equal(7, list.Cell(0, 0).Color);
        list.Draw();
        Assert.Contains(Enumerable.Range(0, 4), x => list.Buffer!.GetPixel(x, 0) != 0);
        list.ClearList();
        list.Draw();
        Assert.DoesNotContain(Enumerable.Range(0, 4), x => list.Buffer!.GetPixel(x, 0) != 0);
    }

    [Fact]
    public void MoreCellsThanColumnsIsRefused()
    {
        var list = NewList(20, 10);
        list.SetColumns(4);
        Assert.Throws<NotSupportedException>(() => list.AddRow("A", "B"));
    }

    [Fact]
    public void SetAlignWithoutAColumnAlignsEveryColumn()
    {
        var list = NewList(20, 10);
        list.SetColumns(4, 4);
        list.SetAlign(TextHorizontalAlign.Right);
        list.AddRow("A", "B");
        Assert.Equal(TextHorizontalAlign.Right, list.Cell(0, 0).Align);
        Assert.Equal(TextHorizontalAlign.Right, list.Cell(0, 1).Align);
    }

    [Fact]
    public void CentredDotsPadBothSidesAndDotFirstColumnLeavesTheOthers()
    {
        var list = NewList(30, 10);
        list.SetColumns(8, 6);
        list.Dot = true;
        list.SetAlign(TextHorizontalAlign.Center, 0);
        list.AddRow("A", "B");
        Assert.StartsWith(" ", list.GetCellText(0, 0), StringComparison.Ordinal);
        Assert.EndsWith(".", list.GetCellText(0, 0), StringComparison.Ordinal);
        list.DotFirstColumn = true;
        list.AddRow("A", "B");
        Assert.Equal("B", list.GetCellText(1, 1));
        Assert.NotEqual("A", list.GetCellText(1, 0));
    }

    [Fact]
    public void ARowTakesItsTallestCellsHeightAndTheNextRowStartsBelowIt()
    {
        var small = WidgetsTests.Small;
        var list = NewList(20, 20);
        list.SetColumns(4, 9);
        list.WordWrap = true;
        list.AddRow("A A A", "A");
        Assert.True(list.Cell(0, 0).Height > small.Height);
        Assert.Equal(list.Cell(0, 0).Height, list.Cell(0, 1).Height);
        list.AddRow();
        Assert.Equal(list.Cell(0, 1).Height + small.Spacing, list.Cell(1, 0).Y);
        Assert.Equal(small.Height, list.Cell(1, 0).Height);
        Assert.Equal(list.Cell(1, 0).Y, list.GetRowY(1) - list.Y);
        Assert.Equal(list.Cell(0, 0).GetTextHeight(), list.GetTextHeight(0));
    }

    [Fact]
    public void SetBigDrawsTheCellsBigAndRecountsTheVisibleRows()
    {
        var big = WidgetsTests.Big;
        var list = NewList(20, 7);
        list.SetColumns(9);
        list.SetBig();
        Assert.Equal((7 + big.Height + big.Spacing - 1) / (big.Height + big.Spacing), list.VisibleRows);
        list.AddRow("A");
        Assert.Same(big, list.Cell(0, 0).Font);
    }

    [Fact]
    public void TheSecondaryColorAndTheCellSettersReachTheCells()
    {
        var list = NewList(20, 10);
        list.SetColumns(4, 4);
        list.SetSecondaryColor(9);
        list.AddRow("A", "B");
        Assert.Equal(9, list.Cell(0, 1).SecondaryColor);
        list.SetCellText(0, 1, "A");
        Assert.Equal("A", list.GetCellText(0, 1));
        list.SetCellColor(0, 0, 3);
        Assert.Equal(3, list.Cell(0, 0).Color);
        Assert.Equal(0, list.Cell(0, 1).Color);
        list.SetRowColor(0, 4);
        Assert.Equal(4, list.Cell(0, 0).Color);
        Assert.Equal(4, list.Cell(0, 1).Color);
    }

    [Fact]
    public void DrawPlacesOnlyTheVisibleRowsOneBelowAnother()
    {
        var small = WidgetsTests.Small;
        var list = NewList(4, 1);
        list.SetColumns(4);
        list.AddRow("A");
        list.AddRow("A");
        Assert.Equal(1, list.VisibleRows);
        list.Cell(1, 0).SetY(99);
        list.Draw();
        Assert.Equal(0, list.Cell(0, 0).Y);
        Assert.Equal(99, list.Cell(1, 0).Y);
        list.SetHeight(50);
        list.Draw();
        Assert.Equal(list.Cell(0, 0).Height + small.Spacing, list.Cell(1, 0).Y);
    }

    [Fact]
    public void VisibleRowsBeforeTheFontsAreRefusedUnlessTheHeightIsZero()
    {
        var list = new TextList(4, 0);
        list.SetHeight(0);
        Assert.Throws<InvalidOperationException>(() => list.SetHeight(3));
        Assert.Throws<InvalidOperationException>(() => new TextList(4, 4).AddRow("A"));
    }

    [Fact]
    public void AFloodedCondensedRowWithoutDotsReadsNoColumns()
    {
        var list = NewList(20, 10);
        list.Flooding = true;
        list.Condensed = true;
        list.AddRow("A", "B");
        Assert.Equal(list.Cell(0, 0).GetTextWidth(), list.Cell(0, 1).X);
        list.Dot = true;
        Assert.Throws<NotSupportedException>(() => list.AddRow("A"));
    }

    [Fact]
    public void HighContrastReachesTheCellsAddedBeforeAndAfter()
    {
        string Drawn(bool before, bool after)
        {
            var list = NewList(4, 2);
            list.SetColumns(4);
            list.SetColor(5);
            if (before) list.SetHighContrast(true);
            list.AddRow("A");
            if (after) list.SetHighContrast(true);
            list.Draw();
            return string.Join(' ', Enumerable.Range(0, 4).Select(x => list.Buffer!.GetPixel(x, 0)));
        }

        var plain = Drawn(false, false);
        Assert.NotEqual(plain, Drawn(true, false));
        Assert.NotEqual(plain, Drawn(false, true));
    }

    [Fact]
    public void ThePaletteReachesTheCellsAddedBeforeAndAfter()
    {
        var list = NewList(4, 2);
        list.SetColumns(4);
        list.AddRow("A");
        var palette = new IndexedPalette(new Rgba32[256]);
        list.SetPalette(palette);
        list.AddRow("A");
        Assert.Same(palette, list.Cell(0, 0).Palette);
        Assert.Same(palette, list.Cell(1, 0).Palette);
    }

    [Fact]
    public void IgnoreSeparatorsReachesTheWrap()
    {
        string Wrapped(bool ignore)
        {
            var list = NewList(20, 10);
            list.SetColumns(5);
            list.WordWrap = true;
            list.IgnoreSeparators = ignore;
            list.AddRow("AA-AA");
            return string.Concat(list.Cell(0, 0).ProcessedText.Select(static c => char.ConvertFromUtf32(c)));
        }

        Assert.NotEqual(Wrapped(false), Wrapped(true));
    }

    [Fact]
    public void ScrollingMovesByRowsWheelOrToTheEndsAndClamps()
    {
        var list = NewList(4, 1);
        list.SetColumns(4);
        for (var i = 0; i < 6; ++i) list.AddRow("A");
        Assert.Equal(1, list.VisibleRows);
        list.ScrollDown(false);
        Assert.Equal(1, list.Scroll);
        list.ScrollDown(false, true);
        Assert.Equal(4, list.Scroll);
        list.ScrollDown(false, false, 9);
        Assert.Equal(5, list.Scroll);
        list.ScrollUp(false, false, 2);
        Assert.Equal(3, list.Scroll);
        list.ScrollUp(false, true);
        Assert.Equal(0, list.Scroll);
        list.ScrollDown(true);
        Assert.Equal(5, list.Scroll);
        Assert.Equal(0, list.Cell(5, 0).Y);
        list.ScrollUp(true);
        Assert.Equal(0, list.Scroll);
        list.Scrolling = false;
        list.ScrollDown(true);
        Assert.Equal(0, list.Scroll);
        list.Scrolling = true;
        list.ScrollTo(3);
        list.ClearList();
        Assert.Equal(0, list.Scroll);
    }

    [Fact]
    public void AListThatFitsDoesNotScroll()
    {
        var list = NewList(4, 50);
        list.SetColumns(4);
        list.AddRow("A");
        list.ScrollTo(1);
        list.ScrollDown(true);
        Assert.Equal(0, list.Scroll);
    }

    [Fact]
    public void TheArrowButtonsSitBesideTheListAndFollowIt()
    {
        var list = NewList(20, 30);
        Assert.Equal(ArrowShape.BigUp, list.Up.Shape);
        Assert.Equal(ArrowShape.BigDown, list.Down.Shape);
        Assert.Equal((24, 0), (list.Up.X, list.Up.Y));
        Assert.Equal((24, 16), (list.Down.X, list.Down.Y));
        list.SetX(5);
        list.SetY(7);
        Assert.Equal((29, 7), (list.Up.X, list.Up.Y));
        Assert.Equal((29, 23), (list.Down.X, list.Down.Y));
        list.SetHeight(40);
        Assert.Equal(33, list.Down.Y);
        list.SetScrolling(false, 10);
        Assert.False(list.Scrolling);
        Assert.Equal(35, list.Up.X);
        Assert.Equal(35, list.Down.X);
        list.SetColor(6);
        Assert.Equal(6, list.Up.Color);
        Assert.Equal(6, list.Down.Color);
    }

    [Fact]
    public void TheArrowButtonsShowWhileTheRowsOutnumberTheVisibleOnesAndScrollTheList()
    {
        var list = NewList(4, 1);
        list.SetColumns(4);
        list.AddRow("A");
        Assert.False(list.Up.Visible);
        Assert.False(list.Down.Visible);
        list.AddRow("A");
        Assert.True(list.Up.Visible);
        Assert.True(list.Down.Visible);
        list.RemoveLastRow();
        Assert.False(list.Down.Visible);
        list.AddRow("A");
        list.SetHeight(50);
        Assert.False(list.Up.Visible);
        list.SetHeight(1);
        Assert.True(list.Up.Visible);
        Assert.IsAssignableFrom<IArrowScrollList>(list);
        list.ScrollDown(false);
        Assert.Equal(1, list.Scroll);
        var target = new IndexedSurface(40, 20);
        list.SetColor(6);
        list.Blit(target);
        Assert.Contains(Enumerable.Range(0, 13 * 13), i => target.GetPixel(8 + (i % 13), 1 + (i / 13)) != 0); // the up button, below the down button's last row
    }

    [Fact]
    public void AScreenHasOnlyOneScrollableTextListWhenExactlyOneOverflows()
    {
        var state = new TestState(WidgetsTests.SharedContext.Value);
        var first = NewList(4, 1);
        var second = NewList(4, 1);
        first.SetColumns(4);
        second.SetColumns(4);
        state.Add(first);
        state.Add(second);
        state.Add(new Text(4, 4));
        Assert.False(state.HasOnlyOneScrollableTextList());
        first.AddRow("A");
        first.AddRow("A");
        Assert.True(state.HasOnlyOneScrollableTextList());
        second.AddRow("A");
        Assert.True(state.HasOnlyOneScrollableTextList());
        second.AddRow("A");
        Assert.False(state.HasOnlyOneScrollableTextList());
    }

    [Fact]
    public void TheWheelScrollsByItsSpeedOutsideTheNoScrollAreaAndTheArrowsEdges()
    {
        var ui = new UiOptions { MousewheelSpeed = 2 };
        var list = NewList(8, 1, ui: ui);
        list.SetColumns(8);
        for (var i = 0; i < 8; ++i) list.AddRow("A");
        Wheel(list, Text.WheelDown, 3);
        Assert.Equal(2, list.Scroll);
        Wheel(list, Text.WheelUp, 3);
        Assert.Equal(0, list.Scroll);
        list.SetNoScrollArea(2, 4);
        Wheel(list, Text.WheelDown, 3);
        Assert.Equal(0, list.Scroll);
        // TextList::isInsideNoScrollArea takes an int: 4.9 is still the area's last pixel.
        Assert.True(list.IsInsideNoScrollArea(4.9));
        Assert.False(list.IsInsideNoScrollArea(1.9));
        Wheel(list, Text.WheelDown, 5);
        Assert.Equal(2, list.Scroll);
        ui.ChangeValueByMouseWheel = 1;
        Wheel(list, Text.WheelDown, 0);
        Assert.Equal(2, list.Scroll);
        Wheel(list, Text.WheelDown, 1);
        Assert.Equal(4, list.Scroll);
    }

    [Fact]
    public void AnAddedListsButtonsTakeTheScreensClock()
    {
        var state = new TestState(new ScreenContext(WidgetsTests.SharedContext.Value.Content) { Clock = static () => 42 });
        var list = NewList(4, 1);
        state.Add(list);
        Assert.Equal(42, list.Up.Clock());
        Assert.Equal(42, list.Down.Clock());
        var other = NewList(4, 1);
        new TestState(new ScreenContext(WidgetsTests.SharedContext.Value.Content) { Clock = static () => 7 }).Add(other, "x", "y");
        Assert.Equal(7, other.Down.Clock());
    }

    [Fact]
    public void HandlePassesTheActionToTheDownButton()
    {
        var list = NewList(8, 30, ui: new UiOptions { MousewheelSpeed = 2 });
        list.SetColumns(8);
        for (var i = 0; i < 40; ++i) list.AddRow("A");
        list.Handle(InterfaceAction.MouseButton(true, Text.WheelDown, 14, 20));
        Assert.Equal(2, list.Scroll);
    }

    [Fact]
    public void TheArrowColumnGivesEachRowALeftAndRightArrowWithTheHandlers()
    {
        var list = NewList(20, 30, 5);
        list.SetColumns(20);
        list.SetArrowColor(6);
        var left = 0;
        var right = 0;
        list.OnLeftArrowClick(_ => left++);
        list.SetArrowColumn(30, ArrowOrientation.Vertical);
        Assert.Equal((35, 58), (list.ArrowsLeftEdge, list.ArrowsRightEdge));
        list.AddRow("A");
        list.OnRightArrowClick(_ => right++);
        list.SetArrowColumn(30, ArrowOrientation.Horizontal);
        list.AddRow("A");
        Assert.Equal(ArrowShape.SmallUp, list.LeftArrow(0).Shape);
        Assert.Equal(ArrowShape.SmallDown, list.RightArrow(0).Shape);
        Assert.Equal(ArrowShape.SmallLeft, list.LeftArrow(1).Shape);
        Assert.Equal(ArrowShape.SmallRight, list.RightArrow(1).Shape);
        Assert.Equal((35, 47), (list.LeftArrow(0).X, list.RightArrow(0).X));
        Assert.Equal((11, 8), (list.LeftArrow(0).Width, list.LeftArrow(0).Height));
        Assert.Equal(6, list.RightArrow(1).Color);

        var target = new IndexedSurface(80, 40);
        list.Blit(target);
        var rowY = list.GetRowY(1);
        Assert.Equal(rowY, list.LeftArrow(1).Y);
        Assert.Equal(rowY, list.RightArrow(1).Y);

        Click(list, 36, rowY + 7); // below row 0's 8-pixel arrows
        Click(list, 48, rowY + 7);
        Assert.Equal((1, 1), (left, right));
        Click(list, 48, 0); // row 0's right arrow, hooked after it was added
        Assert.Equal(2, right);

        list.RemoveLastRow();
        list.SetArrowColumn(-1, ArrowOrientation.Vertical);
        Assert.Equal((0, 0), (list.ArrowsLeftEdge, list.ArrowsRightEdge));
    }

    [Fact]
    public void TheArrowRowsShownGetTheActionsAndUnpressReachesThem()
    {
        var list = NewList(20, 1, 0);
        list.SetColumns(20);
        list.SetArrowColumn(30, ArrowOrientation.Vertical);
        var pressed = 0;
        var released = 0;
        list.OnLeftArrowPress(_ => pressed++);
        list.OnLeftArrowRelease(_ => released++);
        list.AddRow("A");
        list.AddRow("A");
        Assert.Equal(1, list.VisibleRows);
        list.Blit(new IndexedSurface(80, 40));
        // The second row is not visible: its arrow, left at the list's top, gets no press.
        list.LeftArrow(1).SetY(0);
        list.Handle(InterfaceAction.MouseButton(true, 1, 31, 0));
        Assert.Equal(1, pressed);
        list.Unpress();
        Assert.Equal(1, released);
    }

    [Fact]
    public void TheWheelDoesNotScrollOverTheArrowColumnWhenItChangesValues()
    {
        var list = NewList(8, 1, ui: new UiOptions { MousewheelSpeed = 1, ChangeValueByMouseWheel = 1 });
        list.SetColumns(8);
        list.SetArrowColumn(2, ArrowOrientation.Vertical);
        for (var i = 0; i < 8; ++i) list.AddRow("A");
        Wheel(list, Text.WheelDown, 0);
        Assert.Equal(1, list.Scroll);
        Wheel(list, Text.WheelDown, 3);
        Assert.Equal(1, list.Scroll);
    }

    [Fact]
    public void ASelectableListHighlightsTheRowUnderTheCursorOverItsBackground()
    {
        var line = WidgetsTests.Small.Height + WidgetsTests.Small.Spacing;
        var list = NewList(6, line * 3, 0);
        list.SetColumns(6);
        list.Selectable = true;
        var background = new Surface(40, 40);
        for (var y = 0; y < 40; ++y)
            for (var x = 0; x < 40; ++x) background.Buffer!.SetPixel(x, y, 40);
        list.SetBackground(background);
        var pressed = 0;
        list.OnMousePress(_ => pressed++);
        list.AddRow("A");
        list.AddRow("A");
        Assert.Equal(0, list.SelectedRow); // the reference's _selRow starts at 0

        list.Handle(InterfaceAction.MouseMotion(1, line + 1));
        Assert.Equal(1, list.SelectedRow);
        Assert.True(list.Selector!.Visible);
        Assert.Equal(list.GetRowY(1), list.Selector.Y);
        Assert.Equal(line, list.Selector.Height);
        var shaded = list.Selector.Buffer!.GetPixel(0, 0);
        Assert.NotEqual(40, shaded);
        Assert.NotEqual(0, shaded);
        var target = new IndexedSurface(40, 40);
        list.Blit(target);
        Assert.Equal(shaded, target.GetPixel(5, list.GetRowY(1)));

        Click(list, 1, line + 1);
        Assert.Equal(1, pressed);
        // Below the rows: no row, no press, no selector.
        list.Handle(InterfaceAction.MouseMotion(1, line * 2 + 1));
        Assert.Equal(-1, list.SelectedRow);
        Assert.False(list.Selector.Visible);
        Click(list, 1, line * 2 + 1);
        Assert.Equal(1, pressed);

        list.Handle(InterfaceAction.MouseMotion(1, 1));
        Assert.True(list.Selector.Visible);
        list.Handle(InterfaceAction.MouseMotion(30, 30));
        Assert.False(list.Selector.Visible);
    }

    [Fact]
    public void ARowCutByTheListsEdgeGetsAHalfHeightSelectorAndNoBackgroundIsRefused()
    {
        var line = WidgetsTests.Small.Height + WidgetsTests.Small.Spacing;
        var list = NewList(6, line + 1, 0);
        list.SetColumns(6);
        list.Selectable = true;
        list.AddRow("A");
        list.AddRow("A");
        Assert.Throws<InvalidOperationException>(() => list.Handle(InterfaceAction.MouseMotion(1, 1)));
        list.SetBackground(new Surface(40, 40));
        list.Handle(InterfaceAction.MouseMotion(1, line));
        Assert.Equal(1, list.SelectedRow);
        Assert.Equal(line / 2, list.Selector!.Height);
        list.SetX(3);
        list.SetY(4);
        Assert.Equal((3, 4), (list.Selector.X, list.Selector.Y));
    }

    [Fact]
    public void TheBorderAndTheBattlescapeThemesBorderColourTheArrows()
    {
        var list = NewList(6, 6);
        list.SetBorderColor(9);
        Assert.Equal((9, 9), (list.Up.Color, list.Down.Color));
        list.ApplyBattlescapeTheme(new RuntimeInterfaceElement(null, null, null, null, 1, null, 12, 0, false), static () => throw new InvalidOperationException());
        Assert.Equal((12, 12), (list.Up.Color, list.Down.Color));
        list.ApplyBattlescapeTheme(new RuntimeInterfaceElement(null, null, null, null, 1, null, null, 0, false), static () => throw new InvalidOperationException());
        Assert.Equal(255, list.Down.Color);
    }

    private static void Click(TextList list, int x, int y)
    {
        list.Handle(InterfaceAction.MouseButton(true, 1, x, y));
        list.Handle(InterfaceAction.MouseButton(false, 1, x, y));
    }

    private static void Wheel(TextList list, byte button, int x)
    {
        list.Handle(InterfaceAction.MouseButton(true, button, x, 0));
        list.Handle(InterfaceAction.MouseButton(false, button, x, 0));
    }

    [Fact]
    public void TheScrollBarSitsBetweenTheButtonsFollowsTheListAndTakesItsColours()
    {
        var list = NewList(20, 60);
        var bar = list.ScrollBar;
        Assert.Equal((24, 14, 13, 32), (bar.X, bar.Y, bar.Width, bar.Height));
        Assert.Equal((25, 14, 11), (bar.Track.X, bar.Track.Y, bar.Track.Width));
        Assert.False(list.IsScrollbarVisible);
        list.SetX(5);
        list.SetY(7);
        Assert.Equal((29, 21), (bar.X, bar.Y));
        Assert.Equal((30, 29), (bar.Track.X, bar.Thumb.X));
        list.SetHeight(70);
        Assert.Equal(42, bar.Height);
        Assert.Equal(42, bar.Thumb.Height);
        list.SetHeight(20);
        Assert.Equal(1, bar.Height);
        list.SetScrolling(true, 10);
        Assert.Equal(35, bar.X);
        list.SetColor(6);
        Assert.Equal(6, list.ScrollbarColor);
        list.SetArrowColor(9);
        Assert.Equal(9, list.ScrollbarColor);
        list.SetBorderColor(11);
        Assert.Equal(11, bar.Color);
        list.SetHighContrast(true);
        Assert.True(bar.HighContrast);
        var palette = new IndexedPalette(new Rgba32[256]);
        list.SetPalette(palette);
        Assert.Same(palette, bar.Palette);
        Assert.Same(palette, bar.Track.Palette);
        Assert.Same(palette, bar.Thumb.Palette);
    }

    [Fact]
    public void TheScrollBarShowsWithTheButtonsAndDrawsAHollowThumbAtTheScroll()
    {
        var list = NewList(20, 60);
        list.SetColumns(20);
        var v = list.VisibleRows;
        for (var i = 0; i < v; ++i) list.AddRow("A");
        Assert.False(list.IsScrollbarVisible);
        for (var i = 0; i < 3 * v; ++i) list.AddRow("A");
        Assert.True(list.IsScrollbarVisible);
        list.SetColor(6);
        var target = new IndexedSurface(60, 60);
        list.Blit(target);
        var bar = list.ScrollBar;
        Assert.Equal((0, 8), (bar.ThumbY, bar.ThumbHeight));
        var thumb = bar.Thumb.Buffer!;
        Assert.Equal(7, thumb.GetPixel(0, 0)); // the corner pixels
        Assert.Equal(10, thumb.GetPixel(0, 7));
        Assert.Equal(10, thumb.GetPixel(12, 0));
        Assert.Equal(8, thumb.GetPixel(0, 3)); // the outer edge
        Assert.Equal(11, thumb.GetPixel(12, 3));
        Assert.Equal(0, thumb.GetPixel(5, 3)); // hollow
        Assert.Equal(8, thumb.GetPixel(5, 5));
        Assert.Equal(7, thumb.GetPixel(10, 5));
        Assert.Equal(10, thumb.GetPixel(2, 5));
        Assert.Equal(10, thumb.GetPixel(10, 2));
        Assert.Equal(0, thumb.GetPixel(0, 8));
        Assert.Equal(7, target.GetPixel(24, 14));
        list.ScrollTo(2 * v);
        list.Blit(target);
        Assert.Equal(16, bar.ThumbY);
        Assert.Equal(7, bar.Thumb.Buffer!.GetPixel(0, 16));
        Assert.Equal(0, bar.Thumb.Buffer!.GetPixel(0, 0));
    }

    [Fact]
    public void AShortThumbIsNotHollowedAndTheTrackDarkensTheBackground()
    {
        var list = NewList(20, 36);
        list.SetColumns(20);
        var v = list.VisibleRows;
        for (var i = 0; i < 4 * v; ++i) list.AddRow("A");
        var background = new Surface(60, 60);
        background.Buffer!.Clear(40);
        list.SetBackground(background);
        list.SetColor(6);
        list.Blit(new IndexedSurface(60, 60));
        var bar = list.ScrollBar;
        Assert.Equal(2, bar.ThumbHeight); // ceil(v * 8 / (4 * v))
        Assert.Equal(7, bar.Thumb.Buffer!.GetPixel(0, 0));
        Assert.Equal(10, bar.Thumb.Buffer!.GetPixel(0, 1));
        var expected = new IndexedSurface(1, 1);
        expected.Clear(40);
        expected.OffsetColorBlocks(-5, 16);
        Assert.Equal(expected.GetPixel(0, 0), bar.Track.Buffer!.GetPixel(3, 3));
    }

    [Fact]
    public void DraggingTheThumbScrollsTheListAndTheWheelOverTheBarScrollsIt()
    {
        var list = NewList(20, 60);
        list.SetColumns(20);
        var v = list.VisibleRows;
        for (var i = 0; i < 4 * v; ++i) list.AddRow("A");
        list.Blit(new IndexedSurface(60, 60));
        // Grabbed on the thumb, two pixels below its top: the offset keeps it under the cursor.
        list.Handle(InterfaceAction.MouseButton(true, 1, 30, 16));
        Assert.Equal(0, list.Scroll);
        list.Handle(InterfaceAction.MouseMotion(30, 14 + 16 + 2, 1));
        Assert.Equal((int)Math.Floor(16 * 4.0 * v / 32 + 0.5), list.Scroll);
        list.Handle(InterfaceAction.MouseMotion(30, 200, 1));
        Assert.Equal(3 * v, list.Scroll);
        list.Handle(InterfaceAction.MouseButton(false, 1, 30, 200));
        list.Handle(InterfaceAction.MouseMotion(30, 14, 0));
        Assert.Equal(3 * v, list.Scroll);
        list.Blit(new IndexedSurface(60, 60));
        // Grabbed off the thumb: centred on the cursor at once.
        list.Handle(InterfaceAction.MouseButton(true, 1, 30, 14 + 12));
        Assert.Equal((int)Math.Floor((12 - 4) * 4.0 * v / 32 + 0.5), list.Scroll);
        list.Handle(InterfaceAction.MouseButton(false, 1, 30, 14 + 12));
        list.ScrollTo(0);
        list.Handle(InterfaceAction.MouseButton(true, Text.WheelDown, 30, 20));
        Assert.Equal(list.MousewheelSpeed, list.Scroll);
        list.Handle(InterfaceAction.MouseButton(true, Text.WheelUp, 30, 20));
        Assert.Equal(0, list.Scroll);
    }

    [Fact]
    public void AScrollBarWithoutAListIsRefused()
    {
        var bar = new ScrollBar(13, 20);
        bar.Invalidate();
        Assert.Throws<InvalidOperationException>(() => bar.Blit(new IndexedSurface(20, 20)));
        Assert.Throws<InvalidOperationException>(() => bar.Handle(InterfaceAction.MouseButton(true, Text.WheelUp, 2, 2)));
    }

    [Fact]
    public void PageUpAndDownScrollByTheVisibleRowsOnTheOnlyScrollableList()
    {
        var state = new TestState(WidgetsTests.SharedContext.Value);
        var list = NewList(20, 60);
        list.SetColumns(20);
        state.Add(list);
        var v = list.VisibleRows;
        for (var i = 0; i < 4 * v; ++i) list.AddRow("A");
        list.Handle(InterfaceAction.KeyboardKey(true, TextList.KeyPageDown));
        Assert.Equal(v, list.Scroll);
        list.Handle(InterfaceAction.KeyboardKey(false, TextList.KeyPageDown));
        list.Handle(InterfaceAction.KeyboardKey(true, 'a'));
        Assert.Equal(v, list.Scroll);
        list.Handle(InterfaceAction.KeyboardKey(true, TextList.KeyPageUp));
        Assert.Equal(0, list.Scroll);
        var fits = NewList(20, 60);
        fits.Handle(InterfaceAction.KeyboardKey(true, TextList.KeyPageDown)); // a list that fits reads no screen
        var other = NewList(20, 60);
        other.SetColumns(20);
        for (var i = 0; i < 4 * v; ++i) other.AddRow("A");
        Assert.Throws<InvalidOperationException>(() => other.Handle(InterfaceAction.KeyboardKey(true, TextList.KeyPageDown)));
    }

    [Fact]
    public void WithSeveralScrollableListsPageDownScrollsTheListUnderTheCursor()
    {
        var state = new TestState(WidgetsTests.SharedContext.Value);
        var first = NewList(20, 60);
        var second = NewList(20, 60, 100);
        foreach (var list in new[] { first, second })
        {
            list.SetColumns(20);
            state.Add(list);
            for (var i = 0; i < 4 * list.VisibleRows; ++i) list.AddRow("A");
        }

        Assert.Throws<NotSupportedException>(() => first.Handle(InterfaceAction.KeyboardKey(true, TextList.KeyPageDown)));
        first.CursorPosition = () => (120, 60);
        second.CursorPosition = () => (120, 60);
        Assert.True(second.IsMouseCursorOverMe());
        Assert.False(first.IsMouseCursorOverMe());
        first.Handle(InterfaceAction.KeyboardKey(true, TextList.KeyPageDown));
        second.Handle(InterfaceAction.KeyboardKey(true, TextList.KeyPageDown));
        Assert.Equal(0, first.Scroll);
        Assert.Equal(second.VisibleRows, second.Scroll);
    }

    [Fact]
    public void AScrollLeftPastTheRowsIsRefused()
    {
        var list = NewList(4, 1);
        list.SetColumns(4);
        for (var i = 0; i < 6; ++i) list.AddRow("A");
        list.ScrollDown(true);
        Assert.Equal(5, list.Scroll);
        for (var i = 0; i < 3; ++i) list.RemoveLastRow();
        Assert.Throws<NotSupportedException>(list.Draw);
        list.SetArrowColumn(10, ArrowOrientation.Vertical);
        Assert.Throws<NotSupportedException>(() => list.Handle(InterfaceAction.MouseMotion(1, 1)));
    }

    [Fact]
    public void RowsAddedBeforeTheArrowColumnAreRefusedWhereTheirArrowsAreRead()
    {
        var list = NewList(20, 30);
        list.SetColumns(20);
        list.AddRow("A");
        list.SetArrowColumn(30, ArrowOrientation.Vertical);
        Assert.Throws<NotSupportedException>(() => list.Blit(new IndexedSurface(80, 40)));
        Assert.Throws<NotSupportedException>(() => list.Handle(InterfaceAction.MouseMotion(1, 1)));
    }

    [Fact]
    public void ClearListKeepsTheArrowsOfTheOldRowsWhichTheNewRowsRead()
    {
        // TextList::clearList deletes the texts and the rows only: _arrowLeft and _arrowRight keep growing, read by row number from the oldest.
        var list = NewList(20, 30);
        list.SetColumns(20);
        list.SetArrowColumn(30, ArrowOrientation.Vertical);
        list.AddRow("A");
        list.AddRow("A");
        var (left, right) = (list.LeftArrow(0), list.RightArrow(0));
        list.ClearList();
        list.SetArrowColumn(40, ArrowOrientation.Horizontal);
        list.AddRow("A");
        Assert.Same(left, list.LeftArrow(0));
        Assert.Same(right, list.RightArrow(0));
        Assert.Equal((ArrowShape.SmallUp, 30), (list.LeftArrow(0).Shape, list.LeftArrow(0).X));
        // The new row's own arrows come after the two old rows'.
        Assert.Equal((ArrowShape.SmallLeft, 40), (list.LeftArrow(2).Shape, list.LeftArrow(2).X));
    }

    [Fact]
    public void AClearedListsScrollBarIsDrawnWithAThumbAsHighAsTheBar()
    {
        var list = NewList(8, 40);
        list.SetColumns(8);
        for (var i = 0; i < 60; ++i) list.AddRow("A");
        list.SetColor(10);
        list.ScrollTo(20);
        list.ClearList();
        // No updateArrows in clearList: the bar stays, over no rows.
        Assert.True(list.ScrollBar.Visible);
        list.ScrollBar.Draw();
        Assert.Equal((0, (int)ushort.MaxValue), (list.ScrollBar.ThumbY, list.ScrollBar.ThumbHeight));
        var thumb = list.ScrollBar.Thumb.Buffer!;
        Assert.Equal(list.ScrollBar.Color + 1, thumb.GetPixel(0, 0));
        Assert.Equal(list.ScrollBar.Color + 2, thumb.GetPixel(0, thumb.Height - 1));
    }

    [Fact]
    public void ASelectableListUnderTheCursorBeforeItsFontsIsRefused()
    {
        var list = new TextList(8, 0) { Selectable = true };
        Assert.Throws<InvalidOperationException>(() => list.MouseOver(InterfaceAction.MouseMotion(1, 0)));
    }

    [Fact]
    public void ThinkRunsTheHeldButtonsScrollTimers()
    {
        long now = 1000;
        var list = NewList(20, 30);
        list.SetColumns(20);
        for (var i = 0; i < 20; ++i) list.AddRow("A");
        list.Up.Clock = () => now;
        list.Down.Clock = () => now;
        list.Handle(InterfaceAction.MouseButton(true, 1, 26, 20));
        now += 1000;
        list.Think();
        Assert.True(list.Scroll > 0);
        list.Handle(InterfaceAction.MouseButton(false, 1, 26, 20));
        var scroll = list.Scroll;
        list.Handle(InterfaceAction.MouseButton(true, 1, 26, 2));
        now += 1000;
        list.Think();
        Assert.True(list.Scroll < scroll);
    }

    [Fact]
    public void HandlePassesTheActionToTheUpButton()
    {
        var list = NewList(20, 30);
        list.SetColumns(20);
        for (var i = 0; i < 20; ++i) list.AddRow("A");
        list.ScrollDown(true);
        var scroll = list.Scroll;
        list.Handle(InterfaceAction.MouseButton(true, Text.WheelUp, 26, 2));
        Assert.Equal(scroll - list.MousewheelSpeed, list.Scroll);
    }

    [Fact]
    public void TheDragRoundsHalfAwayFromZero()
    {
        var list = NewList(20, 60);
        list.SetColumns(20);
        var v = list.VisibleRows;
        for (var i = 0; i < 4 * v; ++i) list.AddRow("A");
        list.Blit(new IndexedSurface(60, 60));
        // A thumb position whose scroll is an even number and a half: truncation and banker's rounding both give less.
        var y = Enumerable.Range(1, 24).First(y => y * 4 * v % 32 == 16 && y * 4 * v / 32 % 2 == 0);
        list.Handle(InterfaceAction.MouseButton(true, 1, 30, 14));
        list.Handle(InterfaceAction.MouseMotion(30, 14 + y + 0.5, 1));
        Assert.Equal(y * 4 * v / 32 + 1, list.Scroll);
    }

    [Fact]
    public void TheTrackAndThumbFollowTheBarAndTheTrackIsBlitted()
    {
        var list = NewList(20, 60);
        list.SetColumns(20);
        for (var i = 0; i < 4 * list.VisibleRows; ++i) list.AddRow("A");
        list.SetY(7);
        Assert.Equal((21, 21), (list.ScrollBar.Track.Y, list.ScrollBar.Thumb.Y));
        list.SetHeight(70);
        Assert.Equal(42, list.ScrollBar.Track.Height);
        var background = new Surface(80, 80);
        background.Buffer!.Clear(40);
        list.SetBackground(background);
        var target = new IndexedSurface(80, 80);
        list.Blit(target);
        Assert.Equal(list.ScrollBar.Track.Buffer!.GetPixel(3, 30), target.GetPixel(25 + 3, 21 + 30));
        Assert.NotEqual(0, target.GetPixel(28, 51));
    }

    [Fact]
    public void TheThumbIsHollowedFromSevenPixels()
    {
        var seen = new HashSet<int>();
        for (var height = 48; height <= 62; ++height)
        {
            var list = NewList(20, height);
            list.SetColumns(20);
            for (var i = 0; i < 4 * list.VisibleRows; ++i) list.AddRow("A");
            list.SetColor(6);
            list.Blit(new IndexedSurface(60, 80));
            var h = list.ScrollBar.ThumbHeight;
            seen.Add(h);
            Assert.Equal(h >= 7 ? 0 : 10, list.ScrollBar.Thumb.Buffer!.GetPixel(5, 3));
        }

        Assert.Contains(6, seen);
        Assert.Contains(7, seen);
    }

    [Fact]
    public void ScrollToAndScrollUpStopWhenScrollingIsOff()
    {
        var list = NewList(4, 1);
        list.SetColumns(4);
        for (var i = 0; i < 6; ++i) list.AddRow("A");
        list.ScrollTo(3);
        list.Scrolling = false;
        list.ScrollTo(1);
        Assert.Equal(3, list.Scroll);
        list.ScrollUp(true);
        Assert.Equal(3, list.Scroll);
        list.Scrolling = true;
        list.ScrollTo(-1); // a size_t in the reference: to the last page
        Assert.Equal(5, list.Scroll);
    }

    [Fact]
    public void TheSelectorDarkensByTenOrFiveWithHighContrast()
    {
        var line = WidgetsTests.Small.Height + WidgetsTests.Small.Spacing;
        var list = NewList(6, line * 3, 0);
        list.SetColumns(6);
        list.Selectable = true;
        var background = new Surface(40, 40);
        background.Buffer!.Clear(40);
        list.SetBackground(background);
        list.AddRow("A");
        list.Handle(InterfaceAction.MouseMotion(1, 1));
        Assert.Equal(32, list.Selector!.Buffer!.GetPixel(0, 0)); // 30, kept in its block
        list.SetHighContrast(true);
        list.Handle(InterfaceAction.MouseMotion(2, 1));
        Assert.Equal(35, list.Selector.Buffer!.GetPixel(0, 0));
    }

    [Fact]
    public void AWrappedRowCutAtTheTopGetsAHalfHeightSelectorAtTheListsTop()
    {
        var line = WidgetsTests.Small.Height + WidgetsTests.Small.Spacing;
        var list = NewWrappedList(line * 2, 20);
        list.Selectable = true;
        list.SetBackground(new Surface(80, 80));
        list.ScrollTo(1);
        list.Handle(InterfaceAction.MouseMotion(1, 21));
        Assert.Equal(0, list.SelectedRow);
        Assert.Equal(20, list.Selector!.Y);
        Assert.Equal((list.Cell(0, 0).Height + WidgetsTests.Small.Spacing) / 2, list.Selector.Height);
    }

    [Fact]
    public void ScrolledArrowsSkipAPartlyShownFirstRowAndStartAtTheScroll()
    {
        var line = WidgetsTests.Small.Height + WidgetsTests.Small.Spacing;
        var list = NewWrappedList(line * 2, 20);
        Assert.Equal(1, list.GetNumTextLines(0) - 1);
        var pressed = new List<int>();
        list.ScrollTo(1);
        list.SetArrowColor(6);
        var target = new IndexedSurface(80, 80);
        list.Blit(target);
        Assert.Equal(20 - line, list.LeftArrow(0).Y);
        Assert.Equal(list.GetRowY(1), list.LeftArrow(1).Y);
        // Row 0's arrows are above the list: neither drawn nor handled.
        Assert.All(Enumerable.Range(0, 11), x => Assert.Equal(0, target.GetPixel(30 + x, 20 - line + 1)));
        list.LeftArrow(0).OnMousePress(_ => pressed.Add(0));
        list.LeftArrow(1).OnMousePress(_ => pressed.Add(1));
        list.LeftArrow(2).OnMousePress(_ => pressed.Add(2));
        list.Handle(InterfaceAction.MouseButton(true, 1, 31, 20 - line + 1));
        list.Handle(InterfaceAction.MouseButton(false, 1, 31, 20 - line + 1));
        Assert.Empty(pressed);
        list.ScrollTo(3);
        list.Blit(target);
        Assert.Equal(20, list.LeftArrow(2).Y);
        list.LeftArrow(1).SetY(20);
        list.Handle(InterfaceAction.MouseButton(true, 1, 31, 21));
        Assert.Equal([2], pressed);
    }

    [Fact]
    public void TheArrowColumnsHandlersPaletteAndUnpressReachEveryRow()
    {
        var list = NewList(20, 60);
        list.SetColumns(20);
        list.SetArrowColumn(30, ArrowOrientation.Vertical);
        var palette = new IndexedPalette(new Rgba32[256]);
        list.SetPalette(palette);
        list.AddRow("A");
        list.AddRow("A");
        Assert.Same(palette, list.LeftArrow(1).Palette);
        Assert.Same(palette, list.RightArrow(1).Palette);
        var other = new IndexedPalette(new Rgba32[256]);
        list.SetPalette(other);
        Assert.Same(other, list.Up.Palette);
        Assert.Same(other, list.Down.Palette);
        Assert.Same(other, list.LeftArrow(0).Palette);
        Assert.Same(other, list.RightArrow(0).Palette);
        Assert.Same(other, list.Selector!.Palette);
        var events = new List<string>();
        list.OnRightArrowPress(_ => events.Add("press"));
        list.OnRightArrowRelease(_ => events.Add("release"));
        list.OnLeftArrowPress(_ => events.Add("left"));
        list.OnLeftArrowRelease(_ => events.Add("left release"));
        list.Blit(new IndexedSurface(80, 80));
        list.Handle(InterfaceAction.MouseButton(true, 1, 43, 1));
        list.Unpress();
        list.Handle(InterfaceAction.MouseButton(true, 1, 31, 1));
        list.Handle(InterfaceAction.MouseButton(false, 1, 31, 1));
        Assert.Equal(["press", "release", "left", "left release"], events);
        list.RemoveLastRow();
        Assert.Throws<ArgumentOutOfRangeException>(() => list.LeftArrow(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => list.RightArrow(1));
    }

    [Fact]
    public void SetBigAndSetSmallRebuildTheSelectorAtTheFontsHeight()
    {
        var list = NewList(20, 60);
        list.SetBig();
        Assert.Equal(WidgetsTests.Big.Height + WidgetsTests.Big.Spacing, list.Selector!.Height);
        list.SetSmall();
        Assert.Equal(WidgetsTests.Small.Height + WidgetsTests.Small.Spacing, list.Selector!.Height);
    }

    [Fact]
    public void ASelectableListReleasesAndClicksOnlyOnARow()
    {
        var line = WidgetsTests.Small.Height + WidgetsTests.Small.Spacing;
        var list = NewList(6, line * 3, 0);
        list.SetColumns(6);
        list.Selectable = true;
        list.SetBackground(new Surface(40, 40));
        list.AddRow("A");
        var events = new List<string>();
        list.OnMouseRelease(_ => events.Add("release"));
        list.OnMouseClick(_ => events.Add("click"));
        list.Handle(InterfaceAction.MouseMotion(1, line * 2 + 1));
        list.Handle(InterfaceAction.MouseButton(true, 1, 1, line * 2 + 1));
        list.Handle(InterfaceAction.MouseButton(false, 1, 1, line * 2 + 1));
        Assert.Empty(events);
        list.Handle(InterfaceAction.MouseMotion(1, 1));
        list.Handle(InterfaceAction.MouseButton(true, 1, 1, 1));
        list.Handle(InterfaceAction.MouseButton(false, 1, 1, 1));
        Assert.Equal(["release", "click"], events);
    }

    [Fact]
    public void AddingWithAnElementGivesTheListTheScreensClockAndTest()
    {
        var list = NewList(4, 1);
        new TestState(new ScreenContext(WidgetsTests.SharedContext.Value.Content) { Clock = static () => 7 }).Add(list, "x", "y");
        Assert.Equal(7, list.Up.Clock());
        Assert.NotNull(list.HasOnlyOneScrollableTextList);
    }

    [Fact]
    public void ALeftPressOnAScrollBarWithoutAListIsRefused()
    {
        var bar = new ScrollBar(13, 20);
        Assert.Throws<InvalidOperationException>(() => bar.Handle(InterfaceAction.MouseButton(true, 1, 2, 2)));
    }

    private static TextList NewWrappedList(int height, int y)
    {
        var probe = NewList(100, 10);
        probe.SetColumns(100);
        probe.AddRow("A");
        var width = probe.Cell(0, 0).GetTextWidth();
        var list = NewList(8, height);
        list.SetY(y);
        list.SetColumns(width);
        list.WordWrap = true;
        list.SetArrowColumn(30, ArrowOrientation.Vertical);
        list.AddRow("A A");
        for (var i = 0; i < 5; ++i) list.AddRow("A");
        return list;
    }

    private static TextList NewList(int width, int height, int x = 0, UiOptions? ui = null)
    {
        var language = RuntimeLanguage.Load(string.Empty, (int)TextWrapping.Words, "en-US",
            path => [path == "Language/en-US.yml" ? Encoding.UTF8.GetBytes("en-US:\n  A: a\n") : null],
            static _ => false, new Dictionary<string, IReadOnlyDictionary<string, string>>());
        var list = new TextList(width, height, x);
        list.InitText(WidgetsTests.Big, WidgetsTests.Small, language, ui ?? new UiOptions());
        return list;
    }

    private sealed class TestState(ScreenContext context) : ScreenState(context);
}
