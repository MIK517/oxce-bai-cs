using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S14: what keeps a facility from being dismantled or built over (<c>Base::isAreaInUse</c>), and the rooms of a base,
/// whose sums pass the range of an int without a refusal.
/// </summary>
public sealed class StrategicFacilityUseTests
{
    private const int Huge = 2_000_000_000;

    private static RuntimeContent Content => StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-bases.rul"], """
        defeatScore: -100000
        soldiers:
          - {type: RECRUIT, trainingStatCaps: {tu: 100}}
        items:
          - {type: CRATE, size: 1}
          - {type: ALIEN, liveAlien: true, costBuy: 1}
        research:
          - {name: ALIEN, cost: 1, needItem: true, destroyItem: true}
          - {name: LONG, cost: 1000}
        manufacture:
          - {name: MAKE, time: 1000, producedItems: {SUPPLY: 1}}
          - {name: WIDE, time: 1000, space: 2000000000, producedItems: {SUPPLY: 1}}
          - {name: WIDE_TOO, time: 1000, space: 2000000000, producedItems: {SUPPLY: 1}}
          - {name: MAKE_SHIP, category: STR_CRAFT, time: 1000, producedItems: {SHIP: 1}}
        facilities:
          - {type: SHED, mapName: LOGISTICS, storage: 100}
          - {type: SHED_TOO, mapName: LOGISTICS, storage: 100, buildTime: 5, buildOverFacilities: [SHED]}
          - {type: HANGAR, mapName: LOGISTICS, crafts: 5, buildTime: 9}
          - {type: PSI, mapName: LOGISTICS, psiLabs: 1}
          - {type: HALL, mapName: LOGISTICS, storage: 100, personnel: 100, crafts: 5, aliens: 5, labs: 5, workshops: 5, psiLabs: 5, trainingRooms: 5}
          - {type: VAST, mapName: LOGISTICS, psiLabs: 2000000000, aliens: 2000000000, trainingRooms: 2000000000, labs: 2000000000, workshops: 2000000000}

