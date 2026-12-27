using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary><c>CommendationState</c>: the new medals of the living, each with the soldiers below it. The monthly report opens it too (Phase 8 branch 7).</summary>
public sealed class CommendationState : MedalWindowState
{
    /// <param name="context">The screen context.</param>
    /// <param name="soldiers">The soldiers, with what each was given.</param>
    /// <param name="closed">Runs after OK has taken the window off the stack.</param>
    /// <param name="isResearched">Whether a research is done, which may change the background; null without a campaign.</param>
    /// <param name="isBusy">Whether the host runs a command, so that OK waits; null for a host that never does.</param>
    public CommendationState(ScreenContext context, IReadOnlyList<CommendedSoldier> soldiers, Action closed, Func<string, bool>? isResearched = null, Func<bool>? isBusy = null)
        : base(context, "commendations", "STR_MEDALS", "heading", [204, 84], closed, isResearched, isBusy)
    {
        ArgumentNullException.ThrowIfNull(soldiers);
        var medals = soldiers.SelectMany(static soldier => soldier.Awards.Select(award => (soldier.Name, Award: award))).GroupBy(static medal => medal.Award.Commendation, StringComparer.Ordinal)
            .OrderBy(static medals => medals.Key, RuleOrder);
        // A row waits for the name of the next medal, and stays empty after the last one, unless that is the last of the mod's.
        AddRow(null, "", "");
        foreach (var kind in medals)
        {
            var left = kind.ToList();
            while (left.Count != 0)
            {
                // The soldiers with a medal that has no noun share its row; one with a noun ends the row's soldiers and gives it its name.
                var modular = left.FindIndex(static medal => medal.Award.Noun != CommendationAward.NoNoun);
                var count = modular < 0 ? left.Count : modular + 1;
                var title = RowCount - 1;
                foreach (var (name, award) in left.Take(count)) AddRow(null, "   " + name, Tr(award.LevelName).Text);
                NameRow(title, left[count - 1].Award);
                if (modular >= 0 || !left[0].Award.IsLastRule) AddRow(null, "", "");
                left.RemoveRange(0, count);
            }
        }
    }
}
