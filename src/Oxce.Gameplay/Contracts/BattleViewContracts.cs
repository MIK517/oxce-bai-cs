using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// Clicking a unit of the side on turn (<c>BattlescapeGame::primaryAction</c>'s "select unit"): the unit becomes the selection.
/// With several human players only the side-owning slot writes the saved <c>selectedUnit</c> (ADR 0039); every
/// other player's selection is the client's own and the event says it was not saved.
/// </summary>
public sealed record SelectUnit(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary>
/// The next or previous soldier button (<c>BattlescapeState::btnNextSoldierClick</c>, <c>btnPrevSoldierClick</c>), walking the unit
/// list from <see cref="UnitId"/>, the unit the client has selected, among the units of that unit's slot (ADR 0039).
/// <see cref="InventoryOnly"/> is the inventory screen's walk (<c>InventoryState::btnNextClick</c>: reselect not checked, a unit
/// with an inventory required). <see cref="IncludeStopped"/> is the walk of a unit's page over the battlescape (<c>UnitInfoState::btnNextClick</c>): it goes also to units that "next and stop" marked.
/// </summary>
public sealed record SelectNextUnit(int UnitId, bool Backwards = false, bool InventoryOnly = false, bool IncludeStopped = false) : IBattleCommand, IUnitCommand;

/// <summary>
/// "Next and stop" (<c>btnNextStopLClick</c> by list order, <c>btnNextStopMClick</c> by distance): the unit is remembered as the
/// undo unit, may not be reselected this turn, and the next unit of its slot is selected.
/// </summary>
public sealed record SkipUnit(int UnitId, bool ByDistance = false) : IBattleCommand, IUnitCommand;

/// <summary><c>btnNextStopRClick</c>: the unit that was skipped last (the undo unit, <see cref="UnitId"/>) is selected again.</summary>
public sealed record ReselectSkippedUnit(int UnitId) : IBattleCommand, IUnitCommand;

/// <summary>
/// The right click of a visible-unit button (<c>BattlescapeState::btnVisibleUnitClick</c>): of the units of <see cref="UnitId"/>'s slot that see
/// <see cref="TargetUnitId"/> and can be selected, the one with the most time units left (as a percent of its own, list order for a tie) becomes
/// the selection. <see cref="UnitId"/> is the unit the client has selected.
/// </summary>
public sealed record SelectSpotter(int UnitId, int TargetUnitId) : IBattleCommand, IUnitCommand;

/// <summary>
/// A unit was selected. <see cref="Saved"/> says whether the battle's saved selection was written (the side-owning slot's) or the
/// selection stays the client's.
/// </summary>
public sealed record UnitSelected(int UnitId, bool Saved) : ICampaignEvent
{
    /// <summary>The AI that plays the player's units went on to the unit, which the camera goes to (<c>handleAI</c>).</summary>
    public bool Centers { get; init; }
}

/// <summary>
/// A unit was skipped. <see cref="SelectedUnitId"/> is the unit selected next, or -1 when none could be (the reference then
/// selects nothing).
/// </summary>
public sealed record UnitSkipped(int UnitId, int SelectedUnitId, bool Saved) : ICampaignEvent;

/// <summary>What a battle client can ask for now that the rules list as legal for a unit; later branches add their own.</summary>
public enum BattleActionKind
{
    SelectNextUnit,
    SelectPreviousUnit,
    SkipUnit,
    SkipUnitByDistance,
    ReselectSkippedUnit,
    SelectNextInventoryUnit,
    SelectPreviousInventoryUnit,
    OpenInventory,

    /// <summary>The right click: turn towards a tile, or open the door in front.</summary>
    Turn,

    /// <summary>The kneel button: the armor allows kneeling and the unit does not float.</summary>
    Kneel,

    /// <summary>A click on a tile: the armor allows moving.</summary>
    Walk,

    /// <summary>The unit up button: a level above can be moved to from here (<c>validateUpDown</c>).</summary>
    MoveUp,

    /// <summary>The unit down button.</summary>
    MoveDown,
}

/// <summary>
/// The legal actions for a viewer's unit now (only those the rules would accept, none faked for later branches), and the other units
/// of the viewer's slot, which it may select.
/// </summary>
public sealed record BattleLegalActions(int UnitId, IReadOnlyList<BattleActionKind> Actions, IReadOnlyList<int> SelectableUnitIds);

/// <summary>
/// What the selection looks like to a viewer: the saved selection and undo unit (only when the viewer's slot commands them, and the undo unit only while it can be selected again), the units
/// of the viewer's slot that <c>SavedBattleGame::selectPlayerUnit</c> would pick (live, not flagged <c>dontReselect</c>), in list order, and the
/// slot whose selection is the saved one, and the side's saved time unit reserve and kneel reserve (<c>TUReserved</c>, <c>kneelReserved</c>).
/// </summary>
public sealed record BattleSelectionView(int? SelectedUnitId, int? UndoUnitId, IReadOnlyList<int> SelectableUnitIds, int WritingSlot, long Revision,
    BattleReserveKind TimeUnitReserve = BattleReserveKind.None, bool KneelReserved = false);

/// <summary>
/// A discovered part of a tile: the terrain object (data set name and index in it) and the part it occupies. <see cref="Open"/> is a UFO door that stands open
/// (<c>Tile::isUfoDoorOpen</c>), which shows its last frame (7); <see cref="TileDoorChanged"/> changes it. <see cref="ShadeBehind"/> is a door's alone: the shade of the tile that
/// <c>Map::getWallShade</c> takes for the one behind it, which lights the door though the side may not know that tile; null at the map's edge.
/// </summary>
public readonly record struct BattleTilePartView(BattleTilePart Part, string DataSet, int ObjectIndex, bool Open = false, int? ShadeBehind = null);

/// <summary>An item lying on a visible tile floor. <see cref="Top"/> marks the one of a tile that the map draws (<c>Tile::getTopItem</c>: a body, else the heaviest with its ammunition).</summary>
public readonly record struct BattleTileItemView(int ItemId, string ItemType, bool Top = false);

/// <summary>
/// An item a viewer is shown: one that lies on a tile whose floor the viewer's side knows, one that a unit of the side carries, or the ammunition loaded in what they carry. Of an item on a floor
/// the reference draws only that it is primed and whether its fuse is enabled (<c>Inventory::drawItems</c>, <c>MiniMapView::draw</c>), so its <see cref="Values"/> are null; the ground of a unit's
/// inventory (<see cref="IBattleInventoryQuery"/>) has them for the unit that stands on it.
/// </summary>
public sealed record BattleItemView(int ItemId, string ItemType, int? OwnerUnitId)
{
    /// <summary>The item is primed (<c>getFuseTimer</c> is 0 or more), and its fuse runs (<c>isFuseEnabled</c>).</summary>
    public bool Primed { get; init; }
    public bool FuseEnabled { get; init; }

    /// <summary>The mark over the body of an unconscious unit on a floor; <see cref="BattleBodyMark.None"/> for any other item.</summary>
    public BattleBodyMark Mark { get; init; }

    /// <summary>The item's numbers, for one that the viewer's side carries; null for one on a floor.</summary>
    public BattleItemValues? Values { get; init; }
}

/// <summary>
/// An item's numbers: rounds, the fuse's turns (-1 for an item that is not primed) and a medikit's charges. <see cref="AmmoItemIds"/> has the item in each ammunition slot
/// (<c>getAmmoForSlot</c>): the item's own ID where it needs none, -1 for an empty slot.
/// </summary>
public sealed record BattleItemValues(int AmmoQuantity, int FuseTimer, int HealQuantity, int PainKillerQuantity, int StimulantQuantity, IReadOnlyList<int> AmmoItemIds)
{
    /// <summary>Equal by the numbers, those of the list included.</summary>
    public bool Equals(BattleItemValues? other) => other is not null && (AmmoQuantity, FuseTimer, HealQuantity, PainKillerQuantity, StimulantQuantity) ==
        (other.AmmoQuantity, other.FuseTimer, other.HealQuantity, other.PainKillerQuantity, other.StimulantQuantity) && AmmoItemIds.SequenceEqual(other.AmmoItemIds);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(AmmoQuantity, FuseTimer, HealQuantity, PainKillerQuantity, StimulantQuantity);
}

/// <summary>
/// What <c>Map::drawTerrain</c> draws over an unconscious unit's body: the first of burning, wounded, losing health (<c>hasNegativeHealthRegen</c>) and stunned that is so and that the mod has an
/// image for (<c>FloorBurnIndicator</c>, <c>FloorWoundIndicator</c>, <c>FloorShockIndicator</c>, <c>FloorStunIndicator</c>). A mod without them, as the plain games, tells nothing of a body.
/// </summary>
public enum BattleBodyMark
{
    None,
    Stunned,
    Shocked,
    Wounded,
    Burning,
}

/// <summary>
/// A tile as a viewer sees it: only its discovered parts (with the tile's shade, 0 full light to 15 dark: <c>Tile::getShade</c>), the smoke and fire when the floor is discovered, the items on it and the
/// unit standing on it when the viewer sees that unit, whether a unit of the viewer's side sees the tile now (<c>SavedBattleGame::isTileVisible</c>) and the turn the side last explored it
/// (<c>getLastExplored</c>, 0 for never): the fog of war shades by one or the other (<c>oxceFOW</c>). <see cref="TerrainLevel"/> is <c>getTerrainLevel</c>, which moves what stands or lies on the
/// tile, also while the side does not know the floor: a unit seen on undiscovered stairs is drawn as high as it stands. A tile with nothing to show is not listed.
/// </summary>
public sealed record BattleTileView(
    BattlePosition Position,
    IReadOnlyList<BattleTilePartView> Parts,
    int Smoke,
    int Fire,
    IReadOnlyList<BattleTileItemView> Items,
    int? UnitId,
    int Shade = 0,
    bool Visible = false,
    int LastExplored = 0,
    int TerrainLevel = 0)
{
    /// <summary>
    /// <c>Tile::getAnimationOffset</c>: where in their four frames the tile's smoke and flames start (0 to 3), so that neighbours do not move alike. The reference draws it anew at each change of the
    /// smoke or fire and does not save it; here it follows from the place and what burns, so it changes with them and a reloaded battle shows the same (ADR 0055).
    /// </summary>
    public int AnimationOffset
    {
        get
        {
            unchecked
            {
                var mixed = (uint)(Position.X * 73_856_093 ^ Position.Y * 19_349_663 ^ Position.Z * 83_492_791 ^ (Smoke << 8 | Fire) * 2_654_435);
                return (int)((mixed ^ mixed >> 15) * 0x9E37_79B1u >> 30);
            }
        }
    }

    /// <summary>
    /// Whether the side knows the tile's floor (<c>isDiscovered(O_FLOOR)</c>), and with it all that is on the tile. A wall can be known without it: <c>Map::drawTerrain</c> then draws it black, unless it is a door,
    /// and so the rest of the tile (<see cref="BattleDarkTerrain"/>).
    /// </summary>
    public bool FloorKnown { get; init; }

    /// <summary>The walls that the side knows, also where there is none (any more): such a one has no black shape either.</summary>
    public BattleKnownWalls KnownWalls { get; init; }

    /// <summary>What the side knows of the tile.</summary>
    public BattleTileSight Sight => new(FloorKnown, Visible, LastExplored, KnownWalls, FloorKnown ? Shade : 0);

    /// <summary>Whether the tile shows nothing of its own: it is in the view for the unit on it alone.</summary>
    public bool IsBare => Parts.Count == 0 && Items.Count == 0 && Smoke == 0 && Fire == 0;

    /// <summary>Equal by the values, the parts and items included.</summary>
    public bool Equals(BattleTileView? other) => other is not null && Position == other.Position && (Smoke, Fire, UnitId, Shade, Visible, LastExplored, TerrainLevel, FloorKnown, KnownWalls) ==
        (other.Smoke, other.Fire, other.UnitId, other.Shade, other.Visible, other.LastExplored, other.TerrainLevel, other.FloorKnown, other.KnownWalls) && Parts.SequenceEqual(other.Parts) && Items.SequenceEqual(other.Items);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Position, Smoke, Fire, UnitId, Shade);
}

