using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns.World.Interception;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>
/// The world's part of <c>DebriefingState::prepareDebriefing</c> (Phase 7 branch 7 S3): the crafts and bases of the battle go home or are damaged, the mission site, the UFO
/// and the alien base of the battlescape are resolved, with the aliens' retaliation for a lost landed UFO. The battle asks it in the reference's order
/// (<see cref="ICampaignDebriefingWorld"/>).
/// </summary>
internal sealed partial class CampaignWorld : ICampaignDebriefingWorld
{
    private void RegisterDebriefing(CampaignCapabilityRegistry registry) => registry.Operation<ICampaignDebriefingWorld>(this);

    string? ICampaignDebriefingWorld.Refusal(bool aborted, bool anySurvivor)
    {
        var rules = campaign.Content.RuntimeRules;
        var anyBattleBase = false;
        foreach (var owner in campaign.BaseStates)
        {
            anyBattleBase |= owner.InBattlescape;
            foreach (var craft in owner.Crafts)
            {
                if (craft.Logistics is not { } state) continue;
                anyBattleBase |= state.InBattlescape;
                // A craft that goes home needs its speed: the craft in the battle, and the ones bound for what is going or is in the battle's way.
                if ((state.InBattlescape || GoesHomeWithTheBattle(state.Destination, owner)) &&
                    !CraftLogistics.TryEffectiveSpeedMaximum(rules.Crafts[craft.Rule].Value, state.Weapons, rules, out _))
                    return SpeedRangeReason;
            }
        }
        // The reference throws on an iron man game that has neither a base nor a craft in the battlescape.
        if (!anyBattleBase && campaign.Identity.Ironman) return "The save is corrupted: no base or craft is in the battlescape.";
        // SavedGame::stopHuntingXcomCrafts runs for every defended base whatever the outcome (DebriefingState.cpp:1206), while stopHuntingXcomCraft needs a craft
        // that may be lost on the ground: an aborted mission or one with no survivor (a won one keeps it). Both throw for a hunter with no original waypoint.
        foreach (var owner in campaign.BaseStates)
        {
            foreach (var craft in owner.Crafts)
            {
                if (!owner.InBattlescape && (craft.Logistics is not { InBattlescape: true } || !aborted && anySurvivor)) continue;
                var type = rules.Crafts.GetExternalId(craft.Rule);
                foreach (var ufo in _ufos)
                    if (FollowsCraft(ufo.Destination, type, craft.Id) && ufo.OriginalWaypoint is not { IsNormalized: true }) return HuntStateReason;
            }
        }
        // The UFO that waited on the mission site takes off again after a failed or aborted mission: the lift needs its destination and a speed the port can work out.
        if (_sites.Find(static site => site.InBattlescape) is { UfoUniqueId: not 0 } waiting && UfoIndex(waiting.UfoUniqueId) is var waitingIndex and >= 0 &&
            _ufos[waitingIndex] is { Status: UfoStatus.Landed or UfoStatus.IgnoreMe } waitingUfo &&
            (waitingUfo.Destination is null || !TryLiftUfo(waitingUfo, fromSite: true, out _, out _)))
            return "The UFO waiting on the mission site cannot take off again.";
        if (_ufos.Find(static ufo => ufo.InBattlescape) is not { } battleUfo) return null;
        // ~Ufo lowers its mission's live count without a guard; the port's tick takes a count past zero as corrupt, and so does the debriefing (a landed UFO that takes off stays).
        var removed = battleUfo.Status != UfoStatus.Landed || !aborted && anySurvivor;
        if (removed && _missions.Find(candidate => candidate.Id == battleUfo.MissionId) is { LiveUfos: <= 0 }) return "Destroyed UFO count exceeds its mission's live count.";
        if (battleUfo.Status == UfoStatus.Landed && !aborted && anySurvivor && campaign.MonthsPassed > -1)
        {
            // The retaliation and the damage's interrupt roll run on overlays first, with the stream put back.
            var state = campaign.Random.State;
            try
            {
                var forecast = new InterceptionWorld(this, forecast: true, []);
                var craftBase = campaign.BaseStates.FirstOrDefault(static owner => owner.Crafts.Any(static craft => craft.Logistics is { InBattlescape: true }));
                LandedUfoLoss(forecast, CreateInterceptionUfo(battleUfo), craftBase?.Id ?? -1);
                return forecast.Reason;
            }
            finally
            {
                campaign.Random.Restore(state);
            }
        }
        return null;
    }

