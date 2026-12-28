using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The save behind its line of text (Phase 8 branch 2 S8).</summary>
public sealed class SaveGameStateTests
{
    private readonly MenuApplication _application = new();
    private readonly ScreenHarness _harness = new(strings: ListSaveStateTests.Strings);
    private readonly MainMenuState _below;

    public SaveGameStateTests()
    {
        _below = _harness.Push(context => new MainMenuState(context, _application));
        ErrorMessageStateTests.OpenWindow(_harness);
    }

    [Theory]
    [InlineData(OptionsOrigin.Geoscape, 45)]
    [InlineData(OptionsOrigin.Battlescape, 55)]
    public void TheLineIsInTheOpenersPaletteAndTheOriginsColour(OptionsOrigin origin, int color)
    {
        var state = Open(SaveKind.Quick, origin);
        Assert.Equal([$"#0 textLoad Text 0,92 320x17 visible color={color} secondaryColor={color} \"SAVING\""],
            _harness.Dump().Split('\n').Where(static line => line.StartsWith('#')));
        Assert.False(state.IsScreen);
        for (var index = 0; index < 256; index++) Assert.Equal(_below.Palette[(byte)index], state.Palette[(byte)index]);
    }

    [Theory]
    [InlineData(OptionsOrigin.Geoscape, "SaveGame.png")]
    [InlineData(OptionsOrigin.Battlescape, "SaveGameBattle.png")]
    public void TheLineIsCentredAndInABattleInHighContrast(OptionsOrigin origin, string snapshot)
    {
        Open(SaveKind.Quick, origin);
        _harness.MatchSnapshot(TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", snapshot));
    }

    [Theory]
    [InlineData(SaveKind.Quick)]
    [InlineData(SaveKind.Instant)]
    [InlineData(SaveKind.AutoGeoscape)]
    [InlineData(SaveKind.AutoBattlescape)]
    [InlineData(SaveKind.Ironman)]
    public void TheSaveIsWrittenAfterTenPassesAndTheGameGoesOn(SaveKind kind)
    {
        // The push runs the first pass.
        Open(kind);
        _harness.Advance(10, 9);
        Assert.Empty(_application.Saved);
        _harness.Advance(10);
        Assert.Equal(new SaveRequest(kind), Assert.Single(_application.Saved));
        Assert.Same(_below, _harness.Top);
        Assert.Equal(0, _application.Closes);
    }

    /// <summary>The reference saves between two steps of X-COM's AI; one may be running when the ten passes are over.</summary>
    [Theory]
    [InlineData(5)]
    [InlineData(40)]
    public void TheSaveWaitsForAStepOfTheAi(int passes)
    {
        _application.SaveWaits = true;
        var state = Open(SaveKind.Quick);
        _harness.Advance(10, passes);
        Assert.Same(state, _harness.Top);
        Assert.Empty(_application.Saved);
        _application.SaveWaits = false;
        _harness.Advance(10, Math.Max(1, 10 - passes));
        Assert.Equal(new SaveRequest(SaveKind.Quick), Assert.Single(_application.Saved));
        Assert.Same(_below, _harness.Top);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ANamedSaveClosesTheListAndThePauseAlsoWhenItFails(bool ironman, bool fails)
    {
        _application.Ironman = ironman;
        if (fails) _application.SaveFailure = "DISK FULL";
        var pause = _harness.Push(context => new PauseState(context, _application));
        _harness.Push(context => new ListSaveState(context, _application, OptionsOrigin.Geoscape));
        Open(SaveKind.Named);
        _harness.Advance(10, 10);
        // An ironman campaign's list has no pause below it.
        ScreenState[] left = ironman ? [_below, pause] : [_below];
        Assert.Equal(left, _harness.Compositor.States.Where(static state => state is not ErrorMessageState));
        Assert.Equal(fails, _harness.Top is ErrorMessageState);
    }

    [Theory]
    [InlineData(OptionsOrigin.Geoscape, 34)]
    [InlineData(OptionsOrigin.Battlescape, 35)]
    public void AFailureIsToldInTheColoursOfTheOrigin(OptionsOrigin origin, int color)
    {
        _application.SaveFailure = "DISK FULL";
        Open(SaveKind.Quick, origin);
        _harness.Advance(10, 10);
        var message = Assert.IsType<ErrorMessageState>(_harness.Top);
        Assert.Equal(("NOT SAVED\u0002DISK FULL", (byte)color), (message.Message.Content, message.Window.Color));
        _harness.Key("keyOk");
        Assert.Same(_below, _harness.Top);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhatWasPressedDuringTheSaveIsDroppedUnlessItFailed(bool fails)
    {
        if (fails) _application.SaveFailure = "DISK FULL";
        Open(SaveKind.Quick);
        _harness.Advance(10, 10);
        _harness.Cycle(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, 13, InputKeyModifiers.None, false));
        // The key reaches the message, which it closes; without one it would reach the menu and is dropped.
        Assert.Same(_below, _harness.Top);
        var discarded = 0;
        _harness.Context.DiscardInput = () => discarded++;
        Open(SaveKind.Quick);
        _harness.Advance(10, 10);
        Assert.Equal(fails ? 0 : 1, discarded);
    }

    private SaveGameState Open(SaveKind kind, OptionsOrigin origin = OptionsOrigin.Geoscape) =>
        _harness.Push(context => new SaveGameState(context, _application, origin, new SaveRequest(kind), _below.Palette));
}
