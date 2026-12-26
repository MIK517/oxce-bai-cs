using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>What of a <see cref="BattlePresentationModel"/> was not as the next view shows it: the tiles, units and items by position and ID (for a unit or item also what the scripts read of it), and whether the battle's own values (turn, side, light, what the scripts read) were not.</summary>
public sealed record BattleModelDifferences(IReadOnlyList<BattlePosition> Tiles, IReadOnlyList<int> Units, IReadOnlyList<int> Items, bool Battle)
{
    public bool IsEmpty => Tiles.Count == 0 && Units.Count == 0 && Items.Count == 0 && !Battle;
}

/// <summary>
/// The battle as a client draws it (ADR 0050, ADR 0055, "The client model"): made from the viewer's views once, then advanced by the events the viewer is sent, one at a time as their animations play.
/// It decides nothing and knows no rule. At the end of a command's events it is what the next view shows; <see cref="Take"/> compares the two, says what was not and goes on from the view.
/// </summary>
public sealed class BattlePresentationModel : IBattleScriptScene
{
    private const int PartCount = 4;

    /// <summary>What the viewer was told of each tile. One that became bare stays here, though it is not shown (<see cref="Shown"/>): the next event may give it smoke where its last part was destroyed.</summary>
    private BattleTileView?[] _tiles;

    /// <summary>What the viewer's side knows of each tile, also of one without a view.</summary>
    private BattleTileSight[] _sight;
    private readonly Dictionary<int, BattleUnitView> _units;
    private readonly Dictionary<int, BattleItemView> _items;

    /// <summary>The unit shown on each tile, by the tile's index; a tile that is not held can have one until the side's sight tells the tile.</summary>
    private int?[] _standing;

    public BattlePresentationModel(BattleViewer viewer, BattleOverview overview, IEnumerable<BattleLevelView> levels, IEnumerable<BattleItemView> items,
        BattleDarkTerrain? dark = null, BattleScriptValuesView? scriptValues = null)
    {
        ArgumentNullException.ThrowIfNull(overview);
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(items);
        Viewer = viewer;
        TakeDark(dark);
        (AnimationFrame, EnviroEffectsId) = (overview.AnimationFrame, overview.EnviroEffectsId);
        (TurnLimit, ManaBar) = (overview.TurnLimit, overview.ManaBar);
        (GlobalShade, Vision, IgnoresAutoNightVision) = (overview.GlobalShade, overview.Vision, overview.IgnoresAutoNightVision);
        (Width, Length, Height) = (overview.Width, overview.Length, overview.Height);
        (Turn, Side, Depth, MapBackgroundColor, PersonalLight) = (overview.Turn, overview.Side, overview.Depth, overview.MapBackgroundColor, overview.PersonalLight);
        _tiles = new BattleTileView?[Width * Length * Height];
        _standing = new int?[_tiles.Length];
        _sight = dark is null ? new BattleTileSight[_tiles.Length] : dark.Sight.ToArray();
        foreach (var level in levels)
            foreach (var tile in level.Tiles)
            {
                var index = IndexOf(tile.Position);
                _tiles[index] = tile;
                _sight[index] = tile.Sight;
                if (tile.UnitId is { } unit) _standing[index] = unit;
            }
        _units = overview.Units.ToDictionary(static unit => unit.Id);
        _items = items.ToDictionary(static item => item.ItemId);
        ScriptBattleValues = scriptValues?.Battle ?? [];
        _scriptUnits = scriptValues?.Units.ToDictionary(static unit => unit.UnitId) ?? [];
        _scriptItems = scriptValues?.Items.ToDictionary(static item => item.ItemId) ?? [];
        _screen = new BattleScreenState(AnimationFrame);
    }

    /// <summary>The model of the player's view now, or null while there is no battle or a command runs.</summary>
    public static BattlePresentationModel? From(IBattlePlayerQueries queries)
    {
        ArgumentNullException.ThrowIfNull(queries);
        if (queries.Viewer is not { } viewer || queries.QueryBattle() is not { } overview || queries.QueryItems() is not { } items ||
            queries.QueryDarkTerrain() is not { } dark) return null;
        var levels = new List<BattleLevelView>();
        for (var level = 0; level < overview.Height; level++)
        {
            if (queries.QueryLevel(level) is not { } view) return null;
            levels.Add(view);
        }
        return new BattlePresentationModel(viewer, overview, levels, items, dark, queries.QueryScriptValues());
    }

