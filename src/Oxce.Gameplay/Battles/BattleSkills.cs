using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// Skills (Phase 7 branch 6 S15): <c>BattleUnit::skillMenuCheck</c>, <c>SkillMenuState</c> (the menu of the soldier's skills with the weapon each chooses and what it costs),
/// <c>SkillMenuState::btnActionMenuItemClick</c> and <c>TileEngine::skillUse</c> with the <c>skillUseUnit</c> hook. A skill's action goes on as the weapon's own would: an <see cref="Attack"/> with
/// <see cref="Attack.Skill"/> runs it with the weapon the skill chose, paying the skill's cost. The reference keeps the skill in the current action while the player aims; the battle keeps it
/// for the length of the one command that runs the action (<see cref="_actionSkill"/>).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>The menu lists at most this many skills (it has the hotkeys of the five action lines).</summary>
    private const int SkillMenuLines = 5;

    /// <summary>The skill the unit's action in the running command pays and chooses its weapon by (<c>BattleAction::skillRules</c>); never saved, set only while that command runs.</summary>
    private (BattleUnit Unit, RuntimeSkillRule Skill)? _actionSkill;

    /// <summary>The cost of an action of the unit's own: the skill's, when the running command is the unit's skill action, else the weapon's.</summary>
    private BattleActionCost OwnActionCost(BattleActionType type, BattleUnit unit, BattleItem? weapon) =>
        BattleActionCost.For(RequiredRules, type, unit, weapon, _actionSkill is { } active && active.Unit == unit ? active.Skill : null);

    /// <summary>
    /// Whether the running command is the unit's skill action. The reference's skill menu leaves the weapon's own menu filters aside (the offered shot, the throw and hit costs, the psi amp's costs,
    /// the use line), so a skill's attack skips the offers and is limited by <c>handleAction</c>'s checks, the ammunition and the skill's cost only.
    /// </summary>
    private bool SkillRuns(BattleUnit unit) => _actionSkill is { } active && active.Unit == unit;

    /// <summary>
    /// <c>Soldier::hasAllRequiredBonusesForSkill</c> with the menu's other tests: the soldier has every bonus the skill needs, the skill costs time units or mana, and a psi skill is there when needed.
    /// </summary>
    private static bool SkillQualifies(BattleUnit unit, RuntimeSkillRule skill)
    {
        if (!(skill.Cost.Time > 0 || skill.Cost.Mana > 0) || skill.IsPsiRequired && unit.Stats.PsiSkill <= 0) return false;
        foreach (var required in skill.RequiredBonuses)
        {
            var found = false;
            foreach (var owned in unit.SoldierBonusTypes)
                if (owned == required)
                {
                    found = true;
                    break;
                }
            if (!found) return false;
        }
        return true;
    }

    /// <summary>The soldier rule's skills, in its order, or none for a unit that is no soldier.</summary>
    private RuleHandleList<SkillRuleFamily>? SoldierSkills(BattleUnit unit) =>
        unit.SoldierId is not null && RequiredRules.Soldiers.TryGet(unit.UnitType, out var handle) ? RequiredRules.Soldiers[handle].Value.Skills : null;

    /// <summary>The unit's <c>_skillMenuCheck</c>, worked out when the unit is made from its soldier.</summary>
    private bool SkillMenuCheck(BattleUnit unit)
    {
        if (SoldierSkills(unit) is not { } skills) return false;
        foreach (var handle in skills)
            if (SkillQualifies(unit, RequiredRules.Skills[handle].Value)) return true;
        return false;
    }

    /// <summary>The skills the menu lists: the first five of the soldier's that qualify.</summary>
    private List<RuntimeSkillRule> OfferedSkills(BattleUnit unit)
    {
        var offered = new List<RuntimeSkillRule>(SkillMenuLines);
        if (SoldierSkills(unit) is not { } skills) return offered;
        foreach (var handle in skills)
        {
            if (offered.Count == SkillMenuLines) break;
            var skill = RequiredRules.Skills[handle].Value;
            if (SkillQualifies(unit, skill)) offered.Add(skill);
        }
        return offered;
    }

    private RuntimeSkillRule? OfferedSkill(BattleUnit unit, string skillId)
    {
        foreach (var skill in OfferedSkills(unit))
            if (skill.Id == skillId) return skill;
        return null;
    }

    /// <summary>
    /// <c>SkillMenuState::chooseWeaponForSkill</c>: no weapon for no action; else the item of the skill's named types (the right hand, the left, then, unless the hands only, the special weapons and the
    /// inventory, for each type in turn), else the item of the skill's battle type the same way.
    /// </summary>
    private BattleItem? SkillWeapon(BattleUnit unit, RuntimeSkillRule skill, BattleActionType type)
    {
        if (type == BattleActionType.None) return null;
        var right = HandItem(unit, right: true);
        var left = HandItem(unit, right: false);
        foreach (var name in skill.CompatibleWeapons)
        {
            if (right is not null && right.ItemType == name) return right;
            if (left is not null && left.ItemType == name) return left;
            if (skill.CheckHandsOnly) continue;
            foreach (var special in SpecialWeapons(unit))
                if (special.ItemType == name) return special;
            foreach (var item in OrderedInventoryOf(unit))
                if (item.ItemType == name) return item;
        }
        if (skill.BattleType == RuntimeBattleItem.NoneBattleType) return null;
        if (right is not null && right.Rule.BattleType == skill.BattleType) return right;
        if (left is not null && left.Rule.BattleType == skill.BattleType) return left;
        if (skill.CheckHandsOnly2) return null;
        foreach (var special in SpecialWeapons(unit))
            if (special.Rule.BattleType == skill.BattleType) return special;
        foreach (var item in OrderedInventoryOf(unit))
            if (item.Rule.BattleType == skill.BattleType) return item;
        return null;
    }

    /// <summary>The action of a skill's target mode (the aim it starts, or for a priming or unpriming skill the use done at once), or null for a skill with no action.</summary>
    private static BattleAimKind? SkillAimKind(BattleActionType type) => type switch
    {
        BattleActionType.Turn => BattleAimKind.Turn,
        BattleActionType.Walk => BattleAimKind.Walk,
        BattleActionType.Kneel => BattleAimKind.Kneel,
        BattleActionType.Rethink => BattleAimKind.Rethink,
        BattleActionType.CloseQuarters => BattleAimKind.CloseQuarters,
        BattleActionType.Prime => BattleAimKind.Prime,
        BattleActionType.Unprime => BattleAimKind.Unprime,
        BattleActionType.Throw => BattleAimKind.Throw,
        BattleActionType.AutoShot => BattleAimKind.AutoShot,
        BattleActionType.SnapShot => BattleAimKind.SnapShot,
        BattleActionType.AimedShot => BattleAimKind.AimedShot,
        BattleActionType.Launch => BattleAimKind.Launch,
        BattleActionType.Hit => BattleAimKind.Hit,
        BattleActionType.Use => BattleAimKind.Use,
        BattleActionType.MindControl => BattleAimKind.MindControl,
        BattleActionType.Panic => BattleAimKind.Panic,
        _ => null,
    };

    /// <summary>The skills a soldier of the viewer's side offers, or null when the unit is not the viewer's side's soldier on turn.</summary>
    internal BattleSkillMenuView? SkillMenu(BattleViewer viewer, int unitId)
    {
        if (ViewersUnitOnTurn(viewer, unitId) is not { SoldierId: not null } unit) return null;
        var items = new List<BattleSkillMenuItem>(SkillMenuLines);
        foreach (var skill in OfferedSkills(unit))
        {
            var type = (BattleActionType)skill.TargetMode;
            var weapon = SkillWeapon(unit, skill, type);
            var cost = unit.SkillActionCost(skill);
            // The accuracy shows for the throw, the shots, the launch and the hit of a weapon found.
            var shows = weapon is not null && type is BattleActionType.Throw or BattleActionType.AimedShot or BattleActionType.SnapShot or BattleActionType.AutoShot or BattleActionType.Launch
                or BattleActionType.Hit;
            items.Add(new BattleSkillMenuItem(skill.Id, SkillAimKind(type), weapon?.Id ?? -1, shows, shows ? FiringAccuracy(unit, weapon!, type) : 0, cost.Time, cost.Mana));
        }
        return new BattleSkillMenuView(unit.Id, items);
    }

    /// <summary>
    /// <c>SkillMenuState::btnActionMenuItemClick</c> and <c>TileEngine::skillUse</c>. A refusal comes before any change. The hook may spend the skill's cost and stop the action; a skill with no action,
    /// or whose hook stopped it ends here; one with no weapon is refused with
    /// <c>STR_SKILL_NEEDS_ITEM</c> (a script that already paid answers it in the event); an instant grenade is armed even when the soldier cannot pay (the throw then fails); a priming or unpriming
    /// skill returns from the menu without the weapon's checks and runs <c>handleNonTargetAction</c> (<see cref="RunSkillPriming"/>, with the <paramref name="fuse"/> the client's current action held);
    /// then the action goes on as <c>ActionMenuState::handleAction</c> does (the weapon's research and use checks; a medikit, scanner or launch, hit time and ammunition checks) and a throw, shot,
    /// launch, hit, psi attack, turn, walk, kneel, rethink or close quarters action is left for the unit's <see cref="Attack"/> with the skill (<see cref="SkillUsed"/>).
    /// </summary>
    internal CampaignReason? UseSkillAction(BattleResearchGate research, int unitId, string skillId, int fuse = 0, bool aiming = false)
    {
        // A new choice ends the aim a former one left; the choice leaves its own when the rules answer with one (BeginTurnOnlyAim).
        _turnOnlyAim = null;
        var reason = UseSkillChoice(research, unitId, skillId, fuse, aiming);
        // A result only (TileEngine::skillUse, handleAction's research, use, time unit and melee range checks) leaves targeting as it was: with an aim in progress the aim goes on as the skill's kind,
        // whose click only turns the unit (a hit that found nobody makes the action none), and the result is shown.
        if (!aiming || reason is not { Code: "battle.attack-refused", TextKey.Length: > 0 } || SelectionUnit(unitId, out var found) is not null) return reason;
        var unit = found!;
        var skill = OfferedSkill(unit, skillId)!;
        var weapon = SkillWeapon(unit, skill, (BattleActionType)skill.TargetMode);
        if (weapon is null || SkillAimKind((BattleActionType)skill.TargetMode) is not { } kind) return reason;
        BeginTurnOnlyAim(new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, false, reason.TextKey, CurrentWaypoints(weapon), weapon.BattleRule.Combat.SprayWaypoints, TurnOnly: true, NoAction: kind == BattleAimKind.Hit));
        return null;
    }

    /// <summary>The aim a skill chosen during another aim left, whose click only turns the unit (<see cref="SkillUsed.TurnOnly"/>): the client holds it as the current action, the host keeps what it was told.</summary>
    private (int UnitId, string SkillId, BattleAimKind Kind, int ItemId)? _turnOnlyAim;

    private void BeginTurnOnlyAim(SkillUsed used)
    {
        _turnOnlyAim = (used.UnitId, used.SkillId, used.Kind!.Value, used.ItemId);
        Events.Add(used);
    }

    /// <summary>Whether the skill's turn-only aim is the one a choice left and nothing has ended (<see cref="SkillUsed.TurnOnly"/>): a click sent for any other aim is one the rules never offered.</summary>
    internal bool TurnOnlyAimIs(int unitId, string skillId, BattleAimKind kind, int itemId) =>
        _turnOnlyAim is { } aim && aim == (unitId, skillId, kind, itemId);

    /// <summary>Ends the turn-only aim: an attack that is not its click, as a shot or a throw ends the aim in the client.</summary>
    internal void EndTurnOnlyAim() => _turnOnlyAim = null;

    private CampaignReason? UseSkillChoice(BattleResearchGate research, int unitId, string skillId, int fuse, bool aiming)
    {
        ArgumentNullException.ThrowIfNull(research);
        ArgumentNullException.ThrowIfNull(skillId);
        if (SelectionUnit(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        if (unit.Position is null) return BattleSelectionReasons.UnitUnknown;
        if (OfferedSkill(unit, skillId) is not { } skill) return BattleSkillReasons.NotOffered;
        var type = (BattleActionType)skill.TargetMode;
        // The client's value is the prime grenade menu's: a turn count of its buttons, or -1 for the cancelled menu (which primes nothing).
        if (type == BattleActionType.Prime && fuse is < -1 or > MaximumFixedFuseTurns) return BattlePrimeReasons.TurnsInvalid;
        var weapon = SkillWeapon(unit, skill, type);
        var cost = BattleActionCost.For(RequiredRules, type, unit, weapon, skill);
        var shortfall = cost.Shortfall();
        var haveTimeUnits = shortfall == BattleActionShortfall.None;
        // The result of a skill that could not pay: a refusal while nothing was spent (a script that paid has changed the battle, so its command goes on and says nothing).
        var message = haveTimeUnits ? "" : ShortfallMessage(shortfall);

        var values = Hooks.SkillUseUnit(unit, weapon, skill, type, haveTimeUnits, new BattleSkillUseValues(true, false));
        if (values.SpendCost)
        {
            unit.SpendCost(cost);
            MarkChanged();
        }
        // A refusal that is left once a script paid is an answer that cannot undo the payment: the choice ends with the message in the event.
        CampaignReason? Stopped(string key) => values.SpendCost ? Done(key) : BattleAttackReasons.ForMessage(key);
        CampaignReason? Done(string result = "")
        {
            Events.Add(new SkillUsed(unit.Id, skill.Id, null, -1, values.SpendCost, result));
            return null;
        }

        if (!values.ContinueAction || type == BattleActionType.None) return message.Length != 0 && !values.SpendCost ? BattleAttackReasons.ForMessage(message) : Done();
        if (weapon is null) return Stopped(BattleSkillReasons.NeedsItem);
        var kind = SkillAimKind(type)!.Value;
        var instantGrenade = type == BattleActionType.Throw && weapon.Rule.BattleType == RuntimeBattleItem.GrenadeBattleType;
        if (message.Length != 0 && !values.SpendCost)
        {
            // TileEngine::skillUse only sets the action's result; the click goes on, arms the grenade and the throw that follows fails on the time units.
            if (!instantGrenade) return BattleAttackReasons.ForMessage(message);
            ArmInstantGrenade(weapon);
            MarkChanged();
            Events.Add(new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, false, "", CurrentWaypoints(weapon), weapon.BattleRule.Combat.SprayWaypoints));
            return null;
        }
        if (type is BattleActionType.Prime or BattleActionType.Unprime)
        {
            // btnActionMenuItemClick returns here, before handleAction: no research or use check. With an aim in progress targeting is still set, so handleNonTargetAction does nothing: the
            // skill becomes an aim of the prime kind and its click only turns the unit (primaryAction's last branch).
            if (aiming)
            {
                Events.Add(new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, values.SpendCost));
                return null;
            }
            // A result the skill's check left (a script paid) is only shown by handleNonTargetAction.
            if (message.Length != 0) return Stopped(message);
            return RunSkillPriming(unit, weapon, skill, type == BattleActionType.Prime, fuse, values.SpendCost);
        }

        // handleAction: the research and the use checks come first (a throw is exempt).
        if (type != BattleActionType.Throw)
        {
            var usable = CanUseWeapon(research, weapon, unit, false, type);
            if (!usable.Usable) return Stopped(usable.Message);
        }
        if (type == BattleActionType.Use && weapon.Rule.BattleType is RuntimeBattleItem.MedikitBattleType or RuntimeBattleItem.ScannerBattleType)
        {
            // With an aim in progress targeting is still set: the screen opens (handleAction uses the item) and the aim goes on as one of the use kind, whose click only turns the unit.
            if (aiming) BeginTurnOnlyAim(new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, values.SpendCost, TurnOnly: true));
            else Events.Add(new SkillUsed(unit.Id, skill.Id, null, -1, values.SpendCost));
            return RunSkillAction(unit, skill, () => UseItemAction(research, unit.Id, weapon.Id, default));
        }
        if (type == BattleActionType.Launch)
        {
            // The launch's own check, with the skill's cost and the time units left after the script.
            var unready = RunSkillAction(unit, skill, () => LaunchPrecheck(unit, weapon));
            if (unready is not null) return values.SpendCost ? Done() : unready;
        }
        // handleAction's BA_HIT branch only checks and pops: the time units, then a unit in the facing direction or a part of the terrain to strike (else STR_THERE_IS_NO_ONE_THERE, and the action
        // becomes none). With an aim in progress (targeting still set) nothing strikes and the aim goes on as a hit one whose click only turns the unit.
        if (type == BattleActionType.Hit && aiming)
        {
            if (!ValidMeleeRange(unit.RequiredPosition, unit.Direction, unit, null, out _) && !ValidTerrainMeleeRange(unit, weapon, false, out _, out _))
                return BattleAttackReasons.ForMessage(BattleAttackReasons.NoOneThere);
            BeginTurnOnlyAim(new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, values.SpendCost, TurnOnly: true));
            return null;
        }
        // An instant grenade (<c>BA_THROW</c> of a grenade) is armed by the choice itself (<c>setFuseTimer(0)</c>, <c>setFuseEnabled(true)</c>).
        if (instantGrenade)
        {
            ArmInstantGrenade(weapon);
            MarkChanged();
        }
        Events.Add(new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, values.SpendCost, "", CurrentWaypoints(weapon), weapon.BattleRule.Combat.SprayWaypoints));
        return null;
    }

    /// <summary>
    /// <c>BattlescapeGame::handleNonTargetAction</c> for a priming or unpriming skill: the skill's cost is paid (<c>spendTU</c>, the script may have paid it already), then the weapon's fuse is set to
    /// <paramref name="fuse"/> (the value the action last held; -1 primes nothing, as <c>_currentAction.value &gt; -1</c> asks) or cleared, the unit's light moves and the sight around it is updated.
    /// The weapon's own offers and <c>canUseWeapon</c> are not asked (the menu returned before <c>handleAction</c>). A time unit shortfall is the action's result: a refusal while nothing was spent.
    /// </summary>
    private CampaignReason? RunSkillPriming(BattleUnit unit, BattleItem weapon, RuntimeSkillRule skill, bool prime, int fuse, bool spentByScript)
    {
        CampaignReason? Done(string result = "")
        {
            Events.Add(new SkillUsed(unit.Id, skill.Id, null, -1, spentByScript, result));
            return null;
        }
        if (prime && fuse < 0) return Done();
        var cost = BattleActionCost.For(RequiredRules, prime ? BattleActionType.Prime : BattleActionType.Unprime, unit, weapon, skill);
        // Without a script's payment the same cost was tested by the caller and a shortfall ended there, so only the script's payment can leave one here (the refusal arm is defensive).
        if (cost.Shortfall() is var shortfall && shortfall != BattleActionShortfall.None)
            return spentByScript ? Done(ShortfallMessage(shortfall)) : BattleAttackReasons.ForMessage(ShortfallMessage(shortfall));
        unit.SpendCost(cost);
        weapon.SetFuseTimer(prime ? fuse : -1, weapon.BattleRule);
        var position = unit.RequiredPosition;
        CalculateLighting(BattleLightLayer.Units, position);
        Sight().CalculateFov(position, VisibilityUpdateRange(weapon), updateTiles: false);
        MarkChanged();
        Done();
        Events.Add(prime ? new ItemPrimed(unit.Id, weapon.Id, fuse) : new ItemUnprimed(unit.Id, weapon.Id));
        return null;
    }

    /// <summary>
    /// The click of a turn, walk, kneel, rethink or close quarters skill's aim (<c>primaryAction</c>'s last branch: <c>UnitTurnBState</c> in front of <c>ProjectileFlyBState</c>): the unit turns towards
    /// the tile at the usual cost per eighth (a turret unit turns only its turret), then the projectile state looks only at the skill's cost (<c>haveTU</c>: its message is the action's result, shown
    /// after the turn) and, finding no ammunition for the action, stops. The skill's cost is not paid. Only a skill's attack reaches it (<see cref="SkillAttack"/> found the skill, the action and the
    /// weapon). A click that changed nothing and has no message to show is <see cref="BattleAttackReasons.NotPerformed"/>.
    /// </summary>
    internal CampaignReason? SkillTargetAction(int unitId, int itemId, BattleAimKind kind, BattlePosition target, bool noAction = false)
    {
        if (SelectionUnit(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        if (unit.Position is null) return BattleSelectionReasons.UnitUnknown;
        if (!SkillRuns(unit)) return BattleSkillReasons.NotOffered;
        if (WeaponOf(unit, itemId) is not { } weapon) return BattleAttackReasons.WeaponUnavailable;
        if (!Contains(target)) return BattleShotReasons.TargetOutside;
        var cost = OwnActionCost(AimType(kind), unit, weapon);
        var turn = new TargetTurnState(this, unit, target);
        PushFront(turn);
        RunStates();
        // ProjectileFlyBState::init: the time units are tested after the turn took its own; the message is the projectile state's, then the turn's.
        // (a hit that found nobody is an action of none: ProjectileFlyBState tests no cost and finds no ammunition to ask for)
        var message = !noAction && cost.Shortfall() is var shortfall && shortfall != BattleActionShortfall.None ? ShortfallMessage(shortfall) : turn.Result;
        if (!turn.Changed) return message.Length == 0 ? BattleAttackReasons.NotPerformed : BattleAttackReasons.ForMessage(message);
        if (message.Length != 0) Events.Add(new UnitAttackStopped(unit.Id, weapon.Id, kind, message));
        MarkChanged();
        return null;
    }

    private static void ArmInstantGrenade(BattleItem weapon)
    {
        weapon.FuseTimer = 0;
        weapon.FuseEnabled = true;
    }

    /// <summary>
    /// An attack that is a skill's action (<see cref="Attack.Skill"/>): the skill must be one the unit offers, the attack the action it targets and the weapon the one it chooses; then the attack
    /// runs with the skill's cost (<see cref="OwnActionCost"/>) and the skill's weapon found wherever the unit carries it.
    /// </summary>
    internal CampaignReason? SkillAttack(int unitId, string skillId, BattleAimKind kind, int itemId, Func<CampaignReason?> attack)
    {
        ArgumentNullException.ThrowIfNull(skillId);
        if (SelectionUnit(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        if (OfferedSkill(unit, skillId) is not { } skill) return BattleSkillReasons.NotOffered;
        if ((int)AimType(kind) != skill.TargetMode) return BattleSkillReasons.ActionMismatch;
        if (SkillWeapon(unit, skill, (BattleActionType)skill.TargetMode) is not { } weapon || weapon.Id != itemId) return BattleSkillReasons.WeaponMismatch;
        // The click that chose the skill armed an instant grenade, and the throw is only reached through it: a throw sent without the choice arms it itself, and puts it back if the throw is refused.
        if (kind != BattleAimKind.Throw || weapon.Rule.BattleType != RuntimeBattleItem.GrenadeBattleType) return RunSkillAction(unit, skill, attack);
        var (timer, enabled) = (weapon.FuseTimer, weapon.FuseEnabled);
        ArmInstantGrenade(weapon);
        var reason = RunSkillAction(unit, skill, attack);
        if (reason is not null) (weapon.FuseTimer, weapon.FuseEnabled) = (timer, enabled);
        return reason;
    }

    private T RunSkillAction<T>(BattleUnit unit, RuntimeSkillRule skill, Func<T> run)
    {
        _actionSkill = (unit, skill);
        try
        {
            return run();
        }
        finally
        {
            _actionSkill = null;
        }
    }
}
