using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// What the host tells of the turn that the AI plays (Phase 8 branch 3 S22, <c>BattlescapeGame::handleAI</c>, <c>popState</c>, <c>think</c>): the unit it is at, for whoever sees it, and how far it is, for everyone; and the
/// sounds of S21b, a charge's, a medikit's, a mind probe's and a priming's.
/// </summary>
public sealed class BattleAiUnitEventTests
{
    private static BattlePosition At(int x, int y) => new(x, y, 0);

    private sealed class Decides(Action<BattleState, BattleAiAction> think) : IBattleAiDecider
    {
        public void Think(BattleState battle, BattleAiAction action)
        {
            action.Target = action.Actor.RequiredPosition;
            think(battle, action);
        }
    }

    /// <summary>The soldier without a weapon, and an alien with 60 time units at a tile; the soldier looks east.</summary>
    private static Arena Alive(int x = 15, Func<string, string>? more = null)
    {
        var arena = BattlePanicTests.Make(more: more);
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, Strength = 200 };
        (arena.Alien.TimeUnits, arena.Alien.Energy) = (60, 60);
        arena.Stand(arena.Alien, x, 10, 6);
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false);
        arena.See();
        return arena;
    }

    private static BattleUnit Second(Arena arena, int x, int y, short tu = 60, BattleFaction faction = BattleFaction.Hostile, int id = 1000050)
    {
        var unit = new BattleUnit(id, faction, BattleController.Ai)
        {
            Stats = arena.Alien.Stats with { TimeUnits = tu },
            ArmorId = arena.Alien.ArmorId,
            ArmorSize = 1,
            UnitType = arena.Alien.UnitType,
            Health = 100,
        };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, At(x, y));
        unit.SetDirection(6);
        (unit.TimeUnits, unit.Energy) = (tu, 60);
        arena.See();
        return unit;
    }

    private static IReadOnlyList<ICampaignEvent> End(Arena arena, BattleFaction faction = BattleFaction.Player)
    {
        var events = arena.Campaign.Execute(new EndTurn(arena.Soldier.Id)).Events;
        Assert.DoesNotContain(events, static raised => raised is CampaignActionBlocked);
        return arena.Campaign.GetQuery<IBattleHostQueries>()!.FilterEvents(events, () => new BattleViewer(faction));
    }

    private static IEnumerable<ICampaignEvent> Of(IEnumerable<ICampaignEvent> events, BattleFaction side) =>
        events.SkipWhile(raised => raised is not BattleSideChanged change || change.Side != side).Skip(1).TakeWhile(static raised => raised is not BattleSideChanged);

    private static AiUnitSelected Told(int unit, int progress, bool centers = false, BattleFaction side = BattleFaction.Hostile) => new(unit, side, progress, centers);

    [Fact]
    public void ASeenUnitIsNamedAndTheProgressIsTheMeanOfTheTimeUnitsThatAreUsed()
    {
        var arena = Alive();
        var other = Second(arena, 16, 12, tu: 40);
        arena.Battle.AiDecider = new Decides((_, action) =>
        {
            if (action.Number == 1 && action.Actor == arena.Alien) (action.Type, action.Target) = (BattleActionType.Walk, At(18, 10));
        });
        var events = End(arena);
        var told = events.OfType<AiUnitSelected>().ToList();
        Assert.Equal(arena.Alien.Id, Of(events, BattleFaction.Hostile).OfType<BattleSightChanged>().First().AiUnitId);
        // Three steps of four of the sixty: 80 and 100 percent are left. A unit that is done counts for nothing.
        // (The side's sight, which tells the first unit, is worked out after the change of sides.)
        Assert.Equal([Told(-1, 0), Told(arena.Alien.Id, 10), Told(other.Id, 50, centers: true), Told(-1, 100)], told.Where(static one => one.Side == BattleFaction.Hostile));
        // The civilians' turn, which has none, is the AI's too.
        Assert.Equal([Told(-1, 100, side: BattleFaction.Neutral), Told(-1, 100, side: BattleFaction.Neutral)], told.Where(static one => one.Side == BattleFaction.Neutral));
        Assert.DoesNotContain(told, static one => one.Side == BattleFaction.Player);
    }

    [Fact]
    public void AUnitThatIsNotSeenIsNotNamedButItsOwnSideKnowsIt()
    {
        foreach (var faction in new[] { BattleFaction.Player, BattleFaction.Hostile })
        {
            var arena = Alive(x: 4);
            arena.Battle.AiDecider = new Decides(static (_, action) =>
            {
                if (action.Number == 1) (action.Type, action.Target) = (BattleActionType.Walk, new BattlePosition(1, 10, 0));
            });
            var events = Of(End(arena, faction), BattleFaction.Hostile).ToList();
            var told = events.OfType<AiUnitSelected>().ToList();
            Assert.Equal([0, 20], told.Take(2).Select(static one => one.Progress));
            Assert.All(told.Take(2), one => Assert.Equal((faction == BattleFaction.Player ? -1 : arena.Alien.Id, false), (one.UnitId, one.Centers)));
            if (faction == BattleFaction.Player) Assert.DoesNotContain(events, static raised => raised is UnitStepped or BattleSightChanged { AiUnitId: not null });
        }
    }

    /// <summary>A unit that walks into sight is the one that the AI is at; one that comes into sight otherwise is not.</summary>
    [Fact]
    public void AUnitThatWalksIntoSightIsToldAsTheAisWithTheSight()
    {
        var arena = Alive(x: 9);
        arena.Stand(arena.Alien, 9, 14, 0);
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false);
        arena.See();
        Assert.False(arena.Alien.IsSpottedBy(BattleFaction.Player));
        arena.Battle.AiDecider = new Decides(static (_, action) =>
        {
            if (action.Number == 1) (action.Type, action.Target) = (BattleActionType.Walk, new BattlePosition(15, 14, 0));
        });
        var sights = Of(End(arena), BattleFaction.Hostile).OfType<BattleSightChanged>().Where(static sight => sight.ShownUnits.Count != 0).ToList();
        Assert.Equal((arena.Alien.Id, arena.Alien.Id), (Assert.Single(sights[0].ShownUnits).Id, sights[0].AiUnitId));
        // On X-COM's own turn no unit is the AI's.
        var turned = Alive(x: 4);
        var shown = turned.Campaign.Execute(new TurnUnit(turned.Soldier.Id, At(4, 10))).Events.OfType<BattleSightChanged>().Single(static sight => sight.ShownUnits.Count != 0 && sight.Side == BattleFaction.Player);
        Assert.Null(shown.AiUnitId);
    }

    /// <summary>handleAI's BA_NONE: the next unit is selected and the camera on it before the idle one has turned; popState's selection after a death centres too, and the first of a turn does not.</summary>
    [Fact]
    public void TheNextUnitIsToldBeforeAnIdleOneTurns()
    {
        var arena = Alive();
        var other = Second(arena, 16, 12);
        arena.Battle.AiDecider = new Decides((_, action) =>
        {
            if (action.Actor == arena.Alien) action.Target = At(20, 10);
        });
        var events = Of(End(arena), BattleFaction.Hostile).Where(static raised => raised is AiUnitSelected or UnitTurned).ToList();
        Assert.Equal([Told(-1, 0), Told(other.Id, 50, centers: true)], events.Take(2));
        Assert.Equal(arena.Alien.Id, Assert.IsType<UnitTurned>(events[2]).UnitId);
    }

    [Fact]
    public void AfterAUnitThatWentOutTheCameraGoesToTheNextAndWithoutOneNoUnitIsTold()
    {
        var arena = Alive();
        // (A civilian, who looks for no weapon once it is down.)
        arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = false } };
        var first = Second(arena, 15, 8, faction: BattleFaction.Neutral);
        var other = Second(arena, 16, 12, faction: BattleFaction.Neutral, id: 1000051);
        arena.Battle.AiDecider = new Decides((battle, action) =>
        {
            if (action.Actor != first) return;
            action.Type = BattleActionType.Turn;
            first.Health = 0;
            battle.CheckForCasualties(null, default);
            battle.RunStates();
        });
        var told = Of(End(arena), BattleFaction.Neutral).OfType<AiUnitSelected>().ToList();
        Assert.Equal([(-1, false), (other.Id, true), (-1, false)], told.Select(static one => (one.UnitId, one.Centers)));
    }

    /// <summary>A hostile side that a player holds is no turn of the AI's, also while its other units are.</summary>
    [Fact]
    public void ASideThatAPlayerPlaysTellsNoUnitOfTheAis()
    {
        var arena = Alive();
        Second(arena, 16, 12);
        arena.Alien.Controller = BattleController.Human(3);
        var thought = 0;
        arena.Battle.AiDecider = new Decides((_, _) => thought++);
        Assert.DoesNotContain(End(arena), static raised => raised is AiUnitSelected);
        Assert.Equal((BattleFaction.Hostile, true), (arena.Battle.Side, thought > 0));
        // Nor does the sight of the unit that the player has selected.
        Hide(arena, arena.Alien);
        arena.Battle.WatchSight();
        arena.Battle.SelectedUnitId = arena.Alien.Id;
        Assert.Equal([null], ShownAgain(arena).Select(static sight => sight.AiUnitId));
    }

    private static void Hide(Arena arena, BattleUnit unit)
    {
        arena.Soldier.SetDirection(2);
        arena.Battle.SetTile(unit, At(5, 10));
        arena.Battle.SetSpotted(unit, BattleFaction.Player, false);
        arena.See();
        arena.Battle.Events.Drain();
    }

    /// <summary>The soldier turns round to what is behind it.</summary>
    private static IEnumerable<BattleSightChanged> ShownAgain(Arena arena)
    {
        arena.Soldier.SetDirection(6);
        arena.Battle.Field.RecalculateFov();
        return arena.Battle.Events.Drain().OfType<BattleSightChanged>().Where(static sight => sight.Side == BattleFaction.Player && sight.ShownUnits.Count != 0);
    }

    /// <summary>handleAI's first branch: a unit that has acted twice makes room for the next, with the camera on it. Another unit that comes into sight meanwhile is not the AI's.</summary>
    [Fact]
    public void AfterTwoActionsTheCameraGoesToTheNextUnitAndAnotherThatIsSeenIsNotTheAis()
    {
        var arena = Alive();
        var other = Second(arena, 16, 12);
        var sights = new List<int?>();
        var thinks = 0;
        arena.Battle.AiDecider = new Decides((battle, action) =>
        {
            if (action.Actor != arena.Alien || ++thinks > 2) return;
            (action.Type, action.Target) = (BattleActionType.Walk, At(15 + thinks, 10));
        });
        Assert.Contains(End(arena).OfType<AiUnitSelected>(), told => told.UnitId == other.Id && told.Centers);

        var behind = Alive();
        other = Second(behind, 16, 12);
        Hide(behind, other);
        behind.Battle.AiDecider = new Decides((_, action) =>
        {
            if (action.Actor == behind.Alien && sights.Count == 0) sights.AddRange(ShownAgain(behind).Select(static sight => sight.AiUnitId));
        });
        End(behind);
        // (The first is the AI's own, whose turn began a moment before.)
        Assert.Equal([behind.Alien.Id, null], sights);
    }

    // ---- S21b ----

    private const string Cries = "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n";

    /// <summary>handleAI's <c>_playedAggroSound</c>: once in a unit's actions, from where it stands for a side that sees it. The reference has the camera on the unit, so whoever does not see it hears it from no place, which would tell its column.</summary>
    [Theory]
    [InlineData("    aggroSound: [41]\n", true, 1)]
    [InlineData("    aggroSound: [41]\n", false, 0)]
    [InlineData("    aggroSound: -1\n", true, 0)]
    [InlineData("", true, 0)]
    public void AUnitThatChargesIsHeardOnce(string sound, bool charges, int heard)
    {
        foreach (var faction in new[] { BattleFaction.Player, BattleFaction.Hostile })
        {
            var arena = Alive(x: 4, more: rules => sound.Length == 0 ? rules : Replaced(rules, Cries, Cries + sound));
            Second(arena, 3, 14);
            var thinks = 0;
            arena.Battle.AiDecider = new Decides((_, action) =>
            {
                action.Actor.Charging = charges && action.Actor == arena.Alien && thinks < 2 ? arena.Soldier : null;
                if (action.Actor == arena.Alien && ++thinks <= 2) (action.Type, action.Target) = (BattleActionType.Walk, new BattlePosition(4 - thinks, 10, 0));
            });
            var events = Of(End(arena, faction), BattleFaction.Hostile).ToList();
            ICampaignEvent cry = faction == BattleFaction.Player ? new BattleSoundHeard(new BattleSound(41, null)) : new UnitCried(arena.Alien.Id, new BattleSound(41, 4 - 10));
            Assert.Equal(Enumerable.Repeat(cry, heard), events.Where(static raised => raised is BattleSoundHeard or UnitCried));
            // It cries before it walks.
            if (heard != 0 && faction == BattleFaction.Hostile) Assert.True(events.FindIndex(static raised => raised is UnitCried) < events.FindIndex(static raised => raised is UnitStepped));
        }
    }

    /// <summary>Nor does any other sound of the turn that the AI plays tell where something is that the side does not see: the reference's camera is there, and the port's is not. Where a unit's shot lands that the side sees is heard from its place.</summary>
    [Fact]
    public void WhatIsNotSeenInTheAisTurnIsHeardFromNoPlace()
    {
        var (first, second, look) = (new BattleSound(5, 3), new BattleSound(6, 3), new BattleImpactLook(BattleImpactKind.Hit, 1, 10, 50));
        BattlePosition[] dark = [new(3 * 16 + 8, 3 * 16 + 8, 12), new(3 * 16 + 9, 3 * 16 + 8, 12)];
        var seen = new BattlePosition(12 * 16 + 8, 10 * 16 + 8, 12);
        foreach (var faction in new[] { BattleFaction.Player, BattleFaction.Hostile })
        {
            var arena = Alive(x: 4);
            var id = arena.Alien.Id;
            UnitFired Shot(params BattlePosition[] way) => new(id, 50, 51, BattleAimKind.Throw, way, 4) { Look = new(-1, "", 0, 0, -1, 0, 0, Reversed: false, Instant: false, CameraFollows: true), FireSound = first, LandingSound = second };
            ICampaignEvent[] raised =
            [
                new UnitWalkOpenedDoor(id, BattleDoorResult.Opened, 1, At(3, 3), 4) { Sound = first }, new UnitTurned(id, 2, 0, 4, BattleTurnStop.NoTurn, BattleDoorResult.Opened, 1, At(3, 3)) { Sound = first },
                new UnitCollapsed(id) { Sound = first }, new AttackLanded(id, 50, 51, dark[0], look, first), new UnitMeleeAttacked(id, 50, -1, dark[0], 0, true) { Look = look, Sound = first, HitSound = second },
                new UnitPsiAttacked(id, 50, id, BattleAimKind.Panic, true) { Voxel = dark[0], Look = look, Sound = first }, Shot(dark), Shot(dark[0], seen), Shot(seen, dark[0]),
                // The tile of a hit in sight is known.
                new AttackLanded(id, 50, 51, seen, look, first),
            ];
            var done = false;
            arena.Battle.AiDecider = new Decides((battle, _) =>
            {
                if (done) return;
                done = true;
                foreach (var one in raised) battle.Events.Add(one);
            });
            var sounds = new List<BattleSound?>();
            foreach (var told in End(arena, faction))
            {
                sounds.AddRange(told switch
                {
                    BattleSoundHeard heard => heard.Then is null ? [heard.Sound] : [heard.Sound, heard.Then],
                    UnitWalkOpenedDoor door => [door.Sound],
                    UnitTurned { Sound: not null } turned => [turned.Sound],
                    UnitCollapsed fallen => [fallen.Sound],
                    AttackLanded landed => [landed.Sound],
                    UnitMeleeAttacked blow => [blow.Sound, blow.HitSound],
                    UnitPsiAttacked psi => [psi.Sound],
                    UnitFired shot => [shot.FireSound, shot.LandingSound],
                    _ => Array.Empty<BattleSound?>(),
                });
            }
            var (one, other) = (first with { Across = null }, second with { Across = null });
            if (faction == BattleFaction.Player) Assert.Equal([one, one, one, one, one, other, one, one, other, one, second, one, other, first], sounds);
            // The side of the unit has its camera there, also when it does not see where the hits are.
            else Assert.Equal([first, first, first, first, first, second, first, first, second, first, second, first, second, first], sounds);
        }
    }

    /// <summary>ProjectileFlyBState and ExplosionBState in the AI's turn, of X-COM's own reaction and of an alien in sight: the camera is on the shooter or on what was seen of the flight, and the end out of sight is heard from its column.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void WhereASeenUnitsShotLandsOutOfSightIsHeardFromItsPlace(bool own, bool seen)
    {
        var (first, second, look) = (new BattleSound(5, 3), new BattleSound(6, 3), new BattleImpactLook(BattleImpactKind.Hit, 1, 10, 50));
        BattlePosition dark = new(3 * 16 + 8, 3 * 16 + 8, 12), lit = new(12 * 16 + 8, 10 * 16 + 8, 12);
        var arena = Alive(x: 4);
        var id = own ? arena.Soldier.Id : arena.Alien.Id;
        var done = false;
        arena.Battle.AiDecider = new Decides((battle, _) =>
        {
            if (done) return;
            done = true;
            battle.SetSpotted(arena.Alien, BattleFaction.Player, seen);
            battle.Events.Add(new UnitFired(id, 50, 51, BattleAimKind.Throw, [lit, dark], 4) { Look = new(-1, "", 0, 0, -1, 0, 0, Reversed: false, Instant: false, CameraFollows: true), FireSound = first, LandingSound = second });
            battle.Events.Add(new AttackLanded(id, 50, 51, dark, look, first));
            // What nobody did has no attacker to be seen.
            battle.Events.Add(new AttackLanded(-1, -1, -1, dark, look, first));
        });
        var told = End(arena);
        var shot = Assert.Single(told.OfType<UnitFired>());
        var known = own || seen;
        BattleSound Placed(BattleSound sound) => known ? sound : sound with { Across = null };
        Assert.Equal((known ? id : -1, 1, Placed(first), Placed(second)), (shot.UnitId, shot.Trajectory.Count, shot.FireSound!, shot.LandingSound!));
        BattleUnseenTime time = new(10, 50);
        Assert.Equal([new BattleSoundHeard(Placed(first)) { Time = time }, new BattleSoundHeard(first with { Across = null }) { Time = time }], told.OfType<BattleSoundHeard>());
    }

    [Fact]
    public void EachUnitThatChargesCriesOnceATurn()
    {
        var arena = Alive(more: static rules => Replaced(rules, Cries, Cries + "    aggroSound: [41, 42, 43, 44, 45, 46, 47, 48]\n"));
        Second(arena, 16, 12);
        arena.Battle.AiDecider = new Decides((_, action) => action.Actor.Charging = arena.Soldier);
        arena.Battle.Random = new SplitMix64RandomSource(7);
        var cries = Of(End(arena), BattleFaction.Hostile).OfType<UnitCried>().Select(static cried => cried.Sound).ToList();
        Assert.Equal([5, 4], cries.Select(static cry => cry.Across!.Value));
        Assert.All(cries, static cry => Assert.InRange(cry.Index, 41, 48));
    }

    [Theory]
    [InlineData("\n    hitSound: 13", 13)]
    [InlineData("", null)]
    public void AMedikitAndAMindProbeHaveTheItemsHitSound(string sound, int? index)
    {
        BattleSound? Expected(int? across) => index is { } played ? new BattleSound(played, across) : null;
        var (arena, kit, _) = BattleItemUseTests.Use(BattleItemUseTests.Kit + sound);
        Assert.Null(arena.Battle.UseItemAction(BattleResearchGate.Everything, arena.Soldier.Id, kit.Id, default));
        Assert.Null(arena.Battle.MedikitAction(BattleResearchGate.Everything, arena.Soldier.Id, kit.Id, BattleMedikitAction.Heal, 1));
        Assert.Equal(Expected(null), Assert.Single(arena.Battle.Events.Of<MedikitUsed>()).Sound);
        var (probing, probe, _) = BattleItemUseTests.Use(BattleItemUseTests.Probe + sound);
        Assert.Null(probing.Battle.UseItemAction(BattleResearchGate.Everything, probing.Soldier.Id, probe.Id, At(15, 10)));
        // It is heard from the target's tile.
        Assert.Equal(Expected(5), Assert.Single(probing.Battle.Events.Of<MindProbed>()).Sound);
        var (healer, _) = BattleAiPsiTests.Healer(extra: sound.Trim());
        healer.Alien.FatalWounds[BattleUnit.BodyPartRightArm] = 2;
        healer.Battle.Random = new ScriptedDraws(4);
        Assert.True(healer.Battle.MedikitThink(healer.Alien, BattleMedikitType.Heal));
        Assert.Equal(Expected(null), Assert.Single(healer.Battle.Events.Of<MedikitUsed>()).Sound);
    }

    [Theory]
    [InlineData("primeSound: 14\nunprimeSound: 15", 14, 15)]
    [InlineData("primeSound: -1", null, null)]
    public void PrimingAndUnprimingFromTheMenuHaveTheItemsOwnSounds(string sounds, int? prime, int? unprime)
    {
        BattleSound? Expected(int? index) => index is { } played ? new BattleSound(played, null) : null;
        var (arena, grenade) = BattleThrowingTests.Load(sounds + "\nunprimeActionName: STR_UNPRIME\ncostUnprime: {time: 5}");
        Assert.Equal(Expected(prime), arena.Campaign.Execute(new PrimeItem(arena.Soldier.Id, grenade.Id, 3)).Events.OfType<ItemPrimed>().Single().Sound);
        Assert.Equal(Expected(unprime), arena.Campaign.Execute(new UnprimeItem(arena.Soldier.Id, grenade.Id)).Events.OfType<ItemUnprimed>().Single().Sound);
        var skilled = BattleSkillTests.Open("  - type: SKILL_PRIME\n    targetMode: 4\n    battleType: 1\n    costUse: {time: 7}\n", gun: BattleSkillTests.Rifle + "\n" + sounds);
        Assert.Null(skilled.Arena.Battle.UseSkillAction(BattleResearchGate.Everything, skilled.Arena.Soldier.Id, "SKILL_PRIME", 5));
        Assert.Equal(Expected(prime), Assert.Single(skilled.Arena.Battle.Events.Of<ItemPrimed>()).Sound);
    }
}
