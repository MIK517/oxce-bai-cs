using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S4 (ADR 0058, "Why a direct five-second tick needs no proof"): the window of a craft that came home stays until its
/// next step, under which no time may have passed, so whatever removes the craft closes it. The reference ends the fight of a craft
/// that no longer heads for the UFO in <c>DogfightState::update</c>, and keeps a dangling pointer to one that was sold or used up. An
/// airborne transfer keeps its window (<see cref="StrategicAirborneTransferTests"/>).
/// </summary>
public sealed class StrategicRemovedCraftInterceptionTests
{
    public enum Way
    {
        Sale,
        Transfer,
        ProductionCommand,
        ProductionTick,
    }

    private const string Rules = """

        manufacture:
          - name: USE_UP_SHIP
            time: 1
            requiredItems: {SHIP: 1}
            producedItems: {SUPPLY: 1}
        facilities:
          - {type: SHIPYARD, mapName: LOGISTICS, size: 1, workshops: 10}
        """;

    /// <summary>A craft that fights beside its base in a minimized window: one waiting for the UFO to descend, or one minimized by hand.</summary>
    private static (CampaignState Campaign, CampaignWorld World) Fight(bool waiting, Func<CampaignSnapshot, CampaignSnapshot>? change = null)
    {
        var (content, campaign, _) = StrategicInterceptionTests.Create(shipRules: waiting ? "    maxAltitude: 1\n" : "", longitude: 0.2, latitude: 0.1,
            extraRules: Rules);
        var snapshot = campaign.Capture();
        var alpha = snapshot.Bases[0] with { Facilities = [.. snapshot.Bases[0].Facilities, new("SHIPYARD", 5, 5, 0, 0, false, false, false)] };
        var beta = alpha with { Id = 2, Name = "Beta", Longitude = 0.5, Latitude = 0.3, Crafts = [], Soldiers = [], Transfers = [], Productions = [], Research = [] };
        snapshot = snapshot with { Bases = [alpha with { Research = [], Productions = [] }, beta] };
        campaign = CampaignState.Restore(change is null ? snapshot : change(snapshot), content, new SplitMix64RandomSource(7));
        var world = (CampaignWorld)campaign.GetQuery<ICampaignInterceptionQuery>()!;
        AssertInterceptionStarts(campaign, ufoAttacking: false);
        var window = Assert.Single(world.QueryInterceptions());
        Assert.Equal(waiting, window.Minimized);
        if (!waiting) Assert.Empty(campaign.Execute(new MinimizeInterception(window.Number)).Events);
        return (campaign, world);
    }

    private static void ComeHome(CampaignState campaign)
    {
        Assert.IsType<CraftDestinationChanged>(Assert.Single(campaign.Execute(new RecallCraft(0, "SHIP", 1)).Events));
        AdvanceOne(campaign);
        Assert.Equal("STR_READY", campaign.Capture().Bases[0].Crafts.Single(static craft => craft.RuleId == "SHIP").Logistics!.Status);
    }

    private static ICampaignEvent Order(CampaignState campaign, LogisticsOperation operation)
    {
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(
            operation == LogisticsOperation.Sell ? new PrepareLogisticsQuote(0, operation) : new PrepareLogisticsQuote(0, operation, 2)).Events)).Quote;
        var row = quote.Rows.Single(static row => row is { Kind: CampaignTransferKind.Craft, RuleId: "SHIP" });
        return Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)])).Events);
    }

    [Theory]
    [InlineData(Way.Sale, true)]
    [InlineData(Way.Sale, false)]
    [InlineData(Way.Transfer, true)]
    [InlineData(Way.Transfer, false)]
    [InlineData(Way.ProductionCommand, true)]
    [InlineData(Way.ProductionCommand, false)]
    [InlineData(Way.ProductionTick, true)]
    [InlineData(Way.ProductionTick, false)]
    public void ARemovedCraftLeavesNoWindow(Way way, bool waiting)
    {
        // A project that waits for its craft starts with the hour.
        var (campaign, world) = Fight(waiting, way != Way.ProductionTick ? null : static snapshot => snapshot with
        {
            Time = new(1, 1, 1, 1999, 1, 59, 45),
            Bases = [snapshot.Bases[0] with { Productions = [new("USE_UP_SHIP", 2, 0, 2, false, false, false, new Dictionary<string, int>())] }, snapshot.Bases[1]],
        });
        ComeHome(campaign);
        Assert.Single(world.QueryInterceptions());
        switch (way)
        {
            case Way.Sale:
                Assert.IsType<LogisticsOrderCompleted>(Order(campaign, LogisticsOperation.Sell));
                break;
            case Way.Transfer:
                Assert.IsType<LogisticsOrderCompleted>(Order(campaign, LogisticsOperation.Transfer));
                Assert.Contains(campaign.Capture().Bases[1].Transfers, static transfer => transfer.Craft is { RuleId: "SHIP", Id: 1 });
                break;
            case Way.ProductionCommand:
                Assert.DoesNotContain(campaign.Execute(new ConfigureProductionProject(0, "USE_UP_SHIP", 0, 1, Start: true)).Events,
                    static e => e is CampaignActionBlocked);
                break;
            default:
                AdvanceUnblocked(campaign, 1);
                break;
        }
        Assert.DoesNotContain(campaign.Capture().Bases[0].Crafts, static craft => craft.RuleId == "SHIP");
        Assert.Empty(world.QueryInterceptions());
        Assert.Empty(campaign.Execute(new AdvanceInterceptions()).Events);
        AdvanceOne(campaign);
        Assert.Null(campaign.QueryFault());
    }

    [Fact]
    public void ARefusedSaleLeavesTheWindowOpen()
    {
        // The stores are over capacity after the sale, which is found once the craft has left the planned copy of the base.
        var (campaign, world) = Fight(waiting: true, static snapshot => snapshot with
        {
            Options = snapshot.Options with { StorageLimitsEnforced = true },
            Bases = [snapshot.Bases[0] with { Items = new Dictionary<string, int> { ["BULKY"] = 100_000 } }, snapshot.Bases[1]],
        });
        ComeHome(campaign);
        var before = campaign.Capture();
        Assert.Equal("Sell or transfer enough items to bring stores within capacity.",
            Assert.IsType<CampaignActionBlocked>(Order(campaign, LogisticsOperation.Sell)).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Single(world.QueryInterceptions());
        AdvanceOne(campaign);
    }
}
