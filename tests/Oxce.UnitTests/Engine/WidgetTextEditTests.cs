using System.Text;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Core.Graphics;
using Oxce.Rendering;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>Widgets 4 (Phase 8 branch 1 S12): TextEdit.cpp, ProgressBar.cpp and State::redrawText.</summary>
public sealed class WidgetTextEditTests
{
    private long _clock;
    private readonly List<bool> _repeats = [];

    [Fact]
    public void APressFocusesTheEditModallyAndAPressOutsideDropsTheFocus()
    {
        var (state, edit) = NewEdit(20, 4, x: 10, y: 10);
        edit.SetText("AA");
        Assert.False(edit.IsFocused);

        edit.Handle(InterfaceAction.MouseButton(true, 1, 12, 11));
        Assert.True(edit.IsFocused);
        Assert.Same(edit, state.Modal);
        Assert.Equal(2, edit.CaretPosition);
        Assert.Equal([true], _repeats);

        // The screen hands every action to the modal edit; a press outside drops the focus.
        state.Handle(InterfaceAction.MouseButton(true, 1, 0, 0));
        Assert.False(edit.IsFocused);
        Assert.Null(state.Modal);
        Assert.Equal([true, false], _repeats);

        // Focused without the modal, the screen keeps no modal and a press outside still drops the focus.
        edit.SetFocus(true, modal: false);
        Assert.Null(state.Modal);
        edit.Handle(InterfaceAction.MouseButton(true, 3, 0, 0));
        Assert.True(edit.IsFocused);
        edit.SetFocus(true);
        edit.Handle(InterfaceAction.MouseButton(true, 3, 0, 0));
        Assert.False(edit.IsFocused);

        edit.SetFocus(true);
        edit.Release();
        Assert.Null(state.Modal);
        Assert.False(_repeats[^1]);
    }

    [Fact]
    public void TheCaretKeysMoveAndDeleteAndTypedCharactersInsertAtTheCaret()
    {
        var (_, edit) = NewEdit(40, 4);
        var changes = 0;
        edit.OnChange(_ => changes++);
        edit.SetText("AB");
        edit.SetFocus(true);

        Key(edit, TextEdit.KeyLeft);
        Type(edit, 'A');
        Assert.Equal("AAB", edit.Content);
        Assert.Equal(2, edit.CaretPosition);
        Key(edit, TextEdit.KeyHome);
        Key(edit, TextEdit.KeyLeft);
        Assert.Equal(0, edit.CaretPosition);
        Key(edit, TextEdit.KeyDelete);
        Assert.Equal("AB", edit.Content);
        Key(edit, TextEdit.KeyBackspace);
        Assert.Equal("AB", edit.Content);
        Key(edit, TextEdit.KeyEnd);
        Key(edit, TextEdit.KeyRight);
        Assert.Equal(2, edit.CaretPosition);
        Key(edit, TextEdit.KeyBackspace);
        Assert.Equal("A", edit.Content);
        Key(edit, TextEdit.KeyDelete);
        Assert.Equal("A", edit.Content);
        Assert.Equal(10, changes);
    }

    [Fact]
    public void ACharacterThatWouldPassTheWidthIsNotTyped()
    {
        var a = WidgetsTests.Small.GetCharSize('A').Width;
        var (_, edit) = NewEdit(a * 2, 4);
        edit.SetFocus(true);
        Type(edit, 'A');
        Type(edit, 'A');
        Assert.Equal("AA", edit.Content);
        Type(edit, 'A');
        Assert.Equal("AA", edit.Content);
    }

    [Fact]
    public void TheConstraintsAcceptDigitsSignsAndPrintableCharacters()
    {
        var (_, edit) = NewEdit(60, 4);
        edit.SetFocus(true);
        Type(edit, '\u0001');
        Type(edit, 0x7F);
        Type(edit, 0x9F);
        Assert.Equal(string.Empty, edit.Content);
        Type(edit, ' ');
        Type(edit, '~');
        Type(edit, 0xA0);
        Assert.Equal(" ~ ", edit.Content);

        edit.SetText(string.Empty);
        edit.Constraint = TextEditConstraint.NumericPositive;
        Type(edit, '-');
        Type(edit, 'A');
        Type(edit, '7');
        Assert.Equal("7", edit.Content);

        edit.Constraint = TextEditConstraint.Numeric;
        Type(edit, '-');
        Key(edit, TextEdit.KeyHome);
        Type(edit, '-');
        Assert.Equal("-7", edit.Content);
        // At the start a digit is refused too while the value begins with a sign, and so is a second sign.
        Key(edit, TextEdit.KeyHome);
        Type(edit, '1');
        Type(edit, '+');
        Assert.Equal("-7", edit.Content);
        Key(edit, TextEdit.KeyEnd);
        Type(edit, '+');
        Type(edit, '3');
        Assert.Equal("-73", edit.Content);
    }

