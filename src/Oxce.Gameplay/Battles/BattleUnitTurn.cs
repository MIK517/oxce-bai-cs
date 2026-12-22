using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.PersonnelTactical;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The start of a unit's turn (Phase 7 branch 6 S10): <c>BattleUnit::prepareNewTurn</c>, <c>updateUnitStats</c> with <c>prepareTimeUnits</c>,
/// <c>prepareEnergy</c>, <c>prepareHealth</c> (fatal wounds, burning), <c>prepareMana</c>, <c>prepareStun</c> and <c>prepareMorale</c> (the recovery
/// and the panic roll), with the armor's and the soldier bonuses' recovery bonuses (<see cref="RecoveryStatBonuses"/>), and
/// <c>NextTurnState::applyEnvironmentalConditionToFaction</c>.
/// </summary>
internal sealed partial class BattleState
{
    private const int LegLeft = 5;
    private const int LegRight = 4;
    private const int TorsoPart = 1;

    /// <summary>
    /// BattleUnit::prepareNewTurn: the per-turn flags are reset, the stun counter goes up, and a unit another side controlled returns to its own
    /// (and recovers nothing); else the time units and energy recover (<c>updateUnitStats(true, false)</c>) and, for the full process, the health,
    /// mana, morale and stun (<c>updateUnitStats(false, true)</c>). Without it (the transition between stages: no damage, no panic) a kneeling unit
    /// stands up. <paramref name="campaign"/> gives a soldier's bonuses (null: none).
    /// </summary>
    internal void PrepareNewTurn(BattleUnit unit, UnitEquipment equipment, BattleRestoreCampaign? campaign, bool fullProcess)
    {
        if (unit.Status == BattleUnitStatus.IgnoreMe) return;
        unit.IsSurrendering = false;
        unit.UnitsSpottedThisTurn.Clear();
        unit.ClearMeleeAttackers();
        unit.HitByFire = false;
        unit.DontReselect = false;
        unit.AiMedikitUsed = false;
        unit.MotionPoints = 0;
        if (unit.Ai is { } ai) ai.WantToEndTurn = false;
        if (!unit.IsOut && unit.TurnsSinceStunned < byte.MaxValue) unit.TurnsSinceStunned++;
        // Don't give it back its time units or anything this round: it is no longer a unit of the team getting them back.
        if (unit.Faction != unit.OriginalFaction)
        {
            ChangeFaction(unit, unit.OriginalFaction);
            // Its own side commands it again.
            unit.Controller = unit.HomeController ?? BattleUnitSnapshot.DefaultController(unit.OriginalFaction);
            unit.HomeController = null;
            if (unit.Faction == BattleFaction.Player) unit.Ai = null;
            return;
        }
        UpdateUnitStats(unit, tuAndEnergy: true, rest: false, equipment, campaign);
        if (!fullProcess)
        {
            unit.Kneeled = false;
            return;
        }
        UpdateUnitStats(unit, tuAndEnergy: false, rest: true, equipment, campaign);
    }

