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

    /// <summary>InventoryState::invMouseOver's name with the ammunition's, of what is researched.</summary>
    [Fact]
    public void AWeaponTellsTheNamesOfTheResearchedAmmunitionThatItNeeds()
    {
        const string Research = "research:\n  - {name: RES_GUN, cost: 1}\n  - {name: RES_CLIP, cost: 1}";
        var arena = Duel(gun: "requires: [RES_GUN]", clip: "requires: [RES_CLIP]\nnameAsAmmo: STR_WITH_CLIP", global: Research);
        Lay(arena, 7001, "GUN", "CLIP");
        Lay(arena, 7002, "GUN");
        Lay(arena, 7003, "CLIP");
        Assert.Equal((true, "STR_WITH_CLIP"), (Item(7001, "RES_GUN", "RES_CLIP").Researched, Assert.Single(Item(7001, "RES_GUN", "RES_CLIP").AmmoNames)));
        Assert.Empty(Item(7001, "RES_GUN").AmmoNames);
        Assert.Equal((false, 0), (Item(7001, "RES_CLIP").Researched, Item(7001, "RES_CLIP").AmmoNames.Count));
        // No weapon with ammunition, or none in it.
        Assert.Empty(Item(7002, "RES_GUN", "RES_CLIP").AmmoNames);
        Assert.Empty(Item(7003, "RES_GUN", "RES_CLIP").AmmoNames);
        // The slots that take none hold the weapon itself, whose own such name is not told.
        arena = Duel(gun: "nameAsAmmo: STR_WITH_GUN", clip: "nameAsAmmo: STR_WITH_CLIP");
        Lay(arena, 7001, "GUN", "CLIP");
        Assert.Equal(["STR_WITH_CLIP"], Item(7001).AmmoNames);
        // A clip without such a name adds none.
        arena = Duel();
        Lay(arena, 7001, "GUN", "CLIP");
        Assert.Empty(Item(7001).AmmoNames);

        BattleInventoryItemView Item(int id, params string[] researched) => View(arena, new(researched.Contains, false)).Ground.Single(item => item.ItemId == id);
    }

    /// <summary>What the pointer on an item shows of ammunition: a weapon's, by the slots that need some, a weapon's own rounds, and a clip's.</summary>
    [Fact]
    public void AnItemTellsTheRoundsThatThePointerShows()
    {
        const string Snap = "accuracySnap: 50\ntuSnap: 20\n";
        var arena = Duel(gun: Snap + "ammo: {0: {compatibleAmmo: [CLIP]}, 2: {compatibleAmmo: [GRENADE]}}");
        var gun = Lay(arena, 7001, "GUN", "CLIP", rounds: 5);
        Assert.Equal([new BattleInventoryAmmoView(8001, "CLIP", 5)], Item(arena, 7001).Ammo);
        // An empty slot between is passed over; the last holds something without rounds of its own to count.
        Lay(arena, 7002, "CLIP").AmmoQuantity = 3;
        gun.SetAmmoSlot(2, 7002);
        Assert.Equal([(8001, 5), (7002, 3)], Item(arena, 7001).Ammo!.Select(static ammo => (ammo.ItemId, ammo.Rounds)));
        Assert.Null(Item(arena, 7001).RoundsLeft);
        // A clip counts its own, unless it is empty and stays so.
        Assert.Equal((3, true), (Item(arena, 7002).RoundsLeft, Item(arena, 7002).Ammo is null));
        arena.Battle.FindItem(7002)!.AmmoQuantity = 0;
        Assert.Null(Item(arena, 7002).RoundsLeft);
        Assert.Null(Item(arena, Lay(arena, 7003, "GRENADE").Id).Ammo);
        // Nothing loaded shows nothing.
        Assert.Null(Item(arena, Lay(arena, 7004, "GUN").Id).Ammo);

        arena = Duel(clip: "isAmmoRechargeable: true");
        Lay(arena, 7001, "CLIP").AmmoQuantity = 0;
        Assert.Equal(0, Item(arena, 7001).RoundsLeft);

        // Rounds of its own, and those that never run dry.
        const string Own = "  - type: OWN\n    battleType: 1\n    clipSize: ";
        arena = Duel(more: static rules => Replaced(rules, "  - type: GUN\n    battleType", Own + "7\n  - type: GUN\n    battleType"));
        Lay(arena, 7001, "OWN");
        Assert.Equal([new BattleInventoryAmmoView(7001, "OWN", 7)], Item(arena, 7001).Ammo);
        arena = Duel(clip: "", more: static rules => Replaced(rules, "clipSize: 12", "clipSize: -1"));
        Lay(arena, 7001, "CLIP").AmmoQuantity = 1;
        Assert.Equal(255, Item(arena, 7001).RoundsLeft);

        static BattleInventoryItemView Item(Arena arena, int id) => View(arena).Ground.Single(item => item.ItemId == id);
    }

    /// <summary>InventoryState::calculateCurrentDamageTooltip.</summary>
    [Fact]
    public void TheDamageIsTheAmmunitionsWithTheUnitsBonusWhenTheArticlesAreOpen()
    {
        const string Articles = """
            research:
              - {name: RES_GUN, cost: 1}
              - {name: RES_CLIP, cost: 1}
            ufopaedia:
              - {id: GUN, type_id: 4, section: STR_WEAPONS, requires: [RES_GUN]}
              - {id: CLIP, type_id: 4, section: STR_WEAPONS, requires: [RES_CLIP]}
            """;
        BattleResearchGate both = new(static _ => true, false);
        var arena = Duel(gun: "power: 7", clip: "power: 40\ndamageAlter: {RandomType: 2}", global: Articles);
        Lay(arena, 7001, "GUN", "CLIP");
        Lay(arena, 7002, "GUN");
        Assert.Equal(new BattleInventoryDamageView((20, 60), false), Damage(7001, both));
        Assert.Equal(new BattleInventoryDamageView((20, 60), false), Damage(8001, both, carried: true));
        // Without its ammunition, or with an article closed, it is not known.
        Assert.Equal(new BattleInventoryDamageView(null, false), Damage(7002, both));
        Assert.Equal(new BattleInventoryDamageView(null, false), Damage(7001, new(static name => name == "RES_GUN", false)));
        Assert.Equal(new BattleInventoryDamageView(null, false), Damage(7001, new(static name => name == "RES_CLIP", false)));
        // What the unit neither has nor stands on, and another side's unit.
        Assert.Null(arena.Battle.InventoryDamage(both, BattleViewer.LocalPlayer, arena.Soldier.Id, 9999));
        Assert.Null(arena.Battle.InventoryDamage(both, BattleViewer.LocalPlayer, arena.Alien.Id, 7001));
        Assert.Null(arena.Battle.InventoryDamage(both, BattleViewer.LocalPlayer with { Faction = BattleFaction.Hostile }, arena.Soldier.Id, 7001));

        // Two dice are marked; the weapon's own power, never under nothing; the bonus is the unit's.
        arena = Duel(gun: "power: 7\nignoreAmmoPower: true", clip: "power: 40\ndamageAlter: {RandomType: 6}");
        Lay(arena, 7001, "GUN", "CLIP");
        Assert.Equal(new BattleInventoryDamageView((0, 14), true), Damage(7001, both));
        arena = Duel(clip: "power: -40\ndamageAlter: {RandomType: 3}\ndamageBonus: {strength: 1.0}");
        Lay(arena, 7001, "GUN", "CLIP");
        arena.Soldier.Stats = arena.Soldier.Stats with { Strength = 45 };
        Assert.Equal((5, 5), Damage(7001, both)!.Range);
        arena.Soldier.Stats = arena.Soldier.Stats with { Strength = 25 };
        Assert.Equal((0, 0), Damage(7001, both)!.Range);

        // A corpse has none, a psi amp its own whatever it holds.
        arena = Duel(grenade: "power: 9\ndamageAlter: {RandomType: 3}", more: static rules => Replaced(rules, "- type: GRENADE\n    battleType: 4", "- type: GRENADE\n    battleType: 9")
            .Replace("  - type: AMP\n    battleType: 9", "  - type: AMP\n    battleType: 11", StringComparison.Ordinal));
        Lay(arena, 7001, "AMP");
        Lay(arena, 7002, "GRENADE");
        Assert.Null(Damage(7001, both));
        Assert.Equal((9, 9), Damage(7002, both)!.Range);

        BattleInventoryDamageView? Damage(int id, BattleResearchGate research, bool carried = false)
        {
            if (carried) (arena.Battle.FindItem(id)!.OwnerUnitId, arena.Battle.FindItem(id)!.Slot) = (arena.Soldier.Id, "STR_BELT");
            return arena.Battle.InventoryDamage(research, BattleViewer.LocalPlayer, arena.Soldier.Id, id);
        }
    }

    /// <summary>InventoryState::updateStats: the psi values are shown by the soldier's own skill, or the strength once it can be told.</summary>
    [Fact]
    public void TheUnitsValuesComeWithWhetherItsPsiIsShown()
    {
        // The armor's bonus does not make the soldier one with a skill.
        Assert.Equal(new BattleInventoryStatsView(51, 52, 53, 54, 55, 56, false, false), Of(WithPsiSkill(0)));
        Assert.Equal(new BattleInventoryStatsView(51, 52, 53, 54, 55, 56, true, true), Of(WithPsiSkill(1)));
        Assert.Equal(new BattleInventoryStatsView(51, 52, 53, 54, 55, 56, false, true), Of(static snapshot => WithPsiSkill(0)(snapshot) with { Options = snapshot.Options! with { PsiStrengthEval = true } }));

        static BattleInventoryStatsView? Of(Func<CampaignSnapshot, CampaignSnapshot> adjust)
        {
            var arena = Duel(adjust: adjust);
            arena.Soldier.Stats = arena.Soldier.Stats with { Firing = 51, Throwing = 52, Melee = 53, Reactions = 54, PsiSkill = 55, PsiStrength = 56 };
            return View(arena).Stats;
        }
    }

    /// <summary>InventoryState::init's oxceInventoryShowUnitSlot: the places before the unit's, by the armors of the units before it, of the soldier's craft's.</summary>
    [Fact]
    public void TheUnitTellsItsPlaceInTheCraft()
    {
        var arena = Duel(more: static rules => Replaced(rules, "  - type: SHIP\n    battlescape", "  - type: SHIP\n    soldiers: 9\n    maxUnitsLimit: 7\n    battlescape"));
        Assert.Equal((1, 7), View(arena).Place);
        var mate = BattleAbortTests.Xcom(arena, 50, 12, 12);
        (mate.ArmorId, mate.Controller) = (arena.Soldier.ArmorId, arena.Soldier.Controller);
        mate.BindRules(arena.Rules);
        // The soldier and the alien come before it; no soldier has no craft.
        Assert.Equal((3, 99), arena.Battle.InventoryView(Everything, BattleViewer.LocalPlayer, mate.Id)!.Place);
        arena = Duel(soldierExtra: "    size: 1\n    spaceOccupied: 4\n");
        mate = BattleAbortTests.Xcom(arena, 50, 12, 12);
        (mate.ArmorId, mate.Controller) = (arena.Soldier.ArmorId, arena.Soldier.Controller);
        mate.BindRules(arena.Rules);
        Assert.Equal(6, arena.Battle.InventoryView(Everything, BattleViewer.LocalPlayer, mate.Id)!.Place.First);
        // In the defence of a base the crafts do not count.
        arena.Battle.MissionType = BattleSnapshot.BaseDefenseMission;
        Assert.Equal((1, 99), View(arena).Place);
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
        // The pointer names it, also without the marks.
        Assert.Equal(new BattleUnitNameView("", arena.Alien.UnitRule!.Race), Item().BodyName);
        arena.Alien.DisableIndicators = true;
        Assert.Null(Told());
        Assert.NotNull(Item().BodyName);
        (arena.Alien.DisableIndicators, arena.Alien.Status) = (false, BattleUnitStatus.Dead);
        Assert.Null(Told());
        Assert.Null(Item().BodyName);

        BattleInventoryItemView Item() => View(arena).Ground.Single(item => item.ItemId == body.Id);
        BattleInventoryBodyView? Told() => Item().Body;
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
