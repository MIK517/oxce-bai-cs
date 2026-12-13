using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleNextStageTests;
using static Oxce.CompatibilityTests.BattleOutcomeTestSupport;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S8a, the audit's closing tests: the new stage's draws in the reference's order, its environmental effects and depth, the refusals the stage and the trial name, and the
/// item sort's branches the first tests leave out (<c>BattlescapeGenerator::nextStage</c>).
/// </summary>
public sealed class BattleNextStageStageTests
{
    private const string Chances = "    environmentalConditions: {STR_FRIENDLY: {globalChance: 50}, STR_HOSTILE: {globalChance: 50}, STR_NEUTRAL: {globalChance: 50}}\n";

    private static string Deployment(string id, string extra = "", string terrains = "[TEST_TERRAIN]", string script = "BASIC") =>
        $"  - type: {id}\n    width: 20\n    length: 20\n    height: 2\n    terrains: {terrains}\n    script: {script}\n    race: RACE_TEST\n    data: [{{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}}]\n{extra}";

    /// <summary>Environments ENV_STAGE (<paramref name="effects"/>) and ENV_TERRAIN (always hostile only), the latter and a depth of 3 on the test terrain.</summary>
    private static Func<string, string> Environments(string effects, string terrain = "") => rules =>
    {
        rules = Replaced(rules, "  - type: ENV_FLOAT\n",
            $"  - type: ENV_STAGE\n{effects}  - type: ENV_TERRAIN\n    environmentalConditions: {{STR_FRIENDLY: {{globalChance: 0}}, STR_NEUTRAL: {{globalChance: 0}}}}\n  - type: ENV_FLOAT\n");
        // The first stage's deployment has no race of its own, which a deep terrain would make an unknown underwater one.
        return terrain.Length == 0 ? rules : Replaced(Replaced(rules, "  - name: TEST_TERRAIN\n", $"  - name: TEST_TERRAIN\n{terrain}"), "  - type: UFO_SUITED\n", "  - type: UFO_SUITED\n    race: RACE_TEST\n");
    };

    private static BattleState Copy(Arena arena)
    {
        var campaign = arena.Campaign;
        var loader = new BattleTerrainLoader(campaign.Content.RuntimeRules.Battle, campaign.BattleTerrainFiles!);
        var copy = BattleState.Restore(arena.Battle.Capture(), campaign.Content, loader, "", BattleRestoreCampaign.From(campaign));
        copy.Random = campaign.Random;
        return copy;
    }

    [Fact]
    public void TheStagesDrawsComeInTheOrderTerrainDepthEnvironmentalConditions()
    {
        // Two terrains, no depth anywhere (the terrain's range still draws in the next stage's setDepth), three 50% conditions.
        var arena = Areas(rules: Environments(Chances), extraDeployments: Deployment("STAGE_ORDER", "    enviroEffects: ENV_STAGE\n", "[TEST_TERRAIN, TEST_TERRAIN]"));
        var seen = new HashSet<(bool, bool, bool)>();
        for (ulong seed = 1; seed <= 24; seed++)
        {
            arena.Campaign.Random.Restore(seed);
            var (copy, _) = Run(arena, stage: "STAGE_ORDER");

            var replay = new SplitMix64RandomSource(seed);
            replay.NextInclusive(0, 1);
            Assert.Equal(0, MonthlyCycle.Generate(replay, 0, 0));
            var expected = (RandomChance.Percent(replay, 50), RandomChance.Percent(replay, 50), RandomChance.Percent(replay, 50));
            Assert.Equal(("ENV_STAGE", expected), (copy.EnviroEffectsId, copy.EnvironmentalConditions));
            seen.Add(expected);
        }
        // The draws are not all alike, so a different order or a missing draw would show.
        Assert.True(seen.Count > 4);
    }

