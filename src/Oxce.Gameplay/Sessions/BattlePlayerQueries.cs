using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Sessions;

/// <summary>The <see cref="IBattlePlayerQueries"/> over the battle's host queries and a viewer that is read on every call.</summary>
public sealed class BattlePlayerQueries : IBattlePlayerQueries
{
    private readonly IBattleHostQueries _host;
    private readonly Func<BattleViewer?> _viewer;

    private readonly Func<bool> _busy;
    private readonly Func<BattleViewer?> _snapshot;
    private readonly Func<IBattleAiProgressQuery?> _progress;
    private readonly Func<bool> _hasViewer;

    internal BattlePlayerQueries(IBattleHostQueries host, Func<BattleViewer?> viewer, Func<bool>? busy = null, Func<BattleViewer?>? snapshot = null,
        Func<IBattleAiProgressQuery?>? progress = null, Func<bool>? hasViewer = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _viewer = viewer ?? throw new ArgumentNullException(nameof(viewer));
        _busy = busy ?? (static () => false);
        _snapshot = snapshot ?? (static () => null);
        _progress = progress ?? (static () => null);
        _hasViewer = hasViewer ?? (() => _viewer() is not null);
    }

    public bool Busy => _busy();

    // While a background command runs nothing reads the battle: every query answers null and the viewer is the one snapshotted at the submit.
    private BattleViewer? Live => Busy ? null : _viewer();

    public BattleAiProgress? QueryRunProgress()
    {
        if (!Busy || _progress() is not { } query || query.QueryRunProgress() is not { } progress || _snapshot() is not { } viewer) return null;
        // The number of units left is hidden information: counts only for the side the viewer's faction plays (a side its slot or the AI's units of that side).
        return progress.Side == viewer.Faction ? progress : progress with { Total = -1, Done = -1 };
    }

    /// <summary>The queries of a host with no session (a bare campaign): the viewer is fixed by the caller.</summary>
    public static BattlePlayerQueries ForViewer(IBattleHostQueries host, BattleViewer viewer) => new(host, () => viewer);

    /// <summary>As above with a viewer read on every call; null makes the queries answer nothing, as for a player that holds no unit.</summary>
    public static BattlePlayerQueries ForViewer(IBattleHostQueries host, Func<BattleViewer?> viewer) => new(host, viewer);

    public BattleViewer? Viewer => Busy ? _snapshot() : _viewer();

    public CampaignReason? Refusal => Busy ? SessionReasons.Running() : Viewer is null && _host.QueryControllers().Count > 0 ? SessionReasons.NoSlot() : null;

    public BattleOverview? QueryBattle() => Live is { } viewer ? _host.QueryBattle(viewer) : null;

    // Asked at each pass of an open screen, so without working out the viewer, which takes a list of all units.
    public long? QueryBattleRevision() => Busy || !_hasViewer() ? null : _host.QueryBattleRevision();

    public BattleAbortView? QueryAbort() => Live is { } viewer ? _host.QueryAbort(viewer) : null;

    public BattleBriefing? QueryBriefing() => Live is null ? null : _host.QueryBriefing();

    public BattleBriefing? QueryBriefingAgain(bool ofCraft) => Live is null ? null : _host.QueryBriefingAgain(ofCraft);

    public BattleSelectionView? QuerySelection() => Live is { } viewer ? _host.QuerySelection(viewer) : null;

    public BattleLevelView? QueryLevel(int level) => Live is { } viewer ? _host.QueryLevel(viewer, level) : null;

    public BattleDarkTerrain? QueryDarkTerrain() => Live is { } viewer ? _host.QueryDarkTerrain(viewer) : null;

    public BattleScriptValuesView? QueryScriptValues() => Live is { } viewer ? _host.QueryScriptValues(viewer) : null;

    public IReadOnlyList<BattleItemView>? QueryItems() => Live is { } viewer ? _host.QueryItems(viewer) : null;

    public BattleUnitInfo? QueryUnitInfo(int unitId) => Live is { } viewer ? _host.QueryUnitInfo(viewer, unitId) : null;

