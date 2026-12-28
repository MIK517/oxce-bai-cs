using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>S8: what the screen shows of the item, the button and the paperdoll under the pointer, the templates, the soldier's name, the quick search and the lines of the unit's values.</summary>
public sealed partial class InventoryStateTests
{
    private const uint LeftAlt = 0x400000E2, RightAlt = 0x400000E6, Enter = 13, Escape = 27;

    // SPICONS' and BIGOBS' colours are in the fixture; the gun's picture is the second big one.
    private const byte GunPicture = 101, AmmoBackground = 15;

    /// <summary>A place within the right hand, the belt's first cell, where <see cref="Belted"/> puts the grenade, and the ground's first.</summary>
    private static readonly (int X, int Y) Gun = (30, 60), Grenade = (200, 80), Ground = (5, 160);

    private static void Belted(Arena arena)
    {
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToArray())
            if (item.ItemType == "GRENADE") item.Slot = "STR_BELT";
            else if (item.Slot == "STR_BELT") arena.Battle.RemoveItem(item);
    }

    private static BattleItem Carried(Playing play, string type) => play.Arena.Battle.InventoryOf(play.Arena.Soldier).Single(item => item.ItemType == type);

    private static BattleItem Lay(Arena arena, string type, int? quantity = null)
    {
        var item = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), type);
        item.Slot = "STR_GROUND";
        if (quantity is { } rounds) item.AmmoQuantity = rounds;
        arena.Battle.AddItem(item);
        arena.Battle.AddToTile(item, arena.Soldier.Position!.Value);
        return item;
    }

    /// <summary>What of the ground the search leaves.</summary>
    private static IEnumerable<BattleInventoryItemView> Found(InventoryState screen) => screen.Items.View!.Ground.Where(item => screen.Items.Ground.PlaceOf(item.ItemId) is not null);

    private static UserOptions Key(string option, int code, UserOptions? options = null) => (options ?? UserOptions.Defaults).With(option, $"{code}");

    private static void Alt(Playing play, bool down, uint key = LeftAlt)
    {
        // SDL3 counts the key itself in its press and no more in its release.
        var held = down ? InputKeyModifiers.Alt : InputKeyModifiers.None;
        play.Context.Layer.Modifiers = held;
        play.Context.Screens.HandleInput(BattleTestSupport.Key(key, held) with { Kind = down ? GameInputEventKind.KeyPressed : GameInputEventKind.KeyReleased });
    }

    private static void Type(Playing play, string text)
    {
        foreach (var character in text)
        {
            play.Context.Screens.HandleInput(BattleTestSupport.Key(character));
            play.Context.Screens.HandleInput(GameInputEvent.TextEntry(0, 0, character.ToString()));
        }
        play.Cycle();
    }

    [Fact]
    public void AnItemUnderThePointerIsNamedWithItsWeightAndShowsItsAmmunitionInPlaceOfTheTemplates()
    {
        var play = new Playing(inBattle: false, clip: "nameAsAmmo: STR_WITH_CLIP", change: Belted);
        var screen = play.Screen;
        play.Move(Gun.X, Gun.Y);
        Assert.Equal(("GUN STR_WITH_CLIP [2]", ""), (screen.ItemText.Content, screen.AmmoText.Content));
        Assert.Equal((0, 0), (Playing.At(screen.CreateTemplateButton, 5, 5), Playing.At(screen.ApplyTemplateButton, 5, 5)));
        play.Cycle();
        Assert.Equal("ROUNDS 12", screen.AmmoText.Content);
        // Its frame, its ground and its picture, which lies in the middle as in a hand.
        Assert.Equal((BattlePanelFixture.Grid, AmmoBackground, GunPicture), (Playing.At(screen.AmmoPicture, 0, 0), Playing.At(screen.AmmoPicture, 1, 1), Playing.At(screen.AmmoPicture, 16, 24)));
        Assert.Equal((BattlePanelFixture.Grid, AmmoBackground), (Playing.At(screen.AmmoPicture, 31, 1), Playing.At(screen.AmmoPicture, 30, 1)));
        // An item without ammunition leaves the templates.
        play.Move(Grenade.X, Grenade.Y);
        play.Cycle();
        Assert.Equal(("GRENADE [1]", "", 0), (screen.ItemText.Content, screen.AmmoText.Content, Playing.At(screen.AmmoPicture, 0, 0)));
        Assert.Equal(BattlePanelFixture.CopyButton, Playing.At(screen.CreateTemplateButton, 5, 5));
        // No item, and off the inventory.
        play.Move(Gun.X, Gun.Y);
        play.Cycle();
        play.Move(200, 130);
        play.Cycle();
        Assert.Equal(("", "", 0, BattlePanelFixture.CopyButton), (screen.ItemText.Content, screen.AmmoText.Content, Playing.At(screen.AmmoPicture, 0, 0), Playing.At(screen.CreateTemplateButton, 5, 5)));
    }

    /// <summary>InventoryState::think: ten steps of the animation each, the first one's twice.</summary>
    [Fact]
    public void TheKindsOfAmmunitionInAWeaponAreShownInTurn()
    {
        var play = new Playing(inBattle: true, gun: "accuracySnap: 50\ntuSnap: 20\nammo: {2: {compatibleAmmo: [CLIP]}}", change: static arena =>
        {
            Belted(arena);
            var gun = arena.Battle.InventoryOf(arena.Soldier).Single(static item => item.ItemType == "GUN");
            var second = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "CLIP");
            second.AmmoQuantity = 3;
            arena.Battle.AddItem(second);
            gun.SetAmmoSlot(2, second.Id);
        });
        play.Move(Gun.X, Gun.Y);
        var begun = play.Screen.Items.AnimationFrame;
        var seen = new HashSet<(int, string)>();
        while (play.Screen.Items.AnimationFrame < begun + 45)
        {
            play.Cycle();
            seen.Add((play.Screen.Items.AnimationFrame - begun, play.Screen.AmmoText.Content));
        }
        Assert.All(seen, step => Assert.Equal((step.Item1, step.Item1 is < 20 or >= 30 and < 40 ? "ROUNDS 12" : "ROUNDS 3"), step));
        Assert.Equal(46, seen.Count);
        // Another item begins with its first again.
        play.Move(Grenade.X, Grenade.Y);
        play.Move(Gun.X, Gun.Y);
        play.Cycle();
        Assert.Equal("ROUNDS 12", play.Screen.AmmoText.Content);
    }

    [Fact]
    public void AClipTellsItsRoundsAMedikitItsSubstancesAndAnUnknownItemNothingButWhatItIs()
    {
        var play = new Playing(inBattle: true, change: static arena =>
        {
            foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToArray()) arena.Battle.RemoveItem(item);
            Lay(arena, "CLIP", 4);
        });
        play.Move(Ground.X, Ground.Y);
        play.Cycle();
        Assert.Equal(("CLIP [1]", "ROUNDS 4"), (play.Screen.ItemText.Content, play.Screen.AmmoText.Content));

        play = new Playing(inBattle: true, change: Belted, more: static rules => Replaced(rules, "- type: GRENADE\n    battleType: 4", "- type: GRENADE\n    battleType: 6"));
        var kit = Carried(play, "GRENADE");
        (kit.PainKillerQuantity, kit.StimulantQuantity, kit.HealQuantity) = (1, 2, 3);
        play.Arena.Battle.MarkChanged();
        play.Cycle();
        play.Move(Grenade.X, Grenade.Y);
        Assert.Equal("KIT 1 2 3", play.Screen.AmmoText.Content);

        play = new Playing(inBattle: true, gun: "requires: [RES_GUN]", clip: "nameAsAmmo: STR_WITH_CLIP", global: "research:\n  - {name: RES_GUN, cost: 1}");
        play.Move(Gun.X, Gun.Y);
        Assert.Equal("STR_ALIEN_ARTIFACT [2]", play.Screen.ItemText.Content);
        Alt(play, down: true);
        Assert.Equal("STR_ALIEN_ARTIFACT", play.Screen.ItemText.Content);
    }

    [Fact]
    public void TheBodyOfAnUnconsciousUnitHasItsName()
    {
        var play = new Playing(inBattle: true, more: static rules => Replaced(rules, "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n", "  - type: ALIEN\n    race: RACE_TEST\n    armor: SMALL_VEHICLE_ARMOR\n"), change: static arena =>
        {
            arena.Alien.StunLevel = 150;
            arena.Battle.CheckForCasualties(null, default);
            arena.Battle.RunStates();
            arena.Battle.AddToTile(arena.Battle.Items.Single(item => item.CorpseUnitId == arena.Alien.Id), arena.Soldier.Position!.Value);
        });
        play.Move(Ground.X, Ground.Y);
        Assert.StartsWith("TESTER [", play.Screen.ItemText.Content, StringComparison.Ordinal);
        Alt(play, down: true);
        Assert.Equal("TESTER", play.Screen.ItemText.Content);
    }

    [Theory]
    [InlineData(LeftAlt)]
    [InlineData(RightAlt)]
    public void AltTellsTheDamageOfTheItemUnderThePointer(uint key)
    {
        var play = new Playing(inBattle: true, change: Belted, clip: "power: 40\ndamageAlter: {RandomType: 6}", global: "research:\n  - {name: RES_BOMB, cost: 1}\nufopaedia:\n  - {id: GRENADE, type_id: 4, section: STR_WEAPONS, requires: [RES_BOMB]}");
        play.Move(Gun.X, Gun.Y);
        Alt(play, down: true, key);
        Assert.Equal("DAMAGE 0-80*", play.Screen.ItemText.Content);
        // The ammunition is shown as ever.
        play.Cycle();
        Assert.Equal("ROUNDS 12", play.Screen.AmmoText.Content);
        // The grenade's article is not open.
        play.Move(Grenade.X, Grenade.Y);
        Assert.Equal("DAMAGE STR_UNKNOWN", play.Screen.ItemText.Content);
        play.Move(Gun.X, Gun.Y);
        Assert.Equal("DAMAGE 0-80*", play.Screen.ItemText.Content);
        Alt(play, down: false, key);
        Assert.Equal("GUN [2]", play.Screen.ItemText.Content);
        Alt(play, down: true, key);
        Assert.Equal("DAMAGE 0-80*", play.Screen.ItemText.Content);
    }

    /// <summary>The OK button's keys, which want nothing else held and go to a text while one is edited.</summary>
    [Fact]
    public void AltWithAnotherKeyHeldOrWhileATextIsEditedTellsNoDamage()
    {
        var play = new Playing(inBattle: true, clip: "power: 40");
        play.Move(Gun.X, Gun.Y);
        foreach (var other in new[] { InputKeyModifiers.Control, InputKeyModifiers.Shift })
        {
            play.Context.Layer.Modifiers = InputKeyModifiers.Alt | other;
            play.Context.Screens.HandleInput(BattleTestSupport.Key(LeftAlt, InputKeyModifiers.Alt | other));
            Assert.Equal((other, "GUN [2]"), (other, play.Screen.ItemText.Content));
        }
        play.Context.Layer.Modifiers = InputKeyModifiers.None;
        play.Key("keyToggleQuickSearch");
        Assert.True(play.Screen.QuickSearch.IsFocused);
        Alt(play, down: true);
        Assert.Equal("GUN [2]", play.Screen.ItemText.Content);
        Alt(play, down: false);
        play.Key(Enter);
        Alt(play, down: true);
        Assert.StartsWith("DAMAGE ", play.Screen.ItemText.Content, StringComparison.Ordinal);
    }

    /// <summary>InventoryState::think: the picture goes with the ammunition. The rounds stay until the pointer acts there, as a click's release does before the click is told.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheAmmunitionsPictureGoesWhenTheWeaponUnderThePointerIsUnloaded(bool byAnotherPlayer)
    {
        var play = new Playing(inBattle: false, change: static arena =>
        {
            foreach (var item in arena.Battle.InventoryOf(arena.Soldier).Where(static item => item.Slot == "STR_LEFT_HAND").ToArray()) arena.Battle.RemoveItem(item);
        });
        play.Move(Gun.X, Gun.Y);
        play.Cycle();
        Assert.Equal(BattlePanelFixture.Grid, Playing.At(play.Screen.AmmoPicture, 0, 0));
        if (byAnotherPlayer) play.Arena.Campaign.Execute(new UseInventoryFeature(play.Arena.Soldier.Id, Carried(play, "GUN").Id, InventoryFeature.UnloadAmmo));
        else play.Click(Gun.X, Gun.Y, keys: InputKeyModifiers.Shift);
        Assert.Null(Carried(play, "GUN").AmmoSlots[0]);
        // The first step hears of it, the second shows it.
        play.Cycle();
        play.Cycle();
        Assert.Equal((0, 0), (Playing.At(play.Screen.AmmoPicture, 0, 0), Playing.At(play.Screen.AmmoPicture, 16, 24)));
        Assert.Equal(byAnotherPlayer ? "ROUNDS 12" : "", play.Screen.AmmoText.Content);
    }

    /// <summary>InventoryState::invMouseOver returns with an item held; its ammunition goes on, and the unload clears it.</summary>
    [Fact]
    public void WhatWasShownOfAnItemStaysWhileItIsHeldAndGoesWithItsUnload()
    {
        var play = new Playing(inBattle: false);
        play.Click(Gun.X, Gun.Y);
        play.Cycle();
        play.Move(200, 130);
        play.Cycle();
        Assert.NotNull(play.Screen.Items.HeldItem);
        Assert.Equal(("GUN [2]", "ROUNDS 12"), (play.Screen.ItemText.Content, play.Screen.AmmoText.Content));
        // No button is explained meanwhile.
        play.Move(play.Screen.NextButton);
        Assert.Equal("GUN [2]", play.Screen.ItemText.Content);
        foreach (var item in play.Arena.Battle.InventoryOf(play.Arena.Soldier).Where(static item => item.Slot == "STR_LEFT_HAND").ToArray()) play.Arena.Battle.RemoveItem(item);
        play.Arena.Battle.MarkChanged();
        play.Cycle();
        play.Click(play.Screen.UnloadButton);
        play.Cycle();
        Assert.Null(play.Screen.Items.HeldItem);
        Assert.Equal(("", "", 0), (play.Screen.ItemText.Content.Replace("STR_UNLOAD_WEAPON", "", StringComparison.Ordinal), play.Screen.AmmoText.Content, Playing.At(play.Screen.AmmoPicture, 0, 0)));
    }

    [Fact]
    public void AButtonUnderThePointerIsExplainedAndAnItemsPlaceDoesNotClearIt()
    {
        var play = new Playing(inBattle: false, UserOptions.Defaults.With("oxceLinks", "true"));
        var screen = play.Screen;
        play.Arena.Battle.GlobalShade = 0;
        (InteractiveSurface Button, string Text)[] buttons =
        [
            (screen.PreviousButton, "STR_PREVIOUS_UNIT"), (screen.NextButton, "STR_NEXT_UNIT"), (screen.UnloadButton, "STR_UNLOAD_WEAPON"), (screen.GroundButton, "STR_SCROLL_RIGHT"), (screen.RankButton, "STR_UNIT_STATS"),
            (screen.CreateTemplateButton, "STR_CREATE_INVENTORY_TEMPLATE"), (screen.ApplyTemplateButton, "STR_CLEAR_INVENTORY"), (screen.LinksButton, "STR_EXTENDED_LINKS"),
        ];
        foreach (var (button, text) in buttons)
        {
            play.Move(button);
            Assert.Equal(text, screen.ItemText.Content);
            play.Move(5, 130);
            Assert.Equal((text, ""), (text, screen.ItemText.Content));
        }
        play = new Playing(inBattle: false, UserOptions.Defaults.With("battleTooltips", "false"));
        play.Move(play.Screen.NextButton);
        Assert.Equal("", play.Screen.ItemText.Content);
    }

    /// <summary>InventoryState::txtTooltipInExtraOK.</summary>
    [Theory]
    [InlineData(false, 0, "STR_OK - STR_DAY")]
    [InlineData(false, 9, "STR_OK - STR_DAY*")]
    [InlineData(false, 10, "STR_OK - STR_NIGHT")]
    [InlineData(true, 10, "STR_OK")]
    public void TheOkButtonTellsTheTimeOfDayBeforeTheBattle(bool inBattle, int shade, string expected)
    {
        var play = new Playing(inBattle, change: arena => arena.Battle.GlobalShade = shade);
        play.Move(play.Screen.OkButton);
        Assert.Equal(expected, play.Screen.ItemText.Content);
    }

    [Fact]
    public void ThePaperdollUnderThePointerTellsTheArmorAlsoWithoutTheTooltips()
    {
        var options = UserOptions.Defaults.With("battleTooltips", "false");
        var play = new Playing(inBattle: true, options, soldier: "    weight: 5\n");
        play.Move(play.Screen.ArmorButton);
        Assert.Equal($"{play.Arena.Soldier.ArmorId} [5]", play.Screen.ItemText.Content);
        play.Move(5, 130);
        Assert.Equal("", play.Screen.ItemText.Content);
        // Nothing of a weight of 0, and the soldier's type where its rule says so.
        var type = play.Context.Queries.QueryUnitInfo(play.Shown)!.Soldier!.SoldierType;
        play = new Playing(inBattle: true, options, changes: $"soldiers:\n  - {{type: {type}, showTypeInInventory: true}}\n");
        play.Move(play.Screen.ArmorButton);
        Assert.Equal($"{type}: {play.Arena.Soldier.ArmorId}", play.Screen.ItemText.Content);
        play.Hold();
        play.Screen.ItemText.SetText("kept");
        play.Move(play.Screen.ArmorButton);
        Assert.Equal("kept", play.Screen.ItemText.Content);
    }

    /// <summary>Mod::getInventoryOverlapsPaperdoll: the paperdoll takes neither the pointer nor a click where a section reaches it.</summary>
    [Theory]
    [InlineData(100, 80, true)]
    [InlineData(101, 80, false)]
    [InlineData(44, 80, true)]
    [InlineData(43, 80, false)]
    [InlineData(80, 135, true)]
    [InlineData(80, 136, false)]
    [InlineData(80, 49, true)]
    [InlineData(80, 48, false)]
    public void ASectionOverThePaperdollTurnsItOff(int x, int y, bool overlaps)
    {
        var play = new Playing(inBattle: true, changes: $"invs:\n  - {{id: STR_OVER, type: 0, x: {x}, y: {y}, slots: [[0, 0]], listOrder: 50}}\n");
        Assert.Equal(overlaps, play.Context.Content!.Look.InventoryOverlapsPaperdoll);
        play.Move(80, 120);
        Assert.Equal(overlaps, play.Screen.ItemText.Content.Length == 0);
        play.Click(80, 120, Middle);
        Assert.Equal(overlaps ? "" : BattleViewModel.UfopaediaCode, play.Warning);
    }

    [Fact]
    public void AClickOnThePaperdollDropsTheHeldItemWithTheOption()
    {
        var play = new Playing(inBattle: true);
        play.Hold();
        play.Click(play.Screen.ArmorButton);
        Assert.NotNull(play.Screen.Items.HeldItem);
        play = new Playing(inBattle: true, UserOptions.Defaults.With("oxceInventoryDropItemOverPaperdoll", "true").With("showMoreStatsInInventoryView", "true"));
        play.Click(play.Screen.ArmorButton);
        Assert.Equal("STR_RIGHT_HAND", Carried(play, "GUN").Slot);
        play.Hold();
        play.Click(play.Screen.ArmorButton);
        Assert.Null(play.Screen.Items.HeldItem);
        Assert.Contains(play.Screen.Items.View!.Ground, static item => item.ItemType == "GUN");
        Assert.Equal($"WEIGHT {play.Screen.Items.View!.CarriedWeight()} OF {play.Screen.Items.View.Strength}", play.Screen.Weight.Content);
        play.Cycle();
        Assert.Equal("", play.Screen.AmmoText.Content);
    }

    /// <summary>btnArmorClick by its key, which the OK button has: it drops also where a section over the paperdoll hides the armor's button, and without an item it needs a base.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void TheArmorsKeyDropsTheHeldItemWithTheOption(bool option, bool overlaps)
    {
        var play = new Playing(inBattle: true, UserOptions.Defaults.With("oxceInventoryDropItemOverPaperdoll", option ? "true" : "false"),
            changes: overlaps ? "invs:\n  - {id: STR_OVER, type: 0, x: 80, y: 120, slots: [[0, 0]], listOrder: 50}\n" : "");
        Assert.Equal(overlaps, play.Context.Content!.Look.InventoryOverlapsPaperdoll);
        play.Key("keyInventoryArmor");
        Assert.Equal(("STR_RIGHT_HAND", ""), (Carried(play, "GUN").Slot, play.Warning));
        play.Hold();
        play.Key("keyInventoryArmor");
        Assert.Equal(option, play.Screen.Items.HeldItem is null);
        Assert.Equal(option, play.Screen.Items.View!.Ground.Any(static item => item.ItemType == "GUN"));
    }

    [Fact]
    public void ACopiedTemplateIsPutOnAnotherUnitAndAnEmptyOneClears()
    {
        var play = new Playing(inBattle: false, UserOptions.Defaults.With("showMoreStatsInInventoryView", "true"), mates: 1, change: static arena =>
        {
            foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToArray()) arena.Battle.RemoveItem(item);
            var clip = Lay(arena, "CLIP");
            (clip.OwnerUnitId, clip.Slot, clip.SlotX, clip.Tile) = (arena.Soldier.Id, "STR_BELT", 1, null);
        });
        var (screen, heard) = (play.Screen, 0);
        play.Context.PlaySound = _ => heard++;
        play.Click(screen.CreateTemplateButton);
        Assert.Equal(1, heard);
        Assert.Equal((BattlePanelFixture.CopiedButton, BattlePanelFixture.PasteTemplateButton), (Playing.At(screen.CreateTemplateButton, 5, 5), Playing.At(screen.ApplyTemplateButton, 5, 5)));
        play.Move(screen.ApplyTemplateButton);
        Assert.Equal("STR_APPLY_INVENTORY_TEMPLATE", screen.ItemText.Content);
        // The mate has no clip to take on its tile.
        play.Click(screen.NextButton);
        play.Click(screen.ApplyTemplateButton);
        var sent = Assert.Single(play.Sent.OfType<ApplyInventoryLayout>());
        Assert.Equal((play.Mates[0].Id, "CLIP", "STR_BELT", 1), (sent.UnitId, Assert.Single(sent.Layout).ItemType, sent.Layout[0].Slot, sent.Layout[0].SlotX));
        Assert.Equal(("STR_NOT_ENOUGH_ITEMS_FOR_TEMPLATE", 2), (play.Warning, heard));
        play.Click(screen.NextButton);
        play.Click(screen.ApplyTemplateButton);
        Assert.Equal("CLIP", Assert.Single(screen.Items.View!.Carried).ItemType);
        // An empty one, copied of the mate.
        play.Click(screen.NextButton);
        play.Click(screen.CreateTemplateButton);
        Assert.Equal((BattlePanelFixture.CopyButton, BattlePanelFixture.PasteButton), (Playing.At(screen.CreateTemplateButton, 5, 5), Playing.At(screen.ApplyTemplateButton, 5, 5)));
        play.Click(screen.NextButton);
        play.Click(screen.ApplyTemplateButton);
        Assert.Empty(screen.Items.View!.Carried);
        Assert.Contains(Found(screen), static item => item.ItemType == "CLIP");
        Assert.Equal($"WEIGHT {screen.Items.View.CarriedWeight()} OF {screen.Items.View.Strength}", screen.Weight.Content);
    }

    /// <summary>The changes of all that a unit carries arrange the ground anew, which has no gaps then.</summary>
    [Fact]
    public void ATemplateArrangesTheGround()
    {
        var play = new Playing(inBattle: false, Key("keyInvClear", 282), change: static arena =>
        {
            foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToArray()) arena.Battle.RemoveItem(item);
            var clip = Lay(arena, "CLIP");
            (clip.OwnerUnitId, clip.Slot, clip.Tile) = (arena.Soldier.Id, "STR_BELT", null);
            Lay(arena, "GRENADE");
            Lay(arena, "GRENADE").FuseTimer = 3;
        });
        var (screen, taken) = (play.Screen, Carried(play, "CLIP").Id);
        play.Click(screen.CreateTemplateButton);
        play.Key("keyInvClear");
        // The first of the ground.
        Assert.Equal((0, 0), screen.Items.Ground.PlaceOf(taken));
        play.Click(screen.ApplyTemplateButton);
        var places = Places();
        Assert.Equal(2, places.Length);
        screen.Items.ArrangeGround(0);
        Assert.Equal(Places(), places);

        (int, int)?[] Places() => [.. screen.Items.View!.Ground.Select(item => screen.Items.Ground.PlaceOf(item.ItemId))];
    }

    /// <summary>InventoryState::invMouseOut, over a base resolution that is larger than the screen.</summary>
    [Fact]
    public void WhatWasShownGoesWithThePointer()
    {
        var play = new Playing(inBattle: false, UserOptions.Defaults.With("battlescapeScale", "2"));
        var items = play.Screen.Items;
        play.Move(items.X + Gun.X, items.Y + Gun.Y);
        play.Cycle();
        Assert.Equal(("GUN [2]", "ROUNDS 12"), (play.Screen.ItemText.Content, play.Screen.AmmoText.Content));
        play.Move(items.X - 20, items.Y + Gun.Y);
        play.Cycle();
        Assert.Equal(("", "", null, BattlePanelFixture.CopyButton), (play.Screen.ItemText.Content, play.Screen.AmmoText.Content, items.HoveredItem, Playing.At(play.Screen.CreateTemplateButton, 5, 5)));
    }

    [Fact]
    public void TheKeysClearAndEquipAUnitBeforeTheBattleWithNothingHeld()
    {
        var options = Key("keyInvClear", 282, Key("keyInvAutoEquip", 283, Key("keyInvCreateTemplate", 284, Key("keyInvApplyTemplate", 285))));
        foreach (var inBattle in new[] { false, true })
        {
            var play = new Playing(inBattle, options);
            var heard = 0;
            play.Context.PlaySound = _ => heard++;
            play.Hold();
            foreach (var key in new[] { "keyInvClear", "keyInvAutoEquip", "keyInvCreateTemplate", "keyInvApplyTemplate" }) play.Key(key);
            // The copy sends nothing, but sounds.
            Assert.Equal(0, heard);
            Assert.DoesNotContain(play.Sent, static command => command is ClearInventory or AutoEquipInventory or ApplyInventoryLayout);
            play.Click(Gun.X, Gun.Y, Right);
            heard = 0;
            foreach (var key in new[] { "keyInvClear", "keyInvAutoEquip", "keyInvCreateTemplate", "keyInvApplyTemplate" }) play.Key(key);
            var unit = play.Arena.Soldier.Id;
            Assert.Equal(inBattle ? [] : [new ClearInventory(unit), new AutoEquipInventory(unit)], play.Sent.Where(static command => command is ClearInventory or AutoEquipInventory));
            Assert.Equal((inBattle ? 0 : 1, inBattle ? 0 : 4), (play.Sent.OfType<ApplyInventoryLayout>().Count(), heard));
        }
    }

    [Fact]
    public void ARefusedTemplateShowsItsCode()
    {
        var play = new Playing(inBattle: false, answer: static command => command is ApplyInventoryLayout ? new CampaignCommandResult([CampaignActionBlocked.From(new CampaignReason("battle.test-refusal", "No."))]) : null);
        play.Click(play.Screen.ApplyTemplateButton);
        Assert.Equal("battle.test-refusal", play.Warning);
        // Its own text, where it has one.
        play = new Playing(inBattle: false, answer: static command => command is ApplyInventoryLayout ? new CampaignCommandResult([CampaignActionBlocked.From(new CampaignReason("battle.test-refusal", "No.") { TextKey = "STR_TEST_REFUSAL" })]) : null);
        play.Click(play.Screen.ApplyTemplateButton);
        Assert.Equal("STR_TEST_REFUSAL", play.Warning);
    }

    /// <summary>InventoryState::refreshMouse: the item that a change puts under a resting pointer, or takes from it.</summary>
    [Fact]
    public void AChangeUnderAPointerThatRestsIsShown()
    {
        var play = new Playing(inBattle: false, mates: 1, change: Belted);
        play.Move(Grenade.X, Grenade.Y);
        Assert.Equal("GRENADE [1]", play.Screen.ItemText.Content);
        play.Key("keyBattleNextUnit");
        Assert.Equal((play.Mates[0].Id, ""), (play.Shown, play.Screen.ItemText.Content));
        play.Key("keyBattleNextUnit");
        Assert.Equal("GRENADE [1]", play.Screen.ItemText.Content);
    }

    [Fact]
    public void ATemplatesKeyUnderAPointerThatRestsShowsWhatIsThereNow()
    {
        var play = new Playing(inBattle: false, Key("keyInvClear", 282, Key("keyInvCreateTemplate", 284, Key("keyInvApplyTemplate", 285))), change: Belted);
        var screen = play.Screen;
        play.Move(Gun.X, Gun.Y);
        play.Cycle();
        play.Key("keyInvCreateTemplate");
        play.Cycle();
        // The ammunition stays in the place of the buttons.
        Assert.Equal((0, 0, BattlePanelFixture.Grid), (Playing.At(screen.CreateTemplateButton, 5, 5), Playing.At(screen.ApplyTemplateButton, 5, 5), Playing.At(screen.AmmoPicture, 0, 0)));
        play.Move(Grenade.X, Grenade.Y);
        Assert.Equal((BattlePanelFixture.CopiedButton, "GRENADE [1]"), (Playing.At(screen.CreateTemplateButton, 5, 5), screen.ItemText.Content));
        play.Key("keyInvClear");
        Assert.Equal((null, ""), (screen.Items.HoveredItem, screen.ItemText.Content));
        play.Key("keyInvApplyTemplate");
        Assert.Equal("GRENADE [1]", screen.ItemText.Content);
    }

    [Fact]
    public void ASoldierIsRenamedByEachKeyFromItsNameWithoutTheStatString()
    {
        var play = new Playing(inBattle: false, UserOptions.Defaults.With("oxceLinks", "true"));
        var (screen, unit) = (play.Screen, play.Arena.Soldier.Id);
        var name = play.Context.Queries.QueryUnitInfo(unit)!.SoldierName!;
        screen.NameEdit.SetText("with a string");
        play.Click(screen.NameEdit.X + 5, screen.NameEdit.Y + 5);
        Assert.Equal((true, false, name), (screen.NameEdit.IsFocused, screen.LinksButton.Visible, screen.NameEdit.Content));
        // A digit is no layout's then; the caret's keys change nothing.
        Type(play, "7X");
        play.Key(0x40000050);
        Assert.Equal([new RenameSoldier(unit, name + "7"), new RenameSoldier(unit, name + "7X")], play.Sent.OfType<RenameSoldier>());
        Assert.Equal(("", name + "7X"), (play.Warning, play.Context.Queries.QueryUnitInfo(unit)!.SoldierName));
        play.Key(Enter);
        Assert.Equal((false, play.Screen), (screen.NameEdit.IsFocused, play.Top));
    }

    /// <summary>The host alone knows the name without the stat string: while it runs another player's command no edit begins, and what is typed is sent after it.</summary>
    [Fact]
    public void WhileTheHostRunsAnotherCommandNoNameBeginsAndWhatIsTypedIsSentAfterIt()
    {
        var play = new Playing(inBattle: true, UserOptions.Defaults.With("oxceLinks", "true"), scheduler: new());
        var (screen, unit) = (play.Screen, play.Arena.Soldier.Id);
        var name = play.Context.Queries.QueryUnitInfo(unit)!.SoldierName!;
        screen.NameEdit.SetText("with a string");
        var end = play.Occupy();
        // The links' button lies over the end of the name, and its press is no edit's.
        play.Click(screen.LinksButton.X, screen.NameEdit.Y + 5);
        Assert.Equal((false, true, ""), (screen.NameEdit.IsFocused, screen.LinksButton.Visible, play.Warning));
        play.Opened<ExtendedInventoryLinksState>();
        play.Key("keyCancel");
        Press();
        Assert.Equal((false, true, "with a string", SessionReasons.CommandRunning), (screen.NameEdit.IsFocused, screen.LinksButton.Visible, screen.NameEdit.Content, play.Warning));
        end();
        play.Cycle();
        Press();
        Assert.Equal((true, name), (screen.NameEdit.IsFocused, screen.NameEdit.Content));
        end = play.Occupy();
        Type(play, "7X");
        play.Key(Enter);
        play.Cycle();
        Assert.Empty(play.Sent.OfType<RenameSoldier>());
        end();
        play.Cycle();
        play.Cycle();
        Assert.Equal([new RenameSoldier(unit, name + "7X")], play.Sent.OfType<RenameSoldier>());
        Assert.Equal((name + "7X", play.Screen), (play.Context.Queries.QueryUnitInfo(unit)!.SoldierName, play.Top));

        void Press() => play.Click(screen.NameEdit.X + 5, screen.NameEdit.Y + 5);
    }

    /// <summary>A press in the very step in which the command ended comes before the screen's own look at the host.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANameTypedWhileTheHostRanAnotherCommandIsSentBeforeAnOkOrANewEdit(bool ok)
    {
        var play = new Playing(inBattle: true, scheduler: new());
        var (screen, unit) = (play.Screen, play.Arena.Soldier.Id);
        var name = play.Context.Queries.QueryUnitInfo(unit)!.SoldierName!;
        play.Click(screen.NameEdit.X + 5, screen.NameEdit.Y + 5);
        var end = play.Occupy();
        Type(play, "7");
        play.Key(Enter);
        end();
        if (ok) play.Click(screen.OkButton);
        else play.Click(screen.NameEdit.X + 5, screen.NameEdit.Y + 5);
        Assert.Equal((ok, name + "7"), (play.Top is BattlescapeState, play.Context.Queries.QueryUnitInfo(unit)!.SoldierName));
        if (!ok) Assert.Equal(name + "7", screen.NameEdit.Content);
    }

    [Fact]
    public void ARefusedNameShowsItsCodeAndAUnitThatIsNoSoldierKeepsItsName()
    {
        var play = new Playing(inBattle: true, mates: 1, answer: static command => command is RenameSoldier ? new CampaignCommandResult([CampaignActionBlocked.From(new CampaignReason("battle.test-refusal", "No."))]) : null);
        play.Click(play.Screen.NameEdit.X + 5, play.Screen.NameEdit.Y + 5);
        Type(play, "X");
        Assert.Equal("battle.test-refusal", play.Warning);
        play.Key(Enter);
        play.Click(play.Screen.NextButton);
        play.Click(play.Screen.NameEdit.X + 5, play.Screen.NameEdit.Y + 5);
        Type(play, "XY");
        Assert.Single(play.Sent.OfType<RenameSoldier>());
    }

    /// <summary>InventoryState::edtSoldierPress: the links' button lies over the end of the name.</summary>
    [Fact]
    public void APressOnTheLinksButtonDoesNotBeginTheName()
    {
        var play = new Playing(inBattle: true, UserOptions.Defaults.With("oxceLinks", "true"));
        play.Click(play.Screen.LinksButton.X, play.Screen.NameEdit.Y + 5);
        Assert.Equal((false, true), (play.Screen.NameEdit.IsFocused, play.Screen.LinksButton.Visible));
        play = new Playing(inBattle: true);
        play.Click(play.Screen.LinksButton.X, play.Screen.NameEdit.Y + 5);
        Assert.True(play.Screen.NameEdit.IsFocused);
    }

    /// <summary>InventoryState::btnQuickSearchToggle and btnQuickSearchApply: the ground is found when the text is entered, not at each key.</summary>
    [Fact]
    public void TheQuickSearchFindsTheGroundsItemsOnceItIsEntered()
    {
        var play = new Playing(inBattle: false, change: static arena =>
        {
            Lay(arena, "CLIP");
            Lay(arena, "GRENADE");
        });
        var (screen, all) = (play.Screen, Found(play.Screen).Count());
        Assert.False(screen.QuickSearch.Visible);
        play.Key("keyToggleQuickSearch");
        Assert.Equal((true, true), (screen.QuickSearch.Visible, screen.QuickSearch.IsFocused));
        Type(play, "clip");
        Assert.Equal(all, Found(screen).Count());
        Type(play, "0");
        play.Key(8);
        Assert.Equal("", play.Warning);
        play.Key(Enter);
        Assert.Equal("CLIP", Assert.Single(Found(screen)).ItemType);
        // The key again takes it away with what it found.
        play.Key("keyToggleQuickSearch");
        Assert.Equal((false, "", all), (screen.QuickSearch.Visible, screen.QuickSearch.Content, Found(screen).Count()));
        // Escape clears it and stays in the inventory.
        play.Key("keyToggleQuickSearch");
        Type(play, "clip");
        play.Key(Enter);
        play.Click(screen.QuickSearch);
        play.Key(Escape);
        Assert.Equal((all, true, screen), (Found(screen).Count(), screen.QuickSearch.Visible, play.Top));
        Assert.True(new Playing(inBattle: true, UserOptions.Defaults.With("oxceQuickSearchButton", "true")).Screen.QuickSearch.Visible);
    }

    [Fact]
    public void TheLinesOfTheUnitsValuesAreTheModsBeforeTheBattle()
    {
        var more = UserOptions.Defaults.With("showMoreStatsInInventoryView", "true");
        static void Change(Arena arena) => arena.Soldier.Stats = arena.Soldier.Stats with { Firing = 51, Throwing = 52, Melee = 53, Reactions = 54, PsiSkill = 55, PsiStrength = 56 };
        static string Lines(params int[] kinds) => "interfaces:\n  - type: inventory\n    elements:\n" + string.Concat(kinds.Select(static (kind, line) => $"      - {{id: textStatLine{line + 1}, custom: {kind}}}\n"));
        var play = new Playing(inBattle: false, more, change: Change, adjust: WithPsiSkill(0));
        // This soldier has no psi skill of its own.
        Assert.Equal(["ACC 51", "REA 54", "", ""], play.Screen.StatLines.Select(static line => line.Content));
        Assert.All(play.Screen.StatLines, static line => Assert.True(line.Visible));
        play = new Playing(inBattle: false, more, change: Change, adjust: WithPsiSkill(1));
        Assert.Equal(["ACC 51", "REA 54", "SKILL 55", "STRENGTH 56"], play.Screen.StatLines.Select(static line => line.Content));
        play = new Playing(inBattle: false, more, change: Change, adjust: WithPsiSkill(1), changes: Lines(11, 12, 13, 14));
        Assert.Equal(["FIR 51", "THR 52", "MEL 53", "PSI 56/55"], play.Screen.StatLines.Select(static line => line.Content));
        // A skill below 0 is shown as 0.
        play = new Playing(inBattle: false, more, change: static arena => arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = -5, PsiStrength = 56 }, adjust: WithPsiSkill(1), changes: Lines(14));
        Assert.Equal("PSI 56/0", play.Screen.StatLines[0].Content);
        Assert.All(new Playing(inBattle: true, more).Screen.StatLines, static line => Assert.False(line.Visible));
        Assert.All(new Playing(inBattle: false).Screen.StatLines, static line => Assert.False(line.Visible));
    }

    [Fact]
    public void TheUnitsPlaceIsToldWithTheOption()
    {
        Assert.Equal("", new Playing(inBattle: false).Screen.Place.Content);
        var play = new Playing(inBattle: false, UserOptions.Defaults.With("oxceInventoryShowUnitSlot", "true"), mates: 1);
        Assert.StartsWith("SLOT 1 OF ", play.Screen.Place.Content, StringComparison.Ordinal);
        play.Click(play.Screen.NextButton);
        Assert.Equal("SLOT 3 OF 99", play.Screen.Place.Content);
    }

    /// <summary>InventoryState::btnGroundClickForward: the key is at no place, which counts as the left half.</summary>
    [Fact]
    public void TheGroundsButtonIsSplitWithTheOption()
    {
        var play = new Playing(inBattle: true, UserOptions.Defaults.With("oxceInventorySplitScrollButton", "true"), change: static arena =>
        {
            for (var index = 0; index < 70; index++) arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { Tile = arena.Soldier.Position, Slot = "STR_GROUND", FuseTimer = index });
        });
        var (button, ground) = (play.Screen.GroundButton, play.Screen.Items.Ground);
        play.Click(button.X + button.Width - 3, button.Y + 5);
        Assert.NotEqual(0, ground.Offset);
        play.Click(button.X + 3, button.Y + 5);
        Assert.Equal(0, ground.Offset);
        play.Click(button.X + button.Width - 3, button.Y + 5);
        play.Key("keyBattleRight");
        Assert.Equal(0, ground.Offset);
    }
}
