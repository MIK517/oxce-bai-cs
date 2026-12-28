using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>
/// Phase 8 branch 4 S7: the widget <c>Inventory</c> played (<c>Inventory::mouseClick</c>, <c>quickDrop</c>, <c>unload</c>): which command a click sends, and what the answer shows. The host here answers what a test
/// tells it to; <c>InventoryPlayedTests</c> plays with the real one.
/// </summary>
public sealed class InventoryPlayTests
{
    private const string Ground = "STR_GROUND", RightHand = "STR_RIGHT_HAND", LeftHand = "STR_LEFT_HAND", Belt = "STR_BELT";
    private const byte Middle = 2, Right = 3;

    /// <summary>The fixture's sounds and the game's own of an item put down and of a reload.</summary>
    private const int PrimeSound = 11, UnprimeSound = 12, ClipSound = 13, GunSound = 14, Drop = 38, Reload = 17;

    /// <summary>The harness' only translation; any other message is its ID.</summary>
    private const string NoTime = "TOO LITTLE TIME";

    private static readonly Lazy<(RuntimePresentationContent Content, BattleSprites Sprites)> Mod = new(static () => BattlePanelFixture.Load([]));

    private sealed class Screen : ScreenState
    {
        public Screen(ScreenContext context, Inventory inventory) : base(context) => Add(inventory);
    }

    /// <summary>The widget over a host that a test speaks for.</summary>
    private sealed class Played : ICampaignCommandTarget
    {
        private readonly Queue<(ICampaignEvent[] Events, BattleInventoryView? View)> _answers = [];
        private BattleInventoryView? _view;

        public Played(BattleInventoryView view, UserOptions? options = null)
        {
            _view = view;
            Harness = new ScreenHarness(Mod.Value.Content, options, new Dictionary<string, string> { ["STR_NOT_ENOUGH_TIME_UNITS"] = NoTime });
            var model = new BattlePresentationModel(BattleViewer.LocalPlayer, new BattleOverview("STR_MISSION", "STR_DEPLOYMENT", 4, 4, 1, 3, BattleFaction.Player, 0, 0, []), [], []);
            Harness.Push(context => new Screen(context, Inventory = new Inventory(context, Mod.Value.Sprites, new PlainBattleScripts(), model, 320, 200)
            {
                Play = new InventoryPlay(this, _ => _view, new SplitMix64RandomSource(1)) { PlaySound = cue => Sounds.Add(cue.Sound), Dismissed = () => Dismissals++ },
            }));
            Inventory!.Show(view, firstPage: true);
        }

        public ScreenHarness Harness { get; }
        public Inventory Inventory { get; private set; } = null!;
        public List<ICampaignCommand> Sent { get; } = [];
        public List<int> Sounds { get; } = [];
        public int Dismissals { get; private set; }

        /// <summary>The held item's ID, the warning, and the sounds since the last question.</summary>
        public (int? Held, string Warning, string Sounds) Now
        {
            get
            {
                var heard = string.Join(',', Sounds);
                Sounds.Clear();
                var warning = Inventory.Warning;
                Inventory.ShowWarning("");
                return (Inventory.HeldItem?.ItemId, warning, heard);
            }
        }

        public void Answer(BattleInventoryView? view, params ICampaignEvent[] events) => _answers.Enqueue((events, view));

        public void Refuse(string code, string? text = null) => RefuseWith(_view, code, text);

        /// <summary>The refusal comes when the host's view is another already.</summary>
        public void RefuseWith(BattleInventoryView? view, string code, string? text = null) => _answers.Enqueue(([new CampaignActionBlocked(code) { Code = code, TextKey = text }], view));

        public CampaignCommandResult Execute(ICampaignCommand command)
        {
            Sent.Add(command);
            (var events, _view) = _answers.Dequeue();
            return new CampaignCommandResult(events);
        }

        public ICampaignCommand Last()
        {
            var command = Assert.Single(Sent);
            Sent.Clear();
            Assert.Empty(_answers);
            return command;
        }

        public void Click(int x, int y, byte button = 1, InputKeyModifiers keys = InputKeyModifiers.None)
        {
            Harness.Move(x, y);
            Harness.Context.Modifiers = keys;
            Harness.Click(x, y, button);
            Harness.Context.Modifiers = InputKeyModifiers.None;
        }

