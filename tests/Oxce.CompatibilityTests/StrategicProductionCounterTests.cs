using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

public sealed class StrategicProductionCounterTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AFallbackStaffedInTheTickMakesTheNextCraft(bool arrivingEngineers, bool completingWorkshop)
    {
        TestFixtures.LoadVerifiedManifest("strategic-research-production");
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], """
            facilities:
              - {type: COUNTED_WORKSHOP, mapName: LOGISTICS, size: 1, workshops: 10}
            manufacture:
              - name: COUNTED_FALLBACK
                category: STR_CRAFT
                time: 2
                producedItems: {SHIP: 1}
            """);
        var initial = CreateSnapshot(content, "Fallback craft counter") with
        {
            Time = completingWorkshop ? new(1, 1, 1, 1999, 23, 59, 55) : new(1, 1, 1, 1999, 1, 59, 55),
        };
        var owner = initial.Bases[0];
        var next = owner.Crafts.Where(craft => craft.RuleId == "SHIP").Max(craft => craft.Id) + 1;
        initial = initial with
        {
            Bases = [owner with
            {
                Engineers = arrivingEngineers ? 0 : 2,
                Transfers = arrivingEngineers ? [new(700, 1, CampaignTransferKind.Engineer, "", 2)] : [],
                Facilities = [.. owner.Facilities, new("COUNTED_WORKSHOP", 5, 5, completingWorkshop ? 1 : 0, 0, false, false, false)],
                Productions = [new("COUNTED_FALLBACK", 0, 0, 1, false, false, true, new Dictionary<string, int>())],
            }],
        };
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        AdvanceUnblocked(campaign, 1);
        Assert.Contains(campaign.Capture().Bases[0].Crafts, craft => craft.RuleId == "SHIP" && craft.Id == next);
        Reload(content, campaign, 17, "fallback-produced-craft.sav");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ACraftMadeAfterAnotherWasUsedUpTakesTheNextFreeNumber(int quantity)
    {
        TestFixtures.LoadVerifiedManifest("strategic-research-production");
        TestFixtures.LoadVerifiedManifest("equipment-production-rules");
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], $$"""
            facilities:
              - {type: COUNTED_WORKSHOP, mapName: LOGISTICS, size: 1, workshops: 10}
            manufacture:
              - name: COUNTED_CONSUME
                time: 1
                requiredItems: {SHIP: {{quantity}}}
                producedItems: {SUPPLY: 1}
              - name: COUNTED_REPLACE
                category: STR_CRAFT
                time: 1
                producedItems: {SHIP: 1}
            """);
        var initial = CreateSnapshot(content, "Consumed craft counter").WithNextId("SHIP", 1) with
        {
            Time = new(1, 1, 1, 1999, 1, 59, 55),
        };
        var owner = initial.Bases[0];
        Assert.Equal(1, Assert.Single(owner.Crafts, static craft => craft.RuleId == "SHIP").Id);
        initial = initial with
        {
            Bases = [owner with
            {
                Facilities = [.. owner.Facilities, new("COUNTED_WORKSHOP", 5, 5, 0, 0, false, false, false)],
                Productions =
                [
                    new("COUNTED_CONSUME", 2, 0, 2, false, false, false, new Dictionary<string, int>()),
                    new("COUNTED_REPLACE", 1, 0, 1, false, false, false, new Dictionary<string, int>()),
                ],
            }],
        };
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        AdvanceUnblocked(campaign, 1);
        var after = campaign.Capture();
        // SHIP 1, the only one, is used up whatever the quantity is, and the made one takes its number, as the counter was at 1.
        var made = Assert.Single(after.Bases[0].Crafts, static craft => craft.RuleId == "SHIP");
        Assert.Equal((1, 2), (made.Id, after.NextIds["SHIP"]));
        Assert.StartsWith("created:", made.PreservationKey, StringComparison.Ordinal);
        Assert.Empty(after.Bases[0].Productions);
        Reload(content, campaign, 17, "consumed-produced-craft.sav");
    }
}
