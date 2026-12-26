using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleSideFollower;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// What the views and the client's model have for the drawing (ADR 0055, "Views", Phase 8 branch 3 S8). <see cref="BattleSideFollower"/> checks after each command that the model of either side,
/// advanced by the events alone, is what the side's view shows.
/// </summary>
public sealed class BattlePresentationTests
{
    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    private static BattleTileView? Tile(Arena arena, BattlePosition at, BattleFaction side = BattleFaction.Player) =>
        arena.Battle.LevelView(new BattleViewer(side), at.Z)!.Tiles.SingleOrDefault(tile => tile.Position == at);

    private static BattleUnitView? Unit(Arena arena, BattleUnit unit, BattleFaction side = BattleFaction.Player) =>
        arena.Battle.Overview(new BattleViewer(side)).Units.SingleOrDefault(view => view.Id == unit.Id);

    private static BattleItemView Item(Arena arena, BattleItem item, BattleFaction side = BattleFaction.Player) => arena.Battle.ItemViews(new BattleViewer(side)).Single(view => view.ItemId == item.Id);

    [Fact]
    public void AnObjectIsKnownWithItsFloorAndAUfoDoorShowsWhetherItIsOpen()
    {
        var arena = Shared(Flat());
        arena.Put(12, 9, 0, BattleTilePart.ObjectPart, LowWall);
        for (var x = 6; x < 15; x++) arena.Put(x, 12, 0, BattleTilePart.NorthWall, UfoDoorCost);
        arena.See();
        foreach (var side in new[] { BattleFaction.Player, BattleFaction.Hostile }) arena.Map.SetDiscovered(arena.Tile(10, 12), BattleTilePart.Floor, true, side);
        Assert.Equal([BattleTilePart.Floor, BattleTilePart.ObjectPart], Tile(arena, At(12, 9))!.Parts.Select(static part => part.Part));
        bool Open(BattleFaction side) => Tile(arena, At(10, 12), side)!.Parts.Single(static part => part.Part == BattleTilePart.NorthWall).Open;
        Assert.Equal((false, false), (Open(BattleFaction.Player), Open(BattleFaction.Hostile)));
        Follow(arena, new WalkUnit(arena.Soldier.Id, At(10, 12), IgnoreSpottedEnemies: true));
        Assert.Equal((true, true), (Open(BattleFaction.Player), Open(BattleFaction.Hostile)));
        Follow(arena, new WalkUnit(arena.Soldier.Id, At(10, 14), IgnoreSpottedEnemies: true));
        Assert.Contains(Follow(arena, new EndTurn(arena.Soldier.Id)), static raised => raised is TileDoorChanged { Open: false, Swinging: false });
        Assert.False(Open(BattleFaction.Player));

        arena.Map.SetDiscovered(arena.Tile(12, 9), BattleTilePart.Floor, false, BattleFaction.Player);
        Assert.DoesNotContain(Tile(arena, At(12, 9))?.Parts ?? [], static part => part.Part == BattleTilePart.ObjectPart);
    }

