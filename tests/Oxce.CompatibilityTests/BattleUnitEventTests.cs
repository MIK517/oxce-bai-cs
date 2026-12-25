using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleSideFollower;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The units' events (ADR 0055, Phase 8 branch 3 S4b): their shown values, a spawned unit, one that wakes up, and the free turns. Every command and rule here is followed by the events alone for both
/// sides (<see cref="BattleSideFollower"/>), so each test also shows that nothing else was needed to reach the next view.
/// </summary>
public sealed class BattleUnitEventTests
{
    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    /// <summary>What a side was told of a unit, in order.</summary>
    private static BattleUnitView[] Told(IEnumerable<ICampaignEvent> events, BattleUnit unit, BattleFaction side = BattleFaction.Player) =>
        [.. events.OfType<BattleUnitsChanged>().Where(raised => raised.Side == side).SelectMany(static raised => raised.Units).Where(view => view.Id == unit.Id)];

    private static int Index(IReadOnlyList<ICampaignEvent> events, Func<ICampaignEvent, bool> which)
    {
        var index = events.ToList().FindIndex(raised => which(raised));
        Assert.True(index >= 0, "The event is not there: " + string.Join(' ', events.Select(static raised => raised.GetType().Name)));
        return index;
    }

    /// <summary>The first event that tells the side another value of the unit.</summary>
    private static int FirstValue(IReadOnlyList<ICampaignEvent> events, BattleUnit unit, BattleFaction side = BattleFaction.Player) =>
        Index(events, raised => raised is BattleUnitsChanged changed && changed.Side == side && changed.Units.Any(view => view.Id == unit.Id));

    /// <summary>The act is told, and no value of the unit (or of anyone, for null) before it.</summary>
    private static void ActFirst<T>(IReadOnlyList<ICampaignEvent> events, BattleUnit unit, BattleFaction side = BattleFaction.Player) where T : ICampaignEvent =>
        Assert.True(Index(events, static raised => raised is T) < FirstValue(events, unit, side), $"{typeof(T).Name} comes after its values: " + string.Join(' ', events.Select(static raised => raised.GetType().Name)));

    [Fact]
    public void EachStepIsToldBeforeTheTimeUnitsAndEnergyItCost()
    {
        var arena = Shared(Flat());
        var events = Follow(arena, new WalkUnit(arena.Soldier.Id, At(10, 13), IgnoreSpottedEnemies: true));
        var steps = events.OfType<UnitStepped>().ToArray();
        Assert.Equal(3, steps.Length);
        // The numbers after each step are the ones before it less its cost, right behind it.
        var values = events.Select((raised, index) => (raised, index)).Where(static entry => entry.raised is UnitStepped)
            .Select(entry => Told(events.Skip(entry.index + 1).Take(3), arena.Soldier)[0].Values!).ToArray();
        for (var step = 1; step < steps.Length; step++)
            Assert.Equal((values[step - 1].TimeUnits - steps[step].TimeUnitsSpent, values[step - 1].Energy - steps[step].EnergySpent), (values[step].TimeUnits, values[step].Energy));
        Assert.Equal((arena.Soldier.TimeUnits, arena.Soldier.Energy), (values[^1].TimeUnits, values[^1].Energy));
        var first = Index(events, static raised => raised is UnitStepped);
        Assert.All(Told(events.Take(first), arena.Soldier), view => Assert.Equal(values[0].TimeUnits + steps[0].TimeUnitsSpent, view.Values!.TimeUnits));
        // The alien's side sees the soldier and not its numbers: it is told of the two turns to the south alone.
        Assert.Equal([3, 4], Told(events, arena.Soldier, BattleFaction.Hostile).Select(static view => view.Direction));
        Assert.All(Told(events, arena.Soldier, BattleFaction.Hostile), static view => Assert.Equal((null, null, null), (view.Values, view.Rank, view.DarkViewDistance)));
    }

