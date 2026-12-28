using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.TestSupport;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 4 S4: the inventory's flows for a whole unit. <c>InventoryState::onClearInventory</c>, <c>onAutoequip</c>, <c>_createInventoryTemplate</c>, <c>_applyInventoryTemplate</c> and
/// <c>edtSoldierChange</c> (<c>src/Battlescape/InventoryState.cpp</c>), with <c>TileEngine::itemDropInventory</c> and <c>BattlescapeGenerator::autoEquip</c>. A soldier without items stands on an
/// empty tile before the first turn; each test hands out what it needs. The belt has two cells, the back pack one.
/// </summary>
public sealed partial class BattleInventoryLayoutTests
{
    private const string Ground = "STR_GROUND";
    private const string Right = "STR_RIGHT_HAND";
    private const string Left = "STR_LEFT_HAND";
    private const string Belt = "STR_BELT";
    private const string Pack = "STR_BACK_PACK";

    private const string Items = """

          - type: OTHER_CLIP
            battleType: 2
            clipSize: 5
            weight: 1
          - type: FIXED_GUN
            battleType: 1
            compatibleAmmo: [CLIP, OTHER_CLIP]
            fixedWeapon: true
            weight: 1
          - type: TWIN
            battleType: 1
            weight: 1
            ammo:
              0: {compatibleAmmo: [CLIP, OTHER_CLIP]}
              1: {compatibleAmmo: [CLIP, BOLT]}
          - type: FIXED_CLIP
            battleType: 2
            clipSize: 5
            fixedWeapon: true
            weight: 1
          - type: FED
            battleType: 1
            compatibleAmmo: [CLIP, FIXED_CLIP]
            weight: 1
          - type: BOLT
            battleType: 2
            clipSize: 5
            weight: 1
          - type: WIDE
            battleType: 0
            ignoreInCraftEquip: false
            invWidth: 2
            weight: 1
          - type: BELT_ONLY
            ignoreInCraftEquip: false
            supportedInventorySections: [STR_BELT]
            weight: 1
          - type: SMOKE
            battleType: 4
            damageType: 9
            weight: 1
            costUnprime: {time: 5}
          - type: STICKY
            battleType: 4
            weight: 1
            costUnprime: {time: 0}
          - type: FIXED_FUSE
            battleType: 4
            fuseType: 3
            weight: 1
          - type: MINE
            battleType: 5
            weight: 1
          - type: FLARE
            battleType: 10
            weight: 1
          - type: HEAVY
            battleType: 1
            clipSize: -1
            weight: 9
          - type: SPAWNED
            ignoreInCraftEquip: true
            weight: 1
        """;

    private static readonly string LayoutRules = Replaced(Replaced(Rules, "    compatibleAmmo: [CLIP]\n    weight: 1", "    compatibleAmmo: [CLIP, OTHER_CLIP]\n    weight: 1"),
        "  - type: AMP\n    battleType: 9", "  - type: AMP\n    battleType: 9" + Items.ReplaceLineEndings("\n"));

    private sealed record World(CampaignState Campaign, BattleState Battle, BattleUnit Soldier)
    {
        public BattlePosition Tile => BattleState.TileOf(Soldier)!.Value;

        public BattleItem Carry(string type, string slot, int x = 0, BattleItem? ammo = null) => Put(type, item =>
        {
            (item.OwnerUnitId, item.Slot, item.SlotX) = (Soldier.Id, slot, x);
            item.ArrivalOrder = Battle.NextArrival();
        }, ammo);

        public BattleItem Lay(string type, BattleItem? ammo = null) => Put(type, item =>
        {
            item.Slot = Ground;
            Battle.AddToTile(item, Tile);
        }, ammo);

        /// <summary>An item that is to be loaded.</summary>
        public BattleItem Loose(string type) => Put(type, static item => item.IsAmmo = true, null);

        private BattleItem Put(string type, Action<BattleItem> place, BattleItem? ammo)
        {
            var item = BattleState.ConstructItem(Campaign.Content.RuntimeRules, Battle.TakeItemId(), type);
            Battle.AddItem(item);
            place(item);
            if (ammo is not null) item.SetAmmoSlot(0, ammo.Id);
            return item;
        }

        public IReadOnlyList<SoldierLayoutItem>? Copy(BattleViewer? viewer = null) => Campaign.GetQuery<IBattleInventoryQuery>()!.QueryInventoryLayout(viewer ?? BattleViewer.LocalPlayer, Soldier.Id);

        public TEvent Run<TEvent>(IBattleCommand command)
        {
            var events = Campaign.Execute(command).Events;
            Assert.Equal("", events.OfType<CampaignActionBlocked>().SingleOrDefault()?.Code ?? "");
            return Assert.IsType<TEvent>(Assert.Single(Actions(events)));
        }

        public bool Missing(params SoldierLayoutItem[] layout) => Run<InventoryLayoutApplied>(new ApplyInventoryLayout(Soldier.Id, layout)).ItemsMissing;

        public string Everything() => string.Join("; ", Battle.Items.Select(static item =>
            $"{item.Id} {item.ItemType} {item.OwnerUnitId} {item.Slot} {item.SlotX},{item.SlotY} {item.Tile} {item.FuseTimer} {item.ArrivalOrder} {string.Join(",", item.AmmoSlots)}"));
    }

