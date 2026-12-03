using System.Globalization;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleAiBrutalTests;
using static Oxce.CompatibilityTests.BattleDamageTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S23: the brutal AI's attacks from where the unit stands (<c>brutalThink</c>'s first phase, <c>brutalPsiAction</c>, <c>brutalBlaster</c> with <c>requiredWayPointCount</c>,
/// <c>brutalGrenadeAction</c>, <c>blindFire</c>, <c>grenadeThrowAction</c>, <c>tryToPickUpGrenade</c>) on the arena of <see cref="BattleAiBrutalTests"/>: the soldier at (10, 10), the alien at
/// (15, 10) facing west with 60 time units and energy, the soldier seen by the aliens' side unless a test says otherwise.
/// </summary>
public sealed class BattleAiBrutalAttackTests
{
    private const string GunText = "- type: GUN\n    battleType: 1\n    compatibleAmmo: [CLIP]\n    weight: 1";
    private const string BlasterGun = "costAimed: {time: 30}\naccuracyAimed: 100\nwaypoints: 3";
    private const string BlastClip = "power: 40\ndamageType: 2\ndamageAlter: {RandomType: 3}";
    private const string AimedOnly = "tuAimed: 40\nconfAimed: {shots: 1}\naccuracyAimed: 100";
    private const string Grenade = "damageType: 2\npower: 60";

    private static int Hostile => (int)BattleFaction.Hostile;

    /// <summary>A turret: the alien has no energy, so it may check its attacks whatever it did.</summary>
    private static void Turret(Arena arena) => arena.Alien.Energy = 0;

    /// <summary>The opening of a think (the soldier known where it stands) and the action it fills; the unit does not wait.</summary>
    private static (BrutalThinkScan Scan, BattleAiAction Action) Opened(Arena arena, bool seen = true)
    {
        if (seen) See(arena);
        arena.Soldier.TileLastSpottedBy[Hostile] = arena.Tile(10, 10);
        var scan = Open(arena, out var action, out var waits);
        Assert.False(waits);
        return (scan!, action);
    }

    private static bool Phase(Arena arena, bool seen = true, bool allowed = false)
    {
        var (scan, action) = Opened(arena, seen);
        arena.Alien.Ai!.Classic!.AllowedToCheckAttack |= allowed;
        (Last, LastScan) = (action, scan);
        return arena.Battle.BrutalThinkAttackFromHere(arena.Alien, action, scan);
    }

    private static BattleAiAction Last { get; set; } = null!;

    private static BrutalThinkScan LastScan { get; set; } = null!;

    // ---- brutalPsiAction ----

    private const string PsiAmp = "- type: AMP\n    battleType: 9\n    weight: 1\n    accuracyMindControl: 30\n    accuracyPanic: 30\n    accuracyUse: 30\n    psiAttackName: STR_PSI\n    flatUse: {time: true}\n" +
        "    flatPanic: {time: true}\n    flatMindControl: {time: true}\n    costUse: {time: USE}\n    costPanic: {time: PANIC}\n    costMindControl: {time: CONTROL}";

    /// <summary>The alien with an amp whose three actions cost the time units given (more than its 60 is out of reach), the soldier seen.</summary>
    private static (Arena Arena, ClassicAiMemory Memory, BattleItem Amp) Psi(int use = 99, int panic = 99, int control = 99, string amp = "", string unitExtra = "", bool soldierSeen = true)
    {
        var ampRule = PsiAmp.Replace("USE", use.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal).Replace("PANIC", panic.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("CONTROL", control.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) + (amp.Length == 0 ? "" : "\n    " + amp.Replace("\n", "\n    ", StringComparison.Ordinal));
        var arena = Build(unitExtra: unitExtra, armed: false, more: catalog => Replaced(catalog, GunText, ampRule + "\n  " + GunText));
        foreach (var item in arena.Battle.InventoryOf(arena.Alien).ToList()) arena.Battle.RemoveItem(item);
        arena.Alien.Stats = arena.Alien.Stats with { PsiSkill = 50, PsiStrength = 0 };
        arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 0, PsiStrength = 0, Bravery = 60 };
        arena.Soldier.Morale = 100;
        var item2 = new BattleItem(arena.Battle.TakeItemId(), "AMP") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND" };
        arena.Battle.AddItem(item2);
        if (soldierSeen) See(arena);
        var memory = arena.Alien.Ai!.Classic ??= new ClassicAiMemory(arena.Alien);
        return (arena, memory, item2);
    }

    private static bool Try(Arena arena, ClassicAiMemory memory, params int[] draws)
    {
        arena.Battle.Random = new ScriptedDraws(draws);
        return arena.Battle.BrutalPsiAction(arena.Alien, memory);
    }

    private static BattleUnit Victim(Arena arena, int id, int x, int y, int size = 1, BattleFaction faction = BattleFaction.Player)
    {
        var unit = Extra(arena, id, faction, x, y, size: size);
        unit.Stats = arena.Alien.Stats with { PsiSkill = 0, PsiStrength = 0, Bravery = 60 };
        unit.Morale = 100;
        unit.TurnsSinceSpotted[Hostile] = 0;
        unit.TurnsSinceSeenBy[Hostile] = 0;
        return unit;
    }

    [Fact]
    public void ThePsiActionIsTheBestOfTheThreeAttacksScaledByTheCalculationAndAPanicByTheVictimsMoraleAndBravery()
    {
        // Roll 55: the calculation is 50, 50/55 for a use and a mind control and, for a panic, that times min(morale 100, 110 - bravery 60) / 100.
        var (arena, memory, amp) = Psi(panic: 20, control: 20);
        Assert.True(Try(arena, memory, 55, 55));
        Assert.Equal((BattleActionType.MindControl, arena.Soldier.RequiredPosition, amp, arena.Soldier), (memory.PsiAction.Type, memory.PsiAction.Target, memory.PsiAction.Weapon, memory.AggroTarget));

        // The use is tried first and a tie keeps it.
        var (all, allMemory, _) = Psi(20, 20, 20);
        Assert.True(Try(all, allMemory, 55, 55, 55));
        Assert.Equal(BattleActionType.Use, allMemory.PsiAction.Type);

        // A panic alone is made; it has its weight (a victim with 0 morale panics for nothing).
        var (panic, panicMemory, _) = Psi(panic: 20);
        Assert.True(Try(panic, panicMemory, 55));
        Assert.Equal(BattleActionType.Panic, panicMemory.PsiAction.Type);
        panic.Soldier.Morale = 0;
        panicMemory.PsiAction.Type = BattleActionType.None;
        Assert.False(Try(panic, panicMemory, 55));
        Assert.Null(panicMemory.AggroTarget);
        Assert.Equal(BattleActionType.None, panicMemory.PsiAction.Type);
    }

    [Fact]
    public void ALowCalculationOrNoTimeUnitsForAnActionMakesNoPsiAttackAndTheWayOutOfSightIsAddedToTheCosts()
    {
        var (low, lowMemory, _) = Psi(panic: 20);
        Assert.False(Try(low, lowMemory, 0));
        // An amp whose actions cost more than the unit has, or no amp, makes none.
        var (poor, poorMemory, _) = Psi();
        Assert.False(Try(poor, poorMemory, 55));
        var (bare, bareMemory, amp) = Psi(panic: 20);
        bare.Battle.RemoveItem(amp);
        Assert.False(Try(bare, bareMemory, 55));
        // The time units and energy to break the line of sight come on top of the costs.
        var (way, wayMemory, _) = Psi(panic: 20);
        wayMemory.TimeUnitsToBreakLineOfSight = 41;
        wayMemory.EnergyToBreakLineOfSight = 0;
        Assert.False(Try(way, wayMemory, 55));
        wayMemory.TimeUnitsToBreakLineOfSight = 40;
        Assert.True(Try(way, wayMemory, 55));
        // Energy too: the amp costs none, the way out costs more than the unit has.
        wayMemory.EnergyToBreakLineOfSight = 61;
        Assert.False(Try(way, wayMemory, 55));
    }