/// <summary>A terrain object that a viewer sees only the black shape of: the index of its data set in <see cref="BattleDarkTerrain.DataSets"/> and its index there, both -1 for none. <see cref="Open"/> is an open UFO door.</summary>
public readonly record struct BattleDarkPart(short DataSet, bool Open, int ObjectIndex)
{
    public static BattleDarkPart None { get; } = new(-1, false, -1);
}

/// <summary>
/// The black shape of the item that a tile shows (<c>Tile::getTopItem</c>) where the viewer's side does not know the floor: the frame of <c>FLOOROB.PCK</c>, -1 for none, and the terrain level that moves it. It says
/// neither which item it is nor of what type. A body's mark is a black shape over it.
/// </summary>
public readonly record struct BattleDarkItem(int Sprite, int TerrainLevel, BattleBodyMark Mark = BattleBodyMark.None)
{
    public static BattleDarkItem None { get; } = new(-1, 0);
}

/// <summary>
/// The parts that the viewer's side does not know, of the tiles whose floor it does not know, and the items on them. <c>Map::drawTerrain</c> draws them too, wholly black (shade 16), so that they hide what is behind
/// and below them, and so does the minimap (<c>MiniMapView::draw</c>); nothing else may use them. They are no part of the level views: a client asks for them with its views, <see cref="BattleDarkTerrainChanged"/> changes them, and one stops counting when the side
/// is told that it knows the part (<see cref="BattleTileSight.Knows"/>).
/// </summary>
/// <param name="DataSets">The terrain data sets' names.</param>
/// <param name="Parts">Four for each tile, by the tile's index (level, row, column) and the part.</param>
/// <param name="Items">One for each tile, by its index.</param>
/// <param name="Sight">What the side knows of each tile, by its index: the level views do not list a tile with nothing to show, but the fog of war's colour passes from it to the tile that is drawn next.
/// <see cref="BattleSightChanged.BareTiles"/> tells its changes.</param>
public sealed record BattleDarkTerrain(IReadOnlyList<string> DataSets, ReadOnlyMemory<BattleDarkPart> Parts, ReadOnlyMemory<BattleDarkItem> Items, ReadOnlyMemory<BattleTileSight> Sight);

