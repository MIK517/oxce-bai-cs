using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private static bool FollowsUfo(WorldTargetReference? target, UfoSnapshot ufo) =>
        target is { Kind: WorldTargetKind.Ufo } reference &&
        (reference.UniqueId > 0 ? reference.UniqueId == ufo.UniqueId : reference.Id == ufo.Id);

    // Craft::getNumTotalUnits counts assigned soldiers plus vehicle instances.
    // AllowLanding and the equipment option belong to the later arrival caller.
    private bool CraftHasUnits(CampaignState.BaseState owner, CampaignState.CraftState craft, CraftLogisticsState state)
    {
        if (state.Vehicles.Count != 0) return true;
        var type = campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule);
        return owner.Soldiers.Any(soldier => soldier.Personal is { } personal &&
            personal.CraftType == type && personal.CraftId == craft.Id);
    }

    /// <summary>
    /// The craft followers of a UFO that became a site: <c>Craft::setDestination</c> to the site, or home when the craft has
    /// nobody aboard and the UFO is dormant.
    /// </summary>
    private void TransferUfoSiteFollowers(UfoSnapshot ufo, MissionSiteSnapshot site, bool dormant)
    {
        var rules = campaign.Content.RuntimeRules;
        var target = new WorldTargetReference(WorldTargetKind.MissionSite, MarkerName(site.DeploymentId),
            site.Id, site.Longitude, site.Latitude);
        foreach (var owner in campaign.BaseStates)
            for (var index = 0; index < owner.Crafts.Count; index++)
            {
                var craft = owner.Crafts[index];
                if (craft.Logistics is not { } state || !FollowsUfo(state.Destination, ufo)) continue;
                var units = CraftHasUnits(owner, craft, state);
                if (!units && !dormant) continue;
                if (!CraftLogistics.TryEffectiveSpeedMaximum(rules.Crafts[craft.Rule].Value,
                        state.Weapons, rules, out var maximum))
                    throw new UnsupportedTickException(SpeedRangeReason);
                owner.Crafts[index] = craft with
                { Logistics = SetDestination(state, maximum, units ? target : BaseReference(owner)) };
            }
    }
}
