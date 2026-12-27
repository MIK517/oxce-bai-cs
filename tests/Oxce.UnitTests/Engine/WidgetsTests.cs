using System.Text;
using Oxce.Engine.Widgets;
using Oxce.FixtureSupport;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Oxce.UnitTests.Mods;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>Widgets 1 (Phase 8 branch 1 S9): Window.cpp, Text.cpp, Frame.cpp, Bar.cpp and NumberText.cpp.</summary>
public sealed class WidgetsTests
{
    private const string Rules = """
        fontName: Fonts.dat
        interfaces:
          - type: windowed
            backgroundImage: BACK01.SCR
          - type: missing
            backgroundImage: NONE.SCR
          - type: mainMenu
            elements:
              - id: battlescapeTheme
                color: 7
          - type: themed
            altBackgroundImage: BACK02.SCR
          - type: upgraded
            backgroundImage: BACK01.SCR
            upgBackgroundImage: [[STR_A, BACK02.SCR]]
        extraSprites:
          - type: BACK01.SCR
            singleImage: true
            files: {0: Resources/back1.bmp}
          - type: BACK02.SCR
            singleImage: true
            files: {0: Resources/back2.bmp}
        """;

    internal static readonly Lazy<ScreenContext> SharedContext = new(() => CreateContext());

    // Small font: A is a 2x2 block of 1, B and ? 1x2 columns of 2 and 3; space and tab 1 wide, lines 2 high. Big font:
    // A is 4x3 of 1 and . a 1x3 column.
    internal static RuntimeFont Small => SharedContext.Value.Content.GetFont("FONT_SMALL");

    internal static RuntimeFont Big => SharedContext.Value.Content.GetFont("FONT_BIG");

    [Fact]
    public void BigTextThatDoesNotFitFallsBackToSmallUnlessItEndsInAFullStop()
    {
        var text = NewText(6, 2, TextWrapping.Words);
        text.SetBig();
        text.SetText("A");
        Assert.Same(Small, text.Font);
        text.SetText("A.");
        Assert.Same(Big, text.Font);
        var tall = NewText(6, 3, TextWrapping.Words);
        tall.SetBig();
        tall.SetText("A");
        Assert.Same(Big, tall.Font);
    }

    [Fact]
    public void WordWrapBreaksAtTheLastSpaceAndIndentsWhenAsked()
    {
        var text = NewText(4, 10, TextWrapping.Words);
        text.SetText("AA AA");
        text.SetWordWrap(true);
        Assert.Equal("AA\nAA", Processed(text));
        Assert.Equal((2, 4, 4), (text.LineCount, text.GetTextWidth(0), text.GetTextHeight()));

        text.SetWordWrap(true, indent: true);
        Assert.Equal("AA\n\tAA", Processed(text));
        // The reference adds the indent's width to the line it ends.
        Assert.Equal(5, text.GetTextWidth(0));

        text.SetWordWrap(false);
        Assert.Equal((1, 9), (text.LineCount, text.GetTextWidth()));

        // A separator stays on the first line; the line keeps the text's initial indentation.
        text.SetText(" A-AA");
        text.SetWordWrap(true);
        Assert.Equal(" A-\n\tAA", Processed(text));
        text.SetWordWrap(true, ignoreSeparators: true);
        Assert.Equal(" A-AA", Processed(text));
    }

    [Fact]
    public void LetterWrappingBreaksBeforeTheLetterEvenAtTheStartOfALine()
    {
        var text = NewText(4, 10, TextWrapping.Letters);
        text.SetText("AAA");
        text.SetWordWrap(true);
        Assert.Equal("A\nA\nA", Processed(text));
        Assert.Equal([2, 2, 2], Enumerable.Range(0, 3).Select(text.GetTextWidth));
    }

