using Oxce.Core.Random;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Engine.Battlescape;

/// <summary>What an <see cref="Inventory"/> is played with.</summary>
/// <param name="Commands">Where its commands go.</param>
/// <param name="Query">The host's view of a unit's inventory (<see cref="IBattlePlayerQueries.QueryInventory"/>).</param>
/// <param name="Seedless">The client's own draws, of an item's sounds.</param>
public sealed record InventoryPlay(ICampaignCommandTarget Commands, Func<int, BattleInventoryView?> Query, IRandomSource Seedless)
{
    /// <summary>Hears the sounds.</summary>
    public Action<BattleSoundCue>? PlaySound { get; init; }

    /// <summary>The right click in a running battle, which closes the inventory's screen.</summary>
    public Action? Dismissed { get; init; }
}

/// <summary>
/// The inventory played: <c>Inventory::mouseClick</c>, <c>quickDrop</c> and <c>unload</c>. Each is one command. What it changes is shown once the host has answered: until then the pointer goes on holding the
/// item, and an item that is dropped on the ground gets its place there with the answer (ADR 0056).
/// </summary>
public sealed partial class Inventory
{
    private const byte MiddleButton = 2;

    /// <summary>The refusal of a place without room, of which a drop by hand says nothing and the Ctrl click does.</summary>
    private const string NoRoomCode = "battle.inventory-no-room";

    /// <summary>
    /// The refusals of which the reference says nothing either: a quick swap and a quick unload of a weapon that no hand holds, an unload of what has nothing to give up, a right click on what has no fuse to
    /// set or stop. The code of any other without a message is shown.
    /// </summary>
    private static readonly string[] SilentCodes = ["battle.inventory-ammo-swap-not-held", "battle.inventory-unload-not-held", "battle.inventory-nothing-to-unload", "battle.inventory-prime-not-offered"];

    /// <summary>Whether the inventory is a running battle's, by the last view that there was.</summary>
    private bool _inBattle;

    /// <summary>What the clicks are sent to; null for an inventory that is only shown.</summary>
    public InventoryPlay? Play { get; set; }

    /// <summary>Inventory::mouseClick. The screen's own handlers of the click run after it.</summary>
    public override void MouseClick(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (Play is not null && action.Button == RightButton && HeldItem is null && _inBattle)
        {
            // Also when the unit's inventory is open to nobody any more.
            Play.Dismissed?.Invoke();
        }
        else if (Play is not null && View is { } view)
        {
            var (x, y) = PlaceOf(action);
            switch (action.Button)
            {
                case LeftButton when HeldItem is { } held:
                    DropAt(view, held, x, y);
                    break;
                case LeftButton:
                    if (ItemUnder(x, y) is { } picked) Pick(view, picked);
                    break;
                case RightButton when HeldItem is not null:
                    Hold(null);
                    break;
                case RightButton:
                    if (ItemUnder(x, y) is { } primed) Prime(view, primed);
                    break;
                case MiddleButton:
                    if (ItemUnder(x, y) is not null) ShowWarning(BattleViewModel.UfopaediaCode);
                    break;
            }
        }
        base.MouseClick(action);
    }

    /// <summary>Inventory::quickDrop, with what <c>InventoryState::btnArmorClick</c> does after it: the held item goes to the ground, wherever there is room.</summary>
    /// <returns>Whether the host did it.</returns>
    public bool QuickDrop()
    {
        if (View is not { } view || HeldItem is not { } held || Send(new MoveInventoryItem(view.UnitId, held.ItemId, _groundSection.Id, 0, 0)) is null) return false;
        Answered(view, arrange: true);
        Sound(_sprites.Constants.ItemDropSound);
        return true;
    }

    /// <summary>
    /// The unload button (<c>InventoryState::btnUnloadClick</c>): the held weapon gives up its ammunition, the held grenade is unprimed. With nothing held <c>oxceInventoryUnloadFixedWeapons</c> has the first
    /// built-in item in a hand unloaded that <c>BattleItem::haveAnyAmmo</c> is true of and that gives something up, a primed grenade too.
    /// </summary>
    /// <returns>Whether the host did it.</returns>
    public bool Unload()
    {
        if (!UnloadHeldOrBuiltIn()) return false;
        // The reference takes the surface's sound here, whatever the depth (getSoundByDepth(0, Mod::ITEM_DROP)).
        Sound(_sprites.Constants.ItemDropSound, onSurface: true);
        return true;
    }

    private bool UnloadHeldOrBuiltIn()
    {
        if (View is not { } view) return false;
        if (HeldItem is { } held) return Unload(view, held, shift: false);
        if (!_context.Ui.UnloadsBuiltInWeapons) return false;
        // The Shift click's unload: quick before the battle; in the battle the weapon is in a hand, where it is the button's own.
        foreach (var hand in new[] { "STR_RIGHT_HAND", "STR_LEFT_HAND" })
            if (View?.Carried.FirstOrDefault(item => item.Slot == hand) is { Fixed: true, HasAnyAmmo: true } weapon && Unload(view, weapon, shift: true)) return true;
        return false;
    }

