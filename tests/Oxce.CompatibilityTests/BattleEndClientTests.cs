using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleClientMovementTests;
using static Oxce.CompatibilityTests.BattleOutcomeTestSupport;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S9: the battlescape client's end (<c>btnAbortClick</c>, <c>AbortMissionState</c>, <c>AliensCrashState</c>, <c>DebriefingState</c>): the abort window confirmed and cancelled, a won battle
/// ending in the debriefing and then the geoscape, the aliens' crash window, the debriefing's pages and buttons, a finish the rules refuse, and the next stage's briefing.
/// </summary>
public sealed class BattleEndClientTests
{
    private static readonly Dictionary<string, string> Language = new()
    {
        ["STR_UNITS_IN_CRAFT_one"] = "{N} unit in the craft",
        ["STR_UNITS_IN_CRAFT_other"] = "{N} units in the craft",
        ["STR_UNITS_IN_ENTRANCE_one"] = "{N} unit in the entrance",
        ["STR_UNITS_IN_ENTRANCE_other"] = "{N} units in the entrance",
        ["STR_UNITS_IN_EXIT_one"] = "{N} unit in the exit",
        ["STR_UNITS_IN_EXIT_other"] = "{N} units in the exit",
        ["STR_UNITS_OUTSIDE_one"] = "{N} unit outside",
        ["STR_UNITS_OUTSIDE_other"] = "{N} units outside",
    };

    private static string Localize(string id) => Language.GetValueOrDefault(id, id);

