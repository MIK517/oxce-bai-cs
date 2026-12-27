using Oxce.Engine.Widgets;

namespace Oxce.Engine.Battlescape;

/// <summary>What the buttons of <see cref="ExtendedInventoryLinksState"/> do in the inventory below, once the window has closed. The armor and the avatar are asked for in a base alone.</summary>
public sealed record InventoryLinks(Action SaveLayout, Action LoadLayout, Action SavePersonal, Action LoadPersonal, Action Notes, Action Ufopaedia, Action AutoEquip, Action? Armor = null, Action? Avatar = null);

/// <summary><c>ExtendedInventoryLinksState</c>: the inventory's keys as buttons, with those for a base or before a battle shown only there.</summary>
public sealed class ExtendedInventoryLinksState : ScreenState
{
    private const string Category = "oxceLinks";

    /// <param name="context">The screen context.</param>
    /// <param name="links">What the buttons do.</param>
    /// <param name="depth">The battle's depth, which picks the palette.</param>
    /// <param name="inBase">Whether the inventory is a base's.</param>
    /// <param name="beforeMission">Whether the battle has not begun.</param>
    public ExtendedInventoryLinksState(ScreenContext context, InventoryLinks links, int depth, bool inBase, bool beforeMission)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(links);
        ToggleScreen();
        Window = new Window(this, 256, inBase ? 180 : 166, 32, inBase ? 10 : 24, WindowPopup.Both);
        Title = new Text(220, 17, 50, inBase ? 33 : 56);
        var places = 0;
        Armor = Place();
        Avatar = Place();
        SaveLayout = Place();
        LoadLayout = Place();
        SavePersonal = Place();
        LoadPersonal = Place();
        Notes = Place();
        Ufopaedia = Place();
        AutoEquip = Place();
        Ok = Place();

        SetInterface(Category, battleDepth: depth);

        Add(Window, "window", Category);
        Add(Title, "text", Category);
        foreach (var button in (TextButton[])[Ok, Armor, Avatar, SaveLayout, LoadLayout, SavePersonal, LoadPersonal, Notes, Ufopaedia, AutoEquip]) Add(button, "button", Category);

        CenterAllSurfaces();

        Title.SetBig();
        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetText(Tr("STR_EXTENDED_LINKS").Text);

        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => PopState());
        Ok.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        Link(Armor, "STR_INVENTORY_ARMOR", links.Armor, inBase);
        Link(Avatar, "STR_INVENTORY_AVATAR", links.Avatar, inBase);
        Link(SaveLayout, "STR_SAVE_EQUIPMENT_TEMPLATE", links.SaveLayout, beforeMission);
        Link(LoadLayout, "STR_LOAD_EQUIPMENT_TEMPLATE", links.LoadLayout, beforeMission);
        Link(SavePersonal, "STR_SAVE_PERSONAL_EQUIPMENT", links.SavePersonal, beforeMission);
        Link(LoadPersonal, "STR_LOAD_PERSONAL_EQUIPMENT", links.LoadPersonal, beforeMission);
        Link(Notes, "STR_NOTES", links.Notes, shown: true);
        Link(Ufopaedia, "STR_UFOPAEDIA", links.Ufopaedia, shown: true);
        Link(AutoEquip, "STR_AUTO_EQUIP", links.AutoEquip, beforeMission);

        // The background too, so the category's own (setWindowBackground) is never seen.
        ApplyBattlescapeTheme(Category);

        // From the top: two columns with oxceFatFingerLinks, else one.
        TextButton Place()
        {
            var place = places++;
            return Context.Ui.FatFingerLinks ? new TextButton(116, 25, place % 2 == 0 ? 44 : 161, 50 + place / 2 * 26) : new TextButton(220, 12, 50, 50 + place * 13);
        }

        void Link(TextButton button, string text, Action? act, bool shown)
        {
            button.SetText(Tr(text).Text);
            button.SetVisible(shown);
            button.OnMouseClick(_ =>
            {
                PopState();
                act?.Invoke();
            });
        }
    }

    public Window Window { get; }
    public Text Title { get; }
    public TextButton Armor { get; }
    public TextButton Avatar { get; }
    public TextButton SaveLayout { get; }
    public TextButton LoadLayout { get; }
    public TextButton SavePersonal { get; }
    public TextButton LoadPersonal { get; }
    public TextButton Notes { get; }
    public TextButton Ufopaedia { get; }
    public TextButton AutoEquip { get; }
    public TextButton Ok { get; }
}