    /// <summary>
    /// Whether a craft bound for <paramref name="destination"/> is sent home by the debriefing: the target is the battle's craft, UFO, mission site or alien base, or (for
    /// a base defense) a craft of the defended base. A wider net than the destroyed or removed targets alone, never narrower.
    /// </summary>
    private bool GoesHomeWithTheBattle(WorldTargetReference? destination, CampaignState.BaseState owner)
    {
        if (destination is null) return false;
        var rules = campaign.Content.RuntimeRules;
        return destination.Kind switch
        {
            WorldTargetKind.Ufo => TargetUfo(destination) is { InBattlescape: true },
            WorldTargetKind.MissionSite => _sites.Any(candidate => candidate.InBattlescape && FollowsSite(destination, candidate)),
            WorldTargetKind.AlienBase => _alienBases.Any(candidate => candidate.InBattlescape && candidate.Id == destination.Id),
            WorldTargetKind.Craft => campaign.BaseStates.Any(candidateOwner => candidateOwner.Crafts.Any(candidate =>
                (candidateOwner.InBattlescape || candidate.Logistics is { InBattlescape: true }) && FollowsCraft(destination, rules.Crafts.GetExternalId(candidate.Rule), candidate.Id))),
            _ => false,
        };
    }

    DebriefingSite ICampaignDebriefingWorld.PassBases(Func<int, int, bool> demolished)
    {
        var rules = campaign.Content.RuntimeRules;
        var site = DebriefingSite.None;
        foreach (var owner in campaign.BaseStates)
        {
            for (var index = 0; index < owner.Crafts.Count; index++)
            {
                var craft = owner.Crafts[index];
                if (craft.Logistics is not { } state) continue;
                if (state.InBattlescape)
                {
                    var type = rules.Crafts.GetExternalId(craft.Rule);
                    site = WithPlace(site with { BaseId = owner.Id, CraftType = type, CraftId = craft.Id }, new WorldPosition(state.Longitude, state.Latitude));
                    if (state.Destination is { } destination) site = MarkTarget(site, destination);
                    // Craft::returnToBase, setMissionComplete and setInBattlescape(false), then the crafts that follow it go home.
                    owner.Crafts[index] = craft with { Logistics = ReturnRemovedCraftFollower(owner, craft, state) with { MissionComplete = true, InBattlescape = false } };
                    ReturnCraftFollowers(type, craft.Id);
                }
                else if (state.Destination is { } bound && (bound.Kind == WorldTargetKind.Ufo && TargetUfo(bound) is { InBattlescape: true } ||
                    bound.Kind == WorldTargetKind.MissionSite && _sites.Any(candidate => candidate.InBattlescape && FollowsSite(bound, candidate))))
                    owner.Crafts[index] = craft with { Logistics = ReturnRemovedCraftFollower(owner, craft, state) };
            }
            // A base defense: the base has no craft in the battle.
            if (!owner.InBattlescape) continue;
            owner.InBattlescape = false;
            site = WithPlace(site with { BaseId = owner.Id, Target = WorldTargetReference.BaseType, BaseDefense = true }, new WorldPosition(owner.Longitude, owner.Latitude));
            // The UFO above the base is the attacker.
            foreach (var ufo in _ufos)
                if (WorldGeometry.AreSame(ufo.Longitude, owner.Longitude) && WorldGeometry.AreSame(ufo.Latitude, owner.Latitude))
                {
                    site = site with { Ufo = ufo.RuleId, AlienRace = FindMission(ufo.MissionId)?.Race ?? "" };
                    break;
                }
            // Base::cleanupDefenses(false) empties lists the port does not keep: the defenses come from the base's facilities and the vehicles taken from the
            // stores are the battle's to bring back (the debriefing's recovery).
            StopHuntingBaseCrafts(owner);
            var hit = owner.Facilities.Where(facility => demolished(facility.X, facility.Y)).ToArray();
            campaign.DamageDemolishedFacilities(owner, hit, lost => ((ICampaignCraftRemoval)this).Removed(rules.Crafts.GetExternalId(lost.Rule), lost.Id, null));
        }
        return site;
    }

    (int? IgnoredUfo, string Race)? ICampaignDebriefingWorld.RemoveMissionSite()
    {
        var index = _sites.FindIndex(static site => site.InBattlescape);
        if (index < 0) return null;
        var site = _sites[index];
        // MissionSite::setUfo(nullptr) first: the UFO that waited on the site is the debriefing's to lift or remove.
        int? ignored = site.UfoUniqueId != 0 && UfoIndex(site.UfoUniqueId) >= 0 ? site.UfoUniqueId : null;
        // delete: Target::~Target sends the crafts that follow it home and stops the UFOs that follow it.
        ReturnSiteCraftFollowers(site);
        for (var ufoIndex = 0; ufoIndex < _ufos.Count; ufoIndex++)
            if (FollowsSite(_ufos[ufoIndex].Destination, site)) _ufos[ufoIndex] = RestoreUfoOriginalWaypoint(_ufos[ufoIndex]);
        _sites.RemoveAt(index);
        return (ignored, site.Race);
    }

