using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleModelSupport;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The psi, item uses and skills of the battlescape client's view model (Phase 7 branch 6 S27): the psi button and the psi lines aim at a unit, a medikit's, scanner's and mind probe's use
/// is a command whose event has what its screen shows (the screens' tests are in <see cref="BattlescapePlayTests"/>), and the skills button opens the skill menu whose choice aims the skill's
/// action with the skill named in the attack. The model decides nothing: each test reads what the rules answered.
/// </summary>
public sealed class BattleModelItemUseTests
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

    [Fact]
    public void AMedikitWithNoOneToUseItOnShowsTheRulesRefusal()
    {
        var (arena, _) = Holding(Medikit.Replace("    medikitTargetSelf: true\n", "", StringComparison.Ordinal));
        var model = ModelOf(arena);
        Pick(model, BattleAimKind.Use);
        Assert.Empty(model.LastEvents);
        Assert.NotEqual("", model.Message);
    }

    [Fact]
    public void AMindProbesUseLineAimsAtAUnitAndTheClickProbesIt()
    {
        var (arena, held) = Holding(Probe);
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        Pick(model, BattleAimKind.Use);
        // The probe takes a target: it aims and no command went out.
        Assert.Equal((held.Id, BattleAimKind.Use), model.Aiming);
        Assert.Empty(Of(sent));
        var alien = arena.Alien.Position!.Value;
        model.Target(alien.X, alien.Y, force: false);
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.Use, held.Id, alien), (attack.Kind, attack.ItemId, attack.Target));
        // primaryAction pushes the page and cancels the current action: the aim is over.
        Assert.Null(model.Aiming);
        var probe = Assert.Single(model.LastEvents.OfType<MindProbed>()).Probe;
        Assert.Equal((arena.Alien.Id, BattleFaction.Hostile), (probe.UnitId, probe.Faction));
    }

    [Fact]
    public void ThePsiButtonAimsTheSpecialAmpsPanicAndTheClickSendsThePsiAttack()
    {
        var (arena, _) = Holding(Amp);
        var special = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Soldier.Id, Slot = "", IsSpecialWeapon = true };
        arena.Battle.AddItem(special);
        arena.Soldier.SpecialWeaponIds.Add(special.Id);
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        Assert.Equal(new BattlePsiButtonView(special.Id, BattleAimKind.Panic), model.SelectedUnit!.PsiButton);
        model.PsiButton();
        Assert.Equal((special.Id, BattleAimKind.Panic), model.Aiming);
        var alien = arena.Alien.Position!.Value;
        model.Target(alien.X, alien.Y, force: false);
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.Panic, special.Id, alien, ""), (attack.Kind, attack.ItemId, attack.Target, attack.Skill));
        Assert.Contains(model.LastEvents, static raised => raised is PsiAttackNoticed { Notice: BattlePsiNotice.MoraleAttack });
        // The aim stays after a psi attack, as after a shot; the psi line of the hand's amp aims too, and its click sends its kind.
        Assert.Equal((special.Id, BattleAimKind.Panic), model.Aiming);
        sent.Clear();
        // The right click cancels the aim.
        model.CancelLast();
        Assert.Null(model.Aiming);
        Assert.Equal("", model.Message);
        Pick(model, BattleAimKind.MindControl);
        model.Target(alien.X, alien.Y, force: false);
        Assert.Equal(BattleAimKind.MindControl, Assert.IsType<Attack>(Assert.Single(Of(sent))).Kind);
        // The attack worked: the alien changed sides and is under the soldier's control.
        Assert.Contains(model.LastEvents, raised => raised is UnitMindControlled taken && (taken.UnitId, taken.ControllerUnitId) == (arena.Alien.Id, arena.Soldier.Id));
        Assert.Equal(BattleFaction.Player, arena.Alien.Faction);
    }

    [Fact]
    public void ThePsiButtonIsNotShownForTheSpecialButtonsAmpOrWithoutOneAndAimsNothing()
    {
        var (arena, _) = Holding(Amp);
        var model = ModelOf(arena);
        // The amp in the hand is no special weapon: no button, and the key aims nothing and says nothing.
        Assert.Null(model.SelectedUnit!.PsiButton);
        model.PsiButton();
        Assert.Equal(("", true), (model.Message, model.Aiming is null));
        // An amp that costs nothing to panic or use gives no button either.
        var (free, _) = Holding(Amp.Replace("costPanic: {time: 20}", "costPanic: {time: 0}", StringComparison.Ordinal).Replace("costUse: {time: 30}", "costUse: {time: 0}", StringComparison.Ordinal));
        var special = new BattleItem(free.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = free.Soldier.Id, Slot = "", IsSpecialWeapon = true };
        free.Battle.AddItem(special);
        free.Soldier.SpecialWeaponIds.Add(special.Id);
        Assert.Null(ModelOf(free).SelectedUnit!.PsiButton);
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
        var model = ModelOf(arena, sent);
        model.OpenSkills();
        var menu = Assert.IsType<BattleSkillMenuView>(model.SkillMenu);
        Assert.Equal((BattleAimKind.AimedShot, gun.Id), (menu.Items[0].Kind, menu.Items[0].ItemId));
        model.CloseSkillMenu();
        Assert.Null(model.SkillMenu);
        PickSkill(model);
        Assert.Equal(new UseSkill(arena.Soldier.Id, "SKILL_AIM"), Of(sent).Single());
        Assert.Null(model.SkillMenu);
        Assert.Equal(((gun.Id, BattleAimKind.AimedShot), "SKILL_AIM"), (model.Aiming!.Value, model.AimingSkill));
        // The aim survives the refresh although the skill's weapon is not chosen from the hands' menu, and the click's attack names the skill and pays its cost, not the weapon's.
        sent.Clear();
        var alien = arena.Alien.Position!.Value;
        var before = arena.Soldier.TimeUnits;
        model.Target(alien.X, alien.Y, force: false);
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.AimedShot, gun.Id, alien, "SKILL_AIM"), (attack.Kind, attack.ItemId, attack.Target, attack.Skill));
        Assert.Equal(before - 7, arena.Soldier.TimeUnits);
        Assert.Contains(model.LastEvents, static raised => raised is UnitFired);
    }

    [Fact]
    public void ASkillWithNoActionEndsWithItsEventsAndStartsNoAim()
    {
        var (arena, _) = WithSkill("  - type: SKILL_NONE\n    costUse: {time: 7}\n");
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        PickSkill(model);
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
        var model = ModelOf(arena);
        PickSkill(model);
        Assert.Equal(("battle.attack-refused", true), (model.Message, model.Aiming is null));
    }

    [Fact]
    public void ATurnSkillAimsAndItsClickTurnsTheUnitWithTheSkillNamedInTheAttack()
    {
        var (arena, gun) = WithSkill("  - type: SKILL_TURN\n    targetMode: 1\n    battleType: 1\n    costUse: {time: 7}\n");
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        PickSkill(model);
        Assert.Equal(((gun.Id, BattleAimKind.Turn), "SKILL_TURN"), (model.Aiming!.Value, model.AimingSkill));
        sent.Clear();
        var soldier = arena.Soldier.RequiredPosition;
        // The cursor of a turn shows no shot's numbers (the rules answer none).
        Assert.Null(TryAimAt(arena, model, soldier.X, soldier.Y - 3));
        model.Target(soldier.X, soldier.Y - 3, force: false);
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
        var model = ModelOf(arena, sent);
        model.PrimeTurns = 4;
        PickSkill(model);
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
        var model = ModelOf(arena);
        model.OpenMenu(true);
        Assert.False(model.Menu!.FuseSettable);
        model.PrimeTurns++;
        model.PrimeTurns++;
        model.Choose(BattleAimKind.Prime);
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
        var model = ModelOf(arena, sent);
        model.OpenMenu(true);
        Assert.True(model.Choose(model.Menu!.Items[0].Kind));
        Assert.NotNull(model.Aiming);
        sent.Clear();
        PickSkill(model);
        Assert.Equal(new UseSkill(arena.Soldier.Id, "SKILL_PRIME", 0, true), Of(sent).Single());
        Assert.Equal(((gun.Id, BattleAimKind.Prime), "SKILL_PRIME"), (model.Aiming!.Value, model.AimingSkill));
        Assert.Equal((-1, 100), (gun.FuseTimer, arena.Soldier.TimeUnits));
        sent.Clear();
        var soldier = arena.Soldier.RequiredPosition;
        model.Target(soldier.X, soldier.Y - 3, force: false);
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.Prime, "SKILL_PRIME", true), (attack.Kind, attack.Skill, attack.TurnOnly));
        Assert.Equal((0, -1, 98), (arena.Soldier.Direction, gun.FuseTimer, arena.Soldier.TimeUnits));
        Assert.NotNull(model.Aiming);
    }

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

    // ---- the psi button ----

    [Fact]
    public void ThePsiButtonAimsTheAmpsOwnUseWhenThePanicCostsNothingAndDoesNothingWhileALaunchHasWaypoints()
    {
        var (free, special) = WithAmp(Amp.Replace("costPanic: {time: 20}", "costPanic: {time: 0}", StringComparison.Ordinal));
        var freeModel = ModelOf(free);
        Assert.Equal(new BattlePsiButtonView(special.Id, BattleAimKind.Use), freeModel.SelectedUnit!.PsiButton);
        freeModel.PsiButton();
        Assert.Equal((special.Id, BattleAimKind.Use), freeModel.Aiming);

        // psiButtonAction returns while waypoints are set (a misclick): the launch aim and its waypoint stay.
        var (arena, _) = WithAmp(gun: Launcher);
        var model = ModelOf(arena);
        Pick(model, BattleAimKind.Launch);
        var alien = arena.Alien.Position!.Value;
        model.Target(alien.X, alien.Y, force: false);
        Assert.Single(model.Waypoints);
        model.PsiButton();
        Assert.Equal(BattleAimKind.Launch, model.Aiming!.Value.Kind);
        Assert.Single(model.Waypoints);
    }

    // ---- skills ----

    private const string Hit = "  - type: SKILL_HIT\n    targetMode: 10\n    battleType: 1\n    costUse: {time: 7}\n";
    private const string Aim = "  - type: SKILL_AIM\n    targetMode: 9\n    battleType: 1\n    costUse: {time: 7}\n";

    [Fact]
    public void AHitSkillStrikesAtOnceWithTheSkillNamedAndPaid()
    {
        var (arena, gun) = BattleSkillTests.Open(Hit, distance: 1);
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        PickSkill(model);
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
        var model = ModelOf(arena);
        model.OpenMenu(true);
        model.Choose(BattleAimKind.Prime);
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
        var model = ModelOf(arena);
        model.OpenMenu(true);
        model.PrimeTurns++;
        model.PrimeTurns++;
        grenade.FuseTimer = 3;
        model.Choose(BattleAimKind.Prime);
        Assert.NotEqual("", model.Message);
        Assert.Equal((2, 3), (model.PrimeTurns, grenade.FuseTimer));
    }

    [Fact]
    public void APrimeRefusedForTheTimeUnitsStillLeavesTheFixedFuseTheValueAPrimingSkillUses()
    {
        // The value is set once the research and use checks passed and the time units are paid after (handleNonTargetAction): a shortfall is the action's result, the value stays.
        var (arena, grenade) = BattleThrowingTests.Load("fuseType: 30");
        arena.Soldier.TimeUnits = 0;
        var model = ModelOf(arena);
        model.OpenMenu(true);
        model.Choose(BattleAimKind.Prime);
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
        var model = ModelOf(arena, sent);
        PickSkill(model);
        Assert.Equal(BattleAimKind.AimedShot, model.Aiming!.Value.Kind);
        PickSkill(model, 1);
        Assert.Equal(((amp.Id, BattleAimKind.Use), "SKILL_PSIUSE"), (model.Aiming!.Value, model.AimingSkill));
        sent.Clear();
        var alien = arena.Alien.Position!.Value;
        model.Target(alien.X, alien.Y, force: false);
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.Use, false), (attack.Kind, attack.TurnOnly));
    }

    [Fact]
    public void ASkillTheRulesCouldNotPayChosenWhileAnAimIsInProgressKeepsAnAimWhoseClickOnlyTurnsAndAHitThatCouldNotPayMakesItNone()
    {
        var (arena, gun) = BattleSkillTests.Open(Aim + Hit, distance: 1);
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        PickSkill(model);
        Assert.NotNull(model.Aiming);
        arena.Soldier.TimeUnits = 3;
        PickSkill(model, 1);
        Assert.Equal((((gun.Id, BattleAimKind.Hit), "SKILL_HIT"), "STR_NOT_ENOUGH_TIME_UNITS"), ((model.Aiming!.Value, model.AimingSkill), model.Message));
        sent.Clear();
        var soldier = arena.Soldier.RequiredPosition;
        model.Target(soldier.X, soldier.Y - 3, force: false);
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
        var model = ModelOf(arena, sent);
        arena.Soldier.TimeUnits = 5;
        arena.Soldier.SetDirection(6);
        PickSkill(model);
        Assert.Equal((((gun.Id, BattleAimKind.AimedShot), "SKILL_AIM"), ""), ((model.Aiming!.Value, model.AimingSkill), model.Message));
        sent.Clear();
        var alien = arena.Alien.RequiredPosition;
        model.Target(alien.X, alien.Y, force: false);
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
        var model = ModelOf(arena, sent);
        PickSkill(model);
        PickSkill(model, 1);
        Assert.Equal(new BattleSkillAim("SKILL_HIT", BattleAimKind.Hit, gun.Id, true, false), arena.Soldier.SkillAim);
        sent.Clear();
        model.CancelLast();
        Assert.Null(model.Aiming);
        Assert.Equal(new CancelAction(arena.Soldier.Id), Of(sent).Single());
        Assert.Null(arena.Soldier.SkillAim);
        // A weapon's own aim is the client's alone: its cancel sends nothing.
        Pick(model, BattleAimKind.AimedShot);
        sent.Clear();
        model.CancelLast();
        Assert.Null(model.Aiming);
        Assert.Empty(Of(sent));
    }

    [Fact]
    public void AnActionMenuAimStartedAfterTheClientDroppedASkillsAimEndsTheAimTheHostKept()
    {
        var (arena, gun) = BattleSkillTests.Open(Aim + Hit, distance: 1);
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        PickSkill(model);
        PickSkill(model, 1);
        Assert.NotNull(arena.Soldier.SkillAim);
        // The client's aim ends without telling the host (nothing sent), then a weapon's own aim replaces the action.
        model.CancelAim();
        sent.Clear();
        Pick(model, BattleAimKind.AimedShot);
        Assert.Contains(new CancelAction(arena.Soldier.Id), Of(sent));
        Assert.Null(arena.Soldier.SkillAim);
    }

    [Fact]
    public void AHitSkillChosenWhileAnAimIsInProgressStrikesNothingAndItsNextClickOnlyTurnsTheUnit()
    {
        // The skill menu leaves targeting set, handleNonTargetAction does nothing and the click goes through primaryAction's last branch: the unit turns and no melee state runs.
        var (arena, gun) = BattleSkillTests.Open(Aim + Hit, distance: 1);
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        PickSkill(model);
        Assert.NotNull(model.Aiming);
        sent.Clear();
        var health = arena.Alien.Health;
        PickSkill(model, 1);
        Assert.Equal(new UseSkill(arena.Soldier.Id, "SKILL_HIT", 0, true), Of(sent).Single());
        Assert.Equal(((gun.Id, BattleAimKind.Hit), "SKILL_HIT"), (model.Aiming!.Value, model.AimingSkill));
        Assert.Equal((health, 100), (arena.Alien.Health, arena.Soldier.TimeUnits));
        sent.Clear();
        var soldier = arena.Soldier.RequiredPosition;
        model.Target(soldier.X, soldier.Y - 3, force: false);
        var attack = Assert.IsType<Attack>(Assert.Single(Of(sent)));
        Assert.Equal((BattleAimKind.Hit, "SKILL_HIT", true), (attack.Kind, attack.Skill, attack.TurnOnly));
        Assert.Equal(health, arena.Alien.Health);
        Assert.NotNull(model.Aiming);
    }

    [Fact]
    public void AMedikitSkillChosenWhileAnAimIsInProgressIsUsedAndLeavesAnAimWhoseClickOnlyTurnsTheUnit()
    {
        var (arena, gun) = BattleSkillTests.Open(Aim + "  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n");
        var kit = BattleSkillTests.CarryKit(arena, "MED");
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        PickSkill(model);
        Assert.Equal((gun.Id, BattleAimKind.AimedShot), model.Aiming!.Value);
        PickSkill(model, 1);
        Assert.Contains(model.LastEvents, raised => raised is MedikitOpened opened && opened.ItemId == kit.Id);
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
        var model = ModelOf(arena, sent);
        PickSkill(model);
        Assert.Equal(((amp.Id, BattleAimKind.Panic), "SKILL_PANIC"), (model.Aiming!.Value, model.AimingSkill));
        var alien = arena.Alien.Position!.Value;
        model.Target(alien.X, alien.Y, force: false);
        var attack = sent.OfType<Attack>().Single();
        Assert.Equal((BattleAimKind.Panic, amp.Id, "SKILL_PANIC"), (attack.Kind, attack.ItemId, attack.Skill));
        Assert.Equal(93, arena.Soldier.TimeUnits);
        Assert.Contains(model.LastEvents, static raised => raised is PsiAttackNoticed { Notice: BattlePsiNotice.MoraleAttack });
    }

    [Fact]
    public void ASkillsLaunchOfALauncherInTheBackpackTakesTheLaunchersWaypointsAndFiresThemWithTheSkillNamed()
    {
        var (arena, gun) = BattleSkillTests.Open("  - type: SKILL_LAUNCH\n    targetMode: 12\n    battleType: 1\n    costUse: {time: 7}\n", gun: "accuracyAimed: 100\nwaypoints: 3");
        gun.Slot = "STR_BACK_PACK";
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        PickSkill(model);
        Assert.Equal((gun.Id, BattleAimKind.Launch), model.Aiming);
        // The launcher is not in a hand, so its limit comes with the choice: three waypoints, a fourth click is ignored (primaryAction's maxWaypoints).
        var alien = arena.Alien.Position!.Value;
        for (var click = 0; click < 4; click++) model.Target(alien.X, alien.Y, force: false);
        Assert.Equal(3, model.Waypoints.Count);
        model.Launch();
        var attack = sent.OfType<Attack>().Single();
        Assert.Equal((BattleAimKind.Launch, 3, "SKILL_LAUNCH", 93), (attack.Kind, attack.Waypoints!.Count, attack.Skill, arena.Soldier.TimeUnits));
    }

    [Fact]
    public void ASkillsAutoShotOfAWeaponInTheBackpackStartsTheSprayTheWeaponAllows()
    {
        var (arena, gun) = BattleSkillTests.Open("  - type: SKILL_AUTO\n    targetMode: 7\n    battleType: 1\n    costUse: {time: 7}\n", gun: BattleSkillTests.Rifle + "\nsprayWaypoints: 4");
        gun.Slot = "STR_BACK_PACK";
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        PickSkill(model);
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
            var model = ModelOf(arena);
            PickSkill(model);
            var alien = arena.Alien.Position!.Value;
            var aim = AimAt(arena, model, alien.X, alien.Y);
            Assert.Equal((gun.Id, 7, true), (aim.ItemId, aim.TimeUnits, aim.CanPay));
        }
    }

    [Fact]
    public void ADismissedSkillMenuLeavesTheAimThatWasInProgressAndAChoiceReplacesIt()
    {
        var (arena, gun) = BattleSkillTests.Open(Aim);
        var sent = new List<ICampaignCommand>();
        var model = ModelOf(arena, sent);
        Pick(model, BattleAimKind.AimedShot);
        model.OpenSkills();
        Assert.NotNull(model.SkillMenu);
        Assert.Equal((gun.Id, BattleAimKind.AimedShot), model.Aiming);
        model.CloseSkillMenu();
        Assert.Equal((null, (gun.Id, BattleAimKind.AimedShot), ""), (model.SkillMenu, model.Aiming!.Value, model.AimingSkill));
        Assert.Empty(sent.OfType<Attack>());
        // A line chooses the skill, whose aim replaces the weapon's.
        PickSkill(model);
        Assert.Equal("SKILL_AIM", model.AimingSkill);
        Assert.Equal(new UseSkill(arena.Soldier.Id, "SKILL_AIM", 0, true), sent.OfType<UseSkill>().Single());
    }

    [Fact]
    public void AnotherSelectionEndsASkillsMenuAndItsAim()
    {
        var (arena, _) = BattleSkillTests.Open(Aim);
        var other = BattleItemUseTests.Extra(arena, BattleFaction.Player, 12, 12);
        var model = ModelOf(arena);
        model.OpenSkills();
        Assert.NotNull(model.SkillMenu);
        Assert.True(model.Select(other.Id));
        Assert.Null(model.SkillMenu);
        Assert.True(model.Select(arena.Soldier.Id));
        PickSkill(model);
        Assert.Equal("SKILL_AIM", model.AimingSkill);
        Assert.True(model.Select(other.Id));
        Assert.Equal((null, ""), (model.Aiming, model.AimingSkill));
    }

    [Fact]
    public void ASkillThatAScriptPaidForAndCouldNotContinueShowsTheNeedsItemMessage()
    {
        var (arena, _) = BattleSkillTests.Open("  - type: SKILL_MELEE\n    targetMode: 10\n    battleType: 3\n    costUse: {time: 7}\n");
        var model = ModelOf(arena);
        // The runtime takes the battle's hooks when it is made, so the script is set after the client.
        arena.Battle.Hooks = new BattleSkillTests.SkillHook { Change = static values => values with { SpendCost = true } };
        PickSkill(model);
        Assert.Equal(("STR_SKILL_NEEDS_ITEM", "STR_SKILL_NEEDS_ITEM", 93, true), (model.Message, model.Message, arena.Soldier.TimeUnits, model.Aiming is null));
    }
}
