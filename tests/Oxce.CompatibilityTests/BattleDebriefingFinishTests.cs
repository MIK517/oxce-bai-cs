using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleOutcomeTestSupport;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S5b: <c>prepareDebriefing</c> after the units loop (<c>DebriefingState.cpp:1783-2283</c>) on the arena of the abort tests: the lost craft, the VIPs, the sweep over the
/// tiles, the dividers, the clips and medikits, the craft's re-equipment, a defended base's retaliation and loss, the deployment's research, bounty, counters and event, and the UFO on a mission site.
/// </summary>
public sealed class BattleDebriefingFinishTests
{
    private const string Amp = "  - type: AMP\n    battleType: 9\n";

    private static string Deployment(string type, string extra, int size = 20) => DeploymentText(type, extra, size);

    private static Arena Open(string items = "", string deployments = "", string mission = "ABORT_PLAIN", Func<CampaignSnapshot, CampaignSnapshot>? adjust = null, Func<string, string>? edit = null,
        string more = "") =>
        Areas(mission, extraDeployments: deployments, adjust: adjust,
            rules: rules => (edit ?? (static text => text))(items.Length == 0 ? rules + "\n" + Soldiers + more : Replaced(rules + "\n" + Soldiers + more, Amp, Amp + items)));

    private static BattleDebriefing Finish(Arena arena, bool abort = false) => Finish(arena, abort, out _);

    /// <summary>The whole debriefing; <paramref name="start"/> is the campaign's stream between the units loop and the rest.</summary>
    private static BattleDebriefing Finish(Arena arena, bool abort, out ulong start)
    {
        var captured = 0UL;
        var debriefing = RunDebriefing(arena, DebriefStage.AfterUnits, abort, stream => captured = stream);
        start = captured;
        return debriefing;
    }

    private static BattleItem Floor(Arena arena, string type, int x = 20, int y = 20, Action<BattleItem>? set = null) => PutItem(arena, type, x, y, 0, set);

    private static string CraftScore(string rules) => Replaced(rules, "  - type: SHIP\n", "  - type: SHIP\n    score: 50\n");

    private static Func<CampaignSnapshot, CampaignSnapshot> WithHunter(WorldPosition? original) => snapshot =>
        snapshot with { World = snapshot.World with { Ufos = [.. snapshot.World.Ufos, Hunter(snapshot.World.Ufos[0], original)] } };

    // ---- the lost craft ----

    [Fact]
    public void TheCraftIsLostWhenNobodyCameBackFromAnAbortedMissionAndItsHunterGoesBackToItsWaypointAndNobodyIsAssignedToIt()
    {
        var arena = Open(edit: CraftScore, adjust: WithHunter(new WorldPosition(1.0, 0.5)));
        // The soldier stays in the field; a second soldier stayed at the base on the craft's crew.
        arena.Stand(arena.Soldier, 20, 20, 2);
        var debriefing = Finish(arena, abort: true);
        var after = arena.Campaign.Capture();
        Assert.Equal((true, false, 0, "STR_CRAFT_IS_LOST"), (debriefing.LostCraft, debriefing.Success, debriefing.PlayersSurvived, debriefing.Title));
        // The loot page hides its sell and transfer buttons for a craft that is gone (hideSellTransferButtons).
        Assert.False(debriefing.SellShown);
        Assert.Equal((1, -50), Stat(debriefing, "STR_XCOM_CRAFT_LOST"));
        Assert.DoesNotContain(after.Bases[0].Crafts, static craft => craft.RuleId == "SHIP");
        Assert.Equal(1, after.World.CraftLostMission);
        Assert.NotEqual(WorldTargetKind.Craft, after.World.Ufos.Single(static ufo => ufo.UniqueId == 12).Destination!.Kind);
        Assert.False(debriefing.Mission.Success);
    }

    [Fact]
    public void ALostCraftUnassignsItsSoldiers()
    {
        // (A soldier of another base cannot be assigned to this base's craft: the save refuses it, so the reference's pass over every base has one base to look at.)
        var arena = Open();
        var owner = arena.Campaign.Capture().Bases[0];
        Assert.Equal(("SHIP", 1), (owner.Soldiers[0].Personal!.CraftType, owner.Soldiers[0].Personal!.CraftId));
        arena.Campaign.Handlers.Operation<ICampaignDebriefingWorld>().LoseCraft(owner.Id, "SHIP", 1);
        var after = arena.Campaign.Capture().Bases[0];
        Assert.Equal(("", 0), (after.Soldiers[0].Personal!.CraftType, after.Soldiers[0].Personal!.CraftId));
        Assert.DoesNotContain(after.Crafts, static craft => craft.RuleId == "SHIP");
    }

    [Fact]
    public void ACraftThatMayStayStaysWhateverTheOutcomeAndTheSurvivorsAreStillLost()
    {
        foreach (var keep in new[] { Open(edit: static rules => Replaced(CraftScore(rules), "    score: 50\n", "    score: 50\n    keepCraftAfterFailedMission: true\n")),
            Open(deployments: Deployment("KEEP", "    keepCraftAfterFailedMission: true\n"), mission: "KEEP", edit: CraftScore) })
        {
            keep.Stand(keep.Soldier, 20, 20, 2);
            var debriefing = Finish(keep, abort: true);
            Assert.Equal((false, false, 0, "STR_UFO_IS_NOT_RECOVERED"), (debriefing.LostCraft, debriefing.Success, debriefing.PlayersSurvived, debriefing.Title));
            Assert.Equal((0, 0), Stat(debriefing, "STR_XCOM_CRAFT_LOST"));
            Assert.Contains(keep.Campaign.Capture().Bases[0].Crafts, static craft => craft.RuleId == "SHIP");
            Assert.Equal(0, keep.Campaign.Capture().World.CraftLostMission);
        }
    }

