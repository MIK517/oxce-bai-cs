using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S15: skills (<c>BattleUnit::skillMenuCheck</c>, <c>SkillMenuState</c>, <c>TileEngine::skillUse</c> and the <c>skillUseUnit</c> hook, the skill's cost and weapon in the attacks it
/// continues into) on the shooting arena: the soldier (a RECRUIT with 100 time units) holds a GUN of aimed cost 30 in the right hand, the alien stands five tiles east.
/// </summary>
public sealed class BattleSkillTests
{
    private static readonly BattleViewer Player = BattleViewer.LocalPlayer;

    internal const string Aim = "  - type: SKILL_AIM\n    targetMode: 9\n    battleType: 1\n    costUse: {time: 7}\n";
    private const string Prime = "  - type: SKILL_PRIME\n    targetMode: 4\n    battleType: 1\n    costUse: {time: 7}\n";
    private const string Unprime = "  - type: SKILL_UNPRIME\n    targetMode: 5\n    battleType: 1\n    costUse: {time: 7}\n";
    private const string Modes = "  - type: SKILL_TURN\n    targetMode: 1\n    battleType: 1\n    costUse: {time: 7}\n  - type: SKILL_WALK\n    targetMode: 2\n    battleType: 1\n    costUse: {time: 7}\n" +
        "  - type: SKILL_KNEEL\n    targetMode: 3\n    battleType: 1\n    costUse: {time: 7}\n  - type: SKILL_RETHINK\n    targetMode: 15\n    battleType: 1\n    costUse: {time: 7}\n" +
        "  - type: SKILL_CQB\n    targetMode: 16\n    battleType: 1\n    costUse: {time: 7}\n";
    private const string None = "  - type: SKILL_NONE\n    costUse: {mana: 4}\n    flatUse: {mana: true}\n";
    private const string Free = "  - type: SKILL_FREE\n    targetMode: 9\n    battleType: 1\n";
    private const string Psi = "  - type: SKILL_PSI\n    isPsiRequired: true\n    costUse: {time: 5}\n";
    private const string Bonus = "  - type: SKILL_BONUS\n    requiredBonuses: [BONUS]\n    costUse: {time: 5}\n";
    private const string Extra = "\nsoldierBonuses:\n  - name: BONUS\n    frontArmor: 0\nresearch:\n  - name: STR_ALIEN_ALLOYS\n    cost: 1\n";

    private const string Items = "- type: FLARE_SET\n    battleType: 10\n    weight: 1\n    power: 8\n    fuseType: -1\n  - type: SCAN\n    battleType: 7\n    weight: 1\n    costUse: {time: 8}\n  - type: MED\n    battleType: 6\n    weight: 1\n    costUse: {time: 9}\n    heal: 3\n    stimulant: 2\n    painKiller: 2\n    medikitTargetSelf: true\n" +
        "  - type: MEDH\n    battleType: 6\n    weight: 1\n    costUse: {time: 9}\n    heal: 3\n    medikitType: 1\n    medikitTargetSelf: true\n" +
        "  - type: AMP\n    battleType: 9\n    weight: 1\n    accuracyPanic: 100\n    accuracyMindControl: 100\n    costPanic: {time: 0}\n" +
        "  - type: AMPR\n    battleType: 9\n    weight: 1\n    accuracyPanic: 100\n    costPanic: {time: 0}\n    requires: [STR_ALIEN_ALLOYS]\n" +
        "  - type: MEDI\n    battleType: 6\n    weight: 1\n    stimulant: 2\n    medikitTargetImmune: true\n  - type: PROBE\n    battleType: 8\n    weight: 1\n    costUse: {time: 9}\n  - type: PROBER\n    battleType: 8\n    weight: 1\n    costUse: {time: 9}\n    requires: [STR_ALIEN_ALLOYS]\n  - type: MEDN\n    battleType: 6\n    weight: 1\n    costUse: {time: 9}\n    heal: 3\n  ";

    internal const string Rifle = "costAimed: {time: 30}\ncostSnap: {time: 20}\ncostAuto: {time: 40}\naccuracyAimed: 100\naccuracySnap: 100\naccuracyAuto: 100";

    /// <summary>The rules with the soldier listing <paramref name="skills"/>; <paramref name="unlisted"/> are more skill rules the soldier does not have.</summary>
    private static Func<string, string> Rules(string skills, string extra = "", string unlisted = "", int shade = 0)
    {
        var names = string.Join(", ", skills.Split('\n').Where(static line => line.StartsWith("  - type: ", StringComparison.Ordinal)).Select(static line => line[10..]));
        return rules => Replaced(shade == 0 ? rules : Replaced(rules, "  - type: UFO_SUITED\n    shade: 0\n", $"  - type: UFO_SUITED\n    shade: {shade}\n"), "- type: GRENADE\n    battleType: 4", Items + "- type: GRENADE\n    battleType: 4") + Extra + extra + "\nsoldiers:\n  - type: RECRUIT\n    skills: [" + names + "]\nskills:\n" + skills + unlisted;
    }

    internal static (Arena Arena, BattleItem Gun) Open(string skills, string extra = "", string gun = Rifle, int distance = 5, int shade = 0, string unlisted = "", bool big = false)
    {
        var more = Rules(skills, extra, unlisted, shade);
        var (arena, armed, _) = BattleShootingTests.Load(gun: gun, distance: distance,
            more: big ? rules => Replaced(more(rules), "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n", "  - type: ALIEN\n    armor: VEHICLE_ARMOR\n") : more);
        return Opened(arena, armed);
    }

    private static (Arena Arena, BattleItem Gun) Opened(Arena arena, BattleItem gun)
    {
        arena.Battle.Events.Drain();
        return (arena, gun);
    }

    /// <summary>The first event of confirming the briefing of a battle with these skills: a refusal's code, or "" for a battle that goes on.</summary>
    private static string Briefed(string skills, string extra = "", string unlisted = "")
    {
        var text = "";
        BattleShootingTests.Load(more: rules => text = rules);
        var (campaign, _) = BattleScenario.Requested(Rules(skills, extra, unlisted)(text), "UFO_SUITED");
        BattleScenario.Started(campaign);
        campaign.Execute(new BeginBriefing("T", "C"));
        var confirmed = Assert.Single(campaign.Execute(new ConfirmBriefing()).Events);
        return confirmed is CampaignActionBlocked blocked ? blocked.Code : "";
    }

    private static CampaignReason? Choose(Arena arena, string skill, int fuse = 0) => arena.Battle.UseSkillAction(BattleResearchGate.Everything, arena.Soldier.Id, skill, fuse);

    internal static BattleItem Carry(Arena arena, string type, string slot, bool special = false)
    {
        var item = new BattleItem(arena.Battle.TakeItemId(), type) { OwnerUnitId = arena.Soldier.Id, Slot = slot, IsSpecialWeapon = special };
        arena.Battle.AddItem(item);
        if (special) arena.Soldier.SpecialWeaponIds.Add(item.Id);
        arena.Battle.Events.Drain();
        return item;
    }

    private static void AssertUnchangedRefusal(Arena arena, string skill, string code, string text = "", int fuse = 0)
    {
        var (revision, time) = (arena.Battle.Revision, arena.Soldier.TimeUnits);
        var refusal = Choose(arena, skill, fuse);
        Assert.True(refusal is not null, code);
        Assert.Equal((code, text), (refusal.Code, refusal.TextKey ?? ""));
        Assert.Equal((revision, time), (arena.Battle.Revision, arena.Soldier.TimeUnits));
        Assert.Empty(arena.Battle.Events.Drain());
    }

    internal sealed class SkillHook : IBattleHooks
    {
        public List<(string Skill, BattleActionType Type, bool HaveTimeUnits, int? Weapon)> Seen { get; } = [];

        public Func<BattleSkillUseValues, BattleSkillUseValues> Change { get; set; } = static values => values;

        public BattleSkillUseValues SkillUseUnit(BattleState battle, BattleUnit actor, BattleItem? weapon, RuntimeSkillRule skill, BattleActionType type, bool haveTimeUnits, BattleSkillUseValues values)
        {
            Seen.Add((skill.Id, type, haveTimeUnits, weapon?.Id));
            return Change(values);
        }
    }

    // ---- the rules, the check and the menu ----

    [Fact]
    public void TheSkillRuleReachesTheBattleWithItsActionBattleTypeFlagsCostAndRequirements()
    {
        var (arena, _) = Open("  - type: SKILL_ALL\n    targetMode: 10\n    battleType: 3\n    isPsiRequired: true\n    checkHandsOnly: false\n    checkHandsOnly2: true\n    costUse: {time: 12, mana: 3}\n" +
            "    flatUse: {time: true}\n    compatibleWeapons: [GUN]\n    requiredBonuses: [BONUS]\n");
        var rule = arena.Rules.Skills[arena.Rules.Skills.GetRequired("SKILL_ALL")].Value;
        Assert.Equal(("SKILL_ALL", 10, 3, true, false, true), (rule.Id, rule.TargetMode, rule.BattleType, rule.IsPsiRequired, rule.CheckHandsOnly, rule.CheckHandsOnly2));
        Assert.Equal((new RuntimeUseCost(12, 0, 0, 0, 0, 3), new RuntimeUseFlat(true, false, false, false, false, false)), (rule.Cost, rule.Flat));
        Assert.Equal(["GUN"], rule.CompatibleWeapons);
        Assert.Equal(["BONUS"], rule.RequiredBonuses);
    }

    [Fact]
    public void ASoldierHasTheSkillMenuOnlyWithASkillItCanUseAndTheMenuListsExactlyThose()
    {
        var (arena, gun) = Open(Aim + Free + None + Psi + Bonus);
        // The soldier was made without the bonus and with no psi skill: only the skills that cost time units or mana.
        Assert.True(BattleState.HasSkills(arena.Soldier));
        var menu = arena.Battle.SkillMenu(Player, arena.Soldier.Id)!;
        Assert.Equal(["SKILL_AIM", "SKILL_NONE"], menu.Items.Select(static item => item.SkillId));
        var aim = menu.Items[0];
        Assert.Equal((BattleAimKind.AimedShot, gun.Id, true, 7, 0), (aim.Kind, aim.ItemId, aim.HasAccuracy, aim.TimeUnits, aim.Mana));
        Assert.Equal(arena.Battle.FiringAccuracy(arena.Soldier, gun, BattleActionType.AimedShot), aim.Accuracy);
        // A skill with no action finds no weapon and shows no accuracy; it costs mana.
        Assert.Equal((null, -1, false, 0, 0, 4), (menu.Items[1].Kind, menu.Items[1].ItemId, menu.Items[1].HasAccuracy, menu.Items[1].Accuracy, menu.Items[1].TimeUnits, menu.Items[1].Mana));
        // The psi skill and the soldier bonus are read live by the menu.
        arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 10 };
        arena.Soldier.SoldierBonusTypes = ["BONUS"];
        Assert.Equal(["SKILL_AIM", "SKILL_NONE", "SKILL_PSI", "SKILL_BONUS"], arena.Battle.SkillMenu(Player, arena.Soldier.Id)!.Items.Select(static item => item.SkillId));
    }

    [Fact]
    public void ASoldierWhoseSkillsFailTheirTestsHasNoSkillMenu()
    {
        var (arena, _) = Open(Free + Psi + Bonus);
        Assert.False(BattleState.HasSkills(arena.Soldier));
        Assert.Empty(arena.Battle.SkillMenu(Player, arena.Soldier.Id)!.Items);
        // Another side's viewer, a unit that is no soldier and a unit of the side not on turn get no menu.
        Assert.Null(arena.Battle.SkillMenu(new BattleViewer(BattleFaction.Hostile), arena.Soldier.Id));
        Assert.Null(arena.Battle.SkillMenu(Player, arena.Alien.Id));
    }

    [Fact]
    public void TheMenuListsTheFirstFiveSkillsAndTheSixthIsNotOffered()
    {
        var skills = string.Concat(Enumerable.Range(1, 6).Select(static index => $"  - type: SKILL_{index}\n    costUse: {{time: {index}}}\n"));
        var (arena, _) = Open(skills);
        Assert.Equal(["SKILL_1", "SKILL_2", "SKILL_3", "SKILL_4", "SKILL_5"], arena.Battle.SkillMenu(Player, arena.Soldier.Id)!.Items.Select(static item => item.SkillId));
        AssertUnchangedRefusal(arena, "SKILL_6", "battle.skill-not-offered");
        AssertUnchangedRefusal(arena, "SKILL_UNKNOWN", "battle.skill-not-offered");
    }

    [Fact]
    public void ThePercentageCostIsAShareOfTheSoldiersTimeUnitsUnlessTheSkillsCostIsFlat()
    {
        var (arena, _) = Open("  - type: SKILL_SHARE\n    costUse: {time: 50}\n  - type: SKILL_FLAT\n    costUse: {time: 50}\n    flatUse: {time: true}\n");
        arena.Soldier.Stats = arena.Soldier.Stats with { TimeUnits = 60 };
        Assert.Equal([30, 50], arena.Battle.SkillMenu(Player, arena.Soldier.Id)!.Items.Select(static item => item.TimeUnits));
    }

    // ---- the weapon a skill chooses ----

    private static int? Chosen(Arena arena, string skill) => arena.Battle.SkillMenu(Player, arena.Soldier.Id)!.Items.Single(item => item.SkillId == skill).ItemId is var id && id >= 0 ? id : null;

    [Fact]
    public void ASkillChoosesItsNamedItemInTheRightHandThenTheLeftHandBeforeAnythingElse()
    {
        var (arena, gun) = Open("  - type: SKILL_NAMED\n    targetMode: 9\n    compatibleWeapons: [GUN]\n    costUse: {time: 7}\n    checkHandsOnly: false\n");
        var other = Carry(arena, "GUN", "STR_LEFT_HAND");
        Assert.Equal(gun.Id, Chosen(arena, "SKILL_NAMED"));
        arena.Battle.RemoveItem(gun);
        Assert.Equal(other.Id, Chosen(arena, "SKILL_NAMED"));
    }

    [Fact]
    public void ANamedItemOutsideTheHandsIsFoundInTheSpecialWeaponsThenTheInventoryUnlessTheSkillChecksHandsOnly()
    {
        var (arena, gun) = Open("  - type: SKILL_HANDS\n    targetMode: 9\n    compatibleWeapons: [GUN]\n    costUse: {time: 7}\n  - type: SKILL_ANY\n    targetMode: 9\n    compatibleWeapons: [GUN]\n    costUse: {time: 7}\n    checkHandsOnly: false\n");
        arena.Battle.RemoveItem(gun);
        var pack = Carry(arena, "GUN", "STR_BACK_PACK");
        Assert.Equal((null, pack.Id), (Chosen(arena, "SKILL_HANDS"), Chosen(arena, "SKILL_ANY")));
        var special = Carry(arena, "GUN", "", special: true);
        Assert.Equal((null, special.Id), (Chosen(arena, "SKILL_HANDS"), Chosen(arena, "SKILL_ANY")));
    }

    [Fact]
    public void ASkillWithNoNamedItemFindsAnItemOfItsBattleTypeTheSameWayWithItsOwnHandsOnlyFlag()
    {
        var (arena, gun) = Open("  - type: SKILL_TYPE\n    targetMode: 9\n    battleType: 1\n    costUse: {time: 7}\n  - type: SKILL_TYPE_HANDS\n    targetMode: 9\n    battleType: 1\n    checkHandsOnly2: true\n    costUse: {time: 7}\n" +
            "  - type: SKILL_NAMED_MISS\n    targetMode: 9\n    battleType: 1\n    compatibleWeapons: [CLIP]\n    costUse: {time: 7}\n");
        // A named item that is not carried falls back on the battle type.
        Assert.Equal((gun.Id, gun.Id, gun.Id), (Chosen(arena, "SKILL_TYPE"), Chosen(arena, "SKILL_TYPE_HANDS"), Chosen(arena, "SKILL_NAMED_MISS")));
        arena.Battle.RemoveItem(gun);
        var pack = Carry(arena, "GUN", "STR_BACK_PACK");
        Assert.Equal((pack.Id, null), (Chosen(arena, "SKILL_TYPE"), Chosen(arena, "SKILL_TYPE_HANDS")));
        arena.Battle.RemoveItem(pack);
        var special = Carry(arena, "GUN", "", special: true);
        Assert.Equal((special.Id, null), (Chosen(arena, "SKILL_TYPE"), Chosen(arena, "SKILL_TYPE_HANDS")));
    }

    // ---- choosing a skill ----

    [Fact]
    public void ASkillThatTargetsNoActionEndsAtOnceAndSpendsNothing()
    {
        var (arena, _) = Open(None);
        var (revision, time, mana) = (arena.Battle.Revision, arena.Soldier.TimeUnits, arena.Soldier.Mana);
        Assert.Null(Choose(arena, "SKILL_NONE"));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_NONE", null, -1, false), Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((revision, time, mana), (arena.Battle.Revision, arena.Soldier.TimeUnits, arena.Soldier.Mana));
    }

    [Fact]
    public void ASkillThatTargetsAShotChoosesItAndPaysNothingUntilTheAttack()
    {
        var (arena, gun) = Open(Aim);
        Assert.Null(Choose(arena, "SKILL_AIM"));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_AIM", BattleAimKind.AimedShot, gun.Id, false), Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal(100, arena.Soldier.TimeUnits);
    }

    [Fact]
    public void ASkillRefusedForItsActionItsWeaponOrItsCostChangesNothing()
    {
        var (arena, gun) = Open("  - type: SKILL_TURN\n    targetMode: 1\n    costUse: {time: 7}\n  - type: SKILL_MELEE\n    targetMode: 10\n    battleType: 3\n    costUse: {time: 7}\n" + Aim + HitSkill);
        // A turn skill with no weapon to choose is refused as any other action with no item.
        AssertUnchangedRefusal(arena, "SKILL_TURN", "battle.attack-refused", "STR_SKILL_NEEDS_ITEM");
        AssertUnchangedRefusal(arena, "SKILL_MELEE", "battle.attack-refused", "STR_SKILL_NEEDS_ITEM");
        // A hit the soldier cannot pay stops in handleAction's BA_HIT branch (a shot goes on to targeting: see the tests of the choice with no aim).
        arena.Soldier.TimeUnits = 6;
        AssertUnchangedRefusal(arena, "SKILL_HIT", "battle.attack-refused", "STR_NOT_ENOUGH_TIME_UNITS");
        Assert.Equal(gun.Id, Chosen(arena, "SKILL_AIM"));
    }

    [Fact]
    public void APrimingSkillPrimesItsWeaponWithTheFuseTheClientsActionHeldAndPaysTheSkillsCost()
    {
        // handleNonTargetAction: the skill's cost and the value the action last held, with no check of the weapon's own offers (the gun has no fuse and no prime cost).
        var (arena, gun) = Open(Prime + Unprime + Aim);
        Assert.Equal([BattleAimKind.Prime, BattleAimKind.Unprime, BattleAimKind.AimedShot], arena.Battle.SkillMenu(Player, arena.Soldier.Id)!.Items.Select(static item => item.Kind));
        Assert.Null(Choose(arena, "SKILL_PRIME", fuse: 5));
        Assert.Equal([new SkillUsed(arena.Soldier.Id, "SKILL_PRIME", null, -1, false), new ItemPrimed(arena.Soldier.Id, gun.Id, 5)], arena.Battle.Events.Drain());
        Assert.Equal((5, 93), (gun.FuseTimer, arena.Soldier.TimeUnits));
        // A fresh action holds 0: the item is primed for this turn's end.
        Assert.Null(Choose(arena, "SKILL_PRIME"));
        Assert.Equal((0, 86), (gun.FuseTimer, arena.Soldier.TimeUnits));
        arena.Battle.Events.Drain();
        // The unprime clears it and ignores the value.
        Assert.Null(Choose(arena, "SKILL_UNPRIME", fuse: 9));
        Assert.Equal([new SkillUsed(arena.Soldier.Id, "SKILL_UNPRIME", null, -1, false), new ItemUnprimed(arena.Soldier.Id, gun.Id)], arena.Battle.Events.Drain());
        Assert.Equal((-1, 79), (gun.FuseTimer, arena.Soldier.TimeUnits));
    }

    [Fact]
    public void APrimingSkillWithACancelledValueDoesNothingAndOneThatCannotPayOrHasAnInvalidValueIsRefusedBeforeAnyChange()
    {
        var (arena, gun) = Open(Prime + Aim);
        // value -1 (the prime grenade menu was cancelled): nothing is primed or paid.
        Assert.Null(Choose(arena, "SKILL_PRIME", fuse: -1));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_PRIME", null, -1, false), Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((-1, 100), (gun.FuseTimer, arena.Soldier.TimeUnits));
        AssertUnchangedRefusal(arena, "SKILL_PRIME", "battle.prime-turns-invalid", fuse: 64);
        arena.Soldier.TimeUnits = 6;
        AssertUnchangedRefusal(arena, "SKILL_PRIME", "battle.attack-refused", "STR_NOT_ENOUGH_TIME_UNITS");
        Assert.Equal(-1, gun.FuseTimer);
    }

    [Fact]
    public void APrimingSkillThatAScriptPaidForPaysAgainAsTheClickDoesAndAShortfallAfterItIsTheEventsMessage()
    {
        var (arena, gun) = Open(Prime);
        arena.Battle.Hooks = new SkillHook { Change = static values => values with { SpendCost = true } };
        Assert.Null(Choose(arena, "SKILL_PRIME", fuse: 3));
        Assert.Equal([new SkillUsed(arena.Soldier.Id, "SKILL_PRIME", null, -1, true), new ItemPrimed(arena.Soldier.Id, gun.Id, 3)], arena.Battle.Events.Drain());
        Assert.Equal((3, 86), (gun.FuseTimer, arena.Soldier.TimeUnits));
        // The 7 time units pass the check, the script's payment leaves 0: the skill's own payment cannot be made again and the hook's message is the answer.
        arena.Soldier.TimeUnits = 7;
        gun.FuseTimer = -1;
        Assert.Null(Choose(arena, "SKILL_PRIME", fuse: 3));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_PRIME", null, -1, true, "STR_NOT_ENOUGH_TIME_UNITS"), Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((-1, 0), (gun.FuseTimer, arena.Soldier.TimeUnits));
    }

    [Fact]
    public void APrimingSkillWhoseScriptPaidWhileTheSoldierWasShortShowsTheChecksMessageAndPrimesNothingEvenForACancelledValue()
    {
        // TileEngine::skillUse set the result (no time units); the script paid; handleNonTargetAction shows the result and does nothing else, whatever the action's value is.
        var (arena, gun) = Open(Prime);
        arena.Battle.Hooks = new SkillHook { Change = static values => values with { SpendCost = true } };
        arena.Soldier.TimeUnits = 6;
        Assert.Null(Choose(arena, "SKILL_PRIME", fuse: -1));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_PRIME", null, -1, true, "STR_NOT_ENOUGH_TIME_UNITS"), Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal(-1, gun.FuseTimer);
        arena.Soldier.TimeUnits = 6;
        Assert.Null(Choose(arena, "SKILL_PRIME", fuse: 3));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_PRIME", null, -1, true, "STR_NOT_ENOUGH_TIME_UNITS"), Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal(-1, gun.FuseTimer);
    }

    [Fact]
    public void APrimingSkillOfAFlareInTheHandLightsTheUnitsTileAndTheUnprimeDarkensItAgain()
    {
        // handleNonTargetAction: calculateLighting(LL_UNITS) after the fuse is set; a flare glows by its power once its fuse runs (getGlow), and only a hand's weapon lights the unit.
        const string skills = "  - type: SKILL_FLARE\n    targetMode: 4\n    battleType: 10\n    costUse: {time: 7}\n  - type: SKILL_FLARE_OFF\n    targetMode: 5\n    battleType: 10\n    costUse: {time: 7}\n";
        var (arena, _) = Open(skills, shade: 15);
        var flare = Carry(arena, "FLARE_SET", "STR_LEFT_HAND");
        arena.Battle.Field.CalculateLighting(BattleLightLayer.Ambient, null, 0, true);
        var at = arena.Soldier.RequiredPosition;
        var dark = arena.Battle.Field.TileShade(at);
        Assert.True(dark > 8);
        Assert.Null(Choose(arena, "SKILL_FLARE", fuse: 3));
        Assert.Equal(3, flare.FuseTimer);
        Assert.Equal(dark - 8, arena.Battle.Field.TileShade(at));
        Assert.Null(Choose(arena, "SKILL_FLARE_OFF"));
        Assert.Equal((-1, dark), (flare.FuseTimer, arena.Battle.Field.TileShade(at)));
    }

    [Fact]
    public void APrimingSkillThatFindsItsWeaponInTheBackpackPrimesItWithoutLightingTheUnit()
    {
        var (arena, _) = Open("  - type: SKILL_FLARE\n    targetMode: 4\n    battleType: 10\n    checkHandsOnly2: false\n    costUse: {time: 7}\n", shade: 15);
        var flare = Carry(arena, "FLARE_SET", "STR_BACK_PACK");
        arena.Battle.Field.CalculateLighting(BattleLightLayer.Ambient, null, 0, true);
        var at = arena.Soldier.RequiredPosition;
        var dark = arena.Battle.Field.TileShade(at);
        Assert.Null(Choose(arena, "SKILL_FLARE", fuse: 4));
        Assert.Equal([new SkillUsed(arena.Soldier.Id, "SKILL_FLARE", null, -1, false), new ItemPrimed(arena.Soldier.Id, flare.Id, 4)], arena.Battle.Events.Drain());
        Assert.Equal((4, dark), (flare.FuseTimer, arena.Battle.Field.TileShade(at)));
    }

    [Fact]
    public void ASkillWhoseModeIsTurnWalkKneelRethinkOrCloseQuartersIsChosenAsAnAimAndTheMenuListsIt()
    {
        var (arena, gun) = Open(Modes);
        var menu = arena.Battle.SkillMenu(Player, arena.Soldier.Id)!;
        Assert.Equal([BattleAimKind.Turn, BattleAimKind.Walk, BattleAimKind.Kneel, BattleAimKind.Rethink, BattleAimKind.CloseQuarters], menu.Items.Select(static item => item.Kind));
        foreach (var (skill, kind) in new[] { ("SKILL_TURN", BattleAimKind.Turn), ("SKILL_WALK", BattleAimKind.Walk), ("SKILL_KNEEL", BattleAimKind.Kneel), ("SKILL_RETHINK", BattleAimKind.Rethink), ("SKILL_CQB", BattleAimKind.CloseQuarters) })
        {
            Assert.Null(Choose(arena, skill));
            // handleAction's research and use checks ran, the cost is not paid by the choice.
            Assert.Equal(new SkillUsed(arena.Soldier.Id, skill, kind, gun.Id, false), Assert.Single(arena.Battle.Events.Drain()));
        }
        Assert.Equal(100, arena.Soldier.TimeUnits);
    }

    private static CampaignReason? SkillClick(Arena arena, string skill, BattleAimKind kind, BattleItem weapon, BattlePosition target) =>
        arena.Battle.SkillAttack(arena.Soldier.Id, skill, kind, weapon.Id, () => arena.Battle.SkillTargetAction(arena.Soldier.Id, weapon.Id, kind, target));

    [Fact]
    public void TheClickOfATurnSkillTurnsTheUnitAtTheUsualCostAndLeavesTheSkillsCostUnpaid()
    {
        var (arena, gun) = Open(Modes);
        var north = arena.Soldier.RequiredPosition with { Y = arena.Soldier.RequiredPosition.Y - 3 };
        Assert.Equal(2, arena.Soldier.Direction);
        Assert.Null(SkillClick(arena, "SKILL_TURN", BattleAimKind.Turn, gun, north));
        var turned = Assert.Single(arena.Battle.Events.Drain().OfType<UnitTurned>());
        Assert.Equal((0, 2, 2), (turned.Direction, turned.Eighths, turned.TimeUnitsSpent));
        // The reference's projectile state stops at once for these modes: the skill's 7 time units are not paid.
        Assert.Equal((0, 98), (arena.Soldier.Direction, arena.Soldier.TimeUnits));
        // Each of the modes takes the same click.
        arena.Soldier.Direction = 2;
        foreach (var (skill, kind) in new[] { ("SKILL_WALK", BattleAimKind.Walk), ("SKILL_KNEEL", BattleAimKind.Kneel), ("SKILL_RETHINK", BattleAimKind.Rethink), ("SKILL_CQB", BattleAimKind.CloseQuarters) })
        {
            Assert.Null(SkillClick(arena, skill, kind, gun, north));
            Assert.Equal(0, arena.Soldier.Direction);
            arena.Battle.Events.Drain();
            arena.Soldier.Direction = 2;
        }
        Assert.Equal(90, arena.Soldier.TimeUnits);
    }

    [Fact]
    public void ATurretUnitsSkillClickTurnsOnlyItsTurretForOneTimeUnitAnEighth()
    {
        var (arena, gun) = Open(Modes);
        arena.Soldier.TurretType = 2;
        var north = arena.Soldier.RequiredPosition with { Y = arena.Soldier.RequiredPosition.Y - 3 };
        Assert.Null(SkillClick(arena, "SKILL_TURN", BattleAimKind.Turn, gun, north));
        Assert.Equal((2, 0, 98), (arena.Soldier.Direction, arena.Soldier.DirectionTurret, arena.Soldier.TimeUnits));
    }

    [Fact]
    public void ASkillClickThatCannotPayTheSkillAfterTheTurnStopsWithTheMessageAndOneThatChangedNothingIsRefused()
    {
        var (arena, gun) = Open(Modes);
        var north = arena.Soldier.RequiredPosition with { Y = arena.Soldier.RequiredPosition.Y - 3 };
        // The choice could pay 7; the turn's 2 leave 5: ProjectileFlyBState's haveTU finds the shortfall after the turn.
        arena.Soldier.TimeUnits = 7;
        Assert.Null(SkillClick(arena, "SKILL_TURN", BattleAimKind.Turn, gun, north));
        var events = arena.Battle.Events.Drain();
        Assert.IsType<UnitTurned>(events[0]);
        Assert.Equal(new UnitAttackStopped(arena.Soldier.Id, gun.Id, BattleAimKind.Turn, "STR_NOT_ENOUGH_TIME_UNITS"), events[1]);
        Assert.Equal((0, 5), (arena.Soldier.Direction, arena.Soldier.TimeUnits));
        // Facing the tile already, with the cost payable: nothing happens, which is no action; unpayable: the message is the refusal.
        arena.Soldier.TimeUnits = 100;
        var revision = arena.Battle.Revision;
        Assert.Equal("battle.attack-not-performed", SkillClick(arena, "SKILL_TURN", BattleAimKind.Turn, gun, north)!.Code);
        arena.Soldier.TimeUnits = 6;
        Assert.Equal(("battle.attack-refused", "STR_NOT_ENOUGH_TIME_UNITS"), (SkillClick(arena, "SKILL_TURN", BattleAimKind.Turn, gun, north)!.Code, SkillClick(arena, "SKILL_TURN", BattleAimKind.Turn, gun, north)!.TextKey));
        Assert.Equal((revision, 6), (arena.Battle.Revision, arena.Soldier.TimeUnits));
        Assert.Empty(arena.Battle.Events.Drain());
    }

    [Fact]
    public void ASkillClickWhoseTurnCannotBePaidIsRefusedAndTheBattleGoesOn()
    {
        // The turn starts (STATUS_TURNING) and is taken back before the click is refused: the guard must not read that as a change.
        var (arena, gun) = Open(Modes);
        var runtime = RuntimeOf(arena);
        var north = arena.Soldier.RequiredPosition with { Y = arena.Soldier.RequiredPosition.Y - 3 };
        arena.Soldier.TimeUnits = 0;
        var before = (arena.Battle.Changes, arena.Soldier.Direction, arena.Soldier.Status);
        var refused = Assert.IsType<CampaignActionBlocked>(Assert.Single(runtime.Execute(
            new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.Turn, Target: north, Skill: "SKILL_TURN")).Events));
        Assert.Null(runtime.Fault);
        Assert.Equal("battle.attack-refused", refused.Code);
        Assert.Equal(before, (arena.Battle.Changes, arena.Soldier.Direction, arena.Soldier.Status));
    }

    [Fact]
    public void ASkillClickIsRefusedForADifferentActionNoSkillOrATileOffTheMapAndTheHostWiresTheCommands()
    {
        var (arena, gun) = Open(Modes);
        var north = arena.Soldier.RequiredPosition with { Y = arena.Soldier.RequiredPosition.Y - 3 };
        Assert.Equal("battle.skill-action-mismatch", SkillClick(arena, "SKILL_TURN", BattleAimKind.Walk, gun, north)!.Code);
        Assert.Equal("battle.skill-not-offered", arena.Battle.SkillTargetAction(arena.Soldier.Id, gun.Id, BattleAimKind.Turn, north)!.Code);
        Assert.Equal("battle.attack-target-outside", SkillClick(arena, "SKILL_TURN", BattleAimKind.Turn, gun, new BattlePosition(-1, 0, 0))!.Code);
        Assert.Equal(2, arena.Soldier.Direction);
        var runtime = RuntimeOf(arena);
        Assert.Equal("battle.skill-not-offered", Refusal(runtime.Execute(new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.Turn, Target: north))));
        var chosen = runtime.Execute(new UseSkill(arena.Soldier.Id, "SKILL_TURN"));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_TURN", BattleAimKind.Turn, gun.Id, false), Assert.Single(chosen.Events));
        var click = runtime.Execute(new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.Turn, Target: north, Skill: "SKILL_TURN"));
        Assert.IsType<UnitTurned>(Assert.Single(Actions(click.Events)));
        Assert.Equal(0, arena.Soldier.Direction);
    }

    [Fact]
    public void APrimingSkillsValueTravelsInTheHostsCommand()
    {
        var (arena, gun) = Open(Prime);
        var runtime = RuntimeOf(arena);
        Assert.Equal([new SkillUsed(arena.Soldier.Id, "SKILL_PRIME", null, -1, false), new ItemPrimed(arena.Soldier.Id, gun.Id, 7)], Actions(runtime.Execute(new UseSkill(arena.Soldier.Id, "SKILL_PRIME", 7)).Events));
        Assert.Equal(7, gun.FuseTimer);
        Assert.Equal("battle.prime-turns-invalid", Refusal(runtime.Execute(new UseSkill(arena.Soldier.Id, "SKILL_PRIME", -2))));
    }

    [Fact]
    public void ASkillThatThrowsAGrenadeArmsItInstantlyAndTheThrowPaysTheSkillsCost()
    {
        var (arena, gun) = Open("  - type: SKILL_THROW\n    targetMode: 6\n    battleType: 4\n    costUse: {time: 9}\n");
        arena.Battle.RemoveItem(gun);
        var grenade = Carry(arena, "GRENADE", "STR_LEFT_HAND");
        Assert.Null(Choose(arena, "SKILL_THROW"));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_THROW", BattleAimKind.Throw, grenade.Id, false), Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((0, true), (grenade.FuseTimer, grenade.FuseEnabled));
        Assert.Null(arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_THROW", BattleAimKind.Throw, grenade.Id, () => arena.Battle.ThrowAction(arena.Soldier.Id, grenade.Id, new BattlePosition(13, 10, 0), false)));
        Assert.Equal(91, arena.Soldier.TimeUnits);
    }

    [Fact]
    public void ASkillThatUsesAScannerPaysTheSkillsCostForTheBlips()
    {
        var (arena, gun) = Open("  - type: SKILL_SCAN\n    targetMode: 11\n    battleType: 7\n    costUse: {time: 6}\n");
        arena.Battle.RemoveItem(gun);
        var scanner = Carry(arena, "SCAN", "STR_RIGHT_HAND");
        Assert.Null(Choose(arena, "SKILL_SCAN"));
        var events = arena.Battle.Events.Drain();
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_SCAN", null, -1, false), events[0]);
        Assert.Equal((scanner.Id, 94), (Assert.IsType<ItemScanned>(events[1]).ItemId, arena.Soldier.TimeUnits));
    }

    internal static BattleItem CarryKit(Arena arena, string type)
    {
        var kit = Carry(arena, type, "STR_RIGHT_HAND");
        (kit.HealQuantity, kit.StimulantQuantity, kit.PainKillerQuantity) = (3, 2, 2);
        return kit;
    }

    [Fact]
    public void ASkillThatUsesANormalMedikitOpensItsScreenAndEveryUsePaysTheSkillsCostWhicheverWayItWasChosen()
    {
        var (arena, gun) = Open("  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n");
        arena.Battle.RemoveItem(gun);
        var kit = CarryKit(arena, "MED");
        Assert.Null(Choose(arena, "SKILL_MED"));
        var events = arena.Battle.Events.Drain();
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_MED", null, -1, false), events[0]);
        Assert.IsType<MedikitOpened>(Assert.Single(events.Skip(1)));
        Assert.Equal(100, arena.Soldier.TimeUnits);
        // The button of the open screen pays the skill's cost (the medikit's own is 9).
        Assert.Null(arena.Battle.MedikitAction(BattleResearchGate.Everything, arena.Soldier.Id, kit.Id, BattleMedikitAction.Stimulant, 0));
        Assert.Equal(94, arena.Soldier.TimeUnits);
        Assert.Null(arena.Battle.MedikitAction(BattleResearchGate.Everything, arena.Soldier.Id, kit.Id, BattleMedikitAction.Stimulant, 0));
        Assert.Equal(88, arena.Soldier.TimeUnits);

        // The attack command that names the skill opens the same screen with no choice before it; a screen the plain use line opened pays the medikit's.
        var (named, namedGun) = Open("  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n");
        named.Battle.RemoveItem(namedGun);
        var namedKit = CarryKit(named, "MED");
        Assert.Null(named.Battle.SkillAttack(named.Soldier.Id, "SKILL_MED", BattleAimKind.Use, namedKit.Id, () => named.Battle.UseItemAction(BattleResearchGate.Everything, named.Soldier.Id, namedKit.Id, default)));
        Assert.Null(named.Battle.MedikitAction(BattleResearchGate.Everything, named.Soldier.Id, namedKit.Id, BattleMedikitAction.Stimulant, 0));
        Assert.Equal(94, named.Soldier.TimeUnits);
        var (plain, plainGun) = Open("  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n");
        plain.Battle.RemoveItem(plainGun);
        var plainKit = CarryKit(plain, "MED");
        Assert.Null(plain.Battle.UseItemAction(BattleResearchGate.Everything, plain.Soldier.Id, plainKit.Id, default));
        Assert.Null(plain.Battle.MedikitAction(BattleResearchGate.Everything, plain.Soldier.Id, plainKit.Id, BattleMedikitAction.Stimulant, 0));
        Assert.Equal(91, plain.Soldier.TimeUnits);
    }

    // A big unit's position is its north-west tile, two tiles from who stands to its east or south; a big user strikes from each of its tiles.
    [Theory]
    [InlineData(1, 2, 8, 10, 6)]
    [InlineData(1, 2, 10, 8, 0)]
    [InlineData(1, 2, 11, 10, 2)]
    [InlineData(2, 1, 12, 10, 2)]
    [InlineData(2, 1, 10, 12, 4)]
    [InlineData(2, 1, 12, 12, 3)]
    [InlineData(2, 1, 9, 10, 6)]
    [InlineData(2, 1, 10, 9, 0)]
    [InlineData(2, 2, 12, 10, 2)]
    [InlineData(2, 2, 10, 12, 4)]
    [InlineData(2, 2, 8, 10, 6)]
    [InlineData(2, 2, 10, 8, 0)]
    public void ASkillsMedikitScreenAnswersOnEverySideOfABigUnit(int userSize, int targetSize, int x, int y, int direction)
    {
        var (arena, gun) = Open("  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n", big: targetSize == 2);
        arena.Battle.RemoveItem(gun);
        if (userSize == 2) BattleItemUseTests.MakeBig(arena);
        arena.Stand(arena.Alien, x, y, 2);
        arena.Stand(arena.Soldier, 10, 10, direction);
        var kit = Carry(arena, "MEDI", "STR_BACK_PACK");
        kit.StimulantQuantity = 2;
        Assert.Null(Choose(arena, "SKILL_MED"));
        Assert.Equal((targetSize, arena.Alien.Id), (arena.Alien.ArmorSize, arena.Battle.Events.Drain().OfType<MedikitOpened>().Single().TargetUnitId));
        Assert.Null(arena.Battle.MedikitAction(BattleResearchGate.Everything, arena.Soldier.Id, kit.Id, BattleMedikitAction.Stimulant, 0));
        Assert.Equal((94, 1), (arena.Soldier.TimeUnits, kit.StimulantQuantity));
    }

    [Fact]
    public void ASkillsMedikitScreenOnAKitInThePackAnswersEveryButtonAtTheSkillsCostAndAPlainUseOfThePackKitIsRefused()
    {
        var (arena, gun) = Open("  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n");
        arena.Battle.RemoveItem(gun);
        var kit = Carry(arena, "MED", "STR_BACK_PACK");
        (kit.HealQuantity, kit.StimulantQuantity, kit.PainKillerQuantity) = (3, 2, 2);
        Assert.Null(Choose(arena, "SKILL_MED"));
        Assert.IsType<MedikitOpened>(arena.Battle.Events.Drain()[1]);
        Assert.Null(arena.Battle.MedikitAction(BattleResearchGate.Everything, arena.Soldier.Id, kit.Id, BattleMedikitAction.Stimulant, 0));
        Assert.Equal(94, arena.Soldier.TimeUnits);
        Assert.Null(arena.Battle.MedikitAction(BattleResearchGate.Everything, arena.Soldier.Id, kit.Id, BattleMedikitAction.PainKiller, 0));
        Assert.Equal(88, arena.Soldier.TimeUnits);
        // No screen is open for a plain command: a kit outside the hands is no weapon.
        var (plain, plainGun) = Open("  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n");
        plain.Battle.RemoveItem(plainGun);
        var plainKit = Carry(plain, "MED", "STR_BACK_PACK");
        Assert.NotNull(plain.Battle.MedikitAction(BattleResearchGate.Everything, plain.Soldier.Id, plainKit.Id, BattleMedikitAction.Stimulant, 0));
    }

    [Fact]
    public void ASkillThatUsesAMedikitOfTheHealTypeRunsItOnceForTheSkillsCost()
    {
        var (arena, gun) = Open("  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n");
        arena.Battle.RemoveItem(gun);
        var kit = CarryKit(arena, "MEDH");
        Assert.Null(Choose(arena, "SKILL_MED"));
        Assert.Equal((94, 2), (arena.Soldier.TimeUnits, kit.HealQuantity));
        Assert.Contains(arena.Battle.Events.Drain(), static @event => @event is MedikitUsed);
    }

    // ---- the attack a skill continues into ----

    private static CampaignReason? SkillShot(Arena arena, string skill, BattleAimKind kind, BattleItem weapon) =>
        arena.Battle.SkillAttack(arena.Soldier.Id, skill, kind, weapon.Id, () => arena.Battle.ShootAction(BattleResearchGate.Everything, arena.Soldier.Id, weapon.Id, kind, new BattlePosition(15, 10, 0), false, null));

    [Fact]
    public void ASkillsShotPaysTheSkillsCostAndNotTheWeaponsAndTheShotWithoutTheSkillPaysTheWeapons()
    {
        var (arena, gun) = Open(Aim);
        var rounds = arena.Battle.Items.First(item => item.Id == gun.AmmoSlots[0]).AmmoQuantity;
        Assert.Null(SkillShot(arena, "SKILL_AIM", BattleAimKind.AimedShot, gun));
        Assert.Equal(93, arena.Soldier.TimeUnits);
        Assert.Equal(rounds - 1, arena.Battle.Items.First(item => item.Id == gun.AmmoSlots[0]).AmmoQuantity);
        Assert.Null(arena.Battle.ShootAction(BattleResearchGate.Everything, arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, new BattlePosition(15, 10, 0), false, null));
        Assert.Equal(63, arena.Soldier.TimeUnits);
    }

    [Fact]
    public void ASkillsShotWithAWeaponInThePackFiresItAndAShotThatIsNotTheSkillsActionOrWeaponIsRefused()
    {
        var (arena, gun) = Open(Aim);
        var ammo = arena.Battle.Items.First(item => item.Id == gun.AmmoSlots[0]);
        gun.Slot = "STR_BACK_PACK";
        Assert.Equal(gun.Id, Chosen(arena, "SKILL_AIM"));
        Assert.Null(SkillShot(arena, "SKILL_AIM", BattleAimKind.AimedShot, gun));
        Assert.Equal((93, 11), (arena.Soldier.TimeUnits, ammo.AmmoQuantity));
        // Without the skill the weapon in the pack is no weapon at all.
        Assert.Equal("battle.attack-weapon-unavailable", arena.Battle.ShootAction(BattleResearchGate.Everything, arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, new BattlePosition(15, 10, 0), false, null)!.Code);
        Assert.Equal("battle.skill-action-mismatch", SkillShot(arena, "SKILL_AIM", BattleAimKind.SnapShot, gun)!.Code);
        Assert.Equal("battle.skill-weapon-mismatch", arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_AIM", BattleAimKind.AimedShot, 9999, () => null)!.Code);
        Assert.Equal("battle.skill-not-offered", arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_NOPE", BattleAimKind.AimedShot, gun.Id, () => null)!.Code);
        Assert.Equal((93, 11), (arena.Soldier.TimeUnits, ammo.AmmoQuantity));
    }

    private static readonly BattlePosition Far = new(15, 10, 0);

    [Fact]
    public void AGrenadeSkillASoldierCannotPayIsStillArmedAndItsThrowFailsAndAThrowSentWithoutTheChoiceArmsAndPutsTheFuseBackWhenRefused()
    {
        var (arena, gun) = Open("  - type: SKILL_THROW\n    targetMode: 6\n    battleType: 4\n    costUse: {time: 9}\n");
        arena.Battle.RemoveItem(gun);
        var grenade = Carry(arena, "GRENADE", "STR_LEFT_HAND");
        var fuseWhenThrown = (Timer: -2, Enabled: false);
        Func<CampaignReason?> throwIt = () => arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_THROW", BattleAimKind.Throw, grenade.Id, () =>
        {
            fuseWhenThrown = (grenade.FuseTimer, grenade.FuseEnabled);
            return arena.Battle.ThrowAction(arena.Soldier.Id, grenade.Id, new BattlePosition(13, 10, 0), false);
        });
        arena.Soldier.TimeUnits = 8;
        // TileEngine::skillUse only sets the result: the click arms the grenade and the throw that follows is the one that fails.
        Assert.Null(Choose(arena, "SKILL_THROW"));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_THROW", BattleAimKind.Throw, grenade.Id, false), Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((0, true), (grenade.FuseTimer, grenade.FuseEnabled));
        Assert.Equal(("battle.attack-refused", "STR_NOT_ENOUGH_TIME_UNITS"), (throwIt()!.Code, throwIt()!.TextKey));

        // A throw named with the skill and no choice before it arms the grenade itself (the click always does), and puts the fuse back when the throw is refused.
        (grenade.FuseTimer, grenade.FuseEnabled) = (-1, false);
        Assert.Equal("battle.attack-refused", throwIt()!.Code);
        Assert.Equal(((0, true), (-1, false)), (fuseWhenThrown, (grenade.FuseTimer, grenade.FuseEnabled)));
        // The fuse that is put back is no change of the battle: the command is refused, not stopped as one that refused after a change.
        var runtime = new BattleRuntime(arena.Battle, arena.Rules, new Oxce.TestSupport.ScriptedDraws(0), null, arena.Battle.Hooks);
        Assert.Equal("battle.attack-refused", Refusal(runtime.Guard(() => runtime.RunOnLiveBattle(_ => throwIt()))));
        Assert.Null(runtime.Fault);
        arena.Soldier.TimeUnits = 100;
        fuseWhenThrown = (-2, false);
        Assert.Null(throwIt());
        Assert.Equal((0, true, 91), (fuseWhenThrown.Timer, fuseWhenThrown.Enabled, arena.Soldier.TimeUnits));
    }

    [Fact]
    public void AGrenadeSkillChosenDuringAnAimWithTooFewTimeUnitsDoesNotArmTheGrenadeAnIntentionalDifference()
    {
        // SkillMenuState.cpp:212-215 primes the grenade at 0 even then (it would explode in the hand at the end of the turn); the port keeps it unprimed (ADR 0042).
        var (arena, gun) = Open(Aim + "  - type: SKILL_THROW\n    targetMode: 6\n    battleType: 4\n    costUse: {time: 9}\n");
        var grenade = Carry(arena, "GRENADE", "STR_LEFT_HAND");
        var before = (grenade.FuseTimer, grenade.FuseEnabled);
        arena.Soldier.TimeUnits = 8;
        Assert.Null(ChooseAiming(arena, "SKILL_THROW"));
        var used = Assert.IsType<SkillUsed>(Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((BattleAimKind.Throw, true), (used.Kind, used.TurnOnly));
        Assert.Equal(before, (grenade.FuseTimer, grenade.FuseEnabled));
        Assert.False(grenade.FuseEnabled);
    }

    [Fact]
    public void ASkillLaunchChecksTheSkillsCostAndNotTheLaunchersOwn()
    {
        const string Launcher = "accuracyAimed: 100\nwaypoints: 3";
        const string Skill = "  - type: SKILL_LAUNCH\n    targetMode: 12\n    battleType: 1\n    costUse: {time: 7}\n";
        // A launcher with no launch cost and one that costs more than the soldier has are both launched with the skill's cost.
        foreach (var (gunText, time) in new[] { (Launcher, 100), (Launcher + "\ncostAimed: {time: 30}", 20) })
        {
            var (arena, gun) = Open(Skill, gun: gunText);
            arena.Soldier.TimeUnits = time;
            Assert.Null(Choose(arena, "SKILL_LAUNCH"));
            // The choice names the launcher's waypoint limit, for an aim of a weapon that is not in a hand.
            Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_LAUNCH", BattleAimKind.Launch, gun.Id, false, "", 3, 0), Assert.Single(arena.Battle.Events.Drain()));
            Assert.Null(arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_LAUNCH", BattleAimKind.Launch, gun.Id,
                () => arena.Battle.LaunchAction(BattleResearchGate.Everything, arena.Soldier.Id, gun.Id, [Far])));
            Assert.Equal(time - 7, arena.Soldier.TimeUnits);
        }
        // A soldier who cannot pay the skill is refused whatever the launcher costs; one without ammunition is refused by the launch's check.
        var (poor, poorGun) = Open(Skill, gun: Launcher);
        poor.Soldier.TimeUnits = 6;
        AssertUnchangedRefusal(poor, "SKILL_LAUNCH", "battle.attack-refused", "STR_NOT_ENOUGH_TIME_UNITS");
        poor.Soldier.TimeUnits = 100;
        poor.Battle.Items.First(item => item.Id == poorGun.AmmoSlots[0]).AmmoQuantity = 0;
        Assert.Equal("battle.attack-refused", Choose(poor, "SKILL_LAUNCH")!.Code);
    }

    [Fact]
    public void ASkillsAttackIsNotLimitedByTheWeaponsOwnOffersButByTheSkillsCost()
    {
        const string Hit = "  - type: SKILL_HIT\n    targetMode: 10\n    battleType: 1\n    costUse: {time: 7}\n";
        // A shot of a weapon with no aimed cost, and a hit of a weapon with no melee cost.
        var (shot, gun) = Open(Aim, gun: "accuracyAimed: 100");
        Assert.Equal("battle.attack-action-not-offered", shot.Battle.ShootAction(BattleResearchGate.Everything, shot.Soldier.Id, gun.Id, BattleAimKind.AimedShot, Far, false)!.Code);
        Assert.Null(SkillShot(shot, "SKILL_AIM", BattleAimKind.AimedShot, gun));
        Assert.Equal(93, shot.Soldier.TimeUnits);
        var (hit, hitGun) = Open(Hit, distance: 1);
        Assert.Equal("battle.attack-action-not-offered", hit.Battle.MeleeAttackAction(BattleResearchGate.Everything, hit.Soldier.Id, hitGun.Id, false)!.Code);
        Assert.Null(hit.Battle.SkillAttack(hit.Soldier.Id, "SKILL_HIT", BattleAimKind.Hit, hitGun.Id, () => hit.Battle.MeleeAttackAction(BattleResearchGate.Everything, hit.Soldier.Id, hitGun.Id, false)));
        Assert.Equal(93, hit.Soldier.TimeUnits);
        // A throw of an item with no throw cost.
        var (thrown, thrownGun) = Open("  - type: SKILL_THROW\n    targetMode: 6\n    battleType: 1\n    costUse: {time: 9}\n", gun: Rifle + "\nfixedWeapon: true");
        Assert.Equal("battle.attack-action-not-offered", thrown.Battle.ThrowAction(thrown.Soldier.Id, thrownGun.Id, new BattlePosition(13, 10, 0), false)!.Code);
        Assert.Null(thrown.Battle.SkillAttack(thrown.Soldier.Id, "SKILL_THROW", BattleAimKind.Throw, thrownGun.Id,
            () => thrown.Battle.ThrowAction(thrown.Soldier.Id, thrownGun.Id, new BattlePosition(13, 10, 0), false)));
        Assert.Equal(91, thrown.Soldier.TimeUnits);
    }

    [Fact]
    public void ASkillContinuesIntoAPsiAttackWithAnAmpThatHasNoCostForItAndPaysTheSkillsCost()
    {
        var (arena, gun) = Open("  - type: SKILL_PANIC\n    targetMode: 14\n    battleType: 9\n    costUse: {time: 7}\n");
        arena.Battle.RemoveItem(gun);
        arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 100 };
        var amp = Carry(arena, "AMP", "STR_RIGHT_HAND");
        Func<CampaignReason?> panic = () => arena.Battle.PsiAttackAction(BattleResearchGate.Everything, arena.Soldier.Id, amp.Id, BattleAimKind.Panic, Far);
        Assert.Equal("battle.attack-action-not-offered", panic()!.Code);
        Assert.Null(Choose(arena, "SKILL_PANIC"));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_PANIC", BattleAimKind.Panic, amp.Id, false), Assert.Single(arena.Battle.Events.Drain()));
        Assert.Null(arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_PANIC", BattleAimKind.Panic, amp.Id, panic));
        Assert.Equal(93, arena.Soldier.TimeUnits);
        Assert.Contains(arena.Battle.Events.Drain(), static @event => @event is UnitPsiAttacked);
    }

    [Fact]
    public void ASkillThatCostsOnlyManaPaysItForAShotAndIsNotRefusedForHavingNoTimeCost()
    {
        var (arena, gun) = Open("  - type: SKILL_MANA\n    targetMode: 9\n    battleType: 1\n    costUse: {mana: 4}\n    flatUse: {mana: true}\n");
        arena.Soldier.Mana = 10;
        Assert.Null(SkillShot(arena, "SKILL_MANA", BattleAimKind.AimedShot, gun));
        Assert.Equal((100, 6), (arena.Soldier.TimeUnits, arena.Soldier.Mana));
        arena.Soldier.Mana = 3;
        Assert.Equal(("battle.attack-refused", "STR_NOT_ENOUGH_MANA"), (SkillShot(arena, "SKILL_MANA", BattleAimKind.AimedShot, gun)!.Code, SkillShot(arena, "SKILL_MANA", BattleAimKind.AimedShot, gun)!.TextKey));
    }

    [Fact]
    public void AnUnresearchedWeaponStopsTheChoiceUnlessAScriptPaidAndAScriptThatPaidAnswersWhatStoppedItInTheEvent()
    {
        var (arena, _) = Open(Aim, gun: Rifle + "\nrequires: [STR_ALIEN_ALLOYS]");
        var locked = new BattleResearchGate(static _ => false, false);
        var (revision, time) = (arena.Battle.Revision, arena.Soldier.TimeUnits);
        var refusal = arena.Battle.UseSkillAction(locked, arena.Soldier.Id, "SKILL_AIM");
        Assert.Equal(("battle.attack-refused", "STR_UNABLE_TO_USE_ALIEN_ARTIFACT_UNTIL_RESEARCHED"), (refusal!.Code, refusal.TextKey));
        Assert.Equal((revision, time), (arena.Battle.Revision, arena.Soldier.TimeUnits));
        Assert.Empty(arena.Battle.Events.Drain());
        arena.Battle.Hooks = new SkillHook { Change = static values => values with { SpendCost = true } };
        Assert.Null(arena.Battle.UseSkillAction(locked, arena.Soldier.Id, "SKILL_AIM"));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_AIM", null, -1, true, "STR_UNABLE_TO_USE_ALIEN_ARTIFACT_UNTIL_RESEARCHED"), Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal(93, arena.Soldier.TimeUnits);
    }

    [Fact]
    public void ASkillWithNoWeaponThatAScriptPaidForEndsWithTheNeedsItemMessageInTheEvent()
    {
        var (arena, _) = Open("  - type: SKILL_MELEE\n    targetMode: 10\n    battleType: 3\n    costUse: {time: 7}\n");
        arena.Battle.Hooks = new SkillHook { Change = static values => values with { SpendCost = true } };
        Assert.Null(Choose(arena, "SKILL_MELEE"));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_MELEE", null, -1, true, "STR_SKILL_NEEDS_ITEM"), Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal(93, arena.Soldier.TimeUnits);
    }

    [Fact]
    public void TheHostRunsTheSkillsCommandsAndAnAttackThatNamesTheSkillPaysItsCost()
    {
        var (arena, gun) = Open(Aim);
        var runtime = RuntimeOf(arena);
        var chosen = runtime.Execute(new UseSkill(arena.Soldier.Id, "SKILL_AIM"));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_AIM", BattleAimKind.AimedShot, gun.Id, false), Assert.Single(chosen.Events));
        var shot = runtime.Execute(new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, Target: Far, Skill: "SKILL_AIM"));
        Assert.IsType<UnitFired>(shot.Events[0]);
        Assert.Equal(93, arena.Soldier.TimeUnits);
        Assert.Equal("battle.skill-not-offered", Refusal(runtime.Execute(new UseSkill(arena.Soldier.Id, "SKILL_NOPE"))));
        Assert.Equal("battle.skill-not-offered", Refusal(runtime.Execute(new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, Target: Far, Skill: "SKILL_NOPE"))));
        Assert.Equal("battle.skill-weapon-mismatch", Refusal(runtime.Execute(new Attack(arena.Soldier.Id, 9999, BattleAimKind.AimedShot, Target: Far, Skill: "SKILL_AIM"))));
    }

    // ---- the skillUseUnit hook and its gate ----

    [Fact]
    public void TheSkillUseHookGetsTheActionTheWeaponAndWhetherTheSoldierCanPayAndItsValuesDecideTheCostAndTheContinuation()
    {
        var (arena, gun) = Open(Aim);
        var hook = new SkillHook();
        arena.Battle.Hooks = hook;
        Assert.Null(Choose(arena, "SKILL_AIM"));
        Assert.Equal(("SKILL_AIM", BattleActionType.AimedShot, true, (int?)gun.Id), Assert.Single(hook.Seen));
        arena.Battle.Events.Drain();

        // The script pays the cost and goes on: the shot is still chosen, and the attack pays again.
        hook.Change = static values => values with { SpendCost = true };
        Assert.Null(Choose(arena, "SKILL_AIM"));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_AIM", BattleAimKind.AimedShot, gun.Id, true), Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal(93, arena.Soldier.TimeUnits);

        // The script pays and stops the action: the choice ends there.
        hook.Change = static values => new BattleSkillUseValues(false, true);
        Assert.Null(Choose(arena, "SKILL_AIM"));
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_AIM", null, -1, true), Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal(86, arena.Soldier.TimeUnits);

        // A soldier who cannot pay: the hook is told so, and a script that pays anyway is obeyed (the time units go below zero, as the reference's spendCost does).
        arena.Soldier.TimeUnits = 3;
        Assert.Null(Choose(arena, "SKILL_AIM"));
        Assert.Equal((false, -4), (hook.Seen[^1].HaveTimeUnits, arena.Soldier.TimeUnits));
        arena.Battle.Events.Drain();
        hook.Change = static values => values with { ContinueAction = false };
        AssertUnchangedRefusal(arena, "SKILL_AIM", "battle.attack-refused", "STR_NOT_ENOUGH_TIME_UNITS");
    }

    // ---- the skillUseUnit script (Phase 7 branch 8 S7) ----

    private const string SkillReturn = " return continue_action spend_tu;";

    private static string Scripted(string body) => Aim + "    scripts:\n      skillUseUnit: |\n        " + body + "\n";

    private static string SkillEvent(string body, int offset = 1) =>
        "\nextended:\n  scripts:\n    skillUseUnit:\n      - new: global-skillUseUnit\n        offset: " + offset + "\n        code: |\n          " + body + "\n";

    /// <summary>What choosing the aim does with the hook that changes nothing, the script, or the hook of <paramref name="change"/>: the answer, the events and the time units left.</summary>
    private static (string Code, List<ICampaignEvent> Events, int TimeUnits) Chosen(string skills, string extra = "", Func<BattleSkillUseValues, BattleSkillUseValues>? change = null, int timeUnits = 100, string unlisted = "", string skill = "SKILL_AIM")
    {
        var (arena, _) = Open(skills, extra, unlisted: unlisted);
        if (change is not null) arena.Battle.Hooks = new SkillHook { Change = change };
        arena.Soldier.TimeUnits = timeUnits;
        var refusal = Choose(arena, skill);
        return (refusal is null ? "" : refusal.Code + ":" + refusal.TextKey, arena.Battle.Events.Drain().ToList(), arena.Soldier.TimeUnits);
    }

    [Fact]
    public void ASkillScriptDecidesTheContinuationAndTheCostAsTheHookDoes()
    {
        Assert.IsType<DefaultBattleHooks>(Open(Aim).Arena.Battle.Hooks);
        Assert.IsType<BattleScriptHooks>(Open(Scripted("return continue_action spend_tu;")).Arena.Battle.Hooks);
        // Each of the four outcomes of the two outputs, and a soldier who cannot pay, equals the hook that returns the same values.
        foreach (var (statement, change) in new (string, Func<BattleSkillUseValues, BattleSkillUseValues>)[]
        {
            ("", static values => values),
            ("set spend_tu 1;", static values => values with { SpendCost = true }),
            ("set continue_action 0; set spend_tu 1;", static values => new BattleSkillUseValues(false, true)),
            ("set continue_action 0;", static values => values with { ContinueAction = false }),
        })
            foreach (var timeUnits in new[] { 100, 3 })
            {
                var scripted = Chosen(Scripted(statement + SkillReturn), timeUnits: timeUnits);
                var hooked = Chosen(Aim, change: change, timeUnits: timeUnits);
                Assert.Equal(hooked, scripted, static (left, right) => left.Code == right.Code && left.TimeUnits == right.TimeUnits && left.Events.SequenceEqual(right.Events));
            }
        // The values themselves: a script that pays and goes on leaves 93 time units and the aim chosen; one that pays and stops leaves 93 and no aim.
        Assert.Equal(93, Chosen(Scripted("set spend_tu 1;" + SkillReturn)).TimeUnits);
        var stopped = Assert.IsType<SkillUsed>(Chosen(Scripted("set continue_action 0; set spend_tu 1;" + SkillReturn)).Events.Single());
        Assert.Equal(("SKILL_AIM", null, -1, true), (stopped.SkillId, stopped.Kind, stopped.ItemId, stopped.SpentCost));
        Assert.Equal("battle.attack-refused:STR_NOT_ENOUGH_TIME_UNITS", Chosen(Scripted("set continue_action 0;" + SkillReturn), timeUnits: 3).Code);
    }

    [Fact]
    public void ASkillScriptReadsTheActorTheWeaponTheSkillTheActionAndWhetherTheSoldierCanPay()
    {
        var (arena, gun) = Open(Aim);
        var aim = (int)BattleActionType.AimedShot;
        Assert.NotEqual(0, arena.Soldier.Id);
        // continue_action starts at 1 and is cleared by each check that fails, so a script that read a wrong value leaves the aim unchosen.
        string Checks(params string[] conditions) => "var int t; var ptr RuleSkill k; " + string.Concat(conditions.Select(static condition => condition + " ")) + SkillReturn;
        var script = Checks($"actor.getId t; if neq t {arena.Soldier.Id}; set continue_action 0; end;", $"item.getId t; if neq t {gun.Id}; set continue_action 0; end;",
            "rules.getRuleSkill k \"SKILL_AIM\"; if neq k skill; set continue_action 0; end;", $"if neq battle_action {aim}; set continue_action 0; end;", "if neq have_tu 1; set continue_action 0; end;",
            "battle_game.getTurn t; if neq t 9; set continue_action 0; end;");
        var scripted = Open(Scripted(script));
        scripted.Arena.Battle.Turn = 9;
        Assert.Null(Choose(scripted.Arena, "SKILL_AIM"));
        Assert.Equal(new SkillUsed(scripted.Arena.Soldier.Id, "SKILL_AIM", BattleAimKind.AimedShot, scripted.Gun.Id, false), Assert.Single(scripted.Arena.Battle.Events.Drain()));
        // A soldier who cannot pay is told so (have_tu 0): the same script then stops the action.
        scripted.Arena.Soldier.TimeUnits = 3;
        Assert.Equal("battle.attack-refused", Choose(scripted.Arena, "SKILL_AIM")!.Code);
    }

    [Fact]
    public void ASkillScriptThatWroteTheBattleAnswersInTheEventWhereverARefusalWasLeftAsTheReferencesWritesStand()
    {
        const string Write = "actor.setEnergy 7;";
        // Too few time units for the skill, the script stops the action and pays nothing: the unit's energy stands and the command is not refused or faulted.
        var (arena, _) = Open(Scripted(Write + " set continue_action 0;" + SkillReturn));
        arena.Soldier.TimeUnits = 3;
        var result = new BattleRuntime(arena.Battle, arena.Rules, new Oxce.TestSupport.ScriptedDraws(0), null, arena.Battle.Hooks).Execute(new UseSkill(arena.Soldier.Id, "SKILL_AIM"));
        Assert.Equal("STR_NOT_ENOUGH_TIME_UNITS", Assert.IsType<SkillUsed>(Assert.Single(Actions(result.Events))).Message);
        Assert.Equal(7, arena.Soldier.Energy);
        // What the script wrote while it decided is told before the choice.
        Assert.Equal([typeof(BattleUnitsChanged), typeof(SkillUsed)], result.Events.Select(static raised => raised.GetType()));
        // The script goes on and the skill has no weapon: the same, with the result of the missing item.
        var (bare, _) = Open("  - type: SKILL_MELEE\n    targetMode: 10\n    battleType: 3\n    costUse: {time: 7}\n    scripts:\n      skillUseUnit: |\n        " + Write + SkillReturn + "\n");
        var bareResult = new BattleRuntime(bare.Battle, bare.Rules, new Oxce.TestSupport.ScriptedDraws(0), null, bare.Battle.Hooks).Execute(new UseSkill(bare.Soldier.Id, "SKILL_MELEE"));
        Assert.Equal(new SkillUsed(bare.Soldier.Id, "SKILL_MELEE", null, -1, false, "STR_SKILL_NEEDS_ITEM"), Assert.Single(Actions(bareResult.Events)));
        Assert.Equal(7, bare.Soldier.Energy);
        // The same when the command had marked the battle before the script ran, which moves the revision no further (audit BA6).
        var (marked, _) = Open(Scripted(Write + " set continue_action 0;" + SkillReturn));
        marked.Soldier.TimeUnits = 3;
        var runtime = new BattleRuntime(marked.Battle, marked.Rules, new Oxce.TestSupport.ScriptedDraws(0), null, marked.Battle.Hooks);
        var markedResult = runtime.Guard(() =>
        {
            marked.Battle.MarkChanged();
            return runtime.RunOnLiveBattle(battle => battle.UseSkillAction(battle.ResearchGate, marked.Soldier.Id, "SKILL_AIM", -1, false));
        });
        Assert.Null(runtime.Fault);
        Assert.Equal("STR_NOT_ENOUGH_TIME_UNITS", Assert.IsType<SkillUsed>(Assert.Single(Actions(markedResult.Events))).Message);

        // What the choice itself pays is told after it.
        var (paying, _) = Open(Scripted("set spend_tu 1;" + SkillReturn));
        var paid = Events(paying.Campaign.Execute(new UseSkill(paying.Soldier.Id, "SKILL_AIM")));
        Assert.IsType<SkillUsed>(paid[0]);
        Assert.Equal(93, Assert.Single(Assert.IsType<BattleUnitsChanged>(paid[1]).Units).Values!.TimeUnits);
    }

    [Fact]
    public void AScriptedBattleSavedAndLoadedChoosesASkillLikeTheNeverSavedBattle()
    {
        var (control, _) = Open(Scripted("set spend_tu 1;" + SkillReturn), SkillEvent("add spend_tu 0;" + SkillReturn));
        var restored = CampaignState.Restore(control.Campaign.Capture(), control.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleScenario.TerrainFiles(Terrain));
        var loaded = BattleScenario.Battle(restored);
        Assert.IsType<BattleScriptHooks>(loaded.Hooks);
        var reloaded = control with { Campaign = restored, Battle = loaded, Soldier = loaded.Units.Single(unit => unit.Id == control.Soldier.Id) };
        var expected = (Choose(control, "SKILL_AIM"), control.Soldier.TimeUnits, control.Battle.Events.Drain().ToList());
        Assert.Equal(93, expected.TimeUnits);
        var actual = (Choose(reloaded, "SKILL_AIM"), reloaded.Soldier.TimeUnits, reloaded.Battle.Events.Drain().ToList());
        Assert.Equal((expected.Item1, expected.TimeUnits), (actual.Item1, actual.TimeUnits));
        Assert.True(expected.Item3.SequenceEqual(actual.Item3));
    }

    [Fact]
    public void AGlobalSkillEventRunsAroundTheSkillsScriptAndForASkillWithNone()
    {
        // An event of a positive offset runs after the skill's own script, one of a negative offset before it.
        Assert.Equal(100, Chosen(Scripted("set spend_tu 1;" + SkillReturn), SkillEvent("set spend_tu 0;" + SkillReturn)).TimeUnits);
        Assert.Equal(93, Chosen(Scripted("set spend_tu 1;" + SkillReturn), SkillEvent("set spend_tu 0;" + SkillReturn, offset: -1)).TimeUnits);
        // A skill with no script of its own runs the identity between the events.
        var alone = Open(Aim, SkillEvent("set spend_tu 1;" + SkillReturn));
        Assert.IsType<BattleScriptHooks>(alone.Arena.Battle.Hooks);
        Assert.Null(Choose(alone.Arena, "SKILL_AIM"));
        Assert.Equal(93, alone.Arena.Soldier.TimeUnits);
    }

    [Fact]
    public void ASkillScriptRunsOnlyForItsOwnSkill()
    {
        // Another skill's script (listed or not) is not the aim's: the aim is chosen and pays nothing.
        var other = "  - type: SKILL_OTHER\n    targetMode: 9\n    battleType: 1\n    costUse: {time: 1}\n    scripts:\n      skillUseUnit: |\n        set spend_tu 1; return continue_action spend_tu;\n";
        Assert.Equal(100, Chosen(Aim, unlisted: other).TimeUnits);
        Assert.Equal(100, Chosen(Aim + other).TimeUnits);
        Assert.Equal(99, Chosen(Aim + other, skill: "SKILL_OTHER").TimeUnits);
    }

    private const string HitSkill = "  - type: SKILL_HIT\n    targetMode: 10\n    battleType: 1\n    costUse: {time: 7}\n";

    private static CampaignReason? ChooseAiming(Arena arena, string skill) => arena.Battle.UseSkillAction(BattleResearchGate.Everything, arena.Soldier.Id, skill, 0, aiming: true);

    [Fact]
    public void ASkillThatCouldNotPayChosenDuringAnAimLeavesTheAimOfItsKindWithTheResultWhereAHitChosenAloneIsRefused()
    {
        // TileEngine::skillUse only sets the result and SkillMenuState clears targeting only when a script stopped the action: with an aim in progress the aim goes on, its click only turning the unit.
        var (arena, gun) = Open(Aim + HitSkill, distance: 5);
        arena.Soldier.TimeUnits = 3;
        Assert.Equal("battle.attack-refused", Choose(arena, "SKILL_HIT")!.Code);
        Assert.Empty(arena.Battle.Events.Drain());
        Assert.Null(ChooseAiming(arena, "SKILL_AIM"));
        var used = Assert.IsType<SkillUsed>(Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((BattleAimKind.AimedShot, gun.Id, "STR_NOT_ENOUGH_TIME_UNITS", true, false, 3), (used.Kind, used.ItemId, used.Message, used.TurnOnly, used.NoAction, arena.Soldier.TimeUnits));
        // A hit that cannot pay is the same, with the action none (the click tests no cost, a priming skill chosen during an aim already is one that does not).
        Assert.Null(ChooseAiming(arena, "SKILL_HIT"));
        used = Assert.IsType<SkillUsed>(Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((BattleAimKind.Hit, "STR_NOT_ENOUGH_TIME_UNITS", true, true), (used.Kind, used.Message, used.TurnOnly, used.NoAction));
    }

    [Fact]
    public void AHitChosenDuringAnAimTellsWhetherOnlyTheTerrainIsInFront()
    {
        // ActionMenuState::handleAction writes the weapon's line of the hit log only for a unit.
        var (arena, _) = Open(HitSkill, gun: Rifle + "\nmeleePower: 30\nmeleeType: 3\ncostMelee: {time: 20}", extra: "\nconstants:\n  - extendedTerrainMelee: 1\n");
        arena.Put(11, 10, 0, BattleTilePart.ObjectPart, Wall);
        arena.See();
        Assert.Null(ChooseAiming(arena, "SKILL_HIT"));
        var used = Assert.IsType<SkillUsed>(Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((BattleAimKind.Hit, "", true, false, true), (used.Kind, used.Message, used.TurnOnly, used.NoAction, used.AtTerrain));
        arena.Stand(arena.Alien, 10, 11, 0);
        arena.Soldier.SetDirection(4);
        Assert.Null(ChooseAiming(arena, "SKILL_HIT"));
        used = Assert.IsType<SkillUsed>(Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal(("", true, false), (used.Message, used.TurnOnly, used.AtTerrain));
    }

    [Fact]
    public void ATurnOnlyClickIsTakenOnlyForTheAimTheRulesLeftAndAnyOtherAttackEndsIt()
    {
        var (arena, gun) = Open(Aim + HitSkill + Prime, distance: 5);
        var runtime = RuntimeOf(arena);
        var north = arena.Soldier.RequiredPosition with { Y = arena.Soldier.RequiredPosition.Y - 3 };
        Attack Click(string skill, BattleAimKind kind) => new(arena.Soldier.Id, gun.Id, kind, Target: north, Skill: skill, TurnOnly: true);
        // No choice left an aim: a client's turn-only click of a shot skill is one the reference has no state for, and so is a priming skill's click, turn-only or not.
        Assert.Equal("battle.skill-action-mismatch", Refusal(runtime.Execute(Click("SKILL_AIM", BattleAimKind.AimedShot))));
        Assert.Equal("battle.skill-action-mismatch", Refusal(runtime.Execute(Click("SKILL_PRIME", BattleAimKind.Prime))));
        Assert.Equal("battle.skill-action-mismatch", Refusal(runtime.Execute(new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.Prime, Target: north, Skill: "SKILL_PRIME"))));
        // A priming skill chosen during an aim primes nothing and is tracked like the others: its turn-only click is taken.
        var primed = Assert.IsType<SkillUsed>(Assert.Single(runtime.Execute(new UseSkill(arena.Soldier.Id, "SKILL_PRIME", Aiming: true)).Events));
        Assert.Equal((BattleAimKind.Prime, true), (primed.Kind, primed.TurnOnly));
        Assert.Contains(runtime.Execute(Click("SKILL_PRIME", BattleAimKind.Prime)).Events, static item => item is UnitTurned);
        arena.Soldier.SetDirection(2);
        arena.Soldier.TimeUnits = 3;
        Assert.IsType<SkillUsed>(Assert.Single(runtime.Execute(new UseSkill(arena.Soldier.Id, "SKILL_AIM", Aiming: true)).Events));
        // Only the aim that was left: not another skill's kind, and not once another attack has ended the aim.
        Assert.Equal("battle.skill-action-mismatch", Refusal(runtime.Execute(Click("SKILL_HIT", BattleAimKind.Hit))));
        Assert.Contains(runtime.Execute(Click("SKILL_AIM", BattleAimKind.AimedShot)).Events, static item => item is UnitTurned);
        // A weapon's own shot that ran is another action the player chose: it ends the aim.
        arena.Soldier.TimeUnits = 100;
        Assert.Contains(Events(runtime.Execute(new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, Target: north))), static item => item is UnitFired);
        Assert.Equal("battle.skill-action-mismatch", Refusal(runtime.Execute(Click("SKILL_AIM", BattleAimKind.AimedShot))));
    }

    /// <summary>Whether the soldier's turn-only aim of the aimed shot skill is still kept: its click is not refused as one the rules never offered.</summary>
    private static bool AimKept(CampaignCommandResult click) =>
        !click.Events.Any(static item => item is CampaignActionBlocked { Code: "battle.skill-action-mismatch" });

    [Fact]
    public void TheHostKeepsATurnOnlyAimByUnitUntilACommandOfThatUnitPassesItsChecksOrTheTurnEnds()
    {
        // The aim is the reference's current action, which only that player's own choices, a cancel, a selection change and requestEndTurn's cancelCurrentAction end.
        var (arena, gun) = Open(Aim + HitSkill, distance: 5);
        arena.Alien.Controller = BattleController.Human(1);
        var campaign = arena.Campaign;
        var soldier = arena.Soldier;
        var north = soldier.RequiredPosition with { Y = soldier.RequiredPosition.Y - 3 };
        var south = soldier.RequiredPosition with { Y = soldier.RequiredPosition.Y + 3 };
        var flip = false;
        CampaignCommandResult Click() => campaign.Execute(new Attack(soldier.Id, gun.Id, BattleAimKind.AimedShot, Target: (flip = !flip) ? north : south, Skill: "SKILL_AIM", TurnOnly: true));
        void Leave()
        {
            soldier.TimeUnits = 3;
            Assert.IsType<SkillUsed>(Assert.Single(campaign.Execute(new UseSkill(soldier.Id, "SKILL_AIM", Aiming: true)).Events));
        }

        Leave();
        // A refused attack and a refused choice change nothing, so the aim stays.
        Assert.NotEqual("", Refusal(campaign.Execute(new Attack(soldier.Id, gun.Id, BattleAimKind.SnapShot, Target: new BattlePosition(999, 0, 0)))));
        Assert.Equal("battle.skill-not-offered", Refusal(campaign.Execute(new UseSkill(soldier.Id, "SKILL_NOPE", Aiming: true))));
        Assert.True(AimKept(Click()));

        // Another X-COM unit's attack (a second player's slot) leaves it: the aim is the unit's.
        var mate = new BattleUnit(98, BattleFaction.Player, BattleController.Human(2)) { Stats = soldier.Stats, ArmorId = arena.Alien.ArmorId, ArmorSize = 1, UnitType = arena.Alien.UnitType, Health = 100 };
        arena.Battle.AddUnit(mate);
        arena.Stand(mate, 10, 12, 2);
        mate.TimeUnits = 100;
        var mateGun = GunFor(arena.Battle, mate);
        Assert.Contains(Events(campaign.Execute(new Attack(mate.Id, mateGun.Id, BattleAimKind.SnapShot, Target: new BattlePosition(15, 12, 0)))), static item => item is UnitFired);
        Assert.True(AimKept(Click()));

        // A second choice ends it, and so does a selection change.
        soldier.TimeUnits = 100;
        Assert.IsType<SkillUsed>(Assert.Single(Events(campaign.Execute(new UseSkill(soldier.Id, "SKILL_AIM")))));
        Assert.False(AimKept(Click()));
        Leave();
        Events(campaign.Execute(new SelectUnit(soldier.Id)));
        Assert.False(AimKept(Click()));

        // The end of the turn ends it.
        Leave();
        Events(campaign.Execute(new EndTurn(soldier.Id)));
        Events(campaign.Execute(new EndTurn(arena.Alien.Id)));
        Assert.Equal(BattleFaction.Player, arena.Battle.Side);
        Assert.False(AimKept(Click()));
    }

    [Fact]
    public void AnAttackOfTheTurnOnlyAimsOwnSkillKindAndWeaponLeavesTheAimAsAFailedSprayLeavesTargeting()
    {
        // The spray of a turn-only auto shot aim turns the unit and fails haveTU in ProjectileFlyBState; the aim stays, and its next click turns the unit again.
        var (arena, gun) = Open("  - type: SKILL_AUTO\n    targetMode: 7\n    battleType: 1\n    costUse: {time: 7}\n", gun: Rifle + "\nsprayWaypoints: 3");
        var runtime = RuntimeOf(arena);
        var at = arena.Soldier.RequiredPosition;
        arena.Soldier.TimeUnits = 6;
        var used = Assert.IsType<SkillUsed>(Assert.Single(runtime.Execute(new UseSkill(arena.Soldier.Id, "SKILL_AUTO", Aiming: true)).Events));
        Assert.Equal((BattleAimKind.AutoShot, true, 3), (used.Kind, used.TurnOnly, used.SprayWaypoints));
        BattlePosition[] spray = [at with { Y = at.Y - 3 }, at with { X = at.X - 3, Y = at.Y - 3 }];
        var sprayed = runtime.Execute(new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.AutoShot, Target: spray[0], ForceFire: true, SprayWaypoints: spray, Skill: "SKILL_AUTO"));
        Assert.Contains(Events(sprayed), static item => item is UnitAttackStopped { Reason: "STR_NOT_ENOUGH_TIME_UNITS" });
        var click = runtime.Execute(new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.AutoShot, Target: at with { Y = at.Y + 3 }, Skill: "SKILL_AUTO", TurnOnly: true));
        Assert.Contains(Events(click), static item => item is UnitTurned);
    }

    [Fact]
    public void APsiAmpOrMindProbeSkillThatCouldNotPayChosenDuringAnAimStaysItsActionWhoseClickFailsOnTheCostWithoutTurning()
    {
        // The skill menu leaves targeting set with the psi or probe action: primaryAction's psi branch pushes PsiAttackBState, whose spendTU fails (the probe branch warns the same way), and the
        // unit never turns: no turn-only click is offered.
        foreach (var (mode, battleType, item, kind) in new[]
                 {
                     (14, 9, "AMP", BattleAimKind.Panic), (13, 9, "AMP", BattleAimKind.MindControl), (11, 9, "AMP", BattleAimKind.Use), (11, 8, "PROBE", BattleAimKind.Use),
                 })
        {
            var (arena, gun) = Open($"  - type: SKILL_PSI\n    targetMode: {mode}\n    battleType: {battleType}\n    costUse: {{time: 30}}\n");
            arena.Battle.RemoveItem(gun);
            arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 100 };
            var weapon = Carry(arena, item, "STR_RIGHT_HAND");
            arena.Soldier.TimeUnits = 3;
            arena.Soldier.SetDirection(0);
            Assert.Null(ChooseAiming(arena, "SKILL_PSI"));
            var used = Assert.IsType<SkillUsed>(Assert.Single(arena.Battle.Events.Drain()));
            Assert.Equal((kind, weapon.Id, "STR_NOT_ENOUGH_TIME_UNITS", false, false), (used.Kind, used.ItemId, used.Message, used.TurnOnly, used.NoAction));
            var runtime = RuntimeOf(arena);
            var alien = arena.Alien.RequiredPosition;
            var refused = Assert.IsType<CampaignActionBlocked>(Assert.Single(runtime.Execute(new Attack(arena.Soldier.Id, weapon.Id, kind, Target: alien, Skill: "SKILL_PSI")).Events));
            Assert.Equal(("battle.attack-refused", "STR_NOT_ENOUGH_TIME_UNITS"), (refused.Code, refused.TextKey));
            Assert.Equal("battle.skill-action-mismatch", Refusal(runtime.Execute(new Attack(arena.Soldier.Id, weapon.Id, kind, Target: alien, Skill: "SKILL_PSI", TurnOnly: true))));
            Assert.Equal((0, 3), (arena.Soldier.Direction, arena.Soldier.TimeUnits));
        }
    }

    [Fact]
    public void AShotOrPsiSkillOfAnUnresearchedWeaponChosenDuringAnAimStaysItsActionAndItsClickRunsWithoutTheResearchCheck()
    {
        // handleAction's research check only sets the result and pops: targeting stays with the skill's shot, and ProjectileFlyBState (or PsiAttackBState) asks no research.
        var locked = new BattleResearchGate(static _ => false, false);
        var (arena, gun) = Open(Aim, gun: Rifle + "\nrequires: [STR_ALIEN_ALLOYS]");
        Assert.Null(arena.Battle.UseSkillAction(locked, arena.Soldier.Id, "SKILL_AIM", aiming: true));
        var used = Assert.IsType<SkillUsed>(Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((BattleAimKind.AimedShot, gun.Id, "STR_UNABLE_TO_USE_ALIEN_ARTIFACT_UNTIL_RESEARCHED", false), (used.Kind, used.ItemId, used.Message, used.TurnOnly));
        CampaignReason? Shoot() => arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_AIM", BattleAimKind.AimedShot, gun.Id,
            () => arena.Battle.ShootAction(locked, arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, Far, false));
        Assert.Null(Shoot());
        Assert.Contains(arena.Battle.Events.Drain(), static item => item is UnitFired);
        Assert.Equal(93, arena.Soldier.TimeUnits);
        // A choice made with no aim in progress replaces that aim, and its shot meets the research check again.
        Assert.Null(Choose(arena, "SKILL_AIM"));
        Assert.Equal("STR_UNABLE_TO_USE_ALIEN_ARTIFACT_UNTIL_RESEARCHED", Shoot()!.TextKey);

        var (psi, psiGun) = Open("  - type: SKILL_PANIC\n    targetMode: 14\n    battleType: 9\n    costUse: {time: 7}\n");
        psi.Battle.RemoveItem(psiGun);
        psi.Soldier.Stats = psi.Soldier.Stats with { PsiSkill = 100 };
        var amp = Carry(psi, "AMPR", "STR_RIGHT_HAND");
        Assert.Null(psi.Battle.UseSkillAction(locked, psi.Soldier.Id, "SKILL_PANIC", aiming: true));
        var panic = Assert.IsType<SkillUsed>(Assert.Single(psi.Battle.Events.Drain()));
        Assert.Equal((BattleAimKind.Panic, "STR_UNABLE_TO_USE_ALIEN_ARTIFACT_UNTIL_RESEARCHED", false), (panic.Kind, panic.Message, panic.TurnOnly));
        Assert.Null(psi.Battle.SkillAttack(psi.Soldier.Id, "SKILL_PANIC", BattleAimKind.Panic, amp.Id,
            () => psi.Battle.PsiAttackAction(locked, psi.Soldier.Id, amp.Id, BattleAimKind.Panic, Far)));
        Assert.Contains(psi.Battle.Events.Drain(), static item => item is UnitPsiAttacked);

        // A mind probe's use the same way: primaryAction's probe branch asks no research.
        var (probe, probeGun) = Open("  - type: SKILL_PROBE\n    targetMode: 11\n    battleType: 8\n    costUse: {time: 7}\n");
        probe.Battle.RemoveItem(probeGun);
        var prober = Carry(probe, "PROBER", "STR_RIGHT_HAND");
        Assert.Null(probe.Battle.UseSkillAction(locked, probe.Soldier.Id, "SKILL_PROBE", aiming: true));
        Assert.False(Assert.IsType<SkillUsed>(Assert.Single(probe.Battle.Events.Drain())).TurnOnly);
        Assert.Null(probe.Battle.SkillAttack(probe.Soldier.Id, "SKILL_PROBE", BattleAimKind.Use, prober.Id,
            () => probe.Battle.UseItemAction(locked, probe.Soldier.Id, prober.Id, Far)));
        Assert.Contains(probe.Battle.Events.Drain(), static item => item is MindProbed);
    }

    [Fact]
    public void ASkillThatCouldNotPayOfAnUnresearchedWeaponShowsTheResearchResultWhichHandleActionSetsAfterTheCostCheck()
    {
        // TileEngine::skillUse sets the cost's result, then handleAction's research check sets its own and pops: the research message is the one shown.
        var locked = new BattleResearchGate(static _ => false, false);
        var (arena, gun) = Open(Aim, gun: Rifle + "\nrequires: [STR_ALIEN_ALLOYS]");
        arena.Soldier.TimeUnits = 6;
        Assert.Equal("STR_UNABLE_TO_USE_ALIEN_ARTIFACT_UNTIL_RESEARCHED", arena.Battle.UseSkillAction(locked, arena.Soldier.Id, "SKILL_AIM")?.TextKey);
        Assert.Empty(arena.Battle.Events.Drain());
        // During an aim the shot stays the skill's action, as after a research result alone, and its click, which asks no research, fails on the time units without firing.
        Assert.Null(arena.Battle.UseSkillAction(locked, arena.Soldier.Id, "SKILL_AIM", aiming: true));
        var used = Assert.IsType<SkillUsed>(Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((BattleAimKind.AimedShot, gun.Id, "STR_UNABLE_TO_USE_ALIEN_ARTIFACT_UNTIL_RESEARCHED", false), (used.Kind, used.ItemId, used.Message, used.TurnOnly));
        var shot = arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_AIM", BattleAimKind.AimedShot, gun.Id,
            () => arena.Battle.ShootAction(locked, arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, Far, false));
        Assert.Equal("STR_NOT_ENOUGH_TIME_UNITS", shot?.TextKey);
        Assert.DoesNotContain(arena.Battle.Events.Drain(), static item => item is UnitFired);
        Assert.Equal(6, arena.Soldier.TimeUnits);
    }

    [Fact]
    public void ALaunchSkillThatCouldNotPayChosenDuringAnAimKeepsTheLaunchAimWhoseLaunchTurnsTheUnitAndFailsOnTheTimeUnits()
    {
        // handleAction's launch branch only sets the result; the waypoints are placed and launchAction pushes the turn and the projectile state, whose haveTU fails after the turn.
        var (arena, gun) = Open("  - type: SKILL_LAUNCH\n    targetMode: 12\n    battleType: 1\n    costUse: {time: 7}\n", gun: "accuracyAimed: 100\nwaypoints: 3");
        var runtime = RuntimeOf(arena);
        arena.Soldier.TimeUnits = 6;
        arena.Soldier.SetDirection(0);
        var used = Assert.IsType<SkillUsed>(Assert.Single(runtime.Execute(new UseSkill(arena.Soldier.Id, "SKILL_LAUNCH", Aiming: true)).Events));
        Assert.Equal((BattleAimKind.Launch, "STR_NOT_ENOUGH_TIME_UNITS", false), (used.Kind, used.Message, used.TurnOnly));
        var launched = runtime.Execute(new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.Launch, Waypoints: [Far], Skill: "SKILL_LAUNCH"));
        Assert.Contains(Events(launched), static item => item is UnitAttackStopped { Reason: "STR_NOT_ENOUGH_TIME_UNITS" });
        Assert.Equal(2, arena.Soldier.Direction);
        // The failed launch kept the aim; a launch that was done ends it (popState's cancelCurrentAction), and a later launch of the skill meets the launch's own check before any turn.
        arena.Soldier.TimeUnits = 100;
        Assert.DoesNotContain(Events(runtime.Execute(new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.Launch, Waypoints: [Far], Skill: "SKILL_LAUNCH"))),
            static item => item is UnitAttackStopped);
        arena.Soldier.TimeUnits = 6;
        arena.Soldier.SetDirection(0);
        Assert.Equal("battle.attack-refused", Refusal(runtime.Execute(new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.Launch, Waypoints: [Far], Skill: "SKILL_LAUNCH"))));
    }

    [Fact]
    public void AMedikitSkillChosenDuringAnAimRaisesOneChoiceWithTheResultWhenItFindsNobodyAndOneBeforeTheScreenWhenItFindsSomebody()
    {
        var (arena, gun) = Open("  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n");
        arena.Battle.RemoveItem(gun);
        var lone = CarryKit(arena, "MEDN");
        Assert.Null(ChooseAiming(arena, "SKILL_MED"));
        var used = Assert.IsType<SkillUsed>(Assert.Single(arena.Battle.Events.Drain()));
        Assert.Equal((BattleAimKind.Use, lone.Id, "STR_THERE_IS_NO_ONE_THERE", true, 100), (used.Kind, used.ItemId, used.Message, used.TurnOnly, arena.Soldier.TimeUnits));
        arena.Battle.RemoveItem(lone);
        var kit = CarryKit(arena, "MED");
        Assert.Null(ChooseAiming(arena, "SKILL_MED"));
        var events = arena.Battle.Events.Drain();
        Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_MED", BattleAimKind.Use, kit.Id, false, TurnOnly: true), events[0]);
        Assert.IsType<MedikitOpened>(events[1]);
    }

    [Fact]
    public void AHitSkillChosenDuringAnAimChecksTheMeleeRangeAsTheMenuDoesAndStrikesNothing()
    {
        // handleAction's BA_HIT branch: nobody in reach is STR_THERE_IS_NO_ONE_THERE and the action becomes none; somebody in reach leaves a hit aim that only turns.
        var (far, farGun) = Open(HitSkill, distance: 5);
        far.Battle.Events.Drain();
        Assert.Null(ChooseAiming(far, "SKILL_HIT"));
        var used = Assert.IsType<SkillUsed>(Assert.Single(far.Battle.Events.Drain()));
        Assert.Equal((BattleAimKind.Hit, farGun.Id, "STR_THERE_IS_NO_ONE_THERE", true, true), (used.Kind, used.ItemId, used.Message, used.TurnOnly, used.NoAction));
        var (near, nearGun) = Open(HitSkill, distance: 1);
        var health = near.Alien.Health;
        Assert.Null(ChooseAiming(near, "SKILL_HIT"));
        used = Assert.IsType<SkillUsed>(Assert.Single(near.Battle.Events.Drain()));
        Assert.Equal((BattleAimKind.Hit, nearGun.Id, "", true, false), (used.Kind, used.ItemId, used.Message, used.TurnOnly, used.NoAction));
        Assert.Equal((health, 100), (near.Alien.Health, near.Soldier.TimeUnits));
    }

    [Fact]
    public void TheClickOfAnActionOfNoneTestsNoCostWhereTheClickOfAHitDoes()
    {
        // ProjectileFlyBState of a hit that found nobody (BA_NONE) finds nothing to pay; of a real action it finds the skill's cost after the turn.
        var (arena, gun) = Open(HitSkill, distance: 1);
        var north = arena.Soldier.RequiredPosition with { Y = arena.Soldier.RequiredPosition.Y - 3 };
        arena.Soldier.TimeUnits = 4;
        Assert.Null(arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_HIT", BattleAimKind.Hit, gun.Id, () => arena.Battle.SkillTargetAction(arena.Soldier.Id, gun.Id, BattleAimKind.Hit, north, noAction: true)));
        Assert.DoesNotContain(arena.Battle.Events.Drain(), static item => item is UnitAttackStopped);
        arena.Soldier.SetDirection(2);
        arena.Soldier.TimeUnits = 4;
        Assert.Null(arena.Battle.SkillAttack(arena.Soldier.Id, "SKILL_HIT", BattleAimKind.Hit, gun.Id, () => arena.Battle.SkillTargetAction(arena.Soldier.Id, gun.Id, BattleAimKind.Hit, north)));
        Assert.Contains(arena.Battle.Events.Drain(), static item => item is UnitAttackStopped { Reason: "STR_NOT_ENOUGH_TIME_UNITS" });
    }

    [Fact]
    public void AShotThrowOrTurnModeSkillThatCouldNotPayChosenWithNoAimStartsItsAimAndItsClickTurnsTheUnitAndFailsOnTheTimeUnits()
    {
        // TileEngine::skillUse only sets the result; handleAction's last branch sets targeting whatever the result holds and handleNonTargetAction shows nothing while targeting. The click is the
        // real action: UnitTurnBState in front of ProjectileFlyBState, whose haveTU fails after the turn. The host keeps no aim: the click is the action's own attack.
        foreach (var (skills, skill, kind, time, target) in new[]
                 {
                     (Aim, "SKILL_AIM", BattleAimKind.AimedShot, 5, Far),
                     ("  - type: SKILL_THROW\n    targetMode: 6\n    battleType: 1\n    costUse: {time: 9}\n", "SKILL_THROW", BattleAimKind.Throw, 6, new BattlePosition(13, 10, 0)),
                     (Modes, "SKILL_TURN", BattleAimKind.Turn, 6, Far),
                     (Modes, "SKILL_CQB", BattleAimKind.CloseQuarters, 6, Far),
                 })
        {
            var (arena, gun) = Open(skills);
            var runtime = RuntimeOf(arena);
            arena.Soldier.TimeUnits = time;
            arena.Soldier.SetDirection(6);
            Assert.Equal(new SkillUsed(arena.Soldier.Id, skill, kind, gun.Id, false), Assert.Single(Events(runtime.Execute(new UseSkill(arena.Soldier.Id, skill)))));
            Assert.Null(arena.Soldier.SkillAim);
            var click = Events(runtime.Execute(new Attack(arena.Soldier.Id, gun.Id, kind, Target: target, Skill: skill)));
            Assert.Contains(click, static item => item is UnitTurned);
            Assert.Contains(click, static item => item is UnitAttackStopped { Reason: "STR_NOT_ENOUGH_TIME_UNITS" });
            Assert.DoesNotContain(click, static item => item is UnitFired);
            // The turn from west to east took four eighths; the skill's cost was not paid.
            Assert.Equal((2, time - 4), (arena.Soldier.Direction, arena.Soldier.TimeUnits));
        }
    }

    [Fact]
    public void APsiOrProbeSkillThatCouldNotPayChosenWithNoAimStartsItsAimAndItsClickFailsOnTheCostWithoutTurning()
    {
        foreach (var (mode, battleType, item, kind) in new[] { (14, 9, "AMP", BattleAimKind.Panic), (13, 9, "AMP", BattleAimKind.MindControl), (11, 8, "PROBE", BattleAimKind.Use) })
        {
            var (arena, gun) = Open($"  - type: SKILL_PSI\n    targetMode: {mode}\n    battleType: {battleType}\n    costUse: {{time: 30}}\n");
            arena.Battle.RemoveItem(gun);
            arena.Soldier.Stats = arena.Soldier.Stats with { PsiSkill = 100 };
            var weapon = Carry(arena, item, "STR_RIGHT_HAND");
            var runtime = RuntimeOf(arena);
            arena.Soldier.TimeUnits = 3;
            arena.Soldier.SetDirection(0);
            Assert.Equal(new SkillUsed(arena.Soldier.Id, "SKILL_PSI", kind, weapon.Id, false), Assert.Single(Events(runtime.Execute(new UseSkill(arena.Soldier.Id, "SKILL_PSI")))));
            var refused = Assert.IsType<CampaignActionBlocked>(Assert.Single(runtime.Execute(new Attack(arena.Soldier.Id, weapon.Id, kind, Target: arena.Alien.RequiredPosition, Skill: "SKILL_PSI")).Events));
            Assert.Equal(("STR_NOT_ENOUGH_TIME_UNITS", 0, 3), (refused.TextKey, arena.Soldier.Direction, arena.Soldier.TimeUnits));
        }
    }

    [Fact]
    public void ALaunchHitOrPrimingSkillThatCouldNotPayChosenWithNoAimIsRefusedAndAMedikitOrScannerRunsItsOwnBranchOfHandleAction()
    {
        // handleAction's launch and hit branches stop on haveTU, and a priming skill returns before handleAction: targeting is never set and the result is shown.
        var (arena, _) = Open(HitSkill + Prime + "  - type: SKILL_LAUNCH\n    targetMode: 12\n    battleType: 1\n    costUse: {time: 7}\n", gun: "accuracyAimed: 100\nwaypoints: 3");
        arena.Soldier.TimeUnits = 3;
        foreach (var skill in new[] { "SKILL_HIT", "SKILL_PRIME", "SKILL_LAUNCH" }) AssertUnchangedRefusal(arena, skill, "battle.attack-refused", "STR_NOT_ENOUGH_TIME_UNITS");

        // The medikit branch: nobody to treat replaces the time units' result, a normal medikit with somebody opens its screen without a time unit test, a heal type fails on spendTU.
        const string Med = "  - type: SKILL_MED\n    targetMode: 11\n    battleType: 6\n    costUse: {time: 6}\n";
        var (lone, loneGun) = Open(Med);
        lone.Battle.RemoveItem(loneGun);
        CarryKit(lone, "MEDN");
        lone.Soldier.TimeUnits = 3;
        AssertUnchangedRefusal(lone, "SKILL_MED", "battle.attack-refused", "STR_THERE_IS_NO_ONE_THERE");
        // A script that paid and found nobody answers in the event (the payment is not undone).
        lone.Battle.Hooks = new SkillHook { Change = static values => values with { SpendCost = true } };
        Assert.Null(Choose(lone, "SKILL_MED"));
        Assert.Equal(new SkillUsed(lone.Soldier.Id, "SKILL_MED", null, -1, true, "STR_THERE_IS_NO_ONE_THERE"), Assert.Single(lone.Battle.Events.Drain()));

        var (normal, normalGun) = Open(Med);
        normal.Battle.RemoveItem(normalGun);
        var kit = CarryKit(normal, "MED");
        normal.Soldier.TimeUnits = 3;
        Assert.Null(Choose(normal, "SKILL_MED"));
        var events = normal.Battle.Events.Drain();
        Assert.Equal(new SkillUsed(normal.Soldier.Id, "SKILL_MED", null, -1, false), events[0]);
        Assert.Equal((kit.Id, 3), (Assert.IsType<MedikitOpened>(Assert.Single(events.Skip(1))).ItemId, normal.Soldier.TimeUnits));
        // The screen's button then meets the cost.
        Assert.Equal("STR_NOT_ENOUGH_TIME_UNITS", normal.Battle.MedikitAction(BattleResearchGate.Everything, normal.Soldier.Id, kit.Id, BattleMedikitAction.Stimulant, 0)?.TextKey);
        // Chosen during an aim, the screen opens the same way and the aim goes on with a click that only turns.
        Assert.Null(ChooseAiming(normal, "SKILL_MED"));
        events = normal.Battle.Events.Drain();
        Assert.Equal(new SkillUsed(normal.Soldier.Id, "SKILL_MED", BattleAimKind.Use, kit.Id, false, TurnOnly: true), events[0]);
        Assert.IsType<MedikitOpened>(events[1]);

        var (heal, healGun) = Open(Med);
        heal.Battle.RemoveItem(healGun);
        CarryKit(heal, "MEDH");
        heal.Soldier.TimeUnits = 3;
        AssertUnchangedRefusal(heal, "SKILL_MED", "battle.attack-refused", "STR_NOT_ENOUGH_TIME_UNITS");

        // The scanner branch fails on spendTU.
        var (scan, scanGun) = Open("  - type: SKILL_SCAN\n    targetMode: 11\n    battleType: 7\n    costUse: {time: 6}\n");
        scan.Battle.RemoveItem(scanGun);
        Carry(scan, "SCAN", "STR_RIGHT_HAND");
        scan.Soldier.TimeUnits = 3;
        AssertUnchangedRefusal(scan, "SKILL_SCAN", "battle.attack-refused", "STR_NOT_ENOUGH_TIME_UNITS");
    }

    [Fact]
    public void TheClientsCancelAndAChoiceTheReferenceAnswersWithoutTargetingEndTheKeptAim()
    {
        var (arena, gun) = Open(Aim, distance: 5);
        var campaign = arena.Campaign;
        var soldier = arena.Soldier;
        var north = soldier.RequiredPosition with { Y = soldier.RequiredPosition.Y - 3 };
        var south = soldier.RequiredPosition with { Y = soldier.RequiredPosition.Y + 3 };
        var flip = false;
        CampaignCommandResult Click() => campaign.Execute(new Attack(soldier.Id, gun.Id, BattleAimKind.AimedShot, Target: (flip = !flip) ? north : south, Skill: "SKILL_AIM", TurnOnly: true));
        void Leave()
        {
            soldier.TimeUnits = 3;
            Assert.IsType<SkillUsed>(Assert.Single(campaign.Execute(new UseSkill(soldier.Id, "SKILL_AIM", Aiming: true)).Events));
        }

        // cancelCurrentAction: the client's right click or Esc ends the aim; a cancel for a unit not of the side on turn is refused and changes nothing.
        Leave();
        Assert.Equal("battle.selection-unit-unknown", Refusal(campaign.Execute(new CancelAction(arena.Alien.Id))));
        Assert.True(AimKept(Click()));
        Assert.Empty(campaign.Execute(new CancelAction(soldier.Id)).Events);
        Assert.False(AimKept(Click()));

        // SkillMenuState's !continueAction: targeting = false, so a choice the script stopped while the soldier could not pay ends the former aim although the choice is refused.
        Leave();
        arena.Battle.Hooks = new SkillHook { Change = static values => values with { ContinueAction = false } };
        Assert.Equal("battle.attack-refused", Refusal(campaign.Execute(new UseSkill(soldier.Id, "SKILL_AIM", Aiming: true))));
        Assert.False(AimKept(Click()));
    }

    [Fact]
    public void ASelectionEndsTheAimsOfTheSendingSlotsUnitsWhetherOrNotItWritesTheSavedSelection()
    {
        // cancelAllActions is the sending client's: a second X-COM player (slot 2, which does not write the saved selection) selecting another of its units ends its soldier's aim, and the first
        // player's selection leaves it.
        var (arena, gun) = Open(Aim, distance: 5);
        var campaign = arena.Campaign;
        var soldier = arena.Soldier;
        soldier.Controller = BattleController.Human(2);
        BattleUnit Mate(int id, int slot, int y)
        {
            var mate = new BattleUnit(id, BattleFaction.Player, BattleController.Human(slot)) { Stats = soldier.Stats, ArmorId = arena.Alien.ArmorId, ArmorSize = 1, UnitType = arena.Alien.UnitType, Health = 100 };
            arena.Battle.AddUnit(mate);
            arena.Stand(mate, 10, y, 2);
            return mate;
        }
        var first = Mate(98, 1, 12);
        var second = Mate(97, 2, 13);
        var north = soldier.RequiredPosition with { Y = soldier.RequiredPosition.Y - 3 };
        var south = soldier.RequiredPosition with { Y = soldier.RequiredPosition.Y + 3 };
        var flip = false;
        CampaignCommandResult Click() => campaign.Execute(new Attack(soldier.Id, gun.Id, BattleAimKind.AimedShot, Target: (flip = !flip) ? north : south, Skill: "SKILL_AIM", TurnOnly: true));
        soldier.TimeUnits = 3;
        Assert.IsType<SkillUsed>(Assert.Single(campaign.Execute(new UseSkill(soldier.Id, "SKILL_AIM", Aiming: true)).Events));
        Assert.True(Events(campaign.Execute(new SelectUnit(first.Id))).OfType<UnitSelected>().Single().Saved);
        Assert.True(AimKept(Click()));
        Assert.False(Events(campaign.Execute(new SelectUnit(second.Id))).OfType<UnitSelected>().Single().Saved);
        Assert.False(AimKept(Click()));
    }

    [Fact]
    public void TheSkillEventIsTheUsersOwnSidesAndTheCommandsAreWiredThroughTheHost()
    {
        var (ids, isOwn) = BattleEventAudience.Named(new SkillUsed(7, "S", null, -1, false))!.Value;
        Assert.Equal([7], ids);
        Assert.True(isOwn);
    }
}
