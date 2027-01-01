using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S12: a command that returns items to the stores runs on the campaign itself, so a stock that cannot take them blocks
/// it before the first change, and the campaign goes on.
/// </summary>
public sealed class StrategicReturnedItemsTests
{
    private static RuntimeContent Content => StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-bases.rul"], """
        items:
          - {type: CLIP, clipSize: 1}
          - {type: TANK, fixedWeapon: true, clipSize: 3, compatibleAmmo: [CLIP]}
        units:
          - {type: TANK, armor: VEHICLE_ARMOR}
        craftWeapons:
          - {type: GUN, ammoMax: 10, rearmRate: 1, launcher: LOCKED, clip: CLIP}
          - {type: BAD_GUN, ammoMax: 0, rearmRate: 0, launcher: LOCKED, clip: BULKY}
        manufacture:
          - {name: REFIT, time: 10, requiredItems: {SUPPLY: 1, SHIP: 1}, producedItems: {SUPPLY: 1}}
          - {name: REFUNDED, time: 10, refund: true, requiredItems: {SUPPLY: 1, BULKY: 2}, producedItems: {SUPPLY: 1}}
        facilities:
          - {type: SHOP, mapName: LOGISTICS, size: 1, workshops: 10}
          - {type: RETURNS, mapName: LOGISTICS, buildTime: 2, buildCostItems: {BULKY: {build: 3, refund: 2}}}
          - {type: OVER, mapName: LOGISTICS, buildTime: 2, buildOverFacilities: [RETURNS]}

        """, extraRulesAfterOverlays: true);

    private static CampaignState Campaign(RuntimeContent content, string item, int held, string weapon)
    {
        var snapshot = CreateSnapshot(content, "Returned items");
        var owner = snapshot.Bases[0];
        var ship = owner.Crafts.First(static craft => craft.RuleId == "SHIP");
        owner = owner with
        {
            Crafts = [ship with { Logistics = ship.Logistics! with
            {
                Status = "STR_READY",
                Weapons = [null, new(weapon, weapon == "GUN" ? 4 : 0)],
                Items = new Dictionary<string, int> { ["BULKY"] = 1 },
                Vehicles = [new("TANK", 3)],
            } }],
            Soldiers = [.. owner.Soldiers.Take(1).Select(static soldier => soldier with { Personal = soldier.Personal! with { CraftType = "", CraftId = 0 } })],
            Engineers = 0,
            Items = new Dictionary<string, int> { ["SUPPLY"] = 5, [item] = held },
            Facilities = [.. owner.Facilities, new("SHOP", 1, 0, 0, 0, false, false, false), new("RETURNS", 0, 1, 0, 0, false, false, false)],
            Productions = [new("REFUNDED", 2, 0, 1, false, false, false, new Dictionary<string, int>())],
        };
        return CampaignState.Restore(snapshot with { Bases = [owner] }, content, new SplitMix64RandomSource(17));
    }

    private static ICampaignCommand Command(string kind, CampaignSnapshot snapshot)
    {
        var owner = snapshot.Bases[0];
        var craft = owner.Crafts[0].Id;
        return kind switch
        {
            "start" => new ConfigureProductionProject(owner.Id, "REFIT", 0, 1, Start: true),
            "cancel" => new ConfigureProductionProject(owner.Id, "REFUNDED", 0, 1, Cancel: true),
            "weapon" => new EquipCraftWeapon(owner.Id, "SHIP", craft, 1, ""),
            "vehicle" => new ChangeCraftVehicle(owner.Id, "SHIP", craft, "TANK", Add: false),
            // VEHICLE_ARMOR has no item, so the old armor's returns.
            "armor" => new EquipSoldierArmor(owner.Id, owner.Soldiers[0].Id, "VEHICLE_ARMOR"),
            "dismantle" => new DismantleCampaignFacility(owner.Id, 0, 1),
            _ => new BuildCampaignFacility(owner.Id, "OVER", 0, 1),
        };
    }

    [Theory]
    [InlineData("start", "BULKY", 1, "the start of a production")]
    [InlineData("start", "CLIP", 7, "the start of a production")]
    [InlineData("cancel", "BULKY", 2, "the refund of a production")]
    [InlineData("weapon", "LOCKED", 1, "the change of a craft's weapon")]
    [InlineData("weapon", "CLIP", 4, "the change of a craft's weapon")]
    [InlineData("vehicle", "TANK", 1, "the change of a craft's vehicles")]
    [InlineData("vehicle", "CLIP", 3, "the change of a craft's vehicles")]
    [InlineData("armor", "SUPPLY", 1, "the change of a soldier's armor")]
    [InlineData("dismantle", "BULKY", 2, "the refund of a facility")]
    [InlineData("build", "BULKY", 2, "the refund of a facility")]
    public void ACommandWhoseReturnedItemsPassAStockIsBlockedBeforeAnyChange(string kind, string item, int returned, string place)
    {
        var content = Content;
        var campaign = Campaign(content, item, int.MaxValue - returned + 1, "GUN");
        AssertBlocked(campaign, Command(kind, campaign.Capture()), OutOfRange(place));

        campaign = Campaign(content, item, int.MaxValue - returned, "GUN");
        Assert.Empty(campaign.Execute(Command(kind, campaign.Capture())).Events.OfType<CampaignActionBlocked>());
        var after = campaign.Capture().Bases[0];
        Assert.Equal(int.MaxValue, after.Items[item]);
        if (kind == "start") Assert.Equal((0, 4, 2), (after.Crafts.Count, after.Items["SUPPLY"], after.Productions.Count));
        if (kind == "cancel") Assert.Equal((2, 6, 0), (after.Engineers, after.Items["SUPPLY"], after.Productions.Count));
    }

    [Theory]
    [InlineData("start")]
    [InlineData("weapon")]
    public void ACommandThatCannotCountAWeaponsClipsIsBlockedBeforeAnyChange(string kind)
    {
        var campaign = Campaign(Content, "SUPPLY", 5, "BAD_GUN");
        AssertBlocked(campaign, Command(kind, campaign.Capture()), "Craft weapon clip divisor must be positive.");
    }

    private static void AssertBlocked(CampaignState campaign, ICampaignCommand command, string reason)
    {
        var before = campaign.Capture();
        Assert.Equal(reason, Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(command).Events)).Reason);
        AssertSameState(before, campaign.Capture());
        Assert.Null(campaign.QueryFault());
    }
}
