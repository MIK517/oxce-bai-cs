using Oxce.Engine.Widgets;

namespace Oxce.Engine.Battlescape;

/// <summary>A row of <see cref="SoldiersAIState"/>: a unit or a soldier by its name, the key of its rank, whether the AI may play it, and whether it charges then.</summary>
public sealed record SoldiersAIRow(string Name, string Rank, bool Allowed, bool LeeroyJenkins);

/// <summary><c>SoldiersAIState</c>: which of the player's units the AI plays with <c>autoCombat</c> (the left button), and which of them charge (the right one).</summary>
public sealed class SoldiersAIState : ScreenState
{
    private const string Category = "craftSoldiers";
    private const int AllowedColumn = 2, LeeroyColumn = 3;

    /// <param name="context">The screen context.</param>
    /// <param name="rows">The units in their order.</param>
    /// <param name="toggle">Turns a flag of the row's unit, the charge's with true, and tells how both stand then; null when it could not, and the row stays.</param>
    public SoldiersAIState(ScreenContext context, IReadOnlyList<SoldiersAIRow> rows, Func<int, bool, (bool Allowed, bool LeeroyJenkins)?> toggle)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(toggle);
        Window = new Window(this, 320, 200);
        Ok = new TextButton(148, 16, 164, 176);
        Title = new Text(300, 17, 16, 7);
        Name = new Text(110, 9, 16, 32);
        Rank = new Text(60, 9, 130, 32);
        Controlled = new Text(55, 9, 194, 32);
        Aggressiveness = new Text(30, 9, 253, 32);
        Units = new TextList(288, 128, 8, 40);

        SetInterface(Category);

        Add(Window, "window", Category);
        Add(Ok, "button", Category);
        foreach (var text in new[] { Title, Name, Rank, Controlled, Aggressiveness }) Add(text, "text", Category);
        Add(Units, "list", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category);

        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => PopState());
        Ok.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        Title.SetBig();
        Title.SetText(Tr("STR_SELECT_SOLDIERS_AI").Text);

        Name.SetText(Tr("STR_NAME_UC").Text);
        Rank.SetText(Tr("STR_RANK").Text);
        Controlled.SetText(Tr("STR_AI_CONTROLLED").Text);
        Aggressiveness.SetText(Tr("STR_PER_UNIT_AGGRESSION").Text);

        Units.SetColumns(110, 60, 55, 30);
        Units.SetAlign(TextHorizontalAlign.Right, LeeroyColumn);
        Units.Selectable = true;
        Units.SetBackground(Window);
        Units.Margin = 8;
        for (var row = 0; row < rows.Count; row++)
        {
            Units.AddRow(rows[row].Name, Tr(rows[row].Rank).Text, "", "");
            ShowAllowed(row, rows[row].Allowed);
            ShowLeeroy(row, rows[row].LeeroyJenkins);
        }
        Units.OnMouseClick(action =>
        {
            var leeroy = action.Button == InteractiveSurface.RightButton;
            if (Units.SelectedRow is not (>= 0 and var row) || !leeroy && action.Button != InteractiveSurface.LeftButton || toggle(row, leeroy) is not { } now) return;
            if (leeroy) ShowLeeroy(row, now.LeeroyJenkins);
            else ShowAllowed(row, now.Allowed);
        }, 0);
    }

    public Window Window { get; }
    public TextButton Ok { get; }
    public Text Title { get; }

    /// <summary>The headings of the four columns.</summary>
    public Text Name { get; }
    public Text Rank { get; }
    public Text Controlled { get; }
    public Text Aggressiveness { get; }
    public TextList Units { get; }

    private void ShowAllowed(int row, bool allowed)
    {
        Units.SetCellText(row, AllowedColumn, YesOrNo(allowed));
        Units.SetRowColor(row, allowed ? Units.SecondaryColor : Units.Color);
    }

    private void ShowLeeroy(int row, bool leeroy) => Units.SetCellText(row, LeeroyColumn, YesOrNo(leeroy));

    private string YesOrNo(bool value) => Tr(value ? "True" : "False").Text;
}
