using System.Text;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Core.Graphics;
using Oxce.Rendering;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>Widgets 4b (Phase 8 branch 1 S12b): ComboBox.cpp, Slider.cpp and their hooks in TextButton, TextList and ScrollBar.</summary>
public sealed class WidgetComboBoxTests
{
    private static readonly int RowHeight = WidgetsTests.Small.Height + WidgetsTests.Small.Spacing;

    [Fact]
    public void TheComboBoxLaysOutItsPartsBelowOrAboveTheButtonClosed()
    {
        var (state, combo) = NewCombo(60, 10, x: 5, y: 20);
        Assert.Equal((5, 20, 60, 10), (combo.Button.X, combo.Button.Y, combo.Button.Width, combo.Button.Height));
        Assert.Equal((51, 24, 11, 8), (combo.Arrow.X, combo.Arrow.Y, combo.Arrow.Width, combo.Arrow.Height));
        Assert.Equal((5, 30, 60, 86), (combo.Window.X, combo.Window.Y, combo.Window.Width, combo.Window.Height));
        Assert.Equal((7, 33, 43, 78), (combo.List.X, combo.List.Y, combo.List.Width, combo.List.Height));
        Assert.True(combo.List.Selectable);
        Assert.Same(combo, combo.List.ComboBox);
        Assert.False(combo.Window.Visible);
        Assert.False(combo.List.Visible);
        Assert.Null(state.Modal);
        Assert.Equal(-6, combo.Button.Label.X);

        combo.SetX(10);
        combo.SetY(100);
        Assert.Equal((10, 100), (combo.Button.X, combo.Button.Y));
        Assert.Equal((56, 104), (combo.Arrow.X, combo.Arrow.Y));
        Assert.Equal((10, 110), (combo.Window.X, combo.Window.Y));
        Assert.Equal((12, 113), (combo.List.X, combo.List.Y));

        var above = new ComboBox(state, 60, 10, 5, 120, popupAboveButton: true);
        Assert.Equal(34, above.Window.Y);
        Assert.Equal(37, above.List.Y);
        above.SetY(130);
        Assert.Equal(44, above.Window.Y);
    }

    [Theory]
    [InlineData(10, 13, 11)]
    [InlineData(255, 3, 1)]
    public void TheArrowIsTwoNestedTriangles(byte color, byte outer, byte inner)
    {
        var (_, combo) = NewCombo(60, 10);
        combo.SetColor(color);
        Assert.Equal(color, combo.Color);
        Assert.Equal($"0 0 0 0 0 0 0 0 0 0 0", Row(combo.Arrow, 1));
        Assert.Equal($"0 {outer} {inner} {inner} {inner} {inner} {inner} {inner} {inner} {outer} 0", Row(combo.Arrow, 2));
        Assert.Equal($"0 0 0 0 {outer} {inner} {outer} 0 0 0 0", Row(combo.Arrow, 5));
        Assert.Equal($"0 0 0 0 0 {outer} 0 0 0 0 0", Row(combo.Arrow, 6));
        Assert.Equal(color, combo.Button.Color);
        Assert.Equal(color, combo.List.Color);
    }

    [Fact]
    public void TheOptionsSizeTheDropdownAndTheSelectionShowsOnTheButton()
    {
        var (_, combo) = NewCombo(60, 10, y: 20);
        combo.SetOptions(["A", "B", "C"], translate: true);
        Assert.Equal(3 * RowHeight + 6, combo.Window.Height);
        Assert.Equal(3 * RowHeight, combo.List.Height);
        Assert.Equal(33, combo.List.Y);
        Assert.Equal("a", combo.List.GetCellText(0, 0));
        Assert.Equal("a", combo.Button.Content);
        combo.SetSelected(2);
        Assert.Equal("C", combo.Button.Content);
        combo.SetSelected(3);
        Assert.Equal(3, combo.Selected);
        Assert.Equal("C", combo.Button.Content);
        combo.SetSelected(-1);
        Assert.Equal("C", combo.Button.Content);
        combo.SetText("X");
        Assert.Equal("X", combo.Button.Content);
        combo.SetOptions(["A", "B"], translate: false);
        Assert.Equal("A", combo.List.GetCellText(0, 0));
        Assert.Equal("X", combo.Button.Content);
    }

