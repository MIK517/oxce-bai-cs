using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.TerrainDeployment;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The ends of a battle (Phase 7 branch 7 S2): the abort window's numbers and command (<c>AbortMissionState</c>), and the part of <c>BattlescapeState::finishBattle</c>
/// that changes the battle before the debriefing (the borrowed equipment dropped, <c>tallySummonedVIPs</c>, <c>removeSummonedPlayerUnits</c>). The outcome itself is
/// recorded by <see cref="RecordOutcome"/>; <c>FinishBattle</c> consumes it (the abort, the aliens' crash and the end of a turn all record one).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>EscapeType ESCAPE_EXIT, ESCAPE_ENTRY and ESCAPE_EITHER (ESCAPE_NONE is 0).</summary>
    internal const int EscapeExit = 1;
    internal const int EscapeEntry = 2;
    private const int EscapeEither = 3;

    /// <summary>
    /// What stops <see cref="AbortMission"/> before it changes anything: the battle is not under way on X-COM's turn (the briefing, the inventory before the first
    /// turn, another side's turn), an outcome is already pending, or the unit is none of the side on turn (it names the sender only; the reference's button needs none,
    /// so a mind-controlled alien sends it as well as a soldier, and a unit that is out as well as a live one).
    /// </summary>
    internal CampaignReason? AbortRefusal(int unitId)
    {
        if (PendingOutcome is not null) return BattleFlowReasons.OutcomePending;
        if (SelectionAvailable() is { } closed) return closed;
        return UnitById(unitId) is { } unit && unit.Faction == Side ? null : BattleSelectionReasons.UnitUnknown;
    }

    /// <summary>
    /// <c>AbortMissionState::btnOkClick</c>: <c>setAborted(true)</c> and <c>finishBattle(true, inExit)</c>, where <c>inExit</c> is the window's count of units in the exit
    /// (summoned VIPs not among them). The battle records the outcome; the caller refused with <see cref="AbortRefusal"/> first.
    /// </summary>
    internal BattleOutcome AbortMission()
    {
        var outcome = new BattleOutcome(true, true, Tally().InExit);
        RecordOutcome(outcome);
        return outcome;
    }

    /// <summary>
    /// <c>AbortMissionState</c>'s constructor (<c>AbortMissionState.cpp:70-152</c>) for X-COM's viewer: the units by place, the entrance line's label and whether the exit
    /// line shows. The deployment is the mission type's (as the reference's <c>getDeployment(getMissionType())</c>), with no fallback to the UFO's. The map script that
    /// decides the label is the last used one; for a battle that records none (an old save) the reference draws one of the deployment's scripts, which a query must
    /// not do, so the first listed stands in (ADR 0044).
    /// </summary>
    internal BattleAbortView? AbortView(BattleViewer viewer)
    {
        if (Phase != BattlePhase.InProgress || Side != BattleFaction.Player || viewer.Faction != BattleFaction.Player || PendingOutcome is not null) return null;
        var rules = RequiredRules;
        bool exit = false, craft = true;
        if (rules.AlienDeployments.TryGet(MissionType, out var handle))
        {
            var deployment = rules.AlienDeployments[handle].Value;
            exit = deployment.Debriefing.NextStage.Id.Length != 0 || deployment.Battle.EscapeType is EscapeExit or EscapeEither;
            var script = MapScriptId.Length != 0 ? MapScriptId
                : deployment.Battle.MapScripts.Count != 0 ? deployment.Battle.MapScripts[0] : deployment.Battle.MapScript;
            // A script the mod lacks leaves the label at the craft's.
            if (rules.Battle.MapScripts.TryGetValue(script, out var entries))
                craft = entries.Commands.Any(static command => command.Type == MapScriptCommandType.AddCraft);
        }
        if (exit)
        {
            exit = false;
            for (var tile = 0; tile < Map.TileCount && !exit; tile++) exit = Map.FloorSpecialType(tile) == EndPointTile;
        }
        // A query records no surrender decision: the window's tally is the same, and the battle stays as it was.
        var tally = Tally(record: false);
        // The reference's FIXME: units in the exit show the line whatever the deployment says.
        if (!exit && tally.InExit > 0) exit = true;
        return new BattleAbortView(tally.InEntrance + tally.VipInEntrance, tally.InExit + tally.VipInExit, tally.InField + tally.VipInField, craft, exit,
            MissionType != BattleSnapshot.BaseDefenseMission);
    }

    /// <summary>
    /// The units part of <c>BattlescapeState::finishBattle</c> (<c>BattlescapeState.cpp:3537-3581</c>): civilians and summoned X-COM units that are still up drop the borrowed
    /// X-COM equipment and the units they carry, the summoned VIPs are counted, and the summoned units leave the battle (a recoverable one is resummoned as a fake civilian).
    /// The next stage or the cutscene and the debriefing follow in <c>FinishBattle</c>.
    /// </summary>
    internal void FinishBattleUnits()
    {
        // Dear civilians and summoned player units, please drop all borrowed X-COM equipment now, so that we can recover it.
        foreach (var unit in _units.ToArray())
        {
            if (unit.OriginalFaction != BattleFaction.Neutral && !unit.SummonedPlayerUnit || unit.IsOut) continue;
            // A unit on no tile drops nothing (itemDrop's null tile).
            if (unit.Position is not { } tile) continue;
            foreach (var item in InventoryOf(unit).Where(static item => item.XcomProperty || item.CorpseUnitId is not null).ToArray()) ItemDrop(tile, item, updateLight: false);
        }
        TallySummonedVips();
        RemoveSummonedPlayerUnits();
        MarkChanged();
    }

    /// <summary>
    /// <c>BriefingState::btnOkClick</c> with no live alien after the spawns: <c>AliensCrashState</c>, whose OK pushes the debriefing directly (<c>BriefingState.cpp:294-301</c>,
    /// <c>AliensCrashState.cpp:80-84</c>), so <c>finishBattle</c> never runs. The outcome is a crash: not aborted, no unit in the exit. The briefing's other events are not
    /// shown (the pre-battle flow's result is its own events alone), so the sink holds the outcome's event only.
    /// </summary>
    internal void RecordAliensCrash()
    {
        Events.Clear();
        RecordOutcome(new BattleOutcome(false, false, 0, Crash: true));
    }

    /// <summary>
    /// <c>NextTurnState::close</c> of the first turn (turn 0, X-COM's side): the end check on a fresh tally, with no live soldier (or no live alien) finishing the battle before
    /// it begins. The first turn's own events (falls, deaths) are not shown, as the first turn's result is its own event alone: the sink holds the outcome's event only.
    /// </summary>
    internal bool CloseFirstTurn()
    {
        Events.Clear();
        return CloseTurn();
    }

    /// <summary>BattleUnit::isInExitArea: the tile the unit stands on has this floor special type (a unit on no tile is in none).</summary>
    internal bool InExitArea(BattleUnit unit, int type) => unit.Position is { } at && Map.FloorSpecialType(Map.TileIndex(at)) == type;

    /// <summary>
    /// BattlescapeGame::tallySummonedVIPs: each player-controlled VIP is lost when dead, else saved or lost by the escape type and where it stands. With no escape type a
    /// VIP in the entrance is saved (waiting in the craft, even if aborted) and any other waits outside (lost if aborted); the debriefing corrects it (<c>correctVIPStats</c>).
    /// </summary>
    internal void TallySummonedVips()
    {
        foreach (var unit in _units)
        {
            if (!unit.IsVip || !unit.SummonedPlayerUnit) continue;
            var value = SummonedUnitValue(unit);
            if (unit.Status == BattleUnitStatus.Dead) AddLostVip(value);
            else if (VipEscapeType == EscapeExit) Escaped(unit, InExitArea(unit, EndPointTile), value);
            else if (VipEscapeType == EscapeEntry) Escaped(unit, InExitArea(unit, StartPointTile), value);
            else if (VipEscapeType == EscapeEither) Escaped(unit, InExitArea(unit, StartPointTile) || InExitArea(unit, EndPointTile), value);
            else if (InExitArea(unit, StartPointTile)) AddSavedVip(value);
            else
            {
                // SavedBattleGame::addWaitingOutsideVIP.
                VipsWaitingOutside++;
                VipsWaitingOutsideScore += value;
            }
        }
        MarkChanged();

        void Escaped(BattleUnit vip, bool saved, int score)
        {
            if (saved) AddSavedVip(score);
            else AddLostVip(score);
        }
    }

    /// <summary>SavedBattleGame::addSavedVIP.</summary>
    internal void AddSavedVip(int score)
    {
        VipsSaved++;
        VipsSavedScore += score;
    }

    /// <summary>SavedBattleGame::addLostVIP: the lost score counts down.</summary>
    internal void AddLostVip(int score)
    {
        VipsLost++;
        VipsLostScore -= score;
    }

    /// <summary>
    /// SavedBattleGame::correctVIPStats (the debriefing's): a won mission saves the VIPs that waited outside; a lost one loses them, and the saved ones too unless the squad retreated with
    /// some survivor (nobody back from X-COM loses everyone).
    /// </summary>
    internal void CorrectVipStats(bool success, bool retreated)
    {
        if (success)
        {
            (VipsSaved, VipsSavedScore) = (VipsSaved + VipsWaitingOutside, VipsSavedScore + VipsWaitingOutsideScore);
        }
        else
        {
            (VipsLost, VipsLostScore) = (VipsLost + VipsWaitingOutside, VipsLostScore - VipsWaitingOutsideScore);
            if (!retreated) (VipsLost, VipsSaved, VipsLostScore, VipsSavedScore) = (VipsLost + VipsSaved, 0, VipsLostScore - VipsSavedScore, 0);
        }
        (VipsWaitingOutside, VipsWaitingOutsideScore) = (0, 0);
        MarkChanged();
    }

    /// <summary>Unit::getValue of the unit's rule: what a VIP is worth, 0 for a unit whose rule the mod lacks.</summary>
    private int SummonedUnitValue(BattleUnit unit) =>
        RequiredRules.Units.TryGet(unit.UnitType, out var handle) ? RequiredRules.Units[handle].Value.Value : 0;

    /// <summary>Unit::isRecoverableAsCivilian: the unit rule names a civilian recovery type (any name, <c>STR_NONE</c> included).</summary>
    private bool IsRecoverableAsCivilian(BattleUnit unit) =>
        unit.UnitRule is not null && RequiredRules.Units.TryGet(unit.UnitType, out var handle) && RequiredRules.Units[handle].Value.CivilianRecoveryType.Length != 0;

    /// <summary>
    /// <c>BattleUnit::removeSpecialWeapons</c>: the unit's special built-in items leave the battle with the ammunition loaded in them (<c>setOwner(nullptr)</c> stops
    /// each being a special weapon, so that <c>removeItem</c> can remove it).
    /// </summary>
    internal void RemoveSpecialWeapons(BattleUnit unit)
    {
        foreach (var id in unit.SpecialWeaponIds.ToArray())
        {
            if (FindItem(id) is not { } special) continue;
            MoveToOwner(special, null);
            special.IsSpecialWeapon = false;
            RemoveItem(special);
        }
        unit.SpecialWeaponIds.Clear();
    }

    /// <summary>
    /// BattlescapeGame::removeSummonedPlayerUnits: the summoned X-COM units leave the battle with everything they carry, so that nothing of them needs recovering. A unit
    /// that is not dead and is recoverable as a civilian is resummoned afterwards as a bare neutral unit that sits on no tile (marked as a resummoned fake civilian) and
    /// serves the debriefing's recovery only.
    /// </summary>
    internal void RemoveSummonedPlayerUnits()
    {
        var resummon = new List<string>();
        foreach (var unit in _units.Where(static unit => unit.SummonedPlayerUnit).ToArray())
        {
            if (unit.Status != BattleUnitStatus.Dead && IsRecoverableAsCivilian(unit)) resummon.Add(unit.UnitType);
            if (unit.Status is BattleUnitStatus.Unconscious or BattleUnitStatus.Dead) RemoveUnconsciousBodyItem(unit);
            RemoveSpecialWeapons(unit);
            foreach (var item in InventoryOf(unit).ToArray()) RemoveItem(item);
            ClearTile(unit);
            ClearUnitSelection(unit);
            _units.Remove(unit);
            _unitsById.Remove(unit.Id);
        }
        foreach (var type in resummon)
        {
            var (rule, armor) = UnitRule(type);
            var fake = TempUnit((_units.Count == 0 ? -1 : _units[^1].Id) + 1, BattleFaction.Neutral, BattleController.Ai, type, rule, armor);
            // The reference's unit is bare: never used except for recovery (not even for scoring), on the invalid position. TempUnit also gives it an AI state, which nothing reads while the outcome holds every command.
            fake.Position = null;
            fake.SavedPosition = new BattlePosition(-1, -1, -1);
            fake.ResummonedFakeCivilian = true;
            // markAsResummonedFakeCivilian also sets STATUS_IGNORE_ME: the unit is out.
            fake.Status = BattleUnitStatus.IgnoreMe;
            AddUnit(fake);
        }
        MarkChanged();
    }
}
