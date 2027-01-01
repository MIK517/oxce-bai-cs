using Oxce.Gameplay.Sessions;
using Oxce.Core.Random;
using Oxce.Engine;
using Oxce.Engine.Audio;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Branch 5 S3-S5: open interceptions in a campaign. Each step runs the dogfight engine
/// (<see cref="StrategicDogfightOracleTests"/>) against the craft and UFO state, writes the saved fields
/// back and applies the world consequences of its outcomes. Combat itself is never saved, as in the
/// reference.
/// </summary>
public sealed class StrategicInterceptionTests
{
    private const string Rules = """
        crafts:
          - type: SHIP
            weapons: 2
        craftWeapons:
          - type: DOGFIGHT_CANNON
            launcher: SUPPLY
            clip: BULKY
            ammoMax: 200
            rearmRate: 200
            damage: 10
            range: 10
            accuracy: 25
            reloadCautious: 24
            reloadStandard: 16
            reloadAggressive: 8
            projectileType: 2
            projectileSpeed: 8
          - type: DOGFIGHT_TRACTOR
            launcher: SUPPLY
            range: 20
            tractorBeamPower: 1100
        """;

    internal static (RuntimeContent Content, CampaignState Campaign, CampaignWorld World) Create(int ufoDamage = 0, ulong seed = 7,
        bool tractor = false, int ufoLandId = 0, string shipRules = "", double longitude = 0.4, double latitude = 0.2, int craftDamage = 0,
        string extraRules = "", bool singlePilot = false, int accuracy = 25)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], Rules.Replace("    weapons: 2\n", "    weapons: 2\n" + shipRules, StringComparison.Ordinal)
            .Replace("accuracy: 25", $"accuracy: {accuracy}", StringComparison.Ordinal) + extraRules);
        var snapshot = CreateSnapshot(content, "Interception");
        var ufo = new UfoSnapshot(9, "UFO_SCOUT", 4, "TRAJ_PATROL", 0, longitude, latitude, UfoStatus.Flying, WorldAltitudes.High)
        {
            Id = 3,
            Speed = 1000,
            MissionWaveNumber = 0,
            Detected = true,
            Damage = ufoDamage,
            LandId = ufoLandId,
            Destination = new WorldTargetReference(WorldTargetKind.Waypoint, WorldTargetReference.WaypointType, 0, 1.0, 0.6),
        };
        snapshot = (snapshot with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 0, 5),
            World = snapshot.World with
            {
                Missions = [new AlienMissionSnapshot(4, "MISSION_SCOUT", "REGION", "RACE_A", 1, 0, 1500, 1, -1)],
                Ufos = [ufo],
            },
        }).WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with
            {
                Status = "STR_OUT",
                Fuel = 100,
                Speed = 6000,
                Longitude = longitude,
                Latitude = latitude,
                Damage = craftDamage,
                Weapons = [new CraftWeaponSnapshot("DOGFIGHT_CANNON", 200, false, false),
                    tractor ? new CraftWeaponSnapshot("DOGFIGHT_TRACTOR", 0, false, false) : null],
                Items = new Dictionary<string, int>(),
                Destination = new WorldTargetReference(WorldTargetKind.Ufo, WorldTargetReference.UfoType, 3, longitude, latitude) { UniqueId = 9 },
            },
        });
        if (singlePilot)
        {
            // The first soldier is the ship's only crew member and pilot.
            var owner = snapshot.Bases[0];
            snapshot = snapshot with
            {
                Bases = [owner with
                {
                    Soldiers = [.. owner.Soldiers.Select((soldier, index) => soldier with
                    {
                        Personal = soldier.Personal! with { CraftType = index == 0 ? "SHIP" : "", CraftId = index == 0 ? 1 : 0 },
                    })],
                }, .. snapshot.Bases.Skip(1)],
            };
        }
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(seed));
        var world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;
        return (content, campaign, world);
    }

    internal static int Start(CampaignState campaign, CampaignWorld world)
    {
        var owner = campaign.BaseStates[0];
        var index = owner.Crafts.FindIndex(craft => craft.Logistics?.Status == "STR_OUT");
        return world.StartInterception(owner, index, 9, ufoIsAttacking: false);
    }

    private static CampaignInterception Single(CampaignWorld world) => Assert.Single(world.QueryInterceptions());

    [Fact]
    public void AnAttackingHunterKillerOpensItsWindowNearerWhenItsTargetIsTheCraft()
    {
        // DogfightState.cpp:300-315 compares the UFO's destination with the craft: the target starts at 640 and any other craft 16 further.
        var (content, started, _) = Create();
        var snapshot = started.Capture();
        snapshot = snapshot with
        {
            World = snapshot.World with
            {
                Ufos = [.. snapshot.World.Ufos.Select(ufo => ufo with
                {
                    Hunting = true,
                    Destination = new WorldTargetReference(WorldTargetKind.Craft, "SHIP", 1, 0.4, 0.2),
                })],
            },
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7));
        var world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;
        var owner = campaign.BaseStates[0];
        var index = owner.Crafts.FindIndex(craft => craft.Logistics?.Status == "STR_OUT");
        world.StartInterception(owner, index, 9, ufoIsAttacking: true);
        Assert.Equal((640, true), (Single(world).Distance, Single(world).UfoAttacking));
    }

    [Fact]
    public void AStartedInterceptionApproachesAndFightsInTheChosenMode()
    {
        var (_, campaign, world) = Create();
        var number = Start(campaign, world);
        Assert.Equal(1, number);
        var opened = Single(world);
        Assert.Equal((InterceptionMode.Standoff, 640, 560, false), (opened.Mode, opened.Distance, opened.TargetDistance, opened.UfoAttacking));
        Assert.Equal([InterceptionMode.Standoff, InterceptionMode.Cautious, InterceptionMode.Standard, InterceptionMode.Aggressive,
            InterceptionMode.Disengage], opened.AvailableModes);
        // The constructor drew the escape countdown and stored it on the saved UFO.
        Assert.True(Assert.Single(campaign.Capture().World.Ufos).EscapeCountdown > 0);

        Assert.Equal([new InterceptionAction(1, InterceptionFact.Began)], campaign.Execute(new AdvanceInterceptions()).Events);
        for (var step = 0; step < 9; step++) Assert.Empty(campaign.Execute(new AdvanceInterceptions()).Events);
        Assert.Equal(620, Single(world).Distance);

        Assert.Empty(campaign.Execute(new SetInterceptionMode(number, InterceptionMode.Aggressive)).Events);
        Assert.Equal((InterceptionMode.Aggressive, 64, "STR_AGGRESSIVE_ATTACK"),
            (Single(world).Mode, Single(world).TargetDistance, Single(world).Status));

        // At aggressive range the cannon fires and the ammunition is written back to the craft.
        var told = new List<ICampaignEvent>();
        while (Single(world).Distance > 80) told.AddRange(campaign.Execute(new AdvanceInterceptions()).Events);
        told.AddRange(campaign.Execute(new AdvanceInterceptions()).Events);
        // The rule has no sound, which the step tells; what the forecast of the step did is not told a second time.
        Assert.Equal([new InterceptionAction(1, InterceptionFact.CraftFired)], told);
        var craft = campaign.Capture().Bases[0].Crafts.Single(c => c.Logistics?.Status == "STR_OUT");
        Assert.Equal(199, craft.Logistics!.Weapons[0]!.Ammo);
        Assert.Equal(199, Single(world).Weapons[0].Ammo);
    }

    // Steps the window in aggressive mode until it ends.
    internal static void FightToTheEnd(CampaignState campaign, CampaignWorld world, int number)
    {
        campaign.Execute(new SetInterceptionMode(number, InterceptionMode.Aggressive));
        for (var step = 0; step < 5000; step++)
        {
            var result = campaign.Execute(new AdvanceInterceptions());
            Assert.Empty(result.Events.OfType<CampaignActionBlocked>());
            if (result.Events.OfType<InterceptionEnded>().Any())
            {
                Assert.Empty(world.QueryInterceptions());
                return;
            }
        }
        Assert.Fail("The interception did not end.");
    }

    [Fact]
    public void AScoutShotDownAtSeaIsDestroyedDelaysItsMissionAndTheCraftReturns()
    {
        // One more hit of 5-10 damage crashes the 50-point scout over the ocean, where it cannot survive.
        var (_, campaign, world) = Create(ufoDamage: 24);
        var number = Start(campaign, world);
        FightToTheEnd(campaign, world, number);

        var captured = campaign.Capture();
        var ufo = Assert.Single(captured.World.Ufos);
        Assert.Equal((UfoStatus.Destroyed, 0, 0), (ufo.Status, ufo.Speed, ufo.CrashId));
        // AlienMission::ufoShotDown: wave 1 of 2 is still to come, so it waits 30 * (48..448) seconds longer.
        var mission = captured.World.Missions.Single(m => m.Id == 4);
        Assert.InRange(mission.SpawnCountdown - 1500, 30 * 48, 30 * 448);
        Assert.Equal(0, (mission.SpawnCountdown - 1500) % 30);
        var craft = captured.Bases[0].Crafts.Single(c => c.Logistics?.Status == "STR_OUT").Logistics!;
        Assert.Equal(WorldTargetKind.Base, craft.Destination!.Kind);

        // The next tick removes the UFO and releases its mission's live count.
        campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Empty(campaign.Capture().World.Ufos);
        Assert.Equal(0, campaign.Capture().World.Missions.Single(m => m.Id == 4).LiveUfos);
    }

    [Fact]
    public void AUfoWithNoMissionFightsWithTheRulesStatsAndNotTheUnnamedRacesBonus()
    {
        // Ufo::load adds the mission's race bonus only with a mission (Ufo.cpp:148), so a UFO of a save before the first
        // month has the rule's avoid bonus of 0 in a dogfight, where RuleUfo::getRaceBonus("") would add the unnamed 1000 and
        // no shot would ever hit it. The first hit reaches the mission the UFO does not have (the wave interrupt chance of
        // SetUfoDamage), which the reference dereferences as null and the port stops on.
        var (content, original, _) = Create(ufoDamage: 24,
            extraRules: """

                ufos:
                  - type: UFO_SCOUT
                    raceBonus:
                      "": {avoidBonus: 1000}
                """);
        var snapshot = original.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        var campaign = CampaignState.Restore(snapshot with
        {
            MonthsPassed = -1,
            World = snapshot.World with
            {
                Missions = [],
                Ufos = [ufo with { MissionId = 0, TrajectoryId = "", TrajectoryPoint = 0 }],
            },
        }, content, new SplitMix64RandomSource(7));
        var world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;

        var number = Start(campaign, world);

        var error = Assert.Throws<InvalidOperationException>(() => FightToTheEnd(campaign, world, number));
        Assert.Equal("An intercepted UFO has no mission.", error.Message);
    }

    [Fact]
    public void AShotDownScoutCrashesWithTheNumberAnotherCrashedUfoHoldsAndNothingThrows()
    {
        // A crash number only names the UFO (Ufo.cpp:365-371), so a second crashed UFO holding the counter's next number is
        // no collision: the live step repeats it as the reference does instead of throwing out of Advance.
        var (content, original, _) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0);
        var snapshot = original.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        var other = ufo with
        {
            UniqueId = 10,
            Id = 4,
            Status = UfoStatus.Crashed,
            Altitude = WorldAltitudes.Ground,
            CrashId = 1,
            Detected = false,
            Speed = 0,
            SecondsRemaining = 7200,
            Damage = 0,
            Destination = null,
            Longitude = Degrees(100),
            Latitude = Degrees(40),
        };
        var campaign = CampaignState.Restore(snapshot with { World = snapshot.World with { Ufos = [ufo, other] } }, content,
            new SplitMix64RandomSource(7));
        var world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;
        var number = Start(campaign, world);
        FightToTheEnd(campaign, world, number);

        var after = campaign.Capture();
        Assert.Equal(1, after.World.Ufos.Single(candidate => candidate.UniqueId == 9).CrashId);
        Assert.Equal(1, after.World.Ufos.Single(candidate => candidate.UniqueId == 10).CrashId);
        Assert.Equal(2, after.NextIds["STR_CRASH_SITE"]);
    }

    [Fact]
    public void AScoutShotDownOverLandCrashesWithACrashSiteAndCraftsThatCannotLandGoHome()
    {
        var (content, campaign, world) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0);
        var number = Start(campaign, world);
        FightToTheEnd(campaign, world, number);

        var ufo = Assert.Single(campaign.Capture().World.Ufos);
        Assert.Equal((UfoStatus.Crashed, WorldAltitudes.Ground, 1, 0), (ufo.Status, ufo.Altitude, ufo.CrashId, ufo.Speed));
        Assert.Null(ufo.Destination);
        Assert.InRange(ufo.SecondsRemaining, 24 * 3600, 96 * 3600);
        Assert.Equal(0, ufo.SecondsRemaining % 3600);
        Assert.Equal(2, campaign.Capture().NextIds["STR_CRASH_SITE"]);
        // The crew-less ship cannot land at the crash site and returns to base.
        var craft = campaign.Capture().Bases[0].Crafts.Single(c => c.Logistics?.Status == "STR_OUT").Logistics!;
        Assert.Equal(WorldTargetKind.Base, craft.Destination!.Kind);

        // The crash site survives a reload and keeps counting down. Ufo::load gives the crashed UFO a
        // waypoint at its own position for the destination it no longer has, as the reference does.
        var reloaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(campaign.Capture()), content, 7, "crash.sav").Campaign;
        Assert.Equivalent(ufo with { Destination = WorldTargetReference.ForWaypoint(0, ufo.Position) }, Assert.Single(reloaded.Capture().World.Ufos), strict: true);
        // Its timer runs in time30Minutes: 1:00:05 reaches 1:30 after 359 ticks.
        AdvanceUnblocked(reloaded, 359);
        Assert.Equal(ufo.SecondsRemaining - 1800, Assert.Single(reloaded.Capture().World.Ufos).SecondsRemaining);
    }

    [Fact]
    public void PilotsOfTheWinningCraftGainExperienceRecordedInTheirDiaryAndTodaysCache()
    {
        const string pilotRules = "\nsoldiers:\n  - type: RECRUIT\n    dogfightExperience: {firing: 100, reactions: 100, bravery: 100}\n" +
            "    statCaps: {firing: 100, reactions: 100, bravery: 100}\n";
        var (content, campaign, world) = Create(ufoDamage: 24, shipRules: "    soldiers: 1\n    pilots: 1\n", extraRules: pilotRules,
            singlePilot: true);
        var before = campaign.Capture().Bases[0].Soldiers[0].Personal!;
        var number = Start(campaign, world);
        FightToTheEnd(campaign, world, number);

        var pilot = campaign.Capture().Bases[0].Soldiers[0].Personal!;
        Assert.Equal((before.CurrentStats["firing"] + 1, before.CurrentStats["reactions"] + 1, before.CurrentStats["bravery"] + 10),
            ((int)pilot.CurrentStats["firing"], (int)pilot.CurrentStats["reactions"], (int)pilot.CurrentStats["bravery"]));
        Assert.Equal(new SoldierDogfightExperience(1, 1, 10), pilot.DailyDogfightExperience);
        // SoldierDiary::addUfoShotDown records the UFO's maximum damage.
        Assert.Equal((1, 50), (pilot.UfosShotDownTotal, pilot.UfosDamageTotal));
        Assert.Equal([campaign.Capture().Bases[0].Soldiers[0].Id], campaign.Capture().Bases[0].Crafts.Single(c => c.RuleId == "SHIP").Logistics!.Pilots);

        // The next tick removes the destroyed UFO, whose cleared destination a reload would not keep.
        AdvanceUnblocked(campaign, 1);
        var reloaded = Reload(content, campaign, 7, "pilot.sav");
        Assert.Equal(new SoldierDogfightExperience(1, 1, 10), reloaded.Capture().Bases[0].Soldiers[0].Personal!.DailyDogfightExperience);
        // GeoscapeState::time1Day clears the cache.
        AdvanceUnblocked(reloaded, 23 * 720);
        var cleared = reloaded.Capture().Bases[0].Soldiers[0].Personal!;
        Assert.Equal((SoldierDogfightExperience.None, 1), (cleared.DailyDogfightExperience, cleared.UfosShotDownTotal));
    }

    private const string PilotBonusRules = """

        armors:
          - {type: PILOT_SUIT, isPilotArmor: true, stats: {firing: 50, reactions: 20, bravery: 40}, corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
          - {type: HEAVY_SUIT, stats: {firing: 50, reactions: 20, bravery: 40}, corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
        soldierBonuses:
          - {name: WEAKER, stats: {firing: -500, reactions: -500, bravery: -500}}
          - {name: BETTER, stats: {firing: 10}}
        commendations:
          - {type: MEDAL, criteria: {totalKills: [1]}, soldierBonusTypes: [BETTER]}
        """;

    [Theory]
    [InlineData("ARMOR", "", false, 0, 0, 2)]
    // (55 + 50 - 55) * 40%, (55 + 20 - 55) * 60%, and a bravery of 50 + 40.
    [InlineData("PILOT_SUIT", "", false, 20, 12, 4)]
    // Any other armor counts for the seat alone.
    [InlineData("HEAVY_SUIT", "", false, 0, 0, 2)]
    // No statistic is below 0: -55 * 40% and -55 * 60%.
    [InlineData("ARMOR", "WEAKER", false, -22, -33, 1)]
    // A bonus that two things give counts once.
    [InlineData("ARMOR", "BETTER", true, 4, 0, 2)]
    [InlineData("ARMOR", "", true, 4, 0, 2)]
    public void APilotFightsWithHisStatisticsWithSoldierBonuses(string armor, string bonus, bool medal, int accuracy, int dodge, int approach)
    {
        var (content, created, _) = Create(shipRules: "    soldiers: 1\n    pilots: 1\n", extraRules: PilotBonusRules, singlePilot: true);
        var snapshot = created.Capture();
        var owner = snapshot.Bases[0];
        var stats = new Dictionary<string, short>(owner.Soldiers[0].Personal!.CurrentStats, StringComparer.Ordinal) { ["firing"] = 55, ["reactions"] = 55, ["bravery"] = 50 };
        var pilot = owner.Soldiers[0] with
        {
            Personal = owner.Soldiers[0].Personal! with
            {
                Armor = armor,
                CurrentStats = stats,
                TransformationBonuses = bonus.Length == 0 ? new Dictionary<string, int>() : new Dictionary<string, int> { [bonus] = 1 },
                Commendations = medal ? [new("MEDAL", "NoNoun", 0)] : [],
            },
        };
        var campaign = CampaignState.Restore(snapshot with { Bases = [owner with { Soldiers = [pilot, .. owner.Soldiers.Skip(1)] }, .. snapshot.Bases.Skip(1)] },
            content, new SplitMix64RandomSource(7));
        var world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;
        Start(campaign, world);
        var dogfight = Assert.Single(world.Interceptions);
        Assert.Equal((accuracy, dodge, approach), (dogfight.PilotAccuracyBonus, dogfight.PilotDodgeBonus, dogfight.PilotApproachSpeedModifier));
    }

    [Fact]
    public void ATractorBeamForcesALandingThatKeepsItsLandingId()
    {
        // 1100 power x 200% (small UFO) cancels the scout's 2200 speed: the UFO lands without a new ID.
        var (_, campaign, world) = Create(tractor: true, ufoLandId: 5, longitude: Degrees(10), latitude: 0);
        var number = Start(campaign, world);
        FightToTheEnd(campaign, world, number);
        var ufo = Assert.Single(campaign.Capture().World.Ufos);
        Assert.Equal((UfoStatus.Landed, WorldAltitudes.Ground, 5, 0), (ufo.Status, ufo.Altitude, ufo.LandId, ufo.Speed));
        Assert.InRange(ufo.SecondsRemaining, 30 * 60, 120 * 60);
        Assert.Equal(0, ufo.SecondsRemaining % 60);
        Assert.False(campaign.Capture().NextIds.ContainsKey("STR_LANDING_SITE"));
    }

    [Fact]
    public void ACraftDestroyedInAnInterceptionIsLostOnTheNextTick()
    {
        var (content, campaign, _) = Create(craftDamage: 100);
        var before = campaign.Capture().Bases[0].Crafts.Count;
        campaign.Execute(new AdvanceCampaignTime(1));
        var captured = campaign.Capture();
        Assert.Equal(before - 1, captured.Bases[0].Crafts.Count);
        Assert.DoesNotContain(captured.Bases[0].Crafts, craft => craft.Logistics?.Status == "STR_OUT");
        Assert.Equal(1, captured.World.CraftLostDogfight);
        // Craft::evacuateCrew: with the default 100% survival chance the crew travel home as personnel.
        Assert.DoesNotContain(captured.Bases[0].Soldiers, soldier => soldier.Personal!.CraftType == "SHIP" && soldier.Personal.CraftId == 1);
        Assert.Equal(1, Reload(content, campaign, 7, "lost.sav").Capture().World.CraftLostDogfight);
    }

    [Fact]
    public void TheVehiclesLostCounterIsSavedWithTheWorldAndReloaded()
    {
        // SavedGame::_vehiclesLost (the debriefing's destroyed tanks) is read from the save and written back, as craftLostDogfight is.
        var (content, campaign, _) = Create();
        var snapshot = campaign.Capture();
        Assert.Equal(0, snapshot.World.VehiclesLost);
        var loaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(snapshot with { World = snapshot.World with { VehiclesLost = 3 } }), content, 7, "vehicles.sav").Campaign;
        Assert.Equal(3, loaded.Capture().World.VehiclesLost);
        Assert.Equal(3, Reload(content, loaded, 7, "vehicles-again.sav").Capture().World.VehiclesLost);
    }

    [Fact]
    public void TheCraftLostMissionCounterIsSavedWithTheWorldAndReloaded()
    {
        // SavedGame::_craftLostMission (the debriefing's lost craft) is read from the save and written back, as vehiclesLost is.
        var (content, campaign, _) = Create();
        var snapshot = campaign.Capture();
        Assert.Equal(0, snapshot.World.CraftLostMission);
        var loaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(snapshot with { World = snapshot.World with { CraftLostMission = 2 } }), content, 7, "mission-lost.sav").Campaign;
        Assert.Equal(2, loaded.Capture().World.CraftLostMission);
        Assert.Equal(2, Reload(content, loaded, 7, "mission-lost-again.sav").Capture().World.CraftLostMission);
    }

    [Fact]
    public void TheMissionStatisticsAndTheDiaryGrowthOfADebriefingAreWrittenInTheReferencesFormAndReloaded()
    {
        // MissionStatistics::save and SoldierDiary::save: an entry the save already has is kept as it is, a new one is written in full, and the diary's kill list and mission IDs grow.
        var (content, campaign, _) = Create();
        var first = new MissionStatisticSnapshot(0, "", "STR_REGION_X", "STR_COUNTRY_X", "STR_TERROR_MISSION", "STR_SCOUT", true, 150, 3, false, 0)
        {
            Time = new CampaignTime(3, 14, 5, 2000, 12, 30, 15),
            Rating = "STR_RATING_OK",
            AlienRace = "STR_SECTOID",
        };
        var loaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(campaign.Capture() with { MissionStatistics = [first] }), content, 7, "stats.sav");
        Assert.Equivalent(first, Assert.Single(loaded.Campaign.Capture().MissionStatistics), strict: true);

        var second = new MissionStatisticSnapshot(1, "STR_MISSION_SITE", "STR_REGION_Y", "STR_COUNTRY_Y", "STR_ALIEN_BASE_ASSAULT", "NO_UFO", false, -40, 12, true, 25)
        {
            MarkerId = 6,
            Time = new CampaignTime(5, 2, 6, 2000, 1, 2, 3),
            Rating = "STR_RATING_POOR",
            AlienRace = "STR_MUTON",
            InjuryList = new Dictionary<int, int> { [9] = 4, [2] = 11 },
        };
        loaded.Campaign.AddMissionStatistics(second);
        var soldierId = loaded.Campaign.Capture().Bases[0].Soldiers[0].Id;
        var kill = new SoldierKill("STR_ROOKIE", "STR_SECTOID", "STR_RIFLE", "STR_CLIP", 6, 1, 1, 301, 2, 1) { Type = "STR_SECTOID_SOLDIER", Id = 12 };
        loaded.Campaign.ChangeSoldier(soldierId, personal => personal with
        {
            Diary = (personal.Diary with { Kills = [.. personal.Diary.Kills, kill], MissionIds = [.. personal.Diary.MissionIds, 1] }).WithCounter("martyrKillsTotal", 3),
        });
        var snapshot = loaded.Campaign.Capture();
        var text = OxceSaveAdapter.EmitLoadedCampaign(snapshot, loaded.Source);
        Assert.Contains("injuryList", text, StringComparison.Ordinal);
        var again = TestFixtures.LoadLogisticsSave(text, content, 7, "stats-again.sav").Campaign.Capture();
        Assert.Equivalent(snapshot.MissionStatistics, again.MissionStatistics, strict: true);
        Assert.Equal(snapshot.Bases[0].Soldiers[0].Personal!.Diary.Kills, again.Bases[0].Soldiers[0].Personal!.Diary.Kills);
        Assert.Equal([1], again.Bases[0].Soldiers[0].Personal!.Diary.MissionIds);
        Assert.Equal(3, again.Bases[0].Soldiers[0].Personal!.Diary.Counter("martyrKillsTotal"));
        // A new campaign's save (no source) writes the same entries.
        Assert.Equivalent(snapshot.MissionStatistics, TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(snapshot), content, 7, "stats-new.sav").Campaign.Capture().MissionStatistics, strict: true);
    }

    [Fact]
    public void CrewWhoFailTheEvacuationRollDieWithTheCraftAndJoinTheMemorial()
    {
        // Craft::evacuateCrew with a 0% survival chance, then SavedGame::killSoldier for the crew left aboard.
        var (content, campaign, _) = Create(craftDamage: 100, singlePilot: true, extraRules: """

            crewEmergencyEvacuationSurvivalChance: 0
            pilotsEmergencyEvacuationSurvivalChance: 0

            """);
        var crew = campaign.Capture().Bases[0].Soldiers.Single(soldier => soldier.Personal!.CraftType == "SHIP");
        var time = campaign.Capture().Time;
        AdvanceUnblocked(campaign, 1);
        var captured = campaign.Capture();
        Assert.DoesNotContain(captured.Bases[0].Soldiers, soldier => soldier.Id == crew.Id);
        Assert.DoesNotContain(captured.Bases[0].Transfers, transfer => transfer.Soldier?.Id == crew.Id);
        var dead = Assert.Single(captured.DeadSoldiers);
        Assert.Equal(crew.Id, dead.Soldier.Id);
        Assert.NotEqual(time, dead.DiedAt);
        Assert.Equal(("", 0, false, 0, 0), (dead.Soldier.Personal!.CraftType, dead.Soldier.Personal.CraftId, dead.Soldier.Personal.Training,
            dead.Soldier.Personal.HealthMissing, dead.Soldier.Personal.Recovery));
        // The memorial survives a reload with the death time.
        Assert.Equivalent(captured.DeadSoldiers, Reload(content, campaign, 7, "memorial.sav").Capture().DeadSoldiers, strict: true);
    }

    [Fact]
    public void DisengagingReturnsTheCraftToBaseAndEndsTheInterception()
    {
        var (_, campaign, world) = Create();
        var number = Start(campaign, world);
        Assert.Empty(campaign.Execute(new SetInterceptionMode(number, InterceptionMode.Disengage)).Events);
        Assert.Equal(800, Single(world).TargetDistance);

        CampaignCommandResult result;
        do result = campaign.Execute(new AdvanceInterceptions());
        while (!result.Events.OfType<InterceptionEnded>().Any());

        Assert.Equal(new InterceptionEnded(number, campaign.Capture().Bases[0].Id, "SHIP", 1, 9), result.Events[^1]);
        Assert.Empty(world.QueryInterceptions());
        var state = campaign.Capture().Bases[0].Crafts.Single(c => c.Logistics?.Status == "STR_OUT").Logistics!;
        Assert.Equal(WorldTargetKind.Base, state.Destination!.Kind);
        Assert.Equal(0, state.InterceptionOrder);
    }

    [Fact]
    public void AShadowCopyKeepsAMinimizedInterceptionAndTimeRunsTheSameStaged()
    {
        // Branch 6 S2 (ADR 0035): interceptions are transient; a staged tick's shadow must see them, because
        // ten-minute hunting reads which crafts are in a dogfight.
        var (_, campaign, world) = Create();
        var number = Start(campaign, world);
        Assert.Empty(campaign.Execute(new MinimizeInterception(number)).Events);

        var shadow = campaign.CreateShadow();
        Assert.Equivalent(world.QueryInterceptions(), shadow.GetQuery<ICampaignInterceptionQuery>()!.QueryInterceptions(), strict: true);

        var (_, direct, directWorld) = Create();
        Assert.Empty(direct.Execute(new MinimizeInterception(Start(direct, directWorld))).Events);
        var previous = CampaignState.StageEveryTick;
        try
        {
            CampaignState.StageEveryTick = false;
            var expected = Direct(() => direct.Execute(new AdvanceCampaignTime(240)));
            CampaignState.StageEveryTick = true;
            var actual = campaign.Execute(new AdvanceCampaignTime(240));
            Assert.Equal(expected.Events.Select(static e => e.ToString()), actual.Events.Select(static e => e.ToString()));
        }
        finally { CampaignState.StageEveryTick = previous; }
        AssertSameState(direct.Capture(), campaign.Capture());
        Assert.Equivalent(directWorld.QueryInterceptions(), world.QueryInterceptions(), strict: true);
    }

    [Fact]
    public void MinimizeWorksOnlyAtStandoffAndAWeaponToggleIsRememberedWhenTheOptionIsOn()
    {
        var (_, campaign, world) = Create();
        var number = Start(campaign, world);
        Assert.Empty(campaign.Execute(new MinimizeInterception(number)).Events);
        Assert.True(Single(world).Minimized);
        Assert.NotEmpty(campaign.Execute(new SetInterceptionMode(number, InterceptionMode.Aggressive)).Events);
        // A minimized window does not move: GeoscapeState lets time run instead.
        campaign.Execute(new AdvanceInterceptions());
        Assert.Equal(640, Single(world).Distance);
        Assert.Empty(campaign.Execute(new RestoreInterception(number)).Events);

        campaign.Execute(new SetInterceptionMode(number, InterceptionMode.Aggressive));
        for (var step = 0; step < 50; step++) campaign.Execute(new AdvanceInterceptions());
        Assert.Empty(campaign.Execute(new MinimizeInterception(number)).Events);
        Assert.False(Single(world).Minimized);
        Assert.Equal("STR_MINIMISE_AT_STANDOFF_RANGE_ONLY", Single(world).Status);

        Assert.Empty(campaign.Execute(new ToggleInterceptionWeapon(number, 0)).Events);
        Assert.False(Single(world).Weapons[0].Enabled);
        Assert.False(campaign.Capture().Bases[0].Crafts.Single(c => c.Logistics?.Status == "STR_OUT").Logistics!.Weapons[0]!.Disabled);
        Assert.NotEmpty(campaign.Execute(new ToggleInterceptionWeapon(number, 1)).Events);
    }

    [Fact]
    public void RememberedWeaponTogglesPersistAndAReloadDropsTheInterception()
    {
        var (content, campaign, world) = Create();
        var snapshot = campaign.Capture() with { Options = campaign.Options with { RememberDisabledCraftWeapons = true } };
        campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7));
        world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;
        var number = Start(campaign, world);
        campaign.Execute(new ToggleInterceptionWeapon(number, 0));
        for (var step = 0; step < 5; step++) campaign.Execute(new AdvanceInterceptions());

        var reloaded = Reload(content, campaign, 7, "interception.sav");
        Assert.Empty(reloaded.GetQuery<ICampaignInterceptionQuery>()!.QueryInterceptions());
        var ufo = Assert.Single(reloaded.Capture().World.Ufos);
        Assert.Equal(Assert.Single(campaign.Capture().World.Ufos).EscapeCountdown, ufo.EscapeCountdown);
        Assert.True(reloaded.Capture().Bases[0].Crafts.Single(c => c.Logistics?.Status == "STR_OUT").Logistics!.Weapons[0]!.Disabled);
    }

    [Fact]
    public void TimeRunsOnlyWhileEveryInterceptionIsMinimized()
    {
        var (_, campaign, world) = Create();
        var number = Start(campaign, world);
        AssertTimeBlocked(campaign, WorldCommandReasons.InterceptionsOpen);
        Assert.Empty(campaign.Execute(new MinimizeInterception(number)).Events);
        AdvanceOne(campaign);
        Assert.Empty(campaign.Execute(new RestoreInterception(number)).Events);
        AssertTimeBlocked(campaign, WorldCommandReasons.InterceptionsOpen);
    }

    // A detection script that returns what it is given: the half-hour tick is promoted, and plays as the unscripted tick run directly.
    private const string IdentityDetectionScript =
        "\nufos:\n  - type: UFO_SCOUT\n    scripts:\n      detectUfoFromBase: |\n        return detection_type detection_chance;\n";

    // From 1:00:05, the tick before the half hour (1:29:55) and the half hour's own.
    private const int TicksBeforeTheHalfHour = 358;

    [Fact]
    public void AHalfHourIsPromotedWhileAMinimizedInterceptionIsOpenAndPlaysAsTheDirectTick()
    {
        // Branch audit X-H2: with every dogfight minimized the reference's timer runs (GeoscapeState.cpp:778-786), so a promoted
        // tick runs on a shadow with copies of the windows and is adopted.
        var (_, marked, markedWorld) = Create(extraRules: IdentityDetectionScript);
        var (_, plain, plainWorld) = Create();
        Assert.Empty(marked.Execute(new MinimizeInterception(Start(marked, markedWorld))).Events);
        Assert.Empty(plain.Execute(new MinimizeInterception(Start(plain, plainWorld))).Events);
        for (var tick = 0; tick < TicksBeforeTheHalfHour + 20; tick++)
        {
            var promoted = CampaignState.PromotedTicks;
            var expected = Direct(() => plain.Execute(new AdvanceCampaignTime(1)));
            var actual = marked.Execute(new AdvanceCampaignTime(1));
            Assert.Empty(actual.Events.OfType<CampaignActionBlocked>());
            Assert.Equal(expected.Events.Select(static e => e.ToString()), actual.Events.Select(static e => e.ToString()));
            if (tick == TicksBeforeTheHalfHour) Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
        }
        AssertSameState(plain.Capture(), marked.Capture());
        Assert.Equivalent(plainWorld.QueryInterceptions(), markedWorld.QueryInterceptions(), strict: true);
        // The adopted windows step against the campaign's own world.
        Assert.Empty(marked.Execute(new RestoreInterception(Single(markedWorld).Number)).Events);
        Assert.Empty(plain.Execute(new RestoreInterception(Single(plainWorld).Number)).Events);
        marked.Execute(new AdvanceInterceptions());
        plain.Execute(new AdvanceInterceptions());
        Assert.Equivalent(plainWorld.QueryInterceptions(), markedWorld.QueryInterceptions(), strict: true);
        AssertSameState(plain.Capture(), marked.Capture());
    }

    [Fact]
    public void ATickIsPromotedWhileAShotDownUfoWithoutADestinationLiesAtItsCrashSite()
    {
        // DogfightState's setDestination(0): the live UFO has no destination until a load gives it one. The shadow's validation
        // refused it, so a campaign whose half-hour ticks are all promoted (Rosigma) stood still from the first crash to a load.
        var (_, marked, markedWorld) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0, extraRules: IdentityDetectionScript);
        var (_, plain, plainWorld) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0);
        FightToTheEnd(marked, markedWorld, Start(marked, markedWorld));
        FightToTheEnd(plain, plainWorld, Start(plain, plainWorld));
        var crashed = Assert.Single(marked.Capture().World.Ufos);
        Assert.Equal((UfoStatus.Crashed, (WorldTargetReference?)null), (crashed.Status, crashed.Destination));
        // The promoted ticks counted below are the hour's ten-minute boundaries, by the game's level.
        CampaignState.StageEveryTick = false;
        var promoted = CampaignState.PromotedTicks;

        AdvanceUnblocked(marked, 720);
        Direct(() => AdvanceUnblocked(plain, 720));

        Assert.Equal(promoted + 6, CampaignState.PromotedTicks);
        Assert.Equal(crashed.SecondsRemaining - 3600, Assert.Single(marked.Capture().World.Ufos).SecondsRemaining);
        AssertSameState(plain.Capture(), marked.Capture());
    }

    [Fact]
    public void ANewShadowIsComparedWithTheCampaignAsItIsAndNotAsALoadWouldMakeIt()
    {
        // What a load changes is lost on both sides if both are loaded first. A shot down UFO without a destination gets one from a
        // load, so a copy that only restores the snapshot, without the live state that a save drops, must be found different.
        var (content, campaign, world) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0);
        FightToTheEnd(campaign, world, Start(campaign, world));
        var snapshot = campaign.Capture();
        Assert.Null(Assert.Single(snapshot.World.Ufos).Destination);
        CampaignState.ComparedShadows = int.MaxValue;
        var compared = CampaignState.ShadowComparisons;

        campaign.VerifyNewShadow(campaign.CreateShadow());
        var restored = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(snapshot.RandomState));
        var error = Assert.Throws<InvalidOperationException>(() => campaign.VerifyNewShadow(restored));

        Assert.StartsWith("The campaign differs from a new shadow copy", error.Message, StringComparison.Ordinal);
        Assert.Equal(compared + 2, CampaignState.ShadowComparisons);
    }

    [Fact]
    public void AShadowsInterceptionsAreCopiesWhoseStepsLeaveTheCampaignsAlone()
    {
        // Branch audit X-H2: a promoted tick's five-second levels step the shadow's windows, its craft and its UFO; a refused tick
        // must leave the campaign's as they were, and an adopted one hands the shadow's over bound to the campaign.
        var (_, campaign, world) = Create();
        var number = Start(campaign, world);
        var interceptions = world.QueryInterceptions();
        var before = campaign.Capture();
        var shadow = campaign.CreateShadow();
        var shadowWorld = (CampaignWorld)shadow.GetQuery<ICampaignInterceptionQuery>()!;
        Assert.NotSame(Assert.Single(world.Interceptions), Assert.Single(shadowWorld.Interceptions));
        Assert.NotSame(world.Interceptions[0].Ufo, shadowWorld.Interceptions[0].Ufo);
        Assert.NotSame(world.Interceptions[0].Craft, shadowWorld.Interceptions[0].Craft);
        shadow.Execute(new SetInterceptionMode(number, InterceptionMode.Aggressive));
        for (var step = 0; step < 60; step++) shadow.Execute(new AdvanceInterceptions());
        Assert.NotEqual(interceptions[0].Distance, Assert.Single(shadowWorld.QueryInterceptions()).Distance);
        Assert.Equivalent(interceptions, world.QueryInterceptions(), strict: true);
        // The random source is the one the shadow shares (a refused tick puts its state back).
        Assert.Equivalent(before, campaign.Capture() with { RandomState = before.RandomState }, strict: true);
    }

    [Fact]
    public void ARefusedPromotedTickLeavesTheOpenInterceptionsAsTheyWere()
    {
        // The shadow's windows are copies: a promoted tick that is refused changes none of the campaign's (branch audit X-H2).
        var failing = IdentityDetectionScript.Replace("return detection_type detection_chance;",
            "loop var i 2147483647; add detection_chance 0; end; return detection_type detection_chance;", StringComparison.Ordinal);
        var (_, campaign, world) = Create(extraRules: failing);
        Assert.Empty(campaign.Execute(new MinimizeInterception(Start(campaign, world))).Events);
        for (var tick = 0; tick < TicksBeforeTheHalfHour; tick++) Assert.Empty(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<CampaignActionBlocked>());
        var dogfight = Assert.Single(world.Interceptions);
        var (longitude, latitude, speed) = (dogfight.Ufo.Longitude, dogfight.Ufo.Latitude, dogfight.Ufo.Speed);
        var interceptions = world.QueryInterceptions();
        var before = campaign.Capture();

        var result = campaign.Execute(new AdvanceCampaignTime(1));

        Assert.StartsWith("Detection script failed: ", Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason);
        Assert.Same(dogfight, Assert.Single(world.Interceptions));
        Assert.Equal((longitude, latitude, speed), (dogfight.Ufo.Longitude, dogfight.Ufo.Latitude, dogfight.Ufo.Speed));
        Assert.Equivalent(interceptions, world.QueryInterceptions(), strict: true);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void ACraftReachingItsUfoOpensAWindowThatAWaterOnlyCraftMustWaitIn()
    {
        // Branch 5 S4: the craft pass opens the window; a water-only craft below the UFO's altitude gets
        // DogfightErrorState's depth message and a minimized, waiting window, so time keeps running.
        var (_, campaign, world) = Create(shipRules: "    maxAltitude: 1\n");
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        var started = Assert.Single(result.Events.OfType<InterceptionStarted>());
        Assert.False(started.UfoAttacking);
        Assert.Equal(new InterceptionWaiting(started.Interception, "STR_UNABLE_TO_ENGAGE_DEPTH"), Assert.Single(result.Events.OfType<InterceptionWaiting>()));
        Assert.True(Single(world).Minimized);
        AdvanceOne(campaign);
        Assert.Single(world.QueryInterceptions());
        // DogfightState::btnMinimizedIconClick: the craft is still too shallow, so the window keeps waiting.
        Assert.Equal(new InterceptionWaiting(started.Interception, "STR_UNABLE_TO_ENGAGE_DEPTH"),
            Assert.Single(campaign.Execute(new RestoreInterception(started.Interception)).Events));
        Assert.True(Single(world).Minimized);
    }

    [Fact]
    public void ACraftReachingItsUfoOpensAnOrdinaryWindow()
    {
        var (_, campaign, world) = Create();
        var started = AssertInterceptionStarts(campaign, ufoAttacking: false);
        Assert.Equal(1, started.Interception);
        Assert.Equal((InterceptionMode.Standoff, false), (Single(world).Mode, Single(world).Minimized));
        AssertTimeBlocked(campaign, WorldCommandReasons.InterceptionsOpen);
    }

    [Fact]
    public void TheGeoscapeStepsAnOpenWindowAndRunsTimeOnlyOnceItIsMinimized()
    {
        var (content, campaign, world) = Create();
        Start(campaign, world);
        var client = StrategicWorldGeoscapeScenarioTests.Client(content, CampaignUiSession.ForCampaign(campaign, campaign, campaign),
            save: static () => { }, load: static () => throw new InvalidOperationException("No save to load."));
        void Click(int x, int y) =>
            client.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x, y, 1, 1));
        Assert.Equal(640, Assert.Single(client.Interceptions).Distance);
        Assert.False(client.TimeCanRun);

        // GeoscapeState::think: the dogfight timer steps the open window; game time waits.
        var time = campaign.Capture().Time;
        for (var step = 0; step < 10; step++) client.Tick(CampaignSession.DogfightClock);
        Assert.Equal(620, Assert.Single(client.Interceptions).Distance);
        Assert.Equal(time, campaign.Capture().Time);

        // The first window's mode column: Aggressive, then back to Standoff, then Minimise.
        Click(165, 36 + 3 * 16 + 5);
        Assert.Equal(InterceptionMode.Aggressive, client.Interceptions[0].Mode);
        Click(165, 36 + 5);
        Click(165, 36 + 5 * 16 + 6 + 5);
        Assert.True(client.Interceptions[0].Minimized);
        Assert.True(client.TimeCanRun);
        client.Tick(SessionClock.GeoClock);
        Assert.NotEqual(time, campaign.Capture().Time);

        // The minimized icon restores the window, which stops the clock again.
        Click(10, GeoscapeClient.Height - 20);
        Assert.False(client.Interceptions[0].Minimized);
        Assert.False(client.TimeCanRun);
    }

    /// <summary>
    /// Branch 5 S9: the whole chain through the geoscape client. The crewed ship reaches its UFO, the
    /// interception window opens and fights it down over land, the ship then asks to land at the crash
    /// site, Yes records the battle request, and a reload reopens its window.
    /// </summary>
    [Fact]
    public void AnInterceptionShootsAUfoDownAndTheLandingRequestsItsBattleThroughTheGeoscape()
    {
        var (content, campaign, _) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0, singlePilot: true);
        var client = StrategicWorldGeoscapeScenarioTests.Client(content, CampaignUiSession.ForCampaign(campaign, campaign, campaign),
            save: static () => { }, load: static () => throw new InvalidOperationException("No save to load."));
        void Click(int x, int y) =>
            client.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x, y, 1, 1));
        // Closes the popups that only inform; returns the first one that asks something.
        GeoscapePopup? Settle()
        {
            while (client.Popups.Count != 0)
            {
                var popup = client.Popups[0];
                if (popup.Actions.Any(static action => action.Command is not null)) return popup;
                client.Choose(popup.Actions.ToList().FindIndex(static action => action.Intent is null && action.Disabled is null));
            }
            return null;
        }

        // The first tick brings the ship to its UFO and opens the window.
        client.Tick(SessionClock.GeoClock);
        Assert.Null(Settle());
        var window = Assert.Single(client.Interceptions);
        Assert.Equal(("SHIP", 9), (window.CraftTypeId, window.UfoUniqueId));

        // Aggressive, then let the dogfight timer fight it out.
        Click(165, 36 + 3 * 16 + 5);
        for (var frame = 0; frame < 20_000 && client.Interceptions.Count != 0; frame++)
        {
            Assert.Null(Settle());
            client.Tick(CampaignSession.DogfightClock);
        }
        Assert.Empty(client.Interceptions);
        Assert.Equal(UfoStatus.Crashed, Assert.Single(campaign.Capture().World.Ufos).Status);

        // Time runs again; the crewed ship over the crash site asks to land, and Yes requests the battle.
        GeoscapePopup? landing = null;
        for (var frame = 0; frame < 1_000 && landing is null; frame++)
        {
            landing = Settle();
            if (landing is null) client.Tick(SessionClock.GeoClock);
        }
        Assert.Equal(["STR_YES", "STR_NO"], landing!.Actions.Select(static action => action.Label));
        client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, 13, InputKeyModifiers.None));
        Assert.Equal("Start the battle", Assert.Single(client.Popups).Title);
        var request = campaign.GetQuery<ICampaignLandingQuery>()!.QueryDeploymentRequest()!;
        Assert.Equal(("STR_UFO_CRASH_RECOVERY", WorldTargetKind.Ufo, 9), (request.MissionType, request.Target.Kind, request.Target.UniqueId));

        // Ufo::load gives the crashed UFO a waypoint for its missing destination, so only the request is compared.
        var reloaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(campaign.Capture()), content, 7,
            "interception-scenario.sav").Campaign;
        Assert.Equivalent(request, reloaded.GetQuery<ICampaignLandingQuery>()!.QueryDeploymentRequest(), strict: true);
        var again = StrategicWorldGeoscapeScenarioTests.Client(content, CampaignUiSession.ForCampaign(reloaded, reloaded, reloaded),
            save: static () => { }, load: static () => throw new InvalidOperationException("No save to load."));
        Assert.Equal("Start the battle", Assert.Single(again.Popups).Title);
    }

    private const string Heard = "\nstartDogfightSound: [4, 5]\nconstants: [{ufoHit: 6, ufoCrash: 7}]\n";

    /// <summary>DogfightState's sounds by the rules, played by the client from the host's facts (Phase 8 branch 5 S13).</summary>
    [Theory]
    [InlineData("\n  - {type: DOGFIGHT_CANNON, sound: 9}" + Heard, 9)]
    // A weapon without a sound is silent, and no cue is logged for it.
    [InlineData(Heard, -1)]
    public void AnInterceptionIsHeardFromItsFirstStepToTheCrash(string rules, int shot)
    {
        var (content, campaign, world) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0, extraRules: rules);
        using var audio = new AudioService(static () => null, random: static count => count - 1);
        audio.SetContent(null, content.Presentation.InterfaceSounds);
        var client = Listening(content, campaign, audio);
        campaign.Execute(new SetInterceptionMode(Start(campaign, world), InterceptionMode.Aggressive));
        client.Tick(CampaignSession.DogfightClock);
        Assert.Equal([5], Fights(audio));
        for (var step = 0; step < 20_000 && client.Interceptions.Count != 0; step++) client.Tick(CampaignSession.DogfightClock);
        Assert.Empty(client.Interceptions);
        var heard = Fights(audio);
        Assert.Equal([6, 7], heard[^2..]);
        Assert.All(heard[1..^2], sound => Assert.Equal(shot, sound));
        Assert.Equal(shot != -1, heard.Length > 3);

        // The reference draws the start's sound from the game's stream, the port does not: the fight is that of a campaign without any.
        var (_, silent, quiet) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0);
        silent.Execute(new SetInterceptionMode(Start(silent, quiet), InterceptionMode.Aggressive));
        while (quiet.QueryInterceptions().Count != 0) silent.Execute(new AdvanceInterceptions());
        Assert.Equal(silent.Random.State, campaign.Random.State);
    }

    /// <summary>Two windows at one UFO: the facts are told in the windows' order, the second one at a UFO that is already down tells no crash of its own, and a minimized one tells its start too.</summary>
    [Fact]
    public void EachWindowTellsItsOwnFacts()
    {
        var (_, campaign, world) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0);
        var first = Start(campaign, world);
        var second = Start(campaign, world);
        Assert.Empty(campaign.Execute(new MinimizeInterception(second)).Events);
        campaign.Execute(new SetInterceptionMode(first, InterceptionMode.Aggressive));
        Assert.Equal([new InterceptionAction(first, InterceptionFact.Began), new InterceptionAction(second, InterceptionFact.Began)],
            campaign.Execute(new AdvanceInterceptions()).Events);
        var facts = new List<InterceptionAction>();
        for (var step = 0; step < 5_000 && world.QueryInterceptions().Count != 0; step++)
            facts.AddRange(campaign.Execute(new AdvanceInterceptions()).Events.OfType<InterceptionAction>());
        Assert.All(facts, fact => Assert.Equal(first, fact.Interception));
        Assert.Equal([InterceptionFact.UfoHit, InterceptionFact.UfoCrashed], facts.TakeLast(2).Select(static fact => fact.Fact));
    }

    /// <summary>The UFO's own sound, or the general one of the rules.</summary>
    [Theory]
    [InlineData("", 3)]
    [InlineData("    fireSound: 2\n", 2)]
    public void AUfoThatShootsIsHeardWithItsRulesSoundOrTheGeneralOne(string sound, int expected)
    {
        var (content, campaign, world) = Create(extraRules: "\nconstants: [{ufoFire: 3, interceptorHit: 4}]\nufos:\n  - type: UFO_SCOUT\n    range: 75\n    power: 1\n    reload: 5\n" + sound);
        using var audio = new AudioService(static () => null);
        audio.SetContent(null, content.Presentation.InterfaceSounds);
        var client = Listening(content, campaign, audio);
        Start(campaign, world);
        for (var step = 0; step < 120; step++) client.Tick(CampaignSession.DogfightClock);
        // Without the rules' startDogfightSound the start is silent.
        var heard = Fights(audio);
        Assert.Equal(expected, heard[0]);
        Assert.Contains(4, heard);
        Assert.All(heard, index => Assert.True(index == expected || index == 4));
    }

    /// <summary>The last hit and what it ends: the UFO destroyed in the air, or the craft lost.</summary>
    [Theory]
    [InlineData("\n  - {type: DOGFIGHT_CANNON, damage: 10000}", 0, InterceptionMode.Aggressive, 3, 4)]
    [InlineData("\nufos:\n  - {type: UFO_SCOUT, range: 75, power: 10000, reload: 500}", 99, InterceptionMode.Standoff, 6, 7)]
    public void WhatIsDestroyedInAnInterceptionIsHeard(string rules, int craftDamage, InterceptionMode mode, int hit, int explosion)
    {
        var (content, campaign, world) = Create(craftDamage: craftDamage, longitude: Degrees(10), latitude: 0,
            extraRules: rules + "\nconstants: [{ufoFire: 2, ufoHit: 3, ufoExplode: 4, ufoCrash: 5, interceptorHit: 6, interceptorExplode: 7}]\n");
        using var audio = new AudioService(static () => null);
        audio.SetContent(null, content.Presentation.InterfaceSounds);
        var client = Listening(content, campaign, audio);
        campaign.Execute(new SetInterceptionMode(Start(campaign, world), mode));
        client.Tick(CampaignSession.DogfightClock);
        Assert.Single(client.Interceptions);
        for (var step = 0; step < 20_000 && client.Interceptions.Count != 0; step++) client.Tick(CampaignSession.DogfightClock);
        Assert.Empty(client.Interceptions);
        Assert.Equal([hit, explosion], Fights(audio)[^2..]);
    }

    private static GeoscapeClient Listening(RuntimeContent content, CampaignState campaign, AudioService audio)
    {
        var client = StrategicWorldGeoscapeScenarioTests.Client(content, CampaignUiSession.ForCampaign(campaign, campaign, campaign),
            save: static () => { }, load: static () => throw new InvalidOperationException("No save to load."));
        var layer = ScreenHarness.BattleLayer();
        layer.Audio = audio;
        client.ShowOn(layer);
        return client;
    }

    private static int[] Fights(AudioService audio) => [.. audio.Cues.Where(static cue => cue is { Kind: AudioCueKind.Sound, Set: AudioService.GeoscapeSet, Bus: AudioBus.Effects }).Select(static cue => cue.Index)];

    [Fact]
    public void TheGeoscapeShowsTheDepthMessageAndLetsTimeRunBesideTheWaitingWindow()
    {
        // TFTD depth: a water-only craft below the UFO's altitude gets DogfightErrorState's message; its
        // window waits minimized, so the clock keeps running.
        var (content, campaign, _) = Create(shipRules: "    maxAltitude: 1\n");
        var client = StrategicWorldGeoscapeScenarioTests.Client(content, CampaignUiSession.ForCampaign(campaign, campaign, campaign),
            save: static () => { }, load: static () => throw new InvalidOperationException("No save to load."));
        client.Tick(SessionClock.GeoClock);
        Assert.Equal("STR_UNABLE_TO_ENGAGE_DEPTH", Assert.Single(client.Popups).Title);
        client.Choose(0);
        Assert.True(Assert.Single(client.Interceptions).Minimized);
        Assert.True(client.TimeCanRun);
        var time = campaign.Capture().Time;
        client.Tick(SessionClock.GeoClock);
        Assert.NotEqual(time, campaign.Capture().Time);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AShotDownUfoRetaliatesAgainstTheCraftsBaseUnlessNoRegionHoldsIt(bool outsideEveryRegion)
    {
        // Retaliation is certain and always targets the craft's base region. For a base outside every region
        // the reference dereferences the missing region; the port starts no retaliation (ADR 0034).
        var (content, campaign, _) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0, extraRules: """

            alienMissions:
              - type: MISSION_SCOUT
                retaliationOdds: 100
            difficultyBasedRetaliationDelay: [0, 0, 0, 0, 0]
            difficultyCoefficientOverrides:
              retaliationBaseRegionOdds: [100, 100, 100, 100, 100]

            """);
        var snapshot = campaign.Capture();
        if (outsideEveryRegion)
            snapshot = snapshot with { Bases = [snapshot.Bases[0] with { Longitude = 3.5, Latitude = -1.2 }, .. snapshot.Bases.Skip(1)] };
        campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7));
        var world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;
        FightToTheEnd(campaign, world, Start(campaign, world));
        var retaliations = campaign.Capture().World.Missions.Count(static mission => mission.RuleId == "MISSION_RETALIATION");
        Assert.Equal(outsideEveryRegion ? 0 : 1, retaliations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEarthBasedRetaliationStartsFromAnAlienBaseInTheRegionOrSpawnsOne(bool existingBase)
    {
        // AlienMission::start for a region operation that spawns a base if necessary: an alien base already in
        // the region is chosen; without one a new base is spawned in the operation zone.
        var (content, campaign, _) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0, extraRules: """

            alienMissions:
              - type: MISSION_SCOUT
                retaliationOdds: 100
              - type: MISSION_RETALIATION
                operationType: 3
                operationBaseType: ALIEN_BASE_DEPLOY
                operationSpawnZone: 0
            difficultyBasedRetaliationDelay: [0, 0, 0, 0, 0]
            difficultyCoefficientOverrides:
              retaliationBaseRegionOdds: [100, 100, 100, 100, 100]

            """);
        var snapshot = campaign.Capture();
        var owner = snapshot.Bases[0];
        if (existingBase)
            snapshot = snapshot with
            {
                World = snapshot.World with
                {
                    AlienBases = [new AlienBaseSnapshot(1, "ALIEN_BASE_DEPLOY", "RACE_A", owner.Longitude, owner.Latitude) { Discovered = false }],
                },
            };
        var before = snapshot.World.AlienBases.Count;
        campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7));
        var world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;
        FightToTheEnd(campaign, world, Start(campaign, world));
        var captured = campaign.Capture();
        var retaliation = Assert.Single(captured.World.Missions, static mission => mission.RuleId == "MISSION_RETALIATION");
        Assert.False(retaliation.Interrupted);
        var operationBase = Assert.Single(captured.World.AlienBases, alienBase => alienBase.Id == retaliation.AlienBase!.Id);
        Assert.Equal(existingBase ? before : before + 1, captured.World.AlienBases.Count);
        if (existingBase) Assert.Equal(1, operationBase.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARetaliationIsRefusedOnlyWhereTheAlienBaseThatItDrawsIsNotTheFirstOfItsNumber(bool shared)
    {
        // AlienMission::load finds a mission's base by marker and id and takes the first match, so a mission of the second of two bases
        // of one marker and id would change its base by a save (ADR 0045, S16a). The draw that the step makes decides it.
        var (content, campaign, _) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0, extraRules: """

            alienDeployments:
              - {type: RETAL_TWIN_A, alienBase: true, markerName: RETAL_TWIN_MARKER}
              - {type: RETAL_TWIN_B, alienBase: true, markerName: RETAL_TWIN_MARKER}
            alienMissions:
              - type: MISSION_SCOUT
                retaliationOdds: 100
              - type: MISSION_RETALIATION
                operationType: 3
                operationBaseType: RETAL_TWIN_A
                operationSpawnZone: 0
            difficultyBasedRetaliationDelay: [0, 0, 0, 0, 0]
            difficultyCoefficientOverrides:
              retaliationBaseRegionOdds: [100, 100, 100, 100, 100]

            """);
        var snapshot = campaign.Capture();
        var owner = snapshot.Bases[0];
        snapshot = snapshot with
        {
            World = snapshot.World with
            {
                AlienBases =
                [
                    new AlienBaseSnapshot(1, "RETAL_TWIN_A", "RACE_A", owner.Longitude, owner.Latitude) { Discovered = false },
                    new AlienBaseSnapshot(shared ? 1 : 2, "RETAL_TWIN_B", "RACE_A", owner.Longitude, owner.Latitude) { Discovered = false },
                ],
            },
        };
        var refused = 0;
        for (ulong seed = 1; seed <= 16; seed++)
        {
            campaign = CampaignState.Restore(snapshot with { RandomState = seed }, content, new SplitMix64RandomSource(seed));
            var refusal = FightUntilRefused(campaign);
            var retaliations = campaign.Capture().World.Missions.Where(static mission => mission.RuleId == "MISSION_RETALIATION").ToArray();
            Assert.Null(campaign.QueryFault());
            if (refusal is null)
            {
                var drawn = Assert.Single(retaliations).AlienBase!;
                if (shared) Assert.Equal((1, "RETAL_TWIN_A"), (drawn.Id, campaign.Capture().World.AlienBases.First(candidate => candidate.Id == drawn.Id).DeploymentId));
                continue;
            }
            Assert.Equal("Mission operation base identity is ambiguous.", refusal);
            Assert.Empty(retaliations);
            refused++;
        }
        if (shared) Assert.InRange(refused, 1, 15); else Assert.Equal(0, refused);
    }

    [Fact]
    public void ARetaliationWhoseOperationBaseHasNoDeploymentRefusesTheStep()
    {
        // The step's live part runs on the campaign itself, so its forecast answers with the sentence that the start would throw.
        var (_, campaign, _) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0, extraRules: """

            alienMissions:
              - type: MISSION_SCOUT
                retaliationOdds: 100
              - type: MISSION_RETALIATION
                operationType: 3
                operationBaseType: MISSING
                operationSpawnZone: 0
            difficultyBasedRetaliationDelay: [0, 0, 0, 0, 0]
            difficultyCoefficientOverrides:
              retaliationBaseRegionOdds: [100, 100, 100, 100, 100]

            """);
        Assert.Equal("Mission operation references an unavailable alien base deployment.", FightUntilRefused(campaign));
        Assert.Null(campaign.QueryFault());
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(2, false, true)]
    [InlineData(3, false, true)]
    [InlineData(3, true, true)]
    [InlineData(4, false, false)]
    [InlineData(5, false, true)]
    [InlineData(5, true, false)]
    public void ARetaliationWhoseRegionLeadsToAnUndefinedOneRefusesTheStepWhereItsStartReadsTheRegion(int operationType, bool withBase, bool refused)
    {
        // AlienMission::setRegion takes the fallback region unchecked; AlienMission::start throws where it reads it, and a load before the
        // mission's first wave interrupts any other.
        var (content, campaign, _) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0, extraRules: $"""

            regions:
              - type: REGION
                missionRegion: MISSING
            alienMissions:
              - type: MISSION_SCOUT
                retaliationOdds: 100
              - type: MISSION_RETALIATION
                operationType: {operationType}
                operationBaseType: ALIEN_BASE_DEPLOY
                operationSpawnZone: 0
            difficultyBasedRetaliationDelay: [0, 0, 0, 0, 0]
            difficultyCoefficientOverrides:
              retaliationBaseRegionOdds: [100, 100, 100, 100, 100]

            """);
        var snapshot = campaign.Capture();
        var owner = snapshot.Bases[0];
        if (withBase) snapshot = snapshot with
        { World = snapshot.World with { AlienBases = [new AlienBaseSnapshot(1, "ALIEN_BASE_DEPLOY", "RACE_A", owner.Longitude, owner.Latitude) { Discovered = false }] } };
        campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7));
        Assert.Equal(refused ? "A retaliation region's mission region is not defined." : null, FightUntilRefused(campaign));
        Assert.Null(campaign.QueryFault());
        var retaliations = campaign.Capture().World.Missions.Where(static mission => mission.RuleId == "MISSION_RETALIATION").ToArray();
        if (refused)
        {
            Assert.Empty(retaliations);
            return;
        }
        var retaliation = Assert.Single(retaliations);
        Assert.Equal((true, content.RuntimeRules.Regions.Rules[0].Id, -1), (retaliation.Interrupted, retaliation.RegionId, retaliation.MissionSiteZoneArea));
        Assert.Equal(withBase, retaliation.AlienBase is not null);
        // A promoted tick's copy repairs a mission without its region as a load does, so the campaign goes on with this one.
        AdvanceUnblocked(campaign, 400);
    }

    [Theory]
    [InlineData("site", 5, null)]
    [InlineData("site", 6, "Mission operation base IDs are exhausted or collide.")]
    [InlineData("site", 7, null)]
    [InlineData("base", 6, "Mission operation base IDs are exhausted or collide.")]
    [InlineData("mission", 6, "A new alien mission id is already held by another mission.")]
    public void ARetaliationsNewBaseOfTheMissionsCounterIsHeldAgainstTheNumberAfterItsMissions(string held, int id, string? expected)
    {
        // AlienMission::start draws the mission's number, 5, and then its new base's, 6, from ALIEN_MISSIONS. The step's forecast
        // has to find a number that is held, as the live step runs on the campaign itself.
        var (content, campaign, _) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0, extraRules: """

            alienDeployments:
              - {type: RETAL_COUNTER_BASE, alienBase: true, markerName: ALIEN_MISSIONS}
            alienMissions:
              - type: MISSION_SCOUT
                retaliationOdds: 100
              - type: MISSION_RETALIATION
                operationType: 2
                operationBaseType: RETAL_COUNTER_BASE
                operationSpawnZone: 0
            difficultyBasedRetaliationDelay: [0, 0, 0, 0, 0]
            difficultyCoefficientOverrides:
              retaliationBaseRegionOdds: [100, 100, 100, 100, 100]

            """);
        var snapshot = campaign.Capture().WithNextId("ALIEN_MISSIONS", 5);
        var world = snapshot.World;
        snapshot = snapshot with
        {
            World = held switch
            {
                "site" => world with { MissionSites = [.. world.MissionSites, new MissionSiteSnapshot(id, "MISSION_SCOUT", "RETAL_COUNTER_BASE", "RACE_A", 1, 0.5, 36000)] },
                "base" => world with { AlienBases = [.. world.AlienBases, new AlienBaseSnapshot(id, "RETAL_COUNTER_BASE", "RACE_A", 1, 0.5)] },
                _ => world with { Missions = [.. world.Missions, world.Missions[0] with { Id = id, LiveUfos = 0 }] },
            },
        };
        campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7));
        Assert.Equal(expected, FightUntilRefused(campaign));
        var after = campaign.Capture();
        var retaliations = after.World.Missions.Where(static mission => mission.RuleId == "MISSION_RETALIATION").ToArray();
        if (expected is not null)
        {
            Assert.Empty(retaliations);
            return;
        }
        Assert.Equal((5, 6), (Assert.Single(retaliations).Id, retaliations[0].AlienBase!.Id));
        Assert.Equal(7, after.NextIds["ALIEN_MISSIONS"]);
    }

    [Theory]
    [InlineData("STR_CRASH_SITE", 5, false, null)]
    [InlineData("STR_CRASH_SITE", 6, false, "Mission operation base IDs are exhausted or collide.")]
    [InlineData("STR_ALIEN_BASE", 6, true, null)]
    [InlineData("STR_ALIEN_BASE", 5, true, "Mission operation base IDs are exhausted or collide.")]
    public void ARetaliationsNewBaseSeesWhatAnEarlierWindowOfTheStepTookAndMade(string marker, int held, bool both, string? expected)
    {
        // Two UFOs fall in one step. The first one's crash takes STR_CRASH_SITE 5 (AlienMission::ufoShotDown, SavedGame::getId), so
        // the second one's retaliation makes its base with 6. Or both retaliate, in two regions, with a base of the Earth if
        // necessary: the second mission binds the base that the first one made, and no second number is drawn.
        var (content, _, _) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0, accuracy: 1000, extraRules: $"""

            alienDeployments:
              - {"{"}type: RETAL_STEP_BASE, alienBase: true, markerName: {marker}{"}"}
              - {"{"}type: RETAL_STEP_HOLDER, markerName: {marker}{"}"}
            alienMissions:
              - type: MISSION_SCOUT
                retaliationOdds: 100
              - type: MISSION_SITE
                retaliationOdds: {(both ? 100 : 0)}
              - type: MISSION_RETALIATION
                operationType: {(both ? 6 : 5)}
                operationBaseType: RETAL_STEP_BASE
                operationSpawnZone: 0
            regions:
              - type: SECOND_REGION
                areas: [[100, 120, -10, 10]]
                missionZones: [[[8, 8, 2, 2]]]
            difficultyBasedRetaliationDelay: [0, 0, 0, 0, 0]
            difficultyCoefficientOverrides:
              retaliationBaseRegionOdds: [0, 0, 0, 0, 0]

            """);
        var (_, plain, _) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0, accuracy: 1000);
        var snapshot = plain.Capture().WithNextId(marker, 5);
        snapshot = snapshot with { Regions = [.. snapshot.Regions, snapshot.Regions[0] with { RuleId = "SECOND_REGION" }] };
        var (owner, saved) = (snapshot.Bases[0], snapshot.World);
        var ship = owner.Crafts.Single(static craft => craft.Logistics?.Status == "STR_OUT");
        var second = ship with
        {
            Id = 77,
            PreservationKey = "",
            Logistics = ship.Logistics! with { Destination = ship.Logistics!.Destination! with { Id = 4, UniqueId = 10 } },
        };
        snapshot = snapshot.WithNextId("SHIP", 78) with
        {
            Bases = [owner with { Crafts = [.. owner.Crafts, second] }, .. snapshot.Bases.Skip(1)],
            World = saved with
            {
                Missions = [saved.Missions[0] with { Id = 3, RuleId = "MISSION_SITE", RegionId = "SECOND_REGION" }, saved.Missions[0]],
                Ufos = [saved.Ufos[0] with { MissionId = 3 }, saved.Ufos[0] with { UniqueId = 10, Id = 4 }],
                MissionSites = [new MissionSiteSnapshot(held, "MISSION_SCOUT", "RETAL_STEP_HOLDER", "RACE_A", 1, 0.5, 36000)],
            },
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7));
        var world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;
        var state = campaign.BaseStates[0];
        foreach (var (craftId, ufoId) in ((int, int)[])[(ship.Id, 9), (second.Id, 10)])
        {
            var number = world.StartInterception(state, state.Crafts.FindIndex(craft => craft.Id == craftId && craft.Logistics?.Status == "STR_OUT"),
                ufoId, ufoIsAttacking: false);
            campaign.Execute(new SetInterceptionMode(number, InterceptionMode.Aggressive));
        }
        string? refusal = null;
        for (var step = 0; step < 5000 && refusal is null && campaign.Capture().World.Ufos.All(static ufo => ufo.Status == UfoStatus.Flying); step++)
            refusal = campaign.Execute(new AdvanceInterceptions()).Events.OfType<CampaignActionBlocked>().FirstOrDefault()?.Reason;
        Assert.Equal(expected, refusal);
        var after = campaign.Capture().World;
        if (expected is not null)
        {
            Assert.All(after.Ufos, static ufo => Assert.Equal(UfoStatus.Flying, ufo.Status));
            Assert.Empty(after.AlienBases);
            return;
        }
        Assert.All(after.Ufos, static ufo => Assert.Equal(UfoStatus.Crashed, ufo.Status));
        var born = Assert.Single(after.AlienBases);
        Assert.Equal(both ? 5 : 6, born.Id);
        var retaliations = after.Missions.Where(static mission => mission.RuleId == "MISSION_RETALIATION").ToArray();
        Assert.Equal(both ? 2 : 1, retaliations.Length);
        Assert.All(retaliations, mission => Assert.Equal(born.Id, mission.AlienBase!.Id));
    }

    /// <summary>Fights the one interception until it ends, null, or a step is refused, its reason.</summary>
    private static string? FightUntilRefused(CampaignState campaign)
    {
        var number = Start(campaign, (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!);
        campaign.Execute(new SetInterceptionMode(number, InterceptionMode.Aggressive));
        for (var step = 0; step < 5000; step++)
        {
            var result = campaign.Execute(new AdvanceInterceptions());
            if (result.Events.OfType<CampaignActionBlocked>().FirstOrDefault() is { } blocked) return blocked.Reason;
            if (result.Events.OfType<InterceptionEnded>().Any()) break;
        }
        return null;
    }

    private static CampaignSnapshot WithMission(CampaignSnapshot snapshot, Func<AlienMissionSnapshot, AlienMissionSnapshot> change) =>
        snapshot with { World = snapshot.World with { Missions = [change(snapshot.World.Missions[0])] } };

    [Theory]
    [InlineData("pilot", "Pilot interception totals exceed the supported range.")]
    [InlineData("countdown", "Alien mission spawn countdown exceeds the supported range.")]
    [InlineData("waves", "A retaliation mission without waves cannot start.")]
    [InlineData("timer", "A retaliation spawn timer exceeds the supported range.")]
    [InlineData("month", "A race's retaliation mission weights have no entry for the current month.")]
    [InlineData("number", "Marker identity range is exhausted.")]
    [InlineData("wave", "An intercepted UFO's wave is not defined.")]
    public void WhatAStepCannotPlayIsRefusedByItsForecastBeforeAnyChange(string kind, string reason)
    {
        // The step runs on the campaign itself, so an outcome that its forecast misses stops the campaign.
        const string Retaliates = """

            difficultyBasedRetaliationDelay: [0, 0, 0, 0, 0]
            difficultyCoefficientOverrides:
              retaliationBaseRegionOdds: [100, 100, 100, 100, 100]
            alienMissions:
              - type: MISSION_SCOUT
                retaliationOdds: 100

            """;
        static string Weighted(int month) => $"alienRaces: [{{id: RACE_A, retaliationMissionWeights: {{{month}: {{RETAL_ODD: 1}}}}}}]\n";
        var (content, created, _) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0, singlePilot: kind == "pilot",
            shipRules: kind == "pilot" ? "    soldiers: 1\n    pilots: 1\n" : "", extraRules: kind switch
            {
                "waves" => Retaliates + "  - {type: RETAL_ODD, objective: 4, raceWeights: {0: {RACE_A: 1}}}\n" + Weighted(0),
                "timer" => Retaliates + "  - {type: RETAL_ODD, objective: 4, raceWeights: {0: {RACE_A: 1}}, waves: [{ufo: UFO_SCOUT, count: 1, trajectory: TRAJ_PATROL, timer: 4294967296}]}\n" + Weighted(0),
                "month" => Retaliates + "  - {type: RETAL_ODD, objective: 4}\n" + Weighted(5),
                "number" => Retaliates,
                _ => "",
            });
        var snapshot = created.Capture();
        snapshot = kind switch
        {
            "pilot" => snapshot with
            {
                Bases = [snapshot.Bases[0] with { Soldiers = [.. snapshot.Bases[0].Soldiers.Select(static soldier => soldier with { Personal = soldier.Personal! with { UfosShotDownTotal = int.MaxValue } })] },
                    .. snapshot.Bases.Skip(1)],
            },
            "countdown" => WithMission(snapshot, static mission => mission with { SpawnCountdown = int.MaxValue / 30 * 30 }),
            "number" => snapshot.WithNextId("ALIEN_MISSIONS", int.MaxValue),
            "wave" => snapshot with { World = snapshot.World with { Ufos = [snapshot.World.Ufos[0] with { MissionWaveNumber = 9 }] } },
            _ => snapshot,
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(7));
        Assert.Equal(reason, FightUntilRefused(campaign));
        Assert.Null(campaign.QueryFault());
        // The same step is refused again, and nothing of the fight is lost.
        var before = campaign.Capture();
        Assert.Equal(reason, Assert.Single(campaign.Execute(new AdvanceInterceptions()).Events.OfType<CampaignActionBlocked>()).Reason);
        AssertSameState(before, campaign.Capture());
        Assert.Equal(UfoStatus.Flying, Assert.Single(campaign.Capture().World.Ufos).Status);
    }

    [Fact]
    public void ARetaliationsNewBaseInAnAreaPastAPoleIsRefusedOrBegins()
    {
        var (content, created, _) = Create(ufoDamage: 24, longitude: Degrees(10), latitude: 0, extraRules: """

            regions:
              - type: REGION
                missionRegion: POLAR
              - type: POLAR
                areas: [[90, 180, -20, 20]]
                missionZones:
                  - [[8, 8, 2, 400]]
            alienMissions:
              - type: MISSION_SCOUT
                retaliationOdds: 100
              - type: MISSION_RETALIATION
                operationType: 2
                operationBaseType: ALIEN_BASE_DEPLOY
                operationSpawnZone: 0
            difficultyBasedRetaliationDelay: [0, 0, 0, 0, 0]
            difficultyCoefficientOverrides:
              retaliationBaseRegionOdds: [100, 100, 100, 100, 100]

            """);
        var refused = 0;
        for (ulong seed = 1; seed <= 16; seed++)
        {
            var campaign = CampaignState.Restore(created.Capture() with { RandomState = seed }, content, new SplitMix64RandomSource(seed));
            if (FightUntilRefused(campaign) is not null) refused++;
            Assert.Null(campaign.QueryFault());
        }
        Assert.NotEqual(0, refused);
    }

    [Fact]
    public void AMinimizedWindowWhoseUfoIsGoneIsNotRestored()
    {
        // The window closes with the next step; until then its UFO cannot be looked up, and the craft is on its way home.
        var (_, campaign, world) = Create();
        var number = Start(campaign, world);
        campaign.Execute(new MinimizeInterception(number));
        var crafts = campaign.BaseStates[0].Crafts;
        var index = crafts.FindIndex(static craft => craft.Logistics.Status == "STR_OUT");
        crafts[index] = crafts[index] with { Logistics = crafts[index].Logistics with { Destination = null } };
        ((List<UfoSnapshot>)typeof(CampaignWorld).GetField("_ufos", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(world)!).Clear();
        Assert.Equal(WorldCommandReasons.NoInterception, Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new RestoreInterception(number)).Events)).Reason);
        Assert.Null(campaign.QueryFault());
    }
}
