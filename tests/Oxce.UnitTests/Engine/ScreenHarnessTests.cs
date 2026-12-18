using Oxce.Core.Graphics;
using Oxce.Core.Options;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Formats.Binary;
using Oxce.Formats.Images;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>ADR 0049's screen harness and its public fixture mod (Phase 8 branch 1 S15).</summary>
public sealed class ScreenHarnessTests
{
    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_TITLE"] = "HARNESS",
        ["STR_OK"] = "OK",
    };

    [Fact]
    public void TheDumpListsTheTopsWidgetsWithTheFixturesInterfaceColoursAndTexts()
    {
        var harness = new ScreenHarness(strings: Strings);
        harness.Push(static context => new HarnessState(context));
        Assert.Equal(
            """
            stack HarnessState
            palette c2388b245ee012ca
            #0 window Window 0,0 320x200 visible color=5 innerColor=0
            #1 title Text 10,10 300x17 visible color=8 secondaryColor=8 "HARNESS"
            #2 button TextButton 100,170 120x16 visible color=6 textColor=7 "OK"
            #3 list TextList 10,40 300x80 visible color=9 secondaryColor=0 arrowColor=11 "A1|B1 / A2|B2"
            #4 - TextEdit 10,140 100x9 visible color=10 secondaryColor=10 ""

            """.ReplaceLineEndings("\n"),
            harness.Dump());
    }

    [Fact]
    public void ClicksKeysByOptionAndTextReachTheScreenThroughTheApp()
    {
        var harness = new ScreenHarness(strings: Strings);
        var state = harness.Push(static context => new HarnessState(context));

        harness.Click(state.Button);
        Assert.Equal(["click"], state.Log);

        harness.Key("keyOk");
        Assert.Equal(["click", "ok"], state.Log);

        // A right click misses the left-button handler; a click on the edit focuses it and typed text reaches it.
        harness.Click(state.Button, button: 3);
        Assert.Equal(["click", "ok"], state.Log);
        harness.Click(state.Edit);
        Assert.True(state.Edit.IsFocused);
        harness.Type("AB1");
        Assert.Equal("AB1", state.Edit.Content);
        Assert.Contains("modal #4\n", harness.Dump(), StringComparison.Ordinal);
        Assert.Contains("#4 - TextEdit 10,140 100x9 visible color=10 secondaryColor=10 \"AB1\"", harness.Dump(), StringComparison.Ordinal);
    }

    [Fact]
    public void APushedScreenTakesTheRefreshedPointerAndPopsBackToTheOneBelow()
    {
        var harness = new ScreenHarness(strings: Strings);
        var below = harness.Push(static context => new HarnessState(context));
        harness.Move(30, 40);
        var above = harness.Push(static context => new HarnessState(context));
        Assert.Equal((30, 40), above.LastMotion);
        Assert.Equal("stack HarnessState > HarnessState", harness.Dump().Split('\n')[0]);

        harness.Compositor.Pop();
        harness.Cycle();
        Assert.Same(below, harness.Top);
    }

    [Fact]
    public void TheSnapshotBesideTheTestMatchesTheFrameAndItsPalette()
    {
        var harness = new ScreenHarness(strings: Strings);
        harness.Push(static context => new HarnessState(context));
        harness.MatchSnapshot(SnapshotPath("ScreenHarness.png"));

        // The PNG is the frame and the screen palette: a changed pixel is a mismatch.
        var frame = harness.Frame();
        var decoded = IndexedPngCodec.Decode(new BinaryDataReader(ScreenHarness.EncodePng(frame, harness.Compositor.Palette)));
        Assert.Equal(frame.Pixels.ToArray(), decoded.Pixels.ToArray());
        Assert.Equal(harness.Compositor.Palette[5], decoded.Palette[5]);
        if (ScreenHarness.UpdateSnapshots) return;
        ScreenHarness.MatchSnapshot(SnapshotPath("ScreenHarness.png"), frame, harness.Compositor.Palette);
        frame.SetPixel(0, 0, unchecked((byte)(frame.GetPixel(0, 0) + 1)));
        Assert.ThrowsAny<Exception>(() => ScreenHarness.MatchSnapshot(SnapshotPath("ScreenHarness.png"), frame, harness.Compositor.Palette));
        frame.SetPixel(0, 0, unchecked((byte)(frame.GetPixel(0, 0) - 1)));
        Assert.ThrowsAny<Exception>(() => ScreenHarness.MatchSnapshot(SnapshotPath("ScreenHarness.png"), frame, harness.Compositor.Palette.WithColors(5, [new Rgba32(1, 2, 3)])));
    }

    [Fact]
    public void AnOwnedAssetSnapshotComparesTheFramesHash()
    {
        var harness = new ScreenHarness(strings: Strings);
        harness.Push(static context => new HarnessState(context));
        var hash = ScreenHarness.FrameHash(harness.Frame(), harness.Compositor.Palette);
        harness.MatchSnapshotHash(hash, "screen-harness-hash");

        var other = new IndexedSurface(2, 1);
        other.SetPixel(1, 0, 1);
        Assert.NotEqual(ScreenHarness.FrameHash(new IndexedSurface(2, 1), harness.Compositor.Palette), ScreenHarness.FrameHash(other, harness.Compositor.Palette));
        Assert.NotEqual(
            ScreenHarness.FrameHash(other, harness.Compositor.Palette),
            ScreenHarness.FrameHash(other, harness.Compositor.Palette.WithColors(1, [new Rgba32(1, 2, 3)])));
    }

    [Fact]
    public void AScreenPushedByAnEventThinksOnceBeforeItsInitAsInTheHostsLoop()
    {
        // Game::run: init at the top of a pass, the poll, then the top's think whatever _init is.
        var harness = new ScreenHarness(strings: Strings);
        var state = harness.Push(static context => new HarnessState(context));
        var probe = new HarnessState(harness.Context);
        state.Button.OnMouseClick(_ => harness.Compositor.Push(probe));
        harness.Click(state.Button);
        Assert.Equal([false], probe.Thinks);
        Assert.Equal(0, probe.Inits);
        harness.Cycle();
        Assert.Equal([false, true], probe.Thinks);
        Assert.Equal(1, probe.Inits);
    }

    [Fact]
    public void AdvanceMovesTheClockAndRunsTheCyclesWhichAPausedAppDoesNotThink()
    {
        var harness = new ScreenHarness(options: UserOptions.Defaults.With("pauseMode", "1"), strings: Strings);
        var state = harness.Push(static context => new HarnessState(context));
        var start = harness.App.Clock.Now();
        var thinks = state.Thinks.Count;
        harness.Advance(250, cycles: 3);
        Assert.Equal(start + 250, harness.App.Clock.Now());
        Assert.Equal(thinks + 3, state.Thinks.Count);

        harness.Cycle(GameInputEvent.Simple(GameInputEventKind.WindowMinimized, 0, 1));
        Assert.Equal(ScreenRunningState.Paused, harness.App.RunningState);
        harness.Advance(10, cycles: 2);
        Assert.Equal(thinks + 3, state.Thinks.Count);
    }

    [Fact]
    public void TheBaseSizeCentresTheScreenAndALogicalPositionWithNoWindowPositionIsRefused()
    {
        // A 640x400 base on the default 640x400 display is a 1:1 scale; a 1280x800 base halves it.
        var harness = new ScreenHarness(strings: Strings, baseWidth: 640, baseHeight: 400);
        var state = harness.Push(static context => new HarnessState(context));
        Assert.Contains("#2 button TextButton 260,270 120x16", harness.Dump(), StringComparison.Ordinal);
        harness.Click(state.Button);
        Assert.Equal(["click"], state.Log);

        var halved = new ScreenHarness(strings: Strings, baseWidth: 1280, baseHeight: 800);
        halved.Push(static context => new HarnessState(context));
        halved.Move(2, 2);
        Assert.Throws<InvalidOperationException>(() => halved.Move(3, 3));
    }

    [Fact]
    public void AMissingSnapshotAndAHashMismatchFail()
    {
        var harness = new ScreenHarness(strings: Strings);
        harness.Push(static context => new HarnessState(context));
        if (!ScreenHarness.UpdateSnapshots)
        {
            Assert.ThrowsAny<Exception>(() => harness.MatchSnapshot(SnapshotPath("Missing.png")));
            Assert.False(File.Exists(SnapshotPath("Missing.png")));
        }

        var written = TestFixtures.RepositoryPath("fixtures", "private", "snapshots", "screen-harness-mismatch.png");
        if (File.Exists(written)) File.Delete(written);
        Assert.ThrowsAny<Exception>(() => harness.MatchSnapshotHash("0", "screen-harness-mismatch"));
        var png = IndexedPngCodec.Decode(new BinaryDataReader(File.ReadAllBytes(written)));
        Assert.Equal(harness.Frame().Pixels.ToArray(), png.Pixels.ToArray());
        File.Delete(written);
    }

    private static string SnapshotPath(string name) =>
        TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", name);

    /// <summary>A screen of the fixture's <c>harness</c> category with one widget of each text kind.</summary>
    private sealed class HarnessState : ScreenState
    {
        public HarnessState(ScreenContext context)
            : base(context)
        {
            SetInterface("harness");
            var window = new Window(this, 320, 200);
            var title = new Text(300, 17, 10, 10);
            Button = new TextButton(120, 16, 100, 170);
            var list = new TextList(300, 80, 10, 40);
            Edit = new TextEdit(this, 100, 9, 10, 140);
            Add(window, "window", "harness");
            Add(title, "title", "harness");
            Add(Button, "button", "harness");
            list.SetColor(9);
            Add(list, "list", "harness");
            Add(Edit);
            CenterAllSurfaces();
            SetWindowBackground(window, "harness");
            title.SetBig();
            title.SetText(Tr("STR_TITLE").Text);
            Button.SetText(Tr("STR_OK").Text);
            Button.OnMouseClick(_ => Log.Add("click"));
            Button.OnKeyboardPress(_ => Log.Add("ok"), Context.Keys["keyOk"]);
            list.SetColumns(40, 40);
            list.AddRow("A1", "B1");
            list.AddRow("A2", "B2");
            Edit.SetColor(10);
            Edit.SetFocus(false);
        }

        public TextButton Button { get; }

        public TextEdit Edit { get; }

        public List<string> Log { get; } = [];

        public (int X, int Y)? LastMotion { get; private set; }

        /// <summary>Each think, with whether the state had been initialised.</summary>
        public List<bool> Thinks { get; } = [];

        public int Inits { get; private set; }

        public override void Init()
        {
            Inits++;
            base.Init();
        }

        public override void Think()
        {
            Thinks.Add(Inits > 0);
            base.Think();
        }

        public override void Handle(InterfaceAction action)
        {
            if (action.Kind == InterfaceActionKind.MouseMotion) LastMotion = ((int)action.PointerX, (int)action.PointerY);
            base.Handle(action);
        }
    }
}
