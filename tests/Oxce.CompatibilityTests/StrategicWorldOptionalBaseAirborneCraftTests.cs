using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldOptionalBaseAirborneCraftTests
{
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(5, false, false)]
    [InlineData(0, true, false)]
    [InlineData(5, true, false)]
    [InlineData(0, false, true)]
    [InlineData(5, false, true)]
    [InlineData(0, true, true)]
    [InlineData(5, true, true)]
    public void EqualSpeedOptionalReturnsPreserveFuelHuntingAndOrderedCraftEscort(int takeoff, bool escort, bool hunter)
    {
        TestFixtures.LoadVerifiedManifest("strategic-alien-base-cleanup");
        TestFixtures.LoadVerifiedManifest("strategic-world");
        TestFixtures.LoadVerifiedManifest("strategic-hunting");
        var content = StrategicWorldOptionalBaseCraftTests.Content();
        var deletedContent = StrategicWorldOptionalBaseCraftTests.Content("CORE");
        var survivedContent = StrategicWorldOptionalBaseCraftTests.Content("");
        HashSet<bool> outcomes = [];
        for (ulong seed = 1; seed <= 32; seed++)
        {
            var initial = Snapshot(content, seed, takeoff, escort, hunter);
            var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed));
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            var deleted = after.CompletedResearch.Contains("BONUS");
            outcomes.Add(deleted);
            var craft = after.Bases[0].Crafts[0].Logistics!;
            Assert.Equal("STR_OUT", craft.Status);
            Assert.Equal(6000, craft.Speed);
            Assert.Equal(940, craft.Fuel);
            Assert.Equal(Math.Max(0, takeoff - 1), craft.Takeoff);
            Assert.Equal(deleted ? WorldTargetKind.Base : WorldTargetKind.AlienBase, craft.Destination!.Kind);
            var target = deleted ? new WorldPosition(after.Bases[0].Longitude, after.Bases[0].Latitude) : new(0.4, 0.2);
            var expected = takeoff > 0 ? new WorldPosition(1, 0.6) : WorldGeometry.Move(new(1, 0.6), target, WorldGeometry.RadianSpeed(6000));
            Assert.Equal(expected, new(craft.Longitude, craft.Latitude));
            if (escort)
            {
                var follower = after.Bases[0].Crafts[1].Logistics!;
                Assert.Equal(WorldTargetKind.Craft, follower.Destination!.Kind);
                Assert.Equal(after.Bases[0].Crafts[0].Id, follower.Destination.Id);
                Assert.Equal(940, follower.Fuel);
                Assert.Equal(WorldGeometry.Move(new(1.0004, 0.6002), expected, WorldGeometry.RadianSpeed(6000)), new(follower.Longitude, follower.Latitude));
            }
            if (hunter)
            {
                var ufo = Assert.Single(after.World.Ufos);
                Assert.True(ufo.Hunting);
                Assert.Equal(after.Bases[0].Crafts[0].Id, ufo.Destination!.Id);
            }
            var control = CampaignState.Restore(initial, deleted ? deletedContent : survivedContent, new SplitMix64RandomSource(seed));
            AdvanceUnblocked(control, 1);
            Assert.Equivalent(control.Capture(), after, strict: true);
            campaign = ReloadRepeatedly(content, campaign, seed, "optional-base-airborne-craft.sav", 3, after);
            AssertContinuesLike(control, campaign, 1);
        }
        Assert.Equal(2, outcomes.Count);
    }

    [Fact]
    public void AnAirborneCraftOfAnUnnamedBaseIsForecastLikeANamedOneUnderUncertainResearch()
    {
        // UncertainCraftBaseReturnReason refused an airborne craft of an unnamed base; the reference never reads the name.
        TestFixtures.LoadVerifiedManifest("strategic-alien-base-cleanup");
        TestFixtures.LoadVerifiedManifest("strategic-world");
        var content = StrategicWorldOptionalBaseCraftTests.Content();
        HashSet<bool> outcomes = [];
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var initial = Snapshot(content, seed, 0, false, false);
            var named = CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed));
            var unnamed = CampaignState.Restore(initial with { Bases = [initial.Bases[0] with { Name = "" }] }, content,
                new SplitMix64RandomSource(seed));
            AdvanceUnblocked(named, 1);
            AdvanceUnblocked(unnamed, 1);
            var expected = named.Capture();
            outcomes.Add(expected.CompletedResearch.Contains("BONUS"));
            Assert.Equivalent(expected with { ResearchDiary = [.. expected.ResearchDiary.Select(entry => entry.SourceName == expected.Bases[0].Name ? entry with { SourceName = "" } : entry)], Bases = [expected.Bases[0] with { Name = "" }] }, unnamed.Capture(), strict: true);
            var reloaded = ReloadRepeatedly(content, unnamed, seed, "optional-base-unnamed-airborne.sav", 2, unnamed.Capture());
            AdvanceUnblocked(named, 1);
            AdvanceUnblocked(reloaded, 1);
            var next = named.Capture();
            Assert.Equivalent(next with { ResearchDiary = [.. next.ResearchDiary.Select(entry => entry.SourceName == next.Bases[0].Name ? entry with { SourceName = "" } : entry)], Bases = [next.Bases[0] with { Name = "" }] }, reloaded.Capture(), strict: true);
        }
        Assert.Equal(2, outcomes.Count);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(5, false)]
    [InlineData(0, true)]
    [InlineData(5, true)]
    public void AnAirborneCraftOfAnUnnamedBaseWithDifferentFuelBurnsIsForecastLikeANamedOnes(int takeoff, bool escort)
    {
        // UncertainEscortFuelReason also refused an unnamed base once the two research outcomes burn different fuel; the
        // reference never reads the name (S15e).
        TestFixtures.LoadVerifiedManifest("strategic-alien-base-cleanup");
        TestFixtures.LoadVerifiedManifest("strategic-world");
        var content = StrategicWorldOptionalBaseCraftTests.Content();
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var initial = Snapshot(content, seed, takeoff, escort, false).WithCraft("SHIP", craft => craft with
            { Logistics = craft.Logistics! with { Longitude = 0.2, Latitude = 0.1, Speed = 3000 } });
            var named = CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed));
            var unnamed = CampaignState.Restore(initial with { Bases = [initial.Bases[0] with { Name = "" }] }, content,
                new SplitMix64RandomSource(seed));
            var expected = named.Execute(new AdvanceCampaignTime(1)).Events;
            var events = unnamed.Execute(new AdvanceCampaignTime(1)).Events;
            Assert.Equal(expected.Select(static e => e.GetType()), events.Select(static e => e.GetType()));
            Assert.Equal(expected.OfType<CampaignActionBlocked>().Select(static e => e.Reason),
                events.OfType<CampaignActionBlocked>().Select(static e => e.Reason));
            Assert.Empty(events.OfType<CampaignActionBlocked>());
        }
    }

    [Fact]
    public void ChangedSpeedArrivalAndMalformedTakeoffKeepPreciseAtomicBoundaries()
    {
        var content = StrategicWorldOptionalBaseCraftTests.Content();
        var initial = Snapshot(content, 17, 0, false, false);
        var threshold = WorldFlight.FuelLimit(false, 6000, WorldGeometry.Distance(new(1, 0.6),
            new(initial.Bases[0].Longitude, initial.Bases[0].Latitude)));
        initial = initial.WithCraft("SHIP", craft => craft with { Logistics = craft.Logistics! with { Speed = 3000, Fuel = threshold + 60 } });
        AssertTimeBlocked(CampaignState.Restore(initial, content, new SplitMix64RandomSource(17)),
            "Alien base self-destruction requires craft speed alternatives for uncertain research.");
        initial = Snapshot(content, 17, 0, false, false).WithCraft("SHIP", craft => craft with
        { Logistics = craft.Logistics! with { Longitude = 0.2, Latitude = 0.1 } });
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        AdvanceUnblocked(campaign, 1);
        var after = campaign.Capture();
        Assert.Equal(after.CompletedResearch.Contains("BONUS"), after.Bases[0].Crafts[0].Logistics!.Status != "STR_OUT");
        initial = initial.WithCraft("SHIP", craft => craft with { Logistics = craft.Logistics! with { Takeoff = 5 } });
        campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        AdvanceUnblocked(campaign, 1);
        after = campaign.Capture();
        Assert.Equal(after.CompletedResearch.Contains("BONUS"), after.Bases[0].Crafts[0].Logistics!.Status != "STR_OUT");
        initial = Snapshot(content, 17, -1, false, false);
        AssertTimeBlocked(CampaignState.Restore(initial, content, new SplitMix64RandomSource(17)),
            "Airborne craft fuel or takeoff state is out of range.");
    }

    [Fact]
    public void NearHomeOptionalReturnUsesNativeEquality()
    {
        TestFixtures.LoadVerifiedManifest("strategic-world");
        var content = StrategicWorldOptionalBaseCraftTests.Content();
        var initial = Snapshot(content, 17, 5, false, false);
        initial = initial.WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with
            {
                Longitude = Math.BitIncrement(initial.Bases[0].Longitude),
                Latitude = initial.Bases[0].Latitude,
            },
        });
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        AdvanceUnblocked(campaign, 1);
        var after = campaign.Capture();
        Assert.Equal(after.CompletedResearch.Contains("BONUS"), after.Bases[0].Crafts[0].Logistics!.Status != "STR_OUT");
    }

    internal static CampaignSnapshot Snapshot(RuntimeContent content, ulong seed, int takeoff, bool escort, bool hunter)
    {
        var initial = StrategicWorldOptionalBaseCraftTests.Snapshot(content, seed, "STR_OUT").WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with { Speed = 6000, Fuel = 1000, Takeoff = takeoff, Longitude = 1, Latitude = 0.6 },
        });
        if (hunter)
        {
            var source = StrategicWorldOptionalBaseAutoPatrolTests.Snapshot(content, seed, "STR_READY").World;
            initial = initial with { World = initial.World with { Missions = [initial.World.Missions[0] with { LiveUfos = 1 }], Ufos = source.Ufos } };
        }
        if (escort)
        {
            var leader = initial.Bases[0].Crafts[0];
            var follower = leader with
            {
                Id = 2,
                Logistics = leader.Logistics! with
                {
                    Takeoff = 0,
                    Longitude = 1.0004,
                    Latitude = 0.6002,
                    Destination = new(WorldTargetKind.Craft, "SHIP", leader.Id, 1, 0.6),
                },
            };
            initial = initial with { Bases = [initial.Bases[0] with { Crafts = [leader, follower] }] };
        }
        return initial;
    }
}
