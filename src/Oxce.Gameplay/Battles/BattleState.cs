using System.Collections.Immutable;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The battle aggregate (ADR 0038): the state <c>SavedBattleGame</c> holds. Live state keeps runtime handles and
/// mutable classes; it is captured only at the persistence boundary. One battle belongs to one campaign, which
/// serializes access to it.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>BattleUnit::MAX_SOLDIER_ID: geoscape soldiers keep their IDs; other units are numbered from here.</summary>
    internal const int MaximumSoldierId = 1_000_000;

    /// <summary>The largest map side the port accepts; reference maps are at most a few hundred tiles across.</summary>
    internal const int MaximumMapSide = 1_000;

    /// <summary>The most levels the port accepts (the reference's map blocks and vertical levels stay far below).</summary>
    internal const int MaximumMapHeight = 64;

    private readonly List<BattleUnit> _units = [];

    /// <summary><see cref="_units"/> by ID (the IDs are unique).</summary>
    private readonly Dictionary<int, BattleUnit> _unitsById = [];
    private readonly List<BattleItem> _items = [];

    internal BattleState(string missionType, string deploymentId, BattleMap map, int turnLimit, int chronoTrigger, int cheatTurn)
    {
        ArgumentNullException.ThrowIfNull(missionType);
        ArgumentNullException.ThrowIfNull(deploymentId);
        ArgumentNullException.ThrowIfNull(map);
        MissionType = missionType;
        DeploymentId = deploymentId;
        Field = new BattleField(map, this, this, _changes);
        Inventory = new BattleInventory(this, this, Field);
        TurnLimit = turnLimit;
        ChronoTrigger = chronoTrigger;
        CheatTurn = cheatTurn;
    }

    /// <summary>The mission's type; tests set it on a battle they build by hand.</summary>
    public string MissionType { get; internal set; }

    public string DeploymentId { get; internal set; }
    public int Width => Map.Width;
    public int Length => Map.Length;
    public int Height => Map.Height;
    public int TurnLimit { get; internal set; }
    public int ChronoTrigger { get; internal set; }
    public int CheatTurn { get; internal set; }

    /// <summary>The terrain the map was generated with (SavedBattleGame's terrain for later stages and scripts).</summary>
    public string TerrainId { get; internal set; } = "";

    /// <summary>SavedBattleGame::getLastUsedMapScript.</summary>
    public string MapScriptId { get; internal set; } = "";

    /// <summary>
    /// SavedBattleGame::getAlienCustomDeploy and getAlienCustomMission (setAlienCustom in run): the request's alien custom
    /// deployment and mission, empty when there is none. Briefing, debriefing and nextStage read them.
    /// </summary>
    public string AlienCustomDeploy { get; internal set; } = "";
    public string AlienCustomMission { get; internal set; } = "";

    /// <summary>SavedBattleGame::getDepth: 0 above water, otherwise the underwater depth.</summary>
    public int Depth { get; internal set; }

    /// <summary>SavedBattleGame::getGlobalShade (0-15).</summary>
    public int GlobalShade { get; internal set; }

    /// <summary>SavedBattleGame::getSelectedUnit: the first X-COM unit placed, or null.</summary>
    public int? SelectedUnitId { get; internal set => Set(ref field, value); }

    /// <summary>The craft inventory tile: where the X-COM units' equipment starts (BattleUnit::setInventoryTile).</summary>
    public BattlePosition? CraftInventoryTile { get; internal set; }

    /// <summary>
    /// SavedBattleGame::applyEnviroEffects: the environment's armor transformations (armor to armor), which every unit
    /// created from a unit rule wears (the BattleUnit(Unit*) constructor), or null.
    /// </summary>
    public IReadOnlyDictionary<string, string>? ArmorTransformations { get; internal set; }

    /// <summary>SavedBattleGame::getStartingCondition's type ("" for none).</summary>
    public string StartingConditionId { get; init; } = "";

    /// <summary>SavedBattleGame::getEnviroEffects' type: the deployment's, else the terrain's ("" for none).</summary>
    public string EnviroEffectsId { get; internal set; } = "";

    /// <summary>
    /// SavedBattleGame's <c>_ecEnabledFriendly</c>, <c>_ecEnabledHostile</c> and <c>_ecEnabledNeutral</c>: whether each
    /// faction's environmental condition applies in this battle, drawn by applyEnviroEffects (all off without enviro effects).
    /// </summary>
    public (bool Friendly, bool Hostile, bool Neutral) EnvironmentalConditions { get; internal set; }

    /// <summary>SavedBattleGame::getMusic: the deployment's or the terrain's pick ("" for none).</summary>
    public string Music { get; internal set; } = "";

    /// <summary>The armor a unit created from a unit rule wears: the environment's transformation of its own, if any.</summary>
    internal RuntimeArmorRule TempUnitArmor(RuntimeArmorRule armor)
    {
        if (ArmorTransformations is null || !ArmorTransformations.TryGetValue(armor.Type, out var transformed)) return armor;
        return RequiredRules.Armors.TryGet(transformed, out var handle) ? RequiredRules.Armors[handle].Value
            : throw new Generation.MapGenerationException($"Armor transformation target {transformed} does not exist.");
    }

    /// <summary>Mod::getUnit with the required flag: the unit rule a battle unit is created from, and the armor it wears here.</summary>
    internal (RuntimeBattleUnitRule Rule, RuntimeArmorRule Armor) UnitRule(string type)
    {
        var rules = RequiredRules;
        if (!rules.TryGetBattleUnit(type, out var unitRule) || !rules.Units.TryGet(type, out var handle))
            throw new Generation.MapGenerationException($"Unit {type} does not exist.");
        return rules.Units[handle].Value.Armor is { } armor ? (unitRule, TempUnitArmor(rules.Armors[armor].Value))
            : throw new Generation.MapGenerationException($"Unit {type} has no armor.");
    }

    /// <summary>
    /// Armor::getMovementTypeByDepth, which every BattleUnit constructor applies: a floating armor (3) flies underwater
    /// and walks on land, a sinking one (4) the reverse; walk, fly and slide stay.
    /// </summary>
    internal int MovementType(RuntimeArmorRule armor) => armor.MovementType switch
    {
        3 => Depth > 0 ? 1 : 0,
        4 => Depth == 0 ? 1 : 0,
        var type => type,
    };

    /// <summary>SavedBattleGame::getStorageSpace: a base defense's storage tiles, where the base's stores go.</summary>
    public IReadOnlyList<BattlePosition> StorageSpace { get; internal set; } = [];

    /// <summary>SavedBattleGame::getModuleMap: per 10x10 block, a base defense's module tiles (empty for other battles).</summary>
    public Generation.BattleBaseModule[][] BaseModules { get; internal set; } = [];

    /// <summary>SavedBattleGame::_turn: 0 until the first turn starts after the briefing.</summary>
    public int Turn { get; internal set => Set(ref field, value); }

    /// <summary>SavedBattleGame::_side: the faction whose turn it is.</summary>
    public BattleFaction Side { get; internal set => Set(ref field, value); } = BattleFaction.Player;

    private readonly BattleChangeCounter _changes = new();

    /// <summary>
    /// A number that every change of the battle moves up at once, inside a command too, whether or not the rule marks it (<see cref="BattleChangeCounter"/>):
    /// two equal readings mean that nothing was written in between.
    /// </summary>
    internal long Changes => _changes.Value;

    private void Set<T>(ref T field, T value) => BattleChangeCounter.Set(_changes, ref field, value);

    private long _committedRevision;
    private bool _changePending;
    private int _commandDepth;
    private BattleOptions _options = BattleOptions.Default;

    /// <summary>
    /// Changes with every committed battle change, so clients know to refresh. A rule that changes the battle marks it (<see cref="MarkChanged"/>);
    /// the runtime commits the marks of a command as one bump when the command ends. A rule run outside a command (the generator, a test calling it
    /// directly) bumps the revision at each mark, as before.
    /// </summary>
    public long Revision => _committedRevision + (_changePending ? 1 : 0);

    /// <summary>
    /// Marks the battle as changed: inside a runtime command any number of marks make one bump of <see cref="Revision"/>, committed by
    /// <see cref="EndCommand"/>; outside one each mark is a bump.
    /// </summary>
    internal void MarkChanged()
    {
        _changes.Count();
        if (_commandDepth == 0) _committedRevision++;
        else _changePending = true;
    }

    /// <summary>The runtime's command starts: the marks that follow are committed together by <see cref="EndCommand"/>.</summary>
    internal void BeginCommand() => _commandDepth++;

    /// <summary>The runtime's command ends: one bump of <see cref="Revision"/> if it marked the battle changed.</summary>
    internal void EndCommand()
    {
        if (_commandDepth > 0) _commandDepth--;
        if (_commandDepth == 0) _commandActor = null;
        if (_commandDepth != 0 || !_changePending) return;
        _committedRevision++;
        _changePending = false;
    }

    /// <summary>The user options the rules read; the runtime sets them once, and every unit the battle holds reads the same set.</summary>
    internal BattleOptions Options
    {
        get => _options;
        set
        {
            _options = value ?? throw new ArgumentNullException(nameof(value));
            Map.TerrainSquishyness = value.TerrainSquishyness;
            _aiPathfinder = null;
            foreach (var unit in _units) unit.Options = value;
        }
    }

    public IReadOnlyList<BattleUnit> Units => _units;

    /// <summary>SavedBattleGame's bug hunt mode (off at the start) and the turn it may start from.</summary>
    public bool BughuntMode { get; internal set => Set(ref field, value); }
    public int BughuntMinTurn { get; internal set; }

    /// <summary>SavedBattleGame::getVIPSurvivalPercentage and getVIPEscapeType.</summary>
    public int VipSurvivalPercentage { get; internal set; }
    public int VipEscapeType { get; internal set; }

    /// <summary>SavedBattleGame::getObjectiveType (a special tile type, -1 for none) and getObjectiveCount.</summary>
    public int ObjectiveType { get; internal set; } = -1;
    public int ObjectiveCount { get; internal set => Set(ref field, value); }

    private readonly Dictionary<string, int> _returnedToBase = new(StringComparer.Ordinal);

    /// <summary>
    /// What the starting condition sent back to base storage (disabled vehicles with their clips, disabled items); the
    /// campaign adds it to the base when the battle starts.
    /// </summary>
    public IReadOnlyDictionary<string, int> ReturnedToBase => _returnedToBase;

    internal void ReturnToBase(string itemType, int quantity) =>
        _returnedToBase[itemType] = checked(_returnedToBase.GetValueOrDefault(itemType) + quantity);

    private readonly Dictionary<int, BattleSoldierArmor> _soldierArmors = [];

    /// <summary>
    /// deployXCOM's armor pass: the soldiers whose armor the environment transformed or the starting condition replaced, by
    /// soldier ID, with the armor they wear in the battle. Generation only (not saved): the campaign gives each soldier that
    /// armor, remembering the original as <c>transformedArmor</c> or <c>replacedArmor</c>, when the battle starts.
    /// </summary>
    internal IReadOnlyDictionary<int, BattleSoldierArmor> SoldierArmors => _soldierArmors;

    internal void ChangeSoldierArmor(int soldierId, string armor, bool transformed) =>
        _soldierArmors[soldierId] = new(armor, transformed);

    private readonly Dictionary<string, int> _takenFromBase = new(StringComparer.Ordinal);

    /// <summary>
    /// What a base defense takes out of the base's storage: the stored vehicles and their clips (Base::setupDefenses) and
    /// the stores the defenders equip (deployXCOM); the campaign removes it when the battle starts.
    /// </summary>
    public IReadOnlyDictionary<string, int> TakenFromBase => _takenFromBase;

    internal void TakeFromBase(string itemType, int quantity) =>
        _takenFromBase[itemType] = checked(_takenFromBase.GetValueOrDefault(itemType) + quantity);

    /// <summary>
    /// SavedBattleGame::getBaseStorageItems: the base's storage as deployXCOM found it (after setupDefenses took the stored
    /// vehicles), for the debriefing's list of recovered items.
    /// </summary>
    public IReadOnlyDictionary<string, int> BaseStorageItems { get; internal set; } = new Dictionary<string, int>(StringComparer.Ordinal);

    private readonly List<BattleItem> _guaranteedRecovered = [];

    /// <summary>SavedBattleGame::getGuaranteedRecoveredItems: items off the map that go home after the battle, by ID.</summary>
    public IReadOnlyList<BattleItem> GuaranteedRecoveredItems => _guaranteedRecovered;

    /// <summary>BattlescapeGenerator::sendItemsToLimbo: the items leave the map (and the battle's items) for guaranteed recovery.</summary>
    internal void SendToLimbo(IReadOnlyCollection<BattleItem> items)
    {
        foreach (var item in items)
        {
            item.Tile = null;
            // setFuseTimer(-1): unprimed, the fuse off.
            item.FuseTimer = -1;
            item.FuseEnabled = false;
        }
        _items.RemoveAll(items.Contains);
        _changes.NoteItemList();
        _guaranteedRecovered.AddRange(items);
        _guaranteedRecovered.Sort(static (left, right) => left.Id.CompareTo(right.Id));
        MarkChanged();
    }

    /// <summary>SavedBattleGame::getAlienItemLevel: the month row of Mod::getAlienItemLevels the aliens draw from.</summary>
    public int AlienItemLevel { get; internal set; }

    /// <summary>SavedBattleGame's reinforcements deployment, race and item level (the alien deployment's, kept for later waves).</summary>
    public string ReinforcementsDeployment { get; internal set; } = "";
    public string ReinforcementsRace { get; internal set; } = "";
    public int ReinforcementsItemLevel { get; internal set; }

    /// <summary>SavedBattleGame::getItems, in creation order.</summary>
    public IReadOnlyList<BattleItem> Items => _items;

    /// <summary>SavedBattleGame::getCurrentItemId: the ID the next item gets.</summary>
    public int NextItemId { get; private set => Set(ref field, value); }

    /// <summary>
    /// getCurrentItemId's post-increment: the next item ID, taken whether or not the item is kept (an item that fits
    /// nowhere is deleted but its ID stays used).
    /// </summary>
    internal int TakeItemId() => NextItemId++;

    /// <summary>Adds a created item to the battle's items (SavedBattleGame::getItems push_back).</summary>
    internal void AddItem(BattleItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Tile is { } position && !Contains(position)) throw new InvalidOperationException($"Item tile {position} is outside the map.");
        if (Rules is { } itemRules && !item.HasRule) item.BindRule(itemRules);
        _items.Add(item);
        item.Changes = _changes;
        _changes.NoteItemList();
        MarkChanged();
    }

    /// <summary>SavedBattleGame::createItemForTile: the item on the ground of a tile (or nowhere when the tile is null).</summary>
    internal BattleItem AddItemOnTile(BattleItem item, BattlePosition? tile)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.Slot = tile is null ? "" : GroundSlot;
        if (tile is { } position) AddToTile(item, position);
        else item.Tile = null;
        AddItem(item);
        return item;
    }

    /// <summary>What each unit carries, in creation and in arrival order, since the items' places last changed (<see cref="BattleChangeCounter.ItemPlaces"/>).</summary>
    private readonly Dictionary<int, (ImmutableArray<BattleItem> Created, ImmutableArray<BattleItem> Arrived)> _inventories = [];

    private long _inventoriesPlaces = -1;

    /// <summary>BattleUnit::getInventory: the items a unit carries in its inventory sections, in creation order.</summary>
    internal ImmutableArray<BattleItem> InventoryOf(BattleUnit unit) => Inventories(unit).Created;

    /// <summary>
    /// The AI asks what a unit has in its hands for every tile it scores and every unit there, hundreds of thousands of times a turn, so the battle's items (over a thousand on a large map)
    /// are looked through once per unit until an item moves.
    /// </summary>
    private (ImmutableArray<BattleItem> Created, ImmutableArray<BattleItem> Arrived) Inventories(BattleUnit unit)
    {
        if (_inventoriesPlaces != _changes.ItemPlaces)
        {
            _inventories.Clear();
            _inventoriesPlaces = _changes.ItemPlaces;
        }
        if (_inventories.TryGetValue(unit.Id, out var kept)) return kept;
        var created = _items.Where(item => item.OwnerUnitId == unit.Id && item.Slot.Length != 0).ToImmutableArray();
        return _inventories[unit.Id] = (created, created.OrderBy(static item => item.ArrivalOrder).ToImmutableArray());
    }

    /// <summary>Mod::getInventoryGround.</summary>
    internal const string GroundSlot = "STR_GROUND";

    /// <summary>SavedBattleGame::getTileIndex.</summary>
    public int TileIndex(BattlePosition position) => Map.TileIndex(position);

    public bool Contains(BattlePosition position) => Map.Contains(position);

    internal void AddUnit(BattleUnit unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (_units.Exists(existing => existing.Id == unit.Id))
            throw new InvalidOperationException($"Battle unit {unit.Id} already exists.");
        if (unit.Position is { } position)
        {
            foreach (var covered in BattleMap.Footprint(position, unit.ArmorSize))
            {
                if (!Contains(covered)) throw new InvalidOperationException($"Battle unit {unit.Id} is outside the map.");
                if (Map.UnitAt(Map.TileIndex(covered)) is { } other && other != unit.Id)
                    throw new InvalidOperationException($"Battle unit {unit.Id} stands on unit {other}.");
            }
        }
        if (Rules is { } unitRules && !unit.RulesBound) unit.BindRules(unitRules);
        _units.Add(unit);
        _unitsById.Add(unit.Id, unit);
        unit.Options = _options;
        unit.Changes = _changes;
        // BattleUnit::setTile: every tile under the unit's armor, then updateTileFloorState (a unit on no tile has floor).
        Field.Occupy(unit);
        MarkChanged();
    }

    internal void SetSpotted(BattleUnit unit, BattleFaction faction, bool spotted)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (!_units.Contains(unit)) throw new InvalidOperationException($"Battle unit {unit.Id} is not in this battle.");
        if (unit.IsSpottedBy(faction) == spotted) return;
        unit.SetSpottedBy(faction, spotted);
        MarkChanged();
    }

    public BattleOverview Overview(BattleViewer viewer)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        var units = new List<BattleUnitView>();
        var hands = HeldItems();
        foreach (var unit in _units)
            if (IsShownTo(viewer.Faction, unit)) units.Add(ViewOf(viewer.Faction, unit, hands));
        return new BattleOverview(MissionType, DeploymentId, Width, Length, Height, Turn, Side, TurnLimit, Revision,
            units.AsReadOnly())
        {
            Phase = Phase,
            RestoreNotes = RestoreNotes,
            NamesShown = NameDisplay,
            Depth = Depth,
            AnimationFrame = AnimFrame,
            MapBackgroundColor = EnviroEffectsId.Length != 0 && Rules?.Battle.EnviroMapBackgroundColors.TryGetValue(EnviroEffectsId, out var color) == true
                ? color : BattleOverview.DefaultMapBackgroundColor,
            PersonalLight = viewer.Faction == BattleFaction.Player ? Field.PersonalLighting : null,
            EnviroEffectsId = EnviroEffectsId,
            GlobalShade = GlobalShade,
            Vision = viewer.Faction == BattleFaction.Player ? KeptMapVision : default,
            IgnoresAutoNightVision = Rules?.Battle.EnviroWithoutAutoNightVision.Contains(EnviroEffectsId) == true,
            Music = Music,
            Ambience = new(Ambience, AmbientVolume, AmbienceRandom, MinimumAmbienceRandomDelay, MaximumAmbienceRandomDelay, CurrentAmbienceDelay),
            ManaBar = Rules?.Campaign.Combat is { ManaEnabled: true, ManaBar: true } && ManaUnlocked(CampaignLink?.Research ?? BattleResearchGate.Everything),
        };
    }

    /// <summary>What <c>BriefingState</c> shows of a deployment's or a wave's briefing: the title and description default to the mission type's, the lines are the ones the briefing set.</summary>
    internal BattleBriefing BriefingOf(Oxce.Mods.Rulesets.Runtime.RuntimeBriefing data) =>
        new(data.Title.Length != 0 ? data.Title : MissionType, data.Description.Length != 0 ? data.Description : MissionType + "_BRIEFING",
            data.Music, data.Background, data.Cutscene, data.Palette, data.TextOffset, data.ShowTarget, data.ShowCraft,
            RequiredRules.Campaign.OperationNamesFirst.Count != 0, TargetName, CraftOrBaseName, Phase);

    /// <summary>
    /// Checks the invariants every generated battle keeps (Phase 7 branch 1 acceptance; branch 2 adds restored ones): every unit on the map
    /// stands where <c>setUnitPosition</c> would put it, on tiles that name it, and no unit that is out stands on the map; every route node lies inside the map and
    /// links only to live nodes or the reference's special values; every item has exactly one holder (a tile, a unit, or
    /// the one weapon it is loaded in). A failure is a generator defect, not invalid content.
    /// </summary>
    public void Validate() => Validate(placement: true);

    /// <summary>
    /// <see cref="Validate()"/> without the placement check when <paramref name="placement"/> is false: a restored battle's
    /// units stand where the save puts them (resetUnitTiles), which the battle's events may have made a tile
    /// setUnitPosition would refuse.
    /// </summary>
    internal void Validate(bool placement)
    {
        var ids = new HashSet<int>();
        foreach (var unit in _units)
        {
            if (!ids.Add(unit.Id)) throw new InvalidOperationException($"Battle unit {unit.Id} is listed twice.");
            if (unit.Position is not { } position) continue;
            // resetUnitTiles: a unit that is out (dead, unconscious or ignored) stands on no tile.
            if (unit.IsOut) throw new InvalidOperationException($"Battle unit {unit.Id} is out but stands on the map.");
            if (!Contains(position)) throw new InvalidOperationException($"Battle unit {unit.Id} is outside the map.");
            foreach (var covered in BattleMap.Footprint(position, unit.ArmorSize))
                if (!Contains(covered) || Map.UnitAt(Map.TileIndex(covered)) != unit.Id)
                    throw new InvalidOperationException($"Battle unit {unit.Id} is not on its tile {covered}.");
            if (placement && Generation.BattlePlacement.TryPosition(Map, unit, position) != position)
                throw new InvalidOperationException($"Battle unit {unit.Id} cannot stand at {position}.");
        }
        for (var tile = 0; tile < Map.TileCount; tile++)
            if (Map.UnitAt(tile) is { } standing && !ids.Contains(standing))
                throw new InvalidOperationException($"Tile {tile} names battle unit {standing}, which is not in the battle.");
        ValidateNodes();
        ValidateItems(ids, restored: !placement);
    }

    // Node links: an ID in the node list, or -1 (unused) to -5 (west), the reference's values while unconnected.
    private void ValidateNodes()
    {
        var nodes = Map.Nodes;
        for (var index = 0; index < nodes.Count; index++)
        {
            var node = nodes[index];
            if (node.IsDummy) continue;
            if (node.Id != index) throw new InvalidOperationException($"Route node {node.Id} is at index {index}.");
            if (!Contains(node.Position)) throw new InvalidOperationException($"Route node {node.Id} is outside the map.");
            foreach (var link in node.Links)
                if (link is < -5 || link >= nodes.Count || link >= 0 && nodes[link].IsDummy)
                    throw new InvalidOperationException($"Route node {node.Id} links to {link}, which is no node of the map.");
        }
    }

    // A restored battle's item may be held by nothing (SavedBattleGame::load): the items of a unit the load left out, a
    // ground item saved without a position, or ammo no weapon names.
    private void ValidateItems(HashSet<int> units, bool restored)
    {
        var holders = new Dictionary<int, int>();
        foreach (var item in _items)
        {
            if (!holders.TryAdd(item.Id, 0)) throw new InvalidOperationException($"Battle item {item.Id} is listed twice.");
            // A corpse names its unit, and a previous owner is a unit of the battle (findUnitById).
            if (item.CorpseUnitId is { } corpse && !units.Contains(corpse))
                throw new InvalidOperationException($"Battle item {item.Id} is the corpse of missing unit {corpse}.");
            if (item.PreviousOwnerUnitId is { } previous && !units.Contains(previous))
                throw new InvalidOperationException($"Battle item {item.Id} was carried by missing unit {previous}.");
            if (item.Tile is { } tile)
            {
                if (!Contains(tile)) throw new InvalidOperationException($"Battle item {item.Id} is outside the map.");
                holders[item.Id]++;
            }
            if (item.OwnerUnitId is { } owner)
            {
                if (!units.Contains(owner)) throw new InvalidOperationException($"Battle item {item.Id} belongs to missing unit {owner}.");
                if (item.Slot.Length == 0 && !item.IsSpecialWeapon)
                    throw new InvalidOperationException($"Battle item {item.Id} is carried in no inventory section.");
                holders[item.Id]++;
            }
        }
        foreach (var weapon in _items)
            foreach (var slot in weapon.AmmoSlots)
            {
                if (slot is not { } ammo || ammo == weapon.Id) continue;
                if (!holders.TryGetValue(ammo, out var count) || !_items.Exists(item => item.Id == ammo && item.IsAmmo))
                    throw new InvalidOperationException($"Battle item {weapon.Id} is loaded with {ammo}, which is no loaded ammo of the battle.");
                holders[ammo] = count + 1;
            }
        var recovered = new HashSet<int>();
        foreach (var (list, kind) in new[] { (_guaranteedRecovered, "guaranteed"), (_conditionalRecovered, "conditional") })
            foreach (var item in list)
            {
                if (holders.ContainsKey(item.Id))
                    throw new InvalidOperationException($"Battle item {item.Id} is both on the map and in {kind} recovery.");
                if (!recovered.Add(item.Id)) throw new InvalidOperationException($"Battle item {item.Id} is listed twice for recovery.");
                // ADR 0039 (branch 3, S4): an owned recovery-list item in an inventory section would join the unit's inventory in the reference; refused (a special built-in item stays owned in no section).
                if (item.OwnerUnitId is { } holder && !item.IsSpecialWeapon)
                    throw new InvalidOperationException($"Battle item {item.Id} is owned by unit {holder} but listed for {kind} recovery.");
            }
        foreach (var (item, count) in holders)
            if (count > 1 || count == 0 && !restored) throw new InvalidOperationException($"Battle item {item} has {count} holders.");
    }
}