    private static World Open(bool firstTurn = false, Func<CampaignOptions, CampaignOptions>? options = null, string? rules = null)
    {
        var (campaign, _) = Requested(rules ?? LayoutRules, "UFO_SUITED", adjust: snapshot => snapshot with { Options = options?.Invoke(snapshot.Options!) ?? snapshot.Options });
        Started(campaign);
        campaign.Execute(new BeginBriefing("T", "C"));
        Assert.IsType<BriefingConfirmed>(Assert.Single(campaign.Execute(new ConfirmBriefing()).Events));
        var battle = Battle(campaign);
        var soldier = battle.Units.Single(static unit => unit.Faction == BattleFaction.Player);
        if (firstTurn) Assert.IsType<BattleFirstTurnStarted>(Assert.Single(campaign.Execute(new StartFirstTurn()).Events));
        foreach (var item in battle.Items.Where(static item => !item.IsSpecialWeapon).ToList()) battle.RemoveItem(item);
        return new World(campaign, battle, soldier);
    }

    private static SoldierLayoutItem Entry(string type, string slot, int x = 0, string ammo = "", int fuse = -1, bool isFixed = false) => new(type, slot, x, 0, [ammo, "", "", ""], fuse, isFixed);

    private static (string Slot, int X, int? Owner, BattlePosition? Tile) Place(BattleItem item) => (item.Slot, item.SlotX, item.OwnerUnitId, item.Tile);

    // ---- clearing ----

    [Fact]
    public void ClearingPutsAllButTheFixedItemsDownWithTheFusesOffThatCanBe()
    {
        var world = Open();
        var lying = world.Lay("CLIP");
        var weapon = world.Carry("FIXED_GUN", Right, ammo: world.Loose("CLIP"));
        var smoke = world.Carry("SMOKE", Belt);
        var sticky = world.Carry("STICKY", Belt, 1);
        smoke.SetFuseTimer(2, smoke.BattleRule);
        sticky.SetFuseTimer(2, sticky.BattleRule);
        var revision = world.Battle.Revision;
        Assert.Equal(new InventoryCleared(world.Soldier.Id), world.Run<InventoryCleared>(new ClearInventory(world.Soldier.Id)));
        Assert.Equal([lying.Id, smoke.Id, sticky.Id], world.Battle.ItemsOnTile(world.Tile).Select(static item => item.Id));
        // Only a fuse with a time cost to unprime it is switched off.
        Assert.Equal((-1, 2), (smoke.FuseTimer, sticky.FuseTimer));
        Assert.Equal([weapon], world.Battle.InventoryOf(world.Soldier));
        Assert.NotNull(weapon.AmmoSlots[0]);
        Assert.NotEqual(revision, world.Battle.Revision);
    }

    // ---- the automatic equipment ----

    [Fact]
    public void TheAutomaticEquipmentAddsToWhatTheUnitCarriesWhateverItsLayoutAndTheOptionSay()
    {
        var world = Open(options: static options => options with { DisableAutoEquip = true });
        Assert.True(world.Campaign.ChangeSoldier(world.Soldier.SoldierId!.Value, static state => state with { EquipmentLayout = [Entry("GRENADE", Belt)] }));
        world.Soldier.Stats = world.Soldier.Stats with { Strength = 50 };
        var held = world.Carry("STICKY", Pack);
        var clip = world.Lay("CLIP");
        var gun = world.Lay("GUN", world.Loose("CLIP"));
        Assert.Equal(new InventoryAutoEquipped(world.Soldier.Id), world.Run<InventoryAutoEquipped>(new AutoEquipInventory(world.Soldier.Id)));
        Assert.Equal((Right, 0, (int?)world.Soldier.Id, (BattlePosition?)null), Place(gun));
        Assert.Equal((Belt, 0, (int?)world.Soldier.Id, (BattlePosition?)null), Place(clip));
        // What it takes joins the end of its inventory, in the order it takes it.
        Assert.Equal([held.Id, gun.Id, clip.Id], world.Battle.OrderedInventoryOf(world.Soldier).Select(static item => item.Id));
    }

    [Theory]
    [InlineData(0, false, false, false)]
    [InlineData(1, true, false, false)]
    [InlineData(2, true, true, false)]
    [InlineData(3, true, true, true)]
    public void TheAutomaticEquipmentPrimesTheGrenadesOfThePlayersOption(int option, bool smoke, bool other, bool mine)
    {
        var world = Open(options: options => options with { PreprimeGrenades = option });
        BattleItem[] items = [world.Carry("SMOKE", Left), world.Carry("STICKY", Belt), world.Carry("MINE", Belt, 1)];
        world.Run<InventoryAutoEquipped>(new AutoEquipInventory(world.Soldier.Id));
        Assert.Equal([smoke ? 0 : -1, other ? 0 : -1, mine ? 0 : -1], items.Select(static item => item.FuseTimer));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(15, true)]
    public void AFlareIsTakenOnlyInTheDark(int shade, bool taken)
    {
        var world = Open();
        world.Soldier.Stats = world.Soldier.Stats with { Strength = 50 };
        world.Battle.GlobalShade = shade;
        var flare = world.Lay("FLARE");
        world.Run<InventoryAutoEquipped>(new AutoEquipInventory(world.Soldier.Id));
        Assert.Equal(taken, flare.OwnerUnitId is not null);
    }

