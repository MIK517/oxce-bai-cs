using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleDebriefingTests;
using static Oxce.CompatibilityTests.BattleOutcomeTestSupport;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S6: <c>DebriefingState::init</c> from the totals on (<c>DebriefingState.cpp:517-815</c>) on the arena of the abort tests: the rating, the region's and country's activity, the mission
/// statistics entry, the best-of awards, the crosses and the martyr medal, the soldiers' diaries and commendations, and the promotions.
/// </summary>
public sealed class BattleDebriefingStatisticsTests
{
    private const string Medal = "\ncommendations:\n  - type: STR_MEDAL_FIRST\n    criteria: {totalMissions: [1]}\n";

    private static Arena Open(string extra = "", Func<CampaignSnapshot, CampaignSnapshot>? adjust = null, Func<string, string>? edit = null, int alienValue = 0) =>
        Areas("ABORT_PLAIN", rules: text => (edit ?? (static rules => rules))(WithAlien(text + "\n" + Soldiers + extra, alienValue)), adjust: adjust);

    private static string WithAlien(string rules, int value) => value == 0 ? rules : Replaced(rules, "  - type: ALIEN\n    armor", $"  - type: ALIEN\n    value: {value}\n    armor");

    private static BattleDebriefing Done(Arena arena, bool abort = false) => RunDebriefing(arena, DebriefStage.Statistics, abort);

    private static BattleUnitKillSnapshot Kill(int id, int turn, BattleUnitStatus status = BattleUnitStatus.Dead, BattleFaction faction = BattleFaction.Hostile, int mission = 0) =>
        new() { Id = id, Turn = turn, Status = (int)status, Faction = (int)faction, Mission = mission };

    // ---- the score ----

    [Theory]
    [InlineData(-300, "STR_RATING_TERRIBLE")]
    [InlineData(-200, "STR_RATING_TERRIBLE")]
    [InlineData(-199, "STR_RATING_POOR")]
    [InlineData(0, "STR_RATING_POOR")]
    [InlineData(1, "STR_RATING_OK")]
    [InlineData(200, "STR_RATING_OK")]
    [InlineData(201, "STR_RATING_GOOD")]
    [InlineData(500, "STR_RATING_GOOD")]
    [InlineData(501, "STR_RATING_EXCELLENT")]
    public void TheRatingFollowsTheScoreAtEachThresholdOfTheDefaults(int score, string rating)
    {
        var arena = Open(alienValue: score == 0 ? 0 : score);
        if (score != 0) KillByXcom(arena.Alien);
        var debriefing = Done(arena);
        Assert.Equal((score, rating, rating, score), (debriefing.Total, debriefing.Rating, debriefing.MissionEntry!.Rating, debriefing.MissionEntry.Score));
        Assert.Equal(score > 0, debriefing.PositiveScore);
    }

    [Theory]
    [InlineData(150, "STR_B")]
    [InlineData(100, "STR_B")]
    [InlineData(99, "STR_A")]
    [InlineData(0, "STR_A")]
    [InlineData(-5, "")]
    public void AModsRatingsReplaceTheDefaultsAndTheHighestScoreTheTotalReachesWins(int score, string rating)
    {
        var arena = Open("\nmissionRatings: {100: STR_B, 0: STR_A}\n", alienValue: score);
        KillByXcom(arena.Alien);
        Assert.Equal(rating, Done(arena).MissionEntry!.Rating);
    }

    [Fact]
    public void TheMissionStatisticsEntryHoldsThePlaceTheScoreAndTheActivityGoesToTheRegionAndTheCountry()
    {
        var arena = Landed(rules: static rules => WithAlien(rules + "\n" + Soldiers, 40));
        KillByXcom(arena.Alien);
        var before = arena.Campaign.Capture();
        var debriefing = Done(arena);
        var after = arena.Campaign.Capture();

        var entry = Assert.Single(after.MissionStatistics);
        Assert.Equal(debriefing.MissionEntry, entry);
        Assert.Equal((0, "REGION", "COUNTRY", 40, "STR_RATING_OK", true, arena.Battle.GlobalShade), (entry.Id, entry.Region, entry.Country, entry.Score, entry.Rating, entry.Success, entry.Daylight));
        Assert.Equal((debriefing.Mission.Ufo, debriefing.Mission.AlienRace, debriefing.Mission.Time), (entry.Ufo, entry.AlienRace, entry.Time));
        Assert.Equal(before.Regions.Single(static region => region.RuleId == "REGION").ActivityXcom[^1] + 40, after.Regions.Single(static region => region.RuleId == "REGION").ActivityXcom[^1]);
        Assert.Equal(before.Countries.Single(static country => country.RuleId == "COUNTRY").ActivityXcom[^1] + 40, after.Countries.Single(static country => country.RuleId == "COUNTRY").ActivityXcom[^1]);
    }

    [Fact]
    public void ThePlacesRowsMakeAValiantCruxOnlyWhenCiviliansAreSavedAndNoneDies()
    {
        var arena = Open();
        var civilian = Xcom(arena, 60, 21, 21);
        (civilian.OriginalFaction, civilian.Faction) = (BattleFaction.Neutral, BattleFaction.Neutral);
        Assert.True(Done(arena).MissionEntry!.ValiantCrux);

        var failed = Open();
        var dead = Xcom(failed, 60, 21, 21);
        (dead.OriginalFaction, dead.Faction, dead.Status, dead.KilledBy) = (BattleFaction.Neutral, BattleFaction.Neutral, BattleUnitStatus.Dead, (int)BattleFaction.Hostile);
        var saved = Xcom(failed, 61, 22, 21);
        (saved.OriginalFaction, saved.Faction) = (BattleFaction.Neutral, BattleFaction.Neutral);
        Assert.False(Done(failed).MissionEntry!.ValiantCrux);
    }

    // ---- the soldiers' diaries ----

