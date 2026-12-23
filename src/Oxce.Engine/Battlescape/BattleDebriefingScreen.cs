using System.Globalization;
using Oxce.Engine.Input;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>DebriefingState</c> (Phase 7 branch 7 S9): the report <see cref="FinishBattle"/> made, on its three pages. The score page lists the stat rows, the recovery rows under their heading, the total
/// and the rating; the soldier page the statistics each returning soldier gained; the loot page what the base's stores gained. The stats button (S, or the button) turns the page and OK (Enter, Esc or the button)
/// closes the screen, which returns to the geoscape. The sell and transfer buttons of the loot page are Phase 8's and refuse by its names. The windows <c>btnOkClick</c> pushes after the screen (the event,
/// the promotions, the missing items, the containment and the stores) are <see cref="BattleAfterScreen"/>'s.
/// </summary>
public sealed class BattleDebriefingScreen : BattleScreenBase
{
    /// <summary>The soldier page's columns, in the reference's order: the report's statistic key and the heading's string. The last but one column is the psionic strength, or the mana when the mod enables it (<see cref="ColumnHeading"/>, <see cref="SoldierRow"/>).</summary>
    public static readonly IReadOnlyList<(string Key, string Heading)> SoldierColumns =
    [
        ("tu", "STR_TIME_UNITS_ABBREVIATION"), ("stamina", "STR_STAMINA_ABBREVIATION"), ("health", "STR_HEALTH_ABBREVIATION"), ("bravery", "STR_BRAVERY_ABBREVIATION"),
        ("reactions", "STR_REACTIONS_ABBREVIATION"), ("firing", "STR_FIRING_ACCURACY_ABBREVIATION"), ("throwing", "STR_THROWING_ACCURACY_ABBREVIATION"),
        ("melee", "STR_MELEE_ACCURACY_ABBREVIATION"), ("strength", "STR_STRENGTH_ABBREVIATION"), ("psiStrength", "STR_PSIONIC_STRENGTH_ABBREVIATION"),
        ("psiSkill", "STR_PSIONIC_SKILL_ABBREVIATION"),
    ];

    public const string SellCode = "battle.debriefing-sell-unsupported (Phase 8, SellState)";
    public const string TransferCode = "battle.debriefing-transfer-unsupported (Phase 8, TransferBaseState)";
    public const char StatsKey = 's', SellKey = 'v', TransferKey = 't';

    /// <summary>The window is 320 by 200, centred; the buttons sit on its bottom line.</summary>
    private const int WindowX = 160, WindowY = 100, ButtonsY = 180, ButtonHeight = 12, OkX = 16, OkWidth = 40, SellX = 176, SellWidth = 60, TransferX = 88, TransferWidth = 80, StatsX = 244, StatsWidth = 60;

    private const int ItemColumn = 16, QuantityRight = 254, ScoreRight = 304, QuantityLeft = 196, ColumnWidth = 18, FirstStatColumn = 106;

    public BattleDebriefingScreen(BattleUiContext context, MissionDebriefReport report) : base(context)
    {
        Report = report ?? throw new ArgumentNullException(nameof(report));
        Changed();
    }

    public MissionDebriefReport Report { get; }

    /// <summary>0 for the scores, 1 for the soldiers' statistics, 2 for the recovered items (<c>_pageNumber</c>).</summary>
    public int Page { get; private set; }

    /// <summary>The sell and transfer buttons show on the loot page, and only when the report says they do (<c>_showSellButton</c>: a craft came home, or a base defense kept its base).</summary>
    public bool SellShown => Page == 2 && Report.SellShown;

    /// <summary>The heading of a column of <see cref="SoldierColumns"/>: the psionic strength column is the mana's when the mod enables mana (<c>STR_MANA_ABBREVIATION</c>).</summary>
    public string ColumnHeading(int column) =>
        Context.Localize(SoldierColumns[column].Key == "psiStrength" && Report.ManaEnabled ? "STR_MANA_ABBREVIATION" : SoldierColumns[column].Heading);

    /// <summary>The recovery heading shows when there are recovery rows: the report's, or the bounty (<c>STR_BOUNTY</c>) when it names none.</summary>
    public string RecoveryHeading => Report.Rows.Any(static row => row.Recovery) ? Context.Localize(Report.RecoveryHeading.Length != 0 ? Report.RecoveryHeading : "STR_BOUNTY") : "";

    /// <summary>The stats button's label: the page it turns to (<c>applyVisibility</c>).</summary>
    public string StatsLabel => Context.Localize(Page switch { 0 => "STR_STATS", 1 => "STR_LOOT", _ => "STR_SCORE" });

    /// <summary><c>makeSoldierString</c>: nothing for no growth, else "+n".</summary>
    public static string Growth(int value) => value == 0 ? "" : "+" + value.ToString(CultureInfo.InvariantCulture);

    /// <summary>One soldier's row of the soldier page: the name, then a cell for each of <see cref="SoldierColumns"/>.</summary>
    public static IReadOnlyList<string> SoldierRow(ReportSoldierGrowth soldier, bool mana)
    {
        ArgumentNullException.ThrowIfNull(soldier);
        var cells = new List<string> { soldier.Name };
        foreach (var (key, _) in SoldierColumns)
        {
            // The column is the mana's with the mana feature and the psionic strength's without it, whatever grew.
            cells.Add(Growth(soldier.Growth.GetValueOrDefault(key == "psiStrength" && mana ? "mana" : key)));
        }
        return cells;
    }

