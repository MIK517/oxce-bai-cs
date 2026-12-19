using System.Text;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>
/// Widgets 2 (Phase 8 branch 1 S10): TextButton.cpp, ToggleTextButton.cpp, ImageButton.cpp, ArrowButton.cpp,
/// BattlescapeButton.cpp and State::add's battlescape button.
/// </summary>
public sealed class WidgetButtonsTests
{
    [Fact]
    public void TextButtonDrawsTheBevelAndInvertsItWhilePressed()
    {
        var button = new TextButton(6, 6);
        button.SetColor(10);
        button.OnMouseClick(static _ => { });
        Assert.Equal([11, 12, 13, 13, 14, 15], Diagonal(button));
        Assert.Equal("11 11 11 11 11 15", Row(button, 0));
        Assert.Equal("11 12 12 12 14 15", Row(button, 1));

        button.Handle(InterfaceAction.MouseButton(true, 1, 2, 2));
        Assert.Equal([15, 14, 13, 13, 12, 11], Diagonal(button, draw: false));
        button.Handle(InterfaceAction.MouseButton(false, 1, 2, 2));
        Assert.Equal([11, 12, 13, 13, 14, 15], Diagonal(button, draw: false));
    }

    [Fact]
    public void TextButtonHighContrastAndGeoscapeButtonsChangeTheBevelAndThePress()
    {
        var contrast = new TextButton(6, 6);
        contrast.SetColor(10);
        contrast.SetHighContrast(true);
        Assert.Equal([12, 14, 16, 16, 18, 20], Diagonal(contrast));

        var geoscape = new TextButton(6, 6);
        geoscape.SetColor(10);
        geoscape.SetGeoscapeButton(true);
        Assert.Equal([10, 10, 13, 13, 14, 15], Diagonal(geoscape));
        var group = new WidgetGroup<TextButton> { Selected = geoscape };
        geoscape.SetGroup(group);
        // Inverted around the colour plus 2, not 3.
        Assert.Equal([14, 14, 11, 11, 10, 9], Diagonal(geoscape));
    }

    [Fact]
    public void TextButtonInAGroupIsPressedWhileSelectedAndPlaysNoSound()
    {
        var group = new WidgetGroup<TextButton>();
        var first = new TextButton(6, 6);
        var second = new TextButton(6, 6, 6);
        var sounds = 0;
        foreach (var button in new[] { first, second })
        {
            button.SetColor(10);
            button.SetGroup(group);
            button.PressSound = () => sounds++;
            button.OnMouseClick(static _ => { });
        }
        group.Selected = first;
        Assert.Equal(15, Diagonal(first)[0]);
        Assert.Equal(11, Diagonal(second)[0]);

        // A left press selects the button and redraws the old selection released and itself pressed.
        second.Handle(InterfaceAction.MouseButton(true, 1, 8, 2));
        Assert.Same(second, group.Selected);
        Assert.Equal(15, Diagonal(second, draw: false)[0]);
        Assert.Equal(11, Diagonal(first, draw: false)[0]);
        second.Handle(InterfaceAction.MouseButton(false, 1, 8, 2));
        Assert.Equal(15, Diagonal(second, draw: false)[0]);
        // Another button than the left does not select.
        first.Handle(InterfaceAction.MouseButton(true, 3, 2, 2));
        Assert.Same(second, group.Selected);
        Assert.Equal(0, sounds);
    }

    [Fact]
    public void TextButtonPlaysThePressSoundForAHandledButtonOtherThanTheWheel()
    {
        var state = new TestState(ScreenStateTests.Context());
        var sounds = 0;
        state.Context.ButtonPressSound = () => sounds++;
        var button = new TextButton(6, 6);
        state.Add(button);
        button.OnMousePress(static _ => { }, 1);
        button.OnMousePress(static _ => { }, Text.WheelUp);
        button.Handle(InterfaceAction.MouseButton(true, 3, 2, 2));
        Assert.Equal(0, sounds);
        button.Handle(InterfaceAction.MouseButton(true, Text.WheelUp, 2, 2));
        Assert.Equal(0, sounds);
        button.OnMousePress(static _ => { }, Text.WheelDown);
        button.Handle(InterfaceAction.MouseButton(true, Text.WheelDown, 2, 2));
        Assert.Equal(0, sounds);
        button.Handle(InterfaceAction.MouseButton(true, 1, 2, 2));
        Assert.Equal(1, sounds);
    }

