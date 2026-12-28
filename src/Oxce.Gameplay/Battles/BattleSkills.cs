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

    /// <summary>The skill of the unit's action in the running command (<c>BattleAction::skillRules</c>, which the combat scripts read), or null for an action that is no skill's.</summary>
    internal RuntimeSkillRule? ActionSkillOf(BattleUnit? unit) => _actionSkill is { } active && active.Unit == unit ? active.Skill : null;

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
        var right = Inventory.HandItem(unit, right: true);
        var left = Inventory.HandItem(unit, right: false);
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
    /// <c>STR_SKILL_NEEDS_ITEM</c> (a script that already paid answers it in the event); a skill the soldier cannot pay whose action <c>handleAction</c> sends to targeting (a shot, a throw, whose
    /// instant grenade is armed, a psi or probe use, a turn mode) is chosen all the same and its click fails on the cost, while a launch, a hit or a priming skill is refused; a priming or unpriming
    /// skill returns from the menu without the weapon's checks and runs <c>handleNonTargetAction</c> (<see cref="RunSkillPriming"/>, with the <paramref name="fuse"/> the client's current action held);
    /// then the action goes on as <c>ActionMenuState::handleAction</c> does (the weapon's research and use checks; a medikit, scanner or launch, hit time and ammunition checks) and a throw, shot,
    /// launch, hit, psi attack, turn, walk, kneel, rethink or close quarters action is left for the unit's <see cref="Attack"/> with the skill (<see cref="SkillUsed"/>). With an aim in progress
    /// (<paramref name="aiming"/>) a result leaves the aim going on (<see cref="AimGoesOn"/>) instead of refusing.
    /// </summary>
    internal CampaignReason? UseSkillAction(BattleResearchGate research, int unitId, string skillId, int fuse = 0, bool aiming = false)
    {
        // A new choice replaces the aim a former one left the unit (SkillMenuState sets the action anew); the choice keeps its own when the rules answer with one (BeginSkillAim). A choice
        // refused before skillUse ran changes nothing, so the former aim stays; one refused after it is the reference's targeting = false (the script stopped the action, or the time units fell
        // short of a launch, a hit or a priming skill with no aim) or an action with no weapon left: the former aim is gone, as the client's is.
        var unit = UnitById(unitId);
        var former = unit?.SkillAim;
        if (unit is not null) unit.SkillAim = null;
        var reason = UseSkillChoice(research, unitId, skillId, fuse, aiming, out var replaced);
        if (reason is not null && !replaced && unit is not null) unit.SkillAim = former;
        return reason;
    }

    /// <summary>
    /// The answer of a skill chosen during an aim whose choice ended with a result (<c>TileEngine::skillUse</c>'s time units, <c>handleAction</c>'s research and <c>canUseWeapon</c> checks, the
    /// launch's and the hit's checks, a medikit with nobody to treat): <c>handleAction</c> only sets the result and pops, so targeting stays set and the aim goes on as the skill's action and
    /// weapon. A psi amp's panic, mind control or use and a mind probe's use stay that action (the psi branch's <c>PsiAttackBState</c> and the probe branch fail on the cost without turning the
    /// unit), and so does a launch (<c>launchAction</c> turns the unit and the projectile state fails on the time units or the ammunition; the host keeps the aim so that its launch skips the
    /// launch's own check, <see cref="BattleSkillAim.WaivesUseChecks"/>). A shot whose result was the research or <c>canUseWeapon</c> check (<paramref name="useResult"/>) stays the shot and its
    /// click fires (<c>ProjectileFlyBState</c> asks neither; the host keeps the aim so that click alone skips them), and so does the psi or probe action. Any other aim's click reaches <c>primaryAction</c>'s last branch with nothing
    /// the projectile state can carry out, so it only turns the unit (<see cref="SkillUsed.TurnOnly"/>), and a hit with a result is an action of none (<see cref="SkillUsed.NoAction"/>).
    /// </summary>
    private CampaignReason? AimGoesOn(BattleUnit unit, RuntimeSkillRule skill, BattleAimKind kind, BattleItem weapon, bool spentByScript, string result, bool useResult, int place)
    {
        var real = kind is BattleAimKind.Panic or BattleAimKind.MindControl or BattleAimKind.Launch ||
            kind == BattleAimKind.Use && weapon.Rule.BattleType is RuntimeBattleItem.PsiAmpBattleType or RuntimeBattleItem.MindProbeBattleType ||
            useResult && kind is BattleAimKind.AutoShot or BattleAimKind.SnapShot or BattleAimKind.AimedShot;
        var used = new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, spentByScript, result, CurrentWaypoints(weapon), weapon.BattleRule.Combat.SprayWaypoints, TurnOnly: !real,
            NoAction: !real && kind == BattleAimKind.Hit);
        // A psi or probe action whose cost fell short is checked again by its click, which fails as the reference's does, so only the turn-only aim, the aim that skips the use checks and the
        // launch (whose launch then skips handleAction's checks too and turns before the projectile state fails on the time units or the ammunition) are kept.
        if (!real || useResult || kind == BattleAimKind.Launch) BeginSkillAim(unit, used, place);
        else Events.Insert(place, used);
        return null;
    }

    /// <summary>Keeps the aim the choice left the unit (<see cref="BattleUnit.SkillAim"/>) and raises its event.</summary>
    private void BeginSkillAim(BattleUnit unit, SkillUsed used, int place)
    {
        unit.SkillAim = new BattleSkillAim(used.SkillId, used.Kind!.Value, used.ItemId, used.TurnOnly, used.NoAction);
        Events.Insert(place, used);
    }

    /// <summary>The aim a skill chosen during another aim left the unit, when the attack names its skill, kind and weapon (the aim's click, or another action of that aim such as a spray), or null.</summary>
    internal BattleSkillAim? SkillAimOf(int unitId, string skillId, BattleAimKind kind, int itemId) =>
        UnitById(unitId)?.SkillAim is { } aim && aim.SkillId == skillId && aim.Kind == kind && aim.ItemId == itemId ? aim : null;

    /// <summary>Ends the aim a skill chosen during another aim left the unit (<c>cancelCurrentAction</c>, <c>cancelAllActions</c>, or another action chosen).</summary>
    internal void EndSkillAim(int? unitId)
    {
        if (unitId is { } id && UnitById(id) is { } unit) unit.SkillAim = null;
    }

    /// <summary><c>cancelAllActions</c> of one player's client: the aims of the units that player's slot controls end; another slot's stay.</summary>
    internal void EndSkillAims(BattleController slot)
    {
        if (slot.Kind != BattleControllerKind.Player) return;
        foreach (var unit in _units)
            if (unit.Controller == slot)
                unit.SkillAim = null;
    }

    /// <summary><c>requestEndTurn</c>'s <c>cancelCurrentAction</c>: no aim outlives the turn.</summary>
    internal void EndSkillAims()
    {
        foreach (var unit in _units) unit.SkillAim = null;
    }

    /// <summary>Whether the running command is the click of the unit's aim that skips the research and <c>canUseWeapon</c> checks (<see cref="BattleSkillAim.WaivesUseChecks"/>).</summary>
    private bool UseChecksWaived(BattleUnit unit) => _waiveUseChecks && SkillRuns(unit);

    /// <summary>Set only while <see cref="SkillAttack"/> runs the click of an aim that skips the use checks; never saved.</summary>
    private bool _waiveUseChecks;

    private CampaignReason? UseSkillChoice(BattleResearchGate research, int unitId, string skillId, int fuse, bool aiming, out bool replaced)
    {
        replaced = false;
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
        // The result of a skill that could not pay (a script that paid has changed the battle, so its command goes on and says nothing).
        var message = haveTimeUnits ? "" : ShortfallMessage(shortfall);

        // From here the reference's action is the skill's (btnActionMenuItemClick set its type, weapon and skill before skillUse).
        replaced = true;
        var before = Changes;
        var values = Hooks.SkillUseUnit(this, unit, weapon, skill, type, haveTimeUnits, new BattleSkillUseValues(true, false));
        // A script that wrote the battle (a tag, the time units, a flashed message) or paid has changed it: whatever refusal is left is an answer in the event instead, as the reference's writes stand.
        var answered = values.SpendCost || Changes != before;
        // The choice comes before what it costs and what it does (ADR 0055), and after what the script wrote while it was decided.
        var chosenAt = Events.Count;
        if (values.SpendCost)
        {
            unit.SpendCost(cost);
            MarkChanged();
        }
        // A refusal that is left once a script paid is an answer that cannot undo the payment: the choice ends with the message in the event.
        CampaignReason? Stopped(string key) => answered ? Done(key) : BattleAttackReasons.ForMessage(key);
        CampaignReason? Done(string result = "")
        {
            Events.Insert(chosenAt, new SkillUsed(unit.Id, skill.Id, null, -1, values.SpendCost, result));
            return null;
        }

        if (!values.ContinueAction || type == BattleActionType.None) return message.Length != 0 && !values.SpendCost ? (answered ? Done(message) : BattleAttackReasons.ForMessage(message)) : Done();
        if (weapon is null) return Stopped(BattleSkillReasons.NeedsItem);
        var kind = SkillAimKind(type)!.Value;
        var instantGrenade = type == BattleActionType.Throw && weapon.Rule.BattleType == RuntimeBattleItem.GrenadeBattleType;
        var usesItem = type == BattleActionType.Use && weapon.Rule.BattleType is RuntimeBattleItem.MedikitBattleType or RuntimeBattleItem.ScannerBattleType;
        var useChecked = false;
        if (message.Length != 0 && !values.SpendCost)
        {
            // handleAction's research and use checks still run after skillUse set the result (a throw and a priming skill skip them), and their result replaces it.
            if (type is not (BattleActionType.Throw or BattleActionType.Prime or BattleActionType.Unprime))
            {
                if (CanUseWeapon(research, weapon, unit, false, type) is { Usable: false } unusable)
                    return aiming ? AimGoesOn(unit, skill, kind, weapon, false, unusable.Message, useResult: true, chosenAt) : answered ? Done(unusable.Message) : BattleAttackReasons.ForMessage(unusable.Message);
                useChecked = true;
            }
            // TileEngine::skillUse only sets the action's result. A medikit's and a scanner's use go on into handleAction's own branches below (nobody to treat replaces the result, a normal
            // medikit with a target opens its screen without a time unit test, the others fail on spendTU). With an aim in progress any other aim goes on with the result. With none, the launch's
            // and the hit's branches stop on haveTU and a priming skill returns before handleAction (handleNonTargetAction shows the result), so those are refused; every other action reaches
            // handleAction's final else, which starts targeting whatever the result holds and shows nothing (handleNonTargetAction waits while targeting): the aim begins (an instant grenade is
            // armed first) and its click runs the real action, which turns the unit and fails on the time units (a psi or probe use fails on the cost without turning).
            if (!usesItem)
            {
                if (aiming) return AimGoesOn(unit, skill, kind, weapon, false, message, useResult: false, chosenAt);
                if (type is BattleActionType.Launch or BattleActionType.Hit or BattleActionType.Prime or BattleActionType.Unprime) return answered ? Done(message) : BattleAttackReasons.ForMessage(message);
                if (instantGrenade)
                {
                    ArmInstantGrenade(weapon);
                    MarkChanged();
                }
                Events.Insert(chosenAt, new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, false, "", CurrentWaypoints(weapon), weapon.BattleRule.Combat.SprayWaypoints));
                return null;
            }
        }
        if (type is BattleActionType.Prime or BattleActionType.Unprime)
        {
            // btnActionMenuItemClick returns here, before handleAction: no research or use check. With an aim in progress targeting is still set, so handleNonTargetAction does nothing: the
            // skill becomes an aim of the prime kind and its click only turns the unit (primaryAction's last branch).
            if (aiming)
            {
                BeginSkillAim(unit, new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, values.SpendCost, TurnOnly: true), chosenAt);
                return null;
            }
            // A result the skill's check left (a script paid) is only shown by handleNonTargetAction.
            if (message.Length != 0) return Stopped(message);
            return RunSkillPriming(unit, weapon, skill, type == BattleActionType.Prime, fuse, values.SpendCost, answered, chosenAt);
        }

        // handleAction: the research and the use checks come first (a throw is exempt).
        if (type != BattleActionType.Throw && !useChecked)
        {
            var usable = CanUseWeapon(research, weapon, unit, false, type);
            if (!usable.Usable) return aiming ? AimGoesOn(unit, skill, kind, weapon, values.SpendCost, usable.Message, useResult: true, chosenAt) : Stopped(usable.Message);
        }
        if (usesItem)
        {
            if (!aiming)
            {
                // The choice's event comes before the use's; a use that ends with a result is the refusal, or once a script paid the choice's message.
                var done = RunSkillAction(unit, skill, () => UseItemAction(research, unit.Id, weapon.Id, default));
                if (done is null) Events.Insert(chosenAt, new SkillUsed(unit.Id, skill.Id, null, -1, values.SpendCost));
                return done is { TextKey.Length: > 0 } stopped && answered ? Done(stopped.TextKey) : done;
            }
            // With an aim in progress targeting is still set: the screen opens (handleAction uses the item) and the aim goes on as one of the use kind, whose click only turns the unit. A use that
            // ended with a result (nobody to treat, a scanner that cannot be paid) leaves the same aim with the result: one choice, one event.
            var used = RunSkillAction(unit, skill, () => UseItemAction(research, unit.Id, weapon.Id, default));
            if (used is { TextKey.Length: > 0 } result) return AimGoesOn(unit, skill, kind, weapon, values.SpendCost, result.TextKey, useResult: false, chosenAt);
            if (used is not null) return used;
            Events.Insert(chosenAt, new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, values.SpendCost, TurnOnly: true));
            unit.SkillAim = new BattleSkillAim(skill.Id, kind, weapon.Id, TurnOnly: true, NoAction: false);
            return null;
        }
        if (type == BattleActionType.Launch)
        {
            // The launch's own check, with the skill's cost and the time units left after the script. With an aim in progress the launch aim goes on with the result.
            var unready = RunSkillAction(unit, skill, () => LaunchPrecheck(unit, weapon));
            if (unready is not null && aiming && unready.TextKey is { Length: > 0 } key) return AimGoesOn(unit, skill, kind, weapon, values.SpendCost, key, useResult: false, chosenAt);
            if (unready is not null) return answered ? Done() : unready;
        }
        // handleAction's BA_HIT branch only checks and pops: the time units, then a unit in the facing direction or a part of the terrain to strike (else STR_THERE_IS_NO_ONE_THERE, and the action
        // becomes none). With an aim in progress (targeting still set) nothing strikes and the aim goes on as a hit one whose click only turns the unit.
        if (type == BattleActionType.Hit && aiming)
        {
            var atTerrain = !ValidMeleeRange(unit.RequiredPosition, unit.Direction, unit, null, out _);
            if (atTerrain && !ValidTerrainMeleeRange(unit, weapon, false, out _, out _))
                return AimGoesOn(unit, skill, kind, weapon, values.SpendCost, BattleAttackReasons.NoOneThere, useResult: false, chosenAt);
            BeginSkillAim(unit, new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, values.SpendCost, TurnOnly: true, AtTerrain: atTerrain), chosenAt);
            return null;
        }
        // An instant grenade (<c>BA_THROW</c> of a grenade) is armed by the choice itself (<c>setFuseTimer(0)</c>, <c>setFuseEnabled(true)</c>).
        if (instantGrenade)
        {
            ArmInstantGrenade(weapon);
            MarkChanged();
        }
        Events.Insert(chosenAt, new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, values.SpendCost, "", CurrentWaypoints(weapon), weapon.BattleRule.Combat.SprayWaypoints));
        return null;
    }

    /// <summary>
    /// <c>BattlescapeGame::handleNonTargetAction</c> for a priming or unpriming skill: the skill's cost is paid (<c>spendTU</c>, the script may have paid it already), then the weapon's fuse is set to
    /// <paramref name="fuse"/> (the value the action last held; -1 primes nothing, as <c>_currentAction.value &gt; -1</c> asks) or cleared, the unit's light moves and the sight around it is updated.
    /// The weapon's own offers and <c>canUseWeapon</c> are not asked (the menu returned before <c>handleAction</c>). A time unit shortfall is the action's result: a refusal while nothing was spent.
    /// </summary>
    private CampaignReason? RunSkillPriming(BattleUnit unit, BattleItem weapon, RuntimeSkillRule skill, bool prime, int fuse, bool spentByScript, bool changedBattle, int place)
    {
        CampaignReason? Done(string result = "")
        {
            Events.Insert(place, new SkillUsed(unit.Id, skill.Id, null, -1, spentByScript, result));
            return null;
        }
        if (prime && fuse < 0) return Done();
        var cost = BattleActionCost.For(RequiredRules, prime ? BattleActionType.Prime : BattleActionType.Unprime, unit, weapon, skill);
        // Without a script's payment the same cost was tested by the caller and a shortfall ended there, so only the script's payment can leave one here (the refusal arm is defensive).
        if (cost.Shortfall() is var shortfall && shortfall != BattleActionShortfall.None)
            return changedBattle ? Done(ShortfallMessage(shortfall)) : BattleAttackReasons.ForMessage(ShortfallMessage(shortfall));
        // The skill and the priming come before the time units, the fuse and the light they changed (ADR 0055).
        unit.SpendCost(cost);
        weapon.SetFuseTimer(prime ? fuse : -1, weapon.BattleRule);
        var position = unit.RequiredPosition;
        Field.CalculateLighting(BattleLightLayer.Units, position);
        Sight().CalculateFov(position, VisibilityUpdateRange(weapon), updateTiles: false);
        MarkChanged();
        Events.Insert(place, new SkillUsed(unit.Id, skill.Id, null, -1, spentByScript, ""));
        Events.Insert(place + 1, PrimingOf(unit.Id, weapon, prime, fuse));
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
        // The aim a choice during another aim left after the research or canUseWeapon check fires as the projectile or psi state would, without those checks (AimGoesOn).
        var waive = SkillAimOf(unitId, skillId, kind, itemId) is { WaivesUseChecks: true };
        // The click that chose the skill armed an instant grenade, and the throw is only reached through it: a throw sent without the choice arms it itself, and puts it back if the throw is refused.
        if (kind != BattleAimKind.Throw || weapon.Rule.BattleType != RuntimeBattleItem.GrenadeBattleType) return RunSkillAction(unit, skill, attack, waive);
        var (timer, enabled) = (weapon.FuseTimer, weapon.FuseEnabled);
        // Not counted as a change while the throw may still be refused; one that is done marks the battle.
        weapon.SetTrialFuse(0, true);
        var reason = RunSkillAction(unit, skill, attack, waive);
        if (reason is not null) weapon.SetTrialFuse(timer, enabled);
        return reason;
    }

    private T RunSkillAction<T>(BattleUnit unit, RuntimeSkillRule skill, Func<T> run, bool waiveUseChecks = false)
    {
        _actionSkill = (unit, skill);
        _waiveUseChecks = waiveUseChecks;
        try
        {
            return run();
        }
        finally
        {
            _actionSkill = null;
            _waiveUseChecks = false;
        }
    }
}

/// <summary>
/// The aim a skill chosen during another aim left a unit (the reference's <c>_currentAction</c> with <c>targeting</c> still set, which the client holds): kept by the host only where the click
/// differs from the action's own attack. <see cref="TurnOnly"/>: the click only turns the unit (<see cref="SkillUsed.TurnOnly"/>, with <see cref="NoAction"/> for an action of none); else the
/// click is the action itself with <c>handleAction</c>'s checks skipped (<see cref="WaivesUseChecks"/>: the research and <c>canUseWeapon</c>, and a launch's time unit and ammunition check, which the
/// projectile state makes after the turn).
/// </summary>
internal readonly record struct BattleSkillAim(string SkillId, BattleAimKind Kind, int ItemId, bool TurnOnly, bool NoAction)
{
    public bool WaivesUseChecks => !TurnOnly;
}

internal sealed partial class BattleUnit
{
    /// <summary>
    /// The aim a skill chosen during another aim left the unit (<see cref="BattleSkillAim"/>), or null; kept by unit so another player's command leaves it, ended by the unit's next choice, another of
    /// its actions, a selection change, a move, the inventory and the end of the turn; not saved: a loaded battle has no aim.
    /// </summary>
    internal BattleSkillAim? SkillAim { get; set; }
}