    DebriefingUfo? ICampaignDebriefingWorld.ResolveUfo(bool aborted, bool anySurvivor, int craftBaseId)
    {
        var index = _ufos.FindIndex(static ufo => ufo.InBattlescape);
        if (index < 0) return null;
        var ufo = _ufos[index] with { InBattlescape = false };
        var result = new DebriefingUfo(ufo.RuleId, campaign.MonthsPassed != -1 ? FindMission(ufo.MissionId)?.Race ?? "" : null);
        _ufos[index] = ufo;
        // If X-COM failed to secure the landing zone, the UFO takes off at once and goes on with its mission.
        if (ufo.Status == UfoStatus.Landed && (aborted || !anySurvivor))
        {
            _ufos[index] = ufo with { SecondsRemaining = 5 };
            return result;
        }
        if (campaign.MonthsPassed > -1 && ufo.Status == UfoStatus.Landed) LandedUfoLoss(new InterceptionWorld(this, forecast: false, []), CreateInterceptionUfo(ufo), craftBaseId);
        DeleteUfo(_ufos.FindIndex(candidate => candidate.UniqueId == ufo.UniqueId));
        return result;
    }

    void ICampaignDebriefingWorld.IncreaseVehiclesLost() => _vehiclesLost = unchecked(_vehiclesLost + 1);

    /// <summary>
    /// The craft lost on the ground (<c>DebriefingState.cpp:1800-1805</c>): the UFOs hunting it are stopped, its soldiers are unassigned (in every base), it is erased from its base (its
    /// followers go home) and <c>craftLostMission</c> counts it.
    /// </summary>
    void ICampaignDebriefingWorld.LoseCraft(int baseId, string craftType, int craftId)
    {
        var rules = campaign.Content.RuntimeRules;
        var owner = campaign.BaseStates.Single(candidate => candidate.Id == baseId);
        var index = owner.Crafts.FindIndex(craft => craft.Id == craftId && rules.Crafts.GetExternalId(craft.Rule) == craftType);
        for (var ufoIndex = 0; ufoIndex < _ufos.Count; ufoIndex++)
            if (FollowsCraft(_ufos[ufoIndex].Destination, craftType, craftId)) _ufos[ufoIndex] = WorldHunting.RestoreAndAim(_ufos[ufoIndex]);
        foreach (var other in campaign.BaseStates)
            for (var soldier = 0; soldier < other.Soldiers.Count; soldier++)
                if (other.Soldiers[soldier].Personal is { } personal && personal.CraftType == craftType && personal.CraftId == craftId)
                    other.Soldiers[soldier] = other.Soldiers[soldier] with { Personal = personal with { CraftType = "", CraftId = 0 } };
        owner.Crafts.RemoveAt(index);
        ((ICampaignCraftRemoval)this).Removed(craftType, craftId, null);
        _craftLostMission = unchecked(_craftLostMission + 1);
    }

    /// <summary>
    /// The end of a base defense's retaliation (<c>DebriefingState.cpp:2151-2168</c>): the base's mission, else the first retaliation mission of the region, stays in progress when it may
    /// bring more UFOs and the base stands, else it and its UFOs are deleted.
    /// </summary>
    void ICampaignDebriefingWorld.FinishRetaliation(int baseId, string region, bool destroyBase)
    {
        var owner = campaign.BaseStates.Single(candidate => candidate.Id == baseId);
        var mission = owner.RetaliationMissionId is { } id ? FindMission(id) : null;
        if (mission is null && region.Length != 0)
            mission = _missions.FirstOrDefault(candidate => candidate.RegionId == region && MissionRule(candidate).Objective == RuntimeMissionObjective.Retaliation);
        if (!destroyBase && mission is not null && MissionRule(mission).MultiUfoRetaliation)
        {
            var index = _missions.FindIndex(candidate => candidate.Id == mission.Id);
            _missions[index] = _missions[index] with { MultiUfoRetaliationInProgress = true };
            return;
        }
        DeleteRetaliationMission(mission, owner);
    }

