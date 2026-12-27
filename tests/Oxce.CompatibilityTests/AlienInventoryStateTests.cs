using System.Text.RegularExpressions;
using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>Phase 8 branch 4 S11: what a unit holds (<c>src/Battlescape/AlienInventoryState.cpp</c>, <c>AlienInventory.cpp</c>), the host's answer that it shows and the click that opens it.</summary>
public sealed class AlienInventoryStateTests
{
    private const byte Left = 1, Middle = 2, Right = 3;
    private const string RightHand = "STR_RIGHT_HAND", LeftHand = "STR_LEFT_HAND";

    /// <summary>The colour of every item's picture.</summary>
    private const byte Item = 101;

    /// <summary>A file of the fixture under another name: the buttons are 32x22, the paperdoll is 40x70.</summary>
    private static string Picture(string name, string file) => $"  - {{typeSingle: {name}, fileSingle: {file}.png}}\n";

    private static readonly string Marks = "extraSprites:\n" + Picture("BigWoundIndicator", "InvCopy") + Picture("BigBurnIndicator", "InvPasteEmpty");
    private static readonly string Pictures = "extraSprites:\n" + Picture("AlienInventory", "InvCopy") + Picture("AlienInventory2", "InvPasteEmpty");

    private static readonly Dictionary<string, string> Strings = new() { ["RACE_TEST"] = "TESTER", ["STR_ALIEN_LEADER"] = "TESTER LEADER", ["STR_HEAD"] = "Head", ["STR_LEFT_LEG"] = "Left leg" };

    private static BattleAlienInventoryView View(bool big = false, params BattleHandItemView[] hands) => new(7, new("", "RACE_TEST"), "SMALL_VEHICLE_ARMOR", big, hands);

    private static BattleHandItemView Gun(string slot, int id = 70) => new(id, "GUN", slot);

    // ---- the screen by itself ----

    private sealed record Shown(AlienInventoryState Screen, BattleUiContext Battle)
    {
        public object? Top => Battle.Screens.Top;

        public byte At(int x, int y) => Drawn(Screen.Items).GetPixel(x, y);

        public void Click(int x, int y, byte button) => AlienInventoryStateTests.Click(Battle, x, y, button);
    }

    private static IndexedSurface Drawn(Surface surface)
    {
        var picture = new IndexedSurface(ScreenContext.OriginalWidth, ScreenContext.OriginalHeight);
        surface.Blit(picture);
        return picture;
    }

