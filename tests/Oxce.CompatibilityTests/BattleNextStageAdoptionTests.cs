using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleNextStageTests;
using static Oxce.CompatibilityTests.BattleOutcomeTestSupport;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S8b: the new stage's units and its adoption (<c>BattlescapeGenerator::nextStage</c>, <c>BattlescapeGenerator.cpp:624-769</c>, and <c>BattlescapeState::finishBattle</c>): the X-COM units
/// placed with their new turn, the items that came along on the craft tile, the race, the aliens and civilians deployed, the music, the shade and the light, and <see cref="FinishBattle"/> replacing the
/// battle with the stage in its briefing.
/// </summary>
public sealed class BattleNextStageAdoptionTests
{
    private const string Body = "    width: 20\n    length: 20\n    height: 2\n    terrains: [TEST_TERRAIN]\n    script: BASIC\n";

    private const int Soldier = BattleState.MaximumSoldierId;

    private static Arena Stages(string extra = "", Func<string, string>? rules = null, Func<CampaignSnapshot, CampaignSnapshot>? adjust = null, string mission = "ABORT_STAGE") =>
        Areas(mission, extraDeployments: extra, rules: rules, adjust: adjust);

    private static string Mission(string type, string nextStage) => $"  - type: {type}\n    nextStage: {nextStage}\n    race: RACE_TEST\n{Body}{Data}";

    [Fact]
    public void TheSoldiersArePlacedOnTheNewMapWithTheirNewTurnAndTheStageIsMannedByNewAliens()
    {
        var arena = Stages();
        var soldier = arena.Soldier;
        (soldier.TimeUnits, soldier.Energy, soldier.Kneeled) = (1, 1, true);
        soldier.TurnsSinceStunned = 3;
        soldier.TurnsSinceSeenBy[0] = 0;
        soldier.TileLastSpottedBy[1] = 17;

        var (copy, result) = Run(arena);

        var placed = copy.UnitById(soldier.Id)!;
        Assert.NotNull(placed.Position);
        Assert.Equal(placed.Id, copy.Map.UnitAt(copy.Map.TileIndex(placed.Position!.Value)));
        // The first soldier placed makes the craft tile, which is every soldier's inventory tile and the selected unit's place.
        Assert.Equal(placed.Position, copy.CraftInventoryTile);
        Assert.Equal(copy.CraftInventoryTile, placed.InventoryTile);
        Assert.Equal(soldier.Id, copy.SelectedUnitId);
        // prepareNewTurn(false): the time units are full, the energy regained, a kneeling unit stands, and what the factions knew of it is forgotten.
        Assert.Equal((placed.Stats.TimeUnits, false), (placed.TimeUnits, placed.Kneeled));
        Assert.True(placed.Energy > 1);
        Assert.Equal(byte.MaxValue, placed.TurnsSinceStunned);
        Assert.All(placed.TurnsSinceSeenBy, static since => Assert.Equal(255, since));
        Assert.All(placed.TileLastSpottedBy, static tile => Assert.Equal(-1, tile));
        // The old alien stays in timeout off the map; two new aliens stand on it, of the stage's race, after the old units.
        Assert.Null(copy.UnitById(arena.Alien.Id)!.Position);
        var aliens = copy.Units.Where(unit => unit.Id > arena.Alien.Id && unit.OriginalFaction == BattleFaction.Hostile).ToArray();
        Assert.Equal(2, aliens.Length);
        Assert.All(aliens, static unit => Assert.NotNull(unit.Position));
        Assert.Equal("UFO_ALIENS", copy.ReinforcementsDeployment);
        Assert.Equal(result.WorldShade, copy.GlobalShade);
    }

    [Fact]
    public void TheReinforcementWavesMemoryStartsAgainAtEachStage()
    {
        var arena = Stages();
        var campaign = arena.Campaign;
        var loader = new BattleTerrainLoader(campaign.Content.RuntimeRules.Battle, campaign.BattleTerrainFiles!);
        var snapshot = arena.Battle.Capture() with { ReinforcementsMemory = new Dictionary<string, int> { ["WAVE_A"] = 2 } };
        var copy = BattleState.Restore(snapshot, campaign.Content, loader, "", BattleRestoreCampaign.From(campaign));
        copy.Random = campaign.Random;
        Assert.Equal(2, copy.ReinforcementsMemory["WAVE_A"]);

        BattleNextStage.Run(campaign, copy, Stage, loader);

        Assert.Empty(copy.ReinforcementsMemory);
    }

