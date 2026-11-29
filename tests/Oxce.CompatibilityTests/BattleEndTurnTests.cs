using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleDamageTests;
using static Oxce.CompatibilityTests.BattlePanicTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S11: the <see cref="EndTurn"/> command (<c>BattlescapeGame::requestEndTurn</c>, <c>NextTurnState::close</c>, the panics before the first command
/// of a side) on the flat arena of the damage tests, the soldier at (10, 10) and the alien five tiles east. The AI's turn is a later slice, so most tests give the
/// alien a second player slot (a human plays the hostile side) or take it out of the battle.
/// </summary>
public sealed class BattleEndTurnTests
{
    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    private static CampaignCommandResult End(Arena arena, BattleUnit unit) => arena.Campaign.Execute(new EndTurn(unit.Id));

    /// <summary>The arena with the alien played by a second slot, so the hostile side's turn is a human's.</summary>
    private static Arena Hosted(string global = "", Func<string, string>? more = null)
    {
        var arena = Make(global: global, more: more);
        arena.Alien.Controller = BattleController.Human(1);
        return arena;
    }

    /// <summary>The state a refused command must leave alone.</summary>
    private static (long Revision, BattleFaction Side, int Turn, object Random) Frozen(Arena arena) =>
        (arena.Battle.Revision, arena.Battle.Side, arena.Battle.Turn, arena.Campaign.Random.State);

    private static T Single<T>(IEnumerable<ICampaignEvent> events) where T : ICampaignEvent => Assert.Single(events.OfType<T>());

    // ---- what the command refuses, before anything changes ----

    [Fact]
    public void EndTurnIsRefusedForAnAiPlayedSideWithALiveUnit()
    {
        var arena = Make();
        var before = Frozen(arena);
        Assert.Equal("battle.ai-turn-unsupported", Refusal(End(arena, arena.Soldier)));
        Assert.Equal(before, Frozen(arena));
    }

    [Fact]
    public void EndTurnIsRefusedForAnAiPlayedSideWithAnUnconsciousUnitThatWouldWakeUp()
    {
        var arena = Make();
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        arena.Alien.StunLevel = 150;
        var before = Frozen(arena);
        Assert.Equal("battle.ai-turn-unsupported", Refusal(End(arena, arena.Soldier)));
        Assert.Equal(before, Frozen(arena));
        // A dead one does not count (and the battle is then over for the aliens).
        arena.Alien.Status = BattleUnitStatus.Dead;
        Assert.DoesNotContain(End(arena, arena.Soldier).Events, static @event => @event is CampaignActionBlocked);
    }

    [Fact]
    public void EndTurnIsRefusedWhenADeathCouldTurnAUnitIntoOneOfAnAiPlayedSide()
    {
        var arena = Make();
        arena.Alien.Status = BattleUnitStatus.Dead;
        // A soldier whose death leaves a unit of the hostile side behind (its spawn unit is a rule of the mod).
        arena.Soldier.SpawnUnit = "ALIEN";
        var before = Frozen(arena);
        Assert.Equal("battle.ai-turn-unsupported", Refusal(End(arena, arena.Soldier)));
        Assert.Equal(before, Frozen(arena));
        // A spawn unit that is no rule of the mod converts nobody.
        arena.Soldier.SpawnUnit = "NO_SUCH_UNIT";
        Assert.DoesNotContain(End(arena, arena.Soldier).Events, static @event => @event is CampaignActionBlocked);
    }

    [Fact]
    public void EndTurnIsRefusedForANeutralAiUnitAfterTheHostileSidesTurn()
    {
        var arena = Hosted();
        var civilian = new BattleUnit(41, BattleFaction.Neutral, BattleController.Ai) { Stats = arena.Alien.Stats, ArmorId = arena.Alien.ArmorId, ArmorSize = 1, UnitType = arena.Alien.UnitType, Health = 100 };
        arena.Battle.AddUnit(civilian);
        arena.Battle.SetTile(civilian, At(20, 20));
        // The brutal civilians' AI is S21 to S25's (the classic AI plays the other civilians).
        arena.Battle.Options = arena.Battle.Options with { Pathing = new BattlePathingOptions { BrutalCivilians = true } };
        // The aliens' turn is a human's: X-COM ends its turn, then the aliens' end would reach the neutral AI side.
        Assert.DoesNotContain(End(arena, arena.Soldier).Events, static @event => @event is CampaignActionBlocked);
        var before = Frozen(arena);
        Assert.Equal("battle.ai-turn-unsupported", Refusal(End(arena, arena.Alien)));
        Assert.Equal(before, Frozen(arena));
    }

    [Fact]
    public void EndTurnIsRefusedWhenAnAiAlienXcomMindControlsWouldReturnToAHostileSideAHumanPlays()
    {
        var arena = Hosted();
        var stray = new BattleUnit(900, BattleFaction.Hostile, BattleController.Ai) { Stats = arena.Alien.Stats, ArmorId = arena.Alien.ArmorId, ArmorSize = 1, UnitType = arena.Alien.UnitType, Health = 100 };
        arena.Battle.AddUnit(stray);
        arena.Battle.SetTile(stray, At(20, 20));
        // X-COM holds it by mind control (its faction and controller are the attacker's, the AI one waits in HomeController) and its own side gets it back at the turn's start.
        stray.Faction = BattleFaction.Player;
        stray.HomeController = stray.Controller;
        stray.Controller = arena.Soldier.Controller;
        var before = Frozen(arena);
        Assert.Equal("battle.human-side-ai-units-unsupported", Refusal(End(arena, arena.Soldier)));
        Assert.Equal(before, Frozen(arena));
        stray.Status = BattleUnitStatus.Dead;
        Assert.DoesNotContain(End(arena, arena.Soldier).Events, static @event => @event is CampaignActionBlocked);
    }

    [Fact]
    public void EndTurnIsRefusedWhenASpawnUnitOrAPrimedSpawningItemCouldMakeAnAiUnitOnAHostileSideAHumanPlays()
    {
        var arena = Hosted();
        // A soldier whose death leaves a hostile unit behind (the unit is X-COM's own, so only the spawn rule names the side).
        arena.Soldier.SpawnUnit = "ALIEN";
        var before = Frozen(arena);
        Assert.Equal("battle.human-side-ai-units-unsupported", Refusal(End(arena, arena.Soldier)));
        Assert.Equal(before, Frozen(arena));
        arena.Soldier.SpawnUnit = "NO_SUCH_UNIT";
        Assert.DoesNotContain(End(arena, arena.Soldier).Events, static @event => @event is CampaignActionBlocked);

        var primed = Hosted(more: rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", "- type: GRENADE\n    battleType: 4\n    weight: 1\n    spawnUnit: ALIEN"));
        var grenade = primed.Battle.AddItemOnTile(new BattleItem(primed.Battle.TakeItemId(), "GRENADE") { FuseTimer = 2 }, At(12, 12));
        Assert.Equal("battle.human-side-ai-units-unsupported", Refusal(End(primed, primed.Soldier)));
        grenade.FuseTimer = -1;
        Assert.DoesNotContain(End(primed, primed.Soldier).Events, static @event => @event is CampaignActionBlocked);
    }

    [Fact]
    public void EndTurnIsRefusedForAUnitThatIsNotALiveUnitOfTheSideOnTurn()
    {
        var arena = Hosted();
        var before = Frozen(arena);
        Assert.Equal("battle.end-turn-unit-unknown", Refusal(End(arena, arena.Alien)));
        Assert.Equal("battle.end-turn-unit-unknown", Refusal(arena.Campaign.Execute(new EndTurn(9999))));
        arena.Soldier.Status = BattleUnitStatus.Dead;
        Assert.Equal("battle.end-turn-unit-unknown", Refusal(End(arena, arena.Soldier)));
        Assert.Equal(before, Frozen(arena));
    }

    [Fact]
    public void EndTurnBringsAReinforcementWaveOfTheAliensTurnAndNotOneOfALaterTurn()
    {
        const string Group = "data: [{customUnitType: ALIEN, lowQty: 1, highQty: 1, itemSets: [[]]}]";
        // (The AI plays the aliens with a decision that leaves every unit where it stands: a wave's units on a side a human plays are refused, see BattleReinforcementTests.)
        var arena = Make(more: static rules => Waves(rules, "{type: LIST, turns: [1], useSpawnNodes: false, mapBlockFilterType: 0, " + Group + "}"));
        arena.Battle.AiDecider = new IdleAi();
        arena.Battle.ReinforcementsRace = "RACE_TEST";
        var units = arena.Battle.Units.Count;
        Assert.DoesNotContain(End(arena, arena.Soldier).Events, static @event => @event is CampaignActionBlocked);
        Assert.Equal(units + 1, arena.Battle.Units.Count);
        // A wave of a later turn does not come.
        var later = Make(more: static rules => Waves(rules, "{type: LIST, turns: [9], useSpawnNodes: false, mapBlockFilterType: 0, " + Group + "}"));
        later.Battle.AiDecider = new IdleAi();
        later.Battle.ReinforcementsRace = "RACE_TEST";
        units = later.Battle.Units.Count;
        Assert.DoesNotContain(End(later, later.Soldier).Events, static @event => @event is CampaignActionBlocked);
        Assert.Equal(units, later.Battle.Units.Count);
    }

    private sealed class IdleAi : IBattleAiDecider
    {
        public void Think(BattleState battle, BattleAiAction action) => action.Target = action.Actor.RequiredPosition;
    }

    private static string Waves(string rules, string wave) => Replaced(rules, "    shade: 0\n    width: 30", $"    shade: 0\n    reinforcements: [{wave}]\n    width: 30");

    // ---- what it runs ----

    /// <summary>Every draw of the battle is 0, so a morale roll fails to avoid the panic and a panic goes berserk.</summary>
    private static void Zero(Arena arena) => arena.Battle.Random = new ScriptedDraws();

    private static string Enviro(string friendly) => "    environmentalConditions:\n      STR_FRIENDLY: {" + friendly + "}\n";

    [Fact]
    public void EndTurnPassesTheTurnToAHumanPlayedHostileSideAndTheAlienIsPreparedForItsTurn()
    {
        var arena = Hosted();
        arena.Alien.TimeUnits = 0;
        arena.Alien.Morale = 100;
        arena.Soldier.TimeUnits = 7;
        var result = End(arena, arena.Soldier);
        Assert.Equal(new BattleSideChanged(1, BattleFaction.Hostile), Single<BattleSideChanged>(result.Events));
        Assert.Equal((BattleFaction.Hostile, 1, arena.Alien.Stats.TimeUnits, 7), (arena.Battle.Side, arena.Battle.Turn, arena.Alien.TimeUnits, arena.Soldier.TimeUnits));
        // The hostile side's own unit is selectable and ends the turn: nothing but the neutral side is left to pass, so X-COM's turn 2 starts.
        var next = End(arena, arena.Alien);
        Assert.Equal<ICampaignEvent>([new BattleSideChanged(1, BattleFaction.Neutral), new BattleSideChanged(2, BattleFaction.Player)], next.Events.OfType<BattleSideChanged>().ToArray());
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        Assert.Null(arena.Battle.PendingOutcome);
        Assert.DoesNotContain(next.Events, static @event => @event is CampaignSaveRequested);
    }

    [Fact]
    public void ACommandAfterTheTurnEndedIsForTheSideOnTurn()
    {
        var arena = Hosted();
        End(arena, arena.Soldier);
        // The soldier's side is no longer on turn.
        Assert.Equal("battle.end-turn-unit-unknown", Refusal(End(arena, arena.Soldier)));
    }

    [Fact]
    public void AUnitThatPanicsAtItsSidesTurnStartIsHandledBeforeItsFirstCommand()
    {
        var arena = Hosted();
        arena.Alien.Morale = 0;
        Zero(arena);
        var result = End(arena, arena.Soldier);
        // The roll (0 below 100) panics it, the draw of 0 makes it berserk; it has no weapon, so it stands, with no time units and 15 morale.
        Assert.Equal(new UnitPanicked(arena.Alien.Id, true, false), Single<UnitPanicked>(result.Events));
        Assert.Equal((BattleUnitStatus.Standing, 0, 15, true), (arena.Alien.Status, arena.Alien.TimeUnits, arena.Alien.Morale, arena.Alien.HasPanickedLastTurn));
        Assert.Equal(arena.Alien.Id, arena.Battle.SelectedUnitId);
        // The soldier's panic comes at its own turn.
        arena.Soldier.Morale = 0;
        var back = End(arena, arena.Alien);
        Assert.Equal(new UnitPanicked(arena.Soldier.Id, true, false), Single<UnitPanicked>(back.Events));
        Assert.Equal((BattleUnitStatus.Standing, 0, 15), (arena.Soldier.Status, arena.Soldier.TimeUnits, arena.Soldier.Morale));
    }

    [Fact]
    public void ThePanicsOfAHostileSideAreHandledForUnitsTheSideStartedWith()
    {
        // A mind controlled alien (X-COM's now) that panics is handled at the aliens' turn start only when it is the aliens' again (HandlePanics reads both factions).
        var arena = Hosted();
        arena.Alien.Status = BattleUnitStatus.Berserk;
        arena.Alien.Faction = BattleFaction.Player;
        arena.Battle.Random = new ScriptedDraws(60);
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.HandlePanics(BattleFaction.Hostile);
        Assert.Equal(BattleUnitStatus.Berserk, arena.Alien.Status);
        arena.Alien.Faction = BattleFaction.Hostile;
        arena.Battle.HandlePanics(BattleFaction.Hostile);
        Assert.Equal(BattleUnitStatus.Standing, arena.Alien.Status);
    }

    [Fact]
    public void KillingTheLastAlienCompletesTheTurnAndRecordsThePendingOutcomeOfTheNewSidesStart()
    {
        var arena = Make();
        arena.Alien.Status = BattleUnitStatus.Dead;
        arena.Alien.Health = 0;
        var result = End(arena, arena.Soldier);
        // NextTurnState::close ends the battle at the aliens' turn start: a win with the live soldiers (finishBattle(false, liveSoldiers)).
        Assert.Equal(new BattleOutcomePending(false, false, 1), Single<BattleOutcomePending>(result.Events));
        Assert.Equal(new BattleOutcome(false, false, 1), arena.Battle.PendingOutcome);
        // Nothing past the outcome runs: no autosave, no panic.
        Assert.DoesNotContain(result.Events, static @event => @event is UnitPanicked or CampaignSaveRequested);
        Assert.Equal(BattleFaction.Hostile, arena.Battle.Side);
    }

    [Fact]
    public void AfterThePendingOutcomeEveryBattleCommandAndSavingAreRefused()
    {
        var arena = Make();
        arena.Alien.Status = BattleUnitStatus.Dead;
        End(arena, arena.Soldier);
        Assert.NotNull(arena.Battle.PendingOutcome);
        var before = Frozen(arena);
        foreach (ICampaignCommand command in new ICampaignCommand[]
        {
            new EndTurn(arena.Soldier.Id), new SelectUnit(arena.Soldier.Id), new TurnUnit(arena.Soldier.Id, At(5, 10)), new WalkUnit(arena.Soldier.Id, At(9, 10)),
        })
        {
            Assert.Equal("battle.outcome-unsupported", Refusal(arena.Campaign.Execute(command)));
        }
        Assert.Equal(BattleFlowReasons.OutcomeUnsupported.Text, arena.Campaign.QuerySaveRefusal());
        Assert.Equal(before, Frozen(arena));
    }

    [Fact]
    public void TheLastSoldierKilledByTheEnvironmentAtXcomsTurnEndsTheBattleOnlyAfterTheDeath()
    {
        var arena = Duel(grenade: "power: 10", more: static rules => rules.Replace("    armorTransformations: {ARMOR: SUIT}\n",
            "    armorTransformations: {ARMOR: SUIT}\n" + Enviro("chancePerTurn: 100, weaponOrAmmo: GRENADE"), StringComparison.Ordinal));
        arena.Battle.EnviroEffectsId = "ENV_SUIT";
        arena.Battle.EnvironmentalConditions = (true, false, false);
        arena.Alien.Controller = BattleController.Human(1);
        arena.Soldier.Health = 1;
        End(arena, arena.Soldier);
        Assert.Null(arena.Battle.PendingOutcome);
        var result = End(arena, arena.Alien);
        // The condition's hit kills the soldier, who is then no live soldier at the end check.
        var events = result.Events;
        var died = events.ToList().FindIndex(static @event => @event is UnitDied);
        Assert.True(died >= 0);
        Assert.True(events.ToList().FindIndex(static @event => @event is BattleOutcomePending) > died);
        Assert.Equal(new BattleOutcome(false, false, 0), arena.Battle.PendingOutcome);
        Assert.Equal((BattleUnitStatus.Dead, BattleFaction.Player, 2), (arena.Soldier.Status, arena.Battle.Side, arena.Battle.Turn));
    }

    [Fact]
    public void AMustDestroyObjectiveIsNotWonByKillingTheLastAlien()
    {
        var arena = Make();
        arena.Battle.ObjectiveType = 14;
        arena.Battle.ObjectiveCount = 1;
        arena.Alien.Status = BattleUnitStatus.Dead;
        End(arena, arena.Soldier);
        Assert.Null(arena.Battle.PendingOutcome);
        // The destroyed objective finishes the battle at the turn's own end check, before the new side's turn starts (no panic or autosave follows).
        var destroyed = Make();
        destroyed.Battle.ObjectiveType = 14;
        destroyed.Battle.ObjectiveCount = 1;
        destroyed.Battle.ObjectivesDestroyed = 1;
        destroyed.Alien.Controller = BattleController.Human(1);
        var result = End(destroyed, destroyed.Soldier);
        Assert.Equal(new BattleOutcomePending(false, false, 1), Single<BattleOutcomePending>(result.Events));
        Assert.Equal(new BattleOutcome(false, false, 1), destroyed.Battle.PendingOutcome);
    }

    [Fact]
    public void TheNewXcomTurnThatIsAMultipleOfFiveAsksForAnAutosaveAndTheBattleTheHostSavesHoldsThePanicsHandled()
    {
        foreach (var (turn, saves) in new[] { (3, false), (4, true), (9, true) })
        {
            var arena = Hosted();
            arena.Battle.Turn = turn;
            End(arena, arena.Soldier);
            var result = End(arena, arena.Alien);
            Assert.Equal(turn + 1, arena.Battle.Turn);
            Assert.Equal(saves, result.Events.OfType<CampaignSaveRequested>().Any(static request => request.Kind == CampaignSaveKind.BattleTurnOne));
        }
        // The request is raised at the turn's start, before the panics (the reference saves before them too); the host saves when the command returns, so the battle it
        // saves holds the soldier's panic handled (ADR 0042).
        var panicking = Hosted();
        panicking.Battle.Turn = 4;
        End(panicking, panicking.Soldier);
        panicking.Soldier.Morale = 0;
        Zero(panicking);
        var events = End(panicking, panicking.Alien).Events.ToList();
        Assert.True(events.FindIndex(static @event => @event is CampaignSaveRequested) < events.FindIndex(static @event => @event is UnitPanicked));
        Assert.Null(panicking.Campaign.QuerySaveRefusal());
        Assert.Equal((BattleUnitStatus.Standing, 15), (panicking.Soldier.Status, panicking.Soldier.Morale));
        Assert.Equal(BattleUnitStatus.Standing, Assert.Single(panicking.Campaign.Capture().Battle!.Units, unit => unit.Id == panicking.Soldier.Id).Status);
    }

    [Fact]
    public void ASaveAndReloadAtTheNextPlayerTurnIsTheSameBattle()
    {
        var arena = Hosted();
        End(arena, arena.Soldier);
        End(arena, arena.Alien);
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        var snapshot = arena.Campaign.Capture();
        var restored = CampaignState.Restore(snapshot, arena.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleStartTests.TerrainFiles(Terrain));
        Assert.Equivalent(BattleSaveUnitTests.SightFree(BattleSaveUnitTests.Loaded(snapshot.Battle!)), BattleSaveUnitTests.SightFree(restored.Capture().Battle!), strict: true);
        Assert.Equal((BattleFaction.Player, 2), (BattleStartTests.Battle(restored).Side, BattleStartTests.Battle(restored).Turn));
    }

    [Fact]
    public void ALoadedBattleHandlesThePanicsItHoldsBeforeTheFirstCommandOfAPlayerTurnPastTheFirst()
    {
        var arena = Hosted();
        End(arena, arena.Soldier);
        End(arena, arena.Alien);
        // The save holds a panicking soldier at X-COM's turn 2: the load handles it (the berserk soldier stands, loses its time units and gains 15 morale).
        arena.Soldier.Status = BattleUnitStatus.Berserk;
        arena.Soldier.Morale = 20;
        arena.Soldier.TimeUnits = 40;
        var snapshot = arena.Campaign.Capture();
        var restored = CampaignState.Restore(snapshot, arena.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleStartTests.TerrainFiles(Terrain));
        var soldier = BattleStartTests.Battle(restored).Units.Single(static unit => unit.Faction == BattleFaction.Player);
        Assert.Equal((BattleUnitStatus.Standing, 0, 35), (soldier.Status, soldier.TimeUnits, soldier.Morale));
        // A battle still at its first turn is not touched: the first turn's own start is the client's.
        var first = Hosted();
        first.Soldier.Status = BattleUnitStatus.Berserk;
        var again = CampaignState.Restore(first.Campaign.Capture(), first.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleStartTests.TerrainFiles(Terrain));
        Assert.Equal(BattleUnitStatus.Berserk, BattleStartTests.Battle(again).Units.Single(static unit => unit.Faction == BattleFaction.Player).Status);
    }

    private static CampaignState Reload(Arena arena, ulong seed = 3) =>
        CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(seed), BattleStartTests.TerrainFiles(Terrain));

    [Fact]
    public void ALoadsPanicsRunAsACommandSoTheKneelOfAFlightLeavesNoCommandActor()
    {
        // The flight's first step makes a kneeling soldier stand through the selection, which sets the command's actor; the load's step ends it as a command does.
        // Reflection stays: the actor is read only by a reaction check (StartReaction) during the rest of the load's panics or the first EndTurn, and a stale one needs a
        // randomly fleeing soldier, an alien reaction and a second flight to show, so no other arrangement observes it directly.
        var field = typeof(BattleState).GetField("_commandActor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var fled = 0;
        for (var seed = 1UL; seed <= 12; seed++)
        {
            var arena = Hosted();
            arena.Battle.Turn = 2;
            arena.Soldier.Status = BattleUnitStatus.Panicking;
            arena.Soldier.Kneeled = true;
            var battle = BattleStartTests.Battle(Reload(arena, seed));
            var soldier = battle.Units.Single(static unit => unit.Faction == BattleFaction.Player);
            Assert.Null(field.GetValue(battle));
            if (soldier.RequiredPosition != At(10, 10)) fled++;
        }
        Assert.True(fled > 0);
    }

    [Fact]
    public void TwoPanickingUnitsOfASideAreHandledInUnitOrder()
    {
        var arena = Hosted();
        var second = new BattleUnit(41, BattleFaction.Player, BattleController.Human(0)) { Stats = arena.Soldier.Stats, ArmorId = arena.Soldier.ArmorId, ArmorSize = 1, UnitType = arena.Soldier.UnitType, Health = 100 };
        arena.Battle.AddUnit(second);
        arena.Battle.SetTile(second, At(10, 14));
        arena.Soldier.Status = BattleUnitStatus.Berserk;
        second.Status = BattleUnitStatus.Berserk;
        var draws = new ScriptedDraws(60, 60);
        arena.Battle.Random = draws;
        arena.Battle.Events.Drain();
        arena.Battle.HandlePanics(BattleFaction.Player);
        Assert.Equal<int[]>([arena.Soldier.Id, second.Id], arena.Battle.Events.Drain().OfType<UnitPanicked>().Select(static panic => panic.UnitId).ToArray());
        Assert.Equal(2, draws.Calls.Count);
        Assert.All(new[] { arena.Soldier, second }, static unit => Assert.Equal(BattleUnitStatus.Standing, unit.Status));
        Assert.Equal(second.Id, arena.Battle.SelectedUnitId);
    }

    [Fact]
    public void ABugHuntIsCheckedAtEveryNewXcomTurnAndStartsWhenTheMinimumTurnCame()
    {
        foreach (var (minimum, started) in new[] { (2, true), (3, false) })
        {
            // The aliens are all out of the game, but the destroy objective keeps the battle going: the bug hunt check finds nobody to hide from.
            var arena = Make();
            arena.Battle.ObjectiveType = 14;
            arena.Battle.ObjectiveCount = 1;
            arena.Battle.BughuntMinTurn = minimum;
            arena.Alien.Status = BattleUnitStatus.Dead;
            End(arena, arena.Soldier);
            Assert.Equal((BattleFaction.Player, 2, started), (arena.Battle.Side, arena.Battle.Turn, arena.Battle.BughuntMode));
        }
    }

    [Theory]
    [InlineData("spawnUnit: ALIEN")]
    [InlineData("zombieUnit: ALIEN")]
    public void EndTurnIsRefusedWhenAPrimedItemCouldMakeAnAiUnitAtTheTurnsEnd(string line)
    {
        var arena = Make(more: rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", $"- type: GRENADE\n    battleType: 4\n    weight: 1\n    {line}"));
        arena.Alien.Status = BattleUnitStatus.Dead;
        var grenade = arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { FuseTimer = 2 }, At(12, 12));
        var before = Frozen(arena);
        Assert.Equal("battle.ai-turn-unsupported", Refusal(End(arena, arena.Soldier)));
        Assert.Equal(before, Frozen(arena));
        // An item that is not primed goes off at no turn's end; one that spawns a unit could still be primed and thrown during the run, so it stays refused (a zombie unit is made by infection only).
        grenade.FuseTimer = -1;
        var unprimed = End(arena, arena.Soldier);
        if (line.StartsWith("spawnUnit", StringComparison.Ordinal)) Assert.Equal("battle.ai-turn-unsupported", Refusal(unprimed));
        else Assert.DoesNotContain(unprimed.Events, static @event => @event is CampaignActionBlocked);
    }

    /// <summary>The arena with the alien out, the alien rule's extra lines, the options' brutal AI as given, and a soldier whose death spawns an alien or a primed grenade that does.</summary>
    private static Arena Spawning(string unitRule, bool option, bool primed)
    {
        const string Alien = "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n";
        const string Grenade = "- type: GRENADE\n    battleType: 4\n    weight: 1";
        var arena = Make(more: rules =>
        {
            if (unitRule.Length != 0) rules = Replaced(rules, Alien, Alien + unitRule);
            return primed ? Replaced(rules, Grenade, Grenade + "\n    spawnUnit: ALIEN") : rules;
        });
        arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = option } };
        arena.Alien.Status = BattleUnitStatus.Dead;
        if (primed) arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { FuseTimer = 2 }, At(12, 12));
        else arena.Soldier.SpawnUnit = "ALIEN";
        return arena;
    }

    [Theory]
    [InlineData("", false, false, false)]
    [InlineData("    isBrutal: true\n", false, false, true)]
    [InlineData("", true, false, true)]
    [InlineData("    isNotBrutal: true\n", true, false, false)]
    [InlineData("", false, true, false)]
    [InlineData("    isBrutal: true\n", false, true, true)]
    [InlineData("", true, true, true)]
    public void ASpawnUnitOrAPrimedSpawningItemRefusesTheTurnOnlyWhenTheUnitItMakesCouldBeBrutal(string unitRule, bool option, bool primed, bool refused)
    {
        // The spawn unit's own rule decides (isNotBrutal lets it through whatever the option); a primed item names no unit, so any rule that says isBrutal or the option counts.
        var arena = Spawning(unitRule, option, primed);
        var before = Frozen(arena);
        var result = End(arena, arena.Soldier);
        if (refused)
        {
            Assert.Equal("battle.ai-turn-unsupported", Refusal(result));
            Assert.Equal(before, Frozen(arena));
        }
        else Assert.DoesNotContain(result.Events, static @event => @event is CampaignActionBlocked);
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData("    isBrutal: true\n", false, true)]
    [InlineData("", true, true)]
    [InlineData("    isNotBrutal: true\n", true, false)]
    public void AnItemThatIsNotPrimedYetButSpawnsAUnitRefusesTheTurnWhenThatUnitCouldBeBrutal(string unitRule, bool option, bool refused)
    {
        // A grenade an AI unit could prime and throw spawns its unit mid-run, which the up-front check of the units in play cannot see: the item stands for it.
        var arena = Spawning(unitRule, option, primed: true);
        foreach (var item in arena.Battle.Items.Where(static item => item.FuseTimer >= 0)) item.FuseTimer = -1;
        var before = Frozen(arena);
        var result = End(arena, arena.Soldier);
        if (refused)
        {
            Assert.Equal("battle.ai-turn-unsupported", Refusal(result));
            Assert.Equal(before, Frozen(arena));
        }
        else Assert.DoesNotContain(result.Events, static @event => @event is CampaignActionBlocked);
    }

    [Fact]
    public void EndTurnIsNotRefusedForAHostileUnitAHumanPlaysOnAMapWithADoor()
    {
        // The hostile side's reserve is ported (S16): a flight through a door needs no refusal.
        var arena = Hosted();
        arena.Put(20, 20, 0, BattleTilePart.WestWall, SwingDoor);
        Assert.DoesNotContain(End(arena, arena.Soldier).Events, static @event => @event is CampaignActionBlocked);
        var open = Hosted();
        Assert.DoesNotContain(End(open, open.Soldier).Events, static @event => @event is CampaignActionBlocked);
    }

    [Fact]
    public void EndTurnIsRefusedForARecoveryScriptOfAUnitThatStartsItsTurnAfterAnAiPlayedSide()
    {
        // The aliens' turn has nobody and starts no scripted unit, but the soldier's own turn starts after the empty hostile and neutral turns: the loop refuses there.
        var arena = Make(soldierExtra: "    recovery: {health: \"return bonus;\"}\n");
        arena.Alien.Status = BattleUnitStatus.Dead;
        var before = Frozen(arena);
        Assert.Equal("battle.turn-recovery-script-unsupported", Refusal(End(arena, arena.Soldier)));
        Assert.Equal(before, Frozen(arena));
    }

    [Fact]
    public void ARescueMissionWithVipsIsNotWonByKillingTheLastAlien()
    {
        var arena = Make();
        arena.Battle.VipSurvivalPercentage = 50;
        arena.Battle.VipEscapeType = 1;
        arena.Alien.Status = BattleUnitStatus.Dead;
        End(arena, arena.Soldier);
        Assert.Null(arena.Battle.PendingOutcome);
        // With no VIPs to bring out the same kill ends the battle.
        var plain = Make();
        plain.Alien.Status = BattleUnitStatus.Dead;
        End(plain, plain.Soldier);
        Assert.NotNull(plain.Battle.PendingOutcome);
    }

    [Fact]
    public void ABattleEndedAtANewXcomTurnThatIsAMultipleOfFiveAsksForNoAutosave()
    {
        var arena = Duel(grenade: "power: 10", more: static rules => rules.Replace("    armorTransformations: {ARMOR: SUIT}\n",
            "    armorTransformations: {ARMOR: SUIT}\n" + Enviro("chancePerTurn: 100, weaponOrAmmo: GRENADE"), StringComparison.Ordinal));
        arena.Battle.EnviroEffectsId = "ENV_SUIT";
        arena.Battle.EnvironmentalConditions = (true, false, false);
        arena.Alien.Controller = BattleController.Human(1);
        arena.Soldier.Health = 1;
        arena.Battle.Turn = 4;
        End(arena, arena.Soldier);
        var result = End(arena, arena.Alien);
        // The condition kills the last soldier at the start of X-COM's turn 5: the battle is over before the autosave the turn would ask for.
        Assert.Equal((BattleFaction.Player, 5), (arena.Battle.Side, arena.Battle.Turn));
        Assert.NotNull(arena.Battle.PendingOutcome);
        Assert.DoesNotContain(result.Events, static @event => @event is CampaignSaveRequested);
    }

    [Fact]
    public void TheAutosaveRequestCarriesTheTurn()
    {
        var arena = Hosted();
        arena.Battle.Turn = 4;
        End(arena, arena.Soldier);
        Assert.Equal(new CampaignSaveRequested(CampaignSaveKind.BattleTurnOne, 5), Single<CampaignSaveRequested>(End(arena, arena.Alien).Events));
    }

    [Fact]
    public void ABattleOnAHostileOrNeutralSidesTurnIsNotSavedBecauseTheReferenceSavesNoSide()
    {
        // SavedBattleGame::save writes no side and load starts every battle on X-COM's turn, so the save a human-played side's turn would make is refused
        // (a loaded battle on a hostile turn cannot exist, and the load path's side checks only ever see X-COM's turn).
        var arena = Hosted();
        Assert.Null(arena.Campaign.QuerySaveRefusal());
        End(arena, arena.Soldier);
        Assert.Equal(BattleFaction.Hostile, arena.Battle.Side);
        Assert.Equal(BattleFlowReasons.SaveOffTurnUnsupported.Text, arena.Campaign.QuerySaveRefusal());
        End(arena, arena.Alien);
        Assert.Equal(BattleFaction.Player, arena.Battle.Side);
        Assert.Null(arena.Campaign.QuerySaveRefusal());
    }

    [Fact]
    public void TheNeutralSidesNextTurnStateRunsWhenTheHostileSidesOwnEndFinishesTheBattle()
    {
        // The last alien dies in its own side's end-of-turn blast: the tally is complete when the turn passes to the (empty, AI-played) neutral side, so NextTurnState
        // runs for it and its close records the outcome. Without the blast the neutral side passes silently to X-COM.
        var arena = Duel(grenade: "damageType: 3\ndamageAlter: {RandomType: 3}\npower: 80\ncostPrime: {time: 10}");
        arena.Alien.Controller = BattleController.Human(1);
        arena.Alien.Health = 1;
        End(arena, arena.Soldier);
        var grenade = arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE"), arena.Alien.Position);
        grenade.SetFuseTimer(0, arena.Rules.BattleItem("GRENADE"));
        var result = End(arena, arena.Alien);
        Assert.Equal(BattleUnitStatus.Dead, arena.Alien.Status);
        Assert.Equal(new BattleOutcomePending(false, false, 1), Single<BattleOutcomePending>(result.Events));
        Assert.Equal((BattleFaction.Neutral, 1), (arena.Battle.Side, arena.Battle.Turn));
        Assert.DoesNotContain(result.Events, static @event => @event is CampaignSaveRequested);
    }

    [Fact]
    public void ALoadedBattleKeepsAPanicPendingWhenAScriptItCannotRunIsDeclared()
    {
        // The load's panics are gated like a command: an armor's combat hook is refused, so the soldier's flight (a shot or a step that would run the hook the
        // reference runs) waits, and every command is refused until the battle can run it.
        // The hook sits on an armor no unit wears at the start, so the battle starts; a second alien that wears it joins before the save.
        var arena = Hosted(more: static rules => Replaced(rules, "  - type: VEHICLE_ARMOR\n", "  - type: VEHICLE_ARMOR\n    scripts:\n      hitUnit: |\n        return;\n"));
        var civilian = new BattleUnit(BattleState.MaximumSoldierId + 41, BattleFaction.Hostile, BattleController.Ai) { Stats = arena.Alien.Stats, ArmorId = "VEHICLE_ARMOR", ArmorSize = 1, UnitType = arena.Alien.UnitType, Health = 100 };
        arena.Battle.AddUnit(civilian);
        arena.Battle.SetTile(civilian, At(20, 20));
        arena.Battle.Turn = 2;
        arena.Soldier.Status = BattleUnitStatus.Panicking;
        arena.Soldier.TimeUnits = 40;
        var restored = Reload(arena);
        var battle = BattleStartTests.Battle(restored);
        var soldier = battle.Units.Single(static unit => unit.Faction == BattleFaction.Player);
        Assert.True(battle.PanicsPending);
        Assert.Equal((BattleUnitStatus.Panicking, 40, At(10, 10)), (soldier.Status, soldier.TimeUnits, soldier.Position));
        Assert.Equal("battle.combat-script-unsupported", Refusal(restored.Execute(new EndTurn(soldier.Id))));
    }

    [Fact]
    public void TheExtendedBerserkWithAimedRuleIsReadAndDefaultsToZero()
    {
        Assert.Equal(0, Make().Rules.Campaign.ExtendedBerserkWithAimed);
        Assert.Equal(2, Make(global: "constants:\n  - extendedBerserkWithAimed: 2").Rules.Campaign.ExtendedBerserkWithAimed);
    }
}
