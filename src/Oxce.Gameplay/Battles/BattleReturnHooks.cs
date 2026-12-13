using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>The values <c>ModScript::ReturnFromMissionUnit</c> may change: the days a returning soldier needs to recover, and the mana and health he still misses.</summary>
internal readonly record struct BattleReturnValues(int Recovery, int ManaLoss, int HealthLoss);

/// <summary>
/// A <c>StatAdjustment</c> as <c>returnFromMissionUnit</c> reads it (<c>StatAdjustment::ScriptRegister</c>, <c>Unit.cpp:557</c>): the soldier's statistics' growth, one value per statistic key.
/// </summary>
internal sealed class BattleScriptStatAdjustment(IReadOnlyDictionary<string, int> growth)
{
    public int Get(string key) => growth.GetValueOrDefault(key);
}

/// <summary>
/// The return family (Phase 7 branch 8 S10): <c>returnFromMissionUnit</c> (the returning soldier's armor, <c>BattleUnit::postMissionProcedures</c>, <c>BattleUnit.cpp:4498-4508</c>) with the
/// global events of the parser around it. Inputs by the catalog's names: <c>unit</c>, <c>battle_game</c>, <c>soldier</c> (the geoscape soldier, already holding the experience's growth and
/// rank), <c>statChange</c> (the growth so far), <c>statPrevious</c> (the statistics before it), <c>mana_loss</c> and <c>health_loss</c> (the losses of the battle) and <c>rules</c>; the outputs are
/// the recovery time and the final mana and health losses.
/// </summary>
internal sealed partial class BattleScriptHooks
{
    private const string ReturnParser = "returnFromMissionUnit";

    public BattleReturnValues ReturnFromMissionUnit(BattleState battle, BattleUnit unit, IReadOnlyDictionary<string, int> change, IReadOnlyDictionary<string, int> previous,
        int manaLossOriginal, int healthLossOriginal, BattleReturnValues values)
    {
        var script = ArmorScript(battle, ReturnParser, unit);
        if (script is null) return values;
        var host = battle.ScriptHost ??= new BattleScriptHost(battle, _runner.Tags);
        Put(script, "unit", unit);
        Put(script, "battle_game", battle);
        Put(script, "soldier", host.Soldier(unit));
        Put(script, "statChange", new BattleScriptStatAdjustment(change));
        Put(script, "statPrevious", new BattleScriptStatAdjustment(previous));
        Put(script, "mana_loss", manaLossOriginal);
        Put(script, "health_loss", healthLossOriginal);
        Put(script, "rules", battle.RequiredRules);
        Span<int> outputs = [values.Recovery, values.ManaLoss, values.HealthLoss];
        RunOutputs(script, battle, outputs);
        return new(outputs[0], outputs[1], outputs[2]);
    }
}