    [Fact]
    public void ASoldiersDiaryTakesTheBattlesKillsMissionAndCountersAndHisKillsTurnsBecomeUniqueAcrossMissions()
    {
        var arena = Open(Medal, alienValue: 25);
        KillByXcom(arena.Alien);
        var soldier = arena.Soldier;
        soldier.Statistics = soldier.Statistics with
        {
            Kills = [Kill(arena.Alien.Id, 4, mission: 2)],
            ShotAtCounter = 25,
            HitCounter = 12,
            ShotByFriendlyCounter = 1,
            ShotFriendlyCounter = 2,
            LongDistanceHitCounter = 3,
            LowAccuracyHitCounter = 4,
            ShotsFiredCounter = 9,
            ShotsLandedCounter = 6,
            WasUnconscious = true,
            WoundsHealed = 5,
            AppliedStimulant = 3,
            AppliedPainKill = 4,
            RevivedSoldier = 1,
            RevivedHostile = 2,
            RevivedNeutral = 3,
            SlaveKills = 7,
        };
        var debriefing = Done(arena);

        var diary = Personal(arena, soldier).Diary;
        var kill = Assert.Single(diary.Kills);
        // The turn is the battle's plus 300 for each mission before it: the mission number the kill carries.
        Assert.Equal((arena.Alien.Id, 604), (kill.Id, kill.Turn));
        Assert.Equal([0], diary.MissionIds);
        // A won mission with an alien the soldier killed: the Nike cross.
        var expected = new Dictionary<string, int>
        {
            ["shotAtCounterTotal"] = 25,
            ["shotAtCounter10in1Mission"] = 2,
            ["hitCounterTotal"] = 12,
            ["hitCounter5in1Mission"] = 2,
            ["totalShotByFriendlyCounter"] = 1,
            ["totalShotFriendlyCounter"] = 2,
            ["longDistanceHitCounterTotal"] = 3,
            ["lowAccuracyHitCounterTotal"] = 4,
            ["shotsFiredCounterTotal"] = 9,
            ["shotsLandedCounterTotal"] = 6,
            ["unconciousTotal"] = 1,
            ["woundsHealedTotal"] = 5,
            ["revivedUnitTotal"] = 6,
            ["revivedSoldierTotal"] = 1,
            ["revivedHostileTotal"] = 2,
            ["revivedNeutralTotal"] = 3,
            ["wholeMedikitTotal"] = 3,
            ["slaveKillsTotal"] = 7,
            ["allAliensKilledTotal"] = 1,
        };
        foreach (var (key, value) in expected) Assert.Equal((key, value), (key, diary.Counter(key)));
        Assert.Equal(0, Personal(arena, soldier).Stuns);
        Assert.NotNull(debriefing.MissionEntry);
    }

    private static Arena AlienArena(int alienValue = 0) => Open("\nfacilities:\n  - type: PRISON\n    mapName: LOGISTICS\n    aliens: 2\nresearch:\n  - name: ALIEN\n    cost: 1\n",
        adjust: WithPrisonFacility,
        edit: static rules => Replaced(rules, "  - type: AMP\n", "  - type: AMP\n  - type: ALIEN\n    liveAlien: true\n    prisonType: 0\n"), alienValue: alienValue);

    [Fact]
    public void TheMercyCrossNeedsEveryAlienRecoveredAliveToBeTheSoldiersStunAndNoneKilledAndAStunIsCounted()
    {
        var arena = AlienArena();
        arena.Alien.Faction = BattleFaction.Player;
        arena.Soldier.Statistics = arena.Soldier.Statistics with { Kills = [Kill(arena.Alien.Id, 2, BattleUnitStatus.Unconscious)] };
        var debriefing = Done(arena);
        var personal = Personal(arena, arena.Soldier);
        // One live alien recovered (a controlled one) and one stun of his: the cross, and the stun count grows by his stuns.
        Assert.Equal((1, 1, 0), (debriefing.Stats.First(static stat => stat.Item == "STR_LIVE_ALIENS_RECOVERED").Quantity, personal.Diary.Counter("allAliensStunnedTotal"), personal.Diary.Counter("allAliensKilledTotal")));
        Assert.Equal(1, personal.Stuns);

        var other = AlienArena();
        other.Alien.Faction = BattleFaction.Player;
        // A stun that is not the recovered alien's is no cross: the counts differ.
        other.Soldier.Statistics = other.Soldier.Statistics with { Kills = [Kill(7, 2, BattleUnitStatus.Unconscious), Kill(8, 3, BattleUnitStatus.Unconscious)] };
        Done(other);
        Assert.Equal((0, 2), (Personal(other, other.Soldier).Diary.Counter("allAliensStunnedTotal"), Personal(other, other.Soldier).Stuns));
    }

    [Fact]
    public void AnAliensKillCountEqualToTheRowsMakesTheNikeCrossOnlyWhenTheMissionWasWon()
    {
        foreach (var abort in new[] { false, true })
        {
            var arena = Open(alienValue: 5);
            KillByXcom(arena.Alien);
            // The soldier stands in the exit so that he returns from an abort; a failed abort (the objectives stand) is no success.
            if (abort) arena.Stand(arena.Soldier, 13, 12, 2);
            arena.Soldier.Statistics = arena.Soldier.Statistics with { Kills = [Kill(arena.Alien.Id, 2)] };
            var debriefing = Done(arena, abort);
            Assert.Equal(abort ? (false, 0) : (true, 1), (debriefing.Mission.Success, Personal(arena, arena.Soldier).Diary.Counter("allAliensKilledTotal")));
        }
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(12, 10)]
    public void TheMartyrMedalCountsTheAliensKilledOnTheTurnTheSoldierDiedUpToTen(int kills, int medal)
    {
        var arena = Open();
        var soldier = arena.Soldier;
        soldier.Status = BattleUnitStatus.Dead;
        soldier.MurdererId = soldier.Id;
        // The turn he died on is the one his own death is recorded on; the hostile kills made on it count, those on another turn do not.
        soldier.Statistics = soldier.Statistics with
        {
            Kills = [Kill(soldier.Id, 4, faction: BattleFaction.Player), .. Enumerable.Range(0, kills).Select(index => Kill(100 + index, 4)), Kill(200, 5)],
        };
        Assert.True(arena.Campaign.KillSoldierInBattle(soldier.SoldierId!.Value, new BattleUnitKillSnapshot()));
        Done(arena);
        Assert.Equal(medal, Assert.Single(arena.Campaign.Capture().DeadSoldiers).Soldier.Personal!.Diary.Counter("martyrKillsTotal"));
    }