    /// <summary>A command target that answers some commands itself (a refusal the rules would not give, an answer with no event) and passes the rest on.</summary>
    private sealed class Intercepting(ICampaignCommandTarget inner, Func<ICampaignCommand, CampaignCommandResult?> answer) : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) => answer(command) ?? inner.Execute(command);
    }

    private static (SessionHandle Handle, BattleUiContext Context) Attach(CampaignState campaign, string target = "", string craft = "",
        Func<ICampaignCommand, CampaignCommandResult?>? answer = null, Func<string, string>? localize = null, ScreenContext? layer = null)
    {
        var session = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        session.UseCampaign(campaign);
        var handle = session.Attach(PlayerId.Local);
        var feed = new BattleSessionFeed(handle);
        var ui = CampaignUiSession.ForCampaign(handle, handle, handle);
        ICampaignCommandTarget commands = answer is null ? ui.Commands : new Intercepting(ui.Commands, answer);
        var context = new BattleUiContext(commands, ui.Battle!, layer ?? ScreenHarness.BattleLayer(Language), localize: localize ?? Localize) { Feed = feed };
        Assert.True(context.Open(target, craft));
        return (handle, context);
    }

    private static (SessionHandle Handle, BattleUiContext Context, BattlescapeClient Screen) Playing(Arena arena)
    {
        var (handle, context) = Attach(arena.Campaign);
        var screen = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        Assert.True(screen.Model.Select(arena.Soldier.Id));
        return (handle, context, screen);
    }

    private static GameInputEvent Click(int x, int y) => GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x, y, 1, 1);

    /// <summary>The last alien dies and X-COM ends its turn: the end check records the win, and the client plays the turn out.</summary>
    private static void WinByEndingTheTurn(Arena arena, BattleUiContext context)
    {
        KillByXcom(arena.Alien);
        context.Screens.HandleInput(Key('e'));
        for (var guard = 0; guard < 20 && context.Screens.Top is not BattleDebriefingScreen; guard++)
        {
            if (ScreenHarness.IsLayerTop<NextTurnState>(context.Screens)) context.Screens.HandleInput(Key(' '));
            else context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        }
    }

    // ---- the abort window ----

    [Fact]
    public void TheAbortKeyOpensTheWindowWithTheRulesCountsAndOkFinishesTheBattleIntoTheDebriefing()
    {
        var arena = Areas();
        Xcom(arena, 50, 12, 12);
        Xcom(arena, 51, 20, 20);
        var (handle, context, screen) = Playing(arena);
        using var _ = handle;
        context.Screens.HandleInput(Key(BattlescapeClient.AbortKey));
        var window = ScreenHarness.LayerTop<AbortMissionState>(context.Screens);
        // The plain deployment has no exit but a unit stands in it, so the exit line shows: the entrance (labelled for the craft), the exit and outside lines.
        Assert.Equal(["1 unit in the craft", "1 unit in the exit", "1 unit outside"], ScreenHarness.AbortLines(window));
        Assert.Null(arena.Battle.PendingOutcome);
        context.Screens.HandleInput(Key(13));
        // The abort recorded the outcome and the window closed: the battle is finished and the debriefing takes the battlescape's place.
        var debriefing = Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
        Assert.Equal(1, context.Screens.Count);
        Assert.True(debriefing.Report.Aborted);
        Assert.Null(arena.Campaign.Capture().Battle);
        Assert.Null(context.Queries.QueryBattle());
        Assert.NotNull(screen.Outcome);
        // OK closes the debriefing: nothing is left on the stack but the geoscape's root.
        context.Screens.HandleInput(Key(13));
        Assert.Equal(0, context.Screens.Count);
    }

    [Fact]
    public void TheAbortButtonOpensTheWindowAndItsCancelButtonAndKeysCloseItWithTheBattleUntouched()
    {
        var arena = Areas();
        var (handle, context, screen) = Playing(arena);
        using var _ = handle;
        var revision = arena.Battle.Revision;
        // The button sits right of the zero time units button on the turn buttons' line.
        context.Screens.HandleInput(Click(BattlescapeClient.MapWidth + 8 + 60 + 4 + 72 + 4 + 5, 258));
        var window = ScreenHarness.LayerTop<AbortMissionState>(context.Screens);
        // Without an exit the entrance and outside lines show.
        Assert.Equal(["1 unit in the craft", "0 units outside"], ScreenHarness.AbortLines(window));
        context.Screens.HandleInput(Key(27));
        Assert.Same(screen, context.Screens.Top);
        // The abort key toggles the window.
        context.Screens.HandleInput(Key(BattlescapeClient.AbortKey));
        ScreenHarness.LayerTop<AbortMissionState>(context.Screens);
        context.Screens.HandleInput(Key(BattlescapeClient.AbortKey));
        Assert.Same(screen, context.Screens.Top);
        // The window's Cancel button, at the reference's (184, 110), clicked in the 640x400 frame.
        context.Screens.HandleInput(Key(BattlescapeClient.AbortKey));
        var cancel = ScreenHarness.LayerTop<AbortMissionState>(context.Screens).Cancel;
        Assert.Equal((184, 110), (cancel.X, cancel.Y));
        ScreenHarness.LayerClick(context.Screens, cancel.X + 10, cancel.Y + 4);
        Assert.Same(screen, context.Screens.Top);
        Assert.Equal((null, revision), (arena.Battle.PendingOutcome, arena.Battle.Revision));
        Assert.Null(screen.Outcome);
    }

    [Fact]
    public void TheAbortWindowsOkButtonAbortsAndABaseDefenseShowsNoLines()
    {
        var arena = Areas();
        var (handle, context, _) = Playing(arena);
        using var _ = handle;
        context.Screens.HandleInput(Key(BattlescapeClient.AbortKey));
        var ok = ScreenHarness.LayerTop<AbortMissionState>(context.Screens).Ok;
        ScreenHarness.LayerClick(context.Screens, ok.X + 10, ok.Y + 4);
        Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);

        var defense = Areas("STR_BASE_DEFENSE");
        var (otherHandle, other, _) = Playing(defense);
        using var __ = otherHandle;
        other.Screens.HandleInput(Key(BattlescapeClient.AbortKey));
        Assert.Empty(ScreenHarness.AbortLines(ScreenHarness.LayerTop<AbortMissionState>(other.Screens)));
    }

    [Fact]
    public void TheAbortButtonIsRefusedByNameWhenTheRulesGiveNoWindowAndRulesRefusalsStayOnTheWindow()
    {
        var arena = Areas();
        var (handle, context, screen) = Playing(arena);
        using var _ = handle;
        // Not X-COM's turn: no window is opened.
        arena.Battle.Side = BattleFaction.Hostile;
        context.Screens.HandleInput(Key(BattlescapeClient.AbortKey));
        Assert.Equal(BattlescapeClient.AbortUnavailableCode, screen.Message);
        Assert.Same(screen, context.Screens.Top);
        Assert.DoesNotContain(BattlescapeClient.LaterButtons, static later => later.Key == BattlescapeClient.AbortKey);
    }

    [Fact]
    public void ARefusalOfTheRulesStaysOnTheAbortWindowAsItsCodeAndOkTriesAgain()
    {
        var arena = Areas();
        var (handle, context, screen) = Playing(arena);
        using var _ = handle;
        context.Screens.HandleInput(Key(BattlescapeClient.AbortKey));
        var window = ScreenHarness.LayerTop<AbortMissionState>(context.Screens);
        var layer = context.Screens.Top;
        // The turn passed to the aliens under the open window: the rules refuse the abort and the window stays; the battlescape below shows the code as its message.
        arena.Battle.Side = BattleFaction.Hostile;
        context.Screens.HandleInput(Key(13));
        Assert.Same(layer, context.Screens.Top);
        Assert.Same(window, ScreenHarness.LayerTop<AbortMissionState>(context.Screens));
        Assert.Equal("battle.selection-unavailable", window.Refusal);
        Assert.Equal("battle.selection-unavailable", screen.Message);
        Assert.Null(arena.Battle.PendingOutcome);
        arena.Battle.Side = BattleFaction.Player;
        context.Screens.HandleInput(Key(13));
        Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
        Assert.NotNull(screen.Outcome);
    }

    [Fact]
    public void TheAbortWindowOpensWithNoSelectedUnitWhenEveryUnitIsDoneAndForAMindControlledAlien()
    {
        var arena = Areas();
        var (handle, context, screen) = Playing(arena);
        using var _ = handle;
        // Every X-COM unit marked done: nothing is selectable or selected, and the reference's button needs no unit.
        context.Screens.HandleInput(Key(BattlescapeClient.DeselectKey));
        Assert.Null(screen.Model.SelectedUnitId);
        Assert.Empty(screen.Model.Selection!.SelectableUnitIds);
        context.Screens.HandleInput(Key(BattlescapeClient.AbortKey));
        ScreenHarness.LayerTop<AbortMissionState>(context.Screens);
        context.Screens.HandleInput(Key(13));
        Assert.NotNull(arena.Battle.PendingOutcome);

        // A mind-controlled alien (it fights for X-COM but is not X-COM's unit) sends the abort as well.
        var other = Areas();
        var (otherHandle, otherContext, otherScreen) = Playing(other);
        using var __ = otherHandle;
        (other.Alien.Faction, other.Alien.Controller) = (BattleFaction.Player, other.Soldier.Controller);
        Assert.True(otherScreen.Model.Select(other.Alien.Id));
        otherContext.Screens.HandleInput(Key(BattlescapeClient.AbortKey));
        ScreenHarness.LayerTop<AbortMissionState>(otherContext.Screens);
        otherContext.Screens.HandleInput(Key(13));
        Assert.NotNull(other.Battle.PendingOutcome);
    }

    // ---- the end of a battle ----

    [Fact]
    public void AWonBattleEndsInTheDebriefingScreenThenTheGeoscapeWithItsPagesAndPhase8Buttons()
    {
        var arena = Areas();
        var (handle, context, screen) = Playing(arena);
        using var _ = handle;
        WinByEndingTheTurn(arena, context);
        var debriefing = Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
        Assert.Equal(1, context.Screens.Count);
        Assert.False(debriefing.Report.Aborted);
        Assert.Contains(debriefing.Report.Rows, static row => row.Item == "STR_ALIENS_KILLED");
        Assert.Null(arena.Campaign.Capture().Battle);
        // The three pages in turn, the stats button's label naming the page it turns to.
        Assert.Equal((0, "STR_STATS"), (debriefing.Page, debriefing.StatsLabel));
        context.Screens.HandleInput(Key(BattleDebriefingScreen.StatsKey));
        Assert.Equal((1, "STR_LOOT"), (debriefing.Page, debriefing.StatsLabel));
        context.Screens.HandleInput(Key(BattleDebriefingScreen.SellKey));
        Assert.Equal("", debriefing.Message);
        context.Screens.HandleInput(Key(BattleDebriefingScreen.StatsKey));
        Assert.Equal((2, "STR_SCORE"), (debriefing.Page, debriefing.StatsLabel));
        // The sell and transfer buttons of the loot page are Phase 8's.
        context.Screens.HandleInput(Key(BattleDebriefingScreen.SellKey));
        Assert.Equal(BattleDebriefingScreen.SellCode, debriefing.Message);
        context.Screens.HandleInput(Key(BattleDebriefingScreen.TransferKey));
        Assert.Equal(BattleDebriefingScreen.TransferCode, debriefing.Message);
        context.Screens.HandleInput(Click(160 + 250, 100 + 184));
        Assert.Equal((0, ""), (debriefing.Page, debriefing.Message));
        Assert.NotNull(screen.Outcome);
        context.Screens.HandleInput(Key(27));
        Assert.Equal(0, context.Screens.Count);
    }

    [Fact]
    public void ADebriefingTheRulesRefuseStaysOnTheBattlescapeWithTheCodeAndEveryInputTriesAgain()
    {
        // A mission event that cannot run refuses the debriefing.
        var arena = BattleFinishTests.RefusedByAnEvent();
        var (handle, context, screen) = Playing(arena);
        using var _ = handle;
        KillByXcom(arena.Alien);
        context.Screens.HandleInput(Key('e'));
        for (var guard = 0; guard < 10 && ScreenHarness.IsLayerTop<NextTurnState>(context.Screens); guard++) context.Screens.HandleInput(Key(' '));
        Tick(screen);
        Assert.NotNull(screen.Outcome);
        Assert.Same(screen, context.Screens.Top);
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, screen.Message);
        // Another input tries again, and the refusal is the same; the battle is still there with its outcome.
        screen.Model.Refresh();
        context.Screens.HandleInput(Key('x'));
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, screen.Message);
        Assert.Same(screen, context.Screens.Top);
        Assert.NotNull(arena.Battle.PendingOutcome);
    }

    // ---- the soldier page ----

    /// <summary>The abort window confirmed: the debriefing screen of the aborted battle, over a context to lay other reports out on.</summary>
    private static (SessionHandle Handle, BattleUiContext Context, BattleDebriefingScreen Screen) Debriefed(Arena arena)
    {
        var (handle, context, _) = Playing(arena);
        context.Screens.HandleInput(Key(BattlescapeClient.AbortKey));
        context.Screens.HandleInput(Key(13));
        return (handle, context, Assert.IsType<BattleDebriefingScreen>(context.Screens.Top));
    }

    [Fact]
    public void TheSoldierPageShowsAPlusSignedGrowthOrNothingAndTheColumnTheModsManaOptionPicks()
    {
        var plain = new ReportSoldierGrowth("A", new Dictionary<string, int> { ["tu"] = 2, ["health"] = 0, ["melee"] = 1, ["psiStrength"] = 3, ["mana"] = 0 });
        Assert.Equal(["A", "+2", "", "", "", "", "", "", "+1", "", "+3", ""], BattleDebriefingScreen.SoldierRow(plain, mana: false));
        // With the mana feature the column is the mana's, so a psionic strength growth shows nothing.
        Assert.Equal(["A", "+2", "", "", "", "", "", "", "+1", "", "", ""], BattleDebriefingScreen.SoldierRow(plain, mana: true));
        var grown = new ReportSoldierGrowth("B", new Dictionary<string, int> { ["psiStrength"] = 3, ["mana"] = 4, ["psiSkill"] = 5 });
        Assert.Equal(["B", "", "", "", "", "", "", "", "", "", "+4", "+5"], BattleDebriefingScreen.SoldierRow(grown, mana: true));
        // Without it a mana growth (the mana training) shows nothing and the psionic strength shows.
        Assert.Equal(["B", "", "", "", "", "", "", "", "", "", "+3", "+5"], BattleDebriefingScreen.SoldierRow(grown, mana: false));
        Assert.Equal(11, BattleDebriefingScreen.SoldierColumns.Count);

        var (handle, context, screen) = Debriefed(Areas());
        using var _ = handle;
        Assert.Equal("STR_PSIONIC_STRENGTH_ABBREVIATION", screen.ColumnHeading(9));
        Assert.Equal("STR_MANA_ABBREVIATION", new BattleDebriefingScreen(context, screen.Report with { ManaEnabled = true }).ColumnHeading(9));
        Assert.Equal("STR_TIME_UNITS_ABBREVIATION", new BattleDebriefingScreen(context, screen.Report with { ManaEnabled = true }).ColumnHeading(0));
    }

    [Fact]
    public void TheScorePageSplitsTheRecoveryRowsUnderTheirHeadingOrTheBountyAndTheLootPageFollowsTheReportsSellButtons()
    {
        var (handle, context, shown) = Debriefed(Areas());
        using var _ = handle;
        var rows = new[] { new ReportRow("STR_A", 1, 2, false), new ReportRow("STR_B", 3, 4, true) };
        Assert.Equal("STR_BOUNTY", new BattleDebriefingScreen(context, shown.Report with { Rows = rows, RecoveryHeading = "" }).RecoveryHeading);
        Assert.Equal("STR_RECOVERY", new BattleDebriefingScreen(context, shown.Report with { Rows = rows, RecoveryHeading = "STR_RECOVERY" }).RecoveryHeading);
        Assert.Equal("", new BattleDebriefingScreen(context, shown.Report with { Rows = [rows[0]], RecoveryHeading = "STR_RECOVERY" }).RecoveryHeading);

        // The buttons come with the loot page only, and only as the report says (a lost craft or a destroyed base hides them).
        var page = new BattleDebriefingScreen(context, shown.Report with { SellShown = false });
        Assert.False(page.SellShown);
        page.HandleInput(Key(BattleDebriefingScreen.StatsKey));
        page.HandleInput(Key(BattleDebriefingScreen.StatsKey));
        Assert.Equal(2, page.Page);
        Assert.False(page.SellShown);
        page.HandleInput(Key(BattleDebriefingScreen.SellKey));
        Assert.Equal("", page.Message);
        var home = new BattleDebriefingScreen(context, shown.Report with { SellShown = true });
        home.HandleInput(Key(BattleDebriefingScreen.StatsKey));
        home.HandleInput(Key(BattleDebriefingScreen.StatsKey));
        Assert.True(home.SellShown);

        // The loot page lists what the stores gained, with the quantity: its frame differs from the empty page's and by the quantity.
        IReadOnlyList<ReportRecoveredItem>[] lists = [[], [new ReportRecoveredItem("STR_LOOT_ITEM", 7)], [new ReportRecoveredItem("STR_LOOT_ITEM", 8)]];
        var lootPages = lists
            .Select(items =>
            {
                var page = new BattleDebriefingScreen(context, shown.Report with { RecoveredItems = items });
                page.HandleInput(Key(BattleDebriefingScreen.StatsKey));
                page.HandleInput(Key(BattleDebriefingScreen.StatsKey));
                return page.Frame.Pixels.ToArray();
            }).ToArray();
        Assert.NotEqual(lootPages[0], lootPages[1]);
        Assert.NotEqual(lootPages[1], lootPages[2]);
        // A cutscene the deployment names shows on the score page.
        var plain = new BattleDebriefingScreen(context, shown.Report with { Cutscene = "" });
        var video = new BattleDebriefingScreen(context, shown.Report with { Cutscene = "plainVideo" });
        plain.Tick(TimeSpan.FromMilliseconds(16));
        video.Tick(TimeSpan.FromMilliseconds(16));
        Assert.NotEqual(plain.Frame.Pixels.ToArray(), video.Frame.Pixels.ToArray());
    }

    // ---- the aliens' crash ----

    [Fact]
    public void TheBriefingWhoseAliensAllDiedShowsTheCrashWindowAndItsOkRunsTheDebriefing()
    {
        var (campaign, _) = Requested(Rules, "UFO_SUITED");
        Started(campaign);
        var (handle, context) = Attach(campaign, "T", "C", layer: ScreenHarness.BattleLayer(Language, options: UserOptions.Defaults.With("battlescapeScale", "2")));
        using var _ = handle;
        ScreenHarness.LayerTop<BriefingState>(context.Screens);
        foreach (var unit in Battle(campaign).Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) unit.Status = BattleUnitStatus.Dead;
        context.Screens.HandleInput(Key(13));
        Assert.IsType<BattleCrashScreen>(context.Screens.Top);
        Assert.Equal(1, context.Screens.Count);
        // BriefingState::btnOkClick: the battlescape's base resolution (640x400), then the geoscape's again for AliensCrashState.
        Assert.Equal((320, 200), (context.Layer.BaseWidth, context.Layer.BaseHeight));
        Assert.NotNull(Battle(campaign).PendingOutcome);
        context.Screens.HandleInput(Key(13));
        var debriefing = Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
        Assert.False(debriefing.Report.Aborted);
        Assert.Null(campaign.Capture().Battle);
    }

    // ---- the next stage ----

    [Fact]
    public void AWonStageEndsInTheNextStagesBriefingWhichLeadsOnIntoItsBattlescape()
    {
        var arena = Areas("ABORT_STAGE");
        var (handle, context, screen) = Playing(arena);
        using var _ = handle;
        KillByXcom(arena.Alien);
        context.Screens.HandleInput(Key('e'));
        for (var guard = 0; guard < 20 && !ScreenHarness.IsLayerTop<BriefingState>(context.Screens); guard++)
        {
            if (ScreenHarness.IsLayerTop<NextTurnState>(context.Screens)) context.Screens.HandleInput(Key(' '));
            else context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        }
        var briefing = ScreenHarness.LayerTop<BriefingState>(context.Screens);
        Assert.Equal(1, context.Screens.Count);
        Assert.Equal("UFO_ALIENS", Assert.IsType<CampaignBattles>(arena.Campaign.GetQuery<IBattleQuery>()).Battle!.MissionType);
        Assert.NotNull(briefing.Briefing);
        // What the client held of the finished battle is gone: the model reads the stage and selects nothing.
        context.Model.Refresh();
        Assert.Equal("UFO_ALIENS", context.Model.Overview!.MissionType);
        Assert.Null(context.Model.SelectedUnitId);
        Assert.NotSame(arena.Battle, ((CampaignBattles)arena.Campaign.GetQuery<IBattleQuery>()!).Battle);
        // The stage plays on from its briefing as any battle does: the briefing, the inventory, the first turn.
        context.Screens.HandleInput(Key(13));
        Assert.IsType<BattleInventoryScreen>(context.Screens.Top);
        context.Screens.HandleInput(Key(27));
        // The first turn's screen, which the briefing left under the inventory, shows over the new battlescape.
        ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        var next = Assert.IsType<BattlescapeClient>(Assert.IsType<LegacyLoopState>(context.Layer.Screens!.States[0]).Client);
        context.Screens.HandleInput(Key(' '));
        Assert.Same(next, context.Screens.Top);
        Assert.NotSame(screen, next);
        Assert.Null(next.Outcome);
    }

    [Fact]
    public void ANextStageAnotherPlayerAlreadyConfirmedOpensInItsCurrentPhaseInsteadOfTheBriefing()
    {
        var arena = Areas("ABORT_STAGE");
        var (handle, context, screen) = Playing(arena);
        using var _ = handle;
        // Another player wins the stage, finishes it and confirms the next stage's briefing and starts its first turn before this client drains the feed.
        KillByXcom(arena.Alien);
        var heard = arena.Campaign.Execute(new EndTurn(arena.Soldier.Id)).Events.Concat(arena.Campaign.Execute(new FinishBattle()).Events).ToArray();
        Assert.Contains(heard, static raised => raised is BattleStarted);
        arena.Campaign.Execute(new BeginBriefing("", ""));
        Assert.Empty(arena.Campaign.Execute(new ConfirmBriefing()).Events.OfType<CampaignActionBlocked>());
        Assert.Empty(arena.Campaign.Execute(new StartFirstTurn()).Events.OfType<CampaignActionBlocked>());
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, heard));
        screen.Tick(TimeSpan.FromMilliseconds(16));
        // No briefing is left once the stage's first turn began: the stage opens in its phase, the battlescape, as a loaded battle does.
        Assert.IsType<BattlescapeClient>(context.Screens.Top);
        Assert.NotSame(screen, context.Screens.Top);
    }

    // ---- the other ends ----

    [Fact]
    public void ABattleThatEndsTheCampaignShowsTheEndingAndAsksTheHostForTheIronmanSaveOnlyInAnIronmanGame()
    {
        foreach (var ironman in new[] { true, false })
        {
            var arena = BattleFinishTests.Open(BattleFinishTests.Deployment("ABORT_END", "    abortCutscene: loseVideo\n    winCutscene: plainVideo\n"), "ABORT_END", BattleFinishTests.Videos,
                snapshot => snapshot with { Identity = snapshot.Identity with { Ironman = ironman } });
            var (handle, context, _) = Playing(arena);
            using var _ = handle;
            List<CampaignSaveKind> saves = [];
            var ended = 0;
            context.Ended = () => ended++;
            context.SaveRequested = (kind, inBattle) =>
            {
                Assert.True(inBattle);
                // SaveGameState goes on top of the ending, which stays below it.
                Assert.IsType<BattleEndingScreen>(context.Screens.Top);
                saves.Add(kind);
            };
            context.Screens.HandleInput(Key(BattlescapeClient.AbortKey));
            context.Screens.HandleInput(Key(13));
            var ending = Assert.IsType<BattleEndingScreen>(context.Screens.Top);
            Assert.Equal(1, context.Screens.Count);
            Assert.Equal((2, "loseVideo"), (ending.Ended.Ending, ending.Ended.Cutscene));
            Assert.Equal(2, arena.Campaign.Ending);
            Assert.Equal(ironman ? [CampaignSaveKind.Ironman] : [], saves);
            Assert.Equal(1, ended);
            context.Screens.HandleInput(Key(' '));
            Assert.Equal(0, context.Screens.Count);
        }
    }

    [Fact]
    public void TheCrashWindowShowsAFinishTheRulesRefuseAndOneWithNoEventsAsUnexpectedThenTriesAgain()
    {
        var (campaign, _) = Requested(Rules, "UFO_SUITED");
        Started(campaign);
        var mode = 0;
        var (handle, context) = Attach(campaign, "T", "C", command => command is not FinishBattle ? null : mode switch
        {
            0 => new CampaignCommandResult([CampaignActionBlocked.From(BattleFlowReasons.OutcomePending)]),
            1 => new CampaignCommandResult([]),
            _ => null,
        });
        using var _ = handle;
        foreach (var unit in Battle(campaign).Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) unit.Status = BattleUnitStatus.Dead;
        context.Screens.HandleInput(Key(13));
        var crash = Assert.IsType<BattleCrashScreen>(context.Screens.Top);
        context.Screens.HandleInput(Key(13));
        Assert.Same(crash, context.Screens.Top);
        Assert.Equal(BattleFlowReasons.OutcomePending.Code, crash.Message);
        mode = 1;
        context.Screens.HandleInput(Key(13));
        Assert.Same(crash, context.Screens.Top);
        Assert.Equal("battle.finish-unexpected", crash.Message);
        mode = 2;
        context.Screens.HandleInput(Key(13));
        Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
    }

    [Fact]
    public void AClientThatLostTheRaceToFinishTheBattleShowsWhatTheOtherPlayersFinishLedTo()
    {
        var arena = Areas();
        var (handle, context, screen) = Playing(arena);
        using var _ = handle;
        // Another player aborts and finishes the battle; this client hears the outcome, then its own finish is refused (the battle is gone), then the report.
        var outcome = arena.Campaign.Execute(new AbortMission(arena.Soldier.Id)).Events;
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, outcome));
        var finished = arena.Campaign.Execute(new FinishBattle()).Events;
        for (var guard = 0; guard < 10 && screen.Outcome is null; guard++) screen.Tick(TimeSpan.FromMilliseconds(16));
        Assert.NotNull(screen.Outcome);
        Assert.Same(screen, context.Screens.Top);
        Assert.NotEqual("", screen.Message);
        context.Feed.OnEvents(new SessionEvents(new PlayerId(1), null, finished));
        screen.Tick(TimeSpan.FromMilliseconds(16));
        var debriefing = Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
        Assert.True(debriefing.Report.Aborted);
        Assert.Equal(1, context.Screens.Count);

        // Hearing the outcome and the report together shows the report at once, with no finish sent.
        var other = Areas();
        var (otherHandle, otherContext, otherScreen) = Playing(other);
        using var __ = otherHandle;
        var both = other.Campaign.Execute(new AbortMission(other.Soldier.Id)).Events.Concat(other.Campaign.Execute(new FinishBattle()).Events).ToArray();
        otherContext.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, both));
        otherScreen.Tick(TimeSpan.FromMilliseconds(16));
        Assert.IsType<BattleDebriefingScreen>(otherContext.Screens.Top);
    }

    [Fact]
    public void TheViewModelForgetsItsSelectionAndReadsTheSameRevisionAgain()
    {
        var arena = Areas();
        var (handle, _, screen) = Playing(arena);
        using var _ = handle;
        var model = screen.Model;
        var read = model.Overview;
        Assert.Equal(arena.Soldier.Id, model.SelectedUnitId);
        // Another battle may have the revision of the one forgotten: the gate must not take it for what was read.
        Assert.False(model.Refresh());
        Assert.Same(read, model.Overview);
        model.Forget();
        Assert.Null(model.SelectedUnitId);
        Assert.True(model.Refresh());
        Assert.NotSame(read, model.Overview);
    }

    // ---- the counts of the abort window ----

    private static IEnumerable<string> Forms(BattleUiContext context, string id, params int[] counts) => counts.Select(count => context.Count(id, count));

    [Fact]
    public void ACountedStringTakesTheZeroFormThenTheLanguagesFormThenTheOtherFormThenItsId()
    {
        var strings = new Dictionary<string, string>
        {
            ["STR_N_zero"] = "none",
            ["STR_N_one"] = "{N} one",
            ["STR_N_few"] = "{N} few",
            ["STR_N_other"] = "{N} many",
            ["STR_ONLY_other"] = "{0} only",
        };
        var (handle, context) = Attach(Areas().Campaign, localize: id => strings.GetValueOrDefault(id, id));
        using var _ = handle;
        Assert.Equal(["none", "1 one", "2 many", "3 many"], Forms(context, "STR_N", 0, 1, 2, 3));
        // The layer's language gives the rules (LanguagePlurality): Czech has a few form; the string without a form for it falls to the other form.
        var (other, czech) = Attach(Areas().Campaign, localize: id => strings.GetValueOrDefault(id, id), layer: ScreenHarness.BattleLayer(language: "cs"));
        using var second = other;
        Assert.Equal(["none", "1 one", "2 few", "4 few", "5 many"], Forms(czech, "STR_N", 0, 1, 2, 4, 5));
        Assert.Equal(["1 only", "0 only"], Forms(czech, "STR_ONLY", 1, 0));
        Assert.Equal("STR_MISSING", czech.Count("STR_MISSING", 2));
    }
}
