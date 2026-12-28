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

namespace Oxce.CompatibilityTests;

/// <summary>Phase 8 branch 4 S10: a unit's page of statistics (<c>src/Battlescape/UnitInfoState.cpp</c>) and the host's answer that it shows.</summary>
public sealed class UnitInfoStateTests
{
    // The host's thumb buttons 4 and 5 are SDL 1.2's 6 and 7.
    private const byte Right = 3, NextThumb = 4, PreviousThumb = 5;

    private static readonly Dictionary<string, string> Strings = new() { ["STR_TIME_UNITS"] = "TIME", ["STR_SERGEANT"] = "Sergeant", ["RACE_TEST"] = "TESTER" };

    private static readonly BattleUnitStatsView Page = new(1, new("Anna Bohr", ""), "STR_SERGEANT", 40, 60, 50, 70, 30, 40, 5, 90, 12, 20, 3, 60, 71, 33, 44, 55, 66, 7, 80,
        [11, 12, 13, 14, 15], [21, 22, 23, 24, 25])
    { ShowsPsiSkill = true, ShowsPsiStrength = true };

    // ---- the screen by itself ----

    private static BattleUiContext Battle() => BattleScreenMods.Context(Duel().Campaign, strings: Strings);

    private static UnitInfoState Shown(BattleUnitStatsView page, bool probe = true)
    {
        var battle = Battle();
        var screen = probe ? new UnitInfoState(battle, page) : new UnitInfoState(battle, page, static _ => null, overInventory: false);
        screen.Init();
        return screen;
    }

    private static string Row(UnitInfoRow row) => $"{row.Label.Content} {row.Number.Content} {row.Bar.Value}/{row.Bar.Max}{(row.Label.Visible && row.Number.Visible && row.Bar.Visible ? "" : row.Label.Visible || row.Number.Visible || row.Bar.Visible ? " part" : " hidden")}";

