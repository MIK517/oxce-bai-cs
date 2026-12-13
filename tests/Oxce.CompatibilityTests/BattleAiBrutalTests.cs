using Oxce.Formats.Terrain;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleDamageTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleTestTerrain;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S22: the brutal AI's turn order and attacks in place (<c>brutalThink</c> up to its target-selection loop, <c>brutalValidTarget</c>, <c>brutalSelectSpottedUnitForSniper</c>,
/// <c>brutalExtendedFireModeChoice</c>, <c>brutalScoreFiringMode</c> with its no-sight form, <c>damagePotential</c>, <c>projectileMayHarmFriends</c>, <c>inRangeOfAnyFriend</c>,
/// <c>maxExtenderRangeWith</c>, <c>grenadeRiddingUrgency</c>, <c>closestPositionEnemyCouldReach</c> and <c>getNewTileIDToLookForEnemy</c>) on the flat arena of the damage tests: the soldier
/// at (10, 10), the alien at (15, 10) facing west with 60 time units and energy, nothing known.
/// </summary>
public sealed class BattleAiBrutalTests
{
    internal const string Shots = "tuAuto: 20\ntuSnap: 20\ntuAimed: 40\nconfAuto: {shots: 3}\nconfSnap: {shots: 1}\nconfAimed: {shots: 1}\naccuracyAuto: 100\naccuracySnap: 100\naccuracyAimed: 100";

    internal static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    private static int RecordCount()
    {
        var files = new Dictionary<string, byte[]>();
        Terrain(files);
        return files["TERRAIN/TESTSET.MCD"].Length / McdTerrainCodec.RecordSize;
    }

    /// <summary>A floor that is a start point (special type 1).</summary>
    internal static readonly int StartFloor = RecordCount();

    /// <summary>An object that stops sight and light (255) but costs nothing to walk or fly through (a missile can cross it, the unit's tile sight cannot).</summary>
    internal static readonly int Haze = StartFloor + 1;

    internal static void WithStartFloor(Dictionary<string, byte[]> files)
    {
        Terrain(files);
        files["TERRAIN/TESTSET.MCD"] = [.. files["TERRAIN/TESTSET.MCD"], .. Record((39, 4), (40, 4), (41, 4), (59, 1)), .. Record((31, 1), (51, 255))];
    }

    internal static Arena Build(string gun = Shots, string global = "", string alienExtra = "", string unitExtra = "", bool brutal = true, int cheat = 0, bool armed = true,
        string grenade = "", string clip = "power: 60", string soldierExtra = "", Func<string, string>? more = null, Action<Dictionary<string, byte[]>>? terrain = null)
    {
        var arena = Duel(gun: gun, grenade: grenade, clip: clip, soldierExtra: soldierExtra, global: global.Length == 0 ? "ai: {useDelayGrenade: 0, useDelayBlaster: 0}" : global, alienExtra: alienExtra, unitExtra: unitExtra, terrain: terrain ?? WithStartFloor,
            more: more);
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        arena.Battle.Options = new BattleOptions { AiCheatMode = cheat, Pathing = new BattlePathingOptions { BrutalAi = brutal } };
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, Strength = 200, Throwing = 100 };
        arena.Alien.TimeUnits = 60;
        arena.Alien.Energy = 60;
        ((List<BattleNode>)typeof(BattleMap).GetField("_nodes", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(arena.Map)!).Clear();
        arena.Alien.Ai = new BattleAiState(BattleFaction.Hostile, arena.Alien.TimeUnits);
        arena.Alien.Aggression = 1;
        arena.Battle.ResetVisibilityCache();
        // The damage types' draws are the lowest, so that a score is the same each time it is asked.
        arena.Battle.Random = new ScriptedDraws();
        // Nothing is seen or known: the first turn's sight spotted both sides.
        arena.Forget();
        foreach (var unit in arena.Battle.Units) Array.Fill(unit.TileLastSpottedBy, -1);
        foreach (var unit in arena.Battle.Units) Array.Fill(unit.TileLastSpottedForBlindShotBy, -1);
        if (armed) GunFor(arena.Battle, arena.Alien);
        return arena;
    }

    /// <summary>The unit's memory as a think leaves it: the gun in the alien's hand the attack's weapon, the soldier the target.</summary>
    internal static (ClassicAiMemory Memory, BattleItem Gun) Armed(Arena arena)
    {
        var memory = arena.Alien.Ai!.Classic ??= new ClassicAiMemory(arena.Alien);
        memory.Pathfinder = arena.Battle.AiPathfinder;
        var gun = arena.Battle.InventoryOf(arena.Alien).First(static item => item.Slot == "STR_RIGHT_HAND");
        memory.AttackAction.Weapon = gun;
        memory.AggroTarget = arena.Soldier;
        return (memory, gun);
    }

    /// <summary>The soldier is seen by the aliens' side this turn.</summary>
    internal static void See(Arena arena) => arena.Soldier.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 0;

