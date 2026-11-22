using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The end turn command (Phase 7 branch 6 S11): <c>BattlescapeGame::requestEndTurn</c> to <c>NextTurnState::close</c> and the panics, over every side change
/// up to the next side a human plays. A side the AI plays is run through with nothing to do (<see cref="EndTurnRefusal"/> stops a command that would give it a
/// unit that could act: the AI's turn is a later slice); a human-played side (X-COM, or a hostile or neutral side a player slot controls) stops the run, after its
/// units' panics, which are handled before its first command (ADR 0042).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary><c>Options::autosaveFrequency</c>'s default: a new X-COM turn that is a multiple of it asks the host to save (the first turn's request is the client's).</summary>
    internal const int AutosaveFrequency = 5;

    /// <summary>The side after <paramref name="side"/>: X-COM, then the aliens, then the neutral side.</summary>
    private static BattleFaction SideAfter(BattleFaction side) => side switch
    {
        BattleFaction.Player => BattleFaction.Hostile,
        BattleFaction.Hostile => BattleFaction.Neutral,
        _ => BattleFaction.Player,
    };

    /// <summary>Whether a human plays the side: X-COM always, any other side when a player slot controls a unit that began on it.</summary>
    internal bool IsHumanSide(BattleFaction side)
    {
        if (side == BattleFaction.Player) return true;
        foreach (var unit in _units)
            if (unit.OriginalFaction == side && unit.Controller.Kind == BattleControllerKind.Player) return true;
        return false;
    }

    /// <summary>
    /// The end turn command's checks, made before anything changes: the unit is a live unit of the side on turn, and nothing stops any side change the command
    /// would run (<see cref="TurnEndRefusal"/>, the recovery scripts of each later side's units, an AI-played side with a unit that could act, a reinforcement wave
    /// that could deploy at the aliens' start).
    /// </summary>
    internal CampaignReason? EndTurnRefusal(int unitId, RuntimeContent content, BattleRestoreCampaign campaign)
    {
        if (Phase != BattlePhase.InProgress) return BattleSelectionReasons.Unavailable;
        if (UnitById(unitId) is not { } unit || unit.Faction != Side || unit.Status is BattleUnitStatus.Dead or BattleUnitStatus.IgnoreMe)
            return BattleFlowReasons.TurnEndUnitUnknown;
        if (TurnEndRefusal(content, campaign) is { } refusal) return refusal;
        var next = NextSide;
        // NextTurnState::determineReinforcements at the aliens' turn start (only X-COM's turn ending leads there).
        if (next == BattleFaction.Hostile && ReinforcementWaveCouldDeploy(campaign.Difficulty)) return BattleFlowReasons.ReinforcementsUnsupported;
        while (!IsHumanSide(next))
        {
            if (AiTurnRefusal(next) is { } ai) return ai;
            next = SideAfter(next);
            var started = next;
            if (RecoveryScriptRefusal(content, campaign, unit => StartsNewTurn(unit, started), allStats: true) is { } recovery) return recovery;
        }
        // The panics of the human-played side the run stops at (statuses not known yet: any live unit of the side may panic).
        return HostilePanicRefusal(next, statusKnown: false);
    }

    /// <summary>
    /// The AI's turn is a later slice, so a side it plays may not run with a unit that could act: a unit of the side that is alive or unconscious (it wakes up in
    /// its new turn, and a woken unit acts in the same turn), a unit in play whose death or infection would turn it into a unit of the side (a spawn unit), or a
    /// primed item that spawns a unit or infects one when it goes off at the turn's end (<c>spawnNewUnit</c> in <c>endTurn</c>'s explosions, <c>convertInfected</c>).
    /// </summary>
    private CampaignReason? AiTurnRefusal(BattleFaction side)
    {
        foreach (var unit in _units)
        {
            if (unit.Status is BattleUnitStatus.Dead or BattleUnitStatus.IgnoreMe) continue;
            if (unit.Faction == side || unit.OriginalFaction == side) return BattleFlowReasons.AiTurnUnsupported;
            if (HasSpawnUnit(unit) && (BattleFaction)unit.SpawnUnitFaction == side) return BattleFlowReasons.AiTurnUnsupported;
        }
        foreach (var item in _items)
        {
            if (item.FuseTimer < 0) continue;
            var rule = item.BattleRule;
            var combat = rule.Combat;
            if (rule.SpawnUnit.Length != 0 || combat.ZombieUnit.Length != 0 || combat.ZombieUnitsByType.Count != 0 || combat.ZombieUnitsByMaleArmor.Count != 0 ||
                combat.ZombieUnitsByFemaleArmor.Count != 0)
                return BattleFlowReasons.AiTurnUnsupported;
        }
        return null;
    }

    /// <summary>
    /// A flight through a door of a hostile side a human plays would run <c>unitOpensDoor</c>'s reserve for the hostile side, which is the AI slice's
    /// (<c>battle.hostile-reserve-unsupported</c>), after the flight began. So the command (or the load) is refused instead when such a unit could flee on a map with a door:
    /// with <paramref name="statusKnown"/>, one that is panicking now; else any live unit that began on the side (its panic is rolled in the command).
    /// </summary>
    internal CampaignReason? HostilePanicRefusal(BattleFaction side, bool statusKnown)
    {
        if (side != BattleFaction.Hostile || !IsHumanSide(side)) return null;
        var anyone = false;
        foreach (var unit in _units)
        {
            if (unit.Faction != BattleFaction.Hostile || unit.OriginalFaction != BattleFaction.Hostile || unit.IsOut) continue;
            if (!statusKnown || unit.Status == BattleUnitStatus.Panicking) anyone = true;
        }
        if (!anyone) return null;
        for (var tile = 0; tile < Map.TileCount; tile++)
            for (var part = BattleTilePart.WestWall; part <= BattleTilePart.ObjectPart; part++)
                if (Map.IsDoor(tile, part)) return BattleHostReasons.HostileReserveUnsupported;
        return null;
    }

    /// <summary>
    /// NextTurnState::determineReinforcements' pre-requisite (see the first turn's check): a wave of the battle's reinforcements deployment that passes its
    /// difficulty range and its trigger (the objectives, the turns or the turn range) at the current turn could deploy; whether its odds then hold is left out, so
    /// that no draw is spent on a refusal. The runs of a wave so far are 0 until the reinforcements are ported.
    /// </summary>
    internal bool ReinforcementWaveCouldDeploy(int difficulty)
    {
        if (ReinforcementsDeployment.Length == 0 || !RequiredRules.AlienDeployments.TryGet(ReinforcementsDeployment, out var handle)) return false;
        foreach (var wave in RequiredRules.AlienDeployments[handle].Value.Battle.Reinforcements)
        {
            if (difficulty < wave.MinimumDifficulty || difficulty > wave.MaximumDifficulty) continue;
            if (wave.ObjectiveDestroyed)
            {
                if (ObjectiveCount <= 0 || ObjectivesDestroyed != ObjectiveCount) continue;
            }
            else if (wave.Turns.Count != 0)
            {
                if (!wave.Turns.Contains(Turn)) continue;
            }
            else if (Turn < wave.MinimumTurn || wave.MaximumTurn != -1 && Turn > wave.MaximumTurn)
            {
                continue;
            }
            // The reference draws a wave's odds before it looks at the runs, so only a wave that spends no draw (odds of 100 or more) is skipped here.
            if (wave.MaximumRuns != -1 && wave.MaximumRuns <= 0 && wave.ExecutionOdds >= 100) continue;
            return true;
        }
        return false;
    }

    /// <summary>
    /// <c>requestEndTurn</c> to the next human-played side's panics: <see cref="EndTurn"/> for the side on turn, then <c>NextTurnState</c> (the environmental
    /// conditions; the reinforcements are S12's) and its <c>close</c> (the live-unit end check, a pending outcome when the battle is over, the autosave request at
    /// a new X-COM turn), then the states and falls the turn left, and the panics of a human-played side. An AI-played side's turn is empty (the caller refused
    /// otherwise) and the run goes on to the side after it. The caller refused with <see cref="EndTurnRefusal"/> first.
    /// </summary>
    internal void RunEndTurn(BattleRestoreCampaign campaign)
    {
        while (true)
        {
            var end = EndTurn(campaign);
            if (end.Outcome is not null)
            {
                // endTurn returned before NextTurnState: the battle is over, with what the turn started settled.
                RunStates();
                return;
            }
            // NextTurnState is pushed at every side's start but the neutral side's, which it follows only when the battle is complete.
            if (Side != BattleFaction.Neutral || end.BattleComplete)
            {
                ApplyEnvironmentalConditions();
                // NextTurnState's constructor, at X-COM's turn: the bug hunt check.
                if (Side == BattleFaction.Player) CheckBugHuntMode();
                if (CloseTurn())
                {
                    RunStates();
                    return;
                }
                if (Side == BattleFaction.Player && Turn % AutosaveFrequency == 0)
                    Events.Add(new CampaignSaveRequested(CampaignSaveKind.BattleTurnOne, Turn));
            }
            // The battlescape thinks again: the deaths and the falls first.
            RunStates();
            ResolveFalls(out _);
            if (IsHumanSide(Side))
            {
                HandlePanics(Side);
                return;
            }
        }
    }

    /// <summary>
    /// <c>NextTurnState::close</c>'s end check on a fresh tally: no live aliens (unless the objective is to destroy something or the mission wants VIPs out alive)
    /// or no live soldiers finishes the battle, which records the pending outcome (<c>finishBattle(false, liveSoldiers)</c>). True when it did.
    /// </summary>
    private bool CloseTurn()
    {
        var tally = Tally();
        var killingAllAliensIsNotEnough = ObjectiveType == MustDestroyObjective || VipSurvivalPercentage > 0 && VipEscapeType != 0;
        if (!(!killingAllAliensIsNotEnough && tally.LiveAliens == 0 || tally.LiveSoldiers == 0)) return false;
        var outcome = new BattleOutcome(false, false, tally.LiveSoldiers);
        PendingOutcome = outcome;
        Events.Add(new BattleOutcomePending(false, false, tally.LiveSoldiers));
        MarkChanged();
        return true;
    }
}
