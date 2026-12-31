using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>GeoscapeState::processMissionSite's half-hour timer and follower branch.</summary>
internal readonly record struct SiteTimerTransition(bool Remove, int SecondsRemaining, int Score,
    bool ReturnFollowers, bool LostAlert);

internal static class WorldSiteTimer
{
    internal static SiteTimerTransition Advance(int secondsRemaining, bool followed, bool despawnEvenIfTargeted,
        int points, int despawnPenalty)
    {
        if (secondsRemaining < 0) throw new InvalidDataException("Mission site timer cannot be negative.");
        var remove = secondsRemaining < 30 * 60;
        var remaining = remove ? secondsRemaining : secondsRemaining - 30 * 60;
        var returnFollowers = remove && followed && despawnEvenIfTargeted;
        if (remove && followed && !despawnEvenIfTargeted) remove = false;
        return new SiteTimerTransition(remove, remaining, remove ? despawnPenalty : points,
            returnFollowers, returnFollowers);
    }
}

internal sealed partial class CampaignWorld
{
    private const string SiteUfoFollowerBoundary =
        "A despawning mission site has a UFO follower with no original waypoint to return to.";

    private const string SiteUfoLiftReason = "The UFO of an expiring mission site already flies or is destroyed.";

    private void RegisterSiteOperations(CampaignCapabilityRegistry registry)
    {
        registry.Timed(CampaignTimeTrigger.OneHour, CampaignTimeOrder.HourWorldSiteDiscovery,
            "mission site discovery", DiscoverSiteHourly);
        registry.Timed(CampaignTimeTrigger.ThirtyMinutes, CampaignTimeOrder.ThirtyMinutesWorldSites,
            "mission site activity and expiry", AdvanceSites);
    }

    private MissionSiteSnapshot? FirstSiteDiscoveredThisTick(CampaignTimeTrigger highest) =>
        highest >= CampaignTimeTrigger.OneHour ? _sites.Find(site => !site.Detected) : null;

    private static int SiteSecondsAfterDiscovery(MissionSiteSnapshot site, MissionSiteSnapshot? first) =>
        first is null || site.Detected ? site.SecondsRemaining :
        ReferenceEquals(site, first) ? Math.Max(3600, site.SecondsRemaining) : checked(site.SecondsRemaining + 3600);

    private void DiscoverSiteHourly(CampaignState.TimeEffects effects)
    {
        var first = FirstSiteDiscoveredThisTick(CampaignTimeTrigger.OneHour);
        if (first is null) return;
        for (var index = 0; index < _sites.Count; index++)
        {
            var site = _sites[index];
            if (site.Detected) continue;
            _sites[index] = site with
            {
                Detected = ReferenceEquals(site, first),
                SecondsRemaining = SiteSecondsAfterDiscovery(site, first),
            };
        }
        effects.Notify(new MissionSiteDetected(first.Id, MarkerName(first.DeploymentId))
        {
            Sound = campaign.Content.RuntimeRules.AlienDeployments.TryGet(first.DeploymentId, out var handle)
                ? campaign.Content.RuntimeRules.AlienDeployments[handle].Value.AlertSound : -1,
        });
    }

