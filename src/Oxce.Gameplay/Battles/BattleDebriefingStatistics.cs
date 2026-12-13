using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// <c>DebriefingState::init</c>'s rule part from the totals on (Phase 7 branch 7 S6): the score and the rating, the activity of the region and the country, the mission
/// statistics entry, the best-of awards, the soldiers' diaries and commendations, and the promotions. It runs after <see cref="ProcessAfterUnits"/>; the battle is deleted by
/// the command that runs the debriefing (S7).
/// </summary>
internal sealed partial class BattleDebriefing
{
    private bool _statisticsProcessed;
    private readonly List<CommendationAward> _soldiersCommended = [];
    private readonly List<int> _deadSoldiersCommended = [];

    /// <summary>The mission's score (the total of the lists' rows) and its rating text (<c>STR_RATING_OK</c>, the mod's own or "" for none).</summary>
    public int Total { get; private set; }

    public string Rating { get; private set; } = "";

    /// <summary>The score is above zero (<c>_positiveScore</c>: the debriefing's music).</summary>
    public bool PositiveScore { get; private set; }

    /// <summary>The entry added to the campaign's mission statistics, with its ID.</summary>
    public MissionStatisticSnapshot? MissionEntry { get; private set; }

    /// <summary>The commendations the living soldiers earned (<c>_soldiersCommended</c>, with what each was awarded) and the dead soldiers whose diaries were handled (<c>_deadSoldiersCommended</c>).</summary>
    public IReadOnlyList<CommendationAward> SoldiersCommended => _soldiersCommended;

    public IReadOnlyList<int> DeadSoldiersCommended => _deadSoldiersCommended;

    /// <summary>Some soldiers were promoted by the debriefing (<c>_promotions</c>: the promotions window shows).</summary>
    public bool Promotions { get; private set; }

    /// <summary>
    /// What the promotions need that the mod can leave at zero: a division by it (<c>handlePromotions</c>) would end the reference.
    /// It depends only on the content and the options, which cannot change during a battle (audit BA4), so
    /// <see cref="BattleGenerator.Refusal"/> refuses the start with it (audit BA3) and the debriefing's check is left for a
    /// battle loaded from a save.
    /// </summary>
    internal static CampaignReason? PromotionRulesReason(CampaignState campaign)
    {
        if (!campaign.Options.AutomaticPromotions) return null;
        var settings = campaign.Content.RuntimeRules.Campaign.Debriefing;
        var zero = settings.SoldiersPerSergeant == 0 ? "soldiersPerSergeant" : settings.SoldiersPerCaptain == 0 ? "soldiersPerCaptain" : settings.SoldiersPerColonel == 0 ? "soldiersPerColonel" : null;
        return zero is null ? null : new CampaignReason(DebriefingRefusalCode, $"The mod's {zero} is zero, and the promotions divide by it.");
    }

    /// <summary><c>DebriefingState::init</c> from the totals on, once, after <see cref="ProcessAfterUnits"/>.</summary>
    internal void ProcessStatistics()
    {
        if (_statisticsProcessed) throw new InvalidOperationException("The debriefing's statistics run once.");
        _statisticsProcessed = true;

        int total = 0, civiliansSaved = 0, civiliansDead = 0, aliensKilled = 0, aliensStunned = 0;
        foreach (var stat in _stats)
        {
            if (stat.Quantity == 0) continue;
            total = unchecked(total + stat.Score);
            switch (stat.Item)
            {
                case "STR_CIVILIANS_SAVED": civiliansSaved = stat.Quantity; break;
                case "STR_CIVILIANS_KILLED_BY_XCOM_OPERATIVES" or "STR_CIVILIANS_KILLED_BY_ALIENS": civiliansDead += stat.Quantity; break;
                case "STR_ALIENS_KILLED": aliensKilled += stat.Quantity; break;
                case "STR_LIVE_ALIENS_RECOVERED": aliensStunned += stat.Quantity; break;
            }
        }
        var valiantCrux = civiliansSaved != 0 && civiliansDead == 0 && Mission.Success;
        _campaign.AddActivityXcom(Site.RegionIndex, Site.CountryIndex, total);
        Total = total;
        Rating = RatingOf(total);
        PositiveScore = total > 0;

        // The entry is added before the diaries are updated, which read it; the injured soldiers' recovery does not change on the way.
        var injuries = new SortedDictionary<int, int>();
        foreach (var unit in _battle.Units)
            if (unit.SoldierId is { } id && _campaign.BattleSoldier(id) is { } soldier && DaysWounded(soldier.Personal) is var days && days != 0)
                injuries[id] = days;
        var entry = new MissionStatisticSnapshot(_campaign.MissionStatistics.Count, Mission.MarkerName, Mission.Region, Mission.Country, Mission.Type, Mission.Ufo,
            Mission.Success, total, _battle.GlobalShade, valiantCrux, Mission.LootValue)
        {
            MarkerId = Mission.MarkerId,
            Time = Mission.Time,
            Rating = Rating,
            AlienRace = Mission.AlienRace,
            InjuryList = injuries.Count == 0 ? MissionStatisticSnapshot.NoInjuryList : new System.Collections.ObjectModel.ReadOnlyDictionary<int, int>(injuries),
        };
        _campaign.AddMissionStatistics(entry);
        MissionEntry = entry;

        AwardBestOf(total);
        UpdateDiaries(aliensKilled, aliensStunned);

        if (!_campaign.Options.AutomaticPromotions) return;
        var participants = new HashSet<int>();
        foreach (var unit in _battle.Units)
        {
            if (unit.SoldierId is not { } id || _campaign.BattleSoldier(id) is null) continue;
            // A soldier needs to have done something during the mission with field promotions.
            if (_campaign.Options.FieldPromotions && !HasGainedAnyExperience(unit)) continue;
            participants.Add(id);
        }
        Promotions = _campaign.HandlePromotions(participants, _promoted);
    }

