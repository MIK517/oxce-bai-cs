using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicMissionScriptTests
{
    private static Oxce.Mods.Rulesets.Content.RuntimeContent Load()
    {
        TestFixtures.LoadVerifiedManifest("strategic-script-rules");
        return StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-mission-scripts.rul"]);
    }

    [Fact]
    public void OrderedMissionsPersistRunLimitAndStrategyTable()
    {
        var content = Load();
        var initial = CreateSnapshot(content, "Mission scripts") with { RandomState = 17 };
        var expected = new SplitMix64RandomSource(17);
        expected.NextInclusive(0, 99); // START execution odds
        expected.NextInclusive(0, 99); // START target-base odds
        expected.NextInclusive(1, 1); // region
        expected.NextInclusive(1, 1); // mission
        expected.NextInclusive(1, 1); // race
        var firstDelay = 60 + expected.NextInclusive(0, 30);
        expected.NextInclusive(0, 99); // FOLLOW execution odds
        expected.NextInclusive(0, 99); // FOLLOW target-base odds
        expected.NextInclusive(1, 1);
        expected.NextInclusive(1, 1);
        expected.NextInclusive(1, 1);
        var secondDelay = WorldTrajectory.SpawnCountdown(9000, expected);

        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        Assert.Empty(campaign.Execute(new ScheduleMonthlyWorldMissions(0, 0)).Events);
        var first = campaign.Capture();
        Assert.Equal([firstDelay, secondDelay], first.World.Missions.Select(mission => mission.SpawnCountdown));
        Assert.Equal(["MISSION_SCOUT", "MISSION_SCOUT"], first.World.Missions.Select(mission => mission.RuleId));
        Assert.Equal(["REGION", "REGION"], first.World.Missions.Select(mission => mission.RegionId));
        Assert.Equal(["RACE_A", "RACE_A"], first.World.Missions.Select(mission => mission.Race));
        Assert.Equal(1, first.World.Strategy.MissionRuns.Single(pair => pair.Key == "RUNS").Value);
        Assert.DoesNotContain(first.World.Strategy.RegionMissions.Single(pair => pair.Key == "REGION").Value,
            pair => pair.Key == "MISSION_SCOUT");
        Assert.Equal(expected.State, first.RandomState);

        campaign = Reload(content, campaign, 17, "mission-scripts.sav");
        Assert.Empty(campaign.Execute(new ScheduleMonthlyWorldMissions(0, 0)).Events);
        var second = campaign.Capture();
        Assert.Equal(3, second.World.Missions.Count);
        Assert.Equal(1, second.World.Strategy.MissionRuns.Single(pair => pair.Key == "RUNS").Value);
        Assert.Equal(3, second.World.Missions.Select(mission => mission.Id).Distinct().Count());
    }

    [Fact]
    public void FailedOddsSetFalseLabelForLaterNegativeConditional()
    {
        var content = Load();
        var initial = CreateSnapshot(content, "Mission negative condition") with { MonthsPassed = 1, RandomState = 17 };
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        Assert.Empty(campaign.Execute(new ScheduleMonthlyWorldMissions(0, 0)).Events);
        Assert.Equal("MISSION_SCOUT", Assert.Single(campaign.Capture().World.Missions).RuleId);
        Assert.Equal(initial.MonthsPassed, campaign.Capture().MonthsPassed);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(6)]
    public void InvalidLabelsAndUnsupportedObjectivesBlockAtomically(int month)
    {
        var content = Load();
        var initial = CreateSnapshot(content, "Mission script guard") with { MonthsPassed = month, RandomState = 17 };
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        var before = campaign.Capture();
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new ScheduleMonthlyWorldMissions(0, 0)).Events));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Theory]
    [InlineData(7, 1)]
    [InlineData(8, 2)]
    public void MissingConditionsPassAndAvailableListIsCapturedBeforeRunUpdates(int month, int count)
    {
        var content = Load();
        var initial = CreateSnapshot(content, "Mission availability") with { MonthsPassed = month, RandomState = 17 };
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        Assert.Empty(campaign.Execute(new ScheduleMonthlyWorldMissions(0, 0)).Events);
        var snapshot = campaign.Capture();
        Assert.Equal(count, snapshot.World.Missions.Count);
        if (month == 8) Assert.Equal(2, snapshot.World.Strategy.MissionRuns.Single(pair => pair.Key == "SHARED").Value);
    }

    [Fact]
    public void ExhaustedMissionIdsBlockBeforeMutation()
    {
        var content = Load();
        var initial = CreateSnapshot(content, "Mission ID bound") with { RandomState = 17 };
        initial = initial.WithNextId("ALIEN_MISSIONS", int.MaxValue);
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        var before = campaign.Capture();
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new ScheduleMonthlyWorldMissions(0, 0)).Events));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void AFirstWaveDelayTheSavedTimerCannotHoldIsABoundNotInvalidInput()
    {
        // Branch audit X-M2: the reference's delay is unsigned; the port's saved timer is an int, so the script is refused as a bound.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], """
            alienMissions:
              - type: MISSION_LONG_DELAY
                objective: 0
                waves:
                  - {ufo: UFO_SCOUT, count: 1, trajectory: TRAJ_PATROL, timer: 4294967296}
            missionScripts:
              - type: LONG_DELAY
                firstMonth: 0
                missionWeights: {0: {MISSION_LONG_DELAY: 1}}
                regionWeights: {0: {REGION: 1}}
                raceWeights: {0: {RACE_A: 1}}
            """);
        var campaign = CampaignState.Restore(CreateSnapshot(content, "Long delay") with { MonthsPassed = 30, RandomState = 17 }, content,
            new SplitMix64RandomSource(17));
        var before = campaign.Capture();
        Assert.Equal("A mission script's first wave spawn timer exceeds the supported range of the saved timer.",
            Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new ScheduleMonthlyWorldMissions(0, 0)).Events)).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void NoEligibleScriptsDoNotConsumeMissionCapacityOrRandomness()
    {
        var content = Load();
        var initial = CreateSnapshot(content, "No mission scripts") with { MonthsPassed = 9, RandomState = 17 };
        initial = initial.WithNextId("ALIEN_MISSIONS", int.MaxValue);
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        Assert.Empty(campaign.Execute(new ScheduleMonthlyWorldMissions(0, 0)).Events);
        Assert.Equivalent(initial, campaign.Capture(), strict: true);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AScriptWhoseRegionOrMissionWeightsTotalZeroFailsWhereItChoosesAndDrawsNothingMore(bool zeroRegion)
    {
        // WeightedOptions::choose of an empty total returns "" without a draw; processCommand returns false at the empty
        // region and at the empty mission (GeoscapeState.cpp:4752-4790), before a race is asked for, so no mission and no run
        // are made and the tick goes on. The forecast refused such a script as a boundary (S15f).
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], $$$"""
            missionScripts:
              - type: ZERO_WEIGHTS
                firstMonth: 0
                varName: ZERO_RUN
                label: 1
                missionWeights: {0: {MISSION_SCOUT: {{{(zeroRegion ? 1 : 0)}}}}}
                regionWeights: {0: {REGION: {{{(zeroRegion ? 0 : 1)}}}}}
                raceWeights: {0: {RACE_A: 1}}
              - type: AFTER_FAILURE
                firstMonth: 0
                label: 2
                conditionals: [-1]
                executionOdds: 0
                missionWeights: {0: {MISSION_SCOUT: 1}}
                regionWeights: {0: {REGION: 1}}
                raceWeights: {0: {RACE_A: 1}}
            """);
        var initial = CreateSnapshot(content, "Zero weights") with { MonthsPassed = 30, RandomState = 17 };
        var expected = new SplitMix64RandomSource(17);
        expected.NextInclusive(0, 99); // execution odds
        expected.NextInclusive(0, 99); // target-base odds
        if (!zeroRegion) expected.NextInclusive(1, 1); // the region is chosen, the mission is not
        expected.NextInclusive(0, 99); // the later script's execution odds (0, so it fails there)
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));

        Assert.Empty(campaign.Execute(new ScheduleMonthlyWorldMissions(0, 0)).Events);

        var after = campaign.Capture();
        Assert.Empty(after.World.Missions);
        Assert.DoesNotContain(after.World.Strategy.MissionRuns, pair => pair.Key == "ZERO_RUN");
        Assert.Equal(expected.State, after.RandomState);
        Reload(content, campaign, 17, "mission-script-zero-weights.sav");
    }

    [Theory]
    [InlineData("base", 100)]
    [InlineData("strategy-region", 0)]
    [InlineData("both-branches", 50)]
    [InlineData("both-lists", 50)]
    public void AScriptThatFailsInEveryBranchCountsNeitherItsRaceNorItsRunNorItsMissionId(string shape, int baseOdds)
    {
        // The base branch of a mission list that totals zero prunes the base regions, draws one and fails the script at the
        // empty mission (GeoscapeState.cpp:4667-4689, :4772-4776); the ordinary branch fails at the empty list; neither
        // asks for a race or counts a run (:4787-4816). A race list the content cannot resolve and an exhausted run counter
        // therefore refuse nothing, and a later script runs on the world that stays. The shapes: the base branch alone, a
        // strategy-chosen region with a zero mission list, odds that take either branch with the mission list zero, and
        // with both lists zero.
        var regions = shape == "strategy-region" ? "" : $"regionWeights: {{0: {{REGION: {(shape == "both-lists" ? 0 : 1)}}}}}";
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], $$$"""
            missionScripts:
              - type: ZERO_WEIGHTS
                firstMonth: 0
                varName: ZERO_RUN
                label: 1
                targetBaseOdds: {{{baseOdds}}}
                missionWeights: {0: {MISSION_SCOUT: 0}}
                {{{regions}}}
                raceWeights: {0: {RACE_A: 0}}
              - type: AFTER_FAILURE
                firstMonth: 0
                label: 2
                conditionals: [-1]
                executionOdds: 0
                missionWeights: {0: {MISSION_SCOUT: 1}}
                regionWeights: {0: {REGION: 1}}
                raceWeights: {0: {RACE_A: 1}}
            """);
        var initial = CreateSnapshot(content, "Every branch fails") with { MonthsPassed = 30, RandomState = 17 };
        initial = initial with
        {
            World = initial.World with
            {
                Strategy = initial.World.Strategy with
                {
                    MissionRuns = [.. initial.World.Strategy.MissionRuns, new("ZERO_RUN", int.MaxValue)],
                },
            },
        };
        var expected = new SplitMix64RandomSource(17);
        expected.NextInclusive(0, 99); // execution odds
        var baseBranch = expected.NextInclusive(0, 99) < baseOdds; // target-base odds
        if (baseBranch) expected.NextInclusive(0, 0); // one base region, pruned to those with a mission table
        else if (shape == "strategy-region") expected.NextInclusive(1, 1);
        else if (shape == "both-branches") expected.NextInclusive(1, 1); // the region is chosen, the mission is not
        expected.NextInclusive(0, 99); // the later script's execution odds
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));

        Assert.Empty(campaign.Execute(new ScheduleMonthlyWorldMissions(0, 0)).Events);

        var after = campaign.Capture();
        Assert.Empty(after.World.Missions);
        Assert.Equal(int.MaxValue, after.World.Strategy.MissionRuns.Single(pair => pair.Key == "ZERO_RUN").Value);
        Assert.Equal(expected.State, after.RandomState);
        Reload(content, campaign, 17, "mission-script-every-branch-fails.sav");
    }
}