    [Fact]
    public void AKneelATurnAndAWalksPaidTurnAreToldBeforeWhatTheyCost()
    {
        var arena = Shared(Flat());
        ActFirst<UnitKneeled>(Follow(arena, new KneelUnit(arena.Soldier.Id)), arena.Soldier);
        ActFirst<UnitTurned>(Follow(arena, new TurnUnit(arena.Soldier.Id, At(10, 15))), arena.Soldier);
        // A walk's own kneel.
        ActFirst<UnitKneeled>(Follow(arena, new WalkUnit(arena.Soldier.Id, At(10, 11), IgnoreSpottedEnemies: true)), arena.Soldier);
        // The AI's turn and its kneel.
        arena.Alien.TimeUnits = 60;
        var ai = Follow(arena, battle => battle.AiTurn(arena.Alien, At(15, 15), BattleActionType.SnapShot, kneel: true));
        ActFirst<UnitTurned>(ai, arena.Alien, BattleFaction.Hostile);
        var kneel = Index(ai, static raised => raised is UnitKneeled);
        Assert.Equal(arena.Alien.TimeUnits, Told(ai.Skip(kneel), arena.Alien, BattleFaction.Hostile)[^1].Values!.TimeUnits);
        Assert.Equal(arena.Alien.TimeUnits + ((UnitKneeled)ai[kneel]).TimeUnitsSpent, Told(ai.Take(kneel), arena.Alien, BattleFaction.Hostile)[^1].Values!.TimeUnits);

        // An armor that pays for the turn before the first step.
        var paying = Shared(Flat(edit: static rules => Replaced(rules, "  - type: SUIT\n", "  - type: SUIT\n    turnBeforeFirstStep: true\n")));
        var walk = Follow(paying, new WalkUnit(paying.Soldier.Id, At(10, 12), IgnoreSpottedEnemies: true));
        Assert.True(walk.OfType<UnitWalkTurned>().First().TimeUnitsSpent > 0);
        ActFirst<UnitWalkTurned>(walk, paying.Soldier);
    }

