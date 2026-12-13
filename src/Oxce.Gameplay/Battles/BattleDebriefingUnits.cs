using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>The survivor counts of <c>prepareDebriefing</c>: X-COM's units that are not dead, by where they stand, and the soldiers who died.</summary>
internal readonly record struct DebriefingCounts(int Survived, int Unconscious, int InExit, int InEntry, int Missing, int DeadSoldiers);

/// <summary>The units' part of <c>DebriefingState::prepareDebriefing</c> before the units loop (Phase 7 branch 7 S3).</summary>
internal sealed partial class BattleState
{
    /// <summary>
    /// The manual update of every unit's state (<c>DebriefingState.cpp:1253-1273</c>): a unit that is not out but is past its out threshold (a script or a
    /// bug left it so) falls at once, its inventory goes to the ground, and one body item per tile part it covers is dropped on its tile.
    /// </summary>
    internal void ResolveOutThresholdUnits()
    {
        foreach (var unit in _units.ToArray())
        {
            if (unit.IsOut || !unit.IsOutThresholdExceeded) continue;
            unit.InstaFalling();
            if (unit.Position is { } tile) ItemDropInventory(tile, unit, deleteFixedItems: false);
            var corpses = CorpseItems(unit);
            for (var part = unit.ArmorSize * unit.ArmorSize - 1; part >= 0; part--)
            {
                // A mod whose armor lists too few corpses would crash the reference; the part leaves no body (ADR 0041).
                if (part >= corpses.Count || corpses[part] is not { } type) continue;
                var body = AddItemOnTile(ConstructItem(RequiredRules, TakeItemId(), type), null);
                body.CorpseUnitId = unit.Id;
                Hooks.CreateItem(this, body, null);
                // itemDrop on a unit that stands on no tile does nothing: the body stays in the battle's items with no place.
                if (unit.Position is { } at) ItemDrop(at, body, updateLight: false);
            }
        }
        MarkChanged();
    }

    /// <summary>
    /// X-COM's survivors (<c>DebriefingState.cpp:1275-1333</c>): the unconscious (or mind controlled by the aliens), those in the exit and the entrance, and
    /// after an abort the missing; the dead soldiers. When every survivor is unconscious or missing, the aliens take the unconscious: they die, and only
    /// the missing count as survivors.
    /// </summary>
    internal DebriefingCounts CountSurvivors(bool aborted, int entrance, int exit)
    {
        var counts = Tally(aborted, entrance, exit, static unit => unit.Status);
        if (counts.Unconscious + counts.Missing == counts.Survived)
        {
            foreach (var unit in _units)
                if (unit.OriginalFaction == BattleFaction.Player && unit.Status != BattleUnitStatus.Dead && TakenByAliens(unit, unit.Status)) unit.InstaKill();
            MarkChanged();
        }
        return counts.Unconscious + counts.Missing == counts.Survived ? counts with { Survived = counts.Missing } : counts;
    }

    /// <summary>
    /// Whether any survivor is left as <see cref="ResolveOutThresholdUnits"/> and <see cref="CountSurvivors"/> will leave it, worked out without changing the battle
    /// (the debriefing's refusal needs it before the debriefing runs).
    /// </summary>
    internal bool AnySurvivorAfterDebriefing(bool aborted, int entrance, int exit, bool summonedRemoved = false)
    {
        var counts = Tally(aborted, entrance, exit, static unit => !unit.IsOut && unit.IsOutThresholdExceeded ? unit.Health <= 0 ? BattleUnitStatus.Dead : BattleUnitStatus.Unconscious : unit.Status, summonedRemoved);
        return (counts.Unconscious + counts.Missing == counts.Survived ? counts.Missing : counts.Survived) != 0;
    }

