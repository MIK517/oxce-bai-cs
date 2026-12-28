using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 4 S7: the widget <c>Inventory</c> played over a session and the rules (<c>src/Battlescape/Inventory.cpp</c>). The soldier carries a loaded gun (right hand), a grenade (back pack) and two
/// supplies (belt); two supplies lie on its tile. What each click sends and shows is <c>InventoryPlayTests</c>'.
/// </summary>
public sealed class InventoryPlayedTests
{
    private const int Gun = 0, Grenade = 1, Clip = 2, BeltSupply = 3, GroundSupply = 5, OtherGroundSupply = 6;
    private const byte Right = 3;

    private sealed class Screen : ScreenState
    {
        public Screen(ScreenContext context, Inventory inventory) : base(context) => Add(inventory);
    }

    private sealed class Playing
    {
        private readonly BattleUiContext _context;

        public Playing(bool inBattle, string grenade = "", UserOptions? options = null)
        {
            var rules = BattleInventoryTests.WithCosts(Rules);
            const string plain = "- type: GRENADE\n    battleType: 4\n    weight: 1";
            if (grenade.Length != 0) rules = Replaced(rules, plain, plain + "\n    " + grenade);
            (Campaign, _) = Requested(rules, "UFO_SUITED");
            Started(Campaign);
            Campaign.Execute(new BeginBriefing("T", "C"));
            Campaign.Execute(new ConfirmBriefing());
            Battle = Battle(Campaign);
            Soldier = Battle.Units.Single(static unit => unit.Faction == BattleFaction.Player);
            if (inBattle) Campaign.Execute(new StartFirstTurn());
            _context = BattleScreenMods.Context(Campaign, options: options);
            if (inBattle) Assert.Empty(_context.Commands.Execute(new OpenInventory(Soldier.Id)).Events);
            var layer = _context.Layer;
            Inventory = new Inventory(layer, _context.Content!.Sprites, _context.Content.Scripts, BattlePresentationModel.From(_context.Queries)!, 320, 200)
            {
                Play = new InventoryPlay(_context.Commands, _context.Queries.QueryInventory, new SplitMix64RandomSource(1)) { PlaySound = cue => Sounds.Add(cue.Sound), Dismissed = () => Dismissed = true },
            };
            _context.Screens.Push(new Screen(layer, Inventory));
            _context.Screens.Cycle();
            Refresh();
        }

        public CampaignState Campaign { get; }
        public BattleState Battle { get; }
        public BattleUnit Soldier { get; }
        public Inventory Inventory { get; }
        public List<int> Sounds { get; } = [];
        public bool Dismissed { get; private set; }
        public object? Top => _context.Screens.Top;

        public void Refresh() => Inventory.Show(_context.Queries.QueryInventory(Soldier.Id), firstPage: true);

