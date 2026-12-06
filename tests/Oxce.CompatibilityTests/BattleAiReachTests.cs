using Oxce.Formats.Terrain;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleDamageTests;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleTestTerrain;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S21: the brutal AI's reach and cover helpers (<c>getMaxTU</c>, <c>getEnergyRecovery</c>, <c>getReachableBy</c>, <c>getSmokeFearMap</c>,
/// <c>getClosestSpawnTileId</c>, <c>getPositionsOnPathTo</c>, <c>clearSight</c>, <c>quickLineOfFire</c>, <c>isPositionVisibleToEnemy</c>, <c>getCoverValue</c>,
/// <c>highestCoverInRange</c>, <c>isNextToDoor</c>, <c>isAvoidMines</c>, <c>isCheatOnMovement</c>, <c>isEnemy</c>, <c>isAlly</c>, <c>isAnyMovementPossible</c>) on the flat
/// arena of the damage tests: the soldier at (10, 10), the alien at (15, 10) with 60 time units and energy, an object that stops light of 10 and one that is a start point.
/// </summary>
public sealed class BattleAiReachTests
{
    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    private static int RecordCount()
    {
        var files = new Dictionary<string, byte[]>();
        Terrain(files);
        return files["TERRAIN/TESTSET.MCD"].Length / McdTerrainCodec.RecordSize;
    }

    /// <summary>A floor that is a start point (special type 1), an object that stops light of 10 and walking, and the two walls that block a blast.</summary>
    private static readonly int StartFloor = RecordCount();

    private static readonly int HeavyBarrier = StartFloor + 1;

    /// <summary>A wall that stops sight and blocks a blast of 100.</summary>
    private static readonly int SightAndBlastWall = StartFloor + 2;

    /// <summary>A wall that lets sight through and blocks a blast of 100.</summary>
    private static readonly int BlastOnlyWall = StartFloor + 3;

    private static void WithExtras(Dictionary<string, byte[]> files)
    {
        Terrain(files);
        files["TERRAIN/TESTSET.MCD"] = [.. files["TERRAIN/TESTSET.MCD"], .. Record((39, 4), (40, 4), (41, 4), (59, 1)), .. Record((31, 1), (51, 10), (39, 255), (40, 255), (41, 255)),
            .. Record((31, 1), (43, 100)), .. Record((43, 100))];
    }