    /// <summary>The model that the follower keeps compares the shapes too, so each step also checks that they are what the view has.</summary>
    [Fact]
    public void TheBlackShapesOfWhatChangesOutOfSightChangeAtOnce()
    {
        var arena = Shared(Duel(clip: "floorSprite: 7"));
        arena.Put(12, 12, 0, BattleTilePart.WestWall, Wall);
        arena.Put(12, 13, 0, BattleTilePart.NorthWall, UfoDoorCost);
        foreach (var y in new[] { 12, 13 })
            foreach (var part in Enum.GetValues<BattleTilePart>()) arena.Map.RestoreDiscovered(arena.Tile(12, y), part, false);
        BattleDarkTerrainChanged[] Told(IReadOnlyList<ICampaignEvent> events) => [.. events.OfType<BattleDarkTerrainChanged>().Where(static dark => dark.Side == BattleFaction.Player)];

        var gone = Assert.Single(Assert.Single(Told(Follow(arena, battle => battle.Field.DestroyPart(arena.Tile(12, 12), BattleTilePart.WestWall, 0)))).Tiles);
        Assert.Equal((At(12, 12), BattleDarkPart.None), (gone.Position, gone.WestWall));
        Assert.NotEqual(BattleDarkPart.None, gone.Floor);

        var door = Assert.Single(Assert.Single(Told(Follow(arena, battle => battle.Field.OpenDoor(arena.Tile(12, 13), BattleTilePart.NorthWall)))).Tiles);
        Assert.Equal((At(12, 13), true), (door.Position, door.NorthWall.Open));

        // An item that comes to lie there, and that goes.
        var clip = new BattleItem(arena.Battle.TakeItemId(), "CLIP");
        Assert.Equal(new BattleDarkItem(7, 0), Assert.Single(Assert.Single(Told(Follow(arena, battle => battle.AddItemOnTile(clip, At(12, 12))))).Tiles).Item);
        Assert.Equal(BattleDarkItem.None, Assert.Single(Assert.Single(Told(Follow(arena, battle => battle.RemoveItem(clip)))).Tiles).Item);

        // Smoke has no shape, and what happens on a floor that is known has none.
        Assert.Empty(Told(Follow(arena, battle => battle.Field.AddSmoke(arena.Tile(12, 13), 5))));
        Assert.Empty(Told(Follow(arena, battle => battle.Field.DestroyPart(arena.Tile(11, 10), BattleTilePart.Floor, 0))));
    }

    [Fact]
    public void ATilesLevelIsToldWithThePartThatChangedIt()
    {
        var arena = Shared(Flat());
        arena.Put(12, 12, 0, BattleTilePart.ObjectPart, Crate);
        arena.Map.MapData(arena.Tile(12, 12), BattleTilePart.ObjectPart)!.TerrainLevel = -8;
        arena.See();
        Assert.Equal(-8, Tile(arena, At(12, 12))!.TerrainLevel);
        var events = Follow(arena, battle => battle.Field.DestroyPart(arena.Tile(12, 12), BattleTilePart.ObjectPart, 0));
        Assert.Equal(0, events.OfType<BattleSightChanged>().First(static sight => sight.Side == BattleFaction.Player).Tiles.Single(static tile => tile.Position == At(12, 12)).TerrainLevel);

        // A wall can be known without the floor. The level is told all the same, for the units that are seen there (ADR 0055); the black shapes give it too.
        arena.Put(12, 14, 0, BattleTilePart.WestWall, Wall);
        arena.Put(12, 14, 0, BattleTilePart.ObjectPart, Crate);
        arena.Map.MapData(arena.Tile(12, 14), BattleTilePart.ObjectPart)!.TerrainLevel = -8;
        arena.Map.SetDiscovered(arena.Tile(12, 14), BattleTilePart.Floor, false, BattleFaction.Player);
        arena.Map.SetDiscovered(arena.Tile(12, 14), BattleTilePart.WestWall, true, BattleFaction.Player);
        Assert.Equal((1, -8), Tile(arena, At(12, 14)) is { } hidden ? (hidden.Parts.Count, hidden.TerrainLevel) : default);
    }

    [Fact]
    public void ATileThatLosesItsLastPartToSmokeIsStillHeld()
    {
        var arena = Shared(Flat());
        var air = arena.Tile(12, 12, 1);
        arena.Put(12, 12, 1, BattleTilePart.ObjectPart, Crate);
        arena.Map.MapData(air, BattleTilePart.ObjectPart)!.DieMcd = 0;
        arena.Map.SetDiscovered(air, BattleTilePart.Floor, true, BattleFaction.Player);
        // The part's event leaves the tile with nothing to show and the smoke's comes after it; the side is not told the tile whole.
        var events = Follow(arena, battle =>
        {
            battle.Field.DestroyPart(air, BattleTilePart.ObjectPart, 0);
            battle.Field.SetSmoke(air, 5);
        });
        Assert.Equal([typeof(TilePartChanged), typeof(TileSmokeChanged)], events.Where(static raised => raised is TilePartChanged or TileSmokeChanged).Select(static raised => raised.GetType()));
        Assert.Equal((0, 5), Tile(arena, At(12, 12, 1)) is { } tile ? (tile.Parts.Count, tile.Smoke) : default);
    }

