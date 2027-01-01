using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldDetectionScriptsTests
{
    [Fact]
    public void BaseScriptDetectsOutsideRadarCoverageAndPersists()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-detection-scripts.rul"]);
        var campaign = CreateUfoTransitCampaign(content, HalfHour, "UFO_SCRIPT_BASE", 2200);

        var result = campaign.Execute(new AdvanceCampaignTime(1));

        Assert.DoesNotContain(result.Events, item => item is CampaignActionBlocked);
        Assert.Contains(result.Events, item => item is UfoContactDetected { Hyperwave: true });
        Assert.True(Assert.Single(campaign.Capture().World.Ufos).Detected);
        Assert.True(Assert.Single(campaign.Capture().World.Ufos).HyperDetected);
        Reload(content, campaign, 90, "detection-script.sav");
    }

    [Fact]
    public void CraftScriptRunsOutsideRadarRangeAfterLaunch()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-detection-scripts.rul"]);
        var snapshot = CreateUfoTransitCampaign(content, HalfHour, "UFO_SCRIPT_CRAFT", 2200).Capture()
            .WithCraft("SHIP", craft => craft with
            {
                Logistics = craft.Logistics! with
                {
                    Status = "STR_OUT",
                    Longitude = 0.2,
                    Latitude = 0.1,
                    Speed = 0,
                    Destination = null,
                },
            });
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(91));

        var result = campaign.Execute(new AdvanceCampaignTime(1));

        Assert.DoesNotContain(result.Events, item => item is CampaignActionBlocked);
        Assert.Contains(result.Events, item => item is UfoContactDetected { Hyperwave: false });
        Reload(content, campaign, 91, "craft-detection-script.sav");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConditionalReadsRadarInputsBeforeFinalRoll(bool radar)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-detection-scripts.rul"]);
        var snapshot = CreateUfoTransitCampaign(content, HalfHour, "UFO_SCRIPT_INPUTS", 2200).Capture();
        if (radar) snapshot = snapshot.WithFacility("RADAR_TEST");
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(92));

        var result = campaign.Execute(new AdvanceCampaignTime(1));

        Assert.DoesNotContain(result.Events, item => item is CampaignActionBlocked);
        Assert.Equal(radar, Assert.Single(campaign.Capture().World.Ufos).Detected);
    }

    [Theory]
    [InlineData("loop var i distance; end; return;")]
    [InlineData("div detection_chance 0; return;")]
    [InlineData("var int n 7; mod n 0; set detection_chance 99999; return;")]
    public void ScriptsTheForecastRefusedRunOnAShadowAsTheReferenceRunsThem(string code)
    {
        // A runtime error ends the program with its registers standing (ADR 0045), so each of these detects as the identity script does.
        var rules = $$"""
            ufos:
              - type: UFO_SCRIPT_FREE
                speedMax: 2200
                damageMax: 50
                scripts:
                  detectUfoFromBase: "{{code}}"
              - type: UFO_SCRIPT_CONTROL
                speedMax: 2200
                damageMax: 50
                scripts:
                  detectUfoFromBase: "return detection_type detection_chance;"
            """;
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], extraRules: rules);
        var tested = CampaignState.Restore(CreateUfoTransitCampaign(content, HalfHour, "UFO_SCRIPT_FREE", 2200).Capture()
            .WithFacility("RADAR_TEST"), content, new SplitMix64RandomSource(93));
        var control = CampaignState.Restore(CreateUfoTransitCampaign(content, HalfHour, "UFO_SCRIPT_CONTROL", 2200).Capture()
            .WithFacility("RADAR_TEST"), content, new SplitMix64RandomSource(93));
        var promoted = CampaignState.PromotedTicks;

        var result = tested.Execute(new AdvanceCampaignTime(1));
        var expected = control.Execute(new AdvanceCampaignTime(1));

        Assert.DoesNotContain(result.Events, item => item is CampaignActionBlocked);
        Assert.Equal(promoted + 2, CampaignState.PromotedTicks);
        Assert.Equal(expected.Events.Select(item => item.GetType()), result.Events.Select(item => item.GetType()));
        // The control is detected, so a program whose outputs were zeroed by the error would differ from it.
        Assert.True(Assert.Single(control.Capture().World.Ufos).Detected);
        Assert.True(Assert.Single(tested.Capture().World.Ufos).Detected);
        Reload(content, tested, 93, "free-detection-script.sav");
    }

    [Fact]
    public void ANullModReceiverReadsAsZeroAndTheChanceStaysZeroOnAShadow()
    {
        // The reference's const-member wrappers return zero for a null receiver (Script.h); the forecast used to refuse it.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], extraRules: """
            ufos:
              - type: UFO_NULL_SMOKE
                speedMax: 2200
                damageMax: 50
                scripts:
                  detectUfoFromBase: "var ptr RuleMod absent; absent.getSmokeReduction detection_chance; return;"
            """);
        var campaign = CampaignState.Restore(CreateUfoTransitCampaign(content, HalfHour, "UFO_NULL_SMOKE", 2200).Capture()
            .WithFacility("RADAR_TEST"), content, new SplitMix64RandomSource(94));
        var promoted = CampaignState.PromotedTicks;

        var result = campaign.Execute(new AdvanceCampaignTime(1));

        Assert.DoesNotContain(result.Events, item => item is CampaignActionBlocked);
        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
        Assert.False(Assert.Single(campaign.Capture().World.Ufos).Detected);
    }

    [Theory]
    [InlineData(2, false)] // the decoder's bit without the radar's, which only a script can answer
    [InlineData(3, true)]
    public void AContactStaysOnlyWithTheRadarsBitOfAScriptsAnswer(int type, bool detected)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], extraRules: $"ufos: [{{type: UFO_BIT, speedMax: 2200, damageMax: 50, scripts: {{detectUfoFromBase: \"return {type} 100;\"}}}}]\n");
        var start = CreateUfoTransitCampaign(content, HalfHour, "UFO_BIT", 2200).Capture();
        start = start with { World = start.World with { Ufos = [start.World.Ufos[0] with { Detected = true }] } };
        var campaign = CampaignState.Restore(start, content, new SplitMix64RandomSource(94));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(detected, Assert.Single(campaign.Capture().World.Ufos).Detected);
    }

    [Fact]
    public void AnUnsupportedBindingRefusesThePromotedTickWithNothingChanged()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], extraRules: """
            invs:
              - delete: STR_GROUND
            ufos:
              - type: UFO_SCRIPT_UNSAFE
                speedMax: 2200
                damageMax: 50
                scripts:
                  detectUfoFromBase: "var ptr RuleInventory ground; rules.getRuleInventoryGround ground; return;"
            """);
        var campaign = CreateUfoTransitCampaign(content, HalfHour, "UFO_SCRIPT_UNSAFE", 2200);
        var before = campaign.Capture();

        AssertTimeBlocked(campaign, "Detection script requires missing inventory STR_GROUND.");
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void GlobalScriptsRunInOrderWithoutRuleScript()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], """
            extended:
              scripts:
                detectUfoFromBase:
                  - new: before-detection
                    offset: -1
                    code: set detection_chance 90; return;
                  - new: after-detection
                    offset: 1
                    code: add detection_chance 10; set detection_type DETECTION_HYPERWAVE; return;
            """);
        var campaign = CreateUfoTransitCampaign(content, HalfHour, "UFO_SCOUT", 2200);

        var result = campaign.Execute(new AdvanceCampaignTime(1));

        Assert.DoesNotContain(result.Events, item => item is CampaignActionBlocked);
        Assert.Contains(result.Events, item => item is UfoContactDetected { Hyperwave: true });
    }



    [Fact]
    public void LiteralLoopsAndControlFlowMatchThePinnedVmOracle()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("script-core");
        foreach (var row in TestFixtures.Rows(oracle.RootElement, "cases").Where(row =>
            row.GetProperty("name").GetString() is "counted-loop" or "loop-control"))
        {
            var expected = row.GetProperty("result").GetInt32();
            var code = row.GetProperty("source").GetString()!.Replace("result", "detection_chance", StringComparison.Ordinal)
                .Replace("return detection_chance;", $"if eq detection_chance {expected}; return DETECTION_RADAR 100; end; return DETECTION_NONE 0;", StringComparison.Ordinal);
            var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], $$"""
                ufos:
                  - type: UFO_LITERAL_LOOP
                    speedMax: 2200
                    damageMax: 50
                    scripts:
                      detectUfoFromBase: "{{code}}"
                """);
            var campaign = CreateUfoTransitCampaign(content, HalfHour, "UFO_LITERAL_LOOP", 2200);

            AdvanceUnblocked(campaign, 1);

            Assert.True(Assert.Single(campaign.Capture().World.Ufos).Detected);
            Reload(content, campaign, 110, "literal-loop-detection.sav");
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(4)]
    public void NestedLoopsIgnoreVisibleCounterMutationAndZeroBounds(int limit)
    {
        var expected = Math.Max(0, limit) * 6;
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], extraRules: $$"""
            ufos:
              - type: UFO_NESTED_LOOP
                speedMax: 2200
                damageMax: 50
                scripts:
                  detectUfoFromBase: |
                    var int sum;
                    loop var outer {{limit}};
                      set outer -100;
                      loop var inner 4;
                        add sum inner;
                        set inner 10000;
                      end;
                    end;
                    if eq sum {{expected}}; return DETECTION_RADAR 100; end;
                    return DETECTION_NONE 0;
            """);
        var campaign = CreateUfoTransitCampaign(content, HalfHour, "UFO_NESTED_LOOP", 2200);

        AdvanceUnblocked(campaign, 1);

        Assert.True(Assert.Single(campaign.Capture().World.Ufos).Detected);
    }

    [Theory]
    [InlineData(300000)]
    [InlineData(2147483647)]
    public void OversizedLiteralLoopMeetsTheStepBoundAndRefusesTheTick(int limit)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], extraRules: $$"""
            ufos:
              - type: UFO_OVERSIZED_LOOP
                speedMax: 2200
                damageMax: 50
                scripts:
                  detectUfoFromBase: "loop var i {{limit}}; add detection_chance 0; end; return;"
            """);
        var campaign = CreateUfoTransitCampaign(content, HalfHour, "UFO_OVERSIZED_LOOP", 2200);

        AssertTimeBlocked(campaign, "Detection script failed: Script execution exceeded the 1000000-step limit.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void SkippedOuterLoopDoesNotChargeAnUnreachableOversizedInnerLoop(int limit)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], extraRules: $$"""
            ufos:
              - type: UFO_SKIPPED_LOOP
                speedMax: 2200
                damageMax: 50
                scripts:
                  detectUfoFromBase: |
                    loop var outer {{limit}};
                      loop var inner 2147483647;
                        add detection_chance 1;
                      end;
                    end;
                    return DETECTION_RADAR 100;
            """);
        var campaign = CreateUfoTransitCampaign(content, HalfHour, "UFO_SKIPPED_LOOP", 2200);

        AdvanceUnblocked(campaign, 1);

        Assert.True(Assert.Single(campaign.Capture().World.Ufos).Detected);
    }

    [Fact]
    public void AMonthTickPlaysTheScriptThoughItsHandlersCreateTheUfosItsHalfHourPassDetects()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], extraRules: """
            ufos:
              - type: UFO_MONTH_SCRIPT
                speedMax: 2200
                damageMax: 50
                scripts:
                  detectUfoFromBase: "return detection_type detection_chance;"
            """);
        var campaign = CampaignState.Restore(CreateSnapshot(content, "Month script") with { Time = new(1, 31, 1, 1999, 23, 59, 55) },
            content, new SplitMix64RandomSource(94));
        var promoted = CampaignState.PromotedTicks;

        var result = campaign.Execute(new AdvanceCampaignTime(1));

        Assert.DoesNotContain(result.Events, item => item is CampaignActionBlocked);
        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
    }

    [Fact]
    public void ADayTickWithAnAlienBasePlaysTheScriptThoughItsHandlerCreatesTheMissionThatSpawnsAUfo()
    {
        // GenerateSupplyMission runs in the day's handler and the mission's first wave can spawn in the same tick's half-hour
        // pass, with no mission and no UFO before.
        TestFixtures.LoadVerifiedManifest("strategic-alien-base-activity");
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-alien-base-activity.rul"], extraRules: """
            ufos:
              - type: UFO_DAY_MARK
                speedMax: 2200
                damageMax: 50
                scripts:
                  detectUfoFromBase: "return detection_type detection_chance;"
            """);
        var snapshot = CreateSnapshot(content, "Day mark");
        snapshot = snapshot with
        {
            RandomState = 2,
            Time = new CampaignTime(1, 1, 1, 1999, 23, 59, 55),
            World = snapshot.World with { AlienBases = [new(2, "BASE_MERGED_GENERATING", "RACE_A", 0.2, 0.1)] },
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(40));
        var promoted = CampaignState.PromotedTicks;

        var result = campaign.Execute(new AdvanceCampaignTime(1));

        Assert.DoesNotContain(result.Events, item => item is CampaignActionBlocked);
        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
    }

    [Theory]
    [InlineData("ufo.getDamagePercentage", "damageMax: 0; speedMax: 2200", "", false)]
    [InlineData("ufo.getDamageMax", "damageMax: 2147483647; speedMax: 2200", "raceBonus: {RACE_A: {damageMax: 1}}", false)]
    [InlineData("ufo.Stats.getSpeedMax", "damageMax: 50; speedMax: 2147483647", "raceBonus: {RACE_A: {speedMax: 1}}", false)]
    [InlineData("craft.getDamagePercentage", "damageMax: 50; speedMax: 2200", "", true)]
    public void ConversionsAndSumsThatDoNotFitAnIntReadAsTheReferenceReadsThem(string getter, string stat, string bonus, bool fromCraft)
    {
        // A float that does not fit an int reads as the lowest int and a statistic sum wraps, as the reference's int arithmetic does.
        var statLines = stat.Replace("; ", "\n    ");
        var parser = fromCraft ? "detectUfoFromCraft" : "detectUfoFromBase";
        var code = $"var int value; var int lowest -2147483647; {getter} value; sub lowest 1; if eq value lowest; return DETECTION_RADAR 100; end; return DETECTION_NONE 0;";
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], $$"""
            crafts:
              - type: SHIP
                damageMax: 0
            ufos:
              - type: UFO_INT_RANGE
                {{statLines}}
                {{bonus}}
                scripts:
                  {{parser}}: '{{code}}'
            """);
        var snapshot = CreateUfoTransitCampaign(content, HalfHour, "UFO_INT_RANGE", 2200).Capture().WithFacility("RADAR_TEST");
        if (fromCraft)
            snapshot = snapshot.WithCraft("SHIP", craft => craft with
            {
                Logistics = craft.Logistics! with { Status = "STR_OUT", Speed = 0, Destination = null },
            });
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(95));

        AdvanceUnblocked(campaign, 1);

        Assert.True(Assert.Single(campaign.Capture().World.Ufos).Detected);
    }

    private static CampaignTime HalfHour => new(1, 1, 1, 1999, 1, 29, 55);
}
