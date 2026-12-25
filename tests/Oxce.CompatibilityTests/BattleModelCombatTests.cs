using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleModelSupport;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The combat of the battlescape client's view model (Phase 7 branch 5 S10): a hand's button opens the action menu (<c>ActionMenuState</c>) with the accuracy and
/// time units of each line, a line starts aiming (the cursor's accuracy from the rules, Ctrl for force fire, the waypoints and launch button of a launcher) or acts at once
/// (a hit, priming), the events of a command are what the screen plays, and the reserve buttons are commands.
/// </summary>
public sealed class BattleModelCombatTests
{
    private const string Nl = "\n";

    private const string Rifle = "costAimed: {time: 30}\ncostSnap: {time: 20}\ncostAuto: {time: 40}\naccuracyAimed: 100\naccuracySnap: 100\naccuracyAuto: 100";

    // ---- the menu ----

    [Fact]
    public void TheHandButtonOpensTheMenuWithEachLinesAccuracyAndTimeUnits()
    {
        var (arena, _, _) = BattleShootingTests.Load();
        var model = ModelOf(arena);
        // The hand buttons set the active hand first; an empty hand with no special weapon that uses it opens no menu and says nothing (handleItemClick of no item).
        model.OpenMenu(false);
        Assert.Null(model.Menu);
        Assert.Equal("", model.Message);
        Assert.Equal("STR_LEFT_HAND", arena.Soldier.ActiveHand);
        model.OpenMenu(true);
        Assert.Equal("STR_RIGHT_HAND", arena.Soldier.ActiveHand);
        var menu = Assert.IsType<BattleAimMenuView>(model.Menu);
        Assert.Equal([BattleAimKind.Throw, BattleAimKind.AutoShot, BattleAimKind.SnapShot, BattleAimKind.AimedShot], menu.Items.Select(static item => item.Kind));
        Assert.Equal([40, 20, 30], menu.Items.Skip(1).Select(static item => item.TimeUnits));
        Assert.All(menu.Items, static item => Assert.True(item.Accuracy > 0));
        model.CancelAim();
        Assert.Null(model.Menu);
        Assert.Null(model.Aiming);
        Assert.True(Pick(model, BattleAimKind.SnapShot));
        Assert.Equal((arena.Soldier.Id, BattleAimKind.SnapShot), (model.SelectedUnitId!.Value, model.Aiming!.Value.Kind));
        // The hand key while aiming cancels the aim and opens no menu (the touch concession).
        model.OpenMenu(true);
        Assert.Null(model.Aiming);
        Assert.Null(model.Menu);
    }

    private const string Fist = "- type: FIST\n    battleType: 3\n    clipSize: 1\n    weight: 1\n    specialIconSprite: 7\n    specialUseEmptyHand: true\n    costThrow: {time: 25}\n    costMelee: {time: 20}\n    accuracyMelee: 100\n    power: 5\n    damageType: 1\n  ";

    /// <summary>The shooting arena with a built-in FIST (a melee special weapon with an icon that uses an empty hand) on the soldier.</summary>
    internal static (Arena Arena, BattleItem Fist) WithFist(bool icon = true, bool emptyHand = true, int battleType = 3, bool show = false, string skills = "")
    {
        var (arena, _, _) = BattleShootingTests.Load(more: FistRules(icon, emptyHand, battleType, show, skills));
        return (arena, AddFist(arena));
    }

    private static Func<string, string> FistRules(bool icon = true, bool emptyHand = true, int battleType = 3, bool show = false, string skills = "", string extraItems = "")
    {
        var text = Fist.Replace("battleType: 3", $"battleType: {battleType}", StringComparison.Ordinal);
        if (!icon) text = text.Replace("    specialIconSprite: 7\n", "", StringComparison.Ordinal);
        if (!emptyHand) text = text.Replace("    specialUseEmptyHand: true\n", "", StringComparison.Ordinal);
        if (show) text = text.Replace("    specialUseEmptyHand: true\n", "    specialUseEmptyHand: true\n    specialUseEmptyHandShow: true\n", StringComparison.Ordinal);
        return rules => BattleTestSupport.Replaced(rules, "- type: GRENADE" + Nl + "    battleType: 4", text + extraItems + "- type: GRENADE" + Nl + "    battleType: 4") + skills;
    }

    private static BattleItem AddFist(Arena arena, string type = "FIST")
    {
        var fist = new BattleItem(arena.Battle.TakeItemId(), type) { OwnerUnitId = arena.Soldier.Id, Slot = "", IsSpecialWeapon = true };
        arena.Battle.AddItem(fist);
        arena.Soldier.SpecialWeaponIds.Add(fist.Id);
        return fist;
    }

