using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S20: the classic AI's psi attack (<c>AIModule::psiAction</c>) and its self-treatment (<c>AIModule::medikit_think</c>) on the flat arena of the damage tests, the
/// soldier at (10, 10) and the alien five tiles east of it. The alien's amp has an accuracy of 30 for each action and no multiplier, so a roll of <c>r</c> (0 to 55, the first draw)
/// weighs <c>r - 5</c> against the soldier's defence of 30 at five tiles; an action the alien cannot pay for costs 99 time units.
/// </summary>
public sealed class BattleAiPsiTests
{
    private const string GunText = "- type: GUN\n    battleType: 1\n    compatibleAmmo: [CLIP]\n    weight: 1";
    private const string Shots = "tuAuto: 20\ntuSnap: 20\ntuAimed: 20\nconfAuto: {shots: 3}\naccuracyAuto: 100\naccuracySnap: 100\naccuracyAimed: 100";

    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    // ---- psiAction ----

    /// <summary>The alien with an amp whose three actions cost the time units given (more than its 60 is out of reach), the soldier spotted; the amp's own extra rules and the unit's.</summary>
    private static (Arena Arena, ClassicAiMemory Memory, BattleItem Amp) Psi(int use = 99, int panic = 99, int control = 99, string amp = "", string unitExtra = "", bool spot = true, string clip = "",
        bool gun = false, string rules = "", int accuracy = 30)
    {
        var ampRule = $"- type: AMP\n    battleType: 9\n    weight: 1\n    accuracyMindControl: {accuracy}\n    accuracyPanic: 30\n    accuracyUse: 30\n    psiAttackName: STR_PSI\n    flatUse: {{time: true}}\n    flatPanic: {{time: true}}\n    flatMindControl: {{time: true}}\n    costUse: {{time: {use}}}\n" +
            $"    costPanic: {{time: {panic}}}\n    costMindControl: {{time: {control}}}" + (amp.Length == 0 ? "" : "\n    " + amp.Replace("\n", "\n    ", StringComparison.Ordinal));
        var arena = Duel(gun: gun ? Shots : "", clip: clip, global: "ai: {useDelayGrenade: 0, useDelayBlaster: 0}", unitExtra: unitExtra,
            more: catalog => Replaced(catalog, GunText, ampRule + "\n  " + (rules.Length == 0 ? "" : rules + "\n  ") + GunText));
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        foreach (var item in arena.Battle.InventoryOf(arena.Alien).ToList()) arena.Battle.RemoveItem(item);
        arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = false } };
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, PsiSkill = 50, PsiStrength = 0 };
        arena.Alien.TimeUnits = 60;
        arena.Alien.Energy = 60;
        arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 0, PsiStrength = 0, Bravery = 60 };
        arena.Soldier.Morale = 100;
        var item2 = new BattleItem(arena.Battle.TakeItemId(), "AMP") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND" };
        arena.Battle.AddItem(item2);
        if (spot) arena.Soldier.TurnsSinceSpotted[(int)BattleFaction.Hostile] = 0;
        var ai = arena.Alien.Ai ??= new BattleAiState(BattleFaction.Hostile, arena.Alien.TimeUnits);
        var memory = ai.Classic ??= new ClassicAiMemory(arena.Alien);
        return (arena, memory, item2);
    }

    private static bool Act(Arena arena, ClassicAiMemory memory, params int[] draws)
    {
        arena.Battle.Random = new ScriptedDraws(draws);
        return arena.Battle.PsiActionOfAi(arena.Alien, memory);
    }

    /// <summary>A psi action's draws and result: the draws are noted by the source the test sets.</summary>
    private static (bool Made, ScriptedDraws Draws) Try(Arena arena, ClassicAiMemory memory, params int[] draws)
    {
        var scripted = new ScriptedDraws(draws);
        arena.Battle.Random = scripted;
        return (arena.Battle.PsiActionOfAi(arena.Alien, memory), scripted);
    }

    /// <summary>An X-COM-side unit of the alien's kind (it has the unit rule's flags), spotted, at the tile.</summary>
    private static BattleUnit Victim(Arena arena, int id, int x, int y, int size = 1, BattleFaction faction = BattleFaction.Player)
    {
        var unit = new BattleUnit(id, faction, BattleController.Ai)
        {
            Stats = arena.Alien.Stats with { PsiSkill = 0, PsiStrength = 0, Bravery = 60 },
            ArmorId = arena.Alien.ArmorId,
            ArmorSize = size,
            UnitType = arena.Alien.UnitType,
            Health = 100,
            Morale = 100,
            MovementType = 0,
        };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, At(x, y));
        unit.SetDirection(6);
        unit.TurnsSinceSpotted.Fill(255);
        unit.TurnsSinceSpotted[(int)BattleFaction.Hostile] = 0;
        return unit;
    }

    [Fact]
    public void ThePanicWeighsTheCalculationAndFortyAndIsMadeWhenTheDrawIsBeatenAndNotWhenItIsNot()
    {
        // Roll 55: 55 - 5 + 40 = 90; the draw of 35 to 155 must be below it.
        var (arena, memory, amp) = Psi(panic: 20);
        var (made, draws) = Try(arena, memory, 55, 89);
        Assert.True(made);
        Assert.Equal([(0, 55, 55), (35, 155, 89)], draws.Calls);
        Assert.Equal((BattleActionType.Panic, arena.Soldier.RequiredPosition, amp, arena.Soldier), (memory.PsiAction.Type, memory.PsiAction.Target, memory.PsiAction.Weapon, memory.AggroTarget));
        var (refused, _) = Try(arena, memory, 55, 90);
        Assert.False(refused);
        // The aggro target stays set (the caller reads it) and the psi action is not touched by a refusal: it still holds the last one.
        Assert.Equal(arena.Soldier, memory.AggroTarget);
    }

    [Fact]
    public void ALowCalculationIsNotAnAttackAndANegativeOneIsNotWeighedAtAll()
    {
        // Roll 0: -5 weighs nothing; roll 5: 0 + 40 is weighed.
        var (arena, memory, _) = Psi(panic: 20);
        var (low, draws) = Try(arena, memory, 0);
        Assert.False(low);
        Assert.Single(draws.Calls);
        Assert.Null(memory.AggroTarget);
        Assert.True(Try(arena, memory, 5, 0).Made);
    }

    [Fact]
    public void ThePsiAttackIsKeptByAUnitThatCannotPayForOneOrWithNoAmpOrAlreadyMadeOneOrMindControlledOrBeyondTheEscape()
    {
        // Every action costs more than the alien has.
        var (arena, memory, _) = Psi();
        var (unaffordable, draws) = Try(arena, memory, 55, 0);
        Assert.False(unaffordable);
        Assert.Empty(draws.Calls);

        // The time units of the escape are set aside: 20 + 41 is more than 60.
        var (reserved, reservedMemory, _) = Psi(panic: 20);
        reservedMemory.EscapeTimeUnits = 41;
        Assert.False(Try(reserved, reservedMemory, 55, 0).Made);
        reservedMemory.EscapeTimeUnits = 40;
        Assert.True(Try(reserved, reservedMemory, 55, 0).Made);

        // A psi attack already made this turn.
        var (done, doneMemory, _) = Psi(panic: 20);
        doneMemory.DidPsi = true;
        Assert.False(Try(done, doneMemory, 55, 0).Made);

        // A mind controlled unit does not attack its own side's other units, and a unit with no amp makes none.
        var (controlled, controlledMemory, _) = Psi(panic: 20);
        controlled.Alien.Faction = BattleFaction.Player;
        Assert.False(Try(controlled, controlledMemory, 55, 0).Made);
        var (bare, bareMemory, bareAmp) = Psi(panic: 20);
        bare.Battle.RemoveItem(bareAmp);
        Assert.False(Try(bare, bareMemory, 55, 0).Made);
    }

    [Fact]
    public void TheTargetsAreExposedUnitsOfTheOtherSideOfSizeOneInRangeAndInSightWhenTheAmpNeedsIt()
    {
        // The soldier is not known to the alien: no weight.
        var (unknown, unknownMemory, _) = Psi(panic: 20, spot: false);
        Assert.False(Try(unknown, unknownMemory, 55, 0).Made);

        // A unit of the alien's own side is no target; a tank (size 2) is not either.
        var (arena, memory, _) = Psi(panic: 20, spot: false);
        Victim(arena, 950, 10, 12, faction: BattleFaction.Hostile);
        Assert.False(Try(arena, memory, 55, 0).Made);
        var (tanks, tankMemory, _) = Psi(panic: 20, spot: false);
        Victim(tanks, 951, 10, 12, size: 2);
        Assert.False(Try(tanks, tankMemory, 55, 0).Made);

        // An amp of a range of 3 does not reach five tiles; one that needs sight does not use a unit that is not in the alien's list of the visible, and uses one that is.
        var (ranged, rangedMemory, _) = Psi(panic: 20, amp: "maxRange: 3");
        Assert.False(Try(ranged, rangedMemory, 55, 0).Made);
        var (sight, sightMemory, _) = Psi(panic: 20, amp: "LOSRequired: true");
        sight.Alien.ClearVisibleUnits();
        Assert.False(Try(sight, sightMemory, 55, 0).Made);
        sight.Alien.AddToVisibleUnits(sight.Soldier.Id);
        Assert.True(Try(sight, sightMemory, 55, 0).Made);
        // Without that need the list is not read.
        var (blind, blindMemory, _) = Psi(panic: 20);
        Assert.True(Try(blind, blindMemory, 55, 0).Made);
    }

    [Fact]
    public void ThePanicCannotBeMadeOnAUnitThatCannotPanicNorTheMindControlOnOneThatCannotBeControlled()
    {
        // The victim of the alien's kind has its rule's flags (the soldier has no rule and so neither limit).
        foreach (var (extra, panic, control) in new[] { ("    canPanic: false\n", 20, 99), ("    canBeMindControlled: false\n", 99, 20) })
        {
            var (arena, memory, _) = Psi(panic: panic, control: control, unitExtra: extra, spot: false);
            Victim(arena, 952, 10, 12);
            Assert.False(Try(arena, memory, 55, 0, 0).Made);
        }
        var (plain, plainMemory, _) = Psi(panic: 20, spot: false);
        Victim(plain, 953, 10, 12);
        Assert.True(Try(plain, plainMemory, 55, 0).Made);
    }

    [Fact]
    public void TheMindControlOddsAreFortyAdjustedByTheVictimsBraveryAndMoraleAndTheDrawDecidesWhetherItIsTried()
    {
        // (bravery, morale, the odds): the bravery reduced by the stat (110 - bravery over ten) is over 6 below 40 odds minus 15, under 4 plus 15; a morale of 40 or more
        // below 50 plus ten times the reduced bravery takes 15 off, a morale below 40 adds 15, none at all makes it certain.
        var cases = new (int Bravery, int Morale, int Odds)[]
        {
            (0, 100, 10),
            (110, 100, 55),
            (60, 100, 40),
            (60, 30, 55),
            (60, 60, 25),
            (60, 0, 100),
        };
        foreach (var (bravery, morale, odds) in cases)
        {
            foreach (var succeeds in new[] { true, false })
            {
                if (!succeeds && odds == 100) continue;
                var (arena, memory, _) = Psi(control: 25);
                arena.Soldier.Stats = arena.Soldier.Stats with { Bravery = (short)bravery };
                arena.Soldier.Morale = morale;
                // The roll, the odds draw, then (the weight is 55 - 5 + 60) the draw of 35 to 155.
                var (made, draws) = Try(arena, memory, 55, succeeds ? odds - 1 : odds, 35);
                Assert.True(succeeds == made, $"bravery {bravery}, morale {morale}, odds {odds}, drew {draws.Calls[1].Result}");
                Assert.Equal((0, 99), (draws.Calls[1].Minimum, draws.Calls[1].Maximum));
                if (made) Assert.Equal(BattleActionType.MindControl, memory.PsiAction.Type);
            }
        }
    }

    [Fact]
    public void TheMindControlOfTheWeightIsSixtyMoreAndTheAttackIsTheHeaviestOfTheActionsItCanPay()
    {
        // All three at 20: the use is struck by its draw (a draw below 80 is a skip: the star gods' mercy), the panic weighs 90, the control 110 with the odds drawn.
        var (arena, memory, _) = Psi(use: 20, panic: 20, control: 20);
        // roll, use draw (skipped), roll, roll, odds draw (the soldier's is 40: 60 is above it, so it is not tried), the final draw.
        var (made, draws) = Try(arena, memory, 55, 79, 55, 55, 0, 35);
        Assert.True(made);
        Assert.Equal(BattleActionType.MindControl, memory.PsiAction.Type);
        // The same with the odds failing: the panic is the attack.
        var (failed, failedMemory, _) = Psi(use: 20, panic: 20, control: 20);
        Assert.True(Try(failed, failedMemory, 55, 79, 55, 55, 99, 35).Made);
        Assert.Equal(BattleActionType.Panic, failedMemory.PsiAction.Type);
        Assert.Equal(6, draws.Calls.Count);
    }

    [Fact]
    public void TheUseIsStruckByADrawOfEightyLessTenTimesTheDifficultyAndWeighsThePowerBonus()
    {
        // The power of the amp (20) is added: 55 - 5 + 20 = 70; the draw of 35 to 155 below it makes the attack.
        var (arena, memory, _) = Psi(use: 20, amp: "power: 20");
        Assert.False(Try(arena, memory, 55, 79, 0).Made);
        var (made, draws) = Try(arena, memory, 55, 80, 69);
        Assert.True(made);
        Assert.Equal(BattleActionType.Use, memory.PsiAction.Type);
        Assert.Equal([(0, 55, 55), (0, 99, 80), (35, 155, 69)], draws.Calls);
        Assert.False(Try(arena, memory, 55, 80, 70).Made);
        // At the hardest difficulty the star gods' mercy is 50.
        memory.Difficulty = 3;
        Assert.False(Try(arena, memory, 55, 49, 0).Made);
        Assert.True(Try(arena, memory, 55, 50, 0).Made);
    }

    [Fact]
    public void ABlastingUseWeighsTwiceTheEfficacyAndTheIntelligenceAndIsNothingWhereTheBlastDoesNothing()
    {
        // An explosive amp (a blast of 3): the victim five tiles away is hit by it and the alien out of it. The weight is the roll less 5, plus twice the efficacy and the intelligence,
        // not the power bonus a plain use adds (20).
        var (arena, memory, _) = Psi(use: 20, amp: "power: 20\ndamageType: 2\nblastRadius: 3");
        var efficacy = arena.Battle.ExplosiveEfficacy(arena.Soldier.RequiredPosition, arena.Alien, 3, memory.Difficulty);
        Assert.True(efficacy > 0);
        var weight = 50 + 2 * efficacy * BattleState.IntelligenceOf(arena.Alien);
        Assert.NotEqual(70, weight);
        Assert.InRange(weight, 36, 155);
        Assert.True(Try(arena, memory, 55, 80, weight - 1).Made);
        Assert.Equal(BattleActionType.Use, memory.PsiAction.Type);
        Assert.False(Try(arena, memory, 55, 80, weight).Made);

        // The blast does nothing where the alien itself stands in it and the soldier alone is hit: the kamikaze penalty leaves an efficacy of 0 and the use is no attack, with no draw of 35 to 155.
        var (calm, calmMemory, _) = Psi(use: 20, amp: "power: 20\ndamageType: 2\nblastRadius: 6");
        Assert.Equal(0, calm.Battle.ExplosiveEfficacy(calm.Soldier.RequiredPosition, calm.Alien, 6, calmMemory.Difficulty));
        var (none, calmDraws) = Try(calm, calmMemory, 55, 80, 35);
        Assert.False(none);
        Assert.Equal(2, calmDraws.Calls.Count);

        // A plain use (no blast) weighs the power bonus: 50 + 20.
        var (plain, plainMemory, _) = Psi(use: 20, amp: "power: 20");
        Assert.True(Try(plain, plainMemory, 55, 80, 69).Made);
        Assert.False(Try(plain, plainMemory, 55, 80, 70).Made);
    }

    private const string Stab = "- type: STAB\n    battleType: 3\n    clipSize: -1\n    power: 30\n    costMelee: {time: 20}\n    accuracyMelee: 100\n    meleeType: 1\n    meleeAlter: {RandomType: 3}\n    confAimed: {shots: 0}\n    confAuto: {shots: 0}\n    confSnap: {shots: 0}";

    [Fact]
    public void AMeleeWeaponIsWeighedAtHalfItsPowerAndAnActionOfNoCostIsNotOneTheUnitCanPayFor()
    {
        // The panic weighs 55 - 5 + 40 = 90. A melee hit counts half (the weapon's other actions have no shots, so only the hit weighs): a power of 2 * 90 keeps the unit from the psi attack and one a point lower does not (whole, it would keep it).
        var (arena, memory, _) = Psi(panic: 20, rules: Stab.Replace("power: 30", "power: 180", StringComparison.Ordinal));
        var stab = new BattleItem(arena.Battle.TakeItemId(), "STAB") { OwnerUnitId = arena.Alien.Id, Slot = "STR_BELT" };
        stab.AmmoSlots[0] = stab.Id;
        arena.Battle.AddItem(stab);
        memory.AttackAction.Weapon = stab;
        memory.VisibleEnemies = 1;
        Assert.False(Try(arena, memory, 55).Made);
        var (weaker, weakerMemory, _) = Psi(panic: 20, rules: Stab.Replace("power: 30", "power: 178", StringComparison.Ordinal));
        var weakStab = new BattleItem(weaker.Battle.TakeItemId(), "STAB") { OwnerUnitId = weaker.Alien.Id, Slot = "STR_BELT" };
        weakStab.AmmoSlots[0] = weakStab.Id;
        weaker.Battle.AddItem(weakStab);
        weakerMemory.AttackAction.Weapon = weakStab;
        weakerMemory.VisibleEnemies = 1;
        Assert.True(Try(weaker, weakerMemory, 55).Made);

        // An action of no cost does not count as one the unit can pay for (the escape's time units are added to an action with a cost only): with a panic that costs nothing and the rest out of
        // reach there is no psi attack and no draw.
        var (free, freeMemory, _) = Psi(panic: 0);
        freeMemory.EscapeTimeUnits = 10; // added to a free action it would make the cost payable: the reference's haveTU reads time <= 0 as no action and the port skips it before adding
        var (idle, idleDraws) = Try(free, freeMemory, 55, 0);
        Assert.False(idle);
        Assert.Empty(idleDraws.Calls);
    }

    [Fact]
    public void AWeaponThatOutDamagesThePsiAttackInAUnitThatSeesEnemiesKeepsItFromIt()
    {
        // The rifle (power 29) has an auto shot of three: 87. The panic's weight is roll - 5 + 40: 87 is as heavy as the weapon, so no psi; 88 is heavier and the attack is made.
        var (arena, memory, _) = Psi(panic: 20, gun: true, clip: "power: 29");
        var gun = GunFor(arena.Battle, arena.Alien);
        memory.AttackAction.Weapon = gun;
        memory.VisibleEnemies = 1;
        var (kept, draws) = Try(arena, memory, 52);
        Assert.False(kept);
        // No draw of 35 to 155: the weapon's comparison decides.
        Assert.Single(draws.Calls);
        var (made, madeDraws) = Try(arena, memory, 53);
        Assert.True(made);
        Assert.Single(madeDraws.Calls);
        // With no enemy in sight the weapon is not weighed: the draw is.
        memory.VisibleEnemies = 0;
        var (blind, blindDraws) = Try(arena, memory, 55, 0);
        Assert.True(blind);
        Assert.Equal((35, 155), (blindDraws.Calls[1].Minimum, blindDraws.Calls[1].Maximum));
    }

    [Fact]
    public void TheDeciderOfAClassicUnitReachesThePsiActionThroughItsAttacks()
    {
        var (arena, memory, _) = Psi(panic: 20);
        arena.Battle.Random = new ScriptedDraws(55, 35);
        Assert.True(new ClassicAiAttacks().PsiAction(arena.Battle, arena.Alien, memory));
        Assert.Equal(BattleActionType.Panic, memory.PsiAction.Type);
    }

    /// <summary>The attack as the decision of the alien's first think.</summary>
    private sealed class Controls(BattleItem amp, BattleUnit victim, BattleUnit unseen) : IBattleAiDecider
    {
        public void Think(BattleState battle, BattleAiAction action)
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Actor.MindControllerId != 0 || victim.Faction == BattleFaction.Hostile || action.Number != 1) return;
            battle.Events.Add(new UnitIgnited(unseen.Id, 2));
            (action.Type, action.Target, action.Weapon) = (BattleActionType.MindControl, victim.RequiredPosition, amp);
        }
    }

    [Fact]
    public void APlayerWhoseLastSoldierIsMindControlledIsStillToldOfTheTurnThatDidItAndOfNoMoreThanItSaw()
    {
        // (An amp that never fails.)
        var (arena, _, amp) = Psi(control: 20, accuracy: 100);
        var unseen = Victim(arena, 950, 28, 28, faction: BattleFaction.Hostile);
        Assert.False(unseen.IsSpottedBy(BattleFaction.Player));
        arena.Battle.AiDecider = new Controls(amp, arena.Soldier, unseen);
        var session = new CampaignSession(arena.Campaign, arena.Campaign);
        session.UseCampaign(arena.Campaign);
        using var local = session.Attach(PlayerId.Local);
        using var other = session.Attach(new PlayerId(1));
        var events = local.Execute(new EndTurn(arena.Soldier.Id)).Events;
        // (Who did it is not told: the alien was not seen.)
        Assert.Equal((-1, arena.Soldier.Id), Assert.Single(events.OfType<UnitPsiAttacked>().Select(static attack => (attack.UnitId, attack.TargetUnitId))));
        Assert.Contains(events, static raised => raised is PsiAttackNoticed);
        Assert.Contains(events, static raised => raised is BattleOutcomePending);
        Assert.Equal((BattleFaction.Hostile, BattleControllerKind.Ai), (arena.Soldier.Faction, arena.Soldier.Controller.Kind));
        Assert.DoesNotContain(events, static raised => raised is UnitIgnited);
        // It sees its side's battle meanwhile, but commands nothing of what the aliens hold; and who has no unit still has no side.
        Assert.Equal(BattleViewer.LocalPlayer, local.Battle!.Viewer);
        Assert.StartsWith("session.", Assert.IsType<CampaignActionBlocked>(Assert.Single(local.Execute(new SelectUnit(arena.Soldier.Id)).Events)).Code, StringComparison.Ordinal);
        Assert.Null(other.Battle!.Viewer);
    }

    // ---- medikit_think ----

    private const string Med = "- type: MED\n    battleType: 6\n    weight: 1\n    costUse: {time: 9}\n    flatUse: {time: true}\n    ai: {useDelay: 0}\n    heal: 3\n    stimulant: 2\n    painKiller: 2\n    medikitTargetSelf: true\n    woundRecovery: 1\n" +
        "    healthRecovery: 5\n    stunRecovery: 10\n    energyRecovery: 20";

    /// <summary>The alien holding a medikit (of the rule given, with three heals and two stimulants) with 100 health and 60 time units and energy, the first turn.</summary>
    internal static (Arena Arena, BattleItem Kit) Healer(string kit = Med, string extra = "")
    {
        var arena = Duel(more: rules => Replaced(rules, GunText, (kit + (extra.Length == 0 ? "" : "\n    " + extra.Replace("\n", "\n    ", StringComparison.Ordinal))) + "\n  " + GunText));
        foreach (var item in arena.Battle.InventoryOf(arena.Alien).ToList()) arena.Battle.RemoveItem(item);
        arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = false } };
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, Health = 100 };
        (arena.Alien.TimeUnits, arena.Alien.Energy, arena.Alien.Health) = (60, 60, 100);
        var item2 = new BattleItem(arena.Battle.TakeItemId(), "MED") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND", HealQuantity = 3, StimulantQuantity = 2, PainKillerQuantity = 2 };
        arena.Battle.AddItem(item2);
        arena.Battle.Events.Drain();
        return (arena, item2);
    }

    private static bool Think(Arena arena, BattleMedikitType kind, params int[] draws)
    {
        arena.Battle.Random = new ScriptedDraws(draws);
        return arena.Battle.MedikitThink(arena.Alien, kind);
    }

    [Fact]
    public void AUnitWithNoFatalWoundsDoesNotHealAndOneWithWoundsHealsByTheChanceOfItsHealth()
    {
        var (none, _) = Healer();
        Assert.False(Think(none, BattleMedikitType.Heal));

        // 100 health and a wound: 120 - 400 is nothing, a draw below 5 (the random wish) heals.
        var (arena, kit) = Healer();
        arena.Alien.FatalWounds[BattleUnit.BodyPartRightArm] = 2;
        Assert.False(Think(arena, BattleMedikitType.Heal, 5));
        Assert.True(Think(arena, BattleMedikitType.Heal, 4));
        Assert.Equal(new MedikitUsed(arena.Alien.Id, kit.Id, arena.Alien.Id, BattleMedikitAction.Heal, BattleUnit.BodyPartRightArm, false, true), Assert.Single(arena.Battle.Events.Drain()));
        // The medikit's cost (9) and the four time units of picking it up, one heal used and a wound of the arm healed.
        Assert.Equal((47, 2, 1), (arena.Alien.TimeUnits, kit.HealQuantity, arena.Alien.FatalWounds[BattleUnit.BodyPartRightArm]));

        // 20 health left of 100: 120 - 80 = 40 percent.
        var (hurt, _) = Healer();
        hurt.Alien.Health = 20;
        hurt.Alien.FatalWounds[BattleUnit.BodyPartLeftLeg] = 1;
        Assert.False(Think(hurt, BattleMedikitType.Heal, 40));
        var (used, _) = Healer();
        used.Alien.Health = 20;
        used.Alien.FatalWounds[BattleUnit.BodyPartLeftLeg] = 1;
        Assert.True(Think(used, BattleMedikitType.Heal, 39));
        Assert.Equal(BattleUnit.BodyPartLeftLeg, Assert.IsType<MedikitUsed>(Assert.Single(used.Battle.Events.Drain())).BodyPart);
    }

    [Fact]
    public void AUnitThatWouldBeOutOnItsWoundsAndStunHealsAtOnceWithNoDrawAndTheFirstWoundedPartIsTheOneHealed()
    {
        var (arena, _) = Healer();
        arena.Alien.Health = 10;
        arena.Alien.StunLevel = 4;
        arena.Alien.FatalWounds[BattleUnit.BodyPartLeftArm] = 3;
        arena.Alien.FatalWounds[BattleUnit.BodyPartRightLeg] = 3;
        arena.Battle.Random = new ScriptedDraws();
        Assert.True(arena.Battle.MedikitThink(arena.Alien, BattleMedikitType.Heal));
        Assert.Equal(BattleUnit.BodyPartLeftArm, Assert.IsType<MedikitUsed>(Assert.Single(arena.Battle.Events.Drain())).BodyPart);
    }

    [Fact]
    public void TheMedikitMustBeOfTheTypeAskedAndAllowTheUsersOwnTreatment()
    {
        // A medikit that heals only is no stimulant; one that cannot target the user is no medikit for it.
        var (healOnly, _) = Healer(Med + "\n    medikitType: 1");
        healOnly.Alien.StunLevel = 60;
        Assert.False(Think(healOnly, BattleMedikitType.Stimulant));
        healOnly.Alien.FatalWounds[BattleUnit.BodyPartTorso] = 40;
        Assert.True(Think(healOnly, BattleMedikitType.Heal, 0));

        var (others, _) = Healer(Med.Replace("medikitTargetSelf: true", "medikitTargetSelf: false", StringComparison.Ordinal));
        others.Alien.FatalWounds[BattleUnit.BodyPartTorso] = 2;
        others.Alien.Health = 10;
        Assert.False(Think(others, BattleMedikitType.Heal));
    }

    [Fact]
    public void TheStimulantIsForStunAndForEnergyUnderFortyPercentByTheirChances()
    {
        // Neither stunned nor tired: nothing and no draw.
        var (rested, _) = Healer();
        Assert.False(Think(rested, BattleMedikitType.Stimulant));
        Assert.Empty(((ScriptedDraws)rested.Battle.Random).Calls);

        // 15 percent health left of stun (140 - 105 = 35): a draw below 35.
        var (stunned, _) = Healer();
        stunned.Alien.StunLevel = 85;
        Assert.False(Think(stunned, BattleMedikitType.Stimulant, 35));
        Assert.True(Think(stunned, BattleMedikitType.Stimulant, 34));
        Assert.Equal(BattleMedikitAction.Stimulant, Assert.IsType<MedikitUsed>(Assert.Single(stunned.Battle.Events.Drain())).Action);

        // A stun that would take the unit out is treated at once.
        var (out_, _) = Healer();
        out_.Alien.StunLevel = 99;
        Assert.True(Think(out_, BattleMedikitType.Stimulant));
        // A unit with no health beyond its stun cannot pay for the use at all (the cost's own check).
        var (gone, _) = Healer();
        gone.Alien.StunLevel = 100;
        Assert.False(Think(gone, BattleMedikitType.Stimulant));

        // Little stun is not worth a stimulant (140 - 7 x 90 is nothing).
        var (little, _) = Healer();
        little.Alien.StunLevel = 10;
        little.Battle.Random = new ScriptedDraws();
        Assert.False(little.Battle.MedikitThink(little.Alien, BattleMedikitType.Stimulant));

        // Energy of 20 percent: 120 - 60 = 60.
        var (tired, _) = Healer();
        tired.Alien.Energy = 12;
        Assert.False(Think(tired, BattleMedikitType.Stimulant, 60));
        Assert.True(Think(tired, BattleMedikitType.Stimulant, 59));
    }

    [Fact]
    public void AMedikitThatDoesNotRecoverWhatTheUnitWantsIsNotUsedAndOneWithNoChargeLeftEither()
    {
        // No energy recovery: the tired unit has no use for it.
        var (arena, kit) = Healer(Med.Replace("energyRecovery: 20", "energyRecovery: 0", StringComparison.Ordinal));
        arena.Alien.Energy = 12;
        Assert.False(Think(arena, BattleMedikitType.Stimulant, 0));
        // No stimulant left.
        var (spent, spentKit) = Healer();
        spent.Alien.Energy = 12;
        spentKit.StimulantQuantity = 0;
        Assert.False(Think(spent, BattleMedikitType.Stimulant, 0));
        Assert.Equal(2, kit.StimulantQuantity);
    }

    [Fact]
    public void TheAiUseDelayKeepsAMedikitUntilThatTurnExceptForTheBrutalUnit()
    {
        var (arena, _) = Healer(Med.Replace("useDelay: 0", "useDelay: 3", StringComparison.Ordinal));
        arena.Alien.FatalWounds[BattleUnit.BodyPartTorso] = 2;
        arena.Alien.Health = 10;
        arena.Battle.Turn = 2;
        Assert.False(Think(arena, BattleMedikitType.Heal));
        arena.Battle.Turn = 3;
        Assert.True(Think(arena, BattleMedikitType.Heal));

        var (brutal, _) = Healer(Med.Replace("useDelay: 0", "useDelay: 3", StringComparison.Ordinal));
        brutal.Alien.FatalWounds[BattleUnit.BodyPartTorso] = 2;
        brutal.Alien.Health = 10;
        brutal.Battle.Turn = 1;
        brutal.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = true } };
        Assert.True(Think(brutal, BattleMedikitType.Heal));
    }

    [Fact]
    public void TheFourTimeUnitsOfPickingTheMedikitUpArePaidEachUseAndAUnitThatCannotPayDoesNotUseIt()
    {
        var (poor, kit) = Healer();
        poor.Alien.Health = 10;
        poor.Alien.FatalWounds[BattleUnit.BodyPartTorso] = 5;
        // 9 and 4 time units: 12 is too few, 13 is enough.
        poor.Alien.TimeUnits = 12;
        Assert.False(Think(poor, BattleMedikitType.Heal));
        Assert.Equal((12, 3), (poor.Alien.TimeUnits, kit.HealQuantity));
        poor.Alien.TimeUnits = 26;
        // One use for each call, each paying the four again: the second leaves nothing.
        Assert.True(Think(poor, BattleMedikitType.Heal));
        Assert.Equal((13, 2), (poor.Alien.TimeUnits, kit.HealQuantity));
        Assert.True(Think(poor, BattleMedikitType.Heal));
        Assert.Equal((0, 1), (poor.Alien.TimeUnits, kit.HealQuantity));
        Assert.False(Think(poor, BattleMedikitType.Heal));
        Assert.Equal(3, poor.Alien.FatalWounds[BattleUnit.BodyPartTorso]);
    }

    [Fact]
    public void TheNextMedikitIsTriedWhenTheFirstHasNoChargeForWhatIsWanted()
    {
        var (arena, first) = Healer();
        var second = new BattleItem(arena.Battle.TakeItemId(), "MED") { OwnerUnitId = arena.Alien.Id, Slot = "STR_LEFT_HAND", HealQuantity = 1 };
        arena.Battle.AddItem(second);
        first.HealQuantity = 0;
        arena.Alien.Health = 10;
        arena.Alien.FatalWounds[BattleUnit.BodyPartTorso] = 2;
        Assert.True(Think(arena, BattleMedikitType.Heal));
        Assert.Equal(second.Id, Assert.IsType<MedikitUsed>(Assert.Single(arena.Battle.Events.Drain())).ItemId);
    }
}
