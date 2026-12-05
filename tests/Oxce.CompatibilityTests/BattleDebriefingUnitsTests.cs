using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleStartTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S5a: <c>prepareDebriefing</c>'s units loop (<c>DebriefingState.cpp:1564-1782</c>) on the arena of the abort tests: X-COM's dead and missing, its survivors' experience turned into statistics
/// (<c>postMissionProcedures</c>, <c>improveStat</c>), the tanks that come back, the captured aliens and the civilians.
/// </summary>
public sealed class BattleDebriefingUnitsTests
{
    private const string Soldiers = "soldiers:\n  - type: RECRUIT\n    statCaps: {tu: 60, health: 40, strength: 40, stamina: 40, bravery: 100, reactions: 100, firing: 100, throwing: 100, melee: 100, psiSkill: 100, psiStrength: 100, mana: 100}\n";

    private const string LiveAlien = "  - type: ALIEN\n    liveAlien: true\n    prisonType: 0\n";

    private const string Prison = "\nfacilities:\n  - type: PRISON\n    mapName: LOGISTICS\n    aliens: 2\n";

    private static Func<CampaignSnapshot, CampaignSnapshot> WithSoldier(Func<SoldierPersonalState, SoldierPersonalState> change) => snapshot =>
        snapshot with
        {
            Bases =
            [
                snapshot.Bases[0] with
                {
                    Soldiers = [snapshot.Bases[0].Soldiers[0] with { Personal = change(snapshot.Bases[0].Soldiers[0].Personal!) }, .. snapshot.Bases[0].Soldiers.Skip(1)],
                },
                .. snapshot.Bases.Skip(1),
            ],
        };

    private static Func<CampaignSnapshot, CampaignSnapshot> Stats(IReadOnlyDictionary<string, short> stats, Func<SoldierPersonalState, SoldierPersonalState>? more = null) =>
        WithSoldier(personal => (more?.Invoke(personal) ?? personal) with { CurrentStats = stats });

    private static Arena Open(string extra = "", Func<CampaignSnapshot, CampaignSnapshot>? adjust = null, Func<string, string>? edit = null, string mission = "ABORT_PLAIN", string deployments = "") =>
        Areas(mission, extraDeployments: deployments, rules: text => (edit ?? (static rules => rules))(text + "\n" + Soldiers + extra), adjust: adjust);

    private static BattleDebriefing Run(Arena arena, bool abort = false) => Run(arena, abort, out _);

    /// <summary>The debriefing to the units loop and through it; <paramref name="start"/> is the campaign's stream between the two.</summary>
    private static BattleDebriefing Run(Arena arena, bool abort, out ulong start)
    {
        if (abort) arena.Battle.AbortMission();
        Assert.Null(BattleDebriefing.Refusal(arena.Campaign, arena.Battle));
        var debriefing = BattleDebriefing.PrepareToUnits(arena.Campaign, arena.Battle);
        start = arena.Campaign.Capture().RandomState;
        debriefing.ProcessUnits();
        return debriefing;
    }

