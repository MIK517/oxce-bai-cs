using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattlePanicTests;
using static Oxce.CompatibilityTests.BattleScenario;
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

    /// <summary>A decision that records who thinks and leaves the unit idle (the action stays <c>BA_NONE</c> at its own tile).</summary>
    private sealed class Idle : IBattleAiDecider
    {
        public List<int> Thinks { get; } = [];

        public void Think(BattleState battle, BattleAiAction action)
        {
            Thinks.Add(action.Actor.Id);
            action.Type = BattleActionType.None;
            action.Target = action.Actor.RequiredPosition;
        }
    }

    private static BattleUnit Stray(Arena arena, int id, BattleFaction faction, int x, int y)
    {
        var unit = new BattleUnit(id, faction, BattleController.Ai) { Stats = arena.Alien.Stats, ArmorId = arena.Alien.ArmorId, ArmorSize = 1, UnitType = arena.Alien.UnitType, Health = 100 };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, At(x, y));
        return unit;
    }

    private static void AssertPlayed(CampaignCommandResult result, Arena arena) =>
        Assert.DoesNotContain(result.Events, static @event => @event is CampaignActionBlocked);

    // ---- what the AI plays (S25 retires the interim refusals) ----

    [Fact]
    public void EndTurnPlaysAnAiPlayedSideWithALiveUnitAndXcomsNextTurnBegins()
    {
        var arena = Make();
        AssertPlayed(End(arena, arena.Soldier), arena);
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
    }

    [Fact]
    public void EndTurnPlaysTheTurnOfAnAiPlayedSideWhoseOnlyUnitIsUnconscious()
    {
        var arena = Make();
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        arena.Alien.StunLevel = 150;
        // (An unconscious alien is no live alien: the battle is over for the aliens at the turn's close, so the unit never wakes or acts; the stun gate of a woken unit is pinned in BattleAiTurnTests.)
        AssertPlayed(End(arena, arena.Soldier), arena);
    }

    [Fact]
    public void EndTurnPlaysTheTurnWhenADeathCouldTurnAUnitIntoOneOfAnAiPlayedSide()
    {
        var arena = Make();
        arena.Alien.Status = BattleUnitStatus.Dead;
        // A soldier whose death leaves a unit of the hostile side behind (its spawn unit is a rule of the mod) or one that is no rule of the mod.
        arena.Soldier.SpawnUnit = "ALIEN";
        AssertPlayed(End(arena, arena.Soldier), arena);
        var unknown = Make();
        unknown.Alien.Status = BattleUnitStatus.Dead;
        unknown.Soldier.SpawnUnit = "NO_SUCH_UNIT";
        AssertPlayed(End(unknown, unknown.Soldier), unknown);
    }

    [Fact]
    public void EndTurnPlaysANeutralAiUnitAfterTheHostileSidesTurn()
    {
        var arena = Hosted();
        var civilian = Stray(arena, 41, BattleFaction.Neutral, 20, 20);
        civilian.TimeUnits = 60;
        civilian.Energy = 60;
        // The brutal civilians' AI plays the unit.
        arena.Battle.Options = arena.Battle.Options with { Pathing = new BattlePathingOptions { BrutalCivilians = true } };
        Assert.True(arena.Battle.UsesBrutalAi(civilian));
        // The aliens' turn is a human's: X-COM ends its turn, then the aliens' end runs the neutral AI side.
        AssertPlayed(End(arena, arena.Soldier), arena);
        var idle = new Idle();
        arena.Battle.AiDecider = idle;
        AssertPlayed(End(arena, arena.Alien), arena);
        Assert.Equal([civilian.Id], idle.Thinks.Distinct());
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
    }

    [Fact]
    public void AnAiAlienXcomMindControlsIsNoAiUnitOfAHostileSideAHumanPlaysWhileXcomHoldsIt()
    {
        var arena = Hosted();
        var stray = Stray(arena, 900, BattleFaction.Hostile, 20, 20);
        // X-COM holds it by mind control (its faction and controller are the attacker's, the AI one waits in HomeController) and its own side gets it back only at X-COM's next turn start (a turn start prepares only the units whose faction is the side on turn), so nothing of it thinks here.
        stray.Faction = BattleFaction.Player;
        stray.HomeController = stray.Controller;
        stray.Controller = arena.Soldier.Controller;
        var idle = new Idle();
        arena.Battle.AiDecider = idle;
        AssertPlayed(End(arena, arena.Soldier), arena);
        Assert.Equal(BattleFaction.Hostile, arena.Battle.Side);
        // The human's alien is left to its player, and the unit X-COM still holds is not one of the side on turn: nothing thinks.
        Assert.Empty(idle.Thinks);
    }

    [Fact]
    public void ASpawnUnitOrAPrimedSpawningItemOnAHostileSideAHumanPlaysIsNoLongerRefused()
    {
        var arena = Hosted();
        // A soldier whose death leaves a hostile unit behind (the unit is X-COM's own, so only the spawn rule names the side).
        arena.Soldier.SpawnUnit = "ALIEN";
        AssertPlayed(End(arena, arena.Soldier), arena);
        var primed = Hosted(more: rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", "- type: GRENADE\n    battleType: 4\n    weight: 1\n    spawnUnit: ALIEN"));
        primed.Battle.AddItemOnTile(new BattleItem(primed.Battle.TakeItemId(), "GRENADE") { FuseTimer = 2 }, At(12, 12));
        AssertPlayed(End(primed, primed.Soldier), primed);
    }

    [Fact]
    public void TheAiUnitsOfAHostileSideAHumanPlaysThinkAfterItsPanicsAndTheHumansUnitsAndSelectionAreLeftAlone()
    {
        var arena = Hosted();
        var ai = Stray(arena, 901, BattleFaction.Hostile, 20, 20);
        ai.Stats = ai.Stats with { TimeUnits = 60, Stamina = 60 };
        var idle = new Idle();
        arena.Battle.AiDecider = idle;
        AssertPlayed(End(arena, arena.Soldier), arena);
        // The turn stops at the hostile side (its human commands next); only the AI unit thought, the turn did not end and the selection is the side's own again.
        Assert.Equal(BattleFaction.Hostile, arena.Battle.Side);
        Assert.NotEmpty(idle.Thinks);
        Assert.Equal([ai.Id], idle.Thinks.Distinct());
        Assert.Equal(arena.Alien.Id, arena.Battle.SelectedUnitId);
        // The human's alien can still be selected and ends the turn.
        AssertPlayed(End(arena, arena.Alien), arena);
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
    }

    /// <summary>A decision that takes a unit out of the battle when it first thinks (a blast of the side's own units, say) and leaves the thinker idle.</summary>
    private sealed class Fells(BattleUnit victim) : IBattleAiDecider
    {
        public void Think(BattleState battle, BattleAiAction action)
        {
            victim.Status = BattleUnitStatus.Dead;
            action.Type = BattleActionType.None;
            action.Target = action.Actor.RequiredPosition;
        }
    }

    private static BattleUnit Thinker(Arena arena, int id)
    {
        var unit = Stray(arena, id, BattleFaction.Hostile, 20, 20);
        unit.Stats = unit.Stats with { TimeUnits = 60, Stamina = 60 };
        return unit;
    }

    [Fact]
    public void AHostileSideWhoseSlotUnitsAreAllOutIsPlayedByTheAiWhetherTheyFellBeforeTheTurnOrDuringTheAiRun()
    {
        // The reference ends the turn of a side with no unit left to act (BattlescapeGame.cpp:259-264); with nobody to send the end turn command, the side is the AI's whole.
        var before = Hosted();
        before.Alien.Status = BattleUnitStatus.Dead;
        var ai = Thinker(before, 901);
        var idle = new Idle();
        before.Battle.AiDecider = idle;
        AssertPlayed(End(before, before.Soldier), before);
        Assert.Contains(ai.Id, idle.Thinks);
        Assert.Equal((BattleFaction.Player, 2), (before.Battle.Side, before.Battle.Turn));
        // The last unit its player has is taken out while the AI's units play: the turn ends there instead of waiting for a command nobody can give.
        var during = Hosted();
        Thinker(during, 901);
        during.Battle.AiDecider = new Fells(during.Alien);
        AssertPlayed(End(during, during.Soldier), during);
        Assert.Equal(BattleUnitStatus.Dead, during.Alien.Status);
        Assert.Equal((BattleFaction.Player, 2), (during.Battle.Side, during.Battle.Turn));
        // With the player's unit alive the same battle waits for it.
        var alive = Hosted();
        Thinker(alive, 901);
        alive.Battle.AiDecider = new Idle();
        AssertPlayed(End(alive, alive.Soldier), alive);
        Assert.Equal((BattleFaction.Hostile, 1), (alive.Battle.Side, alive.Battle.Turn));
    }

    [Fact]
    public void TheSelectionAfterTheHumanSidesAiRunIsALiveUnitAPlayerControls()
    {
        foreach (var dies in new[] { false, true })
        {
            // The alien the first test arena has is an AI unit here, first in the list, so the side change and the panics select it; a second alien is the player's.
            var arena = Hosted();
            arena.Alien.Controller = BattleController.Ai;
            arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60 };
            var human = Thinker(arena, 902);
            human.Controller = BattleController.Human(1);
            arena.Battle.AiDecider = dies ? new Fells(arena.Alien) : new Idle();
            AssertPlayed(End(arena, arena.Soldier), arena);
            Assert.Equal(BattleFaction.Hostile, arena.Battle.Side);
            Assert.Equal(dies, arena.Alien.IsOut);
            // Neither the AI unit nor a dead one is the selection: the player's unit is.
            Assert.Equal(human.Id, arena.Battle.SelectedUnitId);
        }
    }

    [Fact]
    public void EndTurnIsRefusedForAUnitThatIsNoneOfTheSideOnTurn()
    {
        var arena = Hosted();
        var before = Frozen(arena);
        Assert.Equal("battle.end-turn-unit-unknown", Refusal(End(arena, arena.Alien)));
        arena.Alien.Status = BattleUnitStatus.Dead;
        Assert.Equal("battle.end-turn-unit-unknown", Refusal(End(arena, arena.Alien)));
        Assert.Equal("battle.end-turn-unit-unknown", Refusal(arena.Campaign.Execute(new EndTurn(9999))));
        Assert.Equal(before, Frozen(arena));
    }

    /// <summary>The reference's button asks for no unit: the turn of a side whose last unit fell is ended all the same, and the battle with it.</summary>
    [Theory]
    [InlineData(BattleUnitStatus.Dead)]
    [InlineData(BattleUnitStatus.IgnoreMe)]
    public void TheTurnInWhichTheLastSoldierFellIsEndedByItsPlayerAndTheMissionIsLost(BattleUnitStatus status)
    {
        var arena = Make();
        Assert.False(arena.Battle.Options.AutoEnd);
        arena.Soldier.Status = status;
        var result = End(arena, arena.Soldier);
        AssertPlayed(result, arena);
        Assert.False(Single<BattleOutcomePending>(result.Events).Abort);
        Assert.NotNull(arena.Battle.PendingOutcome);
    }

    [Fact]
    public void ASecondPlayerEndsTheTurnInWhichItsLastAlienFellAndNobodyElseDoes()
    {
        var arena = Hosted();
        // (An alien of the AI's keeps the mission going.)
        Thinker(arena, 903);
        arena.Battle.AiDecider = new Idle();
        var session = new CampaignSession(arena.Campaign, arena.Campaign) { Controllers = new BattleUnitControllers(arena.Campaign.GetQuery<IBattleHostQueries>()!) };
        using var xcom = session.Attach(PlayerId.Local);
        using var aliens = session.Attach(new PlayerId(1));
        AssertPlayed(xcom.Execute(new EndTurn(arena.Soldier.Id)), arena);
        Assert.Equal(BattleFaction.Hostile, arena.Battle.Side);
        arena.Alien.Status = BattleUnitStatus.Dead;
        var before = Frozen(arena);
        // Neither the other player, with its own unit or this one's, nor anybody with the AI's.
        Assert.Equal("battle.end-turn-unit-unknown", Refusal(xcom.Execute(new EndTurn(arena.Soldier.Id))));
        Assert.Equal("session.unit-not-controlled", Refusal(xcom.Execute(new EndTurn(arena.Alien.Id))));
        Assert.StartsWith("session.", Refusal(aliens.Execute(new EndTurn(903))), StringComparison.Ordinal);
        // The mission is X-COM's to abort, on its own turn.
        Assert.Equal("battle.selection-unavailable", Refusal(aliens.Execute(new AbortMission(arena.Alien.Id))));
        Assert.Equal(before, Frozen(arena));
        AssertPlayed(aliens.Execute(new EndTurn(arena.Alien.Id)), arena);
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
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
        // The infobox names an alien by its unit type and has the unit's gender (a soldier's is its campaign name: its type is empty).
        Assert.Equal(new UnitPanicked(arena.Alien.Id, true, false) { UnitType = arena.Alien.UnitType, Gender = arena.Alien.Gender, Position = arena.Alien.RequiredPosition }, Single<UnitPanicked>(result.Events));
        Assert.NotEqual("", arena.Alien.UnitType);
        Assert.Equal((BattleUnitStatus.Standing, 0, 15, true), (arena.Alien.Status, arena.Alien.TimeUnits, arena.Alien.Morale, arena.Alien.HasPanickedLastTurn));
        Assert.Equal(arena.Alien.Id, arena.Battle.SelectedUnitId);
        // The soldier's panic comes at its own turn.
        arena.Soldier.Morale = 0;
        var back = End(arena, arena.Alien);
        Assert.Equal(new UnitPanicked(arena.Soldier.Id, true, false) { UnitType = arena.Soldier.SoldierId is null ? arena.Soldier.UnitType : "", Name = "Alex Example", Gender = arena.Soldier.Gender, Position = arena.Soldier.RequiredPosition }, Single<UnitPanicked>(back.Events));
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
            Assert.Equal("battle.outcome-pending", Refusal(arena.Campaign.Execute(command)));
        }
        Assert.Equal(BattleFlowReasons.OutcomePending.Text, arena.Campaign.QuerySaveRefusal());
        Assert.Equal(before, Frozen(arena));
    }

    [Fact]
    public void TheOverviewGivesTheDepthAndTheEnviroEffectsMapColour()
    {
        var arena = Duel(more: static rules => rules.Replace("    armorTransformations: {ARMOR: SUIT}\n",
            "    armorTransformations: {ARMOR: SUIT}\n    mapBackgroundColor: 33\n  - type: ENV_PLAIN\n", StringComparison.Ordinal));
        BattleOverview Overview() => arena.Battle.Overview(new BattleViewer(BattleFaction.Player));
        arena.Battle.EnviroEffectsId = "";
        Assert.Equal((0, 15), (Overview().Depth, Overview().MapBackgroundColor));
        arena.Battle.Depth = 2;
        arena.Battle.EnviroEffectsId = "ENV_SUIT";
        Assert.Equal((2, 33), (Overview().Depth, Overview().MapBackgroundColor));
        arena.Battle.EnviroEffectsId = "ENV_PLAIN";
        Assert.Equal(15, Overview().MapBackgroundColor);
    }

    [Fact]
    public void TheLastSoldierKilledByTheEnvironmentAtXcomsTurnEndsTheBattleOnlyAfterTheDeath()
    {
        var arena = Duel(grenade: "power: 10", more: static rules => rules.Replace("    armorTransformations: {ARMOR: SUIT}\n",
            "    armorTransformations: {ARMOR: SUIT}\n" + Enviro("chancePerTurn: 100, weaponOrAmmo: GRENADE, message: STR_GAS, color: 12"), StringComparison.Ordinal));
        arena.Battle.EnviroEffectsId = "ENV_SUIT";
        arena.Battle.EnvironmentalConditions = (true, false, false);
        arena.Alien.Controller = BattleController.Human(1);
        arena.Soldier.Health = 1;
        End(arena, arena.Soldier);
        Assert.Null(arena.Battle.PendingOutcome);
        var result = End(arena, arena.Alien);
        // The condition's hit kills the soldier, who is then no live soldier at the end check.
        var events = result.Events;
        // The next-turn screen's line (showMessage) is the condition's message and colour, raised when someone was hurt, X-COM's turn only.
        Assert.Equal(new EnvironmentalConditionApplied(BattleFaction.Player, "STR_GAS", 12), Single<EnvironmentalConditionApplied>(events));
        var died = events.ToList().FindIndex(static @event => @event is UnitDied);
        Assert.True(died >= 0);
        Assert.True(events.ToList().FindIndex(static @event => @event is BattleOutcomePending) > died);
        Assert.Equal(new BattleOutcome(false, false, 0), arena.Battle.PendingOutcome);
        Assert.Equal((BattleUnitStatus.Dead, BattleFaction.Player, 2), (arena.Soldier.Status, arena.Battle.Side, arena.Battle.Turn));
    }

    internal static string EnviroOf(string faction, string condition) => "    environmentalConditions:\n      " + faction + ": {" + condition + "}\n";

    /// <summary>The arena of the damage tests with the rules' conditions and the battle's draw of which factions have one; the alien is played by a second slot.</summary>
    internal static Arena WithEnviro(string conditions, (bool Friendly, bool Hostile, bool Neutral) drawn)
    {
        var arena = Duel(grenade: "power: 10", more: rules => rules.Replace("    armorTransformations: {ARMOR: SUIT}\n",
            "    armorTransformations: {ARMOR: SUIT}\n" + conditions, StringComparison.Ordinal));
        arena.Battle.EnviroEffectsId = "ENV_SUIT";
        arena.Battle.EnvironmentalConditions = drawn;
        arena.Alien.Controller = BattleController.Human(1);
        return arena;
    }

    [Fact]
    public void TheEnvironmentalLineIsRaisedOnlyWhenAConditionHurtSomeoneAndItsMarkerComesFirst()
    {
        // NextTurnState::showMessage is set only when applyEnvironmentalConditionToFaction hurt a unit: no chance, a turn before the first or after the last, or a failed roll show nothing.
        foreach (var (condition, roll) in new[]
        {
            ("chancePerTurn: 0, weaponOrAmmo: GRENADE, message: STR_GAS, color: 12", 0),
            ("chancePerTurn: 100, firstTurn: 5, weaponOrAmmo: GRENADE, message: STR_GAS, color: 12", 0),
            ("chancePerTurn: 100, lastTurn: 1, weaponOrAmmo: GRENADE, message: STR_GAS, color: 12", 0),
            ("chancePerTurn: 50, weaponOrAmmo: GRENADE, message: STR_GAS, color: 12", 99),
        })
        {
            var arena = WithEnviro(Enviro(condition), (true, false, false));
            var health = arena.Soldier.Health;
            End(arena, arena.Soldier);
            arena.Battle.Random = new ScriptedDraws([.. Enumerable.Repeat(roll, 400)]);
            var result = End(arena, arena.Alien);
            Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
            Assert.Empty(result.Events.OfType<EnvironmentalConditionApplied>());
            Assert.Equal(health, arena.Soldier.Health);
            Assert.Equal(new NextTurnScreenPushed(2, BattleFaction.Player), Single<NextTurnScreenPushed>(result.Events));
        }
        // The same condition at a chance of 100 hurts, raises its line, and the line follows the marker of the screen it belongs to.
        var hurt = WithEnviro(Enviro("chancePerTurn: 100, weaponOrAmmo: GRENADE, message: STR_GAS, color: 12"), (true, false, false));
        hurt.Soldier.Health = 100;
        End(hurt, hurt.Soldier);
        var events = End(hurt, hurt.Alien).Events.ToList();
        Assert.True(events.FindIndex(static raised => raised is NextTurnScreenPushed) < events.FindIndex(static raised => raised is EnvironmentalConditionApplied));
    }

    [Fact]
    public void TheHostileAndNeutralConditionsAreRaisedAtTheAliensStartEachWhenItHurtItsFaction()
    {
        var rules = EnviroOf("STR_HOSTILE", "chancePerTurn: 100, weaponOrAmmo: GRENADE, message: STR_GAS, color: 12").TrimEnd('\n') + "\n      STR_NEUTRAL: {chancePerTurn: 100, weaponOrAmmo: GRENADE, message: STR_SMOKE, color: 7}\n";
        var arena = WithEnviro(rules, (false, true, true));
        arena.Alien.Health = 100;
        var civilian = new BattleUnit(70, BattleFaction.Neutral, BattleController.Ai) { Stats = arena.Alien.Stats, ArmorId = arena.Alien.ArmorId, ArmorSize = 1, UnitType = arena.Alien.UnitType, Health = 100 };
        arena.Battle.AddUnit(civilian);
        arena.Battle.SetTile(civilian, At(20, 20));
        var result = End(arena, arena.Soldier);
        Assert.Equal<EnvironmentalConditionApplied>([new EnvironmentalConditionApplied(BattleFaction.Hostile, "STR_GAS", 12), new EnvironmentalConditionApplied(BattleFaction.Neutral, "STR_SMOKE", 7)],
            result.Events.OfType<EnvironmentalConditionApplied>());
        Assert.Equal(new NextTurnScreenPushed(1, BattleFaction.Hostile), Single<NextTurnScreenPushed>(result.Events));
        // X-COM's condition is not drawn here, and the aliens' start never applies it.
        Assert.Equal(2, result.Events.OfType<EnvironmentalConditionApplied>().Count());
    }

    [Fact]
    public void TheNextTurnScreenIsPushedAtEachSidesStartButNotWhenTheEndCheckFinishedTheBattleFirst()
    {
        // A turn limit passed at the end of the neutral side's turn: the end check finishes the battle before NextTurnState, so X-COM's turn 2 has no screen.
        var arena = Hosted();
        arena.Battle.TurnLimit = 1;
        var aliens = End(arena, arena.Soldier);
        Assert.Equal(new NextTurnScreenPushed(1, BattleFaction.Hostile), Single<NextTurnScreenPushed>(aliens.Events));
        var over = End(arena, arena.Alien);
        Assert.NotNull(arena.Battle.PendingOutcome);
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        Assert.Contains(over.Events, static raised => raised is BattleSideChanged);
        Assert.Contains(over.Events, static raised => raised is BattleOutcomePending);
        Assert.DoesNotContain(over.Events, static raised => raised is NextTurnScreenPushed);
    }

    [Fact]
    public void BugHuntModeIsReportedAtXcomsTurnStartOnlyWhenItIsOn()
    {
        foreach (var on in new[] { true, false })
        {
            var arena = Hosted();
            arena.Battle.BughuntMode = on;
            // Off: the check cannot turn it on either (the minimum turn is far away).
            arena.Battle.BughuntMinTurn = 99;
            End(arena, arena.Soldier);
            var result = End(arena, arena.Alien);
            Assert.Equal(on, result.Events.OfType<BugHuntModeActive>().Any());
            Assert.Equal(on, arena.Battle.BughuntMode);
        }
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
        // NextTurnState is never pushed for it.
        Assert.DoesNotContain(result.Events, static raised => raised is NextTurnScreenPushed);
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
        // A mod's fixed autosaveFrequency sets the multiple; at 0 (the reference divides by zero) no turn asks.
        foreach (var (frequency, turn, saves) in new[] { (3, 2, true), (3, 4, false), (0, 4, false) })
        {
            var arena = Hosted();
            arena.Battle.Options = arena.Battle.Options.WithFixedUserOptions(new Dictionary<string, string> { ["autosaveFrequency"] = $"{frequency}" });
            arena.Battle.Turn = turn;
            End(arena, arena.Soldier);
            var result = End(arena, arena.Alien);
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
        var restored = CampaignState.Restore(snapshot, arena.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleScenario.TerrainFiles(Terrain));
        Assert.Equivalent(BattleSaveUnitTests.SightFree(BattleSaveUnitTests.Loaded(snapshot.Battle!)), BattleSaveUnitTests.SightFree(restored.Capture().Battle!), strict: true);
        Assert.Equal((BattleFaction.Player, 2), (BattleScenario.Battle(restored).Side, BattleScenario.Battle(restored).Turn));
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
        var restored = CampaignState.Restore(snapshot, arena.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleScenario.TerrainFiles(Terrain));
        var soldier = BattleScenario.Battle(restored).Units.Single(static unit => unit.Faction == BattleFaction.Player);
        Assert.Equal((BattleUnitStatus.Standing, 0, 35), (soldier.Status, soldier.TimeUnits, soldier.Morale));
        // A battle still at its first turn is not touched: the first turn's own start is the client's.
        var first = Hosted();
        first.Soldier.Status = BattleUnitStatus.Berserk;
        var again = CampaignState.Restore(first.Campaign.Capture(), first.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleScenario.TerrainFiles(Terrain));
        Assert.Equal(BattleUnitStatus.Berserk, BattleScenario.Battle(again).Units.Single(static unit => unit.Faction == BattleFaction.Player).Status);
    }

    private static CampaignState Reload(Arena arena, ulong seed = 3) =>
        CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(seed), BattleScenario.TerrainFiles(Terrain));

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
            var battle = BattleScenario.Battle(Reload(arena, seed));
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
    public void EndTurnPlaysTheTurnWhenAPrimedItemCouldMakeAnAiUnitAtTheTurnsEnd(string line)
    {
        var arena = Make(more: rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", $"- type: GRENADE\n    battleType: 4\n    weight: 1\n    {line}"));
        arena.Alien.Status = BattleUnitStatus.Dead;
        arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { FuseTimer = 2 }, At(12, 12));
        AssertPlayed(End(arena, arena.Soldier), arena);
        // An item that is not primed goes off at no turn's end.
        var unprimed = Make(more: rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", $"- type: GRENADE\n    battleType: 4\n    weight: 1\n    {line}"));
        unprimed.Alien.Status = BattleUnitStatus.Dead;
        unprimed.Battle.AddItemOnTile(new BattleItem(unprimed.Battle.TakeItemId(), "GRENADE") { FuseTimer = -1 }, At(12, 12));
        AssertPlayed(End(unprimed, unprimed.Soldier), unprimed);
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
    [InlineData("    isBrutal: true\n", false, true)]
    public void ASpawnUnitOrAPrimedSpawningItemNeverRefusesTheTurnWhateverAiTheUnitItMakesUses(string unitRule, bool option, bool primed)
    {
        // The unit the spawn makes thinks with the classic or the brutal AI by its own rule and the option, in the turn that spawned it (the battle may end on the aliens' count first).
        var arena = Spawning(unitRule, option, primed);
        AssertPlayed(End(arena, arena.Soldier), arena);
    }

    [Theory]
    [InlineData("    isNotBrutal: true\n", true)]
    public void AnItemThatIsNotPrimedYetButSpawnsAUnitDoesNotRefuseTheTurn(string unitRule, bool option)
    {
        var arena = Spawning(unitRule, option, primed: true);
        foreach (var item in arena.Battle.Items.Where(static item => item.FuseTimer >= 0)) item.FuseTimer = -1;
        AssertPlayed(End(arena, arena.Soldier), arena);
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
    public void EndTurnRunsARecoveryScriptOfAUnitThatStartsItsTurnAfterAnAiPlayedSide()
    {
        // The aliens' turn is the AI's, and the soldier's own turn starts after it: its scripted mana recovery runs there.
        var arena = Make(soldierExtra: "    recovery: {mana: \"add bonus 7; return bonus;\"}\n");
        arena.Soldier.Stats = arena.Soldier.Stats with { Mana = 20 };
        arena.Soldier.Mana = 0;
        AssertPlayed(End(arena, arena.Soldier), arena);
        Assert.Equal((BattleFaction.Player, 2, 7), (arena.Battle.Side, arena.Battle.Turn, arena.Soldier.Mana));
    }

    [Fact]
    public void EndTurnGoesOnToXcomsNextTurnWhileItHoldsAMindControlledAlienWhichComesBackThen()
    {
        // X-COM holds the alien at the end of its turn, through its own slot: the aliens' turn is the AI's all the same, and passes with nobody to play it.
        var arena = Make(soldierExtra: "    recovery: {mana: \"add bonus 7; return bonus;\"}\n");
        arena.Soldier.Stats = arena.Soldier.Stats with { Mana = 20 };
        arena.Soldier.Mana = 0;
        // (Another alien fights on, so the battle does not end with every alien held.)
        var other = Stray(arena, 900, BattleFaction.Hostile, 25, 25);
        var idle = new Idle();
        arena.Battle.AiDecider = idle;
        Hold(arena, arena.Alien);
        Assert.False(arena.Battle.IsHumanSide(BattleFaction.Hostile));
        AssertPlayed(End(arena, arena.Soldier), arena);
        Assert.Equal([other.Id], idle.Thinks.Distinct());
        Assert.Equal((BattleFaction.Player, 2, 7), (arena.Battle.Side, arena.Battle.Turn, arena.Soldier.Mana));
        // It came back when X-COM's turn started (SavedBattleGame::endTurn prepares the units that are the side's, BattleUnit::prepareNewTurn gives this one back).
        Assert.Equal((BattleFaction.Hostile, BattleController.Ai, null), (arena.Alien.Faction, arena.Alien.Controller, arena.Alien.HomeController));
        AssertPlayed(End(arena, arena.Soldier), arena);
        Assert.Equal((BattleFaction.Player, 3), (arena.Battle.Side, arena.Battle.Turn));
    }

    /// <summary>X-COM's soldier holds the alien by mind control.</summary>
    private static void Hold(Arena arena, BattleUnit alien)
    {
        alien.HomeController = alien.Controller;
        alien.Faction = BattleFaction.Player;
        alien.Controller = arena.Soldier.Controller;
    }

    [Fact]
    public void ASecondPlayerWhoseOnlyAlienIsHeldMissesTheTurnAndHasItBackForTheNext()
    {
        var arena = Hosted();
        var stray = Stray(arena, 900, BattleFaction.Hostile, 25, 25);
        var idle = new Idle();
        arena.Battle.AiDecider = idle;
        Hold(arena, arena.Alien);
        // Nobody of the player's is on the side now, so nobody could end its turn: the AI plays it, with the aliens no slot took.
        AssertPlayed(End(arena, arena.Soldier), arena);
        Assert.Equal([stray.Id], idle.Thinks.Distinct());
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        Assert.Equal((BattleFaction.Hostile, BattleController.Human(1)), (arena.Alien.Faction, arena.Alien.Controller));
        // With its alien back the aliens' next turn is the player's again.
        AssertPlayed(End(arena, arena.Soldier), arena);
        Assert.Equal((BattleFaction.Hostile, 2), (arena.Battle.Side, arena.Battle.Turn));
        AssertPlayed(End(arena, arena.Alien), arena);
        Assert.Equal((BattleFaction.Player, 3), (arena.Battle.Side, arena.Battle.Turn));
    }

    [Fact]
    public void AHeldUnitDoesNotCountForTheSavedSelectionOfTheSideItCameFrom()
    {
        // The aliens' player has another alien; X-COM's slot, the lower one, holds the first.
        var arena = Hosted();
        var other = Stray(arena, 900, BattleFaction.Hostile, 25, 25);
        other.Controller = BattleController.Human(1);
        Hold(arena, arena.Alien);
        AssertPlayed(End(arena, arena.Soldier), arena);
        Assert.Equal(BattleFaction.Hostile, arena.Battle.Side);
        Assert.Equal(1, arena.Campaign.GetQuery<IBattleViewQuery>()!.QuerySelection(new BattleViewer(BattleFaction.Hostile))!.WritingSlot);
    }

    [Fact]
    public void ASoldierHeldByTheAliensPlayerDoesNotTakeTheSavedSelectionAndTheReservesFromXcomsPlayer()
    {
        // On X-COM's turn: the aliens' player has the lower slot and holds a soldier, and X-COM's own player still writes the selection and the reserves.
        var held = Hosted();
        held.Soldier.Controller = BattleController.Human(1);
        held.Alien.Controller = BattleController.Human(0);
        var soldier = Stray(held, 901, BattleFaction.Player, 20, 20);
        soldier.HomeController = BattleController.Human(1);
        soldier.Faction = BattleFaction.Hostile;
        soldier.Controller = held.Alien.Controller;
        held.Battle.SelectedUnitId = null;
        AssertPlayed(held.Campaign.Execute(new SelectUnit(held.Soldier.Id)), held);
        Assert.Equal(held.Soldier.Id, held.Battle.SelectedUnitId);
        AssertPlayed(held.Campaign.Execute(new SetTimeUnitReserve(held.Soldier.Id, BattleReserveKind.SnapShot)), held);
        Assert.Equal(BattleReserveKind.SnapShot, held.Battle.ReserveKind);
        AssertPlayed(held.Campaign.Execute(new ToggleKneelReserve(held.Soldier.Id)), held);
        Assert.True(held.Battle.KneelReserved);
    }

    [Fact]
    public void TheOptionsAModFixesReachTheBattleOverTheDefaults()
    {
        // Mod::loadAll loads fixedUserOptions into every option, over the player's choice: the battle's rules read them through its options.
        var plain = Make();
        Assert.Equal(new BattleOptions(), plain.Battle.Options);
        var arena = Make(global: "fixedUserOptions:\n  strafe: true\n  allowPsionicCapture: true\n  sneakyAI: true\n  aiCheatMode: 2\n  avoidMines: false\n  brutalCivilians: 1\n  aiPeformance: true\n  unrelated: 7");
        var options = arena.Battle.Options;
        Assert.True(options.Strafe);
        Assert.True(options.AllowPsionicCapture);
        Assert.Equal(2, options.AiCheatMode);
        Assert.False(options.AvoidMines);
        Assert.True(options.Pathing.SneakyAi);
        Assert.True(options.Pathing.BrutalCivilians);
        Assert.True(options.Pathing.AiPerformanceOptimization);
        // What a mod does not fix keeps its default.
        Assert.True(options.IgnoreDelay);
        Assert.True(options.Pathing.BrutalAi);
        Assert.False(options.Pathing.StrictBlockedChecking);
        // OptionInfo::load's reading, the campaign's: a bool is a case-sensitive "true" prefix and anything else reads false, an int its leading digits and 0 without any.
        var read = BattleOptions.Default.WithFixedUserOptions(new Dictionary<string, string>
        {
            ["ignoreDelay"] = "1",
            ["avoidMines"] = "True",
            ["allowPreprime"] = "yes",
            ["strafe"] = "true and more",
            ["aiCheatMode"] = "12abc",
            ["oxceReactionFireThreshold"] = "often",
            ["brutalAI"] = "true",
            ["brutalCivilians"] = "2",
        });
        Assert.Equal((false, false, false, true, 12, 0), (read.IgnoreDelay, read.AvoidMines, read.AllowPreprime, read.Strafe, read.AiCheatMode, read.ReactionFireThreshold));
        Assert.Equal((false, true, true), (read.Pathing.BrutalAi, read.Pathing.BrutalCivilians, read.Pathing.HostileLeeroyJenkins));
        Assert.Equal((false, false, true), (BattleOptions.AutoCombatFixed(new Dictionary<string, string> { ["autoCombat"] = "1" }),
            BattleOptions.AutoCombatFixed(new Dictionary<string, string> { ["autoCombat"] = "True" }), BattleOptions.AutoCombatFixed(new Dictionary<string, string> { ["autoCombat"] = "true" })));
    }

    [Fact]
    public void TheBattleOptionsAModFixesThatTheAiAndTheRulesReadAreCarriedAndAWoundableAlienFollowsAlienBleeding()
    {
        var carried = BattleOptions.Default.WithFixedUserOptions(new Dictionary<string, string>
        { ["battleUFOExtenderAccuracy"] = "true", ["battleExplosionHeight"] = "3", ["alienBleeding"] = "true" });
        Assert.Equal((true, 3, true), (carried.ExtenderAccuracy, carried.ExplosionHeight, carried.AlienBleeding));
        Assert.Equal((false, 0, false), (BattleOptions.Default.ExtenderAccuracy, BattleOptions.Default.ExplosionHeight, BattleOptions.Default.AlienBleeding));
        // The options the rules read as constants before the second branch audit, each at its default and as a mod fixes it (ints as OptionInfo::load reads them).
        var fixedOnes = BattleOptions.Default.WithFixedUserOptions(new Dictionary<string, string>
        {
            ["diagTerrainMelee"] = "true",
            ["shootingSpreadMode"] = "2",
            ["useChanceToHit"] = "false",
            ["battleAltGrenades"] = "true",
            ["battleTerrainSquishyness"] = "3x",
            ["updateTurnsSinceSeenByClue"] = "false",
            ["autosaveFrequency"] = "7",
            ["forceFire"] = "false",
        });
        var d = BattleOptions.Default;
        Assert.Equal((false, 1, true, false, 1, true, 5, true),
            (d.DiagTerrainMelee, d.ShootingSpreadMode, d.UseChanceToHit, d.AltGrenades, d.TerrainSquishyness, d.UpdateTurnsSinceSeenByClue, d.AutosaveFrequency, d.ForceFire));
        Assert.Equal((true, 2, false, true, 3, false, 7, false), (fixedOnes.DiagTerrainMelee, fixedOnes.ShootingSpreadMode, fixedOnes.UseChanceToHit, fixedOnes.AltGrenades,
            fixedOnes.TerrainSquishyness, fixedOnes.UpdateTurnsSinceSeenByClue, fixedOnes.AutosaveFrequency, fixedOnes.ForceFire));
        // The battle's map reads its data's armor and high explosive block under the squishyness the options carry.
        var squashed = Make();
        squashed.Battle.Options = fixedOnes;
        Assert.Equal(3, squashed.Battle.Map.TerrainSquishyness);
        // BattleUnit::isWoundable: an alien that was not X-COM's bleeds only under alienBleeding (the armor's own bleedImmune says otherwise); a soldier always does.
        var arena = Make();
        var armor = arena.Battle.ArmorOf(arena.Alien);
        Assert.Null(armor.BleedImmune);
        Assert.False(BattleState.IsWoundable(armor, arena.Alien));
        Assert.True(BattleState.IsWoundable(armor, arena.Alien, alienBleeding: true));
        arena.Alien.OriginalFaction = BattleFaction.Player;
        Assert.False(BattleState.IsWoundable(armor, arena.Alien, alienBleeding: true));
        Assert.True(BattleState.IsWoundable(arena.Battle.ArmorOf(arena.Soldier), arena.Soldier));
    }

    [Fact]
    public void AModThatFixesABattleOptionOnThatTheRulesModelOnlyOffRefusesTheBriefingAndTheTurnEnd()
    {
        foreach (var option in new[] { "battleInstantGrenade", "weaponSelfDestruction", "instantPrime" })
        {
            var (campaign, _) = BattleScenario.Requested(BattleScenario.Rules + $"\nfixedUserOptions:\n  {option}: true\n", "UFO_SUITED");
            BattleScenario.Started(campaign);
            Assert.IsType<BriefingOpened>(Assert.Single(campaign.Execute(new BeginBriefing("T", "C")).Events));
            var blocked = Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new ConfirmBriefing()).Events));
            Assert.Equal(BattleFlowReasons.FixedOptionUnsupported.Text, blocked.Reason);
            AssertTurnEndRefused(campaign, BattleFlowReasons.FixedOptionUnsupported);
        }
        // A value is compared with the one the rules model as OptionInfo::load reads it: "1" and "True" read false for a bool.
        foreach (var (text, refused) in new[] { ("true", "instantPrime"), ("false", null), ("1", null), ("True", null) })
            Assert.Equal(refused, BattleOptions.UnportedFixed(new Dictionary<string, string> { ["instantPrime"] = text }));
        // battleAutoEnd is read (S19j), not refused.
        Assert.Null(BattleOptions.UnportedFixed(new Dictionary<string, string> { ["battleAutoEnd"] = "true" }));
        Assert.True(BattleOptions.Default.WithFixedUserOptions(new Dictionary<string, string> { ["battleAutoEnd"] = "true" }).AutoEnd);
        Assert.False(BattleOptions.Default.WithFixedUserOptions(new Dictionary<string, string> { ["battleAutoEnd"] = "True" }).AutoEnd);
        // Fixed off (what the rules model) the battle plays.
        var off = Make(global: "fixedUserOptions:\n  battleRealisticAccuracy: false\n  battleInstantGrenade: false");
        AssertPlayed(End(off, off.Soldier), off);
    }

    [Fact]
    public void AModThatFixesAutoCombatOnRefusesTheBattleAtTheBriefingAndAnyTurnEnd()
    {
        // The player's AI-controlled units are not ported (Phase 8): the first turn is refused before anything changes, as the turn end is.
        const string Fixed = "\nfixedUserOptions:\n  autoCombat: true\n";
        var (campaign, _) = BattleScenario.Requested(BattleScenario.Rules + Fixed, "UFO_SUITED");
        BattleScenario.Started(campaign);
        Assert.IsType<BriefingOpened>(Assert.Single(campaign.Execute(new BeginBriefing("T", "C")).Events));
        var blocked = Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new ConfirmBriefing()).Events));
        Assert.Equal(BattleFlowReasons.AutoCombatUnsupported.Text, blocked.Reason);
        AssertTurnEndRefused(campaign, BattleFlowReasons.AutoCombatUnsupported);
        // Off, the same battle plays its turns.
        var off = Make(global: "fixedUserOptions:\n  autoCombat: false");
        AssertPlayed(End(off, off.Soldier), off);
    }

    /// <summary>
    /// The briefing-refused battle of <paramref name="campaign"/> put in play on X-COM's first turn (as a save the mod's options changed under): the command gate refuses
    /// <see cref="EndTurn"/>, and so does the end turn's own check behind it (<c>TurnEndRefusal</c>), with nothing changed.
    /// </summary>
    private static void AssertTurnEndRefused(CampaignState campaign, CampaignReason reason)
    {
        var battle = BattleScenario.Battle(campaign);
        battle.Phase = BattlePhase.InProgress;
        battle.Turn = 1;
        var soldier = battle.Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut);
        var frozen = (battle.Revision, battle.Side, battle.Turn);
        Assert.Equal(reason.Text, Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new EndTurn(soldier.Id)).Events)).Reason);
        Assert.Equal(reason, battle.EndTurnRefusal(soldier.Id, campaign.Content, BattleRestoreCampaign.From(campaign)));
        Assert.Equal(frozen, (battle.Revision, battle.Side, battle.Turn));
    }

    [Theory]
    [InlineData("autoCombat", "battle.auto-combat-unsupported")]
    [InlineData("instantPrime", "battle.fixed-option-unsupported")]
    public void ALoadedBattleUnderAModThatFixesAnUnplayedOptionTakesNoCommand(string option, string code)
    {
        // (a battle the briefing refuses cannot be opened: the save is one a mod's options were changed under, as the visibility script's test makes it)
        var (campaign, _) = BattleScenario.Requested(BattleScenario.Rules + $"\nfixedUserOptions:\n  {option}: true\n", "UFO_SUITED");
        BattleScenario.Started(campaign);
        var held = BattleScenario.Battle(campaign);
        held.Phase = BattlePhase.InProgress;
        held.Turn = 1;
        var restored = CampaignState.Restore(campaign.Capture(), campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleScenario.TerrainFiles(Terrain));
        foreach (var each in new[] { campaign, restored })
            foreach (var command in new IBattleCommand[] { new SelectNextUnit(held.Units[0].Id, false, false), new EndTurn(held.Units[0].Id) })
            {
                var blocked = Assert.IsType<CampaignActionBlocked>(Assert.Single(each.Execute(command).Events));
                Assert.Equal(code, blocked.Code);
            }
    }

    [Fact]
    public void EndTurnPlaysTheScriptedArmorsOfUnitsTheRunCanCreate()
    {
        // The only alien is ignored, so nothing in the battle starts a scripted turn, but a unit of the soldier's spawn is an alien in the scripted armor: it would be made during the run
        // and start its turns as any other.
        var arena = Make(more: static rules => Replaced(Replaced(rules, "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n", "  - type: ALIEN\n    armor: VEHICLE_ARMOR\n"),
            "  - type: VEHICLE_ARMOR\n    size: 2\n", "  - type: VEHICLE_ARMOR\n    size: 2\n    recovery: {time: \"return bonus;\"}\n"));
        arena.Alien.Status = BattleUnitStatus.IgnoreMe;
        AssertPlayed(End(arena, arena.Soldier), arena);
        arena = Make(more: static rules => Replaced(Replaced(rules, "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n", "  - type: ALIEN\n    armor: VEHICLE_ARMOR\n"),
            "  - type: VEHICLE_ARMOR\n    size: 2\n", "  - type: VEHICLE_ARMOR\n    size: 2\n    recovery: {time: \"return bonus;\"}\n"));
        arena.Alien.Status = BattleUnitStatus.IgnoreMe;
        arena.Soldier.SpawnUnit = "ALIEN";
        AssertPlayed(End(arena, arena.Soldier), arena);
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
    public void TheForcedWinDefusesAPrimedItemSoItsBlastDoesNotRunAtTheEndOfTheTurn()
    {
        // The forced win (the oracle's and the acceptance battles') defuses primed items first: a grenade that goes off at the turn's end would destroy the items around it by a draw.
        var arena = Duel(grenade: "damageType: 3\ndamageAlter: {RandomType: 3}\npower: 80\ncostPrime: {time: 10}");
        var grenade = arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE"), arena.Soldier.Position);
        grenade.SetFuseTimer(0, arena.Rules.BattleItem("GRENADE"));
        var health = arena.Soldier.Health;
        BattleAcceptanceFinish.ForceWin(arena.Campaign, arena.Battle);
        Assert.Equal(BattleUnitStatus.Dead, arena.Alien.Status);
        Assert.Equal(-1, grenade.FuseTimer);
        Assert.Contains(grenade, arena.Battle.Items);
        Assert.Equal(health, arena.Soldier.Health);
        Assert.NotNull(arena.Battle.PendingOutcome);
    }

    [Fact]
    public void ALoadedBattleKeepsAPanicPendingWhileAGateRefusesItsCommands()
    {
        // The load's panics are gated like a command: a mod that fixes the autoCombat option under the save is refused, so the soldier's flight waits, and every command is
        // refused until the battle can play it.
        // (a battle the briefing refuses cannot be opened: the save is one a mod's options were changed under, as the test of the unplayed options makes it)
        var (campaign, _) = BattleScenario.Requested(BattleScenario.Rules + "\nfixedUserOptions:\n  autoCombat: true\n", "UFO_SUITED");
        BattleScenario.Started(campaign);
        var held = BattleScenario.Battle(campaign);
        held.Phase = BattlePhase.InProgress;
        held.Turn = 2;
        var panicking = held.Units.First(static unit => unit.Faction == BattleFaction.Player);
        panicking.Status = BattleUnitStatus.Panicking;
        panicking.TimeUnits = 40;
        var restored = CampaignState.Restore(campaign.Capture(), campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleScenario.TerrainFiles(Terrain));
        var battle = BattleScenario.Battle(restored);
        var soldier = battle.Units.Single(unit => unit.Id == panicking.Id);
        Assert.True(battle.PanicsPending);
        Assert.Equal((BattleUnitStatus.Panicking, 40), (soldier.Status, soldier.TimeUnits));
        Assert.Equal("battle.auto-combat-unsupported", Refusal(restored.Execute(new EndTurn(soldier.Id))));
    }

    [Fact]
    public void TheExtendedBerserkWithAimedRuleIsReadAndDefaultsToZero()
    {
        Assert.Equal(0, Make().Rules.Campaign.ExtendedBerserkWithAimed);
        Assert.Equal(2, Make(global: "constants:\n  - extendedBerserkWithAimed: 2").Rules.Campaign.ExtendedBerserkWithAimed);
    }
}