    [Fact]
    public void AWoundedSoldiersDaysAreTheMissionsInjuryAndTheDiarysWoundCounters()
    {
        var arena = Open();
        arena.Soldier.Health = 60;
        var debriefing = Done(arena);
        var personal = Personal(arena, arena.Soldier);
        var days = (int)Math.Ceiling(personal.Recovery);
        Assert.InRange(days, 1, 100);
        Assert.Equal(days, debriefing.MissionEntry!.InjuryList[arena.Soldier.SoldierId!.Value]);
        Assert.Equal((days, 1), (personal.Diary.Counter("daysWoundedTotal"), personal.Diary.Counter("timesWoundedTotal")));
    }

    [Fact]
    public void ANoWoundLeavesNoInjuryListAndTheStatGrowthIsTheChangeSinceTheSoldiersStart()
    {
        var arena = Open(adjust: WithSoldier(static personal => personal with
        {
            InitialStats = new Dictionary<string, short> { ["tu"] = 40, ["bravery"] = 30, ["firing"] = 50, ["health"] = 30 },
            CurrentStats = new Dictionary<string, short> { ["tu"] = 50, ["bravery"] = 60, ["firing"] = 55, ["health"] = 38, ["psiSkill"] = 2 },
        }));
        var debriefing = Done(arena);
        Assert.Empty(debriefing.MissionEntry!.InjuryList);
        // tu 10, bravery 30 / 10, firing 5, health 8, psiSkill 2; the bravery gain is the whole 30.
        var diary = Personal(arena, arena.Soldier).Diary;
        Assert.Equal((10 + 3 + 5 + 8 + 2, 30), (diary.Counter("statGainTotal"), diary.Counter("braveryGainTotal")));
    }

    [Fact]
    public void ADeadSoldiersDiaryCountsHisDeathAndOneMissingHisAbsence()
    {
        var arena = Open(Medal);
        arena.Soldier.Status = BattleUnitStatus.Dead;
        Assert.True(arena.Campaign.KillSoldierInBattle(arena.Soldier.SoldierId!.Value, new BattleUnitKillSnapshot()));
        var debriefing = Done(arena);
        var dead = Assert.Single(arena.Campaign.Capture().DeadSoldiers).Soldier.Personal!;
        Assert.Equal((1, 0), (dead.Diary.Counter("killedInAction"), dead.Diary.Counter("missingInAction")));
        // The dead soldier's diary is handled for commendations, but a medal he earns is not announced with the living.
        var named = Assert.Single(debriefing.DeadSoldiersCommended);
        Assert.Equal((arena.Soldier.SoldierId!.Value, dead.Name, "STR_ROOKIE"), (named.SoldierId, named.Name, named.Rank));
        Assert.Equal(("STR_MEDAL_FIRST", "STR_AWARD_0"), (Assert.Single(named.Awards).Commendation, named.Awards[0].LevelName));
        Assert.Empty(debriefing.SoldiersCommended);
        Assert.Contains(new SoldierCommendation("STR_MEDAL_FIRST", "noNoun", 0), dead.Commendations);
    }

    [Fact]
    public void ASoldierLeftBehindByAnAbortHasTheMissingCounter()
    {
        var arena = Open();
        // The aborted battle leaves him outside the exit.
        arena.Stand(arena.Soldier, 20, 20, 2);
        var debriefing = Done(arena, abort: true);
        var dead = Assert.Single(arena.Campaign.Capture().DeadSoldiers).Soldier.Personal!;
        Assert.Equal((0, 1), (dead.Diary.Counter("killedInAction"), dead.Diary.Counter("missingInAction")));
        // Without a medal the window of the lost names the soldier all the same.
        var named = Assert.Single(debriefing.DeadSoldiersCommended);
        Assert.Equal((arena.Soldier.SoldierId!.Value, 0), (named.SoldierId, named.Awards.Count));
    }

    [Fact]
    public void ASurvivorWhoEarnsACommendationIsAnnouncedWithItsAwards()
    {
        var arena = Open(Medal);
        var debriefing = Done(arena);
        var soldier = Assert.Single(debriefing.SoldiersCommended);
        Assert.Equal((arena.Soldier.SoldierId!.Value, Personal(arena, arena.Soldier).Name), (soldier.SoldierId, soldier.Name));
        Assert.Equal(new CommendationAward("STR_MEDAL_FIRST", "noNoun", 0, "STR_AWARD_0", HasArticle: false, IsLastRule: false), Assert.Single(soldier.Awards));
        Assert.Contains(new SoldierCommendation("STR_MEDAL_FIRST", "noNoun", 0), Personal(arena, arena.Soldier).Commendations);
        Assert.Empty(debriefing.DeadSoldiersCommended);
    }