    [Fact]
    public void ACustomFormatTokenAtTheEndIsPaddedWithZeros()
    {
        var text = NewText(6, 2, TextWrapping.Words);
        text.SetText("A\u001B");
        Assert.Equal([(int)'A', 0x1B, 0, 0], text.ProcessedText);
        text.SetText("A\u001BC");
        Assert.Equal([(int)'A', 0x1B, 0, 0], text.ProcessedText);
        text.SetColor(10);
        text.Draw();
    }

    [Fact]
    public void ASmallLineSwitchesBigTextToTheSmallFont()
    {
        var text = NewText(6, 5, TextWrapping.Words);
        text.SetBig();
        text.SetText("A\u0002A");
        Assert.Same(Big, text.Font);
        Assert.Equal(5, text.GetTextHeight());
        text.SetColor(10);
        Assert.Equal("11 11 11 11 0 0", Row(text));
        Assert.Equal("11 11 0 0 0 0", Row(text, 3));
    }

    [Fact]
    public void GlyphsAreShiftedToTheColourWithContrastInversionAndColourTokens()
    {
        var text = NewText(6, 2, TextWrapping.Words);
        text.SetText("AB");
        text.SetColor(10);
        Assert.Equal("11 11 12 0 0 0", Row(text));
        text.SetHighContrast(true);
        Assert.Equal("13 13 16 0 0 0", Row(text));
        text.SetHighContrast(false);
        text.SetInvert(true);
        Assert.Equal("15 15 14 0 0 0", Row(text));
        text.SetInvert(false);

        text.SetSecondaryColor(20);
        text.SetText("A\u0001B\u0001B");
        Assert.Equal("11 11 22 12 0 0", Row(text));
        text.SetText("\u001BC\u0005A\u001BcSB\u001BcPB");
        Assert.Equal("6 6 22 12 0 0", Row(text));
        text.SetColor(10);
        text.SetText("A B");
        Assert.Equal("11 11 0 12 0 0", Row(text));
    }

    [Fact]
    public void AColourFlipAfterACustomFormatTokenStartsFromThatTokensColour()
    {
        // Text::draw's isAltColor: {ALT} after C or cP goes to the secondary colour, also when the text was in it before; after cS to the primary.
        var text = NewText(6, 2, TextWrapping.Words);
        text.SetColor(10);
        text.SetSecondaryColor(20);
        text.SetText("\u0001B\u001BC\u0005B\u0001B");
        Assert.Equal("22 7 22 0 0 0", Row(text));
        text.SetText("\u0001B\u001BcPB\u0001B");
        Assert.Equal("22 12 22 0 0 0", Row(text));
        text.SetText("B\u001BcSB\u0001B");
        Assert.Equal("12 22 12 0 0 0", Row(text));
    }

    [Fact]
    public void AnOddRemainderIsRoundedUpWhenTheTextIsCentredVertically()
    {
        var text = NewText(6, 5, TextWrapping.Words);
        text.SetText("A");
        text.SetColor(10);
        text.SetVerticalAlign(TextVerticalAlign.Middle);
        Assert.Equal("0 0 0 0 0 0", Row(text, 1));
        Assert.Equal("11 11 0 0 0 0", Row(text, 2));
        Assert.Equal("11 11 0 0 0 0", Row(text, 3));
    }

    [Fact]
    public void LinesAreAlignedHorizontallyAndVertically()
    {
        var text = NewText(6, 4, TextWrapping.Words);
        text.SetText("AB");
        text.SetColor(10);
        text.SetAlign(TextHorizontalAlign.Right);
        Assert.Equal("0 0 11 11 12 0", Row(text));
        text.SetAlign(TextHorizontalAlign.Center);
        Assert.Equal("0 0 11 11 12 0", Row(text));
        text.SetText("A");
        Assert.Equal("0 0 11 11 0 0", Row(text));
        text.SetVerticalAlign(TextVerticalAlign.Bottom);
        Assert.Equal("0 0 0 0 0 0", Row(text));
        Assert.Equal("0 0 11 11 0 0", Row(text, 2));
        text.SetVerticalAlign(TextVerticalAlign.Middle);
        Assert.Equal("0 0 11 11 0 0", Row(text, 1));
    }