    private static void Click(BattleUiContext battle, int x, int y, byte button)
    {
        var press = ScreenHarness.LayerPress(battle.Layer, x, y) with { PointerButton = button };
        battle.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, press.X, press.Y, 1, 1, 0));
        battle.Screens.HandleInput(press);
        battle.Screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButtons = 0 });
    }

    private static void Cancel(BattleUiContext battle) =>
        battle.Screens.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, unchecked((uint)battle.Layer.Keys["keyCancel"]), InputKeyModifiers.None));

    private static Shown Show(BattleAlienInventoryView view, string changes = "", UserOptions? options = null, Func<long>? clock = null, IBattlePresentationScripts? scripts = null)
    {
        var arena = Duel();
        var battle = BattleScreenMods.Context(arena.Campaign, strings: Strings, changes: changes, options: options, clock: clock);
        if (scripts is not null) battle = new BattleUiContext(battle.Commands, battle.Queries, battle.Layer) { Content = battle.Content! with { Scripts = scripts } };
        var model = new BattlePresentationModel(BattleViewer.LocalPlayer, battle.Queries.QueryBattle()!, [], []);
        var screen = new AlienInventoryState(battle, model, view);
        battle.Screens.Push(screen);
        battle.Screens.Tick(TimeSpan.Zero);
        return new(screen, battle);
    }

    [Fact]
    public void TheScreenIsLaidOutAsInTheReference()
    {
        var screen = Show(View(), "alienInventoryOffsetX: 70\n").Screen;
        Assert.Equal(new Surface[] { screen.Background, screen.Soldier, screen.UnitName, screen.FatalWounds, screen.ArmorButton, screen.Items }, screen.Surfaces);
        Assert.Equal(
        [
            (0, 0, 320, 200), (70, 0, 250, 200), (6, 6, 308, 17), (6, 32, 100, 48), (140, 65, 40, 70), (0, 0, 320, 200),
        ], screen.Surfaces.Select(static surface => (surface.X, surface.Y, surface.Width, surface.Height)));
        Assert.Equal(screen.Context.Content.GetPalette("PAL_BATTLESCAPE").Colors[20], screen.Palette[20]);
        Assert.Equal((BattlePanelFixture.SlotText, BattlePanelFixture.SlotText), (screen.UnitName.Color, screen.FatalWounds.Color));
        Assert.Equal((TextHorizontalAlign.Center, "TESTER", ""), (screen.UnitName.Align, screen.UnitName.Content, screen.FatalWounds.Content));
        Assert.Same(screen.Context.Content.GetFont("FONT_BIG"), screen.UnitName.Font);
        Assert.Same(screen.Context.Content.GetFont("FONT_SMALL"), screen.FatalWounds.Font);
        Assert.Equal((true, true), (screen.UnitName.HighContrast, screen.FatalWounds.HighContrast));
        Assert.All(screen.Surfaces, static surface => Assert.True(surface.Visible));
    }

    [Fact]
    public void ANameThatIsNoStringIsShownAsItIs() => Assert.Equal("Anna Bohr", Show(View() with { Name = new("Anna Bohr", "") }).Screen.UnitName.Content);

    [Theory]
    [InlineData("", false, 0)]
    [InlineData("both", false, BattlePanelFixture.CopyButton)]
    [InlineData("both", true, BattlePanelFixture.PasteButton)]
    [InlineData("one", true, BattlePanelFixture.CopyButton)]
    public void ASoldierHasABackgroundOfItsOwnWhereTheModHasOne(string pictures, bool soldier, int color)
    {
        var view = View() with { Soldier = soldier ? new("STR_SOLDIER", 0, "STR_PLAIN", false, 0, 0) : null };
        var shown = Show(view, pictures switch { "both" => Pictures, "one" => "extraSprites:\n" + Picture("AlienInventory", "InvCopy"), _ => "" });
        Assert.Equal(color, shown.Screen.Background.Buffer!.GetPixel(5, 5));
        // The button's copy of it was taken before the picture came.
        Assert.Equal(0, shown.Screen.ArmorButton.Buffer!.GetPixel(5, 5));
    }

    [Theory]
    [InlineData("SMALL_VEHICLE_ARMOR", null, BattlePanelFixture.Paperdoll)]
    [InlineData(BattleScreenMods.Unpictured, null, 0)]
    // A soldier's picture is that of its own armor.
    [InlineData(BattleScreenMods.Unpictured, "STR_PLAIN", BattlePanelFixture.Paperdoll)]
    public void ThePaperdollIsThatOfTheArmor(string armor, string? soldier, int color)
    {
        var rules = $"armors:\n  - {{type: {BattleScreenMods.Unpictured}, corpseBattle: [CORPSE], loftempsSet: [0], spriteInv: NO_PICTURE}}\n";
        var shown = Show(View() with { ArmorId = armor, Soldier = soldier is null ? null : new("STR_SOLDIER", 0, soldier, false, 0, 0) }, rules);
        Assert.Equal(color, shown.Screen.Soldier.Buffer!.GetPixel(5, 5));
    }

    [Fact]
    public void WoundsAndFireAreShownWhereTheModHasPicturesForThem()
    {
        var hurt = View() with { FatalWounds = [1, 0, 0, 0, 0, 2], Burns = true };
        var screen = Show(hurt, Marks).Screen;
        Assert.Equal((BattlePanelFixture.CopyButton, BattlePanelFixture.PasteButton, "Head\nLeft leg\n"), (Mark(screen, 40), Mark(screen, 120), screen.FatalWounds.Content));
        Assert.Equal((0, 0, 0), (screen.Soldier.Buffer!.GetPixel(111, 40), screen.Soldier.Buffer.GetPixel(120, 31), screen.Soldier.Buffer.GetPixel(120, 54)));
        // Only wounds, only fire, and neither.
        screen = Show(hurt with { Burns = false }, Marks).Screen;
        Assert.Equal((BattlePanelFixture.CopyButton, 0, "Head\nLeft leg\n"), (Mark(screen, 40), Mark(screen, 120), screen.FatalWounds.Content));
        screen = Show(hurt with { FatalWounds = [0, 0, 0, 0, 0, 0] }, Marks).Screen;
        Assert.Equal((0, BattlePanelFixture.PasteButton, ""), (Mark(screen, 60), Mark(screen, 120), screen.FatalWounds.Content));
        // The list is the mod's to turn off, and without the picture there is none.
        screen = Show(hurt, Marks + "interfaces:\n  - type: inventory\n    elements:\n      - {id: textName, custom: 1}\n").Screen;
        Assert.Equal((BattlePanelFixture.CopyButton, ""), (Mark(screen, 40), screen.FatalWounds.Content));
        screen = Show(hurt).Screen;
        Assert.Equal((0, 0, ""), (Mark(screen, 60), Mark(screen, 120), screen.FatalWounds.Content));

        static byte Mark(AlienInventoryState screen, int x) => screen.Soldier.Buffer!.GetPixel(x, 40);
    }

    [Theory]
    [InlineData(false, 96, 192)]
    [InlineData(true, 64, 224)]
    public void TheHandsAreMovedAndThoseOfABigUnitApart(bool big, int right, int left)
    {
        var shown = Show(View(big, Gun(RightHand), Gun(LeftHand, 71)));
        foreach (var x in new[] { right, left })
        {
            Assert.Equal((0, BattlePanelFixture.Grid, 0), (shown.At(x - 1, 50), shown.At(x, 50), shown.At(x + 1, 41)));
            // An item of one cell is in the middle.
            Assert.Equal((0, Item), (shown.At(x + 7, 56), shown.At(x + 8, 56)));
        }
        // Not the belt, and the border all around.
        var empty = Show(View(big));
        foreach (var x in new[] { right, left }) Assert.Equal((BattlePanelFixture.Grid, 0, 0), (empty.At(x + 31, 87), empty.At(x + 32, 87), empty.At(x + 31, 88)));
        var picture = Drawn(shown.Screen.Items);
        Assert.DoesNotContain(Enumerable.Range(0, 200).SelectMany(y => Enumerable.Range(left + 40, 320 - left - 40).Select(x => picture.GetPixel(x, y))), static pixel => pixel != 0);
        Assert.Equal(0, Show(View(big, Gun(RightHand))).At(left + 8, 56));
    }

    [Fact]
    public void TheModPlacesTheHands()
    {
        var shown = Show(View(true, Gun(RightHand), Gun(LeftHand, 71)), "alienInventoryOffsetX: 60\nalienInventoryOffsetBigUnit: 10\n");
        Assert.Equal((BattlePanelFixture.Grid, BattlePanelFixture.Grid, 0, 0), (shown.At(66, 40), shown.At(182, 40), shown.At(65, 40), shown.At(181, 40)));
        shown.Click(67, 41, Middle);
        Assert.IsType<InfoboxState>(shown.Top);
    }

    [Theory]
    [InlineData(-90, -90)]
    [InlineData(200, 10)]
    public void AHandAtTheEdgeKeepsItsBorderThere(int offset, int spread)
    {
        var shown = Show(View(true), $"alienInventoryOffsetX: {offset}\nalienInventoryOffsetBigUnit: {spread}\n");
        // 112 - 90 - 90 is beyond the left edge; 112 + 200 + 10 beyond the right one: neither is an error. 16 + 200 - 10 is whole.
        if (offset < 0) Assert.Equal((BattlePanelFixture.Grid, 0), (shown.At(16, 40), shown.At(0, 40)));
        else Assert.Equal((BattlePanelFixture.Grid, 0), (shown.At(206, 40), shown.At(319, 40)));
        shown = Show(View(), "alienInventoryOffsetX: -20\n");
        Assert.Equal((BattlePanelFixture.Grid, 0, BattlePanelFixture.Grid, 0), (shown.At(0, 50), shown.At(1, 50), shown.At(27, 50), shown.At(28, 50)));
        shown = Show(View(), "alienInventoryOffsetX: 190\n");
        Assert.Equal((BattlePanelFixture.Grid, 0, BattlePanelFixture.Grid), (shown.At(302, 50), shown.At(303, 50), shown.At(319, 50)));
    }

    [Theory]
    [InlineData(Left)]
    [InlineData(Right)]
    public void ALeftOrRightClickCloses(byte button)
    {
        var shown = Show(View(false, Gun(RightHand)));
        shown.Click(100, 45, button);
        Assert.NotSame(shown.Screen, shown.Top);
        Assert.IsNotType<InfoboxState>(shown.Top);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheKeyCloses(bool disabled)
    {
        var shown = Show(View(), options: UserOptions.Defaults.With("oxceDisableAlienInventory", disabled ? "true" : "false"));
        Assert.Same(shown.Screen, shown.Top);
        Cancel(shown.Battle);
        Assert.NotSame(shown.Screen, shown.Top);
    }

    [Theory]
    // The hands with something in them, and the armor between them.
    [InlineData(false, 100, 45, true)]
    [InlineData(false, 200, 45, false)]
    [InlineData(true, 70, 45, true)]
    [InlineData(true, 100, 45, false)]
    [InlineData(false, 145, 70, true)]
    [InlineData(true, 145, 70, true)]
    [InlineData(false, 20, 150, false)]
    // The belt, whose items the screen does not have.
    [InlineData(false, 273, 73, false)]
    public void AMiddleClickOnAnItemOrTheArmorNamesTheUfopaedia(bool big, int x, int y, bool asks)
    {
        var shown = Show(View(big, Gun(RightHand), Gun("STR_BELT", 72)));
        shown.Click(x, y, Middle);
        if (!asks)
        {
            Assert.Same(shown.Screen, shown.Top);
            return;
        }
        var box = Assert.IsType<InfoboxState>(shown.Top);
        Assert.Contains(box.Surfaces.OfType<Text>(), static text => text.Content == BattleViewModel.UfopaediaCode);
    }

    [Theory]
    [InlineData(false, 200, true)]
    [InlineData(false, 232, false)]
    // The left hand of a big unit is drawn at 224.
    [InlineData(true, 200, false)]
    [InlineData(true, 232, true)]
    public void AMiddleClickFindsTheItemInTheLeftHandWhereItIsDrawn(bool big, int x, bool asks)
    {
        var shown = Show(View(big, Gun(LeftHand)));
        shown.Click(x, 45, Middle);
        Assert.Equal(asks, shown.Top is InfoboxState);
    }

    [Fact]
    public void AnItemOverTheArmorNamesTheUfopaediaOnce()
    {
        // 16 + 130 is over the armor's button: both hear the click.
        var shown = Show(View(false, Gun(RightHand)), "alienInventoryOffsetX: 130\n");
        shown.Click(150, 70, Middle);
        var box = Assert.IsType<InfoboxState>(shown.Top);
        Cancel(shown.Battle);
        shown.Battle.Screens.Tick(TimeSpan.Zero);
        Assert.NotSame(box, shown.Top);
        Assert.Same(shown.Screen, shown.Top);
    }

    [Fact]
    public void AModMayTurnTheScreenOff()
    {
        var shown = Show(View(false, Gun(RightHand)) with { FatalWounds = [1, 0, 0, 0, 0, 0] }, Marks, UserOptions.Defaults.With("oxceDisableAlienInventory", "true"));
        var screen = shown.Screen;
        Assert.Equal(("STR_THIS_FEATURE_IS_DISABLED_5", 153, true, ""), (screen.UnitName.Content, screen.UnitName.Height, screen.UnitName.WordWrap, screen.FatalWounds.Content));
        Assert.Equal((false, false), (screen.Soldier.Visible, screen.Items.Visible));
        // Its widget hears no click, and the armor's button has no page.
        foreach (var button in new[] { Left, Right, Middle }) shown.Click(145, 70, button);
        Assert.Same(screen, shown.Top);
    }

    [Fact]
    public void TheItemsAreAnimatedByTheScreensOwnCounter()
    {
        var now = 0L;
        var scripts = new Listening();
        var values = new BattleScriptItemValues(70, "GUN", [7]);
        var shown = Show(View(false, Gun(RightHand)) with { ItemScripts = new([], [], [values]) }, clock: () => now, scripts: scripts);
        Assert.Same(values, scripts.Scene!.ScriptItem(70));
        Assert.Equal(Item, shown.At(110, 60));
        for (var step = 1; step <= 3; step++)
        {
            now += AlienInventory.AnimationInterval + 1;
            shown.Battle.Screens.Tick(TimeSpan.FromMilliseconds(16));
            Assert.Equal(Item + step, shown.At(110, 60));
        }
        shown.Battle.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.Equal(Item + 3, shown.At(110, 60));
    }

    /// <summary>Each frame of an item is that of the animation's step.</summary>
    private sealed class Listening : IBattlePresentationScripts, IBattleSceneScripts
    {
        private readonly PlainBattleScripts _plain = new();

        public IBattleScriptScene? Scene { get; private set; }

        public IBattleSceneScripts Over(IBattleScriptScene scene)
        {
            Scene = scene;
            return this;
        }

        public int UnitSprite(int unitId, int sprite, int offset, int part, int animationFrame, int shade) => _plain.UnitSprite(unitId, sprite, offset, part, animationFrame, shade);
        public int ItemSprite(int itemId, string itemType, int sprite, int offset, int part, int animationFrame, int shade) => sprite + animationFrame;
        public BattlePixelColors UnitColors(int unitId, int part, int animationFrame, int shade, int burn) => _plain.UnitColors(unitId, part, animationFrame, shade, burn);
        public BattlePixelColors ItemColors(int itemId, string itemType, int part, int animationFrame, int shade) => _plain.ItemColors(itemId, itemType, part, animationFrame, shade);
        public int MoveSound(int unitId, int phase, BattleStepSounds sounds, bool arrived, bool standing = false) => _plain.MoveSound(unitId, phase, sounds, arrived, standing);
        public BattleVaporParticle Vapor(BattleVaporCloud cloud, int number, BattleVaporParticle start, Oxce.Core.Random.IRandomSource random) => _plain.Vapor(cloud, number, start, random);
    }

    // ---- over the battle ----

    private sealed class Playing
    {
        public Playing(UserOptions? options = null, ISessionCommandScheduler? scheduler = null, string changes = "", Action<Arena>? change = null)
        {
            Arena = Duel();
            change?.Invoke(Arena);
            Context = BattleScreenMods.Context(Arena.Campaign, strings: Strings, options: options, changes: changes, scheduler: scheduler);
            Assert.True(Context.Open());
            Cycle();
            Battlescape = Assert.IsType<BattlescapeState>(Top);
            Screen = Open();
        }

        public Arena Arena { get; }
        public BattleUiContext Context { get; }
        public BattlescapeState Battlescape { get; }
        public AlienInventoryState Screen { get; }
        public object? Top => Context.Screens.Top;

        private AlienInventoryState Open()
        {
            var at = Arena.Alien.Position!.Value;
            var (x, y) = (from down in Enumerable.Range(6, Battlescape.Icons.Y - 12)
                          from across in Enumerable.Range(6, Battlescape.Map.Width - 12)
                          where Battlescape.Map.Camera.ConvertScreenToMap(across, down + 10) == (at.X, at.Y)
                          select (across, down)).First();
            Click(Context, x, y, Middle);
            return Assert.IsType<AlienInventoryState>(Top);
        }

        public void Cycle() => Step(Context);
    }

    [Fact]
    public void AnotherPlayersActionIsShownAndClosesTheScreenOfAUnitThatIsOut()
    {
        var play = new Playing();
        Assert.Empty(play.Screen.Items.View!.Hands);
        var gun = GunFor(play.Arena.Battle, play.Arena.Alien);
        play.Cycle();
        Assert.Equal(gun.Id, Assert.Single(play.Screen.Items.View!.Hands).ItemId);
        play.Arena.Alien.Status = BattleUnitStatus.Unconscious;
        play.Arena.Battle.MarkChanged();
        play.Cycle();
        Assert.Same(play.Battlescape, play.Top);
    }

    [Fact]
    public void AFireThatIsOutIsShownNoMore()
    {
        var play = new Playing(changes: Marks, change: static arena => arena.Alien.Fire = 2);
        Assert.Equal(BattlePanelFixture.PasteButton, play.Screen.Soldier.Buffer!.GetPixel(120, 40));
        play.Arena.Alien.Fire = 0;
        play.Arena.Battle.MarkChanged();
        play.Cycle();
        Assert.Equal(0, play.Screen.Soldier.Buffer!.GetPixel(120, 40));
    }

    [Fact]
    public void AScreenThatIsTurnedOffFollowsNothing()
    {
        var play = new Playing(UserOptions.Defaults.With("oxceDisableAlienInventory", "true"));
        play.Arena.Battle.MarkChanged();
        play.Cycle();
        Assert.Equal((play.Screen, "STR_THIS_FEATURE_IS_DISABLED_5"), (play.Top, play.Screen.UnitName.Content));
    }

    [Fact]
    public void WhileTheHostRunsAnotherCommandTheScreenStays()
    {
        var scheduler = new ManualSessionScheduler();
        var play = new Playing(scheduler: scheduler);
        // Another player's end of the turn.
        var run = Assert.IsAssignableFrom<ISessionPort>(play.Context.Commands).Submit(new EndTurn(play.Arena.Soldier.Id));
        Assert.True(play.Context.Queries.Busy);
        play.Cycle();
        Assert.Same(play.Screen, play.Top);
        Assert.True(scheduler.RunNext());
        Assert.True(run.TryTake(out _));
        play.Arena.Alien.Status = BattleUnitStatus.Unconscious;
        play.Arena.Battle.MarkChanged();
        play.Cycle();
        Assert.Same(play.Battlescape, play.Top);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheMaximizeOptionShowsItInTheOriginalResolution(bool maximize)
    {
        var play = new Playing(UserOptions.Defaults.With("maximizeInfoScreens", maximize ? "true" : "false").With("battlescapeScale", "2"));
        Assert.Equal(maximize ? (0, 0) : (160, 100), (play.Screen.Background.X, play.Screen.Background.Y));
        Cancel(play.Context);
        play.Cycle();
        Assert.Same(play.Battlescape, play.Top);
        Assert.Equal((640, 400), (play.Context.Layer.BaseWidth, play.Context.Layer.BaseHeight));
    }

    [Fact]
    public void AMiddleClickFindsTheItemWhereTheScreenIsCentred()
    {
        var play = new Playing(UserOptions.Defaults.With("maximizeInfoScreens", "false").With("battlescapeScale", "2"), change: static arena => GunFor(arena.Battle, arena.Alien));
        Assert.Equal((160, 100), (play.Screen.Items.X, play.Screen.Items.Y));
        // Beside the hand, then on it: 100, 45 of the screen itself.
        Click(play.Context, 160 + 90, 100 + 45, Middle);
        Assert.Same(play.Screen, play.Top);
        Click(play.Context, 160 + 100, 100 + 45, Middle);
        Assert.IsType<InfoboxState>(play.Top);
    }

    // ---- the host's answer ----

    private static BattleAlienInventoryView? Asked(Arena arena, BattleUnit? unit = null) => arena.Campaign.GetQuery<IBattleViewQuery>()!.QueryAlienInventory(BattleViewer.LocalPlayer, (unit ?? arena.Alien).Id);

    [Fact]
    public void TheAnswerHasWhatIsInTheHandsAndNothingElse()
    {
        var arena = Duel();
        var gun = GunFor(arena.Battle, arena.Alien);
        arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Alien.Id, Slot = "STR_BELT" });
        var view = Asked(arena)!;
        Assert.Equal([new BattleHandItemView(gun.Id, "GUN", RightHand)], view.Hands);
        Assert.Equal((arena.Alien.Id, arena.Alien.ArmorId, false, false, null, null), (view.UnitId, view.ArmorId, view.IsBig, view.Burns, view.Soldier, view.ItemScripts));
        Assert.Equal(6, view.FatalWounds.Count);
        Assert.True(Asked(Flat(bigAlien: true))!.IsBig);
    }

    [Fact]
    public void TheWoundsAndTheFireAreToldUnlessAScriptTurnedTheIndicatorsOff()
    {
        var arena = Duel();
        (arena.Alien.Fire, arena.Alien.FatalWounds[2]) = (3, 4);
        var view = Asked(arena)!;
        Assert.True(view.Burns);
        Assert.Equal([0, 0, 4, 0, 0, 0], view.FatalWounds);
        arena.Alien.DisableIndicators = true;
        view = Asked(arena)!;
        Assert.False(view.Burns);
        Assert.Empty(view.FatalWounds);
    }

    [Fact]
    public void OnlyAUnitThatTheSideSeesAndThatIsNotOutIsTold()
    {
        var arena = Duel();
        Assert.NotNull(Asked(arena));
        Assert.NotNull(Asked(arena, arena.Soldier));
        var query = arena.Campaign.GetQuery<IBattleViewQuery>()!;
        Assert.Null(query.QueryAlienInventory(BattleViewer.LocalPlayer, 9999));
        Assert.Throws<ArgumentOutOfRangeException>(() => query.QueryAlienInventory(new BattleViewer((BattleFaction)9), arena.Alien.Id));
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        Assert.Null(Asked(arena));
        arena.Alien.Status = BattleUnitStatus.Standing;
        Assert.NotNull(Asked(arena));
        arena.Forget();
        Assert.Null(Asked(arena));
    }

    [Theory]
    [InlineData("", "", "RACE_X")]
    [InlineData("", "showFullNameInAlienInventory: true", "STR_ALIEN_LEADER")]
    [InlineData("    showFullNameInAlienInventory: 1\n", "", "STR_ALIEN_LEADER")]
    [InlineData("    showFullNameInAlienInventory: 0\n", "showFullNameInAlienInventory: true", "RACE_X")]
    public void AnAlienIsNamedByItsRaceUnlessTheModShowsItsRank(string unit, string global, string name)
    {
        // The rank is a part of the type.
        var arena = Duel(unitExtra: "    race: RACE_X\n" + unit, global: global, more: static rules => Regex.Replace(rules, @"\bALIEN\b", "STR_ALIEN_LEADER"));
        Assert.Equal(new BattleUnitNameView("", name), Asked(arena)!.Name);
        // The same for X-COM's units that are no soldiers.
        arena.Alien.OriginalFaction = BattleFaction.Player;
        Assert.Equal(new BattleUnitNameView("", name), Asked(arena)!.Name);
    }

    [Fact]
    public void ACivilianIsNamedByItsTypeAndASoldierByItsName()
    {
        var arena = Duel(unitExtra: "    race: RACE_X\n");
        var soldier = Asked(arena, arena.Soldier)!;
        Assert.Equal("", soldier.Name.NameId);
        Assert.NotEqual("", soldier.Name.Name);
        var personal = arena.Battle.CampaignLink!.SoldierOf(arena.Soldier.SoldierId!.Value)!.Personal;
        Assert.Equal((personal.Rank, personal.Armor, personal.Look), (soldier.Soldier!.Rank, soldier.Soldier.Armor, soldier.Soldier.Look));
        arena.Alien.OriginalFaction = BattleFaction.Neutral;
        Assert.Equal(new BattleUnitNameView("", arena.Alien.UnitType), Asked(arena)!.Name);
    }

    [Fact]
    public void TheScriptsValuesOfTheItemsComeWithTheAnswer()
    {
        var arena = BattlePresentationScriptTests.Scripted([("GUN", "recolorItemSprite", "var ptr RuleItem r; item.getRuleItem r; var int v; item.getAmmoQuantity v; add new_pixel v; return new_pixel;")]);
        var gun = GunFor(arena.Battle, arena.Alien);
        arena.See();
        Assert.Contains(Asked(arena)!.ItemScripts!.Items, values => values.ItemId == gun.Id);
    }
}
