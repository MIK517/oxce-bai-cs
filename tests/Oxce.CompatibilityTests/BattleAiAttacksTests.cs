using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S19: the classic AI's attacks (<c>scoreFiringMode</c>, <c>extendedFireModeChoice</c>, <c>selectSpottedUnitForSniper</c>, <c>sniperAction</c>, <c>selectMeleeOrRanged</c>, <c>meleeAction</c>,
/// <c>projectileAction</c>, <c>grenadeAction</c> and the throw's danger zone) on the flat arena of the damage tests: the soldier at (10, 10), the alien at (15, 10), the draws scripted.
/// </summary>
public sealed class BattleAiAttacksTests
{
    private const string Shots = "tuAuto: 20\ntuSnap: 20\ntuAimed: 40\nconfAuto: {shots: 3}\nconfSnap: {shots: 1}\nconfAimed: {shots: 1}\naccuracyAuto: 100\naccuracySnap: 100\naccuracyAimed: 100";
    private const string Stab = "- type: STAB\n    battleType: 3\n    clipSize: -1\n    tuMelee: 50\n    power: 70\n  - type: GRENADE\n    battleType: 4\n    weight: 1";

    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    private const string Proxy = "- type: PROXY\n    battleType: 5\n    weight: 1\n    power: 50\n    damageType: 2\n    costThrow: {time: 25}\n  - type: GRENADE\n    battleType: 4\n    weight: 1";