    [Fact]
    public void EnterLeavesAnEditWithAValueOrAnEnterHandlerAndEscapeClearsFirst()
    {
        var (_, edit) = NewEdit(40, 4);
        edit.SetFocus(true);
        Key(edit, TextEdit.KeyReturn);
        Assert.True(edit.IsFocused);
        Type(edit, 'A');
        Key(edit, TextEdit.KeyKeypadEnter);
        Assert.False(edit.IsFocused);
        Assert.Equal("A", edit.Content);

        var entered = new List<string>();
        edit.OnEnter(_ => entered.Add(edit.Content));
        edit.SetFocus(true);
        Key(edit, TextEdit.KeyEscape);
        Assert.False(edit.IsFocused);
        Assert.Equal([string.Empty], entered);

        // Without an enter handler, Escape on a value clears it and stays.
        edit.OnEnter(null);
        edit.SetText("A");
        edit.SetFocus(true);
        Key(edit, TextEdit.KeyEscape);
        Assert.True(edit.IsFocused);
        Assert.Equal(string.Empty, edit.Content);
    }

    [Fact]
    public void WithTheKeyboardOffTheArrowKeysPickAndAddCharacters()
    {
        var (state, edit) = NewEdit(40, 4);
        state.Context.KeyboardOn = false;
        edit.SetFocus(true);
        Key(edit, TextEdit.KeyRight);
        Assert.Equal("A", edit.Content);
        Key(edit, TextEdit.KeyUp);
        Assert.Equal('B', edit.PickedCharacter);
        Key(edit, TextEdit.KeyRight);
        Assert.Equal("AB", edit.Content);
        Key(edit, TextEdit.KeyLeft);
        Assert.Equal("A", edit.Content);
        // Typed characters, Home and Backspace do nothing here.
        Type(edit, 'A');
        Key(edit, TextEdit.KeyBackspace);
        Assert.Equal("A", edit.Content);
        for (var i = 0; i < '~' - 'B' + 1; i++) Key(edit, TextEdit.KeyUp);
        Assert.Equal(' ', edit.PickedCharacter);
        Key(edit, TextEdit.KeyDown);
        Assert.Equal('~', edit.PickedCharacter);

        // The picked character is drawn after the value while the caret blinks on.
        edit.SetText("A");
        edit.Draw();
        Assert.Equal("A~", edit.Label.Content);
        edit.Blink();
        edit.Draw();
        Assert.Equal("A", edit.Label.Content);
    }

    [Fact]
    public void APressOnAFocusedEditPutsTheCaretByTheCharactersHalves()
    {
        var a = WidgetsTests.Small.GetCharSize('A').Width;
        Assert.Equal(2, a);
        var (_, edit) = NewEdit(40, 4, x: 10);
        edit.SetText("AAA");
        edit.SetFocus(true);
        Assert.Equal(3, edit.CaretPosition);
        Press(edit, 10);
        Assert.Equal(0, edit.CaretPosition);
        Press(edit, 11);
        Assert.Equal(0, edit.CaretPosition);
        Press(edit, 11.5);
        Assert.Equal(1, edit.CaretPosition);
        Press(edit, 13);
        Assert.Equal(1, edit.CaretPosition);
        Press(edit, 14);
        Assert.Equal(2, edit.CaretPosition);
        Press(edit, 30);
        Assert.Equal(3, edit.CaretPosition);
        // Another button leaves the caret.
        edit.Handle(InterfaceAction.MouseButton(true, 3, 10, 1));
        Assert.Equal(3, edit.CaretPosition);
    }

