using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>UnitFaction: the side a battle unit fights for. The values are the reference's.</summary>
public enum BattleFaction
{
    Player = 0,
    Hostile = 1,
    Neutral = 2,
}

public enum BattleControllerKind
{
    Ai,
    Player,
}

/// <summary>Who decides a unit's actions (ADR 0038): the AI, or the human in a player slot.</summary>
public readonly record struct BattleController(BattleControllerKind Kind, int PlayerSlot)
{
    public static BattleController Ai { get; } = new(BattleControllerKind.Ai, -1);

    public static BattleController Human(int playerSlot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(playerSlot);
        return new(BattleControllerKind.Player, playerSlot);
    }
}

/// <summary>
/// Whose view a battle query answers for (ADR 0038): a faction, and the player slot within it. A viewer sees
/// what its faction has discovered and spotted.
/// </summary>
public readonly record struct BattleViewer(BattleFaction Faction, int PlayerSlot = 0)
{
    /// <summary>The single local player of a single-player battle.</summary>
    public static BattleViewer LocalPlayer { get; } = new(BattleFaction.Player);
}

/// <summary>A tile position: x along the width, y along the length, z the level (0 is the ground level).</summary>
public readonly record struct BattlePosition(int X, int Y, int Z);

/// <summary>
/// Starts the battle the pending deployment request asks for (<c>ConfirmLandingState::btnYesClick</c>,
/// <c>BaseDefenseState</c> and <c>ConfirmCydoniaState</c> running <c>BattlescapeGenerator</c>). The request is
/// consumed only when the battle is generated.
/// </summary>
public sealed record StartBattle(bool Preview = false) : ICampaignCommand;

/// <summary>The battle a deployment request asked for has started.</summary>
public sealed record BattleStarted(string MissionType, string DeploymentId) : ICampaignEvent;

/// <summary>
/// Where a battle stands before and in play: the briefing (<c>BriefingState</c>), the pre-battle inventory
/// (<c>InventoryState(false)</c>) and then the turns. A restored battle that is past its first turn is in progress.
/// </summary>
public enum BattlePhase
{
    Briefing,
    Inventory,
    InProgress,
}

/// <summary>A command of the running battle: it is not held back by the battle itself, as the campaign's commands are.</summary>
public interface IBattleCommand : ICampaignCommand;

/// <summary>
/// <c>BriefingState</c>'s constructor: the mission target and the craft or base line (the already localized
/// <c>strTarget</c> and <c>strCraftOrBase</c> lines, which the client composes with its language). The target is the
/// craft's destination name, or empty when it has none; a mod's random operation name replaces it.
/// </summary>
public sealed record BeginBriefing(string TargetName, string CraftOrBaseName) : IBattleCommand;

/// <summary>
/// <c>BriefingState::btnOkClick</c> with <c>NextTurnState</c>'s turn-0 work: spawns the units and items of primed spawn
/// items, tallies the units and checks bug hunt mode; the pre-battle inventory follows.
/// </summary>
public sealed record ConfirmBriefing : IBattleCommand;

/// <summary>
/// <c>SavedBattleGame::startFirstTurn</c>, run when the pre-battle inventory closes: the first turn of the X-COM side.
/// </summary>
public sealed record StartFirstTurn : IBattleCommand;

/// <summary>The briefing named the mission target and the craft or base.</summary>
public sealed record BriefingOpened(string TargetName, string CraftOrBaseName) : ICampaignEvent;

/// <summary>The briefing was confirmed; primed spawn items created units and items.</summary>
public sealed record BriefingConfirmed(int SpawnedUnits, int SpawnedItems) : ICampaignEvent;

/// <summary>The first turn began (turn 1, the X-COM side).</summary>
public sealed record BattleFirstTurnStarted(int SelectedUnitId) : ICampaignEvent
{
    /// <summary>The soldiers whose equipment layout the closing inventory saved (<c>InventoryState::saveEquipmentLayout</c>).</summary>
    public int LayoutsSaved { get; init; }
}

