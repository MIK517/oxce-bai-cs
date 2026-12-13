using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleDamageTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleStartTests;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleTestTerrain;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S6: the hit family bound to scripts (<c>hitUnit</c>, <c>damageUnit</c> and <c>damageSpecialUnit</c> on the victim's armor, with their ammunition forms on the damage item's
/// rules, <c>BattleUnit::damage</c>): the parsers' inputs and every output, the ammunition's script before the armor's on the same outputs, the global events around each, the side reset of ADR 0041, a
/// script that writes the victim during the hit, the conversion and the self-destruction from the special script, and a scripted battle saved and loaded.
/// </summary>
public sealed class BattleHitScriptTests
{
    private static string ItemScript(string parser, string body) => $"\nscripts:\n  {parser}: |\n    {body}\n";

    private static string ArmorScript(string parser, string body) => $"    scripts:\n      {parser}: |\n        {body}\n";

    private static string Event(string parser, string body, int offset = 1) =>
        $"extended:\n  scripts:\n    {parser}:\n      - new: global-{parser}\n        offset: {offset}\n        code: |\n          {body}\n";

    private const string HitReturn = " return power part side;";

    /// <summary>A duel with the alien's armor and the clip scripted; the attack is the soldier's aimed shot with the clip as its damage item.</summary>
    private static (Arena Arena, BattleAttack Attack) Hit(string armor = "", string clip = "", string global = "", string clipRules = "", string gun = "")
    {
        var arena = Duel(gun: gun, alienExtra: armor, clip: clip.Length == 0 ? clipRules : clipRules + clip, global: global);
        var (attack, _, _) = Shot(arena);
        arena.Battle.Random = new ScriptedDraws(0);
        return (arena, attack);
    }

    private static int Loss(Arena arena, BattleAttack attack, int damage = 40, int side = -1, int part = -1)
    {
        var before = arena.Alien.Health;
        Hurt(arena, damage, Plain, attack: attack, side: side, part: part);
        return before - arena.Alien.Health;
    }

    private static int Unscripted(int damage = 40)
    {
        var (arena, attack) = Hit();
        return Loss(arena, attack, damage);
    }

    /// <summary>The armor's scripts of several parsers.</summary>
    private static string ArmorScripts(params (string Parser, string Body)[] scripts) =>
        "    scripts:\n" + string.Concat(scripts.Select(static script => $"      {script.Parser}: |\n        {script.Body}\n"));

    /// <summary>A duel whose alien has ten of armor on every side and a hit script that makes the power 60 (the original 40), the part 3 and the side 2, with <paramref name="parser"/>'s script after it.</summary>
    private static (Arena Arena, BattleAttack Attack) Armored(string parser, string statement, string clip = "")
    {
        var (arena, attack) = Hit(ArmorScripts(("hitUnit", "add power 20; set part 3; set side 2;" + HitReturn), (parser, statement + " return;")), clip);
        for (var side = 0; side <= BattleUnit.SideUnder; side++) arena.Alien.MaxArmor[side] = arena.Alien.CurrentArmor[side] = 10;
        return (arena, attack);
    }

    // ---- hitUnit ----

    [Fact]
    public void ABattleWithAHitScriptRunsItAndABattleWithNoneKeepsTheDefaultHooks()
    {
        Assert.IsType<DefaultBattleHooks>(Hit().Arena.Battle.Hooks);
        var (arena, attack) = Hit(ArmorScript("hitUnit", "set power 5;" + HitReturn));
        Assert.IsType<BattleScriptHooks>(arena.Battle.Hooks);
        Assert.Equal(5, Loss(arena, attack));
    }

    [Fact]
    public void TheHitScriptChangesTheDamageTheBodyPartAndTheSide()
    {
        var (arena, attack) = Hit(ArmorScript("hitUnit", "set part 3; set side 2;" + HitReturn));
        Loss(arena, attack);
        Assert.Equal((BattleUnit.SideRight, BattleUnit.BodyPartLeftArm), (arena.Alien.FatalShotSide, arena.Alien.FatalShotBodyPart));
        (arena, attack) = Hit(ArmorScript("hitUnit", "add power 10;" + HitReturn));
        Assert.Equal(Unscripted(50), Loss(arena, attack));
    }

    [Fact]
    public void ABodyPartPastTheLastIsTheHeadAndASideOfFiveToEightIsTheFrontNotAnOutOfRangeArmor()
    {
        // ADR 0041: the reference resets a side at SIDE_MAX (9) and so reads the armor array past its five sides for 5 to 8; the port resets from 5.
        foreach (var side in new[] { 5, 6, 7, 8, 9, 100 })
        {
            var (arena, attack) = Hit(ArmorScript("hitUnit", $"set part 6; set side {side};" + HitReturn));
            Loss(arena, attack);
            Assert.Equal((BattleUnit.SideFront, BattleUnit.BodyPartHead), (arena.Alien.FatalShotSide, arena.Alien.FatalShotBodyPart));
        }
        // A negative body part is the head too (the reference's is undefined: ADR 0045, S6); a side is cut to its low byte first, as the reference's Uint8 enum cuts it.
        foreach (var (side, expected) in new[] { (256, BattleUnit.SideFront), (257, BattleUnit.SideLeft), (258, BattleUnit.SideRight), (259, BattleUnit.SideRear), (260, BattleUnit.SideUnder), (-255, BattleUnit.SideLeft), (-1, BattleUnit.SideFront) })
        {
            var (arena, attack) = Hit(ArmorScript("hitUnit", $"set part -1; set side {side};" + HitReturn));
            Loss(arena, attack);
            Assert.Equal((expected, BattleUnit.BodyPartHead), (arena.Alien.FatalShotSide, arena.Alien.FatalShotBodyPart));
        }
        var (last, lastAttack) = Hit(ArmorScript("hitUnit", "set part 5; set side 4;" + HitReturn));
        Loss(last, lastAttack);
        Assert.Equal((BattleUnit.SideUnder, BattleUnit.BodyPartLeftLeg), (last.Alien.FatalShotSide, last.Alien.FatalShotBodyPart));
    }

    [Fact]
    public void TheEnvironmentsOverridesComeAfterTheHitScript()
    {
        var (arena, attack) = Hit(ArmorScript("hitUnit", "set part 3; set side 2;" + HitReturn));
        Loss(arena, attack, side: BattleUnit.SideRear, part: BattleUnit.BodyPartRightLeg);
        Assert.Equal((BattleUnit.SideRear, BattleUnit.BodyPartRightLeg), (arena.Alien.FatalShotSide, arena.Alien.FatalShotBodyPart));
    }

    [Fact]
    public void TheHitScriptReadsEveryInputOfItsParser()
    {
        foreach (var (statement, expected) in new (string, Func<Arena, BattleAttack, int>)[]
        {
            ("set power orig_power;", (_, _) => 40),
            ("unit.getId power; mod power 50;", (a, _) => a.Alien.Id % 50),
            ("attacker.getId power; mod power 50;", (a, _) => a.Soldier.Id % 50),
            ("weapon_item.getId power; mod power 50;", (_, k) => k.Weapon!.Id % 50),
            ("damaging_item.getId power; mod power 50;", (_, k) => k.DamageItem!.Id % 50),
            ("set power damaging_type;", (_, _) => Plain.ResistType),
            ("set power battle_action;", (_, _) => (int)BattleActionType.AimedShot),
            ("if neq battle_game null; set power 77; end;", (_, _) => 77),
            ("if neq rules null; set power 78; end;", (_, _) => 78),
            ("if eq skill null; set power 79; end;", (_, _) => 79),
        })
        {
            var (arena, attack) = Hit(ArmorScript("hitUnit", statement + HitReturn));
            Hurt(arena, 40, Plain, attack: attack);
            Assert.Equal(arena.Alien.Stats.Health - expected(arena, attack), arena.Alien.Health);
        }
    }

    [Fact]
    public void AnAttackWithNoDamageItemOrAttackerRunsTheArmorsScriptWithNullsAndSkipsTheAmmunitions()
    {
        var arena = Duel(alienExtra: ArmorScript("hitUnit", "if eq damaging_item null; set power 9; end;" + HitReturn),
            clip: ItemScript("hitUnitAmmo", "set power 1;" + HitReturn));
        Hurt(arena, 40, Plain);
        Assert.Equal(91, arena.Alien.Health);
    }

    [Fact]
    public void TheAmmunitionsHitScriptRunsBeforeTheArmorsOnTheSameOutputs()
    {
        var (arena, attack) = Hit(ArmorScript("hitUnit", "add power 5;" + HitReturn), ItemScript("hitUnitAmmo", "set power 30;" + HitReturn));
        Assert.Equal(35, Loss(arena, attack));
        // The armor's script reading what the ammunition's left: the part and the side too.
        (arena, attack) = Hit(ArmorScript("hitUnit", "set power part;" + HitReturn), ItemScript("hitUnitAmmo", "set part 4;" + HitReturn));
        Assert.Equal(4, Loss(arena, attack));
        // The ammunition's script alone, and the order the other way would give another sum.
        (arena, attack) = Hit(clip: ItemScript("hitUnitAmmo", "mul power 2;" + HitReturn));
        Assert.Equal(80, Loss(arena, attack));
    }

    [Fact]
    public void AGlobalHitEventRunsAroundTheArmorsScriptAndTheAmmunitionEventOnlyWithADamageItem()
    {
        var (arena, attack) = Hit(ArmorScript("hitUnit", "mul power 2;" + HitReturn), global: Event("hitUnit", "add power 1;" + HitReturn));
        // An event of a positive offset runs after the armor's script, one of a negative offset before it.
        Assert.Equal(40 * 2 + 1, Loss(arena, attack));
        (arena, attack) = Hit(ArmorScript("hitUnit", "mul power 2;" + HitReturn), global: Event("hitUnit", "add power 1;" + HitReturn, offset: -1));
        Assert.Equal((40 + 1) * 2, Loss(arena, attack));
        var ammunition = Hit(global: Event("hitUnitAmmo", "set power 3;" + HitReturn));
        Assert.Equal(3, Loss(ammunition.Arena, ammunition.Attack));
        var withoutItem = Duel(global: Event("hitUnitAmmo", "set power 3;" + HitReturn));
        Hurt(withoutItem, 40, Plain);
        Assert.Equal(60, withoutItem.Alien.Health);
    }

    // ---- damageUnit ----

    [Fact]
    public void TheDamageScriptChangesEachOfTheValuesTheHitTakes()
    {
        (int Health, int Stun, int Time, int Energy, int Morale, int Mana, int Wounds, int Armor) State(string statement)
        {
            var (arena, attack) = Hit("    bleedImmune: false\n" + ArmorScript("damageUnit", statement + " return;"));
            arena.Alien.Stats = arena.Alien.Stats with { Mana = 50, TimeUnits = 60, Stamina = 60 };
            (arena.Alien.Mana, arena.Alien.TimeUnits, arena.Alien.Energy) = (50, 60, 60);
            arena.Alien.MaxArmor[BattleUnit.SideFront] = arena.Alien.CurrentArmor[BattleUnit.SideFront] = 30;
            arena.Alien.Morale = 100;
            Hurt(arena, 40, Plain, attack: attack);
            var unit = arena.Alien;
            return (unit.Health, unit.StunLevel, unit.TimeUnits, unit.Energy, unit.Morale, unit.Mana, unit.FatalWounds[BattleUnit.BodyPartTorso], unit.CurrentArmor[BattleUnit.SideFront]);
        }

        var none = State("");
        Assert.Equal(93, State("set to_health 7;").Health);
        Assert.Equal(none.Health - 3, State("add to_health 3;").Health);
        Assert.Equal(none.Stun + 10, State("add to_stun 10;").Stun);
        Assert.Equal(none.Time - 4, State("add to_time 4;").Time);
        Assert.Equal(none.Energy - 5, State("add to_energy 5;").Energy);
        Assert.Equal(none.Morale - 11, State("add to_morale 10;").Morale);
        Assert.Equal(none.Mana - 6, State("add to_mana 6;").Mana);
        Assert.Equal(none.Wounds + 2, State("add to_wound 2;").Wounds);
        Assert.Equal(none.Armor - 3, State("add to_armor 3;").Armor);
    }

    [Fact]
    public void TheDamageScriptReadsEveryInputOfItsParser()
    {
        // The hit script made the power 60, the part 3 and the side 2; the armor of 10 leaves 50 as the current power, where the original power stays 40.
        foreach (var (statement, expected) in new (string, Func<Arena, BattleAttack, int>)[]
        {
            ("set to_health currPower;", (_, _) => 50),
            ("set to_health orig_power;", (_, _) => 40),
            ("set to_health part;", (_, _) => 3),
            ("set to_health side;", (_, _) => BattleUnit.SideRight),
            ("unit.getId to_health; mod to_health 50;", (a, _) => a.Alien.Id % 50),
            ("attacker.getId to_health; mod to_health 50;", (a, _) => a.Soldier.Id % 50),
            ("weapon_item.getId to_health; mod to_health 50;", (_, k) => k.Weapon!.Id % 50),
            ("damaging_item.getId to_health; mod to_health 50;", (_, k) => k.DamageItem!.Id % 50),
            ("set to_health damaging_type;", (_, _) => Plain.ResistType),
            ("set to_health battle_action;", (_, _) => (int)BattleActionType.AimedShot),
            ("if neq battle_game null; set to_health 77; end;", (_, _) => 77),
            ("if neq rules null; set to_health 78; end;", (_, _) => 78),
            ("if eq skill null; set to_health 79; end;", (_, _) => 79),
        })
        {
            var (arena, attack) = Armored("damageUnit", statement);
            Hurt(arena, 40, Plain, attack: attack);
            Assert.Equal(arena.Alien.Stats.Health - expected(arena, attack), arena.Alien.Health);
        }
    }

    [Fact]
    public void TheDamageScriptsToTransformBecomesTheSpecialScriptsChanceAndTheConversionRoll()
    {
        var clip = "zombieUnit: ALIEN\nzombieUnitChance: 0";
        var arena = Duel(soldierExtra: ArmorScript("damageUnit", "set to_transform 100; return;"), clip: clip);
        var (attack, _, _) = Shot(arena, arena.Alien);
        arena.Battle.Random = new ScriptedDraws(50);
        Hurt(arena, 10, Plain, attack: attack, victim: arena.Soldier);
        Assert.Equal((true, "ALIEN"), (arena.Soldier.Respawn, arena.Soldier.SpawnUnit));
        // The special script reads it as the chance it starts from.
        var reading = Duel(soldierExtra: ArmorScripts(("damageUnit", "set to_transform 37; return;"), ("damageSpecialUnit", "set morale_loss transform_chance; return;")), clip: clip);
        var (second, _, _) = Shot(reading, reading.Alien);
        reading.Battle.Random = new ScriptedDraws(0);
        reading.Soldier.Morale = 100;
        Hurt(reading, 10, Plain, attack: second, victim: reading.Soldier);
        Assert.Equal(63, reading.Soldier.Morale);
    }

    [Fact]
    public void TheAmmunitionsDamageScriptRunsBeforeTheArmorsOnTheSameOutputs()
    {
        var (arena, attack) = Hit(ArmorScript("damageUnit", "add to_health 5; return;"), ItemScript("damageUnitAmmo", "set to_health 30; return;"));
        Assert.Equal(35, Loss(arena, attack));
        (arena, attack) = Hit(ArmorScript("damageUnit", "set to_health to_stun; return;"), ItemScript("damageUnitAmmo", "set to_stun 12; return;"));
        Assert.Equal(12, Loss(arena, attack));
    }

    [Fact]
    public void ADamageEventRunsAroundTheScriptAndANoDamageHitRunsNoDamageScript()
    {
        var (arena, attack) = Hit(global: Event("damageUnit", "set to_health 4; return;"));
        Assert.Equal(4, Loss(arena, attack));
        // The ammunition's event runs for a damage item only.
        var ammunition = Hit(global: Event("damageUnitAmmo", "set to_health 3; return;"));
        Assert.Equal(3, Loss(ammunition.Arena, ammunition.Attack));
        var withoutItem = Duel(global: Event("damageUnitAmmo", "set to_health 3; return;"));
        Hurt(withoutItem, 40, Plain);
        Assert.Equal(60, withoutItem.Alien.Health);
        // A hit that does no damage (the hit script zeroes it) skips the damage script; the special script still runs.
        (arena, attack) = Hit(ArmorScript("hitUnit", "set power 0;" + HitReturn) + ArmorScript("damageUnit", "set to_health 50; return;").Replace("    scripts:\n", "", StringComparison.Ordinal));
        Assert.Equal(0, Loss(arena, attack));
    }

    // ---- damageSpecialUnit ----

    [Fact]
    public void TheSpecialScriptChangesTheMoraleLossTheFireAndTheSpottingOfTheAttacker()
    {
        var (arena, attack) = Hit(ArmorScript("damageSpecialUnit", "set morale_loss 17; set fire 4; set attacker_turns_since_spotted 3; set attacker_turns_left_spotted_for_snipers 6; return;"));
        arena.Alien.Morale = 100;
        Hurt(arena, 40, Plain, attack: attack);
        Assert.Equal(83, arena.Alien.Morale);
        Assert.Equal(4, arena.Alien.Fire);
        Assert.Equal((3, 6), (arena.Soldier.TurnsSinceSpotted[(int)arena.Alien.Faction], arena.Soldier.TurnsLeftSpottedForSnipers[(int)arena.Alien.Faction]));
    }

    [Fact]
    public void TheSpecialScriptReadsEveryInputOfItsParser()
    {
        // The hit script made the part 3 and the side 2; the special parser's own script is the armor's one script of its name, so the damage taken is the engine's: 50 less the armor.
        foreach (var (statement, expected) in new (string, Func<Arena, BattleAttack, int>)[]
        {
            ("set morale_loss health_damage;", (_, _) => 50),
            ("set morale_loss orig_power;", (_, _) => 40),
            ("set morale_loss part;", (_, _) => 3),
            ("set morale_loss side;", (_, _) => BattleUnit.SideRight),
            ("unit.getId morale_loss; mod morale_loss 50;", (a, _) => a.Alien.Id % 50),
            ("attacker.getId morale_loss; mod morale_loss 50;", (a, _) => a.Soldier.Id % 50),
            ("weapon_item.getId morale_loss; mod morale_loss 50;", (_, k) => k.Weapon!.Id % 50),
            ("damaging_item.getId morale_loss; mod morale_loss 50;", (_, k) => k.DamageItem!.Id % 50),
            ("set morale_loss damaging_type;", (_, _) => Plain.ResistType),
            ("set morale_loss battle_action;", (_, _) => (int)BattleActionType.AimedShot),
            ("set morale_loss attacker_turns_since_spotted;", (_, _) => 0),
            ("set morale_loss fire;", (_, _) => 0),
            ("if neq battle_game null; set morale_loss 77; end;", (_, _) => 77),
            ("if neq rules null; set morale_loss 78; end;", (_, _) => 78),
            ("if eq skill null; set morale_loss 79; end;", (_, _) => 79),
        })
        {
            var (arena, attack) = Armored("damageSpecialUnit", statement);
            arena.Alien.Morale = 100;
            Hurt(arena, 40, Plain, attack: attack);
            Assert.Equal(100 - expected(arena, attack), arena.Alien.Morale);
        }
    }

    [Fact]
    public void TheSpecialScriptStartsFromTheValuesTheEngineComputed()
    {
        // The morale loss the engine computed for the damage taken (the alien has no bravery), read by the script and put in the spotting turns.
        var (plain, plainAttack) = Hit();
        plain.Alien.Morale = 100;
        Hurt(plain, 40, Plain, attack: plainAttack);
        var engineLoss = 100 - plain.Alien.Morale;
        Assert.True(engineLoss > 1);
        var (arena, attack) = Hit(ArmorScript("damageSpecialUnit", "set attacker_turns_since_spotted morale_loss; return;"));
        arena.Alien.Morale = 100;
        Hurt(arena, 40, Plain, attack: attack);
        Assert.Equal(engineLoss, arena.Soldier.TurnsSinceSpotted[(int)arena.Alien.Faction]);
        // The fire the unit burns with and the spotting an attack-less hit leaves (255 turns).
        var (burning, burningAttack) = Hit(ArmorScript("damageSpecialUnit", "set morale_loss fire; return;"));
        burning.Alien.Fire = 3;
        burning.Alien.Morale = 100;
        Hurt(burning, 40, Plain, attack: burningAttack);
        Assert.Equal(97, burning.Alien.Morale);
        var unattributed = Duel(alienExtra: ArmorScript("damageSpecialUnit", "set morale_loss attacker_turns_since_spotted; return;"));
        unattributed.Alien.Morale = 100;
        Hurt(unattributed, 40, Plain);
        Assert.Equal(0, unattributed.Alien.Morale);
    }

    [Fact]
    public void TheSpecialScriptsTransformAndSelfDestructInputsSayWhatTheEngineDecidedAndAreNotReadBack()
    {
        // self_destruct: whether the unit explodes by its special ability.
        var withAbility = Duel(alienExtra: "    selfDestructItem: GRENADE\n" + ArmorScript("damageSpecialUnit", "set morale_loss self_destruct; return;"), unitExtra: "    specab: 1\n");
        withAbility.Battle.Random = new ScriptedDraws(0);
        withAbility.Alien.Morale = 100;
        Hurt(withAbility, 10, Plain);
        Assert.Equal(99, withAbility.Alien.Morale);
        var without = Duel(alienExtra: "    selfDestructItem: GRENADE\n" + ArmorScript("damageSpecialUnit", "set morale_loss self_destruct; return;"));
        without.Battle.Random = new ScriptedDraws(0);
        without.Alien.Morale = 100;
        Hurt(without, 10, Plain);
        Assert.Equal(100, without.Alien.Morale);
        // A write to self_destruct explodes nothing, and a write to transform converts nothing, however high the chances.
        var writing = Duel(alienExtra: "    selfDestructItem: GRENADE\n" + ArmorScript("damageSpecialUnit", "set self_destruct 1; return;"));
        writing.Battle.Random = new ScriptedDraws(0);
        Hurt(writing, 10, Plain);
        Assert.False(writing.Battle.HasPendingStates);
        var converting = Duel(soldierExtra: ArmorScript("damageSpecialUnit", "set transform 1; set transform_chance 100; return;"));
        var (attack, _, _) = Shot(converting, converting.Alien);
        converting.Battle.Random = new ScriptedDraws(50);
        Hurt(converting, 10, Plain, attack: attack, victim: converting.Soldier);
        Assert.False(converting.Soldier.Respawn);
    }

    [Fact]
    public void TheAmmunitionsSpecialScriptRunsBeforeTheArmorsAndAnEventAroundBoth()
    {
        var (arena, attack) = Hit(ArmorScript("damageSpecialUnit", "add morale_loss 5; return;"), ItemScript("damageSpecialUnitAmmo", "set morale_loss 20; return;"));
        arena.Alien.Morale = 100;
        Hurt(arena, 40, Plain, attack: attack);
        Assert.Equal(75, arena.Alien.Morale);
        (arena, attack) = Hit(global: Event("damageSpecialUnit", "set fire 2; return;"));
        Hurt(arena, 40, Plain, attack: attack);
        Assert.Equal(2, arena.Alien.Fire);
        // The ammunition's event runs for a damage item only.
        var ammunition = Hit(global: Event("damageSpecialUnitAmmo", "set fire 2; return;"));
        Hurt(ammunition.Arena, 40, Plain, attack: ammunition.Attack);
        Assert.Equal(2, ammunition.Arena.Alien.Fire);
        var withoutItem = Duel(global: Event("damageSpecialUnitAmmo", "set fire 2; return;"));
        Hurt(withoutItem, 40, Plain);
        Assert.Equal(0, withoutItem.Alien.Fire);
    }

    [Fact]
    public void TheSpecialScriptsTransformChanceMakesAVictimThatTheAmmunitionCouldConvertRespawn()
    {
        var clip = "zombieUnit: ALIEN\nzombieUnitChance: 0";
        var arena = Duel(soldierExtra: ArmorScript("damageSpecialUnit", "set transform_chance 100; return;"), clip: clip);
        var (attack, _, _) = Shot(arena, arena.Alien);
        arena.Battle.Random = new ScriptedDraws(50);
        Hurt(arena, 10, Plain, attack: attack, victim: arena.Soldier);
        Assert.Equal((true, "ALIEN"), (arena.Soldier.Respawn, arena.Soldier.SpawnUnit));
        // Without the script the chance 0 converts nothing.
        var plain = Duel(clip: clip);
        var (second, _, _) = Shot(plain, plain.Alien);
        plain.Battle.Random = new ScriptedDraws(0);
        Hurt(plain, 10, Plain, attack: second, victim: plain.Soldier);
        Assert.False(plain.Soldier.Respawn);
        // The transform input says whether the ammunition could convert this victim.
        var reading = Duel(soldierExtra: ArmorScript("damageSpecialUnit", "set morale_loss transform; return;"), clip: clip);
        var (third, _, _) = Shot(reading, reading.Alien);
        reading.Soldier.Morale = 100;
        Hurt(reading, 10, Plain, attack: third, victim: reading.Soldier);
        Assert.Equal(99, reading.Soldier.Morale);
    }

    [Fact]
    public void TheSpecialScriptsSelfDestructChanceBlowsUpAUnitThatIsNotDying()
    {
        var arena = Duel(alienExtra: "    selfDestructItem: GRENADE\n" + ArmorScript("damageSpecialUnit", "set self_destruct_chance 100; return;"), unitExtra: "    specab: 1\n");
        arena.Battle.Random = new ScriptedDraws(0);
        Hurt(arena, 10, Plain);
        Assert.True(arena.Battle.HasPendingStates);
        // A script that clears the chance of a lethal hit keeps the unit from exploding.
        var calm = Duel(alienExtra: "    selfDestructItem: GRENADE\n" + ArmorScript("damageSpecialUnit", "set self_destruct_chance 0; return;"), unitExtra: "    specab: 1\n");
        calm.Battle.Random = new ScriptedDraws(0);
        Hurt(calm, 500, Plain);
        Assert.False(calm.Battle.HasPendingStates);
    }

    // ---- a script that writes the victim ----

    [Fact]
    public void AScriptThatWritesTheVictimDuringTheHitIsFollowedByTheHitsOwnWrites()
    {
        // The hit script sets the stun before the damage is applied; the damage script's own values are taken from the unit as it stands.
        var (arena, attack) = Hit(ArmorScript("hitUnit", "unit.setStun 7;" + HitReturn));
        Hurt(arena, 40, Plain, attack: attack);
        var unscripted = Hit();
        Hurt(unscripted.Arena, 40, Plain, attack: unscripted.Attack);
        Assert.Equal(unscripted.Arena.Alien.StunLevel + 7, arena.Alien.StunLevel);
        // The health a hit script writes is the one the damage subtracts from.
        (arena, attack) = Hit(ArmorScript("hitUnit", "unit.setHealth 50;" + HitReturn));
        Hurt(arena, 40, Plain, attack: attack);
        Assert.Equal(10, arena.Alien.Health);
        // The damage script's write to the health is followed by the hit's own subtraction.
        (arena, attack) = Hit(ArmorScript("damageUnit", "unit.setHealth 80; return;"));
        Hurt(arena, 40, Plain, attack: attack);
        Assert.Equal(40, arena.Alien.Health);
        // A special script that sets the unit alight is overridden by its own fire output, which started from the unit's fire before the script ran.
        (arena, attack) = Hit(ArmorScript("damageSpecialUnit", "unit.setFire 9; return;"));
        Hurt(arena, 40, Plain, attack: attack);
        Assert.Equal(0, arena.Alien.Fire);
        var plain = Hit();
        Hurt(plain.Arena, 40, Plain, attack: plain.Attack);
        Assert.True(arena.Battle.Revision > plain.Arena.Battle.Revision);
    }

    // ---- the skill ----

    [Fact]
    public void ASkillsHitIsHandedTheSkillButAnAttackOfNoneInTheSameCommandIsNot()
    {
        var (arena, gun) = BattleSkillTests.Open(BattleSkillTests.Aim, Event("hitUnit", "if neq skill null; set power 1; end;" + HitReturn));
        var clip = arena.Battle.Items.First(item => item.Id == gun.AmmoSlots[0]);
        arena.Battle.Random = new ScriptedDraws(0);
        int Lost(BattleActionType type, bool inSkill)
        {
            var before = arena.Alien.Health;
            var attack = new BattleAttack(type, arena.Soldier, gun, clip);
            Func<CampaignReason?> hit = () =>
            {
                arena.Battle.DamageUnit(arena.Alien, new BattlePosition(-6, 0, 10), 40, Plain, attack, -1, -1);
                return null;
            };
            if (inSkill) arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_AIM", BattleAimKind.AimedShot, gun.Id, hit);
            else hit();
            return before - arena.Alien.Health;
        }

        // The skill's own attack; then the chain explosion or fire the skill user set off (an attack of none) and the same shot outside the skill see no skill rules.
        Assert.Equal(1, Lost(BattleActionType.AimedShot, inSkill: true));
        Assert.NotEqual(1, Lost(BattleActionType.None, inSkill: true));
        Assert.NotEqual(1, Lost(BattleActionType.AimedShot, inSkill: false));
    }

    // ---- saved and loaded ----

    [Fact]
    public void AScriptedBattleSavedAndLoadedShootsLikeTheNeverSavedBattle()
    {
        var (control, gun, _) = BattleShootingTests.Load(
            clip: "power: 10\ndamageType: 1\ndamageAlter: {RandomType: 3}" + ItemScript("damageUnitAmmo", "add to_health 1; return;"),
            alienExtra: ArmorScripts(("hitUnit", "set power 25; set part 3; set side 2;" + HitReturn), ("damageUnit", "add to_stun 5; return;"), ("damageSpecialUnit", "set fire 2; add morale_loss 3; return;")));
        var restored = CampaignState.Restore(control.Campaign.Capture(), control.Campaign.Content, new SplitMix64RandomSource(3), TerrainFiles(Terrain));
        var loaded = Battle(restored);
        Assert.IsType<BattleScriptHooks>(loaded.Hooks);
        loaded.Random = new ScriptedDraws(0);
        var reloaded = control with { Campaign = restored, Battle = loaded, Soldier = loaded.Units.Single(unit => unit.Id == control.Soldier.Id), Alien = loaded.Units.Single(unit => unit.Id == control.Alien.Id) };
        reloaded.See();

        static (int Health, int Stun, int Morale, int Fire, int Side, int Part) Shoot(Arena arena, int gunId)
        {
            Assert.Null(arena.Battle.ShootAction(BattleResearchGate.Everything, arena.Soldier.Id, gunId, BattleAimKind.AimedShot, new BattlePosition(15, 10, 0), false, null));
            return (arena.Alien.Health, arena.Alien.StunLevel, arena.Alien.Morale, arena.Alien.Fire, arena.Alien.FatalShotSide, arena.Alien.FatalShotBodyPart);
        }

        var expected = Shoot(control, gun.Id);
        Assert.Equal((74, BattleUnit.SideRight, 3), (expected.Health, expected.Side, expected.Part));
        Assert.Equal(2, expected.Fire);
        Assert.Equal(expected, Shoot(reloaded, gun.Id));
    }
}