    [Theory]
    [InlineData("GUN")]
    [InlineData("FIXED_GUN")]
    public void AClipThatTheAutomaticEquipmentLoadsIsNotCarriedToo(string weapon)
    {
        var world = Open();
        world.Soldier.Stats = world.Soldier.Stats with { Strength = 50 };
        var gun = world.Carry(weapon, Right);
        var clip = world.Lay("CLIP");
        world.Run<InventoryAutoEquipped>(new AutoEquipInventory(world.Soldier.Id));
        Assert.Equal(((int?)clip.Id, true), (gun.AmmoSlots[0], clip.IsAmmo));
        Assert.Equal(("", 0, (int?)null, (BattlePosition?)null), Place(clip));
        Assert.Equal([gun], world.Battle.InventoryOf(world.Soldier));
        // The second is carried and not loaded.
        var second = world.Lay("CLIP");
        world.Run<InventoryAutoEquipped>(new AutoEquipInventory(world.Soldier.Id));
        Assert.Equal((clip.Id, false), (gun.AmmoSlots[0], second.IsAmmo));
        Assert.Equal((int?)world.Soldier.Id, second.OwnerUnitId);
        world.Run<InventoryCleared>(new ClearInventory(world.Soldier.Id));
        Assert.Equal(("", (BattlePosition?)null, Ground), (clip.Slot, clip.Tile, second.Slot));
    }

    [Fact]
    public void OfTwoClipsOneIsLoadedAndOneCarried()
    {
        var world = Open();
        world.Soldier.Stats = world.Soldier.Stats with { Strength = 50 };
        var gun = world.Carry("GUN", Right);
        BattleItem[] clips = [world.Lay("CLIP"), world.Lay("CLIP")];
        world.Run<InventoryAutoEquipped>(new AutoEquipInventory(world.Soldier.Id));
        Assert.Equal(clips[0].Id, gun.AmmoSlots[0]);
        Assert.Equal((null, (int?)world.Soldier.Id), (clips[0].OwnerUnitId, clips[1].OwnerUnitId));
        Assert.False(clips[1].IsAmmo);
    }

    [Fact]
    public void AnEmptyWeaponIsLoadedWithTheFirstClipAndTheBetterOneIsCarried()
    {
        var world = Open();
        world.Soldier.Stats = world.Soldier.Stats with { Strength = 50 };
        var gun = world.Carry("GUN", Right);
        var carried = world.Carry("CLIP", Belt);
        // The soldier has a CLIP already, so the other scores higher; the try loads the first that fits all the same.
        var (clip, other) = (world.Lay("CLIP"), world.Lay("OTHER_CLIP"));
        world.Run<InventoryAutoEquipped>(new AutoEquipInventory(world.Soldier.Id));
        Assert.Equal(((int?)clip.Id, true, false), (gun.AmmoSlots[0], clip.IsAmmo, other.IsAmmo));
        Assert.Equal(("", 0, (int?)null, (BattlePosition?)null), Place(clip));
        Assert.Equal([gun.Id, carried.Id, other.Id], world.Battle.OrderedInventoryOf(world.Soldier).Select(static item => item.Id));
    }

    /// <summary><c>autoEquip</c> for the world's soldier and a weaker one beside it, which holds what <paramref name="held"/> names.</summary>
    private static (BattleUnit Weaker, BattleItem? Held) EquipBoth(World world, string? held)
    {
        var rules = world.Campaign.Content.RuntimeRules;
        world.Soldier.Stats = world.Soldier.Stats with { Strength = 50 };
        var weaker = new BattleUnit(900, BattleFaction.Player, BattleController.Human(0))
        {
            SoldierId = 900,
            Stats = world.Soldier.Stats with { Strength = 40 },
            ArmorId = world.Soldier.ArmorId,
            ArmorSize = 1,
            UnitType = world.Soldier.UnitType,
            Health = 100,
        };
        world.Battle.AddUnit(weaker);
        weaker.BindRules(rules);
        var weapon = held is null ? null : world.Loose(held);
        if (weapon is not null) (weapon.IsAmmo, weapon.OwnerUnitId, weapon.Slot) = (false, weaker.Id, Right);
        AutomaticEquipment.Equip(world.Battle, new UnitEquipment(world.Battle, rules, new SplitMix64RandomSource(1)), rules, [weaker, world.Soldier], [.. world.Battle.ItemsOnTile(world.Tile)],
            worldShade: 0, allowAutoLoadout: true, preprimeGrenades: 0);
        return (weaker, weapon);
    }

    [Fact]
    public void TheStrongestSoldiersEmptyWeaponsAreAllLoadedBeforeTheNextSoldiersTurn()
    {
        var world = Open();
        var (right, left) = (world.Carry("GUN", Right), world.Carry("GUN", Left));
        BattleItem[] clips = [world.Lay("CLIP"), world.Lay("CLIP")];
        var (_, held) = EquipBoth(world, "GUN");
        Assert.Equal((clips[0].Id, clips[1].Id, null), (right.AmmoSlots[0], left.AmmoSlots[0], held!.AmmoSlots[0]));
    }

    [Fact]
    public void AClipThatIsLoadedIsTheSoldiersItemOfThePass()
    {
        var world = Open();
        var gun = world.Carry("GUN", Right);
        var (clip, grenade) = (world.Lay("CLIP"), world.Lay("GRENADE"));
        var (weaker, _) = EquipBoth(world, null);
        Assert.Equal(((int?)clip.Id, (int?)weaker.Id), (gun.AmmoSlots[0], grenade.OwnerUnitId));
    }

