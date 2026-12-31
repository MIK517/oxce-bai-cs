using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// One player's battle queries (ADR 0037 rule 4, ADR 0038): the viewer is fixed by the session from the player's controller
/// slots, so a client never chooses whose view it reads. A player that controls no unit gets nothing (null, an empty answer)
/// and <see cref="Refusal"/> says why.
/// </summary>
public interface IBattlePlayerQueries : IBattleCursorQueries
{
    /// <summary>The viewer the answers are for, or null while the player controls no unit.</summary>
    BattleViewer? Viewer { get; }

    /// <summary>The session's refusal while a battle exists and the player controls no unit of it; otherwise null.</summary>
    CampaignReason? Refusal { get; }

    BattleOverview? QueryBattle();

    /// <summary>The revision of <see cref="QueryBattle"/>'s answer, null when that is null: for a client that only asks whether there is a battle or whether it changed.</summary>
    long? QueryBattleRevision();

    /// <summary>The abort window's numbers for this player's viewer, or null (see <see cref="IBattleQuery.QueryAbort"/>).</summary>
    BattleAbortView? QueryAbort();
    BattleBriefing? QueryBriefing();

    /// <inheritdoc cref="IBattleBriefingQuery.QueryBriefingAgain"/>
    BattleBriefing? QueryBriefingAgain(bool ofCraft);
    BattleSelectionView? QuerySelection();
    BattleLevelView? QueryLevel(int level);
    BattleDarkTerrain? QueryDarkTerrain();

    /// <summary>What the presentation scripts read, null also when the content's read nothing of the kind.</summary>
    BattleScriptValuesView? QueryScriptValues();
    IReadOnlyList<BattleItemView>? QueryItems();
    BattleUnitInfo? QueryUnitInfo(int unitId);
    BattleUnitStatsView? QueryUnitStats(int unitId);

    /// <inheritdoc cref="IBattleViewQuery.QueryAlienInventory"/>
    BattleAlienInventoryView? QueryAlienInventory(int unitId);

    /// <inheritdoc cref="IBattleViewQuery.QueryUnitResponses"/>
    IReadOnlyList<int>? QueryUnitResponses(int unitId, BattleUnitResponse response);
    BattleMedikitAimView? QueryMedikitAim(int unitId, int itemId);

    /// <inheritdoc cref="IBattleViewQuery.QueryMedikit"/>
    BattleMedikitView? QueryMedikit(int unitId, int itemId);
    BattleLegalActions? QueryLegalActions(int unitId);

    /// <inheritdoc cref="IBattleViewQuery.QueryBugHunt"/>
    IReadOnlyList<BattleHuntedUnit>? QueryBugHunt();

    /// <inheritdoc cref="IBattleViewQuery.QueryExperience"/>
    BattleExperienceView? QueryExperience();

    /// <inheritdoc cref="IBattleViewQuery.QueryAutoCombat"/>
    BattleAutoCombatView? QueryAutoCombat();

    /// <inheritdoc cref="IBattleViewQuery.QueryMeleePreview"/>
    IReadOnlyList<BattleMeleePreview>? QueryMeleePreview(int unitId);
    BattlePathView? QueryPath(int unitId, BattlePosition target, BattleMoveType move = BattleMoveType.Normal);
    BattleReachableView? QueryReachable(int unitId);
    BattleAimMenuView? QueryAimMenu(int unitId, int itemId);
    BattleSkillMenuView? QuerySkillMenu(int unitId);
    BattleAimView? QueryAim(int unitId, int itemId, BattleAimKind kind, BattlePosition target, bool forceFire = false, string skill = "");
    BattleInventoryView? QueryInventory(int unitId);

    /// <inheritdoc cref="IBattleInventoryQuery.QueryInventoryDamage"/>
    BattleInventoryDamageView? QueryInventoryDamage(int unitId, int itemId);

    /// <inheritdoc cref="IBattleInventoryQuery.QueryInventoryLayout"/>
    IReadOnlyList<SoldierLayoutItem>? QueryInventoryLayout(int unitId);

    /// <inheritdoc cref="IBattleInventoryQuery.QueryGlobalInventoryLayouts"/>
    IReadOnlyList<GlobalInventoryLayoutView>? QueryGlobalInventoryLayouts();

    /// <inheritdoc cref="IBattleInventoryQuery.QueryPersonalInventoryLayout"/>
    PersonalInventoryLayoutView? QueryPersonalInventoryLayout(int unitId);

    /// <summary>The refusal code a move would get, or null when it would go through; nothing changes.</summary>
    string? CheckInventoryMove(int unitId, int itemId, string slot, int slotX, int slotY);

    /// <summary>
    /// The AI's progress through the turn being run, filtered for the viewer (ADR 0037 rule 4): the side on turn always, the counts only for a side the viewer's faction
    /// plays. The one battle value readable while <see cref="IBattleCursorQueries.Busy"/>; null when nothing runs or no progress was published.
    /// </summary>
    BattleAiProgress? QueryRunProgress();
}

/// <summary>
/// The AI's turn as it runs (a presentation addition, ADR 0043): the side on turn, the units of it the AI thinks for and how many of them are done
/// (<c>DontReselect</c> set; a reactivation can lower it), and the reference's percentage. The counts are -1 for a viewer who may not see them.
/// </summary>
public sealed record BattleAiProgress(BattleFaction Side, int Total, int Done)
{
    public bool HasCounts => Total >= 0;

    /// <summary><see cref="AiUnitSelected.Progress"/>, which the reference shows X-COM's player during the aliens' turn, so that it is every viewer's.</summary>
    public int Percent { get; init; }
}

/// <summary>The published progress of the running AI turn. Its one read takes no lock (the documented exception to "capability queries take the transaction gate").</summary>
public interface IBattleAiProgressQuery
{
    BattleAiProgress? QueryRunProgress();
}