    [Fact]
    public void ACraftWhoseHunterHasNoOriginalWaypointRefusesBeforeAnyChangeWhenItMayBeLostButNotForAWonMission()
    {
        // A won mission keeps its craft: the reference never stops its hunters, so the debriefing runs.
        var won = Open(adjust: WithHunter(null));
        Assert.Null(BattleDebriefing.Refusal(won.Campaign, won.Battle));
        var arena = Open(adjust: WithHunter(null));
        arena.Battle.AbortMission();
        var before = arena.Campaign.Capture();
        var reason = BattleDebriefing.Refusal(arena.Campaign, arena.Battle);
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, reason!.Code);
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
    }

    [Fact]
    public void ACraftThatWasNotOutGoesHomeFromItsBattleWithTheStatusItHas()
    {
        // Only a save holds one with a destination; Craft::think flies it there, and the battle asks no status (Phase 8 branch 6 S15).
        var arena = BattleDebriefingTests.Landed(adjust: static snapshot => snapshot.WithCraft("SHIP", static craft => craft with { Logistics = craft.Logistics! with { Status = "STR_REFUELLING", Takeoff = 0 } }));
        Win(arena);
        Assert.IsType<MissionDebriefed>(arena.Campaign.Execute(new FinishBattle()).Events[0]);
        var state = arena.Campaign.Capture().Bases[0].Crafts.Single(static craft => craft.RuleId == "SHIP").Logistics!;
        Assert.Equal(("STR_REFUELLING", 60, WorldTargetKind.Base, true), (state.Status, state.Takeoff, state.Destination!.Kind, state.MissionComplete));
        StrategicWorldTestSupport.AdvanceUnblocked(arena.Campaign, 70);
    }

    // ---- the VIPs ----

    [Theory]
    [InlineData(50, true, "STR_UFO_IS_RECOVERED", 2, 1)]
    [InlineData(80, false, "STR_TERROR_CONTINUES", 2, 1)]
    public void TheVipsWaitingOutsideAreSavedByAWinAndTooFewSavedFailsTheMissionWithTheRowsAndTitle(int percentage, bool enough, string title, int saved, int lost)
    {
        var arena = Open();
        arena.Battle.VipSurvivalPercentage = percentage;
        (arena.Battle.VipsSaved, arena.Battle.VipsSavedScore, arena.Battle.VipsLost, arena.Battle.VipsLostScore, arena.Battle.VipsWaitingOutside, arena.Battle.VipsWaitingOutsideScore) = (1, 10, 1, -5, 1, 3);
        var debriefing = Finish(arena);
        Assert.Equal((enough, enough, title), (debriefing.SavedEnoughVips, debriefing.Success, debriefing.Title));
        Assert.Equal(((lost, -5), (saved, 13)), (Stat(debriefing, "STR_VIPS_LOST"), Stat(debriefing, "STR_VIPS_SAVED")));
    }

    [Theory]
    [InlineData(true, 1, -3, 2, 10)]
    [InlineData(false, 3, -13, 0, 0)]
    public void AnAbortedSquadThatRetreatedKeepsItsSavedVipsAndLosesTheOnesWaitingOutsideAndNobodyBackLosesThemAll(bool retreated, int lost, int lostScore, int saved, int savedScore)
    {
        var arena = Open();
        arena.Battle.VipSurvivalPercentage = 1;
        (arena.Battle.VipsSaved, arena.Battle.VipsSavedScore, arena.Battle.VipsWaitingOutside, arena.Battle.VipsWaitingOutsideScore) = (2, 10, 1, 3);
        if (!retreated) arena.Stand(arena.Soldier, 20, 20, 2);
        var debriefing = Finish(arena, abort: true);
        Assert.Equal(((lost, lostScore), (saved, savedScore)), (Stat(debriefing, "STR_VIPS_LOST"), Stat(debriefing, "STR_VIPS_SAVED")));
    }

    // ---- the sweep ----

    [Fact]
    public void AWonMissionRecoversTheSpecialTilesAndTheFloorItemsAndAnAbortedOneOnlyTheCraftsFloor()
    {
        const string Items = "  - type: LOOT_A\n    recoveryPoints: 9\n    specialType: 5\n";
        foreach (var abort in new[] { false, true })
        {
            var arena = Open(Items);
            // A special tile of the map, a gun in the field and a gun on the craft's floor (the soldier's entrance tile).
            arena.Put(12, 10, 0, BattleTilePart.ObjectPart, Wall);
            arena.Map.MapData(arena.Map.TileIndex(new BattlePosition(12, 10, 0)), BattleTilePart.ObjectPart)!.SpecialType = 5;
            Floor(arena, "GUN");
            Floor(arena, "GUN", 14, 14);
            var guns = Stored(arena, "GUN");
            var debriefing = Finish(arena, abort);
            Assert.Equal(abort ? (0, 0, 2) : (1, 9, 3), (Stored(arena, "LOOT_A"), Stat(debriefing, "LOOT_A").Score, Stored(arena, "GUN") - guns));
        }
    }

    [Fact]
    public void TheObjectivesTileTypeIsNotRecoveredUnlessTheDeploymentAllowsIt()
    {
        const string Items = "  - type: LOOT_A\n    recoveryPoints: 9\n    specialType: 5\n";
        foreach (var allow in new[] { false, true })
        {
            var arena = Open(Items, Deployment("OBJECTIVE", $"    objectiveType: 5\n    objectivesRequired: 1\n{(allow ? "    allowObjectiveRecovery: true\n" : "")}"), "OBJECTIVE");
            arena.Put(12, 10, 0, BattleTilePart.ObjectPart, Wall);
            arena.Map.MapData(arena.Map.TileIndex(new BattlePosition(12, 10, 0)), BattleTilePart.ObjectPart)!.SpecialType = 5;
            Finish(arena);
            Assert.Equal(allow ? 1 : 0, Stored(arena, "LOOT_A"));
        }
    }

    [Fact]
    public void TheGuaranteedItemsComeBackWithAnySurvivorAndTheConditionalOnesOnlyFromAnUnabortedMission()
    {
        foreach (var abort in new[] { false, true })
        {
            var arena = Open();
            arena.Battle.SendToLimbo([Floor(arena, "GUN")]);
            // The conditional list is filled as a stage change fills it: a recoverable item on the field of a stage that ends with an alien left.
            var conditional = Floor(arena, "GUN");
            arena.Battle.NextStageItems(1, static _ => true);
            Assert.Contains(arena.Battle.ConditionalRecoveredItems, item => item.Id == conditional.Id);
            var guns = Stored(arena, "GUN");
            Finish(arena, abort);
            Assert.Equal(abort ? 2 : 3, Stored(arena, "GUN") - guns);
        }
    }

    // ---- the dividers ----

    [Theory]
    [InlineData("", 10)]
    [InlineData("    recoveryDividers: {STR_OTHER: 4, STR_UFO: 3}\n", 3)]
    [InlineData("    recoveryDividers: {STR_OTHER: 4}\n", 4)]
    [InlineData("    recoveryDividers: {STR_OTHER: -3}\n", -3)]
    [InlineData("    recoveryDividers: {STR_OTHER: 4, ABORT_PLAIN: 2}\n", 2)]
    public void TheAlienAlloysAreDividedBy10AtAUfoAndAnItemsOwnDividersOverrideItByDeploymentThenTargetThenOther(string dividers, int divisor)
    {
        var arena = Open($"  - type: ALLOY\n    recoveryPoints: 5\n    specialType: 10\n{dividers}");
        // Every tile of the map with the wall's object makes an alloy, at five points each.
        for (var x = 0; x < 12; x++) arena.Put(x, 1, 0, BattleTilePart.ObjectPart, Wall);
        arena.Map.MapData(arena.Map.TileIndex(new BattlePosition(0, 1, 0)), BattleTilePart.ObjectPart)!.SpecialType = 10;
        var tiles = Enumerable.Range(0, arena.Map.TileCount).Count(tile => arena.Map.MapData(tile, BattleTilePart.ObjectPart)?.SpecialType == 10);
        Assert.True(tiles >= 12);
        var debriefing = Finish(arena);
        (int Quantity, int Score) Scaled(int value) => divisor > 1 ? (value / divisor, 0) : (value * -divisor, 0);
        var expected = (Scaled(tiles).Quantity, Scaled(5 * tiles).Quantity);
        Assert.Equal((expected.Item1, expected.Item2, expected.Item1), (Stat(debriefing, "ALLOY").Quantity, Stat(debriefing, "ALLOY").Score, Stored(arena, "ALLOY")));
    }

    [Fact]
    public void TheAlienAlloysAtAnAlienBaseAreDividedBy150()
    {
        var arena = BattleDebriefingTests.AtAlienBase("DEBRIEF_ROWS", static rules => Replaced(rules, Amp, Amp + "  - type: ALLOY\n    recoveryPoints: 5\n    specialType: 10\n"));
        for (var x = 0; x < 30; x++)
            for (var y = 0; y < 10; y++) arena.Put(x, y, 0, BattleTilePart.ObjectPart, Wall);
        arena.Map.MapData(arena.Map.TileIndex(new BattlePosition(0, 0, 0)), BattleTilePart.ObjectPart)!.SpecialType = 10;
        var tiles = Enumerable.Range(0, arena.Map.TileCount).Count(tile => arena.Map.MapData(tile, BattleTilePart.ObjectPart)?.SpecialType == 10);
        Assert.True(tiles >= 300);
        var debriefing = Finish(arena);
        Assert.Equal((tiles / 150, 5 * tiles / 150, tiles / 150), (Stat(debriefing, "ALLOY").Quantity, Stat(debriefing, "ALLOY").Score, Stored(arena, "ALLOY")));
    }

    // ---- the clips and the medikits ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheRecoveredRoundsMakeWholeClipsAndStatisticalBulletConservationMayRoundUpWithOneDraw(bool conservation)
    {
        var arena = Open("  - type: CLIP_B\n    battleType: 2\n    clipSize: 10\n", more: conservation ? "\nstatisticalBulletConservation: true\n" : "");
        foreach (var rounds in new[] { 4, 4, 4 }) Floor(arena, "CLIP_B", set: item => item.AmmoQuantity = rounds);
        var debriefing = Finish(arena, false, out var start);
        // The rounds of every clip type are converted in the mod's list order (the soldier's own clip too), one draw each with the conservation.
        var replay = new SplitMix64RandomSource(start);
        var stored = ReplayRounds(arena, debriefing, replay, conservation);
        Assert.Equal((stored["CLIP_B"], replay.State), (Stored(arena, "CLIP_B"), arena.Campaign.Capture().RandomState));
        Assert.Equal(12, debriefing.Rounds[arena.Rules.Items.GetRequired("CLIP_B")]);
        // 12 rounds make one clip, or two when the conservation rounds the partial clip up.
        Assert.InRange(Stored(arena, "CLIP_B"), 1, conservation ? 2 : 1);
    }

    /// <summary>The conversion of the rounds, replayed: one draw per clip type in the mod's list order with the conservation.</summary>
    private static Dictionary<string, int> ReplayRounds(Arena arena, BattleDebriefing debriefing, SplitMix64RandomSource replay, bool conservation)
    {
        var stored = new Dictionary<string, int>();
        foreach (var pair in debriefing.Rounds.OrderBy(pair => arena.Rules.Items[pair.Key].Value.ListOrder).ThenBy(pair => arena.Rules.Items.GetExternalId(pair.Key), StringComparer.Ordinal))
        {
            var size = arena.Rules.Items[pair.Key].Value.ClipSize;
            stored[arena.Rules.Items.GetExternalId(pair.Key)] = conservation ? (pair.Value + replay.NextInclusive(0, size - 1)) / size : pair.Value / size;
        }
        return stored;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheMedikitsMadeOfTheRecoveredQuantitiesAreTheLeastOfTheThree(bool conservation)
    {
        var arena = Open("  - type: MEDIKIT\n    battleType: 6\n    isConsumable: true\n    heal: 4\n    painKiller: 3\n    stimulant: 2\n", more: conservation ? "\nstatisticalBulletConservation: true\n" : "");
        // Painkiller 3+3 = 6 (2 medikits), stimulant 2+2 = 4 (2), healing 4+2 = 6 (1): one medikit without the statistical draws.
        Floor(arena, "MEDIKIT", set: item => (item.PainKillerQuantity, item.StimulantQuantity, item.HealQuantity) = (3, 2, 4));
        Floor(arena, "MEDIKIT", set: item => (item.PainKillerQuantity, item.StimulantQuantity, item.HealQuantity) = (3, 2, 2));
        var debriefing = Finish(arena, false, out var start);
        if (!conservation)
        {
            Assert.Equal((1, start), (Stored(arena, "MEDIKIT"), arena.Campaign.Capture().RandomState));
            return;
        }
        var replay = new SplitMix64RandomSource(start);
        ReplayRounds(arena, debriefing, replay, true);
        var total = Math.Min(Math.Min((6 + replay.NextInclusive(0, 2)) / 3, (4 + replay.NextInclusive(0, 1)) / 2), (6 + replay.NextInclusive(0, 3)) / 4);
        Assert.Equal((total, replay.State), (Stored(arena, "MEDIKIT"), arena.Campaign.Capture().RandomState));
        // The three quantities make 2, 2 and 1 medikits; each draw may round one up, so one or two come out.
        Assert.InRange(total, 1, 2);
        Assert.Single(debriefing.RoundsHeal);
    }

    // ---- the craft, the armors and the deployment's outcome ----

    [Fact]
    public void TheCraftIsReequippedFromTheStoresAfterTheMissionAndTheArmorBackupsAreRestored()
    {
        var arena = Open("  - type: SPARE\n", adjust: static snapshot =>
        {
            var changed = snapshot.WithCraft("SHIP", craft => craft with { Logistics = craft.Logistics! with { Items = new Dictionary<string, int> { ["SPARE"] = 2 } } });
            var owner = changed.Bases[0];
            return changed with
            {
                Bases =
                [
                    owner with
                    {
                        Items = new Dictionary<string, int>(owner.Items) { ["SPARE"] = 5 },
                        Soldiers = [owner.Soldiers[0] with { Personal = owner.Soldiers[0].Personal! with { Armor = "SUIT", ReplacedArmor = "", TransformedArmor = "SUIT" } }, .. owner.Soldiers.Skip(1)],
                    },
                    .. changed.Bases.Skip(1),
                ],
            };
        });
        var debriefing = Finish(arena);
        Assert.Empty(debriefing.MissingItems);
        var after = arena.Campaign.Capture();
        var personal = after.Bases[0].Soldiers[0].Personal!;
        Assert.Equal(("SUIT", "", ""), (personal.Armor, personal.ReplacedArmor, personal.TransformedArmor));
        Assert.Equal((3, 2), (Stored(arena, "SPARE"), after.Bases[0].Crafts.Single(static craft => craft.RuleId == "SHIP").Logistics!.Items["SPARE"]));
    }

    [Fact]
    public void AnArmorAStartingConditionReplacedIsWornAgainInPlaceOfTheOneTheEnvironmentTransformed()
    {
        var arena = Open(adjust: WithSoldier(static personal => personal with { Armor = "SUIT", ReplacedArmor = "SUIT2", TransformedArmor = "SUIT" }), edit: static rules => Replaced(rules, "  - type: SUIT\n", "  - type: SUIT2\n    movementType: 1\n    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [0]\n  - type: SUIT\n"));
        Finish(arena);
        var personal = arena.Campaign.Capture().Bases[0].Soldiers[0].Personal!;
        Assert.Equal(("SUIT2", "", ""), (personal.Armor, personal.ReplacedArmor, personal.TransformedArmor));
    }

    // ---- the deployment's outcome ----

    private const string OutcomeRules = "\nresearch:\n  - name: RES_WIN\n    cost: 1\n  - name: RES_LOSE\n    cost: 1\nevents: [{name: E_WIN, timer: 60}, {name: E_LOSE, timer: 60}]\n";

    private const string BountyItem = "  - type: BOUNTY\n    recoveryPoints: 4\n    specialType: 6\n";

    private static string OutcomeDeployment => Deployment("OUTCOME",
        "    unlockedResearch: RES_WIN\n    unlockedResearchOnFailure: RES_LOSE\n    missionBountyItem: BOUNTY\n    missionBountyItemCount: 3\n    counterSuccess: C_S\n    counterFailure: C_F\n" +
        "    counterAll: C_ALL\n    decreaseCounterSuccess: D_S\n    decreaseCounterFailure: D_F\n    decreaseCounterAll: D_ALL\n    successEvents: {E_WIN: 1}\n    failureEvents: {E_LOSE: 1}\n");

    /// <summary>A battle whose won and lost outcomes each spawn an event, with <paramref name="rules"/> for their rules.</summary>
    internal static Arena OutcomeArena(string rules, string deployments = "", Func<CampaignSnapshot, CampaignSnapshot>? adjust = null, Func<string, string>? edit = null) =>
        Open(BountyItem, OutcomeDeployment + deployments, "OUTCOME", adjust: adjust, edit: edit, more: rules);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ABountyOfNoItemsOrFewerIsOneItemWithOneRow(int count)
    {
        // std::max(1, getMissionBountyItemCount()): the stores and the special type's row both take the one item.
        var arena = Open(BountyItem, Replaced(OutcomeDeployment, "missionBountyItemCount: 3", $"missionBountyItemCount: {count}"), "OUTCOME", more: OutcomeRules);
        var debriefing = Finish(arena, false, out _);
        Assert.Equal((1, (1, 4)), (Stored(arena, "BOUNTY"), Stat(debriefing, "BOUNTY")));
    }

    [Fact]
    public void AWonMissionUnlocksItsResearchGivesTheBountyAndCountsItsCountersAndChoosesItsEvent()
    {
        var arena = Open(BountyItem, OutcomeDeployment, "OUTCOME", more: OutcomeRules);
        var debriefing = Finish(arena, false, out var start);
        var after = arena.Campaign.Capture();
        Assert.Equal((true, true, false), (arena.Campaign.ArcResearch.IsResearched("RES_WIN"), debriefing.Success, arena.Campaign.ArcResearch.IsResearched("RES_LOSE")));
        // The bounty item is stored (three) and scored as its special tile type's recovery row at its points.
        Assert.Equal((3, (3, 12)), (Stored(arena, "BOUNTY"), Stat(debriefing, "BOUNTY")));
        Assert.Equal((2, 2, 1, 1), (after.NextIds["C_S"], after.NextIds["C_ALL"], after.NextIds["D_S"], after.NextIds["D_ALL"]));
        Assert.DoesNotContain("C_F", after.NextIds.Keys);
        // The only event is chosen with the one draw of the weighted choice.
        Assert.Equal(("E_WIN", true), (debriefing.EventToSpawn, debriefing.Mission.Success));
        var replay = new SplitMix64RandomSource(start);
        replay.NextInclusive(1, 1);
        Assert.Equal(replay.State, after.RandomState);
    }

    [Fact]
    public void AGrantWhoseProofTakesMoreThanAMillionStepsIsTaken()
    {
        // The bound of the proof is a literal, 1,000,000,000 steps (ADR 0058), and no budget: a million was one.
        var dependencies = string.Join(", ", Enumerable.Repeat("RES_WIN", 30));
        var arena = Open(BountyItem, OutcomeDeployment, "OUTCOME", more: Replaced(OutcomeRules, "events:", string.Concat(Enumerable.Range(0, 200)
            .Select(index => $"  - {{name: AUTO_{index}, cost: 0, dependencies: [{dependencies}]}}\n")) + "events:"));
        var proof = arena.Campaign.MissionResearch.CreateForecast();
        Assert.Null(proof.Advance("RES_WIN"));
        Assert.InRange(proof.Work, 1_000_001, 1_000_000_000);
        Assert.Null(BattleDebriefing.Refusal(arena.Campaign, arena.Battle));
        Finish(arena, false, out _);
        Assert.True(arena.Campaign.ArcResearch.IsResearched("AUTO_199"));
    }

    [Theory]
    [InlineData(40, false, true)] // no part of the grant, as most of a large mod's topics
    [InlineData(8, true, true)]
    [InlineData(9, true, false)] // 512 outcomes
    public void AGrantIsProvedForTheItemsThatItReachesAlone(int topics, bool reached, bool taken)
    {
        // Finding A-1: every topic of a cost of 0 with its item was split, whether the grant came near it or not.
        var ids = Enumerable.Range(0, topics).ToArray();
        var research = "  - {name: FAR, cost: 1}\n" + string.Concat(ids.Select(index => $"  - {{name: NEED_{index}, cost: 0, needItem: true, dependencies: [{(reached ? "RES_WIN" : "FAR")}]}}\n"));
        var items = string.Concat(ids.Select(static index => $"  - {{type: NEED_{index}}}\n"));
        var arena = Open(BountyItem + items, OutcomeDeployment, "OUTCOME", more: Replaced(OutcomeRules, "events:", research + "events:"));
        var refusal = BattleDebriefing.Refusal(arena.Campaign, arena.Battle);
        Assert.Equal(taken, refusal is null);
        if (!taken) return;
        Finish(arena, false, out _);
        Assert.True(arena.Campaign.ArcResearch.IsResearched("RES_WIN"));
    }

    [Fact]
    public void ALostMissionUnlocksItsFailureResearchAndCountsItsFailureCountersAndGivesNoBounty()
    {
        var arena = Open(BountyItem, OutcomeDeployment, "OUTCOME", more: OutcomeRules);
        arena.Stand(arena.Soldier, 20, 20, 2);
        var debriefing = Finish(arena, abort: true);
        var after = arena.Campaign.Capture();
        Assert.Equal((false, true, "E_LOSE"), (arena.Campaign.ArcResearch.IsResearched("RES_WIN"), arena.Campaign.ArcResearch.IsResearched("RES_LOSE"), debriefing.EventToSpawn));
        Assert.Equal((0, 2, 2, 1, 1), (Stored(arena, "BOUNTY"), after.NextIds["C_F"], after.NextIds["C_ALL"], after.NextIds["D_F"], after.NextIds["D_ALL"]));
        Assert.DoesNotContain("C_S", after.NextIds.Keys);
    }

    [Fact]
    public void ACounterAtItsLimitRefusesTheDebriefingBeforeAnyChange()
    {
        var arena = Open(BountyItem, OutcomeDeployment, "OUTCOME", more: OutcomeRules, adjust: static snapshot => snapshot with { NextIds = new Dictionary<string, int>(snapshot.NextIds) { ["C_F"] = int.MaxValue } });
        var reason = BattleDebriefing.Refusal(arena.Campaign, arena.Battle);
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, reason!.Code);
    }

    // ---- the UFO that waited on a mission site ----

    private static Arena AtMissionSite(string extra = "", UfoStatus status = UfoStatus.Landed, int? activity = null) => Open(deployments: Deployment("DEBRIEF_ROWS", "    markerName: STR_DEBRIEF_SITE\n" + extra, 30), mission: "DEBRIEF_ROWS", adjust: snapshot =>
    {
        var ufo = snapshot.World.Ufos[0] with { Status = status };
        var site = new MissionSiteSnapshot(5, "MISSION_SCOUT", "DEBRIEF_ROWS", "RACE_B", ufo.Longitude, ufo.Latitude, 3600) { Detected = true, InBattlescape = true, UfoUniqueId = ufo.UniqueId };
        var target = new WorldTargetReference(WorldTargetKind.MissionSite, "STR_DEBRIEF_SITE", 5, ufo.Longitude, ufo.Latitude);
        return snapshot.WithCraft("SHIP", craft => craft with { Logistics = craft.Logistics! with { Destination = target } }) with
        {
            World = snapshot.World with
            {
                Ufos = [ufo with { InBattlescape = false }],
                MissionSites = [site],
                DeploymentRequest = snapshot.World.DeploymentRequest! with { Target = target, MissionType = "DEBRIEF_ROWS", DeploymentId = "DEBRIEF_ROWS", Race = "RACE_B" },
            },
            Regions = [.. snapshot.Regions.Select(region => activity is { } held ? region with { ActivityAlien = [held] } : region)],
        };
    });

    [Theory]
    [InlineData(0, false)]
    [InlineData(int.MaxValue, true)]
    public void TheScoreOfTheWaitingUfosTakeoffHasToFitBeforeTheDebriefingChangesAnything(int activity, bool refused)
    {
        var arena = AtMissionSite(activity: activity);
        var before = arena.Campaign.Capture();
        var reason = BattleDebriefing.Refusal(arena.Campaign, arena.Battle);
        Assert.Equal(refused ? "The UFO waiting on the mission site cannot take off again." : null, reason?.Text);
        StrategicWorldTestSupport.AssertSameState(before, arena.Campaign.Capture());
    }

    [Theory]
    [InlineData(false, UfoStatus.Destroyed)]
    [InlineData(true, UfoStatus.Flying)]
    public void TheUfoThatWaitedOnTheSiteTakesOffAgainAfterAnAbortAndIsDestroyedByAWin(bool abort, UfoStatus expected)
    {
        var arena = AtMissionSite();
        Assert.Equal(UfoStatus.Landed, arena.Campaign.Capture().World.Ufos.Single().Status);
        Finish(arena, abort);
        Assert.Equal(expected, arena.Campaign.Capture().World.Ufos.Single().Status);
    }

    [Fact]
    public void ACrashedUfoThatWaitedOnTheSiteIsDestroyedWhateverTheOutcome()
    {
        var arena = AtMissionSite(status: UfoStatus.Crashed);
        Finish(arena, abort: true);
        var ufo = arena.Campaign.Capture().World.Ufos.SingleOrDefault();
        Assert.True(ufo is null || ufo.Status == UfoStatus.Destroyed);
    }

    // ---- the titles and the objective lines ----

    private const string ObjectiveLines = "    objectiveComplete: [STR_OBJ_OK, 500]\n    objectiveFailed: [STR_OBJ_BAD, -250]\n";

    private const string MissionTexts = "    missionCompleteText: STR_MISSION_WON\n    missionFailedText: STR_MISSION_LOST\n";

    [Theory]
    [InlineData("", "STR_ALIENS_DEFEATED", "STR_OBJ_OK", 1, 500)]
    [InlineData(MissionTexts, "STR_MISSION_WON", "STR_OBJ_OK", 1, 500)]
    public void AWonMissionAtASiteIsTheAliensDefeatedWithTheObjectiveCompleteLineOrTheMissionsOwnText(string texts, string title, string row, int quantity, int score)
    {
        var debriefing = Finish(AtMissionSite(ObjectiveLines + texts));
        Assert.Equal((true, title, (quantity, score), (0, 0)), (debriefing.Success, debriefing.Title, Stat(debriefing, row), Stat(debriefing, "STR_OBJ_BAD")));
    }

    [Theory]
    [InlineData("", "STR_TERROR_CONTINUES")]
    [InlineData(MissionTexts, "STR_MISSION_LOST")]
    public void AnAbortedMissionAtASiteContinuesTheTerrorWithTheObjectiveFailedLineOrTheMissionsOwnText(string texts, string title)
    {
        var debriefing = Finish(AtMissionSite(ObjectiveLines + texts), abort: true);
        Assert.Equal((false, title, (1, -250), (0, 0)), (debriefing.Success, debriefing.Title, Stat(debriefing, "STR_OBJ_BAD"), Stat(debriefing, "STR_OBJ_OK")));
    }

    [Theory]
    [InlineData("", "STR_TERROR_CONTINUES")]
    [InlineData(MissionTexts, "STR_MISSION_LOST")]
    public void ASurvivedMissionThatSavedTooFewVipsFailsWithTheObjectiveFailedLineAndTheFailureTitle(string texts, string title)
    {
        var arena = AtMissionSite(ObjectiveLines + texts);
        arena.Battle.VipSurvivalPercentage = 80;
        (arena.Battle.VipsSaved, arena.Battle.VipsLost) = (1, 1);
        var debriefing = Finish(arena);
        Assert.Equal((false, false, title, (1, -250), (0, 0)), (debriefing.SavedEnoughVips, debriefing.Success, debriefing.Title, Stat(debriefing, "STR_OBJ_BAD"), Stat(debriefing, "STR_OBJ_OK")));
    }

    [Theory]
    [InlineData(false, false, "STR_MISSION_WON")]
    [InlineData(true, false, "STR_MISSION_LOST")]
    [InlineData(false, true, "STR_MISSION_LOST")]
    public void TheMissionsOwnTextsTitleTheDebriefingWithNoObjectiveLines(bool abort, bool fewVips, string title)
    {
        var arena = AtMissionSite(MissionTexts);
        if (fewVips)
        {
            arena.Battle.VipSurvivalPercentage = 80;
            (arena.Battle.VipsSaved, arena.Battle.VipsLost) = (1, 1);
        }
        var debriefing = Finish(arena, abort);
        Assert.Equal(title, debriefing.Title);
        Assert.DoesNotContain(debriefing.Stats, static stat => stat.Item is "STR_OBJ_OK" or "STR_OBJ_BAD");
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(1, 0, 1)]
    [InlineData(2, 0, 1)]
    [InlineData(3, 0, 2)]
    [InlineData(3, 50, 1)]
    public void TheObjectiveLineCountsTheSoldiersOnTheAreasTheEscapeTypeAllowsOrOneWithoutAnEscapeTypeOrForAVipMission(int escape, int vips, int expected)
    {
        var arena = AtMissionSite(ObjectiveLines + $"    escapeType: {escape}\n");
        // The soldier stands in the entrance; a second unit stands in the exit.
        Xcom(arena, 50, 12, 12);
        if (vips > 0) (arena.Battle.VipSurvivalPercentage, arena.Battle.VipsSaved) = (vips, 1);
        var debriefing = Finish(arena);
        Assert.Equal((true, (expected, 500)), (debriefing.Success, Stat(debriefing, "STR_OBJ_OK")));
    }

    [Theory]
    [InlineData(false, "STR_ALIEN_BASE_DESTROYED")]
    [InlineData(true, "STR_ALIEN_BASE_STILL_INTACT")]
    public void AnAlienBaseIsDestroyedByAWinAndStillIntactAfterAnAbort(bool abort, string title)
    {
        var debriefing = Finish(BattleDebriefingTests.AtAlienBase("DEBRIEF_ROWS"), abort);
        Assert.Equal((!abort, title), (debriefing.Success, debriefing.Title));
    }

    // ---- the neutral VIPs ----

    [Theory]
    [InlineData(50, false, true, 0, 0, 1, 1)]
    [InlineData(80, false, false, 1, 1, 1, 1)]
    [InlineData(50, true, false, 2, 0, 2, 0)]
    public void TheNeutralVipsAreSavedWhenAliveInAWonMissionAndLostOtherwiseAndAFakeCivilianIsSkipped(int percentage, bool abort, bool enough, int rowLost, int rowSaved, int lost, int saved)
    {
        var arena = AtMissionSite();
        arena.Battle.VipSurvivalPercentage = percentage;
        foreach (var (id, y) in new[] { (60, 21), (61, 22), (62, 23) })
        {
            var vip = Xcom(arena, id, 21, y, vip: true);
            (vip.OriginalFaction, vip.Faction) = (BattleFaction.Neutral, BattleFaction.Neutral);
            if (id == 61) vip.Status = BattleUnitStatus.Dead;
            if (id == 62) vip.ResummonedFakeCivilian = true;
        }
        var debriefing = Finish(arena, abort);
        // The rows show only when a VIP was counted before the neutral ones or the mission failed for want of them (a mission that saved enough shows none).
        Assert.Equal((enough, (rowLost, 0), (rowSaved, 0), lost, saved), (debriefing.SavedEnoughVips, Stat(debriefing, "STR_VIPS_LOST"), Stat(debriefing, "STR_VIPS_SAVED"), arena.Battle.VipsLost, arena.Battle.VipsSaved));
    }

    [Fact]
    public void AMissionWithAVipPercentageAndNoVipFailsWithNoRows()
    {
        var arena = AtMissionSite();
        arena.Battle.VipSurvivalPercentage = 50;
        var debriefing = Finish(arena);
        Assert.Equal((false, false, (0, 0), (0, 0)), (debriefing.SavedEnoughVips, debriefing.Success, Stat(debriefing, "STR_VIPS_LOST"), Stat(debriefing, "STR_VIPS_SAVED")));
    }

    // ---- the deployment's rules that cannot be applied ----

    private static string ScoredResearch(string name) => OutcomeRules.Replace($"  - name: {name}\n    cost: 1\n", $"  - name: {name}\n    cost: 1\n    points: 1\n", StringComparison.Ordinal);

    [Theory]
    [InlineData("RES_WIN")]
    [InlineData("RES_LOSE")]
    public void ResearchThatCannotBeGrantedRefusesTheDebriefingForEitherOutcomeBeforeAnyChange(string research)
    {
        var arena = Open(BountyItem, OutcomeDeployment, "OUTCOME", more: ScoredResearch(research),
            adjust: static snapshot => snapshot with { ResearchScores = [int.MaxValue] });
        var before = arena.Campaign.Capture();
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, BattleDebriefing.Refusal(arena.Campaign, arena.Battle)!.Code);
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
    }

    [Fact]
    public void ResearchThatOnlyFailsOnceTheBountyIsInTheStoresRefusesBeforeAnyChange()
    {
        // The bounty makes a free research available whose points would overflow the score: the forecast must look at the stores after the debriefing, not before.
        var research = "\nresearch:\n  - {name: RES_WIN, cost: 1, points: 1}\n  - {name: RES_LOSE, cost: 1}\n  - {name: AUTO, cost: 0, points: 1, dependencies: [RES_WIN], needItem: true, neededItem: BOUNTY}\n" +
            "events: [{name: E_WIN, timer: 60}, {name: E_LOSE, timer: 60}]\n";
        var arena = Open(BountyItem, OutcomeDeployment, "OUTCOME", more: research, adjust: static snapshot => snapshot with { ResearchScores = [int.MaxValue - 1] });
        var before = arena.Campaign.Capture();
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, BattleDebriefing.Refusal(arena.Campaign, arena.Battle)!.Code);
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
    }

    [Fact]
    public void EventWeightsPastTheRollsRangeRefuseTheDebriefingBeforeAnyChange()
    {
        var arena = Open(BountyItem, Replaced(OutcomeDeployment, "successEvents: {E_WIN: 1}", "successEvents: {E_WIN: 2147483647, E_LOSE: 1}"), "OUTCOME", more: OutcomeRules);
        var before = arena.Campaign.Capture();
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, BattleDebriefing.Refusal(arena.Campaign, arena.Battle)!.Code);
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
    }

    [Fact]
    public void AnEventWhosePayloadOverflowsRefusesTheDebriefingWithASentenceOfThePortBeforeAnyChange()
    {
        var arena = Open(BountyItem, OutcomeDeployment, "OUTCOME", more: Replaced(OutcomeRules, "{name: E_WIN, timer: 60}", "{name: E_WIN, timer: 60, points: 1}"),
            adjust: static snapshot => snapshot with { ResearchScores = [int.MaxValue] });
        var before = arena.Campaign.Capture();
        Assert.Equal("The event E_WIN that the mission may spawn cannot be run: A number computed in the event's payload exceeds the supported range.",
            BattleDebriefing.Refusal(arena.Campaign, arena.Battle)!.Text);
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
    }

    // ---- a defended base ----

    private const string BaseCraftScores = "\ncrafts:\n  - type: SHIP\n    score: 50\n  - type: SHIELD_CRAFT\n    score: 50\n";

    /// <summary>A defended base (the <see cref="BattleDebriefingTests.DefendedBase"/> layout unless <paramref name="facilities"/> says otherwise) with the battle started on its first turn.</summary>
    internal static (CampaignState Campaign, BattleState Battle) Defended(bool multiUfo = false, Func<string, string>? edit = null, string extraRules = "", string extraItems = "",
        Func<BaseSnapshot, BaseSnapshot>? adjustBase = null, Func<CampaignSnapshot, CampaignSnapshot>? adjust = null, IReadOnlyList<FacilitySnapshot>? facilities = null)
    {
        var (campaign, _) = BaseDefenseMapTests.Requested(facilities ?? BattleDebriefingTests.DefendedBase, BaseDefenseDeploymentTests.Deployment.Replace("items:\n", "items:\n" + extraItems, StringComparison.Ordinal) +
            (multiUfo ? "\nalienMissions:\n  - type: MISSION_RETALIATION\n    multiUfoRetaliation: true\n" : "") + extraRules, files: BaseDefenseDeploymentTests.SpawnNodes,
            rules: rules => (edit ?? (static text => text))(Replaced(rules, "facilities:\n", "facilities:\n  - type: XB_LIFT\n    mapName: XB_00\n    lift: true\n")),
            adjustBase: adjustBase, adjust: adjust);
        BattleScenario.Started(campaign);
        Assert.IsType<BriefingOpened>(Assert.Single(campaign.Execute(new BeginBriefing("T", "C")).Events));
        Assert.IsType<BriefingConfirmed>(Assert.Single(campaign.Execute(new ConfirmBriefing()).Events));
        Assert.IsType<BattleFirstTurnStarted>(Assert.Single(campaign.Execute(new StartFirstTurn()).Events));
        return (campaign, BattleScenario.Battle(campaign));
    }

    private static BattleDebriefing FinishDefense(CampaignState campaign, BattleState battle) => RunDebriefing(campaign, battle, DebriefStage.AfterUnits);

    [Fact]
    public void ALostBaseDefenseLosesItsCraftsAndTheBaseAndDeletesTheRetaliationMissionAndItsUfos()
    {
        var (campaign, battle) = Defended(extraRules: BaseCraftScores);
        var types = Assert.Single(campaign.Capture().Bases).Crafts.Select(static craft => craft.RuleId).ToArray();
        (var crafts, var scored) = (types.Length, types.Count(static type => type is "SHIP" or "SHIELD_CRAFT"));
        Assert.True(scored > 0);
        foreach (var unit in battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Player)) unit.Status = BattleUnitStatus.Dead;
        var debriefing = FinishDefense(campaign, battle);
        var after = campaign.Capture();
        Assert.Equal((true, true, "STR_BASE_IS_LOST", false), (debriefing.DestroyBase, debriefing.BaseLost, debriefing.Title, debriefing.Success));
        Assert.True(crafts > 0);
        Assert.Equal((crafts, -50 * scored), Stat(debriefing, "STR_XCOM_CRAFT_LOST"));
        Assert.Empty(after.Bases);
        Assert.Empty(after.World.Missions);
        Assert.Empty(after.World.Ufos);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWonBaseDefenseKeepsTheBaseAndEndsItsRetaliationUnlessTheMissionMayBringMoreUfos(bool multiUfo)
    {
        var (campaign, battle) = Defended(multiUfo);
        var debriefing = FinishDefense(campaign, battle);
        var after = campaign.Capture();
        Assert.Equal((false, false, "STR_BASE_IS_SAVED"), (debriefing.DestroyBase, debriefing.BaseLost, debriefing.Title));
        Assert.Single(after.Bases);
        Assert.Equal(multiUfo ? [true] : [], after.World.Missions.Select(static mission => mission.MultiUfoRetaliationInProgress));
    }

    [Fact]
    public void AnAbortedBaseDefenseLosesTheBaseWithEverySoldierAliveAndScoresItsCrafts()
    {
        var (campaign, battle) = Defended(extraRules: BaseCraftScores);
        var types = Assert.Single(campaign.Capture().Bases).Crafts.Select(static craft => craft.RuleId).ToArray();
        (var crafts, var scored) = (types.Length, types.Count(static type => type is "SHIP" or "SHIELD_CRAFT"));
        Assert.True(scored > 0);
        battle.AbortMission();
        var debriefing = FinishDefense(campaign, battle);
        Assert.Equal((true, "STR_BASE_IS_LOST", false, 0), (debriefing.BaseLost, debriefing.Title, debriefing.Success, debriefing.PlayersSurvived));
        Assert.Equal((crafts, -50 * scored), Stat(debriefing, "STR_XCOM_CRAFT_LOST"));
        Assert.Empty(campaign.Capture().Bases);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, 0)]
    public void ALostBaseIsRemovedUnlessTheCampaignIsBeforeItsFirstMonth(int months, int bases)
    {
        var (campaign, _) = BaseDefenseMapTests.Requested(BattleDebriefingTests.DefendedBase, files: BaseDefenseDeploymentTests.SpawnNodes,
            rules: static rules => Replaced(rules, "facilities:\n", "facilities:\n  - type: XB_LIFT\n    mapName: XB_00\n    lift: true\n"), adjust: snapshot => snapshot with { MonthsPassed = months });
        campaign.Handlers.Operation<ICampaignDebriefingWorld>().RemoveLostBase(campaign.Capture().Bases[0].Id);
        Assert.Equal(bases, campaign.Capture().Bases.Count);
    }

    [Fact]
    public void TheRetaliationMissionIsFoundByTheRegionWhenTheBaseNamesNone()
    {
        var (campaign, battle) = Defended(multiUfo: true);
        campaign.BaseStates[0].RetaliationMissionId = null;
        FinishDefense(campaign, battle);
        Assert.Equal([true], campaign.Capture().World.Missions.Select(static mission => mission.MultiUfoRetaliationInProgress));
    }

    [Fact]
    public void AWonBaseDefenseReequipsTheCraftsThatAreHomeWithTheItemsTheBattleBroughtBack()
    {
        // The battle brings every craft's spare parts back to the stores, and the crafts at home take them again.
        var (campaign, battle) = Defended(extraItems: "  - type: SPARE\n", adjustBase: static owner => owner with
        {
            Crafts = [.. owner.Crafts.Select(static craft => craft with { Logistics = craft.Logistics! with { Items = new Dictionary<string, int> { ["SPARE"] = 2 } } })],
        });
        var crafts = Assert.Single(campaign.Capture().Bases).Crafts.Count(static craft => craft.Logistics!.Status != "STR_OUT");
        Assert.True(crafts > 0);
        var debriefing = FinishDefense(campaign, battle);
        var after = campaign.Capture().Bases[0];
        Assert.Equal((0, 0), (after.Items.GetValueOrDefault("SPARE"), debriefing.MissingItems.Count));
        Assert.All(after.Crafts, static craft => Assert.Equal(2, craft.Logistics!.Items["SPARE"]));
    }

    private const string DefenseResearch = "\nresearch:\n  - name: RES_WIN\n    cost: 1\n  - name: RES_LOSE\n    cost: 1\n";

    [Fact]
    public void AWonBaseDefenseDoesNotReequipACraftThatIsOut()
    {
        // The reference reequips only the crafts whose status is not STR_OUT (DebriefingState.cpp:2170-2177).
        var (campaign, battle) = Defended(extraItems: "  - type: SPARE\n", adjustBase: static owner => owner with
        {
            Crafts = [.. owner.Crafts.Select(static (craft, index) => craft with
            {
                Logistics = craft.Logistics! with { Status = index == 0 ? "STR_OUT" : craft.Logistics.Status, Items = new Dictionary<string, int> { ["SPARE"] = 2 } },
            })],
        });
        var before = Assert.Single(campaign.Capture().Bases).Crafts;
        Assert.True(before.Count > 1);
        var debriefing = FinishDefense(campaign, battle);
        var after = campaign.Capture().Bases[0].Crafts;
        // The craft that is out keeps what it carried and asks the stores for nothing (a reequipment would find none and list the items as missing).
        Assert.Equal("STR_OUT", after[0].Logistics!.Status);
        Assert.Equal((2, 0), (after[0].Logistics!.Items["SPARE"], debriefing.MissingItems.Count));
        Assert.All(after.Skip(1), static craft => Assert.Equal(2, craft.Logistics!.Items["SPARE"]));
    }

    [Fact]
    public void ALostCraftSendsTheCraftsThatFollowItHomeAndStopsTheUfosHuntingIt()
    {
        var arena = Open(adjust: static snapshot => snapshot.WithCraft("INTERCEPTOR", craft => craft with
        {
            Logistics = craft.Logistics! with { Status = "STR_OUT", Destination = new WorldTargetReference(WorldTargetKind.Craft, "SHIP", 1, 0.0, 0.0) },
        }));
        var owner = arena.Campaign.Capture().Bases[0];
        Assert.Equal(WorldTargetKind.Craft, owner.Crafts.Single(static craft => craft.RuleId == "INTERCEPTOR").Logistics!.Destination!.Kind);
        arena.Campaign.Handlers.Operation<ICampaignDebriefingWorld>().LoseCraft(owner.Id, "SHIP", 1);
        var after = arena.Campaign.Capture().Bases[0].Crafts;
        // ~Target returns the craft that followed the erased one to its base.
        Assert.Equal(WorldTargetKind.Base, after.Single(static craft => craft.RuleId == "INTERCEPTOR").Logistics!.Destination!.Kind);
    }

    [Fact]
    public void ALostBaseTakesItsCraftsInterceptionsWithIt()
    {
        var (_, campaign, world) = StrategicInterceptionTests.Create();
        StrategicInterceptionTests.Start(campaign, world);
        Assert.Single(world.QueryInterceptions());
        ((ICampaignDebriefingWorld)world).RemoveLostBase(campaign.Capture().Bases[0].Id);
        Assert.Empty(campaign.Capture().Bases);
        Assert.Empty(world.QueryInterceptions());
    }

    private static string WithDefenseResearch(string rules) =>
        Replaced(rules, "  - type: STR_BASE_DEFENSE\n", "  - type: STR_BASE_DEFENSE\n    unlockedResearch: RES_WIN\n    unlockedResearchOnFailure: RES_LOSE\n");

    private static CampaignSnapshot WithSecondBase(CampaignSnapshot snapshot)
    {
        var first = snapshot.Bases[0];
        return snapshot with
        {
            Bases = [first, first with { Id = first.Id + 1, Name = "Beta", Soldiers = [], Crafts = [], Items = new Dictionary<string, int>(), Facilities = [BaseDefenseMapTests.Facility("XB_ROOM", 0, 0)] }],
        };
    }

    [Theory]
    [InlineData(false, false, "RES_WIN")]
    [InlineData(true, false, "RES_WIN")]
    [InlineData(false, true, "")]
    [InlineData(true, true, "RES_LOSE")]
    public void ADeploymentsResearchIsGrantedToTheFirstBaseThatStandsOrToTheNextOneWhenTheDefendedFirstBaseIsLost(bool secondBase, bool lost, string granted)
    {
        // The reference runs handleResearchUnlockedByMissions on _bases.front() after the lost base is removed: the next base, or none (nothing happens, with the campaign over).
        var (campaign, battle) = Defended(edit: WithDefenseResearch, extraRules: DefenseResearch, adjust: secondBase ? WithSecondBase : null);
        if (lost) foreach (var unit in battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Player)) unit.Status = BattleUnitStatus.Dead;
        FinishDefense(campaign, battle);
        Assert.Equal((granted == "RES_WIN", granted == "RES_LOSE", (secondBase ? 2 : 1) - (lost ? 1 : 0)), (campaign.ArcResearch.IsResearched("RES_WIN"), campaign.ArcResearch.IsResearched("RES_LOSE"), campaign.Capture().Bases.Count));
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void AResearchThePortCannotGrantRefusesOnlyWhenABaseWillReceiveIt(bool lost, bool secondBase, bool refused)
    {
        // The scores overflow, whichever base takes the grant: a lost last base takes none (handleResearchUnlockedByMissions returns with no base), a lost first base hands it to the next.
        var research = DefenseResearch.Replace("cost: 1\n", "cost: 1\n    points: 1\n", StringComparison.Ordinal);
        var (campaign, battle) = Defended(edit: WithDefenseResearch, extraRules: research, adjust: snapshot => (secondBase ? WithSecondBase(snapshot) : snapshot) with { ResearchScores = [int.MaxValue] });
        if (lost) foreach (var unit in battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Player)) unit.Status = BattleUnitStatus.Dead;
        var before = campaign.Capture();
        Assert.Equal(refused ? BattleDebriefing.DebriefingRefusalCode : null, BattleDebriefing.Refusal(campaign, battle)?.Code);
        // The grant after a lost first base is looked at on a shadow that lost it: the campaign keeps its bases.
        StrategicWorldTestSupport.AssertSameState(before, campaign.Capture());
    }
}
