using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Savegames.Oxce;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleOutcomeTestSupport;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S4: <c>DebriefingState</c>'s recovery routines (<c>recoverItems</c>, <c>recoverAlien</c>, <c>recoverCivilian</c>, <c>addItemsToBaseStores</c>, <c>reequipCraft</c>,
/// <c>DebriefingState.cpp:2291-2854</c>) on the arena of the debriefing tests, called on the instance <c>prepareDebriefing</c> leaves for S5a and S5b.
/// </summary>
public sealed class BattleDebriefingRecoveryTests
{
    private const string Amp = "  - type: AMP\n    battleType: 9\n";

    private const string Research = "\nresearch:\n  - name: RES_ART\n    cost: 1\n  - name: ALIEN\n    cost: 1\n";

    private const string Artifact = "  - type: ARTIFACT\n    recoveryPoints: 6\n    requires: [RES_ART]\n";

    /// <summary>A live alien item for the ALIEN unit (the unit rule names the item like itself by default).</summary>
    private const string LiveAlien = "  - type: ALIEN\n    liveAlien: true\n    prisonType: 0\n";

    /// <summary>The arena of the abort tests with a corpse item and the given items, units, other rules and rule edit.</summary>
    private static Arena Open(string items = "", string units = "", string extra = "", Func<CampaignSnapshot, CampaignSnapshot>? adjust = null, Func<string, string>? edit = null) =>
        Areas(rules: rules => (edit ?? (static text => text))(WithUnits(Replaced(rules + extra, Amp, Amp + "  - type: CORPSE\n    battleType: 11\n    recoveryPoints: 3\n" + items), units)),
            adjust: adjust);

    private static string WithUnits(string rules, string units) => units.Length == 0 ? rules : Replaced(rules, "units:\n", "units:\n" + units);

    private static Func<CampaignSnapshot, CampaignSnapshot> WithPrison(bool enforced = false) => snapshot => WithPrisonFacility(snapshot) with
    {
        Options = snapshot.Options with { StorageLimitsEnforced = enforced },
    };

    private sealed record Recovery(Arena Arena, BattleDebriefing Debriefing, CampaignState.BaseState Base, CampaignState.CraftState? Craft)
    {
        public int Stored(string item) => Arena.Campaign.Capture().Bases.Single(owner => owner.Id == Base.Id).Items.GetValueOrDefault(item);

        public (int Quantity, int Score) Stat(string name) => BattleOutcomeTestSupport.Stat(Debriefing, name);

        public void Recover(params BattleItem[] items) => Debriefing.RecoverItems(items, Base, Craft);

        public IReadOnlyList<TransferSnapshot> Transfers => Arena.Campaign.Capture().Bases.Single(owner => owner.Id == Base.Id).Transfers;

        public string States => string.Join(",", Debriefing.ContainmentStates.Select(static pair => $"{pair.Key}:{pair.Value}"));
    }

    private static Recovery Start(Arena arena)
    {
        var debriefing = RunDebriefing(arena.Campaign, arena.Battle, DebriefStage.ToUnits);
        var owner = arena.Campaign.BaseStates.Single(candidate => candidate.Id == debriefing.Site.BaseId);
        var craft = owner.Crafts.Find(candidate => candidate.Id == debriefing.Site.CraftId && arena.Rules.Crafts.GetExternalId(candidate.Rule) == debriefing.Site.CraftType);
        return new Recovery(arena, debriefing, owner, craft);
    }

    private static BattleItem Item(Arena arena, string type, Action<BattleItem>? set = null) => PutItem(arena, type, set: set);

    private static BattleItem Body(Arena arena, BattleUnit unit, string type = "CORPSE") => Item(arena, type, item => item.CorpseUnitId = unit.Id);

    /// <summary>A weapon with the clip loaded into its first slot (the clip is ammunition, not an item of its own).</summary>
    private static BattleItem Loaded(Arena arena, string weapon, string clip, int rounds, Action<BattleItem>? set = null)
    {
        var ammo = Item(arena, clip, item => item.AmmoQuantity = rounds);
        var gun = Item(arena, weapon, set);
        gun.IsWeaponWithAmmo = true;
        gun.AmmoSlots[0] = ammo.Id;
        ammo.IsAmmo = true;
        return gun;
    }

    // ---- the stores ----

    [Fact]
    public void AWeightedTransformationRollsEachItemAndAnUnweightedOneAddsItsWeightTimesTheQuantity()
    {
        var arena = Open("  - type: SRC\n    recoveryTransformations: {DST: [1, 2, 3], FLAT: [4]}\n  - type: DST\n  - type: FLAT\n");
        var recovery = Start(arena);
        var start = arena.Campaign.Capture().RandomState;
        recovery.Debriefing.AddItemsToBaseStores(arena.Rules.Items.GetRequired("SRC"), recovery.Base, 6, considerTransformations: true);
        // The targets go by name; each of the six items takes one draw for DST (outcome i adds i items), FLAT none.
        var replay = new SplitMix64RandomSource(start);
        var expected = 0;
        for (var count = 0; count < 6; count++) expected += replay.NextInclusive(1, 6) switch { 1 => 0, 2 or 3 => 1, _ => 2 };
        Assert.Equal((expected, 24, 0), (recovery.Stored("DST"), recovery.Stored("FLAT"), recovery.Stored("SRC")));
        Assert.Equal(replay.State, arena.Campaign.Capture().RandomState);

        // Without the option the item itself is stored and nothing is drawn.
        var before = arena.Campaign.Capture().RandomState;
        recovery.Debriefing.AddItemsToBaseStores(arena.Rules.Items.GetRequired("SRC"), recovery.Base, 2, considerTransformations: false);
        Assert.Equal((2, before), (recovery.Stored("SRC"), arena.Campaign.Capture().RandomState));
    }

    [Fact]
    public void WeightedTransformationsRollInTheOrderOfTheirNamesAndATotalWeightBelowOneDrawsAndAddsNothing()
    {
        var arena = Open("  - type: SRC\n    recoveryTransformations: {ZZ: [1, 2], AA: [1, 3]}\n  - type: ZZ\n  - type: AA\n  - type: BAD\n    recoveryTransformations: {AA: [0, 0]}\n");
        var recovery = Start(arena);
        var start = arena.Campaign.Capture().RandomState;
        recovery.Debriefing.AddItemsToBaseStores(arena.Rules.Items.GetRequired("SRC"), recovery.Base, 5, considerTransformations: true);
        // AA (total 4) takes its five draws before ZZ (total 3) takes its five: the ID order, not the order the mod wrote them.
        var replay = new SplitMix64RandomSource(start);
        var aa = Enumerable.Range(0, 5).Count(_ => replay.NextInclusive(1, 4) > 1);
        var zz = Enumerable.Range(0, 5).Count(_ => replay.NextInclusive(1, 3) > 1);
        Assert.Equal((aa, zz, replay.State), (recovery.Stored("AA"), recovery.Stored("ZZ"), arena.Campaign.Capture().RandomState));

        // Weights that total nothing: the reference divides by zero; the port draws nothing and adds nothing (ADR 0044).
        var before = arena.Campaign.Capture().RandomState;
        recovery.Debriefing.AddItemsToBaseStores(arena.Rules.Items.GetRequired("BAD"), recovery.Base, 3, considerTransformations: true);
        Assert.Equal((aa, before), (recovery.Stored("AA"), arena.Campaign.Capture().RandomState));
    }

