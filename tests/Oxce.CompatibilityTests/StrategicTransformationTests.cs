using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S17: what <c>SoldierTransformationState::btnStartClick</c>, <c>Soldier::transform</c> and <c>SavedGame::spawnEvent</c> do beside the
/// soldier himself: the event, the armor of a clone and the equipment in the craft; and what blocks the command before its first change.
/// </summary>
public sealed class StrategicTransformationTests
{
    private const string Event = "events: {EVENT_RANDOM: 1}";
    private const string Rules = $$$"""
        items:
          - {type: BULKY, ignoreInCraftEquip: false}
          - {type: TINY, size: 0.1, ignoreInCraftEquip: false}
          - {type: RARE, size: 0.1, ignoreInCraftEquip: false}
        invs:
          - {id: STR_RIGHT_HAND, type: 1}
          - {id: STR_LEFT_HAND, type: 1}
          - {id: STR_BELT, type: 0, slots: [[0, 0]]}
        armors:
          - {type: PILOT_SUIT, isPilotArmor: true, stats: {tu: 7, psiSkill: 3}, corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
          - {type: HEAVY_SUIT, stats: {tu: 7, psiSkill: 3}, corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
        soldierBonuses:
          - {name: WEAKER, stats: {stamina: -500, health: -500, psiSkill: 4}}
        soldiers:
          - {type: HEAVY, armor: LARGE_ARMOR, soldierNames: [SoldierName/test.nam], minStats: {tu: 50}, maxStats: {tu: 50}}
          - {type: INVERTED, armor: ARMOR, soldierNames: [SoldierName/test.nam], minStats: {tu: 50}, maxStats: {tu: 40}}
        soldierTransformation:
          - {name: CHANGE, allowsLiveSoldiers: true, allowedSoldierTypes: [RECRUIT], {{{Event}}}}
          - {name: TO_CLONE, allowsLiveSoldiers: true, createsClone: true, allowedSoldierTypes: [RECRUIT], {{{Event}}}}
          - {name: TO_ITEM, allowsLiveSoldiers: true, producedItem: BULKY, allowedSoldierTypes: [RECRUIT], {{{Event}}}}
          - {name: NO_EVENT, allowsLiveSoldiers: true, allowedSoldierTypes: [RECRUIT], events: {UNDEFINED_EVENT: 1}}
          - {name: BAD_EVENT, allowsLiveSoldiers: true, allowedSoldierTypes: [RECRUIT], cost: 5, events: {EVENT_INVALID: 1}}
          - {name: LATE_EVENT, allowsLiveSoldiers: true, producedItem: BULKY, allowedSoldierTypes: [RECRUIT], events: {EVENT_OVERFLOW: 1}}
          - {name: SOME_EVENT, allowsLiveSoldiers: true, allowedSoldierTypes: [RECRUIT], events: {EVENT_INVALID: 1, EVENT_REPEAT: 1}}
          - {name: KEEP, allowsLiveSoldiers: true, keepSoldierArmor: true, producedSoldierArmor: VEHICLE_ARMOR, allowedSoldierTypes: [RECRUIT]}
          - {name: KEEP_CLONE, allowsLiveSoldiers: true, createsClone: true, keepSoldierArmor: true, producedSoldierArmor: VEHICLE_ARMOR, allowedSoldierTypes: [RECRUIT]}
          - {name: KEEP_HEAVY_CLONE, allowsLiveSoldiers: true, createsClone: true, keepSoldierArmor: true, producedSoldierType: HEAVY, allowedSoldierTypes: [RECRUIT]}
          - {name: LACKING, allowsLiveSoldiers: true, allowedSoldierTypes: [RECRUIT], requiredItems: {UNDEFINED_ITEM: 3, TINY: -2, RARE: -2}}
          - {name: EARLY, allowsLiveSoldiers: true, transferTime: -1, allowedSoldierTypes: [RECRUIT]}
          - {name: NO_ITEM, allowsLiveSoldiers: true, producedItem: UNDEFINED, allowedSoldierTypes: [RECRUIT], {{{Event}}}}
          - {name: NO_TYPE, allowsLiveSoldiers: true, producedSoldierType: UNDEFINED, allowedSoldierTypes: [RECRUIT]}
          - {name: NO_ARMOR, allowsLiveSoldiers: true, producedSoldierArmor: UNDEFINED, allowedSoldierTypes: [RECRUIT]}
          - {name: UNREAD_NAMES, allowsLiveSoldiers: true, producedItem: BULKY, producedSoldierType: UNDEFINED, producedSoldierArmor: UNDEFINED, allowedSoldierTypes: [RECRUIT]}
          - {name: NULL_NAMES, allowsLiveSoldiers: true, producedItem: STR_NULL, producedSoldierType: STR_NULL, producedSoldierArmor: STR_NULL, soldierBonusType: STR_NULL, allowedSoldierTypes: [RECRUIT]}
          - {name: TO_INVERTED, allowsLiveSoldiers: true, createsClone: true, producedSoldierType: INVERTED, allowedSoldierTypes: [RECRUIT], {{{Event}}}}
          - {name: REROLL_INVERTED, allowsLiveSoldiers: true, rerollStats: {tu: 1}, producedSoldierType: INVERTED, allowedSoldierTypes: [RECRUIT]}
          - {name: REPLACED, allowsLiveSoldiers: true, producedSoldierArmor: HEAVY_SUIT, allowedSoldierTypes: [RECRUIT], requiredItems: {SUPPLY: 1}}
          - {name: RETURNED, allowsLiveSoldiers: true, producedSoldierArmor: HEAVY_SUIT, allowedSoldierTypes: [RECRUIT], {{{Event}}}}
          - {name: RICHER, allowsLiveSoldiers: true, cost: -5, allowedSoldierTypes: [RECRUIT], {{{Event}}}}
          - {name: WRAPPED, allowsLiveSoldiers: true, percentOverallStatChange: {tu: 30000}, allowedSoldierTypes: [RECRUIT]}
          - {name: STAMINA_0, allowsLiveSoldiers: true, includeBonusesForMinStats: true, requiredMinStats: {stamina: 0, health: 1}, allowedSoldierTypes: [RECRUIT]}
          - {name: HEALTH_2, allowsLiveSoldiers: true, includeBonusesForMinStats: true, requiredMinStats: {health: 2}, allowedSoldierTypes: [RECRUIT]}
          - {name: PSI_1, allowsLiveSoldiers: true, includeBonusesForMinStats: true, requiredMinStats: {psiSkill: 1}, allowedSoldierTypes: [RECRUIT]}
          - {name: PSI_AT_MOST_0, allowsLiveSoldiers: true, includeBonusesForMaxStats: true, requiredMaxStats: {psiSkill: -1}, allowedSoldierTypes: [RECRUIT]}
          - {name: FAST, allowsLiveSoldiers: true, includeBonusesForMinStats: true, requiredMinStats: {tu: 57}, allowedSoldierTypes: [RECRUIT]}

        """;

