using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleDamageTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S17: the classic AI's decision (<c>AIModule::think</c>, <c>evaluateAIMode</c>, <c>validTarget</c>, the counts and target selections) on the flat arena of the
/// damage tests, the soldier at (10, 10) and the alien five tiles east of it. The soldier counts for the alien once the alien's side has spotted it (<see cref="Spot"/>). The
/// moves (S18) are a test's.
/// </summary>
public sealed class BattleAiClassicTests
{
    private const string Shots = "tuAuto: 20\ntuSnap: 20\ntuAimed: 20\nconfAuto: {shots: 3}\naccuracyAuto: 100\naccuracySnap: 100\naccuracyAimed: 100";

    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    /// <summary>The moves a test scripts: each call is noted, the function may fill the unit's memory, and the fire point is found when <see cref="FirePoint"/> says so.</summary>
    private sealed class Moves : IClassicAiMoves
    {
        public List<string> Calls { get; } = [];

        public Action<string, ClassicAiMemory>? On { get; set; }

        public bool FirePoint { get; set; }

        private void Note(string name, ClassicAiMemory memory)
        {
            Calls.Add(name);
            On?.Invoke(name, memory);
        }

        public void SetupEscape(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => Note("Escape", memory);

        public void SetupAmbush(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => Note("Ambush", memory);

        public void SetupAttack(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => Note("Attack", memory);

        public void SetupPatrol(BattleState battle, BattleUnit unit, ClassicAiMemory memory) => Note("Patrol", memory);

        public bool FindFirePoint(BattleState battle, BattleUnit unit, ClassicAiMemory memory)
        {
            Note("FirePoint", memory);
            return FirePoint;
        }
    }

    /// <summary>The arena with the alien able to act (60 time units and energy) and the soldier unarmed.</summary>
    private static Arena Build(string gun = Shots, string grenade = "", string global = "", string unitExtra = "", string soldierExtra = "", string clip = "",
        string alienExtra = "", Func<string, string>? more = null)
    {
        // The mod's delays before the AI uses a grenade or a blaster (turn 3 and later) are out of the way unless a test sets its own settings.
        var arena = Duel(gun: gun, clip: clip, grenade: grenade, global: global.Length == 0 ? "ai: {useDelayGrenade: 0, useDelayBlaster: 0}" : global, unitExtra: unitExtra, alienExtra: alienExtra,
            soldierExtra: soldierExtra, more: more);
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        // The option's brutal AI is on by default: these are the classic AI's units.
        arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = false } };
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, Strength = 200 };
        arena.Alien.TimeUnits = 60;
        arena.Alien.Energy = 60;
        return arena;
    }

