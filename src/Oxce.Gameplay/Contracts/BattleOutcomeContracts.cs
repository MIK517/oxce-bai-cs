using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// The abort mission window's OK (<c>AbortMissionState::btnOkClick</c>: <c>setAborted(true)</c>, then <c>finishBattle(true, inExit)</c>): X-COM leaves the
/// battle. <see cref="UnitId"/> names a unit of the sending slot on X-COM's turn (any of them, dead or alive: the reference needs no unit). The battle records its
/// outcome, which <c>FinishBattle</c> (a later slice) consumes; the other battle commands and saves are refused meanwhile. The craft deployment preview's abort
/// is branch 3's <c>battle.preview-unsupported</c>.
/// </summary>
public sealed record AbortMission(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary>
/// What the abort window shows (<c>AbortMissionState</c>'s constructor, <c>AbortMissionState.cpp:70-152</c>): the units of X-COM in the entrance (the craft or the
/// entrance area), in the exit and outside, each with its summoned VIPs. <see cref="InCraft"/> labels the entrance line (the craft, else the entrance);
/// <see cref="ExitShown"/> says the exit line shows (the deployment has a next stage or an exit escape, and the map has an exit area, or a unit stands in it);
/// <see cref="LinesShown"/> is false for a base defense, which shows none of the three lines. Counts only X-COM's own, so only an X-COM viewer gets one.
/// </summary>
public sealed record BattleAbortView(int InEntrance, int InExit, int Outside, bool InCraft, bool ExitShown, bool LinesShown);

/// <summary>
/// Finishes the battle whose outcome is recorded (<see cref="BattleOutcomePending"/>): <c>BattlescapeState::finishBattle</c>'s end (the borrowed equipment dropped, the summoned VIPs counted, the cutscene)
/// and the debriefing whole (<c>prepareDebriefing</c>, <c>init</c>'s statistics and <c>btnOkClick</c>'s rules), then the battle is deleted and the geoscape runs again (unless a next stage replaces it). It decides nothing, so any player may
/// send it and the first wins; with no outcome it is refused (<c>battle.no-outcome</c>). It is refused before any change when the debriefing cannot be run
/// (<c>battle.debriefing-unsupported</c>) or the mission has a next stage to enter that the reference could not generate (<c>battle.generation-failed</c>); a next stage that generates replaces the battle with the stage in its briefing
/// (<see cref="BattleStarted"/>), with no debriefing. The aliens' crash (the briefing's end) runs only the
/// debriefing, and a cutscene that wins or loses the game ends the campaign with no debriefing.
/// </summary>
public sealed record FinishBattle : IBattleCommand
{
    /// <summary>The code of the refusal for a battle with no recorded outcome (or no battle): the exit has nothing to finish.</summary>
    public const string NoOutcomeCode = "battle.no-outcome";
}

/// <summary>Whether a battle waits for <see cref="FinishBattle"/>: the host's exit asks it before it finishes anything.</summary>
public interface IBattleOutcomeQuery
{
    /// <summary>True when a battle exists and its outcome is recorded.</summary>
    bool OutcomePending();
}

/// <summary>One commendation that a soldier was given, or whose level was raised.</summary>
/// <param name="Commendation">The commendation, whose string is the medal's name.</param>
/// <param name="Noun">What the medal is for where its name takes an argument, else <see cref="NoNoun"/>.</param>
/// <param name="DecorationLevel">The new level.</param>
/// <param name="LevelName">The new level's string (<c>getDecorationLevelName</c>): the levels that ask for as much as the one before them do not count.</param>
/// <param name="HasArticle">Whether the medal's name opens an article in the player's Ufopaedia.</param>
/// <param name="IsLastRule">Whether the mod has no commendation after this one in the order of their names, after which <c>CommendationState</c> leaves no empty row.</param>
public sealed record CommendationAward(string Commendation, string Noun, int DecorationLevel, string LevelName, bool HasArticle = false, bool IsLastRule = false)
{
    public const string NoNoun = "noNoun";
}

/// <summary>A soldier whom a window of medals names, living or dead: the name, the rank's string, the kills in all missions and what the soldier was given.</summary>
public sealed record CommendedSoldier(int SoldierId, string Name, string Rank, int Kills, IReadOnlyList<CommendationAward> Awards);

/// <summary>
/// Autosave and Ironman come from the monthly report; BattleTurnOne (the name is the first request's) is <c>BattlescapeState::autosave</c>'s save at a new X-COM turn:
/// the first turn's (the client's) and every turn that is a multiple of <c>autosaveFrequency</c> (the end turn command's). The host maps it to the ironman save or the battle autosave.
/// </summary>
public enum CampaignSaveKind { Autosave, Ironman, BattleTurnOne }

/// <summary>The mission statistics entry the debriefing added (<c>MissionStatistics</c>): what the debriefing window shows of it; the save keeps the whole entry.</summary>
public sealed record ReportMission(string MarkerName, string Region, string Country, string Type, string Ufo, bool Success, int Score, string Rating, string AlienRace,
    int Daylight, bool ValiantCrux, int LootValue, IReadOnlyDictionary<int, int> InjuryList);

/// <summary>A row of the debriefing's lists (<c>DebriefingStat</c>): the string ID, how many and the score; recovery rows are the lists' second half.</summary>
public sealed record ReportRow(string Item, int Quantity, int Score, bool Recovery);

/// <summary>What a returning soldier's training added to his statistics (<c>_soldierStats</c>): the name and the growth of each statistic that grew.</summary>
public sealed record ReportSoldierGrowth(string Name, IReadOnlyDictionary<string, int> Growth);

/// <summary>An item a craft could not get back from the stores (<c>CannotReequipState</c>): the item, how many are missing and the craft that lacks them (its type, ID and custom name, <c>Craft::getName</c>).</summary>
public sealed record ReportMissingItem(string Item, int Quantity, string CraftType, int CraftId, string CraftName = "");

/// <summary>A soldier the promotions window lists (<c>PromotionsState</c>): the name, the new rank's string ID and the name of the base he is at.</summary>
public sealed record ReportPromotion(int SoldierId, string Name, string Rank, string BaseName);

/// <summary>An item the base's stores gained from the mission (the recovered-items page of <c>DebriefingState::init</c>): the item, how many and whether the page shows it as ammunition.</summary>
public sealed record ReportRecoveredItem(string Item, int Quantity, bool IsAmmunition = false);

/// <summary>
/// What the debriefing window and the windows after it show (<c>DebriefingState</c>): all of it fixed when <see cref="FinishBattle"/> ran, so a client keeps it until its screens close. The windows follow
/// <c>btnOkClick</c>'s pushes (the reverse of their display order): the autosave, the event, the commendations, then, unless <see cref="DestroyBase"/>, the promotions, the missing items, the containment and the stores.
/// <see cref="SoldiersCommended"/> are the living soldiers with a new medal, and <see cref="DeadSoldiersCommended"/> all who were killed or are missing, with or without one.
/// <see cref="HasOtherBase"/>: X-COM has more than one base, so what was recovered can be transferred.
/// </summary>
public sealed record MissionDebriefReport(
    string Title,
    bool Success,
    bool Aborted,
    string Rating,
    int Total,
    bool PositiveScore,
    IReadOnlyList<ReportRow> Rows,
    string RecoveryHeading,
    ReportMission Mission,
    bool LostCraft,
    bool BaseLost,
    bool DestroyBase,
    int BaseId,
    IReadOnlyList<CommendedSoldier> SoldiersCommended,
    IReadOnlyList<CommendedSoldier> DeadSoldiersCommended,
    bool Promotions,
    IReadOnlyList<int> Promoted,
    IReadOnlyList<ReportSoldierGrowth> SoldierStats,
    IReadOnlyDictionary<int, int> ContainmentStates,
    IReadOnlyList<ReportMissingItem> MissingItems,
    string Cutscene,
    string EventId,
    bool EventOpened,
    CampaignSaveKind? Save,
    IReadOnlyList<ReportRecoveredItem> RecoveredItems,
    bool StoresOverfull,
    bool ManaEnabled = false,
    bool SellShown = true,
    IReadOnlyList<ReportPromotion>? PromotedSoldiers = null,
    bool HasOtherBase = false);

/// <summary>The debriefing ran: the battle is deleted, the campaign's changes are made and the report is the screens' to show.</summary>
public sealed record MissionDebriefed(MissionDebriefReport Report) : ICampaignEvent;
