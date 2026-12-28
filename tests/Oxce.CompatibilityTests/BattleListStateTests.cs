using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 4 S14: <see cref="TurnDiaryState"/>, <see cref="NoExperienceState"/> and <see cref="ExperienceOverviewState"/> (<c>src/Battlescape</c>), and the host's queries behind the battlescape's keys:
/// the soldiers' experience and the damage of a strike (<c>BattlescapeState::getMeleeDamagePreview</c>).
/// </summary>
public sealed class BattleListStateTests
{
    private static readonly BattleViewer Player = BattleViewer.LocalPlayer;

    private static ScreenContext Context => ScreenHarness.BattleLayer();

    private static BattleSoldierExperience Soldier(int id, string name, bool nothing = false) => new(id, name, new BattlePosition(id, 2, 0), true, nothing);

    // ---- the windows ----

    [Fact]
    public void TheDiaryHasTheLogAndItsFormerLinesTheLastFirst()
    {
        var log = new HitLog(static key => key);
        log.BeginTurn("");
        log.ChooseWeapon("Rifle");
        log.BeginTurn("Fire\nand smoke");
        log.ChooseWeapon("Rifle");
        var arena = Duel();
        log.Hear(new ReactionFireBegan(arena.Alien.Id, arena.Soldier.Id), new BattlePresentationModel(Player, arena.Campaign.GetQuery<IBattleQuery>()!.QueryBattle(Player)!, [], []));
        log.ChooseWeapon("Pistol");
        var state = new TurnDiaryState(Context, log, 0);
        Assert.Equal(["Pistol  ", "STR_HIT_LOG_REACTION_FIRE  ", "Rifle  ", "Fire and smoke"], Enumerable.Range(0, state.List.TextRowCount).Select(row => state.List.GetCellText(row, 0)));
        AssertListWindow(state, "STR_HIT_LOG");
    }

    [Fact]
    public void TheSoldiersWithoutExperienceAreListedInTheirOrder()
    {
        var state = new NoExperienceState(Context, new(true, [Soldier(1, "Ann", nothing: true), Soldier(2, "Bob"), Soldier(3, "Cid", nothing: true)]), 0);
        Assert.Equal(["Ann", "Cid"], Enumerable.Range(0, state.List.TextRowCount).Select(row => state.List.GetCellText(row, 0)));
        AssertListWindow(state, "STR_NO_EXPERIENCE_YET");
    }

