using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S11: the flight, the freeze and the berserk of a panicking unit (<c>BattlescapeGame::handlePanickingUnit</c>, <c>UnitPanicBState</c>), on the
/// flat arena of the damage tests: the soldier at (10, 10) facing the alien five tiles east. The soldier's gun is one it chooses a shot for by its time units.
/// </summary>
public sealed class BattlePanicTests
{
    private const string Shots = "tuAuto: 20\ntuSnap: 20\ntuAimed: 20\nconfAuto: {shots: 3}\naccuracyAuto: 100\naccuracySnap: 100\naccuracyAimed: 100";

    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    /// <summary>A flat arena with the soldier unarmed, with 60 time units and a morale of 50; the alien stays out of the way unless asked.</summary>
    internal static Arena Make(string gun = Shots, string global = "", Func<string, string>? more = null, int timeUnits = 60, string clip = "", string soldierExtra = "")
    {
        var arena = Duel(gun: gun, clip: clip, global: global, soldierExtra: soldierExtra, more: more);
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 60 };
        arena.Soldier.TimeUnits = timeUnits;
        arena.Soldier.Morale = 50;
        return arena;
    }

    /// <summary>The soldier's gun (right hand) with a clip of <paramref name="rounds"/>.</summary>
    internal static BattleItem Arm(Arena arena, int rounds = 30)
    {
        var gun = GunFor(arena.Battle, arena.Soldier);
        arena.Battle.FindItem(gun.AmmoSlots[0]!.Value)!.AmmoQuantity = rounds;
        return gun;
    }

    /// <summary>The panic event of the arena's soldier: its name from the campaign (no unit type in the event), its gender the soldier's.</summary>
    internal static UnitPanicked Panicked(Arena arena, bool berserk, bool flees) => new(arena.Soldier.Id, berserk, flees) { Name = "Alex Example", Gender = arena.Soldier.Gender, Position = At(10, 10) };

    /// <summary>Handles the unit's panic with the given draws (the first is the flight's percentage roll) and returns what it raised.</summary>
    internal static List<ICampaignEvent> Panic(Arena arena, BattleUnit unit, BattleUnitStatus status, params int[] draws)
    {
        unit.Status = status;
        arena.Battle.Random = new ScriptedDraws(draws);
        arena.Battle.Events.Drain();
        Assert.True(arena.Battle.HandlePanickingUnit(unit));
        return [.. arena.Battle.Events.Drain()];
    }

    // ---- the message ----

    [Fact]
    public void ThePanicSaysWhoseNameWhereAndWhetherItsRulesHaveASound()
    {
        var arena = Duel(unitExtra: "    panicSound: [5, 6, 7]\n    berserkSound: -1\n", more: static rules => rules + "\nsoldiers:\n  - type: RECRUIT\n    berserkFemale: 3\n");
        UnitPanicked Raised(BattleUnit unit, BattleUnitStatus status) => Assert.Single(Panic(arena, unit, status, 99, 99, 99, 99, 99, 99).OfType<UnitPanicked>());
        var panic = Raised(arena.Alien, BattleUnitStatus.Panicking);
        Assert.Equal((true, At(15, 10), true, ""), (panic.Sound is >= 5 and <= 7, panic.Position, panic.Seen, panic.Name));
        // An entry that names no sound is told as one.
        Assert.Equal(-1, Raised(arena.Alien, BattleUnitStatus.Berserk).Sound);

        foreach (var (gender, status, sound) in new[] { (1, BattleUnitStatus.Berserk, (int?)3), (0, BattleUnitStatus.Berserk, null), (1, BattleUnitStatus.Panicking, null) })
        {
            var soldier = new BattleUnit(960 + gender + (int)status * 10, BattleFaction.Player, BattleController.Human(0))
            {
                Stats = arena.Alien.Stats,
                ArmorId = arena.Alien.ArmorId,
                UnitType = "RECRUIT",
                Health = 100,
                SoldierId = arena.Soldier.SoldierId,
                Gender = gender,
            };
            arena.Battle.AddUnit(soldier);
            arena.Battle.SetTile(soldier, At(5, 5));
            var raised = Raised(soldier, status);
            Assert.Equal(("", "Alex Example", gender, sound), (raised.UnitType, raised.Name, raised.Gender, raised.Sound));
            arena.Battle.SetTile(soldier, At(gender, (int)status));
        }
    }

    /// <summary>Soldier::getName(true), as in the panel.</summary>
    [Fact]
    public void ASoldierIsNamedWithItsStatString()
    {
        var arena = Duel(global: "statStrings:\n  - {string: k, throwing: [0, ~]}\n");
        Assert.Equal("Alex Example/k", Assert.Single(Panic(arena, arena.Soldier, BattleUnitStatus.Panicking, 99).OfType<UnitPanicked>()).Name);
    }

    [Fact]
    public void AUnitWhoseTypeHasNoStrIsNamedByItsRace()
    {
        // BattleUnit::getName: the type's string, or the race's for a type without "STR_"; the type again when the rule has no race (the reference's name is then empty).
        static string Named(string type, string race)
        {
            var arena = Duel(unitExtra: race.Length == 0 ? "" : $"    race: {race}\n", more: rules => rules.Replace("ALIEN", type, StringComparison.Ordinal));
            return Assert.Single(Panic(arena, arena.Alien, BattleUnitStatus.Panicking, 99).OfType<UnitPanicked>()).UnitType;
        }
        Assert.Equal("STR_SECTOID", Named("ALIEN", "STR_SECTOID"));
        Assert.Equal("ALIEN", Named("ALIEN", ""));
        Assert.Equal("STR_ALIEN", Named("STR_ALIEN", "STR_SECTOID"));
    }

    // ---- the freeze and the flight ----

    [Fact]
    public void AUnitThatIsNotPanickingOrBerserkIsLeftAlone()
    {
        var arena = Make();
        var draws = new ScriptedDraws(0);
        arena.Battle.Random = draws;
        Assert.False(arena.Battle.HandlePanickingUnit(arena.Soldier));
        Assert.Empty(draws.Calls);
        Assert.Equal((BattleUnitStatus.Standing, 60, 50), (arena.Soldier.Status, arena.Soldier.TimeUnits, arena.Soldier.Morale));
    }

    [Fact]
    public void APanickingUnitThatFreezesStandsWithNoTimeUnitsAndGainsFifteenMorale()
    {
        var arena = Make();
        var gun = Arm(arena);
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Panicking, 60);
        // The draw of 60 is no flight: the roll is the only draw, the gun stays in the hand and the unit is the selection.
        Assert.Equal(Panicked(arena, false, false), Assert.Single(events));
        Assert.Equal((BattleUnitStatus.Standing, 0, 65, new BattlePosition(10, 10, 0)), (arena.Soldier.Status, arena.Soldier.TimeUnits, arena.Soldier.Morale, arena.Soldier.RequiredPosition));
        Assert.Equal(("STR_RIGHT_HAND", arena.Soldier.Id), (gun.Slot, gun.OwnerUnitId));
        Assert.Equal(arena.Soldier.Id, arena.Battle.SelectedUnitId);
        Assert.Single(((ScriptedDraws)arena.Battle.Random).Calls);
    }

    [Fact]
    public void AFleeingUnitDropsWhatItHoldsAndWalksToATileWithAPath()
    {
        var arena = Make();
        var right = Arm(arena);
        var left = new BattleItem(arena.Battle.TakeItemId(), "GUN") { OwnerUnitId = arena.Soldier.Id, Slot = "STR_LEFT_HAND", IsWeaponWithAmmo = true };
        arena.Battle.AddItem(left);
        // The roll flees (below 50), then the tile: x and y offsets of -5 and 0.
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Panicking, 10, -5, 0);
        Assert.Equal(Panicked(arena, false, true), events[0]);
        Assert.Equal(At(5, 10), arena.Soldier.RequiredPosition);
        Assert.Equal(At(5, 10), Assert.IsType<UnitWalkEnded>(events.OfType<UnitWalkEnded>().Single()).Position);
        // Both weapons fell to the tile the unit left (dropped with the reference's `dropItem` as a thrown away item).
        foreach (var gun in new[] { right, left })
        {
            Assert.Null(gun.OwnerUnitId);
            Assert.Equal(At(10, 10), gun.Tile);
        }
        Assert.Equal((BattleUnitStatus.Standing, 0, 65), (arena.Soldier.Status, arena.Soldier.TimeUnits, arena.Soldier.Morale));
    }

    [Fact]
    public void AFleeingUnitWhoseArmorMayNotMoveStaysWhereItIs()
    {
        // The flight finds its path and drops the weapons; UnitWalkBState::think then pops at once.
        var arena = Make(soldierExtra: "    allowsMoving: false\n");
        var gun = Arm(arena);
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Panicking, 10, -5, 0);
        Assert.Equal(Panicked(arena, false, true), Assert.Single(events));
        Assert.Equal(3, ((ScriptedDraws)arena.Battle.Random).Calls.Count);
        Assert.Equal((At(10, 10), BattleUnitStatus.Standing, 0, 65), (arena.Soldier.RequiredPosition, arena.Soldier.Status, arena.Soldier.TimeUnits, arena.Soldier.Morale));
        Assert.Null(gun.OwnerUnitId);
    }

    [Fact]
    public void AFleeingUnitWithNoPathInTwentyTriesFreezesAfterDroppingItsWeapons()
    {
        var arena = Make();
        var gun = Arm(arena);
        // The offsets are 0, so every target is the unit's own tile: there is no path to it (one roll and two draws for each of the twenty tries).
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Panicking, 10);
        Assert.Equal(Panicked(arena, false, true), Assert.Single(events));
        Assert.Equal(1 + 20 * 2, ((ScriptedDraws)arena.Battle.Random).Calls.Count);
        Assert.Equal((At(10, 10), BattleUnitStatus.Standing, 0, 65), (arena.Soldier.RequiredPosition, arena.Soldier.Status, arena.Soldier.TimeUnits, arena.Soldier.Morale));
        Assert.Null(gun.OwnerUnitId);
    }

    [Fact]
    public void ATargetOutsideTheMapCostsATryAndAHighTargetLooksOneLevelLowerAfterTenFailures()
    {
        // The flying soldier (the suit's movement type 1; the pathfinder lowers a walker's target in the air itself) on the upper level at (2, 10); a wall at
        // (5, 10, 1) blocks the target there, but not the tile below it.
        var arena = Make();
        arena.Put(2, 10, 1, BattleTilePart.Floor, Floor);
        arena.Put(5, 10, 1, BattleTilePart.ObjectPart, Wall);
        arena.Battle.SetTile(arena.Soldier, At(2, 10, 1));
        // The first ten tries are 5 tiles west (outside the map); the eleventh is 3 tiles east, where the level drops from 1 to 0.
        var tries = new List<int> { 10 };
        for (var i = 0; i < 10; i++) tries.AddRange([-5, 0]);
        tries.AddRange([3, 0]);
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Panicking, [.. tries]);
        Assert.Equal(At(5, 10, 0), arena.Soldier.RequiredPosition);
        Assert.Equal(At(5, 10, 0), events.OfType<UnitWalkEnded>().Single().Position);
        Assert.Equal(1 + 11 * 2, ((ScriptedDraws)arena.Battle.Random).Calls.Count);
    }

    [Fact]
    public void AHighTargetLooksTwoLevelsLowerAfterFifteenFailures()
    {
        // handlePanickingUnit's "still failing? try further down" (i >= 15): a map three levels high, the flying soldier (the suit's movement type 1) on the top
        // level at (2, 10). A walker would not show it: the pathfinder lowers a walker's target in the air to the ground itself.
        var arena = Make(more: static rules => Replaced(rules,
            "    width: 30\n    length: 30\n    height: 2\n    terrains: [TEST_TERRAIN]\n    script: CRAFTED\n    enviroEffects: ENV_SUIT",
            "    width: 30\n    length: 30\n    height: 3\n    terrains: [TEST_TERRAIN]\n    script: CRAFTED\n    enviroEffects: ENV_SUIT"));
        Assert.Equal(3, arena.Map.Height);
        arena.Put(2, 10, 2, BattleTilePart.Floor, Floor);
        arena.Battle.SetTile(arena.Soldier, At(2, 10, 2));
        // The first fifteen tries are 5 tiles west (outside the map; the eleventh to the fifteenth one level lower); the sixteenth is 3 tiles east, two levels
        // lower: the flight goes to the ground, not to the open air at (5, 10, 1) that a single drop would reach.
        var tries = new List<int> { 10 };
        for (var i = 0; i < 15; i++) tries.AddRange([-5, 0]);
        tries.AddRange([3, 0]);
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Panicking, [.. tries]);
        Assert.Equal(At(5, 10, 0), arena.Soldier.RequiredPosition);
        Assert.Equal(At(5, 10, 0), events.OfType<UnitWalkEnded>().Single().Position);
        Assert.Equal(1 + 16 * 2, ((ScriptedDraws)arena.Battle.Random).Calls.Count);
    }

    [Fact]
    public void AFleeingUnitsWalkKeepsNoTimeUnitReserve()
    {
        // A steps costs 4: with 18 time units and the kneel reserved (4), a walk of the player stops when 6 are left (4 + 4 is more than that).
        var arena = Make();
        arena.Battle.KneelReserved = true;
        arena.Soldier.TimeUnits = 18;
        var walked = arena.Campaign.Execute(new WalkUnit(arena.Soldier.Id, At(6, 10)));
        Assert.Equal(BattleWalkStop.ReservedTimeUnits, Assert.IsType<UnitWalkEnded>(walked.Events[^1]).Stop);
        arena.Battle.SetTile(arena.Soldier, At(10, 10));
        arena.Soldier.TimeUnits = 18;
        // The flight goes all the way (its four steps cost 16).
        Panic(arena, arena.Soldier, BattleUnitStatus.Panicking, 10, -4, 0);
        Assert.Equal(At(6, 10), arena.Soldier.RequiredPosition);
    }

    /// <summary>popState warns only while no panic is handled (<c>_playerPanicHandled</c>), and a flight is one.</summary>
    [Theory]
    [InlineData(4, 100, BattleWalkStop.NotEnoughTimeUnits)]
    [InlineData(100, 2, BattleWalkStop.NotEnoughEnergy)]
    public void AFlightThatRunsOutOfTimeUnitsOrEnergyWarnsOfNothing(int timeUnits, int energy, BattleWalkStop stop)
    {
        var arena = Make();
        (arena.Soldier.TimeUnits, arena.Soldier.Energy) = (timeUnits, energy);
        var ended = Panic(arena, arena.Soldier, BattleUnitStatus.Panicking, 10, -4, 0).OfType<UnitWalkEnded>().Single();
        Assert.Equal((stop, ""), (ended.Stop, ended.Result));
    }

    [Fact]
    public void AFearImmuneUnitsMoraleDoesNotRiseWhenItsPanicEnds()
    {
        var arena = Make(soldierExtra: "    fearImmune: true\n");
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Panicking, 60);
        // The panic itself was handled (the status was set by the caller); only the morale it would gain is kept out.
        Assert.Equal(Panicked(arena, false, false), Assert.Single(events));
        Assert.Equal((BattleUnitStatus.Standing, 0, 50), (arena.Soldier.Status, arena.Soldier.TimeUnits, arena.Soldier.Morale));
    }

    [Fact]
    public void AFleeingUnitsReactionFireComesAfterItsPanicEndedWithTheTimeUnitsClearedAndTheMoraleRaised()
    {
        // The reference queues the walk, then the panic state, and the reaction shots the walk draws go to the back of the list: they run once the panic state
        // ended. A soldier at morale 100 (nothing to gain) is hurt after the panic state ended.
        var arena = Make(clip: "power: 10\ndamageType: 1\ndamageAlter: {RandomType: 3}", more: static rules => Replaced(rules, "stats: {tu: 50, firing: 61}", "stats: {tu: 50, firing: 61, reactions: 100}"));
        arena.Soldier.Stats = arena.Soldier.Stats with { Reactions = 1 };
        arena.Soldier.Morale = 100;
        arena.Soldier.Health = 100;
        var rifle = GunFor(arena.Battle, arena.Alien);
        arena.Alien.Stats = arena.Alien.Stats with { Reactions = 100, TimeUnits = 100 };
        arena.Alien.TimeUnits = 100;
        arena.Alien.Ai = null;
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Panicking, 10, -5, 0);
        var shot = events.OfType<UnitFired>().First();
        Assert.Equal((arena.Alien.Id, rifle.Id), (shot.UnitId, shot.ItemId));
        Assert.True(events.IndexOf(shot) > events.FindIndex(static @event => @event is UnitWalkEnded));
        Assert.True(arena.Soldier.Health < 100);
        // Five shots of 10 hurt it by 50 and cost it 40 morale from the capped 100 (the shots first would leave 75: the 15 gained after the 40 lost).
        Assert.Equal((60, 50, 5), (arena.Soldier.Morale, arena.Soldier.Health, events.OfType<UnitFired>().Count()));
        Assert.Equal((BattleUnitStatus.Standing, 0), (arena.Soldier.Status, arena.Soldier.TimeUnits));
    }

    /// <summary>The reaction arena of the test above: a soldier with nothing to gain from morale, an alien that reacts with a rifle of 10 points of damage.</summary>
    private static Arena Reactive(string gun = Shots, string global = "")
    {
        var arena = Make(gun: gun, global: global, clip: "power: 10\ndamageType: 1\ndamageAlter: {RandomType: 3}", more: static rules => Replaced(rules, "stats: {tu: 50, firing: 61}", "stats: {tu: 50, firing: 61, reactions: 100}"));
        arena.Soldier.Stats = arena.Soldier.Stats with { Reactions = 1 };
        arena.Soldier.Morale = 100;
        arena.Soldier.Health = 100;
        GunFor(arena.Battle, arena.Alien);
        arena.Alien.Stats = arena.Alien.Stats with { Reactions = 100, TimeUnits = 100 };
        arena.Alien.TimeUnits = 100;
        arena.Alien.Ai = null;
        return arena;
    }

    [Fact]
    public void AReactionShotFiredWhileThePanicsRunIsHalfAsAccurateAndAimsAtTheTilesCentre()
    {
        // getPanicHandled is the battle's flag: the alien's reaction shots at the fleeing soldier are berserk-like. With every deviation roll at 20 the first of the five
        // misses (half the accuracy: 20 is above the deviation that hits) and the other four hit the tile's centre voxel (z 12), not the soldier's body (z 16), as the same
        // reaction to an ordinary walk does (the control: five hits at z 16).
        var arena = Reactive();
        var rolls = Enumerable.Repeat(20, 40).ToArray();
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Panicking, [10, -5, 0, .. rolls]);
        var shots = Fired(events).Where(static shot => shot.Trajectory.Count != 0).ToList();
        Assert.Equal(5, shots.Count);
        Assert.Equal(60, arena.Soldier.Health);
        Assert.All(shots.Skip(1), static shot => Assert.Equal(12, shot.Trajectory[^1].Z));
        Assert.False(arena.Battle.PanicsRunning);

        var control = Reactive();
        control.Soldier.TimeUnits = 60;
        control.Battle.Random = new ScriptedDraws(rolls);
        var walked = control.Campaign.Execute(new WalkUnit(control.Soldier.Id, At(5, 10)));
        Assert.Equal(5, Fired(walked.Events).Count);
        Assert.All(Fired(walked.Events), static shot => Assert.Equal(16, shot.Trajectory[^1].Z));
        Assert.Equal(50, control.Soldier.Health);
    }

    [Fact]
    public void AFleeingUnitTakenOutByItsFlightStaysOutAndIsNotSetStandingAgain()
    {
        // A death trap two tiles along the flight (a proximity grenade of 40 points) kills the 20 health soldier on the way: abortTurn runs once, before the walk, so the
        // dead soldier is not made to stand by the panic state's end.
        var arena = Make(more: static rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1",
            "- type: GRENADE\n    battleType: 4\n    weight: 1\n  - type: STR_DEATH_TRAP_200\n    battleType: 5\n    weight: 1\n    power: 40\n    damageType: 2\n    damageAlter: {RandomType: 3}\n    fuseType: 0"));
        arena.Put(8, 10, 0, BattleTilePart.Floor, DeathTrapFloor);
        arena.Soldier.Health = 20;
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Panicking, 10, -5, 0);
        Assert.Equal(BattleWalkStop.ProximityExplosion, events.OfType<UnitWalkEnded>().Single().Stop);
        Assert.True(arena.Soldier.IsOut);
        Assert.Equal(BattleUnitStatus.Dead, arena.Soldier.Status);
    }

    // ---- the berserk ----

    private static List<UnitFired> Fired(IEnumerable<ICampaignEvent> events) => [.. events.OfType<UnitFired>()];

    [Fact]
    public void ABerserkShotIsHalfAsAccurateAimsAtTheTilesCentreAndDrawsNoReactionFire()
    {
        // The berserk soldier shoots at the alien that reacts at once to any ordinary shot (the control: the alien fires back, and the shot hits); every deviation roll is 90.
        var arena = Reactive(gun: "tuSnap: 20\naccuracySnap: 100");
        arena.Soldier.Health = 100;
        arena.Soldier.Stats = arena.Soldier.Stats with { Firing = 100 };
        Arm(arena);
        arena.Soldier.ClearVisibleUnits();
        arena.Soldier.AddToVisibleUnits(arena.Alien.Id);
        var rolls = Enumerable.Repeat(90, 40).ToArray();
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Berserk, [60, .. rolls]);
        var shots = Fired(events);
        Assert.Equal(5, shots.Count);
        Assert.All(shots, shot => Assert.Equal(arena.Soldier.Id, shot.UnitId));
        // Half the accuracy: the rolls of 90 send shots wide (a miss is an impact other than the unit's, 4).
        Assert.Contains(shots, static shot => shot.Impact != 4);

        var control = Reactive(gun: "tuSnap: 20\naccuracySnap: 100");
        control.Soldier.Stats = control.Soldier.Stats with { Firing = 100 };
        var gun = Arm(control);
        control.Soldier.TimeUnits = 60;
        control.Battle.Random = new ScriptedDraws(rolls);
        var shot = control.Campaign.Execute(new Attack(control.Soldier.Id, gun.Id, BattleAimKind.SnapShot, Target: At(15, 10)));
        Assert.Contains(Fired(shot.Events), unit => unit.UnitId == control.Alien.Id);
        // The same roll hits at full accuracy.
        Assert.Equal(4, Fired(shot.Events).First(unit => unit.UnitId == control.Soldier.Id).Impact);
    }

    [Fact]
    public void ABerserkUnitTakesAutoShotsWhileItCanPayForThemAndASnapShotWithWhatIsLeft()
    {
        // An auto shot costs 30 and a snap shot 12 of the 60 time units: two volleys of three bullets, and with 15 more a snap shot, after which nothing pays.
        var arena = Make(gun: "tuAuto: 50\ntuSnap: 20\nconfAuto: {shots: 3}\naccuracyAuto: 100\naccuracySnap: 100", timeUnits: 75);
        Arm(arena);
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Berserk, 60);
        Assert.Equal(Panicked(arena, true, false), events[0]);
        Assert.Equal([.. Enumerable.Repeat(BattleAimKind.AutoShot, 6), BattleAimKind.SnapShot], Fired(events).ConvertAll(static shot => shot.Kind));
        Assert.Equal((BattleUnitStatus.Standing, 0, 65), (arena.Soldier.Status, arena.Soldier.TimeUnits, arena.Soldier.Morale));
    }

    [Fact]
    public void ABerserkUnitWithNoAutoShotTakesSnapShotsAndNeverMoreThanTen()
    {
        // 12 time units a snap shot: five of the 60; then 300 time units would allow 25, but the panic state counts ten.
        var arena = Make(gun: "tuSnap: 20\naccuracySnap: 100", timeUnits: 60);
        Arm(arena);
        Assert.Equal(5, Fired(Panic(arena, arena.Soldier, BattleUnitStatus.Berserk, 60)).Count);
        var many = Make(gun: "tuSnap: 20\naccuracySnap: 100", timeUnits: 300);
        Arm(many);
        Assert.Equal(10, Fired(Panic(many, many.Soldier, BattleUnitStatus.Berserk, 60)).Count);
        Assert.Equal((BattleUnitStatus.Standing, 0, 65), (many.Soldier.Status, many.Soldier.TimeUnits, many.Soldier.Morale));
    }

    [Theory]
    [InlineData(0, false, 0)]
    [InlineData(1, false, 2)]
    [InlineData(2, false, 2)]
    [InlineData(0, true, 0)]
    [InlineData(1, true, 0)]
    [InlineData(2, true, 2)]
    public void ABerserkUnitTakesAnAimedShotOnlyWhenTheRuleAllowsItForTheWeapon(int rule, bool waypoints, int shots)
    {
        // An aimed shot is all the gun has (24 time units of 60: two of them); a weapon with waypoints is left out by rule 1.
        var arena = Make(gun: "tuAimed: 40\naccuracyAimed: 100" + (waypoints ? "\nwaypoints: 1" : ""), global: $"constants:\n  - extendedBerserkWithAimed: {rule}");
        Arm(arena);
        var fired = Fired(Panic(arena, arena.Soldier, BattleUnitStatus.Berserk, 60));
        Assert.Equal(shots, fired.Count);
        Assert.All(fired, static shot => Assert.Equal(BattleAimKind.AimedShot, shot.Kind));
        Assert.Equal((0, 65), (arena.Soldier.TimeUnits, arena.Soldier.Morale));
    }

    [Fact]
    public void ABerserkUnitShootsAtTheNearestUnitItSeesAndOtherwiseAtARandomTileWithinSix()
    {
        // The nearest of two seen units: the alien at 5 tiles, a closer one 3 tiles away to the south.
        var arena = Make(gun: "tuSnap: 20\naccuracySnap: 100");
        Arm(arena);
        var near = new BattleUnit(41, BattleFaction.Hostile, BattleController.Ai) { Stats = arena.Alien.Stats, ArmorId = arena.Alien.ArmorId, ArmorSize = 1, UnitType = arena.Alien.UnitType, Health = 100 };
        arena.Battle.AddUnit(near);
        arena.Battle.SetTile(near, At(10, 13));
        arena.Soldier.ClearVisibleUnits();
        arena.Soldier.AddToVisibleUnits(arena.Alien.Id);
        arena.Soldier.AddToVisibleUnits(near.Id);
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Berserk, 60);
        // It turned to the south (two eighths: the turn costs 2 of the 60, the 58 left pay four snap shots of 12), and the one draw is the flight's roll.
        Assert.Equal(4, arena.Soldier.Direction);
        Assert.Equal(4, Fired(events).Count);
        Assert.Equal(1, ((ScriptedDraws)arena.Battle.Random).Calls.Count(static call => call.Maximum == 99 && call.Minimum == 0 && call.Result == 60));
    }

    [Fact]
    public void ABerserkUnitThatSeesNobodyShootsAtARandomTileWithinSixAndTurnsToIt()
    {
        var arena = Make(gun: "tuSnap: 20\naccuracySnap: 100");
        Arm(arena);
        arena.Soldier.ClearVisibleUnits();
        // The roll of 60, then the tile 6 west and 0 north: the soldier turns round (four eighths of 1 time unit) and the 56 left pay four snap shots.
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Berserk, 60, -6, 0);
        var calls = ((ScriptedDraws)arena.Battle.Random).Calls;
        Assert.Equal(((-6, 6), (-6, 6)), ((calls[1].Minimum, calls[1].Maximum), (calls[2].Minimum, calls[2].Maximum)));
        Assert.Equal(6, arena.Soldier.Direction);
        Assert.Equal(4, Fired(events).Count);
        Assert.Equal((BattleUnitStatus.Standing, 0), (arena.Soldier.Status, arena.Soldier.TimeUnits));
    }

    [Fact]
    public void ABerserkUnitTurnsEvenWhenItCannotPayForTheShotAfterTheTurn()
    {
        // 15 time units pay a snap shot (12) but not the turn of four eighths (4) and the shot: the unit turns, pays for the turn, and does not shoot.
        var arena = Make(gun: "tuSnap: 20\naccuracySnap: 100", timeUnits: 15);
        Arm(arena);
        arena.Soldier.ClearVisibleUnits();
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Berserk, 60, -6, 0);
        Assert.Empty(Fired(events));
        Assert.Equal((6, BattleUnitStatus.Standing, 0), (arena.Soldier.Direction, arena.Soldier.Status, arena.Soldier.TimeUnits));
        Assert.Equal(65, arena.Soldier.Morale);
    }

    [Fact]
    public void ABerserkUnitTakenOutByItsOwnExplosiveShotStopsShootingAndStaysOut()
    {
        // The alien stands next to the soldier and the round is a blast of 80 points: the soldier, at 5 health, dies in it after the first shot, and no more follow.
        var arena = Make(gun: "tuSnap: 20\naccuracySnap: 100", clip: "power: 80\ndamageType: 2\ndamageAlter: {RandomType: 3}");
        Arm(arena);
        arena.Stand(arena.Alien, 11, 10, 6);
        arena.Soldier.Health = 5;
        arena.Soldier.ClearVisibleUnits();
        arena.Soldier.AddToVisibleUnits(arena.Alien.Id);
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Berserk, 60);
        Assert.Single(Fired(events));
        Assert.Equal(BattleUnitStatus.Dead, arena.Soldier.Status);
        Assert.True(arena.Soldier.IsOut);
    }

    [Theory]
    [InlineData("tuAuto: 20\nconfAuto: {shots: 3}\naccuracyAuto: 100", 0)]
    [InlineData("tuSnap: 20\naccuracySnap: 100", 1)]
    [InlineData("tuAimed: 20\naccuracyAimed: 100", 2)]
    public void ABerserkUnitDoesNotShootAWeaponTheRulesForbidEvenWhenItCanPayForTheShot(string gun, int rule)
    {
        // An underwater-only weapon on the surface (depth 0): the shot is paid for, yet no shot of any of the three kinds is taken.
        var arena = Make(gun: gun + "\nunderwaterOnly: true", global: $"constants:\n  - extendedBerserkWithAimed: {Math.Max(rule, 1)}");
        Arm(arena);
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Berserk, 60);
        Assert.Empty(Fired(events));
        Assert.Equal((BattleUnitStatus.Standing, 0, 65), (arena.Soldier.Status, arena.Soldier.TimeUnits, arena.Soldier.Morale));
        // The same gun with the rule lifted shoots (the control that the cost was payable).
        var control = Make(gun: gun, global: $"constants:\n  - extendedBerserkWithAimed: {Math.Max(rule, 1)}");
        Arm(control);
        Assert.NotEmpty(Fired(Panic(control, control.Soldier, BattleUnitStatus.Berserk, 60)));
    }

    [Fact]
    public void ABerserkUnitWithNoUsableWeaponOnlyLosesItsTimeUnits()
    {
        var arena = Make();
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Berserk, 60);
        Assert.Equal(Panicked(arena, true, false), Assert.Single(events));
        Assert.Equal((BattleUnitStatus.Standing, 0, 65), (arena.Soldier.Status, arena.Soldier.TimeUnits, arena.Soldier.Morale));
    }

    [Fact]
    public void AFreeTurnPaysNothingForTheTurnOfTheBerserkShot()
    {
        // The turn's cost is taken once in the panic state; the turn state itself charges nothing. The alien is behind the soldier: the turn costs 4, so 52 time
        // units leave 48, which pay four snap shots (a second charge for the turn would leave 44 and three shots).
        var arena = Make(gun: "tuSnap: 20\naccuracySnap: 100", timeUnits: 52);
        Arm(arena);
        arena.Stand(arena.Alien, 5, 10, 2);
        arena.Soldier.ClearVisibleUnits();
        arena.Soldier.AddToVisibleUnits(arena.Alien.Id);
        var events = Panic(arena, arena.Soldier, BattleUnitStatus.Berserk, 60);
        Assert.Equal(6, arena.Soldier.Direction);
        Assert.Equal(4, Fired(events).Count);
    }
}
