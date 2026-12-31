using System.Text;
using Oxce.Core.Graphics;
using Oxce.Engine.Audio;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.FixtureSupport;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Oxce.TestSupport;
using Oxce.UnitTests.Mods;
using Oxce.UnitTests.Resources;
using Oxce.Core.Options;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The surface tree and the screen base (Phase 8 branch 1 S8): Surface.cpp, InteractiveSurface.cpp and State.cpp.</summary>
public sealed class ScreenStateTests
{
    private const string Rules = """
        fontName: Fonts.dat
        interfaces:
          - type: base
            palette: PAL_BASESCAPE
            elements:
              - id: palette
                color: 2
                color2: 3
          - type: child
            parent: base
            elements:
              - id: button
                pos: [10, 20]
                size: [30, 8]
                color: 260
                color2: 6
                border: 7
                TFTDMode: true
              - id: half
                pos: [10, 20]
          - type: own
            palette: PAL_GRAPHS
            elements:
              - id: palette
                color: 17
          - type: wide
            palette: PAL_UFOPAEDIA
            elements:
              - id: palette
                color: 8
          - type: orphan
            parent: missing
          - type: mainMenu
            elements:
              - id: battlescapeTheme
                border: 4
          - type: themed
            altBackgroundImage: ALT.SCR
          - type: plain
          - type: nulled
            parent: STR_NULL
            palette: PAL_GRAPHS
        """;

    [Theory]
    // The state's own sound first, then its interface's, and else the windows' popup sound.
    [InlineData("loud", 6, 6)]
    [InlineData("loud", null, 5)]
    [InlineData("plain", 6, 6)]
    [InlineData("plain", null, null)]
    // Mod::NO_SOUND, as a pointer to none: the interface's sound is heard, if it has one.
    [InlineData("loud", -1, 5)]
    [InlineData("plain", -1, null)]
    public void AStateOpensWithItsOwnSoundOnceAndItsWindowsWithoutTheirs(string category, int? custom, int? sound)
    {
        var device = new RecordingAudioDevice();
        using var audio = new AudioService(() => device);
        var (clock, popups) = (0L, 0);
        var context = Context("  - type: loud\n    sound: 5\n");
        (context.Audio, context.WindowPopupSound, context.Clock) = (audio, () => popups++, () => clock);
        var state = new SoundState(context, category, custom);
        for (var round = 0; round < 3; round++)
        {
            state.Init();
            clock += 10;
            state.Window.Think();
        }
        Assert.Equal(sound is null ? 1 : 0, popups);
        Assert.Equal(sound is null ? [] : [("GEO.CAT", sound.Value, AudioBus.Effects)], audio.Cues.Select(static cue => (cue.Set, cue.Index, cue.Bus!.Value)));

        // Without a service the windows are as silent.
        (context.Audio, popups) = (null, 0);
        state = new SoundState(context, category, custom);
        state.Init();
        clock += 10;
        state.Window.Think();
        Assert.Equal(sound is null ? 1 : 0, popups);
    }

    [Fact]
    public void AStatePlaysItsInterfacesMusicEachTimeItIsOnTop()
    {
        using var audio = new AudioService(static () => null);
        var context = Context("  - type: loud\n    sound: 5\n    music: GMHARNESS\n");
        context.Audio = audio;
        var state = new SoundState(context, "loud", null);
        Assert.Empty(audio.Cues);
        state.Init();
        audio.PlayMusic("GMOTHER");
        new SoundState(context, "plain", null).Init();
        state.Init();
        Assert.Equal(["GMHARNESS", "GMOTHER", "GMHARNESS"], audio.Cues.Where(static cue => cue.Bus == AudioBus.Music).Select(static cue => cue.Set));
    }

