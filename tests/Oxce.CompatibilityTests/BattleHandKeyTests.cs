using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 4 S2: the reload key, the ready keys and the key that clears the left hand. <c>BattlescapeState::btnReloadClick</c>, <c>readyItem</c>, <c>takeItem</c>, <c>putItem</c>,
/// <c>primeItem</c> and the filters <c>readyLightGrenade</c> to <c>readyMedikit</c> (<c>src/Battlescape/BattlescapeState.cpp</c>), <c>BattleUnit::reloadAmmo</c> (<c>src/Savegame/BattleUnit.cpp</c>).
/// The moves cost: belt to hand 4, back pack to the left hand 2, ground to hand 4, left hand to belt 3 and to back pack 2.
/// </summary>
public sealed class BattleHandKeyTests
{
    private const string Left = "STR_LEFT_HAND", Right = "STR_RIGHT_HAND", Belt = "STR_BELT", Pack = "STR_BACK_PACK", Ground = "STR_GROUND";

    private const string GrenadeBlock = "- type: GRENADE\n    battleType: 4\n    weight: 1";

    /// <summary>A grenade has a fuse that is not set; the other kinds are left with none, as in the rules of the game.</summary>
    private static string Item(string type, int battleType, int weight, int damage = 0) =>
        $"\n  - type: {type}\n    battleType: {battleType}\n    weight: {weight}{(battleType is 4 or 5 ? "\n    fuseType: -2" : "")}\n    damageType: {damage}\n    tuPrime: 10\n    flatRate: true";

