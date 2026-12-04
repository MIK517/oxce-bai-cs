using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>What the battle's part of the next stage leaves for the units' part (S8b).</summary>
/// <param name="Deployment">The stage's deployment (<c>ruleDeploy</c>): the alien custom mission's, else the one the mission type names.</param>
/// <param name="Terrain">The terrain the stage's map is made of.</param>
/// <param name="WorldShade">The deployment's shade, which <c>nextStage</c> sets as the global shade after the units are placed (<c>BattlescapeGenerator.cpp:767</c>).</param>
/// <param name="TakeToNextStage">The items that go to the craft tile of the new stage (<c>takeToNextStage</c>), in the reference's order.</param>
/// <param name="Generated">The generated map with its map block items, which were created in the battle.</param>
internal sealed record BattleNextStageResult(string DeploymentId, RuntimeAlienDeploymentRule Deployment, RuntimeTerrain Terrain, int WorldShade,
    IReadOnlyList<BattleItem> TakeToNextStage, BattleMapResult Generated);

/// <summary>
/// <c>BattlescapeState::finishBattle</c>'s next stage and <c>BattlescapeGenerator::nextStage</c> up to the objectives (Phase 7 branch 7 S8a, <c>BattlescapeGenerator.cpp:237-622</c>), on the copy of
/// a battle: the units and items of the old stage (<see cref="BattleState.NextStageUnits"/>, <see cref="BattleState.NextStageItems"/>), then the new stage's rules, terrain, depth, enviro
/// effects, map script and map, with the draws in the reference's order. Nothing is adopted: the live battle stays as it is until S8b (ADR 0044).
/// </summary>
internal static class BattleNextStage
{
    /// <summary>Runs the stage change on <paramref name="battle"/>, which the caller owns (a copy); throws <see cref="MapGenerationException"/> where the reference throws or the port refuses a stage it cannot generate.</summary>
    internal static BattleNextStageResult Run(CampaignState campaign, BattleState battle, string nextStage, BattleTerrainLoader loader)
    {
        var rules = campaign.Content.RuntimeRules;
        var random = campaign.Random;
        // finishBattle: the borrowed equipment is dropped, the summoned VIPs counted and removed, the mission type becomes the next stage.
        battle.FinishBattleUnits();
        battle.MissionType = nextStage;
        var aliensAlive = battle.NextStageUnits();
        var takeToNextStage = battle.NextStageItems(aliensAlive, item => item.Rule.Requirements.All(requirement => campaign.ArcResearch.IsResearched(rules.Research.GetExternalId(requirement))));

        // The custom deployment's and mission's next stages.
        battle.AlienCustomDeploy = NextOf(rules, battle.AlienCustomDeploy);
        battle.AlienCustomMission = NextOf(rules, battle.AlienCustomMission);
        var (id, deployment) = (battle.AlienCustomMission.Length != 0 ? battle.AlienCustomMission : battle.MissionType) is var name && rules.AlienDeployments.TryGet(name, out var handle)
            ? (name, rules.AlienDeployments[handle].Value)
            : throw new MapGenerationException($"Alien Deployment {name} not found.");
        var stage = deployment.Battle;
        battle.TurnLimit = stage.TurnLimit;
        battle.ChronoTrigger = stage.ChronoTrigger;
        battle.CheatTurn = stage.CheatTurn;
        if (!BattleMap.IsSupportedSize(Math.Max(stage.Width, 1), Math.Max(stage.Length, 1), Math.Max(stage.Height, 1)))
            throw new MapGenerationException($"Deployment {id} asks for a {stage.Width}x{stage.Length}x{stage.Height} map, outside the supported size.");
        // The terrain pick is the first draw; a deployment with no terrain throws at the pick.
        if (stage.Terrains.Count == 0) throw new MapGenerationException("Map generator encountered an error: No valid terrain found.");
        var terrainName = stage.Terrains[random.NextInclusive(0, stage.Terrains.Count - 1)];
        var terrain = rules.Battle.Terrains.GetValueOrDefault(terrainName)
            ?? throw new MapGenerationException($"Map generator encountered an error: terrain '{terrainName}' does not exist.");
        // setDepth's next-stage form: the deployment's range, else the terrain's whatever it is.
        battle.Depth = stage.MaximumDepth > 0 ? MonthlyCycle.Generate(random, stage.MinimumDepth, stage.MaximumDepth) : MonthlyCycle.Generate(random, terrain.MinimumDepth, terrain.MaximumDepth);
        ApplyEnviroEffects(campaign, battle, stage, terrain);

        var (script, scriptId) = BattleGenerator.ResolveScript(rules, terrain, stage, random);
        battle.MapScriptId = scriptId;
        battle.TerrainId = terrain.Id;
        // The old map is destroyed: the units have seen nothing of the new one, and no craft or UFO of the battle lands on it.
        var generated = BattleMapGenerator.Generate(rules, loader, random, battle.MissionType, terrain, terrain, script, stage.Width, stage.Length, stage.Height,
            new BattleMapInputs("", "", stage.CustomUfo, null));
        if (generated.Map.Width == 0 || generated.Map.Length == 0 || generated.Map.Height == 0)
            throw new MapGenerationException($"Map script {scriptId} leaves an empty {generated.Map.Width}x{generated.Map.Length}x{generated.Map.Height} map.");
        battle.ReplaceMap(generated.Map);
        battle.SetAmbience(terrain, battle.Seedless);
        BattleGenerator.CreateMapItems(battle, rules, random, generated.Items);
        BattleGenerator.SetupObjectives(battle, stage, rules);
        return new BattleNextStageResult(id, deployment, terrain, stage.Shade, takeToNextStage, generated);
    }

