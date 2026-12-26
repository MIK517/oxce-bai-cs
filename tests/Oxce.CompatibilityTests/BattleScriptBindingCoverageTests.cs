using Oxce.Mods.Rulesets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Compilation;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>Phase 7 branch 6 S7 (audit closure): the getters the first two parts left untested, the null cases and the assignment forms.</summary>
public sealed partial class BattleScriptBindingTests
{
    private const string Flare = "- type: AMP\n    battleType: 9";

    private static void Check(Arena arena, (string Statement, int Expected)[] cases)
    {
        foreach (var (statement, expected) in cases)
            Assert.True(expected == Answer(arena, statement), statement);
    }

    private static int Hostile => (int)BattleFaction.Hostile;

    [Fact]
    public void EveryUnitGetterReadsTheUnitsOwnField()
    {
        var arena = Make();
        var soldier = arena.Soldier;
        soldier.Floating = true;
        soldier.Kneeled = true;
        soldier.Aggression = 4;
        soldier.DirectionTurret = 5;
        soldier.Gender = 1;
        soldier.RankIntUnified = 6;
        soldier.OriginalMovementType = 3;
        soldier.MoveCosts = new RuntimeArmorMoveCosts((11, 12), (21, 22), (31, 32), (41, 42));
        soldier.TurnsSinceSpotted[Hostile] = 9;
        soldier.TurnsLeftSpottedForSnipers[Hostile] = 4;
        soldier.TurnsSinceStunned = 7;
        soldier.Experience = soldier.Experience with { Firing = 13, Melee = 14, PsiSkill = 15, PsiStrength = 16, Reactions = 17, Strength = 18, Throwing = 19, Bravery = 20 };
        soldier.Recolor.Add(new BattleRecolor(0x30, 0x50));
        arena.Alien.PreviousOwnerId = soldier.Id;
        Check(arena,
        [
            ("observer_unit.getRank current_visibility;", soldier.Rank),
            ("observer_unit.getRankUnified current_visibility;", 6),
            ("observer_unit.getGender current_visibility;", 1),
            ("observer_unit.isFloating current_visibility;", 1),
            ("target_unit.isFloating current_visibility;", 0),
            ("observer_unit.isKneeled current_visibility;", 1),
            ("observer_unit.getMana current_visibility;", soldier.Mana),
            ("observer_unit.getManaMax current_visibility;", soldier.Stats.Mana),
            ("observer_unit.getEnergy current_visibility;", soldier.Energy),
            ("observer_unit.getAggression current_visibility;", 4),
            ("observer_unit.getTurretDirection current_visibility;", 5),
            ("observer_unit.getIntelligence current_visibility;", BattleState.IntelligenceOf(soldier)),
            ("observer_unit.isFearable current_visibility;", BattleState.IsFearable(BattleState.ArmorOf(arena.Rules, soldier)) ? 1 : 0),
            ("observer_unit.isWoundable current_visibility;", BattleState.IsWoundable(BattleState.ArmorOf(arena.Rules, soldier), soldier) ? 1 : 0),
            ("target_unit.isWoundable current_visibility;", BattleState.IsWoundable(BattleState.ArmorOf(arena.Rules, arena.Alien), arena.Alien) ? 1 : 0),
            ("observer_unit.getReactionScore current_visibility;", (int)soldier.ReactionScore),
            ("observer_unit.getMovementType current_visibility;", soldier.MovementType),
            ("observer_unit.getOriginalMovementType current_visibility;", 3),
            ("observer_unit.MoveCost.getBaseTimePercent current_visibility;", 11),
            ("observer_unit.MoveCost.getBaseEnergyPercent current_visibility;", 12),
            ("observer_unit.MoveCost.getBaseFlyTimePercent current_visibility;", 21),
            ("observer_unit.MoveCost.getBaseFlyEnergyPercent current_visibility;", 22),
            ("observer_unit.MoveCost.getBaseClimbTimePercent current_visibility;", 31),
            ("observer_unit.MoveCost.getBaseClimbEnergyPercent current_visibility;", 32),
            ("observer_unit.MoveCost.getBaseNormalTimePercent current_visibility;", 41),
            ("observer_unit.MoveCost.getBaseNormalEnergyPercent current_visibility;", 42),
            ("observer_unit.getOverKillDamage current_visibility;", arena.Battle.OverKillDamage(soldier)),
            ("observer_unit.getTurnsSinceSpotted current_visibility;", 9),
            ("observer_unit.getTurnsLeftSpottedForSnipers current_visibility;", 4),
            ("observer_unit.getTurnsSinceStunned current_visibility;", 7),
            ("observer_unit.getTileShade current_visibility;", arena.Map.Shade(arena.Tile(10, 10))),
            ("observer_unit.Exp.getFiring current_visibility;", 13),
            ("observer_unit.Exp.getMelee current_visibility;", 14),
            ("observer_unit.Exp.getPsiSkill current_visibility;", 15),
            ("observer_unit.Exp.getPsiStrength current_visibility;", 16),
            ("observer_unit.Exp.getReactions current_visibility;", 17),
            ("observer_unit.Exp.getStrength current_visibility;", 18),
            ("observer_unit.Exp.getThrowing current_visibility;", 19),
            ("observer_unit.Exp.getBravery current_visibility;", 20),
            // getRecolor maps a pixel of the matching colour group; another group is left alone.
            ("set current_visibility 0x35; observer_unit.getRecolor current_visibility;", 0x55),
            ("set current_visibility 0x45; observer_unit.getRecolor current_visibility;", 0x45),
            // reduceByBravery(change) = (110 - bravery) * change / 100; reduceByResistance by the armor's modifier of the damage type, 0 for a type out of range.
            ($"set current_visibility 50; observer_unit.reduceByBravery current_visibility;", (110 - soldier.Stats.Bravery) * 50 / 100),
            ("set current_visibility 50; observer_unit.reduceByResistance current_visibility 1;", BattleState.ReduceByResistance(BattleState.ArmorOf(arena.Rules, soldier), 50, 1)),
            ("set current_visibility 50; observer_unit.reduceByResistance current_visibility 20;", 50),
            ("set current_visibility 50; observer_unit.reduceByResistance current_visibility -1;", 50),
            // getRuleUnit is null for a soldier and the unit's rule for an alien; the pointer is the mod's own.
            ("var ptr RuleUnit r; observer_unit.getRuleUnit r; if eq r null; set current_visibility 1; end;", 1),
            ("var ptr RuleUnit r; var ptr RuleUnit m; target_unit.getRuleUnit r; rules.getRuleUnit m \"" + arena.Alien.UnitType + "\"; if and neq r null eq r m; set current_visibility 1; end;", 1),
            ("var ptr BattleUnit o; target_unit.getPreviousOwner o; o.getId current_visibility;", soldier.Id),
            ("var ptr BattleUnit o; observer_unit.getPreviousOwner o; if eq o null; set current_visibility 1; end;", 1),
        ]);
        // The camouflage branch: another unit's armor camouflage nerfs the view distance, the viewer's anti-camouflage gives it back.
        var other = BattleState.ArmorOf(arena.Rules, arena.Alien);
        var own = BattleState.ArmorOf(arena.Rules, soldier);
        Assert.Equal(BattleSight.MaxViewDistance(soldier.Vision.MaxViewDistanceAtDark, other.CamouflageAtDark, own.AntiCamouflageAtDark),
            Answer(arena, "observer_unit.getMaxViewDistanceAtDark current_visibility target_unit;"));
        Assert.Equal(BattleSight.MaxViewDistance(soldier.Vision.MaxViewDistanceAtDay, other.CamouflageAtDay, own.AntiCamouflageAtDay),
            Answer(arena, "observer_unit.getMaxViewDistanceAtDay current_visibility target_unit;"));
        // A hand weapon: the left hand answers what the left hand holds (null when empty).
        var left = arena.Battle.Inventory.HandItem(soldier, right: false);
        Assert.Equal(left?.Id ?? 0, Answer(arena, "var ptr BattleItem i; observer_unit.getLeftHandWeapon i; i.getId current_visibility;"));
    }

