using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The staged mode (<c>OXCE_VERIFY_STAGING=1</c>; ADR 0058, "The test switch and the staged mode"): every five-second
/// tick runs on an adopted shadow too, each shadow compared with its campaign (<see cref="CampaignState.CompareNewShadows"/>),
/// and a run ends as one that never made a shadow. On real mods only a part of the five-second ticks is promoted.
/// </summary>
public sealed class StrategicStagedTickTests
{
    [Fact]
    public void TheStagedModePromotesAndComparesEveryTickAndLeavesARunUnchanged()
    {
        // Three hours of a landed UFO's lifecycle around midnight, and a tick more: with an even number of adoptions, one
        // that turned a list round would undo itself.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = CreateLifecycleBesideMissions(content, new CampaignTime(1, 1, 1, 1999, 22, 30, 0));
        const int ticks = 3 * 720 + 1;
        var (direct, directEvents) = Play(content, snapshot, ticks, CampaignState.NeverPromoted);
        CampaignState.StageEveryTick = true;
        Assert.Equal(CampaignTimeTrigger.FiveSeconds, CampaignState.PromotedFrom);
        var (promoted, compared) = (CampaignState.PromotedTicks, CampaignState.ShadowComparisons);

        var (staged, stagedEvents) = Play(content, snapshot, ticks, CampaignState.PromotedFrom);

        Assert.Equal((ticks, ticks), (CampaignState.PromotedTicks - promoted, CampaignState.ShadowComparisons - compared));
        Assert.Equal(snapshot.Time.Day + 1, staged.Time.Day);
        Assert.Equal(directEvents, stagedEvents);
        Assert.Equal([3, 2], staged.Capture().World.Missions.Select(static mission => mission.Id));
        AssertSameState(direct.Capture(), staged.Capture());
        Assert.Equal(direct.Random.State, staged.Random.State);
    }

    [Fact]
    public void OnARealModTheStagedModePromotesAPartOfTheFiveSecondTicksAndEveryLongerOne()
    {
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var snapshot = CreateLifecycleBesideMissions(content, new CampaignTime(5, 1, 1, 1999, 0, 0, 0));
        const int ticks = 720;
        var (direct, directEvents) = Play(content, snapshot, ticks, CampaignState.NeverPromoted);
        CampaignState.FiveSecondShare = CampaignState.RealModFiveSecondShare;
        CampaignState.StageEveryTick = true;
        Dictionary<FiveSecondEvent, int> events = [];
        CampaignState.FiveSecondEvents = events;
        var promoted = CampaignState.PromotedTicks;

        var (staged, stagedEvents) = Play(content, snapshot, ticks, CampaignState.PromotedFrom);

        // The hour's six ten-minute boundaries, of its other ticks the 97th, 194th and so on to the 679th, and those in which the
        // UFO lifts or arrives.
        const int due = 4;
        Assert.Equal(due, events.Where(static pair => pair.Key != FiveSecondEvent.None).Sum(static pair => pair.Value));
        Assert.Equal(6 + 7 + due, CampaignState.PromotedTicks - promoted);
        Assert.Equal(directEvents, stagedEvents);
        AssertSameState(direct.Capture(), staged.Capture());
        // Without the mode the same share changes nothing: the ten-minute boundaries and the events alone.
        CampaignState.StageEveryTick = false;
        promoted = CampaignState.PromotedTicks;
        Play(content, snapshot, ticks, CampaignState.PromotedFrom);
        Assert.Equal(6 + due, CampaignState.PromotedTicks - promoted);
    }

    [Fact]
    public void AShadowCopyCarriesTheWindowsAndQueuesThatSavesDrop()
    {
        // An ignored contact is transient world state that half-hour detection reads (ADR 0035): a shadow must see it.
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var lifecycle = CreateLifecycleSnapshot(content);
        var snapshot = lifecycle with { World = lifecycle.World with { Ufos = [lifecycle.World.Ufos[0] with { Detected = true }] } };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(snapshot.RandomState));
        Assert.Single(campaign.Execute(new IgnoreUfoContact(9, 3)).Events.OfType<UfoContactIgnored>());

        var shadow = campaign.CreateShadow();

        Assert.True(Ufo(campaign).DetectionAlertIgnored);
        Assert.True(Ufo(shadow).DetectionAlertIgnored);
        AssertSameState(campaign.Capture(), shadow.Capture());

        static CampaignWorldTarget Ufo(CampaignState state) =>
            Assert.Single(state.GetQuery<ICampaignWorldQuery>()!.QueryWorld().Targets, static target => target.Kind == WorldTargetKind.Ufo);
    }

    /// <summary>A landed UFO, and two missions that wait: their order in the list is state, which one alone cannot show.</summary>
    private static CampaignSnapshot CreateLifecycleBesideMissions(RuntimeContent content, CampaignTime time)
    {
        var lifecycle = CreateLifecycleSnapshot(content);
        return lifecycle with
        {
            Time = time,
            World = lifecycle.World with
            {
                Missions = [.. lifecycle.World.Missions, new AlienMissionSnapshot(3, "MISSION_SCOUT", "REGION", "RACE_A", 0, 0, 1500, 0, -1),
                    new AlienMissionSnapshot(2, "MISSION_SCOUT", "REGION", "RACE_A", 0, 0, 1530, 0, -1)],
            },
        };
    }

    private static (CampaignState Campaign, List<string> Events) Play(RuntimeContent content, CampaignSnapshot snapshot, int ticks, CampaignTimeTrigger from)
    {
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(snapshot.RandomState));
        List<string> events = [];
        PromotedFrom(from, () =>
        {
            while (ticks > 0)
            {
                var result = campaign.Execute(new AdvanceCampaignTime(ticks));
                Assert.Empty(result.Events.OfType<CampaignActionBlocked>());
                events.AddRange(Described(result.Events));
                var advanced = Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount;
                Assert.InRange(advanced, 1, ticks);
                ticks -= advanced;
            }
            return true;
        });
        return (campaign, events);
    }
}