    [Fact]
    public void TheDropdownStopsAtTheBottomOfTheCentredScreen()
    {
        var (_, combo) = NewCombo(60, 10, y: 180);
        combo.SetDropdown(20);
        // The window starts at 190: (200 - 190 - 6) / RowHeight rows fit.
        var items = (200 - 190 - 6) / RowHeight;
        Assert.Equal(items * RowHeight + 6, combo.Window.Height);
        var (_, tall) = NewCombo(60, 10, y: 180, baseHeight: 400);
        tall.SetDropdown(20);
        Assert.Equal(10 * RowHeight + 6, tall.Window.Height);

        var above = new ComboBox(new TestState(new ScreenContext(WidgetsTests.SharedContext.Value.Content)), 60, 10, 0, 150, popupAboveButton: true);
        above.InitText(WidgetsTests.Big, WidgetsTests.Small, Language());
        above.SetDropdown(2);
        Assert.Equal(150 - (2 * RowHeight + 6), above.Window.Y);
    }

    [Fact]
    public void TheButtonsLeftPressOpensTheModalListAndAClickOnARowSelectsAndCloses()
    {
        var sounds = 0;
        var state = new TestState(new ScreenContext(WidgetsTests.SharedContext.Value.Content) { ButtonPressSound = () => sounds++ });
        var combo = new ComboBox(state, 60, 10, 0, 0);
        state.Add(combo);
        combo.InitText(WidgetsTests.Big, WidgetsTests.Small, Language());
        combo.SetBackground(null);
        combo.SetOptions(["A", "B", "C"], translate: false);
        var changes = new List<int>();
        combo.OnChange(_ => changes.Add(combo.Selected));

        // The combo box's button handles the left button only.
        state.Handle(InterfaceAction.MouseButton(true, 3, 2, 2));
        Assert.Null(state.Modal);
        Assert.Equal(0, sounds);
        state.Handle(InterfaceAction.MouseButton(false, 3, 2, 2));

        state.Handle(InterfaceAction.MouseButton(true, 1, 2, 2));
        Assert.Same(combo, state.Modal);
        Assert.True(combo.List.Visible);
        Assert.Equal(1, sounds);
        state.Handle(InterfaceAction.MouseButton(false, 1, 2, 2));
        Assert.Empty(changes);

        // Hover the third row and click it: it is selected, the list closes and the change handler runs once.
        var rowY = combo.List.Y + 2 * RowHeight;
        state.Handle(InterfaceAction.MouseMotion(5, rowY));
        Assert.Equal(2, combo.HoveredListIndex);
        state.Handle(InterfaceAction.MouseButton(true, 1, 5, rowY));
        state.Handle(InterfaceAction.MouseButton(false, 1, 5, rowY));
        Assert.Equal([2], changes);
        Assert.Equal("C", combo.Button.Content);
        Assert.Null(state.Modal);
        Assert.False(combo.List.Visible);
        Assert.Equal(2, combo.HoveredListIndex);

        // A right click on a row selects nothing; a press outside closes without a change.
        combo.Toggle(false, false);
        state.Handle(InterfaceAction.MouseMotion(5, combo.List.Y));
        state.Handle(InterfaceAction.MouseButton(true, 3, 5, combo.List.Y));
        state.Handle(InterfaceAction.MouseButton(false, 3, 5, combo.List.Y));
        Assert.Equal(2, combo.Selected);
        Assert.True(combo.List.Visible);
        state.Handle(InterfaceAction.MouseButton(true, 1, 100, 100));
        Assert.False(combo.List.Visible);
        Assert.Null(state.Modal);
        Assert.Equal([2], changes);

        // Pressing the button again closes an open list without a change.
        combo.Toggle(false, false);
        state.Handle(InterfaceAction.MouseButton(true, 1, 2, 2));
        Assert.False(combo.List.Visible);
        Assert.Equal([2], changes);
    }

