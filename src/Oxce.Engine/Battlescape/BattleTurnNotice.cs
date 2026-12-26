using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>One environmental line of the next-turn screen: the faction it hurt, the message key and its colour (<c>NextTurnState</c>'s <c>_txtMessage2</c> and <c>_txtMessage3</c>).</summary>
public readonly record struct BattleEnvironmentLine(BattleFaction Faction, string Message, int Color);

/// <summary>
/// What the next-turn screen (<c>NextTurnState</c>) shows when a side's turn starts. <paramref name="ReinforcementBriefing"/> is the briefing its "tell me more" button opens, null for no button.
/// </summary>
public sealed record BattleTurnNotice(int Turn, BattleFaction Side, IReadOnlyList<BattleEnvironmentLine> Environment, bool Reinforcements, BattleBriefing? ReinforcementBriefing = null)
{
    /// <summary>The notice of what the rules raised for the turn: the conditions' lines, the alert and the last wave's briefing.</summary>
    public static BattleTurnNotice From(int turn, BattleFaction side, IReadOnlyList<ICampaignEvent> events)
    {
        var arrived = events.OfType<ReinforcementsArrived>().ToArray();
        return new(turn, side, [.. events.OfType<EnvironmentalConditionApplied>().Select(static line => new BattleEnvironmentLine(line.Faction, line.Message, line.Color))],
            arrived.Any(static wave => wave.Alert), arrived.LastOrDefault(static wave => wave.Briefing is not null)?.Briefing);
    }
}
