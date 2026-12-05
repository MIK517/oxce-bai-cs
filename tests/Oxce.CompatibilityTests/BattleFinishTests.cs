using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleDebriefingTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleStartTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S7: <see cref="FinishBattle"/> over <see cref="BattleDebriefing"/> (<c>BattlescapeState::finishBattle</c>, the debriefing and <c>DebriefingState::btnOkClick</c>): the command's refusals before any
/// change, a won battle and an aborted one debriefed end to end, the aliens' crash, the cutscene that ends the campaign, the event window, the wounded leaving their craft, the autosave request and the holds on
/// commands and saves while the outcome is pending.
/// </summary>
public sealed class BattleFinishTests
{
    private const string Soldiers = "soldiers:\n  - type: RECRUIT\n    statCaps: {tu: 60, health: 40, strength: 40, stamina: 40, bravery: 100, reactions: 100, firing: 100, throwing: 100, melee: 100, psiSkill: 100, psiStrength: 100, mana: 100}\n";

    private const string Body = "    width: 20\n    length: 20\n    height: 2\n    terrains: [TEST_TERRAIN]\n    script: BASIC\n    race: RACE_TEST\n";

    private const string Data = "    data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}]\n";

    internal const string Videos = "\ncutscenes:\n  - type: winVideo\n    winGame: true\n  - type: loseVideo\n    loseGame: true\n  - type: plainVideo\n";

    internal static string Deployment(string type, string extra) => $"  - type: {type}\n{Body}{extra}{Data}";

    internal static Arena Open(string deployments = "", string mission = "ABORT_PLAIN", string more = "", Func<CampaignSnapshot, CampaignSnapshot>? adjust = null) =>
        Landed(mission, deployments, rules: rules => rules + "\n" + Soldiers + more, adjust: adjust);

    /// <summary>The last alien dies and the end check of the first turn's close records the win, with the soldier alive.</summary>
    private static void Win(Arena arena)
    {
        (arena.Alien.Status, arena.Alien.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Player);
        Assert.True(arena.Battle.CloseFirstTurn());
    }

    private static CampaignActionBlocked Blocked(CampaignCommandResult result) => Assert.IsType<CampaignActionBlocked>(Assert.Single(result.Events));

    private static MissionDebriefReport Report(CampaignCommandResult result) => result.Events.OfType<MissionDebriefed>().Single().Report;

    internal static Func<CampaignSnapshot, CampaignSnapshot> WithOptions(Func<CampaignOptions, CampaignOptions> change, Func<CampaignSnapshot, CampaignSnapshot>? next = null) =>
        snapshot => (next?.Invoke(snapshot) ?? snapshot) with { Options = change((next?.Invoke(snapshot) ?? snapshot).Options) };

    /// <summary>The battle's soldier assigned to the craft in the battle, with the health he lost (wounds follow it).</summary>
    internal static Func<CampaignSnapshot, CampaignSnapshot> OnTheCraft(Func<CampaignSnapshot, CampaignSnapshot>? next = null) => snapshot =>
    {
        snapshot = next?.Invoke(snapshot) ?? snapshot;
        var owner = snapshot.Bases[0];
        var craft = owner.Crafts.Single(static candidate => candidate.RuleId == "SHIP");
        return snapshot with
        {
            Bases = [owner with { Soldiers = [owner.Soldiers[0] with { Personal = owner.Soldiers[0].Personal! with { CraftType = craft.RuleId, CraftId = craft.Id } }, .. owner.Soldiers.Skip(1)] }, .. snapshot.Bases.Skip(1)],
        };
    };

    internal static Func<CampaignSnapshot, CampaignSnapshot> WithLayout(Func<CampaignSnapshot, CampaignSnapshot> next) => snapshot =>
    {
        snapshot = next(snapshot);
        var owner = snapshot.Bases[0];
        var soldier = owner.Soldiers[0];
        return snapshot with
        {
            Bases = [owner with { Soldiers = [soldier with { Personal = soldier.Personal! with { EquipmentLayout = [new SoldierLayoutItem("GUN", "STR_RIGHT_HAND", 0, 0, [], 0, false)] } }, .. owner.Soldiers.Skip(1)] }, .. snapshot.Bases.Skip(1)],
        };
    };

    // ---- the command's refusals ----

    [Fact]
    public void FinishBattleWithNoOutcomeOrNoBattleIsRefusedAndChangesNothing()
    {
        var arena = Open();
        var before = arena.Campaign.Capture();
        Assert.Equal(FinishBattle.NoOutcomeCode, Refusal(arena.Campaign, new FinishBattle()));
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
        Assert.NotNull(arena.Campaign.GetQuery<IBattleQuery>()!.QueryBattle(BattleViewer.LocalPlayer));
    }

