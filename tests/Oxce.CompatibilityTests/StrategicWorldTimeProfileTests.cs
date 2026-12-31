using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldTimeProfileTests
{
    [Fact]
    public void AProfileTimesEveryPhaseWithoutChangingTheCampaign()
    {
        // Counts the calls of ticks that run on the campaign itself, also in the staged mode (ADR 0058). Twenty minutes: no tick is promoted.
        CampaignState.StageEveryTick = false;
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = (CreateSnapshot(content, "Profile") with { Time = new CampaignTime(1, 1, 1, 1999, 1, 0, 0) }).WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with { Status = "STR_READY", Fuel = 100, Weapons = [], Items = new Dictionary<string, int>() },
        });
        var plain = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(5));
        var profiled = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(5));
        var profile = new CampaignTimeProfile();
        profiled.TimeProfile = profile;
        foreach (var campaign in new[] { plain, profiled })
        {
            var owner = campaign.Capture().Bases[0].Id;
            Assert.All(campaign.Execute(new DispatchCraftToWaypoint(owner, "SHIP", 1, 0.3, 0.1)).Events,
                evt => Assert.IsNotType<CampaignActionBlocked>(evt));
            AdvanceUnblocked(campaign, 240);
        }

        AssertSameState(plain.Capture(), profiled.Capture());
        Assert.Same(profile, profiled.TimeProfile);
        Assert.Null(plain.TimeProfile);
        var calls = profile.Entries.ToDictionary(static entry => entry.Name, static entry => entry.Calls);
        Assert.Equal(240, calls[CampaignTimeProfile.PreflightPrefix + "world simulation"]);
        Assert.Equal(240, calls[CampaignTimeProfile.WorldPrefix + "UfoMovementReason"]);
        Assert.Equal(240, calls[CampaignTimeProfile.WorldPrefix + "EventSchedulingReason"]);
        Assert.Equal(240, calls[CampaignTimeProfile.ApplyPrefix + "world craft movement"]);
        Assert.All(profile.Entries, static entry => Assert.True(entry.Elapsed >= TimeSpan.Zero));

        profile.Reset();
        Assert.All(profile.Entries, static entry => Assert.Equal((TimeSpan.Zero, 0L), (entry.Elapsed, entry.Calls)));
    }

    [Fact]
    public void APromotedTicksCopyHandlersAndAdoptionAreTimedWithItsChecksAndHandlersUnderTheirOwnNames()
    {
        // The calls counted below are those of the hour's two half hours, by the game's level.
        CampaignState.StageEveryTick = false;
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 0, 0)).Capture();
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(5));
        var control = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(5));
        var profile = new CampaignTimeProfile();
        campaign.TimeProfile = profile;
        AdvanceUnblocked(campaign, 720);
        Direct(() => AdvanceUnblocked(control, 720));

        AssertSameState(control.Capture(), campaign.Capture());
        var calls = profile.Entries.ToDictionary(static entry => entry.Name, static entry => entry.Calls);
        foreach (var step in new[] { "shadow copy", "shadow preflight", "handlers", "validation", "adoption" })
            Assert.Equal(2, calls[CampaignTimeProfile.PromotionPrefix + step]);
        Assert.Equal(5, calls.Keys.Count(static name => name.StartsWith(CampaignTimeProfile.PromotionPrefix, StringComparison.Ordinal)));
        // Every tick's handlers are recorded once, on the shadow or not. A promoted tick is preflighted on the shadow only, at its
        // start and after its half-hour level; what holds the clock is checked on the campaign too.
        Assert.Equal(720, calls[CampaignTimeProfile.ApplyPrefix + "world craft movement"]);
        Assert.Equal(722, calls[CampaignTimeProfile.PreflightPrefix + "world simulation"]);
        Assert.Equal(724, calls[CampaignTimeProfile.PreflightPrefix + "destroyed crafts"]);
    }
}