    public BattleViewer Viewer { get; private set; }
    public int Width { get; private set; }
    public int Length { get; private set; }
    public int Height { get; private set; }
    public int Turn { get; private set; }
    public BattleFaction Side { get; private set; }
    public int Depth { get; private set; }

    /// <summary>The unit that the AI is at in the turn that it plays, below 0 for one that the side does not see or none (<see cref="AiUnitSelected"/>); null when no AI plays.</summary>
    public int? AiUnitId { get; private set; }

    /// <summary>The unit of <see cref="AiUnitId"/>, null when the side does not see it, and from when it is out (<c>UnitDieBState::think</c>'s clearUnitSelection).</summary>
    public BattleUnitView? AiUnit => AiUnitId is { } id && _units.GetValueOrDefault(id) is { IsOut: false } unit ? unit : null;

    /// <summary><see cref="AiUnitSelected.Progress"/>.</summary>
    public int AiPercent { get; private set; }

    /// <summary><see cref="BattleOverview.MapBackgroundColor"/>.</summary>
    public int MapBackgroundColor { get; private set; }

    /// <summary><see cref="BattleOverview.PersonalLight"/>.</summary>
    public bool? PersonalLight { get; private set; }

    /// <summary><see cref="BattleOverview.AnimationFrame"/>.</summary>
    public int AnimationFrame { get; }

    /// <summary><see cref="BattleOverview.EnviroEffectsId"/>.</summary>
    public string EnviroEffectsId { get; private set; }

    /// <summary><see cref="BattleOverview.TurnLimit"/>, 0 for none.</summary>
    public int TurnLimit { get; private set; }

    /// <summary><see cref="BattleOverview.ManaBar"/>.</summary>
    public bool ManaBar { get; private set; }

    /// <summary><see cref="BattleOverview.GlobalShade"/>.</summary>
    public int GlobalShade { get; private set; }

    /// <summary><see cref="BattleOverview.Vision"/>: what the host had kept when it told the battle.</summary>
    public BattleMapVision Vision { get; private set; }

    /// <summary><see cref="BattleOverview.IgnoresAutoNightVision"/>.</summary>
    public bool IgnoresAutoNightVision { get; private set; }

    private BattleDarkPart[] _darkParts = [];
    private BattleDarkItem[] _darkItems = [];

    /// <summary>The black shapes of what the side has not discovered, over the model's own copy of them; one counts only while the side does not know the part (<see cref="SightAt"/>). Null for a model made without.</summary>
    public BattleDarkTerrain? DarkTerrain { get; private set; }

    private readonly Dictionary<int, BattleScriptUnitValues> _scriptUnits;
    private readonly Dictionary<int, BattleScriptItemValues> _scriptItems;
    private readonly Dictionary<int, BattleUnitMotion> _motions = [];
    private BattleScreenState _screen;

    /// <inheritdoc/>
    public long Revision { get; private set; }

    /// <inheritdoc/>
    public long MotionRevision { get; private set; }

    /// <summary>Goes up when the battle is told anew, by an event or a view, and not when only the screen changes: an answer of the host's is as old as this.</summary>
    public long EventRevision { get; private set; }

    /// <summary>What of the screen the scripts ask for, which the map's widget keeps.</summary>
    public BattleScreenState Screen
    {
        get => _screen;
        set
        {
            if (_screen with { AnimationFrame = 0 } != value with { AnimationFrame = 0 }) Revision++;
            _screen = value;
        }
    }

    // Every length that a mod's animation may have divides it.
    private const int AnimationFrameLimit = 64 * 3 * 3 * 5 * 5 * 7 * 7;