    /// <summary>A gun in the right hand of the unit.</summary>
    private static BattleItem Arm(Arena arena, BattleUnit unit)
    {
        var gun = arena.Battle.AddItemOnTile(BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "GUN"), new BattlePosition(20, 20, 0));
        BattleState.MoveToOwner(gun, unit.Id);
        gun.Slot = "STR_RIGHT_HAND";
        return gun;
    }

    private static SoldierPersonalState Personal(Arena arena, BattleUnit soldier) => arena.Campaign.BattleSoldier(soldier.SoldierId!.Value)!.Personal;

    private static (int Quantity, int Score) Stat(BattleDebriefing debriefing, string name)
    {
        var stat = debriefing.Stats.First(candidate => candidate.Item == name);
        return (stat.Quantity, stat.Score);
    }

    private static int Stored(Arena arena, string item) => arena.Campaign.Capture().Bases[0].Items.GetValueOrDefault(item);

    private static Dictionary<string, short> Plain(short tu = 50, short health = 38, short strength = 30, short stamina = 40) => new()
    {
        ["tu"] = tu,
        ["stamina"] = stamina,
        ["health"] = health,
        ["bravery"] = 40,
        ["reactions"] = 50,
        ["firing"] = 50,
        ["throwing"] = 50,
        ["strength"] = strength,
        ["psiStrength"] = 0,
        ["psiSkill"] = 0,
        ["melee"] = 50,
        ["mana"] = 0,
    };

    private static Func<string, string> WithAlienValue(int value) =>
        rules => Replaced(rules, "  - type: ALIEN\n    armor", $"  - type: ALIEN\n    value: {value}\n    armor");

    // ---- the survivors ----

    [Fact]
    public void ASurvivorsExperienceBecomesStatisticsInTheReferencesOrderAfterTheWoundDraw()
    {
        var arena = Open(adjust: Stats(Plain()));
        var soldier = arena.Soldier;
        soldier.Health = 80;
        soldier.Experience = soldier.Experience with { Bravery = 3, Reactions = 4, Firing = 11, Throwing = 5, Melee = 1 };
        var debriefing = Run(arena, false, out var start);

        // The wound recovery is drawn first (a real between half and one and a half of the health lost), then bravery, reactions, firing, melee, throwing, and the rookie's growth.
        var replay = new SplitMix64RandomSource(start);
        var recovery = (int)(10 + replay.NextUnit() * (30 - 10));
        var bravery = 3 > replay.NextInclusive(0, 10) ? 50 : 40;
        var reactions = 50 + replay.NextInclusive(1, 3);
        var firing = 50 + replay.NextInclusive(2, 6);
        var melee = 50 + replay.NextInclusive(0, 1);
        var throwing = 50 + replay.NextInclusive(1, 3);
        // Throwing is no experience in the vanilla award system, but the statistic still grows; the rookie gains the basic statistics up to their caps (60, 40, 40, 40).
        var tu = 50 + replay.NextInclusive(0, 10 / 10 + 2);
        var health = 38 + replay.NextInclusive(0, 2 / 10 + 2);
        var strength = 30 + replay.NextInclusive(0, 10 / 10 + 2);
        var personal = Personal(arena, soldier);
        Assert.Equal((bravery, reactions, firing, melee, throwing, tu, health, strength, 40),
            ((int)personal.CurrentStats["bravery"], personal.CurrentStats["reactions"], personal.CurrentStats["firing"], personal.CurrentStats["melee"],
                personal.CurrentStats["throwing"], personal.CurrentStats["tu"], personal.CurrentStats["health"], personal.CurrentStats["strength"], personal.CurrentStats["stamina"]));
        Assert.Equal((1, 1, (float)recovery, 0, 0), (personal.Rank, personal.Missions, personal.Recovery, personal.HealthMissing, personal.ManaMissing));
        Assert.Equal(replay.State, arena.Campaign.Capture().RandomState);
        // The report lists the growth.
        var growth = Assert.Single(debriefing.SoldierStats);
        Assert.Equal((personal.Name, reactions - 50, firing - 50), (growth.Name, growth.Growth["reactions"], growth.Growth["firing"]));
        Assert.Equal(1, debriefing.PlayersInExitArea2);
        Assert.Empty(debriefing.Promoted);
    }

    [Fact]
    public void InstantWoundRecoveryDrawsTheWoundsAndDropsThemAndNoGrowthFollowsAStatisticAtItsCap()
    {
        var capped = Plain(tu: 60, health: 40, strength: 40, stamina: 40);
        capped["firing"] = 100;
        var arena = Open(adjust: Stats(capped), edit: static rules => Replaced(rules, "  - type: SUIT\n", "  - type: SUIT\n    instantWoundRecovery: true\n"));
        arena.Soldier.Health = 70;
        arena.Soldier.Experience = arena.Soldier.Experience with { Firing = 20 };
        Run(arena, false, out var start);
        // One draw only: the wound recovery, which the armor then cancels; the firing is at its cap and the other statistics have no room.
        var replay = new SplitMix64RandomSource(start);
        replay.NextUnit();
        var personal = Personal(arena, arena.Soldier);
        Assert.Equal((0f, (short)100, 1), (personal.Recovery, personal.CurrentStats["firing"], personal.Rank));
        Assert.Equal(replay.State, arena.Campaign.Capture().RandomState);
    }

    [Fact]
    public void AWoundedSoldierLeavesTrainingToReturnWhenHealedAndAReplenishingModKeepsNoMissingHealth()
    {
        // With the mod's health not replenished the loss stays missing; a soldier who is then wounded leaves his training.
        var arena = Open("\nhealth:\n  replenishAfterMission: false\n", adjust: Stats(Plain(), static personal => personal with { Training = true }));
        arena.Soldier.Health = 60;
        Run(arena);
        var personal = Personal(arena, arena.Soldier);
        Assert.Equal((40, true, false), (personal.HealthMissing, personal.ReturnToTrainingWhenHealed, personal.Training));

        // By default the health is replenished: nothing missing, and a soldier in training who has no wounds stays in it (no recovery for a loss of nothing).
        var healthy = Open(adjust: Stats(Plain(), static personal => personal with { Training = true }));
        Run(healthy);
        var fit = Personal(healthy, healthy.Soldier);
        Assert.Equal((0, 0f, true, false), (fit.HealthMissing, fit.Recovery, fit.Training, fit.ReturnToTrainingWhenHealed));
    }

    [Fact]
    public void OnlyARookieIsPromotedByTheMissionAndOnlyAboveSquaddieIsRecorded()
    {
        var arena = Open(adjust: Stats(Plain(), static personal => personal with { Rank = 0 }));
        arena.Soldier.Experience = arena.Soldier.Experience with { Firing = 1 };
        var debriefing = Run(arena);
        // Rookie to squaddie is no news for the promotions window; a squaddie is not promoted by the mission.
        Assert.Equal((1, 0), (Personal(arena, arena.Soldier).Rank, debriefing.Promoted.Count));
        var squaddie = Open(adjust: Stats(Plain(), static personal => personal with { Rank = 1 }));
        squaddie.Soldier.Experience = squaddie.Soldier.Experience with { Firing = 1 };
        Run(squaddie);
        Assert.Equal(1, Personal(squaddie, squaddie.Soldier).Rank);
    }

    private static Dictionary<string, short> Capped(short mana = 0)
    {
        var stats = Plain(tu: 60, health: 40, strength: 40, stamina: 40);
        stats["mana"] = mana;
        return stats;
    }

    [Fact]
    public void ASurvivorsInventoryGoesBackToTheStores()
    {
        // The soldier's own gear comes back in any case; one more grenade in his belt is one more in the stores.
        var plain = Open(adjust: Stats(Plain()));
        Run(plain);
        var arena = Open(adjust: Stats(Plain()));
        var grenade = arena.Battle.AddItemOnTile(BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "GRENADE"), new BattlePosition(20, 20, 0));
        BattleState.MoveToOwner(grenade, arena.Soldier.Id);
        grenade.Slot = "STR_BELT";
        Run(arena);
        Assert.Equal(Stored(plain, "GRENADE") + 1, Stored(arena, "GRENADE"));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 20)]
    public void ManaTrainsOnlyUnderTheModsSwitchesAndAMissingManaStaysWhenItIsNotReplenished(bool unreplenished, int missing)
    {
        // Primary training only: the mana experience adds to the statistic as any other (4 gives 1 to 3), and the missing mana follows the replenish switch.
        var primary = Open("\nmana:\n  trainingPrimary: true\n  replenishAfterMission: " + (unreplenished ? "false" : "true") + "\n", adjust: Stats(Capped(20)));
        primary.Soldier.Stats = primary.Soldier.Stats with { Mana = 30 };
        primary.Soldier.Mana = 10;
        primary.Soldier.Experience = primary.Soldier.Experience with { Mana = 4 };
        Run(primary, false, out var start);
        var replay = new SplitMix64RandomSource(start);
        replay.NextUnit();
        var grown = 20 + replay.NextInclusive(1, 3);
        var personal = Personal(primary, primary.Soldier);
        Assert.Equal((grown, missing), ((int)personal.CurrentStats["mana"], (int)personal.ManaMissing));
        Assert.Equal(replay.State, primary.Campaign.Capture().RandomState);

        // Secondary training only: the experience adds nothing, the statistic grows with the others (room 80, a draw up to 80 / 10 + 2).
        var secondary = Open("\nmana:\n  trainingSecondary: true\n", adjust: Stats(Capped(20)));
        secondary.Soldier.Experience = secondary.Soldier.Experience with { Mana = 4 };
        Run(secondary, false, out start);
        replay = new SplitMix64RandomSource(start);
        replay.NextUnit();
        var raised = 20 + replay.NextInclusive(0, 80 / 10 + 2);
        Assert.Equal(raised, Personal(secondary, secondary.Soldier).CurrentStats["mana"]);
        Assert.Equal(replay.State, secondary.Campaign.Capture().RandomState);

        // Neither switch: the mana experience alone promotes and grows the other statistics, not the mana.
        var neither = Open(adjust: Stats(Capped(20), static personal => personal with { Rank = 0 }));
        neither.Soldier.Experience = neither.Soldier.Experience with { Mana = 4 };
        Run(neither);
        Assert.Equal((20, 1), (Personal(neither, neither.Soldier).CurrentStats["mana"], Personal(neither, neither.Soldier).Rank));
    }

    [Fact]
    public void PsiExperienceGrowsAfterThrowingAndOnlyTheExtendedSystemCountsThrowingAlone()
    {
        // Psi skill then psi strength are drawn after the throwing (11 gives 2 to 6, 6 gives 1 to 4).
        var psi = Open(adjust: Stats(Capped()));
        psi.Soldier.Experience = psi.Soldier.Experience with { PsiSkill = 11, PsiStrength = 6 };
        Run(psi, false, out var start);
        var replay = new SplitMix64RandomSource(start);
        replay.NextUnit();
        var (skill, strength) = (replay.NextInclusive(2, 6), replay.NextInclusive(1, 4));
        var personal = Personal(psi, psi.Soldier);
        Assert.Equal((skill, strength), ((int)personal.CurrentStats["psiSkill"], (int)personal.CurrentStats["psiStrength"]));

        // Throwing alone gains the statistic, but promotes and grows the basic statistics only in the extended experience award system.
        foreach (var extended in new[] { false, true })
        {
            var arena = Open(extended ? "\nconstants:\n  extendedExperienceAwardSystem: true\n" : "", adjust: Stats(Plain(), static personal => personal with { Rank = 0 }));
            arena.Soldier.Experience = arena.Soldier.Experience with { Throwing = 1 };
            Run(arena, false, out start);
            replay = new SplitMix64RandomSource(start);
            replay.NextUnit();
            var throwing = 50 + replay.NextInclusive(0, 1);
            if (extended)
            {
                replay.NextInclusive(0, 10 / 10 + 2);
                replay.NextInclusive(0, 2 / 10 + 2);
                replay.NextInclusive(0, 10 / 10 + 2);
            }
            Assert.Equal((extended ? 1 : 0, throwing), (Personal(arena, arena.Soldier).Rank, (int)Personal(arena, arena.Soldier).CurrentStats["throwing"]));
            Assert.Equal(replay.State, arena.Campaign.Capture().RandomState);
        }
    }

    [Theory]
    [InlineData("    allowPromotion: false\n    statCaps:", false)]
    [InlineData("    rankStrings: [STR_ROOKIE]\n    statCaps:", false)]
    [InlineData("    rankStrings: [STR_ROOKIE, STR_SQUADDIE]\n    statCaps:", true)]
    public void ARookieIsPromotedOnlyWhenTheRuleAllowsItAndHasARankToGive(string replacement, bool promoted)
    {
        var arena = Open(adjust: Stats(Plain(), static personal => personal with { Rank = 0 }), edit: rules => Replaced(rules, "    statCaps:", replacement));
        arena.Soldier.Experience = arena.Soldier.Experience with { Firing = 1 };
        Run(arena);
        Assert.Equal(promoted ? 1 : 0, Personal(arena, arena.Soldier).Rank);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 3)]
    [InlineData(4, 6)]
    [InlineData(5, 10)]
    public void ASoldiersValueAddsHisMissionsAndRankBonusBeforeTheMissionIsCounted(int rank, int bonus)
    {
        var arena = Open(adjust: Stats(Plain(), personal => personal with { Rank = rank, Missions = 2 }));
        arena.Soldier.Status = BattleUnitStatus.Dead;
        var debriefing = Run(arena);
        // The rule's 20, his two missions and the rank's bonus (sergeant 1, captain 3, colonel 6, commander 10); the mission that is counted now comes after the score.
        Assert.Equal((1, -(22 + bonus)), Stat(debriefing, "STR_XCOM_OPERATIVES_KILLED"));
    }

    [Fact]
    public void ASurvivorInTheEntranceOfAnAbortedBaseDefenseIsLeftBehindAndAnIgnoredOneComesBackFromAnywhereInAPlainMission()
    {
        // An aborted battle is never a success: in a base defense the entrance does not bring a soldier back.
        var defense = Open(mission: "STR_BASE_DEFENSE");
        var lost = Run(defense, abort: true);
        Assert.Equal((1, 0), (lost.MissingInAction.Count, lost.PlayersInExitArea2));
        var plain = Run(Open(), abort: true);
        Assert.Equal((0, 1), (plain.MissingInAction.Count, plain.PlayersInExitArea2));

        // A unit that is ignored (removed from the battle) comes back from anywhere in a plain mission, but not when it is a base defense that failed.
        var ignored = Open();
        ignored.Stand(ignored.Soldier, 20, 20, 2);
        ignored.Soldier.Status = BattleUnitStatus.IgnoreMe;
        Assert.Equal((0, 1), (Run(ignored, abort: true).MissingInAction.Count, Personal(ignored, ignored.Soldier).Missions));
        var ignoredDefense = Open(mission: "STR_BASE_DEFENSE");
        ignoredDefense.Stand(ignoredDefense.Soldier, 20, 20, 2);
        ignoredDefense.Soldier.Status = BattleUnitStatus.IgnoreMe;
        Assert.Single(Run(ignoredDefense, abort: true).MissingInAction);
    }

    [Fact]
    public void TheUnitsLoopRunsOnce()
    {
        var arena = Open();
        var debriefing = Run(arena);
        Assert.Throws<InvalidOperationException>(debriefing.ProcessUnits);
    }

    // ---- the dead and the missing ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADeadSoldierIsScoredCountedAndBuriedInHisDefaultArmorWithHisBackupArmorReturnedToTheStores(bool diedInBattle)
    {
        var arena = Open(adjust: Stats(Plain(), static personal => personal with { ReplacedArmor = "SUIT", TransformedArmor = "SUIT", Kills = 2, EquipmentLayout = [new SoldierLayoutItem("GUN", "STR_RIGHT_HAND", 0, 0, [], 0, false)] }), edit: WithAlienValue(7));
        var soldier = arena.Soldier;
        var supply = Stored(arena, "SUPPLY");
        soldier.Kills = 3;
        soldier.Status = BattleUnitStatus.Dead;
        arena.Alien.Status = BattleUnitStatus.Dead;
        arena.Alien.KilledBy = (int)BattleFaction.Player;
        if (diedInBattle) Assert.True(arena.Campaign.KillSoldierInBattle(soldier.SoldierId!.Value, new BattleUnitKillSnapshot()));
        var debriefing = Run(arena);

        // The soldier is worth the rule's value (20); the alien killed by X-COM its unit rule's.
        Assert.Equal(((1, -20), (1, 7)), (Stat(debriefing, "STR_XCOM_OPERATIVES_KILLED"), Stat(debriefing, "STR_ALIENS_KILLED")));
        Assert.Equal(supply + 1, Stored(arena, "SUPPLY"));
        Assert.Equal([soldier.Id], debriefing.KilledInAction);
        var snapshot = arena.Campaign.Capture();
        Assert.DoesNotContain(snapshot.Bases[0].Soldiers, candidate => candidate.Id == soldier.SoldierId);
        var buried = Assert.Single(snapshot.DeadSoldiers, candidate => candidate.Soldier.Id == soldier.SoldierId).Soldier;
        var dead = buried.Personal!;
        Assert.Equal((1, 5, "", ""), (dead.Missions, dead.Kills, dead.ReplacedArmor, dead.TransformedArmor));
        // Soldier::die clears his equipment layout, as the save writes him.
        Assert.Empty(dead.EquipmentLayout);
        // Buried in the default armor of his rule, whichever armor the battle had him in.
        Assert.Equal(arena.Rules.Armors.GetExternalId(arena.Rules.Soldiers.GetRequiredValue(buried.RuleId).Armor), dead.Armor);
    }

    [Fact]
    public void ASoldierLeftBehindByAnAbortIsMissingAndBuriedAndOneInTheExitComesBack()
    {
        var arena = Open();
        arena.Stand(arena.Soldier, 20, 20, 2);
        var debriefing = Run(arena, abort: true);
        Assert.Equal((1, -20), Stat(debriefing, "STR_XCOM_OPERATIVES_MISSING_IN_ACTION"));
        // The missing is the only survivor the tally had; the loop takes him off.
        Assert.Equal((0, 0), (debriefing.PlayersSurvived, debriefing.PlayersInExitArea2));
        Assert.Equal([arena.Soldier.Id], debriefing.MissingInAction);
        var dead = Assert.Single(arena.Campaign.Capture().DeadSoldiers).Soldier.Personal!;
        Assert.Equal(1, dead.Missions);

        // A soldier in the exit of the aborted battle comes back.
        var back = Open();
        back.Stand(back.Soldier, 13, 12, 2);
        var returned = Run(back, abort: true);
        Assert.Equal((0, 1, 1), (returned.MissingInAction.Count, returned.PlayersInExitArea2, Personal(back, back.Soldier).Missions));
        Assert.Empty(back.Campaign.Capture().DeadSoldiers);
    }

    // ---- the tanks ----

    [Theory]
    [InlineData(60, 20, 2)]
    // A weapon with no clip size gives back its rounds as they are; ammunition with no clip size makes no clips (ADR 0044).
    [InlineData(0, 20, 40)]
    [InlineData(60, 0, 0)]
    public void ATankThatComesBackReturnsToTheStoresWithTheClipsOfItsFixedWeaponAndOneThatIsDestroyedIsScored(int weaponClip, int ammoClip, int returned)
    {
        var items = $"  - type: TANK\n    fixedWeapon: true\n    battleType: 1\n    clipSize: {weaponClip}\n    compatibleAmmo: [TANK_CLIP]\n    vehicleFixedAmmoSlot: 0\n  - type: TANK_CLIP\n    battleType: 2\n    clipSize: {ammoClip}\n";
        BattleUnit Tank(Arena arena)
        {
            var unit = Xcom(arena, 50, 14, 14, unitType: "TANK");
            var weapon = arena.Battle.AddItemOnTile(BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "TANK"), new BattlePosition(14, 14, 0));
            var clip = arena.Battle.AddItemOnTile(BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "TANK_CLIP"), new BattlePosition(14, 14, 0));
            clip.AmmoQuantity = 40;
            clip.IsAmmo = true;
            weapon.IsWeaponWithAmmo = true;
            weapon.AmmoSlots[0] = clip.Id;
            BattleState.MoveToOwner(weapon, unit.Id);
            weapon.Slot = "STR_RIGHT_HAND";
            return unit;
        }

        string Rules(string rules) => Replaced(Replaced(rules, "  - type: AMP\n", "  - type: AMP\n" + items), "units:\n", "units:\n  - type: TANK\n    armor: SMALL_VEHICLE_ARMOR\n    value: 12\n");
        var arena = Open(edit: Rules);
        Tank(arena);
        var debriefing = Run(arena);
        // The tank is a unit that is no soldier: back to the stores, and its fixed weapon holds two clips' worth of rounds (40 of a clip of 20, the weapon taking 60).
        Assert.Equal((1, returned, 0), (Stored(arena, "TANK"), Stored(arena, "TANK_CLIP"), arena.Campaign.Capture().World.VehiclesLost));
        Assert.Empty(debriefing.KilledInAction);

        var lost = Open(edit: Rules);
        Tank(lost).Status = BattleUnitStatus.Dead;
        var destroyed = Run(lost);
        Assert.Equal(((1, -12), 1, 0), (Stat(destroyed, "STR_TANKS_DESTROYED"), lost.Campaign.Capture().World.VehiclesLost, Stored(lost, "TANK")));
    }

    // ---- the aliens ----

    private static Arena AlienArena(string mission = "ABORT_PLAIN", bool defense = false) => Open(Prison + "\nresearch:\n  - name: ALIEN\n    cost: 1\n",
        adjust: snapshot =>
        {
            snapshot = snapshot with
            {
                Bases = [snapshot.Bases[0] with { Facilities = [.. snapshot.Bases[0].Facilities, new FacilitySnapshot("PRISON", 5, 5, 0, 0, false, false, false)], InBattlescape = defense }, .. snapshot.Bases.Skip(1)],
            };
            // A base defense has the base in the battle and no craft.
            return defense ? snapshot.WithCraft("SHIP", craft => craft with { Logistics = craft.Logistics! with { InBattlescape = false } }) : snapshot;
        },
        edit: static rules => WithAlienValue(7)(Replaced(rules, "  - type: AMP\n", "  - type: AMP\n" + LiveAlien)), mission: mission);

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void AHostileUnitXcomControlsOrThatSurrendersIsDroppedAndRecoveredAsALiveAlien(bool controlled, bool forced)
    {
        var arena = AlienArena();
        // The alien carries a gun: whatever it holds goes to the ground when it is recovered.
        Arm(arena, arena.Alien);
        if (controlled) arena.Alien.Faction = BattleFaction.Player;
        else if (forced) arena.Battle.ChronoTrigger = BattleState.ForceWinSurrender;
        else arena.Alien.IsSurrendering = true;
        var debriefing = Run(arena);
        Assert.Equal(1, Stored(arena, "ALIEN"));
        // Unresearched, a live alien scores twice its value; one that surrendered is counted on its own row.
        Assert.Equal((1, 14), Stat(debriefing, controlled ? "STR_LIVE_ALIENS_RECOVERED" : "STR_LIVE_ALIENS_SURRENDERED"));
        Assert.Empty(arena.Battle.InventoryOf(arena.Alien));
    }

    [Fact]
    public void AnAbortRecoversNoAlienThatSurrendersAndOneXcomControlsOnlyInTheEntrance()
    {
        var surrendered = AlienArena();
        surrendered.Alien.IsSurrendering = true;
        Run(surrendered, abort: true);
        Assert.Equal(0, Stored(surrendered, "ALIEN"));

        // A controlled unit in the field of an aborted battle stays; in the entrance it comes back with the soldiers.
        var field = AlienArena();
        field.Alien.Faction = BattleFaction.Player;
        field.Stand(field.Alien, 20, 20, 2);
        Run(field, abort: true);
        Assert.Equal(0, Stored(field, "ALIEN"));
        var entrance = AlienArena();
        entrance.Alien.Faction = BattleFaction.Player;
        entrance.Stand(entrance.Alien, 14, 14, 2);
        Run(entrance, abort: true);
        Assert.Equal(1, Stored(entrance, "ALIEN"));
    }

    [Fact]
    public void AnAlienWhoseCorpseIsNotRecoverableIsDroppedButNotKeptAndNoOneIsCapturedWithoutASurvivor()
    {
        static string NoCorpse(string rules) => WithAlienValue(7)(Replaced(Replaced(rules, "  - type: AMP\n", "  - type: AMP\n" + LiveAlien + "  - type: CORPSE_X\n    battleType: 11\n    recover: false\n"),
            "corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [3]", "corpseBattle: [CORPSE_X]\n    corpseGeo: CORPSE\n    loftempsSet: [3]"));
        var arena = Open(Prison + "\nresearch:\n  - name: ALIEN\n    cost: 1\n", edit: NoCorpse);
        var gun = Arm(arena, arena.Alien);
        arena.Alien.IsSurrendering = true;
        Run(arena);
        Assert.Equal(0, Stored(arena, "ALIEN"));
        Assert.Null(gun.OwnerUnitId);

        // A surrendered alien is not taken when X-COM has no survivor.
        var alone = AlienArena();
        alone.Alien.IsSurrendering = true;
        alone.Soldier.Status = BattleUnitStatus.Dead;
        Run(alone);
        Assert.Equal(0, Stored(alone, "ALIEN"));

        // A removed (ignored) controlled unit is taken, but a standing one that is out of the fight is not.
        var removed = AlienArena();
        removed.Alien.Faction = BattleFaction.Player;
        removed.Alien.Status = BattleUnitStatus.IgnoreMe;
        Run(removed);
        Assert.Equal(1, Stored(removed, "ALIEN"));
    }

    [Fact]
    public void ALostBaseDefenseCapturesNoAlienAsItsBaseIsDestroyed()
    {
        // The same controlled unit in the entrance comes back in a plain abort, but not when the aborted battle was a base defense (_destroyBase).
        foreach (var (mission, captured) in new[] { ("ABORT_PLAIN", 1), ("STR_BASE_DEFENSE", 0) })
        {
            var arena = AlienArena(mission, defense: mission == "STR_BASE_DEFENSE");
            arena.Alien.Faction = BattleFaction.Player;
            arena.Stand(arena.Alien, 14, 14, 2);
            var debriefing = Run(arena, abort: true);
            Assert.Equal((mission == "STR_BASE_DEFENSE", captured), (debriefing.DestroyBase, Stored(arena, "ALIEN")));
        }
        // A surrendered alien is not taken either, with a survivor and no abort of the units' own.
        var surrendered = AlienArena("STR_BASE_DEFENSE", defense: true);
        surrendered.Alien.IsSurrendering = true;
        Assert.False(Run(surrendered).DestroyBase);
        Assert.Equal(1, Stored(surrendered, "ALIEN"));
    }

    [Fact]
    public void ACapturedUnitCarriedOffTheMapDropsItsThingsWhereItsCarrierStands()
    {
        var arena = AlienArena();
        var carrier = Neutral(arena, 60, 21, 21);
        var body = arena.Battle.AddItemOnTile(BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "GRENADE"), new BattlePosition(21, 21, 0));
        body.CorpseUnitId = arena.Alien.Id;
        BattleState.MoveToOwner(body, carrier.Id);
        var gun = Arm(arena, arena.Alien);
        arena.Alien.Faction = BattleFaction.Player;
        arena.Alien.Status = BattleUnitStatus.IgnoreMe;
        arena.Alien.SavedPosition = arena.Alien.Position ?? arena.Alien.SavedPosition;
        arena.Alien.Position = null;
        Run(arena);
        Assert.Equal((1, new BattlePosition(21, 21, 0)), (Stored(arena, "ALIEN"), gun.Tile));
    }

    // ---- the civilians ----

    private static BattleUnit Neutral(Arena arena, int id, int x, int y, Action<BattleUnit>? set = null)
    {
        var unit = Xcom(arena, id, x, y);
        unit.OriginalFaction = BattleFaction.Neutral;
        unit.Faction = BattleFaction.Neutral;
        set?.Invoke(unit);
        return unit;
    }

    [Fact]
    public void CiviliansAreSavedAndRecoveredWhenXcomWinsAndKilledByTheAliensWhenAnAbortFailsOrNoOneSurvives()
    {
        static string Edit(string rules) => Replaced(rules, "  - type: ALIEN\n    armor", "  - type: ALIEN\n    civilianRecoveryType: STR_SCIENTIST\n    value: 6\n    armor");

        // Won: saved with their value, a scientist recovered for each, but not the resummoned fake civilian's score.
        var won = Open(edit: Edit);
        Neutral(won, 60, 21, 21);
        Neutral(won, 61, 21, 22, static unit => unit.ResummonedFakeCivilian = true);
        var saved = Run(won);
        Assert.Equal((1, 6), Stat(saved, "STR_CIVILIANS_SAVED"));
        Assert.Equal(2, won.Campaign.Capture().Bases[0].Transfers.Count(static transfer => transfer.Kind == CampaignTransferKind.Scientist));

        // Aborted and failed: every civilian dies.
        var failed = Open(edit: Edit);
        Neutral(failed, 60, 21, 21);
        var killed = Run(failed, abort: true);
        Assert.Equal(((1, -6), 0), (Stat(killed, "STR_CIVILIANS_KILLED_BY_ALIENS"), Stat(killed, "STR_CIVILIANS_SAVED").Quantity));
        Assert.DoesNotContain(failed.Campaign.Capture().Bases[0].Transfers, static transfer => transfer.Kind == CampaignTransferKind.Scientist);

        // A deployment that ignores living civilians scores none of them.
        var ignored = Open(edit: Edit, mission: "IGNORE_CIVILIANS",
            deployments: "  - type: IGNORE_CIVILIANS\n    width: 30\n    length: 30\n    height: 2\n    terrains: [TEST_TERRAIN]\n    script: BASIC\n    race: RACE_TEST\n    ignoreLivingCivilians: true\n    data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}]\n");
        Neutral(ignored, 60, 21, 21);
        var skipped = Run(ignored);
        Assert.Equal((0, 0), (Stat(skipped, "STR_CIVILIANS_SAVED").Quantity, Stat(skipped, "STR_CIVILIANS_KILLED_BY_ALIENS").Quantity));
    }

    [Fact]
    public void AllCiviliansDieWhenNoXcomUnitSurvivesEvenWithoutAnAbort()
    {
        var arena = Open(edit: static rules => Replaced(rules, "  - type: ALIEN\n    armor", "  - type: ALIEN\n    civilianRecoveryType: STR_SCIENTIST\n    value: 6\n    armor"));
        Neutral(arena, 60, 21, 21);
        arena.Soldier.Status = BattleUnitStatus.Dead;
        var debriefing = Run(arena);
        Assert.Equal((1, -6), Stat(debriefing, "STR_CIVILIANS_KILLED_BY_ALIENS"));
        Assert.DoesNotContain(arena.Campaign.Capture().Bases[0].Transfers, static transfer => transfer.Kind == CampaignTransferKind.Scientist);
    }

    [Fact]
    public void ADeadCivilianCostsByWhoKilledItAndACosmeticOneCostsNothing()
    {
        static string Edit(string rules) => Replaced(Replaced(rules, "  - type: ALIEN\n    armor", "  - type: ALIEN\n    value: 6\n    armor"), "units:\n",
            "units:\n  - type: PUPPET\n    cosmetic: true\n    armor: SMALL_VEHICLE_ARMOR\n");
        var arena = Open(edit: Edit);
        void Dead(int id, int x, BattleFaction killer)
        {
            var unit = Neutral(arena, id, x, 21);
            (unit.Status, unit.KilledBy) = (BattleUnitStatus.Dead, (int)killer);
        }
        Dead(60, 21, BattleFaction.Player);
        Dead(61, 22, BattleFaction.Hostile);
        // A cosmetic unit of the neutral side costs nothing.
        var puppet = Xcom(arena, 62, 23, 21, unitType: "PUPPET");
        (puppet.OriginalFaction, puppet.Faction, puppet.Status, puppet.KilledBy) = (BattleFaction.Neutral, BattleFaction.Neutral, BattleUnitStatus.Dead, (int)BattleFaction.Player);
        var debriefing = Run(arena);
        // Killed by X-COM, the penalty is the value and twice its third; by anyone else, the value.
        Assert.Equal(((1, -10), (1, -6)), (Stat(debriefing, "STR_CIVILIANS_KILLED_BY_XCOM_OPERATIVES"), Stat(debriefing, "STR_CIVILIANS_KILLED_BY_ALIENS")));
    }

    // ---- the script that is not ported ----

    [Fact]
    public void AReturnFromMissionScriptIsRefusedAtTheBriefingTheEndOfTurnTheAbortAndTheDebriefing()
    {
        var scripted = SightRules(0).Replace("\narmors:\n", "\narmors:\n  - type: SUIT\n    scripts:\n      returnFromMissionUnit: |\n        return;\n", StringComparison.Ordinal);
        var (campaign, _) = Requested(scripted, "UFO_SUITED");
        Started(campaign);
        const string Code = "battle.return-from-mission-script-unsupported";
        var battle = Battle(campaign);
        // The briefing is refused before it changes anything.
        campaign.Execute(new BeginBriefing("T", "C"));
        var briefing = campaign.Execute(new ConfirmBriefing()).Events;
        Assert.Equal(Code, Assert.IsType<CampaignActionBlocked>(Assert.Single(briefing)).Code);
        Assert.Equal(Code, battle.TurnEndRefusal(campaign.Content, BattleRestoreCampaign.From(campaign))!.Code);
        Assert.Equal(Code, BattleDebriefing.Refusal(campaign, battle)!.Code);
        // An abort in a battle that is under way (as a restored save may hold one) is refused too.
        battle.Phase = BattlePhase.InProgress;
        battle.Turn = 1;
        var soldier = battle.Units.First(static unit => unit.SoldierId is not null);
        Assert.Equal(Code, Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new AbortMission(soldier.Id)).Events)).Code);
        Assert.Null(battle.PendingOutcome);

        // The aliens' crash is decided before the other refusals, but ends in the same debriefing: it is refused at the briefing too, with no outcome recorded.
        var (crashing, _) = Requested(scripted, "UFO_SUITED");
        Started(crashing);
        crashing.Execute(new BeginBriefing("T", "C"));
        var crashed = Battle(crashing);
        foreach (var unit in crashed.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) unit.Status = BattleUnitStatus.Dead;
        Assert.Equal(Code, Assert.IsType<CampaignActionBlocked>(Assert.Single(crashing.Execute(new ConfirmBriefing()).Events)).Code);
        Assert.Null(crashed.PendingOutcome);
        Assert.Equal(BattlePhase.Briefing, crashed.Phase);

        // The other refusals of the debriefing are asked at the crash too: a wounded soldier with a craft and a layout leaving it under oxceAlternateCraftEquipmentManagement.
        var equipment = BattleFinishTests.WithOptions(static options => options with { AlternateCraftEquipmentManagement = true }, WithSoldier(static personal => personal with
        {
            Recovery = 5,
            EquipmentLayout = [new SoldierLayoutItem("GUN", "STR_RIGHT_HAND", 0, 0, [], 0, false)],
        }));
        var (hurt, _) = Requested(SightRules(0), "UFO_SUITED", adjust: equipment);
        Started(hurt);
        hurt.Execute(new BeginBriefing("T", "C"));
        var wounded = Battle(hurt);
        foreach (var unit in wounded.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) unit.Status = BattleUnitStatus.Dead;
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, Assert.IsType<CampaignActionBlocked>(Assert.Single(hurt.Execute(new ConfirmBriefing()).Events)).Code);
        Assert.Null(wounded.PendingOutcome);
        Assert.Equal(BattlePhase.Briefing, wounded.Phase);

        // The same mod with the event in the rules instead of the armor.
        var events = SightRules(0) + "\nextended:\n  scripts:\n    returnFromMissionUnit:\n      - new: global-return\n        offset: 1\n        code: |\n          return;\n";
        var (eventful, _) = Requested(events, "UFO_SUITED");
        Started(eventful);
        Assert.Equal(Code, BattleDebriefing.Refusal(eventful, Battle(eventful))!.Code);
    }
}