    /// <summary>What the windows of medals show of an award: the level without those that ask for the same, the article where its research is done, whether the mod has no medal after it, and the kills of the diary.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAwardHasItsLevelsNameItsArticleAndItsPlaceAndTheSoldierItsKills(bool researched)
    {
        var arena = Open("\ncommendations:\n  - type: STR_MEDAL_Z\n    criteria: {totalMissions: [1, 1, 5]}\nresearch:\n  - name: STR_OPENS\nufopaedia:\n  - id: STR_MEDAL_Z\n    type_id: 9\n    requires: [STR_OPENS]\n",
            snapshot => researched ? snapshot with { CompletedResearch = [.. snapshot.CompletedResearch, "STR_OPENS"] } : snapshot);
        arena.Soldier.Statistics = arena.Soldier.Statistics with { Kills = [Kill(100, 2), Kill(101, 2, BattleUnitStatus.Unconscious), Kill(102, 2, faction: BattleFaction.Neutral)] };
        var soldier = Assert.Single(Done(arena).SoldiersCommended);
        Assert.Equal(new CommendationAward("STR_MEDAL_Z", "noNoun", 1, "STR_AWARD_0", researched, IsLastRule: true), Assert.Single(soldier.Awards));
        Assert.Equal(1, soldier.Kills);
    }

    /// <summary>What <c>Ufopaedia::openArticle</c> opens by the medal's name: its article, the one with <c>_UC</c> or one that needs it, if the Ufopaedia lists it. The medal was awarded just now, which shows a hidden one's.</summary>
    [Theory]
    [InlineData("id: STR_MEDAL_FIRST", true)]
    [InlineData("id: STR_MEDAL_FIRST_UC", true)]
    [InlineData("id: STR_OTHER", false)]
    [InlineData("id: STR_OTHER, requires: [STR_MEDAL_FIRST]", false)]
    [InlineData("id: STR_OTHER, requires: [STR_MEDAL_FIRST]", true, "STR_MEDAL_FIRST")]
    [InlineData("id: STR_MEDAL_FIRST, section: STR_NOT_AVAILABLE", false)]
    [InlineData("id: STR_MEDAL_FIRST, section: STR_COMMENDATIONS_UC, hiddenCommendation: true", true)]
    [InlineData("id: STR_MEDAL_FIRST, section: STR_COMMENDATIONS_UC, hiddenCommendation: true, title: STR_MEDAL_NOBODYS", false)]
    [InlineData("id: STR_MEDAL_FIRST, section: STR_COMMENDATIONS_UC, hiddenCommendation: true, title: STR_MEDAL_NOBODYS", true, "", true)]
    [InlineData("id: STR_MEDAL_FIRST, section: STR_OTHERS, hiddenCommendation: true", false)]
    public void AMedalsNameOpensTheArticleThatTheUfopaediaFindsByIt(string article, bool opens, string researched = "", bool debug = false)
    {
        var arena = Open(Medal + "ufopaedia:\n  - {type_id: 9, " + article + "}\n",
            snapshot => snapshot with { DebugMode = debug, CompletedResearch = researched.Length == 0 ? snapshot.CompletedResearch : [.. snapshot.CompletedResearch, researched] });
        Assert.Equal(opens, Assert.Single(Assert.Single(Done(arena).SoldiersCommended).Awards).HasArticle);
    }

    /// <summary><c>Ufopaedia::isAwardedCommendation</c> looks at the dead too: a hidden medal that only a lost soldier has opens its article in the window of the lost.</summary>
    [Theory]
    [InlineData("", true)]
    [InlineData(", title: STR_MEDAL_NOBODYS", false)]
    public void AHiddenMedalThatOnlyALostSoldierHasOpensItsArticle(string title, bool opens)
    {
        var arena = Open(Medal + "ufopaedia:\n  - {type_id: 9, id: STR_MEDAL_FIRST, section: STR_COMMENDATIONS_UC, hiddenCommendation: true" + title + "}\n");
        arena.Soldier.Status = BattleUnitStatus.Dead;
        Assert.True(arena.Campaign.KillSoldierInBattle(arena.Soldier.SoldierId!.Value, new BattleUnitKillSnapshot()));
        var debriefing = Done(arena);
        Assert.Empty(debriefing.SoldiersCommended);
        Assert.Equal(opens, Assert.Single(Assert.Single(debriefing.DeadSoldiersCommended).Awards).HasArticle);
    }

    /// <summary><c>Mod::newSave</c> makes the starting medal old when it gives it: no window of medals has it, neither with the soldier's next ones nor for the dead.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void TheStartingMedalIsNeverShown(bool earns, bool dies)
    {
        const string starting = "\n  - type: STR_MEDAL_ORIGINAL8_NAME\n    criteria: {totalMissions: [500]}\n";
        var arena = Open(earns ? Medal + starting[1..] : "\ncommendations:" + starting, WithSoldier(static personal => personal with { Commendations = [new("STR_MEDAL_ORIGINAL8_NAME", "NoNoun", 0)] }));
        if (dies)
        {
            arena.Soldier.Status = BattleUnitStatus.Dead;
            Assert.True(arena.Campaign.KillSoldierInBattle(arena.Soldier.SoldierId!.Value, new BattleUnitKillSnapshot()));
        }
        var debriefing = Done(arena);
        var shown = dies ? debriefing.DeadSoldiersCommended : debriefing.SoldiersCommended;
        // The window of the dead names the soldier without a medal too.
        Assert.Equal(dies || earns ? 1 : 0, shown.Count);
        Assert.Equal(earns ? ["STR_MEDAL_FIRST"] : [], shown.SelectMany(static soldier => soldier.Awards).Select(static award => award.Commendation));
    }

    [Theory]
    [InlineData(0, "STR_AWARD_0", 1, 2, 3)]
    [InlineData(2, "STR_AWARD_2", 1, 2, 3)]
    [InlineData(2, "STR_AWARD_1", 1, 1, 3)]
    [InlineData(4, "STR_AWARD_2", 1, 1, 3, 3, 4)]
    [InlineData(1, "STR_AWARD_1", 1, 2, 2)]
    [InlineData(6, "STR_AWARD_5", 1, 1)]
    [InlineData(0, "STR_AWARD_-1", -2, 1)]
    [InlineData(3, "STR_AWARD_3")]
    public void ALevelsNameLeavesOutTheLevelsThatAskForAsMuchAsTheOneBefore(int level, string name, params int[] needed)
    {
        var rule = new Mods.Rulesets.Runtime.RuntimeCommendationRule([]) { Criteria = needed.Length == 0 ? [] : [new("kills", needed), new("other", [1, 1, 1, 1])] };
        Assert.Equal(name, SoldierCommendations.LevelName(rule, level));
    }

