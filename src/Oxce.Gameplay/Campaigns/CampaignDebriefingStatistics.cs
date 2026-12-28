using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Campaigns;

/// <summary>A soldier of the campaign's active list (<c>SavedGame::getAllActiveSoldiers</c>): the soldier's ID and rule type, and his personal state.</summary>
internal readonly record struct ActiveSoldier(int Id, string SoldierType, SoldierPersonalState Personal);

/// <summary>
/// What the debriefing's statistics part changes on the campaign (Phase 7 branch 7 S6, <c>DebriefingState::init</c>): the activity score of the region and the
/// country, the new mission statistics entry, the soldiers' diaries and commendations, and the promotions. <c>BattleDebriefing</c> decides what changes.
/// </summary>
public sealed partial class CampaignState
{
    /// <summary><c>Soldier::promoteRank</c>'s test on the type's ranks: a type with no rank names has no top rank, otherwise the soldier must be below the highest rank the type defines.</summary>
    internal static bool BelowTopRank(IReadOnlyList<string> rankStrings, int rank) => rankStrings.Count == 0 || rank < rankStrings.Count - 1;

    /// <summary><c>Region::addActivityXcom</c> and <c>Country::addActivityXcom</c>: the points go to the month's score (the last entry); -1 is no region or country.</summary>
    internal void AddActivityXcom(int regionIndex, int countryIndex, int points)
    {
        if ((uint)regionIndex < (uint)_regions.Count) _regions[regionIndex].ActivityXcom[^1] = unchecked(_regions[regionIndex].ActivityXcom[^1] + points);
        if ((uint)countryIndex < (uint)_countries.Count) _countries[countryIndex].ActivityXcom[^1] = unchecked(_countries[countryIndex].ActivityXcom[^1] + points);
    }

    /// <summary><c>SavedGame::getMissionStatistics()->push_back</c>.</summary>
    internal void AddMissionStatistics(MissionStatisticSnapshot entry) => MissionStatistics = [.. MissionStatistics, entry];

    /// <summary>The dead soldiers' personal states in memorial order (<c>SavedGame::getDeadSoldiers</c>), with their IDs.</summary>
    internal IEnumerable<(int Id, SoldierPersonalState Personal)> DeadSoldiersWithDiaries() =>
        _deadSoldiers.Where(static dead => dead.Soldier.Personal is not null).Select(static dead => (dead.Soldier.Id, dead.Soldier.Personal!));

    /// <summary><c>SavedGame::getAllActiveSoldiers</c>: each base's soldiers, then the soldiers it is receiving by transfer, base by base.</summary>
    internal List<ActiveSoldier> ActiveSoldiers()
    {
        var rules = _content.RuntimeRules;
        List<ActiveSoldier> soldiers = [];
        foreach (var owner in _bases)
        {
            foreach (var soldier in owner.Soldiers)
                if (soldier.Personal is { } personal) soldiers.Add(new(soldier.Id, rules.Soldiers.GetExternalId(soldier.Rule), personal));
            foreach (var transfer in owner.Transfers)
                if (transfer is { Kind: CampaignTransferKind.Soldier, Delivered: false, Soldier: { Personal: { } personal } soldier }) soldiers.Add(new(soldier.Id, soldier.RuleId, personal));
        }
        return soldiers;
    }

    /// <summary>
    /// Changes the personal state of an active soldier (at a base or on a transfer to it); false when none has the ID. <see cref="ChangeSoldier"/> also finds the dead.
    /// </summary>
    internal bool ChangeActiveSoldier(int soldierId, Func<SoldierPersonalState, SoldierPersonalState> change)
    {
        foreach (var owner in _bases)
        {
            for (var index = 0; index < owner.Soldiers.Count; index++)
                if (owner.Soldiers[index] is { Personal: { } personal } soldier && soldier.Id == soldierId)
                {
                    owner.Soldiers[index] = soldier with { Personal = change(personal) };
                    return true;
                }
            for (var index = 0; index < owner.Transfers.Count; index++)
                if (owner.Transfers[index] is { Kind: CampaignTransferKind.Soldier, Delivered: false, Soldier: { Personal: { } personal } soldier } transfer && soldier.Id == soldierId)
                {
                    owner.Transfers[index] = transfer with { Soldier = soldier with { Personal = change(personal) } };
                    return true;
                }
        }
        return false;
    }

