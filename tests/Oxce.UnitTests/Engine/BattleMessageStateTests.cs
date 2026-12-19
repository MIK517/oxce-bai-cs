using Oxce.Engine.Battlescape;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>
/// The battle's small screens on the layer (Phase 8 branch 1 S16): <see cref="InfoboxState"/>,
/// <see cref="ConfirmEndMissionState"/> and <see cref="AbortMissionState"/> through the screen harness, with the
/// fixture's <c>battlescape</c> category and its <c>restyle</c> add-on.
/// </summary>
public sealed class BattleMessageStateTests
{
    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_MISSION_OVER"] = "MISSION OVER",
        ["STR_UNITS_WITH_FATAL_WOUNDS_one"] = "{N} WOUNDED",
        ["STR_UNITS_WITH_FATAL_WOUNDS_other"] = "{N} WOUNDED",
        ["STR_END_MISSION_QUESTION"] = "END?",
        ["STR_OK"] = "OK",
        ["STR_CANCEL_UC"] = "CANCEL",
        ["STR_UNITS_IN_CRAFT_other"] = "CRAFT {N}",
        ["STR_UNITS_IN_ENTRANCE_other"] = "ENTRANCE {N}",
        ["STR_UNITS_IN_EXIT_other"] = "EXIT {N}",
        ["STR_UNITS_OUTSIDE_other"] = "OUTSIDE {N}",
        ["STR_ABORT_MISSION_QUESTION"] = "ABORT?",
    };

    private static ScreenHarness Harness(RuntimeContentKind kind = RuntimeContentKind.Public, int baseWidth = ScreenContext.OriginalWidth) =>
        new(kind == RuntimeContentKind.Public ? ScreenHarness.PublicContent : ScreenHarness.RestyledContent, strings: Strings, baseWidth: baseWidth);

    public enum RuntimeContentKind { Public, Restyled }

    [Fact]
    public void TheInfoboxIsAHighContrastFrameWithTheCentredMessageInTheBattlescapesColours()
    {
        var harness = Harness();
        var state = harness.Push(static context => new InfoboxState(context, "PANIC"));
        // SavedBattleGame::setPaletteByDepth at depth 0.
        var battlescape = ScreenHarness.PublicContent.GetPalette("PAL_BATTLESCAPE").Colors;
        Assert.All(Enumerable.Range(0, 256), index => Assert.Equal(battlescape[index], state.Palette[(byte)index]));
        Assert.False(state.IsScreen);
        Assert.Equal(
            """
            stack InfoboxState
            palette 6daee6b334a3cb05
            #0 infoBox Frame 34,10 261x122 visible color=17 secondaryColor=18
            #1 infoBoxText Text 39,15 251x112 visible color=19 secondaryColor=20 "PANIC"

            """.ReplaceLineEndings("\n"),
            harness.Dump());
    }

    [Fact]
    public void TheInfoboxWithAnOkButtonStaysUntilItsButtonOrKeysCloseIt()
    {
        var harness = Harness();
        var below = harness.Push(static context => new ConfirmEndMissionState(context, 1, static () => { }));
        var state = harness.Push(static context => new InfoboxOKState(context, "DEAD"));
        Assert.False(state.IsScreen);
        Assert.Equal(
            """
            #0 infoBoxOK Frame 30,48 261x89 visible color=25 secondaryColor=26
            #1 infoBoxOKButton TextButton 100,112 120x18 visible color=27 textColor=28 "OK"
            #2 infoBoxOK Text 33,51 255x61 visible color=25 secondaryColor=26 "DEAD"
            """.ReplaceLineEndings("\n"),
            string.Join('\n', harness.Dump().Split('\n').SkipWhile(static line => !line.StartsWith("#0 infoBoxOK", StringComparison.Ordinal)).Take(3)));
        harness.MatchSnapshot(TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", "InfoboxOKState.png"));

        // Neither time, another key nor a press beside the button closes it (InfoboxState's do).
        harness.Advance(10 * InfoboxState.Delay);
        harness.KeyCode('x');
        harness.Click(5, 5);
        Assert.Same(state, harness.Top);
        harness.Click(state.Ok);
        Assert.Same(below, harness.Top);
        foreach (var key in new[] { "keyOk", "keyCancel" })
        {
            harness.Push(static context => new InfoboxOKState(context, "DEAD"));
            harness.Key(key);
            Assert.Same(below, harness.Top);
        }
    }

    [Fact]
    public void TheInfoboxWithAnOkButtonShowsTheCursorTheBattlescapeHid()
    {
        var harness = Harness();
        harness.Compositor.Cursor.SetVisible(false);
        harness.Push(static context => new InfoboxState(context, "PANIC"));
        Assert.False(harness.Compositor.Cursor.Visible);
        harness.Push(static context => new InfoboxOKState(context, "DEAD"));
        Assert.True(harness.Compositor.Cursor.Visible);
    }

    [Fact]
    public void EveryWindowTakesThePaletteOfTheBattlesDepth()
    {
        var harness = Harness();
        foreach (var create in new Func<ScreenContext, ScreenState>[]
        {
            static context => new InfoboxState(context, "PANIC", 2), static context => new InfoboxOKState(context, "DEAD", 2),
            static context => new ConfirmEndMissionState(context, 1, static () => { }, 2),
            static context => new AbortMissionState(context, new BattleAbortView(3, 1, 2, true, true, true), new Commands(), 7, static _ => { }, 2),
            static context => new NextTurnState(context, new BattleTurnNotice(1, BattleFaction.Player, [], false), static () => { }, depth: 2),
        })
            Assert.Equal(ScreenHarness.PublicContent.GetPalette("PAL_BATTLESCAPE_2").Colors[15], harness.Push(create).Palette[15]);
    }

    [Fact]
    public void TheInfoboxClosesOnAPressOrAfterItsDelayAndAnEmptyOneSooner()
    {
        var harness = Harness();
        harness.Push(static context => new ConfirmEndMissionState(context, 1, static () => { }));
        harness.Push(static context => new InfoboxState(context, "PANIC"));
        harness.Advance(InfoboxState.Delay - 1);
        Assert.IsType<InfoboxState>(harness.Top);
        harness.Advance(1);
        Assert.IsType<ConfirmEndMissionState>(harness.Top);

        harness.Push(static context => new InfoboxState(context, "PANIC"));
        harness.KeyCode('x');
        Assert.IsType<ConfirmEndMissionState>(harness.Top);

        harness.Push(static context => new InfoboxState(context, "PANIC"));
        harness.Click(0, 0, button: 3);
        Assert.IsType<ConfirmEndMissionState>(harness.Top);

        var empty = harness.Push(static context => new InfoboxState(context, ""));
        Assert.False(empty.Frame.Visible);
        Assert.False(empty.Text.Visible);
        harness.Advance(InfoboxState.EmptyDelay - 1);
        Assert.Same(empty, harness.Top);
        harness.Advance(1);
        Assert.IsType<ConfirmEndMissionState>(harness.Top);
    }

    [Fact]
    public void TheFatalWoundsWindowAsksWithTheCountAndOkEndsTheTurn()
    {
        var harness = Harness();
        var ended = 0;
        var state = harness.Push(context => new ConfirmEndMissionState(context, 2, () => ended++));
        Assert.Equal(
            """
            stack ConfirmEndMissionState
            palette 6daee6b334a3cb05
            #0 messageWindowBorder Window 0,0 320x144 visible color=12 innerColor=0
            #1 messageWindows Text 16,26 304x17 visible color=13 secondaryColor=14 "MISSION OVER"
            #2 messageWindows Text 16,54 304x17 visible color=13 secondaryColor=14 "2 WOUNDED"
            #3 messageWindows Text 0,80 320x17 visible color=13 secondaryColor=14 "END?"
            #4 messageWindowButtons TextButton 16,110 120x16 visible color=15 textColor=16 "OK"
            #5 messageWindowButtons TextButton 184,110 120x16 visible color=15 textColor=16 "CANCEL"

            """.ReplaceLineEndings("\n"),
            harness.Dump());

        harness.Click(state.Ok);
        Assert.Equal(1, ended);
        Assert.Empty(harness.Compositor.States);

        harness.Push(context => new ConfirmEndMissionState(context, 2, () => ended++));
        harness.Key("keyOk");
        Assert.Equal(2, ended);
        Assert.Empty(harness.Compositor.States);
    }

    [Theory]
    [InlineData("button")]
    [InlineData("keyCancel")]
    [InlineData("keyBattleAbort")]
    public void CancelClosesTheFatalWoundsWindowWithoutEndingTheTurn(string how)
    {
        var harness = Harness();
        var ended = 0;
        var state = harness.Push(context => new ConfirmEndMissionState(context, 1, () => ended++));
        if (how == "button") harness.Click(state.Cancel);
        else harness.Key(how);
        Assert.Equal(0, ended);
        Assert.Empty(harness.Compositor.States);
    }

    [Fact]
    public void TheAbortWindowShowsTheCraftExitAndOutsideLines()
    {
        var harness = Harness();
        harness.Push(static context => Abort(context, new BattleAbortView(3, 1, 2, InCraft: true, ExitShown: true, LinesShown: true), new Commands()));
        Assert.Equal(
            """
            stack AbortMissionState
            palette 6daee6b334a3cb05
            #0 messageWindowBorder Window 0,0 320x144 visible color=12 innerColor=0
            #1 messageWindows Text 16,20 304x17 visible color=13 secondaryColor=14 "CRAFT 3"
            #2 messageWindows Text 16,40 304x17 visible color=13 secondaryColor=14 "EXIT 1"
            #3 messageWindows Text 16,60 304x17 visible color=13 secondaryColor=14 "OUTSIDE 2"
            #4 messageWindows Text 0,80 320x17 visible color=13 secondaryColor=14 "ABORT?"
            #5 messageWindowButtons TextButton 16,110 120x16 visible color=15 textColor=16 "OK"
            #6 messageWindowButtons TextButton 184,110 120x16 visible color=15 textColor=16 "CANCEL"

            """.ReplaceLineEndings("\n"),
            harness.Dump());
    }

    [Fact]
    public void WithoutAnExitTheEntranceAndOutsideLinesMoveAndABaseDefenseHidesThemAll()
    {
        var harness = Harness();
        var state = harness.Push(static context => Abort(context, new BattleAbortView(3, 0, 2, InCraft: false, ExitShown: false, LinesShown: true), new Commands()));
        Assert.Equal((26, "ENTRANCE 3", true), (state.InEntrance.Y, state.InEntrance.Content, state.InEntrance.Visible));
        Assert.Equal((54, true), (state.Outside.Y, state.Outside.Visible));
        Assert.False(state.InExit.Visible);

        var defense = harness.Push(static context => Abort(context, new BattleAbortView(3, 0, 2, InCraft: true, ExitShown: true, LinesShown: false), new Commands()));
        Assert.False(defense.InEntrance.Visible);
        Assert.False(defense.InExit.Visible);
        Assert.False(defense.Outside.Visible);
        Assert.Equal(20, defense.InEntrance.Y);
    }

    [Fact]
    public void OkSendsTheAbortClosesTheWindowAndHandsTheOutcomeOn()
    {
        var harness = Harness();
        var commands = new Commands { Result = [new BattleOutcomePending(false, true, 1)] };
        BattleOutcomePending? finished = null;
        var state = harness.Push(context => Abort(context, new BattleAbortView(1, 0, 0, true, false, true), commands, outcome => finished = outcome));
        harness.Click(state.Ok);
        Assert.Equal([new AbortMission(7)], commands.Sent);
        Assert.Equal(new BattleOutcomePending(false, true, 1), finished);
        Assert.Empty(harness.Compositor.States);
    }

    [Fact]
    public void ARefusedAbortKeepsTheWindowOpenWithItsCode()
    {
        var harness = Harness();
        var commands = new Commands { Result = [new CampaignActionBlocked("no") { Code = "battle.test-refusal" }] };
        var finished = false;
        var state = harness.Push(context => Abort(context, new BattleAbortView(1, 0, 0, true, false, true), commands, _ => finished = true));
        harness.Key("keyOk");
        Assert.Equal("battle.test-refusal", state.Refusal);
        Assert.False(finished);
        Assert.Same(state, harness.Top);

        harness.Key("keyBattleAbort");
        Assert.Empty(harness.Compositor.States);
        Assert.Single(commands.Sent);
    }

    [Fact]
    public void TheRestyleAddOnRecoloursTheMessageWindowsAndMovesNothing()
    {
        // S16's acceptance: the add-on's colours reach the screen; its pos is read and not applied, as State::add moves only a
        // surface added with a parent.
        var harness = Harness(RuntimeContentKind.Restyled);
        harness.Push(static context => Abort(context, new BattleAbortView(3, 1, 2, InCraft: true, ExitShown: true, LinesShown: true), new Commands()));
        var dump = harness.Dump();
        Assert.Contains("#1 messageWindows Text 16,20 304x17 visible color=33 secondaryColor=34 \"CRAFT 3\"", dump, StringComparison.Ordinal);
        Assert.Contains("#5 messageWindowButtons TextButton 16,110 120x16 visible color=35 textColor=16 \"OK\"", dump, StringComparison.Ordinal);
        Assert.Contains("#0 messageWindowBorder Window 0,0 320x144 visible color=12 innerColor=0", dump, StringComparison.Ordinal);
    }

    [Fact]
    public void ABattleBelowTheSurfaceTakesThePaletteOfItsDepthAndAStateWithoutACompositorCannotPop()
    {
        var harness = Harness();
        // Depth 4 asks for PAL_BATTLESCAPE_4, which no game and not the fixture has.
        Assert.Equal("Palette PAL_BATTLESCAPE_4 not found",
            Assert.Throws<InvalidOperationException>(() => new InfoboxState(harness.Context, "X", depth: 4)).Message);

        var lone = new ScreenContext(ScreenHarness.PublicContent, harness.Context.Language);
        var state = new ConfirmEndMissionState(lone, 1, static () => { });
        var error = Assert.Throws<InvalidOperationException>(() => state.Handle(InterfaceAction.KeyboardKey(true, lone.Keys["keyCancel"])));
        Assert.Contains("compositor", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Infobox")]
    [InlineData("ConfirmEndMission")]
    [InlineData("AbortMission")]
    public void EachWindowDrawsItsFrameBackgroundAndBigHighContrastText(string name)
    {
        // The frame's thickness and high contrast, TAC00.SCR behind the window, the big, aligned, high-contrast text.
        var harness = Harness();
        harness.Push<ScreenState>(name switch
        {
            "Infobox" => static context => new InfoboxState(context, string.Join(' ', Enumerable.Repeat("PANIC 123", 12))),
            "ConfirmEndMission" => static context => new ConfirmEndMissionState(context, 2, static () => { }),
            _ => static context => Abort(context, new BattleAbortView(3, 1, 2, InCraft: true, ExitShown: true, LinesShown: true), new Commands()),
        });
        harness.MatchSnapshot(SnapshotPath($"{name}State.png"));
    }

    [Fact]
    public void OnAWiderBaseEveryWindowIsCentredAndAScreenOfItsOwn()
    {
        var harness = Harness(baseWidth: 400);
        var box = harness.Push(static context => new InfoboxState(context, "PANIC"));
        Assert.Equal((74, 79), (box.Frame.X, box.Text.X));
        var confirm = harness.Push(static context => new ConfirmEndMissionState(context, 1, static () => { }));
        Assert.Equal((40, 56, 224), (confirm.Window.X, confirm.Title.X, confirm.Cancel.X));
        Assert.False(confirm.IsScreen);
        var abort = harness.Push(static context => Abort(context, new BattleAbortView(3, 0, 2, InCraft: false, ExitShown: false, LinesShown: true), new Commands()));
        Assert.Equal((40, 56, 26, 56, 54), (abort.Window.X, abort.InEntrance.X, abort.InEntrance.Y, abort.Outside.X, abort.Outside.Y));
        Assert.False(abort.IsScreen);
    }

    private static string SnapshotPath(string name) =>
        TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", name);

    private static AbortMissionState Abort(ScreenContext context, BattleAbortView view, Commands commands, Action<BattleOutcomePending>? aborted = null) =>
        new(context, view, commands, 7, aborted ?? (static _ => { }));

    private sealed class Commands : ICampaignCommandTarget
    {
        public List<ICampaignCommand> Sent { get; } = [];

        public ICampaignEvent[] Result { get; init; } = [];

        public CampaignCommandResult Execute(ICampaignCommand command)
        {
            Sent.Add(command);
            return new CampaignCommandResult(Result);
        }
    }
}
