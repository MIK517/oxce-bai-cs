using Oxce.Core.Random;
using Oxce.Engine;
using Oxce.Engine.Input;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S20: a craft's weapons, vehicles and armors changed in its base as <c>CraftWeaponsState</c>, <c>CraftEquipmentState</c>
/// and <c>CraftArmorState</c> change them, with what those screens do not offer refused.
/// </summary>
public sealed class StrategicCraftCommandTests
{
    private const string Rules = """
        research:
          - {name: SECRET, cost: 10}
        items:
          - {type: GOO, size: 0}
          - {type: GUN_ITEM, costSell: 1}
          - {type: POD_ITEM, costSell: 1}
          - {type: SECRET_ITEM, requires: [SECRET]}
          - {type: HWP, fixedWeapon: true, ignoreInCraftEquip: false, clipSize: 9}
          - {type: HWP_THIN, fixedWeapon: true, ignoreInCraftEquip: false}
          - {type: HWP_SECRET, fixedWeapon: true, ignoreInCraftEquip: false, requires: [SECRET]}
          - {type: HWP_HIDDEN, fixedWeapon: true, ignoreInCraftEquip: true}
        units:
          - {type: HWP, armor: SMALL_VEHICLE_ARMOR}
          - {type: HWP_THIN, armor: THIN_ARMOR}
          - {type: HWP_SECRET, armor: SMALL_VEHICLE_ARMOR}
          - {type: HWP_HIDDEN, armor: SMALL_VEHICLE_ARMOR}
        armors:
          - {type: ARMOR, requires: SECRET}
          - {type: THIN_ARMOR, size: 2, spaceOccupied: 1, corpseBattle: [CORPSE, CORPSE, CORPSE, CORPSE], corpseGeo: CORPSE, loftempsSet: [0, 0, 0, 0]}
          - {type: FREE_ARMOR, storeItem: STR_NONE, corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
          - {type: NO_ITEM_ARMOR, corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
          - {type: SECRET_ARMOR, storeItem: STR_NONE, requires: SECRET, corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
          - {type: OTHER_TYPE_ARMOR, storeItem: STR_NONE, units: [NO_PSI], corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
          - {type: RANK_ARMOR, storeItem: STR_NONE, ranks: [2], corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
          - {type: MEDAL_ARMOR, storeItem: STR_NONE, requiresAward: STR_MEDAL_ORIGINAL8_NAME, corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
          - {type: BONUS_ARMOR, storeItem: STR_NONE, requiresBonus: PILOT_BONUS, corpseBattle: [CORPSE], corpseGeo: CORPSE, loftempsSet: [0]}
          - {type: BIG_ARMOR, storeItem: STR_NONE, size: 2, corpseBattle: [CORPSE, CORPSE, CORPSE, CORPSE], corpseGeo: CORPSE, loftempsSet: [0, 0, 0, 0]}
        crafts:
          - {type: JET, weapons: 3, weaponTypes: [0, 0, 5], soldiers: 4, vehicles: 4, maxHWPUnitsLimit: 4, maxItems: 10, fuelMax: 100, refuelItem: GOO, refuelRate: 10, damageMax: 100, shieldCapacity: 10}
          - {type: NO_SMALL, soldiers: 4, vehicles: 4, maxSmallSoldiers: 0, maxSmallVehicles: 0, maxSmallUnits: 0}
          - {type: NO_LARGE, soldiers: 4, vehicles: 4, maxLargeSoldiers: 0, maxLargeVehicles: 0, maxLargeUnits: 0}
        craftWeapons:
          - {type: GUN, launcher: GUN_ITEM, ammoMax: 100, clip: GOO, rearmRate: 50}
          - {type: POD, launcher: POD_ITEM, ammoMax: 0, stats: {damageMax: 30, shieldCapacity: 20, fuelMax: 50, soldiers: 2, maxItems: 5}}
          - {type: LEAK, launcher: GUN_ITEM, ammoMax: 0, stats: {fuelMax: -120}}
          - {type: NARROW, launcher: GUN_ITEM, ammoMax: 0, stats: {soldiers: -1}}
          - {type: FEW, launcher: GUN_ITEM, ammoMax: 0, stats: {maxItems: -5}}
          - {type: SECRET_GUN, launcher: SECRET_ITEM, ammoMax: 0}
          - {type: SECRET_CLIP_GUN, launcher: GUN_ITEM, ammoMax: 1, clip: SECRET_ITEM}
          - {type: TURRET_GUN, launcher: GUN_ITEM, ammoMax: 0, weaponType: 5}
        facilities:
          - {type: GARAGE, mapName: LOGISTICS, crafts: 2, storage: 1000, personnel: 100}

        """;