    [Fact]
    public void TheEditDrawsTheBackgroundForAnEnterHandlerAndTheBlinkingCaret()
    {
        var (_, edit) = NewEdit(10, 2);
        edit.SetColor(7);
        edit.SetText("A");
        edit.Draw();
        Assert.Equal("8 8 0 0 0 0 0 0 0 0", Row(edit, 0));

        edit.OnEnter(static _ => { });
        edit.Draw();
        Assert.Equal("8 8 7 7 7 7 7 7 7 7", Row(edit, 0));
        edit.DrawBackground = false;

        // The text's colour shifts the glyphs (A's 1 to 8); the caret ('|' draws as '?', a column of 3, so 10) after the A, blinking every 100 ms on the screen's clock.
        edit.SetFocus(true);
        edit.Draw();
        Assert.Equal("8 8 10 0 0 0 0 0 0 0", Row(edit, 0));
        _clock = 99;
        edit.Think();
        Assert.True(edit.CaretShown);
        _clock = 100;
        edit.Think();
        Assert.False(edit.CaretShown);
        Assert.True(edit.NeedsRedraw);
        edit.Draw();
        Assert.Equal("8 8 0 0 0 0 0 0 0 0", Row(edit, 0));

        edit.Blink();
        Key(edit, TextEdit.KeyHome);
        edit.SetAlign(TextHorizontalAlign.Right);
        edit.Draw();
        // Text draws right-aligned lines one pixel further left than the caret counts (Text.cpp's width - 1).
        Assert.Equal("0 0 0 0 0 0 0 8 10 0", Row(edit, 0));
        edit.SetAlign(TextHorizontalAlign.Center);
        edit.Draw();
        Assert.Equal("0 0 0 0 10 8 0 0 0 0", Row(edit, 0));
    }

    [Fact]
    public void TheCaretFollowsTheVerticalAlignment()
    {
        var (_, edit) = NewEdit(4, 5);
        edit.SetFocus(true);
        edit.SetVerticalAlign(TextVerticalAlign.Middle);
        edit.Draw();
        Assert.Equal(2, edit.Caret.Y);
        edit.SetVerticalAlign(TextVerticalAlign.Bottom);
        edit.Draw();
        Assert.Equal(3, edit.Caret.Y);
    }

    [Fact]
    public void MeasuringBeforeTheFontsIsRefused()
    {
        var state = new TestState(new ScreenContext(WidgetsTests.SharedContext.Value.Content));
        var edit = new TextEdit(state, 10, 2);
        edit.SetFocus(true);
        Assert.Throws<InvalidOperationException>(() => Type(edit, 'A'));
    }

    [Fact]
    public void AnEmptyFocusedEditDrawsAndTakesAPressWithoutTheFonts()
    {
        var state = new TestState(new ScreenContext(WidgetsTests.SharedContext.Value.Content));
        var edit = new TextEdit(state, 10, 2);
        edit.SetFocus(true);
        edit.Draw();
        edit.Handle(InterfaceAction.MouseButton(true, 1, 1, 1));
        Assert.Equal(0, edit.CaretPosition);

        // With characters before the caret, the draw and the press measure them and are refused.
        edit.SetText("A");
        Assert.Throws<InvalidOperationException>(edit.Draw);
        edit.Handle(InterfaceAction.MouseButton(false, 1, 1, 1));
        Assert.Throws<InvalidOperationException>(() => edit.Handle(InterfaceAction.MouseButton(true, 1, 5, 1)));
    }

