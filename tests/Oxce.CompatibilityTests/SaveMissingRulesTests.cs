using Oxce.Core.Diagnostics;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.Scripting.Globals;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// A save that names what the active mods do not have (a mod switched off, or a newer version without it): each such entry is logged and
/// left out, and the rest is the campaign, as in the reference's load functions (Phase 8 branch 2 S7).
/// </summary>
public sealed class SaveMissingRulesTests
{
    private const string Gone = "GONE";

    private static readonly RuntimeContent Content = StrategicReadinessTestContent.Load(["strategic-bases.rul", "strategic-world.rul"]);

    [Fact]
    public void WhatTheModsDoNotHaveIsLeftOutAndTheRestLoads()
    {
        var clean = Load(CreateLifecycleSnapshot(Content), out var silent);
        Assert.Empty(silent);

        var owner = clean.Bases[0];
        var ship = Assert.Single(owner.Crafts, static craft => craft.RuleId == "SHIP");
        var recruit = owner.Soldiers[0];
        var mission = clean.World.Missions[0];
        IReadOnlyList<ScriptValueEntry> tags = [new(Gone, "int", 1)];
        var tagged = recruit with
        {
            Personal = recruit.Personal! with
            {
                ScriptValues = tags,
                EquipmentLayout = [new(Gone, "STR_BELT", 0, 0, ["", "", "", ""], -1, false), new("SUPPLY", Gone, 0, 0, ["", "", "", ""], -1, false)],
            },
        };
        var dirty = clean with
        {
            ScriptValues = tags,
            Countries = [.. clean.Countries.Select(country => country with { ScriptValues = tags }), clean.Countries[0] with { RuleId = Gone, ScriptValues = tags }],
            Regions = [.. clean.Regions, clean.Regions[0] with { RuleId = Gone }],
            CompletedResearch = [Gone, .. clean.CompletedResearch],
            DeadSoldiers = [new(new(Gone, 900), clean.Time)],
            Bases =
            [
                owner with
                {
                    Scientists = owner.Scientists - 1,
                    Engineers = owner.Engineers - 1,
                    Facilities = [.. owner.Facilities, new(Gone, 3, 3, 0, 0, false, false, false)],
                    Crafts =
                    [
                        .. owner.Crafts.Select(craft => craft == ship ? ship with
                        {
                            ScriptValues = tags,
                            Logistics = ship.Logistics with
                            {
                                Items = new Dictionary<string, int>(ship.Logistics.Items) { [Gone] = 2 },
                                // SUPPLY is an item, but no vehicle.
                                Vehicles = [.. ship.Logistics.Vehicles, new(Gone, 1) { PreservationKey = "v1" }, new("SUPPLY", 1) { PreservationKey = "v2" }],
                            },
                        } : craft),
                        // The tags of what is left out are not read.
                        ship with { RuleId = Gone, PreservationKey = "gone", ScriptValues = tags },
                    ],
                    Soldiers = [tagged, .. owner.Soldiers.Skip(1), tagged with { RuleId = Gone, Id = 901, PreservationKey = "gone" }],
                    Items = new Dictionary<string, int>(owner.Items) { [Gone] = 5 },
                    Research = [new(Gone, 1, 2, 3)],
                    Productions = [new(Gone, 1, 2, 3, false, false, false, new Dictionary<string, int>())],
                    Transfers =
                    [
                        new(11, 5, CampaignTransferKind.Item, Gone, 4),
                        new(12, 5, CampaignTransferKind.Soldier, Gone, 1, recruit with { RuleId = Gone, Id = 902 }),
                        new(13, 5, CampaignTransferKind.Craft, Gone, 1, Craft: ship with { RuleId = Gone, Id = 77 }),
                    ],
                },
            ],
            World = clean.World with
            {
                Missions = [mission, mission with { Id = 50, RuleId = Gone }],
                Ufos = [clean.World.Ufos[0] with { ScriptValues = tags }, clean.World.Ufos[0] with { UniqueId = 51, RuleId = Gone, ScriptValues = tags }],
                Events = [new(Gone, 30) { PreservationKey = "gone" }],
                MissionSites = [new(52, "MISSION_SITE", Gone, "RACE_A", 0.1, 0.1, 100), new(53, Gone, "SITE_DEPLOY", "RACE_A", 0.1, 0.1, 100)],
                AlienBases = [new(54, Gone, "RACE_A", 0.1, 0.1)],
                Strategy = clean.World.Strategy with { RegionMissions = [.. clean.World.Strategy.RegionMissions, new(Gone, [new("MISSION_SCOUT", 4)])] },
            },
        };
        var loaded = Load(dirty, out var messages);
        Assert.Equivalent(clean, loaded, strict: true);
        Assert.Equal(
        [
            "Country tag GONE", "Craft tag GONE", "GeoscapeGame tag GONE", "GeoscapeSoldier tag GONE", "UFO GONE", "Ufo tag GONE",
            "country GONE", "craft GONE", "craft GONE", "dead soldier GONE", "deployment for alien base GONE",
            "equipment layout entry with GONE", "equipment layout entry with GONE", "facility GONE", "geoscape event GONE", "item GONE", "item GONE",
            "item GONE", "manufacture GONE", "mission GONE", "mission GONE deployment SITE_DEPLOY", "mission MISSION_SITE deployment GONE",
            "missions of the alien strategy for region GONE", "region GONE", "research GONE", "research GONE", "soldier GONE", "soldier GONE",
            "vehicle SUPPLY", "vehicles item GONE",
        ], messages);
    }

