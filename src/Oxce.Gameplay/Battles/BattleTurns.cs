using Oxce.Core.Random;
using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// What <c>BattlescapeGame::endTurn</c> hands to the end of the battle: the save's aborted flag (<c>setAborted</c>: set for FORCE_ABORT and FORCE_LOSE),
/// <c>finishBattle</c>'s <c>abort</c> argument (true only for FORCE_ABORT; FORCE_LOSE finishes with false and no unit in the exit, which picks the lose
/// cutscene) and the count of units the debriefing treats as in the exit area (or alive). Recorded on the battle
/// (<see cref="BattleState.PendingOutcome"/>); <c>FinishBattle</c> runs the debriefing. <paramref name="Crash"/> is the briefing's end, where every alien died in the
/// crash: <c>AliensCrashState</c> goes to the debriefing and <c>finishBattle</c> never runs.
/// </summary>
internal readonly record struct BattleOutcome(bool SaveAborted, bool FinishAbort, int Count, bool Crash = false);

/// <summary>
/// What the end of a side's turn did (<see cref="BattleState.EndTurn"/>): the side and turn that follow, the units it took out, the tally its end
/// check read, whether that tally says the battle is complete (no live aliens unless the mission needs more than killing them, or no live
/// soldiers), and the pending outcome when the end check finished the battle.
/// </summary>
internal sealed record BattleTurnEnd(BattleFaction Side, int Turn, IReadOnlyList<BattleCasualty> Casualties, BattleTally Tally, bool BattleComplete,
    BattleOutcome? Outcome);

