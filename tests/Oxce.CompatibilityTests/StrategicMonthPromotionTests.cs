using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S11 (ADR 0058): the month's scripts and alien bases are checked where they run, on the shadow of the month's
/// tick or of a command, which refuses what they draw and changes nothing; a case that no draw reaches refuses nothing.
/// </summary>
public sealed class StrategicMonthPromotionTests
{
    private const string Boundary = "A mission script reaches a mission, region or race the content does not define or cannot start.";
    private const string NoBaseRegion = "Mission script cannot locate a valid player base region.";
    private const string Delay = "Mission script delay exceeds the supported range.";

    private static RuntimeContent Load(string rules) => StrategicReadinessTestContent.Load(["strategic-world.rul"], rules);

    private static string Script(string text, string missions = "{MISSION_SCOUT: 1}", string regions = "{REGION: 1}", string races = "{RACE_A: 1}") => $$$"""

          - type: PROMOTED
            missionWeights: {0: {{{missions}}}}
            regionWeights: {0: {{{regions}}}}
            raceWeights: {0: {{{races}}}}
            {{{text}}}
        """;

    private static string Mission(string id, string text, int objective = 0, string waves = "{ufo: UFO_SCOUT, count: 1, trajectory: TRAJ_PATROL, timer: 9000}") => $$$"""
        alienMissions:
          - type: {{{id}}}
            objective: {{{objective}}}
            raceWeights: {0: {RACE_A: 1}}
            waves: [{{{waves}}}]
            {{{text}}}
        """;

