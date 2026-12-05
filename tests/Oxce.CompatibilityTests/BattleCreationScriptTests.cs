using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleStartTests;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleTestTerrain;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S1: the interim <c>battle.creation-script-unsupported</c>. The reference runs an armor's <c>createUnit</c>, an item's <c>createItem</c>, a soldier
/// bonus's <c>applySoldierBonuses</c> and the mods' global events of the three where it creates a unit or an item (<c>initUnit</c>, <c>initItem</c>); the port runs them
/// nowhere until S9, so a battle that binds one is refused at the briefing, the first turn, the end of a turn, a running battle's command, the next stage and the
/// debriefing, after every older script gate, with nothing changed.
/// </summary>
public sealed class BattleCreationScriptTests
{
    private const string Reason = "battle.creation-script-unsupported";

    private static string Code(CampaignReason? reason) => reason?.Code ?? "";

    private static string Events(params string[] parsers) =>
        "\nextended:\n  scripts:\n" + string.Concat(parsers.Select(static parser => $"    {parser}:\n      - new: global-{parser}\n        offset: 1\n        code: |\n          return;\n"));

    private const string ArmorScript = "    scripts:\n      createUnit: |\n        return;\n";

    private const string GunText = "  - type: GUN\n    battleType: 1\n";

    private const string ItemScript = "    scripts:\n      createItem: |\n        return;\n";

    /// <summary>A battle in its briefing (the battle's own refusals stop the arenas of the other tests, which play the briefing and the first turn first).</summary>
    private static (CampaignState Campaign, BattleState Battle) Briefing(string kind, string extra = "", Func<string, string>? edit = null)
    {
        var rules = SightRules(0, soldierExtra: kind == "armor" ? ArmorScript : "");
        if (kind == "item") rules = Replaced(rules, GunText, GunText + ItemScript);
        if (kind is not ("armor" or "item" or "none")) rules += Events(kind);
        var (campaign, _) = Requested(edit is null ? rules + extra : edit(rules + extra), "UFO_SUITED");
        Started(campaign);
        return (campaign, Battle(campaign));
    }

    [Theory]
    [InlineData("armor")]
    [InlineData("item")]
    [InlineData("createUnit")]
    [InlineData("createItem")]
    [InlineData("applySoldierBonuses")]
    public void AScriptTheBattleWouldRunRefusesTheBriefingTheFirstTurnTheEndOfATurnTheCommandGateAndTheDebriefing(string kind)
    {
        var (campaign, battle) = Briefing(kind);
        var (content, link) = (campaign.Content, BattleRestoreCampaign.From(campaign));
        Assert.Equal(Reason, Code(battle.FirstTurnRefusal(content, link)));
        Assert.Equal(Reason, Code(battle.TurnEndRefusal(content, link)));
        Assert.Equal(Reason, Code(battle.ScriptRefusal(content)));
        Assert.Equal(Reason, Code(BattleDebriefing.Refusal(campaign, battle)));
        // The briefing's own command, the one that opens the battle, asks the first turn's gate.
        var blocked = Assert.IsType<CampaignActionBlocked>(Assert.Single(campaign.Execute(new ConfirmBriefing()).Events));
        Assert.Equal(Reason, blocked.Code);
        Assert.Equal(BattlePhase.Briefing, battle.Phase);
        // The same battle with no creation script is refused by none of them.
        var (plainCampaign, plain) = Briefing("none");
        var plainLink = BattleRestoreCampaign.From(plainCampaign);
        Assert.Equal("", Code(plain.FirstTurnRefusal(plainCampaign.Content, plainLink)));
        Assert.Equal("", Code(plain.TurnEndRefusal(plainCampaign.Content, plainLink)));
        Assert.Equal("", Code(plain.ScriptRefusal(plainCampaign.Content)));
        Assert.NotEqual(Reason, Code(BattleDebriefing.Refusal(plainCampaign, plain)));
        Assert.IsType<BriefingConfirmed>(Assert.Single(plainCampaign.Execute(new ConfirmBriefing()).Events));
    }

    [Fact]
    public void AnArmorOrAnItemTheBattleCannotBringIntoPlayDoesNotRefuse()
    {
        var (campaign, battle) = Briefing("none", edit: static rules => Replaced(Replaced(rules, "armors:\n", "armors:\n  - type: UNUSED_ARMOR\n    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [0]\n" + ArmorScript),
            "items:\n", "items:\n  - type: UNUSED_ITEM\n    battleType: 0\n" + ItemScript));
        var content = campaign.Content;
        Assert.DoesNotContain("UNUSED_ARMOR", battle.ReachableRules(content.RuntimeRules).Armors);
        Assert.DoesNotContain("UNUSED_ITEM", battle.ReachableRules(content.RuntimeRules).Items);
        Assert.Contains(content.Scripts, static artifact => artifact.OwnerId == "UNUSED_ARMOR" && artifact.ParserName == "createUnit");
        Assert.Equal("", Code(battle.FirstTurnRefusal(content, BattleRestoreCampaign.From(campaign))));
        Assert.Equal("", Code(battle.ScriptRefusal(content)));
    }

