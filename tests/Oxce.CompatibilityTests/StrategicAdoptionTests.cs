using System.Collections;
using System.Reflection;
using System.Text.Json;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Campaigns.World.Interception;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Scripting.Globals;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S1 (ADR 0058): the campaign takes a promoted tick's state over from the shadow by moving it, so whatever a
/// capability forgets to move is lost without a word. These tests hold the list of what is moved, and the test switch for the
/// level from which ticks are promoted.
/// </summary>
public sealed class StrategicAdoptionTests
{
    private static RuntimeContent Content => StrategicReadinessTestContent.Load(["strategic-world.rul"], "\nextended:\n  tags:\n    GeoscapeGame: {ADOPTED: int}\n");

    /// <summary>What a snapshot holds that no tick changes, or that the shadow shares (the random source). A battle holds the clock.</summary>
    private static readonly string[] NotTaken =
        [nameof(CampaignSnapshot.Identity), nameof(CampaignSnapshot.Difficulty), nameof(CampaignSnapshot.Options), nameof(CampaignSnapshot.RandomState), nameof(CampaignSnapshot.Battle)];

    [Fact]
    public void EveryPartOfASnapshotIsTakenOverFromTheShadow()
    {
        var content = Content;
        var plain = CreateSnapshot(content, "Adoption");
        var campaign = CampaignState.Restore(plain, content, new SplitMix64RandomSource(1));
        var shadow = CampaignState.Restore(Changed(plain), content, new SplitMix64RandomSource(1));
        var (before, expected) = (campaign.Capture(), shadow.Capture());
        // Each part differs before, or its adoption would prove nothing; a new part of the snapshot fails here until it is added.
        foreach (var part in Parts<CampaignSnapshot>().Where(static part => !NotTaken.Contains(part.Name) && part.Name != nameof(CampaignSnapshot.World)))
            Assert.True(Text(part.GetValue(before)) != Text(part.GetValue(expected)), $"{part.Name} is the same on both sides.");
        foreach (var part in Parts<WorldSnapshot>().Where(static part => part.Name != nameof(WorldSnapshot.IsEmpty)))
            Assert.True(Text(part.GetValue(before.World)) != Text(part.GetValue(expected.World)), $"World.{part.Name} is the same on both sides.");
        // The order of a list is state, which a list of one entry cannot show.
        foreach (var part in Parts<WorldSnapshot>().Where(part => part.GetValue(expected.World) is IList))
            Assert.True(((IList)part.GetValue(expected.World)!).Count > 1, $"World.{part.Name} has no order.");

        campaign.AdoptFrom(shadow);

        AssertSameState(expected, campaign.Capture());
        Assert.Null(campaign.QueryFault());
    }

