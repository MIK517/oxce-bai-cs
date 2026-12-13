using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleDamageTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleStartTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S10: the start of a unit's turn (<c>BattleUnit::prepareNewTurn</c>, <c>updateUnitStats</c> with its six <c>prepare*</c> steps and the
/// armor's and soldier bonuses' recovery bonuses) as <c>SavedBattleGame::endTurn</c> runs it, and <c>NextTurnState</c>'s environmental conditions, on the flat
/// arena of the sight tests: the soldier at (10, 10) and the alien five tiles east. A side change from the neutral side starts X-COM's turn; one from
/// X-COM's starts the aliens'.
/// </summary>
public sealed class BattleUnitTurnTests
{
    private static BattleTurnEnd End(Arena arena, BattleFaction side, BattleRestoreCampaign? link = null)
    {
        arena.Battle.Side = side;
        arena.Battle.Events.Drain();
        return arena.Battle.EndTurn(link ?? BattleRestoreCampaign.From(arena.Campaign));
    }

    /// <summary>A soldier that cannot be encumbered, with full statistics to recover to and everything else emptied.</summary>
    private static void Prepare(Arena arena, BattleUnit unit, int timeUnits = 60, int stamina = 60)
    {
        unit.Stats = unit.Stats with { TimeUnits = (short)timeUnits, Stamina = (short)stamina, Health = 100, Strength = 1000, Mana = 20 };
        unit.TimeUnits = 0;
        unit.Energy = 0;
        unit.Health = 100;
        unit.Morale = 100;
        unit.Mana = 0;
        unit.StunLevel = 0;
        Array.Clear(unit.FatalWounds);
    }

    /// <summary>The campaign link as it is, but every soldier has the soldier bonus <c>BONUS_TEST</c> (the rules the arena was made with define it).</summary>
    internal static BattleRestoreCampaign BonusLink(Arena arena)
    {
        var real = BattleRestoreCampaign.From(arena.Campaign);
        return real with
        {
            Soldiers = id => real.Soldiers(id) is { } found
                ? found with { Personal = found.Personal with { TransformationBonuses = new Dictionary<string, int> { ["BONUS_TEST"] = 1 } } }
                : null,
        };
    }

    // ---- prepareNewTurn ----

    [Fact]
    public void AUnitsOwnTurnRecoversItsTimeUnitsAndEnergyWithTheDefaultsAndResetsItsFlags()
    {
        var arena = Duel();
        var soldier = arena.Soldier;
        Prepare(arena, soldier);
        soldier.TimeUnits = 10;
        soldier.Energy = 3;
        soldier.Kneeled = true;
        soldier.IsSurrendering = true;
        soldier.DontReselect = true;
        soldier.MotionPoints = 9;
        soldier.TurnsSinceStunned = 2;
        soldier.AiMedikitUsed = true;
        soldier.HitByFire = true;
        soldier.UnitsSpottedThisTurn.Add(999);
        End(arena, BattleFaction.Neutral);
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        // The default recovery gives the unit's time units back and its energy regeneration.
        Assert.Equal((60, Math.Min(60, 3 + soldier.EnergyRegeneration)), (soldier.TimeUnits, soldier.Energy));
        Assert.Equal((false, false, false, 0, false, false), (soldier.IsSurrendering, soldier.DontReselect, soldier.HitByFire, soldier.MotionPoints,
            soldier.AiMedikitUsed, soldier.UnitsSpottedThisTurn.Contains(999)));
        Assert.Equal(3, soldier.TurnsSinceStunned);
        // The full process does not stand a kneeling unit up (the stage transition does).
        Assert.True(soldier.Kneeled);
        // The aliens' turn has not come: nothing of theirs is prepared at X-COM's.
        arena.Alien.TimeUnits = 5;
        End(arena, BattleFaction.Neutral);
        Assert.Equal(5, arena.Alien.TimeUnits);
    }

    [Fact]
    public void TheAliensTurnPreparesTheAliensAndNotXcom()
    {
        var arena = Duel();
        Prepare(arena, arena.Soldier);
        Prepare(arena, arena.Alien);
        arena.Soldier.TimeUnits = 7;
        End(arena, BattleFaction.Player);
        Assert.Equal(BattleFaction.Hostile, arena.Battle.Side);
        Assert.Equal((60, 7), (arena.Alien.TimeUnits, arena.Soldier.TimeUnits));
    }

    [Fact]
    public void AnArmorsRecoveryBonusesChangeEachRecoveryAndAreCappedAtTheMaximums()
    {
        // time: half the unit's time units; energy: five; morale: six; health: three; mana: two; stun: four.
        var arena = Duel(soldierExtra: "    recovery:\n      time: {tu: 0.5}\n      energy: {flatHundred: 0.05}\n      morale: {flatOne: 6}\n" +
            "      health: {flatOne: 3}\n      mana: {flatOne: 2}\n      stun: {flatOne: 4}\n");
        var soldier = arena.Soldier;
        Prepare(arena, soldier);
        soldier.Health = 50;
        soldier.Morale = 50;
        soldier.StunLevel = 20;
        End(arena, BattleFaction.Neutral);
        Assert.Equal((30, 5, 53, 2, 56, 16), (soldier.TimeUnits, soldier.Energy, soldier.Health, soldier.Mana, soldier.Morale, soldier.StunLevel));
        // Past the maximums nothing exceeds them, and the stun stays at 0.
        soldier.Health = 99;
        soldier.Morale = 98;
        soldier.Mana = 19;
        soldier.TimeUnits = 50;
        soldier.StunLevel = 1;
        End(arena, BattleFaction.Neutral);
        Assert.Equal((60, 100, 20, 100, 0), (soldier.TimeUnits, soldier.Health, soldier.Mana, soldier.Morale, soldier.StunLevel));
    }

