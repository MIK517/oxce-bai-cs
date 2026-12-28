using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleContainmentTests;
using static Oxce.CompatibilityTests.BattleDebriefingTests;
using static Oxce.CompatibilityTests.BattleOutcomeTestSupport;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S10b: the windows after the debriefing (<c>DebriefingState::btnOkClick</c>'s pushes, <c>ManageAlienContainmentState</c>): their order, and as
/// <see cref="BattleAfterScreen"/> shows them the containment window's buttons and answers, the save held until the last window closes, the report's promotions and the event gate.
/// </summary>
public sealed class BattleAfterScreenTests
{
    private const uint Right = 0x4000004f;

    private sealed record Rig(Arena Arena, CampaignState.BaseState Owner, BattleUiContext Context, SessionHandle Handle, CampaignUiSession Ui, MissionDebriefReport Report,
        List<CampaignSaveKind> Saves, List<string?> SaveRefusals, List<int> Opened, CampaignSession Session) : IDisposable
    {
        public BattleAfterScreen After => Assert.IsType<BattleAfterScreen>(Context.Screens.Top);

        public T Top<T>()
            where T : Oxce.Engine.Widgets.ScreenState => ScreenHarness.LayerTop<T>(Context.Screens);

        public void Dispose() => Handle.Dispose();

        public void Ok() => Context.Screens.HandleInput(Key(13));
    }

    /// <summary>A debriefed campaign (a won battle, the stores and prisons of the containment tests) with the debriefing screen on the stack for <paramref name="change"/>'s version of its report.</summary>
    private static Rig Open(Func<MissionDebriefReport, MissionDebriefReport>? change = null, bool enforced = true, bool canSell = false, bool retain = false, int alien = 3, int other = 2,
        bool prison = true, bool hooks = true, string items = Items, Func<string, string>? localize = null)
    {
        var arena = Landed(rules: rules => Replaced(rules + Prison + Held + "  - name: RES_ART\n    cost: 1\n" + BattleContainmentTests.Events + "  - {name: E_END, timer: 60, funds: 0, cutscene: winVideo}\n  - {name: E_PLAIN, timer: 60, funds: 0, cutscene: plainVideo}\n  - {name: E_ARTICLE, timer: 60, funds: 0, cutscene: plainVideo, researchList: [RES_ART]}\n" + BattleFinishTests.Videos, Amp, Amp + items), adjust: Options(enforced, canSell, retain));
        Win(arena);
        var report = arena.Campaign.Execute(new FinishBattle()).Events.OfType<MissionDebriefed>().Single().Report;
        var owner = BattleContainmentTests.Stock(arena, prison, alien, other);
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero);
        session.UseCampaign(arena.Campaign);
        var handle = session.Attach(PlayerId.Local);
        var ui = CampaignUiSession.ForCampaign(handle, handle, handle);
        List<CampaignSaveKind> saves = [];
        List<string?> refusals = [];
        List<int> opened = [];
        BattleUiContext? context = null;
        context = new BattleUiContext(ui.Commands, ui.Battle!, ScreenHarness.BattleLayer(), localize: localize ?? (static id => id))
        {
            SaveRequested = (kind, inBattle) =>
            {
                Assert.False(inBattle);
                // SaveGameState is pushed right above the geoscape: no window of the battle is left below it.
                Assert.Equal(0, context!.Screens.Count);
                saves.Add(kind);
                refusals.Add(arena.Campaign.QuerySaveRefusal());
            },
        };
        if (hooks) context.After = new(ui.Containment!, ui.EventWindows!, static _ => "BASE_NAME", opened.Add, null, () => owner.Id);
        report = report with { StoresOverfull = false };
        report = change?.Invoke(report) ?? report;
        context.Screens.Push(context.CreateDebriefing(report));
        return new(arena, owner, context, handle, ui, report, saves, refusals, opened, session);
    }

    private static MissionDebriefReport Everything(MissionDebriefReport report, bool destroyBase = false) => report with
    {
        DestroyBase = destroyBase,
        StoresOverfull = true,
        ContainmentStates = new Dictionary<int, int> { [0] = 2, [1] = 2 },
        MissingItems = [new ReportMissingItem("GUN", 1, "SHIP", 1)],
        Promotions = true,
        PromotedSoldiers = [new ReportPromotion(5, "Ann", "STR_SERGEANT", "BASE_A")],
        SoldiersCommended = [new CommendedSoldier(5, "Ann", "STR_SERGEANT", 2, [new("STR_MEDAL", "noNoun", 0, "STR_AWARD_0")])],
        DeadSoldiersCommended = [new CommendedSoldier(6, "Bob", "STR_ROOKIE", 0, [])],
        EventOpened = true,
        Save = CampaignSaveKind.Autosave,
    };

    // ---- the order ----

    [Fact]
    public void TheDebriefingsOkOpensTheStoresThenEachPrisonTypeFromTheHighestThenTheMissingItemsThePromotionsTheMedalsAndTheEventAndTheSaveComesLast()
    {
        using var rig = Open(static report => Everything(report));
        Raise(rig.Arena.Campaign, rig.Owner, (0, 2), (1, 2));
        Assert.True(rig.Arena.Campaign.SpawnInstantEvent("E_OPEN", []));
        rig.Ok();
        Assert.Equal(1, rig.Context.Screens.Count);
        var after = rig.After;
        Assert.Equal(BattleAfterScreen.Window.Stores, after.Current);
        Assert.Equal(["STR_STORAGE_EXCEEDED"], after.Lines);
        // OK opens the base's screens; the sequence waits for them and goes on when its screen is on top again.
        rig.Ok();
        Assert.Equal([rig.Owner.Id], rig.Opened);
        Assert.Equal(BattleAfterScreen.Window.Stores, after.Current);
        rig.Context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.Equal(BattleAfterScreen.Window.Notice, after.Current);
        Assert.Equal(["STR_CONTAINMENT_EXCEEDED_1"], after.Lines);
        rig.Ok();
        Assert.Equal(BattleAfterScreen.Window.Containment, after.Current);
        Assert.Equal((2, 1, 2, true), (after.Containment!.Id, after.Containment.Available, after.Containment.Used, after.Overcrowded));
        Assert.Equal("STR_MANAGE_CONTAINMENT_1", after.Title);
        // Overcrowded: neither the kill button nor OK works yet, and the save is refused while the decisions are pending.
        rig.Context.Screens.HandleInput(Key(BattleAfterScreen.KillKey));
        rig.Ok();
        Assert.Equal(BattleAfterScreen.Window.Containment, after.Current);
        Assert.Equal(2, Pending(rig.Arena.Campaign).Count);
        Assert.NotNull(rig.Arena.Campaign.QuerySaveRefusal());
        // One alien selected leaves the type holding its prisoner: the screen's kill button shows and answers.
        rig.Context.Screens.HandleInput(Key(Right));
        var picked = Assert.Single(after.Selected);
        Assert.Equal(("OTHER", 1), (picked.Key, picked.Value));
        Assert.False(after.Overcrowded);
        rig.Context.Screens.HandleInput(Key(BattleAfterScreen.KillKey));
        Assert.Equal((1, BattleAfterScreen.Window.Notice), (Stored(rig.Owner, rig.Arena, "OTHER"), after.Current));
        Assert.Equal([0], Pending(rig.Arena.Campaign).Select(static view => view.PrisonType));
        rig.Ok();
        Assert.Equal(0, after.Containment!.PrisonType);
        rig.Context.Screens.HandleInput(Key(Right));
        rig.Context.Screens.HandleInput(Key(BattleAfterScreen.KillKey));
        Assert.Equal(2, Stored(rig.Owner, rig.Arena, "ALIEN"));
        Assert.Equal("GUN", rig.Top<CannotReequipState>().Items.GetCellText(0, 0));
        rig.Ok();
        Assert.Equal("Ann", rig.Top<PromotionsState>().Soldiers.GetCellText(0, 0));
        rig.Ok();
        Assert.Equal("   Ann", rig.Top<CommendationState>().Soldiers.GetCellText(1, 0));
        rig.Ok();
        Assert.Equal("Bob", rig.Top<CommendationLateState>().Soldiers.GetCellText(0, 0));
        rig.Ok();
        // One window at a time: nothing is left below the event's.
        Assert.Equal(1, rig.Context.Screens.Count);
        after = rig.After;
        Assert.Equal(BattleAfterScreen.Window.Event, after.Current);
        Assert.NotEmpty(after.Title);
        Assert.Empty(rig.Saves);
        rig.Ok();
        Assert.Empty(rig.Arena.Campaign.GetQuery<ICampaignEventWindowQuery>()!.QueryEventWindows());
        // The event's OK shows the first base's storage warning with its stores (they are overfull here with the limits on), and the save waits for the base screens.
        var openedBefore = rig.Opened.Count;
        Assert.Equal(BattleAfterScreen.Window.Stores, after.Current);
        Assert.Equal(["STR_STORAGE_EXCEEDED"], after.Lines);
        Assert.Empty(rig.Saves);
        rig.Ok();
        Assert.Equal([rig.Owner.Id], rig.Opened.Skip(openedBefore));
        Assert.Empty(rig.Saves);
        rig.Context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        // The autosave is asked for once every window has closed, when nothing holds it: the kills made in the windows are in it.
        Assert.Equal([CampaignSaveKind.Autosave], rig.Saves);
        Assert.Equal([null], rig.SaveRefusals);
        Assert.Equal(0, rig.Context.Screens.Count);
    }

    [Fact]
    public void ALostBaseShowsOnlyTheMedalsTheEventAndTheSave()
    {
        using var rig = Open(static report => Everything(report, destroyBase: true));
        Assert.True(rig.Arena.Campaign.SpawnInstantEvent("E_OPEN", []));
        rig.Ok();
        rig.Top<CommendationState>();
        rig.Ok();
        rig.Top<CommendationLateState>();
        rig.Ok();
        Assert.Equal(BattleAfterScreen.Window.Event, rig.After.Current);
        rig.Ok();
        // The event's OK shows the first base's storage warning (the report's debriefed base was lost, but the campaign's first base stands): only the debriefing's own stores window is skipped.
        Assert.Equal(BattleAfterScreen.Window.Stores, rig.After.Current);
        rig.Ok();
        Assert.Equal([rig.Owner.Id], rig.Opened);
        rig.Context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.Equal([CampaignSaveKind.Autosave], rig.Saves);
        Assert.Equal(0, rig.Context.Screens.Count);
    }

    [Fact]
    public void AReportThatOpensNothingClosesAtOnceWithItsSaveAndAHostWithoutHooksClosesWithNoSave()
    {
        using var quiet = Open(static report => report with { Save = CampaignSaveKind.Ironman });
        quiet.Ok();
        Assert.Equal([CampaignSaveKind.Ironman], quiet.Saves);
        Assert.Equal(0, quiet.Context.Screens.Count);
        using var bare = Open(static report => Everything(report), hooks: false);
        bare.Ok();
        Assert.Equal((0, 0), (bare.Context.Screens.Count, bare.Saves.Count));
    }

    [Fact]
    public void AnEventWhoseCutsceneEndsTheGameReplacesTheSequenceWithTheEnding()
    {
        using var rig = Open(static report => report with { EventOpened = true, Save = CampaignSaveKind.Autosave });
        Assert.True(rig.Arena.Campaign.SpawnInstantEvent("E_END", []));
        rig.Ok();
        Assert.Equal(BattleAfterScreen.Window.Event, rig.After.Current);
        rig.Ok();
        Assert.IsType<BattleEndingScreen>(rig.Context.Screens.Top);
        Assert.Empty(rig.Saves);
    }

    [Fact]
    public void AStateOfOneIsTheNoContainmentMessageAndAStateOfTwoWithNoDecisionOpensNothing()
    {
        using var rig = Open(static report => report with { ContainmentStates = new Dictionary<int, int> { [0] = 1, [1] = 2, [2] = 0 } });
        rig.Ok();
        var after = rig.After;
        Assert.Equal(BattleAfterScreen.Window.Notice, after.Current);
        Assert.Equal(["STR_ALIEN_DIES_NO_ALIEN_CONTAINMENT_FACILITY"], after.Lines);
        rig.Ok();
        Assert.Equal(0, rig.Context.Screens.Count);
    }

    // ---- the containment window ----

    [Fact]
    public void TheWindowClosesWhenTheRulesCloseItsDecisionAndTheGlobalScreenIsRefusedByName()
    {
        using var rig = Open(static report => report with { ContainmentStates = new Dictionary<int, int> { [0] = 2 } });
        Raise(rig.Arena.Campaign, rig.Owner, (0, 2));
        rig.Ok();
        rig.Ok();
        var after = rig.After;
        Assert.Equal(BattleAfterScreen.Window.Containment, after.Current);
        // The global screen's key is OK's, so it works only while OK shows.
        rig.Context.Screens.HandleInput(Key(BattleAfterScreen.GlobalKey));
        Assert.Equal("", after.Message);
        rig.Context.Screens.HandleInput(Key(Right));
        rig.Context.Screens.HandleInput(Key(BattleAfterScreen.GlobalKey));
        Assert.Equal(BattleAfterScreen.GlobalCode, after.Message);
        // Another client (or a transfer) answers: the prison type fits and the window goes away on its own.
        Assert.IsType<ContainmentManaged>(Assert.Single(rig.Arena.Campaign.Execute(Take(1, false, ("ALIEN", 1))).Events));
        rig.Context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.Equal(0, rig.Context.Screens.Count);
    }

    [Fact]
    public void TheWindowFollowsWhatAnotherClientChangedWithinHalfASecondWithoutRebuildingTheViewEveryFrame()
    {
        using var rig = Open(static report => report with { ContainmentStates = new Dictionary<int, int> { [0] = 2 } });
        Raise(rig.Arena.Campaign, rig.Owner, (0, 2));
        rig.Ok();
        rig.Ok();
        var after = rig.After;
        var view = after.Containment!;
        var alien = rig.Arena.Rules.Items.GetRequired("ALIEN");
        rig.Owner.Items[alien] += 1;
        // The next frame asks only whether the decision is still open: the view is the one drawn.
        rig.Context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.Same(view, after.Containment);
        for (var frame = 0; frame < 30; frame++) rig.Context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.Equal(view.Used + 1, after.Containment!.Used);
        Assert.Equal(BattleAfterScreen.Window.Containment, after.Current);
    }

    [Fact]
    public void TheTransferButtonOpensTheBaseScreenAndTheCleanupButtonRunsTheCleanupOnlyWhereTheScreenShowsIt()
    {
        using var rig = Open(static report => report with { ContainmentStates = new Dictionary<int, int> { [0] = 2 } }, alien: 1, other: 0, prison: false);
        rig.Owner.Research.Add(new CampaignState.ResearchProjectState(rig.Arena.Rules.Research.GetRequired("ALIEN"), 3, 0, 10));
        rig.Owner.Transfers.Add(new TransferSnapshot(900, 12, CampaignTransferKind.Item, "ALIEN", 2));
        Raise(rig.Arena.Campaign, rig.Owner, (0, 2));
        rig.Ok();
        rig.Ok();
        var after = rig.After;
        Assert.Equal((true, true), (after.Containment!.TransferShown, after.Containment.CleanupShown));
        rig.Context.Screens.HandleInput(Key(BattleAfterScreen.TransferKey));
        Assert.Equal([rig.Owner.Id], rig.Opened);
        Assert.Equal(BattleAfterScreen.Window.Containment, after.Current);
        rig.Context.Screens.HandleInput(Key(BattleAfterScreen.CleanupKey));
        // The prisoners are all in the stores now and the type is still overcrowded: the window stays with the button gone, and the rows follow the stores.
        Assert.Equal((BattleAfterScreen.Window.Containment, 4, false, 0), (after.Current, after.Containment!.Used, after.Containment.CleanupShown, rig.Owner.Transfers.Count));
        Assert.Equal(("", 4), (after.Message, Assert.Single(after.Containment.Aliens).Stored));
        rig.Context.Screens.HandleInput(Key(BattleAfterScreen.CleanupKey));
        Assert.Equal((BattleAfterScreen.Window.Containment, ""), (after.Current, after.Message));
        // Every alien selected: the type holds what remains (nothing) and the kill button answers.
        for (var count = 0; count < 4; count++) rig.Context.Screens.HandleInput(Key(Right));
        rig.Context.Screens.HandleInput(Key(BattleAfterScreen.KillKey));
        Assert.Equal((0, 0), (Stored(rig.Owner, rig.Arena, "ALIEN"), rig.Context.Screens.Count));
    }

    [Fact]
    public void TheOptionsChooseTheButtonsAndSellingPaysTheStoresPrice()
    {
        using var rig = Open(static report => report with { ContainmentStates = new Dictionary<int, int> { [0] = 2 } }, canSell: true, retain: true);
        Raise(rig.Arena.Campaign, rig.Owner, (0, 2));
        Assert.True(Assert.Single(Pending(rig.Arena.Campaign)).SellAllowed);
        rig.Ok();
        rig.Ok();
        var funds = rig.Arena.Campaign.Capture().Funds[^1];
        rig.Context.Screens.HandleInput(Key(Right));
        rig.Context.Screens.HandleInput(Key(BattleAfterScreen.SellKey));
        Assert.Equal((2, 0), (Stored(rig.Owner, rig.Arena, "ALIEN"), rig.Context.Screens.Count));
        Assert.True(rig.Arena.Campaign.Capture().Funds[^1] > funds);
    }

    [Fact]
    public void ARefusalOfTheRulesStaysOnTheWindowAsItsCode()
    {
        using var rig = Open(static report => report with { ContainmentStates = new Dictionary<int, int> { [0] = 2 } }, alien: 6);
        Raise(rig.Arena.Campaign, rig.Owner, (0, 2));
        rig.Ok();
        rig.Ok();
        var after = rig.After;
        for (var count = 0; count < 4; count++) rig.Context.Screens.HandleInput(Key(Right));
        // Another client took aliens out of the stores since the window was drawn: the selection is beyond the stock and the window stays with the rules' code.
        rig.Owner.Items[rig.Arena.Rules.Items.GetRequired("ALIEN")] = 3;
        rig.Context.Screens.HandleInput(Key(BattleAfterScreen.KillKey));
        Assert.Equal(BattleAfterScreen.Window.Containment, after.Current);
        Assert.Equal("containment.beyond-stock", after.Message);
        Assert.Equal(3, Stored(rig.Owner, rig.Arena, "ALIEN"));
    }

    // ---- the report and the session ----

    [Fact]
    public void ASessionsClientReadsTheContainmentDecisionsAndTheEventWindows()
    {
        using var rig = Open();
        Raise(rig.Arena.Campaign, rig.Owner, (0, 2));
        Assert.True(rig.Arena.Campaign.SpawnInstantEvent("E_OPEN", []));
        var view = Assert.Single(rig.Ui.Containment!.QueryContainmentDecisions());
        Assert.Equal((1, 0, 3), (view.Id, view.PrisonType, view.Used));
        Assert.Equal("E_OPEN", Assert.Single(rig.Ui.EventWindows!.QueryEventWindows()).RuleId);
    }

    [Fact]
    public void TheReportListsTheSoldiersPromotedAtTheirBasesWithTheNewRankString()
    {
        var arena = Landed(rules: rules => rules + "\nsoldiersPerSergeant: 1\n" + Soldiers, adjust: WithSoldier(static personal => personal with { Rank = 1 }));
        arena.Soldier.Experience = arena.Soldier.Experience with { Firing = 3 };
        Win(arena);
        var report = arena.Campaign.Execute(new FinishBattle()).Events.OfType<MissionDebriefed>().Single().Report;
        Assert.True(report.Promotions);
        var id = arena.Soldier.SoldierId!.Value;
        var promoted = Assert.Single(report.PromotedSoldiers!);
        Assert.Equal((id, arena.Campaign.BattleSoldier(id)!.Personal.Name, "STR_SERGEANT", arena.Campaign.BaseStates[0].Name), (promoted.SoldierId, promoted.Name, promoted.Rank, promoted.BaseName));
    }

    // ---- the containment window's buttons ----

    private static readonly Func<MissionDebriefReport, MissionDebriefReport> TypeZero = static report => report with { ContainmentStates = new Dictionary<int, int> { [0] = 2 } };

    private static GameInputEvent Click(float x, float y, byte button = 1) => GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x, y, button, 1);

    [Fact]
    public void CancelStaysHiddenAndTransferStaysShownWhateverTheSelectionLeavesOfTheTypeAndEscapeDoesNothing()
    {
        using var rig = Open(TypeZero);
        Raise(rig.Arena.Campaign, rig.Owner, (0, 2));
        rig.Ok();
        rig.Ok();
        var after = rig.After;
        Assert.True(after.Overcrowded);
        rig.Context.Screens.HandleInput(Key(Right));
        Assert.False(after.Overcrowded);
        // updateStrings toggles only OK and Sell: the window opened with the type overcrowded, so Cancel is hidden and Transfer shown, and Escape (Cancel's key) answers nothing.
        rig.Context.Screens.HandleInput(Key(27));
        Assert.Equal(BattleAfterScreen.Window.Containment, after.Current);
        Assert.Single(Pending(rig.Arena.Campaign));
        Assert.True(after.Containment!.TransferShown);
        rig.Context.Screens.HandleInput(Key(BattleAfterScreen.TransferKey));
        Assert.Equal([rig.Owner.Id], rig.Opened);
        Assert.Empty(rig.Saves);
    }

    [Fact]
    public void WithSalesAllowedAndNoCorpsesRetainedTheOnlyButtonSells()
    {
        using var rig = Open(TypeZero, canSell: true, retain: false);
        Raise(rig.Arena.Campaign, rig.Owner, (0, 2));
        var view = Assert.Single(Pending(rig.Arena.Campaign));
        Assert.Equal((false, true), (view.KillAllowed, view.SellAllowed));
        rig.Ok();
        rig.Ok();
        var funds = rig.Arena.Campaign.Capture().Funds[^1];
        rig.Context.Screens.HandleInput(Key(Right));
        rig.Context.Screens.HandleInput(Key(13));
        Assert.Equal((2, 0), (Stored(rig.Owner, rig.Arena, "ALIEN"), rig.Context.Screens.Count));
        Assert.True(rig.Arena.Campaign.Capture().Funds[^1] > funds);
    }

    [Fact]
    public void TheArrowsMoveBetweenTheRowsAndTheMouseClicksTheButtonsOnlyWithTheLeftButtonOnTheirRow()
    {
        using var rig = Open(TypeZero, items: Items + "  - type: ALIEN2\n    liveAlien: true\n    prisonType: 0\n    costSell: 500\n  - type: ALIEN3\n    liveAlien: true\n    prisonType: 0\n    costSell: 400\n");
        rig.Owner.Items[rig.Arena.Rules.Items.GetRequired("ALIEN2")] = 2;
        rig.Owner.Items[rig.Arena.Rules.Items.GetRequired("ALIEN3")] = 1;
        Raise(rig.Arena.Campaign, rig.Owner, (0, 2));
        rig.Ok();
        rig.Ok();
        var after = rig.After;
        var rows = after.Containment!.Aliens;
        Assert.Equal(3, rows.Count);
        // Down walks the rows and wraps to the first; Up wraps to the last; Left takes back one.
        foreach (var row in new[] { 1, 2, 0 })
        {
            rig.Context.Screens.HandleInput(Key(0x40000051));
            rig.Context.Screens.HandleInput(Key(Right));
            Assert.True(after.Selected.ContainsKey(rows[row].Item));
        }
        Assert.Equal(3, after.Selected.Count);
        rig.Context.Screens.HandleInput(Key(0x40000052));
        rig.Context.Screens.HandleInput(Key(0x40000050));
        Assert.True(after.Selected.ContainsKey(rows[1].Item));
        Assert.DoesNotContain(rows[2].Item, after.Selected.Keys);
        rig.Context.Screens.HandleInput(Key(0x40000052));
        rig.Context.Screens.HandleInput(Key(0x40000050));
        Assert.Equal([rows[0].Item], after.Selected.Keys);
        for (var guard = 0; guard < 10 && after.Overcrowded; guard++)
        {
            rig.Context.Screens.HandleInput(Key(Right));
            rig.Context.Screens.HandleInput(Key(0x40000051));
        }
        Assert.False(after.Overcrowded);
        // The buttons sit in a strip at the window's foot: a click above it, or with another button, answers nothing.
        rig.Context.Screens.HandleInput(Click(180, 100));
        rig.Context.Screens.HandleInput(Click(180, 285, 3));
        Assert.Equal(BattleAfterScreen.Window.Containment, after.Current);
        Assert.Single(Pending(rig.Arena.Campaign));
        rig.Context.Screens.HandleInput(Click(180, 285));
        Assert.Empty(Pending(rig.Arena.Campaign));
        Assert.NotEqual(BattleAfterScreen.Window.Containment, after.Current);
    }

    // ---- a session at work ----

    /// <summary>In a battle that followed at once another player may end a turn: until that is done the host answers no window, so each OK is refused and pressed again.</summary>
    [Fact]
    public void WhileTheSessionIsAtWorkNoOkGoesOnAndNoWindowAsksTheHost()
    {
        using var rig = Open(static report => Everything(report) with { StoresOverfull = false, ContainmentStates = new Dictionary<int, int> { [0] = 2 } });
        Raise(rig.Arena.Campaign, rig.Owner, (0, 2));
        Assert.True(rig.Arena.Campaign.SpawnInstantEvent("E_OPEN", []));
        var debriefing = rig.Context.Screens.Top;
        void Steps()
        {
            // More than the window waits before it reads its decision again.
            for (var step = 0; step < 40; step++) Step(rig.Context);
        }
        var end = Occupy(rig.Session, rig.Handle);
        rig.Ok();
        Steps();
        Assert.Equal(SessionReasons.CommandRunning, ScreenHarness.LayerTop<Oxce.Engine.Menus.ErrorMessageState>(rig.Context.Screens).Message.Content);
        rig.Ok();
        Assert.Same(debriefing, rig.Context.Screens.Top);
        end();
        rig.Ok();

        void Refused(BattleAfterScreen.Window window, uint key)
        {
            var after = rig.After;
            Assert.Equal(window, after.Current);
            var done = Occupy(rig.Session, rig.Handle);
            Steps();
            rig.Context.Screens.HandleInput(Key(key));
            Steps();
            Assert.Equal((window, SessionReasons.CommandRunning), (after.Current, after.Message));
            // What asks the host nothing goes on: the choice of the prisoners.
            if (window == BattleAfterScreen.Window.Containment)
            {
                rig.Context.Screens.HandleInput(Key(0x40000050));
                Assert.Equal((0, ""), (after.Selected.Count, after.Message));
                rig.Context.Screens.HandleInput(Key(Right));
                Assert.Single(after.Selected);
                rig.Context.Screens.HandleInput(Click(5, 5));
                Assert.Equal("", after.Message);
                rig.Context.Screens.HandleInput(Key(key));
                Assert.Equal(SessionReasons.CommandRunning, after.Message);
            }
            done();
            // The refusal goes with its reason.
            Step(rig.Context);
            Assert.Equal((window, ""), (after.Current, after.Message));
        }
        void Waits<T>()
            where T : DebriefingWindowState
        {
            var window = rig.Top<T>();
            var done = Occupy(rig.Session, rig.Handle);
            rig.Ok();
            Steps();
            Assert.Equal(SessionReasons.CommandRunning, rig.Top<Oxce.Engine.Menus.ErrorMessageState>().Message.Content);
            rig.Ok();
            Assert.Same(window, rig.Context.Screens.Top);
            done();
            rig.Ok();
        }
        Refused(BattleAfterScreen.Window.Notice, 13);
        rig.Ok();
        rig.Context.Screens.HandleInput(Key(Right));
        Refused(BattleAfterScreen.Window.Containment, BattleAfterScreen.KillKey);
        rig.Context.Screens.HandleInput(Key(BattleAfterScreen.KillKey));
        Waits<CannotReequipState>();
        Waits<PromotionsState>();
        Waits<CommendationState>();
        Waits<CommendationLateState>();
        Refused(BattleAfterScreen.Window.Event, 13);
        rig.Ok();
        Assert.Empty(rig.Arena.Campaign.GetQuery<ICampaignEventWindowQuery>()!.QueryEventWindows());
    }

    // ---- the event, the report's names ----

    [Fact]
    public void AnEventAnotherClientAnsweredIsSkippedWhetherTheScreenPollsOrTheOkIsRefused()
    {
        foreach (var viaOk in new[] { false, true })
        {
            using var rig = Open(static report => report with { EventOpened = true, Save = CampaignSaveKind.Autosave });
            Assert.True(rig.Arena.Campaign.SpawnInstantEvent("E_OPEN", []));
            rig.Ok();
            Assert.Equal(BattleAfterScreen.Window.Event, rig.After.Current);
            Assert.Contains(rig.Arena.Campaign.Execute(new AcknowledgeCampaignEvent()).Events, static change => change is CampaignEventAcknowledged);
            if (viaOk) rig.Ok();
            else rig.Context.Screens.Tick(TimeSpan.FromMilliseconds(16));
            Assert.Equal([CampaignSaveKind.Autosave], rig.Saves);
            Assert.Equal(0, rig.Context.Screens.Count);
        }
    }

    [Fact]
    public void AnEventWindowThatIsAlreadyGoneIsSkippedAtOnce()
    {
        using var rig = Open(static report => report with { EventOpened = true, Save = CampaignSaveKind.Autosave });
        rig.Ok();
        Assert.Equal([CampaignSaveKind.Autosave], rig.Saves);
        Assert.Equal(0, rig.Context.Screens.Count);
    }

    [Fact]
    public void AnEventsCutsceneIsLeftOutByANamedWindowAfterItsOk()
    {
        using var rig = Open(static report => report with { EventOpened = true, Save = CampaignSaveKind.Autosave });
        Assert.True(rig.Arena.Campaign.SpawnInstantEvent("E_PLAIN", []));
        rig.Ok();
        rig.Ok();
        var after = rig.After;
        // The debriefed base's stores are overfull with the limits on: the first base's storage warning shows with its stores, then the named window for the cutscene.
        Assert.Equal(BattleAfterScreen.Window.Stores, after.Current);
        rig.Ok();
        Assert.Equal([rig.Owner.Id], rig.Opened);
        rig.Context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.Equal(BattleAfterScreen.Window.Notice, after.Current);
        Assert.StartsWith(BattleAfterScreen.FollowUpCode + ": cutscene plainVideo", Assert.Single(after.Lines));
        Assert.Empty(rig.Saves);
        rig.Ok();
        Assert.Equal([CampaignSaveKind.Autosave], rig.Saves);
    }

    [Fact]
    public void AnEventsArticlesCutsceneAndStorageWarningComeInTheReferencesDisplayOrderAfterItsOk()
    {
        using var rig = Open(static report => report with { EventOpened = true, Save = CampaignSaveKind.Autosave });
        Assert.True(rig.Arena.Campaign.SpawnInstantEvent("E_ARTICLE", []));
        rig.Ok();
        rig.Ok();
        var after = rig.After;
        // btnOkClick pushes the cutscene, the sell screen with its warning, then the articles: the articles show first, then the storage warning, then the cutscene.
        Assert.Equal(BattleAfterScreen.Window.Notice, after.Current);
        Assert.StartsWith(BattleAfterScreen.FollowUpCode + ": Ufopaedia articles", Assert.Single(after.Lines));
        rig.Ok();
        Assert.Equal(BattleAfterScreen.Window.Stores, after.Current);
        rig.Ok();
        rig.Context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.Equal(BattleAfterScreen.Window.Notice, after.Current);
        Assert.StartsWith(BattleAfterScreen.FollowUpCode + ": cutscene plainVideo", Assert.Single(after.Lines));
    }

    [Fact]
    public void TheMissingItemsNameTheCraftByItsCustomNameOrItsDefaultOne()
    {
        using var rig = Open(static report => report with { MissingItems = [new ReportMissingItem("GUN", 1, "SHIP", 1, "Eagle One"), new ReportMissingItem("CLIP", 2, "SHIP", 2)] });
        rig.Ok();
        var items = rig.Top<CannotReequipState>().Items;
        Assert.Equal(["GUN 1 Eagle One", "CLIP 2 SHIP-2"], Enumerable.Range(0, 2).Select(row => string.Join(' ', Enumerable.Range(0, 3).Select(column => items.GetCellText(row, column)))));
    }

    [Fact]
    public void TheErrorWindowsNameTheMissionsBase()
    {
        using var rig = Open(static report => report with { StoresOverfull = true, ContainmentStates = new Dictionary<int, int> { [0] = 2 } },
            localize: static id => id switch { "STR_STORAGE_EXCEEDED" => "Stores of {0}", "STR_CONTAINMENT_EXCEEDED" => "Prison of {0}", _ => id });
        Raise(rig.Arena.Campaign, rig.Owner, (0, 2));
        rig.Ok();
        var after = rig.After;
        Assert.Equal(["Stores of BASE_NAME"], after.Lines);
        rig.Ok();
        rig.Context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.Equal(["Prison of " + rig.Owner.Name], after.Lines);
    }

    [Fact]
    public void ASoldierInTransferIsListedAmongThePromotedUnderTheDestinationBase()
    {
        var arena = Landed(rules: rules => rules + "\n" + Soldiers);
        var owner = arena.Campaign.BaseStates[0];
        var soldier = owner.Soldiers[0];
        var personal = soldier.Personal!;
        var (id, type) = (soldier.Id, arena.Rules.Soldiers.GetExternalId(soldier.Rule));
        var promoted = new HashSet<int> { id };
        Assert.Equal(id, Assert.Single(CampaignBattles.PromotionRows(arena.Campaign, promoted)).SoldierId);
        // On his way to the base he is no longer at it, and PromotionsState lists him from its transfers.
        owner.Soldiers.Remove(soldier);
        owner.Transfers.Add(new TransferSnapshot(901, 12, CampaignTransferKind.Soldier, type, 1, new SoldierSnapshot(type, id) { Personal = personal }));
        var listed = Assert.Single(CampaignBattles.PromotionRows(arena.Campaign, promoted));
        Assert.Equal((id, personal.Name, owner.Name), (listed.SoldierId, listed.Name, listed.BaseName));
    }

    // ---- the event gate ----

    private static bool Gated(CampaignState campaign, int baseId, LogisticsOperation operation)
    {
        try
        {
            return campaign.Execute(new PrepareLogisticsQuote(baseId, operation, operation == LogisticsOperation.Transfer ? baseId + 1 : null)).Events.OfType<CampaignActionBlocked>().Any(static blocked => blocked.Reason == CampaignState.EventWindowOpen);
        }
        catch (ArgumentException)
        {
            // The gate let the quote through to the logistics rules, which refuse the destination that does not exist.
            return false;
        }
    }

    [Fact]
    public void TheEventGateAdmitsTheSaleAtAnOverfullBaseAndNothingElseOfThePurchaseSaleOrTransfer()
    {
        const string Big = "  - type: BIGITEM\n    size: 5\n";
        var (full, owner) = Debriefed(enforced: true, alien: 0, items: Items + Big);
        owner.Items[full.Rules.Items.GetRequired("BIGITEM")] = 100000;
        Assert.True(full.Campaign.SpawnInstantEvent("E_OPEN", []));
        Assert.False(Gated(full.Campaign, owner.Id, LogisticsOperation.Sell));
        Assert.True(Gated(full.Campaign, owner.Id, LogisticsOperation.Purchase));
        Assert.True(Gated(full.Campaign, owner.Id, LogisticsOperation.Transfer));
        // The limits on but the stores not overfull, or overfull with the limits off: the sale is behind the window.
        var (roomy, roomyOwner) = Debriefed(enforced: true, alien: 0);
        roomyOwner.Items.Clear();
        Assert.True(roomy.Campaign.SpawnInstantEvent("E_OPEN", []));
        Assert.True(Gated(roomy.Campaign, roomyOwner.Id, LogisticsOperation.Sell));
        var (loose, looseOwner) = Debriefed(enforced: false, alien: 0, items: Items + Big);
        looseOwner.Items[loose.Rules.Items.GetRequired("BIGITEM")] = 100000;
        Assert.True(loose.Campaign.SpawnInstantEvent("E_OPEN", []));
        Assert.True(Gated(loose.Campaign, looseOwner.Id, LogisticsOperation.Sell));
    }

    [Fact]
    public void TheEventGateAdmitsTheTransferOutOfAPendingDecisionsBaseOnly()
    {
        var (pending, owner) = Debriefed(enforced: false, alien: 4, prison: false);
        Raise(pending.Campaign, owner, (0, 2));
        Assert.True(pending.Campaign.SpawnInstantEvent("E_OPEN", []));
        Assert.False(Gated(pending.Campaign, owner.Id, LogisticsOperation.Transfer));
        Assert.True(Gated(pending.Campaign, owner.Id + 1, LogisticsOperation.Transfer));
        Assert.True(Gated(pending.Campaign, owner.Id, LogisticsOperation.Sell));
        Assert.True(Gated(pending.Campaign, owner.Id, LogisticsOperation.Purchase));
        // Neither a decision nor overfull stores: the window refuses them as before.
        var (neither, neitherOwner) = Debriefed(enforced: false, alien: 0);
        Assert.True(neither.Campaign.SpawnInstantEvent("E_OPEN", []));
        Assert.True(Gated(neither.Campaign, neitherOwner.Id, LogisticsOperation.Transfer));
    }

    [Fact]
    public void AnOrderIsGatedByTheQuoteItAnswersSoAPurchaseQuotedBeforeTheWindowStaysBehindIt()
    {
        var (arena, owner) = Debriefed(enforced: true, alien: 0);
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(arena.Campaign.Execute(new PrepareLogisticsQuote(owner.Id, LogisticsOperation.Purchase)).Events)).Quote;
        Assert.True(arena.Campaign.SpawnInstantEvent("E_OPEN", []));
        Assert.Contains(arena.Campaign.Execute(new SubmitLogisticsOrder(quote.Id, [])).Events, static change => change is CampaignActionBlocked { Reason: CampaignState.EventWindowOpen });
    }
}
