using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// What the map's cursor and Alt ask of the battle (Phase 8 branch 3 S15, <c>Map.cpp:1413-1838</c> and <c>1998-2056</c>), on the line of fire tests' flat arena: the soldier at (10, 10), the alien five tiles east. The numbers
/// themselves are compared with the reference in seven saves by <see cref="PrivateBattleMapTests"/>.
/// </summary>
public sealed class BattleCursorQueryTests
{
    private const string Rifle = "accuracyAimed: 100\ntuAimed: 30";
    private static readonly BattleViewer Player = BattleViewer.LocalPlayer;
    private static readonly BattlePosition Alien = new(15, 10, 0);

    private static BattleCursorAim Aimed(Arena arena, BattleItem gun, BattleAimKind kind = BattleAimKind.AimedShot) => new(arena.Soldier.Id, gun.Id, kind);

    [Fact]
    public void AQuestionThatMakesNoSenseHasNoAnswerAndNoneChangesTheBattle()
    {
        var (arena, gun, _) = BattleLineOfFireTests.Armed(gun: Rifle);
        arena.See();
        var aim = Aimed(arena, gun);
        var before = (arena.Campaign.Random.State, arena.Battle.Changes);
        var battles = arena.Campaign.GetQuery<IBattleViewQuery>()!;
        Assert.NotNull(battles.QueryCursor(Player, aim, Alien, false));
        // The reference asks for no known tile either.
        arena.Map.SetDiscovered(arena.Tile(20, 20), BattleTilePart.Floor, false, BattleFaction.Player);
        before.Changes = arena.Battle.Changes;
        Assert.NotNull(battles.QueryCursor(Player, aim, new(20, 20, 0), true));
        Assert.Null(battles.QueryCursor(Player, aim, new(-1, 10, 0), false));
        Assert.Null(battles.QueryCursor(Player, aim, new(10, 10, int.MaxValue), false));
        Assert.Null(battles.QueryCursor(Player, aim with { UnitId = 999_999 }, Alien, false));
        Assert.Null(battles.QueryCursor(Player, aim with { UnitId = arena.Alien.Id }, Alien, false));
        Assert.Null(battles.QueryCursor(Player, aim with { ItemId = -1 }, Alien, false));
        Assert.Null(battles.QueryCursor(Player, aim with { Kind = (BattleAimKind)99 }, Alien, false));
        Assert.Null(battles.QueryCursor(Player, aim with { Skill = "SKILL_OF_NO_ONE" }, Alien, false));
        Assert.Null(battles.QueryCursor(new BattleViewer(BattleFaction.Hostile), aim, Alien, false));
        Assert.Null(battles.QueryContacts(new BattleViewer(BattleFaction.Hostile)));
        Assert.NotNull(battles.QueryContacts(Player));
        Assert.Throws<ArgumentOutOfRangeException>(() => battles.QueryContacts(new BattleViewer((BattleFaction)7)));
        Assert.Equal(before, (arena.Campaign.Random.State, arena.Battle.Changes));
    }