/// <summary>
/// The end of a side's turn (Phase 7 branch 6 S9): <c>BattlescapeGame::endTurn</c> (the UFO doors, the timed grenades and expiring items, the
/// terrain explosions, the fuses, the casualty check, lighting and sight, the end check for a destroyed objective and the turn limit),
/// <c>SavedBattleGame::endTurn</c> (the turret reset, the side order and the turn counter, the selection, the AI's <c>_cheating</c>, the turns-since
/// counters, hiding the units the player no longer sees, the danger flags) and <c>SavedBattleGame::prepareNewTurn</c> (fire and smoke spread and
/// their damage to the units) at the change from the neutral side to X-COM's. The reference runs these as states with the animations between them;
/// the port runs them in one call, in the reference's order. The start of a unit's turn, the environmental conditions, the reinforcements, the
/// panics and the AI turn are their own files (S10-S12, S16); <see cref="TurnEndRefusal"/> stops a side change whose scripts, data or conditions the battle cannot run.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>SpecialTileType MUST_DESTROY: the objective type of a mission that is over when every such tile is destroyed.</summary>
    private const int MustDestroyObjective = 14;

    /// <summary>ChronoTrigger FORCE_ABORT, FORCE_WIN and FORCE_WIN_SURRENDER (FORCE_LOSE is 0, and the default).</summary>
    private const int ForceAbort = 1;
    private const int ForceWin = 2;
    internal const int ForceWinSurrender = 3;

    /// <summary>The battle's finish, once the end of a turn found the battle over; null while it goes on (<c>FinishBattle</c> consumes it; the abort, the aliens' crash and the first turn's close record one too).</summary>
    internal BattleOutcome? PendingOutcome { get; private set; }

    /// <summary>
    /// The battle's end, recorded where the reference calls <c>finishBattle</c> (or goes to the aliens' crash screen): <c>setAborted</c> as the outcome says, the pending
    /// outcome and its event. <c>FinishBattle</c> consumes it; nothing else runs in the battle meanwhile (ADR 0044).
    /// </summary>
    private void RecordOutcome(BattleOutcome outcome)
    {
        PendingOutcome = outcome;
        Aborted = outcome.SaveAborted;
        Events.Add(new BattleOutcomePending(outcome.SaveAborted, outcome.FinishAbort, outcome.Count) { Crash = outcome.Crash });
        MarkChanged();
    }

    /// <summary>
    /// SavedBattleGame::isAborted: the mission was aborted (the abort window, or the turn limit's FORCE_ABORT and FORCE_LOSE). Runtime state: the pending outcome that
    /// carries it is never saved, and the next stage clears it.
    /// </summary>
    internal bool Aborted { get; set; }

    /// <summary>The side whose turn follows the current one: X-COM, then the aliens, then the neutral side.</summary>
    internal BattleFaction NextSide => Side switch
    {
        BattleFaction.Player => BattleFaction.Hostile,
        BattleFaction.Hostile => BattleFaction.Neutral,
        _ => BattleFaction.Player,
    };

    /// <summary>
    /// What stops <see cref="EndTurn"/> before it changes anything: a new-turn script, a visibility or combat script the battle cannot run, or a
    /// recovery script a waking unit or a unit that starts its turn would run, or an environmental condition the battle drew that names no item (the
    /// environment step after the side change would fail there, <see cref="EnvironmentalConditionRefusal"/>).
    /// </summary>
    internal CampaignReason? TurnEndRefusal(RuntimeContent content, BattleRestoreCampaign campaign)
    {
        if (NewTurnScriptRefusal(content) is { } newTurn) return newTurn;
        if (ReturnFromMissionScriptRefusal(content) is { } returning) return returning;
        if (AutoCombatRefusal(content) is { } autoCombat) return autoCombat;
        if (FixedOptionRefusal(content) is { } fixedOption) return fixedOption;
        var reachable = ReachableRules(content.RuntimeRules);
        if (VisibilityScriptRefusal(content, reachable.Armors) is { } visibility) return visibility;
        if (VoxelDataFault() is not null) return BattleFlowReasons.LineOfFireDataInvalid;
        if (CombatScriptRefusal(content, reachable) is { } combat) return combat;
        if (EnvironmentalConditionRefusal() is { } environment) return environment;
        var next = NextSide;
        return RecoveryScriptRefusal(content, campaign, unit => StartsNewTurn(unit, next), allStats: true) ??
            CreationScriptRefusal(content, reachable);
    }

    /// <summary>
    /// Whether <c>SavedBattleGame::endTurn</c> runs a unit's own turn processing for it when <paramref name="next"/> begins: <c>prepareNewTurn</c> for
    /// a unit of the side (a hostile unit turned neutral returns at X-COM's turn) and <c>updateUnitStats(false, true)</c> for one that began on the
    /// side (a hostile unit turned neutral at the aliens' turn). A unit that is out of the game takes no part.
    /// </summary>
    private static bool StartsNewTurn(BattleUnit unit, BattleFaction next)
    {
        if (unit.Status == BattleUnitStatus.IgnoreMe) return false;
        if (unit.Faction == BattleFaction.Neutral && unit.OriginalFaction == BattleFaction.Hostile) return next != BattleFaction.Neutral;
        return unit.Faction == next || unit.OriginalFaction == next;
    }

    /// <summary>
    /// <c>BattlescapeGame::endTurn</c> and <c>SavedBattleGame::endTurn</c> for the side whose turn it is, run to the end: the next side's turn is
    /// current afterwards (or, when the end check finished the battle, <see cref="PendingOutcome"/> is set). The caller refuses with
    /// <see cref="TurnEndRefusal"/> first. What the reference's battlescape thinks after the turn's end is the caller's: the falls the turn started
    /// (a floor that burned away) wait in <see cref="FallingUnits"/>, and a state the environment's damage queued (the self-destruct explosion of a unit
    /// it killed, which only a mod's damage type that does not ignore self-destruct allows) waits in the list for <see cref="RunStates"/>, which
    /// runs before <see cref="ResolveFalls(out bool)"/>; the next turn's environmental conditions, reinforcements, panics and the AI are the caller's
    /// (<c>NextTurnState</c> and <c>BattlescapeGame::think</c>).
    /// </summary>
    internal BattleTurnEnd EndTurn(BattleRestoreCampaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        var casualties = new List<BattleCasualty>();

        CloseUfoDoors();

        // The turn's grenades, and the items that expire, go off at the end of the side's turn (not the neutral side's).
        if (Side != BattleFaction.Neutral && ExplodeTimedItems()) casualties.AddRange(RunStates());

        // Terrain explosions: a destroyed part's explosive goes off, and what that destroys, until nothing is left to explode.
        casualties.AddRange(RunAllTerrainExplosions());

        if (Side != BattleFaction.Neutral)
            foreach (var item in _items)
                if (!OwnerIgnored(item)) FuseEndTurnUpdate(item);

        ChangeSide(campaign);
        casualties.AddRange(RunAllTerrainExplosions());

        casualties.AddRange(CheckForCasualties(null, default));

        // Fires could have been started, stopped or smoke could reveal or conceal units.
        CalculateLighting(BattleLightLayer.Fire, null, 0, true);
        RecalculateFov();

        var tally = Tally();
        BattleOutcome? outcome = null;
        if (AllObjectivesDestroyed && ObjectiveType == MustDestroyObjective) outcome = new BattleOutcome(false, false, tally.LiveSoldiers);
        else if (TurnLimit > 0 && Turn > TurnLimit)
        {
            outcome = ChronoTrigger switch
            {
                ForceAbort => new BattleOutcome(true, true, tally.InExit),
                ForceWin or ForceWinSurrender => new BattleOutcome(false, false, tally.LiveSoldiers),
                // FORCE_LOSE and any other value: force mission failure (the save is aborted, finishBattle is not told to abort).
                _ => new BattleOutcome(true, false, 0),
            };
        }
        if (outcome is { } finished)
        {
            RecordOutcome(finished);
            return new BattleTurnEnd(Side, Turn, casualties, tally, BattleComplete(tally), finished);
        }
        return new BattleTurnEnd(Side, Turn, casualties, tally, BattleComplete(tally), null);
    }

    /// <summary>SavedBattleGame::allObjectivesDestroyed.</summary>
    internal bool AllObjectivesDestroyed => ObjectiveCount > 0 && ObjectivesDestroyed == ObjectiveCount;

    /// <summary>
    /// <c>endTurn</c>'s <c>battleComplete</c>: no live aliens (a mission that wants VIPs out alive is not over with them killed) or no live soldiers.
    /// </summary>
    private bool BattleComplete(BattleTally tally)
    {
        // ESCAPE_NONE is 0.
        var killingAllAliensIsNotEnough = VipSurvivalPercentage > 0 && VipEscapeType != 0;
        return !killingAllAliensIsNotEnough && tally.LiveAliens == 0 || tally.LiveSoldiers == 0;
    }

    /// <summary>BattleItem::isOwnerIgnored: the item's owner is out of the game.</summary>
    private bool OwnerIgnored(BattleItem item) =>
        item.OwnerUnitId is { } owner && UnitById(owner) is { Status: BattleUnitStatus.IgnoreMe };

    // ---- the timed items ----

    /// <summary>
    /// The first part of <c>endTurn</c>: every item whose fuse runs out explodes (a grenade, with its carrier or its previous owner as the attacker) or
    /// is removed (any other item; a special weapon keeps its place and only loses its fuse). An item on a tile counts; so does one in a unit's
    /// inventory when its <c>explodeInventory</c> says so (2: wherever it is carried, 1: not in a hand). The grenades' explosions are pushed as
    /// <c>statePushNext</c> does (the first starts at once, each later one goes right behind the running state, so they run first, last, ..., second)
    /// and <see cref="EndTurn"/> runs them. Returns whether an explosion was pushed.
    /// </summary>
    private bool ExplodeTimedItems()
    {
        List<(BattleItem? Item, QueuedState? Explosion)>? due = null;
        var exploded = false;
        foreach (var item in _items)
        {
            if (OwnerIgnored(item)) continue;
            var rule = item.Rule;
            var tile = item.Tile;
            var unit = item.OwnerUnitId is { } owner ? UnitById(owner) : null;
            if (tile is null && unit is not null && item.FuseTimer != -1)
            {
                var explodeAnyway = item.BattleRule.Combat.ExplodeInventory;
                if (explodeAnyway >= 2 || explodeAnyway == 1 && Section(item.Slot) is not { Type: RuntimeBattleInventory.Hand }) tile = unit.Position;
            }
            if (tile is not { } at || !FuseTimeEvent(item)) continue;
            due ??= [];
            if (rule.BattleType == RuntimeBattleItem.GrenadeBattleType)
            {
                // The explosion is at the tile's centre, at the carrier's half height when it was carried.
                var height = unit is null ? 0 : unit.HeightOf(RequiredRules) / 2;
                var voxel = BattleGeometry.TileCentreVoxel(at, -Map.TerrainLevel(Map.TileIndex(at)) + height);
                due.Add((null, new ExplosionState(this, RequiredRules, ProximityAttack(BattleActionType.TriggerTimedGrenade, item, unit), voxel, voxel, null,
                    false, 0, 0)));
                exploded = true;
            }
            else
            {
                due.Add((item, null));
            }
        }
        if (due is null) return false;
        foreach (var (item, explosion) in due)
        {
            if (explosion is not null) PushNext(explosion);
            else if (item!.IsSpecialWeapon)
                // We can't remove special weapons, disable the fuse at least.
                item.SetFuseTimer(-1, item.BattleRule);
            else RemoveItem(item);
        }
        MarkChanged();
        return exploded;
    }

    /// <summary>
    /// BattleItem::fuseTimeEvent: a lit fuse at 0 whose rule keeps the default behavior and is not instant goes off, with the item's special chance
    /// (one draw). A fuse that fails to go off is set back to 1 for a set fuse type, else switched off.
    /// </summary>
    private bool FuseTimeEvent(BattleItem item)
    {
        var rule = item.BattleRule;
        if (!item.FuseEnabled || item.FuseTimer != 0 || !rule.FuseTrigger.DefaultBehavior || rule.FuseType == InstantFuseType) return false;
        if (RandomPercent(rule.Combat.SpecialChance)) return true;
        // The grenade fails to explode, or the item fails to get removed.
        item.SetFuseTimer(rule.FuseType == SetFuseType ? 1 : -1, rule);
        return false;
    }

    /// <summary>BattleItem::fuseEndTurnUpdate: a lit fuse over 0 of a default-behavior item that is not instant burns down a turn.</summary>
    private static void FuseEndTurnUpdate(BattleItem item)
    {
        var rule = item.BattleRule;
        if (item.FuseEnabled && item.FuseTimer > 0 && rule.FuseTrigger.DefaultBehavior && rule.FuseType != InstantFuseType) item.FuseTimer--;
    }

    /// <summary>
    /// The terrain explosions <c>endTurn</c> starts while the check finds a tile that holds an explosive, each run to its end with its casualties,
    /// spawns and the explosions it sets off.
    /// </summary>
    private List<BattleCasualty> RunAllTerrainExplosions()
    {
        var casualties = new List<BattleCasualty>();
        while (CheckForTerrainExplosions() is not null) casualties.AddRange(RunTerrainExplosions());
        return casualties;
    }

    // ---- SavedBattleGame::endTurn ----

    /// <summary>
    /// SavedBattleGame::endTurn: the side changes (and the fire and smoke with it when the neutral side hands over to X-COM, which also counts the
    /// turn), then the turn counters, the units' own turns (<see cref="PrepareNewTurn"/>, <see cref="UpdateUnitStats"/>) and hiding the units the
    /// player no longer sees, the danger flags and the scripts' part of the new turn. The field of view is the caller's (<c>BattlescapeGame::endTurn</c>).
    /// </summary>
    private void ChangeSide(BattleRestoreCampaign campaign)
    {
        // Reset the turret direction of every hostile and neutral unit, as it may have turned during reaction fire.
        foreach (var unit in _units)
            if (unit.OriginalFaction != BattleFaction.Player) unit.SetDirection(unit.Direction);

        switch (Side)
        {
            case BattleFaction.Player:
                LastSelectedUnitId = SelectedUnitId is { } id && UnitById(id) is { OriginalFaction: BattleFaction.Player } ? id : null;
                SelectedUnitId = null;
                UndoUnitId = null;
                Side = BattleFaction.Hostile;
                break;
            case BattleFaction.Hostile:
                SelectedUnitId = null;
                UndoUnitId = null;
                Side = BattleFaction.Neutral;
                break;
            default:
                SpreadEnvironment();
                Turn++;
                Side = BattleFaction.Player;
                // The search for a unit starts from the current selection (the neutral side's last one) when the last X-COM selection is gone,
                // and goes on while the unit found is not X-COM's. (The reference never leaves that loop when no X-COM unit can be
                // selected and the neutral unit found is the only candidate; the port takes that as no selection.)
                var chosen = SelectedUnitId is { } current ? UnitById(current) : null;
                if (LastSelectedUnitId is { } last && UnitById(last) is { } previous && IsSelectable(previous, BattleFaction.Player, false, false)) chosen = previous;
                else chosen = SelectPlayerUnit(chosen, 1, false, false, false);
                while (chosen is not null && chosen.Faction != BattleFaction.Player)
                {
                    var found = SelectPlayerUnit(chosen, 1, false, false, false);
                    chosen = ReferenceEquals(found, chosen) ? null : found;
                }
                SelectedUnitId = chosen?.Id;
                UndoUnitId = null;
                LastSelectedUnitId = null;
                break;
        }

        // From a turn past half of the cheat turn with two aliens left, or past the cheat turn, the AI gives up on hiding.
        var tally = Tally();
        if (Turn > CheatTurn / 2 && tally.LiveAliens <= 2 || Turn > CheatTurn) IsCheating = true;

        if (Side == BattleFaction.Player)
        {
            // Update the number of turns since a unit was last spotted and the number of turns the snipers' AI knows about X-COM's units.
            foreach (var unit in _units)
            {
                if (unit.Status == BattleUnitStatus.IgnoreMe) continue;
                unit.UpdateTurnsSince();
                if (IsCheating && unit.Faction == BattleFaction.Player && !unit.IsOut) unit.TurnsSinceSpotted[(int)BattleFaction.Hostile] = 0;
                // AIModule::reset: the unsaved escape and ambush time units start over.
                unit.Ai?.Classic?.Reset();
            }
        }

        // The turns-since-seen counter of the new side runs on either player's half-turn, so the aliens do not remember the places of people that
        // were briefly visible to them on the player's turn.
        var seen = (int)Side;
        foreach (var unit in _units)
            if (unit.TurnsSinceSeenBy[seen] < 255) unit.TurnsSinceSeenBy[seen]++;

        // The units' own turns, and hiding the units the player does not command (the field of view shows them again).
        var equipment = new UnitEquipment(this, RequiredRules, Seedless);
        foreach (var unit in _units)
        {
            if (unit.Status == BattleUnitStatus.IgnoreMe) continue;
            // Disclaimer: hardcoded! A hostile unit turned neutral keeps mostly as it is in the hostile and the neutral turn, and returns at X-COM's.
            if (unit.Faction == BattleFaction.Neutral && unit.OriginalFaction == BattleFaction.Hostile)
            {
                if (Side != BattleFaction.Player)
                {
                    if (Side == BattleFaction.Hostile) UpdateUnitStats(unit, tuAndEnergy: false, rest: true, equipment, campaign);
                    SetSpotted(unit, BattleFaction.Player, false);
                }
                else
                {
                    PrepareNewTurn(unit, equipment, campaign, fullProcess: true);
                    // Rewire it to attack X-COM again.
                    if (unit.Ai is { } ai) ai.TargetFaction = (int)BattleFaction.Player;
                }
                continue;
            }
            if (unit.Faction == Side) PrepareNewTurn(unit, equipment, campaign, fullProcess: true);
            else if (unit.OriginalFaction == Side) UpdateUnitStats(unit, tuAndEnergy: false, rest: true, equipment, campaign);
            if (unit.Faction != BattleFaction.Player) SetSpotted(unit, BattleFaction.Player, false);
        }

        // The danger flags are cleared after each side, as autoplay also sets them.
        for (var tile = 0; tile < Map.TileCount; tile++) Map.SetDangerous(tile, false);

        // newTurnUpdateScripts (the scripts are refused beforehand): the unconscious that wake up, and the infected that turn.
        ReviveUnconsciousUnits(noTU: false, campaign);
        ConvertInfected();

        if (Side != BattleFaction.Player) SelectedUnitId = SelectPlayerUnit(SelectedUnitId is { } chosen ? UnitById(chosen) : null, 1, false, false, false)?.Id;
        Events.Add(new BattleSideChanged(Turn, Side));
        MarkChanged();
    }

    // ---- SavedBattleGame::prepareNewTurn ----

    /// <summary>
    /// SavedBattleGame::prepareNewTurn, at the change from the neutral side to X-COM's: the fire and smoke spread, and every unit takes the damage of
    /// the fire or smoke it stood in (<c>Tile::prepareNewTurn</c>'s <c>applyEnvi</c>, then <c>BattleUnit::calculateEnviDamage</c>). A burning floor
    /// that gives way leaves its units to fall (<see cref="FallingUnits"/>); lighting and sight follow in <see cref="EndTurn"/>.
    /// </summary>
    private void SpreadEnvironment()
    {
        var smokeDamage = Depth == 0;
        SpreadFireAndSmoke(tile =>
        {
            var smoke = Map.Smoke(tile);
            var fire = Map.Fire(tile);
            if (UnitOnTile(tile) is { } standing) ApplyEnvironment(standing, smoke, fire, smokeDamage);
            var position = Map.PositionOf(tile);
            // The unconscious bodies that lie on the tile suffer as well.
            foreach (var item in _items)
                if (item.CorpseUnitId is { } body && item.Tile == position && UnitById(body) is { } lying) ApplyEnvironment(lying, smoke, fire, smokeDamage);
        });
        foreach (var unit in _units) CalculateEnvironmentDamage(unit);
    }

    /// <summary>
    /// Tile::applyEnvi: a unit on a burning tile takes the fire's damage (the smoke of the tile is the strength of the fire), except a unit that burns
    /// floors; one in smoke without fire the smoke's, a quarter of its strength plus one (above water only).
    /// </summary>
    private void ApplyEnvironment(BattleUnit unit, int smoke, int fire, bool smokeDamage)
    {
        if (fire != 0)
        {
            // Avoid setting fire elementals on fire.
            if (SpecialAbilityOf(unit) < 2 && unit.FireMaxHit < smoke) unit.FireMaxHit = smoke;
        }
        else if (smokeDamage)
        {
            // Try to knock this guy out.
            if (unit.SmokeMaxHit < smoke / 4 + 1) unit.SmokeMaxHit = smoke / 4 + 1;
        }
    }

    /// <summary>
    /// BattleUnit::calculateEnviDamage: the worst fire the unit stood in hurts it (with fire damage, and may set it alight for up to five turns scaled
    /// by its armor's resistance), then the worst smoke (with smoke damage); both are then forgotten.
    /// </summary>
    private void CalculateEnvironmentDamage(BattleUnit unit)
    {
        if (unit.FireMaxHit != 0)
        {
            unit.HitByFire = true;
            HurtByEnvironment(unit, unit.FireMaxHit, BattleDamageTypes.Fire);
            // Try to set the unit on fire.
            var armor = ArmorOf(unit);
            var resist = BattleDamageTypes.Fire.ResistType;
            var modifier = (uint)resist < (uint)armor.DamageModifiers.Count ? armor.DamageModifiers[resist] : 1f;
            if (RandomPercent((int)(40 * modifier)))
            {
                var burnTime = Random.NextInclusive(0, (int)(5.0f * modifier));
                if (unit.Fire < burnTime)
                {
                    var burningBefore = unit.Fire;
                    SetUnitFire(unit, burnTime);
                    if (unit.Fire > 0 && burningBefore == 0) Events.Add(new UnitIgnited(unit.Id, unit.Fire));
                }
            }
        }
        if (unit.SmokeMaxHit != 0) HurtByEnvironment(unit, unit.SmokeMaxHit, BattleDamageTypes.Smoke);
        unit.FireMaxHit = 0;
        unit.SmokeMaxHit = 0;
    }

    /// <summary>BattleUnit::damage(Position(0, 0, 0), ...) with no attacker: a hit from below, so the armor's under side counts.</summary>
    private void HurtByEnvironment(BattleUnit unit, int damage, RuntimeItemDamageRule type, int sideOverride = -1, int bodyPartOverride = -1)
    {
        var healthBefore = unit.Health;
        DamageUnit(unit, new BattlePosition(0, 0, 0), damage, type, default, sideOverride, bodyPartOverride);
        Events.Add(new UnitHit(unit.Id, -1, healthBefore - unit.Health, unit.Health));
    }
}

