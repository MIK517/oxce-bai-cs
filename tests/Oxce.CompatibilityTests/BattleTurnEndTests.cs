using Oxce.Formats.Terrain;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleDamageTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleStartTests;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleTestTerrain;
using static Oxce.CompatibilityTests.BattleThrowingTests;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S9: the end of a side's turn (<c>BattlescapeGame::endTurn</c>, <c>SavedBattleGame::endTurn</c>, <c>SavedBattleGame::prepareNewTurn</c>'s
/// fire, smoke and environment damage, <c>BattlescapeGame::tallyUnits</c> with <c>isSurrendering</c> and the end check) on the flat arena of the throwing tests: the soldier
/// (right hand: a GRENADE of power 80) at (10, 10) and the alien five tiles east. The start of a unit's turn is S10's, so these tests call
/// <see cref="BattleState.EndTurn"/> directly where the refusal would stop it.
/// </summary>
public sealed class BattleTurnEndTests
{
    private const string TerrainKey = "TERRAIN/TESTSET.MCD";

    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    private static void Prime(Arena arena, BattleItem item, int turns) => item.SetFuseTimer(turns, arena.Rules.BattleItem(item.ItemType));

    /// <summary>A grenade lying on the tile, thrown by the soldier (its previous owner), primed to the fuse.</summary>
    private static BattleItem OnTheGround(Arena arena, int x, int y, int turns)
    {
        var grenade = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { PreviousOwnerUnitId = arena.Soldier.Id };
        arena.Battle.AddItemOnTile(grenade, At(x, y));
        Prime(arena, grenade, turns);
        return grenade;
    }

    /// <summary>A wall between the soldier and the alien, so the field of view that closes a turn spots nobody.</summary>
    private static void Blind(Arena arena)
    {
        arena.Put(12, 10, 0, BattleTilePart.ObjectPart, Wall);
        arena.See();
        foreach (var unit in arena.Battle.Units)
        {
            Array.Fill(unit.TurnsSinceSpotted, (byte)255);
            Array.Fill(unit.TurnsSinceSeenBy, 255);
        }
    }