    /// <summary>
    /// The fields that no adoption takes: the campaign's own objects, what the host or a player set, buffers, caches of the
    /// rules, and what is set and used within one handler or one command.
    /// </summary>
    private static readonly string[] OwnFields =
    [
        "CampaignState._testCapabilities", "CampaignState._tickCutscene", "CampaignState._tickEnding", "CampaignState._nextQuoteId", "CampaignState._quotes",
        "CampaignState._countryScriptFrame", "CampaignState._countryScriptInputs", "CampaignState._countryScriptOutputs", "CampaignState._commendationInputs",
        "CampaignState._monthlyCountries", "CampaignState._priceFrame", "CampaignState._priceDefaults", "CampaignState._priceItemReferences",
        "CampaignState._priceInputs", "CampaignState._priceOutput", "CampaignState._priceInvocations", "CampaignState._priceSharedInvocations",
        "CampaignState._priceTime", "CampaignState._researchCountersPresent", "CampaignState._researchEventWeightsFit", "CampaignState._productionPriceScripts",
        "CampaignState._content", "CampaignState._random", "CampaignState._transactionGate", "CampaignState._handlers", "CampaignState.UserOptions",
        "CampaignState._timeProfile", "CampaignState._scriptTags", "CampaignState.Identity", "CampaignState.Options", "CampaignState._battleTerrainFiles",
        "CampaignState.Difficulty", "CampaignState._actor", "CampaignState._faulted", "CampaignState._comparedShadows", "CampaignWorld.campaign>P", "CampaignWorld._damagedBase",
        "CampaignWorld._destroyedBase", "CampaignWorld._followedWaypointIds", "CampaignWorld._possibleCraftReturns", "CampaignWorld._returnedCraftTargets",
        "CampaignWorld._baseRadars", "CampaignWorld._baseRadarEnds", "CampaignWorld._percent", "CampaignWorld._detectionTime",
        "CampaignWorld._detectionShieldCapacity", "CampaignWorld._detectionDamageMaximum", "CampaignWorld._detectionScripts", "CampaignWorld._detectionDefaults",
        "CampaignWorld._detectionFrame", "CampaignWorld._detectionInputs", "CampaignWorld._detectionOutputs", "CampaignWorld._anyDetectionScript",
        "CampaignWorld._detectionUfoStats", "CampaignWorld._detectionUfoBonus", "CampaignWorld._huntingCandidates", "CampaignWorld._huntingFacts",
        "CampaignWorld._eventUfos", "CampaignWorld._eventUfoPositions",
        "CampaignWorld._ufoIsAttackingThisTick", "CampaignWorld._finalResearch", "CampaignWorld._globeLandQueryWork",
        "CampaignWorld._pass", "CampaignWorld._ufoArrivalEndedTick",
    ];

    /// <summary>The fields taken over whose state a snapshot holds: <see cref="EveryPartOfASnapshotIsTakenOverFromTheShadow"/> proves them.</summary>
    private static readonly string[] SnapshotFields =
    [
        "CampaignState._globalEquipmentLayouts", "CampaignState.CustomRuleCraftDeployments", "CampaignState._researchDiary", "CampaignState._researchDiarySequence", "CampaignState._countries",
        "CampaignState._regions", "CampaignState._bases", "CampaignState._nextIds", "CampaignState._funds", "CampaignState._maintenance", "CampaignState._incomes",
        "CampaignState._expenditures", "CampaignState._researchScores", "CampaignState._scriptValues", "CampaignState._completedResearch",
        "CampaignState._researchRuleStatus", "CampaignState._manufactureRuleStatus", "CampaignState._monthlyPurchaseLog", "CampaignState._debugMode",
        "CampaignState.Warned", "CampaignState.TogglePersonalLight", "CampaignState.MapVision", "CampaignState.MissionStatistics", "CampaignState._deadSoldiers",
        "CampaignState.Time", "CampaignState.Ending", "CampaignState.MonthsPassed", "CampaignState.DaysPassed", "CampaignWorld._missions", "CampaignWorld._ufos",
        "CampaignWorld._waypoints", "CampaignWorld._sites", "CampaignWorld._alienBases", "CampaignWorld._alienBaseBirthSequence", "CampaignWorld._craftLostDogfight",
        "CampaignWorld._vehiclesLost", "CampaignWorld._craftLostMission", "CampaignWorld._events", "CampaignWorld._strategy", "CampaignWorld._generatedEvents",
        "CampaignWorld._deploymentRequest",
    ];

    /// <summary>The fields taken over that no snapshot holds: <see cref="EveryFieldThatNoSnapshotHoldsIsTakenOverFromTheShadow"/> proves them.</summary>
    private static readonly string[] LiveFields =
    [
        "CampaignState._containmentDecisions", "CampaignState._nextContainmentDecision", "CampaignState._eventWindows", "CampaignState._eventWindowTick",
        "CampaignState._monthlyReport", "CampaignState._monthlyReportTick", "CampaignState._randomSaleRights", "CampaignWorld._baseDefense",
        "CampaignWorld._ignoredUfoContacts", "CampaignWorld._interceptions", "CampaignWorld._interceptionUfos", "CampaignWorld._pendingInterceptions",
        "CampaignWorld._pendingInterceptionErrors", "CampaignWorld._landings", "CampaignWorld._nextLanding",
    ];

