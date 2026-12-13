using Oxce.Scripting.Api;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Runtime;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldDetectionNumericTests
{


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MaskedCallerInputsProvideBoundedDamagePowers(bool fromCraft) =>
        AssertDetectionReadScript("var ptr RuleItem item; var ptr RuleDamageType damage; var int value; var int power distance; " +
            "rules.getRuleItem item \"BIT_POWER\"; item.getDamageType damage; bit_and power 63; " +
            "damage.getDamageToHealth value power; if neq value power; return DETECTION_NONE 0; end; " +
            "return DETECTION_RADAR 100;", fromCraft, "items: [{type: BIT_POWER, damageAlter: {ToHealth: 1}}]");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeWaveResultsFeedSubsequentDamageQueries(bool fromCraft)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-detection-numeric");
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "cases").Where(row =>
            row.GetProperty("name").GetString()!.Contains("wave", StringComparison.Ordinal)))
        {
            var code = "var ptr RuleItem item; var ptr RuleDamageType damage; var int value; " +
                $"var int result {row.GetProperty("seed").GetInt32()}; " +
                row.GetProperty("source").GetString()!.Replace("return result;", "", StringComparison.Ordinal) +
                "rules.getRuleItem item \"WAVE_POWER\"; item.getDamageType damage; damage.getDamageToHealth value result; " +
                $"if neq value {row.GetProperty("result").GetInt32()}; return DETECTION_NONE 0; end; return DETECTION_RADAR 100;";
            AssertDetectionReadScript(code, fromCraft, "items: [{type: WAVE_POWER, damageAlter: {ToHealth: 1}}]");
        }
    }


    [Fact]
    public void NativeArithmeticAndCalculatedOperandCasesExecuteInTheCoreVm()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-detection-numeric");
        var actual = new List<object>();
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "cases"))
        {
            var compiled = ScriptCompiler.Compile(row.GetProperty("source").GetString()!, new("Probe", ["result"], ReferenceScriptApiCatalog.Instance));
            Assert.True(row.GetProperty("compiled").GetBoolean() == compiled.Succeeded,
                $"{row.GetProperty("name").GetString()}: {string.Join("; ", compiled.Diagnostics.Select(static diagnostic => diagnostic.Message))}");
            var executed = ScriptVm.Execute(compiled.Program!, new Dictionary<string, int>
            {
                ["result"] = row.GetProperty("seed").GetInt32(),
            });
            Assert.Equal(ScriptExecutionStatus.Completed, executed.Status);
            Assert.Equal(row.GetProperty("result").GetInt32(), executed.Outputs["result"]);
            actual.Add(new
            {
                compiled = compiled.Succeeded,
                diagnostics = compiled.Diagnostics.Select(static diagnostic => diagnostic.Message).ToArray(),
                name = row.GetProperty("name").GetString(),
                result = executed.Outputs["result"],
                seed = row.GetProperty("seed").GetInt32(),
                source = row.GetProperty("source").GetString(),
            });
        }
        TestFixtures.AssertJsonEqual(oracle.RootElement, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { cases = actual }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CalculatedPowersAndClampsFeedDamageQueries(bool fromCraft)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-detection-numeric");
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "cases").Where(row =>
            !row.GetProperty("name").GetString()!.StartsWith("variable-", StringComparison.Ordinal) &&
            !row.GetProperty("name").GetString()!.StartsWith("condition-", StringComparison.Ordinal)))
        {
            var name = row.GetProperty("name").GetString();
            var half = name is "absolute-minimum" or "singleton-wrap" or "bounded-loop";
            var result = row.GetProperty("result").GetInt32();
            var expected = half ? (int)(0.5f * result) : result;
            var code = "var ptr RuleItem item; var ptr RuleDamageType damage; var int converted; " +
                $"var int result {row.GetProperty("seed").GetInt32()}; " +
                row.GetProperty("source").GetString()!.Replace("return result;", "", StringComparison.Ordinal) +
                "rules.getRuleItem item \"NUMERIC_POWER\"; item.getDamageType damage; " +
                "damage.getDamageToHealth converted result; " +
                $"if neq converted {expected}; return DETECTION_NONE 0; end; return DETECTION_RADAR 100;";
            AssertDetectionReadScript(code, fromCraft,
                $"items: [{{type: NUMERIC_POWER, damageAlter: {{ToHealth: {(half ? "0.5" : "1")}}}}}]");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CalculatedDivisorsAndWavePeriodsMatchNative(bool fromCraft)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-detection-numeric");
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "cases").Where(row =>
            row.GetProperty("name").GetString()!.StartsWith("variable-", StringComparison.Ordinal)))
        {
            var code = $"var int result {row.GetProperty("seed").GetInt32()}; " +
                row.GetProperty("source").GetString()!.Replace("return result;", "", StringComparison.Ordinal) +
                $"if neq result {row.GetProperty("result").GetInt32()}; return DETECTION_NONE 0; end; return DETECTION_RADAR 100;";
            AssertDetectionReadScript(code, fromCraft);
        }
        AssertDetectionReadScript("var int divisor distance; limit divisor 1 10; " +
            "div detection_chance divisor; return DETECTION_RADAR 100;", fromCraft);
    }



    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScalarConditionEdgesProveSafeDivisorsAndPowerBounds(bool fromCraft)
    {
        AssertDetectionReadScript("var int divisor distance; if gt divisor 0; div detection_chance divisor; end; " +
            "if lt divisor 0; div detection_chance divisor; end; return DETECTION_RADAR 100;", fromCraft);
        AssertDetectionReadScript("var int divisor distance; if eq divisor 3; div detection_chance divisor; end; " +
            "return DETECTION_RADAR 100;", fromCraft);
        AssertDetectionReadScript("var int divisor 0; if neq divisor 0; div detection_chance divisor; end; " +
            "return DETECTION_RADAR 100;", fromCraft);
        AssertDetectionReadScript("var ptr RuleItem item; var ptr RuleDamageType damage; var int power already_tracked; " +
            "var int value -7; rules.getRuleItem item \"CONDITION_POWER\"; item.getDamageType damage; " +
            "if and ge power 0 le power 39; damage.getDamageToHealth value power; " +
            "if neq value power; return DETECTION_NONE 0; end; end; return DETECTION_RADAR 100;",
            fromCraft, "items: [{type: CONDITION_POWER, damageAlter: {ToHealth: 1}}]");
    }



}
