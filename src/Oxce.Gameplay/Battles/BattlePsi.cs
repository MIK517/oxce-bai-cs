using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// Psi (Phase 7 branch 6 S13): the psi amp's menu lines and the command behind them (<c>primaryAction</c>'s psi branch), <c>PsiAttackBState</c>,
/// <c>TileEngine::psiAttackCalculate</c> and <c>psiAttack</c> (the experience, the panic, the mind control with its controller, faction, recovered time units and
/// recalculated sight), <c>BattleUnit::getPsiAccuracy</c> and the armor's psi defence, with the <c>tryPsiAttackItem</c> and <c>tryPsiAttackUnit</c> hooks. The psi form of
/// <c>ExplosionBState</c> is in <c>BattleExplosions.cs</c>. The result message (<c>psiAttackMessage</c>) is a screen's infobox and the animation presentation: the
/// events say what happened. A mind control under <c>allowPsionicCapture</c> on X-COM's turn calls <see cref="AutoEndBattle"/> (<c>Options::battleAutoEnd</c>).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>The victim's defence before its armor's bonus: <c>psiAttackCalculate</c>'s 30.</summary>
    private const int PsiDefenceBase = 30;

    /// <summary>BattleUnit::getPsiAccuracy: the weapon's accuracy for the psi action (mind control, panic or use; none for another action) plus its accuracy multiplier for the attacker.</summary>
    internal int PsiAccuracy(in BattleAttack attack)
    {
        var weapon = attack.Weapon ?? throw new InvalidOperationException("A psi attack has a weapon.");
        var accuracy = weapon.Rule.Accuracy;
        var psi = attack.Type switch
        {
            BattleActionType.MindControl => accuracy.Mind,
            BattleActionType.Panic => accuracy.Panic,
            BattleActionType.Use => accuracy.Use,
            _ => 0,
        };
        return psi + AttackBonus(BattleStatBonusKind.Accuracy, weapon.ItemType, weapon.BattleRule.Combat.StatBonuses.Accuracy, attack.Attacker, weapon, attack.Type, 0, attack.DamageItem);
    }

    /// <summary>Armor::getPsiDefence(unit): the armor's psi defence bonus for the unit.</summary>
    private int PsiDefence(BattleUnit unit) => ArmorBonus(BattleStatBonusKind.PsiDefence, unit, ArmorOf(unit).StatBonuses.PsiDefence);

    /// <summary>
    /// TileEngine::psiAttackCalculate: the success of a psi attack on a victim (0 or less fails). The attacker's psi accuracy and a roll of 0 to 55, against 30 plus the victim's
    /// psi defence, less the accuracy the distance between the two units' tiles costs (the weapon's dropoff per tile past its aimed range). The item's and the victim's armor's
    /// scripts may change the result (<see cref="IBattleHooks"/>). No victim is a failure; so is an attack with no attacker or weapon (the reference would fault there).
    /// </summary>
    internal int PsiAttackCalculate(in BattleAttack attack, BattleUnit? victim)
    {
        if (victim is null || attack.Attacker is not { } attacker || attack.Weapon is not { } weapon) return 0;
        var attackStrength = PsiAccuracy(attack);
        var defenseStrength = PsiDefenceBase + PsiDefence(victim);
        var from = attacker.RequiredPosition;
        var to = victim.RequiredPosition;
        var dx = (from.X - to.X) * BattleGeometry.VoxelsPerTile;
        var dy = (from.Y - to.Y) * BattleGeometry.VoxelsPerTile;
        var dz = (from.Z - to.Z) * BattleGeometry.VoxelsPerLevel;
        var distance = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        var reduction = (int)weapon.BattleRule.Combat.PsiAccuracyRangeReductionAt(distance);

        // The item's default script: a roll of 0 to 55 added to the attacker's strength, less the defence and the distance. A weapon with a script of its own (or events around the
        // default) runs that instead and draws for itself, so no native roll is drawn then.
        var scripted = Hooks.HasItemAttackScript(weapon, psi: true);
        var roll = scripted ? 0 : Random.NextInclusive(0, 55);
        var result = scripted ? 0 : attackStrength + roll - defenseStrength - reduction;
        result = Hooks.TryPsiAttackItem(this, attack, victim, attackStrength, defenseStrength, (int)distance, reduction, result);
        return Hooks.TryPsiAttackUnit(this, attack, victim, attackStrength, defenseStrength, result);
    }

    private static BattleAimKind AimKindOf(BattleActionType type) => type switch
    {
        BattleActionType.Panic => BattleAimKind.Panic,
        BattleActionType.MindControl => BattleAimKind.MindControl,
        BattleActionType.AutoShot => BattleAimKind.AutoShot,
        BattleActionType.SnapShot => BattleAimKind.SnapShot,
        BattleActionType.AimedShot => BattleAimKind.AimedShot,
        BattleActionType.Launch => BattleAimKind.Launch,
        BattleActionType.Throw => BattleAimKind.Throw,
        _ => BattleAimKind.Use,
    };

    /// <summary>
    /// TileEngine::psiAttack: a psi attack on a victim. The attacker's mana and psi skill experience come first, whatever the result (the victim's psi strength too, under
    /// <c>allowPsiStrengthImprovement</c> for a weapon that needs psi), then <see cref="PsiAttackCalculate"/> decides. A success trains the attacker more (or what the weapon's
    /// experience mode names), and a panic costs the victim its morale (cut by its bravery) and names the attacker its controller; a mind control gives the victim to the
    /// attacker's side and controller, restores its time units, aborts what it was doing and recalculates the lighting and sight around it. Both credit the attacker's statistics
    /// once per victim. Returns whether the attack succeeded. Its event shows the animation at <paramref name="center"/>, but for a use, whose effect has an event of its own.
    /// </summary>
    internal bool PsiAttack(in BattleAttack attack, BattleUnit? victim, BattlePosition center = default, int? place = null)
    {
        if (victim is null || attack.Attacker is not { } attacker || attack.Weapon is not { } weapon) return false;
        var combat = weapon.BattleRule.Combat;
        // Mana experience - the reference's temporary approach, as in awardExperience.
        AddManaExperience(attacker, combat.ManaExperience);

        var defaultTraining = combat.ExperienceTrainingMode == ExperienceDefault;
        var naturallyPsiCapable = !(attacker.SoldierId is not null && attacker.SoldierPsiSkill <= 0);
        var psiRequired = weapon.BattleRule.PsiRequired;
        if (defaultTraining && naturallyPsiCapable) AddExperience(attacker, TrainingKind.PsiSkill);
        // Experience for the victim, not the attacker.
        if (Options.AllowPsiStrengthImprovement && psiRequired) AddExperience(victim, TrainingKind.PsiStrength);

        var at = place ?? Events.Count;
        var success = PsiAttackCalculate(attack, victim) > 0;
        var shown = attack.Type != BattleActionType.Use;
        var (look, sound) = shown ? ImpactEffect(weapon, attack.DamageItem ?? weapon, center, hit: false, psi: true, !success) : default;
        Events.Insert(at, new UnitPsiAttacked(attacker.Id, weapon.Id, victim.Id, AimKindOf(attack.Type), success) { Voxel = shown ? center : null, Look = look, Sound = sound });
        MarkChanged();
        if (!success)
        {
            if (Options.AllowPsiStrengthImprovement && psiRequired) AddExperience(victim, TrainingKind.PsiStrength);
            return false;
        }

        if (defaultTraining)
        {
            if (naturallyPsiCapable)
            {
                AddExperience(attacker, TrainingKind.PsiSkill);
                AddExperience(attacker, TrainingKind.PsiSkill);
            }
        }
        else if (attack.Type is BattleActionType.Panic or BattleActionType.MindControl)
        {
            // BA_USE is handled elsewhere.
            AwardExperience(attack, victim, false);
        }

        var kill = DescribeUnit(victim) with
        {
            Mission = CampaignLink?.MissionCount ?? 0,
            Turn = Turn * 3 + (int)Side,
            Weapon = weapon.ItemType,
            // Psi weapons got no ammo, just filling up the field.
            WeaponAmmo = weapon.ItemType,
            Faction = (int)victim.OriginalFaction,
            Id = victim.Id,
        };
        if (attack.Type == BattleActionType.Panic)
        {
            var moraleLoss = ReduceByBravery(victim, 100);
            if (moraleLoss > 0) MoraleChange(ArmorOf(victim), victim, -moraleLoss);
            victim.MindControllerId = attacker.Id;
            // Award the panic as a kill.
            CreditPsi(attacker, victim, kill with { Status = (int)BattleUnitStatus.Panicking });
        }
        else if (attack.Type == BattleActionType.MindControl)
        {
            CreditPsi(attacker, victim, kill with { Status = (int)BattleUnitStatus.Turning });
            victim.MindControllerId = attacker.Id;
            // The unit is commanded through the attacker's controller until its holder's next turn starts, which gives it back (SavedBattleGame::endTurn, PrepareNewTurn).
            if (victim.HomeController is null && victim.Faction == victim.OriginalFaction) victim.HomeController = victim.Controller;
            var turned = Events.Count;
            var converted = combat.ConvertToCivilian && victim.OriginalFaction == BattleFaction.Hostile;
            if (converted)
            {
                ChangeFaction(victim, BattleFaction.Neutral);
                victim.Controller = BattleController.Ai;
                // Rewire it to attack hostiles.
                if (victim.Ai is { } ai) ai.TargetFaction = (int)BattleFaction.Hostile;
            }
            else
            {
                ChangeFaction(victim, attacker.Faction);
                // Back to its own side, it is commanded as it was; held by another side, by the attacker's controller.
                if (victim.Faction == victim.OriginalFaction)
                {
                    victim.Controller = victim.HomeController ?? attacker.Controller;
                    victim.HomeController = null;
                }
                else victim.Controller = attacker.Controller;
                var position = victim.RequiredPosition;
                Field.CalculateLighting(BattleLightLayer.Units, position);
                // This happens fairly rarely, so do a full recalculation for the units in range to handle the units visible cache.
                Sight().CalculateFov(position);
            }
            // RecoverTimeUnits: updateUnitStats(true, false); the soldier bonuses read the campaign.
            var link = CampaignLink;
            UpdateUnitStats(victim, tuAndEnergy: true, rest: false, new UnitEquipment(this, RequiredRules, Seedless),
                new BattleRestoreCampaign(soldierId => link?.SoldierOf(soldierId), link?.Difficulty ?? 0));
            victim.DontReselect = false;
            if (victim.Ai is { } victimAi) victimAi.WantToEndTurn = false;
            victim.AbortTurn();
            // If all units from either faction are mind controlled, auto-end the mission.
            if (Side == BattleFaction.Player && Options.AllowPsionicCapture) AutoEndBattle();
            // The conversion comes before what it changed of either side's sight (ADR 0055).
            Events.Insert(turned, new UnitMindControlled(victim.Id, attacker.Id, victim.Faction, victim.Controller.Kind == BattleControllerKind.Player ? victim.Controller.PlayerSlot : -1));
        }
        return true;
    }

    /// <summary><c>BattlescapeGame::psiAttackMessage</c>: the infobox of an attack that succeeded; the aliens' says nothing of a panic.</summary>
    private void NoticePsiAttack(in BattleAttack attack, BattleUnit? victim)
    {
        if (victim is null || attack.Attacker is not { } attacker || attack.Type is not (BattleActionType.Panic or BattleActionType.MindControl)) return;
        if (attacker.Faction == BattleFaction.Hostile)
        {
            if (attack.Type != BattleActionType.MindControl) return;
            var (type, name) = NameOf(victim);
            // (As with a panic, an alien or a civilian is named by its type alone.)
            Events.Add(new PsiAttackNoticed(type.Length == 0 ? victim.Id : -1, BattlePsiNotice.AlienControl) { UnitType = type, Name = name, Gender = victim.Gender });
            return;
        }
        Events.Add(new PsiAttackNoticed(-1, attack.Type == BattleActionType.Panic ? BattlePsiNotice.MoraleAttack
            : attack.Weapon is { BattleRule.Combat.ConvertToCivilian: true } && victim.OriginalFaction == BattleFaction.Hostile ? BattlePsiNotice.MindControlToCivilian : BattlePsiNotice.MindControl));
    }

    /// <summary>The attacker's statistics get the panic or the mind control once per victim (BattleUnitStatistics::duplicateEntry), unless the victim is cosmetic.</summary>
    private static void CreditPsi(BattleUnit attacker, BattleUnit victim, BattleUnitKillSnapshot kill)
    {
        foreach (var entry in attacker.Statistics.Kills)
            if (entry.Id == victim.Id && entry.Status == kill.Status) return;
        if (!IsCosmetic(victim)) attacker.Statistics = attacker.Statistics with { Kills = [.. attacker.Statistics.Kills, kill] };
    }

    // ---- the psi amp's action ----

    /// <summary>The psi amp's line for an action (<c>ActionMenuState</c>'s special items): the weapon is a psi amp the unit can use, and the action has a time cost.</summary>
    private bool WeaponOffersPsi(BattleResearchGate research, BattleUnit unit, BattleItem weapon, BattleActionType type)
    {
        var key = type switch
        {
            BattleActionType.MindControl => RuntimeItemActionCosts.MindControl,
            BattleActionType.Panic => RuntimeItemActionCosts.Panic,
            BattleActionType.Use => RuntimeItemActionCosts.Use,
            _ => null,
        };
        return key is not null && weapon.Rule.BattleType == RuntimeBattleItem.PsiAmpBattleType && WeaponShoots(research, unit, weapon) &&
            weapon.BattleRule.ActionCosts.Of(key).Cost.Time > 0;
    }

    /// <summary>
    /// A psi action with a psi amp in the hand of a unit of the side on turn (<c>ActionMenuState::handleAction</c>, then <c>primaryAction</c>'s psi branch and
    /// <c>PsiAttackBState</c>): the amp offers the action, the unit may use it (research, depth, psi skill), a unit stands on the tile that the attacker's side knows (the player's
    /// side has spotted it), the amp's target matrix allows (an ally is never mind controlled), and its rules permit the panic or the mind control; the amp's
    /// <c>LOSRequired</c> asks that the attacker sees it (an X-COM attacker needs no sight of a unit that is not hostile). Then the time units are paid, and the psi attack runs
    /// with the explosions, deaths and falls it starts. A refusal comes before any change.
    /// </summary>
    internal CampaignReason? PsiAttackAction(BattleResearchGate research, int unitId, int itemId, BattleAimKind kind, BattlePosition target)
    {
        ArgumentNullException.ThrowIfNull(research);
        if (SelectionUnit(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        if (unit.Position is null) return BattleSelectionReasons.UnitUnknown;
        if (WeaponOf(unit, itemId) is not { } weapon) return BattleAttackReasons.WeaponUnavailable;
        var type = kind is BattleAimKind.MindControl or BattleAimKind.Panic or BattleAimKind.Use ? AimType(kind) : BattleActionType.None;
        if (!SkillRuns(unit) ? !WeaponOffersPsi(research, unit, weapon, type) : type == BattleActionType.None) return BattleAttackReasons.ActionNotOffered;
        // handleAction's checks, which the click of an aim a skill chosen during another aim left after them skips (primaryAction's psi branch and PsiAttackBState ask neither).
        if (!UseChecksWaived(unit) && CanUseWeapon(research, weapon, unit, false, type) is { Usable: false } usable) return BattleAttackReasons.ForMessage(usable.Message);
        if (!Contains(target)) return BattleShotReasons.TargetOutside;

        // SavedBattleGame::selectUnit: the unit on the tile, unless it is out.
        if (UnitOnTile(Map.TileIndex(target)) is not { IsOut: false } victim) return BattlePsiReasons.TargetNotAllowed;
        var targetFaction = victim.Faction;
        var attackerFaction = unit.Faction;
        // Whether the attacker's side knows of the target. A battle command is refused unless X-COM is on turn (SelectionAvailable), so the attacker is a unit of the player's side
        // (a mind controlled alien included) and its knowledge is what the player sees; a hostile or neutral attacker, whose knowledge is the AI module's valid target
        // (BattlescapeGame::primaryAction), reaches this only through the AI's psi (S20 and S23), which calls the state and not this command.
        var knowTarget = victim.IsVisibleToPlayer(RequiredRules);
        var allowed = knowTarget && TargetAllowed(weapon.BattleRule.Combat.TargetMatrix, targetFaction, attackerFaction);
        // No mind controlling allies, unwanted side effects.
        if (type == BattleActionType.MindControl && attackerFaction == targetFaction) allowed = false;
        else if (type == BattleActionType.Panic && victim.UnitRule is { CanPanic: false }) allowed = false;
        else if (type == BattleActionType.MindControl && victim.UnitRule is { CanBeMindControlled: false }) allowed = false;
        if (!allowed) return BattlePsiReasons.TargetNotAllowed;

        if (weapon.BattleRule.Combat.LosRequired && !(attackerFaction == BattleFaction.Player && targetFaction != BattleFaction.Hostile) && !Sees(unit, victim))
            return BattleAttackReasons.ForMessage("STR_LINE_OF_SIGHT_REQUIRED");

        var cost = OwnActionCost(type, unit, weapon);
        var state = new PsiAttackState(this, unit, weapon, type, target, cost);
        PushNext(state);
        RunStates();
        if (!state.Performed) return state.Result.Length == 0 ? BattleAttackReasons.NotPerformed : BattleAttackReasons.ForMessage(state.Result);
        MarkChanged();
        ResolveFalls(raise: true);
        return null;
    }

    /// <summary>Whether the unit's list of visible units holds the other unit.</summary>
    private static bool Sees(BattleUnit unit, BattleUnit other)
    {
        var visible = unit.VisibleUnits;
        for (var i = 0; i < visible.Count; i++)
            if (visible[i] == other.Id) return true;
        return false;
    }

    /// <summary>
    /// <c>PsiAttackBState</c>: checks the target (on the map, within the weapon's range, a unit on the tile), pays the time units, and pushes the explosion state that makes the
    /// psi attack in front of itself. Nothing is changed before the time units are paid.
    /// </summary>
    private sealed class PsiAttackState(BattleState battle, BattleUnit unit, BattleItem weapon, BattleActionType type, BattlePosition target, BattleActionCost cost) : QueuedState
    {
        private bool _initialized;

        /// <summary>BattleAction::result: why the attack did not start (empty when it did, or when there was nothing to say).</summary>
        public string Result { get; private set; } = "";

        /// <summary>Whether the time units were paid and the attack made.</summary>
        public bool Performed { get; private set; }

        public override void Init()
        {
            if (_initialized) return;
            _initialized = true;
            // invalid target position
            if (!battle.Contains(target))
            {
                battle.PopState();
                return;
            }
            if (IsOutOfRange(weapon, BattleSight.DistanceSquared(unit, target)))
            {
                Result = "STR_OUT_OF_RANGE";
                battle.PopState();
                return;
            }
            var tile = battle.Map.TileIndex(target);
            // invalid target
            if (battle.UnitOnTile(tile) is not { } victim)
            {
                battle.PopState();
                return;
            }
            // not enough time units
            if (cost.Shortfall() is var shortfall && shortfall != BattleActionShortfall.None)
            {
                Result = ShortfallMessage(shortfall);
                battle.PopState();
                return;
            }
            var place = battle.Events.Count;
            unit.SpendCost(cost);
            Performed = true;
            var height = victim.FloatHeightOf(battle.RequiredRules) + victim.HeightOf(battle.RequiredRules) / 2 - battle.Map.TerrainLevel(tile);
            var voxel = new BattlePosition(target.X * BattleGeometry.VoxelsPerTile + 8, target.Y * BattleGeometry.VoxelsPerTile + 8,
                target.Z * BattleGeometry.VoxelsPerLevel + height);
            battle.PushFront(new ExplosionState(battle, battle.RequiredRules, new BattleAttack(type, unit, weapon, weapon), voxel, voxel, null,
                lowerWeapon: false, range: 0, explosionCounter: 0, place: place));
        }

        public override void Think() => battle.PopState();
    }
}
