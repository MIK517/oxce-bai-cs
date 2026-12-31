
namespace Oxce.Gameplay.Contracts;

/// <summary>The attacks a weapon offers that take aim (<c>ActionMenuState</c>'s throw, shots, launch and hit).</summary>
public enum BattleAimKind
{
    Throw,
    AutoShot,
    SnapShot,
    AimedShot,
    Launch,
    Hit,

    /// <summary>The menu's priming line (Phase 7 branch 5 S8): sent as <see cref="PrimeItem"/>, not as an <see cref="Attack"/>.</summary>
    Prime,

    /// <summary>The menu's unpriming line: sent as <see cref="UnprimeItem"/>.</summary>
    Unprime,

    /// <summary>The psi amp's mind control line (<c>BA_MINDCONTROL</c>, Phase 7 branch 6 S13): an <see cref="Attack"/> at the tile of a unit.</summary>
    MindControl,

    /// <summary>The psi amp's panic line (<c>BA_PANIC</c>): an <see cref="Attack"/> at the tile of a unit.</summary>
    Panic,

    /// <summary>
    /// The line of an item's own use (<c>BA_USE</c>): a psi amp's named psi attack (S13) as an <see cref="Attack"/> at the tile of a unit; a medikit's (S14, an <see cref="Attack"/>
    /// that chooses its target: it uses a medikit of a heal, stimulant or painkiller type at once and opens the others for <see cref="UseMedikit"/>), a scanner's (no target) and a
    /// mind probe's (at the tile of a unit).
    /// </summary>
    Use,

    /// <summary>
    /// The target modes only a skill has (Phase 7 branch 6 S27b; <c>BA_TURN</c>, <c>BA_WALK</c>, <c>BA_KNEEL</c>, <c>BA_RETHINK</c> and <c>BA_CQB</c>): the click of an aim that names a skill (<see cref="Attack.Skill"/>) turns the
    /// unit towards the tile, as <c>primaryAction</c> does with any action that is not a shot, then <c>ProjectileFlyBState</c> stops at once (the skill's cost is only checked). Never sent without a skill.
    /// </summary>
    Turn,

    /// <inheritdoc cref="Turn"/>
    Walk,

    /// <inheritdoc cref="Turn"/>
    Kneel,

    /// <inheritdoc cref="Turn"/>
    Rethink,

    /// <inheritdoc cref="Turn"/>
    CloseQuarters,
}

/// <summary>The three things a medikit does (<c>BattleMediKitAction</c>'s values, which the <c>healUnit</c> script reads): heal a body part's wound, give a stimulant, give painkillers.</summary>
public enum BattleMedikitAction
{
    Heal = 1,
    Stimulant = 2,
    PainKiller = 4,
}

/// <summary>
/// One of a medikit's three actions on the unit its use line chose (<c>MedikitState</c>'s buttons, Phase 7 branch 6 S14): a medikit of the normal type opens (an <see cref="Attack"/> of
/// <see cref="BattleAimKind.Use"/> names the target in <see cref="MedikitOpened"/>) and each use takes the time units of the use action and one of the medikit's charges; healing names the body part
/// (0 head, 1 torso, 2 right arm, 3 left arm, 4 right leg, 5 left leg; the others ignore it). The target is the one the use line chooses: an unconscious unit on the unit's tile, one in front of it,
/// then the unit itself, as the medikit's target rules allow.
/// </summary>
public sealed record UseMedikit(int UnitId, int ItemId, BattleMedikitAction Action, int BodyPart = 1) : IBattleCommand, IUnitCommand;

/// <summary>
/// What the medikit screen shows (<c>MedikitState</c>): the unit it works on, the type of the medikit, the wounds of each body part in the order of <see cref="UseMedikit"/>'s body parts, and the uses the medikit
/// has left of each action). Only the user's side is told: <see cref="MedikitUsed"/> shows it to the user's own viewers alone (the others see that a medikit was used, not the target's state).
/// </summary>
public sealed record BattleMedikitView(int TargetUnitId, string ItemType, IReadOnlyList<int> Wounds, int HealUses, int StimulantUses, int PainKillerUses);

