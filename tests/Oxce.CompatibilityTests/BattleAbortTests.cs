using Oxce.Formats.Terrain;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleTestTerrain;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S2: the abort mission command and its window's numbers (<c>AbortMissionState</c>), <c>tallyUnits</c>' entrance, field and VIP counts, the
/// units part of <c>finishBattle</c> (the borrowed equipment dropped, <c>tallySummonedVIPs</c>, <c>removeSummonedPlayerUnits</c>) and the other ends
/// (the briefing's crash, the first turn's close) on the flat arena of the damage tests.
/// </summary>
public sealed class BattleAbortTests
{
    private const string TerrainKey = "TERRAIN/TESTSET.MCD";

    internal static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    /// <summary>The terrain with two more floor records: a START_POINT (special type 1, the entrance) and an END_POINT (13, the exit).</summary>
    internal static void WithAreas(Dictionary<string, byte[]> files)
    {
        Terrain(files);
        files[TerrainKey] = [.. files[TerrainKey], .. Record((39, 4), (40, 4), (41, 4), (59, 1)), .. Record((39, 4), (40, 4), (41, 4), (59, 13))];
    }

    internal static (int Entrance, int Exit) AreaFloors()
    {
        var files = new Dictionary<string, byte[]>();
        Terrain(files);
        var count = files[TerrainKey].Length / McdTerrainCodec.RecordSize;
        return (count, count + 1);
    }

    /// <summary>A deployment named by the battle's mission type, with the escape type and the next stage the tests choose.</summary>
    internal static string WithDeployments(string rules, string extra = "") => Replaced(rules, "alienDeployments:\n",
        "alienDeployments:\n" + string.Concat(new[] { ("ABORT_PLAIN", ""), ("ABORT_EXIT", "    escapeType: 1\n"), ("ABORT_ENTRY", "    escapeType: 2\n"),
            ("ABORT_EITHER", "    escapeType: 3\n"), ("ABORT_STAGE", "    nextStage: UFO_ALIENS\n") }.Select(static entry =>
            $"  - type: {entry.Item1}\n    width: 20\n    length: 20\n    height: 2\n    terrains: [TEST_TERRAIN]\n    script: BASIC\n    race: RACE_TEST\n{entry.Item2}" +
            "    data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}]\n")) + extra);

    /// <summary>
    /// The arena with the soldier at (10, 10) standing on an entrance tile, more entrance tiles at (14, 14) and (15, 14), four exit tiles at (12..13, 12..13) and the mission
    /// named <paramref name="mission"/>.
    /// </summary>
    internal static Arena Areas(string mission = "ABORT_PLAIN", string unitExtra = "", string extraDeployments = "", Func<string, string>? rules = null,
        Func<CampaignSnapshot, CampaignSnapshot>? adjust = null)
    {
        var arena = Duel(terrain: WithAreas, unitExtra: unitExtra, adjust: adjust,
            more: text => rules is null ? WithDeployments(text, extraDeployments) : rules(WithDeployments(text, extraDeployments)));
        var (entrance, exit) = AreaFloors();
        foreach (var (x, y) in new[] { (10, 10), (14, 14), (15, 14) }) arena.Put(x, y, 0, BattleTilePart.Floor, entrance);
        foreach (var (x, y) in new[] { (12, 12), (13, 12), (12, 13), (13, 13) }) arena.Put(x, y, 0, BattleTilePart.Floor, exit);
        arena.Battle.MissionType = mission;
        return arena;
    }

    internal static BattleUnit Xcom(Arena arena, int id, int x, int y, bool summoned = false, bool vip = false, string? unitType = null, int? soldierId = null)
    {
        var unit = new BattleUnit(id, BattleFaction.Player, BattleController.Human(0))
        {
            Stats = arena.Soldier.Stats,
            ArmorId = arena.Alien.ArmorId,
            ArmorSize = 1,
            UnitType = unitType ?? arena.Alien.UnitType,
            Health = 100,
            SummonedPlayerUnit = summoned,
            IsVip = vip,
            SoldierId = soldierId,
        };
        arena.Battle.AddUnit(unit);
        arena.Battle.SetTile(unit, At(x, y));
        return unit;
    }

