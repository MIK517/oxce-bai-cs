using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// What <c>DebriefingState</c>'s recovery routines change in the campaign (Phase 7 branch 7 S4): the base's stores, the people that arrive in 24 hours, the soldiers' corpse flag and the
/// crafts' reuse of a recovered item. The battle's <c>BattleDebriefing</c> decides what is recovered and calls these in the reference's order.
/// </summary>
public sealed partial class CampaignState
{
    /// <summary><c>ItemContainer::addItem</c> on the base's stores (a zero or negative quantity changes nothing, where the reference would leave an empty entry).</summary>
    internal static void AddToStores(BaseState owner, RuleHandle<ItemRuleFamily> item, int quantity)
    {
        if (quantity <= 0) return;
        var total = (int)Math.Min((long)owner.Items.GetValueOrDefault(item) + quantity, int.MaxValue);
        if (total == 0) owner.Items.Remove(item); else owner.Items[item] = total;
    }

    /// <summary>
    /// <c>ItemContainer::removeItem</c> on the base's stores: the quantity leaves where the stores hold more, and the entry is gone where they
    /// do not, one below 0 included.
    /// </summary>
    internal static void TakeFromStores(BaseState owner, RuleHandle<ItemRuleFamily> item, int quantity)
    {
        if (!owner.Items.TryGetValue(item, out var stock)) return;
        if (quantity < stock) owner.Items[item] = checked(stock - quantity);
        else owner.Items.Remove(item);
    }

    /// <summary><c>Base::getAvailableContainment</c>.</summary>
    internal long ContainmentAvailable(BaseState owner, int prisonType) => AvailableContainment(owner, prisonType);

    /// <summary><c>Base::getUsedContainment</c>: the stores' live aliens, the ones in transfer and the research projects that hold one.</summary>
    internal long ContainmentUsed(BaseState owner, int prisonType) => UsedContainment(owner, prisonType);

    /// <summary>Whether any base has containment for the prison type: a live alien that no base could keep is killed at once.</summary>
    internal bool AnyContainment(int prisonType) => _bases.Any(candidate => AvailableContainment(candidate, prisonType) > 0);

    /// <summary><c>Soldier::setCorpseRecovered(true)</c> on the soldier with the ID wherever it serves, or in the memorial.</summary>
    internal void MarkCorpseRecovered(int soldierId) => ChangeSoldier(soldierId, personal => personal with { CorpseRecovered = true });

    /// <summary>A scientist or an engineer recovered as a civilian: <c>Transfer(24)</c> to the base.</summary>
    internal void RecoverStaff(BaseState owner, CampaignTransferKind kind) => QueueTransfer(owner, 24, kind, "", 1);

    /// <summary>
    /// A civilian recovered as a soldier: the nationality by the place of the craft (or the base), <c>Mod::genSoldier</c>, the template, the name (the unit's, else generated), and a
    /// <c>Transfer(24)</c> with the soldier. The draws follow that order.
    /// </summary>
    internal void RecoverSoldier(BaseState owner, WorldPosition? craftPlace, string type, RuntimeSoldierTemplate? template, string name)
    {
        var definition = _content.RuntimeRules.Soldiers.GetRequiredValue(type);
        var nationality = craftPlace is { } place ? SelectNationality(definition, place.Longitude, place.Latitude) : SelectNationality(definition, owner);
        var soldier = SpawnSoldier(type, definition, nationality, template, name);
        QueueTransfer(owner, 24, CampaignTransferKind.Soldier, type, 1, soldier: soldier);
    }

    /// <summary><c>Craft::reuseItem</c> on every craft of the base: a recovered ammunition or fuel interrupts the ready and refuelling states.</summary>
    internal void ReuseItem(BaseState owner, RuleHandle<ItemRuleFamily> item)
    {
        for (var index = 0; index < owner.Crafts.Count; index++)
        {
            var craft = owner.Crafts[index];
            owner.Crafts[index] = craft with { Logistics = CraftServicing.ReuseItem(craft.Logistics, _content.RuntimeRules.Crafts[craft.Rule].Value, _content.RuntimeRules, item) };
        }
    }
}
