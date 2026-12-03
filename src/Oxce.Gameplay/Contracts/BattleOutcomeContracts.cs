using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// The abort mission window's OK (<c>AbortMissionState::btnOkClick</c>: <c>setAborted(true)</c>, then <c>finishBattle(true, inExit)</c>): X-COM leaves the
/// battle. <see cref="UnitId"/> names a live unit of the sending slot on X-COM's turn (any of them: the reference needs no unit). The battle records its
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
