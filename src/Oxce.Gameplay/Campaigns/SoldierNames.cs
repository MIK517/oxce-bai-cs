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

    /// <summary>The most code points of a name that a player gives. The reference's field is bounded by its width in pixels, which holds fewer.</summary>
    public const int MaximumTypedLength = 100;

    /// <summary>Whether a player could have typed the name (<c>TextEdit::isValidChar</c>); an empty one too, as in the reference. A lone surrogate is no character.</summary>
    public static bool CanBeTyped(string? name)
    {
        if (name is null) return false;
        var length = 0;
        for (var index = 0; index < name.Length; length++)
        {
            if (!Rune.TryGetRuneAt(name, index, out var rune) || rune.Value is < ' ' or > '~' and < 160) return false;
            index += rune.Utf16SequenceLength;
        }
        return length <= MaximumTypedLength;
    }

    /// <summary><c>Soldier::getName(true, maxLength)</c>.</summary>
    public static string WithStats(BattleSoldier soldier, RuntimeRuleCatalog rules, bool psiStrengthEval, int maximumLength = MaximumLength)
    {
        var own = rules.Soldiers.TryGet(soldier.SoldierType, out var handle) ? rules.Soldiers[handle].Value.StatStrings : [];
        var stats = StatString(soldier.Personal.CurrentStats, own.Count != 0 ? own : rules.Campaign.Debriefing.StatStrings, psiStrengthEval, soldier.Personal.PsiTraining);
        if (stats.Length == 0) return soldier.Personal.Name;
        var room = maximumLength - Length(stats);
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