    private static void AssertListWindow(BattleListWindow state, string title)
    {
        Assert.Equal(new Surface[] { state.Window, state.Title, state.Cancel, state.List }, state.Surfaces);
        Assert.Equal([(52, 20, 216, 160), (57, 32, 206, 17), (90, 156, 140, 16), (65, 52, 180, 96)], state.Surfaces.Select(static surface => (surface.X, surface.Y, surface.Width, surface.Height)));
        Assert.Equal((title, "STR_CANCEL_UC", false, WindowPopup.Both), (state.Title.Content, state.Cancel.Content, state.IsScreen, state.Window.Popup));
        Assert.All(state.Surfaces.OfType<Text>(), static text => Assert.True(text.HighContrast));
        // Every second row has the other colour.
        Assert.Equal((state.List.Color, state.List.SecondaryColor), (state.List.Cell(0, 0).Color, state.List.Cell(1, 0).Color));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheOverviewHasAColumnForEachValueAndForManaWhereItIsTrained(bool mana)
    {
        var state = new ExperienceOverviewState(Context, new(mana, [Soldier(1, "Ann") with { Bravery = 1, Reactions = 2, Firing = 3, Throwing = 4, PsiSkill = 5, PsiStrength = 6, Melee = 7, Mana = 8 }, Soldier(2, "Bob")]), 0, static _ => true);
        Assert.Equal(new Surface[] { state.Window, state.Ok, state.NameHeader, state.Title, state.List }.Concat(state.Headers), state.Surfaces);
        Assert.Equal([(0, 0, 320, 200), (80, 174, 160, 16), (10, 40, 100, 10), (10, 13, 300, 17), (8, 52, 286, 112), .. Enumerable.Range(0, 8).Select(static column => (117 + 21 * column, 40, 18, 10))],
            state.Surfaces.Select(static surface => (surface.X, surface.Y, surface.Width, surface.Height)));
        Assert.All(state.Surfaces.OfType<Text>(), static text => Assert.True(text.HighContrast));
        Assert.Equal(("STR_EXPERIENCE_OVERVIEW", "STR_NAME", "STR_OK", false), (state.Title.Content, state.NameHeader.Content, state.Ok.Content, state.IsScreen));
        Assert.Equal(["STR_BRAVERY_ABBREVIATION", "STR_REACTIONS_ABBREVIATION", "STR_FIRING_ACCURACY_ABBREVIATION", "STR_THROWING_ACCURACY_ABBREVIATION", "STR_PSIONIC_SKILL_ABBREVIATION",
            "STR_PSIONIC_STRENGTH_ABBREVIATION", "STR_MELEE_ACCURACY_ABBREVIATION", mana ? "STR_MANA_ABBREVIATION" : ""], state.Headers.Select(static header => header.Content));
        Assert.Equal(["Ann", "1", "2", "3", "4", "5", "6", "7", mana ? "8" : "", ""], Row(0));
        Assert.Equal(["Bob", "0", "0", "0", "0", "0", "0", "0", mana ? "0" : "", ""], Row(1));
        // What is not zero has the other colour.
        Assert.Equal((state.List.Color, state.List.SecondaryColor, state.List.Color), (state.List.Cell(0, 0).Color, state.List.Cell(0, 7).Color, state.List.Cell(1, 7).Color));

        IEnumerable<string> Row(int row) => Enumerable.Range(0, 10).Select(column => state.List.GetCellText(row, column));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AClickOnASoldierClosesTheOverviewWhenTheBattlescapeGoesToIt(bool taken)
    {
        var context = Context;
        var asked = new List<int>();
        var state = new ExperienceOverviewState(context, new(false, [Soldier(1, "Ann"), Soldier(2, "Bob")]), 0, soldier =>
        {
            asked.Add(soldier.UnitId);
            return taken;
        });
        var screens = new BattleScreens(context);
        context.Screens!.Push(state);
        var (x, y) = (state.List.X + 20, state.List.GetRowY(1) + 2);
        var press = ScreenHarness.LayerPress(context, x, y);
        screens.HandleInput(GameInputEvent.PointerMotion(0, 0, press.X, press.Y, 1, 1, 0));
        ScreenHarness.LayerClick(screens, x, y);
        Assert.Equal([2], asked);
        Assert.Equal(!taken, ReferenceEquals(state, context.Screens.States is [.., var top] ? top : null));
    }

    // ---- the soldiers' experience ----

    private static BattleExperienceView Experience(Arena arena) => arena.Campaign.GetQuery<IBattleHostQueries>()!.QueryExperience(Player)!;

    /// <summary>A deliberate difference (ADR 0056): the reference tells the place of a soldier under the aliens' mind control also while nobody of X-COM's sees it.</summary>
    [Theory]
    [InlineData(BattleUnitStatus.Standing)]
    [InlineData(BattleUnitStatus.Unconscious)]
    [InlineData(BattleUnitStatus.Dead)]
    public void TheHostTellsThePlaceOfAHeldSoldierOnlyWhileXcomSeesIt(BattleUnitStatus status)
    {
        var arena = Duel();
        var held = BattleAbortTests.Xcom(arena, 50, 12, 12, soldierId: arena.Soldier.SoldierId);
        (held.Faction, held.Status) = (BattleFaction.Hostile, status);
        foreach (var seen in new[] { false, true })
        {
            arena.Battle.SetSpotted(held, BattleFaction.Player, seen);
            var view = Experience(arena);
            // It is told of all the same, but for its place.
            var place = status == BattleUnitStatus.Dead ? Assert.Single(view.Lost).Position : Assert.Single(view.Soldiers, soldier => soldier.UnitId == held.Id).Position;
            Assert.Equal(seen ? held.Position : null, place);
        }
        held.Faction = BattleFaction.Player;
        arena.Battle.SetSpotted(held, BattleFaction.Player, false);
        Assert.Contains(held.Position, Experience(arena).Soldiers.Select(static soldier => soldier.Position).Concat(Experience(arena).Lost.Select(static lost => lost.Position)));
    }

    [Fact]
    public void TheHostTellsWhatEachSoldierHasLearnedAndToXcomAlone()
    {
        var arena = Duel();
        var second = BattleAbortTests.Xcom(arena, 50, 12, 12, soldierId: arena.Soldier.SoldierId);
        // Neither a unit that is no soldier nor one of another side.
        _ = BattleAbortTests.Xcom(arena, 51, 13, 12);
        arena.Soldier.Experience = new() { Bravery = 1, Reactions = 2, Firing = 3, Throwing = 4, PsiSkill = 5, PsiStrength = 6, Melee = 7, Mana = 8 };
        var view = Experience(arena);
        Assert.Equal([arena.Soldier.Id, second.Id], view.Soldiers.Select(static soldier => soldier.UnitId));
        var first = view.Soldiers[0];
        Assert.Equal((1, 2, 3, 4, 5, 6, 7, 8), (first.Bravery, first.Reactions, first.Firing, first.Throwing, first.PsiSkill, first.PsiStrength, first.Melee, first.Mana));
        Assert.Equal((arena.Soldier.Position, true, false), (first.Position, first.Selectable, first.NothingYet));
        Assert.Equal((second.Position, true, true), (view.Soldiers[1].Position, view.Soldiers[1].Selectable, view.Soldiers[1].NothingYet));
        var queries = arena.Campaign.GetQuery<IBattleHostQueries>()!;
        Assert.Null(queries.QueryExperience(new BattleViewer(BattleFaction.Hostile)));
        Assert.Throws<ArgumentOutOfRangeException>(() => queries.QueryExperience(new BattleViewer((BattleFaction)9)));

        // One that is out can be learned from, but neither selected nor said to have nothing; the dead and those that left are not there.
        second.Status = BattleUnitStatus.Unconscious;
        Assert.Equal((false, false), (Experience(arena).Soldiers[1].Selectable, Experience(arena).Soldiers[1].NothingYet));
        Assert.Empty(Experience(arena).Lost);
        foreach (var status in new[] { BattleUnitStatus.Dead, BattleUnitStatus.IgnoreMe })
        {
            second.Status = status;
            Assert.Single(Experience(arena).Soldiers);
            Assert.Equal((second.Id, second.Position), Assert.Single(Experience(arena).Lost));
        }
        // Under another side's control it still has nothing, and cannot be selected.
        second.Status = BattleUnitStatus.Standing;
        second.Faction = BattleFaction.Hostile;
        Assert.Equal((false, true), (Experience(arena).Soldiers[1].Selectable, Experience(arena).Soldiers[1].NothingYet));
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData("constants:\n  extendedExperienceAwardSystem: true", true, false)]
    [InlineData("mana: {enabled: true, trainingPrimary: true}", false, true)]
    [InlineData("mana: {enabled: true}", false, false)]
    [InlineData("mana: {trainingPrimary: true}", false, false)]
    public void ThrowingCountsWithTheExtendedAwardsAndManaIsToldWhereItIsTrained(string global, bool throwing, bool mana)
    {
        var arena = Duel(global: global);
        arena.Soldier.Experience = new() { Throwing = 1 };
        var view = Experience(arena);
        Assert.Equal((!throwing, mana), (view.Soldiers[0].NothingYet, view.TellsMana));
        // Mana that was used counts in any mod.
        arena.Soldier.Experience = new() { Mana = 1 };
        Assert.False(Experience(arena).Soldiers[0].NothingYet);
    }

    // ---- the damage of a strike ----

    private static BattleMeleePreview[]? Preview(Arena arena, int? unit = null, params string[] researched) =>
        arena.Battle.MeleePreview(new BattleResearchGate(researched.Contains, false), Player, unit ?? arena.Soldier.Id)?.ToArray();

    private static void Know(Arena arena) => typeof(CampaignState).GetProperty(nameof(CampaignState.MonthsPassed))!.SetValue(arena.Campaign, -1);

    [Fact]
    public void AWeaponIsKnownByItsOwnArticleAlone()
    {
        const string articles = "\nresearch:\n  - {name: RES_FIST, cost: 1}\nufopaedia:\n  - {id: FIST, type_id: 4, section: STR_WEAPONS, requires: [RES_FIST]}\n";
        var (arena, _) = BattleModelCombatTests.WithFist(skills: articles);
        // The gun has no article, which the cursor's numbers would take for known.
        Assert.Equal([new("GUN", null, false), new("FIST", null, false)], Preview(arena)!);
        Assert.Equal([new("GUN", null, false), new("FIST", (0, 10), false)], Preview(arena, null, "RES_FIST")!);
        // The debug mode opens every article, but the gun has none.
        Assert.Equal([new("GUN", null, false), new("FIST", (0, 10), false)], arena.Battle.MeleePreview(new BattleResearchGate(static _ => false, true), Player, arena.Soldier.Id)!);
        Know(arena);
        Assert.Equal([new("GUN", (0, 0), false), new("FIST", (0, 10), false)], Preview(arena)!);
    }

    [Fact]
    public void TheHandsComeLeftBeforeRightAndAButtUsesItsOwnPowerAndDamage()
    {
        var (arena, gun, _) = BattleShootingTests.Load(more: static rules => BattleTestSupport.Replaced(rules, "- type: GUN\n    battleType: 1", "- type: GUN\n    meleePower: 20\n    meleeAlter: {RandomType: 6}\n    battleType: 1"));
        Know(arena);
        var ranges = Assert.Single(Preview(arena)!);
        Assert.Equal(("GUN", true), (ranges.ItemType, ranges.TwoDice));
        Assert.Equal((0, 40), ranges.Range);
        var club = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Soldier.Id, Slot = gun.Slot == "STR_RIGHT_HAND" ? "STR_LEFT_HAND" : "STR_RIGHT_HAND" };
        arena.Battle.AddItem(club);
        Assert.Equal(gun.Slot == "STR_RIGHT_HAND" ? ["GRENADE", "GUN"] : ["GUN", "GRENADE"], Preview(arena)!.Select(static weapon => weapon.ItemType));
    }

    /// <summary>BattleActionAttack::GetBeforeShoot(BA_HIT): the bonus gets what the hit feeds on, the weapon itself or its clip, and not what a shot does.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheBonusOfAStrikeReadsTheAmmunitionOfTheHit(bool fromClip)
    {
        var (arena, gun, clip) = BattleShootingTests.Load(gun: $"meleePower: 1\nmeleeAlter: {{RandomType: 3}}\nmeleeBonus: \"ammo.getId bonus; return bonus;\"\nconfAimed: {{ammoSlot: 0}}\nconfMelee: {{ammoSlot: {(fromClip ? 0 : -1)}}}");
        Know(arena);
        Assert.NotEqual(gun.Id, clip.Id);
        var id = (fromClip ? clip : gun).Id;
        Assert.Equal((id, id), Assert.Single(Preview(arena)!).Range);
    }

    [Theory]
    [InlineData(true, true, 1)]
    [InlineData(true, false, 1)]
    [InlineData(false, true, 1)]
    [InlineData(false, false, 0)]
    public void ASpecialWeaponIsShownOnceByItsButtonOrTheEmptyHand(bool icon, bool emptyHand, int count)
    {
        var (arena, _) = BattleModelCombatTests.WithFist(icon, emptyHand);
        Assert.Equal(count, Preview(arena)!.Count(static weapon => weapon.ItemType == "FIST"));
        // Also a grenade, for which the button is not shown and which an empty hand does not use.
        (arena, _) = BattleModelCombatTests.WithFist(icon, emptyHand, battleType: 4);
        Assert.Equal(icon ? 1 : 0, Preview(arena)!.Count(static weapon => weapon.ItemType == "FIST"));
    }

    [Fact]
    public void ThePreviewIsForTheViewersUnitOnTurnAndChangesNothing()
    {
        var (arena, _) = BattleModelCombatTests.WithFist();
        Know(arena);
        var (random, revision) = (arena.Campaign.Random.State, arena.Battle.Changes);
        Assert.NotNull(Preview(arena));
        Assert.Equal((random, revision), (arena.Campaign.Random.State, arena.Battle.Changes));
        Assert.Null(Preview(arena, arena.Alien.Id));
        Assert.Null(Preview(arena, 12345));
    }
}