    [Fact]
    public void ASoldierGoesOnAfterAClipThatItCouldNotCarryTwice()
    {
        var world = Open(rules: LayoutRules.Replace("  - type: BOLT\n    battleType: 2\n    clipSize: 5\n    weight: 1", "  - type: BOLT\n    battleType: 2\n    clipSize: 5\n    weight: 7", StringComparison.Ordinal)
            .Replace("compatibleAmmo: [CLIP, FIXED_CLIP]", "compatibleAmmo: [BOLT]", StringComparison.Ordinal));
        var gun = world.Carry("FED", Right);
        var (bolt, smoke) = (world.Lay("BOLT"), world.Lay("SMOKE"));
        Assert.Equal((7, 1), (bolt.Rule.Weight, smoke.Rule.Weight));
        // Enough for the weapon, the ammunition and the grenade, not for the ammunition a second time.
        world.Soldier.Stats = world.Soldier.Stats with { Strength = 9 };
        world.Run<InventoryAutoEquipped>(new AutoEquipInventory(world.Soldier.Id));
        Assert.Equal(((int?)bolt.Id, (int?)world.Soldier.Id), (gun.AmmoSlots[0], smoke.OwnerUnitId));
    }

    [Fact]
    public void ANewBattleLoadsAnArmorsEmptyWeaponWithOneClipAndCarriesTheOther()
    {
        var rules = Replaced(LayoutRules, "    builtInWeapons: [GUN, CLIP, GRENADE]\n", "    builtInWeapons: [FIXED_GUN]\n");
        var (campaign, _) = Requested(rules, "UFO_SUITED", items: new Dictionary<string, int> { ["CLIP"] = 2 });
        Started(campaign);
        var battle = Battle(campaign);
        var soldier = battle.Units.Single(static unit => unit.Faction == BattleFaction.Player);
        var gun = battle.Items.Single(static item => item.ItemType == "FIXED_GUN");
        var clips = battle.Items.Where(static item => item.ItemType == "CLIP").ToArray();
        Assert.Equal((Right, (int?)soldier.Id, (int?)clips[0].Id), (gun.Slot, gun.OwnerUnitId, gun.AmmoSlots[0]));
        Assert.Equal((2, "", 0, null, null), (clips.Length, clips[0].Slot, clips[0].SlotX, clips[0].OwnerUnitId, clips[0].Tile));
        Assert.Equal((Pack, (int?)soldier.Id, true, false), (clips[1].Slot, clips[1].OwnerUnitId, clips[0].IsAmmo, clips[1].IsAmmo));
    }

    [Fact]
    public void ASectionWithoutAMoveCostToAHandCountsAsNoneForTheAutomaticEquipment()
    {
        var world = Open(rules: Replaced(LayoutRules, "costs: {STR_RIGHT_HAND: 8, STR_LEFT_HAND: 2}", "costs: {STR_LEFT_HAND: 2}"));
        world.Soldier.Stats = world.Soldier.Stats with { Strength = 50 };
        var grenade = world.Lay("GRENADE");
        world.Run<InventoryAutoEquipped>(new AutoEquipInventory(world.Soldier.Id));
        Assert.Equal((Pack, 0, (int?)world.Soldier.Id, (BattlePosition?)null), Place(grenade));
    }

