using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>Phase 8 branch 4 S6: the widget <c>Inventory</c> drawn (<c>src/Battlescape/Inventory.cpp</c>).</summary>
[Collection(AllocationMeasurement.Name)]
public sealed class InventoryTests
{
    private const string Ground = "STR_GROUND", RightHand = "STR_RIGHT_HAND", LeftHand = "STR_LEFT_HAND", Belt = "STR_BELT";
    private const byte Clip = 100, Gun = 101, Kit = 102, Grenade = 103, Cannon = 104, Dot = 86;
    private const byte Burning = 210, Wounded = 212, Shocked = 214, Stunned = 216, Chilled = 218;

    private static readonly Lazy<(RuntimePresentationContent Content, BattleSprites Sprites)> Plain = new(static () => BattlePanelFixture.Load([]));
    private static readonly Lazy<(RuntimePresentationContent Content, BattleSprites Sprites)> Marked = new(static () =>
        BattlePanelFixture.Load([("BigBurnIndicator", 4, 4, Burning), ("BigWoundIndicator", 4, 4, Wounded), ("BigShockIndicator", 4, 4, Shocked), ("BigStunIndicator", 4, 4, Stunned)]));

    private static readonly Dictionary<string, string> Strings = new()
    {
        [Ground] = "GROUND {0}:{1}",
        [RightHand] = "RIGHT",
        [LeftHand] = "LEFT",
        [Belt] = "BELT",
        ["STR_GUN"] = "Heavy Gun",
        ["STR_ALIEN_ARTIFACT"] = "ARTIFACT",
        ["CAT_BANG"] = "Explosives",
    };

    private sealed class Screen : ScreenState
    {
        public Screen(ScreenContext context, Inventory inventory) : base(context) => Add(inventory);
    }

    private sealed record Shown(ScreenHarness Harness, Inventory Inventory, BattlePresentationModel Model)
    {
        public IndexedSurface Draw()
        {
            var picture = new IndexedSurface(320, 200);
            Inventory.Blit(picture);
            return picture;
        }

        /// <summary>The pixels of a rectangle.</summary>
        public byte[] Part(int x, int y, int width, int height)
        {
            var picture = Draw();
            return [.. from row in Enumerable.Range(y, height) from column in Enumerable.Range(x, width) select picture.GetPixel(column, row)];
        }

        public byte At(int x, int y) => Draw().GetPixel(x, y);
    }

    private static Shown Show(BattleInventoryView? view, (RuntimePresentationContent Content, BattleSprites Sprites)? mod = null, UserOptions? options = null, IBattlePresentationScripts? scripts = null, string enviro = "")
    {
        var (content, sprites) = mod ?? Plain.Value;
        var harness = new ScreenHarness(content, options, Strings);
        var model = new BattlePresentationModel(BattleViewer.LocalPlayer, new BattleOverview("STR_MISSION", "STR_DEPLOYMENT", 4, 4, 1, 3, BattleFaction.Player, 0, 0, []) { EnviroEffectsId = enviro }, [], []);
        Inventory? inventory = null;
        harness.Push(context => new Screen(context, inventory = new Inventory(context, sprites, scripts ?? new PlainBattleScripts(), model, 320, 200)));
        inventory!.Show(view, firstPage: true);
        return new(harness, inventory, model);
    }

    private static BattleInventoryView View(BattleInventoryItemView[] items, bool inBattle = true) => new(1, 50, inBattle, [], [.. items.Where(static item => item.Slot != Ground)], [.. items.Where(static item => item.Slot == Ground)]);

    private static BattleInventoryItemView Item(int id, string type, string slot = Ground, int x = 0, int y = 0, int? pile = null)
    {
        var (width, height) = type switch { "STR_GUN" or "STR_CANNON" => (2, 3), "STR_KIT" => (1, 2), "STR_LANCE" => (1, 3), _ => (1, 1) };
        return new(id, type, slot, x, y, width, height, -1, 0, [], false) { Name = type, StackItemId = pile ?? id };
    }

    private static IEnumerable<byte> Row(Shown shown, int y, params int[] columns) => columns.Select(x => shown.At(x, y));

