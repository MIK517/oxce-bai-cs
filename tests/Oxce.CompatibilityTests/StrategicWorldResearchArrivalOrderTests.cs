using System.Text.Json;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicWorldResearchArrivalOrderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NonReusableArrivalPermutationsPreserveTransferMultiplicityAndActualOrder(bool duplicate)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-hunting");
        var content = Content(duplicate);
        HashSet<int> choices = [];
        for (ulong seed = 1; seed <= 32; seed++)
        {
            var initial = StrategicWorldResearchStockAlternativesTests.Snapshot(content, seed);
            List<string> arrivals = [];
            var campaign = RestoreWatched(initial, content, seed, arrivals);
            var before = campaign.Capture();
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            var choice = after.CompletedResearch.Contains("EQUIV_A") ? 0 : 1;
            choices.Add(choice);
            var expected = TestFixtures.Rows(oracle.RootElement, "researchOrderedArrivalRows").Single(row => row[0].GetBoolean() == duplicate && row[1].GetInt32() == choice);
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[] { duplicate, choice,
                arrivals.ToArray(),
                after.Bases[0].Items.GetValueOrDefault("SUPPLY") + 1, after.Bases[0].Items.GetValueOrDefault("CLIP"),
                QueuedTransfers(before, after), after.ResearchScores[^1] - before.ResearchScores[^1] });
            TestFixtures.AssertJsonEqual(expected, actual);
            Assert.Empty(after.Bases[0].Transfers);
            Assert.Equal("STR_OUT", after.Bases[0].Crafts[0].Logistics!.Status);
            Assert.True(Assert.Single(after.World.Ufos).Hunting);
            var control = CampaignState.Restore(after, content, new SplitMix64RandomSource(seed));
            campaign = ReloadRepeatedly(content, campaign, seed, "research-arrival-order.sav", 3, after);
            AssertContinuesLike(control, campaign, 1);
        }
        Assert.Equal(2, choices.Count);
    }

    [Fact]
    public void ReusableAmmunitionPermutationsRemainOrdered()
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-hunting");
        var content = Content(false, reusable: true);
        HashSet<int> choices = [];
        for (ulong seed = 1; seed <= 32; seed++)
        {
            var initial = StrategicWorldResearchStockAlternativesTests.Snapshot(content, seed);
            initial = initial with
            {
                Bases = [initial.Bases[0] with { Crafts = [initial.Bases[0].Crafts[0] with
                {
                    Logistics = initial.Bases[0].Crafts[0].Logistics! with
                    { Weapons = [new("REUSE_CLIP", 0), new("REUSE_SUPPLY", 0)] },
                }] }],
            };
            var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed));
            AssertTimePromoted(campaign);
            // The native effects are the same when no hunter reads the craft in this tick.
            initial = initial with { World = initial.World with { Ufos = [initial.World.Ufos[0] with { HunterKiller = false }] } };
            List<string> arrivals = [];
            campaign = RestoreWatched(initial, content, seed, arrivals);
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            var choice = after.CompletedResearch.Contains("EQUIV_A") ? 0 : 1;
            choices.Add(choice);
            var expected = TestFixtures.Rows(oracle.RootElement, "researchReusableArrivalRows").Single(row => row[0].GetInt32() == choice);
            var ship = after.Bases[0].Crafts[0].Logistics!;
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[] { choice, arrivals.ToArray(),
                after.Bases[0].Items.GetValueOrDefault("SUPPLY"), after.Bases[0].Items.GetValueOrDefault("CLIP"),
                ship.Weapons[0]!.Rearming, ship.Weapons[1]!.Rearming, ship.Status });
            TestFixtures.AssertJsonEqual(expected, actual);
            campaign = ReloadRepeatedly(content, campaign, seed, "reusable-research-order.sav", 3, after);
        }
        Assert.Equal(2, choices.Count);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(10000)]
    public void LargeOrderedReusableListsArriveWhole(int count)
    {
        using var oracle = TestFixtures.ReadVerifiedExpected("strategic-hunting");
        var labels = string.Join(", ", Enumerable.Repeat("SUPPLY", count));
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], $$"""
        crafts: [{type: SHIP, fuelMax: 1000, refuelRate: 40, refuelItem: SUPPLY, autoPatrol: true, weapons: 2}]
        facilities: [{type: EQUIV_LAB, mapName: LOGISTICS, labs: 2}]
        ufos: [{type: UFO_HUNTER, radarRange: 20000}]
        research:
          - {name: CORE, cost: 1, points: 1, getOneFree: [EQUIV_A, EQUIV_B], spawnedItem: SUPPLY, spawnedItemCount: 1}
          - {name: EQUIV_A, cost: 1, points: 1, spawnedItemList: [{{labels}}]}
          - {name: EQUIV_B, cost: 1, points: 1, spawnedItemList: [{{labels}}]}
          - {name: UNLOCK, cost: 1}
        """, extraRulesAfterOverlays: true);
        HashSet<int> choices = [];
        for (ulong seed = 1; seed <= 32; seed++)
        {
            var campaign = CampaignState.Restore(StrategicWorldResearchStockAlternativesTests.Snapshot(content, seed), content, new SplitMix64RandomSource(seed));
            var before = campaign.Capture();
            AdvanceUnblocked(campaign, 1);
            var after = campaign.Capture();
            choices.Add(after.CompletedResearch.Contains("EQUIV_A") ? 0 : 1);
            var expected = TestFixtures.Rows(oracle.RootElement, "researchLargeReusableRows").Single(row => row[0].GetInt32() == count);
            var actual = JsonSerializer.SerializeToUtf8Bytes(new object[] { count, after.Bases[0].Items["SUPPLY"] + 1,
                QueuedTransfers(before, after), after.ResearchScores[^1] - before.ResearchScores[^1] });
            TestFixtures.AssertJsonEqual(expected, actual);
            Assert.Empty(after.Bases[0].Transfers);
            Assert.True(Assert.Single(after.World.Ufos).Hunting);
            campaign = ReloadRepeatedly(content, campaign, seed, "large-reusable-research.sav", 3, after);
            if (choices.Count == 2) break;
        }
        Assert.Equal(2, choices.Count);
    }

    /// <summary>A campaign that lists the base's transfers at the start of its hour, which delivers what the day has sent.</summary>
    private static CampaignState RestoreWatched(CampaignSnapshot initial, RuntimeContent content, ulong seed, List<string> arrivals)
    {
        var previous = CampaignState.TestCapabilities.Value;
        CampaignState.TestCapabilities.Value = campaign => [new DelegatedCampaignCapability(registry =>
            registry.Timed(CampaignTimeTrigger.OneHour, 0, "test arrivals", _ =>
            {
                // The first hour counts: the check after a step tries the next one on a copy.
                if (arrivals.Count != 0) return;
                arrivals.AddRange(campaign.Capture().Bases[0].Transfers.Select(static transfer => transfer.RuleId));
            }))];
        try { return CampaignState.Restore(initial, content, new SplitMix64RandomSource(seed)); }
        finally { CampaignState.TestCapabilities.Value = previous; }
    }

    internal static RuntimeContent Content(bool duplicate, bool reusable = false) =>
        StrategicReadinessTestContent.Load(["strategic-world.rul"], $$"""
        items: [{type: CLIP, battleType: {{(reusable ? 0 : 2)}}}]
        crafts: [{type: SHIP, fuelMax: 1000, refuelRate: 40, refuelItem: SUPPLY, autoPatrol: true, weapons: 2}]
        craftWeapons: [{type: REUSE_CLIP, launcher: SUPPLY, clip: CLIP, ammoMax: 10, rearmRate: 1}, {type: REUSE_SUPPLY, launcher: SUPPLY, clip: SUPPLY, ammoMax: 10, rearmRate: 1}]
        facilities: [{type: EQUIV_LAB, mapName: LOGISTICS, labs: 2}]
        ufos: [{type: UFO_HUNTER, radarRange: 20000}]
        research:
          - {name: CORE, cost: 1, points: 1, getOneFree: [EQUIV_A, EQUIV_B], spawnedItem: '{{(reusable ? "" : "SUPPLY")}}', spawnedItemCount: 1}
          - {name: EQUIV_A, cost: 1, points: 1, spawnedItemList: [CLIP, SUPPLY{{(duplicate ? ", CLIP" : "")}}]}
          - {name: EQUIV_B, cost: 1, points: 1, spawnedItemList: [{{(duplicate ? "CLIP, " : "")}}SUPPLY, CLIP]}
          - {name: UNLOCK, cost: 1}
        """, extraRulesAfterOverlays: true);
}