/// <summary>
/// A side's turn ended and the next side's began (<c>SavedBattleGame::endTurn</c>): the turn counts up when the neutral side hands over to X-COM.
/// </summary>
public sealed record BattleSideChanged(int Turn, BattleFaction Side) : ICampaignEvent;

/// <summary>
/// The end of a side's turn found the battle over (<c>BattlescapeGame::endTurn</c> calling <c>finishBattle</c>): a destroyed objective that must be
/// destroyed, or the turn limit. <paramref name="SaveAborted"/> is the save's aborted flag (FORCE_ABORT and FORCE_LOSE set it),
/// <paramref name="Abort"/> is <c>finishBattle</c>'s <c>abort</c> argument (FORCE_ABORT only; FORCE_LOSE finishes with none in the exit, which is the
/// lose cutscene) and <paramref name="Count"/> the number of units the debriefing counts as in the exit area (or alive). The debriefing is Phase 7
/// branch 7's (<see cref="FinishBattle"/> runs it; <c>battle.outcome-pending</c> stops the other commands and the save meanwhile). The same event records the other ends: the abort
/// command (<see cref="AbortMission"/>: both flags true, the count the units in the exit), the first turn's close with no live soldier or alien, and, with
/// <see cref="Crash"/>, the briefing whose aliens all died in the crash (<c>AliensCrashState</c>: neither flag, no count, and <c>finishBattle</c> never runs).
/// </summary>
public sealed record BattleOutcomePending(bool SaveAborted, bool Abort, int Count) : ICampaignEvent
{
    /// <summary>The aliens' crash: the briefing found no live alien, so the debriefing follows with no <c>finishBattle</c>.</summary>
    public bool Crash { get; init; }
}

/// <summary>
/// A reinforcement wave brought units at the start of the aliens' turn <paramref name="Turn"/> (<c>NextTurnState</c>'s "STR_REINFORCEMENTS_ALERT"). It names no unit
/// and no place: where the units stand is for the sides that see them to find out (the first turn's waves come with no alert). <paramref name="Briefing"/> is the custom briefing
/// of the last wave that deployed with one, null without (the screen's "STR_TELL_ME_MORE" button opens it); <paramref name="Alert"/> is false for X-COM's
/// turn 0, raised only for such a wave: the first screen shows the button without the alert.
/// </summary>
public sealed record ReinforcementsArrived(int Turn, BattleBriefing? Briefing = null, bool Alert = true) : ICampaignEvent;

/// <summary>
/// What the briefing screen shows (<c>BriefingState</c>): title and description keys, music, background and cutscene, the
/// palette and text offset, whether the target and the craft lines show, and the lines the briefing set.
/// </summary>
public sealed record BattleBriefing(
    string Title,
    string Description,
    string Music,
    string Background,
    string Cutscene,
    int Palette,
    int TextOffset,
    bool ShowTarget,
    bool ShowCraft,
    bool OperationName,
    string TargetName,
    string CraftOrBaseName,
    BattlePhase Phase);

/// <summary>The briefing of the current battle.</summary>
public interface IBattleBriefingQuery
{
    /// <summary>The briefing before the first turn; null without a battle or while it is in progress.</summary>
    BattleBriefing? QueryBriefing();

    /// <summary>
    /// The briefing read again during the battle (<c>BriefingState</c> with <c>infoOnly</c>); null without a battle. <paramref name="ofCraft"/>: the craft in the battle is named, as the key does and the extended
    /// links do not, and with it a mission without a deployment of its own has the briefing of the craft's UFO.
    /// </summary>
    BattleBriefing? QueryBriefingAgain(bool ofCraft);
}

/// <summary>An item in a unit's hand (<c>getRightHandWeapon</c>, <c>getLeftHandWeapon</c>), as whoever sees the unit is shown it: which one and its type, not its ammunition or fuse.</summary>
public sealed record BattleHeldItemView(int ItemId, string ItemType);