    /// <summary>The arena with an item of each kind that a key looks for, and nothing in the soldier's hands.</summary>
    private static Arena Alone(string gun = "", string clip = "", Func<string, string>? more = null, bool costs = true)
    {
        var arena = Duel(gun: gun, clip: clip, more: rules =>
        {
            rules = Replaced(rules, GrenadeBlock, GrenadeBlock + "\n    fuseType: -2" + Item("LIGHT", 4, 3, 3) + Item("MIDDLE", 4, 5, 3) + Item("HEAVY", 4, 9, 3) + Item("SMOKE", 4, 30, 9) + Item("STUN", 4, 30, 6) +
                Item("PROXY", 5, 30, 3) + Item("FLARE", 10, 30) + Item("SCANNER", 7, 30) + Item("MEDIKIT", 6, 30));
            if (costs) rules = BattleInventoryTests.WithCosts(rules);
            return more is null ? rules : more(rules);
        });
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 100 };
        arena.Soldier.TimeUnits = 100;
        return arena;
    }

    private static BattleItem Give(Arena arena, string type, string slot, int x = 0, int fuse = -1)
    {
        var item = new BattleItem(arena.Battle.TakeItemId(), type) { Slot = slot, SlotX = x, FuseTimer = fuse };
        if (slot == Ground) item.Tile = arena.Soldier.Position;
        else item.OwnerUnitId = arena.Soldier.Id;
        arena.Battle.AddItem(item);
        return item;
    }

    private static IReadOnlyList<ICampaignEvent> Press(Arena arena, IBattleCommand command)
    {
        var events = Actions(arena.Campaign.Execute(command).Events);
        Assert.DoesNotContain(events, static raised => raised is CampaignActionBlocked);
        return events;
    }

    private static CampaignActionBlocked Refused(Arena arena, IBattleCommand command)
    {
        var (time, revision) = (arena.Soldier.TimeUnits, arena.Battle.Revision);
        var refused = Assert.IsType<CampaignActionBlocked>(Assert.Single(arena.Campaign.Execute(command).Events));
        Assert.Equal((time, revision), (arena.Soldier.TimeUnits, arena.Battle.Revision));
        return refused;
    }

    private static ReadyItem Ready(Arena arena, BattleReadyItem kind) => new(arena.Soldier.Id, kind);

    // ---- the reload ----

    [Theory]
    [InlineData("reloadSound: 8", "reloadSound: 9", 9)]
    [InlineData("reloadSound: 8", "", 8)]
    [InlineData("", "", 17)]
    public void TheReloadLoadsTheWeaponAndIsHeardAsTheAmmunitionsElseTheWeaponsElseTheMods(string gun, string clip, int sound)
    {
        var arena = Alone(gun: "tuLoad: 7\n" + gun, clip: clip);
        var weapon = Give(arena, "GUN", Right);
        weapon.IsWeaponWithAmmo = true;
        var ammo = Give(arena, "CLIP", Belt);
        ammo.AmmoQuantity = 5;
        var loaded = Assert.IsType<InventoryAmmoLoaded>(Assert.Single(Press(arena, new ReloadWeapon(arena.Soldier.Id))));
        Assert.Equal((arena.Soldier.Id, weapon.Id, ammo.Id, 0, -1, "", 7), (loaded.UnitId, loaded.WeaponId, loaded.AmmoId, loaded.AmmoSlot, loaded.ReplacedItemId, loaded.ReplacedTo, loaded.TimeUnitsSpent));
        Assert.Equal(sound, loaded.Sound!.Value.Index);
        Assert.Equal((ammo.Id, 93), (weapon.AmmoSlots[0], arena.Soldier.TimeUnits));
        // It is loaded now: the key does nothing and says nothing.
        var again = Refused(arena, new ReloadWeapon(arena.Soldier.Id));
        Assert.Equal(("battle.reload-nothing-to-do", (string?)null), (again.Code, again.TextKey));
    }

    // ---- what a ready key looks for ----

    [Theory]
    [InlineData(BattleReadyItem.LightGrenade, "MIDDLE", true)]
    [InlineData(BattleReadyItem.HeavyGrenade, "HEAVY", true)]
    [InlineData(BattleReadyItem.ProximityGrenade, "PROXY", true)]
    [InlineData(BattleReadyItem.SmokeGrenade, "SMOKE", true)]
    [InlineData(BattleReadyItem.StunGrenade, "STUN", true)]
    [InlineData(BattleReadyItem.Flare, "FLARE", false)]
    [InlineData(BattleReadyItem.Scanner, "SCANNER", false)]
    [InlineData(BattleReadyItem.Medikit, "MEDIKIT", false)]
    public void EachKeyTakesItsOwnKindFromTheGroundTooAndPrimesWhatHasAFuse(BattleReadyItem kind, string type, bool fused)
    {
        var arena = Alone();
        Assert.Equal(("battle.ready-item-none", "STR_NO_ITEM"), (Refused(arena, Ready(arena, kind)).Code, Refused(arena, Ready(arena, kind)).TextKey));
        // The other weight of the explosive grenades comes first and is passed over.
        foreach (var other in new[] { "HEAVY", "MIDDLE", "PROXY", "SMOKE", "STUN", "FLARE", "SCANNER", "MEDIKIT" }) Give(arena, other, Ground);
        var events = Press(arena, Ready(arena, kind));
        var moved = Assert.IsType<InventoryItemMoved>(events[0]);
        var item = arena.Battle.Items.Single(candidate => candidate.Id == moved.ItemId);
        Assert.Equal((type, Ground, Left, 4), (item.ItemType, moved.FromSlot, moved.ToSlot, moved.TimeUnitsSpent));
        Assert.Equal((Left, arena.Soldier.Id, (BattlePosition?)null), (item.Slot, item.OwnerUnitId, item.Tile));
        // An item without a fuse is only taken: nothing is primed, paid for or told, and in the hand it is ready.
        Assert.Equal(fused ? [new ItemPrimed(arena.Soldier.Id, item.Id, 0) { ByReadyKey = true }] : [], events.Skip(1));
        Assert.Equal(fused ? (0, 86) : (-1, 96), (item.FuseTimer, arena.Soldier.TimeUnits));
        Assert.Equal("battle.ready-item-in-hand", Refused(arena, Ready(arena, kind)).Code);
    }

    [Fact]
    public void ExplosiveGrenadesOfOneWeightAreLightAndHeavyAlike()
    {
        foreach (var kind in new[] { BattleReadyItem.LightGrenade, BattleReadyItem.HeavyGrenade })
        {
            var arena = Alone(more: static rules => rules.Replace("weight: 5", "weight: 3", StringComparison.Ordinal).Replace("weight: 9", "weight: 3", StringComparison.Ordinal));
            var grenade = Give(arena, "LIGHT", Pack);
            Press(arena, Ready(arena, kind));
            Assert.Equal(Left, grenade.Slot);
        }
    }

    [Fact]
    public void AKindThatIsNoneOfTheEightIsRefused()
    {
        var arena = Alone();
        Give(arena, "MEDIKIT", Pack);
        Assert.Equal("battle.ready-item-kind-unknown", Refused(arena, Ready(arena, (BattleReadyItem)8)).Code);
    }

    [Fact]
    public void TheHandsItemComesFirstThenAPrimedOneThenTheFirst()
    {
        var arena = Alone();
        var first = Give(arena, "LIGHT", Belt);
        var primed = Give(arena, "LIGHT", Belt, 1, fuse: 2);
        var later = Give(arena, "LIGHT", Ground, fuse: 0);
        // The first primed one, which stays primed as it was: the key only moves it.
        var moved = Assert.IsType<InventoryItemMoved>(Assert.Single(Press(arena, Ready(arena, BattleReadyItem.LightGrenade))));
        Assert.Equal((primed.Id, 2), (moved.ItemId, primed.FuseTimer));
        // It is in the hand: nothing is left to do, though the ground has a primed one.
        var ready = Refused(arena, Ready(arena, BattleReadyItem.LightGrenade));
        Assert.Equal(("battle.ready-item-in-hand", (string?)null), (ready.Code, ready.TextKey));
        arena.Battle.RemoveItem(primed);
        arena.Battle.RemoveItem(later);
        Press(arena, Ready(arena, BattleReadyItem.LightGrenade));
        Assert.Equal(Left, first.Slot);
    }

    [Fact]
    public void TheHandsUnprimedItemWinsOverAPrimedOneAndIsPrimedThere()
    {
        var arena = Alone();
        var primed = Give(arena, "LIGHT", Belt, fuse: 0);
        var held = Give(arena, "MIDDLE", Left);
        Assert.Equal([new ItemPrimed(arena.Soldier.Id, held.Id, 0) { ByReadyKey = true }], Press(arena, Ready(arena, BattleReadyItem.LightGrenade)));
        Assert.Equal((Belt, 0, 90), (primed.Slot, held.FuseTimer, arena.Soldier.TimeUnits));
    }

    // ---- the hand, the move and the fuse ----

    [Fact]
    public void TheKeyPutsTheHandsItemAwayTakesTheGrenadeAndPrimesIt()
    {
        var arena = Alone();
        var held = Give(arena, "SUPPLY", Left);
        var grenade = Give(arena, "LIGHT", Pack);
        var events = Press(arena, Ready(arena, BattleReadyItem.LightGrenade));
        Assert.Equal(
        [
            new InventoryItemMoved(arena.Soldier.Id, held.Id, Left, Belt, 0, 0, 3), new InventoryItemMoved(arena.Soldier.Id, grenade.Id, Pack, Left, 0, 0, 2),
            new ItemPrimed(arena.Soldier.Id, grenade.Id, 0) { ByReadyKey = true },
        ], events);
        Assert.Equal((Belt, Left, 0, 100 - 3 - 2 - 10), (held.Slot, grenade.Slot, grenade.FuseTimer, arena.Soldier.TimeUnits));
    }

    [Theory]
    [InlineData(2, 1)] // only the move
    [InlineData(1, 0)] // not even the move
    public void WhatWasDoneStaysWhenTheTimeUnitsEndAndTheMessageIsToldAfterIt(int timeUnits, int moves)
    {
        var arena = Alone();
        var grenade = Give(arena, "LIGHT", Pack);
        arena.Soldier.TimeUnits = timeUnits;
        if (moves == 0)
        {
            var refused = Refused(arena, Ready(arena, BattleReadyItem.LightGrenade));
            Assert.Equal(("battle.hand-key-not-enough-time-units", "STR_NOT_ENOUGH_TIME_UNITS"), (refused.Code, refused.TextKey));
            Assert.Equal(Pack, grenade.Slot);
            return;
        }
        var events = Press(arena, Ready(arena, BattleReadyItem.LightGrenade));
        Assert.Equal([new InventoryItemMoved(arena.Soldier.Id, grenade.Id, Pack, Left, 0, 0, 2), new HandKeyStopped(arena.Soldier.Id, "STR_NOT_ENOUGH_TIME_UNITS")], events);
        Assert.Equal((-1, 0), (grenade.FuseTimer, arena.Soldier.TimeUnits));
    }

    [Fact]
    public void AHandThatCannotBeEmptiedHasItsOwnItemPrimed()
    {
        // The reference goes on after each step: primeItem takes what the left hand holds then.
        var arena = Alone();
        var held = Give(arena, "SMOKE", Left);
        Give(arena, "SUPPLY", Belt);
        Give(arena, "SUPPLY", Belt, 1);
        var grenade = Give(arena, "LIGHT", Pack);
        var events = Press(arena, Ready(arena, BattleReadyItem.LightGrenade));
        Assert.Equal([new ItemPrimed(arena.Soldier.Id, held.Id, 0) { ByReadyKey = true }, new HandKeyStopped(arena.Soldier.Id, "STR_NOT_ENOUGH_TIME_UNITS")], events);
        Assert.Equal((Left, 0, Pack, -1), (held.Slot, held.FuseTimer, grenade.Slot, grenade.FuseTimer));
    }

    [Fact]
    public void AMoveThatCostsNothingIsNoAction()
    {
        // BattleActionCost::haveTU: without a cost between the sections the ground's item stays there.
        var arena = Alone(costs: false);
        var grenade = Give(arena, "LIGHT", Ground);
        Assert.Equal("battle.hand-key-not-enough-time-units", Refused(arena, Ready(arena, BattleReadyItem.LightGrenade)).Code);
        Assert.Equal(Ground, grenade.Slot);
    }

    [Fact]
    public void ClearingTheLeftHandTriesTheBeltThenTheBackPackAndNeverTheGround()
    {
        var arena = Alone();
        var clear = new ClearLeftHand(arena.Soldier.Id);
        var empty = Refused(arena, clear);
        Assert.Equal(("battle.left-hand-empty", (string?)null), (empty.Code, empty.TextKey));
        foreach (var (slot, x, cost) in new[] { (Belt, 0, 3), (Belt, 1, 3), (Pack, 0, 2) })
        {
            var held = Give(arena, "SUPPLY", Left);
            Assert.Equal(new InventoryItemMoved(arena.Soldier.Id, held.Id, Left, slot, x, 0, cost), Assert.Single(Press(arena, clear)));
        }
        var last = Give(arena, "SUPPLY", Left);
        Assert.Equal("STR_NOT_ENOUGH_TIME_UNITS", Refused(arena, clear).TextKey);
        Assert.Equal(Left, last.Slot);
    }

    [Fact]
    public void AShoulderComesBeforeTheBelt()
    {
        var arena = Alone(more: static rules => Replaced(rules, "costs: {STR_BELT: 3, STR_BACK_PACK: 2, STR_GROUND: 5, STR_RIGHT_HAND: 1}",
            "costs: {STR_BELT: 3, STR_BACK_PACK: 2, STR_GROUND: 5, STR_RIGHT_HAND: 1, STR_LEFT_LEG: 6, STR_LEFT_SHOULDER: 7}\n  - id: STR_LEFT_LEG\n    slots: [[0, 0]]\n    costs: {STR_RIGHT_HAND: 1, STR_LEFT_HAND: 1}\n  - id: STR_LEFT_SHOULDER\n    slots: [[0, 0]]\n    costs: {STR_RIGHT_HAND: 1, STR_LEFT_HAND: 1}"));
        var clear = new ClearLeftHand(arena.Soldier.Id);
        foreach (var slot in new[] { "STR_LEFT_SHOULDER", "STR_LEFT_LEG", Belt })
        {
            Give(arena, "SUPPLY", Left);
            Assert.Equal(slot, Assert.IsType<InventoryItemMoved>(Assert.Single(Press(arena, clear))).ToSlot);
        }
    }

    [Fact]
    public void TheKeysTakeAUnitOfTheSideOnTurnAlone()
    {
        var arena = Alone();
        foreach (var command in new IBattleCommand[] { new ReloadWeapon(arena.Alien.Id), new ReadyItem(arena.Alien.Id, BattleReadyItem.Medikit), new ClearLeftHand(arena.Alien.Id) })
            Assert.Equal(BattleSelectionReasons.UnitUnknown.Code, Refused(arena, command).Code);
    }
}
