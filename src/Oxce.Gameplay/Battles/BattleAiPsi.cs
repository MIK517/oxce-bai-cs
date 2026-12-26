using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The classic AI's psi attack and healing (Phase 7 branch 6 S20): <c>AIModule::psiAction</c> and <c>AIModule::medikit_think</c>. The psi action is chosen in <c>setupAttack</c> and
/// carried out by <c>think</c> (the psi attack state of the turn driver); the self-treatment runs once a turn from <c>BattleUnit::think</c> for every AI unit, the brutal one too.
/// </summary>
internal sealed partial class BattleState
{
    private static readonly BattleActionType[] PsiAttackTypes = [BattleActionType.Use, BattleActionType.Panic, BattleActionType.MindControl];

    private static readonly BattleActionType[] PsiOutweighers =
        [BattleActionType.AimedShot, BattleActionType.AutoShot, BattleActionType.SnapShot, BattleActionType.Hit];

    /// <summary>
    /// <c>AIModule::psiAction</c>: with a psi amp, a unit that is on its own side, no psi attack made yet this turn and the time units for one of the amp's actions (with the
    /// time units of the escape set aside) weighs each exposed X-COM-side unit of size 1 within the amp's range (and in sight when the amp asks for it) by each action it can pay
    /// for: the psi attack's calculation, a mind control's odds from the victim's morale and bravery (the odds draw decides whether it is tried), a use's draw (80 less ten times
    /// the difficulty) and blast or power, a panic's flat 40 for a unit that can panic. The heaviest is the aggro target. A weapon that out-damages it (its ammunition's power per
    /// action, a melee hit halved, times the shots) in a unit that sees enemies, or else a draw of 35 to 155 that it beats, keeps the unit from the psi attack; the rest sets the psi action.
    /// </summary>
    internal bool PsiActionOfAi(BattleUnit unit, ClassicAiMemory memory)
    {
        if (UtilityWeapon(unit, RuntimeBattleItem.PsiAmpBattleType) is not { } item) return false;
        var costs = memory.PsiCosts;
        var have = false;
        for (var j = 0; j < costs.Length; j++)
        {
            SetCost(costs[j], PsiAttackTypes[j], item);
            if (costs[j].Time <= 0) continue;
            costs[j].Time += memory.EscapeTimeUnits;
            costs[j].Energy += memory.EscapeTimeUnits / 2;
            have |= costs[j].HaveTimeUnits();
        }
        var losRequired = item.BattleRule.Combat.LosRequired;
        memory.AggroTarget = null;
        // Don't let mind controlled soldiers mind control other soldiers, and only with the time units and no psi action already made this round.
        if (unit.OriginalFaction != unit.Faction || !have || memory.DidPsi) return false;

        var weightToAttack = 0;
        var typeToAttack = BattleActionType.None;
        foreach (var victim in _units)
        {
            // Don't target tanks; the target must be a player's unit (not of the attacker's own side) and in sight when the amp needs it.
            if (victim.ArmorSize != 1 || !ValidAiTarget(unit, victim, true, false) || victim.OriginalFaction == unit.Faction ||
                losRequired && !Sees(unit, victim) || victim.Position is null)
                continue;
            if (IsOutOfRange(item, DistanceSquaredBetween(unit.RequiredPosition, victim.RequiredPosition))) continue;
            for (var j = 0; j < costs.Length; j++)
            {
                // Can't use this attack.
                if (!costs[j].HaveTimeUnits()) continue;
                var type = costs[j].Type;
                var attack = new BattleAttack(type, unit, item, item);
                var weight = PsiAttackCalculate(attack, victim);
                // Low chance we hit this target.
                if (weight < 0) continue;
                // A different bonus per attack.
                if (type == BattleActionType.MindControl)
                {
                    // The target cannot be mind controlled.
                    if (victim.UnitRule is { CanBeMindControlled: false }) continue;
                    var controlOdds = 40;
                    var morale = victim.Morale;
                    var bravery = ReduceByBravery(victim, 10);
                    if (bravery > 6) controlOdds -= 15;
                    if (bravery < 4) controlOdds += 15;
                    if (morale >= 40)
                    {
                        if (morale - 10 * bravery < 50) controlOdds -= 15;
                    }
                    else controlOdds += 15;
                    if (morale == 0) controlOdds = 100;
                    if (!RandomPercent(controlOdds)) continue;
                    weight += 60;
                }
                else if (type == BattleActionType.Use)
                {
                    // Star gods have mercy on us.
                    if (RandomPercent(80 - memory.Difficulty * 10)) continue;
                    var radius = ExplosionRadius(item, attack);
                    if (radius > 0)
                    {
                        var efficacy = ExplosiveEfficacy(victim.RequiredPosition, unit, radius, memory.Difficulty);
                        // A bonus for boom boom.
                        if (efficacy == 0) continue;
                        weight += 2 * efficacy * IntelligenceOf(unit);
                    }
                    else weight += PowerBonus(item, attack);
                }
                else if (type == BattleActionType.Panic)
                {
                    // The target cannot be panicked.
                    if (victim.UnitRule is { CanPanic: false }) continue;
                    weight += 40;
                }
                if (weight > weightToAttack)
                {
                    typeToAttack = type;
                    weightToAttack = weight;
                    memory.AggroTarget = victim;
                }
            }
        }

        if (memory.AggroTarget is not { } aggro || weightToAttack == 0) return false;
        if (memory.VisibleEnemies != 0 && memory.AttackAction.Weapon is { } weapon)
        {
            foreach (var action in PsiOutweighers)
            {
                if (AmmoForActionType(weapon, action) is not { } ammo) continue;
                var weightPower = PowerBonus(ammo, new BattleAttack(action, unit, weapon, ammo));
                // Prefer psi over melee; prefer machine guns.
                if (action == BattleActionType.Hit) weightPower /= 2;
                else weightPower *= ActionConfig(weapon, ActionIndex(action)!.Value).Shots;
                if (weightPower >= weightToAttack) return false;
            }
        }
        else if (Random.NextInclusive(35, 155) >= weightToAttack) return false;

        memory.PsiAction.Type = typeToAttack;
        memory.PsiAction.Target = aggro.RequiredPosition;
        memory.PsiAction.Weapon = item;
        return true;
    }

