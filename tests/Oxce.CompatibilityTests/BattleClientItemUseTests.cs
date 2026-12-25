using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleClientCombatTests;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S27 (the client's psi, item uses and skills): the psi button and the psi lines aim at a unit, a medikit's use line opens the medikit screen on the unit the rules chose
/// and its buttons are commands, a scanner opens its view and a mind probe its page, and the skills button opens the skill menu whose choice aims the skill's action with the skill named in
/// the attack. The client decides nothing: each test reads what the rules answered.
/// </summary>
public sealed class BattleClientItemUseTests
{
    private const string Nl = "\n";

    private const string Medikit = "- type: GRENADE\n    battleType: 6\n    costUse: {time: 10}\n    heal: 3\n    stimulant: 2\n    painKiller: 2\n    medikitTargetSelf: true\n";
    private const string Scanner = "- type: GRENADE\n    battleType: 7\n    costUse: {time: 8}\n";
    private const string Probe = "- type: GRENADE\n    battleType: 8\n    costUse: {time: 12}\n";
    internal const string Amp = "- type: GRENADE\n    battleType: 9\n    costMindControl: {time: 25}\n    costPanic: {time: 20}\n    accuracyMindControl: 30\n    accuracyPanic: 30\n    psiAttackName: STR_PSI_STUFF\n    costUse: {time: 30}\n";

    private const string Rifle = "costAimed: {time: 30}\ncostSnap: {time: 20}\ncostAuto: {time: 40}\naccuracyAimed: 100\naccuracySnap: 100\naccuracyAuto: 100";

    internal static (Arena Arena, BattleItem Held) Holding(string item)
    {
        var (arena, held) = BattleThrowingTests.Load(more: rules => BattleTestSupport.Replaced(rules, "- type: GRENADE" + Nl + "    battleType: 4" + Nl, item.Replace("\n", Nl, StringComparison.Ordinal)));
        arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 50 };
        arena.Soldier.SoldierPsiSkill = 50;
        return (arena, held);
    }

    /// <summary>The commands the client sent, without the selection and the active hand the setup and the hand key send.</summary>
    private static List<ICampaignCommand> Of(List<ICampaignCommand> sent) => [.. sent.Where(static command => command is not (SelectUnit or SetActiveHand))];

    private static GameInputEvent ClickOn(BattlescapeClient screen, int x, int y) =>
        GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x * screen.TileSize + 1, y * screen.TileSize + 1, 1, 1);

    [Fact]
    public void AMedikitsUseLineOpensTheMedikitScreenOnTheUnitTheRulesChoseAndItsButtonsAreCommands()
    {
        var (arena, held) = Holding(Medikit);
        (held.HealQuantity, held.StimulantQuantity, held.PainKillerQuantity) = (3, 2, 2);
        var sent = new List<ICampaignCommand>();
        var (context, _, model) = ClientOf(arena, sent);
        Pick(context, model, BattleAimKind.Use);
        var screen = Assert.IsType<BattleMedikitScreen>(context.Screens.Top);
        Assert.Equal((arena.Soldier.Id, 3, 2, 2), (screen.View.TargetUnitId, screen.View.HealUses, screen.View.StimulantUses, screen.View.PainKillerUses));
        Assert.Equal(arena.Soldier.Health, screen.View.Health);
        Assert.IsType<Attack>(Assert.Single(Of(sent)));
        sent.Clear();
        // The painkiller key sends the use; the answer's view has one use less.
        Press(context, 'p');
        Assert.Equal(new UseMedikit(arena.Soldier.Id, held.Id, BattleMedikitAction.PainKiller), Assert.Single(Of(sent)));
        Assert.Equal(1, screen.View.PainKillerUses);
        // A body part's heal names it (the keys 1 to 6 are head, torso, right arm, left arm, right leg, left leg).
        sent.Clear();
        Press(context, '3');
        Assert.Equal(new UseMedikit(arena.Soldier.Id, held.Id, BattleMedikitAction.Heal, 2), Assert.Single(Of(sent)));
        Assert.Equal(2, screen.View.HealUses);
        // The stimulants run out: the third use is the rules' refusal, shown on the screen, and changes nothing.
        Press(context, 's');
        Press(context, 's');
        var timeUnits = arena.Soldier.TimeUnits;
        Press(context, 's');
        // MedikitState returns silently for a use with none left, and the screen stays.
        Assert.Equal("", screen.Message);
        Assert.Equal((0, timeUnits), (screen.View.StimulantUses, arena.Soldier.TimeUnits));
        Assert.Same(screen, context.Screens.Top);
        Press(context, '\u001b');
        Assert.IsType<BattlescapeClient>(context.Screens.Top);
    }

    [Fact]
    public void AMedikitWithNoOneToUseItOnShowsTheRulesRefusalAndOpensNoScreen()
    {
        var (arena, _) = Holding(Medikit.Replace("    medikitTargetSelf: true\n", "", StringComparison.Ordinal));
        var (context, screen, model) = ClientOf(arena);
        Pick(context, model, BattleAimKind.Use);
        Assert.Same(screen, context.Screens.Top);
        Assert.NotEqual("", screen.Message);
    }

    [Fact]
    public void AScannersUseLineOpensItsViewAroundTheUserAndAnyKeyClosesIt()
    {
        var (arena, held) = Holding(Scanner);
        var (context, _, model) = ClientOf(arena);
        Pick(context, model, BattleAimKind.Use);
        var screen = Assert.IsType<BattleScannerScreen>(context.Screens.Top);
        Assert.Equal((arena.Soldier.Id, held.Id, arena.Soldier.Direction), (screen.Scan.UnitId, screen.Scan.ItemId, screen.Scan.Direction));
        var origin = arena.Soldier.Position!.Value;
        Assert.Equal(origin, screen.Origin);
        // The view is 19 by 19 tiles around the user: the middle is the user's tile and a blip beyond nine tiles has no cell.
        Assert.Equal((9, 9), screen.CellOf(new BattleScanBlip(origin, 1)));
        Assert.Equal((12, 7), screen.CellOf(new BattleScanBlip(origin with { X = origin.X + 3, Y = origin.Y - 2 }, 3)));
        Assert.Null(screen.CellOf(new BattleScanBlip(origin with { X = origin.X + 10 }, 1)));
        Press(context, 'x');
        Assert.IsType<BattlescapeClient>(context.Screens.Top);
    }

    // MedikitState, ScannerState and UnitInfoState with maximizeInfoScreens: 320x200 while they are open.
    [Theory]
    [InlineData(Medikit, true, 320)]
    [InlineData(Scanner, true, 320)]
    [InlineData(Probe, true, 320)]
    [InlineData(Medikit, false, 640)]
    public void AnItemsScreenIsShownAtTheOriginalBaseResolutionWithTheMaximizeOption(string item, bool maximize, int width)
    {
        var (arena, _) = Holding(item);
        var (context, screen, model) = ClientOf(arena);
        var display = context.Layer.Display!;
        display.Settings = display.Settings with { MaximizeInfoScreens = maximize, BattlescapeScale = (int)DisplayScaleType.Scale2X };
        display.UpdateBattlescapeScale(change: true);
        display.ResetDisplay();
        Pick(context, model, BattleAimKind.Use);
        if (item == Probe) context.Screens.HandleInput(ClickOn(screen, arena.Alien.Position!.Value.X, arena.Alien.Position.Value.Y));
        Assert.NotSame(screen, context.Screens.Top);
        Assert.Equal(width, context.Layer.BaseWidth);
        Press(context, '\u001b');
        Assert.Same(screen, context.Screens.Top);
        Assert.Equal((640, 400), (context.Layer.BaseWidth, context.Layer.BaseHeight));
    }

    [Fact]
    public void AMindProbesUseLineAimsAtAUnitAndTheClickShowsItsPage()
    {
        var (arena, held) = Holding(Probe);
        var sent = new List<ICampaignCommand>();
        var (context, screen, model) = ClientOf(arena, sent);
        Pick(context, model, BattleAimKind.Use);
        // The probe takes a target: it aims, no command went out and no screen opened.
        Assert.Equal((held.Id, BattleAimKind.Use), model.Aiming);
        Assert.Empty(Of(sent));
        Assert.Same(screen, context.Screens.Top);
        var alien = arena.Alien.Position!.Value;
        context.Screens.HandleInput(ClickOn(screen, alien.X, alien.Y));
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.Use, held.Id, alien), (attack.Kind, attack.ItemId, attack.Target));
        // primaryAction pushes the page and cancels the current action: the aim is over.
        Assert.Null(model.Aiming);
        var page = Assert.IsType<BattleMindProbeScreen>(context.Screens.Top);
        Assert.Equal((arena.Alien.Id, BattleFaction.Hostile), (page.Probe.UnitId, page.Probe.Faction));
        Assert.Contains(page.Lines, static line => line.Contains("STR_TIME_UNITS", StringComparison.Ordinal));
        Press(context, 'x');
        Assert.Same(screen, context.Screens.Top);
    }

    [Fact]
    public void ThePsiButtonAimsTheSpecialAmpsPanicAndTheClickSendsThePsiAttackThatIsReplayed()
    {
        var (arena, _) = Holding(Amp);
        var special = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Soldier.Id, Slot = "", IsSpecialWeapon = true };
        arena.Battle.AddItem(special);
        arena.Soldier.SpecialWeaponIds.Add(special.Id);
        var sent = new List<ICampaignCommand>();
        var (context, screen, model) = ClientOf(arena, sent);
        Assert.Equal(new BattlePsiButtonView(special.Id, BattleAimKind.Panic), model.SelectedUnit!.PsiButton);
        Assert.Equal([BattlescapeClient.SpecialButtonKind.Psi], BattlescapeClient.SpecialButtons(model.SelectedUnit));
        Press(context, BattlescapeClient.PsiKey);
        Assert.Equal((special.Id, BattleAimKind.Panic), model.Aiming);
        var alien = arena.Alien.Position!.Value;
        context.Screens.HandleInput(ClickOn(screen, alien.X, alien.Y));
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.Panic, special.Id, alien, ""), (attack.Kind, attack.ItemId, attack.Target, attack.Skill));
        Assert.Contains(Lines(screen), static line => line.Contains("uses Panic", StringComparison.Ordinal));
        // The aim stays after a psi attack, as after a shot; the psi line of the hand's amp aims too, and its click sends its kind.
        Assert.Equal((special.Id, BattleAimKind.Panic), model.Aiming);
        sent.Clear();
        // The first press plays up to the attack's infobox, the second closes it; the right click then cancels the aim (Escape is the options key).
        Press(context, '\u001b');
        Assert.Equal("STR_MORALE_ATTACK_SUCCESSFUL", ScreenHarness.LayerTop<InfoboxState>(context.Screens).Text.Content);
        Press(context, '\u001b');
        context.Screens.HandleInput(BattleClientMovementTests.ClickTile(screen, alien.X, alien.Y, button: 3));
        Assert.Null(model.Aiming);
        Assert.Equal("", screen.Message);
        Pick(context, model, BattleAimKind.MindControl);
        context.Screens.HandleInput(ClickOn(screen, alien.X, alien.Y));
        Assert.Equal(BattleAimKind.MindControl, Assert.IsType<Attack>(Assert.Single(Of(sent))).Kind);
        // The attack worked: the alien changed sides and the replay shows it under the soldier's control.
        Assert.Contains($"Unit {arena.Alien.Id} is under the control of unit {arena.Soldier.Id}", Lines(screen));
        Assert.Equal(BattleFaction.Player, arena.Alien.Faction);
    }

    [Fact]
    public void ThePsiButtonIsNotShownForTheSpecialButtonsAmpOrWithoutOneAndTheKeyDoesNothing()
    {
        var (arena, _) = Holding(Amp);
        var (context, screen, model) = ClientOf(arena);
        // The amp in the hand is no special weapon: no button, and the key aims nothing and says nothing.
        Assert.Null(model.SelectedUnit!.PsiButton);
        Press(context, BattlescapeClient.PsiKey);
        Assert.Equal(("", true), (screen.Message, model.Aiming is null));
        // An amp that costs nothing to panic or use gives no button either.
        var (free, _) = Holding(Amp.Replace("costPanic: {time: 20}", "costPanic: {time: 0}", StringComparison.Ordinal).Replace("costUse: {time: 30}", "costUse: {time: 0}", StringComparison.Ordinal));
        var special = new BattleItem(free.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = free.Soldier.Id, Slot = "", IsSpecialWeapon = true };
        free.Battle.AddItem(special);
        free.Soldier.SpecialWeaponIds.Add(special.Id);
        Assert.Null(ClientOf(free).Model.SelectedUnit!.PsiButton);
    }

    internal static (Arena Arena, BattleItem Gun) WithSkill(string skill)
    {
        var names = string.Join(", ", skill.Split('\n').Where(static line => line.StartsWith("  - type: ", StringComparison.Ordinal)).Select(static line => line[10..]));
        var (arena, gun, _) = BattleShootingTests.Load(gun: Rifle, more: rules => rules + "\nsoldiers:\n  - type: RECRUIT\n    skills: [" + names + "]\nskills:\n" + skill);
        return (arena, gun);
    }

    [Fact]
    public void TheSkillsButtonOpensTheMenuAndTheChosenSkillsActionAimsWithTheSkillNamedInTheAttack()
    {
        var (arena, gun) = WithSkill("  - type: SKILL_AIM\n    targetMode: 9\n    battleType: 1\n    costUse: {time: 7}\n");
        var sent = new List<ICampaignCommand>();
        var (context, screen, model) = ClientOf(arena, sent);
        Assert.Equal([BattlescapeClient.SpecialButtonKind.Skills], BattlescapeClient.SpecialButtons(model.SelectedUnit!));
        Press(context, BattlescapeClient.SkillsKey);
        var menu = Assert.IsType<BattleSkillMenuView>(model.SkillMenu);
        Assert.Equal((BattleAimKind.AimedShot, gun.Id), (menu.Items[0].Kind, menu.Items[0].ItemId));
        // The menu is modal: a key that is no line leaves it open, Escape closes it.
        Press(context, BattlescapeClient.KneelKey);
        Assert.NotNull(model.SkillMenu);
        Press(context, '\u001b');
        Assert.Null(model.SkillMenu);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal(new UseSkill(arena.Soldier.Id, "SKILL_AIM"), Of(sent).Single());
        Assert.Null(model.SkillMenu);
        Assert.Equal(((gun.Id, BattleAimKind.AimedShot), "SKILL_AIM"), (model.Aiming!.Value, model.AimingSkill));
        // The aim survives the refresh although the skill's weapon is not chosen from the hands' menu, and the click's attack names the skill and pays its cost, not the weapon's.
        sent.Clear();
        var alien = arena.Alien.Position!.Value;
        var before = arena.Soldier.TimeUnits;
        context.Screens.HandleInput(ClickOn(screen, alien.X, alien.Y));
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.AimedShot, gun.Id, alien, "SKILL_AIM"), (attack.Kind, attack.ItemId, attack.Target, attack.Skill));
        Assert.Equal(before - 7, arena.Soldier.TimeUnits);
        Assert.Contains(Lines(screen), static line => line.StartsWith("Unit ", StringComparison.Ordinal) && line.Contains("fires", StringComparison.Ordinal));
    }

    [Fact]
    public void ASkillWithNoActionEndsWithItsEventsAndStartsNoAim()
    {
        var (arena, _) = WithSkill("  - type: SKILL_NONE\n    costUse: {time: 7}\n");
        var sent = new List<ICampaignCommand>();
        var (context, _, model) = ClientOf(arena, sent);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal(new UseSkill(arena.Soldier.Id, "SKILL_NONE"), Of(sent).Single());
        Assert.Null(model.Aiming);
        Assert.Null(model.SkillMenu);
        // The skill has no action and its hook paid nothing, so no time units went.
        Assert.Equal(100, arena.Soldier.TimeUnits);
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_NONE", null, -1, false), model.LastEvents.OfType<SkillUsed>().Single());
    }

    [Fact]
    public void ASkillTheRulesRefuseShowsTheirReasonAndAimsNothing()
    {
        // A turn skill with no weapon to choose: the rules' own refusal is the message, no aim starts.
        var (arena, _) = WithSkill("  - type: SKILL_TURN\n    targetMode: 1\n    costUse: {time: 7}\n");
        var (context, screen, model) = ClientOf(arena);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal(("battle.attack-refused", true), (screen.Message, model.Aiming is null));
    }

    [Fact]
    public void ATurnSkillAimsAndItsClickTurnsTheUnitWithTheSkillNamedInTheAttack()
    {
        var (arena, gun) = WithSkill("  - type: SKILL_TURN\n    targetMode: 1\n    battleType: 1\n    costUse: {time: 7}\n");
        var sent = new List<ICampaignCommand>();
        var (context, screen, model) = ClientOf(arena, sent);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal(((gun.Id, BattleAimKind.Turn), "SKILL_TURN"), (model.Aiming!.Value, model.AimingSkill));
        // The cursor of a turn shows no shot's numbers (the rules answer none).
        Assert.Null(model.Aim);
        sent.Clear();
        var soldier = arena.Soldier.RequiredPosition;
        context.Screens.HandleInput(ClickOn(screen, soldier.X, soldier.Y - 3));
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.Turn, gun.Id, "SKILL_TURN"), (attack.Kind, attack.ItemId, attack.Skill));
        Assert.Equal((0, 98), (arena.Soldier.Direction, arena.Soldier.TimeUnits));
        // The aim stays, as after a shot.
        Assert.NotNull(model.Aiming);
    }

    [Fact]
    public void APrimingSkillSendsTheClientsFuseAndPrimesAtOnceWithoutAnAim()
    {
        var (arena, gun) = WithSkill("  - type: SKILL_PRIME\n    targetMode: 4\n    battleType: 1\n    costUse: {time: 7}\n");
        var sent = new List<ICampaignCommand>();
        var (context, _, model) = ClientOf(arena, sent);
        model.PrimeTurns = 4;
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal(new UseSkill(arena.Soldier.Id, "SKILL_PRIME", 4), Of(sent).Single());
        Assert.Null(model.Aiming);
        Assert.Equal((4, 93), (gun.FuseTimer, arena.Soldier.TimeUnits));
        Assert.Contains(model.LastEvents, static @event => @event is ItemPrimed { Turns: 4 });
    }

    [Fact]
    public void APrimingSkillUsesTheDefaultFuseTheMenuLeftInTheActionWhenItPrimedAWeaponWithAFixedFuse()
    {
        // ActionMenuState::btnActionMenuItemClick: a weapon whose fuse is not BFT_SET sets the action's value to getFuseTimerDefault (here 5) and no prime grenade menu asks for turns.
        const string skills = "  - type: SKILL_UNPRIME\n    targetMode: 5\n    battleType: 4\n    costUse: {time: 7}\n  - type: SKILL_PRIME\n    targetMode: 4\n    battleType: 4\n    costUse: {time: 7}\n";
        var (arena, grenade) = BattleThrowingTests.Load("fuseType: 5", more: rules => rules + "\nsoldiers:\n  - type: RECRUIT\n    skills: [SKILL_UNPRIME, SKILL_PRIME]\nskills:\n" + skills);
        var (context, _, model) = ClientOf(arena);
        Press(context, BattlescapeClient.RightHandKey);
        Assert.False(model.Menu!.FuseSettable);
        Press(context, '+');
        Press(context, '+');
        Press(context, (char)('1' + model.Menu.Items.ToList().FindIndex(static item => item.Kind == BattleAimKind.Prime)));
        Assert.Equal((5, 5), (model.PrimeTurns, grenade.FuseTimer));
        Assert.True(model.OpenSkills());
        Assert.True(model.ChooseSkill("SKILL_UNPRIME"));
        Assert.Equal(-1, grenade.FuseTimer);
        // The priming skill takes the value the fixed fuse left, not the 2 the keys set before.
        Assert.True(model.OpenSkills());
        Assert.True(model.ChooseSkill("SKILL_PRIME"));
        Assert.Equal(5, grenade.FuseTimer);
    }

    [Fact]
    public void APrimingSkillChosenWhileAnAimIsInProgressPrimesNothingAndItsNextClickOnlyTurnsTheUnit()
    {
        // SkillMenuState returns for BA_PRIME with targeting still set, so handleNonTargetAction does nothing and the aim goes on as a prime-kind one: primaryAction's last branch turns the
        // unit, and ProjectileFlyBState finds no ammunition for the action. Neither the skill's cost nor a fuse is spent.
        var (arena, gun) = WithSkill("  - type: SKILL_PRIME\n    targetMode: 4\n    battleType: 1\n    costUse: {time: 7}\n");
        var sent = new List<ICampaignCommand>();
        var (context, screen, model) = ClientOf(arena, sent);
        Press(context, BattlescapeClient.RightHandKey);
        Press(context, '1');
        Assert.NotNull(model.Aiming);
        sent.Clear();
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal(new UseSkill(arena.Soldier.Id, "SKILL_PRIME", 0, true), Of(sent).Single());
        Assert.Equal(((gun.Id, BattleAimKind.Prime), "SKILL_PRIME"), (model.Aiming!.Value, model.AimingSkill));
        Assert.Equal((-1, 100), (gun.FuseTimer, arena.Soldier.TimeUnits));
        sent.Clear();
        var soldier = arena.Soldier.RequiredPosition;
        context.Screens.HandleInput(ClickOn(screen, soldier.X, soldier.Y - 3));
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.Prime, "SKILL_PRIME", true), (attack.Kind, attack.Skill, attack.TurnOnly));
        Assert.Equal((0, -1, 98), (arena.Soldier.Direction, gun.FuseTimer, arena.Soldier.TimeUnits));
        Assert.NotNull(model.Aiming);
    }

    private static GameInputEvent PointerAt(int x, int y, byte button = 1) =>
        GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x, y, button, 1);

    private const string Launcher = "accuracyAimed: 100\ncostAimed: {time: 30}\nwaypoints: 3";
    private const string SkillNone = "\nsoldiers:\n  - type: RECRUIT\n    skills: [SKILL_NONE]\nskills:\n  - type: SKILL_NONE\n    costUse: {time: 7}\n";

    /// <summary>The shooting arena with the amp rule in place of the grenade, a special amp weapon on the soldier and, when named, a skill.</summary>
    private static (Arena Arena, BattleItem Special) WithAmp(string amp = Amp, string gun = Rifle, string skills = "")
    {
        var (arena, _, _) = BattleShootingTests.Load(gun: gun, more: rules => BattleTestSupport.Replaced(rules, "- type: GRENADE" + Nl + "    battleType: 4" + Nl, amp.Replace("\n", Nl, StringComparison.Ordinal)) + skills);
        arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 50 };
        arena.Soldier.SoldierPsiSkill = 50;
        var special = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Soldier.Id, Slot = "", IsSpecialWeapon = true };
        arena.Battle.AddItem(special);
        arena.Soldier.SpecialWeaponIds.Add(special.Id);
        arena.Battle.Events.Drain();
        return (arena, special);
    }

    // ---- the medikit screen's ends ----

    [Fact]
    public void AMedikitUseThatCannotBePaidClosesTheScreenAndTheBattlescapeShowsTheShortfall()
    {
        var (arena, kit, _) = BattleItemUseTests.Use();
        var (context, client, model) = ClientOf(arena);
        Pick(context, model, BattleAimKind.Use);
        Assert.IsType<BattleMedikitScreen>(context.Screens.Top);
        // MedikitState::onPainKillerClick: spendTU fails (the use costs 10), the screen closes and the action's result is the battlescape's warning.
        arena.Soldier.TimeUnits = 9;
        Press(context, 'p');
        Assert.Same(client, context.Screens.Top);
        Assert.Equal(("STR_NOT_ENOUGH_TIME_UNITS", 2, 9), (client.Message, kit.PainKillerQuantity, arena.Soldier.TimeUnits));
    }

    [Fact]
    public void TheMedikitScreenClosesWhenTheRulesSayItCannotGoOnAndOnARightClickAndItsLinesAreClicks()
    {
        var (arena, kit, _) = BattleItemUseTests.Use();
        var sent = new List<ICampaignCommand>();
        var (context, client, model) = ClientOf(arena, sent);
        Pick(context, model, BattleAimKind.Use);
        // The stimulant's row (the seventh) is a click; it wakes the unit that has no wound left, so the screen cannot go on (onStimulantClick's canContinueHealing).
        context.Screens.HandleInput(PointerAt(20, 120 + 6 * 14 + 1));
        Assert.Equal(new UseMedikit(arena.Soldier.Id, kit.Id, BattleMedikitAction.Stimulant), sent.OfType<UseMedikit>().Single());
        Assert.Same(client, context.Screens.Top);
        Assert.Equal("", client.Message);

        // MedikitState::handle: a right click closes the screen, and nothing was used.
        var (other, otherKit, _) = BattleItemUseTests.Use();
        var otherSent = new List<ICampaignCommand>();
        var (otherContext, otherClient, otherModel) = ClientOf(other, otherSent);
        Pick(otherContext, otherModel, BattleAimKind.Use);
        Assert.IsType<BattleMedikitScreen>(otherContext.Screens.Top);
        otherContext.Screens.HandleInput(PointerAt(300, 300, 3));
        Assert.Same(otherClient, otherContext.Screens.Top);
        Assert.Empty(otherSent.OfType<UseMedikit>());
        Assert.Equal(2, otherKit.PainKillerQuantity);
    }

    // ---- the psi button ----

    [Fact]
    public void ThePsiButtonAimsTheAmpsOwnUseWhenThePanicCostsNothingAndDoesNothingWhileALaunchHasWaypoints()
    {
        var (free, special) = WithAmp(Amp.Replace("costPanic: {time: 20}", "costPanic: {time: 0}", StringComparison.Ordinal));
        var (freeContext, _, freeModel) = ClientOf(free);
        Assert.Equal(new BattlePsiButtonView(special.Id, BattleAimKind.Use), freeModel.SelectedUnit!.PsiButton);
        Press(freeContext, BattlescapeClient.PsiKey);
        Assert.Equal((special.Id, BattleAimKind.Use), freeModel.Aiming);

        // psiButtonAction returns while waypoints are set (a misclick): the launch aim and its waypoint stay.
        var (arena, _) = WithAmp(gun: Launcher);
        var (context, screen, model) = ClientOf(arena);
        Pick(context, model, BattleAimKind.Launch);
        var alien = arena.Alien.Position!.Value;
        context.Screens.HandleInput(ClickOn(screen, alien.X, alien.Y));
        Assert.Single(model.Waypoints);
        Press(context, BattlescapeClient.PsiKey);
        Assert.Equal(BattleAimKind.Launch, model.Aiming!.Value.Kind);
        Assert.Single(model.Waypoints);
    }

    [Fact]
    public void TheSpecialButtonsAreAClickEachInTheOrderTheyAreDrawn()
    {
        var (arena, special) = WithAmp(skills: SkillNone);
        var (context, _, model) = ClientOf(arena);
        Assert.Equal([BattlescapeClient.SpecialButtonKind.Skills, BattlescapeClient.SpecialButtonKind.Psi], BattlescapeClient.SpecialButtons(model.SelectedUnit!));
        // The buttons sit after the reserve row at 22 pixels each (the panel's x of the first is 566, the row's y 284).
        context.Screens.HandleInput(PointerAt(569, 290));
        Assert.NotNull(model.SkillMenu);
        // A click on a line of the menu (the panel's first line is at 110) picks it; the skill has no action, so nothing aims.
        context.Screens.HandleInput(PointerAt(BattlescapeClient.MapWidth + 20, 115));
        Assert.Null(model.SkillMenu);
        context.Screens.HandleInput(PointerAt(569 + 22, 290));
        Assert.Equal((special.Id, BattleAimKind.Panic), model.Aiming);
    }

    // ---- skills ----

    private const string Hit = "  - type: SKILL_HIT\n    targetMode: 10\n    battleType: 1\n    costUse: {time: 7}\n";
    private const string Aim = "  - type: SKILL_AIM\n    targetMode: 9\n    battleType: 1\n    costUse: {time: 7}\n";

    [Fact]
    public void AHitSkillStrikesAtOnceWithTheSkillNamedAndPaid()
    {
        var (arena, gun) = BattleSkillTests.Open(Hit, distance: 1);
        var sent = new List<ICampaignCommand>();
        var (context, _, model) = ClientOf(arena, sent);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal(new UseSkill(arena.Soldier.Id, "SKILL_HIT"), sent.OfType<UseSkill>().Single());
        var attack = sent.OfType<Attack>().Single();
        Assert.Equal((BattleAimKind.Hit, gun.Id, "SKILL_HIT"), (attack.Kind, attack.ItemId, attack.Skill));
        Assert.Equal((null, 93), (model.Aiming, arena.Soldier.TimeUnits));
    }

    [Fact]
    public void APrimingSkillPrimesWithAFixedFuseAbove23TheMenuLeftInTheAction()
    {
        // getFuseTimerDefault of a fixed fuse is 0 to 63 and handleNonTargetAction primes with any value above -1.
        const string skills = "  - type: SKILL_UNPRIME\n    targetMode: 5\n    battleType: 4\n    costUse: {time: 7}\n  - type: SKILL_PRIME\n    targetMode: 4\n    battleType: 4\n    costUse: {time: 7}\n";
        var (arena, grenade) = BattleThrowingTests.Load("fuseType: 30", more: rules => rules + "\nsoldiers:\n  - type: RECRUIT\n    skills: [SKILL_UNPRIME, SKILL_PRIME]\nskills:\n" + skills);
        var (context, _, model) = ClientOf(arena);
        Press(context, BattlescapeClient.RightHandKey);
        Press(context, (char)('1' + model.Menu!.Items.ToList().FindIndex(static item => item.Kind == BattleAimKind.Prime)));
        Assert.Equal((30, 30), (model.PrimeTurns, grenade.FuseTimer));
        Assert.True(model.OpenSkills());
        Assert.True(model.ChooseSkill("SKILL_UNPRIME"));
        Assert.Equal(-1, grenade.FuseTimer);
        Assert.True(model.OpenSkills());
        Assert.True(model.ChooseSkill("SKILL_PRIME"));
        Assert.Equal((30, ""), (grenade.FuseTimer, model.Message));
    }

    [Fact]
    public void APrimeTheRulesRefusedLeavesTheValueAPrimingSkillUses()
    {
        // handleAction sets the action's value in the BA_PRIME branch, after the checks that can refuse: a refused prime leaves it as it was (here the grenade got primed behind the open menu).
        var (arena, grenade) = BattleThrowingTests.Load("fuseType: 5");
        var (context, _, model) = ClientOf(arena);
        Press(context, BattlescapeClient.RightHandKey);
        Press(context, '+');
        Press(context, '+');
        grenade.FuseTimer = 3;
        Press(context, (char)('1' + model.Menu!.Items.ToList().FindIndex(static item => item.Kind == BattleAimKind.Prime)));
        Assert.NotEqual("", model.Message);
        Assert.Equal((2, 3), (model.PrimeTurns, grenade.FuseTimer));
    }

    [Fact]
    public void APrimeRefusedForTheTimeUnitsStillLeavesTheFixedFuseTheValueAPrimingSkillUses()
    {
        // The value is set once the research and use checks passed and the time units are paid after (handleNonTargetAction): a shortfall is the action's result, the value stays.
        var (arena, grenade) = BattleThrowingTests.Load("fuseType: 30");
        arena.Soldier.TimeUnits = 0;
        var (context, _, model) = ClientOf(arena);
        Press(context, BattlescapeClient.RightHandKey);
        Press(context, (char)('1' + model.Menu!.Items.ToList().FindIndex(static item => item.Kind == BattleAimKind.Prime)));
        Assert.Equal(("battle.attack-refused", 30, -1), (model.Message, model.PrimeTurns, grenade.FuseTimer));
    }

    [Fact]
    public void APsiAmpsUseSkillChosenWhileAnAimIsInProgressIsAimedAtAUnitAndItsClickIsNotTurnOnly()
    {
        // Only a medikit or scanner is used at once (handleAction); a psi amp's use goes on to targeting, whose click is primaryAction's psi branch.
        var (arena, _) = BattleSkillTests.Open(Aim + "  - type: SKILL_PSIUSE\n    targetMode: 11\n    battleType: 9\n    costUse: {time: 7}\n");
        arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 100 };
        var amp = BattleSkillTests.Carry(arena, "AMP", "STR_LEFT_HAND");
        var sent = new List<ICampaignCommand>();
        var (context, screen, model) = ClientOf(arena, sent);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal(BattleAimKind.AimedShot, model.Aiming!.Value.Kind);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '2');
        Assert.Equal(((amp.Id, BattleAimKind.Use), "SKILL_PSIUSE"), (model.Aiming!.Value, model.AimingSkill));
        sent.Clear();
        var alien = arena.Alien.Position!.Value;
        context.Screens.HandleInput(ClickOn(screen, alien.X, alien.Y));
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.Use, false), (attack.Kind, attack.TurnOnly));
    }

    [Fact]
    public void ASkillTheRulesCouldNotPayChosenWhileAnAimIsInProgressKeepsAnAimWhoseClickOnlyTurnsAndAHitThatCouldNotPayMakesItNone()
    {
        var (arena, gun) = BattleSkillTests.Open(Aim + Hit, distance: 1);
        var sent = new List<ICampaignCommand>();
        var (context, screen, model) = ClientOf(arena, sent);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.NotNull(model.Aiming);
        arena.Soldier.TimeUnits = 3;
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '2');
        Assert.Equal((((gun.Id, BattleAimKind.Hit), "SKILL_HIT"), "STR_NOT_ENOUGH_TIME_UNITS"), ((model.Aiming!.Value, model.AimingSkill), model.Message));
        sent.Clear();
        var soldier = arena.Soldier.RequiredPosition;
        context.Screens.HandleInput(ClickOn(screen, soldier.X, soldier.Y - 3));
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.Hit, true), (attack.Kind, attack.TurnOnly));
        // The host kept the action of none with the aim: the click turned the unit and tested no cost.
        Assert.Contains(model.LastEvents, static item => item is UnitTurned);
        Assert.DoesNotContain(model.LastEvents, static item => item is UnitAttackStopped);
        Assert.NotNull(model.Aiming);
    }

    [Fact]
    public void AShotSkillTheRulesCouldNotPayChosenWithNoAimStartsItsAimWhoseClickTurnsTheUnitAndShowsTheShortfall()
    {
        // handleAction's last branch starts targeting whatever the result holds and nothing is shown; the click turns the unit and ProjectileFlyBState fails on the time units.
        var (arena, gun) = BattleSkillTests.Open(Aim);
        var sent = new List<ICampaignCommand>();
        var (context, screen, model) = ClientOf(arena, sent);
        arena.Soldier.TimeUnits = 5;
        arena.Soldier.SetDirection(6);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal((((gun.Id, BattleAimKind.AimedShot), "SKILL_AIM"), ""), ((model.Aiming!.Value, model.AimingSkill), model.Message));
        sent.Clear();
        var alien = arena.Alien.RequiredPosition;
        context.Screens.HandleInput(ClickOn(screen, alien.X, alien.Y));
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.AimedShot, "SKILL_AIM", false), (attack.Kind, attack.Skill, attack.TurnOnly));
        Assert.Contains(model.LastEvents, static item => item is UnitTurned);
        Assert.Contains(model.LastEvents, static item => item is UnitAttackStopped { Reason: "STR_NOT_ENOUGH_TIME_UNITS" });
        Assert.Equal((2, 1), (arena.Soldier.Direction, arena.Soldier.TimeUnits));
    }

    [Fact]
    public void TheCancelOfASkillsAimTellsTheHostWhichEndsTheAimItKept()
    {
        // cancelCurrentAction ends targeting: the host's kept aim of a skill chosen during another aim ends with the client's, and its turn-only click is no longer taken.
        var (arena, gun) = BattleSkillTests.Open(Aim + Hit, distance: 1);
        var sent = new List<ICampaignCommand>();
        var (context, screen, model) = ClientOf(arena, sent);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '2');
        Assert.Equal(new BattleSkillAim("SKILL_HIT", BattleAimKind.Hit, gun.Id, true, false), arena.Soldier.SkillAim);
        sent.Clear();
        var cancel = BattleClientMovementTests.ClickTile(screen, arena.Alien.Position!.Value.X, arena.Alien.Position.Value.Y, button: 3);
        context.Screens.HandleInput(cancel);
        Assert.Null(model.Aiming);
        Assert.Equal(new CancelAction(arena.Soldier.Id), Of(sent).Single());
        Assert.Null(arena.Soldier.SkillAim);
        // A weapon's own aim is the client's alone: its cancel sends nothing.
        Pick(context, model, BattleAimKind.AimedShot);
        sent.Clear();
        context.Screens.HandleInput(cancel);
        Assert.Null(model.Aiming);
        Assert.Empty(Of(sent));
    }

    [Fact]
    public void AnActionMenuAimStartedAfterTheClientDroppedASkillsAimEndsTheAimTheHostKept()
    {
        var (arena, gun) = BattleSkillTests.Open(Aim + Hit, distance: 1);
        var sent = new List<ICampaignCommand>();
        var (context, _, model) = ClientOf(arena, sent);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '2');
        Assert.NotNull(arena.Soldier.SkillAim);
        // The client's aim ends without telling the host (nothing sent), then a weapon's own aim replaces the action.
        model.CancelAim();
        sent.Clear();
        Pick(context, model, BattleAimKind.AimedShot);
        Assert.Contains(new CancelAction(arena.Soldier.Id), Of(sent));
        Assert.Null(arena.Soldier.SkillAim);
    }

    [Fact]
    public void AHitSkillChosenWhileAnAimIsInProgressStrikesNothingAndItsNextClickOnlyTurnsTheUnit()
    {
        // The skill menu leaves targeting set, handleNonTargetAction does nothing and the click goes through primaryAction's last branch: the unit turns and no melee state runs.
        var (arena, gun) = BattleSkillTests.Open(Aim + Hit, distance: 1);
        var sent = new List<ICampaignCommand>();
        var (context, screen, model) = ClientOf(arena, sent);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.NotNull(model.Aiming);
        sent.Clear();
        var health = arena.Alien.Health;
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '2');
        Assert.Equal(new UseSkill(arena.Soldier.Id, "SKILL_HIT", 0, true), Of(sent).Single());
        Assert.Equal(((gun.Id, BattleAimKind.Hit), "SKILL_HIT"), (model.Aiming!.Value, model.AimingSkill));
        Assert.Equal((health, 100), (arena.Alien.Health, arena.Soldier.TimeUnits));
        sent.Clear();
        var soldier = arena.Soldier.RequiredPosition;
        context.Screens.HandleInput(ClickOn(screen, soldier.X, soldier.Y - 3));
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.Hit, "SKILL_HIT", true), (attack.Kind, attack.Skill, attack.TurnOnly));
        Assert.Equal(health, arena.Alien.Health);
        Assert.NotNull(model.Aiming);
    }

    [Fact]
    public void AMedikitSkillChosenWhileAnAimIsInProgressOpensItsScreenAndLeavesAnAimWhoseClickOnlyTurnsTheUnit()
    {
        var (arena, gun) = BattleSkillTests.Open(Aim + "  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n");
        var kit = BattleSkillTests.CarryKit(arena, "MED");
        var sent = new List<ICampaignCommand>();
        var (context, _, model) = ClientOf(arena, sent);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal((gun.Id, BattleAimKind.AimedShot), model.Aiming!.Value);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '2');
        Assert.IsType<BattleMedikitScreen>(context.Screens.Top);
        Assert.Equal(((kit.Id, BattleAimKind.Use), "SKILL_MED"), (model.Aiming!.Value, model.AimingSkill));
    }

    [Fact]
    public void APsiSkillAimsTheAmpTheSoldierCarriesAndItsClickNamesTheSkillAndPaysItsCost()
    {
        var (arena, gun) = BattleSkillTests.Open("  - type: SKILL_PANIC\n    targetMode: 14\n    battleType: 9\n    costUse: {time: 7}\n");
        arena.Battle.RemoveItem(gun);
        arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 100 };
        var amp = BattleSkillTests.Carry(arena, "AMP", "STR_RIGHT_HAND");
        var sent = new List<ICampaignCommand>();
        var (context, screen, model) = ClientOf(arena, sent);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal(((amp.Id, BattleAimKind.Panic), "SKILL_PANIC"), (model.Aiming!.Value, model.AimingSkill));
        var alien = arena.Alien.Position!.Value;
        context.Screens.HandleInput(ClickOn(screen, alien.X, alien.Y));
        var attack = sent.OfType<Attack>().Single();
        Assert.Equal((BattleAimKind.Panic, amp.Id, "SKILL_PANIC"), (attack.Kind, attack.ItemId, attack.Skill));
        Assert.Equal(93, arena.Soldier.TimeUnits);
        Assert.Contains(Lines(screen), static line => line.Contains("uses Panic", StringComparison.Ordinal));
    }

    [Fact]
    public void ASkillsLaunchOfALauncherInTheBackpackTakesTheLaunchersWaypointsAndFiresThemWithTheSkillNamed()
    {
        var (arena, gun) = BattleSkillTests.Open("  - type: SKILL_LAUNCH\n    targetMode: 12\n    battleType: 1\n    costUse: {time: 7}\n", gun: "accuracyAimed: 100\nwaypoints: 3");
        gun.Slot = "STR_BACK_PACK";
        var sent = new List<ICampaignCommand>();
        var (context, screen, model) = ClientOf(arena, sent);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal((gun.Id, BattleAimKind.Launch), model.Aiming);
        // The launcher is not in a hand, so its limit comes with the choice: three waypoints, a fourth click is ignored (primaryAction's maxWaypoints).
        var alien = arena.Alien.Position!.Value;
        for (var click = 0; click < 4; click++) context.Screens.HandleInput(ClickOn(screen, alien.X, alien.Y));
        Assert.Equal(3, model.Waypoints.Count);
        Press(context, BattlescapeClient.LaunchKey);
        var attack = sent.OfType<Attack>().Single();
        Assert.Equal((BattleAimKind.Launch, 3, "SKILL_LAUNCH", 93), (attack.Kind, attack.Waypoints!.Count, attack.Skill, arena.Soldier.TimeUnits));
    }

    [Fact]
    public void ASkillsAutoShotOfAWeaponInTheBackpackStartsTheSprayTheWeaponAllows()
    {
        var (arena, gun) = BattleSkillTests.Open("  - type: SKILL_AUTO\n    targetMode: 7\n    battleType: 1\n    costUse: {time: 7}\n", gun: BattleSkillTests.Rifle + "\nsprayWaypoints: 4");
        gun.Slot = "STR_BACK_PACK";
        var sent = new List<ICampaignCommand>();
        var (context, _, model) = ClientOf(arena, sent);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal((gun.Id, BattleAimKind.AutoShot), model.Aiming);
        var alien = arena.Alien.Position!.Value;
        // Ctrl and Shift with the first click start the spray, which collects waypoints instead of firing.
        Assert.True(model.Target(alien.X, alien.Y, true, shift: true));
        Assert.Single(model.Waypoints);
        Assert.Empty(sent.OfType<Attack>());
    }

    [Fact]
    public void ASkillsAimShowsTheSkillsCostWhetherTheWeaponIsInTheHandsOrNot()
    {
        foreach (var inBackpack in new[] { false, true })
        {
            // The skill costs 7 and the aimed shot 30: with 20 time units the soldier can pay the skill and not the weapon's own action.
            var (arena, gun) = BattleSkillTests.Open(Aim);
            if (inBackpack) gun.Slot = "STR_BACK_PACK";
            arena.Soldier.TimeUnits = 20;
            var (context, _, model) = ClientOf(arena);
            Press(context, BattlescapeClient.SkillsKey);
            Press(context, '1');
            var alien = arena.Alien.Position!.Value;
            model.AimAt(alien.X, alien.Y, false);
            var aim = Assert.IsType<BattleAimView>(model.Aim);
            Assert.Equal((gun.Id, 7, true), (aim.ItemId, aim.TimeUnits, aim.CanPay));
        }
    }

    [Fact]
    public void ADismissedSkillMenuLeavesTheAimThatWasInProgressAndAChoiceReplacesIt()
    {
        var (arena, gun) = BattleSkillTests.Open(Aim);
        var sent = new List<ICampaignCommand>();
        var (context, _, model) = ClientOf(arena, sent);
        Pick(context, model, BattleAimKind.AimedShot);
        Press(context, BattlescapeClient.SkillsKey);
        Assert.NotNull(model.SkillMenu);
        Assert.Equal((gun.Id, BattleAimKind.AimedShot), model.Aiming);
        Press(context, '\u001b');
        Assert.Equal((null, (gun.Id, BattleAimKind.AimedShot), ""), (model.SkillMenu, model.Aiming!.Value, model.AimingSkill));
        // A click away from the menu dismisses it as well, and is not a shot.
        Press(context, BattlescapeClient.SkillsKey);
        context.Screens.HandleInput(PointerAt(10, 10));
        Assert.Equal((null, (gun.Id, BattleAimKind.AimedShot)), (model.SkillMenu, model.Aiming!.Value));
        Assert.Empty(sent.OfType<Attack>());
        // A click on a line chooses the skill, whose aim replaces the weapon's.
        Press(context, BattlescapeClient.SkillsKey);
        context.Screens.HandleInput(PointerAt(BattlescapeClient.MapWidth + 20, 115));
        Assert.Equal("SKILL_AIM", model.AimingSkill);
        Assert.Equal(new UseSkill(arena.Soldier.Id, "SKILL_AIM", 0, true), sent.OfType<UseSkill>().Single());
    }

    [Fact]
    public void AnotherSelectionEndsASkillsMenuAndItsAim()
    {
        var (arena, _) = BattleSkillTests.Open(Aim);
        var other = BattleItemUseTests.Extra(arena, BattleFaction.Player, 12, 12);
        var (context, _, model) = ClientOf(arena);
        Press(context, BattlescapeClient.SkillsKey);
        Assert.NotNull(model.SkillMenu);
        Assert.True(model.Select(other.Id));
        Assert.Null(model.SkillMenu);
        Assert.True(model.Select(arena.Soldier.Id));
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal("SKILL_AIM", model.AimingSkill);
        Assert.True(model.Select(other.Id));
        Assert.Equal((null, ""), (model.Aiming, model.AimingSkill));
    }

    [Fact]
    public void ASkillsMedikitAndScannerUseOpenTheirScreensAndTheMedikitsButtonsPayTheSkillsCost()
    {
        var (arena, gun) = BattleSkillTests.Open("  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n");
        arena.Battle.RemoveItem(gun);
        BattleSkillTests.CarryKit(arena, "MED");
        var (context, _, _) = ClientOf(arena);
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.IsType<BattleMedikitScreen>(context.Screens.Top);
        Press(context, 's');
        Assert.Equal(94, arena.Soldier.TimeUnits);

        var (scan, scanGun) = BattleSkillTests.Open("  - type: SKILL_SCAN\n    targetMode: 11\n    battleType: 7\n    costUse: {time: 6}\n");
        scan.Battle.RemoveItem(scanGun);
        BattleSkillTests.Carry(scan, "SCAN", "STR_RIGHT_HAND");
        var (scanContext, _, _) = ClientOf(scan);
        Press(scanContext, BattlescapeClient.SkillsKey);
        Press(scanContext, '1');
        Assert.IsType<BattleScannerScreen>(scanContext.Screens.Top);
        Assert.Equal(94, scan.Soldier.TimeUnits);
    }

    [Fact]
    public void ASkillThatAScriptPaidForAndCouldNotContinueShowsTheNeedsItemMessage()
    {
        var (arena, _) = BattleSkillTests.Open("  - type: SKILL_MELEE\n    targetMode: 10\n    battleType: 3\n    costUse: {time: 7}\n");
        var (context, screen, model) = ClientOf(arena);
        // The runtime takes the battle's hooks when it is made, so the script is set after the client.
        arena.Battle.Hooks = new BattleSkillTests.SkillHook { Change = static values => values with { SpendCost = true } };
        Press(context, BattlescapeClient.SkillsKey);
        Press(context, '1');
        Assert.Equal(("STR_SKILL_NEEDS_ITEM", "STR_SKILL_NEEDS_ITEM", 93, true), (screen.Message, model.Message, arena.Soldier.TimeUnits, model.Aiming is null));
    }
}