/// <summary>The black shapes on one tile as they are now.</summary>
public readonly record struct BattleDarkTile(BattlePosition Position, BattleDarkPart Floor, BattleDarkPart WestWall, BattleDarkPart NorthWall, BattleDarkPart ObjectPart, BattleDarkItem Item);

/// <summary>The walls of a tile that a side discovered, which it can without the floor.</summary>
[Flags]
public enum BattleKnownWalls
{
    None = 0,
    West = 1,
    North = 2,
}

/// <summary>What a side knows of a tile (<see cref="BattleTileView.FloorKnown"/>, <see cref="BattleTileView.Visible"/>, <see cref="BattleTileView.LastExplored"/>, <see cref="BattleTileView.KnownWalls"/>).</summary>
/// <remarks><c>Shade</c> is the tile's, or 0 where the side does not know the floor. The air has one too, though no view: a unit that stands high on a slope or flies through it takes some of it (<c>Map::drawUnit</c>).</remarks>
public readonly record struct BattleTileSight(bool FloorKnown, bool Visible, int LastExplored, BattleKnownWalls KnownWalls = BattleKnownWalls.None, int Shade = 0)
{
    /// <summary>Whether the side knows what is in the part's place, be it nothing. With the floor it knows all.</summary>
    public bool Knows(BattleTilePart part) => FloorKnown || part switch
    {
        BattleTilePart.WestWall => (KnownWalls & BattleKnownWalls.West) != 0,
        BattleTilePart.NorthWall => (KnownWalls & BattleKnownWalls.North) != 0,
        _ => false,
    };
}

