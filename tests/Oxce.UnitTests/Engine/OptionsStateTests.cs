using System.Globalization;
using Oxce.Core.Options;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The options' frame, its two questions and the draft behind them (Phase 8 branch 2 S9).</summary>
public sealed class OptionsStateTests
{
    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_VIDEO"] = "VIDEO",
        ["STR_AUDIO"] = "AUDIO",
        ["STR_CONTROLS"] = "CONTROLS",
        ["STR_GEOSCAPE_UC"] = "GEOSCAPE",
        ["STR_BATTLESCAPE_UC"] = "BATTLESCAPE",
        ["STR_ADVANCED"] = "ADVANCED",
        ["STR_FOLDERS"] = "FOLDERS",
        ["STR_OK"] = "OK",
        ["STR_CANCEL"] = "CANCEL",
        ["STR_RESTORE_DEFAULTS"] = "DEFAULTS",
        ["STR_RESTORE_DEFAULTS_QUESTION"] = "RESTORE?",
        ["STR_DISPLAY_OPTIONS_CONFIRM"] = "KEEP?",
        ["STR_DISPLAY_OPTIONS_REVERT"] = "REVERTING IN 0:{0}",
        ["STR_YES"] = "YES",
        ["STR_NO"] = "NO",
        ["STR_FIRST_DESC"] = "FIRST",
        ["STR_SECOND_DESC"] = "SECOND",
    };

    private readonly MenuApplication _application = new();
    private readonly List<UserOptions> _saved = [];
    private ScreenHarness _harness = null!;
    private UserOptions _stored = UserOptions.Defaults;

    private GameOptions Options => _application.Options;

    private UserOptions Applied => _harness.App.Options;

    [Fact]
    public void TheFrameIsTheReferencesLayoutInItsCategorysColours()
    {
        var page = Open();
        Assert.Equal(
        [
            "#0 window Window 0,0 320x200 visible color=60 innerColor=0",
            "#1 button TextButton 8,8 80x16 visible color=63 textColor=64 \"VIDEO\"",
            "#2 button TextButton 8,28 80x16 visible color=63 textColor=64 \"AUDIO\"",
            "#3 button TextButton 8,48 80x16 visible color=63 textColor=64 \"CONTROLS\"",
            "#4 button TextButton 8,68 80x16 visible color=63 textColor=64 \"GEOSCAPE\"",
            "#5 button TextButton 8,88 80x16 visible color=63 textColor=64 \"BATTLESCAPE\"",
            "#6 button TextButton 8,108 80x16 visible color=63 textColor=64 \"ADVANCED\"",
            "#7 button TextButton 8,128 80x16 visible color=63 textColor=64 \"FOLDERS\"",
            "#8 button TextButton 8,176 100x16 visible color=63 textColor=64 \"OK\"",
            "#9 button TextButton 110,176 100x16 visible color=63 textColor=64 \"CANCEL\"",
            "#10 button TextButton 212,176 100x16 visible color=63 textColor=64 \"DEFAULTS\"",
            "#11 tooltip Text 8,148 305x25 visible color=61 secondaryColor=62 \"\"",
        ], Lines().Take(12));
        Assert.True(page.IsScreen);
        _harness.MatchSnapshot(Snapshot("Options.png"));
    }

    [Fact]
    public void TheDefaultsQuestionIsTheReferencesLayout()
    {
        var page = Open();
        _harness.Click(page.Defaults);
        ErrorMessageStateTests.OpenWindow(_harness);
        Assert.Equal(
        [
            "#0 confirmDefaults Window 32,50 256x100 visible color=65 innerColor=0",
            "#1 confirmDefaults TextButton 60,122 60x18 visible color=65 textColor=65 \"YES\"",
            "#2 confirmDefaults TextButton 200,122 60x18 visible color=65 textColor=65 \"NO\"",
            "#3 confirmDefaults Text 37,70 246x32 visible color=65 secondaryColor=65 \"RESTORE?\"",
        ], Lines());
        Assert.False(_harness.Top.IsScreen);
        _harness.MatchSnapshot(Snapshot("OptionsDefaults.png"));
    }

    [Fact]
    public void TheDisplaysQuestionIsTheReferencesLayout()
    {
        OpenConfirm();
        Assert.Equal(
        [
            "#0 confirmVideo Window 52,50 216x100 visible color=66 innerColor=0",
            "#1 confirmVideo TextButton 70,120 50x20 visible color=66 textColor=66 \"YES\"",
            "#2 confirmVideo TextButton 200,120 50x20 visible color=66 textColor=66 \"NO\"",
            "#3 confirmVideo Text 57,70 206x20 visible color=66 secondaryColor=66 \"KEEP?\"",
            "#4 confirmVideo Text 57,100 206x20 visible color=66 secondaryColor=66 \"REVERTING IN 0:13\"",
        ], Lines());
        Assert.False(_harness.Top.IsScreen);
        _harness.MatchSnapshot(Snapshot("OptionsConfirm.png"));
    }

    [Fact]
    public void InABattleEveryScreenHasItsPaletteAndHighContrast()
    {
        var page = Open(OptionsOrigin.Battlescape, battleDepth: 1);
        var battle = _harness.Context.Content.GetPalette("PAL_BATTLESCAPE_1").Colors;
        // applyBattlescapeTheme's colour, on the page's own surfaces too.
        Assert.Equal(((byte)44, (byte)44, (byte)44, battle[1]), (page.Window.Color, page.Ok.Color, page.First.Color, page.Palette[1]));
        _harness.Click(page.Controls);
        Assert.Equal(35, Assert.IsType<ErrorMessageState>(_harness.Top).Window.Color);
        _harness.Compositor.Pop();
        _harness.Cycle();
        _harness.Click(page.Defaults);
        var defaults = Assert.IsType<OptionsDefaultsState>(_harness.Top);
        Assert.Equal(((byte)44, battle[1]), (defaults.Window.Color, defaults.Palette[1]));
        _harness.Compositor.Pop();
        _harness.Cycle();
        Options.Set("displayWidth", "800");
        _harness.Click(page.Ok);
        var confirm = Assert.IsType<OptionsConfirmState>(_harness.Top);
        Assert.Equal(((byte)44, battle[1]), (confirm.Window.Color, confirm.Palette[1]));
    }

    [Fact]
    public void APageThatIsNotPortedIsRefusedByNameAndTheOpenOneStays()
    {
        var page = Open();
        _harness.Move(300, 100);
        var pressed = ScreenHarness.FrameHash(_harness.Frame(), _harness.Compositor.Palette);
        (TextButton Button, string Code)[] pages =
        [
            (page.Controls, OptionsBaseState.ControlsCode), (page.Advanced, OptionsBaseState.AdvancedCode),
        ];
        foreach (var (button, code) in pages)
        {
            // The press opens it, not the click, and only the left button's.
            _harness.Click(button, 3);
            Assert.Same(page, _harness.Top);
            _harness.Press(button.X + 5, button.Y + 5);
            Assert.Equal("Not available yet: " + code, Assert.IsType<ErrorMessageState>(_harness.Top).Message.Content);
            _harness.Release(button.X + 5, button.Y + 5);
            _harness.Compositor.Pop();
            _harness.Move(300, 100);
            // The open page's button is the pressed one again.
            Assert.Equal(pressed, ScreenHarness.FrameHash(_harness.Frame(), _harness.Compositor.Palette));
        }
    }

    [Fact]
    public void TheTooltipIsOfTheSurfaceUnderThePointer()
    {
        var page = Open();
        _harness.Move(page.First.X + 2, page.First.Y + 2);
        Assert.Equal("FIRST", page.Tooltip.Content);
        _harness.Move(page.Second.X + 2, page.Second.Y + 2);
        Assert.Equal("SECOND", page.Tooltip.Content);
        _harness.Move(300, 100);
        Assert.Equal("", page.Tooltip.Content);
        // The surface left last does not clear another's text.
        _harness.Move(page.Second.X + 2, page.Second.Y + 2);
        page.Second.Tooltip = "STR_FIRST_DESC";
        _harness.Move(300, 100);
        Assert.Equal("SECOND", page.Tooltip.Content);
    }

    [Theory]
    [InlineData(OptionsOrigin.Menu, true)]
    [InlineData(OptionsOrigin.Menu, false)]
    [InlineData(OptionsOrigin.Geoscape, false)]
    [InlineData(OptionsOrigin.Battlescape, false)]
    public void OkSavesAppliesAndReopensTheSection(OptionsOrigin origin, bool key)
    {
        var page = Open(origin);
        // A campaign's own options change from the main menu only.
        var (wheel, cancel) = origin == OptionsOrigin.Menu ? (7, 120) : (3, _harness.Context.Keys["keyCancel"]);
        if (origin == OptionsOrigin.Menu)
        {
            Options.Set("mousewheelSpeed", "7");
            Options.Set("keyCancel", "120");
        }
        Options.Set("geoscapeScale", "1");
        Options.Set("battlescapeScale", "2");
        Options.Set("keepAspectRatio", "false");
        Assert.Equal((3, 0), (_harness.Context.Ui.MousewheelSpeed, Applied.GetInt("geoscapeScale")));
        Assert.Empty(_saved);
        if (key) _harness.Key("keyOk");
        else _harness.Click(page.Ok);
        var saved = Assert.Single(_saved);
        Assert.False(saved.GetBool("keepAspectRatio"));
        Assert.Equal((wheel, 1, 2), (saved.GetInt("mousewheelSpeed"), saved.GetInt("geoscapeScale"), saved.GetInt("battlescapeScale")));
        Assert.Equal((wheel, cancel), (_harness.Context.Ui.MousewheelSpeed, _harness.Context.Keys["keyCancel"]));
        // The scales need no confirmation; the base is the section's.
        Assert.Equal(origin == OptionsOrigin.Battlescape ? (640, 400) : (480, 300), (_harness.Context.BaseWidth, _harness.Context.BaseHeight));
        Assert.Equal(((480, 300), (640, 400)), (_harness.App.Display.GeoscapeBase, _harness.App.Display.BattlescapeBase));
        Assert.Equal(origin == OptionsOrigin.Menu ? 0 : 1, _application.Shows);
        if (origin == OptionsOrigin.Menu) Assert.IsType<MainMenuState>(Assert.Single(_harness.Compositor.States));
        Assert.Equal(0, _application.Restarts);
    }

    [Theory]
    [InlineData(OptionsOrigin.Geoscape, 34)]
    [InlineData(OptionsOrigin.Battlescape, 35)]
    public void AnOkWithAnOptionTheCampaignPlaysWithIsRefusedWholeAndThePageStays(OptionsOrigin origin, int color)
    {
        var page = Open(origin, origin == OptionsOrigin.Battlescape ? 0 : null);
        var before = Applied;
        Options.Set("strafe", "true");
        Options.Set("displayWidth", "800");
        Options.Set("geoScrollSpeed", "55");
        _harness.Cycle();
        Assert.Equal(ScreenHostRequest.None, _harness.Cycle(OkKey()));
        _harness.Cycle();
        var message = Assert.IsType<ErrorMessageState>(_harness.Top);
        Assert.Equal(("strafe cannot be changed in a running campaign yet: " + GameOptions.CampaignCode, color), (message.Message.Content, message.Window.Color));
        Assert.Same(before, Applied);
        Assert.Empty(_saved);
        Assert.Equal((0, 640), (_application.Shows, _harness.App.WindowMode.Width));

        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Click(message.Ok);
        Assert.Same(page, _harness.Top);
        Assert.Equal((true, 800, 55), (Options.Draft.GetBool("strafe"), Options.Draft.GetInt("displayWidth"), Options.Draft.GetInt("geoScrollSpeed")));
        // Without it the rest is applied.
        Options.Set("strafe", "false");
        _harness.Click(page.Ok);
        Assert.IsType<OptionsConfirmState>(_harness.Top);
        Assert.Equal((800, 55), (Applied.GetInt("displayWidth"), Assert.Single(_saved).GetInt("geoScrollSpeed")));
    }

    [Fact]
    public void DefaultsTheCampaignCannotTakeLeaveTheDraftAsItWas()
    {
        var page = Open(OptionsOrigin.Geoscape, options: UserOptions.Defaults.With("strafe", "true").With("allowPreprime", UserOptions.Defaults.GetBool("allowPreprime") ? "false" : "true"));
        Options.Set("geoScrollSpeed", "55");
        Options.Set("geoscapeScale", "1");
        _harness.Click(page.Defaults);
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Click(((OptionsDefaultsState)_harness.Top).Yes);
        // The language loaded is an option too, which the defaults leave empty.
        Assert.Equal("language and 2 more cannot be changed in a running campaign yet: " + GameOptions.CampaignCode, Assert.IsType<ErrorMessageState>(_harness.Top).Message.Content);
        Assert.Equal(["language", "strafe", "allowPreprime"], Options.Refused);
        Assert.Equal((55, 1, true), (Options.Draft.GetInt("geoScrollSpeed"), Options.Draft.GetInt("geoscapeScale"), Options.Draft.GetBool("strafe")));
        Assert.Empty(_saved);
        _harness.Compositor.Pop();
        _harness.Cycle();
        _harness.Click(page.Ok);
        Assert.Equal((1, 55, 1), (_application.Shows, Assert.Single(_saved).GetInt("geoScrollSpeed"), Applied.GetInt("geoscapeScale")));
    }

    [Theory]
    [InlineData(OptionsOrigin.Menu, false, 7)]
    [InlineData(OptionsOrigin.Geoscape, true, 3)]
    [InlineData(OptionsOrigin.Battlescape, true, 3)]
    public void CancelOverACampaignLeavesWhatItPlaysWith(OptionsOrigin origin, bool strafe, int wheel)
    {
        // The file differs from the options in force: it could not be written, or was edited.
        var page = Open(origin, options: UserOptions.Defaults.With("strafe", "true").With("debugUi", "true"));
        _stored = UserOptions.Defaults.With("mousewheelSpeed", "7").With("geoScrollSpeed", "55");
        _harness.Click(page.Cancel);
        Assert.Equal((strafe, wheel, 55), (Applied.GetBool("strafe"), _harness.Context.Ui.MousewheelSpeed, Applied.GetInt("geoScrollSpeed")));
        // The battle's windows have a copy of it.
        Assert.Equal(strafe, _harness.Context.Ui.DebugUi);
        Assert.Empty(_saved);
    }

    [Fact]
    public void NoOptionOfTheCampaignTheBattleOrTheirClientsIsTheApplicationsOwn()
    {
        var keys = CampaignOptions.Fields.Select(static field => field.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var info in UserOptionCatalog.All.Where(static info => ApplicationOptions.Contains(info.Id)))
        {
            Assert.DoesNotContain(info.Id, keys);
            Assert.NotEqual(UserOptionType.KeyBinding, info.Type);
            // The battle plays the same whatever its value.
            foreach (var text in new[] { "0", "1", "7" })
                Assert.Equal(BattleOptions.Default, BattleOptions.Default.WithFixedUserOptions(new Dictionary<string, string> { [info.Id] = text }));
        }
        foreach (var id in new[]
                 {
                     "battleNotifyDeath", "language", "wordwrap", "autosave", "autosaveSlots", "oxceGeoAutosaveFrequency", "skipNextTurnScreen",
                     "noAlienPanicMessages", "oxceHiddenMovementBackgroundChangeFrequency", "mousewheelSpeed", "changeValueByMouseWheel",
                     "dragScrollTimeTolerance", "dragScrollPixelTolerance", "keyCancel", "instantPrime", "autoCombat",
                 })
            Assert.False(ApplicationOptions.Contains(id), id);
        // The campaign's client has its own copy of the interface options (LayerScreenClient.CreateContext). Nothing in it reads these three.
        Assert.Equal(["battleDragScrollButton", "geoDragScrollButton", "saveOrder"],
            UserOptionCatalog.All.Where(static info => ApplicationOptions.Contains(info.Id) && IsCopied(info)).Select(static info => info.Id).Order(StringComparer.Ordinal));
        Assert.True(IsCopied(UserOptionCatalog.All.Single(static info => info.Id == "debugUi")));

        static bool IsCopied(UserOptionInfo info)
        {
            var defaults = Copy(UserOptions.Defaults);
            string[] texts = info.Type == UserOptionType.Boolean ? ["true", "false"] : ["0", "1", "7"];
            return texts.Any(text => !defaults.SequenceEqual(Copy(UserOptions.Defaults.With(info.Id, text))));
        }

        static object?[] Copy(UserOptions options)
        {
            var ui = new UiOptions();
            ui.Apply(options);
            return [.. typeof(UiOptions).GetProperties().Select(property => property.GetValue(ui))];
        }
    }

    [Theory]
    [InlineData("displayWidth", "800", true)]
    [InlineData("displayHeight", "600", true)]
    [InlineData("useOpenGL", "true", true)]
    [InlineData("useScaleFilter", "true", true)]
    [InlineData("useHQXFilter", "true", true)]
    [InlineData("useOpenGLShader", "other", true)]
    [InlineData("useXBRZFilter", "true", false)]
    [InlineData("fullscreen", "true", false)]
    [InlineData("borderless", "true", false)]
    [InlineData("allowResize", "true", false)]
    [InlineData("rootWindowedMode", "true", false)]
    [InlineData("windowedModePositionX", "5", false)]
    [InlineData("windowedModePositionY", "5", false)]
    [InlineData("geoscapeScale", "1", false)]
    [InlineData("battlescapeScale", "1", false)]
    public void OnlyTheSizeAndTheFiltersAreAskedAboutAndNoBringsTheDisplayBack(string id, string text, bool asked)
    {
        Assert.Contains(id, DisplayOptions.Ids);
        var page = Open();
        var before = Applied.Get(id);
        Options.Set(id, text);
        Options.Set("strafe", "true");
        Assert.Equal((text, before), (Options.Draft.Get(id), Applied.Get(id)));
        _harness.Click(page.Ok);
        Assert.Equal(text, Applied.Get(id));
        Assert.Equal(asked, _harness.Top is OptionsConfirmState);
        if (!asked) return;
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Click(((OptionsConfirmState)_harness.Top).No);
        Assert.IsType<MainMenuState>(Assert.Single(_harness.Compositor.States));
        Assert.Equal((before, true), (Applied.Get(id), Applied.GetBool("strafe")));
        Assert.Equal((2, before, true), (_saved.Count, _saved[^1].Get(id), _saved[^1].GetBool("strafe")));
    }

    [Fact]
    public void NoBringsEveryDisplayOptionBack()
    {
        var page = Open();
        foreach (var id in DisplayOptions.Ids)
            Options.Set(id, UserOptions.Defaults.Get(id) switch { "true" => "false", "false" => "true", "0" => "1", var text => int.TryParse(text, out _) ? "700" : "other" });
        _harness.Click(page.Ok);
        Assert.All(DisplayOptions.Ids, id => Assert.NotEqual(UserOptions.Defaults.Get(id), Applied.Get(id)));
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Click(Assert.IsType<OptionsConfirmState>(_harness.Top).No);
        Assert.All(DisplayOptions.Ids, id => Assert.Equal(UserOptions.Defaults.Get(id), Applied.Get(id)));
        Assert.Equal((640, 400, false), (_harness.App.WindowMode.Width, _harness.App.WindowMode.Height, _harness.App.WindowMode.Fullscreen));
    }

    [Theory]
    [InlineData(OptionsOrigin.Menu)]
    [InlineData(OptionsOrigin.Geoscape)]
    public void YesKeepsTheDisplay(OptionsOrigin origin)
    {
        var confirm = OpenConfirm(origin);
        // No key answers.
        _harness.Key("keyOk");
        _harness.Key("keyCancel");
        Assert.Same(confirm, _harness.Top);
        _harness.Click(confirm.Yes);
        Assert.Equal((800, 1), (Applied.GetInt("displayWidth"), _saved.Count));
        Assert.Equal(origin == OptionsOrigin.Menu ? 0 : 1, _application.Shows);
        if (origin == OptionsOrigin.Menu) Assert.IsType<MainMenuState>(Assert.Single(_harness.Compositor.States));
    }

    [Fact]
    public void AfterFifteenSecondsTheOldDisplayComesBackAndTheHostIsToldInThatStep()
    {
        var page = Open();
        Options.Set("displayWidth", "800");
        _harness.Click(page.Ok);
        var confirm = Assert.IsType<OptionsConfirmState>(_harness.Top);
        for (var second = 14; second > 0; second--)
        {
            _harness.Advance(1000);
            Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"REVERTING IN 0:{second:00}"), confirm.Timer.Content);
        }
        Assert.Equal(800, _harness.App.WindowMode.Width);
        _harness.Advance(999);
        Assert.Same(confirm, _harness.Top);
        _harness.Advance(1, cycles: 0);
        Assert.Equal(ScreenHostRequest.WindowModeChanged | ScreenHostRequest.MouseCaptureChanged, _harness.Cycle());
        Assert.Equal((640, 640), (_harness.App.WindowMode.Width, _saved[^1].GetInt("displayWidth")));
        Assert.IsType<MainMenuState>(Assert.Single(_harness.Compositor.States));
    }

    [Fact]
    public void TheHostIsAskedForANewWindowOnlyWhenItsModeChanges()
    {
        Open();
        Assert.Equal(ScreenHostRequest.MouseCaptureChanged, _harness.Cycle(OkKey()));
        Open();
        Options.Set("borderless", "true");
        Assert.Equal(ScreenHostRequest.WindowModeChanged | ScreenHostRequest.MouseCaptureChanged, _harness.Cycle(OkKey()));
        Assert.Equal((true, true), (_harness.App.WindowMode.Borderless, _harness.App.WindowMode.Centered));
        Assert.Equal(ScreenHostRequest.None, _harness.Cycle());
    }

    [Fact]
    public void AFullscreenWindowKeepsTheDesktopsSizeAndTheChosenOneIsTheWindows()
    {
        var page = Open(options: UserOptions.Defaults.With("fullscreen", "true").With("geoscapeScale", "4"));
        _harness.App.WindowSized(1920, 1080);
        Options.Set("displayWidth", "800");
        _harness.Click(page.Ok);
        Assert.Equal((1920, 800, 800), (_harness.App.Display.Settings.DisplayWidth, _harness.App.WindowMode.Width, Applied.GetInt("displayWidth")));
        // Half of the desktop.
        Assert.Equal((960, 540), (_harness.Context.BaseWidth, _harness.Context.BaseHeight));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CancelDropsTheDraftAndTheSavedOptionsCount(bool key)
    {
        var page = Open(options: UserOptions.Defaults.With("saveOrder", "1"));
        Options.Set("strafe", "true");
        Options.Set("displayWidth", "800");
        Options.RestartNeeded = true;
        Options.Set("captureMouse", "true");
        Assert.True(_harness.App.MouseCaptured);
        // Changed by a list of saves and saved by nothing.
        _harness.Context.Ui.SetSaveOrder(2);
        Assert.Equal(ScreenHostRequest.MouseCaptureChanged, _harness.Cycle());
        if (key) _harness.Key("keyCancel");
        else _harness.Click(page.Cancel);
        Assert.IsType<MainMenuState>(Assert.Single(_harness.Compositor.States));
        Assert.Empty(_saved);
        Assert.Equal((false, 640, false, 1, false),
            (Applied.GetBool("strafe"), Applied.GetInt("displayWidth"), _harness.App.MouseCaptured, _harness.Context.Ui.SaveOrder, Options.RestartNeeded));
        Assert.Throws<InvalidOperationException>(() => Options.Draft);
    }

    [Fact]
    public void CancelTellsTheHostThatTheMouseIsFreeAgain()
    {
        Open();
        Options.Set("captureMouse", "true");
        Assert.Equal((ScreenHostRequest.MouseCaptureChanged, true), (_harness.Cycle(), _harness.App.MouseCaptured));
        Assert.Equal(ScreenHostRequest.MouseCaptureChanged, _harness.Cycle(Key(unchecked((uint)_harness.Context.Keys["keyCancel"]))));
        Assert.False(_harness.App.MouseCaptured);
    }

    [Fact]
    public void CancelLeavesTheWindowAsThePlayerMadeItMeanwhile()
    {
        var page = Open(options: UserOptions.Defaults.With("allowResize", "true"));
        _harness.Cycle(GameInputEvent.Resize(0, 1, 960, 600));
        _harness.Cycle(Key(ScreenApp.ReturnKey, InputKeyModifiers.LeftAlt));
        _harness.Cycle();
        page.Cancel.MouseClick(InterfaceAction.MouseButton(false, 1, 0, 0));
        Assert.Equal((960, true, true), (Applied.GetInt("displayWidth"), Applied.GetBool("fullscreen"), _harness.App.WindowMode.Fullscreen));
    }

    [Fact]
    public void WhatThePlayerChangesInTheRunningApplicationIsInTheDraft()
    {
        Open(options: UserOptions.Defaults.With("allowResize", "true"));
        Options.Set("displayWidth", "800");
        Options.Set("captureMouse", "true");
        // Ctrl+G turns it off again; a resize is the size chosen from then on.
        _harness.Cycle(Key('g', InputKeyModifiers.LeftControl));
        _harness.Cycle(GameInputEvent.Resize(0, 1, 960, 600));
        var draft = Options.Draft;
        Assert.Equal((false, 960, 600), (draft.GetBool("captureMouse"), draft.GetInt("displayWidth"), draft.GetInt("displayHeight")));
        // The window has that size already, so nothing is asked.
        Assert.Equal(OptionsOutcome.Applied, Options.Apply(OptionsOrigin.Menu));
    }

    [Fact]
    public void AWindowResizedWhileThePageIsOpenCentresIt()
    {
        var page = Open(options: UserOptions.Defaults.With("allowResize", "true").With("geoscapeScale", "4"));
        Assert.Equal((320, 0, 0), (_harness.Context.BaseWidth, page.Window.X, page.Window.Y));
        _harness.Cycle(GameInputEvent.Resize(0, 1, 960, 600));
        Assert.Equal((480, 300), (_harness.Context.BaseWidth, _harness.Context.BaseHeight));
        Assert.Equal((80, 50), (page.Window.X, page.Window.Y));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AWindowResizedWhileItsDisplayIsAskedAboutKeepsItsSize(bool answered)
    {
        var page = Open(options: UserOptions.Defaults.With("allowResize", "true"));
        Options.Set("displayWidth", "800");
        Options.Set("useScaleFilter", "true");
        _harness.Click(page.Ok);
        ErrorMessageStateTests.OpenWindow(_harness);
        var confirm = Assert.IsType<OptionsConfirmState>(_harness.Top);
        _harness.Cycle(GameInputEvent.Resize(0, 1, 960, 600));
        Assert.Same(confirm, _harness.Top);
        if (answered) _harness.Click(confirm.No);
        else for (var second = 0; second < 15 && _harness.Top == confirm; second++) _harness.Advance(1000);
        Assert.IsType<MainMenuState>(Assert.Single(_harness.Compositor.States));
        Assert.Equal((960, 600, false), (Applied.GetInt("displayWidth"), Applied.GetInt("displayHeight"), Applied.GetBool("useScaleFilter")));
        Assert.Equal((960, 600, false), (_saved[^1].GetInt("displayWidth"), _saved[^1].GetInt("displayHeight"), _saved[^1].GetBool("useScaleFilter")));
        Assert.Equal((960, 600), (_harness.App.WindowMode.Width, _harness.App.WindowMode.Height));
    }

    [Fact]
    public void ASizeTheWindowTakesLateIsNotThePlayersAndNoBringsTheOldOneBack()
    {
        var page = Open(options: UserOptions.Defaults.With("allowResize", "true"));
        Options.Set("displayWidth", "800");
        _harness.Click(page.Ok);
        // SDL_SyncWindow gave up before the window had its size, which comes as an event.
        _harness.App.WindowSized(640, 400, settled: false);
        Assert.Equal((800, 800), (Applied.GetInt("displayWidth"), _harness.App.WindowMode.Width));
        _harness.Cycle(GameInputEvent.Resize(0, 1, 800, 400));
        Assert.Equal((800, 800), (Applied.GetInt("displayWidth"), _harness.App.Display.Settings.DisplayWidth));
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Click(Assert.IsType<OptionsConfirmState>(_harness.Top).No);
        Assert.Equal((640, 640), (Applied.GetInt("displayWidth"), _harness.App.WindowMode.Width));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheOldDisplayComesBackInABattleWithTheBattlesBase(bool answered)
    {
        var page = Open(OptionsOrigin.Battlescape, battleDepth: 0, UserOptions.Defaults.With("geoscapeScale", "1").With("battlescapeScale", "2"));
        Options.Set("displayWidth", "800");
        _harness.Click(page.Ok);
        ErrorMessageStateTests.OpenWindow(_harness);
        if (answered) _harness.Click(Assert.IsType<OptionsConfirmState>(_harness.Top).No);
        else for (var second = 0; second < 15 && _application.Shows == 0; second++) _harness.Advance(1000);
        Assert.Equal((1, 640), (_application.Shows, Applied.GetInt("displayWidth")));
        Assert.Equal((640, 400), (_harness.Context.BaseWidth, _harness.Context.BaseHeight));
    }

    [Fact]
    public void AnInputFromOutsideTheHostsPollHasItsRequestReturnedByTheNextStep()
    {
        Open();
        Options.Set("displayWidth", "800");
        _harness.App.SendInput(OkKey());
        // The press waits for its text until the next event.
        _harness.App.SendInput(OkKey() with { Kind = GameInputEventKind.KeyReleased });
        Assert.IsType<OptionsConfirmState>(_harness.Top);
        Assert.Equal(ScreenHostRequest.WindowModeChanged | ScreenHostRequest.MouseCaptureChanged, _harness.App.BeginCycle());
        Assert.Equal(ScreenHostRequest.None, _harness.Cycle());
    }

    [Fact]
    public void AnOkAfterAltEnterGivesTheWindowTheModeOfTheOptions()
    {
        Open();
        _harness.Cycle(Key(ScreenApp.ReturnKey, InputKeyModifiers.LeftAlt));
        Assert.True(_harness.App.WindowMode.Fullscreen);
        // Options::newFullscreen, which the key does not change.
        Assert.False(Options.Draft.GetBool("fullscreen"));
        Options.Apply(OptionsOrigin.Menu);
        Assert.False(_harness.App.WindowMode.Fullscreen);
    }

    [Theory]
    [InlineData(OptionsOrigin.Menu, 1)]
    [InlineData(OptionsOrigin.Geoscape, 0)]
    public void AnOptionThatNeedsTheContentAgainRestartsFromTheMainMenuOnly(OptionsOrigin origin, int restarts)
    {
        var page = Open(origin);
        Options.RestartNeeded = true;
        // No confirmation comes before a restart.
        if (origin == OptionsOrigin.Menu) Options.Set("displayWidth", "800");
        _harness.Click(page.Ok);
        Assert.Equal((restarts, 1 - restarts, true, 1), (_application.Restarts, _application.Shows, Options.RestartNeeded, _saved.Count));
        Assert.IsNotType<OptionsConfirmState>(_harness.Top);
    }

    [Fact]
    public void ThePageIsCentredAgainWhenTheBaseChanges()
    {
        var page = Open();
        Options.Set("geoscapeScale", "1");
        Options.Set("displayWidth", "800");
        _harness.Click(page.Ok);
        Assert.Equal((80, 50), (page.Window.X, page.Window.Y));
        Assert.Equal((132, 100), (((OptionsConfirmState)_harness.Top).Window.X, ((OptionsConfirmState)_harness.Top).Window.Y));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TheDefaultsAreAppliedWithoutTheDisplaysQuestion(bool key, bool developer)
    {
        var stored = UserOptions.Defaults.With("displayWidth", "800").With("strafe", "true").WithRecommendedOptionsWereSet(true)
            .WithUnrecognized(new Dictionary<string, string> { ["otherFork"] = "1" });
        var page = Open(options: stored);
        Options.Set("mousewheelSpeed", "7");
        _harness.Click(page.Defaults);
        ErrorMessageStateTests.OpenWindow(_harness);
        var question = Assert.IsType<OptionsDefaultsState>(_harness.Top);
        _harness.Context.Modifiers = developer ? InputKeyModifiers.LeftControl : InputKeyModifiers.None;
        if (key) _harness.Key("keyOk");
        else _harness.Click(question.Yes);
        Assert.IsType<MainMenuState>(Assert.Single(_harness.Compositor.States));
        var saved = Assert.Single(_saved);
        Assert.Empty(saved.Unrecognized);
        Assert.False(saved.RecommendedOptionsWereSet);
        Assert.Equal(640, _harness.App.WindowMode.Width);
        var changed = saved.ToTextMap().Where(static option => UserOptions.Defaults.Get(option.Key) != option.Value)
            .Select(static option => option.Key + "=" + option.Value).Order(StringComparer.Ordinal);
        Assert.Equal(developer
            ?
            [
                "alienBleeding=true", "autosave=false", "battleAutoEnd=true", "battleFireSpeed=16", "battleNewPreviewPath=3", "battleNotifyDeath=true",
                "battleUFOExtenderAccuracy=true", "battleXcomSpeed=1", "debug=true", "disableAutoEquip=true", "keyFps=0", "language=en-US", "musicVolume=15",
                "playIntro=false", "showFundsOnGeoscape=true", "showMoreStatsInInventoryView=true", "skipNextTurnScreen=true", "soundVolume=15", "strafe=true", "uiVolume=15",
            ]
            // The language loaded, as after every start.
            : ["language=en-US"], changed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithoutTheDefaultsThePageGoesOn(bool key)
    {
        var page = Open();
        Options.Set("strafe", "true");
        _harness.Click(page.Defaults);
        ErrorMessageStateTests.OpenWindow(_harness);
        if (key) _harness.Key("keyCancel");
        else _harness.Click(((OptionsDefaultsState)_harness.Top).No);
        Assert.Same(page, _harness.Top);
        Assert.True(Options.Draft.GetBool("strafe"));
        Assert.Empty(_saved);
    }

    private static string Snapshot(string name) => TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", name);

    private static GameInputEvent Key(uint key, InputKeyModifiers modifiers = InputKeyModifiers.None) =>
        GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, key, modifiers, false);

    private GameInputEvent OkKey() => Key(unchecked((uint)_harness.Context.Keys["keyOk"]));

    private IEnumerable<string> Lines() => _harness.Dump().Split('\n').Where(static line => line.StartsWith('#'));

    private TestPage Open(OptionsOrigin origin = OptionsOrigin.Menu, int? battleDepth = null, UserOptions? options = null)
    {
        _saved.Clear();
        _stored = options ?? UserOptions.Defaults;
        _harness = new ScreenHarness(strings: Strings, options: _stored);
        _application.Options = new GameOptions(_harness.App, () => _stored, _saved.Add);
        _harness.Push(context => new MainMenuState(context, _application));
        Options.Begin();
        var page = _harness.Push(context => new TestPage(context, _application, origin, battleDepth));
        ErrorMessageStateTests.OpenWindow(_harness);
        return page;
    }

    private OptionsConfirmState OpenConfirm(OptionsOrigin origin = OptionsOrigin.Menu)
    {
        var page = Open(origin);
        Options.Set("displayWidth", "800");
        _harness.Click(page.Ok);
        var confirm = Assert.IsType<OptionsConfirmState>(_harness.Top);
        Assert.Equal("REVERTING IN 0:15", confirm.Timer.Content);
        // It counts while the window opens, which the helper gives two seconds.
        ErrorMessageStateTests.OpenWindow(_harness);
        return confirm;
    }

    /// <summary>A page with two surfaces of its own.</summary>
    private sealed class TestPage : OptionsBaseState
    {
        public TestPage(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth)
            : base(context, application, origin, battleDepth)
        {
            SetCategory(Video);
            First = new TextButton(60, 16, 100, 20);
            Second = new TextButton(60, 16, 160, 20);
            Add(First, "button", "optionsMenu");
            Add(Second, "button", "optionsMenu");
            CenterAllSurfaces();
            AddTooltip(First, "STR_FIRST_DESC");
            AddTooltip(Second, "STR_SECOND_DESC");
        }

        public TextButton First { get; }

        public TextButton Second { get; }
    }
}
