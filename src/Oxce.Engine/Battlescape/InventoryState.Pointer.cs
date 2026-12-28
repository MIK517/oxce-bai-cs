using System.Globalization;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>What the pointer is on: the item with its ammunition (<c>InventoryState::invMouseOver</c>, <c>think</c>, <c>calculateCurrentDamageTooltip</c>), a button or the paperdoll.</summary>
public sealed partial class InventoryState
{
    /// <summary>The steps of the animation that each of a weapon's kinds of ammunition is shown for; the first is shown for one more.</summary>
    private const int AmmoSteps = 10;

    /// <summary>The colour within the frame of the ammunition's picture.</summary>
    private const byte AmmoBackground = 15;

    /// <summary>What the last button entered is (<c>_currentTooltip</c>), whose text stays while the pointer is on it.</summary>
    private string _tooltip = "";

    /// <summary>The weapon whose ammunition is shown (<c>_mouseHoverItem</c>), since which step of the animation, and what of it is drawn at which.</summary>
    private int? _ammoOf;
    private int _ammoSince;
    private (BattleInventoryAmmoView Ammo, int Step)? _ammoDrawn;

    /// <summary>The item whose damage is told while Alt is held, and the text.</summary>
    private int? _damageOf;
    private string _damage = "";

    /// <summary>Which pictures the template buttons have: none while the ammunition is shown in their place.</summary>
    private string? _templatePictures;

    /// <summary>The name of what the pointer is on.</summary>
    public Text ItemText { get; }

    /// <summary>What is left of the ammunition or the medikit that the pointer is on.</summary>
    public Text AmmoText { get; }

    /// <summary>The ammunition in the weapon that the pointer is on.</summary>
    public Surface AmmoPicture { get; }

    private void HookPointer()
    {
        Explain(OkButton, "STR_OK", ShowOkTooltip);
        Explain(PreviousButton, "STR_PREVIOUS_UNIT");
        Explain(NextButton, "STR_NEXT_UNIT");
        Explain(UnloadButton, "STR_UNLOAD_WEAPON");
        Explain(GroundButton, "STR_SCROLL_RIGHT");
        Explain(RankButton, "STR_UNIT_STATS");
        Explain(CreateTemplateButton, "STR_CREATE_INVENTORY_TEMPLATE");
        // Its tooltip goes with its picture.
        Explain(ApplyTemplateButton, ApplyTemplateButton.Tooltip);
        Explain(LinksButton, "STR_EXTENDED_LINKS");
        if (!_look.InventoryOverlapsPaperdoll)
        {
            // Whatever the tooltips' option says.
            ArmorButton.OnMouseIn(_ => ShowArmorTooltip());
            ArmorButton.OnMouseOut(_ => HideTooltip(ArmorButton));
        }
        Items.OnMouseOver(_ => ShowHovered());
        Items.OnMouseOut(_ => LeaveItem());

        // txtTooltipIn and txtTooltipOut.
        void Explain(BattlescapeButton button, string tooltip, Action? show = null)
        {
            button.Tooltip = tooltip;
            button.OnMouseIn(_ =>
            {
                if (Items.HeldItem is not null || !Context.Ui.BattleTooltips) return;
                _tooltip = button.Tooltip;
                if (show is null) ItemText.SetText(Tr(_tooltip).Text);
                else show();
            });
            button.OnMouseOut(_ =>
            {
                if (Context.Ui.BattleTooltips) HideTooltip(button);
            });
        }
    }

    private void HideTooltip(InteractiveSurface surface)
    {
        if (Items.HeldItem is not null || _tooltip != surface.Tooltip) return;
        _tooltip = "";
        ItemText.SetText("");
    }

    /// <summary>InventoryState::txtTooltipInExtraOK: before the battle with its time of day, which a star marks as neither.</summary>
    private void ShowOkTooltip()
    {
        var text = Tr(_tooltip).Text;
        if (!_inBattle)
        {
            var shade = _battle.Model.Overview?.GlobalShade ?? 0;
            text += " - " + (shade > 0 && shade > _look.MaximumDarknessToSeeUnits ? Tr("STR_NIGHT").Text : Tr("STR_DAY").Text + (shade > 0 ? "*" : ""));
        }
        ItemText.SetText(text);
    }

    /// <summary>InventoryState::txtArmorTooltipIn.</summary>
    private void ShowArmorTooltip()
    {
        if (Items.HeldItem is not null || Items.View is not { } view) return;
        _tooltip = ArmorButton.Tooltip = view.ArmorId;
        var type = _battle.Queries.QueryUnitInfo(view.UnitId)?.Soldier is { } soldier && _sprites.Soldier(soldier.SoldierType).ShowsType ? Tr(soldier.SoldierType).Text + ": " : "";
        ItemText.SetText(type + Tr(view.ArmorId).Text + (view.ArmorWeight != 0 ? Weighing(view.ArmorWeight) : ""));
    }

    private static string Weighing(int weight) => string.Create(CultureInfo.InvariantCulture, $" [{weight}]");

    /// <summary>InventoryState::refreshMouse: what is under a pointer that rests may be another item now.</summary>
    private void RefreshPointer()
    {
        if (!Items.IsHovered) return;
        Items.Hover();
        ShowHovered();
    }