    [Fact]
    public void ANegativeRecoveryTakesTimeUnitsAway()
    {
        var arena = Duel(soldierExtra: "    recovery:\n      time: {flatHundred: -0.5}\n");
        Prepare(arena, arena.Soldier);
        arena.Soldier.TimeUnits = 60;
        End(arena, BattleFaction.Neutral);
        Assert.Equal(10, arena.Soldier.TimeUnits);
        // (Never below 0.)
        End(arena, BattleFaction.Neutral);
        Assert.Equal(0, arena.Soldier.TimeUnits);
    }

    [Fact]
    public void ASoldierBonusRecoveryAddsToTheArmorsAsTheSoldierHasTheBonus()
    {
        var arena = Duel(global: "soldierBonuses:\n  - name: BONUS_TEST\n    recovery:\n      time: {flatHundred: -0.1}\n      energy: {flatOne: 2}\n" +
            "      health: {flatOne: 3}\n      stun: {flatOne: 1}\n");
        var soldier = arena.Soldier;
        Prepare(arena, soldier);
        soldier.Health = 50;
        soldier.StunLevel = 20;
        soldier.Energy = 0;
        Assert.NotNull(soldier.SoldierId);
        End(arena, BattleFaction.Neutral, BonusLink(arena));
        // The armor's default plus the bonus: 60 - 10 time units, regeneration + 2 energy, 3 health, 2 stun (the default 1 and the bonus 1).
        Assert.Equal((50, Math.Min(60, soldier.EnergyRegeneration + 2), 53, 18), (soldier.TimeUnits, soldier.Energy, soldier.Health, soldier.StunLevel));
        // Without the link's bonus only the armor's recovery counts.
        soldier.TimeUnits = 0;
        soldier.Health = 50;
        End(arena, BattleFaction.Neutral);
        Assert.Equal((60, 50), (soldier.TimeUnits, soldier.Health));
    }

    [Fact]
    public void FatalWoundsBleedHealthAndCutTimeUnitsAndEnergy()
    {
        var arena = Duel();
        var soldier = arena.Soldier;
        Prepare(arena, soldier);
        soldier.FatalWounds[1] = 2; // torso
        soldier.FatalWounds[4] = 1; // a leg
        soldier.Energy = 30;
        End(arena, BattleFaction.Neutral);
        // Three wounds bleed 3; the leg takes a tenth of the 60 time units; the torso wounds 20% of the 30 energy off the regeneration.
        var regeneration = soldier.EnergyRegeneration - 30 * 20 / 100;
        Assert.Equal((97, 54, Math.Clamp(30 + regeneration, 0, 60)), (soldier.Health, soldier.TimeUnits, soldier.Energy));
    }

    [Fact]
    public void AUnitThatBleedsToDeathIsACasualtyOfTheSameTurnEnd()
    {
        var arena = Duel();
        var soldier = arena.Soldier;
        Prepare(arena, soldier);
        soldier.Health = 1;
        soldier.FatalWounds[1] = 2;
        // Another soldier stays alive, so the battle goes on.
        var end = End(arena, BattleFaction.Neutral);
        Assert.Equal(-1, soldier.Health);
        Assert.Equal(BattleUnitStatus.Dead, soldier.Status);
        Assert.Contains(end.Casualties, casualty => casualty.UnitId == soldier.Id && casualty.Status == BattleUnitStatus.Dead);
        // A health that bleeds past four times the maximum stops there.
        var other = Duel();
        Prepare(other, other.Alien);
        other.Alien.Health = -395;
        other.Alien.FatalWounds[1] = 50;
        End(other, BattleFaction.Player);
        Assert.Equal(-400, other.Alien.Health);
    }

    [Fact]
    public void ABurningUnitTakesTheFireDamageOnItsOwnTurnAndBurnsATurnLess()
    {
        var arena = Duel();
        var alien = arena.Alien;
        Prepare(arena, alien);
        alien.Fire = 3;
        End(arena, BattleFaction.Player);
        // The roll is the mod's fire damage range (5 to 10 by default), cut by the armor's fire modifier.
        Assert.InRange(100 - alien.Health, 5, 10);
        Assert.Equal(2, alien.Fire);
    }

    [Fact]
    public void AUnitHurtByTheEnvironmentsFireThisTurnIsNotBurntAgainByItsOwnTurn()
    {
        // A mind-controlled alien (X-COM's) in the aliens' turn only updates its stats (it is not a unit of the side): the fire flag it was hurt with stays.
        var arena = Duel();
        var alien = arena.Alien;
        Prepare(arena, alien);
        alien.Faction = BattleFaction.Player;
        alien.Fire = 3;
        alien.HitByFire = true;
        End(arena, BattleFaction.Player);
        Assert.Equal((100, 3, BattleFaction.Player), (alien.Health, alien.Fire, alien.Faction));
        End(arena, BattleFaction.Hostile);
        End(arena, BattleFaction.Neutral);
        // It was the neutral side's end that returned it to its own side at X-COM's turn: the flag cleared and no recovery.
        Assert.Equal(BattleFaction.Hostile, alien.Faction);
        Assert.False(alien.HitByFire);
        // Without the flag the fire hurts it at the aliens' turn.
        alien.Faction = BattleFaction.Player;
        alien.HitByFire = false;
        End(arena, BattleFaction.Player);
        Assert.InRange(100 - alien.Health, 5, 10);
        Assert.Equal(2, alien.Fire);
    }