/// <summary>A medikit's use line found its target (<c>ActionMenuState::handleAction</c>): the medikit screen opens on it, with what it shows (<see cref="Screen"/>).</summary>
public sealed record MedikitOpened(int UnitId, int ItemId, int TargetUnitId, BattleMedikitView? Screen = null) : Campaigns.ICampaignEvent;

/// <summary>
/// A medikit was used on a unit (<c>TileEngine::medikitUse</c>, with the action and body part the <c>healUnit</c> script left): whether the target woke (it was unconscious and is no more over
/// the out threshold) and whether the screen goes on (a normal medikit's does not once the target woke with no wounds left).
/// </summary>
public sealed record MedikitUsed(int UnitId, int ItemId, int TargetUnitId, BattleMedikitAction Action, int BodyPart, bool Revived, bool CanContinue, BattleMedikitView? Screen = null) : Campaigns.ICampaignEvent
{
    /// <summary>The item's <c>hitSound</c>, which the reference plays without a place, whoever uses it and whether X-COM sees it or not; null for none.</summary>
    public BattleSound? Sound { get; init; }
}

/// <summary>One blip of a scanner (<c>ScannerView::draw</c>): a tile with a unit that moved, and the blip's frame (0 to 5, a fifth of the unit's motion points).</summary>
public readonly record struct BattleScanBlip(BattlePosition Position, int Frame);

/// <summary>A motion scanner was used (<c>ScannerState</c>): the blips around the user (19 by 19 tiles, every level) and the way the user faces. Only the user's side is told.</summary>
public sealed record ItemScanned(int UnitId, int ItemId, int Direction, IReadOnlyList<BattleScanBlip> Blips) : Campaigns.ICampaignEvent;

/// <summary>
/// What <c>UnitInfoState</c> shows of a unit, one of the viewer's side's own or one under a mind probe: its name and, of a soldier, the string of its rank (else empty), its values and their maximum, its
/// fatal wounds over every body part, its statistics with all bonuses, and the armor on each side (front, left, right, rear, under) with its maximum.
/// </summary>
public sealed record BattleUnitStatsView(int UnitId, BattleUnitNameView Name, string Rank, int TimeUnits, int MaxTimeUnits, int Energy, int MaxEnergy, int Health,
    int MaxHealth, int Stun, int Morale, int Mana, int MaxMana, int FatalWounds, int Firing, int Throwing, int Strength, int Reactions, int Melee, int PsiStrength, int PsiSkill, int Bravery,
    IReadOnlyList<int> Armor, IReadOnlyList<int> MaxArmor)
{
    /// <summary>The unit has a psi skill, a soldier one of its own without its armor's.</summary>
    public bool ShowsPsiSkill { get; init; }

    /// <summary>With the psi skill, or once the strength can be told (<c>psiStrengthEval</c> with the psi laboratory's research).</summary>
    public bool ShowsPsiStrength { get; init; }

    /// <summary><c>Mod::isManaFeatureEnabled</c>: the page has a row for the mana.</summary>
    public bool HasMana { get; init; }

    /// <summary><c>SavedGame::isManaUnlocked</c>: the row is not empty.</summary>
    public bool ShowsMana { get; init; }
}

/// <summary>A mind probe was used on a unit (<c>BattlescapeGame::primaryAction</c>'s branch): its page, for the user's side only.</summary>
public sealed record MindProbed(int UnitId, int ItemId, int TargetUnitId, BattleUnitStatsView Probe) : Campaigns.ICampaignEvent
{
    /// <summary>The item's <c>hitSound</c>, from the target's tile; null for none.</summary>
    public BattleSound? Sound { get; init; }
}

/// <summary>One line of a weapon's action menu (<c>ActionMenuState::addItem</c>): the action, its name key, the accuracy it shows and the time units it costs.</summary>
public sealed record BattleAimMenuItem(BattleAimKind Kind, string Name, int Accuracy, int TimeUnits)
{
    /// <summary>Whether the unit may use the weapon for this action (<c>handleAction</c>'s <c>canUseWeapon</c> with its type, which also asks the ammunition of the action); always so for a throw.</summary>
    public bool Usable { get; init; } = true;

