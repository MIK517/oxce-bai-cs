using Oxce.Core.Diagnostics;
using Oxce.Core.Random;
using Oxce.TestSupport;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Savegames.Oxce;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 4 S5: the campaign's layouts and the soldiers' personal ones. <c>InventoryState::saveGlobalLayout</c>, <c>loadGlobalLayout</c>, <c>btnCreatePersonalTemplateClick</c>,
/// <c>btnApplyPersonalTemplateClick</c>, <c>InventorySaveState::saveTemplate</c>, and the layouts of <c>SavedGame::save</c> and <c>loadTemplates</c>.
/// </summary>
public sealed partial class BattleInventoryLayoutTests
{
    private static SoldierPersonalState Personal(World world) => world.Campaign.BattleSoldier(world.Soldier.SoldierId!.Value)!.Personal;

    private static void SetPersonal(World world, params SoldierLayoutItem[] layout) =>
        Assert.True(world.Campaign.ChangeSoldier(world.Soldier.SoldierId!.Value, state => state with { PersonalEquipmentLayout = layout }));

    private static void SetGlobal(World world, int index, params SoldierLayoutItem[] layout) => world.Campaign.SetGlobalEquipmentLayout(index, new("", "", layout));

    private static IEnumerable<(string, string, int, string, int, bool)> Brief(IEnumerable<SoldierLayoutItem> layout) =>
        layout.Select(static entry => (entry.ItemType, entry.Slot, entry.SlotX, entry.AmmoItems[0], entry.FuseTimer, entry.Fixed));

    private static World Equipped(bool firstTurn = false)
    {
        var world = Open(firstTurn);
        world.Carry("GUN", Right, ammo: world.Loose("CLIP"));
        var grenade = world.Carry("SMOKE", Belt);
        grenade.SetFuseTimer(4, grenade.BattleRule);
        world.Carry("SPAWNED", Pack);
        return world;
    }

