using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed partial class StrategicWorldAlienBaseGenerationTests
{
    /// <summary>
    /// The forecast budgets that a ten-minute tick can still meet (ADR 0058, "Budgets belong to the short check alone"), whose
    /// other cases are half-hour ticks, which meet none since Phase 8 branch 6 S2 (audit S2-M5). Most are of a mission that an
    /// alien base's hunting starts and whose first wave is born at once (GeoscapeState::baseHunting, AlienMission::think).
    /// </summary>
    [Theory]
    [InlineData(ForecastLimits.AlienMissionLandSelectionWork, 64)]
    [InlineData(ForecastLimits.AlienMissionSpawnGeometryWork, 64)]
    [InlineData(ForecastLimits.AlienMissionActivityForecastsWork, 1024)]
    [InlineData(ForecastLimits.NewUfoEscortSelectionWork, 32)]
    [InlineData(ForecastLimits.BaseObjectiveCreationWork, 4096)]
    [InlineData(ForecastLimits.InfiltrationCountrySearchWork, 4096)]
    [InlineData(ForecastLimits.DirectMissionSiteCreationWork, 4096)]
    [InlineData(ForecastLimits.UfoRetargetingWithGeneratedMissionsWork, 256)]
    [InlineData(ForecastLimits.CraftTargetRemovalWork, 1 << 20)]
    public void ATenMinuteTickPastABudgetIsPromotedAndPlaysLikeADirectOne(string budget, long divisor)
    {
        // The staged mode promotes the tick by its level, which then meets no budget.
        CampaignState.StageEveryTick = false;
        var content = ShortTickContent(budget);
        var initial = ShortTickSnapshot(content, budget);
        CampaignState Restore() => CampaignState.Restore(initial, content, new SplitMix64RandomSource(initial.RandomState));

        // With the whole budget the forecast proves the same tick.
        var control = Restore();
        var (marks, promoted) = (ForecastLimits.BudgetMarks, CampaignState.PromotedTicks);
        AdvanceUnblocked(control, 1);
        Assert.Equal((marks, promoted), (ForecastLimits.BudgetMarks, CampaignState.PromotedTicks));

        var campaign = Restore();
        ForecastLimits.WorkBoundDivisor = divisor;
        try { AssertBudgetMarked(campaign, budget); }
        finally { ForecastLimits.WorkBoundDivisor = 0; }

        var after = campaign.Capture();
        AssertSameState(control.Capture(), after);
        // What the budget is about happened in this tick.
        var (missions, ufos, bases) = (after.World.Missions.Count, after.World.Ufos.Count, after.World.AlienBases.Count);
        Assert.Equal(budget switch
        {
            ForecastLimits.NewUfoEscortSelectionWork => (1, 100, 1),
            ForecastLimits.BaseObjectiveCreationWork or ForecastLimits.InfiltrationCountrySearchWork => (1, 0, 2),
            ForecastLimits.DirectMissionSiteCreationWork => (1, 0, 1),
            ForecastLimits.UfoRetargetingWithGeneratedMissionsWork => (51, 100, 50),
            ForecastLimits.CraftTargetRemovalWork => (0, 0, 0),
            _ => (1, 1, 1),
        }, (missions, ufos, bases));
        if (budget == ForecastLimits.CraftTargetRemovalWork) Assert.DoesNotContain(after.Bases[0].Crafts, static craft => craft.RuleId == "SHIP");
    }

    private static RuntimeContent ShortTickContent(string budget)
    {
        static string Repeat(string text, int count) => string.Join(", ", Enumerable.Repeat(text, count));
        const string scout = "objective: 0, waves: [{ufo: UFO_SCOUT, count: 1, trajectory: ";
        const string noUfo = "waves: [{ufo: NO_UFO, count: 1, timer: 0, trajectory: ";
        var (mission, extra) = budget switch
        {
            // The first waypoint is chosen on land, by up to a hundred tries over every polygon of the globe.
            ForecastLimits.AlienMissionLandSelectionWork => (scout + "SHORT_TICK_LAND, timer: 0}]",
                "ufoTrajectories: [{id: SHORT_TICK_LAND, groundTimer: 2, waypoints: [[4, 3, 100], [2, 2, 80], [0, 0, 50], [0, 3, 50]]}]\n" +
                $"globe: {{polygons: [{Repeat("[10, 0, -10, 20, -10, 20, 10, 0, 10]", 500)}]}}"),
            // Every origin against every first waypoint.
            ForecastLimits.AlienMissionSpawnGeometryWork => (scout + "SHORT_TICK_AREAS, timer: 0}]",
                "ufoTrajectories: [{id: SHORT_TICK_AREAS, waypoints: [[0, 3, 100], [1, 2, 80], [0, 3, 50]]}]\n" +
                $"regions: [{{type: REGION, missionZones: [[{Repeat("[10, 10, 8, 8]", 256)}], [{Repeat("[100, 100, 2, 2]", 256)}]]}}]"),
            // Every origin against every region and country, for the ship's activity.
            ForecastLimits.AlienMissionActivityForecastsWork => (scout + "SHORT_TICK_AREAS, timer: 0}]",
                "ufoTrajectories: [{id: SHORT_TICK_AREAS, waypoints: [[0, 3, 100], [1, 2, 80], [0, 3, 50]]}]\n" +
                $"regions: [{{type: REGION, missionZones: [[{Repeat("[10, 10, 8, 8]", 256)}], [[100, 100, 2, 2]]]}}]"),
            ForecastLimits.NewUfoEscortSelectionWork =>
                ("objective: 0, waves: [{ufo: UFO_SCOUT, count: 100, trajectory: TRAJ_SPAWN_FIXED, timer: 0, hunterKillerPercentage: 100, escort: true}]", ""),
            ForecastLimits.BaseObjectiveCreationWork => ("objective: 2, spawnZone: 1, siteType: ALIEN_BASE_DEPLOY, " + noUfo + "TRAJ_SPAWN_FIXED}]", ""),
            ForecastLimits.InfiltrationCountrySearchWork =>
                ("objective: 1, endlessInfiltration: false, spawnZone: 1, siteType: ALIEN_BASE_DEPLOY, " + noUfo + "TRAJ_SPAWN_FIXED}]",
                    "buildInfiltrationBaseCloseToTheCountry: true"),
            // A texture with a thousand deployments that are never chosen: the wave makes no site.
            ForecastLimits.DirectMissionSiteCreationWork => ("objective: 3, spawnZone: 0, " + noUfo + "DIRECT_SITE, objective: true}]",
                "regions: [{type: REGION, missionZones: [[[10, 10, 5, 5, 36]]]}]\n" +
                $"globe: {{textures: [{{id: 36, deployments: {{{string.Join(", ", Enumerable.Range(0, 1000).Select(static index => $"MISSING_{index}: 0"))}}}}}]}}"),
            _ => (scout + "TRAJ_SPAWN_FIXED, timer: 9000}]", ""),
        };
        return StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-site-spawn.rul"], $$"""
            alienDeployments:
              - type: SHORT_TICK_BASE
                markerName: STR_ALIEN_BASE
                genMissionFreq: 0
                baseDetectionRange: 500
                baseDetectionChance: 100
                huntMissionMaxFrequency: 60
                huntMissionWeights:
                  0: {SHORT_TICK_MISSION: 1}
            alienMissions: [{type: SHORT_TICK_MISSION, {{mission}}}]
            {{extra}}
            """, extraRulesAfterOverlays: true);
    }

    /// <summary>The end of a ten-minute tick at which each base with a craft in its range starts its mission.</summary>
    private static CampaignSnapshot ShortTickSnapshot(RuntimeContent content, string budget)
    {
        static AlienBaseSnapshot Base(int id) => new(id, "SHORT_TICK_BASE", "RACE_A", 0.2, 0.1) { MinutesSinceLastHuntMissionGeneration = 50 };
        var initial = HuntingGeneratedWaveSnapshot(content, new(1, 1, 1, 1999, 0, 9, 55)) with { World = new() { AlienBases = [Base(2)] } };
        return budget switch
        {
            // Every saved hunter looks for its mission among those that fifty bases may start.
            ForecastLimits.UfoRetargetingWithGeneratedMissionsWork => (initial with
            {
                World = new()
                {
                    AlienBases = [.. Enumerable.Range(2, 50).Select(Base)],
                    Missions = [new(7, "SHORT_TICK_MISSION", "REGION", "RACE_A", 1, 0, 0, 100, -1)],
                    Ufos = [.. Enumerable.Range(1, 100).Select(static id => new UfoSnapshot(id, "UFO_SCOUT", 7, "TRAJ_SPAWN_FIXED",
                        0, 0, 0, UfoStatus.Flying, WorldAltitudes.High)
                    { HunterKiller = true, Destination = WorldTargetReference.ForWaypoint(0, new(1, 0.6)) })],
                },
            }).WithNextId("STR_UFO_UNIQUE", 101).WithNextId("ALIEN_MISSIONS", 8),
            // A craft that was destroyed is taken away in the tick's five-second level.
            ForecastLimits.CraftTargetRemovalWork => (initial with { World = new() }).WithCraft("SHIP",
                static craft => craft with { Logistics = craft.Logistics! with { Damage = 10_000 } }),
            _ => initial,
        };
    }
}