    /// <summary>Why not (<c>canUseWeapon</c>'s message), or "".</summary>
    public string Reason { get; init; } = "";
}

/// <summary>
/// The aiming actions a weapon in a viewer's unit's hand offers (<c>ActionMenuState</c>'s constructor): a throw for an item that is not fixed, the
/// shots of a firearm (a launch instead of the aimed shot for a launcher), a hit, and the priming and unpriming lines (S8), and the psi amp's lines
/// and the use line of a medikit, scanner or mind probe (branch 6 S13 and S14). <see cref="Reason"/> is empty, or why the unit cannot use the weapon at all (<c>canUseWeapon</c>'s message).
/// </summary>
public sealed record BattleAimMenuView(int UnitId, int ItemId, IReadOnlyList<BattleAimMenuItem> Items, bool Usable, string Reason)
{
    /// <summary>The waypoints the weapon's launch takes (<c>getCurrentWaypoints</c>; -1 is any number).</summary>
    public int Waypoints { get; init; }

    /// <summary>The waypoints of the weapon's spray auto shot (<c>getSprayWaypoints</c>; 0 is none).</summary>
    public int SprayWaypoints { get; init; }

    /// <summary>The weapon is a psi amp: its use line is a psi attack, not a medikit's, scanner's or mind probe's.</summary>
    public bool IsPsiAmp { get; init; }

    /// <summary>The weapon is a firearm, whose choice a unit answers (<see cref="BattleUnitResponse.SelectWeapon"/>).</summary>
    public bool IsFirearm { get; init; }

    /// <summary>The weapon's use line takes a target tile with a unit (a psi amp's, a mind probe's): the client aims it. A medikit's and a scanner's use no target.</summary>
    public bool UseAims { get; init; }

    /// <summary>The weapon's fuse is settable (<c>BFT_SET</c>): the priming line asks for the turns (the prime grenade menu). Any other weapon is primed for <see cref="FuseDefault"/>.</summary>
    public bool FuseSettable { get; init; }

    /// <summary><c>RuleItem::getFuseTimerDefault</c>: what the action's value becomes when a weapon with no settable fuse is primed from the menu (a fixed fuse's turns, 0 for an instant or settable one, -1 for none).</summary>
    public int FuseDefault { get; init; } = -1;

    /// <summary>The refusal code of the launch line's time unit and ammunition checks (<c>ActionMenuState</c> runs them before targeting), or "".</summary>
    public string LaunchRefusal { get; init; } = "";

    /// <summary>The reference's language key of <see cref="LaunchRefusal"/>, or "".</summary>
    public string LaunchRefusalKey { get; init; } = "";
}

/// <summary>
/// What aiming a weapon at a tile shows (the cursor of <c>Map::drawTerrain</c> and the checks of <c>ProjectileFlyBState</c>): whether the unit may use
/// the weapon, the time units (and whether it can pay them), whether the tile is in range, whether a line of fire reaches it, the accuracy shown
/// (after the range and sight adjustments, 0 out of range) and the chance to hit it becomes with the mod's hit chance tables.
/// </summary>
public sealed record BattleAimView(int UnitId, int ItemId, BattleAimKind Kind, BattlePosition Target, bool Usable, string Reason, int TimeUnits, bool CanPay,
    string ShortfallReason, bool InRange, bool HasLineOfFire, int Accuracy, int HitChance)
{
    /// <summary>
    /// With no line of fire, the parts and units the viewer knows that stopped it, which the reference pulses once the shot is refused; else empty, also for a shot that its cost, its ammunition
    /// or the range stops before. Only X-COM's side has them.
    /// </summary>
    public IReadOnlyList<BattleObstacleView> Obstacles { get; init; } = [];
}