    /// <summary>A hostile unit of the alien's kind on a tile (an extra alien for the tally).</summary>
    private static BattleUnit Extra(Arena arena, int id, int x, int y)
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
        return unit;
    }

    private static void SetDepth(BattleState battle, int depth) => battle.Depth = depth;

    private static BattleTurnEnd End(Arena arena, BattleFaction? side = null)
    {
        if (side is { } faction) arena.Battle.Side = faction;
        arena.Battle.Events.Drain();
        return arena.Battle.EndTurn();
    }

    /// <summary>The terrain with one more floor record, an end point of the exit area (special tile type 13), and its record number.</summary>
    private static int ExitFloor()
    {
        var files = new Dictionary<string, byte[]>();
        Terrain(files);
        return files[TerrainKey].Length / McdTerrainCodec.RecordSize;
    }

    private static void WithExitFloor(Dictionary<string, byte[]> files)
    {
        Terrain(files);
        files[TerrainKey] = [.. files[TerrainKey], .. Record((39, 4), (40, 4), (41, 4), (59, 13))];
    }

    // ---- the timed items ----

    [Fact]
    public void AGrenadeOnTheGroundWhoseFuseRanOutExplodesWithItsPreviousOwnerAsTheAttacker()
    {
        var (arena, _) = Load();
        var grenade = OnTheGround(arena, 15, 10, 0);
        var end = End(arena);
        var blast = Assert.Single(arena.Battle.Events.Of<BattleExploded>());
        Assert.Equal((new BattlePosition(15 * 16 + 8, 10 * 16 + 8, 0), 80, false), (blast.Center, blast.Power, blast.Terrain));
        // The soldier threw it, so the soldier is the attacker of the hit on the alien standing there.
        var hit = Assert.Single(arena.Battle.Events.Of<UnitHit>(), hit => hit.UnitId == arena.Alien.Id);
        Assert.Equal(arena.Soldier.Id, hit.AttackerId);
        Assert.True(arena.Alien.Health < 100 || arena.Alien.Status == BattleUnitStatus.Dead);
        Assert.DoesNotContain(grenade, arena.Battle.Items);
        Assert.Equal((BattleFaction.Hostile, 1), (end.Side, end.Turn));
        Assert.Equal(new BattleSideChanged(arena.Battle.Turn, BattleFaction.Hostile), arena.Battle.Events.Of<BattleSideChanged>().Single());
    }

    [Fact]
    public void AGrenadeInAnInventoryExplodesAtItsCarrierPerExplodeInventory()
    {
        // 0: never; 1: not in a hand; 2: wherever it is carried. The explosion is at the carrier's tile, at half its height, with the carrier as the attacker.
        foreach (var (setting, slot, explodes) in new[]
        {
            (0, "STR_BACKPACK", false), (1, "STR_RIGHT_HAND", false), (1, "STR_BACKPACK", true), (2, "STR_RIGHT_HAND", true),
        })
        {
            var (arena, grenade) = Load($"explodeInventory: {setting}");
            grenade.Slot = slot;
            Prime(arena, grenade, 0);
            End(arena);
            var blasts = arena.Battle.Events.Of<BattleExploded>();
            if (!explodes)
            {
                Assert.Empty(blasts);
                Assert.Contains(grenade, arena.Battle.Items);
                continue;
            }
            Assert.Equal(new BattlePosition(10 * 16 + 8, 10 * 16 + 8, 11), Assert.Single(blasts).Center);
            Assert.DoesNotContain(grenade, arena.Battle.Items);
            Assert.Equal(arena.Soldier.Id, Assert.Single(arena.Battle.Events.Of<UnitHit>(), hit => hit.UnitId == arena.Soldier.Id).AttackerId);
        }
    }

    [Fact]
    public void TheNeutralSidesEndLeavesTheFusesAlone()
    {
        var (arena, _) = Load();
        var due = OnTheGround(arena, 15, 10, 0);
        var running = OnTheGround(arena, 16, 10, 2);
        var end = End(arena, BattleFaction.Neutral);
        Assert.Empty(arena.Battle.Events.Of<BattleExploded>());
        Assert.Equal((0, 2), (due.FuseTimer, running.FuseTimer));
        Assert.Equal((BattleFaction.Player, 2), (end.Side, end.Turn));
    }

    [Fact]
    public void AFuseBurnsDownATurnAtTheEndOfASideAndTheGrenadeGoesOffWhenItsNextTurnEnds()
    {
        var (arena, _) = Load();
        var grenade = OnTheGround(arena, 15, 10, 1);
        End(arena);
        Assert.Equal(0, grenade.FuseTimer);
        Assert.Empty(arena.Battle.Events.Of<BattleExploded>());
        End(arena);
        Assert.Single(arena.Battle.Events.Of<BattleExploded>());
        Assert.DoesNotContain(grenade, arena.Battle.Items);
    }

    [Fact]
    public void OnlyALitFuseOfADefaultBehaviorItemThatIsNotInstantBurnsDown()
    {
        foreach (var (extra, expected) in new[] { ("", 1), ("fuseType: -2", 2), ("fuseTriggerEvents: {throwTrigger: true}", 2) })
        {
            var (arena, _) = Load(extra);
            var grenade = OnTheGround(arena, 15, 10, 2);
            End(arena);
            Assert.Equal(expected, grenade.FuseTimer);
        }
    }

    [Fact]
    public void AnItemThatExpiresIsRemovedAndASpecialWeaponOnlyLosesItsFuse()
    {
        var (arena, held) = Load("explodeInventory: 2", more: static rules =>
            Replaced(rules, "- type: GRENADE\n    battleType: 4\n    weight: 1", "- type: GRENADE\n    battleType: 0\n    weight: 1"));
        var lying = OnTheGround(arena, 15, 10, 0);
        held.IsSpecialWeapon = true;
        held.Slot = "";
        Prime(arena, held, 0);
        End(arena);
        Assert.Empty(arena.Battle.Events.Of<BattleExploded>());
        Assert.DoesNotContain(lying, arena.Battle.Items);
        Assert.Contains(held, arena.Battle.Items);
        Assert.Equal((-1, false), (held.FuseTimer, held.FuseEnabled));
    }

    [Fact]
    public void AFuseThatFailsItsSpecialChanceIsSetBackToOneOrSwitchedOffByItsType()
    {
        foreach (var (type, expected) in new[] { (-1, 0), (3, -1) })
        {
            var (arena, _) = Load($"specialChance: 0\nfuseType: {type}");
            var grenade = OnTheGround(arena, 15, 10, 0);
            End(arena);
            Assert.Empty(arena.Battle.Events.Of<BattleExploded>());
            // (A set fuse put back to 1 burns down a turn as the side's turn ends, after the fuses were checked.)
            Assert.Equal(expected, grenade.FuseTimer);
            Assert.Contains(grenade, arena.Battle.Items);
        }
    }

    [Fact]
    public void AnItemOfAnOwnerThatIsOutOfTheGameIsLeftAlone()
    {
        var (arena, grenade) = Load("explodeInventory: 2");
        Prime(arena, grenade, 0);
        arena.Soldier.Status = BattleUnitStatus.IgnoreMe;
        End(arena);
        Assert.Empty(arena.Battle.Events.Of<BattleExploded>());
        Assert.Equal(0, grenade.FuseTimer);
    }

    // ---- the terrain explosions ----

    [Fact]
    public void ATerrainExplosionGoesOffBeforeTheSideChangesAndAnotherThatTheChangeStartsAfterIt()
    {
        var (arena, _) = Load();
        arena.Map.SetExplosive(arena.Tile(20, 20), 60, 0);
        End(arena);
        Assert.Equal(0, arena.Map.Explosive(arena.Tile(20, 20)));
        Assert.True(Assert.Single(arena.Battle.Events.Of<BattleExploded>()).Terrain);

        // A burning barrel burns out at the change to X-COM's turn and leaves its explosive, which goes off at once.
        arena.Put(22, 22, 0, BattleTilePart.ObjectPart, Barrel);
        arena.Map.SetFire(arena.Tile(22, 22), 1);
        arena.Battle.Side = BattleFaction.Neutral;
        arena.Battle.Events.Drain();
        arena.Battle.EndTurn();
        Assert.Equal(0, arena.Map.Explosive(arena.Tile(22, 22)));
        Assert.Null(arena.Map.MapData(arena.Tile(22, 22), BattleTilePart.ObjectPart));
        var blast = Assert.Single(arena.Battle.Events.Of<BattleExploded>());
        Assert.True(blast.Terrain);
        Assert.Equal(20, blast.Power);
    }

    // ---- SavedBattleGame::endTurn ----

    [Fact]
    public void TheSidesChangeInTheOrderPlayerHostileNeutralAndTheTurnCountsWhenXcomIsOnAgain()
    {
        var (arena, _) = Load();
        var battle = arena.Battle;
        Assert.Equal((BattleFaction.Player, 1), (battle.Side, battle.Turn));
        battle.SelectedUnitId = arena.Soldier.Id;
        battle.UndoUnitId = arena.Soldier.Id;

        var first = End(arena);
        Assert.Equal((BattleFaction.Hostile, 1), (first.Side, first.Turn));
        // X-COM's selection is remembered, and the selection moves to a unit of the side now on turn.
        Assert.Equal(arena.Soldier.Id, battle.LastSelectedUnitId);
        Assert.Null(battle.UndoUnitId);
        Assert.Equal(BattleFaction.Hostile, battle.UnitById(battle.SelectedUnitId!.Value)!.Faction);

        var second = End(arena);
        Assert.Equal((BattleFaction.Neutral, 1), (second.Side, second.Turn));
        Assert.Null(battle.SelectedUnitId);

        var third = End(arena);
        Assert.Equal((BattleFaction.Player, 2), (third.Side, third.Turn));
        Assert.Equal(new BattleSideChanged(2, BattleFaction.Player), Assert.Single(battle.Events.Of<BattleSideChanged>()));
        Assert.Equal(arena.Soldier.Id, battle.SelectedUnitId);
        Assert.Null(battle.LastSelectedUnitId);
    }

    [Fact]
    public void ALastSelectedUnitThatCannotBeSelectedGivesWayToTheNextOne()
    {
        var (arena, _) = Load();
        arena.Battle.SelectedUnitId = arena.Soldier.Id;
        End(arena);
        End(arena);
        arena.Soldier.Status = BattleUnitStatus.Dead;
        arena.Soldier.Position = null;
        var back = End(arena);
        Assert.Equal(BattleFaction.Player, back.Side);
        Assert.Null(arena.Battle.SelectedUnitId);
    }

    [Fact]
    public void TheTurretOfEveryUnitThatBeganOnAnotherSideIsRealigned()
    {
        var (arena, _) = Load();
        arena.Alien.Direction = 3;
        arena.Alien.DirectionTurret = 6;
        arena.Soldier.Direction = 2;
        arena.Soldier.DirectionTurret = 5;
        End(arena);
        Assert.Equal((3, 3), (arena.Alien.DirectionTurret, arena.Alien.ToDirectionTurret));
        Assert.Equal(5, arena.Soldier.DirectionTurret);
    }

    [Fact]
    public void TheTurnsSinceSpottedCountUpAtXcomsTurnAndSnipersForgetAndTheDangerFlagsClear()
    {
        var (arena, _) = Load();
        Blind(arena);
        Array.Fill(arena.Alien.TurnsSinceSpotted, (byte)5);
        Array.Fill(arena.Alien.TurnsLeftSpottedForSnipers, (byte)2);
        arena.Alien.TurnsSinceSpotted[(int)BattleFaction.Neutral] = 255;
        arena.Alien.TurnsLeftSpottedForSnipers[(int)BattleFaction.Player] = 0;
        arena.Map.SetDangerous(arena.Tile(12, 12), true);
        End(arena);
        // Only X-COM's turn start counts them (and never past 255 or below 0).
        Assert.Equal([5, 5, 255], arena.Alien.TurnsSinceSpotted.Select(static turns => (int)turns));
        Assert.False(arena.Map.Dangerous(arena.Tile(12, 12)));
        End(arena);
        End(arena);
        Assert.Equal([6, 6, 255], arena.Alien.TurnsSinceSpotted.Select(static turns => (int)turns));
        Assert.Equal([0, 1, 1], arena.Alien.TurnsLeftSpottedForSnipers.Select(static turns => (int)turns));
    }

    [Fact]
    public void TheTurnsSinceSeenOfTheSideThatIsNowOnTurnCountUp()
    {
        var (arena, _) = Load();
        Blind(arena);
        arena.Alien.TurnsSinceSeenBy[(int)BattleFaction.Hostile] = 4;
        arena.Alien.TurnsSinceSeenBy[(int)BattleFaction.Neutral] = 255;
        arena.Alien.TurnsSinceSeenBy[(int)BattleFaction.Player] = 7;
        End(arena);
        Assert.Equal([7, 5, 255], arena.Alien.TurnsSinceSeenBy);
        End(arena);
        Assert.Equal([7, 5, 255], arena.Alien.TurnsSinceSeenBy);
        End(arena);
        Assert.Equal([8, 5, 255], arena.Alien.TurnsSinceSeenBy);
    }

    [Fact]
    public void TheAiCheatsFromAPastTheCheatTurnOrPastHalfOfItWithTwoAliensLeft()
    {
        var (arena, _) = Load();
        // The battle's cheat turn is 20, and the arena has at most two aliens.
        Assert.Equal(20, arena.Battle.CheatTurn);
        Assert.True(arena.Battle.Tally().LiveAliens <= 2);
        Assert.False(arena.Battle.IsCheating);
        arena.Battle.Turn = 9;
        End(arena, BattleFaction.Neutral);
        Assert.Equal(10, arena.Battle.Turn);
        Assert.False(arena.Battle.IsCheating);
        End(arena);
        End(arena);
        End(arena);
        Assert.Equal(11, arena.Battle.Turn);
        Assert.True(arena.Battle.IsCheating);
        // Seen or not, X-COM's units count as spotted by the aliens at the start of X-COM's turn.
        Assert.Equal(0, arena.Soldier.TurnsSinceSpotted[(int)BattleFaction.Hostile]);

        // With more than two aliens left only a turn past the cheat turn itself counts.
        var (crowded, _) = Load();
        for (var extra = 0; extra < 3; extra++) Extra(crowded, 900 + extra, 20 + extra, 20);
        Assert.True(crowded.Battle.Tally().LiveAliens > 2);
        crowded.Battle.Turn = 18;
        End(crowded, BattleFaction.Neutral);
        Assert.False(crowded.Battle.IsCheating);
        crowded.Battle.Turn = 20;
        End(crowded, BattleFaction.Neutral);
        Assert.True(crowded.Battle.IsCheating);
    }

    [Fact]
    public void TheUnitsThePlayerDoesNotCommandAreHiddenAndSightShowsThemAgain()
    {
        var (arena, _) = Load();
        arena.Put(12, 10, 0, BattleTilePart.ObjectPart, Wall);
        arena.See();
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, true);
        End(arena);
        Assert.False(arena.Alien.IsSpottedBy(BattleFaction.Player));

        // With nothing in the way the field of view that closes the turn sees it again.
        arena.Clear(12, 10, 0, BattleTilePart.ObjectPart);
        arena.Relight();
        End(arena);
        Assert.True(arena.Alien.IsSpottedBy(BattleFaction.Player));
    }

    [Fact]
    public void ARefusalStopsASideChangeThatWouldStartAUnitsTurnOrRunAScript()
    {
        var (arena, _) = Load();
        var content = arena.Campaign.Content;
        var link = BattleRestoreCampaign.From(arena.Campaign);
        Assert.Equal("battle.unit-new-turn-unsupported", arena.Battle.TurnEndRefusal(content, link)!.Code);
        // The units that are out of the game take no part in the next turn: the next side (the aliens') has none left.
        foreach (var unit in arena.Battle.Units.Where(static unit => unit.OriginalFaction != BattleFaction.Player)) unit.Status = BattleUnitStatus.IgnoreMe;
        Assert.Null(arena.Battle.TurnEndRefusal(content, link));
        arena.Battle.Side = BattleFaction.Hostile;
        Assert.Null(arena.Battle.TurnEndRefusal(content, link));
        // At the neutral side's end X-COM's turn starts.
        arena.Battle.Side = BattleFaction.Neutral;
        Assert.Equal("battle.unit-new-turn-unsupported", arena.Battle.TurnEndRefusal(content, link)!.Code);
        arena.Soldier.Status = BattleUnitStatus.IgnoreMe;
        Assert.Null(arena.Battle.TurnEndRefusal(content, link));

        // A battle with a new-turn script cannot be confirmed, so this one stops at its briefing; the turn's end checks the same scripts.
        var scripted = SightRules(0).Replace("\narmors:\n", "\narmors:\n  - type: SMALL_VEHICLE_ARMOR\n    scripts:\n      newTurnUnit: |\n        return;\n",
            StringComparison.Ordinal);
        var (campaign, _) = Requested(scripted, "UFO_SUITED");
        Started(campaign);
        Assert.Equal("battle.new-turn-script-unsupported",
            BattleStartTests.Battle(campaign).TurnEndRefusal(campaign.Content, BattleRestoreCampaign.From(campaign))!.Code);
    }

    [Fact]
    public void AHostileUnitTurnedNeutralStartsItsTurnAtXcomsAndTheAliensAndNotAtTheNeutralSides()
    {
        var (arena, _) = Load();
        var content = arena.Campaign.Content;
        var link = BattleRestoreCampaign.From(arena.Campaign);
        foreach (var unit in arena.Battle.Units.Where(unit => unit.OriginalFaction == BattleFaction.Hostile && unit != arena.Alien))
            unit.Status = BattleUnitStatus.IgnoreMe;
        arena.Alien.Faction = BattleFaction.Neutral;
        // (prepareNewTurn at X-COM's turn, updateUnitStats at the aliens'; the neutral side's own turn does neither for it.)
        foreach (var (side, refused) in new[] { (BattleFaction.Player, true), (BattleFaction.Hostile, false), (BattleFaction.Neutral, true) })
        {
            arena.Battle.Side = side;
            Assert.True((arena.Battle.TurnEndRefusal(content, link)?.Code == "battle.unit-new-turn-unsupported") == refused, side.ToString());
        }
    }

    [Fact]
    public void AWakingUnitOfAnySideRunsTheRecoveryScriptsSoTheTurnsEndIsRefusedForThem()
    {
        var arena = Duel(more: static rules => Replaced(rules, "  - type: SMALL_VEHICLE_ARMOR\n    size: 1\n",
            "  - type: SMALL_VEHICLE_ARMOR\n    size: 1\n    recovery: {time: {tu: 0.5}}\n"));
        var content = arena.Campaign.Content;
        var link = BattleRestoreCampaign.From(arena.Campaign);
        foreach (var unit in arena.Battle.Units.Where(unit => unit.OriginalFaction == BattleFaction.Hostile && unit != arena.Alien))
            unit.Status = BattleUnitStatus.IgnoreMe;
        // The aliens' turn ends, X-COM's soldier and the aliens start nothing, and the alien wakes up: the recovery is scripted.
        arena.Battle.Side = BattleFaction.Hostile;
        Assert.Null(arena.Battle.TurnEndRefusal(content, link));
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        Assert.Equal("battle.turn-recovery-script-unsupported", arena.Battle.TurnEndRefusal(content, link)!.Code);
        // One that stays out (its stun reached its health) does not wake up.
        arena.Alien.StunLevel = arena.Alien.Health;
        Assert.Null(arena.Battle.TurnEndRefusal(content, link));
    }

    [Fact]
    public void TheVisibilityLineOfFireAndCombatGatesAreTheTurnEndsToo()
    {
        const string Event = "\nextended:\n  scripts:\n    PARSER:\n      - new: global-PARSER\n        offset: 1\n        code: |\n          CODE\n";
        var visibility = Event.Replace("PARSER", "visibilityUnit", StringComparison.Ordinal)
            .Replace("CODE", "rules.getSoundOffsetBattle current_visibility 1; return current_visibility visibility_mode;", StringComparison.Ordinal);
        var combat = Event.Replace("PARSER", "hitUnit", StringComparison.Ordinal).Replace("CODE", "return;", StringComparison.Ordinal);
        foreach (var (extra, code) in new[]
        {
            (visibility, "battle.visibility-script-binding-unsupported"), (combat, "battle.combat-script-unsupported"),
        })
        {
            var (scripted, _) = Requested(SightRules(0) + extra, "UFO_SUITED");
            Started(scripted);
            Assert.Equal(code, BattleStartTests.Battle(scripted).TurnEndRefusal(scripted.Content, BattleRestoreCampaign.From(scripted))!.Code);
        }

        var (arena, _) = Load();
        arena.Battle.VoxelData = new BattleVoxelData(new ushort[16]);
        Assert.Equal("battle.line-of-fire-data-invalid",
            arena.Battle.TurnEndRefusal(arena.Campaign.Content, BattleRestoreCampaign.From(arena.Campaign))!.Code);
    }

    // ---- SavedBattleGame::prepareNewTurn ----

    [Fact]
    public void SmokeSpreadsAtTheChangeToXcomsTurnAndAUnitInItIsStunned()
    {
        var (arena, _) = Load();
        // The smoke's stun is rolled up to the damage: the draws are high.
        arena.Battle.Random = new ScriptedDraws(Enumerable.Repeat(9, 40).ToArray());
        arena.Map.SetSmoke(arena.Tile(15, 10), 8);
        End(arena, BattleFaction.Neutral);
        // One turn less, then a quarter of its strength plus one for the unit, as stun only.
        Assert.Equal(7, arena.Map.Smoke(arena.Tile(15, 10)));
        Assert.Equal((100, 2), (arena.Alien.Health, arena.Alien.StunLevel));
        var hit = Assert.Single(arena.Battle.Events.Of<UnitHit>(), hit => hit.UnitId == arena.Alien.Id);
        Assert.Equal((-1, 0), (hit.AttackerId, hit.HealthLost));
        Assert.False(arena.Alien.HitByFire);
        Assert.Equal((0, 0), (arena.Alien.FireMaxHit, arena.Alien.SmokeMaxHit));
    }

    [Fact]
    public void SmokeDoesNoDamageUnderwater()
    {
        var (arena, _) = Load();
        SetDepth(arena.Battle, 1);
        arena.Battle.Random = new ScriptedDraws(Enumerable.Repeat(9, 40).ToArray());
        arena.Map.SetSmoke(arena.Tile(15, 10), 8);
        End(arena, BattleFaction.Neutral);
        Assert.Equal(7, arena.Map.Smoke(arena.Tile(15, 10)));
        Assert.Equal((100, 0), (arena.Alien.Health, arena.Alien.StunLevel));
    }

    [Fact]
    public void FireHurtsTheUnitInItAndMaySetItAlightButNotAUnitThatBurnsFloors()
    {
        var (arena, _) = Load();
        arena.Battle.Random = new ScriptedDraws(Enumerable.Repeat(5, 60).ToArray());
        var tile = arena.Tile(15, 10);
        arena.Map.SetFire(tile, 3);
        arena.Map.SetSmoke(tile, 6);
        End(arena, BattleFaction.Neutral);
        // The fire burned a turn less, and its smoke is the strength of the damage to the unit; its armor does not resist.
        Assert.Equal(2, arena.Map.Fire(tile));
        Assert.Equal(94, arena.Alien.Health);
        Assert.True(arena.Alien.HitByFire);
        Assert.Equal(5, arena.Alien.Fire);
        Assert.Contains(new UnitIgnited(arena.Alien.Id, 5), arena.Battle.Events.Of<UnitIgnited>());

        // A unit that burns floors is not harmed by the fire and does not catch it.
        var burner = Duel(unitExtra: "    specab: 2\n");
        burner.Stand(burner.Alien, 15, 10, 6);
        burner.Battle.Random = new ScriptedDraws(Enumerable.Repeat(5, 60).ToArray());
        burner.Map.SetFire(burner.Tile(15, 10), 3);
        burner.Map.SetSmoke(burner.Tile(15, 10), 6);
        End(burner, BattleFaction.Neutral);
        Assert.Equal((100, 0, false), (burner.Alien.Health, burner.Alien.Fire, burner.Alien.HitByFire));
    }

    [Fact]
    public void AnUnconsciousBodyLyingInTheFireTakesTheDamageToo()
    {
        var (arena, _) = Load();
        arena.Battle.Random = new ScriptedDraws(Enumerable.Repeat(9, 40).ToArray());
        var casualty = new BattleUnit(901, BattleFaction.Hostile, BattleController.Ai)
        {
            Stats = arena.Alien.Stats,
            ArmorId = arena.Alien.ArmorId,
            UnitType = arena.Alien.UnitType,
            Health = 100,
            Status = BattleUnitStatus.Unconscious,
        };
        arena.Battle.AddUnit(casualty);
        var body = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { CorpseUnitId = casualty.Id };
        arena.Battle.AddItemOnTile(body, At(18, 10));
        arena.Map.SetSmoke(arena.Tile(18, 10), 12);
        End(arena, BattleFaction.Neutral);
        Assert.Equal(11, arena.Map.Smoke(arena.Tile(18, 10)));
        Assert.Equal(11 / 4 + 1, casualty.StunLevel);
    }

    // ---- tallyUnits ----

    private static Arena Surrendering(string mode, string unitExtra = "    canSurrender: true\n") => Duel(global: mode, unitExtra: unitExtra);

    [Fact]
    public void ASurrenderingCapturableAlienIsNotCountedAndKeepsItsDecisionForTheTurn()
    {
        const string can = "    canSurrender: true\n";
        // Per case: the mode, the unit rule's keys, what the unit does, whether the alien is still counted, and whether it decided to surrender.
        foreach (var (mode, extra, setup, counted, decided) in new (string, string, Action<BattleUnit>, bool, bool)[]
        {
            ("", can, static unit => unit.Status = BattleUnitStatus.Panicking, true, false),
            ("surrenderMode: 1", can, static unit => unit.Status = BattleUnitStatus.Panicking, false, true),
            ("surrenderMode: 1", can, static unit => unit.Status = BattleUnitStatus.Berserk, false, true),
            ("surrenderMode: 1", can, static unit => unit.WantsToSurrender = true, true, false),
            ("surrenderMode: 1", "", static unit => unit.Status = BattleUnitStatus.Panicking, true, false),
            ("surrenderMode: 2", can, static unit => unit.WantsToSurrender = true, false, true),
            ("surrenderMode: 2", can, static unit => unit.Status = BattleUnitStatus.Panicking, true, false),
            ("surrenderMode: 2", "", static unit => unit.WantsToSurrender = true, true, false),
            ("surrenderMode: 3", "", static unit => unit.WantsToSurrender = true, false, true),
            ("surrenderMode: 3", "", static unit => unit.Status = BattleUnitStatus.Panicking, true, false),
            ("", "    autoSurrender: true\n", static _ => { }, true, false),
            ("surrenderMode: 1", can + "    capturable: false\n", static unit => unit.Status = BattleUnitStatus.Panicking, true, true),
        })
        {
            var arena = Surrendering(mode, extra);
            foreach (var item in arena.Battle.InventoryOf(arena.Alien).ToList()) arena.Battle.RemoveItem(item);
            var before = arena.Battle.Units.Count(static unit => unit.OriginalFaction == BattleFaction.Hostile && !unit.IsOut);
            setup(arena.Alien);
            var label = $"{mode} / {extra.Replace("\n", ";", StringComparison.Ordinal)} / {arena.Alien.Status}";
            Assert.True(arena.Battle.Tally().LiveAliens == (counted ? before : before - 1), label);
            Assert.True(arena.Alien.IsSurrendering == decided, label);
        }
    }

    [Fact]
    public void AnAutoSurrenderingAlienSurrendersInTheFirstTallyWithNothingDoneToIt()
    {
        // The briefing's tally is that of the end of a turn: the only alien surrenders at once, so the battle has none and refuses to start.
        var rules = SightRules(0, unitExtra: "    autoSurrender: true\n");
        var (campaign, _) = Requested(rules + "\nsurrenderMode: 1\n", "UFO_SUITED");
        Started(campaign);
        Assert.IsType<BriefingOpened>(Assert.Single(campaign.Execute(new BeginBriefing("T", "C")).Events));
        Assert.Equal("battle.no-live-aliens", Refusal(campaign, new ConfirmBriefing()));
        Assert.True(BattleStartTests.Battle(campaign).Units.Single(static unit => unit.OriginalFaction == BattleFaction.Hostile).IsSurrendering);
    }

    [Fact]
    public void ASurrenderDecidedInATurnHoldsEvenWhenTheUnitRecovers()
    {
        var arena = Surrendering("surrenderMode: 1");
        var before = arena.Battle.Tally().LiveAliens;
        arena.Alien.Status = BattleUnitStatus.Panicking;
        var revision = arena.Battle.Revision;
        Assert.Equal(before - 1, arena.Battle.Tally().LiveAliens);
        Assert.True(arena.Alien.IsSurrendering);
        // The decision is saved state: the tally that records it is a change.
        Assert.True(arena.Battle.Revision > revision);
        arena.Alien.Status = BattleUnitStatus.Standing;
        Assert.Equal(before - 1, arena.Battle.Tally().LiveAliens);
    }

    [Fact]
    public void AMindControlledAlienIsNotCountedUnderAllowPsionicCaptureIfItCanBeCaptured()
    {
        foreach (var (allowed, capturable, expected) in new[] { (false, true, 0), (true, true, -1), (true, false, 0) })
        {
            var arena = Duel(unitExtra: capturable ? "" : "    capturable: false\n");
            arena.Battle.Options = BattleOptions.Default with { AllowPsionicCapture = allowed };
            var before = arena.Battle.Tally().LiveAliens;
            arena.Alien.Faction = BattleFaction.Player;
            Assert.Equal(before + expected, arena.Battle.Tally().LiveAliens);
        }
    }

    [Fact]
    public void ASoldierOnAnExitTileCountsAsInTheExitUnlessItIsBannedFromTheNextStage()
    {
        var arena = Duel(terrain: WithExitFloor);
        arena.Put(10, 10, 0, BattleTilePart.Floor, ExitFloor());
        var tally = arena.Battle.Tally();
        Assert.Equal(1, tally.InExit);
        Assert.Equal(1, tally.LiveSoldiers);
        arena.Soldier.BannedInNextStage = true;
        Assert.Equal(0, arena.Battle.Tally().InExit);
        arena.Soldier.BannedInNextStage = false;
        arena.Soldier.SummonedPlayerUnit = true;
        Assert.Equal((0, 0), (arena.Battle.Tally().InExit, arena.Battle.Tally().LiveSoldiers));
    }

    // ---- the end check ----

    [Fact]
    public void ADestroyedObjectiveThatMustBeDestroyedFinishesTheBattleBeforeAnyLaterWork()
    {
        var (arena, _) = Load();
        arena.Battle.ObjectiveType = 14;
        arena.Battle.ObjectiveCount = 2;
        arena.Battle.ObjectivesDestroyed = 1;
        Assert.Null(End(arena).Outcome);
        Assert.Null(arena.Battle.PendingOutcome);

        arena.Battle.ObjectivesDestroyed = 2;
        var end = End(arena);
        Assert.Equal(new BattleOutcome(false, false, 1), end.Outcome);
        Assert.Equal(end.Outcome, arena.Battle.PendingOutcome);
        Assert.Equal(new BattleOutcomePending(false, false, 1), Assert.Single(arena.Battle.Events.Of<BattleOutcomePending>()));

        // Another objective type is not this check's.
        var (other, _) = Load();
        other.Battle.ObjectiveType = 7;
        other.Battle.ObjectiveCount = 1;
        other.Battle.ObjectivesDestroyed = 1;
        Assert.Null(End(other).Outcome);
    }

    [Fact]
    public void ThePastTheTurnLimitEachChronoTriggerFinishesTheBattleItsOwnWay()
    {
        // Per trigger: the save's aborted flag, finishBattle's abort argument and the count. FORCE_LOSE (0) and an unknown value abort the save but
        // finish without an abort, which the debriefing shows as the lose cutscene; only FORCE_ABORT (1) finishes with one.
        foreach (var (trigger, expected) in new[]
        {
            (0, new BattleOutcome(true, false, 0)), (1, new BattleOutcome(true, true, 1)), (2, new BattleOutcome(false, false, 1)),
            (3, new BattleOutcome(false, false, 1)), (9, new BattleOutcome(true, false, 0)),
        })
        {
            var arena = Duel(terrain: WithExitFloor, more: rules => Replaced(rules, "  - type: UFO_SUITED\n    shade: 0\n    width: 30",
                $"  - type: UFO_SUITED\n    shade: 0\n    turnLimit: 2\n    chronoTrigger: {trigger}\n    width: 30"));
            Assert.Equal((2, trigger), (arena.Battle.TurnLimit, arena.Battle.ChronoTrigger));
            arena.Put(10, 10, 0, BattleTilePart.Floor, ExitFloor());
            // The turn must pass the limit: the last turn (2) ends and turn 3 starts.
            arena.Battle.Turn = 2;
            Assert.Null(End(arena, BattleFaction.Hostile).Outcome);
            var end = End(arena);
            Assert.Equal(expected, end.Outcome);
            Assert.Equal(expected, arena.Battle.PendingOutcome);
        }
    }

    [Fact]
    public void TheEndOfTheTurnReportsWhetherTheBattleIsCompleteByItsTally()
    {
        var (arena, _) = Load();
        foreach (var unit in arena.Battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) unit.Status = BattleUnitStatus.Dead;
        Assert.True(End(arena).BattleComplete);
        // An escort mission is not over with the aliens dead.
        var (escort, _) = Load();
        foreach (var unit in escort.Battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) unit.Status = BattleUnitStatus.Dead;
        escort.Battle.VipSurvivalPercentage = 50;
        escort.Battle.VipEscapeType = 1;
        Assert.False(End(escort).BattleComplete);
        escort.Soldier.Status = BattleUnitStatus.Dead;
        Assert.True(End(escort).BattleComplete);
    }

    [Fact]
    public void TheEndOfTheTurnTakesOutTheUnitsTheExplosionsKilled()
    {
        var (arena, _) = Load();
        arena.Alien.Health = 10;
        OnTheGround(arena, 15, 10, 0);
        var end = End(arena);
        Assert.Contains(end.Casualties, casualty => casualty.UnitId == arena.Alien.Id);
        Assert.Equal(BattleUnitStatus.Dead, arena.Alien.Status);
    }

    // ---- the order and the corners of the end ----

    [Fact]
    public void SeveralGrenadesGoOffTheFirstAtOnceThenTheLastAndSoBackToTheSecond()
    {
        var (arena, _) = Load();
        // (statePushNext: the first goes off at once; each later one goes right behind the running state, so the run order is 1st, Nth, ..., 2nd.)
        var first = OnTheGround(arena, 15, 20, 0);
        var second = OnTheGround(arena, 20, 20, 0);
        var third = OnTheGround(arena, 25, 20, 0);
        var fourth = OnTheGround(arena, 25, 25, 0);
        End(arena);
        Assert.Equal(
            [At(15 * 16 + 8, 20 * 16 + 8), At(25 * 16 + 8, 25 * 16 + 8), At(25 * 16 + 8, 20 * 16 + 8), At(20 * 16 + 8, 20 * 16 + 8)],
            arena.Battle.Events.Of<BattleExploded>().Select(static blast => blast.Center));
        Assert.DoesNotContain(first, arena.Battle.Items);
        Assert.DoesNotContain(second, arena.Battle.Items);
        Assert.DoesNotContain(third, arena.Battle.Items);
        Assert.DoesNotContain(fourth, arena.Battle.Items);
    }

    [Fact]
    public void TheUfoDoorsCloseAtTheStartOfTheEnd()
    {
        var (arena, _) = Load();
        arena.Put(14, 10, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.Map.SetDoorFrame(arena.Tile(14, 10), BattleTilePart.WestWall, true);
        Assert.True(arena.Map.IsUfoDoorOpen(arena.Tile(14, 10), BattleTilePart.WestWall));
        End(arena);
        Assert.False(arena.Map.IsUfoDoorOpen(arena.Tile(14, 10), BattleTilePart.WestWall));
    }

    [Fact]
    public void AnUnconsciousUnitWakesUpAndAnInfectedOneTurnsAtASideChange()
    {
        var (arena, _) = Load();
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        arena.Alien.StunLevel = 10;
        End(arena);
        Assert.Equal(BattleUnitStatus.Standing, arena.Alien.Status);

        var (infected, _) = Load();
        infected.Alien.SpawnUnit = "ALIEN";
        infected.Alien.Respawn = true;
        var units = infected.Battle.Units.Count;
        End(infected);
        Assert.False(infected.Alien.Respawn);
        Assert.Equal(BattleUnitStatus.Dead, infected.Alien.Status);
        Assert.Equal(units + 1, infected.Battle.Units.Count);
    }

    [Fact]
    public void AFuseOfAnItemOfAnOwnerOutOfTheGameDoesNotBurnDown()
    {
        var (arena, grenade) = Load();
        Prime(arena, grenade, 3);
        End(arena);
        Assert.Equal(2, grenade.FuseTimer);
        arena.Soldier.Status = BattleUnitStatus.IgnoreMe;
        End(arena);
        Assert.Equal(2, grenade.FuseTimer);
    }

    [Fact]
    public void OnlyAUnitThatBeganWithXcomIsRememberedAsItsSelectionAndADeadOneIsForgottenByTheCasualtyCheck()
    {
        var (arena, _) = Load();
        // A mind-controlled alien selected at the end of X-COM's turn is not X-COM's last selection.
        arena.Alien.Faction = BattleFaction.Player;
        arena.Battle.SelectedUnitId = arena.Alien.Id;
        End(arena);
        Assert.Null(arena.Battle.LastSelectedUnitId);

        var (second, _) = Load();
        second.Battle.LastSelectedUnitId = second.Alien.Id;
        second.Alien.Health = 0;
        second.Battle.CheckForCasualties(null, default);
        Assert.Equal(BattleUnitStatus.Dead, second.Alien.Status);
        Assert.Null(second.Battle.LastSelectedUnitId);
    }

    [Fact]
    public void TheArmorsFireResistanceScalesTheChanceAndTheTimeOfCatchingFire()
    {
        // The armor takes no damage from fire (the modifier for the incendiary type, 2, is 0) and so never catches it.
        var arena = Duel(alienExtra: "    damageModifier: [1, 1, 0]\n");
        arena.Battle.Random = new ScriptedDraws(Enumerable.Repeat(5, 60).ToArray());
        arena.Map.SetFire(arena.Tile(15, 10), 3);
        arena.Map.SetSmoke(arena.Tile(15, 10), 6);
        End(arena, BattleFaction.Neutral);
        Assert.Equal((100, 0, true), (arena.Alien.Health, arena.Alien.Fire, arena.Alien.HitByFire));
    }

    [Fact]
    public void TheLightOfAFireStartedByTheTurnIsCalculatedBeforeItEnds()
    {
        // A dark battle: a fire lights its tile.
        var (arena, _) = Load(more: static rules => Replaced(rules, "shade: 0\n    width: 30", "shade: 15\n    width: 30"));
        arena.Relight();
        var tile = At(22, 22);
        var dark = arena.Battle.TileShade(tile);
        arena.Map.SetFire(arena.Tile(22, 22), 3);
        End(arena, BattleFaction.Hostile);
        Assert.True(arena.Battle.TileShade(tile) < dark);
    }

    [Fact]
    public void AUnitKilledByTheEnvironmentDoesNotBlowItselfUpBecauseTheFireAndSmokeTypesIgnoreSelfDestruct()
    {
        var arena = Duel(alienExtra: "    selfDestructItem: GRENADE\n", unitExtra: "    specab: 1\n", grenade: "damageType: 3\ndamageAlter: {RandomType: 3}\npower: 60");
        arena.Alien.Health = 1;
        arena.Battle.Random = new ScriptedDraws(Enumerable.Repeat(5, 60).ToArray());
        arena.Map.SetFire(arena.Tile(15, 10), 3);
        arena.Map.SetSmoke(arena.Tile(15, 10), 6);
        End(arena, BattleFaction.Neutral);
        // The base types of the environment's damage ignore self-destruct, so the turn's end leaves no state behind (a mod that changes that would
        // leave the explosion to the caller's RunStates, as the reference's battlescape thinks it after the turn's end).
        Assert.Equal(BattleUnitStatus.Dead, arena.Alien.Status);
        Assert.False(arena.Battle.HasPendingStates);
        Assert.Empty(arena.Battle.Events.Of<BattleExploded>());
    }
}