    [Fact]
    public void TextButtonTakesAnElementsSecondaryColourAsItsTextColour()
    {
        var state = new TestState(ScreenStateTests.Context());
        var parent = new Surface(320, 200);
        var button = new TextButton(1, 1);
        state.Add(button, "button", "child", parent);
        Assert.Equal((4, 6), (button.Color, button.Label.Color));
        button.SetTextColor(9);
        Assert.Equal((4, 9), (button.Color, button.Label.Color));
    }

    [Fact]
    public void TextButtonDrawsItsLabelInvertedWithThePress()
    {
        var language = RuntimeLanguage.Load(string.Empty, 0, "en-US",
            path => [path == "Language/en-US.yml" ? Encoding.UTF8.GetBytes("en-US:\n  A: a\n") : null],
            static _ => false, new Dictionary<string, IReadOnlyDictionary<string, string>>());
        var button = new TextButton(10, 8);
        button.InitText(WidgetsTests.Big, WidgetsTests.Small, language);
        button.SetColor(10);
        button.SetTextColor(20);
        button.SetText("A");
        Assert.Equal("A", button.Content);
        // The small A (2x2 of glyph colour 1) centred over the bevel, shifted to the text colour.
        Assert.Equal("11 12 13 13 21 21 13 13 14 15", Row(button, 3));
        var pressed = new WidgetGroup<TextButton>();
        button.SetGroup(pressed);
        pressed.Selected = button;
        // The bevel inverted around 13, then the label drawn inverted (glyph colour 1 mirrored around 3) over it.
        Assert.Equal("15 14 13 13 25 25 13 13 12 11", Row(button, 3));
    }

    [Fact]
    public void TextButtonTakesTheBigOrTheSmallFont()
    {
        var language = RuntimeLanguage.Load(string.Empty, 0, "en-US", static _ => [null], static _ => false,
            new Dictionary<string, IReadOnlyDictionary<string, string>>());
        var button = new TextButton(10, 8);
        button.InitText(WidgetsTests.Big, WidgetsTests.Small, language);
        button.SetText("A");
        button.Draw();
        Assert.Same(WidgetsTests.Small, button.Font);
        button.SetBig();
        Assert.True(button.NeedsRedraw);
        Assert.Same(WidgetsTests.Big, button.Font);
        button.Draw();
        button.SetSmall();
        Assert.True(button.NeedsRedraw);
        Assert.Same(WidgetsTests.Small, button.Font);
    }

    [Fact]
    public void ATextButtonTwoPixelsWideWrapsItsBevelsWidthAsTheReferencesRectangleDoes()
    {
        // SDL_Rect's w goes from 0 to 65535, so the third step's corner pixel is off the button and not at its left edge.
        var button = new TextButton(2, 6);
        button.SetColor(10);
        Assert.Equal("11 15", Row(button, 1));
    }

    [Fact]
    public void TextButtonResizesItsText()
    {
        var button = new TextButton(6, 6);
        button.SetWidth(20);
        button.SetHeight(9);
        Assert.Equal((20, 9), (button.Label.Width, button.Label.Height));
        Assert.Equal((TextHorizontalAlign.Center, TextVerticalAlign.Middle, true), (button.Label.Align, button.Label.VerticalAlign, button.Label.WordWrap));
    }

    [Fact]
    public void ToggleTextButtonTogglesOnLeftAndRightPressesAndUsesItsInvertColour()
    {
        var toggle = new ToggleTextButton(6, 6);
        toggle.SetColor(10);
        toggle.Handle(InterfaceAction.MouseButton(true, 2, 2, 2));
        Assert.False(toggle.IsPressed);
        toggle.Handle(InterfaceAction.MouseButton(false, 2, 2, 2));
        toggle.Handle(InterfaceAction.MouseButton(true, 3, 2, 2));
        Assert.True(toggle.IsPressed);
        Assert.Equal([15, 14, 13, 13, 12, 11], Diagonal(toggle, draw: false));
        toggle.Handle(InterfaceAction.MouseButton(false, 3, 2, 2));
        toggle.Handle(InterfaceAction.MouseButton(true, 1, 2, 2));
        Assert.False(toggle.IsPressed);
        Assert.Equal([11, 12, 13, 13, 14, 15], Diagonal(toggle, draw: false));

        toggle.SetInvertColor(20);
        toggle.SetPressed(true);
        Assert.Equal(20, toggle.Color);
        // Drawn in the invert colour and inverted around it plus 4.
        Assert.Equal([27, 26, 25, 25, 24, 23], Diagonal(toggle));
        toggle.SetPressed(false);
        Assert.Equal(10, toggle.Color);

        var unset = new ToggleTextButton(6, 6);
        unset.SetPressed(true);
        Assert.Equal(255, unset.Color);
    }

