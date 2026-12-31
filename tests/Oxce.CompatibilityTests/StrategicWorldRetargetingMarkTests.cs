using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// S14: each case the production and stock forecasts of the UFO retargeting inputs cannot bound (the sites that return
/// <see cref="ForecastLimits.RetargetingInputsUnproven"/>) runs on a shadow, completes and leaves what the same tick leaves when no
/// hunter needs the forecast.
/// </summary>
public sealed partial class StrategicWorldHuntingTests
{
    private const string RandomVariants = "randomProducedItems: [[1, {SUPPLY: 2, INERT_A: 1}], [1, {SUPPLY: 2, INERT_B: 2}]]";

    [Theory]
    [InlineData("craft-consumption")]
    [InlineData("ammunition-reuse")]
    [InlineData("shared-material")]
    [InlineData("shared-personnel")]
    [InlineData("craft-identity")]
    [InlineData("soldier-identity")]
    public void UnboundedProductionStocksRunOnAShadow(string site)
    {
        var (content, initial) = RetargetingProductionScenario(site);
        var campaign = Reload(content, CampaignState.Restore(initial, content, new SplitMix64RandomSource(81)), 81, "retargeting-mark-before.sav");
        AssertTimePromoted(campaign);
        Reload(content, campaign, 81, "retargeting-mark-after.sav");
    }