    [Fact]
    public void TheTargetsOfAPsiAttackAreValidUnitsOfSizeOneInRangeAndInSightWhenTheAmpNeedsItAndNotOnesThatPanicOrAreBerserkOrUnarmedCivilians()
    {
        // The soldier is not seen: no target. A tank (size 2) neither.
        var (unseen, unseenMemory, _) = Psi(panic: 20, soldierSeen: false);
        Assert.False(Try(unseen, unseenMemory, 55));
        var (tank, tankMemory, _) = Psi(panic: 20, soldierSeen: false);
        Victim(tank, 950, 10, 12, size: 2);
        Assert.False(Try(tank, tankMemory, 55));
        // An unarmed civilian is no target, an armed one is.
        var (civilian, civilianMemory, _) = Psi(panic: 20, soldierSeen: false);
        var neutral = Victim(civilian, 951, 10, 12, faction: BattleFaction.Neutral);
        Assert.False(Try(civilian, civilianMemory, 55));
        civilian.Battle.AddItem(new BattleItem(civilian.Battle.TakeItemId(), "AMP") { OwnerUnitId = neutral.Id, Slot = "STR_RIGHT_HAND" });
        Assert.True(Try(civilian, civilianMemory, 55));
        Assert.Same(neutral, civilianMemory.AggroTarget);
        // The range, the line of sight (the list of the visible).
        var (ranged, rangedMemory, _) = Psi(panic: 20, amp: "maxRange: 3");
        Assert.False(Try(ranged, rangedMemory, 55));
        var (sight, sightMemory, _) = Psi(panic: 20, amp: "LOSRequired: true");
        sight.Alien.ClearVisibleUnits();
        Assert.False(Try(sight, sightMemory, 55));
        sight.Alien.AddToVisibleUnits(sight.Soldier.Id);
        Assert.True(Try(sight, sightMemory, 55));
        // A unit that panics or is berserk is left alone.
        foreach (var status in new[] { BattleUnitStatus.Panicking, BattleUnitStatus.Berserk })
        {
            var (busy, busyMemory, _) = Psi(panic: 20);
            busy.Soldier.Status = status;
            Assert.False(Try(busy, busyMemory, 55));
        }
    }

    [Fact]
    public void ThePanicCannotBeMadeOnAUnitThatCannotPanicNorTheMindControlOnOneThatCannotBeControlled()
    {
        foreach (var (extra, panic, control) in new[] { ("    canPanic: false\n", 20, 99), ("    canBeMindControlled: false\n", 99, 20) })
        {
            var (arena, memory, _) = Psi(panic: panic, control: control, unitExtra: extra, soldierSeen: false);
            Victim(arena, 952, 10, 12);
            Assert.False(Try(arena, memory, 55, 55));
        }
        var (plain, plainMemory, _) = Psi(panic: 20, soldierSeen: false);
        Victim(plain, 953, 10, 12);
        Assert.True(Try(plain, plainMemory, 55));
    }

    // ---- brutalThink's first phase ----

    [Fact]
    public void ATurretAttacksFromItsTileWithTheBestModeAndTheActionIsFilledInWithItsNumberCountedDownAndAKneelWhenTheTimeUnitsAllowIt()
    {
        var arena = Build(gun: AimedOnly, alienExtra: "    allowsKneeling: true\n");
        Turret(arena);
        Assert.True(Phase(arena));
        var gun = Weapon(arena);
        Assert.Equal((BattleActionType.AimedShot, arena.Soldier.RequiredPosition, gun, 2), (Last.Type, Last.Target, Last.Weapon, Last.Number));
        // 4 to kneel down and the shot are within the 60 time units.
        Assert.True(Last.Kneel);

        // The shot is paid for with the time units left but not the kneeling before it (and the unit has not the most time units: the permission is not changed).
        var time = BattleActionCost.For(arena.Battle.RequiredRules, BattleActionType.AimedShot, arena.Alien, gun).Time;
        arena.Alien.TimeUnits = time + 4 - 1;
        Assert.True(Phase(arena));
        Assert.Equal(BattleActionType.AimedShot, Last.Type);
        Assert.False(Last.Kneel);
        arena.Alien.TimeUnits = time + 4;
        Assert.True(Phase(arena));
        Assert.True(Last.Kneel);

        // An armor that does not allow it, or a unit that floats, does not kneel.
        var stiff = Build(gun: AimedOnly);
        Turret(stiff);
        Assert.True(Phase(stiff));
        Assert.False(Last.Kneel);
        var floating = Build(gun: AimedOnly, alienExtra: "    allowsKneeling: true\n");
        Turret(floating);
        floating.Alien.Floating = true;
        Assert.True(Phase(floating));
        Assert.False(Last.Kneel);
    }

    [Fact]
    public void TheWayOutOfSightIsSetAsideForTheKneelOfAnAimedOrAutoShotAndNotForAnotherMode()
    {
        var arena = Build(gun: AimedOnly, alienExtra: "    allowsKneeling: true\n");
        Turret(arena);
        var (scan, action) = Opened(arena);
        var memory = arena.Alien.Ai!.Classic!;
        // The opening forgets a way out when the time units are not the ones it was made with: set it after.
        memory.TimeUnitsToBreakLineOfSight = 4;
        memory.EnergyToBreakLineOfSight = 0;
        // The kneel down (4), the shot, the way out (4) and the kneel up there (8).
        var time = BattleActionCost.For(arena.Battle.RequiredRules, BattleActionType.AimedShot, arena.Alien, Weapon(arena)).Time;
        arena.Alien.TimeUnits = 4 + time + 4 + 8 - 1;
        arena.Battle.BrutalThinkAttackFromHere(arena.Alien, action, scan);
        Assert.Equal(BattleActionType.AimedShot, action.Type);
        Assert.False(action.Kneel);
        arena.Alien.TimeUnits = 4 + time + 4 + 8;
        action.Kneel = false;
        arena.Battle.BrutalThinkAttackFromHere(arena.Alien, action, scan);
        Assert.True(action.Kneel);
    }

    [Fact]
    public void AUnitThatMayNotCheckItsAttacksSkipsThePhaseAndOneThatMayNotCheckAgainAndTheStartOfTheTurnIsKept()
    {
        var arena = Build();
        var memory = arena.Alien.Ai!.Classic ??= new ClassicAiMemory(arena.Alien);
        // A mobile unit with the whole of its time units and damage to do from here still has not the permission (the reference grants it later in the think).
        Assert.False(Phase(arena));
        Assert.Equal(arena.Alien.RequiredPosition, memory.PositionAtStartOfTurn);
        Assert.Equal(BattleActionType.Rethink, memory.AttackAction.Type);
        Assert.False(memory.AllowedToCheckAttack);
        // The attack was not checked (the end of the think reads this to rethink).
        Assert.False(LastScan.CheckedAttack);
        Assert.Equal(3, Last.Number);
        // The weapon's range and the sweep mode are set up (a turret sweeps).
        Assert.Equal(arena.Battle.MaxExtenderRangeWith(arena.Alien, 60), LastScan.WeaponRange);
        Assert.False(LastScan.SweepMode);
        var turret = Build();
        Turret(turret);
        Assert.True(Phase(turret));
        Assert.True(LastScan.SweepMode);

        // With permission, damage to do and nothing but a gun the unit attacks.
        var allowed = Build();
        Assert.True(Phase(allowed, allowed: true));
        Assert.NotEqual(BattleActionType.Rethink, Last.Type);

        // Nothing it may attack: it loses the permission (at the start of the turn for want of damage to do, else at the end of the phase) and finds no attack.
        var nothing = Build();
        Assert.False(Phase(nothing, seen: false, allowed: true));
        Assert.False(LastScan.CheckedAttack);
        Assert.False(nothing.Alien.Ai!.Classic!.AllowedToCheckAttack);
        Assert.Equal(nothing.Alien.RequiredPosition, nothing.Alien.Ai.Classic.PositionAtStartOfTurn);

        // After a move (not all the time units) the start of the turn is not noted again.
        var moved = Build();
        moved.Alien.TimeUnits = 50;
        Assert.False(Phase(moved, seen: false, allowed: true));
        // The check was made here and found nothing: not the same as no check.
        Assert.True(LastScan.CheckedAttack);
        Assert.False(moved.Alien.Ai!.Classic!.AllowedToCheckAttack);
        Assert.NotEqual(moved.Alien.RequiredPosition, moved.Alien.Ai.Classic.PositionAtStartOfTurn);
    }

