using Oxce.Engine.Audio;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Oxce.UnitTests.Resources;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>SelectMusicTrackState (Phase 8 branch 5 S14).</summary>
public sealed class SelectMusicTrackStateTests : IDisposable
{
    private readonly SoundLibraryTests.Game _game = new("musics:\n  - type: GMTACTIC2\n  - type: GMSTORY\n  - type: GMGEO2\n  - type: GMTACTIC1\n  - type: GMGEO1\n");
    private readonly HeldLoads _loads = new();
    private readonly AudioService _audio;
    private readonly ScreenHarness _harness = new(strings: new Dictionary<string, string>
    {
        ["STR_SELECT_MUSIC_TRACK"] = "TRACKS",
        ["STR_CANCEL_UC"] = "CANCEL",
        ["GMGEO2"] = "GLOBE",
    });

    public SelectMusicTrackStateTests()
    {
        foreach (var name in new[] { "gmgeo1", "gmgeo2", "gmstory", "gmtactic1", "gmtactic2" }) _game.Write($"SOUND/{name}.wav", Formats.SoundFileCodecTests.Wave(1, 2, 3));
        _audio = new AudioService(static () => new RecordingAudioDevice(), random: static _ => 0, loads: _loads, decode: static _ => { });
        _audio.SetContent(null, RuntimeInterfaceSounds.Default, MusicLibraryTests.Library(_game));
        _harness.Context.Audio = _audio;
    }

    public void Dispose()
    {
        _audio.Dispose();
        _game.Dispose();
    }

    [Fact]
    public void OnTheGeoscapeItIsTheReferencesLayoutWithTheGlobesTracksByName()
    {
        var state = Open(null);
        Assert.Equal(
        [
            "#0 window Window 20,20 216x160 visible color=120 innerColor=0",
            "#1 text Text 25,32 206x17 visible color=121 secondaryColor=121 \"TRACKS\"",
            "#2 button TextButton 58,156 140x16 visible color=125 textColor=125 \"CANCEL\"",
        ], _harness.Dump().Split('\n').Where(static line => line.StartsWith('#')).Take(3));
        Assert.Equal((33, 52, 180, 96, 8, true), (state.List.X, state.List.Y, state.List.Width, state.List.Height, state.List.Margin, state.List.Selectable));
        Assert.Equal((false, WindowPopup.Both), (state.IsScreen, state.Window.Popup));
        Assert.Equal(["GMGEO1", "GLOBE"], Rows(state));
        Assert.Equal([(byte)122, (byte)122], Colors(state));
    }

    [Theory]
    // The track that plays is there too, whatever its name is, and has the other colour.
    [InlineData(null, new[] { "GMGEO1", "GMGEO2", "GMSTORY" }, (byte)122, (byte)123)]
    [InlineData(0, new[] { "GMSTORY", "GMTACTIC1", "GMTACTIC2" }, (byte)44, (byte)87)]
    [InlineData(2, new[] { "GMSTORY", "GMTACTIC1", "GMTACTIC2" }, (byte)44, (byte)87)]
    public void TheTrackThatPlaysIsMarked(int? depth, string[] tracks, byte color, byte current)
    {
        _audio.PlayTrack("GMSTORY");
        Settle();
        var state = Open(depth);
        Assert.Equal(tracks, state.Tracks);
        Assert.Equal(tracks.Select(track => track == "GMSTORY" ? current : color), Colors(state));
        Assert.Equal(depth is null ? 20 : 52, state.Window.X);
        if (depth is { } level) Assert.Equal(_harness.Context.Content.GetPalette(level == 0 ? "PAL_BATTLESCAPE" : "PAL_BATTLESCAPE_2").Colors[100], state.Palette[100]);
    }

    [Fact]
    public void AClickStartsTheTrackAndClosesTheWindow()
    {
        var state = Open(null);
        _harness.Click(state.List.X + 20, state.List.GetRowY(1) + 3);
        Assert.DoesNotContain(state, _harness.Compositor.States);
        Settle();
        Assert.Equal(("GMGEO2", AudioCueKind.LoopedTrack, AudioCueOutcome.Played), (_audio.CurrentTrack, _audio.Cues[^1].Kind, _audio.Cues[^1].Outcome));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancelChangesNothing(bool key)
    {
        var state = Open(0);
        if (key) _harness.Key("keyCancel");
        else _harness.Click(state.Cancel);
        Assert.DoesNotContain(state, _harness.Compositor.States);
        Assert.Equal("", _audio.CurrentTrack);
        Assert.DoesNotContain(_audio.Cues, static cue => cue.Bus == AudioBus.Music);
    }

    [Fact]
    public void WithoutAnyMusicTheListIsEmptyAndAClickDoesNothing()
    {
        _harness.Context.Audio = null;
        var state = Open(null);
        Assert.Empty(state.Tracks);
        _harness.Click(state.List.X + 20, state.List.Y + 3);
        Assert.Same(state, _harness.Top);
    }

    private SelectMusicTrackState Open(int? depth)
    {
        var state = _harness.Push(context => new SelectMusicTrackState(context, depth));
        ErrorMessageStateTests.OpenWindow(_harness);
        return state;
    }

    private static string[] Rows(SelectMusicTrackState state) => [.. Enumerable.Range(0, state.List.TextRowCount).Select(row => state.List.GetCellText(row, 0))];

    private static byte[] Colors(SelectMusicTrackState state) => [.. Enumerable.Range(0, state.List.TextRowCount).Select(row => state.List.Cell(row, 0).Color)];

    private void Settle()
    {
        _loads.Run();
        _audio.Update();
    }
}
