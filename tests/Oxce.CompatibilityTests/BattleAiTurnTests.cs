using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleDamageTests;
using static Oxce.CompatibilityTests.BattlePanicTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S16: the AI turn driver (<c>BattlescapeGame::think</c>'s AI side and <c>handleAI</c>, <c>BattleUnit::think</c>'s reload, the hostile reserve) on the flat arena
/// of the damage tests, the soldier at (10, 10) and the alien five tiles east, with fixed decisions (the AI's own are S17 on).
/// </summary>
public sealed class BattleAiTurnTests
{
    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    /// <summary>A decision that is a test's: each think runs the function, which fills the action (nothing filled is <c>BA_NONE</c>).</summary>
    private sealed class Fixed(Action<BattleAiAction> think) : IBattleAiDecider
    {
        public List<(int Unit, int Number)> Thinks { get; } = [];

        public void Think(BattleState battle, BattleAiAction action)
        {
            Thinks.Add((action.Actor.Id, action.Number));
            think(action);
        }
    }

    private static CampaignCommandResult End(Arena arena) => arena.Campaign.Execute(new EndTurn(arena.Soldier.Id));

    /// <summary>The arena with an alien that can act: 60 time units and 60 energy, which its turn's start gives back.</summary>
    private static Arena Alive(Func<string, string>? more = null)
    {
        var arena = Make(more: more);
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, Strength = 200 };
        arena.Alien.TimeUnits = 60;
        arena.Alien.Energy = 60;
        return arena;
    }

    /// <summary>A decision that fills the action by the unit's action counter (the first function for the first think, and so on; later thinks are idle).</summary>
    private static Fixed Script(params Action<BattleAiAction>[] steps) => new(action =>
    {
        action.Target = action.Actor.RequiredPosition;
        if (action.Number <= steps.Length) steps[action.Number - 1](action);
    });

    /// <summary>The unit forgets the units it has seen this turn, so that the next field of view counts them as new.</summary>
    private static void ForgetSeen(BattleUnit unit)
    {
        unit.UnitsSpottedThisTurn.Clear();
        unit.ClearVisibleUnits();
    }

    private static void WalkTo(BattleAiAction action, BattlePosition target) => (action.Type, action.Target) = (BattleActionType.Walk, target);

    /// <summary>A second hostile unit of the alien's kind with 60 time units.</summary>
    private static BattleUnit Second(Arena arena, int id, int x, int y)
    {
        var unit = new BattleUnit(id, BattleFaction.Hostile, BattleController.Ai)
        {
            Stats = arena.Alien.Stats,
            ArmorId = arena.Alien.ArmorId,
            ArmorSize = 1,
            UnitType = arena.Alien.UnitType,
            Health = 100,
            MovementType = 0,
        };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, At(x, y));
        unit.SetDirection(6);
        unit.TimeUnits = 60;
        unit.Energy = 60;
        return unit;
    }

    private static Arena Armed(out BattleItem gun)
    {
        var arena = Alive();
        gun = GunFor(arena.Battle, arena.Alien);
        return arena;
    }

    [Fact]
    public void WithNoDecisionTheBrutalAiPlaysASideWithABrutalUnitAndTheTurnPassesToXcom()
    {
        // The arena's alien is brutal (the option's default) and no decision is installed: the turn is not refused, the alien thinks and X-COM's next turn begins.
        var arena = Alive();
        var result = End(arena);
        Assert.DoesNotContain(result.Events, static @event => @event is CampaignActionBlocked);
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
    }

    [Fact]
    public void TheAiWalksItsUnitAndThenEndsItsTurnAndXComsTurnBegins()
    {
        var arena = Alive();
        var target = At(18, 10);
        var decider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number == 1) (action.Type, action.Target) = (BattleActionType.Walk, target);
        });
        arena.Battle.AiDecider = decider;
        var result = End(arena);
        Assert.DoesNotContain(result.Events, static @event => @event is CampaignActionBlocked);
        Assert.Equal(target, arena.Alien.RequiredPosition);
        Assert.Contains(result.Events, static @event => @event is UnitWalkEnded { Stop: BattleWalkStop.Arrived });
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        // The walk, then the idle think that ends it: two thinks, numbered by the unit's action counter.
        Assert.Equal([(arena.Alien.Id, 1), (arena.Alien.Id, 2)], decider.Thinks);
    }

    [Fact]
    public void TheAliensReserveKeepsAPercentageOfItsTimeUnitsOnTheWalk()
    {
        // An aimed shot reserved keeps half of the unit's time units; the walk stops when it would eat into them.
        // (The turn's start gives the alien its 60 time units back, so the reserve is taken from the walk's first think by hand.)
        var reserved = Alive();
        var far = At(20, 10);
        reserved.Battle.AiDecider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number != 1) return;
            // The decision sets the reserve mode and spends time units down to 40 (as it would by its earlier actions), then walks.
            action.Actor.Ai!.Reserve = BattleActionType.AimedShot;
            action.Actor.TimeUnits = 40;
            (action.Type, action.Target) = (BattleActionType.Walk, far);
        });
        var events = End(reserved).Events;
        Assert.Contains(events, static @event => @event is UnitWalkEnded { Stop: BattleWalkStop.ReservedTimeUnits });
        Assert.NotEqual(far, reserved.Alien.RequiredPosition);
        Assert.True(reserved.Alien.TimeUnits >= 30);

        var free = Alive();
        free.Battle.AiDecider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number != 1) return;
            action.Actor.TimeUnits = 40;
            (action.Type, action.Target) = (BattleActionType.Walk, far);
        });
        End(free);
        Assert.Equal(far, free.Alien.RequiredPosition);
    }

    [Fact]
    public void ANothingToDoTwiceInARowSkipsTheUnitsTurn()
    {
        var arena = Alive();
        var decider = new Fixed(action =>
        {
            action.Type = BattleActionType.Rethink;
            action.Target = action.Actor.RequiredPosition;
        });
        arena.Battle.AiDecider = decider;
        Assert.DoesNotContain(End(arena).Events, static @event => @event is CampaignActionBlocked);
        // One think and the rethink; the unit wants to end its turn, so the next pass selects nobody.
        Assert.Equal([(arena.Alien.Id, 1), (arena.Alien.Id, 1)], decider.Thinks);
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
    }

    [Fact]
    public void AnAttackTurnsTheUnitToTheTargetAndShoots()
    {
        var arena = Armed(out var gun);
        arena.Alien.Direction = 2;
        arena.Alien.Position = At(15, 10);
        var rounds = arena.Battle.FindItem(gun.AmmoSlots[0]!.Value)!.AmmoQuantity;
        var soldier = arena.Soldier.RequiredPosition;
        arena.Battle.AiDecider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number != 1) return;
            (action.Type, action.Target, action.Weapon) = (BattleActionType.SnapShot, soldier, gun);
        });
        var before = arena.Alien.TimeUnits;
        var events = End(arena).Events;
        Assert.DoesNotContain(events, static @event => @event is CampaignActionBlocked);
        // It turned to face west (paying for it), fired a snap shot and used a round.
        Assert.Contains(events, static @event => @event is UnitTurned { Eighths: > 0 });
        Assert.Equal(6, arena.Alien.Direction);
        Assert.Equal(rounds - 1, arena.Battle.FindItem(gun.AmmoSlots[0]!.Value)!.AmmoQuantity);
        Assert.True(arena.Alien.TimeUnits < before);
    }

    [Fact]
    public void TheUnitReloadsBeforeItThinksAndHitStatesAreClearedBeforeEachThink()
    {
        var arena = Alive();
        var gun = new BattleItem(arena.Battle.TakeItemId(), "GUN") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND", IsWeaponWithAmmo = true };
        arena.Battle.AddItem(gun);
        var clip = new BattleItem(arena.Battle.TakeItemId(), "CLIP") { OwnerUnitId = arena.Alien.Id, Slot = "STR_BACK_PACK", AmmoQuantity = 5 };
        arena.Battle.AddItem(clip);
        arena.Soldier.HitState = true;
        var before = arena.Alien.TimeUnits;
        var seen = new List<(bool Hit, int? Loaded)>();
        arena.Battle.AiDecider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            seen.Add((arena.Soldier.HitState, gun.AmmoSlots[0]));
        });
        End(arena);
        Assert.Equal([(false, (int?)clip.Id)], seen);
        Assert.True(arena.Alien.TimeUnits < before);
        Assert.True(arena.Alien.AiMedikitUsed);
    }

    [Fact]
    public void AUnitThatCannotWalkWhereItWasToldWantsToEndItsTurn()
    {
        var arena = Alive();
        var decider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number == 1) (action.Type, action.Target) = (BattleActionType.Walk, At(500, 500));
        });
        arena.Battle.AiDecider = decider;
        Assert.DoesNotContain(End(arena).Events, static @event => @event is CampaignActionBlocked);
        Assert.Equal(At(15, 10), arena.Alien.RequiredPosition);
        Assert.Equal([(arena.Alien.Id, 1)], decider.Thinks);
    }

    [Fact]
    public void AnActionThatSpendsNothingMakesTheUnitWantToEndItsTurn()
    {
        // popState: the turn state pops with the time units as they were before the action. The alien already looks west, so the turn pays nothing and no second think follows.
        var arena = Alive();
        var decider = Script(action => (action.Type, action.Target) = (BattleActionType.Turn, At(10, 10)));
        arena.Battle.AiDecider = decider;
        End(arena);
        Assert.Equal([(arena.Alien.Id, 1)], decider.Thinks);
    }

    [Fact]
    public void TheCounterStartsOverWhenTheSelectedUnitWentOutDuringItsAction()
    {
        var arena = Alive();
        var decider = Script(action =>
        {
            WalkTo(action, At(14, 10));
            arena.Battle.ClearUnitSelection(action.Actor);
        });
        arena.Battle.AiDecider = decider;
        End(arena);
        // The selection is none after the walk: the counter is reset to 0 as popState does, so the next think of the unit selected afterwards is numbered 1.
        Assert.Equal([(arena.Alien.Id, 1), (arena.Alien.Id, 1)], decider.Thinks);
    }

    [Fact]
    public void ANonBrutalUnitThatWokeThisTurnDoesNotActWhereABrutalOneDoes()
    {
        foreach (var brutal in new[] { false, true })
        {
            var arena = Alive();
            arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = brutal } };
            arena.Battle.Side = BattleFaction.Hostile;
            arena.Alien.TurnsSinceStunned = 0;
            var decider = Script();
            arena.Battle.AiDecider = decider;
            // Without the stun rule the unit is selected again and again and the guard throws.
            arena.Battle.RunAiTurn();
            Assert.Equal(brutal ? 1 : 0, decider.Thinks.Count);
        }
    }

    [Fact]
    public void ATiredUnitIsNotSelectedAgainButABrutalOneKeepsGoingWithFiveTimeUnits()
    {
        foreach (var (brutal, timeUnits, thinks) in new[] { (true, 5, 1), (false, 5, 0), (false, 6, 1), (true, 0, 0) })
        {
            var arena = Alive();
            arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = brutal } };
            arena.Battle.Side = BattleFaction.Hostile;
            arena.Alien.TurnsSinceStunned = 5;
            arena.Alien.TimeUnits = timeUnits;
            var decider = Script();
            arena.Battle.AiDecider = decider;
            arena.Battle.RunAiTurn();
            Assert.Equal(thinks, decider.Thinks.Count);
        }
    }

    [Fact]
    public void AnIdleUnitThatOpensADoorAndSeesMoreIsReactivatedBeforeTheSelectionAndThinksAgain()
    {
        var arena = Alive();
        arena.Put(15, 10, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.See();
        var decider = Script();
        arena.Battle.AiDecider = decider;
        End(arena);
        // handleAI pushes the idle turn with an empty list, so its init (the door, checkForReactivation) runs before the selection, which then finds the unit selectable again.
        Assert.Equal([(arena.Alien.Id, 1), (arena.Alien.Id, 1)], decider.Thinks);
    }

    [Fact]
    public void AnAttackThatTurnsTheUnitFirstKneelsItWhenTheActionSaysSo()
    {
        var arena = Armed(out var gun);
        arena.Alien.Direction = 2;
        arena.Alien.Position = At(15, 10);
        var soldier = arena.Soldier.RequiredPosition;
        arena.Battle.AiDecider = Script(action =>
        {
            (action.Type, action.Target, action.Weapon) = (BattleActionType.SnapShot, soldier, gun);
            action.Kneel = true;
        });
        var events = End(arena).Events;
        Assert.Contains(events, static @event => @event is UnitKneeled { Kneeling: true });
        Assert.True(arena.Alien.Kneeled);
    }

    [Fact]
    public void ATurnActionTurnsTheUnitAndNeverKneelsItWithoutTheFlag()
    {
        var arena = Alive();
        arena.Alien.Direction = 2;
        var before = arena.Alien.TimeUnits;
        arena.Battle.AiDecider = Script(action => (action.Type, action.Target) = (BattleActionType.Turn, At(10, 10)));
        var events = End(arena).Events;
        Assert.Contains(events, static @event => @event is UnitTurned { Eighths: > 0, Stop: BattleTurnStop.Arrived });
        Assert.Equal(6, arena.Alien.Direction);
        Assert.False(arena.Alien.Kneeled);
        Assert.True(arena.Alien.TimeUnits < before);
    }

    [Fact]
    public void AnIdleTurnStopsWhereTheUnitSeesOneItHasNotSeenThisTurn()
    {
        var arena = Alive();
        arena.Alien.Direction = 2;
        arena.Battle.AiDecider = Script(action =>
        {
            ForgetSeen(action.Actor);
            action.Target = At(10, 10);
        });
        var events = End(arena).Events;
        Assert.Contains(events, static @event => @event is UnitTurned { Stop: BattleTurnStop.SpottedUnits });
        Assert.NotEqual(6, arena.Alien.Direction);
    }

    [Fact]
    public void AWalkThatSpotsAUnitWhileTurningStopsAndTheUnitIsNoLongerHiding()
    {
        var arena = Alive();
        arena.Alien.Direction = 2;
        arena.Battle.AiDecider = Script(action =>
        {
            ForgetSeen(action.Actor);
            action.Actor.IsHiding = true;
            WalkTo(action, At(12, 10));
        });
        var events = End(arena).Events;
        Assert.Contains(events, static @event => @event is UnitWalkEnded { Stop: BattleWalkStop.SpottedUnits });
        Assert.False(arena.Alien.IsHiding);
    }

    [Fact]
    public void AStepThatSetsOffAProximityGrenadeAndSeesAUnitStillWakesTheBrutalUnits()
    {
        const string Mine = "- type: GRENADE\n    battleType: 5\n    weight: 1\n    power: 50\n    damageType: 2\n    damageAlter: {RandomType: 3}";
        var arena = Alive(rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", Mine));
        Assert.NotNull(arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { FuseEnabled = true, FuseTimer = 2 }, At(13, 11)));
        arena.Battle.Side = BattleFaction.Hostile;
        // A brutal ally that has passed (it wants to end its turn): only the walk's reactivation can wake it, as it is not the unit that sees.
        var ally = Second(arena, 970, 17, 12);
        ally.Ai = new BattleAiState(BattleFaction.Hostile, ally.TimeUnits) { WantToEndTurn = true };
        ally.DontReselect = true;
        ally.SetDirection(2);
        var decider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Actor != arena.Alien || action.Number != 1) return;
            ForgetSeen(action.Actor);
            WalkTo(action, At(12, 10));
        });
        arena.Battle.AiDecider = decider;
        arena.Battle.RunAiTurn();
        Assert.Contains(arena.Battle.Events.Drain(), static @event => @event is UnitWalkEnded { Stop: BattleWalkStop.ProximityExplosion });
        // The step explodes the grenade and ends the walk; the unit it spotted woke the brutal units first, so the ally thinks again.
        Assert.Contains(decider.Thinks, think => think.Unit == ally.Id);
    }

    [Fact]
    public void ABrutalUnitThatOpensAUfoDoorOnItsWayDropsTheWalkAndThinksAgain()
    {
        var arena = Alive();
        arena.Put(15, 10, 0, BattleTilePart.WestWall, UfoDoorCost);
        var decider = Script(action =>
        {
            action.Actor.Ai!.WantToEndTurn = true;
            WalkTo(action, At(14, 10));
        });
        arena.Battle.AiDecider = decider;
        var events = End(arena).Events;
        Assert.Contains(events, static @event => @event is UnitWalkEnded { Stop: BattleWalkStop.Reconsidered });
        Assert.Equal(At(15, 10), arena.Alien.RequiredPosition);
        Assert.Equal([(arena.Alien.Id, 1), (arena.Alien.Id, 2)], decider.Thinks);
    }

    [Fact]
    public void AWalksFinalFacingAndFinalActionAndAHidingUnitsTurnRoundAreAppliedAtThePathsEnd()
    {
        var facing = Alive();
        var facingDecider = Script(action =>
        {
            WalkTo(action, At(12, 10));
            (action.FinalFacing, action.FinalAction) = (0, true);
        });
        facing.Battle.AiDecider = facingDecider;
        End(facing);
        // The final action makes the unit unselectable: no second think.
        Assert.Equal((0, 1), (facing.Alien.Direction, facingDecider.Thinks.Count));

        var hiding = Alive();
        var hidingDecider = Script(action =>
        {
            action.Actor.IsHiding = true;
            WalkTo(action, At(12, 10));
        });
        hiding.Battle.AiDecider = hidingDecider;
        End(hiding);
        // A hiding unit looks back the way it came (6 + 4) and is done for the turn.
        Assert.Equal((2, false, 1), (hiding.Alien.Direction, hiding.Alien.IsHiding, hidingDecider.Thinks.Count));
    }

    [Fact]
    public void AnEscapeWalkDoesNotStopForTheUnitsItSees()
    {
        var arena = Alive();
        arena.Alien.Direction = 2;
        arena.Battle.AiDecider = Script(action =>
        {
            ForgetSeen(action.Actor);
            WalkTo(action, At(12, 10));
            action.Desperate = true;
        });
        // The turn does not stop it (the reference's step check does not read the charge, so the first step's own spotting does).
        var events = End(arena).Events;
        Assert.Contains(events, static @event => @event is UnitStepped);
    }

    [Fact]
    public void AUnitThatHasThoughtTwiceHandsTheSelectionToTheNextAiUnit()
    {
        var arena = Alive();
        var other = Second(arena, 970, 15, 12);
        var counts = new Dictionary<int, int>();
        var decider = new Fixed(action =>
        {
            var position = action.Actor.RequiredPosition;
            action.Target = position;
            counts[action.Actor.Id] = counts.GetValueOrDefault(action.Actor.Id) + 1;
            if (counts[action.Actor.Id] <= 2) WalkTo(action, At(position.X - 1, position.Y));
        });
        arena.Battle.AiDecider = decider;
        Assert.DoesNotContain(End(arena).Events, static @event => @event is CampaignActionBlocked);
        Assert.Equal([(arena.Alien.Id, 1), (arena.Alien.Id, 2), (other.Id, 1), (other.Id, 2)], decider.Thinks.Take(4));
        Assert.Equal(At(13, 10), arena.Alien.RequiredPosition);
        Assert.Equal(At(13, 12), other.RequiredPosition);
    }

    [Fact]
    public void AUnitThatWantedToEndItsTurnThinksAgainOnlyWhenItCanStillDoSomething()
    {
        var arena = Alive();
        var alien = arena.Alien;
        alien.Ai = new BattleAiState(BattleFaction.Hostile, alien.TimeUnits) { WantToEndTurn = true };
        alien.DontReselect = true;
        arena.Battle.CheckForReactivation(alien);
        Assert.False(alien.Ai.WantToEndTurn);
        Assert.False(alien.DontReselect);
        // With no time units left it can neither attack nor move.
        alien.Ai.WantToEndTurn = true;
        alien.DontReselect = true;
        alien.TimeUnits = 0;
        arena.Battle.CheckForReactivation(alien);
        Assert.True(alien.Ai.WantToEndTurn);
        Assert.True(alien.DontReselect);
    }

    // ---- the panic before a think, the attacks, waiting ----

    [Fact]
    public void APanickingUnitIsHandledBeforeItsThinkAndItsFlightStartsTheThinkFromWhereItStopped()
    {
        var arena = Alive();
        arena.Alien.Status = BattleUnitStatus.Panicking;
        arena.Battle.Random = new ScriptedDraws(10, 4, 0);
        arena.Battle.Side = BattleFaction.Hostile;
        var start = arena.Alien.RequiredPosition;
        var seen = new List<(BattleUnitStatus Status, BattlePosition At, int TimeUnits)>();
        arena.Battle.AiDecider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            seen.Add((action.Actor.Status, action.Actor.RequiredPosition, action.Actor.TimeUnits));
        });
        arena.Battle.RunAiTurn();
        // The flight ran first (the unit is standing again, away from where it was); a panicked unit is out of time units, so the think never came. The AI's own turn does not set
        // the human side's panic flag.
        Assert.Equal(BattleUnitStatus.Standing, arena.Alien.Status);
        Assert.NotEqual(start, arena.Alien.RequiredPosition);
        Assert.Equal(0, arena.Alien.TimeUnits);
        Assert.Empty(seen);
        Assert.False(arena.Battle.PanicsRunning);
    }

    [Fact]
    public void AnAiHitStrikesTheTargetAndPaysTheWeaponsMeleeCost()
    {
        var arena = Alive(rules => Replaced(rules, "tuAuto: 20\n    tuSnap: 20", "tuMelee: 30\n    tuAuto: 20\n    tuSnap: 20"));
        var gun = GunFor(arena.Battle, arena.Alien);
        arena.Stand(arena.Alien, 11, 10, 6);
        var soldier = arena.Soldier.RequiredPosition;
        var decider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number == 1) (action.Type, action.Target, action.Weapon) = (BattleActionType.Hit, soldier, gun);
        });
        arena.Battle.AiDecider = decider;
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.RunAiTurn();
        var events = arena.Battle.Events.Drain().ToList();
        // A hostile unit's hit is struck three times (the weapon's AI melee hit count), each paid at thirty percent of the unit's 60 time units.
        Assert.Equal(3, events.OfType<UnitMeleeAttacked>().Count(attacked => attacked.UnitId == arena.Alien.Id && attacked.TargetUnitId == arena.Soldier.Id));
        Assert.Equal(60 - 3 * 18, arena.Alien.TimeUnits);
        Assert.Equal([(arena.Alien.Id, 1), (arena.Alien.Id, 2)], decider.Thinks);
    }

    [Fact]
    public void AnAiHitOnItsSidesTurnFollowsTheAisTargetNotTheUnitOnTheTile()
    {
        // MeleeAttackBState::init: a non-player unit on its own side's turn takes AIModule::getTarget (the aggro target) as the hit's target when it has one, whoever stands on the
        // struck tile. Here the aggro target is a soldier elsewhere that is already knocked out, so after the first strike the further hits stop (the target is out), where the
        // soldier on the tile would have taken all three.
        var arena = Alive(rules => Replaced(rules, "tuAuto: 20\n    tuSnap: 20", "tuMelee: 30\n    tuAuto: 20\n    tuSnap: 20"));
        var gun = GunFor(arena.Battle, arena.Alien);
        arena.Stand(arena.Alien, 11, 10, 6);
        var stale = KnockedOutSoldier(arena);
        var soldier = arena.Soldier.RequiredPosition;
        arena.Battle.AiDecider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number != 1) return;
            (action.Type, action.Target, action.Weapon) = (BattleActionType.Hit, soldier, gun);
            (action.Actor.Ai!.Classic ??= new ClassicAiMemory(action.Actor)).AggroTarget = stale;
        });
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.RunAiTurn();
        var events = arena.Battle.Events.Drain().ToList();
        Assert.Single(events.OfType<UnitMeleeAttacked>(), attacked => attacked.UnitId == arena.Alien.Id);
        Assert.Equal(60 - 18, arena.Alien.TimeUnits);
        // A hostile unit a player controls (the reference's debug play: no AI to ask) strikes the unit on the tile, whatever its memory holds: all three hits.
        var human = Alive(rules => Replaced(rules, "tuAuto: 20\n    tuSnap: 20", "tuMelee: 30\n    tuAuto: 20\n    tuSnap: 20"));
        var humanGun = GunFor(human.Battle, human.Alien);
        human.Stand(human.Alien, 11, 10, 6);
        human.Alien.Controller = BattleController.Human(1);
        (human.Alien.Ai!.Classic ??= new ClassicAiMemory(human.Alien)).AggroTarget = KnockedOutSoldier(human);
        human.Battle.Side = BattleFaction.Hostile;
        Assert.Null(human.Battle.StrikeMelee(human.Alien, humanGun, human.Soldier.RequiredPosition, 0, BattleActionCost.For(human.Rules, BattleActionType.Hit, human.Alien, humanGun)));
        Assert.Equal(3, human.Battle.Events.Drain().OfType<UnitMeleeAttacked>().Count(attacked => attacked.UnitId == human.Alien.Id));
    }

    /// <summary>A second soldier at (20, 20), knocked out (its stun at its health).</summary>
    private static BattleUnit KnockedOutSoldier(Arena arena)
    {
        var unit = new BattleUnit(91, BattleFaction.Player, BattleController.Human(0))
        {
            Stats = arena.Soldier.Stats,
            ArmorId = arena.Soldier.ArmorId,
            ArmorSize = 1,
            UnitType = arena.Soldier.UnitType,
            SoldierId = 991,
            Health = 100,
            StunLevel = 100,
        };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, At(20, 20));
        return unit;
    }

    private const string GunText = "- type: GUN\n    battleType: 1\n    compatibleAmmo: [CLIP]\n    weight: 1";

    private const string Amp = "- type: GUN\n    battleType: 9\n    weight: 1\n    accuracyMindControl: 30\n    accuracyPanic: 30\n    accuracyUse: 30\n    costMindControl: {time: 25}\n    costPanic: {time: 20}" +
        "\n    psiAttackName: STR_PSI_STUFF\n    costUse: {time: 30}\n    power: 40\n    damageType: 1\n    damageAlter: {RandomType: 3}";

    [Fact]
    public void AnAiMindControlPanicAndUseRunAsPsiAttacksAtTheirCosts()
    {
        // The costs are percentages of the unit's 60 time units: 25, 20 and 30.
        foreach (var (type, kind, cost) in new[] { (BattleActionType.MindControl, BattleAimKind.MindControl, 15), (BattleActionType.Panic, BattleAimKind.Panic, 12), (BattleActionType.Use, BattleAimKind.Use, 18) })
        {
            var arena = Alive(rules => Replaced(rules, GunText, Amp));
            var amp = new BattleItem(arena.Battle.TakeItemId(), "GUN") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND" };
            arena.Battle.AddItem(amp);
            arena.Alien.Stats = arena.Alien.Stats with { PsiSkill = 50, PsiStrength = 0 };
            arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 0, PsiStrength = 0 };
            arena.Soldier.Morale = 100;
            arena.Battle.Random = new ScriptedDraws(10);
            arena.Battle.Side = BattleFaction.Hostile;
            var target = arena.Soldier.RequiredPosition;
            arena.Battle.AiDecider = new Fixed(action =>
            {
                action.Target = action.Actor.RequiredPosition;
                if (action.Actor == arena.Alien && action.Number == 1) (action.Type, action.Target, action.Weapon) = (type, target, amp);
            });
            arena.Battle.RunAiTurn();
            var events = arena.Battle.Events.Drain();
            Assert.Contains(new UnitPsiAttacked(arena.Alien.Id, amp.Id, arena.Soldier.Id, kind, true), events);
            Assert.Equal(60 - cost, arena.Alien.TimeUnits);
            if (type == BattleActionType.MindControl) Assert.Equal(BattleFaction.Hostile, arena.Soldier.Faction);
        }
    }

    [Fact]
    public void AnAiThrowSendsTheItemToTheTargetAndPaysTheThrow()
    {
        var arena = Alive(rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", "- type: GRENADE\n    battleType: 4\n    weight: 1\n    costThrow: {time: 25}"));
        arena.Alien.Stats = arena.Alien.Stats with { Throwing = 100 };
        var grenade = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND" };
        arena.Battle.AddItem(grenade);
        arena.Battle.Random = new ScriptedDraws(0);
        arena.Battle.Side = BattleFaction.Hostile;
        var target = arena.Soldier.RequiredPosition;
        arena.Battle.AiDecider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number == 1) (action.Type, action.Target, action.Weapon) = (BattleActionType.Throw, target, grenade);
        });
        arena.Battle.RunAiTurn();
        Assert.Contains(arena.Battle.Events.Drain(), @event => @event is UnitFired { Kind: BattleAimKind.Throw } fired && fired.UnitId == arena.Alien.Id && fired.ItemId == grenade.Id);
        Assert.Equal((null, BattleState.GroundSlot, target), (grenade.OwnerUnitId, grenade.Slot, grenade.Tile));
        // A quarter of 60 time units.
        Assert.Equal(60 - 15, arena.Alien.TimeUnits);
    }

    [Fact]
    public void AnAiLaunchFliesThroughItsWaypointsForOneCostAndBlastsAtTheLastOne()
    {
        var arena = Make(gun: "costAimed: {time: 30}\naccuracyAimed: 100\nwaypoints: 3", clip: "power: 40\ndamageType: 2\ndamageAlter: {RandomType: 3}");
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, Strength = 200, Firing = 100 };
        arena.Alien.TimeUnits = 60;
        arena.Alien.Energy = 60;
        var gun = GunFor(arena.Battle, arena.Alien);
        var clip = arena.Battle.FindItem(gun.AmmoSlots[0]!.Value)!;
        clip.AmmoQuantity = 3;
        arena.Battle.Random = new ScriptedDraws(0);
        arena.Battle.Side = BattleFaction.Hostile;
        var target = arena.Soldier.RequiredPosition;
        arena.Battle.AiDecider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number != 1) return;
            // The decision's target is the first waypoint (AIModule's blaster sets it so).
            (action.Type, action.Target, action.Weapon) = (BattleActionType.Launch, At(12, 10), gun);
            action.Waypoints.AddRange([At(12, 10), target]);
        });
        arena.Battle.RunAiTurn();
        var events = arena.Battle.Events.Drain();
        // Two legs, one payment and one rocket, one blast at the end.
        Assert.Equal(2, events.OfType<UnitFired>().Count(static fired => fired.Kind == BattleAimKind.Launch));
        Assert.Single(events.OfType<BattleExploded>());
        // Thirty percent of 60 time units.
        Assert.Equal((60 - 18, 2), (arena.Alien.TimeUnits, clip.AmmoQuantity));
        Assert.True(arena.Soldier.Health < 100);
    }

    [Fact]
    public void ATurnActionThatKneelsPaysForBothAndKneelsOnceTheUnitFacesTheTarget()
    {
        var arena = Alive();
        arena.Alien.Direction = 2;
        arena.Battle.AiDecider = Script(action =>
        {
            (action.Type, action.Target) = (BattleActionType.Turn, At(10, 10));
            action.Kneel = true;
        });
        var events = End(arena).Events;
        var turned = events.OfType<UnitTurned>().First();
        var kneeled = Assert.Single(events.OfType<UnitKneeled>());
        Assert.True(kneeled.Kneeling);
        Assert.True(turned.TimeUnitsSpent > 0 && kneeled.TimeUnitsSpent > 0);
        Assert.Equal((6, true, 60 - turned.TimeUnitsSpent - kneeled.TimeUnitsSpent), (arena.Alien.Direction, arena.Alien.Kneeled, arena.Alien.TimeUnits));
    }

    [Fact]
    public void AWaitSelectsTheNextUnitOrTheOneSetAsNextToSelectAndTheWaitingUnitIsSelectedAgainLater()
    {
        foreach (var chosen in new[] { false, true })
        {
            var arena = Alive();
            var first = Second(arena, 970, 15, 12);
            var second = Second(arena, 971, 15, 14);
            if (chosen) arena.Battle.NextUnitToSelect = second;
            var waited = false;
            var decider = new Fixed(action =>
            {
                action.Target = action.Actor.RequiredPosition;
                if (action.Actor != arena.Alien || waited) return;
                waited = true;
                action.Type = BattleActionType.Wait;
            });
            arena.Battle.AiDecider = decider;
            arena.Battle.Side = BattleFaction.Hostile;
            arena.Battle.RunAiTurn();
            Assert.Equal(arena.Alien.Id, decider.Thinks[0].Unit);
            Assert.Equal(chosen ? second.Id : first.Id, decider.Thinks[1].Unit);
            // The unit that waited thinks again once the others are done (and its number starts over).
            Assert.Contains(decider.Thinks.Skip(2), think => think.Unit == arena.Alien.Id);
        }
    }

    [Fact]
    public void AWaitOnAHumanPlayedSideNeverSelectsOrThinksForAUnitAPlayerControls()
    {
        // The AI's run for a human-played hostile side (S25, ADR 0042): the unit set as next to select is a player's, so the wait falls back to the next unit the AI controls.
        foreach (var aiUnitsOnly in new[] { false, true })
        {
            var arena = Alive();
            var first = Second(arena, 970, 15, 12);
            var human = Second(arena, 971, 15, 14);
            human.Controller = BattleController.Human(1);
            arena.Battle.NextUnitToSelect = human;
            var waited = false;
            var decider = new Fixed(action =>
            {
                action.Target = action.Actor.RequiredPosition;
                if (action.Actor != arena.Alien || waited) return;
                waited = true;
                action.Type = BattleActionType.Wait;
            });
            arena.Battle.AiDecider = decider;
            arena.Battle.Side = BattleFaction.Hostile;
            arena.Battle.AiUnitsOnly = aiUnitsOnly;
            arena.Battle.RunAiTurn();
            Assert.Equal(arena.Alien.Id, decider.Thinks[0].Unit);
            // The AI plays the whole side or not: with the run for the AI's units only, the player's unit is skipped.
            Assert.Equal(aiUnitsOnly ? first.Id : human.Id, decider.Thinks[1].Unit);
            Assert.Equal(!aiUnitsOnly, decider.Thinks.Any(think => think.Unit == human.Id));
        }
    }

    [Fact]
    public void ADeadOrUnconsciousUnitIsNeverSelected()
    {
        var arena = Alive();
        var down = Second(arena, 970, 15, 12);
        down.Status = BattleUnitStatus.Unconscious;
        var dead = Second(arena, 971, 15, 14);
        dead.Status = BattleUnitStatus.Dead;
        var decider = Script();
        arena.Battle.AiDecider = decider;
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.RunAiTurn();
        Assert.NotEmpty(decider.Thinks);
        Assert.All(decider.Thinks, think => Assert.Equal(arena.Alien.Id, think.Unit));
    }

    [Fact]
    public void TheMedikitThinkIsMarkedOncePerTurnAndClearedWhenTheUnitsNextTurnStarts()
    {
        var arena = Alive();
        var marks = new List<bool>();
        arena.Battle.AiDecider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            marks.Add(action.Actor.AiMedikitUsed);
        });
        Assert.False(arena.Alien.AiMedikitUsed);
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.RunAiTurn();
        Assert.NotEmpty(marks);
        Assert.All(marks, Assert.True);
        Assert.True(arena.Alien.AiMedikitUsed);
        arena.Battle.PrepareNewTurn(arena.Alien, new UnitEquipment(arena.Battle, arena.Rules, new Oxce.Core.Random.SplitMix64RandomSource(1)), null, fullProcess: true);
        Assert.False(arena.Alien.AiMedikitUsed);
    }

    [Fact]
    public void ASideAHumanPlaysIsNotRunByTheAi()
    {
        var arena = Alive();
        arena.Alien.Controller = BattleController.Human(1);
        var decider = Script();
        arena.Battle.AiDecider = decider;
        Assert.DoesNotContain(End(arena).Events, static @event => @event is CampaignActionBlocked);
        Assert.Equal(BattleFaction.Hostile, arena.Battle.Side);
        Assert.Empty(decider.Thinks);
    }

    [Fact]
    public void TheReloadPaysTheMoveToTheHandWhenTheModAddsTheExtendedReloadCostAndTakesTheCheapestClip()
    {
        const string Extended = "\nconstants:\n  - extendedItemReloadCost: true\n";
        foreach (var (extended, expected) in new[] { (false, 7), (true, 4 + 7) })
        {
            // Without the extended cost both clips cost the load alone and the first in the inventory is taken; with it the belt's is cheaper.
            var arena = Alive(rules => Replaced(rules, "tuAuto: 20\n    tuSnap: 20", "tuLoad: 7\n    tuAuto: 20\n    tuSnap: 20") + (extended ? Extended : ""));
            var gun = new BattleItem(arena.Battle.TakeItemId(), "GUN") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND", IsWeaponWithAmmo = true };
            arena.Battle.AddItem(gun);
            // The belt costs 4 to the hand and the backpack 8: the belt's clip is the cheaper.
            var far = new BattleItem(arena.Battle.TakeItemId(), "CLIP") { OwnerUnitId = arena.Alien.Id, Slot = "STR_BACK_PACK", AmmoQuantity = 5 };
            var near = new BattleItem(arena.Battle.TakeItemId(), "CLIP") { OwnerUnitId = arena.Alien.Id, Slot = "STR_BELT", AmmoQuantity = 5 };
            arena.Battle.AddItem(far);
            arena.Battle.AddItem(near);
            Assert.True(arena.Battle.ReloadAmmo(arena.Alien, false));
            Assert.Equal((extended ? near.Id : far.Id, 60 - expected), (gun.AmmoSlots[0], arena.Alien.TimeUnits));
        }
    }

    // ---- the reactivation sites, one by one ----

    /// <summary>A unit that has wanted to end its turn, brutal when the arena's options make its side so.</summary>
    private static BattleUnit Sleeper(Arena arena, int id, int x, int y, int direction, BattleFaction faction = BattleFaction.Hostile)
    {
        var unit = new BattleUnit(id, faction, faction == BattleFaction.Player ? arena.Soldier.Controller : BattleController.Ai)
        {
            Stats = arena.Alien.Stats,
            ArmorId = arena.Alien.ArmorId,
            ArmorSize = 1,
            UnitType = arena.Alien.UnitType,
            Health = 100,
            MovementType = 0,
        };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, At(x, y));
        unit.SetDirection(direction);
        unit.TimeUnits = 60;
        unit.Energy = 60;
        unit.Ai = new BattleAiState(faction, unit.TimeUnits) { WantToEndTurn = true };
        unit.DontReselect = true;
        return unit;
    }

    private static void Brutal(Arena arena) => arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = true, AutoCombat = true } };

    [Fact]
    public void ATurnTheXComPlayerMakesThatSpotsAUnitWakesTheBrutalUnitsOfItsSide()
    {
        var arena = Alive();
        Brutal(arena);
        var ally = Sleeper(arena, 970, 3, 3, 2, BattleFaction.Player);
        arena.Soldier.SetDirection(6);
        ForgetSeen(arena.Soldier);
        var events = arena.Campaign.Execute(new TurnUnit(arena.Soldier.Id, At(20, 10))).Events;
        Assert.Contains(events, static @event => @event is UnitTurned { Stop: BattleTurnStop.SpottedUnits });
        Assert.False(ally.Ai!.WantToEndTurn);
        Assert.False(ally.DontReselect);
    }

    [Fact]
    public void AShotThatHitsAVictimTheShootersSideSeesAgainWakesTheBrutalUnitsOfEverySide()
    {
        var arena = Armed(out var gun);
        Brutal(arena);
        arena.Alien.Stats = arena.Alien.Stats with { Firing = 100 };
        arena.Battle.FindItem(gun.AmmoSlots[0]!.Value)!.AmmoQuantity = 30;
        arena.Battle.Random = new ScriptedDraws(0);
        var ally = Sleeper(arena, 970, 15, 12, 6);
        arena.Soldier.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 255;
        var target = arena.Soldier.RequiredPosition;
        var decider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Actor == arena.Alien && action.Number == 1) (action.Type, action.Target, action.Weapon) = (BattleActionType.SnapShot, target, gun);
        });
        arena.Battle.AiDecider = decider;
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.RunAiTurn();
        Assert.Contains(arena.Battle.Events.Drain(), @event => @event is UnitFired fired && fired.UnitId == arena.Alien.Id && fired.Impact == (int)BattleVoxelType.Unit);
        Assert.Contains(decider.Thinks, think => think.Unit == ally.Id);
    }

    [Fact]
    public void AUnitThatSeesAnEnemyInTheFieldOfViewOfAnotherUnitsActionIsReactivated()
    {
        var arena = Alive();
        // Two units that have passed: one faces the soldier, the other away from it. The sight update that follows an event (here the whole map's) wakes the first.
        var facing = Sleeper(arena, 970, 13, 10, 6);
        var away = Sleeper(arena, 971, 13, 12, 2);
        arena.See();
        Assert.True(AreaSees(facing, arena.Soldier));
        Assert.False(facing.Ai!.WantToEndTurn);
        Assert.False(facing.DontReselect);
        Assert.False(AreaSees(away, arena.Soldier));
        Assert.True(away.Ai!.WantToEndTurn);
        Assert.True(away.DontReselect);
    }

    private static bool AreaSees(BattleUnit unit, BattleUnit other) => unit.VisibleUnits.Contains(other.Id);

    [Fact]
    public void AWalksPathEndThatSpotsAUnitWakesTheBrutalUnitsAndSoDoesATurnBeforeItsFirstStep()
    {
        // The end: it walks east, looking away from the soldier, and its final facing turns it west at the path's end.
        var end = Alive();
        Brutal(end);
        end.Alien.Direction = 2;
        var endAlly = Sleeper(end, 970, 17, 12, 2);
        var endDecider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Actor != end.Alien || action.Number != 1) return;
            ForgetSeen(action.Actor);
            WalkTo(action, At(16, 10));
            action.FinalFacing = 6;
        });
        end.Battle.AiDecider = endDecider;
        end.Battle.Side = BattleFaction.Hostile;
        end.Battle.RunAiTurn();
        Assert.Contains(endDecider.Thinks, think => think.Unit == endAlly.Id);

        // The turn: it walks west from looking east, and the turn to the first step shows it the soldier.
        var turn = Alive();
        Brutal(turn);
        turn.Alien.Direction = 2;
        var turnAlly = Sleeper(turn, 970, 17, 12, 2);
        var turnDecider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Actor != turn.Alien || action.Number != 1) return;
            ForgetSeen(action.Actor);
            WalkTo(action, At(14, 10));
        });
        turn.Battle.AiDecider = turnDecider;
        turn.Battle.Side = BattleFaction.Hostile;
        turn.Battle.RunAiTurn();
        Assert.Contains(turnDecider.Thinks, think => think.Unit == turnAlly.Id);
    }

    [Fact]
    public void ABeltGrenadeThatCanBeThrownReactivatesAUnitWithNoOtherAttack()
    {
        foreach (var (hasGrenade, timeUnits, turn, reactivated) in new[] { (true, 60, 3, true), (true, 10, 3, false), (true, 60, 1, false), (false, 60, 3, false) })
        {
            var arena = Alive(rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", "- type: GRENADE\n    battleType: 4\n    weight: 1\n    costThrow: {time: 25}"));
            arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = false } };
            arena.Battle.Turn = turn;
            // No AI module: the movement that would wake it any way is not asked.
            var unit = Sleeper(arena, 970, 20, 20, 6);
            unit.Ai = null;
            unit.TimeUnits = timeUnits;
            if (hasGrenade) arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = unit.Id, Slot = "STR_BELT" });
            arena.Battle.CheckForReactivation(unit);
            Assert.Equal(!reactivated, unit.DontReselect);
        }
    }

    // ---- the charge, the classic AI in a running game and the narrowed refusal (S20) ----

    private const string Stab = "- type: STAB\n    battleType: 3\n    clipSize: -1\n    meleePower: 30\n    costMelee: {time: 20}\n    accuracyMelee: 100\n    meleeType: 1\n    meleeAlter: {RandomType: 3}\n  - type: GRENADE\n    battleType: 4\n    weight: 1";

    /// <summary>The alien (with a melee weapon on its belt, the unit rule's extra lines and the options' brutal AI as given) that can act, the soldier unarmed at (10, 10).</summary>
    private static Arena Charger(string unitExtra = "", bool brutalOption = false, bool amp = false)
    {
        const string Amp = "\n  - type: AMP\n    battleType: 9\n    weight: 1\n    accuracyMindControl: 100\n    costMindControl: {time: 10}\n    psiAttackName: STR_PSI";
        var arena = Duel(unitExtra: unitExtra, more: rules => Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", amp ? Stab + Amp : Stab));
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = brutalOption } };
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, Strength = 200 };
        arena.Alien.TimeUnits = 60;
        arena.Alien.Energy = 60;
        var stab = new BattleItem(arena.Battle.TakeItemId(), "STAB") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND" };
        // A weapon with no ammunition of its own is its own ammunition (BattleItem's constructor).
        stab.AmmoSlots[0] = stab.Id;
        arena.Battle.AddItem(stab);
        if (amp) arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "AMP") { OwnerUnitId = arena.Alien.Id, Slot = "STR_LEFT_HAND" });
        return arena;
    }

    [Fact]
    public void AChargingUnitDoesNotStopForTheUnitsItSeesAndOneThatIsNotChargingDoes()
    {
        var control = Charger();
        control.Alien.Direction = 2;
        control.Battle.AiDecider = Script(action =>
        {
            ForgetSeen(action.Actor);
            WalkTo(action, At(12, 10));
        });
        // The turn to the west reveals the soldier: the unit stops before its first step.
        var stopped = End(control).Events;
        Assert.Contains(stopped, static @event => @event is UnitWalkEnded { Stop: BattleWalkStop.SpottedUnits });
        Assert.DoesNotContain(stopped, static @event => @event is UnitStepped);

        var arena = Charger();
        arena.Alien.Direction = 2;
        arena.Battle.AiDecider = Script(action =>
        {
            ForgetSeen(action.Actor);
            WalkTo(action, At(12, 10));
            action.Actor.Charging = arena.Soldier;
        });
        // The turn does not stop it (the reference's step check does not read the charge, so the first step's own spotting does).
        var events = End(arena).Events;
        Assert.Contains(events, static @event => @event is UnitStepped);
    }

    [Fact]
    public void AChargingUnitLooksAtItsTargetAtThePathsEndStrikesWhenItIsInReachAndMakesNoHidingTurn()
    {
        // Two tiles away: it faces the target and goes on charging.
        var near = Charger();
        near.Battle.AiDecider = Script(action =>
        {
            WalkTo(action, At(12, 10));
            action.Actor.Charging = near.Soldier;
            action.Actor.IsHiding = true;
        });
        var nearEvents = End(near).Events;
        Assert.DoesNotContain(nearEvents, static @event => @event is UnitMeleeAttacked);
        Assert.Equal((6, near.Soldier, true), (near.Alien.Direction, near.Alien.Charging, near.Alien.IsHiding));

        // Next to it: the strike is made behind the walk, the charge is over, and the hiding unit's turn round is still not made.
        var strike = Charger();
        strike.Battle.AiDecider = Script(action =>
        {
            WalkTo(action, At(11, 10));
            action.Actor.Charging = strike.Soldier;
            action.Actor.IsHiding = true;
        });
        var events = End(strike).Events;
        // (A hostile unit strikes the weapon's AI hit count of times.)
        var hit = events.OfType<UnitMeleeAttacked>().First();
        Assert.Equal((strike.Alien.Id, strike.Soldier.Id), (hit.UnitId, hit.TargetUnitId));
        Assert.Contains(events, static @event => @event is UnitWalkEnded { Stop: BattleWalkStop.Arrived });
        Assert.Equal((6, null, true), (strike.Alien.Direction, strike.Alien.Charging, strike.Alien.IsHiding));
    }

    [Fact]
    public void AChargingUnitWhoseTargetHasNoPlaceLooksAtTheFarCornerStrikesNoOneAndKeepsCharging()
    {
        // The reference reads the position of a target that is out (the one it lay at, or (-1, -1, -1) for a carried one) and finds no unit to strike on it.
        var arena = Charger();
        arena.Battle.AiDecider = Script(action =>
        {
            WalkTo(action, At(12, 10));
            action.Actor.Charging = arena.Soldier;
            arena.Soldier.Position = null;
        });
        var events = End(arena).Events;
        Assert.DoesNotContain(events, static @event => @event is UnitMeleeAttacked);
        Assert.Equal((BattleGeometry.DirectionTo(At(12, 10), new BattlePosition(-1, -1, -1)), arena.Soldier), (arena.Alien.Direction, arena.Alien.Charging));
    }

    [Fact]
    public void ALeeroyJenkinsUnitChargesTheNearestEnemyAndStrikesWhenItArrivesInAPlayingGame()
    {
        // No decision is installed: the classic AI thinks, and the unit runs next to the soldier and hits it.
        var arena = Charger("    isLeeroyJenkins: true\n");
        var result = End(arena);
        Assert.DoesNotContain(result.Events, static @event => @event is CampaignActionBlocked);
        var hit = result.Events.OfType<UnitMeleeAttacked>().First();
        Assert.Equal((arena.Alien.Id, arena.Soldier.Id), (hit.UnitId, hit.TargetUnitId));
        Assert.Equal(1, Math.Max(Math.Abs(arena.Alien.RequiredPosition.X - 10), Math.Abs(arena.Alien.RequiredPosition.Y - 10)));
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
    }

    [Fact]
    public void TheUnitsRulesAndTheOptionPickTheClassicOrTheBrutalAiAndNeitherIsRefused()
    {
        // The option's brutal AI off: the alien's turn runs with the classic AI and X-COM's turn begins.
        var classic = Charger();
        Assert.False(classic.Battle.UsesBrutalAi(classic.Alien));
        var result = End(classic);
        Assert.DoesNotContain(result.Events, static @event => @event is CampaignActionBlocked);
        Assert.Equal((BattleFaction.Player, 2), (classic.Battle.Side, classic.Battle.Turn));

        // The option on makes the unit brutal unless its rule says it is not; the option off lets the rule make it brutal. The turn is played either way.
        foreach (var (rule, option, brutal) in new[] { ("", true, true), (NotBrutal, true, false), ("    isBrutal: true\n", false, true) })
        {
            var arena = Charger(rule, brutalOption: option);
            Assert.Equal(brutal, arena.Battle.UsesBrutalAi(arena.Alien));
            Assert.DoesNotContain(End(arena).Events, static @event => @event is CampaignActionBlocked);
            Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        }
    }

    [Fact]
    public void UnderTheStrafeOptionTheAiPlansAWalkAsARunForAUnitThatWantsToRun()
    {
        // handleAI plans the path as a run (BAM_RUN) when strafe is on and the brutal unit wants to run (AiWalk plans with AiPlanMove), and walks it as the action says.
        var arena = Alive();
        arena.Alien.Stats = arena.Alien.Stats with { Stamina = 90 };
        arena.Alien.Energy = 90;
        Assert.Equal(BattleActionMove.Normal, arena.Battle.AiPlanMove(arena.Alien));
        arena.Battle.Options = arena.Battle.Options with { Strafe = true };
        Assert.Equal(BattleActionMove.Run, arena.Battle.AiPlanMove(arena.Alien));
        // A unit that does not want to run (no energy to spare) or is not brutal plans a normal walk.
        arena.Alien.Energy = 20;
        Assert.Equal(BattleActionMove.Normal, arena.Battle.AiPlanMove(arena.Alien));
        arena.Alien.Energy = 90;
        arena.Battle.Options = arena.Battle.Options with { Pathing = arena.Battle.Options.Pathing with { BrutalAi = false } };
        Assert.Equal(BattleActionMove.Normal, arena.Battle.AiPlanMove(arena.Alien));
        arena.Battle.Options = arena.Battle.Options with { Pathing = arena.Battle.Options.Pathing with { BrutalAi = true } };
        // The turn plans and walks it.
        var target = At(25, 20);
        arena.Battle.AiDecider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number != 1) return;
            WalkTo(action, target);
            action.Run = true;
        });
        End(arena);
        Assert.Equal(target, arena.Alien.RequiredPosition);
    }

    [Fact]
    public void UnderTheStrafeOptionTheAiWalksTheWayARunsPlanFindsWhereAWalksPlanGoesAnotherWay()
    {
        // BattlescapeGame::handleAI calculates the path with BAM_RUN for a brutal unit that wants to run under strafe. A wall three tiles thick stands between the alien (15, 10) and its
        // target (25, 10), with a gap on fire to the north (y 8; the fire's 32 is not scaled by the step's percentage) and a longer open gap to the south (y 26). A walk's plan goes
        // through the fire, a run's (75 of every 100 per step) round the south: the alien's steps are the run plan's.
        var arena = Alive();
        arena.Alien.Stats = arena.Alien.Stats with { Stamina = 90 };
        arena.Alien.Energy = 90;
        for (var x = 19; x <= 21; x++)
            for (var y = 0; y < 30; y++)
            {
                if (y == 26) continue;
                if (y == 8) arena.Map.SetFire(arena.Tile(x, y), 5);
                else arena.Put(x, y, 0, BattleTilePart.ObjectPart, SolidWall);
            }
        arena.Battle.Options = arena.Battle.Options with { Strafe = true };
        var target = At(25, 10);
        IReadOnlyList<int> Plan(BattleActionMove bam)
        {
            var pathfinder = new BattlePathfinder(arena.Battle, arena.Rules);
            pathfinder.Plan(arena.Alien, target, bam);
            return pathfinder.Path;
        }
        var run = Plan(BattleActionMove.Run);
        Assert.NotEqual(Plan(BattleActionMove.Normal)[0], run[0]);
        arena.Battle.AiDecider = new Fixed(action =>
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number != 1) return;
            WalkTo(action, target);
            action.Run = true;
        });
        var steps = End(arena).Events.OfType<UnitStepped>().Where(step => step.UnitId == arena.Alien.Id).Select(static step => step.Direction).ToList();
        Assert.NotEmpty(steps);
        Assert.Equal(run.Take(steps.Count), steps);
    }

    [Fact]
    public void AnAlienWithAPsiAmpThatCouldMindControlASoldierIntoABrutalUnitIsNoLongerRefused()
    {
        // The alien is not brutal, but the soldier it mind controls would be (the option on, a soldier has no rule): the converted unit thinks in the same turn with the brutal AI.
        foreach (var arena in new[] { Charger(NotBrutal, brutalOption: true, amp: true), Charger(NotBrutal, brutalOption: true), Charger(NotBrutal, amp: true) })
        {
            Assert.DoesNotContain(End(arena).Events, static @event => @event is CampaignActionBlocked);
            Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        }
    }

    [Fact]
    public void EndTurnPlaysAFullAiTurnOfAGeneratedBattleWithEveryAlienThinkingAndTheBrutalAiChoosingItsMoves()
    {
        // A generated landing battle with no decision installed: the aliens (brutal by the option's default) think through the brutal AI, and the turn passes to X-COM.
        var (campaign, _) = BattleStartTests.Requested(BattleStartTests.Rules);
        BattleStartTests.Started(campaign);
        foreach (var command in new ICampaignCommand[] { new BeginBriefing("", ""), new ConfirmBriefing(), new StartFirstTurn() })
            Assert.DoesNotContain(campaign.Execute(command).Events, static item => item is CampaignActionBlocked);
        var battle = BattleStartTests.Battle(campaign);
        var aliens = battle.Units.Where(static unit => unit.Faction == BattleFaction.Hostile && !unit.IsOut).ToList();
        Assert.NotEmpty(aliens);
        Assert.All(aliens, unit => Assert.True(battle.UsesBrutalAi(unit)));
        var soldier = battle.Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut);
        var result = campaign.Execute(new EndTurn(soldier.Id));
        Assert.DoesNotContain(result.Events, static @event => @event is CampaignActionBlocked);
        Assert.Equal((BattleFaction.Player, 2), (battle.Side, battle.Turn));
        // Every alien took its turn: the brutal think leaves each its search from where it stood (at least its own tile; the classic decider and a unit that never thought leave none), and the aliens paid for what they did.
        Assert.All(aliens, unit => Assert.NotEmpty(unit.Ai?.Classic?.AllPathFindingNodes ?? []));
        Assert.Contains(aliens, static unit => unit.TimeUnits < unit.Stats.TimeUnits);
        // A few more turns run the same way (the aliens now know where X-COM is) until the battle is over.
        for (var turn = 3; turn <= 5 && battle.PendingOutcome is null; turn++)
        {
            var next = battle.Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut);
            Assert.DoesNotContain(campaign.Execute(new EndTurn(next.Id)).Events, static @event => @event is CampaignActionBlocked);
            if (battle.PendingOutcome is null) Assert.Equal((BattleFaction.Player, turn), (battle.Side, battle.Turn));
        }
    }

    private static (IReadOnlyList<ICampaignEvent> Events, CampaignSnapshot Snapshot) PlayedThroughTheSession(ISessionCommandScheduler scheduler)
    {
        var (campaign, _) = BattleStartTests.Requested(BattleStartTests.Rules);
        BattleStartTests.Started(campaign);
        foreach (var command in new ICampaignCommand[] { new BeginBriefing("", ""), new ConfirmBriefing(), new StartFirstTurn() })
            Assert.DoesNotContain(campaign.Execute(command).Events, static item => item is CampaignActionBlocked);
        var session = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero) { Scheduler = scheduler };
        session.UseCampaign(campaign);
        using var handle = session.Attach(PlayerId.Local);
        var soldier = BattleStartTests.Battle(campaign).Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut);
        var run = handle.Submit(new EndTurn(soldier.Id));
        Assert.Null(session.WaitForRun());
        Assert.True(run.TryTake(out var result));
        Assert.DoesNotContain(result.Events, static item => item is CampaignActionBlocked);
        return (result.Events, campaign.Capture());
    }

    [Fact]
    public void AGeneratedBattlesAiTurnOnAWorkerThreadEndsWithTheEventsRandomStateAndSaveOfTheInlineRun()
    {
        // ADR 0043 rule 5 and ADR 0037 rule 9: the thread changes nothing the turn decides.
        var inline = PlayedThroughTheSession(InlineSessionScheduler.Instance);
        var thread = PlayedThroughTheSession(new ThreadSessionScheduler());

        Assert.NotEmpty(inline.Events);
        Assert.Equivalent(inline.Events, thread.Events, strict: true);
        Assert.Equal(inline.Snapshot.RandomState, thread.Snapshot.RandomState);
        Assert.Equivalent(inline.Snapshot, thread.Snapshot, strict: true);
    }

    private const string NotBrutal = "    isNotBrutal: true\n";
}
