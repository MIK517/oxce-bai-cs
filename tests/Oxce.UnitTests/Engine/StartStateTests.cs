using Oxce.Core.Graphics;
using Oxce.Core.Options;
using Oxce.Engine.Audio;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The start screen over an application without content, and its terminal font (Phase 8 branch 2 S4).</summary>
public sealed class StartStateTests
{
    private static readonly StartScreenText Everything = new(@"C:\GAMES", "OXCE .NET 1.0.0", "user/openxcom.log", Restart: false, TextMode: 0, Mute: false, MidiMusic: false);

    private readonly MenuApplication _application = new();
    private readonly FakeLoad _load = new();
    private uint _now;
    private ScreenApp _app = null!;

    [Fact]
    public void TheTerminalFontIsTheReferencesMonospaceBitmap()
    {
        var font = RuntimeFont.Terminal;
        Assert.Equal((9, 16), (font.Width, font.Height));
        // Both rows of an A: the second row of glyphs starts with '@' at the 33rd cell of 32 in a row.
        Assert.Equal(
        [
            ".........", ".........", "...#.....", "..###....", ".##.##...", "##...##..", "##...##..", "#######..",
            "##...##..", "##...##..", "##...##..", "##...##..", ".........", ".........", ".........", ".........",
        ], Glyph(font, 'A'));
        Assert.Contains(Glyph(font, '~'), static row => row.Contains('#', StringComparison.Ordinal));
        Assert.DoesNotContain(Glyph(font, ' '), static row => row.Contains('#', StringComparison.Ordinal));
    }

    [Fact]
    public void TheTerminalTakesTheWindowsSizeItsOwnColoursAndNoCursor()
    {
        var state = Open(Everything, UserOptions.Defaults.With("displayWidth", "800").With("displayHeight", "600"));
        Assert.Equal((800, 600), (_app.Context.BaseWidth, _app.Context.BaseHeight));
        Assert.Equal((800, 600, 9, 16), (state.Output.Width, state.Output.Height, state.Cursor.Width, state.Cursor.Height));
        Assert.False(_app.Compositor.Cursor.Visible);
        Assert.Equal(1, _load.Starts);
        Assert.Equal((new Rgba32(0, 0, 0, 0), new Rgba32(185, 185, 185)), (_app.Compositor.Palette[0], _app.Compositor.Palette[1]));
        Assert.Contains((byte)1, _app.Compositor.Draw().Pixels.ToArray());
        // The first line is empty, as each line begins with its break.
        Assert.Equal("\n" + @"C:\GAMES>openxcom", state.Output.Content);
        Assert.Equal((@"C:\GAMES>openxcom".Length * 9, 16), (state.Cursor.X, state.Cursor.Y));
        Advance(1);
        Assert.False(state.Cursor.Visible);
        Advance(1);
        Assert.True(state.Cursor.Visible);
    }

    [Theory]
    [InlineData(0, false, false, "DOS/4GW Protected Mode Run-time  Version 1.9|Copyright (c) Rational Systems, Inc. 1990-1993||OpenXcom initialisation||SoundBlaster Sound Effects|SoundBlaster Music|Base Port 220  Irq 7  Dma 1||Loading OXCE .NET 1.0.0...")]
    [InlineData(0, false, true, "DOS/4GW Protected Mode Run-time  Version 1.9|Copyright (c) Rational Systems, Inc. 1990-1993||OpenXcom initialisation||SoundBlaster Sound Effects|General MIDI Music|Base Port 220  Irq 7  Dma 1||Loading OXCE .NET 1.0.0...")]
    [InlineData(0, true, false, "DOS/4GW Protected Mode Run-time  Version 1.9|Copyright (c) Rational Systems, Inc. 1990-1993||OpenXcom initialisation||No Sound Detected||Loading OXCE .NET 1.0.0...")]
    [InlineData(1, false, false, "|OpenXcom initialisation||Loading OXCE .NET 1.0.0...")]
    public void TheLinesComeOneAfterAnother(int mode, bool mute, bool midi, string lines)
    {
        var state = Open(Everything with { TextMode = mode, Mute = mute, MidiMusic = midi });
        Advance(1);
        Assert.Equal(mode == 0 ? 4 : 2, state.Output.Content.Split('\n').Length);
        Advance(4);
        Assert.DoesNotContain("initialisation", state.Output.Content, StringComparison.Ordinal);
        Advance(1);
        Assert.EndsWith("initialisation", state.Output.Content, StringComparison.Ordinal);
        Advance(2);
        Assert.DoesNotContain("Loading", state.Output.Content, StringComparison.Ordinal);
        Advance(1);
        Assert.Equal("\n" + @"C:\GAMES>openxcom" + "\n" + lines.Replace('|', '\n'), state.Output.Content);
        Advance(5);
        Assert.EndsWith("Loading OXCE .NET 1.0.0...", state.Output.Content, StringComparison.Ordinal);
    }