    /// <summary>SavedBattleGame::nextAnimFrame: the next step of the battle's animation, which the map and the inventory share.</summary>
    public void NextAnimationFrame() => Screen = _screen with { AnimationFrame = (_screen.AnimationFrame + 1) % AnimationFrameLimit };

    /// <inheritdoc/>
    public IReadOnlyList<int> ScriptBattleValues { get; private set; }

    int IBattleScriptScene.SelectedUnitId => Side == Viewer.Faction ? Screen.SelectedUnitId : AiUnit?.Id ?? -1;

    BattleScriptUnitValues? IBattleScriptScene.ScriptUnit(int unitId) => _scriptUnits.GetValueOrDefault(unitId);

    BattleScriptItemValues? IBattleScriptScene.ScriptItem(int itemId) => _scriptItems.GetValueOrDefault(itemId);

    BattleUnitView? IBattleScriptScene.Unit(int unitId) => _units.GetValueOrDefault(unitId);

    BattleTileSight IBattleScriptScene.SightAt(BattlePosition position) => Contains(position) ? _sight[IndexOf(position)] : default;

    int? IBattleScriptScene.UnitOn(BattlePosition position) => Contains(position) ? _standing[IndexOf(position)] : null;

    /// <summary>How a unit's animation stands; one that plays none is at rest.</summary>
    public BattleUnitMotion MotionOf(int unitId) => _motions.GetValueOrDefault(unitId, BattleUnitMotion.Rest);

    public void SetMotion(int unitId, BattleUnitMotion motion)
    {
        if (motion == MotionOf(unitId)) return;
        if (motion == BattleUnitMotion.Rest) _motions.Remove(unitId);
        else _motions[unitId] = motion;
        MotionRevision++;
    }

    /// <summary>What the viewer's side knows of a tile, by its index.</summary>
    internal BattleTileSight SightAt(int index) => _sight[index];

    /// <summary>Goes up when a tile's view, what the side knows of it or the black shapes change, so that the drawing looks for changes only then.</summary>
    internal int TerrainRevision { get; private set; }

    /// <summary>Goes up when the black shapes change.</summary>
    internal int DarkRevision { get; private set; }

    internal int TileCount => _tiles.Length;

    /// <summary>What the viewer was told of a tile, by its index (level, row, column); null for nothing.</summary>
    internal BattleTileView? TileAt(int index) => _tiles[index];

    /// <summary>The unit that stands on a tile, by its index, also on one without a view: a step tells where the unit is before the side's sight tells the tile.</summary>
    internal int? UnitAt(int index) => _standing[index];

    /// <summary>The units without an allocation for the loop.</summary>
    internal Dictionary<int, BattleUnitView>.ValueCollection UnitViews => _units.Values;

    /// <summary>The units the viewer sees and its own, by ID; one that is out has no position but where its body is (<see cref="BattleUnitView.Whereabouts"/>).</summary>
    public IReadOnlyDictionary<int, BattleUnitView> Units => _units;

    /// <summary>The items the viewer is shown, by ID.</summary>
    public IReadOnlyDictionary<int, BattleItemView> Items => _items;

    /// <summary>The tile as the viewer sees it; null for one with nothing to show or outside the map.</summary>
    public BattleTileView? Tile(BattlePosition position) => Contains(position) ? Shown(IndexOf(position)) : null;