    private static BattleItem Weapon(Arena arena) => arena.Battle.InventoryOf(arena.Alien).First(static item => item.Slot == "STR_RIGHT_HAND");

    [Fact]
    public void APsiAmpAttacksInThePhaseWhateverThePermissionAndItsActionIsTheAttacks()
    {
        var (arena, memory, amp) = Psi(panic: 20, control: 20);
        var (scan, action) = Opened(arena);
        arena.Battle.Random = new ScriptedDraws(55, 55);
        Assert.True(arena.Battle.BrutalThinkAttackFromHere(arena.Alien, action, scan));
        Assert.Equal((BattleActionType.MindControl, arena.Soldier.RequiredPosition, amp, 2), (action.Type, action.Target, action.Weapon, action.Number));
        Assert.Equal(BattleActionType.MindControl, memory.PsiAction.Type);
        // The psi attack of the last think is not kept: a unit with an amp that finds nothing starts with a clear psi action and carries on (no gun, nothing else to attack with).
        var (scan2, action2) = Opened(arena);
        arena.Battle.Random = new ScriptedDraws(0, 0);
        Assert.False(arena.Battle.BrutalThinkAttackFromHere(arena.Alien, action2, scan2));
        Assert.Equal(BattleActionType.None, memory.PsiAction.Type);
        Assert.Equal(BattleActionType.Rethink, memory.AttackAction.Type);
        Assert.Equal(3, action2.Number);
    }

    [Fact]
    public void ATurretWithOnlyAGrenadeThrowsItAndPaysForTheTakeAndThePrimingAndPrimesItWhenItWasNot()
    {
        var arena = Build(armed: false, grenade: Grenade);
        Turret(arena);
        var grenade = Belt(arena, "GRENADE");
        var before = arena.Alien.TimeUnits;
        Assert.True(Phase(arena));
        Assert.Equal((BattleActionType.Throw, arena.Soldier.RequiredPosition, grenade, 2), (Last.Type, Last.Target, Last.Weapon, Last.Number));
        Assert.True(grenade.FuseEnabled);
        var memory = arena.Alien.Ai!.Classic!;
        var throwCost = BattleActionCost.For(arena.Battle.RequiredRules, BattleActionType.Throw, arena.Alien, grenade).Time;
        // The cost the sniper's choice weighed was the throw, the take of the grenade to the hand and the priming: all but the throw is paid now.
        Assert.Equal(memory.CostThrow.Time - throwCost, before - arena.Alien.TimeUnits);
        Assert.True(before > arena.Alien.TimeUnits);

        // A grenade that is primed already costs nothing more.
        var primed = Build(armed: false, grenade: Grenade);
        Turret(primed);
        var fused = Belt(primed, "GRENADE", primed: true);
        var timeUnits = primed.Alien.TimeUnits;
        Assert.True(Phase(primed));
        Assert.Equal(fused, Last.Weapon);
        Assert.Equal(timeUnits, primed.Alien.TimeUnits);
    }

    [Fact]
    public void ABlasterLaunchesInThePhaseWithItsWaypointsCopied()
    {
        var arena = Build(gun: BlasterGun, clip: BlastClip);
        Assert.True(Phase(arena));
        Assert.Equal(BattleActionType.Launch, Last.Type);
        Assert.Equal(arena.Alien.Ai!.Classic!.AttackAction.Waypoints, Last.Waypoints);
        Assert.Equal(Last.Waypoints[0], Last.Target);
        Assert.Equal(2, Last.Number);
        Assert.NotEmpty(Last.Waypoints);
    }

    // ---- brutalBlaster ----

    private static (Arena Arena, ClassicAiMemory Memory) Launcher(string waypoints = "3", int cheat = 0)
    {
        var arena = Build(gun: BlasterGun.Replace("waypoints: 3", "waypoints: " + waypoints, StringComparison.Ordinal), clip: BlastClip, cheat: cheat);
        var (memory, _) = Armed(arena);
        (memory.Blaster, memory.Rifle) = (true, false);
        // As the first phase leaves them: a rethink, and no target yet.
        memory.AttackAction.Type = BattleActionType.Rethink;
        memory.AggroTarget = null;
        See(arena);
        return (arena, memory);
    }

    /// <summary>A wall across the map at the column with a gap of the row, over both levels.</summary>
    internal static void Wall(Arena arena, int x, int gap)
    {
        for (var y = 0; y < arena.Map.Length; y++)
            if (y != gap)
                for (var z = 0; z < arena.Map.Height; z++) arena.Put(x, y, z, BattleTilePart.ObjectPart, SolidWall);
    }

    [Fact]
    public void ABlasterAtATargetInTheOpenLaunchesAtItWithTheWaypointAtItsTileAndAnotherWhenTheWeaponHoldsMore()
    {
        var (arena, memory) = Launcher();
        arena.Battle.BrutalBlaster(arena.Alien, memory);
        Assert.Equal(BattleActionType.Launch, memory.AttackAction.Type);
        Assert.Equal(arena.Soldier.RequiredPosition, memory.AttackAction.Target);
        Assert.Same(arena.Soldier, memory.AggroTarget);
        // The path is straight: the target is the one corner, and the weapon holds more, so the last waypoint is the target again.
        Assert.Equal([At(10, 10), At(10, 10)], memory.AttackAction.Waypoints);

        // A launcher with two waypoints is the same; a straight path is two of them for a single waypoint's weapon too many.
        var (two, twoMemory) = Launcher("2");
        two.Battle.BrutalBlaster(two.Alien, twoMemory);
        Assert.Equal([At(10, 10)], twoMemory.AttackAction.Waypoints.Distinct());
        var (one, oneMemory) = Launcher("1");
        one.Battle.BrutalBlaster(one.Alien, oneMemory);
        Assert.Equal(BattleActionType.Rethink, oneMemory.AttackAction.Type);
        Assert.Null(oneMemory.AggroTarget);
    }

    [Fact]
    public void AWallTheMissileGoesAroundNeedsMoreWaypointsAndTooFewMakeNoLaunch()
    {
        var (arena, memory) = Launcher("6");
        Wall(arena, 12, 20);
        arena.Battle.BrutalBlaster(arena.Alien, memory);
        Assert.Equal(BattleActionType.Launch, memory.AttackAction.Type);
        var waypoints = memory.AttackAction.Waypoints;
        Assert.True(waypoints.Count >= 3);
        Assert.Equal(waypoints[0], memory.AttackAction.Target);
        Assert.Equal(At(10, 10), waypoints[^1]);
        // The way is through the gap at the far end of the wall.
        Assert.Contains(waypoints, position => position.X <= 13 && position.X >= 11 && position.Y >= 19);
        var nodes = arena.Battle.AiPathfinder.FindReachableNodes(arena.Alien, new BattleActionCost(), true, missileTarget: arena.Soldier).Nodes;
        var needed = arena.Battle.RequiredWayPointCount(arena.Alien, At(10, 10), nodes);
        Assert.True(needed >= 3);
        Assert.True(waypoints.Count <= 6);

        // A launcher with fewer waypoints than the way needs finds no target.
        var (few, fewMemory) = Launcher((needed - 1).ToString(CultureInfo.InvariantCulture));
        Wall(few, 12, 20);
        few.Battle.BrutalBlaster(few.Alien, fewMemory);
        Assert.Equal(BattleActionType.Rethink, fewMemory.AttackAction.Type);
        Assert.Null(fewMemory.AggroTarget);
        Assert.Empty(fewMemory.AttackAction.Waypoints);
    }

