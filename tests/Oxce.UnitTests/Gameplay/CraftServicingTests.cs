using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Gameplay;

public sealed class CraftServicingTests
{
    [Fact]
    public void RearmRangeRejectsInvalidConsumedAmmoWithoutChangingStocks()
    {
        var rules = CampaignLogisticsTests.LoadFixture().RuntimeRules;
        var state = new CraftLogisticsState(100, 0, "STR_REARMING", [new("FIXED", -1, true)], new Dictionary<string, int>(), []);
        var stores = new Dictionary<string, int> { ["BULKY"] = 1 };
        Assert.Throws<InvalidDataException>(() => CraftServicing.TryForecastRearmRange(state, rules, stores, out _));
        Assert.Equal(1, stores["BULKY"]);
        Assert.Equal(-1, state.Weapons[0]!.Ammo);
    }

    [Theory]
    [InlineData(-1, 1, 1)]
    [InlineData(0, -1, 1)]
    [InlineData(0, 1, -1)]
    public void FacilityServiceRejectsNegativeConsumedInputs(int ammo, int rate, int stock) =>
        Assert.Throws<InvalidDataException>(() => FacilityServicing.Rearm(ammo, 2, rate, 0, false, true, stock));

    [Fact]
    public void FacilityServiceClampsLargeRatesBeforeAddition()
    {
        Assert.Equal((int.MaxValue, false, 1, false),
            FacilityServicing.Rearm(int.MaxValue - 1, int.MaxValue, int.MaxValue, 0, false, true, int.MaxValue));
        Assert.Equal((int.MaxValue, false, 0, false),
            FacilityServicing.Rearm(int.MaxValue - 1, int.MaxValue, int.MaxValue, 0, false, false, 0));
    }

    [Theory]
    [InlineData(0, 10, -1, 10, false)]
    [InlineData(0, 10, 0, 0, false)]
    [InlineData(0, 10, -2, 0, false)]
    [InlineData(10, 10, 125, 10, false)]
    [InlineData(0, 10, 100, 1, true)]
    [InlineData(9, 10, 250, 10, true)]
    [InlineData(2147483646, 2147483647, 1000, 2147483647, true)]
    public void GeoscapeShieldRechargeClampsAndOnlyDrawsForPositiveRates(
        int shield, int capacity, int rate, int expected, bool draws)
    {
        var state = new CraftLogisticsState(100, 0, "STR_OUT", [], new Dictionary<string, int>(), [])
        { Shield = shield };
        var random = new SplitMix64RandomSource(17);
        var control = new SplitMix64RandomSource(17);
        if (draws) control.NextInclusive(0, 99);
        var actual = CraftServicing.RechargeGeoscapeShield(state, capacity, rate, random);
        Assert.Equal(expected, actual.Shield);
        Assert.Equal(control.State, random.State);
        if (expected == shield) Assert.Same(state, actual);
    }

    [Fact]
    public void GeoscapeShieldFractionUsesTheReferenceStrictPercentComparison()
    {
        var state = new CraftLogisticsState(100, 0, "STR_OUT", [], new Dictionary<string, int>(), []);
        for (ulong seed = 0; seed < 30; seed++)
        {
            var roll = new SplitMix64RandomSource(seed).NextInclusive(0, 99);
            // A roll equal to the remainder fails; one below it succeeds.
            Assert.Equal(1, CraftServicing.RechargeGeoscapeShield(state, 10, 100 + roll,
                new SplitMix64RandomSource(seed)).Shield);
            if (roll < 99)
                Assert.Equal(2, CraftServicing.RechargeGeoscapeShield(state, 10, 101 + roll,
                    new SplitMix64RandomSource(seed)).Shield);
        }
    }