    [Fact]
    public void AnOpenedListScrollsTheSelectionToItsMiddle()
    {
        var (_, combo) = NewCombo(60, 10);
        combo.SetOptions([.. Enumerable.Range(0, 20).Select(static i => "A")], translate: false);
        var visible = combo.List.VisibleRows;
        Assert.Equal(10, visible);
        combo.SetSelected(12);
        combo.Toggle(false, false);
        Assert.Equal(7, combo.List.Scroll);
        combo.Toggle(false, false);
        combo.SetSelected(4);
        combo.Toggle(false, false);
        Assert.Equal(0, combo.List.Scroll);
        combo.Toggle(false, false);
        combo.SetSelected(16);
        combo.Toggle(false, false);
        Assert.Equal(10, combo.List.Scroll);
        combo.Toggle(false, false);
        combo.SetSelected(-1);
        combo.Toggle(false, false);
        Assert.Equal(0, combo.List.Scroll);
        combo.Toggle(false, false);
        // Unsigned in the reference: another negative selection wraps to the last page.
        combo.SetSelected(-3);
        combo.Toggle(false, false);
        Assert.Equal(10, combo.List.Scroll);
    }

    [Theory]
    [InlineData(5, 224)]
    [InlineData(230, 234)]
    public void AComboBoxListsSelectorAndTrackShiftTheBackgroundAColourUp(byte color, byte expected)
    {
        var (_, combo) = NewCombo(60, 10);
        var background = new Frame(100, 100);
        background.SetColor(color);
        background.SetSecondaryColor(color);
        background.Draw();
        var list = NewList(20, 4 * RowHeight);
        list.SetComboBox(combo);
        list.Selectable = true;
        list.SetBackground(background);
        for (var i = 0; i < 8; ++i) list.AddRow("A");
        list.Handle(InterfaceAction.MouseMotion(1, 0));
        Assert.Equal(expected, list.Selector!.Buffer!.GetPixel(0, 0));
        list.ScrollBar.Draw();
        Assert.True(list.ScrollBar.Visible);
        var track = list.ScrollBar.Track;
        Assert.Equal(Math.Max(background.Buffer!.GetPixel(track.X, track.Y) + 1, 224), track.Buffer!.GetPixel(0, 0));

        // Without the combo box the selector is darkened by a block instead.
        list.SetComboBox(null);
        list.Handle(InterfaceAction.MouseMotion(1, RowHeight));
        Assert.NotEqual(expected, list.Selector!.Buffer!.GetPixel(0, 0));
    }

    [Fact]
    public void ThePaletteContrastAndArrowColourReachTheParts()
    {
        var (_, combo) = NewCombo(60, 10);
        combo.SetArrowColor(7);
        Assert.Equal(7, combo.List.Up.Color);
        var element = WidgetsTests.SharedContext.Value.Content.GetInterface("mainMenu").GetElement("battlescapeTheme");
        combo.ApplyBattlescapeTheme(element, static () => throw new InvalidOperationException());
        Assert.Equal(unchecked((byte)(element.Border ?? int.MaxValue)), combo.List.Up.Color);
        var palette = new IndexedPalette(new Rgba32[256]);
        combo.SetPalette(palette);
        Assert.Same(palette, combo.Button.Palette);
        Assert.Same(palette, combo.Arrow.Palette);
        Assert.Same(palette, combo.Window.Palette);
        Assert.Same(palette, combo.List.Palette);
    }

    [Fact]
    public void TheComboBoxBlitsItsPartsOnlyWhileVisibleAndThinksThem()
    {
        var (_, combo) = NewCombo(60, 10);
        combo.SetColor(10);
        combo.SetOptions(["A"], translate: false);
        var target = new IndexedSurface(100, 100);
        combo.Blit(target);
        Assert.Equal(13, target.GetPixel(combo.Arrow.X + 1, combo.Arrow.Y + 2));
        Assert.NotEqual(0, target.GetPixel(0, 0));
        var hidden = new IndexedSurface(100, 100);
        combo.SetVisible(false);
        combo.Blit(hidden);
        Assert.Equal(0, hidden.GetPixel(0, 0));
        combo.Handle(InterfaceAction.MouseButton(true, 1, 2, 2));
        Assert.False(combo.List.Visible);
        combo.Think();
    }

    [Fact]
    public void TheListsMouseHandlersAreTheLists()
    {
        var (_, combo) = NewCombo(60, 10);
        combo.SetOptions(["A"], translate: false);
        var events = new List<string>();
        combo.OnListMouseIn(_ => events.Add("in"));
        combo.OnListMouseOver(_ => events.Add("over"));
        combo.OnListMouseOut(_ => events.Add("out"));
        combo.Toggle(false, false);
        combo.Handle(InterfaceAction.MouseMotion(combo.List.X + 1, combo.List.Y));
        combo.Handle(InterfaceAction.MouseMotion(0, 0));
        Assert.Equal(["in", "over", "out"], events);
    }