    private static (string Rules, string Reason) Case(string kind) => kind switch
    {
        "label" => ("missionScripts:" + Script("label: 7") + Script("label: 7").Replace("PROMOTED", "SECOND", StringComparison.Ordinal), "Mission scripts share label 7."),
        "startDelay" => ("missionScripts:" + Script("startDelay: -1"), Delay),
        "randomDelay" => ("missionScripts:" + Script("randomDelay: -1"), Delay),
        "baseRegion" => ("missionScripts:" + Script("targetBaseOdds: 100"), NoBaseRegion),
        "region" => ("missionScripts:\n  - {type: PROMOTED, raceWeights: {0: {RACE_A: 1}}}", Boundary),
        "table" => ("missionScripts:\n  - {type: PROMOTED, regionWeights: {0: {REGION: 1}}, raceWeights: {0: {RACE_A: 1}}}",
            "Mission script strategy has no table for its selected region."),
        "remap" => ("regions: [{type: GONE_ON, areas: [[90, 180, -20, 20]], missionRegion: MISSING}]\n" + Mission("ODD", OperationBase) + "\nmissionScripts:" +
            Script("", missions: "{ODD: 1}", regions: "{GONE_ON: 1}"), Boundary),
        // The rules cannot name a mission that they do not define; a saved strategy can.
        "mission" => ("missionScripts:\n  - {type: PROMOTED, regionWeights: {0: {REGION: 1}}, raceWeights: {0: {RACE_A: 1}}}", Boundary),
        "race" => ("missionScripts:" + Script("", races: "{MISSING: 1}"), Boundary),
        "noRace" => ("missionScripts:" + Script("", races: "{RACE_A: 0}"), Boundary),
        "operationBase" => (Mission("ODD", "operationType: 2\n    operationSpawnZone: 1\n    operationBaseType: MISSING") + "\nmissionScripts:" +
            Script("", missions: "{ODD: 1}"), "Mission operation references an unavailable alien base deployment."),
        "siteRegion" => ("missionScripts:" + Script("", missions: "{MISSION_SITE: 1}", regions: "{MISSING: 1}"), "Site mission script references an unavailable region."),
        "siteBaseRegion" => ("missionScripts:" + Script("targetBaseOdds: 100", missions: "{MISSION_SITE: 1}"), "Site mission script cannot locate a player base region."),
        "siteWaves" => (Mission("ODD", "spawnZone: 1", 3, "") +
            "\nmissionScripts:" + Script("", missions: "{ODD: 1}"), Boundary),
        "siteZone" => (Mission("ODD", "spawnZone: -1", 3) + "\nmissionScripts:" + Script("", missions: "{ODD: 1}"), "Cannot spawn mission site, invalid spawn zone."),
        "arc" => ("arcScripts: [{type: PROMOTED, sequentialArcs: [MISSING]}]", "Required arc research 'MISSING' does not exist."),
        "diary" => ("research: [{name: FREE_ARC, cost: 0, dependencies: [UNLOCK]}]\narcScripts: [{type: PROMOTED, sequentialArcs: [UNLOCK]}]", "Research diary exceeds its supported population or identity range."),
        "eventWeights" => ("events: [{name: ONE, timer: 60}, {name: TWO, timer: 60}]\neventScripts: [{type: PROMOTED, eventWeights: {0: {ONE: 2147483647, TWO: 1}}}]", ""),
        "eventRandom" => ("events: [{name: ONE, timer: 60}, {name: TWO, timer: 60}]\neventScripts: [{type: PROMOTED, oneTimeRandomEvents: {ONE: 2147483647, TWO: 1}}]", "Strategic script weights exceed the supported range."),
        "event" => ("events: [{name: LATE, timerRandom: -1}]\neventScripts: [{type: PROMOTED, oneTimeSequentialEvents: [LATE]}]", ""),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>An operation that makes its base, for which the mission's start reads the region.</summary>
    private const string OperationBase = "operationType: 2\n    operationSpawnZone: 1\n    operationBaseType: ALIEN_BASE_DEPLOY";

    [Fact]
    public void AMissionWhoseRegionLeadsToAnUndefinedOneBeginsInterruptedWhereItsStartReadsNoRegion()
    {
        // AlienMission::setRegion takes the name unchecked; the mission waits, and a load before its first wave interrupts it.
        var content = Load("regions: [{type: GONE_ON, areas: [[90, 180, -20, 20]], missionRegion: MISSING}]\nmissionScripts:" + Script("", regions: "{GONE_ON: 1}"));
        var campaign = CampaignState.Restore(Snapshot(content, ""), content, new SplitMix64RandomSource(17));
        Assert.Empty(campaign.Execute(new ScheduleWorldScripts()).Events.OfType<CampaignActionBlocked>());
        var mission = Assert.Single(campaign.Capture().World.Missions);
        Assert.Equal((true, content.RuntimeRules.Regions.Rules[0].Id), (mission.Interrupted, mission.RegionId));
        // In the month's own tick its half hour comes after the scripts and ends an interrupted mission.
        campaign = CampaignState.Restore(Snapshot(content, ""), content, new SplitMix64RandomSource(17));
        AssertTimePromoted(campaign);
        Assert.Empty(campaign.Capture().World.Missions);
        Assert.Equal(mission.Id + 1, campaign.Capture().NextIds["ALIEN_MISSIONS"]);
    }

    private static CampaignSnapshot Snapshot(RuntimeContent content, string kind, int month = 0)
    {
        var snapshot = CreateSnapshot(content, "Month promotion") with { MonthsPassed = month, RandomState = 17, Time = new(1, 31, 1, 1999, 23, 59, 55) };
        return kind switch
        {
            "baseRegion" or "siteBaseRegion" => snapshot with { Bases = [snapshot.Bases[0] with { Longitude = 3, Latitude = 1.4 }, .. snapshot.Bases.Skip(1)] },
            "region" => snapshot with { World = snapshot.World with { Strategy = new() { RegionChances = [new("GONE", 1)], RegionMissions = [new("GONE", [new("MISSION_SCOUT", 1)])] } } },
            "table" => snapshot with { World = snapshot.World with { Strategy = new() { RegionChances = [new("REGION", 1)], RegionMissions = [] } } },
            "mission" => Strategy(snapshot, new KeyValuePair<string, ulong>("MISSING", 1)),
            "diary" => snapshot with { ResearchDiarySequence = ulong.MaxValue },
            _ => snapshot,
        };
    }

    private static CampaignSnapshot Strategy(CampaignSnapshot snapshot, params KeyValuePair<string, ulong>[] missions) => snapshot with
    { World = snapshot.World with { Strategy = new() { RegionChances = [new("REGION", 1)], RegionMissions = [new("REGION", missions)] } } };

    [Theory]
    [InlineData("label")]
    [InlineData("startDelay")]
    [InlineData("randomDelay")]
    [InlineData("baseRegion")]
    [InlineData("region")]
    [InlineData("table")]
    [InlineData("remap")]
    [InlineData("mission")]
    [InlineData("race")]
    [InlineData("noRace")]
    [InlineData("operationBase")]
    [InlineData("siteRegion")]
    [InlineData("siteBaseRegion")]
    [InlineData("siteWaves")]
    [InlineData("siteZone")]
    [InlineData("arc")]
    [InlineData("diary")]
    [InlineData("eventWeights")]
    [InlineData("eventRandom")]
    [InlineData("event")]
    public void WhatAScriptCannotRunRefusesTheMonthAndTheCommandAndTheCampaignGoesOn(string kind)
    {
        var (rules, reason) = Case(kind);
        var content = Load(rules);
        var snapshot = Snapshot(content, kind);
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        var before = campaign.Capture();
        var blocked = Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new ScheduleWorldScripts()).Events)).Reason;
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(before.RandomState, campaign.Random.State);
        if (reason.Length != 0) Assert.Equal(reason, blocked);
        AssertTimeRefused(campaign, blocked);
        // The start of the first month runs the same scripts, and stays pending.
        campaign = CampaignState.Restore(snapshot with { MonthsPassed = -1 }, content, new SplitMix64RandomSource(17));
        before = campaign.Capture();
        for (var attempt = 0; attempt < 2; attempt++)
            Assert.Equal(blocked, Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new EnterCampaignWorld()).Events)).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Null(campaign.QueryFault());
    }

    [Theory]
    [InlineData("mission")]
    [InlineData("race")]
    [InlineData("delay")]
    [InlineData("region")]
    [InlineData("event")]
    public void AMonthIsRefusedOnlyWhenItsOwnDrawsReachTheCase(string kind)
    {
        var (rules, reason) = kind switch
        {
            "mission" => (Case("mission").Rules, Boundary),
            "race" => ("missionScripts:" + Script("", races: "{RACE_A: 1, MISSING: 1}"), Boundary),
            "delay" => ("missionScripts:" + Script("startDelay: 2147483647\n    randomDelay: 1"), Delay),
            "region" => ("regions: [{type: GONE_ON, areas: [[90, 180, -20, 20]], missionRegion: MISSING}]\n" + Mission("ODD", OperationBase) + "\nmissionScripts:" +
                Script("", missions: "{ODD: 1}", regions: "{REGION: 1, GONE_ON: 1}"), Boundary),
            _ => ("events: [{name: FINE, timer: 60}]\neventScripts: [{type: PROMOTED, oneTimeRandomEvents: {FINE: 1, MISSING: 1}}]",
                "Required event 'MISSING' does not exist."),
        };
        var content = Load(rules);
        var snapshot = Snapshot(content, "");
        if (kind == "mission") snapshot = Strategy(snapshot, new("MISSION_SCOUT", 1), new("MISSING", 1));
        AssertTimeRefusedByItsDraws(content, snapshot, reason, after => kind == "event" ?
            after.World.GeneratedEvents.ContainsKey("FINE") : Assert.Single(after.World.Missions).RuleId == (kind == "region" ? "ODD" : "MISSION_SCOUT"));
    }

    [Fact]
    public void AStrategyWithoutAWeightedRegionFailsTheScriptAndTheMonthGoesOn()
    {
        // AlienStrategy::chooseRandomRegion asserts after the refresh; a build without asserts returns no region, by which
        // processCommand fails the script. The second script runs only where the first one failed.
        const string second = "\n  - {type: SECOND, startDelay: 30, conditionals: [-1], missionWeights: {0: {MISSION_SCOUT: 1}}, regionWeights: {0: {REGION: 1}}, raceWeights: {0: {RACE_A: 1}}}";
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], "regions: [{type: REGION, regionWeight: 0}]\nmissionScripts:\n  - {type: PROMOTED, label: 1, raceWeights: {0: {RACE_A: 1}}}" + second,
            extraRulesAfterOverlays: true);
        var snapshot = Snapshot(content, "");
        snapshot = snapshot with { World = snapshot.World with { Strategy = new() } };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        Assert.Empty(campaign.Execute(new ScheduleMonthlyWorldMissions(0, 0)).Events);
        Assert.Equal(("MISSION_SCOUT", "REGION", 30), Assert.Single(campaign.Capture().World.Missions) is var mission ? (mission.RuleId, mission.RegionId, mission.SpawnCountdown) : default);
        campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        AssertTimePromoted(campaign);
        Assert.Single(campaign.Capture().World.Missions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASiteMissionThatTheListingDoesNotHoldRunsWhereItHasAPlace(bool taken)
    {
        // The unsigned generation reads month 0 and the signed listing 2^31. processCommand tries the generated mission first, and
        // reads the list past its end only after it found no area.
        var site = Mission("GENERATED", "spawnZone: 1", 3).TrimEnd() + "\n" +
            Mission("LISTED", "spawnZone: 1", 3).Replace("alienMissions:\n", "", StringComparison.Ordinal).TrimEnd();
        var content = Load(site + "\nmissionScripts:" +
            Script("startDelay: 30").Replace("{0: {MISSION_SCOUT: 1}}", "{0: {GENERATED: 1}, 2147483648: {LISTED: 1}}", StringComparison.Ordinal));
        var snapshot = Snapshot(content, "");
        if (taken) snapshot = snapshot with { World = snapshot.World with { Missions = [new(7, "GENERATED", "REGION", "RACE_A", 0, 0, 900_000, 0, 0)] } };
        var campaign = CampaignState.Restore(snapshot.WithNextId("ALIEN_MISSIONS", 8), content, new SplitMix64RandomSource(17));
        var blocked = campaign.Execute(new ScheduleMonthlyWorldMissions(0, 0)).Events.OfType<CampaignActionBlocked>().SingleOrDefault()?.Reason;
        Assert.Equal(taken ? "Site script generated a mission outside its candidate list that has no valid area." : null, blocked);
        var mission = Assert.Single(campaign.Capture().World.Missions);
        Assert.Equal(("GENERATED", "REGION", taken ? 7 : 8), (mission.RuleId, mission.RegionId, mission.Id));
    }

    [Fact]
    public void AMonthPastTheMissionsPopulationIsRefusedWhereAMissionIsMade()
    {
        var content = Load("missionScripts:" + Script("startDelay: 30"));
        var snapshot = Snapshot(content, "");
        snapshot = snapshot with
        {
            World = snapshot.World with
            { Missions = [.. Enumerable.Range(1, 100_000).Select(static id => new AlienMissionSnapshot(id, "MISSION_SCOUT", "REGION", "RACE_A", 0, 0, 900_000, 0, -1))] },
        };
        var campaign = CampaignState.Restore(snapshot.WithNextId("ALIEN_MISSIONS", 200_000), content, new SplitMix64RandomSource(17));
        Assert.Equal("Alien mission IDs or population exceed the supported limit.",
            Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new ScheduleMonthlyWorldMissions(0, 0)).Events)).Reason);
    }

    [Fact]
    public void ACommandThatIsRefusedLeavesTheOpenQuotesAndAnEntryThatRunsEndsThem()
    {
        var content = Load("missionScripts:" + Script("", races: "{RACE_A: 1, MISSING: 1}"));
        var outcomes = new HashSet<bool>();
        for (ulong seed = 1; seed <= 16; seed++)
        {
            var snapshot = Snapshot(content, "", -1) with { RandomState = seed };
            var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(seed));
            var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(new PrepareLogisticsQuote(snapshot.Bases[0].Id, LogisticsOperation.Sell)).Events)).Quote;
            var refused = campaign.Execute(new EnterCampaignWorld()).Events.OfType<CampaignActionBlocked>().Any();
            outcomes.Add(refused);
            var sold = campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(quote.Rows.Single(static row => row.RuleId == "SUPPLY").Id, 1)])).Events;
            Assert.Equal(refused, !sold.OfType<CampaignActionBlocked>().Any());
        }
        Assert.Equal(2, outcomes.Count);
    }

    [Fact]
    public void AnArcWithoutABaseRefusesTheCommand()
    {
        var content = Load("arcScripts: [{type: PROMOTED, sequentialArcs: [UNLOCK]}]");
        var campaign = CampaignState.Restore(Snapshot(content, "") with { Bases = [] }, content, new SplitMix64RandomSource(17));
        Assert.Equal("Arc research requires a headquarters base.",
            Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new ScheduleMonthlyWorldArcs(0, 0)).Events)).Reason);
        Assert.Null(campaign.QueryFault());
    }

    private const string TaggedEvent = """

        research:
          - name: RES_WIN
            cost: 1
          - name: RES_LOSE
            cost: 1
        events: [{name: E_WIN, timer: 60, adhocMissionScriptTags: [tagged]}, {name: E_LOSE, timer: 60}]
        adhocScripts:
          - type: EVENT_SCRIPT
            adhocMissionScriptTags: [tagged]
            startDelay: 30
            missionWeights: {0: {MISSION_SCOUT: 1}}
            regionWeights: {0: {REGION: 1}}
            raceWeights: {0: {RACE_A: 1000, MISSING: 1}}

        """;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADebriefingsEventIsProvedForEveryDrawBeforeTheDebriefingChangesAnything(bool missing)
    {
        // The event runs on the campaign itself, after the debriefing's changes, and may draw another race than the trial did.
        var rules = missing ? TaggedEvent : TaggedEvent.Replace(", MISSING: 1", "", StringComparison.Ordinal);
        var arena = BattleDebriefingFinishTests.OutcomeArena(rules);
        var before = arena.Campaign.Capture();
        var refusal = BattleDebriefing.Refusal(arena.Campaign, arena.Battle);
        Assert.Equal(missing ? "The event E_WIN that the mission may spawn cannot be run: " + Boundary : null, refusal?.Text);
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
        // A tick's payload runs on a shadow and is asked only for what it draws, as is the trial of an event without the proof.
        Assert.True(arena.Campaign.CreateShadow(withoutBattle: true).SpawnInstantEvent("E_WIN", []));
    }

    [Fact]
    public void ATicksPayloadIsRefusedOnlyForTheRaceThatItDraws()
    {
        var content = Load("""
            events: [{name: TAGGED, timer: 60, adhocMissionScriptTags: [tagged]}]
            adhocScripts:
              - type: EVENT_SCRIPT
                adhocMissionScriptTags: [tagged]
                startDelay: 60
                missionWeights: {0: {MISSION_SCOUT: 1}}
                regionWeights: {0: {REGION: 1}}
                raceWeights: {0: {RACE_A: 1, MISSING: 1}}
            """);
        var snapshot = CreateSnapshot(content, "Tagged payload") with { Time = new(1, 1, 1, 1999, 1, 29, 55) };
        snapshot = snapshot with { World = snapshot.World with { Events = [new("TAGGED", 0)] } };
        AssertTimeRefusedByItsDraws(content, snapshot, Boundary, static after => Assert.Single(after.World.Missions).RuleId == "MISSION_SCOUT");
    }
}