    [Fact]
    public void HourlyRepairRearmAndHalfHourlyRefuelSurviveEveryReload()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var initial = CampaignLogisticsTests.Create(content).Capture();
        var rules = content.RuntimeRules;
        var ship = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0)
            with
        { Status = "STR_REPAIRS", Damage = 1, Fuel = 99, Weapons = [new("FIXED", 9, true), null] };
        var campaign = CampaignState.Restore(initial with
        {
            Bases = [initial.Bases[0] with
        { Crafts = [new("SHIP", 1) { Logistics = ship }], Items = new Dictionary<string, int> { ["BULKY"] = 1 } }]
        }, content, new SplitMix64RandomSource(0));
        Assert.Empty(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<CampaignActionBlocked>());
        Assert.Equal("STR_REARMING", State().Status);
        Assert.Equal(0, State().Damage);
        Reload();
        campaign.Execute(new AdvanceCampaignTime(720));
        Assert.Equal(10, State().Weapons[0]!.Ammo);
        Assert.False(State().Weapons[0]!.Rearming);
        Assert.Equal("STR_REARMING", State().Status); // No early transition on completing the last weapon.
        Reload();
        campaign.Execute(new AdvanceCampaignTime(720));
        Assert.Equal("STR_READY", State().Status);
        Assert.Equal(100, State().Fuel);
        Reload();

        CraftLogisticsState State() => campaign.Capture().Bases[0].Crafts[0].Logistics!;
        void Reload()
        {
            var snapshot = campaign.Capture();
            campaign = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(snapshot), content, seed: 7, name: "service.sav").Campaign;
            Assert.Equivalent(snapshot, campaign.Capture(), strict: true);
        }
    }

    [Fact]
    public void RearmingForecastSharesExecutionAndDoesNotMutateInputs()
    {
        var rules = CampaignLogisticsTests.LoadFixture().RuntimeRules;
        var state = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0)
            with
        { Status = "STR_REARMING", Weapons = [new("FIXED", 0, true), null] };
        var stores = new Dictionary<string, int> { ["BULKY"] = 2 };
        var random = new SplitMix64RandomSource(7);
        var before = random.State;
        var executed = CraftServicing.Rearm(state, rules, stores, random);
        Assert.True(CraftServicing.TryForecastRearm(state, rules, stores, out var forecast));
        Assert.Equivalent(executed, forecast, strict: true);
        Assert.Equal(before, random.State);
        Assert.Equal(0, state.Weapons[0]!.Ammo);
        Assert.Equal(2, stores["BULKY"]);
    }

    [Fact]
    public void AmmunitionShortageClearsOnlyFirstWeaponAndDoesNotSkipItsHour()
    {
        var rules = CampaignLogisticsTests.LoadFixture().RuntimeRules;
        var state = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0)
            with
        { Status = "STR_REARMING", Weapons = [new("FIXED", 0, true), new("FIXED", 0, true)] };
        var result = CraftServicing.Rearm(state, rules, new Dictionary<string, int>(), new SplitMix64RandomSource(1));
        Assert.True(result.MissingAmmo);
        Assert.False(result.State.Weapons[0]!.Rearming);
        Assert.True(result.State.Weapons[1]!.Rearming);
        Assert.Equal("STR_REARMING", result.State.Status);
        Assert.Equal(0, result.ClipsUsed);
    }

    [Fact]
    public void ArrivingAmmunitionRestartsAWeaponStoppedByShortage()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var snapshot = CampaignLogisticsTests.Create(content).Capture();
        var ship = CraftLogistics.Purchase(content.RuntimeRules.Crafts[content.RuntimeRules.Crafts.GetRequired("SHIP")].Value,
            content.RuntimeRules, 0, 0) with
        {
            Status = "STR_REFUELLING",
            Weapons = [new("FIXED", 0, false), null]
        };
        var transfer = new TransferSnapshot(1, 1, CampaignTransferKind.Item, "BULKY", 1)
        { PreservationKey = "arriving-ammunition" };
        var campaign = CampaignState.Restore(snapshot with
        {
            Time = snapshot.Time with { Minute = 59, Second = 55 },
            Bases = [snapshot.Bases[0] with
            {
                Crafts = [new("SHIP", 1) { Logistics = ship }],
                Items = new Dictionary<string, int>(),
                Transfers = [transfer]
            }]
        }, content, new SplitMix64RandomSource(0));

        campaign.Execute(new AdvanceCampaignTime(1));

        var arrived = campaign.Capture().Bases[0];
        Assert.Equal(1, arrived.Items["BULKY"]);
        Assert.Equal("STR_REARMING", arrived.Crafts[0].Logistics!.Status);
        Assert.True(arrived.Crafts[0].Logistics!.Weapons[0]!.Rearming);
    }

    /// <summary>CraftWeapon::load does not clamp, so a starting craft may carry more than a mod's lowered ammoMax (40k's
    /// STR_CANNON_UC: 100 rounds of 50). Only setAmmo, by a rearming or a shot, brings it down.</summary>
    [Theory]
    [InlineData("STR_READY", false, 20)]
    [InlineData("STR_REARMING", true, 10)]
    public void AWeaponAboveItsMaximumKeepsItsRoundsUntilItIsRearmed(string status, bool rearming, int expected)
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var snapshot = CampaignLogisticsTests.Create(content).Capture();
        var ship = CraftLogistics.Purchase(content.RuntimeRules.Crafts[content.RuntimeRules.Crafts.GetRequired("SHIP")].Value,
            content.RuntimeRules, 0, 0) with
        { Weapons = [new("FIXED", 20, rearming), null], Status = status, Fuel = 100 };
        var campaign = CampaignState.Restore(snapshot with
        {
            Bases = [snapshot.Bases[0] with
            { Crafts = [new("SHIP", 1) { Logistics = ship }], Items = new Dictionary<string, int> { ["BULKY"] = 1 } }]
        }, content, new SplitMix64RandomSource(0));

        Assert.Empty(campaign.Execute(new AdvanceCampaignTime(720)).Events.OfType<CampaignActionBlocked>());

        var weapon = campaign.Capture().Bases[0].Crafts[0].Logistics!.Weapons[0]!;
        Assert.Equal(expected, weapon.Ammo);
        Assert.False(weapon.Rearming);
    }

    /// <summary>CraftWeapon::rearm on such a weapon counts the clips above the maximum as used below zero.</summary>
    [Theory]
    [InlineData(50, 0)]
    [InlineData(10, -4)]
    public void RearmingAWeaponAboveItsMaximumFollowsTheReferenceArithmetic(int clipSize, int clipsUsed)
    {
        var rules = CampaignLogisticsTests.LoadFixture().RuntimeRules;
        var rule = rules.CraftWeapons.GetRequiredValue("FIXED") with { AmmoMaximum = 50, RearmRate = 100 };
        var result = CraftServicing.RearmWeapon(new("FIXED", 100, true), rule, 5, clipSize, new SplitMix64RandomSource(0));
        Assert.Equal((new CraftWeaponSnapshot("FIXED", 50, false), clipsUsed), result);
    }

    /// <summary>CraftWeapon::isRearming is false for a disabled weapon: Craft::rearm goes on to the next weapon, and
    /// the disabled one keeps its flag and takes no clips.</summary>
    [Fact]
    public void ADisabledWeaponIsNotRearmedAndDoesNotHoldUpTheNextOne()
    {
        var rules = CampaignLogisticsTests.LoadFixture().RuntimeRules;
        var disabled = new CraftWeaponSnapshot("FIXED", 2, true, true);
        var state = new CraftLogisticsState(100, 0, "STR_REARMING", [disabled, new("FIXED", 9, true)], new Dictionary<string, int>(), []);
        var stores = new Dictionary<string, int> { ["BULKY"] = 1 };

        var next = CraftServicing.Rearm(state, rules, stores, new SplitMix64RandomSource(0));
        Assert.Equal([disabled, new CraftWeaponSnapshot("FIXED", 10)], next.State.Weapons);

        var alone = CraftServicing.Rearm(state with { Weapons = [disabled, null] }, rules, new Dictionary<string, int>(), new SplitMix64RandomSource(0));
        Assert.Equal("STR_REFUELLING", alone.State.Status);
        Assert.Equal(disabled, alone.State.Weapons[0]);
        Assert.Equal(0, alone.ClipsUsed);
        Assert.False(alone.MissingAmmo);
    }

    /// <summary>Craft::refuel asks isRearming too, so a full craft is ready with a disabled weapon short of ammunition.</summary>
    [Theory]
    [InlineData(true, "STR_READY")]
    [InlineData(false, "STR_REARMING")]
    public void AFullCraftWaitsOnlyForAnEnabledWeapon(bool disabled, string expected)
    {
        var rules = CampaignLogisticsTests.LoadFixture().RuntimeRules;
        var rule = rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value;
        var state = new CraftLogisticsState(100, 0, "STR_REFUELLING", [new("FIXED", 2, true, disabled), null], new Dictionary<string, int>(), []);
        Assert.Equal(expected, CraftLogistics.Refuel(state, rule, rules, 0).State.Status);
    }

    [Fact]
    public void InvalidServiceValuesStopBeforeTickAndStockMutation()
    {
        var content = CampaignLogisticsTests.LoadFixture();
        var snapshot = CampaignLogisticsTests.Create(content).Capture();
        var ship = CraftLogistics.Purchase(content.RuntimeRules.Crafts[content.RuntimeRules.Crafts.GetRequired("SHIP")].Value,
            content.RuntimeRules, 0, 0) with
        { Weapons = [new("FIXED", int.MaxValue, true), null], Status = "STR_REARMING" };
        var campaign = CampaignState.Restore(snapshot with { Bases = [snapshot.Bases[0] with { Crafts = [new("SHIP", 1) { Logistics = ship }] }] },
            content, new SplitMix64RandomSource(0));
        var before = campaign.Capture();
        Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<CampaignActionBlocked>());
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }
}