    /// <summary>What a widget draws at a place of a picture, where it draws anything.</summary>
    private static void AssertDrawn(Shown shown, Surface expected)
    {
        var alone = new IndexedSurface(320, 200);
        expected.Blit(alone);
        var picture = shown.Draw();
        var pixels = 0;
        for (var y = 0; y < 200; y++)
            for (var x = 0; x < 320; x++)
                if (alone.GetPixel(x, y) is not 0 and var color)
                {
                    Assert.Equal((x, y, color), (x, y, picture.GetPixel(x, y)));
                    pixels++;
                }
        Assert.NotEqual(0, pixels);
    }

    private static NumberText Number(int value, int x, int y, byte color)
    {
        var number = new NumberText(15, 15, x, y) { Bordered = true };
        number.SetValue((uint)value);
        number.SetColor(color);
        return number;
    }

    /// <summary>The label over a section, compared with the whole line, so that a longer one differs too.</summary>
    private static void AssertLabel(Shown shown, string text, int x, int y)
    {
        var font = Plain.Value.Content.GetFont("FONT_SMALL");
        var label = new Text(90, 9);
        label.InitText(Plain.Value.Content.GetFont("FONT_BIG"), font, shown.Harness.Context.Language!, shown.Harness.Context.Ui);
        label.SetColor(BattlePanelFixture.SlotText);
        label.SetHighContrast(true);
        label.SetText(text);
        var expected = new IndexedSurface(90, font.Height);
        label.Blit(expected);
        Assert.Contains(expected.Pixels.ToArray(), static color => color != 0);
        Assert.Equal(expected.Pixels.ToArray(), shown.Part(x, y - font.Height - font.Spacing, 90, font.Height));
    }

    [Fact]
    public void TheGridFramesTheCellsTheHandsAndTheGround()
    {
        var shown = Show(View([]));
        const byte Grid = BattlePanelFixture.Grid;
        // A belt's cells share their borders, and there is none where the mod has no cell.
        Assert.Equal([Grid, 0, 0, Grid, 0, Grid, 0], Row(shown, 73, 192, 193, 207, 208, 209, 224, 225));
        Assert.Equal((Grid, 0), (shown.At(240, 90), shown.At(224, 90)));
        // At the screen's edges the ground's cells are cut and keep their border there.
        Assert.Equal((Grid, 0, Grid, 0), (shown.At(319, 160), shown.At(318, 160), shown.At(8, 199), shown.At(8, 198)));
        // A hand is one frame of 32x48.
        Assert.Equal([Grid, 0, 0, Grid, 0], Row(shown, 41, 16, 17, 46, 47, 48));
        Assert.Equal((Grid, 0), (shown.At(20, 87), shown.At(20, 88)));
        // The ground goes on to the screen's edges.
        Assert.Equal([Grid, 0, Grid, Grid], Row(shown, 153, 0, 1, 16, 304));
        Assert.Equal((Grid, Grid), (shown.At(5, 184), shown.At(319, 168)));
    }

    [Fact]
    public void CarriedItemsLieInTheirCellsAndInTheMiddleOfAHand()
    {
        var shown = Show(View([Item(1, "STR_GRENADE", Belt, 1), Item(2, "STR_KIT", LeftHand), Item(3, "STR_LANCE", RightHand), Item(4, "STR_CLIP", "STR_NOWHERE")]));
        Assert.Equal((0, Grenade), (shown.At(207, 73), shown.At(208, 72)));
        // 1x2 cells in 2x3: 8 pixels from each side. An item without a picture is not drawn.
        Assert.Equal((0, 0, Kit), (shown.At(119, 48), shown.At(120, 47), shown.At(120, 48)));
        Assert.Equal(0, shown.At(24, 41));
        Assert.DoesNotContain(Clip, shown.Draw().Pixels.ToArray());
    }

    [Fact]
    public void AnItemForTwoHandsHasItsMarkInAHandAlone()
    {
        var shown = Show(View([Item(1, "STR_GUN", RightHand), Item(2, "STR_CANNON", LeftHand)]));
        AssertDrawn(shown, Two(43, BattlePanelFixture.OwnGreen));
        AssertDrawn(shown, Two(139, BattlePanelFixture.OwnRed));
        shown.Inventory.Show(View([Item(1, "STR_GUN", Belt)]));
        Assert.DoesNotContain(BattlePanelFixture.OwnGreen, shown.Draw().Pixels.ToArray());

        static NumberText Two(int x, byte color)
        {
            var number = new NumberText(10, 5, x, 81);
            number.SetValue(2);
            number.SetColor(color);
            return number;
        }
    }

