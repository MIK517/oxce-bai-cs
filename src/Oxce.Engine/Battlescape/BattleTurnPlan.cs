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

/// <summary>One beat of a turn change: the next-turn screen (null for none) and then the frames of the events that followed it.</summary>
public sealed record BattleTurnStep(BattleTurnNotice? Notice, IReadOnlyList<BattleReplayFrame> Frames);

/// <summary>
/// Cuts the events of an end turn command into what the reference shows in order: the end of the side's own turn, then for each side change the next-turn screen and the frames of
/// what happened in that side's turn. The rules ran the whole run in one command (ADR 0037, ADR 0042); the client only plays it back.
/// </summary>
public static class BattleTurnPlan
{
    /// <param name="events">The events of one end turn run, as the viewer sees them.</param>
    /// <param name="localize">The client's localizer for the frames' lines (the panic infobox's text); null keeps the keys.</param>
    /// <param name="hideUnseenPanics">The option <c>noAlienPanicMessages</c> (see <see cref="BattleReplay.From"/>).</param>
    /// <param name="infobox">The layer's strings for the infoboxes; null takes <paramref name="localize"/>'s.</param>
    public static IReadOnlyList<BattleTurnStep> From(IReadOnlyList<ICampaignEvent> events, Func<string, string>? localize = null, bool hideUnseenPanics = false,
        Func<string, string>? infobox = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        var steps = new List<BattleTurnStep>();
        var group = new List<ICampaignEvent>();
        NextTurnScreenPushed? screen = null;
        // The rules raise NextTurnScreenPushed where the reference pushes NextTurnState (not for the neutral side unless the battle is complete, and not when the end check
        // finished the battle before it): what the end of a turn did after the side change comes before the screen, the conditions, reinforcements and panics after it.
        foreach (var raised in events)
        {
            if (raised is not NextTurnScreenPushed pushed)
            {
                group.Add(raised);
                continue;
            }
            Flush();
            screen = pushed;
        }
        Flush();
        return steps;

        void Flush()
        {
            var frames = BattleReplay.From(group, localize, hideUnseenPanics, infobox);
            var notice = screen is { } pushed ? BattleTurnNotice.From(pushed.Turn, pushed.Side, group) : null;
            if (notice is not null || frames.Count != 0) steps.Add(new(notice, frames));
            group.Clear();
            screen = null;
        }
    }
}
