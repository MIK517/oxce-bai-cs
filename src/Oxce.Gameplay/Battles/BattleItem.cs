using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Globals;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// An item in a battle (BattleItem): on a tile or carried by a unit, in an inventory slot. IDs follow
/// <c>SavedBattleGame::getCurrentItemId</c>, in creation order.
/// </summary>
internal sealed class BattleItem(int id, string itemType)
{
    public int Id { get; } = id;
    /// <summary>The item rule; only <c>BattleItem::convertToCorpse</c> changes it (a corpse takes the corpse rule of another armor).</summary>
    public string ItemType
    {
        get => _itemType;
        set
        {
            if (value == _itemType) return;
            _itemType = value;
            Counted();
            _rule = null;
        }
    }

    private string _itemType = itemType;
    private RuntimeItemRule? _rule;

    /// <summary>The counter of the battle that holds the item, null before it is added to one.</summary>
    internal BattleChangeCounter? Changes { get; set; }

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Counted();
    }

    /// <summary>As <see cref="Set"/>, for a value that decides what its unit carries (<see cref="BattleChangeCounter.ItemPlaces"/>).</summary>
    private void Place<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        Changes?.NoteItemPlace();
        Set(ref field, value);
    }

    private void Counted()
    {
        Changes?.Count();
        Changes?.NoteItem();
    }

    /// <summary>
    /// The item rule object (<c>BattleItem::_rules</c>), resolved by <see cref="BindRule"/> when the item is created or restored and
    /// whenever its type changes; throws an InvalidOperationException when no rule is bound (an item built by hand and never added to a
    /// battle with rules).
    /// </summary>
    internal RuntimeItemRule Rule => _rule ?? throw new InvalidOperationException($"Item {ItemType} has no bound rule.");

    /// <summary>The battle's fields of <see cref="Rule"/>.</summary>
    internal RuntimeBattleItem BattleRule => Rule.Battle;

    /// <summary>Whether a rule is bound.</summary>
    internal bool HasRule => _rule is not null;

    /// <summary>Resolves <see cref="ItemType"/> in the catalog; an unknown type leaves the item without a rule.</summary>
    internal void BindRule(RuntimeRuleCatalog rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        _rule = rules.Items.TryGet(_itemType, out var handle) ? rules.Items[handle].Value : null;
    }

    /// <summary>
    /// The order the item arrived on its tile or in its owner's inventory (Tile::getInventory and BattleUnit::getInventory push to the
    /// back): 0 until an inventory move or a relocation, then the battle's arrival counter. Ties keep creation order.
    /// </summary>
    public long ArrivalOrder { get; set => Place(ref field, value); }

    /// <summary>The tile the item lies on, or null while it is carried or nowhere.</summary>
    public BattlePosition? Tile { get; set => Set(ref field, value); }

    /// <summary>The unit carrying the item, or null.</summary>
    public int? OwnerUnitId { get; set => Place(ref field, value); }

    /// <summary>BattleItem::getPreviousOwner: the unit that carried it before (setOwner keeps the last owner), or null.</summary>
    public int? PreviousOwnerUnitId { get; set => Set(ref field, value); }

    /// <summary>BattleItem::getUnit: the unit a corpse item is (dead or unconscious), or null.</summary>
    public int? CorpseUnitId { get; set => Set(ref field, value); }

    /// <summary>BattleItem's <c>_inventoryMoveCostPercent</c>: starts at the rule's.</summary>
    public int InventoryMoveCostPercent { get; set => Set(ref field, value); } = 100;

    /// <summary>BattleItem::isFuseEnabled: the primed fuse has been triggered (setFuseTimer derives it).</summary>
    public bool FuseEnabled
    {
        get => _fuseEnabled;
        set => Set(ref _fuseEnabled, value);
    }

    private bool _fuseEnabled;

    /// <summary>BattleItem::getTurnFlag (<c>droppedOnAlienTurn</c>).</summary>
    public bool DroppedOnAlienTurn { get; set => Set(ref field, value); }

    /// <summary>The item's script values (owner <c>BattleItem</c>); null for an item created without content.</summary>
    internal ScriptValueState? ScriptValues { get; set; }

    /// <summary>
    /// BattleItem::setFuseTimer: the timer, and the fuse enabled for a primed timer (0 or more) when the rule's fuse trigger
    /// keeps the default behavior and neither a throw nor a proximity trigger sets it off.
    /// </summary>
    internal void SetFuseTimer(int turns, RuntimeBattleItem rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        FuseTimer = turns;
        var trigger = rule.FuseTrigger;
        FuseEnabled = turns >= 0 && !trigger.ThrowTrigger && !trigger.ProximityTrigger && trigger.DefaultBehavior;
    }

    /// <summary>The inventory slot rule (STR_GROUND on a tile) and the position in it.</summary>
    public string Slot { get; set => Place(ref field, value); } = "";
    public int SlotX { get; set => Set(ref field, value); }
    public int SlotY { get; set => Set(ref field, value); }

    /// <summary>BattleItem::getAmmoQuantity: starts at the rule's clip size.</summary>
    public int AmmoQuantity { get; set => Set(ref field, value); }

    /// <summary>BattleItem::getFuseTimer: -1 when not primed.</summary>
    public int FuseTimer
    {
        get => _fuseTimer;
        set => Set(ref _fuseTimer, value);
    }

    private int _fuseTimer = -1;

    /// <summary>The fuse a throw is tried with, which a refused one puts back: neither is counted as a change of the battle.</summary>
    internal void SetTrialFuse(int timer, bool enabled)
    {
        (_fuseTimer, _fuseEnabled) = (timer, enabled);
        // An attack that goes on tells its new fuse; a refused one drops its events.
        Changes?.NoteItem();
    }

    /// <summary>BattleItem::getXCOMProperty: recovered as X-COM's own equipment after the battle.</summary>
    public bool XcomProperty { get; set => Set(ref field, value); }

    /// <summary>
    /// BattleItem::_ammoItem: the item loaded in each of the four ammo slots (the weapon's own ID for a slot without
    /// compatible ammo, which needs none), or null.
    /// </summary>
    public int?[] AmmoSlots { get; } = new int?[AmmoSlotCount];

    /// <summary>What one of <see cref="AmmoSlots"/> holds.</summary>
    internal void SetAmmoSlot(int slot, int? itemId) => Set(ref AmmoSlots[slot], itemId);

    /// <summary>BattleItem::isWeaponWithAmmo: a firearm or melee weapon with at least one slot that takes ammo.</summary>
    public bool IsWeaponWithAmmo { get; set => Set(ref field, value); }

    /// <summary>BattleItem::isAmmo: loaded into a weapon.</summary>
    public bool IsAmmo { get; set => Set(ref field, value); }

    /// <summary>BattleItem::isSpecialWeapon: a unit's special built-in item, owned but in no inventory section.</summary>
    public bool IsSpecialWeapon { get; set => Set(ref field, value); }

    /// <summary>BattleItem::getHealQuantity, getPainKillerQuantity, getStimulantQuantity (medikits).</summary>
    public int HealQuantity { get; set => Set(ref field, value); }
    public int PainKillerQuantity { get; set => Set(ref field, value); }
    public int StimulantQuantity { get; set => Set(ref field, value); }

    /// <summary>RuleItem::AmmoSlotMax.</summary>
    internal const int AmmoSlotCount = 4;
}
