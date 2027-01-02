using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The UFO movement forecast's cases that an execution decides (S15): a UFO in a battle and one without a mission run as the
/// reference's <c>Ufo::think</c> runs them. Both states last, so a five-second tick with one runs on the campaign itself (ADR
/// 0058) and plays as on a shadow. A UFO that cannot take its next waypoint is refused by the shadow's execution with the
/// reason the forecast gave (the arrival tests of the transit, landing, research and site-research classes). The
/// destination cases (no destination, a destination that is not the UFO's own waypoint) cannot be reached: a restore
/// gives every UFO that is not hunting or escorting a waypoint of its own.
/// </summary>
public sealed class StrategicWorldUfoMovementPromotionTests
{
    // The staged mode promotes the ticks without an event too.
    public StrategicWorldUfoMovementPromotionTests() => CampaignState.StageEveryTick = false;

    private static CampaignState Build(Func<UfoSnapshot, UfoSnapshot> change, ulong seed = 40)
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var campaign = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0));
        var snapshot = campaign.Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        return CampaignState.Restore(snapshot with
        {
            World = snapshot.World with { Ufos = [change(ufo)] },
        }, content, new SplitMix64RandomSource(seed));
    }

    [Fact]
    public void AFlyingUfoInABattleIsNotMovedWhereItsSpeedIsZero()
    {
        // The restore zeroes the speed of a UFO in a battle, so stepping it does not move it; the control keeps its speed.
        var promoted = Build(static ufo => ufo with { InBattlescape = true });
        var control = Build(static ufo => ufo);
        var before = promoted.Capture().World.Ufos[0];
        var ticks = CampaignState.PromotedTicks;
        AdvanceUnblocked(promoted, 1);
        Assert.Equal(ticks, CampaignState.PromotedTicks);
        var after = Assert.Single(promoted.Capture().World.Ufos);
        Assert.Equal(before.Position, after.Position);
        Assert.True(after.InBattlescape);
        Assert.NotEqual(0, control.Capture().World.Ufos[0].Speed);
        AdvanceOne(control);
        Assert.NotEqual(before.Position, control.Capture().World.Ufos[0].Position);
    }

    [Theory]
    [InlineData(20, 40)]
    [InlineData(5, 41)]
    public void ALandedUfoInABattleCountsDownAndLiftsAsTheReferenceThinks(int seconds, ulong seed)
    {
        // Ufo::think for a landed UFO reads only its timer; the battle flag changes nothing. Skipping an in-battle UFO
        // would leave the timer at its value, and the lifted UFO would stay landed.
        Func<UfoSnapshot, UfoSnapshot> land = ufo => ufo with
        {
            Status = UfoStatus.Landed,
            Altitude = WorldAltitudes.Ground,
            SecondsRemaining = seconds,
            InBattlescape = true,
        };
        var promoted = Build(land, seed);
        var control = Build(land, seed);
        var plain = Build(ufo => land(ufo) with { InBattlescape = false }, seed);
        var ticks = CampaignState.PromotedTicks;
        AdvanceUnblocked(promoted, 1);
        // The lift is an event, the countdown is none.
        Assert.Equal(ticks + (seconds == 5 ? 1 : 0), CampaignState.PromotedTicks);
        AdvanceUnblocked(plain, 1);
        var after = Assert.Single(promoted.Capture().World.Ufos);
        var expected = Assert.Single(plain.Capture().World.Ufos);
        Assert.Equal(seconds == 5 ? UfoStatus.Flying : UfoStatus.Landed, after.Status);
        if (seconds != 5) Assert.Equal(seconds - 5, after.SecondsRemaining);
        // The restore zeroed the battle UFO's speed; everything else is what the UFO outside a battle became.
        Assert.Equivalent(expected with
        {
            InBattlescape = true,
            Speed = after.Speed,
            SpeedLongitude = after.SpeedLongitude,
            SpeedLatitude = after.SpeedLatitude,
            SpeedRadian = after.SpeedRadian,
        }, after, strict: true);
        Assert.Equal(plain.Capture().RandomState, promoted.Capture().RandomState);
        // A save round trip keeps what later ticks read: the reloaded campaign continues like the never-saved control
        // (a lifted UFO in a battle reloads with its speed zeroed, so only the landed one is reloaded).
        if (seconds == 5) return;
        AdvanceUnblocked(control, 1);
        var reloaded = Reload(promoted.Content, promoted, seed, "ufo-battle-promoted.sav");
        AssertContinuesLike(control, reloaded, 1);
    }

    private const string MissionLinkReason = "UFO mission link requires world simulation.";

    /// <summary>
    /// A UFO as a save before the first month carries it: <c>Ufo::load</c> reads no mission, trajectory or trajectory point
    /// then, so the UFO has mission 0 (no such mission here), no trajectory and point 0.
    /// </summary>
    private static CampaignState BuildWithoutMission(Func<UfoSnapshot, UfoSnapshot> change, CampaignTime time, ulong seed)
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = CreateUfoTransitCampaign(content, time).Capture();
        var ufo = Assert.Single(snapshot.World.Ufos);
        return CampaignState.Restore(snapshot with
        {
            MonthsPassed = -1,
            World = snapshot.World with
            {
                Missions = [],
                Ufos = [change(ufo) with { MissionId = 0, TrajectoryId = "", TrajectoryPoint = 0 }],
            },
        }, content, new SplitMix64RandomSource(seed));
    }

    private static UfoSnapshot Land(UfoSnapshot ufo, int seconds) => ufo with
    {
        Status = UfoStatus.Landed,
        Altitude = WorldAltitudes.Ground,
        SecondsRemaining = seconds,
    };

    private static readonly CampaignTime Start = new(1, 1, 1, 1999, 1, 0, 0);

    /// <summary>The control plays a tick that runs on the campaign itself on a shadow, and a promoted one without.</summary>
    private static void AssertPlaysAlikeAndContinuesAfterReload(CampaignState campaign, CampaignState control, bool promoted, ulong seed, string name)
    {
        var ticks = CampaignState.PromotedTicks;
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(ticks + (promoted ? 1 : 0), CampaignState.PromotedTicks);
        PromotedFrom(promoted ? CampaignState.NeverPromoted : CampaignTimeTrigger.FiveSeconds, () =>
        {
            AdvanceUnblocked(control, 1);
            return true;
        });
        Assert.Equal(ticks + 1, CampaignState.PromotedTicks);
        AssertSameState(control.Capture(), campaign.Capture());
        var reloaded = Reload(campaign.Content, campaign, seed, name);
        AssertContinuesLike(control, reloaded, 1);
    }

    [Fact]
    public void ALandedUfoWithNoMissionCountsDownAndTheSaveContinuesLikeTheControl()
    {
        // Ufo::load reads the mission link only after the first month and Ufo::think for a landed UFO reads only its
        // timer, so the reference plays such a tick; the forecast used to refuse it (S15b).
        var promoted = BuildWithoutMission(static ufo => Land(ufo, 20), Start, 60);
        var control = BuildWithoutMission(static ufo => Land(ufo, 20), Start, 60);
        AssertPlaysAlikeAndContinuesAfterReload(promoted, control, promoted: false, 60, "ufo-no-mission-landed.sav");
        Assert.Equal(15, Assert.Single(promoted.Capture().World.Ufos).SecondsRemaining);
    }

    [Fact]
    public void AFlyingUfoWithNoMissionMovesAndRechargesWithNoRaceBonus()
    {
        // The shield recharge reads the UFO's own stats, loaded without a race bonus (Ufo.cpp:62, :148).
        var promoted = BuildWithoutMission(static ufo => ufo, Start, 64);
        var control = BuildWithoutMission(static ufo => ufo, Start, 64);
        var before = promoted.Capture().World.Ufos[0];
        AssertPlaysAlikeAndContinuesAfterReload(promoted, control, promoted: false, 64, "ufo-no-mission-flying.sav");
        Assert.NotEqual(before.Position, promoted.Capture().World.Ufos[0].Position);
    }

    [Fact]
    public void AFlyingHunterKillerWithNoMissionRetargetsOnAShadowWithItsOwnStats()
    {
        var promoted = BuildWithoutMission(static ufo => ufo with { HunterKiller = true },
            new CampaignTime(1, 1, 1, 1999, 1, 9, 55), 63);
        var control = BuildWithoutMission(static ufo => ufo with { HunterKiller = true },
            new CampaignTime(1, 1, 1, 1999, 1, 9, 55), 63);
        AssertPlaysAlikeAndContinuesAfterReload(promoted, control, promoted: true, 63, "ufo-no-mission-hunter.sav");
    }

    [Fact]
    public void AMissionlessUfoIsRefusedWhereTheReferenceReadsTheLink()
    {
        // The lift and the arrival read the mission (and the trajectory, which such a UFO has none of): refused with the
        // reason and the campaign untouched, not an exception from a forecast.
        AssertTimeBlocked(BuildWithoutMission(static ufo => Land(ufo, 5), Start, 61), MissionLinkReason);
        AssertTimeBlocked(BuildWithoutMission(static ufo => ufo with
        {
            Longitude = ufo.Destination!.Longitude,
            Latitude = ufo.Destination.Latitude,
        }, Start, 65), MissionLinkReason);
    }

    [Theory]
    [InlineData(UfoStatus.Landed)]
    [InlineData(UfoStatus.Flying)]
    [InlineData(UfoStatus.Crashed)]
    public void AMissionlessUfoOfAnyStatusIsRefusedAtTheHalfHourWhereTheReferenceReadsItsMission(UfoStatus status)
    {
        // GeoscapeState::time30Minutes reads each UFO's mission before the status switch, a crashed UFO's included.
        var halfHour = BuildWithoutMission(ufo => status == UfoStatus.Landed ? Land(ufo, 100) : ufo with { Status = status },
            new CampaignTime(1, 1, 1, 1999, 1, 29, 55), 62);
        AssertTimeBlocked(halfHour, MissionLinkReason);
    }

    [Fact]
    public void AUfoWithNoMissionIsReadWithItsRuleStatsAndNotTheUnnamedRacesBonus()
    {
        // Ufo::load adds the mission's race bonus only with a mission (Ufo.cpp:148), so a UFO of a save before the first
        // month has the rule's radar range, where RuleUfo::getRaceBonus("") would add the unnamed bonus (S15f).
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], """
            ufos:
              - type: UFO_UNNAMED_BONUS
                speedMax: 2200
                damageMax: 50
                radarRange: 100
                raceBonus:
                  "": {radarRange: 300}
            """);
        var snapshot = CreateUfoTransitCampaign(content, Start, "UFO_UNNAMED_BONUS", 2200).Capture();
        var rule = content.RuntimeRules.Ufos[content.RuntimeRules.Ufos.GetRequired("UFO_UNNAMED_BONUS")].Value;
        Assert.Equal(400, rule.StatsForRace("").RadarRange);
        var ufo = Assert.Single(snapshot.World.Ufos);
        var campaign = CampaignState.Restore(snapshot with
        {
            MonthsPassed = -1,
            World = snapshot.World with
            {
                Missions = [],
                Ufos = [ufo with { Detected = true, MissionId = 0, TrajectoryId = "", TrajectoryPoint = 0 }],
            },
        }, content, new SplitMix64RandomSource(65));

        var target = Assert.Single(campaign.GetQuery<ICampaignWorldQuery>()!.QueryWorld().Targets,
            static target => target.Kind == WorldTargetKind.Ufo);

        Assert.Equal(100, target.RadarRange);
    }
}