    private static Arena Build(string global = "", string alienExtra = "", string unitExtra = "", string soldierExtra = "", bool brutal = false, Action<Dictionary<string, byte[]>>? terrain = null,
        bool big = false)
    {
        var arena = Duel(global: global, alienExtra: alienExtra, soldierExtra: soldierExtra, unitExtra: unitExtra, terrain: terrain ?? WithExtras,
            more: big ? (Func<string, string>)(rules => Replaced(rules, "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n", "  - type: ALIEN\n    armor: VEHICLE_ARMOR\n")) : null);
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = brutal } };
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, Strength = 200 };
        arena.Alien.TimeUnits = 60;
        arena.Alien.Energy = 60;
        arena.Battle.ResetVisibilityCache();
        // The first turn's sight has spotted both sides; start from nothing known.
        foreach (var unit in arena.Battle.Units) Array.Fill(unit.TileLastSpottedBy, -1);
        return arena;
    }

    /// <summary>The alien's side last saw the soldier at the tile.</summary>
    private static void KnowSoldierAt(Arena arena, int x, int y) =>
        arena.Soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(x, y);

    private static IReadOnlyList<BattleReachableNode> Nodes(Arena arena, BattleUnit? unit = null, BattlePosition? from = null) =>
        arena.Battle.AiPathfinder.FindReachableNodes(unit ?? arena.Alien, new BattleActionCost(unit ?? arena.Alien), false, from).Nodes;

    private static BattleUnit Extra(Arena arena, int id, BattleFaction faction, int x, int y, int size = 1)
    {
        var unit = new BattleUnit(id, faction, BattleController.Ai)
        {
            Stats = arena.Alien.Stats,
            ArmorId = arena.Alien.ArmorId,
            ArmorSize = size,
            UnitType = arena.Alien.UnitType,
            Health = 100,
            MovementType = 0,
        };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, At(x, y));
        unit.SetDirection(6);
        Array.Fill(unit.TurnsSinceSpotted, (byte)255);
        return unit;
    }

    private sealed class SoldierBonusLink : IBattleCampaignLink
    {
        public int MissionCount => 0;

        public int Difficulty => 0;

        public BattleSoldierDescription? DescribeSoldier(int soldierId) => null;

        public BattleSoldier? SoldierOf(int soldierId) => new("STR_SOLDIER",
            new SoldierPersonalState("Test", "", 0, 1, 3, 2, "STR_NONE_UC", new Dictionary<string, short>(), new Dictionary<string, short>())
            {
                IsLeeroyJenkins = false,
                TransformationBonuses = new Dictionary<string, int> { ["BONUS_TEST"] = 1 },
            });

        public void KillSoldier(int soldierId, BattleUnitKillSnapshot cause)
        {
        }
    }

    // ---- getMaxTU and getEnergyRecovery ----

    [Fact]
    public void TheMaximumTimeUnitsAreCutByEncumbranceAndByTheLeftLegsWoundsCountedTwice()
    {
        var arena = Build();
        var alien = arena.Alien;
        Assert.Equal(60, arena.Battle.MaxTimeUnitsOf(alien));
        // Each wound of the left leg takes 20 percent (the reference adds that leg twice), the right leg's none.
        alien.FatalWounds[5] = 1;
        Assert.Equal(48, arena.Battle.MaxTimeUnitsOf(alien));
        alien.FatalWounds[5] = 2;
        Assert.Equal(36, arena.Battle.MaxTimeUnitsOf(alien));
        alien.FatalWounds[5] = 0;
        alien.FatalWounds[4] = 3;
        Assert.Equal(60, arena.Battle.MaxTimeUnitsOf(alien));
        alien.FatalWounds[4] = 0;

        // A unit that carries more than its strength is cut by the share its strength is of the load.
        for (var i = 0; i < 8; i++) arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = alien.Id, Slot = "STR_BELT" });
        var weight = BattleState.ArmorOf(arena.Rules, alien).Weight + arena.Battle.InventoryOf(alien).Sum(static item => item.Rule.Weight);
        Assert.InRange(weight, 5, 1000);
        alien.Stats = alien.Stats with { Strength = 4 };
        Assert.Equal((int)(4f / weight * 60), arena.Battle.MaxTimeUnitsOf(alien));
        Assert.True(arena.Battle.MaxTimeUnitsOf(alien) < 60);
        alien.FatalWounds[5] = 1;
        var cut = (int)(4f / weight * 60);
        Assert.Equal(cut - cut * 20 / 100, arena.Battle.MaxTimeUnitsOf(alien));

        // A unit that is out has none.
        alien.Status = BattleUnitStatus.Unconscious;
        Assert.Equal(0, arena.Battle.MaxTimeUnitsOf(alien));
    }

    [Fact]
    public void TheEnergyRecoveryIsTheSoldiersBonusesAndTheAiUnitsOwnArmor()
    {
        var arena = Build(global: "soldierBonuses:\n  - name: BONUS_TEST\n    recovery: {energy: {flatOne: 4}}\n", alienExtra: "    recovery: {energy: {flatOne: 3}}\n");
        // The alien's armor reads: the soldier asked about has no armor bonus of its own that counts, and with no link it has no soldier bonus.
        Assert.Equal(3, arena.Battle.EnergyRecoveryOf(arena.Alien, arena.Soldier));
        Assert.Equal(3, arena.Battle.EnergyRecoveryOf(arena.Alien, arena.Alien));
        arena.Battle.CampaignLink = new SoldierBonusLink();
        Assert.Equal(7, arena.Battle.EnergyRecoveryOf(arena.Alien, arena.Soldier));
        // A unit with no soldier has the armor's alone, still the AI unit's.
        Assert.Equal(3, arena.Battle.EnergyRecoveryOf(arena.Alien, arena.Alien));
    }

    [Fact]
    public void TheEnergyRecoveryScriptRunsOnTheAiUnitsArmorForTheUnitAskedAbout()
    {
        // AIModule::getEnergyRecovery: the armor script is the AI unit's, and it reads the unit asked about (a script of the soldier's own armor does not run).
        var arena = Build(alienExtra: "    recovery: {energy: \"unit.getId bonus; add bonus 100; return bonus;\"}\n", soldierExtra: "    recovery: {energy: \"set bonus 1; return bonus;\"}\n");
        Assert.Equal(arena.Soldier.Id + 100, arena.Battle.EnergyRecoveryOf(arena.Alien, arena.Soldier));
        Assert.Equal(arena.Alien.Id + 100, arena.Battle.EnergyRecoveryOf(arena.Alien, arena.Alien));
        Assert.Equal(1, arena.Battle.EnergyRecoveryOf(arena.Soldier, arena.Alien));
    }

    // ---- isCheatOnMovement, isAvoidMines ----

    [Fact]
    public void AUnitCheatsOnMovementByTheHostileOptionOrItsRulesFlag()
    {
        var arena = Build();
        Assert.False(arena.Battle.CheatsOnMovement(arena.Alien));
        arena.Battle.Options = arena.Battle.Options with { AiCheatMode = 1 };
        Assert.True(arena.Battle.CheatsOnMovement(arena.Alien));
        Assert.False(arena.Battle.CheatsOnMovement(arena.Soldier));
        var flagged = Build(unitExtra: "    isCheatOnMovement: true\n");
        Assert.True(flagged.Battle.CheatsOnMovement(flagged.Alien));
        Assert.False(flagged.Battle.CheatsOnMovement(flagged.Soldier));
    }

    [Fact]
    public void ABrutalUnitAvoidsMinesByTheOptionAndAnXcomUnitUnderTheAiAlwaysDoesButNotALeeroyOrAConvertedUnit()
    {
        var arena = Build(brutal: true);
        arena.Battle.CampaignLink = new SoldierBonusLink();
        Assert.True(arena.Battle.IsAvoidMines(arena.Alien));
        arena.Battle.Options = new BattleOptions { AvoidMines = false, Pathing = new BattlePathingOptions { BrutalAi = true, AutoCombat = true, AutoCombatControlPerUnit = false } };
        Assert.False(arena.Battle.IsAvoidMines(arena.Alien));
        Assert.True(arena.Battle.IsAvoidMines(arena.Soldier));
        // A unit that changed sides, and one that is not brutal, do not.
        arena.Soldier.Faction = BattleFaction.Hostile;
        Assert.False(arena.Battle.IsAvoidMines(arena.Soldier));
        arena.Soldier.Faction = BattleFaction.Player;
        arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = false } };
        Assert.False(arena.Battle.IsAvoidMines(arena.Alien));
        var leeroy = Build(brutal: true, unitExtra: "    isLeeroyJenkins: true\n");
        Assert.False(leeroy.Battle.IsAvoidMines(leeroy.Alien));
    }

    // ---- isEnemy and isAlly ----

    [Fact]
    public void ASideIsEnemyToTheSidesItFightsAndAMindControlledUnitCountsAsItsOriginalSide()
    {
        var arena = Build();
        var civilian = Extra(arena, 960, BattleFaction.Neutral, 20, 20);
        var friend = Extra(arena, 961, BattleFaction.Hostile, 21, 20);
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        Assert.Equal([true, true, false, false], new[] { BattleState.IsAiEnemy(alien, soldier), BattleState.IsAiEnemy(alien, civilian), BattleState.IsAiEnemy(alien, friend), BattleState.IsAiEnemy(alien, alien) });
        Assert.Equal([false, false, true, true], new[] { BattleState.IsAiAlly(alien, soldier), BattleState.IsAiAlly(alien, civilian), BattleState.IsAiAlly(alien, friend), BattleState.IsAiAlly(alien, alien) });
        // The civilians and X-COM fight the aliens only (and are allies of each other).
        Assert.Equal([true, false, true], new[] { BattleState.IsAiEnemy(civilian, alien), BattleState.IsAiEnemy(civilian, soldier), BattleState.IsAiEnemy(soldier, friend) });
        Assert.Equal([false, true], new[] { BattleState.IsAiAlly(civilian, alien), BattleState.IsAiAlly(soldier, civilian) });
        // A soldier the aliens mind controlled is the alien's ally by side but still an enemy of an alien by its original side; an alien X-COM controls is an enemy of X-COM
        // by its original side and its ally by side.
        soldier.Faction = BattleFaction.Hostile;
        Assert.True(BattleState.IsAiEnemy(alien, soldier));
        Assert.True(BattleState.IsAiAlly(alien, soldier));
        soldier.Faction = BattleFaction.Player;
        alien.Faction = BattleFaction.Player;
        Assert.Equal(BattleFaction.Hostile, alien.OriginalFaction);
        Assert.True(BattleState.IsAiEnemy(soldier, alien));
        Assert.True(BattleState.IsAiAlly(soldier, alien));
        alien.Faction = BattleFaction.Hostile;
        // A unit the AI ignores is no enemy.
        var ignored = Build(unitExtra: "    ignoredByAI: true\n");
        Assert.False(BattleState.IsAiEnemy(ignored.Soldier, ignored.Alien));
    }

    // ---- getReachableBy ----

    [Fact]
    public void AnAlliesReachIsFoundFromWhereItStandsAndKeptForTheSameStartAndKind()
    {
        var arena = Build();
        var alien = arena.Alien;
        var reach = arena.Battle.ReachableBy(alien, alien, out var ranOut);
        Assert.NotEmpty(reach);
        Assert.Equal(60, reach[alien.RequiredPosition]);
        // The keys are in the reference's order: X, then Y, then Z; the time units left are what the unit has less the cost.
        Assert.Equal(reach.Keys.OrderBy(static p => p.X).ThenBy(static p => p.Y).ThenBy(static p => p.Z), reach.Keys);
        var nodes = Nodes(arena);
        Assert.Equal(nodes.Count, reach.Count);
        Assert.All(nodes, node => Assert.Equal(60 - node.Cost.Time, reach[node.Position]));
        Assert.True(reach[At(16, 10)] < 60);
        // Asked again, with other time units, it is the same answer (the key is the start and the kind); asked to recalculate, it is new.
        alien.TimeUnits = 20;
        Assert.Same(reach, arena.Battle.ReachableBy(alien, alien, out _));
        var recalculated = arena.Battle.ReachableBy(alien, alien, out _, forceRecalculation: true);
        Assert.NotSame(reach, recalculated);
        Assert.Equal(20, recalculated[alien.RequiredPosition]);
        Assert.True(recalculated.Count < reach.Count);
        // The kind (maximum time units or what it has) is part of the key, and the maximum is the unit's own maximum.
        var maximum = arena.Battle.ReachableBy(alien, alien, out _, useMaxTimeUnits: true);
        Assert.Equal(60, maximum[alien.RequiredPosition]);
        Assert.Equal(reach.Count, maximum.Count);
        // A new start is a new search.
        arena.Stand(alien, 5, 5, 6);
        Assert.Equal(20, arena.Battle.ReachableBy(alien, alien, out _, useMaxTimeUnits: false)[At(5, 5)]);
    }

    [Fact]
    public void AnEnemysReachStartsWhereItWasLastSeenOrWhereItIsWhenTheAiCheatsAndAUnitNeverSeenReachesNothing()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        Assert.Empty(arena.Battle.ReachableBy(alien, soldier, out _));
        KnowSoldierAt(arena, 3, 4);
        var seen = arena.Battle.ReachableBy(alien, soldier, out _, useMaxTimeUnits: true);
        // From the tile it was last seen on with its own time units (the soldier of the arena has no more than its maximum).
        Assert.True(seen.ContainsKey(At(3, 4)));
        var maximum = arena.Battle.MaxTimeUnitsOf(soldier);
        Assert.Equal((maximum, true), (seen[At(3, 4)], seen[At(10, 10)] < maximum));
        // A cheating AI knows where it is (a new search: the start is part of the key).
        arena.Battle.Options = arena.Battle.Options with { AiCheatMode = 1 };
        var cheat = arena.Battle.ReachableBy(alien, soldier, out _, useMaxTimeUnits: true);
        Assert.Equal((maximum, true), (cheat[At(10, 10)], cheat[At(3, 4)] < maximum));
    }

    [Fact]
    public void ATileWithNoFloorIsLeftOutOfTheReachUnlessAskedForAndATimeUnitShortageIsReported()
    {
        var arena = Build();
        var alien = arena.Alien;
        arena.Clear(17, 10, 0, BattleTilePart.Floor);
        var pruned = arena.Battle.ReachableBy(alien, alien, out _, forceRecalculation: true, pruneAirTiles: true);
        var kept = arena.Battle.ReachableBy(alien, alien, out _, forceRecalculation: true);
        Assert.False(pruned.ContainsKey(At(17, 10)));
        Assert.True(kept.ContainsKey(At(17, 10)));
        Assert.Equal(kept.Count - 1, pruned.Count);
        // With few time units a step is refused for its cost, and that is reported; a unit nothing lets step does not run out of anything.
        alien.TimeUnits = 9;
        arena.Battle.ReachableBy(alien, alien, out var ranOut, forceRecalculation: true);
        Assert.True(ranOut);
        var boxed = Build();
        for (var x = 14; x <= 16; x++)
            for (var y = 9; y <= 11; y++)
                if (x != 15 || y != 10) boxed.Put(x, y, 0, BattleTilePart.ObjectPart, HeavyBarrier);
        boxed.Alien.TimeUnits = 9;
        Assert.Equal([boxed.Alien.RequiredPosition], boxed.Battle.ReachableBy(boxed.Alien, boxed.Alien, out var stuck).Keys);
        Assert.False(stuck);
        // The reported flag comes back with the kept answer.
        alien.TimeUnits = 9;
        arena.Battle.ReachableBy(alien, alien, out _, forceRecalculation: true);
        arena.Battle.ReachableBy(alien, alien, out var again);
        Assert.True(again);
    }

    // ---- getSmokeFearMap, getClosestSpawnTileId, getPositionsOnPathTo, isAnyMovementPossible ----

    [Fact]
    public void TheSmokeFearMapHoldsEveryTileWithSmokeByPosition()
    {
        var arena = Build();
        Assert.Empty(arena.Battle.SmokeFearMap());
        arena.Map.SetSmoke(arena.Tile(3, 4), 5);
        arena.Map.SetSmoke(arena.Tile(3, 2), 9);
        arena.Map.SetSmoke(arena.Tile(1, 9, 1), 1);
        Assert.Equal([(At(1, 9, 1), 1), (At(3, 2), 9), (At(3, 4), 5)], arena.Battle.SmokeFearMap().Select(static pair => (pair.Key, pair.Value)));
    }

    [Fact]
    public void TheClosestSpawnTileIsTheFirstNodeThatIsAStartPointNoOneLastSawAUnitOn()
    {
        var arena = Build();
        var nodes = Nodes(arena);
        Assert.Equal(-1, arena.Battle.ClosestSpawnTile(arena.Alien, nodes));
        arena.Put(13, 10, 0, BattleTilePart.Floor, StartFloor);
        arena.Put(12, 10, 0, BattleTilePart.Floor, StartFloor);
        // The nodes go from the cheapest: the near start point first.
        Assert.Equal(arena.Tile(13, 10), arena.Battle.ClosestSpawnTile(arena.Alien, nodes));
        // A tile the alien's side last saw a unit on is not one, unless that unit is out.
        KnowSoldierAt(arena, 13, 10);
        Assert.Equal(arena.Tile(12, 10), arena.Battle.ClosestSpawnTile(arena.Alien, nodes));
        arena.Soldier.Status = BattleUnitStatus.Dead;
        Assert.Equal(arena.Tile(13, 10), arena.Battle.ClosestSpawnTile(arena.Alien, nodes));
    }

    [Fact]
    public void ThePositionsOnThePathGoFromTheTargetBackToButNotIncludingTheStart()
    {
        var arena = Build();
        var nodes = Nodes(arena);
        Assert.Equal([At(17, 10), At(16, 10)], arena.Battle.PositionsOnPathTo(At(17, 10), nodes));
        Assert.Empty(arena.Battle.PositionsOnPathTo(At(15, 10), nodes));
        Assert.Empty(arena.Battle.PositionsOnPathTo(At(100, 100), nodes));
        Assert.Empty(arena.Battle.PositionsOnPathTo(At(5, 5), nodes.Take(3).ToArray()));
        // Given a list, the positions are added to it; a new list of nodes (from another start) gives its own path.
        var into = new List<BattlePosition> { At(0, 0) };
        arena.Battle.PositionsOnPathTo(At(16, 10), nodes, into);
        Assert.Equal([At(0, 0), At(16, 10)], into);
        var other = Nodes(arena, arena.Soldier);
        Assert.Equal([At(8, 10), At(9, 10)], arena.Battle.PositionsOnPathTo(At(8, 10), other));
        Assert.Equal([At(17, 10), At(16, 10)], arena.Battle.PositionsOnPathTo(At(17, 10), nodes));
    }

    [Fact]
    public void AnyMovementIsPossibleUnlessEveryNeighbourIsBlocked()
    {
        var arena = Build();
        Assert.True(arena.Battle.IsAnyMovementPossible(arena.Alien));
        for (var x = 14; x <= 16; x++)
            for (var y = 9; y <= 11; y++)
                if (x != 15 || y != 10) arena.Put(x, y, 0, BattleTilePart.ObjectPart, HeavyBarrier);
        Assert.False(arena.Battle.IsAnyMovementPossible(arena.Alien));
    }

    [Fact]
    public void TheTurnCostTowardsAPositionCanStartFromAnotherTile()
    {
        var arena = Build();
        var alien = arena.Alien;
        alien.SetDirection(6);
        // The reference reads the facing a unit has in a strafe, which is -1 outside one: the turn counted is from that.
        var turn = BattleState.ArmorOf(arena.Rules, alien).TurnCost;
        Assert.Equal(-1, alien.FaceDirection);
        Assert.Equal(3 * turn, arena.Battle.TurnCostTowards(alien, At(20, 10)));
        Assert.Equal(3 * turn, arena.Battle.TurnCostTowards(alien, At(20, 10), At(10, 10)));
        // From another tile the same target lies west: direction 6 is 7 away from -1, which is 1 the other way round.
        Assert.Equal(1 * turn, arena.Battle.TurnCostTowards(alien, At(20, 10), At(25, 10)));
    }

    // ---- clearSight, quickLineOfFire ----

    [Fact]
    public void ThereIsClearSightToATileWithNoUnitOnItAndNotThroughAnObjectOrToATileOutsideTheMap()
    {
        var arena = Build();
        Assert.True(arena.Battle.ClearSight(arena.Alien, At(14, 10), At(12, 12)));
        // The soldier stands at the target tile, so the line ends in a unit.
        Assert.False(arena.Battle.ClearSight(arena.Alien, At(14, 10), At(10, 10)));
        arena.Put(13, 10, 0, BattleTilePart.ObjectPart, Wall);
        Assert.False(arena.Battle.ClearSight(arena.Alien, At(14, 10), At(12, 10)));
        Assert.False(arena.Battle.ClearSight(arena.Alien, At(14, 10), At(100, 10)));
        Assert.False(arena.Battle.ClearSight(arena.Alien, At(-1, 10), At(12, 10)));
        // The AI's own unit does not stop it.
        Assert.True(arena.Battle.ClearSight(arena.Alien, At(15, 10), At(15, 14)));
    }

    [Fact]
    public void ALineOfFireNeedsTheFirstThingMetToBeTheTargetUnitOrWhenAskedAFriendOfIt()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        Assert.True(arena.Battle.QuickLineOfFire(alien, At(14, 10), soldier));
        // The AI's own unit is ignored at its own tile.
        Assert.True(arena.Battle.QuickLineOfFire(alien, At(15, 10), soldier));
        arena.Put(12, 10, 0, BattleTilePart.ObjectPart, Wall);
        Assert.False(arena.Battle.QuickLineOfFire(alien, At(14, 10), soldier));
        arena.Clear(12, 10, 0, BattleTilePart.ObjectPart);
        // A unit of X-COM on the way stops the line, unless a friend of the target is fine.
        var between = Extra(arena, 962, BattleFaction.Player, 12, 10);
        Assert.False(arena.Battle.QuickLineOfFire(alien, At(14, 10), soldier));
        Assert.True(arena.Battle.QuickLineOfFire(alien, At(14, 10), soldier, beOkayWithFriendOfTarget: true));
        // A friend of the AI's unit on the way is another thing: it stops the line too.
        between.Faction = BattleFaction.Hostile;
        Assert.False(arena.Battle.QuickLineOfFire(alien, At(14, 10), soldier, beOkayWithFriendOfTarget: true));
        arena.Battle.SetTile(between, At(29, 27));
        Assert.True(arena.Battle.QuickLineOfFire(alien, At(14, 10), soldier));
        // An ally on the tile aimed from is ignored, and not in flee mode (where only the unit's own tile is).
        Extra(arena, 963, BattleFaction.Hostile, 14, 9);
        Assert.True(arena.Battle.QuickLineOfFire(alien, At(14, 9), soldier));
        Assert.False(arena.Battle.QuickLineOfFire(alien, At(14, 9), soldier, fleeMode: true));
        Assert.True(arena.Battle.QuickLineOfFire(alien, At(15, 10), soldier, fleeMode: true));
        // A tile outside the map has no line.
        Assert.False(arena.Battle.QuickLineOfFire(alien, At(-3, 10), soldier));
    }

    [Fact]
    public void TheLastLocationModeAimsAtWhereTheTargetWasLastSeen()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        Assert.False(arena.Battle.QuickLineOfFire(alien, At(14, 10), soldier, lastLocationMode: true));
        // Seen where it stands: the line reaches it. Seen elsewhere: no unit is there, so there is no line of fire.
        KnowSoldierAt(arena, 10, 10);
        Assert.True(arena.Battle.QuickLineOfFire(alien, At(14, 10), soldier, lastLocationMode: true));
        KnowSoldierAt(arena, 10, 12);
        Assert.False(arena.Battle.QuickLineOfFire(alien, At(14, 10), soldier, lastLocationMode: true));
        Assert.True(arena.Battle.QuickLineOfFire(alien, At(14, 10), soldier));
    }

    // ---- isPositionVisibleToEnemy ----

    [Fact]
    public void APositionIsVisibleToAnEnemyThatHasItAmongItsVisibleTilesOrInTileSightWhenAsked()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        arena.See();
        var inView = At(13, 10);
        var behind = At(3, 10);
        Assert.Contains(arena.Tile(13, 10), soldier.VisibleTiles);
        Assert.DoesNotContain(arena.Tile(3, 10), soldier.VisibleTiles);
        Assert.True(arena.Battle.IsPositionVisibleToEnemy(alien, inView));
        Assert.False(arena.Battle.IsPositionVisibleToEnemy(alien, behind));
        // By tile sight it does not matter where the soldier faces, only whether an object stops the line.
        Assert.True(arena.Battle.IsPositionVisibleToEnemy(alien, behind, tileLineOfSightMode: true));
        var walled = Build();
        walled.Put(9, 10, 0, BattleTilePart.ObjectPart, HeavyBarrier);
        walled.Put(11, 10, 0, BattleTilePart.ObjectPart, HeavyBarrier);
        walled.See();
        Assert.False(walled.Battle.IsPositionVisibleToEnemy(walled.Alien, At(13, 10), tileLineOfSightMode: true));
        Assert.False(walled.Battle.IsPositionVisibleToEnemy(walled.Alien, behind, tileLineOfSightMode: true));
        Assert.True(walled.Battle.IsPositionVisibleToEnemy(walled.Alien, At(10, 14), tileLineOfSightMode: true));
        // The soldier's enemy is the alien, which sees the tile before it; a position off the map is seen by nobody.
        Assert.Contains(arena.Tile(14, 10), alien.VisibleTiles);
        Assert.True(arena.Battle.IsPositionVisibleToEnemy(soldier, At(14, 10)));
        Assert.False(arena.Battle.IsPositionVisibleToEnemy(alien, At(-5, 10), tileLineOfSightMode: true));
        Assert.False(arena.Battle.IsPositionVisibleToEnemy(alien, At(-5, 10)));
    }

    [Fact]
    public void ATileOnlyTheAiUnitsOwnSideSeesOrAnEnemyThatIsOutSeesIsNotVisibleToAnEnemy()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        arena.See();
        var onlyAlien = Enumerable.Range(0, arena.Map.TileCount).First(tile => alien.VisibleTiles.Contains(tile) && !soldier.VisibleTiles.Contains(tile));
        Assert.False(arena.Battle.IsPositionVisibleToEnemy(alien, arena.Map.PositionOf(onlyAlien)));
        // An ally of the AI's unit that sees a tile the enemy does not is no enemy.
        var ally = Extra(arena, 980, BattleFaction.Hostile, 25, 20);
        arena.Battle.AddToVisibleTiles(ally, onlyAlien);
        Assert.False(arena.Battle.IsPositionVisibleToEnemy(alien, arena.Map.PositionOf(onlyAlien)));
        // An enemy that is out sees nothing, though it still has tiles in its list.
        var inView = arena.Tile(13, 10);
        Assert.Contains(inView, soldier.VisibleTiles);
        soldier.Status = BattleUnitStatus.Unconscious;
        Assert.Contains(inView, soldier.VisibleTiles);
        Assert.False(arena.Battle.IsPositionVisibleToEnemy(alien, At(13, 10)));
        Assert.False(arena.Battle.IsPositionVisibleToEnemy(alien, At(13, 10), tileLineOfSightMode: true));
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(1, 0, true)]
    [InlineData(0, 1, true)]
    [InlineData(1, 1, true)]
    [InlineData(2, 0, false)]
    [InlineData(0, 2, false)]
    [InlineData(2, 2, false)]
    public void ALargeAiUnitIsVisibleWhenAnyTileItWouldFillIsInAnEnemysView(int offsetX, int offsetY, bool visible)
    {
        var arena = Build(big: true);
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        Assert.Equal(2, alien.ArmorSize);
        soldier.ClearVisibleTiles(arena.Map);
        arena.Battle.AddToVisibleTiles(soldier, arena.Tile(20 + offsetX, 20 + offsetY));
        Assert.Equal(visible, arena.Battle.IsPositionVisibleToEnemy(alien, At(20, 20)));
    }

    [Theory]
    [InlineData(20, 20, 21, 18, 3)]
    [InlineData(21, 20, 23, 21, 0)]
    [InlineData(20, 21, 16, 19, 2)]
    [InlineData(21, 21, 23, 20, 2)]
    public void ALargeEnemySeesFromAnyOfTheTilesItFillsInTheTileLineOfSightMode(int fromX, int fromY, int checkX, int checkY, int opening)
    {
        // A large X-COM unit at (20, 20), the soldier out: it is the only enemy. Walls close the checked tile on all sides but one, so that only one of the four tiles
        // the enemy fills has sight of it (found by search, and asserted below).
        var arena = Build();
        var alien = arena.Alien;
        arena.Soldier.Status = BattleUnitStatus.Unconscious;
        Extra(arena, 981, BattleFaction.Player, 20, 20, 2);
        var (x, y) = (checkX, checkY);
        if (opening != 0) arena.Put(x, y, 0, BattleTilePart.NorthWall, Wall);
        if (opening != 3) arena.Put(x, y, 0, BattleTilePart.WestWall, Wall);
        if (opening != 2) arena.Put(x, y + 1, 0, BattleTilePart.NorthWall, Wall);
        if (opening != 1) arena.Put(x + 1, y, 0, BattleTilePart.WestWall, Wall);
        arena.Relight();
        arena.Battle.ResetVisibilityCache();
        var seeing = new[] { (20, 20), (21, 20), (20, 21), (21, 21) }.Where(tile => arena.Battle.HasTileSight(alien, At(tile.Item1, tile.Item2), At(checkX, checkY))).ToList();
        Assert.Equal([(fromX, fromY)], seeing);
        Assert.True(arena.Battle.IsPositionVisibleToEnemy(alien, At(checkX, checkY), tileLineOfSightMode: true));
    }

    [Fact]
    public void ALargeUnitAimedAtIsReachedThroughAnyOfItsTilesAndAnAimedAtTileOutsideTheMapEndsTheSearch()
    {
        var arena = Build(big: true);
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        Assert.Equal(2, alien.ArmorSize);
        // Each of the four tiles of the alien at (15, 10) is the one a line from outside reaches first.
        foreach (var (x, y) in new[] { (12, 10), (12, 11), (19, 10), (19, 11) })
            Assert.True(arena.Battle.QuickLineOfFire(soldier, At(x, y), alien), $"{x},{y}");
        // Walls on the row round the tiles that a line could take to the far column leave only the near ones.
        foreach (var y in new[] { 10, 11 }) arena.Put(14, y, 0, BattleTilePart.ObjectPart, Wall);
        Assert.False(arena.Battle.QuickLineOfFire(soldier, At(12, 10), alien));
        Assert.False(arena.Battle.QuickLineOfFire(soldier, At(12, 11), alien));
        Assert.True(arena.Battle.QuickLineOfFire(soldier, At(19, 10), alien));
        // The alien in the last row: aimed at where it was last seen, the tile (15, 29), the line from the east meets the unit's other tile first, and the next tile of
        // the large unit is outside the map, which ends the search (the tile to the east of it would have answered true).
        arena.Clear(14, 10, 0, BattleTilePart.ObjectPart);
        arena.Clear(14, 11, 0, BattleTilePart.ObjectPart);
        arena.Battle.SetTile(alien, At(15, 28));
        alien.TileLastSpottedBy[(int)BattleFaction.Player] = arena.Tile(15, 29);
        Assert.False(arena.Battle.QuickLineOfFire(soldier, At(20, 29), alien, lastLocationMode: true));
        alien.TileLastSpottedBy[(int)BattleFaction.Player] = arena.Tile(15, 28);
        Assert.True(arena.Battle.QuickLineOfFire(soldier, At(20, 28), alien, lastLocationMode: true));
        Assert.True(arena.Battle.QuickLineOfFire(soldier, At(20, 29), alien));
    }

    // ---- isNextToDoor, getCoverValue, highestCoverInRange ----

    [Fact]
    public void ATileIsNextToADoorByItsOwnNorthOrWestWallOrTheNorthWallBelowOrTheWestWallToTheEast()
    {
        var arena = Build();
        var tile = arena.Tile(7, 7);
        Assert.False(arena.Battle.IsNextToDoor(tile));
        Assert.False(arena.Battle.IsNextToDoor(-1));
        foreach (var (x, y, part, door) in new[]
        {
            (7, 7, BattleTilePart.NorthWall, SwingDoor), (7, 7, BattleTilePart.WestWall, SwingDoor), (7, 8, BattleTilePart.NorthWall, SwingDoor),
            (8, 7, BattleTilePart.WestWall, SwingDoor), (7, 7, BattleTilePart.NorthWall, UfoDoor), (7, 7, BattleTilePart.WestWall, UfoDoor), (7, 8, BattleTilePart.NorthWall, UfoDoor),
            (8, 7, BattleTilePart.WestWall, UfoDoor),
        })
        {
            arena.Put(x, y, 0, part, door);
            Assert.True(arena.Battle.IsNextToDoor(tile), $"{x},{y} {part} {door}");
            arena.Clear(x, y, 0, part);
            Assert.False(arena.Battle.IsNextToDoor(tile));
        }
        // The tile to the north or the west having a door on its other side is not next to it.
        arena.Put(7, 6, 0, BattleTilePart.NorthWall, SwingDoor);
        arena.Put(6, 7, 0, BattleTilePart.WestWall, SwingDoor);
        Assert.False(arena.Battle.IsNextToDoor(tile));
    }

    /// <summary>The sum of what a step blocks, as <c>getCoverValue</c> adds it: sight, and a blast when that is all there is or the quality asks.</summary>
    private static float Blocks(Arena arena, int quality, params (int From, int To)[] steps)
    {
        float sum = 0;
        foreach (var (from, to) in steps)
        {
            var step = (float)(0f + BattleBlockage.HorizontalBlockage(arena.Map, to, from, BattleBlockType.None) / 255.0);
            if (step >= 1 || quality > 3) step = (float)(step + BattleBlockage.HorizontalBlockage(arena.Map, to, from, BattleBlockType.Damage) / 255.0);
            sum += step;
        }
        return sum;
    }

    [Fact]
    public void TheCoverOfATileIsHowMuchItsWallsBlockFromTheDirectionsTheEnemiesLieIn()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        KnowSoldierAt(arena, 10, 10);
        var tile = arena.Tile(16, 10);
        // Nothing to hide behind.
        Assert.Equal(0f, arena.Battle.CoverValue(alien, tile, alien, 3));
        // A wall on the tile's west side, towards the soldier: that direction holds half the enemy (the direction itself 1, each neighbour a half, of a total of 2).
        arena.Put(16, 10, 0, BattleTilePart.WestWall, Wall);
        var west = Blocks(arena, 3, (tile, arena.Tile(15, 10)));
        Assert.True(west > 0);
        Assert.Equal(0.5f * west, arena.Battle.CoverValue(alien, tile, alien, 3), 5);
        // A quality of 4 adds the blast's block even to a wall that stops sight only in part, and a quality of 2 gives the same as 3 with the enemy's own direction covered.
        Assert.Equal(0.5f * Blocks(arena, 4, (tile, arena.Tile(15, 10))), arena.Battle.CoverValue(alien, tile, alien, 4), 5);
        Assert.Equal(0.5f * west, arena.Battle.CoverValue(alien, tile, alien, 2), 5);
        // A quality of 1 gives none when the enemy also lies in a direction that is open (the south-west and north-west neighbours share it).
        Assert.Equal(0f, arena.Battle.CoverValue(alien, tile, alien, 1));
        // The neighbouring directions cover too, each holding a quarter of the enemy (the north-west and south-west steps), and then quality 1 finds every direction closed.
        arena.Put(16, 10, 0, BattleTilePart.NorthWall, Wall);
        arena.Put(16, 11, 0, BattleTilePart.NorthWall, Wall);
        arena.Put(16, 11, 0, BattleTilePart.WestWall, Wall);
        var southWest = Blocks(arena, 3, (tile, arena.Tile(15, 11)));
        var northWest = Blocks(arena, 3, (tile, arena.Tile(15, 9)));
        Assert.True(southWest > 0 && northWest > 0);
        var all = arena.Battle.CoverValue(alien, tile, alien, 3);
        Assert.Equal(0.25f * southWest + 0.5f * west + 0.25f * northWest, all, 5);
        Assert.Equal(all, arena.Battle.CoverValue(alien, tile, alien, 1), 5);
        // Nobody known: a wall's cover is a share of nothing, which is not a number (as in the reference).
        soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = -1;
        Assert.True(float.IsNaN(arena.Battle.CoverValue(alien, tile, alien, 3)));
        // A cheating AI knows where the soldier is.
        arena.Battle.Options = arena.Battle.Options with { AiCheatMode = 1 };
        Assert.Equal(all, arena.Battle.CoverValue(alien, tile, alien, 3), 5);
    }

    [Fact]
    public void ABlastIsAddedToAWallThatStopsSightAtAnyQualityAndToOneThatLetsSightThroughOnlyAtQualityFourOrMore()
    {
        var arena = Build();
        var alien = arena.Alien;
        KnowSoldierAt(arena, 10, 10);
        var tile = arena.Tile(16, 10);
        arena.Put(16, 10, 0, BattleTilePart.WestWall, BlastOnlyWall);
        var blast = BattleBlockage.HorizontalBlockage(arena.Map, arena.Tile(15, 10), tile, BattleBlockType.Damage) / 255f;
        Assert.True(blast > 0);
        Assert.Equal(0, BattleBlockage.HorizontalBlockage(arena.Map, arena.Tile(15, 10), tile, BattleBlockType.None));
        // A wall that stops sight is a full block, and its blast is added at the quality of 3 as well.
        arena.Put(16, 10, 0, BattleTilePart.WestWall, SightAndBlastWall);
        Assert.Equal(0.5f * (1f + blast), arena.Battle.CoverValue(alien, tile, alien, 3), 5);
        // At the quality of 4 the diagonal steps past the wall add their blast too, each a quarter of the enemy.
        float AtFour() => 0.5f * Blocks(arena, 4, (tile, arena.Tile(15, 10))) + 0.25f * Blocks(arena, 4, (tile, arena.Tile(15, 11))) + 0.25f * Blocks(arena, 4, (tile, arena.Tile(15, 9)));
        Assert.Equal(AtFour(), arena.Battle.CoverValue(alien, tile, alien, 4), 5);
        Assert.True(AtFour() > 0.5f * (1f + blast));
        // One that lets sight through blocks nothing of it, and its blast counts only from the quality of 4.
        arena.Put(16, 10, 0, BattleTilePart.WestWall, BlastOnlyWall);
        Assert.Equal(0f, arena.Battle.CoverValue(alien, tile, alien, 3));
        Assert.True(AtFour() >= 0.5f * blast);
        Assert.Equal(AtFour(), arena.Battle.CoverValue(alien, tile, alien, 4), 5);
        Assert.Equal(AtFour(), arena.Battle.CoverValue(alien, tile, alien, 5), 5);
    }

    /// <summary>What a tile's cover is when each direction's blocking counts by a weight (the share of the enemies' pull that direction holds).</summary>
    private static float Weighted(Arena arena, int tile, int quality, params (int Direction, float Weight)[] weights)
    {
        var position = arena.Map.PositionOf(tile);
        (int X, int Y)[] neighbours = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];
        float sum = 0;
        foreach (var (direction, weight) in weights)
        {
            var step = Blocks(arena, quality, (tile, arena.Tile(position.X + neighbours[direction].X, position.Y + neighbours[direction].Y)));
            Assert.True(step > 0, $"direction {direction} is open");
            sum += weight * step;
        }
        return sum;
    }

    [Theory]
    [InlineData(16, 5, 0)]
    [InlineData(11, 5, 7)]
    public void AnEnemyDueNorthOrNorthWestPullsOnTheNeighbouringDirectionsAcrossTheWrapFromSevenToZero(int enemyX, int enemyY, int enemyDirection)
    {
        var arena = Build();
        var alien = arena.Alien;
        KnowSoldierAt(arena, enemyX, enemyY);
        var tile = arena.Tile(16, 10);
        Assert.Equal(enemyDirection, BattleGeometry.DirectionTo(At(16, 10), At(enemyX, enemyY)));
        foreach (var (x, y, part) in new[] { (16, 10, BattleTilePart.NorthWall), (16, 10, BattleTilePart.WestWall), (17, 10, BattleTilePart.WestWall) })
            arena.Put(x, y, 0, part, Wall);
        // The direction itself holds half of the enemy's pull and each neighbour a quarter, the wrap included.
        var expected = enemyDirection == 0
            ? Weighted(arena, tile, 3, (0, 0.5f), (1, 0.25f), (7, 0.25f))
            : Weighted(arena, tile, 3, (7, 0.5f), (0, 0.25f), (6, 0.25f));
        var cover = arena.Battle.CoverValue(alien, tile, alien, 3);
        Assert.Equal(expected, cover, 5);
        // An enemy that is out, and a unit of the AI's own side, are not counted.
        var gone = Extra(arena, 970, BattleFaction.Player, 16, 3);
        gone.Status = BattleUnitStatus.Unconscious;
        gone.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(5, 10);
        var friend = Extra(arena, 971, BattleFaction.Hostile, 16, 1);
        friend.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(5, 12);
        Assert.Equal(expected, arena.Battle.CoverValue(alien, tile, alien, 3), 5);
        // An enemy that is not out is counted.
        var second = Extra(arena, 972, BattleFaction.Player, 16, 1);
        second.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(5, 10);
        Assert.NotEqual(expected, arena.Battle.CoverValue(alien, tile, alien, 3), 5);
    }

    [Fact]
    public void TheCoverQualityTwoLooksForAnEnemyRightInADirectionAndOneAtAnyOpenDirectionAndDoorsAndAirTilesGiveNone()
    {
        var arena = Build();
        var alien = arena.Alien;
        KnowSoldierAt(arena, 10, 10);
        var tile = arena.Tile(16, 10);
        // The enemy lies in the open west direction: a quality of 2 gives none, as one of 1.
        Assert.Equal(0f, arena.Battle.CoverValue(alien, tile, alien, 2));
        // A door in the tile's wall: qualities under 3 give none whatever else is there.
        arena.Put(16, 10, 0, BattleTilePart.WestWall, Wall);
        arena.Put(16, 11, 0, BattleTilePart.NorthWall, SwingDoor);
        Assert.True(arena.Battle.IsNextToDoor(tile));
        Assert.Equal(0f, arena.Battle.CoverValue(alien, tile, alien, 2));
        Assert.True(arena.Battle.CoverValue(alien, tile, alien, 3) > 0);
        // Quality 0 wants a floor above the tile: the upper level has none.
        arena.Put(20, 10, 0, BattleTilePart.WestWall, Wall);
        Assert.Equal(0f, arena.Battle.CoverValue(alien, arena.Tile(20, 10), alien, 0));
        arena.Put(20, 10, 1, BattleTilePart.Floor, Floor);
        Assert.Equal(0.5f * Blocks(arena, 0, (arena.Tile(20, 10), arena.Tile(19, 10))), arena.Battle.CoverValue(alien, arena.Tile(20, 10), alien, 0), 5);
        // A tile that is not on the map has none.
        Assert.Equal(0f, arena.Battle.CoverValue(alien, -1, alien, 3));
    }

    [Fact]
    public void AUnitThatStandsHighOverATileIsCoveredFromTheLevelAboveIt()
    {
        var arena = Build();
        var alien = arena.Alien;
        KnowSoldierAt(arena, 10, 10);
        // A stair floor is raised the full height of a level: a unit of 22 high on it reaches over its tile, so the walls of the tile above count.
        arena.Put(16, 10, 0, BattleTilePart.Floor, StairFloor);
        arena.Put(16, 10, 0, BattleTilePart.WestWall, Wall);
        Assert.Equal(0f, arena.Battle.CoverValue(alien, arena.Tile(16, 10), alien, 3));
        arena.Put(16, 10, 1, BattleTilePart.WestWall, Wall);
        var above = Blocks(arena, 3, (arena.Tile(16, 10, 1), arena.Tile(15, 10, 1)));
        Assert.True(above > 0);
        Assert.Equal(0.5f * above, arena.Battle.CoverValue(alien, arena.Tile(16, 10), alien, 3), 5);
    }

    [Fact]
    public void TheHighestCoverInRangeIsTheBestOfTheNodesTheUnitCanPayFor()
    {
        var arena = Build();
        var alien = arena.Alien;
        KnowSoldierAt(arena, 10, 10);
        arena.Put(18, 10, 0, BattleTilePart.WestWall, Wall);
        var nodes = Nodes(arena);
        var cover = arena.Battle.CoverValue(alien, arena.Tile(18, 10), alien, 3);
        Assert.True(cover > 0);
        Assert.Equal(cover, arena.Battle.HighestCoverInRange(alien, nodes));
        // Nodes that cost more time units than the unit's maximum, or more energy than its stamina, are out of range.
        var cost = nodes.First(node => node.Position == At(18, 10)).Cost;
        alien.Stats = alien.Stats with { TimeUnits = (short)(cost.Time - 1) };
        Assert.Equal(0f, arena.Battle.HighestCoverInRange(alien, nodes));
        alien.Stats = alien.Stats with { TimeUnits = cost.Time, Stamina = (short)(cost.Energy - 1) };
        Assert.Equal(0f, arena.Battle.HighestCoverInRange(alien, nodes));
        alien.Stats = alien.Stats with { Stamina = cost.Energy };
        Assert.Equal(cover, arena.Battle.HighestCoverInRange(alien, nodes));
    }
}