    [Fact]
    public void APrimedGrenadeHasAPulsingDotThatIsGreyWhileItsFuseIsOff()
    {
        var shown = Show(View([Item(1, "STR_GRENADE", Belt) with { FuseTimer = 0, FuseEnabled = true }, Item(2, "STR_GRENADE") with { FuseTimer = 3 }, Item(3, "STR_GRENADE", RightHand)], inBattle: false));
        Assert.Equal((Dot, 240 + (Dot & 15), Grenade), (shown.At(192, 72), shown.At(0, 152), shown.At(24, 56)));
        Assert.Equal([Dot + 1, Dot + 2, Dot + 3, Dot + 4, Dot + 3, Dot + 2, Dot + 1, Dot], Enumerable.Range(0, 8).Select(_ =>
        {
            shown.Harness.Advance(Inventory.AnimationInterval);
            return (int)shown.At(192, 72);
        }));
        // Before the battle the steps are the inventory's own.
        Assert.Equal((8, 0), (shown.Inventory.AnimationFrame, shown.Model.Screen.AnimationFrame));
    }

    [Fact]
    public void InABattleTheAnimationIsTheBattlesOwn()
    {
        var shown = Show(View([]));
        shown.Model.Screen = shown.Model.Screen with { AnimationFrame = 5 };
        shown.Harness.Advance(Inventory.AnimationInterval);
        Assert.Equal((6, 6), (shown.Inventory.AnimationFrame, shown.Model.Screen.AnimationFrame));
        shown.Harness.Cycle();
        Assert.Equal(6, shown.Inventory.AnimationFrame);
        // It starts anew after the longest length that every mod's animation divides.
        shown.Model.Screen = shown.Model.Screen with { AnimationFrame = 705_599 };
        shown.Harness.Advance(Inventory.AnimationInterval);
        Assert.Equal(0, shown.Inventory.AnimationFrame);
    }

    [Fact]
    public void TheGroundShowsThePilesOfAPageWithTheirNumbers()
    {
        BattleInventoryItemView[] clips = [.. Enumerable.Range(20, 12).Select(static id => Item(id, "STR_CLIP", pile: 20))];
        var shown = Show(View([Item(1, "STR_GUN"), Item(2, "STR_GUN", pile: 1), .. clips, Item(3, "STR_GRENADE")]));
        // By the mod's list: the guns, the clips, the grenade under them.
        Assert.Equal((Gun, Clip, Grenade), (shown.At(0, 152), shown.At(32, 152), shown.At(32, 168)));
        AssertDrawn(shown, Number(2, 28, 194, BattlePanelFixture.StackNumber));
        AssertDrawn(shown, Number(12, 40, 162, BattlePanelFixture.StackNumber));
        // The held one is not among the pile, and one alone has no number.
        shown.Inventory.Hold(shown.Inventory.View!.Ground[0]);
        Assert.Equal(Gun, shown.At(0, 152));
        Assert.DoesNotContain(BattlePanelFixture.StackNumber, shown.Part(28, 194, 6, 6));
        shown.Inventory.Hold(shown.Inventory.View.Ground.Single(static item => item.ItemId == 20));
        AssertDrawn(shown, Number(11, 40, 162, BattlePanelFixture.StackNumber));
    }

    /// <summary><c>arrangeGround</c> counts the held item again, which <c>setSelectedItem</c> took off the pile's number.</summary>
    [Fact]
    public void AfterAPageIsTurnedTheHeldItemIsInItsPilesNumberUntilTheGroundIsArrangedAgain()
    {
        var shown = Show(View([Item(1, "STR_GRENADE"), Item(2, "STR_GRENADE", pile: 1), Item(3, "STR_GRENADE", pile: 1)]));
        Pile(3);
        var held = shown.Inventory.View!.Ground[0];
        shown.Inventory.Hold(held);
        Pile(2);
        shown.Inventory.ArrangeGround(1);
        Pile(3);
        shown.Inventory.Hold(null);
        Pile(4);
        shown.Inventory.Hold(held);
        Pile(3);
        // It went to the belt: the number stays too high.
        shown.Inventory.Hold(null);
        shown.Inventory.Show(View([Item(1, "STR_GRENADE", Belt), Item(2, "STR_GRENADE"), Item(3, "STR_GRENADE", pile: 2)]));
        Pile(3);
        shown.Inventory.ArrangeGround();
        Pile(2);

        void Pile(int number) => AssertDrawn(shown, Number(number, 12, 162, BattlePanelFixture.StackNumber));
    }

