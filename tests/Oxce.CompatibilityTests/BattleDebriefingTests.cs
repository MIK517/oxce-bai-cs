using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleOutcomeTestSupport;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S3: <c>DebriefingState::prepareDebriefing</c> up to the units loop (<c>DebriefingState.cpp:1002-1563</c>) on the arenas of the abort tests: the lists' rows
/// in the reference's order, the pass over the crafts and bases, the mission site, the UFO and the alien base, the survivor counts, the escape types and the units that
/// fall or change before the loop. A landed UFO's world is the one <c>StrategicLandingTests.Create</c> lands on.
/// </summary>
public sealed class BattleDebriefingTests
{
    internal const string Objectives = """
          - type: DEBRIEF_ROWS
            width: 30
            length: 30
            height: 2
            terrains: [TEST_TERRAIN]
            script: BASIC
            race: RACE_TEST
            objectiveComplete: [STR_OBJ_OK, 500]
            objectiveFailed: [STR_OBJ_BAD, -250]
            abortPenalty: 60
            markerName: STR_DEBRIEF_SITE
            data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}]
          - type: DEBRIEF_OTHER
            width: 30
            length: 30
            height: 2
            terrains: [TEST_TERRAIN]
            script: BASIC
            race: RACE_TEST
            abortPenalty: 22
            data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}]

        """;

    /// <summary>Three items that recover as special tile types, the last item of a type naming its row (the third and fourth share type 3).</summary>
    private static string WithLoot(string rules) => Replaced(rules, "  - type: VEHICLE_B\n    fixedWeapon: true\n",
        "  - type: VEHICLE_B\n    fixedWeapon: true\n  - type: LOOT_A\n    recoveryPoints: 9\n    specialType: 5\n  - type: LOOT_B\n    recoveryPoints: 7\n    specialType: 3\n" +
        "  - type: LOOT_C\n    recoveryPoints: 4\n    specialType: 3\n");

    private const string Retaliation = """

        alienMissions:
          - type: MISSION_LANDING
            retaliationOdds: 100
        difficultyBasedRetaliationDelay: [0, 0, 0, 0, 0]
        difficultyCoefficientOverrides:
          retaliationBaseRegionOdds: [100, 100, 100, 100, 100]

        """;

    internal static Arena Landed(string mission = "ABORT_PLAIN", string extra = "", Func<string, string>? rules = null, Func<CampaignSnapshot, CampaignSnapshot>? adjust = null) =>
        Areas(mission, extraDeployments: extra, rules: rules, adjust: adjust);

    private static BattleDebriefing Debrief(Arena arena, bool abort = false) => RunDebriefing(arena, DebriefStage.ToUnits, abort);

    private static UfoSnapshot Ufo(Arena arena) => Assert.Single(arena.Campaign.Capture().World.Ufos);

    private static CraftLogisticsState Craft(CampaignSnapshot snapshot, string rule) =>
        snapshot.Bases[0].Crafts.Single(craft => craft.RuleId == rule).Logistics!;

    // ---- the rows ----

    [Fact]
    public void TheRowsFollowTheReferencesOrderWithTheObjectiveLinesTheAbortPenaltyTheVipsAndTheRecoveryItems()
    {
        var arena = Landed("DEBRIEF_ROWS", Objectives, WithLoot);
        arena.Battle.VipSurvivalPercentage = 50;
        var debriefing = Debrief(arena, abort: true);
        Assert.Equal(
        [
            ("STR_ALIENS_KILLED", false), ("STR_ALIEN_CORPSES_RECOVERED", false), ("STR_LIVE_ALIENS_RECOVERED", false), ("STR_LIVE_ALIENS_SURRENDERED", false),
            ("STR_ALIEN_ARTIFACTS_RECOVERED", false), ("STR_OBJ_OK", false), ("STR_OBJ_BAD", false), ("STR_MISSION_ABORTED", false), ("STR_VIPS_LOST", false),
            ("STR_VIPS_SAVED", false), ("STR_CIVILIANS_KILLED_BY_ALIENS", false), ("STR_CIVILIANS_KILLED_BY_XCOM_OPERATIVES", false), ("STR_CIVILIANS_SAVED", false),
            ("STR_XCOM_OPERATIVES_KILLED", false), ("STR_XCOM_OPERATIVES_MISSING_IN_ACTION", false), ("STR_TANKS_DESTROYED", false), ("STR_XCOM_CRAFT_LOST", false),
            ("LOOT_C", true), ("LOOT_A", true), ("CLIP", true),
        ], debriefing.Stats.Select(static stat => (stat.Item, stat.Recovery)));
        // The abort penalty is scored at once; the other rows start empty.
        Assert.Equal([("STR_MISSION_ABORTED", 1, -60)], debriefing.Stats.Where(static stat => stat.Quantity != 0).Select(static stat => (stat.Item, stat.Quantity, stat.Score)));
        Assert.Equal([(3, "LOOT_C", 4), (5, "LOOT_A", 9)], debriefing.RecoveryStats.Select(static pair => (pair.Key, pair.Value.Name, pair.Value.Value)));
        // The loot value of the mission is the last recovery item's points.
        Assert.Equal(4, debriefing.Mission.LootValue);
        Assert.Equal(("STR_OBJ_OK", 500, "STR_OBJ_BAD", -250), (debriefing.ObjectiveCompleteText, debriefing.ObjectiveCompleteScore, debriefing.ObjectiveFailedText, debriefing.ObjectiveFailedScore));
    }

    [Fact]
    public void TheRecoveryItemsFollowTheListOrderOfTheModNotTheLoadOrder()
    {
        // Mod::getItemsList is sorted by listOrder: LOOT_C, then LOOT_B (both of type 3), then LOOT_A, though the mod loads LOOT_A, LOOT_B, LOOT_C.
        var arena = Landed("DEBRIEF_ROWS", Objectives, static rules => Replaced(Replaced(Replaced(WithLoot(rules),
            "  - type: LOOT_A\n", "  - type: LOOT_A\n    listOrder: 90000\n"),
            "  - type: LOOT_B\n", "  - type: LOOT_B\n    listOrder: 80002\n"),
            "  - type: LOOT_C\n", "  - type: LOOT_C\n    listOrder: 80001\n"));
        var debriefing = Debrief(arena);
        Assert.Equal([(3, "LOOT_B", 7), (5, "LOOT_A", 9)], debriefing.RecoveryStats.Where(static pair => pair.Key < 14).Select(static pair => (pair.Key, pair.Value.Name, pair.Value.Value)));
        Assert.Equal(9, debriefing.Mission.LootValue);
    }

    [Fact]
    public void TheMissionEntryKeepsItsUnknownNamesForAPlaceOutsideEveryRegionAndAMissionWithNoUfo()
    {
        // The alien base's battle has no UFO; the craft is far from every region and country: the entry's defaults stay.
        var arena = Landed("DEBRIEF_ROWS", Objectives, adjust: static snapshot =>
        {
            var ufo = snapshot.World.Ufos[0];
            return snapshot.WithCraft("SHIP", craft => craft with
            {
                Logistics = craft.Logistics! with
                {
                    Longitude = 3.0,
                    Latitude = 1.4,
                    Destination = new WorldTargetReference(WorldTargetKind.AlienBase, "STR_ALIEN_BASE", 5, ufo.Longitude, ufo.Latitude),
                },
            }) with
            {
                World = snapshot.World with
                {
                    Ufos = [],
                    AlienBases = [new AlienBaseSnapshot(5, "ALIEN_BASE_DEPLOY", "RACE_A", ufo.Longitude, ufo.Latitude) { Discovered = true, InBattlescape = true }],
                },
            };
        });
        var debriefing = Debrief(arena);
        Assert.Equal(("STR_REGION_UNKNOWN", "STR_UNKNOWN", -1, -1), (debriefing.Mission.Region, debriefing.Mission.Country, debriefing.Site.RegionIndex, debriefing.Site.CountryIndex));
        Assert.Equal(("NO_UFO", "STR_UNKNOWN"), (debriefing.Mission.Ufo, debriefing.Mission.AlienRace));
    }