    [Fact]
    public void AnArmorsFireResistanceCutsTheFireDamageOfItsOwnTurn()
    {
        var arena = Duel(alienExtra: "    damageModifier: [1, 1, 0, 1, 1, 1, 1, 1, 1, 1, 1]\n");
        var alien = arena.Alien;
        Prepare(arena, alien);
        alien.Fire = 2;
        End(arena, BattleFaction.Player);
        Assert.Equal(100, alien.Health);
        Assert.Equal(1, alien.Fire);
    }

    [Fact]
    public void ASmallUnitHealsItsStunWhileOutAndABigOneOnlyWhileItIsNot()
    {
        var arena = Duel(alienExtra: "    recovery: {stun: {flatOne: 5}}\n");
        var alien = arena.Alien;
        Prepare(arena, alien);
        alien.Status = BattleUnitStatus.Unconscious;
        alien.StunLevel = 150;
        End(arena, BattleFaction.Player);
        Assert.Equal(145, alien.StunLevel);
        // An unconscious small unit wants to surrender once it wakes up.
        Assert.True(alien.WantsToSurrender);

        var big = Duel(alienExtra: "    recovery: {stun: {flatOne: 5}}\n");
        var giant = new BattleUnit(41, BattleFaction.Hostile, BattleController.Ai)
        {
            Stats = big.Alien.Stats,
            ArmorId = big.Alien.ArmorId,
            ArmorSize = 2,
            UnitType = big.Alien.UnitType,
            Health = 100,
            MovementType = 0,
            Status = BattleUnitStatus.Unconscious,
            StunLevel = 150,
        };
        big.Battle.AddUnit(giant);
        big.Battle.SetTile(giant, new BattlePosition(20, 20, 0));
        Prepare(big, giant);
        giant.Status = BattleUnitStatus.Unconscious;
        giant.StunLevel = 150;
        End(big, BattleFaction.Player);
        Assert.Equal(150, giant.StunLevel);
        // The same unit standing heals.
        giant.Status = BattleUnitStatus.Standing;
        End(big, BattleFaction.Player);
        Assert.Equal(145, giant.StunLevel);
    }

    [Fact]
    public void AnOutUnitRecoversNoTimeUnitsEnergyHealthOrMana()
    {
        var arena = Duel(alienExtra: "    recovery:\n      mana: {flatOne: 4}\n      morale: {flatOne: 9}\n");
        var alien = arena.Alien;
        Prepare(arena, alien);
        alien.Status = BattleUnitStatus.Unconscious;
        alien.StunLevel = 150;
        alien.Morale = 30;
        End(arena, BattleFaction.Player);
        // (No time units or energy and no mana or morale for an unconscious unit; a unit that is out takes no part: the unit stays out.)
        Assert.Equal((0, 0, 0, 30), (alien.TimeUnits, alien.Energy, alien.Mana, alien.Morale));
    }

    [Fact]
    public void AMindControlledUnitReturnsToItsSideWithoutRecoveringAnything()
    {
        var arena = Duel();
        var alien = arena.Alien;
        Prepare(arena, alien);
        alien.Faction = BattleFaction.Player;
        alien.TimeUnits = 7;
        alien.FatalWounds[1] = 2;
        alien.IsSurrendering = true;
        // The aliens' turn (the unit is theirs by origin only): its stats rest (the wounds bleed) and it stays X-COM's.
        End(arena, BattleFaction.Player);
        Assert.Equal((98, 7, BattleFaction.Player), (alien.Health, alien.TimeUnits, alien.Faction));
        End(arena, BattleFaction.Hostile);
        // X-COM's turn: the unit is a unit of the side, but another side controlled it: it goes home and recovers nothing.
        End(arena, BattleFaction.Neutral);
        Assert.Equal((98, 7, BattleFaction.Hostile, false), (alien.Health, alien.TimeUnits, alien.Faction, alien.IsSurrendering));
    }

    [Fact]
    public void ASoldierControlledByTheAliensGoesHomeAtTheAliensTurn()
    {
        var arena = Duel();
        var soldier = arena.Soldier;
        Prepare(arena, soldier);
        soldier.Faction = BattleFaction.Hostile;
        soldier.TimeUnits = 5;
        End(arena, BattleFaction.Player);
        Assert.Equal((BattleFaction.Player, 5), (soldier.Faction, soldier.TimeUnits));
    }

    [Fact]
    public void AHostileUnitTurnedNeutralRestsAtTheAliensTurnIsLeftAtTheNeutralOneAndReturnsAtXcomsWithoutRecovery()
    {
        var arena = Duel();
        var alien = arena.Alien;
        Prepare(arena, alien);
        alien.Faction = BattleFaction.Neutral;
        alien.FatalWounds[1] = 2;
        alien.TimeUnits = 9;
        alien.Health = 50;
        End(arena, BattleFaction.Player);
        // The aliens' turn: updateUnitStats(false, true).
        Assert.Equal((48, 9, BattleFaction.Neutral), (alien.Health, alien.TimeUnits, alien.Faction));
        // The neutral turn: nothing of its own.
        End(arena, BattleFaction.Hostile);
        Assert.Equal((48, 9, BattleFaction.Neutral), (alien.Health, alien.TimeUnits, alien.Faction));
        // X-COM's turn: it converts back to the aliens and does not recover (prepareNewTurn's side check).
        End(arena, BattleFaction.Neutral);
        Assert.Equal((48, 9, BattleFaction.Hostile), (alien.Health, alien.TimeUnits, alien.Faction));
    }

