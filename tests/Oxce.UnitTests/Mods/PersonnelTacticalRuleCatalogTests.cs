using Oxce.FixtureSupport;
using Oxce.Core.Diagnostics;
using Oxce.Formats.Yaml;
using Oxce.Mods;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.EquipmentProduction;
using Oxce.Mods.Rulesets.Items;
using Oxce.Mods.Rulesets.PersonnelTactical;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Mods;

public sealed class PersonnelTacticalRuleCatalogTests
{
    [Fact]
    public void KeepsASingleNoSoundOrPreviewAndDropsNoSoundListEntries()
    {
        // Mod::loadSoundOffset and loadSpriteOffset (vector): a scalar -1 stays as the one entry (Mod::NO_SOUND,
        // Mod::NO_SURFACE); a list entry of -1 is the soft error's dropped entry.
        const string yaml = """
            armors:
              - type: ARMOR
                deathMale: -1
                deathFemale: [-1, 5]
                customArmorPreviewIndex: -1
            soldiers:
              - type: SOLDIER
                panicMale: -1
                panicFemale: [2, -1]
            units:
              - type: UNIT
                deathSound: -1
                panicSound: [-1]
            """;
        using var fixture = new TemporaryModFixture(("fixture.rul", yaml));

        var content = PersonnelTacticalRuleCatalog.Load(TestFixtures.CreatePlan(fixture.Root), new DiagnosticCollector());

        var armor = Assert.Single(content.Armors.Rules).Value;
        Assert.Equal([-1], armor.ResourceIndexLists["deathMale"].Select(value => value.Index));
        Assert.Equal([5], armor.ResourceIndexLists["deathFemale"].Select(value => value.Index));
        Assert.Equal([-1], armor.ResourceIndexLists["customArmorPreviewIndex"].Select(value => value.Index));
        var soldier = Assert.Single(content.Soldiers.Rules).Value;
        Assert.Equal([-1], soldier.Sounds["panicMale"].Select(value => value.Index));
        Assert.Equal([2], soldier.Sounds["panicFemale"].Select(value => value.Index));
        var unit = Assert.Single(content.Units.Rules).Value;
        Assert.Equal([-1], unit.Sounds["deathSound"].Select(value => value.Index));
        Assert.Empty(unit.Sounds["panicSound"]);
    }

