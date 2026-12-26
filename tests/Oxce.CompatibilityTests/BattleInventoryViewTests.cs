using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestTerrain;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>Phase 8 branch 4 S6: what the host tells the inventory's screen to draw and to find (<c>src/Battlescape/Inventory.cpp</c>, <c>src/Savegame/BattleItem.cpp</c>).</summary>
public sealed class BattleInventoryViewTests
{
    private static readonly BattleResearchGate Everything = new(static _ => true, false);

    private static BattleInventoryView View(Arena arena, BattleResearchGate? research = null) => arena.Battle.InventoryView(research ?? Everything, BattleViewer.LocalPlayer, arena.Soldier.Id)!;

    private static BattleItem Lay(Arena arena, int id, string type, string? clip = null, int rounds = 12)
    {
        var item = BattleState.ConstructItem(arena.Rules, id, type);
        item.Slot = "STR_GROUND";
        arena.Battle.AddItem(item);
        arena.Battle.AddToTile(item, arena.Soldier.Position!.Value);
        if (clip is not null)
        {
            var ammo = BattleState.ConstructItem(arena.Rules, id + 1000, clip);
            ammo.AmmoQuantity = rounds;
            arena.Battle.AddItem(ammo);
            item.SetAmmoSlot(0, ammo.Id);
        }
        return item;
    }

    [Fact]
    public void AnItemTellsWhatEachSectionCosts()
    {
        var arena = Duel(gun: "inventoryMoveCost: {basePercent: 200}", more: BattleInventoryTests.WithCosts);
        var gun = arena.Battle.InventoryOf(arena.Soldier).Single(static item => item.ItemType == "GUN");
        var carried = View(arena).Carried.Single(item => item.ItemId == gun.Id);
        Assert.Equal("STR_RIGHT_HAND", carried.Slot);
        // Twice the table's, but to the ground as it is; nothing within a section.
        Assert.Equal([("STR_BACK_PACK", 12), ("STR_BELT", 6), ("STR_GROUND", 5), ("STR_LEFT_HAND", 2), ("STR_RIGHT_HAND", 0)],
            carried.MoveCosts.Select(static cost => (cost.Key, cost.Value)).Order());
        // The percentage is the item's own, which a script may have set.
        gun.InventoryMoveCostPercent = 300;
        var other = GunFor(arena.Battle, arena.Soldier);
        other.InventoryMoveCostPercent = 100;
        Assert.Equal([9, 3], new[] { gun, other }.Select(held => View(arena).Carried.Single(item => item.ItemId == held.Id).MoveCosts["STR_BELT"]));
        // One that the mod's table leaves out is not told.
        var bare = Duel();
        gun = GunFor(bare.Battle, bare.Soldier);
        Assert.Equal(["STR_RIGHT_HAND"], View(bare).Carried.Single(item => item.ItemId == gun.Id).MoveCosts.Keys);
    }