        """, extraRulesAfterOverlays: true);

    internal static FacilitySnapshot At(string rule, int x, int y, int days = 0, bool upgrade = false) => new(rule, x, y, days, 0, false, false, upgrade);

    /// <summary>A base with an access lift (stores and quarters for 10, two hangars), the facilities given and nothing in use.</summary>
    internal static CampaignState Campaign(RuntimeContent content, FacilitySnapshot[] facilities, Func<BaseSnapshot, BaseSnapshot>? use = null,
        Func<CampaignSnapshot, CampaignSnapshot>? adjust = null)
    {
        var snapshot = CreateSnapshot(content, "Facility use");
        var owner = snapshot.Bases[0];
        owner = owner with
        {
            Crafts = [],
            Soldiers = [.. owner.Soldiers.Take(2).Select(static soldier => soldier with { Personal = soldier.Personal! with { CraftType = "", CraftId = 0 } })],
            Items = new Dictionary<string, int>(),
            Scientists = 0,
            Engineers = 0,
            Facilities = [.. owner.Facilities, .. facilities],
        };
        snapshot = snapshot with { Bases = [use?.Invoke(owner) ?? owner], Funds = [10_000_000_000] };
        return CampaignState.Restore(adjust?.Invoke(snapshot) ?? snapshot, content, new SplitMix64RandomSource(17));
    }

    internal static CraftSnapshot[] Ships(RuntimeContent content, int count)
    {
        var ship = CreateSnapshot(content, "Ships").Bases[0].Crafts.First(static craft => craft.RuleId == "SHIP");
        return [.. Enumerable.Range(1, count).Select(id => ship with { Id = id, Logistics = ship.Logistics! with { Status = "STR_READY", Weapons = [null, null], Items = new Dictionary<string, int>(), Vehicles = [] } })];
    }

    private static SoldierSnapshot Trains(SoldierSnapshot soldier, bool physical, bool psi) =>
        soldier with { Personal = soldier.Personal! with { Training = physical, PsiTraining = psi } };

    private static void AssertInUse(CampaignState campaign, string? reason, ICampaignCommand? command = null)
    {
        var owner = campaign.Capture().Bases[0];
        var blocked = campaign.Execute(command ?? new DismantleCampaignFacility(owner.Id, 1, 0)).Events.OfType<CampaignActionBlocked>().ToArray();
        Assert.Null(campaign.QueryFault());
        if (reason is not null)
        {
            Assert.Equal(reason, Assert.Single(blocked).Reason);
            Assert.Equal(owner.Facilities, campaign.Capture().Bases[0].Facilities);
            return;
        }
        Assert.Empty(blocked);
        var removed = owner.Facilities.Single(static facility => facility is { X: 1, Y: 0 }).RuleId;
        Assert.DoesNotContain(campaign.Capture().Bases[0].Facilities, facility => facility is { X: 1, Y: 0 } && facility.RuleId == removed);
    }

    /// <summary>With the limits enforced a facility that is being upgraded gives no stores until it is finished (<c>addWithoutStores</c>).</summary>
    [Theory]
    [InlineData(true, 5, false, "STR_FACILITY_IN_USE_STORAGE")]
    [InlineData(true, 5, true, "STR_FACILITY_IN_USE_STORAGE")]
    [InlineData(true, 0, false, null)]
    [InlineData(false, 5, false, null)]
    [InlineData(false, 5, true, null)]
    public void AFacilityUnderUpgradeGivesNoStoresWhereTheLimitsAreEnforced(bool enforced, int days, bool buildOver, string? reason)
    {
        var campaign = Campaign(Content, [At("SHED", 1, 0), At("SHED_TOO", 0, 1, days, days != 0)],
            static owner => owner with { Items = new Dictionary<string, int> { ["CRATE"] = 12 } },
            snapshot => snapshot with { Options = snapshot.Options with { StorageLimitsEnforced = enforced } });
        AssertInUse(campaign, reason, buildOver ? new BuildCampaignFacility(campaign.Capture().Bases[0].Id, "SHED_TOO", 1, 0) : null);
    }

    /// <summary>The check by type counts a hangar that is still being built, the one of all hangars does not.</summary>
    [Theory]
    [InlineData(3, 9, "STR_FACILITY_IN_USE_HANGARS")]
    [InlineData(3, 0, null)]
    [InlineData(2, 9, null)]
    public void AHangarStaysWhileTheOtherOneIsStillBeingBuilt(int crafts, int days, string? reason)
    {
        var content = Content;
        AssertInUse(Campaign(content, [At("HANGAR", 1, 0), At("HANGAR", 0, 1, days)], owner => owner with { Crafts = Ships(content, crafts) }), reason);
    }

    [Theory]
    [InlineData(true, "STR_FACILITY_IN_USE_PSI_LABS")]
    [InlineData(false, null)]
    public void ASoldierOnTheWayHomeInPsiTrainingNeedsAPsiLab(bool trains, string? reason) =>
        AssertInUse(Campaign(Content, [At("PSI", 1, 0), At("PSI", 0, 1)], owner => owner with
        {
            Soldiers = [Trains(owner.Soldiers[0], false, true)],
            Transfers = [new TransferSnapshot(900, 5, CampaignTransferKind.Soldier, owner.Soldiers[1].RuleId, 1, Trains(owner.Soldiers[1], false, trains))],
        }), reason);

    /// <summary>A hall whose every room is in use, and each time one use less: the first reason is that of <c>Base::isAreaInUse</c>'s order.</summary>
    [Theory]
    [InlineData(0, "STR_FACILITY_IN_USE_PRISONS")]
    [InlineData(1, "STR_FACILITY_IN_USE_HANGARS")]
    [InlineData(2, "STR_FACILITY_IN_USE_STORAGE")]
    [InlineData(3, "STR_FACILITY_IN_USE_QUARTERS")]
    [InlineData(4, "STR_FACILITY_IN_USE_LABORATORIES")]
    [InlineData(5, "STR_FACILITY_IN_USE_WORKSHOPS")]
    [InlineData(6, "STR_FACILITY_IN_USE_HANGARS")]
    [InlineData(7, "STR_FACILITY_IN_USE_PSI_LABS")]
    [InlineData(8, "STR_FACILITY_IN_USE_GYMS")]
    [InlineData(9, null)]
    public void TheReasonsComeInTheReferencesOrder(int unused, string? reason)
    {
        var content = Content;
        var items = new Dictionary<string, int>();
        if (unused <= 0) items["ALIEN"] = 1;
        if (unused <= 2) items["CRATE"] = 12;
        AssertInUse(Campaign(content, unused <= 1 ? [At("HALL", 1, 0)] : [At("HALL", 1, 0), At("HANGAR", 0, 1, 9)], owner => owner with
        {
            Items = items,
            Crafts = unused <= 6 ? Ships(content, 3) : [],
            Engineers = unused <= 3 ? 20 : 0,
            Research = unused <= 4 ? [new ResearchProjectSnapshot("LONG", 1, 0, 1000)] : [],
            Productions = unused <= 5 ? [new ProductionSnapshot("MAKE", 1, 0, 1, false, false, false, new Dictionary<string, int>())] : [],
            Soldiers = [Trains(owner.Soldiers[0], unused <= 8, unused <= 7), owner.Soldiers[1]],
        }), reason);
    }

    private static readonly FacilitySnapshot[] TwoVast = [At("VAST", 1, 0), At("VAST", 0, 1)];

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void RoomsPastTheRangeTakeASoldierInTraining(bool physical, bool psi)
    {
        var campaign = Campaign(Content, TwoVast);
        var owner = campaign.Capture().Bases[0];
        Assert.Empty(campaign.Execute(new SetSoldierTraining(owner.Id, owner.Soldiers[0].Id, physical, psi)).Events.OfType<CampaignActionBlocked>());
        var trained = campaign.Capture().Bases[0].Soldiers[0].Personal!;
        Assert.Equal((physical, psi), (trained.Training, trained.PsiTraining));
    }

    /// <summary>The day asks for the gyms (a healed soldier goes back to them) and the psi labs, the month for the psi labs.</summary>
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 1)]
    [InlineData(false, 31)]
    public void TimePassesMidnightWithRoomsPastTheRange(bool anytime, int day)
    {
        var campaign = Campaign(Content, TwoVast, static owner => owner with
        {
            Soldiers = [owner.Soldiers[0] with { Personal = owner.Soldiers[0].Personal! with { ReturnToTrainingWhenHealed = true } }, owner.Soldiers[1]],
        }, snapshot => snapshot with
        {
            Time = new CampaignTime(1, day, 1, 1999, 23, 59, 55),
            Options = snapshot.Options with { AnytimePsiTraining = anytime },
        });
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Empty(result.Events.OfType<CampaignActionBlocked>());
        Assert.Equal(day == 31, result.Events.OfType<MonthlyReportReady>().Any());
        Assert.True(campaign.Capture().Bases[0].Soldiers[0].Personal!.Training);
    }

    [Fact]
    public void LaboratoriesAndWorkshopsPastTheRangeAreShownAsItsEndAndTakeStaff()
    {
        var campaign = Campaign(Content, TwoVast, static owner => owner with { Scientists = 5, Engineers = 5 });
        var id = campaign.Capture().Bases[0].Id;
        var rooms = campaign.QueryResearchProduction(0);
        Assert.Equal((int.MaxValue, int.MaxValue), (rooms.LaboratoriesAvailable, rooms.WorkshopsAvailable));
        Assert.Equal(5, Assert.Single(campaign.Execute(new ConfigureResearchProject(id, "LONG", 5)).Events.OfType<CampaignResearchChanged>()).Assigned);
        Assert.Equal(5, Assert.Single(campaign.Execute(new ConfigureProductionProject(id, "MAKE", 5, 1, Start: true)).Events.OfType<CampaignProductionChanged>()).Assigned);
        Assert.Null(campaign.QueryFault());
    }

    [Fact]
    public void WorkshopSpaceInUsePastTheRangeIsCounted()
    {
        // Two projects of 2,000,000,000 and their engineers, in three vast workshops and then in two.
        var campaign = Campaign(Content, [.. TwoVast, At("VAST", 1, 1)], static owner => owner with
        {
            Productions = [Wide("WIDE"), Wide("WIDE_TOO")],
        });
        Assert.Equal(Huge - 2, campaign.QueryResearchProduction(0).WorkshopsAvailable);
        AssertInUse(campaign, "STR_FACILITY_IN_USE_WORKSHOPS");

        static ProductionSnapshot Wide(string rule) => new(rule, 1, 0, 1, false, false, false, new Dictionary<string, int>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PrisonsAndPrisonersPastTheRangeAreCounted(bool arriving)
    {
        // The alien that a research holds is one more than an int can count.
        var campaign = Campaign(Content, [.. TwoVast, At("VAST", 1, 1)], owner => owner with
        {
            Items = arriving ? new Dictionary<string, int>() : new Dictionary<string, int> { ["ALIEN"] = int.MaxValue },
            Transfers = arriving ? [new TransferSnapshot(900, 5, CampaignTransferKind.Item, "ALIEN", int.MaxValue)] : [],
            Research = [new ResearchProjectSnapshot("ALIEN", 0, 0, 1)],
        });
        var owner = campaign.BaseStates[0];
        Assert.Equal((3L * Huge, int.MaxValue + 1L), (campaign.ContainmentAvailable(owner, 0), campaign.ContainmentUsed(owner, 0)));
        AssertInUse(campaign, null);
        // One vast prison is too small.
        AssertInUse(campaign, "STR_FACILITY_IN_USE_PRISONS", new DismantleCampaignFacility(owner.Id, 1, 1));
    }

    [Fact]
    public void APurchaseOfPrisonersAsksPrisonsPastTheRange()
    {
        var campaign = Campaign(Content, TwoVast);
        var id = campaign.Capture().Bases[0].Id;
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(new PrepareLogisticsQuote(id, LogisticsOperation.Purchase)).Events)).Quote;
        var row = Assert.Single(quote.Rows, static row => row.RuleId == "ALIEN");
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 10)])).Events));
        Assert.Equal(10, Assert.Single(campaign.Capture().Bases[0].Transfers).Quantity);
    }

    [Fact]
    public void CraftsThatAProductionStillMakesPastTheRangeNeedTheirHangars()
    {
        var content = Content;
        AssertInUse(Campaign(content, [At("HANGAR", 1, 0)], owner => owner with
        {
            Crafts = Ships(content, 1),
            Productions = [.. Enumerable.Repeat(new ProductionSnapshot("MAKE_SHIP", 0, 0, int.MaxValue, false, false, false, new Dictionary<string, int>()), 2)],
        }), "STR_FACILITY_IN_USE_HANGARS");
    }

    /// <summary><c>Base::destroyFacility</c>: what an empty hangar would have held goes with it, here two productions of 2,147,483,647 crafts each.</summary>
    [Fact]
    public void AnEmptyHangarIsLostWithCraftsInProductionPastTheRange()
    {
        var campaign = Campaign(Content, [At("HANGAR", 1, 0)], owner => owner with
        {
            Productions = [.. Enumerable.Repeat(new ProductionSnapshot("MAKE_SHIP", 3, 0, int.MaxValue, false, false, false, new Dictionary<string, int>()), 2)],
        });
        var (destroyed, _) = campaign.DamageBaseFacilities(campaign.BaseStates[0], 1, static _ => { });
        Assert.Equal(new DestroyedFacilityCount("HANGAR", 1), Assert.Single(destroyed));
        var after = campaign.Capture().Bases[0];
        Assert.Equal((0, 6, "STORES"), (after.Productions.Count, after.Engineers, Assert.Single(after.Facilities).RuleId));
    }
}
