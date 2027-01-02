using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 3 S3: the briefing and the first turn. <c>BriefingState</c> (the constructor's names and its button),
/// <c>BattlescapeGame::spawnFromPrimedItems</c> and <c>tallyUnits</c>, <c>NextTurnState</c>'s turn-0 work (bug hunt mode,
/// reinforcements), <c>SavedBattleGame::startFirstTurn</c> with <c>randomizeItemLocations</c>, <c>resetUnitTiles</c> and
/// <c>BattleUnit::prepareNewTurn(false)</c> (<c>src/Battlescape/BriefingState.cpp</c>, <c>NextTurnState.cpp</c>,
/// <c>BattlescapeGame.cpp</c> and <c>src/Savegame/SavedBattleGame.cpp</c> at 4df3a5e).
/// </summary>
public sealed class BattleFirstTurnTests
{
    private static (CampaignState Campaign, BattleState Battle) Begun(string? rules = null, string deployment = "UFO_SCOUT")
    {
        var (campaign, _) = Requested(rules ?? Rules, deployment);
        Started(campaign);
        return (campaign, Battle(campaign));
    }

    private static T Event<T>(CampaignState campaign, ICampaignCommand command) where T : ICampaignEvent
    {
        var events = campaign.Execute(command).Events;
        Assert.Equal("", events.OfType<CampaignActionBlocked>().SingleOrDefault()?.Reason ?? "");
        return Assert.IsType<T>(Assert.Single(events));
    }

    private static CampaignState ToInventory(string? rules = null, string deployment = "UFO_SCOUT")
    {
        var (campaign, _) = Begun(rules, deployment);
        Event<BriefingOpened>(campaign, new BeginBriefing("UFO-1", "SHIP"));
        Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
        return campaign;
    }

    private static BattleUnit Soldier(BattleState battle) => battle.Units.First(static unit => unit.SoldierId is not null);

    /// <summary>The ARMORY block's grenades primed to explode at the start, spawning an alien and a clip.</summary>
    private static string SpawnRules(int chance = 100, string fuse = "0", int faction = 1, string unit = "ALIEN") => Rules
        .Replace("fuseTimers: {GRENADE: [3, 3]}", $"fuseTimers: {{GRENADE: [{fuse}, {fuse}]}}", StringComparison.Ordinal)
        .Replace("- type: GRENADE\n    battleType: 4\n    weight: 1",
            $"- type: GRENADE\n    battleType: 4\n    weight: 1\n    spawnUnit: {unit}\n    spawnUnitFaction: {faction}\n    spawnUnitChance: {chance}\n    spawnItem: CLIP\n    spawnItemChance: {chance}",
            StringComparison.Ordinal);

    [Fact]
    public void TheBriefingNamesTheTargetAndTheCraftAndEachBattleIsBriefedOnce()
    {
        var (campaign, battle) = Begun();
        Assert.Equal(("", "", BattlePhase.Briefing), (battle.TargetName, battle.CraftOrBaseName, battle.Phase));
        var briefing = campaign.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!;
        Assert.Equal(("STR_UFO_GROUND_ASSAULT", "STR_UFO_GROUND_ASSAULT_BRIEFING", "", ""),
            (briefing.Title, briefing.Description, briefing.TargetName, briefing.CraftOrBaseName));

        // BriefingState's constructor: the destination's name and the craft line (the client composes both with its language).
        Assert.Equal(new BriefingOpened("UFO-1", "Craft SHIP-1"), Event<BriefingOpened>(campaign, new BeginBriefing("UFO-1", "Craft SHIP-1")));
        Assert.Equal(("UFO-1", "Craft SHIP-1"), (battle.TargetName, battle.CraftOrBaseName));
        Assert.Equal("battle.briefing-already-open", Refusal(campaign, new BeginBriefing("other", "other")));
        Assert.Equal("UFO-1", battle.TargetName);
        // A craft without a destination leaves the target as it was.
        var (second, other) = Begun();
        Event<BriefingOpened>(second, new BeginBriefing("", "Craft SHIP-1"));
        Assert.Equal(("", "Craft SHIP-1"), (other.TargetName, other.CraftOrBaseName));
        Assert.Equal(new BattleBriefing("STR_UFO_GROUND_ASSAULT", "STR_UFO_GROUND_ASSAULT_BRIEFING", "GMDEFEND", "BACK16.SCR", "", 0, 0, true, true, false,
            "", "Craft SHIP-1", BattlePhase.Briefing), second.GetQuery<IBattleBriefingQuery>()!.QueryBriefing());
    }

    [Fact]
    public void AModsOperationNamesReplaceTheTargetFromTheBattlesOwnStream()
    {
        var rules = Rules + "\noperationNamesFirst: [ALPHA, BETA, GAMMA]\noperationNamesLast: [ONE, TWO]\n";
        var (campaign, battle) = Begun(rules);
        var before = campaign.Random.State;
        Event<BriefingOpened>(campaign, new BeginBriefing("UFO-1", "SHIP"));
        // RNG::seedless: the game's stream is untouched.
        Assert.Equal(before, campaign.Random.State);
        Assert.Matches("^(ALPHA|BETA|GAMMA) (ONE|TWO)$", battle.TargetName);
        Assert.Equal("SHIP", battle.CraftOrBaseName);
        Assert.True(campaign.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!.OperationName);
        // The same campaign picks the same name.
        var (again, repeated) = Begun(rules);
        Event<BriefingOpened>(again, new BeginBriefing("UFO-1", "SHIP"));
        Assert.Equal(battle.TargetName, repeated.TargetName);
        // Without last names the first name stands alone.
        var (single, alone) = Begun(rules.Replace("operationNamesLast: [ONE, TWO]", "operationNamesLast: []", StringComparison.Ordinal));
        Event<BriefingOpened>(single, new BeginBriefing("UFO-1", "SHIP"));
        Assert.Matches("^(ALPHA|BETA|GAMMA)$", alone.TargetName);
    }

    [Fact]
    public void TheBriefingScreenReadsTheDeploymentsBriefingData()
    {
        var rules = Rules.Replace("""
              - type: UFO_ALIENS
                width: 20
            """.Replace("\r\n", "\n", StringComparison.Ordinal), """
              - type: UFO_ALIENS
                briefing: {palette: 3, textOffset: 5, title: STR_CUSTOM_TITLE, desc: STR_CUSTOM_DESC, music: GMCUSTOM, background: BACK99.SCR, cutscene: CUT, showCraft: false, showTarget: false}
                width: 20
            """.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.NotEqual(Rules, rules);
        var (campaign, _) = Begun(rules, "UFO_ALIENS");
        Assert.Equal(new BattleBriefing("STR_CUSTOM_TITLE", "STR_CUSTOM_DESC", "GMCUSTOM", "BACK99.SCR", "CUT", 3, 5, false, false, false, "", "",
            BattlePhase.Briefing), campaign.GetQuery<IBattleBriefingQuery>()!.QueryBriefing());
        // A briefing with only some keys keeps the others' defaults.
        var partial = rules.Replace("title: STR_CUSTOM_TITLE, ", "", StringComparison.Ordinal).Replace("desc: STR_CUSTOM_DESC, ", "", StringComparison.Ordinal);
        var (second, _) = Begun(partial, "UFO_ALIENS");
        var data = second.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!;
        Assert.Equal(("STR_UFO_GROUND_ASSAULT", "STR_UFO_GROUND_ASSAULT_BRIEFING", "GMCUSTOM"), (data.Title, data.Description, data.Music));
    }

    [Fact]
    public void TheRulesCarryTheBugHuntBriefingReinforcementAndSpawnValues()
    {
        var rules = Rules.Replace("  - type: UFO_SCOUT\n    width", "  - type: UFO_SCOUT\n    briefing: {title: STR_T, desc: STR_D, music: M, background: B.SCR, cutscene: C, palette: 2, textOffset: 4, showCraft: false, showTarget: false}\n    reinforcements: [{type: WAVE, minDifficulty: 1, maxDifficulty: 3, objectiveDestroyed: true, turns: [2, 5], minTurn: 3, maxTurn: 9, executionOdds: 40, maxRuns: 2}, {type: DEFAULTS}]\n    width", StringComparison.Ordinal)
            .Replace("  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR", "  - type: ALIEN\n    energyRecovery: 12\n    armor: SMALL_VEHICLE_ARMOR", StringComparison.Ordinal)
            + "\nbughuntMaxEnemies: 5\nbughuntRank: 2\nbughuntLowMorale: 10\nbughuntTimeUnitsLeft: 20\noperationNamesFirst: [A]\noperationNamesLast: [B]\n";
        Assert.NotEqual(Rules, rules);
        var (campaign, battle) = Begun(rules);
        var catalog = campaign.Content.RuntimeRules;
        Assert.Equal((5, 2, 10, 20, 999), (catalog.Campaign.BughuntMaxEnemies, catalog.Campaign.BughuntRank, catalog.Campaign.BughuntLowMorale,
            catalog.Campaign.BughuntTimeUnitsLeft, catalog.Campaign.BughuntMinTurn));
        Assert.Equal(["A"], catalog.Campaign.OperationNamesFirst);
        Assert.Equal(["B"], catalog.Campaign.OperationNamesLast);
        Assert.Equal(12, catalog.BattleUnit("ALIEN").EnergyRecovery);
        var deployment = catalog.AlienDeployments[catalog.AlienDeployments.GetRequired("UFO_SCOUT")].Value.Battle;
        Assert.Equal(new RuntimeBriefing(2, 4, "STR_T", "STR_D", "M", "B.SCR", "C", false, false), deployment.Briefing);
        Assert.Equal(2, deployment.Reinforcements.Count);
        Assert.Equal(("WAVE", 1, 3, true, 3, 9, 40, 2), (deployment.Reinforcements[0].Type, deployment.Reinforcements[0].MinimumDifficulty, deployment.Reinforcements[0].MaximumDifficulty,
            deployment.Reinforcements[0].ObjectiveDestroyed, deployment.Reinforcements[0].MinimumTurn, deployment.Reinforcements[0].MaximumTurn, deployment.Reinforcements[0].ExecutionOdds,
            deployment.Reinforcements[0].MaximumRuns));
        Assert.Equal([2, 5], deployment.Reinforcements[0].Turns);
        Assert.Equal(("DEFAULTS", 0, 4, false, 0, -1, 100, -1), (deployment.Reinforcements[1].Type, deployment.Reinforcements[1].MinimumDifficulty, deployment.Reinforcements[1].MaximumDifficulty,
            deployment.Reinforcements[1].ObjectiveDestroyed, deployment.Reinforcements[1].MinimumTurn, deployment.Reinforcements[1].MaximumTurn, deployment.Reinforcements[1].ExecutionOdds,
            deployment.Reinforcements[1].MaximumRuns));
        Assert.Empty(deployment.Reinforcements[1].Turns);
        // The unit rule's energy recovery is every unit's energy regeneration; a soldier's is a third of its initial time units.
        Assert.All(battle.Units.Where(static unit => unit.UnitType == "ALIEN"), static unit => Assert.Equal(12, unit.EnergyRegeneration));
        Assert.Equal(Soldier(battle).EnergyRegeneration, campaign.Capture().Bases[0].Soldiers.Single(state => state.Id == Soldier(battle).SoldierId).Personal!.InitialStats["tu"] / 3);
        // The item's spawn values: chances default to specialChance.
        var items = SpawnRules(chance: 30);
        var spawning = Begun(items, "UFO_ARMORY").Campaign.Content.RuntimeRules.BattleItem("GRENADE");
        Assert.Equal(("ALIEN", "CLIP", 1, 30, 30, true), (spawning.SpawnUnit, spawning.SpawnItem, spawning.SpawnUnitFaction, spawning.SpawnUnitChance,
            spawning.SpawnItemChance, spawning.Spawns));
        var plain = Begun(Rules, "UFO_ARMORY").Campaign.Content.RuntimeRules.BattleItem("GRENADE");
        Assert.Equal(("", "", -1, 100, 100, false), (plain.SpawnUnit, plain.SpawnItem, plain.SpawnUnitFaction, plain.SpawnUnitChance, plain.SpawnItemChance, plain.Spawns));
    }

    [Fact]
    public void ABriefingGoesThroughItsStepsInOrderAndAnythingElseIsRefused()
    {
        var (campaign, battle) = Begun();
        Assert.Equal("battle.not-before-first-turn", Refusal(campaign, new StartFirstTurn()));
        // The preview is a battle mode of its own.
        Assert.Equal("battle.in-progress", Refusal(campaign, new StartBattle()));
        Assert.Equal(BattlePhase.Briefing, campaign.GetQuery<IBattleQuery>()!.QueryBattle(BattleViewer.LocalPlayer)!.Phase);

        Assert.Equal(new BriefingConfirmed(0, 0), Event<BriefingConfirmed>(campaign, new ConfirmBriefing()));
        Assert.Equal(BattlePhase.Inventory, battle.Phase);
        Assert.Equal("battle.not-in-briefing", Refusal(campaign, new ConfirmBriefing()));
        Assert.Equal("battle.not-in-briefing", Refusal(campaign, new BeginBriefing("a", "b")));
        Assert.Equal(0, battle.Turn);

        Assert.Equal(new BattleFirstTurnStarted(battle.SelectedUnitId!.Value) { LayoutsSaved = 1 }, Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn()));
        Assert.Equal((1, BattlePhase.InProgress), (battle.Turn, battle.Phase));
        // Played through: no briefing any more, and the first turn is not started twice.
        Assert.Null(campaign.GetQuery<IBattleBriefingQuery>()!.QueryBriefing());
        Assert.Equal("battle.not-before-first-turn", Refusal(campaign, new StartFirstTurn()));
        Assert.Equal("battle.not-in-briefing", Refusal(campaign, new ConfirmBriefing()));
    }

    [Fact]
    public void ThePreviewIsRefusedAtBattleStartAndNothingChanges()
    {
        var (campaign, _) = Requested(Rules);
        var before = campaign.Capture();
        Assert.Equal("battle.preview-unsupported", Refusal(campaign, new StartBattle(Preview: true)));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.NotNull(campaign.GetQuery<ICampaignLandingQuery>()!.QueryDeploymentRequest());
        Started(campaign);
    }

    [Fact]
    public void ASpawnedAlienHasTheStatisticsOfTheCampaignsDifficultyReadFromTheBattlesLink()
    {
        var (campaign, battle) = Begun(SpawnRules(), "UFO_ARMORY");
        Assert.Equal(CampaignDifficulty.Veteran, campaign.Difficulty);
        var nextUnit = battle.Units[^1].Id + 1;
        Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
        // Veteran, as for an alien of the generator: 10% TU growth times coefficient 2 then +5 (50 to 65), firing halved (61 to 30). Beginner would leave 50 and 61.
        var spawned = battle.Units.Where(unit => unit.Id >= nextUnit).ToArray();
        Assert.NotEmpty(spawned);
        Assert.All(spawned, unit => Assert.Equal((65, 30), (unit.Stats.TimeUnits, (int)unit.Stats.Firing)));
    }

    [Fact]
    public void PrimedSpawnItemsSpawnTheirUnitAndItemAndLeaveTheGameWhateverTheChance()
    {
        var (campaign, battle) = Begun(SpawnRules(), "UFO_ARMORY");
        var primed = battle.Items.Where(static item => item.ItemType == "GRENADE" && item.Tile is not null).ToArray();
        Assert.Equal([0, 0], primed.Select(static item => item.FuseTimer));
        Assert.All(primed, static item => Assert.True(item.FuseEnabled));
        var aliens = battle.Units.Count(static unit => unit.Faction == BattleFaction.Hostile);
        var clips = battle.Items.Count(static item => item.ItemType == "CLIP" && item.Tile is not null);
        var nextItem = battle.NextItemId;
        var nextUnit = battle.Units[^1].Id + 1;
        var tiles = primed.Select(static item => item.Tile!.Value).ToArray();

        Assert.Equal(new BriefingConfirmed(2, 2), Event<BriefingConfirmed>(campaign, new ConfirmBriefing()));
        Assert.DoesNotContain(battle.Items, static item => item.ItemType == "GRENADE" && item.Tile is not null);
        Assert.Equal(aliens + 2, battle.Units.Count(static unit => unit.Faction == BattleFaction.Hostile));
        Assert.Equal(clips + 2, battle.Items.Count(static item => item.ItemType == "CLIP" && item.Tile is not null));
        // createTempUnit: the next unit ID after the last; the spawned aliens stand on or beside the grenade, hidden, with no time units.
        var spawned = battle.Units.Where(unit => unit.Id >= nextUnit).ToArray();
        Assert.Equal([nextUnit, nextUnit + 1], spawned.Select(static unit => unit.Id));
        Assert.All(spawned, unit =>
        {
            Assert.Equal((BattleFaction.Hostile, BattleFaction.Hostile, "ALIEN", 0), (unit.Faction, unit.OriginalFaction, unit.UnitType, unit.TimeUnits));
            Assert.False(unit.IsSpottedBy(BattleFaction.Player));
            Assert.NotNull(unit.Ai);
            Assert.Contains(tiles, tile => Math.Abs(tile.X - unit.Position!.Value.X) <= 1 && Math.Abs(tile.Y - unit.Position!.Value.Y) <= 1);
            Assert.Equal(unit.Position, battle.Map.PositionOf(battle.Map.TileIndex(unit.Position!.Value)));
            Assert.Equal(unit.Id, battle.Map.UnitAt(battle.Map.TileIndex(unit.Position!.Value)));
        });
        // The spawned clips lie on the grenades' tiles and remember no owner; the grenades' IDs stay used.
        var newClips = battle.Items.Where(item => item.Id >= nextItem && item.ItemType == "CLIP").ToArray();
        Assert.Equal(2, newClips.Length);
        Assert.Equal(tiles, newClips.Select(static item => item.Tile!.Value));
        Assert.All(newClips, static item => Assert.Null(item.PreviousOwnerUnitId));
        battle.Validate();
    }

    [Fact]
    public void ASpawnThatFailsItsChanceStillRemovesThePrimedItem()
    {
        var (campaign, battle) = Begun(SpawnRules(chance: 0), "UFO_ARMORY");
        var units = battle.Units.Count;
        var random = campaign.Random.State;
        Assert.Equal(new BriefingConfirmed(0, 0), Event<BriefingConfirmed>(campaign, new ConfirmBriefing()));
        Assert.Equal(units, battle.Units.Count);
        Assert.DoesNotContain(battle.Items, static item => item.ItemType == "GRENADE" && item.Tile is not null);
        // Each of the four chances (a unit and an item per grenade) drew once.
        var expected = new SplitMix64RandomSource(random);
        for (var draw = 0; draw < 4; draw++) expected.NextInclusive(0, 99);
        Assert.Equal(expected.State, campaign.Random.State);
    }

    [Fact]
    public void OnlyGrenadesPrimedForTheStartSpawn()
    {
        // A fuse still running (3) and an unprimed grenade (-1) spawn nothing and stay.
        foreach (var fuse in new[] { "3", "-1" })
        {
            var (campaign, battle) = Begun(SpawnRules(fuse: fuse), "UFO_ARMORY");
            var items = battle.Items.Count;
            Assert.Equal(new BriefingConfirmed(0, 0), Event<BriefingConfirmed>(campaign, new ConfirmBriefing()));
            Assert.Equal(items, battle.Items.Count);
        }
        // An X-COM grenade spawns nothing, and neither does one without a spawn rule.
        var (xcom, owned) = Begun(SpawnRules(), "UFO_ARMORY");
        foreach (var item in owned.Items.Where(static item => item.ItemType == "GRENADE")) item.XcomProperty = true;
        Assert.Equal(new BriefingConfirmed(0, 0), Event<BriefingConfirmed>(xcom, new ConfirmBriefing()));
        Assert.Equal(2, owned.Items.Count(static item => item.ItemType == "GRENADE"));
        var (plain, unruled) = Begun(Rules.Replace("fuseTimers: {GRENADE: [3, 3]}", "fuseTimers: {GRENADE: [0, 0]}", StringComparison.Ordinal), "UFO_ARMORY");
        Assert.Equal(new BriefingConfirmed(0, 0), Event<BriefingConfirmed>(plain, new ConfirmBriefing()));
        Assert.Equal(2, unruled.Items.Count(static item => item.ItemType == "GRENADE"));
    }

    [Fact]
    public void ASpawnOnATileWithoutAFloorQueuesItsUnitAndTheFirstTurnLandsIt()
    {
        // applyGravity queues the spawned unit at the briefing; the fall (a landing, on level 0) runs when the first turn starts.
        var (campaign, battle) = Begun(SpawnRules(), "UFO_ARMORY");
        var grenades = battle.Items.Where(static item => item.ItemType == "GRENADE" && item.Tile is not null).ToArray();
        grenades[1].XcomProperty = true;
        var tile = grenades[0].Tile!.Value;
        battle.Map.SetPart(battle.Map.TileIndex(tile), BattleTilePart.Floor, -1, -1);
        Event<BriefingOpened>(campaign, new BeginBriefing("UFO-1", "SHIP"));
        Assert.Equal(new BriefingConfirmed(1, 1), Event<BriefingConfirmed>(campaign, new ConfirmBriefing()));
        var spawned = battle.Units[^1];
        Assert.Equal(tile, spawned.Position);
        Assert.True(spawned.HaveNoFloorBelow);
        Assert.Same(spawned, Assert.Single(battle.FallingUnits));
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        Assert.Empty(battle.FallingUnits);
        Assert.Equal(tile, spawned.Position);
    }

    [Fact]
    public void ASpawnedItemOnATileAboveLevelZeroWithoutAFloorDropsToTheFloorBelow()
    {
        var (campaign, battle) = Begun(SpawnRules(unit: ""), "UFO_ARMORY");
        var grenade = battle.Items.First(static item => item.ItemType == "GRENADE" && item.Tile is not null);
        var tile = grenade.Tile!.Value;
        var upper = tile with { Z = 1 };
        Assert.True(battle.Map.Contains(upper));
        battle.Map.SetPart(battle.Map.TileIndex(upper), BattleTilePart.Floor, -1, -1);
        grenade.Tile = upper;
        Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
        // The clip the grenade spawned lay on its tile and fell to level 0.
        var clip = battle.Items.Last(static item => item.ItemType == "CLIP" && item.Tile is not null);
        Assert.Equal(tile.Z, clip.Tile!.Value.Z);
        Assert.Empty(battle.ItemsOnTile(upper));
    }

    private static (CampaignState Campaign, BattleState Battle, BattleUnit Alien, BattlePosition Ground) AlienOverAHole(string? rules = null)
    {
        var campaign = ToInventory(rules);
        var battle = Battle(campaign);
        var alien = battle.Units.First(static unit => unit.OriginalFaction == BattleFaction.Hostile && unit.Position is not null);
        var ground = alien.Position!.Value;
        var upper = ground with { Z = 1 };
        battle.Map.SetPart(battle.Map.TileIndex(upper), BattleTilePart.Floor, -1, -1);
        battle.SetTile(alien, upper);
        Assert.True(alien.HaveNoFloorBelow);
        return (campaign, battle, alien, ground);
    }

    [Fact]
    public void AUnitInTheAirFallsWhenTheFirstTurnStarts()
    {
        var (campaign, battle, alien, ground) = AlienOverAHole();
        Assert.True(battle.HasFloorlessWalker());
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        Assert.Equal((ground, false), (alien.Position, alien.HaveNoFloorBelow));
        Assert.Empty(battle.FallingUnits);
        Assert.Equal(battle.Map.UnitAt(battle.Map.TileIndex(ground)), alien.Id);
    }

    [Fact]
    public void AFloorBurningAlienInTheAirFallsAndLandsAtTheFirstTurnLikeAnyOther()
    {
        var rules = Rules.Replace("  - type: SMALL_VEHICLE_ARMOR\n", "  - type: SMALL_VEHICLE_ARMOR\n    specab: 2\n", StringComparison.Ordinal);
        var (campaign, battle, alien, ground) = AlienOverAHole(rules);
        // The floor it lands on has no voxels in this map (the hit finds nothing to burn), and the first turn starts.
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        Assert.Equal((ground, BattlePhase.InProgress, 1), (alien.Position, battle.Phase, battle.Turn));
        Assert.Empty(battle.FallingUnits);
    }

    [Fact]
    public void ABriefingWhoseSpawnBurnsTheFloorItLandsOnIsConfirmedLikeAnyOther()
    {
        var rules = SpawnRules().Replace("  - type: SMALL_VEHICLE_ARMOR\n", "  - type: SMALL_VEHICLE_ARMOR\n    specab: 2\n", StringComparison.Ordinal);
        var (campaign, battle) = Begun(rules, "UFO_ARMORY");
        var grenades = battle.Items.Where(static item => item.ItemType == "GRENADE" && item.Tile is not null).ToArray();
        grenades[1].XcomProperty = true;
        var tile = grenades[0].Tile!.Value;
        battle.Map.SetPart(battle.Map.TileIndex(tile), BattleTilePart.Floor, -1, -1);
        Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
        Assert.NotEqual(BattlePhase.Briefing, battle.Phase);
        // The spawned unit waits to fall until the first turn, where it lands and its ability burns the (voxel-less) floor.
        Assert.Single(battle.FallingUnits);
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        Assert.Empty(battle.FallingUnits);
    }

    private static void KillTheAliens(BattleState battle)
    {
        foreach (var unit in battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) unit.Status = BattleUnitStatus.Dead;
    }

    [Fact]
    public void ABattleWhoseOnlyLiveAliensComeFromPrimedSpawnsIsPlayed()
    {
        // BriefingState::btnOkClick spawns from the primed items first and counts the aliens after.
        var (campaign, battle) = Begun(SpawnRules(), "UFO_ARMORY");
        KillTheAliens(battle);
        Assert.Equal(0, battle.Tally().LiveAliens);
        Assert.Equal(new BriefingConfirmed(2, 2), Event<BriefingConfirmed>(campaign, new ConfirmBriefing()));
        Assert.Equal(2, battle.Tally().LiveAliens);
        Assert.Equal(BattlePhase.Inventory, battle.Phase);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(0, true)]
    public void TheTrialsOfTheBriefingChangeNothingOfTheCampaign(int faction, bool crash)
    {
        // Every unit that is made counts in a tag of the campaign. The briefing tries its primed spawns on copies (whether the crash comes, and whether a spawned unit is refused);
        // the campaign then is what the same steps without a trial make of it, with the stream and the tag.
        var rules = SpawnRules(faction: faction) + "\nextended:\n  tags:\n    GeoscapeGame: {GEO: int}\n  scripts:\n    createUnit:\n      - new: counts-units\n        offset: 1\n        code: |\n" +
            "          var ptre GeoscapeGame g; var int a; battle_game.getGeoscapeGame g; g.getTag a Tag.GEO; add a 1; g.setTag Tag.GEO a; return;\n";
        var (campaign, battle) = Begun(rules, "UFO_ARMORY");
        var (plain, steps) = Begun(rules, "UFO_ARMORY");
        KillTheAliens(battle);
        KillTheAliens(steps);
        StrategicWorldTestSupport.AssertSameState(plain.Capture(), campaign.Capture());
        var made = campaign.ScriptValue("Tag.GEO");
        Assert.Equal(battle.Units.Count, made);

        Assert.Equal(crash, campaign.Execute(new ConfirmBriefing()).Events.OfType<BattleOutcomePending>().Any());
        steps.OpenBattlescape();
        steps.AutoCombatOpens();
        steps.SpawnFromPrimedItems(plain.Content);
        if (crash)
        {
            steps.Tally();
            steps.RecordAliensCrash();
        }
        else
        {
            steps.CheckBugHuntMode();
            steps.RunReinforcements((int)plain.Difficulty);
            steps.EnterInventory();
        }
        Assert.Equal(made + 2, campaign.ScriptValue("Tag.GEO"));
        StrategicWorldTestSupport.AssertSameState(plain.Capture(), campaign.Capture());
    }

    [Fact]
    public void ABattleWithoutLiveAliensAfterItsSpawnsEndsInTheAliensCrash()
    {
        // No alien alive and no spawn that could add one: nothing spawns at all, or the spawn is X-COM's, or its chance is 0. BriefingState::btnOkClick spawns,
        // tallies and pushes AliensCrashState (no battlescape, no first turn, no finishBattle): the outcome is recorded as a crash, not aborted, with no count.
        foreach (var rules in new[] { Rules.Replace("fuseTimers: {GRENADE: [3, 3]}", "fuseTimers: {GRENADE: [0, 0]}", StringComparison.Ordinal),
                     SpawnRules(faction: 0), SpawnRules(faction: 2), SpawnRules(chance: 0) })
        {
            var (campaign, battle) = Begun(rules, "UFO_ARMORY");
            KillTheAliens(battle);
            var events = campaign.Execute(new ConfirmBriefing()).Events;
            Assert.IsType<BriefingConfirmed>(events[0]);
            Assert.Equal(new BattleOutcomePending(false, false, 0) { Crash = true }, Assert.IsType<BattleOutcomePending>(events[1]));
            Assert.Equal(2, events.Count);
            Assert.Equal(new BattleOutcome(false, false, 0, Crash: true), battle.PendingOutcome);
            Assert.False(battle.Aborted);
            Assert.Equal(BattlePhase.Briefing, battle.Phase);
            // Nothing runs after the crash: the confirmation is not repeated, and the battle is not saved.
            Assert.Equal("battle.outcome-pending", Refusal(campaign, new ConfirmBriefing()));
            Assert.Equal(BattleFlowReasons.OutcomePending.Text, campaign.QuerySaveRefusal());
        }
        // A spawn that might add an alien but does not (one chance in a hundred): the spawn is made, and the briefing ends in the crash; when the draw does succeed
        // the battle is played.
        var refused = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var (campaign, battle) = Begun(SpawnRules(chance: 1), "UFO_ARMORY");
            KillTheAliens(battle);
            campaign.Random.Restore(seed);
            var events = campaign.Execute(new ConfirmBriefing()).Events;
            if (events.OfType<BattleOutcomePending>().SingleOrDefault() is { } crash)
            {
                refused++;
                Assert.True(crash.Crash);
                Assert.Equal(BattlePhase.Briefing, battle.Phase);
                Assert.Equal(0, battle.Tally().LiveAliens);
            }
            else
            {
                Assert.True(battle.Tally().LiveAliens > 0);
                Assert.Null(battle.PendingOutcome);
            }
        }
        Assert.True(refused > 0);
    }

    [Fact]
    public void TheBriefingsConfirmationTakesOutTheUnitsPastTheOutThreshold()
    {
        // The battlescape's constructor runs checkForCasualties before the briefing's spawn (a hidden explosion): a unit with no health is dead, one whose
        // stun reaches its health is unconscious, and one with a spawn unit turns into it, whatever its status was.
        foreach (var (make, status) in new (Action<BattleUnit>, BattleUnitStatus)[]
        {
            (static unit => unit.Health = 0, BattleUnitStatus.Dead),
            (static unit => unit.StunLevel = unit.Health, BattleUnitStatus.Unconscious),
            (static unit => { unit.Status = BattleUnitStatus.Unconscious; unit.Health = 0; }, BattleUnitStatus.Dead),
        })
        {
            var (campaign, battle) = Begun();
            var alien = battle.Units.First(static unit => unit.OriginalFaction == BattleFaction.Hostile);
            make(alien);
            var others = battle.Units.Count(unit => unit != alien && unit.OriginalFaction == BattleFaction.Hostile && !unit.IsOut);
            var events = campaign.Execute(new ConfirmBriefing()).Events;
            // A battle whose only alien fell has none left to fight: it ends in the crash.
            Assert.IsType<BriefingConfirmed>(events[0]);
            Assert.Equal(others == 0, events.OfType<BattleOutcomePending>().Any(static outcome => outcome.Crash));
            Assert.Equal(status, alien.Status);
            Assert.Null(alien.Position);
        }
        // A unit that is out already (dead, or unconscious with the stun over its health) and a removed unit are not casualties.
        var (second, other) = Begun();
        var victim = other.Units.First(static unit => unit.OriginalFaction == BattleFaction.Hostile);
        victim.Health = 10;
        victim.StunLevel = 12;
        victim.Status = BattleUnitStatus.Unconscious;
        Assert.Empty(other.OpenBattlescape());
        victim.Status = BattleUnitStatus.IgnoreMe;
        Assert.Empty(other.OpenBattlescape());
    }

    [Fact]
    public void ARunningBattleOpenedWithACasualtyTakesItOutWhenItIsLoaded()
    {
        // The battlescape's constructor runs checkForCasualties for a loaded battle too.
        var campaign = ToInventory();
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        var battle = Battle(campaign);
        Assert.Null(campaign.Execute(new SelectNextUnit(battle.SelectedUnitId!.Value, false)).Events.OfType<CampaignActionBlocked>().FirstOrDefault());
        var alien = battle.Units.First(static unit => unit.OriginalFaction == BattleFaction.Hostile);
        alien.Health = 0;
        var restored = CampaignState.Restore(campaign.Capture(), campaign.Content, new SplitMix64RandomSource(3), TerrainFiles());
        var loaded = Battle(restored).UnitById(alien.Id)!;
        Assert.Equal(BattleUnitStatus.Dead, loaded.Status);
        Assert.Null(restored.Execute(new SelectNextUnit(Battle(restored).SelectedUnitId!.Value, false)).Events.OfType<CampaignActionBlocked>().FirstOrDefault());
    }

    [Fact]
    public void ASpawnWithoutAlienItemLevelsIsRefusedAsBrokenContent()
    {
        var (campaign, battle) = Begun(SpawnRules(), "UFO_ARMORY");
        battle.AlienItemLevel = 5;
        Assert.Equal("battle.generation-failed", Refusal(campaign, new ConfirmBriefing()));
        Assert.Equal(2, battle.Items.Count(static item => item.ItemType == "GRENADE" && item.Tile is not null));
    }

    [Fact]
    public void AReinforcementWaveOfTheFirstTurnDeploysAtTheBriefingAndOnlyAWaveTheReferenceCouldNotDeployIsRefused()
    {
        string Waves(string wave) => Rules.Replace("""
              - type: UFO_SCOUT
                width: 20
            """.Replace("\r\n", "\n", StringComparison.Ordinal), $"""
              - type: UFO_SCOUT
                reinforcements: [{wave}]
                width: 20
            """.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);

        // Waves that cannot run now: later turns, a turn list without 0, another difficulty, an objective not destroyed.
        foreach (var wave in new[]
        {
            "{type: LATER, minTurn: 3}", "{type: LIST, turns: [2, 4]}", "{type: HARD, minDifficulty: 4}", "{type: EASY, maxDifficulty: -1}",
            "{type: OBJECTIVE, objectiveDestroyed: true}",
            "{type: NEVER, maxRuns: 0}",
        })
        {
            var (campaign, _) = Begun(Waves(wave));
            Assert.IsType<BriefingConfirmed>(Assert.Single(campaign.Execute(new ConfirmBriefing()).Events));
        }
        // Waves that pass at turn 0 and bring no unit change nothing but the runs they remember: no limits, a turn list with 0, a range holding 0, a wave that
        // has run its times (the odds are drawn first).
        foreach (var wave in new[]
        {
            "{type: NOW}", "{type: LIST, turns: [0, 3]}", "{type: RANGE, minTurn: 0, maxTurn: 2, executionOdds: 10}", "{type: ONCE, maxRuns: 1}", "{type: ODDS, maxRuns: 0, executionOdds: 10}",
        })
        {
            var (campaign, battle) = Begun(Waves(wave));
            var units = battle.Units.Count;
            Assert.IsType<BriefingConfirmed>(Assert.Single(campaign.Execute(new ConfirmBriefing()).Events));
            Assert.Equal(units, battle.Units.Count);
        }
        // A wave with a group brings its unit at the briefing, with no alert, and remembers the run; a destroyed objective releases an objective wave.
        const string Group = "useSpawnNodes: false, mapBlockFilterType: 0, data: [{customUnitType: ALIEN, lowQty: 1, highQty: 1, itemSets: [[]]}]";
        var (arriving, arrived) = Begun(Waves("{type: NOW, " + Group + "}"));
        var count = arrived.Units.Count;
        var result = arriving.Execute(new ConfirmBriefing());
        Assert.IsType<BriefingConfirmed>(Assert.Single(result.Events));
        Assert.Equal((count + 1, 1), (arrived.Units.Count, arrived.ReinforcementsMemory["NOW"]));
        Assert.Equal(BattleFaction.Hostile, arrived.Units[^1].Faction);
        var (objective, goal) = Begun(Waves("{type: OBJECTIVE, objectiveDestroyed: true, " + Group + "}"));
        goal.ObjectiveCount = 1;
        goal.ObjectivesDestroyed = 1;
        count = goal.Units.Count;
        Assert.IsType<BriefingConfirmed>(Assert.Single(objective.Execute(new ConfirmBriefing()).Events));
        Assert.Equal(count + 1, goal.Units.Count);
        // A wave the reference would fail on refuses the briefing before anything changes.
        var (broken, held) = Begun(Waves("{type: NOW, useSpawnNodes: false, data: [{customUnitType: NO_SUCH_UNIT, lowQty: 1, highQty: 1, itemSets: [[]]}]}"));
        var state = broken.Random.State;
        Assert.Equal("battle.reinforcements-invalid", Refusal(broken, new ConfirmBriefing()));
        Assert.Equal((state, BattlePhase.Briefing), (broken.Random.State, held.Phase));
        // A wave of the first turn that came to its odds keeps the inventory phase from being saved (a reloaded briefing would run it a second time) until the
        // first turn starts; a wave of another turn does not.
        var (saving, _) = Begun(Waves("{type: NOW, " + Group + "}"));
        Assert.Null(saving.QuerySaveRefusal());
        Assert.IsType<BriefingConfirmed>(Assert.Single(saving.Execute(new ConfirmBriefing()).Events));
        Assert.Equal(BattleFlowReasons.SaveAfterStartWavesUnsupported.Text, saving.QuerySaveRefusal());
        Event<BattleFirstTurnStarted>(saving, new StartFirstTurn());
        Assert.Null(saving.QuerySaveRefusal());
        var (waiting, _) = Begun(Waves("{type: LATER, turns: [3], " + Group + "}"));
        Assert.IsType<BriefingConfirmed>(Assert.Single(waiting.Execute(new ConfirmBriefing()).Events));
        Assert.Null(waiting.QuerySaveRefusal());
    }

    [Fact]
    public void BugHuntModeStartsWhenFewHiddenPowerlessAliensAreLeft()
    {
        // The deployment's minimum turn is 1; the aliens (UFO_ALIENS: two, with a gun and a clip) are 50 time units strong.
        var rules = Rules.Replace("  - type: UFO_ALIENS\n    width", "  - type: UFO_ALIENS\n    bughuntMinTurn: 1\n    width", StringComparison.Ordinal);
        bool Hunt(Action<BattleState>? adjust = null, string? ruleText = null)
        {
            var (campaign, battle) = Begun(ruleText ?? rules, "UFO_ALIENS");
            Assert.Equal((false, ruleText == Rules ? 999 : 1), (battle.BughuntMode, battle.BughuntMinTurn));
            foreach (var alien in battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) alien.Rank = 3;
            adjust?.Invoke(battle);
            Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
            return battle.BughuntMode;
        }

        IEnumerable<BattleUnit> Aliens(BattleState battle) => battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile);

        // Armed, but with more than 60% of the rule's 50 time units: powerless; all hidden, no leaders, two enemies at most.
        Assert.True(Hunt(battle => Assert.All(Aliens(battle), alien => Assert.Contains(battle.InventoryOf(alien), static item => item.Slot == "STR_RIGHT_HAND"))));
        Assert.True(Hunt(battle => Assert.All(Aliens(battle), static alien => alien.Morale = 39)));
        Assert.True(Hunt(battle => Assert.All(Aliens(battle), static alien => alien.TimeUnits = 31)));
        // One fit alien (armed, morale 40 or more, 30 time units or fewer) keeps the hunt off, as does a visible one, a leader or a third enemy.
        Assert.False(Hunt(battle => Aliens(battle).First().TimeUnits = 30));
        Assert.False(Hunt(battle => Aliens(battle).First().SetSpottedBy(BattleFaction.Player, true)));
        Assert.False(Hunt(battle => Aliens(battle).First().Rank = 0));
        // An unspotted alien X-COM's mind control holds, or one in always visible armor, is seen (BattleUnit::getVisible).
        Assert.False(Hunt(battle =>
        {
            var alien = Aliens(battle).First();
            alien.HomeController = alien.Controller;
            alien.Faction = BattleFaction.Player;
            alien.Controller = battle.Units.First(static unit => unit.OriginalFaction == BattleFaction.Player).Controller;
        }));
        Assert.False(Hunt(ruleText: rules.Replace("  - type: SMALL_VEHICLE_ARMOR\n", "  - type: SMALL_VEHICLE_ARMOR\n    alwaysVisible: true\n", StringComparison.Ordinal)));
        Assert.False(Hunt(battle =>
        {
            foreach (var alien in Aliens(battle).ToArray())
            {
                var copy = new BattleUnit(alien.Id + 500, BattleFaction.Hostile, BattleController.Ai) { Stats = alien.Stats, Rank = 3, Health = 10, ArmorId = alien.ArmorId };
                battle.AddUnit(copy);
            }
        }));
        // Out units are not counted, and an unarmed alien is powerless whatever its time units.
        Assert.True(Hunt(battle =>
        {
            foreach (var item in battle.Items.Where(static item => item.Slot is "STR_RIGHT_HAND" or "STR_LEFT_HAND")) item.Slot = "STR_BELT";
            Aliens(battle).First().TimeUnits = 1;
        }));
        // The mod's minimum turn (999 without the deployment's) is far away.
        Assert.False(Hunt(ruleText: Rules));
    }

    [Fact]
    public void TheFirstTurnStartsTheXcomSideAndRefreshesItsUnits()
    {
        var campaign = ToInventory();
        var battle = Battle(campaign);
        var soldier = Soldier(battle);
        var aliens = battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile).Select(static unit => (unit.Id, unit.TimeUnits)).ToArray();
        soldier.DontReselect = true;
        soldier.AiMedikitUsed = true;
        soldier.MotionPoints = 7;
        soldier.IsSurrendering = true;
        soldier.AddMeleeAttacker(99);
        soldier.Kneeled = true;
        soldier.TurnsSinceStunned = 4;
        soldier.TimeUnits = 10;
        soldier.Energy = 1;
        var maximum = soldier.Stats;

        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        Assert.Equal((1, BattleFaction.Player, BattlePhase.InProgress), (battle.Turn, battle.Side, battle.Phase));
        Assert.Equal((false, false, 0, false, false, 5), (soldier.DontReselect, soldier.AiMedikitUsed, soldier.MotionPoints, soldier.IsSurrendering,
            soldier.Kneeled, soldier.TurnsSinceStunned));
        Assert.Empty(soldier.MeleeAttackedBy);
        // The default recovery gives the unit's time units back (up to its maximum, less encumbrance) and its energy regeneration.
        var weight = new UnitEquipment(battle, campaign.Content.RuntimeRules, battle.Seedless).CarriedWeight(soldier);
        var encumbrance = maximum.Strength / (float)weight;
        var expectedTime = Math.Min(maximum.TimeUnits, 10 + maximum.TimeUnits);
        if (encumbrance < 1) expectedTime = (int)(encumbrance * expectedTime);
        Assert.Equal((expectedTime, Math.Min(maximum.Stamina, 1 + soldier.EnergyRegeneration)), (soldier.TimeUnits, soldier.Energy));
        // The aliens are not prepared by the first turn.
        Assert.Equal(aliens, battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile).Select(static unit => (unit.Id, unit.TimeUnits)));
        Assert.Equal(1, campaign.GetQuery<IBattleQuery>()!.QueryBattle(BattleViewer.LocalPlayer)!.Turn);
    }

    /// <summary>The soldier's time units and energy after the first turn of a battle in <paramref name="rules"/> (its soldiers with <paramref name="bonus"/>, if any), from 0 time units and 1 energy.</summary>
    private static (int TimeUnits, int Energy) FirstTurnRecovery(string rules, string? bonus = null)
    {
        var (campaign, _) = Requested(rules, adjust: snapshot => bonus is null ? snapshot : snapshot with
        {
            Bases = [snapshot.Bases[0] with { Soldiers = [.. snapshot.Bases[0].Soldiers.Select(soldier => soldier with
            {
                Personal = soldier.Personal! with { TransformationBonuses = new Dictionary<string, int> { [bonus] = 1 } },
            })] }, .. snapshot.Bases.Skip(1)],
        });
        Started(campaign);
        Event<BriefingOpened>(campaign, new BeginBriefing("UFO-1", "SHIP"));
        Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
        var soldier = Soldier(Battle(campaign));
        soldier.TimeUnits = 0;
        soldier.Energy = 1;
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        return (soldier.TimeUnits, soldier.Energy);
    }

    [Fact]
    public void AnArmorsRecoveryWrittenAsCodeRunsAtTheFirstTurnAsItsCoefficientsDo()
    {
        var (_, probed) = Begun();
        var armor = Soldier(probed).ArmorId;
        string Armor(string recovery) => Rules.Replace("\narmors:\n", $"\narmors:\n  - type: {armor}\n    recovery: {recovery}\n", StringComparison.Ordinal);
        var coefficients = FirstTurnRecovery(Armor("{time: {flatOne: 7}, energy: {flatOne: 3}}"));
        Assert.Equal((7, 3), (coefficients.TimeUnits, coefficients.Energy - 1));
        Assert.Equal(coefficients, FirstTurnRecovery(Armor("{time: \"add bonus 7; return bonus;\", energy: \"add bonus 3; return bonus;\"}")));
        // The script reads the external bonus (what the soldier's bonuses summed, 0 here).
        Assert.Equal((0, 1), FirstTurnRecovery(Armor("{time: \"mul bonus 5; return bonus;\", energy: \"mul bonus 5; return bonus;\"}")));
    }

    private static string RecoveryEventOf(string parser, string code, int offset = 1) =>
        "\nextended:\n  scripts:\n    PARSER:\n      - new: global-PARSER\n        offset: OFFSET\n        code: |\n          CODE\n"
            .Replace("PARSER", parser, StringComparison.Ordinal).Replace("OFFSET", offset.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("CODE", code, StringComparison.Ordinal);

    [Theory]
    [InlineData("timeRecoveryBonusStats")]
    [InlineData("energyRecoveryBonusStats")]
    public void ATimeOrEnergyRecoveryEventRunsAroundTheArmorsRecoveryAtTheFirstTurn(string parser)
    {
        var plain = FirstTurnRecovery(Rules);
        var cut = FirstTurnRecovery(Rules + RecoveryEventOf(parser, "set bonus 0; return bonus;"));
        Assert.Equal(parser.StartsWith("time", StringComparison.Ordinal) ? (0, plain.Energy) : (plain.TimeUnits, 1), cut);
        // An event before the armor's coefficients reads the external bonus (0) and the coefficients then add their terms to what it left.
        Assert.Equal(plain, FirstTurnRecovery(Rules + RecoveryEventOf(parser, "set bonus 0; return bonus;", offset: -1)));
    }

    [Theory]
    [InlineData("timeSoldierRecoveryBonusStats")]
    [InlineData("energySoldierRecoveryBonusStats")]
    public void ASoldierRecoveryEventRunsForEachBonusOfTheSoldier(string parser)
    {
        // The event runs once for each bonus of the soldier (the fixture's soldier has its commendation's besides): it adds 4 to what each recovers in the parser's stat.
        const string Bonus = "\nsoldierBonuses:\n  - name: BONUS_TEST\n    recovery: {time: {flatOne: 1}, energy: {flatOne: 1}}\n";
        var baseline = FirstTurnRecovery(Rules + Bonus, "BONUS_TEST");
        var with = FirstTurnRecovery(Rules + Bonus + RecoveryEventOf(parser, parser.StartsWith("time", StringComparison.Ordinal) ? "sub bonus 4; return bonus;" : "add bonus 4; return bonus;"), "BONUS_TEST");
        if (parser.StartsWith("time", StringComparison.Ordinal)) // The baseline's recovery of 1 is clamped at the maximum, so the two bonuses' (1 - 4) + (0 - 4) leave the maximum less 7.
            Assert.Equal(baseline.TimeUnits - 7, with.TimeUnits);
        else Assert.Equal(baseline.Energy + 8, with.Energy);
    }

    [Fact]
    public void ASoldierBonusRecoveryCountsAtTheFirstTurnThroughTheCommand()
    {
        var rules = Rules + "\nsoldierBonuses:\n  - name: BONUS_TEST\n    recovery: {time: {flatOne: -7}}\n";
        var (campaign, _) = Requested(rules, adjust: static snapshot => snapshot with
        {
            Bases = [snapshot.Bases[0] with { Soldiers = [.. snapshot.Bases[0].Soldiers.Select(static soldier => soldier with
            {
                Personal = soldier.Personal! with { TransformationBonuses = new Dictionary<string, int> { ["BONUS_TEST"] = 1 } },
            })] }, .. snapshot.Bases.Skip(1)],
        });
        Started(campaign);
        Event<BriefingOpened>(campaign, new BeginBriefing("UFO-1", "SHIP"));
        Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
        var battle = Battle(campaign);
        var soldier = Soldier(battle);
        soldier.TimeUnits = 0;
        var maximum = soldier.Stats;
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        // The default recovery gives every time unit back; the bonus takes 7 off (less encumbrance, as the default's own test).
        var weight = new UnitEquipment(battle, campaign.Content.RuntimeRules, battle.Seedless).CarriedWeight(soldier);
        var encumbrance = maximum.Strength / (float)weight;
        var expected = maximum.TimeUnits - 7;
        if (encumbrance < 1) expected = (int)(encumbrance * expected);
        Assert.Equal(expected, soldier.TimeUnits);
    }

    [Fact]
    public void EncumbranceAndLegWoundsCutTheRecoveredTimeUnits()
    {
        var campaign = ToInventory();
        var battle = Battle(campaign);
        var soldier = Soldier(battle);
        var weight = new UnitEquipment(battle, campaign.Content.RuntimeRules, battle.Seedless).CarriedWeight(soldier);
        Assert.True(weight > 0);
        // A unit that carries more than its strength lets: strength 1 against the weight.
        soldier.Stats = soldier.Stats with { Strength = 1 };
        soldier.TimeUnits = 0;
        soldier.FatalWounds[4] = 1;
        soldier.FatalWounds[5] = 1;
        var maximum = soldier.Stats.TimeUnits;
        var recovered = (int)(1f / weight * maximum);
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        // Two leg wounds: 20% off.
        Assert.Equal(recovered - recovered * 20 / 100, soldier.TimeUnits);
    }

    [Fact]
    public void UnitsThatAreOutOrIgnoredAndAControlledUnitSkipThePreparation()
    {
        var campaign = ToInventory();
        var battle = Battle(campaign);
        var template = Soldier(battle);
        BattleUnit Extra(int id, BattleUnitStatus status, BattleFaction faction = BattleFaction.Player, BattleFaction original = BattleFaction.Player)
        {
            var unit = new BattleUnit(id, faction, BattleController.Human(0)) { Stats = template.Stats, ArmorId = template.ArmorId, UnitType = template.UnitType, SoldierId = template.SoldierId };
            unit.OriginalFaction = original;
            unit.Status = status;
            unit.TimeUnits = 5;
            unit.Energy = 5;
            unit.DontReselect = true;
            battle.AddUnit(unit);
            return unit;
        }

        var dead = Extra(900, BattleUnitStatus.Dead);
        var unconscious = Extra(901, BattleUnitStatus.Unconscious);
        var ignored = Extra(902, BattleUnitStatus.IgnoreMe);
        // A mind-controlled soldier returns to its side and recovers nothing.
        var controlled = Extra(903, BattleUnitStatus.Standing, BattleFaction.Hostile);
        controlled.Ai = new BattleAiState(BattleFaction.Hostile, controlled.TimeUnits);
        // Unconscious units over the out threshold neither wake nor skip: give it none to wake.
        unconscious.Health = 0;
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        Assert.All(new[] { dead, unconscious, ignored }, unit => Assert.Equal((5, 5, true), (unit.TimeUnits, unit.Energy, unit.DontReselect)));
        Assert.Equal((BattleFaction.Player, 5, 5, false, null), (controlled.Faction, controlled.TimeUnits, controlled.Energy, controlled.DontReselect,
            controlled.Ai));
    }

    [Fact]
    public void TheUnitStandingOnTheInventoryTileIsSelectedAfterTheTilesAreReset()
    {
        var campaign = ToInventory();
        var battle = Battle(campaign);
        var first = Soldier(battle);
        var template = first;
        var second = new BattleUnit(901, BattleFaction.Player, BattleController.Human(0)) { Stats = template.Stats, ArmorId = template.ArmorId, UnitType = template.UnitType, SoldierId = template.SoldierId };
        battle.AddUnit(second);
        // Two units claim one tile; resetUnitTiles gives it to the later one, and the selection follows.
        second.Position = first.Position;
        Assert.Equal(first.Id, battle.SelectedUnitId);
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        Assert.Equal(901, battle.SelectedUnitId);
        Assert.Equal(901, battle.Map.UnitAt(battle.Map.TileIndex(first.Position!.Value)));
    }

    [Fact]
    public void TheInventoryTilesGroundItemsGoToSeededStorageTilesAndTheTileLeavesTheStorageSpace()
    {
        var campaign = ToInventory();
        var battle = Battle(campaign);
        var pile = Soldier(battle).Position!.Value;
        battle.CraftInventoryTile = pile;
        var pileItems = battle.Items.Where(item => item.Tile == pile).ToArray();
        if (pileItems.Length == 0)
        {
            foreach (var type in new[] { "GUN", "CLIP", "GRENADE" }) new UnitEquipment(battle, campaign.Content.RuntimeRules, battle.Seedless).CreateItemForTile(type, pile);
            pileItems = [.. battle.Items.Where(item => item.Tile == pile)];
        }
        var storage = new[] { new BattlePosition(1, 1, 0), pile, new BattlePosition(2, 2, 0), new BattlePosition(3, 3, 0) };
        battle.StorageSpace = storage;
        var elsewhere = battle.Items.Where(item => item.Tile is not null && item.Tile != pile).Select(static item => (item.Id, item.Tile)).ToArray();

        var expected = new SplitMix64RandomSource(campaign.Random.State);
        var remaining = storage.Where(position => position != pile).ToArray();
        var destinations = pileItems.Select(_ => remaining[expected.NextInclusive(0, remaining.Length - 1)]).ToArray();

        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        Assert.Equal(remaining, battle.StorageSpace);
        Assert.Equal(destinations, pileItems.Select(static item => item.Tile!.Value));
        Assert.Equal(expected.State, campaign.Random.State);
        Assert.Equal(elsewhere, battle.Items.Where(item => elsewhere.Any(other => other.Id == item.Id)).Select(static item => (item.Id, item.Tile)));
    }

    [Fact]
    public void WithAUnitOffThePileSelectedTheFirstTurnScattersThePileAndSelectsTheUnitOnIt()
    {
        var campaign = ToInventory();
        var battle = Battle(campaign);
        var first = Soldier(battle);
        var pile = first.Position!.Value;
        Assert.Equal((pile, pile), (battle.CraftInventoryTile, first.InventoryTile));
        // The player tabbed to a second soldier that stands beside the pile; its tile before the game is the pile too.
        var second = new BattleUnit(901, BattleFaction.Player, BattleController.Human(0))
        {
            Stats = first.Stats,
            ArmorId = first.ArmorId,
            UnitType = first.UnitType,
            SoldierId = first.SoldierId,
            Position = pile with { X = pile.X + 1 },
            InventoryTile = pile,
        };
        battle.AddUnit(second);
        battle.SelectedUnitId = second.Id;
        var equipment = new UnitEquipment(battle, campaign.Content.RuntimeRules, battle.Seedless);
        BattleItem[] pileItems = [equipment.CreateItemForTile("GUN", pile), equipment.CreateItemForTile("CLIP", pile)];
        var storage = new BattlePosition(1, 1, 0);
        battle.StorageSpace = [pile, storage];

        Assert.Equal(first.Id, Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn()).SelectedUnitId);
        Assert.Equal([storage], battle.StorageSpace);
        Assert.All(pileItems, item => Assert.Equal(storage, item.Tile));
        Assert.Equal(((BattlePosition?)null, (BattlePosition?)null), (first.InventoryTile, second.InventoryTile));
        Assert.Equal(second.Id, battle.Map.UnitAt(battle.Map.TileIndex(second.Position!.Value)));
    }

    [Fact]
    public void ASpawnedUnitOrItemWithANewTurnScriptConfirmsTheBriefingAndRunsItAtTheFirstTurn()
    {
        // Rules only the spawn uses: the battle had none of them before its primed grenades spawn.
        var armor = "\narmors:\n  - type: SPAWN_ARMOR\n    size: 1\n    allowInv: false\n    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [0]\n" +
            "    scripts:\n      newTurnUnit: |\n        unit.setMorale 44;\n        return;\n";
        var unit = SpawnRules(unit: "SPAWNED").Replace("\narmors:\n", armor, StringComparison.Ordinal)
            .Replace("\nunits:\n", "\nunits:\n  - type: SPAWNED\n    armor: SPAWN_ARMOR\n    stats: {tu: 50}\n", StringComparison.Ordinal);
        var item = SpawnRules().Replace("spawnItem: CLIP", "spawnItem: SPAWN_CLIP", StringComparison.Ordinal)
            .Replace("\nitems:\n", "\nitems:\n  - type: SPAWN_CLIP\n    battleType: 2\n    scripts:\n      newTurnItem: |\n        return;\n", StringComparison.Ordinal);
        foreach (var rules in new[] { unit, item })
        {
            Assert.NotEqual(SpawnRules(), rules);
            var (campaign, battle) = Begun(rules, "UFO_ARMORY");
            Event<BriefingOpened>(campaign, new BeginBriefing("UFO-1", "SHIP"));
            Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
            Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
            Assert.Equal(BattlePhase.InProgress, battle.Phase);
            // The spawned unit's armor script ran at the first turn (the spawn of the primed grenade is a unit of the armor).
            if (rules == unit) Assert.Contains(battle.Units, spawned => spawned.ArmorId == "SPAWN_ARMOR" && spawned.Morale == 44);
        }
    }

    [Fact]
    public void WithoutAStorageSpaceTheGroundItemsStayAndNoDrawIsSpent()
    {
        var campaign = ToInventory();
        var battle = Battle(campaign);
        var tiles = battle.Items.Select(static item => item.Tile).ToArray();
        var random = campaign.Random.State;
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        Assert.Equal(tiles, battle.Items.Select(static item => item.Tile));
        Assert.Equal(random, campaign.Random.State);
    }

    [Fact]
    public void ABattleWithoutLiveSoldiersEndsAtTheFirstTurnsClose()
    {
        // startFirstTurn runs, and NextTurnState::close finishes the battle at once: not aborted, no unit in the exit.
        var campaign = ToInventory();
        var battle = Battle(campaign);
        Soldier(battle).Status = BattleUnitStatus.Dead;
        var events = campaign.Execute(new StartFirstTurn()).Events;
        Assert.IsType<BattleFirstTurnStarted>(events[0]);
        Assert.Equal(new BattleOutcomePending(false, false, 0), Assert.IsType<BattleOutcomePending>(events[1]));
        Assert.Equal(2, events.Count);
        Assert.Equal((1, BattlePhase.InProgress), (battle.Turn, battle.Phase));
        Assert.Equal(new BattleOutcome(false, false, 0), battle.PendingOutcome);
        Assert.Equal("battle.outcome-pending", Refusal(campaign, new EndTurn(battle.Units.First(static unit => unit.OriginalFaction == BattleFaction.Player).Id)));
        Assert.Equal(BattleFlowReasons.OutcomePending.Text, campaign.QuerySaveRefusal());
    }

    [Fact]
    public void ABoundNewTurnScriptRunsAtTheFirstTurn()
    {
        foreach (var (section, script) in new[]
        {
            ("armors", "  - type: SMALL_VEHICLE_ARMOR\n    scripts:\n      newTurnUnit: |\n        unit.setMorale 44;\n        return;"),
            ("items", "  - type: GUN\n    scripts:\n      newTurnItem: |\n        return;"),
        })
        {
            var rules = Rules.Replace($"\n{section}:\n", $"\n{section}:\n{script}\n", StringComparison.Ordinal);
            Assert.NotEqual(Rules, rules);
            var (campaign, battle) = Begun(rules, "UFO_ALIENS");
            Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
            Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
            Assert.Equal((BattlePhase.InProgress, 1), (battle.Phase, battle.Turn));
            if (section == "armors") Assert.Contains(battle.Units, unit => unit.ArmorId == "SMALL_VEHICLE_ARMOR" && unit.Morale == 44);
        }
    }

    [Fact]
    public void AnUnconsciousUnitThatWouldWakeOrAnInfectedUnitIsDealtWithByTheFirstTurn()
    {
        // newTurnUpdateScripts: reviveUnconsciousUnits(false) and convertInfected.
        var campaign = ToInventory();
        var battle = Battle(campaign);
        var alien = battle.Units.First(static unit => unit.OriginalFaction == BattleFaction.Hostile);
        alien.Status = BattleUnitStatus.Unconscious;
        alien.Health = 10;
        alien.StunLevel = 3;
        var position = alien.Position;
        alien.Position = null;
        alien.SavedPosition = position!.Value;
        battle.Map.SetUnitAt(battle.Map.TileIndex(position.Value), null);
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        Assert.Equal((BattleUnitStatus.Standing, position, true), (alien.Status, alien.Position, alien.TimeUnits > 0));

        // Still stunned out: it stays unconscious and the turn starts.
        campaign = ToInventory();
        battle = Battle(campaign);
        alien = battle.Units.First(static unit => unit.OriginalFaction == BattleFaction.Hostile);
        alien.Status = BattleUnitStatus.Unconscious;
        alien.Health = 10;
        alien.StunLevel = 10;
        battle.Map.SetUnitAt(battle.Map.TileIndex(alien.Position!.Value), null);
        alien.Position = null;
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        Assert.Equal(BattleUnitStatus.Unconscious, alien.Status);
    }

    [Fact]
    public void ABattleSavedAfterItsFirstTurnReloadsIntoTheBattlescapeWithoutABriefing()
    {
        var campaign = ToInventory();
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        Assert.Null(campaign.QuerySaveRefusal());
        var snapshot = campaign.Capture();
        Assert.Equal(1, snapshot.Battle!.Turn);
        var restored = CampaignState.Restore(snapshot, campaign.Content, new SplitMix64RandomSource(3), TerrainFiles());
        var overview = restored.GetQuery<IBattleQuery>()!.QueryBattle(BattleViewer.LocalPlayer)!;
        Assert.Equal((1, BattlePhase.InProgress), (overview.Turn, overview.Phase));
        Assert.Null(restored.GetQuery<IBattleBriefingQuery>()!.QueryBriefing());
        Assert.Equal("battle.not-in-briefing", Refusal(restored, new ConfirmBriefing()));
        Assert.Equal("battle.not-before-first-turn", Refusal(restored, new StartFirstTurn()));
    }

    [Fact]
    public void ABattleSavedBeforeItsFirstTurnReloadsIntoTheBriefing()
    {
        // The reference cannot save there; the port can, and the battle is briefed again (ADR 0039).
        var (campaign, _) = Begun();
        Event<BriefingOpened>(campaign, new BeginBriefing("UFO-1", "SHIP"));
        Assert.Null(campaign.QuerySaveRefusal());
        var restored = CampaignState.Restore(campaign.Capture(), campaign.Content, new SplitMix64RandomSource(3), TerrainFiles());
        var battle = Battle(restored);
        Assert.Equal((0, BattlePhase.Briefing, "UFO-1", "SHIP"), (battle.Turn, battle.Phase, battle.TargetName, battle.CraftOrBaseName));
        Assert.Equal("STR_UFO_GROUND_ASSAULT_BRIEFING", restored.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!.Description);
        Event<BriefingConfirmed>(restored, new ConfirmBriefing());
        Event<BattleFirstTurnStarted>(restored, new StartFirstTurn());
    }

    [Fact]
    public void AReloadedBriefingKeepsItsLinesWhateverTheClientSendsAfterTheLoad()
    {
        // The briefing's constructor runs once (ADR 0039): a client that opens the loaded briefing sends its lines again (empty ones,
        // after a load) and neither blanks the saved craft line nor draws another operation name.
        var rules = Rules + "\noperationNamesFirst: [ALPHA, BETA, GAMMA]\noperationNamesLast: [ONE, TWO]\n";
        var (campaign, battle) = Begun(rules);
        Event<BriefingOpened>(campaign, new BeginBriefing("UFO-1", "Craft: SHIP-1"));
        var named = battle.TargetName;
        var restored = CampaignState.Restore(campaign.Capture(), campaign.Content, new SplitMix64RandomSource(3), TerrainFiles());
        var before = restored.Random.State;
        Assert.Equal("battle.briefing-already-open", Refusal(restored, new BeginBriefing("", "")));
        Assert.Equal("battle.briefing-already-open", Refusal(restored, new BeginBriefing("OTHER", "Craft: OTHER")));
        var again = Battle(restored);
        Assert.Equal((named, "Craft: SHIP-1"), (again.TargetName, again.CraftOrBaseName));
        Assert.Equal(before, restored.Random.State);
        var briefing = restored.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!;
        Assert.Equal((named, "Craft: SHIP-1"), (briefing.TargetName, briefing.CraftOrBaseName));

        // A save from before the briefing named anything is still named by the first client that opens it.
        var (unnamed, _) = Begun(rules);
        var loaded = CampaignState.Restore(unnamed.Capture(), unnamed.Content, new SplitMix64RandomSource(3), TerrainFiles());
        Event<BriefingOpened>(loaded, new BeginBriefing("UFO-1", "Craft: SHIP-1"));
        Assert.Equal("Craft: SHIP-1", Battle(loaded).CraftOrBaseName);
    }

    [Fact]
    public void ACommandOfTheBattleIsNotHeldBackByTheBattleButOthersAre()
    {
        var (campaign, _) = Begun();
        Assert.Equal("battle.in-progress", Refusal(campaign, new RecallCraft(1, "SHIP", 1)));
        Assert.IsType<BriefingOpened>(Assert.Single(campaign.Execute(new BeginBriefing("a", "b")).Events));
    }

    [Fact]
    public void ASaveFromBeforeTheFirstTurnKeepsItsCraftAndBaseWhateverThePhase()
    {
        foreach (var phase in new[] { "before", "named", "inventory" })
        {
            var (campaign, battle) = Begun();
            if (phase != "before") Event<BriefingOpened>(campaign, new BeginBriefing("UFO-1", "SHIP"));
            if (phase == "inventory") Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
            var restored = CampaignState.Restore(campaign.Capture(), campaign.Content, new SplitMix64RandomSource(3), TerrainFiles());
            var again = Battle(restored);
            Assert.Equal((BattlePhase.Briefing, true, battle.BriefingBaseId), (again.Phase, again.BriefingFromCraft, again.BriefingBaseId));
            Assert.True(again.BriefingBaseId >= 0);
            // The briefing is as the first one: the craft's destination is the target again.
            var fresh = Battle(restored);
            fresh.TargetName = "";
            fresh.BriefingOpened = false;
            Event<BriefingOpened>(restored, new BeginBriefing("UFO-2", "SHIP"));
            Assert.Equal("UFO-2", fresh.TargetName);
            Event<BriefingConfirmed>(restored, new ConfirmBriefing());
        }
    }

    [Fact]
    public void AUnitPastTheOutThresholdButNotOutIsTakenOutByTheConfirmation()
    {
        var (campaign, battle) = Begun();
        var alien = battle.Units.First(static unit => unit.OriginalFaction == BattleFaction.Hostile);
        var spare = battle.Units.Count(unit => unit != alien && unit.OriginalFaction == BattleFaction.Hostile && !unit.IsOut);
        alien.Health = 0;
        var events = campaign.Execute(new ConfirmBriefing()).Events;
        Assert.Equal(BattleUnitStatus.Dead, alien.Status);
        Assert.IsType<BriefingConfirmed>(events[0]);
        Assert.Equal(spare == 0, events.OfType<BattleOutcomePending>().Any(static outcome => outcome.Crash));
    }

    [Fact]
    public void ALaterModsBriefingMergesKeyByKey()
    {
        var rules = Rules.Replace("  - type: UFO_ALIENS\n    width", "  - type: UFO_ALIENS\n    briefing: {music: M1, title: T1}\n  - type: UFO_ALIENS\n    briefing: {desc: D2, music: M2}\n    width", StringComparison.Ordinal);
        Assert.NotEqual(Rules, rules);
        var (campaign, _) = Begun(rules, "UFO_ALIENS");
        var briefing = campaign.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!;
        Assert.Equal(("T1", "D2", "M2"), (briefing.Title, briefing.Description, briefing.Music));
    }

    [Theory]
    [InlineData(0, BattleFaction.Player)]
    [InlineData(1, BattleFaction.Hostile)]
    [InlineData(2, BattleFaction.Neutral)]
    [InlineData(-1, BattleFaction.Player)]
    public void ASpawnedUnitTakesTheRulesFactionOrItsPreviousOwners(int rule, BattleFaction expected)
    {
        var (campaign, battle) = Begun(SpawnRules(faction: rule), "UFO_ARMORY");
        var owner = Soldier(battle);
        // Faction -1 takes the faction of the owner (the unit that carried the grenade before).
        foreach (var grenade in battle.Items.Where(static item => item.ItemType == "GRENADE")) grenade.PreviousOwnerUnitId = owner.Id;
        var next = battle.Units[^1].Id + 1;
        Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
        var spawned = battle.Units.Where(unit => unit.Id >= next).ToArray();
        Assert.Equal(2, spawned.Length);
        Assert.All(spawned, unit =>
        {
            Assert.Equal((expected, owner.Id, expected == BattleFaction.Player), (unit.Faction, unit.PreviousOwnerId, unit.IsSpottedBy(BattleFaction.Player)));
            Assert.Equal(expected == BattleFaction.Player, unit.SummonedPlayerUnit);
            Assert.Equal(expected == BattleFaction.Player, unit.Ai is null);
        });
        Assert.All(battle.Items.Where(static item => item.ItemType == "CLIP" && item.Tile is not null && item.PreviousOwnerUnitId is not null), item => Assert.Equal(owner.Id, item.PreviousOwnerUnitId));
    }

    [Fact]
    public void TorsoWoundsCutTheRecoveredEnergyAndTheTallyCountsByOriginalFaction()
    {
        var campaign = ToInventory();
        var battle = Battle(campaign);
        var soldier = Soldier(battle);
        soldier.FatalWounds[1] = 2;
        soldier.Energy = 10;
        var expected = Math.Clamp(10 + soldier.EnergyRegeneration - 10 * 20 / 100, 0, soldier.Stats.Stamina);
        var tally = battle.Tally();
        // A mind-controlled soldier counts as an alien, a summoned one not at all, and a unit over the threshold with a spawn unit still counts.
        var controlled = new BattleUnit(910, BattleFaction.Hostile, BattleController.Ai) { Stats = soldier.Stats, Health = 10, ArmorId = soldier.ArmorId };
        controlled.OriginalFaction = BattleFaction.Player;
        var summoned = new BattleUnit(911, BattleFaction.Player, BattleController.Human(0)) { Stats = soldier.Stats, SummonedPlayerUnit = true, Health = 10, ArmorId = soldier.ArmorId };
        var zombie = new BattleUnit(912, BattleFaction.Hostile, BattleController.Ai) { Stats = soldier.Stats, Health = 0, SpawnUnit = "ALIEN" };
        var gone = new BattleUnit(913, BattleFaction.Hostile, BattleController.Ai) { Stats = soldier.Stats, Health = 0 };
        foreach (var unit in new[] { controlled, summoned, zombie, gone }) battle.AddUnit(unit);
        // (A unit on no tile is in no area, so the mind-controlled soldier is in the field.)
        Assert.Equal(tally with { LiveAliens = tally.LiveAliens + 2, InField = tally.InField + 1 }, battle.Tally());
        battle.RemoveItem(battle.Items[0]);
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        Assert.Equal(expected, soldier.Energy);
    }

    [Fact]
    public void RemovingAnItemTakesItsLoadedAmmoAndKeepsSpecialWeapons()
    {
        var campaign = ToInventory();
        var battle = Battle(campaign);
        var equipment = new UnitEquipment(battle, campaign.Content.RuntimeRules, battle.Seedless);
        var tile = Soldier(battle).Position!.Value;
        var gun = equipment.CreateItemForTile("GUN", tile);
        var clip = equipment.CreateItemForTile("CLIP", tile);
        gun.AmmoSlots[0] = clip.Id;
        clip.Tile = null;
        battle.RemoveItem(gun);
        Assert.DoesNotContain(battle.Items, item => item.Id == gun.Id || item.Id == clip.Id);
        var special = equipment.CreateItemForTile("CLIP", tile);
        special.IsSpecialWeapon = true;
        battle.RemoveItem(special);
        Assert.Contains(battle.Items, item => item.Id == special.Id);
    }

    private static string WithBriefing(string rules) => rules.Replace("  - type: UFO_ALIENS\n    width",
        "  - type: UFO_ALIENS\n    briefing: {title: STR_FAKE, desc: STR_FAKE_DESC}\n    width", StringComparison.Ordinal);

    private static CampaignState Reloaded(CampaignState campaign, Func<BattleSnapshot, BattleSnapshot> adjust)
    {
        var snapshot = campaign.Capture();
        return CampaignState.Restore(snapshot with { Battle = adjust(snapshot.Battle!) }, campaign.Content, new SplitMix64RandomSource(3), TerrainFiles());
    }

    [Fact]
    public void ABaseDefensesBriefingUsesTheCustomDeploymentWithADescriptionAndAFakeUfoItsCustomMission()
    {
        var rules = WithBriefing(Rules);
        Assert.NotEqual(Rules, rules);
        var (campaign, _) = Begun(rules);
        var defense = Reloaded(campaign, static battle => battle with { MissionType = "STR_BASE_DEFENSE", AlienCustomDeploy = "UFO_ALIENS" });
        var briefing = defense.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!;
        Assert.Equal(("STR_FAKE", "STR_FAKE_DESC"), (briefing.Title, briefing.Description));
        // A custom deployment without a description does not replace the mission's own.
        var plain = Reloaded(campaign, static battle => battle with { MissionType = "STR_BASE_DEFENSE", AlienCustomDeploy = "UFO_SCOUT" });
        Assert.Equal(("STR_BASE_DEFENSE", "STR_BASE_DEFENSE_BRIEFING"), (plain.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!.Title,
            plain.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!.Description));
        // A mission without a deployment briefs by the landing UFO's, or by the custom mission of a fake underwater UFO.
        var ufo = Reloaded(campaign, static battle => battle with { MissionType = "STR_NO_DEPLOYMENT" });
        Assert.Equal("STR_NO_DEPLOYMENT", ufo.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!.Title);
        var fake = Reloaded(campaign, static battle => battle with { MissionType = "STR_NO_DEPLOYMENT", AlienCustomMission = "UFO_ALIENS" });
        Assert.Equal(("STR_FAKE", "STR_FAKE_DESC"), (fake.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!.Title,
            fake.GetQuery<IBattleBriefingQuery>()!.QueryBriefing()!.Description));
    }

    /// <summary>BriefingState with infoOnly: Ctrl and B names the craft in the battle, whose UFO has a briefing when the mission has none; the extended links name none.</summary>
    [Fact]
    public void TheBriefingIsReadAgainInTheBattleWithOrWithoutItsCraft()
    {
        var (begun, _) = Begun(WithBriefing(Rules));
        Event<BriefingOpened>(begun, new BeginBriefing("UFO-1", "SHIP"));
        var campaign = Reloaded(begun, static battle => battle with { MissionType = "STR_NO_DEPLOYMENT", AlienCustomMission = "UFO_ALIENS" });
        var query = campaign.GetQuery<IBattleBriefingQuery>()!;
        Assert.Equal(query.QueryBriefing(), query.QueryBriefingAgain(ofCraft: true));
        Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
        Event<BattleFirstTurnStarted>(campaign, new StartFirstTurn());
        // Also after a load, which leaves the battle without the craft that brought it.
        foreach (var played in new[] { campaign, CampaignState.Restore(campaign.Capture(), campaign.Content, new SplitMix64RandomSource(3), TerrainFiles()) })
        {
            query = played.GetQuery<IBattleBriefingQuery>()!;
            Assert.Null(query.QueryBriefing());
            var (byKey, byLink) = (query.QueryBriefingAgain(ofCraft: true)!, query.QueryBriefingAgain(ofCraft: false)!);
            Assert.Equal(("STR_FAKE", "STR_FAKE_DESC", "UFO-1", "SHIP", BattlePhase.InProgress), (byKey.Title, byKey.Description, byKey.TargetName, byKey.CraftOrBaseName, byKey.Phase));
            Assert.Equal(("STR_NO_DEPLOYMENT", "STR_NO_DEPLOYMENT_BRIEFING", "UFO-1", "SHIP"), (byLink.Title, byLink.Description, byLink.TargetName, byLink.CraftOrBaseName));
        }
        // No craft is in a base defense's battle.
        var defense = Reloaded(begun, static battle => battle with { MissionType = "STR_NO_DEPLOYMENT", AlienCustomMission = "UFO_ALIENS" });
        var snapshot = defense.Capture();
        var crafts = snapshot.Bases[0].Crafts.Select(static craft => craft with { Logistics = craft.Logistics! with { InBattlescape = false } });
        var without = CampaignState.Restore(snapshot with { Bases = [snapshot.Bases[0] with { Crafts = [.. crafts] }, .. snapshot.Bases.Skip(1)] }, defense.Content, new SplitMix64RandomSource(3), TerrainFiles());
        Assert.Equal("STR_NO_DEPLOYMENT", without.GetQuery<IBattleBriefingQuery>()!.QueryBriefingAgain(ofCraft: true)!.Title);
        var (none, _) = Requested(Rules);
        Assert.Null(none.GetQuery<IBattleBriefingQuery>()!.QueryBriefingAgain(ofCraft: true));
    }

    [Fact]
    public void TheBriefingCommandEndsABaseDefensesRetaliationTarget()
    {
        var (campaign, _) = Requested(Rules, adjust: static snapshot => snapshot with
        {
            Bases = [snapshot.Bases[0] with { RetaliationTarget = true, RetaliationMissionId = 40 }, .. snapshot.Bases.Skip(1)],
            World = snapshot.World with { Missions = [.. snapshot.World.Missions, new AlienMissionSnapshot(40, "MISSION_RETALIATION", "REGION", "RACE_A", 1, 0, 1500, 1, -1)] },
        });
        Started(campaign);
        Assert.True(campaign.Capture().Bases[0].RetaliationTarget);
        // A craft's briefing leaves the base alone; a base defense's ends the target.
        var craft = Reloaded(campaign, static battle => battle);
        Event<BriefingOpened>(craft, new BeginBriefing("a", "b"));
        Assert.True(craft.Capture().Bases[0].RetaliationTarget);
        var defense = Reloaded(campaign, static battle => battle with { MissionType = "STR_BASE_DEFENSE" });
        Battle(defense).BriefingFromCraft = false;
        Event<BriefingOpened>(defense, new BeginBriefing("a", "b"));
        Assert.False(defense.Capture().Bases[0].RetaliationTarget);
    }

    [Theory]
    [InlineData(BattleFaction.Player)]
    [InlineData(BattleFaction.Hostile)]
    public void ATankSpawnedByAGrenadeIsArmedWithItsWeaponAndClip(BattleFaction faction)
    {
        var (campaign, battle) = Begun(SpawnRules(unit: "VEHICLE", faction: (int)faction), "UFO_ARMORY");
        var next = battle.Units[^1].Id + 1;
        var clipSize = new UnitEquipment(battle, campaign.Content.RuntimeRules, battle.Seedless).VehicleClipSize("VEHICLE");
        Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
        var tank = battle.Units.First(unit => unit.Id >= next);
        Assert.Equal(("VEHICLE", 2), (tank.UnitType, tank.TurretType));
        var weapon = Assert.Single(battle.InventoryOf(tank), static item => item.ItemType == "VEHICLE");
        // The clip is loaded into the weapon.
        var ammo = battle.Items.Single(item => item.Id == weapon.AmmoSlots[0]);
        Assert.Equal(("VEHICLE_AMMO", clipSize), (ammo.ItemType, ammo.AmmoQuantity));
        // createTempUnit marks X-COM's as summoned before it is armed, so that its fixed weapon and the clip are not X-COM's either (BattleUnit::addItem).
        Assert.Equal((faction, faction == BattleFaction.Player), (tank.Faction, tank.SummonedPlayerUnit));
        Assert.Equal((true, false, false), (weapon.BattleRule.Fixed, weapon.XcomProperty, ammo.XcomProperty));
    }

    [Fact]
    public void ASpawnWithNoValidPositionCreatesNoUnitAndDrawsNoDirection()
    {
        var (campaign, battle) = Begun(SpawnRules(), "UFO_ARMORY");
        foreach (var grenade in battle.Items.Where(static item => item.ItemType == "GRENADE" && item.Tile is not null).ToArray())
            for (var x = -2; x <= 2; x++)
                for (var y = -2; y <= 2; y++)
                {
                    var near = grenade.Tile!.Value with { X = grenade.Tile!.Value.X + x, Y = grenade.Tile!.Value.Y + y };
                    if (battle.Contains(near)) battle.Map.SetUnitAt(battle.Map.TileIndex(near), 9999);
                }
        var units = battle.Units.Count;
        var expected = new SplitMix64RandomSource(campaign.Random.State);
        for (var draw = 0; draw < 4; draw++) expected.NextInclusive(0, 99);
        Assert.Equal(new BriefingConfirmed(0, 2), Event<BriefingConfirmed>(campaign, new ConfirmBriefing()));
        Assert.Equal(units, battle.Units.Count);
        Assert.Equal(expected.State, campaign.Random.State);
    }

    [Fact]
    public void AGlobalEventForTheNewTurnUnitsAndASoldierBonusRecoveryScriptBothConfirm()
    {
        // A soldier bonus the soldier has, with a scripted time recovery, confirms: the first turn runs it.
        var rules = Rules + "\nsoldierBonuses:\n  - name: BONUS_TEST\n    recovery: {time: \"return bonus;\"}\n";
        var (campaign, _) = Requested(rules, adjust: static snapshot => snapshot with
        {
            Bases = [snapshot.Bases[0] with { Soldiers = [.. snapshot.Bases[0].Soldiers.Select(static soldier => soldier with
            {
                Personal = soldier.Personal! with { TransformationBonuses = new Dictionary<string, int> { ["BONUS_TEST"] = 1 } },
            })] }, .. snapshot.Bases.Skip(1)],
        });
        Started(campaign);
        Event<BriefingConfirmed>(campaign, new ConfirmBriefing());
        // A global event script for the new-turn units.
        var events = Rules + "\nextended:\n  scripts:\n    newTurnUnit:\n      - new: global-turn\n        offset: 1\n        code: |\n          return;\n";
        var (global, _) = Begun(events);
        Event<BriefingConfirmed>(global, new ConfirmBriefing());
    }
}
