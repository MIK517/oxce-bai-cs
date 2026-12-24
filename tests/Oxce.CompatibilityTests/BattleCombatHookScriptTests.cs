using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleTestTerrain;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S4: the const combat hooks bound to scripts (<c>reactionWeaponAction</c>, <c>reactionUnitAction</c>, <c>reactionUnitReaction</c>,
/// <c>aiCalculateTargetWeight</c>, <c>awardExperience</c>, <c>tryMeleeAttackItem</c> and <c>tryMeleeAttackUnit</c>, <c>tryPsiAttackItem</c> and <c>tryPsiAttackUnit</c>):
/// the parser's inputs, the item's script that replaces the default roll and draws from the battle's stream, the global events around the default, the unit scripts on
/// the result, a reaction's original target and move type, and no change with no script.
/// </summary>
public sealed class BattleCombatHookScriptTests
{
    private const string Butt = "meleePower: 30\ncostMelee: {time: 20}\naccuracyMelee: 100\nmeleeType: 1\nmeleeAlter: {RandomType: 3}";
    private const string Amp = "- type: GUN\n    battleType: 9\n    weight: 1\n    accuracyMindControl: 30\n    accuracyPanic: 30\n    accuracyUse: 30\n    costMindControl: {time: 25}\n    costPanic: {time: 20}";

    /// <summary>A script of the item (the lines of a <c>Duel</c> gun or an amp), the body on one line.</summary>
    private static string ItemScript(string parser, string body) => $"\nscripts:\n  {parser}: |\n    {body}\n";

    /// <summary>The psi amp with a script of its own: the amp replaces a whole item block of the rules, so its lines carry the block's indent.</summary>
    private static string AmpScript(string parser, string body) => Amp + ItemScript(parser, body).Replace("\n", "\n    ", StringComparison.Ordinal).TrimEnd(' ');

    /// <summary>A script of an armor (the lines appended to its block).</summary>
    private static string ArmorScript(string parser, string body) => $"    scripts:\n      {parser}: |\n        {body}\n";

    private static string Event(string parser, string body) =>
        $"extended:\n  scripts:\n    {parser}:\n      - new: global-{parser}\n        offset: 1\n        code: |\n          {body}\n";

    // ---- the melee tries ----

    private static Arena Melee(string gun = Butt, string alienExtra = "", string global = "", int roll = 30, Func<string, string>? more = null)
    {
        var arena = Duel(gun: gun, alienExtra: alienExtra, global: global, more: more);
        arena.Stand(arena.Alien, 11, 10, 6);
        arena.See();
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 100, Melee = 100 };
        arena.Soldier.TimeUnits = 100;
        arena.Battle.Random = new ScriptedDraws(roll);
        Shot(arena);
        return arena;
    }

    private static BattleItem GunOf(Arena arena) => arena.Battle.InventoryOf(arena.Soldier).First(static item => item.ItemType == "GUN");

    private static int Calculate(Arena arena) =>
        arena.Battle.MeleeAttackCalculate(new BattleAttack(BattleActionType.Hit, arena.Soldier, GunOf(arena)), arena.Alien);

    private static List<(int Minimum, int Maximum, int Result)> Draws(Arena arena) => ((ScriptedDraws)arena.Battle.Random).Calls;

    [Fact]
    public void ABattleWithNoCombatScriptKeepsTheDefaultHooksAndTheNativeRoll()
    {
        var arena = Melee();
        Assert.IsType<DefaultBattleHooks>(arena.Battle.Hooks);
        Assert.False(arena.Battle.Hooks.HasItemAttackScript(GunOf(arena), psi: false));
        var recorder = new MeleeRecorder(DefaultBattleHooks.Instance);
        arena.Battle.Hooks = recorder;
        var result = Calculate(arena);
        Assert.Equal([(0, 99, 30)], Draws(arena));
        Assert.Equal(-30 + recorder.Seen.Attack - recorder.Seen.Defense + recorder.Seen.Penalty, result);
    }

    [Fact]
    public void AnItemsMeleeScriptReplacesTheDefaultRollAndDrawsNothingNatively()
    {
        var arena = Melee(Butt + ItemScript("tryMeleeAttackItem", "set melee_attack_success 42; return melee_attack_success;"));
        Assert.IsType<BattleScriptHooks>(arena.Battle.Hooks);
        Assert.Equal(42, Calculate(arena));
        Assert.Empty(Draws(arena));
    }

    [Fact]
    public void AnItemsMeleeScriptDrawsFromTheBattlesStream()
    {
        var arena = Melee(Butt + ItemScript("tryMeleeAttackItem", "var int r; random.randomRange r 0 99; set melee_attack_success r; return melee_attack_success;"), roll: 37);
        Assert.Equal(37, Calculate(arena));
        Assert.Equal([(0, 99, 37)], Draws(arena));
    }

    [Fact]
    public void AGlobalEventAroundTheDefaultScriptRunsTheDefaultRollOnce()
    {
        var plain = Melee();
        var expected = Calculate(plain);
        var arena = Melee(global: Event("tryMeleeAttackItem", "add melee_attack_success 5; return melee_attack_success;"));
        Assert.Equal(expected + 5, Calculate(arena));
        Assert.Equal([(0, 99, 30)], Draws(arena));
    }

    [Fact]
    public void TheVictimsArmorScriptRunsOnTheItemsResult()
    {
        var plain = Melee();
        var expected = Calculate(plain);
        var arena = Melee(alienExtra: ArmorScript("tryMeleeAttackUnit", "add melee_attack_success 1000; return melee_attack_success;"));
        Assert.Equal(expected + 1000, Calculate(arena));
        Assert.Equal([(0, 99, 30)], Draws(arena));
    }

    private sealed class MeleeRecorder(IBattleHooks inner) : IBattleHooks
    {
        public (int Attack, int Defense, int Arc, int Penalty) Seen { get; private set; }

        public bool HasItemAttackScript(BattleItem weapon, bool psi) => inner.HasItemAttackScript(weapon, psi);

        public int TryMeleeAttackItem(BattleState battle, in BattleAttack attack, BattleUnit victim, int attackStrength, int defenseStrength, int arc, int penalty, int result)
        {
            Seen = (attackStrength, defenseStrength, arc, penalty);
            return inner.TryMeleeAttackItem(battle, attack, victim, attackStrength, defenseStrength, arc, penalty, result);
        }
    }

    [Fact]
    public void EachInputOfTheMeleeScriptsReachesThem()
    {
        var plain = Melee();
        var recorder = new MeleeRecorder(DefaultBattleHooks.Instance);
        plain.Battle.Hooks = recorder;
        Calculate(plain);
        var (attack, defense, arc, penalty) = recorder.Seen;
        Assert.True(attack > 0);
        (string Statement, Func<Arena, int> Expected)[] cases =
        [
            ("set melee_attack_success attack_strength;", _ => attack),
            ("set melee_attack_success defense_strength;", _ => defense),
            ("set melee_attack_success arc_to_attacker;", _ => arc),
            ("set melee_attack_success defense_strength_penalty;", _ => penalty),
            ("set melee_attack_success battle_action;", _ => (int)BattleActionType.Hit),
            ("attacker.getId melee_attack_success;", a => a.Soldier.Id),
            ("victim.getId melee_attack_success;", a => a.Alien.Id),
            ("item.getId melee_attack_success;", a => GunOf(a).Id),
            ("if eq skill null; set melee_attack_success 77; end;", _ => 77),
            ("if neq rules null; if neq battle_game null; set melee_attack_success 78; end; end;", _ => 78),
        ];
        foreach (var (statement, expected) in cases)
        {
            var arena = Melee(Butt + ItemScript("tryMeleeAttackItem", statement + " return melee_attack_success;"));
            Assert.Equal(expected(arena), Calculate(arena));
            // The unit's script reads the same inputs but for the item's own: it runs on the item's result.
            if (statement.Contains("arc_to_attacker", StringComparison.Ordinal) || statement.Contains("penalty", StringComparison.Ordinal)) continue;
            var unit = Melee(alienExtra: ArmorScript("tryMeleeAttackUnit", statement + " return melee_attack_success;"));
            Assert.Equal(expected(unit), Calculate(unit));
        }
    }

    [Fact]
    public void AScriptedBattleSavedAndLoadedRunsItsMeleeScript()
    {
        var arena = Melee(Butt + ItemScript("tryMeleeAttackItem", "set melee_attack_success 42; return melee_attack_success;"));
        var restored = CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new SplitMix64RandomSource(3), TerrainFiles(Terrain));
        var loaded = Battle(restored);
        Assert.IsType<BattleScriptHooks>(loaded.Hooks);
        loaded.Random = new ScriptedDraws(30);
        var soldier = loaded.Units.Single(unit => unit.Id == arena.Soldier.Id);
        var alien = loaded.Units.Single(unit => unit.Id == arena.Alien.Id);
        var gun = loaded.InventoryOf(soldier).First(static item => item.ItemType == "GUN");
        Assert.Equal(42, loaded.MeleeAttackCalculate(new BattleAttack(BattleActionType.Hit, soldier, gun), alien));
        Assert.Empty(((ScriptedDraws)loaded.Random).Calls);
    }

    // ---- the psi tries ----

    private static (Arena Arena, BattleItem Amp) Psi(string amp = Amp, string alienExtra = "", string global = "", int roll = 10, string skills = "")
    {
        var arena = Duel(alienExtra: alienExtra, global: global, more: rules => Replaced(rules, "- type: GUN\n    battleType: 1\n    compatibleAmmo: [CLIP]\n    weight: 1", amp) + skills);
        arena.Stand(arena.Alien, 15, 10, 6);
        arena.See();
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 100, PsiSkill = 50, PsiStrength = 0 };
        arena.Soldier.SoldierPsiSkill = 50;
        arena.Soldier.TimeUnits = 100;
        arena.Battle.Random = new ScriptedDraws(roll);
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        var item2 = new BattleItem(arena.Battle.TakeItemId(), "GUN") { OwnerUnitId = arena.Soldier.Id, Slot = "STR_RIGHT_HAND" };
        arena.Battle.AddItem(item2);
        return (arena, item2);
    }

    private static int PsiCalculate(Arena arena, BattleItem amp) =>
        arena.Battle.PsiAttackCalculate(new BattleAttack(BattleActionType.Panic, arena.Soldier, amp, amp), arena.Alien);

    [Fact]
    public void AnItemsPsiScriptReplacesTheDefaultRollAndDrawsFromTheStream()
    {
        var (plain, plainAmp) = Psi();
        Assert.Equal(30 + 10 - 30 - 5, PsiCalculate(plain, plainAmp));
        Assert.Equal([(0, 55, 10)], Draws(plain));

        var (arena, amp) = Psi(AmpScript("tryPsiAttackItem", "var int r; random.randomRange r 0 55; set psi_attack_success r; add psi_attack_success 100; return psi_attack_success;"), roll: 12);
        Assert.Equal(112, PsiCalculate(arena, amp));
        Assert.Equal([(0, 55, 12)], Draws(arena));

        var (fixedResult, fixedAmp) = Psi(AmpScript("tryPsiAttackItem", "set psi_attack_success 5; return psi_attack_success;"));
        Assert.Equal(5, PsiCalculate(fixedResult, fixedAmp));
        Assert.Empty(Draws(fixedResult));
    }

    [Fact]
    public void ThePsiScriptsGetTheAttackAndTheDefenseStrengthEachUnderItsOwnName()
    {
        // The amp's panic accuracy of 50 makes the attack 50 and leaves the defense at 30, so a swap of the two is seen.
        var amp = Amp.Replace("accuracyPanic: 30", "accuracyPanic: 50", StringComparison.Ordinal);
        foreach (var (name, expected) in new[] { ("attack_strength", 50), ("defense_strength", 30) })
        {
            var (arena, item) = Psi(AmpScript("tryPsiAttackItem", $"set psi_attack_success {name}; return psi_attack_success;").Replace("accuracyPanic: 30", "accuracyPanic: 50", StringComparison.Ordinal));
            Assert.Equal(expected, PsiCalculate(arena, item));
            var (unit, unitAmp) = Psi(amp, alienExtra: ArmorScript("tryPsiAttackUnit", $"set psi_attack_success {name}; return psi_attack_success;"));
            Assert.Equal(expected, PsiCalculate(unit, unitAmp));
        }
    }

    [Fact]
    public void AGlobalEventAroundTheDefaultPsiScriptAndTheVictimsArmorScriptRunOnTheResult()
    {
        var (eventArena, eventAmp) = Psi(global: Event("tryPsiAttackItem", "add psi_attack_success 7; return psi_attack_success;"));
        Assert.Equal(30 + 10 - 30 - 5 + 7, PsiCalculate(eventArena, eventAmp));
        Assert.Equal([(0, 55, 10)], Draws(eventArena));

        var (arena, amp) = Psi(alienExtra: ArmorScript("tryPsiAttackUnit", "add psi_attack_success 1000; return psi_attack_success;"));
        Assert.Equal(30 + 10 - 30 - 5 + 1000, PsiCalculate(arena, amp));
    }

    [Fact]
    public void EachInputOfThePsiScriptsReachesThem()
    {
        (string Statement, Func<Arena, BattleItem, int> Expected)[] cases =
        [
            ("set psi_attack_success attack_strength;", (_, _) => 30),
            ("set psi_attack_success defense_strength;", (_, _) => 30),
            ("set psi_attack_success distance;", (_, _) => 80),
            ("set psi_attack_success distance_strength_reduction;", (_, _) => 5),
            ("set psi_attack_success battle_action;", (_, _) => (int)BattleActionType.Panic),
            ("attacker.getId psi_attack_success;", (a, _) => a.Soldier.Id),
            ("victim.getId psi_attack_success;", (a, _) => a.Alien.Id),
            ("item.getId psi_attack_success;", (_, m) => m.Id),
            ("if eq skill null; set psi_attack_success 77; end;", (_, _) => 77),
            ("if neq battle_game null; set psi_attack_success 78; end;", (_, _) => 78),
        ];
        foreach (var (statement, expected) in cases)
        {
            var (arena, amp) = Psi(AmpScript("tryPsiAttackItem", statement + " return psi_attack_success;"));
            Assert.Equal(expected(arena, amp), PsiCalculate(arena, amp));
            if (statement.Contains("distance", StringComparison.Ordinal)) continue;
            var (unit, unitAmp) = Psi(alienExtra: ArmorScript("tryPsiAttackUnit", statement + " return psi_attack_success;"));
            Assert.Equal(expected(unit, unitAmp), PsiCalculate(unit, unitAmp));
        }
    }

    // ---- the reactions ----

    private static Arena Reactions(string body = "return reaction_chance;", bool weapon = true)
    {
        string Edit(string rules)
        {
            rules = Replaced(rules, "  - type: SUIT\n    turnCost: 2\n", "  - type: SUIT\n    turnCost: 2\n" + ArmorScript("reactionUnitAction", body));
            rules = Replaced(rules, "  - type: SMALL_VEHICLE_ARMOR\n", "  - type: SMALL_VEHICLE_ARMOR\n" + ArmorScript("reactionUnitReaction", body));
            return weapon ? Replaced(rules, "accuracySnap: 100", "accuracySnap: 100" + ItemScript("reactionWeaponAction", body).Replace("\n", "\n    ", StringComparison.Ordinal).TrimEnd(' ')) : rules;
        }

        return BattleReactionFireTests.Make(Edit);
    }

    private static BattleReactionHookContext ContextOf(Arena arena)
    {
        var soldierGun = arena.Battle.InventoryOf(arena.Soldier).First(static item => item.ItemType == "GUN");
        var alienGun = arena.Battle.InventoryOf(arena.Alien).First(static item => item.ItemType == "GUN");
        return new BattleReactionHookContext(arena.Battle, arena.Soldier, arena.Alien, alienGun, BattleActionType.SnapShot, 3, soldierGun, BattleActionType.AimedShot, arena.Alien, 2, 5);
    }

    [Fact]
    public void EachInputOfTheReactionScriptsReachesThemAndTheChanceIsTheirOutput()
    {
        (string Statement, Func<Arena, BattleReactionHookContext, int> Expected)[] cases =
        [
            ("set reaction_chance distance;", (_, _) => 80),
            ("set reaction_chance reaction_count;", (_, _) => 3),
            ("set reaction_chance move;", (_, _) => 2),
            ("set reaction_chance arc_to_action_unit;", (_, _) => 5),
            ("if neq battle_game null; set reaction_chance 71; end;", (_, _) => 71),
            ("set reaction_chance battle_action;", (_, _) => (int)BattleActionType.AimedShot),
            ("set reaction_chance reaction_battle_action;", (_, _) => (int)BattleActionType.SnapShot),
            ("action_unit.getId reaction_chance;", (a, _) => a.Soldier.Id),
            ("reaction_unit.getId reaction_chance;", (a, _) => a.Alien.Id),
            ("action_target.getId reaction_chance;", (a, _) => a.Alien.Id),
            ("weapon.getId reaction_chance;", (_, c) => c.OriginalWeapon!.Id),
            ("reaction_weapon.getId reaction_chance;", (_, c) => c.Weapon.Id),
            ("if eq skill null; set reaction_chance 66; end;", (_, _) => 66),
        ];
        foreach (var (statement, expected) in cases)
        {
            var arena = Reactions(statement + " return reaction_chance;");
            var context = ContextOf(arena);
            var values = new BattleReactionHookValues(100, 80);
            var hooks = arena.Battle.Hooks;
            var want = expected(arena, context);
            Assert.Equal(want, hooks.ReactionWeaponAction(context, values).Chance);
            Assert.Equal(want, hooks.ReactionUnitAction(context, values).Chance);
            Assert.Equal(want, hooks.ReactionUnitReaction(context, values).Chance);
            // The distance is an input only: it comes back as it went in.
            Assert.Equal(80, hooks.ReactionUnitAction(context, values).Distance);
        }
    }

    [Fact]
    public void AReactionScriptThatAnswersZeroStopsTheReactionAndNoScriptChangesNothing()
    {
        var control = BattleReactionFireTests.Make();
        Assert.IsType<DefaultBattleHooks>(control.Battle.Hooks);
        var shots = control.Campaign.Execute(new KneelUnit(control.Soldier.Id)).Events.OfType<UnitFired>().Count(fired => fired.UnitId == control.Alien.Id);
        Assert.True(shots > 0);
        // The unit-action script (the armor of the unit that drew the reaction) and the unit-reaction script (the reactor's armor) each stop it alone.
        foreach (var parser in new[] { "reactionUnitAction", "reactionUnitReaction" })
        {
            var arena = BattleReactionFireTests.Make(rules => parser == "reactionUnitAction"
                ? Replaced(rules, "  - type: SUIT\n    turnCost: 2\n", "  - type: SUIT\n    turnCost: 2\n" + ArmorScript(parser, "set reaction_chance 0; return reaction_chance;"))
                : Replaced(rules, "  - type: SMALL_VEHICLE_ARMOR\n", "  - type: SMALL_VEHICLE_ARMOR\n" + ArmorScript(parser, "set reaction_chance 0; return reaction_chance;")));
            Assert.Equal(0, arena.Campaign.Execute(new KneelUnit(arena.Soldier.Id)).Events.OfType<UnitFired>().Count(fired => fired.UnitId == arena.Alien.Id));
        }
    }

    [Fact]
    public void AWeaponScriptReadsTheOriginalTargetOfTheShotThatDrewTheReaction()
    {
        // The soldier shoots at the alien: the unit on the shot's target tile is the alien, so the script that zeroes the chance for a shot with a target stops its reaction;
        // the script that zeroes it only for none (a walk) leaves it. The alien's own gun is the same item type and carries the same script.
        foreach (var (zeroWhenTarget, reacts) in new[] { (true, false), (false, true) })
        {
            var condition = zeroWhenTarget ? "neq" : "eq";
            var arena = BattleReactionFireTests.Make(rules => Replaced(rules, "accuracySnap: 100", "accuracySnap: 100" + ItemScript("reactionWeaponAction", $"if {condition} action_target null; set reaction_chance 0; end; return reaction_chance;").Replace("\n", "\n    ", StringComparison.Ordinal).TrimEnd(' ')));
            arena.Alien.Stats = arena.Alien.Stats with { Health = 1000 };
            arena.Alien.Health = 1000;
            var gun = arena.Battle.InventoryOf(arena.Soldier).First(static item => item.ItemType == "GUN");
            Assert.Null(arena.Battle.ShootAction(BattleResearchGate.Everything, arena.Soldier.Id, gun.Id, BattleAimKind.SnapShot, new BattlePosition(15, 10, 0), false));
            Assert.Equal(reacts, arena.Battle.Events.Drain().OfType<UnitFired>().Any(fired => fired.UnitId == arena.Alien.Id));
        }
    }

    private sealed class MoveRecorder : IBattleHooks
    {
        public List<(BattleActionType Original, int Move, bool HasTarget)> Calls { get; } = [];

        public BattleReactionHookValues ReactionUnitAction(in BattleReactionHookContext context, BattleReactionHookValues values)
        {
            Calls.Add((context.OriginalType, context.MoveType, context.OriginalTarget is not null));
            return values with { Chance = 0 };
        }
    }

    private static Arena Walker(MoveRecorder recorder, string suitExtra = "")
    {
        var arena = BattleReactionFireTests.Make(suitExtra.Length == 0 ? null : rules => Replaced(rules, "  - type: SUIT\n    turnCost: 2\n", "  - type: SUIT\n    turnCost: 2\n" + suitExtra));
        arena.Soldier.Stats = arena.Soldier.Stats with { Health = 1000 };
        arena.Soldier.Health = 1000;
        arena.Battle.Hooks = recorder;
        return arena;
    }

    /// <summary>A walk onto the unit's own tile has no path, but sets the current action's move flags first.</summary>
    private static string SetMove(Arena arena, BattleMoveType move) => arena.Battle.Walk(arena.Soldier.Id, arena.Soldier.Position!.Value, move, false)?.Code ?? "";

    [Fact]
    public void AnUpOrDownMoveWalksWithTheMoveTypeOfTheLastWalkCommand()
    {
        // moveUpDown reuses the current action, which keeps the run flag of the walk command before it. The action is the player's click, not a unit's walk: its type is none (the AI's walk is BA_WALK).
        foreach (var (before, expected) in new[] { (BattleMoveType.Normal, 0), (BattleMoveType.Run, 1) })
        {
            var recorder = new MoveRecorder();
            var arena = Walker(recorder);
            Assert.Equal("battle.walk-no-path", SetMove(arena, before));
            Assert.Null(arena.Battle.MoveUpDown(arena.Soldier.Id, up: true));
            Assert.Equal(1, arena.Soldier.Position!.Value.Z);
            Assert.Contains((BattleActionType.None, expected, true), recorder.Calls);
            Assert.DoesNotContain(recorder.Calls, call => call.Move != expected);
        }
    }

    [Fact]
    public void AMoveTheArmorDoesNotAllowResetsTheMoveTypeToNormalAndAStrafeIsKeptWhereItIsAllowed()
    {
        // A run that was allowed, then a strafe the armor does not allow (the flags are cleared first, as primaryAction does): the up and down move walks normally.
        var refused = new MoveRecorder();
        var arena = Walker(refused, "    allowsStrafing: false\n");
        Assert.Equal("battle.walk-no-path", SetMove(arena, BattleMoveType.Run));
        Assert.Equal("battle.walk-no-path", SetMove(arena, BattleMoveType.Strafe));
        Assert.Null(arena.Battle.MoveUpDown(arena.Soldier.Id, up: true));
        Assert.Equal([0], refused.Calls.Select(static call => call.Move).Distinct());
        Assert.NotEmpty(refused.Calls);

        var allowed = new MoveRecorder();
        var strafing = Walker(allowed, "    allowsStrafing: true\n");
        Assert.Equal("battle.walk-no-path", SetMove(strafing, BattleMoveType.Strafe));
        Assert.Null(strafing.Battle.MoveUpDown(strafing.Soldier.Id, up: true));
        Assert.Equal([2], allowed.Calls.Select(static call => call.Move).Distinct());
    }

    [Fact]
    public void ATurnCommandClearsTheStrafeAnUpOrDownMoveWouldReuse()
    {
        // secondaryAction sets the strafe flag again at every turn click, and without a turret and Ctrl it is false.
        var recorder = new MoveRecorder();
        var arena = Walker(recorder, "    allowsStrafing: true\n");
        Assert.Equal("battle.walk-no-path", SetMove(arena, BattleMoveType.Strafe));
        Assert.Null(arena.Battle.TurnTowards(arena.Soldier.Id, arena.Alien.Position!.Value, out _));
        Assert.Null(arena.Battle.MoveUpDown(arena.Soldier.Id, up: true));
        Assert.Equal([0], recorder.Calls.Select(static call => call.Move).Distinct());
        Assert.NotEmpty(recorder.Calls);
    }

    [Fact]
    public void ATurretsTurnSetsTheStrafeOfAnUpOrDownMove()
    {
        var recorder = new MoveRecorder();
        var arena = Walker(recorder, "    allowsStrafing: true\n");
        arena.Battle.Options = arena.Battle.Options with { Strafe = true };
        arena.Soldier.TurretType = 0;
        Assert.Null(arena.Battle.TurnTowards(arena.Soldier.Id, arena.Alien.Position!.Value, out _, withTurret: true));
        Assert.Null(arena.Battle.MoveUpDown(arena.Soldier.Id, up: true));
        Assert.Equal([2], recorder.Calls.Select(static call => call.Move).Distinct());
    }

    /// <summary>getMoveType reads the strafe before the run and the sneak, which stay below it: a turn without the turret brings them back.</summary>
    [Theory]
    [InlineData(BattleMoveType.Run, true, 2)]
    [InlineData(BattleMoveType.Run, false, 1)]
    [InlineData(BattleMoveType.Sneak, false, 3)]
    public void ATurretsTurnKeepsTheRunOrSneakBelowTheStrafe(BattleMoveType before, bool strafes, int expected)
    {
        var recorder = new MoveRecorder();
        var arena = Walker(recorder, "    allowsStrafing: true\n    allowsRunning: true\n    allowsSneaking: true\n");
        // Who sneaks does not fly.
        for (var z = 0; z < 2; z++) arena.Put(10, 10, z, BattleTilePart.Floor, GravLift);
        arena.Soldier.TurretType = 0;
        Assert.Equal("battle.walk-no-path", SetMove(arena, before));
        Assert.Null(arena.Battle.TurnTowards(arena.Soldier.Id, arena.Alien.Position!.Value, out _, withTurret: true));
        if (!strafes) Assert.Null(arena.Battle.TurnTowards(arena.Soldier.Id, arena.Alien.Position!.Value, out _));
        Assert.Null(arena.Battle.MoveUpDown(arena.Soldier.Id, up: true));
        Assert.Equal([expected], recorder.Calls.Select(static call => call.Move).Distinct());
    }

    [Fact]
    public void TheCurrentMoveTypeIsKeptForEachPlayerAndNotForTheWholeBattle()
    {
        // The reference's one client keeps one current action; with two human players each one's own last walk command counts.
        var recorder = new MoveRecorder();
        var arena = Walker(recorder);
        Assert.Equal("battle.walk-no-path", SetMove(arena, BattleMoveType.Run));
        arena.Soldier.Controller = BattleController.Human(1);
        Assert.Null(arena.Battle.MoveUpDown(arena.Soldier.Id, up: true));
        Assert.Equal([0], recorder.Calls.Select(static call => call.Move).Distinct());
        Assert.NotEmpty(recorder.Calls);
    }

    private static Arena WalkScripted(string body) => BattleReactionFireTests.Make(rules => Replaced(rules, "  - type: SMALL_VEHICLE_ARMOR\n", "  - type: SMALL_VEHICLE_ARMOR\n" + ArmorScript("reactionUnitReaction", body)));

    [Fact]
    public void AScriptReadsTheMoveTypeTheActionAndTheTargetOfTheWalkThatDrewTheReaction()
    {
        // The player's walk is an action of none (BA_NONE) with the destination as its target (the unit on that tile, none here) and the move type of the command; the alien's reaction stops
        // unless the script finds exactly that.
        (BattleMoveType Move, string Check, bool Reacts)[] cases =
        [
            (BattleMoveType.Normal, "if neq battle_action 0; set reaction_chance 0; end; if neq move 0; set reaction_chance 0; end; if neq action_target null; set reaction_chance 0; end;", true),
            (BattleMoveType.Run, "if neq move 1; set reaction_chance 0; end;", true),
            (BattleMoveType.Run, "if neq move 0; set reaction_chance 0; end;", false),
            (BattleMoveType.Normal, "if neq battle_action 2; set reaction_chance 0; end;", false),
        ];
        foreach (var (move, check, reacts) in cases)
        {
            var arena = WalkScripted(check + " return reaction_chance;");
            arena.Alien.Stats = arena.Alien.Stats with { Reactions = 5000 };
            arena.Alien.TimeUnits = 100;
            arena.Soldier.Stats = arena.Soldier.Stats with { Health = 1000 };
            arena.Soldier.Health = 1000;
            Assert.Null(arena.Battle.Walk(arena.Soldier.Id, new BattlePosition(13, 10, 0), move, false));
            Assert.Equal(reacts, arena.Battle.Events.Drain().OfType<UnitFired>().Any(fired => fired.UnitId == arena.Alien.Id));
        }
    }

    // ---- the skill of the action ----

    private static string SkillsOf(string skill, string name) => $"\nsoldiers:\n  - type: RECRUIT\n    skills: [{name}]\nskills:\n{skill}";

    [Fact]
    public void AMeleeScriptReadsTheSkillOfTheAttackersActionAndNoneForAnActionWithoutOne()
    {
        const string script = "if neq skill null; set melee_attack_success 55; end; return melee_attack_success;";
        var skills = SkillsOf("  - type: SKILL_HIT\n    targetMode: 10\n    battleType: 1\n    costUse: {time: 7}\n", "SKILL_HIT");
        foreach (var unitScript in new[] { false, true })
        {
            var arena = unitScript
                ? Melee(alienExtra: ArmorScript("tryMeleeAttackUnit", script), more: rules => rules + skills)
                : Melee(Butt + ItemScript("tryMeleeAttackItem", script), more: rules => rules + skills);
            var plain = Calculate(arena);
            var viaSkill = 0;
            Assert.Null(arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_HIT", BattleAimKind.Hit, GunOf(arena).Id, () =>
            {
                viaSkill = Calculate(arena);
                return null;
            }));
            Assert.Equal(55, viaSkill);
            Assert.NotEqual(55, plain);
        }
    }

    [Fact]
    public void APsiScriptReadsTheSkillOfTheAttackersActionAndNoneForAnActionWithoutOne()
    {
        const string script = "if neq skill null; set psi_attack_success 55; end; return psi_attack_success;";
        var skills = SkillsOf("  - type: SKILL_PSI\n    targetMode: 14\n    battleType: 9\n    costUse: {time: 7}\n", "SKILL_PSI");
        foreach (var unitScript in new[] { false, true })
        {
            var (arena, amp) = unitScript ? Psi(alienExtra: ArmorScript("tryPsiAttackUnit", script), skills: skills) : Psi(AmpScript("tryPsiAttackItem", script), skills: skills);
            var plain = PsiCalculate(arena, amp);
            var viaSkill = 0;
            Assert.Null(arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_PSI", BattleAimKind.Panic, amp.Id, () =>
            {
                viaSkill = PsiCalculate(arena, amp);
                return null;
            }));
            Assert.Equal(55, viaSkill);
            Assert.NotEqual(55, plain);
        }
    }

    [Fact]
    public void AReactionScriptReadsTheSkillOfTheActionThatDrewTheReaction()
    {
        // The soldier's skill shot draws the alien's reaction; a script that stops the reaction for an action with a skill sees the skill of the unit that acted (not the reactor's, which has none).
        const string stop = "if neq skill null; set reaction_chance 0; end; return reaction_chance;";
        var skills = SkillsOf("  - type: SKILL_AIM\n    targetMode: 9\n    battleType: 1\n    costUse: {time: 7}\n", "SKILL_AIM");
        foreach (var parser in new[] { "reactionWeaponAction", "reactionUnitAction", "reactionUnitReaction" })
        {
            foreach (var withSkill in new[] { true, false })
            {
                var arena = BattleReactionFireTests.Make(rules =>
                {
                    rules = parser switch
                    {
                        "reactionWeaponAction" => Replaced(rules, "accuracySnap: 100", "accuracySnap: 100" + ItemScript(parser, stop).Replace("\n", "\n    ", StringComparison.Ordinal).TrimEnd(' ')),
                        "reactionUnitAction" => Replaced(rules, "  - type: SUIT\n    turnCost: 2\n", "  - type: SUIT\n    turnCost: 2\n" + ArmorScript(parser, stop)),
                        _ => Replaced(rules, "  - type: SMALL_VEHICLE_ARMOR\n", "  - type: SMALL_VEHICLE_ARMOR\n" + ArmorScript(parser, stop)),
                    };
                    return rules + skills;
                });
                arena.Alien.Stats = arena.Alien.Stats with { Health = 1000 };
                arena.Alien.Health = 1000;
                var gun = arena.Battle.InventoryOf(arena.Soldier).First(static item => item.ItemType == "GUN");
                var target = new BattlePosition(15, 10, 0);
                var refusal = withSkill
                    ? arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_AIM", BattleAimKind.AimedShot, gun.Id, () => arena.Battle.ShootAction(BattleResearchGate.Everything, arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, target, false))
                    : arena.Battle.ShootAction(BattleResearchGate.Everything, arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, target, false);
                Assert.Null(refusal);
                Assert.Equal(!withSkill, arena.Battle.Events.Drain().OfType<UnitFired>().Any(fired => fired.UnitId == arena.Alien.Id));
            }
        }
    }

    // ---- the target weight and the experience ----

    [Fact]
    public void TheTargetWeightScriptRunsOnTheWeighingUnitsArmorWithTheDefaultAndBothUnits()
    {
        foreach (var (statement, expected) in new (string, Func<Arena, int>)[]
        {
            ("set current_target_weight default_target_weight;", _ => 7),
            ("add current_target_weight 5;", _ => 12),
            ("target_unit.getId current_target_weight;", a => a.Soldier.Id),
            ("if neq battle_game null; set current_target_weight 99; end;", _ => 99),
            ("ai_unit.getId current_target_weight;", a => a.Alien.Id),
        })
        {
            var arena = Duel(alienExtra: ArmorScript("aiCalculateTargetWeight", statement + " return current_target_weight;"));
            var hooks = arena.Battle.Hooks;
            Assert.Equal(expected(arena), hooks.AiCalculateTargetWeight(arena.Battle, arena.Alien, arena.Soldier, 7));
            // The soldier's armor has no script: the weight of the alien it weighs stands.
            Assert.Equal(7, hooks.AiCalculateTargetWeight(arena.Battle, arena.Soldier, arena.Alien, 7));
        }
    }

    [Fact]
    public void TheExperienceScriptRunsOnTheTargetsArmorAndMayChangeTheMultiplier()
    {
        foreach (var (statement, expected) in new (string, Func<Arena, int>)[]
        {
            ("set experience_multipler experience_type;", _ => 4),
            ("attacker.getId experience_multipler;", a => a.Soldier.Id),
            ("unit.getId experience_multipler;", a => a.Alien.Id),
            ("set experience_multipler battle_action;", _ => (int)BattleActionType.Hit),
            ("add experience_multipler 50;", _ => 150),
            ("weapon.getId experience_multipler;", a => GunOf(a).Id),
        })
        {
            var arena = Duel(alienExtra: ArmorScript("awardExperience", statement + " return experience_multipler;"));
            Shot(arena);
            var gun = GunOf(arena);
            Assert.Equal(expected(arena), arena.Battle.Hooks.AwardExperience(arena.Battle, arena.Soldier, arena.Alien, gun, BattleActionType.Hit, 100, 4));
            // The attacker's armor is not the one that runs.
            Assert.Equal(100, arena.Battle.Hooks.AwardExperience(arena.Battle, arena.Alien, arena.Soldier, gun, BattleActionType.Hit, 100, 4));
        }
    }
}
