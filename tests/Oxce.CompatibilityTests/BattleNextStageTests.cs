using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleSightTests;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S8a: the battle's part of <c>BattlescapeGenerator::nextStage</c> (<see cref="BattleNextStage"/>), run on a copy of the battle: the units sent to timeout, the banned armors, the items
/// sorted into the ones that go on, the two recovery lists and the removed ones, the new stage's deployment, terrain, depth, enviro effects and map, and the trial that leaves the live battle alone.
/// </summary>
public sealed class BattleNextStageTests
{
    internal const string Stage = "UFO_ALIENS";

    private const int Soldier = BattleState.MaximumSoldierId;

    private static string Banning(string rules) => rules.Replace("\nstartingConditions:\n", "\nstartingConditions:\n  - type: SC_BAN\n    forbiddenArmorsInNextStage: [SUIT]\n", StringComparison.Ordinal);

    internal static (BattleState Copy, BattleNextStageResult Result) Run(Arena arena, bool aborted = false, Action<BattleState>? prepare = null, string stage = Stage, string condition = "")
    {
        var campaign = arena.Campaign;
        var loader = new BattleTerrainLoader(campaign.Content.RuntimeRules.Battle, campaign.BattleTerrainFiles!);
        var copy = BattleState.Restore(arena.Battle.Capture() with { StartingConditionId = condition }, campaign.Content, loader, "", BattleRestoreCampaign.From(campaign));
        copy.Aborted = aborted;
        copy.Random = campaign.Random;
        prepare?.Invoke(copy);
        return (copy, BattleNextStage.Run(campaign, copy, stage, loader));
    }

    /// <summary>The soldier's armor carries the melee RAM as its special weapon (the psi amp needs psi skill, which the soldier lacks).</summary>
    private static string Ram(string rules) => rules.Replace("specialWeapon: AMP", "specialWeapon: RAM", StringComparison.Ordinal);

    private const string EnviroStage = "  - type: STAGE_ENV\n    width: 20\n    length: 20\n    height: 2\n    terrains: [TEST_TERRAIN]\n    script: BASIC\n    race: RACE_TEST\n    data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}]\n    enviroEffects: ENV_STAGE\n";

    /// <summary>A stage whose environment transforms the armors in <paramref name="transformations"/>; FLOAT_SUIT gains time units and front armor to show the new armor's numbers.</summary>
    internal static Func<string, string> Transforming(string transformations) => rules => Ram(rules)
        .Replace("  - type: ENV_FLOAT\n", $"  - type: ENV_STAGE\n    armorTransformations: {{{transformations}}}\n  - type: ENV_FLOAT\n", StringComparison.Ordinal)
        .Replace("  - type: FLOAT_SUIT\n    movementType: 3\n", "  - type: FLOAT_SUIT\n    movementType: 3\n    stats: {tu: 5}\n    frontArmor: 7\n", StringComparison.Ordinal);