    [Theory]
    [InlineData("loud", true)]
    [InlineData("loud", false)]
    [InlineData("plain", true)]
    [InlineData("plain", false)]
    public void ASoundOfAStateThatClosedBeforeItWasLoadedIsNotHeard(string category, bool closes)
    {
        using var game = new SoundLibraryTests.Game();
        game.Write("SOUND/SOUND2.CAT", SoundLibraryTests.Cat([.. Enumerable.Range(0, 6).Select(static sample => SoundLibraryTests.Raw((byte)sample))]));
        game.Write("SOUND/SOUND1.CAT", SoundLibraryTests.Cat(SoundLibraryTests.Raw(60)));
        var device = new RecordingAudioDevice();
        var loads = new HeldLoads();
        using var audio = new AudioService(() => device, loads: loads);
        audio.SetContent(game.Library(), new RuntimeInterfaceSounds { WindowPopup = [2] });
        var clock = 0u;
        var app = new ScreenApp(UserOptions.Defaults, () => clock);
        app.UseAudio(audio);
        var context = Context("  - type: loud\n    sound: 5\n");
        (context.Audio, context.Screens, context.WindowPopupSound, context.Clock) = (audio, app.Compositor, app.Context.WindowPopupSound, () => clock);
        app.Compositor.Push(new SoundState(context, category, null));
        app.Compositor.BeginCycle();
        clock += 10;
        app.Compositor.Think();
        if (closes) app.Compositor.Pop();
        AudioServiceTests.Settle(audio, loads);
        Assert.Equal((category == "loud" ? 5 : 2, closes ? AudioCueOutcome.Dropped : AudioCueOutcome.Played), (Assert.Single(audio.Cues).Index, audio.Cues[0].Outcome));
    }

    [Fact]
    public void SurfaceResizeKeepsTheOverlapAndBlitsNonZeroPixelsAtItsPosition()
    {
        var surface = new Surface(2, 2, 1, 1);
        surface.Buffer!.SetPixel(0, 0, 5);
        surface.Buffer.SetPixel(1, 1, 6);
        surface.SetWidth(3);
        Assert.Equal((3, 2, (byte)5, (byte)6, (byte)0), (surface.Width, surface.Height, surface.Buffer!.GetPixel(0, 0), surface.Buffer.GetPixel(1, 1), surface.Buffer.GetPixel(2, 0)));
        Assert.True(surface.NeedsRedraw);

        var target = new IndexedSurface(4, 4);
        target.Clear(9);
        surface.Invalidate(false);
        surface.Blit(target);
        Assert.Equal(((byte)5, (byte)9, (byte)6), (target.GetPixel(1, 1), target.GetPixel(2, 1), target.GetPixel(2, 2)));

        surface.Invalidate();
        surface.Blit(target);
        Assert.False(surface.NeedsRedraw);
        Assert.Equal(0, surface.Buffer.GetPixel(0, 0));

        surface.Buffer.SetPixel(0, 0, 3);
        surface.Hidden = true;
        surface.Blit(target);
        surface.Hidden = false;
        surface.SetVisible(false);
        surface.Blit(target);
        Assert.Equal(5, target.GetPixel(1, 1));
    }

    [Fact]
    public void ASurfaceWithoutAreaDrawsNothingAndCopyTakesTheOverlapByPosition()
    {
        var empty = new Surface(0, 5);
        empty.Draw();
        empty.Blit(new IndexedSurface(2, 2));
        Assert.Null(empty.Buffer);
        empty.SetWidth(2);
        Assert.NotNull(empty.Buffer);

        var source = new Surface(4, 1, 10, 0);
        for (var x = 0; x < 4; x++) source.Buffer!.SetPixel(x, 0, (byte)(x + 1));
        source.Buffer!.SetPixel(2, 0, 0);
        var copy = new Surface(3, 1, 11, 0);
        copy.Buffer!.Clear(9);
        copy.Copy(source);
        Assert.Equal(new byte[] { 2, 0, 4 }, copy.Buffer.Pixels.ToArray());
    }