    [Fact]
    public void EveryItemGetterReadsTheItemsOwnField()
    {
        var arena = Make();
        var soldier = arena.Soldier;
        var carried = arena.Battle.OrderedInventoryOf(soldier).ToArray();
        var item = carried[0];
        item.IsAmmo = true;
        item.IsSpecialWeapon = true;
        item.HealQuantity = 2;
        item.PainKillerQuantity = 3;
        item.StimulantQuantity = 5;
        item.InventoryMoveCostPercent = 77;
        item.FuseEnabled = true;
        item.FuseTimer = 4;
        item.PreviousOwnerUnitId = arena.Alien.Id;
        item.CorpseUnitId = arena.Alien.Id;
        var weight = item.Rule.Weight + item.AmmoSlots.Where(id => id is { } held && held != item.Id).Sum(id => arena.Battle.ItemById(id!.Value)!.Rule.Weight);
        var load = FirstItem;
        Check(arena,
        [
            (load + "i.getTotalWeight current_visibility;", weight),
            (load + "i.isAmmo current_visibility;", 1),
            (load + "i.isSpecialWeapon current_visibility;", 1),
            (load + "i.getHealQuantity current_visibility;", 2),
            (load + "i.getPainKillerQuantity current_visibility;", 3),
            (load + "i.getStimulantQuantity current_visibility;", 5),
            (load + "i.InventoryMoveCost.getBaseTimePercent current_visibility;", 77),
            (load + "i.isFuseEnabled current_visibility;", 1),
            (load + "i.getFuseTimer current_visibility;", 4),
            (load + "var ptr BattleUnit u; i.getPreviousOwner u; u.getId current_visibility;", arena.Alien.Id),
            (load + "var ptr BattleUnit u; i.getBattleUnit u; u.getId current_visibility;", arena.Alien.Id),
            (load + "var ptr BattleUnit u; i.getOwner u; u.getId current_visibility;", soldier.Id),
            (load + "var ptr RuleInventory s; i.getSlot s; if neq s null; set current_visibility 1; end;", 1),
            // A flare-less item does not glow.
            (load + "i.getGlow current_visibility;", 0),
        ]);
        // An item with no clip size reads 255 rounds (BattleItem::getAmmoQuantity), whatever the field holds.
        var clipless = carried.FirstOrDefault(static candidate => candidate.Rule.ClipSize == -1);
        if (clipless is not null)
        {
            var index = Array.IndexOf(carried, clipless);
            Assert.Equal(255, Answer(arena, $"var ptr BattleItem i; observer_unit.getInventoryItem i {index}; i.getAmmoQuantity current_visibility;"));
        }
        // No previous owner: null.
        item.PreviousOwnerUnitId = null;
        Assert.Equal(1, Answer(arena, load + "var ptr BattleUnit u; i.getPreviousOwner u; if eq u null; set current_visibility 1; end;"));
    }

