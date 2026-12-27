using System.Globalization;
using Oxce.Core.Text;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>DebriefingState</c>: the report that <see cref="FinishBattle"/> made, on three pages that one button turns: the score with its rating, what the soldiers have learnt, and what the base's stores gained.
/// The windows that <c>btnOkClick</c> pushes are whoever's that opened it.
/// </summary>
public sealed class DebriefingState : ScreenState
{
    public const string SellCode = "battle.debriefing-sell-unsupported (Phase 8 branch 9, SellState)";
    public const string TransferCode = "battle.debriefing-transfer-unsupported (Phase 8 branch 9, TransferBaseState)";
    public const string CutsceneCode = "battle.cutscene-unsupported (Phase 8 branch 11, CutsceneState)";

    private const string Category = "debriefing";
    private const int RowHeight = 8, ListHeight = 80, Gap = 5;

    private readonly Action _closed;
    private readonly Func<bool>? _isBusy;
    private int _page;
    private string _currentTooltip = "";
    private bool _cutsceneNamed;

    /// <param name="context">The screen context.</param>
    /// <param name="report">What is shown.</param>
    /// <param name="closed">Runs after OK has taken the screen off the stack.</param>
    /// <param name="isResearched">Whether a research is done, which may change the background; null without a campaign.</param>
    /// <param name="isBusy">Whether the host runs a command, so that what follows OK cannot be asked of it: OK says so then and is pressed again. Null for a host that never does.</param>
    public DebriefingState(ScreenContext context, MissionDebriefReport report, Action closed, Func<string, bool>? isResearched = null, Func<bool>? isBusy = null)
        : base(context)
    {
        Report = report ?? throw new ArgumentNullException(nameof(report));
        _closed = closed ?? throw new ArgumentNullException(nameof(closed));
        _isBusy = isBusy;
        Window = new Window(this, 320, 200);
        Ok = new TextButton(40, 12, 16, 180);
        Stats = new TextButton(60, 12, 244, 180);
        Sell = new TextButton(60, 12, 176, 180);
        Transfer = new TextButton(80, 12, 88, 180);
        Title = new Text(300, 17, 16, 8);
        Item = new Text(180, 9, 16, 24);
        Quantity = new Text(50, 9, 204, 24);
        Score = new Text(50, 9, 254, 24);
        Recovery = new Text(180, 9, 16, 60);
        Rating = new Text(200, 9, 64, 180);
        StatRows = new TextList(288, ListHeight, 16, 32);
        RecoveryRows = new TextList(288, ListHeight, 16, 32);
        Total = new TextList(288, 9, 16, 12);
        Soldier = new Text(90, 9, 16, 24);
        SoldierRows = new TextList(288, 144, 16, 32);
        Tooltip = new Text(200, 9, 64, 180);
        ItemRows = new TextList(288, 144, 16, 32);

        SetInterface(Category);
        var columns = 0;

        Add(Window, "window", Category);
        foreach (var button in new[] { Ok, Stats, Sell, Transfer }) Add(button, "button", Category);
        Add(Title, "heading", Category);
        foreach (var text in new[] { Item, Quantity, Score, Recovery, Rating }) Add(text, "text", Category);
        Add(StatRows, "list", Category);
        Add(RecoveryRows, "list", Category);
        Add(Total, "totals", Category);
        Add(Soldier, "text", Category);
        Columns =
        [
            Column("STR_TIME_UNITS_ABBREVIATION", "STR_TIME_UNITS"), Column("STR_STAMINA_ABBREVIATION", "STR_STAMINA"), Column("STR_HEALTH_ABBREVIATION", "STR_HEALTH"),
            Column("STR_BRAVERY_ABBREVIATION", "STR_BRAVERY"), Column("STR_REACTIONS_ABBREVIATION", "STR_REACTIONS"), Column("STR_FIRING_ACCURACY_ABBREVIATION", "STR_FIRING_ACCURACY"),
            Column("STR_THROWING_ACCURACY_ABBREVIATION", "STR_THROWING_ACCURACY"), Column("STR_MELEE_ACCURACY_ABBREVIATION", "STR_MELEE_ACCURACY"), Column("STR_STRENGTH_ABBREVIATION", "STR_STRENGTH"),
            report.ManaEnabled ? Column("STR_MANA_ABBREVIATION", "STR_MANA_POOL") : Column("STR_PSIONIC_STRENGTH_ABBREVIATION", "STR_PSIONIC_STRENGTH"),
            Column("STR_PSIONIC_SKILL_ABBREVIATION", "STR_PSIONIC_SKILL"),
        ];
        Add(SoldierRows, "list", Category);
        Add(Tooltip, "text", Category);
        Add(ItemRows, "list", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category, isResearched);

        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => Close());
        Ok.OnKeyboardPress(_ => Close(), Context.Keys["keyOk"]);
        Ok.OnKeyboardPress(_ => Close(), Context.Keys["keyCancel"]);
        Stats.OnMouseClick(_ =>
        {
            _page = (_page + 1) % 3;
            ApplyVisibility();
        });
        Sell.SetText(Tr("STR_SELL").Text);
        Sell.OnMouseClick(_ => Refuse(SellCode));
        Transfer.SetText(Tr("STR_TRANSFER_UC").Text);
        Transfer.OnMouseClick(_ => Refuse(TransferCode));