    [Theory]
    [InlineData("liveAlien", "STR_NULL")]
    [InlineData("liveAlien", "MISSING_ITEM")]
    [InlineData("civilianRecoveryType", "STR_NULL")]
    [InlineData("civilianRecoveryType", "MISSING_ITEM")]
    public void UnitExplicitNullableNamesMustResolveAsRealNames(string property, string id)
    {
        using var fixture = new TemporaryModFixture(("fixture.rul", $$"""
            items:
              - type: CORPSE
                battleType: 11
            armors:
              - type: ARMOR
                corpseBattle: [CORPSE]
            units:
              - type: UNIT
                armor: ARMOR
                {{property}}: {{id}}
            """));
        var plan = TestFixtures.CreatePlan(fixture.Root);
        var content = PersonnelTacticalRuleCatalog.Load(plan);
        var result = content.ValidateRelationships(ItemRuleCatalog.Load(plan),
            EquipmentProductionRuleCatalog.Load(plan));
        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Property == property && issue.RelatedId == id);
    }

    [Theory]
    [InlineData("compatibleAmmo: [CLIP], clipSize: 60", null)]
    [InlineData("compatibleAmmo: [CLIP], clipSize: -1", null)]
    [InlineData("compatibleAmmo: [CLIP, CLIP_TOO], vehicleFixedAmmoSlot: -1", null)]
    [InlineData("compatibleAmmo: [CLIP, CLIP_TOO], vehicleFixedAmmoSlot: 4, fixedWeapon: false", null)]
    [InlineData("compatibleAmmo: [CLIP], vehicleFixedAmmoSlot: 1", "Vehicle primary weapon fixed ammo slot can be only 0 or -1.")]
    [InlineData("compatibleAmmo: [CLIP], vehicleFixedAmmoSlot: -2", "Vehicle primary weapon fixed ammo slot can be only 0 or -1.")]
    [InlineData("compatibleAmmo: [CLIP, CLIP_TOO]", "Vehicle weapons support only one ammo type.")]
    [InlineData("compatibleAmmo: [CLIP], clipSize: 50", "Vehicle weapon clip size is not a multiple of 'CLIP' clip size.")]
    public void AVehiclesAmmunitionIsCheckedAsTheReferenceDoesAfterTheLoad(string tank, string? message)
    {
        // RuleItem::afterLoad, for the fixed weapon of a unit's name alone.
        using var fixture = new TemporaryModFixture(("fixture.rul", $$"""
            items:
              - {type: CORPSE, battleType: 11}
              - {type: CLIP, battleType: 2, clipSize: 20}
              - {type: CLIP_TOO, battleType: 2, clipSize: 20}
              - {type: TANK, battleType: 1, {{(tank.Contains("fixedWeapon", StringComparison.Ordinal) ? "" : "fixedWeapon: true, ")}}{{tank}}}
              - {type: OTHER, battleType: 1, fixedWeapon: true, vehicleFixedAmmoSlot: 4}
            armors:
              - {type: ARMOR, corpseBattle: [CORPSE]}
            units:
              - {type: TANK, armor: ARMOR}
            """));
        var plan = TestFixtures.CreatePlan(fixture.Root);
        var issues = PersonnelTacticalRuleCatalog.Load(plan).ValidateRelationships(ItemRuleCatalog.Load(plan), EquipmentProductionRuleCatalog.Load(plan))
            .Issues.Where(static issue => issue.Message.StartsWith("Vehicle ", StringComparison.Ordinal)).Select(static issue => issue.Message);
        Assert.Equal(message is null ? [] : new[] { message }, issues);
    }

    [Fact]
    public void ExplicitGeoscapeCorpseOverridesTheBattleCorpseDefault()
    {
        // Armor::load: corpseItem/corpseBattle set the default, then corpseGeo overrides it.
        using var fixture = new TemporaryModFixture(("fixture.rul", """
            armors:
              - type: BATTLE_ONLY
                corpseBattle: [FIRST, SECOND]
              - type: BATTLE_AND_GEO
                corpseGeo: GEO
                corpseBattle: [FIRST, SECOND]
              - type: ITEM_AND_GEO
                corpseItem: SINGLE
                corpseGeo: GEO
            """));
        var content = PersonnelTacticalRuleCatalog.Load(TestFixtures.CreatePlan(fixture.Root));
        string Geo(string id) => content.Armors.Rules.Single(rule => rule.Id == id).Value.Strings["corpseGeo"];
        Assert.Equal("FIRST", Geo("BATTLE_ONLY"));
        Assert.Equal("GEO", Geo("BATTLE_AND_GEO"));
        Assert.Equal("GEO", Geo("ITEM_AND_GEO"));
        Assert.Equal(["SINGLE"], content.Armors.Rules.Single(rule => rule.Id == "ITEM_AND_GEO").Value.CorpseBattle);
    }

    [Fact]
    public void UnitNullableNamesKeepNulDistinctFromLiteralStrNull()
    {
        using var fixture = new TemporaryModFixture(("fixture.rul", """
            units:
              - type: DEFAULT
              - type: "NULL"
                liveAlien: null
                civilianRecoveryType: null
                spawnedPersonName: null
              - type: LITERAL
                liveAlien: STR_NULL
                civilianRecoveryType: STR_NULL
                spawnedPersonName: STR_NULL
              - type: EMPTY
                liveAlien: ""
            """));
        var content = PersonnelTacticalRuleCatalog.Load(TestFixtures.CreatePlan(fixture.Root));
        var defaults = content.Units.Rules.Single(rule => rule.Id == "DEFAULT").Value;
        Assert.Equal("\0", defaults.Strings["liveAlien"]);
        var nulls = content.Units.Rules.Single(rule => rule.Id == "NULL").Value;
        var literal = content.Units.Rules.Single(rule => rule.Id == "LITERAL").Value;
        foreach (var key in new[] { "liveAlien", "civilianRecoveryType", "spawnedPersonName" })
        {
            Assert.Equal("\0", nulls.Strings[key]);
            Assert.Equal("STR_NULL", literal.Strings[key]);
        }
        Assert.Equal("", content.Units.Rules.Single(rule => rule.Id == "EMPTY").Value.Strings["liveAlien"]);
    }

    [Fact]
    public void LoadsPersonnelFamiliesWithReferenceDefaultsAndMergeSemantics()
    {
        const string yaml = """
            invs:
              - id: DELETED_INV
              - id: STR_RIGHT_HAND
                x: 10
                slots: [[0, 0]]
                costs: {STR_LEFT_HAND: 8}
              - id: STR_LEFT_HAND
                costs: {STR_RIGHT_HAND: 8}
              - delete: DELETED_INV
            items:
              - type: CORPSE
                battleType: 11
              - type: ARMOR_ITEM
              - type: WEAPON
                battleType: 1
                clipSize: 1
              - type: LIVE
              - type: PRODUCT
            research:
              - name: RES
            armors:
              - type: DELETED_ARMOR
              - type: ARMOR
                refNode:
                  corpseBattle: [CORPSE]
                  corpseGeo: CORPSE
                  loftempsSet: [1]
                  storeItem: ARMOR_ITEM
                  units: [SOLDIER]
                builtInWeapons: [WEAPON]
                requires: RES
                requiresAward: MEDAL
                requiresBonus: BONUS
                stats: {health: 5}
                moveCost: {runPercent: [80, 70]}
                damageModifier: [0.5]
                layersDefaultPrefix: ARMOR
                layersSpecificPrefix: {1: SPECIAL}
                layersDefinition: {MALE: [TORSO, LEGS]}
              - type: LARGE
                corpseBattle: [CORPSE, CORPSE, CORPSE, CORPSE]
                corpseGeo: CORPSE
                loftempsSet: [1, 2, 3, 4]
                storeItem: STR_NONE
                size: 2
                fearImmune: false
                zombiImmune: false
              - delete: DELETED_ARMOR
            soldierBonuses:
              - name: BONUS
                stats: {firing: 5}
            skills:
              - type: SKILL
                targetMode: 99
                battleType: 1
                tuUse: 12
                costUse: {energy: 4}
                flatUse: {time: true}
                compatibleWeapons: [WEAPON]
                requiredBonuses: [BONUS]
            soldiers:
              - type: DELETED_SOLDIER
              - type: SOLDIER
                armor: ARMOR
                specialWeapon: WEAPON
                minStats: {health: 30}
                statCaps: {health: 60}
                skills: [SKILL]
                soldierNames: [first.nam, delete, second.nam]
                rankStrings: [ROOKIE]
                deathMale: [1, 2]
                spawnedSoldier: {name: BASE, stats: {tu: 50}}
              - update: SOLDIER
                minStats: {health: 0, firing: 40}
                skills: !add [SKILL]
                spawnedSoldier: {name: PATCH}
              - delete: DELETED_SOLDIER
            units:
              - type: UNIT
                armor: ARMOR
                liveAlien: LIVE
                stats: {health: 35}
                standHeight: 20
                floatHeight: 5
                builtInWeaponSets: [[WEAPON]]
                builtInWeapons: [WEAPON]
                weightedBuiltInWeaponSets: [{SET_A: 2, SET_B: 0}]
                deathSound: 3
                avoidsFire: true
            soldierTransformation:
              - name: TRANSFORM
                requires: [RES]
                requiresBuyBaseFunc: [WORKSHOP]
                producedItem: PRODUCT
                producedSoldierType: SOLDIER
                producedSoldierArmor: ARMOR
                allowedSoldierTypes: [SOLDIER]
                requiredPreviousTransformations: [TRANSFORM]
                requiredItems: {WEAPON: 1}
                requiredCommendations: {MEDAL: 1}
                soldierBonusType: BONUS
                requiredMinStats: {health: 20}
                events: {EVENT_A: 2}
              - update: TRANSFORM
                events: {EVENT_A: 0, EVENT_B: 3}
            commendations:
              - type: MEDAL
                description: DESC
                criteria: {kills: [1, 2]}
                killCriteria: [[[2, [HOSTILE]]]]
                soldierBonusTypes: [BONUS]
                requires: [RES]
                units: [SOLDIER]
            """;
        using var fixture = new TemporaryModFixture(("fixture.rul", yaml));
        var diagnostics = new DiagnosticCollector();
        var plan = TestFixtures.CreatePlan(fixture.Root);

        var content = PersonnelTacticalRuleCatalog.Load(plan, diagnostics);
        var validation = content.ValidateRelationships(
            ItemRuleCatalog.Load(plan), EquipmentProductionRuleCatalog.Load(plan), diagnostics);

        Assert.Equal(2, content.Inventories.Rules.Count);
        var right = content.Inventories.Rules.Single(rule => rule.Id == "STR_RIGHT_HAND").Value;
        Assert.Equal(20, right.ListOrder);
        Assert.Equal(2, right.Hand);
        Assert.Equal(8, right.Costs["STR_LEFT_HAND"]);
        var armor = content.Armors.Rules.Single(rule => rule.Id == "ARMOR").Value;
        Assert.Equal(200, armor.Integers["listOrder"]);
        Assert.Equal(5, armor.Stats.Get("health"));
        Assert.Equal(new ArmorMoveCostRule(80, 70), armor.MoveCosts["runPercent"]);
        Assert.Equal(0.5, armor.DamageModifiers[0]);
        Assert.Equal("SPECIAL", armor.LayerSpecificPrefixes[1]);
        Assert.Equal(["ARMOR__0__TORSO", "SPECIAL__1__LEGS"], armor.EffectiveLayers("MALE"));
        var large = content.Armors.Rules.Single(rule => rule.Id == "LARGE").Value;
        Assert.False(large.NullableBooleans["fearImmune"]);
        Assert.True(large.NullableBooleans["zombiImmune"]);
        Assert.True(large.InfiniteSupply);

        var skill = Assert.Single(content.Skills.Rules).Value;
        Assert.Equal(0, skill.TargetMode);
        Assert.Equal(12, skill.Cost.Time);
        Assert.Equal(4, skill.Cost.Energy);
        Assert.True(skill.Flat.Time);
        var soldier = Assert.Single(content.Soldiers.Rules).Value;
        Assert.Equal(2, soldier.Integers["listOrder"]);
        Assert.Equal(30, soldier.MinimumStats.Get("health"));
        Assert.Equal(40, soldier.MinimumStats.Get("firing"));
        Assert.Equal(60, soldier.TrainingStatCaps.Get("health"));
        Assert.Equal(["second.nam"], soldier.SoldierNames);
        Assert.Equal(["SKILL", "SKILL"], soldier.Skills);
        Assert.True(soldier.SpawnedSoldierTemplate!.TryGet("stats", out _));
        Assert.True(soldier.SpawnedSoldierTemplate.TryGet("name", out var spawnedName));
        Assert.Equal("PATCH", YamlValueReader.ReadString(spawnedName!));

        var unit = Assert.Single(content.Units.Rules).Value;
        Assert.Equal(35, unit.Stats.Get("health"));
        Assert.Equal(2, unit.BuiltInWeaponSets.Count);
        Assert.Equal(2ul, Assert.Single(unit.WeightedBuiltInWeaponSets)["SET_A"]);
        Assert.True(unit.AvoidsFire);
        var transformation = Assert.Single(content.Transformations.Rules).Value;
        Assert.False(transformation.Events.ContainsKey("EVENT_A"));
        Assert.Equal(3ul, transformation.Events["EVENT_B"]);
        Assert.Equal(9999, transformation.StatSets["requiredMaxStats"].Get("health"));
        Assert.Equal([1, 2], Assert.Single(content.Commendations.Rules).Value.Criteria["kills"]);
        Assert.True(validation.IsValid);
        Assert.Equal(["ARMOR", "LARGE"], validation.Caches.ArmorsForSoldiers);
        Assert.Equal(["ARMOR_ITEM"], validation.Caches.ArmorStorageItems);
        Assert.DoesNotContain(diagnostics.Snapshot(), item => item.Code == ModDiagnosticCodes.UnconsumedRuleProperty);
        Assert.Contains(diagnostics.Snapshot(), item => item.Code == ModDiagnosticCodes.DeferredRuleProperty &&
            item.Context.RuleId == "TRANSFORM" && item.Message.Contains("requiresBuyBaseFunc", StringComparison.Ordinal));
        Assert.DoesNotContain(diagnostics.Snapshot(), item => item.Severity >= DiagnosticSeverity.Error);
    }

    [Fact]
    public void ReportsInvalidPersonnelRelationships()
    {
        const string yaml = """
            invs:
              - id: INV
                costs: {MISSING: 1}
            armors:
              - type: ARMOR
            skills:
              - type: SKILL
                compatibleWeapons: [MISSING_ITEM]
            soldiers:
              - type: SOLDIER
                armor: MISSING_ARMOR
                skills: [MISSING_SKILL]
            units:
              - type: UNIT
                armor: MISSING_ARMOR
                spawnUnit: MISSING_UNIT
            soldierTransformation:
              - name: TRANSFORM
                producedSoldierType: MISSING_SOLDIER
            commendations:
              - type: MEDAL
                soldierBonusTypes: [MISSING_BONUS]
            """;
        using var fixture = new TemporaryModFixture(("fixture.rul", yaml));
        var plan = TestFixtures.CreatePlan(fixture.Root);
        var content = PersonnelTacticalRuleCatalog.Load(plan);
        var diagnostics = new DiagnosticCollector();

        var result = content.ValidateRelationships(
            ItemRuleCatalog.Load(plan), EquipmentProductionRuleCatalog.Load(plan), diagnostics);

        Assert.False(result.IsValid);
        Assert.DoesNotContain(result.Issues, issue => issue.Property == "costs");
        Assert.Contains(result.Issues, issue => issue.Property == "corpseGeo");
        Assert.Contains(result.Issues, issue => issue.Property == "compatibleWeapons");
        Assert.Contains(result.Issues, issue => issue.Property == "spawnUnit");
        Assert.Contains(diagnostics.Snapshot(), item =>
            item.Code == ModDiagnosticCodes.DeferredRuleReference && item.Context.RuleType == "invs");
    }

    [Theory]
    [InlineData("invs: [{id: INV, slots: [[0]]}]")]
    [InlineData("armors: [{type: ARMOR, moveCost: [1, 2]}]")]
    [InlineData("soldiers: [{type: SOLDIER, spawnedSoldier: NAME}]")]
    [InlineData("units: [{type: UNIT, standHeight: 26}]")]
    [InlineData("commendations: [{type: MEDAL, killCriteria: {kills: 1}}]")]
    public void RejectsMalformedPersonnelProperties(string yaml)
    {
        using var fixture = new TemporaryModFixture(("fixture.rul", yaml));

        Assert.Throws<YamlFormatException>(() => PersonnelTacticalRuleCatalog.Load(TestFixtures.CreatePlan(fixture.Root)));
    }
}