    private static BattleAbortView View(Arena arena) => arena.Campaign.GetQuery<IBattleQuery>()!.QueryAbort(BattleViewer.LocalPlayer)!;

    // ---- the window's numbers ----

    [Fact]
    public void TheAbortWindowCountsTheUnitsByPlaceWithTheirSummonedVips()
    {
        var arena = Areas();
        // The soldier stands in the entrance; one soldier in the exit, one in the field, one in the exit that the next stage bans (it counts as outside).
        Xcom(arena, 50, 12, 12);
        Xcom(arena, 51, 20, 20);
        Xcom(arena, 52, 13, 12).BannedInNextStage = true;
        // The summoned player-controlled VIPs count in their place for the window only; a summoned unit that is no VIP, and a dead unit, count for nothing.
        Xcom(arena, 60, 14, 14, summoned: true, vip: true);
        Xcom(arena, 61, 12, 13, summoned: true, vip: true);
        Xcom(arena, 62, 13, 13, summoned: true, vip: true).BannedInNextStage = true;
        Xcom(arena, 63, 21, 21, summoned: true, vip: true);
        Xcom(arena, 64, 21, 22, summoned: true);
        Xcom(arena, 65, 21, 23).Status = BattleUnitStatus.Dead;
        var tally = arena.Battle.Tally();
        Assert.Equal((1, 1, 2, 1, 1, 2), (tally.InEntrance, tally.InExit, tally.InField, tally.VipInEntrance, tally.VipInExit, tally.VipInField));
        // Only the soldiers are alive for the end check, whatever their place.
        Assert.Equal(4, tally.LiveSoldiers);
        var view = View(arena);
        Assert.Equal((2, 2, 4), (view.InEntrance, view.InExit, view.Outside));
        // The plain deployment has no exit, but units stand in it, so the line shows anyway.
        Assert.True(view.ExitShown);
        Assert.True(view.LinesShown);
    }

    [Fact]
    public void TheExitLineShowsForANextStageOrAnExitEscapeOnAMapWithAnExitAreaOrWhenAUnitStandsInIt()
    {
        foreach (var (mission, shows) in new[] { ("ABORT_PLAIN", false), ("ABORT_EXIT", true), ("ABORT_ENTRY", false), ("ABORT_EITHER", true), ("ABORT_STAGE", true), ("NO_SUCH_DEPLOYMENT", false) })
        {
            var arena = Areas(mission);
            Assert.Equal(shows, View(arena).ExitShown);
            // No exit area on the map: the line is hidden whatever the deployment says.
            var (_, exit) = AreaFloors();
            foreach (var (x, y) in new[] { (12, 12), (13, 12), (12, 13), (13, 13) }) arena.Put(x, y, 0, BattleTilePart.Floor, Floor);
            Assert.False(View(arena).ExitShown);
            // A unit standing in an exit area shows the line anyway (the reference's FIXME).
            arena.Put(12, 12, 0, BattleTilePart.Floor, exit);
            Xcom(arena, 50, 12, 12);
            Assert.True(View(arena).ExitShown);
            arena.Battle.Units.Single(unit => unit.Id == 50).BannedInNextStage = true;
            Assert.Equal(shows, View(arena).ExitShown);
        }
    }

    [Fact]
    public void TheEntranceLineIsLabelledByTheCraftUnlessTheLastMapScriptHasNoAddCraft()
    {
        // The battle's last used map script is the deployment's CRAFTED script, which adds the craft.
        var crafted = Areas("ABORT_PLAIN");
        Assert.Equal("CRAFTED", crafted.Battle.MapScriptId);
        Assert.True(View(crafted).InCraft);
        // A mission with no deployment of its own has no label to change: the craft's.
        crafted.Battle.MissionType = "NO_SUCH_DEPLOYMENT";
        Assert.True(View(crafted).InCraft);
        // A map script without an addCraft command labels the entrance instead.
        var plain = Duel(terrain: WithAreas, more: static rules => WithDeployments(Replaced(rules, "    script: CRAFTED\n    enviroEffects: ENV_SUIT", "    script: BASIC\n    enviroEffects: ENV_SUIT")));
        Assert.Equal("BASIC", plain.Battle.MapScriptId);
        plain.Battle.MissionType = "ABORT_PLAIN";
        Assert.False(View(plain).InCraft);
    }