internal sealed partial class BattleUnit
{
    /// <summary>BattleUnit::getHitByFire: the unit was hurt by the environment's fire this turn. Runtime state (not saved); the unit's own turn clears it.</summary>
    public bool HitByFire { get; set; }

    /// <summary>
    /// BattleUnit's <c>_fireMaxHit</c> and <c>_smokeMaxHit</c>: the worst fire and the worst smoke the unit stood in since the environment last hurt
    /// it (<c>setEnviFire</c> and <c>setEnviSmoke</c> keep the larger). Runtime state, empty between turns.
    /// </summary>
    public int FireMaxHit { get; set; }
    public int SmokeMaxHit { get; set; }

    /// <summary>
    /// BattleUnit::updateTurnsSince: every faction's turns since it spotted the unit count up (at most 255), and the turns the snipers still know
    /// of its place count down.
    /// </summary>
    internal void UpdateTurnsSince()
    {
        for (var faction = 0; faction < TurnsSinceSpotted.Length; faction++)
            TurnsSinceSpotted[faction] = (byte)Math.Min(TurnsSinceSpotted[faction] + 1, 255);
        for (var faction = 0; faction < TurnsLeftSpottedForSnipers.Length; faction++)
            TurnsLeftSpottedForSnipers[faction] = (byte)Math.Max(TurnsLeftSpottedForSnipers[faction] - 1, 0);
    }
}
