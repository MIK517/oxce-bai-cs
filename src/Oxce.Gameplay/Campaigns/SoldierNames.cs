using System.Text;
using Oxce.Gameplay.Battles;
using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

/// <summary>A soldier's name as the lists and the battle show it, with the stat string (<c>Soldier::getName</c>, <c>StatString.cpp</c>).</summary>
internal static class SoldierNames
{
    /// <summary>The code points that a name with its stat string, or a callsign, may have.</summary>
    public const int MaximumLength = 20;

    /// <summary><c>Soldier::getName(true)</c>.</summary>
    public static string WithStats(BattleSoldier soldier, RuntimeRuleCatalog rules, bool psiStrengthEval)
    {
        var own = rules.Soldiers.TryGet(soldier.SoldierType, out var handle) ? rules.Soldiers[handle].Value.StatStrings : [];
        var stats = StatString(soldier.Personal.CurrentStats, own.Count != 0 ? own : rules.Campaign.Debriefing.StatStrings, psiStrengthEval, soldier.Personal.PsiTraining);
        if (stats.Length == 0) return soldier.Personal.Name;
        var room = MaximumLength - Length(stats);
        // The reference's subtraction is unsigned: a stat string longer than that leaves the name whole.
        return (room < 0 || Length(soldier.Personal.Name) <= room ? soldier.Personal.Name : Cut(soldier.Personal.Name, room)) + "/" + stats;
    }

    /// <summary><c>StatString::calcStatString</c>: the texts of the entries whose conditions hold, up to the first of more than one letter.</summary>
    internal static string StatString(IReadOnlyDictionary<string, short> stats, IReadOnlyList<CampaignStatString> entries, bool psiStrengthEval, bool inTraining)
    {
        var showsPsi = stats.GetValueOrDefault("psiSkill") > 0 || psiStrengthEval;
        var result = new StringBuilder();
        foreach (var entry in entries)
        {
            if (!entry.Conditions.All(Met)) continue;
            result.Append(entry.Text);
            if (Length(entry.Text) > 1) break;
        }
        return result.ToString();

        bool Met(CampaignStatStringCondition condition)
        {
            if (condition.Stat == "psiTraining") return inTraining;
            var value = stats.GetValueOrDefault(condition.Stat == "manaPool" ? "mana" : condition.Stat);
            return value >= condition.Minimum && value <= condition.Maximum && (showsPsi || condition.Stat is not ("psiStrength" or "psiSkill"));
        }
    }

    /// <summary><c>Unicode::codePointSubstrUTF8</c> from the start.</summary>
    public static string Cut(string text, int length) => Length(text) <= length ? text : string.Concat(text.EnumerateRunes().Take(length));

    private static int Length(string text) => text.EnumerateRunes().Count();
}
