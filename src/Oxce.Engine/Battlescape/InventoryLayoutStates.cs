using System.Globalization;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>What <c>InventoryLoadState</c>, <c>InventorySaveState</c> and <c>InventoryPersonalState</c> have in common: a window over the inventory with a title, a list and a Cancel button.</summary>
public abstract class InventoryLayoutWindow : ScreenState
{
    private protected const string Category = "battlescape";

    private protected InventoryLayoutWindow(ScreenContext context, string title, Func<ScreenState, Window> window, Text titleText, TextList list, TextButton cancel, params IReadOnlyList<Surface> more)
        : base(context)
    {
        ToggleScreen();
        (Window, Title, List, Cancel) = (window(this), titleText, list, cancel);

        SetStandardPalette("PAL_BATTLESCAPE");

        Add(Window, "messageWindowBorder", Category);
        Add(Title, "messageWindows", Category);
        Add(List, "optionLists", Category);
        Add(Cancel, "messageWindowButtons", Category);
        foreach (var surface in more)
        {
            if (surface is TextButton) Add(surface, "messageWindowButtons", Category);
            else Add(surface);
        }

        CenterAllSurfaces();

        foreach (var surface in Surfaces) surface.SetHighContrast(true);
        SetWindowBackgroundImage(Window, "TAC00.SCR");

        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetText(Tr(title).Text);

        List.Selectable = true;
        List.SetBackground(Window);
        List.Margin = 8;

        Cancel.SetText(Tr("STR_CANCEL_UC").Text);
        Cancel.OnMouseClick(_ => PopState());
        Cancel.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);
    }

    public Window Window { get; }

    public Text Title { get; }

    public TextList List { get; }

    public TextButton Cancel { get; }

    /// <summary>The rows of the campaign's layouts, as many as <c>oxceMaxEquipmentLayoutTemplates</c> says: the armor in brackets, then the name, or that the layout has none or no items.</summary>
    private protected void ListLayouts(IReadOnlyList<GlobalInventoryLayoutView> layouts)
    {
        List.SetColumns(192);
        foreach (var layout in layouts.Take(Context.Ui.EquipmentLayoutsShown))
        {
            var name = layout.Empty ? Tr("STR_EMPTY_SLOT_N").Arg(layout.Index + 1).Text
                : layout.Name.Length == 0 ? Tr("STR_UNNAMED_SLOT_N").Arg(layout.Index + 1).Text : layout.Name;
            List.AddRow(layout.ArmorId.Length == 0 ? name : $"[{Tr(layout.ArmorId).Text}{ArmorEnd}{name}");
        }
    }

    /// <summary>What ends the armor before a layout's name.</summary>
    private protected const string ArmorEnd = "] ";
}

/// <summary><c>InventoryLoadState</c>: the campaign's equipment layouts, of which a click takes one.</summary>
public sealed class InventoryLoadState : InventoryLayoutWindow
{
    /// <param name="context">The screen context.</param>
    /// <param name="layouts">The campaign's layouts.</param>
    /// <param name="chosen">Told the index of the layout clicked, before the window closes.</param>
    public InventoryLoadState(ScreenContext context, IReadOnlyList<GlobalInventoryLayoutView> layouts, Action<int> chosen)
        : base(context, "STR_LOAD_EQUIPMENT_TEMPLATE", static state => new Window(state, 240, 136, 40, 37, WindowPopup.Both), new Text(230, 16, 45, 47), new TextList(208, 80, 48, 60), new TextButton(120, 16, 90, 148))
    {
        ArgumentNullException.ThrowIfNull(layouts);
        ArgumentNullException.ThrowIfNull(chosen);
        ListLayouts(layouts);
        List.OnMouseClick(_ =>
        {
            chosen(List.SelectedRow);
            PopState();
        });
    }
}

/// <summary>
/// <c>InventorySaveState</c>: the campaign's equipment layouts, one of which takes what the unit carries. A left press on a row chooses it and opens the edit for its name; Enter or a button saves. A right press takes
/// the edit and the choice away. No other press chooses a row, a deliberate difference (ADR 0056): in the reference any press does, so that its buttons then save over a layout under an empty name.
/// </summary>
public sealed class InventorySaveState : InventoryLayoutWindow
{
    private readonly Func<int, string, bool, bool> _save;
    private int _selectedRow = -1;
    private string _selected = "";

    /// <param name="context">The screen context.</param>
    /// <param name="layouts">The campaign's layouts.</param>
    /// <param name="save">Told the index, the name and whether the armor is kept too. The window closes when it answers true, and else keeps the name for another try.</param>
    public InventorySaveState(ScreenContext context, IReadOnlyList<GlobalInventoryLayoutView> layouts, Func<int, string, bool, bool> save)
        : this(context, layouts, save, new TextButton(70, 16, 50, 148), new TextButton(70, 16, 126, 148))
    {
    }

