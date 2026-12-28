using System.Globalization;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>What <c>TurnDiaryState</c> and <c>NoExperienceState</c> have in common: a window over the battlescape with a title, a list of texts, every second one in the other colour, and a Cancel button.</summary>
public abstract class BattleListWindow : ScreenState
{
    private const string Category = "battlescape";

    private protected BattleListWindow(ScreenContext context, string title, IEnumerable<string> rows, int depth)
        : base(context)
    {
        ToggleScreen();
        Window = new Window(this, 216, 160, 52, 20, WindowPopup.Both);
        Title = new Text(206, 17, 57, 32);
        Cancel = new TextButton(140, 16, 90, 156);
        List = new TextList(180, 96, 65, 52);

        SetPaletteByDepth(depth);

        Add(Window, "messageWindowBorder", Category);
        Add(Title, "messageWindows", Category);
        Add(Cancel, "messageWindowButtons", Category);
        Add(List, "optionLists", Category);

        CenterAllSurfaces();

        foreach (var surface in Surfaces) surface.SetHighContrast(true);
        SetWindowBackgroundImage(Window, "TAC00.SCR");

        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetBig();
        Title.SetText(Tr(title).Text);

        Cancel.SetText(Tr("STR_CANCEL_UC").Text);
        Cancel.OnMouseClick(_ => PopState());
        Cancel.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        List.SetColumns(172);
        List.Selectable = true;
        List.SetBackground(Window);
        List.Margin = 8;
        List.SetAlign(TextHorizontalAlign.Center);
        List.WordWrap = true;
        var count = 0;
        foreach (var row in rows)
        {
            List.AddRow(row);
            if (count % 2 != 0) List.SetRowColor(count, List.SecondaryColor);
            count++;
        }
    }

    public Window Window { get; }

    public Text Title { get; }

    public TextButton Cancel { get; }

    public TextList List { get; }
}

/// <summary><c>TurnDiaryState</c>: the hit log's lines of this turn, the last first.</summary>
/// <param name="context">The screen context.</param>
/// <param name="log">The hit log.</param>
/// <param name="depth">The battle's depth, which picks the palette.</param>
public sealed class TurnDiaryState(ScreenContext context, HitLog log, int depth)
    : BattleListWindow(context, "STR_HIT_LOG", [log.Row, .. log.Diary.Reverse()], depth);

/// <summary><c>NoExperienceState</c>: the soldiers that have gained no experience yet.</summary>
/// <param name="context">The screen context.</param>
/// <param name="experience">What the soldiers have learned.</param>
/// <param name="depth">The battle's depth, which picks the palette.</param>
public sealed class NoExperienceState(ScreenContext context, BattleExperienceView experience, int depth)
    : BattleListWindow(context, "STR_NO_EXPERIENCE_YET", experience.Soldiers.Where(static soldier => soldier.NothingYet).Select(static soldier => soldier.Name), depth);

/// <summary><c>ExperienceOverviewState</c>: what each of X-COM's soldiers has learned in this battle. A click on one goes to it.</summary>
public sealed class ExperienceOverviewState : ScreenState
{
    private const string Category = "battlescape";
    private const int NumberColumns = 8;

    /// <param name="context">The screen context.</param>
    /// <param name="experience">What the soldiers have learned.</param>
    /// <param name="depth">The battle's depth, which picks the palette.</param>
    /// <param name="chosen">Goes to the soldier that was clicked; false when the battlescape takes no order now, and the window stays.</param>
    public ExperienceOverviewState(ScreenContext context, BattleExperienceView experience, int depth, Func<BattleSoldierExperience, bool> chosen)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(experience);
        ArgumentNullException.ThrowIfNull(chosen);
        ToggleScreen();
        Window = new Window(this, 320, 200);
        Title = new Text(300, 17, 10, 13);
        NameHeader = new Text(100, 10, 10, 40);
        Ok = new TextButton(160, 16, 80, 174);
        List = new TextList(286, 112, 8, 52);
        Headers = [.. Enumerable.Range(0, NumberColumns).Select(static column => new Text(18, 10, 117 + 21 * column, 40))];

        SetPaletteByDepth(depth);

        Add(Window, "messageWindowBorder", Category);
        Add(Ok, "messageWindowButtons", Category);
        Add(NameHeader, "messageWindows", Category);
        Add(Title, "messageWindows", Category);
        Add(List, "optionLists", Category);
        foreach (var header in Headers) Add(header, "messageWindows", Category);

        CenterAllSurfaces();

        foreach (var surface in Surfaces) surface.SetHighContrast(true);
        SetWindowBackgroundImage(Window, "TAC00.SCR");

        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => PopState());
        Ok.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        Title.SetBig();
        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetText(Tr("STR_EXPERIENCE_OVERVIEW").Text);

        NameHeader.SetText(Tr("STR_NAME").Text);
        string[] names =
        [
            "STR_BRAVERY_ABBREVIATION", "STR_REACTIONS_ABBREVIATION", "STR_FIRING_ACCURACY_ABBREVIATION", "STR_THROWING_ACCURACY_ABBREVIATION",
            "STR_PSIONIC_SKILL_ABBREVIATION", "STR_PSIONIC_STRENGTH_ABBREVIATION", "STR_MELEE_ACCURACY_ABBREVIATION", "STR_MANA_ABBREVIATION",
        ];
        for (var column = 0; column < (experience.TellsMana ? NumberColumns : NumberColumns - 1); column++) Headers[column].SetText(Tr(names[column]).Text);

        List.SetColumns(110, 21, 21, 21, 21, 21, 21, 21, 21, 18);
        List.Selectable = true;
        List.SetBackground(Window);
        List.Margin = 2;
        List.OnMouseClick(_ =>
        {
            if (chosen(experience.Soldiers[List.SelectedRow])) PopState();
        });
        for (var row = 0; row < experience.Soldiers.Count; row++)
        {
            var soldier = experience.Soldiers[row];
            List.AddRow(soldier.Name, Number(soldier.Bravery), Number(soldier.Reactions), Number(soldier.Firing), Number(soldier.Throwing), Number(soldier.PsiSkill),
                Number(soldier.PsiStrength), Number(soldier.Melee), experience.TellsMana ? Number(soldier.Mana) : "", "");
            for (var column = 1; column <= NumberColumns; column++)
                if (List.GetCellText(row, column) != "0") List.SetCellColor(row, column, List.SecondaryColor);
        }

        static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }

    public Window Window { get; }

    public Text Title { get; }

    public Text NameHeader { get; }

    /// <summary>The heads of the numbers: bravery, reactions, firing, throwing, psi skill, psi strength, melee and, where the mod trains it, mana.</summary>
    public IReadOnlyList<Text> Headers { get; }

    public TextList List { get; }

    public TextButton Ok { get; }
}