/// <summary>
/// A unit's numbers, which only its own side is shown: time units, energy, health (0 or less for a dead unit), stun, morale, mana, the fatal wounds by body part (<c>UnitBodyPart</c>: head, torso, right
/// and left arm, right and left leg) and the armor left by side (<c>UnitSide</c>: front, left, right, rear, under, then the four that rules leave at 0).
/// </summary>
public sealed record BattleUnitValues(int TimeUnits, int Energy, int Health, int Stun, int Morale, int Mana, IReadOnlyList<int> FatalWounds, IReadOnlyList<int> Armor)
{
    /// <summary>Equal by the numbers, those of the two lists included.</summary>
    public bool Equals(BattleUnitValues? other) => other is not null && (TimeUnits, Energy, Health, Stun, Morale, Mana) == (other.TimeUnits, other.Energy, other.Health, other.Stun, other.Morale, other.Mana) &&
        FatalWounds.SequenceEqual(other.FatalWounds) && Armor.SequenceEqual(other.Armor);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(TimeUnits, Energy, Health, Stun, Morale, Mana);
}

/// <summary>A pair of <c>BattleUnit::getRecolor</c>: the colour group of the sprite's pixels and the colour that takes its place.</summary>
public readonly record struct BattleRecolorView(int Group, int Color);

/// <summary>
/// What <c>UnitSprite</c> and the selection arrow read of a unit beside its pose: the armor (whose rule has the sheet and the drawing routine), its size, the turret's type (-1 for none), the gender, the
/// side it was created for (the colour of the facing arrow), whether it flies now and by its armor (<c>getMovementType</c>, <c>getOriginalMovementType</c>), its heights and its recolour pairs.
/// </summary>
public sealed record BattleUnitLook(string ArmorId, int Size, int TurretType, bool Female, BattleFaction OriginalFaction, bool Flies, bool OriginallyFlies, int StandHeight, int KneelHeight, int FloatHeight,
    IReadOnlyList<BattleRecolorView> Recolors)
{
    /// <summary>Equal by the values, the recolour pairs included.</summary>
    public bool Equals(BattleUnitLook? other) => other is not null && ArmorId == other.ArmorId && (Size, TurretType, Female, OriginalFaction, Flies, OriginallyFlies) ==
        (other.Size, other.TurretType, other.Female, other.OriginalFaction, other.Flies, other.OriginallyFlies) &&
        (StandHeight, KneelHeight, FloatHeight) == (other.StandHeight, other.KneelHeight, other.FloatHeight) && Recolors.SequenceEqual(other.Recolors);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(ArmorId, Size, TurretType, Female, OriginalFaction, Flies);
}

/// <summary>A unit as a viewer sees it. A unit at rest is in the first phase of its walk (<c>BattleUnit::_walkPhase</c> is 0 whenever a walk has ended), so the view has no phase.</summary>
public sealed record BattleUnitView(int Id, BattleFaction Faction, BattlePosition? Position)
{
    /// <summary>How it looks; null for a unit without rules, which only a battle built by hand has.</summary>
    public BattleUnitLook? Look { get; init; }

    /// <summary>The directions the body and the turret face (0 north, clockwise to 7), and whether it kneels or floats.</summary>
    public int Direction { get; init; }
    public int TurretDirection { get; init; }
    public bool Kneeled { get; init; }
    public bool Floating { get; init; }

    /// <summary>Whether the left hand is the active one (<c>getActiveHand</c>): of two two-handed weapons, the active hand's is drawn (<c>UnitSprite::sortRifles</c>).</summary>
    public bool LeftHandActive { get; init; }

    /// <summary><c>getRankInt</c>, for a viewer of the unit's side (the panel's rank); null for any other.</summary>
    public int? Rank { get; init; }

    /// <summary>How far the unit sees in the dark, in tiles, for a viewer of its side (<c>Map::reShade</c>'s local night vision); null for any other.</summary>
    public int? DarkViewDistance { get; init; }