    [Fact]
    public void ATileIsVisibleWhileAUnitOfTheSideSeesItAndNoLonger()
    {
        var arena = Shared(Flat());
        Assert.Equal((true, 1), Tile(arena, At(14, 10)) is { } seen ? (seen.Visible, seen.LastExplored) : default);
        Follow(arena, new TurnUnit(arena.Soldier.Id, At(5, 10)));
        // X-COM's count of a tile stays above zero, which no fog of war reads.
        Assert.True(arena.Map.IsVisible(arena.Tile(14, 10)));
        Assert.Equal((false, 1), Tile(arena, At(14, 10)) is { } left ? (left.Visible, left.LastExplored) : default);
    }

    [Fact]
    public void SmokeStartsItsFramesByThePlaceAndTheSmokeAlone()
    {
        var tiles = Enumerable.Range(0, 400).Select(static index => new BattleTileView(At(index % 20, index / 20), [], 5, 0, [], null)).ToArray();
        var counts = tiles.GroupBy(static tile => tile.AnimationOffset).ToDictionary(static group => group.Key, static group => group.Count());
        Assert.Equal([0, 1, 2, 3], counts.Keys.Order());
        Assert.All(counts.Values, static count => Assert.InRange(count, 60, 140));
        // It is another one for about three of four tiles when the smoke or the fire changes, and nothing else moves it.
        Assert.InRange(tiles.Count(static tile => (tile with { Smoke = 4 }).AnimationOffset != tile.AnimationOffset), 240, 360);
        Assert.InRange(tiles.Count(static tile => (tile with { Fire = 1 }).AnimationOffset != tile.AnimationOffset), 240, 360);
        Assert.All(tiles, static tile => Assert.Equal(tile.AnimationOffset, (tile with { Shade = 9, UnitId = 4, Visible = true, LastExplored = 3 }).AnimationOffset));
    }

    [Fact]
    public void AUnitsPoseAndLookAreTheSameForWhoeverSeesItAndItsRankAndNightVisionItsSides()
    {
        var arena = Shared(Flat(soldierExtra: "    visibilityAtDark: 7\n"));
        var soldier = arena.Soldier;
        soldier.Rank = 2;
        soldier.Recolor.Add(new BattleRecolor(16, 3));
        var (own, other) = (Unit(arena, soldier)!, Unit(arena, soldier, BattleFaction.Hostile)!);
        Assert.Equal((2, 7), (own.Rank, own.DarkViewDistance));
        Assert.Equal((null, null, null), (other.Rank, other.DarkViewDistance, other.Values));
        Assert.Equal(own.Look, other.Look);
        Assert.Equal(new BattleUnitLook(soldier.ArmorId, 1, -1, soldier.Gender != 0, BattleFaction.Player, true, true, 22, 14, own.Look!.FloatHeight, [new BattleRecolorView(16, 3)]), own.Look);
        Assert.Equal((2, 2, false, false, false), (other.Direction, other.TurretDirection, other.Kneeled, other.Floating, other.LeftHandActive));

        // Each write is told to both sides, and one put back to neither.
        (Action Write, Func<BattleUnitView, bool> Shown)[] writes =
        [
            (() => soldier.Direction = 5, static view => view.Direction == 5),
            (() => soldier.DirectionTurret = 6, static view => view.TurretDirection == 6),
            (() => soldier.Kneeled = true, static view => view.Kneeled),
            (() => soldier.Floating = true, static view => view.Floating),
            (() => soldier.ActiveHand = "STR_LEFT_HAND", static view => view.LeftHandActive),
            (() => soldier.TurretType = 3, static view => view.Look!.TurretType == 3),
            (() => soldier.MovementType = 0, static view => !view.Look!.Flies && view.Look.OriginallyFlies),
            (() => soldier.OriginalFaction = BattleFaction.Neutral, static view => view.Look!.OriginalFaction == BattleFaction.Neutral),
        ];
        foreach (var (write, shown) in writes)
        {
            var told = Follow(arena, _ => write()).OfType<BattleUnitsChanged>().ToArray();
            Assert.Equal([BattleFaction.Player, BattleFaction.Hostile], told.Select(static raised => raised.Side).Order());
            Assert.All(told, raised => Assert.True(shown(Assert.Single(raised.Units))));
        }
        Assert.Empty(Follow(arena, _ =>
        {
            soldier.Direction = 1;
            soldier.Direction = 5;
        }));
    }

