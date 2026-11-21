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
    /// The viewer a player's battle queries answer for (ADR 0038): the faction most of its units belong to (a unit a psi attack
    /// converts moves to the attacker's faction, so the majority keeps the side the player sees from), the lowest faction on a tie,
    /// and the lowest slot the player controls there; null when the player controls no unit.
    /// </summary>
    public BattleViewer? ViewerOf(PlayerId player)
    {
        BattleFaction? best = null;
        var bestCount = 0;
        var bestSlot = 0;
        var owned = _battle.QueryControllers().Where(unit => unit.ControllerSlot >= 0 && _slotPlayer(unit.ControllerSlot) == player).ToArray();
        foreach (var faction in owned.Select(static unit => unit.Faction).Distinct().Order())
        {
            var count = owned.Count(unit => unit.Faction == faction);
            if (count <= bestCount) continue;
            best = faction;
            bestCount = count;
            bestSlot = owned.Where(unit => unit.Faction == faction).Min(static unit => unit.ControllerSlot);
        }
        return best is { } side ? new BattleViewer(side, bestSlot) : null;
    }
}