    [Fact]
    public void AWeaponThatIsGoneLeavesItsSlotEmpty()
    {
        var snapshot = CreateLifecycleSnapshot(Content).WithCraft("SHIP", static craft => craft with
        {
            Logistics = craft.Logistics with { Weapons = [new(Gone, 8), craft.Logistics.Weapons[1]] },
        });
        var weapons = Assert.Single(Load(snapshot, out var messages).Bases[0].Crafts, static craft => craft.RuleId == "SHIP").Logistics.Weapons;
        Assert.Equal([null, "FIXED"], weapons.Select(static weapon => weapon?.RuleId));
        Assert.Equal(["craft weapon GONE"], messages);
    }

    // SHIP's rule has two slots: a mod that gave it more, or fewer, is gone.
    [Theory]
    [InlineData(5)]
    [InlineData(1)]
    public void ACraftHasTheWeaponSlotsOfItsRule(int saved)
    {
        var snapshot = CreateLifecycleSnapshot(Content);
        var ship = Assert.Single(snapshot.Bases[0].Crafts, static craft => craft.RuleId == "SHIP");
        ship = ship with { Logistics = ship.Logistics with { Weapons = [.. Enumerable.Range(0, saved).Select(static slot => new CraftWeaponSnapshot(slot < 2 ? "SHIELD_BOOST" : Gone, 0))] } };
        snapshot = snapshot.WithCraft("SHIP", _ => ship);
        snapshot = snapshot with
        {
            Bases = [snapshot.Bases[0] with { Transfers = [new(13, 5, CampaignTransferKind.Craft, "SHIP", 1, Craft: ship with { Id = 77, PreservationKey = "far" })] }],
        };
        var owner = Load(snapshot, out var messages).Bases[0];
        string?[] expected = ["SHIELD_BOOST", saved > 1 ? "SHIELD_BOOST" : null];
        foreach (var craft in new[] { Assert.Single(owner.Crafts, static craft => craft.RuleId == "SHIP"), owner.Transfers[0].Craft! })
            Assert.Equal(expected, craft.Logistics.Weapons.Select(static weapon => weapon?.RuleId));
        Assert.Empty(messages);
    }

    [Fact]
    public void ACraftLeavesOutItemsThatItsInventoryDoesNotTake()
    {
        var snapshot = CreateLifecycleSnapshot(Content).WithCraft("SHIP", static craft => craft with
        {
            Logistics = craft.Logistics with { Items = new Dictionary<string, int> { ["CORPSE"] = 3, ["SUPPLY"] = 4 } },
        });
        var items = Assert.Single(Load(snapshot, out var messages).Bases[0].Crafts, static craft => craft.RuleId == "SHIP").Logistics.Items;
        Assert.Equal(new Dictionary<string, int> { ["SUPPLY"] = 4 }, items);
        Assert.Equal(["Item CORPSE cannot be equipped in the craft inventory (SHIP, 1): 3 left out."], messages);
    }

