using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S18: the classic AI's moves (<c>setupPatrol</c> with <c>getPatrolNode</c>, <c>setupAmbush</c>, <c>setupAttack</c>, <c>setupEscape</c>, <c>findFirePoint</c> and
/// <c>getNodeOfBestEfficacy</c>) on the flat arena of the damage tests: the soldier at (10, 10), the alien at (15, 10), the draws scripted.
/// </summary>
public sealed class BattleAiMovesTests
{
    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    /// <summary>The attacks seam with nothing behind it: the escape and the ambush asked through <see cref="ClassicAiMoves"/> never attack, and one that did would fail the test.</summary>
    private sealed class NoAttacks : IClassicAiAttacks
    {
        public bool PsiAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw new NotSupportedException();

        public void WayPointAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw new NotSupportedException();

        public bool SniperAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw new NotSupportedException();

        public void SelectMeleeOrRanged(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw new NotSupportedException();

        public void GrenadeAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw new NotSupportedException();

        public void MeleeAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw new NotSupportedException();

        public void ProjectileAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw new NotSupportedException();
    }

    private static Arena Build(string global = "", string alienExtra = "", string unitExtra = "", string gun = "")
    {
        var arena = Duel(gun: gun, global: global, alienExtra: alienExtra, unitExtra: unitExtra);
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = false } };
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, Strength = 200 };
        arena.Alien.TimeUnits = 60;
        arena.Alien.Energy = 60;
        // The map's own nodes (the spawn points) are out of the way: the test's nodes are the first, with their IDs as indices.
        ((List<BattleNode>)typeof(BattleMap).GetField("_nodes", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(arena.Map)!).Clear();
        arena.Alien.Ai = new BattleAiState(BattleFaction.Hostile, arena.Alien.TimeUnits);
        return arena;
    }

    private static (BattleAiState Ai, ClassicAiMemory Memory) Mind(BattleUnit unit)
    {
        var ai = unit.Ai ??= new BattleAiState(unit.OriginalFaction, unit.TimeUnits);
        return (ai, ai.Classic ??= new ClassicAiMemory(unit));
    }

    /// <summary>The unit's reach as a think sets it (the attack's cost is not kept back).</summary>
    private static ClassicAiMemory Reach(Arena arena)
    {
        var (_, memory) = Mind(arena.Alien);
        memory.Pathfinder = new BattlePathfinder(arena.Battle, arena.Rules);
        memory.Reachable = memory.ReachableWithAttack = memory.Pathfinder.FindReachable(arena.Alien, new BattleActionCost(arena.Alien), out _);
        return memory;
    }

    private static void Spot(BattleUnit unit) => unit.TurnsSinceSpotted[(int)BattleFaction.Hostile] = 0;

    private static BattleUnit Extra(Arena arena, int id, BattleFaction faction, int x, int y)
    {
        var unit = new BattleUnit(id, faction, BattleController.Ai)
        {
            Stats = arena.Alien.Stats,
            ArmorId = arena.Alien.ArmorId,
            ArmorSize = 1,
            UnitType = arena.Alien.UnitType,
            Health = 100,
            MovementType = 0,
        };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, At(x, y));
        unit.SetDirection(6);
        unit.TurnsSinceSpotted.Fill(255);
        return unit;
    }

    private static BattleNode Node(int id, int x, int y, int rank = 0, int flags = 0, int reserved = 0, int type = 0, params int[] links) =>
        new(id, At(x, y), 0, type, rank, flags, reserved, 0, links);

    private static void Nodes(Arena arena, params BattleNode[] nodes)
    {
        foreach (var node in nodes) arena.Map.AddNode(node);
    }

    // ---- setupPatrol and getPatrolNode ----

    [Fact]
    public void AUnitWithNoFromNodeStartsFromTheNearestNodeOnItsLevelAndScoutsToARandomOtherNode()
    {
        var arena = Build();
        Nodes(arena, Node(0, 5, 5), Node(1, 25, 25), Node(2, 15, 12));
        var memory = Reach(arena);
        arena.Battle.Random = new ScriptedDraws(1);
        arena.Battle.SetupPatrol(arena.Alien, memory);
        var ai = arena.Alien.Ai!;
        // The nearest node is where it came from; the scout does not go back there and takes the second of the others by its draw.
        Assert.Equal((2, 1), (ai.FromNode, ai.ToNode));
        Assert.Equal((BattleActionType.Walk, At(25, 25)), (memory.PatrolAction.Type, memory.PatrolAction.Target));
        Assert.Equal([false, true, false], arena.Map.Nodes.Select(static node => node.Allocated));
    }

    [Fact]
    public void AUnitThatReachedItsNodeFreesItTakesItAsItsFromNodeAndPeeksThroughAWindow()
    {
        var arena = Build();
        Nodes(arena, Node(0, 5, 5), Node(1, 25, 25));
        arena.Put(5, 5, 0, BattleTilePart.NorthWall, LowWall);
        arena.Stand(arena.Alien, 5, 5, 6);
        var memory = Reach(arena);
        var ai = arena.Alien.Ai!;
        (ai.ToNode, arena.Map.Nodes[0].Allocated) = (0, true);
        arena.Battle.Random = new ScriptedDraws();
        arena.Battle.SetupPatrol(arena.Alien, memory);
        Assert.Equal((0, 1), (ai.FromNode, ai.ToNode));
        Assert.False(arena.Map.Nodes[0].Allocated);
        Assert.True(arena.Map.Nodes[1].Allocated);
        // The window is to the north: it looked there before walking on, for free, which is told.
        Assert.Equal([new UnitTurned(arena.Alien.Id, 0, 2, 0, BattleTurnStop.Arrived) { AtOnce = true }], arena.Battle.Events.Of<UnitTurned>());
        Assert.Equal((0, BattleUnitStatus.Standing), (arena.Alien.Direction, arena.Alien.Status));
    }

    [Fact]
    public void AGuardWalksToTheMostDesirableUnoccupiedLinkedNodeAndSkipsTheLinksTheReferenceSkips()
    {
        var arena = Build();
        // The guard stands on node 0 (a link of 0 is skipped); node 1 is flagged 1, node 2 flagged 3 (the best), node 3 flagged 2 but allocated, node 4 flagged 5 but dangerous, node 5 flagged 6 but burning,
        // and node 6 flagged 4 is a better node than 2 that node 0 has no link to.
        Nodes(arena, Node(0, 15, 12, rank: 1, flags: 9), Node(1, 5, 5, flags: 1), Node(2, 25, 5, flags: 3), Node(3, 5, 25, flags: 2), Node(4, 25, 25, flags: 5, type: BattleNode.TypeDangerous),
            Node(5, 20, 20, flags: 6), Node(6, 8, 8, flags: 4));
        arena.Map.Nodes[3].Allocated = true;
        arena.Map.SetFire(arena.Tile(20, 20), 1);
        arena.Map.Nodes[0].Links.AddRange([0, 1, 2, 3, 4, 5]);
        var memory = Reach(arena);
        arena.Alien.Ai!.FromNode = 0;
        arena.Battle.SetupPatrol(arena.Alien, memory);
        Assert.Equal(2, arena.Alien.Ai.ToNode);
        Assert.Equal((BattleActionType.Walk, At(25, 5)), (memory.PatrolAction.Type, memory.PatrolAction.Target));
    }

    [Fact]
    public void AGuardWithNothingToGoToScoutsOrRethinksAndACheatingSideScoutsAtOnce()
    {
        // The guard's only link is undesirable, so the guard's own look finds nothing; the second look (as a scout) finds node 1 and walks to it.
        var arena = Build();
        Nodes(arena, Node(0, 15, 12, rank: 1), Node(1, 5, 5));
        arena.Map.Nodes[0].Links.Add(1);
        var memory = Reach(arena);
        arena.Alien.Ai!.FromNode = 0;
        arena.Battle.Random = new ScriptedDraws();
        arena.Battle.SetupPatrol(arena.Alien, memory);
        Assert.Equal((1, BattleActionType.Walk), (arena.Alien.Ai.ToNode, memory.PatrolAction.Type));

        // With no other node at all the action is a rethink.
        var alone = Build();
        Nodes(alone, Node(0, 15, 12, rank: 1));
        var aloneMemory = Reach(alone);
        alone.Alien.Ai = new BattleAiState(BattleFaction.Hostile, alone.Alien.TimeUnits, 0);
        alone.Battle.SetupPatrol(alone.Alien, aloneMemory);
        Assert.Equal((-1, BattleActionType.Rethink), (alone.Alien.Ai.ToNode, aloneMemory.PatrolAction.Type));

        // Cheating: the same guard scouts, so the draw picks among all other nodes.
        var cheat = Build();
        Nodes(cheat, Node(0, 15, 12, rank: 1, flags: 1), Node(1, 5, 5, flags: 5), Node(2, 25, 25));
        cheat.Map.Nodes[0].Links.AddRange([1, 2]);
        cheat.Battle.IsCheating = true;
        var cheatMemory = Reach(cheat);
        cheat.Alien.Ai = new BattleAiState(BattleFaction.Hostile, cheat.Alien.TimeUnits, 0);
        cheat.Battle.Random = new ScriptedDraws(1);
        cheat.Battle.SetupPatrol(cheat.Alien, cheatMemory);
        Assert.Equal(2, cheat.Alien.Ai.ToNode);
    }

    [Fact]
    public void ANodeTheUnitCannotWalkToIsDroppedAndTheActionIsARethink()
    {
        var arena = Build();
        Nodes(arena, Node(0, 15, 12), Node(1, 25, 25));
        // Walled in by objects nothing can walk through: the node is free to stand on but nothing leads there.
        foreach (var (x, y) in new[] { (24, 24), (25, 24), (26, 24), (24, 25), (26, 25), (24, 26), (25, 26), (26, 26) }) arena.Put(x, y, 0, BattleTilePart.ObjectPart, SolidWall);
        var memory = Reach(arena);
        arena.Battle.Random = new ScriptedDraws();
        arena.Battle.SetupPatrol(arena.Alien, memory);
        Assert.Equal((-1, BattleActionType.Rethink), (arena.Alien.Ai!.ToNode, memory.PatrolAction.Type));
        Assert.False(arena.Map.Nodes[1].Allocated);
    }

    [Fact]
    public void InABaseDefenseASmallAlienWithATileDamagingSnapShotShootsTheModuleInItsRoomOrWalksToTheNearestTargetNode()
    {
        var arena = Build(gun: "tuSnap: 20\naccuracySnap: 100\nconfSnap: {shots: 1}", global: "ai: {destroyBaseFacilities: true}");
        arena.Battle.MissionType = "STR_BASE_DEFENSE";
        var grid = Oxce.Gameplay.Battles.Generation.BattleBaseModule.EmptyGrid(30, 30);
        foreach (var row in grid) Array.Fill(row, new Oxce.Gameplay.Battles.Generation.BattleBaseModule(3, 3));
        typeof(BattleState).GetField("<BaseModules>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(arena.Battle, grid);
        var gun = GunFor(arena.Battle, arena.Alien);
        Assert.True(gun.Rule.Accuracy.Snap != 0);
        Nodes(arena, Node(0, 15, 12, reserved: 5), Node(1, 25, 25, reserved: 5));
        var memory = Reach(arena);
        memory.AttackAction.Weapon = gun;
        arena.Alien.Ai!.FromNode = 0;
        arena.Battle.SetupPatrol(arena.Alien, memory);
        // The from node is a target node and the gun can snap with module tiles left, so the room is scanned; it has no module, so the choice falls to the scout's patrol node (the only other node).
        Assert.Equal((1, BattleActionType.Walk, false), (arena.Alien.Ai.ToNode, memory.PatrolAction.Type, memory.FoundBaseModuleToDestroy));

        // A module object in the room (the unit's 10x10 block, level 1): the unit shoots it.
        arena.Alien.Ai.ToNode = -1;
        arena.Map.Nodes[1].Allocated = false;
        arena.Put(12, 12, 1, BattleTilePart.ObjectPart, BaseModule);
        arena.Battle.SetupPatrol(arena.Alien, memory);
        Assert.Equal((BattleActionType.SnapShot, At(12, 12, 1), true), (memory.PatrolAction.Type, memory.PatrolAction.Target, memory.FoundBaseModuleToDestroy));
        Assert.Same(gun, memory.PatrolAction.Weapon);
    }

    /// <summary>The unit's size in tiles (init-only: a unit is made as a 1x1 or 2x2 one).</summary>
    private static void Size(BattleUnit unit, int size) =>
        typeof(BattleUnit).GetField("<ArmorSize>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(unit, size);

    private static void SetBaseModules(Arena arena, params (int X, int Y, int Remaining)[] blocks)
    {
        var grid = Oxce.Gameplay.Battles.Generation.BattleBaseModule.EmptyGrid(30, 30);
        foreach (var row in grid) Array.Fill(row, new Oxce.Gameplay.Battles.Generation.BattleBaseModule(3, 3));
        foreach (var (x, y, remaining) in blocks) grid[x][y] = new Oxce.Gameplay.Battles.Generation.BattleBaseModule(remaining, 3);
        typeof(BattleState).GetField("<BaseModules>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(arena.Battle, grid);
    }

    [Fact]
    public void InABaseDefenseTheWalkToATargetNodeTakesTheNearestFreeUnallocatedNodeWithModuleTilesLeftThatIsNotTheFromNode()
    {
        const string Snap = "tuSnap: 20\naccuracySnap: 100\nconfSnap: {shots: 1}";
        // The from node reserves nothing, so the unit does not shoot: it looks for a target node. Of the nodes the first is skipped for its spent block (the nearest after the next two),
        // the allocated node and the node a friend stands on; the far node is taken first (any node is while none is chosen) and the nearer ones replace it, the nearest last.
        var arena = Build(gun: Snap);
        arena.Battle.MissionType = "STR_BASE_DEFENSE";
        SetBaseModules(arena, (0, 0, 0));
        Nodes(arena, Node(0, 15, 12), Node(1, 8, 9, reserved: 5), Node(2, 16, 11, reserved: 5), Node(3, 17, 10, reserved: 5), Node(4, 25, 25, reserved: 5), Node(5, 22, 14, reserved: 5),
            Node(6, 21, 10, reserved: 5));
        arena.Map.Nodes[2].Allocated = true;
        Extra(arena, 960, BattleFaction.Hostile, 17, 10);
        var memory = Reach(arena);
        memory.AttackAction.Weapon = GunFor(arena.Battle, arena.Alien);
        arena.Alien.Ai!.FromNode = 0;
        arena.Battle.SetupPatrol(arena.Alien, memory);
        Assert.Equal((6, BattleActionType.Walk, At(21, 10)), (arena.Alien.Ai.ToNode, memory.PatrolAction.Type, memory.PatrolAction.Target));
    }

    [Fact]
    public void InABaseDefenseTheTargetNodeSearchNeverReplacesAChoiceWithTheNodeTheUnitCameFrom()
    {
        // The else branch is also taken by a unit that may not use its weapon yet (the weapon's use delay is past the turn): its from node is a target node with module tiles left, nearer
        // than the node before it, but a node replaces the choice only when it is nearer and is not the from node. The first node is taken as any node is while none is chosen.
        var arena = Build(gun: "tuSnap: 20\naccuracySnap: 100\nconfSnap: {shots: 1}\nai: {useDelay: 50}");
        arena.Battle.MissionType = "STR_BASE_DEFENSE";
        SetBaseModules(arena);
        Nodes(arena, Node(0, 17, 10, reserved: 5), Node(1, 15, 11, reserved: 5));
        var memory = Reach(arena);
        memory.AttackAction.Weapon = GunFor(arena.Battle, arena.Alien);
        Assert.False(arena.Battle.CanUseWeapon(arena.Battle.ResearchGate, memory.AttackAction.Weapon, arena.Alien, false, BattleActionType.SnapShot).Usable);
        arena.Alien.Ai!.FromNode = 1;
        arena.Battle.SetupPatrol(arena.Alien, memory);
        Assert.Equal((0, BattleActionType.Walk, At(17, 10)), (arena.Alien.Ai.ToNode, memory.PatrolAction.Type, memory.PatrolAction.Target));
    }

    private static int PatrolFrom(Arena arena, bool scout, int fromNode, params int[] draws)
    {
        arena.Battle.Random = new ScriptedDraws(draws);
        return arena.Battle.PatrolNode(scout, arena.Alien, fromNode);
    }

    [Fact]
    public void ThePatrolNodeSkipsTheNodesTheUnitCannotUseAndAScoutTakesTheFirstOfTheRest()
    {
        // Node 0 is where the unit came from, node 1 is the one to skip and node 2 is good: the scout's draw of 0 takes the first candidate, so node 1 shows when it is not skipped.
        (string Name, Action<Arena> Change, Func<int, int, BattleNode> Bad)[] cases =
        [
            ("a small node for a big unit", static arena => Size(arena.Alien, 2), static (x, y) => Node(1, x, y, type: BattleNode.TypeSmall)),
            ("a flying node for a walker", static _ => { }, static (x, y) => Node(1, x, y, type: BattleNode.TypeFlying)),
            ("a node another unit stands on", static arena => Extra(arena, 960, BattleFaction.Player, 25, 25), static (x, y) => Node(1, x, y)),
            ("a node a blast reached, for the hostile side", static arena => arena.Map.SetDangerous(arena.Tile(25, 25), true), static (x, y) => Node(1, x, y)),
            ("a node on the map's edge", static _ => { }, static (_, _) => Node(1, 0, 25)),
        ];
        foreach (var (name, change, bad) in cases)
        {
            var arena = Build();
            Nodes(arena, Node(0, 15, 12), bad(25, 25), Node(2, 5, 5));
            change(arena);
            Assert.True(2 == PatrolFrom(arena, true, 0), name);
        }

        // The same nodes are used when nothing is wrong with them.
        var plain = Build();
        Nodes(plain, Node(0, 15, 12), Node(1, 25, 25), Node(2, 5, 5));
        Assert.Equal(1, PatrolFrom(plain, true, 0));
    }

    [Fact]
    public void ABigGuardWithNoNodeToGoToScoutsInsteadAndALostUnitStartsFromARandomNode()
    {
        // The guard's only link is undesirable: a small guard finds none, a big one looks again as a scout and takes the other node.
        foreach (var (size, expected) in new[] { (1, -1), (2, 1) })
        {
            var arena = Build();
            Nodes(arena, Node(0, 15, 12, rank: 1), Node(1, 5, 5));
            arena.Map.Nodes[0].Links.Add(1);
            Size(arena.Alien, size);
            Assert.Equal(expected, PatrolFrom(arena, false, 0));
        }

        // No from node: a random one that is not a dummy (the draw of 0 is a dummy, then 2), and the scout goes to the first node that is neither it nor a dummy.
        var lost = Build();
        lost.Map.AddNode(BattleNode.Dummy());
        Nodes(lost, Node(1, 5, 5), Node(2, 25, 25), Node(3, 25, 5));
        Assert.Equal(1, PatrolFrom(lost, true, -1, 0, 2, 0));

        // A map with only dummy nodes has none to start from or to go to.
        var empty = Build();
        empty.Map.AddNode(BattleNode.Dummy());
        Assert.Equal(-1, PatrolFrom(empty, true, -1));
    }

    [Fact]
    public void ABigUnitStartsFromTheNearestNodeItFitsAndAUnitStandingInFireScoutsEvenAsAGuard()
    {
        var big = Build();
        Nodes(big, Node(0, 15, 11, type: BattleNode.TypeSmall), Node(1, 5, 5), Node(2, 25, 25));
        Size(big.Alien, 2);
        var bigMemory = Reach(big);
        big.Battle.Random = new ScriptedDraws();
        big.Battle.SetupPatrol(big.Alien, bigMemory);
        // The nearest node is small: it starts from node 1 and, scouting, goes to node 2 (the small node is no node for it).
        Assert.Equal((1, 2), (big.Alien.Ai!.FromNode, big.Alien.Ai.ToNode));

        // A guard (rank 1 node) takes its link; standing in fire it scouts instead, and the draw of 1 takes the second candidate.
        foreach (var burning in new[] { false, true })
        {
            var arena = Build();
            Nodes(arena, Node(0, 15, 12, rank: 1), Node(1, 5, 5, flags: 5), Node(2, 25, 25));
            arena.Map.Nodes[0].Links.Add(1);
            var memory = Reach(arena);
            if (burning) arena.Map.SetFire(arena.Tile(15, 10), 1);
            arena.Alien.Ai!.FromNode = 0;
            arena.Battle.Random = new ScriptedDraws(1);
            arena.Battle.SetupPatrol(arena.Alien, memory);
            Assert.Equal(burning ? 2 : 1, arena.Alien.Ai.ToNode);
        }
    }

    // ---- setupEscape ----

    [Fact]
    public void TheEscapeGoesToAReachableTileFartherFromTheNearestTargetInTimeUnitsItCanPay()
    {
        var arena = Build();
        Spot(arena.Soldier);
        var memory = Reach(arena);
        memory.SpottingEnemies = 1;
        arena.Battle.Random = new ScriptedDraws();
        arena.Battle.SetupEscape(arena.Alien, memory);
        var escape = memory.EscapeAction;
        Assert.Equal(BattleActionType.Walk, escape.Type);
        Assert.Contains(arena.Tile(escape.Target.X, escape.Target.Y), memory.Reachable);
        // Farther from the soldier than the unit's 5 tiles: the first tile scoring over 100 is one more than 6 away (100 + 10 per tile gained less the spotters' 10).
        Assert.True(Math.Ceiling(Math.Sqrt(Math.Pow(escape.Target.X - 10, 2) + Math.Pow(escape.Target.Y - 10, 2))) > 6, escape.Target.ToString());
        Assert.True(memory.EscapeTimeUnits > 0);
        Assert.False(escape.Run);
    }

    [Fact]
    public void WithNoTargetAndNoSpottersTheEscapePrefersToStayAndWithNothingReachableItRethinks()
    {
        var arena = Build();
        var memory = Reach(arena);
        arena.Battle.Random = new ScriptedDraws();
        arena.Battle.SetupEscape(arena.Alien, memory);
        // The current tile's preference lifts it over the other tiles' 100; it stays for one time unit.
        Assert.Equal((BattleActionType.Walk, arena.Alien.RequiredPosition, 1), (memory.EscapeAction.Type, memory.EscapeAction.Target, memory.EscapeTimeUnits));

        var stuck = Build();
        Spot(stuck.Soldier);
        var stuckMemory = Reach(stuck);
        stuckMemory.Reachable = [];
        stuck.Battle.Random = new ScriptedDraws();
        stuck.Battle.SetupEscape(stuck.Alien, stuckMemory);
        Assert.Equal((BattleActionType.Rethink, 0), (stuckMemory.EscapeAction.Type, stuckMemory.EscapeTimeUnits));
    }

    [Fact]
    public void AnArmorThatAllowsRunningRunsOnTheOddTriesAndTheWalkRunsWhenTheActionDoes()
    {
        var runs = new List<bool>();
        foreach (var soldierX in new[] { 10, 12, 8, 6, 14 })
        {
            foreach (var allows in new[] { true, false })
            {
                var arena = Build(alienExtra: allows ? "    allowsRunning: true\n" : "");
                arena.Stand(arena.Soldier, soldierX, 10, 2);
                Spot(arena.Soldier);
                var memory = Reach(arena);
                memory.SpottingEnemies = 1;
                // With no draws the shuffle leaves the offsets in the order 1 to 120 and then 0, so the square's offset index less one is the try that won (the try before them all stays put).
                arena.Battle.Random = new ScriptedDraws();
                arena.Battle.SetupEscape(arena.Alien, memory);
                var escape = memory.EscapeAction;
                Assert.Equal(BattleActionType.Walk, escape.Type);
                var position = arena.Alien.RequiredPosition;
                var attempt = (escape.Target.Y - position.Y + 5) * 11 + escape.Target.X - position.X + 5 - 1;
                Assert.InRange(attempt, 0, 120);
                // The flag is the winning try's: set on the odd tries of an armor that runs, never for one that does not.
                var expectedRun = allows && (attempt & 1) != 0;
                Assert.Equal(expectedRun, escape.Run);
                if (allows) runs.Add(escape.Run);
                // The time units are those of the walk or the run to the tile.
                var pathfinder = new BattlePathfinder(arena.Battle, arena.Rules);
                pathfinder.Calculate(arena.Alien, escape.Target, expectedRun ? BattleActionMove.Run : BattleActionMove.Normal);
                Assert.Equal(pathfinder.TotalTimeUnitCost, memory.EscapeTimeUnits);
            }
        }
        // The soldiers' places give both parities of the winning try.
        Assert.Contains(true, runs);
        Assert.Contains(false, runs);

        // The AI's walk runs when the action says so: it spends more energy than the plain walk.
        var energy = new List<int>();
        foreach (var run in new[] { false, true })
        {
            var walker = Build(alienExtra: "    allowsRunning: true\n");
            walker.Battle.AiDecider = new Fixed(action =>
            {
                action.Target = action.Actor.RequiredPosition;
                if (action.Number == 1) (action.Type, action.Target, action.Run) = (BattleActionType.Walk, At(18, 10), run);
            });
            walker.Campaign.Execute(new EndTurn(walker.Soldier.Id));
            Assert.Equal(At(18, 10), walker.Alien.RequiredPosition);
            energy.Add(walker.Alien.Energy);
        }
        Assert.True(energy[1] < energy[0]);
    }

    [Fact]
    public void TheEscapeFallsBackToTheDesperateTriesStaysOnTheMapAndFlinchesFromFireDangerAndTheSpotters()
    {
        // Only a tile six to the east is reachable, outside the 11x11 square, so only the 122nd try can find it: it draws x 6, y 0 and z -1, which is raised to level 0 (a target below
        // the map is off it and would score nothing). 120 draws go to the shuffle.
        var far = Build();
        var farMemory = Reach(far);
        farMemory.Reachable = [far.Tile(21, 10)];
        var draws = new int[123];
        (draws[120], draws[121], draws[122]) = (6, 0, -1);
        far.Battle.Random = new ScriptedDraws(draws);
        far.Battle.SetupEscape(far.Alien, farMemory);
        Assert.Equal((BattleActionType.Walk, At(21, 10)), (farMemory.EscapeAction.Type, farMemory.EscapeAction.Target));
        Assert.True(farMemory.EscapeTimeUnits > 0);

        // A unit at the map's corner has tiles of the square off the map: they score nothing and it stays where it is.
        var edge = Build();
        edge.Stand(edge.Alien, 2, 2, 6);
        var edgeMemory = Reach(edge);
        edge.Battle.Random = new ScriptedDraws();
        edge.Battle.SetupEscape(edge.Alien, edgeMemory);
        Assert.Equal((BattleActionType.Walk, At(2, 2)), (edgeMemory.EscapeAction.Type, edgeMemory.EscapeAction.Target));

        // Two tiles at the same distance from the soldier: the first in the search wins, unless it burns or a blast reached it (and then the other does).
        foreach (var (marked, expected) in new[] { (At(15, 5), At(15, 15)), (At(15, 15), At(15, 5)) })
        {
            foreach (var burning in new[] { true, false })
            {
                var arena = Build();
                Spot(arena.Soldier);
                var memory = Reach(arena);
                memory.SpottingEnemies = 1;
                memory.Reachable = [arena.Tile(15, 5), arena.Tile(15, 15)];
                if (burning) arena.Map.SetFire(arena.Tile(marked.X, marked.Y), 1);
                else arena.Map.SetDangerous(arena.Tile(marked.X, marked.Y), true);
                arena.Battle.Random = new ScriptedDraws();
                arena.Battle.SetupEscape(arena.Alien, memory);
                Assert.True(expected == memory.EscapeAction.Target, $"{marked} {(burning ? "burning" : "dangerous")}: {memory.EscapeAction.Target}");
            }
        }

        // More units see the unit than would see the tile: the tile scores more for it and, over 100, ends the search at once; as many or more do not score over 100 and the search goes on.
        foreach (var (spotting, expected) in new[] { (3, At(10, 15)), (1, At(20, 15)) })
        {
            var arena = Build();
            Spot(arena.Soldier);
            var memory = Reach(arena);
            Assert.Equal(1, arena.Battle.AiSpottingUnits(arena.Alien, At(10, 15)));
            memory.SpottingEnemies = spotting;
            memory.Reachable = [arena.Tile(10, 15), arena.Tile(20, 15)];
            arena.Battle.Random = new ScriptedDraws();
            arena.Battle.SetupEscape(arena.Alien, memory);
            Assert.True(expected == memory.EscapeAction.Target, $"{spotting}: {memory.EscapeAction.Target}");
        }
    }

    private sealed class Fixed(Action<BattleAiAction> think) : IBattleAiDecider
    {
        public void Think(BattleState battle, BattleAiAction action) => think(action);
    }

    // ---- setupAmbush ----

    private static Arena Walled(out ClassicAiMemory memory)
    {
        var arena = Build();
        // A wall at (12, 8) to (12, 10) hides the alien from the soldier at (10, 10). The reference asks whether he can aim at the unit as it stands now (the potential unit of
        // canTargetUnit keeps its own position, only the tile differs), so every node counts as hidden; the line from the node (15, 13) back to him passes south of the wall.
        for (var y = 8; y <= 10; y++) arena.Put(12, y, 0, BattleTilePart.ObjectPart, Wall);
        Nodes(arena, Node(0, 14, 4), Node(1, 15, 13));
        Spot(arena.Soldier);
        memory = Reach(arena);
        return arena;
    }

    [Fact]
    public void TheAmbushIsTheBestScoringNodeTheEnemyCannotSeeButCanReachFacingWhereItWillAppear()
    {
        var arena = Walled(out var memory);
        arena.Battle.SetupAmbush(arena.Alien, memory);
        var ambush = memory.AmbushAction;
        // The nearer node scores 100 less 12 time units; the other's walk costs more than 20.
        Assert.Equal((BattleActionType.Walk, At(15, 13)), (ambush.Type, ambush.Target));
        Assert.True(memory.AmbushTimeUnits > 0);
        // The soldier walked along his path in thought: from the node the first step's tile is already in view, so the unit faces it.
        Assert.NotEqual(-1, ambush.FinalFacing);
        Assert.Equal(BattleGeometry.DirectionTo(At(15, 13), At(11, 11)), ambush.FinalFacing);
        // The time units are those of the walk there.
        var pathfinder = new BattlePathfinder(arena.Battle, arena.Rules);
        pathfinder.Calculate(arena.Alien, At(15, 13), BattleActionMove.Normal);
        Assert.Equal(pathfinder.TotalTimeUnitCost, memory.AmbushTimeUnits);
    }

    [Fact]
    public void NoKnownEnemyOrNoHiddenNodeLeavesAnAmbushRethinkAndAFarNodeIsOutOfTheTenTileSquare()
    {
        // Nobody known: nothing to ambush.
        var blind = Build();
        Nodes(blind, Node(0, 14, 10));
        var blindMemory = Reach(blind);
        blindMemory.AmbushTimeUnits = 9;
        blind.Battle.SetupAmbush(blind.Alien, blindMemory);
        Assert.Equal((BattleActionType.Rethink, 0), (blindMemory.AmbushAction.Type, blindMemory.AmbushTimeUnits));

        // The unit is in the soldier's view: no node is hidden.
        var open = Build();
        Spot(open.Soldier);
        Nodes(open, Node(0, 14, 10));
        var openMemory = Reach(open);
        open.Battle.SetupAmbush(open.Alien, openMemory);
        Assert.Equal((BattleActionType.Rethink, 0), (openMemory.AmbushAction.Type, openMemory.AmbushTimeUnits));

        // A hidden node eleven tiles away is not considered; one on another level is not either.
        var farther = Build();
        for (var y = 8; y <= 10; y++) farther.Put(12, y, 0, BattleTilePart.ObjectPart, Wall);
        Nodes(farther, Node(0, 26, 10), new BattleNode(1, At(15, 12, 1), 0, 0, 0, 0, 0, 0, []));
        Spot(farther.Soldier);
        var fartherMemory = Reach(farther);
        // The node on level 1 is made reachable by hand (the unit could walk to its tile as the destination falls to level 0): only the level test leaves it out.
        fartherMemory.ReachableWithAttack = [.. fartherMemory.ReachableWithAttack, farther.Tile(15, 12, 1)];
        farther.Battle.SetupAmbush(farther.Alien, fartherMemory);
        Assert.Equal(BattleActionType.Rethink, fartherMemory.AmbushAction.Type);
    }

    [Fact]
    public void TheAmbushSkipsANodeTheEnemyCannotWalkToAndTakesTheFirstNodeScoringOver80WithoutLookingFurther()
    {
        // A civilian the player has spotted stands on the nearer node: the soldier's path ends in a unit he knows of, the unit's does not (it spotted nobody), so only the soldier cannot walk there.
        var blocked = Walled(out var blockedMemory);
        var civilian = Extra(blocked, 960, BattleFaction.Neutral, 15, 13);
        blocked.Battle.SetSpotted(civilian, BattleFaction.Player, true);
        blocked.Battle.SetupAmbush(blocked.Alien, blockedMemory);
        Assert.Equal((BattleActionType.Walk, At(14, 4)), (blockedMemory.AmbushAction.Type, blockedMemory.AmbushAction.Target));

        // The nearer node first scores over 80 and is taken; the farther node, behind a window, would score more, but the search stops.
        var fast = Build();
        for (var y = 8; y <= 10; y++) fast.Put(12, y, 0, BattleTilePart.ObjectPart, Wall);
        Nodes(fast, Node(0, 15, 13), Node(1, 14, 4));
        fast.Put(14, 4, 0, BattleTilePart.NorthWall, LowWall);
        Spot(fast.Soldier);
        var fastMemory = Reach(fast);
        var pathfinder = new BattlePathfinder(fast.Battle, fast.Rules);
        pathfinder.Calculate(fast.Alien, At(14, 4), BattleActionMove.Normal);
        var far = pathfinder.TotalTimeUnitCost;
        pathfinder.Calculate(fast.Alien, At(15, 13), BattleActionMove.Normal);
        var near = pathfinder.TotalTimeUnitCost;
        Assert.True(100 - near > 80 && 125 - far > 100 - near, $"{far} {near}");
        fast.Battle.SetupAmbush(fast.Alien, fastMemory);
        Assert.Equal((BattleActionType.Walk, At(15, 13)), (fastMemory.AmbushAction.Type, fastMemory.AmbushAction.Target));
    }

    [Fact]
    public void TheAmbushSkipsADangerousNodeAndAWindowAddsToTheScore()
    {
        // A blast reached the nearer node: the other one is taken.
        var danger = Walled(out var dangerMemory);
        danger.Map.SetDangerous(danger.Tile(15, 13), true);
        danger.Battle.SetupAmbush(danger.Alien, dangerMemory);
        Assert.Equal((BattleActionType.Walk, At(14, 4)), (dangerMemory.AmbushAction.Type, dangerMemory.AmbushAction.Target));

        // A window at the farther node adds 25 to its score, which lifts it over the nearer node's.
        var window = Walled(out var windowMemory);
        var pathfinder = new BattlePathfinder(window.Battle, window.Rules);
        pathfinder.Calculate(window.Alien, At(14, 4), BattleActionMove.Normal);
        var far = pathfinder.TotalTimeUnitCost;
        pathfinder.Calculate(window.Alien, At(15, 13), BattleActionMove.Normal);
        var near = pathfinder.TotalTimeUnitCost;
        Assert.True(100 - far < 100 - near && 125 - far >= 100 - near, $"{far} {near}");
        window.Put(14, 4, 0, BattleTilePart.NorthWall, LowWall);
        window.Battle.SetupAmbush(window.Alien, windowMemory);
        Assert.Equal((BattleActionType.Walk, At(14, 4)), (windowMemory.AmbushAction.Type, windowMemory.AmbushAction.Target));
    }

    // ---- findFirePoint ----

    [Fact]
    public void AFirePointIsATileTheUnitCanWalkToAndShootTheNearestKnownEnemyFromFacingIt()
    {
        var arena = Build();
        Spot(arena.Soldier);
        var memory = Reach(arena);
        arena.Battle.Random = new ScriptedDraws();
        Assert.True(arena.Battle.FindFirePoint(arena.Alien, memory));
        var attack = memory.AttackAction;
        Assert.Equal(BattleActionType.Walk, attack.Type);
        Assert.NotEqual(arena.Alien.RequiredPosition, attack.Target);
        Assert.InRange(Math.Max(Math.Abs(attack.Target.X - 15), Math.Abs(attack.Target.Y - 10)), 1, 5);
        Assert.Equal(BattleGeometry.DirectionTo(attack.Target, arena.Soldier.RequiredPosition), attack.FinalFacing);
    }

    [Fact]
    public void NoFirePointWithNoKnownEnemyNoReachableTileOrNoLineOfFire()
    {
        var blind = Build();
        var blindMemory = Reach(blind);
        Assert.False(blind.Battle.FindFirePoint(blind.Alien, blindMemory));

        var stuck = Build();
        Spot(stuck.Soldier);
        var stuckMemory = Reach(stuck);
        stuckMemory.ReachableWithAttack = [];
        stuck.Battle.Random = new ScriptedDraws();
        Assert.False(stuck.Battle.FindFirePoint(stuck.Alien, stuckMemory));
        Assert.Equal(BattleActionType.Rethink, stuckMemory.AttackAction.Type);

        // The soldier is walled in on every side, so no tile has a line of fire to him.
        var walled = Build();
        Spot(walled.Soldier);
        foreach (var (x, y) in new[] { (9, 9), (10, 9), (11, 9), (9, 10), (11, 10), (9, 11), (10, 11), (11, 11) }) walled.Put(x, y, 0, BattleTilePart.ObjectPart, Wall);
        var walledMemory = Reach(walled);
        walled.Battle.Random = new ScriptedDraws();
        Assert.False(walled.Battle.FindFirePoint(walled.Alien, walledMemory));
    }

    [Fact]
    public void TheExtendedFireModeChoiceScalesTheScoreOfATileByHowMuchCloserItBringsAWeaponOutOfRange()
    {
        // A range of 2: the soldier at 5 tiles is out of range. Tiles nearer him score more; without the option (or for a unit that waits) the nearest-to-the-alien tile wins by time units.
        const string Gun = "tuSnap: 20\naccuracySnap: 100\nmaxRange: 2";
        // With 15 time units no tile passes 125 by itself, so the plain search takes the best tile by time units left.
        static BattlePosition Find(string global, string unitExtra)
        {
            var arena = Build(gun: Gun, global: global, unitExtra: unitExtra);
            arena.Alien.TimeUnits = 15;
            Spot(arena.Soldier);
            var memory = Reach(arena);
            memory.AttackAction.Weapon = GunFor(arena.Battle, arena.Alien);
            arena.Battle.Random = new ScriptedDraws();
            Assert.True(arena.Battle.FindFirePoint(arena.Alien, memory));
            return memory.AttackAction.Target;
        }

        var plain = Find("", "");
        var extended = Find("ai: {extendedFireModeChoice: true}", "");
        // The scaled score of a tile nearer the soldier passes the fast pass, so the extended search takes one nearer him than the plain search's best.
        Assert.NotEqual(plain, extended);
        Assert.True(extended.X < plain.X, $"{extended} {plain}");
        // A unit that waits outside its weapon's range keeps the plain scores.
        Assert.Equal(plain, Find("ai: {extendedFireModeChoice: true}", "    waitIfOutsideWeaponRange: true\n"));
    }

    [Fact]
    public void AFirePointOutsideTheEnemysViewSectorScoresTenMoreAndOver125EndsTheSearchAtOnce()
    {
        // Two tiles at the same distance from the unit and from the soldier, who faces north: only the one to the south is outside his view. With 30 time units the south tile
        // wins by its bonus of ten; with 60 the north tile is first and already scores over 125, so the search ends there.
        foreach (var (timeUnits, expected) in new[] { (30, At(15, 15)), (60, At(15, 5)) })
        {
            var arena = Build();
            arena.Stand(arena.Soldier, 10, 10, 0);
            arena.Alien.TimeUnits = timeUnits;
            Spot(arena.Soldier);
            var memory = Reach(arena);
            memory.ReachableWithAttack = [arena.Tile(15, 5), arena.Tile(15, 15)];
            arena.Battle.Random = new ScriptedDraws();
            Assert.True(arena.Battle.FindFirePoint(arena.Alien, memory));
            Assert.True(expected == memory.AttackAction.Target, $"{timeUnits}: {memory.AttackAction.Target}");
        }
    }

    [Fact]
    public void AFirePointWithFewerSpottersScoresMoreAndOnlySpottersWithinTwentyTilesOfTheTileCount()
    {
        // The soldier is 20 tiles north of the unit. Of two tiles 3 tiles north and south of it, only the northern one is within 20 tiles of him, so he counts as a spotter there
        // and it scores ten less. The northern one is first in the search, so it wins only if the penalty is not applied. With 15 time units neither reaches the 125 pass.
        var arena = Build();
        arena.Stand(arena.Alien, 15, 20, 6);
        arena.Stand(arena.Soldier, 15, 0, 4);
        arena.Alien.TimeUnits = 15;
        Spot(arena.Soldier);
        var memory = Reach(arena);
        memory.ReachableWithAttack = [arena.Tile(15, 17), arena.Tile(15, 23)];
        Assert.Equal((1, 0), (arena.Battle.AiSpottingUnits(arena.Alien, At(15, 17)), arena.Battle.AiSpottingUnits(arena.Alien, At(15, 23))));
        arena.Battle.Random = new ScriptedDraws();
        Assert.True(arena.Battle.FindFirePoint(arena.Alien, memory));
        Assert.Equal(At(15, 23), memory.AttackAction.Target);
    }

    // ---- setupAttack ----

    private sealed class Attacks : IClassicAiAttacks
    {
        public List<string> Calls { get; } = [];

        public bool Psi { get; set; }

        public bool Sniper { get; set; }

        public bool PsiAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory)
        {
            Calls.Add("Psi");
            return Psi;
        }

        public void WayPointAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => Calls.Add("WayPoint");

        public bool SniperAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory)
        {
            Calls.Add("Sniper");
            return Sniper;
        }

        public void SelectMeleeOrRanged(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => Calls.Add("Choose");

        public void GrenadeAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => Calls.Add("Grenade");

        public void MeleeAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => Calls.Add("Melee");

        public void ProjectileAction(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => Calls.Add("Projectile");
    }

    [Fact]
    public void TheAttackAsksPsiFirstThenTheBlasterOrTheSniperForKnownEnemiesAndStopsAtAPsiAttack()
    {
        var arena = Build();
        Spot(arena.Soldier);
        var memory = Reach(arena);
        memory.KnownEnemies = 1;
        var attacks = new Attacks { Psi = true };
        arena.Battle.SetupAttack(arena.Alien, memory, attacks);
        Assert.Equal(["Psi"], attacks.Calls);

        attacks.Calls.Clear();
        attacks.Psi = false;
        memory.Blaster = true;
        arena.Battle.SetupAttack(arena.Alien, memory, attacks);
        Assert.Equal(["Psi", "WayPoint"], attacks.Calls);

        // A unit with a sniper percentage of 100 snipes: a sniper action that chose an attack skips the visible targets.
        var sniper = Build(unitExtra: "    sniper: 100\n");
        Spot(sniper.Soldier);
        var sniperMemory = Reach(sniper);
        sniperMemory.KnownEnemies = 1;
        sniperMemory.Rifle = true;
        var sniperAttacks = new Attacks { Sniper = true };
        sniper.Battle.Random = new ScriptedDraws();
        sniper.Battle.SetupAttack(sniper.Alien, sniperMemory, sniperAttacks);
        Assert.Equal(["Psi", "Sniper"], sniperAttacks.Calls);
        sniperAttacks.Calls.Clear();
        sniperAttacks.Sniper = false;
        sniper.Battle.SetupAttack(sniper.Alien, sniperMemory, sniperAttacks);
        Assert.Equal(["Psi", "Sniper", "Projectile"], sniperAttacks.Calls);

        // A sniper percentage of 0 never snipes (the draw cannot succeed), so the visible targets are attacked at once.
        var steady = Build(unitExtra: "    sniper: 0\n");
        Spot(steady.Soldier);
        var steadyMemory = Reach(steady);
        steadyMemory.KnownEnemies = 1;
        steadyMemory.Rifle = true;
        var steadyAttacks = new Attacks { Sniper = true };
        steady.Battle.Random = new ScriptedDraws();
        steady.Battle.SetupAttack(steady.Alien, steadyMemory, steadyAttacks);
        Assert.Equal(["Psi", "Projectile"], steadyAttacks.Calls);
    }

    [Fact]
    public void WhatTheUnitSeesIsAttackedByTheChoiceTheGrenadeTheMeleeAndTheShotAndAnUnsetAttackLooksForAFirePoint()
    {
        var arena = Build();
        Spot(arena.Soldier);
        var memory = Reach(arena);
        (memory.Melee, memory.Rifle, memory.Grenade) = (true, true, true);
        var attacks = new Attacks();
        // Nothing is set up and the side is not spotted, but the draw of 3 is above the aggression of 1: a fire point is looked for and found (the walk).
        arena.Alien.Aggression = 1;
        arena.Battle.Random = new ScriptedDraws(3);
        arena.Battle.SetupAttack(arena.Alien, memory, attacks);
        // No enemy known: no psi, no sniper.
        Assert.Equal(["Choose", "Grenade", "Melee", "Projectile"], attacks.Calls);
        Assert.Equal(BattleActionType.Walk, memory.AttackAction.Type);

        // The choice is only for a unit with both a melee and a ranged weapon.
        var armed = Build();
        Spot(armed.Soldier);
        var armedMemory = Reach(armed);
        (armedMemory.Melee, armedMemory.Grenade) = (true, true);
        var armedAttacks = new Attacks();
        armed.Battle.Random = new ScriptedDraws();
        armed.Battle.SetupAttack(armed.Alien, armedMemory, armedAttacks);
        Assert.Equal(["Grenade", "Melee"], armedAttacks.Calls);

        // Not spotted and not lucky (a draw of 0 is not above an aggression of 0): no fire point, the attack is a rethink.
        var calm = Build();
        Spot(calm.Soldier);
        var calmMemory = Reach(calm);
        calm.Alien.Aggression = 0;
        calm.Battle.Random = new ScriptedDraws();
        calm.Battle.SetupAttack(calm.Alien, calmMemory, new Attacks());
        Assert.Equal(BattleActionType.Rethink, calmMemory.AttackAction.Type);

        // Spotted: the fire point is looked for whatever the aggression.
        var spotted = Build();
        Spot(spotted.Soldier);
        var spottedMemory = Reach(spotted);
        (spotted.Alien.Aggression, spottedMemory.SpottingEnemies) = (0, 1);
        spotted.Battle.Random = new ScriptedDraws();
        spotted.Battle.SetupAttack(spotted.Alien, spottedMemory, new Attacks());
        Assert.Equal(BattleActionType.Walk, spottedMemory.AttackAction.Type);
    }

    // ---- getNodeOfBestEfficacy ----

    [Fact]
    public void TheNodeOfBestEfficacyIsOneAnExplosionWouldCatchMoreThanTwoOpposingUnitsAt()
    {
        var arena = Build();
        // Node 0 is 8 tiles away; the soldier and two more of his side stand within 4 of it (off the line from the alien), not yet known to the alien.
        Nodes(arena, Node(0, 23, 10), Node(1, 5, 25));
        // A floor with a loft in its lowest layer: the throw's target is the floor voxel.
        arena.Put(23, 10, 0, BattleTilePart.Floor, Sturdy);
        arena.Stand(arena.Soldier, 22, 12, 6);
        var second = Extra(arena, 960, BattleFaction.Player, 24, 12);
        var third = Extra(arena, 961, BattleFaction.Player, 23, 12);
        // Units not spotted within the intelligence do not count.
        Assert.False(arena.Battle.NodeOfBestEfficacy(arena.Alien, new BattleAiAction(arena.Alien, 1), 4));
        foreach (var unit in new[] { arena.Soldier, second, third }) Spot(unit);
        var action = new BattleAiAction(arena.Alien, 1);
        Assert.True(arena.Battle.NodeOfBestEfficacy(arena.Alien, action, 4));
        Assert.Equal(At(23, 10), action.Target);
        // A node inside the radius of the unit's distance is no target.
        Assert.False(arena.Battle.NodeOfBestEfficacy(arena.Alien, new BattleAiAction(arena.Alien, 1), 9));

        // A friend caught there takes two points off: three opposing units less two is one.
        Extra(arena, 962, BattleFaction.Hostile, 23, 9);
        Assert.False(arena.Battle.NodeOfBestEfficacy(arena.Alien, new BattleAiAction(arena.Alien, 1), 4));

        // A civilian counts the hostile units as its enemies and the other sides as friends: three hostile units known to its side are three points; one soldier there takes two off.
        var civilian = Build();
        Nodes(civilian, Node(0, 23, 10));
        civilian.Put(23, 10, 0, BattleTilePart.Floor, Sturdy);
        var neutral = Extra(civilian, 970, BattleFaction.Neutral, 15, 12);
        civilian.Stand(civilian.Alien, 22, 12, 6);
        var others = new[] { civilian.Alien, Extra(civilian, 971, BattleFaction.Hostile, 24, 12), Extra(civilian, 972, BattleFaction.Hostile, 23, 12) };
        foreach (var unit in others) unit.TurnsSinceSpotted[(int)BattleFaction.Neutral] = 0;
        Assert.True(civilian.Battle.NodeOfBestEfficacy(neutral, new BattleAiAction(neutral, 1), 4));
        civilian.Stand(civilian.Soldier, 23, 9, 6);
        Assert.False(civilian.Battle.NodeOfBestEfficacy(neutral, new BattleAiAction(neutral, 1), 4));
    }

    [Fact]
    public void TheEscapeAndAmbushThroughTheSeamForwardToTheBattle()
    {
        var arena = Walled(out var memory);
        memory.SpottingEnemies = 1;
        arena.Battle.Random = new ScriptedDraws();
        var moves = new ClassicAiMoves(new NoAttacks());
        moves.SetupAmbush(arena.Battle, arena.Alien, memory);
        Assert.Equal((BattleActionType.Walk, At(15, 13)), (memory.AmbushAction.Type, memory.AmbushAction.Target));
        moves.SetupEscape(arena.Battle, arena.Alien, memory);
        Assert.Equal(BattleActionType.Walk, memory.EscapeAction.Type);
        Assert.True(memory.EscapeTimeUnits > 0);
    }

    [Fact]
    public void TheMovesThroughTheSeamForwardToTheBattleAndTheUnportedAttacksRefuse()
    {
        var arena = Build();
        Nodes(arena, Node(0, 15, 12), Node(1, 5, 5));
        var memory = Reach(arena);
        arena.Battle.Random = new ScriptedDraws();
        var moves = new ClassicAiMoves(new NoAttacks());
        moves.SetupPatrol(arena.Battle, arena.Alien, memory);
        Assert.Equal(BattleActionType.Walk, memory.PatrolAction.Type);
        Assert.False(moves.FindFirePoint(arena.Battle, arena.Alien, memory));
        // Nothing known and nothing seen: no attack was asked for, and the aggression draw finds no fire point.
        moves.SetupAttack(arena.Battle, arena.Alien, memory);
        memory.KnownEnemies = 1;
        Assert.Throws<NotSupportedException>(() => moves.SetupAttack(arena.Battle, arena.Alien, memory));
    }
}
