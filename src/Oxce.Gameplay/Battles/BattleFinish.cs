using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// <c>FinishBattle</c> (Phase 7 branch 7 S7): the end of the battle whose outcome is recorded, in the reference's order. <c>BattlescapeState::finishBattle</c> (the borrowed equipment, the summoned VIPs, the
/// next stage or the cutscene), then <c>DebriefingState</c> (<c>prepareDebriefing</c>, <c>init</c>'s statistics) and <c>btnOkClick</c>'s rules (the event, the wounded leaving their craft, the containment states,
/// the autosave request). The aliens' crash (the briefing's end) never ran <c>finishBattle</c>, so it runs the debriefing alone. A cutscene that wins or loses the game ends the campaign with no debriefing
/// (<c>CutsceneState::init</c> replaces the screens with the statistics). The caller deletes the battle afterwards (<c>setBattleGame(0)</c>).
/// </summary>
internal static class BattleFinish
{
    /// <summary><c>finishBattle</c>'s deployment: the mission type's, else the one of the UFO in the battlescape (the custom mission's name for a fake underwater UFO).</summary>
    private static RuntimeAlienDeploymentRule? FinishDeployment(CampaignState campaign, BattleState battle)
    {
        var rules = campaign.Content.RuntimeRules;
        if (battle.MissionType.Length != 0 && rules.AlienDeployments.TryGet(battle.MissionType, out var found)) return rules.AlienDeployments[found].Value;
        var ufo = campaign.Handlers.Operation<ICampaignDeploymentHandOver>().UfoInBattlescape;
        if (ufo.Length == 0) return null;
        var name = battle.AlienCustomMission.Length != 0 ? battle.AlienCustomMission : ufo;
        return rules.AlienDeployments.TryGet(name, out var byUfo) ? rules.AlienDeployments[byUfo].Value : null;
    }

    /// <summary>The cutscene <c>finishBattle</c> chooses: the abort's, the lose cutscene when no unit counts as in the exit, else the win cutscene; "" for none.</summary>
    private static string CutsceneOf(RuntimeAlienDeploymentRule? deployment, BattleOutcome outcome) =>
        deployment is null ? "" : outcome.FinishAbort ? deployment.Debriefing.AbortCutscene : outcome.Count == 0 ? deployment.Debriefing.LoseCutscene : deployment.Debriefing.WinCutscene;

    /// <summary>The next stage <c>finishBattle</c> enters: the deployment names one and a unit counts as in the exit (or every alien is dead); null for the debriefing.</summary>
    private static string? NextStageOf(RuntimeAlienDeploymentRule? deployment, BattleOutcome outcome) =>
        deployment is not null && deployment.Debriefing.NextStage.Id.Length != 0 && outcome.Count != 0 ? deployment.Debriefing.NextStage.Id : null;

    /// <summary>
    /// What stops <see cref="Run"/> before it changes anything: the next stage the mission enters (<see cref="BattleNextStage.Trial"/>: what the reference throws on), and, unless a cutscene ends
    /// the campaign instead, what the debriefing cannot run (<see cref="BattleDebriefing.Refusal"/>). Null when it can run.
    /// </summary>
    internal static CampaignReason? Refusal(CampaignState campaign, BattleState battle, BattleOutcome outcome)
    {
        if (outcome.Crash) return BattleDebriefing.Refusal(campaign, battle);
        var deployment = FinishDeployment(campaign, battle);
        if (NextStageOf(deployment, outcome) is { } next) return BattleNextStage.Trial(campaign, battle, next);
        return EndingVideo(campaign, deployment, outcome) is not null ? null : BattleDebriefing.Refusal(campaign, battle, summonedRemoved: true);  // finishBattle removes the summoned X-COM units before the debriefing counts the survivors.
    }