    [Fact]
    public void TheSpecialWeaponButtonOpensTheMenuOfTheIconWeaponAndAnEmptyHandOpensTheOneThatUsesIt()
    {
        var (arena, fist) = WithFist();
        var model = ModelOf(arena);
        Assert.Equal((fist.Id, fist.Id), (model.SelectedUnit!.SpecialIconItem!.Value.ItemId, model.SelectedUnit.EmptyHandItem!.Value.ItemId));
        // The button (key Y) opens the menu of the item without setting a hand; the menu lists the throw and the hit.
        arena.Soldier.ActiveHand = "STR_RIGHT_HAND";
        model.OpenSpecialMenu();
        var menu = Assert.IsType<BattleAimMenuView>(model.Menu);
        Assert.Equal(fist.Id, menu.ItemId);
        Assert.Equal([BattleAimKind.Throw, BattleAimKind.Hit], menu.Items.Select(static item => item.Kind));
        Assert.Equal([25, 20], menu.Items.Select(static item => item.TimeUnits));
        Assert.Equal("", model.Message);
        // The menu is the item's: a line starts its aim, which the refresh keeps (the item is no hand's, it is the unit's special weapon).
        Assert.True(model.Choose(BattleAimKind.Throw));
        Assert.Equal((fist.Id, BattleAimKind.Throw), (model.Aiming!.Value.ItemId, model.Aiming.Value.Kind));
        model.Refresh();
        Assert.NotNull(model.Aiming);
        // The button while aiming cancels the aim and opens no menu (the touch concession).
        model.OpenSpecialMenu();
        Assert.Null(model.Aiming);
        Assert.Null(model.Menu);
        // The middle click on the button is the Ufopaedia page, refused by owner; the left click on it opens the menu again.
        model.OpenSpecialMenu(middle: true);
        Assert.Equal((BattleViewModel.UfopaediaCode, true), (model.Message, model.Menu is null));
        model.OpenSpecialMenu();
        Assert.Equal(fist.Id, model.Menu!.ItemId);
        model.CancelAim();
        // The empty left hand (the right one holds the gun) opens the same menu and becomes the active hand; the right hand keeps the gun's.
        model.OpenMenu(false);
        Assert.Equal((fist.Id, "STR_LEFT_HAND"), (model.Menu!.ItemId, arena.Soldier.ActiveHand));
        model.CancelAim();
        model.OpenMenu(true);
        Assert.NotEqual(fist.Id, model.Menu!.ItemId);
    }

    [Fact]
    public void TheSpecialWeaponButtonDoesNothingWithoutAnIconAndAnEmptyHandNeedsAWeaponThatUsesIt()
    {
        // An item with no icon on a soldier whose rules list no skill: no button, the key does nothing, but an empty hand still opens the item that uses it.
        var (arena, fist) = WithFist(icon: false);
        var model = ModelOf(arena);
        Assert.NotNull(arena.Soldier.SoldierId);
        Assert.Null(model.SelectedUnit!.SpecialIconItem);
        Assert.Equal((null, false), (model.SelectedUnit.SpecialIconItem, model.SelectedUnit.HasSkills));
        model.OpenSpecialMenu();
        Assert.Equal(("", true), (model.Message, model.Menu is null));
        model.OpenMenu(false);
        Assert.Equal(fist.Id, model.Menu!.ItemId);
        // An item that does not use an empty hand: the empty hand opens nothing (the icon button still does).
        var (second, other) = WithFist(emptyHand: false);
        var secondModel = ModelOf(second);
        Assert.Null(secondModel.SelectedUnit!.EmptyHandItem);
        secondModel.OpenMenu(false);
        Assert.Null(secondModel.Menu);
        secondModel.OpenSpecialMenu();
        Assert.Equal(other.Id, secondModel.Menu!.ItemId);
    }

    [Fact]
    public void ASoldierWhoseRulesListASkillShowsTheButtonThatFallsBackOnTheSkillsMenu()
    {
        // The reference's skills button shares the key; the fallback opens the skills menu for a soldier who has a skill to use (skillMenuCheck: one that costs time units), and only for one.
        var (arena, _) = WithFist(icon: false, skills: "\nsoldiers:\n  - type: RECRUIT\n    skills: [SKILL_TEST]\nskills:\n  - type: SKILL_TEST\n    costUse: {time: 10}\n");
        var model = ModelOf(arena);
        Assert.Equal((true, null), (model.SelectedUnit!.HasSkills, model.SelectedUnit.SpecialIconItem));
        model.OpenSpecialMenu();
        Assert.Equal(("", true), (model.Message, model.Menu is null));
        Assert.Equal(["SKILL_TEST"], model.SkillMenu!.Items.Select(static item => item.SkillId));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(11)]
    public void AnIconWeaponOfATypeTheButtonDoesNotShowHasNoButtonAndOpensNothing(int battleType)
    {
        // updateUiButton hides the button for none, ammo, grenade, proximity grenade, flare and corpse; an invisible button handles no input.
        var (arena, _) = WithFist(battleType: battleType);
        var model = ModelOf(arena);
        Assert.Null(model.SelectedUnit!.SpecialIconItem);
        Assert.Equal((null, false), (model.SelectedUnit.SpecialIconItem, model.SelectedUnit.HasSkills));
        model.OpenSpecialMenu();
        Assert.Equal(("", true), (model.Message, model.Menu is null));
        Assert.Null(model.Menu);
    }