    [Fact]
    public void EveryOlderScriptGateKeepsItsReasonAheadOfTheCreationOne()
    {
        var (newTurn, newTurnBattle) = Briefing("newTurnUnit", Events("createUnit"));
        var link = BattleRestoreCampaign.From(newTurn);
        Assert.Equal("battle.new-turn-script-unsupported", Code(newTurnBattle.FirstTurnRefusal(newTurn.Content, link)));
        Assert.Equal("battle.new-turn-script-unsupported", Code(newTurnBattle.TurnEndRefusal(newTurn.Content, link)));
        var (hit, hitBattle) = Briefing("hitUnit");
        Assert.Equal("battle.combat-script-unsupported", Code(hitBattle.ScriptRefusal(hit.Content)));
        var (bonus, bonusBattle) = Briefing("damageBonusBonusStats");
        Assert.Equal("battle.stat-bonus-script-unsupported", Code(bonusBattle.ScriptRefusal(bonus.Content)));
        var (returning, returningBattle) = Briefing("returnFromMissionUnit");
        Assert.Equal("battle.return-from-mission-script-unsupported", Code(BattleDebriefing.Refusal(returning, returningBattle)));
        var (recovery, recoveryBattle) = Briefing("moraleRecoveryBonusStats");
        recoveryBattle.Side = BattleFaction.Neutral;
        Assert.Equal("battle.turn-recovery-script-unsupported", Code(recoveryBattle.TurnEndRefusal(recovery.Content, BattleRestoreCampaign.From(recovery))));
    }

    [Fact]
    public void TheNextStageIsRefusedWithTheStreamAndTheBattleUnchanged()
    {
        const string Stage = "UFO_ALIENS";
        var (campaign, battle) = Briefing("createUnit", "");
        var stream = campaign.Random.State;
        var units = battle.Units.Select(static unit => (unit.Id, unit.Position)).ToArray();
        var refusal = BattleNextStage.Trial(campaign, battle, Stage);
        Assert.Equal(Reason, Code(refusal));
        Assert.Equal(stream, campaign.Random.State);
        Assert.Equal(units, battle.Units.Select(static unit => (unit.Id, unit.Position)).ToArray());
        var (plainCampaign, plain) = Briefing("none");
        Assert.NotEqual(Reason, Code(BattleNextStage.Trial(plainCampaign, plain, Stage)));
    }

    /// <summary>A stage of its own, whose aliens wear an armor no unit of the first battle wears (so the first battle's own gate passes and only the stage's copy can refuse).</summary>
    private static Func<string, string> OwnStage(string armorScript) => rules => Replaced(Replaced(Replaced(Replaced(rules,
        "armors:\n", "armors:\n  - type: STAGE_ARMOR\n    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [0]\n" + armorScript),
        "units:\n", "units:\n  - type: ALIEN_STAGE\n    armor: STAGE_ARMOR\n    stats: {tu: 50, firing: 61}\n"),
        "alienRaces:\n", "alienRaces:\n  - id: RACE_STAGE\n    members: [" + string.Join(", ", Enumerable.Repeat("ALIEN_STAGE", 8)) + "]\n"),
        "  - type: UFO_ALIENS\n", "  - type: STAGE_OWN\n    width: 20\n    length: 20\n    height: 2\n    terrains: [TEST_TERRAIN]\n    script: BASIC\n    race: RACE_STAGE\n    data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[]]}]\n  - type: UFO_ALIENS\n");

    [Fact]
    public void AnArmorOnlyTheNextStageBringsRefusesTheNextStageAndNotTheBattleBeforeIt()
    {
        const string Stage = "STAGE_OWN";
        var (campaign, battle) = Briefing("none", edit: OwnStage(ArmorScript));
        // The battle itself brings nothing the creation scripts would run for: its own gate passes; the stage's units are made by the generated copy.
        Assert.Equal("", Code(battle.ScriptRefusal(campaign.Content)));
        Assert.DoesNotContain("STAGE_ARMOR", battle.ReachableRules(campaign.Content.RuntimeRules).Armors);
        var stream = campaign.Random.State;
        var units = battle.Units.Select(static unit => (unit.Id, unit.Position)).ToArray();
        Assert.Equal(Reason, Code(BattleNextStage.Trial(campaign, battle, Stage)));
        Assert.Equal(stream, campaign.Random.State);
        Assert.Equal(units, battle.Units.Select(static unit => (unit.Id, unit.Position)).ToArray());
        // The same stage whose armor has no script is not refused.
        var (plainCampaign, plain) = Briefing("none", edit: OwnStage(""));
        Assert.Equal("", Code(BattleNextStage.Trial(plainCampaign, plain, Stage)));
    }

    [Fact]
    public void ALoadedBattleInProgressTakesNoCommandAndNothingChanges()
    {
        var (campaign, battle) = Briefing("armor");
        // A battle already in progress under such rules (a save from before the mod bound the script) loads, and its first command is refused.
        battle.Phase = BattlePhase.InProgress;
        battle.Turn = 1;
        var restored = CampaignState.Restore(campaign.Capture(), campaign.Content, new SplitMix64RandomSource(3), TerrainFiles());
        var loaded = Battle(restored);
        var soldier = loaded.Units.First(static unit => unit.Faction == BattleFaction.Player);
        var before = (loaded.Turn, loaded.Phase, loaded.SelectedUnitId, soldier.Position, soldier.TimeUnits);
        var refused = Assert.IsType<CampaignActionBlocked>(Assert.Single(restored.Execute(new SelectUnit(soldier.Id)).Events));
        Assert.Equal(Reason, refused.Code);
        Assert.Equal(before, (loaded.Turn, loaded.Phase, loaded.SelectedUnitId, soldier.Position, soldier.TimeUnits));
    }
}