    [Fact]
    public void CharactersThatAreNotUnicodeScalarValuesAreRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => InterfaceAction.KeyboardKey(true, 0, unicode: 0xD800));
        Assert.Throws<ArgumentOutOfRangeException>(() => InterfaceAction.KeyboardKey(true, 0, unicode: 0x110000));
        var (_, edit) = NewEdit(40, 4);
        Assert.Throws<ArgumentException>(() => edit.SetText("\uD800"));
        edit.SetText("\U0001F600A");
        Assert.Equal("\U0001F600A", edit.Content);
    }

    [Fact]
    public void TheSettersReachTheTextAndTheCaretAsTheReferenceDoes()
    {
        var (_, edit) = NewEdit(10, 3);
        edit.SetColor(4);
        edit.SetSecondaryColor(9);
        Assert.Equal(4, edit.Color);
        Assert.Equal(4, edit.Caret.Color);
        Assert.Equal(9, edit.SecondaryColor);
        Assert.Equal(9, edit.Label.SecondaryColor);
        Assert.NotEqual(9, edit.Caret.SecondaryColor);

        // The fixture's big font maps neither '|' nor '?', so the caret going big after the text is what throws.
        Assert.Throws<InvalidOperationException>(edit.SetBig);
        Assert.Same(WidgetsTests.Big, edit.Label.Font);
        Assert.Same(WidgetsTests.Big, edit.Caret.Font);
        edit.SetSmall();
        Assert.Same(WidgetsTests.Small, edit.Label.Font);
        Assert.Same(WidgetsTests.Small, edit.Caret.Font);
        edit.SetWordWrap(true);
        Assert.True(edit.Label.WordWrap);

        var palette = new IndexedPalette(new Rgba32[256]);
        edit.SetPalette(palette);
        Assert.Same(palette, edit.Palette);
        Assert.Same(palette, edit.Label.Palette);
        Assert.Same(palette, edit.Caret.Palette);

        // High contrast changes both drawings.
        edit.SetText("A");
        edit.SetFocus(true);
        edit.Draw();
        var plain = Row(edit, 0);
        edit.SetInvert(true);
        edit.Draw();
        var inverted = Row(edit, 0);
        Assert.NotEqual(plain.Split(' ')[0], inverted.Split(' ')[0]);
        edit.SetInvert(false);

        // The caret's '?' glyph is all 3, the inversion's middle; drawn as an A (pixels 1), its inversion shows.
        edit.Caret.SetText("A");
        edit.Draw();
        var caretPlain = Row(edit, 0).Split(' ')[2];
        edit.SetInvert(true);
        edit.Draw();
        Assert.NotEqual(caretPlain, Row(edit, 0).Split(' ')[2]);
        edit.SetInvert(false);
        edit.Caret.SetText("|");
        edit.SetHighContrast(true);
        edit.Draw();
        var contrast = Row(edit, 0);
        Assert.NotEqual(plain.Split(' ')[0], contrast.Split(' ')[0]);
        Assert.NotEqual(plain.Split(' ')[2], contrast.Split(' ')[2]);
    }

    [Fact]
    public void TheEnterHandlerRunsAfterTheChangeHandler()
    {
        var (_, edit) = NewEdit(40, 4);
        var calls = new List<string>();
        edit.OnChange(_ => calls.Add("change"));
        edit.OnEnter(_ => calls.Add("enter"));
        edit.SetFocus(true);
        Key(edit, TextEdit.KeyReturn);
        Assert.Equal(["change", "enter"], calls);
    }

    [Fact]
    public void WithTheKeyboardOffThePickedCharacterIsAddedOnlyWithinTheWidthAndDrawnOnlyWhileFocused()
    {
        var a = WidgetsTests.Small.GetCharSize('A').Width;
        var (state, edit) = NewEdit(a * 2, 4);
        state.Context.KeyboardOn = false;
        edit.SetFocus(true);
        Key(edit, TextEdit.KeyRight);
        Key(edit, TextEdit.KeyRight);
        Key(edit, TextEdit.KeyRight);
        Assert.Equal("AA", edit.Content);

        edit.SetFocus(false);
        edit.Blink();
        Assert.True(edit.CaretShown);
        edit.Draw();
        Assert.Equal("AA", edit.Label.Content);
    }

    [Fact]
    public void TheProgressBarDrawsItsBorderAndAFillByItsValue()
    {
        var bar = new ProgressBar(12, 3);
        bar.SetColor(5);
        bar.SetValue(50);
        bar.Draw();
        Assert.Equal("1 1 1 1 1 1 1 1 1 1 1 1", Row(bar, 0));
        Assert.Equal("1 5 5 5 5 5 0 0 0 0 0 1", Row(bar, 1));

        bar.SetBorderColor(0);
        bar.SetValue(-3);
        Assert.Equal(0, bar.Value);
        bar.Draw();
        Assert.Equal("9 0 0 0 0 0 0 0 0 0 0 9", Row(bar, 1));

        bar.SetValue(250);
        bar.Draw();
        Assert.Equal("9 5 5 5 5 5 5 5 5 5 5 5", Row(bar, 1));

        // Under 2 pixels the inner sizes wrap as Uint16; inside a 1-pixel bar every inner rectangle is clipped either way.
        var thin = new ProgressBar(1, 3);
        thin.SetValue(100);
        thin.Draw();
        Assert.Equal("1", Row(thin, 0));
        Assert.Equal("1", Row(thin, 1));
    }

    [Fact]
    public void TheBorderColourDoesNotInvalidateTheBar()
    {
        var bar = new ProgressBar(4, 3);
        bar.Draw();
        bar.SetBorderColor(3);
        Assert.False(bar.NeedsRedraw);
        bar.SetColor(3);
        Assert.True(bar.NeedsRedraw);
    }

    [Fact]
    public void RedrawTextDrawsTheTextWidgetsOnly()
    {
        var state = new TestState(new ScreenContext(WidgetsTests.SharedContext.Value.Content));
        var edit = new TextEdit(state, 4, 2);
        var text = new Text(4, 2);
        var bar = new ProgressBar(4, 3);
        var language = RuntimeLanguage.Load(string.Empty, (int)TextWrapping.Words, "en-US",
            path => [path == "Language/en-US.yml" ? Encoding.UTF8.GetBytes("en-US:\n  A: a\n") : null],
            static _ => false, new Dictionary<string, IReadOnlyDictionary<string, string>>());
        edit.InitText(WidgetsTests.Big, WidgetsTests.Small, language);
        text.InitText(WidgetsTests.Big, WidgetsTests.Small, language);
        state.Add(edit);
        state.Add(text);
        state.Add(bar);
        var button = new TextButton(4, 2);
        var list = new TextList(4, 2);
        button.InitText(WidgetsTests.Big, WidgetsTests.Small, language);
        list.InitText(WidgetsTests.Big, WidgetsTests.Small, language);
        state.Add(button);
        state.Add(list);
        foreach (var surface in state.Surfaces) surface.Invalidate();
        state.RedrawText();
        Assert.False(edit.NeedsRedraw);
        Assert.False(text.NeedsRedraw);
        Assert.False(button.NeedsRedraw);
        Assert.False(list.NeedsRedraw);
        Assert.True(bar.NeedsRedraw);
    }

    [Fact]
    public void AKeyActionCarriesItsCharacter()
    {
        Assert.Equal(0x1F600, InterfaceAction.KeyboardKey(true, 0, unicode: 0x1F600).Unicode);
        Assert.Equal(0, InterfaceAction.KeyboardKey(true, 0).Unicode);
    }

    private (TestState State, TextEdit Edit) NewEdit(int width, int height, int x = 0, int y = 0)
    {
        var context = new ScreenContext(WidgetsTests.SharedContext.Value.Content) { Clock = () => _clock, KeyRepeat = _repeats.Add };
        var state = new TestState(context);
        var language = RuntimeLanguage.Load(string.Empty, (int)TextWrapping.Words, "en-US",
            path => [path == "Language/en-US.yml" ? Encoding.UTF8.GetBytes("en-US:\n  A: a\n") : null],
            static _ => false, new Dictionary<string, IReadOnlyDictionary<string, string>>());
        var edit = new TextEdit(state, width, height, x, y);
        edit.InitText(WidgetsTests.Big, WidgetsTests.Small, language);
        edit.SetSmall();
        return (state, edit);
    }

    private static void Key(TextEdit edit, int key) => edit.Handle(InterfaceAction.KeyboardKey(true, key));

    private static void Type(TextEdit edit, int character) => edit.Handle(InterfaceAction.KeyboardKey(true, 0, unicode: character));

    private static void Press(TextEdit edit, double x)
    {
        edit.Handle(InterfaceAction.MouseButton(true, 1, x, edit.Y + 1));
        edit.Handle(InterfaceAction.MouseButton(false, 1, x, edit.Y + 1));
    }

    private static string Row(Surface surface, int y) =>
        string.Join(' ', Enumerable.Range(0, surface.Width).Select(x => surface.Buffer!.GetPixel(x, y)));

    private sealed class TestState(ScreenContext context) : ScreenState(context);
}