    [Fact]
    public void TheDeploymentsEnvironmentWinsOverTheTerrainsAndTheTerrainsIsUsedWhenTheDeploymentNamesNone()
    {
        var arena = Areas(rules: Environments("    environmentalConditions: {STR_FRIENDLY: {globalChance: 100}, STR_HOSTILE: {globalChance: 0}, STR_NEUTRAL: {globalChance: 100}}\n",
            "    enviroEffects: ENV_TERRAIN\n"),
            extraDeployments: Deployment("STAGE_OWN", "    enviroEffects: ENV_STAGE\n") + Deployment("STAGE_NONE_NAMED"));

        var (own, _) = Run(arena, stage: "STAGE_OWN");
        Assert.Equal(("ENV_STAGE", (true, false, true)), (own.EnviroEffectsId, own.EnvironmentalConditions));

        var (terrain, _) = Run(arena, stage: "STAGE_NONE_NAMED");
        Assert.Equal(("ENV_TERRAIN", (false, true, false)), (terrain.EnviroEffectsId, terrain.EnvironmentalConditions));
    }

    [Fact]
    public void AStageWithoutEffectsResetsTheEnvironmentTheFirstStageHad()
    {
        var arena = Areas();

        var (copy, _) = Run(arena, prepare: copy =>
        {
            copy.EnviroEffectsId = "ENV_FLOAT";
            copy.EnvironmentalConditions = (true, true, true);
            copy.ArmorTransformations = new Dictionary<string, string> { ["ARMOR"] = "SUIT" };
        });

        Assert.Equal(("", default((bool, bool, bool))), (copy.EnviroEffectsId, copy.EnvironmentalConditions));
        Assert.Null(copy.ArmorTransformations);
    }

    [Fact]
    public void TheDeploymentsDepthRangeWinsOverTheTerrainsAndTheTerrainsIsUsedOtherwise()
    {
        var arena = Areas(rules: Environments("", "    depth: [3, 3]\n"), extraDeployments: Deployment("STAGE_DEEP", "    depth: [7, 7]\n") + Deployment("STAGE_SHALLOW"));

        Assert.Equal(7, Run(arena, stage: "STAGE_DEEP").Copy.Depth);
        Assert.Equal(3, Run(arena, stage: "STAGE_SHALLOW").Copy.Depth);
    }

    [Fact]
    public void AStageThePortCannotMakeRefusesByName()
    {
        var arena = Areas(rules: rules => Replaced(rules, "mapScripts:\n", "mapScripts:\n  - type: EMPTY\n    commands:\n      - {type: resize, size: [0, 0, 0]}\n"),
            extraDeployments: Deployment("STAGE_SCRIPTLESS", script: "NO_SUCH_SCRIPT") + Deployment("STAGE_EMPTY", script: "EMPTY") + Deployment("STAGE_NO_TERRAIN_FILE", terrains: "[NO_SUCH_TERRAIN]") +
                "  - type: STAGE_HUGE\n    width: 100000\n    length: 100000\n    height: 2\n    terrains: [TEST_TERRAIN]\n    script: BASIC\n    race: RACE_TEST\n    data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}]\n");

        Assert.Contains("NO_SUCH_STAGE not found", Assert.Throws<MapGenerationException>(() => Run(arena, stage: "NO_SUCH_STAGE")).Message);
        Assert.Contains("outside the supported size", Assert.Throws<MapGenerationException>(() => Run(arena, stage: "STAGE_HUGE")).Message);
        Assert.Contains("terrain 'NO_SUCH_TERRAIN' does not exist", Assert.Throws<MapGenerationException>(() => Run(arena, stage: "STAGE_NO_TERRAIN_FILE")).Message);
        Assert.Contains("NO_SUCH_SCRIPT script not found", Assert.Throws<MapGenerationException>(() => Run(arena, stage: "STAGE_SCRIPTLESS")).Message);
        Assert.Contains("failed to fully generate", Assert.Throws<MapGenerationException>(() => Run(arena, stage: "STAGE_EMPTY")).Message);
    }

