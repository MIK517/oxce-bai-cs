using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 4 S9: <c>InventoryLoadState</c>, <c>InventorySaveState</c>, <c>InventoryPersonalState</c>, <c>ExtendedInventoryLinksState</c>, and the number keys and the personal layout's keys of
/// <c>InventoryState</c>.
/// </summary>
public sealed partial class InventoryStateTests
{
    private const int Load = 282, Save = 283, SaveOwn = 284, LoadOwn = 285, ShowOwn = 286;

    /// <summary>Keys of their own from F1.</summary>
    private static UserOptions LayoutKeys(UserOptions? options = null) =>
        Key("keyInventoryLoad", Load, Key("keyInventorySave", Save, Key("keyInvSavePersonalEquipment", SaveOwn, Key("keyInvLoadPersonalEquipment", LoadOwn, Key("keyInvShowPersonalEquipment", ShowOwn, options)))));

    private static SoldierLayoutItem Entry(string type, string slot, params string[] ammo) => new(type, slot, 0, 0, [.. ammo, .. Enumerable.Repeat("", 4 - ammo.Length)], -1, false);

    private static void Store(Playing play, int index, string name, string armor, params SoldierLayoutItem[] items) => play.Arena.Campaign.SetGlobalEquipmentLayout(index, new(name, armor, items));

    private static void StoreOwn(Playing play, string armor, params SoldierLayoutItem[] items) =>
        Assert.True(play.Arena.Campaign.ChangeSoldier(play.Arena.Soldier.SoldierId!.Value, state => state with { PersonalEquipmentLayout = items, PersonalEquipmentArmor = armor }));

    private static Func<int> Hear(Playing play)
    {
        var heard = 0;
        play.Context.PlaySound = _ => heard++;
        return () => heard;
    }

    private static IEnumerable<string> Rows(TextList list) => Enumerable.Range(0, list.TextRowCount).Select(row => string.Join('|', Enumerable.Range(0, list.CellCount(row)).Select(cell => list.GetCellText(row, cell))));

    private static string[] Drawn(ScreenState screen) => [.. screen.Surfaces.Select(static (surface, index) => ScreenHarness.Describe(index, surface))];

    private static void ClickRow(Playing play, TextList list, int row, byte button = 1) => play.Click(list.X + 20, list.GetRowY(row) + 2, button);

    private static T Pressed<T>(Playing play, string key)
        where T : ScreenState
    {
        play.Key(key);
        return play.Opened<T>();
    }

    // ---- the windows ----

    [Fact]
    public void TheLoadWindowIsLaidOutAsInTheReference()
    {
        var play = new Playing(inBattle: false, LayoutKeys().With("oxceMaxEquipmentLayoutTemplates", "10"));
        Store(play, 1, "ALPHA", "STR_TEST_ARMOR", Entry("GUN", "STR_RIGHT_HAND"));
        Store(play, 2, "", "", Entry("GUN", "STR_RIGHT_HAND"));
        Store(play, 3, "KEPT", "STR_TEST_ARMOR");
        var window = Pressed<InventoryLoadState>(play, "keyInventoryLoad");
        Assert.Equal(["EMPTY 1", "[VEST] ALPHA", "UNNAMED 3", "[VEST] EMPTY 4", "EMPTY 5", "EMPTY 6", "EMPTY 7", "EMPTY 8", "EMPTY 9", "EMPTY 10"], Rows(window.List));
        Assert.Equal(
        [
            "#0 messageWindowBorder Window 40,37 240x136 visible color=12 innerColor=0",
            "#1 messageWindows Text 45,47 230x16 visible color=13 secondaryColor=14 \"STR_LOAD_EQUIPMENT_TEMPLATE\"",
            "#3 messageWindowButtons TextButton 90,148 120x16 visible color=15 textColor=16 \"STR_CANCEL_UC\"",
        ], Drawn(window).Where(static (_, index) => index != 2));
        Assert.StartsWith("#2 optionLists TextList 48,60 208x80 visible color=86 secondaryColor=87 arrowColor=88 ", Drawn(window)[2], StringComparison.Ordinal);
        CheckCommon(play, window);
        Assert.Equal(192, window.List.Cell(0, 0).Width);
    }