    /// <summary>
    /// Advances the model by an event as the host's filter gave it to the viewer. An event that changes nothing shown (a shot, a sound, a cost that <see cref="BattleUnitsChanged"/> tells) is none of
    /// its business; one about a unit or tile it does not hold is followed by the side's sight, which tells that whole.
    /// </summary>
    public void Apply(ICampaignEvent raised)
    {
        Revision++;
        EventRevision++;
        switch (raised)
        {
            case BattleFirstTurnStarted:
                (Turn, Side) = (1, BattleFaction.Player);
                break;
            case BattleSideChanged change:
                (Turn, Side, AiUnitId) = (change.Turn, change.Side, null);
                break;
            case AiUnitSelected selected:
                (AiUnitId, AiPercent) = (selected.UnitId, selected.Progress);
                break;
            case PersonalLightToggled light:
                PersonalLight = light.On;
                break;
            case UnitStepped step:
                Move(step.UnitId, step.To);
                break;
            case UnitFell fall:
                Move(fall.UnitId, fall.To);
                break;
            case UnitHit { Burn: > 0 } hit when _units.TryGetValue(hit.UnitId, out var struck) && !struck.IsOut:
                SetMotion(hit.UnitId, MotionOf(hit.UnitId) with { Burn = hit.Burn });
                break;
            case UnitRevived revived:
                Move(revived.UnitId, revived.Position);
                break;
            case BattleUnitsChanged units:
                // Where a unit stands is told by what it does, so a change keeps the place; a unit that is out leaves the map.
                foreach (var now in units.Units)
                {
                    // Its collapse is over.
                    if (now.IsOut) SetMotion(now.Id, BattleUnitMotion.Rest);
                    if (_units.TryGetValue(now.Id, out var was)) Place(was, now with { Position = now.IsOut ? null : was.Position, Whereabouts = now.IsOut ? now.Whereabouts : was.Position });
                }
                break;
            case TilePartChanged part when Held(part.Position) is { } tile:
                Put(tile with { Parts = PartsWith(tile.Parts, part.Part, part.Now) });
                break;
            // A swinging door that opened is another part, which its own event tells.
            case TileDoorChanged { Swinging: false } door when Held(door.Position) is { } tile:
                foreach (var part in tile.Parts)
                    if (part.Part == door.Part && part.Open != door.Open)
                    {
                        Put(tile with { Parts = PartsWith(tile.Parts, door.Part, part with { Open = door.Open }) });
                        break;
                    }
                break;
            case TileSmokeChanged smoke when Held(smoke.Position) is { } tile:
                Put(tile with { Smoke = smoke.Smoke, Fire = smoke.Fire });
                break;
            case TileItemsChanged items when Held(items.Position) is { } tile:
                Put(tile with { Items = items.Items });
                break;
            case BattleDarkTerrainChanged dark when DarkTerrain is not null:
                foreach (var tile in dark.Tiles)
                {
                    if (!Contains(tile.Position)) continue;
                    var index = IndexOf(tile.Position);
                    (_darkParts[index * PartCount], _darkParts[index * PartCount + 1], _darkParts[index * PartCount + 2], _darkParts[index * PartCount + 3]) =
                        (tile.Floor, tile.WestWall, tile.NorthWall, tile.ObjectPart);
                    _darkItems[index] = tile.Item;
                    DarkRevision++;
                }
                TerrainRevision++;
                break;
            case BattleScriptValuesChanged values:
                if (values.Battle is { } battle) ScriptBattleValues = battle;
                foreach (var id in values.HiddenUnitIds) _scriptUnits.Remove(id);
                foreach (var id in values.HiddenItemIds) _scriptItems.Remove(id);
                foreach (var unit in values.Units) _scriptUnits[unit.UnitId] = unit;
                foreach (var item in values.Items) _scriptItems[item.ItemId] = item;
                break;
            case BattleItemsChanged items:
                foreach (var id in items.HiddenItemIds) _items.Remove(id);
                foreach (var item in items.Items) _items[item.ItemId] = item;
                break;
            case BattleSightChanged sight:
                foreach (var id in sight.HiddenUnitIds)
                    if (_units.Remove(id, out var hidden))
                    {
                        Leave(hidden);
                        if (MotionOf(id) is { Motion: BattleMotion.Collapsing } or { Burn: > 0 }) SetMotion(id, BattleUnitMotion.Rest);
                    }
                if (sight.AiUnitId is { } played) AiUnitId = played;
                foreach (var unit in sight.ShownUnits) Place(_units.GetValueOrDefault(unit.Id), unit);
                foreach (var tile in sight.Tiles)
                {
                    if (Contains(tile.Position)) _sight[IndexOf(tile.Position)] = tile.Sight;
                    Put(tile);
                }
                foreach (var bare in sight.BareTiles)
                {
                    if (!Contains(bare.Position)) continue;
                    var index = IndexOf(bare.Position);
                    _sight[index] = bare.Sight;
                    // One that became bare is still held.
                    if (_tiles[index] is { } held)
                        _tiles[index] = held with { FloorKnown = bare.Sight.FloorKnown, KnownWalls = bare.Sight.KnownWalls, Visible = bare.Sight.Visible, LastExplored = bare.Sight.LastExplored, Shade = bare.Sight.FloorKnown ? bare.Sight.Shade : held.Shade };
                    TerrainRevision++;
                }
                break;
        }
    }