/// <summary>
/// An attack with a weapon in the hand of a unit of the side on turn (<c>ActionMenuState</c>'s choice, then <c>BattlescapeGame::primaryAction</c> for a shot and
/// <c>handleNonTargetAction</c> for the hit). The hit (<see cref="BattleAimKind.Hit"/>) has no turn: the unit strikes in the direction it faces at the unit it can reach
/// there, or at the part of the terrain the mod's <c>extendedTerrainMelee</c> lets it hit, for the weapon's melee time units; <see cref="AltPressed"/> is the Alt key of the
/// terrain strike (on the upper part of stairs the target is one level up unless it is held). An aimed, snap or auto shot (Phase 7 branch 5 S7) turns the unit to
/// <see cref="Target"/> (each eighth costs time units), then fires the weapon's shots one after the other at that tile; <see cref="ForceFire"/> is Ctrl (the shot aims at the
/// middle of the tile, whatever stands there). <see cref="SprayWaypoints"/> are the tiles of the spray auto shot (a weapon with <c>sprayWaypoints</c>, Ctrl and Shift): the
/// first is the target (<see cref="Target"/> is ignored), and the weapon's shots are spaced along them. A throw (S8) turns the unit to <see cref="Target"/> and throws the item;
/// a launch (S8) turns it to the first of <see cref="Waypoints"/> (tiles; <see cref="Target"/> is ignored), and the missile flies through them in order and explodes at the last; the
/// weapon (or its ammunition) limits their number. <see cref="TurnOnly"/> (with a <see cref="Skill"/>) is the click of an aim a skill chosen during another aim left (<see cref="SkillUsed.TurnOnly"/>): the
/// unit only turns. The host keeps that aim by unit, with whether its action is none (<see cref="SkillUsed.NoAction"/>), and takes the click only for its unit, skill, kind and weapon.
/// </summary>
public sealed record Attack(int UnitId, int ItemId, BattleAimKind Kind, bool AltPressed = false, BattlePosition Target = default, bool ForceFire = false,
    IReadOnlyList<BattlePosition>? SprayWaypoints = null, IReadOnlyList<BattlePosition>? Waypoints = null, string Skill = "", bool TurnOnly = false)
    : IBattleCommand, IUnitCommand
{
    /// <summary>The code of the refusal of a hit at a unit in front that the weapon's ammunition stops (<c>MeleeAttackBState::init</c>), which the hit log goes by.</summary>
    public const string StrikeWithoutAmmunitionCode = "battle.strike-without-ammunition";
}

/// <summary>
/// Primes the item in the unit's hand (<c>BA_PRIME</c> of the action menu, Phase 7 branch 5 S8): the time units are paid and the fuse is set. An item with a settable fuse
/// takes <see cref="Turns"/> (0 to 23, the prime grenade menu's buttons); any other item takes its default fuse and ignores it.
/// </summary>
public sealed record PrimeItem(int UnitId, int ItemId, int Turns = 0) : IBattleCommand, IUnitCommand;

/// <summary>Unprimes the item in the unit's hand (<c>BA_UNPRIME</c>): the time units are paid and the fuse is cleared.</summary>
public sealed record UnprimeItem(int UnitId, int ItemId) : IBattleCommand, IUnitCommand;

/// <summary>An item was primed: its fuse is <see cref="Turns"/> turns.</summary>
public sealed record ItemPrimed(int UnitId, int ItemId, int Turns) : Campaigns.ICampaignEvent
{
    /// <summary>The item's <c>primeSound</c>, played without a place; null for none, and in the inventory, whose widget plays its own.</summary>
    public BattleSound? Sound { get; init; }

    /// <summary>Primed by a ready key (<see cref="ReadyItem"/>), which shows no message of the item.</summary>
    public bool ByReadyKey { get; init; }
}

/// <summary>An item was unprimed.</summary>
public sealed record ItemUnprimed(int UnitId, int ItemId) : Campaigns.ICampaignEvent
{
    /// <summary>The item's <c>unprimeSound</c>, as <see cref="ItemPrimed.Sound"/>.</summary>
    public BattleSound? Sound { get; init; }
}