    private static RuntimeContent Content => StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-bases.rul"], Rules, extraRulesAfterOverlays: true);

    /// <summary>A base whose only craft is the given one, with one soldier aboard.</summary>
    private static CampaignState Campaign(string craft = "JET", Func<CraftLogisticsState, CraftLogisticsState>? ship = null, Dictionary<string, int>? items = null,
        Func<SoldierPersonalState, SoldierPersonalState>? soldier = null, IReadOnlyList<string>? researched = null)
    {
        var content = Content;
        var snapshot = CreateSnapshot(content, "Craft commands") with { Time = new CampaignTime(1, 1, 1, 1999, 1, 59, 55) };
        var owner = snapshot.Bases[0];
        var state = CraftLogistics.Purchase(content.RuntimeRules.Crafts.GetRequiredValue(craft), content.RuntimeRules, owner.Longitude, owner.Latitude) with
        { Status = "STR_READY", Fuel = craft == "JET" ? 100 : 0, Shield = craft == "JET" ? 10 : 0 };
        owner = owner with
        {
            Crafts = [new(craft, 1) { Logistics = (ship ?? (static same => same))(state) }],
            Items = items ?? [],
            Soldiers = [.. owner.Soldiers.Take(1).Select(one => one with
            { Personal = (soldier ?? (static same => same))(one.Personal! with { CraftType = craft, CraftId = 1, Armor = "FREE_ARMOR", Rank = 1, Commendations = [] }) })],
            Facilities = [.. owner.Facilities, new("GARAGE", 1, 0, 0, 0, false, false, false)],
            Transfers = [],
            Productions = [],
            Research = [],
        };
        return CampaignState.Restore(snapshot with { Bases = [owner], CompletedResearch = [.. snapshot.CompletedResearch, .. researched ?? []] }, content, new SplitMix64RandomSource(17));
    }

    private static CraftLogisticsState Ship(CampaignState campaign) => campaign.Capture().Bases[0].Crafts[0].Logistics!;

    private static IReadOnlyDictionary<string, int> Stores(CampaignState campaign) => campaign.Capture().Bases[0].Items;

    private static CampaignState Done(CampaignState campaign, ICampaignCommand command)
    {
        Assert.Empty(campaign.Execute(command).Events.OfType<CampaignActionBlocked>());
        return campaign;
    }

    private static void AssertBlocked(CampaignState campaign, ICampaignCommand command, string reason)
    {
        var before = campaign.Capture();
        Assert.Equal(reason, Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(command).Events)).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    private static EquipCraftWeapon Mount(string weapon, int slot = 0) => new(0, "JET", 1, slot, weapon);

    private static CraftLogisticsState Out(CraftLogisticsState ship) => ship with { Status = "STR_OUT", Longitude = ship.Longitude + 0.2 };

    private static CraftWeaponSnapshot?[] Weapons(params string[] weapons) => [.. weapons.Concat(["", "", ""]).Take(3).Select(static id => id.Length == 0 ? null : new CraftWeaponSnapshot(id, 0))];

    // ---- the weapons ----

    [Fact]
    public void AWeaponThatStrengthensTheHullIsMountedWithThatPartDamaged()
    {
        // Craft::addCraftStats, then checkup: the new hull points are to be repaired first.
        var campaign = Done(Campaign(items: new() { ["POD_ITEM"] = 1 }), Mount("POD"));
        var ship = Ship(campaign);
        Assert.Equal((30, 100, 10, "STR_REPAIRS"), (ship.Damage, ship.Fuel, ship.Shield, ship.Status));
        Assert.DoesNotContain("POD_ITEM", Stores(campaign).Keys);
    }

    [Theory]
    [InlineData(50, 20, "STR_REPAIRS")]
    [InlineData(10, 0, "STR_READY")]
    public void AWeaponThatIsTakenOffTakesItsHullAndShieldAndGivesItsFuelBack(int damage, int left, string status)
    {
        var campaign = Done(Campaign(ship: ship => ship with { Weapons = Weapons("POD"), Damage = damage, Fuel = 145, Shield = 25 }, items: new() { ["GOO"] = -1 }), Mount(""));
        var ship = Ship(campaign);
        Assert.Equal((left, 100, 5, 10, status), (ship.Damage, ship.Fuel, ship.ExcessFuel, ship.Shield, ship.Status));
        Assert.Equal((1, 3), (Stores(campaign)["POD_ITEM"], Stores(campaign)["GOO"]));
    }