    // ---- the best of the dead ----

    [Theory]
    [InlineData(2, true)]
    [InlineData(0, false)]
    public void ADeadSoldierWhoScoredMostAmongTheDeadOfHisRankGetsTheBestOfAwardsButARookieDoesNot(int rank, bool awarded)
    {
        var arena = Open(adjust: WithSoldier(personal => personal with { Rank = rank }), alienValue: 40);
        KillByXcom(arena.Alien);
        var soldier = arena.Soldier;
        soldier.Status = BattleUnitStatus.Dead;
        Assert.True(arena.Campaign.KillSoldierInBattle(soldier.SoldierId!.Value, new BattleUnitKillSnapshot()));
        var debriefing = Done(arena);
        var dead = Assert.Single(arena.Campaign.Capture().DeadSoldiers).Soldier.Personal!;
        // His diary has not got this mission yet: its score is added to his total, which is the mission's own (the alien's 40, less 21 for the soldier: 20 and a sergeant's 1).
        Assert.Equal(rank == 0 ? 20 : 19, debriefing.Total);
        Assert.Equal(awarded ? (19, 19) : (0, 0), (dead.Diary.Counter("bestOfRank"), dead.Diary.Counter("bestSoldier")));
    }

    [Fact]
    public void TheBestOfCountsEveryDeadSoldiersScoreAndTheKillsAfterTheDeathArePostMortem()
    {
        var arena = Open(adjust: WithSoldier(static personal => personal with { Rank = 2 }), alienValue: 40);
        KillByXcom(arena.Alien);
        var soldier = arena.Soldier;
        soldier.Status = BattleUnitStatus.Dead;
        // Something killed him on turn 3; his own hostile kills on turn 5 and 6 came after, the one on turn 2 before.
        arena.Alien.Statistics = arena.Alien.Statistics with { Kills = [Kill(soldier.Id, 3, faction: BattleFaction.Player)] };
        soldier.Statistics = soldier.Statistics with { Kills = [Kill(100, 2), Kill(101, 5), Kill(102, 6), Kill(103, 7, faction: BattleFaction.Neutral)] };
        Assert.True(arena.Campaign.KillSoldierInBattle(soldier.SoldierId!.Value, new BattleUnitKillSnapshot()));
        Done(arena);
        Assert.Equal(2, Assert.Single(arena.Campaign.Capture().DeadSoldiers).Soldier.Personal!.Diary.Counter("postMortemKills"));
    }

    // ---- the promotions ----

    private static Arena Promoting(string per = "soldiersPerSergeant: 1", Func<CampaignSnapshot, CampaignSnapshot>? adjust = null)
    {
        var arena = Open("\n" + per + "\n", adjust: adjust);
        arena.Soldier.Experience = arena.Soldier.Experience with { Firing = 3 };
        return arena;
    }

    [Fact]
    public void ASoldierIsPromotedWhenTheNumbersCallForTheRankAndHeIsTheBestOfTheRankBelow()
    {
        var arena = Promoting(adjust: WithSoldier(static personal => personal with { Rank = 1 }));
        var debriefing = Done(arena);
        Assert.Equal((true, 2), (debriefing.Promotions, Personal(arena, arena.Soldier).Rank));
        Assert.Equal([arena.Soldier.SoldierId!.Value], debriefing.Promoted);
    }

    [Fact]
    public void ARookiesPromotionByTheMissionAndTheHigherPromotionsAreOneRankEach()
    {
        var arena = Promoting();
        var debriefing = Done(arena);
        // The mission makes a squaddie of the rookie (not announced); the soldiers per sergeant then make him a sergeant.
        Assert.Equal((true, 2), (debriefing.Promotions, Personal(arena, arena.Soldier).Rank));
    }

    [Fact]
    public void OnlyOneColonelBecomesTheCommanderWhenThereIsNoneAndEnoughSoldiers()
    {
        var arena = Promoting("soldiersPerCommander: 1", WithSoldier(static personal => personal with { Rank = 4 }));
        var debriefing = Done(arena);
        Assert.Equal((true, 5), (debriefing.Promotions, Personal(arena, arena.Soldier).Rank));
    }

    [Fact]
    public void FieldPromotionsPassOverASoldierWhoGainedNoExperienceAndNoAutomaticPromotionsPromoteNobody()
    {
        var idle = Promoting(adjust: WithOptions(static options => options with { FieldPromotions = true }, WithSoldier(static personal => personal with { Rank = 1 })));
        idle.Soldier.Experience = idle.Soldier.Experience with { Firing = 0 };
        Assert.False(Done(idle).Promotions);
        Assert.Equal(1, Personal(idle, idle.Soldier).Rank);

        var busy = Promoting(adjust: WithOptions(static options => options with { FieldPromotions = true }, WithSoldier(static personal => personal with { Rank = 1 })));
        Assert.Equal((true, 2), (Done(busy).Promotions, Personal(busy, busy.Soldier).Rank));

        var off = Promoting(adjust: WithOptions(static options => options with { AutomaticPromotions = false }, WithSoldier(static personal => personal with { Rank = 1 })));
        Assert.Equal((false, 1), (Done(off).Promotions, Personal(off, off.Soldier).Rank));
    }

    [Fact]
    public void ASoldiersPerRankOfZeroIsRefusedBeforeAnythingChangesUnlessThePromotionsAreOff()
    {
        var (campaign, battle) = Reloaded("\nsoldiersPerCaptain: 0\n", promotions: true);
        var refusal = BattleDebriefing.Refusal(campaign, battle);
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, refusal!.Code);

