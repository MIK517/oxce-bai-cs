using Oxce.Gameplay.Campaigns.World.Interception;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal interface ICampaignCraftRemoval
{
    /// <summary>
    /// Why the crafts may not be removed: a craft that follows one needs a speed to return with, and a UFO that hunts one a waypoint
    /// to go back to. It looks once at each craft and UFO, so it has no budget (ADR 0058).
    /// </summary>
    string? PlanReason(IReadOnlyList<(string TypeId, int Id)> targets);
    void Removed(string typeId, int id, CampaignState.TimeEffects? effects);
    /// <summary>
    /// Closes the windows whose craft is no longer at its base. <see cref="Removed"/> does so itself; a sale and a transfer from
    /// the hangar, which report no removal, ask for it once the craft is gone.
    /// </summary>
    void CloseInterceptionsOfRemovedCrafts();
    string? ForecastFollowers(IReadOnlyDictionary<int, List<CampaignState.CraftState>> crafts,
        string typeId, int id, ref long work);
}

internal sealed partial class CampaignWorld : ICampaignCraftRemoval
{
    private void RegisterCraftRemoval(CampaignCapabilityRegistry registry)
    {
        registry.Operation<ICampaignCraftRemoval>(this);
        registry.Preflight(CampaignPreflightOrder.ProductionCraftTargets, "craft target removal", (_, highest, _) =>
        {
            long work = 0;
            if (campaign.ProductionPreflight.CraftRemovalWork(_ufos.Count, highest, ref work, out var types) is { } reason) return reason;
            if (types.Count == 0) return null;
            List<(string TypeId, int Id)> targets = [];
            foreach (var owner in campaign.BaseStates)
            {
                foreach (var craft in owner.Crafts)
                {
                    var type = campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule);
                    if (types.Contains(type)) targets.Add((type, craft.Id));
                }
                foreach (var transfer in owner.Transfers)
                    if (!transfer.Delivered && transfer.Hours <= 1 && transfer.Craft is { } craft && types.Contains(craft.RuleId))
                        targets.Add((craft.RuleId, craft.Id));
            }
            return ((ICampaignCraftRemoval)this).PlanReason(targets);
        });
    }

    string? ICampaignCraftRemoval.PlanReason(IReadOnlyList<(string TypeId, int Id)> targets)
    {
        if (targets.Count == 0) return null;
        var keys = targets.ToHashSet();
        foreach (var owner in campaign.BaseStates)
        {
            foreach (var craft in owner.Crafts)
                if (craft.Logistics is { Destination: { Kind: WorldTargetKind.Craft } target } state && keys.Contains((target.TypeId, target.Id)) &&
                    RemovedFollowerReason(owner, campaign.Content.RuntimeRules.Crafts[craft.Rule].Value, state) is { } reason)
                    return reason;
            foreach (var transfer in owner.Transfers)
                if (!transfer.Delivered && transfer.Hours <= 1 && transfer.Craft is { Logistics: { Destination: { Kind: WorldTargetKind.Craft } target } state } arriving &&
                    keys.Contains((target.TypeId, target.Id)) && RemovedFollowerReason(owner,
                        campaign.Content.RuntimeRules.Crafts.GetRequiredValue(arriving.RuleId), state) is { } reason)
                    return reason;
        }
        foreach (var ufo in _ufos)
            if (ufo.Destination is { Kind: WorldTargetKind.Craft } target && keys.Contains((target.TypeId, target.Id)) &&
                (ufo.Hunting || ufo.Escorting) && ufo.OriginalWaypoint is not { IsNormalized: true })
                return HuntStateReason;
        return null;
    }

    // The reference ends such a fight in its next step, as the craft no longer heads for the UFO (DogfightState::update), or keeps a
    // dangling pointer to a craft that was sold or used up. A window left here would find no craft (ADR 0058).
    void ICampaignCraftRemoval.CloseInterceptionsOfRemovedCrafts()
    {
        if (_interceptions.Count == 0 && _pendingInterceptions.Count == 0) return;
        _interceptions.RemoveAll(CraftIsGone);
        // A hunter attacked the craft in this tick, and later in the same pass of the UFOs a missile destroyed the craft's base. Such
        // a window has no waiting message yet: only the pass of the crafts adds these, and there a craft is lost before its window opens.
        _pendingInterceptions.RemoveAll(CraftIsGone);

        bool CraftIsGone(Dogfight dogfight) => dogfight.Craft.Key is InterceptionCraftKey key &&
            !TryFindCraft(key.BaseId, key.TypeId, key.Id, out _, out _);
    }

    void ICampaignCraftRemoval.Removed(string typeId, int id, CampaignState.TimeEffects? effects)
    {
        ((ICampaignCraftRemoval)this).CloseInterceptionsOfRemovedCrafts();
        foreach (var owner in campaign.BaseStates)
            for (var index = 0; index < owner.Crafts.Count; index++)
            {
                var craft = owner.Crafts[index];
                if (craft.Logistics is not { Destination: { Kind: WorldTargetKind.Craft } target } state ||
                    target.TypeId != typeId || target.Id != id) continue;
                var returned = ReturnRemovedCraftFollower(owner, craft, state);
                owner.Crafts[index] = craft with { Logistics = returned };
                effects?.Notify(new CraftTargetLost(owner.Id, campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule), craft.Id, target, true));
            }
        for (var index = 0; index < _ufos.Count; index++)
        {
            var ufo = _ufos[index];
            if (ufo.Destination is { Kind: WorldTargetKind.Craft } target && target.TypeId == typeId && target.Id == id &&
                (ufo.Hunting || ufo.Escorting)) _ufos[index] = WorldHunting.Restore(ufo);
        }
    }

    string? ICampaignCraftRemoval.ForecastFollowers(IReadOnlyDictionary<int, List<CampaignState.CraftState>> crafts,
        string typeId, int id, ref long work)
    {
        foreach (var owner in campaign.BaseStates)
        {
            var sources = crafts[owner.Id];
            work += sources.Count;
            if (work > MaximumWorldWork) return ForecastLimits.CraftTargetRemovalWork;
            for (var index = 0; index < sources.Count; index++)
            {
                var craft = sources[index];
                if (craft.Logistics is not { Destination: { Kind: WorldTargetKind.Craft } target } state ||
                    target.TypeId != typeId || target.Id != id) continue;
                if (!CraftLogistics.TryEffectiveSpeedMaximum(campaign.Content.RuntimeRules.Crafts[craft.Rule].Value,
                    state.Weapons, campaign.Content.RuntimeRules, out _)) return SpeedRangeReason;
                sources[index] = craft with { Logistics = ReturnRemovedCraftFollower(owner, craft, state) };
            }
        }
        return null;
    }

    private string? RemovedFollowerReason(CampaignState.BaseState owner, RuntimeCraftRule rule, CraftLogisticsState state)
    {
        return CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons, campaign.Content.RuntimeRules, out _) ? null : SpeedRangeReason;
    }

    private CraftLogisticsState ReturnRemovedCraftFollower(CampaignState.BaseState owner, CampaignState.CraftState craft, CraftLogisticsState state)
    {
        if (!CraftLogistics.TryEffectiveSpeedMaximum(campaign.Content.RuntimeRules.Crafts[craft.Rule].Value,
            state.Weapons, campaign.Content.RuntimeRules, out var maximum))
            throw new UnsupportedTickException(SpeedRangeReason);
        return SetDestination(state, maximum, BaseReference(owner)) with { Status = state.Status };
    }
}