    [Fact]
    public void TheWheelScrollsAScrollableTextTallerThanTheWidget()
    {
        var text = NewText(6, 2, TextWrapping.Words);
        text.SetText("A\nB");
        text.SetColor(10);
        text.MousePress(InterfaceAction.MouseButton(true, Text.WheelDown, 0, 0));
        Assert.Equal("11 11 0 0 0 0", Row(text));
        text.Scrollable = true;
        text.MousePress(InterfaceAction.MouseButton(true, Text.WheelDown, 0, 0));
        Assert.Equal("12 0 0 0 0 0", Row(text));
        text.MousePress(InterfaceAction.MouseButton(true, Text.WheelDown, 0, 0));
        Assert.Equal("12 0 0 0 0 0", Row(text));
        text.MousePress(InterfaceAction.MouseButton(true, Text.WheelUp, 0, 0));
        Assert.Equal("11 11 0 0 0 0", Row(text));
    }

    [Fact]
    public void TheDebugOptionDrawsTheTextBounds()
    {
        var text = NewText(6, 3, TextWrapping.Words);
        text.SetText("B");
        text.SetColor(10);
        text.Ui.DebugUi = true;
        Assert.Equal("12 5 5 5 5 5", Row(text));
        Assert.Equal("12 0 0 0 0 5", Row(text, 1));
        // SDL_Rect's Uint16 sizes: the inner rectangle of a 1-wide text wraps and is clipped away; the glyph covers
        // the bounds.
        var narrow = NewText(1, 1, TextWrapping.Words);
        narrow.SetText("B");
        narrow.Ui.DebugUi = true;
        Assert.Equal("2", Row(narrow));
    }

    [Fact]
    public void AWindowShadesItsBorderAndDrawsTheBackgroundAtItsScreenPosition()
    {
        var background = new byte[16 * 16];
        background[8 * 16 + 7] = 9;
        background[0] = 9;
        var window = new Window(null, 12, 12, 2, 3);
        window.SetColor(10);
        window.SetBackground(RuntimeImageFrom(16, 16, background));
        window.Draw();
        Assert.Equal([13, 12, 11, 12, 13, 9, 13], Enumerable.Range(0, 7).Select(i => (int)window.Buffer!.GetPixel(i, i)));

        window.SetInnerColor(4);
        window.SetHighContrast(true);
        window.Draw();
        Assert.Equal([16, 14, 12, 14, 16, 9, 4], Enumerable.Range(0, 7).Select(i => (int)window.Buffer!.GetPixel(i, i)));

        var thin = new Window(null, 8, 8);
        thin.SetColor(10);
        thin.SetThinBorder();
        thin.Draw();
        Assert.Equal([11, 12, 13, 13, 13, 13, 14, 15], Enumerable.Range(0, 8).Select(i => (int)thin.Buffer!.GetPixel(i, i)));
        Assert.Equal((15, 14, 15), (thin.Buffer!.GetPixel(7, 0), thin.Buffer.GetPixel(6, 1), thin.Buffer.GetPixel(7, 1)));
    }

