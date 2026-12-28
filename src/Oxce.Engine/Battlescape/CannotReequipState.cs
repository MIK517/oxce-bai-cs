using System.Globalization;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary><c>CannotReequipState</c>: what the stores did not have to equip the crafts again. The craft's equipment opens it too (Phase 8 branch 8).</summary>
public sealed class CannotReequipState : DebriefingWindowState
{
    public const string ManufactureCode = "battle.reequip-manufacture-unsupported (Phase 8 branch 9, ManufactureState)";
    public const string PurchaseCode = "battle.reequip-purchase-unsupported (Phase 8 branch 9, PurchaseState)";

    private const string Category = "cannotReequip";

    private readonly IReadOnlyList<ReportMissingItem> _missing;

    /// <param name="context">The screen context.</param>
    /// <param name="missing">The items that are missing.</param>
    /// <param name="closed">Runs after OK has taken the window off the stack.</param>
    /// <param name="isResearched">Whether a research is done, which may change the background; null without a campaign.</param>
    /// <param name="isBusy">Whether the host runs a command, so that OK waits; null for a host that never does.</param>
    public CannotReequipState(ScreenContext context, IReadOnlyList<ReportMissingItem> missing, Action closed, Func<string, bool>? isResearched = null, Func<bool>? isBusy = null)
        : base(context, closed, isBusy)
    {
        _missing = missing ?? throw new ArgumentNullException(nameof(missing));
        Window = new Window(this, 320, 200);
        Manufacture = new TextButton(128, 14, 10, 178);
        Purchase = new TextButton(128, 14, 144, 178);
        Ok = new TextButton(34, 14, 278, 178);
        Title = new Text(220, 32, 50, 8);
        Item = new Text(142, 9, 10, 50);
        Quantity = new Text(88, 9, 152, 50);
        Craft = new Text(74, 9, 218, 50);
        Items = new TextList(288, 112, 8, 58);

        SetInterface(Category);

        Add(Window, "window", Category);
        foreach (var button in new[] { Manufacture, Purchase, Ok }) Add(button, "button", Category);
        Add(Title, "heading", Category);
        foreach (var text in new[] { Item, Quantity, Craft }) Add(text, "text", Category);
        Add(Items, "list", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category, isResearched);

        Manufacture.SetText(Tr("STR_MANUFACTURE").Text);
        Manufacture.OnMouseClick(_ => Refuse(ManufactureCode));
        Purchase.SetText(Tr("STR_PURCHASE_RECRUIT").Text);
        Purchase.OnMouseClick(_ => Refuse(PurchaseCode));
        ClosesBy(Ok);

        Title.SetText(Tr("STR_NOT_ENOUGH_EQUIPMENT_TO_FULLY_RE_EQUIP_SQUAD").Text);
        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetBig();
        Title.SetWordWrap(true);

        Item.SetText(Tr("STR_ITEM").Text);
        Quantity.SetText(Tr("STR_QUANTITY_UC").Text);
        Craft.SetText(Tr("STR_CRAFT").Text);

        Items.SetColumns(162, 46, 80);
        Items.Selectable = true;
        Items.SetBackground(Window);
        Items.Margin = 2;
    }

    public Window Window { get; }
    public TextButton Manufacture { get; }
    public TextButton Purchase { get; }
    public TextButton Ok { get; }
    public Text Title { get; }

    /// <summary>The headings of the three columns.</summary>
    public Text Item { get; }
    public Text Quantity { get; }
    public Text Craft { get; }
    public TextList Items { get; }

    /// <summary>The list is made anew each time that the window is shown.</summary>
    public override void Init()
    {
        base.Init();
        Items.ClearList();
        foreach (var item in _missing.Where(static item => item.Quantity > 0))
            Items.AddRow(Tr(item.Item).Text, item.Quantity.ToString(CultureInfo.InvariantCulture),
                item.CraftName.Length != 0 ? item.CraftName : GeoscapeScreens.DefaultCraftName(item.CraftType, item.CraftId, id => Tr(id).Text));
    }

    private protected override void Refuse(string code) => Refuse(code, Category, Ok);
}
