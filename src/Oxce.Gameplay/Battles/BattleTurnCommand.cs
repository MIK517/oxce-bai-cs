using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The end turn command (Phase 7 branch 6 S11): <c>BattlescapeGame::requestEndTurn</c> to <c>NextTurnState::close</c> and the panics, over every side change
/// up to the next side a human plays. A side the AI plays takes its turn (<see cref="RunAiTurn"/>, with the classic or the brutal AI by the unit's rules); a human-played
/// side (X-COM, or a hostile or neutral side a player slot controls) stops the run, after its units' panics, which are handled before its first command (ADR 0042), and,
/// for a hostile or neutral side, after the turn of its AI-controlled units (a wave's units, a spawn or a zombie, an alien no slot took).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>The side after <paramref name="side"/>: X-COM, then the aliens, then the neutral side.</summary>
    private static BattleFaction SideAfter(BattleFaction side) => side switch
    {
        BattleFaction.Player => BattleFaction.Hostile,
        BattleFaction.Hostile => BattleFaction.Neutral,
        _ => BattleFaction.Player,
    };

    /// <summary>
    /// Whether a human plays the side: X-COM always, any other side while a player slot controls a unit that is on it now and is not out (a side whose slot units are all dead, down or
    /// held by another side has nobody to send its end turn command, so the AI plays it). <c>BattlescapeGame::think</c> gives every side but X-COM's to the AI, whoever holds its units.
    /// </summary>
    internal bool IsHumanSide(BattleFaction side)
    {
        if (side == BattleFaction.Player) return true;
        foreach (var unit in _units)
            if (unit.Faction == side && !unit.IsOut && unit.Controller.Kind == BattleControllerKind.Player) return true;
        return false;
    }

    /// <summary>
    /// The end turn command's checks, made before anything changes: the unit is a live unit of the side on turn, and nothing stops any side change the command
    /// would run (<see cref="TurnEndRefusal"/>, the recovery scripts of each later side's units, a wave the reference could not deploy).
    /// </summary>
    internal CampaignReason? EndTurnRefusal(int unitId, RuntimeContent content, BattleRestoreCampaign campaign)
    {
        if (Phase != BattlePhase.InProgress) return BattleSelectionReasons.Unavailable;
        if (UnitById(unitId) is not { } unit || unit.Faction != Side || unit.Status is BattleUnitStatus.Dead or BattleUnitStatus.IgnoreMe)
            return BattleFlowReasons.TurnEndUnitUnknown;
        if (TurnEndRefusal(content, campaign) is { } refusal) return refusal;
        var next = NextSide;
        // NextTurnState::determineReinforcements at the aliens' turn start (only X-COM's turn ending leads there): what its deployment would throw.
        // The end of X-COM's turn (fire, terrain explosions) can destroy the last objective before the waves read it: such a wave counts as one that could come.
        if (next == BattleFaction.Hostile && ReinforcementsRefusal(campaign.Difficulty, endTurnSpan: true) is { } invalid) return invalid;
        return null;
    }

    /// <summary>
    /// <c>requestEndTurn</c> to the next human-played side's panics: <see cref="EndTurn"/> for the side on turn, then <c>NextTurnState</c> (the environmental
    /// conditions, the bug hunt check and the reinforcements) and its <c>close</c> (the live-unit end check, a pending outcome when the battle is over, the autosave request at
    /// a new X-COM turn), then the states and falls the turn left, and the panics of a human-played side. An AI-played side plays its turn (<see cref="RunAiTurn"/>, with
    /// the installed decision, else the brutal or the classic AI by the unit) and the run goes on to the side after it; a human-played hostile or neutral side's AI-controlled
    /// units play theirs after the panics (<see cref="RunAiUnitsOfHumanSide"/>). The caller refused with <see cref="EndTurnRefusal"/> first.
    /// </summary>
    internal void RunEndTurn(BattleRestoreCampaign campaign)
    {
        // requestEndTurn starts with cancelCurrentAction: no aim a skill left outlives the turn.
        EndSkillAims();
        RunSideChanges(campaign);
        // A request the run left (battleAutoEnd: X-COM's new turn began with a death that ended the mission, or the objective of a destroy mission fell during a turn nobody was left to end)
        // belongs to a side nobody ends here: only X-COM's request is answered, by the runtime once the command is over.
        if (Side != BattleFaction.Player) EndTurnRequested = false;
    }

    /// <summary>
    /// <c>BattlescapeGame::endTurn</c>: <c>_endTurnRequested</c> stays set until the function has run, so a request its own deaths make (battleAutoEnd) asks for nothing more; the panics,
    /// the AI's turn and everything after it are in front of a state list of their own, where a request is a new one.
    /// </summary>
    private BattleTurnEnd EndTurnRequesting(BattleRestoreCampaign campaign)
    {
        EndTurnRequested = true;
        try
        {
            return EndTurn(campaign);
        }
        finally
        {
            EndTurnRequested = false;
        }
    }

    private void RunSideChanges(BattleRestoreCampaign campaign)
    {
        while (true)
        {
            var end = EndTurnRequesting(campaign);
            if (end.Outcome is not null)
            {
                // endTurn returned before NextTurnState: the battle is over, with what the turn started settled.
                RunStates();
                return;
            }
            // NextTurnState is pushed at every side's start but the neutral side's, which it follows only when the battle is complete.
            if (Side != BattleFaction.Neutral || end.BattleComplete)
            {
                Events.Add(new NextTurnScreenPushed(Turn, Side));
                // (a battle that auto-ended with every alien down skips the conditions and the reinforcements)
                if (!AllEnemiesNeutralized) ApplyEnvironmentalConditions();
                // NextTurnState's constructor, at X-COM's turn: the bug hunt check, then the battlescape's message when the mode is on.
                if (Side == BattleFaction.Player)
                {
                    CheckBugHuntMode();
                    if (BughuntMode) Events.Add(new BugHuntModeActive());
                }
                // The aliens' start of a turn: the reinforcements (the units they bring count in close's end check below).
                if (!AllEnemiesNeutralized) RunReinforcements(campaign.Difficulty);
                if (CloseTurn())
                {
                    RunStates();
                    return;
                }
                // NextTurnState::close: a new X-COM turn that is a multiple of Options::autosaveFrequency asks the host to save (the first turn's request is the client's). A
                // frequency of 0 divides by zero in the reference; the battle asks for no save then (ADR 0042).
                if (Side == BattleFaction.Player && Options.AutosaveFrequency != 0 && Turn % Options.AutosaveFrequency == 0)
                    Events.Add(new CampaignSaveRequested(CampaignSaveKind.BattleTurnOne, Turn));
            }
            // The battlescape thinks again: the deaths and the falls first.
            RunStates();
            ResolveFalls(raise: true);
            if (IsHumanSide(Side))
            {
                HandlePanics(Side);
                if (Side != BattleFaction.Player)
                {
                    RunAiUnitsOfHumanSide();
                    // The run can leave the side with no live unit of its human (a blast of its own AI units): nobody could end its turn, so it ends here.
                    if (!IsHumanSide(Side)) continue;
                }
                return;
            }
            // The turn the AI plays ends with its own end of turn (requestEndTurn), which the loop runs next.
            RunAiTurn();
        }
    }

    /// <summary>
    /// The AI's turn for the AI-controlled units of a hostile or neutral side a human plays (the reference has no such side; ADR 0042): the units a wave brought, a spawn or a zombie
    /// made, or an alien no slot took think and act after the side's panics, as they would on a side the AI plays, and the units a slot controls are left to their player. The turn does
    /// not end: the human's commands do. The selection is the human's again afterwards.
    /// </summary>
    private void RunAiUnitsOfHumanSide()
    {
        var selected = SelectedUnitId;
        AiUnitsOnly = true;
        try
        {
            SelectedUnitId = null;
            RunAiTurn();
        }
        finally
        {
            AiUnitsOnly = false;
            // The human's again: the earlier selection when it is still a live unit a human controls (the side change and the panics may have selected an AI unit, and the run may
            // have killed one), else the side's first unit a human controls.
            var keep = selected is { } id && UnitById(id) is { } unit && unit.Faction == Side && !unit.IsOut && unit.Controller.Kind == BattleControllerKind.Player ? unit : null;
            foreach (var other in _units)
                if (keep is null && other.Faction == Side && !other.IsOut && other.Controller.Kind == BattleControllerKind.Player) keep = other;
            SelectedUnitId = keep?.Id;
        }
    }

    /// <summary>
    /// <c>NextTurnState::close</c>'s end check on a fresh tally: no live aliens (unless the objective is to destroy something or the mission wants VIPs out alive)
    /// or no live soldiers finishes the battle, which records the pending outcome (<c>finishBattle(false, liveSoldiers)</c>). True when it did.
    /// </summary>
    private bool CloseTurn()
    {
        var tally = Tally();
        ResolveAllEnemiesNeutralized(ref tally);
        var killingAllAliensIsNotEnough = ObjectiveType == MustDestroyObjective || VipSurvivalPercentage > 0 && VipEscapeType != 0;
        if (!(!killingAllAliensIsNotEnough && tally.LiveAliens == 0 || tally.LiveSoldiers == 0)) return false;
        RecordOutcome(new BattleOutcome(false, false, tally.LiveSoldiers));
        return true;
    }
}
