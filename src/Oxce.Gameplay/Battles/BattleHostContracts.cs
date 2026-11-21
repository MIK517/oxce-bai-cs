namespace Oxce.Gameplay.Battles;

/// <summary>A unit and the player slot that controls it (ADR 0038); <see cref="ControllerSlot"/> is -1 for the AI.</summary>
public sealed record BattleUnitController(int UnitId, BattleFaction Faction, int ControllerSlot);

/// <summary>
/// The battle's controller table, for every faction. It is host-side data for the session's ownership and viewer
/// decisions and is not viewer-scoped; clients read the battle through their player's queries.
/// </summary>
public interface IBattleControllerQuery
{
    /// <summary>Every unit of the battle with its controller, in unit order; empty while there is no battle.</summary>
    IReadOnlyList<BattleUnitController> QueryControllers();
}

/// <summary>The battle's host-side queries: the viewer-taking ones and the controller table. The session wraps them per player.</summary>
public interface IBattleHostQueries : IBattleQuery, IBattleViewQuery, IBattleInventoryQuery, IBattleBriefingQuery, IBattleControllerQuery
{
}
