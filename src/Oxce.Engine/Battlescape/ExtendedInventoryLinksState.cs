using Oxce.Engine.Widgets;

namespace Oxce.Engine.Battlescape;

/// <summary>What the buttons of <see cref="ExtendedInventoryLinksState"/> do in the inventory below, once the window has closed. The armor and the avatar are asked for in a base alone.</summary>
public sealed record InventoryLinks(Action SaveLayout, Action LoadLayout, Action SavePersonal, Action LoadPersonal, Action Notes, Action Ufopaedia, Action AutoEquip, Action? Armor = null, Action? Avatar = null);

/// <summary><c>ExtendedInventoryLinksState</c>: the inventory's keys as buttons, with those for a base or before a battle shown only there.</summary>
public sealed class ExtendedInventoryLinksState : ExtendedLinksWindow
{
    /// <param name="context">The screen context.</param>
    /// <param name="links">What the buttons do.</param>
    /// <param name="depth">The battle's depth, which picks the palette.</param>
    /// <param name="inBase">Whether the inventory is a base's.</param>
    /// <param name="beforeMission">Whether the battle has not begun.</param>
    public ExtendedInventoryLinksState(ScreenContext context, InventoryLinks links, int depth, bool inBase, bool beforeMission)
        : base(context, depth, high: inBase)
    {
        ArgumentNullException.ThrowIfNull(links);
        Armor = Link(0, "STR_INVENTORY_ARMOR", links.Armor, inBase);
        Avatar = Link(1, "STR_INVENTORY_AVATAR", links.Avatar, inBase);
        SaveLayout = Link(2, "STR_SAVE_EQUIPMENT_TEMPLATE", links.SaveLayout, beforeMission);
        LoadLayout = Link(3, "STR_LOAD_EQUIPMENT_TEMPLATE", links.LoadLayout, beforeMission);
        SavePersonal = Link(4, "STR_SAVE_PERSONAL_EQUIPMENT", links.SavePersonal, beforeMission);
        LoadPersonal = Link(5, "STR_LOAD_PERSONAL_EQUIPMENT", links.LoadPersonal, beforeMission);
        Notes = Link(6, "STR_NOTES", links.Notes);
        Ufopaedia = Link(7, "STR_UFOPAEDIA", links.Ufopaedia);
        AutoEquip = Link(8, "STR_AUTO_EQUIP", links.AutoEquip, beforeMission);
    }

    public TextButton Armor { get; }
    public TextButton Avatar { get; }
    public TextButton SaveLayout { get; }
    public TextButton LoadLayout { get; }
    public TextButton SavePersonal { get; }
    public TextButton LoadPersonal { get; }
    public TextButton Notes { get; }
    public TextButton Ufopaedia { get; }
    public TextButton AutoEquip { get; }
}