    /// <summary>Mod.cpp:2483.</summary>
    [Theory]
    [InlineData("50", 50)]
    [InlineData("60", 20)]
    [InlineData("35", 20)]
    [InlineData("0", 20)]
    public void ANumberOfLayoutsThatIsNotTenToFiftyInTensCountsAsTwenty(string option, int shown)
    {
        var play = new Playing(inBattle: false, LayoutKeys().With("oxceMaxEquipmentLayoutTemplates", option));
        Assert.Equal(shown, Pressed<InventoryLoadState>(play, "keyInventoryLoad").List.TextRowCount);
    }

    private static void CheckCommon(Playing play, InventoryLayoutWindow window)
    {
        Assert.Equal((TextHorizontalAlign.Center, true, true, 8, WindowPopup.Both), (window.Title.Align, window.Title.HighContrast, window.List.Selectable, window.List.Margin, window.Window.Popup));
        Assert.True(window.List.Cell(0, 0).HighContrast);
        Assert.Same(play.Context.Layer.Content.GetSurface("TAC00.SCR"), window.Window.Background);
        // The inventory is seen beside it.
        Assert.False(window.IsScreen);
        Assert.Equal(play.Screen.Palette[20], window.Palette[20]);
    }

    [Fact]
    public void ARowOfTheLoadWindowIsPutOnTheUnitWhenTheWindowHasClosedWithoutASound()
    {
        var play = new Playing(inBattle: false, LayoutKeys());
        Store(play, 1, "ALPHA", "STR_TEST_ARMOR", Entry("GRENADE", "STR_BELT"), Entry("GRENADE", "STR_RIGHT_HAND"), Entry("GRENADE", "STR_LEFT_HAND"));
        var (heard, armor) = (Hear(play), play.Arena.Soldier.ArmorId);
        var window = Pressed<InventoryLoadState>(play, "keyInventoryLoad");
        Assert.Equal(20, window.List.TextRowCount);
        ClickRow(play, window.List, 1, Right);
        Assert.Same(window, play.Top);
        ClickRow(play, window.List, 1);
        Assert.Same(play.Screen, play.Top);
        play.Cycle();
        Assert.Equal(new LoadGlobalInventoryLayout(play.Arena.Soldier.Id, 1), Assert.Single(play.Sent.OfType<LoadGlobalInventoryLayout>()));
        Assert.Equal(("STR_NOT_ENOUGH_ITEMS_FOR_TEMPLATE", 0, armor), (play.Warning, heard(), play.Arena.Soldier.ArmorId));
        Assert.Equal("GRENADE", Assert.Single(play.Screen.Items.View!.Carried).ItemType);
        Assert.Equal((0, 0), play.Screen.Items.Ground.PlaceOf(play.Screen.Items.View.Ground[0].ItemId));
        // Once only.
        play.Screen.Init();
        Assert.Single(play.Sent.OfType<LoadGlobalInventoryLayout>());
    }

    [Theory]
    [InlineData("keyInventoryLoad")]
    [InlineData("keyInventorySave")]
    [InlineData("keyInvShowPersonalEquipment")]
    public void TheWindowsAreCancelledByTheButtonAndTheKey(string key)
    {
        var play = new Playing(inBattle: false, LayoutKeys());
        play.Key(key);
        play.Click(play.Opened<InventoryLayoutWindow>().Cancel);
        play.Cycle();
        Assert.Same(play.Screen, play.Top);
        play.Key(key);
        play.Opened<InventoryLayoutWindow>();
        play.Key("keyCancel");
        play.Cycle();
        Assert.Same(play.Screen, play.Top);
        Assert.DoesNotContain(play.Sent, static command => command is LoadGlobalInventoryLayout or SaveGlobalInventoryLayout);
    }

