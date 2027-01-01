using Oxce.Core.Random;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>
/// RuleMissionScript::getDelay; zero random delay consumes no RNG. AlienMission::start takes the delay unsigned, and the saved timer
/// cannot be negative.
/// </summary>
internal static class WorldMissionScriptSelection
{
    internal const string DelayRangeReason = "Mission script delay exceeds the supported range.";

    public static int Delay(RuntimeMissionScriptRule rule, IRandomSource random)
    {
        if (rule.RandomDelay < 0) throw new UnsupportedTickException(DelayRangeReason);
        var delay = (long)rule.StartDelay + (rule.RandomDelay == 0 ? 0 : random.NextInclusive(0, rule.RandomDelay));
        return delay is >= 0 and <= int.MaxValue ? (int)delay : throw new UnsupportedTickException(DelayRangeReason);
    }
}