        public (int X, int Y)? PlaceOf(int item) => Inventory.Ground.PlaceOf(item);
    }

    private static BattleInventoryView View(params BattleInventoryItemView[] items) => new(1, 50, true, [], [.. items.Where(static item => item.Slot != Ground)], [.. items.Where(static item => item.Slot == Ground)]);

    private static BattleInventoryView Before(params BattleInventoryItemView[] items) => View(items) with { ChargesTimeUnits = false };

    private static BattleInventoryItemView Item(int id, string type, string slot = Ground, int x = 0, int? pile = null)
    {
        var (width, height) = type switch { "STR_GUN" or "STR_CANNON" => (2, 3), "STR_KIT" => (1, 2), _ => (1, 1) };
        return new(id, type, slot, x, 0, width, height, -1, 0, [], false) { Name = type, StackItemId = pile ?? (slot == Ground ? id : 0), Stackable = true };
    }

    private static InventoryItemMoved Moved(int item, string to) => new(1, item, "", to, 0, 0, 0);

    [Fact]
    public void AClickTakesAnItemAndTheNextPutsItIntoTheCellUnderIt()
    {
        var played = new Played(View(Item(1, "STR_GRENADE", LeftHand), Item(2, "STR_KIT", RightHand)));
        // Nothing lies there.
        played.Click(200, 80);
        Assert.Equal((null, "", ""), played.Now);
        played.Click(120, 60);
        Assert.Equal((1, "", ""), played.Now);
        Assert.Empty(played.Sent);
        played.Answer(View(Item(1, "STR_GRENADE", Belt, 1), Item(2, "STR_KIT", RightHand)), Moved(1, Belt));
        played.Click(210, 80);
        Assert.Equal(new MoveInventoryItem(1, 1, Belt, 1, 0), played.Last());
        Assert.Equal((null, "", $"{Drop}"), played.Now);
        Assert.Equal(Belt, Assert.Single(played.Inventory.View!.Carried, static item => item.ItemId == 1).Slot);
        // It is the middle of the item's own upper cell that counts, eight pixels over the pointer for one of two rows.
        played.Click(30, 60);
        played.Refuse("battle.inventory-no-room", "STR_NOT_ENOUGH_SPACE");
        played.Click(200, 95);
        Assert.Equal(new MoveInventoryItem(1, 2, Belt, 0, 0), played.Last());
        // Beside every section nothing is sent.
        played.Click(200, 105);
        Assert.Empty(played.Sent);
        Assert.Equal(2, played.Inventory.HeldItem!.ItemId);
    }

    [Fact]
    public void APrimedItemSaysSoWhenItIsTakenAndABuiltInOneStays()
    {
        var played = new Played(View(Item(1, "STR_GRENADE", LeftHand) with { FuseTimer = 0 }, Item(2, "STR_GUN", RightHand) with { Fixed = true }));
        played.Click(120, 60);
        Assert.Equal((1, "STR_ARMED", ""), played.Now);
        played.Inventory.Hold(null);
        played.Click(30, 60);
        played.Click(30, 60, keys: InputKeyModifiers.Control);
        Assert.Equal((null, "", ""), played.Now);
        Assert.Empty(played.Sent);
    }

    [Theory]
    [InlineData("battle.inventory-not-enough-time-units", "STR_NOT_ENOUGH_TIME_UNITS", NoTime)]
    // Of a place that is taken the reference says nothing, but for the Ctrl click.
    [InlineData("battle.inventory-no-room", "STR_NOT_ENOUGH_SPACE", "")]
    [InlineData("battle.inventory-ammo-swap-not-held", null, "")]
    [InlineData("battle.inventory-cost-unknown", null, "battle.inventory-cost-unknown")]
    public void ARefusedDropLeavesTheItemHeldAndItsPlaceAsItWas(string code, string? text, string shown)
    {
        var played = new Played(View(Item(1, "STR_GRENADE"), Item(2, "STR_KIT")));
        played.Click(5, 187);
        played.Refuse(code, text);
        played.Click(200, 80);
        Assert.Equal((1, shown, ""), played.Now);
        played.Refuse(code, text);
        played.Click(85, 170);
        Assert.Equal((1, shown, ""), played.Now);
        Assert.Equal((0, 2), played.PlaceOf(1));
    }