/// <summary>What a side knows now of a tile that has nothing to show, which is in no view.</summary>
public readonly record struct BattleBareTile(BattlePosition Position, BattleTileSight Sight);

/// <summary>One level of the map for a viewer: the map size and the tiles it may see, in index order.</summary>
public sealed record BattleLevelView(int Level, int Width, int Length, int LevelCount, IReadOnlyList<BattleTileView> Tiles, long Revision);

/// <summary>
/// The psi button (<c>BattlescapeState::updateUiButton</c>, <c>BattlescapeGame::psiButtonAction</c>, Phase 7 branch 6 S27): the unit's psi amp special weapon (when it is not the special button's) and
/// the action the button aims with it, the panic when the amp has a panic cost, else its own use.
/// </summary>
public sealed record BattlePsiButtonView(int ItemId, BattleAimKind Kind);

/// <summary>
/// <c>BattlescapeState::updateSoldierInfo</c>: a viewer's own unit with its bars, hands, the hostile units it sees and its wounded (and burning) units. The cap on indicators (<c>VISIBLE_MAX</c>) is the screen's.
/// <see cref="FatalWounds"/> is the unit's wounds over every body part (the panel's wound indicator). <see cref="VisibleUnitIds"/> lists the units the unit itself sees, then the live hostile units the viewer's side has spotted.
/// <see cref="SpecialIconItem"/> is <c>getSpecialIconWeapon</c> (the special-weapon button's item), <see cref="EmptyHandItem"/> the special weapon an empty hand's button opens
/// (<c>btnRightHandItemClick</c>'s loop over the battle types, the weapon must use an empty hand), <see cref="SpecialWeaponIds"/> every special weapon of the unit, and the last three the
/// hands' reaction flags (<c>isRightHandPreferredForReactions</c>, <c>isLeftHandDisabledForReactions</c>). <see cref="SpecialIconItem"/> is only set for a type <c>updateUiButton</c> shows (not none, ammo, grenade, proximity grenade, flare or corpse),
/// <see cref="ShownEmptyHandItem"/> is the empty hand's item <c>drawHandsItems</c> draws (it also needs <c>specialUseEmptyHandShow</c>), and <see cref="HasSkills"/> says the soldier's rules list a skill (branch 6's menu).
/// </summary>
public sealed record BattleUnitInfo(
    int UnitId,
    int? SoldierId,
    string UnitType,
    int TimeUnits,
    int MaxTimeUnits,
    int Energy,
    int MaxEnergy,
    int Health,
    int MaxHealth,
    int Stun,
    int Morale,
    int Mana,
    int MaxMana,
    bool Kneeled,
    BattleTileItemView? RightHand,
    BattleTileItemView? LeftHand,
    IReadOnlyList<int> VisibleUnitIds,
    IReadOnlyList<int> WoundedUnitIds,
    IReadOnlyList<int> BurningUnitIds,
    int FatalWounds = 0,
    BattleTileItemView? SpecialIconItem = null,
    BattleTileItemView? EmptyHandItem = null,
    IReadOnlyList<int>? SpecialWeaponIds = null,
    string PreferredHandForReactions = "",
    bool LeftHandDisabledForReactions = false,
    bool RightHandDisabledForReactions = false,
    BattleTileItemView? ShownEmptyHandItem = null,
    bool HasSkills = false,
    BattlePsiButtonView? PsiButton = null)
{
    /// <summary>
    /// <c>BattleUnit::getName</c> as the panel shows it: a soldier's name with its stat string, or its callsign in quotes while the battle shows callsigns; empty for a unit whose name is
    /// <see cref="NameId"/>. Text that a player wrote: the client shows it as it is and never translates it.
    /// </summary>
    public string Name { get; init; } = "";

    /// <summary>The string of the name of a unit that is no soldier: its type's, or its race's where the type is no string's ID.</summary>
    public string NameId { get; init; } = "";

    /// <summary>A soldier's name without its stat string or its callsign, which the inventory's edit begins with; null for any other unit. As <see cref="Name"/>, never translated.</summary>
    public string? SoldierName { get; init; }

    /// <summary>What the panel draws of a soldier (<c>getGeoscapeSoldier</c>), null for any other unit.</summary>
    public BattleSoldierLook? Soldier { get; init; }

    /// <summary>How many of <see cref="VisibleUnitIds"/>, from the first, the unit sees itself (<c>_numberOfDirectlyVisibleUnits</c>).</summary>
    public int DirectlyVisibleCount { get; init; }

    /// <summary>The units of <see cref="WoundedUnitIds"/> and <see cref="BurningUnitIds"/> together, in the battle's order (<c>oxceShowBurningAsWounded</c>).</summary>
    public IReadOnlyList<int> WoundedOrBurningUnitIds { get; init; } = [];

    /// <summary>The units about to pass out: those that lie unconscious and lose health, then those that stand with a stun level of three quarters of their health.</summary>
    public IReadOnlyList<int> PassingOutUnitIds { get; init; } = [];
}

