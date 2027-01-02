using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Xunit;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// ADR 0058, "The debriefing keeps its proof of an event's ad hoc missions": the event runs on the campaign itself after the debriefing
/// changed it, so each case that a script could draw refuses the debriefing before. The scripts of these cases run one time in a hundred,
/// and not in the trial of the event, so only the proof can find them.
/// </summary>
public sealed class StrategicEventProofTests
{
    private const string Boundary = "A mission script reaches a mission, region or race the content does not define or cannot start.";
    private const string Work = "Mission script base targeting exceeds the supported work limit.";
    private const string Numbers = "Alien mission IDs or population exceed the supported limit.";
    private const string History = "Site mission location history exceeds the supported limit.";
    private const string NoSiteMissions = "Site mission script has no valid mission distribution.";
    private const string RegionsDiverge = "Site mission script region listing and selection timelines disagree.";

    private const string Scout = "0: {MISSION_SCOUT: 1}";
    private const string Site = "0: {PROOF_SITE: 1}";
    private const string Create = "0: {PROOF_CREATE: 1}";

    /// <summary>One tagged script; an empty list leaves its weights out.</summary>
    private static string Script(string text = "", string missions = Scout, string regions = "0: {REGION: 1}", string races = "0: {RACE_A: 1}", int odds = 1, int index = 0) =>
        $"  - type: PROOF_{index}\n    adhocMissionScriptTags: [tagged]\n    executionOdds: {odds}\n" +
        string.Concat(new[] { ("missionWeights", missions), ("regionWeights", regions), ("raceWeights", races) }
            .Where(static list => list.Item2.Length != 0).Select(static list => $"    {list.Item1}: {{{list.Item2}}}\n")) +
        string.Concat(text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => $"    {line}\n"));

    private static string Scripts(int count, string text = "", string missions = Scout, string regions = "0: {REGION: 1}", int odds = 1) =>
        string.Concat(Enumerable.Range(0, count).Select(index => Script(text, missions, regions, odds: odds, index: index)));

    private static string Rules(string scripts) => """

        research:
          - name: RES_WIN
            cost: 1
          - name: RES_LOSE
            cost: 1
        events: [{name: E_WIN, timer: 60, adhocMissionScriptTags: [tagged]}, {name: E_LOSE, timer: 60}]
        regions:
          - type: PROOF_FAR
            areas: [[90, 180, -20, 20]]
            regionWeight: 0
            missionZones: [[], [[100, 100, 2, 2, 10]]]
          - type: PROOF_GONE_ON
            areas: [[90, 180, -20, 20]]
            regionWeight: 0
            missionRegion: MISSING
        alienMissions:
          - &site {type: PROOF_SITE, objective: 3, spawnZone: 1, siteType: SITE_DEPLOY_B, raceWeights: {0: {RACE_A: 1}}, waves: [{ufo: SITE_DEPLOY_B, count: 1, trajectory: TRAJ_SITE, timer: 3000, objective: true}]}
          - {<<: *site, type: PROOF_SITE_TWO}
          - {<<: *site, type: PROOF_SITE_ZONE, spawnZone: -1}
          - {type: PROOF_SITE_WAVES, objective: 3, spawnZone: 1, raceWeights: {0: {RACE_A: 1}}}
          - {type: PROOF_TIMER, raceWeights: {0: {RACE_A: 1}}, waves: [{ufo: UFO_SCOUT, count: 1, trajectory: TRAJ_PATROL, timer: 4294967296}]}
          - &create {type: PROOF_CREATE, points: 13, operationType: 2, operationSpawnZone: 1, operationBaseType: PROOF_BASE, raceWeights: {0: {RACE_A: 1}}, waves: [{ufo: UFO_SCOUT, count: 1, trajectory: TRAJ_PATROL, timer: 3000}]}
          - {<<: *create, type: PROOF_NO_BASE, operationBaseType: MISSING}
          - {<<: *create, type: PROOF_JOIN, operationType: 4}
        adhocScripts:

        """ + scripts;

    private static string Deployment(string marker = "PROOF_MARKER", int huntTimer = 90) =>
        $"  - type: PROOF_BASE\n    alienBase: true\n    markerName: {marker}\n    huntMissionMaxFrequency: {huntTimer}\n  - {{type: PROOF_TWIN, alienBase: true, markerName: {marker}}}\n";

    private sealed record Case(string Scripts, string Reason, Func<CampaignSnapshot, CampaignSnapshot>? Adjust = null, string Marker = "PROOF_MARKER", int HuntTimer = 90,
        bool Drawn = false);

    private static Func<CampaignSnapshot, CampaignSnapshot> World(Func<WorldSnapshot, WorldSnapshot> adjust) =>
        snapshot => snapshot with { World = adjust(snapshot.World) };

    private static Func<CampaignSnapshot, CampaignSnapshot> Strategy(Func<AlienStrategySnapshot, AlienStrategySnapshot> adjust) =>
        World(world => world with { Strategy = adjust(world.Strategy) });

    private static Func<CampaignSnapshot, CampaignSnapshot> FarBase => static snapshot =>
        snapshot with { Bases = [.. snapshot.Bases, snapshot.Bases[0] with { Id = 90, Name = "Far", Longitude = 3, Latitude = 1.4, Crafts = [], Soldiers = [], Transfers = [] }] };

    private static Func<CampaignSnapshot, CampaignSnapshot> Table(params KeyValuePair<string, ulong>[] missions) => Strategy(strategy => strategy with
    { RegionChances = [new("REGION", 1)], RegionMissions = missions.Length == 0 ? [] : [new("REGION", missions)] });

    private static Case Of(string kind) => kind switch
    {
        // A script that never runs counts too. The label is the one case that the run refuses as well, whatever it draws.
        "scripts" => new(Scripts(4097, odds: 0), "Mission scripts exceed the supported work limit."),
        "label" => new(Scripts(2, "label: 7"), "Mission scripts share label 7.", Drawn: true),
        "delay" => new(Script("startDelay: 2147483647\nrandomDelay: 1"), "Mission script delay exceeds the supported range."),
        "runs" => new(Scripts(2, "varName: PROOF_RUNS"), "Mission script run counter is exhausted.",
            Strategy(static strategy => strategy with { MissionRuns = [new("PROOF_RUNS", int.MaxValue - 1)] })),
        "race" => new(Script(races: "0: {RACE_A: 1, MISSING: 1}"), Boundary),
        "condition" => new(Script("conditionals: [-2147483648]"), "Mission script condition is outside the supported range.", Drawn: true),
        "month" => new(Script(missions: "5: {MISSION_SCOUT: 1}"), "Strategic script timeline has no entry for the requested month."),
        "missionWeights" => new(Script(missions: "0: {MISSION_SCOUT: 4294967296, MISSION_RETALIATION: 1}"), "Strategic script weights exceed the supported range."),
        "raceWeights" => new(Script(races: "0: {RACE_A: 4294967296}"), "Strategic script weights exceed the supported range."),
        "sharedBase" => new(Script(missions: "0: {PROOF_JOIN: 1}"), Boundary,
            World(static world => world with { AlienBases = [new(1, "PROOF_BASE", "RACE_A", 1, 0.5), new(1, "PROOF_TWIN", "RACE_A", 1, 0.4)] })),
        "fallback" => new(Script(regions: "0: {REGION: 1, PROOF_GONE_ON: 1}"), Boundary),
        "timer" => new(Script(missions: "0: {PROOF_TIMER: 1}"), "A mission script's first wave spawn timer exceeds the supported range of the saved timer."),

        "strategyRegion" => new(Script(missions: "", regions: ""), "Mission script strategy references an unavailable region.",
            Strategy(static strategy => strategy with { RegionChances = [new("GONE", 1)], RegionMissions = [] })),
        "strategyTable" => new(Script(missions: ""), "Mission script strategy has no table for its selected region.", Table()),
        "strategyMission" => new(Script(missions: ""), Boundary, Table(new("MISSION_SCOUT", 1), new("MISSING", 1))),
        "strategyExhausted" => new(Scripts(2, missions: ""), "Earlier mission scripts can exhaust a required strategy region table.", Table(new KeyValuePair<string, ulong>("MISSION_SCOUT", 1))),

        "targetRegion" => new(Script("targetBaseOdds: 50"), "Mission script cannot locate a valid player base region.", FarBase),
        // For each script one step for each mission under way and for each script: 100,000,000 and no more with 1,000 of them (below).
        "targetWork" => new(Scripts(1_010, "targetBaseOdds: 50"), Work, ManyMissions),

        "siteHistory" => new(Script("varName: PROOF_CITY\navoidRepeats: 2", Site), History, Strategy(static strategy => strategy with
        { MissionLocations = [new("PROOF_CITY", [.. Enumerable.Repeat(new AlienStrategyState.MissionLocation("REGION", 0), 100_000)])] })),
        "siteHistoryKeys" => new(Script("varName: PROOF_CITY\navoidRepeats: 2", Site), History, Strategy(static strategy => strategy with
        { MissionLocations = [.. Enumerable.Range(0, 100_000).Select(static index => new KeyValuePair<string, IReadOnlyList<AlienStrategyState.MissionLocation>>($"KEY_{index}", []))] })),
        "siteListing" => new(Script(missions: Site, regions: "0: {REGION: 1}, 2147483648: {REGION: 1, PROOF_FAR: 1}"), RegionsDiverge),
        "siteRegion" => new(Script(missions: Site, regions: "0: {REGION: 1, PROOF_GONE_ON: 1}"), "Site mission script references an unavailable region."),
        "siteMissions" => new(Script(missions: "0: {PROOF_SITE: 1}, 2147483648: {PROOF_SITE_TWO: 1}"), "Site script generated mission is outside its candidate list."),
        "siteMissing" => new(Script(missions: "0: {PROOF_SITE: 0}, 2147483648: {PROOF_SITE: 1}"), NoSiteMissions),
        "siteTarget" => new(Script("targetBaseOdds: 50", Site), "Site mission script cannot locate a player base region.", FarBase),
        "siteWaves" => new(Script(missions: "0: {PROOF_SITE: 1, PROOF_SITE_WAVES: 1}"), Boundary),
        "siteZone" => new(Script(missions: "0: {PROOF_SITE: 1, PROOF_SITE_ZONE: 1}"), "Cannot spawn mission site, invalid spawn zone."),

        "window" => new(Scripts(2), Numbers, World(static world => world with { Missions = [.. world.Missions, Mission(51)] })),
        "windowBase" => new(Script(missions: Create), Numbers, World(static world => world with
        { AlienBases = [new(51, "PROOF_BASE", "RACE_A", 1, 0.5)] }), "ALIEN_MISSIONS"),
        "windowSite" => new(Script(missions: Create), Numbers, World(static world => world with
        { MissionSites = [new(51, "PROOF_CREATE", "PROOF_BASE", "RACE_A", 1, 0.5, 36000)] }), "ALIEN_MISSIONS"),
        "windowCraft" => new(Script(missions: Create), Numbers, static snapshot => snapshot with
        {
            Bases = [snapshot.Bases[0] with
            {
                Crafts = [.. snapshot.Bases[0].Crafts, snapshot.Bases[0].Crafts.First(static craft => craft.RuleId == "INTERCEPTOR") with { RuleId = "ALIEN_MISSIONS", Id = 51, PreservationKey = "" }],
            }, .. snapshot.Bases.Skip(1)],
        }, "ALIEN_MISSIONS"),

        "baseDeployment" => new(Script(missions: "0: {PROOF_CREATE: 1, PROOF_NO_BASE: 1}"), "Mission operation references an unavailable alien base deployment."),
        "baseNumber" => new(Script(missions: Create), "Mission operation base IDs are exhausted or collide.",
            World(static world => world with { AlienBases = [new(1, "PROOF_BASE", "RACE_A", 1, 0.5)] })),
        "baseBirths" => new(Scripts(2, missions: Create), "Mission operation base birth sequence is exhausted.",
            World(static world => world with { AlienBaseBirthSequence = ulong.MaxValue - 1 })),
        "baseHuntTimer" => new(Script(missions: Create), "Mission operation base hunting timer cannot be negative.", HuntTimer: -1),
        "baseMarker" => new(Script(missions: Create), "Mission operation base marker is another kind of target's type name.", Marker: "STR_UFO"),
        "basePopulation" => new(Script(missions: Create), "Mission operation base population exceeds the supported limit.",
            World(static world => world with { AlienBases = [.. Enumerable.Range(1_000, 100_000).Select(static id => new AlienBaseSnapshot(id, "PROOF_BASE", "RACE_A", 1, 0.5))] })),
        "baseActivity" => new(Scripts(2, missions: Create), "Mission operation base activity exceeds the supported range.", static snapshot => snapshot with
        { Regions = [.. snapshot.Regions.Select(static region => region.RuleId == "REGION" ? region with { ActivityAlien = [int.MaxValue - 13] } : region)] }),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static Func<CampaignSnapshot, CampaignSnapshot> ManyMissions => World(static world => world with
    { Missions = [.. world.Missions, .. Enumerable.Range(10_000, 98_000).Select(static id => Mission(id))] });

    private static AlienMissionSnapshot Mission(int id) => new(id, "MISSION_SCOUT", "REGION", "RACE_A", 0, 0, 900_000, 0, -1);

    /// <summary>The next numbers of the missions' counter are 50 and 51, past the battle's own mission.</summary>
    private static CampaignSnapshot Counted(CampaignSnapshot snapshot) => snapshot.WithNextId("ALIEN_MISSIONS", 50);

    [Theory]
    [InlineData("scripts")]
    [InlineData("label")]
    [InlineData("delay")]
    [InlineData("runs")]
    [InlineData("race")]
    [InlineData("condition")]
    [InlineData("month")]
    [InlineData("missionWeights")]
    [InlineData("raceWeights")]
    [InlineData("sharedBase")]
    [InlineData("fallback")]
    [InlineData("timer")]
    [InlineData("strategyRegion")]
    [InlineData("strategyTable")]
    [InlineData("strategyMission")]
    [InlineData("strategyExhausted")]
    [InlineData("targetRegion")]
    [InlineData("targetWork")]
    [InlineData("siteHistory")]
    [InlineData("siteHistoryKeys")]
    [InlineData("siteListing")]
    [InlineData("siteRegion")]
    [InlineData("siteMissions")]
    [InlineData("siteMissing")]
    [InlineData("siteTarget")]
    [InlineData("siteWaves")]
    [InlineData("siteZone")]
    [InlineData("window")]
    [InlineData("windowBase")]
    [InlineData("windowSite")]
    [InlineData("windowCraft")]
    [InlineData("baseDeployment")]
    [InlineData("baseNumber")]
    [InlineData("baseBirths")]
    [InlineData("baseHuntTimer")]
    [InlineData("baseMarker")]
    [InlineData("basePopulation")]
    [InlineData("baseActivity")]
    public void WhatAnEventsScriptCouldDrawRefusesTheDebriefing(string kind)
    {
        var proof = Of(kind);
        var arena = BattleDebriefingFinishTests.OutcomeArena(Rules(proof.Scripts), Deployment(proof.Marker, proof.HuntTimer), snapshot => (proof.Adjust ?? (static same => same))(Counted(snapshot)),
            kind == "windowCraft" ? static rules => Replaced(rules, "crafts:\n", "crafts:\n  - type: ALIEN_MISSIONS\n") : null);
        var before = arena.Campaign.Capture();
        Assert.Equal($"The event E_WIN that the mission may spawn cannot be run: {proof.Reason}", BattleDebriefing.Refusal(arena.Campaign, arena.Battle)?.Text);
        Assert.Equal(before.RandomState, arena.Campaign.Capture().RandomState);
        // The same event without the proof meets nothing that it cannot run.
        if (!proof.Drawn) Assert.True(arena.Campaign.CreateShadow(withoutBattle: true).SpawnInstantEvent("E_WIN", []));
    }

    [Fact]
    public void AStrategyWithoutAWeightedRegionRefusesTheEventThatTheMonthWouldPlay()
    {
        // StrategicMonthPromotionTests has the same script in the month, where it only fails.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"],
            Replaced(Rules(Script(missions: "", regions: "")), "regions:\n", "regions:\n  - {type: REGION, regionWeight: 0}\n"), extraRulesAfterOverlays: true);
        var snapshot = CreateSnapshot(content, "Empty strategy");
        var campaign = CampaignState.Restore(snapshot with { World = snapshot.World with { Strategy = new() } }, content, new SplitMix64RandomSource(17));
        Assert.Equal("Mission script strategy cannot refresh an empty region distribution.", campaign.InstantEventReason("E_WIN"));
        Assert.True(campaign.CreateShadow().SpawnInstantEvent("E_WIN", []));
    }

    [Fact]
    public void AProofOfNearlyAHundredMillionStepsIsTaken()
    {
        // The bound is the game's own literal (ADR 0058): "targetWork" above passes it by ten scripts more.
        var arena = BattleDebriefingFinishTests.OutcomeArena(Rules(Scripts(1_000, "targetBaseOdds: 50")), Deployment(), static snapshot => ManyMissions(Counted(snapshot)));
        Assert.Null(BattleDebriefing.Refusal(arena.Campaign, arena.Battle));
    }

    [Theory]
    [InlineData(62, false)]
    [InlineData(63, true)]
    public void TheProofOfNewBasesEndsAtAHundredMillionSteps(int scripts, bool refused)
    {
        // For each script a hundred tries on the globe, which scan its 8,004 points twice: 1,601,000 steps and some.
        var squares = string.Concat(Enumerable.Range(0, 2_000).Select(static index => (Longitude: 200 + index % 100, Latitude: 30 + index / 100))
            .Select(static at => $"    - [0, {at.Longitude}, {at.Latitude}, {at.Longitude + 1}, {at.Latitude}, {at.Longitude + 1}, {at.Latitude + 1}, {at.Longitude}, {at.Latitude + 1}]\n"));
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], Rules(Scripts(scripts, missions: Create)) + "alienDeployments:\n" + Deployment() +
            "globe:\n  polygons:\n    - [0, -15, -15, 15, -15, 15, 15, -15, 15]\n" + squares, extraRulesAfterOverlays: true);
        Assert.Equal(2_001, content.RuntimeRules.Campaign.Globe.Polygons.Count);
        var campaign = CampaignState.Restore(Counted(CreateSnapshot(content, "Large globe")), content, new SplitMix64RandomSource(17));
        Assert.Equal(refused ? "Mission operation base creation exceeds the supported work limit." : null, campaign.InstantEventReason("E_WIN"));
    }

    [Fact]
    public void AnEventWhoseScriptsCanAllRunRefusesNothing()
    {
        // The control of the cases above: the same rules, each kind of script with choices that can run.
        var arena = BattleDebriefingFinishTests.OutcomeArena(Rules(Script("label: 7\nstartDelay: 30\nvarName: PROOF_RUNS") + Script(missions: "", regions: "", index: 1) +
            Script("targetBaseOdds: 50", index: 2) + Script("varName: PROOF_CITY\navoidRepeats: 2\ntargetBaseOdds: 50", Site, index: 3) + Script(missions: Create, index: 4)), Deployment(), Counted);
        var before = arena.Campaign.Capture();
        Assert.Null(BattleDebriefing.Refusal(arena.Campaign, arena.Battle));
        // The event and its scripts, which made missions, ran on a shadow that is gone: the campaign is as it was, with its stream.
        AssertSameState(before, arena.Campaign.Capture());
    }

    [Theory]
    [InlineData("regionList: [REGION, MISSING]", true)]
    [InlineData("regionList: [REGION, \"\"], city: true", true)]
    [InlineData("regionList: [REGION, \"\"]", false)]
    [InlineData("randomItemList: [SUPPLY, MISSING]", true)]
    [InlineData("randomMultiItemList: [{SUPPLY: 1}, {MISSING: 1}]", true)]
    [InlineData("randomMultiSoldierList: [{RECRUIT: 1}, {MISSING: 1}]", true)]
    [InlineData("randomMultiSoldierList: [{RECRUIT: 1}, {RECRUIT: 10001}]", true)]
    [InlineData("weightedItemList: {SUPPLY: 1000, MISSING: 1}", true)]
    [InlineData("weightedItemList: {SUPPLY: 1000, MISSING: 0}", false)]
    [InlineData("regionList: [REGION], city: true, randomItemList: [SUPPLY], randomMultiItemList: [{SUPPLY: 1}], randomMultiSoldierList: [{RECRUIT: 1}], weightedItemList: {SUPPLY: 1}", false)]
    public void WhatAnEventsListsCouldDrawRefusesTheDebriefingWhateverTheTrialDraws(string lists, bool refused)
    {
        // The debriefing changes the campaign before the event, which then draws anew: a name that another draw finds would be met too late.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-bases.rul"], $"events: [{{name: LISTED, timer: 60, {lists}}}]\n", extraRulesAfterOverlays: true);
        var reasons = new HashSet<string?>();
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var campaign = CampaignState.Restore(CreateSnapshot(content, "Listed") with { RandomState = seed }, content, new SplitMix64RandomSource(seed));
            var before = campaign.Capture();
            reasons.Add(campaign.InstantEventReason("LISTED"));
            AssertSameState(before, campaign.Capture());
        }
        Assert.Equal(refused, Assert.Single(reasons) is not null);
    }
}
