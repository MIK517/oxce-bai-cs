using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>Phase 8 branch 4 S12: the medikit's screen (<c>src/Battlescape/MedikitState.cpp</c>, <c>MedikitView.cpp</c>), alone and over the battle, and the host's answer that it follows.</summary>
public sealed class MedikitStateTests
{
    private const byte Left = 1, Middle = 2, Right = 3;

    private static readonly Dictionary<string, string> Strings = new() { ["STR_HEAD"] = "Head", ["STR_TORSO"] = "Torso", ["STR_RIGHT_ARM"] = "Right arm", ["STR_LEFT_ARM"] = "Left arm", ["STR_RIGHT_LEG"] = "Right leg", ["STR_LEFT_LEG"] = "Left leg", ["STR_SOOTHE"] = "Soothe" };

    private static BattleMedikitView View(params int[] wounds) => new(7, "GUN", wounds.Length == 0 ? new int[6] : wounds, 3, 2, 1);

    private static void Click(BattleUiContext battle, int x, int y, byte button = Left)
    {
        var press = ScreenHarness.LayerPress(battle.Layer, x, y) with { PointerButton = button };
        battle.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, press.X, press.Y, 1, 1, 0));
        battle.Screens.HandleInput(press);
        battle.Screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButtons = 0 });
    }

    private static void Key(BattleUiContext battle, uint key) => battle.Screens.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, InputKeyModifiers.None));

    // ---- the screen by itself ----

    private static MedikitState Show(BattleMedikitView view, string changes = "", int depth = 0, int height = 200) => Open(view, changes, depth, height).Screen;

    private static (MedikitState Screen, BattleUiContext Battle) Open(BattleMedikitView view, string changes = "", int depth = 0, int height = 200)
    {
        var battle = BattleScreenMods.Context(Duel().Campaign, strings: Strings, changes: changes);
        battle.Layer.BaseHeight = height;
        var screen = new MedikitState(battle, depth, 1, 2, view);
        battle.Screens.Push(screen);
        return (screen, battle);
    }

    [Fact]
    public void TheScreenIsLaidOutAsInTheReference()
    {
        var screen = Show(View());
        Assert.Equal(new Surface[]
        {
            screen.Background, screen.Body, screen.EndButton, screen.PainKillerTitle, screen.StimulantTitle, screen.HealTitle, screen.HealButton, screen.StimulantButton, screen.PainKillerButton,
            screen.PainKillerText, screen.StimulantText, screen.HealText, screen.PartText, screen.WoundText,
        }, screen.Surfaces);
        Assert.Equal(
        [
            (0, 0, 320, 200), (95, 60, 52, 58), (220, 140, 20, 20), (156, 37, 133, 9), (156, 73, 133, 9), (156, 109, 133, 9), (190, 120, 30, 20), (190, 84, 30, 20), (190, 48, 30, 20),
            (220, 52, 33, 17), (220, 88, 33, 17), (220, 124, 33, 17), (82, 120, 62, 9), (145, 120, 14, 9),
        ], screen.Surfaces.Select(static surface => (surface.X, surface.Y, surface.Width, surface.Height)));
        Assert.Equal((BattlePanelFixture.MedikitBorder, true), (screen.Background.Buffer!.GetPixel(5, 5), screen.IsScreen));
        var (big, small) = (screen.Context.Content.GetFont("FONT_BIG"), screen.Context.Content.GetFont("FONT_SMALL"));
        Assert.Equal(["STR_PAIN_KILLER", "STR_STIMULANT", "STR_HEAL"], new[] { screen.PainKillerTitle, screen.StimulantTitle, screen.HealTitle }.Select(static text => text.Content));
        Assert.All(new[] { screen.PainKillerTitle, screen.StimulantTitle, screen.HealTitle },
            text => Assert.Equal((small, (byte)0, true, TextHorizontalAlign.Center), (text.Font, text.Color, text.HighContrast, text.Align)));
        Assert.Equal(["1", "2", "3"], new[] { screen.PainKillerText, screen.StimulantText, screen.HealText }.Select(static text => text.Content));
        Assert.All(new[] { screen.PainKillerText, screen.StimulantText, screen.HealText },
            text => Assert.Equal((big, (byte)16, true, TextHorizontalAlign.Center), (text.Font, text.Color, text.HighContrast, text.Align)));
        Assert.Equal(("Head", "0"), (screen.PartText.Content, screen.WoundText.Content));
        Assert.All(new[] { screen.PartText, screen.WoundText }, text => Assert.Equal((small, true, TextHorizontalAlign.Left), (text.Font, text.HighContrast, text.Align)));
    }

    [Fact]
    public void TheModPlacesAndColoursItsParts()
    {
        var ids = new[] { "body", "buttonEnd", "textPK", "textStim", "textHeal", "buttonHeal", "buttonStim", "buttonPK", "numPK", "numStim", "numHeal", "textPart", "numWounds" };
        var elements = string.Concat(ids.Select(static (id, index) => $"      - {{id: {id}, pos: [{10 + index}, {20 + index}], color: {40 + index}}}\n"));
        var screen = Show(View(), "interfaces:\n  - type: medikit\n    elements:\n" + elements);
        Assert.Equal(ids.Select(static (_, index) => (10 + index, 20 + index)), screen.Surfaces.Skip(1).Select(static surface => (surface.X, surface.Y)));
        Assert.Equal([42, 43, 44, 48, 49, 50, 51, 52], screen.Surfaces.OfType<Text>().Select(static text => (int)text.Color));
    }

    [Theory]
    [InlineData("InvCopy", BattlePanelFixture.CopyButton)]
    [InlineData("NO_PICTURE", BattlePanelFixture.MedikitBorder)]
    public void AMedikitMayHaveItsOwnImageAndNames(string image, int color)
    {
        var screen = Show(View(), $"items:\n  - {{type: GUN, medikitBackground: {image}, painKillerActionName: STR_SOOTHE, stimulantActionName: STR_WAKE, healActionName: STR_MEND}}\n");
        Assert.Equal(color, screen.Background.Buffer!.GetPixel(5, 5));
        Assert.Equal(("Soothe", "STR_WAKE", "STR_MEND"), (screen.PainKillerTitle.Content, screen.StimulantTitle.Content, screen.HealTitle.Content));
    }

    [Theory]
    [InlineData(300, true)]
    [InlineData(302, false)]
    public void OverALargerBattlescapeOnlyTheScreensOwnPlaceIsCovered(int height, bool covers)
    {
        // An image that leaves the rest of the screen as it is.
        var screen = Show(View(), "items:\n  - {type: GUN, medikitBackground: InvCopy}\n", height: height);
        var background = screen.Background.Buffer!;
        Assert.Equal((covers, (height - 200) / 2), (screen.IsScreen, screen.Background.Y));
        var filled = covers ? 0 : 255;
        Assert.Equal((0, filled, filled, 0, 0), (background.GetPixel(66, 44), background.GetPixel(67, 44), background.GetPixel(256, 143), background.GetPixel(257, 143), background.GetPixel(256, 144)));
    }

    [Fact]
    public void ThePaletteIsThatOfTheDepth() => Assert.Equal(ScreenHarness.PublicContent.GetPalette("PAL_BATTLESCAPE_2").Colors[15], Show(View(), depth: 2).Palette[15]);

    [Theory]
    [InlineData("", 0, 3)]
    [InlineData("{id: body, color: 6, color2: 12}", 6, 12)]
    [InlineData("{id: body, color: 6}", 6, 15)]
    [InlineData("{id: textPart, color: 6}", 0, 3)]
    public void AWoundedPartHasAnotherColour(string element, int whole, int wounded)
    {
        var screen = Show(View(0, 0, 2, 0, 0, 1), element.Length == 0 ? "" : $"interfaces:\n  - type: medikit\n    elements:\n      - {element}\n");
        var drawn = new Oxce.Rendering.IndexedSurface(320, 200);
        screen.Body.Blit(drawn);
        Assert.Equal(new[] { whole, whole, wounded, whole, whole, wounded }.Select(static color => color == 0 ? BattlePanelFixture.BodyPixel : (color - 1) * 16 + BattlePanelFixture.BodyPixel),
            Enumerable.Range(0, 6).Select(part => (int)drawn.GetPixel(100, 60 + part * BattlePanelFixture.BodyPartRows)));
    }

    [Theory]
    [InlineData(Left)]
    [InlineData(Middle)]
    public void APartIsChosenByAClickAndTheFirstWoundedOneAtFirst(byte button)
    {
        var (screen, battle) = Open(View(0, 0, 2, 0, 0, 1));
        Assert.Equal((2, "Right arm", "2"), (screen.Body.Part, screen.PartText.Content, screen.WoundText.Content));
        Press(60 + 5 * BattlePanelFixture.BodyPartRows);
        Assert.Equal((5, "Left leg", "1"), (screen.Body.Part, screen.PartText.Content, screen.WoundText.Content));
        // Below the last row of the body there is nothing.
        Press(60 + 56);
        Assert.Equal(5, screen.Body.Part);
        Press(60 + BattlePanelFixture.BodyPartRows - 1);
        Assert.Equal((0, "Head", "0"), (screen.Body.Part, screen.PartText.Content, screen.WoundText.Content));
        // PARTS_STRING, by BattleUnit's numbers of the parts.
        string[] names = ["Head", "Torso", "Right arm", "Left arm", "Right leg", "Left leg"];
        foreach (var (part, name) in names.Index())
        {
            Press(60 + part * BattlePanelFixture.BodyPartRows);
            Assert.Equal((part, name), (screen.Body.Part, screen.PartText.Content));
        }
        // Where the pictures of several parts have a pixel the first one is chosen.
        Click(battle, 95 + 51, 60 + 5 * BattlePanelFixture.BodyPartRows, button);
        Assert.Equal((0, "Head"), (screen.Body.Part, screen.PartText.Content));

        void Press(int y) => Click(battle, 100, y, button);
    }

    // ---- over the battle ----

    private sealed class Playing
    {
        public Playing((Arena Arena, BattleItem Item, BattleUnit Buddy) use, UserOptions? options = null, ISessionCommandScheduler? scheduler = null)
        {
            (Arena, Kit, Buddy) = use;
            Context = BattleScreenMods.Context(Arena.Campaign, wrap: target => new Listed(Port = target, Sent), strings: Strings, options: options, scheduler: scheduler);
            Assert.True(Context.Open());
            Step(Context);
            Battlescape = Assert.IsType<BattlescapeState>(Top);
            Click(Context, Battlescape.RightHand.Picture.X + 10, Battlescape.RightHand.Picture.Y + 10);
            Key(Context, unchecked((uint)Context.Layer.Keys["keyBattleActionItem1"]));
            Step(Context);
            Screen = Assert.IsType<MedikitState>(Top);
            Sent.Clear();
        }

        public Arena Arena { get; }
        public BattleItem Kit { get; }
        public BattleUnit Buddy { get; }
        public List<ICampaignCommand> Sent { get; } = [];
        /// <summary>The session, past what lists the commands.</summary>
        public ICampaignCommandTarget? Port { get; private set; }
        public BattleUiContext Context { get; }
        public BattlescapeState Battlescape { get; }
        public MedikitState Screen { get; }
        public object? Top => Context.Screens.Top;

        public string[] Left => [Screen.PainKillerText.Content, Screen.StimulantText.Content, Screen.HealText.Content];

        public UseMedikit Command(BattleMedikitAction action, int part = 1) => new(Arena.Soldier.Id, Kit.Id, action, part);

        public void Changed()
        {
            Arena.Battle.MarkChanged();
            Step(Context);
        }
    }

    private sealed class Listed(ICampaignCommandTarget target, List<ICampaignCommand> sent) : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command)
        {
            sent.Add(command);
            return target.Execute(command);
        }
    }

    private static (Arena Arena, BattleItem Item, BattleUnit Buddy) Hurt(string item = BattleItemUseTests.Kit)
    {
        var use = BattleItemUseTests.Use(item);
        (use.Buddy.FatalWounds[2], use.Buddy.FatalWounds[5], use.Buddy.StunLevel) = (1, 2, 90);
        return use;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachButtonAndItsKeyIsAUse(bool keys)
    {
        var play = new Playing(Hurt());
        Assert.Equal(["2", "2", "3"], play.Left);
        Use(191, 49, '1');
        Assert.Equal((play.Command(BattleMedikitAction.PainKiller), 90), (Assert.Single(play.Sent), play.Arena.Soldier.TimeUnits));
        Assert.Equal(["1", "2", "3"], play.Left);
        Use(191, 85, '2');
        Assert.Equal(play.Command(BattleMedikitAction.Stimulant), play.Sent[^1]);
        Assert.Equal(["1", "1", "3"], play.Left);
        Use(191, 121, '3');
        Assert.Equal(play.Command(BattleMedikitAction.Heal, 2), play.Sent[^1]);
        Assert.Equal(["1", "1", "2"], play.Left);
        Assert.Equal((3, 0), (play.Sent.Count, play.Buddy.FatalWounds[2]));
        // The next wounded part is chosen; another use leaves the choice.
        Assert.Equal((5, "Left leg", "2"), (play.Screen.Body.Part, play.Screen.PartText.Content, play.Screen.WoundText.Content));
        Click(play.Context, 100, 61);
        Use(191, 49, '1');
        Assert.Equal(0, play.Screen.Body.Part);
        // A part without a wound is healed too, and then the wounded one is chosen.
        Use(191, 121, '3');
        Assert.Equal((play.Command(BattleMedikitAction.Heal, 0), 5), (play.Sent[^1], play.Screen.Body.Part));
        Assert.Same(play.Screen, play.Top);

        void Use(int x, int y, uint key)
        {
            if (keys) Key(play.Context, key);
            else Click(play.Context, x, y);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n    isConsumable: true")]
    public void AnEmptyMedikitStaysOpenAndDoesNothing(string more)
    {
        var use = Hurt(BattleItemUseTests.Kit + more);
        (use.Item.HealQuantity, use.Item.StimulantQuantity, use.Item.PainKillerQuantity) = (0, 0, 1);
        var play = new Playing(use);
        foreach (var key in "32") Key(play.Context, key);
        Assert.Empty(play.Sent);
        Key(play.Context, '1');
        Assert.Equal(["0", "0", "0"], play.Left);
        Key(play.Context, '1');
        Assert.Single(play.Sent);
        Assert.Equal(more.Length == 0, play.Arena.Battle.ItemById(play.Kit.Id) is not null);
        play.Changed();
        Assert.Same(play.Screen, play.Top);
        Key(play.Context, unchecked((uint)play.Context.Layer.Keys["keyCancel"]));
        Step(play.Context);
        Assert.Equal((play.Battlescape, false), (play.Top, play.Battlescape.Warning.Visible));
    }

    [Fact]
    public void AQuantityBelowNoneNeverRunsOut()
    {
        var use = Hurt();
        use.Item.PainKillerQuantity = -1;
        var play = new Playing(use);
        Key(play.Context, '1');
        Assert.Equal((play.Screen, "-2"), (play.Top, play.Screen.PainKillerText.Content));
    }

    [Theory]
    [InlineData("end")]
    [InlineData("key")]
    [InlineData("right")]
    public void ItClosesWithoutAUse(string way)
    {
        var play = new Playing(Hurt());
        // Beside the buttons nothing closes it.
        Click(play.Context, 10, 10);
        Assert.Same(play.Screen, play.Top);
        if (way == "end") Click(play.Context, 225, 145);
        else if (way == "key") Key(play.Context, unchecked((uint)play.Context.Layer.Keys["keyCancel"]));
        else play.Context.Screens.HandleInput(ScreenHarness.LayerPress(play.Context.Layer, 10, 10) with { PointerButton = Right });
        Assert.Same(play.Battlescape, play.Top);
        Assert.Empty(play.Sent);
    }

    [Theory]
    [InlineData('1', BattleMedikitAction.PainKiller)]
    [InlineData('2', BattleMedikitAction.Stimulant)]
    [InlineData('3', BattleMedikitAction.Heal)]
    public void AUseThatWakesAUnitWithoutWoundsClosesIt(int key, BattleMedikitAction action)
    {
        var use = BattleItemUseTests.Use();
        use.Buddy.StunLevel = 5;
        var play = new Playing(use);
        // It would have woken as the screen opened.
        (play.Buddy.StunLevel, play.Buddy.Status) = (5, BattleUnitStatus.Unconscious);
        Key(play.Context, (uint)key);
        Assert.Equal(action, Assert.IsType<UseMedikit>(Assert.Single(play.Sent)).Action);
        Step(play.Context);
        Assert.Equal((play.Battlescape, false), (play.Top, play.Battlescape.Warning.Visible));
    }

    [Theory]
    [InlineData('1')]
    [InlineData('2')]
    [InlineData('3')]
    public void AUseThatCannotBePaidClosesItAndTheBattlescapeSaysWhy(int key)
    {
        var play = new Playing(Hurt());
        play.Arena.Soldier.TimeUnits = 5;
        Key(play.Context, (uint)key);
        Step(play.Context);
        Assert.Equal((play.Battlescape, "STR_NOT_ENOUGH_TIME_UNITS"), (play.Top, play.Battlescape.Warning.Content));
    }

    // BattleActionCost::haveTU: an action without a cost is none, and gives no message.
    [Fact]
    public void AUseWithoutACostClosesItAndTheBattlescapeSaysNothing()
    {
        var play = new Playing(Hurt(BattleItemUseTests.Kit.Replace("costUse: {time: 10}", "costUse: {time: 0}", StringComparison.Ordinal)));
        Key(play.Context, '1');
        Step(play.Context);
        Assert.Equal((play.Battlescape, false, 2), (play.Top, play.Battlescape.Warning.Visible, play.Kit.PainKillerQuantity));
    }

    [Fact]
    public void ItHasThePaletteOfTheBattlesDepth()
    {
        var use = Hurt();
        use.Arena.Battle.Depth = 2;
        Assert.Equal(ScreenHarness.PublicContent.GetPalette("PAL_BATTLESCAPE_2").Colors[15], new Playing(use).Screen.Palette[15]);
    }

    // A big unit's position is its north-west tile, two tiles from who stands to its east or south; a big user strikes from each of its tiles.
    [Theory]
    [InlineData(1, 2, -2, 0, 6)]
    [InlineData(1, 2, 0, -2, 0)]
    [InlineData(1, 2, 1, 0, 2)]
    [InlineData(2, 1, 2, 0, 2)]
    [InlineData(2, 1, 0, 2, 4)]
    [InlineData(2, 1, -1, 0, 6)]
    [InlineData(2, 2, 2, 0, 2)]
    [InlineData(2, 2, 0, 2, 4)]
    [InlineData(2, 2, -2, 0, 6)]
    public void WithABigUnitItStaysOpenWhenAnotherPlayerActs(int userSize, int targetSize, int x, int y, int direction)
    {
        var use = BattleItemUseTests.Use(BattleItemUseTests.Kit + "\n    medikitTargetImmune: true", big: targetSize == 2, lying: false);
        if (userSize == 2) BattleItemUseTests.MakeBig(use.Arena);
        var at = use.Arena.Soldier.Position!.Value;
        use.Arena.Stand(use.Arena.Alien, at.X + x, at.Y + y, 2);
        use.Arena.Stand(use.Arena.Soldier, at.X, at.Y, direction);
        use.Arena.See();
        use.Arena.Battle.Events.Drain();
        var play = new Playing(use);
        Assert.Equal((targetSize, use.Arena.Alien.Id), (use.Arena.Alien.ArmorSize, play.Screen.View.TargetUnitId));
        play.Kit.PainKillerQuantity = 1;
        play.Changed();
        Assert.Equal((play.Screen, "1"), (play.Top, play.Screen.PainKillerText.Content));
        // One tile farther the screen ends.
        use.Arena.Stand(use.Arena.Alien, at.X + x + Math.Sign(x), at.Y + y + Math.Sign(y), 2);
        play.Changed();
        Assert.Same(play.Battlescape, play.Top);
    }

    [Fact]
    public void AnotherPlayersActionIsShownAndClosesTheScreenOfAUserThatIsOut()
    {
        var play = new Playing(Hurt());
        // Used up before this player has heard of it: the press does nothing.
        play.Kit.PainKillerQuantity = 0;
        Key(play.Context, '1');
        Assert.Equal((play.Screen, "2"), (play.Top, play.Screen.PainKillerText.Content));
        play.Buddy.FatalWounds[2] = 4;
        play.Changed();
        Assert.Equal((play.Screen, "0", "4"), (play.Top, play.Screen.PainKillerText.Content, play.Screen.WoundText.Content));
        play.Arena.Soldier.Status = BattleUnitStatus.Unconscious;
        play.Changed();
        Assert.Same(play.Battlescape, play.Top);
    }

    [Fact]
    public void WhileTheHostRunsAnotherCommandTheScreenStaysAndSendsNothing()
    {
        var scheduler = new ManualSessionScheduler();
        var play = new Playing(Hurt(), scheduler: scheduler);
        // Another player's end of the turn.
        var run = Assert.IsAssignableFrom<ISessionPort>(play.Port).Submit(new EndTurn(play.Arena.Soldier.Id));
        Assert.True(play.Context.Queries.Busy);
        Key(play.Context, '1');
        Step(play.Context);
        Assert.Equal((play.Screen, 0), (play.Top, play.Sent.Count));
        Assert.True(scheduler.RunNext());
        Assert.True(run.TryTake(out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheMaximizeOptionShowsItInTheOriginalResolution(bool maximize)
    {
        var play = new Playing(Hurt(), UserOptions.Defaults.With("maximizeInfoScreens", maximize ? "true" : "false").With("battlescapeScale", "2"));
        Assert.Equal(maximize ? (0, 0, true) : (160, 100, false), (play.Screen.Background.X, play.Screen.Background.Y, play.Screen.IsScreen));
        // A part and a button where they are drawn.
        Click(play.Context, play.Screen.Body.X + 5, play.Screen.Body.Y + 1);
        Assert.Equal(0, play.Screen.Body.Part);
        Click(play.Context, play.Screen.EndButton.X + 5, play.Screen.EndButton.Y + 5);
        Assert.Same(play.Battlescape, play.Top);
        Assert.Equal((640, 400), (play.Context.Layer.BaseWidth, play.Context.Layer.BaseHeight));
    }

    // ---- the host's answer ----

    [Fact]
    public void TheHostAnswersForAnOpenMedikitOfAnOwnLiveUnit()
    {
        var (arena, kit, buddy) = Hurt();
        var query = arena.Campaign.GetQuery<IBattleViewQuery>()!;
        BattleMedikitView? Asked(BattleFaction side = BattleFaction.Player, int? unit = null, int? item = null) => query.QueryMedikit(new BattleViewer(side), unit ?? arena.Soldier.Id, item ?? kit.Id);
        Assert.Null(Asked());
        Assert.Null(arena.Battle.UseItemAction(BattleResearchGate.Everything, arena.Soldier.Id, kit.Id, default));
        var view = Asked()!;
        Assert.Equal((buddy.Id, "GUN", 3, 2, 2), (view.TargetUnitId, view.ItemType, view.HealUses, view.StimulantUses, view.PainKillerUses));
        Assert.Equal([0, 0, 1, 0, 0, 2], view.Wounds);
        Assert.Null(Asked(BattleFaction.Hostile));
        Assert.Null(Asked(unit: 9999));
        Assert.Null(Asked(item: 9999));
        Assert.Throws<ArgumentOutOfRangeException>(() => Asked((BattleFaction)9));
        kit.OwnerUnitId = arena.Alien.Id;
        Assert.Null(Asked());
        kit.OwnerUnitId = arena.Soldier.Id;
        arena.Soldier.Status = BattleUnitStatus.Unconscious;
        Assert.Null(Asked());
        arena.Soldier.Status = BattleUnitStatus.Standing;
        Assert.NotNull(Asked());
        arena.Soldier.SetDirection((arena.Soldier.Direction + 1) % 8);
        Assert.Null(Asked());
    }
}