        Title.SetBig();
        Title.SetText(Tr(report.Title).Text);
        Item.SetText(Tr("STR_LIST_ITEM").Text);
        Quantity.SetText(Tr("STR_QUANTITY_UC").Text);
        Quantity.SetAlign(TextHorizontalAlign.Right);
        Score.SetText(Tr("STR_SCORE").Text);
        Score.SetAlign(TextHorizontalAlign.Right);
        foreach (var list in new[] { StatRows, RecoveryRows })
        {
            list.SetColumns(188, 50, 50);
            list.SetAlign(TextHorizontalAlign.Right, 1);
            list.SetAlign(TextHorizontalAlign.Right, 2);
            list.Dot = true;
        }
        Total.SetColumns(238, 50);
        Total.SetAlign(TextHorizontalAlign.Right, 1);
        Total.Dot = true;

        Soldier.SetText(Tr("STR_NAME_UC").Text);
        // The last column is there for the dots up to the line's end.
        SoldierRows.SetColumns([90, .. Columns.Select(static _ => 18), 0]);
        SoldierRows.SetAlign(TextHorizontalAlign.Right);
        SoldierRows.SetAlign(TextHorizontalAlign.Left, 0);
        SoldierRows.Dot = true;

        ItemRows.SetColumns(Math.Clamp(Context.Content.GetInterface(Category).GetElement("list").Custom, 90, 254), 18);
        ItemRows.SetAlign(TextHorizontalAlign.Left);
        ItemRows.Dot = true;

        AddRows();
        PlaceRecovery();
        Rating.SetText(Tr("STR_RATING").Arg(Tr(report.Rating).Text).Text);
        ApplyVisibility();

