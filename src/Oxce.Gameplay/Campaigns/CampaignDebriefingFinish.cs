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
    /// <c>btnOkClick</c>'s loop over the base's soldiers: a soldier with a craft who is wounded leaves it (<c>setCraftAndMoveEquipment(nullptr, ...)</c>; the port keeps no equipment reserved for a craft, so
    /// only the assignment changes). Returns the number of soldiers who left.
    /// </summary>
    internal int RemoveWoundedFromCrafts(BaseState owner)
    {
        var campaign = _content.RuntimeRules.Campaign;
        var left = 0;
        for (var index = 0; index < owner.Soldiers.Count; index++)
        {
            var soldier = owner.Soldiers[index];
            if (soldier.Personal is not { CraftType.Length: > 0 } personal || !SoldierReadiness.IsWounded(personal, campaign.ManaWoundThreshold, campaign.HealthWoundThreshold)) continue;
            owner.Soldiers[index] = soldier with { Personal = personal with { CraftType = "", CraftId = 0 } };
            left++;
        }
        return left;
    }

    /// <summary>
    /// <c>canSpawnInstantEvent</c> and the window's <c>eventLogic</c>: runs the event on the campaign now, with what it notified (the window it opened) in <paramref name="notifications"/>. False when research
    /// interrupted the event.
    /// </summary>
    internal bool SpawnInstantEvent(string ruleId, List<ICampaignEvent> notifications)
    {
        var effects = new TimeEffects(this);
        var ran = _handlers.Operation<ICampaignEventScheduling>().SpawnInstant(ruleId, effects);
        if (effects.Events is { } raised) notifications.AddRange(raised);
        return ran;
    }

    /// <summary>
    /// Whether the event could not be run on a copy of the campaign as it stands (a payload the port cannot bound, a full history, an ad hoc script it refuses, a city-specific event with no region): the reason,
    /// or null. The copy holds no battle and the stream is put back, so nothing changes. The debriefing asks it for every event the mission may spawn before it changes anything; the campaign the event
    /// meets has the debriefing's changes (funds, stores, score), so only a failure that depends on them (an arithmetic overflow at the limit) is left to meet.
    /// </summary>
    internal string? InstantEventReason(string ruleId)
    {
        return _random.WithStreamRestored(() =>
        {
            try
            {
                // The copy holds no battle (the real event runs with it still attached, deleted only afterwards); no payload reads the battle.
                var shadow = CreateShadow(withoutBattle: true);
                shadow.SpawnInstantEvent(ruleId, []);
                return (string?)null;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                return error.Message;
            }
        });
    }
}
