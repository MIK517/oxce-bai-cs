using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The inventories that players have open in the running battle (ADR 0056): one for each slot, for one of its units. The changes made meanwhile settle once, at the close, as
/// <c>InventoryState</c>'s destructor does it. The open state is not saved, and nobody waits for it.
/// </summary>
internal sealed partial class BattleRuntime
{
    /// <summary>The unit that each player slot has the inventory open for.</summary>
    private readonly SortedDictionary<int, int> _openInventories = [];

    internal bool HasInventoryOpen(int unitId) => _openInventories.ContainsValue(unitId);

    private static int? SlotOf(BattleUnit? unit) => unit?.Controller is { Kind: BattleControllerKind.Player } controller ? controller.PlayerSlot : null;

    /// <summary><c>btnInventoryClick</c>: the slot's aims end (<c>cancelAllActions</c>). Before the first turn nothing settles before <see cref="StartFirstTurn"/>, so there is nothing to keep.</summary>
    private CampaignCommandResult OpenInventory(OpenInventory command)
    {
        if (State.Inventory.Available(command.UnitId, out var unit) is { } refusal) return Blocked(refusal);
        if (SlotOf(unit) is not { } slot) return Blocked(BattleInventoryReasons.UnitUnavailable);
        if (State.Phase != BattlePhase.InProgress) return new CampaignCommandResult([]);
        State.EndSkillAims(unit!.Controller);
        _openInventories[slot] = unit.Id;
        return new CampaignCommandResult([]);
    }

    private CampaignCommandResult CloseInventory(CloseInventory command)
    {
        if (SlotOf(State.UnitById(command.UnitId)) is not { } slot || !_openInventories.ContainsKey(slot)) return Blocked(BattleInventoryReasons.NotOpen);
        SettleInventory(slot);
        return new CampaignCommandResult([]);
    }

    /// <summary><c>edtSoldierChange</c>. The unit's own name, with the stat string, is made from the soldier's whenever it is shown.</summary>
    private CampaignCommandResult RenameSoldier(RenameSoldier command)
    {
        if (State.Inventory.Available(command.UnitId, out var unit) is { } refusal) return Blocked(refusal);
        if (unit!.SoldierId is not { } soldier) return Blocked(BattleInventoryReasons.NoSoldier);
        if (!SoldierNames.CanBeTyped(command.Name)) return Blocked(BattleInventoryReasons.NameInvalid);
        if (Link?.ChangeSoldier(soldier, state => state with { Name = command.Name }) != true) return Blocked(BattleInventoryReasons.NoSoldier);
        State.MarkChanged();
        return new CampaignCommandResult([new SoldierRenamed(unit.Id, soldier, command.Name)]);
    }

    /// <summary>
    /// <c>saveGlobalLayout</c>, which the save window reaches in a running battle too. The reference bounds the index by its option, a client's; the campaign has all fifty. The layout is of the unit
    /// as it is now, whatever ends up on the ground by the close.
    /// </summary>
    private CampaignCommandResult SaveGlobalLayout(SaveGlobalInventoryLayout command)
    {
        if (State.Inventory.Available(command.UnitId, out var unit) is { } refusal) return Blocked(refusal);
        if (GlobalLayout(command.Index) is not { } layout) return Blocked(BattleInventoryReasons.LayoutUnknown);
        if (command.Name is { } name && !SoldierNames.CanBeTyped(name)) return Blocked(BattleInventoryReasons.NameInvalid);
        layout = new(command.Name ?? layout.Name, command.IncludeArmor && unit!.SoldierId is not null ? unit.ArmorId : "", State.Inventory.LayoutOf(unit!).AsReadOnly());
        Link!.ChangeCampaign(campaign => campaign.SetGlobalEquipmentLayout(command.Index, layout));
        State.MarkChanged();
        return new CampaignCommandResult([new GlobalInventoryLayoutSaved(unit!.Id, command.Index)]);
    }

    /// <summary><c>loadGlobalLayout</c>; <c>loadGlobalLayoutArmor</c> changes no armor without a base (<c>tryArmorChange</c>).</summary>
    private CampaignCommandResult LoadGlobalLayout(LoadGlobalInventoryLayout command)
    {
        if (State.Inventory.AvailableBeforeBattle(command.UnitId, out var unit) is { } refusal) return Blocked(refusal);
        if (GlobalLayout(command.Index) is not { } layout) return Blocked(BattleInventoryReasons.LayoutUnknown);
        return Applied(unit!.Id, () => State.Inventory.Take(unit, State.Inventory.Known(layout.Items)));
    }

    private GlobalEquipmentLayout? GlobalLayout(int index) =>
        Link?.Campaign?.GlobalEquipmentLayouts is { } layouts && index >= 0 && index < layouts.Count ? layouts[index] : null;

