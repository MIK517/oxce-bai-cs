using Oxce.Mods.Rulesets;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The stat bonus functions (Phase 7 branch 8 S5): <c>BattleUnit.&lt;stat&gt;BonusStats</c> for each statistic of <c>statDataMap</c> (<c>RuleStatBonus.cpp:160-176</c>), which the
/// scripts the reference generates from a coefficient bonus call, and a mod's bonus script may call.
/// </summary>
internal static partial class BattleScriptBindings
{
    private const float BonusScale = 1000;

    private static void RegisterBonusStats()
    {
        foreach (var name in RuleStatBonus.StatNames)
        {
            var stat = name;
            // (bonus, unit, stat) -> ret += polynomial / 1000 over the four coefficients, the fourth added first; no unit adds nothing.
            Raw("BattleUnit." + stat + "BonusStats", (_, _, args) =>
            {
                if (args[0].Reference is not IStatBonusUnit unit) return;
                var value = RuleStatBonus.StatValue(stat, unit);
                float bonus = 0;
                unchecked
                {
                    bonus += args[5].Scalar; bonus *= value;
                    bonus += args[4].Scalar; bonus *= value;
                    bonus += args[3].Scalar; bonus *= value;
                    bonus += args[2].Scalar; bonus *= value;
                    Set(args, (int)(args[1].Scalar + bonus / BonusScale));
                }
            });
        }
    }
}
