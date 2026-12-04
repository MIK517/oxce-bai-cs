using Oxce.Gameplay.Battles;

namespace Oxce.Gameplay.Campaigns;

/// <summary>What the debriefing adds to a soldier's unit statistics before the diary reads them (<c>BattleUnitStatistics</c>'s <c>daysWounded</c>, <c>KIA</c>, <c>MIA</c> and <c>delta</c>).</summary>
internal sealed record DiaryUnitOutcome(int DaysWounded, bool KilledInAction, bool MissingInAction, IReadOnlyDictionary<string, int> Delta);

/// <summary>The sizes <c>SoldierDiary::updateDiary</c> compares the soldier's missions with: the UFO, deployment and country rules of the mod.</summary>
internal readonly record struct DiaryRuleCounts(int Ufos, int Deployments, int Countries);

/// <summary><c>SoldierDiary::updateDiary</c> (Phase 7 branch 7 S6): a battle's unit statistics become the diary's kills, mission and counters.</summary>
internal static class SoldierDiaryUpdates
{
    /// <summary>The diary after the mission <paramref name="all"/>'s last entry; the unit's kills move into the diary's kill list with their turns made unique across missions.</summary>
    public static SoldierDiaryState Update(SoldierDiaryState diary, BattleUnitStatisticsSnapshot unit, DiaryUnitOutcome outcome, IReadOnlyList<MissionStatisticSnapshot> all, DiaryRuleCounts rules)
    {
        if (all.Count == 0) return diary;
        var mission = all[^1];
        var counters = new Dictionary<string, int>(diary.Counters, StringComparer.Ordinal);
        int Get(string key) => counters.GetValueOrDefault(key);
        void Add(string key, int amount) => counters[key] = unchecked(Get(key) + amount);
        void Set(string key, int value) => counters[key] = value;

        var kills = new List<SoldierKill>(diary.Kills);
        kills.AddRange(unit.Kills.Select(static kill => new SoldierKill(kill.Rank, kill.Race, kill.Weapon, kill.WeaponAmmo, kill.Status, kill.Faction, kill.Mission,
            // BattleUnitKills::makeTurnUnique: the turn counts on across missions and stays a multiple of three away from the hostile turns.
            unchecked(kill.Turn + kill.Mission * 300), kill.Side, kill.BodyPart)
        { Type = kill.Type, Name = kill.Name, Id = kill.Id }));
        var missions = new List<int>(diary.MissionIds) { mission.Id };

        if (mission.Success)
        {
            if (unit.LoneSurvivor) Add("loneSurvivorTotal", 1);
            if (unit.IronMan) Add("ironManTotal", 1);
            if (unit.NikeCross) Add("allAliensKilledTotal", 1);
            if (unit.MercyCross) Add("allAliensStunnedTotal", 1);
        }
        Add("daysWoundedTotal", outcome.DaysWounded);
        if (outcome.DaysWounded != 0) Add("timesWoundedTotal", 1);
        if (unit.WasUnconscious) Add("unconciousTotal", 1);
        Add("shotAtCounterTotal", unit.ShotAtCounter);
        Add("shotAtCounter10in1Mission", unit.ShotAtCounter / 10);
        Add("hitCounterTotal", unit.HitCounter);
        Add("hitCounter5in1Mission", unit.HitCounter / 5);
        Add("totalShotByFriendlyCounter", unit.ShotByFriendlyCounter);
        Add("totalShotFriendlyCounter", unit.ShotFriendlyCounter);
        Add("longDistanceHitCounterTotal", unit.LongDistanceHitCounter);
        Add("lowAccuracyHitCounterTotal", unit.LowAccuracyHitCounter);
        Add("shotsFiredCounterTotal", unit.ShotsFiredCounter);
        Add("shotsLandedCounterTotal", unit.ShotsLandedCounter);
        if (outcome.KilledInAction) Add("killedInAction", 1);
        if (outcome.MissingInAction) Add("missingInAction", 1);
        Add("woundsHealedTotal", unit.WoundsHealed);

        // The soldier's missions as the per-UFO, per-type and per-country totals count them (a mission counts once for each time its ID is in the list).
        var ufos = new HashSet<string>(StringComparer.Ordinal);
        var types = new HashSet<string>(StringComparer.Ordinal);
        var countries = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in all)
            if (missions.Contains(entry.Id))
            {
                ufos.Add(entry.Ufo);
                types.Add(entry.Type);
                countries.Add(entry.Country);
            }
        if (ufos.Count >= rules.Ufos) Set("allUFOs", 1);
        if (ufos.Count + types.Count == rules.Ufos + rules.Deployments - 2) Set("allMissionTypes", 1);
        if (countries.Count == 1 + rules.Countries) Set("globeTrotter", 1);
        Add("martyrKillsTotal", unit.Martyr);
        Add("slaveKillsTotal", unit.SlaveKills);

        // The stat growth is worked out afresh each time.
        int Delta(string key) => outcome.Delta.GetValueOrDefault(key);
        Set("statGainTotal", unchecked(Delta("tu") + Delta("stamina") + Delta("health") + Delta("bravery") / 10 + Delta("reactions") + Delta("firing") + Delta("throwing") +
            Delta("strength") + Delta("mana") + Delta("psiStrength") + Delta("melee") + Delta("psiSkill")));
        Set("braveryGainTotal", Delta("bravery"));
        Add("revivedUnitTotal", unchecked(unit.RevivedSoldier + unit.RevivedHostile + unit.RevivedNeutral));
        Add("revivedSoldierTotal", unit.RevivedSoldier);
        Add("revivedNeutralTotal", unit.RevivedNeutral);
        Add("revivedHostileTotal", unit.RevivedHostile);
        Add("wholeMedikitTotal", Math.Min(Math.Min(unit.WoundsHealed, unit.AppliedStimulant), unit.AppliedPainKill));

        foreach (var key in counters.Keys.Where(key => counters[key] == 0).ToArray()) counters.Remove(key);
        return diary with
        {
            Counters = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(counters),
            Kills = kills.AsReadOnly(),
            MissionIds = missions.AsReadOnly(),
        };
    }

    /// <summary><c>SoldierDiary::getScoreTotal</c>: the score of each mission on the list, once for each time its ID is in the diary.</summary>
    public static int ScoreTotal(SoldierDiaryState diary, IReadOnlyList<MissionStatisticSnapshot> all)
    {
        var total = 0;
        foreach (var entry in all)
            foreach (var id in diary.MissionIds)
                if (id == entry.Id) total = unchecked(total + entry.Score);
        return total;
    }
}
