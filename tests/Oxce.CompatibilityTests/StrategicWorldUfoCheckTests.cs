using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S9 (ADR 0058): what only the forecasts of the UFOs' half hour, movement and events looked at is checked where a
/// UFO does it, and a value that the tick does not use refuses nothing.
/// </summary>
public sealed class StrategicWorldUfoCheckTests
{
    private const string Shield = "UFO shield arithmetic exceeds the supported range.";
    private const string Statistics = "UFO statistics with the race bonus exceed the supported range.";
    private const string HuntState = "UFO hunting or escort state requires a valid original waypoint.";
    private const string Arrival = "UFO waypoint arrival requires mission simulation.";
    private const string DetectionInputs = "Base detection inputs are outside the supported range.";

    /// <summary>A shield that the recharge takes past the range.</summary>
    private const string FullShield = "ufos: [{type: UFO_HUNTER, shieldCapacity: 2147483647, shieldRechargeInGeoscape: 1000}]\n";
    private const int NearlyFull = int.MaxValue - 5;

    private static readonly CampaignTime Start = new(1, 1, 1, 1999, 1, 0, 5);

    private static CampaignSnapshot With(CampaignSnapshot snapshot, params UfoSnapshot[] ufos) => snapshot with
    {
        World = snapshot.World with { Missions = [snapshot.World.Missions[0] with { LiveUfos = ufos.Length }], Ufos = ufos },
    };

