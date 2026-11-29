using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Sessions;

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
    public BattleSkillMenuView? QuerySkillMenu(int unitId) => Viewer is { } viewer ? _host.QuerySkillMenu(viewer, unitId) : null;

    public BattleAimView? QueryAim(int unitId, int itemId, BattleAimKind kind, BattlePosition target, bool forceFire = false, string skill = "") =>
        Viewer is { } viewer ? _host.QueryAim(viewer, unitId, itemId, kind, target, forceFire, skill) : null;

    public BattleInventoryView? QueryInventory(int unitId) => Viewer is { } viewer ? _host.QueryInventory(viewer, unitId) : null;

    public string? CheckInventoryMove(int unitId, int itemId, string slot, int slotX, int slotY) =>
        Viewer is { } viewer ? _host.CheckInventoryMove(viewer, unitId, itemId, slot, slotX, slotY) : BattleInventoryReasons.UnitUnavailable.Code;
}