    [Fact]
    public void AReturningHostileUnitsAiTargetsXcomAgain()
    {
        var arena = Duel();
        var alien = arena.Alien;
        Prepare(arena, alien);
        alien.Faction = BattleFaction.Neutral;
        alien.Ai ??= new BattleAiState(BattleFaction.Hostile, alien.TimeUnits);
        alien.Ai.TargetFaction = (int)BattleFaction.Neutral;
        End(arena, BattleFaction.Neutral);
        Assert.Equal((int)BattleFaction.Player, alien.Ai!.TargetFaction);
    }

    [Fact]
    public void AUnitThatIsOutOfTheGameTakesNoPartInTheNewTurn()
    {
        var arena = Duel();
        var soldier = arena.Soldier;
        Prepare(arena, soldier);
        soldier.Status = BattleUnitStatus.IgnoreMe;
        soldier.TurnsSinceStunned = 4;
        End(arena, BattleFaction.Neutral);
        Assert.Equal((0, 4), (soldier.TimeUnits, soldier.TurnsSinceStunned));
    }

    // ---- prepareMorale ----

    [Fact]
    public void AUnitWithNoMoraleLeftPanicsOrGoesBerserkAtItsBraveryChanceAndWantsToSurrender()
    {
        foreach (var (berserkChance, expected) in new[] { (100, BattleUnitStatus.Berserk), (0, BattleUnitStatus.Panicking) })
        {
            var arena = Duel(unitExtra: $"    berserkChance: {berserkChance}\n");
            var alien = arena.Alien;
            Prepare(arena, alien);
            alien.Morale = 0;
            End(arena, BattleFaction.Player);
            Assert.Equal((expected, true, true), (alien.Status, alien.WantsToSurrender, alien.HasPanickedLastTurn));
        }
    }

    [Fact]
    public void ASoldierWithoutAUnitRuleGoesBerserkOnOneRollInThree()
    {
        var results = new HashSet<BattleUnitStatus>();
        for (var seed = 0; seed < 15; seed++)
        {
            var arena = Duel();
            Prepare(arena, arena.Soldier);
            arena.Soldier.Morale = 0;
            arena.Battle.Random = new Oxce.Core.Random.SplitMix64RandomSource((ulong)seed + 1);
            End(arena, BattleFaction.Neutral);
            results.Add(arena.Soldier.Status);
        }
        Assert.Equal([BattleUnitStatus.Panicking, BattleUnitStatus.Berserk], results.Order());
    }

    [Fact]
    public void AnAvoidedPanicTrainsBraveryOnlyWhenThereWasAChance()
    {
        var arena = Duel();
        var soldier = arena.Soldier;
        Prepare(arena, soldier);
        soldier.Morale = 100;
        End(arena, BattleFaction.Neutral);
        // Morale 100: the chance is 0 or below: no experience.
        Assert.Equal(0, soldier.Experience.Bravery);
        Assert.False(soldier.HasPanickedLastTurn);
        soldier.Morale = 51;
        arena.Battle.Random = new Oxce.Core.Random.SplitMix64RandomSource(7);
        End(arena, BattleFaction.Neutral);
        // A chance below 0 (morale above 50) is no chance: no panic and no experience; 49 gives 2 and trains.
        Assert.Equal((false, 0), (soldier.HasPanickedLastTurn, (int)soldier.Experience.Bravery));
        soldier.Morale = 49;
        soldier.Status = BattleUnitStatus.Standing;
        var before = soldier.Experience.Bravery;
        var trained = 0;
        for (var seed = 0; seed < 20; seed++)
        {
            soldier.Morale = 49;
            soldier.Status = BattleUnitStatus.Standing;
            arena.Battle.Random = new Oxce.Core.Random.SplitMix64RandomSource((ulong)seed + 100);
            End(arena, BattleFaction.Neutral);
            if (!soldier.HasPanickedLastTurn) trained++;
        }
        Assert.Equal(before + trained, soldier.Experience.Bravery);
        Assert.True(trained > 0);
    }

    [Fact]
    public void AFearImmuneUnitRecoversNoMoraleButOtherwiseDoes()
    {
        const string Recovery = "    recovery:\n      morale: {flatOne: 9}\n";
        var immune = Duel(alienExtra: Recovery + "    fearImmune: true\n");
        Prepare(immune, immune.Alien);
        immune.Alien.Morale = 30;
        End(immune, BattleFaction.Player);
        Assert.Equal(30, immune.Alien.Morale);

        var ordinary = Duel(alienExtra: Recovery);
        Prepare(ordinary, ordinary.Alien);
        ordinary.Alien.Morale = 30;
        End(ordinary, BattleFaction.Player);
        Assert.Equal(39, ordinary.Alien.Morale);
    }

    [Fact]
    public void AUnitThatDiesFromItsWoundsOrFireLosesItsAi()
    {
        foreach (var burning in new[] { false, true })
        {
            var arena = Duel();
            var alien = arena.Alien;
            Prepare(arena, alien);
            alien.Ai ??= new BattleAiState(BattleFaction.Hostile, alien.TimeUnits);
            alien.Health = 1;
            if (burning) alien.Fire = 3;
            else alien.FatalWounds[1] = 2;
            End(arena, BattleFaction.Player);
            Assert.True(alien.Health <= 0);
            Assert.Null(alien.Ai);
        }
        // A unit that lives keeps it.
        var alive = Duel();
        Prepare(alive, alive.Alien);
        alive.Alien.Ai ??= new BattleAiState(BattleFaction.Hostile, alive.Alien.TimeUnits);
        alive.Alien.FatalWounds[1] = 2;
        End(alive, BattleFaction.Player);
        Assert.NotNull(alive.Alien.Ai);
    }

