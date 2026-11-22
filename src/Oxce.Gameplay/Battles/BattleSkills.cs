using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>The reasons the skills refuse (Phase 7 branch 6 S15).</summary>
internal static class BattleSkillReasons
{
    internal static readonly CampaignReason NotOffered = new("battle.skill-not-offered",
        "The unit is no soldier, or the skill is not one of the first five the soldier offers (its soldier bonuses, a cost in time units or mana, and the psi skill it needs).");

    internal static readonly CampaignReason ActionUnsupported = new("battle.skill-action-unsupported",
        "The skill primes or unprimes its weapon, or turns, walks, kneels, rethinks or fights at close quarters: the reference runs these from the player's targeting click (a priming with the fuse the action last held, a turn paid per eighth), and the battle keeps no player action between commands (the client of Phase 7 branch 6 S27 owns the click).");

    internal static readonly CampaignReason WeaponMismatch = new("battle.skill-weapon-mismatch",
        "The weapon is not the one the skill chooses for the unit (the named items, then the type of item the skill names, in the hands, the special weapons and the inventory).");

    internal static readonly CampaignReason ActionMismatch = new("battle.skill-action-mismatch",
        "The attack is not the action the skill targets.");

    internal const string NeedsItem = "STR_SKILL_NEEDS_ITEM";
}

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

    /// <summary>The aimed action of a skill's target mode, or null for one the menu has no action for.</summary>
    private static BattleAimKind? SkillAimKind(BattleActionType type) => type switch
    {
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
            items.Add(new BattleSkillMenuItem(skill.Id, SkillAimKind(type), weapon?.Id ?? -1, shows, shows ? FiringAccuracy(unit, weapon!, type) : 0, cost.Time, cost.Mana,
                type != BattleActionType.None && SkillAimKind(type) is null));
        }
        return new BattleSkillMenuView(unit.Id, items);
    }

    /// <summary>
    /// <c>SkillMenuState::btnActionMenuItemClick</c> and <c>TileEngine::skillUse</c>. A refusal comes before any change. The hook may spend the skill's cost and stop the action; a skill with no action,
    /// or whose hook stopped it ends here (a priming or unpriming one, and the turn, walk, kneel, rethink and close quarters ones, are refused); one with no weapon is refused with
    /// <c>STR_SKILL_NEEDS_ITEM</c> (a script that already paid answers it in the event); an instant grenade is armed even when the soldier cannot pay (the throw then fails); then the action goes on
    /// as <c>ActionMenuState::handleAction</c> does (the weapon's research and use checks; a medikit, scanner or launch, hit time and ammunition checks) and a throw, shot, launch, hit or psi attack is left
    /// for the unit's <see cref="Attack"/> with the skill (<see cref="SkillUsed"/>).
    /// </summary>
    internal CampaignReason? UseSkillAction(BattleResearchGate research, int unitId, string skillId)
    {
        ArgumentNullException.ThrowIfNull(research);
        ArgumentNullException.ThrowIfNull(skillId);
        if (SelectionUnit(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        if (unit.Position is null) return BattleSelectionReasons.UnitUnknown;
        if (OfferedSkill(unit, skillId) is not { } skill) return BattleSkillReasons.NotOffered;
        var type = (BattleActionType)skill.TargetMode;
        if (type != BattleActionType.None && SkillAimKind(type) is null) return BattleSkillReasons.ActionUnsupported;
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
            Events.Add(new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, false));
            return null;
        }

        // handleAction: the research and the use checks come first (a throw is exempt).
        if (type != BattleActionType.Throw)
        {
            var usable = CanUseWeapon(research, weapon, unit, false, type);
            if (!usable.Usable) return Stopped(usable.Message);
        }
        if (type == BattleActionType.Use && weapon.Rule.BattleType is RuntimeBattleItem.MedikitBattleType or RuntimeBattleItem.ScannerBattleType)
        {
            Events.Add(new SkillUsed(unit.Id, skill.Id, null, -1, values.SpendCost));
            return RunSkillAction(unit, skill, () => UseItemAction(research, unit.Id, weapon.Id, default));
        }
        if (type == BattleActionType.Launch)
        {
            // The launch's own check, with the skill's cost and the time units left after the script.
            var unready = RunSkillAction(unit, skill, () => LaunchPrecheck(unit, weapon));
            if (unready is not null) return values.SpendCost ? Done() : unready;
        }
        // An instant grenade (<c>BA_THROW</c> of a grenade) is armed by the choice itself (<c>setFuseTimer(0)</c>, <c>setFuseEnabled(true)</c>).
        if (instantGrenade)
        {
            ArmInstantGrenade(weapon);
            MarkChanged();
        }
        Events.Add(new SkillUsed(unit.Id, skill.Id, kind, weapon.Id, values.SpendCost));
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
        if (kind is BattleAimKind.Prime or BattleAimKind.Unprime || (int)AimType(kind) != skill.TargetMode) return BattleSkillReasons.ActionMismatch;
        if (SkillWeapon(unit, skill, (BattleActionType)skill.TargetMode) is not { } weapon || weapon.Id != itemId) return BattleSkillReasons.WeaponMismatch;
        // The click that chose the skill armed an instant grenade, and the throw is only reached through it: a throw sent without the choice arms it itself, and puts it back if the throw is refused.
        if (kind != BattleAimKind.Throw || weapon.Rule.BattleType != RuntimeBattleItem.GrenadeBattleType) return RunSkillAction(unit, skill, attack);
        var (timer, enabled) = (weapon.FuseTimer, weapon.FuseEnabled);
        ArmInstantGrenade(weapon);
        var reason = RunSkillAction(unit, skill, attack);
        if (reason is not null) (weapon.FuseTimer, weapon.FuseEnabled) = (timer, enabled);
        return reason;
    }

    private CampaignReason? RunSkillAction(BattleUnit unit, RuntimeSkillRule skill, Func<CampaignReason?> run)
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
