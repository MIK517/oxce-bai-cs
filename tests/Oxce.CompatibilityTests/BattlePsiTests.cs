using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleDamageTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S13: psi (<c>PsiAttackBState</c>, the psi form of <c>ExplosionBState</c>, <c>psiAttackCalculate</c> and <c>psiAttack</c>, <c>getPsiAccuracy</c>, the
/// psi defence, <c>primaryAction</c>'s psi branch and the amp's menu lines) on the flat arena of the damage tests. The soldier holds a psi amp: an accuracy of 30 for each
/// action, a multiplier of 0 (no psi strength), 25 time units to mind control and 20 to panic; the alien (no psi stats, so a defence of 30) stands five tiles east. A
/// <see cref="ScriptedDraws"/> source gives the roll (0 to 55): with these values a roll of 0 fails and a roll of 10 succeeds (the weapon's dropoff takes 5 at five tiles).
/// </summary>
public sealed class BattlePsiTests
{
    private const string GunText = "- type: GUN\n    battleType: 1\n    compatibleAmmo: [CLIP]\n    weight: 1";
    private const string ClipText = "- type: CLIP\n    battleType: 2\n    clipSize: 12\n    weight: 1";
    private const string Amp = "- type: GUN\n    battleType: 9\n    weight: 1\n    accuracyMindControl: 30\n    accuracyPanic: 30\n    accuracyUse: 30\n    costMindControl: {time: 25}\n    costPanic: {time: 20}";
    private static readonly BattleViewer Player = BattleViewer.LocalPlayer;

    /// <summary>The roll that succeeds at five tiles (30 + 10 - 30 - 5 is above 0); a roll of 0 fails.</summary>
    private const int Success = 10;

    private static (Arena Arena, BattleItem Amp) Psi(string amp = Amp, string alienExtra = "", string unitExtra = "", int distance = 5, Func<string, string>? more = null)
    {
        var arena = Duel(alienExtra: alienExtra, unitExtra: unitExtra, more: rules =>
        {
            rules = Replaced(rules, GunText, amp);
            return more is null ? rules : more(rules);
        });
        arena.Stand(arena.Alien, 10 + distance, 10, 6);
        arena.See();
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 100, PsiSkill = 50, PsiStrength = 0 };
        arena.Soldier.SoldierPsiSkill = 50;
        arena.Soldier.TimeUnits = 100;
        arena.Alien.Stats = arena.Alien.Stats with { PsiSkill = 0, PsiStrength = 0, TimeUnits = 60 };
        arena.Alien.Morale = 100;
        arena.Battle.Random = new ScriptedDraws(Success);
        return (arena, AmpFor(arena, arena.Soldier));
    }

    private static BattleItem AmpFor(Arena arena, BattleUnit unit)
    {
        foreach (var item in arena.Battle.InventoryOf(unit).ToList()) arena.Battle.RemoveItem(item);
        var amp = new BattleItem(arena.Battle.TakeItemId(), "GUN") { OwnerUnitId = unit.Id, Slot = "STR_RIGHT_HAND" };
        arena.Battle.AddItem(amp);
        return amp;
    }

    private static CampaignReason? Act(Arena arena, BattleItem amp, BattleAimKind kind, BattleResearchGate? research = null) =>
        arena.Battle.PsiAttackAction(research ?? BattleResearchGate.Everything, arena.Soldier.Id, amp.Id, kind, arena.Alien.Position!.Value);

    private static BattleAttack Attack(Arena arena, BattleItem amp, BattleActionType type) => new(type, arena.Soldier, amp, amp);

    // ---- the calculation ----

    [Fact]
    public void TheStrengthIsTheAmpsAccuracyAndARollAgainstThirtyAndTheDefenceLessTheDistanceDropoff()
    {
        var (arena, amp) = Psi();
        // An accuracy of 30, a multiplier of 0, a defence of 30, and the dropoff of 1 per tile past the aimed range of 0: five tiles are 5 accuracy.
        Assert.Equal(30, arena.Battle.PsiAccuracy(Attack(arena, amp, BattleActionType.Panic)));
        Assert.Equal(0, arena.Battle.PsiAccuracy(Attack(arena, amp, BattleActionType.AimedShot)));
        foreach (var (roll, expected) in new[] { (0, -5), (1, -4), (35, 30), (55, 50) })
        {
            arena.Battle.Random = new ScriptedDraws(roll);
            Assert.Equal(expected, arena.Battle.PsiAttackCalculate(Attack(arena, amp, BattleActionType.Panic), arena.Alien));
        }
        Assert.Equal(0, arena.Battle.PsiAttackCalculate(Attack(arena, amp, BattleActionType.Panic), null));
    }

    [Fact]
    public void ThePsiMultiplierDefaultsToTheSkillTimesTheStrengthAndTheVictimsDefenceIsItsStrengthAndAFifthOfItsSkillPlusAnyArmorBonus()
    {
        var (arena, amp) = Psi(alienExtra: "    psiDefence:\n      flatOne: 20\n      psiStrength: 1\n      psiSkill: 0.2\n", distance: 1);
        arena.Soldier.Stats = arena.Soldier.Stats with { PsiStrength = 100 };
        arena.Alien.Stats = arena.Alien.Stats with { PsiStrength = 10, PsiSkill = 50 };
        // 0.02 * 50 * 100 = 100 of multiplier on top of the 30; the defence is 30 + 20 + 10 + 10.
        Assert.Equal(130, arena.Battle.PsiAccuracy(Attack(arena, amp, BattleActionType.Panic)));
        arena.Battle.Random = new ScriptedDraws(0);
        Assert.Equal(130 - 70 - 1, arena.Battle.PsiAttackCalculate(Attack(arena, amp, BattleActionType.Panic), arena.Alien));
    }

    [Fact]
    public void TheScriptsAndBonusesRunAtTheReferencesPlaces()
    {
        var (arena, amp) = Psi();
        var recorder = new Recorder { ItemResult = 7 };
        arena.Battle.Hooks = recorder;
        arena.Battle.Random = new ScriptedDraws(40);
        Assert.Equal(7, arena.Battle.PsiAttackCalculate(Attack(arena, amp, BattleActionType.Panic), arena.Alien));
        // The accuracy bonus and the defence are read first; the item's script gets the default result, the unit's the item's.
        Assert.Equal(["Accuracy 0", "PsiDefence 0", "item 30 30 40 80 5 35", "unit 7"], recorder.Calls);
        recorder = new Recorder { UnitResult = 0 };
        arena.Battle.Hooks = recorder;
        arena.Battle.Random = new ScriptedDraws(55);
        Assert.Equal(0, arena.Battle.PsiAttackCalculate(Attack(arena, amp, BattleActionType.Panic), arena.Alien));
    }

    private sealed class Recorder : IBattleHooks
    {
        public List<string> Calls { get; } = [];

        public int ItemResult { get; set; } = int.MinValue;

        public int UnitResult { get; set; } = int.MinValue;

        public int TryPsiAttackItem(BattleState battle, in BattleAttack attack, BattleUnit victim, int attackStrength, int defenseStrength, int roll, int distance, int distanceReduction, int result)
        {
            Calls.Add($"item {attackStrength} {defenseStrength} {roll} {distance} {distanceReduction} {result}");
            return ItemResult == int.MinValue ? result : ItemResult;
        }

        public int TryPsiAttackUnit(BattleState battle, in BattleAttack attack, BattleUnit victim, int attackStrength, int defenseStrength, int result)
        {
            Calls.Add($"unit {result}");
            return UnitResult == int.MinValue ? result : UnitResult;
        }

        public int StatBonus(BattleStatBonusKind kind, BattleUnit? unit, BattleItem? item, int value)
        {
            if (kind is BattleStatBonusKind.Accuracy or BattleStatBonusKind.PsiDefence) Calls.Add($"{kind} {value}");
            return value;
        }
    }

    // ---- a panic ----

    [Fact]
    public void APanicThatSucceedsPaysTheCostCutsTheMoraleNamesTheControllerCreditsTheKillOnceAndTrainsTheAttacker()
    {
        var (arena, amp) = Psi();
        Assert.Null(Act(arena, amp, BattleAimKind.Panic));
        Assert.Equal(80, arena.Soldier.TimeUnits);
        // The morale loss is the whole 100 cut by the bravery of 0 (110 percent): the morale cannot go below 0.
        Assert.Equal((0, arena.Soldier.Id, BattleFaction.Hostile), (arena.Alien.Morale, arena.Alien.MindControllerId, arena.Alien.Faction));
        var kill = Assert.Single(arena.Soldier.Statistics.Kills);
        Assert.Equal(((int)BattleUnitStatus.Panicking, arena.Alien.Id, "GUN", (int)BattleFaction.Hostile), (kill.Status, kill.Id, kill.Weapon, kill.Faction));
        Assert.Equal(3, arena.Soldier.Experience.PsiSkill);
        var events = arena.Battle.Events.Drain();
        Assert.Equal(new UnitPsiAttacked(arena.Soldier.Id, amp.Id, arena.Alien.Id, BattleAimKind.Panic, true), Assert.Single(events));
        // A second panic of the same unit credits nothing more.
        arena.Battle.Random = new ScriptedDraws(Success);
        Assert.Null(Act(arena, amp, BattleAimKind.Panic));
        Assert.Single(arena.Soldier.Statistics.Kills);
    }

    [Fact]
    public void AFailedPanicStillPaysAndTrainsOnceAndChangesNothingElse()
    {
        var (arena, amp) = Psi();
        arena.Battle.Random = new ScriptedDraws(0);
        Assert.Null(Act(arena, amp, BattleAimKind.Panic));
        Assert.Equal(80, arena.Soldier.TimeUnits);
        Assert.Equal((100, 0, BattleFaction.Hostile), (arena.Alien.Morale, arena.Alien.MindControllerId, arena.Alien.Faction));
        Assert.Empty(arena.Soldier.Statistics.Kills);
        Assert.Equal(1, arena.Soldier.Experience.PsiSkill);
        Assert.Equal(new UnitPsiAttacked(arena.Soldier.Id, amp.Id, arena.Alien.Id, BattleAimKind.Panic, false), Assert.Single(arena.Battle.Events.Drain()));
    }

    [Fact]
    public void ASoldierWithNoNaturalPsiSkillTrainsNothingAndAnAmpWithAnExperienceModeAwardsThatModeOnlyOnAPanicOrAMindControl()
    {
        var (arena, amp) = Psi();
        arena.Soldier.SoldierPsiSkill = 0;
        Assert.Null(Act(arena, amp, BattleAimKind.Panic));
        Assert.Equal(0, arena.Soldier.Experience.PsiSkill);

        // Mode 28 trains psi strength and psi skill, once, by the awardExperience rules (a hostile victim by birth and in fact).
        var (mode, modeAmp) = Psi(amp: Amp + "\n    experienceTrainingMode: 28");
        Assert.Null(Act(mode, modeAmp, BattleAimKind.Panic));
        Assert.Equal((1, 1), (mode.Soldier.Experience.PsiStrength, mode.Soldier.Experience.PsiSkill));
        // The default mode's trainings do not run at all for a mode that is not the default.
    }

    [Fact]
    public void TheVictimsPsiStrengthTrainsOnlyUnderTheOptionForAWeaponThatNeedsPsiAndAFailureTrainsItToo()
    {
        var (arena, amp) = Psi();
        arena.Battle.Options = BattleOptions.Default with { AllowPsiStrengthImprovement = true };
        Assert.Null(Act(arena, amp, BattleAimKind.Panic));
        Assert.Equal(1, arena.Alien.Experience.PsiStrength);
        arena.Battle.Random = new ScriptedDraws(0);
        Assert.Null(Act(arena, amp, BattleAimKind.Panic));
        Assert.Equal(3, arena.Alien.Experience.PsiStrength);
        var (off, offAmp) = Psi();
        Act(off, offAmp, BattleAimKind.Panic);
        Assert.Equal(0, off.Alien.Experience.PsiStrength);
    }

    [Fact]
    public void AMindControlIsRefusedBeforeAnyChangeWhenAUnitsRecoveryIsScriptedAndAPanicIsNot()
    {
        var (arena, amp) = Psi(alienExtra: "    recovery: {time: \"return bonus;\"}\n");
        var mind = new Attack(arena.Soldier.Id, amp.Id, BattleAimKind.MindControl, Target: arena.Alien.Position!.Value);
        var revision = arena.Battle.Revision;
        Assert.Equal("battle.turn-recovery-script-unsupported", Refusal(arena.Campaign, mind));
        Assert.Equal((100, BattleFaction.Hostile, revision), (arena.Soldier.TimeUnits, arena.Alien.Faction, arena.Battle.Revision));
        // The psi amp's own use line never reaches psiAttack (BA_USE is handled elsewhere) and a panic recovers nothing: neither is refused.
        Assert.DoesNotContain(arena.Campaign.Execute(mind with { Kind = BattleAimKind.Use }).Events, static e => e is CampaignActionBlocked { Code: "battle.turn-recovery-script-unsupported" });
        Assert.DoesNotContain(arena.Campaign.Execute(mind with { Kind = BattleAimKind.Panic }).Events, static e => e is CampaignActionBlocked { Code: "battle.turn-recovery-script-unsupported" });
        // A sleeping unit's scripted recovery is the wake-up's, not the mind control's.
        var (asleep, asleepAmp) = Psi(alienExtra: "    recovery: {time: \"return bonus;\"}\n");
        asleep.Alien.Status = BattleUnitStatus.Unconscious;
        Assert.DoesNotContain(asleep.Campaign.Execute(new Attack(asleep.Soldier.Id, asleepAmp.Id, BattleAimKind.MindControl, Target: asleep.Alien.Position!.Value)).Events,
            static e => e is CampaignActionBlocked { Code: "battle.turn-recovery-script-unsupported" });
        // A battle with no scripted recovery mind controls as before.
        var (plain, plainAmp) = Psi();
        Assert.DoesNotContain(plain.Campaign.Execute(new Attack(plain.Soldier.Id, plainAmp.Id, BattleAimKind.MindControl, Target: plain.Alien.Position!.Value)).Events,
            static e => e is CampaignActionBlocked);
        Assert.Equal(BattleFaction.Player, plain.Alien.Faction);
    }

    // ---- a mind control ----

    [Fact]
    public void AMindControlGivesTheUnitToTheAttackersSideAndControllerRestoresItsTimeUnitsAndAbortsItsActionUntilItsOwnTurnComes()
    {
        var (arena, amp) = Psi();
        arena.Alien.TimeUnits = 0;
        arena.Alien.DontReselect = true;
        Assert.Null(Act(arena, amp, BattleAimKind.MindControl));
        var alien = arena.Alien;
        Assert.Equal(75, arena.Soldier.TimeUnits);
        Assert.Equal((BattleFaction.Player, BattleFaction.Hostile, arena.Soldier.Id), (alien.Faction, alien.OriginalFaction, alien.MindControllerId));
        Assert.Equal(arena.Soldier.Controller, alien.Controller);
        Assert.Equal(BattleController.Ai, alien.HomeController);
        Assert.True(alien.TimeUnits > 0);
        Assert.False(alien.DontReselect);
        Assert.Equal(BattleUnitStatus.Standing, alien.Status);
        var kill = Assert.Single(arena.Soldier.Statistics.Kills);
        Assert.Equal(((int)BattleUnitStatus.Turning, alien.Id), (kill.Status, kill.Id));
        var events = arena.Battle.Events.Drain();
        Assert.Equal([new UnitPsiAttacked(arena.Soldier.Id, amp.Id, alien.Id, BattleAimKind.MindControl, true),
            new UnitMindControlled(alien.Id, arena.Soldier.Id, BattleFaction.Player, arena.Soldier.Controller.PlayerSlot)], events);

        // The unit now answers to the player's slot, and its own side gets it back at its turn: it recovers nothing then.
        alien.TimeUnits = 7;
        arena.Battle.PrepareNewTurn(alien, new UnitEquipment(arena.Battle, arena.Rules, new Oxce.Core.Random.SplitMix64RandomSource(1)), null, fullProcess: true);
        Assert.Equal((BattleFaction.Hostile, 7), (alien.Faction, alien.TimeUnits));
        Assert.Equal((BattleController.Ai, null), (alien.Controller, alien.HomeController));
    }

    [Fact]
    public void AMindControlClearsTheVictimsWishToEndItsTurn()
    {
        var (arena, amp) = Psi();
        var ai = arena.Alien.Ai ??= new BattleAiState(BattleFaction.Hostile, arena.Alien.TimeUnits);
        ai.WantToEndTurn = true;
        Assert.Null(Act(arena, amp, BattleAimKind.MindControl));
        Assert.False(ai.WantToEndTurn);
    }

    [Fact]
    public void AControllerOfAnotherPlayersSlotComesBackToItsOwner()
    {
        var (arena, amp) = Psi();
        arena.Alien.Controller = BattleController.Human(3);
        Act(arena, amp, BattleAimKind.MindControl);
        Assert.Equal(arena.Soldier.Controller, arena.Alien.Controller);
        arena.Battle.PrepareNewTurn(arena.Alien, new UnitEquipment(arena.Battle, arena.Rules, new Oxce.Core.Random.SplitMix64RandomSource(1)), null, fullProcess: true);
        Assert.Equal(BattleController.Human(3), arena.Alien.Controller);
    }

    [Fact]
    public void AMindControlThatConvertsToCivilianTurnsAHostileUnitNeutralInsteadOfToTheAttackersSide()
    {
        var (arena, amp) = Psi(amp: Amp + "\n    convertToCivilian: true");
        Assert.Null(Act(arena, amp, BattleAimKind.MindControl));
        Assert.Equal((BattleFaction.Neutral, BattleController.Ai, arena.Soldier.Id), (arena.Alien.Faction, arena.Alien.Controller, arena.Alien.MindControllerId));
    }

    [Fact]
    public void AControlledUnitIsSelectableByThePlayerAtOnceAndItsSlotSavesTheSelection()
    {
        var (arena, amp) = Psi();
        // Before the control it is a unit of the other side: no command of the player's names it.
        Assert.NotNull(arena.Battle.Select(arena.Alien.Id, out _));
        Act(arena, amp, BattleAimKind.MindControl);
        Assert.Null(arena.Battle.Select(arena.Alien.Id, out var saved));
        Assert.True(saved);
        Assert.Equal(arena.Alien.Id, arena.Battle.SelectedUnitId);
    }

    // ---- the checks of the action ----

    [Fact]
    public void ARefusalChangesNothingAndIsNamed()
    {
        // Each case: the rules, the change to make, the refusal code and its message.
        (string Amp, string UnitExtra, Action<Arena> Change, BattleAimKind Kind, string Code, string Message)[] cases =
        [
            (Amp, "    canBeMindControlled: false\n", static _ => { }, BattleAimKind.MindControl, "battle.psi-target-not-allowed", ""),
            (Amp, "    canPanic: false\n", static _ => { }, BattleAimKind.Panic, "battle.psi-target-not-allowed", ""),
            // canBeMindControlled does not keep a panic away, canPanic does not keep a mind control away (checked below as successes).
            (Amp, "", static arena => arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false), BattleAimKind.Panic, "battle.psi-target-not-allowed", ""),
            (Amp + "\n    targetMatrix: 4", "", static _ => { }, BattleAimKind.Panic, "battle.psi-target-not-allowed", ""),
            (Amp + "\n    LOSRequired: true", "", static arena => arena.Soldier.RemoveFromVisibleUnits(arena.Alien.Id), BattleAimKind.Panic, "battle.attack-refused",
                "STR_LINE_OF_SIGHT_REQUIRED"),
            (Amp.Replace("costMindControl: {time: 25}", "costMindControl: {time: 125}", StringComparison.Ordinal), "", static _ => { }, BattleAimKind.MindControl, "battle.attack-refused",
                "STR_NOT_ENOUGH_TIME_UNITS"),
            (Amp + "\n    maxRange: 3", "", static _ => { }, BattleAimKind.Panic, "battle.attack-refused", "STR_OUT_OF_RANGE"),
            (Amp, "", static arena => arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 0 }, BattleAimKind.Panic, "battle.attack-action-not-offered", ""),
            (Amp.Replace("costPanic: {time: 20}", "costPanic: {time: 0}", StringComparison.Ordinal), "", static _ => { }, BattleAimKind.Panic, "battle.attack-action-not-offered", ""),
            (Amp, "", static _ => { }, BattleAimKind.Use, "battle.attack-action-not-offered", ""),
            // The medikit, scanner and mind probe have their own use action (S14, BattleItemUseTests): the psi attack does not offer one for them.
            (Amp.Replace("battleType: 9", "battleType: 6", StringComparison.Ordinal), "", static _ => { }, BattleAimKind.Use, "battle.attack-action-not-offered", ""),
        ];
        foreach (var (amp, unitExtra, change, kind, code, message) in cases)
        {
            var (arena, item) = Psi(amp: amp, unitExtra: unitExtra);
            change(arena);
            var revision = arena.Battle.Revision;
            var refusal = Act(arena, item, kind);
            Assert.True(refusal is not null, $"{kind} {code} {message}");
            Assert.Equal((code, message), (refusal.Code, refusal.TextKey ?? ""));
            Assert.Equal(revision, arena.Battle.Revision);
            Assert.Equal(100, arena.Soldier.TimeUnits);
            Assert.Empty(arena.Battle.Events.Drain());
        }

        // A unit that cannot be panicked can be mind controlled, and the other way round; an ally is never mind controlled; a target with nobody on it is no target.
        var (panic, panicAmp) = Psi(unitExtra: "    canPanic: false\n");
        Assert.Null(Act(panic, panicAmp, BattleAimKind.MindControl));
        var (control, controlAmp) = Psi(unitExtra: "    canBeMindControlled: false\n");
        Assert.Null(Act(control, controlAmp, BattleAimKind.Panic));
        var (ally, allyAmp) = Psi();
        ally.Alien.Faction = BattleFaction.Player;
        Assert.Equal("battle.psi-target-not-allowed", Act(ally, allyAmp, BattleAimKind.MindControl)!.Code);
        var (empty, emptyAmp) = Psi();
        Assert.Equal("battle.psi-target-not-allowed", empty.Battle.PsiAttackAction(BattleResearchGate.Everything, empty.Soldier.Id, emptyAmp.Id, BattleAimKind.Panic,
            new BattlePosition(20, 20, 0))!.Code);
    }

    [Fact]
    public void ABattleCommandNeedsXcomOnTurnSoNoHostileOrNeutralAttackerReachesThePsiCommand()
    {
        // BattlescapeGame::primaryAction reads a hostile attacker's knowledge from its AI module; a command never has one (SelectionAvailable refuses every side but X-COM's).
        var (arena, _) = Psi();
        var alienAmp = AmpFor(arena, arena.Alien);
        arena.Alien.Stats = arena.Alien.Stats with { PsiSkill = 50 };
        arena.Alien.TimeUnits = 100;
        foreach (var side in new[] { BattleFaction.Hostile, BattleFaction.Neutral })
        {
            arena.Battle.Side = side;
            var revision = arena.Battle.Revision;
            Assert.Equal("battle.selection-unavailable", arena.Battle.PsiAttackAction(BattleResearchGate.Everything, arena.Alien.Id, alienAmp.Id, BattleAimKind.Panic, arena.Soldier.Position!.Value)!.Code);
            Assert.Equal(revision, arena.Battle.Revision);
        }
    }

    [Fact]
    public void ALineOfSightIsNotRequiredForAUnitThatIsNotHostileOrWhenTheAmpNeedsNone()
    {
        var (arena, amp) = Psi(amp: Amp + "\n    LOSRequired: true");
        arena.Soldier.RemoveFromVisibleUnits(arena.Alien.Id);
        // (The target stays known to the player: it is only out of the soldier's own sight.)
        Assert.Equal("STR_LINE_OF_SIGHT_REQUIRED", Act(arena, amp, BattleAimKind.Panic)!.TextKey);
        var (open, openAmp) = Psi();
        open.Soldier.RemoveFromVisibleUnits(open.Alien.Id);
        Assert.Null(Act(open, openAmp, BattleAimKind.Panic));
    }

    [Fact]
    public void TheAmpOffersItsLinesToAUnitWithPsiSkillAndTheUseLineOnlyWithANameAndACost()
    {
        var (arena, amp) = Psi(amp: Amp + "\n    psiAttackName: STR_PSI_STUFF\n    costUse: {time: 30}");
        var menu = arena.Battle.AimMenu(BattleResearchGate.Everything, Player, arena.Soldier.Id, amp.Id)!;
        var lines = menu.Items.Where(static item => item.Kind != BattleAimKind.Throw).ToArray();
        Assert.Equal([(BattleAimKind.MindControl, 25), (BattleAimKind.Panic, 20), (BattleAimKind.Use, 30)], lines.Select(static item => (item.Kind, item.TimeUnits)));
        Assert.Equal(["STR_MIND_CONTROL", "STR_PANIC_UNIT", "STR_PSI_STUFF"], lines.Select(static item => item.Name));
        Assert.All(menu.Items.Where(static item => item.Kind is BattleAimKind.MindControl or BattleAimKind.Panic or BattleAimKind.Use), static item => Assert.Equal(0, item.Accuracy));

        // No psi skill: the throw only. No name: no use line (its cost defaults to nothing).
        arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 0 };
        Assert.DoesNotContain(arena.Battle.AimMenu(BattleResearchGate.Everything, Player, arena.Soldier.Id, amp.Id)!.Items, static item => item.Kind == BattleAimKind.Panic);
        var (plain, plainAmp) = Psi();
        Assert.DoesNotContain(plain.Battle.AimMenu(BattleResearchGate.Everything, Player, plain.Soldier.Id, plainAmp.Id)!.Items, static item => item.Kind == BattleAimKind.Use);
        Assert.Null(plain.Battle.AimView(BattleResearchGate.Everything, Player, plain.Soldier.Id, plainAmp.Id, BattleAimKind.Panic, plain.Alien.Position!.Value, false));
    }

    // ---- the amp's own use and a firearm's psi ammunition ----

    [Fact]
    public void TheUseActionKeepsTheAmpsPowerAndBlastOnASuccessAndDoesNothingOnAFailure()
    {
        const string Use = "\n    psiAttackName: STR_PSI_STUFF\n    costUse: {time: 30}\n    power: 40\n    damageType: 1\n    damageAlter: {RandomType: 3}";
        var (arena, amp) = Psi(amp: Amp + Use);
        Assert.Null(Act(arena, amp, BattleAimKind.Use));
        Assert.Equal(70, arena.Soldier.TimeUnits);
        Assert.True(arena.Alien.Health < 100);
        // No panic or control: the use action only strikes.
        Assert.Equal((BattleFaction.Hostile, 0), (arena.Alien.Faction, arena.Alien.MindControllerId));
        Assert.Contains(new UnitPsiAttacked(arena.Soldier.Id, amp.Id, arena.Alien.Id, BattleAimKind.Use, true), arena.Battle.Events.Drain());

        var (missed, missedAmp) = Psi(amp: Amp + Use);
        missed.Battle.Random = new ScriptedDraws(0);
        Assert.Null(Act(missed, missedAmp, BattleAimKind.Use));
        Assert.Equal(100, missed.Alien.Health);
        Assert.Equal(70, missed.Soldier.TimeUnits);
    }

    [Fact]
    public void AShotWhoseDamageItemIsAPsiAmplifierIsAPsiAttackThatHurtsNobody()
    {
        var (arena, _) = Psi(more: rules => Replaced(rules, ClipText, ClipText + "\n  - type: AMMO_PSI\n    battleType: 9\n    weight: 1\n    accuracyMindControl: 30\n    power: 40"));
        var gun = AmpFor(arena, arena.Soldier);
        var psiAmmo = new BattleItem(arena.Battle.TakeItemId(), "AMMO_PSI") { IsAmmo = true, AmmoQuantity = 1 };
        arena.Battle.AddItem(psiAmmo);
        var recorder = new Recorder();
        arena.Battle.Hooks = recorder;
        var voxel = new BattlePosition(15 * 16 + 8, 10 * 16 + 8, 12);
        arena.Battle.PushExplosion(new BattleAttack(BattleActionType.AimedShot, arena.Soldier, gun, psiAmmo), voxel);
        arena.Battle.RunStates();
        // The shot is a psi attack (its type gives no action accuracy), whose success does no damage and changes nobody's side.
        Assert.Contains(recorder.Calls, static call => call.StartsWith("item 0 30", StringComparison.Ordinal));
        Assert.Equal((100, BattleFaction.Hostile), (arena.Alien.Health, arena.Alien.Faction));
        Assert.Equal(new UnitPsiAttacked(arena.Soldier.Id, gun.Id, arena.Alien.Id, BattleAimKind.AimedShot, false), Assert.Single(arena.Battle.Events.Drain().OfType<UnitPsiAttacked>()));
    }

    private const string Powered = "\n    psiAttackName: STR_PSI_STUFF\n    costUse: {time: 30}\n    power: 40\n    damageType: 3\n    damageAlter: {RandomType: 3}";

    [Fact]
    public void OnlyTheUseActionKeepsAPoweredAmpsDamageAndAPanicOrAMindControlThatSucceedsHurtsNobody()
    {
        foreach (var kind in new[] { BattleAimKind.Panic, BattleAimKind.MindControl })
        {
            // One tile away: a blast would reach the soldier too.
            var (arena, amp) = Psi(amp: Amp + Powered, distance: 1);
            Assert.Null(Act(arena, amp, kind));
            Assert.True(arena.Battle.Events.Drain().OfType<UnitPsiAttacked>().Single().Success);
            Assert.Equal((100, 100), (arena.Alien.Health, arena.Soldier.Health));
        }

        // The same amp's use action is an area blast that reaches the soldier next to the target.
        var (use, useAmp) = Psi(amp: Amp + Powered, distance: 1);
        Assert.Null(Act(use, useAmp, BattleAimKind.Use));
        Assert.True(use.Alien.Health < 100);
        Assert.True(use.Soldier.Health < 100);
    }

    [Fact]
    public void ThePanicsMoraleLossIsCutByTheVictimsBravery()
    {
        var (arena, amp) = Psi();
        arena.Alien.Stats = arena.Alien.Stats with { Bravery = 50 };
        Assert.Null(Act(arena, amp, BattleAimKind.Panic));
        // (110 - 50) percent of 100.
        Assert.Equal(40, arena.Alien.Morale);
    }

    [Fact]
    public void AMindControlRecalculatesTheSightOfTheControlledUnitAndOfItsNewSideAndRewiresAConvertedUnit()
    {
        var (arena, amp) = Psi();
        Assert.True(BattleSightTests.Arena.Sees(arena.Alien, arena.Soldier));
        Assert.True(BattleSightTests.Arena.Sees(arena.Soldier, arena.Alien));
        Assert.Null(Act(arena, amp, BattleAimKind.MindControl));
        // The two are of one side now: neither sees the other as an enemy.
        Assert.False(BattleSightTests.Arena.Sees(arena.Alien, arena.Soldier));
        Assert.False(BattleSightTests.Arena.Sees(arena.Soldier, arena.Alien));

        // A converted unit turns on the hostiles, whatever its AI aimed at before.
        var (civilian, civilianAmp) = Psi(amp: Amp + "\n    convertToCivilian: true");
        Assert.NotEqual((int)BattleFaction.Hostile, civilian.Alien.Ai!.TargetFaction);
        Assert.Null(Act(civilian, civilianAmp, BattleAimKind.MindControl));
        Assert.Equal((int)BattleFaction.Hostile, civilian.Alien.Ai!.TargetFaction);
    }

    [Fact]
    public void TheKillIsCreditedOncePerVictimAndNotForACosmeticOneAndCarriesTheTurnAndTheWeapon()
    {
        var (arena, amp) = Psi();
        arena.Battle.PsiAttack(Attack(arena, amp, BattleActionType.MindControl), arena.Alien);
        arena.Battle.Random = new ScriptedDraws(Success);
        arena.Battle.PsiAttack(Attack(arena, amp, BattleActionType.MindControl), arena.Alien);
        var kill = Assert.Single(arena.Soldier.Statistics.Kills);
        Assert.Equal(((int)BattleUnitStatus.Turning, arena.Battle.Turn * 3 + (int)arena.Battle.Side, "GUN", "GUN", 0),
            (kill.Status, kill.Turn, kill.Weapon, kill.WeaponAmmo, kill.Mission));

        var (cosmetic, cosmeticAmp) = Psi(unitExtra: "    cosmetic: true\n");
        Assert.True(cosmetic.Battle.PsiAttack(Attack(cosmetic, cosmeticAmp, BattleActionType.Panic), cosmetic.Alien));
        Assert.Empty(cosmetic.Soldier.Statistics.Kills);
    }

    [Fact]
    public void AnExperienceModeIsNotAwardedForTheUseActionButIsForAMindControl()
    {
        var (use, useAmp) = Psi(amp: Amp + "\n    psiAttackName: STR_PSI_STUFF\n    costUse: {time: 30}\n    experienceTrainingMode: 28");
        Assert.Null(Act(use, useAmp, BattleAimKind.Use));
        Assert.Equal((0, 0), (use.Soldier.Experience.PsiStrength, use.Soldier.Experience.PsiSkill));
        var (mind, mindAmp) = Psi(amp: Amp + "\n    experienceTrainingMode: 28");
        Assert.Null(Act(mind, mindAmp, BattleAimKind.MindControl));
        Assert.Equal((1, 1), (mind.Soldier.Experience.PsiStrength, mind.Soldier.Experience.PsiSkill));
    }

    [Fact]
    public void AnAttackWithNoAttackerOrWeaponFailsWithNoDrawNoChangeAndNoEvent()
    {
        var (arena, amp) = Psi();
        var draws = (ScriptedDraws)arena.Battle.Random;
        var nobody = new BattleAttack(BattleActionType.Panic, null, amp, amp);
        var unarmed = new BattleAttack(BattleActionType.Panic, arena.Soldier, null, null);
        foreach (var attack in new[] { nobody, unarmed })
        {
            Assert.Equal(0, arena.Battle.PsiAttackCalculate(attack, arena.Alien));
            Assert.False(arena.Battle.PsiAttack(attack, arena.Alien));
        }
        // An explosion of the amp with no attacker is a miss the same way.
        arena.Battle.PushExplosion(new BattleAttack(BattleActionType.None, null, amp, amp), new BattlePosition(15 * 16 + 8, 10 * 16 + 8, 12));
        arena.Battle.RunStates();
        Assert.Empty(draws.Calls);
        Assert.Empty(arena.Battle.Events.Drain().OfType<UnitPsiAttacked>());
        Assert.Equal((100, 100, BattleFaction.Hostile, 0), (arena.Alien.Health, arena.Alien.Morale, arena.Alien.Faction, arena.Soldier.Experience.PsiSkill));
    }

    [Fact]
    public void AUnitControlledBackToItsOwnSideGetsItsOwnControllerAtOnce()
    {
        var (arena, amp) = Psi();
        // The alien is held by the player's side (as a mind control would leave it), and a second soldier-side attacker is not needed: the attacker here is of that side.
        arena.Alien.Faction = BattleFaction.Player;
        arena.Alien.Controller = BattleController.Human(0);
        arena.Alien.HomeController = BattleController.Human(3);
        // An attacker of the hostile side (its faction is the victim's original one) takes it back.
        arena.Soldier.Faction = BattleFaction.Hostile;
        arena.Soldier.Controller = BattleController.Ai;
        Assert.True(arena.Battle.PsiAttack(Attack(arena, amp, BattleActionType.MindControl), arena.Alien));
        Assert.Equal((BattleFaction.Hostile, BattleController.Human(3), null), (arena.Alien.Faction, arena.Alien.Controller, arena.Alien.HomeController));
    }

    [Fact]
    public void ThePsiRangeReductionIsTheDropoffPerTilePastTheAimedRange()
    {
        var (arena, amp) = Psi(amp: Amp + "\n    dropoff: 4\n    accuracyAimed: 0", distance: 6);
        var combat = amp.BattleRule.Combat;
        Assert.Equal(0, combat.Aimed.Range);
        Assert.Equal(4 * 6, (int)combat.PsiAccuracyRangeReductionAt(6 * 16));
        arena.Battle.Random = new ScriptedDraws(30);
        Assert.Equal(30 + 30 - 30 - 24, arena.Battle.PsiAttackCalculate(Attack(arena, amp, BattleActionType.Panic), arena.Alien));
    }
}
