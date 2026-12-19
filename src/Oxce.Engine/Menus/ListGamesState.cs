using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>ListGamesState</c>: the saves in a list sorted by the player's <c>saveOrder</c>, the details of the one under the pointer,
/// and the right click that deletes one. The base of the load and the save screens; the touch layout is not ported (ADR 0051).
/// </summary>
public abstract class ListGamesState : ScreenState
{
    protected const string Category = "saveMenus";

    private readonly int _firstValidRow;
    private readonly bool _automatic;
    private bool _sortable = true;

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application.</param>
    /// <param name="origin">The section of the game that opened it.</param>
    /// <param name="firstValidRow">The first row that is a save.</param>
    /// <param name="automatic">With the quick save and the autosaves.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    protected ListGamesState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int firstValidRow, bool automatic, int? battleDepth)
        : base(context)
    {
        Application = application ?? throw new ArgumentNullException(nameof(application));
        (Origin, BattleDepth, _firstValidRow, _automatic) = (origin, battleDepth, firstValidRow, automatic);
        ToggleScreen();

        Window = new Window(this, 320, 200, 0, 0, WindowPopup.Both);
        Cancel = new TextButton(80, 16, 120, 172);
        Title = new Text(310, 17, 5, 7);
        DeleteHint = new Text(310, 9, 5, 23);
        NameHeader = new Text(150, 9, 16, 32);
        DateHeader = new Text(110, 9, 204, 32);
        List = new TextList(288, 112, 8, 42);
        Details = new Text(288, 16, 16, 156);
        SortName = new ArrowButton(ArrowShape.None, 11, 8, 16, 32);
        SortDate = new ArrowButton(ArrowShape.None, 11, 8, 204, 32);

        SetInterface("geoscape", alterPalette: true, battleDepth);

        Add(Window, "window", Category);
        Add(Cancel, "button", Category);
        Add(Title, "text", Category);
        Add(DeleteHint, "text", Category);
        Add(NameHeader, "text", Category);
        Add(DateHeader, "text", Category);
        Add(List, "list", Category);
        Add(Details, "text", Category);
        Add(SortName, "text", Category);
        Add(SortDate, "text", Category);

        SetWindowBackground(Window, Category);

        Cancel.SetText(Tr("STR_CANCEL").Text);
        Cancel.OnMouseClick(_ => PopState());
        Cancel.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        Title.SetBig();
        Title.SetAlign(TextHorizontalAlign.Center);

        DeleteHint.SetAlign(TextHorizontalAlign.Center);
        DeleteHint.SetText(Tr("STR_RIGHT_CLICK_TO_DELETE").Text);

        NameHeader.SetText(Tr("STR_NAME").Text);
        DateHeader.SetText(Tr("STR_DATE").Text);

        List.SetColumns(188, 60, 40);
        List.Selectable = true;
        List.SetBackground(Window);
        List.Margin = 8;
        List.OnMouseOver(_ => ShowDetails(SaveAt(List.SelectedRow)?.Details ?? ""));
        List.OnMouseOut(_ => ShowDetails(""));
        List.OnMousePress(PressRow);

        Details.SetWordWrap(true);
        ShowDetails("");

        SortName.SetX(SortName.X + NameHeader.GetTextWidth() + 5);
        SortName.OnMouseClick(_ => SortBy(SaveOrder.NameAscending, SaveOrder.NameDescending));

        SortDate.SetX(SortDate.X + DateHeader.GetTextWidth() + 5);
        SortDate.OnMouseClick(_ => SortBy(SaveOrder.DateAscending, SaveOrder.DateDescending));

        UpdateArrows();
    }

    public Window Window { get; }

    public TextButton Cancel { get; }

    public Text Title { get; }

    public Text DeleteHint { get; }

    public Text NameHeader { get; }

    public Text DateHeader { get; }

    public TextList List { get; }

    public Text Details { get; }

    public ArrowButton SortName { get; }

    public ArrowButton SortDate { get; }

    protected IGameApplication Application { get; }

    protected OptionsOrigin Origin { get; }

    protected int? BattleDepth { get; }

    /// <summary>The saves in the list's order.</summary>
    protected IReadOnlyList<SaveEntry> Saves { get; private set; } = [];

    /// <summary>The list is read again each time the screen is the top, so also after a save was deleted.</summary>
    public override void Init()
    {
        base.Init();
        if (Origin == OptionsOrigin.Battlescape) ApplyBattlescapeTheme(Category);
        // The catalogue logs what it cannot read.
        Saves = Application.Saves.List(_automatic);
        Sort();
    }

    /// <summary>The save of a row of the list; null above the first save and below the last.</summary>
    protected SaveEntry? SaveAt(int row) => row - _firstValidRow is var index && index >= 0 && index < Saves.Count ? Saves[index] : null;

    /// <summary><c>disableSort</c>.</summary>
    protected void DisableSort() => _sortable = false;

    /// <summary><c>updateList</c>.</summary>
    protected virtual void UpdateList()
    {
        // The rows before the first save are the derived screen's.
        foreach (var save in Saves)
        {
            List.AddRow(save.DisplayName, save.Date, save.Time);
            if (save.Reserved && Origin != OptionsOrigin.Battlescape) List.SetRowColor(List.LastRowIndex, List.SecondaryColor);
        }
    }

    /// <summary><c>lstSavesPress</c>: the right button asks whether to delete the save.</summary>
    protected virtual void PressRow(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Button == InteractiveSurface.RightButton && SaveAt(List.SelectedRow) is { } save)
            Context.Screens!.Push(new DeleteGameState(Context, Application, Origin, save.FileName, BattleDepth));
    }

    private void ShowDetails(string details) => Details.SetText(Tr("STR_DETAILS").Arg(details).Text);

    private void SortBy(SaveOrder ascending, SaveOrder descending)
    {
        if (!_sortable) return;
        Context.Ui.SetSaveOrder((int)(Context.Ui.SaveOrder == (int)ascending ? descending : ascending));
        UpdateArrows();
        Sort();
    }

    private void Sort()
    {
        Saves = SaveList.Sort(Saves, (SaveOrder)Context.Ui.SaveOrder);
        List.ClearList();
        UpdateList();
    }

    private void UpdateArrows()
    {
        var order = (SaveOrder)Context.Ui.SaveOrder;
        SortName.SetShape(order switch
        {
            SaveOrder.NameAscending => ArrowShape.SmallUp,
            SaveOrder.NameDescending => ArrowShape.SmallDown,
            _ => ArrowShape.None,
        });
        SortDate.SetShape(order switch
        {
            SaveOrder.DateAscending => ArrowShape.SmallUp,
            SaveOrder.DateDescending => ArrowShape.SmallDown,
            _ => ArrowShape.None,
        });
    }
}