    [Fact]
    public void AMountedGunWaitsForItsRoundsAtOnce()
    {
        var ship = Ship(Done(Campaign(items: new() { ["GUN_ITEM"] = 1 }), Mount("GUN")));
        Assert.Equal(("STR_REARMING", true), (ship.Status, ship.Weapons[0]!.Rearming));
    }

    [Fact]
    public void WhatTheWeaponsScreenDoesNotOfferIsRefused()
    {
        Dictionary<string, int> all = new() { ["GUN_ITEM"] = 1, ["POD_ITEM"] = 1, ["SECRET_ITEM"] = 1 };
        AssertBlocked(Campaign(ship: Out, items: all), Mount("GUN"), "The craft is out.");
        AssertBlocked(Campaign(items: all), Mount("SECRET_GUN"), "Required research is not complete.");
        AssertBlocked(Campaign(items: all), Mount("SECRET_CLIP_GUN"), "Required research is not complete.");
        foreach (var weapon in new[] { "SECRET_GUN", "SECRET_CLIP_GUN" }) Done(Campaign(items: all, researched: ["SECRET"]), Mount(weapon));
        AssertBlocked(Campaign(items: all), Mount("TURRET_GUN"), "This craft weapon slot does not take this type of weapon.");
        AssertBlocked(Campaign(items: all), Mount("GUN", 2), "This craft weapon slot does not take this type of weapon.");
        Done(Campaign(items: all), Mount("TURRET_GUN", 2));
        // The mounted launcher is not in the stores yet when the list is made.
        AssertBlocked(Campaign(ship: static ship => ship with { Weapons = Weapons("GUN") }), Mount("GUN"), "Required craft weapon is not in stores.");
    }

    [Theory]
    [InlineData("GUN", "", "NARROW", 4, 0, true)] // the crew's space shrinks
    [InlineData("GUN", "", "NARROW", 3, 0, false)]
    [InlineData("GUN", "", "GUN", 5, 11, false)] // overloaded before, and the gun changes no capacity
    [InlineData("GUN", "", "FEW", 5, 5, false)] // the change is not one of the crew's space
    [InlineData("GUN", "", "FEW", 0, 6, true)]
    [InlineData("POD", "POD", "", 5, 0, true)]
    [InlineData("POD", "POD", "", 4, 10, false)]
    [InlineData("POD", "POD", "", 0, 11, true)]
    public void OnlyACapacityThatTheWeaponChangesIsAskedFor(string launcher, string mounted, string next, int aboard, int items, bool refused)
    {
        // The soldier aboard takes one place, the vehicles the others.
        var campaign = Campaign(ship: ship => ship with
        {
            Weapons = Weapons(mounted),
            Vehicles = [.. Enumerable.Repeat(new CraftVehicleSnapshot("HWP", 9) { Size = 1, SpaceOccupied = 1 }, Math.Max(0, aboard - 1))],
            Items = items == 0 ? [] : new Dictionary<string, int> { ["BULKY"] = items },
        }, items: new() { [launcher + "_ITEM"] = 1 });
        if (refused) AssertBlocked(campaign, Mount(next), "Changing this weapon would exceed craft capacity.");
        else Done(campaign, Mount(next));
    }

    [Fact]
    public void AWeaponIsChangedWhereTheTankBetweenTheTwoIsBelowZero()
    {
        // Craft::setFuel takes the fuel down to the tank of -20 between the weapons and gives the 50 back; the next weapon begins with an empty one.
        var campaign = Done(Campaign(ship: static ship => ship with { Weapons = Weapons("POD", "LEAK"), Fuel = 30 }, items: new() { ["POD_ITEM"] = 1 }), Mount("POD"));
        Assert.Equal((0, 5, 1), (Ship(campaign).Fuel, Stores(campaign)["GOO"], Stores(campaign)["POD_ITEM"]));
        // A tank that stays below 0 is refused as before.
        Assert.Single(Campaign(ship: static ship => ship with { Weapons = Weapons("POD", "LEAK"), Fuel = 30 }).Execute(Mount("")).Events.OfType<CampaignActionBlocked>());
    }