    /// <summary>
    /// <c>SoldierDiary::manageCommendations</c> for the soldier (at a base, on a transfer or among the dead), over the mission statistics as they stand: the commendations he now
    /// earns are added to his state and returned (empty for none).
    /// </summary>
    internal IReadOnlyList<SoldierCommendation> ManageCommendations(int soldierId, string soldierType)
    {
        var inputs = CommendationInputs();
        IReadOnlyList<SoldierCommendation> awarded = [];
        ChangeSoldier(soldierId, personal =>
        {
            var commendations = new List<SoldierCommendation>(personal.Commendations);
            if (!SoldierCommendations.Manage(soldierType, personal, commendations, inputs)) return personal;
            awarded = commendations.Where(commendation => !personal.Commendations.Contains(commendation)).ToArray();
            return personal with { Commendations = commendations.ToArray().AsReadOnly() };
        });
        return awarded;
    }

    /// <summary>What the windows of medals show of a soldier who was just <paramref name="awarded"/> these. The starting medal is none of them: <c>Mod::newSave</c> makes it old at once.</summary>
    internal CommendedSoldier Commend(int soldierId, IReadOnlyList<SoldierCommendation> awarded)
    {
        var soldier = BattleSoldier(soldierId)!;
        var last = CommendationInputs().Commendations is { Count: > 0 } ordered ? ordered[^1].Id : "";
        return new(soldierId, soldier.Personal.Name, Battles.CampaignBattles.RankOf(this, soldier), SoldierCommendations.KillTotal(soldier.Personal.Diary),
            [.. awarded.Select(medal => new CommendationAward(medal.RuleId, medal.Noun, medal.DecorationLevel,
                SoldierCommendations.LevelName(_content.RuntimeRules.Commendations.GetRequiredValue(medal.RuleId), medal.DecorationLevel), OpensArticle(medal.RuleId), medal.RuleId == last))]);
    }

    /// <summary>
    /// Whether <c>Ufopaedia::openArticle</c> opens one by this name (<c>getArticleIndex</c> among <c>createCommonArticleState</c>'s): the article of the name, the name's with <c>_UC</c>, or one that needs the research of the
    /// name. A hidden medal's counts once it was awarded; that it does too once it was opened waits for the articles' status (Phase 8 branch 10).
    /// </summary>
    internal bool OpensArticle(string name) => _content.RuntimeRules.Battle.ListedArticles.Any(article =>
        (article.Id == name || article.Id == name + "_UC" || article.Requires.Contains(name)) && HasArticle(article.Id) &&
        (article.HiddenMedal is not { } medal || DebugModeEnabled || IsAwarded(medal)));

    /// <summary><c>Ufopaedia::isAwardedCommendation</c>: a soldier at a base or a dead one has the medal.</summary>
    private bool IsAwarded(string medal) =>
        _bases.SelectMany(static owner => owner.Soldiers).Select(static soldier => soldier.Personal).Concat(DeadSoldiersWithDiaries().Select(static dead => dead.Personal))
            .Any(personal => personal?.Commendations.Any(commendation => commendation.RuleId == medal) == true);

    /// <summary>Whether the mod has the article itself and its research is done (<c>Mod::getUfopaediaArticle</c> with <c>Ufopaedia::isArticleAvailable</c>).</summary>
    internal bool HasArticle(string name)
    {
        var rules = _content.RuntimeRules.Battle;
        return rules.Articles.Contains(name) && (!rules.ArticleResearch.TryGetValue(name, out var research) || research.IsOpen(HasCompletedResearch, DebugModeEnabled));
    }

    private const int RankSquaddie = 1;
    private const int RankSergeant = 2;
    private const int RankCaptain = 3;
    private const int RankColonel = 4;
    private const int RankCommander = 5;