    [Fact]
    public void ACarriedBodyIsWhereItsCarrierIsForThoseWhoSeeTheCarrier()
    {
        var arena = Shared(Flat());
        var body = new BattleUnit(901, BattleFaction.Player, BattleController.Ai)
        {
            Stats = arena.Soldier.Stats,
            ArmorId = arena.Soldier.ArmorId,
            UnitType = arena.Soldier.UnitType,
            Health = 100,
            Status = BattleUnitStatus.Unconscious,
        };
        arena.Battle.AddUnit(body);
        var corpse = new BattleItem(arena.Battle.TakeItemId(), "CORPSE") { CorpseUnitId = body.Id, OwnerUnitId = arena.Soldier.Id, Slot = "STR_BACK_PACK" };
        arena.Battle.AddItem(corpse);
        Assert.Equal(At(10, 10), Unit(arena, body)!.Whereabouts);
        Follow(arena, new WalkUnit(arena.Soldier.Id, At(10, 12), IgnoreSpottedEnemies: true));
        Assert.Equal((At(10, 12), null), Unit(arena, body) is { } carried ? (carried.Whereabouts, carried.Position) : default);

        // Another carrier, which X-COM sees and then loses from sight.
        Follow(arena, _ => corpse.OwnerUnitId = arena.Alien.Id);
        Assert.Equal(arena.Alien.Position, Unit(arena, body)!.Whereabouts);
        Follow(arena, battle => battle.SetSpotted(arena.Alien, BattleFaction.Player, false));
        Assert.Null(Unit(arena, body)!.Whereabouts);
        Follow(arena, battle => battle.SetSpotted(arena.Alien, BattleFaction.Player, true));
        Assert.Equal(arena.Alien.Position, Unit(arena, body)!.Whereabouts);
    }

    private static string Images(params string[] marks) => marks.Length == 0 ? "" : "extraSprites:\n" + string.Concat(marks.Select(static mark => $"  - type: {mark}\n    singleImage: true\n    files: {{0: TERRAIN/TESTSET.MCD}}\n"));

    /// <summary>The alien lies unconscious on a floor that both sides know.</summary>
    private static (Arena Arena, BattleItem Body) Body(string images, string alienExtra = "", string environment = "")
    {
        var arena = Shared(Duel(alienExtra: alienExtra, global: images, more: rules => Replaced(rules, "- type: ENV_SUIT\n", "- type: ENV_SUIT\n    " + (environment.Length == 0 ? "mapBackgroundColor: 15" : environment) + "\n")));
        arena.Battle.EnviroEffectsId = "ENV_SUIT";
        arena.See();
        Follow(arena, battle =>
        {
            arena.Alien.StunLevel = 150;
            battle.CheckForCasualties(null, default);
            battle.RunStates();
        });
        return (arena, arena.Battle.Items.Single(item => item.CorpseUnitId == arena.Alien.Id));
    }

