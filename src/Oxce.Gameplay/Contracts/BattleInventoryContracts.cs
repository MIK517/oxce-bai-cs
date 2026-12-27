using System.Collections.ObjectModel;
using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// <c>Inventory::mouseClick</c>'s drop: a unit's item goes to a position of an inventory section (a hand, a grid slot, or
/// the ground of the unit's tile). Before the first turn it costs nothing; in the battle it costs the section's time units.
/// A ground drop ignores the position: the ground holds any number of items and the screen arranges them. A drop on a position held by a weapon that takes
/// the item as ammunition loads it (<c>Inventory::mouseClick</c>'s "put item in weapon", with the cost of <c>tuLoad</c>); with <paramref name="Shift"/> over a loaded weapon
/// it swaps the clips (the quick swap). The port's ground has no positions, so a drop on the ground names the item it lands on:
/// <paramref name="OntoItemId"/> is a ground item of the unit's tile; a weapon with ammunition that the dropped item cannot stack with takes it as a load (the same
/// load as for a carried weapon, with <c>Shift</c> the quick swap, which in the battle needs the weapon in a hand); without it a drop on the ground is a plain drop.
/// </summary>
public sealed record MoveInventoryItem(int UnitId, int ItemId, string Slot, int SlotX, int SlotY, bool Shift = false, int? OntoItemId = null) : IBattleCommand, IUnitCommand;

/// <summary>
/// <c>Inventory::mouseClick</c>'s Ctrl click: a ground item goes to the best section that holds it (the cheapest to reach
/// a hand when <paramref name="Smart"/>, the client's <c>oxceSmartCtrlEquip</c>), a carried item drops to the ground.
/// </summary>
public sealed record AutoPlaceInventoryItem(int UnitId, int ItemId, bool Smart) : IBattleCommand, IUnitCommand;