    /// <summary>
    /// BattleUnit::updateUnitStats. The soldier's bonuses are summed first (from the state before any change); the armor's bonus then reads the
    /// state as the previous stat left it, as the reference's argument evaluation does. A bonus written as code, and the global events of its parser, run
    /// through the hooks (<see cref="IBattleHooks.StatBonus"/>).
    /// </summary>
    internal void UpdateUnitStats(BattleUnit unit, bool tuAndEnergy, bool rest, UnitEquipment equipment, BattleRestoreCampaign? campaign)
    {
        var armor = ArmorOf(unit);
        var recovery = armor.StatBonuses.Recovery;
        var soldier = unit.SoldierId is { } soldierId ? campaign?.Soldiers(soldierId) : null;
        int tuRecovery = 0, energyRecovery = 0;
        // (The set is built once: it is a new collection on every call.)
        var bonuses = soldier is not null && (tuAndEnergy || rest) ? CampaignState.SoldierBonuses(soldier.Personal, RequiredRules) : null;
        if (tuAndEnergy && bonuses is not null)
            foreach (var bonus in bonuses)
            {
                var rule = RequiredRules.SoldierBonuses[bonus].Value.Recovery;
                var name = RequiredRules.SoldierBonuses.GetExternalId(bonus);
                tuRecovery += SoldierBonusRecovery(BattleStatBonusKind.SoldierTimeRecovery, unit, name, rule.Time);
                energyRecovery += SoldierBonusRecovery(BattleStatBonusKind.SoldierEnergyRecovery, unit, name, rule.Energy);
            }
        if (rest)
        {
            int healthRecovery = 0, manaRecovery = 0, moraleRecovery = 0, stunRecovery = 0;
            if (bonuses is not null)
                foreach (var bonus in bonuses)
                {
                    var rule = RequiredRules.SoldierBonuses[bonus].Value.Recovery;
                    var name = RequiredRules.SoldierBonuses.GetExternalId(bonus);
                    healthRecovery += SoldierBonusRecovery(BattleStatBonusKind.SoldierHealthRecovery, unit, name, rule.Health);
                    manaRecovery += SoldierBonusRecovery(BattleStatBonusKind.SoldierManaRecovery, unit, name, rule.Mana);
                    moraleRecovery += SoldierBonusRecovery(BattleStatBonusKind.SoldierMoraleRecovery, unit, name, rule.Morale);
                    stunRecovery += SoldierBonusRecovery(BattleStatBonusKind.SoldierStunRecovery, unit, name, rule.Stun);
                }
            PrepareHealth(unit, armor, ArmorBonus(BattleStatBonusKind.HealthRecovery, unit, recovery.Health, healthRecovery));
            PrepareMana(unit, ArmorBonus(BattleStatBonusKind.ManaRecovery, unit, recovery.Mana, manaRecovery));
            PrepareMorale(unit, armor, ArmorBonus(BattleStatBonusKind.MoraleRecovery, unit, recovery.Morale, moraleRecovery));
            PrepareStun(unit, ArmorBonus(BattleStatBonusKind.StunRecovery, unit, recovery.Stun, stunRecovery));
        }
        if (tuAndEnergy)
        {
            PrepareTimeUnits(unit, ArmorBonus(BattleStatBonusKind.TimeRecovery, unit, recovery.Time, tuRecovery), equipment);
            PrepareEnergy(unit, ArmorBonus(BattleStatBonusKind.EnergyRecovery, unit, recovery.Energy, energyRecovery));
        }
    }

    /// <summary>
    /// BattleUnit::hasNegativeHealthRegen: a living unit whose armor's health recovery, with its soldier bonuses' summed first, is below zero (the recovery scripts run, as in
    /// <see cref="UpdateUnitStats"/>).
    /// </summary>
    internal bool HasNegativeHealthRegen(BattleUnit unit)
    {
        if (unit.Health <= 0) return false;
        var healthRecovery = 0;
        if (unit.SoldierId is { } soldierId && CampaignLink?.SoldierOf(soldierId) is { } soldier)
            foreach (var bonus in CampaignState.SoldierBonuses(soldier.Personal, RequiredRules))
                healthRecovery += SoldierBonusRecovery(BattleStatBonusKind.SoldierHealthRecovery, unit, RequiredRules.SoldierBonuses.GetExternalId(bonus),
                    RequiredRules.SoldierBonuses[bonus].Value.Recovery.Health);
        return ArmorBonus(BattleStatBonusKind.HealthRecovery, unit, ArmorOf(unit).StatBonuses.Recovery.Health, healthRecovery) < 0;
    }

    /// <summary>BattleUnit::prepareTimeUnits: the recovery added (up to the maximum), cut by encumbrance and by 10% per fatal wound of a leg.</summary>
    private static void PrepareTimeUnits(BattleUnit unit, int recovery, UnitEquipment equipment)
    {
        if (unit.IsOut) return;
        var maximum = unit.Stats.TimeUnits;
        unit.TimeUnits = Bound(unit.TimeUnits + recovery, 0, maximum);
        var encumbrance = unit.Stats.Strength / (float)equipment.CarriedWeight(unit);
        if (encumbrance < 1) unit.TimeUnits = (int)(encumbrance * unit.TimeUnits);
        unit.TimeUnits -= unit.TimeUnits * ((unit.FatalWounds[LegLeft] + unit.FatalWounds[LegRight]) * 10) / 100;
        unit.TimeUnits = Bound(unit.TimeUnits, 0, maximum);
    }

    /// <summary>BattleUnit::prepareEnergy: the recovery less 10% of the energy per fatal wound of the torso, up to the stamina.</summary>
    private static void PrepareEnergy(BattleUnit unit, int energy)
    {
        if (unit.IsOut) return;
        energy -= unit.Energy * (unit.FatalWounds[TorsoPart] * 10) / 100;
        unit.Energy = Bound(unit.Energy + energy, 0, unit.Stats.Stamina);
    }