/// <summary>A unit in a battle (BattleUnit): identity, side and controller so far.</summary>
internal sealed partial class BattleUnit
{
    // One bit per faction that has spotted this unit (ADR 0038: visibility is per faction).
    private int _spottedBy;

    public BattleUnit(int id, BattleFaction faction, BattleController controller)
    {
        if (!Enum.IsDefined(faction)) throw new ArgumentOutOfRangeException(nameof(faction));
        if (!Enum.IsDefined(controller.Kind)) throw new ArgumentOutOfRangeException(nameof(controller));
        Id = id;
        _faction = faction;
        OriginalFaction = faction;
        Controller = controller;
    }

    public int Id { get; }
    /// <summary>BattleUnit::getFaction: the side the unit fights for now (mind control changes it).</summary>
    public BattleFaction Faction
    {
        get => _faction;
        set => SetShown(ref _faction, Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(value)));
    }

    public BattleController Controller { get; set => SetShown(ref field, value); }

    private BattleFaction _faction;

    /// <summary>The counter of the battle that holds the unit, null before it is added to one.</summary>
    internal BattleChangeCounter? Changes
    {
        get;
        set
        {
            field = value;
            TurnsSinceSpotted.Changes = TurnsLeftSpottedForSnipers.Changes = value;
            TurnsSinceSeenBy.Changes = TileLastSpottedBy.Changes = TileLastSpottedForBlindShotBy.Changes = value;
        }
    }

    private void Set<T>(ref T field, T value) => BattleChangeCounter.Set(Changes, ref field, value);

    /// <summary>A value that a side is shown of the unit (<see cref="BattleUnitView"/>): the battle tells it with <see cref="BattleUnitsChanged"/>.</summary>
    private void SetShown<T>(ref T field, T value)
    {
        Set(ref field, value);
        Changes?.NoteUnit(Id);
    }

    /// <summary>One side of <see cref="CurrentArmor"/>.</summary>
    internal void SetCurrentArmor(int side, int value) => SetShown(ref CurrentArmor[side], value);

    /// <summary>One body part of <see cref="FatalWounds"/>.</summary>
    internal void SetFatalWounds(int part, int value) => SetShown(ref FatalWounds[part], value);

    /// <summary>BattleUnit::getType: the soldier type or the unit rule.</summary>
    public string UnitType { get; init; } = "";

    /// <summary>The geoscape soldier this unit is, or null for vehicles and aliens.</summary>
    public int? SoldierId { get; init; }

    /// <summary>The armor the unit fights in (after transformations and replacements) and its size and movement type.</summary>
    public string ArmorId { get; internal set => SetShown(ref field, value); } = "";

    /// <summary>The geoscape soldier's own armor when the battle armor differs (transformed or replaced), else "".</summary>
    public string OriginalArmorId { get; internal set; } = "";
    public int ArmorSize { get; internal set; } = 1;
    public int MovementType { get; set => SetShown(ref field, value); }

    /// <summary>BattleUnit::getDirection (0-7).</summary>
    public int Direction { get; set => SetShown(ref field, value); }

    /// <summary>The unit's tile, or null while it is not on the map.</summary>
    public BattlePosition? Position { get; set => SetShown(ref field, value); }

    /// <summary>
    /// BattleUnit::setInventoryTile: before the first turn the generator gives every X-COM unit the craft inventory tile as its
    /// tile, so the pre-battle inventory and startFirstTurn see the pile wherever the unit stands. Null once resetUnitTiles puts
    /// the unit on its own tile, and for a unit spawned later or restored from a save (the reference's load sets the own tile).
    /// </summary>
    public BattlePosition? InventoryTile { get; set => Set(ref field, value); }

    /// <summary>BattleUnit::getBaseStats: the soldier's statistics with all bonuses, or the unit rule's plus its armor's.</summary>
    public BattleUnitStats Stats { get; set => Set(ref field, value); }

    /// <summary>BattleUnit::getTimeUnits, getEnergy, getHealth, getMana, getMorale, getStunlevel.</summary>
    public int TimeUnits { get; set => SetShown(ref field, value); }
    public int Energy { get; set => SetShown(ref field, value); }
    public int Health { get; set => SetShown(ref field, value); }
    public int Mana { get; set => SetShown(ref field, value); }
    public int Morale { get; set => SetShown(ref field, value); } = 100;
    public int StunLevel { get; set => SetShown(ref field, value); }

    /// <summary>BattleUnit::isVIP: a civilian the deployment marks as a VIP.</summary>
    public bool IsVip { get; set; }

    /// <summary>BattleUnit::getRankInt (aliens: the deployment rank).</summary>
    public int Rank { get; set; }

    /// <summary>BattleUnit::isSummonedPlayerUnit: a player unit that does not count for the battle's outcome.</summary>
    public bool SummonedPlayerUnit { get; set; }

    /// <summary>BattleUnit::getTurretType: the turret sprite of a vehicle's weapon, -1 without one.</summary>
    public int TurretType { get; set => SetShown(ref field, value); } = -1;

    /// <summary>BattleUnit::getSpecialWeapon: the special built-in items, at most SPEC_WEAPON_MAX.</summary>
    public List<int> SpecialWeaponIds { get; } = [];

    public bool IsSpottedBy(BattleFaction faction) => (_spottedBy & (1 << (int)faction)) != 0;

    // Through BattleState.SetSpotted, which counts the revision.
    internal void SetSpottedBy(BattleFaction faction, bool spotted)
    {
        if (!Enum.IsDefined(faction)) throw new ArgumentOutOfRangeException(nameof(faction));
        Set(ref _spottedBy, spotted ? _spottedBy | 1 << (int)faction : _spottedBy & ~(1 << (int)faction));
    }
}

/// <summary>A soldier's battle armor (deployXCOM): transformed by the environment, else replaced by the starting condition.</summary>
internal readonly record struct BattleSoldierArmor(string Armor, bool Transformed);
