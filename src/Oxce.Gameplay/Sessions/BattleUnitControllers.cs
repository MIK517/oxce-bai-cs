using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Sessions;

/// <summary>
/// The battle's unit ownership for the session (ADR 0037 rule 2), read from the battle's controller table for every faction: a
/// unit controlled by a human slot belongs to the player the host maps the slot to, whatever its faction (a second slot can own
/// hostile units); AI units and unknown units belong to nobody. Set it as <see cref="CampaignSession.Controllers"/>.
/// </summary>
public sealed class BattleUnitControllers(IBattleControllerQuery battle, Func<int, PlayerId>? slotPlayer = null) : IUnitControllers
{
    private readonly IBattleControllerQuery _battle = battle ?? throw new ArgumentNullException(nameof(battle));
    private readonly Func<int, PlayerId> _slotPlayer = slotPlayer ?? (static slot => new PlayerId(slot));

    public PlayerId? ControllerOf(int unitId)
    {
        foreach (var unit in _battle.QueryControllers())
            if (unit.UnitId == unitId) return unit.ControllerSlot >= 0 ? _slotPlayer(unit.ControllerSlot) : null;
        return null;
    }

    /// <summary>
    /// The viewer a player's battle queries answer for (ADR 0038): the faction most of its units belong to, the lowest faction on a tie,
    /// and the lowest slot the player has there; null when the player has no unit. A unit of the player's that another side holds by mind control counts for the side it
    /// goes back to, so a player whose units are all held still sees its own side's battle; the holder alone commands it (<see cref="ControllerOf"/>).
    /// </summary>
    public BattleViewer? ViewerOf(PlayerId player)
    {
        BattleFaction? best = null;
        var bestCount = 0;
        var bestSlot = 0;
        var owned = _battle.QueryControllers()
            .Select(unit => unit.Home is { } home && IsOf(home.Slot) ? home : (unit.Faction, Slot: unit.ControllerSlot))
            .Where(unit => IsOf(unit.Slot)).ToArray();
        foreach (var faction in owned.Select(static unit => unit.Faction).Distinct().Order())
        {
            var count = owned.Count(unit => unit.Faction == faction);
            if (count <= bestCount) continue;
            best = faction;
            bestCount = count;
            bestSlot = owned.Where(unit => unit.Faction == faction).Min(static unit => unit.Slot);
        }
        return best is { } side ? new BattleViewer(side, bestSlot) : null;

        bool IsOf(int slot) => IsSlotOf(player, slot);
    }

    /// <summary>Whether <see cref="ViewerOf"/> has a viewer for the player, to be asked again and again: the answer makes nothing.</summary>
    internal Func<bool> HasViewer(PlayerId player)
    {
        Func<int, bool> isPlayers = slot => IsSlotOf(player, slot);
        return () => _battle.AnyController(isPlayers);
    }

    private bool IsSlotOf(PlayerId player, int slot) => slot >= 0 && _slotPlayer(slot) == player;
}