    [Fact]
    public void TheTurnsSinceStunnedCountStopsForAUnitThatIsOutAndAtTheMaximum()
    {
        var arena = Duel();
        Prepare(arena, arena.Alien);
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        arena.Alien.StunLevel = 150;
        arena.Alien.TurnsSinceStunned = 4;
        End(arena, BattleFaction.Player);
        Assert.Equal(4, arena.Alien.TurnsSinceStunned);
        foreach (var (before, after) in new[] { (254, 255), (255, 255) })
        {
            var standing = Duel();
            Prepare(standing, standing.Alien);
            standing.Alien.TurnsSinceStunned = (byte)before;
            End(standing, BattleFaction.Player);
            Assert.Equal(after, standing.Alien.TurnsSinceStunned);
        }
    }

    // ---- the recovery scripts ----

    private const string Bonus = "soldierBonuses:\n  - name: BONUS_TEST\n    recovery: {RECOVERY}\n";

    private static string Event(string parser, string code, int offset = 1) =>
        "\nextended:\n  scripts:\n    PARSER:\n      - new: global-PARSER\n        offset: OFFSET\n        code: |\n          CODE\n".Replace("PARSER", parser, StringComparison.Ordinal)
            .Replace("OFFSET", offset.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal).Replace("CODE", code, StringComparison.Ordinal);

    /// <summary>The recovering stats of the soldier after X-COM's turn starts, from 100 health of 100 (less 40), 0 mana of 20, 50 morale, 30 stun and 0 time units and energy.</summary>
    private static (int Time, int Energy, int Health, int Mana, int Morale, int Stun) Recovered(Arena arena, BattleRestoreCampaign? link = null)
    {
        var soldier = arena.Soldier;
        Prepare(arena, soldier);
        soldier.Health = 60;
        soldier.Morale = 50;
        soldier.StunLevel = 30;
        soldier.TimeUnits = 30;
        soldier.Energy = 30;
        soldier.Mana = 10;
        End(arena, BattleFaction.Neutral, link);
        return (soldier.TimeUnits, soldier.Energy, soldier.Health, soldier.Mana, soldier.Morale, soldier.StunLevel);
    }

    private static string Code(CampaignReason? reason) => reason?.Code ?? "";

    [Theory]
    [InlineData("time")]
    [InlineData("energy")]
    [InlineData("health")]
    [InlineData("mana")]
    [InlineData("morale")]
    [InlineData("stun")]
    public void AnArmorsRecoveryWrittenAsCodeRecoversAsItsCoefficientsDo(string kind)
    {
        // The script takes 3 from the external bonus (what the soldier's bonuses summed): the same as the coefficients that take 3.
        var coefficients = Recovered(Duel(soldierExtra: $"    recovery: {{{kind}: {{flatOne: -3}}}}\n"));
        var scripted = Recovered(Duel(soldierExtra: $"    recovery: {{{kind}: \"sub bonus 3; return bonus;\"}}\n"));
        Assert.Equal(coefficients, scripted);
        // And it is a recovery: the stat moved from the plain armor's (a script that adds nothing leaves the external 0).
        Assert.NotEqual(Recovered(Duel(soldierExtra: $"    recovery: {{{kind}: \"return bonus;\"}}\n")), scripted);
    }

    [Theory]
    [InlineData("time")]
    [InlineData("energy")]
    [InlineData("health")]
    [InlineData("mana")]
    [InlineData("morale")]
    [InlineData("stun")]
    public void ASoldierBonusRecoveryWrittenAsCodeRecoversAsItsCoefficientsDo(string kind)
    {
        // The soldier bonus's value is the external bonus of the armor's: the code that adds 3 recovers what the coefficients that add 3 do.
        var noTime = kind == "time" ? "    recovery: {time: {flatOne: 0}}\n" : "";
        var coefficients = Duel(soldierExtra: noTime, global: Bonus.Replace("{RECOVERY}", $"{{{kind}: {{flatOne: -3}}}}", StringComparison.Ordinal));
        var scripted = Duel(soldierExtra: noTime, global: Bonus.Replace("{RECOVERY}", $"{{{kind}: \"sub bonus 3; return bonus;\"}}", StringComparison.Ordinal));
        var plain = Duel(soldierExtra: noTime, global: Bonus.Replace("{RECOVERY}", $"{{{kind}: \"return bonus;\"}}", StringComparison.Ordinal));
        var expected = Recovered(coefficients, BonusLink(coefficients));
        Assert.Equal(expected, Recovered(scripted, BonusLink(scripted)));
        Assert.NotEqual(expected, Recovered(plain, BonusLink(plain)));
        // A soldier without the bonus recovers by the armor alone.
        Assert.Equal(Recovered(Duel(soldierExtra: noTime)), Recovered(Duel(soldierExtra: noTime, global: Bonus.Replace("{RECOVERY}", $"{{{kind}: \"sub bonus 3; return bonus;\"}}", StringComparison.Ordinal))));
    }

