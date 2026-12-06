using System.Diagnostics;
using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.PrivateBattleGenerationTests;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S11: the acceptance of the battle's end on the private corpus, in short runs (the long ones, ten turns of every acceptance battle and four of every private save, end in the same
/// <see cref="BattleAcceptanceFinish"/> from <see cref="PrivateBattleGenerationTests"/> and <see cref="PrivateBattleSaveTests"/>). The first acceptance scenario's chain on a vanilla campaign: a landing
/// through the deployment request, the battle, <see cref="FinishBattle"/>, the statistics, diaries, research and score, to the next monthly report, saved and reloaded before the battle, in it and after
/// the debriefing. Cydonia's two stages on the corpus' own rules, with the cost of the stage's generation. Rosigma's <c>Early.sav</c> runs to its branch 8 refusal at the briefing (the first test of
/// <see cref="PrivateBattleGenerationTests"/>).
/// </summary>
public sealed class PrivateBattleOutcomeAcceptanceTests
{
    public PrivateBattleOutcomeAcceptanceTests() => CampaignWorld.ProductionWorkBounds = true;

    private static CampaignState Reloaded(LoadedFamily loaded, CampaignState campaign)
    {
        var text = OxceSaveAdapter.EmitLoadedCampaign(campaign.Capture(), Sources.TryGetValue(campaign, out var source) ? source : throw new InvalidOperationException("The campaign was not loaded by LoadSave."));
        var restored = OxceSaveAdapter.Load(text, "chain.sav", loaded.Content, new SplitMix64RandomSource(17), loaded.Options with { BattleTerrainFiles = loaded.Files }).Campaign;
        if (Sources.TryGetValue(campaign, out var from)) Sources.AddOrUpdate(restored, from);
        return restored;
    }

    /// <summary>
    /// The campaign with <c>oxceAlternateCraftEquipmentManagement</c> off: the corpus' saves have it on, and a debriefing that moves a wounded soldier off his craft with equipment reserved for him is
    /// Phase 8's (the finish is refused with <c>battle.debriefing-unsupported</c>, as the long acceptance classes record), so the chains here play the debriefing with the option off.
    /// </summary>
    private static CampaignState WithoutAlternateEquipment(LoadedFamily loaded, CampaignState campaign)
    {
        var snapshot = campaign.Capture();
        var restored = CampaignState.Restore(snapshot with { Options = snapshot.Options with { AlternateCraftEquipmentManagement = false } }, loaded.Content, new SplitMix64RandomSource(17), loaded.Files);
        if (Sources.TryGetValue(campaign, out var source)) Sources.AddOrUpdate(restored, source);
        return restored;
    }

    /// <summary>Advances a day at a time to the monthly report, answering what stops the time (a landing is declined, an interception disengaged, an event acknowledged).</summary>
    private static string RunToTheMonthlyReport(CampaignState campaign)
    {
        const int Limit = 62 * 17280;
        for (var ticks = 0; ticks < Limit;)
        {
            var result = campaign.Execute(new AdvanceCampaignTime(1440) { SelectedSpeed = CampaignTimeSpeed.OneDay });
            ticks += result.Events.OfType<CampaignTimeAdvanced>().SingleOrDefault()?.Summary.TickCount ?? 0;
            if (campaign.GetQuery<ICampaignMonthlyReportQuery>()!.QueryMonthlyReport() is not null) return "monthly report";
            if (result.Events.OfType<DeploymentRequested>().Any()) return "another deployment";
            if (result.Events.OfType<CampaignActionBlocked>().SingleOrDefault()?.Reason is not { } reason) continue;
            if (reason == CampaignState.EventWindowOpen)
                while (campaign.GetQuery<ICampaignEventWindowQuery>()!.QueryEventWindows().Count != 0) campaign.Execute(new AcknowledgeCampaignEvent());
            else if (reason == WorldCommandReasons.LandingConfirmationsOpen)
            {
                foreach (var landing in campaign.GetQuery<ICampaignLandingQuery>()!.QueryLandingConfirmations()) campaign.Execute(new AnswerLanding(landing.Confirmation, LandingAnswer.No));
            }
            else if (reason == WorldCommandReasons.InterceptionsOpen)
            {
                var interceptions = campaign.GetQuery<ICampaignInterceptionQuery>()!;
                foreach (var window in interceptions.QueryInterceptions())
                    if (window.AvailableModes.Contains(InterceptionMode.Disengage)) campaign.Execute(new SetInterceptionMode(window.Number, InterceptionMode.Disengage));
                for (var step = 0; step < 100_000 && interceptions.QueryInterceptions().Any(static window => !window.Minimized); step++) campaign.Execute(new AdvanceInterceptions());
            }
            else if (reason == WorldCommandReasons.BaseDefenseOpen) return "base defense";
            else return reason;
        }
        return "limit";
    }

