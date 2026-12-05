using Oxce.Core.Diagnostics;
using Oxce.Formats.Yaml;
using Oxce.Mods.Bootstrap;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S1: the debriefing's rule data (<c>AlienDeployment</c>, <c>RuleItem</c>, <c>Unit</c>, <c>RuleCraft</c> and the <c>Mod</c> globals)
/// in the runtime projection, linked and restored from the compiled cache. Reference: <c>Mod/AlienDeployment.cpp</c> (<c>load</c>, the objective
/// getters), <c>Mod/RuleItem.cpp</c>, <c>Mod/Unit.cpp</c>, <c>Mod/RuleCraft.cpp</c>, <c>Mod/Mod.cpp</c> (<c>loadFile</c>, the psi requirements' refresh)
/// and <c>Mod.h</c> (<c>getVideo</c>, <c>getDeployment</c>, <c>getResearch</c>, <c>getItem</c>, <c>getEvent</c> and their <c>error</c> defaults).
/// </summary>
public sealed class DebriefingRuleDataTests
{
    private const string Master = "debriefing-master";

    [Fact]
    public void DeploymentProjectsTheDebriefingFields()
    {
        var rules = LoadFixture().RuntimeRules;

        var deployment = rules.AlienDeployments[rules.AlienDeployments.GetRequired("STAGE_ONE")].Value.Debriefing;

        Assert.Equal(new RuntimeObjectiveLine("STR_OBJ_OK", 500, "STR_DONE"), deployment.ObjectiveComplete);
        Assert.Equal(new RuntimeObjectiveLine("STR_OBJ_BAD", -250, "STR_LOST"), deployment.ObjectiveFailed);
        Assert.True(deployment.ObjectiveComplete.Present);
        Assert.Equal(60, deployment.AbortPenalty);
        Assert.Equal("RES_WIN", Resolved(rules.Research, deployment.UnlockedResearch));
        Assert.Equal("RES_LOSE", Resolved(rules.Research, deployment.UnlockedResearchOnFailure));
        Assert.Equal("BOUNTY", Resolved(rules.Items, deployment.MissionBountyItem));
        Assert.Equal(3, deployment.MissionBountyItemCount);
        Assert.Equal("COUNT_UP", deployment.CounterSuccess);
        Assert.Equal("COUNT_DOWN", deployment.DecreaseCounterSuccess);
        Assert.Equal(("winGame", "", "abortScene"), (deployment.WinCutscene, deployment.LoseCutscene, deployment.AbortCutscene));
        Assert.True(deployment.KeepCraftAfterFailedMission);
        Assert.True(deployment.AllowObjectiveRecovery);
        Assert.True(deployment.IgnoreLivingCivilians);
        Assert.Equal("STAGE_TWO", Resolved(rules.AlienDeployments, deployment.NextStage));
        // chooseSuccessEvent: the weights in the order of the names, a zero weight left out, an unknown name kept with no rule behind it.
        Assert.Equal([("EVENT_NOWHERE", 1UL, false), ("EVENT_WIN", 2UL, true)],
            deployment.SuccessEvents.Select(static weight => (weight.Rule.Id, weight.Weight, weight.Rule.IsResolved)));
        Assert.Equal([("EVENT_LOSE", 1UL)], deployment.FailureEvents.Select(static weight => (weight.Rule.Id, weight.Weight)));
    }

    [Fact]
    public void DeploymentWithoutTheDebriefingKeysHasTheReferenceDefaults()
    {
        var rules = LoadFixture().RuntimeRules;

        var deployment = rules.AlienDeployments[rules.AlienDeployments.GetRequired("PLAIN_DEPLOY")].Value.Debriefing;

        Assert.Equal(RuntimeObjectiveLine.None, deployment.ObjectiveComplete);
        Assert.False(deployment.ObjectiveFailed.Present);
        Assert.Equal(0, deployment.AbortPenalty);
        Assert.Equal(1, deployment.MissionBountyItemCount);
        Assert.Empty(deployment.SuccessEvents);
        Assert.Empty(deployment.FailureEvents);
        Assert.Equal(("", "", ""), (deployment.WinCutscene, deployment.LoseCutscene, deployment.AbortCutscene));
        Assert.False(deployment.KeepCraftAfterFailedMission || deployment.AllowObjectiveRecovery || deployment.IgnoreLivingCivilians);
        Assert.Equal("", deployment.NextStage.Id);
        Assert.False(deployment.NextStage.IsResolved);
    }