    // ---- recoverItems ----

    [Fact]
    public void ACorpseIsRecoveredByItsUnitsStatusAndADeadSoldiersBodyIsMarkedRecovered()
    {
        var arena = Open("  - type: CORPSE_NO\n    battleType: 11\n    recoverCorpse: false\n");
        var recovery = Start(arena);
        arena.Alien.Status = BattleUnitStatus.Dead;
        recovery.Recover(Body(arena, arena.Alien));
        // The dead alien's corpse is the armor's geoscape item, scored with the corpse item's points.
        Assert.Equal((1, 3, 1), (recovery.Stat("STR_ALIEN_CORPSES_RECOVERED").Quantity, recovery.Stat("STR_ALIEN_CORPSES_RECOVERED").Score, recovery.Stored("CORPSE")));
        // A corpse that is not recoverable gives nothing, but the dead soldier's body is marked whatever happens.
        recovery.Recover(Body(arena, arena.Alien, "CORPSE_NO"));
        Assert.Equal(1, recovery.Stat("STR_ALIEN_CORPSES_RECOVERED").Quantity);
        arena.Soldier.Status = BattleUnitStatus.Dead;
        bool Recovered() => arena.Campaign.Capture().Bases[0].Soldiers.Single(soldier => soldier.Id == arena.Soldier.SoldierId).Personal!.CorpseRecovered;
        Assert.False(Recovered());
        recovery.Recover(Body(arena, arena.Soldier, "CORPSE_NO"));
        Assert.True(Recovered());
        Assert.Equal(1, recovery.Stat("STR_ALIEN_CORPSES_RECOVERED").Quantity);
    }