/// <summary>A soldier's type, rank (0 for a rookie), armor and face (<c>Soldier::getLook</c>, <c>getLookVariant</c>), by which the client's own content has the images.</summary>
public sealed record BattleSoldierLook(string SoldierType, int Rank, string Armor, bool Female, int Look, int LookVariant);

/// <summary>
/// What <c>AlienInventoryState</c> shows of a unit that the viewer's side sees now, of any side: its name as the mod lets it be known (an alien's rank only where the rules show it), its armor, whether it
/// is a big unit, and what is in its hands, in the order in which it carries them.
/// </summary>
public sealed record BattleAlienInventoryView(int UnitId, BattleUnitNameView Name, string ArmorId, bool IsBig, IReadOnlyList<BattleHandItemView> Hands)
{
    /// <summary>A soldier's look, whose armor is the soldier's own, also where a mod has the unit wear another; null for any other unit.</summary>
    public BattleSoldierLook? Soldier { get; init; }

    /// <summary>The fatal wounds by body part (<c>UnitBodyPart</c>), and whether it burns; none and not where a script turned the unit's indicators off.</summary>
    public IReadOnlyList<int> FatalWounds { get; init; } = [];
    public bool Burns { get; init; }

    /// <summary>What the content's scripts read of the items in the hands, as <see cref="BattleInventoryView.ItemScripts"/>.</summary>
    public BattleScriptValuesView? ItemScripts { get; init; }
}