    private DebriefingCounts Tally(bool aborted, int entrance, int exit, Func<BattleUnit, BattleUnitStatus> statusOf, bool skipSummoned = false)
    {
        int survived = 0, unconscious = 0, inExit = 0, inEntry = 0, missing = 0, dead = 0;
        foreach (var unit in _units)
        {
            // finishBattle removes the summoned X-COM units before the count, which the refusal (asked before the removal) leaves out.
            if (unit.OriginalFaction != BattleFaction.Player || skipSummoned && unit.SummonedPlayerUnit) continue;
            var status = statusOf(unit);
            if (status == BattleUnitStatus.Dead)
            {
                dead++;
                continue;
            }
            if (TakenByAliens(unit, status)) unconscious++;
            else if (InExitArea(unit, exit)) inExit++;
            else if (InExitArea(unit, entrance)) inEntry++;
            // If aborted, a conscious unit that is on neither area is missing in action.
            else if (aborted) missing++;
            survived++;
        }
        return new DebriefingCounts(survived, unconscious, inExit, inEntry, missing, dead);
    }

    /// <summary>An unconscious unit, one the aliens control, or an ignored one (from a previous stage) that is stunned past its health: it is not up.</summary>
    private static bool TakenByAliens(BattleUnit unit, BattleUnitStatus status) =>
        status == BattleUnitStatus.Unconscious || unit.Faction == BattleFaction.Hostile ||
        status == BattleUnitStatus.IgnoreMe && unit.StunLevel >= unit.Health;

    /// <summary>
    /// <c>DebriefingState.cpp:1460-1476</c>: the only survivor is the lone survivor if soldiers died and it never fired on a friend, and an iron man if none
    /// died (only one soldier went).
    /// </summary>
    internal void MarkLoneSurvivor(int survivors, int deadSoldiers)
    {
        if (survivors != 1) return;
        foreach (var unit in _units)
        {
            if (unit.Status == BattleUnitStatus.Dead || unit.OriginalFaction != BattleFaction.Player) continue;
            var friendlyFired = unit.Statistics.Kills.Any(static kill => kill.Faction == (int)BattleFaction.Player);
            if (!friendlyFired && deadSoldiers != 0)
            {
                unit.Statistics = unit.Statistics with { LoneSurvivor = true };
                break;
            }
            if (deadSoldiers == 0) unit.Statistics = unit.Statistics with { IronMan = true };
        }
        MarkChanged();
    }

    /// <summary>
    /// The zombie-like units become what they spawn (<c>DebriefingState.cpp:1518-1555</c>): each hostile unit with a spawn unit that is up (or ignored, from a
    /// previous stage) is converted, and the new unit takes the faction the old one had by then (a mind controlled zombie stays ours). The old unit counts as no
    /// kill. A conversion that spawns nothing (the old unit stands on no tile, or another unit stands on it) would dereference a null unit in the reference;
    /// the port leaves it unconverted (ADR 0044).
    /// </summary>
    internal void TransformSpawningUnits()
    {
        var waiting = _units.Where(unit => HasSpawnUnit(unit) && (!unit.IsOut || unit.Status == BattleUnitStatus.IgnoreMe) &&
            unit.OriginalFaction == BattleFaction.Hostile).ToArray();
        foreach (var unit in waiting)
        {
            var faction = unit.Faction;
            if (unit.Status == BattleUnitStatus.IgnoreMe)
            {
                // The simplified handling for a unit of the previous stage: a new unit that stands on no tile.
                var spawned = (BattleFaction)unit.SpawnUnitFaction;
                var (rule, armor) = UnitRule(unit.SpawnUnit);
                var created = TempUnit((_units.Count == 0 ? -1 : _units[^1].Id) + 1, spawned, spawned == BattleFaction.Player ? BattleController.Human(0) : BattleController.Ai,
                    unit.SpawnUnit, rule, armor, CampaignLink?.Difficulty ?? 0, summoned: spawned == BattleFaction.Player);
                AddUnit(created);
                created.Faction = faction;
            }
            else if (ConvertUnit(unit) is { } converted) converted.Faction = faction;
            // killedBy(FACTION_HOSTILE) skips counting the unit as a kill.
            unit.KilledBy = (int)BattleFaction.Hostile;
        }
        if (waiting.Length != 0) MarkChanged();
    }
}