    [Fact]
    public void ImageButtonInvertsWhilePressedAndInItsGroup()
    {
        var button = Image(10);
        button.OnMouseClick(static _ => { });
        button.Handle(InterfaceAction.MouseButton(true, 3, 0, 0));
        Assert.Equal(5, button.Buffer!.GetPixel(0, 0));
        button.Handle(InterfaceAction.MouseButton(true, 1, 0, 0));
        Assert.Equal(21, button.Buffer!.GetPixel(0, 0));
        Assert.Equal(0, button.Buffer.GetPixel(1, 0));
        button.Handle(InterfaceAction.MouseButton(false, 1, 0, 0));
        Assert.Equal(5, button.Buffer.GetPixel(0, 0));
        button.Toggle(true);
        button.Toggle(true);
        Assert.Equal(21, button.Buffer.GetPixel(0, 0));

        var group = new WidgetGroup<ImageButton>();
        var first = Image(10);
        var second = Image(20);
        group.Selected = first;
        first.SetGroup(group);
        second.SetGroup(group);
        Assert.Equal((21, 5), (first.Buffer!.GetPixel(0, 0), second.Buffer!.GetPixel(0, 0)));
        second.Handle(InterfaceAction.MouseButton(true, 1, 0, 0));
        Assert.Same(second, group.Selected);
        Assert.Equal((5, 41), (first.Buffer.GetPixel(0, 0), second.Buffer.GetPixel(0, 0)));
        var third = Image(30);
        third.SetGroup(group);
        third.Handle(InterfaceAction.MouseButton(true, 1, 0, 0));
        Assert.Same(third, group.Selected);
        Assert.Equal((5, 5, 61), (first.Buffer.GetPixel(0, 0), second.Buffer.GetPixel(0, 0), third.Buffer!.GetPixel(0, 0)));

        // In a group another button neither selects nor falls through to the press of a button outside one.
        first.OnMousePress(static _ => { });
        first.Handle(InterfaceAction.MouseButton(true, 3, 0, 0));
        Assert.Same(third, group.Selected);
        Assert.Equal((5, 61), (first.Buffer.GetPixel(0, 0), third.Buffer.GetPixel(0, 0)));

        var empty = Image(10);
        empty.SetGroup(new WidgetGroup<ImageButton>());
        Assert.Throws<InvalidOperationException>(() => empty.Handle(InterfaceAction.MouseButton(true, 1, 0, 0)));
    }

    [Fact]
    public void ArrowButtonDrawsItsShapes()
    {
        var up = new ArrowButton(ArrowShape.BigUp, 13, 14);
        up.SetColor(10);
        up.Draw();
        var pixels = up.Buffer!;
        Assert.Equal((11, 14, 14, 15), (pixels.GetPixel(0, 0), pixels.GetPixel(12, 0), pixels.GetPixel(0, 13), pixels.GetPixel(12, 13)));
        Assert.Equal((11, 11, 11, 14), (pixels.GetPixel(6, 3), pixels.GetPixel(2, 7), pixels.GetPixel(7, 10), pixels.GetPixel(5, 3)));
        Assert.Equal((14, 11, 14), (pixels.GetPixel(1, 7), pixels.GetPixel(10, 7), pixels.GetPixel(11, 7)));

        var down = new ArrowButton(ArrowShape.BigDown, 13, 14);
        down.SetColor(10);
        down.Draw();
        Assert.Equal((11, 11, 11, 14), (down.Buffer!.GetPixel(5, 3), down.Buffer.GetPixel(2, 6), down.Buffer.GetPixel(6, 10), down.Buffer.GetPixel(5, 10)));

        var left = new ArrowButton(ArrowShape.SmallLeft, 11, 8);
        left.SetColor(10);
        left.Draw();
        Assert.Equal("12 14 13 11 11 11 11 11 14 14 15", Row(left, 4, draw: false));
        Assert.Equal("12 14 14 14 14 14 13 11 14 14 15", Row(left, 2, draw: false));

        var right = new ArrowButton(ArrowShape.SmallRight, 11, 8);
        right.SetColor(10);
        right.Draw();
        Assert.Equal("12 14 14 11 11 11 11 11 13 14 15", Row(right, 4, draw: false));
        Assert.Equal("12 14 14 11 13 14 14 14 14 14 15", Row(right, 2, draw: false));

        var smallUp = new ArrowButton(ArrowShape.SmallUp, 11, 8);
        smallUp.SetColor(10);
        smallUp.Draw();
        Assert.Equal("12 13 11 11 11 11 11 11 11 13 15", Row(smallUp, 5, draw: false));
        Assert.Equal("12 14 14 14 14 13 14 14 14 14 15", Row(smallUp, 1, draw: false));

        var smallDown = new ArrowButton(ArrowShape.SmallDown, 11, 8);
        smallDown.SetColor(10);
        smallDown.Draw();
        Assert.Equal("12 13 11 11 11 11 11 11 11 13 15", Row(smallDown, 2, draw: false));
        Assert.Equal("12 14 14 14 14 13 14 14 14 14 15", Row(smallDown, 6, draw: false));
    }