    [Fact]
    public void AShotIsToldBeforeItsCostAndAHitBeforeWhatItTookOfTheVictimsSideAlone()
    {
        var (arena, gun, _) = BattleShootingTests.Load();
        Shared(arena);
        var events = Follow(arena, new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, Target: At(15, 10)));
        ActFirst<UnitFired>(events, arena.Soldier);
        var hit = Assert.Single(events.OfType<UnitHit>());
        Assert.True(hit.HealthLost > 0);
        ActFirst<UnitHit>(events, arena.Alien, BattleFaction.Hostile);
        Assert.Equal(arena.Alien.Health, Told(events, arena.Alien, BattleFaction.Hostile)[^1].Values!.Health);
        // The shooter's side is not told the victim's numbers.
        Assert.All(Told(events, arena.Alien), static view => Assert.Null(view.Values));
    }

    [Fact]
    public void AMeleeAttackAndAPsiAttackAreToldBeforeTheirCost()
    {
        var melee = Shared(BattleMeleeTests.Arm());
        var gun = Shot(melee).Gun;
        var struck = Follow(melee, new Attack(melee.Soldier.Id, gun.Id, BattleAimKind.Hit));
        ActFirst<UnitMeleeAttacked>(struck, melee.Soldier);

        var (psi, amp) = BattlePsiTests.Psi();
        Shared(psi);
        psi.See();
        var controlled = Follow(psi, new Attack(psi.Soldier.Id, amp.Id, BattleAimKind.MindControl, Target: At(15, 10)));
        ActFirst<UnitPsiAttacked>(controlled, psi.Soldier);
        // The alien is X-COM's now: its new side is told its numbers, and its old one loses it (it has nobody left who sees it).
        Assert.Equal(BattleFaction.Player, psi.Alien.Faction);
        ActFirst<UnitMindControlled>(controlled, psi.Alien);
        Assert.Equal((BattleFaction.Player, 0, psi.Alien.TimeUnits), Told(controlled, psi.Alien)[^1] is var now ? (now.Faction, now.ControllerSlot, now.Values!.TimeUnits) : default);
        Assert.Contains(controlled, raised => raised is BattleSightChanged { Side: BattleFaction.Hostile } sight && sight.HiddenUnitIds.Contains(psi.Alien.Id));
    }

    [Fact]
    public void AMedikitsUseIsToldBeforeItsCostAndTheWokenUnitBeforeItsValues()
    {
        var (arena, kit, buddy) = BattleItemUseTests.Use(item: BattleItemUseTests.Kit + "\n    medikitType: 2");
        Shared(arena);
        var events = Follow(arena, new Attack(arena.Soldier.Id, kit.Id, BattleAimKind.Use));
        ActFirst<MedikitUsed>(events, arena.Soldier);
        var woke = Assert.Single(events.OfType<UnitRevived>());
        Assert.Equal((buddy.Id, buddy.Position!.Value, buddy.Direction), (woke.UnitId, woke.Position, woke.Direction));
        Assert.NotEqual(arena.Soldier.Position, woke.Position);
        var at = Index(events, static raised => raised is UnitRevived);
        Assert.True(Index(events, static raised => raised is MedikitUsed) < at);
        // It is on its feet after the event. (This unit has no body item: BattleItemEventTests has one.)
        Assert.All(Told(events.Take(at), buddy), static view => Assert.True(view.IsOut));
        Assert.False(Told(events.Skip(at), buddy)[^1].IsOut);
    }

    [Fact]
    public void AScanAMindProbeAndAFailedCloseQuartersCheckAreToldBeforeTheirCost()
    {
        var (arena, scanner, _) = BattleItemUseTests.Use(item: BattleItemUseTests.Scanner, lying: false);
        Shared(arena);
        ActFirst<ItemScanned>(Follow(arena, new Attack(arena.Soldier.Id, scanner.Id, BattleAimKind.Use)), arena.Soldier);
        var (probing, probe, _) = BattleItemUseTests.Use(item: BattleItemUseTests.Probe);
        Shared(probing);
        ActFirst<MindProbed>(Follow(probing, new Attack(probing.Soldier.Id, probe.Id, BattleAimKind.Use, Target: probing.Alien.Position!.Value)), probing.Soldier);

        // The neighbour pays for the check it won.
        var (close, gun, _) = BattleShootingTests.Load(global: BattleShootingTests.CloseQuarters, distance: 1);
        Shared(close);
        var events = Follow(close, battle =>
        {
            battle.Random = new ScriptedDraws(0, 99, 3);
            Assert.Null(BattleShootingTests.Fire(close, gun, x: 11));
        });
        Assert.Equal(48, close.Alien.TimeUnits);
        ActFirst<UnitCloseQuartersFailed>(events, close.Alien, BattleFaction.Hostile);
    }

    [Fact]
    public void WhatFireDoesToAUnitAtTheTurnsEndIsToldBeforeWhatItTook()
    {
        var arena = Shared(Duel());
        arena.Soldier.FireMaxHit = 10;
        var events = Follow(arena, battle =>
        {
            battle.Random = new ScriptedDraws(DrawsOf(0, 60));
            battle.CalculateEnvironmentDamage(arena.Soldier);
        });
        Assert.True(arena.Soldier.Health < 100);
        ActFirst<UnitHit>(events, arena.Soldier);

        // The fire that catches at a turn's end is told before the flames. (The hit's own draws are 0, so that it does not light the unit: the one after its chance does.)
        var alight = Shared(Duel());
        alight.See();
        alight.Alien.FireMaxHit = 10;
        var draws = new ScriptedDraws([.. DrawsOf(0, 6), 5]);
        var caught = Follow(alight, battle =>
        {
            battle.Random = draws;
            battle.CalculateEnvironmentDamage(alight.Alien);
        });
        Assert.Equal((0, 5, 5), draws.Calls[^1]);
        Assert.Equal((7, 5), (draws.Calls.Count, alight.Alien.Fire));
        var ignited = Index(caught, static raised => raised is UnitIgnited);
        foreach (var side in new[] { BattleFaction.Player, BattleFaction.Hostile })
        {
            Assert.All(Told(caught.Take(ignited), alight.Alien, side), static view => Assert.Equal(0, view.Fire));
            Assert.Equal(5, Told(caught.Skip(ignited), alight.Alien, side)[^1].Fire);
        }
    }

    [Fact]
    public void TheAisMedikitIsToldBeforeItsCostAndWhatItHealed()
    {
        var (arena, _) = BattleAiPsiTests.Healer();
        Shared(arena);
        arena.Alien.SetFatalWounds(BattleUnit.BodyPartRightArm, 2);
        var events = Follow(arena, battle =>
        {
            battle.Random = new ScriptedDraws(4);
            Assert.True(battle.MedikitThink(arena.Alien, BattleMedikitType.Heal));
        });
        ActFirst<MedikitUsed>(events, arena.Alien, BattleFaction.Hostile);
        var values = Told(events, arena.Alien, BattleFaction.Hostile)[^1].Values!;
        Assert.Equal((47, 1), (values.TimeUnits, values.FatalWounds[BattleUnit.BodyPartRightArm]));
    }

    [Fact]
    public void AUnitInAnAlwaysVisibleArmorIsInXcomsViewsUnspottedAndFollowedThere()
    {
        var arena = Shared(Duel(alienExtra: "    alwaysVisible: true\n"));
        var alien = arena.Alien;
        arena.Soldier.SetDirection(6);
        arena.See();
        Assert.False(alien.IsSpottedBy(BattleFaction.Player));
        bool InOverview(BattleFaction side) => arena.Battle.Overview(new BattleViewer(side)).Units.Any(unit => unit.Id == alien.Id);
        bool OnItsTile(BattleFaction side) => arena.Battle.LevelView(new BattleViewer(side), 0)!.Tiles.Any(tile => tile.UnitId == alien.Id && tile.Position == alien.Position);
        Assert.Equal((true, true), (InOverview(BattleFaction.Player), OnItsTile(BattleFaction.Player)));
        Assert.Equal((false, false), (InOverview(BattleFaction.Neutral), OnItsTile(BattleFaction.Neutral)));

        // The spotter's key knows it, and finds that nobody sees it.
        Assert.Equal("battle.selection-no-spotter", ((CampaignActionBlocked)arena.Campaign.Execute(new SelectSpotter(arena.Soldier.Id, alien.Id)).Events[0]).Code);
        Assert.Equal([alien.Id], arena.Battle.UnitInfo(BattleViewer.LocalPlayer, arena.Soldier.Id)!.VisibleUnitIds);
        // The aliens' own side lists what it spotted, and not itself.
        Assert.DoesNotContain(alien.Id, arena.Battle.UnitInfo(new BattleViewer(BattleFaction.Hostile), alien.Id)!.VisibleUnitIds);

        // Its turn and its flames are followed by the events, and it stays unspotted.
        var events = Follow(arena, battle =>
        {
            battle.AiTurn(alien, At(15, 15), BattleActionType.SnapShot, kneel: false);
            alien.Fire = 3;
        });
        Assert.False(alien.IsSpottedBy(BattleFaction.Player));
        Assert.Contains(FilterFor(arena, BattleFaction.Player, events), raised => raised is UnitTurned turned && turned.UnitId == alien.Id);
        Assert.Equal((3, true), Told(events, alien)[^1] is var now ? (now.Fire, now.Values is null) : default);

        // The place of a body it carries is its own.
        var victim = new BattleUnit(901, BattleFaction.Player, BattleController.Ai)
        {
            Stats = arena.Soldier.Stats,
            ArmorId = arena.Soldier.ArmorId,
            UnitType = arena.Soldier.UnitType,
            Health = 100,
            Status = BattleUnitStatus.Unconscious,
        };
        arena.Battle.AddUnit(victim);
        arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "CORPSE") { CorpseUnitId = victim.Id, OwnerUnitId = alien.Id, Slot = "STR_BACK_PACK" });
        Assert.Equal(alien.Position, arena.Battle.Overview(new BattleViewer(BattleFaction.Player)).Units.Single(unit => unit.Id == victim.Id).Whereabouts);
    }

    private static int[] DrawsOf(int value, int count) => [.. Enumerable.Repeat(value, count)];

    [Fact]
    public void AReinforcementIsToldToItsSideBeforeTheSightOfIt()
    {
        var arena = Shared(BattleReinforcementTests.Open(BattleReinforcementTests.Wave(BattleReinforcementTests.Aliens(2))));
        var before = arena.Battle.Units.Count;
        arena.Battle.Side = BattleFaction.Hostile;
        var events = Follow(arena, battle =>
        {
            battle.Random = new ScriptedDraws(0, 0, 1, 4, 3, 5, 3, 0, 1, 0, 1, 1, 6, 0);
            battle.RunReinforcements((int)arena.Campaign.Difficulty);
        });
        var added = arena.Battle.Units.Skip(before).ToArray();
        Assert.Equal(added.Select(static unit => new UnitSpawned(unit.Id, unit.Position!.Value, unit.Direction)), events.OfType<UnitSpawned>());
        foreach (var unit in added)
            Assert.True(Index(events, raised => raised is UnitSpawned spawned && spawned.UnitId == unit.Id) <
                Index(events, raised => raised is BattleSightChanged { Side: BattleFaction.Hostile } sight && sight.ShownUnits.Any(view => view.Id == unit.Id)));
    }

    [Fact]
    public void ADeathIsToldBeforeTheMoraleThatGoesWithItAndAStunLikewise()
    {
        var arena = Duel();
        Shared(arena);
        arena.Soldier.Morale = 50;
        arena.See();
        var (attack, _, _) = Shot(arena);
        var died = Follow(arena, battle =>
        {
            arena.Alien.Health = 0;
            battle.CheckForCasualties(null, attack);
        });
        Assert.True(arena.Soldier.Morale > 50);
        ActFirst<UnitDied>(died, arena.Soldier);
        Assert.True(Told(died, arena.Alien)[^1].IsOut);

        var stunned = Shared(Duel(global: "stunningImprovesMorale: true"));
        stunned.Soldier.Morale = 50;
        stunned.See();
        (attack, _, _) = Shot(stunned);
        var fell = Follow(stunned, battle =>
        {
            stunned.Alien.StunLevel = 150;
            battle.CheckForCasualties(null, attack);
        });
        Assert.Equal(80, stunned.Soldier.Morale);
        ActFirst<UnitKnockedOut>(fell, stunned.Soldier);
    }

    [Fact]
    public void AFireIsToldBeforeTheFlamesThatEveryoneSees()
    {
        var arena = Shared(Duel());
        arena.See();
        var type = Plain with { ResistType = 2, FireThreshold = 0 };
        arena.Battle.Random = new ScriptedDraws(5);
        var events = Follow(arena, battle =>
        {
            battle.Random = new ScriptedDraws(5);
            battle.DamageUnit(arena.Alien, Front, 10, type, default);
        });
        Assert.Equal(5, arena.Alien.Fire);
        ActFirst<UnitIgnited>(events, arena.Alien);
        // The other side sees the flames, not the numbers; the unit's own has both.
        Assert.Equal((5, true), Told(events, arena.Alien)[^1] is var seen ? (seen.Fire, seen.Values is null) : default);
        Assert.Equal((5, arena.Alien.Health), Told(events, arena.Alien, BattleFaction.Hostile)[^1] is var own ? (own.Fire, own.Values!.Health) : default);
    }

    [Fact]
    public void WhatAUnitHoldsIsShownToWhoSeesItWithoutItsRounds()
    {
        var arena = Shared(Duel());
        var (_, gun, clip) = Shot(arena, arena.Alien);
        arena.See();
        var view = arena.Battle.Overview(new BattleViewer(BattleFaction.Player)).Units.Single(unit => unit.Id == arena.Alien.Id);
        Assert.Equal((new BattleHeldItemView(gun.Id, "GUN"), null, null), (view.RightHand, view.LeftHand, view.Values));
        // A spent round is the holder's own side's; a changed hand is told to both, and the item itself stays out of the other side's.
        Assert.Empty(Told(Follow(arena, _ => clip.AmmoQuantity--), arena.Alien));
        var moved = Follow(arena, _ => gun.Slot = "STR_LEFT_HAND");
        Assert.Equal((null, new BattleHeldItemView(gun.Id, "GUN")), Assert.Single(Told(moved, arena.Alien)) is var now ? (now.RightHand, now.LeftHand) : default);
        Assert.Single(Told(moved, arena.Alien, BattleFaction.Hostile));
        Assert.DoesNotContain(moved, static raised => raised is BattleItemsChanged { Side: BattleFaction.Player });
        // Its drop empties the hand.
        var dropped = Follow(arena, battle => battle.ItemDrop(At(15, 10), gun, updateLight: false));
        Assert.Null(Told(dropped, arena.Alien)[^1].LeftHand);
    }

    [Fact]
    public void EveryShownValueIsToldAndOneWrittenBackIsNot()
    {
        var arena = Shared(Duel());
        var unit = arena.Soldier;
        (Action Write, Func<BattleUnitValues, int> Read, int Now)[] writes =
        [
            (() => unit.TimeUnits = 7, static values => values.TimeUnits, 7), (() => unit.Energy = 8, static values => values.Energy, 8), (() => unit.Health = 9, static values => values.Health, 9),
            (() => unit.StunLevel = 3, static values => values.Stun, 3), (() => unit.Morale = 11, static values => values.Morale, 11), (() => unit.Mana = 12, static values => values.Mana, 12),
            (() => unit.SetFatalWounds(BattleUnit.BodyPartLeftArm, 2), static values => values.FatalWounds[BattleUnit.BodyPartLeftArm], 2),
            (() => unit.SetCurrentArmor(BattleUnit.SideRear, 4), static values => values.Armor[BattleUnit.SideRear], 4),
        ];
        foreach (var (write, read, now) in writes) Assert.Equal(now, read(Assert.Single(Told(Follow(arena, _ => write()), unit)).Values!));
        Assert.Empty(Follow(arena, _ =>
        {
            unit.TimeUnits = 50;
            unit.TimeUnits = 7;
        }));
        // Several writes between two events are one event.
        Assert.Single(Follow(arena, _ =>
        {
            unit.TimeUnits = 20;
            unit.Morale = 30;
            arena.Alien.Morale = 31;
        }).OfType<BattleUnitsChanged>(), static raised => raised.Side == BattleFaction.Player);
    }

    [Fact]
    public void AScriptsWritesOfArmorAndWoundsAreToldLikeTheRules()
    {
        const string Script = "    scripts:\n      damageUnit: |\n        unit.setArmor 1 3;\n        unit.addFatalwounds 2 4;\n        return to_health to_armor to_stun to_time to_energy to_morale to_wound to_transform to_mana;\n";
        var arena = Shared(Duel(alienExtra: Script));
        var events = Follow(arena, battle => battle.DamageUnit(arena.Alien, Front, 10, Plain, default));
        var values = Told(events, arena.Alien, BattleFaction.Hostile)[^1].Values!;
        Assert.Equal((arena.Alien.CurrentArmor[1], arena.Alien.FatalWounds[2]), (values.Armor[1], values.FatalWounds[2]));
        Assert.Equal(4, values.FatalWounds[2]);
    }

    [Fact]
    public void ANewTurnsRecoveryIsToldBeforeTheSideThatItStarts()
    {
        var arena = Shared(Duel());
        arena.Soldier.TimeUnits = 0;
        arena.Soldier.StunLevel = 5;
        arena.Soldier.SetFatalWounds(BattleUnit.BodyPartTorso, 1);
        for (var turn = 0; arena.Battle.Side != BattleFaction.Player || turn == 0; turn++)
        {
            Assert.True(turn < 5);
            var unit = arena.Battle.Side == BattleFaction.Player ? arena.Soldier : arena.Alien;
            var events = Follow(arena, new EndTurn(unit.Id));
            if (arena.Battle.Side != BattleFaction.Player) continue;
            var values = Told(events, arena.Soldier)[^1].Values!;
            Assert.Equal((arena.Soldier.TimeUnits, arena.Soldier.StunLevel, arena.Soldier.Health), (values.TimeUnits, values.Stun, values.Health));
            Assert.True(values.TimeUnits > 0 && values.Stun < 5 && values.Health < 100, values.ToString());
            Assert.True(FirstValue(events, arena.Soldier) < Index(events, static raised => raised is BattleSideChanged { Side: BattleFaction.Player }));
        }
    }

    [Fact]
    public void AZombieIsSpawnedWhereItsVictimStoodBeforeItIsSeenAndTheConversionSumsItUp()
    {
        var arena = Shared(Duel());
        arena.See();
        (arena.Alien.SpawnUnit, arena.Alien.Respawn) = ("ALIEN", true);
        var facing = arena.Alien.Direction;
        var events = Follow(arena, static battle => battle.ConvertInfected());
        var created = arena.Battle.Units[^1];
        Assert.Equal(new UnitSpawned(created.Id, At(15, 10), facing), Assert.Single(events.OfType<UnitSpawned>()));
        var spawned = Index(events, static raised => raised is UnitSpawned);
        Assert.True(spawned < Index(events, raised => raised is BattleSightChanged sight && sight.ShownUnits.Any(unit => unit.Id == created.Id)));
        Assert.True(spawned < Index(events, static raised => raised is UnitConverted));
        // X-COM saw the victim, so it sees the zombie; one that turns out of sight is told to its own side alone.
        Assert.Contains(FilterFor(arena, BattleFaction.Player, events), static raised => raised is UnitSpawned);
        var hidden = Shared(Duel());
        (hidden.Alien.SpawnUnit, hidden.Alien.Respawn) = ("ALIEN", true);
        var unseen = Follow(hidden, battle =>
        {
            battle.SetSpotted(hidden.Alien, BattleFaction.Player, false);
            hidden.Soldier.SetDirection(6);
            battle.Field.RecalculateFov();
            battle.ConvertInfected();
        });
        Assert.DoesNotContain(FilterFor(hidden, BattleFaction.Player, unseen), static raised => raised is UnitSpawned);
        Assert.Contains(FilterFor(hidden, BattleFaction.Hostile, unseen), static raised => raised is UnitSpawned);
    }

    private static IReadOnlyList<ICampaignEvent> FilterFor(Arena arena, BattleFaction side, IReadOnlyList<ICampaignEvent> events) =>
        ((ICampaignQueryProvider)arena.Campaign).GetQuery<IBattleHostQueries>()!.FilterEvents(events, () => new BattleViewer(side));

    [Fact]
    public void AnItemsSpawnedUnitIsToldWithItsPlaceAndDirection()
    {
        var arena = Shared(Duel(grenade: "spawnUnit: ALIEN\nspawnUnitFaction: 1\nspawnUnitChance: 100"));
        var grenade = new BattleItem(arena.Battle.TakeItemId(), "GRENADE");
        arena.Battle.AddItem(grenade);
        var events = Follow(arena, battle =>
        {
            battle.Random = new ScriptedDraws(0, 5);
            Assert.True(battle.SpawnNewUnit(new BattleAttack(BattleActionType.None, null, grenade, grenade), At(12, 12)));
        });
        var created = arena.Battle.Units[^1];
        Assert.Equal(new UnitSpawned(created.Id, created.Position!.Value, created.Direction), Assert.Single(events.OfType<UnitSpawned>()));
        Assert.True(Index(events, static raised => raised is UnitSpawned) < Index(events, raised => raised is BattleSightChanged sight && sight.ShownUnits.Any(unit => unit.Id == created.Id)));
    }

    [Fact]
    public void AReactorsAndABerserkUnitsFreeTurnsAreToldWithNoCost()
    {
        var arena = Shared(BattleReactionFireTests.Make());
        // The alien looks north-west and still has the soldier in sight; it turns to it before it shoots.
        arena.Alien.SetDirection(7);
        arena.See();
        var events = Follow(arena, new KneelUnit(arena.Soldier.Id));
        Assert.Equal(6, arena.Alien.Direction);
        var turned = Index(events, static raised => raised is UnitTurned);
        Assert.Equal(new UnitTurned(arena.Alien.Id, 6, 1, 0, BattleTurnStop.Arrived) { AtOnce = true }, events[turned]);
        Assert.True(turned < Index(events, raised => raised is UnitFired fired && fired.UnitId == arena.Alien.Id));
        // The turn is told before what it changed of the unit.
        Assert.True(turned < Index(events, raised => raised is BattleUnitsChanged changed && changed.Units.Any(unit => unit.Id == arena.Alien.Id && unit.Direction == 6)));
        // It turned once: the reactions behind the first find it facing the soldier.
        Assert.Single(events.OfType<UnitTurned>());

        // A reactor with a turret turns that alone, and its direction is the one told.
        var turret = Shared(BattleReactionFireTests.Make());
        turret.Alien.TurretType = 2;
        turret.Alien.SetDirection(6);
        turret.Alien.DirectionTurret = 7;
        turret.See();
        var aimed = Follow(turret, new KneelUnit(turret.Soldier.Id));
        Assert.Equal((6, 6), (turret.Alien.Direction, turret.Alien.DirectionTurret));
        Assert.Equal(new UnitTurned(turret.Alien.Id, 6, 1, 0, BattleTurnStop.Arrived) { Turret = true, AtOnce = true }, Assert.Single(aimed.OfType<UnitTurned>()));
        Assert.True(Index(aimed, static raised => raised is UnitTurned) < Index(aimed, raised => raised is UnitFired fired && fired.UnitId == turret.Alien.Id));

        var berserk = Shared(BattlePanicTests.Make(gun: "tuSnap: 20\naccuracySnap: 100"));
        BattlePanicTests.Arm(berserk);
        berserk.Forget();
        var from = berserk.Soldier.Direction;
        var raging = Follow(berserk, battle =>
        {
            berserk.Soldier.Status = BattleUnitStatus.Berserk;
            battle.Random = new ScriptedDraws(60, -6, 0);
            Assert.True(battle.HandlePanickingUnit(berserk.Soldier));
        });
        Assert.Equal((2, 6), (from, berserk.Soldier.Direction));
        var turn = Index(raging, static raised => raised is UnitTurned);
        Assert.Equal(new UnitTurned(berserk.Soldier.Id, 6, 4, 0, BattleTurnStop.Arrived), raging[turn]);
        Assert.True(Index(raging, static raised => raised is UnitPanicked) < turn && turn < Index(raging, static raised => raised is UnitFired));
        // It paid for the turn beforehand, which is told after it all the same.
        ActFirst<UnitTurned>(raging, berserk.Soldier);
        // What it saw on the way round follows.
        Assert.True(turn < Index(raging, static raised => raised is BattleSightChanged { Side: BattleFaction.Player }));
    }

    [Fact]
    public void ATileThatIsShownForTheUnitOnItAloneIsToldWholeWhenTheUnitComesAndGoesWithIt()
    {
        var arena = Shared(Flat(shade: 6));
        // Nothing lies or stands at (10, 12), and there is no floor: a flyer crosses it.
        arena.Soldier.MovementType = BattleState.MovementTypeFly;
        for (var y = 11; y < 14; y++)
            for (var part = BattleTilePart.Floor; part <= BattleTilePart.ObjectPart; part++) arena.Clear(10, y, 0, part);
        arena.See();
        var events = Follow(arena, new WalkUnit(arena.Soldier.Id, At(10, 12), IgnoreSpottedEnemies: true));
        Assert.Equal(At(10, 12), arena.Soldier.Position);
        var tiles = events.OfType<BattleSightChanged>().Where(static sight => sight.Side == BattleFaction.Player).SelectMany(static sight => sight.Tiles).Where(tile => tile.Position == At(10, 12)).ToArray();
        Assert.Equal((arena.Soldier.Id, 0), (tiles[^1].UnitId, tiles[^1].Parts.Count));
        // A unit that is seen from now on brings its tile too, and one that is lost takes it.
        arena.Clear(15, 10, 0, BattleTilePart.Floor);
        Follow(arena, battle => battle.SetSpotted(arena.Alien, BattleFaction.Player, false));
        var found = Follow(arena, battle => battle.SetSpotted(arena.Alien, BattleFaction.Player, true));
        Assert.Equal(arena.Alien.Id, Assert.Single(Assert.Single(found.OfType<BattleSightChanged>()).Tiles, static tile => tile.Position == At(15, 10)).UnitId);
    }
}
