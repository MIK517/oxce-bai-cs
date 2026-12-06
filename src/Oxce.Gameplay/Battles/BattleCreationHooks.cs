using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The creation family (Phase 7 branch 8 S9): <c>createUnit</c> (the unit's armor) and <c>applySoldierBonuses</c> (each soldier bonus of a soldier's unit, in the bonuses' list order), run by
/// <c>SavedBattleGame::initUnit</c> (<c>SavedBattleGame.cpp:1949</c>), and <c>createItem</c> (the item's rules), run by <c>initItem</c> (<c>:2014</c>), each with the global events of its parser
/// around it. The parsers have no outputs: a script acts by writing the battle. Inputs by the catalog's names: <c>unit</c>, <c>item</c>, <c>battle_game</c> (<c>save_game</c> for the soldier bonuses'),
/// <c>turn</c>, <c>soldier_bonus</c> and <c>rules</c>; <c>createItem</c>'s <c>unit</c> is the unit the item was made for (none for an item made for a tile).
/// </summary>
internal sealed partial class BattleScriptHooks
{
    private const string CreateUnitParser = "createUnit", CreateItemParser = "createItem", SoldierBonusesParser = "applySoldierBonuses";

    public void CreateUnit(BattleState battle, BattleUnit unit)
    {
        var script = ArmorScript(battle, CreateUnitParser, unit);
        if (script is null) return;
        Put(script, "unit", unit);
        Put(script, "battle_game", battle);
        Put(script, "turn", battle.Turn);
        Put(script, "rules", battle.RequiredRules);
        script.Run(battle);
    }

    public void ApplySoldierBonuses(BattleState battle, BattleUnit unit)
    {
        if (unit.SoldierId is null) return;
        var rules = battle.RequiredRules;
        // Soldier::getBonuses: the bonuses sorted by their list order (a bonus joins before the first of an equal order).
        var bonuses = new List<(string Name, int Order, RuntimeSoldierBonusRule Rule)>();
        foreach (var name in unit.SoldierBonusTypes)
        {
            if (!rules.SoldierBonuses.TryGet(name, out var handle)) continue;
            var rule = rules.SoldierBonuses[handle].Value;
            var at = bonuses.FindIndex(existing => existing.Order >= rule.ListOrder);
            bonuses.Insert(at < 0 ? bonuses.Count : at, (name, rule.ListOrder, rule));
        }
        foreach (var (name, _, rule) in bonuses)
        {
            var script = ScriptOf(SoldierBonusesParser, "soldierBonuses", name);
            if (script is null) continue;
            Put(script, "unit", unit);
            Put(script, "save_game", battle);
            Put(script, "soldier_bonus", rule);
            Put(script, "rules", rules);
            script.Run(battle);
        }
    }

    public void CreateItem(BattleState battle, BattleItem item, BattleUnit? unit)
    {
        var script = ScriptOf(CreateItemParser, "items", item.ItemType);
        if (script is null) return;
        Put(script, "item", item);
        Put(script, "unit", unit);
        Put(script, "battle_game", battle);
        Put(script, "turn", battle.Turn);
        Put(script, "rules", battle.RequiredRules);
        script.Run(battle);
    }
}