    private void AdvanceSites(CampaignState.TimeEffects effects)
    {
        if (_sites.Count == 0) return;
        var rules = campaign.Content.RuntimeRules;
        var counterChanges = new List<CustomCounterChange>(6);
        for (var index = 0; index < _sites.Count;)
        {
            var site = _sites[index];
            var mission = rules.AlienMissions.GetRequiredValue(site.MissionRuleId);
            var deployment = rules.AlienDeployments.GetRequiredValue(site.DeploymentId);
            var transition = WorldSiteTimer.Advance(site.SecondsRemaining, SiteHasFollowers(site),
                mission.DespawnEvenIfTargeted, deployment.Points, deployment.DespawnPenalty);
            if (transition.ReturnFollowers)
            {
                ReturnSiteCraftFollowers(site);
                effects.Notify(new MissionSiteLost(site.Id, MarkerName(site.DeploymentId), site.Name));
            }
            if (transition.Remove)
            {
                campaign.MissionResearch.Grant(deployment.UnlockedResearchOnDespawnId, site.DeploymentId);
                counterChanges.Clear();
                AddSiteCounterChanges(counterChanges, deployment);
                foreach (var change in counterChanges) campaign.CustomCounters.Apply(change);
                SpawnSiteDespawnEvent(deployment, effects);
            }
            ScoreUfoActivity(site.Position, transition.Score, rules);
            if (transition.Remove && site.UfoUniqueId != 0)
            {
                var ufoIndex = UfoIndex(site.UfoUniqueId);
                // AlienMission::ufoLifting asserts on a flying and on a destroyed UFO; only a save can link one, or a landed or
                // a crashed one (ADR 0045). A site names no UFO that is gone: ClearLinksToRemovedUfos, RemoveDestroyedUfos.
                _ufos[ufoIndex] = ufoIndex < 0 ? throw new UnsupportedTickException(SiteUfoLiftReason) : _ufos[ufoIndex].Status switch
                {
                    UfoStatus.IgnoreMe or UfoStatus.Landed => LiftUfo(_ufos[ufoIndex], fromSite: true),
                    UfoStatus.Crashed => WorldCrashedUfo.Lifted(_ufos[ufoIndex]),
                    _ => throw new UnsupportedTickException(SiteUfoLiftReason),
                };
            }
            if (transition.Remove)
            {
                for (var ufoIndex = 0; ufoIndex < _ufos.Count; ufoIndex++)
                    if (FollowsSite(_ufos[ufoIndex].Destination, site))
                    {
                        // Target::~Target leaves such a UFO heading for the deleted site (ADR 0045).
                        if (_ufos[ufoIndex].OriginalWaypoint is null) throw new UnsupportedTickException(SiteUfoFollowerBoundary);
                        _ufos[ufoIndex] = RestoreUfoOriginalWaypoint(_ufos[ufoIndex]);
                    }
                _sites.RemoveAt(index);
            }
            else _sites[index++] = site with { SecondsRemaining = transition.SecondsRemaining };
        }
    }

    /// <summary>
    /// A site whose UFO a debriefing or the end of a retaliation took away names none from then on, as after a load. Only a save
    /// can link a UFO that they take; the reference keeps a pointer to the deleted one.
    /// </summary>
    private void ClearLinksToRemovedUfos()
    {
        for (var index = 0; index < _sites.Count; index++)
            if (_sites[index].UfoUniqueId != 0 && UfoIndex(_sites[index].UfoUniqueId) < 0) _sites[index] = _sites[index] with { UfoUniqueId = 0 };
    }

    private bool SiteExpiresThisTick(MissionSiteSnapshot site, CampaignTimeTrigger highest)
    {
        if (highest < CampaignTimeTrigger.ThirtyMinutes || site.SecondsRemaining >= 30 * 60 ||
            highest >= CampaignTimeTrigger.OneHour && !site.Detected) return false;
        var key = (site.DeploymentId, site.Id, highest);
        if (_pass.SiteExpiryForecast.TryGetValue(key, out var expires)) return expires;
        var rule = campaign.Content.RuntimeRules.AlienMissions[
            campaign.Content.RuntimeRules.AlienMissions.GetRequired(site.MissionRuleId)].Value;
        // Dormant UFO projections revisit the sites, so each site's followers are looked for once in a pass.
        expires = rule.DespawnEvenIfTargeted || !SiteHasFollowers(site);
        _pass.SiteExpiryForecast.Add(key, expires);
        return expires;
    }

    /// <summary>The site's despawn event: AlienDeployment::chooseDespawnEvent, then an instant event.</summary>
    private void SpawnSiteDespawnEvent(RuntimeAlienDeploymentRule deployment, CampaignState.TimeEffects effects) =>
        SpawnInstantEvent(WorldAlienMissionGeneration.Choose(deployment.DespawnEvents, campaign.Random, MissionSiteWeightsReason), effects);

    internal static UfoSnapshot RestoreUfoOriginalWaypoint(UfoSnapshot ufo) => WorldHunting.Restore(ufo);