    [Theory]
    [InlineData("time", false)]
    [InlineData("energy", false)]
    [InlineData("health", false)]
    [InlineData("mana", false)]
    [InlineData("morale", false)]
    [InlineData("stun", false)]
    [InlineData("time", true)]
    [InlineData("energy", true)]
    [InlineData("health", true)]
    [InlineData("mana", true)]
    [InlineData("morale", true)]
    [InlineData("stun", true)]
    public void AGlobalRecoveryEventRunsAfterOrBeforeTheCoefficientsInTheOwnersPlace(string kind, bool soldier)
    {
        var parser = soldier ? $"{kind}SoldierRecoveryBonusStats" : $"{kind}RecoveryBonusStats";
        // Each bonus here recovers 5 (the soldier bonus's, then the armor's, which has the soldier bonuses' sum as its external bonus).
        var extra = $"    recovery: {{{kind}: {{flatOne: 5}}}}\n";
        var noTime = kind == "time" ? "    recovery: {time: {flatOne: 0}}\n" : "";
        var bonus = Bonus.Replace("{RECOVERY}", $"{{{kind}: {{flatOne: 5}}}}", StringComparison.Ordinal);
        Arena Make(string events) => soldier ? Duel(soldierExtra: noTime, global: bonus + events) : Duel(soldierExtra: extra, global: events);
        BattleRestoreCampaign? Link(Arena arena) => soldier ? BonusLink(arena) : null;
        var baseline = Make("");
        var plain = Recovered(baseline, Link(baseline));
        // After the owner's coefficients a doubling doubles the sum so far; before them it doubles only the external bonus.
        var after = Make(Event(parser, "mul bonus 2; return bonus;"));
        var before = Make(Event(parser, "mul bonus 2; return bonus;", offset: -1));
        var doubledAfter = Recovered(after, Link(after));
        var doubledBefore = Recovered(before, Link(before));
        Assert.NotEqual(plain, doubledAfter);
        // Before the coefficients the event doubles an external bonus of 0 (the soldier bonus's, or the armor's, whose soldier bonus sum is 0 with none), so the recovery stays the plain one.
        Assert.Equal(plain, doubledBefore);
    }

    // ---- NextTurnState::applyEnvironmentalConditionToFaction ----

    private static Arena Enviro(string friendly = "", string hostile = "", string neutral = "", string alienExtra = "")
    {
        var conditions = "    environmentalConditions:\n";
        if (friendly.Length != 0) conditions += $"      STR_FRIENDLY: {{{friendly}}}\n";
        if (hostile.Length != 0) conditions += $"      STR_HOSTILE: {{{hostile}}}\n";
        if (neutral.Length != 0) conditions += $"      STR_NEUTRAL: {{{neutral}}}\n";
        var arena = Duel(grenade: "power: 10", alienExtra: alienExtra, more: rules => rules.Replace("    armorTransformations: {ARMOR: SUIT}\n",
            "    armorTransformations: {ARMOR: SUIT}\n" + conditions, StringComparison.Ordinal));
        arena.Battle.EnviroEffectsId = "ENV_SUIT";
        arena.Battle.EnvironmentalConditions = (true, true, true);
        return arena;
    }

    [Fact]
    public void TheEnvironmentHurtsTheAliensAtTheirTurnFromBelowWithNoAttacker()
    {
        var arena = Enviro(hostile: "chancePerTurn: 100, weaponOrAmmo: GRENADE, side: 0, bodyPart: 1");
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.Events.Drain();
        var casualties = arena.Battle.ApplyEnvironmentalConditions();
        Assert.Empty(casualties);
        var hit = Assert.Single(arena.Battle.Events.Of<UnitHit>());
        Assert.Equal((arena.Alien.Id, -1), (hit.UnitId, hit.AttackerId));
        Assert.True(arena.Alien.Health < 100);
        Assert.Equal(100, arena.Soldier.Health);
    }

    [Fact]
    public void ASideOverrideChoosesTheArmorSideAndTheBodyPartOverrideTheWoundedPart()
    {
        // Front armor stops the grenade's damage; the under side has none: the hit lands where the condition names, not from below.
        const string Armor = "    frontArmor: 1000\n    underArmor: 0\n    rearArmor: 0\n";
        var front = Enviro(hostile: $"chancePerTurn: 100, weaponOrAmmo: GRENADE, side: {BattleUnit.SideFront}", alienExtra: Armor);
        front.Battle.Side = BattleFaction.Hostile;
        front.Battle.ApplyEnvironmentalConditions();
        Assert.Equal((100, BattleUnit.SideFront), (front.Alien.Health, front.Alien.FatalShotSide));
        var under = Enviro(hostile: $"chancePerTurn: 100, weaponOrAmmo: GRENADE, side: {BattleUnit.SideUnder}", alienExtra: Armor);
        under.Battle.Side = BattleFaction.Hostile;
        under.Battle.ApplyEnvironmentalConditions();
        Assert.True(under.Alien.Health < 100);
        Assert.Equal(BattleUnit.SideUnder, under.Alien.FatalShotSide);

        // Both overrides named: that side and body part.
        var named = Enviro(hostile: $"chancePerTurn: 100, weaponOrAmmo: GRENADE, side: {BattleUnit.SideRear}, bodyPart: {BattleUnit.BodyPartLeftLeg}", alienExtra: Armor);
        named.Battle.Side = BattleFaction.Hostile;
        named.Battle.ApplyEnvironmentalConditions();
        Assert.Equal((BattleUnit.SideRear, BattleUnit.BodyPartLeftLeg), (named.Alien.FatalShotSide, named.Alien.FatalShotBodyPart));
        // A negative other than -1 is no random draw: the front and the torso.
        var other = Enviro(hostile: "chancePerTurn: 100, weaponOrAmmo: GRENADE, side: -2, bodyPart: -3", alienExtra: Armor);
        other.Battle.Side = BattleFaction.Hostile;
        other.Battle.ApplyEnvironmentalConditions();
        Assert.Equal((BattleUnit.SideFront, BattleUnit.BodyPartTorso), (other.Alien.FatalShotSide, other.Alien.FatalShotBodyPart));
        // -1 draws both at random, in range.
        var random = Enviro(hostile: "chancePerTurn: 100, weaponOrAmmo: GRENADE, side: -1, bodyPart: -1", alienExtra: Armor);
        random.Battle.Side = BattleFaction.Hostile;
        random.Battle.ApplyEnvironmentalConditions();
        Assert.InRange(random.Alien.FatalShotSide, BattleUnit.SideFront, BattleUnit.SideUnder);
        Assert.InRange(random.Alien.FatalShotBodyPart, BattleUnit.BodyPartHead, BattleUnit.BodyPartLeftLeg);
    }