    [Fact]
    public void AnAbortIsOverOnTheNewStageAndOnlyTheSoldiersInTheExitArePlaced()
    {
        var arena = Stages();
        arena.Battle.SetTile(arena.Soldier, At(12, 12));
        var field = Xcom(arena, Soldier + 50, 20, 20);

        var (copy, _) = Run(arena, aborted: true);

        Assert.False(copy.Aborted);
        Assert.NotNull(copy.UnitById(arena.Soldier.Id)!.Position);
        Assert.Equal(BattleUnitStatus.IgnoreMe, copy.UnitById(field.Id)!.Status);
        Assert.Null(copy.UnitById(field.Id)!.Position);
    }

    [Fact]
    public void TheItemsThatCameAlongLieOnTheCraftTileAndABodyLiesThereToo()
    {
        var arena = Stages();
        KillByXcom(arena.Alien);
        var floor = Floor(arena, 3, 3);
        // An unconscious soldier lying in the field: his body goes on with the soldiers (a dead one goes home), and he lies on the craft tile of the new stage.
        var lying = Xcom(arena, Soldier + 51, 20, 20);
        lying.Position = null;
        lying.SavedPosition = At(20, 20);
        lying.Status = BattleUnitStatus.Unconscious;
        var body = Floor(arena, 20, 20);
        body.CorpseUnitId = lying.Id;

        var (copy, result) = Run(arena);
        var pile = copy.CraftInventoryTile;

        Assert.NotNull(pile);
        Assert.Contains(result.TakeToNextStage, item => item.Id == floor.Id);
        Assert.Contains(result.TakeToNextStage, item => item.Id == body.Id);
        Assert.Equal((pile, "STR_GROUND"), (copy.FindItem(floor.Id)!.Tile, copy.FindItem(floor.Id)!.Slot));
        Assert.Equal(pile, copy.FindItem(body.Id)!.Tile);
        Assert.Equal(pile, copy.UnitById(lying.Id)!.SavedPosition);
        Assert.Null(copy.UnitById(lying.Id)!.Position);
    }

    [Fact]
    public void ANextStageWithNoAlienPlacedOrNoXcomUnitRefusesBeforeAnythingChanges()
    {
        var arena = Stages(extra: "  - type: STAGE_EMPTY\n" + Body + "    race: RACE_TEST\n");
        var stream = arena.Campaign.Random.State;
        var emptied = BattleNextStage.Trial(arena.Campaign, arena.Battle, "STAGE_EMPTY");
        Assert.Equal(("battle.generation-failed", "Map generator encountered an error: no alien units could be placed on the map."), (emptied!.Code, emptied.Text));
        Assert.Equal(stream, arena.Campaign.Random.State);

        // Every soldier fell: nobody is left to place.
        arena.Soldier.Status = BattleUnitStatus.Dead;
        var nobody = BattleNextStage.Trial(arena.Campaign, arena.Battle, "UFO_ALIENS");
        Assert.Equal("Map generator encountered an error: no xcom units could be placed on the map.", nobody!.Text);
        Assert.Equal(stream, arena.Campaign.Random.State);
    }

    [Fact]
    public void TheRaceIsTheDeploymentsAndAStageWithNoneAndNoSiteOrBaseInTheBattlescapeRefuses()
    {
        var arena = Stages(extra: "  - type: STAGE_NORACE\n" + Body + Data);
        var refusal = BattleNextStage.Trial(arena.Campaign, arena.Battle, "STAGE_NORACE");
        Assert.StartsWith("Map generator encountered an error: Unknown race: ", refusal!.Text, StringComparison.Ordinal);
        Assert.Null(BattleNextStage.Trial(arena.Campaign, arena.Battle, "UFO_ALIENS"));
    }

    [Fact]
    public void TheStagesMusicShadeAndLightAreSetAndTheOldMusicGoesWhenItHasNone()
    {
        var arena = Stages(extra: "  - type: STAGE_SOUND\n" + Body + "    race: RACE_TEST\n    shade: 3\n    music: [STAGE_TRACK]\n" + Data);
        arena.Battle.Music = "OLD_TRACK";
        var (copy, _) = Run(arena, stage: "STAGE_SOUND");
        Assert.Equal(("STAGE_TRACK", 3), (copy.Music, copy.GlobalShade));

        var (silent, _) = Run(arena);
        Assert.Equal("", silent.Music);
    }