    private static CampaignState Restore(RuntimeContent content, CampaignSnapshot snapshot) =>
        CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(81));

    private static UfoSnapshot Land(UfoSnapshot ufo, int seconds) => ufo with
    {
        Status = UfoStatus.Landed,
        Altitude = WorldAltitudes.Ground,
        SecondsRemaining = seconds,
        LandId = 1,
    };

    [Fact]
    public void AUfoOnTheGroundUsesNeitherItsShieldNorItsSpeedUntilItFlies()
    {
        // Ufo::think recharges in its flying branch, and ufoLifting sets the speed anew.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], FullShield);
        var snapshot = CreateUfoTransitCampaign(content, Start).Capture();
        var campaign = Restore(content, With(snapshot, Land(snapshot.World.Ufos[0], 10) with { Shield = NearlyFull, Speed = -1 }));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal((UfoStatus.Landed, 5), (campaign.Capture().World.Ufos[0].Status, campaign.Capture().World.Ufos[0].SecondsRemaining));
        AdvanceUnblocked(campaign, 1);
        var lifted = Assert.Single(campaign.Capture().World.Ufos);
        Assert.Equal((UfoStatus.Flying, NearlyFull), (lifted.Status, lifted.Shield));
        Assert.True(lifted.Speed > 0);
        AssertTimeRefused(campaign, Shield);
    }

    [Fact]
    public void AUfoOnTheGroundIsAskedForItsLiftSpeedWhereItLifts()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"],
            finalRules: "ufos: [{type: UFO_HUNTER, speedMax: 2147483647, raceBonus: {RACE_A: {speedMax: 1}}}]\n");
        var snapshot = CreateUfoTransitCampaign(content, Start).Capture();
        var campaign = Restore(content, With(snapshot, Land(snapshot.World.Ufos[0], 10)));
        AdvanceUnblocked(campaign, 1);
        AssertTimeRefused(campaign, "UFO speed is invalid.");
    }

    [Fact]
    public void AUfoIsAskedForTheSpeedOfItsNextLegWhereItArrives()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"],
            finalRules: "ufos: [{type: UFO_HUNTER, speedMax: 2147483647, raceBonus: {RACE_A: {speedMax: 1}}}]\n");
        var snapshot = CreateUfoTransitCampaign(content, Start).Capture();
        AssertTimeRefused(Restore(content, With(snapshot, snapshot.World.Ufos[0] with { Longitude = 0.99999, Latitude = 0.6 })),
            "UFO waypoint arrival requires mission simulation.");
    }

    [Fact]
    public void AUfoThatEndsAtItsLastWaypointDoesNotRechargeItsShield()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], FullShield);
        var snapshot = CreateUfoTransitCampaign(content, Start).Capture();
        var ufo = snapshot.World.Ufos[0] with { Longitude = 0.99999, Latitude = 0.6, Shield = NearlyFull };
        var last = content.RuntimeRules.UfoTrajectories[content.RuntimeRules.UfoTrajectories.GetRequired(ufo.TrajectoryId)].Value.Waypoints.Count - 1;
        var campaign = Restore(content, With(snapshot, ufo with { TrajectoryPoint = last }));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(UfoStatus.Destroyed, Assert.Single(campaign.Capture().World.Ufos).Status);
        AssertTimeRefused(Restore(content, With(snapshot, ufo)), Shield);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnEscortOnTheGroundNeedsItsWaypointWhereItsLeaderIsRemoved(bool waypoint)
    {
        // One that flies is asked before its step; a landed one is not, and Target::~Target would leave it a pointer to the deleted UFO.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-hunting.rul"]);
        var snapshot = CreateUfoTransitCampaign(content, Start).Capture();
        var leader = snapshot.World.Ufos[0] with { Status = UfoStatus.Destroyed };
        var escort = Land(snapshot.World.Ufos[0], 100) with
        {
            UniqueId = 10,
            Id = 4,
            HunterKiller = true,
            Escort = true,
            Escorting = true,
            OriginalWaypoint = waypoint ? new(1.0, 0.6) : null,
            Destination = new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, leader.Id, leader.Longitude, leader.Latitude) { UniqueId = leader.UniqueId },
        };
        var campaign = Restore(content, With(snapshot, leader, escort));
        if (!waypoint)
        {
            AssertTimeRefused(campaign, HuntState);
            return;
        }
        AdvanceUnblocked(campaign, 1);
        var after = Assert.Single(campaign.Capture().World.Ufos);
        Assert.Equal((10, false, new WorldPosition(1.0, 0.6)), (after.UniqueId, after.Escorting, after.Destination!.Position));
    }

    [Theory]
    [InlineData("shieldCapacity: 2147483647, raceBonus: {RACE_A: {shieldCapacity: 1}}", false)]
    [InlineData("shieldRechargeInGeoscape: 2147483647, raceBonus: {RACE_A: {shieldRechargeInGeoscape: 1}}", false)]
    [InlineData("shieldCapacity: 100", true)]
    public void AnAssaultAsksTheUfosNumbersBeforeTheDefenseWindowOpens(string stats, bool opens)
    {
        // The answer to the window is a command, which has no shadow to refuse on; its UFO does not recharge as it arrives.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"],
            "facilities: [{type: DEF_NUMBERS, mapName: LOGISTICS, defense: 1, hitRatio: 0, size: 1}]\nufos: [{type: UFO_HUNTER, " + stats + "}]\n");
        var snapshot = Assault(content).WithFacility("DEF_NUMBERS");
        var campaign = Restore(content, With(snapshot, snapshot.World.Ufos[0] with { Shield = opens ? -2 : 0 }));
        if (!opens)
        {
            AssertTimeRefused(campaign, Statistics);
            return;
        }
        // A shield that only a recharge refuses is no matter here.
        Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<BaseDefenseStarted>());
        Assert.Single(campaign.Execute(new ResolveBaseDefense(snapshot.Bases[0].Id, Fire: true)).Events.OfType<BaseDefenseResolved>());
        Assert.Null(campaign.QueryFault());
    }

    private const string Missiles = "ufos: [{type: UFO_HUNTER, missilePower: 3}]\n";

    /// <summary>A UFO that reaches the base in the next tick, by the trajectory of an assault.</summary>
    private static CampaignSnapshot Assault(RuntimeContent content)
    {
        var snapshot = CreateSnapshot(content, "Assault");
        var owner = snapshot.Bases[0];
        return snapshot with
        {
            Time = Start,
            World = snapshot.World with
            {
                Missions = [new AlienMissionSnapshot(4, "MISSION_RETALIATION", "REGION", "RACE_A", 1, 0, 1500, 1, -1)],
                Ufos = [new UfoSnapshot(9, "UFO_HUNTER", 4, "__RETALIATION_ASSAULT_RUN", 0, owner.Longitude - 0.0001, owner.Latitude, UfoStatus.Flying, WorldAltitudes.High)
                {
                    Id = 3,
                    Speed = 1000,
                    MissionWaveNumber = 0,
                    Destination = WorldTargetReference.ForWaypoint(0, new(owner.Longitude, owner.Latitude)),
                }],
            },
        };
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    // Without missiles the attack stops no hunter: the defenders' battle comes first.
    [InlineData(false, false, false)]
    public void AMissileAttackNeedsTheWaypointOfEveryHunterOfTheBasesCrafts(bool missiles, bool waypoint, bool refused)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], missiles ? Missiles : "");
        var snapshot = Assault(content);
        var owner = snapshot.Bases[0];
        var craft = owner.Crafts[0];
        var hunter = Land(snapshot.World.Ufos[0], 100) with
        {
            UniqueId = 10,
            Id = 4,
            TrajectoryId = "TRAJ_PATROL",
            HunterKiller = true,
            Hunting = true,
            OriginalWaypoint = waypoint ? new(1.0, 0.6) : null,
            Destination = new(WorldTargetKind.Craft, craft.RuleId, craft.Id, owner.Longitude, owner.Latitude),
        };
        var campaign = Restore(content, With(snapshot, snapshot.World.Ufos[0], hunter));
        if (refused)
        {
            AssertTimeRefused(campaign, HuntState);
            return;
        }
        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
        Assert.Empty(events.OfType<CampaignActionBlocked>());
        Assert.Equal(missiles ? 1 : 0, events.OfType<BaseDamagedByMissiles>().Count());
        Assert.Equal(!missiles, campaign.Capture().World.Ufos.Single(static ufo => ufo.UniqueId == 10).Hunting);
    }

    [Fact]
    public void AnAssaultWhoseWaveItsMissionDoesNotHaveRefusesTheTick()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = Assault(content);
        AssertTimeRefused(Restore(content, With(snapshot, snapshot.World.Ufos[0] with { MissionWaveNumber = 99 })), Arrival);
    }

    [Theory]
    [InlineData(0.4, false)]
    [InlineData(0.21, true)]
    public void TheNumbersOfABaseAreAskedOnlyByAUfoThatSeesIt(double longitude, bool refused)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], "ufos: [{type: UFO_SCOUT, sightRange: 268}]\n");
        var snapshot = CreateUfoTransitCampaign(content, new(1, 1, 1, 1999, 1, 9, 55), "UFO_SCOUT", 2200, trajectoryId: "TRAJ_PATROL")
            .Capture().WithFacility("MIND_SCREEN_INVALID");
        var campaign = Restore(content, With(snapshot, snapshot.World.Ufos[0] with { TrajectoryPoint = 2, Longitude = longitude, Latitude = 0.1 }));
        if (refused) AssertTimeRefused(campaign, DetectionInputs);
        else AdvanceUnblocked(campaign, 1);
    }

    [Theory]
    [InlineData(0.21, int.MaxValue, false)]
    [InlineData(0.21, 4, false)]
    [InlineData(1.5, int.MaxValue, true)]
    [InlineData(1.5, 4, true)]
    public void AContactNumberIsAskedOnlyForAUfoThatIsDetected(double longitude, int next, bool plays)
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = CreateUfoTransitCampaign(content, new(1, 1, 1, 1999, 1, 29, 55), "UFO_SCOUT", 2200).Capture()
            .WithFacility("RADAR_HYPER_TEST").WithNextId("STR_UFO", next);
        var ufo = snapshot.World.Ufos[0] with { Id = 0, Longitude = longitude, Latitude = 0.1 };
        var campaign = Restore(content, With(snapshot, ufo, ufo with { UniqueId = 10, Id = 4, Longitude = 1.5, Detected = true }));
        if (!plays)
        {
            AssertTimeRefused(campaign, next == 4 ? "A new STR_UFO identity 4 is already held by another UFO." : OutOfRange("the half hour's tick"));
            return;
        }
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(0, campaign.Capture().World.Ufos[0].Id);
    }

    [Fact]
    public void AValueOfADetectionScriptWithoutAHandlerIsARefusalOfTheTick()
    {
        // No content reaches these: a script with such a call is refused before it runs.
        var rules = StrategicReadinessTestContent.Load("strategic-world.rul").RuntimeRules;
        var armor = rules.Armors.Rules[0].Value;
        foreach (var ask in new Func<object?>[]
        {
            () => CampaignTimeScriptValues.Value("Time.none", Start),
            () => WorldDetectionArmorLinks.Value("RuleArmor.none", armor, 0, rules),
            () => CampaignWorld.DetectionArmorValue("RuleArmor.none", armor),
            () => CampaignWorld.DetectionSoldierStat("RuleSoldier.none", rules.Soldiers.Rules[0].Value),
            () => CampaignWorld.DetectionCraftRuleValue("RuleCraft.none", rules.Crafts.Rules[0].Value),
            () => WorldDetectionItemQueries.Value("RuleItem.none", rules.Items.Rules[0].Value),
            () => WorldDetectionRuleQueries.Value("RuleItem.none", new object(), rules),
            () => WorldDetectionTextQueries.Value(new object()),
        })
            Assert.EndsWith("has no handler.", Assert.Throws<UnsupportedTickException>(ask).Reason, StringComparison.Ordinal);
    }
}