    private (int X, int Y) PlaceOf(InterfaceAction action) => ((int)Math.Floor(action.AbsoluteXMouse) - X, (int)Math.Floor(action.AbsoluteYMouse) - Y);

    private BattleInventoryItemView? ItemUnder(int x, int y) => CellAt(x, y) is { } cell ? ItemAt(cell.Section, cell.X, cell.Y) : null;

    /// <summary>The left click with nothing held: with Shift the item is unloaded, with Ctrl it goes where it fits, else the pointer takes it. Nothing but the unload is done with a built-in one.</summary>
    private void Pick(BattleInventoryView view, BattleInventoryItemView item)
    {
        if (Pressed(Input.InputKeyModifiers.Shift))
        {
            if (Unload(view, item, shift: true)) SoundDrop();
        }
        else if (item.Fixed)
        {
        }
        else if (Pressed(Input.InputKeyModifiers.Control))
        {
            if (Send(new AutoPlaceInventoryItem(view.UnitId, item.ItemId, _context.Ui.SmartCtrlEquip)) is not { } events) return;
            // With the smart choice an item of the ground that no section takes "moves" to where it lies.
            Answered(view, arrange: events.OfType<InventoryItemMoved>().Any(moved => moved.ToSlot == _groundSection.Id));
            Sound(_sprites.Constants.ItemDropSound);
        }
        else
        {
            Hold(item);
            if (item.FuseTimer >= 0) Warn(_sprites.Item(item.ItemType).PrimedMessage);
        }
    }

    /// <summary>The left click with an item held. The cell is the one under the middle of the item's upper left cell, not under the pointer.</summary>
    private void DropAt(BattleInventoryView view, BattleInventoryItemView held, int x, int y)
    {
        var (left, top) = (_selection.X + (BigItemSprite.HandCellsAcross - held.Width) * CellSize / 2 + CellSize / 2, _selection.Y + (BigItemSprite.HandCellsDown - held.Height) * CellSize / 2 + CellSize / 2);
        if (CellAt(left, top) is not { } cell)
        {
            // Beside the sections the pointer's own place may still be on a pile that takes it.
            if (CellAt(x, y) is { } pointed && pointed.Section == _groundSection.Id && ItemAt(pointed.Section, pointed.X, pointed.Y) is { } pile && Stacks(held, pile)) PutDown(view, held, Ground.PlaceOf(pile.ItemId));
            return;
        }
        if (cell.Section != _groundSection.Id)
        {
            Put(view, held, new MoveInventoryItem(view.UnitId, held.ItemId, cell.Section, cell.X, cell.Y, Pressed(Input.InputKeyModifiers.Shift)), null);
            return;
        }
        var under = ItemAt(cell.Section, cell.X, cell.Y);
        var stacks = under is not null && Stacks(held, under);
        if (under is null || under.ItemId == held.ItemId || stacks)
        {
            if (Ground.CanLie(held, cell.X, cell.Y, view.Ground)) PutDown(view, held, (cell.X, cell.Y));
            else if (stacks) PutDown(view, held, Ground.PlaceOf(under!.ItemId));
            return;
        }
        // The host loads a weapon with it, and refuses any other item as a place without room.
        Put(view, held, new MoveInventoryItem(view.UnitId, held.ItemId, cell.Section, cell.X, cell.Y, Pressed(Input.InputKeyModifiers.Shift), under.ItemId), null);
    }

    /// <summary>Inventory::canBeStacked, as the host tells it.</summary>
    private static bool Stacks(BattleInventoryItemView held, BattleInventoryItemView under) => held.Stackable && held.StackItemId != 0 && held.StackItemId == under.StackItemId;

    private void PutDown(BattleInventoryView view, BattleInventoryItemView held, (int X, int Y)? place)
    {
        if (place is { } at) Put(view, held, new MoveInventoryItem(view.UnitId, held.ItemId, _groundSection.Id, at.X, at.Y), at);
    }

    /// <summary>A drop by hand: the item lies there now, on the ground at the <paramref name="place"/>, or is the ammunition of the weapon there.</summary>
    private void Put(BattleInventoryView view, BattleInventoryItemView held, MoveInventoryItem command, (int X, int Y)? place)
    {
        if (Send(command, sayNoRoom: false) is not { } events) return;
        if (events.OfType<InventoryAmmoLoaded>().FirstOrDefault() is not { } loaded)
        {
            if (place is { } at) Ground.Place(held.ItemId, at.X, at.Y);
            Answered(view, arrange: false);
            Sound(_sprites.Constants.ItemDropSound);
            return;
        }
        // The ground is arranged for the clip that fell on it, and for a weapon there, which may leave its pile.
        var weapon = Find(view, loaded.WeaponId);
        Answered(view, arrange: loaded.ReplacedTo == _groundSection.Id || view.Ground.Any(item => item.ItemId == loaded.WeaponId));
        if (!Sound(_sprites.Item(held.ItemType).ReloadSounds) && (weapon is null || !Sound(_sprites.Item(weapon.ItemType).ReloadSounds))) Sound(_sprites.Constants.ItemReloadSound);
    }