    /// <summary>
    /// BattleUnit::prepareHealth: the recovery less the fatal wounds, and a burning unit (not one hurt by the environment's fire this turn) takes a
    /// fire damage roll (cut by its armor) and burns a turn less. The health may go as low as four times the maximum below zero. A dead unit has no AI.
    /// </summary>
    private void PrepareHealth(BattleUnit unit, RuntimeBattleArmor armor, int health)
    {
        health -= unit.FatalWounds.Sum();
        if (!unit.HitByFire && unit.Fire > 0)
        {
            var range = RequiredRules.Campaign.Interception.FireDamageRange;
            health -= ReduceByResistance(armor, Random.NextInclusive(range[0], range[1]), BattleDamageTypes.Fire.ResistType);
            unit.Fire--;
        }
        unit.Health = Bound(unit.Health + health, -OverkillMultiplier * unit.Stats.Health, unit.Stats.Health);
        if (unit.Health <= 0) unit.Ai = null;
    }

    /// <summary>BattleUnit::prepareMana.</summary>
    private static void PrepareMana(BattleUnit unit, int mana)
    {
        if (!unit.IsOut) unit.Mana = Bound(unit.Mana + mana, 0, unit.Stats.Mana);
    }

    /// <summary>BattleUnit::prepareStun: a small unit heals its stun even when it is out; a big one only while it is not.</summary>
    private static void PrepareStun(BattleUnit unit, int stun)
    {
        if (unit.ArmorSize == 1 || !unit.IsOut) unit.StunLevel = Math.Max(unit.StunLevel - stun, 0);
    }

    /// <summary>
    /// BattleUnit::prepareMorale: the recovery, then a roll against <c>100 - 2 * morale</c> that sets the unit panicking, or berserk at the unit's
    /// <c>berserkChance</c> (a soldier or a rule that says -1: one in three); the unit then wants to surrender. A roll avoided above 1 trains
    /// bravery. A unit that is out and unconscious wants to surrender once it wakes up. (The state the panic starts, <c>handlePanickingUnit</c>
    /// and <c>UnitPanicBState</c>, is S11's.)
    /// </summary>
    private void PrepareMorale(BattleUnit unit, RuntimeBattleArmor armor, int morale)
    {
        unit.HasPanickedLastTurn = false;
        if (!unit.IsOut)
        {
            MoraleChange(armor, unit, morale);
            var chance = 100 - 2 * unit.Morale;
            if (RandomPercent(chance))
            {
                var berserkChance = unit.UnitRule?.BerserkChance ?? -1;
                var berserk = berserkChance == -1 ? Random.NextInclusive(0, 2) == 0 : RandomPercent(berserkChance);
                unit.Status = berserk ? BattleUnitStatus.Berserk : BattleUnitStatus.Panicking;
                unit.WantsToSurrender = true;
                unit.HasPanickedLastTurn = true;
            }
            else if (chance > 1)
            {
                unit.Experience = unit.Experience with { Bravery = unchecked((short)(unit.Experience.Bravery + 1)) };
            }
        }
        else if (unit.Status == BattleUnitStatus.Unconscious)
        {
            unit.WantsToSurrender = true;
        }
    }

    // ---- NextTurnState::applyEnvironmentalConditionToFaction ----

    /// <summary>
    /// What the environment step would fail at: a condition of a faction the battle drew, with a chance per turn, whose weapon or ammunition is no item
    /// of the mod (the reference's <c>getItem</c> returns null there and the step dereferences it). Refused before the side change, so no state changes.
    /// The turn range is not looked at (the turn the step runs in is the next one's).
    /// </summary>
    internal CampaignReason? EnvironmentalConditionRefusal()
    {
        if (!RequiredRules.Battle.EnviroConditions.TryGetValue(EnviroEffectsId, out var conditions)) return null;
        var (friendly, hostile, neutral) = EnvironmentalConditions;
        if (friendly && UnknownItem(conditions.Friendly) || hostile && UnknownItem(conditions.Hostile) || neutral && UnknownItem(conditions.Neutral))
            return BattleFlowReasons.EnvironmentalConditionItemUnknown;
        return null;

        bool UnknownItem(RuntimeEnviroCondition condition) => condition.ChancePerTurn > 0 && !RequiredRules.Items.TryGet(condition.WeaponOrAmmo, out _);
    }