/// <summary>
/// The inventory opens for a unit of the sending slot (<c>btnInventoryClick</c>): in a running battle the slot's aims end (<c>cancelAllActions</c>), and until the close the changes of
/// that unit's inventory are applied and told at once but settle together. The next and previous unit of the screen (<see cref="SelectNextUnit.InventoryOnly"/>) take it over; any other
/// command of the slot that acts in the battle, the end of the turn, a save and the slot's leaving close it first (ADR 0056). Before the first turn it changes nothing: <see cref="StartFirstTurn"/>
/// is the close there.
/// </summary>
public sealed record OpenInventory(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary>
/// The slot's open inventory closes (<c>InventoryState</c>'s destructor): gravity on the tile of the unit it is open for, the items' light, the field of view, and what falls. The command names
/// any unit of the slot, as the one it was open for may be out by now.
/// </summary>
public sealed record CloseInventory(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary>
/// The reload key (<c>btnReloadClick</c>, <c>BattleUnit::reloadAmmo</c>): the first weapon in hand, the right one first, that lacks ammunition takes the cheapest that the unit carries
/// (<see cref="InventoryAmmoLoaded"/> with its sound).
/// </summary>
public sealed record ReloadWeapon(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary>What a ready key looks for (<c>keyReady*</c>).</summary>
public enum BattleReadyItem
{
    /// <summary>An explosive grenade, but none of the heaviest that the mod has.</summary>
    LightGrenade,

    /// <summary>One of the heaviest explosive grenades that the mod has.</summary>
    HeavyGrenade,
    ProximityGrenade,
    SmokeGrenade,
    StunGrenade,
    Flare,
    Scanner,
    Medikit,
}

/// <summary>
/// A ready key (<c>BattlescapeState::readyItem</c>): the item that the unit carries or stands on goes to its left hand, whose own item is put away first, and what the hand then holds
/// is primed for this turn. It makes no sound. Where the time units or the room end it on the way, what was done stays and <see cref="HandKeyStopped"/> has the message.
/// </summary>
public sealed record ReadyItem(int UnitId, BattleReadyItem Item) : IBattleCommand, IUnitCommand;

/// <summary><c>keyClearLeftHand</c> (<c>putItem</c>): the item in the left hand goes to a shoulder, a leg, the belt or the backpack; never to the ground.</summary>
public sealed record ClearLeftHand(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary>A ready key could not do all of its work: <paramref name="Reason"/> is the message's key.</summary>
public sealed record HandKeyStopped(int UnitId, string Reason) : ICampaignEvent;

/// <summary>
/// EquipmentLayoutItem: an item the soldier wants in a section at a position, the ammunition for each of its four
/// ammo slots ("" for none), the fuse timer (-1 unprimed) and whether it is a fixed weapon.
/// </summary>
public sealed record SoldierLayoutItem(string ItemType, string Slot, int SlotX, int SlotY, IReadOnlyList<string> AmmoItems, int FuseTimer, bool Fixed);

/// <summary>
/// <c>InventoryState::onClearInventory</c>: what the unit carries, but for its fixed items, goes to the ground, its fuses switched off where they can be. Before the first turn only, as the
/// automatic equipment and a layout are.
/// </summary>
public sealed record ClearInventory(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary><c>InventoryState::onAutoequip</c>: the soldier takes the most useful things from the ground, to those it carries, as soldiers without a layout do when a battle starts.</summary>
public sealed record AutoEquipInventory(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary>
/// <c>InventoryState::btnApplyTemplateClick</c>: the unit puts everything down and takes what the layout names from the ground, as far as it is there. The layout is the client's, copied by
/// <see cref="IBattleInventoryQuery.QueryInventoryLayout"/>; an empty one clears the inventory. The host checks every entry before anything changes (ADR 0056).
/// </summary>
public sealed record ApplyInventoryLayout(int UnitId, IReadOnlyList<SoldierLayoutItem> Layout) : IBattleCommand, IUnitCommand;

/// <summary><c>InventoryState::edtSoldierChange</c>: the soldier's new name, also in a running battle. It is stored and shown as it is.</summary>
public sealed record RenameSoldier(int UnitId, string Name) : IBattleCommand, IUnitCommand;

/// <summary>
/// <c>InventoryState::saveGlobalLayout</c>, also in a running battle: what the unit carries becomes the campaign's layout of the index (0 to 49), which all players share. A <paramref name="Name"/>
/// is the save window's, null keeps the layout's own (the number keys with Ctrl). <paramref name="IncludeArmor"/> also keeps a soldier's armor; without it the layout has none.
/// </summary>
public sealed record SaveGlobalInventoryLayout(int UnitId, int Index, string? Name, bool IncludeArmor) : IBattleCommand, IUnitCommand;

/// <summary><c>InventoryState::loadGlobalLayout</c>: the unit takes the campaign's layout of the index, as <see cref="ApplyInventoryLayout"/>; an empty one clears the inventory. The layout's armor changes nothing.</summary>
public sealed record LoadGlobalInventoryLayout(int UnitId, int Index) : IBattleCommand, IUnitCommand;

/// <summary>
/// <c>InventoryState::btnCreatePersonalTemplateClick</c>: what the soldier carries becomes its personal layout, before the first turn. <paramref name="IncludeArmor"/> is the client's
/// <c>oxcePersonalLayoutIncludingArmor</c>: its armor is kept too, else none is.
/// </summary>
public sealed record SavePersonalInventoryLayout(int UnitId, bool IncludeArmor) : IBattleCommand, IUnitCommand;

/// <summary><c>InventoryState::btnApplyPersonalTemplateClick</c>: the soldier takes its personal layout; without one nothing changes (<c>STR_PERSONAL_EQUIPMENT_NOT_DEFINED</c>).</summary>
public sealed record LoadPersonalInventoryLayout(int UnitId) : IBattleCommand, IUnitCommand;

public sealed record InventoryCleared(int UnitId) : ICampaignEvent;

public sealed record InventoryAutoEquipped(int UnitId) : ICampaignEvent;

/// <summary>A layout was applied; with <paramref name="ItemsMissing"/> some item or ammunition of it was not there, or may not go where the layout has it (<c>STR_NOT_ENOUGH_ITEMS_FOR_TEMPLATE</c>).</summary>
public sealed record InventoryLayoutApplied(int UnitId, bool ItemsMissing) : ICampaignEvent;

public sealed record SoldierRenamed(int UnitId, int SoldierId, string Name) : ICampaignEvent;

/// <summary>The campaign's layout of the index is what the unit carries now.</summary>
public sealed record GlobalInventoryLayoutSaved(int UnitId, int Index) : ICampaignEvent;

/// <summary>The soldier's personal layout is what it carries now (<c>STR_PERSONAL_EQUIPMENT_SAVED</c>).</summary>
public sealed record PersonalInventoryLayoutSaved(int UnitId) : ICampaignEvent;

/// <summary>One of the campaign's layouts as the save and load windows list it: an <paramref name="Empty"/> one has no items, but may have a name or an armor.</summary>
public sealed record GlobalInventoryLayoutView(int Index, string Name, string ArmorId, bool Empty);

/// <summary>A soldier's personal layout, with the armor it was saved with ("" for none).</summary>
public sealed record PersonalInventoryLayoutView(IReadOnlyList<SoldierLayoutItem> Items, string ArmorId);

/// <summary>What an inventory screen can ask for an item beyond the moves.</summary>
public enum InventoryFeature
{
    /// <summary>Unloading a weapon or unpriming a grenade (<c>Inventory::unload</c>: the button, or Shift on the item with <c>Shift</c>).</summary>
    UnloadAmmo,

    /// <summary>The right click of the pre-battle inventory: primes an item with a fuse (for <c>Turns</c> when the fuse is settable) or unprimes a primed one.</summary>
    Prime,
}

/// <summary>
/// A feature of the inventory screen: the unload or the pre-battle priming.
/// <paramref name="Shift"/> is the Shift click of an unload (the quick unload), <paramref name="Turns"/> the turns of a settable fuse.
/// </summary>
public sealed record UseInventoryFeature(int UnitId, int ItemId, InventoryFeature Feature, bool Shift = false, int Turns = 0) : IBattleCommand, IUnitCommand;

/// <summary>An item moved between sections, or to or from the ground.</summary>
public sealed record InventoryItemMoved(int UnitId, int ItemId, string FromSlot, string ToSlot, int SlotX, int SlotY, int TimeUnitsSpent) : ICampaignEvent;

/// <summary>
/// An ammunition item loaded into a weapon's slot. A clip it replaced (quick swap) is <paramref name="ReplacedItemId"/> (-1 for none) and went to
/// <paramref name="ReplacedTo"/>, a section.
/// </summary>
public sealed record InventoryAmmoLoaded(int UnitId, int WeaponId, int AmmoId, int AmmoSlot, int ReplacedItemId, string ReplacedTo, int TimeUnitsSpent) : ICampaignEvent
{
    /// <summary>The sound of the reload key at the unit's tile: the ammunition's <c>reloadSound</c>, else the weapon's, else the mod's <c>itemReload</c>. Null for a load in the inventory, whose sounds are its screen's.</summary>
    public BattleSound? Sound { get; init; }
}

/// <summary>
/// A weapon unloaded: its ammunition <paramref name="AmmoId"/> went to the section <paramref name="AmmoTo"/> and the weapon is in <paramref name="WeaponSlot"/>.
/// A grenade is unprimed instead (an <see cref="ItemUnprimed"/> follows; AmmoId is -1).
/// </summary>
public sealed record InventoryItemUnloaded(int UnitId, int WeaponId, int AmmoId, string WeaponSlot, string AmmoTo, int TimeUnitsSpent) : ICampaignEvent;

/// <summary>An item as the inventory screen draws it: its section and position, size and what it holds.</summary>
public sealed record BattleInventoryItemView(
    int ItemId,
    string ItemType,
    string Slot,
    int SlotX,
    int SlotY,
    int Width,
    int Height,
    int FuseTimer,
    int AmmoQuantity,
    IReadOnlyList<string> LoadedAmmo,
    bool Fixed)
{
    /// <summary>The string of its name, or <c>STR_ALIEN_ARTIFACT</c> while its research is not done.</summary>
    public string Name { get; init; } = "";

    /// <summary>Its research is done: the player knows its name and may ask what damage it does (<see cref="IBattleInventoryQuery.QueryInventoryDamage"/>).</summary>
    public bool Researched { get; init; }

    /// <summary>The strings that the ammunition in it adds to its name (<c>nameAsAmmo</c>), of what is researched, by the slots.</summary>
    public IReadOnlyList<string> AmmoNames { get; init; } = [];

    /// <summary>
    /// The ammunition that the pointer on it shows, by the slots, itself for a weapon with rounds of its own. Null for what shows none: a weapon that is empty, and what is no weapon with ammunition.
    /// </summary>
    public IReadOnlyList<BattleInventoryAmmoView>? Ammo { get; init; }

    /// <summary>The rounds that the pointer on a clip tells (255 for one that never runs dry); null for any other item, and for an empty clip that cannot be recharged.</summary>
    public int? RoundsLeft { get; init; }

    /// <summary>The unconscious unit that it is, by which the pointer names it: its name, or the string of it (<see cref="BattleUnitInfo.Name"/>, <see cref="BattleUnitInfo.NameId"/>); null for any other item.</summary>
    public BattleUnitNameView? BodyName { get; init; }

    /// <summary>The strings beside the name that the quick search finds it by (<c>Inventory::isInSearchString</c>): the categories of the item and of its ammunition, once its article of the Ufopaedia is open.</summary>
    public IReadOnlyList<string> SearchNames { get; init; } = [];

    /// <summary><c>BattleItem::getTotalWeight</c>: with its ammunition.</summary>
    public int Weight { get; init; }

    /// <summary>The fuse runs (<c>isFuseEnabled</c>).</summary>
    public bool FuseEnabled { get; init; }

    /// <summary>What a medikit has left.</summary>
    public int HealQuantity { get; init; }
    public int PainKillerQuantity { get; init; }
    public int StimulantQuantity { get; init; }

    /// <summary><c>BattleItem::getMoveToCost</c>: the time units to each section, by its ID. One that the mod gives no cost to is not here.</summary>
    public IReadOnlyDictionary<string, int> MoveCosts { get; init; } = ReadOnlyDictionary<string, int>.Empty;

    /// <summary>
    /// <c>Inventory::canBeStacked</c>: the first item of the ground that it lies on one pile with, itself for the first of a pile; for a carried item the pile that it could be put on, 0 for none.
    /// </summary>
    public int StackItemId { get; init; }

    /// <summary>Whether it lies on a pile with its like at all (<c>canBeStacked</c> with itself): it is not primed and is no unit.</summary>
    public bool Stackable { get; init; }

    /// <summary>
    /// <c>BattleItem::haveAnyAmmo</c>: one of its shots, or its hit, has ammunition; true for what takes none. The unload button passes over a built-in weapon without
    /// (<c>oxceInventoryUnloadFixedWeapons</c>).
    /// </summary>
    public bool HasAnyAmmo { get; init; }

    /// <summary>The player sets its fuse: the right click before the battle asks for the turns (<c>BFT_SET</c>, <c>PrimeGrenadeState</c>) and sends them with <see cref="InventoryFeature.Prime"/>.</summary>
    public bool FuseSettable { get; init; }

    /// <summary>The unconscious unit that the item on the ground is, whose state is marked on it; null for any other item, and for a unit whose marks a script turned off.</summary>
    public BattleInventoryBodyView? Body { get; init; }
}

/// <summary>Ammunition in a weapon, or the weapon itself for rounds of its own, with what is left of it (255 for what never runs dry).</summary>
public sealed record BattleInventoryAmmoView(int ItemId, string ItemType, int Rounds);

/// <summary>A unit's name: the text that a player gave it, shown as it is, else the string <paramref name="NameId"/>.</summary>
public sealed record BattleUnitNameView(string Name, string NameId);

/// <summary>
/// The damage of a weapon in the hands of a unit, with the ammunition in its first slot and at no distance (<c>InventoryState::calculateCurrentDamageTooltip</c>). <paramref name="Range"/> is null for a weapon
/// without that ammunition and while an article of either is not open. <paramref name="TwoDice"/>: the damage is the sum of two rolls.
/// </summary>
public sealed record BattleInventoryDamageView((int Least, int Most)? Range, bool TwoDice);

/// <summary>
/// The unit's values in the lines of the inventory before the battle (<c>InventoryState::updateStats</c>). The psi skill is shown to a soldier that has one of its own, the psi strength then too, or once it can be
/// told (<c>psiStrengthEval</c> with the psi laboratory's research).
/// </summary>
public sealed record BattleInventoryStatsView(int Firing, int Throwing, int Melee, int Reactions, int PsiSkill, int PsiStrength, bool ShowsPsiSkill, bool ShowsPsiStrength);

/// <summary>What the inventory marks on the body of an unconscious unit: whether it burns, its fatal wounds, and whether it loses health by itself (<c>hasNegativeHealthRegen</c>).</summary>
public sealed record BattleInventoryBodyView(bool Burning, int FatalWounds, bool LosesHealth);

/// <summary>A grid cell of a section.</summary>
public readonly record struct BattleInventoryCell(int X, int Y);

/// <summary>An inventory section: <see cref="Type"/> is 0 for a grid, 1 for a hand and 2 for the ground.</summary>
public sealed record BattleInventorySlotView(string Id, int Type, IReadOnlyList<BattleInventoryCell> Cells);

/// <summary>A unit's inventory screen: sections, carried items and the items on its tile.</summary>
public sealed record BattleInventoryView(
    int UnitId,
    int TimeUnits,
    bool ChargesTimeUnits,
    IReadOnlyList<BattleInventorySlotView> Slots,
    IReadOnlyList<BattleInventoryItemView> Carried,
    IReadOnlyList<BattleInventoryItemView> Ground)
{
    /// <summary>The unit's strength, which the weight it carries is compared with, and the weight of its armor.</summary>
    public int Strength { get; init; }
    public int ArmorWeight { get; init; }

    /// <summary>The armor's type, whose string is its name.</summary>
    public string ArmorId { get; init; } = "";

    public BattleInventoryStatsView? Stats { get; init; }

    /// <summary>
    /// The first of the places that the unit takes among the battle's units, and the places there are: those of the soldier's craft, else 99 (<c>oxceInventoryShowUnitSlot</c>).
    /// </summary>
    public (int First, int Of) Place { get; init; }

    /// <summary>
    /// What the content's scripts read of the items shown (<see cref="IBattlePlayerQueries.QueryScriptValues"/>). Of those on the ground the battle's own views tell nothing while the side does not know the
    /// floor they lie on, as before the first turn; of those carried the client's model tells what they were when the inventory opened. Its battle values are empty; null for content whose scripts read nothing.
    /// </summary>
    public BattleScriptValuesView? ItemScripts { get; init; }

    /// <summary>
    /// <c>isSummonedPlayerUnit</c>: before the battle the unit likely does not stand on the tile that the others share, so that the ground is another whenever it is shown.
    /// </summary>
    public bool Summoned { get; init; }

    /// <summary><c>BattleUnit::getCarriedWeight</c>, without the item that the pointer holds.</summary>
    public int CarriedWeight(int? heldItemId = null) => Math.Max(0, ArmorWeight + Carried.Where(item => item.ItemId != heldItemId).Sum(static item => item.Weight));
}

/// <summary>What the inventory screen reads (ADR 0038: a viewer sees only its own faction's inventory).</summary>
public interface IBattleInventoryQuery
{
    /// <summary>The unit's inventory, or null when the viewer's faction does not own the unit or the inventory is not open to it.</summary>
    BattleInventoryView? QueryInventory(BattleViewer viewer, int unitId);

    /// <summary>
    /// What the unit carries as a layout that <see cref="ApplyInventoryLayout"/> takes (<c>InventoryState::btnCreateTemplateClick</c>): without the fixed items that hold no ammunition and without what
    /// may not go on a craft. Null in a running battle, and where <see cref="QueryInventory"/> is.
    /// </summary>
    IReadOnlyList<SoldierLayoutItem>? QueryInventoryLayout(BattleViewer viewer, int unitId);

    /// <summary>What damage the unit would do with an item that it carries or stands on. Null for a corpse, for an item that is not there and where <see cref="QueryInventory"/> is.</summary>
    BattleInventoryDamageView? QueryInventoryDamage(BattleViewer viewer, int unitId, int itemId);

    /// <summary>All of the campaign's layouts (<c>InventoryLoadState</c>, <c>InventorySaveState</c>), of which a client shows as many as its <c>oxceMaxEquipmentLayoutTemplates</c> says; null for a viewer that is not X-COM's.</summary>
    IReadOnlyList<GlobalInventoryLayoutView>? QueryGlobalInventoryLayouts(BattleViewer viewer);

    /// <summary>The personal layout of the unit's soldier (<c>InventoryPersonalState</c>), also in a running battle. Null where <see cref="QueryInventory"/> is, and for a unit that is no soldier.</summary>
    PersonalInventoryLayoutView? QueryPersonalInventoryLayout(BattleViewer viewer, int unitId);

    /// <summary>The refusal code a move would get, or null when it would go through; nothing changes.</summary>
    string? CheckInventoryMove(BattleViewer viewer, int unitId, int itemId, string slot, int slotX, int slotY);
}

/// <summary>The reasons the inventory refuses; the ported ones follow the reference's warnings, the rest name the owner.</summary>
internal static class BattleInventoryReasons
{
    internal static readonly CampaignReason Unavailable = new("battle.inventory-unavailable",
        "The inventory opens after the briefing, and in the battle only on X-COM's turn.");

    internal static readonly CampaignReason UnitUnavailable = new("battle.inventory-unit-unavailable",
        "The unit is not a live X-COM unit on the map whose armor has an inventory.");

    internal static readonly CampaignReason NotOpen = new("battle.inventory-not-open",
        "The player has no inventory open.");

    internal static readonly CampaignReason ItemUnknown = new("battle.inventory-item-unknown",
        "The item is neither carried by the unit nor lying on its tile.");

    internal static readonly CampaignReason ItemFixed = new("battle.inventory-item-fixed",
        "A fixed item cannot be moved.");

    internal static readonly CampaignReason SlotUnknown = new("battle.inventory-slot-unknown",
        "The mod has no such inventory section.");

    internal static readonly CampaignReason SectionUnsupported = new("battle.inventory-section-unsupported",
        "The item cannot be placed into this inventory section (STR_CANNOT_PLACE_ITEM_INTO_THIS_SECTION).")
    { TextKey = "STR_CANNOT_PLACE_ITEM_INTO_THIS_SECTION" };

    internal static readonly CampaignReason NoRoom = new("battle.inventory-no-room",
        "The item does not fit there, or another item is in the way (STR_NOT_ENOUGH_SPACE).")
    { TextKey = "STR_NOT_ENOUGH_SPACE" };

    internal static readonly CampaignReason NotEnoughTimeUnits = new("battle.inventory-not-enough-time-units",
        "The unit has too few time units for the move (STR_NOT_ENOUGH_TIME_UNITS).")
    { TextKey = "STR_NOT_ENOUGH_TIME_UNITS" };

    internal static readonly CampaignReason CostUnknown = new("battle.inventory-cost-unknown",
        "The inventory sections define no cost for this move; the reference reads past the end of its cost table.");

    internal static readonly CampaignReason WrongAmmunition = new("battle.inventory-ammo-wrong",
        "The item is no ammunition for this weapon (STR_WRONG_AMMUNITION_FOR_THIS_WEAPON).")
    { TextKey = "STR_WRONG_AMMUNITION_FOR_THIS_WEAPON" };

    internal static readonly CampaignReason AlreadyLoaded = new("battle.inventory-ammo-already-loaded",
        "The weapon is loaded; a Shift drop swaps the clips (STR_WEAPON_IS_ALREADY_LOADED).")
    { TextKey = "STR_WEAPON_IS_ALREADY_LOADED" };

    internal static readonly CampaignReason SwapNotHeld = new("battle.inventory-ammo-swap-not-held",
        "In the battle only a weapon held in a hand takes the quick swap; the reference refuses without a message.");

    internal static readonly CampaignReason UnloadNotHeld = new("battle.inventory-unload-not-held",
        "In the battle only a weapon held in a hand is Shift-unloaded; the reference does nothing.");

    internal static readonly CampaignReason NothingToUnload = new("battle.inventory-nothing-to-unload",
        "The item is no weapon with a loaded slot nor a primed grenade that can be unprimed; the reference does nothing.");

    internal static readonly CampaignReason NoAmmunitionLoaded = new("battle.inventory-no-ammunition-loaded",
        "The weapon holds no ammunition (STR_NO_AMMUNITION_LOADED).")
    { TextKey = "STR_NO_AMMUNITION_LOADED" };

    internal static readonly CampaignReason HandsFull = new("battle.inventory-hands-full",
        "Unloading needs one empty hand (STR_ONE_HAND_MUST_BE_EMPTY).")
    { TextKey = "STR_ONE_HAND_MUST_BE_EMPTY" };

    internal static readonly CampaignReason PrimeInBattle = new("battle.inventory-prime-in-battle",
        "The inventory primes only before the battle (the right click closes the battle's inventory); the action menu primes in the battle.");

    internal static readonly CampaignReason ItemNeedsNoFuse = new("battle.inventory-prime-not-offered",
        "The item has no fuse, or no time cost to prime or unprime it.");

    internal static readonly CampaignReason BeforeBattleOnly = new("battle.inventory-before-battle-only",
        "The inventory is cleared, equipped automatically or by a layout, and a personal layout saved, only before the first turn.");

    internal static readonly CampaignReason LayoutSize = new("battle.inventory-layout-size",
        "The layout is missing or has too many entries.");

    internal static readonly CampaignReason LayoutItemUnknown = new("battle.inventory-layout-item-unknown",
        "The layout names an item that the mod does not have, or has the wrong word on whether it is a fixed one.");

    internal static readonly CampaignReason LayoutGround = new("battle.inventory-layout-ground",
        "The layout puts an item on the ground.");

    internal static readonly CampaignReason LayoutFuse = new("battle.inventory-layout-fuse",
        "The layout has a fuse below -1 (not primed).");

    internal static readonly CampaignReason LayoutUnknown = new("battle.inventory-layout-unknown",
        "The campaign has no equipment layout of that number.");

    internal static readonly CampaignReason NoPersonalLayout = new("battle.inventory-no-personal-layout",
        "The soldier has no personal layout (STR_PERSONAL_EQUIPMENT_NOT_DEFINED).")
    { TextKey = "STR_PERSONAL_EQUIPMENT_NOT_DEFINED" };

    internal static readonly CampaignReason NoSoldier = new("battle.inventory-no-soldier",
        "The unit is no soldier, so it has no name to change and no layout of its own.");

    internal static readonly CampaignReason NameInvalid = new("battle.inventory-name-invalid",
        "The name is too long or has characters that cannot be typed into the name's field.");

    internal static readonly CampaignReason FeatureUnknown = new("battle.inventory-feature-unknown",
        "The inventory has no such feature.");
}