    internal static BattleItem Floor(Arena arena, int x, int y, int z = 0)
    {
        var item = arena.Battle.AddItemOnTile(BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "GUN"), At(x, y, z));
        return item;
    }

    private static int Ids(IEnumerable<BattleItem> items, BattleItem wanted) => items.Count(item => item.Id == wanted.Id);

    [Fact]
    public void AWonStageKeepsTheLivingAndTheirThingsAndTakesTheRecoverableItemsOnAndTheBodiesHome()
    {
        var arena = Areas();
        (arena.Alien.Status, arena.Alien.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Player);
        var onTheFloor = Floor(arena, 3, 3);
        var body = Floor(arena, 4, 4);
        body.CorpseUnitId = arena.Alien.Id;
        var primed = Floor(arena, 5, 5);
        primed.FuseTimer = 2;
        var carried = arena.Battle.InventoryOf(arena.Soldier).Select(static item => item.Id).ToArray();
        Assert.NotEmpty(carried);
        var before = arena.Campaign.Random.State;

        var (copy, result) = Run(arena);

        Assert.Equal(Stage, copy.MissionType);
        Assert.Equal(Stage, result.DeploymentId);
        Assert.Equal((0, BattleFaction.Player, true), (copy.Turn, copy.Side, copy.IsBeforeGame));
        Assert.NotEqual(before, arena.Campaign.Random.State);
        Assert.NotSame(arena.Battle.Map, copy.Map);
        // The soldier is placed on the new map and the dead alien is not; the new stage's aliens stand on it.
        Assert.NotNull(copy.UnitById(arena.Soldier.Id)!.Position);
        Assert.Null(copy.UnitById(arena.Alien.Id)!.Position);
        Assert.Equal(BattleUnitStatus.Dead, copy.UnitById(arena.Alien.Id)!.Status);
        Assert.NotEqual(BattleUnitStatus.IgnoreMe, copy.UnitById(arena.Soldier.Id)!.Status);
        // With no alien left, a researched recoverable item goes on, a body goes home, a primed grenade is lost, and what the soldier carries stays with him.
        // (The arena already has two supplies on the craft pile.)
        Assert.Equal([5, 6, onTheFloor.Id], result.TakeToNextStage.Select(static item => item.Id));
        Assert.Equal([body.Id], copy.GuaranteedRecoveredItems.Select(static item => item.Id));
        Assert.Empty(copy.ConditionalRecoveredItems);
        Assert.DoesNotContain(copy.Items, item => item.Id == primed.Id);
        Assert.Equal(copy.CraftInventoryTile, copy.FindItem(onTheFloor.Id)!.Tile);
        Assert.Equal(carried.Order(), copy.Items.Where(item => item.OwnerUnitId is { } owner && arena.Battle.UnitById(owner) is not null).Select(static item => item.Id).Order());
    }

    [Fact]
    public void WithAnAlienLeftTheItemsGoByTheirTileAndTheAlienAndItsThingsGoToTimeout()
    {
        var arena = Areas();
        var gun = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "GUN");
        arena.Battle.AddItem(gun);
        gun.OwnerUnitId = arena.Alien.Id;
        gun.Slot = "STR_RIGHT_HAND";
        var entrance = Floor(arena, 14, 14);
        var exit = Floor(arena, 12, 12);
        var field = Floor(arena, 3, 3);
        var nowhere = Floor(arena, 3, 4);
        nowhere.Tile = null;

        var (copy, result) = Run(arena);

        // The alien is out of the game (a live hostile unit keeps its things: its owner is in timeout, so the gun stays with it); the items go by their tile: the entrance home for sure,
        // the exit on, any other tile home only if the battle is won, and one on no tile is lost. The arena's two supplies lie on a plain tile of the craft pile.
        var alien = copy.UnitById(arena.Alien.Id)!;
        Assert.Equal(BattleUnitStatus.IgnoreMe, alien.Status);
        Assert.Null(alien.Ai);
        Assert.Equal([entrance.Id], copy.GuaranteedRecoveredItems.Select(static item => item.Id));
        Assert.Equal([exit.Id], result.TakeToNextStage.Select(static item => item.Id));
        Assert.Equal(new[] { 5, 6, field.Id }.Order(), copy.ConditionalRecoveredItems.Select(static item => item.Id).Order());
        Assert.Equal(1, Ids(copy.Items, gun));
        Assert.DoesNotContain(copy.Items, item => item.Id == nowhere.Id);
        Assert.Equal(1, Ids(copy.ConditionalRecoveredItems, field));
    }

    [Fact]
    public void ALoadedWeaponAndItsAmmoGoTogether()
    {
        var arena = Areas();
        (arena.Alien.Status, arena.Alien.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Player);
        var gun = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "GUN");
        var clip = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "CLIP");
        arena.Battle.AddItemOnTile(gun, At(6, 6));
        arena.Battle.AddItemOnTile(clip, At(6, 6));
        gun.AmmoSlots[0] = clip.Id;
        BattleState.MoveToOwner(clip, null);
        clip.Slot = "";
        clip.IsAmmo = true;

        var (copy, result) = Run(arena);

        // The ammunition goes where its weapon goes, ahead of it; the weapon lies on the new stage's craft tile and the ammunition is loaded in it.
        Assert.Equal([clip.Id, gun.Id], result.TakeToNextStage.Select(static item => item.Id).TakeLast(2));
        Assert.Equal(copy.CraftInventoryTile, copy.FindItem(gun.Id)!.Tile);
        Assert.Null(copy.FindItem(clip.Id)!.Tile);
        Assert.Equal(clip.Id, copy.FindItem(gun.Id)!.AmmoSlots[0]);
    }

    [Fact]
    public void AnAbortLeavesTheSoldiersOutsideTheExitInTimeoutKnockedOut()
    {
        var arena = Areas();
        var inExit = Xcom(arena, Soldier + 50, 12, 12);
        var outside = Xcom(arena, Soldier + 51, 20, 20);

        var (copy, _) = Run(arena, aborted: true);
        Assert.Equal(BattleUnitStatus.IgnoreMe, copy.UnitById(arena.Soldier.Id)!.Status);
        Assert.Equal(BattleUnitStatus.IgnoreMe, copy.UnitById(outside.Id)!.Status);
        Assert.True(copy.UnitById(outside.Id)!.StunLevel >= copy.UnitById(outside.Id)!.Health);
        Assert.NotEqual(BattleUnitStatus.IgnoreMe, copy.UnitById(inExit.Id)!.Status);

        // Without the abort everyone who is up goes on.
        var (all, _) = Run(arena);
        Assert.NotEqual(BattleUnitStatus.IgnoreMe, all.UnitById(outside.Id)!.Status);
        Assert.NotEqual(BattleUnitStatus.IgnoreMe, all.UnitById(arena.Soldier.Id)!.Status);
    }

    [Fact]
    public void ABannedArmorGoesToTimeoutButTheLastSoldierIsStunnedInstead()
    {
        var arena = Areas(rules: Banning);
        var other = Xcom(arena, Soldier + 50, 12, 12);

        // One banned soldier among a free one: the banned one goes to timeout.
        var (some, _) = Run(arena, prepare: copy => copy.UnitById(arena.Soldier.Id)!.BannedInNextStage = true, condition: "SC_BAN");
        Assert.Equal(BattleUnitStatus.IgnoreMe, some.UnitById(arena.Soldier.Id)!.Status);
        Assert.NotEqual(BattleUnitStatus.IgnoreMe, some.UnitById(other.Id)!.Status);

        // Both banned: all but the first go; the first stays, with three times its health of stun, so the stage keeps a unit.
        var (both, _) = Run(arena, prepare: copy =>
        {
            foreach (var unit in copy.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Player)) unit.BannedInNextStage = true;
        }, condition: "SC_BAN");
        var first = both.UnitById(arena.Soldier.Id)!;
        Assert.NotEqual(BattleUnitStatus.IgnoreMe, first.Status);
        Assert.Equal(BattleUnitStatus.IgnoreMe, both.UnitById(other.Id)!.Status);
        Assert.Equal(first.Health * 3, first.StunLevel);

        // Not banned in the condition's forbidden list: nobody is sent away.
        var (none, _) = Run(arena, prepare: copy => copy.UnitById(arena.Soldier.Id)!.BannedInNextStage = true);
        Assert.NotEqual(BattleUnitStatus.IgnoreMe, none.UnitById(arena.Soldier.Id)!.Status);
    }

    [Fact]
    public void AUnitPastItsOutThresholdFallsAndItsThingsAreSortedLikeTheFloorsItems()
    {
        var arena = Areas();
        (arena.Alien.Status, arena.Alien.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Player);
        var carried = arena.Battle.InventoryOf(arena.Soldier).Select(static item => item.Id).Order().ToArray();
        arena.Soldier.StunLevel = arena.Soldier.Health;
        // Another soldier is left to be placed on the new map.
        Xcom(arena, Soldier + 50, 12, 12);

        var (copy, result) = Run(arena);

        Assert.Equal(BattleUnitStatus.Unconscious, copy.UnitById(arena.Soldier.Id)!.Status);
        Assert.DoesNotContain(copy.Items, item => item.OwnerUnitId is { } owner && arena.Battle.UnitById(owner) is not null);
        // His gun's loaded clip (2) goes with it, and the supplies lying on the craft pile (5, 6) go on as with any won stage.
        Assert.Equal(carried.Concat([2, 5, 6, 7]).Order().ToArray(), result.TakeToNextStage.Select(static item => item.Id).Order().ToArray());
        // The fallen soldier's body (7) was made for the fall, and goes on with the soldiers.
        Assert.Equal(arena.Soldier.Id, result.TakeToNextStage.Single(static item => item.Id == 7).CorpseUnitId);
    }

    [Fact]
    public void ALiveSoldierDropsTheBodyOfAnUnconsciousAlienHeCarries()
    {
        var arena = Areas();
        var carried = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "GUN");
        carried.CorpseUnitId = arena.Alien.Id;
        arena.Battle.AddItem(carried);
        carried.OwnerUnitId = arena.Soldier.Id;
        carried.Slot = "STR_BACK_PACK";
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        arena.Alien.Position = null;

        var (copy, result) = Run(arena);

        // The unit stays in the battle's items only through the recovery lists: a body that nobody carries goes home with the units' loot when no alien fights.
        Assert.DoesNotContain(copy.Items, item => item.Id == carried.Id);
        Assert.Contains(copy.GuaranteedRecoveredItems.Concat(result.TakeToNextStage), item => item.Id == carried.Id);
    }

    [Fact]
    public void TheChronoTriggerWinsAfterTheTurnLimitAsIfNoAlienWereLeft()
    {
        var arena = Areas();
        var field = Floor(arena, 3, 3);

        var (copy, result) = Run(arena, prepare: copy =>
        {
            copy.ChronoTrigger = 2;
            copy.TurnLimit = 3;
            copy.Turn = 4;
        });

        Assert.Equal([5, 6, field.Id], result.TakeToNextStage.Select(static item => item.Id));
        Assert.DoesNotContain(copy.ConditionalRecoveredItems, item => item.Id == field.Id);
    }

    [Fact]
    public void TheCustomDeploymentAndMissionMoveToTheirNextStages()
    {
        var arena = Areas();

        var (copy, result) = Run(arena, prepare: copy =>
        {
            copy.AlienCustomDeploy = "ABORT_STAGE";
            copy.AlienCustomMission = "ABORT_STAGE";
        });

        Assert.Equal((Stage, Stage, Stage), (copy.AlienCustomDeploy, copy.AlienCustomMission, result.DeploymentId));

        // A stage with no next stage (or none the mod knows) leaves none.
        var (plain, _) = Run(arena, prepare: copy =>
        {
            copy.AlienCustomDeploy = "ABORT_PLAIN";
            copy.AlienCustomMission = "";
        });
        Assert.Equal(("", ""), (plain.AlienCustomDeploy, plain.AlienCustomMission));
    }

    [Fact]
    public void TheStagesRulesSetTheTurnLimitTheTerrainTheScriptAndTheObjectives()
    {
        var arena = Areas(extraDeployments: "  - type: STAGE_RULES\n    width: 30\n    length: 40\n    height: 2\n    turnLimit: 15\n    chronoTrigger: 2\n    cheatTurn: 12\n    terrains: [TEST_TERRAIN]\n    script: BASIC\n    race: RACE_TEST\n    data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}]\n    objectiveType: 2\n    objectivesRequired: 1\n    vipSurvivalPercentage: 60\n    escapeType: 2\n    bughuntMinTurn: 7\n    shade: 5\n");

        var (copy, result) = Run(arena, stage: "STAGE_RULES");

        Assert.Equal((15, 2, 12), (copy.TurnLimit, copy.ChronoTrigger, copy.CheatTurn));
        Assert.Equal((30, 40, 2), (copy.Width, copy.Length, copy.Height));
        Assert.Equal(("TEST_TERRAIN", "BASIC"), (copy.TerrainId, copy.MapScriptId));
        Assert.Equal((60, 2, 7), (copy.VipSurvivalPercentage, copy.VipEscapeType, copy.BughuntMinTurn));
        Assert.False(copy.BughuntMode);
        Assert.Equal(5, result.WorldShade);
        Assert.Equal("TEST_TERRAIN", result.Terrain.Id);
    }

    [Fact]
    public void ARunWithTheSameStreamMakesTheSameStage()
    {
        var arena = Areas();
        var start = arena.Campaign.Random.State;

        var (first, _) = Run(arena);
        var after = arena.Campaign.Random.State;
        arena.Campaign.Random.Restore(start);
        var (second, _) = Run(arena);

        Assert.Equal(after, arena.Campaign.Random.State);
        Assert.Equal(first.Capture().Tiles.Count, second.Capture().Tiles.Count);
        Assert.Equal(first.Depth, second.Depth);
    }

    [Fact]
    public void TheTrialRefusesAStageTheReferenceCannotGenerateWithTheStreamAndTheBattleUnchanged()
    {
        var arena = Areas(extraDeployments: "  - type: STAGE_NONE\n    width: 20\n    length: 20\n    height: 2\n    script: BASIC\n    race: RACE_TEST\n    data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}]\n");
        var stream = arena.Campaign.Random.State;
        var units = arena.Battle.Units.Select(static unit => (unit.Id, unit.Status, unit.Position)).ToArray();
        var items = arena.Battle.Items.Select(static item => (item.Id, item.Tile, item.OwnerUnitId)).ToArray();
        var map = arena.Battle.Map;

        var failed = BattleNextStage.Trial(arena.Campaign, arena.Battle, "STAGE_NONE");

        Assert.Equal("battle.generation-failed", failed!.Code);
        Assert.Equal(stream, arena.Campaign.Random.State);
        Assert.Same(map, arena.Battle.Map);
        Assert.Equal(units, arena.Battle.Units.Select(static unit => (unit.Id, unit.Status, unit.Position)).ToArray());
        Assert.Equal(items, arena.Battle.Items.Select(static item => (item.Id, item.Tile, item.OwnerUnitId)).ToArray());

        // A stage that generates is not refused, and the trial still changes nothing.
        Assert.Null(BattleNextStage.Trial(arena.Campaign, arena.Battle, Stage));
        Assert.Equal(stream, arena.Campaign.Random.State);
        Assert.Same(map, arena.Battle.Map);
        Assert.Equal(units, arena.Battle.Units.Select(static unit => (unit.Id, unit.Status, unit.Position)).ToArray());
    }

    [Fact]
    public void ASoldierWhoseArmorTheStageTransformsWearsTheNewOneWithHisHealthAndManaCappedAndHisSpecialWeaponsMadeAgain()
    {
        var arena = Areas(rules: Transforming("SUIT: FLOAT_SUIT"), extraDeployments: EnviroStage);
        var soldier = arena.Soldier;
        Assert.Equal("SUIT", soldier.ArmorId);
        var oldWeapon = arena.Battle.FindItem(Assert.Single(soldier.SpecialWeaponIds))!;
        Assert.Equal("RAM", oldWeapon.ItemType);
        var before = (soldier.Stats.TimeUnits, soldier.Stats.Health, soldier.OriginalArmorId);
        var alienArmor = arena.Alien.ArmorId;

        var (copy, _) = Run(arena, stage: "STAGE_ENV", prepare: copy =>
        {
            var unit = copy.UnitById(soldier.Id)!;
            (unit.TimeUnits, unit.Health, unit.Mana, unit.Morale, unit.StunLevel) = (1, 9999, 500, 61, 3);
        });

        var unit = copy.UnitById(soldier.Id)!;
        Assert.Equal(("FLOAT_SUIT", before.OriginalArmorId), (unit.ArmorId, unit.OriginalArmorId));
        Assert.Same(arena.Rules.Armors.GetRequiredValue("FLOAT_SUIT"), unit.Armor);
        // The depth decides the movement: floating armor walks on land and flies underwater.
        Assert.Equal(copy.Depth > 0 ? 1 : 0, unit.MovementType);
        Assert.Equal(unit.MovementType, unit.OriginalMovementType);
        // Full time units and energy from the new armor's statistics; health and mana only capped; morale and stun as they were.
        Assert.Equal(before.TimeUnits + 5, unit.Stats.TimeUnits);
        Assert.Equal((unit.Stats.TimeUnits, unit.Stats.Stamina), (unit.TimeUnits, unit.Energy));
        Assert.Equal((unit.Stats.Health, Math.Min(500, (int)unit.Stats.Mana)), (unit.Health, unit.Mana));
        Assert.True(unit.Health < 9999);
        Assert.Equal((61, 3), (unit.Morale, unit.StunLevel));
        Assert.All(new[] { BattleUnit.SideFront }, side => Assert.Equal((7, 7), (unit.MaxArmor[side], unit.CurrentArmor[side])));
        // The geoscape soldier changes armor when the stage is adopted: the battle records it. The special weapon of the old armor is gone and the new armor has none.
        Assert.Equal(new BattleSoldierArmor("FLOAT_SUIT", true), copy.SoldierArmors[soldier.Id]);
        Assert.Single(copy.SoldierArmors);
        Assert.Empty(unit.SpecialWeaponIds);
        Assert.DoesNotContain(copy.Items, static item => item.ItemType == "RAM");
        // What he carries stays, and the units the environment does not name stay as they were.
        Assert.NotEmpty(copy.InventoryOf(unit));
        Assert.Equal(alienArmor, copy.UnitById(arena.Alien.Id)!.ArmorId);
    }

    [Fact]
    public void ATransformationIntoTheSameArmorStillMakesTheSpecialWeaponsAgainWithNewIds()
    {
        var arena = Areas(rules: Transforming("SUIT: SUIT"), extraDeployments: EnviroStage);
        var oldId = Assert.Single(arena.Soldier.SpecialWeaponIds);

        var (copy, _) = Run(arena, stage: "STAGE_ENV");

        var unit = copy.UnitById(arena.Soldier.Id)!;
        var fresh = copy.FindItem(Assert.Single(unit.SpecialWeaponIds))!;
        Assert.NotEqual(oldId, fresh.Id);
        Assert.Equal(("RAM", unit.Id, true), (fresh.ItemType, fresh.OwnerUnitId, fresh.IsSpecialWeapon));
        Assert.Single(copy.Items, static item => item.ItemType == "RAM");
        Assert.Null(copy.FindItem(oldId));
        Assert.Equal(new BattleSoldierArmor("SUIT", true), copy.SoldierArmors[unit.Id]);
    }

    [Fact]
    public void AVehicleOrOtherXcomUnitTakesTheNewArmorWithoutTheGeoscapeSoldierOrNewWeapons()
    {
        var arena = Areas(rules: Transforming("SMALL_VEHICLE_ARMOR: FLOAT_SUIT"), extraDeployments: EnviroStage);
        var tank = Xcom(arena, Soldier + 50, 12, 12);
        var items = arena.Battle.Items.Select(static item => item.Id).ToArray();

        var (copy, _) = Run(arena, stage: "STAGE_ENV", prepare: copy =>
        {
            var unit = copy.UnitById(tank.Id)!;
            (unit.TimeUnits, unit.Health, unit.StunLevel) = (1, 9999, 2);
        });

        var changed = copy.UnitById(tank.Id)!;
        Assert.Equal("FLOAT_SUIT", changed.ArmorId);
        Assert.Same(arena.Rules.Armors.GetRequiredValue("FLOAT_SUIT"), changed.Armor);
        Assert.Equal((changed.Stats.TimeUnits, changed.Stats.Stamina), (changed.TimeUnits, changed.Energy));
        Assert.Equal(changed.Stats.Health, changed.Health);
        Assert.Equal(2, changed.StunLevel);
        Assert.Equal((7, 7), (changed.MaxArmor[BattleUnit.SideFront], changed.CurrentArmor[BattleUnit.SideFront]));
        // Neither the soldier (SUIT is not named) nor the hostile alien (wearing the transformed armor, but not X-COM's) changes, and no item is made or lost.
        Assert.Empty(copy.SoldierArmors);
        Assert.Equal("SUIT", copy.UnitById(arena.Soldier.Id)!.ArmorId);
        Assert.Equal("SMALL_VEHICLE_ARMOR", copy.UnitById(arena.Alien.Id)!.ArmorId);
        Assert.Equal(items.Where(id => arena.Battle.FindItem(id)!.OwnerUnitId is not null).Order(),
            copy.Items.Where(item => item.OwnerUnitId is not null && items.Contains(item.Id)).Select(static item => item.Id).Order());
    }

    [Fact]
    public void AnArmorTransformationDrawsNothingFromTheGameStreamAndTheTrialLeavesTheLiveUnitsAlone()
    {
        var arena = Areas(rules: Transforming("SUIT: FLOAT_SUIT"), extraDeployments: EnviroStage);
        var stream = arena.Campaign.Random.State;
        var armor = arena.Soldier.ArmorId;
        var armors = arena.Battle.SoldierArmors.ToArray();
        var weapons = arena.Soldier.SpecialWeaponIds.ToArray();
        var items = arena.Battle.Items.Select(static item => item.Id).ToArray();

        // The stage generates, so the trial finds no refusal, and leaves the stream, the soldier's armor, his weapons and the items as they were.
        var refusal = BattleNextStage.Trial(arena.Campaign, arena.Battle, "STAGE_ENV");

        Assert.Null(refusal);
        Assert.Equal(stream, arena.Campaign.Random.State);
        Assert.Equal(armor, arena.Soldier.ArmorId);
        Assert.Equal(weapons, arena.Soldier.SpecialWeaponIds);
        Assert.Equal(armors, arena.Battle.SoldierArmors.ToArray());
        Assert.Equal(items, arena.Battle.Items.Select(static item => item.Id).ToArray());
    }

    [Fact]
    public void ACarriedUnitIsInNoExitButADroppedOneLiesWhereItWasDropped()
    {
        var arena = Areas();
        // Two unconscious soldiers whose last position is in the exit: one held by the alien (carried: no position, so outside the exit), one lying there.
        var carried = Xcom(arena, Soldier + 50, 12, 12);
        var lying = Xcom(arena, Soldier + 51, 13, 12);
        foreach (var unit in new[] { carried, lying })
        {
            unit.Position = null;
            unit.SavedPosition = unit == carried ? At(12, 12) : At(13, 12);
            unit.Status = BattleUnitStatus.Unconscious;
        }
        var body = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "GUN");
        body.CorpseUnitId = carried.Id;
        arena.Battle.AddItem(body);
        body.OwnerUnitId = arena.Alien.Id;
        body.Slot = "STR_BACK_PACK";
        // A soldier carried by a soldier is dropped at the carrier's feet first: the carrier stands in the exit, so his load lies there too.
        var carrier = Xcom(arena, Soldier + 52, 12, 13);
        var held = Xcom(arena, Soldier + 53, 20, 20);
        held.Position = null;
        held.Status = BattleUnitStatus.Unconscious;
        held.SavedPosition = At(20, 20);
        var heldBody = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "GUN");
        heldBody.CorpseUnitId = held.Id;
        arena.Battle.AddItem(heldBody);
        heldBody.OwnerUnitId = carrier.Id;
        heldBody.Slot = "STR_BACK_PACK";

        var (copy, _) = Run(arena, aborted: true);

        Assert.Equal(BattleUnitStatus.IgnoreMe, copy.UnitById(carried.Id)!.Status);
        Assert.Equal(BattleUnitStatus.Unconscious, copy.UnitById(lying.Id)!.Status);
        // The one the carrier holds is put down in the exit (where the carrier stands) and so goes on.
        Assert.Equal(BattleUnitStatus.Unconscious, copy.UnitById(held.Id)!.Status);
    }

    [Fact]
    public void ASurrenderingOrMindControlledAlienDropsItsThingsAndIsNotCountedAsFighting()
    {
        foreach (var surrender in new[] { true, false })
        {
            var arena = Areas();
            var gun = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "GUN");
            arena.Battle.AddItem(gun);
            gun.OwnerUnitId = arena.Alien.Id;
            gun.Slot = "STR_RIGHT_HAND";

            var (copy, result) = Run(arena, prepare: copy =>
            {
                var alien = copy.UnitById(arena.Alien.Id)!;
                if (surrender) alien.IsSurrendering = true;
                else alien.Faction = BattleFaction.Player;
            });

            // No alien fights on, so the dropped weapon is an ordinary recoverable item of a won stage; the alien itself is in timeout.
            Assert.Contains(result.TakeToNextStage, item => item.Id == gun.Id);
            Assert.All(result.TakeToNextStage.Where(item => item.Id == gun.Id), static item => Assert.Null(item.OwnerUnitId));
            Assert.Equal(BattleUnitStatus.IgnoreMe, copy.UnitById(arena.Alien.Id)!.Status);
        }
    }

    [Fact]
    public void ASpecialWeaponGoesOnWithAnActiveOwnerAndIsRemovedWithAFallenOne()
    {
        var arena = Areas(rules: Ram);
        var weapon = Assert.Single(arena.Soldier.SpecialWeaponIds);
        var (active, _) = Run(arena);
        Assert.NotNull(active.FindItem(weapon));
        Assert.Equal([weapon], active.UnitById(arena.Soldier.Id)!.SpecialWeaponIds);

        (arena.Soldier.Status, arena.Soldier.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Hostile);
        // Another soldier is left to be placed on the new map.
        Xcom(arena, Soldier + 50, 12, 12);
        var (dead, _) = Run(arena);
        Assert.Null(dead.FindItem(weapon));
        Assert.Empty(dead.UnitById(arena.Soldier.Id)!.SpecialWeaponIds);
    }
}