    [Fact]
    public void NoVipRowsNoPenaltyWhenNotAbortedAndNoLineForADeploymentWithoutObjectives()
    {
        var arena = Landed("DEBRIEF_ROWS", Objectives);
        var debriefing = Debrief(arena);
        Assert.DoesNotContain(debriefing.Stats, static stat => stat.Item is "STR_VIPS_LOST" or "STR_VIPS_SAVED" or "STR_MISSION_ABORTED");
        Assert.Equal((false, true), (debriefing.Aborted, debriefing.Success));
        var plain = Debrief(Landed("ABORT_PLAIN"), abort: true);
        Assert.Equal(13, plain.Stats.Count);
        Assert.DoesNotContain(plain.Stats, static stat => stat.Item == "STR_MISSION_ABORTED");
    }

    [Fact]
    public void TheDeploymentIsTheMissionTypesThenTheCustomMissionsThenTheUfosWhenNeitherExists()
    {
        var arena = Landed("DEBRIEF_ROWS", Objectives);
        Assert.Equal(60, Debrief(arena).Deployment!.Debriefing.AbortPenalty);

        // AlienCustomMission overrides the mission type's deployment when the mod has it.
        Assert.Equal(22, Debrief(WithCustomMission(Landed("DEBRIEF_ROWS", Objectives), "DEBRIEF_OTHER")).Deployment!.Debriefing.AbortPenalty);
        // An unknown custom mission leaves the mission type's.
        Assert.Equal(60, Debrief(WithCustomMission(Landed("DEBRIEF_ROWS", Objectives), "NO_SUCH_DEPLOYMENT")).Deployment!.Debriefing.AbortPenalty);

        // A mission type with no deployment falls back to the landed UFO's (the deployment named like the UFO).
        var plain = Landed("NO_SUCH_DEPLOYMENT");
        var fallback = Debrief(plain);
        Assert.Same(plain.Rules.AlienDeployments[plain.Rules.AlienDeployments.GetRequired("UFO_SCOUT")].Value, fallback.Deployment);
    }

    // ---- the crafts, the mission site and the alien base ----

