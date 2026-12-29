using Oxce.Core.Options;
using Oxce.Engine.Audio;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The load behind its line of text (Phase 8 branch 2 S7).</summary>
public sealed class LoadGameStateTests
{
    private readonly MenuApplication _application = new();
    private readonly ScreenHarness _harness = new(strings: ListLoadStateTests.Strings);
    private readonly MainMenuState _below;
    private int _flashes;

    public LoadGameStateTests()
    {
        _below = _harness.Push(context => new MainMenuState(context, _application));
        ErrorMessageStateTests.OpenWindow(_harness);
        _harness.Context.FlashWindow = () => _flashes++;
    }

    [Theory]
    [InlineData(OptionsOrigin.Menu, 45)]
    [InlineData(OptionsOrigin.Battlescape, 55)]
    public void TheLineIsInTheOpenersPaletteAndTheOriginsColour(OptionsOrigin origin, int color)
    {
        var state = Open("a.sav", origin);
        Assert.Equal([$"#0 textLoad Text 0,92 320x17 visible color={color} secondaryColor={color} \"LOADING\""],
            _harness.Dump().Split('\n').Where(static line => line.StartsWith('#')));
        Assert.False(state.IsScreen);
        for (var index = 0; index < 256; index++) Assert.Equal(_below.Palette[(byte)index], state.Palette[(byte)index]);
    }