    [Fact]
    public void AStraightWayNeedsTwoWaypointsABendOneMoreAndAPositionTheNodesDoNotHoldOne()
    {
        var arena = Build();
        var nodes = arena.Battle.AiPathfinder.FindReachableNodes(arena.Alien, new BattleActionCost(), true, missileTarget: arena.Soldier).Nodes;
        Assert.Equal(2, arena.Battle.RequiredWayPointCount(arena.Alien, At(10, 10), nodes));
        Assert.Equal(1, arena.Battle.RequiredWayPointCount(arena.Alien, At(-5, 3), nodes));
        Assert.Equal(1, arena.Battle.RequiredWayPointCount(arena.Alien, arena.Alien.RequiredPosition, nodes));
        // A level change counts as a corner: the way down the other level's tile is another waypoint than the straight line along the floor.
        Assert.True(arena.Battle.RequiredWayPointCount(arena.Alien, At(10, 11), nodes) >= 2);
    }

    [Fact]
    public void ABlasterNeedsTheTimeUnitsForALaunchAndAMissileThatIsNotLoadedHasNoTarget()
    {
        var (poor, poorMemory) = Launcher();
        var launch = BattleActionCost.For(poor.Battle.RequiredRules, BattleActionType.Launch, poor.Alien, poorMemory.AttackAction.Weapon).Time;
        poor.Alien.TimeUnits = launch - 1;
        poor.Battle.BrutalBlaster(poor.Alien, poorMemory);
        Assert.Null(poorMemory.AggroTarget);
        Assert.Equal(BattleActionType.Rethink, poorMemory.AttackAction.Type);
        poor.Alien.TimeUnits = launch;
        poor.Battle.BrutalBlaster(poor.Alien, poorMemory);
        Assert.Equal(BattleActionType.Launch, poorMemory.AttackAction.Type);
        // The way out of sight comes on top of the cost.
        var (way, wayMemory) = Launcher();
        wayMemory.TimeUnitsToBreakLineOfSight = 60 - launch + 1;
        wayMemory.EnergyToBreakLineOfSight = 0;
        way.Battle.BrutalBlaster(way.Alien, wayMemory);
        Assert.Null(wayMemory.AggroTarget);

        var (empty, emptyMemory) = Launcher();
        var gun = emptyMemory.AttackAction.Weapon!;
        empty.Battle.Items.First(item => item.Id == gun.AmmoSlots[0]).AmmoQuantity = 0;
        empty.Battle.BrutalBlaster(empty.Alien, emptyMemory);
        Assert.Null(emptyMemory.AggroTarget);
        Assert.Equal(BattleActionType.Rethink, emptyMemory.AttackAction.Type);
    }

    [Fact]
    public void ABlasterNeedsABlastThatIsWorthSomethingAndOneThatWouldHitItsOwnSideWeighsLess()
    {
        // A friend beside the soldier takes a point off the blast: the soldier is no target any more.
        var (arena, memory) = Launcher();
        Extra(arena, 90, BattleFaction.Hostile, 11, 10);
        arena.Battle.BrutalBlaster(arena.Alien, memory);
        Assert.Equal(BattleActionType.Rethink, memory.AttackAction.Type);
        Assert.Null(memory.AggroTarget);
    }

    [Fact]
    public void ABlasterFiresBlindAtATileWhereAnEnemyWasSeenWithinAturnOnlyWhenTheAiCheatsAndTheTileIsForgottenAfterwards()
    {
        var (arena, memory) = Launcher();
        arena.Soldier.TurnsSinceSeenBy[Hostile] = 1;
        arena.Soldier.TileLastSpottedForBlindShotBy[Hostile] = arena.Tile(10, 10);
        arena.Battle.BrutalBlaster(arena.Alien, memory);
        Assert.Equal(BattleActionType.Launch, memory.AttackAction.Type);
        Assert.Same(arena.Soldier, memory.AggroTarget);
        Assert.Equal(At(10, 10), memory.AttackAction.Waypoints[^1]);
        Assert.Equal(-1, arena.Soldier.TileLastSpottedForBlindShotBy[Hostile]);

        // Not when the unit has not seen it for two turns, or when the AI's cheat mode is below 0.
        var (old, oldMemory) = Launcher();
        old.Soldier.TurnsSinceSeenBy[Hostile] = 2;
        old.Soldier.TileLastSpottedForBlindShotBy[Hostile] = old.Tile(10, 10);
        old.Battle.BrutalBlaster(old.Alien, oldMemory);
        Assert.Null(oldMemory.AggroTarget);
        var (honest, honestMemory) = Launcher(cheat: -1);
        honest.Soldier.TurnsSinceSeenBy[Hostile] = 1;
        honest.Soldier.TileLastSpottedForBlindShotBy[Hostile] = honest.Tile(10, 10);
        honest.Battle.BrutalBlaster(honest.Alien, honestMemory);
        Assert.Null(honestMemory.AggroTarget);
    }

    [Fact]
    public void ABlasterKeepsItsMissilesFromAStartPointOnlyWhenTheOptionToIgnoreTheDelayIsOff()
    {
        var (arena, memory) = Launcher();
        arena.Put(10, 10, 0, BattleTilePart.Floor, StartFloorId());
        arena.Battle.BrutalBlaster(arena.Alien, memory);
        Assert.Equal(BattleActionType.Launch, memory.AttackAction.Type);
        var (kept, keptMemory) = Launcher();
        kept.Put(10, 10, 0, BattleTilePart.Floor, StartFloorId());
        kept.Battle.Options = new BattleOptions { IgnoreDelay = false, Pathing = new BattlePathingOptions { BrutalAi = true } };
        kept.Battle.BrutalBlaster(kept.Alien, keptMemory);
        Assert.Equal(BattleActionType.Rethink, keptMemory.AttackAction.Type);
        Assert.Empty(keptMemory.AttackAction.Waypoints);
    }

    private static int StartFloorId() => StartFloor;

    [Fact]
    public void AnUnlimitedLauncherPutsAWaypointOnEveryNodeOfThePath()
    {
        var (arena, memory) = Launcher("-1");
        Wall(arena, 12, 20);
        arena.Battle.BrutalBlaster(arena.Alien, memory);
        Assert.Equal(BattleActionType.Launch, memory.AttackAction.Type);
        // The path has at least as many nodes as the distance round the wall.
        Assert.True(memory.AttackAction.Waypoints.Count >= 20);
        Assert.Equal(memory.AttackAction.Waypoints[0], memory.AttackAction.Target);
    }

    [Fact]
    public void AMissileSearchGivesTheNodesOfTheThinksListTheirNewCostsAndLinksAndKeepsTheOnesItDoesNotVisit()
    {
        var arena = Build();
        var memory = arena.Alien.Ai!.Classic ??= new ClassicAiMemory(arena.Alien);
        var a = new BattleReachableNode(At(1, 1), new PathfindingCost(1, 1), null, -1);
        var b = new BattleReachableNode(At(2, 2), new PathfindingCost(2, 2), At(1, 1), 3);
        var c = new BattleReachableNode(At(3, 3), new PathfindingCost(3, 3), At(2, 2), 3);
        memory.AllPathFindingNodes = [a, b, c];
        var b2 = new BattleReachableNode(At(2, 2), new PathfindingCost(9, 9), At(5, 5), 1);
        var other = new BattleReachableNode(At(7, 7), new PathfindingCost(1, 1), null, -1);
        arena.Battle.ApplyLaterSearch(memory, [other, b2]);
        Assert.Equal([a, b2, c], memory.AllPathFindingNodes);
    }