    /// <summary>
    /// <c>SavedGame::handlePromotions</c>: one colonel becomes the commander when there is none and there are enough soldiers, then the sergeants, captains and colonels the
    /// numbers call for are promoted from the rank below, the best soldier first (only a soldier of <paramref name="participants"/> with field promotions). Soldiers promoted above
    /// squaddie are added to <paramref name="recentlyPromoted"/>. True when anyone was promoted.
    /// </summary>
    internal bool HandlePromotions(IReadOnlySet<int> participants, ISet<int> recentlyPromoted)
    {
        var rules = _content.RuntimeRules;
        var settings = rules.Campaign.Debriefing;
        int PerRank(int rank) => rank switch
        {
            RankSergeant => settings.SoldiersPerSergeant,
            RankCaptain => settings.SoldiersPerCaptain,
            RankColonel => settings.SoldiersPerColonel,
            RankCommander => settings.SoldiersPerCommander,
            _ => -1,
        };
        var counts = new Dictionary<int, int>();
        var totalSoldiers = 0;
        foreach (var soldier in ActiveSoldiers())
            if (rules.Soldiers.GetRequiredValue(soldier.SoldierType).AllowPromotion)
            {
                counts[soldier.Personal.Rank] = counts.GetValueOrDefault(soldier.Personal.Rank) + 1;
                totalSoldiers++;
            }
        var promoted = 0;

        void Promote(ActiveSoldier soldier)
        {
            // Soldier::promoteRank: nothing for a rule that forbids it or a soldier at his type's highest rank.
            var rule = rules.Soldiers.GetRequiredValue(soldier.SoldierType);
            if (!rule.AllowPromotion || !BelowTopRank(rule.RankStrings, soldier.Personal.Rank)) return;
            ChangeActiveSoldier(soldier.Id, personal => personal with { Rank = personal.Rank + 1 });
            if (soldier.Personal.Rank + 1 > RankSquaddie) recentlyPromoted.Add(soldier.Id);
        }

        if (counts.GetValueOrDefault(RankCommander) == 0 && totalSoldiers >= PerRank(RankCommander) && Inspect(participants, RankColonel) is { } colonel)
        {
            // Only one colonel becomes the commander.
            Promote(colonel);
            promoted++;
            counts[RankCommander] = counts.GetValueOrDefault(RankCommander) + 1;
            counts[RankColonel] = counts.GetValueOrDefault(RankColonel) - 1;
        }
        foreach (var rank in new[] { RankColonel, RankCaptain, RankSergeant })
            while (totalSoldiers / PerRank(rank) > counts.GetValueOrDefault(rank))
            {
                if (Inspect(participants, rank - 1) is not { } best) break;
                Promote(best);
                promoted++;
                counts[rank] = counts.GetValueOrDefault(rank) + 1;
                counts[rank - 1] = counts.GetValueOrDefault(rank - 1) - 1;
            }
        return promoted > 0;
    }

    /// <summary><c>SavedGame::inspectSoldiers</c>: the soldier of the rank with the highest score above zero, who may be promoted further (the first of equal scores).</summary>
    private ActiveSoldier? Inspect(IReadOnlySet<int> participants, int rank)
    {
        var rules = _content.RuntimeRules;
        var highestScore = 0;
        ActiveSoldier? highest = null;
        foreach (var soldier in ActiveSoldiers())
        {
            var rankStrings = rules.Soldiers.GetRequiredValue(soldier.SoldierType).RankStrings;
            // A soldier at the highest rank his type defines has nobody above him to be promoted to.
            var matching = soldier.Personal.Rank == rank && BelowTopRank(rankStrings, rank);
            if (!matching) continue;
            var score = SoldierScore(soldier.Personal);
            if (score > highestScore && (!Options.FieldPromotions || participants.Contains(soldier.Id)))
            {
                highestScore = score;
                highest = soldier;
            }
        }
        return highest;
    }

    /// <summary><c>SavedGame::getSoldierScore</c>: the soldier's statistics, his missions and kills.</summary>
    private static int SoldierScore(SoldierPersonalState personal)
    {
        int Stat(string key) => personal.CurrentStats.GetValueOrDefault(key);
        var v1 = 2 * Stat("health") + 2 * Stat("stamina") + 4 * Stat("reactions") + 4 * Stat("bravery");
        var v2 = v1 + 3 * (Stat("tu") + 2 * Stat("firing"));
        var v3 = v2 + Stat("melee") + Stat("throwing") + Stat("strength");
        if (Stat("psiSkill") > 0) v3 += Stat("psiStrength") + 2 * Stat("psiSkill");
        return unchecked(v3 + 10 * (personal.Missions + personal.Kills));
    }
}

