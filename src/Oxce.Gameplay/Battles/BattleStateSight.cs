using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// What a side sees changed, as an event (ADR 0055, "The event list", Phase 8 branch 3 S3): while a command runs, <see cref="BattleField"/> notes the changed tiles of each side that a
/// player controls, and the battle compares the units each of them sees with those it was shown last.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>The units each watched side was shown last; null outside a command.</summary>
    private Dictionary<BattleFaction, HashSet<int>>? _shownUnits;

    /// <summary>A command of the runtime starts, whose events a client gets: the changes of the map and of what the players' sides see are told from here on.</summary>
    internal void WatchSight()
    {
        var sides = new SortedSet<BattleFaction>();
        foreach (var unit in _units)
        {
            if (unit.Controller.Kind == BattleControllerKind.Player) sides.Add(unit.Faction);
            // A unit another side holds comes back to its player within the command (its side's new turn).
            // (As PrepareNewTurn gives it back: an original's save names no controller.)
            if (unit.Faction != unit.OriginalFaction && (unit.HomeController ?? BattleUnitSnapshot.DefaultController(unit.OriginalFaction)).Kind == BattleControllerKind.Player) sides.Add(unit.OriginalFaction);
        }
        _shownUnits = sides.ToDictionary(static side => side, side => _units.Where(unit => IsShownTo(side, unit)).Select(static unit => unit.Id).ToHashSet());
        Field.Watch(sides);
        WatchItems(sides);
        WatchUnits(sides);
        WatchScriptValues(sides);
    }

    /// <summary>The command is over.</summary>
    internal void UnwatchSight()
    {
        _shownUnits = null;
        _itemWatch = null;
        _unitWatch = null;
        _scriptWatch = null;
        Field.Unwatch();
    }

    /// <summary>
    /// The one test of a unit a side sees, for the views and the events: its own units, and the others once spotted; for X-COM also one in an always visible armor
    /// (<see cref="BattleUnit.IsVisibleToPlayer"/>, <c>BattleUnit::getVisible</c>), which a battle without rules has none of.
    /// </summary>
    internal bool IsShownTo(BattleFaction side, BattleUnit unit) =>
        side == BattleFaction.Player && Rules is not null ? unit.IsVisibleToPlayer(Rules) : unit.Faction == side || unit.IsSpottedBy(side);

    void IBattleFieldOutput.SightChanged(BattleFaction side, IReadOnlyCollection<int> tiles, IReadOnlySet<int> known)
    {
        if (_shownUnits is null || !_shownUnits.TryGetValue(side, out var shown)) return;
        var appeared = new List<BattleUnitView>();
        var seen = new HashSet<int>();
        var changed = new SortedSet<int>(tiles);
        TakeBareStands(side, changed);
        foreach (var unit in _units)
        {
            if (!IsShownTo(side, unit)) continue;
            seen.Add(unit.Id);
            if (!shown.Contains(unit.Id)) appeared.Add(Told(side, unit));
        }
        int[] hidden = [.. shown.Where(id => !seen.Contains(id)).Order()];
        _shownUnits[side] = seen;
        var views = new List<BattleTileView>();
        var bare = new List<BattleBareTile>();
        var showsItems = false;
        if (changed.Count != 0)
        {
            var withItems = PlacesWithItems();
            foreach (var tile in changed)
                if (TileViewOf(side, tile, withItems) is { } view)
                {
                    views.Add(view);
                    showsItems |= view.Items.Count != 0;
                }
                else if (known.Contains(tile)) bare.Add(new BattleBareTile(Map.PositionOf(tile), SightOf(side, tile)));
        }
        if (views.Count != 0 || bare.Count != 0 || appeared.Count != 0 || hidden.Length != 0)
            Events.Add(new BattleSightChanged(side, views.AsReadOnly(), appeared.AsReadOnly(), hidden)
            {
                BareTiles = bare.AsReadOnly(),
                AiUnitId = _aiPlays && SelectedUnitId is { } selected && appeared.Exists(unit => unit.Id == selected) ? selected : null,
            });
        TellItemValues(side, showsItems);
        TellUnitValues(side, hidden, appeared.Count != 0);
        TellScriptValues(side, showsItems || hidden.Length + appeared.Count != 0);
    }

    /// <summary>The unit changes sides with what it sees: its old side stops seeing its tiles and its new one sees them, which both are told.</summary>
    internal void ChangeFaction(BattleUnit unit, BattleFaction faction)
    {
        Field.NoteSightOf(unit, unit.Faction);
        Field.NoteSightOf(unit, faction);
        unit.Faction = faction;
        // What it carries is shown to its new side and no longer to its old one, and so are its values (the setter notes the unit).
        _changes.NoteItem();
    }

    /// <summary>The unit as a side that sees it is shown it.</summary>
    private BattleUnitView ViewOf(BattleFaction side, BattleUnit unit, IReadOnlyDictionary<int, HeldPair> hands) => new(unit.Id, unit.Faction, unit.Position)
    {
        // No flames are drawn on a unit that is out (UnitSprite::draw): only its body's mark tells another side that it burns.
        Fire = unit.IsOut && unit.Faction != side ? 0 : unit.Fire,
        RightHand = hands.GetValueOrDefault(unit.Id).Right,
        LeftHand = hands.GetValueOrDefault(unit.Id).Left,
        Values = unit.Faction != side ? null : new BattleUnitValues(unit.TimeUnits, unit.Energy, unit.Health, unit.StunLevel, unit.Morale, unit.Mana,
            Array.AsReadOnly([.. unit.FatalWounds]), Array.AsReadOnly([.. unit.CurrentArmor])),
        ControllerSlot = SlotOf(unit),
        IsOut = unit.IsOut,
        Whereabouts = unit.Position ?? RestingPosition(unit) ?? CarrierPosition(unit, side),
        Look = LookOf(unit),
        Direction = unit.Direction,
        TurretDirection = unit.DirectionTurret,
        Kneeled = unit.Kneeled,
        Floating = unit.Floating,
        LeftHandActive = unit.ActiveHand == LeftHand,
        Rank = unit.Faction == side ? unit.Rank : null,
        DarkViewDistance = unit.Faction == side ? unit.Vision.MaxViewDistanceAtDark : null,
        BreathChance = BreathChanceOf(unit),
    };

    /// <summary><see cref="BattleUnitView.BreathChance"/>, after <c>BattleUnit::breathe</c>.</summary>
    private int? BreathChanceOf(BattleUnit unit)
    {
        if (Rules is not { } rules) return null;
        unit.EnsureBound(rules);
        return unit.Armor?.Script.DrawBubbles == true ? 105 - unit.Morale : null;
    }

    /// <summary>The unit's look, null for one without rules, as a view is no place to fail at.</summary>
    private BattleUnitLook? LookOf(BattleUnit unit)
    {
        if (Rules is not { } rules) return null;
        unit.EnsureBound(rules);
        if (OwnHeights(rules, unit) is null) return null;
        var heights = HeightsOf(rules, unit);
        return new BattleUnitLook(unit.ArmorId, unit.ArmorSize, unit.TurretType, unit.Gender != 0, unit.OriginalFaction, unit.MovementType == MovementTypeFly, unit.OriginalMovementType == MovementTypeFly,
            heights.Stand, heights.Kneel, heights.Floating, Array.AsReadOnly([.. unit.Recolor.Select(static pair => new BattleRecolorView(pair.Group, pair.Color))]));
    }

    /// <summary>The tiles that items lie on.</summary>
    private HashSet<BattlePosition> PlacesWithItems()
    {
        var places = new HashSet<BattlePosition>();
        foreach (var item in _items)
            if (LiesAt(item) is { } at) places.Add(at);
        return places;
    }

    /// <summary>
    /// A tile as a side sees it, null when it has nothing to show. Tile parts show where the side has discovered them (the reference's flags for X-COM, the port's for the other sides,
    /// which also see the tiles they have explored); items, smoke and fire only on a tile whose floor shows; a unit only when the side sees it.
    /// </summary>
    private BattleTileView? TileViewOf(BattleFaction side, int tile, HashSet<BattlePosition> withItems)
    {
        var position = Map.PositionOf(tile);
        var parts = new List<BattleTilePartView>();
        for (var part = BattleTilePart.Floor; part <= BattleTilePart.ObjectPart; part++)
        {
            if (!Field.Knows(side, tile, part)) continue;
            if (Map.Part(tile, part) is { Id: >= 0, Set: >= 0 }) parts.Add(Field.PartView(tile, part));
        }
        var floorShown = Field.Knows(side, tile, BattleTilePart.Floor);
        BattleTileItemView[] items = floorShown && withItems.Contains(position)
            ? [.. TileItemViews([.. ItemsOnTile(position)])] : [];
        int? standing = Map.UnitAt(tile) is { } unitId && UnitById(unitId) is { } unit && !unit.IsOut && IsShownTo(side, unit) ? unitId : null;
        var smoke = floorShown ? Map.Smoke(tile) : 0;
        var fire = floorShown ? Map.Fire(tile) : 0;
        if (parts.Count == 0 && items.Length == 0 && standing is null && smoke == 0 && fire == 0) return null;
        var sight = SightOf(side, tile);
        return new BattleTileView(position, parts, smoke, fire, items, standing, Map.Shade(tile), sight.Visible, sight.LastExplored, Map.TerrainLevel(tile))
        {
            FloorKnown = sight.FloorKnown,
            KnownWalls = sight.KnownWalls,
        };
    }

    private BattleTileSight SightOf(BattleFaction side, int tile) => new(Field.Knows(side, tile, BattleTilePart.Floor), Field.SeesTile(side, tile), Field.LastExplored(tile, side),
        (Field.Knows(side, tile, BattleTilePart.WestWall) ? BattleKnownWalls.West : 0) | (Field.Knows(side, tile, BattleTilePart.NorthWall) ? BattleKnownWalls.North : 0), Field.Knows(side, tile, BattleTilePart.Floor) ? Map.Shade(tile) : 0);
}