    [Fact]
    public void AMissionWithoutItsRegionOrRaceIsInterruptedWithAWarning()
    {
        var snapshot = CreateLifecycleSnapshot(Content);
        var mission = snapshot.World.Missions[0];
        snapshot = snapshot with { World = snapshot.World with { Missions = [mission with { RegionId = Gone }, mission with { Id = 50, Race = Gone, LiveUfos = 0 }] } };
        var missions = Load(snapshot, out var messages).World.Missions;
        Assert.Equal([(true, "REGION", "RACE_A"), (true, "REGION", "RACE_A")], missions.Select(static entry => (entry.Interrupted, entry.RegionId, entry.Race)));
        Assert.Equal(["race of mission MISSION_LANDING (50), which is interrupted, GONE", "region of mission MISSION_LANDING (4), which is interrupted, GONE"], messages);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(-1)]
    public void ACraftWhoseRuleHasWeaponSlotsOutsideTheRangeIsRefused(int slots)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-bases.rul", "strategic-world.rul"], finalRules: $"crafts:\n  - type: SHIP\n    weapons: {slots}\n");
        var snapshot = CreateLifecycleSnapshot(Content);
        var ship = Assert.Single(snapshot.Bases[0].Crafts, static craft => craft.RuleId == "SHIP");
        ship = ship with { Logistics = ship.Logistics with { Weapons = [.. Enumerable.Repeat(new CraftWeaponSnapshot("SHIELD_BOOST", 0), 5)] } };
        var expected = $"Craft 'SHIP' has {slots} weapon slots; its rule can have 0 to 4.";
        Assert.Contains(expected, Refusal(snapshot.WithCraft("SHIP", _ => ship)), StringComparison.Ordinal);
        Assert.Contains(expected, Refusal(snapshot with
        {
            Bases = [snapshot.Bases[0] with { Crafts = [], Soldiers = [], Transfers = [new(13, 5, CampaignTransferKind.Craft, "SHIP", 1, Craft: ship)] }],
        }), StringComparison.Ordinal);

