using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// What the tick checks of a mission that an alien base sends in the same tick, daily or against a craft: no forecast sees such a
/// mission, so that its execution on the shadow checks it (ADR 0058). Every case has the plain mission as its control.
/// </summary>
public sealed class StrategicGeneratedMissionCheckTests
{
    private const string Scout = "objective: 0\n    waves: [{ufo: UFO_SCOUT, count: 1, trajectory: TRAJ_SPAWN_FIXED, timer: 0}]";
    private const string Base = "objective: 2\n    spawnZone: 1\n    siteType: CHECK_NEW_BASE\n    waves: [{ufo: UNDEFINED, count: 1, trajectory: TRAJ_SPAWN_FIXED, timer: 0}]";
    private const string Assault = "objective: 4\n    skipScoutingPhase: true\n    waves: [{ufo: UFO_SCOUT, count: 1, trajectory: TRAJ_SPAWN_FIXED, timer: 0}]";
    private const string AssaultRun = "ufoTrajectories:\n  - {id: __RETALIATION_ASSAULT_RUN, waypoints: [[0, 3, 100], [5, 0, 100]]}\n";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePlainMissionsPlay(bool hunting)
    {
        AssertPlays(hunting, Scout);
        AssertPlays(hunting, Base);
        AssertPlays(hunting, Assault, AssaultRun);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAssaultReadsItsSourceAndItsRun(bool hunting)
    {
        AssertRefused(hunting, Assault.Replace("trajectory: TRAJ_SPAWN_FIXED", "trajectory: UNDEFINED", StringComparison.Ordinal), AssaultRun,
            "Retaliation assault spawning requires a source trajectory.");
        AssertRefused(hunting, Assault, "ufoTrajectories:\n  - {delete: __RETALIATION_ASSAULT_RUN}\n", "Retaliation assault spawning requires the assault trajectory.");
        AssertRefused(hunting, Assault, "ufoTrajectories:\n  - {id: __RETALIATION_ASSAULT_RUN, groundTimer: 5, waypoints: [[0, 0, 100], [5, 0, 100]]}\n",
            "The retaliation assault trajectory starts on the ground, where the reference sets no ground timer.");
        AssertRefused(hunting, Assault.Replace("ufo: UFO_SCOUT", "ufo: UNDEFINED", StringComparison.Ordinal), AssaultRun,
            "Retaliation assault spawning requires a UFO rule.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABaseThatNoSaveCouldHoldIsNotBuilt(bool hunting)
    {
        AssertRefused(hunting, Base, "", "Base objective hunting timer cannot be negative.", newBase: "huntMissionMaxFrequency: -5");
        AssertRefused(hunting, Base, "", "Base objective marker is another kind of target's type name.", newBase: "markerName: STR_UFO");
        AssertRefused(hunting, Base.Replace("CHECK_NEW_BASE", "UNDEFINED", StringComparison.Ordinal), "",
            "Base objective references an unavailable deployment.");
        AssertRefused(hunting, Base.Replace("    siteType: CHECK_NEW_BASE\n", "", StringComparison.Ordinal),
            "globe:\n  textures:\n    - {id: 10, deployments: {CHECK_BASE: 0, CHECK_NEW_BASE: 0}}\n",
            "Base objective texture weights select an unavailable deployment.");
        // Two folds would bring the latitude back; Target's setters fold once.
        AssertRefused(hunting, Base, "allowAlienBasesOnWrongTextures: true\nregions:\n  - type: REGION\n    areas: [[0, 360, -90, 600]]\n    missionZones: [[[8, 8, 2, 2]], [[8, 8, 400, 400]]]\n",
            "A mission area can generate an invalid alien base position.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AUfoIsBornOnTheGlobe(bool hunting)
    {
        // Only the run's first zone is off the globe: an arrival would refuse the zones after it as well.
        const string Places = "regions:\n  - type: REGION\n    missionZones: [[[8, 8, 2, 2]], [[8, 8, 2, 2]], [[8, 8, 2, 2]], [[8, 8, 2, 2]], [[8, 8, 400, 400]]]\n";
        AssertRefused(hunting, Scout, Places, "A mission area can generate an invalid UFO waypoint.");
        AssertRefused(hunting, Scout.Replace("objective: 0", "objective: 5", StringComparison.Ordinal), Places, "A mission area can generate an invalid UFO waypoint.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEscortHasASpeedOfItsRule(bool hunting) =>
        AssertRefused(hunting, "objective: 0\n    waves: [{ufo: CHECK_ESCORT, count: 1, trajectory: CHECK_STILL, timer: 0, hunterKillerPercentage: 100, escort: true}]",
            "ufos:\n  - {type: CHECK_ESCORT, speedMax: -5, damageMax: 50}\nufoTrajectories:\n  - {id: CHECK_STILL, waypoints: [[5, 3, 0], [5, 3, 0]]}\n",
            "UFO escort speed exceeds the supported range.");

    [Fact]
    public void ADailyMissionIsReadBeforeTheLimitAndItsPlaceAfterIt()
    {
        const string Undefined = "Alien base generation references an undefined alien mission.";
        AssertRefused(false, Scout, "", Undefined, hunted: "UNDEFINED");
        // The reference throws for the name before it looks at the limit, and for all else only past it.
        AssertTimeRefused(Spent(Content(false, Scout, hunted: "UNDEFINED")), Undefined);
        AdvanceUnblocked(Spent(Content(false, Scout, weights: "UNDEFINED: 1")), 1);
        AssertRefused(false, Scout, "", "Alien base mission references an undefined region.", weights: "UNDEFINED: 1");
        AssertRefused(false, Scout, "", "Alien base mission selects an empty region.", weights: "\"\": 1");
        // The mission's own timer, with half of it added by the draw.
        var content = Content(false, Scout.Replace("timer: 0", "timer: 2147483647", StringComparison.Ordinal));
        AssertTimeRefusedByItsDraws(content, Initial(content, false), OutOfRange("the day's tick"), static after => after.World.Missions.Count == 1);

        static CampaignState Spent(RuntimeContent content)
        {
            var initial = Initial(content, false);
            return CampaignState.Restore(initial with
            { World = initial.World with { AlienBases = [initial.World.AlienBases[0] with { GenMissionCount = 1 }] } }, content, new SplitMix64RandomSource(17));
        }
    }

    [Fact]
    public void ADailyMissionAgainstAPlayerBaseLocatesEveryBase()
    {
        const string Unlocated = "Alien base mission cannot locate a player base region.";
        var content = Content(false, "targetBaseOdds: 100\n    " + Scout);
        var initial = Initial(content, false);
        AdvanceUnblocked(CampaignState.Restore(initial, content, new SplitMix64RandomSource(17)), 1);
        // No region reaches 31 degrees east. The base that is drawn is another one with some seeds, which the reference does not ask.
        var second = initial.Bases[0] with
        { Id = initial.Bases.Max(static owner => owner.Id) + 1, Name = "Far base", Longitude = 0.55, Crafts = [], Soldiers = [], Transfers = [], Productions = [] };
        for (ulong seed = 1; seed <= 8; seed++)
            AssertTimeRefused(CampaignState.Restore(initial with { RandomState = seed, Bases = [.. initial.Bases, second] }, content, new SplitMix64RandomSource(seed)), Unlocated);
        AssertTimeRefused(CampaignState.Restore(initial with { Bases = [] }, content, new SplitMix64RandomSource(17)),
            "Alien base mission has no player base to target.");
    }

    [Fact]
    public void AHuntReadsItsMissionAndItsRegion()
    {
        AssertRefused(true, Scout, "", "Alien base hunting references an undefined mission.", hunted: "UNDEFINED");
        AssertRefused(true, Scout, "regions:\n  - {type: REGION, missionRegion: UNDEFINED}\n", "Alien base hunting references an undefined fallback region.");
        // No region reaches 31 degrees east.
        var content = Content(true, Scout);
        var initial = Initial(content, true);
        var place = new WorldPosition(0.55, 0.1);
        initial = initial.WithCraft("SHIP", craft => craft with { Logistics = craft.Logistics! with { Longitude = place.Longitude, Latitude = place.Latitude } });
        initial = initial with
        { World = initial.World with { AlienBases = [initial.World.AlienBases[0] with { Longitude = place.Longitude, Latitude = place.Latitude }] } };
        AssertTimeRefused(CampaignState.Restore(initial, content, new SplitMix64RandomSource(17)), "Alien base hunting cannot locate its source region.");
    }

    [Fact]
    public void AHuntCountsTheMissionsUfosAndBasesThatASaveMayHold()
    {
        var content = Content(true, Scout);
        var initial = Initial(content, true).WithNextId("ALIEN_MISSIONS", 200_000).WithNextId("STR_UFO_UNIQUE", 200_000);
        var idle = new AlienMissionSnapshot(1, "MISSION_SCOUT", "REGION", "RACE_A", 0, 0, 30_000, 0, -1);
        CampaignSnapshot Missions(int count) => initial with
        { World = initial.World with { Missions = [.. Enumerable.Range(1, count).Select(id => idle with { Id = id })] } };
        AssertTimeRefused(CampaignState.Restore(Missions(100_000), content, new SplitMix64RandomSource(17)),
            "Alien mission IDs or population exceed the supported limit.");
        AdvanceUnblocked(CampaignState.Restore(Missions(99_999), content, new SplitMix64RandomSource(17)), 1);
        // The UFO of the hunt would be one too many.
        CampaignSnapshot Ufos(int count) => initial with
        {
            World = initial.World with
            {
                Missions = [idle with { NextWave = 1, SpawnCountdown = 30_000, LiveUfos = count }],
                Ufos = [.. Enumerable.Range(1, count).Select(id => new UfoSnapshot(id, "UFO_SCOUT", 1, "TRAJ_SPAWN_FIXED", 0, 1, 1, UfoStatus.IgnoreMe, WorldAltitudes.High))],
            },
        };
        AssertTimeRefused(CampaignState.Restore(Ufos(100_000), content, new SplitMix64RandomSource(17)),
            "World UFO population exceeds the supported limit.");
        content = Content(true, Base);
        initial = Initial(content, true);
        initial = initial with
        {
            World = initial.World with
            { AlienBases = [initial.World.AlienBases[0], .. Enumerable.Range(1, 99_999).Select(static id => new AlienBaseSnapshot(id, "CHECK_NEW_BASE", "RACE_A", 1, 1))] },
        };
        AssertTimeRefused(CampaignState.Restore(initial.WithNextId("CHECK_MARKER", 200_000), content, new SplitMix64RandomSource(17)),
            "Base objective population exceeds the supported limit.");
    }

    [Fact]
    public void ADailyMissionThatIsDueAtOnceHasTheRestOfItsTickCheckedAgain()
    {
        // A site of its first wave could end in the same tick, and the payload of its event changes what the rest of the tick reads.
        var content = Content(false, Scout);
        var campaign = CampaignState.Restore(Initial(content, false), content, new SplitMix64RandomSource(17));
        var profile = new CampaignTimeProfile();
        campaign.TimeProfile = profile;
        AdvanceUnblocked(campaign, 1);
        Assert.Single(campaign.Capture().World.Missions);
        // On the campaign, and on the shadow at the tick's start and after its half hour.
        Assert.Equal(3, profile.Entries.Single(static entry => entry.Name == CampaignTimeProfile.PreflightPrefix + "battle").Calls);
    }

    private static void AssertPlays(bool hunting, string mission, string extra = "")
    {
        var content = Content(hunting, mission, extra);
        var campaign = CampaignState.Restore(Initial(content, hunting), content, new SplitMix64RandomSource(17));
        AdvanceUnblocked(campaign, 1);
        Assert.True(campaign.Capture().NextIds["ALIEN_MISSIONS"] > 1);
        Reload(content, campaign, 17, "generated-mission-check.sav");
    }

    private static void AssertRefused(bool hunting, string mission, string extra, string reason, string newBase = "", string hunted = "CHECK_MISSION", string weights = "REGION: 1")
    {
        var content = Content(hunting, mission, extra, newBase, hunted, weights);
        AssertTimeRefused(CampaignState.Restore(Initial(content, hunting), content, new SplitMix64RandomSource(17)), reason);
    }

    private static CampaignSnapshot Initial(RuntimeContent content, bool hunting)
    {
        var initial = StrategicGeneratedRetaliationTests.Initial(content, hunting, targeted: false);
        return initial with { World = initial.World with { AlienBases = [initial.World.AlienBases[0] with { DeploymentId = "CHECK_BASE" }] } };
    }

    private static RuntimeContent Content(bool hunting, string mission, string extra = "", string newBase = "", string hunted = "CHECK_MISSION",
        string weights = "REGION: 1") =>
        StrategicReadinessTestContent.Load(["strategic-world.rul"], $$$"""
alienDeployments:
  - {type: CHECK_NEW_BASE, alienBase: true, {{{(newBase.Length == 0 ? "markerName: CHECK_MARKER" : newBase)}}}}
  - type: CHECK_BASE
    alienBase: true
    markerName: STR_ALIEN_BASE
    genMission: {{{{(hunting ? "CHECK_MISSION" : hunted)}}}: 1}
    genMissionFreq: {{{(hunting ? 0 : 100)}}}
    genMissionLimit: 1
    baseDetectionRange: {{{(hunting ? 100 : 0)}}}
    baseDetectionChance: 100
    huntMissionMaxFrequency: 5400
    huntMissionWeights: {0: {{{{hunted}}}: 1}}
alienMissions:
  - type: CHECK_MISSION
    regionWeights: {0: {{{{weights}}}}}
    {{{mission}}}
{{{extra}}}
""", extraRulesAfterOverlays: true);
}