    private const string Stats = "Soldier stats are outside transformation requirements.";
    private const string Place = "the transformation of a soldier";

    private static RuntimeContent Content() => StrategicReadinessTestContent.Load(["strategic-bases.rul", "strategic-events.rul"], extraRules: Rules);

    private static SoldierPersonalState Personal()
    {
        var stats = new Dictionary<string, short>(StringComparer.Ordinal) { ["tu"] = 50, ["stamina"] = 60, ["health"] = 30, ["mana"] = 20 };
        return new("The Living", "", 0, 1, 2, 3, "ARMOR", stats, stats);
    }

    /// <summary>RECRUIT 1 on SHIP 1, which holds the given items. Two more crafts are at the base: SHIP 2 and INTERCEPTOR 1.</summary>
    private static CampaignState Campaign(RuntimeContent content, SoldierPersonalState? personal = null, Dictionary<string, int>? stores = null,
        Dictionary<string, int>? aboard = null, bool alternate = false, string? airborne = null, ulong seed = 42)
    {
        var initial = TestFixtures.CreateLogisticsCampaign(content, "Transformation").Capture();
        CraftSnapshot Craft(string type, int id)
        {
            var logistics = CraftLogistics.Purchase(content.RuntimeRules.Crafts.GetRequiredValue(type), content.RuntimeRules, 0, 0);
            return new(type, id)
            {
                Logistics = logistics with
                {
                    Status = airborne == type + id ? "STR_OUT" : "STR_READY",
                    Items = type == "SHIP" && id == 1 && aboard is not null ? aboard : logistics.Items,
                },
            };
        }
        return CampaignState.Restore(initial with
        {
            RandomState = seed,
            MonthsPassed = 0,
            Funds = [10_000],
            Options = initial.Options with { AlternateCraftEquipmentManagement = alternate },
            Bases = [initial.Bases[0] with
            {
                Name = "Alpha",
                Crafts = [Craft("INTERCEPTOR", 1), Craft("SHIP", 1), Craft("SHIP", 2)],
                Soldiers = [new("RECRUIT", 1) { Personal = (personal ?? Personal()) with { CraftType = "SHIP", CraftId = 1 } }],
                Items = stores ?? [],
            }],
        }, content, new SplitMix64RandomSource(seed));
    }