    [Fact]
    public void TheWeightCountsTheArmorAndLoadedClipsButNotTheHeldItem()
    {
        var arena = Duel(gun: "invWidth: 1", soldierExtra: "    weight: 5\n");
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToArray()) arena.Battle.RemoveItem(item);
        var gun = GunFor(arena.Battle, arena.Soldier);
        var view = View(arena);
        Assert.Equal((5, arena.Soldier.Stats.Strength, 2), (view.ArmorWeight, view.Strength, Assert.Single(view.Carried).Weight));
        Assert.Equal((7, 5), (view.CarriedWeight(), view.CarriedWeight(gun.Id)));
        // The first question to a battle that was just loaded.
        var restored = CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new SplitMix64RandomSource(3), TerrainFiles(Terrain), scriptTags: arena.Campaign.ScriptTags);
        Assert.Equal(5, Battle(restored).InventoryView(Everything, BattleViewer.LocalPlayer, arena.Soldier.Id)!.ArmorWeight);
        // An armor that carries for the unit makes it no lighter than nothing.
        Assert.Equal(0, (view with { ArmorWeight = -9 }).CarriedWeight());
    }

    [Fact]
    public void AnUnknownItemIsAnArtifactAndItsCategoriesAreFoundOnlyWithItsArticleOpen()
    {
        var arena = Duel(gun: "name: STR_THE_GUN\nrequires: [RES_ONE, RES_TWO]\ncategories: [CAT_GUNS, CAT_LONG]", clip: "categories: [CAT_CLIPS]", grenade: "categories: [CAT_BOMBS]", global: """
            research:
              - {name: RES_ONE, cost: 1}
              - {name: RES_TWO, cost: 1}
              - {name: RES_READ, cost: 1}
            ufopaedia:
              - {id: GUN, type_id: 4, section: STR_WEAPONS, requires: [RES_READ]}
              - {id: CLIP, type_id: 4, section: STR_WEAPONS}
            """);
        Lay(arena, 7001, "GUN", "CLIP");
        Lay(arena, 7002, "CLIP");
        Lay(arena, 7003, "GRENADE");
        Assert.Equal("STR_ALIEN_ARTIFACT", Item(7001).Name);
        Assert.Equal("STR_ALIEN_ARTIFACT", Item(7001, "RES_ONE").Name);
        Assert.Equal("STR_THE_GUN", Item(7001, "RES_ONE", "RES_TWO").Name);
        Assert.Equal("STR_THE_GUN", View(arena, new(static _ => false, true)).Ground.Single(static item => item.ItemId == 7001).Name);
        // The categories go by the article alone, with those of the ammunition in it.
        Assert.Empty(Item(7001, "RES_ONE", "RES_TWO").SearchNames);
        Assert.Equal(["CAT_GUNS", "CAT_LONG", "CAT_CLIPS"], Item(7001, "RES_READ").SearchNames);
        // A clip holds itself; its article is open from the start. A grenade has none.
        Assert.Equal(["CAT_CLIPS"], Item(7002).SearchNames);
        Assert.Empty(Item(7003, "RES_READ").SearchNames);

        BattleInventoryItemView Item(int id, params string[] researched) => View(arena, new(researched.Contains, false)).Ground.Single(item => item.ItemId == id);
    }

    [Fact]
    public void AMedikitTellsWhatItHasLeft()
    {
        var arena = Duel();
        var kit = Lay(arena, 7001, "GRENADE");
        (kit.HealQuantity, kit.PainKillerQuantity, kit.StimulantQuantity) = (4, 3, 2);
        var told = View(arena).Ground.Single(static item => item.ItemId == 7001);
        Assert.Equal((4, 3, 2), (told.HealQuantity, told.PainKillerQuantity, told.StimulantQuantity));
    }

    [Fact]
    public void EqualItemsOnTheGroundTellTheFirstOfTheirPile()
    {
        var arena = Duel();
        Lay(arena, 7001, "GUN", "CLIP");
        Lay(arena, 7002, "GRENADE");
        Lay(arena, 7003, "GUN", "CLIP", rounds: 3);
        Lay(arena, 7004, "GUN", "CLIP");
        Lay(arena, 7005, "GUN");
        Lay(arena, 7006, "GUN", "CLIP", rounds: 3);
        var primed = Lay(arena, 7007, "GRENADE");
        primed.FuseTimer = 0;
        primed.FuseEnabled = true;
        Lay(arena, 7008, "GRENADE");
        var ground = View(arena).Ground;
        Assert.Equal([(7001, 7001), (7002, 7002), (7003, 7003), (7004, 7001), (7005, 7005), (7006, 7003), (7007, 7007), (7008, 7002)],
            ground.Where(static item => item.ItemId > 7000).Select(static item => (item.ItemId, item.StackItemId)));
        Assert.Equal([7007], ground.Where(static item => item.FuseEnabled).Select(static item => item.ItemId));
        // What is primed lies on no pile.
        Assert.Equal([7007], ground.Where(static item => !item.Stackable).Select(static item => item.ItemId));
        // A carried item tells the pile that it could be put on.
        var clip = arena.Battle.Items.Single(static item => item.Id == 8001).AmmoQuantity;
        var gun = arena.Battle.InventoryOf(arena.Soldier).Single(static item => item.ItemType == "GUN");
        arena.Battle.FindItem(gun.AmmoSlots[0]!.Value)!.AmmoQuantity = clip;
        Assert.Equal(7001, Carried());
        arena.Battle.FindItem(gun.AmmoSlots[0]!.Value)!.AmmoQuantity = clip - 1;
        Assert.Equal(0, Carried());

        int Carried() => View(arena).Carried.Single(item => item.ItemId == gun.Id).StackItemId;
    }

    /// <summary><c>BattleItem::haveAnyAmmo</c>, by which the unload button passes over a built-in weapon: what a slot holds does not decide it.</summary>
    [Fact]
    public void AnItemHasAmmunitionByWhatItsShotsTakeOrWhenItTakesNone()
    {
        const string Snap = "accuracySnap: 50\ntuSnap: 20\n";
        Assert.True(Told(Snap, "", "CLIP", 12));
        Assert.False(Told(Snap, "", null, 0));
        // A spent clip counts only when it can be recharged.
        Assert.False(Told(Snap, "", "CLIP", 0));
        Assert.True(Told(Snap, "isAmmoRechargeable: true", "CLIP", 0));
        // A slot that no shot uses does not count, and a shot that feeds itself does without a clip.
        const string Slots = "ammo: {1: {compatibleAmmo: [CLIP]}}\nconfAimed: {ammoSlot: 1}\nconfAuto: {ammoSlot: 1}\nconfSnap: ";
        Assert.False(Told(Snap + Slots + "{ammoSlot: 1}", "", "CLIP", 12));
        Assert.True(Told(Snap + Slots + "{ammoSlot: -1}", "", null, 0));
        var arena = Duel();
        Lay(arena, 7001, "GRENADE");
        Assert.True(View(arena).Ground.Single(static item => item.ItemId == 7001).HasAnyAmmo);

        static bool Told(string gun, string clip, string? loaded, int rounds)
        {
            var arena = Duel(gun: gun.TrimEnd(), clip: clip);
            Lay(arena, 7001, "GUN", loaded, rounds);
            return View(arena).Ground.Single(static item => item.ItemId == 7001).HasAnyAmmo;
        }
    }

    [Fact]
    public void AFuseIsThePlayersToSetWhileItIsOffHasAPriceAndIsNotSetAtOnce()
    {
        Assert.True(Settable("fuseType: -1", 50, -1));
        Assert.False(Settable("fuseType: -1", 50, 0));
        Assert.False(Settable("fuseType: -1", 0, -1));
        Assert.False(Settable("fuseType: 3", 50, -1));
        Assert.False(Settable("fuseType: -1", 50, -1, instant: true));

        static bool Settable(string fuse, int cost, int timer, bool instant = false)
        {
            var arena = Duel(grenade: $"{fuse}\ntuPrime: {cost}");
            arena.Battle.Options = arena.Battle.Options with { InstantPrime = instant };
            Lay(arena, 7001, "GRENADE").FuseTimer = timer;
            return View(arena).Ground.Single(static item => item.ItemId == 7001).FuseSettable;
        }
    }

    [Fact]
    public void TheBodyOfAnUnconsciousUnitTellsItsStateUntilAScriptTurnsTheMarksOff()
    {
        var arena = Duel(alienExtra: "    recovery: {health: {flatOne: -5}}\n");
        arena.Alien.StunLevel = 150;
        arena.Battle.CheckForCasualties(null, default);
        arena.Battle.RunStates();
        var body = arena.Battle.Items.Single(item => item.CorpseUnitId == arena.Alien.Id);
        arena.Battle.AddToTile(body, arena.Soldier.Position!.Value);
        Assert.Equal(new BattleInventoryBodyView(false, 0, true), Told());
        arena.Alien.SetFatalWounds(BattleUnit.BodyPartTorso, 3);
        arena.Alien.Fire = 2;
        Assert.Equal(new BattleInventoryBodyView(true, 3, true), Told());
        arena.Alien.DisableIndicators = true;
        Assert.Null(Told());
        (arena.Alien.DisableIndicators, arena.Alien.Status) = (false, BattleUnitStatus.Dead);
        Assert.Null(Told());

        BattleInventoryBodyView? Told() => View(arena).Ground.Single(item => item.ItemId == body.Id).Body;
    }

    /// <summary>Before the first turn the side knows no floor, so that the battle's own values leave out what lies on it.</summary>
    [Fact]
    public void TheScriptsValuesOfWhatLiesOnTheGroundComeWithTheView()
    {
        var arena = BattlePresentationScriptTests.Scripted([("I", "recolorItemSprite", "var ptr RuleItem r; item.getRuleItem r; var int v; item.getAmmoQuantity v; add new_pixel v; return new_pixel;")]);
        var item = Lay(arena, 7001, "I");
        item.AmmoQuantity = 3;
        var tile = arena.Map.TileIndex(arena.Soldier.Position!.Value);
        arena.Map.SetDiscovered(tile, BattleTilePart.Floor, false, BattleFaction.Player);
        Assert.DoesNotContain(arena.Battle.ScriptValuesView(BattleViewer.LocalPlayer)!.Items, static values => values.ItemId == 7001);
        var told = View(arena).ItemScripts!;
        Assert.Contains(3, told.Items.Single(static values => values.ItemId == 7001).Values);
        Assert.Empty(told.Battle);
        // Those carried too, which the client's own values do not follow while the inventory is open.
        Assert.All(arena.Battle.InventoryOf(arena.Soldier), carried => Assert.Contains(told.Items, values => values.ItemId == carried.Id));
        Assert.NotEmpty(arena.Battle.InventoryOf(arena.Soldier));
        // Without scripts there are none.
        Assert.Null(View(Duel()).ItemScripts);
    }
}
