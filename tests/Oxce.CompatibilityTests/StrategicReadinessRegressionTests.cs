using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

public sealed class StrategicReadinessRegressionTests
{
    [Fact]
    public void ArmorVariantsSharingAStoreItemCanBeSwappedWithoutLooseStock()
    {
        var content = StrategicReadinessTestContent.Load();
        var campaign = CreateCampaign(content, Personal() with { Armor = "ARMOR" });

        Assert.IsType<CampaignPersonnelChanged>(Assert.Single(campaign.Execute(
            new EquipSoldierArmor(0, 1, "LARGE_ARMOR")).Events));
        var state = campaign.Capture().Bases[0];
        Assert.Equal("LARGE_ARMOR", Assert.Single(state.Soldiers).Personal!.Armor);
        Assert.Empty(state.Items);
    }

    [Fact]
    public void ArmorVariantsSharingAStoreItemPreserveMaximumStock()
    {
        var content = StrategicReadinessTestContent.Load();
        var campaign = CreateCampaign(content, Personal(), new Dictionary<string, int> { ["SUPPLY"] = int.MaxValue });

        Assert.IsType<CampaignPersonnelChanged>(Assert.Single(campaign.Execute(
            new EquipSoldierArmor(0, 1, "LARGE_ARMOR")).Events));

        Assert.Equal(int.MaxValue, campaign.Capture().Bases[0].Items["SUPPLY"]);
    }

    [Fact]
    public void ReadinessIgnoresUnrequestedSoldierCapacityOverflow()
    {
        var content = StrategicReadinessTestContent.Load();
        var rules = content.RuntimeRules;
        var logistics = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0) with
        { Weapons = [new("SOLDIER_OVERFLOW_WEAPON", 0), null] };
        var campaign = CreateCampaign(content, Personal(), crafts: [new("SHIP", 1) { Logistics = logistics }]);

        var readiness = Assert.Single(campaign.QueryReadiness(0).Crafts);