    [Fact]
    public void AnOutcomeHoldsEveryOtherBattleCommandAndTheSaveAndTimeUntilFinishBattleRuns()
    {
        var arena = Open();
        Win(arena);
        Assert.Equal("battle.outcome-pending", Refusal(arena.Campaign, new EndTurn(arena.Soldier.Id)));
        Assert.Equal("battle.outcome-pending", Refusal(arena.Campaign, new AbortMission(arena.Soldier.Id)));
        Assert.Equal(BattleFlowReasons.OutcomePending.Text, arena.Campaign.QuerySaveRefusal());
        Assert.Contains(arena.Campaign.Execute(new AdvanceCampaignTime(1)).Events, static raised => raised is CampaignActionBlocked);

        Assert.Single(arena.Campaign.Execute(new FinishBattle()).Events.OfType<MissionDebriefed>());
        Assert.Null(arena.Campaign.QuerySaveRefusal());
        Assert.DoesNotContain(arena.Campaign.Execute(new AdvanceCampaignTime(1)).Events, static raised => raised is CampaignActionBlocked);
    }

    [Fact]
    public void AnAbortWithNobodyInTheExitOfAMissionWithANextStageGoesStraightToTheDebriefing()
    {
        var arena = Open(mission: "ABORT_STAGE");
        Assert.IsType<BattleOutcomePending>(Assert.Single(arena.Campaign.Execute(new AbortMission(arena.Soldier.Id)).Events));
        Assert.Equal(0, arena.Battle.PendingOutcome!.Value.Count);
        var report = Report(arena.Campaign.Execute(new FinishBattle()));
        Assert.True(report.Aborted);
    }

