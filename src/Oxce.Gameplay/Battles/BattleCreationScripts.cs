using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The creation scripts (Phase 7 branch 8 S1, interim): <c>SavedBattleGame::initUnit</c> runs the armor's <c>createUnit</c> and the soldier bonuses'
/// <c>applySoldierBonuses</c> for each unit it initializes, and <c>initItem</c> the item's <c>createItem</c>, with the mods' global events of the three. They run at
/// every creation the reference makes (S9 ports the callers), and until then no code runs them, so a battle whose units or items bind one would play on without
/// them. The battle is refused instead, over the armors and items it can bring into play (<see cref="ReachableRules"/>). A soldier bonus owns no script in the
/// port's loader yet (a mod that writes <c>scripts:</c> in <c>soldierBonuses</c> is refused as it loads, <c>OXCE-MOD-0027</c>), so the bonuses' parser is
/// asked through its global events only; S9 adds the owner script with the load.
/// </summary>
internal sealed partial class BattleState
{
    private const string CreateUnitParser = "createUnit", CreateItemParser = "createItem", SoldierBonusesParser = "applySoldierBonuses";

    /// <summary>
    /// A creation script the battle's units or items would run, or a global event of one (null when none): <c>battle.creation-script-unsupported</c>, asked
    /// over the armors and items the battle can bring into play.
    /// </summary>
    internal static CampaignReason? CreationScriptRefusal(RuntimeContent content, (HashSet<string> Armors, HashSet<string> Items) reachable)
    {
        if (HasEventPlan(content, CreateUnitParser) || HasEventPlan(content, CreateItemParser) || HasEventPlan(content, SoldierBonusesParser)) return BattleFlowReasons.CreationScriptUnsupported;
        foreach (var artifact in content.Scripts)
            if (artifact.OwnerSection == "armors" && artifact.ParserName == CreateUnitParser && reachable.Armors.Contains(artifact.OwnerId) ||
                artifact.OwnerSection == "items" && artifact.ParserName == CreateItemParser && reachable.Items.Contains(artifact.OwnerId))
                return BattleFlowReasons.CreationScriptUnsupported;
        return null;
    }

    /// <summary><see cref="CreationScriptRefusal(RuntimeContent, (HashSet{string}, HashSet{string}))"/> over what the battle can bring into play now.</summary>
    internal CampaignReason? CreationScriptRefusal(RuntimeContent content) => CreationScriptRefusal(content, ReachableRules(content.RuntimeRules));
}