/// <summary>An item in a hand: its section of the inventory.</summary>
public sealed record BattleHandItemView(int ItemId, string ItemType, string Slot);

/// <summary>
/// Whom a medikit in the unit's hand, or of its special button, would treat now (<c>BattlescapeState::txtTooltipInExtra</c>): the original side of that unit, whether it lies on the ground, and whether
/// it is the user.
/// </summary>
public sealed record BattleMedikitAimView(BattleFaction Side, bool OnGround, bool Self);

/// <summary>How a previewed step stands against the unit's time units, energy and reserve (<c>Pathfinding::refreshPath</c>'s marker colours).</summary>
public enum BattlePathMarker
{
    /// <summary>Green: the unit can pay it and keep its reserve.</summary>
    Affordable,

    /// <summary>Yellow: the unit can pay it but would use the time units reserved for its weapon or for kneeling.</summary>
    ReservedTimeUnits,

    /// <summary>Red: the unit cannot pay time units or energy this far.</summary>
    Unaffordable,
}

/// <summary>
/// One tile of a previewed path: where the unit stands after the step, the direction it took (0-7, 8 up, 9 down), and the time units and
/// energy the unit would have left (not below 0) as the reference shows them over the tile.
/// </summary>
public readonly record struct BattlePathStepView(BattlePosition Position, int Direction, int TimeUnitsLeft, int EnergyLeft, BattlePathMarker Marker)
{
    /// <summary>The unit falls in this step, which costs nothing: the arrow of the tile above may turn down (<c>Pathfinding::refreshPath</c>).</summary>
    public bool Falls { get; init; }
}

/// <summary>
/// A path as a player would see it previewed (<c>Pathfinding::calculate</c> then <c>refreshPath</c>): the steps, the time units and energy the whole walk
/// would cost (the kneel's standing up and the turn before the first step included in the time units), or the refusal code when there is no walk
/// (<see cref="Steps"/> empty). The query reads the battle and changes nothing. A path into what the side does not know has only the steps before the first such tile, and their cost.
/// </summary>
public sealed record BattlePathView(int UnitId, BattlePosition Target, BattleMoveType Move, IReadOnlyList<BattlePathStepView> Steps, int TimeUnitsCost,
    int EnergyCost, string NoPathReason)
{
    /// <summary>The direction in which the path goes on after <see cref="Steps"/>, onto a tile that the viewer's side does not know (its length and cost are not told); null for a whole path.</summary>
    public int? GoesOn { get; init; }
}

/// <summary>The tiles a unit can reach with its time units and energy that the viewer has discovered, cheapest first (the first is its own).</summary>
public sealed record BattleReachableView(int UnitId, IReadOnlyList<BattlePosition> Tiles);