    /// <summary>The lost base is removed with its crafts' hunters stopped (<c>DebriefingState.cpp:2179-2192</c>); a campaign before its first month keeps it.</summary>
    void ICampaignDebriefingWorld.RemoveLostBase(int baseId)
    {
        if (campaign.MonthsPassed == -1) return;
        var rules = campaign.Content.RuntimeRules;
        var owner = campaign.BaseStates.Single(candidate => candidate.Id == baseId);
        StopHuntingBaseCrafts(owner);
        _interceptions.RemoveAll(dogfight => dogfight.Craft.Key is InterceptionCraftKey key && key.BaseId == owner.Id);
        _pendingInterceptions.RemoveAll(dogfight => dogfight.Craft.Key is InterceptionCraftKey key && key.BaseId == owner.Id);
        campaign.RemoveBase(owner);
        foreach (var craft in owner.Crafts) ((ICampaignCraftRemoval)this).Removed(rules.Crafts.GetExternalId(craft.Rule), craft.Id, null);
    }

    /// <summary>
    /// The UFO that waited on the mission site (<c>DebriefingState.cpp:2267-2279</c>): <c>ufoLifting</c> takes it off again (a crashed one is gone), or it is destroyed; the reference's
    /// <c>ufoLifting</c> asserts on a flying or destroyed UFO and does nothing.
    /// </summary>
    void ICampaignDebriefingWorld.FinishIgnoredUfo(int uniqueId, bool destroy)
    {
        var index = UfoIndex(uniqueId);
        if (index < 0) return;
        var ufo = _ufos[index];
        if (destroy) _ufos[index] = ufo with { Status = UfoStatus.Destroyed };
        else if (ufo.Status is UfoStatus.Landed or UfoStatus.IgnoreMe) _ufos[index] = LiftUfo(ufo, fromSite: true);
        else if (ufo.Status == UfoStatus.Crashed) _ufos[index] = ufo with { Detected = false, Status = UfoStatus.Destroyed };
    }

    string? ICampaignDebriefingWorld.AlienBaseInBattlescape() => _alienBases.Find(static alienBase => alienBase.InBattlescape)?.Race;

    void ICampaignDebriefingWorld.FinishAlienBase(bool destroy)
    {
        var index = _alienBases.FindIndex(static alienBase => alienBase.InBattlescape);
        if (index < 0) return;
        var alienBase = _alienBases[index];
        if (!destroy)
        {
            _alienBases[index] = alienBase with { InBattlescape = false };
            return;
        }
        // SavedGame::clearLinksForAlienBase, then delete: Target::~Target sends the crafts that follow it home.
        ClearAlienBaseLinks(alienBase);
        ReturnAlienBaseCraftFollowers(alienBase);
        _alienBases.RemoveAt(index);
    }

    /// <summary>
    /// The aliens' loss of a landed UFO (<c>DebriefingState.cpp:1360-1436</c>): with <c>aggressiveRetaliation</c> a retaliation mission may start (<c>AlienMission::ufoShotDown</c>
    /// first, which changes nothing for a landed UFO: ADR 0044), then <c>Ufo::setDamage(damageMax)</c> destroys the UFO and rolls its wave's interrupt chance. With a craft the
    /// retaliation may fall on its base's region; without one it always falls on the mission's region (the odds are drawn first).
    /// </summary>
    private void LandedUfoLoss(InterceptionWorld world, DogfightUfo ufo, int craftBaseId)
    {
        var settings = world.Settings;
        var difficulty = world.Difficulty;
        var coefficient = settings.DifficultyCoefficient(difficulty);
        if (campaign.Options.AggressiveRetaliation)
        {
            var odds = world.MissionRetaliationOdds(ufo);
            if (odds == -1)
            {
                var aggression = world.RetaliationAggression(ufo);
                odds = 100 - (4 * (24 - coefficient) - aggression);
                if (settings.RetaliationTriggerOdds.Count > difficulty) odds = settings.RetaliationTriggerOdds[difficulty] + aggression;
            }
            // Have mercy on beginners.
            if (world.MonthsPassed < settings.DifficultyBasedRetaliationDelay[difficulty]) odds = 0;
            if (RandomChance.Percent(world.Random, odds))
            {
                var regionOdds = 50 - 6 * coefficient;
                if (settings.RetaliationBaseRegionOdds.Count > difficulty) regionOdds = 100 - settings.RetaliationBaseRegionOdds[difficulty];
                string? region;
                if (RandomChance.Percent(world.Random, regionOdds) || craftBaseId < 0) region = world.UfoMissionRegion(ufo);
                else
                {
                    // SavedGame::locateRegion of the craft's base; a base outside every region crashes the reference, and the port starts no retaliation (ADR 0034).
                    var owner = campaign.BaseStates.Single(candidate => candidate.Id == craftBaseId);
                    region = RegionAt(new WorldPosition(owner.Longitude, owner.Latitude)) is { Length: > 0 } located ? located : null;
                }
                if (region is not null && !world.RetaliationMissionExists(region, ufo)) world.StartRetaliation(region, ufo);
            }
        }
        var interrupt = world.WaveInterruptPercentage(ufo);
        if (interrupt > 0 && RandomChance.Percent(world.Random, interrupt)) world.InterruptMission(ufo);
    }