    /// <summary>The video that wins or loses the game, when the cutscene <c>finishBattle</c> chooses is one; null otherwise.</summary>
    private static (string Name, RuntimeCutscene Video)? EndingVideo(CampaignState campaign, RuntimeAlienDeploymentRule? deployment, BattleOutcome outcome)
    {
        var cutscene = CutsceneOf(deployment, outcome);
        return cutscene.Length != 0 && campaign.Content.RuntimeRules.Campaign.Cutscenes.TryGetValue(cutscene, out var video) && (video.WinGame || video.LoseGame) ? (cutscene, video) : null;
    }

    /// <summary>
    /// Runs the end of the battle on the campaign, after <see cref="Refusal"/> found nothing: nothing in it refuses. The events are the report, or the ending, or the start of the next stage,
    /// which is <paramref name="next"/> (the battle that goes on in the briefing, with the soldiers' new armor applied to the campaign); null when the battle is over.
    /// </summary>
    internal static List<ICampaignEvent> Run(CampaignState campaign, BattleState battle, BattleOutcome outcome, out BattleState? next)
    {
        List<ICampaignEvent> events = [];
        var cutscene = "";
        next = null;
        if (!outcome.Crash)
        {
            var deployment = FinishDeployment(campaign, battle);
            if (NextStageOf(deployment, outcome) is { } stage)
            {
                next = StartNextStage(campaign, battle, stage);
                return [new BattleStarted(next.MissionType, next.DeploymentId)];
            }
            cutscene = CutsceneOf(deployment, outcome);
            if (EndingVideo(campaign, deployment, outcome) is { } ending)
            {
                // CutsceneState::init replaces the screens with the statistics: no debriefing, and the battle is dropped by the caller.
                // The order is the port's: the reference's save runs before the cutscene plays (the SaveGameState is pushed above it), which is presentation only.
                if (campaign.EndByBattleVideo(ending.Video) is { } ended) events.Add(ended with { Cutscene = ending.Name });
                if (campaign.Identity.Ironman) events.Add(new CampaignSaveRequested(CampaignSaveKind.Ironman));
                return events;
            }
            battle.FinishBattleUnits();
        }
        var debriefing = BattleDebriefing.PrepareToUnits(campaign, battle);
        debriefing.ProcessUnits();
        debriefing.ProcessAfterUnits();
        debriefing.ProcessStatistics();
        List<ICampaignEvent> opened = [];
        events.Add(new MissionDebriefed(Report(campaign, debriefing, cutscene, opened)));
        // The event window opens after the report (it is pushed above the debriefing).
        events.AddRange(opened);
        return events;
    }

    /// <summary>
    /// <c>finishBattle</c>'s next stage: the stage made on a copy, whose soldiers' armor changes are applied to the campaign (the soldier wears it, remembering the armor it wore as
    /// <c>transformedArmor</c> only if none is remembered yet), and the copy waiting in the briefing (<c>BriefingState(0, 0)</c>: no craft or base, so the lines the first briefing set stay).
    /// </summary>
    private static BattleState StartNextStage(CampaignState campaign, BattleState battle, string nextStage)
    {
        var stage = BattleNextStage.Adopt(campaign, battle, nextStage);
        foreach (var (soldierId, change) in stage.SoldierArmors)
            campaign.ChangeSoldier(soldierId, personal => personal with
            {
                Armor = change.Armor,
                TransformedArmor = personal.TransformedArmor.Length != 0 ? personal.TransformedArmor : personal.Armor,
            });
        stage.Phase = BattlePhase.Briefing;
        stage.BriefingFromCraft = battle.BriefingFromCraft;
        stage.BriefingBaseId = battle.BriefingBaseId;
        stage.TargetName = battle.TargetName;
        stage.CraftOrBaseName = battle.CraftOrBaseName;
        stage.BriefingOpened = true;
        // What the units raised along the way (the dropped equipment) is not for the screens.
        stage.Events.Clear();
        return stage;
    }