    [Fact]
    public void AClickIsAPressAndAReleaseOverTheSurfaceWithAnyButtonHandlersFirst()
    {
        var surface = new InteractiveSurface(10, 10, 5, 5);
        var calls = new List<string>();
        surface.OnMousePress(a => calls.Add($"press-any {a.Button}"));
        surface.OnMousePress(a => calls.Add($"press-left {a.RelativeXMouse},{a.RelativeYMouse}"), 1);
        surface.OnMouseRelease(_ => calls.Add("release"));
        surface.OnMouseClick(_ => calls.Add("click"));
        surface.OnMouseClick(_ => calls.Add("right"), 3);
        surface.OnMouseIn(_ => calls.Add("in"));
        surface.OnMouseOut(_ => calls.Add("out"));
        surface.OnMouseOver(a => calls.Add($"over {a.Kind}"));

        surface.Handle(InterfaceAction.MouseButton(true, 1, 7, 8));
        surface.Handle(InterfaceAction.MouseButton(false, 1, 7, 8));
        Assert.Equal(["in", "over MouseButtonDown", "press-any 1", "press-left 2,3", "over MouseButtonUp", "release", "click"], calls);

        calls.Clear();
        surface.Handle(InterfaceAction.MouseButton(true, 3, 7, 8));
        surface.Handle(InterfaceAction.MouseButton(false, 3, 15, 8));
        Assert.Equal(["over MouseButtonDown", "press-any 3", "out", "release"], calls);

        calls.Clear();
        surface.Handle(InterfaceAction.MouseButton(false, 1, 7, 8));
        surface.Handle(InterfaceAction.MouseButton(true, 1, 4, 8));
        Assert.Equal(["in", "over MouseButtonUp", "out"], calls);

        calls.Clear();
        surface.Handle(InterfaceAction.MouseMotion(30, 30));
        surface.Handle(InterfaceAction.MouseMotion(6, 6));
        surface.Handle(InterfaceAction.MouseMotion(7, 6));
        Assert.Equal(["in", "over MouseMotion", "over MouseMotion"], calls);
    }

    [Fact]
    public void AButtonIsHandledByAnAnyButtonHandlerOrItsOwn()
    {
        var surface = new HandledSurface();
        Assert.False(surface.Handled(0));
        surface.OnMouseClick(_ => { }, 3);
        Assert.Equal((false, false, true), (surface.Handled(0), surface.Handled(1), surface.Handled(3)));
        surface.OnMouseClick(null, 3);
        surface.OnMouseRelease(_ => { }, 2);
        Assert.Equal((false, true), (surface.Handled(1), surface.Handled(2)));
        surface.OnMousePress(_ => { });
        Assert.Equal((true, true), (surface.Handled(0), surface.Handled(5)));
        surface.OnMousePress(null);
        surface.OnMouseRelease(_ => { });
        Assert.True(surface.Handled(0));
        surface.OnMouseRelease(null);
        surface.OnMouseClick(_ => { }, 0);
        Assert.True(surface.Handled(4));
        surface.OnMouseClick(null, 0);
        surface.OnMousePress(_ => { }, 1);
        Assert.Equal((false, true), (surface.Handled(0), surface.Handled(1)));
    }

    [Fact]
    public void HidingAPressedSurfaceUnpressesItAndHiddenSurfacesTakeNoActions()
    {
        var surface = new InteractiveSurface(10, 10);
        var calls = new List<string>();
        surface.OnMouseRelease(a => calls.Add($"release {a.Button} {a.IsMouseAction}"));
        surface.OnMouseClick(_ => calls.Add("click"));
        surface.Handle(InterfaceAction.MouseButton(true, 3, 1, 1));
        surface.SetVisible(false);
        surface.Handle(InterfaceAction.MouseButton(false, 3, 1, 1));
        surface.SetVisible(true);
        surface.Handle(InterfaceAction.MouseButton(false, 3, 1, 1));
        Assert.Equal(["release 1 False"], calls);
    }

    [Fact]
    public void KeyHandlersNeedFocusAndAKeyOfItsOwnIgnoresControlAltAndShift()
    {
        const int keyA = 97;
        var surface = new InteractiveSurface(1, 1);
        var calls = new List<string>();
        surface.OnKeyboardPress(a => calls.Add($"any {a.Key}"));
        surface.OnKeyboardPress(_ => calls.Add("a"), keyA);
        surface.OnKeyboardPress(_ => calls.Add("unknown"), 0);
        surface.OnKeyboardRelease(_ => calls.Add("up"), keyA);

        surface.Handle(InterfaceAction.KeyboardKey(true, keyA));
        surface.Handle(InterfaceAction.KeyboardKey(true, keyA, InputKeyModifiers.LeftShift));
        surface.Handle(InterfaceAction.KeyboardKey(true, 0));
        surface.Handle(InterfaceAction.KeyboardKey(true, keyA, InputKeyModifiers.NumLock));
        surface.Handle(InterfaceAction.KeyboardKey(false, keyA));
        surface.SetFocus(false);
        surface.Handle(InterfaceAction.KeyboardKey(true, keyA));
        Assert.Equal(["any 97", "a", "any 97", "any 0", "any 97", "a", "up"], calls);

        surface.OnKeyboardPress(null);
        surface.SetFocus(true);
        surface.Handle(InterfaceAction.KeyboardKey(true, keyA));
        Assert.Equal("a", calls[^1]);
        Assert.Equal(8, calls.Count);
    }