    [Fact]
    public void AnItemStaysWhereItWasDroppedOnTheGroundUntilThatIsArranged()
    {
        BattleInventoryItemView[] ground = [Item(1, "STR_GUN"), Item(2, "STR_KIT")];
        var played = new Played(View([Item(3, "STR_GRENADE", LeftHand), .. ground]));
        played.Click(120, 60);
        // The answer names the item last on the tile.
        var after = View([.. ground, Item(3, "STR_GRENADE")]);
        played.Answer(after, Moved(3, Ground));
        played.Click(85, 170);
        Assert.Equal(new MoveInventoryItem(1, 3, Ground, 5, 1), played.Last());
        Assert.Equal((null, "", $"{Drop}"), played.Now);
        Assert.Equal(((0, 0), (2, 0), (5, 1)), (played.PlaceOf(1)!.Value, played.PlaceOf(2)!.Value, played.PlaceOf(3)!.Value));
        Assert.Equal(3, played.Inventory.ItemAt(Ground, 5, 1)!.ItemId);
        // Another move leaves it there, and from the ground to the ground is a move too.
        played.Click(37, 155);
        played.Answer(after, Moved(2, Ground));
        played.Click(120, 170);
        Assert.Equal(((7, 0), (5, 1)), (played.PlaceOf(2)!.Value, played.PlaceOf(3)!.Value));
        played.Inventory.ArrangeGround();
        Assert.Equal(((2, 0), (2, 2)), (played.PlaceOf(2)!.Value, played.PlaceOf(3)!.Value));
    }

    [Fact]
    public void ADropOnTheGroundNeedsItsCellsFreeOrItsOwnPileThere()
    {
        var kits = new[] { Item(2, "STR_KIT"), Item(3, "STR_KIT", pile: 2) };
        var played = new Played(View([Item(1, "STR_GRENADE"), .. kits, Item(4, "STR_KIT", LeftHand, pile: 2)]));
        Assert.Equal(((0, 0), (0, 2)), (played.PlaceOf(2)!.Value, played.PlaceOf(1)!.Value));
        played.Click(120, 60);
        // Over the grenade's cell, where the grenade is no weapon: the host says so.
        played.Refuse("battle.inventory-no-room", "STR_NOT_ENOUGH_SPACE");
        played.Click(5, 195);
        Assert.Equal(new MoveInventoryItem(1, 4, Ground, 0, 2, OntoItemId: 1), played.Last());
        // Two rows do not fit below the last but one.
        played.Click(100, 199);
        Assert.Empty(played.Sent);
        Assert.Equal((4, "", ""), played.Now);
        // The lower half of the pile: on the pile.
        var piled = View([Item(1, "STR_GRENADE"), .. kits, Item(4, "STR_KIT", pile: 2)]);
        played.Answer(piled, Moved(4, Ground));
        played.Click(5, 180);
        Assert.Equal(new MoveInventoryItem(1, 4, Ground, 0, 0), played.Last());
        Assert.Equal((0, 0), played.PlaceOf(4));
        // With the item's own cell over the ground, the pointer's place counts for a pile, and for nothing else.
        played.Click(5, 170);
        Assert.Equal(2, played.Inventory.HeldItem!.ItemId);
        played.Click(60, 154);
        Assert.Empty(played.Sent);
        played.Answer(piled, Moved(2, Ground));
        played.Click(5, 154);
        Assert.Equal(new MoveInventoryItem(1, 2, Ground, 0, 0), played.Last());
        Assert.Null(played.Inventory.HeldItem);
    }

    [Fact]
    public void WithTheItemsCellOverTheGroundNothingIsPutOnWhatIsNotItsPile()
    {
        var played = new Played(View(Item(1, "STR_GRENADE"), Item(4, "STR_KIT", LeftHand)));
        played.Click(120, 60);
        played.Click(5, 154);
        Assert.Empty(played.Sent);
        Assert.Equal((4, "", ""), played.Now);
    }