    [Fact]
    public void TheSaveWindowIsLaidOutAsInTheReference()
    {
        var play = new Playing(inBattle: false, LayoutKeys().With("oxceMaxEquipmentLayoutTemplates", "10"));
        Store(play, 1, "ALPHA", "STR_TEST_ARMOR", Entry("GUN", "STR_RIGHT_HAND"));
        var window = Pressed<InventorySaveState>(play, "keyInventorySave");
        Assert.Equal(["EMPTY 1", "[VEST] ALPHA", "EMPTY 3"], Rows(window.List).Take(3));
        Assert.Equal(10, window.List.TextRowCount);
        var drawn = Drawn(window);
        Assert.Equal(
        [
            "#0 messageWindowBorder Window 40,37 240x136 visible color=12 innerColor=0",
            "#1 messageWindows Text 45,47 230x16 visible color=13 secondaryColor=14 \"STR_SAVE_EQUIPMENT_TEMPLATE\"",
            "#3 messageWindowButtons TextButton 201,148 70x16 visible color=15 textColor=16 \"STR_CANCEL_UC\"",
            "#4 messageWindowButtons TextButton 50,148 70x16 visible color=15 textColor=16 \"STR_SAVE_UC\"",
            "#5 messageWindowButtons TextButton 126,148 70x16 visible color=15 textColor=16 \"STR_SAVE_UC+\"",
        ], drawn.Where(static (_, index) => index is not (2 or 6)));
        Assert.StartsWith("#2 optionLists TextList 48,60 208x80 visible color=86 secondaryColor=87 ", drawn[2], StringComparison.Ordinal);
        Assert.Equal((188, 9, false, (byte)87, true), (window.Edit.Width, window.Edit.Height, window.Edit.Visible, window.Edit.Color, window.Edit.Label.HighContrast));
        CheckCommon(play, window);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANameTypedOverARowIsSavedWithWhatTheUnitCarriesAlsoInABattle(bool inBattle)
    {
        var play = new Playing(inBattle, LayoutKeys());
        Store(play, 1, "ALPHA", "STR_TEST_ARMOR", Entry("GRENADE", "STR_BELT"));
        var (heard, unit) = (Hear(play), play.Arena.Soldier);
        var window = Pressed<InventorySaveState>(play, "keyInventorySave");
        // Nothing is chosen yet.
        play.Click(window.Save);
        play.Click(window.SaveWithArmor);
        Assert.Same(window, play.Top);
        ClickRow(play, window.List, 1);
        Assert.Equal(("ALPHA", "", true, true, false), (window.Edit.Content, window.List.GetCellText(1, 0), window.Edit.Visible, window.Edit.IsFocused, window.List.Scrolling));
        Assert.Equal((window.List.GetColumnX(0), window.List.GetRowY(1)), (window.Edit.X, window.Edit.Y));
        Type(play, "7");
        play.Key(Enter);
        Assert.Same(play.Screen, play.Top);
        play.Cycle();
        // Its own keys are not the inventory's.
        Assert.Equal(new SaveGlobalInventoryLayout(unit.Id, 1, "ALPHA7", false), Assert.Single(play.Sent.OfType<SaveGlobalInventoryLayout>()));
        Assert.DoesNotContain(play.Sent, static command => command is LoadGlobalInventoryLayout);
        Assert.Equal(("", 0), (play.Warning, heard()));
        // With its armor, by the keypad's Enter and by both buttons.
        window = Pressed<InventorySaveState>(play, "keyInventorySave");
        Assert.Equal("ALPHA7", window.List.GetCellText(1, 0));
        ClickRow(play, window.List, 1);
        play.Click(window.SaveWithArmor);
        Assert.Equal(new SaveGlobalInventoryLayout(unit.Id, 1, "ALPHA7", true), play.Sent.OfType<SaveGlobalInventoryLayout>().Last());
        window = Pressed<InventorySaveState>(play, "keyInventorySave");
        ClickRow(play, window.List, 0);
        Assert.Equal("EMPTY 1", window.Edit.Content);
        play.Click(window.Save);
        Assert.Equal(new SaveGlobalInventoryLayout(unit.Id, 0, "EMPTY 1", false), play.Sent.OfType<SaveGlobalInventoryLayout>().Last());
        window = Pressed<InventorySaveState>(play, "keyInventorySave");
        ClickRow(play, window.List, 2);
        play.Key(TextEdit.KeyKeypadEnter);
        Assert.Equal(new SaveGlobalInventoryLayout(unit.Id, 2, "EMPTY 3", false), play.Sent.OfType<SaveGlobalInventoryLayout>().Last());
        Assert.Equal(4, play.Sent.OfType<SaveGlobalInventoryLayout>().Count());
    }

    [Fact]
    public void AnotherRowGivesTheFirstItsTextBackAndARightPressTakesTheEditAway()
    {
        var play = new Playing(inBattle: false, LayoutKeys());
        Store(play, 1, "ALPHA", "STR_TEST_ARMOR", Entry("GRENADE", "STR_BELT"));
        var window = Pressed<InventorySaveState>(play, "keyInventorySave");
        ClickRow(play, window.List, 1);
        ClickRow(play, window.List, 2);
        Assert.Equal(("[VEST] ALPHA", "", "EMPTY 3", window.List.GetRowY(2)), (window.List.GetCellText(1, 0), window.List.GetCellText(2, 0), window.Edit.Content, window.Edit.Y));
        ClickRow(play, window.List, 3, Right);
        Assert.Equal(("EMPTY 3", "EMPTY 4", "", false, false, true), (window.List.GetCellText(2, 0), window.List.GetCellText(3, 0), window.Edit.Content, window.Edit.Visible, window.Edit.IsFocused, window.List.Scrolling));
        // Nothing is chosen any more.
        play.Click(window.Save);
        Assert.Same(window, play.Top);
    }

    /// <summary>A deliberate difference (ADR 0056): in the reference any press chooses the row, and the buttons then save over its layout under an empty name.</summary>
    [Theory]
    [InlineData(Right)]
    [InlineData(Middle)]
    public void OnlyALeftPressChoosesARowToSaveIn(byte button)
    {
        var play = new Playing(inBattle: false, LayoutKeys());
        Store(play, 1, "ALPHA", "STR_TEST_ARMOR", Entry("GRENADE", "STR_BELT"));
        var window = Pressed<InventorySaveState>(play, "keyInventorySave");
        ClickRow(play, window.List, 1, button);
        play.Click(window.Save);
        play.Click(window.SaveWithArmor);
        Assert.Equal((window, false, "[VEST] ALPHA"), (play.Top, window.Edit.Visible, window.List.GetCellText(1, 0)));
        Assert.DoesNotContain(play.Sent, static command => command is SaveGlobalInventoryLayout);
        // With an edit open, the row under the pointer is not chosen either: the middle button leaves the edit where it is, and the right one ends it.
        ClickRow(play, window.List, 2);
        ClickRow(play, window.List, 1, button);
        Assert.Equal("[VEST] ALPHA", window.List.GetCellText(1, 0));
        play.Click(window.Save);
        SaveGlobalInventoryLayout[] saved = button == Middle ? [new(play.Arena.Soldier.Id, 2, "EMPTY 3", false)] : [];
        Assert.Equal(saved, play.Sent.OfType<SaveGlobalInventoryLayout>());
    }

    [Fact]
    public void ARefusedSaveShowsItsCodeInTheInventory()
    {
        var play = new Playing(inBattle: false, LayoutKeys(), answer: static command => command is SaveGlobalInventoryLayout or SavePersonalInventoryLayout ? Refusing : null);
        var window = Pressed<InventorySaveState>(play, "keyInventorySave");
        ClickRow(play, window.List, 1);
        play.Key(Enter);
        Assert.Equal((play.Screen, "battle.test-refusal"), (play.Top, play.Warning));
        play.Cycle();
        var heard = Hear(play);
        play.Screen.Items.ShowWarning("none");
        play.Key("keyInvSavePersonalEquipment");
        Assert.Equal(("battle.test-refusal", 0), (play.Warning, heard()));
    }

    /// <summary>Another player's command ends by itself: the window keeps the name for another try.</summary>
    [Fact]
    public void ASaveWhileTheHostRunsAnotherCommandLeavesTheWindowWithItsName()
    {
        var play = new Playing(inBattle: true, LayoutKeys(), scheduler: new());
        var window = Pressed<InventorySaveState>(play, "keyInventorySave");
        ClickRow(play, window.List, 1);
        var typed = window.Edit.Content;
        Type(play, "7");
        var end = play.Occupy();
        play.Key(Enter);
        play.Click(window.SaveWithArmor);
        play.Cycle();
        Assert.Equal((window, typed + "7", SessionReasons.CommandRunning), (play.Top, window.Edit.Content, play.Warning));
        end();
        play.Click(window.Save);
        Assert.Same(play.Screen, play.Top);
        play.Cycle();
        Assert.Equal((play.Screen, typed + "7"), (play.Top, play.Context.Queries.QueryGlobalInventoryLayouts()![1].Name));
    }

    private static CampaignCommandResult Refusing => new([CampaignActionBlocked.From(new CampaignReason("battle.test-refusal", "No."))]);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThePersonalLayoutIsShownByTheModsOrderWithItsAmmunitionAlsoInABattle(bool withArmor)
    {
        var play = new Playing(inBattle: true, LayoutKeys().With("oxcePersonalLayoutIncludingArmor", withArmor ? "true" : "false"),
            changes: "items:\n  - {type: CLIP, listOrder: 10}\n  - {type: GUN, listOrder: 20}\n  - {type: GRENADE, listOrder: 5}\n");
        StoreOwn(play, "STR_TEST_ARMOR", Entry("GUN", "STR_RIGHT_HAND", "CLIP", "", "CLIP"), Entry("GRENADE", "STR_BELT"), Entry("CLIP", "STR_BELT"));
        var window = Pressed<InventoryPersonalState>(play, "keyInvShowPersonalEquipment");
        Assert.Equal([.. withArmor ? ["VEST|"] : Array.Empty<string>(), "GRENADE|1", "  CLIP|3", "GUN|1"], Rows(window.List));
        var drawn = Drawn(window);
        Assert.Equal(
        [
            "#0 messageWindowBorder Window 64,20 196x160 visible color=12 innerColor=0",
            "#1 messageWindows Text 69,30 186x16 visible color=13 secondaryColor=14 \"STR_PERSONAL_EQUIPMENT\"",
            "#3 messageWindowButtons TextButton 90,156 144x16 visible color=15 textColor=16 \"STR_CANCEL_UC\"",
        ], drawn.Where(static (_, index) => index != 2));
        Assert.StartsWith("#2 optionLists TextList 72,44 164x104 visible color=86 secondaryColor=87 ", drawn[2], StringComparison.Ordinal);
        CheckCommon(play, window);
        Assert.Equal((136, 12), (window.List.Cell(0, 0).Width, window.List.Cell(0, 1).Width));
    }

    [Fact]
    public void ItemsOfOnePlaceInThePersonalLayoutAreShownByTheirIds()
    {
        var play = new Playing(inBattle: false, LayoutKeys(), changes: "items:\n  - {type: CLIP, listOrder: 10}\n  - {type: GUN, listOrder: 10}\n  - {type: GRENADE, listOrder: 10}\n");
        StoreOwn(play, "", Entry("GUN", "STR_RIGHT_HAND"), Entry("GRENADE", "STR_BELT"), Entry("CLIP", "STR_BELT"));
        Assert.Equal(["|", "  CLIP|1", "GRENADE|1", "GUN|1"], Rows(Pressed<InventoryPersonalState>(play, "keyInvShowPersonalEquipment").List));
    }

    [Fact]
    public void AnEmptyPersonalLayoutHasTheArmorsRowAlone()
    {
        var play = new Playing(inBattle: false, LayoutKeys());
        StoreOwn(play, "");
        Assert.Equal(["|"], Rows(Pressed<InventoryPersonalState>(play, "keyInvShowPersonalEquipment").List));
    }

    // ---- the keys ----

    [Fact]
    public void WithAnItemHeldAndMostlyInABattleTheLayoutsKeysDoNothing()
    {
        foreach (var inBattle in new[] { false, true })
        {
            var play = new Playing(inBattle, LayoutKeys());
            var heard = Hear(play);
            play.Hold();
            play.Screen.Items.ShowWarning("none");
            foreach (var key in new[] { "keyInventoryLoad", "keyInventorySave", "keyInvSavePersonalEquipment", "keyInvLoadPersonalEquipment", "keyInvShowPersonalEquipment", "" }) Nothing(key);
            play.Click(30, 60, Right);
            play.Screen.Items.ShowWarning("none");
            if (inBattle)
                foreach (var key in new[] { "keyInventoryLoad", "keyInvSavePersonalEquipment", "keyInvLoadPersonalEquipment", "" }) Nothing(key);
            Assert.Equal(0, heard());

            void Nothing(string key)
            {
                if (key.Length != 0)
                {
                    play.Key(key);
                }
                else
                {
                    play.Key('1');
                    play.Key('1', InputKeyModifiers.Control);
                }
                play.Cycle();
                Assert.Equal((key, "none", play.Screen), (key, play.Warning, play.Top));
                Assert.DoesNotContain(play.Sent, static command => command is LoadGlobalInventoryLayout or SaveGlobalInventoryLayout or LoadPersonalInventoryLayout or SavePersonalInventoryLayout);
            }
        }
    }

    [Fact]
    public void AUnitThatIsNoSoldierHasNoPersonalLayout()
    {
        var play = new Playing(inBattle: false, LayoutKeys(), mates: 1);
        play.Click(play.Screen.NextButton);
        Assert.Equal(play.Mates[0].Id, play.Shown);
        var heard = Hear(play);
        foreach (var key in new[] { "keyInvSavePersonalEquipment", "keyInvLoadPersonalEquipment", "keyInvShowPersonalEquipment" }) play.Key(key);
        play.Cycle();
        Assert.Equal((play.Screen, "", 0), (play.Top, play.Warning, heard()));
        Assert.DoesNotContain(play.Sent, static command => command is LoadPersonalInventoryLayout or SavePersonalInventoryLayout);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThePersonalLayoutIsSavedAndTakenAgainWithTheSoundAndItsMessages(bool withArmor)
    {
        var play = new Playing(inBattle: false, Key("keyInvClear", 290, LayoutKeys()).With("oxcePersonalLayoutIncludingArmor", withArmor ? "true" : "false"));
        var (heard, unit) = (Hear(play), play.Arena.Soldier.Id);
        StoreOwn(play, "");
        play.Key("keyInvLoadPersonalEquipment");
        Assert.Equal(("STR_PERSONAL_EQUIPMENT_NOT_DEFINED", 1), (play.Warning, heard()));
        play.Key("keyInvSavePersonalEquipment");
        Assert.Equal(("STR_PERSONAL_EQUIPMENT_SAVED", 2), (play.Warning, heard()));
        Assert.Equal(new SavePersonalInventoryLayout(unit, withArmor), Assert.Single(play.Sent.OfType<SavePersonalInventoryLayout>()));
        var carried = play.Screen.Items.View!.Carried.Select(static item => item.ItemType).Order().ToArray();
        Assert.NotEmpty(carried);
        play.Key("keyInvClear");
        Assert.Empty(play.Screen.Items.View!.Carried);
        play.Screen.Items.ShowWarning("none");
        play.Key("keyInvLoadPersonalEquipment");
        Assert.Equal(carried, play.Screen.Items.View!.Carried.Select(static item => item.ItemType).Order());
        Assert.Equal(("none", 4, 2), (play.Warning, heard(), play.Sent.OfType<LoadPersonalInventoryLayout>().Count()));
    }

    /// <summary>arrangeGround of btnApplyPersonalTemplateClick, whether there was a layout or not.</summary>
    [Fact]
    public void AMissingPersonalLayoutStillArrangesTheGround()
    {
        var play = new Playing(inBattle: false, LayoutKeys());
        StoreOwn(play, "");
        play.Hold();
        var held = play.Screen.Items.HeldItem!.ItemId;
        play.Click(160, 160);
        Assert.Null(play.Screen.Items.HeldItem);
        var dropped = play.Screen.Items.Ground.PlaceOf(held);
        Assert.NotEqual((0, 0), dropped);
        play.Move(160, 160);
        Assert.Equal(held, play.Screen.Items.HoveredItem?.ItemId);
        play.Key("keyInvLoadPersonalEquipment");
        Assert.NotEqual(dropped, play.Screen.Items.Ground.PlaceOf(held));
        // It is under the pointer no more.
        Assert.NotEqual(held, play.Screen.Items.HoveredItem?.ItemId);
    }

    private static int[] Loaded(Playing play) => [.. play.Sent.OfType<LoadGlobalInventoryLayout>().Select(static command => command.Index)];

    [Fact]
    public void TheNumberKeysLoadALayoutAndAgainThatOfTheNextTen()
    {
        var play = new Playing(inBattle: false, LayoutKeys().With("oxceMaxEquipmentLayoutTemplates", "30"));
        Store(play, 21, "", "", Entry("GRENADE", "STR_BELT"));
        var heard = Hear(play);
        foreach (var key in "2222") play.Key(key);
        // 31 is not among the thirty, and does nothing.
        Assert.Equal([1, 11, 21], Loaded(play));
        Assert.Equal(3, heard());
        Assert.Equal("GRENADE", Assert.Single(play.Screen.Items.View!.Carried).ItemType);
        foreach (var key in "00190") play.Key(key);
        Assert.Equal([1, 11, 21, 9, 19, 0, 8, 9], Loaded(play));
    }

    [Fact]
    public void AnotherKeyOrAClickInTheInventoryBeginsTheNumbersAnew()
    {
        var play = new Playing(inBattle: false, LayoutKeys());
        play.Key('2');
        play.Key(0x400000E1);
        play.Key('2');
        play.Click(160, 110);
        play.Key('2');
        play.Key('2');
        Assert.Equal([1, 1, 1, 11], Loaded(play));
    }

    [Fact]
    public void WithControlANumberKeySavesOneOfTheFirstTenUnderItsNameWithoutAnArmor()
    {
        var play = new Playing(inBattle: false, LayoutKeys());
        Store(play, 2, "ALPHA", "STR_TEST_ARMOR");
        var (heard, unit) = (Hear(play), play.Arena.Soldier.Id);
        play.Key('3', InputKeyModifiers.Control);
        play.Key('3', InputKeyModifiers.Control);
        play.Key('0', InputKeyModifiers.Control);
        Assert.Equal([new(unit, 2, null, false), new(unit, 2, null, false), new(unit, 9, null, false)], play.Sent.OfType<SaveGlobalInventoryLayout>());
        Assert.Equal((3, ""), (heard(), play.Warning));
        var saved = play.Arena.Campaign.GlobalEquipmentLayouts[2];
        Assert.Equal(("ALPHA", ""), (saved.Name, saved.ArmorId));
        Assert.NotEmpty(saved.Items);
        // The first again, not the next ten's.
        play.Key('0');
        Assert.Equal([9], Loaded(play));
        // Nor does a save go to the next ten's after a load.
        play.Key('0', InputKeyModifiers.Control);
        Assert.Equal((4, 9), (play.Sent.OfType<SaveGlobalInventoryLayout>().Count(), play.Sent.OfType<SaveGlobalInventoryLayout>().Last().Index));
    }

    [Fact]
    public void ALayoutThatTheHostRefusesIsHeardButNotSeen()
    {
        var play = new Playing(inBattle: false, LayoutKeys(), answer: static command => command is LoadGlobalInventoryLayout or SaveGlobalInventoryLayout ? Refusing : null);
        var heard = Hear(play);
        play.Key('1');
        Assert.Equal(("battle.test-refusal", 1), (play.Warning, heard()));
        play.Screen.Items.ShowWarning("none");
        play.Key('1', InputKeyModifiers.Control);
        Assert.Equal(("battle.test-refusal", 2), (play.Warning, heard()));
    }

    [Fact]
    public void ANumberTypedIntoATextIsNoLayout()
    {
        var play = new Playing(inBattle: false, LayoutKeys().With("oxceQuickSearchButton", "true"));
        play.Click(play.Screen.QuickSearch);
        Type(play, "1");
        play.Key(Enter);
        play.Click(play.Screen.NameEdit.X + 5, play.Screen.NameEdit.Y + 5);
        Type(play, "1");
        play.Key(Enter);
        Assert.Empty(Loaded(play));
    }

    // ---- the links ----

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void TheLinksAreLaidOutAsInTheReference(bool inBattle, bool large)
    {
        var play = new Playing(inBattle, UserOptions.Defaults.With("oxceLinks", "true").With("oxceFatFingerLinks", large ? "true" : "false"));
        play.Click(play.Screen.LinksButton);
        var window = play.Opened<ExtendedInventoryLinksState>();
        var before = inBattle ? "invisible" : "visible";
        string[] places = large
            ? ["161,154 116x25", "44,50 116x25", "161,50 116x25", "44,76 116x25", "161,76 116x25", "44,102 116x25", "161,102 116x25", "44,128 116x25", "161,128 116x25", "44,154 116x25"]
            : ["50,167 220x12", "50,50 220x12", "50,63 220x12", "50,76 220x12", "50,89 220x12", "50,102 220x12", "50,115 220x12", "50,128 220x12", "50,141 220x12", "50,154 220x12"];
        (string Shown, string Text)[] buttons =
        [
            ("visible", "STR_OK"), ("invisible", "STR_INVENTORY_ARMOR"), ("invisible", "STR_INVENTORY_AVATAR"), (before, "STR_SAVE_EQUIPMENT_TEMPLATE"), (before, "STR_LOAD_EQUIPMENT_TEMPLATE"),
            (before, "STR_SAVE_PERSONAL_EQUIPMENT"), (before, "STR_LOAD_PERSONAL_EQUIPMENT"), ("visible", "STR_NOTES"), ("visible", "STR_UFOPAEDIA"), (before, "STR_AUTO_EQUIP"),
        ];
        // The battlescape's theme over the category's colours.
        Assert.Equal(
        [
            "#0 window Window 32,24 256x166 visible color=44 innerColor=0",
            "#1 text Text 50,56 220x17 visible color=44 secondaryColor=44 \"STR_EXTENDED_LINKS\"",
            .. buttons.Select((button, index) => $"#{index + 2} button TextButton {places[index]} {button.Shown} color=44 textColor=44 \"{button.Text}\""),
        ], Drawn(window));
        Assert.Equal((TextHorizontalAlign.Center, true, false, WindowPopup.Both), (window.Title.Align, window.Title.HighContrast, window.IsScreen, window.Window.Popup));
        Assert.Same(play.Context.Layer.Content.GetFont("FONT_BIG"), window.Title.Font);
        Assert.Same(play.Context.Layer.Content.GetSurface("TAC00.SCR"), window.Window.Background);
    }

    /// <summary>What branch 8 opens: the window of a base is higher and has its two buttons.</summary>
    [Fact]
    public void InABaseTheLinksHaveTheArmorAndTheAvatar()
    {
        var play = new Playing(inBattle: false);
        var called = new List<string>();
        Action Told(string name) => () => called.Add(name);
        var links = new InventoryLinks(Told("save"), Told("load"), Told("own"), Told("take"), Told("notes"), Told("article"), Told("equip"), Told("armor"), Told("avatar"));
        play.Context.Screens.Push(new ExtendedInventoryLinksState(play.Context.Layer, links, 0, inBase: true, beforeMission: true));
        var window = play.Opened<ExtendedInventoryLinksState>();
        Assert.Equal((10, 180, 33), (window.Window.Y, window.Window.Height, window.Title.Y));
        play.Click(window.Armor);
        play.Cycle();
        Assert.Same(play.Screen, play.Top);
        play.Context.Screens.Push(new ExtendedInventoryLinksState(play.Context.Layer, links, 0, inBase: true, beforeMission: true));
        play.Click(play.Opened<ExtendedInventoryLinksState>().Avatar);
        Assert.Equal(["armor", "avatar"], called);
    }

    /// <summary>SavedBattleGame::setPaletteByDepth.</summary>
    [Fact]
    public void TheLinksHaveThePaletteOfTheBattlesDepth()
    {
        var play = new Playing(inBattle: false, UserOptions.Defaults.With("oxceLinks", "true"), change: static arena => arena.Battle.Depth = 2);
        var layer = play.Context.Layer;
        var deep = layer.Content.Palettes["PAL_GEOSCAPE"].Colors;
        Assert.NotEqual(deep[20], play.Screen.Palette[20]);
        layer.ChangedPalettes = new Dictionary<string, System.Collections.Immutable.ImmutableArray<Oxce.Core.Graphics.Rgba32>> { ["PAL_BATTLESCAPE_2"] = deep };
        play.Click(play.Screen.LinksButton);
        Assert.Equal(deep[20], play.Opened<ExtendedInventoryLinksState>().Palette[20]);
    }

    [Fact]
    public void EachLinkClosesTheWindowAndDoesWhatItsKeyDoes()
    {
        var play = new Playing(inBattle: false, UserOptions.Defaults.With("oxceLinks", "true"));
        Links().Click(static window => window.Ok);
        play.Cycle();
        Assert.Same(play.Screen, play.Top);
        Links().Key();
        play.Cycle();
        Assert.Same(play.Screen, play.Top);
        Links().Click(static window => window.SaveLayout);
        Close<InventorySaveState>();
        Links().Click(static window => window.LoadLayout);
        Close<InventoryLoadState>();
        Links().Click(static window => window.SavePersonal);
        Links().Click(static window => window.LoadPersonal);
        Links().Click(static window => window.AutoEquip);
        play.Cycle();
        Assert.Same(play.Screen, play.Top);
        var unit = play.Arena.Soldier.Id;
        Assert.Equal([new SavePersonalInventoryLayout(unit, true), new LoadPersonalInventoryLayout(unit), new AutoEquipInventory(unit)],
            play.Sent.Where(static command => command is SavePersonalInventoryLayout or LoadPersonalInventoryLayout or AutoEquipInventory));
        Links().Click(static window => window.Notes);
        Assert.Equal(InventoryState.NotesCode, play.Warning);
        Links().Click(static window => window.Ufopaedia);
        Assert.Equal((BattleViewModel.UfopaediaCode, play.Screen), (play.Warning, play.Top));

        (Action<Func<ExtendedInventoryLinksState, TextButton>> Click, Action Key) Links()
        {
            play.Cycle();
            play.Click(play.Screen.LinksButton);
            var window = play.Opened<ExtendedInventoryLinksState>();
            return (button => play.Click(button(window)), () => play.Key("keyCancel"));
        }

        void Close<T>()
            where T : InventoryLayoutWindow
        {
            play.Click(play.Opened<T>().Cancel);
            play.Cycle();
        }
    }
}
