using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleDamageTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleStartTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S9: the creation scripts (<c>createUnit</c> on the armor, <c>applySoldierBonuses</c> on each soldier bonus, <c>createItem</c> on the item's rules, each with the
/// global events of its parser around it), run by <c>SavedBattleGame::initUnit</c> and <c>initItem</c> where the reference creates a unit or an item, on the flat duel of the damage
/// tests (the alien wears SMALL_VEHICLE_ARMOR, the soldier SUIT).
/// </summary>
public sealed class BattleCreationScriptTests
{
    private static string ArmorScript(string body) => "    scripts:\n      createUnit: |\n        " + body + " return;\n";

    private static string EventBlock(string parser, params (string Body, int Offset)[] events) =>
        $"    {parser}:\n" + string.Concat(events.Select((entry, index) =>
            $"      - new: global-{parser}-{index}\n        offset: {entry.Offset}\n        code: |\n          {entry.Body} return;\n"));

    private static string Events(string parser, params (string Body, int Offset)[] events) => "extended:\n  scripts:\n" + EventBlock(parser, events);

    private static Func<string, string> WithItem(string rule) => rules => Replaced(rules, "  - type: AMP\n    battleType: 9\n", "  - type: AMP\n    battleType: 9\n" + rule);

    private const string TwoBonuses =
        "soldierBonuses:\n  - name: BONUS_A\n    listOrder: 20\n    stats: {strength: 7}\n    scripts:\n      applySoldierBonuses: |\n        var int n; unit.getMorale n; mul n 3; add n 1; unit.setMorale n; return;\n" +
        "  - name: BONUS_B\n    listOrder: 10\n    scripts:\n      applySoldierBonuses: |\n        var int n; unit.getMorale n; mul n 3; add n 2; unit.setMorale n; return;\n";

    private static Func<CampaignSnapshot, CampaignSnapshot> SoldiersWith(params string[] names) => snapshot => snapshot with
    {
        Bases = [snapshot.Bases[0] with { Soldiers = [.. snapshot.Bases[0].Soldiers.Select(soldier => soldier with
        {
            Personal = soldier.Personal! with { TransformationBonuses = names.ToDictionary(static name => name, static _ => 1, StringComparer.Ordinal) },
        })] }, .. snapshot.Bases.Skip(1)],
    };

    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    private static BattlePosition Center(int x, int y) => new(x * 16 + 8, y * 16 + 8, 12);

    private static BattleItem Grenade(Arena arena, BattlePosition tile) =>
        arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE"), tile);

    private static UnitEquipment Equipment(Arena arena) => new(arena.Battle, arena.Rules, new SplitMix64RandomSource(5));

    [Fact]
    public void AnArmorsScriptRunsForEachUnitTheGeneratorMakesWithTheBattlesTurn()
    {
        var arena = Duel(soldierExtra: ArmorScript("var int n; set n turn; add n 40; unit.setMorale n;"), alienExtra: ArmorScript("unit.setMorale 55;"));
        Assert.IsType<BattleScriptHooks>(arena.Battle.Hooks);
        Assert.Equal(40, arena.Soldier.Morale);
        Assert.Equal(55, arena.Alien.Morale);
    }

    [Fact]
    public void TheGlobalEventsRunAroundTheArmorsScriptAndAloneForAnArmorWithNone()
    {
        // A negative offset runs before the armor's script, a positive one after it: 5, then 10 more, then 20 more.
        var arena = Duel(alienExtra: ArmorScript("unit.addMorale 10;"), global: Events("createUnit", ("unit.setMorale 5;", -1), ("unit.addMorale 20;", 1)));
        Assert.Equal(35, arena.Alien.Morale);
        // The soldier's armor has no script: the events run on it with the identity between them.
        Assert.Equal(25, arena.Soldier.Morale);
    }

    [Fact]
    public void ASoldiersBonusesRunAfterTheArmorsScriptInTheListOrder()
    {
        // The armor sets 1, then BONUS_B (order 10) makes it 5 and BONUS_A (order 20) 16; any other order ends elsewhere (4, then 14).
        var arena = Duel(soldierExtra: ArmorScript("unit.setMorale 1;"), global: TwoBonuses, adjust: SoldiersWith("BONUS_A", "BONUS_B"));
        Assert.Equal(16, arena.Soldier.Morale);
        // The alien is no soldier and runs none of them; a soldier without the bonuses neither.
        Assert.NotEqual(16, arena.Alien.Morale);
        Assert.Equal(1, Duel(soldierExtra: ArmorScript("unit.setMorale 1;"), global: TwoBonuses).Soldier.Morale);
    }

    [Fact]
    public void ABonusScriptReadsItsOwnRuleAndTheGlobalEventsRunAroundEachBonus()
    {
        // BONUS_A's script sets the morale to its strength (7); the event after it adds 10 for each bonus that runs it, those without a script included.
        const string Bonuses = "soldierBonuses:\n  - name: BONUS_A\n    stats: {strength: 7}\n    scripts:\n      applySoldierBonuses: |\n        var int n; soldier_bonus.Stats.getStrength n; unit.setMorale n; return;\n  - name: BONUS_B\n";
        var arena = Duel(global: Bonuses + Events("applySoldierBonuses", ("unit.addMorale 10;", 1)), adjust: SoldiersWith("BONUS_A", "BONUS_B"));
        Assert.Equal(["BONUS_A", "BONUS_B", "PILOT_BONUS"], arena.Soldier.SoldierBonusTypes);
        // The test rules' pilot bonus is the third bonus of the soldier, and it runs the event too: 7 + 10 + 10 + 10 if the event runs once for each bonus, nothing else gives 37.
        Assert.Equal(37, arena.Soldier.Morale);
    }

    [Fact]
    public void ABonusScriptReadsTheTagItsRuleGaveIt()
    {
        const string Bonus = "extended:\n  tags:\n    RuleSoldierBonus: {BONUS_TAG: int}\nsoldierBonuses:\n  - name: BONUS_A\n    tags: {BONUS_TAG: 23}\n    scripts:\n      applySoldierBonuses: |\n" +
            "        var int n; soldier_bonus.getTag n Tag.BONUS_TAG; unit.setMorale n; return;\n";
        var arena = Duel(global: Bonus, adjust: SoldiersWith("BONUS_A"));
        Assert.Equal(23, arena.Soldier.Morale);
    }

    [Fact]
    public void AnItemsScriptRunsForTheUnitItWasMadeForAndForAnItemOnTheGroundWithNone()
    {
        const string Script = "    scripts:\n      createItem: |\n        var int n; set n turn; add n 30; item.setAmmoQuantity n; if neq unit null; unit.setMorale 61; end; return;\n";
        var arena = Duel(more: WithItem("  - type: MARK\n    battleType: 0\n    clipSize: 100\n" + Script));
        var equipment = Equipment(arena);
        arena.Battle.Turn = 3;
        var made = equipment.CreateItemForUnit("MARK", arena.Alien) ?? throw new InvalidOperationException("The item fits nowhere.");
        Assert.Equal((61, 33), (arena.Alien.Morale, made.AmmoQuantity));
        // An item made for a tile sees no unit.
        var lying = equipment.CreateItemForTile("MARK", new BattlePosition(14, 14, 0));
        Assert.Equal(33, lying.AmmoQuantity);
        Assert.Equal(61, arena.Alien.Morale);
    }

    [Fact]
    public void EveryItemTheGeneratorMakesRunsItsScript()
    {
        var arena = Duel(clip: "scripts:\n  createItem: |\n    item.setAmmoQuantity 4; return;");
        var clips = arena.Battle.Items.Where(static item => item.ItemType == "CLIP").ToArray();
        Assert.NotEmpty(clips);
        Assert.All(clips, static clip => Assert.Equal(4, clip.AmmoQuantity));
    }

    [Fact]
    public void ASpecialBuiltInWeaponRunsItsScriptForItsUnit()
    {
        const string Script = "    scripts:\n      createItem: |\n        if neq unit null; unit.setMorale 66; end; return;\n";
        var arena = Duel(soldierExtra: "    selfDestructItem: MARK\n", more: WithItem("  - type: MARK\n    battleType: 0\n" + Script));
        Assert.Contains(arena.Battle.Items, static item => item.ItemType == "MARK" && item.IsSpecialWeapon);
        Assert.Equal(66, arena.Soldier.Morale);
    }

    [Fact]
    public void ASpawnedItemRunsItsScriptWithTheOwnerAfterItsPreviousOwnerIsSet()
    {
        const string Script = "    scripts:\n      createItem: |\n        var ptre BattleUnit p; item.getPreviousOwner p; p.addMorale 1; unit.addMorale 10; return;\n";
        var arena = Duel(grenade: "spawnItem: MARK\nspawnItemChance: 100", more: WithItem("  - type: MARK\n    battleType: 0\n" + Script));
        arena.Soldier.Morale = 50;
        var grenade = Grenade(arena, At(22, 22));
        arena.Battle.PushExplosion(new BattleAttack(BattleActionType.Throw, arena.Soldier, grenade, grenade), Center(22, 22), Center(22, 23));
        arena.Battle.RunStates();
        var spawned = Assert.Single(arena.Battle.Items, static item => item.ItemType == "MARK");
        Assert.Equal(arena.Soldier.Id, spawned.PreviousOwnerUnitId);
        // The soldier is both the previous owner and the owner the spawn hands the script.
        Assert.Equal(61, arena.Soldier.Morale);
    }

    [Fact]
    public void ACorpseRunsItsScriptWithItsUnitSetAndAUnitSpawnedOrConvertedRunsItsArmorsScript()
    {
        // A body is made for no unit (initItem(item) with none): the script sees a null unit and adds one to the 44 it sets.
        const string Script = "    scripts:\n      createItem: |\n        var ptre BattleUnit u; item.getBattleUnit u; u.setMorale 44; if eq unit null; u.addMorale 1; end; return;\n";
        var arena = Duel(alienExtra: ArmorScript("unit.setMorale 55;"), more: WithItem("  - type: CORPSE\n    battleType: 11\n" + Script));
        arena.Alien.Morale = 10;
        Hurt(arena, 500, Plain);
        arena.Battle.CheckForCasualties(null, default);
        Assert.Single(arena.Battle.Items, item => item.CorpseUnitId == arena.Alien.Id);
        Assert.Equal(45, arena.Alien.Morale);

        // A unit the alien turns into when it is converted wears the same armor: its script runs for it.
        var converted = Duel(alienExtra: ArmorScript("unit.setMorale 55;"));
        converted.Alien.SpawnUnit = "ALIEN";
        converted.Alien.Status = BattleUnitStatus.Unconscious;
        var units = converted.Battle.Units.Count;
        converted.Battle.ConvertUnit(converted.Alien);
        Assert.Equal(55, Assert.Single(converted.Battle.Units.Skip(units)).Morale);
    }

    [Fact]
    public void ABodyTheDebriefingMakesForAUnitPastItsOutThresholdRunsItsScript()
    {
        const string Script = "    scripts:\n      createItem: |\n        var ptre BattleUnit u; item.getBattleUnit u; u.setMorale 45; return;\n";
        var arena = Duel(more: WithItem("  - type: CORPSE\n    battleType: 11\n" + Script));
        arena.Alien.Morale = 10;
        // A unit that is not out but has no health left (a script or a bug left it so) falls at once and leaves a body.
        arena.Alien.Health = 0;
        arena.Battle.ResolveOutThresholdUnits();
        Assert.Single(arena.Battle.Items, item => item.CorpseUnitId == arena.Alien.Id);
        Assert.Equal(45, arena.Alien.Morale);
    }

    [Fact]
    public void AnExplosionsSpawnedUnitRunsItsArmorsScript()
    {
        var arena = Duel(grenade: "spawnUnit: ALIEN\nspawnUnitFaction: 1\nspawnUnitChance: 100", alienExtra: ArmorScript("unit.setMorale 55;"));
        var grenade = Grenade(arena, At(22, 22));
        var units = arena.Battle.Units.Count;
        arena.Battle.PushExplosion(new BattleAttack(BattleActionType.Throw, arena.Soldier, grenade, grenade), Center(22, 22), Center(22, 23));
        arena.Battle.RunStates();
        Assert.Equal(55, Assert.Single(arena.Battle.Units.Skip(units)).Morale);
    }

    [Fact]
    public void ABattleWithCreationScriptsOpensAndPlaysItsBriefing()
    {
        var rules = SightRules(0, soldierExtra: ArmorScript("unit.setMorale 1;")) + "\n" + TwoBonuses + "extended:\n  scripts:\n" +
            EventBlock("createItem", ("var int n;", 1)) + EventBlock("createUnit", ("var int n;", 1)) + EventBlock("applySoldierBonuses", ("var int n;", 1));
        var (campaign, _) = Requested(rules, "UFO_SUITED", adjust: SoldiersWith("BONUS_A"));
        Started(campaign);
        var battle = Battle(campaign);
        var link = BattleRestoreCampaign.From(campaign);
        Assert.Null(battle.FirstTurnRefusal(campaign.Content, link));
        Assert.Null(battle.TurnEndRefusal(campaign.Content, link));
        Assert.Null(BattleState.UnplayedOptionRefusal(campaign.Content));
        Assert.IsType<BriefingConfirmed>(Assert.Single(campaign.Execute(new ConfirmBriefing()).Events));
    }

    // ---- the call sites, each counted by a tag the script writes ----

    private const string CountTags = "\nextended:\n  tags:\n    BattleGame: {CALLS: int, DRAW: int}\n    GeoscapeGame: {GEO: int}\n    RuleMod: {MODT: int}\n";

    private const string Count = "var int n; battle_game.getTag n Tag.CALLS; add n 1; battle_game.setTag Tag.CALLS n; ";

    private static int Calls(BattleState battle) => battle.ScriptValues?.Capture().Where(static entry => entry.TagName.EndsWith("CALLS", StringComparison.Ordinal)).Sum(static entry => entry.Value) ?? 0;

    /// <summary>The rules with an item (or a rule update of one) whose <c>createItem</c> counts its runs.</summary>
    private static Func<string, string> Counted(string item) =>
        rules => WithItem(item + "    scripts:\n      createItem: |\n        " + Count + "return;\n")(rules) + CountTags;

    private const string Mark = "  - type: MARK\n    battleType: 0\n    clipSize: 100\n";

    [Fact]
    public void AScriptAtGenerationReadsTheDifficultyAndTheSoldierAndWritesTheCampaign()
    {
        // The battle is made with the campaign's link: getGeoscapeSave answers while BattlescapeGenerator::run makes the units.
        var arena = Duel(soldierExtra: ArmorScript("var ptre GeoscapeSoldier s; var int d; var ptre GeoscapeGame g; unit.getGeoscapeSoldier s; battle_game.difficultyLevel d; if neq s null; add d 50; end; " +
            "battle_game.getGeoscapeGame g; g.setTag Tag.GEO 5; unit.setMorale d;"), global: CountTags);
        var difficulty = (int)arena.Campaign.Difficulty;
        Assert.NotEqual(0, difficulty);
        Assert.Equal(50 + difficulty, arena.Soldier.Morale);
        Assert.Equal(5, arena.Campaign.ScriptValue("Tag.GEO"));
    }

    [Fact]
    public void AScriptThatDrawsDrawsFromTheCampaignsStreamWhileTheBattleIsGenerated()
    {
        // The soldiers' script draws once and keeps the value; a stream of the campaign's own seed finds it at some position, where the battle's default stream (another seed) does not.
        var rules = SightRules(0, soldierExtra: ArmorScript("var int r; battle_game.randomRange r 0 999999999; battle_game.setTag Tag.DRAW r;")) + CountTags;
        var (campaign, _) = Requested(rules, "UFO_SUITED", adjust: SoldiersWith());
        Started(campaign);
        var drawn = Assert.Single(Battle(campaign).ScriptValues!.Capture()).Value;
        var twin = new SplitMix64RandomSource(17);
        Assert.Contains(drawn, Enumerable.Range(0, 20000).Select(_ => twin.NextInclusive(0, 999999999)));
    }

    [Fact]
    public void EveryItemTheGeneratedBattleHoldsHasRunItsScriptOnce()
    {
        var rules = SightRules(0) + "\nextended:\n  tags:\n    BattleGame: {CALLS: int}\n  scripts:\n" + EventBlock("createItem", (Count, 1));
        var (campaign, _) = Requested(rules, "UFO_SUITED");
        Started(campaign);
        var battle = Battle(campaign);
        Assert.NotEmpty(battle.Items);
        Assert.Equal(battle.Items.Count, Calls(battle));
    }

    [Fact]
    public void TheMapItemsAndTheAmmoLoadedIntoThemRunTheirScripts()
    {
        var arena = Duel(more: Counted(Mark));
        Assert.Equal(0, Calls(arena.Battle));
        var sink = new BattleGenerator.MapItemSink(arena.Battle, arena.Rules, new SplitMix64RandomSource(5));
        sink.Create("MARK", At(14, 14));
        sink.Create("MARK", At(15, 14));
        sink.SetFuseTimer(1, 3);
        sink.SetAmmoQuantity(1, 7);
        Assert.Equal(2, Calls(arena.Battle));
        Assert.Equal(3, arena.Battle.Items[^1].FuseTimer);
    }

    [Fact]
    public void TheMapItemsRunTheirScriptsBetweenTheDrawsOfTheirBlockNotAfterTheMapIsMade()
    {
        // The ARMORY block: two grenades with a fuse timer each (a draw each), then the randomized clips (one pick) and the gun. loadMAP creates an item, then draws its fuse timer, so the
        // draws are: script 1, fuse 1, script 2, fuse 2, the pick, script 3. The scripts' draws are kept by the order they ran in, found in a twin of the campaign's stream.
        const string Draw = "var int n; var int r; battle_game.getTag n Tag.CALLS; battle_game.randomRange r 0 999999999; " +
            "if eq n 0; battle_game.setTag Tag.D1 r; end; if eq n 1; battle_game.setTag Tag.D2 r; end; if eq n 2; battle_game.setTag Tag.D3 r; end; add n 1; battle_game.setTag Tag.CALLS n; ";
        var rules = SightRules(0) + "\nextended:\n  tags:\n    BattleGame: {CALLS: int, D1: int, D2: int, D3: int}\n  scripts:\n" + EventBlock("createItem", (Draw, 1));
        var (campaign, _) = Requested(rules, "UFO_ARMORY");
        Started(campaign);
        var drawn = Battle(campaign).ScriptValues!.Capture().ToDictionary(static entry => entry.TagName[(entry.TagName.LastIndexOf('.') + 1)..], static entry => entry.Value);
        var twin = new SplitMix64RandomSource(17);
        var stream = Enumerable.Range(0, 20000).Select(_ => twin.NextInclusive(0, 999999999)).ToList();
        var positions = (int[])[stream.IndexOf(drawn["D1"]), stream.IndexOf(drawn["D2"]), stream.IndexOf(drawn["D3"])];
        Assert.DoesNotContain(-1, positions);
        Assert.Equal((2, 3), (positions[1] - positions[0], positions[2] - positions[1]));
    }

    [Fact]
    public void ABodyTheNextStageLeavesForAUnitPastItsOutThresholdRunsItsScript()
    {
        var arena = Duel(more: Counted("  - type: CORPSE\n    battleType: 11\n"));
        arena.Alien.Health = 0;
        arena.Battle.NextStageUnits();
        Assert.Single(arena.Battle.Items, item => item.CorpseUnitId == arena.Alien.Id);
        Assert.Equal(1, Calls(arena.Battle));
    }

    [Fact]
    public void TheSpecialWeaponsOfANextStageArmorChangeRunTheirScripts()
    {
        var arena = Duel(soldierExtra: "    selfDestructItem: MARK\n", more: rules => Replaced(Counted(Mark)(rules), "armors:\n",
            "armors:\n  - type: SUIT2\n    movementType: 1\n    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [0]\n    selfDestructItem: MARK\n"));
        Assert.Equal(1, Calls(arena.Battle));
        arena.Battle.TransformNextStageArmors(new Dictionary<string, string> { ["SUIT"] = "SUIT2" }, arena.Campaign.BattleSoldier, Equipment(arena));
        Assert.Equal("SUIT2", arena.Soldier.ArmorId);
        Assert.Equal(2, Calls(arena.Battle));
    }

    [Fact]
    public void ASpecialWeaponTheLoadMakesForAUnitThatLacksItRunsItsScript()
    {
        // The script counts its runs and adds one to the morale of a unit whose geoscape soldier it finds, which the load's link gives it.
        const string Script = "    scripts:\n      createItem: |\n        var ptre GeoscapeSoldier s; var int n; unit.getGeoscapeSoldier s; if neq s null; unit.addMorale 1; end; " +
            "battle_game.getTag n Tag.CALLS; add n 1; battle_game.setTag Tag.CALLS n; return;\n";
        var arena = Duel(soldierExtra: "    selfDestructItem: MARK\n", more: rules => WithItem(Mark + Script)(rules) + CountTags);
        Assert.Equal(1, Calls(arena.Battle));
        var loader = new BattleTerrainLoader(arena.Campaign.Content.RuntimeRules.Battle, arena.Campaign.BattleTerrainFiles!);
        arena.Soldier.Morale = 50;
        var snapshot = arena.Battle.Capture();
        BattleState Load(BattleSnapshot saved) => BattleState.Restore(saved, arena.Campaign.Content, loader, "", BattleRestoreCampaign.From(arena.Campaign), arena.Battle.CampaignLink);
        // The save holds the unit's special weapons: the load makes none. A save without them (an older one) gets them as a new unit does, scripts included.
        Assert.Equal(1, Calls(Load(snapshot)));
        var older = Load(snapshot with { ItemsSpecial = [] });
        Assert.Contains(older.Items, static item => item.ItemType == "MARK" && item.IsSpecialWeapon);
        Assert.Equal(2, Calls(older));
        Assert.Equal(51, older.UnitById(arena.Soldier.Id)!.Morale);
    }

    /// <summary>A stage of its own, whose aliens wear an armor no unit of the first battle wears.</summary>
    private static Func<string, string> OwnStage(string armorScript) => rules => Replaced(Replaced(Replaced(Replaced(rules,
        "armors:\n", "armors:\n  - type: STAGE_ARMOR\n    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [0]\n" + armorScript),
        "units:\n", "units:\n  - type: ALIEN_STAGE\n    armor: STAGE_ARMOR\n    stats: {tu: 50, firing: 61}\n"),
        "alienRaces:\n", "alienRaces:\n  - id: RACE_STAGE\n    members: [" + string.Join(", ", Enumerable.Repeat("ALIEN_STAGE", 8)) + "]\n"),
        "  - type: UFO_ALIENS\n", "  - type: STAGE_OWN\n    width: 20\n    length: 20\n    height: 2\n    terrains: [TEST_TERRAIN]\n    script: BASIC\n    race: RACE_STAGE\n    data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[]]}]\n  - type: UFO_ALIENS\n");

    [Fact]
    public void TheUnitsOfANextStageRunTheirArmorsScript()
    {
        var (campaign, _) = Requested(OwnStage(ArmorScript("unit.setMorale 63;"))(SightRules(0)), "UFO_SUITED");
        Started(campaign);
        var battle = Battle(campaign);
        var stage = BattleNextStage.Adopt(campaign, battle, "STAGE_OWN");
        var made = stage.Units.Where(static unit => unit.UnitType == "ALIEN_STAGE").ToArray();
        Assert.NotEmpty(made);
        Assert.All(made, static unit => Assert.Equal(63, unit.Morale));
    }

    private const string StageScript = "var ptre GeoscapeGame g; var int a; var int d; battle_game.getGeoscapeGame g; g.getTag a Tag.GEO; add a 1; g.setTag Tag.GEO a; battle_game.difficultyLevel d; unit.setMorale d;";

    [Fact]
    public void TheNextStagesScriptsWriteTheCampaignOnceAndItsTrialWritesNothing()
    {
        var (campaign, _) = Requested(OwnStage(ArmorScript(StageScript))(SightRules(0)) + CountTags, "UFO_SUITED");
        Started(campaign);
        var battle = Battle(campaign);
        // The trial makes the stage on a copy whose link takes no write.
        Assert.Null(BattleNextStage.Trial(campaign, battle, "STAGE_OWN"));
        Assert.Equal(0, campaign.ScriptValue("Tag.GEO"));
        // The stage that goes on writes each once for each unit it made, and reads the campaign's difficulty.
        var stage = BattleNextStage.Adopt(campaign, battle, "STAGE_OWN");
        var made = stage.Units.Where(static unit => unit.UnitType == "ALIEN_STAGE").ToArray();
        Assert.NotEmpty(made);
        Assert.Equal(made.Length, campaign.ScriptValue("Tag.GEO"));
        Assert.All(made, unit => Assert.Equal((int)campaign.Difficulty, unit.Morale));
    }

    [Fact]
    public void ATrialOfTheNextStageRunsOnATrialCopyAndTheAdoptedStageOnTheLiveBattle()
    {
        // The trial copy leaves the mod's and the skills' tags alone (a creation script's write would be done twice) and takes no write to the campaign; the stage that goes on is the live battle's.
        var (campaign, _) = Requested(OwnStage(ArmorScript("unit.setMorale 63;"))(SightRules(0)), "UFO_SUITED");
        Started(campaign);
        var battle = Battle(campaign);
        Assert.Null(BattleNextStage.Make(campaign, battle, "STAGE_OWN", trial: true, out var trial));
        Assert.True(trial!.IsTrialCopy);
        Assert.NotSame(battle.CampaignLink, trial.CampaignLink);
        Assert.NotNull(trial.CampaignLink);
        Assert.Null(BattleNextStage.Make(campaign, battle, "STAGE_OWN", trial: false, out var adopted));
        Assert.False(adopted!.IsTrialCopy);
        Assert.Same(battle.CampaignLink, adopted.CampaignLink);
    }
}