        public void Click(int x, int y, byte button = 1, InputKeyModifiers keys = InputKeyModifiers.None)
        {
            var press = ScreenHarness.LayerPress(_context.Layer, x, y) with { PointerButton = button };
            _context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, press.X, press.Y, 1, 1, 0));
            _context.Layer.Modifiers = keys;
            _context.Screens.HandleInput(press);
            _context.Screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButtons = 0 });
            _context.Layer.Modifiers = InputKeyModifiers.None;
            _context.Screens.Cycle();
        }

        public void Click(Surface surface) => Click(surface.X + surface.Width / 2, surface.Y + surface.Height / 2);

        public BattleItem Item(int id) => Battle.Items.Single(item => item.Id == id);

        /// <summary>The middle of an item's cell on the ground.</summary>
        public (int X, int Y) OnGround(int id) => Inventory.Ground.PlaceOf(id) is { } place ? (place.X * 16 + 8, 152 + place.Y * 16 + 8) : throw new InvalidOperationException($"Item {id} has no place on the ground.");
    }

    [Fact]
    public void AnItemIsPutDownTakenUpAgainAndUnloaded()
    {
        var play = new Playing(inBattle: false);
        play.Click(200, 80);
        Assert.Equal(BeltSupply, play.Inventory.HeldItem!.ItemId);
        play.Click(5 * 16 + 8, 152 + 8);
        Assert.Equal((null, "STR_GROUND", (5, 0)), (play.Inventory.HeldItem, play.Item(BeltSupply).Slot, play.Inventory.Ground.PlaceOf(BeltSupply)!.Value));
        // One of the ground's own supplies is taken from their pile and laid on the one put down.
        var (x, y) = play.OnGround(GroundSupply);
        play.Click(x, y);
        Assert.Equal(GroundSupply, play.Inventory.HeldItem!.ItemId);
        play.Click(5 * 16 + 8, 152 + 8);
        Assert.Equal(((5, 0), (0, 0)), (play.Inventory.Ground.PlaceOf(GroundSupply)!.Value, play.Inventory.Ground.PlaceOf(OtherGroundSupply)!.Value));
        // Into the belt's free cell.
        play.Click(5 * 16 + 8, 152 + 8);
        play.Click(200, 80);
        Assert.Equal(("STR_BELT", 0), (play.Inventory.View!.Carried.Single(static item => item.ItemId is BeltSupply or GroundSupply).Slot, play.Inventory.View.Carried.Single(static item => item.ItemId is BeltSupply or GroundSupply).SlotX));
        play.Sounds.Clear();
        play.Click(30, 60, keys: InputKeyModifiers.Shift);
        Assert.Equal(("STR_RIGHT_HAND", "STR_GROUND"), (play.Item(Gun).Slot, play.Item(Clip).Slot));
        // The clip fell without a place, so that all lies anew.
        Assert.Equal([38], play.Sounds);
        (x, y) = play.OnGround(Clip);
        play.Click(x, y);
        play.Click(30, 60);
        Assert.Equal((Clip, null), (play.Item(Gun).AmmoSlots[0], play.Inventory.HeldItem));
        Assert.Equal([38, 17], play.Sounds);
        Assert.Equal(60, play.Soldier.TimeUnits);
    }

    [Fact]
    public void InTheBattleAMoveIsPaidAndOneThatCannotBeLeavesTheItemHeld()
    {
        var play = new Playing(inBattle: true);
        play.Click(30, 60);
        play.Click(8, 160 + 32);
        // A drop from a hand costs the section's 5.
        Assert.Equal((55, "STR_GROUND", 55), (play.Soldier.TimeUnits, play.Item(Gun).Slot, play.Inventory.View!.TimeUnits));
        play.Soldier.TimeUnits = 1;
        play.Refresh();
        var (x, y) = play.OnGround(Gun);
        play.Click(x, y);
        play.Click(120, 60);
        Assert.Equal((Gun, "STR_NOT_ENOUGH_TIME_UNITS", "STR_GROUND"), (play.Inventory.HeldItem!.ItemId, play.Inventory.Warning, play.Item(Gun).Slot));
        play.Click(120, 60, Right);
        Assert.Null(play.Inventory.HeldItem);
        play.Click(120, 60, Right);
        Assert.True(play.Dismissed);
    }

    [Fact]
    public void ACtrlClickFindsTheHandAndADropOnAnotherItemSaysNothing()
    {
        var play = new Playing(inBattle: false);
        play.Click(200, 80, keys: InputKeyModifiers.Control);
        Assert.Equal("STR_GROUND", play.Item(BeltSupply).Slot);
        // The gun is in the right hand; the left one is the nearest place.
        var (x, y) = play.OnGround(GroundSupply);
        play.Click(x, y, keys: InputKeyModifiers.Control);
        Assert.Equal(("STR_LEFT_HAND", ""), (play.Item(GroundSupply).Slot, play.Inventory.Warning));
        // A place that is taken by what is no weapon says nothing to a drop by hand.
        play.Click(120, 60);
        play.Click(216, 80);
        Assert.Equal((GroundSupply, ""), (play.Inventory.HeldItem!.ItemId, play.Inventory.Warning));
    }

    /// <summary><c>haveAnyAmmo</c> is true for what takes no ammunition, so that the unload button finds a built-in grenade too.</summary>
    [Fact]
    public void WithItsOptionTheUnloadButtonUnprimesABuiltInGrenadeInAHand()
    {
        var play = new Playing(inBattle: false, grenade: "fixedWeapon: true", options: UserOptions.Defaults.With("oxceInventoryUnloadFixedWeapons", "true"));
        var grenade = play.Item(Grenade);
        (grenade.Slot, grenade.SlotX, grenade.SlotY, grenade.FuseTimer) = ("STR_LEFT_HAND", 0, 0, 0);
        play.Refresh();
        Assert.True(play.Inventory.Unload());
        Assert.Equal((-1, "STR_LEFT_HAND", "STR_GRENADE_IS_DEACTIVATED"), (grenade.FuseTimer, grenade.Slot, play.Inventory.Warning));
        // Not primed it has nothing to give up, of which nothing is said.
        play.Inventory.ShowWarning("");
        Assert.False(play.Inventory.Unload());
        Assert.Equal("", play.Inventory.Warning);
    }

    [Fact]
    public void AnItemThatAnotherPlayerTookIsLetGoWithAWord()
    {
        var play = new Playing(inBattle: false);
        play.Click(200, 80);
        var held = play.Item(play.Inventory.HeldItem!.ItemId);
        play.Battle.RemoveItem(held);
        play.Click(120, 60);
        Assert.Equal((null, "battle.inventory-item-unknown"), (play.Inventory.HeldItem, play.Inventory.Warning));
        Assert.DoesNotContain(play.Inventory.View!.Carried, item => item.ItemId == held.Id);
    }

    [Fact]
    public void TheRefusalsOfAPlaceHaveTheReferencesMessages() => Assert.Equal(
        ["STR_CANNOT_PLACE_ITEM_INTO_THIS_SECTION", "STR_NOT_ENOUGH_SPACE", "STR_NOT_ENOUGH_TIME_UNITS"],
        new[] { BattleInventoryReasons.SectionUnsupported, BattleInventoryReasons.NoRoom, BattleInventoryReasons.NotEnoughTimeUnits }.Select(static reason => CampaignActionBlocked.From(reason).TextKey));

    [Fact]
    public void TheFuseIsSetInItsWindowAndSwitchedOffByTheNextRightClick()
    {
        var play = new Playing(inBattle: false, grenade: "fuseType: -1");
        play.Campaign.Execute(new MoveInventoryItem(play.Soldier.Id, Grenade, "STR_LEFT_HAND", 0, 0));
        play.Refresh();
        play.Click(120, 60, Right);
        play.Click(Assert.IsType<PrimeGrenadeState>(play.Top).Buttons[5]);
        Assert.Equal((5, 5), (play.Item(Grenade).FuseTimer, play.Inventory.View!.Carried.Single(static item => item.ItemId == Grenade).FuseTimer));
        Assert.IsType<Screen>(play.Top);
        play.Click(120, 60, Right);
        Assert.Equal((-1, "STR_GRENADE_IS_DEACTIVATED"), (play.Item(Grenade).FuseTimer, play.Inventory.Warning));
        Assert.False(play.Dismissed);
    }
}