    [Fact]
    public void ABaseDefenseShowsNoneOfTheThreeLines()
    {
        var arena = Areas(unitExtra: "");
        arena.Battle.MissionType = "STR_BASE_DEFENSE";
        Assert.False(View(arena).LinesShown);
        Assert.True(View(Areas()).LinesShown);
    }

    [Fact]
    public void TheAbortWindowIsXcomsOnItsOwnTurnOnly()
    {
        var arena = Areas();
        Assert.NotNull(arena.Campaign.GetQuery<IBattleQuery>()!.QueryAbort(BattleViewer.LocalPlayer));
        Assert.Null(arena.Campaign.GetQuery<IBattleQuery>()!.QueryAbort(new BattleViewer(BattleFaction.Hostile)));
        arena.Battle.Side = BattleFaction.Hostile;
        Assert.Null(arena.Campaign.GetQuery<IBattleQuery>()!.QueryAbort(BattleViewer.LocalPlayer));
        arena.Battle.Side = BattleFaction.Player;
        arena.Battle.Phase = BattlePhase.Inventory;
        Assert.Null(arena.Campaign.GetQuery<IBattleQuery>()!.QueryAbort(BattleViewer.LocalPlayer));
    }

    // ---- the command ----

    [Fact]
    public void AbortMissionRecordsTheAbortedOutcomeWithTheUnitsInTheExit()
    {
        var arena = Areas("ABORT_EXIT");
        Xcom(arena, 50, 12, 12);
        // A summoned VIP in the exit is in the window's line but not in the count the debriefing gets (inExit is the soldiers').
        Xcom(arena, 61, 13, 12, summoned: true, vip: true);
        Assert.Equal(2, View(arena).InExit);
        var result = arena.Campaign.Execute(new AbortMission(arena.Soldier.Id));
        Assert.Equal(new BattleOutcomePending(true, true, 1), Assert.IsType<BattleOutcomePending>(Assert.Single(result.Events)));
        Assert.Equal(new BattleOutcome(true, true, 1), arena.Battle.PendingOutcome);
        Assert.True(arena.Battle.Aborted);
        // Nothing of the battle changed but the record: the battle is over for the other commands and the save.
        Assert.Equal(BattleFaction.Player, arena.Battle.Side);
        Assert.Equal("battle.outcome-pending", Refusal(arena.Campaign, new AbortMission(arena.Soldier.Id)));
        Assert.Equal("battle.outcome-pending", Refusal(arena.Campaign, new EndTurn(arena.Soldier.Id)));
        Assert.Equal(BattleFlowReasons.OutcomePending.Text, arena.Campaign.QuerySaveRefusal());
        Assert.Null(arena.Campaign.GetQuery<IBattleQuery>()!.QueryAbort(BattleViewer.LocalPlayer));
    }

    [Fact]
    public void AbortMissionWithNoUnitInTheExitCountsNone()
    {
        var arena = Areas();
        Assert.IsType<BattleOutcomePending>(Assert.Single(arena.Campaign.Execute(new AbortMission(arena.Soldier.Id)).Events));
        Assert.Equal(new BattleOutcome(true, true, 0), arena.Battle.PendingOutcome);
    }

