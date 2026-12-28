namespace Oxce.Gameplay.Contracts;

/// <summary>A unit and the player slot that controls it (ADR 0038); <see cref="ControllerSlot"/> is -1 for the AI.</summary>
public sealed record BattleUnitController(int UnitId, BattleFaction Faction, int ControllerSlot)
{
    /// <summary>For a unit that another side holds by mind control: the side it goes back to and the slot that commands it there, -1 for the AI; null for a unit on its own side.</summary>
    public (BattleFaction Faction, int Slot)? Home { get; init; }

    /// <summary>Whether the unit's slot has the inventory open for it in the running battle (<see cref="OpenInventory"/>), so that the host can close it for a save or a player that leaves.</summary>
    public bool InventoryOpen { get; init; }
}

/// <summary>
/// The battle's controller table, for every faction. It is host-side data for the session's ownership and viewer
/// decisions and is not viewer-scoped; clients read the battle through their player's queries.
/// </summary>
public interface IBattleControllerQuery
{
    /// <summary>Every unit of the battle with its controller, in unit order; empty while there is no battle.</summary>
    IReadOnlyList<BattleUnitController> QueryControllers();

    /// <summary>
    /// Whether a slot that <paramref name="isPlayers"/> is true of commands a unit of the battle, or gets one back that another side holds by mind control. It is asked at each pass of an open screen
    /// (<see cref="IBattleQuery.QueryBattleRevision"/> of a player), so it makes nothing.
    /// </summary>
    bool AnyController(Func<int, bool> isPlayers);
}

/// <summary>
/// The battle's per-viewer event filter (audit B2): what a viewer of a faction may see of the events its commands returned.
/// Host-side, like the controller table: the session applies it to every client's batch and to the sender's own result.
/// </summary>
public interface IBattleEventAudience
{
    /// <summary>
    /// The events as the viewer may see them: an event about a unit the viewer has not spotted is dropped, an unseen shooter, killer or attacker
    /// is blanked to -1 (a shot keeps its trajectory), and an event about a unit's own state reaches its own faction only. Events that name no
    /// unit and events that are not the battle's pass. <paramref name="viewer"/> is read only when a unit-naming event is in the batch; null
    /// means the player has no side and sees no unit. The answer is what the viewer saw when each event was raised, whenever it is asked while the battle is held: the events must be
    /// the ones a command returned, not a copy or an earlier answer. After the battle, or in its next stage, its unit-naming events are dropped.
    /// </summary>
    IReadOnlyList<Campaigns.ICampaignEvent> FilterEvents(IReadOnlyList<Campaigns.ICampaignEvent> events, Func<BattleViewer?> viewer);
}

/// <summary>The battle's host-side queries: the viewer-taking ones, the controller table and the event filter. The session wraps them per player.</summary>
public interface IBattleHostQueries : IBattleQuery, IBattleViewQuery, IBattleInventoryQuery, IBattleBriefingQuery, IBattleControllerQuery, IBattleEventAudience
{
}
