using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Scripting.Compilation;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldDetectionTextLookupTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextAssignmentsBranchesAndClearResolveOnlyNamedDamageRules(bool fromCraft)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-detection-damage");
        var native = TestFixtures.Rows(oracle.RootElement, "conversionRows")
            .Single(row => row[0].GetInt32() == 20 && row[1].GetInt32() == 39)[2][3].GetInt32();
        AssertDetectionReadScript("var text original \"SAFE\"; var text name original; " +
            "var ptr RuleItem item; var ptr RuleDamageType damage; var int value; " +
            "if eq already_tracked 0; set name original; else; set name \"SAFE_TOO\"; end; " +
            "rules.getRuleItem item name; item.getDamageType damage; damage.getDamageToHealth value 39; " +
            $"if neq value {native}; return DETECTION_NONE 0; end; " +
            "clear name; rules.getRuleItem item name; item.getDamageType damage; damage.getDamageToHealth value detection_chance; " +
            "if neq value 0; return DETECTION_NONE 0; end; " +
            "set name \"STR_NONE\"; rules.getRuleItem item name; item.getDamageType damage; " +
            "damage.getDamageToHealth value detection_chance; if neq value 0; return DETECTION_NONE 0; end; " +
            "if eq already_tracked 0; var text scoped \"SAFE\"; rules.getRuleItem item scoped; end; " +
            "if eq already_tracked 0; var text reused \"SAFE_TOO\"; rules.getRuleItem item reused; end; " +
            "item.getDamageType damage; damage.getDamageToHealth value 39; " +
            $"if neq value {native}; return DETECTION_NONE 0; end; return DETECTION_RADAR 100;",
            fromCraft, Items);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CopiedInventoryNamesPermitNativeMovementCostQueries(bool fromCraft)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-detection-inventory-cost");
        var cost = TestFixtures.Rows(oracle.RootElement, "costs")[3][0].GetInt32();
        AssertDetectionReadScript("var text sourceId \"LEFT\"; var text original \"RIGHT\"; var text targetId original; " +
            "var ptr RuleInventory source; var ptr RuleInventory target; var int cost; " +
            "rules.getRuleInventory source sourceId; rules.getRuleInventory target targetId; source.getMoveToCost cost target; " +
            $"if neq cost {cost}; return DETECTION_NONE 0; end; return DETECTION_RADAR 100;", fromCraft,
            "invs: [{id: LEFT, costs: {RIGHT: -2147483648}}, {id: RIGHT}, {id: UNRELATED}]");
    }


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NullModDoesNotConsumeCopiedUnsafeName(bool fromCraft) =>
        AssertDetectionReadScript("var text original \"UNSAFE\"; var text name original; var ptr RuleMod absent null; " +
            "var ptr RuleItem item; var ptr RuleDamageType damage; var int value; " +
            "absent.getRuleItem item name; item.getDamageType damage; damage.getDamageToHealth value detection_chance; " +
            "if neq value 0; return DETECTION_NONE 0; end; return DETECTION_RADAR 100;", fromCraft, Items);




    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ImmutableMetadataNamesExcludeUnrelatedItemFamilies(bool fromCraft)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-detection-scripts");
        Assert.Equal("", TestFixtures.Rows(oracle.RootElement, "ruleMetadata")[4].GetString());
        AssertDetectionReadScript("var ptr RuleUnit unit; var ptr RuleItem item; var ptr RuleDamageType damage; " +
            "var text name; var int value; rules.getRuleUnit unit \"TYPE_CHAIN\"; unit.getType name; " +
            "rules.getRuleItem item name; item.getDamageType damage; damage.getDamageToHealth value 39; " +
            "if neq value 19; return DETECTION_NONE 0; end; return DETECTION_RADAR 100;", fromCraft, Items + """

              - type: TYPE_CHAIN
                damageAlter: {ToHealth: 0.5}
            units: [{type: TYPE_CHAIN, armor: ARMOR}]
            """);
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "inventoryMetadata"))
        {
            var id = row.GetProperty("id").GetString()!;
            AssertDetectionReadScript("var ptr RuleInventory inventory; var ptr RuleItem item; var ptr RuleDamageType damage; " +
                $"var text name; var int value; rules.getRuleInventory inventory \"{id}\"; inventory.getId name; " +
                "rules.getRuleItem item name; item.getDamageType damage; damage.getDamageToHealth value detection_chance; " +
                "if neq value 0; return DETECTION_NONE 0; end; return DETECTION_RADAR 100;", fromCraft, Items + """

                invs:
                  - id: STR_RIGHT_HAND
                  - id: STR_LEFT_HAND
                  - id: STR_BACK_PACK
                  - id: STR_BELT
                  - id: STR_GROUND
                  - id: STR_NONE
                """);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextEqualityBranchesNarrowPossibleLookupNames(bool fromCraft)
    {
        TestFixtures.LoadVerifiedManifest("strategic-detection-numeric");
        foreach (var condition in new[] { "eq name \"SAFE\"", "neq name \"UNSAFE\"", "and eq name \"SAFE\" neq name \"UNSAFE\"" })
            AssertDetectionReadScript("var text name; var text copy; var ptr RuleItem item; var ptr RuleDamageType damage; " +
                "var int value; if eq already_tracked 0; set name \"SAFE\"; else; set name \"UNSAFE\"; end; " +
                $"if {condition}; set copy name; rules.getRuleItem item copy; item.getDamageType damage; " +
                "damage.getDamageToHealth value 39; if neq value 19; return DETECTION_NONE 0; end; end; return DETECTION_RADAR 100;",
                fromCraft, Items);
        AssertDetectionReadScript("var text name \"SAFE\"; if eq name \"UNSAFE\"; return DETECTION_NONE 0; end; " +
            "if or eq name \"UNSAFE\" eq name \"\"; return DETECTION_NONE 0; else; " +
            "return DETECTION_RADAR 100; end; return;", fromCraft);
    }


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IdentityChainsUseExactReceiversAcrossSeveralLookupPasses(bool fromCraft)
    {
        TestFixtures.LoadVerifiedManifest("strategic-detection-scripts");
        var code = "var text name; var ptr RuleItem item; var ptr RuleDamageType damage; var int value; " +
            "rules.getRuleItem item \"SAFE\"; ";
        for (var index = 0; index < 4; index++) code += "item.getType name; rules.getRuleItem item name; ";
        code += "item.getDamageType damage; damage.getDamageToHealth value 39; " +
            "if neq value 19; return DETECTION_NONE 0; end; return DETECTION_RADAR 100;";
        AssertDetectionReadScript(code, fromCraft, Items);
        AssertDetectionReadScript("var text name \"SAFE\"; var ptr RuleItem item; var ptr RuleDamageType damage; var int value; " +
            "loop var i 3; rules.getRuleItem item name; item.getType name; if neq name \"SAFE\"; return DETECTION_NONE 0; end; end; " +
            "item.getDamageType damage; damage.getDamageToHealth value 39; " +
            "if neq value 19; return DETECTION_NONE 0; end; return DETECTION_RADAR 100;", fromCraft, Items);
        AssertDetectionReadScript("var ptr RuleItem absent null; var ptr RuleItem item; var ptr RuleDamageType damage; var text name; " +
            "var int value; absent.getType name; rules.getRuleItem item name; item.getDamageType damage; " +
            "damage.getDamageToHealth value detection_chance; if neq value 0; return DETECTION_NONE 0; end; " +
            "return DETECTION_RADAR 100;", fromCraft, Items);
    }


    private const string Items = """
        items:
          - type: SAFE
            damageAlter: {ToHealth: 0.5}
          - type: SAFE_TOO
            damageAlter: {ToHealth: 0.5}
          - type: UNSAFE
            damageAlter: {ToHealth: 1e100}
          - type: STR_NONE
            damageAlter: {ToHealth: 1e100}
        """;
}
