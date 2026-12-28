using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S19j: the user option <c>battleAutoEnd</c> (<c>BattlescapeGame::autoEndBattle</c> and <c>requestEndTurn</c> behind it), on the flat arena of the shooting tests (one
/// soldier, one alien five tiles east). The oracle's <c>autowin</c> and <c>autoloss</c> outcomes (<see cref="BattleDebriefOracleTests"/>) compare the whole debriefing on the private corpus.
/// </summary>
public sealed class BattleAutoEndTests
{
    private const string GrenadeText = "- type: GRENADE\n    battleType: 4\n    weight: 1";

    private static (Arena Arena, BattleItem Gun) Armed(bool autoEnd = true, int alienHealth = 5, string global = "", Func<string, string>? more = null)
    {
        var (arena, gun, _) = BattleShootingTests.Load(global: global, more: more);
        arena.Battle.Options = arena.Battle.Options with { AutoEnd = autoEnd };
        arena.Alien.Health = alienHealth;
        return (arena, gun);
    }

    private static CampaignCommandResult Shoot(Arena arena, BattleItem gun, BattleAimKind kind) =>
        arena.Campaign.Execute(new Attack(arena.Soldier.Id, gun.Id, kind, Target: new BattlePosition(15, 10, 0)));

    [Fact]
    public void TheShotThatDownsTheLastAlienEndsTheMissionAtOnceAndStopsTheBurst()
    {
        var (arena, gun) = Armed();
        var result = Shoot(arena, gun, BattleAimKind.AutoShot);
        Assert.DoesNotContain(result.Events, static raised => raised is CampaignActionBlocked);
        Assert.Equal(BattleUnitStatus.Dead, arena.Alien.Status);
        // ProjectileFlyBState::cancel: one round fired, not the three of the burst; the turn ended by itself and the end check recorded the win.
        Assert.Single(result.Events.OfType<UnitFired>());
        Assert.Equal(new BattleOutcomePending(false, false, 1), Assert.Single(result.Events.OfType<BattleOutcomePending>()));
        Assert.NotNull(arena.Battle.PendingOutcome);
        Assert.Null(arena.Battle.SelectedUnitId);
        Assert.False(arena.Battle.EndTurnRequested);
    }

    [Fact]
    public void WithTheOptionOffTheSameShotLeavesTheTurnAndTheBurstAlone()
    {
        var (arena, gun) = Armed(autoEnd: false);
        var result = Shoot(arena, gun, BattleAimKind.AutoShot);
        Assert.Equal(3, result.Events.OfType<UnitFired>().Count());
        Assert.Equal((BattleFaction.Player, 1), (arena.Battle.Side, arena.Battle.Turn));
        Assert.Null(arena.Battle.PendingOutcome);
        Assert.False(arena.Battle.EndTurnRequested);
    }

    [Fact]
    public void ALiveAlienLeftOrAMissionThatWantsItsVipsOutAliveDoesNotEnd()
    {
        var (arena, _) = Armed();
        arena.Battle.AutoEndBattle();
        Assert.False(arena.Battle.EndTurnRequested);
        Assert.False(arena.Battle.AllEnemiesNeutralized);
        // No live alien, but the VIPs must escape: autoEndBattle returns before it counts, also at the death's last frame.
        (arena.Battle.VipSurvivalPercentage, arena.Battle.VipEscapeType) = (50, 1);
        arena.Alien.Health = 0;
        arena.Battle.CheckForCasualties(null, default);
        Assert.Equal(BattleUnitStatus.Dead, arena.Alien.Status);
        arena.Battle.AutoEndBattle();
        Assert.False(arena.Battle.EndTurnRequested);
        Assert.False(arena.Battle.AllEnemiesNeutralized);
        (arena.Battle.VipSurvivalPercentage, arena.Battle.VipEscapeType) = (0, 0);
        arena.Battle.AutoEndBattle();
        Assert.True(arena.Battle.EndTurnRequested);
        Assert.True(arena.Battle.AllEnemiesNeutralized);
    }

    [Fact]
    public void TheLastSoldierGoingOutEndsTheMissionWithoutAskingAndLeavesTheAliensCounted()
    {
        var (arena, _) = Armed(alienHealth: 100);
        arena.Soldier.Health = 0;
        arena.Soldier.KilledBy = (int)BattleFaction.Hostile;
        arena.Battle.Events.Clear();
        arena.Battle.CheckForCasualties(null, default);
        Assert.True(arena.Battle.EndTurnRequested);
        Assert.False(arena.Battle.AllEnemiesNeutralized);
        Assert.Empty(arena.Battle.Events.All.OfType<EndMissionConfirmationAsked>());
        Assert.Equal(BattleUnitStatus.Dead, arena.Soldier.Status);
        Assert.Null(arena.Battle.PendingOutcome);
    }

    [Fact]
    public void AFatalWoundsWindowIsRaisedOnceAndTheEndTurnCommandIsItsOkButton()
    {
        var (arena, gun) = Armed();
        arena.Soldier.FatalWounds[0] = 2;
        var result = Shoot(arena, gun, BattleAimKind.SnapShot);
        Assert.Equal(new EndMissionConfirmationAsked(1), Assert.Single(result.Events.OfType<EndMissionConfirmationAsked>()));
        // The turn goes on (the player may heal them): no end of the turn ran, the all-down decision stands.
        Assert.Null(arena.Battle.PendingOutcome);
        Assert.Equal(BattleFaction.Player, arena.Battle.Side);
        Assert.True(arena.Battle.AllEnemiesNeutralized);
        Assert.True(arena.Battle.EndConfirmationHandled);
        // A second request does not ask again.
        arena.Battle.Events.Clear();
        arena.Battle.AutoEndBattle();
        Assert.Empty(arena.Battle.Events.All.OfType<EndMissionConfirmationAsked>());
        Assert.False(arena.Battle.EndTurnRequested);
        // The OK button: the end of the turn finds the battle over though no alien is counted (NextTurnState::close).
        Assert.DoesNotContain(arena.Campaign.Execute(new EndTurn(arena.Soldier.Id)).Events, static raised => raised is CampaignActionBlocked);
        Assert.Equal(new BattleOutcome(false, false, 1), arena.Battle.PendingOutcome);
        Assert.False(arena.Battle.AllEnemiesNeutralized);
    }

    [Fact]
    public void ARevivedAlienJoinsXcomWhenTheEndOfTheTurnClosesAnAllDownMission()
    {
        // The decision to end was made: an alien up again before the close is taken over (the debriefing then recovers it).
        var (arena, _) = Armed();
        arena.Battle.AutoEndBattle();
        Assert.False(arena.Battle.AllEnemiesNeutralized);
        arena.Alien.Health = 0;
        arena.Battle.CheckForCasualties(null, default);
        Assert.True(arena.Battle.AllEnemiesNeutralized);
        arena.Alien.Status = BattleUnitStatus.Standing;
        arena.Alien.Health = 5;
        Assert.DoesNotContain(arena.Campaign.Execute(new EndTurn(arena.Soldier.Id)).Events, static raised => raised is CampaignActionBlocked);
        Assert.Equal(new BattleOutcome(false, false, 1), arena.Battle.PendingOutcome);
        Assert.Equal(BattleFaction.Player, arena.Alien.Faction);
        Assert.Equal(BattleFaction.Hostile, arena.Alien.OriginalFaction);
    }

    [Fact]
    public void TheLastObjectiveOfADestroyMissionEndsItAndAnyOtherObjectiveDoesNot()
    {
        var (arena, _) = Armed(alienHealth: 100);
        arena.Battle.ObjectiveType = 14;
        arena.Battle.ObjectiveCount = 2;
        arena.Battle.AddDestroyedObjective();
        Assert.False(arena.Battle.EndTurnRequested);
        arena.Battle.AddDestroyedObjective();
        Assert.True(arena.Battle.EndTurnRequested);
        // The destroy mission is over by its objectives, whatever the aliens: nobody is asked and no alien is dismissed.
        Assert.False(arena.Battle.AllEnemiesNeutralized);
        var other = Armed(alienHealth: 100);
        other.Arena.Battle.ObjectiveType = 5;
        other.Arena.Battle.ObjectiveCount = 1;
        other.Arena.Battle.AddDestroyedObjective();
        Assert.False(other.Arena.Battle.EndTurnRequested);
    }

    [Fact]
    public void AMindControlEndsTheMissionOnlyUnderPsionicCapture()
    {
        // With no alien left to count the mind control is what ends it; without capture the controlled alien still counts as live, so only a mission that is over by other means shows the gate:
        // a destroy mission whose objectives are all down asks for the end of the turn at the mind control under capture, and at nothing else.
        foreach (var (capture, destroy) in new[] { (true, false), (true, true), (false, true) })
        {
            var (arena, amp) = BattlePsiTests.Psi();
            arena.Battle.Options = arena.Battle.Options with { AutoEnd = true, AllowPsionicCapture = capture };
            if (destroy)
            {
                (arena.Battle.ObjectiveType, arena.Battle.ObjectiveCount, arena.Battle.ObjectivesDestroyed) = (14, 1, 1);
            }
            Assert.Null(BattlePsiTests.Act(arena, amp, BattleAimKind.MindControl));
            Assert.Equal(BattleFaction.Player, arena.Alien.Faction);
            Assert.Equal((capture, capture && !destroy), (arena.Battle.EndTurnRequested, arena.Battle.AllEnemiesNeutralized));
        }
    }

    [Fact]
    public void ABattleWhoseEndOfTheTurnWouldBeRefusedRefusesTheCommandBeforeItChangesAnything()
    {
        var (arena, gun) = Armed();
        arena.Battle.Field.VoxelData = new BattleVoxelData(new ushort[16]);
        var revision = arena.Battle.Revision;
        var result = Shoot(arena, gun, BattleAimKind.SnapShot);
        Assert.Equal(BattleFlowReasons.LineOfFireDataInvalid.Code, Assert.IsType<CampaignActionBlocked>(Assert.Single(result.Events)).Code);
        Assert.Equal(revision, arena.Battle.Revision);
        Assert.Equal(BattleUnitStatus.Standing, arena.Alien.Status);
    }

    /// <summary>What takes no unit out is not refused then: the unload and the priming neither, as the moves of the inventory.</summary>
    [Fact]
    public void ABattleWhoseEndOfTheTurnWouldBeRefusedStillUnloadsAndPrimes()
    {
        const string Suits = "    armorTransformations: {ARMOR: SUIT}\n";
        foreach (var (done, primed, order) in new (Type, bool, Func<BattleUnit, BattleItem, BattleItem, IBattleCommand>)[]
        {
            (typeof(ItemPrimed), false, static (soldier, _, grenade) => new PrimeItem(soldier.Id, grenade.Id)),
            (typeof(ItemUnprimed), true, static (soldier, _, grenade) => new UnprimeItem(soldier.Id, grenade.Id)),
            (typeof(InventoryItemUnloaded), false, static (soldier, gun, _) => new UseInventoryFeature(soldier.Id, gun.Id, InventoryFeature.UnloadAmmo)),
        })
        {
            // A grenade that may be unprimed again.
            var (arena, gun) = Armed(more: static rules => Replaced(Replaced(rules, GrenadeText, GrenadeText + "\n    unprimeActionName: STR_UNPRIME"), Suits,
                Suits + BattleEndTurnTests.EnviroOf("STR_FRIENDLY", "chancePerTurn: 100, weaponOrAmmo: NO_SUCH_ITEM")));
            arena.Soldier.TimeUnits = 100;
            var grenade = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Soldier.Id, Slot = "STR_LEFT_HAND" };
            if (done != typeof(InventoryItemUnloaded)) arena.Battle.AddItem(grenade);
            if (primed) grenade.SetFuseTimer(3, arena.Rules.BattleItem("GRENADE"));
            var command = order(arena.Soldier, gun, grenade);
            // Not by the data of the lines of fire, without which the close of the inventory fails.
            (arena.Battle.EnviroEffectsId, arena.Battle.EnvironmentalConditions) = ("ENV_SUIT", (true, false, false));
            Assert.Equal(BattleFlowReasons.EnvironmentalConditionItemUnknown.Code, arena.Battle.TurnEndRefusal()?.Code);
            var events = arena.Campaign.Execute(command).Events;
            Assert.Empty(events.OfType<CampaignActionBlocked>());
            Assert.Single(events, raised => raised.GetType() == done);
        }
    }

    /// <summary>An AI decision that does nothing, and runs <paramref name="first"/> at its first think.</summary>
    private sealed class Decides(Action<BattleState>? first = null) : IBattleAiDecider
    {
        public int Thinks { get; private set; }

        public void Think(BattleState battle, BattleAiAction action)
        {
            if (Thinks++ == 0) first?.Invoke(battle);
            action.Type = BattleActionType.None;
            action.Target = action.Actor.RequiredPosition;
        }
    }

    private static BattlePosition At(int x, int y) => new(x, y, 0);

    private static BattleUnit Stray(Arena arena, int id, BattleFaction faction, int x, int y)
    {
        var unit = new BattleUnit(id, faction, BattleController.Ai) { Stats = arena.Alien.Stats, ArmorId = arena.Alien.ArmorId, ArmorSize = 1, UnitType = arena.Alien.UnitType, Health = 100 };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, At(x, y));
        return unit;
    }

    [Fact]
    public void ABerserkSoldierWhoKillsTheLastAlienAtTheStartOfXcomsNextTurnEndsThatTurnToo()
    {
        // The request the panics of X-COM's new turn make comes after endTurn cleared _endTurnRequested: it is a new one, which the runtime runs once the command is over.
        var (arena, _) = Armed();
        arena.Battle.AiDecider = new Decides(_ => arena.Soldier.Status = BattleUnitStatus.Berserk);
        var result = arena.Campaign.Execute(new EndTurn(arena.Soldier.Id));
        Assert.DoesNotContain(result.Events, static raised => raised is CampaignActionBlocked);
        Assert.Equal(BattleUnitStatus.Dead, arena.Alien.Status);
        Assert.Equal(new BattleOutcome(false, false, 1), arena.Battle.PendingOutcome);
        Assert.False(arena.Battle.EndTurnRequested);
    }

    [Fact]
    public void ARequestTheEndOfTheTurnItselfMakesAsksForNothingMore()
    {
        // endTurn's own deaths (a grenade that goes off at the end of X-COM's turn kills the last alien) find _endTurnRequested set: nothing is left to run once the battle is over.
        var (arena, _) = Armed(more: static rules => Replaced(rules, GrenadeText, GrenadeText + "\n    damageType: 3\n    damageAlter: {RandomType: 3}\n    power: 100"));
        arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE"), At(15, 10)).SetFuseTimer(0, arena.Rules.BattleItem("GRENADE"));
        var result = arena.Campaign.Execute(new EndTurn(arena.Soldier.Id));
        Assert.DoesNotContain(result.Events, static raised => raised is CampaignActionBlocked);
        Assert.Equal(BattleUnitStatus.Dead, arena.Alien.Status);
        Assert.Equal(new BattleOutcome(false, false, 1), arena.Battle.PendingOutcome);
        Assert.False(arena.Battle.EndTurnRequested);
    }

    [Fact]
    public void ALoadedBattleWhoseLastAlienIsPastTheOutThresholdEndsItsTurnAtTheLoad()
    {
        // The battlescape's constructor checks the casualties (the alien dies, battleAutoEnd asks for the end of the turn) and the turn ends once the states ran dry, before any command.
        var (arena, _) = Armed(global: "fixedUserOptions:\n  battleAutoEnd: true");
        arena.Alien.Health = 0;
        var restored = CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleScenario.TerrainFiles(Terrain));
        var battle = BattleScenario.Battle(restored);
        Assert.True(battle.Options.AutoEnd);
        Assert.Equal(BattleUnitStatus.Dead, battle.Units.First(static unit => unit.OriginalFaction == BattleFaction.Hostile).Status);
        Assert.Equal(new BattleOutcome(false, false, 1), battle.PendingOutcome);
        Assert.False(battle.EndTurnRequested);
    }

    [Fact]
    public void TheLastObjectiveDestroyedOnTheAliensTurnStopsTheAiAndEndsTheBattle()
    {
        // _endTurnRequested is false while the AI plays: the request pushes 0 behind its state, the units after the first get no action, and endTurn finishes the battle.
        var (arena, _) = Armed(alienHealth: 100);
        (arena.Battle.ObjectiveType, arena.Battle.ObjectiveCount) = (14, 1);
        Stray(arena, 900, BattleFaction.Hostile, 20, 20);
        foreach (var unit in arena.Battle.Units.Where(static unit => unit.Faction == BattleFaction.Hostile)) unit.Stats = unit.Stats with { TimeUnits = 60, Stamina = 60 };
        var decider = new Decides(static battle => battle.AddDestroyedObjective());
        arena.Battle.AiDecider = decider;
        var result = arena.Campaign.Execute(new EndTurn(arena.Soldier.Id));
        Assert.DoesNotContain(result.Events, static raised => raised is CampaignActionBlocked);
        Assert.Equal(1, decider.Thinks);
        Assert.NotNull(arena.Battle.PendingOutcome);
        Assert.False(arena.Battle.EndTurnRequested);
    }

    [Fact]
    public void ADeathInTheMiddleOfAWalkDropsTheRestOfItsPath()
    {
        // UnitWalkBState::cancel: the walk is the state in front when the death pops, so the path is dropped after the step that was taken.
        var (arena, _) = Armed();
        arena.Battle.AfterWalkStep = unit =>
        {
            if (unit.Position != At(11, 10)) return;
            arena.Alien.Health = 0;
            arena.Battle.CheckForCasualties(null, default);
        };
        var result = arena.Campaign.Execute(new WalkUnit(arena.Soldier.Id, At(13, 10)));
        Assert.DoesNotContain(result.Events, static raised => raised is CampaignActionBlocked);
        Assert.Equal(At(11, 10), arena.Soldier.Position);
        Assert.NotNull(arena.Battle.PendingOutcome);
    }

    [Fact]
    public void ADeathThatHasAnotherDeathBehindItLeavesTheWalkToTheLastOne()
    {
        // The state behind a death is another death, whose cancel does nothing: the walk goes on when that one is skipped and ends no mission of its own.
        var (arena, _) = Armed();
        var ghost = new BattleUnit(901, BattleFaction.Neutral, BattleController.Ai) { Stats = arena.Alien.Stats, ArmorId = arena.Alien.ArmorId, ArmorSize = 1, UnitType = arena.Alien.UnitType, Status = BattleUnitStatus.Dead };
        arena.Battle.AddUnit(ghost);
        arena.Battle.AfterWalkStep = unit =>
        {
            if (unit.Position != At(11, 10)) return;
            arena.Alien.Health = 0;
            arena.Battle.RunDeaths([arena.Battle.BeginDeath(arena.Alien, BattleScenario.Plain, false), arena.Battle.BeginDeath(ghost, BattleScenario.Plain, false)]);
        };
        Assert.DoesNotContain(arena.Campaign.Execute(new WalkUnit(arena.Soldier.Id, At(13, 10))).Events, static raised => raised is CampaignActionBlocked);
        Assert.Equal(At(13, 10), arena.Soldier.Position);
        Assert.NotNull(arena.Battle.PendingOutcome);
    }

    [Fact]
    public void TheEndOfTheMissionEndsTheTargetingWhateverStateIsBehindTheDeath()
    {
        // cancelCurrentAction(true) always ends the targeting; the front state's cancel is requestEndTurn's own, so the burst stops and the aim ends too (the window keeps the turn going).
        var (arena, gun) = Armed();
        arena.Soldier.FatalWounds[0] = 2;
        arena.Soldier.SkillAim = new BattleSkillAim("", BattleAimKind.AutoShot, gun.Id, false, false);
        var result = Shoot(arena, gun, BattleAimKind.AutoShot);
        Assert.Single(result.Events.OfType<UnitFired>());
        Assert.Single(result.Events.OfType<EndMissionConfirmationAsked>());
        Assert.Null(arena.Soldier.SkillAim);
        Assert.Equal(BattleFaction.Player, arena.Battle.Side);
    }

    [Fact]
    public void AllAliensDownLeavesACarriedFuseAloneAndTheOtherwiseSameEndOfTheTurnSetsItOff()
    {
        static string Rules(string rules) => Replaced(rules, GrenadeText, GrenadeText + "\n    damageType: 3\n    damageAlter: {RandomType: 3}\n    power: 300\n    explodeInventory: 2");
        foreach (var autoEnd in new[] { true, false })
        {
            var (arena, _) = Armed(autoEnd, more: Rules);
            var carried = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Soldier.Id, Slot = "" };
            arena.Battle.AddItem(carried);
            carried.SetFuseTimer(0, arena.Rules.BattleItem("GRENADE"));
            arena.Alien.Health = 0;
            arena.Battle.CheckForCasualties(null, default);
            Assert.Equal(autoEnd, arena.Battle.AllEnemiesNeutralized);
            Assert.DoesNotContain(arena.Campaign.Execute(new EndTurn(arena.Soldier.Id)).Events, static raised => raised is CampaignActionBlocked);
            // The carried grenade explodes under the soldier unless the battle auto-ended with every alien down.
            Assert.Equal(autoEnd ? BattleUnitStatus.Standing : BattleUnitStatus.Dead, arena.Soldier.Status);
        }
    }

    [Fact]
    public void AnAutoEndedMissionAppliesNoEnvironmentalConditionAtTheNextTurnsStart()
    {
        var rules = BattleEndTurnTests.EnviroOf("STR_NEUTRAL", "chancePerTurn: 100, weaponOrAmmo: GRENADE, message: STR_SMOKE, color: 7");
        foreach (var autoEnd in new[] { true, false })
        {
            var (arena, _) = Armed(autoEnd, more: text => Replaced(text, "    armorTransformations: {ARMOR: SUIT}\n", "    armorTransformations: {ARMOR: SUIT}\n" + rules)
                .Replace("  - type: GRENADE\n    battleType: 4\n    weight: 1", "  - type: GRENADE\n    battleType: 4\n    weight: 1\n    power: 10", StringComparison.Ordinal));
            arena.Battle.EnviroEffectsId = "ENV_SUIT";
            arena.Battle.EnvironmentalConditions = (false, false, true);
            Stray(arena, 70, BattleFaction.Neutral, 20, 20);
            if (autoEnd)
            {
                // The decision to end was made; the alien that is up again by the aliens' start is why the conditions would run (the control: the same turn with the option off).
                arena.Alien.Health = 0;
                arena.Battle.CheckForCasualties(null, default);
                Assert.True(arena.Battle.AllEnemiesNeutralized);
                arena.Alien.Status = BattleUnitStatus.Standing;
                arena.Alien.Health = 5;
            }
            var result = arena.Campaign.Execute(new EndTurn(arena.Soldier.Id));
            Assert.DoesNotContain(result.Events, static raised => raised is CampaignActionBlocked);
            Assert.Equal(autoEnd ? 0 : 1, result.Events.OfType<EnvironmentalConditionApplied>().Count());
        }
    }
}