    /// <summary>The page was turned while an item of a pile was held, and then another player took it: it is in no number any more.</summary>
    [Fact]
    public void AHeldItemThatIsGoneIsNotInItsPilesNumber()
    {
        var shown = Show(View([Item(1, "STR_GRENADE"), Item(2, "STR_GRENADE", pile: 1), Item(3, "STR_GRENADE", pile: 1)]));
        shown.Inventory.Hold(shown.Inventory.View!.Ground[0]);
        shown.Inventory.ArrangeGround(1);
        AssertDrawn(shown, Number(3, 12, 162, BattlePanelFixture.StackNumber));
        shown.Inventory.Show(View([Item(2, "STR_GRENADE"), Item(3, "STR_GRENADE", pile: 2)]));
        Assert.Null(shown.Inventory.HeldItem);
        AssertDrawn(shown, Number(2, 12, 162, BattlePanelFixture.StackNumber));
    }

    /// <summary>A weapon that is loaded on the ground is no unknown item: whoever loads it has the ground arranged, as <c>mouseClick</c> does.</summary>
    [Fact]
    public void AnItemThatLeftItsPileKeepsItsPlaceUntilTheGroundIsArranged()
    {
        var shown = Show(View([Item(1, "STR_GUN"), Item(2, "STR_GUN", pile: 1)]));
        shown.Inventory.Show(View([Item(1, "STR_GUN"), Item(2, "STR_GUN")]));
        Assert.Equal((0, 0), shown.Inventory.Ground.PlaceOf(2));
        shown.Inventory.ArrangeGround();
        Assert.Equal((2, 0), shown.Inventory.Ground.PlaceOf(2));
    }

    [Fact]
    public void AnItemWithoutAHeightOrAPictureIsNotDrawnOnTheGround()
    {
        // The first has a place, as one with a width has.
        var shown = Show(View([Item(1, "STR_GRENADE") with { Height = 0 }]));
        Assert.Equal((0, 0), shown.Inventory.Ground.PlaceOf(1));
        Assert.DoesNotContain(Grenade, shown.Draw().Pixels.ToArray());
        // Without a picture there is neither a number nor a mark of a fuse.
        var empty = Show(View([])).Draw().Pixels.ToArray();
        shown.Inventory.Show(View([Item(2, "STR_LANCE") with { FuseTimer = 1, FuseEnabled = true }, Item(3, "STR_LANCE", pile: 2)]));
        Assert.Equal((0, 0), shown.Inventory.Ground.PlaceOf(2));
        Assert.Equal(empty, shown.Draw().Pixels.ToArray());
    }

    [Fact]
    public void ACarriedItemWithoutAWidthHasNoMarkOfItsFuse()
    {
        var primed = Item(1, "STR_GRENADE", Belt) with { FuseTimer = 1, FuseEnabled = true };
        Assert.Equal((Dot, Grenade), (Show(View([primed])).At(192, 72), Show(View([primed with { Width = 0 }])).At(192, 72)));
    }

    [Fact]
    public void OfAPileTheFirstItemIsDrawnAndTheNextWhileThePointerHoldsIt()
    {
        var scripts = new PlainBattleScripts { Color = static (_, item, _, _, _, _) => 120 + item!.Value };
        var shown = Show(View([Item(1, "STR_CLIP"), Item(2, "STR_CLIP", pile: 1), Item(3, "STR_CLIP", pile: 1)]), scripts: scripts);
        Assert.Equal(121, shown.At(0, 152));
        shown.Inventory.Hold(shown.Inventory.View!.Ground[0]);
        Assert.Equal(122, shown.At(0, 152));
    }

