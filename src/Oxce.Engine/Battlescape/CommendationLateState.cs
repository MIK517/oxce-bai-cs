using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary><c>CommendationLateState</c>: the soldiers lost in the mission, each with the rank, the kills and the medals given afterwards.</summary>
public sealed class CommendationLateState : MedalWindowState
{
    /// <param name="context">The screen context.</param>
    /// <param name="soldiers">The soldiers, with what each was given.</param>
    /// <param name="closed">Runs after OK has taken the window off the stack.</param>
    /// <param name="isResearched">Whether a research is done, which may change the background; null without a campaign.</param>
    /// <param name="isBusy">Whether the host runs a command, so that OK waits; null for a host that never does.</param>
    public CommendationLateState(ScreenContext context, IReadOnlyList<CommendedSoldier> soldiers, Action closed, Func<string, bool>? isResearched = null, Func<bool>? isBusy = null)
        : base(context, "commendationsLate", "STR_LOST_IN_SERVICE", "text", [114, 90, 84], closed, isResearched, isBusy)
    {
        ArgumentNullException.ThrowIfNull(soldiers);
        Soldiers.Flooding = true;
        foreach (var soldier in soldiers)
        {
            AddRow(null, soldier.Name, Tr(soldier.Rank).Text, Tr("STR_KILLS").Arg(soldier.Kills).Text);
            Soldiers.SetRowColor(RowCount - 1, Soldiers.SecondaryColor);
            foreach (var award in soldier.Awards.OrderBy(static award => award.Commendation, RuleOrder)) AddRow(award, "   " + NameOf(award), "", Tr(award.LevelName).Text);
            AddRow(null, "", "", "");
        }
    }
}
