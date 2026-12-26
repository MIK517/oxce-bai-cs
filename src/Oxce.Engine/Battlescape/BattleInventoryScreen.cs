using Oxce.Engine.Input;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>InventoryState</c>: one unit's sections, carried items and the items on its tile, from <see cref="IBattleInventoryQuery"/>. A keyboard
/// stands in for the mouse: Up and Down pick an item, Left and Right a section, Enter drops the item in the first place of that section
/// the rules accept (<c>CheckInventoryMove</c>), G is the Ctrl click, Tab and Shift-Tab the next and previous soldier and Escape closes
/// (before the first turn that is <see cref="StartFirstTurn"/>, which saves the equipment layout), C clears and A equips automatically. The buttons of features not ported yet
/// send <see cref="UseInventoryFeature"/>, so their refusal comes from the rules. Shift is the reference's Shift click: with Enter it is the quick swap of a loaded weapon
/// (<c>MoveInventoryItem.Shift</c>) and with the unload button the quick unload; <c>+</c> and <c>-</c> choose the turns of a settable fuse (<c>PrimeGrenadeState</c>) that the prime button sends.
/// </summary>
public sealed class BattleInventoryScreen : BattleScreenBase, IRevealedScreen
{
    private static readonly (uint Key, InventoryFeature? Feature, string Label)[] Features =
    [
        ('u', InventoryFeature.UnloadAmmo, "PORT_FEATURE_UNLOAD"), ('p', InventoryFeature.Prime, "PORT_FEATURE_PRIME"), ('s', InventoryFeature.SaveLayout, "PORT_FEATURE_SAVE_LAYOUT"), ('o', InventoryFeature.LoadLayout, "PORT_FEATURE_LOAD_LAYOUT"),
        (KeyClear, null, "PORT_FEATURE_CLEAR"), (KeyAutoEquip, null, "PORT_FEATURE_AUTOEQUIP"), ('e', InventoryFeature.Template, "PORT_FEATURE_TEMPLATE"),
    ];

    private const uint KeyClear = 'c';
    private const uint KeyAutoEquip = 'a';

    // The query rebuilds the loaded ammunition list every time, so record equality would see a change on every tick.
    private static readonly IEqualityComparer<BattleInventoryItemView> ItemComparer = new ItemEquality();

    private sealed class ItemEquality : IEqualityComparer<BattleInventoryItemView>
    {
        public bool Equals(BattleInventoryItemView? x, BattleInventoryItemView? y) =>
            x is not null && y is not null && (x.ItemId, x.ItemType, x.Slot, x.SlotX, x.SlotY, x.Width, x.Height, x.FuseTimer, x.AmmoQuantity, x.Fixed) ==
            (y.ItemId, y.ItemType, y.Slot, y.SlotX, y.SlotY, y.Width, y.Height, y.FuseTimer, y.AmmoQuantity, y.Fixed) && x.LoadedAmmo.SequenceEqual(y.LoadedAmmo);

        public int GetHashCode(BattleInventoryItemView item) => item.ItemId;
    }

    private readonly bool _preBattle;
    private BattleInventoryView? _view;
    private int _item;
    private int _slot;
    private bool _finishPending;

    /// <summary>The unit the host opened the battle's inventory for (<see cref="OpenInventory"/>); the close names it, whichever of the slot's units is shown by then.</summary>
    private readonly int? _opened;

    /// <summary>The turns the prime button sets a settable fuse to (0 to 23, <c>PrimeGrenadeState</c>'s chooser).</summary>
    public int PrimeTurns { get; private set; }

    public BattleInventoryScreen(BattleUiContext context, bool preBattle) : base(context)
    {
        _preBattle = preBattle;
        // Before the first turn there is nothing to open: StartFirstTurn is the close that settles.
        if (!preBattle && UnitId() is { } unit)
        {
            _opened = unit;
            Message = Code(Context.Commands.Execute(new OpenInventory(unit)));
        }
        Reload();
        Changed();
    }

    public BattleInventoryView? Inventory => _view;

    /// <summary>The item the cursor is on (carried items first, then the ground), or null.</summary>
    public BattleInventoryItemView? CurrentItem => Items.Count == 0 ? null : Items[Math.Clamp(_item, 0, Items.Count - 1)];

    /// <summary>The section the cursor is on, or null.</summary>
    public BattleInventorySlotView? CurrentSlot => _view is { Slots.Count: > 0 } view ? view.Slots[Math.Clamp(_slot, 0, view.Slots.Count - 1)] : null;

