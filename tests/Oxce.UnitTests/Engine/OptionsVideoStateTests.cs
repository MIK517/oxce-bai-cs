using System.Globalization;
using Oxce.Core.Options;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The options' video page and its window position (Phase 8 branch 2 S10).</summary>
public sealed class OptionsVideoStateTests(OptionsVideoStateTests.Files files) : IClassFixture<OptionsVideoStateTests.Files>
{
    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_VIDEO"] = "VIDEO",
        ["STR_OK"] = "OK",
        ["STR_CANCEL"] = "CANCEL",
        ["STR_NO"] = "NO",
        ["STR_DISPLAY_RESOLUTION"] = "RESOLUTION",
        ["STR_DISPLAY_RESOLUTION_DESC"] = "RESOLUTION TIP",
        ["STR_DISPLAY_MODE"] = "MODE",
        ["STR_DISPLAY_MODE_DESC"] = "MODE TIP",
        ["STR_WINDOWED"] = "WINDOWED",
        ["STR_FULLSCREEN"] = "FULLSCREEN",
        ["STR_BORDERLESS"] = "BORDERLESS",
        ["STR_RESIZABLE"] = "RESIZABLE",
        ["STR_DISPLAY_LANGUAGE"] = "LANGUAGE",
        ["STR_DISPLAY_LANGUAGE_DESC"] = "LANGUAGE TIP",
        ["STR_DISPLAY_FILTER"] = "FILTER",
        ["STR_DISPLAY_FILTER_DESC"] = "FILTER TIP",
        ["STR_DISABLED"] = "NONE",
        ["STR_GEOSCAPE_SCALE"] = "GEOSCALE",
        ["STR_GEOSCAPESCALE_SCALE_DESC"] = "GEOSCALE TIP",
        ["STR_BATTLESCAPE_SCALE"] = "BATTLESCALE",
        ["STR_BATTLESCAPE_SCALE_DESC"] = "BATTLESCALE TIP",
        ["STR_DISPLAY_OPTIONS"] = "OPTIONS",
        ["STR_LETTERBOXED"] = "LETTERBOX",
        ["STR_LETTERBOXED_DESC"] = "LETTERBOX TIP",
        ["STR_LOCK_MOUSE"] = "LOCK",
        ["STR_LOCK_MOUSE_DESC"] = "LOCK TIP",
        ["STR_FIXED_WINDOW_POSITION"] = "FIXED",
        ["STR_FIXED_WINDOW_POSITION_DESC"] = "FIXED TIP",
        ["STR_DISPLAY_SET_WINDOW_POSITION"] = "POSITION",
        ["STR_DISPLAY_WINDOW_POSITION_NEW_X"] = "X:",
        ["STR_DISPLAY_WINDOW_POSITION_NEW_Y"] = "Y:",
    };

    private static readonly string[] Modes = ["WINDOWED", "FULLSCREEN", "BORDERLESS", "RESIZABLE"];

    private static readonly string[] FilterOptions = ["useScaleFilter", "useHQXFilter", "useXBRZFilter", "useOpenGL"];

    private readonly MenuApplication _application = new()
    {
        DisplayModes = [(1920, 1080), (1280, 720), (640, 480), (640, 400), (320, 200)],
    };

    private readonly List<UserOptions> _saved = [];
    private ScreenHarness _harness = null!;

    private UserOptions Draft => _application.Options.Draft;

    private UserOptions Applied => _harness.App.Options;

    [Fact]
    public void ThePageIsTheReferencesLayoutInItsCategorysColours()
    {
        var page = Open();
        Assert.Equal(
        [
            "#12 - InteractiveSurface 94,18 110x32 visible",
            "#13 text Text 94,8 114x9 visible color=67 secondaryColor=67 \"RESOLUTION\"",
            "#14 resolution TextEdit 94,26 40x17 visible color=68 secondaryColor=68 \"640\"",
            "#15 resolution Text 132,26 16x17 visible color=68 secondaryColor=68 \"x\"",
            "#16 resolution TextEdit 144,26 40x17 visible color=68 secondaryColor=68 \"400\"",
            "#17 button ArrowButton 186,18 14x14 visible color=69",
            "#18 button ArrowButton 186,36 14x14 visible color=69",
            "#19 text Text 94,52 114x9 visible color=67 secondaryColor=67 \"LANGUAGE\"",
            "#20 text Text 206,52 114x9 visible color=67 secondaryColor=67 \"FILTER\"",
            "#21 text Text 206,22 114x9 visible color=67 secondaryColor=67 \"MODE\"",
            "#22 text Text 206,82 114x9 visible color=67 secondaryColor=67 \"OPTIONS\"",
            "#23 button ToggleTextButton 206,92 104x16 visible color=69 textColor=69 \"LETTERBOX\"",
            "#24 button ToggleTextButton 206,110 104x16 visible color=69 textColor=69 \"LOCK\"",
            "#25 button ToggleTextButton 206,128 104x16 visible color=69 textColor=69 \"FIXED\"",
            "#26 button ComboBox 206,62 104x16 visible color=69 arrowColor=69",
            "#27 button ComboBox 206,32 104x16 visible color=69 arrowColor=69",
            "#28 text Text 94,112 114x9 visible color=67 secondaryColor=67 \"BATTLESCALE\"",
            "#29 button ComboBox 94,122 104x16 visible color=69 arrowColor=69",
            "#30 text Text 94,82 114x9 visible color=67 secondaryColor=67 \"GEOSCALE\"",
            "#31 button ComboBox 94,92 104x16 visible color=69 arrowColor=69",
            "#32 button ComboBox 94,62 104x16 visible color=69 arrowColor=69",
        ], Lines().Skip(12));
        Assert.True(page.IsScreen);
        _harness.MatchSnapshot(Snapshot("OptionsVideo.png"));
    }

    [Fact]
    public void EachControlHasItsTooltip()
    {
        var page = Open();
        (Surface Surface, string Text)[] tips =
        [
            (page.Language, "LANGUAGE TIP"), (page.Filter, "FILTER TIP"), (page.DisplayMode, "MODE TIP"), (page.GeoscapeScale, "GEOSCALE TIP"),
            (page.BattlescapeScale, "BATTLESCALE TIP"), (page.Letterbox, "LETTERBOX TIP"), (page.LockMouse, "LOCK TIP"),
            (page.RootWindowedMode, "FIXED TIP"), (page.DisplayWidth, "RESOLUTION TIP"),
        ];
        foreach (var (surface, text) in tips)
        {
            _harness.Move(surface.X + 5, surface.Y + 5);
            Assert.Equal(text, page.Tooltip.Content);
        }
    }

    [Fact]
    public void TheArrowsGoRoundTheModesFromTheSizeChosen()
    {
        var page = Open();
        // From the mode of the size itself.
        Assert.Equal((640, 480), Click(page.ResolutionUp));
        Assert.Equal((1280, 720), Click(page.ResolutionUp));
        Assert.Equal((1920, 1080), Click(page.ResolutionUp));
        Assert.Equal((320, 200), Click(page.ResolutionUp));
        Assert.Equal((1920, 1080), Click(page.ResolutionDown));
        Assert.Equal((1280, 720), Click(page.ResolutionDown));
        Assert.Equal(("1280", "720"), (page.DisplayWidth.Content, page.DisplayHeight.Content));
        // Nothing counts before the OK.
        Assert.Equal(640, Applied.GetInt("displayWidth"));
    }

    [Theory]
    // The first mode that is narrower, or as wide and not higher.
    [InlineData("1000", "400", 1280, 720, 640, 400)]
    [InlineData("640", "450", 640, 480, 320, 200)]
    // Below every mode the arrows start at the ends.
    [InlineData("100", "400", 320, 200, 1920, 1080)]
    public void TheArrowsGoOnFromATypedSize(string width, string height, int upWidth, int upHeight, int downWidth, int downHeight)
    {
        foreach (var up in new[] { true, false })
        {
            var page = Open();
            Type(page.DisplayWidth, width);
            Type(page.DisplayHeight, height);
            Assert.Equal((width, height), (Draft.Get("displayWidth"), Draft.Get("displayHeight")));
            Assert.Equal(up ? (upWidth, upHeight) : (downWidth, downHeight), Click(up ? page.ResolutionUp : page.ResolutionDown));
        }
    }

    [Fact]
    public void WithoutModesThereAreNoArrows()
    {
        _application.DisplayModes = [];
        var page = Open();
        Assert.False(page.ResolutionUp.Visible || page.ResolutionDown.Visible);
        Type(page.DisplayWidth, "800");
        Assert.Equal(800, Draft.GetInt("displayWidth"));
    }

    [Fact]
    public void ASizeLeftEmptyKeepsTheWindows()
    {
        var page = Open();
        _harness.Click(page.DisplayWidth);
        _harness.KeyCode(TextEdit.KeyEscape);
        Assert.Equal(("", 0), (page.DisplayWidth.Content, Draft.GetInt("displayWidth")));
        _harness.Click(page.Letterbox);
        _harness.Click(page.Ok);
        // The window's size did not change, so nothing is asked.
        Assert.IsType<MainMenuState>(Assert.Single(_harness.Compositor.States));
        Assert.Equal((640, 400, 640), (Applied.GetInt("displayWidth"), Applied.GetInt("displayHeight"), Assert.Single(_saved).GetInt("displayWidth")));
    }

    [Theory]
    [InlineData(0, false, false, false)]
    [InlineData(1, true, false, false)]
    [InlineData(2, false, true, false)]
    [InlineData(3, false, false, true)]
    public void TheModeIsOneOfFour(int mode, bool fullscreen, bool borderless, bool resizable)
    {
        // Another mode before it, so that the choice has something to turn off.
        var page = Open(UserOptions.Defaults.With(mode == 2 ? "allowResize" : "borderless", "true"));
        Assert.Equal(mode == 2 ? 3 : 2, page.DisplayMode.Selected);
        Choose(page.DisplayMode, mode);
        Assert.Equal((fullscreen, borderless, resizable), (Draft.GetBool("fullscreen"), Draft.GetBool("borderless"), Draft.GetBool("allowResize")));
        // Opened again, the page shows the choice.
        page = Reopen(page);
        Assert.Equal((mode, Modes[mode]), (page.DisplayMode.Selected, page.DisplayMode.Button.Content));
    }

    [Fact]
    public void TheLanguagesAreTheFirstLayersFilesAndTheChosenOneIsInTheDraft()
    {
        var page = Open();
        Assert.Equal(["de|Deutsch", "en-US|English (US)", "xx|xx"], files.Content.ListLanguages().Select(static language => language.Id + "|" + language.Name));
        Assert.Equal((1, "English (US)"), (page.Language.Selected, page.Language.Button.Content));
        Choose(page.Language, 0);
        Assert.Equal(("de", "en-US"), (Draft.Get("language"), Applied.Get("language")));
        Assert.Equal(0, Reopen(page).Language.Selected);
    }

    [Fact]
    public void TheFiltersAreTheBuiltInOnesAndTheShadersOfEveryLayer()
    {
        var page = Open();
        Assert.Equal(["NONE", "Scale", "HQx", "xBRZ", "2 Pass*", "10 Pass*", "Crt Lottes Warp*"],
            Enumerable.Range(0, page.Filter.List.TextRowCount).Select(row => page.Filter.List.GetCellText(row, 0)));
        (string? Option, string Shader)[] choices =
        [
            ("useScaleFilter", ""), ("useHQXFilter", ""), ("useXBRZFilter", ""), ("useOpenGL", "Shaders/2-pass.opengl.shader"),
            ("useOpenGL", "Shaders/10-pass.opengl.shader"), ("useOpenGL", "Shaders/crt-lottes_warp.opengl.shader"), (null, ""),
        ];
        for (var index = 0; index < choices.Length; index++)
        {
            var (option, shader) = choices[index];
            var row = option is null ? 0 : index + 1;
            Choose(page.Filter, row);
            Assert.Equal(option is null ? [] : [option], FilterOptions.Where(Draft.GetBool));
            if (shader.Length != 0) Assert.Equal(shader, Draft.GetString("useOpenGLShader"));
            page = Reopen(page);
            Assert.Equal(row, page.Filter.Selected);
        }
    }

    [Fact]
    public void AShaderThatIsNoFileIsShownAsNoFilter()
    {
        // The option's default is written in capitals, which no file's path has.
        Assert.Equal(0, Open(UserOptions.Defaults.With("useOpenGL", "true").With("useScaleFilter", "true")).Filter.Selected);
    }

    [Fact]
    public void EachScaleIsItsOptionsValue()
    {
        (string Text, int Value)[] scales =
            [("1x", 5), ("2x", 4), ("3x", 3), ("4x", 6), ("5x", 7), ("6x", 8), ("320x200", 0), ("480x300", 1), ("640x400", 2), ("8x", 9), ("10x", 10)];
        for (var row = 0; row < scales.Length; row++)
        {
            var value = scales[row].Value.ToString(CultureInfo.InvariantCulture);
            var page = Open(UserOptions.Defaults.With("geoscapeScale", value).With("battlescapeScale", value));
            Assert.Equal((row, scales[row].Text), (page.GeoscapeScale.Selected, page.GeoscapeScale.Button.Content));
            Assert.Equal((row, scales[row].Text), (page.BattlescapeScale.Selected, page.BattlescapeScale.Button.Content));
        }
    }

    [Fact]
    public void TheTwoScalesAreChosenApart()
    {
        var page = Open(UserOptions.Defaults.With("geoscapeScale", "11").With("battlescapeScale", "-1"));
        // Values the reference does not know.
        Assert.Equal(("320x200", "320x200"), (page.GeoscapeScale.Button.Content, page.BattlescapeScale.Button.Content));
        Choose(page.GeoscapeScale, 0);
        Choose(page.BattlescapeScale, 3);
        Assert.Equal((5, 6), (Draft.GetInt("geoscapeScale"), Draft.GetInt("battlescapeScale")));
        _harness.Click(page.Ok);
        // The whole window, in the menu's section.
        Assert.Equal((640, 400), (_harness.Context.BaseWidth, _harness.Context.BaseHeight));
        Assert.IsType<MainMenuState>(Assert.Single(_harness.Compositor.States));
    }

    [Fact]
    public void TheLetterboxCountsAtTheOk()
    {
        var page = Open();
        Assert.True(page.Letterbox.IsPressed);
        _harness.Click(page.Letterbox);
        Assert.Equal((false, true), (Draft.GetBool("keepAspectRatio"), _harness.App.Display.Settings.KeepAspectRatio));
        _harness.Click(page.Ok);
        Assert.False(_harness.App.Display.Settings.KeepAspectRatio);
    }

    [Fact]
    public void TheMouseIsCapturedAtTheClickAndItsButtonFollowsTheKey()
    {
        var page = Open();
        _harness.Click(page.LockMouse);
        Assert.Equal((true, true), (page.LockMouse.IsPressed, _harness.App.MouseCaptured));
        _harness.KeyCode('g');
        Assert.True(page.LockMouse.IsPressed);
        _harness.KeyCode('g', InputKeyModifiers.LeftControl);
        Assert.Equal((false, false), (page.LockMouse.IsPressed, _harness.App.MouseCaptured));
        _harness.Click(page.LockMouse);
        _harness.Click(page.Cancel);
        Assert.False(_harness.App.MouseCaptured);
    }

    [Fact]
    public void AResizedWindowsSizeIsShown()
    {
        var page = Open(UserOptions.Defaults.With("allowResize", "true"));
        _harness.Cycle(GameInputEvent.Resize(0, 1, 960, 600));
        Assert.Equal(("960", "600"), (page.DisplayWidth.Content, page.DisplayHeight.Content));
    }

    [Fact]
    public void AResizeUnderTheDisplaysQuestionShowsTheWindowsSizeOnThePageBelow()
    {
        var page = Open(UserOptions.Defaults.With("allowResize", "true"));
        Type(page.DisplayWidth, "800");
        _harness.Click(page.Ok);
        ErrorMessageStateTests.OpenWindow(_harness);
        Assert.IsType<OptionsConfirmState>(_harness.Top);
        _harness.Cycle(GameInputEvent.Resize(0, 1, 960, 600));
        Assert.Equal(("960", "600"), (page.DisplayWidth.Content, page.DisplayHeight.Content));
    }

    [Fact]
    public void ItsOwnButtonOpensThePageAgainInItsPlaceWithWhatWasChosen()
    {
        var page = Open();
        Type(page.DisplayWidth, "800");
        var again = Reopen(page);
        Assert.NotSame(page, again);
        Assert.Equal(["MainMenuState", "OptionsVideoState"], _harness.Compositor.States.Select(static state => state.GetType().Name));
        Assert.Equal("800", again.DisplayWidth.Content);
    }

    [Fact]
    public void AnOkThatSwitchesToFullscreenDividesTheDesktopAtOnce()
    {
        var page = Open(UserOptions.Defaults.With("geoscapeScale", "4"));
        _harness.App.DesktopSize = static () => (1920, 1080);
        Assert.Equal((320, 200), (_harness.Context.BaseWidth, _harness.Context.BaseHeight));
        Choose(page.DisplayMode, 1);
        Choose(page.Filter, 1);
        _harness.Click(page.Ok);
        Assert.Equal((960, 540), (_harness.Context.BaseWidth, _harness.Context.BaseHeight));
        // The size in the window is the one chosen.
        Assert.Equal((true, 640, 400, 640), (_harness.App.WindowMode.Fullscreen, _harness.App.WindowMode.Width, _harness.App.WindowMode.Height, Applied.GetInt("displayWidth")));
        var confirm = Assert.IsType<OptionsConfirmState>(_harness.Top);
        Assert.Equal((320 + 52, 170 + 50), (confirm.Window.X, confirm.Window.Y));
        // The host's answer changes nothing.
        _harness.App.WindowSized(1920, 1080);
        Assert.Equal((960, 540), (_harness.Context.BaseWidth, _harness.Context.BaseHeight));
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Click(confirm.No);
        Assert.Equal((false, 320, 200), (_harness.App.WindowMode.Fullscreen, _harness.Context.BaseWidth, _harness.Context.BaseHeight));
    }

    [Fact]
    public void InABattleThePageAndItsWindowHaveTheBattlesPaletteAndHighContrast()
    {
        var page = Open(origin: OptionsOrigin.Battlescape, battleDepth: 1);
        var battle = _harness.Context.Content.GetPalette("PAL_BATTLESCAPE_1").Colors;
        Assert.Equal(((byte)44, (byte)44, battle[1]), (page.Window.Color, page.Letterbox.Color, page.Palette[1]));
        _harness.Click(page.RootWindowedMode);
        var position = Assert.IsType<SetWindowedRootState>(_harness.Top);
        Assert.Equal(((byte)44, battle[1]), (position.Window.Color, position.Palette[1]));
        _harness.Compositor.Pop();
        _harness.Cycle();
        page = Reopen(page);
        Assert.Equal(((byte)44, battle[1]), (page.Window.Color, page.Palette[1]));
    }

    [Fact]
    public void TheWindowsPositionIsAskedInTheReferencesLayout()
    {
        OpenPosition(Open(UserOptions.Defaults.With("windowedModePositionX", "12").With("windowedModePositionY", "-7")));
        Assert.Equal(
        [
            "#0 confirmVideo Window 52,50 216x100 visible color=66 innerColor=0",
            "#1 confirmVideo TextButton 70,120 50x20 visible color=66 textColor=66 \"OK\"",
            "#2 confirmVideo TextButton 200,120 50x20 visible color=66 textColor=66 \"CANCEL\"",
            "#3 confirmVideo Text 57,70 206x20 visible color=66 secondaryColor=66 \"POSITION\"",
            "#4 confirmVideo Text 25,90 160x10 visible color=66 secondaryColor=66 \"X:\"",
            "#5 confirmVideo Text 25,100 160x10 visible color=66 secondaryColor=66 \"Y:\"",
            "#6 confirmVideo TextEdit 190,90 40x10 visible color=66 secondaryColor=66 \"12\"",
            "#7 confirmVideo TextEdit 190,100 40x10 visible color=66 secondaryColor=66 \"-7\"",
        ], Lines());
        Assert.False(_harness.Top.IsScreen);
        _harness.MatchSnapshot(Snapshot("SetWindowedRoot.png"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheWindowsPositionIsSetByOkOnly(bool key)
    {
        var page = Open();
        var position = OpenPosition(page);
        Type(position.PositionX, "-30");
        Type(position.PositionY, "45");
        Assert.False(Draft.GetBool("rootWindowedMode"));
        if (key) _harness.Key("keyOk");
        else _harness.Click(position.Ok);
        Assert.Same(page, _harness.Top);
        Assert.Equal((true, true, -30, 45),
            (page.RootWindowedMode.IsPressed, Draft.GetBool("rootWindowedMode"), Draft.GetInt("windowedModePositionX"), Draft.GetInt("windowedModePositionY")));

        // The button alone turns it off, and keeps the position for the next time.
        _harness.Click(page.RootWindowedMode);
        Assert.Same(page, _harness.Top);
        Assert.Equal((false, -30), (Draft.GetBool("rootWindowedMode"), Draft.GetInt("windowedModePositionX")));
        position = OpenPosition(page);
        Assert.Equal(("-30", "45"), (position.PositionX.Content, position.PositionY.Content));
        Type(position.PositionX, "5");
        if (key) _harness.Key("keyCancel");
        else _harness.Click(position.Cancel);
        Assert.Same(page, _harness.Top);
        Assert.Equal((false, false, -30), (page.RootWindowedMode.IsPressed, Draft.GetBool("rootWindowedMode"), Draft.GetInt("windowedModePositionX")));
    }

    private static string Snapshot(string name) => TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", name);

    private IEnumerable<string> Lines() => _harness.Dump().Split('\n').Where(static line => line.StartsWith('#'));

    private (int Width, int Height) Click(ArrowButton arrow)
    {
        _harness.Click(arrow);
        return (Draft.GetInt("displayWidth"), Draft.GetInt("displayHeight"));
    }

    private void Type(TextEdit edit, string text)
    {
        _harness.Click(edit);
        _harness.KeyCode(TextEdit.KeyEscape);
        if (!edit.IsFocused) _harness.Click(edit);
        _harness.Type(text);
        _harness.KeyCode(TextEdit.KeyReturn);
        Assert.Equal((text, false), (edit.Content, edit.IsFocused));
    }

    private void Choose(ComboBox list, int row)
    {
        _harness.Click(list.Button);
        Assert.True(list.List.Visible);
        // An open list is scrolled to its selection.
        list.List.ScrollTo(0);
        _harness.Click(list.List.X + 20, list.List.GetRowY(row) + 2);
        Assert.Equal((false, row), (list.List.Visible, list.Selected));
    }

    private OptionsVideoState Reopen(OptionsVideoState page)
    {
        _harness.Click(page.Video);
        return Assert.IsType<OptionsVideoState>(_harness.Top);
    }

    private SetWindowedRootState OpenPosition(OptionsVideoState page)
    {
        _harness.Click(page.RootWindowedMode);
        ErrorMessageStateTests.OpenWindow(_harness);
        return Assert.IsType<SetWindowedRootState>(_harness.Top);
    }

    private OptionsVideoState Open(UserOptions? options = null, OptionsOrigin origin = OptionsOrigin.Menu, int? battleDepth = null)
    {
        _saved.Clear();
        var stored = options ?? UserOptions.Defaults;
        _harness = new ScreenHarness(files.Content, stored, Strings);
        _application.Options = new GameOptions(_harness.App, () => stored, _saved.Add);
        _harness.Push(context => new MainMenuState(context, _application));
        _application.Options.Begin();
        return _harness.Push(context => new OptionsVideoState(context, _application, origin, battleDepth));
    }

    /// <summary>The harness's fixture with languages and shaders, in two layers.</summary>
    public sealed class Files : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("oxce-video-").FullName;

        public Files()
        {
            TestFixtures.CopyDirectory(TestFixtures.PublicModsPath("screen-harness"), _root);
            Write("fixture/Language/en-US.yml", "de.yml", "xx.yml", "notes.txt");
            Write("fixture/Shaders/10-pass.OpenGL.shader", "CRT-Lottes_Warp.OpenGL.shader", "readme.txt", ".OpenGL.shader");
            // A mod adds shaders, but no languages.
            Write("restyle/Language/fr.yml");
            Write("restyle/Shaders/2-pass.OpenGL.shader");
            Content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(_root, "fixture", ["fixture", "restyle"])).Content.Presentation;
        }

        internal RuntimePresentationContent Content { get; }

        public void Dispose() => Directory.Delete(_root, recursive: true);

        private void Write(string first, params string[] others)
        {
            var path = Path.Combine(_root, first);
            var folder = Directory.CreateDirectory(Path.GetDirectoryName(path)!).FullName;
            foreach (var name in others.Prepend(Path.GetFileName(path))) File.WriteAllText(Path.Combine(folder, name), "");
        }
    }
}