    /// <summary>
    /// The chance in percent, at each step of the map's animation, that a unit whose armor breathes bubbles starts to (<c>BattleUnit::breathe</c>): 105 less its morale. Null for any other unit. Whoever sees
    /// the unit is told, as the reference shows it by the bubbles.
    /// </summary>
    public int? BreathChance { get; init; }

    /// <summary>The turns it still burns (<c>BattleUnit::getFire</c>), 0 when it does not: the flames are drawn on every unit that is seen. Also 0 for a viewer of another side while the unit is out, as nothing is drawn on a body but its <see cref="BattleBodyMark"/>.</summary>
    public int Fire { get; init; }

    /// <summary>What it holds, null for an empty hand. A built-in weapon is among them: whether one is drawn is its rule's (<c>fixedWeaponShow</c>), and sprite scripts read it either way.</summary>
    public BattleHeldItemView? RightHand { get; init; }
    public BattleHeldItemView? LeftHand { get; init; }

    /// <summary>The unit's numbers for a viewer of the side it fights for now, null for any other.</summary>
    public BattleUnitValues? Values { get; init; }

    /// <summary>The player slot that controls the unit (ADR 0038), or -1 for the AI.</summary>
    public int ControllerSlot { get; init; } = -1;

    /// <summary>The unit is dead or unconscious (<c>BattleUnit::isOut</c>): it can send no command that needs a live unit.</summary>
    public bool IsOut { get; init; }

    /// <summary>
    /// Where the unit is for a button that centers on it (<c>btnVisibleUnitClick</c>): its tile, where an unconscious or dead unit lies, or the tile of the unit that carries it;
    /// null for a unit that is off the map and carried by nobody.
    /// </summary>
    public BattlePosition? Whereabouts { get; init; }
}

/// <summary>The battle as a viewer sees it; <see cref="Revision"/> changes with every committed battle change.</summary>
public sealed record BattleOverview(
    string MissionType,
    string DeploymentId,
    int Width,
    int Length,
    int Height,
    int Turn,
    BattleFaction Side,
    int TurnLimit,
    long Revision,
    IReadOnlyList<BattleUnitView> Units)
{
    public BattlePhase Phase { get; init; }

    /// <summary>What the restore noticed and kept going (a fifth special built-in item the load leaves in no slot).</summary>
    public IReadOnlyList<string> RestoreNotes { get; init; } = [];

    /// <summary><c>SavedBattleGame::getDepth</c>: 0 on the surface; the battle's screens take the palette of the depth.</summary>
    public int Depth { get; init; }

    /// <summary><c>RuleEnviroEffects::getMapBackgroundColor</c> of the battle's enviro effects, 15 without them: the colour behind the next turn screen.</summary>
    public int MapBackgroundColor { get; init; } = DefaultMapBackgroundColor;

    public const int DefaultMapBackgroundColor = 15;

    /// <summary><c>SavedBattleGame::getAnimFrame</c> as the battle was saved, from which the map's animation goes on; the steps since are the client's own.</summary>
    public int AnimationFrame { get; init; }

    /// <summary>Whether X-COM's units carry their personal light now, for X-COM's viewers; null for any other. <see cref="PersonalLightToggled"/> changes it.</summary>
    public bool? PersonalLight { get; init; }

    /// <summary>The rule of the battle's enviro effects, empty for none, whose image marks the bodies that lose health (<see cref="BattleBodyMark.Shocked"/>).</summary>
    public string EnviroEffectsId { get; init; } = "";

    /// <summary><c>BattlescapeState</c>'s <c>_manaBarVisible</c>: the mod has the mana's bar (<c>mana.battleUI</c>) and the feature, and its research is done.</summary>
    public bool ManaBar { get; init; }

    /// <summary><c>SavedBattleGame::isNameDisplay</c>: the soldiers' names are shown and not their callsigns; <see cref="SetNameDisplay"/> changes it.</summary>
    public bool NamesShown { get; init; }

    /// <summary><c>SavedBattleGame::getGlobalShade</c>: 0 by day to 15 in the darkest night.</summary>
    public int GlobalShade { get; init; }

    /// <summary>The night vision and brightness that <c>Map</c>'s constructor starts with, for X-COM's viewers; off for any other (<see cref="KeepMapVision"/>).</summary>
    public BattleMapVision Vision { get; init; }

    /// <summary><c>RuleEnviroEffects::ignoreAutoNightVisionUserSetting</c>: the battle's environment does not let the night vision go on by itself.</summary>
    public bool IgnoresAutoNightVision { get; init; }

    /// <summary><c>SavedBattleGame::getMusic</c>: the name of the battle's own music, empty for none.</summary>
    public string Music { get; init; } = "";

    /// <summary>What is heard of the battle's terrain.</summary>
    public BattleAmbience Ambience { get; init; } = BattleAmbience.None;
}