    /// <summary><c>Inventory::unload</c>, after which the caller has the drop's sound.</summary>
    private bool Unload(BattleInventoryView view, BattleInventoryItemView item, bool shift)
    {
        if (Send(new UseInventoryFeature(view.UnitId, item.ItemId, InventoryFeature.UnloadAmmo, shift)) is not { } events) return false;
        Answered(view, arrange: events.OfType<InventoryItemUnloaded>().Any(unloaded => unloaded.AmmoTo == _groundSection.Id));
        if (events.OfType<ItemUnprimed>().Any())
        {
            Warn(_sprites.Item(item.ItemType).UnprimedMessage);
            Sound(_sprites.Item(item.ItemType).UnprimeSounds);
        }
        return true;
    }

    /// <summary>The right click before the battle: an item with a fuse is primed, at once or for the turns that <c>PrimeGrenadeState</c> asks for, and a primed one unprimed. The host does nothing with any other.</summary>
    private void Prime(BattleInventoryView view, BattleInventoryItemView item)
    {
        var look = _sprites.Item(item.ItemType);
        if (item.FuseSettable)
        {
            _context.Screens!.Push(new PrimeGrenadeState(_context, 0, turns =>
            {
                if (Send(new UseInventoryFeature(view.UnitId, item.ItemId, InventoryFeature.Prime, Turns: turns)) is null) return;
                Answered(view, arrange: false);
                Sound(look.PrimeSounds);
            }));
            return;
        }
        if (Send(new UseInventoryFeature(view.UnitId, item.ItemId, InventoryFeature.Prime)) is not { } events) return;
        var primed = events.OfType<ItemPrimed>().Any();
        Warn(primed ? look.PrimedMessage : look.UnprimedMessage);
        Answered(view, arrange: true);
        Sound(primed ? look.PrimeSounds : look.UnprimeSounds);
    }

    /// <summary>
    /// Sends a command and shows the reference's message of a refusal. One that the reference does not know shows its code, and the host's view is asked for again: what the click was for may be gone by
    /// another player's action, from the pointer too. While the host runs another player's command it answers nothing: the view and the pointer stay as they are.
    /// </summary>
    /// <returns>What it caused, or null when the host refused it.</returns>
    private IReadOnlyList<ICampaignEvent>? Send(ICampaignCommand command, bool sayNoRoom = true)
    {
        if (Play is not { } play) return null;
        var events = play.Commands.Execute(command).Events;
        if (events.OfType<CampaignActionBlocked>().FirstOrDefault() is not { } blocked) return events;
        if (blocked.TextKey is { } key)
        {
            if (sayNoRoom || blocked.Code != NoRoomCode) Warn(key);
        }
        else if (!SilentCodes.Contains(blocked.Code))
        {
            ShowWarning(blocked.Code);
            if (blocked.Code != SessionReasons.CommandRunning && View is { } view) Take(play.Query(view.UnitId), arrange: false);
        }
        return null;
    }

    /// <summary>The host did what was asked: the pointer lets the item go, before the ground is arranged so that its pile counts it once, and the host's view is shown.</summary>
    private void Answered(BattleInventoryView view, bool arrange)
    {
        HeldItem = null;
        Take(Play?.Query(view.UnitId), arrange);
    }

    private bool Pressed(Input.InputKeyModifiers key) => (_context.Modifiers & key) != 0;

    private void Warn(string id) => ShowWarning(_language?.GetString(id).Text ?? id);

    /// <summary>The sound of an item that is put down, which the changes of all that a unit carries make too.</summary>
    internal void SoundDrop() => Sound(_sprites.Constants.ItemDropSound);

    private void Sound(int index, bool onSurface = false) => Play?.PlaySound?.Invoke(new BattleSoundCue(index, Map.MiddleAngle, onSurface));

    /// <summary>RuleItem::getRandomSound: one of an item's sounds.</summary>
    /// <returns>Whether it has any.</returns>
    private bool Sound(IReadOnlyList<int> sounds)
    {
        if (Play is not { } play || sounds.Count == 0) return false;
        if (sounds[sounds.Count == 1 ? 0 : play.Seedless.NextExclusive(sounds.Count)] is >= 0 and var index)
        {
            Sound(index);
            return true;
        }
        return false;
    }
}