    [Fact]
    public void AVanillaLandingIsPlayedAbortedAndFinishedAndTheCampaignRunsOnToTheMonthlyReportSavedAtEachStep()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        WithFamily(installation, "vanilla-ufo", loaded =>
        {
            var staged = LoadSave(loaded, "vanilla-ufo", "Begining.sav");
            var (_, request, stop) = RunToDeployment(staged, dispatch: true);
            Assert.True(request is not null, $"The farm landing stopped without a deployment request: {stop}");
            var landed = WithoutAlternateEquipment(loaded, staged);

            // Saved before the battle, with the request pending: the load holds the same request and the same campaign.
            var campaign = Reloaded(loaded, landed);
            Assert.Equivalent(request, campaign.GetQuery<ICampaignLandingQuery>()!.QueryDeploymentRequest(), strict: true);
            StrategicWorldTestSupport.AssertContinuesLike(landed, campaign, 0);

            // The battle (saved and reloaded in it by the turns' acceptance), aborted and finished; the save after the debriefing is read back there.
            var battle = Start(campaign);
            Assert.Null(AssertPlaysOrIsRefusedAtTheBriefing(loaded, campaign, battle, turns: 2));
            Assert.Null(campaign.Capture().Battle);
            var fought = campaign.Capture().MissionStatistics.Count;
            Assert.True(fought > 0);

            // After the debriefing the world runs on, and a save then reloads and runs on alike, to the month's report, which rates the month the battle was fought in.
            var afterwards = Reloaded(loaded, campaign);
            StrategicWorldTestSupport.AssertContinuesLike(campaign, afterwards, 1);
            // The reload and the campaign that was never saved run on to the report with the same answers and reach the same state there.
            Assert.Equal("monthly report", RunToTheMonthlyReport(campaign));
            Assert.Equal("monthly report", RunToTheMonthlyReport(afterwards));
            Assert.Equivalent(campaign.Capture(), afterwards.Capture(), strict: true);
            var report = afterwards.GetQuery<ICampaignMonthlyReportQuery>()!.QueryMonthlyReport()!;
            Assert.NotEmpty(report.RatingText);
            // The report rates the month the battle was fought in: the research score and the regions' X-COM and alien activity of the closed month (the battle's score is in the region's).
            var closed = afterwards.Capture();
            Assert.Equal(report.Rating, closed.ResearchScores[^2] + closed.Regions.Sum(static region => region.ActivityXcom[^2] - region.ActivityAlien[^2]));
            var entry = closed.MissionStatistics[^1];
            Assert.True(closed.Regions.Where(region => region.RuleId == entry.Region).Sum(static region => region.ActivityXcom[^2]) != 0 || entry.Score == 0);
            Assert.IsType<MonthlyReportAcknowledged>(afterwards.Execute(new AcknowledgeMonthlyReport()).Events.OfType<ICampaignEvent>().First(static raised => raised is MonthlyReportAcknowledged));
        });
    }

    /// <summary>
    /// Cydonia's two stages on the corpus' rules: the farm landing's battle is given the Cydonia landing's deployment (the battle keeps the map it was generated on), its aliens die and the soldier ends the turn;
    /// <see cref="FinishBattle"/> generates the final assault on the Mars terrain from the corpus' files and enters it, the stage saves in its briefing and in its first turn and reloads alike, and its win
    /// ends the campaign. The stage is generated as a trial and for real, and the cost goes to the baselines.
    /// The first stage is the farm map with its mission type renamed, not a generated Cydonia landing: no corpus save has the Cydonia mission to start one from (the campaign reaches it only late in a played game), so the landing's
    /// own generation is not run here; the final assault, which is what the command generates, is, from the corpus' files, and the exit's soldiers moving on and the others left are pinned by the next-stage adoption tests.
    /// </summary>
    [Fact]
    public void CydoniasTwoStagesRunFromTheFirstStagesWinThroughTheFinalAssaultToTheEnding()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        WithFamily(installation, "vanilla-ufo", loaded =>
        {
            var staged = LoadSave(loaded, "vanilla-ufo", "Begining.sav");
            var (_, request, stop) = RunToDeployment(staged, dispatch: true);
            Assert.True(request is not null, $"The farm landing stopped without a deployment request: {stop}");
            var campaign = WithoutAlternateEquipment(loaded, staged);
            var battle = Start(campaign);
            battle.MissionType = "STR_MARS_CYDONIA_LANDING";
            Assert.DoesNotContain(campaign.Execute(new ConfirmBriefing()).Events, static raised => raised is CampaignActionBlocked);
            Assert.DoesNotContain(campaign.Execute(new StartFirstTurn()).Events, static raised => raised is CampaignActionBlocked);
            battle = Live(campaign);
            Win(campaign, battle);

            // The trial the command makes first, timed alone on a copy of the battle, then the whole command.
            var stream = campaign.Random.State;
            // Timed with the copy it is made on, as the command's trial is.
            var watch = Stopwatch.StartNew();
            var terrain = new BattleTerrainLoader(campaign.Content.RuntimeRules.Battle, campaign.BattleTerrainFiles!);
            var copy = BattleState.Restore(battle.Capture(), campaign.Content, terrain, "", BattleRestoreCampaign.From(campaign));
            copy.Random = campaign.Random;
            var trial = BattleNextStage.Run(campaign, copy, "STR_MARS_THE_FINAL_ASSAULT", terrain);
            var trialMicroseconds = watch.Elapsed.TotalMicroseconds;
            Assert.Equal("STR_MARS_THE_FINAL_ASSAULT", trial.DeploymentId);
            campaign.Random.Restore(stream);
            watch.Restart();
            var entered = campaign.Execute(new FinishBattle()).Events;
            var finishMicroseconds = watch.Elapsed.TotalMicroseconds;
            var started = Assert.IsType<BattleStarted>(Assert.Single(entered));
            Assert.Equal(("STR_MARS_THE_FINAL_ASSAULT", "STR_MARS_THE_FINAL_ASSAULT"), (started.MissionType, started.DeploymentId));
            BattleAcceptanceFinish.RecordStage("UFO farm battle into Cydonia's final assault (50x50x4)", trialMicroseconds, finishMicroseconds);

            // The second stage in its briefing saves and reloads alike; so does its first turn.
            var second = Live(campaign);
            Assert.Equal(BattlePhase.Briefing, second.Phase);
            second.Validate(placement: false);
            AssertSameAfterReload(loaded, campaign);
            Assert.DoesNotContain(campaign.Execute(new ConfirmBriefing()).Events, static raised => raised is CampaignActionBlocked);
            Assert.DoesNotContain(campaign.Execute(new StartFirstTurn()).Events, static raised => raised is CampaignActionBlocked);
            Assert.Equal((BattlePhase.InProgress, 1), (second.Phase, second.Turn));
            AssertSameAfterReload(loaded, campaign);

            // The final assault's win ends the campaign.
            second = Live(campaign);
            Win(campaign, second);
            var ended = campaign.Execute(new FinishBattle()).Events;
            // The winning end (GameEnding END_WIN), not a lost one.
            Assert.Equal(1, Assert.Single(ended.OfType<CampaignEnded>()).Ending);
            Assert.Null(campaign.Capture().Battle);
        });
    }

    /// <summary>
    /// A won corpus battle debriefs: the farm landing's aliens die or are stunned, the report is a success with the recovery of the corpus' items (the alien corpses and the stunned aliens' items
    /// in the stores of the base), every containment decision the stunned aliens raise is answered, and the research the deployment opens is checked by <see cref="BattleAcceptanceFinish.Finish"/>.
    /// </summary>
    [Fact]
    public void AWonFarmLandingRecoversTheCorpusItemsAndAliensIntoTheStoresAndAnswersWhatContainmentAsks()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        WithFamily(installation, "vanilla-ufo", loaded =>
        {
            var staged = LoadSave(loaded, "vanilla-ufo", "Begining.sav");
            var (_, request, stop) = RunToDeployment(staged, dispatch: true);
            Assert.True(request is not null, $"The farm landing stopped without a deployment request: {stop}");
            var campaign = WithoutAlternateEquipment(loaded, staged);
            Start(campaign);
            Assert.DoesNotContain(campaign.Execute(new ConfirmBriefing()).Events, static raised => raised is CampaignActionBlocked);
            Assert.DoesNotContain(campaign.Execute(new StartFirstTurn()).Events, static raised => raised is CampaignActionBlocked);
            var battle = Live(campaign);
            // Every other alien is stunned (alive and out), the rest die: the stunned ones are the live aliens the debriefing recovers.
            var stunned = 0;
            foreach (var alien in battle.Units.Where(static unit => unit.Faction == BattleFaction.Hostile && !unit.IsOut).ToList())
            {
                if (stunned++ % 2 == 0) (alien.Status, alien.StunLevel) = (BattleUnitStatus.Unconscious, alien.Health + 20);
                else (alien.Status, alien.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Player);
            }
            var soldier = battle.Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut);
            Assert.DoesNotContain(campaign.Execute(new EndTurn(soldier.Id)).Events, static raised => raised is CampaignActionBlocked);
            Assert.NotNull(battle.PendingOutcome);
            var outcome = FinishTheBattle(loaded, "UFO farm landing, won", campaign, battle);
            Assert.Equal(("debriefed", true, false), (outcome.Ended, outcome.Success, outcome.Aborted));
            // The recovery of a win is not empty on the corpus' content: the dead aliens' corpses or the stunned aliens themselves are in the stores.
            Assert.True(outcome.Recovered > 0, "A won landing recovered nothing.");
        });
    }

    /// <summary>
    /// Each private active-battle save is aborted where it stands and finished, with the corpus' option for craft equipment management off (the long acceptance of <see cref="PrivateBattleSaveTests"/> finishes them with it on and records
    /// the Phase 8 refusal where a wounded soldier's equipment would move): the campaign validates after the debriefing, the mission statistics hold the battle, and the save after it reads back and advances alike. A save whose battle is not
    /// at X-COM's turn, or is refused by a later branch's script, is recorded as not finishable.
    /// </summary>
    [Fact]
    public void EachActiveBattleSaveIsAbortedAndFinishedWithItsDebriefingChecked()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        var saves = TestFixtures.RepositoryPath("fixtures", "private", "saves");
        Assert.SkipUnless(Directory.Exists(saves), "The private save corpus is not available in this checkout.");
        var debriefed = 0;
        foreach (var (master, addOn, family) in new[] { ("xcom1", "-", "vanilla-ufo"), ("xcom2", "-", "vanilla-tftd"), ("40k", "40k_ROSIGMA_edits", "modded/rosigma") })
        {
            var (content, files, options) = PrivateBattleSaveTests.Load(installation, master, addOn);
            foreach (var path in Directory.EnumerateFiles(Path.Combine(saves, family.Replace('/', Path.DirectorySeparatorChar), "battlescape")).Where(static path => path.EndsWith("sav", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileName(path);
                var loadedFile = OxceSaveAdapter.LoadFile(path, content, new SplitMix64RandomSource(1), options);
                var snapshot = loadedFile.Campaign.Capture();
                var campaign = CampaignState.Restore(snapshot with { Options = snapshot.Options with { AlternateCraftEquipmentManagement = false } }, content, new SplitMix64RandomSource(1), files);
                var battle = BattleStartTests.Battle(campaign);
                var outcome = BattleAcceptanceFinish.Finish($"{family}/{name}", campaign, battle, live => OxceSaveAdapter.EmitLoadedCampaign(live.Capture(), loadedFile.Source),
                    text => OxceSaveAdapter.Load(text, name, content, new SplitMix64RandomSource(1), options).Campaign);
                // Each save ends as it does today: the vanilla ones debrief, Rosigma's refuse the abort by branch 8's returnFromMissionUnit script (S10).
                Assert.Equal(family.StartsWith("vanilla", StringComparison.Ordinal) ? "debriefed" : "not finishable: battle.return-from-mission-script-unsupported", outcome.Ended);
                debriefed += outcome.Ended == "debriefed" ? 1 : 0;
            }
        }
        Assert.True(debriefed > 0, "No save reached its debriefing.");
    }

    private static BattleState Live(CampaignState campaign) => ((CampaignBattles)campaign.GetQuery<IBattleQuery>()!).Battle!;

    private static void Win(CampaignState campaign, BattleState battle)
    {
        foreach (var unit in battle.Units.Where(static unit => unit.Faction == BattleFaction.Hostile && !unit.IsOut))
            (unit.Status, unit.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Player);
        // The final assault is won by destroying the brain (its objective) as well as by killing the aliens.
        if (battle.ObjectiveCount > 0) battle.ObjectivesDestroyed = battle.ObjectiveCount;
        var soldier = battle.Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut);
        var events = campaign.Execute(new EndTurn(soldier.Id)).Events;
        Assert.DoesNotContain(events, static raised => raised is CampaignActionBlocked);
        Assert.True(battle.PendingOutcome is not null, $"No outcome: turn {battle.Turn}, side {battle.Side}, phase {battle.Phase}, events {string.Join(',', events.Select(static raised => raised.GetType().Name))}, units {string.Join(';', battle.Units.Select(static unit => $"{unit.Id}:{unit.Faction}/{unit.OriginalFaction}:{unit.Status}"))}");
    }

    private static void AssertSameAfterReload(LoadedFamily loaded, CampaignState campaign)
    {
        var text = OxceSaveAdapter.EmitLoadedCampaign(campaign.Capture(), Sources.TryGetValue(campaign, out var source) ? source : throw new InvalidOperationException("The campaign was not loaded by LoadSave."));
        // The reference writes no save before the first turn; the stage's briefing is the port's own save (ADR 0044), read back as it is.
        if (campaign.Capture().Battle!.Turn >= 1) BattleSaveConformance.CheckSave(text);
        var reloaded = OxceSaveAdapter.Load(text, "stage.sav", loaded.Content, new SplitMix64RandomSource(17), loaded.Options with { BattleTerrainFiles = loaded.Files }).Campaign;
        // The stage's save holds the stage: the reloaded battle is the live one as the load sets it, (the order of its lists is not compared).
        var expected = BattleSaveUnitTests.SightFree(WithoutUnsavedSlotPositions(BattleSaveUnitTests.Loaded(campaign.Capture().Battle!)));
        var actual = BattleSaveUnitTests.SightFree(reloaded.Capture().Battle!);
        Assert.Equivalent(expected, actual, strict: true);
        BattleMultiStageAcceptanceTests.AssertItemListsAreTheLiveOnesSortedById(campaign.Capture().Battle!, reloaded.Capture().Battle!);
        Assert.Null(reloaded.QuerySaveRefusal());
    }
}