        string Refusal(CampaignSnapshot saved) =>
            Assert.ThrowsAny<InvalidDataException>(() => TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(saved), content)).ToString();
    }

    [Fact]
    public void ANewCampaignsCraftsStartWithoutTheItemsThatTheNextLoadWouldLeaveOut()
    {
        var content = StrategicReadinessTestContent.Load([], finalRules: "items:\n  - type: SUPPLY\n    ignoreInCraftEquip: true\n");
        var campaign = TestFixtures.CreateLogisticsCampaign(content, "Start", CampaignDifficulty.Veteran);
        Assert.Empty(Assert.Single(campaign.Capture().Bases[0].Crafts, static craft => craft.RuleId == "SHIP").Logistics.Items);
        Reload(content, campaign, 1, "start.sav");
        // The fixture's own SUPPLY is craft cargo.
        campaign = TestFixtures.CreateLogisticsCampaign(Content, "Start", CampaignDifficulty.Veteran);
        Assert.Equal(new Dictionary<string, int> { ["SUPPLY"] = 4 },
            Assert.Single(campaign.Capture().Bases[0].Crafts, static craft => craft.RuleId == "SHIP").Logistics.Items);
    }

    [Fact]
    public void AMissionPastTheWavesOfItsRuleSendsNothingMore()
    {
        var snapshot = CreateLifecycleSnapshot(Content);
        snapshot = snapshot with { World = snapshot.World with { Missions = [snapshot.World.Missions[0] with { NextWave = 99, SpawnCountdown = 5 }] } };
        var campaign = CampaignState.Restore(Load(snapshot, out _), Content, new SplitMix64RandomSource(17));
        // Two half hours: the landed UFO of wave 0 takes off and flies on, and the mission's countdown is long over.
        AdvanceUnblocked(campaign, 800);
        var world = campaign.Capture().World;
        Assert.Equal((99, 5), (Assert.Single(world.Missions).NextWave, world.Missions[0].SpawnCountdown));
        Assert.DoesNotContain(world.Ufos, static ufo => ufo.UniqueId != 9);
        AdvanceUnblocked(Reload(Content, campaign, 17, "past-waves.sav"), 800);
    }

    [Fact]
    public void AUfoWithoutItsWaveWhoseMissionIsPastItsWavesStopsTheTimeAtItsWaypoint()
    {
        // ufoReachedWaypoint takes the wave before the mission's next one, which the rule does not have.
        var snapshot = CreateLifecycleSnapshot(Content);
        var waypoint = new WorldPosition(Degrees(8.01), Degrees(2));
        snapshot = snapshot with
        {
            World = snapshot.World with
            {
                Missions = [snapshot.World.Missions[0] with { NextWave = 99 }],
                Ufos = [snapshot.World.Ufos[0] with
                {
                    MissionWaveNumber = -1, Status = UfoStatus.Flying, Altitude = WorldAltitudes.High, TrajectoryPoint = 1, SecondsRemaining = 0,
                    Speed = 1000, Longitude = waypoint.Longitude - 0.00001, Destination = WorldTargetReference.ForWaypoint(0, waypoint),
                }],
            },
        };
        var campaign = CampaignState.Restore(Load(snapshot, out _), Content, new SplitMix64RandomSource(17));
        AssertTimeBlocked(campaign, "UFO waypoint arrival requires mission simulation.");
        AssertTimeBlocked(Reload(Content, campaign, 17, "no-wave.sav"), "UFO waypoint arrival requires mission simulation.");
    }

    [Fact]
    public void LinksToWhatIsLeftOutAreDropped()
    {
        var snapshot = CreateLifecycleSnapshot(Content);
        var ship = Assert.Single(snapshot.Bases[0].Crafts, static craft => craft.RuleId == "SHIP");
        CraftSnapshot Bound(int id, WorldTargetKind kind, string type, int target, int unique = 0) => ship with
        {
            Id = id,
            PreservationKey = $"bound{id}",
            Logistics = ship.Logistics with { Status = "STR_OUT", Destination = new(kind, type, target, 0.1, 0.1) { UniqueId = unique } },
        };
        var ufo = snapshot.World.Ufos[0];
        snapshot = snapshot with
        {
            Bases =
            [
                snapshot.Bases[0] with
                {
                    RetaliationMissionId = 50,
                    Crafts =
                    [
                        Bound(1, WorldTargetKind.Ufo, WorldTargetReference.UfoType, 8, 51), Bound(2, WorldTargetKind.MissionSite, Gone, 52),
                        Bound(3, WorldTargetKind.Ufo, WorldTargetReference.UfoType, ufo.Id, ufo.UniqueId),
                    ],
                    Soldiers = [],
                },
            ],
            World = snapshot.World with
            {
                Missions = [.. snapshot.World.Missions, snapshot.World.Missions[0] with { Id = 50, RuleId = Gone }],
                Ufos = [ufo, ufo with { UniqueId = 51, Id = 8, RuleId = Gone }],
                MissionSites = [new(52, "MISSION_SITE", Gone, "RACE_A", 0.1, 0.1, 100), new(53, "MISSION_SITE", "SITE_DEPLOY", "RACE_A", 0.1, 0.1, 100) { UfoUniqueId = 51 }],
            },
        };
        var loaded = Load(snapshot, out _);
        Assert.Equal([null, null, WorldTargetKind.Ufo], loaded.Bases[0].Crafts.Select(static craft => craft.Logistics.Destination?.Kind));
        Assert.Null(loaded.Bases[0].RetaliationMissionId);
        Assert.Equal(0, Assert.Single(loaded.World.MissionSites).UfoUniqueId);
    }

    // Ufo::load and AlienMission::load throw.
    [Fact]
    public void AUfoWithoutItsMissionAndAMissionWithoutItsAlienBaseAreRefused()
    {
        var snapshot = CreateLifecycleSnapshot(Content);
        var mission = snapshot.World.Missions[0];
        void Refused(WorldSnapshot world, string message) =>
            Assert.Equal(message, Assert.Throws<InvalidDataException>(() => Load(snapshot with { World = world }, out _)).Message);
        Refused(snapshot.World with { Missions = [mission with { RuleId = Gone }] }, "Unknown UFO mission; the save is corrupt.");
        var assault = mission with { AlienBase = new(WorldTargetKind.AlienBase, "STR_ALIEN_BASE", 5, 0.1, 0.1) };
        AlienBaseSnapshot home = new(5, "ALIEN_BASE_DEPLOY", "RACE_A", 0.1, 0.1);
        Assert.NotNull(Load(snapshot with { World = snapshot.World with { Missions = [assault], AlienBases = [home] } }, out _).World.Missions[0].AlienBase);
        Refused(snapshot.World with { Missions = [assault], AlienBases = [home with { DeploymentId = Gone }] },
            "Corrupted save: a world mission references a missing alien base.");
    }

    [Fact]
    public void ASoldierLeavesACraftThatIsNotThere()
    {
        var snapshot = CreateLifecycleSnapshot(Content);
        var owner = snapshot.Bases[0];
        var ship = Assert.Single(owner.Crafts, static craft => craft.RuleId == "SHIP");
        SoldierSnapshot Crew(int id, string type, int craft) => owner.Soldiers[0] with
        {
            Id = id,
            PreservationKey = $"crew{id}",
            Personal = owner.Soldiers[0].Personal! with { CraftType = type, CraftId = craft },
        };
        TransferSnapshot Travel(int id, int hours, SoldierSnapshot soldier) => new(id, hours, CampaignTransferKind.Soldier, soldier.RuleId, 1, soldier);
        snapshot = snapshot with
        {
            Bases =
            [
                owner with
                {
                    Soldiers = [Crew(801, "SHIP", ship.Id), Crew(802, "SHIP", 99)],
                    Transfers =
                    [
                        new(11, 5, CampaignTransferKind.Craft, "SHIP", 1, Craft: ship with { Id = 77, PreservationKey = "far" }),
                        new(12, 5, CampaignTransferKind.Craft, Gone, 1, Craft: ship with { RuleId = Gone, Id = 78, PreservationKey = "gone" }),
                        Travel(13, 5, Crew(803, "SHIP", 77)), Travel(14, 5, Crew(804, Gone, 78)), Travel(15, 5, Crew(805, "SHIP", 76)),
                        // Not in the same transport: the craft travels in the 5-hour transfer, its crew arrives an hour later.
                        Travel(16, 6, Crew(806, "SHIP", 77)),
                    ],
                },
            ],
        };
        var loaded = Load(snapshot, out var messages).Bases[0];
        Assert.Equal([("SHIP", ship.Id), ("", 0), ("SHIP", 77), ("", 0), ("", 0), ("", 0)], loaded.Soldiers
            .Concat(loaded.Transfers.Select(static transfer => transfer.Soldier).OfType<SoldierSnapshot>())
            .Select(static soldier => (soldier.Personal!.CraftType, soldier.Personal.CraftId)));
        Assert.Equal(["craft GONE"], messages);
    }

    // ROOM has one field and UPGRADE two: a mod that made it smaller is gone.
    [Fact]
    public void FacilitiesThatOverlapStayWithAWarning()
    {
        var snapshot = CreateLifecycleSnapshot(Content);
        CampaignSnapshot With(params FacilitySnapshot[] more) =>
            snapshot with { Bases = [snapshot.Bases[0] with { Facilities = [.. snapshot.Bases[0].Facilities, .. more] }] };
        FacilitySnapshot Facility(string type, int x) => new(type, x, 3, 0, 0, false, false, false);
        var loaded = Load(With(Facility("ROOM", 3), Facility("UPGRADE", 2)), out var messages);
        Assert.Equal(snapshot.Bases[0].Facilities.Count + 2, loaded.Bases[0].Facilities.Count);
        Assert.Equal(["Facility UPGRADE at [2, 3] of base Alpha overlaps another one."], messages);
        Assert.Equal("A base facility is outside the 6x6 base grid.",
            Assert.Throws<InvalidDataException>(() => Load(With(Facility("UPGRADE", 5)), out _)).Message);
    }

    // RECRUIT has 20 mana: a save from before a mod gave it some.
    [Fact]
    public void ASoldierWithoutManaGetsItsTypes()
    {
        var snapshot = CreateLifecycleSnapshot(Content);
        var owner = snapshot.Bases[0];
        SoldierSnapshot Without(SoldierSnapshot soldier) => soldier with
        {
            Personal = soldier.Personal! with
            {
                InitialStats = new Dictionary<string, short>(soldier.Personal.InitialStats) { ["mana"] = 0 },
                CurrentStats = new Dictionary<string, short>(soldier.Personal.CurrentStats) { ["mana"] = 0 },
            },
        };
        Assert.Equal(snapshot.RandomState, Load(snapshot, out _).RandomState);
        snapshot = snapshot with
        {
            Bases =
            [
                owner with
                {
                    Soldiers = [Without(owner.Soldiers[0]), .. owner.Soldiers.Skip(2)],
                    Transfers = [new(11, 5, CampaignTransferKind.Soldier, owner.Soldiers[1].RuleId, 1, Without(owner.Soldiers[1]))],
                },
            ],
            DeadSoldiers = [new(Without(owner.Soldiers[0]) with { Id = 900 }, snapshot.Time)],
        };
        var loaded = Load(snapshot, out _);
        foreach (var soldier in new[] { loaded.Bases[0].Soldiers[0], loaded.Bases[0].Transfers[0].Soldier!, loaded.DeadSoldiers[0].Soldier })
            Assert.Equal((20, 20), (soldier.Personal!.InitialStats["mana"], soldier.Personal.CurrentStats["mana"]));
        Assert.NotEqual(snapshot.RandomState, loaded.RandomState);
    }

    [Fact]
    public void ASoldierTakesTheDefaultArmorAndLeavesACraftThatIsGone()
    {
        var snapshot = CreateLifecycleSnapshot(Content);
        var owner = snapshot.Bases[0];
        SoldierSnapshot Change(SoldierSnapshot soldier) => soldier with
        {
            Personal = soldier.Personal! with
            {
                Armor = Gone,
                ReplacedArmor = Gone,
                TransformedArmor = "LARGE_ARMOR",
                PersonalEquipmentArmor = Gone,
                CraftType = Gone,
                CraftId = 7,
            },
        };
        snapshot = snapshot with
        {
            Bases =
            [
                owner with
                {
                    Soldiers =
                    [
                        Change(owner.Soldiers[0]), .. owner.Soldiers.Skip(2),
                        // A hand-edited save without an armor: the default too, and nothing is said (Soldier::load's getArmor("") is null).
                        owner.Soldiers[0] with { Id = 903, PreservationKey = "bare", Personal = owner.Soldiers[0].Personal! with { Armor = "" } },
                    ],
                    Transfers = [new(11, 5, CampaignTransferKind.Soldier, owner.Soldiers[1].RuleId, 1, Change(owner.Soldiers[1]))],
                },
            ],
            DeadSoldiers = [new(Change(owner.Soldiers[0]) with { Id = 900 }, snapshot.Time)],
        };
        var loaded = Load(snapshot, out var messages);
        foreach (var soldier in new[] { loaded.Bases[0].Soldiers[0], loaded.Bases[0].Transfers[0].Soldier!, loaded.DeadSoldiers[0].Soldier })
        {
            var personal = soldier.Personal!;
            Assert.Equal(("ARMOR", "", "LARGE_ARMOR", "", "", 0),
                (personal.Armor, personal.ReplacedArmor, personal.TransformedArmor, personal.PersonalEquipmentArmor, personal.CraftType, personal.CraftId));
        }
        Assert.Equal("ARMOR", loaded.Bases[0].Soldiers[^1].Personal!.Armor);
        Assert.Equal(["armor GONE", "armor GONE", "armor GONE"], messages);
    }

    [Fact]
    public void AnAlienBaseForgetsAPactCountryThatIsGone()
    {
        var snapshot = CreateLifecycleSnapshot(Content);
        snapshot = snapshot with { World = snapshot.World with { AlienBases = [new(5, "ALIEN_BASE_DEPLOY", "RACE_A", 0.1, 0.1) { PactCountryId = Gone }] } };
        Assert.Equal("", Assert.Single(Load(snapshot, out _).World.AlienBases).PactCountryId);
    }

    [Fact]
    public void StaffWhoseLaboratoryOrWorkshopIsGoneStaysAssignedAndNoMoreCanBe()
    {
        var snapshot = CreateLifecycleSnapshot(Content);
        snapshot = snapshot.WithFacility(Gone);
        snapshot = snapshot with
        {
            Bases =
            [
                snapshot.Bases[0] with
                {
                    Scientists = 5,
                    Engineers = 5,
                    Research = [new("UNLOCK", 3, 0, 100)],
                    Productions = [new("FUEL_PRODUCTION", 3, 0, 10, false, false, false, new Dictionary<string, int>())],
                },
            ],
        };
        var loaded = OxceSaveAdapter.Load(OxceSaveAdapter.EmitNewCampaign(snapshot), "staff.sav", Content, new SplitMix64RandomSource(1), TestFixtures.LogisticsSaveOptions()).Campaign;
        Assert.Equal((3, 5), (loaded.Capture().Bases[0].Research[0].Assigned, loaded.Capture().Bases[0].Scientists));
        Assert.IsType<CampaignActionBlocked>(Assert.Single(loaded.Execute(new ConfigureResearchProject(0, "UNLOCK", 4)).Events));
        Assert.IsType<CampaignResearchChanged>(Assert.Single(loaded.Execute(new ConfigureResearchProject(0, "UNLOCK", 2)).Events));
        Assert.Equal(6, loaded.Capture().Bases[0].Scientists);
        Assert.Equal((3, 5), (loaded.Capture().Bases[0].Productions[0].Assigned, loaded.Capture().Bases[0].Engineers));
        Assert.Equal("STR_NOT_ENOUGH_WORK_SPACE",
            Assert.IsType<CampaignActionBlocked>(Assert.Single(loaded.Execute(new ConfigureProductionProject(0, "FUEL_PRODUCTION", 4, 10)).Events)).Reason);
        Assert.IsType<CampaignProductionChanged>(Assert.Single(loaded.Execute(new ConfigureProductionProject(0, "FUEL_PRODUCTION", 2, 10)).Events));
        Assert.Equal(6, loaded.Capture().Bases[0].Engineers);
    }

    // The campaign of the snapshot's save, and what was left out, in ordinal order.
    private static CampaignSnapshot Load(CampaignSnapshot snapshot, out string[] messages)
    {
        var diagnostics = new DiagnosticCollector();
        var loaded = OxceSaveAdapter.Load(OxceSaveAdapter.EmitNewCampaign(snapshot), "missing.sav", Content, new SplitMix64RandomSource(1),
            TestFixtures.LogisticsSaveOptions() with { Diagnostics = diagnostics });
        const string Start = "Failed to load ", End = ": the active mods do not have it.";
        messages = [.. diagnostics.Snapshot().Where(static diagnostic => diagnostic.Code == OxceSaveAdapter.MissingRuleCode)
            .Select(static diagnostic => diagnostic.Message is var message && message.StartsWith(Start, StringComparison.Ordinal)
                ? message[Start.Length..^End.Length] : message).Order(StringComparer.Ordinal)];
        // A rewrite names none of it.
        Assert.DoesNotContain(Gone, OxceSaveAdapter.EmitLoadedCampaign(loaded.Campaign.Capture(), loaded.Source), StringComparison.Ordinal);
        return loaded.Campaign.Capture();
    }
}