    [Fact]
    public void APopupGrowsFromTheMiddleWhileTheStatesOtherSurfacesAreHidden()
    {
        var clock = 0L;
        var sounds = 0;
        var context = new ScreenContext(SharedContext.Value.Content) { Clock = () => clock, WindowPopupSound = () => sounds++ };
        var state = new TestState(context);
        var other = new Surface(1, 1);
        state.Add(other);
        var window = new Window(state, 20, 10, popup: WindowPopup.Horizontal);
        state.Add(window);
        Assert.True(window.Hidden);
        Assert.False(state.IsScreen);

        window.Think();
        Assert.Equal((true, false, 0.0), (other.Hidden, window.Hidden, window.PopupStep));
        clock = 9;
        window.Think();
        Assert.Equal(0.0, window.PopupStep);
        clock = 10;
        window.Think();
        Assert.Equal((0.05, 1), (window.PopupStep, sounds));

        for (var i = 0; i < 9; i++)
        {
            clock += 10;
            window.Think();
        }
        window.SetColor(10);
        window.Draw();
        // The border grows from the middle: (width - width * step) / 2 wide on each side.
        var left = (int)((20 - 20 * window.PopupStep) / 2);
        Assert.InRange(left, 4, 5);
        Assert.Equal((0, 13), (window.Buffer!.GetPixel(left - 1, 0), window.Buffer.GetPixel(left, 0)));

        for (var i = 0; i < 30 && state.IsScreen == false; i++)
        {
            clock += 10;
            window.Think();
        }
        Assert.Equal((true, false, 1.0, 1), (state.IsScreen, other.Hidden, window.PopupStep, sounds));

        var muted = new Window(state, 4, 4, popup: WindowPopup.Both);
        muted.Mute();
        muted.Think();
        clock += 10;
        muted.Think();
        Assert.Equal(1, sounds);
        Assert.Throws<ArgumentNullException>(() => new Window(null, 4, 4, popup: WindowPopup.Vertical));
    }

    [Fact]
    public void APopupTimerThatFallsBehindStepsOnceAndRestartsFromNow()
    {
        var clock = 0L;
        var state = new TestState(new ScreenContext(SharedContext.Value.Content) { Clock = () => clock });
        var window = new Window(state, 20, 10, popup: WindowPopup.Horizontal);
        window.Mute();
        window.Think();
        clock = 50;
        window.Think();
        Assert.Equal(0.05, window.PopupStep);
        clock = 55;
        window.Think();
        Assert.Equal(0.05, window.PopupStep);
        clock = 60;
        window.Think();
        Assert.Equal(0.1, window.PopupStep, 9);
    }

    [Fact]
    public void VerticalAndBothWayPopupsGrowFromTheMiddle()
    {
        var clock = 0L;
        var state = new TestState(new ScreenContext(SharedContext.Value.Content) { Clock = () => clock });
        var vertical = new Window(state, 10, 20, popup: WindowPopup.Vertical);
        var both = new Window(state, 20, 20, popup: WindowPopup.Both);
        foreach (var window in new[] { vertical, both })
        {
            window.Mute();
            window.SetColor(10);
        }
        for (var i = 0; i <= 10; i++)
        {
            vertical.Think();
            both.Think();
            clock += 10;
        }
        vertical.Draw();
        var top = (int)((20 - 20 * vertical.PopupStep) / 2);
        Assert.InRange(top, 4, 5);
        Assert.Equal((0, 13, 13), (vertical.Buffer!.GetPixel(0, top - 1), vertical.Buffer.GetPixel(0, top), vertical.Buffer.GetPixel(9, top)));
        both.Draw();
        Assert.Equal((0, 0, 13), (both.Buffer!.GetPixel(top - 1, top), both.Buffer.GetPixel(top, top - 1), both.Buffer.GetPixel(top, top)));
    }

    [Fact]
    public void AThinWindowTooSmallForItsBorderWrapsAndCropsTheWholeImage()
    {
        var tiny = new Window(null, 3, 3);
        tiny.SetColor(10);
        tiny.SetThinBorder();
        tiny.Draw();
        Assert.Equal((15, 14, 13), (tiny.Buffer!.GetPixel(2, 0), tiny.Buffer.GetPixel(1, 1), tiny.Buffer.GetPixel(2, 2)));
        // A 4x4 thin window ends with -1 sizes, which wrap and crop the background from the inside's corner to the
        // image's edge.
        var corner = new byte[4 * 4];
        corner[3 * 4 + 3] = 6;
        var four = new Window(null, 4, 4);
        four.SetColor(10);
        four.SetThinBorder();
        four.SetBackground(RuntimeImageFrom(4, 4, corner));
        four.Draw();
        Assert.Equal(6, four.Buffer!.GetPixel(3, 3));

        var background = new byte[16 * 16];
        background[0] = 9;
        background[17] = 7;
        var five = new Window(null, 5, 5);
        five.SetColor(10);
        five.SetThinBorder();
        five.SetBackground(RuntimeImageFrom(16, 16, background));
        five.Draw();
        Assert.Equal((9, 7), (five.Buffer!.GetPixel(3, 3), five.Buffer.GetPixel(4, 4)));
    }