    [Fact]
    public void ARestartSaysSoAndLoadsAtTheSecondTick()
    {
        var state = Open(Everything with { Restart = true });
        Assert.Equal("\nRestarting...\n", state.Output.Content);
        Advance(1);
        Assert.Equal("\nRestarting...\n", state.Output.Content);
        Advance(1);
        Assert.Equal("\nRestarting...\n\nLoading OXCE .NET 1.0.0...", state.Output.Content);
        Advance(10);
        Assert.DoesNotContain("initialisation", state.Output.Content, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLoadersStageIsOneLineBelowLoadingThatTheNextReplaces()
    {
        var state = Open(Everything with { Restart = true });
        _load.Stage = "Scanning mods";
        Advance(1);
        Assert.DoesNotContain("Scanning", state.Output.Content, StringComparison.Ordinal);
        Advance(1);
        Assert.EndsWith("...\nScanning mods", state.Output.Content, StringComparison.Ordinal);
        _load.Stage = "Reading the rules";
        Advance(1);
        Assert.EndsWith("...\nReading the rules", state.Output.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSoundsStopAndOnlyARestartOpensTheDeviceAgain(bool restart)
    {
        var devices = new List<RecordingAudioDevice>();
        using var audio = new AudioService(() =>
        {
            devices.Add(new RecordingAudioDevice());
            return devices[^1];
        });
        Open(Everything with { Restart = restart }, UserOptions.Defaults.With("StereoSound", restart ? "true" : "false"), audio);
        Assert.Equal(restart, audio.Stereo);
        Assert.Equal((restart ? 2 : 1, 4, 1), (devices.Count, devices[0].Stopped.Count, _load.Starts));
        // Sound::stop and Music::stop.
        Assert.Equal([(AudioCueKind.Stop, null), (AudioCueKind.Stop, AudioBus.Music)], audio.Cues.Select(static cue => (cue.Kind, cue.Bus)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithoutStartUpTextOnlyAFailureIsPrinted(bool restart)
    {
        var state = Open(Everything with { TextMode = 2, Restart = restart });
        _load.Stage = "Scanning mods";
        Advance(12);
        Assert.Equal("", state.Output.Content);
        _load.Fail("no data");
        Advance(1);
        Assert.StartsWith("\n\nERROR: no data", state.Output.Content, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailureIsShownOnceAndOnlyThenAKeyQuits()
    {
        var flashes = 0;
        var state = Open(Everything with { Restart = true });
        _app.Context.FlashWindow = () => flashes++;
        Key();
        Assert.Equal(0, _application.Quits);
        Advance(3);
        _load.Fail("the rules are broken");
        Advance(3);
        Assert.Equal(
            "\nRestarting...\n\nLoading OXCE .NET 1.0.0...\n\nERROR: the rules are broken\n\nMore details here: user/openxcom.log\n" +
            "Make sure OpenXcom and any mods are installed correctly.\n\nPress any key to continue.", state.Output.Content);
        Assert.Equal((1, 0, true), (flashes, _application.Quits, state.Failed));
        // A click is no key.
        Cycle(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, 10, 10, 1, 1));
        Assert.Equal(0, _application.Quits);
        Key();
        Assert.Equal(1, _application.Quits);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(5, false)]
    [InlineData(0, true)]
    public void AfterAFailureNoLineOfTheStartFollows(int ticks, bool restart)
    {
        var state = Open(Everything with { Restart = restart });
        Advance(ticks);
        _load.Fail("no data");
        Cycle();
        var shown = state.Output.Content;
        Assert.EndsWith("Press any key to continue.", shown, StringComparison.Ordinal);
        Advance(12);
        Assert.Equal(shown, state.Output.Content);
        // The cursor still blinks.
        var visible = state.Cursor.Visible;
        Advance(1);
        Assert.NotEqual(visible, state.Cursor.Visible);
    }

    [Fact]
    public void ALoadedGameGoesOnToTheMainMenuAtTheGeoscapesBase()
    {
        var flashes = 0;
        Open(Everything, UserOptions.Defaults.With("displayWidth", "1280").With("displayHeight", "800").With("geoscapeScale", "1"));
        _app.Context.FlashWindow = () => flashes++;
        _load.OnPublish = () =>
        {
            _app.SetContent(ScreenHarness.PublicContent, _app.Options, static options => ScreenHarness.PublicContent.LoadLanguage(options, "en-US"));
        };
        _load.Phase = GameLoadPhase.Successful;
        Cycle();
        Assert.IsType<GoToMainMenuState>(_app.Compositor.Top);
        Assert.True(_app.Compositor.Cursor.Visible);
        Assert.Equal(1, flashes);
        Cycle();
        Cycle();
        Assert.IsType<MainMenuState>(Assert.Single(_app.Compositor.States));
        // SCALE_1_5X of the original size.
        Assert.Equal((480, 300), (_app.Context.BaseWidth, _app.Context.BaseHeight));
        Assert.Equal(1, _load.Publishes);
    }

    private StartState Open(StartScreenText text, UserOptions? options = null, AudioService? audio = null)
    {
        _app = new ScreenApp(options ?? UserOptions.Defaults, () => _now);
        if (audio is not null) _app.UseAudio(audio);
        Assert.Null(_app.Context.Language);
        var state = new StartState(_app.Context, _application, _load, text);
        _app.Compositor.SetState(state);
        Cycle();
        return state;
    }

    private void Advance(int ticks)
    {
        for (var tick = 0; tick < ticks; tick++)
        {
            _now += StartState.Interval + 1;
            Cycle();
        }
    }

    private void Key() => Cycle(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, 'x', InputKeyModifiers.None, false));

    private void Cycle(params GameInputEvent[] events)
    {
        _app.BeginCycle(null);
        foreach (var input in events) _app.HandleInput(input);
        _app.FlushInput();
        _app.Think();
    }

    private static string[] Glyph(RuntimeFont font, char character)
    {
        var glyph = font.GetChar(character);
        var image = font.Images[glyph.Image];
        return [.. Enumerable.Range(0, 16).Select(y => string.Concat(Enumerable.Range(0, 9).Select(x =>
            image.Image.Pixels[(glyph.Y + y) * image.Image.Width + glyph.X + x] == 0 ? '.' : '#')))];
    }

    private sealed class FakeLoad : IGameLoad
    {
        public GameLoadPhase Phase { get; set; }

        public string Stage { get; set; } = "";

        public string Failure { get; private set; } = "";

        public int Starts { get; private set; }

        public int Publishes { get; private set; }

        public Action? OnPublish { get; set; }

        public void Start() => Starts++;

        public void Publish()
        {
            Publishes++;
            OnPublish?.Invoke();
        }

        public void Fail(string message) => (Failure, Phase) = (message, GameLoadPhase.Failed);
    }
}

/// <summary>The application's services as the menu tests give them.</summary>
internal sealed class MenuApplication : IGameApplication
{
    public MainMenuView View { get; set; } = new(" 1.0", "OXCE .NET 1.0.0", null);

    public LoadRequest Request { get; set; }

    public MenuSaves Saves { get; } = new();

    ISaveCatalogue IGameApplication.Saves => Saves;

    public HashSet<string> ActiveMods { get; } = ["xcom1"];

    public HashSet<string> FixedOptions { get; } = [];

    IReadOnlySet<string> IGameApplication.FixedOptions => FixedOptions;

    /// <summary>The files asked to be loaded; null is the command line's.</summary>
    public List<string?> Loaded { get; } = [];

    public LoadFailure? LoadFailure { get; set; }

    /// <summary>The options' editing over a harness's application, which a test of the options gives.</summary>
    public GameOptions Options { get; set; } = null!;

    public IReadOnlyList<(int Width, int Height)> DisplayModes { get; set; } = [];

    public IReadOnlyList<(int Width, int Height)> GetDisplayModes() => DisplayModes;

    public bool Mute { get; set; }

    public IReadOnlyList<string> SoundFonts { get; set; } = [];

    public bool HasSystemInstruments { get; set; } = true;

    public FolderPaths Folders { get; set; } = new("D:\\UFO", "D:\\common", "D:\\user", "D:\\user\\xcom1", "D:\\cfg");

    public FolderPaths GetFolders() => Folders;

    public List<string> OpenedFolders { get; } = [];

    public void OpenFolder(string path) => OpenedFolders.Add(path);

    public int Shows { get; private set; }

    public void ShowCampaign() => Shows++;

    public int Restarts { get; private set; }

    public bool IsModActive(string modId) => ActiveMods.Contains(modId);

    public LoadFailure? LoadCampaign(string? fileName)
    {
        Loaded.Add(fileName);
        return LoadFailure;
    }

    public int Quits { get; private set; }

    public MainMenuView OpenMainMenu() => View;

    public LoadRequest TakeLoadRequest()
    {
        var requested = Request;
        Request = LoadRequest.None;
        return requested;
    }

    public int StartingDifficulty { get; set; }

    public List<CampaignDifficulty> Started { get; } = [];

    public string? StartFailure { get; set; }

    public bool Ironman { get; set; }

    public int Closes { get; private set; }

    public string Program => View.Program;

    public List<SaveRequest> Saved { get; } = [];

    public string? SaveFailure { get; set; }

    public bool SaveWaits { get; set; }

    public string? SaveCampaign(SaveRequest request)
    {
        Saved.Add(request);
        return SaveFailure;
    }

    public bool? StartedIronman { get; private set; }

    public string? StartCampaign(CampaignDifficulty difficulty, bool ironman)
    {
        Started.Add(difficulty);
        StartedIronman = ironman;
        return StartFailure;
    }

    public void CloseCampaign() => Closes++;

    public void Quit() => Quits++;

    public void Restart() => Restarts++;

    public ModList Mods { get; set; } = new(new Dictionary<string, ModEntry>(), [], "Extended");

    public ModList GetMods() => Mods;

    /// <summary>The lists stored with the options.</summary>
    public List<IReadOnlyList<UserModEntry>> SavedMods { get; } = [];

    public void SaveMods(IReadOnlyList<UserModEntry> mods) => SavedMods.Add([.. mods]);
}

/// <summary>The saves the menu tests list and delete, in memory.</summary>
internal sealed class MenuSaves : ISaveCatalogue
{
    public List<SaveEntry> Entries { get; } = [];

    public List<string> Deleted { get; } = [];

    public bool DeleteFails { get; set; }

    public List<bool> Lists { get; } = [];

    public string QuickSave => "quick";

    public IReadOnlyList<SaveEntry> List(bool automatic)
    {
        Lists.Add(automatic);
        return [.. Entries];
    }

    public bool Exists(string fileName) => Entries.Any(entry => entry.FileName == fileName);

    public bool Delete(string fileName)
    {
        Deleted.Add(fileName);
        return !DeleteFails && Entries.RemoveAll(entry => entry.FileName == fileName) != 0;
    }
}