    [Fact]
    public void AnotherPageShowsItsOwnItemsAndIsKeptUntilTheFirstIsAskedFor()
    {
        // Eleven guns of two columns: ten to a page.
        BattleInventoryItemView[] guns = [.. Enumerable.Range(1, 11).Select(static id => Item(id, id < 11 ? "STR_GUN" : "STR_CANNON"))];
        var shown = Show(View(guns));
        Assert.Equal((Gun, Gun), (shown.At(0, 152), shown.At(300, 152)));
        AssertLabel(shown, "GROUND 1:2", 0, 152);
        shown.Inventory.ArrangeGround(1);
        Assert.Equal((Cannon, 0), (shown.At(0, 152), shown.At(33, 153)));
        AssertLabel(shown, "GROUND 2:2", 0, 152);
        Assert.Equal((Ground, 20, 1), shown.Inventory.CellAt(5, 170));
        Assert.Equal(11, shown.Inventory.ItemAt(Ground, 20, 1)!.ItemId);
        // Without the first gun nothing moves; with a new item all of it is laid out anew, on the same page.
        shown.Inventory.Show(View(guns[1..]));
        Assert.Equal((Cannon, (20, 0)), (shown.At(0, 152), shown.Inventory.Ground.PlaceOf(11)));
        shown.Inventory.Show(View([.. guns[2..], Item(12, "STR_KIT")]));
        Assert.Equal(((17, 0), 20), (shown.Inventory.Ground.PlaceOf(11), shown.Inventory.Ground.Offset));
        // Before the battle another unit stands on the same tile.
        shown.Inventory.Show(View([.. guns[2..], Item(12, "STR_KIT")]) with { UnitId = 2 });
        Assert.Equal(((17, 0), 20), (shown.Inventory.Ground.PlaceOf(11), shown.Inventory.Ground.Offset));
        shown.Inventory.Show(View(guns), firstPage: true);
        Assert.Equal(0, shown.Inventory.Ground.Offset);
        shown.Inventory.Show(null);
        Assert.Null(shown.Inventory.ItemAt(Ground, 0, 0));
        Assert.DoesNotContain(Gun, shown.Draw().Pixels.ToArray());
    }

    [Theory]
    [InlineData(true, 3, true, Burning)]
    [InlineData(false, 3, true, Wounded)]
    [InlineData(false, 0, true, Shocked)]
    [InlineData(false, 0, false, Stunned)]
    public void ABodyHasTheFirstMarkThatIsSoAndTheNumberOfItsWounds(bool burning, int wounds, bool losesHealth, byte mark)
    {
        var view = View([Item(1, "STR_KIT") with { Body = new(burning, wounds, losesHealth) }]);
        var shown = Show(view, Marked.Value);
        Assert.Equal((mark, Kit), (shown.At(3, 155), shown.At(4, 156)));
        if (wounds > 0) AssertDrawn(shown, Number(wounds, 12, 178, BattlePanelFixture.WoundNumber));
        else Assert.DoesNotContain(BattlePanelFixture.WoundNumber, shown.Draw().Pixels.ToArray());
        shown.Harness.Advance(Inventory.AnimationInterval);
        Assert.Equal(mark + 1, shown.At(3, 155));
        // Without the images there is only the number.
        Assert.Equal(Kit, Show(view).At(3, 155));
    }

    [Fact]
    public void AMissingImageLeavesTheNextMarkAndTheEnvironmentsOwnReplacesTheMods()
    {
        var view = View([Item(1, "STR_KIT") with { Body = new(true, 1, true) }]);
        // Neither a burn nor a wound mark: the loss of health is next.
        var few = BattlePanelFixture.Load([("BigShockIndicator", 4, 4, Shocked), ("BigChill", 4, 4, Chilled), ("BigStunIndicator", 4, 4, Stunned)]);
        Assert.Equal((Shocked, Chilled), (Show(view, few).At(0, 152), Show(view, few, enviro: "STR_CHILL").At(0, 152)));
        // An environment's image that no mod has leaves none.
        var healthy = View([Item(1, "STR_KIT") with { Body = new(false, 0, true) }]);
        Assert.Equal((Shocked, Stunned), (Show(healthy, Marked.Value).At(0, 152), Show(healthy, Marked.Value, enviro: "STR_CHILL").At(0, 152)));
    }

