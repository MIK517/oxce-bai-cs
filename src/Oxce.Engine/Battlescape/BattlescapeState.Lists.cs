using System.Globalization;
using Oxce.Core.Text;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>The windows of the keys that tell of the battle so far: the hit log, the soldiers' experience and the damage of a strike.</summary>
public sealed partial class BattlescapeState
{
    /// <summary>Ctrl and H: the hit log, and with Alt the turn's diary.</summary>
    private void ShowHitLog(bool diary)
    {
        if (OthersPlay) return;
        var log = Battle.HitLog;
        if (Context.Ui.DisablesHitLog) Push(new InfoboxState(Context, Tr("STR_THIS_FEATURE_IS_DISABLED_4").Text, Model.Depth));
        else if (diary) Push(new TurnDiaryState(Context, log, Model.Depth));
        else if (log.Text.Length != 0) Push(new InfoboxState(Context, log.Text, Model.Depth));
    }

    /// <summary>Ctrl and E: who has gained no experience yet, in an infobox or with Alt in a list; with Shift what each soldier has learned.</summary>
    private void ShowExperience(bool list, bool overview)
    {
        if (Battle.Queries.QueryExperience() is not { } experience) return;
        if (list) Push(new NoExperienceState(Context, experience, Model.Depth));
        else if (overview) Push(new ExperienceOverviewState(Context, experience, Model.Depth, GoTo));
        else
        {
            // The selected unit's name has the other colour.
            var names = experience.Soldiers.Where(static soldier => soldier.NothingYet)
                .Select(soldier => soldier.UnitId == Model.Screen.SelectedUnitId ? $"{UnicodeText.ColorFlip}{soldier.Name}{UnicodeText.ColorFlip}" : soldier.Name);
            Push(new InfoboxState(Context, $"{Tr("STR_NO_EXPERIENCE_YET").Text}\n\n{string.Join(", ", names)}", Model.Depth));
        }
    }

    /// <summary>ExperienceOverviewState::lstSoldiersClick: selects the soldier, if it can be, and shows where it is. The camera stays for a body that somebody carries, which is nowhere on the map.</summary>
    private bool GoTo(BattleSoldierExperience soldier)
    {
        if (!AllowsButtons || Battle.Queries.QueryExperience() is not { } experience) return false;
        // As it is at the click: another player may have moved it since the window opened, or it died and lies where it was.
        soldier = experience.Soldiers.FirstOrDefault(now => now.UnitId == soldier.UnitId) ?? soldier with { Selectable = false };
        if (soldier.Selectable)
        {
            RemovePreview();
            Commands.CancelAim();
            Map.ResetObstacles();
            if (soldier.UnitId != Model.Screen.SelectedUnitId) Act(commands => commands.Select(soldier.UnitId));
        }
        if (soldier.Position is { } position) CenterOn(position);
        return true;
    }

    /// <summary>Ctrl and M: the damage that a strike with each of the selected unit's weapons does.</summary>
    private void ShowMeleePreview()
    {
        if (PlayableUnit is not { } unit || Battle.Queries.QueryMeleePreview(unit.Id) is not { } weapons) return;
        Push(new InfoboxState(Context, string.Join("\n\n", weapons.Select(weapon => $"{Tr(weapon.ItemType).Text}\n{Damage(weapon)}")), Model.Depth));

        static string Damage(BattleMeleePreview weapon) => weapon.Range is var (least, most)
            ? string.Create(CultureInfo.InvariantCulture, $"{least}-{most}{(weapon.TwoDice ? "*" : "")}") : "?-?";
    }
}