    private static WorldTargetReference UfoTarget(UfoSnapshot ufo) =>
        new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, ufo.Id, ufo.Longitude, ufo.Latitude) { UniqueId = ufo.UniqueId };

    [Fact]
    public void TheCraftInTheBattleGoesHomeWithItsFollowersAndTheCraftsBoundForTheUfoAreSentHomeToo()
    {
        var arena = Landed(adjust: static snapshot =>
        {
            var ufo = snapshot.World.Ufos[0];
            return snapshot
                .WithCraft("INTERCEPTOR", craft => craft with { Logistics = craft.Logistics! with { Status = "STR_OUT", Destination = UfoTarget(ufo) } })
                .WithCraft("CARRIER", craft => craft with
                {
                    Logistics = craft.Logistics! with { Status = "STR_OUT", Destination = new WorldTargetReference(WorldTargetKind.Craft, "SHIP", 1, ufo.Longitude, ufo.Latitude) },
                });
        });
        var before = arena.Campaign.Capture();
        Assert.Equal(WorldTargetKind.Ufo, Craft(before, "SHIP").Destination!.Kind);
        var debriefing = Debrief(arena);
        var after = arena.Campaign.Capture();
        // Craft::returnToBase, setMissionComplete(true) and setInBattlescape(false) for the craft; the crafts that follow it or the UFO go home.
        var ship = Craft(after, "SHIP");
        Assert.Equal((WorldTargetKind.Base, true, false), (ship.Destination!.Kind, ship.MissionComplete, ship.InBattlescape));
        Assert.Equal(WorldTargetKind.Base, Craft(after, "INTERCEPTOR").Destination!.Kind);
        Assert.Equal(WorldTargetKind.Base, Craft(after, "CARRIER").Destination!.Kind);
        Assert.False(Craft(after, "INTERCEPTOR").MissionComplete);
        // The mission statistics' place: the craft's region and country, the target's kind and its marker (a landed UFO's own, with its landing id).
        var landed = Assert.Single(before.World.Ufos);
        Assert.Equal(("STR_UFO", "STR_LANDING_SITE_", landed.LandId, "REGION", "COUNTRY", 0, 0, 0, "SHIP", 1),
            (debriefing.Site.Target, debriefing.Site.MarkerName, debriefing.Site.MarkerId, debriefing.Mission.Region, debriefing.Mission.Country,
                debriefing.Site.RegionIndex, debriefing.Site.CountryIndex, debriefing.Site.BaseId, debriefing.Site.CraftType, debriefing.Site.CraftId));
        Assert.Equal(("STR_LANDING_SITE_", landed.LandId), (debriefing.Mission.MarkerName, debriefing.Mission.MarkerId));
        Assert.False(debriefing.Site.BaseDefense);
        Assert.Equal(("UFO_SCOUT", "RACE_A", "STR_UFO_RECOVERY"), (debriefing.Mission.Ufo, debriefing.Mission.AlienRace, debriefing.RecoveryHeading));
    }

    [Fact]
    public void ACrashedUfoIsRemovedWithNoRetaliationAndNoDrawAndItsMissionLosesAUfo()
    {
        var arena = Landed(rules: static rules => rules + Retaliation, adjust: static snapshot => snapshot with
        {
            World = snapshot.World with { Ufos = [snapshot.World.Ufos[0] with { Status = UfoStatus.Crashed, CrashId = 3, Altitude = WorldAltitudes.Ground }] },
        });
        var before = arena.Campaign.Capture();
        var debriefing = Debrief(arena);
        var after = arena.Campaign.Capture();
        Assert.Empty(after.World.Ufos);
        Assert.Equal(0, Assert.Single(after.World.Missions).LiveUfos);
        // A crash site's marker is its own (STR_CRASH_SITE_ and the crash id); no draw was made.
        Assert.Equal(("STR_CRASH_SITE_", 3), (debriefing.Mission.MarkerName, debriefing.Mission.MarkerId));
        Assert.Equal(before.RandomState, after.RandomState);
        Assert.DoesNotContain(after.World.Missions, static mission => mission.RuleId == "MISSION_RETALIATION");
        Assert.Equal("UFO_SCOUT", debriefing.Mission.Ufo);
    }

    [Fact]
    public void ALandedUfoTakesOffInFiveSecondsAfterAnAbortOrWithNoSurvivorAndCostsNoDraw()
    {
        foreach (var abort in new[] { true, false })
        {
            var arena = Landed(rules: static rules => rules + Retaliation);
            var before = arena.Campaign.Capture();
            if (!abort) arena.Soldier.Status = BattleUnitStatus.Unconscious;
            var debriefing = Debrief(arena, abort);
            var after = arena.Campaign.Capture();
            var ufo = Assert.Single(after.World.Ufos);
            Assert.Equal((false, 5, UfoStatus.Landed), (ufo.InBattlescape, ufo.SecondsRemaining, ufo.Status));
            Assert.Equal(1, Assert.Single(after.World.Missions).LiveUfos);
            Assert.Equal(before.RandomState, after.RandomState);
            Assert.DoesNotContain(after.World.Missions, static mission => mission.RuleId == "MISSION_RETALIATION");
            // The UFO still names the mission's statistics and the recovery list's heading.
            Assert.Equal(("UFO_SCOUT", "STR_UFO_RECOVERY"), (debriefing.Mission.Ufo, debriefing.RecoveryHeading));
        }
    }

    [Fact]
    public void ALostLandedUfoRetaliatesAgainstTheCraftsBaseAndIsRemovedWithItsMissionsSpawnCountdownUntouched()
    {
        var arena = Landed(rules: static rules => rules + Retaliation);
        var before = arena.Campaign.Capture();
        Assert.Null(BattleDebriefing.Refusal(arena.Campaign, arena.Battle));
        // The refusal's look ahead puts the stream back.
        Assert.Equal(before.RandomState, arena.Campaign.Capture().RandomState);
        var debriefing = BattleDebriefing.PrepareToUnits(arena.Campaign, arena.Battle);
        var after = arena.Campaign.Capture();
        Assert.Empty(after.World.Ufos);
        var landing = Assert.Single(after.World.Missions, static mission => mission.RuleId == "MISSION_LANDING");
        var original = Assert.Single(before.World.Missions);
        // AlienMission::ufoShotDown changes nothing for a landed UFO (ADR 0044): the spawn countdown and the wave stay; the UFO count drops by the delete.
        Assert.Equal((original.SpawnCountdown, original.NextWave, 0), (landing.SpawnCountdown, landing.NextWave, landing.LiveUfos));
        var retaliation = Assert.Single(after.World.Missions, static mission => mission.RuleId == "MISSION_RETALIATION");
        Assert.Equal("REGION", retaliation.RegionId);
        Assert.NotEqual(before.RandomState, after.RandomState);
        Assert.Equal("UFO_SCOUT", debriefing.Mission.Ufo);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 5)]
    public void NoRetaliationWithoutAggressiveRetaliationOrWithinABeginnersDelay(bool aggressive, int delay)
    {
        var arena = Landed(rules: rules => rules + Retaliation.Replace("[0, 0, 0, 0, 0]", $"[{delay}, {delay}, {delay}, {delay}, {delay}]", StringComparison.Ordinal),
            adjust: snapshot => snapshot with { Options = snapshot.Options with { AggressiveRetaliation = aggressive } });
        var start = arena.Campaign.Capture().RandomState;
        Debrief(arena);
        var after = arena.Campaign.Capture();
        Assert.Empty(after.World.Ufos);
        Assert.DoesNotContain(after.World.Missions, static mission => mission.RuleId == "MISSION_RETALIATION");
        // Without the option nothing is drawn; within a beginner's delay the odds draw (percent of 0) is still taken, and nothing more.
        var replay = new SplitMix64RandomSource(start);
        if (aggressive) replay.NextExclusive(100);
        Assert.Equal(replay.State, after.RandomState);
    }

    [Fact]
    public void ALostLandedUfoWhoseNumbersPassTheRangeIsNoMatterForTheDebriefing()
    {
        // The loss reads the UFO's mission, race, region and wave. A won battle has no other answer than its debriefing.
        var arena = Landed(rules: static rules => Replaced(rules, "\nufos:\n",
            "\nufos:\n  - type: UFO_HUNTER\n    shieldRechargeInGeoscape: 2147483647\n    raceBonus: {RACE_A: {shieldRechargeInGeoscape: 1}}\n"),
            adjust: static snapshot => snapshot with { World = snapshot.World with { Ufos = [snapshot.World.Ufos[0] with { RuleId = "UFO_HUNTER" }] } });
        Assert.Null(BattleDebriefing.Refusal(arena.Campaign, arena.Battle));
        Debrief(arena);
        Assert.Empty(arena.Campaign.Capture().World.Ufos);
    }

    [Fact]
    public void AnInterruptRollFollowsTheUfosWaveWithNoRetaliationDrawn()
    {
        // The mission's second wave (the hunters) interrupts it by 50 percent: one draw, taken after the UFO's damage.
        var interrupted = new List<bool>();
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var arena = Landed(adjust: snapshot => snapshot with
            {
                RandomState = seed,
                Options = snapshot.Options with { AggressiveRetaliation = false },
                World = snapshot.World with
                {
                    Missions = [snapshot.World.Missions[0] with { RuleId = "MISSION_SCOUT" }],
                    Ufos = [snapshot.World.Ufos[0] with { MissionWaveNumber = 1 }],
                },
            });
            // The battle's own draws came first: the roll is the next draw of the stream as it stands.
            var start = arena.Campaign.Capture().RandomState;
            Debrief(arena);
            var after = arena.Campaign.Capture();
            var expected = new SplitMix64RandomSource(start).NextExclusive(100) < 50;
            Assert.Equal(expected, Assert.Single(after.World.Missions).Interrupted);
            interrupted.Add(expected);
        }
        Assert.Contains(true, interrupted);
        Assert.Contains(false, interrupted);
    }

    /// <summary>The battle's craft is bound for a mission site in the battlescape, and the UFO that waited on it stands apart.</summary>
    private static CampaignSnapshot WaitingSite(CampaignSnapshot snapshot)
    {
        var ufo = snapshot.World.Ufos[0];
        var site = new MissionSiteSnapshot(5, "MISSION_SCOUT", "DEBRIEF_ROWS", "RACE_B", ufo.Longitude, ufo.Latitude, 3600)
        { Detected = true, InBattlescape = true, UfoUniqueId = ufo.UniqueId };
        var target = new WorldTargetReference(WorldTargetKind.MissionSite, "STR_DEBRIEF_SITE", 5, ufo.Longitude, ufo.Latitude);
        return snapshot.WithCraft("SHIP", craft => craft with { Logistics = craft.Logistics! with { Destination = target } }) with
        {
            World = snapshot.World with
            {
                Ufos = [ufo with { InBattlescape = false }],
                MissionSites = [site],
                DeploymentRequest = snapshot.World.DeploymentRequest! with
                {
                    Target = target,
                    MissionType = "DEBRIEF_ROWS",
                    DeploymentId = "DEBRIEF_ROWS",
                    Race = "RACE_B",
                },
            },
        };
    }

    private static WorldTargetReference SiteTarget(CampaignSnapshot snapshot) =>
        new(WorldTargetKind.MissionSite, "STR_DEBRIEF_SITE", 5, snapshot.World.Ufos[0].Longitude, snapshot.World.Ufos[0].Latitude);

    [Fact]
    public void ACraftOutsideTheBattleBoundForTheMissionSiteIsSentHomeWhenTheSiteIsRemoved()
    {
        // A UFO cannot follow a mission site in the port's world (a destination of that kind is dropped when the world is restored), so only the crafts' clause is reachable.
        var arena = Landed("DEBRIEF_ROWS", Objectives, adjust: snapshot =>
            WaitingSite(snapshot).WithCraft("INTERCEPTOR", craft => craft with { Logistics = craft.Logistics! with { Status = "STR_OUT", Destination = SiteTarget(snapshot) } }));
        Assert.Equal(WorldTargetKind.MissionSite, Craft(arena.Campaign.Capture(), "INTERCEPTOR").Destination!.Kind);
        Debrief(arena);
        // Target::~Target of the deleted site sends the crafts that follow it home.
        Assert.Equal(WorldTargetKind.Base, Craft(arena.Campaign.Capture(), "INTERCEPTOR").Destination!.Kind);
    }

    [Fact]
    public void AMissionSiteIsRemovedEvenWhenAbortedAndTheUfoThatWaitedOnItIsKept()
    {
        var arena = Landed("DEBRIEF_ROWS", Objectives, adjust: WaitingSite);
        var started = arena.Campaign.Capture().World;
        Assert.Equal((true, false), (Assert.Single(started.MissionSites).InBattlescape, Assert.Single(started.Ufos).InBattlescape));
        var debriefing = Debrief(arena, abort: true);
        var after = arena.Campaign.Capture();
        Assert.Empty(after.World.MissionSites);
        Assert.Equal(9, debriefing.IgnoredUfo);
        Assert.Equal("RACE_B", debriefing.Mission.AlienRace);
        // The waiting UFO is not the battle's: it stays for the later lifting.
        Assert.Equal(9, Assert.Single(after.World.Ufos).UniqueId);
        Assert.Equal(("STR_MISSION_SITE", "STR_DEBRIEF_SITE", 5), (debriefing.Site.Target, debriefing.Site.MarkerName, debriefing.Site.MarkerId));
        Assert.Equal(WorldTargetKind.Base, Craft(after, "SHIP").Destination!.Kind);
        Assert.Equal("", debriefing.RecoveryHeading);
        // The craft's place names the mission's region and country.
        Assert.Equal(("REGION", "COUNTRY"), (debriefing.Mission.Region, debriefing.Mission.Country));
    }

    internal static Arena AtAlienBase(string mission, Func<string, string>? rules = null, Func<CampaignSnapshot, CampaignSnapshot>? more = null) => Landed(mission, Objectives, rules, snapshot =>
    {
        var ufo = snapshot.World.Ufos[0];
        var placed = snapshot.WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with { Destination = new WorldTargetReference(WorldTargetKind.AlienBase, "STR_ALIEN_BASE", 5, ufo.Longitude, ufo.Latitude) },
        }) with
        {
            World = snapshot.World with
            {
                Ufos = [],
                AlienBases = [new AlienBaseSnapshot(5, "ALIEN_BASE_DEPLOY", "RACE_A", ufo.Longitude, ufo.Latitude) { Discovered = true, InBattlescape = true }],
            },
        };
        return more is null ? placed : more(placed);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADestroyedAlienBaseSendsTheCraftsBoundForItHomeAndCutsItsMissionsLinkOnlyWhenItIsDestroyed(bool abort)
    {
        var arena = AtAlienBase("DEBRIEF_ROWS", static rules => rules + "\nalienMissions:\n  - type: MISSION_LANDING\n    operationType: 4\n", static snapshot =>
        {
            var link = new WorldTargetReference(WorldTargetKind.AlienBase, "STR_ALIEN_BASE", 5, snapshot.World.AlienBases[0].Longitude, snapshot.World.AlienBases[0].Latitude);
            return snapshot.WithCraft("INTERCEPTOR", craft => craft with { Logistics = craft.Logistics! with { Status = "STR_OUT", Destination = link } }) with
            {
                World = snapshot.World with { Missions = [.. snapshot.World.Missions.Select(mission => mission with { AlienBase = link })] },
            };
        });
        Assert.Equal(WorldTargetKind.AlienBase, Craft(arena.Campaign.Capture(), "INTERCEPTOR").Destination!.Kind);
        Debrief(arena, abort);
        var after = arena.Campaign.Capture();
        // SavedGame::clearLinksForAlienBase interrupts the Earth mission that operated from the base and Target::~Target sends the crafts bound for it home.
        Assert.Equal(abort ? WorldTargetKind.AlienBase : WorldTargetKind.Base, Craft(after, "INTERCEPTOR").Destination!.Kind);
        var mission = Assert.Single(after.World.Missions);
        Assert.Equal((abort, abort), (mission.AlienBase is not null, !mission.Interrupted));
    }

    [Fact]
    public void ASiteThatNamesTheDeletedUfoNamesNoneAfterwards()
    {
        // Only a save can link a landed UFO to a site. The reference keeps a pointer to the deleted UFO; a load finds none and clears it.
        var arena = Landed(adjust: snapshot => snapshot with
        {
            World = snapshot.World with
            {
                MissionSites = [new MissionSiteSnapshot(8, "MISSION_SITE", "SITE_DEPLOY", "RACE_A", 1, 0.5, 36000) { UfoUniqueId = snapshot.World.Ufos[0].UniqueId }],
            },
        });
        Debrief(arena, abort: false);
        var after = arena.Campaign.Capture().World;
        Assert.Empty(after.Ufos);
        Assert.Equal(0, Assert.Single(after.MissionSites).UfoUniqueId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEscortFollowingTheDeletedUfoReturnsToItsWaypointOnlyWhenTheUfoIsDeleted(bool abort)
    {
        var waypoint = new WorldPosition(0.5, 0.25);
        var arena = Landed(adjust: snapshot =>
        {
            var ufo = snapshot.World.Ufos[0];
            var escort = ufo with
            {
                UniqueId = 12,
                Id = 12,
                InBattlescape = false,
                Status = UfoStatus.Flying,
                Altitude = WorldAltitudes.High,
                Escorting = true,
                Destination = UfoTarget(ufo),
                OriginalWaypoint = waypoint,
            };
            return snapshot with { World = snapshot.World with { Ufos = [ufo, escort] } };
        });
        Debrief(arena, abort);
        var follower = arena.Campaign.Capture().World.Ufos.Single(candidate => candidate.UniqueId == 12);
        // A landed UFO that is not lost takes off again and keeps its followers; a destroyed one's followers go back to their own waypoints (Target::~Target).
        if (abort) Assert.Equal((WorldTargetKind.Ufo, true), (follower.Destination!.Kind, follower.Escorting));
        else
        {
            Assert.Equal((WorldTargetKind.Waypoint, false, false), (follower.Destination!.Kind, follower.Escorting, follower.Hunting));
            Assert.Null(follower.OriginalWaypoint);
            Assert.Equal((waypoint.Longitude, waypoint.Latitude), (follower.Destination.Longitude, follower.Destination.Latitude));
        }
    }

    [Theory]
    [InlineData("DEBRIEF_ROWS", false, true)]
    [InlineData("DEBRIEF_ROWS", true, false)]
    [InlineData("ABORT_STAGE", false, false)]
    public void AnAlienBaseIsDestroyedByAWinAndKeptByAnAbortOrANextStage(string mission, bool abort, bool destroyed)
    {
        var arena = AtAlienBase(mission);
        var debriefing = Debrief(arena, abort);
        var after = arena.Campaign.Capture();
        Assert.Equal(destroyed ? 0 : 1, after.World.AlienBases.Count);
        if (!destroyed) Assert.False(Assert.Single(after.World.AlienBases).InBattlescape);
        Assert.Equal((destroyed, "STR_ALIEN_BASE_RECOVERY", "STR_ALIEN_BASE", 5), (debriefing.Success, debriefing.RecoveryHeading, debriefing.Site.Target, debriefing.Site.MarkerId));
        // The marker is the target's type and an underscore; the region and country are the craft's.
        Assert.Equal(("STR_ALIEN_BASE_", "REGION", "COUNTRY"), (debriefing.Mission.MarkerName, debriefing.Mission.Region, debriefing.Mission.Country));
        // The destroyed base scores the deployment's complete objective once; a next stage records the race for the stage.
        var objective = debriefing.Stats.SingleOrDefault(static stat => stat.Item == "STR_OBJ_OK");
        if (destroyed) Assert.Equal((1, 500), (objective!.Quantity, objective.Score));
        else Assert.Equal(0, objective?.Quantity ?? 0);
        Assert.Equal(mission == "ABORT_STAGE" ? "RACE_A" : "STR_UNKNOWN", debriefing.Mission.AlienRace);
        Assert.Equal(WorldTargetKind.Base, Craft(after, "SHIP").Destination!.Kind);
    }

    [Fact]
    public void ALostBattleWithNoSurvivorKeepsTheAlienBase()
    {
        // With no survivor the aliens keep the base, though the mission was not aborted.
        var arena = AtAlienBase("DEBRIEF_ROWS");
        arena.Soldier.Status = BattleUnitStatus.Unconscious;
        var debriefing = Debrief(arena);
        Assert.False(debriefing.Success);
        Assert.Single(arena.Campaign.Capture().World.AlienBases);
    }

    // ---- the survivors ----

    [Fact]
    public void TheSurvivorsAreCountedByWhereTheyStandWithTheMissingAfterAnAbortOnly()
    {
        var arena = Areas();
        // The soldier is in the entrance. One in the exit, one in the field, one unconscious in the field, one dead, one the aliens control.
        Xcom(arena, 50, 12, 12);
        Xcom(arena, 51, 20, 20);
        Xcom(arena, 52, 20, 21).Status = BattleUnitStatus.Unconscious;
        Xcom(arena, 53, 20, 22).Status = BattleUnitStatus.Dead;
        Xcom(arena, 54, 20, 23).Faction = BattleFaction.Hostile;
        var aborted = Debrief(arena, abort: true);
        // Unconscious and controlled units count as survivors that are not up; the unit in the field is missing.
        Assert.Equal((5, 2, 1, 1, 1, 1), (aborted.PlayersSurvived, aborted.PlayersUnconscious, aborted.PlayersInExitArea, aborted.PlayersInEntryArea, aborted.PlayersMissing, aborted.DeadSoldiers));

        var won = Areas();
        Xcom(won, 51, 20, 20);
        var counted = Debrief(won);
        Assert.Equal((2, 0, 0, 1, 0, 0), (counted.PlayersSurvived, counted.PlayersUnconscious, counted.PlayersInExitArea, counted.PlayersInEntryArea, counted.PlayersMissing, counted.DeadSoldiers));
    }

    [Fact]
    public void WhenEverySurvivorIsUnconsciousTheAliensTakeThemAndNoneSurvives()
    {
        var arena = Areas();
        arena.Soldier.Status = BattleUnitStatus.Unconscious;
        var second = Xcom(arena, 50, 12, 12);
        second.Status = BattleUnitStatus.Unconscious;
        var debriefing = Debrief(arena);
        Assert.Equal((0, 2), (debriefing.PlayersSurvived, debriefing.PlayersUnconscious));
        Assert.Equal([BattleUnitStatus.Dead, BattleUnitStatus.Dead], [arena.Soldier.Status, second.Status]);
        // The UFO of the landing takes off: nobody secured it.
        Assert.Equal(5, Ufo(arena).SecondsRemaining);

        // The missing are survivors too, so an abort with one conscious soldier in the field and the rest unconscious keeps the unconscious from dying.
        var missing = Areas();
        missing.Soldier.Status = BattleUnitStatus.Unconscious;
        Xcom(missing, 50, 20, 20);
        var aborted = Debrief(missing, abort: true);
        Assert.Equal((1, 1, 1), (aborted.PlayersSurvived, aborted.PlayersUnconscious, aborted.PlayersMissing));
        Assert.Equal(BattleUnitStatus.Dead, missing.Soldier.Status);
    }

    [Fact]
    public void TheOnlySurvivorIsTheLoneSurvivorWhenSoldiersDiedAndAnIronManWhenNoneDid()
    {
        var arena = Areas();
        Xcom(arena, 50, 20, 20).Status = BattleUnitStatus.Dead;
        Debrief(arena);
        Assert.True(arena.Soldier.Statistics.LoneSurvivor);
        Assert.False(arena.Soldier.Statistics.IronMan);

        // A survivor that shot a friend is no lone survivor.
        var friendly = Areas();
        Xcom(friendly, 50, 20, 20).Status = BattleUnitStatus.Dead;
        friendly.Soldier.Statistics = friendly.Soldier.Statistics with
        {
            Kills = [.. friendly.Soldier.Statistics.Kills, new BattleUnitKillSnapshot { Faction = (int)BattleFaction.Player }],
        };
        Debrief(friendly);
        Assert.False(friendly.Soldier.Statistics.LoneSurvivor);

        var alone = Areas();
        Debrief(alone);
        Assert.Equal((false, true), (alone.Soldier.Statistics.LoneSurvivor, alone.Soldier.Statistics.IronMan));

        var crowd = Areas();
        Xcom(crowd, 50, 20, 20);
        Debrief(crowd);
        Assert.Equal((false, false), (crowd.Soldier.Statistics.LoneSurvivor, crowd.Soldier.Statistics.IronMan));
    }

    [Theory]
    [InlineData("ABORT_PLAIN", false, false, false)]
    [InlineData("ABORT_EXIT", false, true, false)]
    [InlineData("ABORT_ENTRY", true, false, false)]
    [InlineData("ABORT_EITHER", true, true, false)]
    public void TheEscapeTypeDecidesAnAbortedMissionsSuccessByThePlaceOfTheUnits(string mission, bool entrySucceeds, bool exitSucceeds, bool fieldSucceeds)
    {
        foreach (var ((x, y), expected) in new[] { ((10, 10), entrySucceeds), ((12, 12), exitSucceeds), ((20, 20), fieldSucceeds) })
        {
            var arena = Areas(mission);
            arena.Battle.SetTile(arena.Soldier, At(x, y));
            Assert.Equal(expected, Debrief(arena, abort: true).Success);
        }
    }

    [Fact]
    public void AWonMissionStaysWonUnderAnEntranceEscapeAndLosesItOnlyWhenNobodyIsInTheEntrance()
    {
        // A mission that was not aborted starts successful, but an escape type then decides by the places alone: the entrance escape needs a unit in the entrance.
        var inEntrance = Areas("ABORT_ENTRY");
        Assert.True(Debrief(inEntrance).Success);
        var outside = Areas("ABORT_ENTRY");
        outside.Battle.SetTile(outside.Soldier, At(20, 20));
        Assert.False(Debrief(outside).Success);
        // The exit escape keeps a won mission won.
        var exit = Areas("ABORT_EXIT");
        exit.Battle.SetTile(exit.Soldier, At(20, 20));
        Assert.True(Debrief(exit).Success);
    }

    // ---- the units that are out before the loop and the zombies ----

    [Fact]
    public void AUnitPastItsOutThresholdFallsAtOnceAndDropsItsThingsAndAOneBodyItemPerTile()
    {
        var arena = Areas(rules: static rules => Replaced(rules, "  - type: AMP\n    battleType: 9\n", "  - type: AMP\n    battleType: 9\n  - type: CORPSE\n    battleType: 11\n"));
        var fallen = Xcom(arena, 50, 20, 20);
        var gun = arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GUN"), null);
        gun.OwnerUnitId = fallen.Id;
        gun.Slot = "STR_RIGHT_HAND";
        // The soldier has all its health; the other unit has none and is not out yet.
        fallen.Health = 0;
        var standing = arena.Soldier.Status;
        var items = arena.Battle.Items.Count;
        Debrief(arena);
        Assert.Equal((BattleUnitStatus.Dead, standing), (fallen.Status, arena.Soldier.Status));
        // The gun is on the ground at the unit's tile; one body item names the unit.
        Assert.Equal(At(20, 20), gun.Tile);
        Assert.Null(gun.OwnerUnitId);
        var body = Assert.Single(arena.Battle.Items, item => item.CorpseUnitId == fallen.Id);
        Assert.Equal((At(20, 20), "CORPSE"), (body.Tile, body.ItemType));
        Assert.Equal(items + 1, arena.Battle.Items.Count);
        // A unit that is already out is not touched again.
        Assert.Single(arena.Battle.Items, item => item.CorpseUnitId == fallen.Id);
    }

    [Fact]
    public void AZombieLikeUnitTurnsIntoItsSpawnUnitAndCountsNoKill()
    {
        var arena = Areas();
        var hostile = new BattleUnit(70, BattleFaction.Hostile, BattleController.Ai)
        {
            Stats = arena.Alien.Stats,
            ArmorId = arena.Alien.ArmorId,
            ArmorSize = 1,
            UnitType = arena.Alien.UnitType,
            Health = 100,
            SpawnUnit = "ALIEN",
        };
        arena.Battle.AddUnit(hostile);
        arena.Battle.SetTile(hostile, At(22, 22));
        var units = arena.Battle.Units.Count;
        Debrief(arena);
        // The old unit is dead, killed by the aliens themselves (no kill is counted), and the new one stands in its place on the aliens' side.
        Assert.Equal((BattleUnitStatus.Dead, (int)BattleFaction.Hostile), (hostile.Status, hostile.KilledBy));
        Assert.Equal(units + 1, arena.Battle.Units.Count);
        var spawned = arena.Battle.Units[^1];
        Assert.Equal((BattleFaction.Hostile, At(22, 22)), (spawned.Faction, spawned.Position));

        // A conversion that spawns nothing is skipped (the old unit is dead all the same, ADR 0044).
        var crowded = Areas();
        var zombie = new BattleUnit(70, BattleFaction.Hostile, BattleController.Ai)
        {
            Stats = crowded.Alien.Stats,
            ArmorId = crowded.Alien.ArmorId,
            ArmorSize = 1,
            UnitType = crowded.Alien.UnitType,
            Health = 100,
            SpawnUnit = "ALIEN",
        };
        crowded.Battle.AddUnit(zombie);
        crowded.Battle.SetTile(zombie, At(22, 22));
        // Its spawn unit covers two by two tiles and a soldier stands on one of them: nothing is spawned.
        zombie.SpawnUnit = "VEHICLE";
        Xcom(crowded, 71, 23, 22);
        var count = crowded.Battle.Units.Count;
        Debrief(crowded);
        Assert.Equal((count, BattleUnitStatus.Dead, (int)BattleFaction.Hostile), (crowded.Battle.Units.Count, zombie.Status, zombie.KilledBy));
    }

    // ---- the units that are out before the loop: the untested branches ----

    private static BattleUnit Hostile(Arena arena, int id, string spawn = "ALIEN", int size = 1) => new(id, BattleFaction.Hostile, BattleController.Ai)
    {
        Stats = arena.Alien.Stats,
        ArmorId = arena.Alien.ArmorId,
        ArmorSize = size,
        UnitType = arena.Alien.UnitType,
        Health = 100,
        SpawnUnit = spawn,
    };

    [Fact]
    public void AnIgnoredUnitStunnedPastItsHealthCountsAsUnconsciousAndOneNotStunnedDoesNot()
    {
        foreach (var (stun, unconscious) in new[] { (200, 1), (0, 0) })
        {
            var arena = Areas();
            var ignored = Xcom(arena, 50, 20, 20);
            ignored.Status = BattleUnitStatus.IgnoreMe;
            ignored.StunLevel = stun;
            var debriefing = Debrief(arena);
            Assert.Equal((2, unconscious), (debriefing.PlayersSurvived, debriefing.PlayersUnconscious));
        }
    }

    [Fact]
    public void AUnitPastItsThresholdWithHealthLeftBecomesUnconsciousAndCountsAsSuch()
    {
        var arena = Areas();
        var stunned = Xcom(arena, 50, 20, 20);
        stunned.Health = 10;
        stunned.StunLevel = 10;
        Assert.False(stunned.IsOut);
        var debriefing = Debrief(arena);
        Assert.Equal(BattleUnitStatus.Unconscious, stunned.Status);
        Assert.Equal((2, 1), (debriefing.PlayersSurvived, debriefing.PlayersUnconscious));
    }

    [Fact]
    public void AUnitOnNoTileLeavesItsBodyWithNoPlaceAndABigUnitWithTooFewCorpsesLeavesFewerBodies()
    {
        var rules = static (string text) => Replaced(text, "  - type: AMP\n    battleType: 9\n", "  - type: AMP\n    battleType: 9\n  - type: CORPSE\n    battleType: 11\n");
        var arena = Areas(rules: rules);
        var lost = Hostile(arena, 60, spawn: "");
        lost.Faction = BattleFaction.Player;
        lost.Health = 0;
        arena.Battle.AddUnit(lost);
        Assert.Null(lost.Position);
        var items = arena.Battle.Items.Count;
        Debrief(arena);
        Assert.Equal(BattleUnitStatus.Dead, lost.Status);
        // One body item names the unit, though no tile holds it.
        var body = Assert.Single(arena.Battle.Items, item => item.CorpseUnitId == lost.Id);
        Assert.Null(body.Tile);
        Assert.Equal(items + 1, arena.Battle.Items.Count);

        // The armor lists fewer corpses than the unit has tile parts: the reference would crash, the port leaves the bodies it can (ADR 0041).
        var big = Areas(rules: rules);
        var wide = Hostile(big, 61, spawn: "", size: 2);
        big.Battle.AddUnit(wide);
        big.Battle.SetTile(wide, At(20, 20));
        wide.Health = 0;
        var corpses = big.Battle.Items.Count;
        Debrief(big);
        Assert.Equal(BattleUnitStatus.Dead, wide.Status);
        Assert.InRange(big.Battle.Items.Count(item => item.CorpseUnitId == wide.Id), 0, 3);
        Assert.True(big.Battle.Items.Count >= corpses);
    }

    [Fact]
    public void AZombieOfAPreviousStageBecomesAUnitOnNoTileWithTheOldFaction()
    {
        var arena = Areas();
        var zombie = Hostile(arena, 70);
        arena.Battle.AddUnit(zombie);
        arena.Battle.SetTile(zombie, At(22, 22));
        zombie.Status = BattleUnitStatus.IgnoreMe;
        zombie.Faction = BattleFaction.Player;
        var units = arena.Battle.Units.Count;
        Debrief(arena);
        Assert.Equal(units + 1, arena.Battle.Units.Count);
        var spawned = arena.Battle.Units[^1];
        Assert.Equal((BattleFaction.Player, null), (spawned.Faction, spawned.Position));
        Assert.Equal((int)BattleFaction.Hostile, zombie.KilledBy);
    }

    // ---- the refusals the debriefing adds ----

    private static string? RefusedBy(Arena arena)
    {
        if (BattleDebriefing.Refusal(arena.Campaign, arena.Battle) is not { } reason) return null;
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, reason.Code);
        return reason.Text;
    }

    /// <summary>The craft carries two weapons whose speed bonuses overflow together, bound for what <paramref name="destination"/> gives (null keeps its own).</summary>
    private static Func<CampaignSnapshot, CampaignSnapshot> WithExcessWeapon(string craftRule, Func<CampaignSnapshot, WorldTargetReference?> destination) => snapshot =>
        snapshot.WithCraft(craftRule, craft => craft with
        {
            Logistics = craft.Logistics! with { Weapons = [new CraftWeaponSnapshot("SPEED_EXCESS", 0), new CraftWeaponSnapshot("SPEED_EXCESS", 0)], Destination = destination(snapshot) ?? craft.Logistics.Destination },
        });

    /// <summary>The interceptor of the fixture has no weapon slots; here it has the two that its weapons need.</summary>
    private static string WithInterceptorSlots(string rules) =>
        Replaced(rules, "crafts:\n", "crafts:\n  - type: INTERCEPTOR\n    weapons: 2\n");

    [Fact]
    public void ACraftWhoseSpeedCannotBeWorkedOutRefusesOnlyWhenTheDebriefingSendsItHome()
    {
        // The craft in the battle (the ship), and one bound for the battle's UFO, are sent home: their speed matters.
        Assert.Contains("speed", RefusedBy(Landed(adjust: WithExcessWeapon("SHIP", static _ => null)))!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("speed", RefusedBy(Landed(rules: WithInterceptorSlots, adjust: WithExcessWeapon("INTERCEPTOR", static snapshot => UfoTarget(snapshot.World.Ufos[0]))))!,
            StringComparison.OrdinalIgnoreCase);
        // A craft bound for another craft that is not in the battle, or one that is docked, is left alone.
        Assert.Null(RefusedBy(Landed(rules: WithInterceptorSlots, adjust: WithExcessWeapon("INTERCEPTOR", static snapshot =>
            new WorldTargetReference(WorldTargetKind.Craft, "CARRIER", 1, snapshot.World.Ufos[0].Longitude, snapshot.World.Ufos[0].Latitude)))));
        Assert.Null(RefusedBy(Landed(rules: WithInterceptorSlots, adjust: WithExcessWeapon("INTERCEPTOR", static snapshot => WorldTargetReference.ForWaypoint(0, new WorldPosition(1.0, 0.5))))));
    }

    [Theory]
    [InlineData("craft")]
    [InlineData("site")]
    [InlineData("alienBase")]
    public void ACraftBoundForTheBattlesCraftSiteOrAlienBaseIsSentHomeSoItsSpeedMustBeKnown(string target)
    {
        var arena = target switch
        {
            "craft" => Landed(rules: WithInterceptorSlots, adjust: WithExcessWeapon("INTERCEPTOR", static snapshot => new WorldTargetReference(WorldTargetKind.Craft, "SHIP", 1, snapshot.World.Ufos[0].Longitude, snapshot.World.Ufos[0].Latitude))),
            "site" => Landed("DEBRIEF_ROWS", Objectives, WithInterceptorSlots, static snapshot => WithExcessWeapon("INTERCEPTOR", SiteTarget)(WaitingSite(snapshot))),
            _ => AtAlienBase("DEBRIEF_ROWS", WithInterceptorSlots, static snapshot => WithExcessWeapon("INTERCEPTOR", static placed =>
                new WorldTargetReference(WorldTargetKind.AlienBase, "STR_ALIEN_BASE", 5, placed.World.AlienBases[0].Longitude, placed.World.AlienBases[0].Latitude))(snapshot)),
        };
        Assert.Contains("speed", RefusedBy(arena)!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ADeletedUfoWhoseMissionHasNoLiveCountLeftRefusesAndALandedOneThatTakesOffDoesNot()
    {
        static Func<CampaignSnapshot, CampaignSnapshot> NoLive(bool crashed) => snapshot => snapshot with
        {
            World = snapshot.World with
            {
                Missions = [snapshot.World.Missions[0] with { LiveUfos = 0 }],
                Ufos = [crashed ? snapshot.World.Ufos[0] with { Status = UfoStatus.Crashed, CrashId = 3, Altitude = WorldAltitudes.Ground } : snapshot.World.Ufos[0]],
            },
        };
        Assert.Contains("live count", RefusedBy(Landed(adjust: NoLive(crashed: true)))!, StringComparison.Ordinal);
        Assert.Contains("live count", RefusedBy(Landed(adjust: NoLive(crashed: false)))!, StringComparison.Ordinal);
        // After an abort the landed UFO only takes off.
        var aborted = Landed(adjust: NoLive(crashed: false));
        aborted.Battle.AbortMission();
        Assert.Null(RefusedBy(aborted));
    }

    private static Func<CampaignSnapshot, CampaignSnapshot> UnforecastableLoss() => snapshot => snapshot with
    {
        World = snapshot.World with { Ufos = [snapshot.World.Ufos[0] with { MissionWaveNumber = 9 }] },
    };

    private static string WithRetaliation(string rules) => rules + Retaliation;

    [Fact]
    public void ALostLandedUfoWhoseRetaliationCannotStartRefusesButNotAfterAnAbortWithNoSurvivorOrBeforeTheFirstMonth()
    {
        // The UFO names a wave its mission does not have: the damage's interrupt roll cannot be worked out.
        var arena = Landed(rules: WithRetaliation, adjust: UnforecastableLoss());
        var state = arena.Campaign.Capture().RandomState;
        Assert.Contains("wave is not defined", RefusedBy(arena)!, StringComparison.Ordinal);
        Assert.Equal(state, arena.Campaign.Capture().RandomState);

        // The reference reaches the retaliation only for a landed UFO that was not left by an abort or by the defeat, in a campaign past its first month.
        var aborted = Landed(rules: WithRetaliation, adjust: UnforecastableLoss());
        aborted.Battle.AbortMission();
        Assert.Null(RefusedBy(aborted));
        var defeated = Landed(rules: WithRetaliation, adjust: UnforecastableLoss());
        defeated.Soldier.Status = BattleUnitStatus.Unconscious;
        Assert.Null(RefusedBy(defeated));
        // Before the first month (a month of -1 cannot start a battle, so the campaign is restored with it afterwards) there is no retaliation.
        var early = Landed(rules: WithRetaliation, adjust: UnforecastableLoss());
        var restored = CampaignState.Restore(early.Campaign.Capture() with { MonthsPassed = -1 }, early.Campaign.Content, new SplitMix64RandomSource(3),
            BattleScenario.TerrainFiles(WithAreas));
        Assert.Null(BattleDebriefing.Refusal(restored, early.Battle));
        var crashed = Landed(rules: WithRetaliation, adjust: snapshot => UnforecastableLoss()(snapshot) with
        {
            World = UnforecastableLoss()(snapshot).World with { Ufos = [snapshot.World.Ufos[0] with { Status = UfoStatus.Crashed, CrashId = 3, Altitude = WorldAltitudes.Ground, MissionWaveNumber = 9 }] },
        });
        Assert.Null(RefusedBy(crashed));
    }

    [Fact]
    public void ALostLandedUfoWhoseRetaliationsRegionLeadsToAnUndefinedOneRefusesTheDebriefingOnlyForAnOperationBase()
    {
        const string Undefined = "\nregions:\n  - type: REGION\n    missionRegion: MISSING\n";
        // AlienMission::start throws where it makes or looks for the operation base.
        var based = Landed(rules: static rules => rules + Replaced(Retaliation, "    retaliationOdds: 100\n",
            "    retaliationOdds: 100\n  - type: MISSION_RETALIATION\n    operationType: 2\n    operationBaseType: ALIEN_BASE_DEPLOY\n    operationSpawnZone: 0\n") + Undefined);
        Assert.Equal("A retaliation region's mission region is not defined.", RefusedBy(based));
        // A mission without one begins, and the battle is over: a refusal would leave it no end. It begins as AlienMission::load leaves it.
        var arena = Landed(rules: static rules => WithRetaliation(rules) + Undefined);
        Assert.Null(RefusedBy(arena));
        Debrief(arena);
        var mission = Assert.Single(arena.Campaign.Capture().World.Missions, static mission => mission.RuleId == "MISSION_RETALIATION");
        Assert.Equal((true, arena.Campaign.Content.RuntimeRules.Regions.Rules[0].Id), (mission.Interrupted, mission.RegionId));
    }

    [Fact]
    public void ALandedUfoBeforeTheFirstMonthRecordsNoRaceAndTriggersNoRetaliation()
    {
        // A month of -1 cannot start a battle, so the campaign is restored with it afterwards (DebriefingState.cpp:1341-1358: the race and the retaliation need a month).
        var early = Landed(rules: WithRetaliation);
        var restored = CampaignState.Restore(early.Campaign.Capture() with { MonthsPassed = -1 }, early.Campaign.Content, new SplitMix64RandomSource(3),
            BattleScenario.TerrainFiles(WithAreas));
        var battle = BattleScenario.Battle(restored);
        Assert.Null(BattleDebriefing.Refusal(restored, battle));
        var start = restored.Capture().RandomState;
        var debriefing = BattleDebriefing.PrepareToUnits(restored, battle);
        Assert.Equal(("STR_UNKNOWN", start), (debriefing.Mission.AlienRace, restored.Capture().RandomState));
        Assert.Empty(restored.Capture().World.Ufos);
    }

    [Fact]
    public void TheRetaliationDrawsTheOddsFirstThenTheRegionAndTheRegionFollowsTheSecondDraw()
    {
        // Half the time the retaliation falls on the UFO's mission region (REGION_FAR), else on the craft base's region.
        var seen = new HashSet<string>();
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var arena = Landed(rules: static rules => rules + Retaliation.Replace("[100, 100, 100, 100, 100]", "[50, 50, 50, 50, 50]", StringComparison.Ordinal) +
                "\nregions:\n  - type: REGION_FAR\n    areas: [[40, 50, -20, 20]]\n    regionWeight: 0\n", adjust: snapshot => snapshot with
                {
                    RandomState = seed,
                    World = snapshot.World with { Missions = [snapshot.World.Missions[0] with { RegionId = "REGION_FAR" }] },
                });
            var start = arena.Campaign.Capture().RandomState;
            Debrief(arena);
            var replay = new SplitMix64RandomSource(start);
            Assert.True(replay.NextExclusive(100) < 100);
            var expected = replay.NextExclusive(100) < 50 ? "REGION_FAR" : "REGION";
            Assert.Equal(expected, Assert.Single(arena.Campaign.Capture().World.Missions, static mission => mission.RuleId == "MISSION_RETALIATION").RegionId);
            seen.Add(expected);
        }
        Assert.Equal(2, seen.Count);
    }

    // ---- the rest of the plan's S3 list ----

    [Fact]
    public void ALostBaseDefenseKeepsTheBaseForTheLaterPartsAndALostOneRecordsNoSurvivor()
    {
        var (campaign, battle) = Defended(DefendedBase);
        foreach (var unit in battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Player)) unit.Status = BattleUnitStatus.Dead;
        Assert.Null(BattleDebriefing.Refusal(campaign, battle));
        var debriefing = BattleDebriefing.PrepareToUnits(campaign, battle);
        // The lost battle's destruction of the base is S5b's; the part so far records the defense with nobody left.
        Assert.Equal((true, false, 0, false), (debriefing.Site.BaseDefense, debriefing.Aborted, debriefing.PlayersSurvived, debriefing.DestroyBase));
        Assert.False(Assert.Single(campaign.Capture().Bases).InBattlescape);
    }

    [Fact]
    public void ACrashedUfoNoLongerStopsTheWorldsTickOnceItsDebriefingRemovedIt()
    {
        var arena = Landed(adjust: static snapshot => snapshot with
        {
            World = snapshot.World with { Ufos = [snapshot.World.Ufos[0] with { Status = UfoStatus.Crashed, CrashId = 3, Altitude = WorldAltitudes.Ground }] },
        });
        Debrief(arena);
        Assert.Empty(arena.Campaign.Capture().World.Ufos);
        // The battle's own block aside (S7 ends the battle), the world's tick goes on with the crashed UFO gone.
        var restored = CampaignState.Restore(arena.Campaign.Capture() with { Battle = null }, arena.Campaign.Content, new SplitMix64RandomSource(3),
            BattleScenario.TerrainFiles(WithAreas));
        StrategicWorldTestSupport.AdvanceUnblocked(restored, 1);
    }

    // ---- the refusals ----

    [Fact]
    public void AnIronManGameWithNoBaseOrCraftInTheBattleIsRefusedBeforeAnyChange()
    {
        var arena = Landed();
        var snapshot = arena.Campaign.Capture();
        snapshot = snapshot.WithCraft("SHIP", craft => craft with { Logistics = craft.Logistics! with { InBattlescape = false } });
        var content = arena.Campaign.Content;
        var ordinary = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(3), BattleScenario.TerrainFiles(WithAreas));
        Assert.Null(BattleDebriefing.Refusal(ordinary, arena.Battle));
        var ironman = CampaignState.Restore(snapshot with { Identity = snapshot.Identity with { Ironman = true } }, content, new SplitMix64RandomSource(3),
            BattleScenario.TerrainFiles(WithAreas));
        var reason = BattleDebriefing.Refusal(ironman, arena.Battle);
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, reason!.Code);
        Assert.Contains("no base or craft", reason.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void AHunterWithNoOriginalWaypointRefusesAForcedDebriefingOfABaseDefense()
    {
        var arena = Landed();
        var snapshot = arena.Campaign.Capture();
        var ufo = snapshot.World.Ufos[0];
        var hunter = Hunter(ufo, null);
        snapshot = snapshot with
        {
            Bases = [snapshot.Bases[0] with { InBattlescape = true }, .. snapshot.Bases.Skip(1)],
            World = snapshot.World with { Ufos = [ufo, hunter] },
        };
        var restored = CampaignState.Restore(snapshot, arena.Campaign.Content, new SplitMix64RandomSource(3), BattleScenario.TerrainFiles(WithAreas));
        // stopHuntingXcomCrafts runs for every defended base, so the reference throws on a base that holds as well as on one that is lost.
        var reason = BattleDebriefing.Refusal(restored, arena.Battle);
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, reason!.Code);
        Assert.NotEmpty(reason.Text);
        arena.Battle.AbortMission();
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, BattleDebriefing.Refusal(restored, arena.Battle)!.Code);
    }

    // ---- a base defense ----

    private static (CampaignState Campaign, BattleState Battle) Defended(IReadOnlyList<FacilitySnapshot> facilities) => BattleDebriefingFinishTests.Defended(facilities: facilities);

    internal static readonly FacilitySnapshot[] DefendedBase =
    [
        BaseDefenseMapTests.Facility("XB_LIFT", 1, 1), BaseDefenseMapTests.Facility("XB_STORES", 2, 1), BaseDefenseMapTests.Facility("XB_ROOM", 3, 1),
        BaseDefenseMapTests.Facility("XB_SHELF", 1, 2),
    ];

    [Fact]
    public void ADefendedBaseLosesTheFacilitiesTheModuleMapShowsDemolishedAndThoseCutOffFromTheLift()
    {
        var (campaign, battle) = Defended(DefendedBase);
        Assert.True(Assert.Single(campaign.Capture().Bases).InBattlescape);
        // The stores' block is demolished; the shelf's module stands.
        battle.BaseModules[2][1] = battle.BaseModules[2][1] with { Remaining = 0 };
        Assert.True(battle.BaseModules[1][2].Remaining != 0);
        Assert.Null(BattleDebriefing.Refusal(campaign, battle));
        var debriefing = BattleDebriefing.PrepareToUnits(campaign, battle);
        var owner = Assert.Single(campaign.Capture().Bases);
        // The room behind the stores is cut off from the lift and lost with it.
        Assert.Equal(["XB_LIFT", "XB_SHELF"], owner.Facilities.Select(static facility => facility.RuleId));
        Assert.False(owner.InBattlescape);
        Assert.Equal((true, "STR_BASE", 0, false), (debriefing.Site.BaseDefense, debriefing.Site.Target, debriefing.Site.BaseId, debriefing.DestroyBase));
        Assert.Equal(("UFO_HUNTER", "RACE_A", "REGION"), (debriefing.Site.Ufo, debriefing.Site.AlienRace, debriefing.Mission.Region));
    }

    [Fact]
    public void TheCargoOfACraftInADemolishedHangarSaturatesAFullStock()
    {
        // A finished battle has no other way on than its debriefing, whose recoveries saturate too (ADR 0044).
        var (campaign, battle) = BattleDebriefingFinishTests.Defended(facilities: DefendedBase,
            edit: static rules => BattleTestSupport.Replaced(rules, "  - type: XB_STORES\n", "  - type: XB_STORES\n    crafts: 1\n"),
            adjustBase: static owner => owner with
            {
                Crafts = [.. owner.Crafts.Take(1).Select(static craft => craft with { Logistics = craft.Logistics! with { Items = new Dictionary<string, int> { ["BULKY"] = 2 } } })],
                Soldiers = [.. owner.Soldiers.Select(static soldier => soldier with { Personal = soldier.Personal! with { CraftType = "", CraftId = 0 } })],
                Items = new Dictionary<string, int>(owner.Items) { ["BULKY"] = int.MaxValue - 1 },
            });
        Assert.Single(Assert.Single(campaign.Capture().Bases).Crafts);
        battle.BaseModules[2][1] = battle.BaseModules[2][1] with { Remaining = 0 };
        Assert.Null(BattleDebriefing.Refusal(campaign, battle));
        BattleDebriefing.PrepareToUnits(campaign, battle);
        var owner = Assert.Single(campaign.Capture().Bases);
        Assert.Equal((0, int.MaxValue), (owner.Crafts.Count, owner.Items["BULKY"]));
    }

    [Fact]
    public void ADefenseAbortedLosesTheBaseAndAFacilityWhoseBlockTheSavedMapLacksIsNotDemolished()
    {
        var (campaign, battle) = Defended(DefendedBase);
        battle.AbortMission();
        // A restored save may lack a block's count (or the whole row): such a facility counts as not demolished (ADR 0044).
        battle.BaseModules[2] = [];
        battle.BaseModules[1][1] = battle.BaseModules[1][1] with { Remaining = -1 };
        var debriefing = BattleDebriefing.PrepareToUnits(campaign, battle);
        Assert.Equal(["XB_LIFT", "XB_STORES", "XB_ROOM", "XB_SHELF"], Assert.Single(campaign.Capture().Bases).Facilities.Select(static facility => facility.RuleId));
        Assert.Equal((true, true), (debriefing.DestroyBase, debriefing.Aborted));
    }

    private static Arena WithCustomMission(Arena arena, string custom)
    {
        // The custom mission comes from the request and is init-only; the test sets it the way the generator does.
        typeof(BattleState).GetProperty(nameof(BattleState.AlienCustomMission))!.SetValue(arena.Battle, custom);
        return arena;
    }
}