    [Fact]
    public void TheHeldItemGoesWithThePointerAndIsDrawnNowhereElse()
    {
        var shown = Show(View([Item(1, "STR_KIT", LeftHand), Item(2, "STR_GRENADE", Belt)]));
        shown.Inventory.Hold(shown.Inventory.View!.Carried[0]);
        Assert.Equal(0, shown.At(120, 60));
        shown.Harness.Move(200, 80);
        // The hand's 32x48 around the pointer, and the item in its middle, over the belt's.
        Assert.Equal((Kit, Kit), (shown.At(192, 64), shown.At(200, 80)));
        Assert.Equal(2, shown.Inventory.HoveredItem!.ItemId);
        shown.Harness.Move(100, 110);
        Assert.Equal((Grenade, Kit), (shown.At(192, 72), shown.At(100, 110)));
        Assert.Null(shown.Inventory.HoveredItem);
        // It is held as long as the unit has it.
        shown.Inventory.Show(View([Item(1, "STR_KIT", Belt) with { Weight = 9 }]));
        Assert.Equal(9, shown.Inventory.HeldItem!.Weight);
        shown.Inventory.Show(View([]));
        Assert.Null(shown.Inventory.HeldItem);
        Assert.DoesNotContain(Kit, shown.Draw().Pixels.ToArray());
        // A built-in item is not taken.
        shown.Inventory.Hold(Item(1, "STR_KIT", LeftHand) with { Fixed = true });
        Assert.Null(shown.Inventory.HeldItem);
    }

    [Fact]
    public void ABuiltInItemThatDoesNothingIsNotUnderThePointer()
    {
        var shown = Show(View([Item(1, "STR_PLATE", Belt), Item(2, "STR_GRENADE", Belt, 1) with { Fixed = true }]));
        shown.Harness.Move(216, 80);
        Assert.Equal(2, shown.Inventory.HoveredItem!.ItemId);
        shown.Harness.Move(200, 80);
        Assert.Null(shown.Inventory.HoveredItem);
    }

    [Fact]
    public void TheLabelsTellWhatTheHeldItemCostsInABattle()
    {
        var held = Item(1, "STR_CLIP", RightHand) with { MoveCosts = new Dictionary<string, int> { [RightHand] = 0, [Belt] = 3, [Ground] = 2 } };
        var shown = Show(View([held]));
        Labels(shown, "RIGHT", "LEFT", "BELT", "GROUND 1:1");
        shown.Inventory.Hold(held);
        // None for its own section, nor for one that the mod gives no cost to.
        Labels(shown, "RIGHT", "LEFT", "BELT:3", "GROUND 1:1:2");
        shown.Inventory.Hold(null);
        Labels(shown, "RIGHT", "LEFT", "BELT", "GROUND 1:1");

        var before = Show(View([held], inBattle: false));
        before.Inventory.Hold(held);
        Labels(before, "RIGHT", "LEFT", "BELT", "GROUND 1:1");
        var hidden = Show(View([held]), options: UserOptions.Defaults.With("oxceDisableInventoryTuCost", "true"));
        hidden.Inventory.Hold(held);
        Labels(hidden, "RIGHT", "LEFT", "BELT", "GROUND 1:1");

        static void Labels(Shown shown, string right, string left, string belt, string ground)
        {
            AssertLabel(shown, right, 16, 40);
            AssertLabel(shown, left, 112, 40);
            AssertLabel(shown, belt, 192, 72);
            AssertLabel(shown, ground, 0, 152);
        }
    }

    [Fact]
    public void TheSearchLeavesWhatTheNameOrACategoryHas()
    {
        var shown = Show(View([Item(1, "STR_GUN"), Item(2, "STR_GRENADE") with { Name = "STR_ALIEN_ARTIFACT", SearchNames = ["CAT_BANG"] }, Item(3, "STR_CLIP")]));
        Assert.Equal([1, 2, 3], Found(""));
        Assert.Equal([1], Found("avy g"));
        Assert.Equal([2], Found("artif"));
        Assert.Equal([2], Found("EXPLO"));
        // Not by the type of an unknown item.
        Assert.Empty(Found("grenade"));
        Assert.Equal([1, 2, 3], Found(""));

        int[] Found(string text)
        {
            shown.Inventory.SetSearch(text);
            return [.. shown.Inventory.View!.Ground.Where(item => shown.Inventory.Ground.PlaceOf(item.ItemId) is not null).Select(static item => item.ItemId)];
        }
    }

    [Fact]
    public void TheSearchTurnsThePage()
    {
        // Eleven guns take two pages, ten to each; one of them is found by another name.
        var shown = Show(View([.. Enumerable.Range(1, 11).Select(static id => Item(id, "STR_GUN")), Item(12, "STR_CANNON") with { Name = "STR_ALIEN_ARTIFACT" }]));
        Assert.Equal(20, Search("gun"));
        Assert.Equal(0, Search("gun"));
        // What is found lies on the first page alone.
        Assert.Equal(0, Search("artifact"));
        shown.Inventory.ArrangeGround();
        Assert.Equal(20, Search(""));
        Assert.Equal(0, Search("artifact"));

        int Search(string text)
        {
            shown.Inventory.SetSearch(text);
            return shown.Inventory.Ground.Offset;
        }
    }

