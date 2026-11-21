using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Xunit;
using static Oxce.CompatibilityTests.BattleSightTests;

namespace Oxce.CompatibilityTests;

/// <summary>Phase 7 branch 6 S7 (second part): the rule getters, the geoscape soldier and the item and inventory queries of the battle's script object model.</summary>
public sealed partial class BattleScriptBindingTests
{
    private const string FirstItem = "var ptr BattleItem i; observer_unit.getInventoryItem i 0; ";

    [Fact]
    public void TheRuleGettersReadTheRulesOfTheUnitAndItsItemsAndTheMod()
    {
        var arena = Make();
        var soldier = arena.Soldier;
        var armor = soldier.Armor!;
        var item = arena.Battle.OrderedInventoryOf(soldier).First();
        var damage = item.Rule.Damage;
        var rules = arena.Rules;
        var unitArmor = "var ptr RuleArmor a; observer_unit.getRuleArmor a; ";
        var itemRule = FirstItem + "var ptr RuleItem r; i.getRuleItem r; ";
        var damageRule = itemRule + "var ptr RuleDamageType d; r.getDamageType d; ";
        (string Statement, int Expected)[] cases =
        [
            (unitArmor + "a.getSize current_visibility;", armor.Size),
            (unitArmor + "a.getVisibilityAtDark current_visibility;", armor.Vision.VisibilityAtDark),
            (unitArmor + "a.getVisibilityThroughFire current_visibility;", armor.Vision.VisibilityThroughFire),
            (unitArmor + "a.getArmor current_visibility 1;", armor.Script.Sides[1]),
            (unitArmor + "a.getArmor current_visibility 5;", 0),
            (unitArmor + "a.Stats.getTimeUnits current_visibility;", armor.Stats.GetValueOrDefault("tu")),
            (itemRule + "r.getWeight current_visibility;", item.Rule.Weight),
            (itemRule + "r.getBattleType current_visibility;", item.Rule.BattleType),
            (itemRule + "r.getPower current_visibility;", item.Rule.Power),
            (damageRule + "d.getDamageToHealth current_visibility 10;", (int)(damage.Conversions.Health * 10f)),
            (damageRule + "d.isDirect current_visibility;", damage.FixedRadius == 0 ? 1 : 0),
            (damageRule + "d.getArmorEffectiveness current_visibility;", (int)MathF.Round(damage.ArmorEffectiveness * 100f, MidpointRounding.AwayFromZero)),
            ("rules.getMaxViewDistance current_visibility;", rules.Campaign.MaximumViewDistance),
            ("set current_visibility 60; rules.getSmokeReduction current_visibility;", 60 * rules.Campaign.MaximumViewDistance / 60),
            ("var ptr RuleInventory h; rules.getRuleInventoryRightHand h; h.isRightHand current_visibility;", 1),
            ("var ptr RuleInventory h; rules.getRuleInventoryRightHand h; h.isLeftHand current_visibility;", 0),
            ("var ptr RuleInventory h; rules.getRuleInventoryRightHand h; var ptr RuleInventory g; rules.getRuleInventoryGround g; h.getMoveToCost current_visibility g;",
                rules.Inventories.GetRequiredValue("STR_RIGHT_HAND").Costs.GetValueOrDefault("STR_GROUND")),
            ("var ptr RuleInventory h; rules.getRuleInventoryRightHand h; h.getMoveToCost current_visibility h;", 0),
            ("var ptr RuleInventory h; rules.getRuleInventory h \"STR_NO_SUCH_SECTION\"; if eq h null; set current_visibility 1; end;", 1),
            // A rule found by its type is the same object the unit's item holds.
            ($"{itemRule} var ptr RuleItem b; rules.getRuleItem b \"{item.ItemType}\"; if eq r b; set current_visibility 1; end;", 1),
            // A null unit's rule is null, and a getter of a null rule answers 0.
            ("var ptr BattleUnit n; var ptr RuleArmor a; n.getRuleArmor a; a.getSize current_visibility;", 0),
        ];
        foreach (var (statement, expected) in cases)
            Assert.True(expected == Answer(arena, statement), statement);
    }

    private sealed class SoldierLink(BattleSoldier soldier, int id) : IBattleCampaignLink
    {
        public int MissionCount => 0;

        public int Difficulty => 0;

        public BattleSoldierDescription? DescribeSoldier(int soldierId) => null;

        public BattleSoldier? SoldierOf(int soldierId) => soldierId == id ? soldier : null;

        public void KillSoldier(int soldierId, BattleUnitKillSnapshot cause)
        {
        }
    }