    private InventorySaveState(ScreenContext context, IReadOnlyList<GlobalInventoryLayoutView> layouts, Func<int, string, bool, bool> save, TextButton plain, TextButton withArmor)
        : base(context, "STR_SAVE_EQUIPMENT_TEMPLATE", static state => new Window(state, 240, 136, 40, 37, WindowPopup.Both), new Text(230, 16, 45, 47), new TextList(208, 80, 48, 60), new TextButton(70, 16, 201, 148),
            plain, withArmor)
    {
        ArgumentNullException.ThrowIfNull(layouts);
        _save = save ?? throw new ArgumentNullException(nameof(save));
        (Save, SaveWithArmor) = (plain, withArmor);
        // It is put over a row when it opens, so it is not centred.
        Edit = new TextEdit(this, 188, 9);
        Add(Edit);
        ListLayouts(layouts);
        List.OnMousePress(PressRow);

        Save.SetText(Tr("STR_SAVE_UC").Text);
        Save.OnMouseClick(_ => SaveLayout(withArmor: false));
        SaveWithArmor.SetText(Tr("STR_SAVE_UC").Text + "+");
        SaveWithArmor.OnMouseClick(_ => SaveLayout(withArmor: true));

        Edit.SetHighContrast(true);
        Edit.SetColor(List.SecondaryColor);
        Edit.SetVisible(false);
        Edit.OnKeyboardPress(_ => SaveLayout(withArmor: false), TextEdit.KeyReturn);
        Edit.OnKeyboardPress(_ => SaveLayout(withArmor: false), TextEdit.KeyKeypadEnter);
    }

    public TextButton Save { get; }

    public TextButton SaveWithArmor { get; }

    /// <summary>The name of the layout, in the place of the row that is pressed.</summary>
    public TextEdit Edit { get; }

    private void PressRow(InterfaceAction action)
    {
        if (action.Button is not (InteractiveSurface.LeftButton or InteractiveSurface.RightButton)) return;
        if (_selectedRow != -1) List.SetCellText(_selectedRow, 0, _selected);
        if (action.Button == InteractiveSurface.RightButton)
        {
            _selectedRow = -1;
            Edit.SetText("");
            Edit.SetVisible(false);
            Edit.SetFocus(false, modal: false);
            List.SetScrolling(true);
            return;
        }

        _selectedRow = List.SelectedRow;
        _selected = List.GetCellText(_selectedRow, 0);
        List.SetCellText(_selectedRow, 0, "");
        // Without the armor.
        var end = _selected.IndexOf(ArmorEnd, StringComparison.Ordinal);
        Edit.SetText(end < 0 ? _selected : _selected[(end + ArmorEnd.Length)..]);
        Edit.SetX(List.GetColumnX(0));
        Edit.SetY(List.GetRowY(_selectedRow));
        Edit.SetVisible(true);
        Edit.SetFocus(true, modal: false);
        List.SetScrolling(false);
    }

    private void SaveLayout(bool withArmor)
    {
        if (_selectedRow < 0) return;
        if (_save(_selectedRow, Edit.Content, withArmor)) PopState();
    }
}

/// <summary><c>InventoryPersonalState</c>: what the soldier's personal layout has, each kind of item with its number and the ammunition loaded in it counted as its own.</summary>
public sealed class InventoryPersonalState : InventoryLayoutWindow
{
    /// <param name="context">The screen context.</param>
    /// <param name="layout">The soldier's layout.</param>
    /// <param name="order">An item's place in the list and whether it is ammunition, by its type.</param>
    public InventoryPersonalState(ScreenContext context, PersonalInventoryLayoutView layout, Func<string, (int ListOrder, bool IsAmmo)> order)
        : base(context, "STR_PERSONAL_EQUIPMENT", static state => new Window(state, 196, 160, 64, 20, WindowPopup.Both), new Text(186, 16, 69, 30), new TextList(164, 104, 72, 44), new TextButton(144, 16, 90, 156))
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(order);
        List.SetColumns(136, 12);
        // The row is there without an armor too.
        if (Context.Ui.PersonalLayoutWithArmor) List.AddRow(layout.ArmorId.Length == 0 ? "" : Tr(layout.ArmorId).Text, "");
        // The reference leaves items of one place in the list in no defined order.
        foreach (var (type, count, (_, isAmmo)) in layout.Items.SelectMany(static item => item.AmmoItems.Where(static ammo => ammo.Length != 0).Prepend(item.ItemType)).CountBy(static type => type)
            .Select(item => (item.Key, item.Value, Rule: order(item.Key))).OrderBy(static item => item.Rule.ListOrder).ThenBy(static item => item.Key, StringComparer.Ordinal))
            List.AddRow((isAmmo ? "  " : "") + Tr(type).Text, count.ToString(CultureInfo.InvariantCulture));
    }
}