    [Fact]
    public void TheConditionLeavesDeadAndIgnoredUnitsAndUnitsOfOtherFactionsAlone()
    {
        var arena = Enviro(hostile: "chancePerTurn: 100, weaponOrAmmo: GRENADE");
        BattleUnit Spare(int id, BattleUnitStatus status, BattleFaction original, int x)
        {
            var spare = new BattleUnit(id, original, BattleController.Ai)
            {
                Stats = arena.Alien.Stats,
                ArmorId = arena.Alien.ArmorId,
                ArmorSize = 1,
                UnitType = arena.Alien.UnitType,
                Health = 50,
                MovementType = 0,
            };
            arena.Battle.AddUnit(spare);
            arena.Battle.SetTile(spare, new BattlePosition(x, 20, 0));
            spare.Status = status;
            spare.Health = 50;
            return spare;
        }

        var dead = Spare(50, BattleUnitStatus.Dead, BattleFaction.Hostile, 20);
        var ignored = Spare(51, BattleUnitStatus.IgnoreMe, BattleFaction.Hostile, 21);
        // A hostile unit mind controlled by X-COM is of its original faction (hurt); an X-COM one controlled by the aliens is not.
        var controlled = Spare(52, BattleUnitStatus.Standing, BattleFaction.Hostile, 22);
        controlled.Faction = BattleFaction.Player;
        var turned = Spare(53, BattleUnitStatus.Standing, BattleFaction.Player, 23);
        turned.Faction = BattleFaction.Hostile;
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.Events.Drain();
        arena.Battle.ApplyEnvironmentalConditions();
        Assert.Equal((50, 50, 50), (dead.Health, ignored.Health, turned.Health));
        Assert.True(arena.Alien.Health < 100);
        Assert.True(controlled.Health < 50);
        Assert.DoesNotContain(arena.Battle.Events.Of<UnitHit>(), hit => hit.UnitId is 50 or 51 or 53);
    }

    [Fact]
    public void AUnitTheConditionKillsFallsAsAHiddenExplosionDoes()
    {
        // checkForCasualties(nullptr, {}, true, false): the death is by an explosion (the unit is turned and falls at once), not a fatal wound.
        var arena = Enviro(hostile: "chancePerTurn: 100, weaponOrAmmo: GRENADE");
        arena.Alien.Health = 1;
        arena.Alien.Direction = 6;
        arena.Battle.Side = BattleFaction.Hostile;
        var casualties = arena.Battle.ApplyEnvironmentalConditions();
        Assert.Contains(casualties, casualty => casualty.UnitId == arena.Alien.Id && casualty.Status == BattleUnitStatus.Dead);
        Assert.Equal(3, arena.Alien.Direction);

        // A soldier it kills is not "killed by nothing" (the fatal wound's notice): the death is the explosion's.
        var xcom = Enviro(friendly: "chancePerTurn: 100, weaponOrAmmo: GRENADE");
        xcom.Soldier.Health = 1;
        xcom.Soldier.NotificationShown = 0;
        xcom.Battle.Side = BattleFaction.Player;
        xcom.Battle.Turn = 2;
        xcom.Battle.ApplyEnvironmentalConditions();
        Assert.Equal((BattleUnitStatus.Dead, 0), (xcom.Soldier.Status, xcom.Soldier.NotificationShown));
    }

    [Fact]
    public void AConditionWithAChanceAndNoItemOfTheModRefusesTheSideChangeBeforeAnyChange()
    {
        foreach (var weapon in new[] { "", "NO_SUCH_ITEM" })
        {
            var arena = Enviro(hostile: $"chancePerTurn: 30, weaponOrAmmo: '{weapon}'");
            var content = arena.Campaign.Content;
            var link = BattleRestoreCampaign.From(arena.Campaign);
            arena.Battle.Side = BattleFaction.Player;
            Assert.Equal("battle.environmental-condition-item-unknown", Code(arena.Battle.TurnEndRefusal(content, link)));
            // A faction the battle did not draw, a condition without a chance and one that names an item need no refusal.
            arena.Battle.EnvironmentalConditions = (true, false, true);
            Assert.Equal("", Code(arena.Battle.TurnEndRefusal(content, link)));
        }
        var none = Enviro(hostile: "chancePerTurn: 0, weaponOrAmmo: NO_SUCH_ITEM");
        none.Battle.Side = BattleFaction.Player;
        Assert.Equal("", Code(none.Battle.TurnEndRefusal(none.Campaign.Content, BattleRestoreCampaign.From(none.Campaign))));
        var named = Enviro(hostile: "chancePerTurn: 30, weaponOrAmmo: GRENADE");
        named.Battle.Side = BattleFaction.Player;
        Assert.Equal("", Code(named.Battle.TurnEndRefusal(named.Campaign.Content, BattleRestoreCampaign.From(named.Campaign))));
    }