    // Pure forecast for handlers that run after the half-hour site loop: ten-minute
    // base detection, five-second flight and craft interception/deployment guards.
    private UfoSnapshot UfoAfterTimedTransitions(UfoSnapshot ufo, CampaignTimeTrigger highest)
    {
        ufo = WorldCrashedUfo.FiveSeconds(highest >= CampaignTimeTrigger.ThirtyMinutes ? WorldCrashedUfo.HalfHour(ufo) : ufo);
        if (highest < CampaignTimeTrigger.ThirtyMinutes) return ufo;
        if (ufo.Status is UfoStatus.Flying or UfoStatus.Destroyed && ufo.Destination?.Kind != WorldTargetKind.MissionSite) return ufo;
        foreach (var site in _sites)
        {
            if (!SiteExpiresThisTick(site, highest)) continue;
            if (site.UfoUniqueId == ufo.UniqueId)
            {
                if (ufo.Status == UfoStatus.Crashed) ufo = WorldCrashedUfo.Lifted(ufo);
                else if (ufo.Status is UfoStatus.IgnoreMe or UfoStatus.Landed &&
                         TryLiftUfo(ufo, fromSite: true, out var lifted, out _)) ufo = lifted;
            }
            if (FollowsSite(ufo.Destination, site)) ufo = RestoreUfoOriginalWaypoint(ufo);
        }
        return ufo;
    }

    private bool SiteHasFollowers(MissionSiteSnapshot site)
    {
        return campaign.BaseStates.Any(owner => owner.Crafts.Any(craft => FollowsSite(craft.Logistics.Destination, site))) ||
            _ufos.Any(ufo => FollowsSite(ufo.Destination, site));
    }

    private bool FollowsSite(WorldTargetReference? target, MissionSiteSnapshot site) =>
        target is { Kind: WorldTargetKind.MissionSite } reference && reference.Id == site.Id &&
        reference.TypeId == MarkerName(site.DeploymentId);

    private static void AddSiteCounterChanges(List<CustomCounterChange> changes, RuntimeAlienDeploymentRule deployment)
    {
        if (deployment.CounterDespawn.Length != 0) changes.Add(new(deployment.CounterDespawn, true));
        if (deployment.CounterFailure.Length != 0) changes.Add(new(deployment.CounterFailure, true));
        if (deployment.CounterAll.Length != 0) changes.Add(new(deployment.CounterAll, true));
        if (deployment.DecreaseCounterDespawn.Length != 0) changes.Add(new(deployment.DecreaseCounterDespawn, false));
        if (deployment.DecreaseCounterFailure.Length != 0) changes.Add(new(deployment.DecreaseCounterFailure, false));
        if (deployment.DecreaseCounterAll.Length != 0) changes.Add(new(deployment.DecreaseCounterAll, false));
    }

    private bool ReturnsFromSiteBeforeMovement(WorldTargetReference destination, CampaignTimeTrigger highest) =>
        _sites.Any(site => FollowsSite(destination, site) && site.SecondsRemaining < 30 * 60 &&
            !(highest >= CampaignTimeTrigger.OneHour && !site.Detected) &&
            campaign.Content.RuntimeRules.AlienMissions[
                campaign.Content.RuntimeRules.AlienMissions.GetRequired(site.MissionRuleId)].Value.DespawnEvenIfTargeted);

    private void ReturnSiteCraftFollowers(MissionSiteSnapshot site)
    {
        var rules = campaign.Content.RuntimeRules;
        foreach (var owner in campaign.BaseStates)
            for (var index = 0; index < owner.Crafts.Count; index++)
            {
                var craft = owner.Crafts[index];
                if (craft.Logistics is not { } state || !FollowsSite(state.Destination, site)) continue;
                if (!CraftLogistics.TryEffectiveSpeedMaximum(rules.Crafts[craft.Rule].Value,
                        state.Weapons, rules, out var speed))
                    throw new UnsupportedTickException(SpeedRangeReason);
                owner.Crafts[index] = craft with { Logistics = SetDestination(state, speed, BaseReference(owner)) with { Status = state.Status } };
            }
    }
}