    /// <summary>The alien's side has seen the unit this turn (the weight of a target is nothing for a unit the AI has not seen for more turns than its intelligence).</summary>
    private static void Spot(BattleUnit unit, BattleFaction by = BattleFaction.Hostile) => unit.TurnsSinceSpotted[(int)by] = 0;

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
        Array.Fill(unit.TurnsSinceSpotted, (byte)255);
        return unit;
    }

    private static (BattleAiState Ai, ClassicAiMemory Memory) Mind(BattleUnit unit)
    {
        var ai = unit.Ai ??= new BattleAiState(unit.OriginalFaction, unit.TimeUnits);
        return (ai, ai.Classic ??= new ClassicAiMemory(unit));
    }

    private static void Reach(Arena arena, ClassicAiMemory memory) =>
        memory.Reachable = new BattlePathfinder(arena.Battle, arena.Rules).FindReachable(arena.Alien, new BattleActionCost(arena.Alien), out _);

    // ---- validTarget, the counts, the spotters ----

    [Fact]
    public void ATargetIsValidOnceSeenAndWeighsMoreThanTheThreatThreshold()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        // Not seen for more turns than the intelligence: no weight.
        Assert.False(arena.Battle.ValidAiTarget(alien, soldier, false, true));
        Assert.False(arena.Battle.ValidAiTarget(alien, soldier, false, false));
        Spot(soldier);
        Assert.True(arena.Battle.ValidAiTarget(alien, soldier, true, true));
        Assert.True(arena.Battle.ValidAiTarget(alien, soldier, true, false));
        // A friend weighs less than nothing.
        Assert.False(arena.Battle.ValidAiTarget(alien, Extra(arena, 960, BattleFaction.Hostile, 20, 20), true, true));
    }

    [Fact]
    public void TheThreatThresholdIsTheModsAndTheTargetMustWeighMoreThanIt()
    {
        // The soldier weighs 100 (targetWeightAsHostile): above 99, not above 100; without civilians only.
        foreach (var (threshold, withCivilians, valid) in new[] { (99, false, true), (100, false, false), (100, true, true), (0, false, true) })
        {
            var arena = Build(global: $"ai: {{targetWeightThreatThreshold: {threshold}}}");
            Spot(arena.Soldier);
            Assert.Equal(valid, arena.Battle.ValidAiTarget(arena.Alien, arena.Soldier, false, withCivilians));
        }
        Assert.Equal(50, Build().Rules.Campaign.Combat.AiTargetWeightThreatThreshold);
    }

    [Fact]
    public void AUnitThatIsOutOnADangerousTileOrIgnoredByTheAiIsNoTarget()
    {
        var arena = Build();
        Spot(arena.Soldier);
        arena.Soldier.Status = BattleUnitStatus.Unconscious;
        Assert.False(arena.Battle.ValidAiTarget(arena.Alien, arena.Soldier, false, true));
        arena.Soldier.Status = BattleUnitStatus.Standing;
        // The danger counts only when assessed.
        arena.Map.SetDangerous(arena.Tile(10, 10), true);
        Assert.False(arena.Battle.ValidAiTarget(arena.Alien, arena.Soldier, true, true));
        Assert.True(arena.Battle.ValidAiTarget(arena.Alien, arena.Soldier, false, true));

        // The soldier looks at the alien: valid, and not once the unit's rule says the AI ignores it (the player's side is never ignored: the soldier has no such rule).
        foreach (var ignored in new[] { false, true })
        {
            var duel = Build(unitExtra: ignored ? "    ignoredByAI: true\n" : "");
            Spot(duel.Alien, BattleFaction.Player);
            Assert.Equal(!ignored, duel.Battle.ValidAiTarget(duel.Soldier, duel.Alien, true, true));
        }
    }

    [Fact]
    public void KnownTargetsAreTheHostileSidesValidTargetsWithCiviliansAndNobodyElses()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        Assert.Equal(0, arena.Battle.CountKnownTargets(alien));
        Spot(soldier);
        Assert.Equal(1, arena.Battle.CountKnownTargets(alien));
        var civilian = Extra(arena, 961, BattleFaction.Neutral, 20, 20);
        Spot(civilian);
        Assert.Equal(2, arena.Battle.CountKnownTargets(alien));
        // A danger tile hides a target; a unit that is out is none.
        arena.Map.SetDangerous(arena.Tile(20, 20), true);
        Assert.Equal(1, arena.Battle.CountKnownTargets(alien));
        arena.Soldier.Status = BattleUnitStatus.Dead;
        Assert.Equal(0, arena.Battle.CountKnownTargets(alien));
        arena.Soldier.Status = BattleUnitStatus.Standing;
        // Only the hostile side counts.
        Assert.Equal(0, arena.Battle.CountKnownTargets(soldier));
        Assert.Equal(0, arena.Battle.CountKnownTargets(civilian));
    }

    [Fact]
    public void AiSpottingUnitsAreTheThreatsWithinTwentyTilesThatCanAimAtThePosition()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        Assert.Equal(0, arena.Battle.AiSpottingUnits(alien, alien.RequiredPosition));
        Spot(soldier);
        Assert.Equal(1, arena.Battle.AiSpottingUnits(alien, alien.RequiredPosition));
        // A civilian weighs 50: no threat (and a threat that is no one's enemy neither).
        var civilian = Extra(arena, 961, BattleFaction.Neutral, 15, 14);
        Spot(civilian);
        Assert.Equal(1, arena.Battle.AiSpottingUnits(alien, alien.RequiredPosition));
        // A position the unit does not occupy is measured as if it stood there: in the open, 20 tiles away, and not 21.
        arena.Stand(soldier, 0, 10, 2);
        Assert.Equal(1, arena.Battle.AiSpottingUnits(alien, At(20, 10)));
        Assert.Equal(0, arena.Battle.AiSpottingUnits(alien, At(21, 10)));
        // A wall between the soldier and the position stops it, though the unit is somewhere else.
        arena.Stand(soldier, 10, 10, 2);
        Assert.Equal(1, arena.Battle.AiSpottingUnits(alien, At(13, 10)));
        arena.Put(12, 10, 0, BattleTilePart.ObjectPart, Wall);
        Assert.Equal(0, arena.Battle.AiSpottingUnits(alien, At(13, 10)));
    }

    // ---- the target selections ----

    [Fact]
    public void TheNearestTargetIsTheClosestOneTheUnitSeesAndCanShootAt()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        var (_, memory) = Mind(alien);
        memory.Rifle = true;
        // Nobody known.
        Assert.Equal(0, arena.Battle.SelectNearestTarget(alien, memory));
        Assert.Null(memory.AggroTarget);
        Spot(soldier);
        Assert.Equal(1, arena.Battle.SelectNearestTarget(alien, memory));
        Assert.Same(soldier, memory.AggroTarget);
        Assert.Equal(5, memory.ClosestDistance);
        // A nearer one takes its place and both are counted; one that is no target (a civilian here is, a friend is not) is not.
        var near = Extra(arena, 962, BattleFaction.Player, 13, 11);
        Spot(near);
        Extra(arena, 963, BattleFaction.Hostile, 14, 9);
        Assert.Equal(2, arena.Battle.SelectNearestTarget(alien, memory));
        Assert.Same(near, memory.AggroTarget);
        Assert.Equal(3, memory.ClosestDistance);
        // Of two equally near the first one found stays.
        Spot(Extra(arena, 964, BattleFaction.Player, 13, 9));
        Assert.Equal(3, arena.Battle.SelectNearestTarget(alien, memory));
        Assert.Same(near, memory.AggroTarget);
        // A target the unit does not see is not counted.
        arena.Put(14, 10, 0, BattleTilePart.ObjectPart, Wall);
        arena.Put(14, 11, 0, BattleTilePart.ObjectPart, Wall);
        arena.Put(14, 9, 0, BattleTilePart.ObjectPart, Wall);
        arena.See();
        arena.Battle.SetTile(near, At(25, 25));
        arena.See();
        Assert.Equal(0, arena.Battle.SelectNearestTarget(alien, memory));
        Assert.Null(memory.AggroTarget);
        Assert.Equal(100, memory.ClosestDistance);
    }

    [Fact]
    public void AMeleeUnitsNearestTargetIsOneItCanReachToStrike()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        Spot(soldier);
        var (_, memory) = Mind(alien);
        memory.Melee = true;
        Reach(arena, memory);
        Assert.Equal(1, arena.Battle.SelectNearestTarget(alien, memory));
        Assert.Same(soldier, memory.AggroTarget);
        // The point it would strike from is the attack action's target, beside the soldier (of the equally near points the first found, north of the line, stays).
        Assert.Equal(At(11, 9), memory.AttackAction.Target);
        // With no tile reachable there is no point to strike from (a straight path is not limited by the time units, as in the reference): no target.
        memory.Reachable = [];
        Assert.Equal(0, arena.Battle.SelectNearestTarget(alien, memory));
        Assert.Null(memory.AggroTarget);
    }

    [Fact]
    public void TheClosestKnownEnemyLeavesOutCiviliansAndDangerTiles()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        var (_, memory) = Mind(alien);
        Assert.False(arena.Battle.SelectClosestKnownEnemy(alien, memory));
        Spot(soldier);
        var civilian = Extra(arena, 961, BattleFaction.Neutral, 15, 12);
        Spot(civilian);
        Assert.True(arena.Battle.SelectClosestKnownEnemy(alien, memory));
        Assert.Same(soldier, memory.AggroTarget);
        var near = Extra(arena, 962, BattleFaction.Player, 15, 14);
        Spot(near);
        Assert.True(arena.Battle.SelectClosestKnownEnemy(alien, memory));
        Assert.Same(near, memory.AggroTarget);
        arena.Map.SetDangerous(arena.Tile(15, 14), true);
        Assert.True(arena.Battle.SelectClosestKnownEnemy(alien, memory));
        Assert.Same(soldier, memory.AggroTarget);
        arena.Soldier.Status = BattleUnitStatus.Dead;
        Assert.False(arena.Battle.SelectClosestKnownEnemy(alien, memory));
        Assert.Null(memory.AggroTarget);
    }

    [Fact]
    public void ARandomTargetIsTheBestDrawOfZeroToTwentyLessTheDistanceCiviliansIncluded()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        var (_, memory) = Mind(alien);
        arena.Battle.Random = new ScriptedDraws(0);
        Assert.False(arena.Battle.SelectRandomTarget(alien, memory));
        Spot(soldier);
        var civilian = Extra(arena, 961, BattleFaction.Neutral, 15, 20);
        Spot(civilian);
        // The soldier is 5 away, the civilian 10: the draws 4 and 8 give -1 and -2, then 0 and 20 give -5 and 10.
        var draws = new ScriptedDraws(4, 8);
        arena.Battle.Random = draws;
        Assert.True(arena.Battle.SelectRandomTarget(alien, memory));
        Assert.Same(soldier, memory.AggroTarget);
        Assert.Equal([(0, 20, 4), (0, 20, 8)], draws.Calls);
        arena.Battle.Random = new ScriptedDraws(0, 20);
        Assert.True(arena.Battle.SelectRandomTarget(alien, memory));
        Assert.Same(civilian, memory.AggroTarget);
    }

    [Fact]
    public void ThePointNearATargetIsTheShortestPathAndAttackingFromBehindIsWorthTheDodge()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        var (_, memory) = Mind(alien);
        Reach(arena, memory);
        Assert.True(arena.Battle.SelectPointNearTarget(alien, memory, soldier, 60));
        Assert.Equal(At(11, 9), memory.AttackAction.Target);
        // The nearest tile is unreachable, then dangerous: the next one.
        var reachable = memory.Reachable.Where(tile => tile != arena.Tile(11, 9)).ToList();
        memory.Reachable = reachable;
        Assert.True(arena.Battle.SelectPointNearTarget(alien, memory, soldier, 60));
        Assert.Equal(At(11, 10), memory.AttackAction.Target);
        Reach(arena, memory);
        arena.Map.SetDangerous(arena.Tile(11, 9), true);
        Assert.True(arena.Battle.SelectPointNearTarget(alien, memory, soldier, 60));
        Assert.Equal(At(11, 10), memory.AttackAction.Target);
        // No reachable tile around the target.
        memory.Reachable = [];
        Assert.False(arena.Battle.SelectPointNearTarget(alien, memory, soldier, 60));

        // A target that dodges and punishes the back: the difficulty's share of the dodge makes a point behind it (the soldier faces east) worth the walk.
        var dodging = Build(soldierExtra: "    meleeDodge:\n      flatOne: 40\n    meleeDodgeBackPenalty: 1\n");
        var (_, behind) = Mind(dodging.Alien);
        Reach(dodging, behind);
        behind.Difficulty = 4;
        Assert.True(dodging.Battle.SelectPointNearTarget(dodging.Alien, behind, dodging.Soldier, 60));
        Assert.True(behind.AttackAction.Target.X < 10);
        behind.Difficulty = 0;
        Assert.True(dodging.Battle.SelectPointNearTarget(dodging.Alien, behind, dodging.Soldier, 60));
        Assert.Equal(At(11, 9), behind.AttackAction.Target);
    }

    [Fact]
    public void AFriendSeesWhatItsSideSawThisTurnAndAPlayerWhatIsVisibleToThePlayer()
    {
        var arena = Build();
        var (alien, soldier) = (arena.Alien, arena.Soldier);
        Array.Fill(soldier.TurnsSinceSeenBy, 5);
        Assert.False(arena.Battle.VisibleToAnyFriend(alien, soldier));
        soldier.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 0;
        Assert.True(arena.Battle.VisibleToAnyFriend(alien, soldier));
        arena.Battle.SetSpotted(alien, BattleFaction.Player, false);
        Assert.False(arena.Battle.VisibleToAnyFriend(soldier, alien));
        arena.Battle.SetSpotted(alien, BattleFaction.Player, true);
        Assert.True(arena.Battle.VisibleToAnyFriend(soldier, alien));
    }

    // ---- evaluateAIMode ----

    /// <summary>The alien's memory as a think leaves it, in patrol mode holding its route (a node to go to) unless a test says otherwise.</summary>
    private static (BattleAiState Ai, ClassicAiMemory Memory) Prepare(Arena arena, int known, int visible, int spotting, int mode = ClassicAiMemory.Patrol, bool rifle = false,
        bool grenade = false, bool melee = false, int aggression = 1)
    {
        var (ai, memory) = Mind(arena.Alien);
        (ai.Mode, ai.ToNode, arena.Alien.Aggression) = (mode, 0, aggression);
        (memory.KnownEnemies, memory.VisibleEnemies, memory.SpottingEnemies) = (known, visible, spotting);
        (memory.Rifle, memory.Grenade, memory.Melee, memory.ClosestDistance) = (rifle, grenade, melee, 10);
        return (ai, memory);
    }

    /// <summary>Evaluates the mode with the draws; returns the mode, the range of the decision's draw (the odds' sum) and the draws.</summary>
    private static (int Mode, (int Minimum, int Maximum) Decision, ScriptedDraws Draws) Evaluate(Arena arena, Moves moves, params int[] draws)
    {
        var (ai, memory) = Mind(arena.Alien);
        var scripted = new ScriptedDraws(draws);
        arena.Battle.Random = scripted;
        arena.Battle.EvaluateAiMode(arena.Alien, ai, memory, moves);
        return (ai.Mode, (scripted.Calls[0].Minimum, scripted.Calls[0].Maximum), scripted);
    }

    [Fact]
    public void WithNoEnemiesKnownTheHostileUnitOnlyPatrolsAndItsFallbacksGoPatrolAmbushEscape()
    {
        // Patrol 30, no combat or escape for a hostile unit that knows of none, no ambush without a rifle: a sum of 30 and 10% for the mode held.
        var arena = Build();
        Prepare(arena, 0, 0, 0);
        var (mode, decision, _) = Evaluate(arena, new Moves(), 33);
        Assert.Equal((ClassicAiMemory.Patrol, (1, 33)), (mode, decision));

        // Patrol holds with a route (done above), with a base module to destroy and with a patrol action that attacks; with none it falls back to an ambush, and
        // with no ambush lined up to an escape.
        foreach (var (node, module, patrolType, expected) in new[]
        {
            (0, false, BattleActionType.None, ClassicAiMemory.Patrol),
            (-1, true, BattleActionType.None, ClassicAiMemory.Patrol),
            (-1, false, BattleActionType.SnapShot, ClassicAiMemory.Patrol),
            (-1, false, BattleActionType.None, ClassicAiMemory.Escape),
        })
        {
            var duel = Build();
            var (ai, memory) = Prepare(duel, 0, 0, 0);
            (ai.ToNode, memory.FoundBaseModuleToDestroy, memory.PatrolAction.Type) = (node, module, patrolType);
            Assert.Equal(expected, Evaluate(duel, new Moves(), 33).Mode);
        }
    }

    [Fact]
    public void TheOddsOfAUnitSpottedByTwoAreEscapeSixAndCombatTwentyEight()
    {
        // Known 1, seen 1, spotted by 2, a rifle: escape 5 (above half its time units), combat 20 x 1.2, patrol 0 (spotted), ambush 0 (none lined up); spotters
        // 10 x 5 x 12 / 100 = 6 and 5 x 24 x 22 / 100 = 26, then the enemy seen 10 x 26 x 11 / 100 = 28: 34.
        var arena = Build();
        Spot(arena.Soldier);
        Prepare(arena, 1, 1, 2, rifle: true);
        var moves = new Moves { On = (name, memory) => memory.EscapeTimeUnits += name == "Escape" ? 7 : 0 };
        var (mode, decision, _) = Evaluate(arena, moves, 6);
        // The escape was set up once, for the spotters.
        Assert.Equal((ClassicAiMemory.Escape, (1, 34)), (mode, decision));
        Assert.Equal(["Escape"], moves.Calls);
        // A draw just above the escape is combat, which finds no fire point and falls back to patrol (a route): the draw for a random target is the second.
        var duel = Build();
        Spot(duel.Soldier);
        Prepare(duel, 1, 1, 2, rifle: true);
        var (fallback, _, draws) = Evaluate(duel, new Moves { On = moves.On }, 7, 0);
        Assert.Equal(ClassicAiMemory.Patrol, fallback);
        Assert.Equal(2, draws.Calls.Count);
    }

    [Fact]
    public void AGrenadeOrAMeleeWeaponKeepsTheCombatOddsAndNothingToFightWithDropsThem()
    {
        // The same unit without a weapon of any kind has no combat: the escape's 6 is all there is.
        var armed = Build();
        Spot(armed.Soldier);
        Prepare(armed, 1, 1, 2, grenade: true);
        var moves = new Moves { On = (name, memory) => memory.EscapeTimeUnits += name == "Escape" ? 7 : 0 };
        Assert.Equal((1, 34), Evaluate(armed, moves, 6).Decision);
        var bare = Build();
        Spot(bare.Soldier);
        Prepare(bare, 1, 1, 2);
        Assert.Equal((1, 6), Evaluate(bare, new Moves { On = moves.On }, 6).Decision);
        // A psychic unit can still fight.
        var psychic = Build();
        Spot(psychic.Soldier);
        psychic.Alien.Stats = psychic.Alien.Stats with { PsiSkill = 40 };
        Prepare(psychic, 1, 1, 2);
        Assert.Equal((1, 34), Evaluate(psychic, new Moves { On = moves.On }, 6).Decision);
    }

    [Fact]
    public void AUnitBelowAThirdOfItsHealthRunsAwayMoreAndAnAggressionOfZeroFightsLess()
    {
        // The base (escape 5, combat 24) at a health of 30 of 100: escape 8, combat 14; aggression 0: escape 11, combat 9; the spotters 13 and 9; seen 9: 22.
        var arena = Build();
        Spot(arena.Soldier);
        Prepare(arena, 1, 1, 2, rifle: true, aggression: 0);
        arena.Alien.Health = 30;
        var moves = new Moves { On = (name, memory) => memory.EscapeTimeUnits += name == "Escape" ? 7 : 0 };
        Assert.Equal((1, 22), Evaluate(arena, moves, 13).Decision);

        // Two thirds: escape 5 x 1.4 = 7 and combat 24 x 0.8 = 19, then aggression 1; spotters 8 and 5 x 19 x 22 / 100 = 20, seen 10 x 20 x 11 / 100 = 22: 8 + 22 = 30.
        var middle = Build();
        Spot(middle.Soldier);
        Prepare(middle, 1, 1, 2, rifle: true);
        middle.Alien.Health = 60;
        Assert.Equal((1, 30), Evaluate(middle, new Moves { On = moves.On }, 1).Decision);
        // Hurt a little: escape 5 x 1.1 = 5 (no change), the sum stays 34.
        var scratched = Build();
        Spot(scratched.Soldier);
        Prepare(scratched, 1, 1, 2, rifle: true);
        scratched.Alien.Health = 90;
        Assert.Equal((1, 34), Evaluate(scratched, new Moves { On = moves.On }, 1).Decision);
    }

    [Fact]
    public void AggressionScalesTheCombatAndEscapeOddsAndAHighOneIsClamped()
    {
        // From escape 5 and combat 24: aggression 2 gives 3 and 33, so 3 and 36 and then 39 (sum 42); 3 gives 3 and 36 (39 and 45); 9 is clamped: 0 and 48 (57).
        foreach (var (aggression, sum) in new[] { (2, 42), (3, 45), (9, 57) })
        {
            var arena = Build();
            Spot(arena.Soldier);
            Prepare(arena, 1, 1, 2, rifle: true, aggression: aggression);
            var moves = new Moves { On = (name, memory) => memory.EscapeTimeUnits += name == "Escape" ? 7 : 0 };
            Assert.Equal((1, sum), Evaluate(arena, moves, 1).Decision);
        }
    }

    [Fact]
    public void AnAmbushLinedUpIsWorthMoreWhileTheUnitIsInAmbushModeAndNothingWhenTheEnemyIsClose()
    {
        // Known 1, seen 1, no spotters, a rifle, an ambush lined up, in ambush mode: patrol 15 (seen); ambush 12 x 1.1 = 13, aggression 1: 14, lined up: 23; escape 5 / 2 = 2;
        // combat 24 x 10 x ... = 26: 66. The escape is set up for the closest known enemy.
        var arena = Build();
        Spot(arena.Soldier);
        var (_, memory) = Prepare(arena, 1, 1, 0, ClassicAiMemory.Ambush, rifle: true);
        memory.AmbushTimeUnits = 10;
        var moves = new Moves();
        var (mode, decision, _) = Evaluate(arena, moves, 25);
        Assert.Equal((ClassicAiMemory.Ambush, (1, 66)), (mode, decision));
        Assert.Equal(["Escape"], moves.Calls);
        // The closest enemy not known (nobody valid): no escape at all.
        var blind = Build();
        var (_, blindMemory) = Prepare(blind, 1, 1, 0, ClassicAiMemory.Ambush, rifle: true);
        blindMemory.AmbushTimeUnits = 10;
        var none = new Moves();
        Assert.Equal((1, 64), Evaluate(blind, none, 25).Decision);
        Assert.Empty(none.Calls);
        // An enemy closer than five drops the ambush.
        var close = Build();
        Spot(close.Soldier);
        var (_, closeMemory) = Prepare(close, 1, 1, 0, ClassicAiMemory.Ambush, rifle: true);
        (closeMemory.AmbushTimeUnits, closeMemory.ClosestDistance) = (10, 4);
        Assert.Equal((1, 43), Evaluate(close, new Moves(), 25).Decision);
        // The ambush mode with its ambush kept (a draw above the escape up to the ambush's) is still ambush, and a patrol draw with no route falls back to it.
        Assert.Equal(ClassicAiMemory.Ambush, Evaluate(arena, new Moves(), 25).Mode);
        var lined = Build();
        Spot(lined.Soldier);
        var (laidAi, lined1) = Prepare(lined, 1, 1, 0, ClassicAiMemory.Ambush, rifle: true);
        (lined1.AmbushTimeUnits, laidAi.ToNode) = (10, -1);
        Assert.Equal(ClassicAiMemory.Ambush, Evaluate(lined, new Moves(), 66).Mode);
    }

    [Fact]
    public void AMeleeUnitDoesNotAmbushAndFightsMoreAndAUnitBelowHalfItsTimeUnitsRunsAwayMore()
    {
        // 20 of 60 time units: escape 12 for melee (15 without). Known 1, seen 1, not spotted: patrol 15 x 1.1 = 16; combat 20 x 1.3 = 26 x 1.2 = 31 and seen 34; escape 6.
        var melee = Build();
        Spot(melee.Soldier);
        melee.Alien.TimeUnits = 20;
        Prepare(melee, 1, 1, 0, melee: true);
        Assert.Equal((1, 56), Evaluate(melee, new Moves(), 1).Decision);
        // Without the melee weapon: combat 20 x 1.2 = 24 and seen 26; escape 15 / 2 = 7: 16 + 7 + 26.
        var plain = Build();
        Spot(plain.Soldier);
        plain.Alien.TimeUnits = 20;
        Prepare(plain, 1, 1, 0, grenade: true);
        Assert.Equal((1, 49), Evaluate(plain, new Moves(), 1).Decision);
    }

    [Fact]
    public void ABaseDefenseMissionScalesTheEscapeAndAmbushOdds()
    {
        var arena = Build();
        arena.Battle.MissionType = "STR_BASE_DEFENSE";
        Spot(arena.Soldier);
        var (_, memory) = Prepare(arena, 1, 1, 0, ClassicAiMemory.Ambush, rifle: true);
        memory.AmbushTimeUnits = 10;
        // Escape 2 x 0.75 = 1 and ambush 23 x 0.6 = 13: 15 + 13 + 1 + 26.
        Assert.Equal((1, 55), Evaluate(arena, new Moves(), 25).Decision);
    }

    [Fact]
    public void CombatFallsBackToPatrolWithoutAFirePointAndKeepsAnAttackThatHasATarget()
    {
        // Combat is the draw above escape and ambush and up to the combat odds: here 34 of escape 6 + combat 28.
        foreach (var (type, onUnit, firePoint, calls, expected) in new[]
        {
            // A target with a unit on its tile: kept, unless the attack is a rethink, which looks for a fire point.
            (BattleActionType.SnapShot, true, false, Array.Empty<string>(), ClassicAiMemory.Combat),
            (BattleActionType.Rethink, true, true, new[] { "FirePoint" }, ClassicAiMemory.Combat),
            (BattleActionType.Rethink, true, false, new[] { "FirePoint" }, ClassicAiMemory.Patrol),
            // No unit there: a random target, then the fire point.
            (BattleActionType.SnapShot, false, true, new[] { "FirePoint" }, ClassicAiMemory.Combat),
            (BattleActionType.SnapShot, false, false, new[] { "FirePoint" }, ClassicAiMemory.Patrol),
        })
        {
            var arena = Build();
            Spot(arena.Soldier);
            var (_, memory) = Prepare(arena, 1, 1, 2, rifle: true);
            memory.AttackAction.Type = type;
            memory.AttackAction.Target = onUnit ? At(10, 10) : At(3, 3);
            var moves = new Moves { FirePoint = firePoint, On = (name, mind) => mind.EscapeTimeUnits += name == "Escape" ? 7 : 0 };
            Assert.Equal(expected, Evaluate(arena, moves, 34, 0).Mode);
            Assert.Equal(calls, moves.Calls.Where(static call => call == "FirePoint"));
        }
        // A thrown grenade needs no unit on its target tile.
        var thrown = Build(grenade: "power: 30");
        Spot(thrown.Soldier);
        var (_, thrownMemory) = Prepare(thrown, 1, 1, 2, rifle: true);
        var grenade = new BattleItem(thrown.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = thrown.Alien.Id, Slot = "STR_BELT" };
        thrown.Battle.AddItem(grenade);
        (thrownMemory.AttackAction.Type, thrownMemory.AttackAction.Weapon, thrownMemory.AttackAction.Target) = (BattleActionType.Throw, grenade, At(3, 3));
        var none = new Moves { On = (name, mind) => mind.EscapeTimeUnits += name == "Escape" ? 7 : 0 };
        Assert.Equal(ClassicAiMemory.Combat, Evaluate(thrown, none, 34, 0).Mode);
        Assert.DoesNotContain("FirePoint", none.Calls);
    }

    [Fact]
    public void CheatingAliensEnforceCombatWhateverTheDraw()
    {
        var arena = Build();
        arena.Battle.IsCheating = true;
        var (_, memory) = Prepare(arena, 0, 0, 0);
        (memory.AttackAction.Type, memory.AttackAction.Target) = (BattleActionType.Walk, At(10, 10));
        Assert.Equal(ClassicAiMemory.Combat, Evaluate(arena, new Moves(), 1).Mode);
    }

    // ---- think ----

    /// <summary>One think of the alien as a decider would: the action, filled.</summary>
    private static BattleAiAction Think(Arena arena, Moves moves, int number = 1, params int[] draws)
    {
        arena.Battle.Random = new ScriptedDraws(draws);
        var action = new BattleAiAction(arena.Alien, number);
        new ClassicAiDecider(moves).Think(arena.Battle, action);
        return action;
    }

    /// <summary>The alien's mode before a think (the think does not evaluate it when nothing changed) and a route to hold.</summary>
    private static (BattleAiState Ai, ClassicAiMemory Memory) Hold(Arena arena, int mode)
    {
        var (ai, memory) = Mind(arena.Alien);
        (ai.Mode, ai.ToNode) = (mode, 0);
        return (ai, memory);
    }

    [Fact]
    public void ThinkCountsWhatTheUnitKnowsSeesAndCanUseAndSetsUpEachMoveInOrder()
    {
        var arena = Build();
        GunFor(arena.Battle, arena.Alien);
        arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Alien.Id, Slot = "STR_BELT" });
        Spot(arena.Soldier);
        var (ai, memory) = Hold(arena, ClassicAiMemory.Combat);
        ai.WasHitBy.Add(arena.Soldier.Id);
        var moves = new Moves { On = (_, mind) => mind.AttackAction.Type = BattleActionType.Walk };
        var action = Think(arena, moves, 1, 100);
        // Known, visible and spotting; a rifle and a grenade; the escape (spotted), the ambush (known, no melee), the attack and the patrol, each once.
        Assert.Equal((1, 1, 1, true, false, false, true), (memory.KnownEnemies, memory.VisibleEnemies, memory.SpottingEnemies, memory.Rifle, memory.Blaster, memory.Melee, memory.Grenade));
        Assert.Equal(["Escape", "Ambush", "Attack", "Patrol"], moves.Calls);
        Assert.Empty(ai.WasHitBy);
        Assert.NotEmpty(memory.Reachable);
        Assert.NotEmpty(memory.ReachableWithAttack);
        Assert.Equal(BattleActionType.Walk, action.Type);
    }

    [Fact]
    public void AWeaponWithWaypointsIsABlasterAndNoWeaponIsNeitherAndNoMovesAreSetUpWithoutEnemies()
    {
        var blaster = Build(gun: "costAimed: {time: 30}\naccuracyAimed: 100\nwaypoints: 3", clip: "power: 40\ndamageType: 2\ndamageAlter: {RandomType: 3}");
        GunFor(blaster.Battle, blaster.Alien);
        Hold(blaster, ClassicAiMemory.Patrol);
        var moves = new Moves();
        var action = Think(blaster, moves, 1, 100);
        var memory = blaster.Alien.Ai!.Classic!;
        Assert.Equal((false, true, false), (memory.Rifle, memory.Blaster, memory.Grenade));
        Assert.NotEmpty(memory.ReachableWithAttack);
        Assert.NotNull(action.Weapon);
        // Nobody spotted, nobody known: only the attack and the patrol are set up.
        Assert.Equal(["Attack", "Patrol"], moves.Calls);

        var bare = Build();
        Hold(bare, ClassicAiMemory.Patrol);
        var barehanded = Think(bare, new Moves(), 1, 100);
        var bareMemory = bare.Alien.Ai!.Classic!;
        Assert.Equal((false, false, false), (bareMemory.Rifle, bareMemory.Blaster, bareMemory.Melee));
        Assert.Null(barehanded.Weapon);
    }

    [Fact]
    public void ASecondThinkOnTheSameMemoryForgetsTheWeaponKindAndTheBaseModuleTheFirstOneFound()
    {
        // AIModule::think resets _rifle, _blaster and _foundBaseModuleToDestroy before it reads the weapon: the re-think after a pick-up thinks again on the same memory.
        var arena = Build();
        var gun = GunFor(arena.Battle, arena.Alien);
        Hold(arena, ClassicAiMemory.Patrol);
        Think(arena, new Moves(), 1, 100);
        var memory = arena.Alien.Ai!.Classic!;
        Assert.True(memory.Rifle);
        memory.Blaster = true;
        memory.FoundBaseModuleToDestroy = true;
        // The weapon is gone (it was dropped, or another is picked up): nothing of the first think's kind or module survives the second.
        arena.Battle.RemoveItem(gun);
        Think(arena, new Moves(), 1, 100);
        Assert.Same(memory, arena.Alien.Ai!.Classic);
        Assert.Equal((false, false, false), (memory.Rifle, memory.Blaster, memory.FoundBaseModuleToDestroy));
        memory.AttackAction.Run = true;
        Think(arena, new Moves(), 1, 100);
        Assert.False(memory.AttackAction.Run);
    }

    [Fact]
    public void EveryThinkOfABattleSharesTheOnePathfinderAndAChangeOfOptionsMakesANewOne()
    {
        // The reference has one Pathfinding for the battle; a think no longer builds a node array of its own.
        var arena = Build();
        Hold(arena, ClassicAiMemory.Patrol);
        Think(arena, new Moves(), 1, 100);
        var memory = arena.Alien.Ai!.Classic!;
        var shared = arena.Battle.AiPathfinder;
        Assert.Same(shared, memory.Pathfinder);
        Think(arena, new Moves(), 1, 100);
        Assert.Same(shared, memory.Pathfinder);
        arena.Battle.Options = arena.Battle.Options with { Pathing = new BattlePathingOptions { BrutalAi = false } };
        Assert.NotSame(shared, arena.Battle.AiPathfinder);
    }

    [Fact]
    public void AMeleeUnitSetsUpNoAmbush()
    {
        var arena = Build(more: static rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", "- type: STAB\n    battleType: 3\n    clipSize: -1\n  - type: GRENADE\n    battleType: 4\n    weight: 1"));
        arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "STAB") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND" });
        Spot(arena.Soldier);
        Hold(arena, ClassicAiMemory.Patrol);
        var moves = new Moves();
        Think(arena, moves, 1, 100);
        var memory = arena.Alien.Ai!.Classic!;
        Assert.Equal((true, false), (memory.Melee, memory.Rifle));
        Assert.NotEmpty(memory.ReachableWithAttack);
        Assert.DoesNotContain("Ambush", moves.Calls);
        Assert.Contains("Escape", moves.Calls);
    }

    [Fact]
    public void ACombatWalkDecrementsTheCounterWhenAShotCanFollowAndKeepsTheFacingAndResetsTheEscapeAndAmbush()
    {
        foreach (var (timeUnits, number) in new[] { (60, 2), (10, 3) })
        {
            var arena = Build();
            GunFor(arena.Battle, arena.Alien);
            arena.Alien.TimeUnits = timeUnits;
            var (_, memory) = Hold(arena, ClassicAiMemory.Combat);
            (memory.EscapeTimeUnits, memory.AmbushTimeUnits) = (4, 6);
            var moves = new Moves { On = (name, mind) => (mind.AttackAction.Type, mind.AttackAction.Target, mind.AttackAction.FinalFacing) = name == "Attack" ? (BattleActionType.Walk, At(13, 10), 3) : (mind.AttackAction.Type, mind.AttackAction.Target, mind.AttackAction.FinalFacing) };
            var action = Think(arena, moves, 3, 100);
            Assert.Equal((BattleActionType.Walk, At(13, 10), 3, number), (action.Type, action.Target, action.FinalFacing, action.Number));
            Assert.Equal((0, 0), (memory.EscapeTimeUnits, memory.AmbushTimeUnits));
        }
    }

    [Fact]
    public void AWalkToTheUnitsOwnTileIsNoActionAndDoesNotResetTheEscape()
    {
        var arena = Build();
        var (_, memory) = Hold(arena, ClassicAiMemory.Patrol);
        memory.EscapeTimeUnits = 4;
        var moves = new Moves { On = (name, mind) => { if (name == "Patrol") (mind.PatrolAction.Type, mind.PatrolAction.Target) = (BattleActionType.Walk, At(15, 10)); } };
        var action = Think(arena, moves, 1, 100);
        Assert.Equal((BattleActionType.None, 4), (action.Type, memory.EscapeTimeUnits));
    }

    [Fact]
    public void AnEscapeActionRunsWhenTheEscapeMoveSaysSoAndDesperatelyEndsTheTurn()
    {
        foreach (var run in new[] { false, true })
        {
            var arena = Build();
            Spot(arena.Soldier);
            var (_, memory) = Hold(arena, ClassicAiMemory.Escape);
            // The time units of an escape already set up keep the think from setting it up again.
            memory.EscapeTimeUnits = 5;
            (memory.EscapeAction.Type, memory.EscapeAction.Target, memory.EscapeAction.Run) = (BattleActionType.Walk, At(20, 10), run);
            var action = Think(arena, new Moves(), 1, 100);
            Assert.Equal((BattleActionType.Walk, At(20, 10), run, true), (action.Type, action.Target, action.Run, action.Desperate));
        }
    }

    [Fact]
    public void ACombatThrowPrimesTheGrenadeAndPaysItsCostAndFourMore()
    {
        var arena = Build(grenade: "power: 30\ncostPrime: {time: 10}");
        var gun = GunFor(arena.Battle, arena.Alien);
        var grenade = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Alien.Id, Slot = "STR_BELT" };
        arena.Battle.AddItem(grenade);
        // A prime cost of 10 is a percentage of the unit's 60 time units: 6, and the 4 more.
        Assert.Equal(6, BattleActionCost.For(arena.Rules, BattleActionType.Prime, arena.Alien, grenade).Time);
        foreach (var (weapon, paid) in new[] { (grenade, 10), (gun, 0) })
        {
            arena.Alien.TimeUnits = 60;
            var (_, memory) = Hold(arena, ClassicAiMemory.Combat);
            var moves = new Moves { On = (name, mind) => (mind.AttackAction.Type, mind.AttackAction.Weapon, mind.AttackAction.Target) = name == "Attack" ? (BattleActionType.Throw, weapon, At(11, 10)) : (mind.AttackAction.Type, mind.AttackAction.Weapon, mind.AttackAction.Target) };
            var action = Think(arena, moves, 1, 100);
            Assert.Equal((BattleActionType.Throw, weapon, At(11, 10), 60 - paid), (action.Type, action.Weapon, action.Target, arena.Alien.TimeUnits));
            Assert.Same(memory, arena.Alien.Ai!.Classic);
        }
    }

    [Fact]
    public void ACombatLaunchCarriesItsWaypointsAndAimedAndAutoShotsKneel()
    {
        var arena = Build();
        GunFor(arena.Battle, arena.Alien);
        var (_, memory) = Hold(arena, ClassicAiMemory.Combat);
        memory.AttackAction.Waypoints.AddRange([At(11, 10), At(12, 10)]);
        var moves = new Moves { On = (name, mind) => (mind.AttackAction.Type, mind.AttackAction.Target) = name == "Attack" ? (BattleActionType.Launch, At(10, 10)) : (mind.AttackAction.Type, mind.AttackAction.Target) };
        var launch = new BattleAiAction(arena.Alien, 1);
        launch.Waypoints.Add(At(1, 1));
        arena.Battle.Random = new ScriptedDraws(100);
        new ClassicAiDecider(moves).Think(arena.Battle, launch);
        Assert.Equal((BattleActionType.Launch, false), (launch.Type, launch.Kneel));
        Assert.Equal([At(11, 10), At(12, 10)], launch.Waypoints);

        // Kneeling needs an armor that allows it (an alien's does not by default).
        foreach (var (type, allows, kneels) in new[]
        {
            (BattleActionType.AimedShot, true, true), (BattleActionType.AutoShot, true, true), (BattleActionType.SnapShot, true, false), (BattleActionType.AimedShot, false, false),
        })
        {
            var duel = Build(alienExtra: allows ? "    allowsKneeling: true\n" : "");
            GunFor(duel.Battle, duel.Alien);
            Hold(duel, ClassicAiMemory.Combat);
            var shot = new Moves { On = (name, mind) => (mind.AttackAction.Type, mind.AttackAction.Target) = name == "Attack" ? (type, At(10, 10)) : (mind.AttackAction.Type, mind.AttackAction.Target) };
            var action = Think(duel, shot, 1, 100);
            Assert.Equal((type, kneels), (action.Type, action.Kneel));
        }
    }

    [Fact]
    public void AnAmbushFacesWhereTheTargetWillAppearEndsTheTurnAndKneels()
    {
        var arena = Build(alienExtra: "    allowsKneeling: true\n");
        GunFor(arena.Battle, arena.Alien);
        Hold(arena, ClassicAiMemory.Ambush);
        var moves = new Moves
        {
            On = (name, mind) =>
            {
                // The ambush is lined up, so the mode stands; the walk goes elsewhere.
                if (name != "Attack") return;
                (mind.AmbushTimeUnits, mind.AmbushAction.Type, mind.AmbushAction.Target, mind.AmbushAction.FinalFacing) = (10, BattleActionType.Walk, At(13, 10), 5);
            },
        };
        var action = Think(arena, moves, 1, 100);
        Assert.Equal((BattleActionType.Walk, At(13, 10), 5, true, true), (action.Type, action.Target, action.FinalFacing, action.FinalAction, action.Kneel));
        Assert.Equal(ClassicAiMemory.Ambush, arena.Alien.Ai!.Mode);
        // The walk moved the unit: the ambush must be found again.
        Assert.Equal(0, arena.Alien.Ai.Classic!.AmbushTimeUnits);
    }

    [Fact]
    public void AnEscapeWalksAwayEndsTheTurnAndHides()
    {
        var arena = Build();
        GunFor(arena.Battle, arena.Alien);
        Spot(arena.Soldier);
        Hold(arena, ClassicAiMemory.Escape);
        var moves = new Moves
        {
            On = (name, mind) =>
            {
                if (name == "Escape") (mind.EscapeTimeUnits, mind.EscapeAction.Type, mind.EscapeAction.Target) = (9, BattleActionType.Walk, At(20, 10));
            },
        };
        var action = Think(arena, moves, 1, 100);
        Assert.Equal((BattleActionType.Walk, At(20, 10), true, true, true), (action.Type, action.Target, action.FinalAction, action.Desperate, arena.Alien.IsHiding));
        Assert.Equal(["Escape", "Ambush", "Attack", "Patrol"], moves.Calls);
    }

    [Fact]
    public void APatrolReservesTheShotOfTheUnitsAggressionAndTakesThePatrolAction()
    {
        foreach (var (aggression, reserve) in new[]
        {
            (0, BattleActionType.AimedShot), (1, BattleActionType.AutoShot), (2, BattleActionType.SnapShot), (3, BattleActionType.None),
        })
        {
            var arena = Build();
            GunFor(arena.Battle, arena.Alien);
            Hold(arena, ClassicAiMemory.Patrol);
            arena.Alien.Aggression = aggression;
            var moves = new Moves { On = (name, mind) => (mind.PatrolAction.Type, mind.PatrolAction.Target) = name == "Patrol" ? (BattleActionType.Walk, At(14, 10)) : (mind.PatrolAction.Type, mind.PatrolAction.Target) };
            var action = Think(arena, moves, 1, 100);
            Assert.Equal((BattleActionType.Walk, At(14, 10), reserve), (action.Type, action.Target, arena.Alien.Ai!.Reserve));
        }
        // Without a firearm there is no reserve, and a stale one is cleared.
        var bare = Build();
        Hold(bare, ClassicAiMemory.Patrol);
        bare.Alien.Ai!.Reserve = BattleActionType.AimedShot;
        Think(bare, new Moves(), 1, 100);
        Assert.Equal(BattleActionType.None, bare.Alien.Ai.Reserve);
    }

    [Fact]
    public void ThePatrolModeEvaluatesWhenSomethingIsKnownOrByAnInOneTenChanceAndAPickedUpWeaponAlwaysDoes()
    {
        // A percentage roll of 9 evaluates, one of 10 does not; the evaluation's own draw follows.
        foreach (var (roll, draws) in new[] { (9, 2), (10, 1) })
        {
            var arena = Build();
            Hold(arena, ClassicAiMemory.Patrol);
            Think(arena, new Moves(), 1, roll);
            Assert.Equal(draws, ((ScriptedDraws)arena.Battle.Random).Calls.Count);
        }
        // Something known evaluates without the roll (the draw is the decision's); so does a picked up weapon, once.
        var known = Build();
        Spot(known.Soldier);
        Hold(known, ClassicAiMemory.Patrol);
        Think(known, new Moves(), 1, 100);
        Assert.Single(((ScriptedDraws)known.Battle.Random).Calls);
        var picked = Build();
        var (ai, _) = Hold(picked, ClassicAiMemory.Combat);
        ai.WeaponPickedUp = true;
        Think(picked, new Moves { On = (_, mind) => mind.AttackAction.Type = BattleActionType.Walk }, 1);
        Assert.False(ai.WeaponPickedUp);
        Assert.Single(((ScriptedDraws)picked.Battle.Random).Calls);
        // Combat does not evaluate with an attack set up, a weak unit does.
        var strong = Build();
        Hold(strong, ClassicAiMemory.Combat);
        Think(strong, new Moves { On = (_, mind) => mind.AttackAction.Type = BattleActionType.Walk }, 1);
        Assert.Empty(((ScriptedDraws)strong.Battle.Random).Calls);
        var weak = Build();
        weak.Alien.Health = 50;
        Hold(weak, ClassicAiMemory.Combat);
        Think(weak, new Moves { On = (_, mind) => mind.AttackAction.Type = BattleActionType.Walk }, 1);
        Assert.Single(((ScriptedDraws)weak.Battle.Random).Calls);
        // The cheating aliens evaluate outside combat.
        var cheat = Build();
        cheat.Battle.IsCheating = true;
        Spot(cheat.Soldier);
        Hold(cheat, ClassicAiMemory.Patrol);
        Think(cheat, new Moves { FirePoint = true }, 1, 100);
        Assert.Equal(ClassicAiMemory.Combat, cheat.Alien.Ai!.Mode);
    }

    [Fact]
    public void APsiAttackSetUpIsTheActionOnceAndDelaysAreKept()
    {
        var arena = Build();
        var gun = GunFor(arena.Battle, arena.Alien);
        Hold(arena, ClassicAiMemory.Patrol);
        var moves = new Moves { On = (name, mind) => (mind.PsiAction.Type, mind.PsiAction.Target, mind.PsiAction.Weapon) = name == "Attack" ? (BattleActionType.Panic, At(10, 10), gun) : (mind.PsiAction.Type, mind.PsiAction.Target, mind.PsiAction.Weapon) };
        var action = Think(arena, moves, 4, 100);
        var memory = arena.Alien.Ai!.Classic!;
        Assert.Equal((BattleActionType.Panic, At(10, 10), gun, 3, true), (action.Type, action.Target, action.Weapon, action.Number, memory.DidPsi));
        Assert.Empty(((ScriptedDraws)arena.Battle.Random).Calls);
        // The next think has done its psi: it goes on to the mode, patrol.
        var next = Think(arena, moves, 3, 100);
        Assert.Equal((false, 3, BattleActionType.None), (memory.DidPsi, next.Number, next.Type));

        // The weapon's use delay has not passed on turn 1.
        var slow = Build(gun: Shots + "\nai: {useDelay: 5}");
        var slowGun = GunFor(slow.Battle, slow.Alien);
        Hold(slow, ClassicAiMemory.Patrol);
        var late = Think(slow, new Moves { On = (name, mind) => (mind.PsiAction.Type, mind.PsiAction.Weapon) = name == "Attack" ? (BattleActionType.Panic, slowGun) : (mind.PsiAction.Type, mind.PsiAction.Weapon) }, 4, 100);
        Assert.NotEqual(BattleActionType.Panic, late.Type);
        Assert.Equal(4, late.Number);
        Assert.False(slow.Alien.Ai!.Classic!.DidPsi);
    }

    [Fact]
    public void TheEscapeAndAmbushStartOverWithEachOfTheAisTurnsAndTheClassicAiRefusesTheBrutalUnitsAndPatrolsTheLeeroyJenkinsOnes()
    {
        var arena = Build();
        arena.Alien.Ai = new BattleAiState(BattleFaction.Hostile, arena.Alien.TimeUnits) { Classic = new ClassicAiMemory(arena.Alien) { EscapeTimeUnits = 4, AmbushTimeUnits = 6 } };
        arena.Battle.AiDecider = new IdleDecider();
        Assert.DoesNotContain(arena.Campaign.Execute(new EndTurn(arena.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
        Assert.Equal((0, 0), (arena.Alien.Ai.Classic!.EscapeTimeUnits, arena.Alien.Ai.Classic.AmbushTimeUnits));

        var brutal = Build();
        brutal.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = true } };
        Assert.Contains("brutal", Assert.Throws<InvalidOperationException>(() => Think(brutal, new Moves())).Message, StringComparison.Ordinal);

        var leeroy = Build(unitExtra: "    isLeeroyJenkins: true\n");
        Assert.True(leeroy.Alien.UnitRule!.IsLeeroyJenkins);
        // The Leeroy Jenkins unit (S20) charges or patrols and sets up nothing else; with no weapon to strike with it patrols.
        var leeroyMoves = new Moves();
        Think(leeroy, leeroyMoves);
        Assert.Equal(["Patrol"], leeroyMoves.Calls);
        Assert.False(Build().Alien.UnitRule!.IsLeeroyJenkins);
    }

    // ---- closing the audit's findings ----

    /// <summary>A campaign link with a difficulty and, when <paramref name="leeroy"/> is given, a soldier of that Leeroy Jenkins flag (every soldier ID resolves to it); none otherwise.</summary>
    private sealed class FlagLink(int difficulty, bool? leeroy) : IBattleCampaignLink
    {
        public int MissionCount => 0;

        public int Difficulty => difficulty;

        public BattleSoldierDescription? DescribeSoldier(int soldierId) => null;

        public BattleSoldier? SoldierOf(int soldierId) => leeroy is { } flag
            ? new BattleSoldier("STR_SOLDIER", new SoldierPersonalState("Test", "", 0, 1, 3, 2, "STR_NONE_UC", new Dictionary<string, short>(), new Dictionary<string, short>()) { IsLeeroyJenkins = flag })
            : null;

        public void KillSoldier(int soldierId, BattleUnitKillSnapshot cause)
        {
        }
    }

    /// <summary>One think of any unit, in the mode held with a route.</summary>
    private static BattleAiAction ThinkAs(Arena arena, BattleUnit unit, Moves moves, int mode)
    {
        var ai = unit.Ai ??= new BattleAiState(unit.OriginalFaction, unit.TimeUnits);
        (ai.Mode, ai.ToNode) = (mode, 0);
        arena.Battle.Random = new ScriptedDraws(100);
        var action = new BattleAiAction(unit, 1);
        new ClassicAiDecider(moves).Think(arena.Battle, action);
        return action;
    }

    private static Moves EscapeSetUp() => new() { On = (name, memory) => memory.EscapeTimeUnits += name == "Escape" ? 7 : 0 };

    [Fact]
    public void ASoldiersLeeroyJenkinsFlagComesFromTheCampaignAndIsTrueByDefaultAndWhenUnknown()
    {
        foreach (var (flag, refuses) in new (bool? Flag, bool Refuses)[] { (true, true), (null, true), (false, false) })
        {
            var arena = Build();
            arena.Battle.CampaignLink = new FlagLink(0, flag);
            var moves = new Moves();
            if (refuses)
            {
                ThinkAs(arena, arena.Soldier, moves, ClassicAiMemory.Patrol);
                Assert.Equal(["Patrol"], moves.Calls);
            }
            else
            {
                ThinkAs(arena, arena.Soldier, moves, ClassicAiMemory.Patrol);
                Assert.Contains("Attack", moves.Calls);
            }
        }
    }

    [Fact]
    public void TheClassicAiNeverKneelsAUnitWhoseArmorDoesNotSayItMayEvenASoldier()
    {
        foreach (var mode in new[] { ClassicAiMemory.Combat, ClassicAiMemory.Ambush })
        {
            var arena = Build();
            arena.Battle.CampaignLink = new FlagLink(0, false);
            GunFor(arena.Battle, arena.Soldier);
            // The soldier default, which the AI's call (allowsKneeling(false)) does not use.
            Assert.True(arena.Battle.AllowsKneeling(arena.Soldier));
            var moves = new Moves
            {
                On = (name, mind) =>
                {
                    if (name != "Attack") return;
                    (mind.AttackAction.Type, mind.AttackAction.Target) = (BattleActionType.AimedShot, At(15, 10));
                    (mind.AmbushTimeUnits, mind.AmbushAction.Type, mind.AmbushAction.Target) = (10, BattleActionType.Walk, At(11, 10));
                },
            };
            var action = ThinkAs(arena, arena.Soldier, moves, mode);
            Assert.Equal(mode == ClassicAiMemory.Combat ? BattleActionType.AimedShot : BattleActionType.Walk, action.Type);
            Assert.False(action.Kneel);
        }
    }

    [Fact]
    public void TheModeHeldRaisesItsOddsByATenthAndTheAmbushOddsInCombatModeByHalfAgain()
    {
        // The spotted-by-two unit (patrol mode: escape 6, combat 28, sum 34) in combat mode: combat 24 x 1.1 = 26, spotters 5 x 26 x 22 / 100 = 28, seen 10 x 28 x 11 / 100 = 30; escape 6: 36.
        var combat = Build();
        Spot(combat.Soldier);
        Prepare(combat, 1, 1, 2, ClassicAiMemory.Combat, rifle: true);
        Assert.Equal((1, 36), Evaluate(combat, EscapeSetUp(), 1).Decision);
        // In escape mode with 30 of 60 time units (escape 15): 15 x 1.1 = 16, spotters 10 x 16 x 12 / 100 = 19; combat 28 as in patrol mode: 47.
        var escape = Build();
        Spot(escape.Soldier);
        escape.Alien.TimeUnits = 30;
        Prepare(escape, 1, 1, 2, ClassicAiMemory.Escape, rifle: true);
        Assert.Equal((1, 47), Evaluate(escape, EscapeSetUp(), 1).Decision);
        // In combat mode with an ambush lined up and nobody spotting: patrol 15; ambush 12 x 1.1 (aggression) = 13 x 1.5 = 19 x 1.7 = 32; escape 5 / 2 = 2; combat 26 and seen 28: 77.
        var lined = Build();
        Spot(lined.Soldier);
        var (_, memory) = Prepare(lined, 1, 1, 0, ClassicAiMemory.Combat, rifle: true);
        memory.AmbushTimeUnits = 10;
        Assert.Equal((1, 77), Evaluate(lined, new Moves(), 1).Decision);
    }

    [Fact]
    public void OnlyTheHostileSidesOddsDropWithNothingKnownOrAnEscapeAboveHalfItsTimeUnitsAndTwoKnownEnemiesAreNoBonus()
    {
        // Seen 1, an escape lined up (none is set up), a rifle: patrol 15 x 1.1 = 16; escape 5 / 2 = 2; combat 24 and seen 26: 44; with two known no 1.2: 20 and 22: 40.
        foreach (var (known, sum) in new[] { (1, 44), (2, 40) })
        {
            var arena = Build();
            Spot(arena.Soldier);
            var (_, memory) = Prepare(arena, known, 1, 0, rifle: true);
            memory.EscapeTimeUnits = 5;
            Assert.Equal((1, sum), Evaluate(arena, new Moves(), 1).Decision);
        }
        // A civilian keeps the full escape of 15 (7 halved), and with nothing known its combat of 20 and patrol 33: 60; knowing one: 16 + 7 + 26 = 49.
        foreach (var (known, visible, sum) in new[] { (1, 1, 49), (0, 0, 60) })
        {
            var arena = Build();
            Spot(arena.Soldier);
            arena.Alien.Faction = BattleFaction.Neutral;
            var (_, memory) = Prepare(arena, known, visible, 0, rifle: true);
            memory.EscapeTimeUnits = 5;
            Assert.Equal((1, sum), Evaluate(arena, new Moves(), 1).Decision);
        }
    }

    /// <summary>Whether a think of the alien holding the mode (with the ambush's time units) evaluates it again, which draws the decision.</summary>
    private static bool Reevaluates(Arena arena, int mode, int ambushTimeUnits = 0)
    {
        var (_, memory) = Hold(arena, mode);
        memory.AmbushTimeUnits = ambushTimeUnits;
        Think(arena, new Moves(), 1, 100);
        return ((ScriptedDraws)arena.Battle.Random).Calls.Count > 0;
    }

    [Fact]
    public void AnAmbushIsEvaluatedAgainWithoutARifleWithoutAnAmbushLinedUpOrWithAnEnemyInSight()
    {
        var armed = Build();
        GunFor(armed.Battle, armed.Alien);
        Assert.False(Reevaluates(armed, ClassicAiMemory.Ambush, 10));
        Assert.True(Reevaluates(Build(), ClassicAiMemory.Ambush, 10));
        var unlined = Build();
        GunFor(unlined.Battle, unlined.Alien);
        Assert.True(Reevaluates(unlined, ClassicAiMemory.Ambush));
        var seen = Build();
        GunFor(seen.Battle, seen.Alien);
        Spot(seen.Soldier);
        Assert.True(Reevaluates(seen, ClassicAiMemory.Ambush, 10));
    }

    [Fact]
    public void AnEscapeIsEvaluatedAgainWhenNothingSpotsOrIsKnownOrMoreThanTwoSpot()
    {
        var spotted = Build();
        Spot(spotted.Soldier);
        Assert.False(Reevaluates(spotted, ClassicAiMemory.Escape));
        Assert.True(Reevaluates(Build(), ClassicAiMemory.Escape));
        // Spotted but not known: the soldier stands on a danger tile, which only the known count leaves out.
        var hidden = Build();
        Spot(hidden.Soldier);
        hidden.Map.SetDangerous(hidden.Tile(10, 10), true);
        Assert.True(Reevaluates(hidden, ClassicAiMemory.Escape));
        // Two spot it: no change; three do.
        foreach (var (extras, expected) in new[] { (1, false), (2, true) })
        {
            var arena = Build();
            Spot(arena.Soldier);
            for (var i = 0; i < extras; i++) Spot(Extra(arena, 970 + i, BattleFaction.Player, 10, i == 0 ? 12 : 8));
            Assert.Equal(extras + 1, arena.Battle.AiSpottingUnits(arena.Alien, arena.Alien.RequiredPosition));
            Assert.Equal(expected, Reevaluates(arena, ClassicAiMemory.Escape));
        }
    }

    [Fact]
    public void AWeaponTheUnitCannotUseYetIsNoWeaponAndTheThinkTakesTheCampaignsDifficultyAndTheActionNumber()
    {
        var arena = Build(gun: Shots + "\nai: {useDelay: 5}");
        GunFor(arena.Battle, arena.Alien);
        arena.Battle.CampaignLink = new FlagLink(3, null);
        Hold(arena, ClassicAiMemory.Patrol);
        var action = Think(arena, new Moves(), 3, 100);
        var memory = arena.Alien.Ai!.Classic!;
        Assert.Null(action.Weapon);
        Assert.NotNull(memory.AttackAction.Weapon);
        Assert.Equal((false, false), (memory.Rifle, memory.Blaster));
        Assert.Empty(memory.ReachableWithAttack);
        Assert.Equal((arena.Rules.Campaign.Interception.DifficultyCoefficient(3), 3, 3), (memory.Difficulty, memory.AttackAction.Number, memory.EscapeAction.Number));
        Assert.NotEqual(arena.Rules.Campaign.Interception.DifficultyCoefficient(0), memory.Difficulty);
    }

    private static void AssertReachWithAttack(Arena arena, BattleItem weapon, BattleActionType expected, BattleActionType other)
    {
        List<int> Reach(BattleActionType type) =>
            [.. new BattlePathfinder(arena.Battle, arena.Rules).FindReachable(arena.Alien, BattleActionCost.For(arena.Rules, type, arena.Alien, weapon), out _)];
        var memory = arena.Alien.Ai!.Classic!;
        Assert.Equal(Reach(expected), memory.ReachableWithAttack);
        Assert.NotEqual(Reach(other), memory.ReachableWithAttack);
        Assert.NotEqual(memory.Reachable, memory.ReachableWithAttack);
    }

    [Fact]
    public void TheTilesReachableWithTheAttackKeepBackTheCostOfTheSnapShotTheAimedShotOrTheHit()
    {
        var rifle = Build(gun: "tuAuto: 20\ntuSnap: 20\ntuAimed: 50\nconfAuto: {shots: 3}\naccuracyAuto: 100\naccuracySnap: 100\naccuracyAimed: 100");
        var gun = GunFor(rifle.Battle, rifle.Alien);
        Hold(rifle, ClassicAiMemory.Patrol);
        Think(rifle, new Moves(), 1, 100);
        AssertReachWithAttack(rifle, gun, BattleActionType.SnapShot, BattleActionType.AimedShot);

        var blaster = Build(gun: "tuSnap: 20\ncostAimed: {time: 50}\naccuracyAimed: 100\nwaypoints: 3", clip: "power: 40\ndamageType: 2\ndamageAlter: {RandomType: 3}");
        var launcher = GunFor(blaster.Battle, blaster.Alien);
        Hold(blaster, ClassicAiMemory.Patrol);
        Think(blaster, new Moves(), 1, 100);
        Assert.True(blaster.Alien.Ai!.Classic!.Blaster);
        AssertReachWithAttack(blaster, launcher, BattleActionType.AimedShot, BattleActionType.SnapShot);

        var melee = Build(more: static rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", "- type: STAB\n    battleType: 3\n    clipSize: -1\n    tuMelee: 50\n  - type: GRENADE\n    battleType: 4\n    weight: 1"));
        var stab = new BattleItem(melee.Battle.TakeItemId(), "STAB") { OwnerUnitId = melee.Alien.Id, Slot = "STR_RIGHT_HAND" };
        melee.Battle.AddItem(stab);
        Hold(melee, ClassicAiMemory.Patrol);
        Think(melee, new Moves(), 1, 100);
        AssertReachWithAttack(melee, stab, BattleActionType.Hit, BattleActionType.SnapShot);
    }

    // ---- S20: dont_think and the charge ----

    private const string StabRule = "- type: STAB\n    battleType: 3\n    clipSize: -1\n    tuMelee: 50\n  - type: GRENADE\n    battleType: 4\n    weight: 1";

    /// <summary>The Leeroy Jenkins alien with a melee weapon in its hand (with the rule's extra lines), the soldier at (10, 10) and the alien at (15, 10).</summary>
    private static (Arena Arena, ClassicAiMemory Memory) Leeroy(string stab = "", bool weapon = true, bool leeroy = true, bool run = true)
    {
        var rule = stab.Length == 0 ? StabRule : StabRule.Replace("tuMelee: 50", "tuMelee: 50\n    " + stab, StringComparison.Ordinal);
        var arena = Build(unitExtra: leeroy ? "    isLeeroyJenkins: true\n" : "", alienExtra: run ? "    allowsRunning: true\n" : "", more: rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", rule));
        if (weapon)
        {
            var blade = new BattleItem(arena.Battle.TakeItemId(), "STAB") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND" };
            blade.AmmoSlots[0] = blade.Id;
            arena.Battle.AddItem(blade);
        }
        Spot(arena.Soldier);
        return (arena, Mind(arena.Alien).Memory);
    }

    [Fact]
    public void ALeeroyJenkinsUnitWithAMeleeWeaponChargesTheNearestEnemyAtARunAndSetsNoOtherMove()
    {
        var (arena, memory) = Leeroy();
        var moves = new Moves();
        var action = Think(arena, moves);
        // It runs (its armor allows and its energy is over 40 percent) to the first tile next to the soldier along a shortest path (the north-east one, the first the scan finds); no escape, ambush, attack or patrol is set up.
        Assert.Equal((BattleActionType.Walk, true, At(11, 9)), (action.Type, action.Run, action.Target));
        Assert.Equal(arena.Soldier, arena.Alien.Charging);
        Assert.True(memory.Melee);
        Assert.Empty(moves.Calls);

        // Tired (24 energy is 40 percent of 60 and not over it): it walks.
        var (tired, _) = Leeroy();
        tired.Alien.Energy = 24;
        var walk = Think(tired, new Moves());
        Assert.Equal((BattleActionType.Walk, false, At(11, 9)), (walk.Type, walk.Run, walk.Target));

        // Its armor does not allow running (the reference asks with a default of no): it walks.
        var (heavy, _) = Leeroy(run: false);
        Assert.False(Think(heavy, new Moves()).Run);
        Assert.Equal(tired.Soldier, tired.Alien.Charging);
    }

    [Fact]
    public void ALeeroyJenkinsUnitNextToItsEnemyStrikesAtOnceAndChargesNoOne()
    {
        var (arena, _) = Leeroy();
        arena.Stand(arena.Alien, 11, 10, 6);
        var action = Think(arena, new Moves());
        Assert.Equal((BattleActionType.Hit, arena.Soldier.RequiredPosition), (action.Type, action.Target));
        Assert.Null(arena.Alien.Charging);
    }

    [Fact]
    public void ALeeroyJenkinsUnitThatCannotUseItsMeleeWeaponOrSeesNoOneOrFindsNoPlacePatrolsWithNoChargeAndNoReserve()
    {
        // No melee weapon, a weapon that is not used yet (the mod's delay is the turn 3), no enemy to charge: a patrol and nothing else.
        var bare = Leeroy(weapon: false);
        var late = Leeroy("ai: {useDelay: 3}");
        var blind = Leeroy();
        blind.Arena.Soldier.Status = BattleUnitStatus.Dead;
        foreach (var (arena, memory) in new[] { bare, late, blind })
        {
            var (ai, _) = Mind(arena.Alien);
            (ai.Reserve, arena.Alien.Charging) = (BattleActionType.AimedShot, arena.Soldier);
            var moves = new Moves { On = (name, mind) => mind.PatrolAction.Type = BattleActionType.Walk };
            var action = Think(arena, moves);
            Assert.True(moves.Calls.Count == 1, $"case {Array.IndexOf(new[] { bare, late, blind }, (arena, memory))} calls {string.Join(",", moves.Calls)} action {action.Type}");
            Assert.Equal((BattleActionType.Walk, BattleActionType.None), (action.Type, ai.Reserve));
            Assert.Null(arena.Alien.Charging);
            Assert.False(memory.Melee && ReferenceEquals(arena, late.Arena));
        }
        // The delayed weapon is used from its turn.
        late.Arena.Battle.Turn = 3;
        var charge = Think(late.Arena, new Moves());
        Assert.Equal(BattleActionType.Walk, charge.Type);
        Assert.Equal(late.Arena.Soldier, late.Arena.Alien.Charging);
    }

    [Fact]
    public void ALeeroyJenkinsUnitThatCannotReachTheTileNextToItsTargetDoesNotChargeIt()
    {
        // The soldier is walled in by dangers nobody checks for a charge and by no path at all: a wall of the four sides.
        var (arena, _) = Leeroy();
        var id = 970;
        foreach (var (x, y) in new[] { (9, 9), (10, 9), (11, 9), (9, 10), (11, 10), (9, 11), (10, 11), (11, 11) })
            Extra(arena, id++, BattleFaction.Hostile, x, y);
        var moves = new Moves();
        var action = Think(arena, moves);
        Assert.NotEqual(BattleActionType.Walk, action.Type);
        Assert.Null(arena.Alien.Charging);
    }

    [Fact]
    public void ALeeroyJenkinsUnitChargesTheNearestOfSeveralEnemiesAndChargesEvenWhenItCannotPayForTheHit()
    {
        // The soldier (listed first) is five tiles away, another X-COM unit three: the nearer one is charged.
        var (arena, _) = Leeroy();
        var near = Extra(arena, 960, BattleFaction.Player, 12, 10);
        Spot(near);
        var action = Think(arena, new Moves());
        Assert.Equal((BattleActionType.Walk, near), (action.Type, arena.Alien.Charging));
        Assert.Equal(near.RequiredPosition.X + 1, action.Target.X);

        // No time units: the walk is still set (a charge asks for none), and the charge is kept.
        var (broke, _) = Leeroy();
        broke.Alien.TimeUnits = 0;
        var broken = Think(broke, new Moves());
        Assert.Equal((BattleActionType.Walk, broke.Soldier), (broken.Type, broke.Alien.Charging));
    }

    [Fact]
    public void TheChargeLoopTakesValidTargetsTheUnitDoesNotSeeWhereTheNearestTargetSearchDoesNot()
    {
        // A wall on the row between the alien (15, 10) and both X-COM units hides them; the target search counts what it sees, the charge does not look.
        var (arena, memory) = Leeroy();
        var near = Extra(arena, 960, BattleFaction.Player, 12, 10);
        Spot(near);
        arena.Put(14, 10, 0, BattleTilePart.ObjectPart, Wall);
        Assert.Equal(0, arena.Battle.SelectNearestTargetLeeroy(arena.Alien, memory, false));
        Assert.Null(memory.AggroTarget);
        arena.Battle.MeleeActionLeeroy(arena.Alien, memory, false);
        Assert.Equal((BattleActionType.Walk, near), (memory.AttackAction.Type, arena.Alien.Charging));
        Assert.Equal(near, memory.AggroTarget);
    }

    [Fact]
    public void AnEnemyNextToALeeroyJenkinsUnitIsChargedWithNoSearchForAPointToStrikeFrom()
    {
        // The alien stands next to the soldier and every other tile around the soldier is held, so no point is found for it; as it is next to the unit it is taken all the same and hit.
        var (arena, memory) = Leeroy();
        arena.Stand(arena.Alien, 11, 10, 6);
        var id = 970;
        foreach (var (x, y) in new[] { (9, 9), (10, 9), (11, 9), (9, 10), (9, 11), (10, 11), (11, 11) })
            Extra(arena, id++, BattleFaction.Hostile, x, y);
        Assert.False(arena.Battle.SelectPointNearTargetLeeroy(arena.Alien, memory, arena.Soldier, false));
        memory.AggroTarget = null;
        arena.Battle.MeleeActionLeeroy(arena.Alien, memory, false);
        Assert.Equal(arena.Soldier, arena.Alien.Charging);
        Assert.Equal((BattleActionType.Hit, arena.Soldier), (memory.AttackAction.Type, memory.AggroTarget));
    }

    [Fact]
    public void ThinkClearsAChargeOnATargetThatIsOutAndTheMovesThatAreNotCombatClearItToo()
    {
        // The target died: the charge is cleared after the counts (the Leeroy unit then has no one to charge).
        var (dead, _) = Leeroy();
        dead.Alien.Charging = dead.Soldier;
        dead.Soldier.Status = BattleUnitStatus.Dead;
        Think(dead, new Moves());
        Assert.Null(dead.Alien.Charging);

        // A unit that is not Leeroy Jenkins loses it in a patrol, an ambush or an escape.
        foreach (var mode in new[] { ClassicAiMemory.Patrol, ClassicAiMemory.Ambush, ClassicAiMemory.Escape })
        {
            var arena = Build();
            // (Each mode as a think leaves it unchanged: the ambush has a rifle and a lined up ambush, the escape is spotted, the patrol holds its route.)
            if (mode == ClassicAiMemory.Ambush) GunFor(arena.Battle, arena.Alien);
            if (mode == ClassicAiMemory.Escape) Spot(arena.Soldier);
            var (_, memory) = Hold(arena, mode);
            memory.AmbushTimeUnits = 10;
            arena.Alien.Charging = arena.Soldier;
            Think(arena, new Moves(), 1, 100);
            Assert.True(arena.Alien.Charging is null, $"mode {mode}");
        }

        // In combat it is kept while the attack walks.
        var combat = Build();
        Spot(combat.Soldier);
        Hold(combat, ClassicAiMemory.Combat);
        combat.Alien.Charging = combat.Soldier;
        Think(combat, new Moves { On = (_, mind) => mind.AttackAction.Type = BattleActionType.Walk }, 1, 100);
        Assert.Equal(combat.Soldier, combat.Alien.Charging);

        // A unit in combat whose attack walks is not cleared by the mode, so a charge on a target that is out is cleared by the think alone.
        var corpse = Build();
        Spot(corpse.Soldier);
        Hold(corpse, ClassicAiMemory.Combat);
        var fallen = Extra(corpse, 960, BattleFaction.Player, 20, 20);
        fallen.Status = BattleUnitStatus.Dead;
        corpse.Alien.Charging = fallen;
        Think(corpse, new Moves { On = (_, mind) => mind.AttackAction.Type = BattleActionType.Walk }, 1, 100);
        Assert.Null(corpse.Alien.Charging);
    }

    [Fact]
    public void AChargingUnitKeepsToCombatWhileItsAttackHasSomethingToDoAndHasFewerEscapeOddsWhenItDoesNot()
    {
        // The attack walks (it is not a rethink): combat with no draw at all.
        var arena = Build();
        Spot(arena.Soldier);
        var (ai, memory) = Prepare(arena, 1, 1, 2, rifle: true);
        arena.Alien.Charging = arena.Soldier;
        memory.AttackAction.Type = BattleActionType.Walk;
        var scripted = new ScriptedDraws();
        arena.Battle.Random = scripted;
        arena.Battle.EvaluateAiMode(arena.Alien, ai, memory, new Moves());
        Assert.Equal((ClassicAiMemory.Combat, 0), (ai.Mode, scripted.Calls.Count));

        // A rethink evaluates: with under half its time units the unit's escape odds are 15 (5 when it charges), and combat is enforced on the result.
        var escape = Build();
        escape.Alien.TimeUnits = 20;
        Spot(escape.Soldier);
        Prepare(escape, 1, 1, 2, rifle: true);
        var moves = new Moves { On = (name, mind) => mind.EscapeTimeUnits += name == "Escape" ? 7 : 0 };
        var plain = Evaluate(escape, moves, 1);
        Assert.Equal(ClassicAiMemory.Escape, plain.Mode);

        var charging = Build();
        charging.Alien.TimeUnits = 20;
        Spot(charging.Soldier);
        var (chargingAi, chargingMemory) = Prepare(charging, 1, 1, 2, rifle: true);
        charging.Alien.Charging = charging.Soldier;
        chargingMemory.AttackAction.Type = BattleActionType.Rethink;
        var result = Evaluate(charging, new Moves { On = moves.On }, 1);
        Assert.True(result.Decision.Maximum < plain.Decision.Maximum, $"{result.Decision} {plain.Decision}");
        Assert.NotEqual(ClassicAiMemory.Escape, chargingAi.Mode);
    }

    private sealed class IdleDecider : IBattleAiDecider
    {
        public void Think(BattleState battle, BattleAiAction action) => action.Target = action.Actor.RequiredPosition;
    }
}
