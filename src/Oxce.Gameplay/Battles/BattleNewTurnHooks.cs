namespace Oxce.Gameplay.Battles;

/// <summary>
/// The new-turn family (Phase 7 branch 8 S8): <c>newTurnUnit</c> (the unit's armor) and <c>newTurnItem</c> (the item's rules), run by <c>SavedBattleGame::newTurnUpdateScripts</c>
/// (<c>SavedBattleGame.cpp:1256</c>) for every unit and item still in play, each with the global events of its parser around it. The parsers have no outputs: a script acts by writing the battle.
/// Inputs by the catalog's names: <c>unit</c> or <c>item</c>, <c>battle_game</c>, <c>turn</c>, <c>side</c> (the side whose turn begins, 0 X-COM, 1 aliens, 2 neutral) and <c>rules</c>.
/// </summary>
internal sealed partial class BattleScriptHooks
{
    private const string NewTurnUnitParser = "newTurnUnit", NewTurnItemParser = "newTurnItem";

    public void NewTurnUnit(BattleState battle, BattleUnit unit, int turn, int side)
    {
        var script = ArmorScript(battle, NewTurnUnitParser, unit);
        if (script is null) return;
        Put(script, "unit", unit);
        Put(script, "battle_game", battle);
        Put(script, "turn", turn);
        Put(script, "side", side);
        Put(script, "rules", battle.RequiredRules);
        script.Run(battle);
    }

    public void NewTurnItem(BattleState battle, BattleItem item, int turn, int side)
    {
        var script = ScriptOf(NewTurnItemParser, "items", item.ItemType);
        if (script is null) return;
        Put(script, "item", item);
        Put(script, "battle_game", battle);
        Put(script, "turn", turn);
        Put(script, "side", side);
        Put(script, "rules", battle.RequiredRules);
        script.Run(battle);
    }
}