    private static readonly (string, string, int, string, int, bool)[] EquippedLayout = [("GUN", Right, 0, "CLIP", -1, false), ("SMOKE", Belt, 0, "", 4, false)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGlobalLayoutIsSavedWithItsNameAndArmorAlsoInARunningBattle(bool firstTurn)
    {
        var world = Equipped(firstTurn);
        world.Campaign.Execute(new OpenInventory(world.Soldier.Id));
        var (before, revision) = (world.Everything(), world.Battle.Revision);
        Assert.Equal(new GlobalInventoryLayoutSaved(world.Soldier.Id, 49), world.Run<GlobalInventoryLayoutSaved>(new SaveGlobalInventoryLayout(world.Soldier.Id, 49, "Žofie {0}", IncludeArmor: true)));
        var saved = world.Campaign.GlobalEquipmentLayouts[49];
        Assert.Equal(("Žofie {0}", world.Soldier.ArmorId), (saved.Name, saved.ArmorId));
        Assert.NotEqual("", saved.ArmorId);
        Assert.Equal(EquippedLayout, Brief(saved.Items));
        Assert.Equal(before, world.Everything());
        Assert.NotEqual(revision, world.Battle.Revision);
        Assert.Equal(firstTurn, IsOpen(world));
        // The number keys name nothing and keep no armor; what was there is replaced, not added to.
        world.Battle.RemoveItem(world.Battle.InventoryOf(world.Soldier).Single(static item => item.ItemType == "SMOKE"));
        world.Run<GlobalInventoryLayoutSaved>(new SaveGlobalInventoryLayout(world.Soldier.Id, 49, null, IncludeArmor: false));
        saved = world.Campaign.GlobalEquipmentLayouts[49];
        Assert.Equal(("Žofie {0}", ""), (saved.Name, saved.ArmorId));
        Assert.Equal(EquippedLayout[..1], Brief(saved.Items));
        world.Run<GlobalInventoryLayoutSaved>(new SaveGlobalInventoryLayout(world.Soldier.Id, 49, "", IncludeArmor: false));
        Assert.Equal("", world.Campaign.GlobalEquipmentLayouts[49].Name);
        Assert.All(world.Campaign.GlobalEquipmentLayouts.Take(49), static layout => Assert.Same(GlobalEquipmentLayout.Empty, layout));
    }

    [Fact]
    public void AGlobalLayoutOutsideTheFiftyOrWithANameThatNobodyCanTypeIsRefusedBeforeAnythingChanges()
    {
        var world = Equipped();
        var (before, revision) = (world.Everything(), world.Battle.Revision);
        foreach (var index in new[] { -1, 50, int.MaxValue })
        {
            Assert.Equal("battle.inventory-layout-unknown", Refusal(world.Campaign, new SaveGlobalInventoryLayout(world.Soldier.Id, index, "A", true)));
            Assert.Equal("battle.inventory-layout-unknown", Refusal(world.Campaign, new LoadGlobalInventoryLayout(world.Soldier.Id, index)));
        }
        Assert.Equal("battle.inventory-name-invalid", Refusal(world.Campaign, new SaveGlobalInventoryLayout(world.Soldier.Id, 0, "two\nlines", true)));
        Assert.Equal((before, revision), (world.Everything(), world.Battle.Revision));
        Assert.All(world.Campaign.GlobalEquipmentLayouts, static layout => Assert.Same(GlobalEquipmentLayout.Empty, layout));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGlobalLayoutIsAppliedWithItsFusesWhateverTheOptionForANewBattleSaysAndItsArmorChangesNothing(bool include)
    {
        var world = Open(options: options => options with { IncludePrimeStateInSavedLayout = include });
        var armor = world.Soldier.ArmorId;
        world.Campaign.SetGlobalEquipmentLayout(3, new("", "SMALL_VEHICLE_ARMOR", [Entry("SMOKE", Belt, fuse: 4), Entry("GUN", Right, ammo: "CLIP")]));
        var (smoke, gun, other) = (world.Lay("SMOKE"), world.Lay("GUN", world.Loose("CLIP")), world.Carry("GRENADE", Belt));
        Assert.Equal(new InventoryLayoutApplied(world.Soldier.Id, false), world.Run<InventoryLayoutApplied>(new LoadGlobalInventoryLayout(world.Soldier.Id, 3)));
        Assert.Equal((Belt, 4, Right, Ground), (smoke.Slot, smoke.FuseTimer, gun.Slot, other.Slot));
        Assert.Equal((armor, armor), (world.Soldier.ArmorId, Personal(world).Armor));
        // What is not there is told, and an empty layout clears.
        world.Battle.RemoveItem(smoke);
        Assert.True(world.Run<InventoryLayoutApplied>(new LoadGlobalInventoryLayout(world.Soldier.Id, 3)).ItemsMissing);
        Assert.Equal(Right, gun.Slot);
        Assert.False(world.Run<InventoryLayoutApplied>(new LoadGlobalInventoryLayout(world.Soldier.Id, 4)).ItemsMissing);
        Assert.Equal(Ground, gun.Slot);
    }

    [Theory]
    [InlineData(false, -1)]
    [InlineData(true, 4)]
    public void ANewBattleSetsTheFuseOfASoldiersLayoutOnlyWithTheOption(bool include, int fuse)
    {
        var (campaign, _) = Requested(LayoutRules, "UFO_SUITED", items: new Dictionary<string, int> { ["SMOKE"] = 1 }, layout: [Entry("SMOKE", Belt, x: 1, fuse: 4)],
            adjust: snapshot => snapshot with { Options = snapshot.Options with { IncludePrimeStateInSavedLayout = include } });
        Started(campaign);
        var smoke = Assert.Single(Battle(campaign).Items, static item => item.ItemType == "SMOKE");
        Assert.Equal((Belt, 1, fuse), (smoke.Slot, smoke.SlotX, smoke.FuseTimer));
    }

    [Theory]
    [InlineData("BELT_ONLY", Pack, 0)]
    [InlineData("GRENADE", Belt, 2)]
    [InlineData("WIDE", Belt, 1)]
    public void AStoredLayoutPutsAnItemWhereItMayNotBeAsANewBattleDoes(string type, string slot, int x)
    {
        // A client's own layout leaves it on the ground (ACopyOfAnItemWhereItMayNotBeLeavesItOnTheGroundAndTakesTheRest).
        var world = Open();
        var item = world.Lay(type);
        SetGlobal(world, 0, Entry(type, slot, x));
        SetPersonal(world, Entry(type, slot, x));
        foreach (var load in new IBattleCommand[] { new LoadGlobalInventoryLayout(world.Soldier.Id, 0), new LoadPersonalInventoryLayout(world.Soldier.Id) })
        {
            Assert.False(world.Run<InventoryLayoutApplied>(load).ItemsMissing);
            Assert.Equal((slot, x, (int?)world.Soldier.Id, (BattlePosition?)null), Place(item));
            world.Run<InventoryCleared>(new ClearInventory(world.Soldier.Id));
        }
    }

    [Fact]
    public void AStoredEntryWithoutItsRulesOrOnTheGroundIsLeftOutUntold()
    {
        var world = Open();
        var (grenade, gun) = (world.Lay("GRENADE"), world.Lay("GUN"));
        SoldierLayoutItem[] layout = [Entry("NOTHING", Belt), Entry("GRENADE", "STR_NOWHERE"), Entry("GRENADE", Ground, fuse: 2), Entry("GUN", Right)];
        SetGlobal(world, 0, layout);
        SetPersonal(world, layout);
        foreach (var load in new IBattleCommand[] { new LoadGlobalInventoryLayout(world.Soldier.Id, 0), new LoadPersonalInventoryLayout(world.Soldier.Id) })
        {
            Assert.False(world.Run<InventoryLayoutApplied>(load).ItemsMissing);
            Assert.Equal((Ground, -1, Right), (grenade.Slot, grenade.FuseTimer, gun.Slot));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APersonalLayoutIsSavedWithTheArmorOnlyWhenAskedAndAppliedAgain(bool armor)
    {
        var world = Equipped();
        Assert.True(world.Campaign.ChangeSoldier(world.Soldier.SoldierId!.Value, static state => state with { PersonalEquipmentArmor = "SMALL_VEHICLE_ARMOR", PersonalEquipmentLayout = [Entry("MINE", Pack)] }));
        var revision = world.Battle.Revision;
        Assert.Equal(new PersonalInventoryLayoutSaved(world.Soldier.Id), world.Run<PersonalInventoryLayoutSaved>(new SavePersonalInventoryLayout(world.Soldier.Id, armor)));
        Assert.NotEqual(revision, world.Battle.Revision);
        Assert.Equal(armor ? world.Soldier.ArmorId : "", Personal(world).PersonalEquipmentArmor);
        Assert.Equal(EquippedLayout, Brief(Personal(world).PersonalEquipmentLayout));
        Assert.Empty(Personal(world).EquipmentLayout);
        world.Run<InventoryCleared>(new ClearInventory(world.Soldier.Id));
        Assert.False(world.Run<InventoryLayoutApplied>(new LoadPersonalInventoryLayout(world.Soldier.Id)).ItemsMissing);
        Assert.Equal(EquippedLayout, Brief(world.Copy()!));
    }

    [Fact]
    public void WithoutAPersonalLayoutNothingChangesAndThePlayerIsTold()
    {
        var world = Equipped();
        var (before, revision) = (world.Everything(), world.Battle.Revision);
        var refusal = Assert.IsType<CampaignActionBlocked>(Assert.Single(world.Campaign.Execute(new LoadPersonalInventoryLayout(world.Soldier.Id)).Events));
        Assert.Equal(("battle.inventory-no-personal-layout", "STR_PERSONAL_EQUIPMENT_NOT_DEFINED"), (refusal.Code, refusal.TextKey));
        SetPersonal(world, Entry("NOTHING", Belt));
        Assert.Equal("battle.inventory-no-personal-layout", Refusal(world.Campaign, new LoadPersonalInventoryLayout(world.Soldier.Id)));
        Assert.Equal((before, revision), (world.Everything(), world.Battle.Revision));
    }

    [Fact]
    public void AUnitThatIsNoSoldierSavesAGlobalLayoutWithoutAnArmorAndHasNoPersonalOne()
    {
        var arena = Duel();
        arena.Battle.Phase = BattlePhase.Inventory;
        var unit = BattleAbortTests.Xcom(arena, 50, 12, 12);
        unit.ArmorId = arena.Soldier.ArmorId;
        unit.BindRules(arena.Rules);
        Assert.Contains(arena.Campaign.Execute(new SaveGlobalInventoryLayout(unit.Id, 0, "Tank", IncludeArmor: true)).Events, static raised => raised is GlobalInventoryLayoutSaved);
        Assert.Equal(("Tank", ""), (arena.Campaign.GlobalEquipmentLayouts[0].Name, arena.Campaign.GlobalEquipmentLayouts[0].ArmorId));
        Assert.Equal("battle.inventory-no-soldier", Refusal(arena.Campaign, new SavePersonalInventoryLayout(unit.Id, true)));
        Assert.Equal("battle.inventory-no-soldier", Refusal(arena.Campaign, new LoadPersonalInventoryLayout(unit.Id)));
        Assert.Null(arena.Campaign.GetQuery<IBattleInventoryQuery>()!.QueryPersonalInventoryLayout(BattleViewer.LocalPlayer, unit.Id));
    }

    [Fact]
    public void ARunningBattleOnlySavesAGlobalLayout()
    {
        var world = Equipped(firstTurn: true);
        SetGlobal(world, 0, Entry("GUN", Right));
        SetPersonal(world, Entry("GUN", Right));
        world.Campaign.Execute(new OpenInventory(world.Soldier.Id));
        var before = world.Everything();
        foreach (var command in new IBattleCommand[] { new LoadGlobalInventoryLayout(world.Soldier.Id, 0), new SavePersonalInventoryLayout(world.Soldier.Id, true), new LoadPersonalInventoryLayout(world.Soldier.Id) })
            Assert.Equal("battle.inventory-before-battle-only", Refusal(world.Campaign, command));
        Assert.Equal((before, 1, true), (world.Everything(), Personal(world).PersonalEquipmentLayout.Count, IsOpen(world)));
    }

    [Fact]
    public void SavingAGlobalLayoutIsNotStoppedByAnEndOfTheTurnThatWouldBeRefused()
    {
        var world = Equipped(firstTurn: true);
        world.Battle.Options = world.Battle.Options with { AutoEnd = true };
        world.Battle.ReinforcementsDeployment = "NOWHERE";
        Assert.Equal("battle.reinforcements-invalid", Refusal(world.Campaign, new KneelUnit(world.Soldier.Id)));
        world.Run<GlobalInventoryLayoutSaved>(new SaveGlobalInventoryLayout(world.Soldier.Id, 0, null, IncludeArmor: false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLayoutsAreShownToXcomsPlayersAlsoInARunningBattle(bool firstTurn)
    {
        var world = Equipped(firstTurn);
        world.Campaign.SetGlobalEquipmentLayout(1, new("Name", "ARMOR", []));
        world.Campaign.SetGlobalEquipmentLayout(2, new("", "", [Entry("GUN", Right)]));
        Assert.True(world.Campaign.ChangeSoldier(world.Soldier.SoldierId!.Value, static state => state with { PersonalEquipmentArmor = "ARMOR", PersonalEquipmentLayout = [Entry("MINE", Pack)] }));
        var session = new CampaignSession(world.Campaign, world.Campaign, static () => TimeSpan.Zero);
        session.UseCampaign(world.Campaign);
        using var client = session.Attach(PlayerId.Local);
        var shown = client.Battle!.QueryGlobalInventoryLayouts()!;
        Assert.Equal(50, shown.Count);
        Assert.Equal([new(0, "", "", true), new(1, "Name", "ARMOR", true), new(2, "", "", false)], shown.Take(3));
        var personal = client.Battle.QueryPersonalInventoryLayout(world.Soldier.Id)!;
        Assert.Equal(("ARMOR", "MINE"), (personal.ArmorId, Assert.Single(personal.Items).ItemType));
        var (queries, alien) = (world.Campaign.GetQuery<IBattleInventoryQuery>()!, new BattleViewer(BattleFaction.Hostile, 1));
        Assert.Null(queries.QueryGlobalInventoryLayouts(alien));
        Assert.Null(queries.QueryPersonalInventoryLayout(alien, world.Soldier.Id));
    }

    // ---- the save ----

    private static LoadedOxceCampaign Load(string yaml, CampaignState campaign, DiagnosticCollector? diagnostics = null) => OxceSaveAdapter.Load(yaml, "layouts.sav", campaign.Content,
        new SplitMix64RandomSource(1), TestFixtures.LogisticsSaveOptions() with { Diagnostics = diagnostics, BattleTerrainFiles = TerrainFiles() });

    [Fact]
    public void ACampaignSavesAllFiftyLayoutsUnderTheReferencesKeys()
    {
        var world = Equipped();
        world.Run<GlobalInventoryLayoutSaved>(new SaveGlobalInventoryLayout(world.Soldier.Id, 0, "First", IncludeArmor: true));
        world.Run<GlobalInventoryLayoutSaved>(new SaveGlobalInventoryLayout(world.Soldier.Id, 49, null, IncludeArmor: false));
        world.Campaign.SetGlobalEquipmentLayout(20, new("Only a name", "", []));
        var yaml = OxceSaveAdapter.EmitNewCampaign(world.Campaign.Capture());
        foreach (var key in new[] { "globalEquipmentLayout0:", "globalEquipmentLayoutName0: First", "globalEquipmentLayoutArmor0:", "globalEquipmentLayout49:", "globalEquipmentLayoutName20: Only a name" })
            Assert.Contains(key, yaml, StringComparison.Ordinal);
        Assert.Equal(5, yaml.Split("globalEquipmentLayout").Length - 1);
        var loaded = Load(yaml, world.Campaign);
        Assert.Equal(world.Campaign.GlobalEquipmentLayouts.Select(Text), loaded.Campaign.GlobalEquipmentLayouts.Select(Text));
        // A shadow of the campaign, whose state a promoted tick takes over, has them too.
        Assert.Equal(world.Campaign.GlobalEquipmentLayouts.Select(Text), world.Campaign.CreateShadow(withoutBattle: true).GlobalEquipmentLayouts.Select(Text));
        // What a layout has no more is not kept from the loaded save.
        loaded.Campaign.SetGlobalEquipmentLayout(0, GlobalEquipmentLayout.Empty);
        var again = OxceSaveAdapter.EmitLoadedCampaign(loaded.Campaign.Capture(), loaded.Source);
        Assert.DoesNotContain("globalEquipmentLayout0", again, StringComparison.Ordinal);
        Assert.DoesNotContain("First", again, StringComparison.Ordinal);
        Assert.Contains("globalEquipmentLayout49:", again, StringComparison.Ordinal);

        static string Text(GlobalEquipmentLayout layout) => $"{layout.Name}|{layout.ArmorId}|{string.Join(";", layout.Items.Select(static item => $"{item.ItemType} {item.Slot} {item.SlotX},{item.SlotY} {string.Join(",", item.AmmoItems)} {item.FuseTimer} {item.Fixed}"))}";
    }

    [Fact]
    public void AnEntryThatTheModsDoNotHaveIsLeftOutOfALoadedLayoutAndReportedAndTheArmorsNameIsKept()
    {
        var world = Open();
        world.Campaign.SetGlobalEquipmentLayout(7, new("Old", "GONE_ARMOR", [Entry("GONE", Belt), Entry("GUN", Right, ammo: "GONE_CLIP"), Entry("GRENADE", "GONE_SLOT"), Entry("GRENADE", Belt)]));
        var diagnostics = new DiagnosticCollector();
        var layout = Load(OxceSaveAdapter.EmitNewCampaign(world.Campaign.Capture()), world.Campaign, diagnostics).Campaign.GlobalEquipmentLayouts[7];
        Assert.Equal(("Old", "GONE_ARMOR", "GRENADE", Belt), (layout.Name, layout.ArmorId, Assert.Single(layout.Items).ItemType, layout.Items[0].Slot));
        Assert.Equal(["GONE", "GONE_CLIP", "GONE_SLOT"], diagnostics.Snapshot().Where(static item => item.Code == OxceSaveAdapter.MissingRuleCode)
            .Select(static item => item.Message["Failed to load global equipment layout entry with ".Length..].Split(':')[0]));
    }

    // SavedGame::loadTemplates and Soldier::load catch the error of each entry ("Error loading Layout") and go on with the next one.
    [Theory]
    [InlineData("{itemType: GUN, slot: STR_BELT, slotX: abc}", "Int32")]
    [InlineData("{itemType: GUN, slot: STR_BELT, slotY: [1]}", "Int32")]
    [InlineData("{itemType: GUN, slot: STR_BELT, fuseTimer: soon}", "Int32")]
    [InlineData("{itemType: GUN, slot: STR_BELT, fixed: maybe}", "Boolean")]
    [InlineData("{itemType: [GUN], slot: STR_BELT}", "string")]
    [InlineData("{itemType: GUN, slot: {a: b}}", "string")]
    [InlineData("{itemType: GUN, slot: STR_BELT, ammoItem: [CLIP]}", "string")]
    [InlineData("{itemType: GUN, slot: STR_BELT, ammoItemSlots: [[CLIP]]}", "string")]
    [InlineData("{slot: STR_BELT}", "'itemType'")]
    [InlineData("{itemType: GUN}", "'slot'")]
    [InlineData("nothing", "no mapping")]
    public void AnEntryThatCannotBeReadIsLeftOutOfAnyLayoutAndReported(string damaged, string reason)
    {
        var world = Open();
        SetGlobal(world, 7, Entry("MINE", Pack), Entry("GRENADE", Belt));
        Assert.True(world.Campaign.ChangeSoldier(world.Soldier.SoldierId!.Value, static state => state with { EquipmentLayout = [Entry("MINE", Pack), Entry("GRENADE", Belt)], PersonalEquipmentLayout = [Entry("MINE", Pack), Entry("GRENADE", Belt)] }));
        var parts = System.Text.RegularExpressions.Regex.Split(OxceSaveAdapter.EmitNewCampaign(world.Campaign.Capture()), @"itemType: MINE\n +slot: STR_BACK_PACK");
        Assert.Equal(4, parts.Length);
        var diagnostics = new DiagnosticCollector();
        var loaded = Load(string.Join(damaged, parts), world.Campaign, diagnostics).Campaign;
        var soldier = loaded.BattleSoldier(world.Soldier.SoldierId!.Value)!.Personal;
        foreach (var layout in new[] { loaded.GlobalEquipmentLayouts[7].Items, soldier.EquipmentLayout, soldier.PersonalEquipmentLayout })
            Assert.Equal(("GRENADE", Belt), (Assert.Single(layout).ItemType, layout[0].Slot));
        var told = diagnostics.Snapshot().Where(static item => item.Code == OxceSaveAdapter.MissingRuleCode).Select(static item => item.Message).ToArray();
        Assert.Equal((3, 1), (told.Length, told.Count(static message => message.StartsWith("Failed to load global equipment layout entry: ", StringComparison.Ordinal))));
        Assert.All(told, message => Assert.Contains(reason, message, StringComparison.Ordinal));
    }

    [Fact]
    public void ALayoutThatIsNoListHasTheValuesOfAMappingOrNothing()
    {
        // YamlNodeReader::children.
        var world = Open();
        SetGlobal(world, 7, Entry("GRENADE", Belt));
        var yaml = OxceSaveAdapter.EmitNewCampaign(world.Campaign.Capture());
        var list = System.Text.RegularExpressions.Regex.Match(yaml, @"globalEquipmentLayout7:(\n [^\n]*)+").Value;
        Assert.NotEqual("", list);
        IReadOnlyList<SoldierLayoutItem> Items(string layout) => Load(yaml.Replace(list, "globalEquipmentLayout7: " + layout, StringComparison.Ordinal), world.Campaign).Campaign.GlobalEquipmentLayouts[7].Items;
        Assert.Equal("GUN", Assert.Single(Items("{a: {itemType: GUN, slot: STR_RIGHT_HAND}, b: 5}")).ItemType);
        Assert.Empty(Items("5"));
    }

    [Fact]
    public void ACampaignWithMoreLayoutsOrEntriesThanItCanHaveIsNotRestored()
    {
        var world = Open();
        var snapshot = world.Campaign.Capture() with { Battle = null };
        void Fails(IReadOnlyList<GlobalEquipmentLayout> layouts) => Assert.Throws<InvalidDataException>(() =>
            CampaignState.Restore(snapshot with { GlobalEquipmentLayouts = layouts }, world.Campaign.Content, new SplitMix64RandomSource(1)));
        Fails([.. Enumerable.Repeat(GlobalEquipmentLayout.Empty, 51)]);
        Fails([new("", "", [.. Enumerable.Repeat(Entry("GUN", Right), CampaignState.MaximumLogisticsLines + 1)])]);
    }

    [Fact]
    public void ANewCampaignHasTheLayoutsOfItsStartingBase()
    {
        const string Templates = """

            startingBase:
              globalTemplates:
                globalEquipmentLayoutName0: Rifleman
                globalEquipmentLayoutArmor0: SOME_ARMOR
                globalEquipmentLayout0:
                  - {itemType: GUN, slot: STR_RIGHT_HAND, ammoItem: CLIP}
                  - {itemType: GONE, slot: STR_BELT}
                  - {itemType: GUN, slot: STR_BELT, slotX: abc}
                  - nothing
                  - {itemType: SMOKE, slot: STR_BELT, slotX: 1, fuseTimer: 0}
                globalEquipmentLayout49:
                  - {itemType: MINE, slot: STR_BACK_PACK}

            """;
        var content = Open(rules: LayoutRules + Templates.ReplaceLineEndings("\n")).Campaign.Content;
        var layouts = TestFixtures.CreateLogisticsCampaign(content, "New").Capture().GlobalEquipmentLayouts;
        Assert.Equal((50, "Rifleman", "SOME_ARMOR"), (layouts.Count, layouts[0].Name, layouts[0].ArmorId));
        Assert.Equal([("GUN", Right, 0, "CLIP", -1, false), ("SMOKE", Belt, 1, "", 0, false)], Brief(layouts[0].Items));
        Assert.Equal("MINE", Assert.Single(layouts[49].Items).ItemType);
        Assert.Empty(TestFixtures.CreateLogisticsCampaign(Open().Campaign.Content, "None").Capture().GlobalEquipmentLayouts);
    }
}