        Text Column(string text, string tooltip)
        {
            var column = new Text(18, 9, 106 + 18 * columns++, 24);
            Add(column, "text", Category);
            column.SetAlign(TextHorizontalAlign.Right);
            column.SetText(Tr(text).Text);
            column.Tooltip = tooltip;
            column.OnMouseIn(_ =>
            {
                _currentTooltip = tooltip;
                Tooltip.SetText(Tr(tooltip).Text);
            });
            column.OnMouseOut(_ =>
            {
                if (_currentTooltip == tooltip) Tooltip.SetText("");
            });
            return column;
        }
    }

    public MissionDebriefReport Report { get; }
    public Window Window { get; }
    public TextButton Ok { get; }

    /// <summary>Turns the page, whose name it shows.</summary>
    public TextButton Stats { get; }
    public TextButton Sell { get; }
    public TextButton Transfer { get; }
    public Text Title { get; }

    /// <summary>The heading of the first column of the score's page and of the items'.</summary>
    public Text Item { get; }
    public Text Quantity { get; }
    public Text Score { get; }
    public Text Recovery { get; }
    public Text Rating { get; }
    public TextList StatRows { get; }
    public TextList RecoveryRows { get; }
    public TextList Total { get; }
    public Text Soldier { get; }

    /// <summary>The headings of what a soldier may have learnt; the last but one is the mana's in a mod with mana, else the psionic strength's.</summary>
    public IReadOnlyList<Text> Columns { get; }
    public TextList SoldierRows { get; }
    public Text Tooltip { get; }
    public TextList ItemRows { get; }

    /// <summary>The deployment's cutscene plays over the screen before it is seen; its code stands there until then.</summary>
    public override void Init()
    {
        base.Init();
        if (_cutsceneNamed || Report.Cutscene.Length == 0) return;
        _cutsceneNamed = true;
        Refuse($"{CutsceneCode}: {Report.Cutscene}");
    }

    private void AddRows()
    {
        foreach (var soldier in Report.SoldierStats)
        {
            string[] grown = ["tu", "stamina", "health", "bravery", "reactions", "firing", "throwing", "melee", "strength", Report.ManaEnabled ? "mana" : "psiStrength", "psiSkill"];
            SoldierRows.AddRow([soldier.Name, .. grown.Select(name => soldier.Growth.GetValueOrDefault(name) is not 0 and var value ? Flipped("+" + Number(value)) : ""), ""]);
        }
        var ammunition = unchecked((byte)(Context.Content.GetInterface(Category).GetElement("totals").Color ?? int.MaxValue));
        foreach (var (row, item) in Report.RecoveredItems.Index())
        {
            ItemRows.AddRow((item.IsAmmunition ? "  " : "") + Tr(item.Item).Text, Flipped(Number(item.Quantity)));
            if (item.IsAmmunition) ItemRows.SetRowColor(row, ammunition);
        }
        foreach (var row in Report.Rows)
            (row.Recovery ? RecoveryRows : StatRows).AddRow(Tr(row.Item).Text, Flipped(Number(row.Quantity)), UnicodeText.ColorFlip + Number(row.Score));
        Total.AddRow(Tr("STR_TOTAL_UC").Text, Number(Report.Total));
    }

    /// <summary>The recovery and the total go up to the rows above them; the recovery's list is cut to what is left of the screen, and scrolls.</summary>
    private void PlaceRecovery()
    {
        var recovered = Report.Rows.Count(static row => row.Recovery);
        var stats = Math.Min((Report.Rows.Count - recovered) * RowHeight, ListHeight);
        var recovery = Math.Min(recovered * RowHeight, ListHeight);
        if (stats + recovery > 120)
        {
            recovery = 120 - stats;
            if (recovery < ListHeight) RecoveryRows.SetHeight(recovery);
        }
        if (recovery > 0)
        {
            Recovery.SetText(Tr(Report.RecoveryHeading.Length != 0 ? Report.RecoveryHeading : "STR_BOUNTY").Text);
            Recovery.SetY(StatRows.Y + stats + Gap);
            RecoveryRows.SetY(Recovery.Y + 8);
            Total.SetY(RecoveryRows.Y + recovery + Gap);
        }
        else Total.SetY(StatRows.Y + stats + Gap);
    }

    private void ApplyVisibility()
    {
        var (score, soldiers, items) = (_page == 0, _page == 1, _page == 2);
        Item.SetVisible(score || items);
        foreach (var surface in new Surface[] { Quantity, Score, Recovery, Rating, StatRows, RecoveryRows, Total }) surface.SetVisible(score);
        foreach (var surface in new Surface[] { Soldier, SoldierRows, Tooltip }.Concat(Columns)) surface.SetVisible(soldiers);
        ItemRows.SetVisible(items);
        Sell.SetVisible(items && Report.SellShown);
        Transfer.SetVisible(items && Report.SellShown && Report.HasOtherBase);
        Stats.SetText(Tr(score ? "STR_STATS" : soldiers ? "STR_LOOT" : "STR_SCORE").Text);
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Flipped(string text) => UnicodeText.ColorFlip + text + UnicodeText.ColorFlip;

    private void Close()
    {
        if (_isBusy?.Invoke() == true)
        {
            Refuse(SessionReasons.CommandRunning);
            return;
        }
        PopState();
        _closed();
    }

    private void Refuse(string code)
    {
        var look = Context.Content.GetInterface(Category);
        Context.Screens!.Push(new ErrorMessageState(Context, code, Palette, look.GetElement("errorMessage").Color ?? int.MaxValue, "BACK01.SCR", look.GetElement("errorPalette").Color ?? int.MaxValue));
    }
}