    [Theory]
    [InlineData(OptionsOrigin.Menu, "LoadGame.png")]
    [InlineData(OptionsOrigin.Battlescape, "LoadGameBattle.png")]
    public void TheLineIsCentredAndInABattleInHighContrast(OptionsOrigin origin, string snapshot)
    {
        Open("a.sav", origin);
        _harness.MatchSnapshot(TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", snapshot));
    }

    [Fact]
    public void TheSaveIsLoadedAfterTenPasses()
    {
        // The push runs the first pass.
        Open("a.sav");
        _harness.Advance(10, 9);
        Assert.Empty(_application.Loaded);
        Assert.Equal(0, _flashes);
        _harness.Advance(10);
        Assert.Equal(["a.sav"], _application.Loaded);
        Assert.Equal(1, _flashes);
        Assert.Same(_below, _harness.Top);
    }

    /// <summary>The load would wait for the step of X-COM's AI with the window frozen, or be refused.</summary>
    [Fact]
    public void TheLoadWaitsForAStepOfTheAi()
    {
        _application.SaveWaits = true;
        var state = Open("a.sav");
        _harness.Advance(10, 40);
        Assert.Same(state, _harness.Top);
        Assert.Empty(_application.Loaded);
        _application.SaveWaits = false;
        _harness.Advance(10);
        Assert.Equal(["a.sav"], _application.Loaded);
        Assert.Same(_below, _harness.Top);
    }

    [Theory]
    [InlineData(OptionsOrigin.Menu, false, 34)]
    [InlineData(OptionsOrigin.Battlescape, false, 35)]
    [InlineData(OptionsOrigin.Menu, true, 34)]
    public void AFailureIsToldInTheColoursOfTheOrigin(OptionsOrigin origin, bool unsupported, int color)
    {
        _application.LoadFailure = new LoadFailure("BROKEN", unsupported);
        Open("a.sav", origin);
        _harness.Advance(10, 10);
        var message = Assert.IsType<ErrorMessageState>(_harness.Top);
        Assert.Equal((unsupported ? "Not available yet: BROKEN" : "NOT LOADED\u0002BROKEN", (byte)color), (message.Message.Content, message.Window.Color));
        Assert.Equal([_below, message], _harness.Compositor.States);
        Assert.Equal(1, _flashes);
        // The player can close it at once.
        _harness.Key("keyOk");
        Assert.Same(_below, _harness.Top);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AQuickLoadWithoutAQuickSaveDoesNothing(bool saved)
    {
        if (saved) _application.Saves.Entries.Add(ListLoadStateTests.Save("quick", "QUICK", 1, reserved: true));
        Open(_application.Saves.QuickSave);
        Assert.Equal(!saved, ReferenceEquals(_below, _harness.Top));
        _harness.Advance(10, 12);
        Assert.Equal(saved ? ["quick"] : [], _application.Loaded);
    }

    [Fact]
    public void WhatWasPressedDuringTheLoadIsDropped()
    {
        Open("a.sav");
        _harness.Advance(10, 10);
        // The events SDL kept while the save was read.
        _harness.Cycle(Click(GameInputEventKind.PointerPressed), Click(GameInputEventKind.PointerReleased),
            GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, 13, InputKeyModifiers.None, false));
        Assert.Same(_below, _harness.Top);
        Assert.Equal(0u, _harness.Context.HeldButtons);
        // The next poll's count.
        _harness.Click(_below.NewGame);
        Assert.IsType<NewGameState>(_harness.Top);

        GameInputEvent Click(GameInputEventKind kind)
        {
            var display = _harness.App.Display;
            return GameInputEvent.PointerButtonChange(kind, 0, 1, (float)(110 * display.ScaleX), (float)(100 * display.ScaleY), 1, 1);
        }
    }

    [Fact]
    public void AKeyATextAndANotchOfTheLoadAreDroppedAndTheWindowsEventsAndReleasesAreKept()
    {
        var harness = new ScreenHarness(strings: ListLoadStateTests.Strings, options: UserOptions.Defaults.With("allowResize", "true"));
        var recorder = harness.Push(static context => new RecordingState(context));
        harness.Push(context => new LoadGameState(context, _application, OptionsOrigin.Menu, "a.sav", recorder.Palette));
        harness.Advance(10, 10);
        Assert.Same(recorder, harness.Top);
        recorder.Kinds.Clear();
        GameInputEvent[] pressed =
        [
            GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, 27, InputKeyModifiers.None, false),
            GameInputEvent.TextEntry(0, 1, "x"),
            GameInputEvent.PointerWheel(0, 1, 100, 100, 0, 1),
            GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 1, 100, 100, 1, 1),
        ];
        var (width, height) = (harness.App.Display.Settings.DisplayWidth + 40, harness.App.Display.Settings.DisplayHeight + 30);
        harness.Cycle([.. pressed, GameInputEvent.Key(GameInputEventKind.KeyReleased, 0, 1, 0, 27, InputKeyModifiers.None, false),
            GameInputEvent.Resize(0, 1, width, height)]);
        Assert.Equal([InterfaceActionKind.KeyUp], recorder.Kinds.Where(static kind => kind != InterfaceActionKind.MouseMotion));
        Assert.Equal((width, height), (harness.App.Display.Settings.DisplayWidth, harness.App.Display.Settings.DisplayHeight));
        // The next poll has them all.
        foreach (var input in pressed)
        {
            recorder.Kinds.Clear();
            harness.Cycle(input);
            Assert.Contains(recorder.Kinds, static kind => kind is InterfaceActionKind.KeyDown or InterfaceActionKind.MouseButtonDown);
        }
    }

    private sealed class RecordingState(ScreenContext context) : ScreenState(context)
    {
        public List<InterfaceActionKind> Kinds { get; } = [];

        public override void Handle(InterfaceAction action)
        {
            Kinds.Add(action.Kind);
            base.Handle(action);
        }
    }

    /// <summary>LoadGameState::LoadGameState: a load over a battle stops its ambience, whatever becomes of the load.</summary>
    [Theory]
    [InlineData(OptionsOrigin.Battlescape, true)]
    [InlineData(OptionsOrigin.Geoscape, false)]
    public void ALoadOverABattleStopsItsAmbience(OptionsOrigin origin, bool stops)
    {
        using var audio = new AudioService(static () => null);
        _harness.Context.Audio = audio;
        audio.LoopAmbience("BATTLE.CAT", 1);
        audio.AmbientVolume = 0.8;
        Open("a.sav", origin);
        Assert.Equal((stops ? 2 : 1, stops ? null : 0.8), (audio.Cues.Count(static cue => cue.Bus == AudioBus.Ambient), audio.AmbientVolume));
    }

    private LoadGameState Open(string file, OptionsOrigin origin = OptionsOrigin.Menu) =>
        _harness.Push(context => new LoadGameState(context, _application, origin, file, _below.Palette));
}