    protected override bool Handle(in GameInputEvent input)
    {
        if (input.Kind == GameInputEventKind.PointerPressed)
        {
            if (input.PointerButton != 1) return false;
            if (OnButton(input, OkX, OkWidth)) Close();
            else if (OnButton(input, StatsX, StatsWidth)) TurnPage();
            else if (SellShown && OnButton(input, SellX, SellWidth)) Message = SellCode;
            else if (SellShown && OnButton(input, TransferX, TransferWidth)) Message = TransferCode;
            else return false;
            return true;
        }
        if (input.Kind != GameInputEventKind.KeyPressed || input.IsRepeat) return false;
        switch (input.KeyCode)
        {
            case KeyEnter or KeyEscape: Close(); return true;
            case StatsKey: TurnPage(); return true;
            case SellKey when SellShown: Message = SellCode; return true;
            case TransferKey when SellShown: Message = TransferCode; return true;
        }
        return false;
    }

    /// <summary><c>btnOkClick</c>: the windows it pushes take this screen's place (<see cref="BattleAfterScreen"/>); with none to show, and for a host that gave none, the screen closes to the geoscape.</summary>
    private void Close()
    {
        if (BattleAfterScreen.Begin(Context, Report) is { } next) Context.Screens.Replace(next);
        else ExitRequested = true;
    }

    /// <summary>No window followed: the save after the mission opens over the geoscape. A host without the windows' hooks has none.</summary>
    internal override void LeftStack()
    {
        if (Context.After is not null) BattleAfterScreen.RequestSave(Context, Report);
    }

    private static bool OnButton(in GameInputEvent input, int x, int width) => Inside(input, WindowX + x, WindowY + ButtonsY, width, ButtonHeight);

    /// <summary><c>btnStatsClick</c>: the next of the three pages.</summary>
    private void TurnPage()
    {
        Page = (Page + 1) % 3;
        Message = "";
    }

    private void Right(string text, int right, int y, int group = BattleUiContext.Color.White) =>
        Text(text, WindowX + right - Context.Font.Measure(text).Width, WindowY + y, group);

    private void Left(string text, int x, int y, int group = BattleUiContext.Color.White) => Text(text, WindowX + x, WindowY + y, group);

    protected override void Draw()
    {
        Frame.FillRectangle(WindowX, WindowY, 320, 200, BattleUiContext.Color.Panel);
        Left(Context.Localize(Report.Title), ItemColumn, 8, BattleUiContext.Color.Green);
        switch (Page)
        {
            case 0: DrawScores(); break;
            case 1: DrawSoldiers(); break;
            default: DrawLoot(); break;
        }
        Button(OkX, OkWidth, Context.Localize("STR_OK"));
        Button(StatsX, StatsWidth, StatsLabel);
        if (SellShown)
        {
            Button(SellX, SellWidth, Context.Localize("STR_SELL"));
            Button(TransferX, TransferWidth, Context.Localize("STR_TRANSFER_UC"));
        }
        if (Page == 0)
        {
            // The rating sits on the buttons' line (the sell and transfer buttons are hidden on this page); a cutscene the deployment names plays before the screen in the reference.
            Left(Context.Localize("STR_RATING").Replace("{0}", Context.Localize(Report.Rating), StringComparison.Ordinal), 64, ButtonsY);
            if (Report.Cutscene.Length != 0) Left(Port("PORT_CUTSCENE", Report.Cutscene), ItemColumn, 172);
        }
        if (Message.Length != 0) Left(Message, ItemColumn, 164, BattleUiContext.Color.Orange);
    }

    private void Button(int x, int width, string label)
    {
        DrawButton(WindowX + x, WindowY + ButtonsY, width, ButtonHeight, label, 2);
    }

    private void DrawScores()
    {
        Left(Context.Localize("STR_LIST_ITEM"), ItemColumn, 24);
        Right(Context.Localize("STR_QUANTITY_UC"), QuantityRight, 24);
        Right(Context.Localize("STR_SCORE"), ScoreRight, 24);
        var y = 32;
        foreach (var row in Report.Rows.Where(static row => !row.Recovery)) y = DrawRow(row, y);
        var heading = RecoveryHeading;
        if (heading.Length != 0)
        {
            y += 5;
            Left(heading, ItemColumn, y);
            y += 8;
            foreach (var row in Report.Rows.Where(static row => row.Recovery)) y = DrawRow(row, y);
        }
        y += 5;
        Left(Context.Localize("STR_TOTAL_UC"), ItemColumn, y);
        Right(Report.Total.ToString(CultureInfo.InvariantCulture), ScoreRight, y);
    }

    private int DrawRow(ReportRow row, int y)
    {
        Left(Context.Localize(row.Item), ItemColumn, y);
        Right(row.Quantity.ToString(CultureInfo.InvariantCulture), QuantityRight, y);
        Right(row.Score.ToString(CultureInfo.InvariantCulture), ScoreRight, y);
        return y + 8;
    }

    private void DrawSoldiers()
    {
        Left(Context.Localize("STR_NAME_UC"), ItemColumn, 24);
        for (var column = 0; column < SoldierColumns.Count; column++)
            Right(ColumnHeading(column), FirstStatColumn + ColumnWidth * (column + 1), 24);
        var y = 32;
        foreach (var soldier in Report.SoldierStats)
        {
            var cells = SoldierRow(soldier, Report.ManaEnabled);
            Left(cells[0], ItemColumn, y);
            for (var column = 1; column < cells.Count; column++)
                if (cells[column].Length != 0) Right(cells[column], FirstStatColumn + ColumnWidth * column, y);
            y += 8;
        }
    }

    private void DrawLoot()
    {
        Left(Context.Localize("STR_LIST_ITEM"), ItemColumn, 24);
        var y = 32;
        foreach (var item in Report.RecoveredItems)
        {
            Left(Context.Localize(item.Item), ItemColumn, y);
            Left(item.Quantity.ToString(CultureInfo.InvariantCulture), QuantityLeft, y);
            y += 8;
        }
    }
}