    [Fact]
    public void AnItemMayBeMovedOverTheCellsThatItLeaves()
    {
        var view = View(Item(1, "STR_GUN"));
        var played = new Played(view);
        played.Click(5, 155);
        played.Answer(view, Moved(1, Ground));
        played.Click(8 + 20, 16 + 155);
        Assert.Equal(new MoveInventoryItem(1, 1, Ground, 1, 0), played.Last());
        Assert.Equal((1, 0), played.PlaceOf(1));
    }

    [Fact]
    public void AQuickDropOfWhatLiesOnTheGroundArrangesItToo()
    {
        var played = new Played(View([.. GunAndKit, Item(3, "STR_GRENADE")]));
        var (x, y) = played.PlaceOf(3)!.Value;
        played.Click(x * 16 + 5, 152 + y * 16 + 5);
        played.Answer(View(Item(2, "STR_KIT"), Item(3, "STR_GRENADE")), Moved(3, Ground));
        Assert.True(played.Inventory.QuickDrop());
        AssertArranged(true, played);
    }

    [Fact]
    public void AnItemThatStacksWithNothingIsNotPutBackOverANeighbour()
    {
        // Two guns side by side: a cell to the right the first lies over the second.
        foreach (var (stackable, back) in new[] { (true, true), (false, false) })
        {
            var view = View(Item(1, "STR_GUN") with { Stackable = stackable }, Item(2, "STR_CANNON"));
            var played = new Played(view);
            played.Click(5, 155);
            if (back) played.Answer(view, Moved(1, Ground));
            played.Click(8 + 20, 16 + 155);
            Assert.Equal(back ? [new MoveInventoryItem(1, 1, Ground, 0, 0)] : [], played.Sent);
            Assert.Equal(back ? null : 1, played.Inventory.HeldItem?.ItemId);
        }
    }

    [Fact]
    public void ADropStaysWithinAPageAndCountsItsColumnsFromTheFirst()
    {
        BattleInventoryItemView[] guns = [.. Enumerable.Range(1, 11).Select(static id => Item(id, id < 11 ? "STR_GUN" : "STR_CANNON"))];
        var played = new Played(View([.. guns, Item(12, "STR_GUN", LeftHand)]));
        played.Inventory.ArrangeGround(1);
        played.Click(120, 60);
        // The upper left cell is the page's last column.
        played.Click(319, 170);
        Assert.Empty(played.Sent);
        played.Answer(View([.. guns, Item(12, "STR_GUN")]), Moved(12, Ground));
        played.Click(8 + 100, 16 + 155);
        Assert.Equal(new MoveInventoryItem(1, 12, Ground, 26, 0), played.Last());
        Assert.Equal((26, 0), played.PlaceOf(12));
    }

    /// <summary>The gun of the ground is gone from the answer: the item behind it moves up only when the ground is arranged.</summary>
    private static readonly BattleInventoryItemView[] GunAndKit = [Item(1, "STR_GUN"), Item(2, "STR_KIT")];

    private static void AssertArranged(bool arranged, Played played) => Assert.Equal(arranged ? (0, 0) : (2, 0), played.PlaceOf(2));

    [Theory]
    [InlineData("STR_CLIP", "STR_GUN", ClipSound)]
    [InlineData("STR_KIT", "STR_GUN", GunSound)]
    [InlineData("STR_GRENADE", "STR_GUN", GunSound)]
    [InlineData("STR_GRENADE", "STR_KIT", Reload)]
    [InlineData("STR_KIT", "STR_CANNON", Reload)]
    public void AClipPutOnAWeaponLoadsItWithTheFirstSoundThereIs(string ammo, string weapon, int sound)
    {
        var played = new Played(View([.. GunAndKit, Item(3, ammo, LeftHand), Item(4, weapon, RightHand)]));
        foreach (var (to, arranged) in new[] { ("", false), (LeftHand, false), (Ground, true) })
        {
            played.Inventory.Show(View([.. GunAndKit, Item(3, ammo, LeftHand), Item(4, weapon, RightHand)]), firstPage: true);
            played.Click(120, 60);
            played.Answer(View([Item(2, "STR_KIT"), Item(4, weapon, RightHand)]), new InventoryAmmoLoaded(1, 4, 3, 0, to.Length == 0 ? -1 : 9, to, 0));
            played.Click(30, 60, keys: to.Length == 0 ? InputKeyModifiers.None : InputKeyModifiers.Shift);
            Assert.Equal(new MoveInventoryItem(1, 3, RightHand, 0, 0, Shift: to.Length != 0), played.Last());
            Assert.Equal((null, "", $"{sound}"), played.Now);
            AssertArranged(arranged, played);
        }
    }