    [Fact]
    public void AnAmmoSlotsNodeThatIsNoSequenceHasNoAmmoAndTheSingleAmmoItemIsIgnoredAsEquipmentLayoutItemLoadDoes()
    {
        // EquipmentLayoutItem::load takes the ammoItemSlots branch for any present node; ammoItem is only the branch of an entry without it.
        var arena = Open(edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor",
            "  - type: ALIEN\n    civilianRecoveryType: RECRUIT\n    spawnedSoldier: {equipmentLayout: [" +
            "{itemType: GUN, slot: STR_RIGHT_HAND, ammoItemSlots: 5, ammoItem: CLIP}, {itemType: GUN, slot: STR_RIGHT_HAND, ammoItem: CLIP}]}\n    armor"));
        var recovery = Start(arena);
        recovery.Debriefing.RecoverCivilian(arena.Alien, recovery.Base, recovery.Craft);
        var layout = Assert.Single(recovery.Transfers).Soldier!.Personal!.EquipmentLayout;
        Assert.Equal(["", "CLIP"], layout.Select(static item => item.AmmoItems[0]));
    }

    [Fact]
    public void AnAmmoItemNamedStrNoneOrTheNullNameIsAnEmptySlotAndTheEntryIsKept()
    {
        // Branch audit B-L1: Mod::getItem returns null without an error for Armor::NONE ("STR_NONE") and, by isEmptyRuleName, for
        // Mod::STR_NULL, so EquipmentLayoutItem::load keeps the entry with no ammunition in that slot.
        var arena = Open(edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor",
            "  - type: ALIEN\n    civilianRecoveryType: RECRUIT\n    spawnedSoldier: {equipmentLayout: [" +
            "{itemType: GUN, slot: STR_RIGHT_HAND, ammoItem: STR_NONE}, {itemType: GUN, slot: STR_RIGHT_HAND, ammoItemSlots: [CLIP, STR_NONE, \"\\0\"]}]}\n    armor"));
        var recovery = Start(arena);
        recovery.Debriefing.RecoverCivilian(arena.Alien, recovery.Base, recovery.Craft);
        var layout = Assert.Single(recovery.Transfers).Soldier!.Personal!.EquipmentLayout;
        Assert.Equal(2, layout.Count);
        Assert.Equal(["", "", "", ""], layout[0].AmmoItems);
        Assert.Equal(["CLIP", "", "", ""], layout[1].AmmoItems);
    }

    [Fact]
    public void ABodyItemWithNoUnitRecoversNothingWhereTheReferenceDereferencesNull()
    {
        // recoverItems reads bi->getUnit()->getStatus() of every recoverable body item; a mod's map or deployment can place one with no unit (ADR 0044).
        var arena = Open();
        var recovery = Start(arena);
        var before = arena.Campaign.Capture().RandomState;
        recovery.Recover(Item(arena, "CORPSE"), Item(arena, "CORPSE", item => item.CorpseUnitId = 9999));
        Assert.Equal((0, 0, 0, before), (recovery.Stat("STR_ALIEN_CORPSES_RECOVERED").Quantity, recovery.Stat("STR_ALIEN_ARTIFACTS_RECOVERED").Quantity, recovery.Stored("CORPSE"),
            arena.Campaign.Capture().RandomState));
    }

    [Fact]
    public void ADeadSoldierWhoDiedInBattleIsMarkedRecoveredInTheMemorial()
    {
        var arena = Open();
        var recovery = Start(arena);
        var id = arena.Soldier.SoldierId!.Value;
        Assert.True(arena.Campaign.KillSoldierInBattle(id, new BattleUnitKillSnapshot()));
        Assert.DoesNotContain(arena.Campaign.Capture().Bases[0].Soldiers, soldier => soldier.Id == id);
        Assert.False(arena.Campaign.Capture().DeadSoldiers.Single().Soldier.Personal!.CorpseRecovered);
        arena.Soldier.Status = BattleUnitStatus.Dead;
        recovery.Recover(Body(arena, arena.Soldier));
        var dead = arena.Campaign.Capture().DeadSoldiers.Single().Soldier;
        Assert.Equal((id, true), (dead.Id, dead.Personal!.CorpseRecovered));
    }

    [Fact]
    public void TheAlienFuelIsMatchedByTheItemsNameNotItsType()
    {
        // ALT is a different item named like the fuel (the item named CLIP is the fuel's stat as well, but only by its name).
        var fuel = Start(Open("  - type: ALT\n    name: CLIP\n    recoveryPoints: 4\n"));
        fuel.Recover(Item(fuel.Arena, "ALT"));
        Assert.Equal((50, 4, 0), (fuel.Stat("CLIP").Quantity, fuel.Stat("CLIP").Score, fuel.Stored("ALT")));
        var renamed = Start(Open(edit: static rules => Replaced(rules, "  - type: CLIP\n    battleType: 2\n", "  - type: CLIP\n    name: OTHER\n    battleType: 2\n")));
        renamed.Recover(Item(renamed.Arena, "CLIP"));
        Assert.Equal((0, 1), (renamed.Stat("CLIP").Quantity, renamed.Debriefing.Rounds.Count));
    }

    [Fact]
    public void AnAmmunitionLoadedInAWeaponIsLeftToTheWeaponWhenItIsInTheListToo()
    {
        var arena = Open("  - type: CLIP_B\n    battleType: 2\n    clipSize: 10\n  - type: GUN_B\n    battleType: 1\n    compatibleAmmo: [CLIP_B]\n");
        var recovery = Start(arena);
        var gun = Loaded(arena, "GUN_B", "CLIP_B", 7);
        recovery.Recover(gun, arena.Battle.FindItem(gun.AmmoSlots[0]!.Value)!);
        Assert.Equal((7, 1), (recovery.Debriefing.Rounds[arena.Rules.Items.GetRequired("CLIP_B")], recovery.Stored("GUN_B")));
    }

    [Fact]
    public void AnArtifactScoresWhenItsResearchIsOpenOrTheModGivesTheScoreAnywayAndTheAlienFuelIsAStat()
    {
        var recovery = Start(Open(Artifact, extra: Research));
        recovery.Recover(Item(recovery.Arena, "ARTIFACT"));
        Assert.Equal((1, 6, 1), (recovery.Stat("STR_ALIEN_ARTIFACTS_RECOVERED").Quantity, recovery.Stat("STR_ALIEN_ARTIFACTS_RECOVERED").Score, recovery.Stored("ARTIFACT")));
        // X-COM's own items are recovered without points.
        recovery.Recover(Item(recovery.Arena, "ARTIFACT", item => item.XcomProperty = true));
        Assert.Equal((1, 2), (recovery.Stat("STR_ALIEN_ARTIFACTS_RECOVERED").Quantity, recovery.Stored("ARTIFACT")));

        // Researched: no points, unless the mod gives the score for researched artifacts as well.
        foreach (var (give, expected) in new[] { (false, 0), (true, 6) })
        {
            var open = Open(Artifact, extra: Research + (give ? "giveScoreAlsoForResearchedArtifacts: true\n" : ""),
                adjust: static snapshot => snapshot with { CompletedResearch = ["RES_ART"] });
            var researched = Start(open);
            researched.Recover(Item(open, "ARTIFACT"));
            Assert.Equal((expected, 1), (researched.Stat("STR_ALIEN_ARTIFACTS_RECOVERED").Score, researched.Stored("ARTIFACT")));
        }

        // The alien fuel is counted as 50 units with the item's points, and is not stored.
        var fuel = Start(Open(edit: static rules => Replaced(rules, "  - type: CLIP\n    battleType: 2\n", "  - type: CLIP\n    battleType: 2\n    recoveryPoints: 2\n")));
        fuel.Recover(Item(fuel.Arena, "CLIP"));
        Assert.Equal((50, 2, 0, 0), (fuel.Stat("CLIP").Quantity, fuel.Stat("CLIP").Score, fuel.Stored("CLIP"), fuel.Debriefing.Rounds.Count));
    }

    [Fact]
    public void ClipsAndBuiltInAmmunitionAreCountedByRoundsAndWeaponsAreRecoveredWithoutTheirLoadedAmmunition()
    {
        var arena = Open("  - type: CLIP_B\n    battleType: 2\n    clipSize: 10\n  - type: CLIP_R\n    battleType: 2\n    clipSize: 10\n    isAmmoRechargeable: true\n" +
            "  - type: CLIP_Z\n    battleType: 2\n  - type: GUN_B\n    battleType: 1\n    compatibleAmmo: [CLIP_B]\n  - type: KNIFE\n    battleType: 3\n    clipSize: 8\n");
        var recovery = Start(arena);
        // A clip counts its rounds, a rechargeable one all of them, one with no clip size is recovered whole; a loaded clip is the weapon's.
        recovery.Recover(Item(arena, "CLIP_B", item => item.AmmoQuantity = 4), Item(arena, "CLIP_R", item => item.AmmoQuantity = 1), Item(arena, "CLIP_Z"), Loaded(arena, "GUN_B", "CLIP_B", 7));
        var rounds = recovery.Debriefing.Rounds.ToDictionary(pair => arena.Rules.Items.GetExternalId(pair.Key), pair => pair.Value);
        Assert.Equal((11, 10, 1, 1, 0), (rounds["CLIP_B"], rounds["CLIP_R"], recovery.Stored("CLIP_Z"), recovery.Stored("GUN_B"), recovery.Stored("CLIP_B")));
        // A weapon with no ammunition slot keeps its rounds in it: they are counted and the weapon itself is not recovered.
        recovery.Recover(Item(arena, "KNIFE", item => item.AmmoQuantity = 5));
        Assert.Equal((5, 0), (recovery.Debriefing.Rounds[arena.Rules.Items.GetRequired("KNIFE")], recovery.Stored("KNIFE")));
    }

    [Fact]
    public void AConsumableMedikitRemembersItsThreeQuantitiesAndAPrimedConsumableOrAFixedItemIsNotRecovered()
    {
        var arena = Open("  - type: MEDIKIT\n    battleType: 6\n    isConsumable: true\n    healQuantity: 4\n    painKiller: 3\n    stimulant: 2\n  - type: KIT\n    battleType: 6\n" +
            "  - type: PRIMED\n    battleType: 4\n    isConsumable: true\n");
        var recovery = Start(arena);
        recovery.Recover(Item(arena, "MEDIKIT", item => (item.HealQuantity, item.PainKillerQuantity, item.StimulantQuantity) = (3, 2, 1)),
            Item(arena, "MEDIKIT", item => (item.HealQuantity, item.PainKillerQuantity, item.StimulantQuantity) = (1, 1, 1)), Item(arena, "KIT"),
            Item(arena, "PRIMED", item => item.FuseTimer = 2), Item(arena, "PRIMED"));
        var medikit = arena.Rules.Items.GetRequired("MEDIKIT");
        Assert.Equal((4, 3, 2), (recovery.Debriefing.RoundsHeal[medikit], recovery.Debriefing.RoundsPainKiller[medikit], recovery.Debriefing.RoundsStimulant[medikit]));
        // The medikits wait for the conversion; a medikit that is not consumable is recovered whole; a primed consumable is lost, an unprimed one kept.
        Assert.Equal((0, 1, 1), (recovery.Stored("MEDIKIT"), recovery.Stored("KIT"), recovery.Stored("PRIMED")));
    }

    [Fact]
    public void AFixedWeaponOnASoldierGivesItsAmmunitionAndAVehicleLeavesItsFixedAmmunitionToTheVehicle()
    {
        var arena = Open("  - type: FIXED_GUN\n    fixedWeapon: true\n    battleType: 1\n    compatibleAmmo: [CLIP_B]\n  - type: CLIP_B\n    battleType: 2\n    clipSize: 10\n" +
            "  - type: TANK\n    fixedWeapon: true\n    battleType: 1\n    compatibleAmmo: [TANK_CLIP]\n    ammo: {1: {compatibleAmmo: [CLIP_B]}}\n    vehicleFixedAmmoSlot: 0\n  - type: TANK_CLIP\n    battleType: 2\n    clipSize: 20\n",
            units: "  - type: TANK\n    armor: SMALL_VEHICLE_ARMOR\n");
        var recovery = Start(arena);
        var tank = Xcom(arena, 70, 20, 21, unitType: "TANK");
        // The soldier's fixed weapon is not recovered, its ammunition is.
        recovery.Recover(Loaded(arena, "FIXED_GUN", "CLIP_B", 6, item => item.OwnerUnitId = arena.Soldier.Id));
        Assert.Equal((6, 0), (recovery.Debriefing.Rounds[arena.Rules.Items.GetRequired("CLIP_B")], recovery.Stored("FIXED_GUN")));
        // A vehicle's fixed clip is the vehicle's own; the ammunition in the other slot is recovered.
        var gun = Loaded(arena, "TANK", "TANK_CLIP", 20, item => item.OwnerUnitId = tank.Id);
        var spare = Item(arena, "CLIP_B", item => item.AmmoQuantity = 9);
        gun.AmmoSlots[1] = spare.Id;
        spare.IsAmmo = true;
        recovery.Recover(gun);
        Assert.False(recovery.Debriefing.Rounds.ContainsKey(arena.Rules.Items.GetRequired("TANK_CLIP")));
        Assert.Equal((15, 0), (recovery.Debriefing.Rounds[arena.Rules.Items.GetRequired("CLIP_B")], recovery.Stored("TANK")));
    }

    [Fact]
    public void AnItemWithNoBattleTypeSendsTheCraftsBackToRefuelling()
    {
        // The refuel item of the craft arrives while it is ready and short of fuel (Craft::reuseItem).
        var recovery = Start(Open(adjust: Ready("STR_READY"), edit: static rules => Replaced(rules, "  - type: SHIP\n", "  - type: SHIP\n    refuelItem: SUPPLY\n    fuelMax: 100\n")));
        recovery.Recover(Item(recovery.Arena, "SUPPLY"));
        Assert.Equal(("STR_REFUELLING", 5), (recovery.Arena.Campaign.Capture().Bases[0].Crafts.Single(craft => craft.RuleId == "SHIP").Logistics!.Status, recovery.Stored("SUPPLY")));
    }

    private static Func<CampaignSnapshot, CampaignSnapshot> Ready(string status) => snapshot => snapshot.WithCraft("SHIP", craft => craft with
    {
        Logistics = craft.Logistics! with { Status = status, Fuel = 0 },
    });

    // ---- recoverAlien ----

    [Fact]
    public void AStunnedAlienIsRecoveredLiveScoredByItsResearchAndMarkedWhenTheBaseIsOverfull()
    {
        foreach (var (enforced, prisoners, state) in new[] { (false, 2, 0), (true, 2, 0), (true, 3, 2) })
        {
            var arena = Open(LiveAlien, extra: SimplePrison + Research, adjust: WithPrison(enforced), edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor", "  - type: ALIEN\n    value: 7\n    armor"));
            var recovery = Start(arena);
            var prison = arena.Rules.Items.GetRequired("ALIEN");
            recovery.Base.Items[prison] = prisoners - 1;
            arena.Alien.Status = BattleUnitStatus.Unconscious;
            recovery.Recover(Body(arena, arena.Alien));
            // The alien's research topic is open: twice its value. The state is 2 only when the stores then hold more than the prison does and limits are enforced.
            Assert.Equal((1, 14, prisoners), (recovery.Stat("STR_LIVE_ALIENS_RECOVERED").Quantity, recovery.Stat("STR_LIVE_ALIENS_RECOVERED").Score, recovery.Stored("ALIEN")));
            Assert.Equal(state == 2 ? "0:2" : "", recovery.States);
        }
    }

    [Fact]
    public void ALiveAlienScoresDoubleWhenTheModGivesTheScoreForResearchedTopicsAndTenWhenItHasNoResearchTopic()
    {
        string Edit(string rules) => Replaced(rules, "  - type: ALIEN\n    armor", "  - type: ALIEN\n    value: 7\n    armor");
        var given = Open(LiveAlien, extra: SimplePrison + Research + "giveScoreAlsoForResearchedArtifacts: true\n", edit: Edit, adjust: snapshot => WithPrison()(snapshot) with { CompletedResearch = ["ALIEN"] });
        var researched = Start(given);
        researched.Debriefing.RecoverAlien(given.Alien, researched.Base, researched.Craft);
        Assert.Equal(14, researched.Stat("STR_LIVE_ALIENS_RECOVERED").Score);
        var none = Open(LiveAlien, extra: SimplePrison, edit: Edit, adjust: WithPrison());
        var topicless = Start(none);
        topicless.Debriefing.RecoverAlien(none.Alien, topicless.Base, topicless.Craft);
        Assert.Equal(10, topicless.Stat("STR_LIVE_ALIENS_RECOVERED").Score);
    }

    [Fact]
    public void AResearchProjectHoldingALiveAlienStillOccupiesAContainmentCell()
    {
        const string Held = "\nresearch:\n  - name: ALIEN\n    cost: 1\n    needItem: true\n    destroyItem: true\n";
        var arena = Open(LiveAlien, extra: SimplePrison + Held, adjust: WithPrison(enforced: true));
        var recovery = Start(arena);
        recovery.Base.Items[arena.Rules.Items.GetRequired("ALIEN")] = 1;
        recovery.Base.Research.Add(new CampaignState.ResearchProjectState(arena.Rules.Research.GetRequired("ALIEN"), 0, 0, 10));
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        recovery.Recover(Body(arena, arena.Alien));
        // Two aliens in the stores and one in the laboratory exceed the prison of two.
        Assert.Equal(("0:2", 2), (recovery.States, recovery.Stored("ALIEN")));
    }

    [Fact]
    public void AnAlienLeftFromThePreviousStageIsRecoveredOnlyWhenItIsAliveAndStunnedPastItsHealth()
    {
        var arena = Open(LiveAlien, extra: SimplePrison, adjust: WithPrison());
        var recovery = Start(arena);
        (arena.Alien.Status, arena.Alien.Health, arena.Alien.StunLevel) = (BattleUnitStatus.IgnoreMe, 10, 10);
        recovery.Recover(Body(arena, arena.Alien));
        Assert.Equal((0, 0), (recovery.Stat("STR_LIVE_ALIENS_RECOVERED").Quantity, recovery.Stored("ALIEN")));
        arena.Alien.StunLevel = 11;
        recovery.Recover(Body(arena, arena.Alien));
        Assert.Equal((1, 1), (recovery.Stat("STR_LIVE_ALIENS_RECOVERED").Quantity, recovery.Stored("ALIEN")));
    }

    [Fact]
    public void ALiveAlienScoresTenWhenItsResearchIsDoneAndSurrenderedWhenItGaveUpOrTheBattleWasWonBySurrender()
    {
        var done = Open(LiveAlien, extra: SimplePrison + Research, adjust: snapshot => WithPrison()(snapshot) with { CompletedResearch = ["ALIEN"] });
        var recovery = Start(done);
        done.Alien.IsSurrendering = true;
        recovery.Debriefing.RecoverAlien(done.Alien, recovery.Base, recovery.Craft);
        Assert.Equal((1, 10, 1), (recovery.Stat("STR_LIVE_ALIENS_SURRENDERED").Quantity, recovery.Stat("STR_LIVE_ALIENS_SURRENDERED").Score, recovery.Stored("ALIEN")));
        // A unit that is out is not surrendered unless the battle's trigger says so.
        var given = Open(LiveAlien, extra: SimplePrison + Research, adjust: snapshot => WithPrison()(snapshot) with { CompletedResearch = ["ALIEN"] });
        var other = Start(given);
        given.Alien.Status = BattleUnitStatus.Unconscious;
        given.Alien.IsSurrendering = true;
        other.Debriefing.RecoverAlien(given.Alien, other.Base, other.Craft);
        Assert.Equal((1, 0), (other.Stat("STR_LIVE_ALIENS_RECOVERED").Quantity, other.Stat("STR_LIVE_ALIENS_SURRENDERED").Quantity));
        // The battle won by the aliens' surrender takes every unit that is still up for surrendered.
        (given.Alien.Status, given.Alien.IsSurrendering, given.Battle.ChronoTrigger) = (BattleUnitStatus.Standing, false, BattleState.ForceWinSurrender);
        other.Debriefing.RecoverAlien(given.Alien, other.Base, other.Craft);
        Assert.Equal((1, 1), (other.Stat("STR_LIVE_ALIENS_RECOVERED").Quantity, other.Stat("STR_LIVE_ALIENS_SURRENDERED").Quantity));
    }

    [Fact]
    public void AnAlienNoBaseCanKeepIsKilledAndItsCorpseRecoveredWhileAnotherBasesPrisonKeepsItAsOverfull()
    {
        var arena = Open(LiveAlien, extra: SimplePrison);
        var recovery = Start(arena);
        arena.Alien.Status = BattleUnitStatus.Unconscious;
        recovery.Recover(Body(arena, arena.Alien));
        // No containment anywhere: state 1, the corpse (the armor's geoscape item) recovered with its points, nothing live.
        Assert.Equal(("0:1", 0, 1, 1, 0), (recovery.States, recovery.Stored("ALIEN"), recovery.Stat("STR_ALIEN_CORPSES_RECOVERED").Quantity, recovery.Stored("CORPSE"),
            recovery.Stat("STR_LIVE_ALIENS_RECOVERED").Quantity));

        // Another base has a prison: the alien goes to this base, which then has none, so it is overfull.
        var elsewhere = Start(Open(LiveAlien, extra: SimplePrison));
        var prison = elsewhere.Arena.Rules.Facilities.GetRequired("PRISON");
        elsewhere.Arena.Campaign.BaseStates.Add(new CampaignState.BaseState(9, "BASE_B", 0, 0, [new CampaignState.FacilityState(prison, 0, 0, 0, 0, false, false, false)], [], [], [], 0, 0));
        elsewhere.Arena.Alien.Status = BattleUnitStatus.Unconscious;
        elsewhere.Recover(Body(elsewhere.Arena, elsewhere.Arena.Alien));
        Assert.Equal(("0:2", 1), (elsewhere.States, elsewhere.Stored("ALIEN")));
    }

    [Fact]
    public void ALiveAlienThatTransformsOnlyTransformsAndOneWithNoLiveItemIsRecoveredAsACivilianOrNotAtAll()
    {
        var arena = Open(LiveAlien.Replace("liveAlien: true\n", "liveAlien: true\n    recoveryTransformations: {SCRAP: [3]}\n", StringComparison.Ordinal) + "  - type: SCRAP\n", extra: SimplePrison,
            adjust: WithPrison());
        var recovery = Start(arena);
        recovery.Debriefing.RecoverAlien(arena.Alien, recovery.Base, recovery.Craft);
        Assert.Equal((3, 0, 0, 0), (recovery.Stored("SCRAP"), recovery.Stored("ALIEN"), recovery.Stat("STR_LIVE_ALIENS_RECOVERED").Quantity, recovery.Debriefing.ContainmentStates.Count));

        // No live alien item and no civilian type: nothing is recovered, nothing is drawn (the reference throws; ADR 0044).
        var none = Start(Open());
        var start = none.Arena.Campaign.Capture().RandomState;
        none.Debriefing.RecoverAlien(none.Arena.Alien, none.Base, none.Craft);
        Assert.Equal((start, 0, 0), (none.Arena.Campaign.Capture().RandomState, none.Transfers.Count, none.Debriefing.Stats.Sum(static stat => stat.Quantity)));

        // With a civilian type it is recovered as one.
        var scientist = Start(Open(edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor", "  - type: ALIEN\n    civilianRecoveryType: STR_SCIENTIST\n    armor")));
        scientist.Debriefing.RecoverAlien(scientist.Arena.Alien, scientist.Base, scientist.Craft);
        Assert.Equal([(CampaignTransferKind.Scientist, 24)], scientist.Transfers.Select(static transfer => (transfer.Kind, transfer.Hours)).ToArray());
    }

    // ---- recoverCivilian ----

    [Fact]
    public void ACivilianIsRecoveredAsAScientistAnEngineerAnItemOrALiveAlienByItsRecoveryType()
    {
        Recovery Civil(string type, string items = "  - type: GOODIE\n") => Start(Open(items, extra: SimplePrison, adjust: WithPrison(),
            edit: rules => Replaced(rules, "  - type: ALIEN\n    armor", $"  - type: ALIEN\n    civilianRecoveryType: {type}\n    armor")));
        var engineer = Civil("STR_ENGINEER");
        engineer.Debriefing.RecoverCivilian(engineer.Arena.Alien, engineer.Base, engineer.Craft);
        Assert.Equal([(CampaignTransferKind.Engineer, 24, 1)], engineer.Transfers.Select(static transfer => (transfer.Kind, transfer.Hours, transfer.Quantity)).ToArray());
        var item = Civil("GOODIE");
        item.Debriefing.RecoverCivilian(item.Arena.Alien, item.Base, item.Craft);
        Assert.Equal((1, 0), (item.Stored("GOODIE"), item.Transfers.Count));
        // A live alien item as the civilian's: kept when the base has a prison (and no state), else killed with state 1.
        var kept = Civil("PRISONER", "  - type: PRISONER\n    liveAlien: true\n    prisonType: 0\n");
        kept.Debriefing.RecoverCivilian(kept.Arena.Alien, kept.Base, kept.Craft);
        Assert.Equal((1, 0), (kept.Stored("PRISONER"), kept.Debriefing.ContainmentStates.Count));
        var killed = Start(Open("  - type: PRISONER\n    liveAlien: true\n    prisonType: 0\n", edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor", "  - type: ALIEN\n    civilianRecoveryType: PRISONER\n    armor")));
        killed.Debriefing.RecoverCivilian(killed.Arena.Alien, killed.Base, killed.Craft);
        Assert.Equal(("0:1", 0), (killed.States, killed.Stored("PRISONER")));
        // STR_NONE (or no type) recovers nothing.
        var nothing = Civil("STR_NONE");
        nothing.Debriefing.RecoverCivilian(nothing.Arena.Alien, nothing.Base, nothing.Craft);
        Assert.Equal((0, 0), (nothing.Transfers.Count, nothing.Stored("GOODIE")));
    }

    [Fact]
    public void ACivilianIsRecoveredAsASoldierFromItsTemplateAndNameWithTheDrawsInTheReferencesOrder()
    {
        var arena = Open(edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor", "  - type: ALIEN\n    civilianRecoveryType: RECRUIT\n    spawnedPersonName: Rescued Person\n    spawnedSoldier: {rank: 2}\n    armor"));
        var recovery = Start(arena);
        var rule = arena.Campaign.Capture().Bases[0].Soldiers[0].RuleId;
        Assert.Equal("RECRUIT", rule);
        var start = arena.Campaign.Capture().RandomState;
        recovery.Debriefing.RecoverCivilian(arena.Alien, recovery.Base, recovery.Craft);
        var transfer = Assert.Single(recovery.Transfers);
        Assert.Equal((CampaignTransferKind.Soldier, 24, "Rescued Person", 2), (transfer.Kind, transfer.Hours, transfer.Soldier!.Personal!.Name, transfer.Soldier.Personal.Rank));
        Assert.NotEqual(start, arena.Campaign.Capture().RandomState);
        Assert.DoesNotContain(arena.Campaign.Capture().Bases[0].Soldiers, soldier => soldier.Id == transfer.Soldier.Id);
    }

    [Fact]
    public void ASoldierRecoveryDrawsTheNationalityThenGeneratesThenAppliesTheTemplateAndKeepsTheUnitsName()
    {
        var arena = Open(extra: "\nhireByCountryOdds: 100\n", edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor",
            "  - type: ALIEN\n    civilianRecoveryType: RECRUIT\n    spawnedPersonName: Rescued Person\n    spawnedSoldier: {randomTransformationBonuses: {A: 1, B: 2}}\n    armor"));
        var recovery = Start(arena);
        var start = arena.Campaign.Capture().RandomState;
        var names = arena.Campaign.BaseStates.SelectMany(static owner => owner.Soldiers).Select(static soldier => soldier.Personal?.Name ?? "").ToHashSet(StringComparer.Ordinal);
        recovery.Debriefing.RecoverCivilian(arena.Alien, recovery.Base, recovery.Craft);
        var replay = new SplitMix64RandomSource(start);
        replay.NextInclusive(0, 99); // The nationality by country draws first and finds the country of the craft's place (the first name pool).
        var definition = arena.Rules.Soldiers.GetRequiredValue("RECRUIT");
        var personal = SoldierGeneration.Generate(definition, arena.Rules.Armors.GetExternalId(definition.Armor), 0, names, replay, autoCombatDefault: true);
        var template = arena.Rules.Units.GetRequiredValue("ALIEN").SpawnedTemplate!;
        personal = SoldierGeneration.ApplyTemplate(personal, template, definition, arena.Rules, replay);
        var soldier = Assert.Single(recovery.Transfers).Soldier!.Personal!;
        Assert.Equal((replay.State, string.Join(',', personal.TransformationBonuses)), (arena.Campaign.Capture().RandomState, string.Join(',', soldier.TransformationBonuses)));
        Assert.Equal("Rescued Person", soldier.Name);
    }

    [Fact]
    public void ASoldierRecoveredFromATemplateTakesItsDiaryLayoutTagsAndInterceptionCacheAsSoldierLoadReadsThem()
    {
        // The layout entry naming a missing item is skipped, as is the tag the content does not declare; the diary replaces the empty one.
        const string Template = "spawnedSoldier: {rank: 2, dailyDogfightExperienceCache: {firing: 3, bravery: 1, tu: 5}, " +
            "equipmentLayout: [{itemType: GUN, slot: STR_RIGHT_HAND, slotX: 1}, {itemType: MISSING, slot: STR_RIGHT_HAND}], " +
            "personalEquipmentLayout: [{itemType: GUN, slot: STR_RIGHT_HAND, slotX: 2}], " +
            "diary: {monthsService: 4, ufosShotDownTotal: 2, ufosDamageTotal: 5, missionIdList: [7, 9]}, tags: {HOMEBREW: 4, UNDECLARED: 1, ZEROED: 0}}";
        var arena = Open(extra: "\nextended:\n  tags:\n    GeoscapeSoldier: {HOMEBREW: int, ZEROED: int}\n",
            edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor", $"  - type: ALIEN\n    civilianRecoveryType: RECRUIT\n    spawnedPersonName: Rescued Person\n    {Template}\n    armor"));
        Assert.Null(BattleDebriefing.Refusal(arena.Campaign, arena.Battle));
        var recovery = Start(arena);
        recovery.Debriefing.RecoverCivilian(arena.Alien, recovery.Base, recovery.Craft);
        var soldier = Assert.Single(recovery.Transfers).Soldier!.Personal!;
        Assert.Equal((5, 3, 4, 2, 5, "7,9"),
            (soldier.DailyDogfightExperience.Others["tu"], soldier.DailyDogfightExperience.Firing, soldier.Diary.Counter("monthsService"), soldier.UfosShotDownTotal, soldier.UfosDamageTotal, string.Join(',', soldier.Diary.MissionIds)));
        var layout = Assert.Single(soldier.EquipmentLayout);
        Assert.Equal(("GUN", "STR_RIGHT_HAND", 1), (layout.ItemType, layout.Slot, layout.SlotX));
        Assert.Equal(2, Assert.Single(soldier.PersonalEquipmentLayout).SlotX);
        var tag = Assert.Single(soldier.ScriptValues);
        Assert.Equal(("HOMEBREW", 4), (tag.TagName, tag.Value));
        // The save writes the personal layout as it writes the layout.
        var text = OxceSaveAdapter.EmitNewCampaign(arena.Campaign.Capture());
        Assert.Contains("personalEquipmentLayout:", text, StringComparison.Ordinal);
        // The interception cache keeps its other stats; a tag of value zero is no value and is not saved.
        Assert.Matches(new System.Text.RegularExpressions.Regex(@"dailyDogfightExperienceCache:\n(\s+\w+: -?\d+\n)*?\s+tu: 5\n"), text);
        Assert.DoesNotContain("ZEROED", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tags: 5, diary: 5, dailyDogfightExperienceCache: 5, equipmentLayout: 5, personalEquipmentLayout: {itemType: GUN}")]
    [InlineData("equipmentLayout: [5, {itemType: GUN, slot: STR_RIGHT_HAND}], diary: {commendations: [{noun: x}, 5], killList: [5], missionIdList: 3, monthsService: 1}")]
    public void ANestedNodeOfATemplateThatIsNotTheShapeSoldierLoadReadsIsIgnoredAsTheReferenceIgnoresIt(string template)
    {
        // A node of the wrong shape reads nothing (ScriptValuesBase::loadBase, children() of a scalar, read(UnitStats) of a scalar), a layout
        // entry that fails to load is logged and skipped, and a commendation without a name has no rule: nothing throws in the middle of the debriefing.
        var arena = Open(extra: "\nextended:\n  tags:\n    GeoscapeSoldier: {HOMEBREW: int}\n",
            edit: rules => Replaced(rules, "  - type: ALIEN\n    armor", $"  - type: ALIEN\n    civilianRecoveryType: RECRUIT\n    spawnedSoldier: {{{template}}}\n    armor"));
        Assert.Null(BattleDebriefing.Refusal(arena.Campaign, arena.Battle));
        var recovery = Start(arena);
        recovery.Debriefing.RecoverCivilian(arena.Alien, recovery.Base, recovery.Craft);
        var soldier = Assert.Single(recovery.Transfers).Soldier!.Personal!;
        Assert.Empty(soldier.ScriptValues);
        Assert.Empty(soldier.Commendations);
        Assert.Equal(SoldierDogfightExperience.None, soldier.DailyDogfightExperience);
        if (template.StartsWith("tags", StringComparison.Ordinal))
            Assert.Equal((SoldierDiaryState.Empty, 0), (soldier.Diary, soldier.EquipmentLayout.Count));
        else
            Assert.Equal((1, 1, 1, 0), (soldier.EquipmentLayout.Count, soldier.Diary.Kills.Count, soldier.Diary.Counter("monthsService"), soldier.Diary.MissionIds.Count));
    }

    [Fact]
    public void ASoldierRecoveredFromATemplateWithADeathRecordIsADeadOneOnTheBaseListAndTheSaveWritesTheRecord()
    {
        var arena = Open(edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor",
            "  - type: ALIEN\n    civilianRecoveryType: RECRUIT\n    spawnedSoldier: {death: {time: {year: 2005, day: 3}, cause: {rank: STR_SQUADDIE, status: 2}}}\n    armor"));
        Assert.Null(BattleDebriefing.Refusal(arena.Campaign, arena.Battle));
        var recovery = Start(arena);
        recovery.Debriefing.RecoverCivilian(arena.Alien, recovery.Base, recovery.Craft);
        var death = Assert.Single(recovery.Transfers).Soldier!.Personal!.Death!;
        Assert.Equal((2005, 3, 0, "STR_SQUADDIE", 2), (death.Year, death.Day, death.Month, death.Cause!.Rank, death.Cause.Status));
        var text = OxceSaveAdapter.EmitNewCampaign(arena.Campaign.Capture());
        Assert.Contains("year: 2005", text, StringComparison.Ordinal);
        Assert.Contains("cause:", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ASoldierRecoveryTakesItsNationalityFromTheCraftsPlaceNotTheBases()
    {
        // The craft stands at 8 degrees east, inside COUNTRY (whose name pool is the soldier's only one); the base is moved to 40 degrees east, inside COUNTRY_B alone.
        var arena = Open(extra: "\nhireByCountryOdds: 100\ncountries:\n  - type: COUNTRY_B\n    areas: [[35, 60, -20, 20]]\n",
            adjust: static snapshot => snapshot with { Bases = [snapshot.Bases[0] with { Longitude = 40 * Math.PI / 180, Latitude = 0 }, .. snapshot.Bases.Skip(1)] },
            edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor", "  - type: ALIEN\n    civilianRecoveryType: RECRUIT\n    spawnedPersonName: Rescued Person\n    armor"));
        var recovery = Start(arena);
        var start = arena.Campaign.Capture().RandomState;
        var names = arena.Campaign.BaseStates.SelectMany(static owner => owner.Soldiers).Select(static soldier => soldier.Personal?.Name ?? "").ToHashSet(StringComparer.Ordinal);
        recovery.Debriefing.RecoverCivilian(arena.Alien, recovery.Base, recovery.Craft);
        // The craft's country finds the name pool: one draw, then generation with nationality 0. The base's country has no pool and would draw one more.
        var replay = new SplitMix64RandomSource(start);
        replay.NextInclusive(0, 99);
        var definition = arena.Rules.Soldiers.GetRequiredValue("RECRUIT");
        var personal = SoldierGeneration.Generate(definition, arena.Rules.Armors.GetExternalId(definition.Armor), 0, names, replay, autoCombatDefault: true);
        SoldierGeneration.ApplyTemplate(personal, SoldierGeneration.EmptyTemplate, definition, arena.Rules, replay);
        Assert.Equal(replay.State, arena.Campaign.Capture().RandomState);
    }

    [Theory]
    [InlineData("spawnedSoldier: {transformationBonuses: {A: 2147483647}, randomTransformationBonuses: {A: 1}}", "exceeds the counter range")]
    public void ASoldierTemplateThePortCannotApplyRefusesTheDebriefingBeforeAnythingChanges(string template, string reason)
    {
        var arena = Open(edit: rules => Replaced(rules, "  - type: ALIEN\n    armor", $"  - type: ALIEN\n    civilianRecoveryType: RECRUIT\n    {template}\n    armor"));
        var refusal = BattleDebriefing.Refusal(arena.Campaign, arena.Battle);
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, refusal!.Code);
        Assert.Contains(reason, refusal.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BattleUnitStatus.Standing, true)]
    [InlineData(BattleUnitStatus.IgnoreMe, true)]
    [InlineData(BattleUnitStatus.Dead, false)]
    public void AUnitTheZombieTransformationWouldCreateIsCheckedLikeTheUnitsOfTheBattle(BattleUnitStatus status, bool refused)
    {
        // The unit of the battle that is up spawns TURNED, which is recovered as a soldier whose rule has inverted stat bounds; no TURNED unit is in the battle.
        var arena = Open(units: "  - type: TURNED\n    civilianRecoveryType: BAD_SOLDIER\n    armor: SMALL_VEHICLE_ARMOR\n",
            extra: "\nsoldiers:\n  - type: BAD_SOLDIER\n    armor: SUIT\n    minStats: {tu: 90}\n    maxStats: {tu: 10}\n",
            edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor", "  - type: ALIEN\n    spawnUnit: TURNED\n    armor"));
        arena.Alien.Status = status;
        var reason = BattleDebriefing.Refusal(arena.Campaign, arena.Battle);
        Assert.Equal(refused, reason is not null);
        if (refused) Assert.Equal(BattleDebriefing.DebriefingRefusalCode, reason!.Code);
    }

    [Fact]
    public void ACivilianThatIsALiveAlienLeavesTheBaseOverfullWhenItsPrisonIsFull()
    {
        var arena = Open("  - type: PRISONER\n    liveAlien: true\n    prisonType: 0\n", extra: SimplePrison, adjust: WithPrison(enforced: true),
            edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor", "  - type: ALIEN\n    civilianRecoveryType: PRISONER\n    armor"));
        var recovery = Start(arena);
        recovery.Base.Items[arena.Rules.Items.GetRequired("PRISONER")] = 2;
        recovery.Debriefing.RecoverCivilian(arena.Alien, recovery.Base, recovery.Craft);
        Assert.Equal(("0:2", 3), (recovery.States, recovery.Stored("PRISONER")));
    }

    // ---- reequipCraft ----

    [Fact]
    public void ACraftTakesItsItemsAndVehiclesFromTheStoresAndListsWhatIsMissing()
    {
        const string Rules = "  - type: TANK\n    fixedWeapon: true\n    battleType: 1\n    clipSize: 60\n    compatibleAmmo: [TANK_CLIP]\n  - type: TANK_CLIP\n    battleType: 2\n    clipSize: 20\n";
        var arena = Open(Rules, units: "  - type: TANK\n    armor: SMALL_VEHICLE_ARMOR\n", adjust: static snapshot => snapshot.WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with { Name = "Eagle One", Items = new Dictionary<string, int> { ["GUN"] = 2 }, Vehicles = [new CraftVehicleSnapshot("TANK", 0), new CraftVehicleSnapshot("TANK", 0)] },
        }));
        var recovery = Start(arena);
        foreach (var (item, quantity) in new[] { ("GUN", 1), ("TANK", 2), ("TANK_CLIP", 4) }) recovery.Base.Items[arena.Rules.Items.GetRequired(item)] = quantity;
        var index = recovery.Base.Crafts.IndexOf(recovery.Craft!);
        recovery.Debriefing.ReequipCraft(recovery.Base, index);
        // One gun is lacking, and the stores hold clips for one of the two tanks (three clips of 20 load 60 rounds each).
        // The craft is listed by its custom name (Craft::getName).
        Assert.Equal([new DebriefingMissingItem("GUN", 1, "SHIP", 1, "Eagle One"), new DebriefingMissingItem("TANK_CLIP", 2, "SHIP", 1, "Eagle One")], recovery.Debriefing.MissingItems);
        var craft = recovery.Arena.Campaign.Capture().Bases[0].Crafts.Single(candidate => candidate.RuleId == "SHIP").Logistics!;
        Assert.Equal((1, 1, "TANK", 60), (craft.Items["GUN"], craft.Vehicles.Count, craft.Vehicles[0].RuleId, craft.Vehicles[0].Ammo));
        Assert.Equal((0, 1, 1), (recovery.Stored("GUN"), recovery.Stored("TANK"), recovery.Stored("TANK_CLIP")));
    }

    [Fact]
    public void ACraftThatFindsAStockBelowZeroTakesNothingAndTheDebtIsGone()
    {
        // DebriefingState::reequipCraft removes the whole stock, whatever its sign, and ItemContainer::removeItem erases the entry.
        var recovery = Start(Open(adjust: static snapshot => snapshot.WithCraft("SHIP", craft => craft with
        { Logistics = craft.Logistics! with { Items = new Dictionary<string, int> { ["GUN"] = 2 } } })));
        recovery.Base.Items[recovery.Arena.Rules.Items.GetRequired("GUN")] = -5;
        recovery.Debriefing.ReequipCraft(recovery.Base, recovery.Base.Crafts.IndexOf(recovery.Craft!));
        Assert.Equal(("GUN", 7), (Assert.Single(recovery.Debriefing.MissingItems).Item, recovery.Debriefing.MissingItems[0].Quantity));
        Assert.False(recovery.Base.Items.ContainsKey(recovery.Arena.Rules.Items.GetRequired("GUN")));
        Assert.Empty(recovery.Arena.Campaign.Capture().Bases[0].Crafts.Single(static craft => craft.RuleId == "SHIP").Logistics!.Items);
    }

    [Theory]
    [InlineData("clipSize: 60", "", 1, 1, 60)]
    [InlineData("clipSize: 60\n    compatibleAmmo: [TANK_CLIP]\n    vehicleFixedAmmoSlot: 0", "clipSize: 0", 5, 1, 0)]
    [InlineData("clipSize: 60\n    compatibleAmmo: [TANK_CLIP]\n    vehicleFixedAmmoSlot: 0", "clipSize: -1", 5, 0, 0)]
    public void AVehicleWithNoAmmunitionOrNoClipsIsAddedAndOneWhoseAmmunitionHasANegativeClipSizeIsDropped(string tank, string clip, int clips, int vehicles, int ammo)
    {
        var rules = $"  - type: TANK\n    fixedWeapon: true\n    battleType: 1\n    {tank}\n  - type: TANK_CLIP\n    battleType: 2\n    {(clip.Length == 0 ? "clipSize: 20" : clip)}\n";
        var arena = Open(rules, units: "  - type: TANK\n    armor: SMALL_VEHICLE_ARMOR\n", adjust: static snapshot => snapshot.WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with { Vehicles = [new CraftVehicleSnapshot("TANK", 0)] },
        }));
        var recovery = Start(arena);
        recovery.Base.Items[arena.Rules.Items.GetRequired("TANK")] = 1;
        recovery.Base.Items[arena.Rules.Items.GetRequired("TANK_CLIP")] = clips;
        recovery.Debriefing.ReequipCraft(recovery.Base, recovery.Base.Crafts.IndexOf(recovery.Craft!));
        // A negative count of clips leaves no vehicle and lists nothing; zero clips are limited by nothing but the tanks (the reference divides by zero: ADR 0044).
        var craft = recovery.Arena.Campaign.Capture().Bases[0].Crafts.Single(candidate => candidate.RuleId == "SHIP").Logistics!;
        Assert.Equal((vehicles, ammo, 0, 1 - vehicles), (craft.Vehicles.Count, craft.Vehicles.Count == 0 ? 0 : craft.Vehicles[0].Ammo, recovery.Debriefing.MissingItems.Count, recovery.Stored("TANK")));
    }

    [Fact]
    public void AMissingTankListsTheTankAndASoldierRuleThePortCannotGenerateRefusesTheDebriefing()
    {
        // The stores lack a tank: it is dropped and listed.
        var arena = Open("  - type: TANK\n    fixedWeapon: true\n    battleType: 1\n    clipSize: -1\n    vehicleFixedAmmoSlot: -1\n", units: "  - type: TANK\n    armor: SMALL_VEHICLE_ARMOR\n", adjust: static snapshot => snapshot.WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with { Vehicles = [new CraftVehicleSnapshot("TANK", 0)] },
        }));
        var recovery = Start(arena);
        recovery.Debriefing.ReequipCraft(recovery.Base, recovery.Base.Crafts.IndexOf(recovery.Craft!));
        Assert.Equal([new DebriefingMissingItem("TANK", 1, "SHIP", 1)], recovery.Debriefing.MissingItems);
        Assert.Empty(recovery.Arena.Campaign.Capture().Bases[0].Crafts.Single(candidate => candidate.RuleId == "SHIP").Logistics!.Vehicles);

        // A unit that would be recovered as a soldier whose rule has inverted stat bounds: refused before anything changes.
        var bad = Open(extra: "\nsoldiers:\n  - type: BAD_SOLDIER\n    armor: SUIT\n    minStats: {tu: 90}\n    maxStats: {tu: 10}\n",
            edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor", "  - type: ALIEN\n    civilianRecoveryType: BAD_SOLDIER\n    armor"));
        var reason = BattleDebriefing.Refusal(bad.Campaign, bad.Battle);
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, reason!.Code);
    }
}