/// <summary>The queries of the battlescape screen (ADR 0038: every one takes the viewer and answers from what its side knows).</summary>
public interface IBattleViewQuery
{
    BattleSelectionView? QuerySelection(BattleViewer viewer);

    /// <summary>One level of the map, or null when there is no battle or the level is outside the map.</summary>
    BattleLevelView? QueryLevel(BattleViewer viewer, int level);

    /// <summary>The black shapes of what the viewer's side has not discovered, or null when there is no battle.</summary>
    BattleDarkTerrain? QueryDarkTerrain(BattleViewer viewer);

    /// <summary>What the content's presentation scripts read and no other view has (<see cref="BattleScriptValuesView"/>), or null when there is no battle or they read nothing of the kind.</summary>
    BattleScriptValuesView? QueryScriptValues(BattleViewer viewer);

    /// <summary>The items the viewer's side is shown, in the battle's order (<see cref="BattleItemView"/>), or null when there is no battle.</summary>
    IReadOnlyList<BattleItemView>? QueryItems(BattleViewer viewer);

    /// <summary>The unit's soldier info, or null for a unit that is not the viewer's side's, is out, or when there is no battle.</summary>
    BattleUnitInfo? QueryUnitInfo(BattleViewer viewer, int unitId);

    /// <summary>The unit's page of statistics, or null for a unit that is not the viewer's side's, is out, or when there is no battle.</summary>
    BattleUnitStatsView? QueryUnitStats(BattleViewer viewer, int unitId);

    /// <summary>What a unit holds and how it is (<see cref="BattleAlienInventoryView"/>), or null for a unit that the viewer's side does not see now, is out, or when there is no battle.</summary>
    BattleAlienInventoryView? QueryAlienInventory(BattleViewer viewer, int unitId);

    /// <summary>
    /// The sounds of <c>BATTLE.CAT</c> of which the unit answers the player with one (<c>BattleUnit::prepareUnitResponseSounds</c>), none when it has no such or the rules have no responses at all. Which one is heard, and whether, is each
    /// client's own choice (ADR 0057). Null for a unit that is not the viewer's side's, or when there is no battle.
    /// </summary>
    IReadOnlyList<int>? QueryUnitResponses(BattleViewer viewer, int unitId, BattleUnitResponse response);

    /// <summary>Whom a medikit would treat (<see cref="BattleMedikitAimView"/>), or null when it is nobody, the item is no medikit in a hand or of the special button of the unit, or the unit is not the viewer's side's live unit.</summary>
    BattleMedikitAimView? QueryMedikitAim(BattleViewer viewer, int unitId, int itemId);

    /// <summary>What the screen shows that the unit opened with the medikit (<see cref="BattleMedikitView"/>), or null when it can go on no more, the medikit is gone, or the unit is not the viewer's side's live unit.</summary>
    BattleMedikitView? QueryMedikit(BattleViewer viewer, int unitId, int itemId);

    /// <summary>The actions the rules accept for the viewer's unit now, or null when the unit is not the viewer's side's live unit.</summary>
    BattleLegalActions? QueryLegalActions(BattleViewer viewer, int unitId);

    /// <summary>
    /// The path the unit would walk to a tile (<c>Pathfinding::calculate</c> and <c>refreshPath</c>), or null when the unit is not the viewer's
    /// side's live unit on turn or the tile is outside the map. Of a path over tiles that the viewer has not discovered it has the steps before the first of them
    /// (<see cref="BattlePathView.GoesOn"/>), as the rest must not tell what the viewer cannot see. A path that does not exist is a view with no steps and the reason, as the walk's refusal tells it.
    /// </summary>
    BattlePathView? QueryPath(BattleViewer viewer, int unitId, BattlePosition target, BattleMoveType move = BattleMoveType.Normal);

    /// <summary>The discovered tiles the unit can reach (<c>Pathfinding::findReachable</c>), or null for a unit that is not the viewer's side's live unit on turn.</summary>
    BattleReachableView? QueryReachable(BattleViewer viewer, int unitId);

    /// <summary>
    /// The aiming actions the weapon in a hand of the viewer's unit offers (<c>ActionMenuState</c>), with the accuracy and time units of each, or null
    /// when the unit is not the viewer's side's live unit on turn or does not hold the item.
    /// </summary>
    BattleAimMenuView? QueryAimMenu(BattleViewer viewer, int unitId, int itemId);