    [Fact]
    public void EveryFieldIsTakenOverOrNamedAsTheCampaignsOwn()
    {
        // State that is neither in the snapshot nor copied would be lost by every promoted tick, so a new field is decided here.
        string[] fields = [.. new[] { typeof(CampaignState), typeof(CampaignWorld) }.SelectMany(static type => type
            .GetFields(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(field => $"{type.Name}.{field.Name.Replace("<", "", StringComparison.Ordinal).Replace(">k__BackingField", "", StringComparison.Ordinal)}"))];
        Assert.Equal(fields.Order(StringComparer.Ordinal), OwnFields.Concat(SnapshotFields).Concat(LiveFields).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EveryFieldThatNoSnapshotHoldsIsTakenOverFromTheShadow()
    {
        var (_, campaign, _) = StrategicInterceptionTests.Create();
        var (_, shadow, shadowWorld) = StrategicInterceptionTests.Create();
        StrategicInterceptionTests.Start(shadow, shadowWorld);
        // A window waits or is open, never both.
        var window = Assert.Single(shadowWorld.Interceptions);
        var waiting = window.Clone(null!, window.Craft.Clone(), window.Ufo);
        var decisions = Field<IList>(shadow, "_containmentDecisions");
        decisions.Add(Activator.CreateInstance(decisions.GetType().GetGenericArguments()[0], 3, 0, 1));
        Set(shadow, "_nextContainmentDecision", 4);
        Field<List<CampaignEventWindow>>(shadow, "_eventWindows").Add(new("EVENT", "REGION", null, [], "", ""));
        Set(shadow, "_eventWindowTick", new CampaignTime(1, 2, 3, 1999, 4, 5, 10));
        Set(shadow, "_monthlyReport", new CampaignMonthlyReport(1, 1999, 500, "STR_RATING", 1, 2, 3, 4, 5, "", false, [], [], [], []));
        Set(shadow, "_monthlyReportTick", new CampaignTime(2, 3, 4, 1999, 5, 6, 15));
        Field<Dictionary<(int BaseId, string RuleId, int Project, string ItemId), long>>(shadow, "_randomSaleRights").Add((1, "FUEL_PRODUCTION", 0, "FUEL"), 2);
        Set(shadowWorld, "_baseDefense", (BaseId: 1, UfoUniqueId: 9, InstaHyper: true));
        Field<HashSet<int>>(shadowWorld, "_ignoredUfoContacts").Add(9);
        Field<List<Dogfight>>(shadowWorld, "_pendingInterceptions").Add(waiting);
        Field<Dictionary<Dogfight, string>>(shadowWorld, "_pendingInterceptionErrors").Add(waiting, "STR_UNABLE_TO_ENGAGE_DEPTH");
        Field<List<CampaignLandingConfirmation>>(shadowWorld, "_landings").Add(
            new(5, 1, "SHIP", 1, new WorldTargetReference(WorldTargetKind.Ufo, WorldTargetReference.UfoType, 3, 0.4, 0.2), 1, 2, 3));
        Set(shadowWorld, "_nextLanding", 6);
        var expected = LiveFields.ToDictionary(static name => name, name => Image(Live(shadow, name)));
        // Each field differs before, or its adoption would prove nothing; a new field fails here until it is given a value above.
        foreach (var (name, value) in expected) Assert.True(value != Image(Live(campaign, name)), $"{name} is the same on both sides.");

        campaign.AdoptFrom(shadow);

        foreach (var (name, value) in expected) Assert.True(value == Image(Live(campaign, name)), $"{name} was not taken over: '{Image(Live(campaign, name))}', not '{value}'.");

        static object? Live(CampaignState campaign, string name)
        {
            var parts = name.Split('.');
            object owner = parts[0] == nameof(CampaignState) ? campaign : World(campaign);
            return owner.GetType().GetField(parts[1], BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(owner);
        }

        // The windows and their UFOs are copied, not moved, so they are compared by what they show.
        static string Image(object? value) => value switch
        {
            null => "",
            string text => text,
            Dogfight dogfight => $"{dogfight.InterceptionNumber} {dogfight.Craft.Key} {Image(dogfight.Ufo)}",
            DogfightUfo ufo => $"{ufo.Key} {ufo.Longitude} {ufo.Latitude}",
            IDictionary map => string.Join("; ", map.Keys.Cast<object>().Select(key => $"{Image(key)}: {Image(map[key])}")),
            IEnumerable list => string.Join("; ", list.Cast<object?>().Select(Image)),
            _ => value.ToString()!,
        };
    }

    [Theory]
    [InlineData(CampaignTimeTrigger.TenMinutes, 7)]
    [InlineData(CampaignTimeTrigger.FiveSeconds, 720)]
    public void TheSwitchPromotesEveryTickOfItsLevelOrLongerAndOfAnEventAndPlaysLikeTheControl(CampaignTimeTrigger level, int expected)
    {
        var content = Content;
        var snapshot = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0)).Capture();
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(40));
        var control = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(40));
        var hour = new AdvanceCampaignTime(720);
        // The last lines count what the game's level promotes, once the switch is back.
        CampaignState.StageEveryTick = false;
        var before = CampaignState.PromotedTicks;
        var direct = Direct(() => control.Execute(hour).Events);

        var events = PromotedFrom(level, () => campaign.Execute(hour).Events);

        Assert.Equal(before + expected, CampaignState.PromotedTicks);
        Assert.Equal(Described(direct), Described(events));
        AssertSameState(control.Capture(), campaign.Capture());
        Assert.Equal(control.Random.State, campaign.Random.State);
        // The switch belongs to the flow that set it: afterwards the game's level holds, ten minutes, and the UFO arrives twice in this hour.
        before = CampaignState.PromotedTicks;
        campaign.Execute(hour);
        Assert.Equal(before + 8, CampaignState.PromotedTicks);
        // A direct ten-minute tick would have no check.
        Assert.Throws<ArgumentOutOfRangeException>(static () => CampaignState.PromotedFrom = CampaignTimeTrigger.ThirtyMinutes);
    }