        Assert.Equal(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value.FuelMaximum, readiness.FuelMaximum);
    }

    [Theory]
    [InlineData("OVERFLOW_WEAPON", false)]
    [InlineData("SHIELD_OVERFLOW_WEAPON", true)]
    public void ReadinessReportsAndClampsServiceCapacityOverflow(string weaponId, bool shield)
    {
        var content = StrategicReadinessTestContent.Load();
        var rules = content.RuntimeRules;
        var logistics = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0) with
        { Weapons = shield ? [new(weaponId, 0), new(weaponId, 0)] : [new(weaponId, 0), null] };
        var campaign = CreateCampaign(content, Personal(), crafts: [new("SHIP", 1) { Logistics = logistics }]);

        var readiness = campaign.QueryReadiness(0);

        var craft = Assert.Single(readiness.Crafts);
        Assert.Equal(int.MaxValue, shield ? craft.ShieldMaximum : craft.FuelMaximum);
        Assert.Equal("Craft service capacity exceeds the supported range.", readiness.ServiceLimitation);
    }

    [Fact]
    public void PersonnelAssignmentIgnoresUnrequestedFuelCapacityOverflow()
    {
        var content = StrategicReadinessTestContent.Load();
        var rules = content.RuntimeRules;
        var logistics = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0) with
        { Weapons = [new("OVERFLOW_WEAPON", 0), null] };
        var campaign = CreateCampaign(content, Personal(), crafts: [new("SHIP", 1) { Logistics = logistics }]);

        Assert.IsType<CampaignPersonnelChanged>(Assert.Single(campaign.Execute(
            new AssignSoldierToCraft(0, 1, "SHIP", 1)).Events));
    }

    [Fact]
    public void PersonnelAssignmentBlocksRelevantCapacityOverflowAtomically()
    {
        var content = StrategicReadinessTestContent.Load();
        var rules = content.RuntimeRules;
        var logistics = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0) with
        { Weapons = [new("SOLDIER_OVERFLOW_WEAPON", 0), null] };
        var campaign = CreateCampaign(content, Personal(), crafts: [new("SHIP", 1) { Logistics = logistics }]);
        var before = campaign.Capture();

        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new AssignSoldierToCraft(0, 1, "SHIP", 1)).Events));

        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void AssignedArmorChangeBlocksRelevantCapacityOverflowAtomically()
    {
        var content = StrategicReadinessTestContent.Load();
        var rules = content.RuntimeRules;
        var logistics = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0) with
        { Weapons = [new("SOLDIER_OVERFLOW_WEAPON", 0), null] };
        var personal = Personal() with { CraftType = "SHIP", CraftId = 1 };
        var campaign = CreateCampaign(content, personal, new Dictionary<string, int> { ["SUPPLY"] = 1 },
            [new("SHIP", 1) { Logistics = logistics }]);
        var before = campaign.Capture();

        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new EquipSoldierArmor(0, 1, "LARGE_ARMOR")).Events));

        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void VehicleAdditionBlocksRelevantCapacityOverflowAtomically()
    {
        var content = StrategicReadinessTestContent.Load();
        var rules = content.RuntimeRules;
        var logistics = CraftLogistics.Purchase(rules.Crafts[rules.Crafts.GetRequired("SHIP")].Value, rules, 0, 0) with
        { Weapons = [new("SOLDIER_OVERFLOW_WEAPON", 0), null] };
        var campaign = CreateCampaign(content, Personal(), new Dictionary<string, int> { ["VEHICLE"] = 1 },
            [new("SHIP", 1) { Logistics = logistics }]);
        var before = campaign.Capture();

        Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new ChangeCraftVehicle(0, "SHIP", 1, "VEHICLE", true)).Events));

        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void ResetTransformationClearsMaximumCountersBeforeAwardingNewValues()
    {
        var content = StrategicReadinessTestContent.Load();
        var personal = Personal() with
        {
            PreviousTransformations = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["RESET_COUNTER_TRANSFORMATION"] = int.MaxValue,
                ["LEGACY"] = 4,
            },
            TransformationBonuses = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["PILOT_BONUS"] = int.MaxValue,
            },
        };
        var campaign = CreateCampaign(content, personal);

        Assert.IsType<CampaignSoldierTransformed>(Assert.Single(campaign.Execute(
            new TransformCampaignSoldier(0, 1, "RESET_COUNTER_TRANSFORMATION")).Events));
        var transformed = Assert.Single(campaign.Capture().Bases[0].Soldiers).Personal!;
        Assert.Equal(1, Assert.Single(transformed.PreviousTransformations).Value);
        Assert.Equal(1, Assert.Single(transformed.TransformationBonuses).Value);
    }

    [Fact]
    public void CloneAwardsBonusToNewSoldierWhenSourceCounterIsMaximum()
    {
        var content = StrategicReadinessTestContent.Load();
        var campaign = CreateCampaign(content, Personal() with
        {
            TransformationBonuses = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["PILOT_BONUS"] = int.MaxValue,
            },
        });

        Assert.IsType<CampaignSoldierTransformed>(Assert.Single(campaign.Execute(
            new TransformCampaignSoldier(0, 1, "CLONE_BONUS_TRANSFORMATION")).Events));
        var state = campaign.Capture().Bases[0];
        Assert.Equal(int.MaxValue, Assert.Single(state.Soldiers).Personal!.TransformationBonuses["PILOT_BONUS"]);
        Assert.Equal(1, Assert.Single(state.Transfers).Soldier!.Personal!.TransformationBonuses["PILOT_BONUS"]);
    }

    /// <summary><c>Soldier</c>'s constructor, for the clone too, whatever its source has; a soldier that is changed keeps his own.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACloneStartsWithTheOptionOfTheAi(bool option)
    {
        var content = StrategicReadinessTestContent.Load();
        var campaign = CreateCampaign(content, Personal() with { AllowAutoCombat = !option });
        campaign = CampaignState.Restore(campaign.Capture() with { Options = campaign.Options with { AutoCombatDefaultSoldier = option } }, content, new SplitMix64RandomSource(42));
        Assert.IsType<CampaignSoldierTransformed>(Assert.Single(campaign.Execute(new TransformCampaignSoldier(0, 1, "CLONE_BONUS_TRANSFORMATION")).Events));
        var state = campaign.Capture().Bases[0];
        Assert.Equal((!option, option), (Assert.Single(state.Soldiers).Personal!.AllowAutoCombat, Assert.Single(state.Transfers).Soldier!.Personal!.AllowAutoCombat));
    }

    [Fact]
    public void ItemProducingTransformationIgnoresUnusedSoldierCountersAndArmorStock()
    {
        var content = StrategicReadinessTestContent.Load();
        var personal = Personal() with
        {
            Armor = "LARGE_ARMOR",
            PreviousTransformations = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["RETIRE_TRANSFORMATION"] = int.MaxValue,
            },
            TransformationBonuses = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["PILOT_BONUS"] = int.MaxValue,
            },
        };
        var campaign = CreateCampaign(content, personal, new Dictionary<string, int> { ["SUPPLY"] = int.MaxValue });

        Assert.IsType<CampaignSoldierTransformed>(Assert.Single(campaign.Execute(
            new TransformCampaignSoldier(0, 1, "RETIRE_TRANSFORMATION")).Events));
        var state = campaign.Capture().Bases[0];
        Assert.Empty(state.Soldiers);
        Assert.Equal(int.MaxValue, state.Items["SUPPLY"]);
        var transfer = Assert.Single(state.Transfers);
        Assert.Equal(CampaignTransferKind.Item, transfer.Kind);
        Assert.Equal("SUPPLY", transfer.RuleId);
    }

    [Fact]
    public void ASoldierWithADeathRecordIsTransformedAsADeadOneAndComesBackAfterAFullDayOfTransfer()
    {
        // Soldier::isEligibleForTransformation and Soldier::transform: a death record needs allowsDeadSoldiers (and a recovered corpse when the rule asks),
        // and the transformation clears it and the corpse, transferring the soldier for 24 hours when the rule has no transfer time.
        var content = StrategicReadinessTestContent.Load(["strategic-bases.rul"], extraRules: """
            soldierTransformation:
              - name: RESURRECT_TRANSFORMATION
                allowsDeadSoldiers: true
                needsCorpseRecovered: false
                allowedSoldierTypes: [RECRUIT]
              - name: RESURRECT_CORPSE_TRANSFORMATION
                allowsDeadSoldiers: true
                allowedSoldierTypes: [RECRUIT]
            """);
        var death = new SoldierDeathState(1, 2, 3, 4, 5, 6, 2001, null);
        Assert.IsType<CampaignActionBlocked>(Assert.Single(CreateCampaign(content, Personal() with { Death = death }).Execute(
            new TransformCampaignSoldier(0, 1, "IMMEDIATE_TYPE_TRANSFORMATION")).Events));
        Assert.IsType<CampaignActionBlocked>(Assert.Single(CreateCampaign(content, Personal() with { Death = death }).Execute(
            new TransformCampaignSoldier(0, 1, "RESURRECT_CORPSE_TRANSFORMATION")).Events));
        // Alive, the same soldier is not eligible for a transformation that asks for a dead one.
        Assert.IsType<CampaignActionBlocked>(Assert.Single(CreateCampaign(content, Personal()).Execute(
            new TransformCampaignSoldier(0, 1, "RESURRECT_TRANSFORMATION")).Events));

        foreach (var rule in new[] { "RESURRECT_TRANSFORMATION", "RESURRECT_CORPSE_TRANSFORMATION" })
        {
            var campaign = CreateCampaign(content, Personal() with { Death = death, CorpseRecovered = true });
            Assert.Equal(24, Assert.IsType<CampaignSoldierTransformed>(Assert.Single(campaign.Execute(new TransformCampaignSoldier(0, 1, rule)).Events)).TransferHours);
            var state = campaign.Capture().Bases[0];
            Assert.Empty(state.Soldiers);
            var personal = Assert.Single(state.Transfers).Soldier!.Personal!;
            Assert.Equal((null, false), (personal.Death, personal.CorpseRecovered));
        }
    }

    [Fact]
    public void ADeadSoldierIsTransformedByTheCloneTheTransferTimeTheTrainingAndTheItemRulesAsTheReferenceDoes()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-bases.rul"], extraRules: """
            soldierTransformation:
              - {name: DEAD_CLONE, allowsDeadSoldiers: true, needsCorpseRecovered: false, createsClone: true, allowedSoldierTypes: [RECRUIT]}
              - {name: DEAD_HOURS, allowsDeadSoldiers: true, needsCorpseRecovered: false, transferTime: 5, allowedSoldierTypes: [RECRUIT]}
              - {name: DEAD_ITEM, allowsDeadSoldiers: true, needsCorpseRecovered: false, producedItem: SUPPLY, allowedSoldierTypes: [RECRUIT]}
            """);
        var death = new SoldierDeathState(1, 2, 3, 4, 5, 6, 2001, null);
        // Soldier::transform runs on the clone, which has no death: the dead source keeps its record and stays on the base, and the clone is the transfer.
        var cloned = CreateCampaign(content, Personal() with { Death = death });
        Assert.IsType<CampaignSoldierTransformed>(Assert.Single(cloned.Execute(new TransformCampaignSoldier(0, 1, "DEAD_CLONE")).Events));
        var clonedBase = cloned.Capture().Bases[0];
        Assert.Equal(death, Assert.Single(clonedBase.Soldiers).Personal!.Death);
        Assert.Null(Assert.Single(clonedBase.Transfers).Soldier!.Personal!.Death);
        // The rule's transfer time counts for a dead soldier, and a dead soldier in training returns to it when healed.
        var timed = CreateCampaign(content, Personal() with { Death = death, Training = true });
        Assert.Equal(5, Assert.IsType<CampaignSoldierTransformed>(Assert.Single(timed.Execute(new TransformCampaignSoldier(0, 1, "DEAD_HOURS")).Events)).TransferHours);
        var transfer = Assert.Single(timed.Capture().Bases[0].Transfers);
        Assert.Equal((5, false, true), (transfer.Hours, transfer.Soldier!.Personal!.Training, transfer.Soldier.Personal.ReturnToTrainingWhenHealed));
        // retire(): the soldier with a death record is looked for in the memorial only, so it stays on the base while the item is transferred.
        var retired = CreateCampaign(content, Personal() with { Death = death });
        Assert.IsType<CampaignSoldierTransformed>(Assert.Single(retired.Execute(new TransformCampaignSoldier(0, 1, "DEAD_ITEM")).Events));
        var retiredBase = retired.Capture().Bases[0];
        Assert.Equal(death, Assert.Single(retiredBase.Soldiers).Personal!.Death);
        Assert.Equal((CampaignTransferKind.Item, "SUPPLY"), (Assert.Single(retiredBase.Transfers).Kind, retiredBase.Transfers[0].RuleId));
    }

    [Fact]
    public void ACloneOrAResurrectionNeedsAFreeLivingSpaceAndAMemorialSoldierIsRefusedByName()
    {
        // SoldierTransformationState::initTransformationData disables a clone, and a resurrection under allowsDeadSoldiers, when the quarters are full.
        var content = StrategicReadinessTestContent.Load(["strategic-bases.rul"], extraRules: """
            soldierTransformation:
              - {name: DEAD_RESET, allowsDeadSoldiers: true, allowsLiveSoldiers: true, needsCorpseRecovered: false, reset: true, allowedSoldierTypes: [RECRUIT]}
            """);
        var death = new SoldierDeathState(1, 2, 3, 4, 5, 6, 2001, null);
        CampaignState Crowded(SoldierPersonalState personal)
        {
            var snapshot = CreateCampaign(content, personal).Capture();
            return CampaignState.Restore(snapshot with { Bases = [snapshot.Bases[0] with { Scientists = 1000 }] }, content, new SplitMix64RandomSource(42));
        }
        string Reason(CampaignState campaign, string rule) => Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new TransformCampaignSoldier(0, 1, rule)).Events)).Reason;
        Assert.Equal("STR_NOT_ENOUGH_LIVING_SPACE", Reason(Crowded(Personal()), "CLONE_RESET_TRANSFORMATION"));
        Assert.Equal("STR_NOT_ENOUGH_LIVING_SPACE", Reason(Crowded(Personal() with { Death = death }), "DEAD_RESET"));
        // A live soldier transformed in place needs no space, and the roomy base lets the clone through.
        Assert.IsType<CampaignSoldierTransformed>(Assert.Single(Crowded(Personal()).Execute(new TransformCampaignSoldier(0, 1, "DEAD_RESET")).Events));
        Assert.IsType<CampaignSoldierTransformed>(Assert.Single(CreateCampaign(content, Personal()).Execute(new TransformCampaignSoldier(0, 1, "CLONE_RESET_TRANSFORMATION")).Events));
        // A soldier of the memorial (the base's list no longer holds it) is a named refusal until the memorial is ported.
        var killed = CreateCampaign(content, Personal() with
        { Death = death, PersonalEquipmentLayout = [new SoldierLayoutItem("SUPPLY", "STR_RIGHT_HAND", 0, 0, ["", "", "", ""], -1, false)] });
        Assert.True(killed.KillSoldierInBattle(1, new Oxce.Gameplay.Battles.BattleUnitKillSnapshot()));
        // Soldier::die clears the record of an earlier death and the personal layout of the soldier the memorial keeps.
        var remembered = killed.Capture().DeadSoldiers.Single().Soldier.Personal!;
        Assert.Equal((null, 0), (remembered.Death, remembered.PersonalEquipmentLayout.Count));
        Assert.Equal("A memorial soldier cannot be transformed yet.", Reason(killed, "DEAD_RESET"));
    }

    [Fact]
    public void ARecruitedSoldierTakesTheNestedFieldsOfItsTemplateAsSoldierLoadReadsThem()
    {
        var content = StrategicReadinessTestContent.Load(["strategic-bases.rul"], extraRules: """
            extended:
              tags:
                GeoscapeSoldier: {OWN: int}
            soldiers:
              - type: RECRUIT
                spawnedSoldier: {tags: {OWN: 3}, diary: {monthsService: 2}, dailyDogfightExperienceCache: {bravery: 2}, death: {time: {year: 2010}}}
            """);
        var campaign = CreateCampaign(content, Personal());
        var baseId = campaign.Capture().Bases[0].Id;
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(new PrepareLogisticsQuote(baseId, LogisticsOperation.Purchase)).Events)).Quote;
        var row = quote.Rows.Single(static candidate => candidate.RuleId == "RECRUIT");
        Assert.Null(row.UnavailableReason);
        Assert.IsType<LogisticsOrderCompleted>(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new LogisticsSelection(row.Id, 1)])).Events[0]);
        var personal = Assert.Single(campaign.Capture().Bases[0].Transfers).Soldier!.Personal!;
        var tag = Assert.Single(personal.ScriptValues);
        Assert.Equal((("OWN", 3), 2, 2, 2010), ((tag.TagName, tag.Value), personal.Diary.Counter("monthsService"), personal.DailyDogfightExperience.Bravery, personal.Death!.Year));
    }

    [Fact]
    public void TypeChangingTransformationNormalizesNationalityForDestinationPools()
    {
        var content = StrategicReadinessTestContent.Load();
        var campaign = CreateCampaign(content, Personal() with { Nationality = 7 });

        Assert.IsType<CampaignSoldierTransformed>(Assert.Single(campaign.Execute(
            new TransformCampaignSoldier(0, 1, "IMMEDIATE_TYPE_TRANSFORMATION")).Events));

        Assert.Equal(0, Assert.Single(campaign.Capture().Bases[0].Soldiers).Personal!.Nationality);
    }

    [Fact]
    public void ImmediateTransformationDoesNotConsumeATransferIdentity()
    {
        var content = StrategicReadinessTestContent.Load();
        var initial = CreateCampaign(content, Personal()).Capture();
        var nextIds = new Dictionary<string, int>(initial.NextIds, StringComparer.Ordinal)
        {
            ["oxcePortTransfer"] = int.MaxValue,
        };
        var campaign = CampaignState.Restore(initial with { NextIds = nextIds }, content, new SplitMix64RandomSource(42));

        Assert.IsType<CampaignSoldierTransformed>(Assert.Single(campaign.Execute(
            new TransformCampaignSoldier(0, 1, "IMMEDIATE_TYPE_TRANSFORMATION")).Events));

        var state = campaign.Capture();
        Assert.Empty(state.Bases[0].Transfers);
        Assert.Equal(int.MaxValue, state.NextIds["oxcePortTransfer"]);
    }

    [Fact]
    public void BaseManagementMarksOrdinaryAccessLiftsUnavailable()
    {
        var campaign = CreateCampaign(StrategicReadinessTestContent.Load(), Personal());

        var facilities = campaign.QueryBaseManagement(0).Facilities;

        Assert.NotNull(facilities.Single(facility => facility.RuleId == "LIFT").UnavailableReason);
        Assert.Null(facilities.Single(facility => facility.RuleId == "UPGRADE_LIFT").UnavailableReason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BaseCreationBlocksExhaustedIdentityRangeAtomically(bool maximumExistingId)
    {
        var content = StrategicReadinessTestContent.Load();
        var initial = CreateCampaign(content, Personal()).Capture();
        var nextIds = new Dictionary<string, int>(initial.NextIds, StringComparer.Ordinal);
        if (!maximumExistingId) nextIds["oxcePortBase"] = int.MaxValue;
        var campaign = CampaignState.Restore(initial with
        {
            NextIds = nextIds,
            Bases = maximumExistingId ? [initial.Bases[0] with { Id = int.MaxValue }] : initial.Bases,
        }, content, new SplitMix64RandomSource(42));
        var site = campaign.QueryBaseSites(false).First(candidate => !candidate.FakeUnderwater);
        var before = campaign.Capture();

        var blocked = Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new CreateCampaignBase("Beta", site.Longitude, site.Latitude, "LIFT", 2, 2)).Events));

        Assert.Equal("Base identity range is exhausted.", blocked.Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    [Fact]
    public void BaseCreationBlocksAccountingOverflowAtomically()
    {
        var content = StrategicReadinessTestContent.Load();
        var initial = CreateCampaign(content, Personal()).Capture();
        var campaign = CampaignState.Restore(initial with { Expenditures = [long.MaxValue] }, content,
            new SplitMix64RandomSource(42));
        var site = campaign.QueryBaseSites(false).First(candidate => !candidate.FakeUnderwater);
        var before = campaign.Capture();

        var blocked = Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(
            new CreateCampaignBase("Beta", site.Longitude, site.Latitude, "LIFT", 2, 2)).Events));

        Assert.Equal("Base accounting exceeds the supported range.", blocked.Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    private static CampaignState CreateCampaign(RuntimeContent content, SoldierPersonalState personal,
        IReadOnlyDictionary<string, int>? items = null, IReadOnlyList<CraftSnapshot>? crafts = null)
    {
        var initial = TestFixtures.CreateLogisticsCampaign(content, "Readiness regressions").Capture();
        return CampaignState.Restore(initial with
        {
            Funds = [10_000],
            Bases = [initial.Bases[0] with
            {
                Name = "Alpha",
                Soldiers = [new("RECRUIT", 1) { Personal = personal }],
                Crafts = crafts ?? [],
                Items = items ?? new Dictionary<string, int>(),
            }],
        }, content, new SplitMix64RandomSource(42));
    }

    private static SoldierPersonalState Personal()
    {
        var stats = new Dictionary<string, short>(StringComparer.Ordinal)
        {
            ["tu"] = 50,
            ["stamina"] = 60,
            ["health"] = 30,
            ["mana"] = 20,
        };
        return new("Regression", "", 0, 0, 0, 0, "ARMOR", stats, stats);
    }
}
