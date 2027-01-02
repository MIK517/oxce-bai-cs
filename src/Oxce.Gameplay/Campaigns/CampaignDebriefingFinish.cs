using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// What <c>BattlescapeState::finishBattle</c> and <c>DebriefingState::btnOkClick</c> change in the campaign (Phase 7 branch 7 S7): the ending a video sets, the wounded soldiers leaving their craft and the
/// geoscape event the mission spawns.
/// </summary>
public sealed partial class CampaignState
{
    /// <summary>
    /// <c>finishBattle</c>'s video that wins or loses the game. Unlike the research, bonus and event sites (two plain <c>if</c>s, so a video with both flags loses), the battle's is
    /// <c>if (getWinGame()) END_WIN; else if (getLoseGame()) END_LOSE</c> (<c>BattlescapeState.cpp:3675-3682</c>): a video with both flags wins. Null when the video ends nothing.
    /// </summary>
    internal CampaignEnded? EndByBattleVideo(RuntimeCutscene video)
    {
        if (Ending != 0 || !video.WinGame && !video.LoseGame) return null;
        EndCampaign(video.WinGame ? 1 : 2);
        return new CampaignEnded(Ending);
    }

    /// <summary>
    /// <c>btnOkClick</c>'s loop over the base's soldiers (<c>DebriefingState.cpp:921-929</c>): a soldier with a craft who is wounded leaves it, with <c>setCraftAndMoveEquipment(nullptr, ...)</c> moving
    /// the equipment of his layout from the craft to the stores first when <c>oxceAlternateCraftEquipmentManagement</c> is on (<see cref="MoveLayoutToStores"/>). Returns the number of soldiers who left.
    /// </summary>
    internal int RemoveWoundedFromCrafts(BaseState owner)
    {
        var campaign = _content.RuntimeRules.Campaign;
        var left = 0;
        for (var index = 0; index < owner.Soldiers.Count; index++)
        {
            var soldier = owner.Soldiers[index];
            if (soldier.Personal is not { CraftType.Length: > 0 } personal || !SoldierReadiness.IsWounded(personal, campaign.ManaWoundThreshold, campaign.HealthWoundThreshold)) continue;
            if (Options.AlternateCraftEquipmentManagement) MoveLayoutToStores(owner, personal);
            owner.Soldiers[index] = soldier with { Personal = personal with { CraftType = "", CraftId = 0 } };
            left++;
        }
        return left;
    }

    /// <summary>
    /// <c>Soldier::autoMoveEquipment(craft, base, 1)</c> (<c>Soldier.cpp:491-545</c>): for each item of the soldier's layout, a fixed weapon excepted, and for each ammunition loaded in it, fixed or not, one
    /// piece goes from the craft to the base's stores if the craft has one. The craft's reserved list (<c>Craft::getSoldierItems</c>) is derived from the layouts of the soldiers aboard and not saved,
    /// so the move has no state to keep for it.
    /// </summary>
    private void MoveLayoutToStores(BaseState owner, SoldierPersonalState personal)
    {
        if (personal.EquipmentLayout.Count == 0) return;
        var craftIndex = CraftIndex(owner, personal.CraftId, personal.CraftType);
        if (craftIndex < 0) return;
        var logistics = owner.Crafts[craftIndex].Logistics;
        var items = new Dictionary<string, int>(logistics.Items, StringComparer.Ordinal);
        var rules = _content.RuntimeRules;
        void Move(string type)
        {
            if (type.Length == 0 || items.GetValueOrDefault(type) <= 0 || !rules.Items.TryGet(type, out var handle)) return;
            AddToStores(owner, handle, 1);
            if (--items[type] <= 0) items.Remove(type);
        }
        foreach (var type in LayoutItems(personal)) Move(type);
        SetCraftItems(owner, craftIndex, items);
    }

    /// <summary>
    /// <c>Soldier::autoMoveEquipment</c> for a command, on copies: between the craft and the stores, with nothing lost where a stock is full (an overflow refuses the command, by
    /// <see cref="PlanRefusal"/>), as the command can wait and the debriefing cannot. Returns what the craft then holds.
    /// </summary>
    private Dictionary<string, int> MoveLayout(IReadOnlyDictionary<string, int> craft, Dictionary<RuleHandle<ItemRuleFamily>, int> stock, SoldierPersonalState personal, bool toStores)
    {
        var items = new Dictionary<string, int>(craft, StringComparer.Ordinal);
        foreach (var type in LayoutItems(personal))
        {
            if (!_content.RuntimeRules.Items.TryGet(type, out var handle)) continue;
            var held = items.GetValueOrDefault(type);
            if ((toStores ? held : stock.GetValueOrDefault(handle)) <= 0) continue;
            ChangeStock(stock, handle, toStores ? 1 : -1);
            held = checked(held + (toStores ? -1 : 1));
            if (held == 0) items.Remove(type);
            else items[type] = held;
        }
        return items;
    }

    private static IEnumerable<string> LayoutItems(SoldierPersonalState personal) =>
        personal.EquipmentLayout.SelectMany(static item => item.Fixed ? item.AmmoItems : item.AmmoItems.Prepend(item.ItemType));

    private static void SetCraftItems(BaseState owner, int craftIndex, Dictionary<string, int> items) =>
        owner.Crafts[craftIndex] = owner.Crafts[craftIndex] with
        { Logistics = owner.Crafts[craftIndex].Logistics with { Items = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(items) } };

    /// <summary>
    /// <c>canSpawnInstantEvent</c> and the window's <c>eventLogic</c>: runs the event on the campaign now, with what it notified (the window it opened) in <paramref name="notifications"/>. False when research
    /// interrupted the event.
    /// </summary>
    internal bool SpawnInstantEvent(string ruleId, List<ICampaignEvent> notifications, bool provesAdhocMissions = false)
    {
        var effects = new TimeEffects(this) { ProvesAdhocMissions = provesAdhocMissions };
        var ran = _handlers.Operation<ICampaignEventScheduling>().SpawnInstant(ruleId, effects);
        if (effects.Events is { } raised) notifications.AddRange(raised);
        return ran;
    }

    /// <summary>
    /// Whether the event could not be run on a copy of the campaign as it stands (a payload the port cannot bound, a full history, an ad hoc script it refuses, a city-specific event with no region): the reason,
    /// or null. The copy holds no battle and the stream is put back, so nothing changes. The debriefing asks it for every event the mission may spawn before it changes anything; the campaign the event
    /// meets draws anew, for which its lists and its ad hoc mission scripts are proved for every draw (<see cref="TimeEffects.ProvesAdhocMissions"/>), and has the debriefing's changes (funds, stores, score), so only a failure that depends on them (an arithmetic overflow at the limit) is left to meet.
    /// </summary>
    internal string? InstantEventReason(string ruleId)
    {
        return _random.WithStreamRestored(() =>
        {
            try
            {
                // The copy holds no battle (the real event runs with it still attached, deleted only afterwards); no payload reads the battle.
                var shadow = CreateShadow(withoutBattle: true);
                shadow.SpawnInstantEvent(ruleId, [], provesAdhocMissions: true);
                return (string?)null;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                return InputRefusal(error, "the event's payload");
            }
        });
    }
}