    [Fact]
    public void UnknownResearchBountyAndEventNamesLinkToNone()
    {
        var content = LoadFixture();
        var rules = content.RuntimeRules;

        var deployment = rules.AlienDeployments[rules.AlienDeployments.GetRequired("UNKNOWN_NAMES")].Value.Debriefing;

        Assert.Equal(("RES_NOWHERE", false), (deployment.UnlockedResearch.Id, deployment.UnlockedResearch.IsResolved));
        Assert.Equal(("RES_NOWHERE", false), (deployment.UnlockedResearchOnFailure.Id, deployment.UnlockedResearchOnFailure.IsResolved));
        Assert.Equal(("ITEM_NOWHERE", false), (deployment.MissionBountyItem.Id, deployment.MissionBountyItem.IsResolved));
        Assert.False(Assert.Single(deployment.FailureEvents).Rule.IsResolved);
        Assert.True(content.Capabilities.Has(ContentLoadStage.RuntimeLinked));
    }

    [Theory]
    [InlineData("winCutscene: NO_SUCH_SCENE", "winCutscene", "Video NO_SUCH_SCENE not found")]
    [InlineData("loseCutscene: NO_SUCH_SCENE", "loseCutscene", "Video NO_SUCH_SCENE not found")]
    [InlineData("abortCutscene: NO_SUCH_SCENE", "abortCutscene", "Video NO_SUCH_SCENE not found")]
    [InlineData("nextStage: NO_SUCH_STAGE", "nextStage", "Alien Deployment NO_SUCH_STAGE not found")]
    // STR_NULL ("\0") passes Mod::getRule's lookup and then crashes the reference: the port refuses it like an unknown name (ADR 0044).
    [InlineData("winCutscene: \"\\0\"", "winCutscene", "Video \0 not found")]
    [InlineData("loseCutscene: \"\\0\"", "loseCutscene", "Video \0 not found")]
    [InlineData("abortCutscene: \"\\0\"", "abortCutscene", "Video \0 not found")]
    [InlineData("nextStage: \"\\0\"", "nextStage", "Alien Deployment \0 not found")]
    public void UnknownCutsceneAndNextStageFailAtLinkWithTheReferenceError(string line, string property, string message)
    {
        var diagnostics = new DiagnosticCollector();
        var content = LoadFixture(diagnostics, $"alienDeployments:\n  - type: BAD_DEPLOY\n    {line}\n");

        Assert.False(content.Capabilities.Has(ContentLoadStage.RuntimeLinked));
        var error = Assert.Single(diagnostics.Snapshot(), item => item.Severity >= DiagnosticSeverity.Error &&
            item.Message.Contains(property, StringComparison.Ordinal));
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
        Assert.Contains("BAD_DEPLOY", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ItemUnitArmorAndCraftProjectTheDebriefingFields()
    {
        var rules = LoadFixture().RuntimeRules;

        var alloys = rules.Items[rules.Items.GetRequired("ALLOYS")].Value;
        Assert.Equal(7, alloys.Recovery.RecoveryPoints);
        Assert.Equal(3, alloys.Recovery.SpecialType);
        Assert.False(alloys.Recoverable);
        Assert.False(alloys.CorpseRecoverable);
        Assert.True(alloys.Battle.AmmoRechargeable);
        Assert.Equal([("STR_BASE", 150), ("STR_UFO_GROUND_ASSAULT", 10)], alloys.Recovery.RecoveryDividers.Select(static pair => (pair.Key, pair.Value)));
        var transformation = Assert.Single(alloys.Recovery.RecoveryTransformations);
        Assert.Equal("BOUNTY", Resolved(rules.Items, transformation.Item));
        Assert.Equal([1, 2], transformation.Weights);
        var plain = rules.Items[rules.Items.GetRequired("STORE")].Value;
        Assert.Equal((0, -1), (plain.Recovery.RecoveryPoints, plain.Recovery.SpecialType));
        Assert.True(plain.Recoverable && plain.CorpseRecoverable);
        var live = rules.Items[rules.Items.GetRequired("LIVE_ALIEN")].Value;
        Assert.True(live.IsAlien);
        Assert.Equal(1, live.PrisonType);

        var alien = rules.Units[rules.Units.GetRequired("ALIEN")].Value;
        Assert.Equal((40, "STR_SCIENTIST"), (alien.Value, alien.CivilianRecoveryType));
        Assert.Equal("LIVE_ALIEN", rules.Items.GetExternalId(alien.LiveAlien!.Value));
        Assert.Equal(0, rules.Units[rules.Units.GetRequired("PLAIN")].Value.Value);

        var armor = rules.Armors[rules.Armors.GetRequired("ARMOR")].Value;
        Assert.True(armor.Battle.InstantWoundRecovery);
        Assert.Equal("CORPSE", rules.Items.GetExternalId(armor.CorpseGeoscape!.Value));

        var craft = rules.Crafts[rules.Crafts.GetRequired("CRAFT")].Value;
        Assert.Equal((5, true), (craft.Score, craft.KeepCraftAfterFailedMission));
        var basic = rules.Crafts[rules.Crafts.GetRequired("BASIC")].Value;
        Assert.Equal((0, false), (basic.Score, basic.KeepCraftAfterFailedMission));
    }

    [Fact]
    public void ModGlobalsProjectTheDebriefingSettings()
    {
        var campaign = LoadFixture().RuntimeRules.Campaign;
        var debriefing = campaign.Debriefing;

        Assert.Equal([(0, "STR_POOR"), (100, "STR_GOOD")], debriefing.MissionRatings.Select(static rating => (rating.Score, rating.Text)));
        Assert.True(debriefing.GiveScoreAlsoForResearchedArtifacts);
        Assert.True(debriefing.ManaTrainingPrimary);
        Assert.True(debriefing.ManaTrainingSecondary);
        Assert.False(debriefing.ReplenishManaAfterMission);
        Assert.False(debriefing.ReplenishHealthAfterMission);
        // StatString::load: the conditions in the fixed order, a missing bound keeping 0 or 255, and an entry with none.
        Assert.Equal(2, debriefing.StatStrings.Count);
        Assert.Equal("!", debriefing.StatStrings[0].Text);
        Assert.Equal([("psiStrength", 30, 255), ("bravery", 60, 100), ("tu", 0, 90)],
            debriefing.StatStrings[0].Conditions.Select(static condition => (condition.Stat, condition.Minimum, condition.Maximum)));
        Assert.Equal(("?", 0), (debriefing.StatStrings[1].Text, debriefing.StatStrings[1].Conditions.Count));
        // Mod::getAlienFuelName and getAlienFuelQuantity are already projected; the psi requirements follow the first psi laboratory facility.
        Assert.Equal(("ALLOYS", 5), (campaign.AlienFuelName, campaign.AlienFuelQuantity));
        Assert.Equal(["RES_WIN"], campaign.PsiRequirements.Select(static reference => reference.Id)); // not PSI_LAB_TWO's
        Assert.All(campaign.PsiRequirements, static reference => Assert.True(reference.IsResolved));
    }

    [Fact]
    public void PsiUnlockResearchReplacesThePsiRequirements()
    {
        var campaign = LoadFixture(rules: "psiUnlockResearch: RES_PSI\n").RuntimeRules.Campaign;

        Assert.Equal(["RES_PSI"], campaign.PsiRequirements.Select(static reference => reference.Id));
    }

    [Fact]
    public void ALaterFileThatRemovesTheLastPsiLaboratoryKeepsTheEarlierRequirements()
    {
        // Mod::loadFile refreshes _psiRequirements only when a psi laboratory exists after that file.
        var campaign = LoadFixture(rules: "facilities:\n  - update: PSI_LAB\n    psiLabs: 0\n  - delete: PSI_LAB_TWO\n").RuntimeRules.Campaign;

        Assert.Equal(["RES_WIN"], campaign.PsiRequirements.Select(static reference => reference.Id));
    }

    [Fact]
    public void ALaterFileReplacesTheRequirementsWhenTheFirstPsiLaboratoryChanges()
    {
        var campaign = LoadFixture(rules: "facilities:\n  - update: PSI_LAB\n    psiLabs: 0\n").RuntimeRules.Campaign;

        Assert.Equal(["RES_LOSE"], campaign.PsiRequirements.Select(static reference => reference.Id));
    }

    [Fact]
    public void ModsWithoutTheGlobalsHaveTheReferenceDefaults()
    {
        var campaign = ContentSnapshotBuilder.Build(TestFixtures.CreateRuntimeRuleLinkingPlan()).Content.RuntimeRules.Campaign;

        Assert.Empty(campaign.Debriefing.MissionRatings);
        Assert.Empty(campaign.Debriefing.StatStrings);
        Assert.True(campaign.Debriefing.ReplenishManaAfterMission && campaign.Debriefing.ReplenishHealthAfterMission);
        Assert.False(campaign.Debriefing.GiveScoreAlsoForResearchedArtifacts || campaign.Debriefing.ManaTrainingPrimary ||
            campaign.Debriefing.ManaTrainingSecondary);
        Assert.Empty(campaign.PsiRequirements);
    }

    [Fact]
    public void LaterModsAppendStatStringsAndReplaceTheMissionRatings()
    {
        var campaign = LoadFixture(rules: "missionRatings: {5: STR_LATER}\nstatStrings:\n  - string: \"#\"\n    melee: [10, 20]\n")
            .RuntimeRules.Campaign.Debriefing;

        // The addendum is a ruleset file of the same mod, loaded after the fixture's (the reference loads file names in descending order).
        Assert.Equal([(5, "STR_LATER")], campaign.MissionRatings.Select(static rating => (rating.Score, rating.Text)));
        Assert.Equal(["!", "?", "#"], campaign.StatStrings.Select(static entry => entry.Text));
    }

    [Fact]
    public void LaterDefinitionsMergeTheEventWeightsAndKeepTheObjectiveElementsTheyOmit()
    {
        var rules = LoadFixture(rules: """
            alienDeployments:
              - update: STAGE_ONE
                successEvents: {EVENT_WIN: 0, EVENT_LOSE: 3}
                despawnEvents: {EVENT_WIN: 5}
                objectiveComplete: [STR_OBJ_NEW]
                objectiveFailed: [STR_BAD_NEW, 9]
              - type: REF_DEPLOY
                refNode:
                  successEvents: {EVENT_WIN: 2, EVENT_LOSE: 7}
                  objectiveComplete: [STR_REF, 9]
                successEvents: {EVENT_LOSE: 0, EVENT_NOWHERE: 4}
                objectiveComplete: [STR_REF_OWN]
            """).RuntimeRules;

        var stage = rules.AlienDeployments[rules.AlienDeployments.GetRequired("STAGE_ONE")].Value;
        // The earlier weights stay, a later zero weight removes its entry, and a one-element objective keeps the earlier score.
        Assert.Equal([("EVENT_LOSE", 3UL), ("EVENT_NOWHERE", 1UL)],
            stage.Debriefing.SuccessEvents.Select(static weight => (weight.Rule.Id, weight.Weight)));
        Assert.Equal(new RuntimeObjectiveLine("STR_OBJ_NEW", 500, "STR_DONE"), stage.Debriefing.ObjectiveComplete);
        Assert.Equal(new RuntimeObjectiveLine("STR_BAD_NEW", 9, "STR_LOST"), stage.Debriefing.ObjectiveFailed);
        Assert.Equal([("EVENT_WIN", 5UL)], stage.DespawnEvents.Select(static pair => (pair.Key, pair.Value)));
        // refNode supplies the base the definition's own keys merge into.
        var derived = rules.AlienDeployments[rules.AlienDeployments.GetRequired("REF_DEPLOY")].Value.Debriefing;
        Assert.Equal([("EVENT_NOWHERE", 4UL), ("EVENT_WIN", 2UL)],
            derived.SuccessEvents.Select(static weight => (weight.Rule.Id, weight.Weight)));
        Assert.Equal(("STR_REF_OWN", 9), (derived.ObjectiveComplete.Text, derived.ObjectiveComplete.Score));
    }

    [Fact]
    public void ANullMissionRatingsMapClearsTheRatings()
    {
        var debriefing = LoadFixture(rules: "missionRatings:\n").RuntimeRules.Campaign.Debriefing;

        Assert.Empty(debriefing.MissionRatings);
    }

    [Fact]
    public void RestoredCacheEqualsTheFreshBuild()
    {
        var root = CopyFixture(null);
        try
        {
            var request = InstallationLoadRequest.ForMasterAndAddOn(root, Master, "-", TestFixtures.Engine);
            var fresh = InstallationContentLoader.Load(request, new() { RetainCompatibilityData = true }, cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(fresh.IsSuccess, fresh.DescribeFailure());
            var restored = InstallationContentLoader.Load(request, new() { RetainCompatibilityData = true }, cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(restored.IsSuccess, restored.DescribeFailure());
            Assert.Equal(CompiledContentCacheStatus.Hit, restored.CacheStatus);
            StrategicReadinessTestContent.AssertSameContent(fresh.Content!, restored.Content!);

            var stage = restored.Content!.RuntimeRules.AlienDeployments;
            Assert.Equal(500, stage[stage.GetRequired("STAGE_ONE")].Value.Debriefing.ObjectiveComplete.Score);
            Assert.Equal(2, restored.Content.RuntimeRules.Campaign.Debriefing.StatStrings.Count);
            Assert.Equal(-250, restored.CompatibilityData!.Catalog.TerrainDeployment.AlienDeployments.Rules
                .Single(static rule => rule.Id == "STAGE_ONE").Value.ObjectiveFailed.Score);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void PrivateProjectedDebriefingFieldsEqualTheTypedRulesOnTheCorpus()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        {
            foreach (var (master, addOn) in new[] { ("xcom1", "-"), ("xcom2", "-"), ("40k", "40k_ROSIGMA_edits") })
            {
                var request = InstallationLoadRequest.ForMasterAndAddOn(installation, master, addOn, new("Extended", "8.6.1.0"));
                var loaded = InstallationContentLoader.Load(request, new() { RetainCompatibilityData = true },
                    cancellationToken: TestContext.Current.CancellationToken);
                // A link that succeeds also shows that no deployment names an unknown cutscene or next stage.
                Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
                var rules = loaded.Content!.RuntimeRules;
                var typed = loaded.CompatibilityData!.Catalog.TerrainDeployment.AlienDeployments.Rules;
                Assert.NotEmpty(typed);
                foreach (var rule in typed)
                {
                    var projected = rules.AlienDeployments[rules.AlienDeployments.GetRequired(rule.Id)].Value.Debriefing;
                    var context = $"{master}/{rule.Id}";
                    Assert.True(rule.Value.ObjectiveComplete.Text == projected.ObjectiveComplete.Text &&
                        rule.Value.ObjectiveComplete.Score == projected.ObjectiveComplete.Score, context);
                    Assert.True(rule.Value.ObjectiveFailed.Text == projected.ObjectiveFailed.Text &&
                        rule.Value.ObjectiveFailed.Score == projected.ObjectiveFailed.Score, context);
                    Assert.Equal(rule.Value.Integers["abortPenalty"], projected.AbortPenalty);
                    Assert.Equal(rule.Value.Integers["missionBountyItemCount"], projected.MissionBountyItemCount);
                    Assert.Equal(rule.Value.Strings["winCutscene"].Replace("\0", ""), projected.WinCutscene);
                    Assert.Equal(rule.Value.Strings["loseCutscene"].Replace("\0", ""), projected.LoseCutscene);
                    Assert.Equal(rule.Value.Strings["abortCutscene"].Replace("\0", ""), projected.AbortCutscene);
                    Assert.Equal(rule.Value.Strings["nextStage"].Replace("\0", ""), projected.NextStage.Id);
                    Assert.Equal(rule.Value.Strings["unlockedResearch"], projected.UnlockedResearch.Id);
                    Assert.Equal(rule.Value.Strings["unlockedResearchOnFailure"], projected.UnlockedResearchOnFailure.Id);
                    Assert.Equal(rule.Value.Strings["missionBountyItem"], projected.MissionBountyItem.Id);
                    Assert.Equal(rule.Value.Strings["counterSuccess"], projected.CounterSuccess);
                    Assert.Equal(rule.Value.Strings["decreaseCounterSuccess"], projected.DecreaseCounterSuccess);
                    Assert.Equal(rule.Value.Booleans["keepCraftAfterFailedMission"], projected.KeepCraftAfterFailedMission);
                    Assert.Equal(rule.Value.Booleans["allowObjectiveRecovery"], projected.AllowObjectiveRecovery);
                    Assert.Equal(rule.Value.Booleans["ignoreLivingCivilians"], projected.IgnoreLivingCivilians);
                    Assert.Equal(Weights(rule.Value.SuccessEvents), projected.SuccessEvents.Select(static weight => (weight.Rule.Id, weight.Weight)));
                    Assert.Equal(Weights(rule.Value.FailureEvents), projected.FailureEvents.Select(static weight => (weight.Rule.Id, weight.Weight)));
                }
                foreach (var rule in loaded.CompatibilityData.Catalog.Items.Items.Rules)
                {
                    var projected = rules.Items[rules.Items.GetRequired(rule.Id)].Value.Recovery;
                    Assert.Equal((rule.Value.Values.GetInteger("recoveryPoints"), rule.Value.Values.GetInteger("specialType")),
                        (projected.RecoveryPoints, projected.SpecialType));
                    Assert.Equal(rule.Value.RecoveryDividers.OrderBy(static pair => pair.Key, StringComparer.Ordinal),
                        projected.RecoveryDividers.AsEnumerable());
                    Assert.Equal(rule.Value.RecoveryTransformations.OrderBy(static pair => pair.Key, StringComparer.Ordinal)
                        .Select(static pair => (pair.Key, pair.Value.AsEnumerable())),
                        projected.RecoveryTransformations.Select(static pair => (pair.Item.Id, pair.Weights.AsEnumerable())));
                }
                foreach (var rule in loaded.CompatibilityData.Catalog.PersonnelTactical.Units.Rules)
                {
                    var projected = rules.Units[rules.Units.GetRequired(rule.Id)].Value;
                    Assert.Equal(rule.Value.Integers["value"], projected.Value);
                    Assert.Equal(rule.Value.Strings["civilianRecoveryType"], projected.CivilianRecoveryType);
                }
                foreach (var rule in loaded.CompatibilityData.Catalog.EquipmentProduction.Crafts.Rules)
                    Assert.Equal(rule.Value.Booleans["keepCraftAfterFailedMission"],
                        rules.Crafts[rules.Crafts.GetRequired(rule.Id)].Value.KeepCraftAfterFailedMission);
                // The globals are the typed settings' (the psi requirements are the linker's own reading of the facilities).
                Assert.Same(loaded.CompatibilityData.Catalog.CampaignStart.Settings.Debriefing, rules.Campaign.Debriefing);
            }
        }
    }

    private static IEnumerable<(string Id, ulong Weight)> Weights(YamlNode? node) =>
        node is YamlMappingNode mapping
            ? mapping.Entries.Select(static entry => (Id: YamlValueReader.ReadString(entry.Key), Weight: YamlValueReader.ReadUInt64(entry.Value)))
                .Where(static pair => pair.Weight != 0).OrderBy(static pair => pair.Id, StringComparer.Ordinal)
            : [];

    private static string Resolved<TFamily, TProjection>(RuntimeRuleFamily<TFamily, TProjection> family,
        RuntimeRuleReference<TFamily> reference) where TProjection : notnull => family.GetExternalId(reference.Handle!.Value);

    private static RuntimeContent LoadFixture(DiagnosticCollector? diagnostics = null, string? rules = null)
    {
        var root = CopyFixture(rules);
        try
        {
            var plan = TestFixtures.CreatePlan(Path.Combine(root, "standard"), Master);
            return ContentSnapshotBuilder.Build(plan, diagnostics).Content;
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static string CopyFixture(string? extraRules)
    {
        var root = Path.Combine(Path.GetTempPath(), $"oxce-debriefing-rules-{Guid.NewGuid():N}");
        var master = Path.Combine(root, "standard", Master);
        TestFixtures.CopyDirectory(TestFixtures.PublicModsPath("debriefing-rules") + "/" + Master, master);
        Directory.CreateDirectory(Path.Combine(root, "user", "mods"));
        if (extraRules is not null) File.WriteAllText(Path.Combine(master, "Ruleset", "00-extra.rul"), extraRules);
        return root;
    }
}