    /// <summary>
    /// What <c>NextTurnState</c> does about the environment when a side's turn begins (the turn <see cref="EndTurn"/> started): at X-COM's turn the
    /// friendly condition; at the aliens' and the neutral turn, while any alien is still standing, the hostile and then the neutral condition (also
    /// when the battle is complete at the neutral side's turn: the reference pushes <c>NextTurnState</c> then too). The casualties the damage caused are
    /// returned (the reference checks for them as the condition hurts someone). The caller runs this after <see cref="EndTurn"/> (the battle's own end
    /// check, reinforcements and panics follow it: S11, S12), once <see cref="EnvironmentalConditionRefusal"/> passed.
    /// </summary>
    internal List<BattleCasualty> ApplyEnvironmentalConditions()
    {
        var casualties = new List<BattleCasualty>();
        if (!RequiredRules.Battle.EnviroConditions.TryGetValue(EnviroEffectsId, out var conditions)) return casualties;
        if (Side == BattleFaction.Player)
        {
            casualties.AddRange(ApplyEnvironmentalCondition(BattleFaction.Player, conditions.Friendly));
            return casualties;
        }
        var anyoneStanding = false;
        foreach (var unit in _units)
            if (unit.OriginalFaction == BattleFaction.Hostile && !unit.IsOut && !unit.IsOutThresholdExceeded) anyoneStanding = true;
        if (!anyoneStanding) return casualties;
        casualties.AddRange(ApplyEnvironmentalCondition(BattleFaction.Hostile, conditions.Hostile));
        casualties.AddRange(ApplyEnvironmentalCondition(BattleFaction.Neutral, conditions.Neutral));
        return casualties;
    }

    /// <summary>
    /// NextTurnState::applyEnvironmentalConditionToFaction: a faction whose condition the battle drew (<see cref="EnvironmentalConditions"/>), not
    /// X-COM at turn 1, and a condition with a chance per turn inside its turn range hurts each unit of the faction (the original one, not dead, not
    /// ignored) by that chance with the weapon's or ammunition's damage (no bonus, no range reduction, no area, no terrain damage) on a side and
    /// body part the condition names or a random one, from below with no attacker. Returns the casualties when anyone was hurt.
    /// </summary>
    private List<BattleCasualty> ApplyEnvironmentalCondition(BattleFaction faction, RuntimeEnviroCondition condition)
    {
        var enabled = faction switch
        {
            BattleFaction.Player => EnvironmentalConditions.Friendly,
            BattleFaction.Hostile => EnvironmentalConditions.Hostile,
            _ => EnvironmentalConditions.Neutral,
        };
        if (!enabled || faction == BattleFaction.Player && Turn <= 1) return [];
        var hurt = false;
        if (condition.ChancePerTurn > 0 && condition.FirstTurn <= Turn && Turn <= condition.LastTurn)
        {
            var weapon = RequiredRules.Items.GetRequiredValue(condition.WeaponOrAmmo);
            var type = weapon.Damage;
            var side = condition.Side > -1 ? condition.Side : BattleUnit.SideFront;
            var bodyPart = condition.BodyPart > -1 ? condition.BodyPart : BattleUnit.BodyPartTorso;
            foreach (var unit in _units)
            {
                if (unit.OriginalFaction != faction || unit.Status is BattleUnitStatus.Dead or BattleUnitStatus.IgnoreMe) continue;
                if (!RandomPercent(condition.ChancePerTurn)) continue;
                if (condition.Side == -1) side = Random.NextInclusive(BattleUnit.SideFront, BattleUnit.SideUnder);
                if (condition.BodyPart == -1) bodyPart = Random.NextInclusive(BattleUnit.BodyPartHead, BattleUnit.BodyPartLeftLeg);
                HurtByEnvironment(unit, type.RandomDamage(weapon.Power, RequiredRules.Campaign.Interception, Random), type, side, bodyPart);
                hurt = true;
            }
        }
        // The next-turn screen's line for the faction (showMessage), then the new casualties (the reference passes the hidden-explosion flag, as for the power sources').
        if (hurt) Events.Add(new EnvironmentalConditionApplied(faction, condition.Message, condition.Color));
        return hurt ? [.. CheckForCasualties(null, default, hiddenExplosion: true)] : [];
    }
}