    [Fact]
    public void AUnitThatXComDoesNotSeeChangesNothingOfWhatTheCursorSays()
    {
        var (arena, gun, _) = BattleLineOfFireTests.Armed(gun: Rifle);
        arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = true };
        arena.See();
        var seen = View();
        Assert.NotNull(seen.Exposure);
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false);
        var hidden = View();
        Assert.Null(hidden.Exposure);
        arena.Battle.SetTile(arena.Alien, new(20, 20, 0));
        Assert.Equal(hidden, View());

        BattleCursorView View() => arena.Battle.CursorView(BattleResearchGate.Everything, Player, Aimed(arena, gun), Alien, true)!;
    }

    /// <summary>The aim of a side counts a unit when that side is shown it, not when X-COM is. (QueryAim answers on X-COM's turn only as yet, so the numbers are asked for behind it.)</summary>
    [Fact]
    public void TheAimOfAnotherSidesPlayerCountsWhatThatSideSees()
    {
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Rifle + "\naimRange: 4\ndropoff: 20");
        arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = true };
        arena.See();
        var weapon = GunFor(arena.Battle, arena.Alien);
        // X-COM's own soldier is always visible to its side. The distance is to the unit's nearest voxel, or to a point of the tile.
        arena.Battle.SetSpotted(arena.Soldier, BattleFaction.Hostile, true);
        var seen = View();
        arena.Battle.SetSpotted(arena.Soldier, BattleFaction.Hostile, false);
        var hidden = View();
        Assert.NotEqual(seen.Accuracy, hidden.Accuracy);
        arena.Battle.SetTile(arena.Soldier, new(20, 20, 0));
        Assert.Equal(hidden.Accuracy, View().Accuracy);

        BattleAimView View() => arena.Battle.AimAt(BattleResearchGate.Everything, arena.Alien, weapon, BattleAimKind.AimedShot, new(10, 10, 0), false, viewer: BattleFaction.Hostile);
    }

    [Fact]
    public void ThePlayerKnowsTheNumbersOfWhatTheUfopaediaShows()
    {
        const string articles = """
            research:
              - {name: RES_GUN, cost: 1}
              - {name: RES_CLIP, cost: 1}
              - {name: RES_END, cost: 1}
              - {name: RES_OVER, cost: 1}
            ufopaedia:
              - {id: GUN, type_id: 4, section: STR_WEAPONS, requires: [RES_GUN], disabledBy: [RES_END, RES_OVER]}
              - {id: CLIP, type_id: 4, section: STR_WEAPONS, requires: [RES_CLIP]}
              - {id: GRENADE, type_id: 4, section: STR_WEAPONS}
            """;
        var (arena, gun, _) = BattleLineOfFireTests.Armed(gun: Rifle, clip: "power: 30", global: articles);
        Assert.Equal(["CLIP", "GUN"], arena.Rules.Battle.ArticleResearch.Keys.Order());
        Assert.False(Known());
        Assert.False(Known("RES_GUN"));
        Assert.False(Known("RES_CLIP"));
        Assert.True(Known("RES_GUN", "RES_CLIP"));
        // Closed only once all of it is researched, and then also in the debug mode, which has all other research.
        Assert.True(Known("RES_GUN", "RES_CLIP", "RES_END"));
        Assert.False(Known("RES_GUN", "RES_CLIP", "RES_END", "RES_OVER"));
        Assert.True(Debug());
        Assert.False(Debug("RES_END", "RES_OVER"));
        // Without ammunition there is nothing to know.
        foreach (var clip in arena.Battle.Items.Where(static item => item.ItemType == "CLIP").ToArray()) arena.Battle.RemoveItem(clip);
        gun.SetAmmoSlot(0, null);
        Assert.False(Known("RES_GUN", "RES_CLIP"));
        // A weapon that takes no clip holds itself, and has its own numbers even when it is empty.
        gun.SetAmmoSlot(0, gun.Id);
        gun.AmmoQuantity = 0;
        Assert.False(Known("RES_CLIP"));
        Assert.True(Known("RES_GUN"));
        // Without a campaign everything is known.
        Assert.False(Known());
        typeof(CampaignState).GetProperty(nameof(CampaignState.MonthsPassed))!.SetValue(arena.Campaign, -1);
        Assert.True(Known());

        bool Known(params string[] researched) => View(new(researched.Contains, false));
        bool Debug(params string[] researched) => View(new(researched.Contains, true));
        bool View(BattleResearchGate research)
        {
            var view = arena.Battle.CursorView(research, Player, Aimed(arena, gun), Alien, false)!;
            Assert.Equal(view.NumbersKnown, view.Damage is not null);
            return view.NumbersKnown;
        }
    }

    /// <summary>
    /// What the campaign's own debug mode opens, by the host's queries: the cursor's numbers, the damage of a strike and the inventory's search by category. <c>isArticleAvailable</c> asks for <c>disabledBy</c> without
    /// the debug mode, so an article is closed only once all of it is really researched.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true, "RES_GUN")]
    [InlineData(true, true)]
    [InlineData(true, true, "RES_END")]
    [InlineData(true, false, "RES_END", "RES_OVER")]
    public void TheDebugModeOpensAnArticleButDoesNotCloseIt(bool debug, bool open, params string[] researched)
    {
        var arena = Duel(gun: Rifle + "\ncategories: [CAT_GUNS]", global: """
            research:
              - {name: RES_GUN, cost: 1}
              - {name: RES_END, cost: 1}
              - {name: RES_OVER, cost: 1}
            ufopaedia:
              - {id: GUN, type_id: 4, section: STR_WEAPONS, requires: [RES_GUN], disabledBy: [RES_END, RES_OVER]}
            """, adjust: snapshot => snapshot with { DebugMode = debug, CompletedResearch = [.. snapshot.CompletedResearch, .. researched] });
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToArray()) arena.Battle.RemoveItem(item);
        var gun = GunFor(arena.Battle, arena.Soldier);
        arena.See();
        var host = arena.Campaign.GetQuery<IBattleHostQueries>()!;
        Assert.Equal(open, host.QueryCursor(Player, Aimed(arena, gun), Alien, false)!.NumbersKnown);
        Assert.Equal(open, Assert.Single(host.QueryMeleePreview(Player, arena.Soldier.Id)!).Range is not null);
        Assert.Equal(open ? ["CAT_GUNS"] : [], host.QueryInventory(Player, arena.Soldier.Id)!.Carried.Single(item => item.ItemId == gun.Id).SearchNames);
    }

    [Fact]
    public void TheDamageIsThatOfTheAmmunitionOrOfAWeaponThatIgnoresItsPower()
    {
        // The usual dice go from 0 to twice the power; two dice as well, with a star.
        var (arena, gun, _) = BattleLineOfFireTests.Armed(gun: Rifle + "\npower: 50", clip: "power: 30\ndamageAlter: {RandomType: 6}");
        Assert.Equal(((0, 60), true), Damage(arena, gun));
        (arena, gun, _) = BattleLineOfFireTests.Armed(gun: Rifle + "\npower: 50\nignoreAmmoPower: true", clip: "power: 30\ndamageAlter: {RandomType: 1}");
        Assert.Equal(((0, 100), false), Damage(arena, gun));

        static ((int, int)?, bool) Damage(Arena arena, BattleItem gun)
        {
            var view = arena.Battle.CursorView(BattleResearchGate.Everything, Player, Aimed(arena, gun), Alien, false)!;
            return (view.Damage, view.TwoDice);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheDamageLosesWhatTheWeaponLosesOverTheDistance(bool realistic)
    {
        // Two tiles are free, and each further one takes five. With the realistic accuracy the distance is the gap between the two units (74 of 80 voxels), rounded.
        var (arena, gun, _) = BattleLineOfFireTests.Armed(gun: Rifle, clip: "power: 30\npowerRangeReduction: 5\npowerRangeThreshold: 2\ndamageAlter: {RandomType: 1}");
        arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = realistic };
        arena.See();
        Assert.Equal((0, 2 * (30 - 5 * (5 - 2))), Ask(arena, gun, Alien, false).Damage);
        // Farther than the power reaches there is none left, and not less than none.
        Assert.Equal((0, 0), Ask(arena, gun, new(25, 10, 0), false).Damage);
    }

    [Fact]
    public void ASkillsOwnActionAnswersAlsoForAWeaponOutsideTheHands()
    {
        const string skill = "\nsoldiers:\n  - type: RECRUIT\n    skills: [SKILL_AIM]\nskills:\n  - type: SKILL_AIM\n    targetMode: 9\n    battleType: 1\n    costUse: {time: 7}\n";
        var (arena, gun, _) = BattleLineOfFireTests.Armed(gun: Rifle + "\naccuracySnap: 60\ntuSnap: 20", more: static rules => rules + skill);
        var aim = Aimed(arena, gun) with { Skill = "SKILL_AIM" };
        Assert.NotNull(View(aim));
        Assert.Null(View(aim with { Kind = BattleAimKind.SnapShot }));
        Assert.NotNull(View(aim with { Kind = BattleAimKind.SnapShot, Skill = "" }));
        gun.Slot = "STR_BACK_PACK";
        Assert.NotNull(View(aim));
        Assert.Null(View(aim with { Skill = "" }));

        BattleCursorView? View(BattleCursorAim asked) => arena.Battle.CursorView(BattleResearchGate.Everything, Player, asked, Alien, false);
    }

    [Fact]
    public void ALaunchTellsOnlyWhetherItReaches()
    {
        var (arena, gun, _) = BattleLineOfFireTests.Armed(gun: Rifle + "\nmaxRange: 5");
        var near = Ask(arena, gun, Alien, false, BattleAimKind.Launch);
        Assert.Equal((null, BattleCursorColor.Unchanged, true), (near.Chance, near.Color, near.InRange));
        Assert.False(Ask(arena, gun, new(16, 10, 0), false, BattleAimKind.Launch).InRange);
    }

    [Fact]
    public void TheRealisticTextIsWhiteForASniperAndBrownForAShotThatIsLost()
    {
        const string sniper = "accuracyAimed: 250\ntuAimed: 30\nmaxRange: 5";
        var (arena, gun, _) = BattleLineOfFireTests.Armed(gun: sniper);
        arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = true };
        arena.See();
        Assert.Equal(BattleCursorColor.White, Ask(arena, gun, Alien, false).Color);
        var far = Ask(arena, gun, new(17, 10, 0), false);
        Assert.Equal((0, BattleCursorColor.Brown), (far.Chance, far.Color));
        // The own tile has no text.
        Assert.Null(Ask(arena, gun, arena.Soldier.RequiredPosition, false).Chance);
    }

    [Fact]
    public void TheExposuresColourTellsHowMuchOfTheUnitIsOpen()
    {
        var colors = new HashSet<BattleCursorColor>();
        foreach (var cover in new[] { -1, Post, LowWall, SlabNorth, SlabSouth })
            for (var x = 12; x < 15; x++)
            {
                var (arena, gun, _) = BattleLineOfFireTests.Armed(gun: Rifle);
                if (cover >= 0) arena.Put(x, 10, 0, BattleTilePart.ObjectPart, cover);
                arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = true };
                arena.See();
                arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, true);
                var view = Ask(arena, gun, Alien, true);
                if (view.Exposure is not { } exposure) continue;
                var origin = arena.Battle.Sight().OriginVoxel(new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, Alien));
                var open = arena.Battle.Sight().CheckVoxelExposure(origin, arena.Tile(15, 10), arena.Soldier, null, false);
                Assert.Equal((int)Math.Round(open * 100, MidpointRounding.AwayFromZero), exposure);
                Assert.Equal(open > 0.65 ? BattleCursorColor.Green : open > 0.35 ? BattleCursorColor.Yellow : BattleCursorColor.Red, view.ExposureColor);
                colors.Add(view.ExposureColor);
            }
        Assert.Equal([BattleCursorColor.Green, BattleCursorColor.Yellow, BattleCursorColor.Red], colors.Order());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ForcedFireLooksForTheMiddleOfTheTile(bool realistic)
    {
        // Without sight nothing is left of the accuracy. What stands on the tile is what a shot without Ctrl aims at.
        var differ = 0;
        foreach (var cover in new[] { Post, LowWall, SlabNorth, SlabSouth })
            foreach (var (part, target) in new[] { (BattleTilePart.NorthWall, Wall), (BattleTilePart.WestWall, Wall), (BattleTilePart.ObjectPart, LowWall), (BattleTilePart.Floor, Floor) })
            {
                var (arena, gun, _) = BattleLineOfFireTests.Armed(gun: Rifle + "\ndropoff: 0\nnoLOSAccuracyPenalty: 0");
                arena.Put(12, 10, 0, BattleTilePart.ObjectPart, cover);
                arena.Put(14, 10, 0, part, target);
                arena.Map.SetDiscovered(arena.Tile(14, 10), BattleTilePart.Floor, true, BattleFaction.Player);
                foreach (var allowed in new[] { false, true })
                {
                    arena.Battle.Options = arena.Battle.Options with { RealisticAccuracy = realistic, ForceFire = allowed };
                    BattlePosition at = new(14, 10, 0);
                    if (Seen(false) != Seen(true)) differ++;

                    bool Seen(bool ctrl)
                    {
                        var action = new BattleAimAction(arena.Soldier, BattleActionType.AimedShot, gun, at) { ForceFire = ctrl && allowed };
                        var seen = arena.Battle.Sight().IsTileInLos(action, arena.Tile(14, 10), !realistic);
                        var chance = Ask(arena, gun, at, ctrl).Chance;
                        Assert.Equal(seen, chance > 0);
                        Assert.Equal(chance, arena.Battle.AimView(BattleResearchGate.Everything, Player, arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, at, ctrl)!.HitChance);
                        return seen;
                    }
                }
            }
        Assert.NotEqual(0, differ);
    }

    private static BattleCursorView Ask(Arena arena, BattleItem gun, BattlePosition target, bool ctrl, BattleAimKind kind = BattleAimKind.AimedShot) =>
        arena.Battle.CursorView(BattleResearchGate.Everything, Player, Aimed(arena, gun, kind), target, ctrl)!;

    [Fact]
    public void AStepThatCostsNothingIsAFallUnlessTheUnitFlies()
    {
        foreach (var flies in new[] { false, true })
        {
            // The arena's suit flies.
            var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Rifle, more: rules => flies ? rules : BattleTestSupport.Replaced(rules, "  - type: SUIT\n    movementType: 1\n", "  - type: SUIT\n"));
            arena.Put(10, 10, 1, BattleTilePart.Floor, Floor);
            arena.Battle.SetTile(arena.Soldier, new(10, 10, 1));
            // Who sneaks walks, and so falls with a suit that flies too.
            foreach (var move in new[] { BattleMoveType.Normal, BattleMoveType.Sneak })
            {
                var path = arena.Campaign.GetQuery<IBattleViewQuery>()!.QueryPath(Player, arena.Soldier.Id, new(11, 10, 0), move)!;
                Assert.Equal([(new BattlePosition(11, 10, 1), false), (new(11, 10, 0), !flies || move == BattleMoveType.Sneak)], path.Steps.Select(static step => (step.Position, step.Falls)));
            }
        }
    }

    [Fact]
    public void AMarkShowsWhereXComLastSawAUnitForATurnAndTheColumnWhereTheScannerShowsIt()
    {
        var (arena, _, _) = BattleLineOfFireTests.Armed(gun: Rifle);
        var battles = arena.Campaign.GetQuery<IBattleViewQuery>()!;
        Assert.Equal(-1, arena.Alien.ScannedTurn);
        (arena.Alien.TileLastSpottedBy[0], arena.Alien.TurnsSinceSeenBy[0]) = (arena.Tile(12, 11, 1), 1);
        var height = arena.Alien.HeightOf(arena.Rules);
        Assert.Equal([new(new(12, 11, 1), false, false, false, height)], battles.QueryContacts(Player)!);
        arena.Alien.ScannedTurn = arena.Battle.Turn;
        arena.Alien.Kneeled = true;
        // No height is told of a unit that only a scanner shows, nor its level.
        arena.Battle.SetTile(arena.Alien, new(15, 10, 1));
        Assert.Equal([new(new(12, 11, 1), false, false, true, arena.Alien.HeightOf(arena.Rules)), new(new(15, 10, 0), true, false, true, 0)], battles.QueryContacts(Player)!);
        arena.Alien.TurnsSinceSeenBy[0] = 2;
        arena.Alien.ScannedTurn = arena.Battle.Turn - 1;
        Assert.Empty(battles.QueryContacts(Player)!);
        arena.Alien.TurnsSinceSeenBy[0] = 0;
        foreach (var nowhere in new[] { -1, 0, arena.Map.TileCount })
        {
            arena.Alien.TileLastSpottedBy[0] = nowhere;
            Assert.Empty(battles.QueryContacts(Player)!);
        }
        // Nor one of a unit of X-COM's or one that is out.
        arena.Soldier.ScannedTurn = arena.Alien.ScannedTurn = arena.Battle.Turn;
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        Assert.Empty(battles.QueryContacts(Player)!);
    }
}
