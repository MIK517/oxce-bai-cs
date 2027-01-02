using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 6 S17: a soldier of the memorial is transformed (<c>SoldierTransformationState::performTransformation</c> and <c>retire</c>,
/// <c>Soldier::isEligibleForTransformation</c> and <c>transform</c>), and the starting base's flags (<c>Base::load</c>).
/// </summary>
public sealed class StrategicMemorialTransformationTests
{
    private const string Rules = """
        soldiers:
          - {type: PRIVATE, armor: ARMOR, allowPromotion: false, soldierNames: [SoldierName/test.nam], minStats: {tu: 50}, maxStats: {tu: 50}}
          - {type: SERGEANT, armor: ARMOR, rankStrings: [A, B, C], soldierNames: [SoldierName/test.nam], minStats: {tu: 50}, maxStats: {tu: 50}}
        soldierTransformation:
          - {name: RAISE, allowsDeadSoldiers: true, needsCorpseRecovered: false, cost: 100, recoveryTime: 9, allowedSoldierTypes: [RECRUIT, PRIVATE]}
          - {name: RAISE_CORPSE, allowsDeadSoldiers: true, transferTime: 5, resetRank: true, allowedSoldierTypes: [RECRUIT]}
          - {name: RAISE_PRIVATE, allowsDeadSoldiers: true, needsCorpseRecovered: false, producedSoldierType: PRIVATE, allowedSoldierTypes: [RECRUIT]}
          - {name: RAISE_SERGEANT, allowsDeadSoldiers: true, needsCorpseRecovered: false, producedSoldierType: SERGEANT, allowedSoldierTypes: [RECRUIT]}
          - {name: COPY, allowsDeadSoldiers: true, needsCorpseRecovered: false, createsClone: true, allowedSoldierTypes: [RECRUIT]}
          - {name: COPY_SERGEANT, allowsDeadSoldiers: true, needsCorpseRecovered: false, createsClone: true, producedSoldierType: SERGEANT, allowedSoldierTypes: [RECRUIT]}
          - {name: MELT, allowsDeadSoldiers: true, allowsLiveSoldiers: true, needsCorpseRecovered: false, producedItem: BULKY, createsClone: true, allowedSoldierTypes: [RECRUIT]}
          - {name: LIVING, allowsLiveSoldiers: true, allowsWoundedSoldiers: true, allowedSoldierTypes: [RECRUIT, PRIVATE]}

        """;

    private static RuntimeContent Content() => StrategicReadinessTestContent.Load(["strategic-bases.rul"], extraRules: Rules);

    private static readonly CampaignTime Died = new(1, 2, 3, 1998, 4, 5, 6);

    /// <summary>A base without soldiers and RECRUIT 9 in the memorial, a captain with an armor that the stores take.</summary>
    private static CampaignState Campaign(RuntimeContent content, string type = "RECRUIT", bool corpse = false, int scientists = 0)
    {
        var stats = new Dictionary<string, short>(StringComparer.Ordinal) { ["tu"] = 50, ["stamina"] = 60, ["health"] = 30, ["mana"] = 20 };
        var personal = new SoldierPersonalState("The Dead", "Ghost", 0, 1, 2, 37, "LARGE_ARMOR", stats, stats)
        {
            Rank = 3,
            Missions = 7,
            CorpseRecovered = corpse,
            PreviousTransformations = new Dictionary<string, int> { ["COPY"] = 2 },
        };
        var initial = TestFixtures.CreateLogisticsCampaign(content, "Memorial").Capture();
        return CampaignState.Restore(initial with
        {
            Funds = [10_000],
            Bases = [initial.Bases[0] with { Name = "Alpha", Soldiers = [], Crafts = [], Scientists = scientists, Items = new Dictionary<string, int>() }],
            DeadSoldiers =
            [
                new(new SoldierSnapshot("RECRUIT", 8) { Personal = personal with { Name = "Another" } }, Died),
                new(new SoldierSnapshot(type, 9) { Personal = personal, PreservationKey = "soldier:9" }, Died) { Cause = new BattleUnitKillSnapshot() },
            ],
        }, content, new SplitMix64RandomSource(42));
    }

    private static CampaignSnapshot Transformed(CampaignState campaign, string rule, int hours, int soldier = 9, string? name = null)
    {
        Assert.Equal(new CampaignSoldierTransformed(0, soldier, rule, hours), Assert.Single(campaign.Execute(new TransformCampaignSoldier(0, 9, rule, name)).Events));
        return campaign.Capture();
    }

    private static string Refusal(CampaignState campaign, string rule)
    {
        var before = campaign.Capture();
        var reason = Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new TransformCampaignSoldier(0, 9, rule)).Events)).Reason;
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        return reason;
    }

    [Fact]
    public void ASoldierOfTheMemorialComesBackByATransfer()
    {
        var content = Content();
        var campaign = Campaign(content);
        var state = Transformed(campaign, "RAISE", 24);
        // Only he leaves the memorial.
        Assert.Equal(8, Assert.Single(state.DeadSoldiers).Soldier.Id);
        Assert.Empty(state.Bases[0].Soldiers);
        Assert.Equal(9_900, state.Funds[^1]);
        var transfer = Assert.Single(state.Bases[0].Transfers);
        Assert.Equal((24, CampaignTransferKind.Soldier, 9), (transfer.Hours, transfer.Kind, transfer.Soldier!.Id));
        var personal = transfer.Soldier.Personal!;
        // His type is the same, so that he keeps his rank.
        Assert.Equal(("The Dead", "ARMOR", 3, 7, 9f, null), (personal.Name, personal.Armor, personal.Rank, personal.Missions, personal.Recovery, personal.Death));
        Assert.Equal(new Dictionary<string, int> { ["COPY"] = 2, ["RAISE"] = 1 }, personal.PreviousTransformations.ToDictionary());
        // The armor he died in goes back to the stores.
        Assert.Equal(1, state.Bases[0].Items["SUPPLY"]);
        campaign = Reload(content, campaign, 42, "raised.sav");
        for (var hour = 0; hour < 24; hour++) AdvanceUnblocked(campaign, 720);
        state = campaign.Capture();
        Assert.Empty(state.Bases[0].Transfers);
        Assert.Equal(9, Assert.Single(state.Bases[0].Soldiers).Id);
    }

    [Fact]
    public void ARecruitDoesNotTakeTheNumberOfASoldierOfTheMemorial()
    {
        // A mod's counter may lower STR_SOLDIER (SavedGame::decreaseCustomCounter). Two soldiers of one number stopped the campaign at the
        // next copy once the dead one was back (S19, finding R9-6).
        var content = Content();
        var snapshot = Campaign(content).Capture().WithNextId("STR_SOLDIER", 9);
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(42));
        var quote = Assert.IsType<LogisticsQuoted>(Assert.Single(campaign.Execute(new PrepareLogisticsQuote(0, LogisticsOperation.Purchase)).Events)).Quote;
        var row = Assert.Single(quote.Rows, static row => row is { Kind: CampaignTransferKind.Soldier, RuleId: "RECRUIT" });
        Assert.IsType<LogisticsOrderCompleted>(Assert.Single(campaign.Execute(new SubmitLogisticsOrder(quote.Id, [new(row.Id, 1)])).Events));
        Transformed(campaign, "RAISE", 24);
        Assert.Equal([10, 9], campaign.Capture().Bases[0].Transfers.Select(static transfer => transfer.Soldier!.Id));
        AdvanceUnblocked(campaign, 130);
    }

    [Fact]
    public void ARaisedSoldierKeepsHisNodeOfTheSaveWithoutHisDeath()
    {
        var content = Content();
        var text = OxceSaveAdapter.EmitNewCampaign(Campaign(content).Capture());
        // A key that the port does not know, beside the preservation key of soldier 9 alone.
        var key = System.Text.RegularExpressions.Regex.Match(text, "oxcePortEntityKey: [\"']?soldier:9[\"']?");
        Assert.True(key.Success);
        text = text.Replace(key.Value, key.Value + (text[key.Index + key.Length] is ',' or '}' or ' ' ? ", unknownKey: kept" : "\n" + new string(' ', key.Index - text.LastIndexOf('\n', key.Index) - 1) + "unknownKey: kept"), StringComparison.Ordinal);
        var loaded = TestFixtures.LoadLogisticsSave(text, content, seed: 42, name: "memorial.sav");
        Transformed(loaded.Campaign, "RAISE", 24);
        var written = OxceSaveAdapter.EmitLoadedCampaign(loaded.Campaign.Capture(), loaded.Source);
        Assert.Contains("unknownKey: kept", written, StringComparison.Ordinal);
        var again = TestFixtures.LoadLogisticsSave(written, content, seed: 42, name: "memorial-again.sav").Campaign.Capture();
        var back = Assert.Single(again.Bases[0].Transfers).Soldier!;
        Assert.Equal((9, null, "soldier:9"), (back.Id, back.Personal!.Death, back.PreservationKey));
        Assert.Equal(8, Assert.Single(again.DeadSoldiers).Soldier.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARaisedSoldierWhoDiesAgainIsSavedWithHisSecondDeath(bool inBattle)
    {
        // Soldier::die replaces the record, also where it has no cause: he is missing.
        var content = Content();
        var snapshot = Campaign(content).Capture();
        snapshot = snapshot with { DeadSoldiers = [.. snapshot.DeadSoldiers.Select(static dead => dead with { Cause = new BattleUnitKillSnapshot { Type = "FIRST", Weapon = "FIRST_WEAPON" } })] };
        var text = OxceSaveAdapter.EmitNewCampaign(snapshot);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(text, "FIRST_WEAPON"));
        var loaded = TestFixtures.LoadLogisticsSave(text, content, seed: 42, name: "first-death.sav");
        Transformed(loaded.Campaign, "RAISE", 24);
        for (var hour = 0; hour < 24; hour++) AdvanceUnblocked(loaded.Campaign, 720);
        var owner = loaded.Campaign.BaseById(0)!;
        if (inBattle) Assert.True(loaded.Campaign.KillSoldierInBattle(9, new BattleUnitKillSnapshot { Type = "SECOND" }));
        else loaded.Campaign.KillSoldier(owner, Assert.Single(owner.Soldiers), resetArmor: false);
        var now = loaded.Campaign.Time;
        Assert.NotEqual(Died, now);
        var again = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitLoadedCampaign(loaded.Campaign.Capture(), loaded.Source), content, seed: 42, name: "second-death.sav").Campaign.Capture();
        // The other keeps the death that his node has.
        Assert.Equal([(8, Died, "FIRST", "FIRST_WEAPON"), (9, now, inBattle ? "SECOND" : null, inBattle ? "" : null)],
            again.DeadSoldiers.Select(static dead => (dead.Soldier.Id, dead.DiedAt!.Value, dead.Cause?.Type, dead.Cause?.Weapon)));
    }

    [Fact]
    public void TheRuleAsksForTheCorpseTheDeathAndALivingSpace()
    {
        var content = Content();
        Assert.Equal("Soldier corpse was not recovered.", Refusal(Campaign(content), "RAISE_CORPSE"));
        var personal = Assert.Single(Transformed(Campaign(content, corpse: true), "RAISE_CORPSE", 5).Bases[0].Transfers).Soldier!.Personal!;
        // He is no corpse any more, and this rule resets the rank.
        Assert.Equal((false, 0), (personal.CorpseRecovered, personal.Rank));
        Assert.Equal("Soldier health is incompatible with this transformation.", Refusal(Campaign(content), "LIVING"));
        Assert.Equal("STR_NOT_ENOUGH_LIVING_SPACE", Refusal(Campaign(content, scientists: 1000), "RAISE"));
        Assert.Equal("STR_NOT_ENOUGH_LIVING_SPACE", Refusal(Campaign(content, scientists: 1000), "COPY"));
        Assert.Equal("Soldier type is not allowed.", Refusal(Campaign(content, type: "SERGEANT"), "RAISE"));
        // The reference asks for the space even where the dead become an item.
        Assert.Equal("STR_NOT_ENOUGH_LIVING_SPACE", Refusal(Campaign(content, scientists: 1000), "MELT"));
    }

    [Theory]
    // Soldier::transform looks at the rank only where the type changes.
    [InlineData("PRIVATE", "RAISE", 3)]
    [InlineData("RECRUIT", "RAISE_PRIVATE", 0)]
    [InlineData("RECRUIT", "RAISE_SERGEANT", 2)]
    public void TheRankIsThatOfTheNewType(string type, string rule, int rank)
    {
        var soldier = Assert.Single(Transformed(Campaign(Content(), type), rule, 24).Bases[0].Transfers).Soldier!;
        Assert.Equal(rank, soldier.Personal!.Rank);
        // The same for a living one, who is transformed where he is.
        if (type != "PRIVATE") return;
        var campaign = Campaign(Content());
        var snapshot = campaign.Capture();
        var dead = snapshot.DeadSoldiers[1].Soldier;
        campaign = CampaignState.Restore(snapshot with { DeadSoldiers = [], Bases = [snapshot.Bases[0] with { Soldiers = [dead with { RuleId = type }] }] }, campaign.Content, new SplitMix64RandomSource(42));
        Assert.Equal(rank, Assert.Single(Transformed(campaign, "LIVING", 0).Bases[0].Soldiers).Personal!.Rank);
    }

    [Fact]
    public void TheSourceOfACloneStaysInTheMemorial()
    {
        var content = Content();
        var campaign = Campaign(content);
        // Past the numbers of the memorial, which the counter of this test is not.
        const int clone = 10;
        var state = Transformed(campaign, "COPY", 24, clone);
        var source = state.DeadSoldiers[1];
        Assert.Equal((9, Died, 3, 3), (source.Soldier.Id, source.DiedAt!, source.Soldier.Personal!.Rank, source.Soldier.Personal.PreviousTransformations["COPY"]));
        Assert.NotNull(source.Cause);
        Assert.Equal("LARGE_ARMOR", source.Soldier.Personal.Armor);
        Assert.Empty(state.Bases[0].Items);
        var made = Assert.Single(state.Bases[0].Transfers).Soldier!;
        // The clone looks like him and has his name, but none of his career.
        Assert.Equal((clone, "The Dead", 1, 2, 37, 0), (made.Id, made.Personal!.Name, made.Personal.Gender, made.Personal.Look, made.Personal.LookVariant, made.Personal.Nationality));
        Assert.Equal((0, 0, "ARMOR", 0, null), (made.Personal.Rank, made.Personal.Missions, made.Personal.Armor, made.Personal.PreviousTransformations.Count, made.Personal.Death));
        Reload(content, campaign, 42, "memorial-clone.sav");
        // The edit field's name.
        Assert.Equal("The Dead II", Assert.Single(Transformed(Campaign(content), "COPY", 24, clone, "The Dead II").Bases[0].Transfers).Soldier!.Personal!.Name);
    }

    [Fact]
    public void ACloneLooksLikeItsSourceWhateverIsDrawnForIt()
    {
        var content = Content();
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var snapshot = Campaign(content).Capture();
            var dead = snapshot.DeadSoldiers[1];
            // A nationality that the names of the types do not have.
            snapshot = snapshot with { DeadSoldiers = [dead with { Soldier = dead.Soldier with { Personal = dead.Soldier.Personal! with { Gender = 0, Look = 1, Nationality = 5 } } }] };
            const int clone = 10;
            foreach (var (rule, nationality) in new[] { ("COPY", 5), ("COPY_SERGEANT", 0) })
            {
                var made = Assert.Single(Transformed(CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(seed)), rule, 24, clone).Bases[0].Transfers).Soldier!.Personal!;
                Assert.Equal((0, 1, 37, nationality), (made.Gender, made.Look, made.LookVariant, made.Nationality));
            }
        }
    }

    [Theory]
    [InlineData("STR_OUT", true)]
    [InlineData("STR_READY", false)]
    public void TheCrewOfACraftThatIsOutIsNotTransformed(string status, bool refused)
    {
        var content = Content();
        var snapshot = Campaign(content).Capture();
        var shipRule = content.RuntimeRules.Crafts[content.RuntimeRules.Crafts.GetRequired("SHIP")].Value;
        var ship = new CraftSnapshot("SHIP", 1) { Logistics = CraftLogistics.Purchase(shipRule, content.RuntimeRules, 0, 0) };
        var dead = snapshot.DeadSoldiers[1].Soldier;
        snapshot = snapshot with
        {
            DeadSoldiers = [],
            Bases = [snapshot.Bases[0] with
            {
                Crafts = [ship with { Logistics = ship.Logistics! with { Status = status } }],
                Soldiers = [dead with { Personal = dead.Personal! with { CraftType = ship.RuleId, CraftId = ship.Id } }],
            }],
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(42));
        if (refused) Assert.Equal("The soldier's craft is out.", Refusal(campaign, "LIVING"));
        else Assert.Equal("", Assert.Single(Transformed(campaign, "LIVING", 0).Bases[0].Soldiers).Personal!.CraftType);
    }

    [Fact]
    public void AnItemIsMadeOfTheDeadAndNoCloneBesideIt()
    {
        var content = Content();
        var campaign = Campaign(content);
        var state = Transformed(campaign, "MELT", 1);
        Assert.Equal(8, Assert.Single(state.DeadSoldiers).Soldier.Id);
        var transfer = Assert.Single(state.Bases[0].Transfers);
        Assert.Equal((CampaignTransferKind.Item, "BULKY", 1, 1), (transfer.Kind, transfer.RuleId, transfer.Quantity, transfer.Hours));
        Assert.Empty(state.Bases[0].Items);
        Reload(content, campaign, 42, "memorial-item.sav");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheStartingBaseHasTheFlagsOfItsTemplate(bool flags)
    {
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], extraRulesAfterOverlays: true,
            extraRules: $"startingBaseVeteran: {{inBattlescape: {(flags ? "true" : "false")}, retaliationTarget: {(flags ? "true" : "false")}}}\n");
        // CreateSnapshot places the base, as the player does.
        var snapshot = CreateSnapshot(content, "Starting flags");
        Assert.Equal((flags, flags), (snapshot.Bases[0].InBattlescape, snapshot.Bases[0].RetaliationTarget));
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(17));
        campaign = Reload(content, campaign, 17, "starting-flags.sav");
        AdvanceUnblocked(campaign, 720);
        Assert.Equal((flags, flags), (campaign.Capture().Bases[0].InBattlescape, campaign.Capture().Bases[0].RetaliationTarget));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheAliensAttackAStartingBaseThatIsATarget(bool target)
    {
        // AlienMission::selectXcomBase: a retaliation goes to a base that is known, and scouts where there is none.
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], extraRulesAfterOverlays: true, extraRules: $$"""
            startingBaseVeteran: {retaliationTarget: {{(target ? "true" : "false")}}}
            alienMissions:
              - type: RETAL_SCOUT
                objective: 4
                waves: [{ufo: UFO_SPAWN, count: 1, trajectory: TRAJ_SPAWN_FIXED, timer: 60}]

            """);
        var initial = CreateSnapshot(content, "Starting target");
        initial = initial with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 29, 55),
            World = initial.World with { Missions = [new(4, "RETAL_SCOUT", "REGION", "RACE_A", 0, 0, 0, 0, -1)] },
        };
        var campaign = CampaignState.Restore(initial, content, new SplitMix64RandomSource(17));
        AdvanceUnblocked(campaign, 1);
        Assert.Equal(target ? Oxce.Mods.Rulesets.Runtime.RuntimeUfoTrajectoryRule.RetaliationAssaultRun : "TRAJ_SPAWN_FIXED", Assert.Single(campaign.Capture().World.Ufos).TrajectoryId);
    }
}