    /// <summary>The rating of a score: the five default texts, or the mod's with the highest score that the total reaches ("" when it reaches none).</summary>
    private string RatingOf(int total)
    {
        var ratings = _rules.Campaign.Debriefing.MissionRatings;
        if (ratings.Count != 0)
        {
            var rating = "";
            var best = int.MinValue;
            foreach (var pair in ratings)
                if (pair.Score > best && pair.Score <= total)
                {
                    best = pair.Score;
                    rating = pair.Text;
                }
            return rating;
        }
        return total switch { <= -200 => "STR_RATING_TERRIBLE", <= 0 => "STR_RATING_POOR", <= 200 => "STR_RATING_OK", <= 500 => "STR_RATING_GOOD", _ => "STR_RATING_EXCELLENT" };
    }

    /// <summary><c>Soldier::getWoundRecovery(0, 0)</c>: the days left, rounded up.</summary>
    private static int DaysWounded(SoldierPersonalState personal) => (int)Math.Ceiling(personal.Recovery);

    /// <summary><c>BattleUnit::hasGainedAnyExperience</c>: throwing counts only with the extended award system.</summary>
    private bool HasGainedAnyExperience(BattleUnit unit)
    {
        var experience = unit.Experience;
        return experience.Bravery != 0 || experience.Reactions != 0 || experience.Firing != 0 || experience.PsiSkill != 0 || experience.PsiStrength != 0 || experience.Melee != 0 ||
            _rules.Campaign.Combat.ExtendedExperienceAwardSystem && experience.Throwing != 0 || experience.Mana != 0;
    }

    /// <summary>The post-mortem kills of the dead soldiers, and the best of each rank and overall among the dead (<c>DebriefingState.cpp:611-701</c>).</summary>
    private void AwardBestOf(int total)
    {
        var bestId = new Dictionary<int, int>();
        var bestScore = new Dictionary<int, int>();
        var overallId = 0;
        var overall = 0;
        var entries = _campaign.MissionStatistics;
        foreach (var dead in _battle.Units)
        {
            if (dead.SoldierId is null || dead.Status != BattleUnitStatus.Dead || _campaign.BattleSoldier(dead.SoldierId.Value) is not { } soldier) continue;
            // A soldier who died on a turn killed more aliens afterwards (a kill he made after the turn something killed him is counted).
            var killTurn = -1;
            foreach (var killer in _battle.Units)
            {
                foreach (var kill in killer.Statistics.Kills)
                    if (kill.Id == dead.Id)
                    {
                        killTurn = kill.Turn;
                        break;
                    }
                if (killTurn != -1) break;
            }
            var postMortemKills = 0;
            if (killTurn != -1)
                foreach (var kill in dead.Statistics.Kills)
                    if (kill.Turn > killTurn && kill.Faction == (int)BattleFaction.Hostile) postMortemKills++;
            _campaign.ChangeSoldier(dead.SoldierId.Value, personal => personal with { Diary = personal.Diary.WithCounter("postMortemKills", postMortemKills) });

            var rank = soldier.Personal.Rank;
            // Rookies don't get the best-of awards.
            if (rank == 0) continue;
            foreach (var (id, personal) in _campaign.DeadSoldiersWithDiaries().ToArray())
            {
                var score = SoldierDiaryUpdates.ScoreTotal(personal.Diary, entries);
                // This mission's score is not in his diary yet.
                if (id == dead.Id) score = unchecked(score + total);
                if (score > bestScore.GetValueOrDefault(rank))
                {
                    bestId[rank] = dead.Id;
                    bestScore[rank] = score;
                    if (score > overall)
                    {
                        overallId = dead.Id;
                        overall = score;
                    }
                }
            }
        }
        foreach (var dead in _battle.Units)
        {
            if (dead.SoldierId is null || dead.Status != BattleUnitStatus.Dead || _campaign.BattleSoldier(dead.SoldierId.Value) is not { } soldier) continue;
            var rank = soldier.Personal.Rank;
            // An ID of 0 matches a rank with no best soldier, as the reference's zeroed arrays do.
            if (dead.Id == bestId.GetValueOrDefault(rank))
                _campaign.ChangeSoldier(dead.SoldierId.Value, personal => personal with { Diary = personal.Diary.WithCounter("bestOfRank", bestScore.GetValueOrDefault(rank)) });
            if (dead.Id == overallId)
                _campaign.ChangeSoldier(dead.SoldierId.Value, personal => personal with { Diary = personal.Diary.WithCounter("bestSoldier", overall) });
        }
    }