    [Fact]
    public void OneOfSeveralSoundsIsDrawnAtEachLoad()
    {
        var view = View(Item(3, "STR_LANCE", LeftHand), Item(4, "STR_GUN", RightHand));
        var played = new Played(view);
        for (var load = 0; load < 40; load++)
        {
            played.Click(120, 60);
            played.Answer(view, new InventoryAmmoLoaded(1, 4, 3, 0, -1, "", 0));
            played.Click(30, 60);
        }
        Assert.Equal(40, played.Sounds.Count);
        Assert.Equal([21, 22, 23], played.Sounds.Distinct().Order());
    }

    [Fact]
    public void ShiftGoesBeforeCtrl()
    {
        var played = new Played(View(Item(1, "STR_GUN", RightHand)));
        played.Refuse("battle.inventory-nothing-to-unload");
        played.Click(30, 60, keys: InputKeyModifiers.Shift | InputKeyModifiers.Control);
        Assert.Equal(new UseInventoryFeature(1, 1, InventoryFeature.UnloadAmmo, Shift: true), played.Last());
    }

    [Theory]
    [InlineData("battle.inventory-item-unknown")]
    [InlineData("battle.inventory-slot-unknown")]
    [InlineData("battle.inventory-unavailable")]
    public void ARefusalThatTheReferenceDoesNotKnowShowsItsCodeAndTheHostsViewAnew(string code)
    {
        var played = new Played(Before(Item(1, "STR_GRENADE"), Item(2, "STR_KIT")));
        // Another player has taken the held item from the shared ground.
        played.Click(5, 187);
        Assert.Equal(1, played.Now.Held);
        var after = Before(Item(2, "STR_KIT"));
        played.RefuseWith(after, code);
        played.Click(200, 80);
        Assert.Equal((null, code, ""), played.Now);
        Assert.Same(after, played.Inventory.View);
        Assert.Null(played.Inventory.ItemAt(Ground, 0, 2));
        // The unit's inventory is open to nobody any more.
        played.Sent.Clear();
        played.Click(5, 155);
        played.RefuseWith(null, "battle.inventory-unit-unavailable");
        played.Click(200, 80);
        Assert.Equal((null, "battle.inventory-unit-unavailable", ""), played.Now);
        Assert.Null(played.Inventory.View);
    }

    [Theory]
    [InlineData("battle.inventory-ammo-swap-not-held", null)]
    [InlineData("battle.inventory-unload-not-held", null)]
    [InlineData("battle.inventory-nothing-to-unload", null)]
    [InlineData("battle.inventory-prime-not-offered", null)]
    [InlineData("battle.inventory-no-room", "STR_NOT_ENOUGH_SPACE")]
    public void WhereTheReferenceSaysNothingNothingIsSaidOrAsked(string code, string? text)
    {
        var view = View(Item(1, "STR_GRENADE", LeftHand));
        var played = new Played(view);
        played.Click(120, 60);
        played.RefuseWith(View(), code, text);
        played.Click(200, 80);
        Assert.Equal((1, "", ""), played.Now);
        Assert.Same(view, played.Inventory.View);
    }

    [Fact]
    public void AWeaponOnTheGroundIsNamedAndTheGroundArrangedForIt()
    {
        BattleInventoryItemView[] ground = [.. GunAndKit, Item(4, "STR_CANNON")];
        var played = new Played(View([.. ground, Item(3, "STR_CLIP", LeftHand)]));
        var place = played.PlaceOf(4)!.Value;
        played.Click(120, 60);
        played.Answer(View(ground[1..]), new InventoryAmmoLoaded(1, 4, 3, 0, -1, "", 0));
        played.Click(place.X * 16 + 5, 152 + place.Y * 16 + 5, keys: InputKeyModifiers.Shift);
        Assert.Equal(new MoveInventoryItem(1, 3, Ground, place.X, place.Y, Shift: true, OntoItemId: 4), played.Last());
        Assert.Equal((null, "", $"{ClipSound}"), played.Now);
        AssertArranged(true, played);
    }

