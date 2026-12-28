using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Gameplay;

public sealed class CampaignLogisticsTests
{
    [Fact]
    public void LogisticsAreBlockedUntilTheStartingBaseIsPlaced()
    {
        var content = LoadFixture();
        var campaign = CreateUnplaced(content);
        var before = campaign.Capture();

        var blocked = Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new PrepareLogisticsQuote(0, LogisticsOperation.Purchase)).Events));

        Assert.Contains("Place the starting base", blocked.Reason, StringComparison.Ordinal);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.IsType<StartingBasePlaced>(Assert.Single(campaign.Execute(new PlaceStartingBase(0, "Alpha", 0, 0)).Events));
        Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(
            new PrepareLogisticsQuote(0, LogisticsOperation.Purchase)).Events));
    }

    [Fact]
    public void RestoreRejectsIncomingItemTotalsThatExceedQueryRange()
    {
        var content = LoadFixture();
        var snapshot = Create(content).Capture();
        var invalidBase = snapshot.Bases[0] with
        {
            Transfers =
            [
                new(1, 1, CampaignTransferKind.Item, "SUPPLY", int.MaxValue),
                new(2, 1, CampaignTransferKind.Item, "SUPPLY", 1),
            ],
        };
        var random = new SplitMix64RandomSource(7);
        var before = random.State;

        Assert.Throws<InvalidDataException>(() => CampaignState.Restore(snapshot with { Bases = [invalidBase] }, content, random));
        Assert.Equal(before, random.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StorageOptionControlsCraftTransferButPurchasesAlwaysCheckCapacity(bool enforce)
    {
        var content = LoadFixture();
        var initial = Create(content).Capture();
        var rules = content.RuntimeRules;
        var ship = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0)
            with
        { Status = "STR_READY", Weapons = [null, null], Items = new Dictionary<string, int> { ["SUPPLY"] = 1 } };
        var first = initial.Bases[0] with { Crafts = [new("SHIP", 1) { Logistics = ship }] };
        var second = first with { Id = 2, Name = "Beta", Crafts = [], Items = new Dictionary<string, int> { ["SUPPLY"] = 10 } };
        var campaign = CampaignState.Restore(initial with
        {
            Options = new(enforce, true, false),
            Bases = [first, second],
        }, content, new SplitMix64RandomSource(0));
        var purchase = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(new PrepareLogisticsQuote(2, LogisticsOperation.Purchase)).Events)).Quote;
        Assert.Equal(0, purchase.Rows.Single(r => r.RuleId == "SUPPLY").MaximumQuantity);
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(new PrepareLogisticsQuote(0, LogisticsOperation.Transfer, 2)).Events)).Quote;
        var craft = quote.Rows.Single(r => r.Kind == CampaignTransferKind.Craft);
        Assert.Equal(enforce ? 0 : 1, craft.MaximumQuantity);
        var result = campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(craft.Id, 1)]));
        Assert.Equal(enforce, result.Events.Single() is CampaignActionBlocked);
        var recruitQuote = Quote(campaign);
        var recruit = recruitQuote.Rows.Single(r => r.RuleId == "RECRUIT");
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(recruitQuote.Id, [new(recruit.Id, 1)])).Events));
        var snapshot = campaign.Capture();
        Assert.False(snapshot.Bases[0].Transfers.Single(t => t.Kind == CampaignTransferKind.Soldier).Soldier!.Personal!.AllowAutoCombat);
        var loaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(snapshot), content, seed: 0, name: "options.sav");
        Assert.Equal(snapshot.Options, loaded.Campaign.Options);
        Assert.Equivalent(snapshot, loaded.Campaign.Capture(), strict: true);
    }

    /// <summary>The reference makes a soldier with the option and reads its node over it: a save without the key, of a base, a transfer or the dead, has the option's value.</summary>
    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData(null, true)]
    public void ASoldierOfASaveWithoutTheAisKeyHasTheOptions(string? option, bool expected)
    {
        var content = LoadFixture();
        var initial = Create(content).Capture();
        var rule = content.RuntimeRules.Soldiers[content.RuntimeRules.Soldiers.GetRequired("RECRUIT")].Value;
        var personal = SoldierGeneration.Generate(rule, "ARMOR", 0, new HashSet<string>(StringComparer.Ordinal), new SplitMix64RandomSource(7), autoCombatDefault: !expected);
        SoldierSnapshot Soldier(int id) => new("RECRUIT", id) { Personal = personal };
        var snapshot = initial with
        {
            Bases = [initial.Bases[0] with { Soldiers = [Soldier(1)], Transfers = [new(1, 5, CampaignTransferKind.Soldier, "RECRUIT", 1, Soldier(2))] }],
            DeadSoldiers = [new(Soldier(3), initial.Time)],
        };
        var written = OxceSaveAdapter.EmitNewCampaign(snapshot);
        Assert.Equal([!expected, !expected, !expected], Flags(written));
        var without = string.Join('\n', written.Split('\n').Where(static line => !line.Contains("allowAutoCombat", StringComparison.Ordinal)));
        Assert.NotEqual(written.Length, without.Length);
        Assert.Equal([expected, expected, expected], Flags(without));

        bool[] Flags(string yaml)
        {
            var saved = TestFixtures.LogisticsSaveOptions() with { UserOptions = option is null ? null : UserOptions.Defaults.With("autoCombatDefaultSoldier", option) };
            var state = OxceSaveAdapter.Load(yaml, "flags.sav", content, new SplitMix64RandomSource(1), saved).Campaign.Capture();
            return [state.Bases[0].Soldiers[0].Personal!.AllowAutoCombat, state.Bases[0].Transfers[0].Soldier!.Personal!.AllowAutoCombat, state.DeadSoldiers[0].Soldier.Personal!.AllowAutoCombat];
        }
    }

    [Fact]
    public void AutoPatrollingCraftTransfersWithItsPatrolPoint()
    {
        // Transfer::advance only calls setBase and checkup; auto-patrol and its point survive.
        var content = LoadFixture();
        var initial = Create(content).Capture();
        var rules = content.RuntimeRules;
        var ship = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0) with
        {
            Status = "STR_READY",
            Fuel = 100,
            Weapons = [null, null],
            IsAutoPatrolling = true,
            AutoPatrolLongitude = 0.3,
            AutoPatrolLatitude = 0.1,
        };
        var first = initial.Bases[0] with
        {
            Name = "Alpha",
            Crafts = [new("SHIP", 4) { Logistics = ship, PreservationKey = "patrol-transfer-test" }],
            Soldiers = [],
        };
        var second = first with { Name = "Beta", Id = 2, Crafts = [] };
        var campaign = CampaignState.Restore(initial with { Bases = [first, second] }, content, new SplitMix64RandomSource(0));
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(
            new PrepareLogisticsQuote(0, LogisticsOperation.Transfer, 2)).Events)).Quote;
        var row = quote.Rows.Single(r => r.Kind == CampaignTransferKind.Craft);
        Assert.Null(row.UnavailableReason);
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(
            new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)])).Events));

        var elapsed = campaign.Execute(new AdvanceCampaignTime(5 * 720 + 1));

        Assert.DoesNotContain(elapsed.Events, item => item is CampaignActionBlocked);
        var arrived = Assert.Single(campaign.Capture().Bases[1].Crafts).Logistics!;
        Assert.True(arrived.IsAutoPatrolling);
        Assert.Equal(0.3, arrived.AutoPatrolLongitude);
        Assert.Equal(0.1, arrived.AutoPatrolLatitude);
    }

    [Fact]
    public void CraftTransferKeepsCrewAndCargoAndSaleUnloadsWithoutDeletingCrew()
    {
        var content = LoadFixture();
        var initial = Create(content).Capture();
        var rules = content.RuntimeRules;
        var ship = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0) with
        {
            Status = "STR_READY",
            Fuel = 100,
            Items = new Dictionary<string, int> { ["SUPPLY"] = 2 },
            Weapons = [new("FIXED", 1), null],
        };
        var soldierRule = rules.Soldiers[rules.Soldiers.GetRequired("RECRUIT")].Value;
        var personal = SoldierGeneration.Generate(soldierRule, "ARMOR", 0, new HashSet<string>(StringComparer.Ordinal), new SplitMix64RandomSource(7), autoCombatDefault: true)
            with
        { CraftType = "SHIP", CraftId = 4, Training = true };
        var first = initial.Bases[0] with
        {
            Name = "Alpha",
            Crafts = [new("SHIP", 4) { Logistics = ship, PreservationKey = "craft-transfer-test" }],
            Soldiers = [new("RECRUIT", 9) { Personal = personal, PreservationKey = "crew-transfer-test" }],
        };
        var second = first with { Name = "Beta", Id = 2, Crafts = [], Soldiers = [] };
        var campaign = CampaignState.Restore(initial with { Bases = [first, second] }, content, new SplitMix64RandomSource(0));
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(new PrepareLogisticsQuote(0, LogisticsOperation.Transfer, 2)).Events)).Quote;
        Assert.DoesNotContain(quote.Rows, r => r.Kind == CampaignTransferKind.Soldier);
        var row = quote.Rows.Single(r => r.Kind == CampaignTransferKind.Craft);
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)])).Events));
        var transit = campaign.Capture();
        Assert.Empty(transit.Bases[0].Crafts);
        Assert.Empty(transit.Bases[0].Soldiers);
        Assert.Equal(CampaignTransferKind.Soldier, transit.Bases[1].Transfers[0].Kind);
        Assert.Equal(CampaignTransferKind.Craft, transit.Bases[1].Transfers[1].Kind);
        Assert.Equivalent(ship, transit.Bases[1].Transfers[1].Craft!.Logistics, strict: true);
        var loaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(transit), content, seed: 0, name: "crew.sav");
        Assert.Single(loaded.Campaign.Execute(new AdvanceCampaignTime(5 * 720 + 1)).Events.OfType<SuppliesArrived>());
        var arrived = loaded.Campaign.Capture();
        Assert.Equal(4, Assert.Single(arrived.Bases[1].Soldiers).Personal!.CraftId);
        quote = Assert.IsType<LogisticsQuoted>(Assert.Single(loaded.Campaign.Execute(new PrepareLogisticsQuote(2, LogisticsOperation.Sell)).Events)).Quote;
        Assert.Equal(7, quote.UsedStores);
        row = quote.Rows.Single(r => r.Kind == CampaignTransferKind.Craft);
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(loaded.Campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)])).Events));
        var sold = loaded.Campaign.Capture();
        Assert.Empty(sold.Bases[1].Crafts);
        Assert.Equal("", Assert.Single(sold.Bases[1].Soldiers).Personal!.CraftType);
        Assert.Equal(5, sold.Bases[1].Items["SUPPLY"]);
        Assert.Equal(1, sold.Bases[1].Items["BULKY"]);
        Assert.Equal(arrived.Funds[0] + 500, sold.Funds[0]);
        var reloaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitLoadedCampaign(sold, loaded.Source), content, seed: 0, name: "unloaded.sav");
        Assert.Equivalent(sold, reloaded.Campaign.Capture(), strict: true);
    }

    [Fact]
    public void SoldierTransfersKeepIdentityAndDismissalReturnsArmor()
    {
        var content = LoadFixture();
        var initial = Create(content).Capture();
        var rule = content.RuntimeRules.Soldiers[content.RuntimeRules.Soldiers.GetRequired("RECRUIT")].Value;
        var personal = SoldierGeneration.Generate(rule, "ARMOR", 0, new HashSet<string>(StringComparer.Ordinal), new SplitMix64RandomSource(7), autoCombatDefault: true)
            with
        { Training = true, PsiTraining = true };
        var soldier = new SoldierSnapshot("RECRUIT", 9) { Personal = personal, PreservationKey = "created:transfer-test" };
        var first = initial.Bases[0] with { Name = "Alpha", Soldiers = [soldier] };
        var second = first with { Name = "Beta", Id = 2, Soldiers = [] };
        var campaign = CampaignState.Restore(initial with { Bases = [first, second] }, content, new SplitMix64RandomSource(0));
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(new PrepareLogisticsQuote(0, LogisticsOperation.Transfer, 2)).Events)).Quote;
        var row = quote.Rows.Single(r => r.Kind == CampaignTransferKind.Soldier);
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)])).Events));
        var transit = campaign.Capture();
        Assert.Empty(transit.Bases[0].Soldiers);
        var incoming = Assert.Single(transit.Bases[1].Transfers).Soldier!;
        Assert.Equal(9, incoming.Id);
        Assert.Equal(soldier.PreservationKey, incoming.PreservationKey);
        Assert.False(incoming.Personal!.Training);
        Assert.False(incoming.Personal.PsiTraining);
        Assert.True(incoming.Personal.ReturnToTrainingWhenHealed);
        var loaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(transit), content, seed: 0, name: "soldier-transit.sav");
        Assert.Single(loaded.Campaign.Execute(new AdvanceCampaignTime(5 * 720 + 1)).Events.OfType<SuppliesArrived>());
        Assert.Equivalent(incoming, Assert.Single(loaded.Campaign.Capture().Bases[1].Soldiers), strict: true);
        quote = Assert.IsType<LogisticsQuoted>(Assert.Single(loaded.Campaign.Execute(new PrepareLogisticsQuote(2, LogisticsOperation.Sell)).Events)).Quote;
        row = quote.Rows.Single(r => r.Kind == CampaignTransferKind.Soldier);
        var before = loaded.Campaign.Capture();
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(loaded.Campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)])).Events));
        var dismissed = loaded.Campaign.Capture();
        Assert.Empty(dismissed.Bases[1].Soldiers);
        Assert.Equal(before.Bases[1].Items["SUPPLY"] + 1, dismissed.Bases[1].Items["SUPPLY"]);
        Assert.Equal(before.Funds, dismissed.Funds);
    }

    [Fact]
    public void CraftPurchaseReservesHangarsAndPreservesWeaponsBeforeArrival()
    {
        var content = LoadFixture();
        var campaign = Create(content);
        var quote = Quote(campaign);
        var ship = quote.Rows.Single(r => r.RuleId == "SHIP");
        Assert.Equal(2, ship.MaximumQuantity);
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(
            quote.Id, [new(ship.Id, 2)])).Events));
        Assert.Equal(0, Quote(campaign).Rows.Single(r => r.RuleId == "SHIP").MaximumQuantity);
        var transit = campaign.Capture();
        var loaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(transit), content, seed: 0, name: "craft-order.sav");
        Assert.Equivalent(transit, loaded.Campaign.Capture(), strict: true);
        var events = loaded.Campaign.Execute(new AdvanceCampaignTime(10));
        Assert.Single(events.Events.OfType<SuppliesArrived>());
        var arrived = loaded.Campaign.Capture();
        Assert.Empty(arrived.Bases[0].Transfers);
        Assert.Equal(2, arrived.Bases[0].Crafts.Count);
        Assert.All(arrived.Bases[0].Crafts, c =>
        {
            Assert.Equal("STR_REARMING", c.Logistics!.Status);
            Assert.Equal("FIXED", c.Logistics.Weapons[0]!.RuleId);
            Assert.True(c.Logistics.Weapons[0]!.Rearming);
            Assert.Null(c.Logistics.Weapons[1]);
        });
        var servicing = loaded.Campaign.Execute(new AdvanceCampaignTime(1000));
        Assert.Empty(servicing.Events.OfType<CampaignActionBlocked>());
        Assert.Equal(2, servicing.Events.OfType<CraftArrivalServiceMessage>().Count());
        Assert.Equal(2, loaded.Campaign.Time.Hour);
        Assert.Equal(0, loaded.Campaign.Time.Minute);
        Assert.Equal(0, loaded.Campaign.Time.Second);
        Assert.All(loaded.Campaign.Capture().Bases[0].Crafts, c => Assert.False(c.Logistics!.Weapons[0]!.Rearming));
    }

    [Fact]
    public void UnarmedCraftGetsImmediateRefuellingDuringArrivalFallthrough()
    {
        var content = LoadFixture();
        var initial = Create(content).Capture();
        var rules = content.RuntimeRules;
        var ship = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0) with { Weapons = [null, null] };
        var campaign = CampaignState.Restore(initial with
        {
            Bases = [initial.Bases[0] with { Transfers = [new(1, 1, CampaignTransferKind.Craft, "SHIP", 1,
                Craft: new("SHIP", 1) { Logistics = ship })] }],
        }, content, new SplitMix64RandomSource(0));
        var result = campaign.Execute(new AdvanceCampaignTime(2));
        Assert.Equal(1, Assert.Single(result.Events.OfType<CampaignTimeAdvanced>()).Summary.TickCount);
        var arrived = Assert.Single(campaign.Capture().Bases[0].Crafts).Logistics!;
        Assert.Equal(1, arrived.Fuel);
        Assert.Equal("STR_REFUELLING", arrived.Status);
    }

    [Theory]
    [InlineData("RECRUIT")]
    [InlineData("TEMPLATE_RECRUIT")]
    public void RecruitsAreGeneratedBeforeTransitAndReloadDoesNotReroll(string type)
    {
        var content = LoadFixture();
        var campaign = Create(content);
        var quote = Quote(campaign);
        var recruit = quote.Rows.Single(r => r.RuleId == type);
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(
            quote.Id, [new(recruit.Id, 2)])).Events));
        var transit = campaign.Capture();
        Assert.Equal(2, transit.Bases[0].Transfers.Count);
        Assert.All(transit.Bases[0].Transfers, t => Assert.Equal("Alex Example", t.Soldier!.Personal!.Name));
        if (type == "TEMPLATE_RECRUIT")
        {
            var personal = transit.Bases[0].Transfers[0].Soldier!.Personal!;
            Assert.Equal(70, personal.InitialStats["tu"]);
            Assert.Equal(50, personal.CurrentStats["tu"]);
            Assert.Equal(0, personal.InitialStats["health"]);
            Assert.Equal(20, personal.CurrentStats["mana"]);
            Assert.Equal(20, personal.InitialStats["mana"]);
            Assert.Equal(2, personal.Rank);
            Assert.Equal(3, personal.Missions);
            Assert.Equal(4, personal.Kills);
            Assert.Equal(1.5f, personal.Recovery);
            Assert.True(personal.Training);
            Assert.Equal(2, personal.PreviousTransformations["PREVIOUS"]);
            Assert.Equal(4, personal.TransformationBonuses["BONUS_A"]);
            Assert.Equal(1, personal.TransformationBonuses["BONUS_B"]);
            Assert.Equal(2, personal.TransformationBonuses.Count);
            Assert.NotEqual(999, transit.Bases[0].Transfers[0].Soldier!.Id);
        }
        Assert.NotEqual(transit.Bases[0].Transfers[0].Soldier!.Id, transit.Bases[0].Transfers[1].Soldier!.Id);
        var loaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(transit), content, seed: 0, name: "recruits.sav");
        Assert.Equivalent(transit, loaded.Campaign.Capture(), strict: true);
        var randomBefore = loaded.Campaign.Capture().RandomState;
        Assert.Single(loaded.Campaign.Execute(new AdvanceCampaignTime(10)).Events.OfType<SuppliesArrived>());
        var arrived = loaded.Campaign.Capture();
        Assert.Equal(randomBefore, arrived.RandomState);
        Assert.Equivalent(transit.Bases[0].Transfers.Select(t => t.Soldier).ToArray(), arrived.Bases[0].Soldiers, strict: true);
    }

    [Fact]
    public void PurchaseReservesCapacityAndArrivesOnceAfterRestore()
    {
        var content = LoadFixture();
        var campaign = Create(content);
        var quote = Quote(campaign);
        var supply = Assert.Single(quote.Rows, r => r.RuleId == "SUPPLY");
        Assert.Equal(149, supply.UnitCost);
        Assert.Equal(8, supply.MaximumQuantity);
        var locked = Assert.Single(quote.Rows, r => r.RuleId == "LOCKED");
        Assert.Equal(0, locked.MaximumQuantity);
        var before = campaign.Capture();
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(
            new SubmitLogisticsOrder(quote.Id, [new(supply.Id, 3)])).Events));
        var ordered = campaign.Capture();
        Assert.Equal(before.Funds[0] - 447, ordered.Funds[0]);
        Assert.Equal(2, ordered.Bases[0].Items["SUPPLY"]);
        Assert.Equal(3, ordered.MonthlyPurchaseLog["SUPPLY"]);
        Assert.Equal(5, Quote(campaign).Rows.Single(r => r.RuleId == "SUPPLY").MaximumQuantity);
        var loaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(ordered), content, seed: 0, name: "order.sav");
        var restored = loaded.Campaign;
        Assert.Equivalent(ordered, restored.Capture(), strict: true);
        var arrival = restored.Execute(new AdvanceCampaignTime(100));
        Assert.Single(arrival.Events.OfType<SuppliesArrived>());
        Assert.Equal(1, Assert.Single(arrival.Events.OfType<CampaignTimeAdvanced>()).Summary.TickCount);
        Assert.Equal(5, restored.Capture().Bases[0].Items["SUPPLY"]);
        Assert.Empty(restored.Capture().Bases[0].Transfers);
        Assert.Empty(restored.Execute(new AdvanceCampaignTime(720)).Events.OfType<SuppliesArrived>());
        Assert.Equal(5, restored.Capture().Bases[0].Items["SUPPLY"]);
    }

    [Fact]
    public void CombinedOverCapacityAndDuplicateOrdersDoNotMutateState()
    {
        var campaign = Create(LoadFixture());
        var quote = Quote(campaign);
        var supply = quote.Rows.Single(r => r.RuleId == "SUPPLY");
        var bulky = quote.Rows.Single(r => r.RuleId == "BULKY");
        var before = campaign.Capture();
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(
            quote.Id, [new(supply.Id, 5), new(bulky.Id, 3)])).Events));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(
            quote.Id, [new(supply.Id, 1), new(supply.Id, 1)])).Events));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void ExhaustedTransferIdsRejectWholeOrderAndSellingStillWorks()
    {
        var content = LoadFixture();
        var before = Create(content).Capture() with
        {
            NextIds = new Dictionary<string, int> { ["oxcePortTransfer"] = int.MaxValue },
        };
        var campaign = CampaignState.Restore(before, content, new SplitMix64RandomSource(0));
        var quote = Quote(campaign);
        var supply = quote.Rows.Single(r => r.RuleId == "SUPPLY");
        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(
            quote.Id, [new(supply.Id, 1)])).Events));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        quote = Quote(campaign, LogisticsOperation.Sell);
        supply = quote.Rows.Single(r => r.RuleId == "SUPPLY");
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(
            quote.Id, [new(supply.Id, 2)])).Events));
        Assert.Equal(before.Funds[0] + 200, campaign.Capture().Funds[0]);
        Assert.False(campaign.Capture().Bases[0].Items.ContainsKey("SUPPLY"));
    }

    private static LogisticsQuote Quote(CampaignState campaign, LogisticsOperation operation = LogisticsOperation.Purchase) =>
        Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(new PrepareLogisticsQuote(0, operation)).Events)).Quote;

    [Fact]
    public void StaffAndItemsMoveBetweenBasesThroughSavedTransit()
    {
        var content = LoadFixture();
        var initial = Create(content).Capture();
        var origin = initial.Bases[0] with { Name = "Alpha" };
        var destination = origin with { Id = 7, Name = "Beta", Items = new Dictionary<string, int>(), Scientists = 0, Engineers = 0 };
        var campaign = CampaignState.Restore(initial with { Bases = [origin, destination] }, content, new SplitMix64RandomSource(0));
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(
            new PrepareLogisticsQuote(0, LogisticsOperation.Transfer, 7)).Events)).Quote;
        var scientist = quote.Rows.Single(r => r.Kind == CampaignTransferKind.Scientist);
        var supply = quote.Rows.Single(r => r.RuleId == "SUPPLY");
        var completed = Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(
            new SubmitLogisticsOrder(quote.Id, [new(scientist.Id, 1), new(supply.Id, 2)])).Events));
        Assert.Equal(1, completed.Cost); // Reference minimum even for colocated bases.
        var transit = campaign.Capture();
        Assert.Equal(0, transit.Bases[0].Scientists);
        Assert.Empty(transit.Bases[0].Items);
        Assert.Equal(2, transit.Bases[1].Transfers.Count);
        var loaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(transit), content, seed: 0, name: "transit.sav");
        var result = loaded.Campaign.Execute(new AdvanceCampaignTime(5 * 720 + 1));
        Assert.Single(result.Events.OfType<SuppliesArrived>());
        var arrived = loaded.Campaign.Capture();
        Assert.Equal(1, arrived.Bases[1].Scientists);
        Assert.Equal(2, arrived.Bases[1].Items["SUPPLY"]);
        Assert.Empty(arrived.Bases[1].Transfers);
        var reloaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitLoadedCampaign(arrived, loaded.Source), content, seed: 0, name: "arrived.sav");
        Assert.Equivalent(arrived, reloaded.Campaign.Capture(), strict: true);
    }

    [Fact]
    public void ASavedCraftWithoutStatusWeaponsOrItemsLoadsWithTheConstructorsDefaultsAndLeavesLogisticsOpen()
    {
        // Craft::Craft (Craft.cpp:59-84) then Craft::load (:118-273): every missing key keeps the constructor's value, an empty
        // slot per weapon slot of the rule and the owning base's position (setBase); the fixed weapon is not installed by a load.
        var content = LoadFixture();
        var rules = content.RuntimeRules;
        var initial = Create(content).Capture();
        var owner = initial.Bases[0] with
        {
            Longitude = 1.25,
            Latitude = 0.5,
            Crafts = [new("SHIP", 1) { Logistics = CraftLogistics.Purchase(rules.Crafts.GetRequiredValue("SHIP"), rules, 1.25, 0.5) }],
        };
        var yaml = OxceSaveAdapter.EmitNewCampaign(CampaignState.Restore(initial with { Bases = [owner] }, content,
            new SplitMix64RandomSource(0)).Capture()).ReplaceLineEndings("\n");
        var start = yaml.IndexOf("        type: SHIP\n        id: 1\n", StringComparison.Ordinal);
        var end = yaml.IndexOf("        vehicles: []\n", start, StringComparison.Ordinal) + "        vehicles: []\n".Length;
        Assert.True(start >= 0 && end > start);
        yaml = string.Concat(yaml.AsSpan(0, start), "        type: SHIP\n        id: 1\n", yaml.AsSpan(end));

        var loaded = TestFixtures.LoadLogisticsSave(yaml, content, seed: 0, name: "bare-craft.sav");
        var craft = Assert.Single(loaded.Campaign.Capture().Bases[0].Crafts).Logistics;
        Assert.Equal(("STR_READY", 0, 0, 0), (craft.Status, craft.Fuel, craft.Damage, craft.Shield));
        Assert.Equal([null, null], craft.Weapons);
        Assert.Empty(craft.Items);
        Assert.Empty(craft.Vehicles);
        Assert.Equal((1.25, 0.5), (craft.Longitude, craft.Latitude));

        var campaign = loaded.Campaign;
        var quote = Quote(campaign);
        var supply = quote.Rows.Single(r => r.RuleId == "SUPPLY");
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(supply.Id, 1)])).Events));
        var snapshot = campaign.Capture();
        var reloaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitLoadedCampaign(snapshot, loaded.Source), content, seed: 0, name: "bare-craft-rewritten.sav");
        Assert.Equivalent(snapshot, reloaded.Campaign.Capture(), strict: true);
    }

    internal static CampaignState CreateUnplaced(RuntimeContent content) => CampaignFoundationTests.Create(
        content,
        CampaignFoundationTests.Request() with { MasterId = "logistics", ActiveMods = ["logistics"] });

    internal static CampaignState Create(RuntimeContent content)
    {
        var campaign = CreateUnplaced(content);
        Assert.IsType<StartingBasePlaced>(Assert.Single(campaign.Execute(new PlaceStartingBase(0, "Alpha", 0, 0)).Events));
        return campaign;
    }

    internal static RuntimeContent LoadFixture() => TestFixtures.LoadStrategicLogistics();
}