    /// <summary>
    /// <c>AIModule::medikit_think</c>: the unit treats itself with a medikit that allows it (of the wanted type or a normal one, not before its AI use delay unless the unit is brutal): a heal for
    /// a unit with fatal wounds (certain when the wounds and stun would take it out, else 120 less four times its health's percent), a stimulant for stun (certain when it would take it out, else
    /// 140 less seven times that percent) or for energy under 40 percent (120 less three times that percent). The use takes four time units besides the medikit's; the first medikit with a charge it can
    /// pay takes the wound of the first body part that has one, or the torso. True when one was used (the caller tries again).
    /// </summary>
    internal bool MedikitThink(BattleUnit self, BattleMedikitType healOrStimulant)
    {
        // Sanity checks, division by zero.
        if (self.Stats.Stamina <= 0 || self.Stats.Health <= 0) return false;
        // Quick unit checks, without the random number generator.
        var totalWounds = self.FatalWounds.Sum();
        var percentHealthLeft = Math.Clamp((self.Health - self.StunLevel) * 100 / self.Stats.Health, 0, 100);
        var percentEnergyLeft = Math.Clamp(self.Energy * 100 / self.Stats.Stamina, 0, 100);
        if (healOrStimulant == BattleMedikitType.Heal)
        {
            if (totalWounds <= 0) return false;
        }
        else if (self.StunLevel <= 0 && percentEnergyLeft >= 40) return false;

        // Quick item checks.
        List<BattleItem>? usable = null;
        foreach (var item in OrderedInventoryOf(self))
        {
            if (item.Rule.BattleType != RuntimeBattleItem.MedikitBattleType) continue;
            var medikit = item.BattleRule.Medikit;
            var wanted = healOrStimulant == BattleMedikitType.Heal ? RuntimeMedikit.Heal : RuntimeMedikit.Stimulant;
            if ((medikit.Type != wanted && medikit.Type != RuntimeMedikit.Normal) || !medikit.TargetSelf) continue;
            // Can't use it yet, too soon.
            if (Turn < item.BattleRule.Combat.AiUseDelay && !UsesBrutalAi(self)) continue;
            (usable ??= []).Add(item);
        }
        if (usable is null) return false;

        // Detailed unit checks, with the random number generator.
        var wantsToHeal = false;
        var wantsToStimulateStun = false;
        var wantsToStimulateEnergy = false;
        if (healOrStimulant == BattleMedikitType.Heal)
        {
            // Going to die or pass out unless we do something, so do something!
            if (self.StunLevel + totalWounds >= self.Health) wantsToHeal = true;
            else
            {
                //  0% health left = 120% chance to heal, 15% = 60%, 30% = 0% (actually 5%, the random heal wish).
                var chanceToHeal = 120 - percentHealthLeft * 4;
                if (chanceToHeal <= 0) chanceToHeal = 5;
                wantsToHeal = RandomPercent(chanceToHeal);
            }
            if (!wantsToHeal) return false;
        }
        else
        {
            // Do we want to decrease the stun level?
            if (self.StunLevel > 0)
            {
                if (self.StunLevel + totalWounds >= self.Health) wantsToStimulateStun = true;
                else
                {
                    //  0% health left = 140% chance to stimulate, 10% = 70%, 20% = 0%.
                    var chanceToStimulate = 140 - percentHealthLeft * 7;
                    wantsToStimulateStun = chanceToStimulate > 0 && RandomPercent(chanceToStimulate);
                }
            }
            // Do we want to increase the energy?
            if (percentEnergyLeft < 40) wantsToStimulateEnergy = RandomPercent(120 - percentEnergyLeft * 3);
            if (!wantsToStimulateStun && !wantsToStimulateEnergy) return false;
        }

        // Let's do it.
        foreach (var medikit in usable)
        {
            var rule = medikit.BattleRule.Medikit;
            if (!(wantsToHeal && medikit.HealQuantity > 0 ||
                  wantsToStimulateStun && medikit.StimulantQuantity > 0 && rule.StunRecovery > 0 ||
                  wantsToStimulateEnergy && medikit.StimulantQuantity > 0 && rule.EnergyRecovery > 0))
                continue;
            var cost = BattleActionCost.For(RequiredRules, BattleActionType.Use, self, medikit);
            // Yes, a hardcoded 4 time units for picking up the medikit, paid each time, even using the same one in a row.
            cost.Time += 4;
            // Not enough time units: try the next item.
            if (!cost.HaveTimeUnits()) continue;
            var place = Events.Count;
            var sound = UseSound(medikit, null);
            self.SpendCost(cost);
            var action = BattleMedikitAction.Stimulant;
            var part = BattleUnit.BodyPartTorso;
            if (healOrStimulant == BattleMedikitType.Heal)
            {
                action = BattleMedikitAction.Heal;
                for (var i = 0; i < BodyParts; i++)
                {
                    if (self.FatalWounds[i] == 0) continue;
                    part = i;
                    break;
                }
            }
            MedikitUse(self, medikit, self, action, part, out var healing);
            MedikitRemoveIfEmpty(medikit);
            Events.Insert(place, new MedikitUsed(self.Id, medikit.Id, self.Id, (BattleMedikitAction)healing.Action, healing.BodyPart, false, true) { Sound = sound });
            MarkChanged();
            // Only one use per attempt.
            return true;
        }
        return false;
    }
}

/// <summary>The two kinds of medikit use the AI makes of its own accord (<c>BattleMediKitType</c>'s <c>BMT_HEAL</c> and <c>BMT_STIMULANT</c>).</summary>
internal enum BattleMedikitType
{
    Heal,
    Stimulant,
}
