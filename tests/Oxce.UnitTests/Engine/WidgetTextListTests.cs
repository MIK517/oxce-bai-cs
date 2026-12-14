using System.Text;
using Oxce.Core.Graphics;
using Oxce.Core.Text;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>Widgets 3a (Phase 8 branch 1 S11a): TextList.cpp's columns, rows, layout and drawing.</summary>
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

    private static TextList NewList(int width, int height)
    {
        var language = RuntimeLanguage.Load(string.Empty, (int)TextWrapping.Words, "en-US",
            path => [path == "Language/en-US.yml" ? Encoding.UTF8.GetBytes("en-US:\n  A: a\n") : null],
            static _ => false, new Dictionary<string, IReadOnlyDictionary<string, string>>());
        var list = new TextList(width, height);
        list.InitText(WidgetsTests.Big, WidgetsTests.Small, language);
        return list;
    }
}