    [Fact]
    public void FutureArrivalsOfAnUnforecastTickRunOnAShadowWithTheNextTransferIdentity()
    {
        // MixedFutureProductionRunsOnAShadowAndStopsAtTheTransferIdentityRange ends in a refusal at the end of the identity range;
        // this is the same tick with the counter where it stands: the arrivals of both productions are numbered and queued.
        var content = Load("crafts: [{type: MIXED_ID_HUNT, speedMax: 2000, damageMax: 100, fuelMax: 100, refuelRate: 40, autoPatrol: true}]\nmanufacture: [{name: MIXED_UNFORECAST_PRODUCT, time: 1, producedItems: {SUPPLY: 0}, randomProducedItems: [[1, {SUPPLY: 1}], [1, {BULKY: 1}]], transferTimes: [1]}, {name: MIXED_FIXED_PRODUCT, time: 1, producedItems: {SUPPLY: 0}, transferTimes: [1]}]\nfacilities: [{type: MIXED_ID_WORKSHOP, mapName: LOGISTICS, workshops: 2}]\n");
        var initial = HuntingSnapshot(content).WithCraft("SHIP", craft => craft with
        {
            RuleId = "MIXED_ID_HUNT",
            Logistics = craft.Logistics! with
            {
                Status = "STR_REFUELLING",
                Fuel = 60,
                Weapons = [],
                IsAutoPatrolling = true,
                AutoPatrolLongitude = 0.8,
                AutoPatrolLatitude = 0.3,
            },
        }) with
        { Time = new(1, 1, 1, 1999, 1, 59, 55) };
        initial = initial with
        {
            Bases = [initial.Bases[0] with
            {
                Items = new Dictionary<string, int>(),
                Facilities = [.. initial.Bases[0].Facilities, new("MIXED_ID_WORKSHOP", 1, 1, 0, 0, false, false, false)],
                Productions = [new("MIXED_UNFORECAST_PRODUCT", 1, 0, 1, false, false, false, new Dictionary<string, int>()),
                    new("MIXED_FIXED_PRODUCT", 1, 0, 1, false, false, false, new Dictionary<string, int>())],
            }],
        };
        var campaign = Reload(content, CampaignState.Restore(initial, content, new SplitMix64RandomSource(81)), 81, "retargeting-mixed-before.sav");
        AssertTimePromoted(campaign);
        var transfers = campaign.Capture().Bases[0].Transfers;
        Assert.True(transfers.Count >= 2);
        Assert.Equal(transfers.Count, transfers.Select(transfer => transfer.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("research-transfer-identity")]
    [InlineData("research-ammunition")]
    public void UnforecastResearchStocksRunOnAShadow(string site)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], $$"""
            items: [{type: RANGE_AMMO, clipSize: 4}]
            craftWeapons: [{type: RANGE_GUN, ammoMax: 10, rearmRate: 4, launcher: SUPPLY, clip: RANGE_AMMO}]
            crafts: [{type: SHIP, fuelMax: 1000, refuelRate: 40, autoPatrol: true, weapons: 1}]
            facilities: [{type: EQUIV_LAB, mapName: LOGISTICS, labs: 2, workshops: 1}]
            ufos: [{type: UFO_HUNTER, radarRange: 20000}]
            manufacture: [{name: ARRIVAL_PRODUCT, time: 1, producedItems: {SUPPLY: 1}, transferTimes: [1]}]
            research:
              - {name: CORE, cost: 1, points: 1, getOneFree: [EQUIV_A, EQUIV_B], spawnedItem: SUPPLY, spawnedItemCount: 1, increaseCounter: [EQUIV_COUNTER]}
              - {name: EQUIV_A, cost: 1, points: 1, spawnedItem: SUPPLY, spawnedItemCount: 2, increaseCounter: ['EQUIV_COUNTER']}
              - {name: EQUIV_B, cost: 1, points: 1, spawnedItem: SUPPLY, spawnedItemCount: 3, increaseCounter: [EQUIV_COUNTER]}
              - {name: EQUIV_B, spawnedItemList: [SUPPLY]}
            """, extraRulesAfterOverlays: true);
        var initial = StrategicWorldResearchStockAlternativesTests.Snapshot(content, 17);
        var owner = initial.Bases[0];
        initial = initial with
        {
            Bases = [owner with
            {
                Crafts = [owner.Crafts[0] with { Logistics = owner.Crafts[0].Logistics! with { Weapons = site == "research-ammunition" ? [new("RANGE_GUN", 9, false)] : [] } }],
                Productions = site == "research-transfer-identity"
                    ? [new("ARRIVAL_PRODUCT", 1, 0, 1, false, false, false, new Dictionary<string, int>())] : [],
            }],
        };
        var campaign = Reload(content, CampaignState.Restore(initial, content, new SplitMix64RandomSource(17)), 17, "retargeting-research-before.sav");
        AssertTimePromoted(campaign);
        Reload(content, campaign, 17, "retargeting-research-after.sav");
    }

    [Fact]
    public void AnAutoPatrolRelaunchFromAnUnnamedBaseIsForecastLikeANamedOne()
    {
        // The hunting forecast refused a relaunching craft of an unnamed base; the reference reads no base name, so the forecast
        // no longer asks for one and the tick completes as it does for a named base.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], """
            crafts: [{type: SHIP, fuelMax: 1000, refuelRate: 40, autoPatrol: true}]
            ufos: [{type: UFO_HUNTER, radarRange: 20000}]
            """, extraRulesAfterOverlays: true);
        var initial = StrategicWorldResearchStockAlternativesTests.Snapshot(content, 17);
        var owner = initial.Bases[0];
        initial = initial with
        {
            Bases = [owner with
            {
                Research = [],
                Facilities = [.. owner.Facilities.Where(facility => facility.RuleId != "EQUIV_LAB")],
            }],
        };
        var named = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        var unnamed = CampaignState.Restore(initial with { Bases = [initial.Bases[0] with { Name = "" }] }, content, new SplitMix64RandomSource(17));
        var promoted = CampaignState.PromotedTicks;
        var expected = Direct(() => named.Execute(new AdvanceCampaignTime(1)).Events);
        var events = unnamed.Execute(new AdvanceCampaignTime(1)).Events;
        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
        Assert.DoesNotContain(events, static e => e is CampaignActionBlocked);
        Assert.Equal(1, Assert.IsType<CampaignTimeAdvanced>(events[0]).Summary.TickCount);
        Assert.Contains(events, static e => e is UfoStartedHunting);
        Assert.Equal(expected.Select(static e => e.GetType()), events.Select(static e => e.GetType()));
        var adopted = unnamed.Capture();
        Assert.Equivalent(named.Capture() with { Bases = [named.Capture().Bases[0] with { Name = "" }] }, adopted, strict: true);
        Reload(content, unnamed, 17, "retargeting-unnamed-after.sav");
        // The relaunched craft is airborne from an unnamed base; the craft movement preflight no longer refuses it (the reference
        // never reads the base's name), so the next tick runs like the named control's.
        var nextExpected = named.Execute(new AdvanceCampaignTime(1)).Events;
        var next = unnamed.Execute(new AdvanceCampaignTime(1)).Events;
        Assert.DoesNotContain(nextExpected, static e => e is CampaignActionBlocked);
        Assert.DoesNotContain(next, static e => e is CampaignActionBlocked);
        Assert.Equal(nextExpected.Select(static e => e.GetType()), next.Select(static e => e.GetType()));
        var nextNamed = named.Capture();
        Assert.Equivalent(nextNamed with { Bases = [nextNamed.Bases[0] with { Name = "" }] }, unnamed.Capture(), strict: true);
        Reload(content, unnamed, 17, "retargeting-unnamed-next.sav");
    }

    [Fact]
    public void ADockedAutoPatrolCraftAtAnUnnormalizedPositionIsRefusedInTheTickOfItsLaunch()
    {
        // A craft's position is as the save recorded it (Target::load does not normalize it), and the port flies none from outside
        // the globe's range. A docked one waits there without harm; launched by the half hour, it stopped the clock one tick later,
        // when the next preflight saw it in the air. The short check sees what the half hour left (ADR 0058), so the launch itself is refused.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], """
            crafts: [{type: SHIP, fuelMax: 1000, refuelRate: 40, autoPatrol: true}]
            ufos: [{type: UFO_HUNTER, radarRange: 20000}]
            """, extraRulesAfterOverlays: true);
        var initial = StrategicWorldResearchStockAlternativesTests.Snapshot(content, 17);
        var owner = initial.Bases[0];
        initial = initial with
        {
            Bases = [owner with
            {
                Research = [],
                Facilities = [.. owner.Facilities.Where(facility => facility.RuleId != "EQUIV_LAB")],
                Crafts = [owner.Crafts[0] with { Logistics = owner.Crafts[0].Logistics! with { Longitude = 7.0 } }],
            }],
        };
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        AssertTimeBlocked(campaign, "Airborne craft coordinates are invalid.");
        var flying = campaign.Capture();
        flying = flying with
        {
            Bases = [flying.Bases[0] with
            {
                Crafts = [flying.Bases[0].Crafts[0] with { Logistics = flying.Bases[0].Crafts[0].Logistics! with { Status = "STR_OUT", Takeoff = 60 } }],
            }],
            Time = new CampaignTime(1, 1, 1, 1999, 1, 0, 0),
        };
        AssertTimeBlocked(CampaignState.Restore(flying, content, new SplitMix64RandomSource(17)), "Airborne craft coordinates are invalid.");
    }

    private static (RuntimeContent Content, CampaignSnapshot Snapshot) RetargetingProductionScenario(string site)
    {
        // A random output the forecast cannot bound: INERT_A is no battle item. The hunter has no refuel item, so no earlier site decides.
        var rules = VariantProductionRules(0, 0).Replace("type: INERT_A, battleType: 1", "type: INERT_A, battleType: 0", StringComparison.Ordinal)
            .Replace(", refuelItem: SUPPLY", site == "ammunition-reuse" ? ", weapons: 1" : "", StringComparison.Ordinal);
        var late = "";
        if (site == "craft-consumption") rules = rules.Replace("requiredItems: {SUPPLY: 2}", "requiredItems: {SUPPLY: 2, OTHER_FUEL: 1}", StringComparison.Ordinal);
        if (site == "ammunition-reuse")
            rules +=
                "craftWeapons: [{type: RANGE_GUN, ammoMax: 10, rearmRate: 4, launcher: SUPPLY, clip: INERT_A}]\n";
        if (site == "shared-material") late = "{name: LATE_MATERIAL, time: 2, requiredItems: {INERT_A: 1}, producedItems: {SUPPLY: 1}}";
        if (site == "shared-personnel")
        {
            rules = rules.Replace("producedItems: {SUPPLY: 1}", "producedItems: {SUPPLY: 1}, spawnedPersonType: RECRUIT", StringComparison.Ordinal);
            late = "{name: LATE_PERSON, time: 1, producedItems: {SUPPLY: 0}, spawnedPersonType: RECRUIT}";
        }
        if (site is "craft-identity" or "soldier-identity")
        {
            var craft = site == "craft-identity" ? "OTHER_FUEL" : "STR_SOLDIER";
            rules = rules.Replace("manufacture: [", $"manufacture: [{{name: RANDOM_CRAFT, category: STR_CRAFT, time: 1, producedItems: {{{craft}: 1}}, {RandomVariants}}}, ", StringComparison.Ordinal);
            late = site == "craft-identity" ? "{name: LATE_CRAFT, category: STR_CRAFT, time: 1, producedItems: {OTHER_FUEL: 1}}"
                : "{name: LATE_PERSON, time: 1, producedItems: {SUPPLY: 0}, spawnedPersonType: RECRUIT}";
        }
        if (site is "craft-consumption" or "craft-identity")
            rules = rules.Replace("crafts: [", "crafts: [{type: OTHER_FUEL, speedMax: 2000, damageMax: 100, fuelMax: 100, refuelRate: 40}, ", StringComparison.Ordinal);
        if (site == "soldier-identity")
            rules = rules.Replace("crafts: [", "crafts: [{type: STR_SOLDIER, speedMax: 2000, damageMax: 100, fuelMax: 0}, ", StringComparison.Ordinal);
        if (late.Length != 0) rules = rules.Replace("manufacture: [", "manufacture: [" + late + ", ", StringComparison.Ordinal);
        var content = Load(rules);
        var initial = VariantProductionSnapshot(content, false);
        var owner = initial.Bases[0];
        var hunter = Assert.Single(owner.Crafts, craft => craft.RuleId == "VARIANT_HUNT");
        var crafts = owner.Crafts;
        if (site == "craft-consumption") crafts = [.. crafts, hunter with
        {
            RuleId = "OTHER_FUEL", Id = 97,
            Logistics = hunter.Logistics! with { Status = "STR_READY", Fuel = 100, IsAutoPatrolling = false, Destination = null },
        }];
        if (site == "ammunition-reuse") crafts = [hunter with { Logistics = hunter.Logistics! with { Weapons = [new("RANGE_GUN", 9, false)] } }];
        var productions = new List<ProductionSnapshot>();
        if (site is "craft-identity" or "soldier-identity")
            productions.Add(new("RANDOM_CRAFT", 1, 0, 1, false, false, false, new Dictionary<string, int>()));
        else productions.AddRange(owner.Productions);
        if (late.Length != 0)
            productions.Add(new(site == "shared-material" ? "LATE_MATERIAL" : "LATE_" + (site == "craft-identity" ? "CRAFT" : "PERSON"), 1, site == "shared-material" ? 1 : 0, site == "shared-material" ? 5 : 1,
                site == "shared-material", false, false, new Dictionary<string, int>()));
        return (content, initial with
        {
            NextIds = site == "soldier-identity" ? new Dictionary<string, int>(initial.NextIds) { ["STR_SOLDIER"] = 20 } : initial.NextIds,
            Bases = [owner with { Crafts = crafts, Productions = productions }],
        });
    }
}