    [Fact]
    public void ASearchWithAMissileTargetFliesAndSoReachesWhereTheUnitCouldNotWalk()
    {
        var arena = Build();
        // A wall of objects across level 0 only, with nothing on level 1: a walker cannot cross it, a flyer goes over it and down to the target's tile.
        for (var y = 0; y < arena.Map.Length; y++) arena.Put(12, y, 0, BattleTilePart.ObjectPart, SolidWall);
        var walking = arena.Battle.AiPathfinder.FindReachableNodes(arena.Alien, new BattleActionCost(), true).Nodes;
        Assert.DoesNotContain(walking, node => node.Position == At(10, 10));
        var flying = arena.Battle.AiPathfinder.FindReachableNodes(arena.Alien, new BattleActionCost(), true, missileTarget: arena.Soldier).Nodes;
        Assert.Contains(flying, node => node.Position == At(10, 10));
        Assert.Contains(flying, node => node.Position.X == 12 && node.Position.Z == 1);
    }

    /// <summary>A copy of the gun as a special weapon of the unit (a built-in one: no slot).</summary>
    private static BattleItem Special(Arena arena)
    {
        var item = GunFor(arena.Battle, arena.Alien);
        item.Slot = "";
        item.IsSpecialWeapon = true;
        arena.Alien.SpecialWeaponIds.Add(item.Id);
        return item;
    }

    [Fact]
    public void ASpecialFirearmThatHoldsWaypointsMakesTheUnitABlasterWithItAsTheWeaponOnlyWhenNoWeaponWasChosenAndOneThatHoldsNoneDoesNot()
    {
        var arena = Build(gun: BlasterGun, clip: BlastClip, armed: false);
        var memory = arena.Alien.Ai!.Classic ??= new ClassicAiMemory(arena.Alien);
        memory.Pathfinder = arena.Battle.AiPathfinder;
        var special = Special(arena);
        See(arena);
        memory.AttackAction.Type = BattleActionType.Rethink;
        Assert.False(memory.Blaster);
        arena.Battle.BrutalBlaster(arena.Alien, memory);
        Assert.True(memory.Blaster);
        Assert.Same(special, memory.AttackAction.Weapon);
        Assert.Equal(BattleActionType.Launch, memory.AttackAction.Type);

        // A unit that is a blaster by a gun in its hand keeps that gun as its attack's weapon.
        var held = Build(gun: BlasterGun, clip: BlastClip);
        var (heldMemory, gun) = Armed(held);
        heldMemory.Blaster = true;
        Special(held);
        See(held);
        heldMemory.AttackAction.Type = BattleActionType.Rethink;
        heldMemory.AggroTarget = null;
        held.Battle.BrutalBlaster(held.Alien, heldMemory);
        Assert.Same(gun, heldMemory.AttackAction.Weapon);
        Assert.Equal(BattleActionType.Launch, heldMemory.AttackAction.Type);

        // A special firearm that holds no waypoints does not make the unit a blaster.
        var bare = Build(gun: "costAimed: {time: 30}\naccuracyAimed: 100", clip: BlastClip, armed: false);
        var bareMemory = bare.Alien.Ai!.Classic ??= new ClassicAiMemory(bare.Alien);
        bareMemory.Pathfinder = bare.Battle.AiPathfinder;
        Special(bare);
        See(bare);
        bareMemory.AttackAction.Type = BattleActionType.Rethink;
        bare.Battle.BrutalBlaster(bare.Alien, bareMemory);
        Assert.False(bareMemory.Blaster);
        Assert.Null(bareMemory.AttackAction.Weapon);
        Assert.Equal(BattleActionType.Rethink, bareMemory.AttackAction.Type);
    }

    [Fact]
    public void AnUnlimitedLauncherLiftsTheWaypointOverAnObjectOnlyWhenTheTileAboveIsOpenAndHasNoFloor()
    {
        // A column of an object that a missile crosses (it only stops sight) over the whole level 0, at x = 12.
        static (Arena, ClassicAiMemory) Hazy(Action<Arena>? above = null)
        {
            var (arena, memory) = Launcher("-1");
            for (var y = 0; y < arena.Map.Length; y++) arena.Put(12, y, 0, BattleTilePart.ObjectPart, Haze);
            above?.Invoke(arena);
            return (arena, memory);
        }

        var (open, openMemory) = Hazy();
        open.Battle.BrutalBlaster(open.Alien, openMemory);
        Assert.Equal(BattleActionType.Launch, openMemory.AttackAction.Type);
        Assert.Contains(At(12, 10, 1), openMemory.AttackAction.Waypoints);
        Assert.DoesNotContain(At(12, 10, 0), openMemory.AttackAction.Waypoints);
        Assert.Contains(At(13, 10, 0), openMemory.AttackAction.Waypoints);

        // An object above, or a floor above, keeps the waypoint on the tile.
        var (blocked, blockedMemory) = Hazy(arena => arena.Put(12, 10, 1, BattleTilePart.ObjectPart, Haze));
        blocked.Battle.BrutalBlaster(blocked.Alien, blockedMemory);
        Assert.Contains(At(12, 10, 0), blockedMemory.AttackAction.Waypoints);
        Assert.DoesNotContain(At(12, 10, 1), blockedMemory.AttackAction.Waypoints);
        var (floored, flooredMemory) = Hazy(arena => arena.Put(12, 10, 1, BattleTilePart.Floor, Floor));
        floored.Battle.BrutalBlaster(floored.Alien, flooredMemory);
        Assert.Contains(At(12, 10, 0), flooredMemory.AttackAction.Waypoints);
        Assert.DoesNotContain(At(12, 10, 1), flooredMemory.AttackAction.Waypoints);

        // A limited launcher does not lift.
        var (limited, limitedMemory) = Launcher("6");
        for (var y = 0; y < limited.Map.Length; y++) limited.Put(12, y, 0, BattleTilePart.ObjectPart, Haze);
        limited.Battle.BrutalBlaster(limited.Alien, limitedMemory);
        Assert.DoesNotContain(limitedMemory.AttackAction.Waypoints, static position => position.Z != 0);
    }

    [Fact]
    public void AWayThatKeepsItsDirectionButLosesTileSightOfTheLastWaypointNeedsAnotherWaypointAndAnotherIsPlacedThere()
    {
        // A column of an object that stops sight (a missile crosses it): the straight way west is a corner at each of the three tiles from the target that the sight of the last waypoint's tile fails on.
        static (Arena, ClassicAiMemory) Hazy(string waypoints)
        {
            var (arena, memory) = Launcher(waypoints);
            for (var y = 0; y < arena.Map.Length; y++) arena.Put(12, y, 0, BattleTilePart.ObjectPart, Haze);
            arena.Relight();
            arena.Battle.ResetVisibilityCache();
            return (arena, memory);
        }

        var (arena, memory) = Hazy("4");
        var nodes = arena.Battle.AiPathfinder.FindReachableNodes(arena.Alien, new BattleActionCost(), true, missileTarget: arena.Soldier).Nodes;
        Assert.Equal(4, arena.Battle.RequiredWayPointCount(arena.Alien, At(10, 10), nodes));
        arena.Battle.BrutalBlaster(arena.Alien, memory);
        Assert.Equal(BattleActionType.Launch, memory.AttackAction.Type);
        Assert.Equal([At(12, 10), At(11, 10), At(10, 10), At(10, 10)], memory.AttackAction.Waypoints);

        // A launcher with one waypoint fewer than the way needs makes no launch.
        var (few, fewMemory) = Hazy("3");
        few.Battle.BrutalBlaster(few.Alien, fewMemory);
        Assert.Null(fewMemory.AggroTarget);
        Assert.Equal(BattleActionType.Rethink, fewMemory.AttackAction.Type);
    }