    public BattleUnitStatsView? QueryUnitStats(int unitId) => Live is { } viewer ? _host.QueryUnitStats(viewer, unitId) : null;

    public BattleAlienInventoryView? QueryAlienInventory(int unitId) => Live is { } viewer ? _host.QueryAlienInventory(viewer, unitId) : null;

    public IReadOnlyList<int>? QueryUnitResponses(int unitId, BattleUnitResponse response) => Live is { } viewer ? _host.QueryUnitResponses(viewer, unitId, response) : null;

    public BattleMedikitAimView? QueryMedikitAim(int unitId, int itemId) => Live is { } viewer ? _host.QueryMedikitAim(viewer, unitId, itemId) : null;

    public BattleMedikitView? QueryMedikit(int unitId, int itemId) => Live is { } viewer ? _host.QueryMedikit(viewer, unitId, itemId) : null;

    public BattleLegalActions? QueryLegalActions(int unitId) => Live is { } viewer ? _host.QueryLegalActions(viewer, unitId) : null;

    public BattlePathView? QueryPath(int unitId, BattlePosition target, BattleMoveType move = BattleMoveType.Normal) =>
        Live is { } viewer ? _host.QueryPath(viewer, unitId, target, move) : null;

    public BattleReachableView? QueryReachable(int unitId) => Live is { } viewer ? _host.QueryReachable(viewer, unitId) : null;

    public BattleAimMenuView? QueryAimMenu(int unitId, int itemId) => Live is { } viewer ? _host.QueryAimMenu(viewer, unitId, itemId) : null;
    public BattleSkillMenuView? QuerySkillMenu(int unitId) => Live is { } viewer ? _host.QuerySkillMenu(viewer, unitId) : null;

    public BattleAimView? QueryAim(int unitId, int itemId, BattleAimKind kind, BattlePosition target, bool forceFire = false, string skill = "") =>
        Live is { } viewer ? _host.QueryAim(viewer, unitId, itemId, kind, target, forceFire, skill) : null;

    public BattleCursorView? QueryCursor(BattleCursorAim aim, BattlePosition target, bool ctrl) => Live is { } viewer ? _host.QueryCursor(viewer, aim, target, ctrl) : null;

    public IReadOnlyList<BattleContactMark>? QueryContacts() => Live is { } viewer ? _host.QueryContacts(viewer) : null;

    public IReadOnlyList<BattleHuntedUnit>? QueryBugHunt() => Live is { } viewer ? _host.QueryBugHunt(viewer) : null;

    public BattleExperienceView? QueryExperience() => Live is { } viewer ? _host.QueryExperience(viewer) : null;

    public BattleAutoCombatView? QueryAutoCombat() => Live is { } viewer ? _host.QueryAutoCombat(viewer) : null;

    public IReadOnlyList<BattleMeleePreview>? QueryMeleePreview(int unitId) => Live is { } viewer ? _host.QueryMeleePreview(viewer, unitId) : null;

    public BattleInventoryView? QueryInventory(int unitId) => Live is { } viewer ? _host.QueryInventory(viewer, unitId) : null;

    public BattleInventoryDamageView? QueryInventoryDamage(int unitId, int itemId) => Live is { } viewer ? _host.QueryInventoryDamage(viewer, unitId, itemId) : null;

    public IReadOnlyList<SoldierLayoutItem>? QueryInventoryLayout(int unitId) => Live is { } viewer ? _host.QueryInventoryLayout(viewer, unitId) : null;

    public IReadOnlyList<GlobalInventoryLayoutView>? QueryGlobalInventoryLayouts() => Live is { } viewer ? _host.QueryGlobalInventoryLayouts(viewer) : null;

    public PersonalInventoryLayoutView? QueryPersonalInventoryLayout(int unitId) => Live is { } viewer ? _host.QueryPersonalInventoryLayout(viewer, unitId) : null;

    public string? CheckInventoryMove(int unitId, int itemId, string slot, int slotX, int slotY) =>
        Live is { } viewer ? _host.CheckInventoryMove(viewer, unitId, itemId, slot, slotX, slotY) : BattleInventoryReasons.UnitUnavailable.Code;
}