    [Fact]
    public void AUnitsGeoscapeSoldierIsResolvedThroughTheCampaignLink()
    {
        var arena = Make();
        var soldier = arena.Soldier;
        Assert.NotNull(soldier.SoldierId); // the arena's soldier is a campaign soldier
        var id = soldier.SoldierId!.Value;
        var personal = new SoldierPersonalState("Test", "", 0, 1, 3, 2, "STR_NONE_UC",
            new Dictionary<string, short>(), new Dictionary<string, short> { ["tu"] = 61, ["health"] = 33, ["psiSkill"] = 9, ["mana"] = 14 })
        {
            Rank = 4,
            HealthMissing = 6,
            ManaMissing = 2,
            Recovery = 4.2f,
        };
        var type = arena.Rules.Soldiers.Rules[0];
        arena.Battle.CampaignLink = new SoldierLink(new BattleSoldier(arena.Rules.Soldiers.GetExternalId(arena.Rules.Soldiers.GetRequired(type.Id)), personal), id);
        var get = "var ptr GeoscapeSoldier s; observer_unit.getGeoscapeSoldier s; ";
        (string Statement, int Expected)[] cases =
        [
            (get + "s.getId current_visibility;", id),
            (get + "s.getRank current_visibility;", 4),
            (get + "s.getGender current_visibility;", 1),
            (get + "s.getLook current_visibility;", 3),
            (get + "s.getLookVariant current_visibility;", 2),
            (get + "s.getHealthMissing current_visibility;", 6),
            (get + "s.getManaMissing current_visibility;", 2),
            (get + "s.getWoundRecovery current_visibility;", 5),
            (get + "s.Stats.getTimeUnits current_visibility;", 61),
            (get + "s.Stats.getPsiSkill current_visibility;", 9),
            (get + "s.Stats.getManaPool current_visibility;", 14),
            (get + "s.Stats.getFiring current_visibility;", 0),
            ("observer_unit.getLook current_visibility;", 3),
            ("observer_unit.getLookVariant current_visibility;", 2),
            ("var ptr RuleSoldier r; observer_unit.getRuleSoldier r; if neq r null; set current_visibility 1; end;", 1),
            (get + "var ptr RuleSoldier r; s.getRuleSoldier r; r.StatsMax.getHealth current_visibility;", type.Value.MaximumStats.GetValueOrDefault("health")),
        ];
        foreach (var (statement, expected) in cases)
            Assert.True(expected == Answer(arena, statement), statement);
        // A unit that is no soldier, a link that does not know the ID, and a battle without a link have none.
        Assert.Equal(0, Answer(arena, "var ptr GeoscapeSoldier s; target_unit.getGeoscapeSoldier s; s.getRank current_visibility;"));
        arena.Battle.CampaignLink = new SoldierLink(new BattleSoldier("X", personal), -5);
        Assert.Equal(0, Answer(arena, get + "s.getRank current_visibility;"));
        arena.Battle.CampaignLink = null;
        Assert.Equal(0, Answer(arena, "observer_unit.getLook current_visibility;"));
    }

    [Fact]
    public void TheCampaignsBattleLinkResolvesTheBattlesSoldiers()
    {
        var arena = Make();
        var soldier = arena.Soldier;
        var link = arena.Battle.CampaignLink;
        Assert.NotNull(link);
        var id = soldier.SoldierId!.Value;
        Assert.NotNull(link.SoldierOf(id));
        Assert.Null(link.SoldierOf(-12345));
    }

    [Fact]
    public void TheItemQueriesReadTheAmmunitionMoveCostAndActionCost()
    {
        var arena = Make();
        var soldier = arena.Soldier;
        var carried = arena.Battle.OrderedInventoryOf(soldier).ToArray();
        var weapon = carried.FirstOrDefault(static candidate => candidate.AmmoSlots[0] is not null);
        Assert.NotNull(weapon);
        if (weapon is not null)
        {
            var ammo = arena.Battle.ItemById(weapon.AmmoSlots[0]!.Value)!;
            var index = Array.IndexOf(carried, weapon);
            var load = $"var ptr BattleItem w; var ptr BattleItem a; observer_unit.getInventoryItem w {index}; ";
            Assert.Equal(ammo.Id, Answer(arena, load + "w.getAmmoItem a; a.getId current_visibility;"));
            Assert.Equal(ammo.Id, Answer(arena, load + "w.getAmmoForSlot a 0; a.getId current_visibility;"));
            Assert.Equal(1, Answer(arena, load + "w.getAmmoForSlot a 9; if eq a null; set current_visibility 1; end;"));
            Assert.Equal(BattleState.FuseTimerDefault(weapon.BattleRule), Answer(arena, load + "w.getFuseTimerDefault current_visibility;"));
            var snap = soldier.ActionCost(weapon.BattleRule.ActionCosts, BattleActionType.SnapShot).Time;
            Assert.Equal(snap, Answer(arena, load + $"w.getActionCost.getTimeUnits current_visibility observer_unit {(int)BattleActionType.SnapShot};"));
            Assert.Equal(-1, Answer(arena, load + $"var ptr BattleUnit n; w.getActionCost.getTimeUnits current_visibility n {(int)BattleActionType.SnapShot};"));
        }
        // The loop over the inventory visits every carried item, and its size agrees.
        Assert.Equal(carried.Length, Answer(arena, "var int n; loop var it observer_unit.getInventoryItem.list; add n 1; end; set current_visibility n;"));
        Assert.Equal(carried.Length, Answer(arena, "observer_unit.getInventoryItem.size current_visibility;"));
        Assert.Equal(arena.Battle.SpecialWeapons(soldier).Count(), Answer(arena, "observer_unit.getSpecialItem.size current_visibility;"));
        // By index; an index past the end is null. The rule, section and move-to-cost lookups are checked against a target that is not the first item
        // (TheInventoryLookupsMatchOnTheirKeyAndTheMoveToCostIsExact).
        var first = carried[0];
        Assert.Equal(first.Id, Answer(arena, FirstItem + "i.getId current_visibility;"));
        Assert.Equal(1, Answer(arena, $"var ptr BattleItem i; observer_unit.getInventoryItem i {carried.Length}; if eq i null; set current_visibility 1; end;"));
    }
}
