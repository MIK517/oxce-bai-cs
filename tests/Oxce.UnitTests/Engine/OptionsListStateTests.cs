using System.Globalization;
using System.Text.RegularExpressions;
using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The options' two lists: the controls and the advanced options (Phase 8 branch 2 S12).</summary>
public sealed class OptionsListStateTests
{
    private const uint Escape = 27;

    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_YES"] = "YES",
        ["STR_NO"] = "NO",
        ["STR_ENGINE_OXC"] = "OXC",
        ["STR_ENGINE_OXCE"] = "OXCE",
        ["STR_ENGINE_BOXCE"] = "BOXCE",
    };

    private readonly MenuApplication _application = new();
    private readonly List<UserOptions> _saved = [];
    // The host's set-options action: what it was asked, and its answer.
    private readonly List<UserOptions> _asked = [];
    private string? _refusal;
    private ScreenHarness _harness = null!;
    private UserOptions _stored = UserOptions.Defaults;

    private GameOptions Options => _application.Options;

    [Fact]
    public void TheControlsPageIsTheReferencesLayout()
    {
        var page = Open(Controls);
        Assert.Null(page.Port);
        Assert.Equal(
        [
            "button TextButton 94,8 70x16 visible color=78 OXC",
            "button TextButton 168,8 70x16 visible color=78 OXCE",
            "button TextButton 242,8 70x16 visible color=78 BOXCE",
            "optionLists TextList 94,26 200x120 visible color=79",
        ], Lines());
        Assert.Equal((true, true, 94 + 152), (page.List.WordWrap, page.List.Selectable, page.List.GetColumnX(1)));
        Assert.Equal(((byte)80, (byte)79), (page.List.Cell(0, 0).Color, page.List.Cell(1, 0).Color));
        _harness.MatchSnapshot(Snapshot("OptionsControls.png"));
        _harness.Move(page.List.X + 5, page.List.Y + 5);
        Assert.Equal("STR_CONTROLS_DESC", page.Tooltip.Content);
        _harness.Move(300, 160);
        Assert.Equal("", page.Tooltip.Content);
    }

    /// <summary>But for the four owners' buttons in the room of three, as the port has options of its own here.</summary>
    [Fact]
    public void TheAdvancedPageIsTheReferencesLayoutWithTheFixedOptionsGreyed()
    {
        _application.FixedOptions.Add("autosave");
        var page = Open(Advanced);
        Assert.Equal(
        [
            "button TextButton 94,8 53x16 visible color=82 OXC",
            "button TextButton 149,8 53x16 visible color=82 OXCE",
            "button TextButton 204,8 53x16 visible color=82 BOXCE",
            "button TextButton 259,8 53x16 visible color=82 C# PORT",
            "optionLists TextList 94,26 200x120 visible color=83",
        ], Lines());
        // The right column is as wide as the wider of YES and NO, and two pixels.
        var text = new Text(100, 9);
        text.InitText(_harness.Context.Content.GetFont("FONT_BIG"), _harness.Context.Content.GetFont("FONT_SMALL"), _harness.Context.Language!, _harness.Context.Ui);
        text.SetText("YES");
        var yes = text.GetTextWidth();
        text.SetText("NO");
        Assert.NotEqual(yes, text.GetTextWidth());
        Assert.Equal(94 + 200 - Math.Max(yes, text.GetTextWidth()) - 2, page.List.GetColumnX(1));
        Assert.Equal(TextHorizontalAlign.Right, page.List.Cell(1, 1).Align);
        var (grey, normal) = (Row(page, "autosave"), Row(page, "autosaveFrequency"));
        Assert.Equal(((byte)84, (byte)90, (byte)90, (byte)83, (byte)83),
            (page.List.Cell(0, 0).Color, page.List.Cell(grey, 0).Color, page.List.Cell(grey, 1).Color, page.List.Cell(normal, 0).Color, page.List.Cell(normal, 1).Color));
        _harness.MatchSnapshot(Snapshot("OptionsAdvanced.png"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachOwnersOptionsAreGroupedByTheirCategoryInTheCatalogsOrder(bool keys)
    {
        OptionsListState page = keys ? Open(Controls) : Open(Advanced);
        string[] categories = keys
            ? ["STR_GENERAL", "STR_GEOSCAPE", "STR_BASESCAPE", "STR_BATTLESCAPE"]
            : ["STR_GENERAL", "STR_GEOSCAPE", "STR_BASESCAPE", "STR_BATTLESCAPE", "STR_AI", "STR_AUTO", "PORT_AUDIO"];
        var shown = 0;
        (TextButton? Button, UserOptionOwner Owner)[] owners = [(page.Extended, UserOptionOwner.Extended), (page.Port, UserOptionOwner.Port), (page.Other, UserOptionOwner.Other), (page.OpenXcom, UserOptionOwner.OpenXcom)];
        foreach (var (button, owner) in owners)
        {
            if (button is null) continue;
            page.List.ScrollTo(3);
            _harness.Click(button);
            Assert.Equal(0, page.List.Scroll);
            var expected = new List<string>();
            foreach (var category in categories)
            {
                var names = UserOptionCatalog.All.Where(info => info.Owner == owner && info.Category == category && info.Description.Length != 0 && info.Type == UserOptionType.KeyBinding == keys)
                    .Select(static info => PortStrings.English.GetValueOrDefault(info.Description, info.Description)).ToList();
                if (names.Count == 0) continue;
                if (expected.Count != 0) expected.Add("");
                expected.Add(PortStrings.English.GetValueOrDefault(category, category));
                expected.AddRange(names);
                shown += names.Count;
            }
            Assert.Equal(expected, Enumerable.Range(0, page.List.TextRowCount).Select(row => page.List.GetCellText(row, 0)));
        }
        // None of the kind is left out of every list but the hidden ones.
        Assert.Equal(UserOptionCatalog.All.Count(info => info.Type == UserOptionType.KeyBinding == keys && info.Description.Length != 0 && info.Category != "HIDDEN"), shown);
    }

    [Fact]
    public void AClickWaitsForAKeyAndARightClickUnbinds()
    {
        var page = Open(Controls);
        var (ok, cancel) = (Row(page, "keyOk"), Row(page, "keyCancel"));
        Assert.Equal(("Return", "Escape"), (page.List.GetCellText(ok, 1), page.List.GetCellText(cancel, 1)));
        // Without a choice a key binds nothing.
        _harness.KeyCode('x');
        Assert.Equal(13, Options.Draft.GetKey("keyOk"));

        ClickRow(page, ok);
        AssertChosen(page, ok, true);
        _harness.KeyCode(0x4000004B);
        AssertChosen(page, ok, false);
        Assert.Equal((280, "Page Up", 13), (Options.Draft.GetKey("keyOk"), page.List.GetCellText(ok, 1), _harness.App.Options.GetKey("keyOk")));
        _harness.KeyCode('y');
        Assert.Equal(280, Options.Draft.GetKey("keyOk"));

        // The same row ends the choice, with either button, and another takes it.
        ClickRow(page, ok);
        ClickRow(page, ok);
        AssertChosen(page, ok, false);
        ClickRow(page, ok);
        ClickRow(page, ok, 3);
        AssertChosen(page, ok, false);
        Assert.Equal(280, Options.Draft.GetKey("keyOk"));
        ClickRow(page, ok);
        ClickRow(page, cancel);
        AssertChosen(page, ok, false);
        AssertChosen(page, cancel, true);
        // A title ends it, and cannot be chosen itself.
        ClickRow(page, 0);
        AssertChosen(page, cancel, false);
        _harness.KeyCode('z');
        Assert.Equal((280, 27), (Options.Draft.GetKey("keyOk"), Options.Draft.GetKey("keyCancel")));

        // The middle button does nothing, with a choice or without.
        ClickRow(page, ok, 2);
        AssertChosen(page, ok, false);
        Assert.Equal((280, "Page Up"), (Options.Draft.GetKey("keyOk"), page.List.GetCellText(ok, 1)));
        ClickRow(page, cancel);
        ClickRow(page, cancel, 2);
        AssertChosen(page, cancel, true);
        ClickRow(page, ok, 2);
        AssertChosen(page, cancel, true);
        Assert.Equal((280, 27), (Options.Draft.GetKey("keyOk"), Options.Draft.GetKey("keyCancel")));
        ClickRow(page, ok, 3);
        AssertChosen(page, ok, false);
        AssertChosen(page, cancel, false);
        Assert.Equal((0, ""), (Options.Draft.GetKey("keyOk"), page.List.GetCellText(ok, 1)));
    }

    [Theory]
    [InlineData(0x400000E1)]
    [InlineData(0x400000E5)]
    [InlineData(0x400000E0)]
    [InlineData(0x400000E4)]
    [InlineData(0x400000E2)]
    [InlineData(0x400000E6)]
    // A key SDL 1.2 has no code for.
    [InlineData(0x40000200)]
    [InlineData(0)]
    public void AModifierOrAnUnknownKeyEndsTheChoiceUnbound(uint key)
    {
        var page = Open(Controls);
        var row = Row(page, "keyOk");
        ClickRow(page, row);
        _harness.KeyCode(key);
        AssertChosen(page, row, false);
        Assert.Equal((13, "Return"), (Options.Draft.GetKey("keyOk"), page.List.GetCellText(row, 1)));
    }

    [Theory]
    [InlineData(OptionsOrigin.Menu)]
    [InlineData(OptionsOrigin.Geoscape)]
    public void EnterIsBoundAndPressesOk(OptionsOrigin origin)
    {
        var page = Open(Controls, origin: origin);
        ClickRow(page, Row(page, "keyCancel"));
        _harness.KeyCode(ScreenApp.ReturnKey);
        Assert.Equal((13, 13), (Assert.Single(_saved).GetKey("keyCancel"), _harness.App.Options.GetKey("keyCancel")));
        // A running campaign's host takes the keys, which its clients get when it is shown again.
        Assert.Equal(origin == OptionsOrigin.Menu ? [] : [13], _asked.Select(static options => options.GetKey("keyCancel")));
        Assert.Equal(origin == OptionsOrigin.Menu ? 0 : 1, _application.Shows);
        if (origin == OptionsOrigin.Menu) Assert.IsType<MainMenuState>(_harness.Top);
    }

    [Fact]
    public void EscapeIsBoundAndPressesCancelWhichDropsIt()
    {
        var page = Open(Controls);
        ClickRow(page, Row(page, "keyOk"));
        _harness.KeyCode(Escape);
        Assert.IsType<MainMenuState>(_harness.Top);
        Assert.Empty(_saved);
        Assert.Equal(13, _harness.App.Options.GetKey("keyOk"));
    }

    [Theory]
    [InlineData(Escape, 27)]
    [InlineData(13u, 13)]
    public void WithAModifierHeldSinceTheClickThePagesKeysAreOnlyBound(uint key, int bound)
    {
        var page = Open(Controls);
        ClickRow(page, Row(page, "keyFps"));
        _harness.KeyCode(key, InputKeyModifiers.Shift);
        Assert.Same(page, _harness.Top);
        Assert.Equal(bound, Options.Draft.GetKey("keyFps"));
        Assert.Empty(_saved);
    }

    [Fact]
    public void AltEnterIsBoundAsEnterAndChangesTheWindow()
    {
        var page = Open(Controls);
        ClickRow(page, Row(page, "keyFps"));
        _harness.KeyCode(ScreenApp.ReturnKey, InputKeyModifiers.Alt);
        Assert.Same(page, _harness.Top);
        Assert.Equal((13, true), (Options.Draft.GetKey("keyFps"), _harness.App.Options.GetBool("fullscreen")));
    }

    [Fact]
    public void CtrlGIsBoundAsGAndCapturesTheMouse()
    {
        var page = Open(Controls);
        ClickRow(page, Row(page, "keyFps"));
        _harness.KeyCode('g', InputKeyModifiers.Control);
        Assert.Same(page, _harness.Top);
        Assert.Equal(('g', "G", true, true),
            (Options.Draft.GetKey("keyFps"), page.List.GetCellText(Row(page, "keyFps"), 1), _harness.App.Options.GetBool("captureMouse"), Options.Draft.GetBool("captureMouse")));
    }

    [Theory]
    [InlineData("keyOk", 13u, true)]
    [InlineData("keyCancel", Escape, false)]
    public void APageOpenedAfterAKeyWasBoundKeepsTheKeysInForce(string id, uint inForce, bool saves)
    {
        var page = Open(Controls);
        ClickRow(page, Row(page, id));
        _harness.KeyCode('x');
        Assert.Equal('x', Options.Draft.GetKey(id));
        _harness.Click(page.Advanced);
        var advanced = Assert.IsType<OptionsAdvancedState>(_harness.Top);
        _harness.KeyCode('x');
        Assert.Same(advanced, _harness.Top);
        Assert.Empty(_saved);
        _harness.KeyCode(inForce);
        Assert.IsType<MainMenuState>(_harness.Top);
        Assert.Equal(saves ? ['x'] : [], _saved.Select(options => options.GetKey(id)));
    }

    [Fact]
    public void AnotherListEndsTheChoice()
    {
        var page = Open(Controls);
        ClickRow(page, Row(page, "keyOk"));
        _harness.Click(page.Extended);
        var before = Options.Draft;
        _harness.KeyCode('x');
        Assert.Equal(before.ToTextMap(), Options.Draft.ToTextMap());
        Assert.All(Enumerable.Range(0, page.List.TextRowCount), row => Assert.NotEqual((byte)81, page.List.Cell(row, 0).Color));
    }

    [Fact]
    public void EachFlagIsTurnedByEitherButton()
    {
        foreach (var (owner, info) in Listed(UserOptionType.Boolean))
        {
            var page = Open(Advanced);
            _harness.Click(owner(page));
            var row = Row(page, info.Id);
            var before = UserOptions.Defaults.GetBool(info.Id);
            foreach (var (button, value) in new[] { ((byte)1, !before), ((byte)3, before) })
            {
                ClickRow(page, row, button);
                Assert.Equal((value, value ? "YES" : "NO"), (Options.Draft.GetBool(info.Id), page.List.GetCellText(row, 1)));
            }
            ClickRow(page, row, 2);
            Assert.Equal(before, Options.Draft.GetBool(info.Id));
            Assert.Equal(info.Id == "lazyLoadResources" && before, Options.RestartNeeded);
        }
    }

    [Fact]
    public void EachNumberHasItsRangeAndStep()
    {
        var ranges = new Dictionary<string, (int Minimum, int Maximum, int Step)>
        {
            ["autosaveFrequency"] = (1, 5, 1),
            ["mousewheelSpeed"] = (1, 7, 1),
            ["changeValueByMouseWheel"] = (0, 100, 10),
            ["FPS"] = (0, 120, 10),
            ["FPSInactive"] = (10, 120, 10),
            ["battleExplosionHeight"] = (0, 3, 1),
            ["autosaveSlots"] = (1, 10, 1),
            ["oxceGeoAutosaveFrequency"] = (0, 10, 1),
            ["oxceGeoAutosaveSlots"] = (1, 10, 1),
            ["oxceInterceptTableSize"] = (8, 80, 4),
            ["oxceInterceptGuiMaintenanceTime"] = (0, 2, 1),
            ["oxceShowETAMode"] = (0, 2, 1),
            ["oxceResearchScrollSpeed"] = (1, 10, 1),
            ["oxceResearchScrollSpeedWithCtrl"] = (5, 50, 5),
            ["oxceManufactureScrollSpeed"] = (1, 10, 1),
            ["oxceManufactureScrollSpeedWithCtrl"] = (5, 50, 5),
            ["oxceWoundedDefendBaseIf"] = (0, 100, 10),
            ["oxceNightVisionColor"] = (1, 15, 1),
            ["oxceAutoNightVisionThreshold"] = (0, 15, 1),
            ["oxceShowAccuracyOnCrosshair"] = (0, 2, 1),
            ["oxceReactionFireThreshold"] = (0, 100, 5),
            ["oxceCrashedOrLanded"] = (0, 2, 1),
            ["displayHiddenAlienActivity"] = (0, 2, 1),
            ["shootingSpreadMode"] = (0, 2, 1),
            ["battleRealisticShotDispersion"] = (0, 1, 1),
            ["battleRealisticCoverEfficiency"] = (0, 4, 1),
            ["battleThrownSpeed"] = (0, 20, 1),
            ["battleTerrainSquishyness"] = (0, 5, 1),
            ["oxceFOW"] = (0, 2, 1),
            ["oxceFOWColor"] = (1, 15, 1),
            ["preprimeGrenades"] = (0, 3, 1),
            ["portOthersPlayPress"] = (0, 2, 1),
            ["portAmbienceVolume"] = (0, 100, 5),
            ["brutalAI"] = (0, 2, 1),
            ["brutalCivilians"] = (0, 2, 1),
            ["aiCheatMode"] = (-1, 2, 1),
        };
        var listed = Listed(UserOptionType.Number).ToList();
        Assert.Equal(ranges.Keys.Order(StringComparer.Ordinal), listed.Select(static entry => entry.Info.Id).Order(StringComparer.Ordinal));
        foreach (var (owner, info) in listed)
        {
            var (minimum, maximum, step) = ranges[info.Id];
            // Up past the end and down past the other, then a step inside.
            Check(maximum, 1, minimum);
            Check(minimum, 3, maximum);
            Check(minimum, 1, minimum + step);
            Check(maximum, 3, maximum - step);

            void Check(int from, byte button, int to)
            {
                var page = Open(Advanced, UserOptions.Defaults.With(info.Id, Invariant(from)));
                _harness.Click(owner(page));
                var row = Row(page, info.Id);
                Assert.Equal(Invariant(from), page.List.GetCellText(row, 1));
                ClickRow(page, row, button);
                Assert.Equal((info.Id, to, Invariant(to)), (info.Id, Options.Draft.GetInt(info.Id), page.List.GetCellText(row, 1)));
            }
        }
    }

    [Theory]
    [InlineData("oxceNightVisionColor")]
    [InlineData("oxceFOWColor")]
    public void WithTftdTheTwoColoursPassOverEightAndTen(string id)
    {
        Assert.Equal([2, 3, 4, 5, 6, 7, 9, 11, 12, 13, 14, 15, 16, 2], Walk(1, up: true));
        Assert.Equal([16, 15, 14, 13, 12, 11, 9, 7, 6, 5, 4, 3, 2, 16], Walk(2, up: false));
        // The page asks whether the mod is on.
        _application.ActiveMods.Add("xcom2");
        var page = Open(Advanced, UserOptions.Defaults.With(id, "7"));
        _harness.Click(UserOptionCatalog.All.Single(info => info.Id == id).Owner == UserOptionOwner.Extended ? page.Extended : page.Other);
        ClickRow(page, Row(page, id));
        Assert.Equal(9, Options.Draft.GetInt(id));

        IEnumerable<int> Walk(int value, bool up)
        {
            for (var click = 0; click < 14; click++) yield return value = OptionsAdvancedState.Step(id, value, up, tftd: true);
        }
    }

    [Theory]
    [InlineData("oxceNightVisionColor", false)]
    [InlineData("oxceFOWColor", false)]
    [InlineData("autosaveSlots", true)]
    public void WithoutTftdAndForTheOtherNumbersEightAndTenAreNotPassedOver(string id, bool tftd)
    {
        Assert.Equal([8, 9, 10], [Step(7, true), Step(8, true), Step(9, true)]);
        Assert.Equal([9, 8, 7], [Step(10, false), Step(9, false), Step(8, false)]);
        if (tftd) _application.ActiveMods.Add("xcom2");
        var page = Open(Advanced, UserOptions.Defaults.With(id, "7"));
        _harness.Click(Button(UserOptionCatalog.All.Single(info => info.Id == id).Owner)(page));
        ClickRow(page, Row(page, id));
        Assert.Equal(8, Options.Draft.GetInt(id));

        int Step(int value, bool up) => OptionsAdvancedState.Step(id, value, up, tftd);
    }

    [Theory]
    [InlineData("autosave")]
    [InlineData("autosaveFrequency")]
    public void AnOptionTheModsFixStays(string id)
    {
        _application.FixedOptions.Add(id);
        var page = Open(Advanced);
        var (row, before) = (Row(page, id), page.List.GetCellText(Row(page, id), 1));
        // One after the other, as two changes would cancel out.
        foreach (var button in new byte[] { 1, 3 })
        {
            ClickRow(page, row, button);
            Assert.Equal((UserOptions.Defaults.Get(id), before), (Options.Draft.Get(id), page.List.GetCellText(row, 1)));
        }
    }

    [Fact]
    public void TheTooltipIsTheRowsOption()
    {
        var page = Open(Advanced);
        MoveTo(page, Row(page, "autosave"));
        Assert.Equal("STR_AUTOSAVE_DESC", page.Tooltip.Content);
        MoveTo(page, 0);
        Assert.Equal("", page.Tooltip.Content);
        MoveTo(page, Row(page, "FPS"));
        Assert.Equal("STR_FPS_LIMIT_DESC", page.Tooltip.Content);
        _harness.Move(300, 160);
        Assert.Equal("", page.Tooltip.Content);
    }

    [Fact]
    public void ThePortsOwnOptionsHaveAListOfTheirOwnWithThePortsTexts()
    {
        _application.SoundFonts = ["GeneralUser-GS.sf2"];
        var page = OpenPort();
        Assert.Equal(UserOptionCatalog.PortOnly.Count, Enumerable.Range(0, page.List.TextRowCount).Count(row => page.OptionAt(row) is not null));
        foreach (var (id, text, value) in new[]
        {
            (UserOptionCatalog.OthersPlayPressId, "PORT_OTHERS_PLAY_PRESS", "1"), (UserOptionCatalog.SoundFontId, "PORT_SOUND_FONT", "System"),
            (UserOptionCatalog.AmbienceVolumeId, "PORT_AMBIENCE_VOLUME", "100"), (UserOptionCatalog.OriginalSampleSpeedId, "PORT_ORIGINAL_SAMPLE_SPEED", "NO"),
        })
        {
            var row = Row(page, id);
            MoveTo(page, row);
            Assert.Equal((PortStrings.English[text], value, PortStrings.English[text + "_DESC"]), (page.List.GetCellText(row, 0), page.List.GetCellText(row, 1), page.Tooltip.Content));
            AssertFits(page);
        }
        _harness.Move(300, 160);
        page.List.ScrollTo(0);
        _harness.MatchSnapshot(Snapshot("OptionsPort.png"));
        // No other list has one of them.
        foreach (var button in new[] { page.OpenXcom, page.Extended, page.Other })
        {
            _harness.Click(button);
            Assert.DoesNotContain(Enumerable.Range(0, page.List.TextRowCount), row => page.OptionAt(row)?.Id.StartsWith("port", StringComparison.Ordinal) == true);
        }
    }

    /// <summary>The system's instruments, the files of the user's folder, and a chosen one that is not among them: a click takes the next, a right click the one before.</summary>
    [Fact]
    public void TheSoundFontIsChosenFromTheUsersFilesAndNeedsARestart()
    {
        _application.SoundFonts = ["a.sf2", "b.sf2"];
        var page = OpenPort();
        var row = Row(page, UserOptionCatalog.SoundFontId);
        Assert.False(Options.RestartNeeded);
        Assert.Equal([("a.sf2", "a.sf2"), ("b.sf2", "b.sf2"), ("", "System"), ("b.sf2", "b.sf2")], new byte[] { 1, 1, 1, 3 }.Select(Click));
        Assert.True(Options.RestartNeeded);
        ClickRow(page, row, 2);
        Assert.Equal("b.sf2", Options.Draft.GetString("portSoundFont"));
        _harness.Click(page.Ok);
        Assert.Equal((1, "b.sf2"), (_application.Restarts, Assert.Single(_saved).GetString("portSoundFont")));

        var elsewhere = Path.Combine("folder", "c.sf2");
        Assert.Equal(["folder/c.sf2", "System", "a.sf2", "b.sf2", "folder/c.sf2"], Fonts(elsewhere));
        Assert.Equal(elsewhere, Options.Draft.GetString("portSoundFont"));
        // One of the same name elsewhere, and one in no folder.
        Assert.Equal(["folder/a.sf2", "System", "a.sf2", "b.sf2", "folder/a.sf2"], Fonts(Path.Combine("folder", "a.sf2")));
        var root = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "a.sf2");
        Assert.Equal([root, "System", "a.sf2", "b.sf2", root], Fonts(root));
        // The system's instruments by their name are the first entry too.
        foreach (var system in new[] { "system", "System" }) Assert.Equal(["System", "a.sf2", "b.sf2", "System", "a.sf2"], Fonts(system));
        // The same file where the system does not tell the cases apart, else one that is not there.
        Assert.Equal(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? ["b.sf2", "System", "a.sf2", "b.sf2", "System"] : ["B.SF2", "System", "a.sf2", "b.sf2", "B.SF2"], Fonts("B.SF2"));

        (string, string) Click(byte button)
        {
            ClickRow(page, row, button);
            return (Options.Draft.GetString("portSoundFont"), page.List.GetCellText(row, 1));
        }

        List<string> Fonts(string chosen)
        {
            page = OpenPort(UserOptions.Defaults.With("portSoundFont", chosen));
            row = Row(page, UserOptionCatalog.SoundFontId);
            var shown = new List<string> { page.List.GetCellText(row, 1) };
            for (var click = 0; click < 4; click++) shown.Add(Click(1).Item2);
            return shown;
        }
    }

    [Fact]
    public void ALongFontsNameLosesItsMiddleAndLeavesHalfOfTheListToTheOptionsNames()
    {
        var font = $"The first version of a font with a very long name {new string('x', 60)} 2.0.sf2";
        _application.SoundFonts = [font];
        var page = OpenPort(UserOptions.Defaults.With("portSoundFont", font));
        var row = Row(page, UserOptionCatalog.SoundFontId);
        var shown = page.List.GetCellText(row, 1);
        Assert.StartsWith("The first", shown, StringComparison.Ordinal);
        Assert.Contains("...", shown, StringComparison.Ordinal);
        Assert.EndsWith("2.0.sf2", shown, StringComparison.Ordinal);
        Assert.Equal((94 + 100, 100, 1), (page.List.GetColumnX(1), page.List.Cell(row, 1).Width, page.List.Cell(row, 1).LineCount));
        Assert.InRange(page.List.Cell(row, 1).GetTextWidth(), 80, 100);
        ClickRow(page, row);
        ClickRow(page, row);
        Assert.Equal((font, shown), (Options.Draft.GetString("portSoundFont"), page.List.GetCellText(row, 1)));
        // The other lists have their own room again.
        _harness.Click(page.OpenXcom);
        Assert.True(page.List.GetColumnX(1) > 94 + 150);
    }

    /// <summary>A system without instruments is told by the row, and both texts name the folder for the player's own. With nothing to choose a click changes nothing.</summary>
    [Fact]
    public void ASystemWithoutInstrumentsIsToldByTheRowAndItsTooltip()
    {
        _application.HasSystemInstruments = false;
        var page = OpenPort();
        var row = Row(page, UserOptionCatalog.SoundFontId);
        ClickRow(page, row);
        Assert.Equal(("None (no MIDI)", PortStrings.English["PORT_SOUND_FONT_NONE_DESC"], false), (page.List.GetCellText(row, 1), page.Tooltip.Content, Options.RestartNeeded));
        AssertFits(page);
        foreach (var id in new[] { "PORT_SOUND_FONT_DESC", "PORT_SOUND_FONT_NONE_DESC" }) Assert.Contains("the user folder's SoundFonts", PortStrings.English[id], StringComparison.Ordinal);
    }

    /// <summary>What is loaded with the content is offered in the main menu only, the rest also over a campaign and in a battle.</summary>
    [Theory]
    [InlineData(OptionsOrigin.Geoscape, null)]
    [InlineData(OptionsOrigin.Battlescape, 1)]
    public void OverACampaignTheSoundFontIsNotOffered(OptionsOrigin origin, int? depth)
    {
        _application.SoundFonts = ["GeneralUser-GS.sf2"];
        var page = OpenPort(origin: origin, battleDepth: depth);
        Assert.Equal([UserOptionCatalog.OthersPlayPressId, UserOptionCatalog.AmbienceVolumeId, UserOptionCatalog.OriginalSampleSpeedId],
            Enumerable.Range(0, page.List.TextRowCount).Select(row => page.OptionAt(row)?.Id).OfType<string>());
        // So the values need no more room than elsewhere.
        var column = page.List.GetColumnX(1);
        _harness.Click(page.OpenXcom);
        Assert.Equal(page.List.GetColumnX(1), column);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheAmbienceIsHeardWithEachClickAndCancelBringsTheStoredVolumeBack(bool ok)
    {
        var page = OpenPort(UserOptions.Defaults.With("portAmbienceVolume", "12"));
        var volumes = new List<int>();
        _harness.App.VolumesChanged = told => volumes.Add(told.Ambience);
        var row = Row(page, UserOptionCatalog.AmbienceVolumeId);
        foreach (var button in new byte[] { 1, 3, 3, 3, 3 }) ClickRow(page, row, button);
        Assert.Equal([12, 17, 12, 7, 2, 100], volumes);
        Assert.Equal((100, 12), (_harness.App.Volumes.Ambience, _harness.App.Options.GetInt("portAmbienceVolume")));
        _harness.Click(ok ? page.Ok : page.Cancel);
        Assert.Equal((ok ? 100 : 12, ok ? 1 : 0), (_harness.App.Volumes.Ambience, _saved.Count));
    }

    [Fact]
    public void OverACampaignTheHostsRefusalKeepsTheDraft()
    {
        var page = Open(Advanced, origin: OptionsOrigin.Geoscape);
        ClickRow(page, Row(page, "FPS"));
        ClickRow(page, Row(page, "strafe"));
        _refusal = "session.command-running";
        _harness.Click(page.Ok);
        Assert.Equal(_refusal, Options.Refusal);
        Assert.True(Assert.Single(_asked).GetBool("strafe"));
        Assert.Empty(_saved);
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Click(Assert.IsType<ErrorMessageState>(_harness.Top).Ok);
        // Initialised again, the page fills its list from the top.
        _harness.Cycle();
        Assert.Same(page, _harness.Top);
        // The list shows the draft.
        Assert.Equal(("YES", "70"), (page.List.GetCellText(Row(page, "strafe"), 1), page.List.GetCellText(Row(page, "FPS"), 1)));
        _refusal = null;
        _harness.Click(page.Ok);
        Assert.Equal((70, 70, 1), (Assert.Single(_saved).GetInt("FPS"), _harness.App.Options.GetInt("FPS"), _application.Shows));
    }

    [Fact]
    public void LazyLoadingTurnedOffLoadsTheContentAgain()
    {
        var page = Open(Advanced);
        ClickRow(page, Row(page, "lazyLoadResources"));
        _harness.Click(page.Ok);
        Assert.Equal((1, false), (_application.Restarts, Assert.Single(_saved).GetBool("lazyLoadResources")));
    }

    [Fact]
    public void LazyLoadingTurnedOnLoadsNothingAgain()
    {
        var page = Open(Advanced, UserOptions.Defaults.With("lazyLoadResources", "false"));
        ClickRow(page, Row(page, "lazyLoadResources"));
        Assert.Equal((true, false), (Options.Draft.GetBool("lazyLoadResources"), Options.RestartNeeded));
        _harness.Click(page.Ok);
        Assert.Equal((0, true), (_application.Restarts, Assert.Single(_saved).GetBool("lazyLoadResources")));
    }

    [Fact]
    public void InABattleTheListsHaveItsColours()
    {
        _application.FixedOptions.Add("autosave");
        var controls = Open(Controls, origin: OptionsOrigin.Battlescape, battleDepth: 1);
        Assert.Equal(_harness.Context.Content.GetPalette("PAL_BATTLESCAPE_1").Colors[1], controls.Palette[1]);
        var row = Row(controls, "keyOk");
        Assert.Equal(((byte)87, (byte)44), (controls.List.Cell(0, 0).Color, controls.List.Cell(row, 0).Color));
        ClickRow(controls, row);
        Assert.Equal((byte)88, controls.List.Cell(row, 0).Color);
        ClickRow(controls, row);
        Assert.Equal((byte)86, controls.List.Cell(row, 0).Color);
        _harness.Click(controls.Advanced);
        var advanced = Assert.IsType<OptionsAdvancedState>(_harness.Top);
        Assert.Equal((OptionsOrigin.Battlescape, (byte)87, (byte)89), (advanced.Origin, advanced.List.Cell(0, 0).Color, advanced.List.Cell(Row(advanced, "autosave"), 1).Color));
        _harness.Click(advanced.Controls);
        Assert.Equal(OptionsOrigin.Battlescape, Assert.IsType<OptionsControlsState>(_harness.Top).Origin);
    }

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Snapshot(string name) => TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", name);

    private static IEnumerable<(Func<OptionsListState, TextButton> Owner, UserOptionInfo Info)> Listed(UserOptionType type) =>
        UserOptionCatalog.All.Where(info => info.Type == type && info.Description.Length != 0 && info.Category != "HIDDEN").Select(static info => (Button(info.Owner), info));

    private static Func<OptionsListState, TextButton> Button(UserOptionOwner owner) => owner switch
    {
        UserOptionOwner.OpenXcom => static page => page.OpenXcom,
        UserOptionOwner.Extended => static page => page.Extended,
        UserOptionOwner.Port => static page => page.Port!,
        _ => static page => page.Other,
    };

    // The page's own surfaces, without their number, the second colours and the list's rows.
    private IEnumerable<string> Lines() => _harness.Dump().Split('\n').Where(static line => line.StartsWith('#')).Skip(12)
        .Select(static line => Regex.Replace(Regex.Replace(line, @"^#\d+ | (secondaryColor|textColor|arrowColor)=\d+", ""), "\"", ""))
        .Select(static line => line.Contains(" TextList ", StringComparison.Ordinal) ? Regex.Replace(line, @"(color=\d+).*", "$1") : line);

    private static int Row(OptionsListState page, string id) => Enumerable.Range(0, page.List.TextRowCount).Single(row => page.OptionAt(row)?.Id == id);

    private static void AssertChosen(OptionsControlsState page, int row, bool chosen) =>
        Assert.Equal(chosen ? ((byte)81, (byte)81) : ((byte)79, (byte)79), (page.List.Cell(row, 0).Color, page.List.Cell(row, 1).Color));

    private (int X, int Y) Place(OptionsListState page, int row)
    {
        page.List.ScrollTo(Enumerable.Range(0, row).Sum(page.List.GetNumTextLines));
        _harness.Frame();
        return (page.List.X + 5, page.List.GetRowY(row) + 2);
    }

    private void MoveTo(OptionsListState page, int row)
    {
        var (x, y) = Place(page, row);
        _harness.Move(x, y);
    }

    private void ClickRow(OptionsListState page, int row, byte button = 1)
    {
        var (x, y) = Place(page, row);
        _harness.Move(x, y);
        Assert.Equal(row, page.List.SelectedRow);
        _harness.Click(x, y, button);
    }

    private OptionsControlsState Controls(ScreenContext context, OptionsOrigin origin, int? depth) => new(context, _application, origin, depth);

    private OptionsAdvancedState Advanced(ScreenContext context, OptionsOrigin origin, int? depth) => new(context, _application, origin, depth);

    private OptionsAdvancedState OpenPort(UserOptions? options = null, OptionsOrigin origin = OptionsOrigin.Menu, int? battleDepth = null)
    {
        var page = Open(Advanced, options, origin, battleDepth);
        _harness.Click(page.Port!);
        return page;
    }

    private static void AssertFits(OptionsBaseState page) => Assert.InRange(page.Tooltip.GetTextHeight(), 1, page.Tooltip.Height);

    private T Open<T>(Func<ScreenContext, OptionsOrigin, int?, T> create, UserOptions? options = null, OptionsOrigin origin = OptionsOrigin.Menu, int? battleDepth = null)
        where T : OptionsListState
    {
        _saved.Clear();
        _asked.Clear();
        _stored = options ?? UserOptions.Defaults;
        _harness = new ScreenHarness(null, _stored, Strings);
        _application.Options = new GameOptions(_harness.App, () => _stored, _saved.Add, SetCampaign);
        _harness.Push(context => new MainMenuState(context, _application));
        Options.Begin();
        return _harness.Push(context => create(context, origin, battleDepth));
    }

    private string? SetCampaign(UserOptions options)
    {
        _asked.Add(options);
        return _refusal;
    }
}