    [Fact]
    public void AnItemWithNoClipSizeReadsTwoHundredFiftyFiveRounds()
    {
        // A clipless gun: the rules text gives it no clip size.
        var clipless = Flat(edit: rules => Replaced(rules, "  - type: GUN\n", "  - type: GUN\n    clipSize: -1\n"));
        var gun = clipless.Battle.OrderedInventoryOf(clipless.Soldier).First(static candidate => candidate.Rule.ClipSize == -1);
        gun.AmmoQuantity = -1;
        var index = Array.IndexOf(clipless.Battle.OrderedInventoryOf(clipless.Soldier).ToArray(), gun);
        Assert.Equal(255, Answer(clipless, $"var ptr BattleItem i; observer_unit.getInventoryItem i {index}; i.getAmmoQuantity current_visibility;"));
    }

    private sealed class CountingHooks : IBattleHooks
    {
        public int Calls { get; private set; }

        public int StatBonus(BattleState battle, BattleStatBonusKind kind, string owner, RuleStatBonus bonus, in BattleBonusContext context, int external)
        {
            Calls++;
            return bonus.Evaluate(context.Unit, external);
        }
    }

    [Fact]
    public void AFlaresGlowIsThePredicateAloneAndRunsNoStatBonus()
    {
        var arena = Flat(edit: rules => Replaced(rules, Flare, Flare + "\n  - type: FLARE\n    battleType: 10\n    power: 8\n  - type: FLARE_FUSED\n    battleType: 10\n    power: 6\n    fuseType: 0"));
        var soldier = arena.Soldier;
        var hooks = new CountingHooks();
        arena.Battle.Hooks = hooks;
        BattleItem Hold(string type, string slot)
        {
            var held = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), type);
            held.OwnerUnitId = soldier.Id;
            held.Slot = slot;
            arena.Battle.AddItem(held);
            return held;
        }
        Hold("FLARE", "STR_BACKPACK");
        var fused = Hold("FLARE_FUSED", "STR_BACKPACK");
        string GlowOf(string type) =>
            $"var ptr BattleItem i; var ptr RuleItem r; rules.getRuleItem r \"{type}\"; observer_unit.getInventoryItem i r; i.getGlow current_visibility;";
        var glowOfLeft = GlowOf("FLARE");
        var glowOfRight = GlowOf("FLARE_FUSED");
        var before = hooks.Calls;
        Assert.Equal(1, Answer(arena, glowOfLeft));
        Assert.Equal(0, Answer(arena, glowOfRight)); // a fused flare glows only once its fuse runs
        Assert.Equal(before, hooks.Calls); // the glow range (the damage bonus) is not evaluated
        fused.SetFuseTimer(2, fused.BattleRule);
        Assert.Equal(1, Answer(arena, glowOfRight));
        Assert.Equal(before, hooks.Calls);
    }

    [Fact]
    public void AnIntegerGetterOfANullRuleItemAnswersZero()
    {
        var arena = Make();
        var empty = "var ptr BattleItem w; var ptr RuleItem r; target_unit.getLeftHandWeapon w; w.getRuleItem r; ";
        var alienHasLeft = arena.Battle.Inventory.HandItem(arena.Alien, right: false) is not null;
        Assert.False(alienHasLeft);
        foreach (var getter in new[] { "getWeight", "getBattleType", "getPower", "getMeleePower", "getAccuracyAimed", "getAccuracyThrow", "isTwoHanded", "isBlockingBothHands", "isSingleTarget", "getArmorValue", "getWaypoints" })
            Assert.True(0 == Answer(arena, empty + $"set current_visibility 9; r.{getter} current_visibility;"), getter);
        Assert.Equal(0, Answer(arena, empty + "set current_visibility 9; r.hasCategory current_visibility \"X\";"));
        Assert.Equal(1, Answer(arena, empty + "var ptr RuleDamageType d; r.getDamageType d; if eq d null; set current_visibility 1; end;"));
    }

    [Fact]
    public void TheRuleLookupsAndTheRuleGettersOfTheUnitsAnswerTheRulesOwnValues()
    {
        // The alien's unit rule names a unit to spawn (another unit type, so a getter that answered its receiver would fail), a live alien item and a recovery
        // item, so each RuleUnit getter has a value to compare.
        var arena = Flat(distance: 5, unitExtra: "    spawnUnit: CIVILIAN\n    liveAlien: SUPPLY\n    civilianRecoveryType: CORPSE\n");
        var rules = arena.Rules;
        var carried = arena.Battle.OrderedInventoryOf(arena.Soldier).ToArray();
        var second = carried.First(candidate => !ReferenceEquals(candidate.Rule, carried[0].Rule));
        var soldierRule = rules.Soldiers.Rules[0];
        var armorId = arena.Soldier.ArmorId;
        Assert.NotEqual(armorId, arena.Alien.ArmorId);
        var unitId = arena.Alien.UnitType;
        Check(arena,
        [
            ($"var ptr RuleItem a; var ptr RuleItem b; rules.getRuleItem a \"{second.ItemType}\"; rules.getRuleItem b \"{carried[0].ItemType}\"; if neq a b; set current_visibility 1; end;", 1),
            ($"var ptr RuleItem a; rules.getRuleItem a \"STR_NONE\"; if eq a null; set current_visibility 1; end;", 1),
            // The soldier's own armor by its name is the observer's armor, and not the target's.
            ($"var ptr RuleArmor a; var ptr RuleArmor b; var ptr RuleArmor t; rules.getRuleArmor a \"{armorId}\"; observer_unit.getRuleArmor b; target_unit.getRuleArmor t; if neq a null; if eq a b; if neq a t; set current_visibility 1; end; end; end;", 1),
            ($"var ptr RuleSoldier a; rules.getRuleSoldier a \"{soldierRule.Id}\"; if neq a null; set current_visibility 1; end;", 1),
            ($"var ptr RuleSoldier a; rules.getRuleSoldier a \"NO_SUCH\"; if eq a null; set current_visibility 1; end;", 1),
            ($"var ptr RuleSoldier a; rules.getRuleSoldier a \"{soldierRule.Id}\"; a.StatsMax.getTimeUnits current_visibility;", soldierRule.Value.MaximumStats.GetValueOrDefault("tu")),
            ($"var ptr RuleSoldier a; rules.getRuleSoldier a \"{soldierRule.Id}\"; a.StatsMin.getHealth current_visibility;", soldierRule.Value.MinimumStats.GetValueOrDefault("health")),
            ("var ptr RuleSkill a; rules.getRuleSkill a \"NO_SUCH\"; if eq a null; set current_visibility 1; end;", 1),
            ("var ptr RuleResearch a; rules.getRuleResearch a \"NO_SUCH\"; if eq a null; set current_visibility 1; end;", 1),
            ("var ptr RuleUnit a; rules.getRuleUnit a \"NO_SUCH\"; if eq a null; set current_visibility 1; end;", 1),
            ($"var ptr RuleUnit a; target_unit.getRuleUnit a; var ptr RuleUnit u; rules.getRuleUnit u \"{unitId}\"; if neq a null; if eq a u; set current_visibility 1; end; end;", 1),
            ($"var ptr RuleUnit a; target_unit.getRuleUnit a; var ptr RuleUnit s; a.getSpawnUnit s; var ptr RuleUnit u; rules.getRuleUnit u \"CIVILIAN\"; if neq s null; if eq s u; if neq s a; set current_visibility 1; end; end; end;", 1),
            ("var ptr RuleUnit a; target_unit.getRuleUnit a; var ptr RuleItem l; a.getLiveAlienGeoscape l; var ptr RuleItem i; rules.getRuleItem i \"SUPPLY\"; if neq l null; if eq l i; set current_visibility 1; end; end;", 1),
            ("var ptr RuleUnit a; target_unit.getRuleUnit a; var ptr RuleItem c; a.getCivilianRecoveryItemType c; var ptr RuleItem i; rules.getRuleItem i \"CORPSE\"; if neq c null; if eq c i; set current_visibility 1; end; end;", 1),
            // The soldier is no unit rule's unit.
            ("var ptr RuleUnit a; observer_unit.getRuleUnit a; if eq a null; set current_visibility 1; end;", 1),
            ("rules.getMaxDarknessToSeeUnits current_visibility;", rules.Campaign.MaximumDarknessToSeeUnits),
            (FirstItem + "var ptr RuleItem r; i.getRuleItem r; var ptr RuleDamageType m; r.getMeleeDamageType m; if neq m null; set current_visibility 1; end;", 1),
            (FirstItem + "var ptr RuleItem r; i.getRuleItem r; r.getMeleePower current_visibility;", carried[0].Rule.MeleePower),
            (FirstItem + "var ptr RuleItem r; i.getRuleItem r; r.hasCategory current_visibility \"NO_SUCH_CATEGORY\";", 0),
            (FirstItem + "var ptr RuleItem r; i.getRuleItem r; r.hasCategory current_visibility \"" + (carried[0].Rule.Categories.FirstOrDefault() ?? "NO_SUCH_CATEGORY") + "\";", carried[0].Rule.Categories.Count != 0 ? 1 : 0),
            // The suit's corpses (corpseGeo and corpseBattle CORPSE, one part) and no required research.
            ("var ptr RuleArmor a; observer_unit.getRuleArmor a; var ptr RuleItem e; rules.getRuleItem e \"CORPSE\"; var ptr RuleItem c; a.getCorpseGeoscape c; if neq c null; if eq c e; set current_visibility 1; end; end;", 1),
            ("var ptr RuleArmor a; observer_unit.getRuleArmor a; var ptr RuleItem e; rules.getRuleItem e \"CORPSE\"; var ptr RuleItem d; a.getCorpseBattlescape d 0; if neq d null; if eq d e; set current_visibility 1; end; end;", 1),
            ("var ptr RuleArmor a; observer_unit.getRuleArmor a; var ptr RuleItem d; a.getCorpseBattlescape d 1; if eq d null; set current_visibility 1; end;", 1),
            ("var ptr RuleArmor a; observer_unit.getRuleArmor a; var ptr RuleResearch q; a.getRequiredResearch q; if eq q null; set current_visibility 1; end;", 1),
            ("var ptr RuleInventory s; rules.getRuleInventoryBackpack s; var ptr RuleInventory t; rules.getRuleInventoryBelt t; var ptr RuleInventory l; rules.getRuleInventoryLeftHand l; if and neq s t neq l s; set current_visibility 1; end;", 1),
        ]);
    }

    [Fact]
    public void TheInventoryLookupsMatchOnTheirKeyAndTheMoveToCostIsExact()
    {
        var arena = Make();
        var carried = arena.Battle.OrderedInventoryOf(arena.Soldier).ToArray();
        // A target that is not the first item, by rule, by section and by both: the first match in the unit's order, never just the first item.
        var target = carried.Select((item, index) => (item, index)).Skip(1)
            .First(pair => !ReferenceEquals(pair.item.Rule, carried[0].Rule) && pair.item.Slot != carried[0].Slot);
        var (wanted, position) = target;
        var byRule = Array.FindIndex(carried, candidate => ReferenceEquals(candidate.Rule, wanted.Rule));
        var bySection = Array.FindIndex(carried, candidate => candidate.Slot == wanted.Slot);
        var byBoth = Array.FindIndex(carried, candidate => candidate.Slot == wanted.Slot && ReferenceEquals(candidate.Rule, wanted.Rule));
        Assert.True(byRule > 0 && bySection > 0 && byBoth >= 0);
        var viaIndex = $"var ptr BattleItem w; var ptr RuleItem r; var ptr RuleInventory s; observer_unit.getInventoryItem w {position}; w.getRuleItem r; w.getSlot s; var ptr BattleItem j; ";
        Assert.Equal(carried[byRule].Id, Answer(arena, viaIndex + "observer_unit.getInventoryItem j r; j.getId current_visibility;"));
        Assert.Equal(carried[bySection].Id, Answer(arena, viaIndex + "observer_unit.getInventoryItem j s; j.getId current_visibility;"));
        Assert.Equal(carried[byBoth].Id, Answer(arena, viaIndex + "observer_unit.getInventoryItem j s r; j.getId current_visibility;"));
        Assert.Equal(1, Answer(arena, viaIndex + "var ptr RuleInventory n; rules.getRuleInventoryGround n; var ptr RuleItem none; observer_unit.getInventoryItem j n none; if eq j null; set current_visibility 1; end;"));
        // The exact cost of moving the item to the ground.
        var ground = "STR_GROUND";
        var from = arena.Battle.Inventory.Section(wanted.Slot)!;
        var to = arena.Battle.Inventory.Section(ground)!;
        var expected = BattleInventory.MoveToCost(wanted, from, to) ?? 0;
        Assert.Equal(expected, Answer(arena, viaIndex + "var ptr RuleInventory g; rules.getRuleInventoryGround g; w.getMoveToCost current_visibility g;"));
        Assert.Equal(0, Answer(arena, viaIndex + "var ptr RuleInventory g; set current_visibility 9; w.getMoveToCost current_visibility null;"));
    }

    [Fact]
    public void APointerOrPositionAssignmentCopiesTheWholeValue()
    {
        var arena = Make();
        // set ptr ptr and set ptr null are the compiler's own two-parameter assignments (no Position constructor).
        Assert.Equal(arena.Soldier.Id, Answer(arena, "var ptr BattleUnit a; set a observer_unit; a.getId current_visibility;"));
        Assert.Equal(0, Answer(arena, "var ptr BattleUnit a; set a observer_unit; set a null; a.getId current_visibility;"));
        Assert.Equal(arena.Alien.Id, Answer(arena, "var ptr BattleUnit a; var ptr BattleUnit b; set a observer_unit; set b target_unit; set a b; a.getId current_visibility;"));
        // A Position copies all three components, by assignment and by a declaration's initialiser.
        Check(arena,
        [
            ("var Position p; var Position q; set p 1 2 3; set q p; q.getZ current_visibility;", 3),
            ("var Position p; var Position q; set p 1 2 3; set q p; q.getY current_visibility;", 2),
            ("var Position p; set p 4 5 6; if eq 1 1; var Position q p; q.getX current_visibility; end;", 4),
            ("var Position p; set p 4 5 6; if eq 1 1; var Position q p; q.getY current_visibility; end;", 5),
            ("var Position p; set p 4 5 6; if eq 1 1; var Position q p; q.getZ current_visibility; end;", 6),
            ("var Position p; observer_unit.getPosition p; if eq 1 1; var Position q p; q.getY current_visibility; end;", 10),
        ]);
    }

    [Fact]
    public void APositionClearsAndSwapsAsAWholeAndAConditionOnPositionsIsRefused()
    {
        var arena = Make();
        Check(arena,
        [
            ("var Position p; set p 1 2 3; clear p; p.getY current_visibility;", 0),
            ("var Position p; set p 1 2 3; clear p; p.getZ current_visibility;", 0),
            ("var Position p; var Position q; set p 1 2 3; set q 4 5 6; swap p q; p.getZ current_visibility;", 6),
            ("var Position p; var Position q; set p 1 2 3; set q 4 5 6; swap p q; q.getY current_visibility;", 2),
            // A declaration without a value starts at zero in every loop pass.
            ("var int n; loop var it observer_unit.getInventoryItem.list; var Position p; p.addY 1; p.addZ 1; p.getY n; add current_visibility n; p.getZ n; add current_visibility n; end;", 2 * arena.Battle.OrderedInventoryOf(arena.Soldier).Length),
        ]);
        var refused = ScriptCompiler.Compile("var Position p; var Position q; if eq p q; set current_visibility 1; end; return current_visibility visibility_mode;", ScriptParserDefinition.FromCatalog(Parser));
        Assert.False(refused.Succeeded);
        Assert.Contains("Position", string.Join(";", refused.Diagnostics.Select(static diagnostic => diagnostic.Message)));
    }

    [Fact]
    public void TheFactionFormsOfTheSpottedGettersDoNotCompileAsInTheReference()
    {
        foreach (var name in new[] { "getTurnsSinceSpottedByFaction", "getTurnsLeftSpottedForSnipersByFaction" })
        {
            var result = ScriptCompiler.Compile($"observer_unit.{name} current_visibility 1; return current_visibility visibility_mode;", ScriptParserDefinition.FromCatalog(Parser));
            Assert.False(result.Succeeded, name);
            var plain = ScriptCompiler.Compile($"observer_unit.{name} current_visibility; return current_visibility visibility_mode;", ScriptParserDefinition.FromCatalog(Parser));
            Assert.False(plain.Succeeded, name);
        }
    }

    [Fact]
    public void AGeoscapeSoldierIsOneObjectPerSoldierAndATileOneObjectPerTile()
    {
        var arena = Make();
        var soldier = arena.Soldier;
        var personal = new SoldierPersonalState("T", "", 0, 0, 0, 0, "STR_NONE_UC", new Dictionary<string, short>(), new Dictionary<string, short>());
        var type = arena.Rules.Soldiers.Rules[0];
        arena.Battle.CampaignLink = new SoldierLink(new BattleSoldier(arena.Rules.Soldiers.GetExternalId(arena.Rules.Soldiers.GetRequired(type.Id)), personal), soldier.SoldierId!.Value);
        Assert.Equal(1, Answer(arena,
            "var ptr GeoscapeSoldier a; var ptr GeoscapeSoldier b; observer_unit.getGeoscapeSoldier a; observer_unit.getGeoscapeSoldier b; if eq a b; set current_visibility 1; end;"));
        var host = new BattleScriptHost(arena.Battle);
        Assert.Same(host.Tile(5), host.Tile(5));
        Assert.NotSame(host.Tile(5), host.Tile(6));
    }

    [Fact]
    public void TheConstGettersOfTheTypesNoBindingHandsAScriptAnswerForANullLocal()
    {
        var arena = Make();
        // 37 declarations: a script may declare `var ptr BattleGame g;` and ask it; it holds null, which answers the default of each result.
        var catalog = Oxce.Scripting.Api.ReferenceScriptApiCatalog.Instance;
        var owners = new[] { "BattleGame", "GeoscapeGame", "Time", "Country", "RuleCountry" };
        var declarations = BattleScriptBindings.Reachable(catalog, Parser)
            .Where(binding => catalog.TryGetType(binding.Parameters[0].Type.Id, out var owner) && owners.Contains(owner!.Name)).ToArray();
        Assert.Equal(37, declarations.Length);
        Assert.All(declarations, binding => Assert.True(BattleScriptBindings.TryGet(binding.Name, out _), binding.Name));
        Assert.Equal(0, Answer(arena, "var ptr BattleGame g; set current_visibility 9; g.getTurn current_visibility;"));
        Assert.Equal(0, Answer(arena, "var ptr Time t; set current_visibility 9; t.getYear current_visibility;"));
        Assert.Equal(1, Answer(arena, "var ptr BattleGame g; var ptr Tile t; g.getTile t 0 0 0; if eq t null; set current_visibility 1; end;"));
    }
}