    [Fact]
    public void ADebriefingTheCampaignCannotRunIsRefusedAndTheOutcomeStaysPending()
    {
        // oxceAlternateCraftEquipmentManagement would move a wounded soldier's reserved equipment off his craft, which the port does not keep.
        var arena = Open(adjust: WithOptions(static options => options with { AlternateCraftEquipmentManagement = true }, WithLayout(OnTheCraft())));
        arena.Soldier.Health -= 1;
        Win(arena);
        var before = arena.Campaign.Capture();
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, Refusal(arena.Campaign, new FinishBattle()));
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
        Assert.NotNull(arena.Battle.PendingOutcome);
    }

    [Fact]
    public void AnEventTheMissionMayChooseThatCannotRunRefusesTheDebriefingBeforeAnyChangeAndAnEventThatCanRunsOnACopy()
    {
        const string Failing = "    successEvents: {E_BAD: 1}\n";
        const string Events = "\nevents:\n  - {name: E_BAD, timer: 60, regionList: [STR_NULL], city: true}\n  - {name: E_OK, timer: 60, funds: 500}\n";
        var arena = Open(Deployment("EVENT_BAD", Failing), "EVENT_BAD", Events);
        Win(arena);
        var before = arena.Campaign.Capture();
        var stream = arena.Campaign.Random.State;
        var refused = Blocked(arena.Campaign.Execute(new FinishBattle()));
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, refused.Code);
        Assert.Contains("E_BAD", refused.Reason, StringComparison.Ordinal);
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
        Assert.Equal(stream, arena.Campaign.Random.State);

        // The event that can run was tried on a copy: the stream is as it was and the funds are not yet changed.
        var good = Open(Deployment("EVENT_OK", "    successEvents: {E_OK: 1}\n"), "EVENT_OK", Events);
        Win(good);
        var funds = good.Campaign.Capture().Funds;
        Assert.Null(BattleDebriefing.Refusal(good.Campaign, good.Battle));
        Assert.Equal(funds, good.Campaign.Capture().Funds);
    }

    // ---- the debriefing ----

    [Fact]
    public void AWonBattleIsDebriefedByOneCommandAndTheBattleIsDeletedAndTheGeoscapeRunsAgain()
    {
        var arena = Open();
        Win(arena);
        var summoned = Xcom(arena, 60, 20, 20, summoned: true);
        var battle = arena.Battle;
        var entries = arena.Campaign.MissionStatistics.Count;

        var result = arena.Campaign.Execute(new FinishBattle());
        var report = Report(result);
        Assert.IsType<MissionDebriefed>(Assert.Single(result.Events));
        Assert.True(report.Success);
        Assert.False(report.Aborted);
        Assert.Contains(report.Rows, static row => row is { Item: "STR_ALIENS_KILLED", Quantity: 1 });
        // Rows with nothing in them are not shown.
        Assert.DoesNotContain(report.Rows, static row => row.Quantity == 0);
        var entry = arena.Campaign.MissionStatistics[^1];
        Assert.Equal(new ReportMission(entry.MarkerName, entry.Region, entry.Country, entry.Type, entry.Ufo, entry.Success, entry.Score, entry.Rating, entry.AlienRace, entry.Daylight, entry.ValiantCrux, entry.LootValue, entry.InjuryList), report.Mission);
        Assert.Equal(entries + 1, arena.Campaign.MissionStatistics.Count);
        Assert.Equal((report.Rows.Sum(static row => row.Score), report.Rating), (report.Total, report.Mission.Rating));
        // finishBattle's part ran on the battle before the debriefing: the summoned unit is gone.
        Assert.DoesNotContain(battle.Units, unit => unit.Id == summoned.Id);

        Assert.Null(arena.Campaign.GetQuery<IBattleQuery>()!.QueryBattle(BattleViewer.LocalPlayer));
        Assert.Null(arena.Campaign.Capture().Battle);
        Assert.Equal(FinishBattle.NoOutcomeCode, Refusal(arena.Campaign, new FinishBattle()));
        Assert.Null(arena.Campaign.QuerySaveRefusal());
    }

    [Fact]
    public void AnAbortedBattleIsDebriefedWithItsPenaltyAndItsCraftGoesHome()
    {
        var arena = Landed("DEBRIEF_ROWS", Objectives, rules: static rules => rules + "\n" + Soldiers);
        Assert.IsType<BattleOutcomePending>(Assert.Single(arena.Campaign.Execute(new AbortMission(arena.Soldier.Id)).Events));
        var report = Report(arena.Campaign.Execute(new FinishBattle()));
        Assert.True(report.Aborted);
        Assert.Contains(report.Rows, static row => row is { Item: "STR_MISSION_ABORTED", Quantity: 1, Score: -60 });
        Assert.Equal("DEBRIEF_ROWS", report.Mission.Type);
        Assert.DoesNotContain(arena.Campaign.Capture().Bases[0].Crafts, static craft => craft.Logistics is { InBattlescape: true });
    }

    [Fact]
    public void TheAliensCrashRunsTheDebriefingAloneWithNoNextStageAndNoEnding()
    {
        // The deployment has a next stage and a cutscene that wins the game: finishBattle never ran for the crash, so neither applies.
        var rules = Rules.Replace("  - type: UFO_SUITED\n    width: 30", "  - type: UFO_SUITED\n    nextStage: UFO_ALIENS\n    winCutscene: winVideo\n    width: 30", StringComparison.Ordinal) + Videos;
        var (campaign, _) = Requested(rules, "UFO_SUITED");
        Started(campaign);
        campaign.Execute(new BeginBriefing("T", "C"));
        var battle = Battle(campaign);
        foreach (var unit in battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) unit.Status = BattleUnitStatus.Dead;
        Assert.True(campaign.Execute(new ConfirmBriefing()).Events.OfType<BattleOutcomePending>().Single().Crash);

        var report = Report(campaign.Execute(new FinishBattle()));
        Assert.False(report.Aborted);
        Assert.Equal((0, ""), (campaign.Ending, report.Cutscene));
        Assert.Null(campaign.Capture().Battle);
        Assert.Null(campaign.QuerySaveRefusal());
    }

    // ---- the cutscene that ends the campaign ----

    [Fact]
    public void AWinningCutsceneEndsTheCampaignWithNoDebriefingAndDeletesTheBattle()
    {
        var arena = Open(Deployment("WIN_END", "    winCutscene: winVideo\n"), "WIN_END", Videos);
        Win(arena);
        var entries = arena.Campaign.MissionStatistics.Count;
        var result = arena.Campaign.Execute(new FinishBattle());
        Assert.Equal(new CampaignEnded(1) { Cutscene = "winVideo" }, Assert.Single(result.Events));
        Assert.Equal(1, arena.Campaign.Ending);
        Assert.Equal(entries, arena.Campaign.MissionStatistics.Count);
        Assert.Null(arena.Campaign.Capture().Battle);
        // The ended campaign takes no more commands.
        Assert.Contains(arena.Campaign.Execute(new AdvanceCampaignTime(1)).Events, static raised => raised is CampaignActionBlocked);
    }

    [Fact]
    public void ALosingCutsceneChosenByTheAbortEndsTheCampaignAndAnIronmanGameRequestsItsSave()
    {
        var arena = Open(Deployment("ABORT_END", "    abortCutscene: loseVideo\n    winCutscene: plainVideo\n"), "ABORT_END", Videos,
            static snapshot => snapshot with { Identity = snapshot.Identity with { Ironman = true } });
        Assert.IsType<BattleOutcomePending>(Assert.Single(arena.Campaign.Execute(new AbortMission(arena.Soldier.Id)).Events));
        var events = arena.Campaign.Execute(new FinishBattle()).Events;
        Assert.Equal([new CampaignEnded(2) { Cutscene = "loseVideo" }, new CampaignSaveRequested(CampaignSaveKind.Ironman)], events);
        Assert.Equal(2, arena.Campaign.Ending);
    }

    [Fact]
    public void ACutsceneThatEndsNothingOnlyNamesItInTheReportAndTheLoseCutsceneIsChosenWhenNobodyIsInTheExit()
    {
        var arena = Open(Deployment("PLAIN_END", "    winCutscene: plainVideo\n    loseCutscene: loseVideo\n"), "PLAIN_END", Videos);
        Win(arena);
        var report = Report(arena.Campaign.Execute(new FinishBattle()));
        Assert.Equal(("plainVideo", 0), (report.Cutscene, arena.Campaign.Ending));

        // Everyone dead: no unit counts as in the exit, which is the lose cutscene (a loseGame video ends the campaign).
        var lost = Open(Deployment("PLAIN_END", "    winCutscene: plainVideo\n    loseCutscene: loseVideo\n"), "PLAIN_END", Videos);
        (lost.Soldier.Status, lost.Soldier.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Hostile);
        Assert.True(lost.Battle.CloseFirstTurn());
        Assert.Equal(new CampaignEnded(2) { Cutscene = "loseVideo" }, Assert.Single(lost.Campaign.Execute(new FinishBattle()).Events));
    }

    // ---- btnOkClick ----

    private const string EventRules = "\nresearch:\n  - name: RES_STOP\n    cost: 1\nevents:\n  - {name: E_WIN, timer: 60, funds: 777}\n  - {name: E_STOPPED, timer: 60, funds: 5, interruptResearch: RES_STOP}\n";

    [Fact]
    public void ASuccessEventOpensItsWindowAfterTheReportAndHoldsTheSaveUntilItIsAnswered()
    {
        var arena = Open(Deployment("EVENT_WIN", "    successEvents: {E_WIN: 1}\n"), "EVENT_WIN", EventRules);
        Win(arena);
        var funds = arena.Campaign.Capture().Funds[^1];
        var result = arena.Campaign.Execute(new FinishBattle());
        Assert.IsType<MissionDebriefed>(result.Events[0]);
        var opened = Assert.IsType<CampaignEventOpened>(result.Events[1]);
        Assert.Equal(2, result.Events.Count);
        var report = Report(result);
        Assert.Equal(("E_WIN", true), (report.EventId, report.EventOpened));
        Assert.Equal("E_WIN", opened.Window.RuleId);
        Assert.Equal(funds + 777, arena.Campaign.Capture().Funds[^1]);
        Assert.Equal(CampaignState.EventWindowOpen, arena.Campaign.QuerySaveRefusal());
    }

    [Fact]
    public void TheExitWhoseDebriefingOpensAnEventWindowWritesNoSaveAndSaysSo()
    {
        var arena = Open(Deployment("EVENT_WIN", "    successEvents: {E_WIN: 1}\n"), "EVENT_WIN", EventRules);
        Win(arena);
        var campaign = arena.Campaign;
        var written = 0;
        // The exit finishes the battle first, so that the save holds the debriefed campaign; the debriefing opens the event window, which holds saves like a pending containment decision.
        var line = Oxce.Gameplay.Sessions.HostSaveGuard.Close(null, () =>
        {
            if (campaign.CaptureForSave(out var why) is null) throw new InvalidOperationException(why);
            written++;
        }, () => Oxce.Gameplay.Sessions.HostSaveGuard.FinishPendingBattle(campaign));

        Assert.Equal(CampaignState.EventWindowOpen, line);
        Assert.Equal(0, written);
        Assert.Null(campaign.Capture().Battle);
        Assert.Equal(CampaignState.EventWindowOpen, campaign.QuerySaveRefusal());
    }

    [Fact]
    public void AnEventThatResearchInterruptedIsChosenButNotOpened()
    {
        var arena = Open(Deployment("EVENT_STOP", "    successEvents: {E_STOPPED: 1}\n"), "EVENT_STOP", EventRules, static snapshot => snapshot with { CompletedResearch = [.. snapshot.CompletedResearch, "RES_STOP"] });
        Win(arena);
        var funds = arena.Campaign.Capture().Funds[^1];
        var report = Report(arena.Campaign.Execute(new FinishBattle()));
        Assert.Equal(("E_STOPPED", false), (report.EventId, report.EventOpened));
        Assert.Equal(funds, arena.Campaign.Capture().Funds[^1]);
    }

    [Fact]
    public void AWoundedSoldierLeavesHisCraftAndAnUnhurtOneStays()
    {
        var hurt = Open(adjust: OnTheCraft());
        Win(hurt);
        hurt.Soldier.Health = 5;
        Assert.Equal("SHIP", hurt.Campaign.Capture().Bases[0].Soldiers[0].Personal!.CraftType);
        Assert.IsType<MissionDebriefed>(hurt.Campaign.Execute(new FinishBattle()).Events[0]);
        var soldier = hurt.Campaign.Capture().Bases[0].Soldiers[0].Personal!;
        Assert.True(soldier.Recovery > 0);
        Assert.Equal(("", 0), (soldier.CraftType, soldier.CraftId));

        var well = Open(adjust: OnTheCraft());
        Win(well);
        Assert.IsType<MissionDebriefed>(well.Campaign.Execute(new FinishBattle()).Events[0]);
        Assert.Equal("SHIP", well.Campaign.Capture().Bases[0].Soldiers[0].Personal!.CraftType);
    }

    [Theory]
    [InlineData(false, false, null)]
    [InlineData(true, false, CampaignSaveKind.Autosave)]
    [InlineData(false, true, CampaignSaveKind.Ironman)]
    [InlineData(true, true, CampaignSaveKind.Ironman)]
    public void TheReportRequestsTheAutosaveOfAnIronmanGameOrTheAutosaveOption(bool autosave, bool ironman, CampaignSaveKind? kind)
    {
        var arena = Open(adjust: WithOptions(options => options with { Autosave = autosave }, snapshot => snapshot with { Identity = snapshot.Identity with { Ironman = ironman } }));
        Win(arena);
        Assert.Equal(kind, Report(arena.Campaign.Execute(new FinishBattle())).Save);
    }

    [Fact]
    public void BeforeTheFirstMonthNoneOfTheOkRulesRun()
    {
        var arena = Open(Deployment("EVENT_WIN", "    successEvents: {E_WIN: 1}\n"), "EVENT_WIN", EventRules, WithOptions(static options => options with { Autosave = true }));
        // A battle cannot start before the first month (the mod has no alien item levels for it), so the campaign goes back to month -1 once it is under way.
        typeof(CampaignState).GetProperty(nameof(CampaignState.MonthsPassed))!.SetValue(arena.Campaign, -1);
        Win(arena);
        var result = arena.Campaign.Execute(new FinishBattle());
        var report = Report(result);
        Assert.Equal(("E_WIN", false, (CampaignSaveKind?)null), (report.EventId, report.EventOpened, report.Save));
        Assert.Single(result.Events);
    }

    // ---- the audit's findings ----

    [Fact]
    public void TheReportCarriesTheManaOptionAndWhetherTheLootPageShowsItsSellAndTransferButtons()
    {
        // The craft is on the ground and came home; the mana feature is the mod's option (the lost craft's report is BattleDebriefingFinishTests').
        var plain = Open();
        Win(plain);
        var report = Report(plain.Campaign.Execute(new FinishBattle()));
        Assert.False(report.ManaEnabled);
        Assert.True(report.SellShown);

        var home = Open(more: "\nmana:\n  enabled: true\n", adjust: OnTheCraft());
        Win(home);
        report = Report(home.Campaign.Execute(new FinishBattle()));
        Assert.True(report.ManaEnabled);
        Assert.True(report.SellShown);
    }

    [Fact]
    public void ABattleVideoWithBothFlagsWinsAsTheReferencesElseIfDoesWhileTheOtherSitesLose()
    {
        const string Both = Videos + "  - type: bothVideo\n    winGame: true\n    loseGame: true\n";
        var arena = Open(Deployment("BOTH_END", "    winCutscene: bothVideo\n"), "BOTH_END", Both);
        Win(arena);
        Assert.Equal(new CampaignEnded(1) { Cutscene = "bothVideo" }, Assert.Single(arena.Campaign.Execute(new FinishBattle()).Events));
        Assert.Equal(1, arena.Campaign.Ending);
    }

    [Fact]
    public void TheExitFinishesOnlyABattleWithARecordedOutcomeAndSendsNothingToAnEndedCampaign()
    {
        // No battle outcome: nothing is sent, so a command gate of the campaign cannot turn the exit's save into a refusal.
        var none = Open();
        Assert.Null(Oxce.Gameplay.Sessions.HostSaveGuard.FinishPendingBattle(none.Campaign));
        Assert.NotNull(none.Battle);

        var ended = Open(Deployment("WIN_END", "    winCutscene: winVideo\n"), "WIN_END", Videos);
        Win(ended);
        Assert.Equal(new CampaignEnded(1) { Cutscene = "winVideo" }, Assert.Single(ended.Campaign.Execute(new FinishBattle()).Events));
        // An ended campaign refuses every command with an unclassified reason; the exit does not ask it.
        Assert.Null(Oxce.Gameplay.Sessions.HostSaveGuard.FinishPendingBattle(ended.Campaign));
        Assert.Null(ended.Campaign.QuerySaveRefusal());

        var pending = Open();
        Win(pending);
        Assert.Null(Oxce.Gameplay.Sessions.HostSaveGuard.FinishPendingBattle(pending.Campaign));
        Assert.Null(pending.Campaign.Capture().Battle);

        var refused = Open(adjust: WithOptions(static options => options with { AlternateCraftEquipmentManagement = true }, WithLayout(OnTheCraft())));
        refused.Soldier.Health -= 1;
        Win(refused);
        Assert.Contains("equipment", Oxce.Gameplay.Sessions.HostSaveGuard.FinishPendingBattle(refused.Campaign), StringComparison.Ordinal);
        Assert.NotNull(refused.Battle.PendingOutcome);
    }

    [Fact]
    public void ASummonedUnitIsNotASurvivorTheDebriefingWillCount()
    {
        var arena = Open();
        (arena.Soldier.Status, arena.Soldier.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Hostile);
        Xcom(arena, 60, 20, 20, summoned: true);
        // The StartPoint (1) and EndPoint (13) tile types of the debriefing.
        Assert.True(arena.Battle.AnySurvivorAfterDebriefing(false, 1, 13));
        Assert.False(arena.Battle.AnySurvivorAfterDebriefing(false, 1, 13, summonedRemoved: true));
    }

    [Fact]
    public void AFailureEventAfterTheLostDefenseOfTheFirstBaseIsRefusedBeforeAnyChangeAndOnlyThen()
    {
        const string Events = "\nevents:\n  - {name: E_OK, timer: 60, funds: 500}\n";
        var failing = Deployment("BASE_FAIL", "    failureEvents: {E_OK: 1}\n");
        BattleDebriefingResult Check(Action<Arena>? arrange = null, string deployments = "", int months = 0)
        {
            var arena = Open(deployments.Length == 0 ? failing : deployments, "BASE_FAIL", Events);
            arena.Campaign.BaseStates[0].InBattlescape = true;
            typeof(CampaignState).GetProperty(nameof(CampaignState.MonthsPassed))!.SetValue(arena.Campaign, months);
            arrange?.Invoke(arena);
            return new BattleDebriefingResult(arena, BattleDebriefing.Refusal(arena.Campaign, arena.Battle));
        }

        var lost = Check(static arena => arena.Battle.AbortMission());
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, lost.Refusal!.Code);
        Assert.Contains("first base", lost.Refusal.Text, StringComparison.Ordinal);
        // No change was made and the stream is as it was.
        Assert.NotNull(lost.Arena.Battle);
        // The defense is won (a survivor, not aborted), the deployment has no failure event, or the first month has not passed: the event meets a base.
        Assert.DoesNotContain("first base", Check().Refusal?.Text ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("first base", Check(static arena => arena.Battle.AbortMission(), Deployment("BASE_FAIL", "    successEvents: {E_OK: 1}\n")).Refusal?.Text ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("first base", Check(static arena => arena.Battle.AbortMission(), months: -1).Refusal?.Text ?? "", StringComparison.Ordinal);
    }

    private sealed record BattleDebriefingResult(Arena Arena, CampaignReason? Refusal);

    [Fact]
    public void TheEquipmentRefusalNeedsALayoutTheMissionsBaseAndTheFirstMonth()
    {
        var option = WithOptions(static options => options with { AlternateCraftEquipmentManagement = true }, WithLayout(OnTheCraft()));
        var withLayout = Open(adjust: option);
        // A soldier who fought unhurt is not wounded when the debriefing ends: nothing moves off his craft.
        Assert.Null(BattleDebriefing.Refusal(withLayout.Campaign, withLayout.Battle));
        withLayout.Soldier.Health -= 1;
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, BattleDebriefing.Refusal(withLayout.Campaign, withLayout.Battle)!.Code);
        // The mana he lost counts as well (his wounds come from mana missing over the threshold too).
        var spent = Open(adjust: option);
        Assert.Null(BattleDebriefing.Refusal(spent.Campaign, spent.Battle));
        spent.Soldier.Stats = spent.Soldier.Stats with { Mana = 20 };
        spent.Soldier.Mana = 19;
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, BattleDebriefing.Refusal(spent.Campaign, spent.Battle)!.Code);
        // One who was wounded before the battle leaves the craft too, whether or not he fought.
        var wounded = Open(adjust: snapshot => option(snapshot) with { Bases = [.. option(snapshot).Bases.Select(static owner => owner with { Soldiers = [.. owner.Soldiers.Select(static soldier => soldier with { Personal = soldier.Personal! with { Recovery = 5 } })] })] });
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, BattleDebriefing.Refusal(wounded.Campaign, wounded.Battle)!.Code);
        // No layout: the move takes nothing.
        var bare = Open(adjust: WithOptions(static options => options with { AlternateCraftEquipmentManagement = true }, OnTheCraft()));
        Assert.Null(BattleDebriefing.Refusal(bare.Campaign, bare.Battle));
        // Before the first month btnOkClick moves nobody.
        var early = Open(adjust: option);
        typeof(CampaignState).GetProperty(nameof(CampaignState.MonthsPassed))!.SetValue(early.Campaign, -1);
        Assert.Null(BattleDebriefing.Refusal(early.Campaign, early.Battle));
    }

    [Fact]
    public void AnEventIsNotTriedBeforeTheFirstMonthNorWhenItsWeightIsZero()
    {
        const string Events = "\nevents:\n  - {name: E_BAD, timer: 60, regionList: [STR_NULL], city: true}\n  - {name: E_OK, timer: 60, funds: 500}\n";
        var deployments = Deployment("EVENT_BAD", "    successEvents: {E_BAD: 1, E_OK: 1}\n");
        var early = Open(deployments, "EVENT_BAD", Events);
        typeof(CampaignState).GetProperty(nameof(CampaignState.MonthsPassed))!.SetValue(early.Campaign, -1);
        Win(early);
        Assert.Null(BattleDebriefing.Refusal(early.Campaign, early.Battle));
        var live = Open(deployments, "EVENT_BAD", Events);
        Win(live);
        Assert.Contains("E_BAD", BattleDebriefing.Refusal(live.Campaign, live.Battle)!.Text, StringComparison.Ordinal);
        var zero = Open(Deployment("EVENT_BAD", "    successEvents: {E_BAD: 0, E_OK: 1}\n"), "EVENT_BAD", Events);
        Win(zero);
        Assert.Null(BattleDebriefing.Refusal(zero.Campaign, zero.Battle));
    }

    [Fact]
    public void TheContainmentRefreshKeepsAnOverfullStateOnlyWhenTheLimitsAreEnforcedAndTheBaseHoldsMoreThanThePrison()
    {
        const string Prison = "\nfacilities:\n  - type: PRISON\n    mapName: LOGISTICS\n    aliens: 2\n";
        Func<string, string> items = static rules => rules.Replace("  - type: VEHICLE_B\n    fixedWeapon: true\n", "  - type: VEHICLE_B\n    fixedWeapon: true\n  - type: ALIEN\n    liveAlien: true\n    prisonType: 0\n", StringComparison.Ordinal);
        int Refreshed(bool enforced, bool prison, int held, int state)
        {
            var arena = Landed(rules: rules => items(rules) + Prison, adjust: WithOptions(options => options with { StorageLimitsEnforced = enforced }));
            var owner = arena.Campaign.BaseStates[0];
            if (prison) owner.Facilities.Add(new CampaignState.FacilityState(arena.Rules.Facilities.GetRequired("PRISON"), 0, 0, 0, 0, false, false, false));
            if (held > 0) owner.Items[arena.Rules.Items.GetRequired("ALIEN")] = held;
            var states = new Dictionary<int, int> { [0] = state, [1] = 1 };
            BattleFinish.RefreshContainment(arena.Campaign, owner, states);
            Assert.Equal(1, states[1]);
            return states[0];
        }

        // Room in the prison: back to 0 whether or not limits are enforced.
        Assert.Equal(0, Refreshed(enforced: true, prison: true, held: 1, state: 2));
        // More aliens than the prison holds: with limits enforced the state stays 2, without them it is refreshed to 0.
        Assert.Equal(2, Refreshed(enforced: true, prison: true, held: 3, state: 2));
        Assert.Equal(0, Refreshed(enforced: false, prison: true, held: 3, state: 2));
        // No prison but nobody held: nothing to be overfull with. No prison and one held: still overfull.
        Assert.Equal(0, Refreshed(enforced: true, prison: false, held: 0, state: 2));
        Assert.Equal(2, Refreshed(enforced: true, prison: false, held: 1, state: 2));
        // A state that is not 2 (no containment anywhere) is not touched.
        Assert.Equal(1, Refreshed(enforced: true, prison: true, held: 1, state: 1));
    }

    [Fact]
    public void TheReportHoldsTheRecoveredItemsPageAndWhetherTheStoresAreOverfull()
    {
        static string Big(string rules) => rules.Replace("  - type: VEHICLE_B\n    fixedWeapon: true\n", "  - type: VEHICLE_B\n    fixedWeapon: true\n  - type: BIGITEM\n    size: 5\n", StringComparison.Ordinal);
        var arena = Landed(rules: rules => Big(rules) + "\n" + Soldiers, adjust: static snapshot => snapshot with
        {
            Options = snapshot.Options with { StorageLimitsEnforced = true },
            Bases = [snapshot.Bases[0] with { Items = new Dictionary<string, int>(snapshot.Bases[0].Items) { ["BIGITEM"] = 100000 } }, .. snapshot.Bases.Skip(1)],
        });
        Win(arena);
        var before = arena.Campaign.Capture().Bases[0].Items;
        var report = Report(arena.Campaign.Execute(new FinishBattle()));
        var after = arena.Campaign.Capture().Bases[0].Items;
        var gained = after.Where(pair => pair.Value > before.GetValueOrDefault(pair.Key)).ToDictionary(static pair => pair.Key, pair => pair.Value - before.GetValueOrDefault(pair.Key));
        Assert.NotEmpty(gained);
        Assert.Equal(gained.OrderBy(static pair => pair.Key, StringComparer.Ordinal), report.RecoveredItems.ToDictionary(static item => item.Item, static item => item.Quantity).OrderBy(static pair => pair.Key, StringComparer.Ordinal));
        Assert.DoesNotContain(report.RecoveredItems, static item => item.Item == "BIGITEM");
        Assert.True(report.StoresOverfull);

        var roomy = Open();
        Win(roomy);
        Assert.False(Report(roomy.Campaign.Execute(new FinishBattle())).StoresOverfull);
    }

    [Fact]
    public void TheReportListsTheMissingItemsWithTheCraftsCustomName()
    {
        var arena = Open(adjust: static snapshot => snapshot.WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with { Name = "Eagle One", Items = new Dictionary<string, int> { ["GUN"] = 200 } },
        }));
        Win(arena);
        var missing = Assert.Single(Report(arena.Campaign.Execute(new FinishBattle())).MissingItems, static item => item.Item == "GUN");
        Assert.Equal(("SHIP", "Eagle One"), (missing.CraftType, missing.CraftName));
    }

    private static CampaignState.BaseState WithWoundedCrewOnACraft(Arena arena)
    {
        var first = arena.Campaign.BaseStates[0];
        var second = new CampaignState.BaseState(9, "BASE_B", 0, 0, [], [], [], [], 0, 0);
        second.Soldiers.Add(first.Soldiers[0] with { Id = 900, Personal = first.Soldiers[0].Personal! with { Recovery = 5, CraftType = "SHIP", CraftId = 77 } });
        arena.Campaign.BaseStates.Add(second);
        return second;
    }

    [Fact]
    public void OnlyTheDebriefingsBaseLosesItsWoundedFromTheirCraftsAndALostBaseLosesNone()
    {
        var arena = Open(adjust: OnTheCraft());
        Win(arena);
        arena.Soldier.Health = 5;
        var second = WithWoundedCrewOnACraft(arena);
        Assert.IsType<MissionDebriefed>(arena.Campaign.Execute(new FinishBattle()).Events[0]);
        Assert.Equal("", arena.Campaign.BaseStates[0].Soldiers[0].Personal!.CraftType);
        Assert.Equal(("SHIP", 77), (second.Soldiers[0].Personal!.CraftType, second.Soldiers[0].Personal!.CraftId));

        // A defense that is lost removes the base: the wounded of another base are left alone and the base's own are gone with it.
        var lost = Open(adjust: OnTheCraft());
        lost.Campaign.BaseStates[0].InBattlescape = true;
        Assert.IsType<BattleOutcomePending>(Assert.Single(lost.Campaign.Execute(new AbortMission(lost.Soldier.Id)).Events));
        var other = WithWoundedCrewOnACraft(lost);
        var report = Report(lost.Campaign.Execute(new FinishBattle()));
        Assert.True(report.DestroyBase);
        Assert.Empty(report.PromotedSoldiers!);
        Assert.Equal(("SHIP", 77), (other.Soldiers[0].Personal!.CraftType, other.Soldiers[0].Personal!.CraftId));
        Assert.DoesNotContain(lost.Campaign.BaseStates, static owner => owner.Id != 9 && owner.InBattlescape);
    }

    [Fact]
    public void ASaveAfterTheDebriefingReloadsAndAdvancesLikeTheCampaignThatWasNeverSaved()
    {
        var control = Open(adjust: OnTheCraft());
        Win(control);
        control.Soldier.Health = 5;
        Assert.IsType<MissionDebriefed>(control.Campaign.Execute(new FinishBattle()).Events[0]);
        Assert.Null(control.Campaign.QuerySaveRefusal());

        var restored = CampaignState.Restore(control.Campaign.Capture(), control.Campaign.Content, new SplitMix64RandomSource(3), BattleStartTests.TerrainFiles(WithAreas));
        Assert.Equivalent(control.Campaign.Capture(), restored.Capture(), strict: true);
        Assert.Null(restored.Capture().Battle);
        // The lists that only grow come back in the order they were written (Equivalent does not tell an order apart).
        var written = control.Campaign.Capture();
        var read = restored.Capture();
        Assert.Equal(written.MissionStatistics.Select(static entry => entry.Id), read.MissionStatistics.Select(static entry => entry.Id));
        Assert.Equal(written.DeadSoldiers.Select(static dead => dead.Soldier.Id), read.DeadSoldiers.Select(static dead => dead.Soldier.Id));
        Assert.Equal(written.Bases.Select(static owner => owner.Soldiers.Select(static soldier => soldier.Id).ToArray()), read.Bases.Select(static owner => owner.Soldiers.Select(static soldier => soldier.Id).ToArray()));
        var diaries = written.Bases.SelectMany(static owner => owner.Soldiers).Select(static soldier => soldier.Personal!.Diary).ToArray();
        Assert.Contains(diaries, static diary => diary.MissionIds.Count != 0);
        Assert.Equal(diaries.Select(static diary => diary.MissionIds.ToArray()), read.Bases.SelectMany(static owner => owner.Soldiers).Select(static soldier => soldier.Personal!.Diary.MissionIds.ToArray()));
        Assert.Equal(diaries.Select(static diary => diary.Kills.ToArray()), read.Bases.SelectMany(static owner => owner.Soldiers).Select(static soldier => soldier.Personal!.Diary.Kills.ToArray()));
        StrategicWorldTestSupport.AssertContinuesLike(control.Campaign, restored, 1);
    }
}
