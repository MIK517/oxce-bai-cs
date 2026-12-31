using Oxce.Core.Graphics;
using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Widgets;
using Oxce.FixtureSupport;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>
/// The battle screen's panel (Phase 8 branch 3 S16): when it changes and asks the host, and what no private save shows. <c>PrivateBattleMapTests</c> compares its pictures with the reference's own.
/// </summary>
[Collection(AllocationMeasurement.Name)]
public sealed class BattlescapeStateTests
{
    private const int First = 1, Second = 2, Alien = 3;
    private const int Gun = 11, Clip = 12, Kit = 13, Grenade = 14, Cannon = 15, Lance = 16;
    /// <summary>BODYPART_ITEM_INVENTORY.</summary>
    private const int InInventory = 11;

    private const byte IconPixel = BattlePanelFixture.IconPixel, OwnGreen = BattlePanelFixture.OwnGreen, OwnRed = BattlePanelFixture.OwnRed;

    private static readonly Lazy<(RuntimePresentationContent Content, BattleSprites Sprites)> Plain = new(static () => BattlePanelFixture.Load([]));

    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_END_TURN"] = "END TURN",
        ["STR_KNEEL"] = "KNEEL",
        ["STR_USE_LEFT_HAND"] = "LEFT",
        ["STR_USE_RIGHT_HAND"] = "RIGHT",
        ["STR_USE_SPECIAL_ITEM"] = "SPECIAL",
        ["STR_TARGET_YOURSELF"] = ":SELF",
        ["STR_TARGET_ENEMY"] = ":ENEMY",
        ["STR_TARGET_NEUTRAL"] = ":NEUTRAL",
        ["STR_TARGET_FRIEND"] = ":FRIEND",
        ["STR_TARGET_ON_THE_GROUND"] = ":DOWN",
        ["STR_TANK"] = "THE TANK",
        ["STR_WARN"] = "WARNED",
        ["STR_CENTER_ON_ENEMY_2"] = "ENEMY TWO",
        ["STR_CENTER_ON_WOUNDED_FRIEND"] = "WOUNDED",
        ["STR_CENTER_ON_DIZZY_FRIEND"] = "DIZZY",
    };

    /// <summary>The host's answers, which a test gives; what the panel does not ask for is refused.</summary>
    private sealed class Host : IBattlePlayerQueries
    {
        public Dictionary<int, BattleUnitInfo> Units { get; } = [];
        public List<int> Asked { get; } = [];
        public List<(int Unit, int Item)> AskedForMedikits { get; } = [];
        public BattleSelectionView Selection { get; set; } = new(First, null, [First, Second], 0, 1);
        public BattleMedikitAimView? Aim { get; set; }
        public bool Busy { get; set; }
        public BattleViewer? Viewer => BattleViewer.LocalPlayer;
        public CampaignReason? Refusal => null;

        public BattleUnitInfo? QueryUnitInfo(int unitId)
        {
            Asked.Add(unitId);
            return Busy ? null : Units.GetValueOrDefault(unitId);
        }

        public BattleSelectionView? QuerySelection() => Busy ? null : Selection;

        public BattleMedikitAimView? QueryMedikitAim(int unitId, int itemId)
        {
            AskedForMedikits.Add((unitId, itemId));
            return Aim;
        }

        public BattleCursorView? QueryCursor(BattleCursorAim aim, BattlePosition target, bool ctrl) => null;
        public IReadOnlyList<BattleContactMark>? QueryContacts() => [];
        public BattleAutoCombatView? QueryAutoCombat() => throw new NotSupportedException();
        public IReadOnlyList<BattleHuntedUnit>? QueryBugHunt() => throw new NotSupportedException();
        public BattleExperienceView? QueryExperience() => throw new NotSupportedException();
        public IReadOnlyList<BattleMeleePreview>? QueryMeleePreview(int unitId) => throw new NotSupportedException();
        public BattleMedikitView? QueryMedikit(int unitId, int itemId) => throw new NotSupportedException();
        public BattleUnitStatsView? QueryUnitStats(int unitId) => throw new NotSupportedException();
        public BattleAlienInventoryView? QueryAlienInventory(int unitId) => throw new NotSupportedException();
        public IReadOnlyList<int>? QueryUnitResponses(int unitId, BattleUnitResponse response) => throw new NotSupportedException();
        public BattleOverview? QueryBattle() => throw new NotSupportedException();
        public long? QueryBattleRevision() => throw new NotSupportedException();
        public BattleAbortView? QueryAbort() => throw new NotSupportedException();
        public BattleBriefing? QueryBriefing() => throw new NotSupportedException();
        public BattleBriefing? QueryBriefingAgain(bool ofCraft) => throw new NotSupportedException();
        public BattleLevelView? QueryLevel(int level) => throw new NotSupportedException();
        public BattleDarkTerrain? QueryDarkTerrain() => throw new NotSupportedException();
        public BattleScriptValuesView? QueryScriptValues() => throw new NotSupportedException();
        public IReadOnlyList<BattleItemView>? QueryItems() => throw new NotSupportedException();
        public BattleLegalActions? QueryLegalActions(int unitId) => throw new NotSupportedException();
        public BattlePathView? QueryPath(int unitId, BattlePosition target, BattleMoveType move = BattleMoveType.Normal) => throw new NotSupportedException();
        public BattleReachableView? QueryReachable(int unitId) => throw new NotSupportedException();
        public BattleAimMenuView? QueryAimMenu(int unitId, int itemId) => throw new NotSupportedException();
        public BattleSkillMenuView? QuerySkillMenu(int unitId) => throw new NotSupportedException();
        public BattleAimView? QueryAim(int unitId, int itemId, BattleAimKind kind, BattlePosition target, bool forceFire = false, string skill = "") => throw new NotSupportedException();
        public BattleInventoryView? QueryInventory(int unitId) => throw new NotSupportedException();
        public BattleInventoryDamageView? QueryInventoryDamage(int unitId, int itemId) => throw new NotSupportedException();
        public IReadOnlyList<SoldierLayoutItem>? QueryInventoryLayout(int unitId) => throw new NotSupportedException();
        public IReadOnlyList<GlobalInventoryLayoutView>? QueryGlobalInventoryLayouts() => throw new NotSupportedException();
        public PersonalInventoryLayoutView? QueryPersonalInventoryLayout(int unitId) => throw new NotSupportedException();
        public string? CheckInventoryMove(int unitId, int itemId, string slot, int slotX, int slotY) => throw new NotSupportedException();
        public BattleAiProgress? QueryRunProgress() => throw new NotSupportedException();
    }

    private static readonly BattleUnitValues Numbers = new(40, 50, 30, 5, 90, 12, [0, 0, 0, 0, 0, 0], [0, 0, 0, 0, 0]);

    private static BattleUnitView Unit(int id, BattleUnitValues? values = null, (int Id, string Type)? left = null, (int Id, string Type)? right = null) => new(id, BattleFaction.Player, null)
    {
        Values = values ?? Numbers,
        LeftHand = left is { } inLeft ? new(inLeft.Id, inLeft.Type) : null,
        RightHand = right is { } inRight ? new(inRight.Id, inRight.Type) : null,
    };

    private static BattleUnitInfo Info(int id, string name = "ANNA") => new(id, id, "STR_SOLDIER", 1, 60, 2, 70, 3, 45, 4, 5, 6, 20, false, null, null, [], [], []) { Name = name };

    private static BattleItemView[] Items { get; } =
    [
        Item(Gun, "STR_GUN", 0, [Clip, -1, -1, -1]), Item(Clip, "STR_CLIP", 13, [Clip, Clip, Clip, Clip]), Item(Kit, "STR_KIT", 0, [Kit, Kit, Kit, Kit]) with { Values = new(0, -1, 8, 9, 10, [Kit, Kit, Kit, Kit]) },
        Item(Grenade, "STR_GRENADE", 0, [Grenade, Grenade, Grenade, Grenade]), Item(Cannon, "STR_CANNON", 7, [Cannon, Cannon, Cannon, Cannon]), Item(Lance, "STR_LANCE", 0, [Lance, Lance, Lance, Lance]),
    ];

    private static BattleItemView Item(int id, string type, int rounds, int[] ammo) => new(id, type, First) { Values = new(rounds, -1, 0, 0, 0, ammo) };

    private static BattlePresentationModel Model(BattleUnitView[]? units = null, BattleItemView[]? items = null, BattleFaction side = BattleFaction.Player, bool mana = false, string enviro = "", int limit = 0) =>
        new(BattleViewer.LocalPlayer, new BattleOverview("STR_MISSION", "STR_DEPLOYMENT", 4, 4, 1, 3, side, 0, 0, units ?? [Unit(First), Unit(Second)]) { ManaBar = mana, EnviroEffectsId = enviro, TurnLimit = limit },
            [], items ?? Items);

    private sealed record Shown(ScreenHarness Harness, BattlescapeState State, Host Host, BattlePresentationModel Model)
    {
        /// <summary>The battle is told anew, and the screen thinks.</summary>
        public void Tell(BattlePresentationModel next)
        {
            Model.Take(next);
            Harness.Cycle();
        }

        public void Select(int unit)
        {
            Model.Screen = Model.Screen with { SelectedUnitId = unit };
            Harness.Cycle();
        }
    }

    private static Shown Show(BattlePresentationModel? model = null, Action<Host>? answers = null, UserOptions? options = null, (RuntimePresentationContent Content, BattleSprites Sprites)? mod = null, PlainBattleScripts? scripts = null)
    {
        var (content, sprites) = mod ?? Plain.Value;
        var harness = new ScreenHarness(content, options, Strings);
        // Away from the panel.
        harness.Move(100, 80);
        model ??= Model();
        model.Screen = model.Screen with { SelectedUnitId = First };
        var host = new Host();
        (host.Units[First], host.Units[Second]) = (Info(First), Info(Second, "BORIS"));
        answers?.Invoke(host);
        return new(harness, harness.Push(context => new BattlescapeState(context, sprites, scripts ?? new PlainBattleScripts(), model, host, tftd: false)), host, model);
    }

    [Fact]
    public void ThePanelFollowsTheSelectionAndTheBattleAndAsksOnlyThen()
    {
        var shown = Show();
        var (state, host) = (shown.State, shown.Host);
        Assert.Equal(("ANNA", 40u, 50u, 30u, 90u), (state.UnitName.Content, state.TimeUnits.Value, state.Energy.Value, state.Health.Value, state.Morale.Value));
        // The maxima are the host's, the numbers the model's.
        Assert.Equal((60d, 40d), (state.TimeUnitsBar.Max, state.TimeUnitsBar.Value));
        Assert.Equal((70d, 50d), (state.EnergyBar.Max, state.EnergyBar.Value));
        Assert.Equal((45d, 30d, 5d), (state.HealthBar.Max, state.HealthBar.Value, state.HealthBar.Value2));
        Assert.Equal((100d, 90d), (state.MoraleBar.Max, state.MoraleBar.Value));
        Assert.Null(state.ManaBar);
        shown.Harness.Cycle();
        shown.Harness.Advance(500, 5);
        Assert.Equal([First], host.Asked);

        shown.Select(Second);
        Assert.Equal(("BORIS", 2), (state.UnitName.Content, host.Asked.Count));
        shown.Tell(Model([Unit(First), Unit(Second, Numbers with { TimeUnits = 7, Stun = 9 })]));
        Assert.Equal((7u, 7d, 9d), (state.TimeUnits.Value, state.TimeUnitsBar.Value, state.HealthBar.Value2));
        Assert.Equal([First, Second, Second], host.Asked);
        // The options may change what is shown.
        shown.Harness.Context.Ui.Apply(UserOptions.Defaults);
        shown.Harness.Cycle();
        Assert.Equal(4, host.Asked.Count);

        shown.Select(-1);
        AssertHidden();
        shown.Select(999_999);
        AssertHidden();
        shown.Select(First);
        Assert.True(state.HealthBar.Visible);
        // Another side's turn: no unit can be played.
        shown.Tell(Model(side: BattleFaction.Hostile));
        AssertHidden();
        Assert.Equal(5, host.Asked.Count);

        void AssertHidden()
        {
            foreach (var surface in new Surface[] { state.Rank, state.RankTiny, state.TimeUnits, state.TimeUnitsBar, state.Energy, state.EnergyBar, state.Health, state.HealthBar, state.Morale, state.MoraleBar, state.LeftHand.Picture, state.RightHand.Picture })
                Assert.False(surface.Visible);
            Assert.Equal("", state.UnitName.Content);
        }
    }

    [Fact]
    public void WhileTheHostRunsThePanelKeepsWhatItKnowsOfTheUnitAndAsksAfter()
    {
        var shown = Show();
        var (state, host) = (shown.State, shown.Host);
        host.Busy = true;
        shown.Tell(Model([Unit(First, Numbers with { TimeUnits = 10 }), Unit(Second)]));
        Assert.Equal(("ANNA", 10u, 60d), (state.UnitName.Content, state.TimeUnits.Value, state.TimeUnitsBar.Max));
        shown.Select(Second);
        // Nothing is known of this one but the model's numbers, and never the other's name.
        Assert.Equal(("", 40u, 40d), (state.UnitName.Content, state.TimeUnits.Value, state.TimeUnitsBar.Max));
        shown.Harness.Cycle();
        Assert.Equal([First], host.Asked);
        host.Busy = false;
        shown.Harness.Cycle();
        shown.Harness.Cycle();
        Assert.Equal(("BORIS", 60d), (state.UnitName.Content, state.TimeUnitsBar.Max));
        Assert.Equal([First, Second], host.Asked);
    }

    [Fact]
    public void AUnitThatIsNoSoldierHasItsTypesNameAndNoRank()
    {
        var shown = Show(answers: static host =>
        {
            host.Units[First] = Info(First) with { Soldier = new("STR_SOLDIER", 2, "STR_PLAIN", false, 0, 0) };
            host.Units[Second] = Info(Second, "") with { NameId = "STR_TANK" };
        });
        Assert.Equal(142, shown.State.Rank.Buffer!.GetPixel(0, 0));
        // While the host runs, nothing is known of the other, and the soldier's rank is not its.
        shown.Host.Busy = true;
        shown.Select(Second);
        Assert.Equal(("", 0), (shown.State.UnitName.Content, shown.State.Rank.Buffer!.GetPixel(0, 0)));
        shown.Host.Busy = false;
        shown.Harness.Cycle();
        Assert.Equal(("THE TANK", 0), (shown.State.UnitName.Content, shown.State.Rank.Buffer!.GetPixel(0, 0)));
    }

    [Fact]
    public void TheManaHasABarWhereTheBattleShowsIt()
    {
        var state = Show(Model(mana: true)).State;
        Assert.Equal((20d, 12d, true), (state.ManaBar!.Max, state.ManaBar.Value, state.ManaBar.Visible));
        // Five bars stand closer than four.
        Assert.Equal((3, 12), (state.EnergyBar.Y - state.TimeUnitsBar.Y, state.ManaBar.Y - state.TimeUnitsBar.Y));
        Assert.Equal(4, Show().State.EnergyBar.Y - Show().State.TimeUnitsBar.Y);
    }

    [Fact]
    public void TheHealthOfAWoundedUnitBlinks()
    {
        var wounded = Unit(First, Numbers with { FatalWounds = [0, 0, 2, 0, 0, 0] });
        var shown = Show(Model([wounded, Unit(Second)]));
        Assert.Equal([22, 22, 23, 23, 24, 24, 21, 21, 22], Colors(9));
        shown.Select(Second);
        Assert.Equal(21, Colors(2)[^1]);

        int[] Colors(int steps) => [.. Enumerable.Range(0, steps).Select(_ =>
        {
            shown.State.Animate();
            return (int)shown.State.HealthBar.Color;
        })];
    }

    [Fact]
    public void AHandShowsItsItemsNumbers()
    {
        var shown = Show(Model([Unit(First, left: (Gun, "STR_GUN"), right: (Kit, "STR_KIT")), Unit(Second, left: (Cannon, "STR_CANNON"), right: (Lance, "STR_LANCE"))]));
        var (left, right) = (shown.State.LeftHand, shown.State.RightHand);
        // The clip's rounds, in the slot that takes one.
        Assert.Equal([13u], Numbers(left.Ammo));
        Assert.Empty(Numbers(left.Medikit));
        Assert.Equal((true, OwnGreen), (left.TwoHanded.Visible, left.TwoHanded.Color));
        Assert.Empty(Numbers(right.Ammo));
        Assert.Equal([9u, 10u, 8u], Numbers(right.Medikit));
        Assert.False(right.TwoHanded.Visible);
        // A kit of 1x2 cells stands in the middle of the hand's 2x3.
        Assert.Equal((0, 102, 0), (right.Picture.Buffer!.GetPixel(7, 8), right.Picture.Buffer.GetPixel(8, 8), right.Picture.Buffer.GetPixel(8, 7)));

        shown.Select(Second);
        Assert.Equal([7u], Numbers(left.Ammo));
        Assert.Equal((true, OwnRed), (left.TwoHanded.Visible, left.TwoHanded.Color));
        Assert.Empty(Numbers(right.Ammo));
        Assert.True(right.Picture.Buffer!.Pixels.IndexOfAnyExcept((byte)0) < 0);

        // An empty gun has 0 rounds, and an item that the client was told nothing of has no numbers.
        shown.Tell(Model([Unit(First), Unit(Second, left: (Gun, "STR_GUN"), right: (99, "STR_KIT"))], [Item(Gun, "STR_GUN", 0, [-1, -1, -1, -1])]));
        Assert.Equal([0u], Numbers(left.Ammo));
        Assert.Empty(Numbers(right.Medikit));

        static uint[] Numbers(IEnumerable<NumberText> texts) => [.. texts.Where(static text => text.Visible).Select(static text => text.Value)];
    }

    [Fact]
    public void OnlyTheSlotsThatAnActionUsesHaveRoundsAndTheItemsOwnOnce()
    {
        // A clip in the first slot, which no action uses; the item's own rounds in the second and the fourth; the third is empty.
        var shown = Show(Model([Unit(First, left: (Cannon, "STR_MANY")), Unit(Second)], [Item(Cannon, "STR_MANY", 5, [Clip, Cannon, -1, Cannon]), Items[1]]));
        Assert.Equal([(false, 0), (true, 5), (true, 0), (false, 0)], shown.State.LeftHand.Ammo.Select(static text => (text.Visible, text.Visible ? (int)text.Value : 0)));
    }

    [Theory]
    [InlineData(3, 103)]
    [InlineData(99, 101)]
    public void AModsScriptChoosesThePictureUnlessThereIsNone(int frame, int color)
    {
        var scripts = new PlainBattleScripts { Select = (part, sprite, offset) => part == InInventory && sprite == 1 ? frame : sprite + offset };
        var shown = Show(Model([Unit(First, left: (Gun, "STR_GUN")), Unit(Second)]), scripts: scripts);
        Assert.Equal(color, shown.State.LeftHand.Picture.Buffer!.GetPixel(16, 24));
    }

    [Fact]
    public void AnItemWithoutItsImageIsRefusedByName()
    {
        var shown = Show();
        Assert.Equal("Image missing in 'BIGOBS.PCK' for item 'STR_BROKEN'",
            Assert.Throws<InvalidOperationException>(() => shown.State.LeftHand.Draw((1, "STR_BROKEN"), false, false)).Message);
    }

    [Fact]
    public void ASpecialWeaponOfAnEmptyHandIsShownInTheLeftOneFirst()
    {
        var shown = Show(Model([Unit(First), Unit(Second, left: (Gun, "STR_GUN"))]), static host =>
            (host.Units[First], host.Units[Second]) = (Info(First) with { ShownEmptyHandItem = new(Kit, "STR_KIT") }, Info(Second) with { ShownEmptyHandItem = new(Kit, "STR_KIT") }));
        Assert.Equal((102, 0), Middles());
        shown.Select(Second);
        Assert.Equal((101, 102), Middles());
        shown.Tell(Model([Unit(First), Unit(Second, left: (Gun, "STR_GUN"), right: (Cannon, "STR_CANNON"))]));
        Assert.Equal((101, 104), Middles());

        (int, int) Middles() => (shown.State.LeftHand.Picture.Buffer!.GetPixel(16, 24), shown.State.RightHand.Picture.Buffer!.GetPixel(16, 24));
    }

    [Fact]
    public void TheHandsHaveTheMarksOfTheReactions()
    {
        var shown = Show(answers: static host =>
        {
            host.Units[First] = Info(First) with { PreferredHandForReactions = "STR_LEFT_HAND", RightHandDisabledForReactions = true };
            host.Units[Second] = Info(Second) with { PreferredHandForReactions = "STR_RIGHT_HAND", LeftHandDisabledForReactions = true };
        });
        Assert.Equal((80, 86), Marks());
        shown.Select(Second);
        Assert.Equal((86, 80), Marks());

        var own = BattlePanelFixture.Load([("reactionIndicator", 32, 48, 200), ("noReactionIndicator", 32, 48, 201)]);
        shown = Show(mod: own, answers: static host => host.Units[First] = Info(First) with { PreferredHandForReactions = "STR_LEFT_HAND", RightHandDisabledForReactions = true });
        Assert.Equal((200, 201), Marks());

        (int, int) Marks() => (shown.State.LeftHand.Picture.Buffer!.GetPixel(28, 0), shown.State.RightHand.Picture.Buffer!.GetPixel(28, 0));
    }

    [Fact]
    public void APrimedGrenadePulsesAndOneWhoseFuseIsOffInTheLastColours()
    {
        var shown = Show(Model([Unit(First, left: (Grenade, "STR_GRENADE")), Unit(Second)], [Items[3] with { Primed = true, FuseEnabled = true }]));
        var pulse = Dots(9);
        // The dot is frame 6 of SCANG.DAT, colour 86, in the middle of the hand.
        Assert.Equal([87, 88, 89, 90, 89, 88, 87, 86, 87], pulse);
        shown.Tell(Model([Unit(First, left: (Grenade, "STR_GRENADE")), Unit(Second)], [Items[3] with { Primed = true }]));
        Assert.All(Dots(3), static color => Assert.Equal(15, color >> 4));

        int[] Dots(int steps) => [.. Enumerable.Range(0, steps).Select(_ =>
        {
            shown.State.Animate();
            return (int)shown.State.LeftHand.Picture.Buffer!.GetPixel(8, 16);
        })];
    }

    [Fact]
    public void TheSpecialButtonsStandFromTheRight()
    {
        var soldier = new BattleSoldierLook("STR_SOLDIER", 0, "STR_PLAIN", false, 0, 0);
        var shown = Show(answers: host =>
        {
            host.Units[First] = Info(First) with { SpecialIconItem = new(Gun, "STR_GUN"), HasSkills = true, Soldier = soldier, PsiButton = new(Kit, BattleAimKind.Panic) };
            host.Units[Second] = Info(Second) with { PsiButton = new(Kit, BattleAimKind.Panic) };
        });
        var state = shown.State;
        Assert.Equal([(288, true), (256, true), (224, true)], Places());
        // The gun's own frame, the soldier type's and the psi button's.
        Assert.Equal((6, 4, 2), (state.SpecialButton.Buffer!.GetPixel(0, 0), state.SkillsButton.Buffer!.GetPixel(0, 0), state.PsiButton.Buffer!.GetPixel(0, 0)));
        shown.Select(Second);
        Assert.Equal([(288, false), (288, false), (288, true)], Places());
        shown.Select(-1);
        Assert.All(Places(), static place => Assert.False(place.Visible));

        (int X, bool Visible)[] Places() => [.. new[] { state.SpecialButton, state.SkillsButton, state.PsiButton }.Select(static button => (button.X, button.Visible))];
    }

    [Fact]
    public void TheReserveIsTheBattles()
    {
        var shown = Show();
        var state = shown.State;
        BattlescapeButton[] buttons = [state.ReserveNoneButton, state.ReserveSnapButton, state.ReserveAimedButton, state.ReserveAutoButton];
        AssertPressed(0, false);
        Reserve(BattleReserveKind.SnapShot, true);
        AssertPressed(1, true);
        Reserve(BattleReserveKind.AimedShot, false);
        AssertPressed(2, false);
        Reserve(BattleReserveKind.AutoShot, true);
        AssertPressed(3, true);
        Reserve(BattleReserveKind.None, false);
        AssertPressed(0, false);

        void Reserve(BattleReserveKind kind, bool kneel)
        {
            shown.Host.Selection = shown.Host.Selection with { TimeUnitReserve = kind, KneelReserved = kneel };
            shown.Tell(Model());
        }

        // A pressed button shows its colours inverted: 9 of the icons is 9 away from the middle of its group's 16.
        void AssertPressed(int pressed, bool kneel)
        {
            var normal = Color(state.MapUpButton);
            Assert.Equal(Enumerable.Range(0, 4).Select(index => index == pressed), buttons.Select(button => Color(button) != normal));
            Assert.Equal(kneel, Color(state.ReserveKneelButton) != normal);
        }

        static byte Color(Surface button)
        {
            var target = new IndexedSurface(320, 200);
            button.Blit(target);
            return target.GetPixel(button.X + 2, button.Y + 2);
        }
    }

    [Fact]
    public void TheKneelingUnitHasItsOwnButton()
    {
        var shown = Show(Model([Unit(First) with { Kneeled = true }, Unit(Second)]));
        Assert.Equal(41, shown.State.KneelButton.Buffer!.GetPixel(0, 0));
        shown.Select(Second);
        Assert.Equal(40, shown.State.KneelButton.Buffer!.GetPixel(0, 0));
    }

    [Fact]
    public void AButtonSaysWhatItDoesWhileThePointerIsOnIt()
    {
        var shown = Show(Model(limit: 20));
        var (state, harness) = (shown.State, shown.Harness);
        Point(state.KneelButton);
        Assert.Equal("KNEEL", state.Tooltip.Content);
        Point(state.EndTurnButton);
        Assert.Equal("END TURN 3/20", state.Tooltip.Content);
        // Back from another screen, which may have changed the unit.
        state.Init();
        Assert.Equal(2, shown.Host.Asked.Count);
        Assert.Equal("", state.Tooltip.Content);
        Point(state.KneelButton);
        harness.Move(100, 80);
        Assert.Equal("", state.Tooltip.Content);

        shown.Host.Busy = true;
        Point(state.KneelButton);
        Assert.Equal("", state.Tooltip.Content);
        harness.Move(100, 80);
        shown.Host.Busy = false;
        harness.Context.Ui.BattleTooltips = false;
        Point(state.KneelButton);
        Assert.Equal("", state.Tooltip.Content);

        harness.Move(100, 80);
        harness.Context.Ui.BattleTooltips = true;
        shown.Tell(Model(side: BattleFaction.Hostile));
        Point(state.KneelButton);
        Assert.Equal("", state.Tooltip.Content);

        shown = Show();
        shown.Harness.Move(shown.State.EndTurnButton.X + 3, shown.State.EndTurnButton.Y + 3);
        Assert.Equal("END TURN 3", shown.State.Tooltip.Content);

        void Point(Surface surface) => harness.Move(surface.X + 3, surface.Y + 3);
    }

    [Fact]
    public void TheMapHasNoCursorUnderThePanelAndIsDrawnAnewAtAStep()
    {
        var shown = Show();
        var map = shown.State.Map;
        Assert.False(map.MouseOverIcons);
        shown.Harness.Move(shown.State.Icons.X + 3, shown.State.Icons.Y + 3);
        Assert.True(map.MouseOverIcons);
        shown.Harness.Move(100, 80);
        Assert.False(map.MouseOverIcons);

        map.Invalidate(false);
        shown.State.Animate();
        Assert.True(map.NeedsRedraw);
    }

    /// <summary>updateSoldierInfo's five lists: whom the unit sees, whom others see, the wounded and the two of those about to pass out.</summary>
    private static BattleUnitInfo InSight(int[] visible, int direct, int[] wounded, int[] burning, int[] passingOut) =>
        Info(First) with { VisibleUnitIds = visible, DirectlyVisibleCount = direct, WoundedUnitIds = wounded, WoundedOrBurningUnitIds = burning, PassingOutUnitIds = passingOut };

    [Fact]
    public void TheUnitsInSightHaveButtonsInTheOrderAndTheColoursOfTheirKind()
    {
        const int Red = 32, Green = BattlePanelFixture.SquadSight, Blue = BattlePanelFixture.Wounded, Purple = BattlePanelFixture.PassingOut;
        var shown = Show(answers: static host => host.Units[First] = InSight([11, 12], 1, [13], [13, 14], [15, 13]));
        var (state, ui) = (shown.State, shown.Harness.Context.Ui);
        state.Animate();
        Assert.Equal([Red, Green, Blue, Purple, Purple], Colors());
        Assert.Equal(["STR_CENTER_ON_ENEMY_1", "STR_CENTER_ON_ENEMY_2", "STR_CENTER_ON_WOUNDED_FRIEND", "STR_CENTER_ON_DIZZY_FRIEND", "STR_CENTER_ON_DIZZY_FRIEND"], Shown().Select(static button => button.Tooltip));
        Point(1, "ENEMY TWO");
        Point(2, "WOUNDED");
        Point(3, "DIZZY");
        shown.Harness.Move(100, 80);
        Assert.Equal("", state.Tooltip.Content);
        // The border is drawn around it, and the number over it stays.
        var button = state.VisibleUnits[2].Button.Buffer!;
        Assert.Equal((15, 15, Blue, Blue), (button.GetPixel(0, 0), button.GetPixel(14, 11), button.GetPixel(1, 1), button.GetPixel(13, 10)));
        Assert.Equal(5, state.VisibleUnits.Count(static unit => unit.Number.Visible));

        ui.Apply(UserOptions.Defaults.With("oxceShowBurningAsWounded", "true"));
        shown.Harness.Cycle();
        state.Animate();
        Assert.Equal([33, Green, Blue, Blue, Purple, Purple], Colors());

        // Ten at most, whichever list is cut.
        shown.Host.Units[Second] = InSight([.. Enumerable.Range(20, 12)], 12, [13], [13], [15]);
        shown.Select(Second);
        state.Animate();
        Assert.Equal(Enumerable.Repeat(34, 10), Colors());
        shown.Tell(Model(side: BattleFaction.Hostile));
        Assert.Empty(Shown());
        Assert.DoesNotContain(state.VisibleUnits, static unit => unit.Number.Visible);

        IEnumerable<InteractiveSurface> Shown() => state.VisibleUnits.Select(static unit => unit.Button).Where(static button => button.Visible);

        int[] Colors() => [.. Shown().Select(static button => (int)button.Buffer!.GetPixel(7, 5))];

        void Point(int index, string text)
        {
            var place = state.VisibleUnits[index].Button;
            shown.Harness.Move(place.X + 3, place.Y + 3);
            Assert.Equal(text, state.Tooltip.Content);
        }
    }

    /// <summary>blinkVisibleUnitButtons: up by one to 44, down by two to 32.</summary>
    [Fact]
    public void WhomTheUnitSeesItselfBlinks()
    {
        var shown = Show(answers: static host => host.Units[First] = InSight([11], 1, [], [], []));
        int[] expected = [32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 42, 40, 38, 36, 34, 32, 33, 34];
        Assert.Equal(expected, expected.Select(_ =>
        {
            shown.State.Animate();
            return (int)shown.State.VisibleUnits[0].Button.Buffer!.GetPixel(5, 5);
        }));
    }

    /// <summary>Map::fadeShade by the numbers of the reference: down to 4 from 16, and back up to the battle's shade, 6 here, before the colour goes.</summary>
    [Fact]
    public void TheNightVisionFadesInAndOutAndTheHeldKeyTurnsItRound()
    {
        var shown = Show(Night(shade: 6), options: UserOptions.Defaults.With("oxceNightVisionColor", "8"));
        var (map, held) = (shown.State.Map, shown.Harness.Context.HeldKeys);
        Fade(3);
        Assert.Equal((16, 0, false), Now());
        map.ToggleNightVision();
        // Drawn at each step, not only with the animation.
        Assert.Equal(4, Redrawn(4));
        Assert.Equal((12, 8, true), Now());
        Fade(7);
        Assert.Equal((5, 8, true), Now());
        Fade(5);
        Assert.Equal((4, 8, true), Now());
        // Nothing to draw anew once it is there but the animation's step.
        Assert.InRange(Redrawn(4), 0, 1);
        held.Add(' ');
        Assert.Equal(3, Redrawn(3));
        Assert.Equal((6, 0, false), Now());
        held.Clear();
        Fade(1);
        Assert.Equal((5, 8, true), Now());
        // Off, and on again while the key is held.
        map.ToggleNightVision();
        Fade(5);
        Assert.Equal((6, 0, false), Now());
        held.Add(' ');
        Fade(1);
        Assert.Equal((5, 8, true), Now());
        Assert.False(map.Vision.NightVision);

        (int, int, bool) Now()
        {
            Assert.Equal(map.NightVisionColor, map.Model.Screen.NightVisionColor);
            return (map.NightVisionFade, map.NightVisionColor, map.Model.Screen.NightVision);
        }

        int Redrawn(int steps) => Enumerable.Range(0, steps).Count(_ =>
        {
            map.Invalidate(false);
            Fade(1);
            return map.NeedsRedraw;
        });

        void Fade(int steps)
        {
            for (var step = 0; step < steps; step++)
            {
                shown.Harness.Advance(Map.FadeInterval);
                map.Think();
            }
        }
    }

    private static BattlePresentationModel Night(int shade, BattleMapVision vision = default, bool ignored = false) =>
        new(BattleViewer.LocalPlayer, new BattleOverview("STR_MISSION", "STR_DEPLOYMENT", 4, 4, 1, 3, BattleFaction.Player, 0, 0, [Unit(First), Unit(Second)])
        {
            GlobalShade = shade,
            Vision = vision,
            IgnoresAutoNightVision = ignored,
        }, [], Items);

    [Fact]
    public void TheMapStartsAsItWasKeptOrWithTheNightVisionOfADarkNight()
    {
        var options = UserOptions.Defaults.With("oxceAutoNightVisionThreshold", "10");
        Assert.Equal(new BattleMapVision(false, 2), Vision(Night(10, new(false, 2))));
        // It takes the brightness's place.
        Assert.Equal(new BattleMapVision(true, 0), Vision(Night(11, new(false, 2))));
        Assert.Equal(new BattleMapVision(false, 2), Vision(Night(11, new(false, 2), ignored: true)));
        Assert.Equal(new BattleMapVision(true, 0), Vision(Night(3, new(true, 0))));

        BattleMapVision Vision(BattlePresentationModel model)
        {
            var map = Show(model, options: options).State.Map;
            Assert.Equal(map.Vision.Brightness, model.Screen.DebugVision);
            return map.Vision;
        }
    }

    [Fact]
    public void AStepOfTheAnimationAllocatesNothing()
    {
        var shown = Show(answers: static host => host.Units[First] = InSight([11, 12], 1, [13], [13, 14], [15, 13]), model: Model([Unit(First, Numbers with { FatalWounds = [0, 0, 2, 0, 0, 0] }, left: (Gun, "STR_GUN"), right: (Kit, "STR_KIT")), Unit(Second)]));
        for (var step = 0; step < 50; step++) shown.State.Animate();
        var before = AllocationMeasurement.Start();
        for (var step = 0; step < 50; step++) shown.State.Animate();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void ABattleToldAnewBringsItsLimitAndItsMana()
    {
        var model = Model();
        model.Take(Model(limit: 20, mana: true));
        Assert.Equal((20, true), (model.TurnLimit, model.ManaBar));
        model.Take(Night(9, new(false, 2), ignored: true));
        Assert.Equal((9, new BattleMapVision(false, 2), true), (model.GlobalShade, model.Vision, model.IgnoresAutoNightVision));
    }

    [Fact]
    public void AMedikitSaysWhomItWouldTreat()
    {
        var shown = Show(Model([Unit(First, left: (Kit, "STR_KIT"), right: (Gun, "STR_GUN")), Unit(Second)]), static host => host.Units[First] = Info(First) with { SpecialIconItem = new(Lance, "STR_LANCE") });
        var (state, host) = (shown.State, shown.Host);
        foreach (var (aim, text, color) in new[]
        {
            (new BattleMedikitAimView(BattleFaction.Player, false, true), "LEFT:SELF", 13), (new(BattleFaction.Hostile, true, false), "LEFT:ENEMY:DOWN", 2),
            (new(BattleFaction.Neutral, false, false), "LEFT:NEUTRAL", 6), (new(BattleFaction.Player, true, false), "LEFT:FRIEND:DOWN", 4),
        })
        {
            host.Aim = aim;
            Point(state.LeftHand.Picture);
            Assert.Equal((text, color * 16), (state.Tooltip.Content, state.Tooltip.Color));
            shown.Harness.Move(100, 80);
            // The next text has its own colour again.
            Assert.Equal(("", 7), (state.Tooltip.Content, state.Tooltip.Color));
        }
        host.Aim = null;
        Point(state.RightHand.Picture);
        Assert.Equal(("RIGHT", 7), (state.Tooltip.Content, state.Tooltip.Color));
        Point(state.SpecialButton);
        Assert.Equal("SPECIAL", state.Tooltip.Content);
        Assert.Equal([(First, Kit), (First, Kit), (First, Kit), (First, Kit), (First, Gun), (First, Lance)], host.AskedForMedikits);

        void Point(Surface surface) => shown.Harness.Move(surface.X + 3, surface.Y + 3);
    }

    [Fact]
    public void AWarningStaysForItsTime()
    {
        var shown = Show();
        var (warning, harness) = (shown.State.Warning, shown.Harness);
        Assert.False(warning.Visible);
        shown.State.Warn("STR_WARN");
        Assert.Equal(("WARNED", true), (warning.Content, warning.Visible));
        Advance(23);
        Assert.True(warning.Visible);
        Advance(1);
        Assert.False(warning.Visible);
        shown.State.WarnRaw("LONG", longer: true);
        Advance(95);
        Assert.True(warning.Visible);
        // A new one begins anew.
        shown.State.WarnRaw("SHORT");
        Advance(23);
        Assert.True(warning.Visible);
        Advance(1);
        Assert.False(warning.Visible);

        void Advance(int steps)
        {
            for (var step = 0; step < steps; step++) harness.Advance(50);
        }
    }

    [Theory]
    [InlineData(DisplayScaleType.Original, 0, 0)]
    [InlineData(DisplayScaleType.ScreenDiv2, 363, 300)]
    public void AResizedWindowMovesThePanelOnlyWhereItsScaleDividesTheScreen(DisplayScaleType scale, int moveX, int moveY)
    {
        var options = UserOptions.Defaults.With("battlescapeScale", $"{(int)scale}").With("displayWidth", "1366").With("displayHeight", "1001");
        var shown = Show(options: options, answers: static host => host.Units[First] = Info(First) with { PsiButton = new(Kit, BattleAimKind.Panic) });
        var state = shown.State;
        var (icons, psi, touch) = ((state.Icons.X, state.Icons.Y), state.PsiButton.X, (state.CtrlButton.X, state.CtrlButton.Y));
        var debug = (state.Debug.X, state.Debug.Y);
        shown.Harness.App.Display.UpdateBattlescapeScale(change: false);
        var (x, y) = (0, 0);
        state.Resize(ref x, ref y);
        Assert.Equal((moveX, moveY), (x, y));
        Assert.Equal((icons.X + moveX / 2, icons.Y + moveY), (state.Icons.X, state.Icons.Y));
        Assert.Equal((psi + moveX, touch), (state.PsiButton.X, (state.CtrlButton.X, state.CtrlButton.Y)));
        Assert.Equal(debug, (state.Debug.X, state.Debug.Y));
        // The buttons are placed anew from the new edge.
        shown.Tell(Model());
        Assert.Equal(psi + moveX, state.PsiButton.X);
    }

    [Fact]
    public void TheEnvironmentChangesThePalettesOneAfterTheOther()
    {
        var shown = Show(Model(enviro: "STR_FOG"));
        var (context, content) = (shown.Harness.Context, Plain.Value.Content);
        // By their names: the battle takes the globe's before the globe takes the bases', and the Ufopaedia the battle's new one.
        Assert.Equal(content.GetPalette("PAL_GEOSCAPE").Colors, context.ChangedPalettes["PAL_BATTLESCAPE"]);
        Assert.Equal(content.GetPalette("PAL_BASESCAPE").Colors, context.ChangedPalettes["PAL_GEOSCAPE"]);
        Assert.Equal(content.GetPalette("PAL_GEOSCAPE").Colors, context.ChangedPalettes["PAL_UFOPAEDIA"]);
        Assert.Equal(3, context.ChangedPalettes.Count);
        Assert.Equal(content.GetPalette("PAL_GEOSCAPE").Colors[5], shown.State.Palette[5]);
        // The blocks of the backgrounds are a palette too.
        context.ChangedPalettes = new Dictionary<string, System.Collections.Immutable.ImmutableArray<Rgba32>> { ["BACKPALS.DAT"] = content.GetPalette("PAL_BASESCAPE").Colors };
        shown.State.SetStandardPalette("PAL_GEOSCAPE", 2);
        Assert.Equal(content.GetPalette("PAL_BASESCAPE").Colors.Skip(32).Take(16), Enumerable.Range(224, 16).Select(index => shown.State.Palette[(byte)index]));
        shown.State.ResetPalettes();
        Assert.Empty(context.ChangedPalettes);

        // A shorter palette changes as many colours as it has.
        var mixed = Show(Model(enviro: "STR_SHORT")).Harness.Context.ChangedPalettes["PAL_GEOSCAPE"];
        Assert.Equal([.. content.GetPalette("BACKPALS.DAT").Colors, .. content.GetPalette("PAL_GEOSCAPE").Colors.Skip(128)], mixed);

        Assert.Empty(Show(Model(enviro: "STR_UNKNOWN")).Harness.Context.ChangedPalettes);
        // The next battle does not keep the last one's.
        context.ChangedPalettes = new Dictionary<string, System.Collections.Immutable.ImmutableArray<Rgba32>> { ["PAL_BATTLESCAPE"] = content.GetPalette("PAL_BASESCAPE").Colors };
        _ = new BattlescapeState(context, Plain.Value.Sprites, new PlainBattleScripts(), Model(), new Host(), tftd: false);
        Assert.Empty(context.ChangedPalettes);
    }

    // InventoryState::init: spriteInv alone, as a file, then with the look M0.
    [Fact]
    public void ThePaperdollOfAUnitThatIsNoSoldierIsTheFirstImageThatTheModHas()
    {
        Assert.Null(Paperdoll());
        Assert.Equal((byte)211, Paperdoll("WHOLEM0.SPK"));
        Assert.Equal((byte)211, Paperdoll("WHOLE.SPK", "WHOLEM0.SPK"));
        Assert.Equal((byte)211, Paperdoll("WHOLE", "WHOLE.SPK", "WHOLEM0.SPK"));

        static byte? Paperdoll(params string[] names) =>
            BattlePanelFixture.Load([.. names.Select(static (name, index) => (name, 320, 200, (byte)(211 + index)))]).Sprites.UnitImage("STR_WHOLE")?.GetPixel(0, 0);
    }

    [Fact]
    public void ASoldiersFaceIsOfTheNearestImageThatTheModHas()
    {
        var mod = BattlePanelFixture.Load([("AvatarBackground", 26, 23, 210), ("MAN_M1.SPK", 320, 200, 211), ("MAN_F13.SPK", 320, 200, 212), ("MAN_.SPK", 320, 200, 213), ("LAY__0__ONE", 80, 60, 214), ("LAY__1__TWO", 70, 200, 215), ("WHOLE", 320, 200, 216)]);
        var shown = Show(mod: mod, answers: static host => host.Units[First] = Info(First) with { Soldier = Look("STR_PLAIN", false, 1, 0) });
        var state = shown.State;
        Assert.True(state.HasAvatar);
        Assert.Equal((state.UnitName.X - 8, state.UnitName.Y + 1), (state.RankTiny.X, state.RankTiny.Y));
        Assert.Equal((211, 162), (Face(), state.RankTiny.Buffer!.GetPixel(0, 0)));
        // The variant 7 has no image: its lower bits, 3 and with them the look 1, are F13.
        Assert.Equal(212, Of("STR_PLAIN", true, 1, 7));
        Assert.Equal(213, Of("STR_PLAIN", true, 2, 0));
        // An armor may name its image whole.
        Assert.Equal(216, Of("STR_WHOLE", false, 1, 0));
        // The layers of the look are not there: those of the gender. The second does not reach the right of the face, which is cut from x 67 on.
        Assert.Equal(215, Of("STR_LAYERED", false, 3, 0));
        Assert.Equal(214, state.Rank.Buffer!.GetPixel(5, 0));
        // Past the first image is the background.
        Assert.Equal(210, state.Rank.Buffer!.GetPixel(19, 0));
        Assert.Equal(210, state.Rank.Buffer!.GetPixel(5, 12));
        // A type may name the armor of its faces and their place: here the layers, cut from (0, 50) on.
        shown.Host.Units[First] = Info(First) with { Soldier = Look("STR_PLAIN", false, 1, 0) with { SoldierType = "STR_MASKED" } };
        shown.Tell(Model());
        Assert.Equal((215, 215), (state.Rank.Buffer!.GetPixel(0, 0), state.Rank.Buffer.GetPixel(19, 19)));

        // Layers for neither the look nor the gender.
        var bare = BattlePanelFixture.Load([("AvatarBackground", 26, 23, 210)], layers: "{M7: [ONE]}");
        Assert.Equal("Layered armor sprite definition (STR_LAYERED) not found!", Assert.Throws<InvalidOperationException>(() =>
            Show(mod: bare, answers: static host => host.Units[First] = Info(First) with { Soldier = Look("STR_LAYERED", false, 1, 0) })).Message);

        int Of(string armor, bool female, int look, int variant)
        {
            shown.Host.Units[First] = Info(First) with { Soldier = Look(armor, female, look, variant) };
            shown.Tell(Model());
            return Face();
        }

        int Face() => state.Rank.Buffer!.GetPixel(0, 0);

        static BattleSoldierLook Look(string armor, bool female, int look, int variant) => new("STR_SOLDIER", 2, armor, female, look, variant);
    }

    [Fact]
    public void AModsLinksTakeThePlaceOfTheLevelsNumber()
    {
        var mod = BattlePanelFixture.Load([("oxceLinks", 32, 16, 220), ("TFTDReserve", 58, 24, 221)]);
        foreach (var links in new[] { true, false })
        {
            var state = Show(mod: mod, options: UserOptions.Defaults.With("oxceLinks", links ? "true" : "false")).State;
            Assert.Equal((!links, links ? "STR_EXTENDED_LINKS" : "STR_MULTI_LEVEL_VIEW"), (state.LayerNumber.Visible, state.LayersButton.Tooltip));
            Assert.Equal((links ? 220 : IconPixel, 221), (state.Icons.Buffer!.GetPixel(210, 2), state.Icons.Buffer.GetPixel(50, 34)));
        }
    }

    /// <summary>The reference's new BattlescapeState after the options draws the picture, the tooltip and the number by the option as it is now.</summary>
    [Fact]
    public void TheLinksOfThePanelFollowTheirOptionWhenItIsSwitchedOverTheBattle()
    {
        var shown = Show(mod: BattlePanelFixture.Load([("oxceLinks", 32, 16, 220)]));
        var (state, context) = (shown.State, shown.Harness.Context);
        AssertLinks(false);
        foreach (var links in new[] { true, false })
        {
            shown.Harness.Push(static over => new InfoboxState(over, "", 0));
            context.Ui.Apply(UserOptions.Defaults.With("oxceLinks", links ? "true" : "false"));
            shown.Harness.Compositor.Pop();
            shown.Harness.Cycle();
            AssertLinks(links);
        }

        void AssertLinks(bool links)
        {
            Assert.Equal((!links, links ? "STR_EXTENDED_LINKS" : "STR_MULTI_LEVEL_VIEW"), (state.LayerNumber.Visible, state.LayersButton.Tooltip));
            byte picture = links ? (byte)220 : IconPixel;
            // The button is cut from the panel, with its pressed copy (the colour of the button is 0).
            Assert.Equal((picture, picture, unchecked((byte)(6 - picture))), (state.Icons.Buffer!.GetPixel(210, 2), state.LayersButton.Buffer!.GetPixel(2, 2), state.LayersButton.AltSurface!.Buffer!.GetPixel(2, 2)));
            // Its neighbours stay.
            Assert.Equal((IconPixel, IconPixel), (state.Icons.Buffer.GetPixel(200, 2), state.OptionsButton.Buffer!.GetPixel(2, 2)));
        }
    }
}