    private List<BattleInventoryItemView> Items => _view is null ? [] : [.. _view.Carried, .. _view.Ground];

    public void Revealed()
    {
        Reload();
        Changed();
    }

    private int? UnitId()
    {
        var model = Context.Model;
        model.Refresh();
        if (model.SelectedUnitId is { } id) return id;
        // Without a selection, which a second slot's client does not have before the first turn: the unit it showed, else the slot's first with an inventory.
        if (_view is { } shown && Context.Queries.QueryInventory(shown.UnitId) is not null) return shown.UnitId;
        return model.Overview?.Units.FirstOrDefault(unit => unit.Faction == Context.Viewer.Faction && unit.ControllerSlot == Context.Viewer.PlayerSlot && Context.Queries.QueryInventory(unit.Id) is not null)?.Id;
    }

    private void Reload()
    {
        _view = UnitId() is { } id ? Context.Queries.QueryInventory(id) : null;
        _item = Math.Clamp(_item, 0, Math.Max(0, Items.Count - 1));
        _slot = Math.Clamp(_slot, 0, Math.Max(0, (_view?.Slots.Count ?? 1) - 1));
    }

    protected override bool Poll()
    {
        var before = _view;
        Reload();
        if (before is null || _view is null) return before is null != (_view is null);
        return before.UnitId != _view.UnitId || before.TimeUnits != _view.TimeUnits || !before.Carried.SequenceEqual(_view.Carried, ItemComparer) ||
            !before.Ground.SequenceEqual(_view.Ground, ItemComparer);
    }

    protected override bool Handle(in GameInputEvent input)
    {
        if (input.Kind != GameInputEventKind.KeyPressed || input.IsRepeat) return false;
        var key = input.KeyCode;
        Message = "";
        switch (key)
        {
            case KeyEscape:
                Close();
                return true;
            case KeyTab:
                if (!Context.Model.NextInventoryUnit(backwards: Shift(input), _view?.UnitId)) Message = Context.Model.Message;
                Reload();
                _item = 0;
                return true;
            case KeyDown: _item = Math.Min(_item + 1, Math.Max(0, Items.Count - 1)); return true;
            case KeyUp: _item = Math.Max(_item - 1, 0); return true;
            case KeyRight: _slot = Math.Min(_slot + 1, Math.Max(0, (_view?.Slots.Count ?? 1) - 1)); return true;
            case KeyLeft: _slot = Math.Max(_slot - 1, 0); return true;
            case KeyEnter:
                Drop(Shift(input));
                return true;
            case '+' or '=':
                PrimeTurns = Math.Min(MaxPrimeTurns, PrimeTurns + 1);
                return true;
            case '-':
                PrimeTurns = Math.Max(0, PrimeTurns - 1);
                return true;
            case 'g':
                if (CurrentItem is { } auto && _view is { } view)
                    Run(new AutoPlaceInventoryItem(view.UnitId, auto.ItemId, Smart: true));
                return true;
        }
        foreach (var (featureKey, named, _) in Features)
            if (key == featureKey && _view is { } open)
            {
                Run(named is { } feature ? new UseInventoryFeature(open.UnitId, CurrentItem?.ItemId ?? -1, feature, Shift(input), PrimeTurns)
                    : key == KeyClear ? new ClearInventory(open.UnitId) : new AutoEquipInventory(open.UnitId));
                return true;
            }
        return false;
    }

    private const int MaxPrimeTurns = 23;

    private void Drop(bool shift)
    {
        if (_view is not { } view || CurrentItem is not { } item || CurrentSlot is not { } slot) return;
        IReadOnlyList<BattleInventoryCell> cells = slot.Cells.Count == 0 ? [new BattleInventoryCell(0, 0)] : slot.Cells;
        foreach (var cell in cells)
            if (Context.Queries.CheckInventoryMove(view.UnitId, item.ItemId, slot.Id, cell.X, cell.Y) is null)
            {
                Run(new MoveInventoryItem(view.UnitId, item.ItemId, slot.Id, cell.X, cell.Y, shift));
                return;
            }
        // No place accepts it: the rules' reason for the first cell is the one shown.
        Message = Context.Queries.CheckInventoryMove(view.UnitId, item.ItemId, slot.Id, cells[0].X, cells[0].Y) ?? "";
    }

    private void Run(ICampaignCommand command)
    {
        Message = Code(Context.Commands.Execute(command));
        Reload();
    }