    [Fact]
    public void AWindowsBackgroundOffsetIsItsFirstPositionUntilItIsSet()
    {
        // Window::draw crops the background at the square less the offset; BuildNewBaseState and SelectDestinationState set it to 0.
        var background = Enumerable.Range(0, 32 * 32).Select(static index => (byte)(index % 32 + index / 32 * 4)).ToArray();
        byte At(Action<Window>? adjust)
        {
            var window = new Window(null, 16, 16, 3, 5);
            window.SetColor(10);
            window.SetBackground(RuntimeImageFrom(32, 32, background));
            adjust?.Invoke(window);
            window.Draw();
            return window.Buffer!.GetPixel(8, 8);
        }
        static byte Pixel(int x, int y) => (byte)(x + y * 4);
        Assert.Equal(Pixel(8 + 3, 8 + 5), At(null));
        Assert.Equal(Pixel(8, 8 + 5), At(static window => window.SetDX(0)));
        Assert.Equal(Pixel(8 + 3, 8), At(static window => window.SetDY(0)));
        Assert.Equal(Pixel(8 + 3, 8 + 2), At(static window => window.SetDY(-2)));
    }

    [Fact]
    public void TheStateSetsWindowBackgroundsAndInvalidatesWindowsAtInit()
    {
        var state = new TestState(SharedContext.Value);
        var window = new Window(state, 4, 4);
        state.Add(window);
        state.SetWindowBackground(window, "windowed");
        Assert.Same(SharedContext.Value.Content.GetSurface("BACK01.SCR"), window.Background);
        // A research the player has gives the category's upgraded background.
        state.SetWindowBackground(window, "upgraded", static _ => false);
        Assert.Same(SharedContext.Value.Content.GetSurface("BACK01.SCR"), window.Background);
        state.SetWindowBackground(window, "upgraded", static research => research == "STR_A");
        Assert.Same(SharedContext.Value.Content.GetSurface("BACK02.SCR"), window.Background);
        state.SetWindowBackground(window, "windowed");
        state.SetWindowBackgroundImage(window, "BACK02.SCR");
        Assert.Same(SharedContext.Value.Content.GetSurface("BACK02.SCR"), window.Background);
        Assert.Equal("Sprite NONE.SCR not found",
            Assert.Throws<InvalidOperationException>(() => state.SetWindowBackground(window, "missing")).Message);

        window.Invalidate(false);
        state.Init();
        Assert.True(window.NeedsRedraw);

        state.ApplyBattlescapeTheme("themed");
        Assert.Equal(7, window.Color);
        Assert.Same(SharedContext.Value.Content.GetSurface("BACK02.SCR"), window.Background);
        // windowed names no alternate background: the theme's default TAC00.SCR, whose game file the fixture lacks.
        Assert.Equal("FileRecord::at(UFOGRAPH/TAC00.SCR): requested file not found.",
            Assert.Throws<InvalidOperationException>(() => state.ApplyBattlescapeTheme("windowed")).Message);
    }

    [Fact]
    public void AFrameShadesItsThicknessAroundTheBackground()
    {
        var frame = new Frame(12, 12);
        frame.SetBorderColor(0x23);
        frame.SetSecondaryColor(4);
        frame.Draw();
        Assert.Equal([0x26, 0x25, 0x24, 0x25, 0x26, 4], Enumerable.Range(0, 6).Select(i => (int)frame.Buffer!.GetPixel(i, i)));

        frame.SetThickness(7);
        frame.SetHighContrast(true);
        frame.Draw();
        // The sixth step leaves a 0-wide square, which SDL draws nothing for; the background is then 1 wide.
        Assert.Equal([0x2F, 0x29, 0x27, 0x25, 0x27, 0x29, 0x29, 4], Enumerable.Range(0, 8).Select(i => (int)frame.Buffer!.GetPixel(i, i)));
    }