    [Fact]
    public void AListButtonPressesWithTheHeldButtonsAsThePointerMovesOverAndReleasesThemAll()
    {
        var surface = new InteractiveSurface(10, 10);
        surface.SetListButton();
        var calls = new List<string>();
        surface.OnMousePress(a => calls.Add($"press {a.Button}"));
        surface.OnMouseRelease(a => calls.Add($"release {a.Button}"));

        surface.Handle(InterfaceAction.MouseMotion(2, 2, InterfaceAction.ButtonMask(1) | InterfaceAction.ButtonMask(3)));
        Assert.Equal(["press 1", "press 3"], calls);
        calls.Clear();
        surface.Handle(InterfaceAction.MouseMotion(20, 2));
        Assert.Equal(["release 1", "release 2", "release 3", "release 4", "release 5", "release 6", "release 7"], calls);
    }

    [Fact]
    public void AddWithAnElementPlacesTheSurfaceOnItsParentAndSetsItsColours()
    {
        var state = new TestState(Context());
        var window = new Surface(320, 200, 4, 6);
        var button = new RecordingSurface(1, 1, 0, 0);
        var loose = new RecordingSurface(5, 5, 1, 2);
        var half = new RecordingSurface(5, 5, 1, 2);
        var unknown = new RecordingSurface(5, 5, 1, 2);
        state.Add(window);
        state.Add(button, "button", "child", window);
        state.Add(loose, "button", "child");
        state.Add(half, "half", "child", window);
        state.Add(unknown, "button", "nothing", window);

        Assert.Equal((14, 26, 30, 8), (button.X, button.Y, button.Width, button.Height));
        Assert.Equal(["color 4", "color2 6", "border 7"], button.Calls);
        Assert.True(button.TftdMode);
        Assert.Equal((1, 2, 5, 5), (loose.X, loose.Y, loose.Width, loose.Height));
        Assert.Equal(button.Calls, loose.Calls);
        Assert.Equal((14, 26, 5, 5), (half.X, half.Y, half.Width, half.Height));
        Assert.Empty(unknown.Calls);
        Assert.Equal([window, button, loose, half, unknown], state.Surfaces);
        Assert.Same(state.Palette, button.Palette);
    }

    [Fact]
    public void SetInterfaceTakesTheParentsPaletteAndBackgroundBlockAndTheCursorColourOfThePalette()
    {
        var context = Context();
        var content = context.Content;
        var backgrounds = content.GetPalette(RuntimePalettes.BackgroundPalettes).Colors;
        var state = new TestState(context);
        Assert.Equal(default, state.Palette[5]);

        state.SetInterface("child");
        Assert.Same(content.GetInterface("base"), state.InterfaceParent);
        Assert.Equal(content.GetPalette("PAL_BASESCAPE").Colors[5], state.Palette[5]);
        Assert.Equal(backgrounds[32], state.Palette[224]);
        Assert.Equal(backgrounds[47], state.Palette[239]);
        Assert.Equal(content.GetPalette("PAL_BASESCAPE").Colors[240], state.Palette[240]);
        Assert.Equal(252, state.CursorColor);

        state.SetInterface("child", alterPalette: true);
        Assert.Equal(backgrounds[48], state.Palette[224]);

        // Palette::blockOffset takes the block as a byte and returns a byte: block 17 is block 1.
        state.SetInterface("own");
        Assert.Equal(backgrounds[16], state.Palette[224]);
        Assert.Equal(content.GetPalette("PAL_GRAPHS").Colors[5], state.Palette[5]);

        state.SetInterface(string.Empty, battleDepth: 0);
        Assert.Equal(content.GetPalette("PAL_BATTLESCAPE").Colors[5], state.Palette[5]);
        Assert.Equal(144, state.CursorColor);

        state.SetInterface(string.Empty);
        Assert.Null(state.Interface);
        Assert.Equal(content.GetPalette("PAL_GEOSCAPE").Colors[224], state.Palette[224]);

        Assert.Equal("Interface missing not found", Assert.Throws<InvalidOperationException>(() => state.SetInterface("orphan")).Message);
        Assert.Equal("Interface absent not found", Assert.Throws<InvalidOperationException>(() => state.SetInterface("absent")).Message);
        Assert.Equal(Assert.Throws<InvalidOperationException>(() => content.GetPalette("PAL_BATTLESCAPE_2")).Message,
            Assert.Throws<InvalidOperationException>(() => state.SetInterface(string.Empty, battleDepth: 2)).Message);
        Assert.Equal("Background palette block 8 is outside 'BACKPALS.DAT' of 128 colours.",
            Assert.Throws<InvalidOperationException>(() => state.SetInterface("wide")).Message);
        Assert.Equal("Palette 'BACKPALS.DAT' has 128 colours, not 256.",
            Assert.Throws<InvalidOperationException>(() => state.SetStandardPalette("BACKPALS.DAT")).Message);
    }

