using System.Globalization;
using System.Text.RegularExpressions;
using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Audio;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Oxce.UnitTests.Formats;
using Oxce.UnitTests.Resources;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The options' short pages: audio, geoscape, battlescape and folders (Phase 8 branch 2 S11).</summary>
public sealed class OptionsPageTests
{
    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_OK"] = "OK",
        ["STR_CANCEL"] = "CANCEL",
        ["STR_CURRENT_FORMAT"] = "NOW {0}",
        ["STR_PREFERRED_FORMAT_AUTO"] = "AUTO",
        ["STR_PREFERRED_VIDEO_ANIMATION"] = "ANIMATION",
        ["STR_PREFERRED_VIDEO_SLIDESHOW"] = "SLIDES",
        ["STR_DISABLED"] = "NONE",
        ["STR_LEFT_MOUSE_BUTTON"] = "LEFT",
        ["STR_MIDDLE_MOUSE_BUTTON"] = "MIDDLE",
        ["STR_RIGHT_MOUSE_BUTTON"] = "RIGHT",
        ["STR_TRIGGER_SCROLL"] = "TRIGGER",
        ["STR_AUTO_SCROLL"] = "AUTOSCROLL",
    };

    private readonly MenuApplication _application = new();
    private readonly List<UserOptions> _saved = [];
    // The host's set-options action: what it was asked, and its answer.
    private readonly List<UserOptions> _asked = [];
    private string? _refusal;
    private readonly List<GameVolumes> _volumes = [];
    private ScreenHarness _harness = null!;
    private UserOptions _stored = UserOptions.Defaults;

    private GameOptions Options => _application.Options;

    /// <summary>But for the left column, which is nearer together for the port's own slider, and the port's own list on the right.</summary>
    [Fact]
    public void TheAudioPageIsTheReferencesLayout()
    {
        Open(Audio);
        Assert.Equal(
        [
            "text Text 94,8 114x9 visible color=70 STR_MUSIC_VOLUME",
            "button Slider 94,18 104x16 visible color=71",
            "text Text 94,36 114x9 visible color=70 STR_SFX_VOLUME",
            "button Slider 94,46 104x16 visible color=71",
            "text Text 94,64 114x9 visible color=70 STR_UI_VOLUME",
            "button Slider 94,74 104x16 visible color=71",
            "text Text 94,92 114x9 visible color=70 Battle ambience",
            "button Slider 94,102 104x16 visible color=71",
            "text Text 206,8 114x9 visible color=70 STR_PREFERRED_VIDEO_FORMAT",
            "text Text 206,40 114x9 visible color=70 STR_PREFERRED_MUSIC_FORMAT",
            "text Text 206,68 114x9 visible color=70 NOW Adlib",
            "text Text 206,82 114x9 visible color=70 STR_PREFERRED_SFX_FORMAT",
            "text Text 206,110 114x9 visible color=70 NOW ?",
            "text Text 206,121 114x9 visible color=70 Instruments for MIDI music",
            "button ComboBox 206,131 104x16 visible color=71",
            "button ComboBox 206,92 104x16 visible color=71",
            "button ComboBox 206,50 104x16 visible color=71",
            "button ComboBox 206,18 104x16 visible color=71",
            "text Text 94,120 114x9 visible color=70 STR_SOUND_OPTIONS",
            "button ToggleTextButton 94,130 104x16 visible color=71 STR_BACKGROUND_MUTE",
        ], Lines());
        _harness.MatchSnapshot(Snapshot("OptionsAudio.png"));
    }

    [Fact]
    public void TheGeoscapePageIsTheReferencesLayout()
    {
        Open(Geoscape);
        Assert.Equal(
        [
            "text Text 94,8 114x9 visible color=72 STR_SCROLL_SPEED",
            "button Slider 94,18 104x16 visible color=73",
            "text Text 206,40 114x9 visible color=72 STR_DOGFIGHT_SPEED",
            "button Slider 206,50 104x16 visible color=73",
            "text Text 94,40 114x9 visible color=72 STR_CLOCK_SPEED",
            "button Slider 94,50 104x16 visible color=73",
            "text Text 94,82 114x9 visible color=72 STR_GLOBE_DETAILS",
            "button ToggleTextButton 94,92 104x16 visible color=73 STR_GLOBE_COUNTRIES",
            "button ToggleTextButton 94,110 104x16 visible color=73 STR_GLOBE_RADARS",
            "button ToggleTextButton 94,128 104x16 visible color=73 STR_GLOBE_FLIGHT_PATHS",
            "text Text 206,82 114x9 visible color=72 STR_USER_INTERFACE_OPTIONS",
            "button ToggleTextButton 206,92 104x16 visible color=73 STR_SHOW_FUNDS",
            "text Text 206,8 114x9 visible color=72 STR_DRAG_SCROLL",
            "button ComboBox 206,18 104x16 visible color=73",
        ], Lines());
        _harness.MatchSnapshot(Snapshot("OptionsGeoscape.png"));
    }

    [Fact]
    public void TheBattlescapePageIsTheReferencesLayout()
    {
        Open(Battlescape);
        Assert.Equal(
        [
            "text Text 94,8 114x9 visible color=74 STR_EDGE_SCROLL",
            "text Text 206,8 114x9 visible color=74 STR_DRAG_SCROLL",
            "text Text 94,40 114x9 visible color=74 STR_SCROLL_SPEED",
            "button Slider 94,50 104x16 visible color=75",
            "text Text 206,40 114x9 visible color=74 STR_FIRE_SPEED",
            "button Slider 206,50 104x16 visible color=75",
            "text Text 94,72 114x9 visible color=74 STR_PLAYER_MOVEMENT_SPEED",
            "button Slider 94,82 104x16 visible color=75",
            "text Text 206,72 114x9 visible color=74 STR_COMPUTER_MOVEMENT_SPEED",
            "button Slider 206,82 104x16 visible color=75",
            "text Text 94,100 114x9 visible color=74 STR_PATH_PREVIEW",
            "button ToggleTextButton 94,110 104x16 visible color=75 STR_PATH_ARROWS",
            "button ToggleTextButton 94,128 58x16 visible color=75 STR_PATH_TIME_UNIT_COST",
            "button ToggleTextButton 154,128 44x16 visible color=75 STR_PATH_ENERGY_COST",
            "text Text 206,100 114x9 visible color=74 STR_USER_INTERFACE_OPTIONS",
            "button ToggleTextButton 206,110 104x16 visible color=75 STR_TOOLTIPS",
            "button ToggleTextButton 206,128 104x16 visible color=75 STR_DEATH_NOTIFICATIONS",
            "button ComboBox 94,18 104x16 visible color=75",
            "button ComboBox 206,18 104x16 visible color=75",
        ], Lines());
        _harness.MatchSnapshot(Snapshot("OptionsBattlescape.png"));
    }

    [Fact]
    public void TheFoldersPageIsTheReferencesLayoutAndAClickOpensTheFolder()
    {
        var page = Open(Folders);
        Assert.Equal(
        [
            "text1 Text 94,8 218x9 visible color=76 STR_DATA_FOLDER",
            "text1 Text 94,59 218x9 visible color=76 STR_USER_FOLDER",
            "text1 Text 94,86 218x9 visible color=76 STR_SAVE_FOLDER",
            "text1 Text 94,121 218x9 visible color=76 STR_CONFIG_FOLDER",
            "text2 Text 94,18 218x17 visible color=77 D:\\UFO",
            "text2 Text 94,38 218x17 visible color=77 D:\\common",
            "text2 Text 94,69 218x17 visible color=77 D:\\user",
            "text2 Text 94,96 218x25 visible color=77 D:\\user\\xcom1",
            "text2 Text 94,131 218x17 visible color=77 D:\\cfg",
        ], Lines());
        _harness.MatchSnapshot(Snapshot("OptionsFolders.png"));
        Assert.Empty(_application.OpenedFolders);
        foreach (var text in new[] { page.GameData, page.EngineData, page.UserFolder, page.SaveFolder, page.ConfigFolder })
        {
            Assert.True(text.WordWrap);
            _harness.Click(text);
        }
        Assert.Equal(["D:\\UFO", "D:\\common", "D:\\user", "D:\\user\\xcom1", "D:\\cfg"], _application.OpenedFolders);
        AssertTooltips(page, (page.GameData, "STR_DATA_FOLDER_DESC_1"), (page.EngineData, "STR_DATA_FOLDER_DESC_2"), (page.UserFolder, "STR_USER_FOLDER_DESC"),
            (page.SaveFolder, "STR_SAVE_FOLDER_DESC"), (page.ConfigFolder, "STR_CONFIG_FOLDER_DESC"));
    }

    [Fact]
    public void WithoutASoundDeviceTheAudioButtonOpensItsMessage()
    {
        var page = Open(Geoscape);
        _harness.Click(page.Audio);
        _harness.Click(Assert.IsType<OptionsAudioState>(_harness.Top).Geoscape);
        _application.Mute = true;
        _harness.Click(((OptionsGeoscapeState)_harness.Top).Audio);
        var error = Assert.IsType<OptionsNoAudioState>(_harness.Top).Error;
        Assert.Equal(["text Text 94,8 218x136 visible color=70 STR_NO_AUDIO_HARDWARE_DETECTED"], Lines());
        Assert.Equal((TextHorizontalAlign.Center, TextVerticalAlign.Middle, true), (error.Align, error.VerticalAlign, error.WordWrap));
        _harness.MatchSnapshot(Snapshot("OptionsNoAudio.png"));
    }

    [Fact]
    public void EachPagesButtonOpensItInThePlaceOfTheOpenOne()
    {
        OptionsBaseState page = Open(Geoscape);
        page = Next<OptionsBattlescapeState>(page.Battlescape);
        page = Next<OptionsFoldersState>(page.Folders);
        page = Next<OptionsControlsState>(page.Controls);
        page = Next<OptionsAdvancedState>(page.Advanced);
        page = Next<OptionsAudioState>(page.Audio);
        page = Next<OptionsGeoscapeState>(page.Geoscape);
        Next<OptionsVideoState>(page.Video);

        T Next<T>(TextButton button) where T : OptionsBaseState
        {
            _harness.Click(button);
            Assert.Equal(2, _harness.Compositor.States.Count);
            return Assert.IsType<T>(_harness.Top);
        }
    }

    [Fact]
    public void EachSlidersEndsAreItsOptions()
    {
        var audio = Open(Audio);
        Check(audio.MusicVolume, "musicVolume", 0, 128);
        Check(audio.SoundVolume, "soundVolume", 0, 128);
        Check(audio.InterfaceVolume, "uiVolume", 0, 128);
        var geoscape = Open(Geoscape);
        Check(geoscape.ScrollSpeed, "geoScrollSpeed", 100, 10);
        Check(geoscape.DogfightSpeed, "dogfightSpeed", 50, 20);
        Check(geoscape.ClockSpeed, "geoClockSpeed", 250, 10);
        var battlescape = Open(Battlescape);
        Check(battlescape.ScrollSpeed, "battleScrollSpeed", 2, 20);
        Check(battlescape.FireSpeed, "battleFireSpeed", 1, 20);
        Check(battlescape.PlayerSpeed, "battleXcomSpeed", 40, 1);
        Check(battlescape.AlienSpeed, "battleAlienSpeed", 40, 1);

        void Check(Slider slider, string id, int left, int right)
        {
            Assert.Equal(UserOptions.Defaults.GetInt(id), slider.Value);
            Drag(slider, left: false);
            Assert.Equal((right, right), (slider.Value, Options.Draft.GetInt(id)));
            Drag(slider, left: true);
            Assert.Equal((left, left), (slider.Value, Options.Draft.GetInt(id)));
            Assert.Equal(UserOptions.Defaults.Get(id), _harness.App.Options.Get(id));
        }
    }

    [Fact]
    public void EachButtonIsItsFlag()
    {
        var audio = Open(Audio);
        Check(audio.BackgroundMute, "backgroundMute");
        var geoscape = Open(Geoscape);
        Check(geoscape.GlobeCountries, "globeDetail");
        Check(geoscape.GlobeRadars, "globeRadarLines");
        Check(geoscape.GlobePaths, "globeFlightPaths");
        Check(geoscape.ShowFunds, "showFundsOnGeoscape");
        var battlescape = Open(Battlescape);
        Check(battlescape.Tooltips, "battleTooltips");
        Check(battlescape.Deaths, "battleNotifyDeath");

        void Check(ToggleTextButton button, string id)
        {
            var before = UserOptions.Defaults.GetBool(id);
            Assert.Equal(before, button.IsPressed);
            _harness.Click(button);
            Assert.Equal((!before, !before), (button.IsPressed, Options.Draft.GetBool(id)));
            _harness.Click(button);
            Assert.Equal(before, Options.Draft.GetBool(id));
        }
    }

    [Fact]
    public void EachListsRowIsItsOptionsValue()
    {
        Check(Audio, static page => page.MusicFormat, "preferredMusic", "AUTO", "FLAC", "OGG", "MP3", "MOD", "WAV", "Adlib", "GM", "MIDI");
        Check(Audio, static page => page.SoundFormat, "preferredSound", "AUTO", "1.4", "1.0");
        Check(Audio, static page => page.VideoFormat, "preferredVideo", "ANIMATION", "SLIDES");
        Check(Geoscape, static page => page.DragScroll, "geoDragScrollButton", "NONE", "LEFT", "MIDDLE", "RIGHT");
        Check(Battlescape, static page => page.EdgeScroll, "battleEdgeScroll", "NONE", "TRIGGER", "AUTOSCROLL");
        Check(Battlescape, static page => page.DragScroll, "battleDragScrollButton", "NONE", "LEFT", "MIDDLE", "RIGHT");

        void Check<T>(Func<ScreenContext, OptionsOrigin, int?, T> create, Func<T, ComboBox> find, string id, params string[] rows) where T : OptionsBaseState
        {
            for (var row = 0; row < rows.Length; row++)
            {
                var value = row.ToString(CultureInfo.InvariantCulture);
                var list = find(Open(create, UserOptions.Defaults.With(id, value)));
                Assert.Equal((row, rows[row]), (list.Selected, list.Button.Content));
                var next = (row + 1) % rows.Length;
                Choose(list, next);
                Assert.Equal(next, Options.Draft.GetInt(id));
            }
            Assert.Equal(rows, Enumerable.Range(0, rows.Length).Select(row => find((T)_harness.Top).List.GetCellText(row, 0)));
        }
    }

    /// <summary>The port's own list: the system's instruments, the files of the user's folder, and a chosen one that is not among them.</summary>
    [Fact]
    public void TheSoundFontIsChosenFromTheUsersFilesAndNeedsARestart()
    {
        _application.SoundFonts = ["a.sf2", "b.sf2"];
        var page = Open(Audio);
        Assert.Equal((0, "System"), (page.SoundFont.Selected, page.SoundFont.Button.Content));
        Assert.False(Options.RestartNeeded);
        Choose(page.SoundFont, 2);
        Assert.Equal(("b.sf2", true), (Options.Draft.GetString("portSoundFont"), Options.RestartNeeded));
        Choose(page.SoundFont, 0);
        Assert.Equal("", Options.Draft.GetString("portSoundFont"));

        var elsewhere = Path.Combine("folder", "c.sf2");
        page = Open(Audio, UserOptions.Defaults.With("portSoundFont", elsewhere));
        Assert.Equal(["System", "a.sf2", "b.sf2", "folder/c.sf2"], Fonts(page));
        Assert.Equal((3, "folder/c.sf2"), (page.SoundFont.Selected, page.SoundFont.Button.Content));
        Choose(page.SoundFont, 1);
        Assert.Equal("a.sf2", Options.Draft.GetString("portSoundFont"));
        Choose(page.SoundFont, 3);
        Assert.Equal(elsewhere, Options.Draft.GetString("portSoundFont"));

        // One of the same name elsewhere, and one in no folder.
        Assert.Equal(["System", "a.sf2", "b.sf2", "folder/a.sf2"], Fonts(Open(Audio, UserOptions.Defaults.With("portSoundFont", Path.Combine("folder", "a.sf2")))));
        var root = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "a.sf2");
        Assert.Equal(["System", "a.sf2", "b.sf2", root], Fonts(Open(Audio, UserOptions.Defaults.With("portSoundFont", root))));
        // The system's instruments by their name are the first entry too.
        foreach (var system in new[] { "system", "System" })
        {
            page = Open(Audio, UserOptions.Defaults.With("portSoundFont", system));
            Assert.Equal(["System", "a.sf2", "b.sf2"], Fonts(page));
            Assert.Equal((0, "System"), (page.SoundFont.Selected, page.SoundFont.Button.Content));
        }
        // The same file where the system does not tell the cases apart, else one that is not there.
        page = Open(Audio, UserOptions.Defaults.With("portSoundFont", "B.SF2"));
        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) Assert.Equal((2, "b.sf2", 3), (page.SoundFont.Selected, page.SoundFont.Button.Content, page.SoundFont.List.TextRowCount));
        else Assert.Equal((3, "B.SF2", 4), (page.SoundFont.Selected, page.SoundFont.Button.Content, page.SoundFont.List.TextRowCount));

        static IEnumerable<string> Fonts(OptionsAudioState page) => Enumerable.Range(0, page.SoundFont.List.TextRowCount).Select(row => page.SoundFont.List.GetCellText(row, 0));
    }

    /// <summary>A system without instruments is told by the list, and both texts name the folder for the player's own.</summary>
    [Fact]
    public void ASystemWithoutInstrumentsIsToldByTheListAndItsTooltip()
    {
        (_application.HasSystemInstruments, _application.SoundFonts) = (false, ["a.sf2"]);
        var page = Open(Audio);
        Assert.Equal((0, "None (no MIDI)"), (page.SoundFont.Selected, page.SoundFont.Button.Content));
        Assert.Equal("None (no MIDI)", page.SoundFont.List.GetCellText(0, 0));
        AssertTooltips(page, (page.SoundFont, PortStrings.English["PORT_SOUND_FONT_NONE_DESC"]));
        foreach (var id in new[] { "PORT_SOUND_FONT_DESC", "PORT_SOUND_FONT_NONE_DESC", "PORT_AMBIENCE_VOLUME_DESC" })
        {
            if (id != "PORT_AMBIENCE_VOLUME_DESC") Assert.Contains("the user folder's SoundFonts", PortStrings.English[id], StringComparison.Ordinal);
            // In the room of the tooltip.
            page.Tooltip.SetText(PortStrings.English[id]);
            Assert.InRange(page.Tooltip.GetTextHeight(), 1, page.Tooltip.Height);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void ThePathPreviewIsTheSumOfItsThreeButtons(int preview)
    {
        var page = Open(Battlescape, UserOptions.Defaults.With("battleNewPreviewPath", preview.ToString(CultureInfo.InvariantCulture)));
        Assert.Equal(((preview & 1) != 0, (preview & 2) != 0, (preview & 4) != 0), (page.Arrows.IsPressed, page.TimeUnitCost.IsPressed, page.EnergyCost.IsPressed));
        foreach (var (button, flag) in new[] { (page.Arrows, 1), (page.TimeUnitCost, 2), (page.EnergyCost, 4) })
        {
            _harness.Click(button);
            Assert.Equal(preview ^ flag, Options.Draft.GetInt("battleNewPreviewPath"));
            _harness.Click(button);
        }
    }

    [Fact]
    public void EachControlHasItsTooltip()
    {
        var audio = Open(Audio);
        AssertTooltips(audio, (audio.MusicVolume, "STR_MUSIC_VOLUME_DESC"), (audio.SoundVolume, "STR_SFX_VOLUME_DESC"), (audio.InterfaceVolume, "STR_UI_VOLUME_DESC"),
            (audio.AmbienceVolume, PortStrings.English["PORT_AMBIENCE_VOLUME_DESC"]),
            (audio.MusicFormat, "STR_PREFERRED_MUSIC_FORMAT_DESC"), (audio.SoundFormat, "STR_PREFERRED_SFX_FORMAT_DESC"),
            (audio.VideoFormat, "STR_PREFERRED_VIDEO_FORMAT_DESC"), (audio.BackgroundMute, "STR_BACKGROUND_MUTE_DESC"),
            (audio.SoundFont, PortStrings.English["PORT_SOUND_FONT_DESC"]));
        var geoscape = Open(Geoscape);
        AssertTooltips(geoscape, (geoscape.DragScroll, "STR_DRAG_SCROLL_DESC"), (geoscape.ScrollSpeed, "STR_SCROLL_SPEED_GEO_DESC"),
            (geoscape.DogfightSpeed, "STR_DOGFIGHT_SPEED_DESC"), (geoscape.ClockSpeed, "STR_CLOCK_SPEED_DESC"), (geoscape.GlobeCountries, "STR_GLOBE_COUNTRIES_DESC"),
            (geoscape.GlobeRadars, "STR_GLOBE_RADARS_DESC"), (geoscape.GlobePaths, "STR_GLOBE_FLIGHT_PATHS_DESC"), (geoscape.ShowFunds, "STR_SHOW_FUNDS_DESC"));
        var battlescape = Open(Battlescape);
        AssertTooltips(battlescape, (battlescape.EdgeScroll, "STR_EDGE_SCROLL_DESC"), (battlescape.DragScroll, "STR_DRAG_SCROLL_DESC"),
            (battlescape.ScrollSpeed, "STR_SCROLL_SPEED_BATTLE_DESC"), (battlescape.FireSpeed, "STR_FIRE_SPEED_DESC"),
            (battlescape.PlayerSpeed, "STR_PLAYER_MOVEMENT_SPEED_DESC"), (battlescape.AlienSpeed, "STR_COMPUTER_MOVEMENT_SPEED_DESC"),
            (battlescape.Arrows, "STR_PATH_ARROWS_DESC"), (battlescape.TimeUnitCost, "STR_PATH_TIME_UNIT_COST_DESC"),
            (battlescape.EnergyCost, "STR_PATH_ENERGY_COST_DESC"), (battlescape.Tooltips, "STR_TOOLTIPS_DESC"), (battlescape.Deaths, "STR_DEATH_NOTIFICATIONS_DESC"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheVolumesAreToldWhileASliderMovesAndCancelBringsTheStoredOnesBack(bool ok)
    {
        var page = Open(Audio, UserOptions.Defaults.With("soundVolume", "40").With("musicVolume", "50").With("uiVolume", "60").With("portAmbienceVolume", "70"));
        // Who sets the callback hears the volumes in force at once.
        Assert.Equal([new GameVolumes(40, 50, 60, 70)], _volumes);
        Assert.Equal(new GameVolumes(40, 50, 60, 70), _harness.App.Volumes);
        Drag(page.MusicVolume, left: false);
        Drag(page.SoundVolume, left: true);
        Drag(page.InterfaceVolume, left: false);
        Drag(page.AmbienceVolume, left: true);
        var chosen = new GameVolumes(0, 128, 128, 0);
        Assert.Contains(new GameVolumes(40, 128, 60, 70), _volumes);
        Assert.Contains(new GameVolumes(0, 128, 60, 70), _volumes);
        Assert.Contains(new GameVolumes(0, 128, 128, 70), _volumes);
        Assert.Equal((chosen, chosen), (_volumes[^1], _harness.App.Volumes));
        // Told, but not the application's options yet.
        Assert.Equal(50, _harness.App.Options.GetInt("musicVolume"));
        _harness.Click(ok ? page.Ok : page.Cancel);
        Assert.Equal(ok ? chosen : new GameVolumes(40, 50, 60, 70), _volumes[^1]);
        Assert.Equal((ok ? 128 : 50, ok ? 1 : 0), (_harness.App.Options.GetInt("musicVolume"), _saved.Count));
    }

    [Fact]
    public void ASliderOfTheSoundsPlaysItsSampleWhenItIsLetGoAndThePageNamesTheSoundsEdition()
    {
        using var game = new SoundLibraryTests.Game();
        game.Write("SOUND/SOUND2.CAT", SoundLibraryTests.Cat(SoundLibraryTests.Raw(1), SoundLibraryTests.Raw(2)));
        game.Write("SOUND/SOUND1.CAT", SoundLibraryTests.Cat(SoundLibraryTests.Raw(3)));
        var device = new RecordingAudioDevice();
        var loads = new HeldLoads();
        using var audio = new AudioService(() => device, loads: loads);
        audio.SetContent(game.Library(), RuntimeInterfaceSounds.Default with { ButtonPress = 0, UfoFire = 1 });
        var page = Open(Audio, audio: audio);
        Assert.Equal("NOW 1.0", page.CurrentSound.Content);
        AudioServiceTests.Settle(audio, loads);
        var before = audio.Cues.Count;
        Drag(page.MusicVolume, left: true);
        Assert.Equal(before, audio.Cues.Count);
        _harness.Press(page.SoundVolume.X + 20, page.SoundVolume.Y + 8);
        Assert.Equal(before, audio.Cues.Count);
        _harness.Release(page.SoundVolume.X + 20, page.SoundVolume.Y + 8);
        Drag(page.InterfaceVolume, left: true);
        Assert.Equal([(1, AudioBus.Effects), (0, AudioBus.UserInterface)], audio.Cues.Skip(before).Select(static cue => (cue.Index, cue.Bus!.Value)));
        AudioServiceTests.Settle(audio, loads);
        Assert.Equal([SoundLibraryTests.Ufo(2), SoundLibraryTests.Ufo(1)], device.Played.TakeLast(2).Select(static played => (int)played.FirstSample));
        // Moved to its left end, the interface's slider has taken its own sound away.
        Assert.Equal(0, device.Gains[AudioBus.UserInterface]);
    }

    [Theory]
    [InlineData("wav", "NOW WAV")]
    [InlineData("", "NOW Adlib")]
    public void ThePageNamesTheFormatOfTheMusicThatPlays(string extension, string text)
    {
        using var game = new SoundLibraryTests.Game("musics:\n  - type: GMGEO1\n");
        if (extension.Length != 0) game.Write($"SOUND/gmgeo1.{extension}", SoundFileCodecTests.Wave(1, 2, 3));
        var loads = new HeldLoads();
        using var audio = new AudioService(static () => new RecordingAudioDevice(), loads: loads, decode: static _ => { });
        audio.SetContent(null, RuntimeInterfaceSounds.Default, MusicLibraryTests.Library(game));
        audio.PlayMusic("GMGEO");
        AudioServiceTests.Settle(audio, loads);
        var page = Open(Audio, audio: audio, options: UserOptions.Defaults.With("musicAlwaysLoop", "true"));
        Assert.Equal(text, page.CurrentMusic.Content);
        Assert.True(audio.MusicAlwaysLoops);
        _harness.App.ApplyOptions(UserOptions.Defaults);
        Assert.False(audio.MusicAlwaysLoops);
    }

    [Theory]
    [InlineData("music", true)]
    [InlineData("sound", true)]
    [InlineData("video", false)]
    public void AnotherMusicOrSoundFormatNeedsTheContentAgain(string format, bool restart)
    {
        var page = Open(Audio);
        Choose(format switch { "music" => page.MusicFormat, "sound" => page.SoundFormat, _ => page.VideoFormat }, 1);
        Assert.Equal(restart, Options.RestartNeeded);
        _harness.Click(page.Ok);
        Assert.Equal(restart ? 1 : 0, _application.Restarts);
    }

    [Theory]
    [InlineData(OptionsOrigin.Menu, null, true, true)]
    // TFTD's sounds are its resourceConfig file's; the reference reads soundDefs nowhere else.
    [InlineData(OptionsOrigin.Menu, true, true, false)]
    [InlineData(OptionsOrigin.Menu, false, true, true)]
    [InlineData(OptionsOrigin.Geoscape, null, false, false)]
    [InlineData(OptionsOrigin.Battlescape, null, false, false)]
    public void TheFormatsThatNeedARestartAreOfferedInTheMainMenuOnly(OptionsOrigin origin, bool? resourceConfig, bool music, bool sound)
    {
        var page = Open(Audio, origin: origin, content: resourceConfig is { } named ? WithSoundDefinitions(named) : null);
        Assert.Equal((music, music, music), (page.MusicFormat.Visible, page.CurrentMusic.Visible, page.SoundFont.Visible));
        Assert.Equal((sound, sound), (page.SoundFormat.Visible, page.CurrentSound.Visible));
        Assert.Equal(1 + (music ? 3 : 0) + (sound ? 2 : 0), Lines().Count(static line => line.Contains(" visible ", StringComparison.Ordinal) && line.StartsWith("text Text 206,", StringComparison.Ordinal)));
        Assert.True(page.VideoFormat.Visible);
    }

    [Fact]
    public void InABattleThePagesHaveItsPaletteAndHighContrast()
    {
        OptionsBaseState page = Open(Battlescape, origin: OptionsOrigin.Battlescape, battleDepth: 1);
        var battle = _harness.Context.Content.GetPalette("PAL_BATTLESCAPE_1").Colors;
        Check();
        foreach (var button in new Func<OptionsBaseState, TextButton>[] { static p => p.Geoscape, static p => p.Audio, static p => p.Folders, static p => p.Battlescape })
        {
            _harness.Click(button(page));
            page = (OptionsBaseState)_harness.Top;
            Check();
        }

        void Check()
        {
            Assert.Equal((OptionsOrigin.Battlescape, (byte)44, battle[1]), (page.Origin, page.Window.Color, page.Palette[1]));
            Assert.All(Lines().Where(static line => line.Contains("color=", StringComparison.Ordinal)), static line => Assert.Contains("color=44", line, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TheBattlesPageIsTheHostsToRefuse()
    {
        var page = Open(Battlescape, origin: OptionsOrigin.Battlescape, battleDepth: 0);
        Drag(page.FireSpeed, left: false);
        _harness.Click(page.Tooltips);
        _harness.Click(page.Deaths);
        _refusal = "session.command-running";
        _harness.Click(page.Ok);
        Assert.Equal((_refusal, true), (Options.Refusal, Assert.Single(_asked).GetBool("battleNotifyDeath")));
        Assert.Empty(_saved);
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Click(Assert.IsType<ErrorMessageState>(_harness.Top).Ok);
        _refusal = null;
        _harness.Click(page.Ok);
        Assert.Equal((20, true, 1), (Assert.Single(_saved).GetInt("battleFireSpeed"), _saved[0].GetBool("battleNotifyDeath"), _application.Shows));
    }

    private OptionsAudioState Audio(ScreenContext context, OptionsOrigin origin, int? depth) => new(context, _application, origin, depth);

    private OptionsGeoscapeState Geoscape(ScreenContext context, OptionsOrigin origin, int? depth) => new(context, _application, origin, depth);

    private OptionsBattlescapeState Battlescape(ScreenContext context, OptionsOrigin origin, int? depth) => new(context, _application, origin, depth);

    private OptionsFoldersState Folders(ScreenContext context, OptionsOrigin origin, int? depth) => new(context, _application, origin, depth);

    private static RuntimePresentationContent WithSoundDefinitions(bool resourceConfig)
    {
        var root = Directory.CreateTempSubdirectory("oxce-sounds-").FullName;
        try
        {
            TestFixtures.CopyDirectory(TestFixtures.PublicModsPath("screen-harness"), root);
            File.WriteAllText(Path.Combine(root, "fixture", "Ruleset", "sounds.rul"), "soundDefs:\n  - type: GEO.CAT\n    file: SAMPLE.CAT\n    sounds: [1]\n");
            if (resourceConfig) File.AppendAllText(Path.Combine(root, "fixture", "metadata.yml"), "\nresourceConfig: Ruleset/sounds.rul\n");
            var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(root, "fixture", ["fixture"])).Content.Presentation;
            // Its files are read on use.
            _ = content.Fonts;
            foreach (var surface in new[] { "BACK01.SCR", "TAC00.SCR" }) content.GetSurface(surface);
            return content;
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string Snapshot(string name) => TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", name);

    // The page's own surfaces, without their number and the second colours.
    private IEnumerable<string> Lines() => _harness.Dump().Split('\n').Where(static line => line.StartsWith('#')).Skip(12)
        .Select(static line => Regex.Replace(Regex.Replace(line, @"^#\d+ | (secondaryColor|textColor|arrowColor)=\d+", ""), "\"", ""));

    private void AssertTooltips(OptionsBaseState page, params (Surface Surface, string Text)[] tips)
    {
        foreach (var (surface, text) in tips)
        {
            _harness.Move(surface.X + 5, surface.Y + 5);
            Assert.Equal(text, page.Tooltip.Content);
        }
    }

    private void Choose(ComboBox list, int row)
    {
        _harness.Click(list.Button);
        list.List.ScrollTo(0);
        _harness.Click(list.List.X + 20, list.List.GetRowY(row) + 2);
        Assert.Equal((false, row), (list.List.Visible, list.Selected));
    }

    private void Drag(Slider slider, bool left)
    {
        var y = slider.Y + 8;
        _harness.Press(slider.X + slider.Width / 2, y);
        _harness.Move(left ? slider.X + 1 : slider.X + slider.Width - 1, y);
        _harness.Release(left ? slider.X + 1 : slider.X + slider.Width - 1, y);
    }

    private T Open<T>(Func<ScreenContext, OptionsOrigin, int?, T> create, UserOptions? options = null, OptionsOrigin origin = OptionsOrigin.Menu,
        int? battleDepth = null, RuntimePresentationContent? content = null, AudioService? audio = null) where T : OptionsBaseState
    {
        _saved.Clear();
        _asked.Clear();
        _volumes.Clear();
        _stored = options ?? UserOptions.Defaults;
        _harness = new ScreenHarness(content, _stored, Strings);
        _harness.App.VolumesChanged = _volumes.Add;
        if (audio is not null) _harness.App.UseAudio(audio);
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
