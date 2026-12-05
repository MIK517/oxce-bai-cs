using System.Diagnostics;
using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleNextStageTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S11: a mission of two stages played end to end (the plan's Cydonia chain on the public test rules): the first stage aborted with a soldier in the exit, <see cref="FinishBattle"/> entering
/// the second stage, the stage saved in a turn and reloaded alike, the last stage won and its debriefing recovering the first stage's carried, guaranteed and conditional items, and the last stage's
/// win ending the campaign when its deployment's cutscene wins the game. The cost of the stage's generation (made twice, as a trial and then for real) is recorded in the performance baselines.
/// </summary>
public sealed class BattleMultiStageAcceptanceTests
{
    private const string Body = "    width: 20\n    length: 20\n    height: 2\n    terrains: [TEST_TERRAIN]\n    script: BASIC\n    race: RACE_TEST\n";

    private const string Data = "    data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}]\n";

    private const string Soldiers = "soldiers:\n  - type: RECRUIT\n    statCaps: {tu: 60, health: 40, strength: 40, stamina: 40, bravery: 100, reactions: 100, firing: 100, throwing: 100, melee: 100, psiSkill: 100, psiStrength: 100, mana: 100}\n";

    private static Arena TwoStages(string lastStage = "", string cutscenes = "", Func<CampaignSnapshot, CampaignSnapshot>? adjust = null) =>
        Areas("MULTI", extraDeployments: $"  - type: MULTI\n    nextStage: LAST\n{Body}{Data}  - type: LAST\n{Body}{lastStage}{Data}",
            rules: rules => rules + "\n" + Soldiers + cutscenes, adjust: adjust);

    private static BattleState Live(Arena arena) => arena.Campaign.GetQuery<IBattleQuery>() is CampaignBattles battles ? battles.Battle! : throw new InvalidOperationException();

    private static int Stored(Arena arena, string item) => arena.Campaign.Capture().Bases[0].Items.GetValueOrDefault(item);

    /// <summary>The soldier in the exit and an item on the entrance, the exit and the field; the alien lives, so the items go by their tile.</summary>
    private static (BattleItem Entrance, BattleItem Exit, BattleItem Field) AbortFromTheExit(Arena arena)
    {
        arena.Battle.SetTile(arena.Soldier, At(12, 12));
        var items = (Floor(arena, 14, 14), Floor(arena, 12, 13), Floor(arena, 3, 3));
        Assert.IsType<BattleOutcomePending>(Assert.Single(arena.Campaign.Execute(new AbortMission(arena.Soldier.Id)).Events));
        return items;
    }

    private static void PlayFirstTurn(Arena arena)
    {
        Assert.DoesNotContain(arena.Campaign.Execute(new ConfirmBriefing()).Events, static raised => raised is CampaignActionBlocked);
        Assert.DoesNotContain(arena.Campaign.Execute(new StartFirstTurn()).Events, static raised => raised is CampaignActionBlocked);
        Assert.Equal((BattlePhase.InProgress, 1), (Live(arena).Phase, Live(arena).Turn));
    }

    /// <summary>The stage's aliens die and the soldier ends the turn, which records the win.</summary>
    private static void WinTheStage(Arena arena)
    {
        var battle = Live(arena);
        foreach (var unit in battle.Units.Where(static unit => unit.Faction == BattleFaction.Hostile && !unit.IsOut))
            (unit.Status, unit.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Player);
        var soldier = battle.Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut);
        Assert.DoesNotContain(arena.Campaign.Execute(new EndTurn(soldier.Id)).Events, static raised => raised is CampaignActionBlocked);
        Assert.NotNull(battle.PendingOutcome);
    }

    /// <summary>
    /// The two stages played from the abort in the first stage's exit to the last stage's end (a win, or an abort): the guns the last debriefing added to the stores and listed, with or without
    /// the three items on the first stage's floor, so that a control shows what the last stage alone recovers.
    /// </summary>
    private static (int Stored, int Listed, MissionDebriefReport Report) Chain(bool items, bool abortLast)
    {
        var arena = TwoStages();
        if (items) AbortFromTheExit(arena);
        else
        {
            arena.Battle.SetTile(arena.Soldier, At(12, 12));
            Assert.IsType<BattleOutcomePending>(Assert.Single(arena.Campaign.Execute(new AbortMission(arena.Soldier.Id)).Events));
        }
        Assert.IsType<BattleStarted>(Assert.Single(arena.Campaign.Execute(new FinishBattle()).Events));
        PlayFirstTurn(arena);
        var before = Stored(arena, "GUN");
        if (abortLast) Assert.IsType<BattleOutcomePending>(Assert.Single(arena.Campaign.Execute(new AbortMission(Live(arena).Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut).Id)).Events));
        else WinTheStage(arena);
        var report = Assert.Single(arena.Campaign.Execute(new FinishBattle()).Events.OfType<MissionDebriefed>()).Report;
        return (Stored(arena, "GUN") - before, report.RecoveredItems.Where(static item => item.Item == "GUN").Sum(static item => item.Quantity), report);
    }

    [Fact]
    public void TheLastDebriefingRecoversTheEarlierStagesItemsByTheirKindAWinTakingThemAllAndAnAbortWithNobodyInTheExitNone()
    {
        var won = Chain(items: true, abortLast: false);
        var wonControl = Chain(items: false, abortLast: false);
        Assert.True(won.Report.Success);
        // The entrance's item (guaranteed), the field's (conditional: the battle is won) and the exit's, carried on to this stage's craft tile.
        Assert.Equal((3, 3), (won.Stored - wonControl.Stored, won.Listed - wonControl.Listed));

        var aborted = Chain(items: true, abortLast: true);
        var abortedControl = Chain(items: false, abortLast: true);
        Assert.True(aborted.Report.Aborted);
        // An abort with nobody in the last stage's exit recovers nothing at all, the earlier stage's guaranteed item included (nobody survived).
        Assert.Equal((0, 0), (aborted.Stored - abortedControl.Stored, aborted.Listed - abortedControl.Listed));
    }

    [Fact]
    public void AnAbortInTheFirstStageEntersTheSecondWithTheSoldiersInTheExitAndTheItemsCarriedGuaranteedAndConditionalAreRecoveredByTheLastDebriefing()
    {
        var arena = TwoStages();
        var (entrance, exit, field) = AbortFromTheExit(arena);
        var before = Stored(arena, "GUN");
        var soldierId = arena.Soldier.Id;

        // The first stage's abort goes through FinishBattle into the second stage's briefing; the campaign keeps the battle and the debriefing waits.
        var entered = Assert.IsType<BattleStarted>(Assert.Single(arena.Campaign.Execute(new FinishBattle()).Events));
        Assert.Equal(("LAST", "LAST"), (entered.MissionType, entered.DeploymentId));
        var second = Live(arena);
        Assert.Equal((BattlePhase.Briefing, 0), (second.Phase, second.Turn));
        Assert.NotNull(second.UnitById(soldierId)!.Position);
        // The soldier in the exit went on (the alien is out of the new stage), and the exit's item lies on the craft tile; the entrance's item is guaranteed and the field's conditional.
        Assert.Equal(second.CraftInventoryTile, second.FindItem(exit.Id)!.Tile);
        Assert.Equal([entrance.Id], second.GuaranteedRecoveredItems.Select(static item => item.Id));
        Assert.Contains(field.Id, second.ConditionalRecoveredItems.Select(static item => item.Id));
        Assert.Equal(before, Stored(arena, "GUN"));

        PlayFirstTurn(arena);
        WinTheStage(arena);
        var report = Assert.Single(arena.Campaign.Execute(new FinishBattle()).Events.OfType<MissionDebriefed>()).Report;

        Assert.True(report.Success);
        Assert.True(Stored(arena, "GUN") > before);
        Assert.Null(arena.Campaign.Capture().Battle);
        // The campaign validates, saves and advances like one that was never saved.
        var restored = CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new SplitMix64RandomSource(3), BattleStartTests.TerrainFiles(WithAreas));
        Assert.Equivalent(arena.Campaign.Capture(), restored.Capture(), strict: true);
        StrategicWorldTestSupport.AssertContinuesLike(arena.Campaign, restored, 1);
    }

    /// <summary>
    /// <c>Assert.Equivalent</c> ignores list order, which the reference defines on both sides: a save writes the live order and the load sorts each item list by ID (<c>SavedBattleGame.cpp:386-397</c>).
    /// The reloaded lists hold the live lists' items sorted by ID, in that order.
    /// </summary>
    internal static void AssertItemListsAreTheLiveOnesSortedById(BattleSnapshot live, BattleSnapshot reloaded)
    {
        static int[] Ids(IEnumerable<BattleItemSnapshot> items) => [.. items.Select(static item => item.Id)];
        Assert.Equal(Ids(live.Items).Order(), Ids(reloaded.Items));
        Assert.Equal(Ids(live.RecoverConditional).Order(), Ids(reloaded.RecoverConditional));
        Assert.Equal(Ids(live.RecoverGuaranteed).Order(), Ids(reloaded.RecoverGuaranteed));
    }

    [Fact]
    public void TheSecondStageSavedInItsFirstTurnReloadsAndPlaysTheNextTurnAlike()
    {
        var arena = TwoStages();
        AbortFromTheExit(arena);
        Assert.IsType<BattleStarted>(Assert.Single(arena.Campaign.Execute(new FinishBattle()).Events));
        PlayFirstTurn(arena);

        var snapshot = arena.Campaign.Capture();
        var restored = CampaignState.Restore(snapshot, arena.Campaign.Content, new SplitMix64RandomSource(3), BattleStartTests.TerrainFiles(WithAreas));
        var live = Live(arena);
        var reloaded = (CampaignBattles)restored.GetQuery<IBattleQuery>()!;
        Assert.Equivalent(BattleSaveUnitTests.SightFree(BattleSaveUnitTests.Loaded(snapshot.Battle!)), BattleSaveUnitTests.SightFree(restored.Capture().Battle!), strict: true);
        AssertItemListsAreTheLiveOnesSortedById(snapshot.Battle!, restored.Capture().Battle!);
        Assert.Equal((live.Phase, live.Turn, live.Side), (reloaded.Battle!.Phase, reloaded.Battle.Turn, reloaded.Battle.Side));

        // Both play the same turn: the soldier ends it, the aliens play, and the same events follow.
        var soldier = live.Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut);
        var liveEvents = arena.Campaign.Execute(new EndTurn(soldier.Id)).Events;
        var reloadedEvents = restored.Execute(new EndTurn(soldier.Id)).Events;
        Assert.Equal(liveEvents.Select(static raised => raised.GetType()), reloadedEvents.Select(static raised => raised.GetType()));
        Assert.Equal((live.Phase, live.Turn, live.Side), (reloaded.Battle.Phase, reloaded.Battle.Turn, reloaded.Battle.Side));
        // The stage's save holds the stage: after the turn the two battles are the same (the units, items, tiles and the generation's memory).
        Assert.Equivalent(BattleSaveUnitTests.SightFree(arena.Campaign.Capture().Battle!), BattleSaveUnitTests.SightFree(restored.Capture().Battle!), strict: true);
    }

    [Fact]
    public void ALastStageWhoseCutsceneWinsTheGameEndsTheCampaignWithNoDebriefing()
    {
        var arena = TwoStages(lastStage: "    winCutscene: winVideo\n", cutscenes: BattleFinishTests.Videos);
        AbortFromTheExit(arena);
        Assert.IsType<BattleStarted>(Assert.Single(arena.Campaign.Execute(new FinishBattle()).Events));
        PlayFirstTurn(arena);
        WinTheStage(arena);

        var events = arena.Campaign.Execute(new FinishBattle()).Events;
        // The winning end (GameEnding END_WIN), not a lost one.
        Assert.Equal(1, Assert.Single(events.OfType<CampaignEnded>()).Ending);
        Assert.DoesNotContain(events, static raised => raised is MissionDebriefed);
        Assert.Null(arena.Campaign.Capture().Battle);
    }

    [Fact]
    public void TheStageIsMadeAsATrialAndForRealWithTheSameStreamAndItsCostIsRecorded()
    {
        // The stage is generated twice: a trial copy first (the refusal), then again for real. Both draw the same stream, so the adopted stage equals the trial's; the timings go to the baselines.
        var arena = TwoStages();
        AbortFromTheExit(arena);
        var stream = arena.Campaign.Random.State;
        var watch = Stopwatch.StartNew();
        var (_, trial) = Run(arena, aborted: true, stage: "LAST");
        var trialMicroseconds = watch.Elapsed.TotalMicroseconds;
        var afterTrial = arena.Campaign.Random.State;
        arena.Campaign.Random.Restore(stream);
        watch.Restart();
        Assert.IsType<BattleStarted>(Assert.Single(arena.Campaign.Execute(new FinishBattle()).Events));
        var finishMicroseconds = watch.Elapsed.TotalMicroseconds;
        Assert.Equal(afterTrial, arena.Campaign.Random.State);
        Assert.Equal("LAST", trial.DeploymentId);
        BattleAcceptanceFinish.RecordStage("public test rules (20x20x2)", trialMicroseconds, finishMicroseconds);
    }
}