/// <summary>What is heard of a battle's terrain, by the indices of <c>BATTLE.CAT</c>; each client chooses its random sounds and their times by itself (ADR 0057).</summary>
/// <param name="Loop">The sound that is repeated (<c>getAmbientSound</c>), <see cref="NoSound"/> for none.</param>
/// <param name="Volume">What the sound volume is multiplied by (<c>getAmbientVolume</c>).</param>
/// <param name="Random">The sounds that come now and then (<c>getAmbienceRandom</c>).</param>
/// <param name="MinimumDelay">The shortest time between two of them in seconds.</param>
/// <param name="MaximumDelay">The longest time between two of them in seconds.</param>
/// <param name="CurrentDelay">The steps of the animation, tenths of a second, until the first one, as the battle was made or saved (<c>getCurrentAmbienceDelay</c>).</param>
public sealed record BattleAmbience(int Loop, double Volume, IReadOnlyList<int> Random, int MinimumDelay, int MaximumDelay, int CurrentDelay)
{
    public const int NoSound = -1;

    public static BattleAmbience None { get; } = new(NoSound, 0.5, [], 20, 60, 0);

    /// <summary>
    /// <c>resetCurrentAmbienceDelay</c>: <c>RNG::seedless(min * 10, max * 10)</c>, at least one second. A reversed range is undefined in the reference (a modulo by a wrapped or zero range), and so is a delay whose tenths
    /// overflow an int; the port takes the minimum, clamped to the int range (ADR 0039).
    /// </summary>
    public static int DrawDelay(int minimumSeconds, int maximumSeconds, IRandomSource seedless)
    {
        ArgumentNullException.ThrowIfNull(seedless);
        var (minimum, maximum) = (minimumSeconds * 10L, maximumSeconds * 10L);
        var delay = maximum < minimum || minimum < int.MinValue || maximum > int.MaxValue
            ? (int)Math.Clamp(minimum, int.MinValue, int.MaxValue)
            : seedless.NextInclusive((int)minimum, (int)maximum);
        return Math.Max(delay, 10);
    }
}

/// <summary>How a player sees the map: with night vision (<c>_nightVisionOn</c>), and the brightness mode (<c>_debugVisionMode</c>), 0 for none.</summary>
public readonly record struct BattleMapVision(bool NightVision, int Brightness);

/// <summary>The current battle, if any, as a viewer sees it (ADR 0038: every battle query takes a viewer).</summary>
public interface IBattleQuery
{
    BattleOverview? QueryBattle(BattleViewer viewer);

    /// <summary>The <see cref="BattleOverview.Revision"/> alone, null when there is no battle: what a client asks on every frame, as the overview builds a view of every unit shown.</summary>
    long? QueryBattleRevision();

    /// <summary>
    /// The abort window's numbers (<see cref="BattleAbortView"/>) for X-COM's viewer on its own turn in a battle under way; null otherwise (no battle, before the first
    /// turn, another side's turn or viewer, or an outcome already pending).
    /// </summary>
    BattleAbortView? QueryAbort(BattleViewer viewer);
}