    [Fact]
    public void AShiftClickUnloadsWhereTheItemIsAndArrangesTheGroundForAClipThatFalls()
    {
        foreach (var (to, arranged) in new[] { (LeftHand, false), (Ground, true) })
        {
            var played = new Played(View([.. GunAndKit, Item(4, "STR_CANNON", RightHand) with { Fixed = true }]));
            played.Answer(View([Item(2, "STR_KIT")]), new InventoryItemUnloaded(1, 4, 9, RightHand, to, 0));
            played.Click(30, 60, keys: InputKeyModifiers.Shift);
            Assert.Equal(new UseInventoryFeature(1, 4, InventoryFeature.UnloadAmmo, Shift: true), played.Last());
            Assert.Equal((null, "", $"{Drop}"), played.Now);
            AssertArranged(arranged, played);
        }
        var grenade = new Played(Before([.. GunAndKit, Item(3, "STR_GRENADE", LeftHand) with { FuseTimer = 1 }]));
        grenade.Refuse("battle.inventory-nothing-to-unload");
        grenade.Click(120, 60, keys: InputKeyModifiers.Shift);
        Assert.Equal((null, "", ""), grenade.Now);
        // An unprimed one leaves the ground as it is.
        grenade.Answer(Before([Item(2, "STR_KIT"), Item(3, "STR_GRENADE", LeftHand)]), new InventoryItemUnloaded(1, 3, -1, LeftHand, "", 0), new ItemUnprimed(1, 3));
        grenade.Click(120, 60, keys: InputKeyModifiers.Shift);
        Assert.Equal((null, "STR_DISARMED", $"{UnprimeSound},{Drop}"), grenade.Now);
        AssertArranged(false, grenade);
    }

    [Fact]
    public void TheUnloadButtonUnloadsTheHeldItem()
    {
        var played = new Played(View(Item(1, "STR_GUN", Belt)));
        Assert.False(played.Inventory.Unload());
        played.Click(200, 80);
        played.Refuse("battle.inventory-hands-full", "STR_ONE_HAND_MUST_BE_EMPTY");
        Assert.False(played.Inventory.Unload());
        Assert.Equal(new UseInventoryFeature(1, 1, InventoryFeature.UnloadAmmo), played.Last());
        Assert.Equal((1, "STR_ONE_HAND_MUST_BE_EMPTY", ""), played.Now);
        played.Answer(View(Item(1, "STR_GUN", RightHand)), new InventoryItemUnloaded(1, 1, 9, RightHand, LeftHand, 0));
        Assert.True(played.Inventory.Unload());
        Assert.Equal((null, "", $"{Drop}"), played.Now);
    }