    /// <summary><c>InventoryState::init</c>'s "starting a mission with just vehicles": the pre-battle inventory closes by itself.</summary>
    internal void CloseWhenNoUnitHasInventory()
    {
        if (_preBattle && _view is null) Close();
    }

    private void Close()
    {
        if (!_preBattle)
        {
            // The host may have closed it already, which it answers with a refusal that says nothing to the player.
            if (_opened is { } unit) Context.Commands.Execute(new CloseInventory(unit));
            ExitRequested = true;
            return;
        }
        // NextTurnState::close ended the battle before it began (no live soldier or alien): the battle is finished at once (finishBattle). A finish the rules refuse leaves the outcome recorded, the battle
        // takes no StartFirstTurn any more (battle.outcome-pending), so the next close tries the finish again.
        if (!_finishPending)
        {
            var result = Context.Commands.Execute(new StartFirstTurn());
            Message = Code(result);
            if (Message.Length != 0) return;
            _finishPending = result.Events.OfType<BattleOutcomePending>().Any();
            // The reference's inventory is gone before the turn's screen, whose close may finish the battle.
            Context.Screens.CloseInfoScreen();
            if (!_finishPending) FinishFirstTurn(result);
        }
        if (_finishPending)
            FinishBattleOrShowRefusal();
    }

    private void FinishFirstTurn(CampaignCommandResult result)
    {
        // startFirstTurn reselects the unit standing on the inventory tile; the battlescape shows that one, not the last unit
        // the inventory walk stopped on.
        if (result.Events.OfType<BattleFirstTurnStarted>().FirstOrDefault() is { } started) Context.Model.FollowSelection(started.SelectedUnitId);
        Context.Model.Refresh();
        Context.Screens.Replace(Context.CreateBattlescape());
        // The turn-1 autosave, which NextTurnState::close sets and BattlescapeState::init opens: asked for before the turn's screen goes on top, the save is made when that has closed.
        Context.FirstTurnStarted?.Invoke();
        // The briefing's NextTurnState, under the inventory in the reference, shows once the inventory has closed.
        if (Context.FirstTurnNotice is { } notice)
        {
            Context.FirstTurnNotice = null;
            Context.ShowNextTurn(notice);
        }
    }

    protected override void Draw()
    {
        if (_view is not { } view)
        {
            Text(Port("PORT_NO_INVENTORY"), 16, 16, BattleUiContext.Color.Orange);
            Text(Message, 16, 388, BattleUiContext.Color.Orange);
            return;
        }
        Text(Port(view.ChargesTimeUnits ? "PORT_INVENTORY_UNIT" : "PORT_INVENTORY_UNIT_FREE", view.UnitId, view.TimeUnits), 16, 8, BattleUiContext.Color.Green);
        var y = 28;
        for (var index = 0; index < view.Slots.Count; index++)
        {
            var slot = view.Slots[index];
            var held = view.Carried.Where(item => item.Slot == slot.Id).Select(item => Context.Localize(item.ItemType));
            Text($"{(index == _slot ? ">" : " ")} {Context.Localize(slot.Id)}: {string.Join(", ", held)}", 16, y,
                index == _slot ? BattleUiContext.Color.Green : BattleUiContext.Color.White);
            y += 12;
        }
        y += 8;
        var items = Items;
        Text(Port("PORT_INVENTORY_ITEMS"), 16, y, BattleUiContext.Color.Green);
        y += 14;
        for (var index = 0; index < items.Count && y < 340; index++, y += 12)
        {
            var item = items[index];
            if (index == Math.Clamp(_item, 0, items.Count - 1)) Frame.FillRectangle(12, y - 1, 400, 12, BattleUiContext.Color.Panel);
            var place = view.Ground.Any(ground => ground.ItemId == item.ItemId) ? Context.Localize("STR_GROUND") : item.Slot;
            Text($"{Context.Localize(item.ItemType)}  {place} {item.SlotX},{item.SlotY}{(item.Fixed ? " " + Port("PORT_FIXED") : "")}", 16, y);
        }
        Text(Port("PORT_INVENTORY_KEYS"), 16, 360);
        Text(string.Join("  ", Features.Select(feature => feature.Feature == InventoryFeature.Prime ? Port("PORT_FEATURE_FUSE", Port(feature.Label), PrimeTurns) : Port(feature.Label))), 16, 372);
        if (Message.Length != 0) Text(Message, 16, 388, BattleUiContext.Color.Orange);
    }
}