    [Fact]
    public void AbortMissionIsRefusedOnTheAliensTurnForAnotherSidesUnitAndBeforeTheFirstTurn()
    {
        var arena = Areas();
        // An alien is no X-COM unit.
        Assert.Equal("battle.selection-unit-unknown", Refusal(arena.Campaign, new AbortMission(arena.Alien.Id)));
        Assert.Equal("battle.selection-unit-unknown", Refusal(arena.Campaign, new AbortMission(9999)));
        var frozen = (arena.Battle.Revision, arena.Campaign.Random.State);
        arena.Battle.Side = BattleFaction.Hostile;
        Assert.Equal("battle.selection-unavailable", Refusal(arena.Campaign, new AbortMission(arena.Soldier.Id)));
        arena.Battle.Side = BattleFaction.Player;
        Assert.Null(arena.Battle.PendingOutcome);
        Assert.Equal(frozen, (arena.Battle.Revision, arena.Campaign.Random.State));

        // Before the first turn: in the briefing and in the pre-battle inventory.
        var (campaign, _) = Requested(Rules, "UFO_SUITED");
        Started(campaign);
        Assert.Equal("battle.selection-unavailable", Refusal(campaign, new AbortMission(0)));
        Assert.IsType<BriefingOpened>(Assert.Single(campaign.Execute(new BeginBriefing("T", "C")).Events));
        Assert.IsType<BriefingConfirmed>(Assert.Single(campaign.Execute(new ConfirmBriefing()).Events));
        var soldier = Battle(campaign).Units.Single(static unit => unit.Faction == BattleFaction.Player);
        Assert.Equal("battle.selection-unavailable", Refusal(campaign, new AbortMission(soldier.Id)));
        Assert.Null(Battle(campaign).PendingOutcome);
    }

    // ---- the other ends ----

    [Fact]
    public void TheFirstTurnsCloseWithNoLiveAlienFinishesTheBattleAsAWin()
    {
        var (campaign, _) = Requested(Rules, "UFO_SUITED");
        Started(campaign);
        campaign.Execute(new BeginBriefing("T", "C"));
        campaign.Execute(new ConfirmBriefing());
        var battle = Battle(campaign);
        // An alien that the first turn's falls or the inventory took out: NextTurnState::close finishes the battle with the live soldiers.
        foreach (var unit in battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) unit.Status = BattleUnitStatus.Dead;
        var events = campaign.Execute(new StartFirstTurn()).Events;
        Assert.IsType<BattleFirstTurnStarted>(events[0]);
        Assert.Equal(new BattleOutcomePending(false, false, 1), Assert.IsType<BattleOutcomePending>(events[1]));
        Assert.False(battle.Aborted);
    }

    // ---- finishBattle's units part ----

