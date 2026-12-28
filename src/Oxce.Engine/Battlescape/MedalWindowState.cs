using System.Text;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>What the two windows of medals share: the layout, the medals' names and the click that opens a medal's article.</summary>
public abstract class MedalWindowState : DebriefingWindowState
{
    private readonly string _category;
    // The medal of each row, null for the rows of soldiers and the empty ones.
    private readonly List<CommendationAward?> _medals = [];

    private protected MedalWindowState(ScreenContext context, string category, string title, string titleElement, int[] columns, Action closed, Func<string, bool>? isResearched, Func<bool>? isBusy)
        : base(context, closed, isBusy)
    {
        _category = category;
        Window = new Window(this, 320, 200);
        Ok = new TextButton(288, 16, 16, 176);
        Title = new Text(300, 16, 10, 8);
        Soldiers = new TextList(288, 128, 8, 32);

        SetInterface(category);

        Add(Window, "window", category);
        Add(Ok, "button", category);
        Add(Title, titleElement, category);
        Add(Soldiers, "list", category);

        CenterAllSurfaces();

        SetWindowBackground(Window, category, isResearched);

        ClosesBy(Ok);

        Title.SetText(Tr(title).Text);
        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetBig();

        Soldiers.SetColumns(columns);
        Soldiers.Selectable = true;
        Soldiers.SetBackground(Window);
        Soldiers.Margin = 8;
        Soldiers.OnMouseClick(_ =>
        {
            if (_medals[Soldiers.SelectedRow] is { HasArticle: true }) Refuse(BattleViewModel.UfopaediaCode);
        });
    }

    public Window Window { get; }
    public TextButton Ok { get; }
    public Text Title { get; }
    public TextList Soldiers { get; }

    private protected void AddRow(CommendationAward? medal, params string[] cells)
    {
        Soldiers.AddRow(cells);
        _medals.Add(medal);
    }

    /// <summary>An empty row gets the medal that the rows below it are of.</summary>
    private protected void NameRow(int row, CommendationAward medal)
    {
        Soldiers.SetCellText(row, 0, NameOf(medal));
        Soldiers.SetRowColor(row, Soldiers.SecondaryColor);
        _medals[row] = medal;
    }

    private protected int RowCount => _medals.Count;

    private protected string NameOf(CommendationAward medal) =>
        medal.Noun == CommendationAward.NoNoun ? Tr(medal.Commendation).Text : Tr(medal.Commendation).Arg(Tr(medal.Noun).Text).Text;

    /// <summary>The order of the mod's commendations, a <c>std::map</c> by name; a soldier's own medals of one name stay in the soldier's order.</summary>
    private protected static readonly Comparer<string> RuleOrder = Comparer<string>.Create(static (left, right) =>
        Encoding.UTF8.GetBytes(left).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(right)));

    private protected override void Refuse(string code) => Refuse(code, _category, Ok);
}