    /// <summary>Goes on from <paramref name="next"/>, the model of the view after the events, and says what was not as it shows it: nothing, unless an event is missing.</summary>
    public BattleModelDifferences Take(BattlePresentationModel next)
    {
        ArgumentNullException.ThrowIfNull(next);
        var sameMap = (Viewer, Width, Length, Height) == (next.Viewer, next.Width, next.Length, next.Height);
        // Without the black shapes a model has not the sight of the tiles without a view.
        var comparesSight = DarkTerrain is not null && next.DarkTerrain is not null;
        var tiles = new List<BattlePosition>();
        for (var index = 0; sameMap && index < _tiles.Length; index++)
            if (Shown(index) != next.Shown(index) || comparesSight && (_sight[index] != next._sight[index] || !SameDark(next, index))) tiles.Add(new(index % Width, index / Width % Length, index / Width / Length));
        var differences = new BattleModelDifferences(tiles, [.. Different(_units, next._units).Union(Different(_scriptUnits, next._scriptUnits))], [.. Different(_items, next._items).Union(Different(_scriptItems, next._scriptItems))],
            !sameMap || !ScriptBattleValues.SequenceEqual(next.ScriptBattleValues) || (Turn, Side, Depth, MapBackgroundColor, EnviroEffectsId, PersonalLight) != (next.Turn, next.Side, next.Depth, next.MapBackgroundColor, next.EnviroEffectsId, next.PersonalLight));

        (Viewer, Width, Length, Height) = (next.Viewer, next.Width, next.Length, next.Height);
        (Turn, Side, Depth, MapBackgroundColor, EnviroEffectsId, PersonalLight) = (next.Turn, next.Side, next.Depth, next.MapBackgroundColor, next.EnviroEffectsId, next.PersonalLight);
        (TurnLimit, ManaBar) = (next.TurnLimit, next.ManaBar);
        (GlobalShade, Vision, IgnoresAutoNightVision) = (next.GlobalShade, next.Vision, next.IgnoresAutoNightVision);
        _tiles = [.. next._tiles];
        _sight = [.. next._sight];
        _standing = [.. next._standing];
        TakeDark(next.DarkTerrain);
        TerrainRevision++;
        Revision++;
        EventRevision++;
        ScriptBattleValues = next.ScriptBattleValues;
        Copy(next._scriptUnits, _scriptUnits);
        Copy(next._scriptItems, _scriptItems);
        Copy(next._units, _units);
        Copy(next._items, _items);
        return differences;
    }

    private void TakeDark(BattleDarkTerrain? dark)
    {
        (_darkParts, _darkItems) = dark is null ? ([], []) : (dark.Parts.ToArray(), dark.Items.ToArray());
        DarkTerrain = dark is null ? null : dark with { Parts = _darkParts, Items = _darkItems };
        DarkRevision++;
    }

    /// <summary>Whether the shapes that count on a tile are the same.</summary>
    private bool SameDark(BattlePresentationModel next, int index)
    {
        var known = next._sight[index];
        for (var part = 0; part < PartCount; part++)
            if (!known.Knows((BattleTilePart)part) && _darkParts[index * PartCount + part] != next._darkParts[index * PartCount + part]) return false;
        return known.FloorKnown || _darkItems[index] == next._darkItems[index];
    }

    private static int[] Different<T>(Dictionary<int, T> had, Dictionary<int, T> has) where T : class =>
        [.. had.Keys.Union(has.Keys).Where(id => !Equals(had.GetValueOrDefault(id), has.GetValueOrDefault(id))).Order()];