    [Fact]
    public void CiviliansAndSummonedUnitsDropTheBorrowedEquipmentAndTheUnitsTheyCarry()
    {
        var arena = Areas();
        var civilian = new BattleUnit(70, BattleFaction.Neutral, BattleController.Ai)
        {
            Stats = arena.Soldier.Stats,
            ArmorId = arena.Alien.ArmorId,
            ArmorSize = 1,
            UnitType = arena.Alien.UnitType,
            Health = 100,
        };
        arena.Battle.AddUnit(civilian);
        arena.Battle.SetTile(civilian, At(20, 20));
        var borrowed = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = civilian.Id, Slot = "STR_RIGHT_HAND", XcomProperty = true };
        var found = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = civilian.Id, Slot = "STR_LEFT_HAND" };
        arena.Battle.AddItem(borrowed);
        arena.Battle.AddItem(found);
        // A summoned unit carries a borrowed item too.
        var summoned = Xcom(arena, 80, 21, 21, summoned: true);
        var summonedItem = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = summoned.Id, Slot = "STR_RIGHT_HAND", XcomProperty = true };
        arena.Battle.AddItem(summonedItem);
        var soldiersOwn = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = arena.Soldier.Id, Slot = "STR_LEFT_HAND", XcomProperty = true };
        arena.Battle.AddItem(soldiersOwn);
        arena.Battle.FinishBattleUnits();
        Assert.Null(borrowed.OwnerUnitId);
        Assert.Equal(At(20, 20), borrowed.Tile);
        Assert.Equal(civilian.Id, found.OwnerUnitId);
        // A soldier keeps its own; the summoned unit drops its borrowed item for the recovery and leaves the battle.
        Assert.Equal(arena.Soldier.Id, soldiersOwn.OwnerUnitId);
        Assert.Null(summonedItem.OwnerUnitId);
        Assert.Equal(At(21, 21), summonedItem.Tile);
        Assert.DoesNotContain(summoned, arena.Battle.Units);
    }

    [Fact]
    public void ASummonedVipIsSavedOrLostByTheEscapeTypeAndWhereItStands()
    {
        // (escape type, in the entrance, in the exit, in the field) -> (saved, lost, waiting outside).
        foreach (var (escape, expected) in new (int, (int, int, int)[])[]
        {
            (1, [(0, 1, 0), (1, 0, 0), (0, 1, 0)]),
            (2, [(1, 0, 0), (0, 1, 0), (0, 1, 0)]),
            (3, [(1, 0, 0), (1, 0, 0), (0, 1, 0)]),
            (0, [(1, 0, 0), (0, 0, 1), (0, 0, 1)]),
        })
        {
            foreach (var (place, (x, y)) in new[] { (0, (14, 14)), (1, (12, 12)), (2, (20, 20)) })
            {
                var arena = Areas(unitExtra: "    value: 7\n");
                arena.Battle.VipEscapeType = escape;
                Xcom(arena, 60, x, y, summoned: true, vip: true);
                arena.Battle.TallySummonedVips();
                var (saved, lost, waiting) = expected[place];
                Assert.Equal((saved, lost, waiting, saved * 7, -lost * 7, waiting * 7),
                    (arena.Battle.VipsSaved, arena.Battle.VipsLost, arena.Battle.VipsWaitingOutside, arena.Battle.VipsSavedScore, arena.Battle.VipsLostScore,
                        arena.Battle.VipsWaitingOutsideScore));
            }
        }
        // A dead VIP is lost whatever the escape type, and a VIP that is no summoned unit (a civilian VIP) is not counted.
        var dead = Areas(unitExtra: "    value: 7\n");
        dead.Battle.VipEscapeType = 3;
        Xcom(dead, 60, 14, 14, summoned: true, vip: true).Status = BattleUnitStatus.Dead;
        Xcom(dead, 61, 15, 14, vip: true);
        dead.Battle.TallySummonedVips();
        Assert.Equal((0, 1, -7), (dead.Battle.VipsSaved, dead.Battle.VipsLost, dead.Battle.VipsLostScore));
    }

    [Fact]
    public void SummonedUnitsLeaveTheBattleAndARecoverableOneIsResummonedAsAFakeCivilian()
    {
        var arena = Areas(unitExtra: "    civilianRecoveryType: STR_ENGINEER\n");
        var alive = Xcom(arena, 60, 20, 20, summoned: true);
        var dead = Xcom(arena, 61, 21, 20, summoned: true);
        dead.Status = BattleUnitStatus.Dead;
        var carried = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = alive.Id, Slot = "STR_RIGHT_HAND" };
        arena.Battle.AddItem(carried);
        // The reference numbers it after the last unit that is left.
        var next = arena.Battle.Units.Last(static unit => !unit.SummonedPlayerUnit).Id + 1;
        arena.Battle.FinishBattleUnits();
        Assert.DoesNotContain(alive, arena.Battle.Units);
        Assert.DoesNotContain(dead, arena.Battle.Units);
        Assert.DoesNotContain(carried, arena.Battle.Items);
        Assert.Null(arena.Battle.UnitById(alive.Id));
        Assert.Null(arena.Battle.UnitById(dead.Id));
        Assert.Null(arena.Battle.Map.UnitAt(arena.Battle.Map.TileIndex(At(20, 20))));
        // The unit that was not dead returns as a bare neutral unit on no tile, with the next ID after the last unit's.
        var fake = Assert.Single(arena.Battle.Units, static unit => unit.ResummonedFakeCivilian);
        Assert.Equal((next, BattleFaction.Neutral, arena.Alien.UnitType), (fake.Id, fake.OriginalFaction, fake.UnitType));
        Assert.Same(fake, arena.Battle.UnitById(fake.Id));
        Assert.Null(fake.Position);
        // markAsResummonedFakeCivilian sets STATUS_IGNORE_ME.
        Assert.Equal((BattleUnitStatus.IgnoreMe, true), (fake.Status, fake.IsOut));
        // A unit whose rule names no civilian recovery is simply gone.
        var plain = Areas();
        Xcom(plain, 60, 20, 20, summoned: true);
        plain.Battle.FinishBattleUnits();
        Assert.DoesNotContain(plain.Battle.Units, static unit => unit.ResummonedFakeCivilian || unit.SummonedPlayerUnit);
    }

    // ---- the briefing's crash ----

    [Fact]
    public void TheCrashOutcomeIsNotAbortedAndKeepsTheBriefing()
    {
        var (campaign, _) = Requested(Rules, "UFO_SUITED");
        Started(campaign);
        campaign.Execute(new BeginBriefing("T", "C"));
        var battle = Battle(campaign);
        foreach (var unit in battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) unit.Status = BattleUnitStatus.Dead;
        var events = campaign.Execute(new ConfirmBriefing()).Events;
        Assert.Equal(new BattleOutcomePending(false, false, 0) { Crash = true }, events.OfType<BattleOutcomePending>().Single());
        Assert.Equal((BattlePhase.Briefing, false), (battle.Phase, battle.Aborted));
        // The battlescape never opened: no first turn, no abort, nothing in the battle runs.
        Assert.Equal("battle.outcome-pending", Refusal(campaign, new StartFirstTurn()));
        Assert.Equal("battle.outcome-pending", Refusal(campaign, new AbortMission(0)));
        Assert.Equal(BattleFlowReasons.OutcomePending.Text, campaign.QuerySaveRefusal());
    }

    // ---- the audit's closures ----

    [Fact]
    public void TheAbortWindowsQueryRecordsNoSurrenderDecisionAndChangesNothing()
    {
        // Surrender mode 1: a panicking alien that can surrender decides to when a tally records it, which the window's query must not do.
        var arena = Duel(global: "surrenderMode: 1", unitExtra: "    canSurrender: true\n");
        arena.Alien.Status = BattleUnitStatus.Panicking;
        var before = (arena.Battle.Revision, arena.Campaign.Capture(), arena.Campaign.Random.State);
        var view = View(arena);
        Assert.NotNull(view);
        Assert.False(arena.Alien.IsSurrendering);
        Assert.Equal(before.Revision, arena.Battle.Revision);
        Assert.Equivalent(before.Item2, arena.Campaign.Capture(), strict: true);
        Assert.Equal(before.Item3, arena.Campaign.Random.State);
        // The tally of the end check still records it.
        arena.Battle.Tally();
        Assert.True(arena.Alien.IsSurrendering);
    }

    [Fact]
    public void ACrashIsDecidedBeforeTheScriptAndWaveRefusalsAndRecordsTheSurrenderTheTallyMade()
    {
        // Unusable line of fire data refuses a first turn (FirstTurnRefusal, which the crash path does not ask); with no live alien the battle never gets there.
        var rules = SightRules(0, unitExtra: "    autoSurrender: true\n");
        var (campaign, _) = Requested(rules + "\nsurrenderMode: 1\n", "UFO_SUITED");
        Started(campaign);
        campaign.Execute(new BeginBriefing("T", "C"));
        var battle = Battle(campaign);
        foreach (var unit in battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) unit.Status = BattleUnitStatus.Dead;
        battle.Field.VoxelData = new BattleVoxelData(new ushort[16]);
        Assert.NotNull(battle.FirstTurnRefusal());
        var events = campaign.Execute(new ConfirmBriefing()).Events;
        Assert.Contains(events, static raised => raised is BattleOutcomePending { Crash: true });
        Assert.DoesNotContain(events, static raised => raised is CampaignActionBlocked);
    }

    [Fact]
    public void FinishBattleUnitsKeepsWhatAnOutUnitOrAUnitOnNoTileHasAndRemovesBodiesAndSpecialWeapons()
    {
        var arena = Areas(unitExtra: "    civilianRecoveryType: STR_ENGINEER\n");
        BattleItem Own(BattleUnit owner, string slot, bool xcom = true, int? corpse = null)
        {
            var item = new BattleItem(arena.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = owner.Id, Slot = slot, XcomProperty = xcom, CorpseUnitId = corpse };
            arena.Battle.AddItem(item);
            return item;
        }
        BattleUnit Civilian(int id, int x, int y)
        {
            var unit = new BattleUnit(id, BattleFaction.Neutral, BattleController.Ai)
            {
                Stats = arena.Soldier.Stats,
                ArmorId = arena.Alien.ArmorId,
                ArmorSize = 1,
                UnitType = arena.Alien.UnitType,
                Health = 100,
            };
            arena.Battle.AddUnit(unit);
            if (x >= 0) arena.Battle.SetTile(unit, At(x, y));
            return unit;
        }
        // An out civilian keeps its items; one on no tile drops nothing; a conscious one drops the unit it carries (an item that is a body).
        var knockedOut = Civilian(70, 20, 20);
        knockedOut.Status = BattleUnitStatus.Unconscious;
        var keptByOut = Own(knockedOut, "STR_RIGHT_HAND");
        var tileless = Civilian(71, -1, -1);
        var keptByTileless = Own(tileless, "STR_RIGHT_HAND");
        var carrier = Civilian(72, 21, 21);
        var body = Own(carrier, "STR_LEFT_HAND", xcom: false, corpse: knockedOut.Id);
        arena.Battle.FinishBattleUnits();
        Assert.Equal(knockedOut.Id, keptByOut.OwnerUnitId);
        Assert.Equal(tileless.Id, keptByTileless.OwnerUnitId);
        Assert.Null(body.OwnerUnitId);
        Assert.Equal(At(21, 21), body.Tile);

        // A summoned unit that is unconscious or dead takes its body item with it, and its special weapon stops being special and goes too.
        var second = Areas(unitExtra: "    civilianRecoveryType: STR_ENGINEER\n");
        var down = Xcom(second, 60, 20, 20, summoned: true);
        down.Status = BattleUnitStatus.Unconscious;
        var downBody = new BattleItem(second.Battle.TakeItemId(), "GRENADE") { Tile = At(20, 20), CorpseUnitId = down.Id };
        second.Battle.AddItem(downBody);
        var special = new BattleItem(second.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = down.Id, IsSpecialWeapon = true };
        second.Battle.AddItem(special);
        down.SpecialWeaponIds.Add(special.Id);
        second.Battle.FinishBattleUnits();
        Assert.DoesNotContain(downBody, second.Battle.Items);
        Assert.DoesNotContain(special, second.Battle.Items);
    }

    /// <summary>
    /// BattleUnit::addItem: a unit that an item spawned for X-COM is equipped as an alien is, two of a kind and over its strength, and what it brings is not X-COM's, so that it leaves the battle with it
    /// (the branch audit's A-H1).
    /// </summary>
    [Fact]
    public void ASpawnedPlayerUnitBringsItsOwnThingsAndTakesThemAway()
    {
        var arena = Duel(grenade: "spawnUnit: ALIEN\nspawnUnitFaction: 0\nspawnUnitChance: 100\nweight: 200", alienExtra: "    builtInWeapons: [GRENADE, GRENADE]\n",
            more: static rules => rules.Replace("  - type: SMALL_VEHICLE_ARMOR\n    size: 1\n    allowInv: false", "  - type: SMALL_VEHICLE_ARMOR\n    size: 1\n    allowInv: true", StringComparison.Ordinal));
        var spawner = new BattleItem(arena.Battle.TakeItemId(), "GRENADE");
        arena.Battle.AddItem(spawner);
        arena.Battle.PushExplosion(new BattleAttack(BattleActionType.Throw, arena.Soldier, spawner, spawner), BattleCreationScriptTests.Center(22, 22), BattleCreationScriptTests.Center(22, 23));
        arena.Battle.RunStates();
        var spawned = arena.Battle.Units[^1];
        Assert.Equal((BattleFaction.Player, true), (spawned.Faction, spawned.SummonedPlayerUnit));
        var own = arena.Battle.InventoryOf(spawned).Where(static item => !item.IsSpecialWeapon).ToArray();
        Assert.Equal([("GRENADE", false), ("GRENADE", false)], own.Select(static item => (item.ItemType, item.XcomProperty)));
        arena.Battle.FinishBattleUnits();
        Assert.All(own, item => Assert.DoesNotContain(item, arena.Battle.Items));
    }

    [Fact]
    public void ASummonedVipWhoseUnitRuleTheModLacksScoresNothing()
    {
        var arena = Areas(unitExtra: "    value: 7\n");
        arena.Battle.VipEscapeType = 1;
        Xcom(arena, 60, 20, 20, summoned: true, vip: true, unitType: "NO_SUCH_UNIT");
        arena.Battle.TallySummonedVips();
        Assert.Equal((0, 1, 0), (arena.Battle.VipsSaved, arena.Battle.VipsLost, arena.Battle.VipsLostScore));
    }

    [Fact]
    public void TheCraftLabelReadsTheDeploymentsScriptForAnOldSaveAndKeepsTheCraftsForAnUnknownScript()
    {
        // The recorded script is dropped (an old save) or renamed to one the mod lacks; the battle is restored from the changed save.
        BattleState Reloaded(string scriptId)
        {
            var arena = Duel(terrain: WithAreas, more: static rules => WithDeployments(Replaced(rules, "    script: CRAFTED\n    enviroEffects: ENV_SUIT", "    script: BASIC\n    enviroEffects: ENV_SUIT")));
            var snapshot = arena.Campaign.Capture();
            snapshot = snapshot with { Battle = snapshot.Battle! with { MapScriptId = scriptId, MissionType = "ABORT_PLAIN" } };
            return BattleScenario.Battle(CampaignState.Restore(snapshot, arena.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleScenario.TerrainFiles(WithAreas)));
        }
        static BattleAbortView? Abort(BattleState battle) => battle.AbortView(BattleViewer.LocalPlayer);
        // No recorded script: the deployment's own (BASIC, which has no addCraft) labels the entrance.
        Assert.False(Abort(Reloaded(""))!.InCraft);
        // A script the mod lacks leaves the craft's label.
        Assert.True(Abort(Reloaded("NO_SUCH_SCRIPT"))!.InCraft);
    }

    /// <summary>btnAbortClick asks for no unit; whose the named one is, is asked whether it lives or not.</summary>
    [Theory]
    [InlineData(BattleUnitStatus.Standing)]
    [InlineData(BattleUnitStatus.Dead)]
    [InlineData(BattleUnitStatus.Unconscious)]
    public void TheMissionIsAbortedWithAnyUnitOfThePlayersAndWithNoneOfAnothers(BattleUnitStatus status)
    {
        var arena = Areas();
        arena.Soldier.Status = status;
        arena.Alien.Status = status;
        Assert.Equal("battle.selection-unit-unknown", Assert.IsType<CampaignActionBlocked>(Assert.Single(arena.Campaign.Execute(new AbortMission(arena.Alien.Id)).Events)).Code);
        var session = new CampaignSession(arena.Campaign, arena.Campaign)
        {
            Controllers = new BattleUnitControllers(arena.Campaign.GetQuery<IBattleHostQueries>()!),
        };
        using var other = session.Attach(new PlayerId(1));
        Assert.Equal("session.unit-not-controlled", Assert.IsType<CampaignActionBlocked>(Assert.Single(other.Execute(new AbortMission(arena.Soldier.Id)).Events)).Code);
        Assert.Null(arena.Battle.PendingOutcome);
        using var own = session.Attach(PlayerId.Local);
        Assert.IsType<BattleOutcomePending>(Assert.Single(own.Execute(new AbortMission(arena.Soldier.Id)).Events));
    }
}