    [Fact]
    public void AnAddedComboBoxAndSliderTakeTheScreensSoundAndClock()
    {
        var sounds = 0;
        var state = new TestState(new ScreenContext(WidgetsTests.SharedContext.Value.Content) { Clock = static () => 42, ButtonPressSound = () => sounds++ });
        var combo = new ComboBox(state, 60, 10);
        var slider = new Slider(100, 10);
        state.Add(combo, "x", "y");
        state.Add(slider);
        Assert.Equal(42, combo.List.Up.Clock());
        Assert.Equal(42, combo.List.Down.Clock());
        var other = new TextList(20, 2 * RowHeight);
        other.InitText(WidgetsTests.Big, WidgetsTests.Small, Language());
        other.SetColumns(20);
        for (var i = 0; i < 4; ++i) other.AddRow("A");
        state.Add(other);
        Assert.True(combo.List.HasOnlyOneScrollableTextList!());
        state.Add(new TextList(20, 2 * RowHeight));
        Assert.True(combo.List.HasOnlyOneScrollableTextList!());
        var second = new TextList(20, 2 * RowHeight);
        second.InitText(WidgetsTests.Big, WidgetsTests.Small, Language());
        second.SetColumns(20);
        for (var i = 0; i < 4; ++i) second.AddRow("A");
        state.Add(second);
        Assert.False(combo.List.HasOnlyOneScrollableTextList!());
        combo.Button.PressSound!();
        slider.Button.PressSound!();
        Assert.Equal(2, sounds);
    }

    [Fact]
    public void ARefusedComboBoxNamesTheReferencesNullDereference()
    {
        var combo = new ComboBox(new TestState(new ScreenContext(WidgetsTests.SharedContext.Value.Content)), 60, 10);
        Assert.Throws<InvalidOperationException>(() => combo.SetDropdown(2));
        // A button with fonts but a combo box without the language: the translation is refused.
        combo.Button.InitText(WidgetsTests.Big, WidgetsTests.Small, Language());
        Assert.Throws<InvalidOperationException>(() => combo.SetOptions(["A"], translate: true));
        // A dropdown whose window starts past the screen's bottom.
        var (_, low) = NewCombo(60, 10, y: 190);
        Assert.Throws<NotSupportedException>(() => low.SetDropdown(1));
        // A font whose spacing cancels its height: no row height, where the reference loops forever.
        var flat = RuntimeFonts.Load("Fonts.dat", path => path switch
        {
            "Language/Fonts.dat" => "fonts: [{id: F, width: 2, height: 2, spacing: -2, images: [{file: A.bmp, chars: A}]}]\n"u8.ToArray(),
            "Language/A.bmp" => Mods.RuntimePresentationResourcesTests.Bmp(2, 2, [1, 1, 1, 1]),
            _ => null,
        })["F"];
        var (_, rowless) = NewCombo(60, 10);
        rowless.Button.InitText(flat, flat, Language());
        Assert.Equal(0, flat.Height + flat.Spacing);
        Assert.Contains("no row height", Assert.Throws<NotSupportedException>(() => rowless.SetDropdown(2)).Message);
        Assert.Throws<ArgumentNullException>(() => new ComboBox(null!, 60, 10));
    }

    [Fact]
    public void AButtonUnhookedFromItsComboBoxIsAPlainButtonAgain()
    {
        var (_, combo) = NewCombo(60, 10);
        var button = new TextButton(20, 10);
        var sounds = 0;
        button.PressSound = () => sounds++;
        button.OnMousePress(static _ => { }, 3);
        button.SetComboBox(combo);
        button.Handle(InterfaceAction.MouseButton(true, 3, 1, 1));
        Assert.Equal(0, sounds);
        button.Handle(InterfaceAction.MouseButton(false, 3, 1, 1));
        button.SetComboBox(null);
        Assert.Equal(0, button.Label.X);
        button.Handle(InterfaceAction.MouseButton(true, 3, 1, 1));
        Assert.Equal(1, sounds);
    }