    /// <summary>The skills a soldier of the viewer's side offers (<c>SkillMenuState</c>), or null when the unit is not the viewer's side's soldier on turn.</summary>
    BattleSkillMenuView? QuerySkillMenu(BattleViewer viewer, int unitId);

    /// <summary>
    /// What aiming a shot or a throw at a tile shows (the cursor and the checks of <c>ProjectileFlyBState</c>), or null when the unit is not the viewer's
    /// side's live unit on turn, does not hold the item, the action is a launch or a hit, or the viewer has not discovered the tile.
    /// <paramref name="forceFire"/> is Ctrl: the line of fire is not checked. <paramref name="skill"/> names the skill the shot is the action of (<c>BattleAction::skillRules</c>, Phase 7 branch 6 S27a):
    /// its weapon may be anywhere the unit carries it and the aim shows the skill's time units and costs, not the weapon's own.
    /// </summary>
    BattleAimView? QueryAim(BattleViewer viewer, int unitId, int itemId, BattleAimKind kind, BattlePosition target, bool forceFire = false, string skill = "");

    /// <summary>
    /// What the map's cursor says of a tile that the viewer's unit aims at (<see cref="BattleCursorView"/>), or null when the unit is not the viewer's side's live unit on turn, does not hold the
    /// item or does not offer the skill, or the tile is outside the map. As in the reference, the tile need not be discovered.
    /// </summary>
    BattleCursorView? QueryCursor(BattleViewer viewer, BattleCursorAim aim, BattlePosition target, bool ctrl);

    /// <summary>Where X-COM last saw or scanned the other sides' units (<see cref="BattleContactMark"/>), or null for another side's viewer, on another side's turn or without a battle.</summary>
    IReadOnlyList<BattleContactMark>? QueryContacts(BattleViewer viewer);

    /// <summary>The living units that X-COM does not see, which the minimap shows in a bug hunt (<see cref="BattleHuntedUnit"/>), or null for another side's viewer, without a bug hunt or without a battle.</summary>
    IReadOnlyList<BattleHuntedUnit>? QueryBugHunt(BattleViewer viewer);

    /// <summary>What X-COM's soldiers have learned in this battle (<see cref="BattleExperienceView"/>), or null for another side's viewer or without a battle.</summary>
    BattleExperienceView? QueryExperience(BattleViewer viewer);

    /// <summary>The viewer's <c>autoCombat</c> switch and which of his units the AI plays (<see cref="BattleAutoCombatView"/>), or null for another side's viewer or without a battle.</summary>
    BattleAutoCombatView? QueryAutoCombat(BattleViewer viewer);

    /// <summary>
    /// The damage that a strike with each weapon of the unit does (<see cref="BattleMeleePreview"/>): the left hand's, the right hand's, the special one of an empty hand and the special button's, those that
    /// there are. Null when the unit is not the viewer's side's live unit on turn. It runs the weapons' bonus rules.
    /// </summary>
    IReadOnlyList<BattleMeleePreview>? QueryMeleePreview(BattleViewer viewer, int unitId);
}

/// <summary>A unit on the minimap of a bug hunt (<c>SavedBattleGame::getBughuntMode</c> in <c>MiniMapView::draw</c>): its first tile, its side and how many tiles it is across. It has no unit's ID.</summary>
public readonly record struct BattleHuntedUnit(BattlePosition Position, BattleFaction Faction, int Size);

/// <summary>The reasons selection refuses.</summary>
internal static class BattleSelectionReasons
{
    internal static readonly CampaignReason Unavailable = new("battle.selection-unavailable",
        "Units are selected after the briefing, on X-COM's turn only.");

    internal static readonly CampaignReason UnitUnknown = new("battle.selection-unit-unknown",
        "The unit is no unit of the side on turn that can do this.");

    internal static readonly CampaignReason NoSpotter = new("battle.selection-no-spotter",
        "No selectable unit of the side sees that unit.");

    internal static readonly CampaignReason NothingToUndo = new("battle.selection-nothing-to-undo",
        "The unit is not the last one skipped, or it cannot be selected again.");

    internal static readonly CampaignReason VisionUnknown = new("battle.selection-vision-unknown",
        "The map has no such brightness.");
}