    [Fact]
    public void ANextStageFinishesTheBattleIntoTheNextStagesBriefingWithTheDebriefingNotRun()
    {
        var arena = Stages();
        Win(arena);
        var expectedRandom = ExpectedStreamAfterTheStage(arena, "UFO_ALIENS");
        var soldierId = arena.Soldier.Id;
        var base0 = arena.Campaign.Capture().Bases[0];
        // What the players set in the stage before goes on, over the option that the next battle would start with.
        arena.Battle.Options = arena.Battle.Options with { Pathing = arena.Battle.Options.Pathing with { AutoCombat = true, AutoCombatSwitches = new Dictionary<int, bool> { [1] = false } } };
        arena.Soldier.LeeroyJenkins = true;

        var result = arena.Campaign.Execute(new FinishBattle());

        var started = Assert.IsType<BattleStarted>(Assert.Single(result.Events));
        Assert.Equal(("UFO_ALIENS", "UFO_ALIENS"), (started.MissionType, started.DeploymentId));
        Assert.Equal(expectedRandom, arena.Campaign.Random.State);
        var next = Live(arena);
        Assert.NotSame(arena.Battle, next);
        Assert.Equal((BattlePhase.Briefing, "UFO_ALIENS", 0), (next.Phase, next.MissionType, next.Turn));
        Assert.Null(next.PendingOutcome);
        Assert.True(next.BriefingOpened);
        Assert.NotNull(next.UnitById(soldierId)!.Position);
        Assert.Equal((true, false, true), (next.Options.Pathing.AutoCombatOf(BattleController.Human(0)), next.Options.Pathing.AutoCombatOf(BattleController.Human(1)), next.UnitById(soldierId)!.LeeroyJenkins));
        Assert.Equal(soldierId, next.SelectedUnitId);
        Assert.False(next.Aborted);
        // The campaign still has its battle: the debriefing did not run, the soldier is as he was and the save is allowed in the briefing.
        Assert.Equal(base0.Soldiers.Select(static soldier => soldier.Personal!.Armor), arena.Campaign.Capture().Bases[0].Soldiers.Select(static soldier => soldier.Personal!.Armor));
        Assert.NotNull(arena.Campaign.GetQuery<IBattleBriefingQuery>()!.QueryBriefing());
        Assert.Null(arena.Campaign.QuerySaveRefusal());

        // The stage saved in its briefing reloads alike (the load's own sight-free state aside).
        var saved = arena.Campaign.Capture().Battle!;
        var loader = new BattleTerrainLoader(arena.Campaign.Content.RuntimeRules.Battle, arena.Campaign.BattleTerrainFiles!);
        var reloaded = BattleState.Restore(saved, arena.Campaign.Content, loader, "", BattleRestoreCampaign.From(arena.Campaign)).Capture();
        Assert.Equivalent(BattleSaveUnitTests.SightFree(BattleSaveUnitTests.Loaded(saved)), BattleSaveUnitTests.SightFree(reloaded), strict: true);

        // The stage plays on from the briefing as any battle does.
        Assert.DoesNotContain(arena.Campaign.Execute(new ConfirmBriefing()).Events, static raised => raised is CampaignActionBlocked);
        Assert.Equal(BattlePhase.Inventory, Live(arena).Phase);
        Assert.DoesNotContain(arena.Campaign.Execute(new StartFirstTurn()).Events, static raised => raised is CampaignActionBlocked);
        Assert.Equal((BattlePhase.InProgress, 1), (Live(arena).Phase, Live(arena).Turn));
    }

    private static ulong ExpectedStreamAfterTheStage(Arena arena, string stage)
    {
        var before = arena.Campaign.Random.State;
        Run(arena, stage: stage);
        var after = arena.Campaign.Random.State;
        arena.Campaign.Random.Restore(before);
        return after;
    }

    [Fact]
    public void ANextStageThatCannotBeGeneratedRefusesTheFinishWithNothingChangedAndTheStreamPutBack()
    {
        var arena = Stages(extra: Mission("MULTI", "STAGE_EMPTY") + "  - type: STAGE_EMPTY\n" + Body + "    race: RACE_TEST\n", mission: "MULTI");
        Win(arena);
        var before = arena.Campaign.Capture();
        var stream = arena.Campaign.Random.State;
        Assert.Equal("battle.generation-failed", Refusal(arena.Campaign.Execute(new FinishBattle())));
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
        Assert.Equal(stream, arena.Campaign.Random.State);
        Assert.Same(arena.Battle, Live(arena));
        Assert.NotNull(arena.Battle.PendingOutcome);
    }