    [Fact]
    public void ArrowButtonScrollsItsListWhileHeldOnTheWheelAndToTheEndOnARightClick()
    {
        long now = 1000;
        var list = new RecordingList();
        var up = new ArrowButton(ArrowShape.BigUp, 13, 14, clock: () => now);
        up.SetTextList(list);
        up.Handle(InterfaceAction.MouseButton(true, 1, 1, 1));
        Assert.True(up.IsScrolling);
        now += 49;
        up.Think();
        Assert.Empty(list.Calls);
        now += 1;
        up.Think();
        up.Handle(InterfaceAction.MouseButton(false, 1, 1, 1));
        Assert.False(up.IsScrolling);
        up.Handle(InterfaceAction.MouseButton(true, Text.WheelUp, 1, 1));
        up.Handle(InterfaceAction.MouseButton(false, Text.WheelUp, 1, 1));
        up.Handle(InterfaceAction.MouseButton(true, Text.WheelDown, 1, 1));
        up.Handle(InterfaceAction.MouseButton(false, Text.WheelDown, 1, 1));
        up.Handle(InterfaceAction.MouseButton(true, 3, 1, 1));
        up.Handle(InterfaceAction.MouseButton(false, 3, 1, 1));
        Assert.False(up.IsScrolling);

        var down = new ArrowButton(ArrowShape.BigDown, 13, 14, clock: () => now);
        down.SetTextList(list);
        down.Handle(InterfaceAction.MouseButton(true, 3, 1, 1));
        down.Handle(InterfaceAction.MouseButton(false, 3, 1, 1));
        Assert.Equal(["up False False", "up False True", "down False True", "up True False", "down True False"], list.Calls);
    }

    [Fact]
    public void ArrowButtonTakesTheScreensClockAndRefusesToScrollWithoutAList()
    {
        var context = ScreenStateTests.Context();
        long now = 0;
        context.Clock = () => now;
        var arrow = new ArrowButton(ArrowShape.BigDown, 13, 14);
        new TestState(context).Add(arrow);
        var list = new RecordingList();
        arrow.SetTextList(list);
        arrow.Handle(InterfaceAction.MouseButton(true, 1, 1, 1));
        now = 50;
        arrow.Think();
        Assert.Equal(["down False False"], list.Calls);
        arrow.SetTextList(null);
        now = 100;
        Assert.Throws<InvalidOperationException>(arrow.Think);
    }

    [Fact]
    public void ArrowButtonWithoutAShapeDrawsTheBevelOnlyAndSetShapeRedraws()
    {
        var arrow = new ArrowButton(ArrowShape.None, 11, 8);
        arrow.SetColor(10);
        arrow.Draw();
        Assert.Equal("12 14 14 14 14 14 14 14 14 14 15", Row(arrow, 5, draw: false));
        arrow.SetShape(ArrowShape.SmallUp);
        Assert.True(arrow.NeedsRedraw);
        Assert.Equal("12 13 11 11 11 11 11 11 11 13 15", Row(arrow, 5));
    }