    [Fact]
    public void TheSliderPlacesItsPartsAndClampsItsValueToTheRange()
    {
        var slider = new Slider(100, 10, 0, 0);
        Assert.Equal((8, 2, 84, 5), (slider.Track.X, slider.Track.Y, slider.Track.Width, slider.Track.Height));
        Assert.Equal((8, 10, 10), (slider.Button.X, slider.Button.Width, slider.Button.Height));
        Assert.Equal(0, slider.Value);
        slider.SetValue(50);
        Assert.Equal(45, slider.Button.X);
        slider.SetValue(150);
        Assert.Equal(100, slider.Value);
        Assert.Equal(82, slider.Button.X);
        slider.SetRange(0, 10);
        Assert.Equal(10, slider.Value);
        slider.SetRange(10, 0);
        slider.SetValue(3);
        Assert.Equal(3, slider.Value);
        Assert.Equal(0.7, slider.Position, 9);
        slider.SetValue(-4);
        Assert.Equal(0, slider.Value);
        slider.SetRange(5, 5);
        Assert.Equal(0, slider.Value);
        Assert.Equal(8, slider.Button.X);

        // setX passes the double position to setValue(int): the value becomes the truncated position.
        slider.SetRange(0, 10);
        slider.SetValue(10);
        slider.SetX(20);
        Assert.Equal(28, slider.Track.X);
        Assert.Equal(1, slider.Value);
        slider.SetY(30);
        Assert.Equal((30, 32), (slider.Button.Y, slider.Track.Y));
        slider.SetColor(9);
        Assert.Equal(9, slider.Color);
    }

    [Fact]
    public void TheSliderDragsItsThumbFromTheGrabPointAndCallsTheChangeHandler()
    {
        var slider = new Slider(100, 10, 0, 0);
        slider.SetRange(0, 10);
        var changes = new List<int>();
        slider.OnChange(_ => changes.Add(slider.Value));

        // Off the thumb, the thumb's middle goes under the cursor: 20 - 5 = 15, 7 / 74 of the track.
        slider.Handle(InterfaceAction.MouseButton(true, 1, 20, 5));
        Assert.Equal([1], changes);
        Assert.Equal(15, slider.Button.X);
        slider.Handle(InterfaceAction.MouseMotion(200, 5, 1));
        Assert.Equal([1, 10], changes);
        slider.Handle(InterfaceAction.MouseButton(false, 1, 200, 5));
        slider.Handle(InterfaceAction.MouseMotion(20, 5));
        Assert.Equal([1, 10], changes);

        // On the thumb, the grab offset is kept: pressed 2 pixels into it at 82, moved to 50 puts it at 48.
        slider.Handle(InterfaceAction.MouseButton(true, 1, 84, 5));
        Assert.Equal(10, changes[^1]);
        slider.Handle(InterfaceAction.MouseMotion(50, 5, 1));
        Assert.Equal(5, slider.Value);
        slider.Handle(InterfaceAction.MouseButton(false, 1, 50, 5));

        // A right press does not grab.
        slider.Handle(InterfaceAction.MouseButton(true, 3, 10, 5));
        slider.Handle(InterfaceAction.MouseMotion(80, 5, 4));
        Assert.Equal(5, slider.Value);
    }

    [Fact]
    public void TheSliderBlitsItsPartsWhileVisible()
    {
        var slider = new Slider(100, 10, 0, 0);
        slider.InitText(WidgetsTests.Big, WidgetsTests.Small, Language());
        slider.SetColor(9);
        var target = new IndexedSurface(120, 20);
        slider.Blit(target);
        Assert.NotEqual(0, target.GetPixel(slider.Button.X, 0));
        Assert.NotEqual(0, target.GetPixel(slider.Track.X + 20, slider.Track.Y));
        slider.SetVisible(false);
        var hidden = new IndexedSurface(120, 20);
        slider.Blit(hidden);
        Assert.Equal(0, hidden.GetPixel(slider.Button.X, 0));
    }