    [Fact]
    public void ASoldiersArmorTheStageTransformsIsAppliedToTheCampaignRememberingTheOriginalOnlyOnce()
    {
        const string Env = "  - type: STAGE_ENV\n    race: RACE_TEST\n    enviroEffects: ENV_STAGE\n" + Body + Data;
        // The soldier of the fixture already wears an armor the first stage transformed, and remembers the one before it.
        var chained = Stages(extra: Mission("MULTI", "STAGE_ENV") + Env, rules: Transforming("SUIT: FLOAT_SUIT"), mission: "MULTI");
        var before = Personal(chained);
        Assert.Equal(("SUIT", "ARMOR"), (before.Armor, before.TransformedArmor));
        Win(chained);

        Assert.IsType<BattleStarted>(Assert.Single(chained.Campaign.Execute(new FinishBattle()).Events));

        var after = Personal(chained);
        Assert.Equal(("FLOAT_SUIT", "ARMOR"), (after.Armor, after.TransformedArmor));
        Assert.Equal("FLOAT_SUIT", Live(chained).UnitById(chained.Soldier.Id)!.ArmorId);

        // One that remembers none remembers the armor he wore before this change.
        var fresh = Stages(extra: Mission("MULTI", "STAGE_ENV") + Env, rules: Transforming("SUIT: FLOAT_SUIT"), mission: "MULTI");
        Assert.True(fresh.Campaign.ChangeSoldier(fresh.Soldier.Id, personal => personal with { TransformedArmor = "" }));
        Win(fresh);
        Assert.IsType<BattleStarted>(Assert.Single(fresh.Campaign.Execute(new FinishBattle()).Events));
        var first = Personal(fresh);
        Assert.Equal(("FLOAT_SUIT", "SUIT"), (first.Armor, first.TransformedArmor));
    }

    [Fact]
    public void TheStageKeepsTheOrderOfTheLiveItemListsAndOfASoldiersInventoryWhereALoadWouldSortThemById()
    {
        var arena = Stages();
        // The live item list holds the clip (the higher ID) before the rifle, and the soldier's inventory vector the rifle (picked up first, in the reference's order) before the clip: a load sorts both by ID.
        var rifle = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "GUN");
        var clip = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "CLIP");
        Assert.True(rifle.Id < clip.Id);
        foreach (var (item, slotX) in new[] { (clip, 0), (rifle, 1) })
        {
            arena.Battle.AddItem(item);
            (item.OwnerUnitId, item.Slot, item.SlotX) = (arena.Soldier.Id, "STR_BACK_PACK", slotX);
        }
        (rifle.ArrivalOrder, clip.ArrivalOrder) = (arena.Battle.NextArrival(), arena.Battle.NextArrival());
        var liveOrder = arena.Battle.Items.Select(static item => item.Id).ToArray();
        Assert.True(Array.IndexOf(liveOrder, clip.Id) < Array.IndexOf(liveOrder, rifle.Id));
        Win(arena);

        Assert.IsType<BattleStarted>(Assert.Single(arena.Campaign.Execute(new FinishBattle()).Events));

        var next = Live(arena);
        var carried = next.OrderedInventoryOf(next.UnitById(arena.Soldier.Id)!).Select(static item => item.Id).Where(id => id == rifle.Id || id == clip.Id).ToArray();
        Assert.Equal([rifle.Id, clip.Id], carried);
        var nextOrder = next.Items.Select(static item => item.Id).ToArray();
        Assert.True(Array.IndexOf(nextOrder, clip.Id) < Array.IndexOf(nextOrder, rifle.Id));
    }

    [Fact]
    public void TheStageForgetsWhatTheUnitsSawAndBurnedAndWhatTheFactionsSpottedAndTheCheat()
    {
        var arena = Stages();
        var soldier = arena.Soldier;
        var alien = arena.Alien;

        var (copy, _) = Run(arena, prepare: copy =>
        {
            copy.IsCheating = true;
            foreach (var unit in copy.Units)
            {
                unit.Fire = 4;
                unit.AddToVisibleUnits(unit == copy.UnitById(soldier.Id) ? alien.Id : soldier.Id);
                unit.AddVisibleTile(3);
                unit.AddLofTile(4);
                unit.TurnsSinceSpotted.Fill(3);
                unit.TurnsLeftSpottedForSnipers.Fill(2);
                unit.TileLastSpottedForBlindShotBy.Fill(9);
            }
        });

        Assert.False(copy.IsCheating);
        var placed = copy.UnitById(soldier.Id)!;
        foreach (var unit in new[] { placed, copy.UnitById(alien.Id)! })
        {
            Assert.Equal(0, unit.Fire);
            Assert.Empty(unit.VisibleUnits);
            Assert.Empty(unit.VisibleTiles);
            Assert.Empty(unit.LofTiles);
        }
        // The soldier placed on the new map starts it unspotted: nobody has seen him and no sniper waits for him.
        Assert.All(placed.TurnsSinceSpotted, static since => Assert.Equal(255, since));
        Assert.All(placed.TurnsLeftSpottedForSnipers, static left => Assert.Equal(0, left));
        Assert.All(placed.TileLastSpottedForBlindShotBy, static tile => Assert.Equal(-1, tile));
    }

    private static SoldierPersonalState Personal(Arena arena) =>
        arena.Campaign.Capture().Bases[0].Soldiers.Single(soldier => soldier.Id == arena.Soldier.Id).Personal!;
}