    /// <summary>The stage that follows a custom deployment or mission ("" when it has none or the mod lacks it: <c>getDeployment</c> without the required flag).</summary>
    private static string NextOf(RuntimeRuleCatalog rules, string id)
    {
        if (id.Length == 0 || !rules.AlienDeployments.TryGet(id, out var handle)) return "";
        var next = rules.AlienDeployments[handle].Value.Debriefing.NextStage.Id;
        return next.Length != 0 && rules.AlienDeployments.TryGet(next, out _) ? next : "";
    }

    /// <summary>
    /// <c>applyEnviroEffects</c> with the deployment's environment, else the terrain's: the armor transformations and the three environmental condition draws (none without effects).
    /// X-COM's soldiers and vehicles that wear an armor the environment transforms change it (<see cref="BattleState.TransformNextStageArmors"/>).
    /// </summary>
    private static void ApplyEnviroEffects(CampaignState campaign, BattleState battle, RuntimeDeploymentBattle stage, RuntimeTerrain terrain)
    {
        var rules = campaign.Content.RuntimeRules;
        var enviro = rules.Battle.EnviroArmorTransformations.ContainsKey(stage.EnviroEffects) ? stage.EnviroEffects : terrain.EnviroEffects;
        battle.ArmorTransformations = rules.Battle.EnviroArmorTransformations.GetValueOrDefault(enviro);
        battle.EnviroEffectsId = "";
        battle.EnvironmentalConditions = default;
        if (rules.Battle.EnviroGlobalChances.TryGetValue(enviro, out var chances))
        {
            battle.EnviroEffectsId = enviro;
            var friendly = RandomChance.Percent(campaign.Random, chances.Friendly);
            var hostile = RandomChance.Percent(campaign.Random, chances.Hostile);
            battle.EnvironmentalConditions = (friendly, hostile, RandomChance.Percent(campaign.Random, chances.Neutral));
        }
        // Armor transformation (no armor replacement: that is done only before the first stage).
        if (battle.ArmorTransformations is { } transformations)
            battle.TransformNextStageArmors(transformations, campaign.BattleSoldier, new UnitEquipment(battle, rules, campaign.Random));
    }

    /// <summary>
    /// What stops the next stage before anything changes: the battle's part runs on a copy of the battle with the stream put back afterwards. A map the reference cannot generate refuses with
    /// <c>battle.generation-failed</c>; a stage that generates is still <c>battle.next-stage-unsupported</c> (S8b adopts it). Without the terrain
    /// files there is no copy.
    /// </summary>
    internal static CampaignReason Trial(CampaignState campaign, BattleState battle, string nextStage)
    {
        if (campaign.BattleTerrainFiles is not { } files) return BattleFlowReasons.NextStageUnsupported;
        var loader = new BattleTerrainLoader(campaign.Content.RuntimeRules.Battle, files);
        var random = campaign.Random.State;
        try
        {
            var copy = BattleState.Restore(battle.Capture(), campaign.Content, loader, campaign.Handlers.Operation<ICampaignDeploymentHandOver>().UfoInBattlescape, BattleRestoreCampaign.From(campaign));
            copy.Aborted = battle.Aborted;
            copy.Random = campaign.Random;
            copy.Options = battle.Options;
            Run(campaign, copy, nextStage, loader);
            return BattleFlowReasons.NextStageUnsupported;
        }
        catch (MapGenerationException failure)
        {
            return new CampaignReason(BattleHostReasons.GenerationFailedCode, failure.Message);
        }
        catch (Exception failure) when (failure is InvalidOperationException or ArgumentException or KeyNotFoundException or InvalidDataException or IndexOutOfRangeException)
        {
            // A state or a mod the port cannot carry through the stage (the reference would throw or crash): a named refusal, never an escape from the finish command.
            return BattleFlowReasons.NextStageUnsupported with { Text = $"{BattleFlowReasons.NextStageUnsupported.Text} ({failure.Message})" };
        }
        finally
        {
            campaign.Random.Restore(random);
        }
    }
}