    [Fact]
    public void WithItsOptionTheUnloadButtonFindsALoadedBuiltInWeaponInAHand()
    {
        var right = Item(1, "STR_GUN", RightHand) with { Fixed = true, HasAnyAmmo = true };
        // What feeds itself has no clip to show.
        var left = Item(2, "STR_GUN", LeftHand) with { Fixed = true, HasAnyAmmo = true };
        Assert.False(new Played(Before(right, left)).Inventory.Unload());
        var options = UserOptions.Defaults.With("oxceInventoryUnloadFixedWeapons", "true");
        var played = new Played(Before(right, left), options);
        played.Refuse("battle.inventory-nothing-to-unload");
        played.Answer(Before(right, left with { HasAnyAmmo = false }), new InventoryItemUnloaded(1, 2, 9, LeftHand, Ground, 0));
        Assert.True(played.Inventory.Unload());
        Assert.Equal([new UseInventoryFeature(1, 1, InventoryFeature.UnloadAmmo, Shift: true), new UseInventoryFeature(1, 2, InventoryFeature.UnloadAmmo, Shift: true)], played.Sent);
        // Neither one that can be taken, nor one without ammunition for a shot, whatever its slots hold, nor one that is not in a hand.
        played = new Played(Before(right with { Fixed = false }, left with { HasAnyAmmo = false, LoadedAmmo = ["STR_CLIP"] }, right with { ItemId = 3, Slot = Belt }), options);
        Assert.False(played.Inventory.Unload());
        Assert.Empty(played.Sent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACtrlClickAsksForAPlaceAndArrangesTheGroundForWhatGoesThere(bool smart)
    {
        var played = new Played(View([.. GunAndKit, Item(3, "STR_GRENADE", LeftHand)]), UserOptions.Defaults.With("oxceSmartCtrlEquip", smart ? "true" : "false"));
        played.Refuse("battle.inventory-no-room", "STR_NOT_ENOUGH_SPACE");
        played.Click(5, 155, keys: InputKeyModifiers.Control);
        Assert.Equal(new AutoPlaceInventoryItem(1, 1, smart), played.Last());
        Assert.Equal((null, "STR_NOT_ENOUGH_SPACE", ""), played.Now);
        // The gun to the belt.
        played.Answer(View(Item(2, "STR_KIT"), Item(3, "STR_GRENADE", LeftHand)), Moved(1, Belt));
        played.Click(5, 155, keys: InputKeyModifiers.Control);
        Assert.Equal((null, "", $"{Drop}"), played.Now);
        AssertArranged(false, played);
        // The kit stays on the ground, as no section takes it.
        played.Sent.Clear();
        played.Answer(View(Item(2, "STR_KIT"), Item(3, "STR_GRENADE", LeftHand)), Moved(2, Ground));
        played.Click(37, 155, keys: InputKeyModifiers.Control);
        Assert.Equal(new AutoPlaceInventoryItem(1, 2, smart), played.Last());
        Assert.Equal((null, "", $"{Drop}"), played.Now);
        AssertArranged(true, played);
    }

    [Fact]
    public void AQuickDropArrangesTheGroundOnItsPageAndCountsTheItemOnce()
    {
        BattleInventoryItemView[] guns = [.. Enumerable.Range(1, 11).Select(static id => Item(id, "STR_GUN"))];
        var played = new Played(View([.. guns, Item(12, "STR_GRENADE"), Item(13, "STR_GRENADE", LeftHand, pile: 12)]));
        Assert.False(played.Inventory.QuickDrop());
        played.Inventory.ArrangeGround(1);
        played.Click(120, 60);
        played.Refuse("battle.inventory-not-enough-time-units", "STR_NOT_ENOUGH_TIME_UNITS");
        Assert.False(played.Inventory.QuickDrop());
        Assert.Equal((13, NoTime, ""), played.Now);
        played.Sent.Clear();
        played.Answer(View([.. guns[1..], Item(12, "STR_GRENADE"), Item(13, "STR_GRENADE", pile: 12)]), Moved(13, Ground));
        Assert.True(played.Inventory.QuickDrop());
        Assert.Equal(new MoveInventoryItem(1, 13, Ground, 0, 0), played.Last());
        Assert.Equal((null, "", $"{Drop}"), played.Now);
        Assert.Equal(((20, 0), (20, 0), 20), (played.PlaceOf(12)!.Value, played.PlaceOf(13)!.Value, played.Inventory.Ground.Offset));
        // Two lie there, not three.
        var number = new NumberText(15, 15, 12, 162) { Bordered = true };
        number.SetValue(2);
        number.SetColor(BattlePanelFixture.StackNumber);
        var (expected, picture) = (new Oxce.Rendering.IndexedSurface(320, 200), new Oxce.Rendering.IndexedSurface(320, 200));
        number.Blit(expected);
        played.Harness.Move(100, 20);
        played.Inventory.Blit(picture);
        var pixels = Enumerable.Range(0, 320 * 200).Where(index => expected.GetPixel(index % 320, index / 320) != 0).ToArray();
        Assert.NotEmpty(pixels);
        Assert.All(pixels, index => Assert.Equal(expected.GetPixel(index % 320, index / 320), picture.GetPixel(index % 320, index / 320)));
    }

    [Fact]
    public void ARightClickPutsTheItemBackAndElseClosesTheBattlesInventory()
    {
        var played = new Played(View(Item(1, "STR_GRENADE", LeftHand)));
        played.Click(120, 60);
        played.Click(120, 60, Right);
        Assert.Equal((null, "", ""), played.Now);
        Assert.Equal(0, played.Dismissals);
        played.Click(120, 60, Right);
        Assert.Equal(1, played.Dismissals);
        // Also when the unit's inventory is open to nobody any more, but for the left and the middle click.
        played.Inventory.Show(null);
        played.Click(120, 60);
        played.Click(120, 60, Middle);
        Assert.Equal((1, (null, "", "")), (played.Dismissals, played.Now));
        played.Click(120, 60, Right);
        Assert.Equal(2, played.Dismissals);
        Assert.Empty(played.Sent);
        var before = new Played(Before(Item(1, "STR_GRENADE", LeftHand)));
        before.Inventory.Show(null);
        before.Click(120, 60, Right);
        Assert.Equal(0, before.Dismissals);
    }

    [Fact]
    public void BeforeTheBattleARightClickPrimesAtOnceOrUnprimesAndArrangesTheGround()
    {
        var played = new Played(Before([.. GunAndKit, Item(3, "STR_GRENADE", LeftHand)]));
        played.Click(200, 80, Right);
        Assert.Empty(played.Sent);
        played.Refuse("battle.inventory-prime-not-offered");
        played.Click(120, 60, Right);
        Assert.Equal((null, "", ""), played.Now);
        played.Sent.Clear();
        var primed = Item(3, "STR_GRENADE", LeftHand) with { FuseTimer = 0 };
        played.Answer(Before(Item(2, "STR_KIT"), primed), new ItemPrimed(1, 3, 0));
        played.Click(120, 60, Right);
        Assert.Equal(new UseInventoryFeature(1, 3, InventoryFeature.Prime), played.Last());
        Assert.Equal((null, "STR_ARMED", $"{PrimeSound}"), played.Now);
        AssertArranged(true, played);
        played.Inventory.Show(Before([.. GunAndKit, primed]), firstPage: true);
        played.Answer(Before(Item(2, "STR_KIT"), Item(3, "STR_GRENADE", LeftHand)), new ItemUnprimed(1, 3));
        played.Click(120, 60, Right);
        Assert.Equal((null, "STR_DISARMED", $"{UnprimeSound}"), played.Now);
        AssertArranged(true, played);
        Assert.Equal(0, played.Dismissals);
    }

    [Fact]
    public void AFuseThatThePlayerSetsAsksForItsTurnsAndLeavesTheGround()
    {
        var played = new Played(Before([.. GunAndKit, Item(3, "STR_GRENADE", LeftHand) with { FuseSettable = true }]));
        played.Click(120, 60, Right);
        Assert.IsType<PrimeGrenadeState>(played.Harness.Top);
        played.Click(5, 5, Right);
        Assert.IsType<Screen>(played.Harness.Top);
        Assert.Empty(played.Sent);
        played.Click(120, 60, Right);
        var window = Assert.IsType<PrimeGrenadeState>(played.Harness.Top);
        played.Answer(Before(Item(2, "STR_KIT"), Item(3, "STR_GRENADE", LeftHand) with { FuseTimer = 9 }), new ItemPrimed(1, 3, 9));
        played.Harness.Click(window.Buttons[9]);
        Assert.IsType<Screen>(played.Harness.Top);
        Assert.Equal(new UseInventoryFeature(1, 3, InventoryFeature.Prime, Turns: 9), played.Last());
        // The window says nothing of it.
        Assert.Equal((null, "", $"{PrimeSound}"), played.Now);
        Assert.Equal(9, Assert.Single(played.Inventory.View!.Carried).FuseTimer);
        AssertArranged(false, played);
    }

    [Fact]
    public void AMiddleClickAsksForTheArticleOfWhatLiesThere()
    {
        var played = new Played(View(Item(1, "STR_GRENADE", LeftHand)));
        played.Click(200, 80, Middle);
        Assert.Equal("", played.Now.Warning);
        played.Click(120, 60, Middle);
        Assert.Equal((null, BattleViewModel.UfopaediaCode, ""), played.Now);
    }

    [Fact]
    public void TheScreensHandlerFindsWhatTheClickDidAndAnInventoryWithoutAHostDoesNothing()
    {
        var played = new Played(View(Item(1, "STR_GRENADE", LeftHand)));
        int? held = null;
        played.Inventory.OnMouseClick(_ => held = played.Inventory.HeldItem?.ItemId, 0);
        played.Click(120, 60);
        Assert.Equal(1, held);
        played.Inventory.Play = null;
        played.Click(120, 60, Right);
        Assert.Equal(1, held);
        Assert.False(played.Inventory.QuickDrop());
    }
}
