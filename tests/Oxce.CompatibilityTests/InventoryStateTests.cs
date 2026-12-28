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

/// <summary>
/// Phase 8 branch 4 S7b: the screen around the inventory's widget over a session and the rules (<c>src/Battlescape/InventoryState.cpp</c>). The way in from the briefing and the way out into the battle are
/// <see cref="BattleScreensTests"/>'s.
/// </summary>
public sealed partial class InventoryStateTests
{
    // The host's thumb buttons 4 and 5 are SDL 1.2's 6 and 7.
    private const byte Middle = 2, Right = 3, NextThumb = 4, PreviousThumb = 5;

    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_TIME_UNITS_SHORT"] = "TU {0}",
        ["STR_WEIGHT"] = "WEIGHT {0} OF {1}",
        ["RACE_TEST"] = "TESTER",
        ["STR_AMMO_ROUNDS_LEFT"] = "ROUNDS {0}",
        ["STR_MEDI_KIT_QUANTITIES_LEFT"] = "KIT {0} {1} {2}",
        ["STR_DAMAGE_UC_"] = "DAMAGE {0}",
        ["STR_SLOT"] = "SLOT {0} OF {1}",
        ["STR_ACCURACY_SHORT"] = "ACC {0}",
        ["STR_REACTIONS_SHORT"] = "REA {0}",
        ["STR_PSIONIC_SKILL_SHORT"] = "SKILL {0}",
        ["STR_PSIONIC_STRENGTH_SHORT"] = "STRENGTH {0}",
        ["STR_FIRING_SHORT"] = "FIR {0}",
        ["STR_THROWING_SHORT"] = "THR {0}",
        ["STR_MELEE_SHORT"] = "MEL {0}",
        ["STR_PSI_SHORT"] = "PSI {0}/{1}",
        ["STR_EMPTY_SLOT_N"] = "EMPTY {0}",
        ["STR_UNNAMED_SLOT_N"] = "UNNAMED {0}",
        ["STR_TEST_ARMOR"] = "VEST",
    };

    private sealed class Playing
    {
        public Playing(bool inBattle, UserOptions? options = null, int mates = 0, Func<ICampaignCommand, CampaignCommandResult?>? answer = null, Action<Arena>? change = null, Func<string, string>? more = null,
            string gun = "", string clip = "", string grenade = "", string global = "", string soldier = "", string changes = "", Func<CampaignSnapshot, CampaignSnapshot>? adjust = null,
            ManualSessionScheduler? scheduler = null)
        {
            _scheduler = scheduler;
            Arena = Duel(gun, clip, grenade, global, soldierExtra: soldier, adjust: adjust, more: rules => (more ?? (static same => same))(BattleInventoryTests.WithCosts(rules)));
            Mates = [.. Enumerable.Range(0, mates).Select(index =>
            {
                var mate = BattleAbortTests.Xcom(Arena, 50 + index, 12, 12 + index);
                mate.ArmorId = Arena.Soldier.ArmorId;
                mate.BindRules(Arena.Rules);
                mate.Controller = Arena.Soldier.Controller;
                return mate;
            })];
            Arena.Battle.SelectedUnitId = Arena.Soldier.Id;
            if (!inBattle) Arena.Battle.Phase = BattlePhase.Inventory;
            change?.Invoke(Arena);
            Arena.Battle.MarkChanged();
            Context = BattleScreenMods.Context(Arena.Campaign, inner =>
            {
                _port = inner as ISessionPort;
                return new Target(inner, answer, Sent);
            }, Strings, () => _now, options, changes, scheduler);
            Assert.True(Context.Open());
            Cycle();
            if (inBattle) Key("keyBattleInventory");
            Cycle();
            Screen = Assert.IsType<InventoryState>(Top);
        }

        private readonly ManualSessionScheduler? _scheduler;
        private ISessionPort? _port;
        private long _now;

        /// <summary>Has the host at work on another player's command until the returned action ends it.</summary>
        public Action Occupy() => BattleTestSupport.Occupy(Assert.IsAssignableFrom<ISessionPort>(_port), _scheduler!);

        public Arena Arena { get; }
        public BattleUnit[] Mates { get; }
        public BattleUiContext Context { get; }
        public InventoryState Screen { get; }
        public List<ICampaignCommand> Sent { get; } = [];
        public object? Top => Context.Screens.Top;
        public string Warning => Screen.Items.Warning;
        public int Shown => Screen.Items.View!.UnitId;

        public void Cycle() => Step(Context);

        public void Key(string option)
        {
            var code = Context.Layer.Keys[option];
            Assert.NotEqual(0, code);
            Key(unchecked((uint)code));
        }

        public void Key(uint key, InputKeyModifiers keys = InputKeyModifiers.None)
        {
            var press = BattleTestSupport.Key(key, keys);
            Context.Screens.HandleInput(press);
            Context.Screens.HandleInput(press with { Kind = GameInputEventKind.KeyReleased });
        }

        /// <summary>
        /// Moves the pointer there, and a little at that place: as in the reference the inventory hears of a motion before the button that it leaves, whose explanation goes only then and takes the item's name along.
        /// </summary>
        public void Move(int x, int y)
        {
            var at = ScreenHarness.LayerPress(Context.Layer, x, y);
            for (var motion = 0; motion < 2; motion++) Context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, at.X, at.Y, 1, 1, 0));
        }

        public void Move(Surface surface) => Move(surface.X + surface.Width / 2, surface.Y + surface.Height / 2);

        public void Click(Surface surface, byte button = 1, InputKeyModifiers keys = InputKeyModifiers.None) => Click(surface.X + surface.Width / 2, surface.Y + surface.Height / 2, button, keys);

        public void Click(int x, int y, byte button = 1, InputKeyModifiers keys = InputKeyModifiers.None)
        {
            var press = ScreenHarness.LayerPress(Context.Layer, x, y) with { PointerButton = button };
            Context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, press.X, press.Y, 1, 1, 0));
            Context.Layer.Modifiers = keys;
            Context.Screens.HandleInput(press);
            Context.Screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButtons = 0 });
            Context.Layer.Modifiers = InputKeyModifiers.None;
        }

        /// <summary>The window that has opened over the inventory, grown to its size.</summary>
        public T Opened<T>()
            where T : ScreenState
        {
            Cycle();
            var window = Assert.IsAssignableFrom<T>(Top);
            for (var step = 0; step < 30; step++)
            {
                _now += 20;
                Cycle();
            }
            Assert.DoesNotContain(window.Surfaces, static surface => surface.Hidden);
            return window;
        }

        /// <summary>Takes the gun from the right hand to the pointer.</summary>
        public void Hold()
        {
            Click(30, 60);
            Assert.NotNull(Screen.Items.HeldItem);
        }

        /// <summary>The colour of the surface's own picture at a place of it.</summary>
        public static byte At(Surface surface, int x, int y) => surface.Buffer!.GetPixel(x, y);
    }

    private sealed class Target(ICampaignCommandTarget inner, Func<ICampaignCommand, CampaignCommandResult?>? answer, List<ICampaignCommand> sent) : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command)
        {
            sent.Add(command);
            return answer?.Invoke(command) ?? inner.Execute(command);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheScreenShowsTheUnitWithItsRankItsPaperdollAndTheButtonsOfItsKind(bool inBattle)
    {
        var play = new Playing(inBattle, UserOptions.Defaults.With("oxceLinks", "true"));
        var screen = play.Screen;
        var info = play.Context.Queries.QueryUnitInfo(play.Arena.Soldier.Id)!;
        Assert.Equal((info.Name, info.Name, false, true), (screen.UnitName.Content, screen.NameEdit.Content, screen.UnitName.Visible, screen.NameEdit.Visible));
        Assert.Equal(($"TU {play.Arena.Soldier.TimeUnits}", inBattle), (screen.TimeUnits.Content, screen.TimeUnits.Visible));
        Assert.Equal((BattlePanelFixture.Backdrop, BattlePanelFixture.Paperdoll), (Playing.At(screen.Background, 160, 100), Playing.At(screen.Soldier, 0, 0)));
        // SMOKE.PCK's frame by the soldier's type and the rank, whose colour is its number after the set's first.
        Assert.Equal(120 + play.Context.Content!.Look.Soldier(info.Soldier!.SoldierType).RankSprite + info.Soldier.Rank, Playing.At(screen.RankButton, 5, 5));
        Assert.Equal(BattlePanelFixture.LinksButton, Playing.At(screen.LinksButton, 5, 5));
        if (!inBattle) Assert.Equal((BattlePanelFixture.CopyButton, BattlePanelFixture.PasteButton), (Playing.At(screen.CreateTemplateButton, 5, 5), Playing.At(screen.ApplyTemplateButton, 5, 5)));
        Assert.Equal((!inBattle, !inBattle, true), (screen.CreateTemplateButton.Visible, screen.ApplyTemplateButton.Visible, screen.LinksButton.Visible));
        // TFTDMode lifts the links by one.
        Assert.Equal(screen.OkButton.Y - 1, screen.LinksButton.Y);
        Assert.Equal(screen.UnitName.Y + 18, screen.TimeUnits.Y);
        Assert.False(screen.Weight.Visible);
        Assert.False(new Playing(inBattle).Screen.LinksButton.Visible);
        Assert.Equal(screen.OkButton.Y, new Playing(inBattle, changes: "interfaces:\n  - type: inventory\n    elements:\n      - {id: buttonLinks, TFTDMode: false}\n").Screen.LinksButton.Y);
    }

    /// <summary>ADR 0049's structural test: the constructor's surfaces, in their order from the lowest and at their places.</summary>
    [Fact]
    public void TheSurfacesLieOverEachOtherAsInTheReference()
    {
        var screen = new Playing(inBattle: false, UserOptions.Defaults.With("showMoreStatsInInventoryView", "false")).Screen;
        Assert.Equal(
        [
            "Surface 0,0 320x200", "BattlescapeButton 60,65 40x70", "Surface 0,0 320x200", "TextEdit 244,140 40x9", "Text 28,6 210x17", "TextEdit 28,6 210x17", "Text 245,24 40x9", "Text 245,24 70x9",
            "Text 245,32 70x9", "Text 245,40 70x9", "Text 245,48 70x9", "Text 245,56 70x9", "Text 128,140 160x9", "Text 254,64 66x24", "BattlescapeButton 237,1 35x22", "BattlescapeButton 273,1 23x22",
            "BattlescapeButton 297,1 23x22", "BattlescapeButton 288,32 32x25", "BattlescapeButton 289,137 32x15", "BattlescapeButton 0,0 26x23", "BattlescapeButton 288,90 32x22", "BattlescapeButton 288,113 32x22",
            "BattlescapeButton 213,0 23x22", "Surface 272,88 32x48", "Inventory 0,0 320x200", "Text 65,95 70x9",
        ], screen.Surfaces.Select(static surface => FormattableString.Invariant($"{surface.GetType().Name} {surface.X},{surface.Y} {surface.Width}x{surface.Height}")));
        Assert.All((Text[])[screen.Place, screen.UnitName, screen.TimeUnits, screen.Weight, .. screen.StatLines, screen.ItemText, screen.AmmoText, screen.NameEdit.Label, screen.QuickSearch.Label],
            static text => Assert.Equal((BattlePanelFixture.SlotText, true), (text.Color, text.HighContrast)));
        Assert.Equal(TextHorizontalAlign.Center, screen.AmmoText.Align);
    }

    [Fact]
    public void AUnitThatIsNoSoldierHasItsArmorsPictureAndNoRank()
    {
        var play = new Playing(inBattle: true, mates: 1);
        play.Click(play.Screen.NextButton);
        Assert.Equal(play.Mates[0].Id, play.Shown);
        Assert.Null(play.Context.Queries.QueryUnitInfo(play.Shown)!.Soldier);
        Assert.Equal((BattlePanelFixture.Paperdoll, 0), (Playing.At(play.Screen.Soldier, 0, 0), Playing.At(play.Screen.RankButton, 5, 5)));
    }

    /// <summary>BattleUnit::getName: the language's, for a unit that no player has named.</summary>
    [Fact]
    public void AUnitThatIsNoSoldierIsNamedByTheLanguage()
    {
        var play = new Playing(inBattle: true, mates: 1, more: static rules => Replaced(rules, "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n", "  - type: ALIEN\n    race: RACE_TEST\n    armor: SMALL_VEHICLE_ARMOR\n"));
        play.Click(play.Screen.NextButton);
        Assert.Equal("RACE_TEST", play.Context.Queries.QueryUnitInfo(play.Shown)!.NameId);
        Assert.Equal("TESTER", play.Screen.UnitName.Content);
    }

    [Fact]
    public void AnArmorWithoutAPictureShowsNoneNorTheLastUnits()
    {
        var play = new Playing(inBattle: true, mates: 1, more: static rules => Replaced(rules, "  - type: SMALL_VEHICLE_ARMOR\n",
            $"  - type: {BattleScreenMods.Unpictured}\n    movementType: 1\n    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [0]\n  - type: SMALL_VEHICLE_ARMOR\n"), change: static arena =>
        {
            var mate = arena.Battle.Units.Single(static unit => unit.Id == 50);
            mate.ArmorId = BattleScreenMods.Unpictured;
            mate.BindRules(arena.Rules);
        });
        Assert.Equal(BattlePanelFixture.Paperdoll, Playing.At(play.Screen.Soldier, 0, 0));
        play.Click(play.Screen.NextButton);
        Assert.Equal((play.Mates[0].Id, 0), (play.Shown, Playing.At(play.Screen.Soldier, 0, 0)));
        play.Click(play.Screen.PreviousButton);
        Assert.Equal(BattlePanelFixture.Paperdoll, Playing.At(play.Screen.Soldier, 0, 0));
    }

    /// <summary>selectNextPlayerUnit and selectPreviousPlayerUnit of the battlescape below, which follow the unit but with Shift.</summary>
    [Fact]
    public void TheBattlescapesCameraFollowsTheUnitThatIsShown()
    {
        var play = new Playing(inBattle: true, mates: 2);
        var map = play.Context.Layer.Screens!.States.OfType<BattlescapeState>().Single();
        Assert.Equal(play.Arena.Soldier.Position, map.Map.Camera.CenterPosition);
        play.Click(play.Screen.NextButton);
        Assert.Equal(play.Mates[0].Position, map.Map.Camera.CenterPosition);
        play.Click(play.Screen.NextButton, keys: InputKeyModifiers.Shift);
        Assert.Equal((play.Mates[1].Id, play.Mates[0].Position), (play.Shown, map.Map.Camera.CenterPosition));
        play.Click(play.Screen.PreviousButton);
        play.Click(play.Screen.PreviousButton);
        Assert.Equal(play.Arena.Soldier.Position, map.Map.Camera.CenterPosition);
        play.Click(play.Screen.PreviousButton);
        play.Key("keyCancel");
        play.Cycle();
        Assert.Same(map, play.Top);
        Assert.Equal((play.Mates[1].Id, play.Mates[1].Position), (map.Map.Model.Screen.SelectedUnitId, map.Map.Camera.CenterPosition));
    }

    /// <summary>InventoryState::init's selectNextPlayerUnit, when the unit shown has lost its inventory.</summary>
    [Fact]
    public void TheCameraFollowsAlsoToTheFirstUnitWithAnInventory()
    {
        var play = new Playing(inBattle: true, mates: 1);
        var map = play.Context.Layer.Screens!.States.OfType<BattlescapeState>().Single();
        play.Arena.Soldier.ArmorId = "SMALL_VEHICLE_ARMOR";
        play.Arena.Soldier.BindRules(play.Arena.Rules);
        play.Arena.Battle.MarkChanged();
        play.Screen.Init();
        Assert.Equal((play.Mates[0].Id, play.Mates[0].Position), (play.Shown, map.Map.Camera.CenterPosition));
    }

    [Fact]
    public void ARefusedWalkShowsItsCode()
    {
        var play = new Playing(inBattle: true, mates: 1, answer: static command => command is SelectNextUnit ? new CampaignCommandResult([CampaignActionBlocked.From(new CampaignReason("battle.test-refusal", "No."))]) : null);
        play.Click(play.Screen.NextButton);
        Assert.Equal((play.Arena.Soldier.Id, "battle.test-refusal"), (play.Shown, play.Warning));
    }

    [Fact]
    public void TheClicksAreHeard()
    {
        var play = new Playing(inBattle: true);
        var heard = 0;
        play.Context.PlaySound = _ => heard++;
        play.Hold();
        Assert.Equal(0, heard);
        // To the ground.
        play.Click(100, 170);
        Assert.Null(play.Screen.Items.HeldItem);
        Assert.Equal(1, heard);
    }

    /// <summary>SavedBattleGame's step, which is one for the map and the inventory over it.</summary>
    [Fact]
    public void TheMapsAnimationGoesOnInTheInventory()
    {
        var play = new Playing(inBattle: true);
        var map = play.Context.Layer.Screens!.States.OfType<BattlescapeState>().Single().Map.Model;
        var before = map.Screen.AnimationFrame;
        for (var step = 0; step < 40; step++) play.Cycle();
        Assert.NotEqual(before, map.Screen.AnimationFrame);
        Assert.Equal(map.Screen.AnimationFrame, play.Screen.Items.AnimationFrame);
    }

    [Fact]
    public void ARefusedFinishKeepsTheInventorysBaseResolution()
    {
        var play = new Playing(inBattle: false, UserOptions.Defaults.With("battlescapeScale", "2").With("maximizeInfoScreens", "true"),
            answer: static command => command is FinishBattle ? new CampaignCommandResult([CampaignActionBlocked.From(new CampaignReason("battle.test-refusal", "No."))]) : null);
        var layer = play.Context.Layer;
        Assert.Equal(320, layer.BaseWidth);
        foreach (var unit in play.Arena.Battle.Units.Where(static unit => unit.Faction == BattleFaction.Player)) unit.Status = BattleUnitStatus.Dead;
        play.Key("keyCancel");
        Assert.Equal((play.Screen, "battle.test-refusal", 320), (play.Top, play.Warning, layer.BaseWidth));
        Assert.NotEqual(320, layer.Display!.BattlescapeBase.Width);
    }

    [Fact]
    public void WithoutTheMaximizeOptionTheInventoryBeforeTheBattleHasTheBattlescapesBaseResolution() =>
        Assert.Equal(640, new Playing(inBattle: false, UserOptions.Defaults.With("battlescapeScale", "2")).Context.Layer.BaseWidth);

    [Fact]
    public void AnotherPlayersFirstTurnGivesTheBattlescapesBaseResolutionBack()
    {
        var play = new Playing(inBattle: false, UserOptions.Defaults.With("battlescapeScale", "2").With("maximizeInfoScreens", "true"));
        play.Hold();
        play.Arena.Campaign.Execute(new StartFirstTurn());
        play.Cycle();
        Assert.IsType<BattlescapeState>(play.Top);
        Assert.Equal((640, 0), (play.Context.Layer.BaseWidth, play.Sent.OfType<StartFirstTurn>().Count()));
    }

    [Fact]
    public void TheNamesAreBigAndTheLinksFollowTheOption()
    {
        var play = new Playing(inBattle: true, UserOptions.Defaults.With("oxceLinks", "true"));
        Assert.Same(play.Context.Layer.Content.GetFont("FONT_BIG"), play.Screen.UnitName.Font);
        Assert.Same(play.Context.Layer.Content.GetFont("FONT_BIG"), play.Screen.NameEdit.Label.Font);
        play.Context.Layer.Ui.ExtendedLinks = false;
        play.Screen.Init();
        Assert.False(play.Screen.LinksButton.Visible);
    }

    [Fact]
    public void TheWeightIsWithoutTheHeldItemAndOfAnotherColourOverTheStrength()
    {
        var play = new Playing(inBattle: true, UserOptions.Defaults.With("showMoreStatsInInventoryView", "true"));
        var (screen, view) = (play.Screen, play.Screen.Items.View!);
        Assert.True(screen.Weight.Visible);
        Assert.Equal(screen.Weight.Y + 8, screen.TimeUnits.Y);
        Assert.Equal(($"WEIGHT {view.CarriedWeight()} OF {view.Strength}", BattlePanelFixture.WeightNumber), (screen.Weight.Content, screen.Weight.SecondaryColor));
        play.Hold();
        var without = view.CarriedWeight(screen.Items.HeldItem!.ItemId);
        Assert.NotEqual(view.CarriedWeight(), without);
        Assert.Equal($"WEIGHT {without} OF {view.Strength}", screen.Weight.Content);
        play.Click(30, 60, Right);
        // As much as the strength is not too much.
        play.Arena.Soldier.Stats = play.Arena.Soldier.Stats with { Strength = (short)view.CarriedWeight() };
        play.Arena.Battle.MarkChanged();
        play.Cycle();
        Assert.Equal(BattlePanelFixture.WeightNumber, screen.Weight.SecondaryColor);
        play.Arena.Soldier.Stats = play.Arena.Soldier.Stats with { Strength = (short)(view.CarriedWeight() - 1) };
        play.Arena.Battle.MarkChanged();
        play.Cycle();
        Assert.Equal(BattlePanelFixture.OverweightNumber, screen.Weight.SecondaryColor);
    }

    [Fact]
    public void TheButtonsAndKeysWalkTheUnitsAndTheCloseIsOfTheUnitThatOpened()
    {
        var play = new Playing(inBattle: true, UserOptions.Defaults.With("oxceThumbButtons", "true").With("keyBattlePrevUnit", "122"), mates: 2);
        var (first, second, third) = (play.Arena.Soldier.Id, play.Mates[0].Id, play.Mates[1].Id);
        Assert.Equal(new OpenInventory(first), Assert.Single(play.Sent.OfType<OpenInventory>()));
        play.Click(play.Screen.NextButton);
        Assert.Equal((second, play.Context.Queries.QueryUnitInfo(second)!.Name), (play.Shown, play.Screen.UnitName.Content));
        play.Key("keyBattleNextUnit");
        Assert.Equal(third, play.Shown);
        play.Click(play.Screen.PreviousButton);
        Assert.Equal(second, play.Shown);
        play.Key("keyBattlePrevUnit");
        Assert.Equal(first, play.Shown);
        play.Click(160, 20, NextThumb);
        Assert.Equal(second, play.Shown);
        play.Click(160, 20, PreviousThumb);
        Assert.Equal(first, play.Shown);
        play.Click(160, 20, PreviousThumb);
        Assert.Equal(third, play.Shown);
        // What another unit has in its hand holds the walk and the close.
        play.Click(play.Screen.NextButton);
        play.Hold();
        play.Click(play.Screen.NextButton);
        play.Click(play.Screen.OkButton);
        play.Key("keyCancel");
        Assert.Equal((first, play.Screen), (play.Shown, play.Top));
        play.Click(30, 60, Right);
        play.Click(play.Screen.NextButton);
        play.Key("keyBattleInventory");
        Assert.IsType<BattlescapeState>(play.Top);
        Assert.Equal(new CloseInventory(first), Assert.Single(play.Sent.OfType<CloseInventory>()));
        Assert.All(play.Arena.Battle.Units, unit => Assert.Equal("battle.inventory-not-open", Refusal(play.Arena.Campaign, new CloseInventory(unit.Id))));
    }

    [Fact]
    public void WithoutTheOptionTheThumbButtonsDoNothing()
    {
        var play = new Playing(inBattle: true, UserOptions.Defaults.With("oxceThumbButtons", "false"), mates: 1);
        play.Click(160, 20, NextThumb);
        Assert.Equal(play.Arena.Soldier.Id, play.Shown);
    }

    [Fact]
    public void ARightClickWithNothingHeldClosesABattlesInventoryButNotTheOneBeforeIt()
    {
        var play = new Playing(inBattle: true);
        play.Click(160, 20, Right);
        Assert.IsType<BattlescapeState>(play.Top);
        play = new Playing(inBattle: false);
        play.Click(160, 20, Right);
        Assert.Same(play.Screen, play.Top);
    }

    [Fact]
    public void TheGroundsButtonAndKeysTurnItsPagesBothWaysAlsoWithAnItemHeld()
    {
        // More grenades than a page has cells, none of which stack.
        var play = new Playing(inBattle: true, change: static arena =>
        {
            for (var index = 0; index < 70; index++) arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { Tile = arena.Soldier.Position, Slot = "STR_GROUND", FuseTimer = index });
        });
        var ground = play.Screen.Items.Ground;
        Assert.Equal(0, ground.Offset);
        play.Click(play.Screen.GroundButton);
        var second = ground.Offset;
        Assert.NotEqual(0, second);
        play.Click(play.Screen.GroundButton, keys: InputKeyModifiers.Shift);
        Assert.Equal(0, ground.Offset);
        play.Hold();
        play.Key("keyBattleRight");
        Assert.Equal(second, ground.Offset);
        play.Key("keyBattleLeft");
        Assert.Equal(0, ground.Offset);
    }

    /// <summary>Before the battle: in it the inventory below gets the click too and closes, as anywhere on the screen.</summary>
    [Fact]
    public void TheRightClickOnTheGroundsButtonTurnsBack()
    {
        var play = new Playing(inBattle: false, change: static arena =>
        {
            for (var index = 0; index < 70; index++) arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { Tile = arena.Soldier.Position, Slot = "STR_GROUND", FuseTimer = index });
        });
        play.Click(play.Screen.GroundButton);
        Assert.NotEqual(0, play.Screen.Items.Ground.Offset);
        play.Click(play.Screen.GroundButton, Right);
        Assert.Equal((0, play.Screen), (play.Screen.Items.Ground.Offset, play.Top));
    }

    [Fact]
    public void AnotherUnitsGroundBeginsAtTheFirstPageInABattleOrForASummonedUnit()
    {
        foreach (var (inBattle, summoned, kept) in new[] { (true, false, false), (false, false, true), (false, true, false) })
        {
            var play = new Playing(inBattle, mates: 1, change: arena =>
            {
                var mate = arena.Battle.Units.Single(static unit => unit.Id == 50);
                mate.SummonedPlayerUnit = summoned;
                foreach (var unit in new[] { arena.Soldier, mate })
                    for (var index = 0; index < 70; index++) arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { Tile = unit.Position, Slot = "STR_GROUND", FuseTimer = index });
            });
            play.Click(play.Screen.GroundButton);
            Assert.NotEqual(0, play.Screen.Items.Ground.Offset);
            play.Click(play.Screen.NextButton);
            Assert.Equal((play.Mates[0].Id, summoned), (play.Shown, play.Screen.Items.View!.Summoned));
            Assert.Equal(kept, play.Screen.Items.Ground.Offset != 0);
        }
    }

    [Fact]
    public void TheUnloadButtonEmptiesTheHeldWeaponAndTheTimeUnitsFollow()
    {
        var play = new Playing(inBattle: true, change: static arena => (arena.Soldier.Stats, arena.Soldier.TimeUnits) = (arena.Soldier.Stats with { TimeUnits = 90 }, 90));
        // The other hand holds a grenade, which is to be free for the clip.
        foreach (var item in play.Arena.Battle.InventoryOf(play.Arena.Soldier).Where(static item => item.Slot == "STR_LEFT_HAND").ToArray()) play.Arena.Battle.RemoveItem(item);
        play.Arena.Battle.MarkChanged();
        play.Cycle();
        play.Hold();
        play.Click(play.Screen.UnloadButton);
        Assert.Equal("", play.Warning);
        Assert.Equal(InventoryFeature.UnloadAmmo, Assert.Single(play.Sent.OfType<UseInventoryFeature>()).Feature);
        Assert.NotEqual(90, play.Arena.Soldier.TimeUnits);
        Assert.Equal($"TU {play.Arena.Soldier.TimeUnits}", play.Screen.TimeUnits.Content);
    }

    /// <summary>The widget has played the sound and shown the message.</summary>
    [Fact]
    public void WhatWasUnprimedInTheInventoryIsNotToldAgainOnTheBattlescape()
    {
        var play = new Playing(inBattle: true);
        var heard = 0;
        play.Context.PlaySound = _ => heard++;
        var grenade = play.Arena.Battle.InventoryOf(play.Arena.Soldier).Single(static item => item.ItemType == "GRENADE");
        grenade.FuseTimer = 0;
        Assert.Single(play.Context.Commands.Execute(new UseInventoryFeature(play.Arena.Soldier.Id, grenade.Id, InventoryFeature.UnloadAmmo)).Events.OfType<ItemUnprimed>());
        play.Key("keyCancel");
        var map = Assert.IsType<BattlescapeState>(play.Top);
        Run(play.Context);
        Assert.Equal((0, false), (heard, map.Warning.Visible));
    }

    [Fact]
    public void AnotherPlayersActionIsShownAndAUnitThatIsOutClosesABattlesInventory()
    {
        var play = new Playing(inBattle: true, mates: 1);
        play.Arena.Campaign.Execute(new ClearTimeUnits(play.Arena.Soldier.Id));
        play.Cycle();
        Assert.Equal("TU 0", play.Screen.TimeUnits.Content);
        play.Arena.Soldier.Status = BattleUnitStatus.Unconscious;
        play.Arena.Battle.MarkChanged();
        play.Cycle();
        Assert.IsType<BattlescapeState>(play.Top);
    }

    /// <summary>While the host runs another player's command every query answers null and every command is refused (the branch audit's C-M1).</summary>
    [Fact]
    public void WhileTheHostRunsAnotherCommandAClickLeavesTheInventoryAndTheHeldItemAsTheyAre()
    {
        var play = new Playing(inBattle: true, scheduler: new());
        play.Hold();
        var (view, held) = (play.Screen.Items.View, play.Screen.Items.HeldItem);
        var end = play.Occupy();
        play.Click(play.Screen.UnloadButton);
        Assert.Equal(SessionReasons.CommandRunning, play.Warning);
        Assert.Equal((view, held), (play.Screen.Items.View, play.Screen.Items.HeldItem));
        play.Cycle();
        // What the command changed is shown afterwards, and the inventory goes on.
        play.Arena.Soldier.TimeUnits = 7;
        play.Arena.Battle.MarkChanged();
        end();
        play.Cycle();
        Assert.Equal((play.Screen, "TU 7", held?.ItemId), (play.Top, play.Screen.TimeUnits.Content, play.Screen.Items.HeldItem?.ItemId));
    }

    [Fact]
    public void WhileTheHostRunsAnotherCommandTheReturnFromAPageWaitsForItsEnd()
    {
        var play = new Playing(inBattle: true, mates: 1, scheduler: new());
        play.Click(play.Screen.RankButton);
        var page = Assert.IsType<UnitInfoState>(play.Top);
        var end = play.Occupy();
        play.Click(page.Exit, Right);
        play.Cycle();
        play.Cycle();
        Assert.Equal((play.Screen, play.Arena.Soldier.Id), (play.Top, play.Shown));
        play.Arena.Soldier.TimeUnits = 7;
        play.Arena.Battle.MarkChanged();
        end();
        play.Cycle();
        Assert.Equal((play.Screen, "TU 7"), (play.Top, play.Screen.TimeUnits.Content));
        // When the unit is out by then the host has closed the inventory, and the screen goes too, as without a window.
        play.Click(play.Screen.RankButton);
        end = play.Occupy();
        play.Click(Assert.IsType<UnitInfoState>(play.Top).Exit, Right);
        play.Cycle();
        play.Arena.Soldier.Status = BattleUnitStatus.Unconscious;
        play.Arena.Battle.MarkChanged();
        end();
        play.Cycle();
        Assert.IsType<BattlescapeState>(play.Top);
    }

    /// <summary>The host would not hear of the close, and what was dropped would neither fall nor shine.</summary>
    [Fact]
    public void WhileTheHostRunsAnotherCommandTheOkIsRefusedAndTheHostHearsOfTheCloseAfterwards()
    {
        var play = new Playing(inBattle: true, scheduler: new());
        var end = play.Occupy();
        play.Click(play.Screen.OkButton);
        Assert.Equal((play.Screen, SessionReasons.CommandRunning), (play.Top, play.Warning));
        end();
        play.Cycle();
        play.Click(play.Screen.OkButton);
        Assert.IsType<BattlescapeState>(play.Top);
        Assert.Equal("battle.inventory-not-open", Refusal(play.Arena.Campaign, new CloseInventory(play.Arena.Soldier.Id)));
    }

    [Fact]
    public void BeforeTheBattleTheScreenGoesOnToTheFirstUnitWithAnInventory()
    {
        var play = new Playing(inBattle: false, mates: 1, change: static arena =>
        {
            arena.Soldier.ArmorId = "SMALL_VEHICLE_ARMOR";
            arena.Soldier.BindRules(arena.Rules);
        });
        Assert.Equal(play.Mates[0].Id, play.Shown);
    }

    [Fact]
    public void AnOpeningThatTheHostRefusesShowsItsCode()
    {
        var play = new Playing(inBattle: true, answer: static command => command is OpenInventory ? new CampaignCommandResult([CampaignActionBlocked.From(new CampaignReason("battle.test-refusal", "No."))]) : null);
        Assert.Equal("battle.test-refusal", play.Warning);
    }

    [Fact]
    public void WhatThePortDoesNotHaveYetIsRefusedByNameAndWithAnItemHeldOnlyItsArticleIs()
    {
        var options = UserOptions.Defaults.With("oxceLinks", "true");
        // Keys of their own for all, from F1: some have none.
        const int F1 = 282;
        (string Option, string Code, bool Before, bool During)[] keys =
        [
            ("keyGeoUfopedia", BattleViewModel.UfopaediaCode, true, true), ("keyInventoryDiaryLight", InventoryState.DiaryCode, true, true),
        ];
        for (var index = 0; index < keys.Length; index++) options = options.With(keys[index].Option, $"{F1 + index}");
        foreach (var inBattle in new[] { false, true })
        {
            var play = new Playing(inBattle, options);
            var screen = play.Screen;
            foreach (var (option, code, before, during) in keys) Check(() => play.Key(option), code, inBattle ? during : before, option);
            play.Hold();
            play.Click(screen.LinksButton);
            Assert.Equal((BattleViewModel.UfopaediaCode, play.Screen), (play.Warning, play.Top));
            play.Click(30, 60, Right);
            Check(() => play.Click(screen.ArmorButton, Middle), BattleViewModel.UfopaediaCode, true, "paperdoll");

            void Check(Action act, string code, bool refused, string what)
            {
                screen.Items.ShowWarning("none");
                act();
                Assert.Equal((what, refused ? code : "none"), (what, play.Warning));
                play.Hold();
                screen.Items.ShowWarning("none");
                act();
                Assert.Equal((what, "none", play.Screen), (what, play.Warning, play.Top));
                Assert.NotNull(screen.Items.HeldItem);
                play.Click(30, 60, Right);
                Assert.Null(screen.Items.HeldItem);
            }
        }
    }

    [Fact]
    public void WithoutTheNamesEditItsPressDoesNothing()
    {
        var play = new Playing(inBattle: false, UserOptions.Defaults.With("oxceLinksDisableTextEdit", "true"));
        play.Click(play.Screen.UnitName.X + 5, play.Screen.UnitName.Y + 5);
        Assert.Equal((true, false, false), (play.Screen.UnitName.Visible, play.Screen.NameEdit.Visible, play.Screen.NameEdit.IsFocused));
    }

    [Fact]
    public void TheEnvironmentsPalettesAreTheInventorysBeforeTheBattleToo()
    {
        var play = new Playing(inBattle: false, change: static arena => arena.Battle.EnviroEffectsId = "STR_FOG");
        var palettes = play.Context.Layer.Content.Palettes;
        Assert.NotEqual(palettes["PAL_BATTLESCAPE"].Colors[20], play.Screen.Palette[20]);
        Assert.Equal(palettes["PAL_GEOSCAPE"].Colors[20], play.Screen.Palette[20]);
    }
}
