using System.Text.Json;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleWalkTests;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 3 S18b: a walk that takes a step a command, so that the player can cancel it between them (ADR 0055, "A walk is cancelled between its steps"; <c>UnitWalkBState::think</c> and
/// <c>cancel</c>). Each arena is walked twice, whole and in steps, and must be the same after both: what the save holds, what no save holds, the random draws and the events.
/// </summary>
public sealed class BattleWalkStepsTests
{
    private const string PlainGrenade = "- type: GRENADE\n    battleType: 4\n    weight: 1";

    /// <summary>One arena: where the soldier goes, how the walk ends and how many commands it takes in steps.</summary>
    private sealed record Case(Func<Arena> Make, BattlePosition Target, BattleWalkStop Stop, int Commands, BattleMoveType Move = BattleMoveType.Normal, bool Ignore = false,
        Func<Arena, BattleUnit>? Walker = null);

    private static readonly Dictionary<string, Case> Cases = new(StringComparer.Ordinal)
    {
        ["straight"] = new(() => Make(), At(13, 10), BattleWalkStop.Arrived, 3),
        ["one step"] = new(() => Make(), At(11, 10), BattleWalkStop.Arrived, 1),
        ["a turn before the first step"] = new(() => Make(suitExtra: "    turnCost: 2\n    turnBeforeFirstStep: true\n"), At(10, 13), BattleWalkStop.Arrived, 3),
        // The way round the door bends, and the turns after the first step are free.
        ["a bend"] = new(() => Changed(Make(suitExtra: "    turnCost: 2\n    turnBeforeFirstStep: true\n"), static arena => arena.Put(11, 10, 0, BattleTilePart.WestWall, SwingDoorCost)),
            At(12, 10), BattleWalkStop.Arrived, 2),
        ["a sighting"] = new(Hidden, At(16, 10), BattleWalkStop.SpottedUnits, 2),
        ["a sighting ignored"] = new(Hidden, At(16, 10), BattleWalkStop.Arrived, 6, Ignore: true),
        ["a sighting in a turn"] = new(() => Changed(Make(suitExtra: "    turnCost: 2\n"), static arena =>
        {
            // South east first, then north: the turn after the first step shows the alien, and is free.
            arena.Stand(arena.Alien, 11, 4, 6);
            arena.Put(10, 10, 0, BattleTilePart.NorthWall, SolidWall);
            arena.Put(11, 10, 0, BattleTilePart.NorthWall, SolidWall);
            arena.Put(12, 10, 0, BattleTilePart.NorthWall, SolidWall);
        }), At(11, 7), BattleWalkStop.SpottedUnits, 2),
        ["out of time units"] = new(() => Changed(Make(), static arena => arena.Soldier.TimeUnits = 9), At(14, 10), BattleWalkStop.NotEnoughTimeUnits, 3),
        ["out of energy"] = new(() => Changed(Make(), static arena => arena.Soldier.Energy = 5), At(14, 10), BattleWalkStop.NotEnoughEnergy, 3),
        ["the reserve"] = new(() => Changed(Make(), static arena =>
        {
            var gun = arena.Battle.InventoryOf(arena.Soldier).Single(static item => item.ItemType == "GUN" && item.Slot == "STR_RIGHT_HAND");
            arena.Battle.TimeUnitsReserved = (int)BattleActionType.AimedShot;
            arena.Soldier.TimeUnits = BattleActionCost.For(arena.Rules, BattleActionType.AimedShot, arena.Soldier, gun).Time + 9;
        }), At(14, 10), BattleWalkStop.ReservedTimeUnits, 3),
        ["a door"] = new(() => Changed(Make(), static arena => Row(arena, 12, SwingDoorCost)), At(13, 10), BattleWalkStop.Arrived, 3),
        // The part before the door ends once more after it has opened.
        ["a UFO door"] = new(() => Changed(Make(), static arena => Row(arena, 12, UfoDoorCost)), At(13, 10), BattleWalkStop.Arrived, 4, Ignore: true),
        ["a sighting through a UFO door"] = new(() => Changed(Make(), static arena => Row(arena, 12, UfoDoorCost)), At(14, 10), BattleWalkStop.SpottedUnits, 3),
        // The end of the walk names both.
        ["two sightings through a UFO door"] = new(() => Changed(Make(), static arena =>
        {
            Row(arena, 12, UfoDoorCost);
            var alien = arena.Alien;
            arena.Battle.AddUnit(new BattleUnit(1000001, BattleFaction.Hostile, alien.Controller) { Stats = alien.Stats, Health = alien.Health, TimeUnits = alien.TimeUnits, ArmorId = alien.ArmorId, UnitType = alien.UnitType });
            var other = arena.Battle.UnitById(1000001)!;
            other.BindRules(arena.Rules);
            arena.Stand(other, 15, 11, 6);
        }), At(14, 10), BattleWalkStop.SpottedUnits, 3),
        ["standing up before a UFO door"] = new(() => Changed(Kneeling(1), static arena => Row(arena, 11, UfoDoorCost), see: false), At(13, 10), BattleWalkStop.Arrived, 3),
        // The unit stands on nothing at the top of the ladder while the door before the ledge opens, so the jump comes in the same command.
        ["a UFO door at a ladder's top"] = new(() => Changed(Make(), static arena =>
        {
            arena.Put(11, 10, 0, BattleTilePart.ObjectPart, GravLift);
            arena.Put(12, 10, 1, BattleTilePart.Floor, Floor);
            arena.Put(12, 10, 1, BattleTilePart.WestWall, UfoDoorCost);
            arena.Put(13, 10, 1, BattleTilePart.Floor, Floor);
        }), At(13, 10, 1), BattleWalkStop.Arrived, 3),
        ["a stair"] = new(() => Changed(Make(), static arena =>
        {
            arena.Put(11, 10, 0, BattleTilePart.Floor, RampLow);
            arena.Put(12, 10, 0, BattleTilePart.Floor, RampHigh);
            arena.Put(13, 10, 1, BattleTilePart.Floor, Floor);
        }), At(13, 10, 1), BattleWalkStop.Arrived, 3),
        // The jump from the top of the ladder ends on the ledge: between the two the unit stands on nothing.
        ["a ladder"] = new(() => Changed(Make(), static arena =>
        {
            arena.Put(11, 10, 0, BattleTilePart.ObjectPart, GravLift);
            arena.Put(12, 10, 1, BattleTilePart.Floor, Floor);
            arena.Put(13, 10, 1, BattleTilePart.Floor, Floor);
        }), At(13, 10, 1), BattleWalkStop.Arrived, 3),
        ["a flight"] = new(() => Changed(Make(flying: true), static arena => arena.Clear(12, 10, 0, BattleTilePart.Floor)), At(13, 10, 1), BattleWalkStop.Arrived, 4),
        ["a fall"] = new(Ledge, At(13, 10), BattleWalkStop.Arrived, 3),
        // The unit below steps aside.
        ["a fall onto a unit"] = new(() => Changed(Ledge(), static arena =>
        {
            arena.Stand(arena.Alien, 11, 10, 6);
            arena.See();
            arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false);
        }, see: false), At(14, 10), BattleWalkStop.Arrived, 4),
        // The fall shows the soldier the unit below, which the walk notices after its next step only: that step comes in the same command.
        ["a sighting in a fall"] = new(() => Changed(Ledge(), static arena =>
        {
            arena.Stand(arena.Alien, 11, 10, 6);
            arena.See();
            arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false);
            arena.Soldier.UnitsSpottedThisTurn.Clear();
            arena.Soldier.ClearVisibleUnits();
        }, see: false), At(14, 10), BattleWalkStop.SpottedUnits, 1),
        ["a unit in the way"] = new(() => Changed(Make(edit: static rules => rules.Replace("standHeight: 22", "standHeight: 30", StringComparison.Ordinal)), static arena =>
        {
            arena.Put(10, 10, 1, BattleTilePart.Floor, Floor);
            arena.Put(11, 10, 1, BattleTilePart.Floor, Floor);
            arena.Battle.SetTile(arena.Soldier, At(10, 10, 1));
            arena.Stand(arena.Alien, 12, 10, 6);
            arena.See();
            arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false);
        }, see: false), At(12, 10, 1), BattleWalkStop.UnitInTheWay, 2),
        ["reaction fire"] = new(() => Changed(Hidden(), static arena => GunFor(arena.Battle, arena.Alien), see: false), At(16, 10), BattleWalkStop.ReactionFire, 2, Ignore: true),
        ["standing up"] = new(() => Changed(Make(), static arena => arena.Soldier.Kneeled = true), At(13, 10), BattleWalkStop.Arrived, 3),
        // The reaction to the standing up waits for the end of the walk, or of the step, and then finds nobody.
        ["standing up in sight"] = new(() => Kneeling(1), At(13, 10), BattleWalkStop.Arrived, 3),
        // A large unit still stands on the tile after a step to the west, where the reaction would hit it.
        ["a large unit standing up in sight"] = new(() => Kneeling(2), At(6, 10), BattleWalkStop.Arrived, 3, Ignore: true),
        ["a proximity grenade"] = new(() => Changed(Make(edit: static rules => Replaced(rules, PlainGrenade,
            "- type: GRENADE\n    battleType: 5\n    weight: 1\n    power: 50\n    damageType: 2\n    damageAlter: {RandomType: 3}")),
            static arena => arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { FuseEnabled = true, FuseTimer = 2 }, At(13, 11))),
            At(14, 10), BattleWalkStop.ProximityExplosion, 2),
        ["a burner"] = new(() => Changed(Make(suitExtra: "    specab: 2\n"), static arena => Cover(arena, BurnFloor, 0)), At(13, 10), BattleWalkStop.Arrived, 3),
        // The fall through the burnt floor waits for the end of the walk, which has no further step to take.
        ["a floor burnt through"] = new(() => Changed(Make(suitExtra: "    specab: 2\n"), static arena =>
        {
            Cover(arena, BrittleFloor, 1);
            arena.Battle.SetTile(arena.Soldier, At(10, 10, 1));
        }), At(13, 10, 1), BattleWalkStop.PathBlocked, 1),
        // Over a ladder it can step on through the door, and as it waits to fall meanwhile, the walk does not end there.
        ["a floor burnt through over a ladder before a UFO door"] = new(() => Changed(Make(suitExtra: "    specab: 2\n"), static arena =>
        {
            for (var x = 10; x <= 13; x++) arena.Put(x, 10, 1, BattleTilePart.Floor, x == 11 ? BrittleFloor : BurnFloor);
            arena.Put(11, 10, 0, BattleTilePart.ObjectPart, GravLift);
            arena.Put(12, 10, 1, BattleTilePart.WestWall, UfoDoorCost);
            arena.Battle.SetTile(arena.Soldier, At(10, 10, 1));
        }), At(13, 10, 1), BattleWalkStop.Arrived, 1, Ignore: true),
        ["a run"] = new(() => Make(suitExtra: "    allowsRunning: true\n    allowsStrafing: true\n"), At(13, 10), BattleWalkStop.Arrived, 3, BattleMoveType.RunOrStrafe),
        ["a sneak"] = new(() => Make(suitExtra: "    allowsSneaking: true\n"), At(13, 10), BattleWalkStop.Arrived, 3, BattleMoveType.Sneak),
        ["a long strafe"] = new(() => Make(suitExtra: "    allowsStrafing: true\n"), At(10, 13), BattleWalkStop.Arrived, 3, BattleMoveType.Strafe),
        ["a strafe"] = new(() => Make(suitExtra: "    allowsStrafing: true\n"), At(10, 11), BattleWalkStop.Arrived, 1, BattleMoveType.Strafe),
        // The way round a closed door is cheaper than the one step, and the unit keeps its facing all the way.
        ["a strafe round a door"] = new(() => Changed(Make(edit: static rules => Replaced(Replaced(rules, "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n",
            "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n    isBrutal: true\n"), "  - type: SMALL_VEHICLE_ARMOR\n", "  - type: SMALL_VEHICLE_ARMOR\n    allowsStrafing: true\n")), static arena =>
        {
            arena.Battle.ChangeFaction(arena.Alien, BattleFaction.Player);
            arena.Alien.Controller = BattleController.Human(0);
            arena.Alien.MovementType = 1;
            arena.Alien.TimeUnits = 60;
            arena.Alien.Energy = 60;
            arena.Put(15, 10, 0, BattleTilePart.WestWall, UfoDoorCost);
        }), At(14, 10), BattleWalkStop.Arrived, 2, BattleMoveType.Strafe, Walker: static arena => arena.Alien),
        ["a light at night"] = new(() => Changed(Flat(personalLight: true, edit: static rules => Replaced(rules, "    shade: 0\n    width: 30", "    shade: 15\n    width: 30")),
            static arena => arena.Stand(arena.Alien, 24, 10, 6)), At(14, 10), BattleWalkStop.Arrived, 4),
    };

    public static TheoryData<string> Arenas => [.. Cases.Keys];

    private static Arena Changed(Arena arena, Action<Arena> change, bool see = true)
    {
        change(arena);
        if (see) arena.See();
        return arena;
    }

    /// <summary>The alien stands behind a wall block, and the soldier sees it on the way east.</summary>
    private static Arena Hidden() => Changed(Make(), static arena =>
    {
        arena.Stand(arena.Alien, 14, 8, 6);
        arena.Put(12, 9, 0, BattleTilePart.ObjectPart, Wall);
    });

    private static Arena Ledge() => Changed(Make(), static arena =>
    {
        arena.Put(10, 10, 1, BattleTilePart.Floor, Floor);
        arena.Put(11, 10, 1, BattleTilePart.Floor, Floor);
        arena.Clear(11, 10, 1, BattleTilePart.Floor);
        arena.Battle.SetTile(arena.Soldier, At(10, 10, 1));
    });

    /// <summary>The alien south of the kneeling soldier sees it stand up, and looks away once the soldier has taken a step.</summary>
    private static Arena Kneeling(int size)
    {
        const string OneLoft = "storeItem: SUPPLY\n    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [3]";
        var arena = Make(suitExtra: "    allowsKneeling: true\n",
            edit: rules => size == 1 ? rules : Replaced(rules, OneLoft, OneLoft.Replace("[3]", "[3, 3, 3, 3]\n    size: 2", StringComparison.Ordinal)
                .Replace("[CORPSE]", "[CORPSE, CORPSE, CORPSE, CORPSE]", StringComparison.Ordinal)));
        GunFor(arena.Battle, arena.Alien);
        arena.Stand(arena.Alien, size == 2 ? 11 : 10, 15, 0);
        if (size == 2)
        {
            // (A soldier in a large armor starts without it.)
            arena.Soldier.ArmorId = "SUIT";
            arena.Soldier.BindRules(arena.Rules);
            arena.Soldier.ArmorSize = 2;
            arena.Battle.SetTile(arena.Soldier, At(20, 20));
            arena.Battle.SetTile(arena.Soldier, At(10, 10));
        }
        arena.See();
        arena.Soldier.Kneeled = true;
        arena.Battle.AfterWalkStep = _ => arena.Alien.SetDirection(4);
        return arena;
    }

    private static void Row(Arena arena, int x, int wall)
    {
        for (var y = 0; y < 30; y++) arena.Put(x, y, 0, BattleTilePart.WestWall, wall);
    }

    private static void Cover(Arena arena, int floor, int z)
    {
        for (var x = 8; x <= 16; x++)
            for (var y = 9; y <= 11; y++) arena.Put(x, y, z, BattleTilePart.Floor, floor);
    }

    /// <summary>The save of the battle, the random numbers, and what no save holds.</summary>
    private static string State(Arena arena) => JsonSerializer.Serialize(arena.Battle.Capture()) + $"\nrandom {arena.Campaign.Random.State}\n" +
        string.Join('\n', arena.Battle.Units.Select(static unit =>
            $"{unit.Id} from {unit.LastPosition} moved {unit.MotionPoints} sees {string.Join(',', unit.VisibleUnits)} saw {string.Join(',', unit.UnitsSpottedThisTurn)} face {unit.FaceDirection}")) +
        "\nviews " + string.Join(',', Enumerable.Range(0, arena.Map.TileCount).Select(arena.Map.Visibility)) +
        "\nlight " + string.Join(',', Enumerable.Range(0, arena.Map.TileCount).Select(tile => arena.Battle.Field.TileShade(arena.Map.PositionOf(tile))));

    private static string Text(ICampaignEvent raised) => raised.GetType().Name + " " + JsonSerializer.Serialize(raised, raised.GetType());

    /// <summary>Walks a step a command until the walk is over: the events of the whole, with the ends of the steps added up into the last one, and the number of commands.</summary>
    private static (List<ICampaignEvent> Events, int Commands) Steps(Arena arena, WalkUnit command)
    {
        var all = new List<ICampaignEvent>();
        var (steps, timeUnits, energy) = (0, 0, 0);
        command = command with { StepLimit = 1 };
        for (var commands = 1; commands < 50; commands++)
        {
            var events = Events(arena.Campaign.Execute(command));
            var end = events.OfType<UnitWalkEnded>().Single();
            (steps, timeUnits, energy) = (steps + end.Steps, timeUnits + end.TimeUnitsSpent, energy + end.EnergySpent);
            Assert.Equal(end.Stop == BattleWalkStop.StepLimit, end.Rest is not null);
            if (end.Rest is not { } rest)
            {
                all.AddRange(events.Select(raised => ReferenceEquals(raised, end) ? end with { Steps = steps, TimeUnitsSpent = timeUnits, EnergySpent = energy } : raised));
                return (all, commands);
            }
            // Nothing is kept between two commands: the unit stands on something, and nothing else waits.
            var unit = arena.Battle.Units.Single(unit => unit.Id == command.UnitId);
            Assert.Equal((BattleUnitStatus.Standing, true), (unit.Status, !unit.HaveNoFloorBelow || unit.MovementType == 1));
            Assert.Empty(arena.Battle.FallingUnits);
            Assert.False(arena.Battle.HasPendingStates);
            Assert.Same(end, events[^1]);
            all.AddRange(events.Where(raised => !ReferenceEquals(raised, end)));
            command = command with { Move = rest.Move, Route = rest.Directions, KeepsFacing = rest.KeepsFacing, SpottedCount = rest.SpottedCount };
        }
        throw new InvalidOperationException("The walk does not end.");
    }

    [Theory]
    [MemberData(nameof(Arenas))]
    public void AWalkInStepsIsTheWholeWalk(string name)
    {
        var arena = Cases[name];
        var (whole, parts) = (arena.Make(), arena.Make());
        Assert.Equal(State(whole), State(parts));
        var command = new WalkUnit((arena.Walker?.Invoke(whole) ?? whole.Soldier).Id, arena.Target, arena.Move, arena.Ignore);
        var events = Events(whole.Campaign.Execute(command));
        var (stepped, commands) = Steps(parts, command);
        Assert.Equal(arena.Stop, events.OfType<UnitWalkEnded>().Single().Stop);
        Assert.Equal(events.Select(Text), stepped.Select(Text));
        Assert.Equal(State(whole), State(parts));
        Assert.Equal(arena.Commands, commands);
        if (name == "a strafe round a door") Assert.True(events.OfType<UnitStepped>().Count() > 1);
    }

    /// <summary>UnitWalkBState::cancel after the first step drops the path, and the walk ends as one that has arrived: its light and sight are taken once more.</summary>
    [Theory]
    [InlineData("straight")]
    [InlineData("a light at night")]
    public void ACancelledWalkIsTheWalkToTheTileThatItReached(string name)
    {
        var (shorter, cancelled) = (Cases[name].Make(), Cases[name].Make());
        var soldier = shorter.Soldier.Id;
        var events = Events(shorter.Campaign.Execute(new WalkUnit(soldier, At(12, 10))));
        var first = Events(cancelled.Campaign.Execute(new WalkUnit(soldier, At(14, 10)) { StepLimit = 2 }));
        Assert.Equal((BattleWalkStop.StepLimit, 2, 8, 4, At(12, 10)), End(first) is var end ? (end.Stop, end.Steps, end.TimeUnitsSpent, end.EnergySpent, end.Position) : default);
        Assert.Equal([2, 2], End(first).Rest!.Directions);
        var last = Events(cancelled.Campaign.Execute(new WalkUnit(soldier, At(14, 10)) { StepLimit = 1, Route = [] }));
        Assert.Equal(new UnitWalkEnded(soldier, BattleWalkStop.Arrived, 0, 0, 0, At(12, 10)), End(last));
        Assert.Equal(events.SkipLast(1).Select(Text), first.SkipLast(1).Concat(last.SkipLast(1)).Select(Text));
        Assert.Equal(State(shorter), State(cancelled));
    }

    [Fact]
    public void ARouteIsFollowedWithoutANewPlanAndEveryStepIsChecked()
    {
        var arena = Make();
        var soldier = arena.Soldier.Id;
        var rest = End(Events(arena.Campaign.Execute(new WalkUnit(soldier, At(14, 10)) { StepLimit = 1 }))).Rest!;
        Assert.Equal((0, BattleMoveType.Normal), (rest.PlayerSlot, rest.Move));
        Assert.Equal([2, 2, 2], rest.Directions);
        // A wall that a new plan would go round stops the walk, as it stops the whole one: an end, not a refusal, though nothing has changed.
        arena.Put(13, 10, 0, BattleTilePart.WestWall, SolidWall);
        var events = Walk(arena, new WalkUnit(soldier, At(14, 10)) { Route = rest.Directions });
        Assert.Equal([new UnitStepped(soldier, At(11, 10), At(12, 10), 2, 4, 2), new UnitWalkEnded(soldier, BattleWalkStop.PathBlocked, 1, 4, 2, At(12, 10))], events);
        Assert.Equal([new UnitWalkEnded(soldier, BattleWalkStop.PathBlocked, 0, 0, 0, At(12, 10))], Walk(arena, new WalkUnit(soldier, At(14, 10)) { Route = [2, 2] }));
        // A walker cannot be told to fly, or to leave the map.
        Assert.Equal([new UnitWalkEnded(soldier, BattleWalkStop.PathBlocked, 0, 0, 0, At(12, 10))], Walk(arena, new WalkUnit(soldier, At(14, 10)) { Route = [BattleUnit.DirectionUp] }));
        arena.Battle.SetTile(arena.Soldier, At(0, 10));
        Assert.Equal(BattleWalkStop.PathBlocked, End(Walk(arena, new WalkUnit(soldier, At(14, 10)) { Route = [6] })).Stop);
    }

    /// <summary>A strafe to the next tile that goes round a door is cancelled as any walk, with the facing that it kept.</summary>
    [Fact]
    public void AStrafeThatGoesTheLongWayRoundIsCancelledAfterAStep()
    {
        var arena = Cases["a strafe round a door"].Make();
        var (unit, facing, start) = (arena.Alien, arena.Alien.Direction, arena.Alien.Position!.Value);
        var walk = new WalkUnit(unit.Id, At(14, 10), BattleMoveType.Strafe) { StepLimit = 1 };
        var end = End(Events(arena.Campaign.Execute(walk)));
        Assert.Equal((BattleWalkStop.StepLimit, 1, true), (end.Stop, end.Steps, end.Rest!.KeepsFacing));
        var reached = end.Position;
        Assert.NotEqual(start, reached);
        end = End(Events(arena.Campaign.Execute(walk with { Route = [], KeepsFacing = true })));
        Assert.Equal((BattleWalkStop.Arrived, 0, reached, facing), (end.Stop, end.Steps, end.Position, unit.Direction));
    }

    /// <summary>A route of cheap steps back and forth, each with a half turn, takes more cycles than a planned path of the map's size ever does, and still ends.</summary>
    [Fact]
    public void ALongRouteOfCheapStepsIsWalkedToItsEnd()
    {
        const int Steps = 240;
        var arena = Make(suitExtra: "    moveCost: {walkPercent: [25, 0]}\n");
        arena.Soldier.TimeUnits = Steps;
        var end = End(Events(arena.Campaign.Execute(new WalkUnit(arena.Soldier.Id, At(11, 10)) { Route = [.. Enumerable.Range(0, Steps).Select(static step => step % 2 == 0 ? 2 : 6)] })));
        Assert.Equal(new UnitWalkEnded(arena.Soldier.Id, BattleWalkStop.Arrived, Steps, Steps, 0, At(10, 10)), end);
    }

    [Fact]
    public void ARouteThatTheHostWouldNotTellIsRefusedBeforeAnyChange()
    {
        var arena = Make(suitExtra: "    allowsRunning: true\n    allowsStrafing: true\n");
        var state = State(arena);
        var walk = new WalkUnit(arena.Soldier.Id, At(13, 10));
        foreach (var refused in new[]
        {
            walk with { StepLimit = -1 }, walk with { Route = [2, 10] }, walk with { Route = [-1] }, walk with { Route = [2], Move = BattleMoveType.RunOrStrafe },
            walk with { KeepsFacing = true, Move = BattleMoveType.Strafe }, walk with { Route = [2], KeepsFacing = true }, walk with { SpottedCount = 1 },
            walk with { Route = [2], SpottedCount = 2 }, walk with { Route = [2], SpottedCount = -1 },
            walk with { Route = [.. Enumerable.Repeat(2, arena.Map.TileCount + 1)] },
        })
            Assert.Equal("battle.walk-route-invalid", Refusal(arena.Campaign.Execute(refused)));
        Assert.Equal(state, State(arena));
    }

    /// <summary>The way that is left may lead over what the side does not know, so not even the other players of the side get it.</summary>
    [Fact]
    public void OnlyThePlayerOfTheUnitIsToldTheRestOfTheWalk()
    {
        var arena = Make();
        arena.Soldier.Controller = BattleController.Human(2);
        var end = End(Events(arena.Campaign.Execute(new WalkUnit(arena.Soldier.Id, At(13, 10)) { StepLimit = 1 })));
        Assert.Equal(2, end.Rest!.PlayerSlot);
        var host = ((ICampaignQueryProvider)arena.Campaign).GetQuery<IBattleHostQueries>()!;
        UnitWalkEnded Told(BattleViewer viewer) => Assert.IsType<UnitWalkEnded>(Assert.Single(host.FilterEvents([end], () => viewer)));
        Assert.Same(end, Told(new BattleViewer(BattleFaction.Player, 2)));
        Assert.Equal(end with { Rest = null }, Told(new BattleViewer(BattleFaction.Player)));
        arena.Battle.SetSpotted(arena.Soldier, BattleFaction.Hostile, true);
        arena.Battle.Events.Add(end = end with { });
        Assert.Equal(new UnitWalkEnded(arena.Soldier.Id, BattleWalkStop.Arrived, 0, 0, 0, At(11, 10)), Told(new BattleViewer(BattleFaction.Hostile, 2)));
    }

    private static IReadOnlyList<ICampaignEvent> Walk(Arena arena, WalkUnit command) => [.. Actions(Events(arena.Campaign.Execute(command))).Select(Outcome)];
}
