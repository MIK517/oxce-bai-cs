using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Sessions;

/// <summary>
/// One player's battle queries (ADR 0037 rule 4, ADR 0038): the viewer is fixed by the session from the player's controller
/// slots, so a client never chooses whose view it reads. A player that controls no unit gets nothing (null, an empty answer)
/// and <see cref="Refusal"/> says why.
/// </summary>
public interface IBattlePlayerQueries
{
    /// <summary>The viewer the answers are for, or null while the player controls no unit.</summary>
    BattleViewer? Viewer { get; }

    /// <summary>The session's refusal while a battle exists and the player controls no unit of it; otherwise null.</summary>
    CampaignReason? Refusal { get; }

    BattleOverview? QueryBattle();
    BattleBriefing? QueryBriefing();
    BattleSelectionView? QuerySelection();
    BattleLevelView? QueryLevel(int level);
    BattleUnitInfo? QueryUnitInfo(int unitId);
    BattleLegalActions? QueryLegalActions(int unitId);
    BattlePathView? QueryPath(int unitId, BattlePosition target, BattleMoveType move = BattleMoveType.Normal);
    BattleReachableView? QueryReachable(int unitId);
    BattleAimMenuView? QueryAimMenu(int unitId, int itemId);
    BattleAimView? QueryAim(int unitId, int itemId, BattleAimKind kind, BattlePosition target, bool forceFire = false);
    BattleInventoryView? QueryInventory(int unitId);

    /// <summary>The refusal code a move would get, or null when it would go through; nothing changes.</summary>
    string? CheckInventoryMove(int unitId, int itemId, string slot, int slotX, int slotY);
}

/// <summary>The <see cref="IBattlePlayerQueries"/> over the battle's host queries and a viewer that is read on every call.</summary>
public sealed class BattlePlayerQueries : IBattlePlayerQueries
{
    private readonly IBattleHostQueries _host;
    private readonly Func<BattleViewer?> _viewer;

    internal BattlePlayerQueries(IBattleHostQueries host, Func<BattleViewer?> viewer)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _viewer = viewer ?? throw new ArgumentNullException(nameof(viewer));
    }

    /// <summary>The queries of a host with no session (a bare campaign): the viewer is fixed by the caller.</summary>
    public static BattlePlayerQueries ForViewer(IBattleHostQueries host, BattleViewer viewer) => new(host, () => viewer);

    /// <summary>As above with a viewer read on every call; null makes the queries answer nothing, as for a player that holds no unit.</summary>
    public static BattlePlayerQueries ForViewer(IBattleHostQueries host, Func<BattleViewer?> viewer) => new(host, viewer);

    public BattleViewer? Viewer => _viewer();

    public CampaignReason? Refusal => Viewer is null && _host.QueryControllers().Count > 0 ? SessionReasons.NoSlot() : null;

    public BattleOverview? QueryBattle() => Viewer is { } viewer ? _host.QueryBattle(viewer) : null;

    public BattleBriefing? QueryBriefing() => Viewer is null ? null : _host.QueryBriefing();

    public BattleSelectionView? QuerySelection() => Viewer is { } viewer ? _host.QuerySelection(viewer) : null;

    public BattleLevelView? QueryLevel(int level) => Viewer is { } viewer ? _host.QueryLevel(viewer, level) : null;

    public BattleUnitInfo? QueryUnitInfo(int unitId) => Viewer is { } viewer ? _host.QueryUnitInfo(viewer, unitId) : null;

    public BattleLegalActions? QueryLegalActions(int unitId) => Viewer is { } viewer ? _host.QueryLegalActions(viewer, unitId) : null;

    public BattlePathView? QueryPath(int unitId, BattlePosition target, BattleMoveType move = BattleMoveType.Normal) =>
        Viewer is { } viewer ? _host.QueryPath(viewer, unitId, target, move) : null;

    public BattleReachableView? QueryReachable(int unitId) => Viewer is { } viewer ? _host.QueryReachable(viewer, unitId) : null;

    public BattleAimMenuView? QueryAimMenu(int unitId, int itemId) => Viewer is { } viewer ? _host.QueryAimMenu(viewer, unitId, itemId) : null;

    public BattleAimView? QueryAim(int unitId, int itemId, BattleAimKind kind, BattlePosition target, bool forceFire = false) =>
        Viewer is { } viewer ? _host.QueryAim(viewer, unitId, itemId, kind, target, forceFire) : null;

    public BattleInventoryView? QueryInventory(int unitId) => Viewer is { } viewer ? _host.QueryInventory(viewer, unitId) : null;

    public string? CheckInventoryMove(int unitId, int itemId, string slot, int slotX, int slotY) =>
        Viewer is { } viewer ? _host.CheckInventoryMove(viewer, unitId, itemId, slot, slotX, slotY) : BattleInventoryReasons.UnitUnavailable.Code;
}