    [Fact]
    public void AWayThatChangesLevelWhileKeepingItsDirectionNeedsAWaypointAtTheChange()
    {
        // The soldier is north of the alien behind a wall of objects over level 0 only: the missile goes up, over and down, and the way up and the steps north have the same direction (4).
        static (Arena, ClassicAiMemory) Behind(string waypoints)
        {
            var (arena, memory) = Launcher(waypoints);
            arena.Battle.SetTile(arena.Soldier, At(15, 3));
            for (var x = 0; x < arena.Map.Width; x++) arena.Put(x, 7, 0, BattleTilePart.ObjectPart, SolidWall);
            arena.Relight();
            arena.Battle.ResetVisibilityCache();
            See(arena);
            return (arena, memory);
        }

        var (arena, memory) = Behind("3");
        var nodes = arena.Battle.AiPathfinder.FindReachableNodes(arena.Alien, new BattleActionCost(), true, missileTarget: arena.Soldier).Nodes;
        Assert.Equal(3, arena.Battle.RequiredWayPointCount(arena.Alien, At(15, 3), nodes));
        arena.Battle.BrutalBlaster(arena.Alien, memory);
        Assert.Equal(BattleActionType.Launch, memory.AttackAction.Type);
        // The waypoint at the change is at the level the way goes up to, on the tile it goes up from.
        Assert.Equal([At(15, 8, 1), At(15, 3), At(15, 3)], memory.AttackAction.Waypoints);

        var (few, fewMemory) = Behind("2");
        few.Battle.BrutalBlaster(few.Alien, fewMemory);
        Assert.Null(fewMemory.AggroTarget);
        Assert.Equal(BattleActionType.Rethink, fewMemory.AttackAction.Type);
    }

    [Fact]
    public void TheBlastersSearchesBringTheNodesOfTheThinksListUpToDate()
    {
        var (arena, memory) = Launcher();
        var stale = new BattleReachableNode(At(12, 10), new PathfindingCost(250, 250), At(1, 1), 1);
        // A node the searches never visit (off the map) keeps what it has.
        var unvisited = new BattleReachableNode(At(100, 100), new PathfindingCost(7, 7), null, -1);
        memory.AllPathFindingNodes = [stale, unvisited];
        arena.Battle.BrutalBlaster(arena.Alien, memory);
        var search = arena.Battle.AiPathfinder.FindReachableNodes(arena.Alien, new BattleActionCost(), true, missileTarget: arena.Soldier).Nodes;
        var fresh = search.First(static node => node.Position == At(12, 10));
        Assert.NotEqual(stale, fresh);
        Assert.Equal([fresh, unvisited], memory.AllPathFindingNodes);
    }

    [Fact]
    public void ABlasterTakesTheFirstTargetWhoseBlastIsWorthSomethingAndNotTheBestOne()
    {
        // The soldier alone is worth 1; the two beside each other farther south are worth more, and they come after it.
        var (arena, memory) = Launcher("6");
        var far = Victim(arena, 91, 10, 18);
        Victim(arena, 92, 11, 18);
        var battle = arena.Battle;
        Assert.True(battle.BrutalExplosiveEfficacy(far.RequiredPosition, arena.Alien, 4, false) > battle.BrutalExplosiveEfficacy(arena.Soldier.RequiredPosition, arena.Alien, 4, false));
        battle.BrutalBlaster(arena.Alien, memory);
        Assert.Equal(BattleActionType.Launch, memory.AttackAction.Type);
        Assert.Same(arena.Soldier, memory.AggroTarget);
        Assert.Equal(At(10, 10), memory.AttackAction.Waypoints[^1]);
    }

    [Fact]
    public void ABlindLaunchNeedsABlastThatIsNotALossAndOneAtATileThatHitsNothingIsGoodEnough()
    {
        // The soldier has left the tile it was seen on: the blast at that tile hits nothing (0), and that is good enough.
        var (arena, memory) = Launcher();
        arena.Battle.SetTile(arena.Soldier, At(20, 20));
        arena.Soldier.TurnsSinceSeenBy[Hostile] = 1;
        arena.Soldier.TileLastSpottedForBlindShotBy[Hostile] = arena.Tile(10, 10);
        arena.Battle.BrutalBlaster(arena.Alien, memory);
        Assert.Equal(BattleActionType.Launch, memory.AttackAction.Type);
        Assert.Same(arena.Soldier, memory.AggroTarget);
        Assert.Equal(At(10, 10), memory.AttackAction.Waypoints[^1]);
        Assert.Equal(-1, arena.Soldier.TileLastSpottedForBlindShotBy[Hostile]);

        // A friend on the tile makes the blast a loss: no launch, and the tile is remembered still.
        var (loss, lossMemory) = Launcher();
        loss.Battle.SetTile(loss.Soldier, At(20, 20));
        loss.Soldier.TurnsSinceSeenBy[Hostile] = 1;
        loss.Soldier.TileLastSpottedForBlindShotBy[Hostile] = loss.Tile(10, 10);
        Extra(loss, 90, BattleFaction.Hostile, 10, 10);
        loss.Battle.BrutalBlaster(loss.Alien, lossMemory);
        Assert.Null(lossMemory.AggroTarget);
        Assert.Equal(BattleActionType.Rethink, lossMemory.AttackAction.Type);
        Assert.Equal(loss.Tile(10, 10), loss.Soldier.TileLastSpottedForBlindShotBy[Hostile]);
    }

    // ---- brutalGrenadeAction ----

    private static (Arena Arena, ClassicAiMemory Memory, BattleItem Grenade) Thrower(int cheat = 0, bool primed = false, string global = "")
    {
        var arena = Build(grenade: Grenade, cheat: cheat, global: global);
        var (memory, _) = Armed(arena);
        See(arena);
        var grenade = Belt(arena, "GRENADE", primed);
        memory.Grenade = true;
        memory.AttackAction.Type = BattleActionType.Rethink;
        memory.AggroTarget = null;
        return (arena, memory, grenade);
    }

    [Fact]
    public void AGrenadeIsThrownAtTheTargetsTileAndMakesTheUnitNoRangedOrMeleeAttacker()
    {
        var (arena, memory, grenade) = Thrower();
        memory.Rifle = memory.Melee = true;
        arena.Battle.BrutalGrenadeAction(arena.Alien, memory);
        Assert.Equal((BattleActionType.Throw, At(10, 10), grenade), (memory.AttackAction.Type, memory.AttackAction.Target, memory.AttackAction.Weapon));
        Assert.False(memory.Rifle);
        Assert.False(memory.Melee);
    }

    [Fact]
    public void AGrenadeIsThrownAwayFromAFriendBesideTheTargetWhereTheBlastCostsLess()
    {
        var (arena, memory, _) = Thrower();
        Extra(arena, 90, BattleFaction.Hostile, 11, 10);
        arena.Battle.BrutalGrenadeAction(arena.Alien, memory);
        Assert.Equal(BattleActionType.Throw, memory.AttackAction.Type);
        // At the soldier's tile the friend's loss cancels the gain; the first tile that gains is on the far side of the soldier.
        Assert.NotEqual(At(10, 10), memory.AttackAction.Target);
        Assert.True(memory.AttackAction.Target.X < 10);
        Assert.Null(memory.AggroTarget);
    }