    internal static BattleUnit Extra(Arena arena, int id, BattleFaction faction, int x, int y, int timeUnits = 60, int size = 1, string? armor = null)
    {
        var unit = new BattleUnit(id, faction, BattleController.Ai)
        {
            Stats = arena.Alien.Stats,
            ArmorId = armor ?? arena.Alien.ArmorId,
            ArmorSize = size,
            UnitType = arena.Alien.UnitType,
            Health = 100,
            MovementType = 0,
            TimeUnits = timeUnits,
            Energy = 60,
        };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, At(x, y));
        unit.SetDirection(6);
        Array.Fill(unit.TurnsSinceSpotted, (byte)255);
        return unit;
    }

    internal static BattleItem Belt(Arena arena, string type, bool primed = false)
    {
        var item = new BattleItem(arena.Battle.TakeItemId(), type) { OwnerUnitId = arena.Alien.Id, Slot = "STR_BELT", FuseEnabled = primed };
        arena.Battle.AddItem(item);
        return item;
    }

    private static float Score(Arena arena, ClassicAiMemory memory, BattleActionType type, BattleItem? weapon, bool line = true, BattleUnit? target = null, bool reaction = false) =>
        arena.Battle.BrutalScoreFiringMode(arena.Alien, memory, type, weapon, (target ?? arena.Soldier).RequiredPosition, target ?? arena.Soldier, line, reaction);

    // ---- brutalValidTarget ----

    [Fact]
    public void ATargetIsValidWhenItIsAnEnemyThatIsNotOutAndTheAiSeesItByTheModeItCheatsIn()
    {
        var arena = Build();
        var (battle, alien, soldier) = (arena.Battle, arena.Alien, arena.Soldier);
        // The soldier is nobody's known enemy yet: not valid in the default mode (0).
        Assert.False(battle.BrutalValidTarget(alien, soldier));
        See(arena);
        Assert.True(battle.BrutalValidTarget(alien, soldier));
        Assert.False(battle.BrutalValidTarget(alien, null));
        Assert.False(battle.BrutalValidTarget(alien, alien));
        Assert.False(battle.BrutalValidTarget(alien, Extra(arena, 90, BattleFaction.Hostile, 20, 20)));
        soldier.Status = BattleUnitStatus.Unconscious;
        Assert.False(battle.BrutalValidTarget(alien, soldier));
        soldier.Status = BattleUnitStatus.Standing;

        // Mode 2 and over: every enemy, seen or not.
        battle.Options = new BattleOptions { AiCheatMode = 2 };
        soldier.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 5;
        Assert.True(battle.BrutalValidTarget(alien, soldier));
        // Mode -1: only a unit the unit itself sees, even when its side sees it, but a move or a psi attack asks for the side's sight.
        battle.Options = new BattleOptions { AiCheatMode = -1 };
        See(arena);
        Assert.False(alien.HasVisibleUnit(soldier));
        Assert.False(battle.BrutalValidTarget(alien, soldier));
        Assert.True(battle.BrutalValidTarget(alien, soldier, moveMode: true));
        Assert.True(battle.BrutalValidTarget(alien, soldier, psiMode: true));
        alien.AddToVisibleUnits(soldier.Id);
        Assert.True(battle.BrutalValidTarget(alien, soldier));
        // The mode is the AI's of the aliens only: the soldier's own side takes the default whatever the option says.
        soldier.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 255;
        alien.TurnsSinceSeenBy[(int)BattleFaction.Player] = 255;
        battle.Options = new BattleOptions { AiCheatMode = 2 };
        Assert.False(battle.BrutalValidTarget(soldier, alien));
    }

    // ---- maxExtenderRangeWith, inRangeOfAnyFriend, projectileMayHarmFriends, grenadeRiddingUrgency ----

    [Fact]
    public void TheExtendedRangeIsTheMainHandWeaponsMaximumRangeOneForAMeleeWeaponAndNothingWithoutOne()
    {
        var arena = Build(gun: Shots + "\nmaxRange: 7");
        var (battle, alien) = (arena.Battle, arena.Alien);
        Assert.Equal(7, battle.MaxExtenderRangeWith(alien, 60));
        Assert.Equal(7, battle.MaxExtenderRangeWith(alien, 0));
        Assert.Equal(0, battle.MaxExtenderRangeWith(arena.Soldier, 60));
        battle.RemoveItem(battle.InventoryOf(alien).First());
        Assert.Equal(0, battle.MaxExtenderRangeWith(alien, 60));
    }

    [Fact]
    public void ASideMateInRangeOfAPositionIsOneWhoseWeaponReachesFartherThanItsDistanceAndWhoIsNotOut()
    {
        var arena = Build(gun: Shots + "\nmaxRange: 7");
        var (battle, alien) = (arena.Battle, arena.Alien);
        // The alien at (15, 10) reaches 7 tiles: (21, 10) is 6 away, (22, 10) exactly 7 (not greater).
        Assert.True(battle.InRangeOfAnyFriend(alien, At(21, 10)));
        Assert.False(battle.InRangeOfAnyFriend(alien, At(22, 10)));
        alien.Status = BattleUnitStatus.Unconscious;
        Assert.False(battle.InRangeOfAnyFriend(alien, At(16, 10)));
        alien.Status = BattleUnitStatus.Standing;
        // The soldier is not of its side and its weapon does not count.
        Assert.False(battle.InRangeOfAnyFriend(arena.Soldier, At(30, 30)));
    }

    [Fact]
    public void AProjectileMayHarmAFriendStandingOnTheLineButNotOneAtItsStartOrOffItOrOut()
    {
        var arena = Build();
        var (battle, alien) = (arena.Battle, arena.Alien);
        var line = At(10, 10);
        Assert.False(battle.ProjectileMayHarmFriends(alien, alien.RequiredPosition, line));
        var friend = Extra(arena, 90, BattleFaction.Hostile, 12, 10);
        Assert.True(battle.ProjectileMayHarmFriends(alien, alien.RequiredPosition, line));
        // Another side's unit is no friend; the start of the line is skipped; a unit that is out does not count.
        friend.Faction = BattleFaction.Player;
        Assert.False(battle.ProjectileMayHarmFriends(alien, alien.RequiredPosition, line));
        friend.Faction = BattleFaction.Hostile;
        Assert.False(battle.ProjectileMayHarmFriends(alien, friend.RequiredPosition, At(10, 10)));
        friend.Status = BattleUnitStatus.Unconscious;
        Assert.False(battle.ProjectileMayHarmFriends(alien, alien.RequiredPosition, line));
        friend.Status = BattleUnitStatus.Standing;
        // Off the line.
        arena.Battle.SetTile(friend, At(12, 14));
        Assert.False(battle.ProjectileMayHarmFriends(alien, alien.RequiredPosition, line));
    }

    [Fact]
    public void TheUrgencyToBeRidOfAGrenadeIsOneUnlessTheUnitHoldsAPrimedOneAndThenTheBlastOnItsOwnSideWeighs()
    {
        var arena = Build(grenade: "damageType: 2\npower: 60");
        var (memory, _) = Armed(arena);
        var battle = arena.Battle;
        See(arena);
        var grenade = Belt(arena, "GRENADE");
        memory.Grenade = true;
        Assert.Equal(1, battle.GrenadeRiddingUrgency(arena.Alien, memory));
        // A primed one: 1 less the blast's worth at the unit's own tile, counting only the targets it validly sees. Its own tile counts as a friend (-1 of the blast's share).
        grenade.FuseEnabled = true;
        var radius = 4;
        Assert.Equal(1 - battle.BrutalExplosiveEfficacy(arena.Alien.RequiredPosition, arena.Alien, radius, true, true), battle.GrenadeRiddingUrgency(arena.Alien, memory));
        Assert.True(battle.GrenadeRiddingUrgency(arena.Alien, memory) > 1);
        // Without the flag (the unit has no grenade in its memory), nothing.
        memory.Grenade = false;
        Assert.Equal(1, battle.GrenadeRiddingUrgency(arena.Alien, memory));
        Assert.Equal(1, battle.GrenadeRiddingUrgency(arena.Alien, null));
    }

    [Fact]
    public void ABlastsWorthForValidTargetsOnlyLeavesOutTheEnemiesTheAiDoesNotSee()
    {
        var arena = Build();
        var (battle, alien, soldier) = (arena.Battle, arena.Alien, arena.Soldier);
        var other = Extra(arena, 90, BattleFaction.Player, 11, 10);
        // Both enemies count, seen or not: the one on the tile of the blast and the one next to it at (4 - 1 / 2) / 4 of the blast.
        Assert.Equal(1 + 0.875f, battle.BrutalExplosiveEfficacy(soldier.RequiredPosition, alien, 4, false), 3);
        // Valid ones only: nobody is seen.
        Assert.Equal(0, battle.BrutalExplosiveEfficacy(soldier.RequiredPosition, alien, 4, false, true));
        See(arena);
        Assert.Equal(1, battle.BrutalExplosiveEfficacy(soldier.RequiredPosition, alien, 4, false, true));
        other.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 0;
        Assert.Equal(1 + 0.875f, battle.BrutalExplosiveEfficacy(soldier.RequiredPosition, alien, 4, false, true), 3);
    }

    // ---- brutalScoreFiringMode ----

    [Fact]
    public void AFiringModeScoresItsDamageAndAccuracyTimesTheShotsTheUnitsTimeUnitsPayFor()
    {
        var arena = Build();
        var (memory, gun) = Armed(arena);
        var snap = Score(arena, memory, BattleActionType.SnapShot, gun);
        var auto = Score(arena, memory, BattleActionType.AutoShot, gun);
        var aimed = Score(arena, memory, BattleActionType.AimedShot, gun);
        Assert.True(snap > 0);
        // Auto is three shots at the snap shot's cost and accuracy; aimed one shot at twice the cost.
        Assert.Equal(snap * 3, auto, 3);
        Assert.Equal(snap / 2, aimed, 3);
        // No type or no weapon: nothing; a mode the weapon has no cost for does not exist.
        Assert.Equal(0, Score(arena, memory, BattleActionType.None, gun));
        Assert.Equal(0, Score(arena, memory, BattleActionType.SnapShot, null));
        Assert.Equal(0, Score(arena, memory, BattleActionType.Hit, gun));
        // Fewer time units than one use of the mode: less than one shot.
        arena.Alien.TimeUnits = 11;
        Assert.Equal(0, Score(arena, memory, BattleActionType.SnapShot, gun));
        // Two uses of it where the 60 time units paid for five.
        arena.Alien.TimeUnits = 24;
        Assert.Equal(snap * 2 / 5, Score(arena, memory, BattleActionType.SnapShot, gun), 3);
    }

    [Fact]
    public void AnOutOfRangeTargetScoresNothingExceptForABlindShotAtTheTileItWasLastSeenAt()
    {
        var arena = Build(gun: Shots + "\nmaxRange: 3");
        var (memory, gun) = Armed(arena);
        // The soldier is 5 tiles away: out of the 3 tiles' range, so the accuracy is none.
        Assert.Equal(0, Score(arena, memory, BattleActionType.SnapShot, gun));
        // A blind shot goes by the tile the soldier was last spotted at for a blind shot (2 tiles away): in range. The soldier stands where it was last seen.
        arena.Soldier.TileLastSpottedForBlindShotBy[(int)BattleFaction.Hostile] = arena.Tile(13, 10);
        arena.Soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        Assert.True(Score(arena, memory, BattleActionType.SnapShot, gun, line: false) > 0);
        // Where it was last seen for a blind shot cannot be told: the blind tile is read as outside the map, so out of range.
        arena.Soldier.TileLastSpottedForBlindShotBy[(int)BattleFaction.Hostile] = -1;
        Assert.Equal(0, Score(arena, memory, BattleActionType.SnapShot, gun, line: false));
    }

    [Fact]
    public void ABlindShotNeedsAClearSightToTheReferencesUnsetTileAndAQuickLineOfFireToWhereTheTargetWasLastSeen()
    {
        var arena = Build();
        var (memory, gun) = Armed(arena);
        arena.Soldier.TileLastSpottedForBlindShotBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        arena.Soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        Assert.True(Score(arena, memory, BattleActionType.SnapShot, gun, line: false) > 0);
        // A wall right on the line to the soldier stops the quick line of fire.
        arena.Put(12, 10, 0, BattleTilePart.ObjectPart, SolidWall);
        Assert.Equal(0, Score(arena, memory, BattleActionType.SnapShot, gun, line: false));
        arena.Clear(12, 10, 0, BattleTilePart.ObjectPart);
        Assert.True(Score(arena, memory, BattleActionType.SnapShot, gun, line: false) > 0);
        // The reference's clear sight goes to the position it never set, the tile (0, 0, 0): a wall on the line from the unit to it stops the shot though the soldier is in plain view.
        arena.Put(8, 5, 0, BattleTilePart.ObjectPart, SolidWall);
        Assert.False(arena.Battle.ClearSight(arena.Alien, arena.Alien.RequiredPosition, At(0, 0)));
        Assert.Equal(0, Score(arena, memory, BattleActionType.SnapShot, gun, line: false));
        // With the line of fire checked the soldier is plainly there.
        Assert.True(Score(arena, memory, BattleActionType.SnapShot, gun, line: true) > 0);
        // A wall on the shot's own line stops that one.
        arena.Put(12, 10, 0, BattleTilePart.ObjectPart, SolidWall);
        Assert.Equal(0, Score(arena, memory, BattleActionType.SnapShot, gun, line: true));
    }

    [Fact]
    public void AReactionScoreCountsAtLeastOnePointOfDamageButAnAiScoreDoesNot()
    {
        // A clip that does nothing past the soldier's armor: the AI would not shoot, a reaction is still worth a point.
        var arena = Build(clip: "power: 1", soldierExtra: "    frontArmor: 100\n    sideArmor: 100\n    rearArmor: 100\n    underArmor: 100\n");
        var (memory, gun) = Armed(arena);
        Assert.Equal(0, Score(arena, memory, BattleActionType.SnapShot, gun));
        Assert.True(Score(arena, memory, BattleActionType.SnapShot, gun, reaction: true) > 0);
        Assert.Equal(arena.Battle.ReactionScore(new BattleAimAction(arena.Alien, BattleActionType.SnapShot, gun, arena.Soldier.RequiredPosition), arena.Soldier),
            Score(arena, memory, BattleActionType.SnapShot, gun, reaction: true));
    }

    [Fact]
    public void AThrowScoresOnlyTheGrenadeFromTheBeltTheUnitHoldsAtATargetNotInADangerZoneAndNotABlindOneAtAnUnknownTile()
    {
        var arena = Build(grenade: "damageType: 2\ncostThrow: {time: 25}\npower: 60");
        var (memory, gun) = Armed(arena);
        See(arena);
        var grenade = Belt(arena, "GRENADE");
        var battle = arena.Battle;
        // The module does not know of the grenade: nothing.
        memory.Grenade = false;
        Assert.Equal(0, Score(arena, memory, BattleActionType.Throw, grenade));
        memory.Grenade = true;
        // A throw costs 25 percent, and four time units and the priming for a grenade that is not primed: the shots are the time units over the whole.
        var cost = arena.Alien.ActionCost(grenade.BattleRule.ActionCosts, BattleActionType.Throw).Time + 4 + arena.Alien.ActionCost(grenade.BattleRule.ActionCosts, BattleActionType.Prime).Time;
        Assert.True(cost > 4);
        var score = Score(arena, memory, BattleActionType.Throw, grenade);
        Assert.True(score > 0);
        // A throw of another item is nothing (the gun is not the grenade from the belt).
        Assert.Equal(0, Score(arena, memory, BattleActionType.Throw, gun));
        // The target stands in a danger zone this turn: nothing.
        battle.SetDangerZone(arena.Soldier.RequiredPosition, 3, arena.Alien);
        Assert.Equal(0, Score(arena, memory, BattleActionType.Throw, grenade));
        for (var x = 0; x < 30; x++)
            for (var y = 0; y < 30; y++) arena.Map.SetDangerous(arena.Tile(x, y), false);
        Assert.True(Score(arena, memory, BattleActionType.Throw, grenade) > 0);
        // A throw the time units do not pay for.
        arena.Alien.TimeUnits = cost - 1;
        Assert.Equal(0, Score(arena, memory, BattleActionType.Throw, grenade));
        arena.Alien.TimeUnits = 60;
        // Blind: at the tile the target was last spotted at for a blind shot; none known is nothing (the reference faults).
        Assert.Equal(0, Score(arena, memory, BattleActionType.Throw, grenade, line: false));
        arena.Soldier.TileLastSpottedForBlindShotBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        Assert.True(Score(arena, memory, BattleActionType.Throw, grenade, line: false) > 0);
    }

    // ---- brutalExtendedFireModeChoice and brutalSelectSpottedUnitForSniper ----

    private static (BattleActionCost Auto, BattleActionCost Snap, BattleActionCost Aimed, BattleActionCost Throw, BattleActionCost Hit) Costs(Arena arena, BattleItem? weapon,
        BattleItem? grenade = null)
    {
        BattleActionCost Of(BattleActionType type, BattleItem? item) => BattleActionCost.For(arena.Rules, type, arena.Alien, item);
        return (Of(BattleActionType.AutoShot, weapon), Of(BattleActionType.SnapShot, weapon), Of(BattleActionType.AimedShot, weapon), Of(BattleActionType.Throw, grenade),
            Of(BattleActionType.Hit, weapon));
    }

    [Fact]
    public void TheFireModeChoiceTakesTheModeOfTheBestScoreAboveThePreviousOneAndReturnsThatScore()
    {
        var arena = Build();
        var (memory, gun) = Armed(arena);
        var (auto, snap, aimed, thrown, hit) = Costs(arena, gun);
        memory.AttackAction.Type = BattleActionType.Rethink;
        memory.AttackAction.Target = arena.Soldier.RequiredPosition;
        var best = arena.Battle.BrutalExtendedFireModeChoice(arena.Alien, memory, auto, snap, aimed, thrown, hit, true, 0);
        Assert.Equal(BattleActionType.AutoShot, memory.AttackAction.Type);
        Assert.Equal(Score(arena, memory, BattleActionType.AutoShot, gun), best, 3);
        Assert.Same(gun, memory.AttackAction.Weapon);
        // A previous score that nothing beats keeps the action as it was and gives the score back.
        memory.AttackAction.Type = BattleActionType.Rethink;
        Assert.Equal(best + 1, arena.Battle.BrutalExtendedFireModeChoice(arena.Alien, memory, auto, snap, aimed, thrown, hit, true, best + 1));
        Assert.Equal(BattleActionType.Rethink, memory.AttackAction.Type);
        // The modes the unit cannot pay for are not tried: with time units for the snap shot alone it is the snap shot.
        arena.Alien.TimeUnits = 12;
        auto.ClearTimeUnits();
        auto.Time = 20;
        aimed.Time = 40;
        var onlySnap = arena.Battle.BrutalExtendedFireModeChoice(arena.Alien, memory, auto, snap, aimed, thrown, hit, true, 0);
        Assert.Equal(BattleActionType.SnapShot, memory.AttackAction.Type);
        Assert.Equal(Score(arena, memory, BattleActionType.SnapShot, gun), onlySnap);
    }

    [Fact]
    public void ASniperSelectionPicksTheValidTargetAndWeaponOfTheBestScoreAndFailsWithNoneInReach()
    {
        var arena = Build();
        var (memory, gun) = Armed(arena);
        var battle = arena.Battle;
        // Nobody is valid yet: a rethink with the main hand weapon, no target.
        Assert.False(battle.BrutalSelectSpottedUnitForSniper(arena.Alien, memory));
        Assert.Equal(BattleActionType.Rethink, memory.AttackAction.Type);
        Assert.Null(memory.AggroTarget);
        Assert.Same(gun, memory.AttackAction.Weapon);
        See(arena);
        Assert.True(battle.BrutalSelectSpottedUnitForSniper(arena.Alien, memory));
        Assert.Same(arena.Soldier, memory.AggroTarget);
        Assert.Equal(BattleActionType.AutoShot, memory.AttackAction.Type);
        Assert.Equal(arena.Soldier.RequiredPosition, memory.AttackAction.Target);
        Assert.Same(gun, memory.AttackAction.Weapon);
        // A second target further away scores lower and does not replace the soldier.
        var far = Extra(arena, 90, BattleFaction.Player, 3, 10);
        far.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 0;
        Assert.True(battle.BrutalSelectSpottedUnitForSniper(arena.Alien, memory));
        Assert.Same(arena.Soldier, memory.AggroTarget);
        // A wall between the unit and every target leaves no score: the attack is a rethink again.
        for (var y = 0; y < 30; y++) arena.Put(12, y, 0, BattleTilePart.ObjectPart, SolidWall);
        Assert.False(battle.BrutalSelectSpottedUnitForSniper(arena.Alien, memory));
        Assert.Null(memory.AggroTarget);
        Assert.Equal(BattleActionType.Rethink, memory.AttackAction.Type);
    }

    [Fact]
    public void ASniperSelectionAddsTheWayOutOfSightToEveryCostAndKeepsTheThrowsCostAcrossTheIterations()
    {
        var arena = Build();
        var (memory, gun) = Armed(arena);
        See(arena);
        var battle = arena.Battle;
        // 12 time units pay a snap shot or an auto shot; 5 more spent on the way out of sight leave 7: none.
        arena.Alien.TimeUnits = 12;
        Assert.True(battle.BrutalSelectSpottedUnitForSniper(arena.Alien, memory));
        memory.TimeUnitsToBreakLineOfSight = 5;
        memory.EnergyToBreakLineOfSight = 0;
        Assert.False(battle.BrutalSelectSpottedUnitForSniper(arena.Alien, memory));
        // The grenade's cost grows with every weapon the loop tries (the reference never resets it).
        memory.TimeUnitsToBreakLineOfSight = -1;
        arena.Alien.TimeUnits = 60;
        var grenade = Belt(arena, "GRENADE");
        memory.Grenade = true;
        var weapons = 2;
        memory.TimeUnitsToBreakLineOfSight = 3;
        battle.BrutalSelectSpottedUnitForSniper(arena.Alien, memory);
        var once = BattleActionCost.For(arena.Rules, BattleActionType.Throw, arena.Alien, grenade).Time + 4 + arena.Alien.ActionCost(grenade.BattleRule.ActionCosts, BattleActionType.Prime).Time;
        Assert.Equal(once + 3 * weapons, memory.CostThrow.Time);
    }

    // ---- damagePotential ----

    [Fact]
    public void ADamagePotentialIsTheBestOfTheWeaponsModesCappedAtTheTargetsHealthWithATenthOfTheOverkill()
    {
        var arena = Build();
        var (memory, gun) = Armed(arena);
        var soldier = arena.Soldier;
        var battle = arena.Battle;
        var potential = battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, soldier, 60, 60);
        Assert.True(potential > 0);
        // A target with one health left dies to the first use: the damage is its health and a tenth of the overkill plus the damage of the uses left over.
        soldier.Health = 1;
        var weak = battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, soldier, 60, 60);
        Assert.True(weak > 1 && weak < potential * 10);
        // No time units: no action, no damage; no energy: the same where the mode costs any.
        Assert.Equal(0, battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, soldier, 0, 60));
        Assert.Equal(0, battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, soldier, 11, 60));
        // From farther away the accuracy is the same here but a position out of the weapon's range scores none.
        var ranged = Build(gun: Shots + "\nmaxRange: 3");
        var (rangedMemory, _) = Armed(ranged);
        Assert.Equal(0, ranged.Battle.DamagePotential(ranged.Alien, rangedMemory, ranged.Alien.RequiredPosition, ranged.Soldier, 60, 60));
        Assert.True(ranged.Battle.DamagePotential(ranged.Alien, rangedMemory, At(12, 10), ranged.Soldier, 60, 60) > 0);
    }

    [Fact]
    public void ADamagePotentialCountsAThrowOfOneUseAtTheGrenadesCostAndOnlyWhileTheUnitHoldsOne()
    {
        var arena = Build(gun: "tuSnap: 20\naccuracySnap: 100\nconfSnap: {shots: 1}", grenade: "damageType: 2\ncostThrow: {time: 25}\npower: 100");
        var (memory, _) = Armed(arena);
        var battle = arena.Battle;
        var withoutGrenade = battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, arena.Soldier, 60, 60);
        Belt(arena, "GRENADE");
        // The module does not know of the grenade yet.
        Assert.Equal(withoutGrenade, battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, arena.Soldier, 60, 60));
        memory.Grenade = true;
        var withGrenade = battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, arena.Soldier, 60, 60);
        Assert.True(withGrenade >= withoutGrenade);
        // A target in a danger zone is not thrown at.
        battle.SetDangerZone(arena.Soldier.RequiredPosition, 3, arena.Alien);
        Assert.Equal(withoutGrenade, battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, arena.Soldier, 60, 60));
    }

    // ---- closestPositionEnemyCouldReach and getNewTileIDToLookForEnemy ----

    [Fact]
    public void TheClosestPositionAnEnemyCouldReachIsTheFirstOnItsPathBackThatIsAnEnemyTurnCheaperThanItsOwnTile()
    {
        var arena = Build();
        var (memory, _) = Armed(arena);
        var (battle, alien, soldier) = (arena.Battle, arena.Alien, arena.Soldier);
        memory.AllPathFindingNodes = battle.AiPathfinder.FindReachableNodes(alien, new BattleActionCost(), true).Nodes;
        // Not known: the unit's own tile.
        Assert.Equal(alien.RequiredPosition, battle.ClosestPositionEnemyCouldReach(alien, memory, soldier));
        soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        // The path to (10, 10) costs 20 (4 a tile); an enemy with 8 time units reaches 8: the first tile back that costs less than 20 - 8 = 12 is the one that costs 8, (13, 10).
        soldier.Stats = soldier.Stats with { TimeUnits = 8 };
        Assert.Equal(At(13, 10), battle.ClosestPositionEnemyCouldReach(alien, memory, soldier));
        // An enemy with more time units than the way costs finds nothing cheaper than itself: the unit's own tile.
        soldier.Stats = soldier.Stats with { TimeUnits = 60 };
        Assert.Equal(alien.RequiredPosition, battle.ClosestPositionEnemyCouldReach(alien, memory, soldier));
        // A unit that cheats knows where the enemy is.
        soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = -1;
        soldier.Stats = soldier.Stats with { TimeUnits = 8 };
        battle.Options = new BattleOptions { AiCheatMode = 1 };
        Assert.Equal(At(13, 10), battle.ClosestPositionEnemyCouldReach(alien, memory, soldier));
        // A position with no node (outside the nodes the unit can reach) leaves the unit's own tile.
        memory.AllPathFindingNodes = battle.AiPathfinder.FindReachableNodes(alien, new BattleActionCost(), false).Nodes.Take(1).ToList();
        Assert.Equal(alien.RequiredPosition, battle.ClosestPositionEnemyCouldReach(alien, memory, soldier));
    }

    [Fact]
    public void ANewTileToLookForAnEnemyIsTheCheapestOneItCouldHaveWalkedToThatNobodyLookedAtThisTurn()
    {
        var arena = Build();
        var (battle, alien, soldier) = (arena.Battle, arena.Alien, arena.Soldier);
        battle.Turn = 3;
        soldier.Stats = soldier.Stats with { TimeUnits = 40 };
        // Seen one turn ago: it could have walked up to 40 time units away. Nothing was looked at this turn but the soldier's own tile (which counts), and what was looked at at turn 1
        // costs one soldier's turn more: a neighbour at 4 time units wins over the tile it was seen at.
        soldier.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 1;
        arena.Map.SetLastExplored(arena.Tile(10, 10), BattleFaction.Hostile, 3);
        var tile = battle.NewTileIdToLookForEnemy(alien, At(10, 10), soldier);
        Assert.NotEqual(arena.Tile(10, 10), tile);
        Assert.Equal(1, Math.Max(Math.Abs(arena.Map.PositionOf(tile).X - 10), Math.Abs(arena.Map.PositionOf(tile).Y - 10)));
        // The tile it was seen at is the first choice when nothing else is cheaper: every other tile was looked at this turn.
        for (var tileIndex = 0; tileIndex < arena.Map.TileCount; tileIndex++) arena.Map.SetLastExplored(tileIndex, BattleFaction.Hostile, 3);
        Assert.Equal(arena.Tile(10, 10), battle.NewTileIdToLookForEnemy(alien, At(10, 10), soldier));
        // And with the soldier gone from that tile (another unit there) nothing is left at all.
        arena.Battle.SetTile(soldier, At(20, 20));
        Assert.Equal(-1, battle.NewTileIdToLookForEnemy(alien, At(10, 10), soldier));
        // A tile that costs more than the turns since the enemy was seen allow is out: not seen for 0 turns, nothing but the start tile.
        for (var tileIndex = 0; tileIndex < arena.Map.TileCount; tileIndex++) arena.Map.SetLastExplored(tileIndex, BattleFaction.Hostile, 1);
        soldier.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 0;
        Assert.Equal(arena.Tile(10, 10), battle.NewTileIdToLookForEnemy(alien, At(10, 10), soldier));
    }

    // ---- brutalThink's turn order ----

    internal static BrutalThinkScan? Open(Arena arena, out BattleAiAction action, out bool waits, BattleUnit? unit = null)
    {
        unit ??= arena.Alien;
        action = new BattleAiAction(unit, 3);
        waits = arena.Battle.BrutalThinkOpening(unit, action, out var scan);
        return scan;
    }

    private static void BoxIn(Arena arena, int x, int y)
    {
        for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
                if (dx != 0 || dy != 0) arena.Put(x + dx, y + dy, 0, BattleTilePart.ObjectPart, SolidWall);
    }

    [Fact]
    public void AUnitThatReachesFewerTilesWaitsForATeamMateWhoReachesMoreWhenItRunsOutOfNothing()
    {
        var arena = Build();
        // The alien is walled in; the mate has the open ground. With time units to spare neither runs out: the mate with more tiles goes first.
        BoxIn(arena, 15, 10);
        arena.Alien.TimeUnits = arena.Alien.Energy = 1000;
        var mate = Extra(arena, 90, BattleFaction.Hostile, 20, 10, 1000);
        mate.Energy = 1000;
        var scan = Open(arena, out var action, out var waits);
        Assert.True(waits);
        Assert.Null(scan);
        Assert.Equal(BattleActionType.Wait, action.Type);
        Assert.Equal(2, action.Number);
        Assert.Same(mate, arena.Battle.NextUnitToSelect);
        // A mate that cannot be reselected, that is out, or that is not AI controlled is not waited for.
        foreach (var skip in new Action[] { () => mate.DontReselect = true, () => mate.Status = BattleUnitStatus.Unconscious })
        {
            arena.Battle.NextUnitToSelect = null;
            skip();
            Open(arena, out action, out waits);
            Assert.False(waits);
            Assert.Null(arena.Battle.NextUnitToSelect);
            mate.DontReselect = false;
            mate.Status = BattleUnitStatus.Standing;
        }
        // A mate that reaches no more tiles than the unit does not make it wait either.
        arena.Battle.SetTile(mate, At(25, 10));
        BoxIn(arena, 25, 10);
        Open(arena, out _, out waits);
        Assert.False(waits);
    }

    [Fact]
    public void OnAHumanPlayedSideTheBrutalAiNeitherWaitsForNorReactivatesAUnitAPlayerControls()
    {
        // The reference tests isAIControlled (a unit of another side always is) and has no human-played alien side; here the AI's run for such a side (S25, ADR 0042) skips a unit a slot controls.
        var arena = Build();
        BoxIn(arena, 15, 10);
        arena.Alien.TimeUnits = arena.Alien.Energy = 1000;
        var mate = Extra(arena, 90, BattleFaction.Hostile, 20, 10, 1000);
        mate.Energy = 1000;
        mate.Controller = BattleController.Human(1);
        // The AI plays the side whole: the walled-in alien waits for the mate that reaches more tiles (the wait of the previous test).
        Open(arena, out _, out var waits);
        Assert.True(waits);
        Assert.Same(mate, arena.Battle.NextUnitToSelect);
        // Only for the AI's own units: the same alien does not wait for a unit its player plays, and nobody is picked to select next.
        arena.Battle.NextUnitToSelect = null;
        arena.Battle.AiUnitsOnly = true;
        Open(arena, out var action, out waits);
        Assert.False(waits);
        Assert.NotEqual(BattleActionType.Wait, action.Type);
        Assert.Null(arena.Battle.NextUnitToSelect);
        // A brutal unit that has ended its turn is thought for again when a team mate sees a new unit (checkForReactivation) unless a player plays it.
        arena.Battle.AiUnitsOnly = false;
        var idle = Extra(arena, 91, BattleFaction.Hostile, 20, 12);
        idle.Controller = BattleController.Human(1);
        Assert.True(arena.Battle.UsesBrutalAi(idle));
        idle.Ai = new BattleAiState(BattleFaction.Hostile, idle.TimeUnits);
        idle.Ai.WantToEndTurn = true;
        idle.DontReselect = true;
        arena.Battle.AiUnitsOnly = true;
        arena.Battle.ReactivateBrutalAllies(arena.Alien);
        Assert.True(idle.Ai.WantToEndTurn);
        Assert.True(idle.DontReselect);
        arena.Battle.AiUnitsOnly = false;
        arena.Battle.ReactivateBrutalAllies(arena.Alien);
        Assert.False(idle.Ai.WantToEndTurn);
        Assert.False(idle.DontReselect);
    }

    [Fact]
    public void WhenBothRunOutOfTimeUnitsTheUnitFurtherFromTheArmedEnemiesWaits()
    {
        var arena = Build();
        See(arena);
        // The soldier was last seen at (10, 10). The alien at (15, 10) is 5 away; the mate at (11, 10) is 1 away and has few time units too: the alien waits for it.
        arena.Alien.TimeUnits = 20;
        arena.Soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        var mate = Extra(arena, 90, BattleFaction.Hostile, 11, 10, 20);
        // Only an enemy that holds a weapon counts for the distances: the soldier has none, so both are at 0 and nobody waits.
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        foreach (var special in arena.Battle.Items.Where(item => item.IsSpecialWeapon && item.OwnerUnitId == arena.Soldier.Id).ToList()) arena.Battle.RemoveItem(special);
        Open(arena, out _, out var waits);
        Assert.False(waits);
        GunFor(arena.Battle, arena.Soldier);
        var scan = Open(arena, out var action, out waits);
        Assert.True(waits);
        Assert.Null(scan);
        Assert.Equal(BattleActionType.Wait, action.Type);
        Assert.Same(mate, arena.Battle.NextUnitToSelect);
        // When the mate is the one further away the alien goes on.
        arena.Battle.SetTile(mate, At(25, 10));
        Assert.NotNull(Open(arena, out _, out waits));
        Assert.False(waits);
        // A mate that does not run out of time units leaves the decision to the reach (the alien does run out): nothing to compare.
        arena.Battle.SetTile(mate, At(11, 10));
        mate.TimeUnits = mate.Energy = 5000;
        Assert.NotNull(Open(arena, out _, out waits));
        Assert.False(waits);
        // A mate that sees an enemy counts as at distance 0: the alien waits for it when it is further than that.
        mate.TimeUnits = 20;
        mate.Energy = 60;
        arena.Battle.SetTile(mate, At(25, 10));
        mate.AddToVisibleUnits(arena.Soldier.Id);
        Open(arena, out _, out waits);
        Assert.True(waits);
    }

    [Fact]
    public void AUnitInADoorwayNeverWaitsAndOneWithAMateInADoorwayAlwaysDoes()
    {
        var arena = Build();
        BoxIn(arena, 15, 10);
        arena.Alien.TimeUnits = arena.Alien.Energy = 1000;
        var mate = Extra(arena, 90, BattleFaction.Hostile, 20, 10, 1000);
        mate.Energy = 1000;
        // In a doorway the alien does not wait for a mate with the whole map.
        arena.Put(15, 10, 0, BattleTilePart.NorthWall, SwingDoor);
        Assert.NotNull(Open(arena, out _, out var waits));
        Assert.False(waits);
        arena.Clear(15, 10, 0, BattleTilePart.NorthWall);
        Assert.True(Open(arena, out _, out waits) is null && waits);
        // A mate in a doorway moves first though the alien reaches more: the alien is not walled in here.
        arena.Clear(15, 10, 0, BattleTilePart.NorthWall);
        for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
                if (dx != 0 || dy != 0) arena.Clear(15 + dx, 10 + dy, 0, BattleTilePart.ObjectPart);
        arena.Put(20, 10, 0, BattleTilePart.NorthWall, SwingDoor);
        var scan = Open(arena, out var action, out waits);
        Assert.True(waits);
        Assert.Null(scan);
        Assert.Equal(BattleActionType.Wait, action.Type);
        Assert.Same(mate, arena.Battle.NextUnitToSelect);
        // Both in doorways: nobody waits.
        arena.Put(15, 10, 0, BattleTilePart.NorthWall, SwingDoor);
        Open(arena, out _, out waits);
        Assert.False(waits);
    }

    // ---- brutalThink's picture of the enemies ----

    [Fact]
    public void TheScanFindsTheEnemyToWalkToWithTheCostOfTheWayAndWhatItAndItsFriendsCouldReach()
    {
        var arena = Build();
        See(arena);
        var (battle, alien, soldier) = (arena.Battle, arena.Alien, arena.Soldier);
        soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        var mateA = Extra(arena, 90, BattleFaction.Hostile, 20, 10);
        var mateB = Extra(arena, 91, BattleFaction.Hostile, 20, 11);
        var scan = Open(arena, out var action, out var waits)!;
        Assert.False(waits);
        Assert.Equal(BattleActionType.Rethink, action.Type);
        Assert.Same(soldier, scan.UnitToWalkTo);
        // Five tiles of 4 time units.
        Assert.Equal(20, scan.ShortestWalkingPath);
        Assert.True(scan.EnemyFarAwayFromStart);
        Assert.False(scan.Immobile);
        Assert.True(scan.DamagePotentialFromCurrentPosition > 0);
        // The enemy reaches its own tile with all its time units; each reach counts the unit's own full turn.
        Assert.Equal(battle.MaxTimeUnitsOf(soldier), scan.EnemyReachable[At(10, 10)]);
        Assert.Equal(battle.MaxTimeUnitsOf(soldier) - 4, scan.EnemyReachable[At(11, 10)]);
        // The mates' reach is summed, and the best of them kept.
        var maxMate = battle.MaxTimeUnitsOf(mateA);
        Assert.Equal(maxMate + maxMate - 4, scan.FriendReachable[At(20, 10)]);
        Assert.Equal(maxMate, scan.BestFriendReachable[At(20, 10)]);
        Assert.Equal(maxMate - 4, scan.BestFriendReachable[At(19, 10)]);
        // The second mate is one diagonal step (6) from that tile.
        Assert.Equal(maxMate - 4 + maxMate - 6, scan.FriendReachable[At(19, 10)]);
        Assert.Equal(arena.Tile(20, 11), arena.Map.TileIndex(mateB.RequiredPosition));
        // The soldier has more time units than the way costs: nowhere on the way is cheaper than that, so the unit's own tile is the nearest it could reach, 5 tiles from the soldier.
        Assert.Equal(alien.RequiredPosition, scan.FurthestPositionEnemyCanReach);
        Assert.Equal(0, scan.ClosestDistanceOfFurthestPosition);
        Assert.Equal(5, scan.TargetDistanceToFurthestReach);
    }

    [Fact]
    public void AnEnemyThatNobodyKnowsTheWhereaboutsOfIsPutOnTheNearestFreeStartPointOrSkipped()
    {
        var arena = Build();
        var (battle, alien, soldier) = (arena.Battle, arena.Alien, arena.Soldier);
        arena.Put(13, 10, 0, BattleTilePart.Floor, StartFloor);
        // The soldier is on no list: the alien's side puts it on the nearest start point it can walk to where nobody was last seen.
        Assert.Equal(-1, soldier.TileLastSpottedBy[(int)BattleFaction.Hostile]);
        var scan = Open(arena, out _, out _)!;
        Assert.Equal(arena.Tile(13, 10), soldier.TileLastSpottedBy[(int)BattleFaction.Hostile]);
        Assert.Same(soldier, scan.UnitToWalkTo);
        // Two tiles of 4 time units, and the 255 turns since the soldier was seen (never) of the alien's 60 time units each.
        Assert.Equal(8 + 255 * 60, scan.ShortestWalkingPath);
        // Without any start point (here the only one is taken by the soldier's own side's last sighting) the enemy is left out.
        soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = -1;
        arena.Clear(13, 10, 0, BattleTilePart.Floor);
        arena.Put(13, 10, 0, BattleTilePart.Floor, Floor);
        scan = Open(arena, out _, out _)!;
        Assert.Equal(-1, soldier.TileLastSpottedBy[(int)BattleFaction.Hostile]);
        Assert.Null(scan.UnitToWalkTo);
        Assert.Equal(int.MaxValue, scan.ShortestWalkingPath);
        Assert.Equal(0, scan.DamagePotentialFromCurrentPosition);
        Assert.Empty(scan.EnemyReachable);
        // An AI that cheats needs no such guess: it goes where the soldier is, and the list stays unset.
        battle.Options = new BattleOptions { AiCheatMode = 1 };
        scan = Open(arena, out _, out _)!;
        Assert.Equal(-1, soldier.TileLastSpottedBy[(int)BattleFaction.Hostile]);
        Assert.Same(soldier, scan.UnitToWalkTo);
        Assert.Equal(20, scan.ShortestWalkingPath);
        Assert.NotNull(alien);
    }

    [Fact]
    public void AnEnemyNotWhereItWasLastSeenIsLookedForAtANewTileAndOneWithNoTileLeftIsSkipped()
    {
        var arena = Build();
        var (battle, soldier) = (arena.Battle, arena.Soldier);
        battle.Turn = 3;
        soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        soldier.TileLastSpottedForBlindShotBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        soldier.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 2;
        // The tile was looked at this turn and is clear of smoke: the soldier is not there.
        arena.Map.SetLastExplored(arena.Tile(10, 10), BattleFaction.Hostile, 3);
        // ... and the soldier stands elsewhere, further than its 8 time units a turn take it in two turns, so that its own tile does not count.
        soldier.Stats = soldier.Stats with { TimeUnits = 8 };
        arena.Battle.SetTile(soldier, At(10, 20));
        var scan = Open(arena, out _, out _)!;
        var moved = soldier.TileLastSpottedBy[(int)BattleFaction.Hostile];
        Assert.NotEqual(arena.Tile(10, 10), moved);
        Assert.InRange(moved, 0, arena.Map.TileCount - 1);
        Assert.Equal(-1, soldier.TileLastSpottedForBlindShotBy[(int)BattleFaction.Hostile]);
        Assert.Same(soldier, scan.UnitToWalkTo);
        // Not looked at this turn: the soldier may still be there.
        arena.Map.SetLastExplored(arena.Tile(10, 10), BattleFaction.Hostile, 2);
        soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        Open(arena, out _, out _);
        Assert.Equal(arena.Tile(10, 10), soldier.TileLastSpottedBy[(int)BattleFaction.Hostile]);
        // Thick smoke on a tile looked at this turn (the unit's side sees through no more than a tile or so of it): the soldier may be hiding in it.
        arena.Map.SetLastExplored(arena.Tile(10, 10), BattleFaction.Hostile, 3);
        arena.Map.SetSmoke(arena.Tile(10, 10), 200);
        Open(arena, out _, out _);
        Assert.Equal(arena.Tile(10, 10), soldier.TileLastSpottedBy[(int)BattleFaction.Hostile]);
        // Everything looked at this turn and nothing to walk to: the target has no place and is skipped, its last tile cleared.
        arena.Map.SetSmoke(arena.Tile(10, 10), 0);
        for (var tileIndex = 0; tileIndex < arena.Map.TileCount; tileIndex++) arena.Map.SetLastExplored(tileIndex, BattleFaction.Hostile, 3);
        scan = Open(arena, out _, out _)!;
        Assert.Equal(-1, soldier.TileLastSpottedBy[(int)BattleFaction.Hostile]);
        Assert.Null(scan.UnitToWalkTo);
    }

    [Fact]
    public void TheScanNotesATurretAnEnemyThatSeesTheUnitAnImmobileEnemyAndAPanickedOnesMissingReach()
    {
        var arena = Build();
        See(arena);
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        var memory = alien.Ai!.Classic ??= new ClassicAiMemory(alien);
        // A unit with no energy is a turret: it skips the walking and may check its attack.
        alien.Energy = 0;
        var scan = Open(arena, out _, out _)!;
        Assert.True(scan.Immobile);
        Assert.True(memory.AllowedToCheckAttack);
        alien.Energy = 60;
        memory.AllowedToCheckAttack = false;
        scan = Open(arena, out _, out _)!;
        Assert.False(scan.Immobile);
        Assert.False(memory.AllowedToCheckAttack);
        // An enemy that sees the unit tells where it stands; one that cannot move is noted.
        Assert.False(scan.VisibleToEnemy);
        Assert.False(scan.ImmobileEnemies);
        soldier.AddToVisibleUnits(alien.Id);
        soldier.Stats = soldier.Stats with { Stamina = 0 };
        scan = Open(arena, out _, out _)!;
        Assert.True(scan.VisibleToEnemy);
        Assert.Equal(soldier.RequiredPosition, scan.VisibleFromPosition);
        Assert.True(scan.ImmobileEnemies);
        // An enemy that panicked last turn adds no reach (and so cannot come near the start points).
        soldier.HasPanickedLastTurn = true;
        scan = Open(arena, out _, out _)!;
        Assert.Empty(scan.EnemyReachable);
        Assert.True(scan.EnemyFarAwayFromStart);
        // The charge the unit had is gone.
        alien.Charging = soldier;
        Open(arena, out _, out _);
        Assert.Null(alien.Charging);
    }

    [Fact]
    public void AnEnemyThatCanReachAStartPointIsNotFarAwayFromTheStartAndOnlyEnemiesAreScanned()
    {
        var arena = Build();
        See(arena);
        var soldier = arena.Soldier;
        soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        arena.Put(11, 10, 0, BattleTilePart.Floor, StartFloor);
        var scan = Open(arena, out _, out _)!;
        Assert.False(scan.EnemyFarAwayFromStart);
        // A civilian of another side is an enemy too; a mate and the unit itself are not walked to. With the soldier gone from the scan (out) only the civilian is left.
        soldier.Status = BattleUnitStatus.Unconscious;
        var civilian = Extra(arena, 90, BattleFaction.Neutral, 5, 10);
        civilian.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 0;
        civilian.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(5, 10);
        scan = Open(arena, out _, out _)!;
        Assert.Same(civilian, scan.UnitToWalkTo);
        Assert.Equal(40, scan.ShortestWalkingPath);
    }

    [Fact]
    public void TheScanKeepsTheTilesWithNoFloorInTheFriendsAndTheEnemysReach()
    {
        var arena = Build();
        See(arena);
        arena.Soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        Extra(arena, 90, BattleFaction.Hostile, 20, 10);
        arena.Clear(17, 10, 0, BattleTilePart.Floor);
        var scan = Open(arena, out _, out var waits)!;
        Assert.False(waits);
        // getReachableBy's pruneAirTiles is false by default and in the target loop: the air tile stays in both reaches.
        Assert.True(scan.BestFriendReachable.ContainsKey(At(17, 10)));
        Assert.True(scan.EnemyReachable.ContainsKey(At(17, 10)));
    }

    [Fact]
    public void AMateOfAnotherSideWithAWideReachIsNotWaitedFor()
    {
        var arena = Build();
        BoxIn(arena, 15, 10);
        arena.Alien.TimeUnits = arena.Alien.Energy = 1000;
        arena.Soldier.TimeUnits = 1000;
        Open(arena, out _, out var waits);
        Assert.False(waits);
        Assert.Null(arena.Battle.NextUnitToSelect);
    }

    [Fact]
    public void TheBreakOfSightCostsAreForgottenWhenTheTimeUnitsChangedAndTheScanNotesAContact()
    {
        var arena = Build();
        var memory = arena.Alien.Ai!.Classic ??= new ClassicAiMemory(arena.Alien);
        memory.TimeUnitsToBreakLineOfSight = 7;
        memory.EnergyToBreakLineOfSight = 7;
        arena.Alien.Ai.TimeUnitsWhenChecking = arena.Alien.TimeUnits;
        var scan = Open(arena, out _, out _)!;
        Assert.Equal(7, memory.TimeUnitsToBreakLineOfSight);
        Assert.False(scan.Contact);
        Assert.Equal(arena.Alien.RequiredPosition, scan.VisibleFromPosition);
        arena.Alien.Ai.TimeUnitsWhenChecking = arena.Alien.TimeUnits - 1;
        See(arena);
        arena.Alien.TurnsSinceSeenBy[(int)BattleFaction.Player] = 0;
        scan = Open(arena, out _, out _)!;
        Assert.Equal(-1, memory.TimeUnitsToBreakLineOfSight);
        Assert.Equal(-1, memory.EnergyToBreakLineOfSight);
        Assert.True(scan.Contact);
    }

    [Fact]
    public void AThrowCostsTheItemsMoveCostToTheHandAndNotAConstantInTheScoreTheSniperSelectionAndTheDamagePotential()
    {
        var arena = Build(grenade: "damageType: 2\ncostThrow: {time: 25}\npower: 60");
        var (memory, _) = Armed(arena);
        See(arena);
        var grenade = Belt(arena, "GRENADE");
        memory.Grenade = true;
        var thrown = BattleActionCost.For(arena.Rules, BattleActionType.Throw, arena.Alien, grenade).Time + arena.Alien.ActionCost(grenade.BattleRule.ActionCosts, BattleActionType.Prime).Time;
        arena.Battle.BrutalSelectSpottedUnitForSniper(arena.Alien, memory);
        Assert.Equal(thrown + 4, memory.CostThrow.Time);
        // Three times the item's move cost percentage: the slot's cost to the left hand three times over.
        grenade.InventoryMoveCostPercent = 300;
        arena.Battle.BrutalSelectSpottedUnitForSniper(arena.Alien, memory);
        Assert.Equal(thrown + 12, memory.CostThrow.Time);
        arena.Alien.TimeUnits = thrown + 12;
        Assert.True(Score(arena, memory, BattleActionType.Throw, grenade) > 0);
        arena.Alien.TimeUnits = thrown + 11;
        Assert.Equal(0, Score(arena, memory, BattleActionType.Throw, grenade));
        // The damage potential's use count shows it too: 25 + 12 + the priming leaves no second throw, but a throw is one use whatever it costs, so the cost decides only whether it fits.
        Assert.Equal(0, arena.Battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, arena.Soldier, thrown + 11, 60) - NoThrowPotential(arena, memory, thrown + 11));
        Assert.True(arena.Battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, arena.Soldier, thrown + 12, 60) > NoThrowPotential(arena, memory, thrown + 12) - 0.0001f);
    }

    private static float NoThrowPotential(Arena arena, ClassicAiMemory memory, int timeUnits)
    {
        memory.Grenade = false;
        var potential = arena.Battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, arena.Soldier, timeUnits, 60);
        memory.Grenade = true;
        return potential;
    }

    [Fact]
    public void ADamagePotentialReadsTheAmmunitionAsTheNonConstFormDoesNullWhenTheClipHoldsFewerRoundsThanAUseSpends()
    {
        const string Auto = "tuAuto: 20\naccuracyAuto: 100\nconfAuto: {shots: 1, spendPerShot: 5}";
        var loaded = Build(gun: Auto, clip: "power: 60\nclipSize: 10");
        var (loadedMemory, _) = Armed(loaded);
        Assert.True(loaded.Battle.DamagePotential(loaded.Alien, loadedMemory, loaded.Alien.RequiredPosition, loaded.Soldier, 60, 60) > 0);
        var short_ = Build(gun: Auto, clip: "power: 60\nclipSize: 10");
        var (shortMemory, gun) = Armed(short_);
        short_.Battle.Items.First(item => item.Id == gun.AmmoSlots[0]).AmmoQuantity = 4;
        Assert.Equal(0, short_.Battle.DamagePotential(short_.Alien, shortMemory, short_.Alien.RequiredPosition, short_.Soldier, 60, 60));
    }

    [Fact]
    public void ADamagePotentialDropsTheShotgunPelletsForAModeWithAShotsSettingAndAThrowReadsTheUnderArmor()
    {
        var plain = Build(gun: "tuAuto: 20\naccuracyAuto: 100\nconfAuto: {shots: 1}", clip: "power: 20");
        var pellets = Build(gun: "tuAuto: 20\naccuracyAuto: 100\nconfAuto: {shots: 1}", clip: "power: 20\nshotgunPellets: 5");
        var (plainMemory, _) = Armed(plain);
        var (pelletMemory, _) = Armed(pellets);
        Assert.Equal(plain.Battle.DamagePotential(plain.Alien, plainMemory, plain.Alien.RequiredPosition, plain.Soldier, 20, 60),
            pellets.Battle.DamagePotential(pellets.Alien, pelletMemory, pellets.Alien.RequiredPosition, pellets.Soldier, 20, 60));
        // A thrown grenade meets the underside of the armor, and a shot the side that faces it.
        const string Armor = "    frontArmor: 100\n    sideArmor: 100\n    rearArmor: 100\n    underArmor: ";
        var open = Build(grenade: "damageType: 2\ncostThrow: {time: 25}\npower: 60", soldierExtra: Armor + "0\n");
        var (memory, _) = Armed(open);
        See(open);
        var grenade = Belt(open, "GRENADE");
        memory.Grenade = true;
        Assert.True(Score(open, memory, BattleActionType.Throw, grenade) > 0);
        var closed = Build(grenade: "damageType: 2\ncostThrow: {time: 25}\npower: 60", soldierExtra: Armor + "1000\n");
        var (closedMemory, _) = Armed(closed);
        See(closed);
        var closedGrenade = Belt(closed, "GRENADE");
        closedMemory.Grenade = true;
        Assert.Equal(0, Score(closed, closedMemory, BattleActionType.Throw, closedGrenade));
    }

    // ---- the branches of the score, the damage potential and the scan the first tests left out ----

    private const string GrenadeRule = "- type: GRENADE\n    battleType: 4\n    weight: 1";
    private const string StabRule = "- type: STAB\n    battleType: 3\n    clipSize: -1\n    tuMelee: 20\n    accuracyMelee: 100\n    confMelee: {shots: 1}\n    power: 70\n  " + GrenadeRule;
    private const string SnapOnly = "tuSnap: 20\naccuracySnap: 100\nconfSnap: {shots: 1}";

    private static string WithStab(string rules) => Replaced(rules, GrenadeRule, StabRule);

    private static BattleItem Stab(Arena arena, string slot = "STR_RIGHT_HAND")
    {
        var stab = new BattleItem(arena.Battle.TakeItemId(), "STAB") { OwnerUnitId = arena.Alien.Id, Slot = slot };
        stab.AmmoSlots[0] = stab.Id;
        arena.Battle.AddItem(stab);
        // A blow's accuracy is the unit's melee skill.
        arena.Alien.Stats = arena.Alien.Stats with { Melee = 100 };
        return stab;
    }

    [Fact]
    public void AMeleeHitScoresOnlyWithinReachOfABlowUnlessTheLineOfFireIsNotChecked()
    {
        var arena = Build(armed: false, more: WithStab);
        var stab = Stab(arena);
        var (memory, _) = Armed(arena);
        arena.Soldier.TileLastSpottedForBlindShotBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        // Five tiles away, no blow reaches: nothing where the line of fire is checked, but a blind blow is not held to it.
        Assert.Equal(0, Score(arena, memory, BattleActionType.Hit, stab));
        Assert.True(Score(arena, memory, BattleActionType.Hit, stab, line: false) > 0);
        arena.Battle.SetTile(arena.Soldier, At(14, 10));
        Assert.True(Score(arena, memory, BattleActionType.Hit, stab) > 0);
    }

    [Fact]
    public void AShotThatDoesNothingPastTheArmorButDamagesItScoresAThirdOfTheArmorDamage()
    {
        const string Armor = "    frontArmor: 1000\n    sideArmor: 1000\n    rearArmor: 1000\n    underArmor: 1000\n";
        var arena = Build(clip: "power: 60\ndamageAlter: {ToArmorPre: 1}", soldierExtra: Armor);
        var (memory, gun) = Armed(arena);
        var accuracy = arena.Battle.FiringAccuracy(arena.Alien, gun, BattleActionType.SnapShot) / 100f;
        accuracy += Math.Max(1 - accuracy, 0f) / 5f;
        accuracy = Math.Min(1f, accuracy);
        // A snap shot costs 12 of the 60 time units: five shots of 60 points of armor damage each, a third of their worth for being no wound.
        Assert.Equal(60 * accuracy * 5 / 3f, Score(arena, memory, BattleActionType.SnapShot, gun), 3);
        // Without the armor damage the shot does nothing at all.
        var none = Build(clip: "power: 60", soldierExtra: Armor);
        var (noneMemory, noneGun) = Armed(none);
        Assert.Equal(0, Score(none, noneMemory, BattleActionType.SnapShot, noneGun));
    }

    [Fact]
    public void AThrowsWorthIsTimesTheUrgencyToBeRidOfAPrimedGrenade()
    {
        var arena = Build(grenade: "damageType: 2\ncostThrow: {time: 25}\npower: 60");
        var (memory, _) = Armed(arena);
        See(arena);
        var grenade = Belt(arena, "GRENADE", primed: true);
        memory.Grenade = true;
        var before = Score(arena, memory, BattleActionType.Throw, grenade);
        var urgencyBefore = arena.Battle.GrenadeRiddingUrgency(arena.Alien, memory);
        Assert.True(before > 0);
        // A mate two tiles from the unit, in the blast of the grenade it holds, and out of the blast on the soldier.
        Extra(arena, 90, BattleFaction.Hostile, 17, 10);
        var urgencyAfter = arena.Battle.GrenadeRiddingUrgency(arena.Alien, memory);
        Assert.NotEqual(urgencyBefore, urgencyAfter);
        Assert.Equal(before * urgencyAfter / urgencyBefore, Score(arena, memory, BattleActionType.Throw, grenade), 2);
    }

    [Fact]
    public void ADamagePotentialCountsTheBlastOfTheAmmunitionForEveryoneItReaches()
    {
        var arena = Build(gun: SnapOnly, clip: "power: 60\ndamageType: 2\ndamageAlter: {RandomType: 3}");
        var (memory, _) = Armed(arena);
        arena.Soldier.Health = 100000;
        var alone = arena.Battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, arena.Soldier, 20, 60);
        Assert.True(alone > 0);
        // A second enemy one tile from the soldier is caught for (radius - distance / 2) / radius of a blast more.
        Extra(arena, 90, BattleFaction.Player, 11, 10);
        var crowd = arena.Battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, arena.Soldier, 20, 60);
        Assert.True(crowd / alone > 1.5f && crowd / alone < 2f, $"{crowd} / {alone}");
    }

    [Fact]
    public void ADamagePotentialOfAMeleeBlowNeedsTheTargetInReachFromThePositionAndLosesTheDodge()
    {
        var arena = Build(armed: false, more: WithStab);
        var stab = Stab(arena);
        var (memory, _) = Armed(arena);
        arena.Soldier.Health = 100000;
        var battle = arena.Battle;
        // From the unit's own tile the soldier is out of reach; next to it a blow lands.
        Assert.Equal(0, battle.DamagePotential(arena.Alien, memory, arena.Alien.RequiredPosition, arena.Soldier, 20, 60));
        var plain = battle.DamagePotential(arena.Alien, memory, At(11, 10), arena.Soldier, 20, 60);
        Assert.True(plain > 0);
        // A dodge beyond the unit's accuracy leaves an accuracy of 0.01 where it was the unit's own.
        var dodging = Build(armed: false, more: WithStab, soldierExtra: "    meleeDodge:\n      flatOne: 1000\n");
        var dodgingStab = Stab(dodging);
        var (dodgingMemory, _) = Armed(dodging);
        dodging.Soldier.Health = 100000;
        var accuracy = battle.FiringAccuracy(arena.Alien, stab, BattleActionType.Hit);
        Assert.True(accuracy > 1);
        Assert.Equal(plain * 0.01f / accuracy, dodging.Battle.DamagePotential(dodging.Alien, dodgingMemory, At(11, 10), dodging.Soldier, 20, 60), 2);
        Assert.NotNull(dodgingStab);
    }

    [Fact]
    public void ADamagePotentialThatKillsCountsAnEndOfTheOverkillAndTheUsesLeftOver()
    {
        var arena = Build(gun: SnapOnly);
        var (memory, _) = Armed(arena);
        var (battle, alien, soldier) = (arena.Battle, arena.Alien, arena.Soldier);
        // One use at a healthy target: the whole of it.
        soldier.Health = 100000;
        var one = battle.DamagePotential(alien, memory, alien.RequiredPosition, soldier, 20, 60);
        Assert.True(one > 1);
        // A snap shot costs 20 percent of the 60 time units, 12: five uses of the 60 time units; the first kills a target with a health of 1: that health and a tenth of the overkill,
        // and the four uses left over in full.
        soldier.Health = 1;
        Assert.Equal(1 + (one - 1) * 0.1f + 4 * one, battle.DamagePotential(alien, memory, alien.RequiredPosition, soldier, 60, 60), 3);
        // Two uses: one left over; one use: none.
        Assert.Equal(1 + (one - 1) * 0.1f + one, battle.DamagePotential(alien, memory, alien.RequiredPosition, soldier, 24, 60), 3);
        Assert.Equal(1 + (one - 1) * 0.1f, battle.DamagePotential(alien, memory, alien.RequiredPosition, soldier, 20, 60), 3);
    }

    private static void LostSoldier(Arena arena)
    {
        var soldier = arena.Soldier;
        arena.Battle.Turn = 3;
        soldier.TileLastSpottedBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        soldier.TileLastSpottedForBlindShotBy[(int)BattleFaction.Hostile] = arena.Tile(10, 10);
        soldier.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 2;
        soldier.Stats = soldier.Stats with { TimeUnits = 8 };
        arena.Battle.SetTile(soldier, At(10, 20));
    }

    private static int BlindTile(Arena arena) => arena.Soldier.TileLastSpottedForBlindShotBy[(int)BattleFaction.Hostile];

    [Fact]
    public void ATileWithAUnitOfTheUnitsSideOnItIsCheckedWhetherOrNotAnyoneLookedAtItThisTurn()
    {
        var arena = Build();
        LostSoldier(arena);
        // Not looked at this turn and nobody of the side there: the soldier may be there still.
        arena.Map.SetLastExplored(arena.Tile(10, 10), BattleFaction.Hostile, 2);
        Open(arena, out _, out _);
        Assert.Equal(arena.Tile(10, 10), BlindTile(arena));
        Assert.Equal(arena.Tile(10, 10), arena.Soldier.TileLastSpottedBy[(int)BattleFaction.Hostile]);
        // A mate stands there: the soldier is not.
        var mate = Extra(arena, 90, BattleFaction.Hostile, 10, 10);
        mate.DontReselect = true;
        Open(arena, out _, out _);
        Assert.Equal(-1, BlindTile(arena));
    }

    [Fact]
    public void ATileSeenThroughALittleSmokeIsCheckedByATeamMateWithinItsViewButNotBeyondTheDarkViewDistance()
    {
        var arena = Build();
        LostSoldier(arena);
        var tile = arena.Tile(10, 10);
        arena.Map.SetLastExplored(tile, BattleFaction.Hostile, 3);
        arena.Map.SetSmoke(tile, 3);
        // The alien sees only 3 tiles in the dark, the tile is 5 away and dark: it did not see the soldier is not there.
        arena.Alien.Vision = arena.Alien.Vision with { MaxViewDistanceAtDark = 3 };
        arena.Map.ResetLightMulti(tile, BattleLightLayer.Ambient);
        Assert.True(arena.Map.Shade(tile) > arena.Rules.Campaign.MaximumDarknessToSeeUnits);
        Open(arena, out _, out _);
        Assert.Equal(tile, BlindTile(arena));
        // In the light the smoke alone shortens its view to about 13 tiles: the tile is checked.
        arena.Map.AddLight(tile, 15, BattleLightLayer.Ambient);
        Assert.Equal(0, arena.Map.Shade(tile));
        Open(arena, out _, out _);
        Assert.Equal(-1, BlindTile(arena));
    }

    [Fact]
    public void AnUnseenUnitOfTheTargetsSideOnACheckedTileKeepsTheTileUnchecked()
    {
        var arena = Build();
        LostSoldier(arena);
        var tile = arena.Tile(10, 10);
        arena.Map.SetLastExplored(tile, BattleFaction.Hostile, 3);
        // Looked at this turn, clear of smoke, and nobody there: the soldier is not.
        Open(arena, out _, out _);
        Assert.Equal(-1, BlindTile(arena));
        // Another of the soldier's side stands on it and none of the unit's side sees it: it may be the soldier's last place after all.
        LostSoldier(arena);
        var other = Extra(arena, 90, BattleFaction.Player, 10, 10);
        Open(arena, out _, out _);
        Assert.Equal(tile, BlindTile(arena));
        Assert.Equal(tile, arena.Soldier.TileLastSpottedBy[(int)BattleFaction.Hostile]);
        // Seen by a friend it is checked as before.
        LostSoldier(arena);
        other.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 0;
        Open(arena, out _, out _);
        Assert.Equal(-1, BlindTile(arena));
    }

    [Fact]
    public void AUnitWithOnlyAMeleeWeaponOrAMeleeWeaponInHandIsPureMeleeAndTakesItAsItsAttackWeapon()
    {
        // A special melee weapon and nothing else (no gun, no grenade): pure melee, and the attack goes with the blade.
        var special = Build(armed: false, more: WithStab);
        var blade = new BattleItem(special.Battle.TakeItemId(), "STAB") { OwnerUnitId = special.Alien.Id, Slot = "", IsSpecialWeapon = true };
        special.Battle.AddItem(blade);
        special.Alien.SpecialWeaponIds.Add(blade.Id);
        var scan = Open(special, out _, out _)!;
        Assert.True(scan.PureMelee);
        Assert.Same(blade, special.Alien.Ai!.Classic!.AttackAction.Weapon);

        // A melee weapon in the main hand makes the unit pure melee though a gun is in the other hand: the gun is the quickest only by the order of the hands.
        var armed = Build(gun: "accuracySnap: 100", more: WithStab);
        var gun = armed.Battle.InventoryOf(armed.Alien).First(static item => item.Slot == "STR_RIGHT_HAND");
        gun.Slot = "STR_LEFT_HAND";
        var stab = Stab(armed);
        scan = Open(armed, out _, out _)!;
        var memory = armed.Alien.Ai!.Classic!;
        Assert.True(memory.Rifle);
        Assert.True(scan.PureMelee);
        Assert.Same(stab, memory.AttackAction.Weapon);

        // A gun that is quicker in the main hand and a blade in the other: not pure melee, the attack stays with the gun.
        var mixed = Build(more: WithStab);
        var mixedGun = mixed.Battle.InventoryOf(mixed.Alien).First(static item => item.Slot == "STR_RIGHT_HAND");
        Stab(mixed, "STR_LEFT_HAND");
        scan = Open(mixed, out _, out _)!;
        Assert.False(scan.PureMelee);
        Assert.Same(mixedGun, mixed.Alien.Ai!.Classic!.AttackAction.Weapon);
    }

    [Fact]
    public void ABrutalOpeningRefusesAUnitThatThinksTheClassicWay()
    {
        var arena = Build(brutal: false);
        Assert.Throws<InvalidOperationException>(() => Open(arena, out _, out _));
        var brutal = Build();
        Assert.Throws<InvalidOperationException>(() =>
            brutal.Battle.ClassicThink(brutal.Alien, new BattleAiAction(brutal.Alien, 1), new NoMoves()));
    }

    private sealed class NoMoves : IClassicAiMoves
    {
        public void SetupEscape(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw new NotSupportedException();

        public void SetupAmbush(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw new NotSupportedException();

        public void SetupAttack(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw new NotSupportedException();

        public void SetupPatrol(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw new NotSupportedException();

        public bool FindFirePoint(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => throw new NotSupportedException();
    }
}