    /// <summary>
    /// <c>delete ufo</c>: <c>~Ufo</c> lowers its mission's live count, and <c>Target::~Target</c> sends the crafts that follow it home and resets the UFOs that follow
    /// it (an escort returns to its own waypoint).
    /// </summary>
    private void DeleteUfo(int index)
    {
        var ufo = _ufos[index];
        var missionIndex = _missions.FindIndex(candidate => candidate.Id == ufo.MissionId);
        if (missionIndex >= 0 && _missions[missionIndex].LiveUfos > 0) _missions[missionIndex] = _missions[missionIndex] with { LiveUfos = _missions[missionIndex].LiveUfos - 1 };
        foreach (var owner in campaign.BaseStates)
            for (var craftIndex = 0; craftIndex < owner.Crafts.Count; craftIndex++)
                if (owner.Crafts[craftIndex] is { Logistics: { } state } craft && FollowsUfo(state.Destination, ufo))
                    owner.Crafts[craftIndex] = craft with { Logistics = ReturnRemovedCraftFollower(owner, craft, state) };
        for (var follower = 0; follower < _ufos.Count; follower++)
            if (follower != index && FollowsUfo(_ufos[follower].Destination, ufo)) _ufos[follower] = WorldHunting.Restore(_ufos[follower]);
        _ufos.RemoveAt(index);
        _interceptionUfos.Remove(ufo.UniqueId);
    }

    /// <summary>Craft::getCraftFollowers' <c>returnToBase</c>: every craft whose destination is the craft goes home.</summary>
    private void ReturnCraftFollowers(string typeId, int id)
    {
        foreach (var owner in campaign.BaseStates)
            for (var index = 0; index < owner.Crafts.Count; index++)
                if (owner.Crafts[index] is { Logistics: { Destination: { Kind: WorldTargetKind.Craft } target } state } craft && target.TypeId == typeId && target.Id == id)
                    owner.Crafts[index] = craft with { Logistics = ReturnRemovedCraftFollower(owner, craft, state) };
    }

    /// <summary>The craft's target as the mission statistics name it: the kind of the target, and its marker name and identity (<c>Target::getMarkerName</c>).</summary>
    private DebriefingSite MarkTarget(DebriefingSite site, WorldTargetReference destination)
    {
        // Ignore custom mission names: an alien base or a mission site is named by its kind.
        var target = destination.Kind switch
        {
            WorldTargetKind.AlienBase => "STR_ALIEN_BASE",
            WorldTargetKind.MissionSite => "STR_MISSION_SITE",
            _ => destination.TypeId,
        };
        if (destination.Kind == WorldTargetKind.Ufo && TargetUfo(destination) is { } ufo)
            return site with
            {
                Target = target,
                MarkerName = MarkerLabel(ufo),
                MarkerId = ufo.Status switch { UfoStatus.Landed => ufo.LandId, UfoStatus.Crashed => ufo.CrashId, _ => ufo.Id },
            };
        // A mission site's marker is its own name; the others add the underscore the id follows.
        return site with { Target = target, MarkerName = destination.Kind == WorldTargetKind.MissionSite ? destination.TypeId : destination.TypeId + "_", MarkerId = destination.Id };
    }

    /// <summary>The region and country at the place, set only when one is found (the entry keeps its "unknown" names otherwise).</summary>
    private DebriefingSite WithPlace(DebriefingSite site, WorldPosition position)
    {
        var rules = campaign.Content.RuntimeRules;
        for (var index = 0; index < campaign.RegionStates.Count; index++)
            if (WorldGeometry.InsideRegion(rules.Regions[campaign.RegionStates[index].Rule].Value, position))
            {
                site = site with { Region = rules.Regions.GetExternalId(campaign.RegionStates[index].Rule), RegionIndex = index };
                break;
            }
        for (var index = 0; index < campaign.CountryStates.Count; index++)
            if (WorldGeometry.InsideCountry(rules.Countries[campaign.CountryStates[index].Rule].Value, position))
            {
                site = site with { Country = rules.Countries.GetExternalId(campaign.CountryStates[index].Rule), CountryIndex = index };
                break;
            }
        return site;
    }
}
