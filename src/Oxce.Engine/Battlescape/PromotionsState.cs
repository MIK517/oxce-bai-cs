using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary><c>PromotionsState</c>: the soldiers with a new rank, and where they are.</summary>
public sealed class PromotionsState : DebriefingWindowState
{
    private const string Category = "promotions";

    /// <param name="context">The screen context.</param>
    /// <param name="promoted">The soldiers, base by base.</param>
    /// <param name="closed">Runs after OK has taken the window off the stack.</param>
    /// <param name="isResearched">Whether a research is done, which may change the background; null without a campaign.</param>
    /// <param name="isBusy">Whether the host runs a command, so that OK waits; null for a host that never does.</param>
    public PromotionsState(ScreenContext context, IReadOnlyList<ReportPromotion> promoted, Action closed, Func<string, bool>? isResearched = null, Func<bool>? isBusy = null)
        : base(context, closed, isBusy)
    {
        ArgumentNullException.ThrowIfNull(promoted);
        Window = new Window(this, 320, 200);
        Ok = new TextButton(288, 16, 16, 176);
        Title = new Text(300, 17, 10, 8);
        Name = new Text(114, 9, 16, 32);
        Rank = new Text(90, 9, 130, 32);
        Base = new Text(80, 9, 220, 32);
        Soldiers = new TextList(288, 128, 8, 40);

        SetInterface(Category);

        Add(Window, "window", Category);
        Add(Ok, "button", Category);
        Add(Title, "heading", Category);
        foreach (var text in new[] { Name, Rank, Base }) Add(text, "text", Category);
        Add(Soldiers, "list", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category, isResearched);

        ClosesBy(Ok);

        Title.SetText(Tr("STR_PROMOTIONS").Text);
        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetBig();

        Name.SetText(Tr("STR_NAME").Text);
        Rank.SetText(Tr("STR_NEW_RANK").Text);
        Base.SetText(Tr("STR_BASE").Text);

        Soldiers.SetColumns(114, 90, 84);
        Soldiers.Selectable = true;
        Soldiers.SetBackground(Window);
        Soldiers.Margin = 8;
        foreach (var soldier in promoted) Soldiers.AddRow(soldier.Name, Tr(soldier.Rank).Text, soldier.BaseName);
    }

    public Window Window { get; }
    public TextButton Ok { get; }
    public Text Title { get; }

    /// <summary>The headings of the three columns.</summary>
    public Text Name { get; }
    public Text Rank { get; }
    public Text Base { get; }
    public TextList Soldiers { get; }

    private protected override void Refuse(string code) => Refuse(code, Category, Ok);
}