    private static IEnumerable<UnitInfoRow> Rows(UnitInfoState screen) =>
    [
        screen.TimeUnits, screen.Energy, screen.Health, screen.FatalWounds, screen.Bravery, screen.Morale, screen.Reactions, screen.Firing, screen.Throwing, screen.Melee, screen.Strength,
        .. screen.Mana is { } mana ? [mana] : Array.Empty<UnitInfoRow>(), screen.PsiStrength, screen.PsiSkill, .. screen.Armor,
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePageIsLaidOutAsInTheReference(bool mana)
    {
        var screen = Shown(Page with { HasMana = mana, ShowsMana = mana }, probe: false);
        Assert.Equal(screen.Context.Content.GetPalette("PAL_BATTLESCAPE").Colors[20], screen.Palette[20]);
        string[] bars = ["barTUs", "barEnergy", "barHealth", "barWounds", "barBravery", "barMorale", "barReactions", "barFiring", "barThrowing", "barMelee", "barStrength", "barMana", "barPsiStrength",
            "barPsiSkill", "barFrontArmor", "barLeftArmor", "barRightArmor", "barRearArmor", "barUnderArmor"];
        string[] labels = ["TIME", "STR_ENERGY", "STR_HEALTH", "STR_FATAL_WOUNDS", "STR_BRAVERY", "STR_MORALE", "STR_REACTIONS", "STR_FIRING_ACCURACY", "STR_THROWING_ACCURACY", "STR_MELEE_ACCURACY",
            "STR_STRENGTH", "STR_MANA", "STR_PSIONIC_STRENGTH", "STR_PSIONIC_SKILL", "STR_FRONT_ARMOR_UC", "STR_LEFT_ARMOR_UC", "STR_RIGHT_ARMOR_UC", "STR_REAR_ARMOR_UC", "STR_UNDER_ARMOR_UC"];
        var expected = new List<Surface> { screen.Background, screen.Exit, screen.UnitName };
        var y = mana ? 30 : 38;
        foreach (var (row, id) in Rows(screen).Zip(Enumerable.Range(0, bars.Length).Where(index => mana || bars[index] != "barMana")))
        {
            expected.AddRange([row.Label, row.Number, row.Bar]);
            Assert.Equal((labels[id], 8, y, 140, 9, (byte)110, true), (row.Label.Content, row.Label.X, row.Label.Y, row.Label.Width, row.Label.Height, row.Label.Color, row.Label.HighContrast));
            Assert.Equal((150, y, 18, 9, (byte)111, true), (row.Number.X, row.Number.Y, row.Number.Width, row.Number.Height, row.Number.Color, row.Number.HighContrast));
            Assert.Equal((bars[id], 170, y + 1, 150, 5, (byte)(112 + 5 * id), 1.0), (row.Bar.InterfaceId, row.Bar.X, row.Bar.Y, row.Bar.Width, row.Bar.Height, row.Bar.Color, row.Bar.Scale));
            if (row == screen.Health) expected.Add(screen.MaxHealth);
            y += 9;
        }
        Assert.Equal([.. expected, screen.PreviousButton!, screen.NextButton!], screen.Surfaces);
        Assert.Equal((9, screen.Health.Label.Y), (screen.Health.Bar.SecondaryColor, screen.MaxHealth.Y));
        Assert.Equal((278, 40, 9, (byte)108, TextHorizontalAlign.Right, true), (screen.MaxHealth.X, screen.MaxHealth.Width, screen.MaxHealth.Height, screen.MaxHealth.Color, screen.MaxHealth.Align, screen.MaxHealth.HighContrast));
        Assert.Equal((0, 20, 320, 180), (screen.Exit.X, screen.Exit.Y, screen.Exit.Width, screen.Exit.Height));
        Assert.Equal((16, 4, 288, 17, (byte)109, TextHorizontalAlign.Center, true), (screen.UnitName.X, screen.UnitName.Y, screen.UnitName.Width, screen.UnitName.Height, screen.UnitName.Color, screen.UnitName.Align, screen.UnitName.HighContrast));
        // The big font, which the name fits in.
        Assert.NotSame(screen.MaxHealth.Font, screen.UnitName.Font);
        Assert.Equal((2, 2, 14, 18, (byte)107, "<<"), (screen.PreviousButton!.X, screen.PreviousButton.Y, screen.PreviousButton.Width, screen.PreviousButton.Height, screen.PreviousButton.Color, screen.PreviousButton.Content));
        Assert.Equal((304, 2, 14, 18, (byte)107, ">>"), (screen.NextButton!.X, screen.NextButton.Y, screen.NextButton.Width, screen.NextButton.Height, screen.NextButton.Color, screen.NextButton.Content));
        Assert.Equal(BattlePanelFixture.Backdrop, screen.Background.Buffer!.GetPixel(300, 100));
    }

    [Fact]
    public void ItShowsTheNumbersAndTheirBars()
    {
        var screen = Shown(Page);
        // 75 + 25 * 30 / 40 = 93 percent of 60, 71 and 55.
        Assert.Equal(
        [
            "TIME 40 40/60", "STR_ENERGY 50 50/70", "STR_HEALTH 30 30/40", "STR_FATAL_WOUNDS 3 3/3", "STR_BRAVERY 80 80/80", "STR_MORALE 90 90/100", "STR_REACTIONS 44 44/44", "STR_FIRING_ACCURACY 55 55/60",
            "STR_THROWING_ACCURACY 66 66/71", "STR_MELEE_ACCURACY 51 51/55", "STR_STRENGTH 33 33/33", "STR_PSIONIC_STRENGTH 66 66/66", "STR_PSIONIC_SKILL 7 7/7", "STR_FRONT_ARMOR_UC 11 11/21",
            "STR_LEFT_ARMOR_UC 12 12/22", "STR_RIGHT_ARMOR_UC 13 13/23", "STR_REAR_ARMOR_UC 14 14/24", "STR_UNDER_ARMOR_UC 15 15/25",
        ], Rows(screen).Select(Row));
        Assert.Equal((5.0, "", "Sergeant Anna Bohr"), (screen.Health.Bar.Value2, screen.MaxHealth.Content, screen.UnitName.Content));
        Assert.Equal((null, null, null), (screen.Mana, screen.PreviousButton, screen.NextButton));
        // A unit that is no soldier has its rank in its name, which is a string.
        Assert.Equal("TESTER", Shown(Page with { Name = new("", "RACE_TEST"), Rank = "" }).UnitName.Content);
    }

    [Theory]
    [InlineData(true, true, true, "STR_MANA 12 12/20", "STR_PSIONIC_STRENGTH 66 66/66", "STR_PSIONIC_SKILL 7 7/7")]
    [InlineData(false, true, false, "STR_MANA  0/0 hidden", "STR_PSIONIC_STRENGTH 66 66/66", "STR_PSIONIC_SKILL  0/0 hidden")]
    [InlineData(false, false, false, "STR_MANA  0/0 hidden", "STR_PSIONIC_STRENGTH  0/0 hidden", "STR_PSIONIC_SKILL  0/0 hidden")]
    public void ManaAndPsiAreHiddenUntilTheyAreKnown(bool mana, bool strength, bool skill, params string[] rows)
    {
        var screen = Shown(Page with { HasMana = true, ShowsMana = mana, ShowsPsiStrength = strength, ShowsPsiSkill = skill });
        Assert.Equal(rows, new[] { screen.Mana!, screen.PsiStrength, screen.PsiSkill }.Select(Row));
    }

    [Theory]
    [InlineData(2, 146, 100, "")]
    [InlineData(2, 147, 147, "")]
    [InlineData(2, 147, 146, "/147")]
    [InlineData(0, 147, 146, "147")]
    [InlineData(1, 200, 200, "200")]
    [InlineData(3, 200, 200, "/200")]
    public void AHealthWhoseBarLeavesTheScreenIsShownAsANumber(int custom, int maximum, int health, string shown)
    {
        var battle = BattleScreenMods.Context(Duel().Campaign, strings: Strings, changes: $"interfaces:\n  - type: stats\n    elements:\n      - {{id: numMaxHealth, custom: {custom}}}\n");
        var screen = new UnitInfoState(battle, Page with { MaxHealth = maximum, Health = health });
        screen.Init();
        Assert.Equal(shown, screen.MaxHealth.Content);
    }

    // ---- over the battle ----

    private sealed class Playing
    {
        public Playing(bool overInventory, bool inBattle = true, UserOptions? options = null, int mates = 1, Action<Arena>? change = null, ISessionCommandScheduler? scheduler = null)
        {
            Arena = Duel(more: BattleInventoryTests.WithCosts);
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
            Context = BattleScreenMods.Context(Arena.Campaign, strings: Strings, options: options, scheduler: scheduler);
            Assert.True(Context.Open());
            Cycle();
            if (overInventory && inBattle) Key("keyBattleInventory");
            Cycle();
            Below = Assert.IsAssignableFrom<ScreenState>(Top);
            Click(Below is InventoryState inventory ? inventory.RankButton : ((BattlescapeState)Below).StatsButton);
            Cycle();
            Screen = Assert.IsType<UnitInfoState>(Top);
        }

        public Arena Arena { get; }
        public BattleUnit[] Mates { get; }
        public BattleUiContext Context { get; }
        public ScreenState Below { get; }
        public UnitInfoState Screen { get; }
        public object? Top => Context.Screens.Top;
        public string Energy => Screen.Energy.Number.Content;

        public void Cycle() => Context.Screens.Tick(TimeSpan.FromMilliseconds(16));

        public void Click(Surface surface, byte button = 1) => Click(surface.X + surface.Width / 2, surface.Y + surface.Height / 2, button);

        public void Click(int x, int y, byte button = 1)
        {
            var press = ScreenHarness.LayerPress(Context.Layer, x, y);
            Context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, press.X, press.Y, 1, 1, 0));
            Context.Screens.HandleInput(press with { PointerButton = button });
            Context.Screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButton = button, PointerButtons = 0 });
        }

        public void Key(string option)
        {
            Assert.NotEqual(0, Context.Layer.Keys[option]);
            Context.Screens.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, unchecked((uint)Context.Layer.Keys[option]), InputKeyModifiers.None));
        }
    }

    private static void Tell(Playing play)
    {
        play.Arena.Soldier.Energy = 21;
        play.Mates[0].Energy = 22;
        if (play.Mates.Length > 1) play.Mates[1].Energy = 23;
        play.Arena.Battle.MarkChanged();
        play.Cycle();
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ThePreviousAndNextUnitAreShownAndStaySelected(bool overInventory, bool inBattle)
    {
        var play = new Playing(overInventory, inBattle, UserOptions.Defaults.With("oxceThumbButtons", "true").With("keyBattlePrevUnit", "282"), mates: 2);
        // What changes meanwhile is shown.
        Tell(play);
        Assert.Equal("21", play.Energy);
        play.Click(play.Screen.NextButton!);
        Assert.Equal("22", play.Energy);
        play.Click(play.Screen.PreviousButton!);
        Assert.Equal("21", play.Energy);
        play.Key("keyBattlePrevUnit");
        Assert.Equal("23", play.Energy);
        play.Key("keyBattleNextUnit");
        Assert.Equal("21", play.Energy);
        play.Click(100, 100, PreviousThumb);
        Assert.Equal("23", play.Energy);
        play.Click(100, 100, NextThumb);
        play.Click(100, 100, NextThumb);
        Assert.Equal(("22", play.Screen), (play.Energy, play.Top));
        play.Click(100, 100);
        play.Cycle();
        Assert.Same(play.Below, play.Top);
        Assert.Equal(play.Mates[0].Id, play.Context.Model.SelectedUnitId);
        if (play.Below is InventoryState inventory) Assert.Equal(play.Mates[0].Id, inventory.Items.View!.UnitId);
        else Assert.Equal(play.Mates[0].Id, ((BattlescapeState)play.Below).Map.Model.Screen.SelectedUnitId);
    }

    /// <summary>selectNextPlayerUnit(false, false, _fromInventory): the units that "next and stop" marked are shown too.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheUnitsThatWereToldToStopAreShownToo(bool overInventory)
    {
        var play = new Playing(overInventory, mates: 2, change: static arena => arena.Battle.UnitById(50)!.DontReselect = true);
        Tell(play);
        play.Click(play.Screen.NextButton!);
        Assert.Equal("22", play.Energy);
        // Also when all are, and none may be selected by the panel's button.
        play.Arena.Soldier.DontReselect = play.Mates[1].DontReselect = true;
        play.Arena.Battle.MarkChanged();
        play.Click(play.Screen.PreviousButton!);
        Assert.Equal("21", play.Energy);
        play.Mates[0].Status = play.Mates[1].Status = BattleUnitStatus.Unconscious;
        play.Arena.Battle.MarkChanged();
        play.Click(play.Screen.NextButton!);
        Assert.Equal(("21", play.Screen), (play.Energy, play.Top));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhileTheHostRunsAnotherCommandThePageStays(bool overInventory)
    {
        var scheduler = new ManualSessionScheduler();
        var play = new Playing(overInventory, options: UserOptions.Defaults.With("oxceThumbButtons", "true"), scheduler: scheduler);
        Tell(play);
        // Another player's end of the turn.
        var run = Assert.IsAssignableFrom<ISessionPort>(play.Context.Commands).Submit(new EndTurn(play.Arena.Soldier.Id));
        Assert.True(play.Context.Queries.Busy);
        play.Cycle();
        Assert.Equal(("21", play.Screen), (play.Energy, play.Top));
        play.Click(play.Screen.NextButton!);
        play.Click(play.Screen.PreviousButton!);
        play.Click(100, 100, NextThumb);
        Assert.Equal(("21", play.Screen), (play.Energy, play.Top));
        // Once it has run the page goes on: it shows what has changed.
        Assert.True(scheduler.RunNext());
        Assert.True(run.TryTake(out _));
        Assert.False(play.Context.Queries.Busy);
        play.Arena.Soldier.Energy = 31;
        play.Cycle();
        Assert.Equal(("31", play.Screen), (play.Energy, play.Top));
    }

    /// <summary>The next unit's button before the page has seen that another player's action took its unit out: the refused choice leaves it to the next cycle, which closes the page.</summary>
    [Fact]
    public void AChoiceRefusedForAUnitThatIsOutLeavesThePageToTheNextCycle()
    {
        var play = new Playing(overInventory: false);
        Tell(play);
        play.Arena.Soldier.Status = BattleUnitStatus.Unconscious;
        play.Arena.Battle.MarkChanged();
        play.Click(play.Screen.NextButton!);
        Assert.Equal(("21", play.Screen), (play.Energy, play.Top));
        play.Cycle();
        Assert.Same(play.Below, play.Top);
    }

    [Fact]
    public void AMindProbesPageStaysAsItWasAndHasNoOtherUnit()
    {
        var play = new Playing(overInventory: false, options: UserOptions.Defaults.With("oxceThumbButtons", "true"));
        play.Key("keyCancel");
        var page = new UnitInfoState(play.Context, Page with { UnitId = play.Arena.Alien.Id });
        play.Context.Screens.Push(page);
        play.Cycle();
        Tell(play);
        play.Click(100, 100, NextThumb);
        play.Click(100, 100, PreviousThumb);
        play.Cycle();
        Assert.Equal(("50", page), (page.Energy.Number.Content, play.Top));
        play.Click(100, 100);
        Assert.Same(play.Below, play.Top);
    }

    [Fact]
    public void WithoutTheOptionTheThumbButtonsDoNothing()
    {
        var play = new Playing(overInventory: false, options: UserOptions.Defaults.With("oxceThumbButtons", "false"));
        Tell(play);
        play.Click(100, 100, NextThumb);
        Assert.Equal(("21", play.Screen), (play.Energy, play.Top));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheCameraFollowsTheUnitShown(bool overInventory)
    {
        var play = new Playing(overInventory, change: static arena => arena.Battle.SetTile(arena.Battle.UnitById(50)!, new BattlePosition(25, 25, 0)));
        Assert.Equal(new BattlePosition(25, 25, 0), play.Mates[0].Position);
        var before = Camera().CenterPosition;
        play.Click(play.Screen.NextButton!);
        Assert.NotEqual(before, Camera().CenterPosition);
        Assert.Equal((25, 25), (Camera().CenterPosition.X, Camera().CenterPosition.Y));

        Camera Camera() => play.Context.Screens.Layer.Screens!.States.OfType<BattlescapeState>().Single().Map.Camera;
    }

    [Theory]
    [InlineData("keyCancel")]
    [InlineData("keyBattleStats")]
    [InlineData("left")]
    [InlineData("right")]
    [InlineData("right at the name")]
    public void ItClosesByAClickBelowTheNameTheRightButtonAndItsKeys(string how)
    {
        foreach (var overInventory in new[] { false, true })
        {
            var play = new Playing(overInventory);
            // The name closes nothing.
            play.Click(160, 10);
            Assert.Same(play.Screen, play.Top);
            if (how == "left") play.Click(10, 21);
            else if (how == "right") play.Click(100, 100, Right);
            else if (how == "right at the name") play.Click(160, 10, Right);
            else play.Key(how);
            Assert.Same(play.Below, play.Top);
        }
    }

    [Fact]
    public void ItClosesWhenAnotherPlayersActionTookTheUnitOut()
    {
        var play = new Playing(overInventory: false);
        play.Arena.Soldier.Status = BattleUnitStatus.Unconscious;
        play.Cycle();
        // The battle has not told of a change yet.
        Assert.Same(play.Screen, play.Top);
        play.Arena.Battle.MarkChanged();
        play.Cycle();
        Assert.Same(play.Below, play.Top);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void ItHasTheOriginalBaseResolutionWithTheMaximizeOptionAndLeavesTheInventorysAlone(bool overInventory, bool maximize)
    {
        var play = new Playing(overInventory, options: UserOptions.Defaults.With("battlescapeScale", "2").With("maximizeInfoScreens", maximize ? "true" : "false"));
        var layer = play.Context.Layer;
        Assert.Equal(maximize ? 320 : 640, layer.BaseWidth);
        // It is in the middle of what there is.
        Assert.Equal((layer.BaseWidth - 320) / 2, play.Screen.Background.X);
        play.Key("keyCancel");
        Assert.Equal((play.Below, maximize && overInventory ? 320 : 640), (play.Top, layer.BaseWidth));
    }

    [Fact]
    public void WithAnItemHeldTheRankButtonOpensNothing()
    {
        var play = new Playing(overInventory: true);
        play.Key("keyCancel");
        play.Cycle();
        var inventory = (InventoryState)play.Below;
        play.Click(inventory.Background.X + 20, inventory.Background.Y + 44);
        Assert.NotNull(inventory.Items.HeldItem);
        play.Click(inventory.RankButton);
        Assert.Same(inventory, play.Top);
    }

    // ---- what the host answers ----

    private static readonly BattleViewer Player = BattleViewer.LocalPlayer;

    private static BattleUnitStatsView? Asked(Arena arena, int unit, BattleViewer? viewer = null) => arena.Campaign.GetQuery<IBattleViewQuery>()!.QueryUnitStats(viewer ?? Player, unit);

    private static void Change(Arena arena, Func<SoldierPersonalState, SoldierPersonalState> change) => Assert.True(arena.Campaign.ChangeSoldier(arena.Soldier.SoldierId!.Value, change));

    [Fact]
    public void TheHostTellsTheValuesOfAnOwnLiveUnitAlone()
    {
        var arena = Duel();
        Change(arena, static soldier => soldier with { Name = "Anna Bohr", Callsign = "", Rank = 2 });
        var unit = arena.Soldier;
        unit.Stats = new(61, 62, 63, 64, 65, 66, 67, 68, 69, 70, 71, 72);
        (unit.TimeUnits, unit.Energy, unit.Health, unit.StunLevel, unit.Morale, unit.Mana) = (31, 32, 33, 4, 35, 36);
        (unit.FatalWounds[0], unit.FatalWounds[3]) = (1, 2);
        for (var side = 0; side <= BattleUnit.SideUnder; side++) (unit.MaxArmor[side], unit.CurrentArmor[side]) = (50 + side, 40 + side);
        var before = (arena.Campaign.Random.State, arena.Battle.Changes);
        var page = Asked(arena, unit.Id)!;
        Assert.Equal(before, (arena.Campaign.Random.State, arena.Battle.Changes));
        var stats = unit.Stats;
        Assert.Equal((unit.Id, new("Anna Bohr", ""), "STR_SERGEANT"), (page.UnitId, page.Name, page.Rank));
        Assert.Equal((31, stats.TimeUnits, 32, stats.Stamina, 33, stats.Health, 4, 35, 36, stats.Mana, 3),
            (page.TimeUnits, page.MaxTimeUnits, page.Energy, page.MaxEnergy, page.Health, page.MaxHealth, page.Stun, page.Morale, page.Mana, page.MaxMana, page.FatalWounds));
        Assert.Equal((stats.Firing, stats.Throwing, stats.Strength, stats.Reactions, stats.Melee, stats.PsiStrength, stats.PsiSkill, stats.Bravery),
            (page.Firing, page.Throwing, page.Strength, page.Reactions, page.Melee, page.PsiStrength, page.PsiSkill, page.Bravery));
        Assert.Equal([40, 41, 42, 43, 44], page.Armor);
        Assert.Equal([50, 51, 52, 53, 54], page.MaxArmor);
        // The page is of that moment.
        unit.CurrentArmor[0] = 1;
        Assert.Equal(40, page.Armor[0]);

        Assert.Null(Asked(arena, arena.Alien.Id));
        Assert.Null(Asked(arena, unit.Id, new BattleViewer(BattleFaction.Hostile)));
        Assert.Null(Asked(arena, 999_999));
        Assert.Throws<ArgumentOutOfRangeException>(() => Asked(arena, unit.Id, new BattleViewer((BattleFaction)7)));
        unit.Status = BattleUnitStatus.Unconscious;
        Assert.Null(Asked(arena, unit.Id));
    }

    [Theory]
    [InlineData(0, false, false, false)]
    [InlineData(0, true, false, true)]
    [InlineData(3, false, true, true)]
    public void PsiGoesByTheSoldiersOwnSkillAndTheOption(short own, bool option, bool skill, bool strength)
    {
        var arena = Duel(adjust: snapshot => snapshot with { Options = snapshot.Options with { PsiStrengthEval = option } });
        Change(arena, soldier => soldier with { CurrentStats = new Dictionary<string, short>(soldier.CurrentStats) { ["psiSkill"] = own } });
        // Its armor's bonus does not count.
        arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 40 };
        var page = Asked(arena, arena.Soldier.Id)!;
        Assert.Equal((skill, strength, 40), (page.ShowsPsiSkill, page.ShowsPsiStrength, page.PsiSkill));
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData("mana:\n  enabled: true\n", true, true)]
    [InlineData("mana:\n  enabled: true\n  unlockResearch: STR_MANA_LORE\nresearch:\n  - {name: STR_MANA_LORE, cost: 1, points: 1}\n", true, false)]
    public void ManaHasARowInAModWithItAndANumberOnceUnlocked(string rules, bool has, bool shows)
    {
        var arena = Duel(global: rules);
        var page = Asked(arena, arena.Soldier.Id)!;
        Assert.Equal((has, shows), (page.HasMana, page.ShowsMana));
    }
}