    [Theory]
    [InlineData("PAL_GEOSCAPE", 11)]
    [InlineData("PAL_BASESCAPE", 12)]
    [InlineData("PAL_UFOPAEDIA", 13)]
    [InlineData("PAL_GRAPHS", 14)]
    [InlineData("PAL_BATTLESCAPE", 15)]
    public void EachStandardPaletteTakesItsOwnCursorColour(string palette, int cursor)
    {
        // The defaults of the first four are all 252, so the rules give each its own.
        var state = new TestState(Context("constants: {geoscapeCursor: 11, basescapeCursor: 12, ufopaediaCursor: 13, graphsCursor: 14, battlescapeCursor: 15}\n"));
        state.SetStandardPalette(palette);
        Assert.Equal(cursor, state.CursorColor);
    }

    [Fact]
    public void AStatesOwnCallOfInitGivesTheCursorItsNewPaletteAndColour()
    {
        // State::init itself sets the cursor, and the reference's screens call their own init while on top (SoldierInfoState, InventoryState).
        var context = Context();
        var compositor = new ScreenCompositor(context);
        var state = new TestState(context);
        state.SetStandardPalette("PAL_GEOSCAPE");
        compositor.Push(state);
        compositor.BeginCycle();
        Assert.Equal(252, compositor.Cursor.Color);
        state.SetStandardPalette("PAL_BATTLESCAPE");
        Assert.Equal(252, compositor.Cursor.Color);
        state.Init();
        Assert.Equal(144, compositor.Cursor.Color);
        Assert.Equal(144, compositor.Cursor.Buffer!.GetPixel(0, 0));
        Assert.Same(state.Palette, compositor.Cursor.Palette);
    }

    [Fact]
    public void AnEmptyOrStrNullNameIsNoRuleAndAnInterfaceWithoutAParentKeepsTheLastParent()
    {
        var context = Context();
        var content = context.Content;
        var state = new TestState(context);
        state.SetInterface("child");
        state.SetInterface("STR_NULL");
        Assert.Null(state.Interface);
        Assert.Same(content.GetInterface("base"), state.InterfaceParent);
        Assert.Equal(content.GetPalette("PAL_GEOSCAPE").Colors[5], state.Palette[5]);

        state.SetInterface("nulled");
        Assert.Null(state.InterfaceParent);
        Assert.Equal(content.GetPalette("PAL_GRAPHS").Colors[5], state.Palette[5]);

        var surface = new RecordingSurface(1, 1, 0, 0);
        state.Add(surface, "button", "STR_NULL", new Surface(1, 1));
        Assert.Empty(surface.Calls);
    }

    [Fact]
    public void ANewStateStartsWithTheCursorsColourAndInitGivesTheCursorItsOwn()
    {
        var context = Context();
        Assert.Equal(0, new TestState(context).CursorColor);
        var state = new TestState(context);
        state.SetInterface("child");
        Assert.Equal(0, context.CursorColor);
        state.Init();
        Assert.Equal(252, context.CursorColor);
        Assert.Equal(252, new TestState(context).CursorColor);
    }