    [Fact]
    public void TheFriendlyConditionSparesTheFirstTurnAndHurtsXcomAfterIt()
    {
        var arena = Enviro(friendly: "chancePerTurn: 100, weaponOrAmmo: GRENADE");
        arena.Battle.Side = BattleFaction.Player;
        Assert.Equal(1, arena.Battle.Turn);
        arena.Battle.ApplyEnvironmentalConditions();
        Assert.Equal(100, arena.Soldier.Health);
        arena.Battle.Turn = 2;
        arena.Battle.ApplyEnvironmentalConditions();
        Assert.True(arena.Soldier.Health < 100);
        // The aliens are not X-COM: only the soldier was hurt.
        Assert.Equal(100, arena.Alien.Health);
    }

    [Fact]
    public void AConditionsTurnRangeChanceAndTheBattlesDrawLimitIt()
    {
        foreach (var (turn, text, enabled) in new[]
        {
            (6, "chancePerTurn: 100, lastTurn: 5, weaponOrAmmo: GRENADE", true), (1, "chancePerTurn: 100, firstTurn: 2, weaponOrAmmo: GRENADE", true),
            (3, "chancePerTurn: 0, weaponOrAmmo: GRENADE", true), (3, "chancePerTurn: 100, weaponOrAmmo: GRENADE", false),
        })
        {
            var arena = Enviro(hostile: text);
            arena.Battle.Side = BattleFaction.Hostile;
            arena.Battle.Turn = turn;
            arena.Battle.EnvironmentalConditions = (true, enabled, true);
            arena.Battle.ApplyEnvironmentalConditions();
            Assert.Equal(100, arena.Alien.Health);
        }
        // Inside its range the same condition hurts.
        var inside = Enviro(hostile: "chancePerTurn: 100, firstTurn: 2, lastTurn: 5, weaponOrAmmo: GRENADE");
        inside.Battle.Side = BattleFaction.Hostile;
        inside.Battle.Turn = 5;
        inside.Battle.ApplyEnvironmentalConditions();
        Assert.True(inside.Alien.Health < 100);
    }

    [Fact]
    public void TheHostileAndNeutralConditionsApplyTogetherWhileAnAlienStandsAndAKilledUnitIsACasualty()
    {
        var arena = Enviro(hostile: "chancePerTurn: 100, weaponOrAmmo: GRENADE", neutral: "chancePerTurn: 100, weaponOrAmmo: GRENADE");
        var civilian = new BattleUnit(40, BattleFaction.Neutral, BattleController.Ai)
        {
            Stats = arena.Alien.Stats,
            ArmorId = arena.Alien.ArmorId,
            ArmorSize = 1,
            UnitType = arena.Alien.UnitType,
            Health = 1,
            MovementType = 0,
        };
        arena.Battle.AddUnit(civilian);
        arena.Battle.SetTile(civilian, new BattlePosition(20, 20, 0));
        arena.Battle.Side = BattleFaction.Hostile;
        var casualties = arena.Battle.ApplyEnvironmentalConditions();
        Assert.True(arena.Alien.Health < 100);
        Assert.Contains(casualties, casualty => casualty.UnitId == civilian.Id && casualty.Status == BattleUnitStatus.Dead);
        Assert.Equal(BattleUnitStatus.Dead, civilian.Status);

        // With no alien left standing neither condition applies (the neutral side's turn alone does not apply it either).
        var none = Enviro(hostile: "chancePerTurn: 100, weaponOrAmmo: GRENADE");
        none.Alien.Status = BattleUnitStatus.Unconscious;
        none.Battle.Side = BattleFaction.Hostile;
        none.Battle.Events.Drain();
        none.Battle.ApplyEnvironmentalConditions();
        Assert.Empty(none.Battle.Events.Of<UnitHit>());
    }

    [Fact]
    public void ABattleWithoutEnviroEffectsHasNoConditions()
    {
        var arena = Duel();
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.EnvironmentalConditions = (true, true, true);
        Assert.Empty(arena.Battle.ApplyEnvironmentalConditions());
        Assert.Equal(100, arena.Alien.Health);
    }

    // ---- the selection at X-COM's turn ----

    [Fact]
    public void XcomsTurnStartsTheSearchFromTheNeutralSidesSelectionAndEndsWithNoneWhenNoXcomUnitIsSelectable()
    {
        var arena = Duel();
        Prepare(arena, arena.Soldier);
        arena.Alien.Faction = BattleFaction.Neutral;
        arena.Battle.SelectedUnitId = null;
        End(arena, BattleFaction.Player);
        End(arena, BattleFaction.Hostile);
        // The neutral side's turn selected its unit; X-COM's search goes on from it to the soldier.
        Assert.Equal(arena.Alien.Id, arena.Battle.SelectedUnitId);
        End(arena, BattleFaction.Neutral);
        Assert.Equal(arena.Soldier.Id, arena.Battle.SelectedUnitId);

        // With no X-COM unit to select the loop ends with no selection (the reference would not leave it).
        var dead = Duel();
        dead.Alien.Faction = BattleFaction.Neutral;
        dead.Soldier.Status = BattleUnitStatus.Dead;
        dead.Battle.SelectedUnitId = dead.Alien.Id;
        End(dead, BattleFaction.Neutral);
        Assert.Null(dead.Battle.SelectedUnitId);
    }
}