    [Fact]
    public void ABarFillsTheValuesInsideItsBorderWithTheSecondOnTop()
    {
        var bar = new Bar(20, 5);
        bar.SetColor(10);
        bar.SetSecondaryColor(30);
        bar.SetScale(2);
        bar.SetMax(5);
        bar.SetValue(3);
        bar.SetValue2(1);
        bar.Draw();
        Assert.Equal("30 30 10 10 10 10 0 0 0 0 14 0", Row(bar, 2, 12));
        Assert.Equal("14 14 14 14 14 14 14 14 14 14 14 0", Row(bar, 0, 12));

        bar.SecondValueOnTop = false;
        bar.SetBorderColor(40);
        bar.SetValue(-1);
        bar.Draw();
        Assert.Equal("30 30 0 0 0 0 0 0 0 0 40 0", Row(bar, 2, 12));

        bar.SetValue2(-1);
        Assert.Equal(0.0, bar.Value2);
        Assert.Equal("0 0 0 0 0 0 0 0 0 0 40 0", Row(bar, 2, 12));
    }

    [Fact]
    public void ABarLongerThanItsSurfaceKeepsItsRightBorderUntilTheValueCoversIt()
    {
        var bar = new Bar(6, 5);
        bar.SetColor(10);
        bar.SetScale(1);
        bar.SetMax(9);
        bar.SetValue(3);
        bar.Draw();
        Assert.Equal("10 10 10 0 0 14", Row(bar, 2, 6));
        bar.SetValue(8);
        bar.Draw();
        Assert.Equal("10 10 10 10 10 10", Row(bar, 2, 6));
    }

    [Fact]
    public void NumberTextDrawsDigitsFourApartOffsetToTheColour()
    {
        var number = new NumberText(12, 7);
        number.SetValue(17);
        number.SetColor(16);
        number.Draw();
        Assert.Equal("0 17 0 0 17 17 17 0", Row(number, 0, 8));
        Assert.Equal("17 17 17 0 0 0 17 0", Row(number, 4, 8));

        number.Bordered = true;
        number.SetColor(0);
        number.Draw();
        Assert.Equal("12 9 1 9 9", Row(number, 1, 5));
    }

    [Theory]
    [InlineData(0, "###", "#.#", "#.#", "#.#", "###")]
    [InlineData(1, ".#.", "##.", ".#.", ".#.", "###")]
    [InlineData(2, "###", "..#", "###", "#..", "###")]
    [InlineData(3, "###", "..#", "###", "..#", "###")]
    [InlineData(4, "#.#", "#.#", "###", "..#", "..#")]
    [InlineData(5, "###", "#..", "###", "..#", "###")]
    [InlineData(6, "###", "#..", "###", "#.#", "###")]
    [InlineData(7, "###", "..#", "..#", "..#", "..#")]
    [InlineData(8, "###", "#.#", "###", "#.#", "###")]
    [InlineData(9, "###", "#.#", "###", "..#", "###")]
    public void EveryDigitOfANumberTextHasTheReferencesPixelsPlainAndBordered(int digit, params string[] rows)
    {
        bool Set(int x, int y) => x is >= 0 and < 3 && y is >= 0 and < 5 && rows[y][x] == '#';
        var number = new NumberText(5, 7);
        number.SetValue((uint)digit);
        number.Draw();
        for (var y = 0; y < 7; y++)
            for (var x = 0; x < 5; x++)
                Assert.True((Set(x, y) ? 1 : 0) == number.Buffer!.GetPixel(x, y), $"digit {digit}, pixel ({x}, {y})");

        // The bordered digit is moved by (1, 1): shade 8 beside it, shade 11 at its corners.
        number.Bordered = true;
        number.Draw();
        for (var y = 0; y < 7; y++)
        {
            for (var x = 0; x < 5; x++)
            {
                var expected = Set(x - 1, y - 1) ? 1
                    : Set(x - 2, y - 1) || Set(x, y - 1) || Set(x - 1, y - 2) || Set(x - 1, y) ? 9
                    : Set(x - 2, y - 2) || Set(x, y - 2) || Set(x - 2, y) || Set(x, y) ? 12
                    : 0;
                Assert.True(expected == number.Buffer!.GetPixel(x, y), $"bordered {digit}, pixel ({x}, {y}): {number.Buffer.GetPixel(x, y)}");
            }
        }
    }