    [Fact]
    public void ANoGrenadeOrNoTimeUnitsForTheTakeAndThePrimingOrATargetAlreadyThrownAtIsNotThrownAt()
    {
        var (arena, memory, _) = Thrower();
        arena.Battle.BrutalGrenadeAction(arena.Alien, memory);
        var cost = memory.AttackAction.Type;
        Assert.Equal(BattleActionType.Throw, cost);

        // The unit has no time units for the throw with the take (4) and the priming; one fewer than the cost is none.
        var (poor, poorMemory, grenade) = Thrower();
        var throwTime = BattleActionCost.For(poor.Battle.RequiredRules, BattleActionType.Throw, poor.Alien, grenade).Time + 4 +
            poor.Alien.ActionCost(grenade.BattleRule.ActionCosts, BattleActionType.Prime).Time;
        poor.Alien.TimeUnits = throwTime - 1;
        poor.Battle.BrutalGrenadeAction(poor.Alien, poorMemory);
        Assert.Equal(BattleActionType.Rethink, poorMemory.AttackAction.Type);
        // The turn towards the target is part of the cost (the unit's strafe facing is -1 outside a strafe, which makes it a turn off the facing it has): the tile that needs the fewest turns costs 1.
        poor.Alien.TimeUnits = throwTime + 1;
        poor.Battle.BrutalGrenadeAction(poor.Alien, poorMemory);
        Assert.Equal(BattleActionType.Throw, poorMemory.AttackAction.Type);
        Assert.True(poor.Battle.TurnCostTowards(poor.Alien, poorMemory.AttackAction.Target) <= 1);

        // A tile already marked dangerous (thrown at this turn) is passed over, the target's included.
        var (danger, dangerMemory, _) = Thrower();
        danger.Map.SetDangerous(danger.Tile(10, 10), true);
        danger.Battle.BrutalGrenadeAction(danger.Alien, dangerMemory);
        Assert.Equal(BattleActionType.Rethink, dangerMemory.AttackAction.Type);

        // A unit with no grenade on the belt throws nothing.
        var (bare, bareMemory, belt) = Thrower();
        bare.Battle.RemoveItem(belt);
        bare.Battle.BrutalGrenadeAction(bare.Alien, bareMemory);
        Assert.Equal(BattleActionType.Rethink, bareMemory.AttackAction.Type);

        // A target that is not valid (unseen) is no target.
        var (unseen, unseenMemory, _) = Thrower();
        unseen.Soldier.TurnsSinceSeenBy[Hostile] = 3;
        unseen.Battle.BrutalGrenadeAction(unseen.Alien, unseenMemory);
        Assert.Equal(BattleActionType.Rethink, unseenMemory.AttackAction.Type);
    }

    [Fact]
    public void AnAiThatCheatsAndIsEagerToBeRidOfAPrimedGrenadeThrowsItAtTheFarthestTileItSawAnEnemyOnWithinATurn()
    {
        var (arena, memory, grenade) = Thrower(cheat: 1, primed: true);
        // The soldier is not valid (not seen this turn, the cheat mode of 1 needs sight): the blind throw.
        arena.Soldier.TurnsSinceSeenBy[Hostile] = 1;
        arena.Soldier.TileLastSpottedForBlindShotBy[Hostile] = arena.Tile(10, 10);
        arena.Battle.BrutalGrenadeAction(arena.Alien, memory);
        Assert.Equal((BattleActionType.Throw, At(10, 10), grenade), (memory.AttackAction.Type, memory.AttackAction.Target, memory.AttackAction.Weapon));
        Assert.Same(arena.Soldier, memory.AggroTarget);
        Assert.Equal(-1, arena.Soldier.TileLastSpottedForBlindShotBy[Hostile]);

        // Not with a grenade that is not primed (no urgency), nor without the cheat mode over 0, nor for a unit not seen for two turns.
        foreach (var (cheat, primed, turns) in new[] { (1, false, 1), (0, true, 1), (1, true, 2) })
        {
            var (other, otherMemory, _) = Thrower(cheat, primed);
            other.Soldier.TurnsSinceSeenBy[Hostile] = turns;
            other.Soldier.TileLastSpottedForBlindShotBy[Hostile] = other.Tile(10, 10);
            other.Battle.BrutalGrenadeAction(other.Alien, otherMemory);
            Assert.Equal(BattleActionType.Rethink, otherMemory.AttackAction.Type);
        }
        // Nor at a tile the unit has no memory of, or one already marked dangerous.
        var (blank, blankMemory, _) = Thrower(cheat: 1, primed: true);
        blank.Soldier.TurnsSinceSeenBy[Hostile] = 1;
        blank.Battle.BrutalGrenadeAction(blank.Alien, blankMemory);
        Assert.Equal(BattleActionType.Rethink, blankMemory.AttackAction.Type);
        var (marked, markedMemory, _) = Thrower(cheat: 1, primed: true);
        marked.Soldier.TurnsSinceSeenBy[Hostile] = 1;
        marked.Soldier.TileLastSpottedForBlindShotBy[Hostile] = marked.Tile(10, 10);
        marked.Map.SetDangerous(marked.Tile(10, 10), true);
        marked.Battle.BrutalGrenadeAction(marked.Alien, markedMemory);
        Assert.Equal(BattleActionType.Rethink, markedMemory.AttackAction.Type);
    }

    [Fact]
    public void AGrenadeIsThrownAtTheTileBetweenAGroupAndNotAtOneThatPutsTheUnitInTheBlast()
    {
        // Three in a row: the blast of the one in the middle hits all three, the most that any tile gets.
        var (group, groupMemory, _) = Thrower();
        Victim(group, 91, 10, 11);
        Victim(group, 92, 10, 12);
        group.Battle.BrutalGrenadeAction(group.Alien, groupMemory);
        Assert.Equal((BattleActionType.Throw, At(10, 11)), (groupMemory.AttackAction.Type, groupMemory.AttackAction.Target));

        // The soldier stands two tiles from the alien: a blast on its tile would catch the alien too (the unit counts as a friend by its share of it), so the throw goes to a tile beyond it.
        var (near, nearMemory, _) = Thrower();
        near.Battle.SetTile(near.Soldier, At(13, 10));
        See(near);
        near.Battle.BrutalGrenadeAction(near.Alien, nearMemory);
        Assert.Equal(BattleActionType.Throw, nearMemory.AttackAction.Type);
        Assert.True(nearMemory.AttackAction.Target.X < 13);
    }

    [Fact]
    public void AUnitThatMayCheckAttacksThrowsAGrenadeInThePhaseWhenTheSnipersChoiceFindsNothingAndOnlyWithAGrenadeOnItsBelt()
    {
        // The way out of sight is added to the sniper's cost of a throw and not to the grenade action's: with the unit's time units short of the one by a point, only the second throws.
        (bool Acted, BattleAiAction Action, BattleItem Grenade, ClassicAiMemory Memory) Run(bool holdsGrenade)
        {
            var arena = Build(armed: false, grenade: Grenade);
            Turret(arena);
            var grenade = Belt(arena, "GRENADE");
            var (scan, action) = Opened(arena);
            var memory = arena.Alien.Ai!.Classic!;
            var throwTime = BattleActionCost.For(arena.Battle.RequiredRules, BattleActionType.Throw, arena.Alien, grenade).Time + 4 + arena.Alien.ActionCost(grenade.BattleRule.ActionCosts, BattleActionType.Prime).Time;
            memory.TimeUnitsToBreakLineOfSight = arena.Alien.TimeUnits - throwTime + 1;
            memory.EnergyToBreakLineOfSight = 0;
            memory.Grenade = holdsGrenade;
            arena.Battle.BrutalSelectSpottedUnitForSniper(arena.Alien, memory);
            Assert.Equal(BattleActionType.Rethink, memory.AttackAction.Type);
            return (arena.Battle.BrutalThinkAttackFromHere(arena.Alien, action, scan), action, grenade, memory);
        }

        var (acted, thrown, belt, _) = Run(true);
        Assert.True(acted);
        Assert.Equal((BattleActionType.Throw, belt), (thrown.Type, thrown.Weapon));
        var (idle, _, _, idleMemory) = Run(false);
        Assert.False(idle);
        Assert.Equal(BattleActionType.Rethink, idleMemory.AttackAction.Type);
    }

