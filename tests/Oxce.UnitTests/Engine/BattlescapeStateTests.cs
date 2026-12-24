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
public sealed class BattlescapeStateTests
{
    private const int First = 1, Second = 2, Alien = 3;
    private const int Gun = 11, Clip = 12, Kit = 13, Grenade = 14, Cannon = 15, Lance = 16;
    /// <summary>BODYPART_ITEM_INVENTORY.</summary>
    private const int InInventory = 11;

    private const byte IconPixel = 9, OwnGreen = 36, OwnRed = 52;

    private static readonly Lazy<(RuntimePresentationContent Content, BattleSprites Sprites)> Plain = new(static () => Load([]));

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
    };

    /// <summary>The harness's mod with what the panel needs: each frame of a set is filled with one colour, its number after the set's first.</summary>
    private static (RuntimePresentationContent Content, BattleSprites Sprites) Load((string Name, int Width, int Height, byte Color)[] images, string layers = "{M0: [ONE, TWO], F0: [ONE]}")
    {
        (string Name, int Width, int Height, int Count, byte First)[] sets =
        [
            ("SPICONS.DAT", 32, 24, 8, 1), ("KneelButton", 32, 16, 2, 40), ("Touch", 32, 24, 10, 60), ("SCANG.DAT", 4, 4, 8, 80), ("BIGOBS.PCK", 32, 48, 6, 100), ("SMOKE.PCK", 32, 40, 30, 120),
            ("TinyRanks", 7, 7, 4, 160), ("BLANKS.PCK", 32, 40, 1, 1), ("CURSOR.PCK", 32, 40, 17, 1),
        ];
        // Those that are the game's own files; the others are a mod's images.
        var files = new Dictionary<string, string>
        {
            ["SPICONS.DAT"] = "UFOGRAPH",
            ["SCANG.DAT"] = "GEODATA",
            ["BIGOBS.PCK"] = "UNITS",
            ["SMOKE.PCK"] = "UFOGRAPH",
            ["BLANKS.PCK"] = "TERRAIN",
            ["CURSOR.PCK"] = "UFOGRAPH",
        };
        (string Name, int Width, int Height, byte Color)[] singles = [("ICONS.PCK", 320, 200, IconPixel), .. images];
        var pictures = string.Join('\n', [
            .. sets.Where(set => !files.ContainsKey(set.Name)).Select(static set => $"  - {{type: {set.Name}, width: {set.Width}, height: {set.Height * set.Count}, subX: {set.Width}, subY: {set.Height}, files: {{0: {set.Name}.png}}}}"),
            .. singles.Select(static image => $"  - {{typeSingle: {image.Name}, fileSingle: {image.Name}.png}}"),
        ]);
        using var fixture = new TemporaryModFixture(("battle.rul", $$"""
            interfaces:
              - type: battlescape
                elements:
                  - {id: visibleUnits, pos: [300, -16], color: 16}
                  - {id: warning, color: 16, color2: 32}
                  - {id: twoHandedGreen, color: {{OwnGreen}} }
                  - {id: twoHandedRed, color: {{OwnRed}} }
                  - {id: textTooltip, color: 7}
                  - {id: medikitRed, color: 2}
                  - {id: medikitGreen, color: 4}
                  - {id: medikitBlue, color: 13}
                  - {id: medikitOrange, color: 6}
                  - {id: barHealth, color: 21, color2: 30}
                  - {id: rank, size: [20, 20]}
            extraSprites:
            {{pictures}}
            items:
              - {type: STR_GUN, battleType: 1, bigSprite: 1, invWidth: 2, invHeight: 3, twoHanded: true, compatibleAmmo: [STR_CLIP], accuracySnap: 50, tuSnap: 20, specialIconSprite: 5}
              - {type: STR_CLIP, battleType: 2, bigSprite: 0, invWidth: 1, invHeight: 1, clipSize: 20}
              - {type: STR_KIT, battleType: 6, bigSprite: 2, invWidth: 1, invHeight: 2}
              - {type: STR_GRENADE, battleType: 4, bigSprite: 3, invWidth: 1, invHeight: 1}
              - {type: STR_CANNON, battleType: 1, bigSprite: 4, invWidth: 2, invHeight: 3, twoHanded: true, blockBothHands: true, clipSize: 7, accuracySnap: 50, tuSnap: 20}
              - {type: STR_LANCE, battleType: 3, bigSprite: -1, invWidth: 1, invHeight: 3, specialIconSprite: 6}
              - {type: STR_MANY, battleType: 1, bigSprite: 4, invWidth: 2, invHeight: 3, clipSize: 5, ammo: {0: {compatibleAmmo: [STR_CLIP]}, 2: {compatibleAmmo: [STR_CLIP]} }, confAuto: {ammoSlot: 1}, confSnap: {ammoSlot: 2}, confAimed: {ammoSlot: 3} }
              - {type: STR_BROKEN, battleType: 0, bigSprite: 77}
            armors:
              - {type: STR_PLAIN, spriteInv: MAN_}
              - {type: STR_WHOLE, spriteInv: WHOLE}
              - {type: STR_LAYERED, spriteInv: MAN_, layersDefaultPrefix: LAY, layersDefinition: {{layers}} }
            soldiers:
              - {type: STR_SOLDIER, armor: STR_PLAIN, minStats: {tu: 50}, maxStats: {tu: 60}, statCaps: {tu: 80}, skillIconSprite: 3}
              - {type: STR_MASKED, armor: STR_PLAIN, minStats: {tu: 50}, maxStats: {tu: 60}, statCaps: {tu: 80}, armorForAvatar: STR_LAYERED, avatarOffsetX: 0, avatarOffsetY: 50}
            enviroEffects:
              - type: STR_FOG
                paletteTransformations: {PAL_UFOPAEDIA: PAL_BATTLESCAPE, PAL_GEOSCAPE: PAL_BASESCAPE, PAL_BATTLESCAPE: PAL_GEOSCAPE, PAL_BASESCAPE: PAL_MISSING, PAL_A_MISSING: PAL_BATTLESCAPE}
              - type: STR_SHORT
                paletteTransformations: {PAL_GEOSCAPE: BACKPALS.DAT}
            """));
        var root = Path.Combine(fixture.Root, "fixture");
        var source = Path.Combine(TestFixtures.PublicModsPath("screen-harness"), "fixture");
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(root, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
        foreach (var set in sets)
        {
            if (files.TryGetValue(set.Name, out var folder))
            {
                var path = Path.Combine(root, folder, set.Name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var packed = set.Name.EndsWith(".PCK", StringComparison.Ordinal);
                var frames = Enumerable.Range(0, set.Count).Select(frame => Enumerable.Repeat((byte)(set.First + frame), set.Width * set.Height));
                File.WriteAllBytes(path, [.. frames.SelectMany(frame => packed ? [0, .. frame, 255] : frame)]);
                if (packed) File.WriteAllBytes(Path.ChangeExtension(path, ".TAB"), [.. Enumerable.Repeat((byte)1, set.Count * 2)]);
                continue;
            }
            var picture = new IndexedSurface(set.Width, set.Height * set.Count);
            for (var frame = 0; frame < set.Count; frame++) picture.FillRectangle(0, frame * set.Height, set.Width, set.Height, (byte)(set.First + frame));
            Save(set.Name, picture);
        }
        foreach (var image in singles)
        {
            var picture = new IndexedSurface(image.Width, image.Height);
            picture.Clear(image.Color);
            Save(image.Name, picture);
        }
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content;
        var sprites = new BattleSprites(content.Presentation, content.BattleLook, hairBleach: true);
        // Read while the files are there.
        foreach (var set in sets) Assert.NotNull(sprites.Set(set.Name).Frame(set.Count - 1));
        foreach (var image in singles) Assert.NotNull(content.Presentation.GetSurface(image.Name));
        foreach (var font in new[] { "FONT_BIG", "FONT_SMALL" }) Assert.NotNull(content.Presentation.GetFont(font));
        return (content.Presentation, sprites);

        void Save(string name, IndexedSurface picture) => File.WriteAllBytes(Path.Combine(root, name + ".png"), ScreenHarness.EncodePng(picture, new ScreenHarness().Compositor.Palette));
    }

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
        public BattleOverview? QueryBattle() => throw new NotSupportedException();
        public BattleAbortView? QueryAbort() => throw new NotSupportedException();
        public BattleBriefing? QueryBriefing() => throw new NotSupportedException();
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

        var own = Load([("reactionIndicator", 32, 48, 200), ("noReactionIndicator", 32, 48, 201)]);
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

    [Fact]
    public void AStepOfTheAnimationAllocatesNothing()
    {
        var shown = Show(Model([Unit(First, Numbers with { FatalWounds = [0, 0, 2, 0, 0, 0] }, left: (Gun, "STR_GUN"), right: (Kit, "STR_KIT")), Unit(Second)]));
        for (var step = 0; step < 50; step++) shown.State.Animate();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var step = 0; step < 50; step++) shown.State.Animate();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void ABattleToldAnewBringsItsLimitAndItsMana()
    {
        var model = Model();
        model.Take(Model(limit: 20, mana: true));
        Assert.Equal((20, true), (model.TurnLimit, model.ManaBar));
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

    [Fact]
    public void ASoldiersFaceIsOfTheNearestImageThatTheModHas()
    {
        var mod = Load([("AvatarBackground", 26, 23, 210), ("MAN_M1.SPK", 320, 200, 211), ("MAN_F13.SPK", 320, 200, 212), ("MAN_.SPK", 320, 200, 213), ("LAY__0__ONE", 80, 60, 214), ("LAY__1__TWO", 70, 200, 215), ("WHOLE", 320, 200, 216)]);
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
        var bare = Load([("AvatarBackground", 26, 23, 210)], layers: "{M7: [ONE]}");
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
        var mod = Load([("oxceLinks", 32, 16, 220), ("TFTDReserve", 58, 24, 221)]);
        foreach (var links in new[] { true, false })
        {
            var state = Show(mod: mod, options: UserOptions.Defaults.With("oxceLinks", links ? "true" : "false")).State;
            Assert.Equal((!links, links ? "STR_EXTENDED_LINKS" : "STR_MULTI_LEVEL_VIEW"), (state.LayerNumber.Visible, state.LayersButton.Tooltip));
            Assert.Equal((links ? 220 : IconPixel, 221), (state.Icons.Buffer!.GetPixel(210, 2), state.Icons.Buffer.GetPixel(50, 34)));
        }
    }
}