    private static Arena Build(string gun = Shots, string global = "", string unitExtra = "", string grenade = "", string clip = "", bool stab = false, bool proxy = false, string soldierExtra = "", bool big = false)
    {
        var arena = Duel(gun: gun, global: global.Length == 0 ? "ai: {useDelayGrenade: 0, useDelayBlaster: 0}" : global, unitExtra: unitExtra, grenade: grenade, clip: clip, soldierExtra: soldierExtra,
            more: rules =>
            {
                if (stab) rules = Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", Stab);
                else if (proxy) rules = Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", Proxy);
                return big ? Replaced(rules, "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n", "  - type: ALIEN\n    armor: VEHICLE_ARMOR\n") : rules;
            });
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = false } };
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, Strength = 200, Throwing = 100 };
        arena.Alien.TimeUnits = 60;
        arena.Alien.Energy = 60;
        ((List<BattleNode>)typeof(BattleMap).GetField("_nodes", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(arena.Map)!).Clear();
        arena.Alien.Ai = new BattleAiState(BattleFaction.Hostile, arena.Alien.TimeUnits);
        arena.Alien.Aggression = 1;
        return arena;
    }

    private static void Spot(BattleUnit unit) => unit.TurnsSinceSpotted[(int)BattleFaction.Hostile] = 0;

    /// <summary>The unit's memory as a think leaves it, the soldier spotted and the target, the gun in the unit's hand the attack's weapon.</summary>
    private static (ClassicAiMemory Memory, BattleItem Gun) Armed(Arena arena)
    {
        Spot(arena.Soldier);
        var ai = arena.Alien.Ai ??= new BattleAiState(BattleFaction.Hostile, arena.Alien.TimeUnits);
        var memory = ai.Classic ??= new ClassicAiMemory(arena.Alien);
        memory.Pathfinder = new BattlePathfinder(arena.Battle, arena.Rules);
        memory.Reachable = memory.ReachableWithAttack = memory.Pathfinder.FindReachable(arena.Alien, new BattleActionCost(arena.Alien), out _);
        var gun = GunFor(arena.Battle, arena.Alien);
        memory.AttackAction.Weapon = gun;
        memory.AggroTarget = arena.Soldier;
        return (memory, gun);
    }

    private static BattleItem Belt(Arena arena, string type)
    {
        var item = new BattleItem(arena.Battle.TakeItemId(), type) { OwnerUnitId = arena.Alien.Id, Slot = "STR_BELT" };
        arena.Battle.AddItem(item);
        return item;
    }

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

    /// <summary>A solid wall on every level of the tiles of one column of the map, from side to side.</summary>
    private static void Barrier(Arena arena, int x)
    {
        for (var z = 0; z < arena.Map.Height; z++)
            for (var y = 0; y < arena.Map.Length; y++) arena.Put(x, y, z, BattleTilePart.ObjectPart, SolidWall);
    }

    // ---- scoreFiringMode ----

    [Fact]
    public void AFiringModeScoresItsAccuracyTimesTheShotsAndTheUnitsTimeUnitsOverTheModesCost()
    {
        var arena = Build();
        var (memory, gun) = Armed(arena);
        int Score(BattleActionType type, BattleItem? weapon = null, bool line = false) => arena.Battle.ScoreFiringMode(arena.Alien, memory, type, weapon ?? gun, arena.Soldier, line);
        var accuracy = arena.Battle.FiringAccuracy(arena.Alien, gun, BattleActionType.SnapShot);
        Assert.True(accuracy > 0);
        // The costs are percentages of the 60 time units: snap and auto 20 percent (12), aimed 40 (24). Snap is one shot, auto three.
        Assert.Equal(accuracy * 60 / 12, Score(BattleActionType.SnapShot));
        Assert.Equal(accuracy * 3 * 60 / 12, Score(BattleActionType.AutoShot));
        Assert.Equal(arena.Battle.FiringAccuracy(arena.Alien, gun, BattleActionType.AimedShot) * 60 / 24, Score(BattleActionType.AimedShot));
        // No type or no weapon: nothing.
        Assert.Equal(0, Score(BattleActionType.None));
        Assert.Equal(0, arena.Battle.ScoreFiringMode(arena.Alien, memory, BattleActionType.SnapShot, null, arena.Soldier, false));
        // A mode the weapon has no cost for does not exist.
        var bare = Build(gun: "tuSnap: 20\naccuracySnap: 100");
        var (bareMemory, bareGun) = Armed(bare);
        Assert.Equal(0, bare.Battle.ScoreFiringMode(bare.Alien, bareMemory, BattleActionType.AutoShot, bareGun, bare.Soldier, false));
        Assert.True(bare.Battle.ScoreFiringMode(bare.Alien, bareMemory, BattleActionType.SnapShot, bareGun, bare.Soldier, false) > 0);
    }

    [Fact]
    public void ADistanceBeyondTheAimedRangeOrBelowTheMinimumTakesTheDropoffOffAndOutOfRangeScoresNothing()
    {
        // The soldier is 5 tiles away. An aimed range of 2 takes 3 tiles of dropoff (2 each); a minimum range of 8 takes 3 tiles of it too.
        var plain = Build();
        var (plainMemory, plainGun) = Armed(plain);
        var baseline = plain.Battle.ScoreFiringMode(plain.Alien, plainMemory, BattleActionType.SnapShot, plainGun, plain.Soldier, false);
        var accuracy = plain.Battle.FiringAccuracy(plain.Alien, plainGun, BattleActionType.SnapShot);
        foreach (var extra in new[] { "\naimRange: 2", "\nminRange: 8" })
        {
            var arena = Build(gun: Shots + extra);
            var (memory, gun) = Armed(arena);
            Assert.Equal((accuracy - 3 * 2) * 60 / 12, arena.Battle.ScoreFiringMode(arena.Alien, memory, BattleActionType.SnapShot, gun, arena.Soldier, false));
        }
        Assert.True(baseline > 0);
        // A max range of 3 has the soldier (5 tiles, squared 25 over 9) out of range.
        var far = Build(gun: Shots + "\nmaxRange: 3");
        var (farMemory, farGun) = Armed(far);
        Assert.Equal(0, far.Battle.ScoreFiringMode(far.Alien, farMemory, BattleActionType.SnapShot, farGun, far.Soldier, false));
    }

    [Fact]
    public void TheLineOfFireIsCheckedOnlyWhenAskedAndAThrowIsCheckedForItsPath()
    {
        var arena = Build();
        var (memory, gun) = Armed(arena);
        int Score(BattleActionType type, BattleItem weapon, bool line) => arena.Battle.ScoreFiringMode(arena.Alien, memory, type, weapon, arena.Soldier, line);
        Assert.True(Score(BattleActionType.SnapShot, gun, true) > 0);
        // A wall between them blocks the shot's line, not the score without the check.
        for (var y = 8; y <= 12; y++) arena.Put(12, y, 0, BattleTilePart.Floor, Sturdy);
        for (var y = 8; y <= 12; y++) arena.Put(12, y, 0, BattleTilePart.ObjectPart, SolidWall);
        Assert.Equal(0, Score(BattleActionType.SnapShot, gun, true));
        Assert.True(Score(BattleActionType.SnapShot, gun, false) > 0);
    }

    [Fact]
    public void AThrowScoresByTheGrenadeFromTheBeltItsPrimingAndFourTimeUnitsAndByItsPath()
    {
        var arena = Build(grenade: "power: 50");
        var (memory, _) = Armed(arena);
        var grenade = Belt(arena, "GRENADE");
        memory.Grenade = true;
        var accuracy = arena.Battle.FiringAccuracy(arena.Alien, grenade, BattleActionType.Throw);
        var throwCost = arena.Alien.ActionCost(grenade.BattleRule.ActionCosts, BattleActionType.Throw).Time;
        var primeCost = arena.Alien.ActionCost(grenade.BattleRule.ActionCosts, BattleActionType.Prime).Time;
        Assert.True(throwCost > 0 && primeCost > 0);
        // The fuse is not set: the throw's cost, 4 to take it from the belt and the priming.
        Assert.Equal(accuracy * 60 / (throwCost + 4 + primeCost), arena.Battle.ScoreFiringMode(arena.Alien, memory, BattleActionType.Throw, grenade, arena.Soldier, false));
        Assert.True(arena.Battle.ScoreFiringMode(arena.Alien, memory, BattleActionType.Throw, grenade, arena.Soldier, true) > 0);
        // Without the grenade flag the throw's own cost is the divisor.
        memory.Grenade = false;
        Assert.Equal(accuracy * 60 / throwCost, arena.Battle.ScoreFiringMode(arena.Alien, memory, BattleActionType.Throw, grenade, arena.Soldier, false));
        // A wall over the whole height between them stops the arc (the line of fire is checked for a throw by its path).
        memory.Grenade = true;
        Barrier(arena, 12);
        Assert.Equal(0, arena.Battle.ScoreFiringMode(arena.Alien, memory, BattleActionType.Throw, grenade, arena.Soldier, true));
        Assert.True(arena.Battle.ScoreFiringMode(arena.Alien, memory, BattleActionType.Throw, grenade, arena.Soldier, false) > 0);
    }

    // ---- extendedFireModeChoice (through projectileAction and the sniper) ----

    private const string Extended = "ai: {extendedFireModeChoice: true}";

    [Fact]
    public void TheExtendedChoiceTakesTheBestScoredModeEachDrawnByTheUnitsIntelligence()
    {
        // Auto (3 shots for 20 percent) scores 3 times a snap (1 for 20); the aimed shot costs 40 percent and scores half a snap. An intelligence of 10 draws nothing off.
        var steady = Build(global: Extended, unitExtra: "    intelligence: 10\n");
        var (memory, _) = Armed(steady);
        steady.Battle.Random = new ScriptedDraws();
        steady.Battle.ProjectileAction(steady.Alien, memory);
        Assert.Equal(BattleActionType.AutoShot, memory.AttackAction.Type);
        // The unit pays each mode it can, one draw each: aimed, auto, snap in that order, spread 5 times the missing intelligence 10.
        var draws = new ScriptedDraws();
        var clumsy = Build(global: Extended, unitExtra: "    intelligence: 0\n");
        var (clumsyMemory, _) = Armed(clumsy);
        clumsy.Battle.Random = draws;
        clumsy.Battle.ProjectileAction(clumsy.Alien, clumsyMemory);
        Assert.Equal([(-50, 50, 0), (-50, 50, 0), (-50, 50, 0)], draws.Calls);
        // The draws scale each score from 50% to 150%: with the aggression 0 (auto less 5%) the auto shot drawn down (450 to 213) loses to the snap shot drawn up (150 to 225).
        var low = Build(global: Extended, unitExtra: "    intelligence: 0\n");
        low.Alien.Aggression = 0;
        var (lowMemory, _) = Armed(low);
        low.Battle.Random = new ScriptedDraws(0, -50, 50);
        low.Battle.ProjectileAction(low.Alien, lowMemory);
        Assert.Equal(BattleActionType.SnapShot, lowMemory.AttackAction.Type);
        // The same draws with the plain aggression 1: the auto shot's 225 only ties the snap shot's 225, which is not better.
        var tie = Build(global: Extended, unitExtra: "    intelligence: 0\n");
        var (tieMemory, _) = Armed(tie);
        tie.Battle.Random = new ScriptedDraws(0, -50, 50);
        tie.Battle.ProjectileAction(tie.Alien, tieMemory);
        Assert.Equal(BattleActionType.AutoShot, tieMemory.AttackAction.Type);
        // A gun whose aimed shot is the cheapest: auto 60 percent (36), snap 40 (24), aimed 20 (12) score 150, 75... aimed wins; drawn down to half it loses to a snap shot drawn up.
        const string AimedBest = "tuAuto: 60\ntuSnap: 40\ntuAimed: 20\nconfAuto: {shots: 1}\naccuracyAuto: 100\naccuracySnap: 100\naccuracyAimed: 100";
        var best = Build(gun: AimedBest, global: Extended, unitExtra: "    intelligence: 10\n");
        var (bestMemory, _) = Armed(best);
        best.Battle.Random = new ScriptedDraws();
        best.Battle.ProjectileAction(best.Alien, bestMemory);
        Assert.Equal(BattleActionType.AimedShot, bestMemory.AttackAction.Type);
        var drawn = Build(gun: AimedBest, global: Extended, unitExtra: "    intelligence: 0\n");
        var (drawnMemory, _) = Armed(drawn);
        drawn.Battle.Random = new ScriptedDraws(-50, 0, 50);
        drawn.Battle.ProjectileAction(drawn.Alien, drawnMemory);
        Assert.Equal(BattleActionType.SnapShot, drawnMemory.AttackAction.Type);
    }

    [Fact]
    public void AnAutoShotsScoreIsRaisedByTheUnitsAggressionAboveOneAndLoweredBelowIt()
    {
        // A gun of auto 60 percent (3 shots) and snap 20 (1 shot): both score 3 times the accuracy, so the aggression decides; a tie keeps the earlier mode (auto).
        const string Tied = "tuAuto: 60\ntuSnap: 20\nconfAuto: {shots: 3}\naccuracyAuto: 100\naccuracySnap: 100";
        foreach (var (aggression, expected) in new[] { (0, BattleActionType.SnapShot), (1, BattleActionType.AutoShot), (2, BattleActionType.AutoShot) })
        {
            var arena = Build(gun: Tied, global: Extended, unitExtra: "    intelligence: 10\n");
            arena.Alien.Aggression = aggression;
            var (memory, _) = Armed(arena);
            arena.Battle.Random = new ScriptedDraws();
            arena.Battle.ProjectileAction(arena.Alien, memory);
            Assert.Equal(expected, memory.AttackAction.Type);
        }
        // With the mod's coefficient of 0 the aggression is no factor: auto never beats the tied snap shot below its place.
        var flat = Build(gun: Tied, global: "ai: {extendedFireModeChoice: true, fireChoiceAggroCoeff: 0}", unitExtra: "    intelligence: 10\n");
        flat.Alien.Aggression = 0;
        var (flatMemory, _) = Armed(flat);
        flat.Battle.Random = new ScriptedDraws();
        flat.Battle.ProjectileAction(flat.Alien, flatMemory);
        Assert.Equal(BattleActionType.AutoShot, flatMemory.AttackAction.Type);
        // The intelligence coefficient is the mod's too: 3 times the 6 missing points of intelligence spreads the draws over (-18, 18).
        var draws = new ScriptedDraws();
        var coefficient = Build(global: "ai: {extendedFireModeChoice: true, fireChoiceIntelCoeff: 3}", unitExtra: "    intelligence: 4\n");
        var (coefficientMemory, _) = Armed(coefficient);
        coefficient.Battle.Random = draws;
        coefficient.Battle.ProjectileAction(coefficient.Alien, coefficientMemory);
        Assert.Equal((-18, 18), (draws.Calls[0].Minimum, draws.Calls[0].Maximum));
    }

    [Fact]
    public void AnAutoShotScoringJustBelowTheAimedShotIsRaisedAboveItByAnAggressionOfTwo()
    {
        // Auto and aimed both cost 20 percent for one shot and score the same; the aimed shot comes first and keeps a tie. The auto shot's raise of 5 percent per point above 1 lifts it past.
        const string Even = "tuAuto: 20\ntuAimed: 20\nconfAuto: {shots: 1}\nconfAimed: {shots: 1}\naccuracyAuto: 100\naccuracyAimed: 100";
        foreach (var (aggression, expected) in new[] { (1, BattleActionType.AimedShot), (2, BattleActionType.AutoShot), (3, BattleActionType.AutoShot) })
        {
            var arena = Build(gun: Even, global: Extended, unitExtra: "    intelligence: 10\n");
            arena.Alien.Aggression = aggression;
            var (memory, _) = Armed(arena);
            arena.Battle.Random = new ScriptedDraws();
            arena.Battle.ProjectileAction(arena.Alien, memory);
            Assert.Equal(expected, memory.AttackAction.Type);
        }
    }

    [Fact]
    public void AThrowPastItsRangeOrUnderwaterRangeScoresNothing()
    {
        // The soldier is 5 tiles away (25 squared): a throw range of 4 puts it out of range, 5 does not. Under water the underwater range counts instead.
        foreach (var (rule, depth, scores) in new[]
        {
            ("power: 50\nthrowRange: 4", 0, false), ("power: 50\nthrowRange: 5", 0, true),
            ("power: 50\nunderwaterThrowRange: 4", 1, false), ("power: 50\nthrowRange: 4\nunderwaterThrowRange: 5", 1, true),
        })
        {
            var arena = Build(grenade: rule);
            var (memory, _) = Armed(arena);
            var grenade = Belt(arena, "GRENADE");
            memory.Grenade = true;
            arena.Battle.Depth = depth;
            Assert.Equal(scores, arena.Battle.ScoreFiringMode(arena.Alien, memory, BattleActionType.Throw, grenade, arena.Soldier, false) > 0);
        }
    }

    [Fact]
    public void AnArcingShotsLineOfFireIsItsArcsNotTheStraightLine()
    {
        // A wall one tile high between them stops a straight shot but not a shot that arcs over it.
        var straight = Build();
        var (straightMemory, straightGun) = Armed(straight);
        var arcing = Build(gun: Shots + "\narcingShot: true");
        var (arcingMemory, arcingGun) = Armed(arcing);
        foreach (var arena in new[] { straight, arcing })
            for (var y = 0; y < arena.Map.Length; y++) arena.Put(12, y, 0, BattleTilePart.ObjectPart, SolidWall);
        Assert.Equal(0, straight.Battle.ScoreFiringMode(straight.Alien, straightMemory, BattleActionType.SnapShot, straightGun, straight.Soldier, true));
        Assert.True(arcing.Battle.ScoreFiringMode(arcing.Alien, arcingMemory, BattleActionType.SnapShot, arcingGun, arcing.Soldier, true) > 0);
    }

    [Fact]
    public void TheExtendedChoiceIsARethinkWhenNoModeScoresAndTheWaitingUnitKeepsTheVanillaChoice()
    {
        // A max range of 3 puts the soldier out of every mode's range: no score.
        var arena = Build(gun: Shots + "\nmaxRange: 3", global: Extended, unitExtra: "    intelligence: 10\n");
        var (memory, _) = Armed(arena);
        arena.Battle.Random = new ScriptedDraws();
        arena.Battle.ProjectileAction(arena.Alien, memory);
        Assert.Equal(BattleActionType.Rethink, memory.AttackAction.Type);
        // A unit that waits outside its weapon's range goes by the distance (5: the snap shot first).
        var waiting = Build(gun: Shots + "\nmaxRange: 3", global: Extended, unitExtra: "    intelligence: 10\n    waitIfOutsideWeaponRange: true\n");
        var (waitingMemory, _) = Armed(waiting);
        waiting.Battle.Random = new ScriptedDraws();
        waiting.Battle.ProjectileAction(waiting.Alien, waitingMemory);
        Assert.Equal(BattleActionType.SnapShot, waitingMemory.AttackAction.Type);
    }

    // ---- projectileAction ----

    private static BattleActionType Shoot(Arena arena, ClassicAiMemory memory)
    {
        arena.Battle.Random = new ScriptedDraws();
        arena.Battle.ProjectileAction(arena.Alien, memory);
        return memory.AttackAction.Type;
    }

    [Fact]
    public void TheVanillaChoiceTakesTheAutoShotCloseTheAimedShotFarAndTheSnapShotBetween()
    {
        // The unit has 60 time units: auto and snap cost 12, aimed 24. A unit 3 tiles from the target (below 4) autos; 5 tiles away it snaps; 13 away it aims.
        foreach (var (x, expected) in new[] { (13, BattleActionType.AutoShot), (15, BattleActionType.SnapShot), (23, BattleActionType.AimedShot), (28, BattleActionType.AimedShot) })
        {
            var arena = Build();
            arena.Stand(arena.Alien, x, 10, 6);
            var (memory, _) = Armed(arena);
            Assert.Equal(expected, Shoot(arena, memory));
            Assert.Equal(arena.Soldier.RequiredPosition, memory.AttackAction.Target);
        }
    }

    [Fact]
    public void TheVanillaChoiceFallsBackToTheModesTheUnitCanPayFor()
    {
        // Close: auto unaffordable (120 percent of the time units) gives snap; snap too gives aimed; none gives a rethink.
        const string Dear = "tuAuto: 120\ntuSnap: 20\ntuAimed: 40\naccuracyAuto: 100\naccuracySnap: 100\naccuracyAimed: 100";
        const string Dearer = "tuAuto: 120\ntuSnap: 120\ntuAimed: 40\naccuracyAuto: 100\naccuracySnap: 100\naccuracyAimed: 100";
        const string Nothing = "tuAuto: 120\ntuSnap: 120\ntuAimed: 120\naccuracyAuto: 100\naccuracySnap: 100\naccuracyAimed: 100";
        foreach (var (gun, x, expected) in new[]
        {
            (Dear, 13, BattleActionType.SnapShot), (Dearer, 13, BattleActionType.AimedShot), (Nothing, 13, BattleActionType.Rethink),
            // Far: the aimed shot unaffordable gives the snap shot (under 20 tiles or not), then the aimed shot.
            ("tuAuto: 20\ntuSnap: 20\ntuAimed: 120", 23, BattleActionType.SnapShot), ("tuAuto: 20\ntuSnap: 120\ntuAimed: 120", 23, BattleActionType.AutoShot),
            // Between: the snap shot, else the aimed shot, else the auto shot.
            ("tuAuto: 20\ntuSnap: 120\ntuAimed: 40", 15, BattleActionType.AimedShot), ("tuAuto: 20\ntuSnap: 120\ntuAimed: 120", 15, BattleActionType.AutoShot),
        })
        {
            var arena = Build(gun: gun);
            arena.Stand(arena.Alien, x, 10, 6);
            var (memory, _) = Armed(arena);
            Assert.Equal(expected, Shoot(arena, memory));
        }
    }

    [Fact]
    public void WithTheModsMaxRangeRespectedATargetOutOfRangeGetsNoShotUnlessTheUnitWaitsOutsideTheRange()
    {
        var gun = Shots + "\nmaxRange: 3";
        var respecting = Build(gun: gun, global: "ai: {respectMaxRange: true}");
        var (memory, _) = Armed(respecting);
        Assert.Equal(BattleActionType.Rethink, Shoot(respecting, memory));
        // Inside the range the choice is the vanilla one: the unit at 3 tiles autos.
        respecting.Stand(respecting.Alien, 13, 10, 6);
        Assert.Equal(BattleActionType.AutoShot, Shoot(respecting, memory));
        // Without the option the range is no matter.
        var plain = Build(gun: gun);
        var (plainMemory, _) = Armed(plain);
        Assert.Equal(BattleActionType.SnapShot, Shoot(plain, plainMemory));
        // A unit that waits outside its weapon's range shoots anyway.
        var waiting = Build(gun: gun, global: "ai: {respectMaxRange: true}", unitExtra: "    waitIfOutsideWeaponRange: true\n");
        var (waitingMemory, _) = Armed(waiting);
        Assert.Equal(BattleActionType.SnapShot, Shoot(waiting, waitingMemory));
        // A soldier-less unit rule flag does not matter for a unit that has none: the option is read from the mod (default off).
        Assert.False(plain.Rules.Campaign.Combat.AiRespectMaxRange);
        Assert.True(respecting.Rules.Campaign.Combat.AiRespectMaxRange);
    }

    [Fact]
    public void AModeWithNoAmmunitionOrABlastNotWorthItIsNotPaidFor()
    {
        // No ammunition: the unarmed gun finds no mode.
        var arena = Build();
        var (memory, gun) = Armed(arena);
        arena.Battle.RemoveItem(arena.Battle.Items.First(item => item.Id == gun.AmmoSlots[0]));
        gun.AmmoSlots[0] = null;
        Assert.Equal(BattleActionType.Rethink, Shoot(arena, memory));

        // A blast: the soldier 2 tiles from the alien is inside the explosion of 3, which the AI would not set off on itself (no efficacy); at 5 tiles it is worth it.
        const string Explosive = "power: 60\ndamageType: 2";
        foreach (var (x, expected) in new[] { (12, BattleActionType.Rethink), (15, BattleActionType.SnapShot) })
        {
            var blast = Build(clip: Explosive);
            blast.Stand(blast.Alien, x, 10, 6);
            var (blastMemory, _) = Armed(blast);
            Assert.Equal(expected, Shoot(blast, blastMemory));
        }
    }

    // ---- selectSpottedUnitForSniper and sniperAction ----

    [Fact]
    public void ASniperPicksOneOfTheTargetsItsSideSpottedForSnipersWithAnAttackByTheDraw()
    {
        var arena = Build(unitExtra: "    intelligence: 10\n");
        var (memory, gun) = Armed(arena);
        var second = Extra(arena, 960, BattleFaction.Player, 20, 14);
        var unwatched = Extra(arena, 961, BattleFaction.Player, 20, 6);
        foreach (var unit in new[] { arena.Soldier, second, unwatched }) Spot(unit);
        // The third is not left spotted for snipers by the unit's faction: not a target.
        arena.Soldier.TurnsLeftSpottedForSnipers[(int)BattleFaction.Hostile] = 3;
        second.TurnsLeftSpottedForSnipers[(int)BattleFaction.Hostile] = 1;
        // Per target: auto, snap (aimed too) draw once each: three modes. The pick comes after both targets, 1 of 0..1.
        arena.Battle.Random = new ScriptedDraws(0, 0, 0, 0, 0, 0, 1);
        Assert.True(arena.Battle.SelectSpottedUnitForSniper(arena.Alien, memory));
        Assert.Same(second, memory.AggroTarget);
        Assert.Equal((second.RequiredPosition, BattleActionType.AutoShot, gun), (memory.AttackAction.Target, memory.AttackAction.Type, memory.AttackAction.Weapon));
        arena.Battle.Random = new ScriptedDraws(0, 0, 0, 0, 0, 0, 0);
        Assert.True(arena.Battle.SelectSpottedUnitForSniper(arena.Alien, memory));
        Assert.Same(arena.Soldier, memory.AggroTarget);
    }

    [Fact]
    public void TheSniperActionCountsItsTargetAsVisibleAndNoTargetLeavesARethinkWithTheMainHandWeapon()
    {
        var arena = Build(unitExtra: "    intelligence: 10\n");
        var (memory, gun) = Armed(arena);
        arena.Battle.Random = new ScriptedDraws();
        // Not spotted for snipers: nothing.
        Assert.False(arena.Battle.SniperAction(arena.Alien, memory));
        Assert.Equal((BattleActionType.Rethink, null), (memory.AttackAction.Type, memory.AggroTarget));
        Assert.Same(gun, memory.AttackAction.Weapon);
        Assert.Equal(0, memory.VisibleEnemies);
        arena.Soldier.TurnsLeftSpottedForSnipers[(int)BattleFaction.Hostile] = 2;
        Assert.True(arena.Battle.SniperAction(arena.Alien, memory));
        Assert.Equal(1, memory.VisibleEnemies);
        Assert.Same(arena.Soldier, memory.AggroTarget);
        // Already counting two visible enemies, it keeps them.
        memory.VisibleEnemies = 2;
        Assert.True(arena.Battle.SniperAction(arena.Alien, memory));
        Assert.Equal(2, memory.VisibleEnemies);
        // The soldier behind a wall cannot be shot at: the line of fire is checked, so the sniper has no target.
        for (var y = 8; y <= 12; y++) arena.Put(12, y, 0, BattleTilePart.ObjectPart, SolidWall);
        Assert.False(arena.Battle.SniperAction(arena.Alien, memory));
        Assert.Equal(BattleActionType.Rethink, memory.AttackAction.Type);
    }

    [Fact]
    public void ASniperWithAGrenadeThrowsWhenNoShotScores()
    {
        // The gun has no modes the unit can pay for; the grenade on the belt is the only attack.
        var arena = Build(gun: "tuSnap: 120\naccuracySnap: 100", grenade: "power: 50", unitExtra: "    intelligence: 10\n");
        var (memory, _) = Armed(arena);
        var grenade = Belt(arena, "GRENADE");
        memory.Grenade = true;
        arena.Soldier.TurnsLeftSpottedForSnipers[(int)BattleFaction.Hostile] = 1;
        arena.Battle.Random = new ScriptedDraws();
        Assert.True(arena.Battle.SelectSpottedUnitForSniper(arena.Alien, memory));
        Assert.Equal((BattleActionType.Throw, grenade), (memory.AttackAction.Type, memory.AttackAction.Weapon));
        // Without the grenade flag the throw is not looked at.
        memory.Grenade = false;
        Assert.False(arena.Battle.SelectSpottedUnitForSniper(arena.Alien, memory));
    }

    // ---- selectMeleeOrRanged ----

    private static (Arena Arena, ClassicAiMemory Memory, BattleItem Melee) Duelist(string global = "", string soldierExtra = "", bool big = false)
    {
        var arena = Build(global: global, stab: true, soldierExtra: soldierExtra, big: big);
        var (memory, _) = Armed(arena);
        var melee = new BattleItem(arena.Battle.TakeItemId(), "STAB") { OwnerUnitId = arena.Alien.Id, Slot = "STR_LEFT_HAND" };
        arena.Battle.AddItem(melee);
        memory.VisibleEnemies = 1;
        return (arena, memory, melee);
    }

    [Fact]
    public void AUnitWithBothWeaponsStrikesWhenTheOddsDrawAndKeepsItsRangedWeaponOtherwise()
    {
        // A power of 70 against no armor: 10 + (70 - 50) / 2 = 20 percent.
        foreach (var (draw, strikes) in new[] { (19, true), (20, false) })
        {
            var (arena, memory, melee) = Duelist();
            (memory.Rifle, memory.Melee) = (true, true);
            var draws = new ScriptedDraws(draw);
            arena.Battle.Random = draws;
            arena.Battle.SelectMeleeOrRanged(arena.Alien, memory);
            Assert.Equal((strikes, strikes), (!memory.Rifle, memory.Melee));
            Assert.Equal(strikes ? melee : GunWeapon(arena), memory.AttackAction.Weapon);
            Assert.Single(draws.Calls);
            // The tiles reachable with the hit's 30 time units kept back are fewer than the tiles reachable with all 60.
            Assert.Equal(strikes, memory.ReachableWithAttack.Count < memory.Reachable.Count);
        }
    }

    private static BattleItem GunWeapon(Arena arena) => arena.Battle.InventoryOf(arena.Alien).First(static item => item.ItemType == "GUN");

    [Fact]
    public void TheMeleeOddsFallByEachOtherVisibleEnemyAndFollowTheAggressionAndNeedTwoThirdsOfTheHealth()
    {
        // (visible enemies, aggression, health, draw, strikes): 10 + 10 = 20 base.
        foreach (var (visible, aggression, health, draw, strikes) in new[]
        {
            (2, 1, 100, 0, false),   // 20 - 20 = 0: no draw can pass
            (1, 0, 100, 0, false),   // 0 after the aggression's -20
            (1, 3, 100, 49, true),   // 20 + 30 = 50
            (1, 3, 100, 50, false),
            (1, 2, 100, 39, true),   // 20 + 20 = 40
            (1, 3, 65, 0, false),    // below two thirds of 100 health (66): the draw is not made
            (1, 3, 66, 0, true),
        })
        {
            var (arena, memory, _) = Duelist();
            (memory.Rifle, memory.Melee, memory.VisibleEnemies) = (true, true, visible);
            arena.Alien.Aggression = aggression;
            arena.Alien.Health = health;
            arena.Battle.Random = new ScriptedDraws(draw);
            arena.Battle.SelectMeleeOrRanged(arena.Alien, memory);
            Assert.True(strikes == !memory.Rifle, $"{visible} {aggression} {health} {draw}");
        }
    }

    [Fact]
    public void TheMeleeOddsUseTheDamageTheTargetsArmorLetsThrough()
    {
        // A power of 70 gives 20 percent; a target taking half of that damage type (35, not above 50) gives 10, so a draw of 10 strikes only the unprotected one.
        foreach (var (soldierExtra, strikes) in new[] { ("", true), ("    damageModifier: [0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5]\n", false) })
        {
            var (arena, memory, _) = Duelist(soldierExtra: soldierExtra);
            (memory.Rifle, memory.Melee) = (true, true);
            arena.Battle.Random = new ScriptedDraws(10);
            arena.Battle.SelectMeleeOrRanged(arena.Alien, memory);
            Assert.Equal(strikes, !memory.Rifle);
        }
    }

    [Fact]
    public void ATargetMoreThanTwentyTilesAwayIsNotChargedHoweverFarTheUnitCanWalk()
    {
        // 200 time units and energy: a hit of 100 leaves a walk of 100 / 4 + 1 = 26 tiles, but the target must be within 20.
        foreach (var (x, charged) in new[] { (27, true), (28, false) })
        {
            var (arena, memory, _) = Duelist();
            arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 200, Stamina = 200 };
            arena.Alien.TimeUnits = 200;
            arena.Alien.Energy = 200;
            arena.Stand(arena.Soldier, 7, 10, 2);
            arena.Stand(arena.Alien, x, 10, 6);
            memory.Reachable = memory.ReachableWithAttack = memory.Pathfinder!.FindReachable(arena.Alien, new BattleActionCost(arena.Alien), out _);
            arena.Battle.MeleeAction(arena.Alien, memory);
            Assert.Equal(charged, memory.AggroTarget is not null);
        }
    }

    [Fact]
    public void ABigUnitTurnsToTheTargetFromItsFarCornerWhenItStrikes()
    {
        // The 2x2 alien at (20, 12) strikes the soldier at (20, 11): the reference looks at the target moved by the size less one, towards the east rather than the north.
        var (arena, memory, melee) = Duelist(big: true);
        Assert.Equal(2, arena.Alien.ArmorSize);
        arena.Stand(arena.Soldier, 20, 11, 2);
        arena.Stand(arena.Alien, 20, 12, 4);
        arena.Battle.MeleeAction(arena.Alien, memory);
        Assert.Equal((BattleActionType.Hit, melee), (memory.AttackAction.Type, memory.AttackAction.Weapon));
        Assert.Equal(2, arena.Alien.Direction);
        Assert.Equal([new UnitTurned(arena.Alien.Id, 2, 2, 0, BattleTurnStop.Arrived) { AtOnce = true }], arena.Battle.Events.Of<UnitTurned>());
    }

    [Fact]
    public void WithoutAMeleeWeaponOrARangedOneTheOtherIsTheOnlyChoice()
    {
        var arena = Build();
        var (memory, _) = Armed(arena);
        (memory.Rifle, memory.Melee) = (true, true);
        arena.Battle.Random = new ScriptedDraws();
        arena.Battle.SelectMeleeOrRanged(arena.Alien, memory);
        Assert.Equal((true, false), (memory.Rifle, memory.Melee));
        // A melee weapon but no ranged weapon: the rifle is out.
        var (duel, duelMemory, _) = Duelist();
        (duelMemory.Rifle, duelMemory.Melee) = (true, true);
        duelMemory.AttackAction.Weapon = null;
        duel.Battle.Random = new ScriptedDraws();
        duel.Battle.SelectMeleeOrRanged(duel.Alien, duelMemory);
        Assert.Equal((false, true), (duelMemory.Rifle, duelMemory.Melee));
    }

    // ---- meleeAction ----

    [Fact]
    public void AnAdjacentTargetIsHitAtOnceTheUnitTurnsToItAndTheAttackIsAHit()
    {
        var (arena, memory, melee) = Duelist();
        arena.Stand(arena.Alien, 11, 11, 0);
        arena.Battle.MeleeAction(arena.Alien, memory);
        Assert.Equal((BattleActionType.Hit, melee, arena.Soldier.RequiredPosition), (memory.AttackAction.Type, memory.AttackAction.Weapon, memory.AttackAction.Target));
        // It faces the soldier to the north-west, direction 7.
        Assert.Equal((7, BattleUnitStatus.Standing), (arena.Alien.Direction, arena.Alien.Status));
        Assert.Null(arena.Alien.Charging);
    }

    [Fact]
    public void ATargetNotInReachIsChargedWhenTheUnitCanWalkUpToItWithTheTimeUnitsItHasBesideTheHit()
    {
        // 60 time units less 30 for the hit leave 30: a walk of up to 30 / 4 + 1 = 8 tiles.
        var (arena, memory, _) = Duelist();
        arena.Battle.MeleeAction(arena.Alien, memory);
        Assert.Same(arena.Soldier, memory.AggroTarget);
        Assert.Same(arena.Soldier, arena.Alien.Charging);
        Assert.Equal(BattleActionType.Walk, memory.AttackAction.Type);

        // The target must be nearer than 8 tiles: 7 is charged, 8 is not (no charge, no target).
        var edge = Duelist();
        edge.Arena.Stand(edge.Arena.Alien, 17, 10, 6);
        edge.Arena.Battle.MeleeAction(edge.Arena.Alien, edge.Memory);
        Assert.Same(edge.Arena.Soldier, edge.Memory.AggroTarget);
        var far = Duelist();
        far.Arena.Stand(far.Arena.Alien, 18, 10, 6);
        far.Arena.Battle.MeleeAction(far.Arena.Alien, far.Memory);
        Assert.Null(far.Memory.AggroTarget);
        Assert.Null(far.Arena.Alien.Charging);

        // Walking time units: with 40 the walk is 40 - 30 = 10 / 4 + 1 = 3 tiles; at 5 the soldier is out of it.
        var tired = Duelist();
        tired.Arena.Alien.TimeUnits = 40;
        tired.Arena.Battle.MeleeAction(tired.Arena.Alien, tired.Memory);
        Assert.Null(tired.Memory.AggroTarget);

        // The energy limits the walk too: 2 * energy 8 = 16 / 4 + 1 = 5 is not below the 5 tiles to the soldier.
        var winded = Duelist();
        winded.Arena.Alien.Energy = 8;
        winded.Arena.Battle.MeleeAction(winded.Arena.Alien, winded.Memory);
        Assert.Null(winded.Memory.AggroTarget);
    }

    [Fact]
    public void TheNearestTargetIsChargedAndAUnitThatCannotPayTheHitDoesNothing()
    {
        var (arena, memory, _) = Duelist();
        var nearer = Extra(arena, 960, BattleFaction.Player, 12, 12);
        Spot(nearer);
        arena.Battle.MeleeAction(arena.Alien, memory);
        Assert.Same(nearer, memory.AggroTarget);
        Assert.Same(nearer, arena.Alien.Charging);

        // A hit that costs more than the unit has: nothing changes.
        var (poor, poorMemory, _) = Duelist();
        poor.Alien.TimeUnits = 29;
        poor.Battle.MeleeAction(poor.Alien, poorMemory);
        Assert.Null(poor.Alien.Charging);
        Assert.Same(poor.Soldier, poorMemory.AggroTarget);
        Assert.Equal(BattleActionType.None, poorMemory.AttackAction.Type);
    }

    [Fact]
    public void ASpottedUnitNextToTheAlienIsChargedWhateverTheWalkingLimitAndStruckAtOnce()
    {
        // A spotted unit adjacent to the alien is a target (a distance of 1 counts whatever the walking limit), and the strike follows at once.
        var (arena, memory, melee) = Duelist();
        arena.Alien.Stats = arena.Alien.Stats with { Stamina = 60 };
        arena.Alien.Energy = 0;
        var close = Extra(arena, 960, BattleFaction.Player, 16, 10);
        Spot(close);
        arena.Battle.MeleeAction(arena.Alien, memory);
        Assert.Same(close, memory.AggroTarget);
        Assert.Equal((BattleActionType.Hit, melee), (memory.AttackAction.Type, memory.AttackAction.Weapon));
    }

    // ---- grenadeAction ----

    private static (Arena Arena, ClassicAiMemory Memory, BattleItem Grenade) Thrower(string global = "", string grenadeRule = "power: 50\ndamageType: 2", bool proxy = false)
    {
        var arena = Build(grenade: grenadeRule, global: global.Length == 0 && proxy ? "ai: {useDelayGrenade: 0, useDelayBlaster: 0, aiUseDelayProxy: 0}" : global, proxy: proxy);
        var (memory, _) = Armed(arena);
        var grenade = Belt(arena, proxy ? "PROXY" : "GRENADE");
        memory.Grenade = true;
        (memory.Rifle, memory.Melee) = (true, true);
        arena.Alien.Morale = 100;
        return (arena, memory, grenade);
    }

    /// <summary>Two more of the soldier's side within the blast, spotted, so that the target is worth a grenade.</summary>
    private static void Crowd(Arena arena)
    {
        foreach (var (id, x, y) in new[] { (960, 10, 11), (961, 11, 10) })
            Spot(Extra(arena, id, BattleFaction.Player, x, y));
    }

    [Fact]
    public void AGrenadeIsThrownAtTheAggroTargetWhenTheBlastIsWorthItAndTheUnitIsNoMeleeOrRangedAttackerThatTurn()
    {
        var (arena, memory, grenade) = Thrower();
        Crowd(arena);
        arena.Battle.Random = new ScriptedDraws();
        arena.Battle.GrenadeAction(arena.Alien, memory);
        Assert.Equal((BattleActionType.Throw, grenade, arena.Soldier.RequiredPosition), (memory.AttackAction.Type, memory.AttackAction.Weapon, memory.AttackAction.Target));
        Assert.Equal((false, false), (memory.Rifle, memory.Melee));
    }

    [Fact]
    public void ALoneTargetIsNotWorthAGrenadeAndANodeOfBestEfficacyIsThrownAtInstead()
    {
        // The soldier alone: a single target is no grenade, there is no node: nothing is thrown.
        var (alone, aloneMemory, _) = Thrower();
        alone.Battle.Random = new ScriptedDraws();
        alone.Battle.GrenadeAction(alone.Alien, aloneMemory);
        Assert.Equal(BattleActionType.None, aloneMemory.AttackAction.Type);
        Assert.Equal((true, true), (aloneMemory.Rifle, aloneMemory.Melee));

        // Three of the player's units stand around a node, out of the aggro target's blast: the node is thrown at.
        var (arena, memory, grenade) = Thrower(grenadeRule: "power: 150\ndamageType: 2");
        arena.Stand(arena.Soldier, 2, 2, 2);
        arena.Map.AddNode(new BattleNode(0, At(23, 10), 0, 0, 0, 0, 0, 0, []));
        arena.Put(23, 10, 0, BattleTilePart.Floor, Sturdy);
        foreach (var (id, x, y) in new[] { (960, 22, 12), (961, 24, 12), (962, 23, 12) }) Spot(Extra(arena, id, BattleFaction.Player, x, y));
        arena.Battle.Random = new ScriptedDraws();
        arena.Battle.GrenadeAction(arena.Alien, memory);
        Assert.Equal((BattleActionType.Throw, grenade, At(23, 10)), (memory.AttackAction.Type, memory.AttackAction.Weapon, memory.AttackAction.Target));
        Assert.Equal((false, false), (memory.Rifle, memory.Melee));
    }

    [Fact]
    public void TheGrenadeNeedsTheTimeUnitsToThrowPrimeAndTakeItAndTurnTowardsTheTarget()
    {
        var (arena, memory, grenade) = Thrower();
        Crowd(arena);
        var throwCost = arena.Alien.ActionCost(grenade.BattleRule.ActionCosts, BattleActionType.Throw).Time;
        var primeCost = arena.Alien.ActionCost(grenade.BattleRule.ActionCosts, BattleActionType.Prime).Time;
        // The alien's facing is the strafe's (-1 outside it): the way to the soldier, direction 6, is 7 steps, which wraps to 1 of the armor's turn cost.
        var turn = arena.Battle.TurnCostTowards(arena.Alien, arena.Soldier.RequiredPosition);
        Assert.True(turn > 0);
        var needed = throwCost + 4 + primeCost + turn;
        arena.Alien.TimeUnits = needed - 1;
        arena.Battle.GrenadeAction(arena.Alien, memory);
        Assert.Equal(BattleActionType.None, memory.AttackAction.Type);
        arena.Alien.TimeUnits = needed;
        arena.Battle.GrenadeAction(arena.Alien, memory);
        Assert.Equal(BattleActionType.Throw, memory.AttackAction.Type);

        // A grenade whose fuse is set needs neither the 4 nor the priming.
        var (set, setMemory, setGrenade) = Thrower();
        Crowd(set);
        setGrenade.FuseEnabled = true;
        set.Alien.TimeUnits = throwCost + turn;
        set.Battle.GrenadeAction(set.Alien, setMemory);
        Assert.Equal(BattleActionType.Throw, setMemory.AttackAction.Type);

        // No grenade on the belt: nothing.
        var (bare, bareMemory, bareGrenade) = Thrower();
        Crowd(bare);
        bare.Battle.RemoveItem(bareGrenade);
        bare.Battle.GrenadeAction(bare.Alien, bareMemory);
        Assert.Equal(BattleActionType.None, bareMemory.AttackAction.Type);
    }

    [Fact]
    public void AProximityGrenadeIsThrownBesideTheTargetOnTheTileNearestTheUnitWhoseThrowReaches()
    {
        // The alien at (10, 15) south of the soldier at (10, 10): the four neighbours of the soldier by their distance from the alien are (10, 11) at 16, (11, 10) and (9, 10) at 26, (10, 9) at 36.
        var (arena, memory, proxy) = Thrower(proxy: true);
        arena.Stand(arena.Alien, 10, 15, 0);
        Crowd(arena);
        arena.Battle.Random = new ScriptedDraws();
        arena.Battle.GrenadeAction(arena.Alien, memory);
        Assert.Equal((BattleActionType.Throw, proxy, At(10, 11)), (memory.AttackAction.Type, memory.AttackAction.Weapon, memory.AttackAction.Target));
        Assert.Equal((false, false), (memory.Rifle, memory.Melee));

        // A wall on that tile stops the throw there: the next nearest tile (the first of the two at 26 in the order east, south, west, north) is taken.
        var (roofed, roofedMemory, _) = Thrower(proxy: true);
        roofed.Stand(roofed.Alien, 10, 15, 0);
        Crowd(roofed);
        for (var z = 0; z < roofed.Map.Height; z++) roofed.Put(10, 11, z, BattleTilePart.ObjectPart, SolidWall);
        roofed.Battle.Random = new ScriptedDraws();
        roofed.Battle.GrenadeAction(roofed.Alien, roofedMemory);
        Assert.Equal((BattleActionType.Throw, At(11, 10)), (roofedMemory.AttackAction.Type, roofedMemory.AttackAction.Target));

        // A plain grenade is thrown at the target's own tile.
        var (plain, plainMemory, _) = Thrower();
        plain.Stand(plain.Alien, 10, 15, 0);
        Crowd(plain);
        plain.Battle.Random = new ScriptedDraws();
        plain.Battle.GrenadeAction(plain.Alien, plainMemory);
        Assert.Equal(At(10, 10), plainMemory.AttackAction.Target);
    }

    [Fact]
    public void AProximityGrenadeAtTheMapEdgeIsNeverThrownOffTheMap()
    {
        // The target stands on an edge with the three tiles beside it that are on the map walled off; the tile off the map is not a candidate.
        foreach (var (sx, sy, ax, ay, blocked) in new[]
        {
            (0, 10, 5, 8, new[] { (1, 10), (0, 11), (0, 9) }),
            (29, 10, 24, 8, new[] { (28, 10), (29, 11), (29, 9) }),
            (10, 0, 8, 5, new[] { (10, 1), (11, 0), (9, 0) }),
            (10, 29, 8, 24, new[] { (10, 28), (11, 29), (9, 29) }),
        })
        {
            var (arena, memory, _) = Thrower(proxy: true);
            arena.Stand(arena.Soldier, sx, sy, 2);
            arena.Stand(arena.Alien, ax, ay, 0);
            foreach (var (id, cx, cy) in new[] { (960, sx == 0 ? 1 : sx == 29 ? 28 : sx + 1, sy == 0 ? 1 : sy == 29 ? 28 : sy + 1), (961, sx == 0 ? 1 : sx == 29 ? 28 : sx - 1, sy == 0 ? 1 : sy == 29 ? 28 : sy - 1) })
                Spot(Extra(arena, id, BattleFaction.Player, cx, cy));
            foreach (var (bx, by) in blocked)
                for (var z = 0; z < arena.Map.Height; z++) arena.Put(bx, by, z, BattleTilePart.ObjectPart, SolidWall);
            arena.Battle.Random = new ScriptedDraws();
            arena.Battle.GrenadeAction(arena.Alien, memory);
            Assert.True(memory.AttackAction.Type == BattleActionType.None, $"{sx},{sy}: {memory.AttackAction.Type} at {memory.AttackAction.Target}");
        }
    }

    // ---- the throw's danger zone ----

    private sealed class ThrowAt(BattleItem grenade, BattlePosition target) : IBattleAiDecider
    {
        public void Think(BattleState battle, BattleAiAction action)
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number == 1) (action.Type, action.Target, action.Weapon) = (BattleActionType.Throw, target, grenade);
        }
    }

    [Fact]
    public void AnAiUnitsGrenadeThatLandsMarksTheDangerZoneAroundItAndAPlayersDoesNot()
    {
        // The zone is the explosion's radius around the landing tile (a power of 50 of the high explosive type: a radius of 2 or more), whoever stands there.
        var ai = Build(grenade: "power: 50\ndamageType: 2\ncostThrow: {time: 25}");
        ai.Alien.Stats = ai.Alien.Stats with { Throwing = 100 };
        var thrown = Belt(ai, "GRENADE");
        var target = At(15, 14);
        ai.Battle.Random = new ScriptedDraws(0);
        ai.Battle.Side = BattleFaction.Hostile;
        ai.Battle.AiDecider = new ThrowAt(thrown, target);
        ai.Battle.RunAiTurn();
        Assert.Equal(BattleState.GroundSlot, thrown.Slot);
        Assert.True(ai.Map.Dangerous(ai.Tile(15, 14)));
        Assert.True(ai.Map.Dangerous(ai.Tile(16, 15)));
        Assert.False(ai.Map.Dangerous(ai.Tile(15, 25)));

        // The soldier's own throw leaves none.
        var player = Build(grenade: "power: 50\ndamageType: 2\ncostThrow: {time: 25}");
        player.Soldier.Stats = player.Soldier.Stats with { TimeUnits = 100, Throwing = 100, Strength = 60 };
        player.Soldier.TimeUnits = 100;
        var held = new BattleItem(player.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = player.Soldier.Id, Slot = "STR_RIGHT_HAND" };
        player.Battle.AddItem(held);
        player.Battle.Random = new ScriptedDraws(0);
        Assert.Null(player.Battle.ThrowAction(player.Soldier.Id, held.Id, At(10, 14), false));
        Assert.Equal(BattleState.GroundSlot, held.Slot);
        Assert.False(player.Map.Dangerous(player.Tile(10, 14)));
    }

    [Fact]
    public void AnAiUnitsProximityGrenadeThatLandsMarksTheDangerZoneToo()
    {
        var arena = Build(proxy: true);
        var thrown = Belt(arena, "PROXY");
        arena.Battle.Random = new ScriptedDraws(0);
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.AiDecider = new ThrowAt(thrown, At(15, 14));
        arena.Battle.RunAiTurn();
        Assert.Equal(BattleState.GroundSlot, thrown.Slot);
        Assert.True(arena.Map.Dangerous(arena.Tile(15, 14)));
        Assert.False(arena.Map.Dangerous(arena.Tile(15, 25)));
    }

    // ---- the settings and the decider's attacks ----

    [Fact]
    public void TheModsSettingsForTheAttacksAreReadAndDefaultToTheReferences()
    {
        var plain = Build();
        var combat = plain.Rules.Campaign.Combat;
        Assert.Equal((false, 5, 5), (combat.AiRespectMaxRange, combat.AiFireChoiceIntelCoeff, combat.AiFireChoiceAggroCoeff));
        var set = Build(global: "ai: {respectMaxRange: true, fireChoiceIntelCoeff: 7, fireChoiceAggroCoeff: 9}").Rules.Campaign.Combat;
        Assert.Equal((true, 7, 9), (set.AiRespectMaxRange, set.AiFireChoiceIntelCoeff, set.AiFireChoiceAggroCoeff));
    }

    [Fact]
    public void AGrenadeWithAUseDelayIsHeldBackUntilItsTurn()
    {
        var (arena, memory, _) = Thrower(global: "ai: {useDelayGrenade: 5}");
        Crowd(arena);
        arena.Battle.Random = new ScriptedDraws();
        // On the first turn the grenade is not usable: the unit holds none from its belt, so grenadeAction throws nothing.
        arena.Battle.GrenadeAction(arena.Alien, memory);
        Assert.Equal(BattleActionType.None, memory.AttackAction.Type);
        // On its turn it is thrown.
        arena.Battle.Turn = 5;
        arena.Battle.GrenadeAction(arena.Alien, memory);
        Assert.Equal(BattleActionType.Throw, memory.AttackAction.Type);
    }

    [Fact]
    public void TheAttacksOfTheDeciderAreTheBattlesAndAUnitWithNoPsiAmpMakesNoPsiAttack()
    {
        var (arena, memory, _) = Duelist();
        var attacks = new ClassicAiAttacks();
        arena.Battle.Random = new ScriptedDraws();
        attacks.ProjectileAction(arena.Battle, arena.Alien, memory);
        Assert.Equal(BattleActionType.SnapShot, memory.AttackAction.Type);
        // (The alien has no psi amp: no psi attack.)
        Assert.False(attacks.PsiAction(arena.Battle, arena.Alien, memory));
        var (blaster, blasterMemory, _) = Blaster();
        attacks.WayPointAction(blaster.Battle, blaster.Alien, blasterMemory);
        Assert.Equal(BattleActionType.Launch, blasterMemory.AttackAction.Type);
    }

    // ---- wayPointAction (the blaster's waypoints over the guided missile's path) ----

    private const string BlasterGun = "costAimed: {time: 30}\naccuracyAimed: 100\nwaypoints: 3";
    private const string BlastClip = "power: 40\ndamageType: 2\ndamageAlter: {RandomType: 3}";

    /// <summary>The alien with a blaster that takes the waypoints given, the soldier at (10, 10) spotted and the alien's own pathfinder, as a think leaves them.</summary>
    private static (Arena Arena, ClassicAiMemory Memory, BattleItem Blaster) Blaster(string waypoints = "3")
    {
        var arena = Build(gun: BlasterGun.Replace("waypoints: 3", "waypoints: " + waypoints, StringComparison.Ordinal), clip: BlastClip);
        var (memory, blaster) = Armed(arena);
        (memory.Blaster, memory.Rifle) = (true, false);
        arena.Battle.Random = new ScriptedDraws();
        return (arena, memory, blaster);
    }

    /// <summary>A wall across the map at the column with a gap of the row (or none, with -1), over both levels.</summary>
    private static void Wall(Arena arena, int x, int gap)
    {
        for (var y = 0; y < arena.Map.Length; y++)
            if (y != gap)
                for (var z = 0; z < arena.Map.Height; z++) arena.Put(x, y, z, BattleTilePart.ObjectPart, SolidWall);
    }

    [Fact]
    public void ABlasterAtATargetInTheOpenLaunchesAtItWithASingleWaypointAtItsTile()
    {
        var (arena, memory, _) = Blaster();
        arena.Battle.WayPointAction(arena.Alien, memory);
        Assert.Equal(BattleActionType.Launch, memory.AttackAction.Type);
        Assert.Equal([At(10, 10)], memory.AttackAction.Waypoints);
        Assert.Equal(At(10, 10), memory.AttackAction.Target);
        Assert.Same(arena.Soldier, memory.AggroTarget);
    }

    [Fact]
    public void AUnitThatIsNotTheTargetInTheLineOfTheMissileMakesNoWaypoint()
    {
        // An unknown soldier-side unit stands on the line: the missile passes it, and the line from each tile it passes to the last waypoint is cut by it, but only the target's tile is a waypoint.
        var (arena, memory, _) = Blaster();
        var bystander = Extra(arena, 960, BattleFaction.Player, 12, 10);
        Assert.Equal(255, bystander.TurnsSinceSpotted[(int)BattleFaction.Hostile]);
        arena.Battle.WayPointAction(arena.Alien, memory);
        Assert.Equal(BattleActionType.Launch, memory.AttackAction.Type);
        Assert.Equal([At(10, 10)], memory.AttackAction.Waypoints);
    }

    [Fact]
    public void AWallTheMissileGoesAroundMakesWaypointsAtTheCornersOfItsPathAndTooFewMakeTheAttackARethink()
    {
        // The wall across the map between them leaves a gap at the far end: the missile's path bends through it.
        var (arena, memory, _) = Blaster("6");
        Wall(arena, 12, 20);
        arena.Battle.WayPointAction(arena.Alien, memory);
        Assert.Equal(BattleActionType.Launch, memory.AttackAction.Type);
        var waypoints = memory.AttackAction.Waypoints;
        Assert.Equal(waypoints[0], memory.AttackAction.Target);
        // The corners: the tile before the wall, the gap, the tile after it, and the target.
        Assert.Equal([At(13, 19), At(12, 20), At(11, 19), At(10, 10)], waypoints);

        // A launcher with one waypoint only gets as far as the first corner: the attack is a rethink, at that corner.
        var (single, singleMemory, _) = Blaster("1");
        Wall(single, 12, 20);
        single.Battle.WayPointAction(single.Alien, singleMemory);
        Assert.Equal(BattleActionType.Rethink, singleMemory.AttackAction.Type);
        Assert.Equal(waypoints[0], Assert.Single(singleMemory.AttackAction.Waypoints));
        Assert.Equal(waypoints[0], singleMemory.AttackAction.Target);
        Assert.Same(single.Soldier, singleMemory.AggroTarget);
    }

    [Fact]
    public void ALauncherThatTakesAnyNumberOfWaypointsGetsSixAndTwoMoreForEachPointOfTheDifficulty()
    {
        // A maze of walls, each with its gap at the other end of the map from the one before, bends the missile's path more often than ten waypoints reach.
        foreach (var (difficulty, expected) in new[] { (0, 6), (2, 10) })
        {
            var (arena, memory, _) = Blaster("-1");
            memory.Difficulty = difficulty;
            arena.Stand(arena.Alien, 28, 10, 0);
            for (var i = 0; i < 8; i++) Wall(arena, 26 - 2 * i, i % 2 == 0 ? 0 : 29);
            arena.Battle.WayPointAction(arena.Alien, memory);
            Assert.Equal(expected, memory.AttackAction.Waypoints.Count);
            Assert.Equal(BattleActionType.Rethink, memory.AttackAction.Type);
        }
    }

    [Fact]
    public void ABlasterWithoutTheTimeUnitsForALaunchOrWithNoWayToTheTargetLaunchesNothing()
    {
        // Not enough time units for the launch (30 percent of 60): nothing changes, not even the aggro target.
        var (poor, poorMemory, _) = Blaster();
        poor.Alien.TimeUnits = 10;
        poor.Battle.WayPointAction(poor.Alien, poorMemory);
        Assert.Equal(BattleActionType.None, poorMemory.AttackAction.Type);
        Assert.Same(poor.Soldier, poorMemory.AggroTarget);

        // A wall the whole way across, at every level: the target cannot be reached, so there is none.
        var (walled, walledMemory, _) = Blaster();
        Wall(walled, 12, -1);
        walled.Battle.WayPointAction(walled.Alien, walledMemory);
        Assert.Equal(BattleActionType.None, walledMemory.AttackAction.Type);
        Assert.Null(walledMemory.AggroTarget);
        Assert.Empty(walledMemory.AttackAction.Waypoints);

        // A blast the explosive efficacy finds not worth it: the unit's own side standing beside the target, within the blast, outweighs it.
        var (crowded, crowdedMemory, _) = Blaster();
        foreach (var (id, y) in new[] { (960, 11), (961, 9) }) Spot(Extra(crowded, id, BattleFaction.Hostile, 10, y));
        Assert.Equal(0, crowded.Battle.ExplosiveEfficacy(At(10, 10), crowded.Alien, 3, 0));
        crowded.Battle.WayPointAction(crowded.Alien, crowdedMemory);
        Assert.Null(crowdedMemory.AggroTarget);
        Assert.Equal(BattleActionType.None, crowdedMemory.AttackAction.Type);

        // A launcher with no ammunition has nothing to launch.
        var (empty, emptyMemory, blaster) = Blaster();
        Array.Fill(blaster.AmmoSlots, null);
        empty.Battle.WayPointAction(empty.Alien, emptyMemory);
        Assert.Null(emptyMemory.AggroTarget);
    }

    [Fact]
    public void TheFirstTargetWorthABlastWhichTheMissileCanReachIsTheOneLaunchedAt()
    {
        // The soldier (first in the list) walled in at every level and another soldier-side unit that the unit knows: the other one is the target.
        var (arena, memory, _) = Blaster();
        var other = Extra(arena, 960, BattleFaction.Player, 10, 3);
        Spot(other);
        foreach (var (dx, dy) in new[] { (-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1) })
            for (var z = 0; z < arena.Map.Height; z++) arena.Put(10 + dx, 10 + dy, z, BattleTilePart.ObjectPart, SolidWall);
        arena.Battle.WayPointAction(arena.Alien, memory);
        Assert.Same(other, memory.AggroTarget);
        Assert.Equal(At(10, 3), memory.AttackAction.Waypoints[^1]);
    }
}