    [Fact]
    public void AddedSurfacesTakeTheBigAndSmallFontsAndTheLanguageOnlyWithALanguage()
    {
        var context = Context();
        var state = new TestState(context);
        var before = new RecordingSurface(1, 1, 0, 0);
        state.Add(before);
        state.Add(new RecordingSurface(1, 1, 0, 0), "button", "child");
        Assert.DoesNotContain(state.Surfaces.Cast<RecordingSurface>().SelectMany(static s => s.Calls), static c => c.StartsWith("text", StringComparison.Ordinal));
        Assert.Equal("No language is loaded.", Assert.Throws<InvalidOperationException>(() => state.Tr("A")).Message);

        var language = RuntimeLanguage.Load(string.Empty, 0, "en-US",
            path => path == "Language/en-US.yml" ? [Encoding.UTF8.GetBytes("en-US:\n  A: a\n  A_2: a2\n  B_one: one\n  B_other: many\n  G_FEMALE: she\n")] : [null],
            static _ => false, new Dictionary<string, IReadOnlyDictionary<string, string>>());
        context.Language = language;
        var plain = new RecordingSurface(1, 1, 0, 0);
        var element = new RecordingSurface(1, 1, 0, 0);
        state.Add(plain);
        state.Add(element, "button", "child");
        var expected = $"text {context.Content.GetFont("FONT_BIG").Width} {context.Content.GetFont("FONT_SMALL").Width} True";
        Assert.Equal(expected, plain.Calls.Single());
        Assert.Equal(expected, element.Calls[^1]);

        Assert.Equal(("a", "a", "a2", "many", "she"),
            (state.Tr("A").Text, state.TrAlt("A", 0).Text, state.TrAlt("A", 2).Text, state.Tr("B", 2u).Text, state.Tr("G", true).Text));
    }

    [Fact]
    public void ThinkAndBlitReachEverySurfaceInOrder()
    {
        var state = new TestState(Context());
        var bottom = new Surface(2, 1);
        var top = new RecordingSurface(1, 1, 0, 0);
        bottom.Buffer!.Clear(3);
        top.Buffer!.Clear(4);
        state.Add(bottom);
        state.Add(top);
        state.Think();
        Assert.Equal("think", top.Calls.Single());
        var target = new IndexedSurface(2, 1);
        state.Blit(target);
        Assert.Equal(((byte)4, (byte)3), (target.GetPixel(0, 0), target.GetPixel(1, 0)));
        Assert.True(state.IsScreen);
        state.ToggleScreen();
        Assert.False(state.IsScreen);
    }

    [Fact]
    public void CustomPaletteSetsTheCursorAndCentringMovesByTheBaseResolution()
    {
        var context = Context();
        var state = new TestState(context);
        var colors = new Rgba32[256];
        colors[7] = new Rgba32(1, 2, 3);
        state.SetCustomPalette(colors, 99);
        Assert.Equal((new Rgba32(1, 2, 3), 99), (state.Palette[7], state.CursorColor));
        Assert.Throws<ArgumentException>(() => state.SetCustomPalette(colors.AsSpan(0, 255), 1));

        var surface = new Surface(1, 1, 3, 4);
        state.Add(surface);
        context.BaseWidth = 640;
        context.BaseHeight = 401;
        state.CenterAllSurfaces();
        Assert.Equal((163, 104), (surface.X, surface.Y));
        state.LowerAllSurfaces();
        Assert.Equal(154, surface.Y);
        int deltaX = 10, deltaY = -3;
        state.Resize(ref deltaX, ref deltaY);
        Assert.Equal((168, 153), (surface.X, surface.Y));
    }

    [Fact]
    public void ActionsReachTheTopSurfaceFirstOrTheModalAlone()
    {
        var state = new TestState(Context());
        var calls = new List<string>();
        var bottom = new InteractiveSurface(10, 10);
        var top = new InteractiveSurface(10, 10);
        bottom.OnMousePress(a => calls.Add($"bottom {(a.Sender == bottom)}"));
        top.OnMousePress(_ => calls.Add("top"));
        state.Add(bottom);
        state.Add(new Surface(1, 1));
        state.Add(top);

        state.Handle(InterfaceAction.MouseButton(true, 1, 1, 1));
        Assert.Equal(["top", "bottom True"], calls);
        top.OnMouseRelease(_ => calls.Add("top released"));
        state.ResetAll();
        Assert.Equal("top released", calls[^1]);

        calls.Clear();
        state.SetModal(bottom);
        state.Handle(InterfaceAction.MouseButton(true, 1, 1, 1));
        Assert.Equal(["bottom True"], calls);
        state.HideAll();
        Assert.True(top.Hidden);
        state.ShowAll();
        Assert.False(top.Hidden);
    }