    [Fact]
    public void TheBlindThrowGoesToTheFarthestTileOfAnEnemySeenWithinATurnAndNotToOneWhereTheBlastIsALoss()
    {
        // The soldier is remembered 5 tiles away, a second enemy 12.
        (Arena, ClassicAiMemory, BattleUnit) Setup(bool friendOnTheFar)
        {
            var (arena, memory, _) = Thrower(cheat: 1, primed: true);
            arena.Soldier.TurnsSinceSeenBy[Hostile] = 1;
            arena.Soldier.TileLastSpottedForBlindShotBy[Hostile] = arena.Tile(10, 10);
            var second = Victim(arena, 91, 27, 27);
            second.TurnsSinceSeenBy[Hostile] = 1;
            second.TileLastSpottedForBlindShotBy[Hostile] = arena.Tile(3, 10);
            if (friendOnTheFar) Extra(arena, 90, BattleFaction.Hostile, 3, 10);
            return (arena, memory, second);
        }

        var (arena, memory, second) = Setup(false);
        arena.Battle.BrutalGrenadeAction(arena.Alien, memory);
        Assert.Equal((BattleActionType.Throw, At(3, 10)), (memory.AttackAction.Type, memory.AttackAction.Target));
        Assert.Same(second, memory.AggroTarget);
        Assert.Equal(-1, second.TileLastSpottedForBlindShotBy[Hostile]);

        // A friend stands on the far tile: a blast there is a loss, and the nearer tile is the throw.
        var (loss, lossMemory, _) = Setup(true);
        loss.Battle.BrutalGrenadeAction(loss.Alien, lossMemory);
        Assert.Equal((BattleActionType.Throw, At(10, 10)), (lossMemory.AttackAction.Type, lossMemory.AttackAction.Target));
        Assert.Same(loss.Soldier, lossMemory.AggroTarget);
    }

    // ---- blindFire, grenadeThrowAction, tryToPickUpGrenade ----

    [Fact]
    public void BlindFireShootsAtTheNearestRememberedTileOfAnEnemyThatIsNoLongerSeenAndForgetsItAndTheDangerousOnesCountFiveTimesTheDistance()
    {
        var arena = Build();
        var (memory, gun) = Armed(arena);
        // The soldier is out of sight, remembered where it stood; a second one is farther.
        arena.Soldier.TurnsSinceSeenBy[Hostile] = 1;
        arena.Soldier.TileLastSpottedBy[Hostile] = arena.Soldier.TileLastSpottedForBlindShotBy[Hostile] = arena.Tile(10, 10);
        var far = Extra(arena, 91, BattleFaction.Player, 3, 3);
        far.TurnsSinceSeenBy[Hostile] = 1;
        far.TileLastSpottedBy[Hostile] = far.TileLastSpottedForBlindShotBy[Hostile] = arena.Tile(3, 3);
        arena.Battle.BlindFire(arena.Alien, memory);
        Assert.Same(arena.Soldier, memory.AggroTarget);
        Assert.Equal(At(10, 10), memory.AttackAction.Target);
        Assert.Equal(gun, memory.AttackAction.Weapon);
        Assert.NotEqual(BattleActionType.Rethink, memory.AttackAction.Type);
        Assert.Equal(-1, arena.Soldier.TileLastSpottedForBlindShotBy[Hostile]);
        Assert.Equal(arena.Tile(3, 3), far.TileLastSpottedForBlindShotBy[Hostile]);

        // The near one is dangerous: five times its distance (5 to 25) is farther than the other (12.7 to the 3, 3).
        arena.Soldier.TileLastSpottedForBlindShotBy[Hostile] = arena.Tile(10, 10);
        arena.Map.SetDangerous(arena.Tile(10, 10), true);
        arena.Battle.BlindFire(arena.Alien, memory);
        Assert.Same(far, memory.AggroTarget);
        Assert.Equal(At(3, 3), memory.AttackAction.Target);
        Assert.Equal(arena.Tile(10, 10), arena.Soldier.TileLastSpottedForBlindShotBy[Hostile]);

        // Nothing remembered: a rethink with the main hand weapon and no target.
        arena.Soldier.TileLastSpottedForBlindShotBy[Hostile] = -1;
        arena.Battle.BlindFire(arena.Alien, memory);
        Assert.Null(memory.AggroTarget);
        Assert.Equal((BattleActionType.Rethink, gun), (memory.AttackAction.Type, memory.AttackAction.Weapon));
    }

    [Fact]
    public void BlindFireIgnoresAnEnemyTheAiSeesAndOneItDoesNotRememberAndAnAlly()
    {
        var arena = Build();
        var (memory, _) = Armed(arena);
        See(arena);
        arena.Soldier.TileLastSpottedForBlindShotBy[Hostile] = arena.Tile(10, 10);
        arena.Battle.BlindFire(arena.Alien, memory);
        Assert.Null(memory.AggroTarget);
        Assert.Equal(arena.Tile(10, 10), arena.Soldier.TileLastSpottedForBlindShotBy[Hostile]);
        var mate = Extra(arena, 92, BattleFaction.Hostile, 3, 3);
        mate.TileLastSpottedForBlindShotBy[Hostile] = arena.Tile(3, 3);
        arena.Soldier.TurnsSinceSeenBy[Hostile] = 5;
        arena.Soldier.TileLastSpottedForBlindShotBy[Hostile] = -1;
        arena.Battle.BlindFire(arena.Alien, memory);
        Assert.Null(memory.AggroTarget);
    }

    [Fact]
    public void TheGrenadeThrowActionIsAThrowOfThePrimedGrenadeOnTheBeltAndNothingOtherwise()
    {
        var (arena, _, grenade) = Thrower();
        Assert.Null(arena.Battle.GrenadeThrowAction(arena.Alien, At(10, 10)));
        grenade.FuseEnabled = true;
        var action = arena.Battle.GrenadeThrowAction(arena.Alien, At(11, 12))!;
        Assert.Equal((BattleActionType.Throw, grenade, At(11, 12), arena.Alien), (action.Type, action.Weapon, action.Target, action.Actor));
        arena.Battle.RemoveItem(grenade);
        Assert.Null(arena.Battle.GrenadeThrowAction(arena.Alien, At(10, 10)));
    }

    [Fact]
    public void ATilesPrimedInventoryItemsAreTakenByAUnitWithAnInventoryAndNothingElseIs()
    {
        const string Costs = "- id: STR_GROUND\n    type: 2\n";
        // The alien's armor is a vehicle's, with no inventory: it takes nothing.
        var bare = Build(grenade: Grenade + "\nbigSprite: 1", more: rules => Replaced(rules, Costs, Costs + "    costs: {STR_BELT: 3}\n"));
        var untaken = Lying(bare, "GRENADE", primed: true);
        bare.Battle.TryToPickUpGrenade(bare.Alien, bare.Alien.RequiredPosition);
        Assert.Equal(BattleState.GroundSlot, untaken.Slot);

        var arena = Build(grenade: Grenade + "\nbigSprite: 1",
            more: rules => Replaced(Replaced(rules, Costs, Costs + "    costs: {STR_BELT: 3}\n"), "    size: 1\n    allowInv: false\n", "    size: 1\n    allowInv: true\n"));
        Lying(arena, "GRENADE", primed: false);
        var primed = Lying(arena, "GRENADE", primed: true);
        Assert.True(primed.BattleRule.IsInventoryItem);
        arena.Battle.TryToPickUpGrenade(arena.Alien, arena.Alien.RequiredPosition);
        Assert.Equal("STR_BELT", primed.Slot);
        Assert.Equal(arena.Alien.Id, primed.OwnerUnitId);
        Assert.Equal(57, arena.Alien.TimeUnits);
        Assert.Equal(1, arena.Battle.ItemsOnTile(arena.Alien.RequiredPosition).Count(static item => item.Slot == BattleState.GroundSlot));

        // The other tile's items are left, and so are a unit's with no time units for it.
        var far = Lying(arena, "GRENADE", primed: true, x: 20, y: 20);
        arena.Battle.TryToPickUpGrenade(arena.Alien, arena.Alien.RequiredPosition);
        Assert.Equal(BattleState.GroundSlot, far.Slot);
        var late = Lying(arena, "GRENADE", primed: true);
        arena.Alien.TimeUnits = 5;
        arena.Battle.TryToPickUpGrenade(arena.Alien, arena.Alien.RequiredPosition);
        Assert.Equal(BattleState.GroundSlot, late.Slot);
    }

    internal static BattleItem Lying(Arena arena, string type, bool primed, int x = 15, int y = 10)
    {
        var item = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), type);
        item.Slot = BattleState.GroundSlot;
        item.FuseEnabled = primed;
        arena.Battle.AddItem(item);
        arena.Battle.AddToTile(item, At(x, y));
        return item;
    }

}
