namespace Oxce.Gameplay.Contracts;

/// <summary>
/// One line of a soldier's skill menu (<c>SkillMenuState::addItem</c>): the skill (its ID is its text key), the aimed action it targets (null when it targets none the menu knows: a skill with
/// no action; a priming or unpriming skill shows <see cref="BattleAimKind.Prime"/> or <see cref="BattleAimKind.Unprime"/> and is done by <see cref="UseSkill"/> at once), the weapon it chose (<see cref="ItemId"/>, -1 for none), the accuracy it shows (<see cref="HasAccuracy"/>:
/// the throw, the shots, the launch and the hit of a weapon found), and what it costs in time units and mana (the line shows the time units, or the mana when there are none).
/// </summary>
public sealed record BattleSkillMenuItem(string SkillId, BattleAimKind? Kind, int ItemId, bool HasAccuracy, int Accuracy, int TimeUnits, int Mana);

/// <summary>
/// The skills a soldier of the viewer's side offers (<c>SkillMenuState</c>'s constructor): at most the first five of the soldier's skills whose required soldier bonuses it has, that cost time units
/// or mana, and whose psi skill it has (<c>skillMenuCheck</c> says whether any qualifies).
/// </summary>
public sealed record BattleSkillMenuView(int UnitId, IReadOnlyList<BattleSkillMenuItem> Items);

/// <summary>
/// Chooses a skill from the menu (<c>SkillMenuState::btnActionMenuItemClick</c>, Phase 7 branch 6 S15): the skill's weapon is found (the named items, then the battle type, in the hands, the special
/// weapons and the inventory), <c>skillUseUnit</c> runs (a skill's script may spend the cost and stop the action), and the action the skill targets goes on as the weapon's own would
/// (<c>ActionMenuState::handleAction</c>): a medikit's, scanner's or mind probe's use is done at once; a throw, a shot, a launch, a hit or a psi attack is chosen (<see cref="SkillUsed"/>) and the
/// unit then attacks with <see cref="Attack.Skill"/> naming the skill, paying the skill's cost and not the weapon's. A turn, walk, kneel, rethink or close quarters skill is chosen the same way
/// (its attack turns the unit towards the tile). A priming or unpriming skill is done at once (<c>handleNonTargetAction</c>): <see cref="Fuse"/> is the value the client's current action last held
/// (the prime grenade menu's choice, 0 as a new action has it, -1 once that menu was cancelled, which primes nothing); the host keeps no such action (ADR 0042).
/// </summary>
public sealed record UseSkill(int UnitId, string SkillId, int Fuse = 0, bool Aiming = false) : IBattleCommand, IUnitCommand;

/// <summary>
/// A skill was chosen (<c>TileEngine::skillUse</c> ran): <see cref="Kind"/> is the aimed action the unit attacks with next, with <see cref="ItemId"/> the weapon the skill chose (both null and -1
/// when the skill's action went on to its end or stopped: a use done at once, no action or a script that stopped it), <see cref="SpentCost"/> says the skill's script paid its cost, and
/// <see cref="Message"/> is the action's result when the skill could not go on after its script paid (<c>STR_SKILL_NEEDS_ITEM</c>, an empty text otherwise).
/// <see cref="Waypoints"/> and <see cref="SprayWaypoints"/> are the weapon's limits (<c>getCurrentWaypoints</c>, the spray's rule), which the aim of a weapon carried outside the hands cannot ask the
/// weapon's own menu for. A skill chosen with no aim in progress whose time units fell short still starts the aim of a shot, a throw, a psi or probe use or a turn mode (<c>handleAction</c>'s
/// last branch sets targeting whatever the result holds, and nothing is shown while targeting): its click is the real action, which fails on the cost (after turning the unit, but for the psi
/// and probe uses). A skill chosen while an aim was in progress leaves the aim going on as the skill's kind (targeting stays set), with its result in <see cref="Message"/>.
/// <see cref="TurnOnly"/> is set when the click of that aim only turns the unit (<c>primaryAction</c>'s last branch with nothing the projectile state can carry out): a hit, a medikit or
/// scanner screen opened, a priming or unpriming skill, or a shot, throw, turn-mode or other use whose time units fell short. A psi amp's or mind probe's aim and a launch stay the real
/// action: a psi or probe click fails on the cost without turning (<c>PsiAttackBState</c>, the probe branch); a launch's launch turns the unit first and fails in the projectile state. So
/// does a shot whose result was the research or <c>canUseWeapon</c> check: its click fires as <c>ProjectileFlyBState</c> does, without those checks. <see cref="NoAction"/>: a hit that found
/// nobody to strike, or any hit with a result, turns the action into none, whose click tests no cost. <see cref="AtTerrain"/>: a hit chosen while an aim was in progress has no unit in front, only a part of the terrain.
/// </summary>
public sealed record SkillUsed(int UnitId, string SkillId, BattleAimKind? Kind, int ItemId, bool SpentCost, string Message = "", int Waypoints = 0, int SprayWaypoints = 0, bool TurnOnly = false, bool NoAction = false,
    bool AtTerrain = false) : Campaigns.ICampaignEvent;

/// <summary>
/// The right click or Esc that ends an aim (<c>cancelCurrentAction</c> while targeting), and the psi button that replaces one: the aim a skill's choice left the unit (<see cref="SkillUsed"/>),
/// which the host keeps for the clicks that are not the action's own attack, ends. The client sends it for a skill's aim only, as it ends it (the host keeps no other aim); nothing else changes
/// and no event is raised.
/// </summary>
public sealed record CancelAction(int UnitId) : IBattleCommand, IUnitCommand;