    /// <summary>
    /// <c>btnOkClick</c>'s refresh of the containment states (<c>DebriefingState.cpp:931-948</c>): a state of 2 (overfull) goes back to 0 when the base now has room (the prison holds the aliens, or none
    /// is held). The port runs it at once, as nothing is sold from the debriefing before it.
    /// </summary>
    internal static void RefreshContainment(CampaignState campaign, CampaignState.BaseState owner, Dictionary<int, int> containment)
    {
        var limits = campaign.Options.StorageLimitsEnforced ? 1 : 0;
        foreach (var (type, state) in containment.ToArray())
        {
            if (state != 2) continue;
            var available = campaign.ContainmentAvailable(owner, type);
            var used = campaign.ContainmentUsed(owner, type);
            if (available > 0 && available - used * limits >= 0 || used == 0) containment[type] = 0;
        }
    }

    /// <summary><c>DebriefingState::btnOkClick</c>'s rules and the report of the screens, in the reference's order.</summary>
    private static MissionDebriefReport Report(CampaignState campaign, BattleDebriefing debriefing, string cutscene, List<ICampaignEvent> opened)
    {
        // Before the first month, the debriefing goes back to the main menu and none of the rules below run.
        var live = campaign.MonthsPassed != -1;
        // DebriefingState::init's third page is fixed before the OK click changes anything.
        var recovered = debriefing.RecoveredStorageItems();
        var storesOverfull = false;
        var containment = debriefing.ContainmentStates.ToDictionary(static pair => pair.Key, static pair => pair.Value);
        var site = debriefing.Site;
        CampaignSaveKind? save = null;
        var eventOpened = false;
        if (live)
        {
            save = campaign.Identity.Ironman ? CampaignSaveKind.Ironman : campaign.Options.Autosave ? CampaignSaveKind.Autosave : null;
            if (debriefing.EventToSpawn.Length != 0)
            {
                eventOpened = campaign.SpawnInstantEvent(debriefing.EventToSpawn, opened);
            }
            if (!debriefing.DestroyBase && campaign.BaseById(site.BaseId) is { } owner)
            {
                campaign.RemoveWoundedFromCrafts(owner);
                RefreshContainment(campaign, owner, containment);
                // A prison type still overfull is the decision that holds time and saves until the aliens fit (S10a).
                campaign.RaiseContainmentDecisions(owner, containment);
                // The stores' window: the event may have added items.
                storesOverfull = campaign.Options.StorageLimitsEnforced && campaign.StoresOverfull(owner, 0);
            }
        }
        return new MissionDebriefReport(
            debriefing.Title, debriefing.Success, debriefing.Aborted, debriefing.Rating, debriefing.Total, debriefing.PositiveScore,
            [.. debriefing.Stats.Where(static stat => stat.Quantity != 0).Select(static stat => new ReportRow(stat.Item, stat.Quantity, stat.Score, stat.Recovery))],
            debriefing.RecoveryHeading, ReportOf(debriefing.MissionEntry!), debriefing.LostCraft, debriefing.BaseLost, debriefing.DestroyBase, site.BaseId,
            [.. debriefing.SoldiersCommended], [.. debriefing.DeadSoldiersCommended], debriefing.Promotions, [.. debriefing.Promoted],
            [.. debriefing.SoldierStats.Select(static stats => new ReportSoldierGrowth(stats.Name, new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(stats.Growth.ToDictionary())))],
            new System.Collections.ObjectModel.ReadOnlyDictionary<int, int>(containment),
            [.. debriefing.MissingItems.Select(static item => new ReportMissingItem(item.Item, item.Quantity, item.CraftType, item.CraftId, item.CraftName))],
            cutscene, debriefing.EventToSpawn, eventOpened, save, recovered, storesOverfull, debriefing.ManaEnabled, debriefing.SellShown,
            debriefing.DestroyBase ? [] : CampaignBattles.PromotionRows(campaign, debriefing.Promoted), campaign.BaseStates.Count > 1);
    }

    private static ReportMission ReportOf(MissionStatisticSnapshot entry) => new(entry.MarkerName, entry.Region, entry.Country, entry.Type, entry.Ufo, entry.Success, entry.Score, entry.Rating,
        entry.AlienRace, entry.Daylight, entry.ValiantCrux, entry.LootValue, entry.InjuryList);
}