    [Fact]
    public void ATransformationWhoseSoldierOrTargetArmorIsMissingRefuses()
    {
        var arena = Areas();
        var copy = Copy(arena);
        var equipment = new UnitEquipment(copy, arena.Rules, arena.Campaign.Random);
        var suit = new Dictionary<string, string> { [copy.UnitById(arena.Soldier.Id)!.ArmorId] = "FLOAT_SUIT" };

        // The campaign no longer has the soldier the unit is.
        Assert.Contains("which the campaign does not have", Assert.Throws<MapGenerationException>(() => copy.TransformNextStageArmors(suit, static _ => null, equipment)).Message);
        // A target armor the catalog lacks.
        var missing = new Dictionary<string, string> { [copy.UnitById(arena.Soldier.Id)!.ArmorId] = "NO_SUCH_ARMOR" };
        Assert.Contains("does not exist", Assert.Throws<MapGenerationException>(() => copy.TransformNextStageArmors(missing, arena.Campaign.BattleSoldier, equipment)).Message);
    }

    [Fact]
    public void ATransformedVehicleLosesTheUnitRulesSpecialAbilityTheNewArmorLacks()
    {
        var arena = Areas(rules: rules => Replaced(Replaced(rules, "  - type: ALIEN\n", "  - type: ALIEN\n    specab: 2\n"), "  - type: ENV_FLOAT\n",
            "  - type: ENV_STAGE\n    armorTransformations: {SMALL_VEHICLE_ARMOR: FLOAT_SUIT}\n  - type: ENV_FLOAT\n"),
            extraDeployments: EnviroStage);
        var tank = Xcom(arena, BattleState.MaximumSoldierId + 50, 12, 12);

        // The constructor takes the unit rule's special ability where the armor has none, and the first stage's units keep it.
        var before = Copy(arena);
        Assert.Equal(2, before.SpecialAbilityOf(before.UnitById(tank.Id)!));
        var (copy, _) = Run(arena, stage: "STAGE_ENV");

        var changed = copy.UnitById(tank.Id)!;
        Assert.Equal("FLOAT_SUIT", changed.ArmorId);
        Assert.Equal(0, copy.SpecialAbilityOf(changed));
        // Restored from a save, the constructor's fallback is back (the reference's own quirk).
        var loaded = BattleState.Restore(copy.Capture(), arena.Campaign.Content, new BattleTerrainLoader(arena.Campaign.Content.RuntimeRules.Battle, arena.Campaign.BattleTerrainFiles!), "", BattleRestoreCampaign.From(arena.Campaign));
        Assert.Equal(2, loaded.SpecialAbilityOf(loaded.UnitById(tank.Id)!));
    }

    [Fact]
    public void ATransformedVehiclesLostSpecialAbilityStaysLostThroughTheNextStageChange()
    {
        var arena = Areas(rules: rules => Replaced(Replaced(rules, "  - type: ALIEN\n", "  - type: ALIEN\n    specab: 2\n"), "  - type: ENV_FLOAT\n",
            "  - type: ENV_STAGE\n    armorTransformations: {SMALL_VEHICLE_ARMOR: FLOAT_SUIT}\n  - type: ENV_FLOAT\n"),
            extraDeployments: EnviroStage);
        var tank = Xcom(arena, BattleState.MaximumSoldierId + 50, 12, 12);
        var campaign = arena.Campaign;

        // The first stage changes the armor to one with no ability, the second changes nothing: the reference's units are never reloaded in between, so the unit rule's ability does not come back.
        var first = BattleNextStage.Adopt(campaign, arena.Battle, "STAGE_ENV");
        Assert.Equal(0, first.SpecialAbilityOf(first.UnitById(tank.Id)!));
        var second = BattleNextStage.Adopt(campaign, first, Stage);

        var unit = second.UnitById(tank.Id)!;
        Assert.Equal("FLOAT_SUIT", unit.ArmorId);
        Assert.Equal(0, second.SpecialAbilityOf(unit));
    }

    private const string EnviroStage = "  - type: STAGE_ENV\n    width: 20\n    length: 20\n    height: 2\n    terrains: [TEST_TERRAIN]\n    script: BASIC\n    race: RACE_TEST\n    data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}]\n    enviroEffects: ENV_STAGE\n";