    [Fact]
    public void ArrowButtonWithAListHandlesOnlyTheLeftAndRightButtons()
    {
        var arrow = new ArrowButton(ArrowShape.SmallUp, 11, 8);
        arrow.Draw();
        arrow.OnMouseClick(static _ => { }, 0);
        arrow.SetTextList(new RecordingList());
        var before = arrow.Buffer!.GetPixel(0, 0);
        arrow.Handle(InterfaceAction.MouseButton(true, 2, 1, 1));
        Assert.Equal(before, arrow.Buffer.GetPixel(0, 0));
        arrow.Handle(InterfaceAction.MouseButton(false, 2, 1, 1));
        arrow.Handle(InterfaceAction.MouseButton(true, 3, 1, 1));
        Assert.NotEqual(before, arrow.Buffer.GetPixel(0, 0));
    }

    [Fact]
    public void AddCutsABattlescapeButtonFromItsParentAndMakesItsPressedCopy()
    {
        var state = new TestState(ScreenStateTests.Context());
        var parent = new Surface(320, 200, 4, 6);
        parent.Buffer!.SetPixel(10, 20, 1);
        parent.Buffer.SetPixel(11, 20, 50);
        parent.Buffer.SetPixel(12, 20, 159);
        var button = new BattlescapeButton(1, 1);
        state.Add(button, "button", "child", parent);

        Assert.Equal((14, 26, 30, 8), (button.X, button.Y, button.Width, button.Height));
        Assert.Equal((1, 50, 159), (button.Buffer!.GetPixel(0, 0), button.Buffer.GetPixel(1, 0), button.Buffer.GetPixel(2, 0)));
        // TFTD mode from the element: the colour table, not the inversion.
        var alt = button.AltSurface!;
        Assert.Equal((14, 26), (alt.X, alt.Y));
        Assert.Same(state.Palette, alt.Palette);
        Assert.Equal((2, 50, 97, 0), (alt.Buffer!.GetPixel(0, 0), alt.Buffer.GetPixel(1, 0), alt.Buffer.GetPixel(2, 0), alt.Buffer.GetPixel(3, 0)));

        Assert.Throws<ArgumentException>(() => state.Add(new BattlescapeButton(1, 1), "button", "child"));
    }

    [Fact]
    public void ATftdButtonsPressedCopyTakesEveryPairOfTheColourTable()
    {
        (byte From, byte To)[] pairs = [(1, 2), (2, 3), (3, 4), (4, 5), (7, 11), (8, 10), (31, 2), (47, 2), (153, 96), (156, 9), (159, 97)];
        var button = new BattlescapeButton(256, 1) { TftdMode = true };
        for (var x = 0; x < 256; x++) button.Buffer!.SetPixel(x, 0, (byte)x);
        button.InitSurfaces();
        for (var x = 0; x < 256; x++)
        {
            var expected = pairs.Where(pair => pair.From == x).Select(static pair => pair.To).DefaultIfEmpty((byte)x).Single();
            Assert.True(expected == button.AltSurface!.Buffer!.GetPixel(x, 0), $"colour {x}");
        }
    }

    [Fact]
    public void AGroupedBattlescapeButtonIgnoresAnotherButtonThanTheLeft()
    {
        var group = new WidgetGroup<BattlescapeButton>();
        var first = new BattlescapeButton(4, 4);
        var second = new BattlescapeButton(4, 4);
        group.Selected = first;
        foreach (var button in new[] { first, second })
        {
            button.SetGroup(group);
            // Outside a group this one would invert on any press.
            button.AllowClickInversion();
            button.OnMousePress(static _ => { });
        }
        second.Handle(InterfaceAction.MouseButton(true, 3, 1, 1));
        Assert.Same(first, group.Selected);
        Assert.Equal((true, false), (first.Inverted, second.Inverted));
        second.Handle(InterfaceAction.MouseButton(true, 1, 1, 1));
        Assert.Same(second, group.Selected);
        Assert.Equal((false, true), (first.Inverted, second.Inverted));
    }

