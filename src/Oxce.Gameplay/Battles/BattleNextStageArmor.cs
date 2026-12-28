using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The armor transformation of <c>BattlescapeGenerator::nextStage</c> (<c>BattlescapeGenerator.cpp:556-592</c>, Phase 7 branch 7 S8a): the new stage's environment turns the armor an X-COM unit wears into
/// another one. No armor replacement (that is done only before the first stage).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>
    /// Each unit that began on X-COM's side and wears an armor the environment transforms changes it. A soldier: the geoscape soldier's armor changes too, which is recorded in
    /// <see cref="SoldierArmors"/> (the campaign applies it to the soldier, remembering the armor it wore as <c>transformedArmor</c> if none is remembered yet, when the stage is adopted);
    /// <c>updateArmorFromSoldier</c> with the next-stage form, then the special built-in weapons removed and made again. Any other unit (a tank):
    /// <c>updateArmorFromNonSoldier</c> with the next-stage form. A target the catalog lacks refuses as the reference's <c>getArmor</c> without the required flag would crash.
    /// </summary>
    /// <summary>
    /// What the stage change keeps of the live units that a restore from a save does not: <c>_specab</c> after an earlier stage's armor change (<c>nextStage</c> runs on the live units, which the reference does not
    /// reload). The other live-only unit state is rebuilt by the constructor or cleared by the stage (<c>BattleUnit::prepareNewTurn</c>'s resets, the visible lists and the spotted counters).
    /// </summary>
    internal void TakeLiveUnitState(BattleState live)
    {
        foreach (var unit in _units)
            if (live.UnitById(unit.Id) is { } theirs) (unit.SpecialAbilityAfterArmorChange, unit.LeeroyJenkins) = (theirs.SpecialAbilityAfterArmorChange, theirs.LeeroyJenkins);
    }

    internal void TransformNextStageArmors(IReadOnlyDictionary<string, string> transformations, Func<int, BattleSoldier?> soldiers, UnitEquipment equipment)
    {
        ArgumentNullException.ThrowIfNull(transformations);
        ArgumentNullException.ThrowIfNull(soldiers);
        ArgumentNullException.ThrowIfNull(equipment);
        foreach (var unit in _units.ToArray())
        {
            if (unit.OriginalFaction != BattleFaction.Player || !transformations.TryGetValue(unit.ArmorId, out var target)) continue;
            var armor = RequiredRules.Armors.TryGet(target, out var handle) ? RequiredRules.Armors[handle].Value
                : throw new MapGenerationException($"Armor transformation target {target} does not exist.");
            if (unit.SoldierId is { } soldierId)
            {
                var soldier = soldiers(soldierId) ?? throw new MapGenerationException($"Battle unit {unit.Id} is soldier {soldierId}, which the campaign does not have.");
                ChangeSoldierArmor(soldierId, target, transformed: true);
                var original = unit.OriginalArmorId.Length != 0 ? unit.OriginalArmorId : unit.ArmorId;
                unit.UpdateArmorFrom(SoldierUnit(unit.Id, soldier, target, armor, original), this);
                // Remove the old special built-in weapons and replace them with fresh ones (a limited-use weapon has full ammo again).
                equipment.ReplaceSpecialWeapons(unit, null, soldier.SoldierType);
            }
            else
            {
                var rule = unit.UnitRule ?? throw new MapGenerationException($"Battle unit {unit.Id} has no unit rule '{unit.UnitType}' to change its armor from.");
                var fresh = NewUnit(unit.Id, unit.OriginalFaction, unit.Controller, unit.UnitType, rule, armor, 0);
                // prepareBannedFlag(sc), which the constructor leaves to its caller here.
                fresh.BannedInNextStage = BannedInNextStage(target);
                unit.UpdateArmorFrom(fresh, this);
            }
        }
        MarkChanged();
    }
}

internal sealed partial class BattleUnit
{
    /// <summary>
    /// The special ability after a next-stage armor change (the armor's alone), or null while it is the constructor's (the armor's, else the unit rule's); not saved, as in the reference, but carried from stage to stage
    /// (<see cref="BattleState.TakeLiveUnitState"/>), because the reference's stage change never reloads the units.
    /// </summary>
    internal int? SpecialAbilityAfterArmorChange { get; set; }

    /// <summary>
    /// <c>updateArmorFromSoldier</c> and <c>updateArmorFromNonSoldier</c> with <c>nextStage</c> set, on this unit, from the unit the constructor makes for the new armor: the armor, its size, movement,
    /// move costs, vision, statistics, sides (full again), recolor and banned flag take the new unit's; time units and energy are full, health and mana stay up to the new maxima, and the rest of
    /// the unit (morale, stun, wounds, position, inventory) is as it was.
    /// </summary>
    internal void UpdateArmorFrom(BattleUnit fresh, BattleState battle)
    {
        if (OriginalArmorId.Length == 0 && fresh.OriginalArmorId.Length != 0) OriginalArmorId = fresh.OriginalArmorId;
        ArmorId = fresh.ArmorId;
        ArmorSize = fresh.ArmorSize;
        MovementType = fresh.MovementType;
        OriginalMovementType = fresh.OriginalMovementType;
        MoveCosts = fresh.MoveCosts;
        ArmorMoveCosts = fresh.ArmorMoveCosts;
        Vision = fresh.Vision;
        Stats = fresh.Stats;
        fresh.MaxArmor.CopyTo(MaxArmor, 0);
        fresh.CurrentArmor.CopyTo(CurrentArmor, 0);
        TimeUnits = fresh.TimeUnits;
        Energy = fresh.Energy;
        Health = Math.Min(Health, Stats.Health);
        Mana = Math.Min(Mana, Stats.Mana);
        Recolor.Clear();
        Recolor.AddRange(fresh.Recolor);
        BannedInNextStage = fresh.BannedInNextStage;
        // _specab = the new armor's, with no fallback to the unit rule's (a soldier has none to fall back on).
        SpecialAbilityAfterArmorChange = BattleState.ArmorOf(battle.RequiredRules, fresh).SpecialAbility;
        BindRules(battle.RequiredRules);
    }
}