    private static CampaignSnapshot Transformed(CampaignState campaign, string rule)
    {
        Assert.IsType<CampaignSoldierTransformed>(campaign.Execute(new TransformCampaignSoldier(0, 1, rule)).Events[0]);
        return campaign.Capture();
    }

    /// <summary>Nothing has changed or been drawn, and the campaign goes on.</summary>
    private static string Refusal(CampaignState campaign, ICampaignCommand command)
    {
        var before = campaign.Capture();
        var reason = Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(command).Events)).Reason;
        AssertSameState(before, campaign.Capture());
        Assert.Null(campaign.QueryFault());
        return reason;
    }

    private static string Refusal(CampaignState campaign, string rule) => Refusal(campaign, new TransformCampaignSoldier(0, 1, rule));

    [Theory]
    [InlineData("CHANGE")]
    [InlineData("TO_CLONE")]
    [InlineData("TO_ITEM")]
    public void TheEventOfATransformationIsScheduled(string rule)
    {
        var content = Content();
        var campaign = Campaign(content);
        var result = campaign.Execute(new TransformCampaignSoldier(0, 1, rule));
        Assert.Equal("EVENT_RANDOM", Assert.Single(result.Events.OfType<CampaignTransformationEventSelected>()).RuleId);
        var state = campaign.Capture();
        // SavedGame::spawnEvent draws the countdown after the event is chosen, and before anything of the soldier.
        var random = new SplitMix64RandomSource(42);
        random.NextInclusive(1, 1);
        var countdown = Math.Max(60, (31 + random.NextInclusive(0, 90)) / 30 * 30);
        Assert.Equal(("EVENT_RANDOM", countdown, 1), (Assert.Single(state.World.Events).RuleId, state.World.Events[0].SpawnCountdown, state.World.GeneratedEvents["EVENT_RANDOM"]));
        // It waits in the save, counts down and is gone once it has opened.
        campaign = Reload(content, campaign, 42, "transformation-event.sav");
        AdvanceUnblocked(campaign, 360);
        Assert.Equal(countdown - 30, Assert.Single(campaign.Capture().World.Events).SpawnCountdown);
        while (campaign.Capture().World.Events.Count != 0) Assert.Empty(campaign.Execute(new AdvanceCampaignTime(360)).Events.OfType<CampaignActionBlocked>());
        Assert.Single(campaign.GetQuery<ICampaignEventWindowQuery>()!.QueryEventWindows());
    }

    [Fact]
    public void AnEventThatNoRuleDefinesIsNone()
    {
        var campaign = Campaign(Content());
        Assert.Single(campaign.Execute(new TransformCampaignSoldier(0, 1, "NO_EVENT")).Events);
        Assert.Empty(campaign.Capture().World.Events);
        Assert.Empty(campaign.Capture().World.GeneratedEvents);
    }

    [Fact]
    public void AnEventThatCannotBeScheduledBlocksTheCommandBeforeAnyChange()
    {
        const string timer = "Strategic event timer exceeds the supported range.";
        const string capacity = "Strategic event population or generation count exceeds the supported range.";
        var content = Content();
        Assert.Equal(timer, Refusal(Campaign(content), "BAD_EVENT"));
        Assert.Equal(timer, Refusal(Campaign(content), "LATE_EVENT"));

        CampaignState With(Func<CampaignSnapshot, CampaignSnapshot> change) => CampaignState.Restore(change(Campaign(content).Capture()), content, new SplitMix64RandomSource(42));
        CampaignState Generated(Dictionary<string, int> generated) => With(snapshot => snapshot with { World = snapshot.World with { GeneratedEvents = generated } });
        Assert.Equal(capacity, Refusal(Generated(new() { ["EVENT_RANDOM"] = int.MaxValue }), "CHANGE"));
        Assert.Equal(int.MaxValue, Transformed(Generated(new() { ["EVENT_RANDOM"] = int.MaxValue - 1 }), "CHANGE").World.GeneratedEvents["EVENT_RANDOM"]);
        // As many as a save can hold: a new name past it, and an event past it.
        var names = Enumerable.Range(0, 99_999).ToDictionary(static index => $"OLD_{index}", static _ => 1);
        Assert.Equal(100_000, Transformed(Generated(names), "CHANGE").World.GeneratedEvents.Count);
        names.Add("OLD", 1);
        Assert.Equal(capacity, Refusal(Generated(names), "CHANGE"));
        names.Remove("OLD");
        names["EVENT_RANDOM"] = 1;
        Assert.Equal(2, Transformed(Generated(names), "CHANGE").World.GeneratedEvents["EVENT_RANDOM"]);
        CampaignState Waiting(int count) => With(snapshot => snapshot with { World = snapshot.World with { Events = [.. Enumerable.Repeat(new GeoscapeEventSnapshot("EVENT_RANDOM", 90), count)] } });
        Assert.Equal(capacity, Refusal(Waiting(100_000), "CHANGE"));
        Assert.Equal(100_000, Transformed(Waiting(99_999), "CHANGE").World.Events.Count);
    }

    [Fact]
    public void OnlyTheEventThatIsDrawnBlocksTheCommand()
    {
        var content = Content();
        var blocked = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var campaign = Campaign(content, seed: seed);
            if (new SplitMix64RandomSource(seed).NextInclusive(1, 2) == 1)
            {
                blocked++;
                Assert.Equal("Strategic event timer exceeds the supported range.", Refusal(campaign, "SOME_EVENT"));
            }
            else Assert.Equal("EVENT_REPEAT", Assert.Single(Transformed(campaign, "SOME_EVENT").World.Events).RuleId);
        }
        Assert.InRange(blocked, 1, 11);
    }

    [Theory]
    [InlineData("KEEP_CLONE", "ARMOR")]
    [InlineData("KEEP_HEAVY_CLONE", "LARGE_ARMOR")]
    public void ACloneThatKeepsItsArmorHasTheDefaultOneOfItsType(string rule, string armor)
    {
        // Soldier::transform leaves the armor of the clone alone, which is the one it was made with.
        var source = rule == "KEEP_CLONE" ? "LARGE_ARMOR" : "ARMOR";
        var owner = Transformed(Campaign(Content(), Personal() with { Armor = source }), rule).Bases[0];
        Assert.Equal(armor, Assert.Single(owner.Transfers).Soldier!.Personal!.Armor);
        Assert.Equal(source, Assert.Single(owner.Soldiers).Personal!.Armor);
        Assert.Empty(owner.Items);
    }

    [Fact]
    public void ASoldierWhoKeepsHisArmorHasHisOwn()
    {
        var owner = Transformed(Campaign(Content(), Personal() with { Armor = "LARGE_ARMOR" }), "KEEP").Bases[0];
        Assert.Equal("LARGE_ARMOR", Assert.Single(owner.Soldiers).Personal!.Armor);
        Assert.Empty(owner.Items);
    }

    /// <summary>He wears two BULKY with TINY in each, and a fixed item whose ammunition is not fixed.</summary>
    private static SoldierPersonalState Equipped() => Personal() with
    {
        EquipmentLayout =
        [
            new("BULKY", "STR_RIGHT_HAND", 0, 0, ["TINY", "", "", ""], -1, false),
            new("RARE", "STR_BELT", 0, 0, ["", "TINY", "", ""], -1, true),
            new("BULKY", "STR_LEFT_HAND", 0, 0, ["", "", "", ""], -1, false),
        ],
    };

    private static string Flat(IReadOnlyDictionary<string, int> items) =>
        string.Join(',', items.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => pair.Key + '=' + pair.Value));

    private static (string Stores, string First, string Second) Held(CampaignState campaign)
    {
        var owner = campaign.Capture().Bases[0];
        return (Flat(owner.Items), Flat(owner.Crafts[1].Logistics!.Items), Flat(owner.Crafts[2].Logistics!.Items));
    }

    [Theory]
    // The craft has one BULKY for the two that he wears. The fixed item stays, and its ammunition does not.
    [InlineData("KEEP", true, "BULKY=2,TINY=2", "RARE=1,TINY=1")]
    [InlineData("KEEP_CLONE", true, "BULKY=2,TINY=2", "RARE=1,TINY=1")]
    [InlineData("KEEP", false, "BULKY=1", "BULKY=1,RARE=1,TINY=3")]
    // retire() does not call Soldier::transform.
    [InlineData("TO_ITEM", true, "BULKY=1", "BULKY=1,RARE=1,TINY=3")]
    public void TheEquipmentOfATransformedSoldierLeavesHisCraftUnderTheAlternateManagement(string rule, bool alternate, string stores, string craft)
    {
        var content = Content();
        var campaign = Campaign(content, Equipped(), new() { ["BULKY"] = 1 }, new() { ["BULKY"] = 1, ["RARE"] = 1, ["TINY"] = 3 }, alternate);
        var owner = Transformed(campaign, rule).Bases[0];
        Assert.Equal((stores, craft), (Flat(owner.Items), Flat(owner.Crafts[1].Logistics!.Items)));
        Assert.All(owner.Soldiers, static soldier => Assert.Equal(("", 0, 3), (soldier.Personal!.CraftType, soldier.Personal.CraftId, soldier.Personal.EquipmentLayout.Count)));
        Reload(content, campaign, 42, "transformation-equipment.sav");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheEquipmentOfASoldierGoesWithHimFromCraftToCraft(bool alternate)
    {
        var content = Content();
        CampaignState Create(int months = 0) => CampaignState.Restore(
            Campaign(content, Equipped(), new() { ["BULKY"] = 1 }, new() { ["BULKY"] = 1, ["RARE"] = 1, ["TINY"] = 3 }, alternate).Capture() with { MonthsPassed = months }, content, new SplitMix64RandomSource(42));
        void Assign(CampaignState campaign, string type, int id) =>
            Assert.IsType<CampaignPersonnelChanged>(Assert.Single(campaign.Execute(new AssignSoldierToCraft(0, 1, type, id)).Events));
        var campaign = Create();
        var before = Held(campaign);
        // The craft that he is on already moves nothing.
        Assign(campaign, "SHIP", 1);
        Assert.Equal(before, Held(campaign));
        Assign(campaign, "SHIP", 2);
        Assert.Equal(alternate ? ("", "RARE=1,TINY=1", "BULKY=2,TINY=2") : before, Held(campaign));
        Assign(campaign, "", 0);
        Assert.Equal(alternate ? ("BULKY=2,TINY=2", "RARE=1,TINY=1", "") : before, Held(campaign));
        Assign(campaign, "SHIP", 1);
        Assert.Equal(alternate ? ("", "BULKY=2,RARE=1,TINY=3", "") : before, Held(campaign));
        Reload(content, campaign, 42, "assigned-equipment.sav");
        // getMonthsPassed() == -1: nothing moves before the first month.
        campaign = Create(-1);
        Assign(campaign, "SHIP", 2);
        Assert.Equal(before, Held(campaign));
    }

    [Fact]
    public void AnItemThatTheStoresCannotTakeBlocksBothCommandsBeforeAnyChange()
    {
        var content = Content();
        foreach (var (command, place) in new (ICampaignCommand, string)[]
        {
            (new TransformCampaignSoldier(0, 1, "TO_CLONE"), Place), (new TransformCampaignSoldier(0, 1, "CHANGE"), Place),
            (new AssignSoldierToCraft(0, 1), "the move of a soldier's equipment"), (new AssignSoldierToCraft(0, 1, "SHIP", 2), "the move of a soldier's equipment"),
        })
        {
            CampaignState Create(int tiny) => Campaign(content, Equipped(), new() { ["TINY"] = tiny }, new() { ["BULKY"] = 1, ["TINY"] = 3 }, alternate: true);
            Assert.Equal(OutOfRange(place), Refusal(Create(int.MaxValue - 1), command));
            Assert.Empty(Create(int.MaxValue - 2).Execute(command).Events.OfType<CampaignActionBlocked>());
        }
        // The armor that he wore, where the rule takes one of them first and where it does not.
        CampaignState Full() => Campaign(content, stores: new() { ["SUPPLY"] = int.MaxValue });
        Assert.Equal(OutOfRange(Place), Refusal(Full(), "RETURNED"));
        Assert.Equal(int.MaxValue, Transformed(Full(), "REPLACED").Bases[0].Items["SUPPLY"]);
        // And the funds.
        var rich = Campaign(content).Capture() with { Funds = [long.MaxValue] };
        Assert.Equal(OutOfRange(Place), Refusal(CampaignState.Restore(rich, content, new SplitMix64RandomSource(42)), "RICHER"));
    }

    [Theory]
    // Crafts are numbered by their type.
    [InlineData("SHIP1", true)]
    [InlineData("INTERCEPTOR1", false)]
    [InlineData("SHIP2", false)]
    public void OnlyTheCrewOfTheCraftThatIsOutStaysAsItIs(string airborne, bool refused)
    {
        var content = Content();
        if (refused)
        {
            Assert.Equal("The soldier's craft is out.", Refusal(Campaign(content, airborne: airborne), "KEEP"));
            Assert.Equal("The soldier's craft is out.", Refusal(Campaign(content, airborne: airborne), new AssignSoldierToCraft(0, 1)));
            Assert.Equal("The soldier's craft is out.", Refusal(Campaign(content, airborne: airborne), new AssignSoldierToCraft(0, 1, "SHIP", 2)));
            return;
        }
        Assert.Equal("", Assert.Single(Transformed(Campaign(content, airborne: airborne), "KEEP").Bases[0].Soldiers).Personal!.CraftType);
        Assert.IsType<CampaignPersonnelChanged>(Assert.Single(Campaign(content, airborne: airborne).Execute(new AssignSoldierToCraft(0, 1)).Events));
        if (airborne == "SHIP2") Assert.Equal("The craft is out.", Refusal(Campaign(content, airborne: airborne), new AssignSoldierToCraft(0, 1, "SHIP", 2)));
    }

    [Fact]
    public void AnItemThatNoRuleDefinesIsNotNeededAndANegativeNumberAddsToTheStock()
    {
        // ItemContainer::removeItem changes an entry that is there, and adds none.
        var owner = Transformed(Campaign(Content(), stores: new() { ["TINY"] = 1 }), "LACKING").Bases[0];
        Assert.Equal("TINY=3", Flat(owner.Items));
    }

    [Fact]
    public void ANegativeTransferTimeIsNone()
    {
        var campaign = Campaign(Content());
        Assert.Equal(0, Assert.IsType<CampaignSoldierTransformed>(Assert.Single(campaign.Execute(new TransformCampaignSoldier(0, 1, "EARLY")).Events)).TransferHours);
        Assert.Empty(campaign.Capture().Bases[0].Transfers);
        Assert.Single(campaign.Capture().Bases[0].Soldiers);
    }

    [Fact]
    public void WhatARuleMakesThatIsNotDefinedBlocksTheCommandBeforeAnyChange()
    {
        var content = Content();
        foreach (var rule in new[] { "NO_ITEM", "NO_TYPE", "NO_ARMOR" })
            Assert.Equal("What the transformation makes does not exist.", Refusal(Campaign(content), rule));
        // retire() reads the item alone.
        Assert.Equal("BULKY", Assert.Single(Transformed(Campaign(content), "UNREAD_NAMES").Bases[0].Transfers).RuleId);
        // Mod::isEmptyRuleName.
        var soldier = Assert.Single(Transformed(Campaign(content), "NULL_NAMES").Bases[0].Soldiers);
        Assert.Equal(("RECRUIT", "ARMOR", 0), (soldier.RuleId, soldier.Personal!.Armor, soldier.Personal.TransformationBonuses.Count));
    }

    [Fact]
    public void AnImpossibleNewSoldierBlocksTheCommandBeforeAnyChange()
    {
        var content = Content();
        foreach (var rule in new[] { "TO_INVERTED", "REROLL_INVERTED" })
            Assert.Equal("Soldier generation has inverted stat bounds.", Refusal(Campaign(content), rule));
    }

    [Fact]
    public void TheChangeOfAStatisticWrapsBeforeItsLimits()
    {
        // 50 * 30000 / 100 = 15000, and 120 * 30000 / 100 = 36000, which is -29536 in 16 bits and then no less than the type's minimum.
        foreach (var (before, after) in new[] { (50, 15050), (120, 50) })
        {
            var stats = new Dictionary<string, short>(StringComparer.Ordinal) { ["tu"] = (short)before, ["health"] = 30 };
            Assert.Equal(after, Assert.Single(Transformed(Campaign(Content(), Personal() with { CurrentStats = stats }), "WRAPPED").Bases[0].Soldiers).Personal!.CurrentStats["tu"]);
        }
    }

    [Fact]
    public void TheStatisticsWithBonusesAreThoseOfTheReference()
    {
        var content = Content();
        // UnitStats::obeyFixedMinimum: no less than 0, and than 1 for the health.
        var weak = Personal() with { TransformationBonuses = new Dictionary<string, int> { ["WEAKER"] = 1 } };
        Transformed(Campaign(content, weak), "STAMINA_0");
        Assert.Equal(Stats, Refusal(Campaign(content, weak), "HEALTH_2"));
        // No bonus unlocks the psi skill: -2 and 4 are -2.
        Assert.Equal(Stats, Refusal(Campaign(content, weak), "PSI_1"));
        SoldierPersonalState Psi(SoldierPersonalState personal, short skill) =>
            personal with { CurrentStats = new Dictionary<string, short>(personal.CurrentStats, StringComparer.Ordinal) { ["psiSkill"] = skill } };
        Transformed(Campaign(content, Psi(weak, -2)), "PSI_AT_MOST_0");
        // A pilot's armor is a bonus, which unlocks it too. Any other armor is none.
        Transformed(Campaign(content, Personal() with { Armor = "PILOT_SUIT" }), "FAST");
        Transformed(Campaign(content, Personal() with { Armor = "PILOT_SUIT" }), "PSI_1");
        Assert.Equal(Stats, Refusal(Campaign(content, Personal() with { Armor = "HEAVY_SUIT" }), "FAST"));
    }
}
