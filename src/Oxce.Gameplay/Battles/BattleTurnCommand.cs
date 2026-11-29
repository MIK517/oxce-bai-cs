using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;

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
    /// would run (<see cref="TurnEndRefusal"/>, the recovery scripts of each later side's units, an AI-played side with a unit that could act or that a reinforcement
    /// wave at the aliens' start would give one, a wave the reference could not deploy).
    /// </summary>
    internal CampaignReason? EndTurnRefusal(int unitId, RuntimeContent content, BattleRestoreCampaign campaign)
    {
        if (Phase != BattlePhase.InProgress) return BattleSelectionReasons.Unavailable;
        if (UnitById(unitId) is not { } unit || unit.Faction != Side || unit.Status is BattleUnitStatus.Dead or BattleUnitStatus.IgnoreMe)
            return BattleFlowReasons.TurnEndUnitUnknown;
        if (TurnEndRefusal(content, campaign) is { } refusal) return refusal;
        var next = NextSide;
        // NextTurnState::determineReinforcements at the aliens' turn start (only X-COM's turn ending leads there): what its deployment would throw, and the units
        // it brings to a side the AI plays (they would act in that turn).
        var waves = next == BattleFaction.Hostile;
        // The end of X-COM's turn (fire, terrain explosions) can destroy the last objective before the waves read it: such a wave counts as one that could come.
        if (waves && ReinforcementsRefusal(campaign.Difficulty, endTurnSpan: true) is { } invalid) return invalid;
        while (!IsHumanSide(next))
        {
            if (AiTurnRefusal(next) is { } ai) return ai;
            if (waves && AiDecider is null && MayUseBrutalAi(next, null) && ReinforcementWaveBringsUnits(next, campaign.Difficulty, endTurnSpan: true))
                return BattleFlowReasons.AiTurnUnsupported;
            next = SideAfter(next);
            var started = next;
            if (RecoveryScriptRefusal(content, campaign, unit => StartsNewTurn(unit, started), allStats: true) is { } recovery) return recovery;
        }
        // A side a human plays holds units the AI controls (a wave's units, a spawn or a zombie, an alien no slot took): the run stops at the side's panics and the AI never thinks for them.
        return next != BattleFaction.Player ? HumanSideAiRefusal(next, waves, campaign.Difficulty) : null;
    }

    /// <summary>
    /// A human-played hostile or neutral side holding an AI-controlled unit that could act (<see cref="AiTurnRefusal"/>'s conditions, whatever the installed decision: the AI's turn
    /// runs for the sides no human plays), a unit in play whose death would turn it into one, a primed spawning item, or a wave that would bring one. Refused until
    /// the AI plays the AI-controlled units of a human-played side (ADR 0042).
    /// </summary>
    private CampaignReason? HumanSideAiRefusal(BattleFaction side, bool waves, int difficulty)
    {
        foreach (var unit in _units)
        {
            if (unit.Status is BattleUnitStatus.Dead or BattleUnitStatus.IgnoreMe) continue;
            // (A unit X-COM mind controls keeps its own controller in HomeController and gets it back in the side's turn: read that one.)
            if ((unit.HomeController ?? unit.Controller).Kind == BattleControllerKind.Ai && (unit.Faction == side || unit.OriginalFaction == side) ||
                HasSpawnUnit(unit) && (BattleFaction)unit.SpawnUnitFaction == side)
                return BattleFlowReasons.HumanSideAiUnitsUnsupported;
        }
        if (PrimedSpawnItem() || waves && ReinforcementWaveBringsUnits(side, difficulty, endTurnSpan: true)) return BattleFlowReasons.HumanSideAiUnitsUnsupported;
        return null;
    }

    /// <summary>A primed item that spawns a unit or infects one when it goes off at the turn's end (<c>spawnNewUnit</c> in <c>endTurn</c>'s explosions, <c>convertInfected</c>).</summary>
    private bool PrimedSpawnItem()
    {
        foreach (var item in _items)
        {
            if (item.FuseTimer < 0) continue;
            var rule = item.BattleRule;
            var combat = rule.Combat;
            if (rule.SpawnUnit.Length != 0 || combat.ZombieUnit.Length != 0 || combat.ZombieUnitsByType.Count != 0 || combat.ZombieUnitsByMaleArmor.Count != 0 ||
                combat.ZombieUnitsByFemaleArmor.Count != 0)
                return true;
        }
        return false;
    }

    /// <summary>
    /// The brutal AI is a later slice (S21 to S25), so a side it plays may not run with a unit that could act and that it would think for while no decision is installed
    /// (<see cref="AiDecider"/>; the classic decision thinks for the rest): a unit of the side that is alive or unconscious (it wakes up in its new turn, and a woken unit acts in the
    /// same turn), a unit in play whose death or infection would turn it into a unit of the side (a spawn unit), or a primed item that spawns a unit or infects one when it goes
    /// off at the turn's end (<c>spawnNewUnit</c> in <c>endTurn</c>'s explosions, <c>convertInfected</c>). A unit that could be brutal is one whose side the options make brutal and
    /// whose rule does not say otherwise, or whose rule says so; a unit that is not known (an infection, a zombie of a primed item) could be one when any rule says so.
    /// </summary>
    private CampaignReason? AiTurnRefusal(BattleFaction side)
    {
        if (AiDecider is not null) return null;
        foreach (var unit in _units)
        {
            if (unit.Status is BattleUnitStatus.Dead or BattleUnitStatus.IgnoreMe) continue;
            if ((unit.Faction == side || unit.OriginalFaction == side) && MayUseBrutalAi(side, unit.SoldierId is null ? unit.UnitRule : null, unit.SoldierId is not null)) return BattleFlowReasons.AiTurnUnsupported;
            // (A spawn unit that is no rule of the mod is no spawn unit: HasSpawnUnit.)
            if (HasSpawnUnit(unit) && (BattleFaction)unit.SpawnUnitFaction == side && RequiredRules.Units.TryGet(unit.SpawnUnit, out var spawn) &&
                MayUseBrutalAi(side, RequiredRules.Units[spawn].Value.Battle))
                return BattleFlowReasons.AiTurnUnsupported;
        }
        if (PrimedSpawnItem() && MayUseBrutalAi(side, null)) return BattleFlowReasons.AiTurnUnsupported;
        return SpawningItemMayBringBrutalUnit(side) || MindControlMakesBrutalUnit(side) ? BattleFlowReasons.AiTurnUnsupported : null;
    }

    /// <summary>
    /// An item in play (held or lying, primed or not) whose rule spawns a unit of this side: an AI unit of an earlier side of the run can prime and throw it, or its blast spawns the unit
    /// (<c>spawnNewUnit</c>), and the unit joins the side during the run, to act in its turn. A spawn faction of -1 is the thrower's, so any side could get it; a unit that is no rule of the mod
    /// spawns nothing. The up-front check cannot see the unit that does not exist yet, so the item stands for it.
    /// </summary>
    private bool SpawningItemMayBringBrutalUnit(BattleFaction side)
    {
        foreach (var item in _items)
        {
            var rule = item.BattleRule;
            if (rule.SpawnUnit.Length == 0 || !RequiredRules.Units.TryGet(rule.SpawnUnit, out var spawn)) continue;
            if (rule.SpawnUnitFaction != -1 && SpawnFaction(null, rule) != side) continue;
            if (MayUseBrutalAi(side, RequiredRules.Units[spawn].Value.Battle)) return true;
        }
        return false;
    }

    /// <summary>
    /// A unit of the side with a psi amp that could mind control a unit of another side (the psi action's victims: size 1) who would then be brutal on this side (<c>convertToFaction</c>,
    /// then <c>isBrutal</c> reads the new side's option and the unit's rule): the converted unit recovers its time units and thinks in the same turn, and the brutal think is a later slice.
    /// </summary>
    private bool MindControlMakesBrutalUnit(BattleFaction side)
    {
        var amp = false;
        foreach (var unit in _units)
            if (!unit.IsOut && unit.Faction == side && unit.OriginalFaction == side && UtilityWeapon(unit, RuntimeBattleItem.PsiAmpBattleType) is not null) { amp = true; break; }
        if (!amp) return false;
        foreach (var victim in _units)
        {
            if (victim.IsOut || victim.ArmorSize != 1 || victim.Faction == side || victim.OriginalFaction == side) continue;
            if (MayUseBrutalAi(side, victim.SoldierId is null ? victim.UnitRule : null, victim.SoldierId is not null)) return true;
        }
        return false;
    }

    /// <summary>
    /// <c>BattleUnit::isBrutal</c> for a unit of the side that has the rule (a soldier has none): the unit rule's <c>isNotBrutal</c> and <c>isBrutal</c>, else the options' brutal AI for the
    /// aliens or brutal civilians for the civilians. With no rule (a unit not known yet) any rule that says <c>isBrutal</c> counts; a soldier (<paramref name="soldier"/>) has none and only the side's option decides.
    /// </summary>
    private bool MayUseBrutalAi(BattleFaction side, RuntimeBattleUnitRule? rule, bool soldier = false)
    {
        if (rule is not null)
        {
            if (rule.IsNotBrutal) return false;
            if (rule.IsBrutal) return true;
        }
        else if (!soldier)
        {
            foreach (var known in RequiredRules.Units.Rules)
                if (known.Value.Battle.IsBrutal) return true;
        }
        var pathing = Options.Pathing;
        return side switch
        {
            BattleFaction.Hostile => pathing.BrutalAi,
            BattleFaction.Neutral => pathing.BrutalCivilians,
            _ => pathing.AutoCombat,
        };
    }

    /// <summary>
    /// <c>requestEndTurn</c> to the next human-played side's panics: <see cref="EndTurn"/> for the side on turn, then <c>NextTurnState</c> (the environmental
    /// conditions, the bug hunt check and the reinforcements) and its <c>close</c> (the live-unit end check, a pending outcome when the battle is over, the autosave request at
    /// a new X-COM turn), then the states and falls the turn left, and the panics of a human-played side. An AI-played side plays its turn (<see cref="RunAiTurn"/>, with
    /// the installed decision; with none the caller refused unless the side has nothing to do) and the run goes on to the side after it. The caller refused with <see cref="EndTurnRefusal"/> first.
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
                // The aliens' start of a turn: the reinforcements (the units they bring count in close's end check below).
                RunReinforcements(campaign.Difficulty);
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
            // The turn the AI plays ends with its own end of turn (requestEndTurn), which the loop runs next.
            RunAiTurn();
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