    [Fact]
    public void ABodyBearsTheFirstMarkThatIsSoAndHasAnImage()
    {
        var (arena, body) = Body(Images("FloorStunIndicator", "FloorShockIndicator", "FloorWoundIndicator", "FloorBurnIndicator"), "    recovery: {health: {flatOne: -5}}\n");
        BattleBodyMark Mark(BattleFaction side = BattleFaction.Player) => Item(arena, body, side).Mark;
        Assert.Equal((BattleBodyMark.Shocked, BattleBodyMark.Shocked), (Mark(), Mark(BattleFaction.Hostile)));
        Follow(arena, _ => arena.Alien.SetFatalWounds(BattleUnit.BodyPartTorso, 1));
        Assert.Equal(BattleBodyMark.Wounded, Mark());
        Follow(arena, _ => arena.Alien.Fire = 2);
        Assert.Equal(BattleBodyMark.Burning, Mark());
        Follow(arena, _ => arena.Alien.DisableIndicators = true);
        Assert.Equal(BattleBodyMark.None, Mark());
        Follow(arena, _ => (arena.Alien.DisableIndicators, arena.Alien.Status) = (false, BattleUnitStatus.Dead));
        Assert.Equal(BattleBodyMark.None, Mark());

        var (stunned, sleeper) = Body(Images("FloorStunIndicator"), "    recovery: {health: {flatOne: -5}}\n");
        Follow(stunned, _ => stunned.Alien.Fire = 2);
        Assert.Equal(BattleBodyMark.Stunned, Item(stunned, sleeper).Mark);
        // The plain games have no image, so a side is told nothing of the body's state.
        var (plain, unmarked) = Body("", "    recovery: {health: {flatOne: -5}}\n");
        Assert.Empty(Follow(plain, _ => plain.Alien.SetFatalWounds(BattleUnit.BodyPartTorso, 1)).OfType<BattleItemsChanged>());
        Assert.Equal(BattleBodyMark.None, Item(plain, unmarked).Mark);
    }

    /// <summary>The reference draws the mark of a body that lies on an undiscovered floor too, in black.</summary>
    [Fact]
    public void ABodyOnAnUnknownFloorHasTheBlackShapeOfItsMark()
    {
        var (arena, _) = Body(Images("FloorStunIndicator", "FloorBurnIndicator"));
        var place = arena.Battle.RestingPosition(arena.Alien)!.Value;
        var tile = arena.Map.TileIndex(place);
        BattleBodyMark Mark() => arena.Battle.DarkTerrain(BattleViewer.LocalPlayer).Items.Span[tile].Mark;
        Assert.Equal(BattleBodyMark.None, Mark());
        foreach (var part in Enum.GetValues<BattleTilePart>()) arena.Map.RestoreDiscovered(tile, part, false);
        Assert.Equal(BattleBodyMark.Stunned, Mark());
        BattleDarkTile Told(Action<BattleState> change) => Assert.Single(Assert.Single(Follow(arena, change).OfType<BattleDarkTerrainChanged>(), static dark => dark.Side == BattleFaction.Player).Tiles);
        var burning = Told(_ => arena.Alien.Fire = 2);
        Assert.Equal((place, BattleBodyMark.Burning), (burning.Position, burning.Item.Mark));
        Assert.Equal(BattleBodyMark.None, Told(_ => arena.Alien.DisableIndicators = true).Item.Mark);
    }

