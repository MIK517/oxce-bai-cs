using Oxce.Engine.Audio;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>
/// The briefing and the next turn screen on the layer (Phase 8 branch 1 S16b): <see cref="BriefingState"/> and
/// <see cref="NextTurnState"/> through the screen harness, with the fixture's <c>briefing</c> and <c>inventory</c>
/// categories and its deployment <c>STR_HARNESS_MISSION</c>, whose <c>briefing: textOffset</c> moves the craft and
/// briefing lines (S16b's acceptance).
/// </summary>
public sealed class BattleTurnStateTests
{
    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_OK"] = "OK",
        ["STR_HARNESS_MISSION"] = "HARNESS",
        ["STR_HARNESS_MISSION_BRIEFING"] = "GO IN",
        ["STR_OPERATION_UC"] = "OPERATION {0}",
        ["STR_OPENXCOM"] = "OXCE {0}",
        ["STR_TURN"] = "TURN {0}",
        ["STR_SIDE"] = "SIDE {0}",
        ["STR_XCOM"] = "XCOM",
        ["STR_ALIENS"] = "ALIENS",
        ["STR_PRESS_BUTTON_TO_CONTINUE"] = "PRESS",
        ["STR_REINFORCEMENTS_ALERT"] = "ALERT",
        ["STR_TELL_ME_MORE"] = "MORE",
        ["STR_HOT"] = "HOT",
        ["STR_COLD"] = "COLD",
        ["STR_SILENT"] = "",
        ["STR_LONG"] = "GO IN AND TAKE THE CRAFT BACK BEFORE THE ALIENS LEAVE THE SITE AT DAWN",
    };

    private static readonly Lazy<RuntimeBriefing> HarnessBriefing = new(static () =>
    {
        var rules = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(TestFixtures.PublicModsPath("screen-harness"))).Content.RuntimeRules;
        return rules.AlienDeployments[rules.AlienDeployments.GetRequired("STR_HARNESS_MISSION")].Value.Battle.Briefing;
    });

    private static ScreenHarness Harness(int geoscapeWidth = ScreenContext.OriginalWidth)
    {
        var harness = new ScreenHarness(strings: Strings);
        harness.App.Display.GeoscapeBase = (geoscapeWidth, ScreenContext.OriginalHeight);
        return harness;
    }

    /// <summary>The rules' briefing of the mission as CampaignBattles.QueryBriefing builds it from the deployment.</summary>
    private static BattleBriefing Briefing(RuntimeBriefing? data = null, bool operationName = true)
    {
        data ??= HarnessBriefing.Value;
        const string mission = "STR_HARNESS_MISSION";
        return new BattleBriefing(data.Title.Length != 0 ? data.Title : mission, data.Description.Length != 0 ? data.Description : mission + "_BRIEFING",
            data.Music, data.Background, data.Cutscene, data.Palette, data.TextOffset, data.ShowTarget, data.ShowCraft, operationName,
            "ALPHA", "CRAFT 1", BattlePhase.Briefing);
    }

    [Fact]
    public void AFixtureModMovesAndRecoloursTheBriefing()
    {
        // The branch's acceptance: the deployment's textOffset moves the lines and the restyle add-on's interface recolours them.
        var harness = new ScreenHarness(ScreenHarness.RestyledContent, strings: Strings);
        var state = harness.Push(static context => new BriefingState(context, Briefing()));
        var plain = Harness().Push(static context => new BriefingState(context, Briefing(HarnessBriefing.Value with { TextOffset = 0 })));
        var offset = HarnessBriefing.Value.TextOffset;
        Assert.NotEqual(0, offset);
        Assert.Equal((plain.Craft.Y + offset, plain.Description.Y + offset), (state.Craft.Y, state.Description.Y));
        Assert.Equal(((byte)24, (byte)25, (byte)22), (plain.Craft.Color, plain.Craft.SecondaryColor, plain.Ok.Color));
        Assert.Equal(((byte)38, (byte)39, (byte)36), (state.Craft.Color, state.Craft.SecondaryColor, state.Ok.Color));
        Assert.Contains("color=38 secondaryColor=39", harness.Dump(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheDeploymentsTextOffsetMovesTheCraftAndBriefingLines()
    {
        var harness = Harness();
        var state = harness.Push(static context => new BriefingState(context, Briefing()));
        Assert.True(state.IsScreen);
        Assert.Equal(
            """
            stack BriefingState
            palette 77f3ab4d358eb2d9
            #0 window Window 0,0 320x200 visible color=21 innerColor=0
            #1 button TextButton 100,164 120x18 visible color=22 textColor=23 "OK"
            #2 text Text 16,24 300x32 visible color=24 secondaryColor=25 "HARNESS"
            #3 text Text 16,40 300x17 invisible color=24 secondaryColor=25 "OPERATION ALPHA"
            #4 text Text 16,76 300x17 visible color=24 secondaryColor=25 "CRAFT 1"
            #5 text Text 16,92 274x94 visible color=24 secondaryColor=25 "GO IN"

            """.ReplaceLineEndings("\n"),
            harness.Dump());
    }

    [Fact]
    public void TheBriefingTakesTheGeoscapePaletteWithTheDeploymentsBackgroundBlock()
    {
        var harness = Harness();
        var state = harness.Push(static context => new BriefingState(context, Briefing()));
        var geoscape = ScreenHarness.PublicContent.GetPalette("PAL_GEOSCAPE").Colors;
        var block = ScreenHarness.PublicContent.GetPalette("BACKPALS.DAT").Colors;
        Assert.Equal(geoscape[0], state.Palette[0]);
        Assert.Equal(block[16], state.Palette[224]);
        Assert.Same(ScreenHarness.PublicContent.GetSurface("BACK_HARNESS"), state.Window.Background);
    }

    [Fact]
    public void WithoutOperationNamesTheTargetLineIsTheTargetAndTheDefaultsShowIt()
    {
        var harness = Harness();
        var data = HarnessBriefing.Value with { TextOffset = 0, ShowTarget = true };
        var state = harness.Push(context => new BriefingState(context, Briefing(data, operationName: false)));
        Assert.Equal(("ALPHA", true, 56, 72), (state.Target.Content, state.Target.Visible, state.Craft.Y, state.Description.Y));
    }

    [Fact]
    public void TheBriefingSwitchesToTheGeoscapesBaseAndOkBackToTheBattlescapesBeforeTheBattleStarts()
    {
        var harness = Harness(geoscapeWidth: 400);
        var started = 0;
        var widthAtStart = 0;
        var state = harness.Push(context => new BriefingState(context, Briefing(), () =>
        {
            started++;
            widthAtStart = context.BaseWidth;
        }));
        Assert.Equal((400, 40, 140), (harness.Context.BaseWidth, state.Window.X, state.Ok.X));
        harness.Click(state.Ok);
        Assert.Equal((1, ScreenContext.OriginalWidth, ScreenContext.OriginalWidth), (started, widthAtStart, harness.Context.BaseWidth));
        Assert.Empty(harness.Compositor.States);
    }

    [Theory]
    [InlineData("keyOk")]
    [InlineData("keyCancel")]
    public void TheOkAndCancelKeysConfirmTheBriefing(string key)
    {
        var harness = Harness();
        var started = 0;
        harness.Push(context => new BriefingState(context, Briefing(), () => started++));
        harness.Key(key);
        Assert.Equal(1, started);
        Assert.Empty(harness.Compositor.States);
    }

    [Fact]
    public void AnInformationOnlyBriefingOnlyClosesAndPlaysNothingUnlessItIsAWavesBriefing()
    {
        var harness = Harness(geoscapeWidth: 400);
        var started = 0;
        using var audio = new AudioService(static () => null);
        harness.Context.Audio = audio;
        var info = harness.Push(context => new BriefingState(context, Briefing(), () => started++, infoOnly: true));
        Assert.True(info.DisablesCutsceneAndMusic);
        Assert.Empty(audio.Cues);
        harness.Key("keyOk");
        Assert.Equal((0, ScreenContext.OriginalWidth), (started, harness.Context.BaseWidth));

        var wave = harness.Push(context => new BriefingState(context, Briefing(), () => started++, infoOnly: true, customBriefing: true));
        Assert.False(wave.DisablesCutsceneAndMusic);
        Assert.Equal(["GMHARNESS"], audio.Cues.Select(static cue => cue.Set));
        harness.Key("keyOk");
        Assert.Equal(0, started);
    }

    [Fact]
    public void TheCutscenePlaysOnceAndTheMusicOnTheReturnToTheBriefing()
    {
        var harness = Harness();
        var cutscenes = new List<string>();
        using var audio = new AudioService(static () => null);
        harness.Context.Audio = audio;
        var data = HarnessBriefing.Value with { Cutscene = "HARNESS_VIDEO" };
        var state = harness.Push(context => new BriefingState(context, Briefing(data), playCutscene: cutscenes.Add));
        Assert.Equal(["HARNESS_VIDEO"], cutscenes);
        Assert.Empty(audio.Cues);
        // The return to the briefing: the compositor's init of the new top after the state above pops.
        harness.Push(static context => new InfoboxState(context, "X"));
        harness.Advance(InfoboxState.Delay);
        harness.Cycle();
        Assert.Same(state, harness.Top);
        Assert.Equal(["HARNESS_VIDEO"], cutscenes);
        Assert.Equal(["GMHARNESS"], audio.Cues.Select(static cue => cue.Set));
    }

    [Fact]
    public void ABriefingWithoutADisplayIsRefused()
    {
        var harness = Harness();
        var lone = new ScreenContext(ScreenHarness.PublicContent, harness.Context.Language);
        var error = Assert.Throws<InvalidOperationException>(() => new BriefingState(lone, Briefing()));
        Assert.Contains("display", error.Message, StringComparison.Ordinal);
    }

    private static NextTurnState NextTurn(ScreenContext context, BattleTurnNotice notice, Action? closed = null, int turnLimit = 0,
        int messageY = 0, bool skipScreen = false, Action? showBriefing = null) =>
        new(context, notice, closed ?? (static () => { }), turnLimit, messageY, "BACK_HARNESS", 9, "1.0", skipScreen, showBriefing);

    [Fact]
    public void TheNextTurnScreenShowsTheAlertTurnSideAndEnvironmentLinesAtTheMessagesHeight()
    {
        var harness = Harness();
        var notice = new BattleTurnNotice(8, BattleFaction.Hostile,
            [new BattleEnvironmentLine(BattleFaction.Hostile, "STR_HOT", 40), new BattleEnvironmentLine(BattleFaction.Neutral, "STR_COLD", 41)],
            Reinforcements: true, ReinforcementBriefing: ScreenHarness.WaveBriefing);
        var state = harness.Push(context => NextTurn(context, notice, turnLimit: 10, messageY: -4));
        Assert.True(state.IsScreen);
        Assert.Equal(
            """
            stack NextTurnState
            palette 6daee6b334a3cb05
            #0 - Surface 0,0 320x320 visible
            #1 - Window 0,-4 320x200 visible color=255 innerColor=0
            #2 messageWindows Text 0,4 320x33 visible color=255 secondaryColor=255 "ALERT"
            #3 messageWindowButtons TextButton 100,41 120x16 visible color=15 textColor=16 "MORE"
            #4 messageWindows Text 0,64 320x17 visible color=13 secondaryColor=14 "OXCE 1.0"
            #5 messageWindows Text 0,88 320x17 visible color=255 secondaryColor=255 "TURN 8/10"
            #6 messageWindows Text 0,104 320x17 visible color=13 secondaryColor=14 "SIDE ALIENS"
            #7 messageWindows Text 0,128 320x17 visible color=13 secondaryColor=14 "PRESS"
            #8 messageWindows Text 0,152 320x33 visible color=40 secondaryColor=40 "HOT"
            #9 messageWindows Text 0,168 320x17 visible color=41 secondaryColor=41 "COLD"

            """.ReplaceLineEndings("\n"),
            harness.Dump());
        Assert.Equal(9, state.Background.Buffer!.GetPixel(5, 300));
        Assert.Same(ScreenHarness.PublicContent.GetSurface("BACK_HARNESS"), state.Window.Background);
    }

    [Fact]
    public void OnAWiderBaseTheScreenIsCentredAndTheBackgroundStaysInTheCorner()
    {
        var harness = new ScreenHarness(strings: Strings, baseWidth: 400);
        var state = harness.Push(context => NextTurn(context, new BattleTurnNotice(2, BattleFaction.Player, [], false)));
        Assert.Equal((0, 0, 400, 40, 140), (state.Background.X, state.Background.Y, state.Background.Width, state.Window.X, state.BriefingButton.X));
        int dx = 20, dy = 10;
        state.Resize(ref dx, ref dy);
        Assert.Equal((0, 0, 50), (state.Background.X, state.Background.Y, state.Window.X));
    }

    [Theory]
    [InlineData("Briefing")]
    [InlineData("NextTurn")]
    public void EachScreenDrawsItsBigAlignedHighContrastText(string name)
    {
        // The fonts, alignments, word wrap and high contrast the dump does not show.
        var harness = Harness();
        var notice = new BattleTurnNotice(8, BattleFaction.Hostile,
            [new BattleEnvironmentLine(BattleFaction.Hostile, "STR_HOT", 40), new BattleEnvironmentLine(BattleFaction.Neutral, "STR_COLD", 41)],
            Reinforcements: true, ReinforcementBriefing: ScreenHarness.WaveBriefing);
        harness.Push<ScreenState>(name == "Briefing"
            ? static context => new BriefingState(context, Briefing(HarnessBriefing.Value with { Description = "STR_LONG" }))
            : context => NextTurn(context, notice, turnLimit: 10));
        harness.MatchSnapshot(TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", $"{name}State.png"));
    }

    [Fact]
    public void TurnZeroShowsTurnOneAndAFarLimitKeepsTheTurnsColour()
    {
        var harness = Harness();
        var state = harness.Push(context => NextTurn(context, new BattleTurnNotice(0, BattleFaction.Player, [], false), turnLimit: 5));
        Assert.Equal(("TURN 1/5", "SIDE XCOM", (byte)13, ""), (state.Turn.Content, state.Side.Content, state.Turn.Color, state.Reinforcements.Content));
        Assert.False(state.BriefingButton.Visible);
        var near = harness.Push(context => NextTurn(context, new BattleTurnNotice(2, BattleFaction.Player, [], false), turnLimit: 5));
        // The base fixture leaves the inventory's weight color2 unset: Element's INT_MAX as a byte.
        Assert.Equal((byte)255, near.Turn.Color);
        var none = harness.Push(context => NextTurn(context, new BattleTurnNotice(3, BattleFaction.Player, [], false)));
        Assert.Equal(("TURN 3", (byte)13), (none.Turn.Content, none.Turn.Color));

        var restyled = new ScreenHarness(ScreenHarness.RestyledContent, strings: Strings);
        var warned = restyled.Push(context => NextTurn(context, new BattleTurnNotice(2, BattleFaction.Hostile, [], true), turnLimit: 5));
        Assert.Equal(((byte)27, (byte)27), (warned.Turn.Color, warned.Reinforcements.Color));
    }

    [Fact]
    public void AKeyOrAPressClosesTheScreenButAPressOnTheBriefingButtonShowsTheWavesBriefing()
    {
        var harness = Harness();
        var closed = 0;
        var briefings = 0;
        var notice = new BattleTurnNotice(3, BattleFaction.Hostile, [], true, ReinforcementBriefing: ScreenHarness.WaveBriefing);
        var state = harness.Push(context => NextTurn(context, notice, () => closed++, showBriefing: () => briefings++));
        harness.Click(state.BriefingButton);
        Assert.Equal((0, 1), (closed, briefings));
        Assert.Same(state, harness.Top);

        harness.Press(5, 5);
        Assert.Equal(1, closed);
        Assert.Empty(harness.Compositor.States);

        harness.Push(context => NextTurn(context, notice, () => closed++));
        harness.KeyCode('x');
        Assert.Equal(2, closed);
        Assert.Empty(harness.Compositor.States);

        // A hidden button is no exception to the press.
        harness.Push(context => NextTurn(context, notice with { ReinforcementBriefing = null }, () => closed++));
        harness.Press(state.BriefingButton.X + 1, state.BriefingButton.Y + 1);
        Assert.Equal(3, closed);
    }

    [Fact]
    public void SkippingTheScreenClosesItAfterItsDelayUnlessThereIsSomethingToRead()
    {
        var harness = Harness();
        var closed = 0;
        harness.Push(context => NextTurn(context, new BattleTurnNotice(2, BattleFaction.Player, [], false), () => closed++, skipScreen: true));
        harness.Advance(NextTurnState.Delay - 1);
        Assert.Equal(0, closed);
        harness.Advance(1);
        Assert.Equal(1, closed);
        Assert.Empty(harness.Compositor.States);

        var alert = harness.Push(context => NextTurn(context, new BattleTurnNotice(2, BattleFaction.Hostile, [], true), () => closed++, skipScreen: true));
        var hot = harness.Push(context => NextTurn(context,
            new BattleTurnNotice(2, BattleFaction.Player, [new BattleEnvironmentLine(BattleFaction.Player, "STR_HOT", 40)], false), () => closed++, skipScreen: true));
        harness.Advance(NextTurnState.Delay * 4);
        Assert.Equal(1, closed);
        Assert.Same(hot, harness.Top);

        harness.Push(context => NextTurn(context, new BattleTurnNotice(2, BattleFaction.Player, [], false), () => closed++));
        harness.Advance(NextTurnState.Delay * 4);
        Assert.Equal(1, closed);
        Assert.NotNull(alert);

        // The others' turn: the reference appends their texts to the turn line's stream, so any of their lines, even an
        // empty one, keeps the screen; the player's empty line does not.
        var fresh = new ScreenHarness(strings: Strings);
        var silentHostile = fresh.Push(context => NextTurn(context,
            new BattleTurnNotice(2, BattleFaction.Hostile, [new BattleEnvironmentLine(BattleFaction.Neutral, "STR_SILENT", 40)], false), () => closed++, skipScreen: true));
        fresh.Advance(NextTurnState.Delay * 4);
        Assert.Same(silentHostile, fresh.Top);
        fresh.Push(context => NextTurn(context,
            new BattleTurnNotice(2, BattleFaction.Player, [new BattleEnvironmentLine(BattleFaction.Player, "STR_SILENT", 40)], false), () => closed++, skipScreen: true));
        fresh.Advance(NextTurnState.Delay);
        Assert.Equal(2, closed);
        Assert.Same(silentHostile, fresh.Top);
    }
}