    [Fact]
    public void APlaceOfTheScreenIsACellOfItsSection()
    {
        var shown = Show(View([Item(1, "STR_KIT", LeftHand), Item(2, "STR_GRENADE", Belt, 3, 1)]));
        var inventory = shown.Inventory;
        Assert.Equal((RightHand, 0, 0), inventory.CellAt(47, 87));
        Assert.Null(inventory.CellAt(48, 87));
        Assert.Equal((Belt, 1, 0), inventory.CellAt(208, 87));
        Assert.Equal((Belt, 3, 1), inventory.CellAt(240, 88));
        Assert.Null(inventory.CellAt(224, 72));
        Assert.Equal((Ground, 19, 2), inventory.CellAt(319, 199));
        Assert.Null(inventory.CellAt(320, 160));
        Assert.Null(inventory.CellAt(5, 151));
        // Any place of a hand has its item.
        Assert.Equal((1, null, 2), (inventory.ItemAt(LeftHand, 0, 0)?.ItemId, inventory.ItemAt(Belt, 1, 0), inventory.ItemAt(Belt, 3, 1)?.ItemId));
    }

    [Fact]
    public void AWarningLiesOverEverythingAndGoes()
    {
        var shown = Show(View([]));
        shown.Inventory.ShowWarning("NO ROOM");
        Assert.Equal(("NO ROOM", 32), (shown.Inventory.Warning, shown.At(48, 176)));
        // A step for each 50 milliseconds, however often the screen thinks.
        shown.Harness.Advance(50, 30);
        Assert.Equal((33, "NO ROOM"), (shown.At(48, 176), shown.Inventory.Warning));
        for (var step = 0; step < 30; step++) shown.Harness.Advance(50);
        Assert.Equal(("", BattlePanelFixture.Grid), (shown.Inventory.Warning, shown.At(48, 176)));
    }

    [Fact]
    public void AStepOfTheAnimationAndItsDrawingAllocateNothing()
    {
        var shown = Show(View([Item(1, "STR_GUN", RightHand), Item(2, "STR_KIT") with { Body = new(false, 2, false) }, Item(3, "STR_CLIP"), Item(4, "STR_CLIP", pile: 3), Item(5, "STR_GRENADE") with { FuseTimer = 1 }]), Marked.Value);
        shown.Inventory.Hold(shown.Inventory.View!.Carried[0]);
        var now = 0L;
        shown.Harness.Context.Clock = () => now;
        var picture = new IndexedSurface(320, 200);
        for (var step = 0; step < 16; step++) Step();
        var before = AllocationMeasurement.Start();
        for (var step = 0; step < 16; step++) Step();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(shown.Inventory.AnimationFrame >= 30);

        void Step()
        {
            now += Inventory.AnimationInterval;
            shown.Inventory.Think();
            shown.Inventory.Blit(picture);
        }
    }

    /// <summary>The scripts of an item on a floor that the side does not know find what the inventory's view told.</summary>
    [Fact]
    public void TheScriptsReadTheGroundsValuesFromTheView()
    {
        var scripts = new Listening();
        var values = new BattleScriptItemValues(1, "STR_KIT", [7]);
        var body = new BattleScriptUnitValues(5, [8], null);
        var shown = Show(View([Item(1, "STR_KIT")]) with { ItemScripts = new([], [body], [values]) }, scripts: scripts);
        Assert.Same(values, scripts.Scene!.ScriptItem(1));
        Assert.Same(body, scripts.Scene.ScriptUnit(5));
        Assert.Null(scripts.Scene.ScriptItem(2));
        var revision = scripts.Scene.Revision;
        shown.Inventory.Show(View([]));
        Assert.Null(scripts.Scene.ScriptItem(1));
        Assert.NotEqual(revision, scripts.Scene.Revision);
    }

    private sealed class Listening : IBattlePresentationScripts
    {
        public IBattleScriptScene? Scene { get; private set; }

        public IBattleSceneScripts Over(IBattleScriptScene scene)
        {
            Scene = scene;
            return new PlainBattleScripts();
        }
    }
}
