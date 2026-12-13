using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The gate of a running battle's command. Every combat, new-turn and creation script runs on the hooks since Phase 7 branch 8 S9 (<see cref="BattleScriptHooks"/>), so no script
/// family is refused here; the fixed user options the battle does not play are.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>
    /// The gate of a running battle's command: the fixed user options the battle does not play (<see cref="AutoCombatRefusal"/>,
    /// <see cref="FixedOptionRefusal"/>), so a loaded save under such a mod takes no command, as the briefing and the end turn refuse it.
    /// </summary>
    internal static CampaignReason? ScriptRefusal(RuntimeContent content, BattleOptions? options = null)
    {
        if (AutoCombatRefusal(content, options) is { } autoCombat) return autoCombat;
        if (FixedOptionRefusal(content, options) is { } fixedOption) return fixedOption;
        return null;
    }
}

/// <summary>A unit as the stat bonuses read it (<c>statDataMap</c>'s getters on a <c>BattleUnit</c>).</summary>
internal sealed partial class BattleUnit : IStatBonusUnit
{
    public int BaseStat(StatBonusBaseStat stat) => stat switch
    {
        StatBonusBaseStat.TimeUnits => Stats.TimeUnits,
        StatBonusBaseStat.Stamina => Stats.Stamina,
        StatBonusBaseStat.Health => Stats.Health,
        StatBonusBaseStat.Bravery => Stats.Bravery,
        StatBonusBaseStat.Reactions => Stats.Reactions,
        StatBonusBaseStat.Firing => Stats.Firing,
        StatBonusBaseStat.Throwing => Stats.Throwing,
        StatBonusBaseStat.Strength => Stats.Strength,
        StatBonusBaseStat.PsiStrength => Stats.PsiStrength,
        StatBonusBaseStat.PsiSkill => Stats.PsiSkill,
        StatBonusBaseStat.Melee => Stats.Melee,
        StatBonusBaseStat.Mana => Stats.Mana,
        _ => throw new ArgumentOutOfRangeException(nameof(stat)),
    };

    /// <summary>BattleUnit::getFatalWounds: the wounds of every body part.</summary>
    public int FatalWoundCount => FatalWounds.Sum();

    /// <summary>BattleUnit::getRankInt.</summary>
    public int RankInt => Rank;
}