    [Theory]
    [InlineData(50, 50)]
    [InlineData(120, 99)] // the sold hull held the craft together, which keeps one point of its own (ADR 0045)
    public void ASaleOfAMountedLauncherTakesTheWeaponAlone(int damage, int left)
    {
        // SellState::cleanUpCraft deletes the weapon and asks nothing of the craft's stats, load or service.
        var campaign = Campaign(ship: ship => ship with
        {
            Weapons = Weapons("POD"),
            Damage = damage,
            Fuel = 145,
            Shield = 25,
            Status = "STR_REPAIRS",
            Vehicles = [.. Enumerable.Repeat(new CraftVehicleSnapshot("HWP", 9) { Size = 1, SpaceOccupied = 1 }, 5)],
            Items = new Dictionary<string, int> { ["BULKY"] = 100_000 },
        });
        // Only stores that are overfull sell what the crafts hold.
        var snapshot = campaign.Capture();
        campaign = CampaignState.Restore(snapshot with { Options = snapshot.Options with { StorageLimitsEnforced = true } }, campaign.Content, new SplitMix64RandomSource(17));
        var before = Ship(campaign);
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(new PrepareLogisticsQuote(0, LogisticsOperation.Sell)).Events)).Quote;
        Done(campaign, new SubmitLogisticsOrder(quote.Id, [new(Row("POD_ITEM"), 1), new(Row("BULKY"), 100_000)]));
        Assert.Equivalent(before with { Weapons = Weapons(), Damage = left, Items = new Dictionary<string, int>() }, Ship(campaign), strict: true);
        int Row(string id) => quote.Rows.Single(row => row.RuleId == id).Id;
        AdvanceUnblocked(campaign, 720);
        Assert.Single(campaign.Capture().Bases[0].Crafts);
        Assert.Single(campaign.Capture().Bases[0].Soldiers);
    }

    [Fact]
    public void FuelThatIsGivenBackIntoAStockThatIsOwedDoesNotStopTheClock()
    {
        // Craft::setFuel adds the items whatever the stock is; only what is taken must be there.
        var campaign = Campaign(ship: ship => Out(ship) with { Fuel = 145, Speed = 0 }, items: new() { ["GOO"] = -5 });
        AdvanceUnblocked(campaign, 250);
        Assert.InRange(Stores(campaign).GetValueOrDefault("GOO"), -2, -1);
    }

    // ---- the vehicles ----

    [Fact]
    public void AVehicleNeedsACraftAtHomeAndItsResearch()
    {
        Dictionary<string, int> all = new() { ["HWP"] = 1, ["HWP_SECRET"] = 1, ["HWP_HIDDEN"] = 1 };
        AssertBlocked(Campaign(ship: Out, items: all), new ChangeCraftVehicle(0, "JET", 1, "HWP", Add: true), "The craft is out.");
        AssertBlocked(Campaign(items: all), new ChangeCraftVehicle(0, "JET", 1, "HWP_HIDDEN", Add: true), "Item is not a craft vehicle.");
        AssertBlocked(Campaign(items: all), new ChangeCraftVehicle(0, "JET", 1, "HWP_SECRET", Add: true), "Required research is not complete.");
        Done(Campaign(items: all, researched: ["SECRET"]), new ChangeCraftVehicle(0, "JET", 1, "HWP_SECRET", Add: true));
    }

    [Fact]
    public void TheFirstVehicleOfItsKindIsTakenOff()
    {
        var campaign = Campaign(ship: static ship => ship with
        { Vehicles = [new("HWP", 3) { Size = 1, SpaceOccupied = 1 }, new("HWP", 7) { Size = 1, SpaceOccupied = 1 }] });
        Done(campaign, new ChangeCraftVehicle(0, "JET", 1, "HWP", Add: false));
        Assert.Equal(7, Assert.Single(Ship(campaign).Vehicles).Ammo);
    }

    [Fact]
    public void AVehicleIsSmallByTheSpaceThatItTakes()
    {
        // Craft::validateAddingVehicles: an armor of size 2 that takes one place.
        Dictionary<string, int> stores = new() { ["HWP_THIN"] = 1 };
        Done(Campaign("NO_LARGE", items: stores), new ChangeCraftVehicle(0, "NO_LARGE", 1, "HWP_THIN", Add: true));
        var refused = Campaign("NO_SMALL", items: stores);
        Assert.Single(refused.Execute(new ChangeCraftVehicle(0, "NO_SMALL", 1, "HWP_THIN", Add: true)).Events.OfType<CampaignActionBlocked>());
    }

    // ---- the armors ----

    [Fact]
    public void AnArmorNeedsWhatTheArmorScreenAsksFor()
    {
        const string cannot = "The soldier cannot wear this armor.";
        static EquipSoldierArmor Wear(CampaignState campaign, string armor) => new(0, campaign.Capture().Bases[0].Soldiers[0].Id, armor);
        void Refused(string armor, string reason, CampaignState? campaign = null)
        {
            campaign ??= Campaign();
            AssertBlocked(campaign, Wear(campaign, armor), reason);
        }
        void Worn(string armor, CampaignState campaign) =>
            Assert.Equal(armor, Done(campaign, Wear(campaign, armor)).Capture().Bases[0].Soldiers[0].Personal!.Armor);

        Refused("FREE_ARMOR", "The soldier's craft is out.", Campaign(ship: Out, soldier: static one => one with { Armor = "BIG_ARMOR" }));
        Refused("SECRET_ARMOR", "Required research is not complete.");
        Worn("SECRET_ARMOR", Campaign(researched: ["SECRET"]));
        Refused("NO_ITEM_ARMOR", cannot);
        Refused("OTHER_TYPE_ARMOR", cannot);
        Refused("RANK_ARMOR", cannot);
        Worn("RANK_ARMOR", Campaign(soldier: static one => one with { Rank = 2 }));
        Refused("MEDAL_ARMOR", cannot);
        Refused("BONUS_ARMOR", cannot);
        foreach (var armor in new[] { "MEDAL_ARMOR", "BONUS_ARMOR" })
            Worn(armor, Campaign(soldier: static one => one with { Commendations = [new("STR_MEDAL_ORIGINAL8_NAME", "noNoun", 0)] }));
        // The button that takes every armor off gives the default one, researched or not.
        Worn("ARMOR", Campaign(items: new() { ["SUPPLY"] = 1 }));
    }

    [Theory]
    [InlineData("NO_LARGE", "FREE_ARMOR", "BIG_ARMOR", true)]
    [InlineData("NO_LARGE", "BIG_ARMOR", "FREE_ARMOR", false)]
    [InlineData("NO_SMALL", "BIG_ARMOR", "FREE_ARMOR", true)]
    [InlineData("NO_SMALL", "FREE_ARMOR", "BIG_ARMOR", false)] // the small limit is passed before
    public void AnArmorOfAnotherSizeIsAskedForTheLimitOfItsOwnSizeAlone(string craft, string worn, string next, bool refused)
    {
        // Craft::validateArmorChange. The vehicles aboard are already over the limits.
        var campaign = Campaign(craft, static ship => ship with
        { Vehicles = [new("HWP", 9) { Size = 1, SpaceOccupied = 1 }, new("HWP_THIN", 0) { Size = 2, SpaceOccupied = 1 }] }, soldier: one => one with { Armor = worn });
        var blocked = campaign.Execute(new EquipSoldierArmor(0, campaign.Capture().Bases[0].Soldiers[0].Id, next)).Events.OfType<CampaignActionBlocked>();
        Assert.Equal(refused, blocked.Any());
    }

    // ---- the keys of the interim screen ----

    [Fact]
    public void TheArmorKeyGoesAroundTheArmorsThatTheSoldierMayWear()
    {
        var campaign = Campaign(items: new() { ["SUPPLY"] = 1 });
        Assert.Equal(["BIG_ARMOR", "ARMOR", "LARGE_ARMOR", "FREE_ARMOR", "BIG_ARMOR"], Pressed(campaign, 'u', 'o', 5, static campaign => campaign.Capture().Bases[0].Soldiers[0].Personal!.Armor));
    }

    [Fact]
    public void TheWeaponKeyGoesAroundTheWeaponsThatTheSlotTakesAndComesBackToNone()
    {
        // The last slot takes type 5 alone, and every weapon before it in the list shares its launcher.
        var campaign = Campaign(items: new() { ["GUN_ITEM"] = 1, ["POD_ITEM"] = 1, ["SECRET_ITEM"] = 1 });
        Assert.Equal(["TURRET_GUN", "", "TURRET_GUN"], Pressed(campaign, 'r', 'e', 3, static campaign => Ship(campaign).Weapons[2]?.RuleId ?? ""));
    }

    private static string[] Pressed(CampaignState campaign, uint view, uint key, int times, Func<CampaignState, string> read)
    {
        var client = new CampaignLogisticsClient(new(campaign, campaign));
        Press(view);
        return [.. Enumerable.Range(0, times).Select(_ => { Press(key); return read(campaign); })];

        void Press(uint code) => client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, code, InputKeyModifiers.None));
    }
}