    [Fact]
    public void TheBattlescapeThemeColoursEverySurfaceAndAsksForTheBackgroundOnlyWhereAWidgetTakesIt()
    {
        var state = new TestState(Context());
        var plain = new RecordingSurface(1, 1, 0, 0);
        state.Add(plain);
        state.ApplyBattlescapeTheme("themed");
        // battlescapeTheme sets no colour: the reference's INT_MAX truncated to a byte.
        Assert.Equal(["color 255", "contrast True", "theme 4"], plain.Calls);
        Assert.Equal("ALT.SCR", plain.Background);
        state.ApplyBattlescapeTheme("plain");
        Assert.Equal("TAC00.SCR", plain.Background);
        Assert.Equal("Interface absent not found", Assert.Throws<InvalidOperationException>(() => state.ApplyBattlescapeTheme("absent")).Message);
    }

    internal static ScreenContext Context(string extraRules = "")
    {
        using var fixture = new TemporaryModFixture(Rules + "\n" + extraRules);
        RuntimePresentationResourcesTests.Write(fixture, "GEODATA/PALETTES.DAT", RuntimePresentationContentTests.PalettesDat());
        var backpals = new byte[128 * 3];
        for (var index = 0; index < backpals.Length; index++) backpals[index] = (byte)(index / 3 % 64);
        RuntimePresentationResourcesTests.Write(fixture, "GEODATA/BACKPALS.DAT", backpals);
        RuntimePresentationResourcesTests.Write(fixture, "Language/Fonts.dat", Encoding.UTF8.GetBytes("""
            fonts:
              - id: FONT_BIG
                width: 4
                height: 2
                images:
                  - file: A.bmp
                    chars: "A"
              - id: FONT_SMALL
                width: 2
                height: 2
                images:
                  - file: A.bmp
                    chars: "A"
            """));
        RuntimePresentationResourcesTests.Write(fixture, "Language/A.bmp", RuntimePresentationResourcesTests.Bmp(4, 2, new byte[8]));
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content.Presentation;
        // The fonts are read while the fixture's files exist.
        content.GetFont("FONT_BIG");
        content.GetFont("FONT_SMALL");
        return new ScreenContext(content);
    }

    private sealed class TestState(ScreenContext context) : ScreenState(context);

    private sealed class SoundState : ScreenState
    {
        public SoundState(ScreenContext context, string category, int? custom) : base(context)
        {
            SetInterface(category);
            Add(Window = new Window(this, 20, 10, popup: WindowPopup.Both));
            CustomSound = custom;
        }

        public Window Window { get; }
    }

    private sealed class HandledSurface() : InteractiveSurface(1, 1)
    {
        public bool Handled(byte button) => IsButtonHandled(button);
    }

    private sealed class RecordingSurface(int width, int height, int x, int y) : InteractiveSurface(width, height, x, y)
    {
        public List<string> Calls { get; } = [];

        public string? Background { get; private set; }

        public override void SetColor(byte color) => Calls.Add($"color {color}");

        public override void SetSecondaryColor(byte color) => Calls.Add($"color2 {color}");

        public override void SetBorderColor(byte color) => Calls.Add($"border {color}");

        public override void SetHighContrast(bool contrast) => Calls.Add($"contrast {contrast}");

        public override void Think() => Calls.Add("think");

        public override void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language, UiOptions ui) =>
            Calls.Add($"text {big.Width} {small.Width} {language is not null}");

        public override void ApplyBattlescapeTheme(RuntimeInterfaceElement element, Func<RuntimeImage> background)
        {
            Calls.Add($"theme {element.Border}");
            try
            {
                background();
            }
            catch (Exception error) when (error is InvalidOperationException or NotSupportedException)
            {
                // "Surface X requires ...", "Sprite X not found", or the file map's "FileRecord::at(FOLDER/X): ...".
                Background = error.Message.StartsWith("FileRecord::at(", StringComparison.Ordinal)
                    ? error.Message[(error.Message.IndexOf('/', StringComparison.Ordinal) + 1)..error.Message.IndexOf(')', StringComparison.Ordinal)]
                    : error.Message.Split(' ')[1];
            }
        }
    }
}