    private static void Copy<T>(Dictionary<int, T> from, Dictionary<int, T> to)
    {
        to.Clear();
        foreach (var (id, value) in from) to.Add(id, value);
    }

    private bool Contains(BattlePosition at) => at.X >= 0 && at.X < Width && at.Y >= 0 && at.Y < Length && at.Z >= 0 && at.Z < Height;

    private int IndexOf(BattlePosition at) => (at.Z * Length + at.Y) * Width + at.X;

    private BattleTileView? Held(BattlePosition at) => Contains(at) ? _tiles[IndexOf(at)] : null;

    /// <summary>The tile as the next view has it: one with nothing to show is none.</summary>
    private BattleTileView? Shown(int index) => _tiles[index] is { } tile && !(tile.UnitId is null && tile.IsBare) ? tile : null;

    /// <summary>The parts in their order, with one of them replaced or taken away.</summary>
    private static BattleTilePartView[] PartsWith(IReadOnlyList<BattleTilePartView> parts, BattleTilePart changed, BattleTilePartView? now)
    {
        var result = new List<BattleTilePartView>(PartCount);
        foreach (var part in parts)
            if (part.Part != changed) result.Add(part);
        if (now is { } added) result.Insert(result.Count(part => part.Part < changed), added);
        return [.. result];
    }

    /// <summary>Sets a tile, with the unit that the model has on it.</summary>
    private void Put(BattleTileView tile)
    {
        if (!Contains(tile.Position)) return;
        var index = IndexOf(tile.Position);
        var unit = _standing[index];
        _tiles[index] = tile.UnitId == unit ? tile : tile with { UnitId = unit };
        TerrainRevision++;
    }

    /// <summary>How a unit looks while its animation plays, where it stands. Whoever plays it puts back what the host told, as the host tells only what has changed since.</summary>
    internal void Pose(int id, int direction, int turretDirection, bool floating, bool kneeled)
    {
        if (!_units.TryGetValue(id, out var unit) || (unit.Direction, unit.TurretDirection, unit.Floating, unit.Kneeled) == (direction, turretDirection, floating, kneeled)) return;
        _units[id] = unit with { Direction = direction, TurretDirection = turretDirection, Floating = floating, Kneeled = kneeled };
        Revision++;
    }

    /// <summary>What a unit is shown to hold while its throw flies, before the host's own word that the item has left the hand.</summary>
    internal void Hold(int id, BattleHeldItemView? right, BattleHeldItemView? left)
    {
        if (!_units.TryGetValue(id, out var unit) || (unit.RightHand, unit.LeftHand) == (right, left)) return;
        _units[id] = unit with { RightHand = right, LeftHand = left };
        Revision++;
    }

    private void Move(int id, BattlePosition to)
    {
        if (_units.TryGetValue(id, out var unit)) Place(unit, unit with { Position = to, Whereabouts = to });
    }

    /// <summary>Replaces a unit and puts it where it stands now.</summary>
    private void Place(BattleUnitView? was, BattleUnitView now)
    {
        _units[now.Id] = now;
        if (was is not null && was.Position == now.Position && was.Look?.Size == now.Look?.Size) return;
        if (was is not null) Leave(was);
        foreach (var at in Under(now))
        {
            _standing[IndexOf(at)] = now.Id;
            if (Held(at) is { } tile) Put(tile);
        }
    }

    private void Leave(BattleUnitView unit)
    {
        foreach (var at in Under(unit))
        {
            // Another unit may have come there since.
            if (_standing[IndexOf(at)] != unit.Id) continue;
            _standing[IndexOf(at)] = null;
            if (Held(at) is { } tile) Put(tile);
        }
    }

    /// <summary>The tiles a unit covers.</summary>
    private IEnumerable<BattlePosition> Under(BattleUnitView unit)
    {
        if (unit.Position is not { } position) yield break;
        var size = unit.Look?.Size ?? 1;
        for (var x = 0; x < size; x++)
            for (var y = 0; y < size; y++)
                if (position with { X = position.X + x, Y = position.Y + y } is var at && Contains(at)) yield return at;
    }
}