        var (off, offBattle) = Reloaded("\nsoldiersPerCaptain: 0\n", promotions: false);
        Assert.Null(BattleDebriefing.Refusal(off, offBattle));
    }

    /// <summary>
    /// A battle with a zero soldiers per rank cannot start with automatic promotions (audit BA3); the debriefing's check is
    /// left for one loaded from a save that has them on, made here by starting without them and reloading with them.
    /// </summary>
    private static (CampaignState Campaign, BattleState Battle) Reloaded(string extra, bool promotions)
    {
        var arena = Open(extra, WithOptions(static options => options with { AutomaticPromotions = false }));
        var snapshot = arena.Campaign.Capture();
        snapshot = snapshot with { Options = snapshot.Options with { AutomaticPromotions = promotions } };
        var campaign = CampaignState.Restore(snapshot, arena.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), arena.Campaign.BattleTerrainFiles);
        return (campaign, BattleScenario.Battle(campaign));
    }

    [Fact]
    public void TheStatisticsRunOnce()
    {
        var arena = Open();
        var debriefing = Done(arena);
        Assert.Throws<InvalidOperationException>(debriefing.ProcessStatistics);
    }

    // ---- the diary's rules ----

    [Fact]
    public void TheDiaryNotesAllUfosMissionTypesAndCountriesWhenTheSoldierHasBeenEverywhere()
    {
        MissionStatisticSnapshot Entry(int id, string type, string ufo, string country) =>
            new(id, "", "REGION", country, type, ufo, true, 0, 0, false, 0);
        var all = new[] { Entry(0, "STR_A", "UFO_1", "C1"), Entry(1, "STR_B", "UFO_2", "C2"), Entry(2, "STR_C", "NO_UFO", "STR_UNKNOWN") };
        var outcome = new DiaryUnitOutcome(0, false, false, new Dictionary<string, int>());
        // The three missions have three UFOs (one is none), three types and three countries (one is unknown): three UFO rules, five deployment rules (the reference leaves two out) and two country rules (and the unknown one).
        var diary = SoldierDiaryUpdates.Update(new SoldierDiaryState { MissionIds = [0, 1] }, BattleUnitStatisticsSnapshot.Empty, outcome, all, new DiaryRuleCounts(3, 5, 2));
        Assert.Equal([0, 1, 2], diary.MissionIds);
        Assert.Equal((1, 1, 1), (diary.Counter("allUFOs"), diary.Counter("allMissionTypes"), diary.Counter("globeTrotter")));

        var partial = SoldierDiaryUpdates.Update(new SoldierDiaryState { MissionIds = [0] }, BattleUnitStatisticsSnapshot.Empty, outcome, all, new DiaryRuleCounts(5, 5, 5));
        Assert.Equal((0, 0, 0), (partial.Counter("allUFOs"), partial.Counter("allMissionTypes"), partial.Counter("globeTrotter")));
    }

    [Fact]
    public void TheScoreTotalAddsTheScoreOfEachMissionOnTheDiarysList()
    {
        MissionStatisticSnapshot Entry(int id, int score) => new(id, "", "R", "C", "T", "NO_UFO", true, score, 0, false, 0);
        Assert.Equal(15, SoldierDiaryUpdates.ScoreTotal(new SoldierDiaryState { MissionIds = [0, 2] }, [Entry(0, 5), Entry(1, 100), Entry(2, 10)]));
    }

    // ---- the promotions among several soldiers ----

    private const string Caps = "statCaps: {tu: 60, health: 40, strength: 40, stamina: 40, bravery: 100, reactions: 100, firing: 100, throwing: 100, melee: 100, psiSkill: 100, psiStrength: 100, mana: 100}";

    private static Dictionary<string, short> Stats(params (string Key, short Value)[] stats) => stats.ToDictionary(static stat => stat.Key, static stat => stat.Value);

    /// <summary>The base's soldiers replaced by these (the first is the arena's soldier; the others get the IDs 70, 71, ...), each of a rule type with a change of his state.</summary>
    private static Func<CampaignSnapshot, CampaignSnapshot> Roster(params (string Rule, Func<SoldierPersonalState, SoldierPersonalState> Change)[] soldiers) => snapshot =>
    {
        var first = snapshot.Bases[0].Soldiers[0];
        var all = soldiers.Select((entry, index) => first with { Id = index == 0 ? first.Id : 69 + index, RuleId = entry.Rule, Personal = entry.Change(first.Personal!) });
        return snapshot with { Bases = [snapshot.Bases[0] with { Soldiers = [.. all] }, .. snapshot.Bases.Skip(1)] };
    };

    private static (string Rule, Func<SoldierPersonalState, SoldierPersonalState> Change) Squaddie(Dictionary<string, short> stats, int missions = 0, int kills = 0, string rule = "RECRUIT", int rank = 1) =>
        (rule, personal => personal with { Rank = rank, CurrentStats = stats, Missions = missions, Kills = kills });

    private static (bool Promoted, int[] Ranks) Promote(Arena arena)
    {
        var ids = arena.Campaign.Capture().Bases[0].Soldiers.Select(static soldier => soldier.Id).ToHashSet();
        var promoted = arena.Campaign.HandlePromotions(ids, new HashSet<int>());
        return (promoted, arena.Campaign.Capture().Bases[0].Soldiers.Select(static soldier => soldier.Personal!.Rank).ToArray());
    }

    private static void AssertPromotion(bool promoted, int[] ranks, (bool Promoted, int[] Ranks) actual)
    {
        Assert.Equal(promoted, actual.Promoted);
        Assert.Equal(ranks, actual.Ranks);
    }

    private static Func<string, string> WithTypes(string types) => rules => Replaced(rules, "soldiers:\n", "soldiers:\n" + types);

    [Theory]
    [InlineData("tu:30", 0, 0, "firing:20", 1)]
    [InlineData("tu:20", 0, 0, "health:29", 0)]
    [InlineData("melee:30", 0, 0, "health:10", 0)]
    [InlineData("throwing:21", 0, 0, "health:10", 0)]
    [InlineData("strength:21", 0, 0, "health:10", 0)]
    [InlineData("reactions:6", 0, 0, "health:11", 0)]
    [InlineData("bravery:6", 0, 0, "health:11", 0)]
    [InlineData("stamina:12", 0, 0, "health:11", 0)]
    [InlineData("health:1", 3, 0, "health:14", 0)]
    [InlineData("health:1", 0, 3, "health:14", 0)]
    [InlineData("psiSkill:10,psiStrength:30", 0, 0, "health:20", 0)]
    [InlineData("psiStrength:30", 0, 0, "health:1", 1)]
    [InlineData("health:10", 0, 0, "health:10", 0)]
    public void TheSoldierWithTheHighestScoreOfTheRankBelowIsPromotedAndTheFirstOfEqualScoresWins(string a, int missions, int kills, string b, int winner)
    {
        Dictionary<string, short> Parse(string text) => Stats(text.Split(',').Select(static pair => pair.Split(':')).Select(static pair => (pair[0], short.Parse(pair[1], System.Globalization.CultureInfo.InvariantCulture))).ToArray());
        var arena = Open("\nsoldiersPerSergeant: 2\n", adjust: Roster(Squaddie(Parse(a), missions, kills), Squaddie(Parse(b))));
        var (promoted, ranks) = Promote(arena);
        Assert.True(promoted);
        Assert.Equal(winner == 0 ? [2, 1] : [1, 2], ranks);
    }

    [Fact]
    public void ASoldierWhoCannotBePromotedIsNotCountedButCanStillBeChosenAndThenStaysWhereHeIs()
    {
        var types = WithTypes($"  - type: FIXED\n    allowPromotion: false\n    armor: SUIT\n    {Caps}\n");
        // Two soldiers who may not be promoted do not count: one promotable soldier makes no sergeant when two soldiers are needed for one.
        var uncounted = Open("\nsoldiersPerSergeant: 2\n", adjust: Roster(Squaddie(Stats(("health", 10))), Squaddie(Stats(), rule: "FIXED", rank: 0), Squaddie(Stats(), rule: "FIXED", rank: 0)), edit: types);
        AssertPromotion(false, [1, 0, 0], Promote(uncounted));

        // The inspection does not look at the rule: the stronger soldier of the rank is chosen, and promoteRank leaves him as he is while the promotion is counted.
        var chosen = Open("\nsoldiersPerSergeant: 1\n", adjust: Roster(Squaddie(Stats(("health", 5))), Squaddie(Stats(("health", 50)), rule: "FIXED")), edit: types);
        AssertPromotion(true, [1, 1], Promote(chosen));
    }

    [Fact]
    public void ASoldierAtTheHighestRankHisTypeNamesIsNotInspected()
    {
        var types = WithTypes($"  - type: SHORT\n    rankStrings: [STR_A, STR_B]\n    armor: SUIT\n    {Caps}\n  - type: LONG\n    rankStrings: [STR_A, STR_B, STR_C]\n    armor: SUIT\n    {Caps}\n");
        var capped = Open("\nsoldiersPerSergeant: 1\n", adjust: Roster(Squaddie(Stats(("health", 10)), rule: "SHORT")), edit: types);
        AssertPromotion(false, [1], Promote(capped));
        var open = Open("\nsoldiersPerSergeant: 1\n", adjust: Roster(Squaddie(Stats(("health", 10)), rule: "LONG")), edit: types);
        AssertPromotion(true, [2], Promote(open));
    }

    [Theory]
    [InlineData("soldiersPerSergeant")]
    [InlineData("soldiersPerCaptain")]
    [InlineData("soldiersPerColonel")]
    public void AnyOfTheThreeDividingRanksWithZeroSoldiersIsRefusedByName(string key)
    {
        var (campaign, battle) = Reloaded($"\n{key}: 0\n", promotions: true);
        var refusal = BattleDebriefing.Refusal(campaign, battle);
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, refusal!.Code);
        Assert.Contains(key, refusal.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "throwing", false)]
    [InlineData(true, "throwing", true)]
    [InlineData(false, "mana", true)]
    [InlineData(true, "mana", true)]
    public void FieldPromotionsCountThrowingExperienceOnlyWithTheExtendedAwardSystemAndManaAlways(bool extended, string kind, bool promoted)
    {
        var arena = Promoting((extended ? "constants:\n  extendedExperienceAwardSystem: true\n" : "") + "soldiersPerSergeant: 1",
            WithOptions(static options => options with { FieldPromotions = true }, WithSoldier(static personal => personal with { Rank = 1 })));
        arena.Soldier.Experience = kind == "throwing" ? arena.Soldier.Experience with { Firing = 0, Throwing = 2 } : arena.Soldier.Experience with { Firing = 0, Mana = 2 };
        Assert.Equal((promoted, promoted ? 2 : 1), (Done(arena).Promotions, Personal(arena, arena.Soldier).Rank));
    }

    // ---- the entry's pass-through fields, the crosses and the martyr's guards ----

    [Fact]
    public void TheMissionEntryTakesTheMissionsTypeMarkerAndLootAsTheDebriefingHoldsThem()
    {
        var arena = Open();
        var debriefing = BattleDebriefing.PrepareToUnits(arena.Campaign, arena.Battle);
        debriefing.ProcessUnits();
        debriefing.ProcessAfterUnits();
        (debriefing.Mission.Type, debriefing.Mission.MarkerName, debriefing.Mission.MarkerId, debriefing.Mission.LootValue) = ("STR_TERROR_MISSION", "STR_SITE_", 7, 33);
        debriefing.ProcessStatistics();
        var entry = Assert.Single(arena.Campaign.Capture().MissionStatistics);
        Assert.Equal(("STR_TERROR_MISSION", "STR_SITE_", 7, 33), (entry.Type, entry.MarkerName, entry.MarkerId, entry.LootValue));
    }

    [Fact]
    public void TheNikeCrossNeedsTheSoldiersStunsToBeTheRecoveredAliensToo()
    {
        var arena = Open(alienValue: 5);
        KillByXcom(arena.Alien);
        // He killed the one alien killed, but also stunned one that was not recovered alive: the counts differ.
        arena.Soldier.Statistics = arena.Soldier.Statistics with { Kills = [Kill(arena.Alien.Id, 2), Kill(77, 3, BattleUnitStatus.Unconscious)] };
        Done(arena);
        Assert.Equal((0, 1), (Personal(arena, arena.Soldier).Diary.Counter("allAliensKilledTotal"), Personal(arena, arena.Soldier).Stuns));
    }

    [Fact]
    public void TheMercyCrossNeedsNoAlienKilled()
    {
        var arena = AlienArena(alienValue: 10);
        arena.Alien.Faction = BattleFaction.Player;
        arena.Soldier.Statistics = arena.Soldier.Statistics with { Kills = [Kill(arena.Alien.Id, 2, BattleUnitStatus.Unconscious)] };
        // Another alien dies in the battle, killed by the soldiers' side.
        var dead = new BattleUnit(80, BattleFaction.Hostile, BattleController.Human(0)) { Stats = arena.Alien.Stats, ArmorId = arena.Alien.ArmorId, ArmorSize = 1, UnitType = arena.Alien.UnitType, Health = 0 };
        arena.Battle.AddUnit(dead);
        arena.Battle.SetTile(dead, At(18, 18));
        KillByXcom(dead);
        var debriefing = Done(arena);
        Assert.Equal((1, 1), (debriefing.Stats.First(static stat => stat.Item == "STR_ALIENS_KILLED").Quantity, debriefing.Stats.First(static stat => stat.Item == "STR_LIVE_ALIENS_RECOVERED").Quantity));
        Assert.Equal(0, Personal(arena, arena.Soldier).Diary.Counter("allAliensStunnedTotal"));
    }

    [Fact]
    public void TheMartyrMedalNeedsTheSoldiersOwnDeathToBeTheOneThatKilledHim()
    {
        var arena = Open();
        var soldier = arena.Soldier;
        soldier.Status = BattleUnitStatus.Dead;
        soldier.MurdererId = arena.Alien.Id;
        soldier.Statistics = soldier.Statistics with { Kills = [Kill(soldier.Id, 4, faction: BattleFaction.Player), Kill(100, 4), Kill(101, 4)] };
        Assert.True(arena.Campaign.KillSoldierInBattle(soldier.SoldierId!.Value, new BattleUnitKillSnapshot()));
        Done(arena);
        Assert.Equal(0, Assert.Single(arena.Campaign.Capture().DeadSoldiers).Soldier.Personal!.Diary.Counter("martyrKillsTotal"));
    }

    // ---- the best of the dead, with the memorial's older soldier ----

    [Fact]
    public void TheBestOfAwardGoesToTheDeadUnitBeingLookedAtWithTheScoreOfTheBestDeadSoldierOfAnyRank()
    {
        // An earlier dead sergeant has the best score (one mission worth 100); two soldiers of this battle die, a sergeant and a squaddie.
        MissionStatisticSnapshot Earlier() => new(0, "", "REGION", "COUNTRY", "STR_T", "NO_UFO", true, 100, 0, false, 0);
        var arena = Open(adjust: snapshot =>
        {
            var rostered = Roster(Squaddie(Stats(("health", 10)), rank: 2), Squaddie(Stats(("health", 10)), rank: 1))(snapshot);
            var template = rostered.Bases[0].Soldiers[0];
            var old = new DeadSoldierSnapshot(template with { Id = 900, Personal = template.Personal! with { Rank = 2, Diary = new SoldierDiaryState { MissionIds = [0] } } }, null);
            return rostered with { DeadSoldiers = [old], MissionStatistics = [Earlier()] };
        }, alienValue: 40);
        KillByXcom(arena.Alien);
        var second = new BattleUnit(70, BattleFaction.Player, BattleController.Human(0))
        {
            Stats = arena.Soldier.Stats,
            ArmorId = arena.Alien.ArmorId,
            ArmorSize = 1,
            UnitType = arena.Soldier.UnitType,
            Health = 100,
            SoldierId = 70,
        };
        arena.Battle.AddUnit(second);
        arena.Battle.SetTile(second, At(12, 12));
        foreach (var unit in new[] { arena.Soldier, second })
        {
            unit.Status = BattleUnitStatus.Dead;
            Assert.True(arena.Campaign.KillSoldierInBattle(unit.SoldierId!.Value, new BattleUnitKillSnapshot()));
        }
        Done(arena);
        var dead = arena.Campaign.Capture().DeadSoldiers.ToDictionary(static entry => entry.Soldier.Id, static entry => entry.Soldier.Personal!.Diary);
        // The sergeant is the unit the best sergeant and the best soldier are given to (the best overall score itself, an integer in the reference); the squaddie gets the best of his rank (the earlier sergeant's score counts for every rank) but not the overall.
        Assert.Equal((100, 100), (dead[arena.Soldier.SoldierId!.Value].Counter("bestOfRank"), dead[arena.Soldier.SoldierId.Value].Counter("bestSoldier")));
        Assert.Equal((100, 0), (dead[70].Counter("bestOfRank"), dead[70].Counter("bestSoldier")));
        Assert.Equal((0, 0), (dead[900].Counter("bestOfRank"), dead[900].Counter("bestSoldier")));
    }
}