    [Fact]
    public void TheSpecialButtonWhileALaunchIsAimedTakesBackOnlyTheLastWaypointAndWithAMenuOpenItClosesTheMenuFirst()
    {
        var arena = BattleScenario.Duel(gun: "costAimed: {time: 30}\naccuracyAimed: 100\nwaypoints: 3", clip: "power: 40\ndamageType: 2\ndamageAlter: {RandomType: 3}", more: FistRules());
        arena.Stand(arena.Alien, 15, 10, 6);
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 100, Firing = 100 };
        arena.Soldier.TimeUnits = 100;
        BattleScenario.Shot(arena).Clip.AmmoQuantity = 3;
        var fist = AddFist(arena);
        arena.See();
        arena.Battle.Random = new ScriptedDraws(0);
        var model = ModelOf(arena);
        Pick(model, BattleAimKind.Launch);
        model.Target(12, 12, force: false);
        model.Target(15, 10, force: false);
        Assert.Equal(2, model.Waypoints.Count);
        // The button is btnSpecialClick's cancelCurrentAction: the last waypoint goes and the aim stays.
        model.OpenSpecialMenu();
        Assert.Equal([new BattlePosition(12, 12, 0)], model.Waypoints);
        Assert.NotNull(model.Aiming);
        model.OpenSpecialMenu();
        Assert.Empty(model.Waypoints);
        // With a menu open (no aim) the button closes it and opens the special weapon's menu, as a hand button does (one rule for both).
        model.CancelLast();
        model.OpenMenu(true);
        Assert.NotEqual(fist.Id, model.Menu!.ItemId);
        Assert.True(model.OpenSpecialMenu());
        Assert.Equal(fist.Id, model.Menu!.ItemId);
    }

    [Fact]
    public void AnEmptyHandsItemIsDrawnOnlyWithItsShowFlagWhileTheClickNeedsOnlyTheEmptyHandFlag()
    {
        var (arena, fist) = WithFist();
        var model = ModelOf(arena);
        Assert.Equal((fist.Id, true), (model.SelectedUnit!.EmptyHandItem!.Value.ItemId, model.SelectedUnit.ShownEmptyHandItem is null));
        var (shown, shownFist) = WithFist(show: true);
        var shownModel = ModelOf(shown);
        Assert.Equal(shownFist.Id, shownModel.SelectedUnit!.ShownEmptyHandItem!.Value.ItemId);
    }

    [Fact]
    public void TheEmptyHandsItemFollowsTheTypeOrder()
    {
        var psi = "- type: PSI\n    battleType: 9\n    clipSize: 1\n    weight: 1\n    specialUseEmptyHand: true\n    specialUseEmptyHandShow: true\n  ";
        var (arena, _, _) = BattleShootingTests.Load(more: FistRules(show: true, extraItems: psi));
        // The psi amp is added first, but the melee fist comes before it in the type order.
        var psiAmp = AddFist(arena, "PSI");
        var fist = AddFist(arena);
        var model = ModelOf(arena);
        Assert.Equal((fist.Id, fist.Id), (model.SelectedUnit!.EmptyHandItem!.Value.ItemId, model.SelectedUnit.ShownEmptyHandItem!.Value.ItemId));
        // Without the melee fist the psi amp takes its place.
        arena.Soldier.SpecialWeaponIds.Remove(fist.Id);
        arena.Battle.MarkChanged();
        model.Refresh();
        Assert.Equal(psiAmp.Id, model.SelectedUnit!.ShownEmptyHandItem!.Value.ItemId);
    }

    [Fact]
    public void TheRightClickOnAHandTogglesItForReactionsAndTheMiddleClickIsRefusedByName()
    {
        var (arena, _, _) = BattleShootingTests.Load();
        var model = ModelOf(arena);
        arena.Soldier.ActiveHand = "STR_LEFT_HAND";
        model.OpenMenu(true, 3);
        Assert.Equal(("", "STR_RIGHT_HAND", "STR_RIGHT_HAND"), (model.Message, arena.Soldier.ActiveHand, arena.Soldier.PreferredHandForReactions));
        Assert.Equal("STR_RIGHT_HAND", model.SelectedUnit!.PreferredHandForReactions);
        Assert.Null(model.Menu);
        // Again: the preferred hand is dropped. The left hand with Ctrl: its reactions are disabled, and again: enabled; the preferred flag is dropped only by its own hand.
        model.OpenMenu(true, 3);
        Assert.Equal("", arena.Soldier.PreferredHandForReactions);
        model.OpenMenu(true, 3);
        model.OpenMenu(false, 3, ctrl: true);
        Assert.Equal(("STR_RIGHT_HAND", true, "STR_LEFT_HAND"), (arena.Soldier.PreferredHandForReactions, arena.Soldier.ReactionsDisabledForLeftHand, arena.Soldier.ActiveHand));
        Assert.True(model.SelectedUnit!.LeftHandDisabledForReactions);
        model.OpenMenu(true, 3, ctrl: true);
        Assert.Equal(("", true, true), (arena.Soldier.PreferredHandForReactions, arena.Soldier.ReactionsDisabledForLeftHand, arena.Soldier.ReactionsDisabledForRightHand));
        model.OpenMenu(false, 3, ctrl: true);
        // A plain right click on a disabled hand enables it again and prefers it.
        model.OpenMenu(true, 3);
        Assert.Equal(("STR_RIGHT_HAND", false, false), (arena.Soldier.PreferredHandForReactions, arena.Soldier.ReactionsDisabledForLeftHand, arena.Soldier.ReactionsDisabledForRightHand));
        // The command refuses a unit that is not the side's and the middle click opens no menu.
        Assert.Equal("battle.selection-unit-unknown", Refusal(arena.Campaign.Execute(new ToggleHandForReactions(arena.Alien.Id, true, false))));
        model.OpenMenu(true, 2);
        Assert.Equal((BattleViewModel.UfopaediaCode, true), (model.Message, model.Menu is null));
        // The event carries the unit's flags in the order the fields name them: the left hand disabled by Ctrl, the preferred right hand kept.
        var runtime = new BattleRuntime(arena.Battle, arena.Rules, new ScriptedDraws(0), null);
        var toggled = Assert.IsType<HandForReactionsChanged>(Assert.Single(runtime.Execute(new ToggleHandForReactions(arena.Soldier.Id, false, true)).Events));
        Assert.Equal((arena.Soldier.Id, "STR_RIGHT_HAND", true, false), (toggled.UnitId, toggled.PreferredHand, toggled.LeftDisabled, toggled.RightDisabled));
    }

    [Fact]
    public void AWalkThatDrawsAReactionStopsBeforeTheReactorsShot()
    {
        var arena = BattleWalkTests.Make();
        BattleTestSupport.GunFor(arena.Battle, arena.Alien);
        arena.Soldier.Stats = arena.Soldier.Stats with { Health = 1000 };
        arena.Soldier.Health = 1000;
        var model = ModelOf(arena);
        model.Walk(12, 10, ignoreSpottedEnemies: false);
        var events = model.LastEvents.ToList();
        var stop = events.FindIndex(static raised => raised is UnitWalkEnded { Stop: BattleWalkStop.ReactionFire, Steps: 1 });
        var shot = events.FindIndex(raised => raised is UnitFired fired && fired.UnitId == arena.Alien.Id);
        Assert.True(stop >= 0 && shot > stop, string.Join(" | ", events));
        Assert.Equal(BattleWalkTests.At(11, 10, 0), arena.Soldier.Position);
    }

    [Fact]
    public void AnAimEndsWhenItsWeaponLeavesTheHand()
    {
        var (arena, gun, _) = BattleShootingTests.Load();
        var model = ModelOf(arena);
        Pick(model, BattleAimKind.AimedShot);
        Assert.NotNull(model.Aiming);
        gun.Slot = "STR_BACK_PACK";
        arena.Battle.MarkChanged();
        model.Refresh();
        Assert.Null(model.Aiming);
        Assert.Null(model.Menu);
    }

    [Fact]
    public void AMedikitAScannerAndAMindProbeOpenTheirMenuWithTheirUseLineAndTheAimingOneIsTheProbesOnly()
    {
        foreach (var (type, name) in new[] { (6, "STR_USE_MEDI_KIT"), (7, "STR_USE_SCANNER"), (8, "STR_USE_MIND_PROBE") })
        {
            var (arena, _) = BattleThrowingTests.Load(more: rules => BattleTestSupport.Replaced(rules, "- type: GRENADE" + Nl + "    battleType: 4" + Nl,
                $"- type: GRENADE{Nl}    battleType: {type}{Nl}    costUse: {{time: 10}}{Nl}"));
            var model = ModelOf(arena);
            model.OpenMenu(true);
            Assert.Equal("", model.Message);
            Assert.Contains((BattleAimKind.Use, name), model.Menu!.Items.Select(static item => (item.Kind, item.Name)));
            // Only the mind probe's line takes a target (the aim), the medikit's and the scanner's act at once (BattleModelItemUseTests).
            Assert.Equal(type == 8, model.Menu.UseAims);
        }
    }

    [Fact]
    public void APsiAmpOpensItsLinesAndTheyAllAimAtAUnit()
    {
        const string Amp = "- type: GRENADE\n    battleType: 9\n    costMindControl: {time: 25}\n    costPanic: {time: 20}\n    psiAttackName: STR_PSI_STUFF\n    costUse: {time: 30}\n";
        var (arena, _) = BattleThrowingTests.Load(more: rules => BattleTestSupport.Replaced(rules, "- type: GRENADE" + Nl + "    battleType: 4" + Nl, Amp.Replace("\n", Nl, StringComparison.Ordinal)));
        arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 50 };
        var model = ModelOf(arena);
        model.OpenMenu(true);
        Assert.Contains(BattleAimKind.MindControl, model.Menu!.Items.Select(static item => item.Kind));
        foreach (var kind in new[] { BattleAimKind.MindControl, BattleAimKind.Panic, BattleAimKind.Use })
        {
            model.OpenMenu(true);
            Assert.NotNull(model.Menu);
            var revision = arena.Battle.Revision;
            Assert.True(model.Choose(kind));
            Assert.Equal(kind, model.Aiming!.Value.Kind);
            Assert.Equal(revision, arena.Battle.Revision);
            model.CancelLast();
        }
    }

    // ---- shots ----

    [Fact]
    public void AnAimedShotHasTheCursorsAccuracyThenFiresAndTheEventsTellTheShotAndTheHit()
    {
        var (arena, gun, clip) = BattleShootingTests.Load();
        var model = ModelOf(arena);
        Pick(model, BattleAimKind.AimedShot);
        Assert.Equal(BattleAimKind.AimedShot, model.Aiming!.Value.Kind);
        var aim = AimAt(arena, model, 15, 10);
        Assert.Equal((true, true, true, true, 30), (aim.Usable, aim.CanPay, aim.InRange, aim.HasLineOfFire, aim.TimeUnits));
        Assert.True(aim.Accuracy > 0 && aim.HitChance > 0);
        model.Target(15, 10, force: false);
        // The aim stays after a shot (popState: the cursor stays in targeting mode), so the player can shoot again in the same mode.
        Assert.Equal(BattleAimKind.AimedShot, model.Aiming!.Value.Kind);
        Assert.Equal((70, 11, true), (arena.Soldier.TimeUnits, clip.AmmoQuantity, arena.Alien.Health < 100));
        Assert.Contains(model.LastEvents, raised => raised is UnitFired { Kind: BattleAimKind.AimedShot } fired && fired.UnitId == arena.Soldier.Id);
        Assert.Contains(model.LastEvents, raised => raised is UnitHit hit && hit.UnitId == arena.Alien.Id);
        Assert.Equal(11, gun.AmmoSlots[0] is { } ? clip.AmmoQuantity : -1);
        model.Target(15, 10, force: false);
        Assert.Equal((40, 10), (arena.Soldier.TimeUnits, clip.AmmoQuantity));
    }

    [Fact]
    public void ARefusedShotShowsItsReasonAndTheCursorSaysWhyBeforeAnythingIsSent()
    {
        var (arena, _, clip) = BattleShootingTests.Load();
        arena.Soldier.TimeUnits = 5;
        var model = ModelOf(arena);
        Pick(model, BattleAimKind.AimedShot);
        var aim = AimAt(arena, model, 15, 10);
        Assert.Equal((false, "STR_NOT_ENOUGH_TIME_UNITS"), (aim.CanPay, aim.ShortfallReason));
        var revision = arena.Battle.Revision;
        model.Target(15, 10, force: false);
        // The rules refused: the message is their code, nothing was spent, and the aim stays.
        Assert.StartsWith("battle.", model.Message, StringComparison.Ordinal);
        Assert.Equal((5, 12, revision), (arena.Soldier.TimeUnits, clip.AmmoQuantity, arena.Battle.Revision));
        Assert.Empty(model.LastEvents);
        Assert.Equal(BattleAimKind.AimedShot, model.Aiming!.Value.Kind);
    }

    [Fact]
    public void CtrlFiresAtATileNoUnitIsOnAndAnAutoShotTellsEachShot()
    {
        var (arena, _, clip) = BattleShootingTests.Load();
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        Pick(model, BattleAimKind.AutoShot);
        model.Target(14, 10, force: true);
        Assert.Equal((60, 9), (arena.Soldier.TimeUnits, clip.AmmoQuantity));
        Assert.Equal(3, model.LastEvents.OfType<UnitFired>().Count(static fired => fired.Kind == BattleAimKind.AutoShot));
        // The force fire is the Ctrl key at the click: the command carries it, and a click without Ctrl does not.
        var forced = model.LastEvents.OfType<UnitFired>().First();
        Assert.Equal(BattleAimKind.AutoShot, forced.Kind);
        Assert.True(Assert.IsType<Attack>(sent[^1]).ForceFire);
        Assert.Equal(BattleAimKind.AutoShot, model.Aiming!.Value.Kind);
        model.Target(14, 10, force: false);
        Assert.False(Assert.IsType<Attack>(sent[^1]).ForceFire);
        // The right click cancels an aim.
        model.CancelLast();
        Assert.Null(model.Aiming);
    }

    // ---- throwing, priming, melee, launching ----

    [Fact]
    public void AThrowIsAimedFromTheMenuAndAPrimingLineActsAtOnce()
    {
        var (arena, grenade) = BattleThrowingTests.Load();
        var model = ModelOf(arena);
        model.OpenMenu(true);
        var kinds = model.Menu!.Items.Select(static item => item.Kind).ToList();
        Assert.Contains(BattleAimKind.Throw, kinds);
        model.CancelAim();
        // The priming line acts at once, with the fuse the plus and minus keys set.
        Assert.Contains(BattleAimKind.Prime, kinds);
        model.OpenMenu(true);
        model.PrimeTurns++;
        model.PrimeTurns++;
        Assert.Equal(2, model.PrimeTurns);
        model.Choose(BattleAimKind.Prime);
        Assert.Equal(90, arena.Soldier.TimeUnits);
        Assert.Contains(model.LastEvents, static raised => raised is ItemPrimed { Turns: 2 });
        Pick(model, BattleAimKind.Throw);
        model.Target(15, 10, force: false);
        // A throw that was done ends the aim (popState cancels it).
        Assert.Null(model.Aiming);
        Assert.Contains(model.LastEvents, static raised => raised is UnitFired { Kind: BattleAimKind.Throw });
        Assert.Null(grenade.OwnerUnitId);
    }

    [Fact]
    public void AHitFromTheMenuStrikesAtOnce()
    {
        var arena = BattleMeleeTests.Arm();
        var model = ModelOf(arena);
        Pick(model, BattleAimKind.Hit);
        Assert.Null(model.Aiming);
        Assert.Equal(80, arena.Soldier.TimeUnits);
        Assert.Contains(model.LastEvents, static raised => raised is UnitMeleeAttacked { Hit: true });
        Assert.Contains(model.LastEvents, raised => raised is UnitHit hit && hit.UnitId == arena.Alien.Id);
    }

    [Fact]
    public void AHitChosenWithAltCarriesTheModifier()
    {
        var arena = BattleMeleeTests.Arm();
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        Pick(model, BattleAimKind.Hit, alt: true);
        Assert.True(Assert.IsType<Attack>(sent[^1]).AltPressed);
        Pick(model, BattleAimKind.Hit);
        Assert.False(Assert.IsType<Attack>(sent[^1]).AltPressed);
    }

    [Fact]
    public void ALauncherTakesWaypointsOnClicksTheRightClickRemovesTheLastAndTheLaunchKeyFiresThem()
    {
        var (arena, _, clip) = BattleLaunchTests.Load();
        var model = ModelOf(arena);
        Pick(model, BattleAimKind.Launch);
        model.Target(12, 12, force: false);
        model.Target(15, 10, force: false);
        Assert.Equal(2, model.Waypoints.Count);
        model.CancelLast();
        Assert.Equal([new BattlePosition(12, 12, 0)], model.Waypoints);
        // The launch button with nothing set does nothing; with a waypoint the missile flies.
        model.Target(15, 10, force: false);
        model.Launch();
        Assert.Null(model.Aiming);
        Assert.Equal(2, clip.AmmoQuantity);
        Assert.Contains(model.LastEvents, static raised => raised is UnitFired { Kind: BattleAimKind.Launch });
        Assert.Contains(model.LastEvents, static raised => raised is BattleExploded { Power: 40 });
        Assert.False(model.Launch());
    }

    [Fact]
    public void ALaunchersWaypointsStopAtItsLimitAndARefusedLaunchKeepsThem()
    {
        var (arena, _, clip) = BattleLaunchTests.Load();
        var model = ModelOf(arena);
        Pick(model, BattleAimKind.Launch);
        // The launcher takes three waypoints: a click beyond them is ignored, and the launch flies with the three placed.
        foreach (var x in new[] { 11, 12, 13, 14 }) model.Target(x, 12, force: false);
        Assert.Equal([new BattlePosition(11, 12, 0), new BattlePosition(12, 12, 0), new BattlePosition(13, 12, 0)], model.Waypoints);
        // The rules refuse it (no time units): the aim and its waypoints stay.
        arena.Soldier.TimeUnits = 0;
        arena.Battle.MarkChanged();
        model.Launch();
        Assert.StartsWith("battle.", model.Message, StringComparison.Ordinal);
        Assert.Equal((BattleAimKind.Launch, 3), (model.Aiming!.Value.Kind, model.Waypoints.Count));
        arena.Soldier.TimeUnits = 100;
        arena.Battle.MarkChanged();
        model.Launch();
        Assert.Null(model.Aiming);
        Assert.Equal(2, clip.AmmoQuantity);
    }

    [Fact]
    public void TheLaunchLineChecksTheTimeUnitsBeforeAnyWaypointIsPlaced()
    {
        var (arena, _, clip) = BattleLaunchTests.Load();
        arena.Soldier.TimeUnits = 5;
        var model = ModelOf(arena);
        Pick(model, BattleAimKind.Launch);
        Assert.Null(model.Aiming);
        Assert.StartsWith("battle.", model.Message, StringComparison.Ordinal);
        Assert.Equal(3, clip.AmmoQuantity);
        // With the units back the same line aims.
        arena.Soldier.TimeUnits = 100;
        arena.Battle.MarkChanged();
        model.Refresh();
        Pick(model, BattleAimKind.Launch);
        Assert.Equal(BattleAimKind.Launch, model.Aiming!.Value.Kind);
    }

    [Fact]
    public void CtrlAndShiftStartTheSprayAutoShotWhoseClicksCollectWaypointsAndAnEarlyShiftCtrlFires()
    {
        var (arena, _, clip) = BattleShootingTests.Load(gun: Rifle + "\nsprayWaypoints: 3", distance: 8);
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        Pick(model, BattleAimKind.AutoShot);
        var before = sent.Count;
        model.Target(13, 12, force: true, shift: true);
        Assert.Equal((before, 1), (sent.Count, model.Waypoints.Count));
        // A right click takes the last waypoint, and the spray with it; starting again, the second click with Ctrl and Shift fires early.
        model.CancelLast();
        Assert.Empty(model.Waypoints);
        Assert.NotNull(model.Aiming);
        model.Target(13, 12, force: true, shift: true);
        model.Target(15, 12, force: true, shift: true);
        var attack = Assert.IsType<Attack>(sent[^1]);
        Assert.Equal([new BattlePosition(13, 12, 0), new BattlePosition(15, 12, 0)], attack.SprayWaypoints);
        Assert.Equal(9, clip.AmmoQuantity);
        Assert.Equal(3, model.LastEvents.OfType<UnitFired>().Count(static fired => fired.Kind == BattleAimKind.AutoShot));
        Assert.Empty(model.Waypoints);
        // The third click of a spray with no Shift is a plain forced shot.
        model.Target(15, 12, force: true);
        Assert.Null(Assert.IsType<Attack>(sent[^1]).SprayWaypoints);
    }

    // ---- reaction fire, reserve, wounds, carried units ----

    [Fact]
    public void AReactionToAKneelTellsTheReactorsShotThoughItIsNotOnTurn()
    {
        var arena = BattleReactionFireTests.Make();
        var model = ModelOf(arena);
        model.Kneel();
        Assert.Contains(model.LastEvents, raised => raised is UnitFired fired && fired.UnitId == arena.Alien.Id);
    }

    [Fact]
    public void TheReserveButtonsAreCommandsThatSaveTheReserve()
    {
        var (arena, _, _) = BattleShootingTests.Load();
        var model = ModelOf(arena);
        model.Reserve(BattleReserveKind.AimedShot);
        Assert.Equal((int)BattleActionType.AimedShot, arena.Battle.TimeUnitsReserved);
        Assert.Equal(BattleReserveKind.AimedShot, model.Selection!.TimeUnitReserve);
        model.ToggleKneelReserve();
        Assert.True(arena.Battle.KneelReserved);
        Assert.True(model.Selection!.KneelReserved);
        model.Reserve(BattleReserveKind.None);
        Assert.Equal((int)BattleActionType.None, arena.Battle.TimeUnitsReserved);
        model.ToggleKneelReserve();
        Assert.False(arena.Battle.KneelReserved);
        // The rules refuse a reserve for a unit that is not the side's.
        var refused = arena.Campaign.Execute(new SetTimeUnitReserve(arena.Alien.Id, BattleReserveKind.SnapShot));
        Assert.Equal("battle.selection-unit-unknown", Refusal(refused));
        Assert.Equal((int)BattleActionType.None, arena.Battle.TimeUnitsReserved);
    }

    [Fact]
    public void TheSelectionButtonsEndAnAim()
    {
        var (arena, _, _) = BattleShootingTests.Load();
        var model = ModelOf(arena);
        Pick(model, BattleAimKind.AimedShot);
        // selectNextPlayerUnit's cancelAllActions.
        Assert.True(model.Next());
        Assert.Null(model.Aiming);
        Pick(model, BattleAimKind.AimedShot);
        Assert.True(model.Skip());
        Assert.Null(model.Aiming);
    }

    [Fact]
    public void ALaunchThatStopsKeepsTheAimAndItsWaypointsAndOneThatFlewEndsIt()
    {
        // popState's actionFailed: a launch whose result is set (a later waypoint out of range) leaves the targeting and the waypoints as they were.
        var (arena, _, _) = BattleLaunchTests.Load(gun: "costAimed: {time: 30}\naccuracyAimed: 100\nwaypoints: 3\nmaxRange: 8");
        var model = ModelOf(arena);
        Pick(model, BattleAimKind.Launch);
        Assert.True(model.Target(12, 10, force: false));
        Assert.True(model.Target(25, 10, force: false));
        Assert.True(model.Launch());
        Assert.Contains(model.LastEvents, static @event => @event is UnitAttackStopped { Reason: "STR_OUT_OF_RANGE" });
        Assert.Equal(BattleAimKind.Launch, model.Aiming!.Value.Kind);
        Assert.Equal([new BattlePosition(12, 10, 0), new BattlePosition(25, 10, 0)], model.Waypoints);
        // Within range the missile flies and the launch ends the aim.
        Assert.True(model.CancelLast());
        Assert.True(model.Launch());
        Assert.DoesNotContain(model.LastEvents, static @event => @event is UnitAttackStopped);
        Assert.Null(model.Aiming);
        Assert.Empty(model.Waypoints);
    }

    [Fact]
    public void TheReserveButtonsKeepAnAimInProgressAndALaunchsWaypoints()
    {
        // btnReserveClick only sets the reserve (and refreshes a previewed path): the targeting and its waypoints stay.
        var arena = BattleScenario.Duel(gun: "costAimed: {time: 30}\naccuracyAimed: 100\nwaypoints: 3", clip: "power: 40\ndamageType: 2\ndamageAlter: {RandomType: 3}");
        arena.Stand(arena.Alien, 15, 10, 6);
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 100, Firing = 100 };
        arena.Soldier.TimeUnits = 100;
        arena.See();
        var model = ModelOf(arena);
        Pick(model, BattleAimKind.Launch);
        model.Target(12, 12, force: false);
        model.Reserve(BattleReserveKind.SnapShot);
        Assert.Equal((int)BattleActionType.SnapShot, arena.Battle.TimeUnitsReserved);
        Assert.Equal(BattleAimKind.Launch, model.Aiming!.Value.Kind);
        Assert.Equal([new BattlePosition(12, 12, 0)], model.Waypoints);
        model.ToggleKneelReserve();
        Assert.True(arena.Battle.KneelReserved);
        Assert.Equal(BattleAimKind.Launch, model.Aiming!.Value.Kind);
        Assert.Single(model.Waypoints);
    }

    /// <summary>SavedBattleGame::setNameDisplay: the whole battle's, saved with it, which any player of X-COM's side sets with a live unit in X-COM's turn.</summary>
    [Fact]
    public void TheNamesAreShownForTheWholeBattleByAnyPlayerOfTheSide()
    {
        var (arena, _, _) = BattleShootingTests.Load();
        var runtime = new BattleRuntime(arena.Battle, arena.Rules, new ScriptedDraws(0), null);
        arena.Battle.AddUnit(new BattleUnit(912, BattleFaction.Player, BattleController.Human(1)) { Stats = arena.Soldier.Stats, Health = 10, ArmorId = arena.Soldier.ArmorId });
        var revision = arena.Battle.Revision;
        Assert.Equal(new NameDisplayChanged(912, true), Assert.Single(runtime.Execute(new SetNameDisplay(912, true)).Events));
        Assert.True(arena.Battle.NameDisplay && arena.Battle.Overview(BattleViewer.LocalPlayer).NamesShown && arena.Battle.Capture().NameDisplay && arena.Battle.Revision > revision);
        foreach (var refused in new[] { arena.Alien.Id, 9999 })
            Assert.Equal("battle.selection-unit-unknown", Assert.IsType<CampaignActionBlocked>(Assert.Single(runtime.Execute(new SetNameDisplay(refused, false)).Events)).Code);
        arena.Battle.Side = BattleFaction.Hostile;
        Assert.IsType<CampaignActionBlocked>(Assert.Single(runtime.Execute(new SetNameDisplay(arena.Alien.Id, false)).Events));
        Assert.IsType<CampaignActionBlocked>(Assert.Single(runtime.Execute(new SetNameDisplay(912, false)).Events));
        Assert.True(arena.Battle.NameDisplay);
    }

    [Fact]
    public void AReserveFromAUnitThatIsNotTheWritingSlotChangesNothingAndTheKneelReserveReportsItsState()
    {
        var (arena, _, _) = BattleShootingTests.Load();
        var runtime = new BattleRuntime(arena.Battle, arena.Rules, new ScriptedDraws(0), null);
        arena.Battle.AddUnit(new BattleUnit(912, BattleFaction.Player, BattleController.Human(1)) { Stats = arena.Soldier.Stats, Health = 10, ArmorId = arena.Soldier.ArmorId });
        var revision = arena.Battle.Revision;
        var other = Assert.IsType<TimeUnitReserveChanged>(Assert.Single(runtime.Execute(new SetTimeUnitReserve(912, BattleReserveKind.SnapShot)).Events));
        // The command succeeds and reports it wrote nothing (ADR 0039): the saved battle is as it was.
        Assert.Equal((false, (int)BattleActionType.None), (other.Saved, arena.Battle.TimeUnitsReserved));
        Assert.False(Assert.IsType<TimeUnitReserveChanged>(Assert.Single(runtime.Execute(new ToggleKneelReserve(912)).Events)).Saved);
        Assert.False(arena.Battle.KneelReserved);
        Assert.Equal(revision, arena.Battle.Revision);
        var kneel = Assert.IsType<TimeUnitReserveChanged>(Assert.Single(runtime.Execute(new ToggleKneelReserve(arena.Soldier.Id)).Events));
        Assert.Equal((true, true, BattleReserveKind.None), (kneel.Saved, kneel.KneelReserved, kneel.Kind));
    }

    [Fact]
    public void AReserveNeedsNoLiveSelectedUnitOnlyAUnitOfTheSendingSide()
    {
        var (arena, _, _) = BattleShootingTests.Load();
        var model = ModelOf(arena);
        // The selected unit was knocked out by a reaction: the reference still sets the reserve (allowButtons asks for the side only).
        arena.Soldier.Status = BattleUnitStatus.Unconscious;
        arena.Battle.MarkChanged();
        model.Reserve(BattleReserveKind.SnapShot);
        Assert.Equal((int)BattleActionType.SnapShot, arena.Battle.TimeUnitsReserved);
        Assert.Equal(string.Empty, model.Message);
        Assert.True(model.ToggleKneelReserve());
        Assert.True(arena.Battle.KneelReserved);
        // A unit of another side is still refused.
        Assert.Equal("battle.selection-unit-unknown", Refusal(arena.Campaign.Execute(new SetTimeUnitReserve(arena.Alien.Id, BattleReserveKind.None))));
    }

    [Fact]
    public void TheCommandReportsWhetherItWroteTheSavedReserveAndTheModelHasTheWounds()
    {
        var (arena, _, _) = BattleShootingTests.Load();
        var result = arena.Campaign.Execute(new SetTimeUnitReserve(arena.Soldier.Id, BattleReserveKind.SnapShot));
        var changed = Assert.IsType<TimeUnitReserveChanged>(Assert.Single(result.Events));
        Assert.Equal((BattleReserveKind.SnapShot, false, true), (changed.Kind, changed.KneelReserved, changed.Saved));
        arena.Soldier.FatalWounds[0] = 2;
        var model = ModelOf(arena);
        Assert.Equal(2, model.SelectedUnit!.FatalWounds);
    }

    [Fact]
    public void ACarriedUnitsWhereaboutsAreItsCarriersAndALyingOnesWhereItLies()
    {
        var (arena, _, _) = BattleShootingTests.Load();
        var model = ModelOf(arena);
        var lying = arena.Alien.Position!.Value;
        arena.Battle.SetTile(arena.Alien, new BattlePosition(0, 0, 0));
        arena.Map.SetUnitAt(arena.Tile(0, 0), null);
        arena.Alien.Position = null;
        arena.Alien.SavedPosition = lying;
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        var body = arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "CORPSE") { CorpseUnitId = arena.Alien.Id }, lying);
        arena.Soldier.Stats = arena.Soldier.Stats with { Health = 100 };
        arena.Battle.MarkChanged();
        model.Refresh();
        Assert.Equal(lying, Whereabouts());
        // Picked up, it is carried.
        body.Tile = null;
        body.OwnerUnitId = arena.Soldier.Id;
        body.Slot = "STR_BACK_PACK";
        arena.Battle.MarkChanged();
        model.Refresh();
        Assert.Equal(arena.Soldier.Position, Whereabouts());
        // A viewer is told the carrier's tile only when it sees the carrier: the alien's side has not spotted the soldier that carries its unit.
        var hostile = new BattleViewer(BattleFaction.Hostile);
        arena.Battle.SetSpotted(arena.Soldier, BattleFaction.Hostile, false);
        Assert.Null(arena.Battle.Overview(hostile).Units.First(unit => unit.Id == arena.Alien.Id).Whereabouts);
        arena.Battle.SetSpotted(arena.Soldier, BattleFaction.Hostile, true);
        Assert.Equal(arena.Soldier.Position, arena.Battle.Overview(hostile).Units.First(unit => unit.Id == arena.Alien.Id).Whereabouts);

        BattlePosition? Whereabouts() => model.Overview!.Units.First(unit => unit.Id == arena.Alien.Id).Whereabouts;
    }
}