    [Fact]
    public void AUnitThatIsNoSoldierTakesNothing()
    {
        var arena = Duel();
        arena.Battle.Phase = BattlePhase.Inventory;
        var unit = BattleAbortTests.Xcom(arena, 50, 12, 12);
        unit.ArmorId = arena.Soldier.ArmorId;
        unit.BindRules(arena.Rules);
        unit.Stats = unit.Stats with { Strength = 50 };
        var item = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "GRENADE");
        arena.Battle.AddItem(item);
        item.Slot = Ground;
        arena.Battle.AddToTile(item, BattleState.TileOf(unit)!.Value);
        Assert.Contains(arena.Campaign.Execute(new AutoEquipInventory(unit.Id)).Events, raised => raised is InventoryAutoEquipped);
        Assert.Equal((Ground, null), (item.Slot, item.OwnerUnitId));
    }

    // ---- the copied layout ----

    [Fact]
    public void ACopyNamesWhatIsCarriedAndAppliedItUndoesTheChanges()
    {
        var world = Open();
        world.Carry("FIXED_GUN", Belt, 1);
        var gun = world.Carry("GUN", Right, ammo: world.Loose("CLIP"));
        var grenade = world.Carry("SMOKE", Belt);
        world.Carry("SPAWNED", Pack);
        grenade.SetFuseTimer(4, grenade.BattleRule);
        var copy = world.Copy()!;
        // The fixed weapon holds no ammunition, and the other may not go on a craft.
        Assert.Equal([("GUN", Right, 0, "CLIP", -1, false), ("SMOKE", Belt, 0, "", 4, false)],
            copy.Select(static entry => (entry.ItemType, entry.Slot, entry.SlotX, entry.AmmoItems[0], entry.FuseTimer, entry.Fixed)));
        world.Run<InventoryCleared>(new ClearInventory(world.Soldier.Id));
        Assert.Equal(-1, grenade.FuseTimer);
        Assert.False(world.Missing([.. copy]));
        Assert.Equal((Right, 0, (int?)world.Soldier.Id, (BattlePosition?)null), Place(gun));
        Assert.Equal((Belt, 0, (int?)world.Soldier.Id, (BattlePosition?)null), Place(grenade));
        Assert.Equal((4, true), (grenade.FuseTimer, grenade.FuseEnabled));
        Assert.Null(world.Copy(new BattleViewer(BattleFaction.Hostile, 1)));
        // An empty layout clears the inventory.
        Assert.False(world.Missing());
        Assert.Equal((Ground, Ground), (gun.Slot, grenade.Slot));
    }

    [Fact]
    public void ALoadedFixedWeaponIsInTheCopyAndIsReloadedWhereItIs()
    {
        var world = Open();
        var wrong = world.Loose("OTHER_CLIP");
        var weapon = world.Carry("FIXED_GUN", Belt, 1, wrong);
        Assert.Equal(("FIXED_GUN", 1, "OTHER_CLIP", true), world.Copy()!.Select(static entry => (entry.ItemType, entry.SlotX, entry.AmmoItems[0], entry.Fixed)).Single());
        var clip = world.Lay("CLIP");
        Assert.False(world.Missing(Entry("FIXED_GUN", Belt, 1, "CLIP", isFixed: true)));
        Assert.Equal((Belt, 1, (int?)world.Soldier.Id, (BattlePosition?)null), Place(weapon));
        Assert.Equal(((int?)clip.Id, true, false), (weapon.AmmoSlots[0], clip.IsAmmo, wrong.IsAmmo));
        Assert.Equal((Ground, (BattlePosition?)world.Tile), (wrong.Slot, wrong.Tile));
        // It is looked for at its own place only.
        Assert.True(world.Missing(Entry("FIXED_GUN", Belt, 0, "CLIP", isFixed: true)));
        Assert.Equal(clip.Id, weapon.AmmoSlots[0]);
    }

    [Fact]
    public void AWeaponWithTheRightAmmunitionIsTakenBeforeOneToReload()
    {
        var world = Open();
        var empty = world.Lay("GUN");
        world.Lay("CLIP");
        var loaded = world.Lay("GUN", world.Loose("CLIP"));
        Assert.False(world.Missing(Entry("GUN", Right, ammo: "CLIP")));
        Assert.Equal((Ground, Right), (empty.Slot, loaded.Slot));
    }

    [Fact]
    public void AnEmptyWeaponIsReloadedBeforeOneWithOtherAmmunition()
    {
        var world = Open();
        var other = world.Lay("GUN", world.Loose("OTHER_CLIP"));
        var empty = world.Lay("GUN");
        var third = world.Lay("GUN", world.Loose("OTHER_CLIP"));
        var clip = world.Lay("CLIP");
        Assert.False(world.Missing(Entry("GUN", Right, ammo: "CLIP")));
        Assert.Equal((Ground, Right, Ground), (other.Slot, empty.Slot, third.Slot));
        Assert.Equal((clip.Id, "", (BattlePosition?)null), (empty.AmmoSlots[0], clip.Slot, clip.Tile));
    }

    [Fact]
    public void AWeaponThatTheLayoutHasEmptyIsUnloaded()
    {
        var world = Open();
        var clip = world.Loose("CLIP");
        var gun = world.Lay("GUN", clip);
        Assert.False(world.Missing(Entry("GUN", Right)));
        Assert.Equal((Right, null), (gun.Slot, gun.AmmoSlots[0]));
        Assert.Equal((Ground, (BattlePosition?)world.Tile), (clip.Slot, clip.Tile));
    }

    [Fact]
    public void WhatIsNotThereIsToldAndTheRestIsTaken()
    {
        var world = Open();
        var gun = world.Lay("GUN", world.Loose("OTHER_CLIP"));
        var grenade = world.Lay("GRENADE");
        Assert.True(world.Missing(Entry("GUN", Right, ammo: "CLIP"), Entry("SMOKE", Pack), Entry("GRENADE", Belt)));
        // The gun keeps what it had, as its ammunition was not found.
        Assert.Equal((Ground, Belt), (gun.Slot, grenade.Slot));
        Assert.NotNull(gun.AmmoSlots[0]);
    }

    [Fact]
    public void BothSlotsOfAWeaponNeedTheirAmmunition()
    {
        var world = Open();
        var twin = world.Lay("TWIN", world.Loose("OTHER_CLIP"));
        var clip = world.Lay("CLIP");
        SoldierLayoutItem entry = new("TWIN", Right, 0, 0, ["CLIP", "BOLT"], -1, false);
        Assert.True(world.Missing(entry));
        // Nothing was changed for the clip alone.
        Assert.Equal((Ground, Ground), (twin.Slot, clip.Slot));
        var bolt = world.Lay("BOLT");
        Assert.False(world.Missing(entry));
        Assert.Equal((Right, clip.Id, bolt.Id), (twin.Slot, twin.AmmoSlots[0], twin.AmmoSlots[1]));
    }

    [Fact]
    public void AnItemWhosePlaceIsTakenStaysOnTheGroundUntold()
    {
        var world = Open();
        world.Carry("FIXED_GUN", Belt, 1);
        var (grenade, wide) = (world.Lay("GRENADE"), world.Lay("WIDE"));
        Assert.False(world.Missing(Entry("WIDE", Belt, fuse: 5), Entry("GRENADE", Belt)));
        Assert.Equal((Ground, -1, Belt), (wide.Slot, wide.FuseTimer, grenade.Slot));
    }

    [Theory]
    [InlineData("FIXED_FUSE", 0)]
    [InlineData("SMOKE", 500)]
    [InlineData("CLIP", 3)]
    public void AFuseIsTakenWhateverTheItemsFuseType(string type, int fuse)
    {
        // The automatic equipment sets 0 on a grenade of any type, and a script or a map block other values.
        var world = Open();
        var item = world.Lay(type);
        Assert.False(world.Missing(Entry(type, Belt, fuse: fuse)));
        Assert.Equal((Belt, fuse), (item.Slot, item.FuseTimer));
    }

    public static TheoryData<string, SoldierLayoutItem?> Refused => new()
    {
        { "battle.inventory-layout-item-unknown", null },
        { "battle.inventory-layout-item-unknown", Entry("NOTHING", Belt) },
        { "battle.inventory-layout-item-unknown", Entry(null!, Belt) },
        { "battle.inventory-layout-item-unknown", Entry("GRENADE", Belt, isFixed: true) },
        { "battle.inventory-layout-item-unknown", Entry("FIXED_GUN", Belt) },
        { "battle.inventory-slot-unknown", Entry("GRENADE", "STR_NOWHERE") },
        { "battle.inventory-slot-unknown", Entry("GRENADE", null!) },
        { "battle.inventory-layout-ground", Entry("GRENADE", Ground) },
        { "battle.inventory-ammo-wrong", Entry("GUN", Right, ammo: null!) },
        { "battle.inventory-ammo-wrong", Entry("GUN", Right) with { AmmoItems = null! } },
        { "battle.inventory-ammo-wrong", Entry("GUN", Right) with { AmmoItems = ["CLIP", "", "", "", ""] } },
        { "battle.inventory-layout-fuse", Entry("GRENADE", Belt, fuse: -2) },
    };

    [Theory]
    [MemberData(nameof(Refused), DisableDiscoveryEnumeration = true)]
    public void ALayoutThatNoCopyCouldBeIsRefusedBeforeAnythingChanges(string code, SoldierLayoutItem? entry)
    {
        var world = Open();
        world.Carry("GRENADE", Belt);
        world.Lay("GUN", world.Loose("CLIP"));
        var (before, revision) = (world.Everything(), world.Battle.Revision);
        // The first entry alone would be taken.
        Assert.Equal(code, Refusal(world.Campaign, new ApplyInventoryLayout(world.Soldier.Id, [Entry("GRENADE", Pack), entry!])));
        Assert.Equal((before, revision), (world.Everything(), world.Battle.Revision));
    }

    [Theory]
    [InlineData("BELT_ONLY", Pack, 0)]
    [InlineData("GRENADE", Belt, 2)]
    [InlineData("GRENADE", Belt, int.MaxValue)]
    [InlineData("WIDE", Belt, 1)]
    public void ACopyOfAnItemWhereItMayNotBeLeavesItOnTheGroundAndTakesTheRest(string type, string slot, int x)
    {
        // The mod changed since the battle or the soldier's layout was saved.
        var world = Open();
        var item = world.Carry(type, slot, x);
        var gun = world.Carry("GUN", Right);
        Assert.True(world.Missing([.. world.Copy()!]));
        Assert.Equal((Ground, (int?)null, (BattlePosition?)world.Tile), (item.Slot, item.OwnerUnitId, item.Tile));
        Assert.Equal((Right, (int?)world.Soldier.Id), (gun.Slot, gun.OwnerUnitId));
    }

    [Fact]
    public void AWeaponWithAmmunitionOfAnotherSlotIsTakenAsItIsButNotReloadedSo()
    {
        var world = Open();
        var bolt = world.Loose("BOLT");
        var gun = world.Carry("GUN", Right, ammo: bolt);
        var copy = world.Copy()!;
        Assert.False(world.Missing([.. copy]));
        Assert.Equal((Right, (int?)bolt.Id), (gun.Slot, gun.AmmoSlots[0]));
        gun.SetAmmoSlot(0, null);
        world.Battle.RemoveItem(bolt);
        var loose = world.Lay("BOLT");
        Assert.True(world.Missing([.. copy]));
        Assert.Equal((Ground, null, Ground), (gun.Slot, gun.AmmoSlots[0], loose.Slot));
        // The second slot takes a clip too, but a load puts it in the first: one clip would be found for both.
        var twin = world.Lay("TWIN");
        var clip = world.Lay("CLIP");
        Assert.True(world.Missing(Entry("TWIN", Right) with { AmmoItems = ["CLIP", "CLIP"] }));
        Assert.Equal((Ground, null, null, Ground), (twin.Slot, twin.AmmoSlots[0], twin.AmmoSlots[1], clip.Slot));
    }

    [Theory]
    [InlineData("CLIP")]
    [InlineData("NOTHING")]
    public void AmmunitionForAnItemThatTakesNoneIsLeftAndNotTold(string ammo)
    {
        var world = Open();
        var (grenade, clip) = (world.Lay("GRENADE"), world.Lay("CLIP"));
        Assert.False(world.Missing(Entry("GRENADE", Belt, ammo: ammo)));
        Assert.Equal((Belt, (int?)world.Soldier.Id), (grenade.Slot, grenade.OwnerUnitId));
        Assert.Equal((Ground, 0, (int?)null, (BattlePosition?)world.Tile), Place(clip));
    }

    [Fact]
    public void AWeaponWithAmmunitionThatTheModDoesNotHaveIsLeftAsItIsAndTold()
    {
        var world = Open();
        var loaded = world.Loose("CLIP");
        var gun = world.Lay("GUN", loaded);
        Assert.True(world.Missing(Entry("GUN", Right, ammo: "NOTHING")));
        Assert.Equal((Ground, (int?)loaded.Id), (gun.Slot, gun.AmmoSlots[0]));
    }

    [Fact]
    public void AReloadDropsNoAmmunitionThatIsItselfAFixedItem()
    {
        var world = Open();
        var old = world.Loose("FIXED_CLIP");
        var gun = world.Lay("FED", old);
        var clip = world.Lay("CLIP");
        Assert.False(world.Missing(Entry("FED", Right, ammo: "CLIP")));
        Assert.Equal((Right, (int?)clip.Id), (gun.Slot, gun.AmmoSlots[0]));
        Assert.Equal(("", 0, (int?)null, (BattlePosition?)null), Place(old));
    }

    [Fact]
    public void ALayoutHasABoundedNumberOfEntries()
    {
        var world = Open();
        world.Carry("GRENADE", Belt);
        var before = world.Everything();
        Assert.Equal("battle.inventory-layout-size", Refusal(world.Campaign, new ApplyInventoryLayout(world.Soldier.Id, null!)));
        Assert.Equal("battle.inventory-layout-size", Refusal(world.Campaign, new ApplyInventoryLayout(world.Soldier.Id, [.. Enumerable.Repeat(Entry("GRENADE", Belt), BattleInventory.MaximumLayoutItems + 1)])));
        Assert.Equal(before, world.Everything());
        Assert.True(world.Missing([.. Enumerable.Repeat(Entry("GRENADE", Belt), BattleInventory.MaximumLayoutItems)]));
    }

    [Fact]
    public void ARunningBattleRefusesAllThreeAndTheOpenInventoryStaysOpen()
    {
        var world = Open(firstTurn: true);
        world.Carry("GRENADE", Belt);
        world.Campaign.Execute(new OpenInventory(world.Soldier.Id));
        var before = world.Everything();
        foreach (var command in new IBattleCommand[] { new ClearInventory(world.Soldier.Id), new AutoEquipInventory(world.Soldier.Id), new ApplyInventoryLayout(world.Soldier.Id, []) })
            Assert.Equal("battle.inventory-before-battle-only", Refusal(world.Campaign, command));
        Assert.Null(world.Copy());
        Assert.Equal(before, world.Everything());
        Assert.True(IsOpen(world));
    }

    private static bool IsOpen(World world) => world.Campaign.GetQuery<IBattleHostQueries>()!.QueryControllers().Single(entry => entry.UnitId == world.Soldier.Id).InventoryOpen;

    // ---- the rename ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASoldierIsRenamedAlsoInARunningBattle(bool firstTurn)
    {
        var world = Open(firstTurn, rules: LayoutRules + "\nstatStrings:\n  - {string: k, throwing: [0, ~]}\n");
        Assert.True(world.Campaign.ChangeSoldier(world.Soldier.SoldierId!.Value, static state => state with { Callsign = "" }));
        world.Campaign.Execute(new OpenInventory(world.Soldier.Id));
        var revision = world.Battle.Revision;
        Assert.Equal(new SoldierRenamed(world.Soldier.Id, world.Soldier.SoldierId.Value, "Žofie {0} STR_OK"), world.Run<SoldierRenamed>(new RenameSoldier(world.Soldier.Id, "Žofie {0} STR_OK")));
        Assert.Equal("Žofie {0} STR_OK", world.Campaign.BattleSoldier(world.Soldier.SoldierId.Value)!.Personal.Name);
        Assert.NotEqual(revision, world.Battle.Revision);
        Assert.Equal("Žofie {0} STR_OK/k", world.Campaign.GetQuery<IBattleViewQuery>()!.QueryUnitInfo(BattleViewer.LocalPlayer, world.Soldier.Id)!.Name);
        Assert.Equal(firstTurn, IsOpen(world));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("two\nlines")]
    [InlineData("\u0001flip")]
    [InlineData("\u0085")]
    public void ANameThatNobodyCanTypeIsRefused(string? name)
    {
        var world = Open();
        var before = world.Campaign.BattleSoldier(world.Soldier.SoldierId!.Value)!.Personal.Name;
        Assert.Equal("battle.inventory-name-invalid", Refusal(world.Campaign, new RenameSoldier(world.Soldier.Id, name!)));
        Assert.Equal(before, world.Campaign.BattleSoldier(world.Soldier.SoldierId.Value)!.Personal.Name);
    }

    [Fact]
    public void ANameHasABoundInCharactersAndOnlyASoldierHasOne()
    {
        var world = Open();
        var longest = string.Concat(Enumerable.Repeat("\U0001F47D", SoldierNames.MaximumTypedLength));
        world.Run<SoldierRenamed>(new RenameSoldier(world.Soldier.Id, longest));
        Assert.Equal("battle.inventory-name-invalid", Refusal(world.Campaign, new RenameSoldier(world.Soldier.Id, longest + "a")));
        // Half a character is none (no attribute can hold one).
        Assert.Equal("battle.inventory-name-invalid", Refusal(world.Campaign, new RenameSoldier(world.Soldier.Id, "\ud800")));
        world.Run<SoldierRenamed>(new RenameSoldier(world.Soldier.Id, ""));
        var arena = Duel();
        var unit = BattleAbortTests.Xcom(arena, 50, 12, 12);
        unit.ArmorId = arena.Soldier.ArmorId;
        unit.BindRules(arena.Rules);
        Assert.Equal("battle.inventory-no-soldier", Refusal(arena.Campaign, new RenameSoldier(unit.Id, "Anna")));
    }

    // ---- the client of a second slot (the review of S3's fixes, S3F-M1) ----

    [Fact]
    public void BeforeTheFirstTurnTheClientOfASecondSlotWalksItsOwnUnitsFromTheOneOnTheScreen()
    {
        var arena = Duel();
        var battle = arena.Battle;
        battle.Phase = BattlePhase.Inventory;
        battle.SelectedUnitId = arena.Soldier.Id;
        // Its first unit has no inventory.
        var units = Enumerable.Range(0, 3).Select(index =>
        {
            var unit = BattleAbortTests.Xcom(arena, 50 + index, 12 + index, 12);
            unit.ArmorId = index == 0 ? "SMALL_VEHICLE_ARMOR" : arena.Soldier.ArmorId;
            unit.BindRules(arena.Rules);
            unit.Controller = BattleController.Human(1);
            return unit;
        }).ToArray();
        battle.MarkChanged();
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero);
        session.UseCampaign(arena.Campaign);
        using var client = session.Attach(new PlayerId(1));
        var content = BattleScreenMods.Shared.Of(arena);
        var context = new BattleUiContext(client, client.Battle!, ScreenHarness.BattleLayer(content: content.Presentation)) { Content = content.Screen };
        var screen = new InventoryState(context);
        context.Screens.Push(screen);
        context.Screens.Cycle();
        Assert.Null(context.Model.SelectedUnitId);
        Assert.Equal(units[1].Id, screen.Items.View!.UnitId);
        // The unit shown stays, also when one before it has an inventory by now.
        ArmTheFirst(arena.Soldier.ArmorId);
        screen.Init();
        Assert.Equal((null, units[1].Id), (context.Model.SelectedUnitId, screen.Items.View!.UnitId));
        ArmTheFirst("SMALL_VEHICLE_ARMOR");
        foreach (var expected in new[] { units[2].Id, units[1].Id })
        {
            Press(context, unchecked((uint)context.Layer.Keys["keyBattleNextUnit"]));
            Assert.Equal(("", (int?)expected, expected), (screen.Items.Warning, context.Model.SelectedUnitId, screen.Items.View!.UnitId));
        }
        Assert.Equal(arena.Soldier.Id, battle.SelectedUnitId);
        // Without a screen's unit the walk starts from the first of the slot.
        var model = new BattleViewModel(client, client.Battle!);
        Assert.True(model.NextInventoryUnit());
        Assert.Equal(units[1].Id, model.SelectedUnitId);

        void ArmTheFirst(string armor)
        {
            units[0].ArmorId = armor;
            units[0].BindRules(arena.Rules);
            battle.MarkChanged();
        }
    }

    /// <summary>InventoryState::init closes only when no unit of the side has an inventory: a player with vehicles alone does not begin the first turn for one who still equips soldiers (the branch audit's C-M2).</summary>
    [Fact]
    public void BeforeTheFirstTurnAPlayerWithVehiclesAloneWaitsForTheOneWhoEquips()
    {
        foreach (var byOwnOk in new[] { true, false })
        {
            var arena = Duel();
            var battle = arena.Battle;
            battle.Phase = BattlePhase.Inventory;
            battle.SelectedUnitId = arena.Soldier.Id;
            var tank = BattleAbortTests.Xcom(arena, 50, 12, 12);
            tank.ArmorId = "SMALL_VEHICLE_ARMOR";
            tank.BindRules(arena.Rules);
            tank.Controller = BattleController.Human(1);
            battle.MarkChanged();
            var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero);
            session.UseCampaign(arena.Campaign);
            using var client = session.Attach(new PlayerId(1));
            var content = BattleScreenMods.Shared.Of(arena);
            var context = new BattleUiContext(client, client.Battle!, ScreenHarness.BattleLayer(content: content.Presentation)) { Feed = new BattleSessionFeed(client), Content = content.Screen };
            var screen = new InventoryState(context);
            context.Screens.Push(screen);
            Step(context);
            Step(context);
            Assert.Equal((screen, BattlePhase.Inventory, null), (context.Screens.Top, battle.Phase, screen.Items.View));
            // Its OK begins the turn, as any player's does, and it follows the other player's.
            if (byOwnOk) Press(context, unchecked((uint)context.Layer.Keys["keyCancel"]));
            else arena.Campaign.Execute(new StartFirstTurn());
            Step(context);
            Assert.Equal(BattlePhase.InProgress, battle.Phase);
            Assert.IsType<BattlescapeState>(context.Screens.Top);
        }
    }

    /// <summary>RuleInventory::checkSlotInPosition gives a hand the cell 0, 0 alone, so no other one gets into a save or a layout.</summary>
    [Fact]
    public void AHandHasOneCellWhateverAClientNames()
    {
        var world = Open();
        var item = world.Carry("GRENADE", Belt);
        Assert.Empty(world.Campaign.Execute(new MoveInventoryItem(world.Soldier.Id, item.Id, Right, 3, 2)).Events.OfType<CampaignActionBlocked>());
        Assert.Equal((Right, 0, 0), (item.Slot, item.SlotX, item.SlotY));
        Assert.False(world.Missing(new SoldierLayoutItem("GRENADE", Left, 3, 2, ["", "", "", ""], -1, false)));
        Assert.Equal((Left, 0, 0), (item.Slot, item.SlotX, item.SlotY));
    }
}