    /// <summary>InventoryState::invMouseOver. While the pointer holds an item, what was shown of it stays.</summary>
    private void ShowHovered()
    {
        if (Items.HeldItem is not null) return;
        var item = Items.HoveredItem;
        var alt = (Context.Modifiers & InputKeyModifiers.Alt) != 0;
        if (item?.ItemId != _ammoOf) (_ammoOf, _ammoSince) = (item?.ItemId, Items.AnimationFrame);
        var asked = alt && item?.ItemId != _damageOf;
        if (!alt || asked) (_damageOf, _damage) = (alt ? item?.ItemId : null, "");
        ClearAmmoPicture();
        if (item is null)
        {
            if (_tooltip.Length == 0) ItemText.SetText("");
            AmmoText.SetText("");
            ShowTemplateButtons(true);
            return;
        }
        if (asked && item is { BodyName: null, Researched: true }) _damage = DamageOf(item);
        var name = item.BodyName is { } body ? NameOf(body)
            : !item.Researched ? Tr("STR_ALIEN_ARTIFACT").Text
            : alt ? _damage : string.Join(' ', item.AmmoNames.Prepend(item.Name).Select(id => Tr(id).Text));
        ItemText.SetText(alt ? name : name + Weighing(item.Weight));
        if (item.Ammo is not null)
        {
            // Think shows it.
            ShowTemplateButtons(false);
            AmmoText.SetText("");
            return;
        }
        _ammoOf = null;
        ShowTemplateButtons(true);
        AmmoText.SetText(item.RoundsLeft is { } rounds ? Tr("STR_AMMO_ROUNDS_LEFT").Arg(rounds).Text
            : _sprites.HandItem(item.ItemType).IsMedikit ? Tr("STR_MEDI_KIT_QUANTITIES_LEFT").Arg(item.PainKillerQuantity).Arg(item.StimulantQuantity).Arg(item.HealQuantity).Text : "");
    }

    /// <summary>InventoryState::calculateCurrentDamageTooltip, whose numbers are the host's.</summary>
    private string DamageOf(BattleInventoryItemView item)
    {
        if (Items.View is not { } view || _battle.Queries.QueryInventoryDamage(view.UnitId, item.ItemId) is not { } damage) return "";
        return Tr("STR_DAMAGE_UC_").Arg(damage.Range is { } range ? string.Create(CultureInfo.InvariantCulture, $"{range.Least}-{range.Most}{(damage.TwoDice ? "*" : "")}") : Tr("STR_UNKNOWN").Text).Text;
    }

    /// <summary>InventoryState::invMouseOut.</summary>
    private void LeaveItem()
    {
        ClearItem();
        Items.Leave();
        (_ammoOf, _damageOf, _damage) = (null, null, "");
        ShowTemplateButtons(true);
    }

    private void ClearItem()
    {
        ItemText.SetText("");
        AmmoText.SetText("");
        ClearAmmoPicture();
    }

    private void ClearAmmoPicture()
    {
        _ammoDrawn = null;
        AmmoPicture.Buffer!.Clear();
    }

    /// <summary>InventoryState::think: the kinds of ammunition in the weapon one after the other, each with its rounds.</summary>
    private void ShowAmmo()
    {
        if (_ammoOf is not { } weapon) return;
        if (Items.Item(weapon)?.Ammo is not { Count: > 0 } ammo)
        {
            if (_ammoDrawn is not null) ClearAmmoPicture();
            return;
        }
        var step = Items.AnimationFrame;
        var shown = ammo[Math.Max((step - _ammoSince) / AmmoSteps - 1, 0) % ammo.Count];
        if (_ammoDrawn == (shown, step)) return;
        _ammoDrawn = (shown, step);
        AmmoText.SetText(Tr("STR_AMMO_ROUNDS_LEFT").Arg(shown.Rounds).Text);
        AmmoPicture.DrawRect(0, 0, AmmoPicture.Width, AmmoPicture.Height, _gridColor);
        AmmoPicture.DrawRect(1, 1, AmmoPicture.Width - 2, AmmoPicture.Height - 2, AmmoBackground);
        Items.DrawInHand(AmmoPicture.Buffer!, shown.ItemId, shown.ItemType);
    }

    /// <summary>InventoryState::updateTemplateButtons.</summary>
    private void ShowTemplateButtons(bool visible)
    {
        if (_inBattle) return;
        var pictures = !visible ? "" : _template.Count == 0 ? "InvPasteEmpty" : "InvPaste";
        if (pictures == _templatePictures) return;
        _templatePictures = pictures;
        if (!visible)
        {
            CreateTemplateButton.Buffer!.Clear();
            ApplyTemplateButton.Buffer!.Clear();
            return;
        }
        DrawOn(CreateTemplateButton, _template.Count == 0 ? "InvCopy" : "InvCopyActive");
        DrawOn(ApplyTemplateButton, pictures);
        ApplyTemplateButton.Tooltip = _template.Count == 0 ? "STR_CLEAR_INVENTORY" : "STR_APPLY_INVENTORY_TEMPLATE";
    }
}
