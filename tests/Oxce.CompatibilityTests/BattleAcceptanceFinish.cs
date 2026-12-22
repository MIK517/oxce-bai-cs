using System.Diagnostics;
using Oxce.Core.Random;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S11: the end of the acceptance battles. A battle that has played its turns is aborted when no outcome is recorded (the plan's "aborted after ten turns") and finished with
/// <see cref="FinishBattle"/>. After the debriefing: the campaign validates, the craft is on its way home, the soldiers are in the memorial or back with their diaries, the mission statistics hold the
/// battle, the score has reached the region's activity, no craft heads for a target that is gone, every containment decision is answered, and the save written after the debriefing reads back and
/// advances like the campaign that was never saved. A refusal is one of the named permanent or later-branch reasons, with the battle as it was. The cost of the command goes to the artifacts.
/// </summary>
internal static class BattleAcceptanceFinish
{
    /// <summary>What finishing the battle did: <c>Ended</c> is "debriefed", "next stage", "ending", "refused: code" or "not finishable: code".</summary>
    internal sealed record Outcome(string Label, string Ended, bool Aborted, bool Success, int Score, string Rating, int Soldiers, int Dead, int Rows, int Recovered, int Decisions, bool Reloaded);

    /// <summary>The cost of <see cref="FinishBattle"/> in microseconds in the build that ran (<c>Build</c>), for a battle of <c>Tiles</c> tiles and <c>Units</c> units.</summary>
    internal sealed record Timing(string Label, string Build, string Ended, int Tiles, int Units, double FinishUs) : BattleAcceptanceTurns.ILabelledTiming;

    /// <summary>The cost of generating a next stage: as the trial the command makes first and as the whole command (which makes it again for real).</summary>
    internal sealed record StageTiming(string Label, string Build, double TrialUs, double FinishUs) : BattleAcceptanceTurns.ILabelledTiming;

    private const string Build = BattleAcceptanceTurns.Build;

    /// <summary>
    /// Aborts the battle when no outcome is recorded and finishes it. <paramref name="emit"/> writes the campaign as a save and <paramref name="load"/> reads it back; a null <paramref name="load"/>
    /// skips the save checks.
    /// </summary>
    internal static Outcome Finish(string label, CampaignState campaign, BattleState battle, Func<CampaignState, string>? emit, Func<string, CampaignState>? load)
    {
        var tiles = battle.Width * battle.Length * battle.Height;
        var units = battle.Units.Count;
        if (battle.PendingOutcome is null)
        {
            var soldier = battle.Units.FirstOrDefault(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut && unit.Controller.Kind == BattleControllerKind.Player);
            if (battle.Phase != BattlePhase.InProgress || battle.Side != BattleFaction.Player || soldier is null) return Record(Unfinished(label, "not finishable: no turn to abort in"), tiles, units, 0);
            var aborted = campaign.Execute(new AbortMission(soldier.Id));
            if (aborted.Events.OfType<CampaignActionBlocked>().SingleOrDefault() is { } blocked)
            {
                // A battle whose armors bind a script of branch 8 refuses the abort by name.
                BattleAcceptanceDriver.RequireLaterBranch(blocked.Code);
                return Record(Unfinished(label, "not finishable: " + blocked.Code), tiles, units, 0);
            }
        }
        var wasAborted = battle.Aborted;
        var rules = campaign.Content.RuntimeRules;
        var deployment = new[] { battle.AlienCustomMission, battle.MissionType }.FirstOrDefault(id => id.Length != 0 && rules.AlienDeployments.TryGet(id, out _));
        var unlocks = deployment is null ? null : rules.AlienDeployments[rules.AlienDeployments.GetRequired(deployment)].Value.Debriefing;
        var fought = battle.Units.Where(static unit => unit.SoldierId is not null && unit.OriginalFaction == BattleFaction.Player).Select(static unit => unit.SoldierId!.Value).ToHashSet();
        var before = campaign.Capture();
        var stream = campaign.Random.State;
        // The health each surviving soldier's unit has lost (what his wounds come from) and whether his armor heals them at once.
        var hurt = battle.Units.Where(static unit => unit.SoldierId is not null && unit.OriginalFaction == BattleFaction.Player && unit.Status != BattleUnitStatus.Dead)
            .GroupBy(static unit => unit.SoldierId!.Value).ToDictionary(static group => group.Key, static group => (Loss: group.First().Stats.Health - group.First().Health, Instant: group.First().Armor?.Battle.InstantWoundRecovery == true));

        var watch = Stopwatch.StartNew();
        var result = campaign.Execute(new FinishBattle());
        var microseconds = watch.Elapsed.TotalMicroseconds;

        if (result.Events.OfType<CampaignActionBlocked>().SingleOrDefault() is { } refused)
        {
            // A refusal changes nothing and names the rule: what the port cannot run, or a stage the reference cannot generate.
            Assert.True(refused.Code is "battle.debriefing-unsupported" or "battle.generation-failed", $"{label}: {refused.Code}");
            Assert.Equal(stream, campaign.Random.State);
            Assert.Equivalent(before, campaign.Capture(), strict: true);
            Assert.NotNull(battle.PendingOutcome);
            return Record(new(label, "refused: " + refused.Code + " (" + refused.Reason + ")", wasAborted, false, 0, "", 0, 0, 0, 0, 0, false), tiles, units, microseconds);
        }
        if (result.Events.OfType<BattleStarted>().SingleOrDefault() is not null)
            return Record(new(label, "next stage", wasAborted, false, 0, "", 0, 0, 0, 0, 0, false), tiles, units, microseconds);
        if (result.Events.OfType<CampaignEnded>().Any() && !result.Events.OfType<MissionDebriefed>().Any())
            return Record(new(label, "ending", wasAborted, false, 0, "", 0, 0, 0, 0, 0, false), tiles, units, microseconds);

        var report = Assert.Single(result.Events.OfType<MissionDebriefed>()).Report;
        var after = campaign.Capture();
        AssertAfterTheDebriefing(label, campaign, before, after, report, fought, hurt);
        // The deployment's research (on success with a base to give it to, or on failure) is opened or was already.
        var unlocked = report.Success ? (before.Bases.Count != 0 && report.BaseId != 0 ? unlocks?.UnlockedResearch.Id : null) : unlocks?.UnlockedResearchOnFailure.Id;
        if (!string.IsNullOrEmpty(unlocked) && rules.Research.TryGet(unlocked, out _))
            Assert.True(before.CompletedResearch.Contains(unlocked) || after.ResearchDiary.Count > before.ResearchDiary.Count || after.CompletedResearch.Count > before.CompletedResearch.Count,
                $"{label}: the research {unlocked} was not unlocked by the {(report.Success ? "win" : "failure")}.");
        var decisions = AnswerContainment(label, campaign);
        Assert.Null(campaign.QuerySaveRefusal());
        var reloaded = false;
        if (emit is not null && load is not null)
        {
            AssertSaveAfterTheDebriefing(label, campaign, emit, load);
            reloaded = true;
        }
        var dead = campaign.Capture().DeadSoldiers.Count(soldier => fought.Contains(soldier.Soldier.Id));
        return Record(new(label, "debriefed", report.Aborted, report.Success, report.Total, report.Rating, fought.Count, dead, report.Rows.Count, report.RecoveredItems.Sum(static item => item.Quantity),
            decisions, reloaded), tiles, units, microseconds);
    }

    /// <summary>
    /// The forced win of the plan's S19d (the reference oracle's <c>win</c> outcome and the multi-stage acceptance): each primed item is defused and each hostile unit still in play is killed by the player (health 0, dead, killed by the player's
    /// faction: the harness's <c>instaKill</c> and <c>killedBy(FACTION_PLAYER)</c>), then the first unit of the player's faction in play, by ID, ends the turn, which records the win at the turn's end
    /// (<c>NextTurnState.cpp:549-552</c>). A battle where killing the hostile units is not enough (objectives to destroy, units to escape) is not won, and the battle goes on. Returns the unit that ended the turn.
    /// </summary>
    internal static BattleUnit ForceWin(CampaignState campaign, BattleState battle)
    {
        // The primed items are defused first: a grenade that goes off at the end of the turn destroys the items around it by a draw, which the debriefing's recovery would then show.
        foreach (var item in battle.Items.Where(static item => item.FuseTimer >= 0)) item.SetFuseTimer(-1, item.BattleRule);
        foreach (var unit in battle.Units.Where(static unit => unit.Faction == BattleFaction.Hostile && !unit.IsOut && unit.Position is not null))
            (unit.Health, unit.Status, unit.KilledBy) = (0, BattleUnitStatus.Dead, (int)BattleFaction.Player);
        var soldier = battle.Units.Where(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut && unit.Position is not null).OrderBy(static unit => unit.Id).First();
        campaign.Execute(new SelectUnit(soldier.Id));
        Assert.DoesNotContain(campaign.Execute(new EndTurn(soldier.Id)).Events, static raised => raised is CampaignActionBlocked);
        return soldier;
    }

    private static Outcome Unfinished(string label, string ended) => new(label, ended, false, false, 0, "", 0, 0, 0, 0, 0, false);

    /// <summary>The plan's acceptance list for the state after the debriefing.</summary>
    private static void AssertAfterTheDebriefing(string label, CampaignState campaign, CampaignSnapshot before, CampaignSnapshot after, MissionDebriefReport report, HashSet<int> fought, Dictionary<int, (int Loss, bool Instant)> hurt)
    {
        // The campaign validates (a restore of its state checks every rule of it) and holds no battle.
        Assert.Null(after.Battle);
        Assert.NotNull(CampaignState.Restore(after, campaign.Content, new SplitMix64RandomSource(1), campaign.BattleTerrainFiles));
        Assert.Null(campaign.GetQuery<IBattleQuery>()!.QueryBattle(BattleViewer.LocalPlayer));

        // The mission statistics hold the battle.
        Assert.Equal(before.MissionStatistics.Count + 1, after.MissionStatistics.Count);
        var entry = after.MissionStatistics[^1];
        Assert.Equal((report.Mission.Type, report.Mission.Success, report.Mission.Score, report.Mission.Rating), (entry.Type, entry.Success, entry.Score, entry.Rating));
        Assert.Equal(report.Success, entry.Success);

        // The soldiers who fought are in the memorial or back in a base (or in transit to it) with the mission in their diaries.
        var memorial = after.DeadSoldiers.ToDictionary(static dead => dead.Soldier.Id, static dead => dead.Soldier);
        var living = after.Bases.SelectMany(static owner => owner.Soldiers).Concat(after.Bases.SelectMany(static owner => owner.Transfers).Where(static transfer => transfer.Soldier is not null)
            .Select(static transfer => transfer.Soldier!)).ToDictionary(static soldier => soldier.Id);
        foreach (var id in fought)
        {
            Assert.True(memorial.ContainsKey(id) ^ living.ContainsKey(id), $"{label}: soldier {id} is in neither the memorial nor a base, or in both.");
            var diary = (memorial.GetValueOrDefault(id) ?? living[id]).Personal!.Diary;
            Assert.Contains(entry.Id, diary.MissionIds);
        }

        // The score has reached the region's activity (and the country's) when the battle was inside one.
        var delta = Activity(after.Regions, entry.Region) - Activity(before.Regions, entry.Region);
        if (after.Regions.Any(region => region.RuleId == entry.Region)) Assert.Equal(report.Total, delta);
        var country = after.Countries.FirstOrDefault(candidate => candidate.RuleId == entry.Country);
        if (country is not null) Assert.Equal(report.Total, country.ActivityXcom.Sum() - before.Countries.Single(candidate => candidate.RuleId == entry.Country).ActivityXcom.Sum());

        // The recovered items and aliens are in the mission's base: the report's list is what the stores hold beyond what the base held before the battle ended (read here before any containment decision
        // is answered), so each listed stock grew by exactly its quantity from the stores the finish started with.
        var home = after.Bases.FirstOrDefault(owner => owner.Id == report.BaseId);
        var homeBefore = before.Bases.FirstOrDefault(owner => owner.Id == report.BaseId);
        foreach (var recovered in report.RecoveredItems)
        {
            Assert.True(recovered.Quantity > 0, $"{label}: {recovered.Item} is listed with {recovered.Quantity}.");
            Assert.True(home is not null && homeBefore is not null, $"{label}: {recovered.Item} x{recovered.Quantity} was recovered for the base {report.BaseId}, which the campaign does not have.");
            var grown = home!.Items.GetValueOrDefault(recovered.Item) - homeBefore!.Items.GetValueOrDefault(recovered.Item);
            Assert.True(grown == recovered.Quantity, $"{label}: {recovered.Item} x{recovered.Quantity} was recovered and the base {report.BaseId}'s stores grew by {grown}.");
        }

        AssertCraftAndTarget(label, before, after, report);
        AssertSoldiersBack(label, before, after, report, fought, hurt, campaign);

        // No craft heads for a target that is gone.
        foreach (var craft in after.Bases.SelectMany(static owner => owner.Crafts).Where(static craft => craft.Logistics?.Destination is not null))
        {
            var destination = craft.Logistics!.Destination!;
            Assert.True(TargetExists(after, destination), $"{label}: craft {craft.RuleId} {craft.Id} heads for {destination.Kind} {destination.TypeId} {destination.Id}, which is gone.");
        }
    }

    /// <summary>
    /// The craft that fought is on its way home (its mission complete, out of the battlescape) or was lost with the report saying so; nothing is flagged in the battlescape any more; the mission site is
    /// gone whatever the outcome (<c>DebriefingState.cpp:1232-1249</c>), a landed UFO left by an abort stays and goes on, one taken is gone (<c>:1336-1394</c>).
    /// </summary>
    private static void AssertCraftAndTarget(string label, CampaignSnapshot before, CampaignSnapshot after, MissionDebriefReport report)
    {
        foreach (var owner in before.Bases)
            foreach (var craft in owner.Crafts.Where(static craft => craft.Logistics is { InBattlescape: true }))
            {
                var now = after.Bases.FirstOrDefault(candidate => candidate.Id == owner.Id)?.Crafts.FirstOrDefault(candidate => candidate.Id == craft.Id && candidate.RuleId == craft.RuleId);
                if (report.LostCraft) Assert.True(now is null, $"{label}: craft {craft.RuleId} {craft.Id} was lost and is still in its base.");
                else
                {
                    Assert.True(now is not null, $"{label}: craft {craft.RuleId} {craft.Id} is gone and the report does not say it was lost.");
                    Assert.True(now!.Logistics is { MissionComplete: true, InBattlescape: false }, $"{label}: craft {craft.RuleId} {craft.Id} is not on its way home.");
                }
            }
        Assert.DoesNotContain(after.Bases, static owner => owner.InBattlescape || owner.Crafts.Any(static craft => craft.Logistics is { InBattlescape: true }));
        Assert.DoesNotContain(after.World.Ufos, static ufo => ufo.InBattlescape);
        Assert.DoesNotContain(after.World.MissionSites, static site => site.InBattlescape);
        Assert.DoesNotContain(after.World.AlienBases, static alienBase => alienBase.InBattlescape);
        foreach (var site in before.World.MissionSites.Where(static site => site.InBattlescape)) Assert.DoesNotContain(after.World.MissionSites, candidate => candidate.Id == site.Id);
        foreach (var ufo in before.World.Ufos.Where(static ufo => ufo.InBattlescape))
        {
            var now = after.World.Ufos.FirstOrDefault(candidate => candidate.UniqueId == ufo.UniqueId);
            if (ufo.Status == UfoStatus.Landed && report.Aborted) Assert.True(now is not null, $"{label}: the landed UFO {ufo.UniqueId} was left by an abort and is gone.");
            else if (ufo.Status != UfoStatus.Landed || report.Success) Assert.True(now is null, $"{label}: the UFO {ufo.UniqueId} was taken and is still there.");
        }
        if (before.Bases.Any(static owner => owner.InBattlescape) && !report.DestroyBase) Assert.Contains(after.Bases, owner => owner.Id == report.BaseId);
    }

    /// <summary>
    /// The survivors are back with their growth (the report's, added to what they had) and their wounds (<c>BattleUnit::postMissionProcedures</c>: none for an unhurt unit, at most one and a half times
    /// the health lost for a hurt one, the lost health kept as missing only where the rules do not replenish it).
    /// </summary>
    private static void AssertSoldiersBack(string label, CampaignSnapshot before, CampaignSnapshot after, MissionDebriefReport report, HashSet<int> fought, Dictionary<int, (int Loss, bool Instant)> hurt, CampaignState campaign)
    {
        var then = before.Bases.SelectMany(static owner => owner.Soldiers).ToDictionary(static soldier => soldier.Id);
        var now = after.Bases.SelectMany(static owner => owner.Soldiers).Concat(after.Bases.SelectMany(static owner => owner.Transfers).Where(static transfer => transfer.Soldier is not null).Select(static transfer => transfer.Soldier!))
            .ToDictionary(static soldier => soldier.Id);
        var replenish = campaign.Content.RuntimeRules.Campaign.Debriefing.ReplenishHealthAfterMission;
        var scripted = BattleScriptHooks.For(campaign.ScriptTags) is not null;
        var growths = report.SoldierStats.GroupBy(static stats => stats.Name).ToDictionary(static group => group.Key, static group => group.ToArray());
        foreach (var id in fought.Where(now.ContainsKey))
        {
            var personal = now[id].Personal!;
            if (!hurt.TryGetValue(id, out var loss)) continue;
            // A content with scripts may change the days (Rosigma's infection adds its damage to an unhurt soldier's): the bounds below are the reference's own recovery.
            if (!scripted)
            {
                if (loss.Loss <= 0) Assert.Equal(0f, personal.Recovery);
                else if (!loss.Instant) Assert.True(personal.Recovery <= loss.Loss * 1.5f, $"{label}: soldier {id} lost {loss.Loss} health and has {personal.Recovery} days of recovery.");
                if (loss.Instant) Assert.Equal(0f, personal.Recovery);
            }
            Assert.True((replenish ? 0 : Math.Max(loss.Loss, 0)) == personal.HealthMissing, $"{label}: soldier {id} {personal.Name} has {personal.HealthMissing} health missing (lost {loss.Loss}, replenish {replenish}, before {then.GetValueOrDefault(id)?.Personal?.HealthMissing}, recovery {personal.Recovery}).");
            if (then.TryGetValue(id, out var was) && growths.TryGetValue(personal.Name, out var named) && named.Length == 1)
                foreach (var (key, growth) in named[0].Growth)
                    Assert.Equal(was.Personal!.CurrentStats.GetValueOrDefault(key) + growth, personal.CurrentStats.GetValueOrDefault(key));
        }
    }

    private static int Activity(IReadOnlyList<RegionSnapshot> regions, string id) => regions.Where(region => region.RuleId == id).Sum(static region => region.ActivityXcom.Sum());

    private static bool TargetExists(CampaignSnapshot snapshot, WorldTargetReference target) => target.Kind switch
    {
        WorldTargetKind.Base => true,
        WorldTargetKind.MissionSite => snapshot.World.MissionSites.Any(site => site.Id == target.Id),
        WorldTargetKind.Ufo => snapshot.World.Ufos.Any(ufo => ufo.UniqueId == target.UniqueId),
        _ => true,
    };

    /// <summary>
    /// Answers each pending containment decision as the window does: the cleanup where it shows, then the kill (or the sale where kills are not allowed) of what is left to make the prison type fit.
    /// Returns how many decisions there were.
    /// </summary>
    internal static int AnswerContainment(string label, CampaignState campaign)
    {
        var query = campaign.GetQuery<IContainmentQuery>()!;
        var answered = 0;
        for (var guard = 0; guard < 20 && query.QueryContainmentDecisions() is [var decision, ..]; guard++)
        {
            answered++;
            Assert.NotNull(campaign.QuerySaveRefusal());
            Assert.Contains(campaign.Execute(new AdvanceCampaignTime(1)).Events, static raised => raised is CampaignActionBlocked);
            if (decision.CleanupShown) campaign.Execute(new CleanupPrisons(decision.Id));
            if (query.QueryContainmentDecisions().All(candidate => candidate.Id != decision.Id)) continue;
            var current = query.QueryContainmentDecisions().Single(candidate => candidate.Id == decision.Id);
            var sell = !current.KillAllowed;
            var selections = new List<ContainmentSelection>();
            foreach (var row in current.Aliens.Where(static row => row.Stored > 0))
            {
                selections.Add(new ContainmentSelection(row.Item, row.Stored));
                var kept = current.Aliens.Where(static candidate => candidate.Stored > 0).Sum(static candidate => candidate.Stored) - selections.Sum(static selection => selection.Quantity);
                if (kept <= 0 || current.Used - selections.Sum(static selection => selection.Quantity) <= current.Available) break;
            }
            var answer = campaign.Execute(new ManageContainment(decision.Id, selections, sell));
            Assert.True(answer.Events.OfType<ContainmentManaged>().Any(), $"{label}: the containment decision {decision.Id} was refused: {string.Join(", ", answer.Events.OfType<CampaignActionBlocked>().Select(static blocked => blocked.Code))}");
        }
        Assert.Empty(query.QueryContainmentDecisions());
        return answered;
    }

    /// <summary>The save written after the debriefing has no battle, reads back equal and advances like the campaign that was never saved.</summary>
    private static void AssertSaveAfterTheDebriefing(string label, CampaignState campaign, Func<CampaignState, string> emit, Func<string, CampaignState> load)
    {
        var text = emit(campaign);
        var documents = YamlCompatibilityReader.Parse(text, "debriefed.sav", new YamlReadOptions { MaxBytes = 64 * 1024 * 1024, MaxNodes = 4_000_000 }).Documents;
        Assert.Equal(2, documents.Count);
        var body = Assert.IsType<YamlMappingNode>(documents[1].Root);
        Assert.False(body.TryGet("battleGame", out _), $"{label}: a save after the debriefing holds a battle.");
        // The mission statistics the debriefing wrote are the reference's form: a list of mappings with an id, a type and the score.
        Assert.True(body.TryGet("missionStatistics", out var statistics) && statistics is YamlSequenceNode, $"{label}: no mission statistics are saved.");
        var last = Assert.IsType<YamlMappingNode>(((YamlSequenceNode)statistics!).Items[^1]);
        foreach (var key in new[] { "id", "score", "daylight" }) Assert.True(last.TryGet(key, out var value) && value is YamlScalarNode, $"{label}: the statistics entry has no {key}.");
        foreach (var key in new[] { "type", "region", "country", "ufo", "rating", "alienRace" }) Assert.True(last.TryGet(key, out var value) && value is YamlScalarNode, $"{label}: the statistics entry has no {key}.");
        // The reference omits the loot value when it is zero (MissionStatistics::save).
        var loot = campaign.Capture().MissionStatistics[^1].LootValue;
        Assert.Equal(loot != 0, last.TryGet("lootValue", out _));
        var restored = load(text);
        Assert.Null(restored.Capture().Battle);
        StrategicWorldTestSupport.AssertContinuesLike(campaign, restored, 1);
    }

    private static Outcome Record(Outcome outcome, int tiles, int units, double microseconds)
    {
        lock (BattleAcceptanceTurns.Gate)
        {
            Directory.CreateDirectory(TestFixtures.RepositoryPath("artifacts"));
            BattleAcceptanceTurns.RecordOutcome(TestFixtures.RepositoryPath("artifacts", "private-battle-acceptance-finish.json"), outcome.Label, outcome);
            BattleAcceptanceTurns.RecordTiming(TestFixtures.RepositoryPath("artifacts", "private-battle-acceptance-finish-timings.json"), new Timing(outcome.Label, Build, outcome.Ended, tiles, units, microseconds));
        }
        return outcome;
    }

    /// <summary>Records what a next stage's generation cost: the trial alone and the whole command, which makes the stage again for real.</summary>
    internal static void RecordStage(string label, double trialMicroseconds, double finishMicroseconds)
    {
        lock (BattleAcceptanceTurns.Gate)
        {
            Directory.CreateDirectory(TestFixtures.RepositoryPath("artifacts"));
            BattleAcceptanceTurns.RecordTiming(TestFixtures.RepositoryPath("artifacts", "private-battle-acceptance-stage-timings.json"), new StageTiming(label, Build, trialMicroseconds, finishMicroseconds));
        }
    }
}