    [Fact]
    public void ALandingAskedForInAPromotedTickIsAnsweredOnTheCampaign()
    {
        var (_, campaign) = StrategicLandingTests.Create();
        var (_, control) = StrategicLandingTests.Create();
        var expected = AssertLandingRequested(control);
        var requested = PromotedFrom(CampaignTimeTrigger.FiveSeconds, () => AssertLandingRequested(campaign));
        Assert.Equal(expected, requested);
        Assert.Equal(expected.Confirmation, Assert.Single(campaign.GetQuery<ICampaignLandingQuery>()!.QueryLandingConfirmations()).Confirmation);
        var answer = new AnswerLanding(requested.Confirmation, LandingAnswer.Patrol);
        Assert.Equal(Described(control.Execute(answer).Events), Described(campaign.Execute(answer).Events));
        AssertSameState(control.Capture(), campaign.Capture());
        // The numbering goes on from the shadow's.
        Assert.Equal(expected.Confirmation + 1, Field<int>(World(campaign), "_nextLanding"));
    }

    [Fact]
    public void AnIgnoredContactStaysIgnoredThroughAPromotedTick()
    {
        var content = Content;
        var snapshot = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0)).Capture();
        var campaign = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with { Ufos = [snapshot.World.Ufos[0] with { Detected = true }] },
        }, content, new SplitMix64RandomSource(40));
        Assert.IsType<UfoContactIgnored>(Assert.Single(campaign.Execute(new IgnoreUfoContact(9, 3)).Events));

        PromotedFrom(CampaignTimeTrigger.FiveSeconds, () => { AdvanceOne(campaign); return 0; });

        Assert.True(Assert.Single(campaign.GetQuery<ICampaignWorldQuery>()!.QueryWorld().Targets, static target => target.Kind == WorldTargetKind.Ufo).DetectionAlertIgnored);
    }

    [Fact]
    public void TheNumbersOfContainmentDecisionsGoOnThroughAShadow()
    {
        // A decision holds the clock, but the number of one that is closed must not come again.
        var campaign = CampaignState.Restore(CreateSnapshot(Content, "Decisions"), Content, new SplitMix64RandomSource(1));
        Set(campaign, "_nextContainmentDecision", 7);
        var shadow = campaign.CreateShadow();
        Assert.Equal(7, Field<int>(shadow, "_nextContainmentDecision"));
        campaign.AdoptFrom(shadow);
        Assert.Equal(7, Field<int>(campaign, "_nextContainmentDecision"));
    }

    [Fact]
    public void AnOpenQuoteSurvivesAPromotedTick()
    {
        // ADR 0037 rule 6: a time advance never clears an actor's quote, and the shadow has none to hand over.
        var campaign = CampaignState.Restore(CreateSnapshot(Content, "Quote"), Content, new SplitMix64RandomSource(1));
        var quotes = Field<IDictionary>(campaign, "_quotes");
        campaign.Execute(new PrepareLogisticsQuote(0, LogisticsOperation.Sell));
        var open = quotes.Count;

        PromotedFrom(CampaignTimeTrigger.FiveSeconds, () => { AdvanceOne(campaign); return 0; });

        Assert.Equal(1, open);
        Assert.Equal(open, quotes.Count);
    }

    private static CampaignWorld World(CampaignState campaign) => (CampaignWorld)campaign.GetQuery<ICampaignWorldQuery>()!;

    private static T Field<T>(object owner, string name) =>
        (T)owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(owner)!;

    private static void Set(object owner, string name, object value) =>
        owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(owner, value);

    private static PropertyInfo[] Parts<T>() => typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance);

    private static string Text(object? value) => JsonSerializer.Serialize(value);

    private static CampaignSnapshot Changed(CampaignSnapshot plain)
    {
        var owner = plain.Bases[0];
        return plain with
        {
            Time = new CampaignTime(3, 9, 2, 1999, 4, 5, 10),
            Ending = 1,
            MonthsPassed = 1,
            DaysPassed = 39,
            Funds = [5, 6],
            Maintenance = [7, 8],
            Incomes = [9, 10],
            Expenditures = [11, 12],
            ResearchScores = [13, 14],
            NextIds = new Dictionary<string, int> { ["STR_ADOPTION"] = 4 },
            Countries = [.. plain.Countries.Select(static country => country with { NewPact = true, ActivityAlien = [21, 22] })],
            Regions = [.. plain.Regions.Select(static region => region with { ActivityXcom = [23, 24] })],
            Bases = [owner with { Name = "Beta", Scientists = owner.Scientists + 1, RetaliationTarget = true }],
            DeadSoldiers = [new DeadSoldierSnapshot(owner.Soldiers[0] with { Id = 900 }, new CampaignTime(1, 2, 1, 1999, 1, 0, 0)),
                new DeadSoldierSnapshot(owner.Soldiers[0] with { Id = 899 }, new CampaignTime(1, 2, 1, 1999, 1, 0, 0))],
            CompletedResearch = ["FUEL_RESEARCH"],
            ResearchDiary = [new ResearchDiaryEntrySnapshot("FUEL_RESEARCH", 1999, 1, 2, 0, "") { PreservationKey = "research-diary:new:3" }],
            ResearchDiarySequence = 3,
            ResearchRuleStatus = new Dictionary<string, int> { ["FUEL_RESEARCH"] = 2 },
            ManufactureRuleStatus = new Dictionary<string, int> { ["FUEL_PRODUCTION"] = 1 },
            MonthlyPurchaseLog = new Dictionary<string, int> { ["FUEL"] = 2 },
            CustomRuleCraftDeployments = new Dictionary<string, IReadOnlyList<IReadOnlyList<int>>> { ["SHIP"] = [[1, 2, 0, 4]] },
            GlobalEquipmentLayouts = [GlobalEquipmentLayout.Empty, new GlobalEquipmentLayout("Second", "ARMOR", [])],
            ScriptValues = [new ScriptValueEntry("ADOPTED", "int", 8)],
            DebugMode = true,
            Warned = true,
            TogglePersonalLight = false,
            MapVision = new BattleMapVision(true, 2),
            MissionStatistics = [new MissionStatisticSnapshot(0, "STR_CRASH_SITE_", "REGION", "", "MISSION", "UFO_SCOUT", true, 10, 5, false, 6)],
            World = new WorldSnapshot
            {
                Missions = [new AlienMissionSnapshot(4, "MISSION_SCOUT", "REGION", "RACE_A", 1, 0, 1500, 1, -1),
                    new AlienMissionSnapshot(3, "MISSION_SCOUT", "REGION", "RACE_A", 1, 0, 1530, 1, -1)],
                Ufos = [new UfoSnapshot(9, "UFO_SCOUT", 4, "TRAJ_PATROL", 0, 0.4, 0.2, UfoStatus.Flying, WorldAltitudes.High)
                    { Id = 3, Speed = 1000, Destination = WorldTargetReference.ForWaypoint(0, new(1.0, 0.6)) },
                    new UfoSnapshot(8, "UFO_SCOUT", 3, "TRAJ_PATROL", 0, 0.5, 0.2, UfoStatus.Flying, WorldAltitudes.High)
                    { Id = 2, Speed = 1000, Destination = WorldTargetReference.ForWaypoint(0, new(1.0, 0.6)) }],
                Waypoints = [new WaypointSnapshot(2, 0.3, 0.1), new WaypointSnapshot(1, 0.4, 0.1)],
                MissionSites = [new MissionSiteSnapshot(5, "MISSION_SITE", "SITE_DEPLOY", "RACE_A", 0.5, 0.1, 3600),
                    new MissionSiteSnapshot(4, "MISSION_SITE", "SITE_DEPLOY", "RACE_A", 0.7, 0.1, 7200)],
                AlienBases = [new AlienBaseSnapshot(6, "ALIEN_BASE_DEPLOY", "RACE_A", 0.6, 0.1), new AlienBaseSnapshot(5, "ALIEN_BASE_DEPLOY", "RACE_A", 0.8, 0.1)],
                AlienBaseBirthSequence = 7,
                Events = [new GeoscapeEventSnapshot("EVENT_DESPAWN", 60), new GeoscapeEventSnapshot("EVENT_DESPAWN", 30)],
                GeneratedEvents = new Dictionary<string, int> { ["EVENT_DESPAWN"] = 2 },
                Strategy = new AlienStrategySnapshot
                {
                    RegionChances = [new("REGION", 17)],
                    MissionRuns = [new("adoption", 3)],
                    MissionLocations = [new("adoption", [new AlienStrategyState.MissionLocation("REGION", 1)])],
                },
                DeploymentRequest = new CampaignDeploymentRequest("SITE_DEPLOY", "SITE_DEPLOY", "", "", "RACE_A", 1, 1, 5,
                    new WorldTargetReference(WorldTargetKind.MissionSite, "STR_TERROR_SITE", 5, 0.5, 0.1), -1, "SHIP", 1),
                CraftLostDogfight = 1,
                VehiclesLost = 2,
                CraftLostMission = 3,
            },
        };
    }
}