    private static Text NewText(int width, int height, TextWrapping wrapping)
    {
        // Language::_rtl is empty in the reference, so every language is drawn left to right.
        var language = RuntimeLanguage.Load(string.Empty, (int)wrapping, "en-US",
            path => [path == "Language/en-US.yml" ? Encoding.UTF8.GetBytes("en-US:\n  A: a\n") : null],
            static _ => false, new Dictionary<string, IReadOnlyDictionary<string, string>>());
        var text = new Text(width, height);
        text.InitText(Big, Small, language);
        return text;
    }

    private static string Processed(Text text) => string.Concat(text.ProcessedText.Select(static c => char.ConvertFromUtf32(c)));

    private static string Row(Surface surface, int y = 0, int? width = null)
    {
        surface.Draw();
        return string.Join(' ', Enumerable.Range(0, width ?? surface.Width).Select(x => surface.Buffer!.GetPixel(x, y)));
    }

    private static RuntimeImage RuntimeImageFrom(int width, int height, byte[] pixels) =>
        RuntimeImage.Decode(RuntimePresentationResourcesTests.Bmp(width, height, pixels));

    private static ScreenContext CreateContext()
    {
        using var fixture = new TemporaryModFixture(Rules);
        RuntimePresentationResourcesTests.Write(fixture, "Language/Fonts.dat", Encoding.UTF8.GetBytes("""
            fonts:
              - id: FONT_BIG
                width: 4
                height: 3
                images:
                  - file: Big.bmp
                    chars: "A."
              - id: FONT_SMALL
                width: 2
                height: 2
                images:
                  - file: Small.bmp
                    chars: "AB?"
            """));
        RuntimePresentationResourcesTests.Write(fixture, "Language/Big.bmp", RuntimePresentationResourcesTests.Bmp(8, 3, [1, 1, 1, 1, 1, 0, 0, 0, 1, 1, 1, 1, 1, 0, 0, 0, 1, 1, 1, 1, 1, 0, 0, 0]));
        RuntimePresentationResourcesTests.Write(fixture, "Language/Small.bmp", RuntimePresentationResourcesTests.Bmp(6, 2, [1, 1, 2, 0, 3, 0, 1, 1, 2, 0, 3, 0]));
        RuntimePresentationResourcesTests.Write(fixture, "Resources/back1.bmp", RuntimePresentationResourcesTests.Bmp(1, 1, [1]));
        RuntimePresentationResourcesTests.Write(fixture, "Resources/back2.bmp", RuntimePresentationResourcesTests.Bmp(1, 1, [2]));
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content.Presentation;
        content.GetFont("FONT_BIG");
        content.GetFont("FONT_SMALL");
        content.GetSurface("BACK01.SCR");
        content.GetSurface("BACK02.SCR");
        return new ScreenContext(content);
    }

    private sealed class TestState(ScreenContext context) : ScreenState(context);
}

/// <summary>The text resources with interface options of their own, for a widget on no screen.</summary>
internal static class WidgetTextExtensions
{
    internal static void InitText(this Surface surface, RuntimeFont big, RuntimeFont small, RuntimeLanguage language) =>
        surface.InitText(big, small, language, new UiOptions());
}