    [Fact]
    public void TheSliderDrawsItsMinusAndPlusBesideTheTrackAndMovesThem()
    {
        var slider = new Slider(100, 10, 10, 0);
        slider.InitText(WidgetsTests.Big, WidgetsTests.Small, Language());
        slider.SetColor(9);
        // Both signs are the fixture font's ? glyph, a 1x2 column of colour 3, centred in 8x8 at (x - 1, y) and (x + width - 8, y).
        Assert.Equal([(13, 3), (13, 4), (106, 3), (106, 4)], Signs(slider, 12));
        slider.SetX(20);
        slider.SetY(5);
        Assert.Equal([(23, 8), (23, 9), (116, 8), (116, 9)], Signs(slider, 12));
        slider.SetHighContrast(true);
        Assert.Equal([(23, 8), (23, 9), (116, 8), (116, 9)], Signs(slider, 18));
        slider.SetVisible(false);
        Assert.Empty(Signs(slider, 18));

        // The pixels of a colour outside the track and the thumb.
        static List<(int X, int Y)> Signs(Slider slider, byte color)
        {
            var target = new IndexedSurface(140, 20);
            slider.Blit(target);
            var found = new List<(int, int)>();
            for (var x = 0; x < target.Width; x++)
            {
                if (x >= slider.Track.X && x < slider.Track.X + slider.Track.Width) continue;
                for (var y = 0; y < target.Height; y++)
                    if (target.GetPixel(x, y) == color) found.Add((x, y));
            }
            return found;
        }
    }

    [Fact]
    public void ADragOnATrackExactlyAsWideAsTheThumbIsRefusedAndANarrowerOneGoesToTheMaximum()
    {
        var slider = new Slider(26, 10);
        Assert.Throws<NotSupportedException>(() => slider.Handle(InterfaceAction.MouseButton(true, 1, 8, 5)));
        var narrow = new Slider(20, 10);
        narrow.SetRange(0, 10);
        narrow.Handle(InterfaceAction.MouseButton(true, 1, 0, 5));
        Assert.Equal(10, narrow.Value);
    }

    [Fact]
    public void AReversedRangeRoundsANegativeHalfAwayFromZero()
    {
        // Track 8..82; a press off the thumb puts its middle under the cursor: 31 - 5 = 26, pos 18 / 74, -2.43 -> -2.
        var slider = new Slider(100, 10);
        slider.SetRange(10, 0);
        slider.Handle(InterfaceAction.MouseButton(true, 1, 31, 5));
        Assert.Equal(8, slider.Value);
        // Track 8..30 (width 48): 24 - 5 = 19 is pos 11 / 22 = 0.5, (0 - 1) * 0.5 = -0.5 rounds away to -1, value 0 (banker's: 1).
        var half = new Slider(48, 10);
        half.SetRange(1, 0);
        half.Handle(InterfaceAction.MouseButton(true, 1, 24, 5));
        Assert.Equal(0, half.Value);
    }

    [Fact]
    public void TheSliderPassesContrastAndPaletteToItsPartsAndARightReleaseKeepsTheGrab()
    {
        var slider = new Slider(100, 10);
        slider.SetColor(9);
        var plain = new IndexedSurface(120, 20);
        slider.Blit(plain);
        slider.SetHighContrast(true);
        slider.Track.Draw();
        slider.Button.Draw();
        var contrast = new IndexedSurface(120, 20);
        slider.Blit(contrast);
        Assert.NotEqual(plain.GetPixel(slider.Track.X + 20, slider.Track.Y), contrast.GetPixel(slider.Track.X + 20, slider.Track.Y));
        Assert.NotEqual(plain.GetPixel(slider.Button.X, 0), contrast.GetPixel(slider.Button.X, 0));
        var palette = new IndexedPalette(new Rgba32[256]);
        slider.SetPalette(palette);
        Assert.Same(palette, slider.Palette);
        Assert.Same(palette, slider.Track.Palette);
        Assert.Same(palette, slider.Button.Palette);

        slider.SetRange(0, 10);
        slider.Handle(InterfaceAction.MouseButton(true, 1, 8, 5));
        slider.Handle(InterfaceAction.MouseButton(true, 3, 8, 5));
        slider.Handle(InterfaceAction.MouseButton(false, 3, 8, 5));
        slider.Handle(InterfaceAction.MouseMotion(200, 5, 1));
        Assert.Equal(10, slider.Value);
    }

    [Fact]
    public void WithTheListOpenAndNoRowUnderTheCursorTheHoveredIndexIsTheSelection()
    {
        var (_, combo) = NewCombo(60, 10);
        combo.SetOptions(["A", "B"], translate: false);
        combo.SetDropdown(5);
        combo.SetSelected(1);
        combo.Toggle(false, false);
        combo.Handle(InterfaceAction.MouseMotion(5, combo.List.Y));
        Assert.Equal(0, combo.HoveredListIndex);
        combo.Handle(InterfaceAction.MouseMotion(5, combo.List.Y + 4 * RowHeight));
        Assert.Equal(1, combo.HoveredListIndex);
    }

