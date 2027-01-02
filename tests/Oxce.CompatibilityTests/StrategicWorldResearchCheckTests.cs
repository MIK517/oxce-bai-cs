using Oxce.Core.Random;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>What a day's research cannot do refuses the tick where it does it, on the shadow (ADR 0058), and only when the day reaches it.</summary>
public sealed class StrategicWorldResearchCheckTests
{
    private static RuntimeContent Content(string topic, string more = "") => StrategicReadinessTestContent.Load(["strategic-world.rul"], $$"""
        events: [{name: EVENT_A}, {name: EVENT_B}]
        research:
          - {name: TOPIC, cost: 10, {{topic}}}
          - {name: OTHER, cost: 1}

        """ + more, extraRulesAfterOverlays: true);

    private static CampaignSnapshot Day(RuntimeContent content, int spent, int assigned = 1, int cost = 10)
    {
        var snapshot = CreateSnapshot(content, "Research checks") with { Time = new(1, 1, 1, 1999, 23, 59, 55) };
        return snapshot with
        {
            Bases = [snapshot.Bases[0] with
            {
                Crafts = [], Soldiers = [], Transfers = [], Productions = [], Scientists = 0, Engineers = 0,
                Research = [new("TOPIC", assigned, spent, cost)],
            }],
        };
    }

    private static CampaignState Restore(RuntimeContent content, CampaignSnapshot snapshot) => CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));

    [Fact]
    public void TheEventWeightsOfATopicRefuseOnlyTheTickThatCompletesIt()
    {
        var content = Content("events: {EVENT_A: 2147483647, EVENT_B: 1}");
        // One day's work is left after the tick, so the day that the tests try next is the refused one.
        CampaignState.ComparedShadows = 0;
        AssertTimeRefused(Restore(content, Day(content, 9)), StrategicLimitReasons.StrategicEventWeightsRange);
        var campaign = Restore(content, Day(content, 8));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(9, Assert.Single(campaign.Capture().Bases[0].Research).Spent);
    }

    [Fact]
    public void ProgressPastTheRangeRefusesTheTick()
    {
        var content = Content("points: 0");
        AssertTimeRefused(Restore(content, Day(content, int.MaxValue, cost: int.MaxValue)), OutOfRange("the day's tick"));
        var campaign = Restore(content, Day(content, int.MaxValue - 1, cost: int.MaxValue));
        AdvanceUnblocked(campaign, 1);
        Assert.Contains("TOPIC", campaign.Capture().CompletedResearch);
    }

    [Fact]
    public void AnArrivalPastTheTransferNumbersRefusesTheTick()
    {
        var content = Content("spawnedItem: SUPPLY");
        AssertTimeRefused(Restore(content, Day(content, 9).WithNextId("oxcePortTransfer", int.MaxValue)), "Transfer identity range is exhausted.");
        AdvanceUnblocked(Restore(content, Day(content, 9).WithNextId("oxcePortTransfer", int.MaxValue - 1)), 1);
    }

    [Fact]
    public void ACampaignTooLargeToBeReadIsNotWrittenAndTheSaveBeforeStays()
    {
        // 30,000 arriving crafts pass the limit of production's transfers and not that of the reader's nodes.
        var content = Content("points: 0");
        var snapshot = CreateSnapshot(content, "Large campaign");
        var ship = snapshot.Bases[0].Crafts.First(static craft => craft.RuleId == "SHIP");
        CampaignSnapshot With(int crafts) => Restore(content, snapshot with
        {
            Bases = [snapshot.Bases[0] with
            {
                Transfers = [.. Enumerable.Range(1, crafts).Select(id => new TransferSnapshot(id, 9, CampaignTransferKind.Craft, "SHIP", 1,
                    Craft: ship with { Id = 1000 + id, PreservationKey = "" }))],
            }],
        }).Capture();
        var folder = Directory.CreateTempSubdirectory("oxce-too-large-");
        try
        {
            var path = Path.Combine(folder.FullName, "campaign.sav");
            OxceSaveAdapter.WriteNewCampaignAtomic(path, With(1), cancellationToken: TestContext.Current.CancellationToken);
            var before = File.ReadAllBytes(path);
            var error = Assert.Throws<YamlFormatException>(() => OxceSaveAdapter.WriteNewCampaignAtomic(path, With(30_000), cancellationToken: TestContext.Current.CancellationToken));
            Assert.Contains("1000000-node limit", error.Message, StringComparison.Ordinal);
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Single(folder.GetFiles());
        }
        finally { folder.Delete(recursive: true); }
    }
}