    [Fact]
    public void ASoldierWithNoRecordedOriginalArmorRemembersTheOneHeWoreBeforeTheChange()
    {
        var arena = Areas(rules: Transforming("SUIT: FLOAT_SUIT"), extraDeployments: EnviroStage);

        var (copy, _) = Run(arena, stage: "STAGE_ENV", prepare: copy => copy.UnitById(arena.Soldier.Id)!.OriginalArmorId = "");

        Assert.Equal(("FLOAT_SUIT", "SUIT"), (copy.UnitById(arena.Soldier.Id)!.ArmorId, copy.UnitById(arena.Soldier.Id)!.OriginalArmorId));
    }

    [Fact]
    public void AnUnresearchedItemGoesHomeEvenWhereTheBattleIsWonAndTheStageTakesTheResearchedOnes()
    {
        var arena = Areas();
        KillByXcom(arena.Alien);
        var secret = Floor(arena, 3, 3);
        var plain = Floor(arena, 4, 4);

        var copy = Copy(arena);
        var alive = copy.NextStageUnits();
        var onward = copy.NextStageItems(alive, item => item.Id != secret.Id);

        Assert.Contains(secret.Id, copy.GuaranteedRecoveredItems.Select(static item => item.Id));
        Assert.DoesNotContain(onward, item => item.Id == secret.Id);
        Assert.Contains(plain.Id, onward.Select(static item => item.Id));
    }

    [Fact]
    public void ABodyOnTheExitTileGoesOnWithTheSoldiersUnlessItIsOneTheyLeaveBehind()
    {
        var arena = Areas();
        // An alien still fights, so the items go by their tile.
        var foe = new BattleUnit(BattleState.MaximumSoldierId + 60, BattleFaction.Hostile, arena.Alien.Controller)
        {
            Stats = arena.Alien.Stats,
            ArmorId = arena.Alien.ArmorId,
            ArmorSize = 1,
            UnitType = arena.Alien.UnitType,
            Health = 10,
        };
        arena.Battle.AddUnit(foe);
        foe.Status = BattleUnitStatus.Dead;
        var lying = Xcom(arena, BattleState.MaximumSoldierId + 61, 20, 20);
        lying.Status = BattleUnitStatus.Unconscious;
        var alienBody = Floor(arena, 12, 12);
        alienBody.CorpseUnitId = foe.Id;
        var friendBody = Floor(arena, 13, 12);
        friendBody.CorpseUnitId = lying.Id;

        var copy = Copy(arena);
        var alive = copy.NextStageUnits();
        var onward = copy.NextStageItems(alive, static _ => true);

        Assert.Equal(1, alive);
        Assert.Contains(alienBody.Id, copy.ConditionalRecoveredItems.Select(static item => item.Id));
        Assert.Contains(friendBody.Id, onward.Select(static item => item.Id));
    }

    [Fact]
    public void TheTrialLetsAPortFailureEscapeToTheBattlesFaultPath()
    {
        var arena = Areas();
        // A failure the port raises as an exception of its own (here the terrain files) is a defect: the trial does not
        // turn it into a generation refusal, so the command guard faults the battle (audit BA3, ADR 0038).
        var campaign = arena.Campaign;
        var real = campaign.BattleTerrainFiles!;
        var stream = campaign.Random.State;
        campaign.BattleTerrainFiles = new BrokenFiles();
        try
        {
            var failure = Assert.Throws<InvalidOperationException>(() => BattleNextStage.Trial(campaign, arena.Battle, Stage));
            Assert.Equal("broken terrain files", failure.Message);
        }
        finally
        {
            campaign.BattleTerrainFiles = real;
        }
        Assert.Equal(stream, campaign.Random.State);
    }

    private sealed class BrokenFiles : IBattleTerrainFiles
    {
        public ReadOnlyMemory<byte>? Read(string virtualPath) => throw new InvalidOperationException("broken terrain files");
    }
}
