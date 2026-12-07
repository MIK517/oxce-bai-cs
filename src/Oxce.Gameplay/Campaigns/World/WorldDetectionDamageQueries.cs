using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Compilation;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>Native RuleItem.cpp float query semantics, with pre-tick integer-conversion bounds.</summary>
internal static class WorldDetectionDamageQueries
{
    internal static bool Supports(string name) => name is
        "RuleDamageType.getRandomDamage" or "RuleDamageType.getArmorEffectiveness" or
        "RuleDamageType.getDamageToArmorPre" or "RuleDamageType.getDamageToArmor" or
        "RuleDamageType.getDamageToEnergy" or "RuleDamageType.getDamageToHealth" or
        "RuleDamageType.getDamageToItem" or "RuleDamageType.getDamageToMana" or
        "RuleDamageType.getDamageToMorale" or "RuleDamageType.getDamageToStun" or
        "RuleDamageType.getDamageToTile" or "RuleDamageType.getDamageToTime" or "RuleDamageType.getDamageToWound";

    /// <summary>
    /// <c>RuleDamageType.getRandomDamage</c> as the strategic scripts see it: the native wrapper reads nothing and draws nothing when
    /// the profile or the state is null, so the call reads 0. With both present it would draw from the generator, which no strategic
    /// script can hand over (<c>GeoscapeGame.getRandomState</c> is unbound there): the command or tick is refused.
    /// </summary>
    internal static int RandomDamage(string caller, object? profile, object? state) =>
        profile is not null && state is not null
            ? throw new UnsupportedTickException($"{caller} random damage requires a null profile or null state.") : 0;

    internal static bool IsClassification(string name) => name is
        "RuleDamageType.getRandomType" or "RuleDamageType.getResistType" or "RuleDamageType.getArmorIgnore" or
        "RuleDamageType.isDirect" or "RuleDamageType.isAreaOfEffect";

    internal static int Classification(string name, RuntimeItemDamageRule rule) => name switch
    {
        "RuleDamageType.getRandomType" => rule.RandomType,
        "RuleDamageType.getResistType" => rule.ResistType,
        "RuleDamageType.getArmorIgnore" => rule.ArmorIgnore,
        "RuleDamageType.isDirect" => rule.FixedRadius == 0 ? 1 : 0,
        "RuleDamageType.isAreaOfEffect" => rule.FixedRadius != 0 ? 1 : 0,
        _ => throw new InvalidOperationException("Unknown damage classification query."),
    };

    internal static float Result(string name, RuntimeItemDamageRule rule, int power) => name switch
    {
        "RuleDamageType.getArmorEffectiveness" => MathF.Round(rule.ArmorEffectiveness * 100f, MidpointRounding.AwayFromZero),
        _ => MathF.Truncate(Multiplier(name, rule.Conversions) * power),
    };

    internal static float Multiplier(string name, RuntimeDamageConversions values) => name switch
    {
        "RuleDamageType.getDamageToArmorPre" => values.ArmorPre,
        "RuleDamageType.getDamageToArmor" => values.Armor,
        "RuleDamageType.getDamageToEnergy" => values.Energy,
        "RuleDamageType.getDamageToHealth" => values.Health,
        "RuleDamageType.getDamageToItem" => values.Item,
        "RuleDamageType.getDamageToMana" => values.Mana,
        "RuleDamageType.getDamageToMorale" => values.Morale,
        "RuleDamageType.getDamageToStun" => values.Stun,
        "RuleDamageType.getDamageToTile" => values.Tile,
        "RuleDamageType.getDamageToTime" => values.Time,
        "RuleDamageType.getDamageToWound" => values.Wound,
        _ => throw new InvalidOperationException("Unknown damage conversion query."),
    };
}