    /// <summary>Each soldier's crosses, medal, wounds and stat growth, then his diary and commendations (<c>DebriefingState.cpp:703-782</c>).</summary>
    private void UpdateDiaries(int aliensKilled, int aliensStunned)
    {
        var rules = _rules;
        var counts = new DiaryRuleCounts(rules.Ufos.Rules.Count, rules.AlienDeployments.Rules.Count, rules.Countries.Rules.Count);
        foreach (var unit in _battle.Units)
        {
            if (unit.SoldierId is not { } id || _campaign.BattleSoldier(id) is not { } soldier) continue;
            var statistics = unit.Statistics;
            var alienKills = 0;
            var alienStuns = 0;
            foreach (var kill in statistics.Kills)
            {
                if (kill.Faction == (int)BattleFaction.Hostile && kill.Status == (int)BattleUnitStatus.Dead) alienKills++;
                if (kill.Faction == (int)BattleFaction.Hostile && kill.Status == (int)BattleUnitStatus.Unconscious) alienStuns++;
            }
            _campaign.ChangeSoldier(id, personal => personal with { Stuns = unchecked(personal.Stuns + alienStuns) });
            if (aliensKilled != 0 && aliensKilled == alienKills && Mission.Success && aliensStunned == alienStuns) statistics = statistics with { NikeCross = true };
            if (aliensStunned != 0 && aliensStunned == alienStuns && Mission.Success && aliensKilled == 0) statistics = statistics with { MercyCross = true };
            var days = DaysWounded(soldier.Personal);

            // The Martyr Medal: the aliens killed on the turn he died, up to ten.
            if (unit.MurdererId == unit.Id && statistics.Kills.Count != 0)
            {
                var martyrTurn = -1;
                foreach (var kill in statistics.Kills)
                    if (kill.Id == unit.Id)
                    {
                        martyrTurn = kill.Turn;
                        break;
                    }
                var martyrKills = statistics.Kills.Count(kill => kill.Turn == martyrTurn && kill.Faction == (int)BattleFaction.Hostile);
                if (martyrKills > 0) statistics = statistics with { Martyr = Math.Min(martyrKills, 10) };
            }
            // The diary takes the kills below; the unit keeps them with their battle turns (the reference clears them after makeTurnUnique), so nothing after this reads unit.Statistics.Kills.
            unit.Statistics = statistics;

            // The change since the soldier's start: the stats of the soldier as he stands now (the debriefing's training included).
            var current = _campaign.BattleSoldier(id)!.Personal;
            var delta = BattleUnitStats.Keys.ToDictionary(static key => key, key => current.CurrentStats.GetValueOrDefault(key) - current.InitialStats.GetValueOrDefault(key), StringComparer.Ordinal);
            var outcome = new DiaryUnitOutcome(days, _killedInAction.Contains(id), _missingInAction.Contains(id), delta);
            _campaign.ChangeSoldier(id, personal => personal with { Diary = SoldierDiaryUpdates.Update(personal.Diary, statistics, outcome, _campaign.MissionStatistics, counts) });

            var awarded = _campaign.ManageCommendations(id, soldier.SoldierType);
            if (!outcome.MissingInAction && !outcome.KilledInAction)
                _soldiersCommended.AddRange(awarded.Select(award => new CommendationAward(id, award.RuleId, award.Noun, award.DecorationLevel)));
            else _deadSoldiersCommended.Add(id);
        }
    }
}