    /// <summary>The client starts the bubbles of a unit itself (<c>BattleUnit::breathe</c>), also a stranger's, whose morale it is not told.</summary>
    [Fact]
    public void WhoeverSeesAUnitThatBreathesBubblesKnowsHowLikelyItIs()
    {
        var arena = Shared(Duel(alienExtra: "    drawBubbles: true\n"));
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, true);
        arena.Alien.Morale = 100;
        Assert.Equal((5, null), (Unit(arena, arena.Alien)!.BreathChance, Unit(arena, arena.Soldier)!.BreathChance));
        Assert.Null(Unit(arena, arena.Alien)!.Values);
        var told = Follow(arena, _ => arena.Alien.Morale = 30).OfType<BattleUnitsChanged>().ToArray();
        Assert.Equal([75, 75], told.Select(static raised => Assert.Single(raised.Units).BreathChance));
        Assert.DoesNotContain(Follow(arena, _ => arena.Soldier.Morale = 30), static raised => raised is BattleUnitsChanged { Side: BattleFaction.Hostile });
    }

    [Fact]
    public void AnotherSideIsNotToldThatABodyBurnsButByItsMark()
    {
        var (arena, body) = Body("");
        Assert.True(Unit(arena, arena.Alien)!.IsOut);
        var events = Follow(arena, _ => arena.Alien.Fire = 3);
        Assert.DoesNotContain(events, static raised => raised is BattleUnitsChanged { Side: BattleFaction.Player });
        Assert.Equal((0, 3), (Unit(arena, arena.Alien)!.Fire, Unit(arena, arena.Alien, BattleFaction.Hostile)!.Fire));
        Assert.Equal(BattleBodyMark.None, Item(arena, body).Mark);

        // It stands again in flames, which are drawn, and falls with them.
        Follow(arena, battle =>
        {
            arena.Alien.StunLevel = 0;
            battle.ReviveUnconsciousUnits(noTU: true);
        });
        Assert.Equal((false, 3), Unit(arena, arena.Alien) is { } awake ? (awake.IsOut, awake.Fire) : default);
        Follow(arena, battle =>
        {
            arena.Alien.StunLevel = 150;
            battle.CheckForCasualties(null, default);
            battle.RunStates();
        });
        Assert.Equal((true, 0), Unit(arena, arena.Alien) is { } fallen ? (fallen.IsOut, fallen.Fire) : default);

        // A body that catches fire has no flames to tell of.
        arena.Alien.Fire = 0;
        events = Follow(arena, battle =>
        {
            battle.Random = new ScriptedDraws(5);
            battle.DamageUnit(arena.Alien, new BattlePosition(0, 0, 0), 10, Plain with { ResistType = 2, FireThreshold = 0 }, default);
        });
        Assert.Equal(5, arena.Alien.Fire);
        Assert.DoesNotContain(events, static raised => raised is UnitIgnited);
    }

    [Fact]
    public void AnEnvironmentsOwnShockImageTakesThePlaceOfTheModsAndNoImageLeavesNone()
    {
        const string Loses = "    recovery: {health: {flatOne: -5}}\n";
        var (own, body) = Body(Images("EnvShock", "FloorBurnIndicator"), Loses, "mapShockIndicator: EnvShock");
        Assert.Equal(BattleBodyMark.Shocked, Item(own, body).Mark);
        // The client finds the image in its own content, by the rule that the overview names.
        Assert.Equal("ENV_SUIT", own.Battle.Overview(BattleViewer.LocalPlayer).EnviroEffectsId);
        Assert.Equal("EnvShock", own.Battle.Rules!.Battle.EnviroShockMarks["ENV_SUIT"]);
        // Map::Map asks for any of the mod's four images before it takes the environment's, so that alone is never drawn.
        var (alone, bare) = Body(Images("EnvShock"), Loses, "mapShockIndicator: EnvShock");
        Assert.Equal(BattleBodyMark.None, Item(alone, bare).Mark);
        var (missing, other) = Body(Images("FloorShockIndicator", "FloorStunIndicator"), Loses, "mapShockIndicator: NoSuchImage");
        Assert.Equal(BattleBodyMark.Stunned, Item(missing, other).Mark);
        Assert.Null(missing.Battle.Rules!.Battle.EnviroShockMarks["ENV_SUIT"]);
    }

    [Fact]
    public void ThePersonalLightIsXcomsAlone()
    {
        var arena = Night();
        bool? Light(BattleFaction side) => arena.Battle.Overview(new BattleViewer(side)).PersonalLight;
        Assert.Equal((true, null), (Light(BattleFaction.Player), Light(BattleFaction.Hostile)));
        var events = Follow(arena, static battle => battle.TogglePersonalLighting());
        Assert.Equal(new PersonalLightToggled(false), events[0]);
        Assert.Equal((false, null), (Light(BattleFaction.Player), Light(BattleFaction.Hostile)));
        var host = ((ICampaignQueryProvider)arena.Campaign).GetQuery<IBattleHostQueries>()!;
        Assert.DoesNotContain(host.FilterEvents(events, static () => new BattleViewer(BattleFaction.Hostile)), static raised => raised is PersonalLightToggled);
        Assert.DoesNotContain(host.FilterEvents(events, static () => null), static raised => raised is PersonalLightToggled);
    }

    [Fact]
    public void TheModelIsMadeFromThePlayersQueriesAndGoesOnFromTheViewWhenAnEventIsMissing()
    {
        var arena = Shared(Flat());
        var queries = BattlePlayerQueries.ForViewer(arena.Campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer);
        var model = BattlePresentationModel.From(queries)!;
        Assert.Equal((30, 30, 1, BattleFaction.Player, arena.Soldier.Id), (model.Width, model.Length, model.Turn, model.Side, model.Tile(At(10, 10))!.UnitId));
        Assert.Null(model.Tile(At(-1, 0)));
        Assert.Null(BattlePresentationModel.From(BattlePlayerQueries.ForViewer(arena.Campaign.GetQuery<IBattleHostQueries>()!, static () => null)));
        Assert.True(model.Take(BattlePresentationModel.From(queries)!).IsEmpty);

        // Events of the walk that the model never got.
        Events(arena.Campaign.Execute(new WalkUnit(arena.Soldier.Id, At(10, 11), IgnoreSpottedEnemies: true)));
        arena.Battle.Turn = 2;
        var next = BattlePresentationModel.From(queries)!;
        var missing = model.Take(next);
        Assert.Contains(arena.Soldier.Id, missing.Units);
        Assert.Superset(new HashSet<BattlePosition> { At(10, 10), At(10, 11) }, missing.Tiles.ToHashSet());
        Assert.True(missing.Battle);
        Assert.Equal((2, arena.Soldier.Id, null), (model.Turn, model.Tile(At(10, 11))!.UnitId, model.Tile(At(10, 10))!.UnitId));
        var same = BattlePresentationModel.From(queries)!;
        Assert.True(model.Take(same).IsEmpty);
        // What the model took is its own: it goes on by events, and the other stays as it was.
        model.Apply(new UnitStepped(arena.Soldier.Id, At(10, 11), At(10, 12), 4, 4, 2));
        Assert.Equal((null, arena.Soldier.Id), (model.Tile(At(10, 11))!.UnitId, model.Tile(At(10, 12))!.UnitId));
        Assert.Equal(arena.Soldier.Id, same.Tile(At(10, 11))!.UnitId);
        // A unit that the viewer was never shown has no place in it.
        model.Apply(new UnitStepped(4711, At(13, 10), At(12, 10), 6, 4, 2));
        Assert.Null(model.Tile(At(12, 10))!.UnitId);
    }

    [Fact]
    public void TheModelKeepsThePartsInTheirOrderAndAUnitThatCameWhereAnotherLeaves()
    {
        var arena = Shared(Flat());
        var model = new BattleSideModel(arena.Battle, BattleFaction.Player).Model;
        foreach (var part in new[] { BattleTilePart.ObjectPart, BattleTilePart.NorthWall, BattleTilePart.WestWall }) model.Apply(new TilePartChanged(At(12, 12), part, new(part, "SET", 1)));
        Assert.Equal([BattleTilePart.Floor, BattleTilePart.WestWall, BattleTilePart.NorthWall, BattleTilePart.ObjectPart], model.Tile(At(12, 12))!.Parts.Select(static part => part.Part));

        var (soldier, alien) = (arena.Soldier.Id, arena.Alien.Id);
        model.Apply(new BattleSightChanged(BattleFaction.Player, [], [Unit(arena, arena.Alien, BattleFaction.Hostile)!], []));
        var place = model.Units[alien].Position!.Value;
        model.Apply(new UnitStepped(soldier, At(10, 10), place, 2, 4, 2));
        model.Apply(new UnitStepped(alien, place, place with { Y = place.Y + 1 }, 4, 4, 2));
        Assert.Equal((soldier, alien), (model.Tile(place)!.UnitId, model.Tile(place with { Y = place.Y + 1 })!.UnitId));
    }

    [Fact]
    public void ABigUnitStandsOnAllItsTilesInTheModel()
    {
        var arena = Shared(Flat(bigAlien: true));
        var model = new BattleSideModel(arena.Battle, BattleFaction.Hostile).Model;
        Assert.Equal(2, model.Units[arena.Alien.Id].Look!.Size);
        var to = arena.Alien.Position!.Value;
        model.Apply(new UnitStepped(arena.Alien.Id, to, to with { X = to.X - 1 }, 6, 4, 2));
        Assert.Equal([arena.Alien.Id, arena.Alien.Id, null], new[] { -1, 0, 1 }.Select(x => model.Tile(to with { X = to.X + x, Y = to.Y + 1 })!.UnitId));
    }
}
