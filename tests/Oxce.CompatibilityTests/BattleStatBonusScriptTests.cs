using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Runtime;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S5: the stat bonus scripts bound (<c>damageBonus</c>, <c>meleeBonus</c>, <c>accuracyMultiplier</c>, <c>meleeMultiplier</c>, <c>throwMultiplier</c>,
/// <c>closeQuartersMultiplier</c>, <c>psiDefence</c>, <c>meleeDodge</c> and the recoveries, whose battle effects <c>BattleUnitTurnTests</c> pins): an owner's code on the parser's
/// inputs, the global events around a coefficient bonus (the generated script runs between them), and the generated script equal to the native evaluation.
/// </summary>
public sealed class BattleStatBonusScriptTests
{
    private static string Event(string parser, string code, int offset = 1) =>
        $"\nextended:\n  scripts:\n    {parser}:\n      - new: global-{parser}\n        offset: {offset}\n        code: |\n          {code}\n";

    private static BattleItem GunOf(Arena arena) => arena.Battle.InventoryOf(arena.Soldier).First(static item => item.ItemType == "GUN");

    private static RuleStatBonus Rule(Arena arena, string key) => key switch
    {
        "damageBonus" => arena.Rules.BattleItem("GUN").Combat.StatBonuses.Damage,
        "meleeBonus" => arena.Rules.BattleItem("GUN").Combat.StatBonuses.Melee,
        "accuracyMultiplier" => arena.Rules.BattleItem("GUN").Combat.StatBonuses.Accuracy,
        "meleeMultiplier" => arena.Rules.BattleItem("GUN").Combat.StatBonuses.MeleeMultiplier,
        "throwMultiplier" => arena.Rules.BattleItem("GUN").Combat.StatBonuses.Throw,
        _ => arena.Rules.BattleItem("GUN").Combat.StatBonuses.CloseQuarters,
    };

    private static readonly (string Key, BattleStatBonusKind Kind)[] Items =
    [
        ("damageBonus", BattleStatBonusKind.Damage), ("meleeBonus", BattleStatBonusKind.MeleeBonus), ("accuracyMultiplier", BattleStatBonusKind.Accuracy),
        ("meleeMultiplier", BattleStatBonusKind.MeleeMultiplier), ("throwMultiplier", BattleStatBonusKind.Throw), ("closeQuartersMultiplier", BattleStatBonusKind.CloseQuarters),
    ];

    private static int Bonus(Arena arena, BattleStatBonusKind kind, RuleStatBonus bonus, int external = 0, BattleActionType type = BattleActionType.AimedShot) =>
        arena.Battle.AttackBonus(kind, "GUN", bonus, arena.Soldier, GunOf(arena), type, external);

    [Fact]
    public void ABattleWhoseBonusesAreAllCoefficientsBindsNoScriptAndKeepsTheDefaultHooks()
    {
        var arena = Duel(gun: "damageBonus: {strength: 1}\naccuracyMultiplier: {firing: 0.5}");
        Assert.IsType<DefaultBattleHooks>(arena.Battle.Hooks);
    }

    [Theory]
    [InlineData("damageBonus")]
    [InlineData("meleeBonus")]
    [InlineData("accuracyMultiplier")]
    [InlineData("meleeMultiplier")]
    [InlineData("throwMultiplier")]
    [InlineData("closeQuartersMultiplier")]
    public void AnItemsBonusWrittenAsCodeReplacesTheCoefficientsAndStartsFromTheExternalBonus(string key)
    {
        var kind = Items.Single(item => item.Key == key).Kind;
        var scripted = Duel(gun: $"{key}: \"add bonus 7; return bonus;\"");
        Assert.IsType<BattleScriptHooks>(scripted.Battle.Hooks);
        Assert.Equal(17, Bonus(scripted, kind, Rule(scripted, key), 10));
        // The same as the coefficients that add 7 to the external bonus.
        var coefficients = Duel(gun: $"{key}: {{flatOne: 7}}");
        Assert.Equal(17, Bonus(coefficients, kind, Rule(coefficients, key), 10));
        // A script that returns what it was given changes nothing, and one that sets the bonus replaces it.
        Assert.Equal(10, Bonus(Duel(gun: $"{key}: \"return bonus;\""), kind, Rule(Duel(gun: $"{key}: \"return bonus;\""), key), 10));
        Assert.Equal(3, Bonus(Duel(gun: $"{key}: \"set bonus 3; return bonus;\""), kind, Rule(Duel(gun: $"{key}: \"set bonus 3; return bonus;\""), key), 10));
    }

    [Fact]
    public void AnAccuracyMultiplierWrittenAsCodeIsTheMultiplierOfTheFiringAccuracy()
    {
        // BattleUnit::getFiringAccuracy: the weapon's multiplier times the aimed accuracy over 100 (the soldier does not kneel).
        var coefficients = Duel(gun: "accuracyAimed: 100\naccuracyMultiplier: {flatHundred: 0.8}");
        var scripted = Duel(gun: "accuracyAimed: 100\naccuracyMultiplier: \"set bonus 80; return bonus;\"");
        var expected = coefficients.Battle.FiringAccuracy(coefficients.Soldier, GunOf(coefficients), BattleActionType.AimedShot);
        Assert.True(expected > 0);
        Assert.Equal(expected, scripted.Battle.FiringAccuracy(scripted.Soldier, GunOf(scripted), BattleActionType.AimedShot));
        Assert.NotEqual(expected, Duel(gun: "accuracyAimed: 100\naccuracyMultiplier: \"set bonus 40; return bonus;\"") is var half ? half.Battle.FiringAccuracy(half.Soldier, GunOf(half), BattleActionType.AimedShot) : 0);
    }

    [Theory]
    [InlineData("psiDefence")]
    [InlineData("meleeDodge")]
    public void AnArmorsBonusWrittenAsCodeRunsOnTheUnitsArmor(string key)
    {
        var kind = key == "psiDefence" ? BattleStatBonusKind.PsiDefence : BattleStatBonusKind.MeleeDodge;
        var arena = Duel(soldierExtra: $"    {key}: \"set bonus 11; return bonus;\"\n");
        var armor = arena.Battle.ArmorOf(arena.Soldier).StatBonuses;
        Assert.Equal(11, arena.Battle.ArmorBonus(kind, arena.Soldier, key == "psiDefence" ? armor.PsiDefence : armor.MeleeDodge));
        var coefficients = Duel(soldierExtra: $"    {key}: {{flatOne: 11}}\n");
        var native = coefficients.Battle.ArmorOf(coefficients.Soldier).StatBonuses;
        Assert.Equal(11, coefficients.Battle.ArmorBonus(kind, coefficients.Soldier, key == "psiDefence" ? native.PsiDefence : native.MeleeDodge));
    }

    [Theory]
    [InlineData("unit.getId bonus;", 0)]
    [InlineData("weapon.getId bonus;", 1)]
    [InlineData("ammo.getId bonus;", 2)]
    [InlineData("set bonus battle_action;", 3)]
    [InlineData("set bonus external_bonuses;", 4)]
    public void TheScriptReadsTheUnitTheWeaponTheAmmoTheActionAndTheExternalBonus(string statement, int which)
    {
        var arena = Duel(gun: $"damageBonus: \"{statement} return bonus;\"");
        var gun = GunOf(arena);
        var ammo = arena.Battle.AmmoForActionType(gun, BattleActionType.AimedShot);
        Assert.NotNull(ammo);
        var expected = which switch { 0 => arena.Soldier.Id, 1 => gun.Id, 2 => ammo.Id, 3 => (int)BattleActionType.AimedShot, _ => 25 };
        Assert.Equal(expected, Bonus(arena, BattleStatBonusKind.Damage, Rule(arena, "damageBonus"), 25));
        // A bonus read with no unit (a flare nobody carried) has none: the script's unit is null, whose id reads 0.
        Assert.Equal(which == 0 ? 0 : expected, arena.Battle.Hooks.StatBonus(arena.Battle, BattleStatBonusKind.Damage, "GUN", Rule(arena, "damageBonus"),
            new BattleBonusContext(null, gun, ammo, BattleActionType.AimedShot), 25));
    }

    [Fact]
    public void AZeroDivisorEndsThatProgramOnlyAndTheEventsAroundItStillRun()
    {
        var arena = Duel(gun: "damageBonus: \"set bonus 9; div bonus 0; set bonus 100; return bonus;\"", global: Event("damageBonusBonusStats", "add bonus 1; return bonus;"));
        // (ADR 0045: the script's error returns with the registers as they stand, and the chain goes on.)
        Assert.Equal(10, Bonus(arena, BattleStatBonusKind.Damage, Rule(arena, "damageBonus"), 3));
    }

    [Fact]
    public void AGlobalEventAroundACoefficientBonusRunsBeforeAndAfterTheCoefficientsAsTheGeneratedScriptSitsBetweenThem()
    {
        // The coefficients add 5 to the external bonus. After: (10 + 5) doubled. Before: (10 doubled) + 5.
        const string Gun = "damageBonus: {flatOne: 5}";
        var after = Duel(gun: Gun, global: Event("damageBonusBonusStats", "mul bonus 2; return bonus;"));
        var before = Duel(gun: Gun, global: Event("damageBonusBonusStats", "mul bonus 2; return bonus;", offset: -1));
        Assert.Equal((30, 25), (Bonus(after, BattleStatBonusKind.Damage, Rule(after, "damageBonus"), 10), Bonus(before, BattleStatBonusKind.Damage, Rule(before, "damageBonus"), 10)));
        // An item with no key of its own has the default (accuracy multiplier: the firing stat); the event wraps it too, and an event of another parser does not.
        var other = Duel(global: Event("meleeBonusBonusStats", "set bonus 77; return bonus;"));
        Assert.Equal(other.Battle.FiringAccuracy(other.Soldier, GunOf(other), BattleActionType.AimedShot), Duel().Battle.FiringAccuracy(Duel().Soldier, GunOf(Duel()), BattleActionType.AimedShot));
        var wrapped = Duel(global: Event("accuracyMultiplierBonusStats", "mul bonus 2; return bonus;"));
        var plain = Duel();
        Assert.Equal(plain.Battle.FiringAccuracy(plain.Soldier, GunOf(plain), BattleActionType.AimedShot) * 2, wrapped.Battle.FiringAccuracy(wrapped.Soldier, GunOf(wrapped), BattleActionType.AimedShot));
    }

    /// <summary>Asks for the soldier's accuracy bonus while the alien thinks, twice as it stands and again after each write, and counts the answers kept.</summary>
    private sealed class BonusReader(Arena arena) : IBattleAiDecider
    {
        public List<(int Bonus, int Kept)> Read { get; } = [];

        public void Think(BattleState battle, BattleAiAction action)
        {
            void Ask() => Read.Add((Bonus(arena, BattleStatBonusKind.Accuracy, Rule(arena, "accuracyMultiplier")), battle.ThinkStatBonuses!.Count));
            if (Read.Count == 0)
            {
                Ask();
                Ask();
                arena.Soldier.Health -= 5;
                Ask();
                GunOf(arena).SetTrialFuse(3, true);
                Assert.Empty(battle.ThinkStatBonuses!);
                Read.Add((Bonus(arena, BattleStatBonusKind.Accuracy, Rule(arena, "accuracyMultiplier"), 100), battle.ThinkStatBonuses!.Count));
                Ask();
            }
            action.Target = action.Actor.RequiredPosition;
        }
    }

    [Fact]
    public void AStatBonusIsKeptWhileTheAiThinksUntilTheBattleChangesAndAtNoOtherTime()
    {
        var arena = Duel(gun: "accuracyMultiplier: \"var int h; unit.getHealth h; add bonus h; return bonus;\"");
        var health = arena.Soldier.Health;
        var reader = new BonusReader(arena);
        arena.Battle.AiDecider = reader;
        Assert.Null(arena.Battle.ThinkStatBonuses);
        Assert.DoesNotContain(arena.Campaign.Execute(new EndTurn(arena.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
        Assert.Equal([(health, 1), (health, 1), (health - 5, 1), (health + 95, 1), (health - 5, 2)], reader.Read);
        Assert.Null(arena.Battle.ThinkStatBonuses);
    }

    [Fact]
    public void AnEventSeesNoUnitWhereTheReferenceHasNone()
    {
        // A bonus with no unit adds none of its terms (a flare nobody carried): only the events change the external bonus.
        var arena = Duel(gun: "damageBonus: {strength: 1}", global: Event("damageBonusBonusStats", "add bonus 1; return bonus;"));
        var rule = Rule(arena, "damageBonus");
        Assert.Equal(11, arena.Battle.Hooks.StatBonus(arena.Battle, BattleStatBonusKind.Damage, "GUN", rule, new BattleBonusContext(null), 10));
        Assert.Equal(10 + arena.Soldier.Stats.Strength + 1, arena.Battle.Hooks.StatBonus(arena.Battle, BattleStatBonusKind.Damage, "GUN", rule, new BattleBonusContext(arena.Soldier), 10));
    }

    private static IEnumerable<float> EdgeCoefficients()
    {
        // The coefficients where one multiplication by 1,000,000 and the reference's two by 1000 (single precision) differ in the integer they truncate to.
        for (var thousandths = 1; thousandths < 20000; thousandths++)
        {
            var value = thousandths / 1000f;
            if ((int)(value * 1000000f) != (int)(value * 1000f * 1000f)) yield return value;
        }
        yield return 0.0005f;
        yield return -0.0005f;
        yield return 1.0000001f;
        yield return 0.123456789f;
        yield return -2.5f;
    }

    [Fact]
    public void TheGeneratedScriptOfEveryStatEqualsTheNativeEvaluationAtTheRoundingEdges()
    {
        var edges = EdgeCoefficients().Take(12).ToArray();
        Assert.True(edges.Length > 5);
        var arena = Duel(global: Event("damageBonusBonusStats", "return bonus;"));
        var soldier = arena.Soldier;
        soldier.Stats = soldier.Stats with { TimeUnits = 53, Stamina = 47, Health = 91, Bravery = 37, Reactions = 61, Firing = 73, Throwing = 49, Strength = 29, PsiStrength = 41, PsiSkill = 67, Melee = 83, Mana = 23 };
        soldier.Health = 70;
        soldier.TimeUnits = 31;
        soldier.Energy = 17;
        soldier.Morale = 59;
        soldier.StunLevel = 13;
        var owner = 0;
        var checkedCount = 0;
        foreach (var stat in RuleStatBonus.StatNames)
            foreach (var external in new[] { 0, 7, -9, 100 })
            {
                var coefficients = new[] { edges[owner % edges.Length], edges[(owner + 3) % edges.Length], owner % 5 == 0 ? 0.25f : 0f, owner % 7 == 0 ? -0.001f : 0f };
                var bonus = new RuleStatBonus(Array.AsReadOnly([new StatBonusTerm(stat, Array.AsReadOnly(coefficients)), new StatBonusTerm("flatOne", Array.AsReadOnly([edges[(owner + 5) % edges.Length]]))]));
                var context = new BattleBonusContext(soldier);
                // (The owner's name is the cache key of its script: each case is its own.)
                var scripted = arena.Battle.Hooks.StatBonus(arena.Battle, BattleStatBonusKind.Damage, "CASE" + owner++, bonus, context, external);
                Assert.Equal(bonus.Evaluate(soldier, external), scripted);
                checkedCount++;
            }
        Assert.Equal(RuleStatBonus.StatNames.Count() * 4, checkedCount);
    }

    [Fact]
    public void TheCoefficientIsScaledByTheReferencesTwoMultiplicationsBy1000()
    {
        // RuleStatBonus.cpp:395: (int)(c * 1000 * 1000) in single precision. For 0.065 one multiplication by 1,000,000 truncates to 64,999 and the reference's two to 65,000.
        Assert.Equal(65000, RuleStatBonus.Scaled(0.065f));
        Assert.NotEqual((int)(0.065f * (float)1000000), RuleStatBonus.Scaled(0.065f));
        // A flat hundred of 0.065 is 6,500 after the polynomial and rounds to 7; a scaled 64,999 reads 6,499 and rounds to 6.
        var arena = Duel(gun: "damageBonus: {flatHundred: 0.065}");
        var bonus = Rule(arena, "damageBonus");
        Assert.Equal(7, bonus.Evaluate(arena.Soldier, 0));
        Assert.Equal(7, arena.Battle.AttackBonus(BattleStatBonusKind.Damage, "GUN", bonus, arena.Soldier, GunOf(arena), BattleActionType.AimedShot));
        // The script the content compiles for the same bonus (ContentSnapshot's generator) scales the coefficient the same way.
        var runner = new BattleScriptRunner(arena.Campaign.ScriptTags);
        var script = runner.Find("damageBonusBonusStats", "items", "GUN") ?? throw new InvalidOperationException("The content compiles no script for the bonus.");
        script.Inputs[BattleScriptRunner.InputIndex("damageBonusBonusStats", "unit")] = ScriptRuntimeValue.FromReference(arena.Soldier);
        script.Outputs[0] = ScriptRuntimeValue.FromScalar(0);
        script.Run(arena.Battle);
        Assert.Equal(7, script.Outputs[0].Scalar);
    }

    [Theory]
    [InlineData(RuntimeBattleItem.GrenadeBattleType)]
    [InlineData(RuntimeBattleItem.ProximityGrenadeBattleType)]
    [InlineData(RuntimeBattleItem.PsiAmpBattleType)]
    public void AGrenadeOrAPsiAmplifierIsItsOwnAmmunitionForTheScript(int battleType)
    {
        // RuleItem::UpdateAmmo: the item itself, where a gun's ammunition is its clip.
        const string Reads = "damageBonus: \"ammo.getId bonus; return bonus;\"";
        int Read(Arena arena)
        {
            var item = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "GUN");
            Assert.NotEqual(0, item.Id);
            var read = arena.Battle.AttackBonus(BattleStatBonusKind.Damage, "GUN", Rule(arena, "damageBonus"), arena.Soldier, item, BattleActionType.Throw);
            return read == item.Id ? -1 : read;
        }
        // (-1: the ammunition is the item.)
        Assert.Equal(-1, Read(Duel(gun: Reads, more: rules => rules.Replace("- type: GUN\n    battleType: 1\n", $"- type: GUN\n    battleType: {battleType}\n", StringComparison.Ordinal))));
        Assert.NotEqual(-1, Read(Duel(gun: Reads)));
    }

    [Fact]
    public void TheScriptReadsTheSkillOfTheUnitsRunningActionAndNoneOtherwise()
    {
        const string Skills = "\nsoldiers:\n  - type: RECRUIT\n    skills: [SKILL_AIM]\nskills:\n  - type: SKILL_AIM\n    targetMode: 9\n    battleType: 1\n    costUse: {time: 7}\n";
        var arena = Duel(gun: "damageBonus: \"if neq skill null; set bonus 55; end; return bonus;\"", more: static rules => rules + Skills);
        var rule = Rule(arena, "damageBonus");
        Assert.Equal(0, Bonus(arena, BattleStatBonusKind.Damage, rule));
        var inside = -1;
        Assert.Null(arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_AIM", BattleAimKind.AimedShot, GunOf(arena).Id, () =>
        {
            inside = Bonus(arena, BattleStatBonusKind.Damage, rule);
            return null;
        }));
        Assert.Equal(55, inside);
    }
}
