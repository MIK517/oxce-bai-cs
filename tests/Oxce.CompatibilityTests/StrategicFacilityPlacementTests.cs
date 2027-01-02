using System.Globalization;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicFacilityUseTests;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S14b: what the commands that build and dismantle a facility refuse, and with which reason, as <c>BaseView::getPlacementError</c>,
/// <c>Base::isAreaInUse</c>, <c>BuildFacilitiesState</c>, <c>PlaceFacilityState</c>, <c>BasescapeState</c> and <c>DismantleFacilityState</c> do.
/// The base has an access lift with stores and quarters for 10 and two hangars at (0, 0).
/// </summary>
public sealed class StrategicFacilityPlacementTests
{
    private const string Here = "STR_CANNOT_BUILD_HERE";
    private const string QueueOff = "STR_CANNOT_BUILD_QUEUE_OFF";
    private const string WrongType = "STR_CANNOT_UPGRADE_FACILITY_WRONG_TYPE";
    private const string Disallowed = "STR_CANNOT_UPGRADE_FACILITY_DISALLOWED";
    private const string WrongSize = "STR_CANNOT_UPGRADE_FACILITY_WRONG_SIZE";

    private static RuntimeContent Content => Load("");

    private static RuntimeContent Load(string settings) => StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-bases.rul"], settings + """
        regions:
          - {type: REGION, provideBaseFunc: [GIVEN], forbiddenBaseFunc: [BANNED]}
        items:
          - {type: CRATE, size: 1}
          - {type: ALIEN, liveAlien: true}
        facilities:
          - {type: PLAIN, mapName: LOGISTICS, buildTime: 5, buildCost: 30, refundValue: 10}
          - {type: OVER, mapName: LOGISTICS, buildTime: 5, buildOverFacilities: [PLAIN]}
          - {type: FREE, mapName: LOGISTICS, buildTime: 5, canBeBuiltOver: true}
          - {type: WIDE, mapName: LOGISTICS, sizeX: 2, buildTime: 5}
          - {type: WIDE_OVER, mapName: LOGISTICS, sizeX: 2, buildTime: 5, buildOverFacilities: [PLAIN, WIDE, TALL]}
          - {type: TALL, mapName: LOGISTICS, sizeY: 2, buildTime: 5}
          - {type: ONLY, mapName: LOGISTICS, buildTime: 5, upgradeOnly: true, buildOverFacilities: [PLAIN, WIDE]}
          - {type: WIDE_ONLY, mapName: LOGISTICS, sizeX: 2, buildTime: 5, upgradeOnly: true, buildOverFacilities: [PLAIN, TALL]}
          - {type: FINE, mapName: LOGISTICS, buildTime: 5, buildCost: 10, refundValue: -100}
          - {type: GIVER, mapName: LOGISTICS, provideBaseFunc: [F]}
          - {type: TAKER, mapName: LOGISTICS, requiresBaseFunc: [F]}
          - {type: TAKER_OVER, mapName: LOGISTICS, buildTime: 5, requiresBaseFunc: [F], buildOverFacilities: [GIVER]}
          - {type: GIVER_OVER, mapName: LOGISTICS, buildTime: 5, requiresBaseFunc: [F], provideBaseFunc: [F], buildOverFacilities: [GIVER]}
          - {type: LOCAL, mapName: LOGISTICS, provideBaseFunc: [GIVEN]}
          - {type: LOCAL_TAKER, mapName: LOGISTICS, requiresBaseFunc: [GIVEN]}
          - {type: HATER, mapName: LOGISTICS, forbiddenBaseFunc: [F]}
          - {type: HATER_OVER, mapName: LOGISTICS, forbiddenBaseFunc: [F], buildOverFacilities: [GIVER]}
          - {type: GIVER_ON_HATER, mapName: LOGISTICS, provideBaseFunc: [F], buildOverFacilities: [HATER]}
          - {type: FREE_GIVER, mapName: LOGISTICS, provideBaseFunc: [F], canBeBuiltOver: true}
          - {type: LOCAL_HATER, mapName: LOGISTICS, forbiddenBaseFunc: [GIVEN], buildOverFacilities: [PLAIN]}
          - {type: BANNED_OVER, mapName: LOGISTICS, provideBaseFunc: [BANNED], buildOverFacilities: [PLAIN]}
          - {type: NEVER, mapName: LOGISTICS, maxAllowedPerBase: -1}
          - {type: ONCE, mapName: LOGISTICS, maxAllowedPerBase: 1}
          - {type: LOCKED, mapName: LOGISTICS, requires: [UNLOCK]}
          - {type: SHED, mapName: LOGISTICS, storage: 100}
          - {type: SHED_OVER, mapName: LOGISTICS, buildTime: 5, storage: 100, buildOverFacilities: [SHED]}
          - {type: HOME, mapName: LOGISTICS, personnel: 100}
          - {type: HOME_OVER, mapName: LOGISTICS, buildTime: 5, personnel: 100, buildOverFacilities: [HOME]}
          - {type: JAIL, mapName: LOGISTICS, aliens: 5}
          - {type: JAIL_OVER, mapName: LOGISTICS, buildTime: 5, aliens: 5, buildOverFacilities: [JAIL]}
          - {type: LIFT_OVER, mapName: LOGISTICS, lift: true, upgradeOnly: true, buildOverFacilities: [STORES]}
          - {type: NO_LIFT, mapName: LOGISTICS, buildOverFacilities: [STORES]}
          - {type: INSTANT, mapName: LOGISTICS}
          - {type: SLOW, mapName: LOGISTICS, buildTime: 20}
          - {type: QUICK, mapName: LOGISTICS, buildTime: 1}
          - {type: LEAVES, mapName: LOGISTICS, leavesBehindOnSell: [BACKWARDS], removalTime: -1}
          - {type: BACKWARDS, mapName: LOGISTICS, buildTime: -3}
          - {type: HUGE, mapName: LOGISTICS, size: 4, aliens: 100, crafts: 100}
          - {type: NEVER_TAKER, mapName: LOGISTICS, maxAllowedPerBase: -1, requiresBaseFunc: [F]}
          - {type: SQUARE_OVER, mapName: LOGISTICS, size: 2, buildTime: 20, buildOverFacilities: [PLAIN, WIDE]}
          - {type: BIG_RUIN, mapName: LOGISTICS, size: 2, buildTime: 4}
          - {type: RUIN_A, mapName: LOGISTICS, buildTime: 6}
          - {type: RUIN_B, mapName: LOGISTICS, buildTime: 7}
          - {type: RUIN_C, mapName: LOGISTICS}
          - {type: LEAVES_BIG, mapName: LOGISTICS, size: 2, buildTime: 9, leavesBehindOnSell: [BIG_RUIN], removalTime: -1}
          - {type: LEAVES_BIG_SOON, mapName: LOGISTICS, size: 2, buildTime: 9, leavesBehindOnSell: [BIG_RUIN], removalTime: 3}
          - {type: LEAVES_BIG_NOW, mapName: LOGISTICS, size: 2, buildTime: 9, leavesBehindOnSell: [BIG_RUIN], removalTime: 0}
          - {type: LEAVES_THREE, mapName: LOGISTICS, size: 2, buildTime: 9, leavesBehindOnSell: [RUIN_A, RUIN_B, RUIN_C], removalTime: -1}
          - {type: LEAVES_THREE_SOON, mapName: LOGISTICS, size: 2, buildTime: 9, leavesBehindOnSell: [RUIN_A, RUIN_B, RUIN_C], removalTime: 2}
          - {type: NEGATIVE_TIME, mapName: LOGISTICS, buildTime: -1}
          - {type: NEGATIVE_COST, mapName: LOGISTICS, buildTime: 5, buildCostItems: {CRATE: {build: -1, refund: 1}}}
          - {type: NEGATIVE_BACK, mapName: LOGISTICS, buildTime: 5, buildCostItems: {CRATE: {build: 1, refund: -1}}, canBeBuiltOver: true}
          - {type: UNKNOWN_BACK, mapName: LOGISTICS, buildTime: 5, buildCostItems: {NO_SUCH_ITEM: {build: 1, refund: 1}}}
          - {type: AGES, mapName: LOGISTICS, buildTime: 2000000000, canBeBuiltOver: true}
        """ + "\n" + string.Concat(Enumerable.Range(0, 10).Select(static kind =>
            $"  - {{type: JAIL_{kind}, mapName: LOGISTICS, aliens: 1, prisonType: {kind + 1}, canBeBuiltOver: true}}\n" +
            $"  - {{type: HANGAR_{kind}, mapName: LOGISTICS, crafts: 1, hangarType: {kind + 1}, canBeBuiltOver: true}}\n")), extraRulesAfterOverlays: true);

    private static CampaignState Campaign(FacilitySnapshot[] facilities, bool queue = false, bool enforced = false, long funds = 1_000, int? scaling = null, params (string Item, int Count)[] items) =>
        StrategicFacilityUseTests.Campaign(scaling is null ? Content : Load($"buildTimeReductionScaling: {scaling}\n"), facilities, owner => owner with { Items = items.Where(static item => item.Count > 0).ToDictionary(static item => item.Item, static item => item.Count) },
            snapshot => snapshot with { Funds = [funds], Options = snapshot.Options with { AllowBuildingQueue = queue, StorageLimitsEnforced = enforced } });

    private static BuildCampaignFacility Build(CampaignState campaign, string rule, int x, int y) => new BuildCampaignFacility(campaign.Capture().Bases[0].Id, rule, x, y);

    private static DismantleCampaignFacility Dismantle(CampaignState campaign, int x, int y) => new DismantleCampaignFacility(campaign.Capture().Bases[0].Id, x, y);

    private static void AssertAnswer(string? reason, CampaignState campaign, ICampaignCommand command)
    {
        var before = campaign.Capture();
        var result = Assert.Single(campaign.Execute(command).Events);
        Assert.Null(campaign.QueryFault());
        Assert.Equal(reason, (result as CampaignActionBlocked)?.Reason);
        if (reason is null) Assert.IsType<CampaignFacilityChanged>(result);
        else StrategicWorldTestSupport.AssertSameState(before, campaign.Capture());
    }

    private static int Days(CampaignState campaign, int x, int y) => campaign.Capture().Bases[0].Facilities.Single(facility => facility.X == x && facility.Y == y).BuildTime;

    /// <summary>The checks of use and of connection come before that of the upgrade (<c>BasescapeState::viewLeftClick</c>).</summary>
    [Theory]
    [InlineData(5, true, false, "STR_CANNOT_DISMANTLE_FACILITY_UPGRADING")]
    [InlineData(5, true, true, "STR_CANNOT_DISMANTLE_FACILITY")]
    [InlineData(5, false, false, null)]
    [InlineData(0, true, false, null)]
    public void AFacilityUnderUpgradeIsNotDismantled(int days, bool upgrade, bool behind, string? reason)
    {
        var campaign = Campaign([At("PLAIN", 1, 0, days, upgrade), .. behind ? [At("PLAIN", 2, 0)] : Array.Empty<FacilitySnapshot>()]);
        AssertAnswer(reason, campaign, Dismantle(campaign, 1, 0));
    }

    /// <summary>The queue excuses an unfinished neighbour on empty ground only.</summary>
    [Theory]
    [InlineData(true, 5, false, true, QueueOff)]
    [InlineData(false, 5, false, true, QueueOff)]
    [InlineData(true, 5, true, true, null)]
    [InlineData(true, 0, false, true, null)]
    [InlineData(true, 5, false, false, null)]
    [InlineData(false, 5, false, false, QueueOff)]
    [InlineData(false, 5, true, false, null)]
    public void AnUnfinishedNeighbourIsExcusedByTheQueueOnEmptyGroundOnly(bool queue, int days, bool upgrade, bool over, string? reason)
    {
        var campaign = Campaign([At("PLAIN", 1, 0, days, upgrade), .. over ? [At("PLAIN", 2, 0, 10)] : Array.Empty<FacilitySnapshot>()], queue);
        AssertAnswer(reason, campaign, Build(campaign, "OVER", 2, 0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFacilityWithoutANeighbourIsNotPlaced(bool queue)
    {
        var campaign = Campaign([At("PLAIN", 4, 4)], queue);
        AssertAnswer(Here, campaign, Build(campaign, "PLAIN", 2, 2));
        AssertAnswer(Here, campaign, Build(campaign, "OVER", 4, 4));
        AssertAnswer(Here, campaign, Build(campaign, "WIDE", 5, 4));
    }

    /// <summary>Building over the only provider of a function; <c>PlaceFacilityState</c> has no message of its own for it, the dismantling has.</summary>
    [Theory]
    [InlineData("TAKER_OVER", false, false, Here)]
    [InlineData("TAKER_OVER", true, false, null)]
    [InlineData("GIVER_OVER", false, false, null)]
    [InlineData("GIVER_OVER", false, true, null)]
    public void WhatTheNewFacilityRequiresIsAskedOfWhatIsLeft(string rule, bool second, bool taker, string? reason)
    {
        var campaign = Campaign([At("GIVER", 1, 0), .. second ? [At("GIVER", 0, 1)] : Array.Empty<FacilitySnapshot>(), .. taker ? [At("TAKER", 1, 1)] : Array.Empty<FacilitySnapshot>()]);
        AssertAnswer(reason, campaign, Build(campaign, rule, 1, 0));
    }

    [Theory]
    [InlineData("GIVER", "TAKER", "STR_FACILITY_IN_USE_PROVIDES_REQUIRED")]
    [InlineData("LOCAL", "LOCAL_TAKER", null)]
    public void AFunctionThatTheRegionGivesStaysWhenAFacilityGoes(string provider, string taker, string? reason)
    {
        var campaign = Campaign([At(provider, 1, 0), At(taker, 0, 1)]);
        AssertAnswer(reason, campaign, Dismantle(campaign, 1, 0));
    }

    /// <summary>A queued facility gives its cost back, not its rule's refund.</summary>
    [Theory]
    [InlineData(99, 0, "STR_NOT_ENOUGH_MONEY", 99)]
    [InlineData(100, 0, null, 0)]
    [InlineData(99, 5, "STR_NOT_ENOUGH_MONEY", 99)]
    [InlineData(0, 6, null, 10)]
    public void ANegativeRefundIsPaidOrTheFacilityStays(long funds, int days, string? reason, long left)
    {
        var campaign = Campaign([At("FINE", 1, 0, days)], funds: funds);
        AssertAnswer(reason, campaign, Dismantle(campaign, 1, 0));
        Assert.Equal(left, campaign.Capture().Funds[^1]);
    }

    /// <summary>A facility whose use is asked first, then the squares of an upgrade, then each square's facility: kind, size, upgrade.</summary>
    [Theory]
    [InlineData("SHED", 0, false, 1, 0, "OVER", 12, "STR_FACILITY_IN_USE_STORAGE")]
    [InlineData("SHED", 0, false, 1, 0, "OVER", 10, WrongType)]
    [InlineData("SHED", 0, false, 1, 0, "PLAIN", 0, Disallowed)]
    [InlineData("FREE", 0, false, 1, 0, "PLAIN", 0, null)]
    [InlineData("PLAIN", 5, true, 1, 0, "PLAIN", 0, Disallowed)]
    [InlineData("PLAIN", 5, true, 1, 0, "OVER", 0, "STR_CANNOT_UPGRADE_FACILITY_ALREADY_UPGRADING")]
    [InlineData("WIDE", 5, true, 2, 0, "WIDE_OVER", 0, WrongSize)]
    [InlineData("WIDE", 0, false, 1, 0, "WIDE_OVER", 0, null)]
    // One square taken of two: of a facility of one square, and of one that reaches out of the area.
    [InlineData("PLAIN", 0, false, 1, 0, "WIDE_ONLY", 0, "STR_CANNOT_BUILD_UPGRADE_ONLY")]
    [InlineData("TALL", 0, false, 1, 0, "WIDE_ONLY", 0, "STR_CANNOT_BUILD_UPGRADE_ONLY")]
    // Its one square is taken, by a facility of two.
    [InlineData("WIDE", 0, false, 1, 0, "ONLY", 0, WrongSize)]
    [InlineData("PLAIN", 0, false, 1, 0, "ONLY", 0, null)]
    public void TheReasonsOfAPlaceComeInTheReferencesOrder(string old, int days, bool upgrade, int x, int y, string rule, int crates, string? reason)
    {
        var campaign = Campaign([At(old, 1, 0, days, upgrade)], items: ("CRATE", crates));
        AssertAnswer(reason, campaign, Build(campaign, rule, x, y));
    }

    /// <summary>Of two facilities the one on the first square gives the reason, row by row, whichever was built first.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheFirstSquareGivesTheReason(bool inOrder)
    {
        FacilitySnapshot[] facilities = [At("PLAIN", 2, 0, 5, true), At("SHED", 1, 1)];
        var campaign = Campaign(inOrder ? facilities : [.. facilities.Reverse()]);
        AssertAnswer("STR_CANNOT_UPGRADE_FACILITY_ALREADY_UPGRADING", campaign, Build(campaign, "SQUARE_OVER", 1, 0));
    }

    [Fact]
    public void AnAccessLiftGivesWayToALiftOnly()
    {
        var campaign = Campaign([At("PLAIN", 1, 0)]);
        AssertAnswer("STR_FACILITY_IN_USE", campaign, Build(campaign, "NO_LIFT", 0, 0));
        // The lift's quarters for 10 are in use.
        AssertAnswer(null, Campaign([At("PLAIN", 1, 0), At("HOME", 0, 1)]), Build(campaign, "LIFT_OVER", 0, 0));
    }

    /// <summary>Only the last facility of a base is asked for its use when it is the lift.</summary>
    [Theory]
    [InlineData(true, 12, "Access lift removal requires base abandonment.")]
    [InlineData(false, 0, "STR_FACILITY_IN_USE_QUARTERS")]
    [InlineData(false, 5, "STR_FACILITY_IN_USE_STORAGE")]
    public void AnAccessLiftIsNotDismantled(bool others, int crates, string reason)
    {
        var campaign = Campaign(others ? [At("PLAIN", 1, 0)] : [], items: ("CRATE", crates));
        AssertAnswer(reason, campaign, Dismantle(campaign, 0, 0));
    }

    /// <summary>The reference removes the base with it (<c>DismantleFacilityState::btnOkClick</c>), which the port has no command for.</summary>
    [Fact]
    public void TheLastAccessLiftStaysWithNothingInUse()
    {
        var campaign = StrategicFacilityUseTests.Campaign(Content, [], static owner => owner with { Soldiers = [] });
        AssertAnswer("Removing a base with its last access lift is not ported yet (Phase 8).", campaign, Dismantle(campaign, 0, 0));
    }

    /// <summary>The rooms of the new facility hold what the old one held; stores and prisons only where the limits are not enforced.</summary>
    [Theory]
    [InlineData("SHED", "SHED_OVER", false, null)]
    [InlineData("SHED", "SHED_OVER", true, "STR_FACILITY_IN_USE_STORAGE")]
    [InlineData("HOME", "HOME_OVER", false, null)]
    [InlineData("HOME", "HOME_OVER", true, null)]
    [InlineData("JAIL", "JAIL_OVER", false, null)]
    [InlineData("JAIL", "JAIL_OVER", true, "STR_FACILITY_IN_USE_PRISONS")]
    public void TheRoomsOfTheNewFacilityCount(string old, string rule, bool enforced, string? reason)
    {
        var campaign = StrategicFacilityUseTests.Campaign(Content, [At(old, 1, 0)], owner => owner with
        {
            Items = old switch { "JAIL" => new() { ["ALIEN"] = 5 }, "SHED" => new() { ["CRATE"] = 50 }, _ => new Dictionary<string, int>() },
            Engineers = old == "HOME" ? 50 : 0,
        }, snapshot => snapshot with { Options = snapshot.Options with { StorageLimitsEnforced = enforced } });
        Assert.NotNull(Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(Dismantle(campaign, 1, 0)).Events)).Reason);
        AssertAnswer(reason, campaign, Build(campaign, rule, 1, 0));
    }

    /// <summary><c>Base::isAreaInUse</c> counts nine kinds of prisons or hangars and gives up at the tenth, though none is in use.</summary>
    [Theory]
    [InlineData("JAIL_", 9, null)]
    [InlineData("JAIL_", 10, "STR_FACILITY_IN_USE_PRISONS")]
    [InlineData("HANGAR_", 9, null)]
    [InlineData("HANGAR_", 10, "STR_FACILITY_IN_USE_HANGARS")]
    public void NineKindsOfRoomsCanBeBuiltOverAtOnce(string kind, int count, string? reason)
    {
        var campaign = Campaign([.. Enumerable.Range(0, count).Select(index => At(kind + index, 1 + index % 4, index / 4))]);
        AssertAnswer(reason, campaign, Build(campaign, "HUGE", 1, 0));
    }

    /// <summary>
    /// The list does not offer a facility that others forbid, though it could be built over the one that does; one that builds over others
    /// is asked where it is placed.
    /// </summary>
    [Theory]
    [InlineData("HATER", "FREE_GIVER", "STR_FACILITY_OTHER_FORBIDDEN_BY_THIS", true)]
    [InlineData("FREE_GIVER", "HATER", "STR_FACILITY_FORBIDDEN_BY_OTHER", true)]
    [InlineData("HATER_OVER", "GIVER", null, false)]
    [InlineData("GIVER_ON_HATER", "HATER", null, false)]
    [InlineData("LOCAL_HATER", "PLAIN", "STR_FACILITY_OTHER_FORBIDDEN_BY_THIS", true)]
    [InlineData("BANNED_OVER", "PLAIN", "STR_FACILITY_FORBIDDEN_BY_OTHER", true)]
    [InlineData("NEVER", "FREE", "Maximum facility count reached.", true)]
    [InlineData("NEVER_TAKER", "FREE", "Maximum facility count reached.", true)]
    [InlineData("ONCE", "FREE", null, false)]
    [InlineData("ONCE", "ONCE", "Maximum facility count reached.", true)]
    [InlineData("LOCKED", "FREE", "Required research is not complete.", true)]
    [InlineData("TAKER", "FREE", "Required base functions are unavailable.", true)]
    [InlineData("STORES", "FREE", "Facility is not available for this base type.", true)]
    public void TheListOffersWhatTheCommandTakes(string rule, string old, string? reason, bool listed)
    {
        var campaign = Campaign([At(old, 1, 0)]);
        var choice = Assert.Single(campaign.QueryBaseManagement(campaign.Capture().Bases[0].Id).Facilities, choice => choice.RuleId == rule);
        Assert.Equal(listed ? reason : null, choice.UnavailableReason);
        AssertAnswer(reason, campaign, Build(campaign, rule, 1, 0));
    }

    [Theory]
    [InlineData("HATER_OVER", "GIVER", "STR_FACILITY_OTHER_FORBIDDEN_BY_THIS")]
    [InlineData("GIVER_ON_HATER", "HATER", "STR_FACILITY_FORBIDDEN_BY_OTHER")]
    public void AFacilityThatBuildsOverOthersIsComparedWithThoseThatStay(string rule, string other, string reason)
    {
        var campaign = Campaign([At(other, 1, 0), At(other, 0, 1)]);
        Assert.Null(Assert.Single(campaign.QueryBaseManagement(campaign.Capture().Bases[0].Id).Facilities, choice => choice.RuleId == rule).UnavailableReason);
        AssertAnswer(reason, campaign, Build(campaign, rule, 1, 0));
    }

    /// <summary>The player selects a facility by any of its squares.</summary>
    [Theory]
    [InlineData(1, 0, true)]
    [InlineData(2, 0, true)]
    [InlineData(3, 0, false)]
    [InlineData(1, 1, false)]
    public void AFacilityIsDismantledByAnyOfItsSquares(int x, int y, bool found)
    {
        var campaign = Campaign([At("WIDE", 1, 0)]);
        AssertAnswer(found ? null : "No facility at that position.", campaign, Dismantle(campaign, x, y));
        Assert.Equal(found ? 1 : 2, campaign.Capture().Bases[0].Facilities.Count);
    }

    /// <summary>A new facility next to a finished one is not queued, and brings a queued one forward; a finished one does not (<c>reCalcQueuedBuildings</c>).</summary>
    [Theory]
    [InlineData("QUICK", 1, 6)]
    [InlineData("INSTANT", 0, 25)]
    public void ANewFacilityBringsAQueuedOneForward(string rule, int days, int queued)
    {
        // (1, 1) waits for (1, 0), which takes another 20 days.
        var campaign = Campaign([At("SLOW", 1, 0, 20), At("PLAIN", 1, 1, 25)], queue: true);
        AssertAnswer(null, campaign, Build(campaign, rule, 0, 1));
        Assert.Equal((days, queued), (Days(campaign, 0, 1), Days(campaign, 1, 1)));
    }

    /// <summary>
    /// What a finished facility leaves: one of its size, or one for each square, row by row and from the first again; its time is its own
    /// or the <c>removalTime</c>, and it is an upgrade unless it is finished at once. Such a facility goes though others are behind it.
    /// </summary>
    [Theory]
    [InlineData("LEAVES_BIG", 0, "BIG_RUIN 1,0 4 True")]
    [InlineData("LEAVES_BIG_SOON", 0, "BIG_RUIN 1,0 3 True")]
    [InlineData("LEAVES_BIG_NOW", 0, "BIG_RUIN 1,0 0 False")]
    [InlineData("LEAVES_THREE", 0, "RUIN_A 1,0 6 True; RUIN_B 2,0 7 True; RUIN_C 1,1 0 False; RUIN_A 2,1 6 True")]
    [InlineData("LEAVES_THREE_SOON", 0, "RUIN_A 1,0 2 True; RUIN_B 2,0 2 True; RUIN_C 1,1 2 True; RUIN_A 2,1 2 True")]
    [InlineData("LEAVES_THREE", 1, "")]
    public void ADismantledFacilityLeavesItsRemainders(string rule, int days, string left)
    {
        var campaign = Campaign([At(rule, 1, 0, days), At("PLAIN", 3, 0)]);
        AssertAnswer(null, campaign, Dismantle(campaign, 1, 0));
        Assert.Equal(left, string.Join("; ", campaign.Capture().Bases[0].Facilities.Where(static facility => facility.X is 1 or 2)
            .Select(static facility => FormattableString.Invariant($"{facility.RuleId} {facility.X},{facility.Y} {facility.BuildTime} {facility.HadPreviousFacility}"))));
    }

    /// <summary>
    /// A facility over others is built sooner by the days spent on them, each by its share of the area, and is an upgrade when one of them
    /// was finished. One that is only queued spares nothing.
    /// </summary>
    [Theory]
    [InlineData(null, 15, true, "WIDE 1,0 0", "PLAIN 1,1 0", "PLAIN 2,1 1")] // 2.5 + 1.25 + 1
    [InlineData(50, 18, true, "WIDE 1,0 0", "PLAIN 1,1 0", "PLAIN 2,1 1")]
    [InlineData(null, 17, true, "WIDE 1,0 0")] // 2.5 is rounded away from zero.
    [InlineData(null, 19, true, "PLAIN 1,0 0", "PLAIN 2,0 9")]
    [InlineData(null, 20, false, "PLAIN 1,0 1", "WIDE 1,1 1")]
    [InlineData(2000, 1, true, "WIDE 1,0 0")]
    public void AFacilityOverOthersIsBuiltSooner(int? scaling, int days, bool upgrade, params string[] old)
    {
        var campaign = Campaign([.. old.Select(static text => text.Split(' ', ',')).Select(static part =>
            At(part[0], int.Parse(part[1], CultureInfo.InvariantCulture), int.Parse(part[2], CultureInfo.InvariantCulture), int.Parse(part[3], CultureInfo.InvariantCulture)))], scaling: scaling);
        AssertAnswer(null, campaign, Build(campaign, "SQUARE_OVER", 1, 0));
        var built = Assert.Single(campaign.Capture().Bases[0].Facilities, static facility => facility.X > 0);
        Assert.Equal(("SQUARE_OVER", days, upgrade), (built.RuleId, built.BuildTime, built.HadPreviousFacility));
    }

    /// <summary>The port's own: numbers that no mod means, each with its sentence.</summary>
    [Theory]
    [InlineData("NEGATIVE_TIME", null, 0, "Facility construction time cannot be negative.")]
    [InlineData("NEGATIVE_COST", null, 0, "Facility item cost cannot be negative.")]
    [InlineData("PLAIN", "NEGATIVE_BACK", 0, "Invalid facility refund item.")]
    [InlineData(null, "NEGATIVE_BACK", 0, "Invalid facility refund item.")]
    [InlineData(null, "UNKNOWN_BACK", 0, "Invalid facility refund item.")]
    [InlineData(null, "NEGATIVE_COST", 6, "Invalid facility refund item.")] // Only queued: the cost comes back.
    public void ANegativeNumberOfARuleIsRefused(string? rule, string? old, int days, string reason)
    {
        var campaign = Campaign(old is null ? [] : [At(old, 1, 0, days)], items: ("CRATE", 5));
        AssertAnswer(reason, campaign, rule is null ? Dismantle(campaign, 1, 0) : Build(campaign, rule, 1, 0));
    }

    /// <summary>A reduction past the range, and a negative one that makes the building time pass it.</summary>
    [Theory]
    [InlineData(1000, "PLAIN")]
    [InlineData(-100, "AGES")]
    public void AReductionPastTheRangeIsRefused(int scaling, string rule)
    {
        var campaign = Campaign([At("AGES", 1, 0)], scaling: scaling);
        AssertAnswer("Construction reduction exceeds the supported range.", campaign, Build(campaign, rule, 1, 0));
    }

    [Fact]
    public void ARemainderWithANegativeTimeBlocksTheDismantling()
    {
        var campaign = Campaign([At("LEAVES", 1, 0)]);
        AssertAnswer("Dismantling construction time cannot be negative.", campaign, Dismantle(campaign, 1, 0));
    }
}
