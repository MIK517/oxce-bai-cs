using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// <c>BattleActionAttack</c>: the kind of action, the unit that attacks, the weapon that causes the damage and the item whose damage it is (the
/// ammunition of a firearm, or the weapon or grenade itself). The reference's skill rule is not carried: the scripts read it as the skill of the
/// attacker's running action (<see cref="BattleState.ActionSkillOf"/>), and the skills keep their own (<c>BattleSkills.cs</c>).
/// </summary>
internal readonly record struct BattleAttack(BattleActionType Type, BattleUnit? Attacker = null, BattleItem? Weapon = null, BattleItem? DamageItem = null);

/// <summary>
/// What <see cref="BattleState.DamageUnit"/> did: the damage to the unit's health. The damage, the hits and the falls refuse nothing: the commands run on the live
/// battle with no copy, so a refusal after a change would leave the battle half changed (ADR 0038); a later branch's rule that cannot run is refused before the command
/// changes anything. A unit the hit takes out, or sets
/// to respawn, is left for <see cref="BattleState.CheckForCasualties"/>, which the reference also runs later (an explosion, a fall, a turn's end).
/// </summary>
internal readonly record struct BattleDamageResult(int Damage);

/// <summary>
/// Damage to units (Phase 7 branch 5 S3): <c>BattleUnit::damage</c> (the side and body part of the hit, the armor, every conversion to health, stun,
/// morale, time, energy, mana, wounds and armor, pain immunity, overkill, fire and the extinguisher, infection, the attacker's spotting and the AI's
/// <c>wasHitBy</c>, the self-destruct), <c>TileEngine::hitUnit</c> and <c>awardExperience</c>. The hit family's scripts (<c>hitUnit</c>,
/// <c>damageUnit</c> and <c>damageSpecialUnit</c>, <c>BattleHitHooks.cs</c>) and the experience hook run where the reference calls them. The hit log
/// (<c>appendToHitLog</c>) is the client's, by <see cref="UnitHit.Size"/>, and the statistics counters are <c>ProjectileFlyBState</c>'s (S7).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>Unit.h's UnitStats limits: <c>BaseStatLimit</c>, <c>StunMultipler</c> and <c>OverkillMultipler</c>.</summary>
    private const int BaseStatLimit = 8000;

    private const int StunMultiplier = 4;
    private const int OverkillMultiplier = 4;

    /// <summary>The side roll's pick between two sides: <c>RNG::generate(0, 2) &lt; 2</c> takes the first.</summary>
    private static int RollSide(int ifRoll, int otherwise, int roll) => roll < 2 ? ifRoll : otherwise;

    /// <summary>fmath.h's Clamp: <c>min(max(x, lo), hi)</c>, which does not throw when the bounds cross.</summary>
    private static int Bound(int value, int low, int high) => Math.Min(Math.Max(value, low), high);

    /// <summary>BattleUnit::reduceByResistance: the power times the armor's modifier for the damage type, rounded down.</summary>
    internal static int ReduceByResistance(RuntimeBattleArmor armor, int power, int resistType) =>
        (int)MathF.Floor(power * ((uint)resistType < (uint)armor.DamageModifiers.Count ? armor.DamageModifiers[resistType] : 1f));

    /// <summary>BattleUnit::reduceByBravery.</summary>
    internal static int ReduceByBravery(BattleUnit unit, int change) => (110 - unit.Stats.Bravery) * change / 100;

    /// <summary>BattleUnit::isFearable: the armor is not immune to fear.</summary>
    internal static bool IsFearable(RuntimeBattleArmor armor) => !(armor.FearImmune ?? false);

    /// <summary>BattleUnit::moraleChange.</summary>
    private static void MoraleChange(RuntimeBattleArmor armor, BattleUnit unit, int change)
    {
        if (!IsFearable(armor)) return;
        unit.Morale = Bound(unit.Morale + change, 0, 100);
    }

    /// <summary>BattleUnit::isWoundable: a bleed immune armor does not wound; the default is immune unless the unit is a soldier (aliens that were not X-COM's bleed only under <c>alienBleeding</c>, off by default).</summary>
    internal static bool IsWoundable(RuntimeBattleArmor armor, BattleUnit unit, bool alienBleeding = false) =>
        !(armor.BleedImmune ?? !(unit.SoldierId is not null || alienBleeding && unit.OriginalFaction != BattleFaction.Player));

    /// <summary>BattleUnit::isOutThresholdExceed: no health, or the stun reaches the health.</summary>
    internal static bool IsOutThresholdExceeded(BattleUnit unit) => unit.Health <= 0 || unit.Health <= unit.StunLevel;

    /// <summary>BattleUnit::getOverKillDamage: the damage past the health and the armor's overkill share of the maximum health.</summary>
    internal int OverKillDamage(BattleUnit unit) =>
        Math.Max(-unit.Health - (int)(unit.Stats.Health * ArmorOf(unit).OverKill), 0);

    /// <summary>BattleUnit::setFire: a unit that burns floors cannot catch fire.</summary>
    private void SetUnitFire(BattleUnit unit, int fire)
    {
        if (SpecialAbilityOf(unit) < 2) unit.Fire = fire;
    }

    /// <summary>Tells at <paramref name="place"/> that the unit caught fire; not of one that is out, whose body shows no flames (<c>UnitSprite::draw</c>).</summary>
    private void TellIgnition(BattleUnit unit, int burningBefore, int place)
    {
        if (unit.Fire > 0 && burningBefore == 0 && !unit.IsOut) Events.Insert(place, new UnitIgnited(unit.Id, unit.Fire));
    }

    /// <summary>
    /// SavedBattleGame::getFactionMoraleModifier for the player: 100, plus the highest ranked X-COM unit that is not out counts up from a sergeant
    /// (+10 sergeant, +5 more for a captain, +10 for a colonel, +25 for a commander).
    /// </summary>
    internal int PlayerMoraleModifier()
    {
        BattleUnit? leader = null;
        foreach (var unit in _units)
            if (unit.OriginalFaction == BattleFaction.Player && !unit.IsOut && (leader is null || unit.Rank > leader.Rank)) leader = unit;
        var result = 100;
        switch (leader?.Rank ?? 0)
        {
            case 5: result += 25; goto case 4;
            case 4: result += 10; goto case 3;
            case 3: result += 5; goto case 2;
            case 2: result += 10; break;
        }
        return result;
    }

    /// <summary>
    /// BattleUnit::damage. <paramref name="relative"/> is where the hit landed relative to the unit's bottom centre (a straight hit from below is
    /// <c>(0, 0, z &lt;= 0)</c>, the side under); <paramref name="sideOverride"/> and <paramref name="bodyPartOverride"/> are the environment's. Returns
    /// the damage to the health (a hit that would push a self-destruct explosion pushes it on the list of states).
    /// </summary>
    internal BattleDamageResult DamageUnit(BattleUnit unit, BattlePosition relative, int damage, RuntimeItemDamageRule type,
        in BattleAttack attack, int sideOverride = -1, int bodyPartOverride = -1)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(type);
        unit.HitState = true;
        if (unit.Health <= 0) return new(0);
        var armor = ArmorOf(unit);
        var side = BattleUnit.SideFront;
        var bodyPart = BattleUnit.BodyPartTorso;
        damage = ReduceByResistance(armor, damage, type.ResistType);

        if (!type.IgnoreDirection)
        {
            if (relative.X == 0 && relative.Y == 0 && relative.Z <= 0)
            {
                side = BattleUnit.SideUnder;
            }
            else
            {
                int relativeDirection;
                var absX = Math.Abs(relative.X);
                var absY = Math.Abs(relative.Y);
                if (absY > absX * 2) relativeDirection = 8 + 4 * (relative.Y > 0 ? 1 : 0);
                else if (absX > absY * 2) relativeDirection = 10 + 4 * (relative.X < 0 ? 1 : 0);
                else if (relative.X < 0) relativeDirection = relative.Y > 0 ? 13 : 15;
                else relativeDirection = relative.Y > 0 ? 11 : 9;

                side = ((relativeDirection - unit.Direction) % 8) switch
                {
                    0 => BattleUnit.SideFront,
                    1 => RollSide(BattleUnit.SideFront, BattleUnit.SideRight, Random.NextInclusive(0, 2)),
                    2 => BattleUnit.SideRight,
                    3 => RollSide(BattleUnit.SideRear, BattleUnit.SideRight, Random.NextInclusive(0, 2)),
                    4 => BattleUnit.SideRear,
                    5 => RollSide(BattleUnit.SideRear, BattleUnit.SideLeft, Random.NextInclusive(0, 2)),
                    6 => BattleUnit.SideLeft,
                    _ => RollSide(BattleUnit.SideFront, BattleUnit.SideLeft, Random.NextInclusive(0, 2)),
                };
                if (relative.Z >= unit.HeightOf(RequiredRules))
                {
                    bodyPart = BattleUnit.BodyPartHead;
                }
                else if (relative.Z > 4)
                {
                    bodyPart = side switch
                    {
                        BattleUnit.SideLeft => BattleUnit.BodyPartLeftArm,
                        BattleUnit.SideRight => BattleUnit.BodyPartRightArm,
                        _ => BattleUnit.BodyPartTorso,
                    };
                }
                else
                {
                    bodyPart = side switch
                    {
                        BattleUnit.SideLeft => BattleUnit.BodyPartLeftLeg,
                        BattleUnit.SideRight => BattleUnit.BodyPartRightLeg,
                        _ => Random.NextInclusive(BattleUnit.BodyPartRightLeg, BattleUnit.BodyPartLeftLeg),
                    };
                }
            }
        }

        // The hit script (the ammunition's, then the armor's) may change the damage, the body part and the side.
        var originalDamage = damage;
        var hit = Hooks.HitUnit(this, unit, attack, originalDamage, type, new(damage, bodyPart, side));
        damage = hit.Damage;
        bodyPart = (uint)hit.BodyPart >= BattleUnit.BodyParts ? BattleUnit.BodyPartHead : hit.BodyPart;
        // (The reference resets a side at SIDE_MAX, 9; the port keeps five sides, so it resets at 5: ADR 0041, "The hit script's side".)
        // (The side is a Uint8 enum there, so a script's value is cut to its low byte first.)
        side = (byte)hit.Side >= BattleUnit.SideUnder + 1 ? BattleUnit.SideFront : (byte)hit.Side;
        // The environment's overrides.
        if (sideOverride != -1) side = sideOverride;
        if (bodyPartOverride != -1) bodyPart = bodyPartOverride;
        var overKillMinimum = type.IgnoreOverKill ? 0 : -OverkillMultiplier * unit.Stats.Health;

        // The ammunition that turns its victims into others, if this victim can be.
        var damageRule = attack.DamageItem is { } damageItem ? damageItem.BattleRule.Combat : null;
        var transformUnit = damageRule is null ? "" : ZombieUnitFor(damageRule, unit);
        var transformChance = 0;
        var transforms = damageRule is not null && transformUnit.Length != 0 && !(armor.ZombieImmune ?? false);
        if (transforms)
        {
            transformChance = damageRule!.ZombieUnitChance;
            if (attack.Weapon is { } weapon && ActionIndex(attack.Type) is { } index)
            {
                var overrideChance = ActionConfig(weapon, index).AmmoZombieUnitChanceOverride;
                if (overrideChance != -1) transformChance = overrideChance;
            }
            // A hostile victim is converted by an X-COM or neutral attacker only ((mind-controlled) chryssalid on snakeman is not allowed).
            if (unit.OriginalFaction == BattleFaction.Hostile && (attack.Attacker is null || attack.Attacker.OriginalFaction == BattleFaction.Hostile))
                transformChance = 0;
        }

        // update state of unit stats
        int toHealth = 0, toArmor = 0, toStun = 0, toTime = 0, toEnergy = 0, toMorale = 0, toWound = 0, toMana = 0;
        var toTransform = 0;
        if (damage > 0)
        {
            toTransform += transformChance;
            toArmor += type.ArmorPreFinalDamage(damage, Random);
            if (type.ArmorEffectiveness > 0f)
            {
                var armorValue = unit.CurrentArmor[side];
                if (type.ArmorIgnore != 0) armorValue = Bound(armorValue - type.ArmorIgnore, 0, armorValue);
                damage = (int)(damage - armorValue * type.ArmorEffectiveness);
            }
            if (damage > 0)
            {
                toStun += type.StunFinalDamage(damage, Random);
                toMorale += type.MoraleFinalDamage(damage, Random);
                toTime += type.TimeFinalDamage(damage, Random);
                toHealth += type.HealthFinalDamage(damage, Random);
                toMana += type.ManaFinalDamage(damage, Random);
                toEnergy += type.EnergyFinalDamage(damage, Random);
                toWound += type.WoundFinalDamage(damage, Random);
                toArmor += type.ArmorFinalDamage(damage, Random);
            }

            // The damage script (the ammunition's, then the armor's) may change what the hit takes.
            var taken = Hooks.DamageUnit(this, unit, attack, damage, originalDamage, bodyPart, side, type,
                new(toHealth, toArmor, toStun, toTime, toEnergy, toMorale, toWound, toTransform, toMana));
            (toHealth, toArmor, toStun, toTime, toEnergy, toMorale, toWound, toTransform, toMana) =
                (taken.Health, taken.Armor, taken.Stun, taken.Time, taken.Energy, taken.Morale, taken.Wound, taken.Transform, taken.Mana);

            if (!(armor.PainImmune ?? false) || type.IgnorePainImmunity) unit.StunLevel = Bound(unit.StunLevel + toStun, 0, StunMultiplier * unit.Stats.Health);
            MoraleChange(armor, unit, -ReduceByBravery(unit, toMorale));
            unit.TimeUnits = Bound(unit.TimeUnits - toTime, 0, unit.Stats.TimeUnits);
            unit.Health = Bound(unit.Health - toHealth, Math.Min(overKillMinimum, unit.Health), unit.Stats.Health);
            unit.Mana = Bound(unit.Mana - toMana, 0, unit.Stats.Mana);
            unit.Energy = Bound(unit.Energy - toEnergy, 0, unit.Stats.Stamina);
            if (IsWoundable(armor, unit, Options.AlienBleeding))
            {
                unit.SetFatalWounds(bodyPart, Bound(unit.FatalWounds[bodyPart] + toWound, 0, BaseStatLimit));
                MoraleChange(armor, unit, -toWound);
            }
            unit.SetCurrentArmor(side, Bound(unit.CurrentArmor[side] - toArmor, 0, unit.MaxArmor[side]));
            unit.FatalShotSide = side;
            unit.FatalShotBodyPart = bodyPart;
            damage = toHealth;
            transformChance = toTransform;
        }

        // special effects: only with a battlescape (the generator's explosions have none)
        if (Generating) return new(damage);
        var moraleLoss = 0;
        if (!type.IgnoreNormalMoraleLose)
        {
            var bravery = ReduceByBravery(unit, 10);
            var modifier = unit.Faction == BattleFaction.Player ? PlayerMoraleModifier() : 100;
            moraleLoss = 100 * (damage * bravery / 10) / modifier;
        }
        var specialAbility = SpecialAbilityOf(unit);
        var selfDestruct = specialAbility is 1 or 3;
        var selfDestructChance = 0;
        if (selfDestruct && !unit.IsOut && IsOutThresholdExceeded(unit) && !type.IgnoreSelfDestruct) selfDestructChance = 100;

        // normal fire
        var fire = unit.Fire;
        if (damage >= type.FireThreshold)
        {
            var resistance = (uint)type.ResistType < (uint)armor.DamageModifiers.Count ? armor.DamageModifiers[type.ResistType] : 1f;
            if (resistance > 0f)
            {
                var burnTime = Random.NextInclusive(0, (int)(5.0f * resistance));
                if (fire < burnTime) fire = burnTime; // catch fire and burn
            }
        }
        // fire extinguisher
        if (fire > 0)
        {
            if (attack.Weapon is { } extinguisher && extinguisher.BattleRule.Combat.IsFireExtinguisher) fire = 0;
            else if (attack.DamageItem is { } ammo && ammo.BattleRule.Combat.IsFireExtinguisher) fire = 0;
        }

        // AI direct hit tracking
        var attackerTurnsSinceSpotted = 255;
        var attackerTurnsLeftSpottedForSnipers = 0;
        if (attack.Attacker is { } attacker)
        {
            var faction = (int)unit.Faction;
            attackerTurnsSinceSpotted = attacker.TurnsSinceSpotted[faction];
            attackerTurnsLeftSpottedForSnipers = attacker.TurnsLeftSpottedForSnipers[faction];
            if (unit.Faction != attacker.Faction && attack.Type is BattleActionType.AimedShot or BattleActionType.SnapShot or BattleActionType.AutoShot &&
                attack.DamageItem is { } shell && (relative == new BattlePosition(0, 0, 0) || ExplosionRadiusIsZero(shell)))
            {
                if (unit.Ai is { } ai && attacker.Faction != unit.Faction && !ai.WasHitBy.Contains(attacker.Id)) ai.WasHitBy.Add(attacker.Id);
                attackerTurnsSinceSpotted = 0;
                var spotting = RequiredRules.Campaign.Combat.ExtendedSpotOnHitForSniping;
                // 0 = don't spot, 1 = spot only if the victim doesn't die or pass out, 2 = always spot
                if (spotting > 0 && (spotting > 1 || !IsOutThresholdExceeded(unit)))
                    attackerTurnsLeftSpottedForSnipers = Math.Max(attackerTurnsLeftSpottedForSnipers, unit.SoldierId is null && unit.UnitRule is { } unitRule ? unitRule.SpotterDuration : 0);
            }
        }

        // The special damage script (the ammunition's, then the armor's) may change the effects that follow the damage.
        var special = Hooks.DamageSpecialUnit(this, unit, attack, damage, originalDamage, bodyPart, side, type,
            new(transforms, transformChance, selfDestruct, selfDestructChance, moraleLoss, fire, attackerTurnsSinceSpotted, attackerTurnsLeftSpottedForSnipers));
        // The script's Transform and SelfDestruct outputs are never read back (the reference gates the conversion on the ammunition's zombie unit and
        // the self-destruct on its chance alone), so only the rest is taken.
        (transformChance, selfDestructChance, moraleLoss, fire, attackerTurnsSinceSpotted, attackerTurnsLeftSpottedForSnipers) =
            (special.TransformChance, special.SelfDestructChance, special.MoraleLoss, special.Fire,
                special.AttackerTurnsSinceSpotted, special.AttackerTurnsLeftSpottedForSnipers);

        // update state
        MoraleChange(armor, unit, -moraleLoss);
        var burningBefore = unit.Fire;
        // (It catches fire after what the hit took, and before the flames are on it.)
        var lit = fire > 0 && burningBefore == 0 ? Events.Count : 0;
        SetUnitFire(unit, fire);
        TellIgnition(unit, burningBefore, lit);

        // check if this unit turns others into zombies
        if (RandomPercent(transformChance) && transforms && unit.SpawnUnit.Length == 0)
        {
            if (SpawnArmorSize(transformUnit) is { } spawnSize && spawnSize <= unit.ArmorSize)
            {
                var spawnFaction = damageRule!.ZombieUnitFaction;
                if (spawnFaction == -1) spawnFaction = attack.Attacker is { } maker ? (int)maker.Faction : (int)BattleFaction.Hostile;
                // converts the victim to a zombie on death
                unit.Respawn = true;
                unit.SpawnUnitFaction = spawnFaction;
                unit.SpawnUnit = transformUnit;
            }
            // else: the reference logs that the bigger armor does not fit; nothing changes.
        }

        var selfDestructItem = armor.SelfDestructItem.Length == 0 ? null : SpecialWeaponNamed(unit, armor.SelfDestructItem);
        var explodes = RandomPercent(selfDestructChance) && !unit.AlreadyExploded && selfDestructItem is not null;
        if (explodes)
        {
            unit.AlreadyExploded = true;
            PushSelfDestruct(unit, selfDestructItem!);
        }

        if (attack.Attacker is { } spotter)
        {
            spotter.TurnsSinceSpotted[(int)unit.Faction] = (byte)Bound(attackerTurnsSinceSpotted, 0, 255);
            spotter.TurnsLeftSpottedForSnipers[(int)unit.Faction] = (byte)Bound(attackerTurnsLeftSpottedForSnipers, 0, 255);
        }

        // A unit taken out or set to respawn waits for the casualty check; the explosion of a unit that blows up with its death waits on the list of states.
        return new(damage);
    }

    private bool RandomPercent(int chance) => RandomChance.Percent(Random, chance);

    /// <summary>RuleItem::getExplosionRadius(attack) == 0: a damage type of a single target (a radius from the power is 1 or more).</summary>
    private static bool ExplosionRadiusIsZero(BattleItem item) => item.Rule.Damage.FixedRadius == 0;

    /// <summary>BattleUnit::getSpecialWeapon(const RuleItem*): the unit's built-in item of the type.</summary>
    private BattleItem? SpecialWeaponNamed(BattleUnit unit, string itemType)
    {
        foreach (var id in unit.SpecialWeaponIds)
            if (ItemById(id) is { } item && item.ItemType == itemType) return item;
        return null;
    }

    /// <summary>The armor size of the unit rule a victim turns into, or null for a unit that does not exist (the reference would fail).</summary>
    private int? SpawnArmorSize(string unitType) =>
        RequiredRules.Units.TryGet(unitType, out var handle) && RequiredRules.Units[handle].Value.Armor is { } armor ? RequiredRules.Armors[armor].Value.Size : null;

    /// <summary>
    /// RuleItem::getZombieUnit(victim): the unit the item turns the victim into, by the victim's armor and gender, then by its type, else the item's own.
    /// </summary>
    private static string ZombieUnitFor(RuntimeItemCombat combat, BattleUnit victim)
    {
        var byArmor = victim.Gender == 0 ? combat.ZombieUnitsByMaleArmor : combat.ZombieUnitsByFemaleArmor;
        if (byArmor.TryGetValue(victim.ArmorId, out var named)) return named;
        return combat.ZombieUnitsByType.TryGetValue(victim.UnitType, out var byType) ? byType : combat.ZombieUnit;
    }

    /// <summary>
    /// TileEngine::hitUnit: the target takes the damage (<see cref="DamageUnit"/>), an X-COM attacker earns its experience, and the last unit to hit
    /// the victim is remembered as its murderer unless this hit did no harm to a victim that is already dying (it burns, bleeds or loses health by
    /// itself). Returns whether the unit was hit (a unit with no health is not).
    /// </summary>
    internal bool HitUnit(in BattleAttack attack, BattleUnit? target, BattlePosition relative,
        int damage, RuntimeItemDamageRule type, bool rangeAttack)
    {
        if (target is null || target.Health <= 0) return false;
        var (healthOrig, stunOrig) = (target.Health, target.StunLevel);
        // The hit comes before what it took (ADR 0055).
        var place = Events.Count;
        DamageUnit(target, relative, damage, type, attack);
        var healthDamage = healthOrig - target.Health;
        // (Only an attacker's hit goes into the hit log.)
        BattleHitSize? size = attack.Attacker is null ? null : HitSizeOf(target, healthDamage, target.StunLevel - stunOrig);
        Events.Insert(place, new UnitHit(target.Id, attack.Attacker?.Id ?? -1, healthDamage, target.Health) { Burn = StandingBurn(target), Size = size });

        // single place for firing/throwing/melee experience training
        if (attack.Attacker is { OriginalFaction: BattleFaction.Player }) AwardExperience(attack, target, rangeAttack);

        // Use case: an xcom soldier throwing a smoke grenade on a dying unit should not override the previously remembered murderer.
        var relevant = !(attack.Attacker is not null && healthDamage <= 0 && target.MurdererId > 0 &&
            (target.Fire > 0 || target.FatalWoundCount > 0 || HasNegativeHealthRegen(target)));
        if (relevant && attack.Attacker is { } murderer)
        {
            // Record the last unit to hit our victim. If a victim dies without warning, this unit gets the credit.
            target.MurdererId = murderer.Id;
            target.MurdererWeapon = attack.Weapon?.ItemType ?? "STR_WEAPON_UNKNOWN";
            target.MurdererWeaponAmmo = attack.DamageItem?.ItemType ?? "STR_WEAPON_UNKNOWN";
        }
        return true;
    }

    /// <summary>The hit log's three results of a hit (<c>TileEngine::hitUnit</c>): the health lost and the stun together as a share of the unit's full health.</summary>
    private static BattleHitSize HitSizeOf(BattleUnit target, int healthDamage, int stunDamage)
    {
        if (healthDamage <= 0 && stunDamage <= 0) return BattleHitSize.None;
        // (A unit without any health by its statistics would fail the reference's division.)
        return ((long)healthDamage + stunDamage) * 100 / Math.Max(1, (int)target.Stats.Health) <= SmallHitPercent ? BattleHitSize.Small : BattleHitSize.Big;
    }

    private const int SmallHitPercent = 20;

    // ---- experience ----

    private const int ExperienceDefault = 0;

    /// <summary>
    /// TileEngine::awardExperience: what an attack with the weapon trains in the attacker, by the weapon's experience mode or by what it is and how it
    /// is used. Only hits on hostile units (by birth, and for the extended system also by allegiance now) count; the mana experience of the weapon
    /// is added first. Returns whether experience was awarded.
    /// </summary>
    internal bool AwardExperience(in BattleAttack attack, BattleUnit target, bool rangeAttack)
    {
        if (attack.Attacker is not { } unit || attack.Weapon is not { } weapon) return false;
        var equipment = weapon.BattleRule;
        var weaponRule = weapon.Rule;
        var extended = RequiredRules.Campaign.Combat.ExtendedExperienceAwardSystem;
        AddManaExperience(unit, equipment.Combat.ManaExperience);

        var mode = equipment.Combat.ExperienceTrainingMode;
        TrainingKind first = TrainingKind.None, second = TrainingKind.None;
        var multiply = 100;
        if (mode > ExperienceDefault)
        {
            // can train psi strength and psi skill only if the soldier's own psi skill is already above 0
            if (mode is >= 24 and <= 31 && unit.SoldierId is not null && unit.SoldierPsiSkill <= 0) return false;
            switch (mode)
            {
                case 1: first = TrainingKind.Melee; break;
                case 2: multiply = 50; first = TrainingKind.Melee; break;
                case 3: multiply = 33; first = TrainingKind.Melee; break;
                case 4: first = TrainingKind.Firing; break;
                case 5: multiply = 50; first = TrainingKind.Firing; break;
                case 6: multiply = 33; first = TrainingKind.Firing; break;
                case 7: first = TrainingKind.Throwing; break;
                case 8: multiply = 50; first = TrainingKind.Throwing; break;
                case 9: multiply = 33; first = TrainingKind.Throwing; break;
                case 10: first = TrainingKind.Firing; second = TrainingKind.Throwing; break;
                case 11: first = Either(TrainingKind.Firing, TrainingKind.Throwing); break;
                case 12: first = TrainingKind.Reactions; break;
                case 13: first = TrainingKind.Reactions; second = TrainingKind.Melee; break;
                case 14: first = TrainingKind.Reactions; second = TrainingKind.Firing; break;
                case 15: first = TrainingKind.Reactions; second = TrainingKind.Throwing; break;
                case 16: first = Either(TrainingKind.Reactions, TrainingKind.Melee); break;
                case 17: first = Either(TrainingKind.Reactions, TrainingKind.Firing); break;
                case 18: first = Either(TrainingKind.Reactions, TrainingKind.Throwing); break;
                case 19: first = TrainingKind.Bravery; break;
                case 20: multiply = 200; first = TrainingKind.Bravery; break;
                case 21: first = TrainingKind.Bravery; second = TrainingKind.Reactions; break;
                case 22: first = Either(TrainingKind.Bravery, TrainingKind.Reactions); break;
                case 23: multiply = 200; first = Either(TrainingKind.Bravery, TrainingKind.Reactions); break;
                case 24: first = TrainingKind.PsiStrength; break;
                case 25: multiply = 200; first = TrainingKind.PsiStrength; break;
                case 26: first = TrainingKind.PsiSkill; break;
                case 27: multiply = 200; first = TrainingKind.PsiSkill; break;
                case 28: first = TrainingKind.PsiStrength; second = TrainingKind.PsiSkill; break;
                case 29: multiply = 200; first = TrainingKind.PsiStrength; second = TrainingKind.PsiSkill; break;
                case 30: first = Either(TrainingKind.PsiStrength, TrainingKind.PsiSkill); break;
                case 31: multiply = 200; first = Either(TrainingKind.PsiStrength, TrainingKind.PsiSkill); break;
                default: return false; // ETM_NOTHING and anything unknown
            }
        }
        else if (weaponRule.BattleType is RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.ProximityGrenadeBattleType)
        {
            // grenades and proxies: throwing for the extended system, firing for vanilla
            first = extended ? TrainingKind.Throwing : TrainingKind.Firing;
        }
        else if (weaponRule.BattleType == RuntimeBattleItem.MeleeBattleType)
        {
            first = TrainingKind.Melee;
        }
        else if (weaponRule.BattleType == RuntimeBattleItem.MedikitBattleType)
        {
            return false; // medikits don't train anything by default
        }
        else if (!rangeAttack)
        {
            first = TrainingKind.Melee; // a gun butt
        }
        else if (!extended)
        {
            first = TrainingKind.Firing;
        }
        else if (ArcingShot(weapon, attack.Type))
        {
            first = TrainingKind.Throwing;
        }
        else
        {
            var maxRange = equipment.Combat.MaxRange;
            if (maxRange > 10) first = TrainingKind.Firing;
            else if (maxRange > 1) first = TrainingKind.Throwing;
            else if (maxRange == 1) first = TrainingKind.Melee;
            else return false; // what is this? no training!
        }

        if (weaponRule.BattleType != RuntimeBattleItem.MedikitBattleType)
        {
            // only enemies count, not friends or neutrals
            if (target.OriginalFaction != BattleFaction.Hostile) multiply = 0;
            // mind-controlled enemies don't count though!
            if (extended && target.Faction != BattleFaction.Hostile) multiply = 0;
        }

        // The experience script (the target armor's) may change the multiplier; it reads the training mode the default branches chose.
        var trainingMode = mode > ExperienceDefault ? mode : first switch
        {
            TrainingKind.Melee => 1,
            TrainingKind.Firing => 4,
            TrainingKind.Throwing => 7,
            _ => mode,
        };
        multiply = Hooks.AwardExperience(this, unit, target, weapon, attack.Type, multiply, trainingMode);

        for (var i = multiply / 100; i > 0; i--)
        {
            AddExperience(unit, first);
            AddExperience(unit, second);
        }
        if (RandomPercent(multiply % 100))
        {
            AddExperience(unit, first);
            AddExperience(unit, second);
        }
        return true;
    }

    private enum TrainingKind { None, Bravery, Reactions, Firing, Throwing, PsiSkill, PsiStrength, Melee }

    /// <summary>The coin flip of the "or" modes: <c>RNG::percent(50)</c> picks the first.</summary>
    private TrainingKind Either(TrainingKind first, TrainingKind second) => RandomPercent(50) ? first : second;

    private static void AddExperience(BattleUnit unit, TrainingKind kind)
    {
        var stats = unit.Experience;
        unit.Experience = unchecked(kind switch
        {
            TrainingKind.Bravery => stats with { Bravery = (short)(stats.Bravery + 1) },
            TrainingKind.Reactions => stats with { Reactions = (short)(stats.Reactions + 1) },
            TrainingKind.Firing => stats with { Firing = (short)(stats.Firing + 1) },
            TrainingKind.Throwing => stats with { Throwing = (short)(stats.Throwing + 1) },
            TrainingKind.PsiSkill => stats with { PsiSkill = (short)(stats.PsiSkill + 1) },
            TrainingKind.PsiStrength => stats with { PsiStrength = (short)(stats.PsiStrength + 1) },
            TrainingKind.Melee => stats with { Melee = (short)(stats.Melee + 1) },
            _ => stats,
        });
    }

    /// <summary>BattleUnit::addManaExp: a hundredth of the weapon's mana experience whole, the rest as a chance of one more.</summary>
    private void AddManaExperience(BattleUnit unit, int weaponStat)
    {
        if (weaponStat <= 0) return;
        var mana = unit.Experience.Mana + weaponStat / 100;
        if (RandomPercent(weaponStat % 100)) mana++;
        unit.Experience = unit.Experience with { Mana = unchecked((short)mana) };
    }

    // ---- TileEngine::hit ----

    /// <summary>
    /// The part of <c>TileEngine::hit</c> that concerns units: what stands in the hit voxel. A floor or an object hit passes through to the bodies
    /// lying on the tile (unconscious units' items) first, the first one still alive takes the hit, and the terrain is spared; a unit in the voxel is
    /// hit at where the voxel lies against its bottom centre. Returns the unit part's outcome: the effect it made (2 for a fire or a glowing body),
    /// and whether a unit took the hit.
    /// </summary>
    private (bool Hit, int Effect) HitUnitsInVoxel(in BattleAttack attack, BattlePosition voxel, BattleVoxelType part,
        int tile, BattlePosition tilePosition, int damage, RuntimeItemDamageRule type, bool rangeAttack)
    {
        if (part is BattleVoxelType.Floor or BattleVoxelType.Object)
        {
            foreach (var item in ItemsOnTile(tilePosition).ToList())
            {
                if (item.CorpseUnitId is not { } corpse) continue;
                if (!HitUnit(attack, UnitById(corpse), new BattlePosition(0, 0, 0), damage, type, rangeAttack)) continue;
                return (true, GlowRange(item) is not null ? 2 : 0);
            }
            return (false, 0);
        }
        if (Field.OverlappingUnit(tile) is { Health: > 0 } body)
        {
            // A unit that stands on the tile below is hit 24 voxels lower.
            var verticalOffset = body != UnitOnTile(tile) ? 24 : 0;
            var half = body.ArmorSize * 8;
            var position = body.Position!.Value;
            var targetVoxel = new BattlePosition(position.X * 16 + half, position.Y * 16 + half,
                position.Z * 24 + body.FloatHeightOf(RequiredRules) - Map.TerrainLevel(tile));
            var relative = new BattlePosition(voxel.X - targetVoxel.X, voxel.Y - targetVoxel.Y, voxel.Z - targetVoxel.Z - verticalOffset);
            HitUnit(attack, body, relative, damage, type, rangeAttack);
            return (true, body.Fire != 0 ? 2 : 0);
        }
        return (false, 0);
    }
}