    [Fact]
    public void BattlescapeButtonBlitsItsPressedCopyWhileInverted()
    {
        var button = new BattlescapeButton(2, 1, 3, 0);
        button.SetColor(10);
        button.Buffer!.SetPixel(0, 0, 5);
        button.InitSurfaces();
        Assert.Equal((21, 0), (button.AltSurface!.Buffer!.GetPixel(0, 0), button.AltSurface.Buffer.GetPixel(1, 0)));
        button.SetX(1);
        button.SetY(2);
        Assert.Equal((1, 2), (button.AltSurface.X, button.AltSurface.Y));

        var custom = new Surface(2, 1);
        custom.Buffer!.SetPixel(1, 0, 7);
        var customised = new BattlescapeButton(2, 1);
        customised.InitSurfaces(custom);
        Assert.Equal((0, 7), (customised.AltSurface!.Buffer!.GetPixel(0, 0), customised.AltSurface.Buffer.GetPixel(1, 0)));

        var target = new IndexedSurface(4, 3);
        button.Blit(target);
        Assert.Equal(5, target.GetPixel(1, 2));
        button.AllowToggleInversion();
        button.Toggle(true);
        button.SetVisible(false);
        // The copy is blitted by its own visibility, as the reference does.
        button.Blit(target);
        Assert.Equal(21, target.GetPixel(1, 2));

        var uninitialised = new BattlescapeButton(1, 1);
        uninitialised.AllowToggleInversion();
        uninitialised.Toggle(true);
        Assert.Throws<InvalidOperationException>(() => uninitialised.Blit(target));
    }

    [Fact]
    public void BattlescapeButtonInvertsOnClickInTftdModeAndOnToggle()
    {
        var plain = new BattlescapeButton(4, 4);
        plain.OnMouseClick(static _ => { });
        plain.Handle(InterfaceAction.MouseButton(true, 1, 1, 1));
        Assert.False(plain.Inverted);
        plain.Handle(InterfaceAction.MouseButton(false, 1, 1, 1));
        plain.Toggle(true);
        Assert.False(plain.Inverted);

        var click = new BattlescapeButton(4, 4);
        click.OnMouseClick(static _ => { });
        click.AllowClickInversion();
        click.Handle(InterfaceAction.MouseButton(true, 1, 1, 1));
        Assert.True(click.Inverted);
        click.Handle(InterfaceAction.MouseButton(false, 1, 1, 1));
        Assert.False(click.Inverted);

        var tftd = new BattlescapeButton(4, 4) { TftdMode = true };
        tftd.OnMouseClick(static _ => { });
        tftd.Handle(InterfaceAction.MouseButton(true, 1, 1, 1));
        Assert.True(tftd.Inverted);
        tftd.Handle(InterfaceAction.MouseButton(false, 1, 1, 1));
        tftd.Toggle(true);
        Assert.True(tftd.Inverted);

        var group = new WidgetGroup<BattlescapeButton>();
        var first = new BattlescapeButton(4, 4);
        var second = new BattlescapeButton(4, 4);
        group.Selected = first;
        first.SetGroup(group);
        second.SetGroup(group);
        Assert.True(first.Inverted);
        second.Handle(InterfaceAction.MouseButton(true, 1, 1, 1));
        Assert.Same(second, group.Selected);
        Assert.False(first.Inverted);
        Assert.True(second.Inverted);

        var empty = new BattlescapeButton(4, 4);
        empty.SetGroup(new WidgetGroup<BattlescapeButton>());
        Assert.Throws<InvalidOperationException>(() => empty.Handle(InterfaceAction.MouseButton(true, 1, 1, 1)));
    }

    private static ImageButton Image(byte color)
    {
        var button = new ImageButton(2, 1);
        button.SetColor(color);
        button.Buffer!.SetPixel(0, 0, 5);
        return button;
    }

    private static int[] Diagonal(Surface surface, bool draw = true)
    {
        if (draw) surface.Draw();
        return Enumerable.Range(0, Math.Min(surface.Width, surface.Height)).Select(i => (int)surface.Buffer!.GetPixel(i, i)).ToArray();
    }

    private static string Row(Surface surface, int y, bool draw = true)
    {
        if (draw) surface.Draw();
        return string.Join(' ', Enumerable.Range(0, surface.Width).Select(x => surface.Buffer!.GetPixel(x, y)));
    }

    private sealed class RecordingList : IArrowScrollList
    {
        public List<string> Calls { get; } = [];

        public void ScrollUp(bool toMax, bool scrollByWheel = false) => Calls.Add($"up {toMax} {scrollByWheel}");

        public void ScrollDown(bool toMax, bool scrollByWheel = false) => Calls.Add($"down {toMax} {scrollByWheel}");
    }

    private sealed class TestState(ScreenContext context) : ScreenState(context);
}
