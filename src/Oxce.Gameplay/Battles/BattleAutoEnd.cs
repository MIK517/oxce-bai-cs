using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The user option <c>battleAutoEnd</c> (Phase 7 branch 8 S19j): <c>BattlescapeGame::autoEndBattle</c>, called from the end of a <c>UnitDieBState</c> on X-COM's turn, from a mind
/// control under <c>allowPsionicCapture</c> and from the last objective of a destroy mission, and <c>requestEndTurn</c> behind it. The reference defers the end of the turn
/// until the list of states runs dry (<c>statePushBack(0)</c>); the port's commands run their states to the end, so the request waits in <see cref="EndTurnRequested"/> and the
/// runtime ends the turn once the command is over (<see cref="BattleRuntime"/>). The fatal wounds window (<c>ConfirmEndMissionState</c>) is the client's: the port raises
/// <see cref="EndMissionConfirmationAsked"/> and waits, and the <see cref="EndTurn"/> command is the window's OK button.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>The deaths that follow the one <see cref="RunDeaths"/> runs (states the reference has in front of the list by then).</summary>
    private int _deathsBehind;

    /// <summary>The walk that is running, as <c>UnitWalkBState::cancel</c> (it is not a state of <c>_states</c>: the walk runs to its end inside its command).</summary>
    private Action? _walkCancel;

    /// <summary>Called at the end of each step of a walk: the seam of the walk's cancel test (a rule that takes a unit out mid-walk is not reachable otherwise).</summary>
    internal Action<BattleUnit>? AfterWalkStep { get; set; }

    /// <summary><c>BattlescapeGame::_endTurnRequested</c>: the end of the turn is asked for and not yet run. Runtime state, never saved.</summary>
    internal bool EndTurnRequested { get; set; }

    /// <summary><c>BattlescapeGame::_endConfirmationHandled</c>: the fatal wounds window was raised for this end of the mission.</summary>
    internal bool EndConfirmationHandled { get; private set; }

    /// <summary>
    /// <c>BattlescapeGame::_allEnemiesNeutralized</c>: <see cref="AutoEndBattle"/> found no live alien, so the battle ends whatever happens before the end check
    /// (<c>NextTurnState::close</c> counts no alien then and takes the revived ones; the next turn's conditions and reinforcements and a carried fuse's explosion are skipped).
    /// Runtime state, never saved.
    /// </summary>
    internal bool AllEnemiesNeutralized { get; private set; }

    /// <summary>
    /// <c>BattlescapeGame::autoEndBattle</c>: with the option on, a mission that is over (no live aliens, or no live soldiers, or every objective of a destroy mission destroyed)
    /// ends X-COM's turn. A mission that wants its VIPs out alive is not over with the aliens down.
    /// </summary>
    internal void AutoEndBattle(int frontIndex = 1)
    {
        if (!Options.AutoEnd) return;
        if (VipSurvivalPercentage > 0 && VipEscapeType != 0) return;
        bool end;
        var askForConfirmation = false;
        if (ObjectiveType == MustDestroyObjective)
        {
            end = AllObjectivesDestroyed;
        }
        else
        {
            var tally = Tally();
            end = tally.LiveAliens == 0 || tally.LiveSoldiers == 0;
            if (tally.LiveAliens == 0)
            {
                AllEnemiesNeutralized = true;
                askForConfirmation = true;
            }
        }
        if (!end) return;
        SelectedUnitId = null;
        CancelCurrentAction(frontIndex);
        RequestEndTurn(askForConfirmation);
    }

    /// <summary>
    /// What stops a command of a battle with <see cref="BattleOptions.AutoEnd"/> on before it changes anything: the end of the turn it may lead to would be refused
    /// (<see cref="TurnEndRefusal"/>, a wave the reference could not deploy), and a command that ends the battle on the spot has no way to refuse afterwards.
    /// </summary>
    internal CampaignReason? AutoEndRefusal(RuntimeContent content, BattleRestoreCampaign campaign)
    {
        if (TurnEndRefusal(content, campaign) is { } refusal) return refusal;
        return ReinforcementsRefusal(campaign.Difficulty, endTurnSpan: true);
    }

    /// <summary>The end of <c>UnitDieBState::think</c>: on X-COM's turn a unit that went out may end the mission.</summary>
    internal void AutoEndAfterDeath(int frontIndex = 1)
    {
        if (Side == BattleFaction.Player) AutoEndBattle(frontIndex);
    }

    /// <summary>
    /// <c>BattlescapeGame::cancelCurrentAction(true)</c> and then <c>requestEndTurn</c>'s own <c>cancelCurrentAction()</c>, as <see cref="AutoEndBattle"/> calls them after the death state
    /// popped: the forced call always ends the targeting (the skill aims), the unforced one cancels the state in front (a burst of shots stops once the aliens are all down, a walk drops the
    /// rest of its path), unless another death is still in front of it (its cancel does nothing). <paramref name="frontIndex"/> is where that state stands in the list: 1 while the running
    /// death is still its first, 0 once it popped.
    /// </summary>
    private void CancelCurrentAction(int frontIndex)
    {
        EndSkillAims();
        if (_deathsBehind > 0) return;
        if (_states.Count > frontIndex) _states[frontIndex].Cancel();
        else _walkCancel?.Invoke();
    }

    /// <summary>
    /// <c>BattlescapeGame::requestEndTurn</c>: with a confirmation asked and soldiers with fatal wounds left, the window is raised once and the turn goes on; otherwise the end of
    /// the turn is requested once.
    /// </summary>
    private void RequestEndTurn(bool askForConfirmation)
    {
        if (askForConfirmation)
        {
            if (EndConfirmationHandled) return;
            var wounded = 0;
            foreach (var unit in _units)
                if (unit.OriginalFaction == BattleFaction.Player && unit.Status != BattleUnitStatus.Dead && unit.FatalWounds.Sum() > 0) wounded++;
            if (wounded > 0)
            {
                Events.Add(new EndMissionConfirmationAsked(wounded));
                EndConfirmationHandled = true;
                return;
            }
        }
        EndTurnRequested = true;
    }

    /// <summary>
    /// <c>NextTurnState::close</c> after <see cref="AutoEndBattle"/> found no live alien: nobody counts as alive (the decision to end was made), the hostile units that were revived
    /// meanwhile join X-COM (the debriefing recovers them), and the flag is reset for the next stage.
    /// </summary>
    private void ResolveAllEnemiesNeutralized(ref BattleTally tally)
    {
        if (!AllEnemiesNeutralized) return;
        tally = tally with { LiveAliens = 0 };
        foreach (var unit in _units)
            if (unit.OriginalFaction == BattleFaction.Hostile && !unit.IsOut) ChangeFaction(unit, BattleFaction.Player);
        AllEnemiesNeutralized = false;
    }
}
