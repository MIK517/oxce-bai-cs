using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleAiBrutalAttackTests;
using static Oxce.CompatibilityTests.BattleAiBrutalTests;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleTestTerrain;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S24 (the audit's findings): what <c>brutalThink</c>'s movement chooses on the arena of <see cref="BattleAiBrutalTests"/>, by the reference's scores. A scenario where no peek is
/// possible (every tile looked at this turn) leaves the attack, the cover and the fallback; a soldier with no time units has no reach, so no tile is seen by it (great cover everywhere); a closed
/// door beside a tile changes which tile is great, good or okay cover.
/// </summary>
public sealed class BattleAiBrutalMoveScoreTests
{
    private static int Hostile => (int)BattleFaction.Hostile;

    /// <summary>A whole think of the alien; the soldier is known where it stands (or at the tile given) and nothing else is set.</summary>
    private static BattleAiAction Think(Arena arena, int x = 10, int y = 10)
    {
        arena.Soldier.TileLastSpottedBy[Hostile] = arena.Tile(x, y);
        var action = new BattleAiAction(arena.Alien, 3);
        arena.Battle.BrutalThink(arena.Alien, action);
        return action;
    }

    /// <summary>The soldier's time units (the reach reads the stat as well as the current value).</summary>
    private static void Soldier(Arena arena, int timeUnits)
    {
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = (short)timeUnits };
        arena.Soldier.TimeUnits = timeUnits;
    }

    /// <summary>Every tile looked at by the aliens' side this turn: no peek can see anything new.</summary>
    private static void Explored(Arena arena)
    {
        for (var tile = 0; tile < arena.Map.TileCount; tile++) arena.Map.SetLastExplored(tile, BattleFaction.Hostile, arena.Battle.Turn);
    }

    /// <summary>A haze across the map at the column: stops tile sight from the tiles it lies on, not walking nor a line of fire. The map's light cache (where the tile sight reads the blockage) is rebuilt.</summary>
    private static void HazeAt(Arena arena, int x)
    {
        for (var y = 0; y < arena.Map.Length; y++)
            for (var z = 0; z < arena.Map.Height; z++) arena.Put(x, y, z, BattleTilePart.ObjectPart, Haze);
        Relit(arena);
    }

    /// <summary>The map's light cache holds the blockage a tile line reads: a part put on a tile counts only once it is rebuilt.</summary>
    private static void Relit(Arena arena)
    {
        arena.Relight();
        arena.Battle.Field.ResetVisibilityCache();
    }

    private static IReadOnlyList<BattleReachableNode> Nodes(Arena arena) =>
        arena.Battle.AiPathfinder.FindReachableNodes(arena.Alien, new BattleActionCost(), true).Nodes;

    private static bool LineOfFire(Arena arena, BattlePosition from)
    {
        var sight = arena.Battle.Sight();
        return sight.CanTargetUnit(sight.OriginVoxel(arena.Alien, BattleActionType.None, arena.Soldier.RequiredPosition, BattleActionOrigin.Centre, from), arena.Tile(arena.Soldier.RequiredPosition.X, arena.Soldier.RequiredPosition.Y), out _, arena.Alien);
    }

    // ---- the search from the walk target (S24-H1) ----

    [Fact]
    public void AUnitWalksToTheCheapestTileFromWhichItCanFireAndTheSearchFromItsWalkTargetLeavesTheNodesAlone()
    {
        // The soldier at (10, 3) is behind a wall at x = 12 with a gap at its row: only the tiles on the row's line east of the gap see it.
        var arena = Build();
        Wall(arena, 12, 3);
        arena.Battle.SetTile(arena.Soldier, At(10, 3));
        See(arena);
        var nodes = Nodes(arena);
        // Remaining time units are the score: the cheapest tile (of the unit's own search) that the unit can pay with its snap shot to spare and that has a line of fire.
        var snap = BattleActionCost.For(arena.Rules, BattleActionType.SnapShot, arena.Alien, arena.Battle.InventoryOf(arena.Alien).First(static item => item.Slot == "STR_RIGHT_HAND")).Time;
        var best = nodes.Where(node => node.Cost.Time > 0 && node.Cost.Time <= arena.Alien.TimeUnits - snap && LineOfFire(arena, node.Position)).MinBy(static node => node.Cost.Time).Position;
        Assert.True(LineOfFire(arena, best));

        var action = Think(arena, 10, 3);
        Assert.Equal(BattleActionType.Walk, action.Type);
        Assert.Equal(best, action.Target);
        Assert.True(arena.Alien.Ai!.Classic!.AllowedToCheckAttack);
        Assert.Equal(BattleGeometry.DirectionTo(action.Target, arena.Soldier.RequiredPosition), action.FinalFacing);
        // The costs and links the think leaves are those of the unit's own search: the search from the walk target has its own nodes in the reference.
        var kept = arena.Alien.Ai.Classic.AllPathFindingNodes;
        var fresh = Nodes(arena);
        Assert.Equal(fresh.Count, kept.Count);
        for (var i = 0; i < fresh.Count; i++) Assert.Equal((fresh[i].Position, fresh[i].Cost, fresh[i].PreviousPosition), (kept[i].Position, kept[i].Cost, kept[i].PreviousPosition));
    }

    [Fact]
    public void AUnitThatKnowsTheEnemyButCannotSeeItPeeksFromAGapTileOnThePathToIt()
    {
        // The screen stops sight but not walking (x = 11) and the wall stops walking but not sight (x = 12): the only way to the soldier is the gap, and nothing can be attacked.
        var arena = Build();
        Wall(arena, 12, 3);
        for (var y = 0; y < arena.Map.Length; y++)
            if (y != 3)
                for (var z = 0; z < arena.Map.Height; z++) arena.Put(11, y, z, BattleTilePart.ObjectPart, Haze);
        var action = Think(arena);
        Assert.Equal(BattleActionType.Walk, action.Type);
        // The tiles at the gap (or past it) are the only ones from which the unit sees tiles nobody looked at this turn beyond the wall.
        Assert.Equal(3, action.Target.Y);
        Assert.InRange(action.Target.X, 10, 12);
        Assert.False(arena.Alien.Ai!.Classic!.AllowedToCheckAttack);
        Assert.False(arena.Alien.Ai.WantToEndTurn);
        Assert.NotEqual(-1, action.FinalFacing);
    }

    [Fact]
    public void AUnitThatIsOutAndOffTheMapDoesNotStopTheThink()
    {
        // S28: a unit of the battle that is out has no tile (a body carried off, a unit that fell out of the map): the reference reads its position and skips it
        // (`AIModule.cpp:3794`, in the loop that starts at 3792), as the think's scan of the other units must.
        var arena = Build();
        var gone = Extra(arena, 971, BattleFaction.Player, 3, 3);
        gone.Status = BattleUnitStatus.Dead;
        gone.Position = null;
        var action = Think(arena);
        Assert.NotEqual(BattleActionType.None, action.Type);
    }

    // ---- a link that leaves the list (S24-M2) ----

    [Fact]
    public void AWalkBackAlongALinkToATileThatIsNotInTheListStopsWhereItStands()
    {
        var arena = Build();
        var start = arena.Alien.RequiredPosition;
        var lost = At(20, 20);
        var outside = At(21, 20);
        // A node whose link goes to a tile no node holds (a flyer's step of a missile search, left on a walker's list).
        BattleReachableNode[] nodes =
        [
            new(start, new PathfindingCost(0, 0), null, -1),
            new(lost, new PathfindingCost(100, 50), outside, 0),
        ];
        Assert.Equal(lost, arena.Battle.FurthestToGoTowards(arena.Alien, lost, nodes));
        Assert.Equal(lost, arena.Battle.ClosestToGoTowards(arena.Alien, lost, nodes, start));
        Assert.True(arena.Battle.IsPathSafeForProxies(arena.Alien, lost, nodes));
    }

    // ---- cover (S24-M3, M4) ----

    [Fact]
    public void GreatCoverIsTheTileNearestTheEnemyThatNoReachOfItsSeesAndEndsTheTurn()
    {
        var arena = Build();
        Explored(arena);
        Soldier(arena, 0);
        var action = Think(arena);
        Assert.Equal(BattleActionType.Walk, action.Type);
        Assert.Equal(arena.Soldier.RequiredPosition, action.Target);
        Assert.False(arena.Alien.Ai!.Classic!.AllowedToCheckAttack);
        Assert.True(arena.Alien.Ai.WantToEndTurn);
    }

    [Fact]
    public void GreatCoverNextToADoorIsGoodCoverUnlessTheUnitIsInContactAndTheNextTileIsTheChoice()
    {
        // The tile of the enemy is dangerous (no cover there); the door beside the tile east of it (its west wall at x = 12) makes it good cover only, so the great cover is another tile.
        BattleAiAction Run(bool contact)
        {
            var arena = Build();
            Explored(arena);
            Soldier(arena, 0);
            arena.Map.SetDangerous(arena.Tile(10, 10), true);
            arena.Put(12, 10, 0, BattleTilePart.WestWall, SwingDoor);
            if (contact) arena.Alien.TurnsSinceSeenBy[(int)BattleFaction.Player] = 0;
            var action = Think(arena);
            Assert.Equal(!contact, arena.Alien.Ai!.WantToEndTurn);
            return action;
        }
        var away = Run(false);
        Assert.Equal(BattleActionType.Walk, away.Type);
        Assert.Equal(At(10, 9), away.Target);
        // In contact the door does not count: the east tile (the first of the nearest, as the nodes are scored) is great cover again, and the turn is not ended.
        Assert.Equal(At(11, 10), Run(true).Target);
    }

    [Fact]
    public void GoodCoverNextToADoorIsOnlyOkayCoverSoAnotherGoodTileWins()
    {
        // An enemy who can reach the whole field leaves good cover only (the tile farthest from its reach): (29, 8) here; a door beside it makes it okay cover.
        BattleAiAction Run(bool door)
        {
            var arena = Build();
            HazeAt(arena, 12);
            Explored(arena);
            if (door) arena.Put(29, 8, 0, BattleTilePart.NorthWall, SwingDoor);
            var action = Think(arena);
            Assert.True(arena.Alien.Ai!.WantToEndTurn);
            return action;
        }
        Assert.Equal(At(29, 8), Run(false).Target);
        Assert.Equal(At(29, 12), Run(true).Target);
    }

    [Fact]
    public void AUnitWithAShortRangeWeaponOnTilesTheEnemySeesHasNoValidCoverAndFallsBackToTheTileNearestTheEnemy()
    {
        BattleAiAction Run(string gun)
        {
            var arena = Build(gun: gun);
            Explored(arena);
            var action = Think(arena);
            Assert.True(arena.Alien.Ai!.WantToEndTurn);
            return action;
        }
        // The weapon reaches one tile and the enemy is farther: every tile the enemy's reach sees is no cover, so the fallback (the nearest tile by the walk from the enemy) ends the turn.
        Assert.Equal(At(11, 10), Run(Shots + "\nmaxRange: 1").Target);
        // With the reach of an ordinary weapon the unit takes the good cover far away.
        Assert.Equal(At(29, 8), Run(Shots).Target);
    }

    // ---- the special door case (S24-M6) and the choice (S24-M4) ----

    private static Arena DoorArena(int timeUnits)
    {
        // The door in the north wall of the enemy's tile: it is at a door and so are the two tiles next to it, so the unit may go to a door to open it.
        var arena = Build();
        Explored(arena);
        Soldier(arena, 0);
        arena.Alien.TimeUnits = timeUnits;
        arena.Put(10, 10, 0, BattleTilePart.NorthWall, SwingDoor);
        return arena;
    }

    [Fact]
    public void ATargetAtADoorIsWalkedToAndTheEightTimeUnitsOfEachTileAtTheDoorAddUpInTheTimeToAttackLater()
    {
        // The snap shot (12) and 8 for each of the two tiles at the door (the unit's later attack: 12 + 16), and the last step's 4, then the 20 to the first of them: 52 time units.
        var attack = DoorArena(52);
        var action = Think(attack);
        Assert.Equal(BattleActionType.Walk, action.Type);
        Assert.Equal(At(10, 10), action.Target);
        Assert.True(attack.Alien.Ai!.Classic!.AllowedToCheckAttack);
        Assert.False(attack.Alien.Ai.WantToEndTurn);
        // The attack is the better score but the way back is not paid: a great cover tile (the next to the door is only good cover) is chosen instead, and what the walk to break the line of sight cost is kept.
        var cover = DoorArena(51);
        var dismissed = Think(cover);
        Assert.Equal(At(11, 10), dismissed.Target);
        Assert.False(cover.Alien.Ai!.Classic!.AllowedToCheckAttack);
        Assert.True(cover.Alien.Ai.WantToEndTurn);
        Assert.Equal(4, cover.Alien.Ai.Classic.TimeUnitsToBreakLineOfSight);
        // An attack taken clears it.
        Assert.Equal(-1, attack.Alien.Ai.Classic.TimeUnitsToBreakLineOfSight);
        Assert.Equal(-1, attack.Alien.Ai.Classic.EnergyToBreakLineOfSight);
    }

    [Fact]
    public void AUnitAtTheDoorOfItsTargetTurnsInPlaceToItOrDoesNothingWhenItFacesIt()
    {
        BattleAiAction Run(int direction, out BattleUnit alien)
        {
            var arena = Build();
            Explored(arena);
            arena.Put(10, 10, 0, BattleTilePart.NorthWall, SwingDoor);
            arena.Battle.SetTile(arena.Alien, At(10, 9));
            arena.Alien.SetDirection(direction);
            alien = arena.Alien;
            return Think(arena);
        }
        var turn = Run(0, out _);
        Assert.Equal(BattleActionType.Turn, turn.Type);
        Assert.Equal(At(10, 10), turn.Target);
        var facing = Run(4, out var alien);
        Assert.Equal(BattleActionType.None, facing.Type);
        Assert.Equal(4, alien.Direction);
        Assert.True(alien.Ai!.Classic!.AllowedToCheckAttack);
    }

    // ---- the direct peek (S24-M4) ----

    [Fact]
    public void AUnitThatSeesItsEnemyFromOtherTilesPeeksFromTheCheapestOneWhileTilesAreUnexploredAndNotOnceTheyAreAllSeen()
    {
        var arena = Build();
        var nodes = Nodes(arena);
        // The soldier is known but not a valid target (not seen): every tile but the unit's own that sees it is a direct peek, scored by the time units left, so the cheapest wins (the first of them).
        var cheapest = nodes.Where(static node => node.Cost.Time > 0).MinBy(static node => node.Cost.Time).Position;
        var peek = Think(arena);
        Assert.Equal(BattleActionType.Walk, peek.Type);
        Assert.Equal(cheapest, peek.Target);
        Assert.False(arena.Alien.Ai!.WantToEndTurn);
        Assert.False(arena.Alien.Ai.Classic!.AllowedToCheckAttack);
        // Nothing new to see from there (the peek's tiles score nothing): the unit takes cover instead.
        var seen = Build();
        Explored(seen);
        Assert.NotEqual(cheapest, Think(seen).Target);
        Assert.True(seen.Alien.Ai!.WantToEndTurn);
    }

    // ---- the stay branch and a prime that cannot be paid (S24-M10) ----

    [Fact]
    public void AUnitThatCannotMoveRethinksWhenNoAttackWasCheckedAndCountsTheNumberDownWhenOneWas()
    {
        var arena = Build();
        Explored(arena);
        arena.Alien.TimeUnits = 0;
        arena.Soldier.TileLastSpottedBy[Hostile] = arena.Tile(10, 10);
        var scan = Open(arena, out var action, out _)!;
        arena.Battle.BrutalThinkMove(arena.Alien, action, scan);
        Assert.Equal(BattleActionType.Rethink, action.Type);
        Assert.Equal(3, action.Number);
        Assert.Equal(arena.Alien.RequiredPosition, action.Target);
        scan.CheckedAttack = true;
        var counted = new BattleAiAction(arena.Alien, 3);
        arena.Battle.BrutalThinkMove(arena.Alien, counted, scan);
        Assert.Equal(BattleActionType.None, counted.Type);
        Assert.Equal(2, counted.Number);
    }

    // ---- the scoring modifiers (S24-M9) ----

    [Fact]
    public void ATileThatIsDangerousIsNoCoverUnlessTheUnitsOwnTileIsDangerousToo()
    {
        BattleAiAction Run(bool ownTile, out Arena arena)
        {
            arena = Build();
            Explored(arena);
            Soldier(arena, 0);
            for (var x = 0; x < 30; x++)
                for (var y = 0; y < 30; y++) arena.Map.SetDangerous(arena.Tile(x, y), true);
            if (!ownTile) arena.Map.SetDangerous(arena.Tile(15, 10), false);
            return Think(arena);
        }
        // Every other tile dangerous: no cover and no fallback anywhere, the unit stays.
        var stays = Run(false, out var alone);
        Assert.Equal(BattleActionType.Rethink, stays.Type);
        Assert.Equal(alone.Alien.RequiredPosition, stays.Target);
        // Standing in the danger itself, a tile is a tenth as good: still the best one, the nearest to the enemy.
        var goes = Run(true, out _);
        Assert.Equal(BattleActionType.Walk, goes.Type);
        Assert.Equal(At(10, 10), goes.Target);
    }

    [Fact]
    public void ABodyOfItsOwnSideOnATileHalvesTheCoverThereAndARoofAboveATileAddsABonus()
    {
        var plain = Build();
        Explored(plain);
        Soldier(plain, 0);
        Assert.Equal(At(10, 10), Think(plain).Target);
        // The body of a unit of the alien's side lies on the best tile: the next best (the first of the nearest, east) wins.
        var body = Build();
        Explored(body);
        Soldier(body, 0);
        Lying(body, "GRENADE", primed: false, 10, 10).CorpseUnitId = body.Alien.Id;
        Assert.Equal(At(11, 10), Think(body).Target);
        // A roof over the tile east of the best one is worth a fifth more (at least, 100 + 20), more than the 4 time units the way costs.
        var roofed = Build();
        Explored(roofed);
        Soldier(roofed, 0);
        roofed.Put(11, 10, 1, BattleTilePart.Floor, Floor);
        Assert.Equal(At(11, 10), Think(roofed).Target);
    }

    [Fact]
    public void AllyCuddlingDividesTheCoverScoreByTheNearnessOfFriendsOnTheLevel()
    {
        var arena = Build();
        Explored(arena);
        Soldier(arena, 0);
        arena.Map.SetDangerous(arena.Tile(10, 10), true);
        var friend = Extra(arena, 90, BattleFaction.Hostile, 12, 10);
        var search = arena.Battle.AiPathfinder.FindReachableNodes(arena.Alien, new BattleActionCost(), true, At(10, 10)).Nodes;
        var cost = search.ToDictionary(static node => node.Position, static node => (int)node.Cost.Time);
        var nodes = Nodes(arena);
        var expected = At(15, 10);
        float best = 0;
        foreach (var node in nodes)
        {
            // The enemy's own tile is dangerous (no cover), and a friend's tile is taken.
            if (node.Cost.Time > arena.Alien.TimeUnits || node.Position == At(10, 10) || node.Position == friend.RequiredPosition || !cost.TryGetValue(node.Position, out var fromEnemy)) continue;
            float modifier = 1;
            var distance = MathF.Sqrt((node.Position.X - friend.RequiredPosition.X) * (node.Position.X - friend.RequiredPosition.X) + (node.Position.Y - friend.RequiredPosition.Y) * (node.Position.Y - friend.RequiredPosition.Y));
            if (distance < 5 && arena.Battle.QuickLineOfFire(arena.Alien, node.Position, friend)) modifier = (float)(modifier + (1 - distance * 0.2));
            var score = 100 / (float)(arena.Alien.TimeUnits + fromEnemy) / modifier;
            if (score > best)
            {
                best = score;
                expected = node.Position;
            }
        }
        Assert.NotEqual(At(10, 10), expected);
        Assert.Equal(expected, Think(arena).Target);
    }

    // ---- the performance option (S24-M8) ----

    [Fact]
    public void WithThePerformanceOptionACoverTileNeedsANodeOrCoverOfItsOwnSoTheFallbackTakesOver()
    {
        BattleAiBrutalMoveScoreTestsArena Run(bool option)
        {
            var arena = Build();
            Explored(arena);
            Soldier(arena, 0);
            arena.Map.SetDangerous(arena.Tile(10, 10), true);
            arena.Put(12, 10, 0, BattleTilePart.WestWall, SwingDoor);
            arena.Battle.Options = arena.Battle.Options with { Pathing = arena.Battle.Options.Pathing with { AiPerformanceOptimization = option } };
            return new(arena, Think(arena));
        }
        // The open field has no node and no cover: only the fallback is left (a tile east of the dangerous one, not the great cover of the other order).
        var off = Run(false);
        Assert.Equal(At(10, 9), off.Action.Target);
        var on = Run(true);
        Assert.Equal(At(11, 10), on.Action.Target);
        Assert.True(on.Arena.Alien.Ai!.WantToEndTurn);
    }

    private sealed record BattleAiBrutalMoveScoreTestsArena(Arena Arena, BattleAiAction Action);

    [Fact]
    public void WithThePerformanceOptionTheViewOfAPeekIsCutByTheMapAndTheNumberOfUnits()
    {
        var arena = Build();
        var alien = arena.Alien;
        // The view reaches 20 tiles: the tile at 20 east is new.
        Assert.Contains(arena.Tile(25, 10), arena.Battle.VisibleTilesFrom(alien, At(5, 10), 2));
        arena.Battle.Options = arena.Battle.Options with { Pathing = arena.Battle.Options.Pathing with { AiPerformanceOptimization = true } };
        Assert.Contains(arena.Tile(25, 10), arena.Battle.VisibleTilesFrom(alien, At(5, 10), 2));
        // 4 * 60 * 60 * 30 over the tiles of the map and the side's units: with more units than the map has hundreds of tiles the view is shortened (to 19 tiles for 250 units).
        var id = 100;
        for (var y = 20; y < 30 && id < 350; y++)
            for (var x = 0; x < 30 && id < 350; x++) Extra(arena, id++, BattleFaction.Hostile, x, y);
        var shortened = arena.Battle.VisibleTilesFrom(alien, At(5, 10), 2);
        Assert.DoesNotContain(arena.Tile(25, 10), shortened);
        Assert.Contains(arena.Tile(23, 10), shortened);
    }

    // ---- ValidateArcingShot from a tile (S24-M10) ----

    [Fact]
    public void AnArcingShotIsValidatedFromTheGivenTileAndNotFromTheUnitsOwn()
    {
        var arena = Build(grenade: "damageType: 2\npower: 60");
        Belt(arena, "GRENADE", primed: true);
        for (var y = 0; y < arena.Map.Length; y++)
            for (var z = 0; z < arena.Map.Height; z++) arena.Put(13, y, z, BattleTilePart.ObjectPart, SolidWall);
        var throwAction = arena.Battle.GrenadeThrowAction(arena.Alien, arena.Soldier.RequiredPosition)!;
        // From the unit's tile the wall in between stops the arc; from a tile beside the enemy it does not.
        Assert.False(arena.Battle.ValidateArcingShot(throwAction));
        Assert.True(arena.Battle.ValidateArcingShot(throwAction, At(12, 10)));
    }

    // ---- improveItemization (S24-M10) ----

    private static Func<string, string> Inventory()
    {
        const string Costs = "- id: STR_GROUND\n    type: 2\n";
        return static rules => Replaced(Replaced(rules, Costs, Costs + "    costs: {STR_BELT: 3}\n"), "    size: 1\n    allowInv: false\n", "    size: 1\n    allowInv: true\n");
    }

    [Fact]
    public void AUnitDropsItsWeaponForTwoTimeUnitsAndTakesABetterItemLyingUnderIt()
    {
        var arena = Build(gun: Shots + "\ncostSell: 10", grenade: "power: 60\ndamageType: 2\ncostSell: 500", more: Inventory());
        var gun = arena.Battle.InventoryOf(arena.Alien).First(static item => item.Slot == "STR_RIGHT_HAND");
        var grenade = Lying(arena, "GRENADE", primed: false, 15, 10);
        Assert.True(arena.Battle.ImproveItemization(arena.Alien, 10));
        Assert.Equal(BattleState.GroundSlot, gun.Slot);
        // 2 for the drop and 3 to move the grenade from the ground to the belt.
        Assert.Equal(55, arena.Alien.TimeUnits);
        Assert.NotEqual(BattleState.GroundSlot, grenade.Slot);
        // An item that is not better than the weapon in hand is left, and the weapon stays.
        var keeps = Build(gun: Shots + "\ncostSell: 10", grenade: "power: 60\ndamageType: 2\ncostSell: 5", more: Inventory());
        var kept = keeps.Battle.InventoryOf(keeps.Alien).First(static item => item.Slot == "STR_RIGHT_HAND");
        var worse = Lying(keeps, "GRENADE", primed: false, 15, 10);
        Assert.True(keeps.Battle.ImproveItemization(keeps.Alien, 10));
        Assert.Equal("STR_RIGHT_HAND", kept.Slot);
        Assert.Equal(57, keeps.Alien.TimeUnits);
        // (The grenade is taken by the second loop, which takes up every grenade and the ammunition of the weapon.)
        Assert.NotEqual(BattleState.GroundSlot, worse.Slot);
    }

    [Fact]
    public void AUnitTakesUpTheAmmunitionOfItsWeaponLyingUnderItAndLeavesOtherAmmunition()
    {
        var arena = Build(more: Inventory());
        var clip = Lying(arena, "CLIP", primed: false, 15, 10);
        Assert.True(arena.Battle.ImproveItemization(arena.Alien, 1000));
        Assert.NotEqual(BattleState.GroundSlot, clip.Slot);
        // Without a weapon that takes it, ammunition is not useful.
        var bare = Build(armed: false, more: Inventory());
        var left = Lying(bare, "CLIP", primed: false, 15, 10);
        Assert.False(bare.Battle.ImproveItemization(bare.Alien, 1000));
        Assert.Equal(BattleState.GroundSlot, left.Slot);
    }

    [Fact]
    public void AUnitThatWalksOutOfSightFacesTheWayItsPathToTheEnemyLeads()
    {
        // The good cover far away: the unit sees nobody there, so it faces along its path to the enemy: the first step west (or south-west) from the tile.
        var arena = Build();
        HazeAt(arena, 12);
        Explored(arena);
        var action = Think(arena);
        Assert.Equal(At(29, 8), action.Target);
        Assert.InRange(action.FinalFacing, 5, 6);
    }

    [Fact]
    public void AUnitThatCannotPayTheMoveToTheHandAndThePrimeSpendsNothingAndDoesNotPrime()
    {
        var arena = Build(grenade: "power: 60\ndamageType: 2");
        Explored(arena);
        Soldier(arena, 0);
        var grenade = Belt(arena, "GRENADE");
        arena.Alien.TimeUnits = 2;
        var action = Think(arena);
        Assert.False(grenade.FuseEnabled);
        Assert.Equal(2, arena.Alien.TimeUnits);
        Assert.Equal(3, action.Number);
        Assert.Equal(BattleActionType.Rethink, action.Type);
    }

    // ---- the scenarios the audit left open (S24-M3 to M10): the ground narrowed to the tiles a test wants, the reach maps and the node list set by hand ----

    /// <summary>Walls (they stop walking and lines of fire, not tile sight) every tile of the ground level that is not listed and has no unit on it: the unit can reach the listed tiles only.</summary>
    private static void Only(Arena arena, params (int X, int Y)[] open)
    {
        var keep = new HashSet<(int, int)>(open);
        foreach (var unit in arena.Battle.Units)
            for (var x = 0; x < unit.ArmorSize; x++)
                for (var y = 0; y < unit.ArmorSize; y++) keep.Add((unit.RequiredPosition.X + x, unit.RequiredPosition.Y + y));
        for (var x = 0; x < arena.Map.Width; x++)
            for (var y = 0; y < arena.Map.Length; y++)
                if (!keep.Contains((x, y))) arena.Put(x, y, 0, BattleTilePart.ObjectPart, SolidWall);
    }

    /// <summary>Whether a tile line between the two tiles is clear, asked afresh (the answers the think cached are dropped).</summary>
    private static bool Sees(Arena arena, BattlePosition from, BattlePosition to)
    {
        arena.Battle.Field.ResetVisibilityCache();
        return arena.Battle.Field.HasTileSight(arena.Alien, from, to);
    }

    /// <summary>A node of a hand-built list: the time units (and energy) to it and the node before it.</summary>
    private static BattleReachableNode Node(int x, int y, int time, BattlePosition? from, int z = 0) => new(At(x, y, z), new PathfindingCost((short)time, (short)time), from, -1);

    /// <summary>
    /// The opening and phase 1 of a think, then what a test sets by hand: the node list (the think's search otherwise) and where the enemy is known to be. The movement is not run.
    /// </summary>
    private static (BattleAiAction Action, BrutalThinkScan Scan) Prepared(Arena arena, IReadOnlyList<BattleReachableNode>? nodes = null, BattlePosition? known = null)
    {
        var at = known ?? At(10, 10);
        arena.Soldier.TileLastSpottedBy[Hostile] = arena.Map.TileIndex(at);
        var scan = Open(arena, out var action, out _)!;
        Assert.False(arena.Battle.BrutalThinkAttackFromHere(arena.Alien, action, scan));
        scan.UnitToWalkTo = arena.Soldier;
        arena.Soldier.TileLastSpottedBy[Hostile] = arena.Map.TileIndex(at);
        if (nodes is not null) arena.Alien.Ai!.Classic!.AllPathFindingNodes = nodes;
        return (action, scan);
    }

    /// <summary>The movement of the think with the scan edited first (a reach map, the contact).</summary>
    private static BattleAiAction Move(Arena arena, IReadOnlyList<BattleReachableNode>? nodes = null, Action<BrutalThinkScan>? edit = null, BattlePosition? known = null)
    {
        var (action, scan) = Prepared(arena, nodes, known);
        edit?.Invoke(scan);
        arena.Battle.BrutalThinkMove(arena.Alien, action, scan);
        return action;
    }

    private static void NoReach(BrutalThinkScan scan) => scan.EnemyReachable.Clear();

    private static void Performance(Arena arena, bool on) =>
        arena.Battle.Options = arena.Battle.Options with { Pathing = arena.Battle.Options.Pathing with { AiPerformanceOptimization = on } };

    // ---- discoverThreat, the tie-breaker and the pick-up bonus (S24-M3) ----

    [Fact]
    public void AUnitOfTwoByTwoTilesIsOnlyCoveredWhereNoTileOfItsBodySeesTheEnemysReach()
    {
        (Arena Arena, BattleAiAction Action) Run(bool large)
        {
            var arena = large
                ? Build(more: static rules => Replaced(rules, "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n", "  - type: ALIEN\n    armor: VEHICLE_ARMOR\n"))
                : Build();
            Explored(arena);
            Only(arena, [.. Enumerable.Range(13, 4).SelectMany(static x => new[] { (x, 10), (x, 11) })]);
            // The haze at (12, 10) stops the rays along row 10 (and those that cross it); the ones from the row below to the enemy's tile pass beside it.
            arena.Put(12, 10, 0, BattleTilePart.ObjectPart, Haze);
            Relit(arena);
            return (arena, Move(arena, edit: static scan =>
            {
                scan.EnemyReachable.Clear();
                scan.EnemyReachable[At(10, 10)] = 60;
            }));
        }

        var (small, walked) = Run(false);
        Assert.False(Sees(small, At(13, 10), At(10, 10)));
        Assert.True(Sees(small, At(13, 11), At(10, 10)));
        // A unit of one tile is hidden at (13, 10): nothing its tile sees reaches the enemy's tile, and the tile is the nearest to the way to the enemy.
        Assert.Equal(BattleActionType.Walk, walked.Type);
        Assert.Equal(At(13, 10), walked.Target);

        // The large unit holds (13, 10), (14, 10), (13, 11) and (14, 11) there: the last sees the enemy's tile, so the tile is no cover, and neither is (14, 10) (by (14, 11)). Only its own place has
        // all four tiles out of sight, so it stays (a great cover that ends the turn).
        var (large, stays) = Run(true);
        Assert.True(Sees(large, At(14, 11), At(10, 10)));
        foreach (var hidden in new[] { At(15, 10), At(16, 10), At(15, 11), At(16, 11) }) Assert.False(Sees(large, hidden, At(10, 10)));
        Assert.NotEqual(BattleActionType.Walk, stays.Type);
        Assert.Equal(At(15, 10), stays.Target);
        Assert.True(large.Alien.Ai!.WantToEndTurn);
    }

    [Fact]
    public void GoodCoverOfEqualThreatPrefersTheTileNearTheEnemyForAWeaponOutOfRangeAndTheFarTileForOneInRange()
    {
        BattlePosition Pick(string gun)
        {
            var arena = Build(gun: gun);
            Explored(arena);
            Only(arena, (14, 10), (15, 10), (16, 10));
            arena.Put(12, 10, 0, BattleTilePart.ObjectPart, Haze);
            Relit(arena);
            // The enemy reaches the unit's own tile: the tiles on either side of it are the same threat (20 over 1 + 1) and the unit's own is worse (20 over 0 + 1).
            var action = Move(arena, edit: static scan =>
            {
                scan.EnemyReachable.Clear();
                scan.EnemyReachable[At(15, 10)] = 20;
            });
            Assert.Equal(BattleActionType.Walk, action.Type);
            Assert.True(arena.Alien.Ai!.WantToEndTurn);
            return action.Target;
        }
        // The tie-breaker is 1 over the walk's length, added when the weapon is out of range (the nearer tile wins) and taken when it is in range (the farther tile wins).
        Assert.Equal(At(14, 10), Pick(Shots + "\nmaxRange: 1"));
        Assert.Equal(At(16, 10), Pick(Shots));
    }

    [Fact]
    public void ABetterItemLyingOnACoverTileAddsItsScoreOverTheWeaponInHandOnlyWhereNoEnemyReachSeesIt()
    {
        BattlePosition Pick(string sell, bool threat)
        {
            var gun = Shots + "\ncostSell: 10" + (threat ? "\nmaxRange: 1" : "");
            var arena = Build(gun: gun, grenade: "power: 60\ndamageType: 2\ncostSell: " + sell);
            Explored(arena);
            Only(arena, (14, 10), (15, 10), (16, 10));
            arena.Put(12, 10, 0, BattleTilePart.ObjectPart, Haze);
            Relit(arena);
            Lying(arena, "GRENADE", primed: false, 16, 10);
            var action = Move(arena, edit: scan =>
            {
                scan.EnemyReachable.Clear();
                if (threat) scan.EnemyReachable[At(15, 10)] = 20;
            });
            Assert.Equal(BattleActionType.Walk, action.Type);
            return action.Target;
        }
        // The great cover nearest the way to the enemy is (14, 10); a grenade worth 490 more than the gun at (16, 10) makes that the best.
        Assert.Equal(At(16, 10), Pick("500", false));
        Assert.Equal(At(14, 10), Pick("5", false));
        // Under an enemy's reach the same grenade adds nothing.
        Assert.Equal(At(14, 10), Pick("500", true));
    }

    // ---- okay cover and the prime that is wanted (S24-M4) ----

    /// <summary>
    /// The unit at (15, 10) and two tiles north of it behind a haze (the enemy at (10, 10) sees the first, not those): a door between the two northern tiles makes both next to a door.
    /// </summary>
    private static Arena HiddenNorth(string gun = Shots, string grenade = "")
    {
        var arena = Build(gun: gun, grenade: grenade);
        Explored(arena);
        Only(arena, (15, 10), (15, 9), (15, 8));
        // The enemy's lines to (15, 9) cross (13, 9) and (14, 9) and those to (15, 8) cross (12, 9) and (13, 9): a line leaving a haze is stopped (a wall beside it would let the line through
        // again, so (14, 9) is a haze too; the hazes are tiles the unit could walk to, and no cover: dangerous).
        foreach (var x in new[] { 12, 13, 14 })
        {
            arena.Put(x, 9, 0, BattleTilePart.ObjectPart, Haze);
            arena.Map.SetDangerous(arena.Tile(x, 9), true);
        }
        return arena;
    }

    [Fact]
    public void CoverNextToADoorWhereAnEnemyReachesIsOkayCoverAndEndsTheTurnWhenNothingBetterIsLeft()
    {
        var arena = HiddenNorth(Shots + "\nmaxRange: 1");
        arena.Put(15, 9, 0, BattleTilePart.NorthWall, SwingDoor);
        Relit(arena);
        // The gun reaches one tile, so every tile the enemy sees is no cover (the unit's own among them); the two behind the haze are, and both are next to the door and under a threat of 30.
        Assert.True(Sees(arena, At(10, 10), At(15, 10)));
        Assert.False(Sees(arena, At(10, 10), At(15, 9)));
        Assert.False(Sees(arena, At(10, 10), At(15, 8)));
        var action = Move(arena, edit: static scan =>
        {
            scan.EnemyReachable.Clear();
            scan.EnemyReachable[At(15, 9)] = 30;
            scan.EnemyReachable[At(15, 8)] = 30;
        });
        // Okay cover (the weapon is out of range, so the shorter walk gives the better tie-breaker): the nearer of them. The fallback would have been the unit's own tile.
        Assert.Equal(BattleActionType.Walk, action.Type);
        Assert.Equal(At(15, 9), action.Target);
        Assert.True(arena.Alien.Ai!.WantToEndTurn);
    }

    [Fact]
    public void GreatCoverDoesNotEndTheTurnOfAUnitThatWantsToPrimeAGrenade()
    {
        BattleAiAction Run(bool grenade, out Arena arena)
        {
            arena = HiddenNorth(grenade: "power: 60\ndamageType: 2");
            Relit(arena);
            if (grenade) Belt(arena, "GRENADE");
            // The enemy could reach only its own tile, which sees the unit's tile (no safe distance) and neither of the two behind the haze (great cover).
            return Move(arena, edit: static scan =>
            {
                scan.EnemyReachable.Clear();
                scan.EnemyReachable[At(10, 10)] = 4;
            });
        }
        var plain = Run(false, out var arena);
        Assert.False(Sees(arena, At(10, 10), At(15, 9)));
        Assert.Equal((BattleActionType.Walk, At(15, 9)), (plain.Type, plain.Target));
        Assert.True(arena.Alien.Ai!.WantToEndTurn);

        var priming = Run(true, out var holding);
        Assert.Equal((BattleActionType.Walk, At(15, 9)), (priming.Type, priming.Target));
        Assert.False(holding.Alien.Ai!.WantToEndTurn);
        Assert.DoesNotContain(holding.Battle.InventoryOf(holding.Alien), static item => item.FuseEnabled);
    }

    // ---- the peek that keeps time units (S24-M5) ----

    /// <summary>
    /// The turn is 10 and every tile is explored but a bait of weight 1 at (16, 14) and a prize of weight 6 at (8, 14); a haze column at x = 11 (rows 8 to 12) hides the prize from the row of the
    /// unit's tile; the unit faces north. The nodes are by hand: the unit's tile, (14, 10) (4 time units, sees the bait only), (14, 14) (20, sees both: the prize is the better view) and (17, 12)
    /// (30, on a haze: sees nothing).
    /// </summary>
    private static Arena PeekArena()
    {
        var arena = Build();
        arena.Alien.SetDirection(0);
        arena.Battle.Turn = 10;
        Explored(arena);
        arena.Map.SetLastExplored(arena.Tile(16, 14), BattleFaction.Hostile, 9);
        arena.Map.SetLastExplored(arena.Tile(8, 14), BattleFaction.Hostile, 4);
        for (var y = 8; y <= 12; y++) arena.Put(11, y, 0, BattleTilePart.ObjectPart, Haze);
        arena.Put(17, 12, 0, BattleTilePart.ObjectPart, Haze);
        Relit(arena);
        return arena;
    }

    private static IReadOnlyList<BattleReachableNode> PeekNodes() => [Node(15, 10, 0, null), Node(14, 10, 4, At(15, 10)), Node(14, 14, 20, At(15, 10)), Node(17, 12, 30, At(15, 10))];

    private static int BestView(Arena arena, BattlePosition position) =>
        Enumerable.Range(0, 8).Max(direction => arena.Battle.ScoreVisibleTiles(arena.Alien, arena.Battle.VisibleTilesFrom(arena.Alien, position, direction)));

    [Fact]
    public void ThePeekThatKeepsTimeUnitsIsTheBestByTheNormalizedTilesTimesTheNormalizedTimeUnitsLeftAndFacesWhereItLooks()
    {
        var far = At(14, 14);
        BattleAiAction Run(int? friend, out Arena arena)
        {
            arena = PeekArena();
            if (friend is { } extra) friend = arena.Battle.ReachableBy(arena.Alien, arena.Alien, out _, false, true)[far] + extra;
            return Move(arena, PeekNodes(), scan =>
            {
                scan.EnemyReachable.Clear();
                if (friend is { } value) scan.BestFriendReachable[far] = value;
            });
        }
        var peek = Run(null, out var arena);
        // What each tile shows (the best of the eight views): the cheap tile sees the bait (1; doubled by the path it sees, 2 at most), the far one the prize (6), the hazed one nothing.
        Assert.Equal(1, BestView(arena, At(14, 10)));
        Assert.Equal(6, BestView(arena, far));
        Assert.Equal(0, BestView(arena, At(17, 12)));
        // The scores: the tiles seen over the greatest (6, with 0 for the unit's own tile) times the time units left over the lowest (30 at the hazed tile) of the highest (60) and the lowest:
        // (14, 10) 1/6 or 2/6 x 26/30, (14, 14) 6/6 x 10/30 = 0.33: the dearer tile wins over the cheaper one.
        Assert.Equal(BattleActionType.Walk, peek.Type);
        Assert.Equal(far, peek.Target);
        Assert.False(arena.Alien.Ai!.WantToEndTurn);
        // It faces the direction of the view that scored best (the loop over the eight keeps the first of the highest: the north-east quarter shows the bait, 1; the south-west quarter the prize, 6; west shows
        // the prize too but not more), not along the path to the enemy (north-west).
        var way = arena.Battle.AiPathfinder.FindReachableNodes(arena.Alien, new BattleActionCost(), true, far).Nodes;
        Assert.Equal(7, BattleGeometry.DirectionTo(far, arena.Battle.ClosestToGoTowards(arena.Alien, At(10, 10), way, far)));
        Assert.Equal(5, peek.FinalFacing);

        // A friend that reaches the tile with as many time units left as the unit would is no better: the peek stays; with one more it is, and the unit takes the best cover instead.
        Assert.Equal(far, Run(0, out _).Target);
        var yielded = Run(1, out var covered);
        Assert.Equal(At(14, 10), yielded.Target);
        Assert.True(covered.Alien.Ai!.WantToEndTurn);
    }

    [Fact]
    public void ThePeekComparesWithTheTilesTheUnitReachesAndReadsAPositionItDoesNotReachAsNothingWithoutAddingIt()
    {
        var arena = PeekArena();
        var far = At(14, 14);
        // A ring of walls round the tile: the unit's reach holds no such position.
        for (var x = 13; x <= 15; x++)
            for (var y = 13; y <= 15; y++)
                if ((x, y) != (14, 14)) arena.Put(x, y, 0, BattleTilePart.ObjectPart, SolidWall);
        Relit(arena);
        Assert.False(arena.Battle.ReachableBy(arena.Alien, arena.Alien, out _, false, true).ContainsKey(far));
        Assert.Equal(6, BestView(arena, far));
        var action = Move(arena, PeekNodes(), NoReach);
        Assert.Equal(far, action.Target);
        var after = arena.Battle.ReachableBy(arena.Alien, arena.Alien, out _, false, true);
        // The reference's operator[] writes into the copy getReachableBy returns: the unit's kept map does not gain the position.
        Assert.False(after.ContainsKey(far));
    }

    // ---- isPathToPositionSave (S24-M7) ----

    [Fact]
    public void ADoorStepOnThePathMakesItSafeAgainForTheMinesPastItAndNotForThoseOnTheUnitsSide()
    {
        var arena = Build(grenade: "power: 400\ndamageType: 2");
        // A primed grenade beside the last step only (the path from the alien at (15, 10) runs west along the row).
        Lying(arena, "GRENADE", primed: true, 10, 11);
        var target = At(11, 10);
        Assert.False(arena.Battle.IsPathSafeForProxies(arena.Alien, target, Nodes(arena)));
        // A wall between (12, 10) and (13, 10): the step to (12, 10) sees no tile of the one before it (a closed door, as the reference reads it), and the path is safe up to there.
        arena.Put(13, 10, 0, BattleTilePart.WestWall, BattleScenario.Wall);
        Relit(arena);
        Assert.False(Sees(arena, At(12, 10), At(13, 10)));
        Assert.True(arena.Battle.IsPathSafeForProxies(arena.Alien, target, Nodes(arena)));
        // A mine beside a step on the unit's side of the door is met after it (the path is walked back from the target) and is not undone.
        Lying(arena, "GRENADE", primed: true, 14, 11);
        Assert.False(arena.Battle.IsPathSafeForProxies(arena.Alien, target, Nodes(arena)));
    }

    [Fact]
    public void AWallThatBlocksAsMuchAsTheBlastsPowerStopsItsHarm()
    {
        bool Safe(string power, bool wall)
        {
            var arena = Build(grenade: "power: " + power + "\ndamageType: 2");
            arena.Alien.Health = 20;
            Lying(arena, "GRENADE", primed: true, 10, 10);
            if (wall) arena.Put(11, 10, 0, BattleTilePart.WestWall, BlastWall);
            return arena.Battle.IsPathSafeForProxies(arena.Alien, At(11, 10), Nodes(arena));
        }
        Assert.False(Safe("40", false));
        // The wall blocks 40 of a blast: not less than the power (40) stops it, a power of 41 goes through.
        Assert.True(Safe("40", true));
        Assert.False(Safe("41", true));
    }

    // ---- the performance option (S24-M8) ----

    [Fact]
    public void WithThePerformanceOptionAFlyerInTheAirOverAHoleIsNotScored()
    {
        bool Ends(bool option)
        {
            var arena = Build();
            arena.Alien.MovementType = BattleState.MovementTypeFly;
            // The unit hovers at (15, 10, 1) over a hole (no floor, and a wall in it); the rest of both levels is walled.
            arena.Clear(15, 10, 0, BattleTilePart.Floor);
            arena.Put(15, 10, 0, BattleTilePart.ObjectPart, SolidWall);
            arena.Battle.SetTile(arena.Alien, At(15, 10, 1));
            for (var x = 0; x < arena.Map.Width; x++)
                for (var y = 0; y < arena.Map.Length; y++)
                    if ((x, y) != (15, 10)) arena.Put(x, y, 1, BattleTilePart.ObjectPart, SolidWall);
            Only(arena, (15, 10));
            arena.Put(15, 10, 0, BattleTilePart.ObjectPart, SolidWall);
            Relit(arena);
            Performance(arena, option);
            var action = Move(arena, edit: NoReach);
            Assert.NotEqual(BattleActionType.Walk, action.Type);
            return arena.Alien.Ai!.WantToEndTurn;
        }
        // Scored, its tile is great cover (nothing reaches it) and ends the turn; skipped, it is nothing at all.
        Assert.True(Ends(false));
        Assert.False(Ends(true));
    }

    [Fact]
    public void WithThePerformanceOptionAnIndirectPeekIsScoredByThePathTheTileSeesAndNotByNewTiles()
    {
        // The enemy was last seen at (12, 10), a tile of the nodes; a wall in the way of its line of fire does not stop tile sight; the gun reaches one tile (no direct peek).
        BattleAiAction Run(bool option, out Arena arena)
        {
            arena = Build(gun: Shots + "\nmaxRange: 1");
            Explored(arena);
            arena.Alien.SetDirection(0);
            Performance(arena, option);
            return Move(arena, [Node(15, 10, 0, null), Node(14, 10, 4, At(15, 10)), Node(13, 10, 8, At(14, 10)), Node(12, 10, 12, At(13, 10))], NoReach, known: At(12, 10));
        }
        // Everything is explored, so by new tiles no tile shows anything: without the option no peek is taken (nothing is cover where the enemy sees, so the fallback, the tile of the
        // enemy's last place, ends the turn). With it (14, 10) scores by the three tiles of the path it sees: it is the peek that keeps the most time units of those that show something.
        var off = Run(false, out var plain);
        Assert.Equal(At(12, 10), off.Target);
        Assert.True(plain.Alien.Ai!.WantToEndTurn);
        var on = Run(true, out var arena);
        Assert.Equal(BattleActionType.Walk, on.Type);
        Assert.Equal(At(14, 10), on.Target);
        Assert.Equal(6, on.FinalFacing);
        Assert.False(arena.Alien.Ai!.WantToEndTurn);
    }

    // ---- the scoring modifiers (S24-M9) ----

    [Fact]
    public void AMindControlledUnitIsDrawnToADangerousTileUnlessItIsAStartPointOfTheSideItBeganOn()
    {
        // The tiles (14, 10), (15, 10) and (16, 10), the enemy to the west: the fallback is the nearest tile (14, 10), better than the other two. A mind-controlled unit sweeps.
        BattlePosition Pick(bool controlled, BattlePosition? dangerous = null, BattlePosition? startPoint = null)
        {
            var arena = Build(unitExtra: controlled ? "" : "    isLeeroyJenkins: true\n");
            Only(arena, (14, 10), (15, 10), (16, 10));
            if (startPoint is { } start) arena.Put(start.X, start.Y, 0, BattleTilePart.Floor, StartFloor);
            if (dangerous is { } danger) arena.Map.SetDangerous(arena.Map.TileIndex(danger), true);
            var (action, scan) = Prepared(arena);
            if (controlled) arena.Alien.OriginalFaction = BattleFaction.Player;
            arena.Battle.BrutalThinkMove(arena.Alien, action, scan);
            return action.Target;
        }
        // A dangerous tile is no fallback at all for a unit that is not controlled and ten times better for one that is (the far tile (16, 10) wins over the nearest one).
        Assert.Equal(At(14, 10), Pick(false, dangerous: At(16, 10)));
        Assert.Equal(At(16, 10), Pick(true, dangerous: At(16, 10)));
        // A dangerous start point of the side the unit began on is no draw (nothing, as for a unit that is not controlled): the nearest tile, dangerous and a start point, gives way to the unit's own.
        Assert.Equal(At(15, 10), Pick(true, dangerous: At(14, 10), startPoint: At(14, 10)));
        // A start point that is no danger is a tenth as good for a controlled unit (the nearest tile is passed over for the unit's own); a unit that is not controlled does not care.
        Assert.Equal(At(15, 10), Pick(true, startPoint: At(14, 10)));
        Assert.Equal(At(14, 10), Pick(false, startPoint: At(14, 10)));
    }

    [Fact]
    public void ACorpseInSightAndAGravLiftEachHalveACoverTileAndATileThatSeesNothingKeepsItsScore()
    {
        BattlePosition Pick(bool corpse, bool lift)
        {
            var arena = Build();
            Explored(arena);
            Only(arena, (14, 10), (15, 10), (16, 10));
            // The tile at (16, 10) is on a haze: it sees no corpse.
            arena.Put(16, 10, 0, BattleTilePart.ObjectPart, Haze);
            if (lift) arena.Put(14, 10, 0, BattleTilePart.Floor, GravLift);
            Relit(arena);
            if (corpse) Lying(arena, "GRENADE", primed: false, 15, 10).CorpseUnitId = arena.Soldier.Id;
            return Move(arena, edit: NoReach).Target;
        }
        Assert.Equal(At(14, 10), Pick(false, false));
        // The corpse on the unit's own tile is seen from (14, 10) and from the unit's tile: both score half, (16, 10) is farther but whole.
        Assert.Equal(At(16, 10), Pick(true, false));
        // The lift under (14, 10) halves it: the unit's own tile (nearer than (16, 10)) is better.
        Assert.Equal(At(15, 10), Pick(false, true));
    }

    [Fact]
    public void ATileAnEnemyCouldStrikeTheUnitInMeleeFromIsPassedOverForPeeksAndAttacks()
    {
        const string CloseQuarters = "ai: {useDelayGrenade: 0, useDelayBlaster: 0}\nenableCloseQuartersCombat: 1";
        // A direct peek: (11, 10) is next to the enemy and keeps the most time units; (13, 12) is the other tile that sees it.
        BattlePosition Peek(bool close)
        {
            var arena = close ? Build(global: CloseQuarters) : Build();
            var action = Move(arena, [Node(15, 10, 0, null), Node(11, 10, 4, At(15, 10)), Node(13, 12, 8, At(15, 10))]);
            Assert.Equal(BattleActionType.Walk, action.Type);
            return action.Target;
        }
        Assert.Equal(At(11, 10), Peek(false));
        Assert.Equal(At(13, 12), Peek(true));

        // An attack: two tiles the same distance from the seen soldier; a second enemy (not seen) stands next to the nearer in time. Its score is halved.
        BattlePosition Attack(bool close)
        {
            var arena = close ? Build(global: CloseQuarters) : Build();
            See(arena);
            arena.Put(14, 10, 0, BattleTilePart.ObjectPart, SolidWall);
            var other = Extra(arena, 90, BattleFaction.Player, 13, 12);
            other.TileLastSpottedBy[Hostile] = arena.Tile(13, 12);
            Relit(arena);
            var action = Move(arena, [Node(15, 10, 0, null), Node(13, 11, 4, At(15, 10)), Node(13, 9, 8, At(15, 10))]);
            Assert.Equal(BattleActionType.Walk, action.Type);
            return action.Target;
        }
        Assert.Equal(At(13, 11), Attack(false));
        Assert.Equal(At(13, 9), Attack(true));
    }

    /// <summary>
    /// The attack tiles (14, 9) and (14, 11) of the cross-vision scenario: the enemy (armed unless a test takes the gun away, reactions 100 against the unit's 1) sees (14, 9) and the shared step
    /// (14, 10) when <paramref name="seen"/>; <paramref name="change"/> alters the arena before the think.
    /// </summary>
    private static BattlePosition CrossVisionPick(bool seen, bool contact, Action<Arena>? change = null)
    {
        var arena = Build();
        See(arena);
        arena.Alien.Stats = arena.Alien.Stats with { Reactions = 1 };
        arena.Soldier.Stats = arena.Soldier.Stats with { Reactions = 100 };
        GunFor(arena.Battle, arena.Soldier);
        // The wall stops the line of fire along the row: no attack from the unit's tile or the shared first step (14, 10).
        arena.Put(13, 10, 0, BattleTilePart.ObjectPart, SolidWall);
        Relit(arena);
        // The two attack tiles (14, 9) and (14, 11) are a step from the shared one; the enemy sees (14, 9) and the shared tile.
        if (seen)
        {
            arena.Soldier.AddVisibleTile(arena.Tile(14, 9));
            arena.Soldier.AddVisibleTile(arena.Tile(14, 10));
        }
        change?.Invoke(arena);
        var action = Move(arena, [Node(15, 10, 0, null), Node(14, 10, 4, At(15, 10)), Node(14, 9, 8, At(14, 10)), Node(14, 11, 12, At(14, 10))], scan => scan.Contact = contact);
        Assert.Equal(BattleActionType.Walk, action.Type);
        return action.Target;
    }

    [Fact]
    public void AnIndirectPeekNextToAnEnemyThatCreatesAMeleeThreatScoresATenthAndSoLeavesTheDirectionOfTheViewTheDirectPeekIsCountedFrom()
    {
        const string CloseQuarters = "ai: {useDelayGrenade: 0, useDelayBlaster: 0}\nenableCloseQuartersCombat: 1";
        var direct = At(10, 13);
        var first = At(14, 13);
        var second = At(26, 1);
        // The first direction (of the eight, in order) in which a tile shows the most new tiles, as the think's loop keeps it.
        static int FirstBest(Arena arena, BattlePosition position)
        {
            var best = (Direction: 0, Score: 0);
            for (var direction = 0; direction < 8; direction++)
            {
                var score = arena.Battle.ScoreVisibleTiles(arena.Alien, arena.Battle.VisibleTilesFrom(arena.Alien, position, direction));
                if (score > best.Score) best = (direction, score);
            }
            return best.Direction;
        }
        BattlePosition Run(bool melee, out Arena arena)
        {
            arena = Build(global: CloseQuarters);
            arena.Alien.SetDirection(0);
            arena.Battle.Turn = 10;
            Explored(arena);
            // Two tiles nobody looked at: the first (age 10) south of the direct peek and of the first indirect peek, the second (age 6) to the west of the second indirect peek, which is too far from the first to see it.
            arena.Map.SetLastExplored(arena.Tile(12, 18), BattleFaction.Hostile, 0);
            arena.Map.SetLastExplored(arena.Tile(10, 0), BattleFaction.Hostile, 4);
            // A haze column hides the soldier from the two indirect peeks (not from the direct peek, which stands in its column).
            for (var y = 8; y <= 12; y++) arena.Put(11, y, 0, BattleTilePart.ObjectPart, Haze);
            Relit(arena);
            // An enemy whose last known tile is next to the second peek (it stands far off; the spotted tile is what the think reads, and the opening of the think moves it, so it is set after).
            var spotted = arena.Tile(27, 1);
            var other = melee ? Extra(arena, 90, BattleFaction.Player, 25, 25) : null;
            var action = Move(arena, [Node(15, 10, 0, null), Node(10, 13, 8, At(15, 10)), Node(14, 13, 36, At(15, 10)), Node(26, 1, 4, At(15, 10))], scan =>
            {
                scan.EnemyReachable.Clear();
                if (other is not null) other.TileLastSpottedBy[Hostile] = spotted;
            });
            Assert.Equal(BattleActionType.Walk, action.Type);
            return action.Target;
        }
        var capped = Run(true, out var arena);
        // The views: the first peek's best is south (4) with the old tile; the second's is west (6), not the unit's own facing (north); the direct peek sees the old tile to the south and nothing to the west.
        Assert.Equal(4, FirstBest(arena, first));
        Assert.Equal(6, FirstBest(arena, second));
        Assert.True(arena.Battle.ScoreVisibleTiles(arena.Alien, arena.Battle.VisibleTilesFrom(arena.Alien, direct, 4)) > 0);
        Assert.Equal(0, arena.Battle.ScoreVisibleTiles(arena.Alien, arena.Battle.VisibleTilesFrom(arena.Alien, direct, 6)));
        // The second peek's score (6 x 56 = 336) is more than the first's (10 x 24 = 240) but a tenth of it is not: the direction stays south, the direct peek sees new tiles and the unit goes there.
        Assert.Equal(direct, capped);
        // Without a threat the second peek keeps its direction (west): the direct peek would see nothing new, and the unit takes a peek that keeps its time units instead.
        Assert.NotEqual(direct, Run(false, out _));
    }

    [Fact]
    public void AnAttackIsCappedToOneWhereAnEnemySeesTwoTilesOfThePathAndInContactWhereItSeesOne()
    {
        // No enemy sees any of it: the nearer tile has more time units left.
        Assert.Equal(At(14, 9), CrossVisionPick(false, false));
        // The enemy sees two tiles of the path to (14, 9) (it and the shared step) and one of the path to (14, 11): the first is capped to a damage of 1 and the other is not.
        Assert.Equal(At(14, 11), CrossVisionPick(true, false));
        // In contact one is enough: both are capped, and the nearer wins again.
        Assert.Equal(At(14, 9), CrossVisionPick(true, true));
    }

    [Fact]
    public void AnEnemyThatReactsSlowerSeesTooShortOrCannotReachFarEnoughDoesNotCapTheAttackThroughTheTilesItSees()
    {
        // Each of the cross-vision count's three checks (`AIModule.cpp:3945-3950`) skips the enemy, so the path to (14, 9) is not capped and the nearer tile wins again.
        Assert.Equal(At(14, 11), CrossVisionPick(true, false));
        // The enemy's reaction score is under the unit's remaining time units times its reactions over its time units.
        Assert.Equal(At(14, 9), CrossVisionPick(true, false, static arena =>
        {
            arena.Alien.Stats = arena.Alien.Stats with { Reactions = 100 };
            arena.Soldier.Stats = arena.Soldier.Stats with { Reactions = 1 };
        }));
        // The view distance (with the smoke on the enemy's tile) is under the distance from the enemy to the path.
        Assert.Equal(At(14, 9), CrossVisionPick(true, false, static arena => arena.Map.SetSmoke(arena.Tile(10, 10), 15)));
        // The enemy's weapon does not reach (it has none).
        Assert.Equal(At(14, 9), CrossVisionPick(true, false, static arena =>
        {
            foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        }));
    }

    [Fact]
    public void AnEnemyOnAHigherLevelBehindAGravLiftTakesTheUnitsPeeksAway()
    {
        BattleAiAction Run(bool lift, out Arena arena)
        {
            arena = Build();
            arena.Alien.SetDirection(0);
            arena.Put(10, 10, 1, BattleTilePart.Floor, Floor);
            arena.Battle.SetTile(arena.Soldier, At(10, 10, 1));
            arena.Put(11, 10, 0, BattleTilePart.Floor, lift ? GravLift : Floor);
            Relit(arena);
            // The way to the enemy's place (a node, one level up) runs over (11, 10).
            return Move(arena, [Node(15, 10, 0, null), Node(13, 10, 8, At(15, 10)), Node(11, 10, 16, At(13, 10)), Node(10, 10, 24, At(11, 10), z: 1)], NoReach, At(10, 10, 1));
        }
        // On the ground the unit peeks (the map is unexplored); with a lift on the way to the enemy above it, the enemy holds the high ground: no peek, and the cover ends the turn.
        var open = Run(false, out var flat);
        Assert.Equal(BattleActionType.Walk, open.Type);
        Assert.False(flat.Alien.Ai!.WantToEndTurn);
        Run(true, out var lifted);
        Assert.True(lifted.Alien.Ai!.WantToEndTurn);
    }

    // ---- the facing along the path (S24-M10) ----

    [Fact]
    public void AUnitThatWalksOutOfSightFacesTheFirstStepOfItsWayBackToTheEnemyExactly()
    {
        var arena = Build();
        Explored(arena);
        // A bent corridor: the only tile that is not dangerous is the end of it, (16, 12), which is the best cover (the others a tenth as good, the unit standing in danger itself).
        Only(arena, (15, 10), (16, 10), (16, 11), (16, 12));
        for (var x = 0; x < arena.Map.Width; x++)
            for (var y = 0; y < arena.Map.Length; y++)
                if ((x, y) != (16, 12)) arena.Map.SetDangerous(arena.Tile(x, y), true);
        var action = Move(arena, edit: NoReach);
        Assert.Equal(BattleActionType.Walk, action.Type);
        Assert.Equal(At(16, 12), action.Target);
        // Its only neighbour is (16, 11): the way to the enemy starts to the north.
        Assert.Equal(0, action.FinalFacing);
    }
}