    /// <summary><c>btnCreatePersonalTemplateClick</c>.</summary>
    private CampaignCommandResult SavePersonalLayout(SavePersonalInventoryLayout command)
    {
        if (State.Inventory.AvailableBeforeBattle(command.UnitId, out var unit) is { } refusal) return Blocked(refusal);
        var (layout, armor) = (State.Inventory.LayoutOf(unit!).AsReadOnly(), command.IncludeArmor ? unit!.ArmorId : "");
        if (unit!.SoldierId is not { } soldier || Link?.ChangeSoldier(soldier, state => state with { PersonalEquipmentLayout = layout, PersonalEquipmentArmor = armor }) != true)
            return Blocked(BattleInventoryReasons.NoSoldier);
        State.MarkChanged();
        return new CampaignCommandResult([new PersonalInventoryLayoutSaved(unit.Id)]);
    }

    /// <summary><c>btnApplyPersonalTemplateClick</c>.</summary>
    private CampaignCommandResult LoadPersonalLayout(LoadPersonalInventoryLayout command)
    {
        if (State.Inventory.AvailableBeforeBattle(command.UnitId, out var unit) is { } refusal) return Blocked(refusal);
        if (unit!.SoldierId is not { } id || Link?.SoldierOf(id) is not { } soldier) return Blocked(BattleInventoryReasons.NoSoldier);
        if (State.Inventory.Known(soldier.Personal.PersonalEquipmentLayout) is not { Length: > 0 } layout) return Blocked(BattleInventoryReasons.NoPersonalLayout);
        return Applied(unit.Id, () => State.Inventory.Take(unit, layout));
    }

    /// <summary>Every open inventory closes: the side's turn ends.</summary>
    internal void SettleInventories()
    {
        foreach (var slot in _openInventories.Keys.ToArray()) SettleInventory(slot);
    }

    private void SettleInventory(int slot)
    {
        if (_openInventories.Remove(slot, out var unit)) Settle(unit);
    }

    /// <summary><c>InventoryState</c>'s destructor in a running battle, and the falls it starts.</summary>
    private void Settle(int unitId)
    {
        State.Inventory.Close(unitId);
        State.ResolveFalls(raise: true);
        State.MarkChanged();
    }

    /// <summary>
    /// The previous or next unit of the inventory (<c>btnNextClick</c>): the open inventory is that unit's now, which is of the same slot, or still the same unit's when the slot has no other
    /// (<see cref="BattleState.SelectAdjacent"/>).
    /// </summary>
    private void InventoryGoesTo(BattleUnit to)
    {
        if (SlotOf(to) is { } slot && _openInventories.ContainsKey(slot)) _openInventories[slot] = to.Id;
    }

    /// <summary>The unit whose open inventory has to close before the command runs, or null.</summary>
    private int? InventoryClosedBy(IBattleCommand command) =>
        command is IUnitCommand sent && SlotOf(State.UnitById(sent.UnitId)) is { } slot && _openInventories.TryGetValue(slot, out var opened) && !KeepsInventoryOpen(command, sent.UnitId == opened)
            ? opened : null;

    /// <summary>
    /// The commands that the inventory's screen sends for the unit it shows, and those that change only what a player is shown. A change of another unit's inventory is none of them: it lies on
    /// another tile, whose gravity the close would not settle.
    /// </summary>
    private static bool KeepsInventoryOpen(IBattleCommand command, bool forItsUnit) => command switch
    {
        Contracts.CloseInventory or KeepMapVision or SetNameDisplay => true,
        Contracts.MoveInventoryItem or Contracts.AutoPlaceInventoryItem or Contracts.UseInventoryFeature or Contracts.PrimeItem or Contracts.UnprimeItem
            or Contracts.ClearInventory or Contracts.AutoEquipInventory or Contracts.ApplyInventoryLayout or Contracts.RenameSoldier
            or Contracts.SaveGlobalInventoryLayout or Contracts.LoadGlobalInventoryLayout or Contracts.SavePersonalInventoryLayout or Contracts.LoadPersonalInventoryLayout
            or Contracts.SelectNextUnit { InventoryOnly: true } => forItsUnit,
        _ => false,
    };

    /// <summary>
    /// A command that closes the slot's inventory first. The close is a command of its own: what it started stands and is told even when the command is then refused. When it ended the mission or
    /// the turn (<c>battleAutoEnd</c>) the command, which was for that turn, does not run.
    /// </summary>
    private CampaignCommandResult ClosingInventory(int opened, IBattleCommand command)
    {
        var turn = (State.Turn, State.Side);
        var closed = Run(new CloseInventory(opened));
        if (Fault is not null || State.PendingOutcome is not null || (State.Turn, State.Side) != turn) return closed;
        var result = Run(command);
        return closed.Events.Count == 0 ? result : new CampaignCommandResult([.. closed.Events, .. result.Events]);
    }
}