    [Fact]
    public void APressInsideAnAbovePopupKeepsItOpen()
    {
        var state = new TestState(new ScreenContext(WidgetsTests.SharedContext.Value.Content));
        var combo = new ComboBox(state, 60, 10, 0, 150, popupAboveButton: true);
        combo.InitText(WidgetsTests.Big, WidgetsTests.Small, Language());
        combo.SetOptions(["A", "B"], translate: false);
        combo.Toggle(false, false);
        combo.Handle(InterfaceAction.MouseButton(true, 3, 1, combo.Window.Y + 1));
        Assert.True(combo.List.Visible);
        combo.Handle(InterfaceAction.MouseButton(true, 3, 1, combo.Window.Y - 1));
        Assert.False(combo.List.Visible);
    }

    [Fact]
    public void HighContrastTakesPrecedenceOverTheComboBoxShiftAndReachesTheParts()
    {
        var (_, combo) = NewCombo(60, 10);
        combo.SetColor(10);
        combo.SetBackground(null);
        Assert.Null(combo.Window.Background);
        Assert.Equal(10, combo.Window.Color);
        var plainButton = Pixels(combo.Button);
        var plainWindow = Pixels(combo.Window);
        combo.SetHighContrast(true);
        Assert.NotEqual(plainButton, Pixels(combo.Button));
        Assert.NotEqual(plainWindow, Pixels(combo.Window));

        var background = new Frame(100, 100);
        background.SetColor(5);
        background.SetSecondaryColor(5);
        background.Draw();
        combo.List.SetBackground(background);
        combo.SetOptions(["A", "B"], translate: false);
        combo.Toggle(false, false);
        combo.List.Handle(InterfaceAction.MouseMotion(combo.List.X + 1, combo.List.Y));
        Assert.True(combo.List.Selector!.Visible);
        var pixel = combo.List.Selector!.Buffer!.GetPixel(0, 0);
        Assert.NotEqual(224, pixel);
        Assert.True(pixel < 16);
    }

    [Fact]
    public void ThinkingTheComboBoxThinksTheListsButtons()
    {
        var clock = 0L;
        var state = new TestState(new ScreenContext(WidgetsTests.SharedContext.Value.Content) { Clock = () => clock });
        var combo = new ComboBox(state, 60, 10);
        state.Add(combo);
        combo.InitText(WidgetsTests.Big, WidgetsTests.Small, Language());
        combo.SetOptions([.. Enumerable.Range(0, 20).Select(static _ => "A")], translate: false);
        combo.Toggle(false, false);
        var down = combo.List.Down;
        combo.Handle(InterfaceAction.MouseButton(true, 1, down.X + 1, down.Y + 1));
        var scroll = combo.List.Scroll;
        clock += 10_000;
        combo.Think();
        Assert.True(combo.List.Scroll > scroll);
    }

    private static string Pixels(Surface surface)
    {
        surface.Draw();
        return string.Join(',', Enumerable.Range(0, surface.Height).Select(y => Row(surface, y)));
    }

    private static (TestState State, ComboBox Combo) NewCombo(int width, int height, int x = 0, int y = 0, int baseHeight = 200)
    {
        var state = new TestState(new ScreenContext(WidgetsTests.SharedContext.Value.Content) { BaseHeight = baseHeight });
        var combo = new ComboBox(state, width, height, x, y);
        combo.InitText(WidgetsTests.Big, WidgetsTests.Small, Language());
        return (state, combo);
    }

    private static TextList NewList(int width, int height)
    {
        var list = new TextList(width, height);
        list.InitText(WidgetsTests.Big, WidgetsTests.Small, Language());
        list.SetColumns(width);
        return list;
    }

    private static RuntimeLanguage Language() =>
        RuntimeLanguage.Load(string.Empty, (int)TextWrapping.Words, "en-US",
            path => [path == "Language/en-US.yml" ? Encoding.UTF8.GetBytes("en-US:\n  A: a\n") : null],
            static _ => false, new Dictionary<string, IReadOnlyDictionary<string, string>>());

    private static string Row(Surface surface, int y) =>
        string.Join(' ', Enumerable.Range(0, surface.Width).Select(x => surface.Buffer!.GetPixel(x, y)));

    private sealed class TestState(ScreenContext context) : ScreenState(context);
}
