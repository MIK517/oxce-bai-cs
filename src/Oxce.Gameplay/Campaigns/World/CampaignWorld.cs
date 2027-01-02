using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>What a load of a save does to the world after its state is restored.</summary>
internal interface ICampaignSaveLoad
{
    void SetLoadedDestinations();

    /// <summary>A link of the world that leads nowhere, or null: a load clears it in silence, and only the tests ask for it (<see cref="CampaignState.VerifyAfter"/>).</summary>
    string? DanglingLink();
}

/// <summary>
/// The strategic world capability: alien missions, UFOs, mission sites, alien bases, player
/// waypoints, scheduled events and the alien strategy table. Timed handlers own the
/// transitions; each checks what it needs where it uses it, and a refusal ends the tick's shadow (ADR 0058).
/// Reference: <c>Savegame/SavedGame.cpp</c> load/save of the world sections, <c>AlienMission.cpp</c>,
/// <c>Ufo.cpp</c>, <c>MissionSite.cpp</c>, <c>AlienBase.cpp</c>, <c>Waypoint.cpp</c>,
/// <c>GeoscapeEvent.cpp</c> and <c>AlienStrategy.cpp</c> at 4df3a5e.
/// </summary>
internal sealed partial class CampaignWorld(CampaignState campaign) : ICampaignCapability, ICampaignWorldQuery, ICampaignSaveLoad
{
    private readonly List<AlienMissionSnapshot> _missions = [];
    private readonly List<UfoSnapshot> _ufos = [];
    private readonly List<WaypointSnapshot> _waypoints = [];
    private readonly List<MissionSiteSnapshot> _sites = [];
    private readonly List<AlienBaseSnapshot> _alienBases = [];
    private ulong _alienBaseBirthSequence;
    private int _craftLostDogfight;
    private int _vehiclesLost;
    private int _craftLostMission;
    private readonly List<GeoscapeEventSnapshot> _events = [];
    private AlienStrategyState _strategy = new();

    public void Register(CampaignCapabilityRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.Query<ICampaignWorldQuery>(this);
        registry.Operation<ICampaignMissionResearchInterruption>(this);
        registry.Operation<ICampaignSaveLoad>(this);
        registry.Capture(CaptureWorldState);
        registry.Restore(Restore);
        registry.Validate(Validate);
        registry.Initialize(Initialize);
        registry.Transient("world windows and queues", this, static (source, shadow) => source.CopyTransientTo(shadow));
        registry.Adopt("world", this, static (shadow, campaign) => shadow.MoveTo(campaign));
        RegisterUfoOperations(registry);
        RegisterHunting(registry);
        RegisterMissionOperations(registry);
        RegisterUfoDetection(registry);
        RegisterSiteOperations(registry);
        RegisterAlienBaseOperations(registry);
        RegisterAlienBaseMonthly(registry);
        RegisterCraftOperations(registry);
        RegisterCraftRemoval(registry);
        RegisterDebriefing(registry);
        RegisterEventScheduling(registry);
        RegisterEventScripts(registry);
        RegisterMissionScripts(registry);
        RegisterAdhocScripts(registry);
        RegisterArcScripts(registry);
        RegisterWorldScheduling(registry);
        RegisterInterceptions(registry);
    }

    internal AlienStrategyState Strategy => _strategy;

    /// <summary>
    /// State that saves drop, for a shadow copy (ADR 0035): open and pending interceptions with their UFOs and wait messages, the landing queue and
    /// its numbering and ignored contacts (the request hand-off flag is captured) and the base-defense window. Interceptions
    /// are copied with their crafts and UFOs and bound to the target (<see cref="CopyInterceptionsTo"/>), so a promoted tick's
    /// five-second levels step the shadow's windows only and the campaign takes them over when it adopts the tick. The window parks its UFO without
    /// a destination, which the shadow's validation allows for that UFO and the live record carries over.
    /// The base-attack notices are set and taken within one five-second handler. A snapshot records where the target of a
    /// destination is now, as a save does, so the shadow takes the live UFO records and craft destinations; both are immutable records.
    /// </summary>
    private void CopyTransientTo(CampaignWorld shadow)
    {
        if (shadow._ufos.Count != _ufos.Count) throw new InvalidOperationException("A shadow copy lost UFOs.");
        shadow._ufos.Clear();
        shadow._ufos.AddRange(_ufos);
        var bases = campaign.BaseStates;
        var shadowBases = shadow.Campaign.BaseStates;
        for (var baseIndex = 0; baseIndex < bases.Count; baseIndex++)
            for (var craftIndex = 0; craftIndex < bases[baseIndex].Crafts.Count; craftIndex++)
            {
                var live = bases[baseIndex].Crafts[craftIndex];
                var copy = shadowBases[baseIndex].Crafts[craftIndex];
                if (live.Logistics.Destination != copy.Logistics.Destination)
                    shadowBases[baseIndex].Crafts[craftIndex] = copy with { Logistics = copy.Logistics with { Destination = live.Logistics.Destination } };
            }
        CopyWindowsTo(shadow);
    }

    /// <summary>
    /// Hands the whole state of a shadow that ran a promoted tick over to the campaign's world: what <see cref="Restore"/>
    /// restores, as it is live, and what <see cref="CopyTransientTo"/> copies. The bases with their crafts are the campaign's part.
    /// </summary>
    private void MoveTo(CampaignWorld target)
    {
        Move(_missions, target._missions);
        Move(_ufos, target._ufos);
        Move(_waypoints, target._waypoints);
        Move(_sites, target._sites);
        Move(_alienBases, target._alienBases);
        Move(_events, target._events);
        target._generatedEvents.Clear();
        foreach (var pair in _generatedEvents) target._generatedEvents.Add(pair.Key, pair.Value);
        target._alienBaseBirthSequence = _alienBaseBirthSequence;
        target._craftLostDogfight = _craftLostDogfight;
        target._vehiclesLost = _vehiclesLost;
        target._craftLostMission = _craftLostMission;
        target._deploymentRequest = _deploymentRequest;
        target._strategy = _strategy;
        CopyWindowsTo(target);

        static void Move<T>(List<T> source, List<T> to)
        {
            to.Clear();
            to.AddRange(source);
        }
    }

    /// <summary>The windows and queues that saves drop, copied and bound to the target.</summary>
    private void CopyWindowsTo(CampaignWorld target)
    {
        CopyInterceptionsTo(target);
        target._landings.Clear();
        target._landings.AddRange(_landings);
        target._nextLanding = _nextLanding;
        target._ignoredUfoContacts.Clear();
        target._ignoredUfoContacts.UnionWith(_ignoredUfoContacts);
        // The window is not saved; a promoted tick that opened it hands it over with the parked UFO (S15e).
        target._baseDefense = _baseDefense;
    }

    internal IReadOnlyList<AlienMissionSnapshot> Missions => _missions;

    internal IReadOnlyList<UfoSnapshot> Ufos => _ufos;

    internal IReadOnlyList<MissionSiteSnapshot> MissionSites => _sites;

    internal IReadOnlyList<AlienBaseSnapshot> AlienBases => _alienBases;

    internal IReadOnlyList<WaypointSnapshot> Waypoints => _waypoints;

    internal IReadOnlyList<GeoscapeEventSnapshot> Events => _events;

    public CampaignWorldOverview QueryWorld() => campaign.Read(() =>
    {
        var targets = new List<CampaignWorldTarget>();
        foreach (var ufo in _ufos.Where(static ufo => ufo.Detected && ufo.Status is not (UfoStatus.Destroyed or UfoStatus.IgnoreMe)))
            targets.Add(new CampaignWorldTarget(WorldTargetKind.Ufo, ufo.Status switch
            {
                UfoStatus.Landed => ufo.LandId,
                UfoStatus.Crashed => ufo.CrashId,
                _ => ufo.Id,
            }, ufo.RuleId, MarkerLabel(ufo), ufo.Longitude, ufo.Latitude)
            {
                Status = ufo.Status.ToString(),
                Altitude = ufo.Altitude,
                Detected = ufo.Detected,
                DetectionAlertIgnored = _ignoredUfoContacts.Contains(ufo.Id),
                SecondsRemaining = ufo.SecondsRemaining,
                Reference = new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, ufo.Id, ufo.Longitude, ufo.Latitude)
                { UniqueId = ufo.UniqueId },
                HunterKiller = ufo.HunterKiller,
                HyperDetected = ufo.HyperDetected,
                RadarRange = UfoRadarRange(ufo),
                Hunting = ufo.Hunting,
                // UFO waypoints are anonymous Waypoint objects outside the player's list.
                Destination = Resolve(ufo.Destination)?.Position ??
                    (ufo.Destination is { Kind: WorldTargetKind.Waypoint } waypoint ? waypoint.Position : null),
                Ufo = UfoDetails(ufo),
            });
        foreach (var site in _sites.Where(static site => site.Detected))
            targets.Add(new CampaignWorldTarget(WorldTargetKind.MissionSite, site.Id, site.DeploymentId,
                site.Name.Length != 0 ? site.Name : MarkerName(site.DeploymentId), site.Longitude, site.Latitude)
            {
                HasCustomName = site.Name.Length != 0,
                Detected = site.Detected,
                SecondsRemaining = site.SecondsRemaining,
                Status = site.City,
                Reference = new(WorldTargetKind.MissionSite, MarkerName(site.DeploymentId), site.Id, site.Longitude, site.Latitude),
            });
        foreach (var alienBase in _alienBases.Where(static alienBase => alienBase.Discovered))
            targets.Add(new CampaignWorldTarget(WorldTargetKind.AlienBase, alienBase.Id, alienBase.DeploymentId,
                // Target::getMarkerName: the alien base's type (the deployment marker) plus "_".
                alienBase.Name.Length != 0 ? alienBase.Name : MarkerName(alienBase.DeploymentId) + "_",
                alienBase.Longitude, alienBase.Latitude)
            {
                HasCustomName = alienBase.Name.Length != 0,
                Detected = alienBase.Discovered,
                Reference = new(WorldTargetKind.AlienBase, MarkerName(alienBase.DeploymentId), alienBase.Id,
                    alienBase.Longitude, alienBase.Latitude),
                CountryId = CountryAt(alienBase.Position),
                RegionId = RegionAt(alienBase.Position),
                DiscoveredMessage = campaign.Content.RuntimeRules.AlienDeployments.TryGet(alienBase.DeploymentId, out var deployment)
                    ? campaign.Content.RuntimeRules.AlienDeployments[deployment].Value.AlienBaseDiscoveredMessage
                    : string.Empty,
            });
        foreach (var waypoint in _waypoints)
            targets.Add(new CampaignWorldTarget(WorldTargetKind.Waypoint, waypoint.Id,
                WorldTargetReference.WaypointType,
                waypoint.Name.Length != 0 ? waypoint.Name : WorldTargetReference.WaypointType + "_",
                waypoint.Longitude, waypoint.Latitude)
            { Detected = true, HasCustomName = waypoint.Name.Length != 0 });
        return new CampaignWorldOverview(CampaignSnapshot.ReadOnly(targets), _missions.Count, _events.Count)
        {
            GlobeSeasons = campaign.Options.GlobeSeasons,
            CanTransferCraftsWhileAirborne = campaign.Options.CanTransferCraftsWhileAirborne,
            CountryIds = CampaignSnapshot.ReadOnly(campaign.CountryStates.Select(country =>
                campaign.Content.RuntimeRules.Countries.GetExternalId(country.Rule))),
            RegionIds = CampaignSnapshot.ReadOnly(campaign.RegionStates.Select(region =>
                campaign.Content.RuntimeRules.Regions.GetExternalId(region.Rule))),
            Bases = CampaignSnapshot.ReadOnly(campaign.BaseStates.Where(static owner => owner.IsPlaced || owner.IsLocated)
                .Select(owner => new CampaignWorldBase(owner.Id, owner.Name, owner.Longitude, owner.Latitude)
                {
                    RadarRange = BaseRadarRange(owner),
                })),
            Crafts = CampaignSnapshot.ReadOnly(campaign.BaseStates.SelectMany(owner => owner.Crafts.Select(craft =>
            {
                var state = craft.Logistics;
                var airborneReason = state is not { Status: "STR_OUT" } ? WorldCommandReasons.NotAirborne :
                    IsReturningHome(state) ? ReturningReason :
                    !CraftLogistics.TryEffectiveSpeedMaximum(campaign.Content.RuntimeRules.Crafts[craft.Rule].Value,
                        state.Weapons, campaign.Content.RuntimeRules, out _) ? SpeedRangeReason : null;
                var dispatchReason = DispatchReason(owner, craft);
                var summary = new CampaignWorldCraft(owner.Id, campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule),
                    craft.Id, state?.Name ?? string.Empty, state?.Status ?? string.Empty,
                    state?.Longitude ?? owner.Longitude, state?.Latitude ?? owner.Latitude,
                    state?.Fuel ?? 0, Resolve(state?.Destination), dispatchReason, airborneReason)
                {
                    RadarRange = CraftRadarRange(craft),
                    DispatchUnavailable = dispatchReason is null ? null : WorldCommandReasons.For(dispatchReason),
                    PilotsAboard = PilotsReason(owner, craft) is null,
                    PatrolRecallUnavailable = airborneReason is null ? null : WorldCommandReasons.For(airborneReason),
                    CanFlyFinalMission = FinalMissionReason(owner, craft) is null,
                    HasUnits = state is not null && CraftHasUnits(owner, craft, state),
                };
                return Details(summary, owner, craft);
            }))),
        };
    });

    private static double BaseRangeOf(RuntimeCraftRule rule, int fuel, int speedMaximum)
    {
        if (speedMaximum <= 0) return 0;
        var consumption = WorldFlight.FuelConsumption(rule.RefuelItem is not null, speedMaximum, speedMaximum, 0);
        return consumption == 0 ? double.PositiveInfinity : WorldFlight.BaseRange(rule.RefuelItem is not null, speedMaximum, fuel);
    }

    /// <summary>GeoscapeCraftState's fields.</summary>
    private CampaignWorldCraft Details(CampaignWorldCraft summary, CampaignState.BaseState owner, CampaignState.CraftState craft)
    {
        var state = craft.Logistics;
        var rules = campaign.Content.RuntimeRules;
        var rule = rules.Crafts[craft.Rule].Value;
        // Saturated rather than thrown: one craft with out-of-range bonuses must not fail the query;
        // its commands report the range refusal instead.
        CraftLogistics.TryEffectiveFuelMaximum(rule, state.Weapons, rules, out var fuelMaximum);
        CraftLogistics.TryEffectiveGeoscapeShields(rule, state.Weapons, rules, out var shieldMaximum, out _);
        CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons, rules, out var speedMaximum);
        var type = rules.Crafts.GetExternalId(craft.Rule);
        return summary with
        {
            FuelMaximum = Math.Max(fuelMaximum, 0),
            Damage = state.Damage,
            DamageMaximum = (int)Math.Clamp(CraftLogistics.EffectiveDamageMaximum(state, rule, rules), 0, int.MaxValue),
            Shield = state.Shield,
            ShieldMaximum = shieldMaximum,
            Speed = state.Speed,
            SpeedMaximum = Math.Max(speedMaximum, 0),
            Weapons = CampaignSnapshot.ReadOnly(state.Weapons.Select(weapon => weapon is null ? null
                : new CampaignWorldCraftWeapon(weapon.RuleId, weapon.Ammo,
                    rules.CraftWeapons.TryGet(weapon.RuleId, out var handle) ? rules.CraftWeapons[handle].Value.AmmoMaximum : 0))),
            // Craft::getNumTotalSoldiers reports none for a craft that cannot carry units.
            Soldiers = rule.EffectiveMaximumUnits == 0 ? 0 : owner.Soldiers.Count(soldier => soldier.Personal is { } personal &&
                personal.CraftType == type && personal.CraftId == craft.Id),
            Vehicles = state.Vehicles.Count,
            LowFuel = state.LowFuel,
            MissionComplete = state.MissionComplete,
            CanAutoPatrol = rule.AutoPatrol,
            BaseRange = BaseRangeOf(rule, state.Fuel, speedMaximum),
        };
    }

    private int BaseRadarRange(CampaignState.BaseState owner)
    {
        // Globe::drawRadars: the largest completed radar below MAX_DRAW_RADAR_CIRCLE_RADIUS.
        var range = 0;
        foreach (var facility in owner.Facilities)
        {
            if (facility.BuildTime != 0) continue;
            var radar = campaign.Content.RuntimeRules.Facilities[facility.Rule].Value.RadarRange;
            if (radar < 10_000 && radar > range) range = radar;
        }
        return range;
    }

    private int CraftRadarRange(CampaignState.CraftState craft)
    {
        var state = craft.Logistics;
        var rules = campaign.Content.RuntimeRules;
        CraftLogistics.EffectiveRadar(rules.Crafts[craft.Rule].Value, state.Weapons, rules, out var range, out _);
        return range;
    }

    private int UfoRadarRange(UfoSnapshot ufo)
    {
        var rules = campaign.Content.RuntimeRules;
        if (!rules.Ufos.TryGet(ufo.RuleId, out var handle)) return 0;
        var rule = rules.Ufos[handle].Value;
        return (int)Math.Clamp((long)rule.Stats.RadarRange + UfoRaceBonus(rule, ufo).RadarRange, 0, int.MaxValue);
    }

    private CampaignSnapshot CaptureWorldState(CampaignSnapshot snapshot) => snapshot with
    {
        World = Capture(),
        // Target::saveId writes the target's current coordinates, including craft moved later
        // in the same pass. Resolve here without mutating live state or depending on list order.
        Bases = CampaignSnapshot.ReadOnly(snapshot.Bases.Select(owner => owner with
        {
            Crafts = CampaignSnapshot.ReadOnly(owner.Crafts.Select(craft => craft.Logistics is { Destination: { } destination } state
                && destination.Kind is WorldTargetKind.Ufo or WorldTargetKind.Craft
                ? craft with { Logistics = state with { Destination = Resolve(destination) ?? destination } } : craft)),
        })),
    };

    /// <summary>AlienStrategy::init for a newly created campaign.</summary>
    private void Initialize() => _strategy.Initialize(StrategyRegions());

    private IEnumerable<(string Region, ulong Weight, IEnumerable<KeyValuePair<string, ulong>> Missions)> StrategyRegions() =>
        campaign.Content.RuntimeRules.Regions.Rules.Select(static rule =>
            (rule.Id, rule.Value.RegionWeight, (IEnumerable<KeyValuePair<string, ulong>>)rule.Value.MissionWeights));

    private WorldSnapshot Capture() => new()
    {
        Missions = CampaignSnapshot.ReadOnly(_missions),
        Ufos = CampaignSnapshot.ReadOnly(_ufos.Select(ufo => ufo.Destination is { } destination &&
            (ufo.Hunting || ufo.Escorting)
            ? ufo with { Destination = Resolve(destination) ?? destination } : ufo)),
        Waypoints = CampaignSnapshot.ReadOnly(_waypoints),
        MissionSites = CampaignSnapshot.ReadOnly(_sites),
        AlienBases = CampaignSnapshot.ReadOnly(_alienBases),
        AlienBaseBirthSequence = _alienBaseBirthSequence,
        Events = CampaignSnapshot.ReadOnly(_events),
        GeneratedEvents = CampaignSnapshot.ReadOnlyIds(_generatedEvents),
        Strategy = CaptureStrategy(),
        CraftLostDogfight = _craftLostDogfight,
        VehiclesLost = _vehiclesLost,
        CraftLostMission = _craftLostMission,
        DeploymentRequest = _deploymentRequest,
    };

    private AlienStrategySnapshot CaptureStrategy() => new()
    {
        RegionChances = CampaignSnapshot.ReadOnly(_strategy.RegionChances.Entries),
        RegionMissions = CampaignSnapshot.ReadOnly(_strategy.RegionMissions.Select(static pair =>
            new KeyValuePair<string, IReadOnlyList<KeyValuePair<string, ulong>>>(
                pair.Key, CampaignSnapshot.ReadOnly(pair.Value.Entries)))),
        MissionRuns = CampaignSnapshot.ReadOnly(_strategy.MissionRuns),
        MissionLocations = CampaignSnapshot.ReadOnly(_strategy.MissionLocations.Select(static pair =>
            new KeyValuePair<string, IReadOnlyList<AlienStrategyState.MissionLocation>>(
                pair.Key, CampaignSnapshot.ReadOnly(pair.Value)))),
    };

    /// <summary>A latitude that the fastest UFO, flying one way, would reach in 180 years (ADR 0058).</summary>
    private const double RawLatitudeLimit = 1e12;

    private void Restore(CampaignSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot.World);
        var rules = campaign.Content.RuntimeRules;
        _missions.Clear();
        _ufos.Clear();
        _waypoints.Clear();
        _sites.Clear();
        _alienBases.Clear();
        _alienBaseBirthSequence = snapshot.World.AlienBaseBirthSequence;
        _craftLostDogfight = snapshot.World.CraftLostDogfight;
        _vehiclesLost = snapshot.World.VehiclesLost;
        _craftLostMission = snapshot.World.CraftLostMission;
        _deploymentRequest = snapshot.World.DeploymentRequest;
        _events.Clear();
        _generatedEvents.Clear();
        foreach (var pair in snapshot.World.GeneratedEvents) _generatedEvents.Add(pair.Key, pair.Value);
        _waypoints.AddRange(snapshot.World.Waypoints);
        _strategy = AlienStrategyState.Restore(
            snapshot.World.Strategy.RegionChances,
            snapshot.World.Strategy.RegionMissions,
            snapshot.World.Strategy.MissionRuns,
            snapshot.World.Strategy.MissionLocations,
            id => campaign.IsCopy || rules.Regions.TryGet(id, out _));
        if (campaign.IsCopy)
        {
            // What follows is what a load makes of a save: in a copy, a mission that the play gave an empty race would end with the next tick.
            _alienBases.AddRange(snapshot.World.AlienBases);
            _missions.AddRange(snapshot.World.Missions);
            _ufos.AddRange(snapshot.World.Ufos);
            _events.AddRange(snapshot.World.Events);
            _sites.AddRange(snapshot.World.MissionSites);
            return;
        }

        // SavedGame::load drops entities whose rules are gone and keeps the rest.
        foreach (var alienBase in snapshot.World.AlienBases)
            if (rules.AlienDeployments.TryGet(alienBase.DeploymentId, out _)) _alienBases.Add(alienBase);
        foreach (var mission in snapshot.World.Missions)
            if (rules.AlienMissions.TryGet(mission.RuleId, out _)) _missions.Add(RestoreMission(mission, rules));
        foreach (var ufo in snapshot.World.Ufos)
            if (rules.Ufos.TryGet(ufo.RuleId, out _))
            {
                // Target::load takes the numbers as they are; the ones that no ship reaches are left to the validation.
                var loaded = ufo.Place is { IsNormalized: false } place && double.IsFinite(place.Longitude) &&
                    Math.Abs(place.Latitude) <= RawLatitudeLimit ? ufo.At(place) : ufo;
                _ufos.Add(loaded.InBattlescape ? loaded with
                {
                    Speed = 0,
                    SpeedRadian = 0,
                    SpeedLongitude = 0,
                    SpeedLatitude = 0,
                } : loaded);
            }
        foreach (var scheduled in snapshot.World.Events)
            if (rules.Events.TryGet(scheduled.RuleId, out _)) _events.Add(scheduled);
        foreach (var site in snapshot.World.MissionSites)
            if (rules.AlienMissions.TryGet(site.MissionRuleId, out _) &&
                rules.AlienDeployments.TryGet(site.DeploymentId, out _))
                _sites.Add(site with
                {
                    CustomDeploymentId = rules.AlienDeployments.TryGet(site.CustomDeploymentId, out _)
                        ? site.CustomDeploymentId : string.Empty,
                    UfoUniqueId = _ufos.Any(ufo => ufo.UniqueId == site.UfoUniqueId) ? site.UfoUniqueId : 0,
                });
        foreach (var owner in campaign.BaseStates)
            if (owner.RetaliationMissionId is { } id && !_missions.Any(mission => mission.Id == id))
                owner.RetaliationMissionId = null;
        NormalizeDestinations();
    }

    /// <summary>
    /// AlienMission::load: a mission whose region or race no longer exists is interrupted and
    /// temporarily reassigned instead of failing the load.
    /// </summary>
    private static AlienMissionSnapshot RestoreMission(AlienMissionSnapshot mission, RuntimeRuleCatalog rules)
    {
        var result = mission;
        if (!rules.Regions.TryGet(result.RegionId, out _))
        {
            if (rules.Regions.Count == 0) throw new InvalidDataException("A world mission requires at least one region.");
            result = result with
            {
                Interrupted = true,
                RegionId = rules.Regions.Rules[0].Id,
                MissionSiteZoneArea = result.MissionSiteZoneArea > -1 ? 0 : result.MissionSiteZoneArea,
            };
        }
        if (!rules.AlienRaces.TryGet(result.Race, out _))
        {
            if (rules.AlienRaces.Count == 0) throw new InvalidDataException("A world mission requires at least one alien race.");
            result = result with { Interrupted = true, Race = rules.AlienRaces.Rules[0].Id };
        }
        return result;
    }

    /// <summary>
    /// Resolves the destinations the save recorded. The reference tolerates a destination whose
    /// target is gone: <c>Craft::load</c> simply leaves the craft without one, and <c>Ufo::load</c>
    /// keeps the dummy waypoint it built from the saved coordinates. Ordinary-campaign
    /// UFO mission/trajectory links and alien mission/base links still fail in <see cref="Validate"/>.
    /// A missing site/UFO link is optional and was cleared during restore.
    /// </summary>
    private void NormalizeDestinations()
    {
        for (var index = 0; index < _ufos.Count; index++)
        {
            var ufo = _ufos[index];
            var destination = ufo.Destination;
            // Ufo::load first creates an anonymous waypoint from dest coordinates.
            // Ufo::finishLoading replaces it only for a hunted craft or an escorted UFO.
            var resolved = destination is null ? null
                : ufo.Hunting && destination.Kind == WorldTargetKind.Craft ? Resolve(destination)
                : !ufo.Hunting && ufo.Escorting && destination.Kind == WorldTargetKind.Ufo &&
                    destination.UniqueId > 0 ? Resolve(destination)
                : null;
            _ufos[index] = ufo with
            {
                Destination = resolved ?? WorldTargetReference.ForWaypoint(0, OfUfo(destination?.Position ?? ufo.Position)),
            };
        }
        foreach (var owner in campaign.BaseStates)
        {
            for (var index = 0; index < owner.Crafts.Count; index++)
            {
                var craft = owner.Crafts[index];
                if (craft.Logistics is not { Destination: { } destination } logistics) continue;
                // Craft::load returns a craft bound for "STR_BASE" to its own base, whatever the saved ID.
                var resolved = destination.Kind == WorldTargetKind.Base
                    ? destination with { Id = owner.Id, Longitude = owner.Longitude, Latitude = owner.Latitude }
                    : Resolve(destination);
                if (resolved == destination) continue;
                owner.Crafts[index] = craft with { Logistics = logistics with { Destination = resolved } };
            }
        }
    }

    /// <summary>
    /// What a load of a save, and no shadow, does to a craft whose target it found: <c>Craft::load</c> and <c>finishLoading</c> call
    /// <c>setDestination</c>, which gives the full speed by the rules as they are now and starts the takeoff of one that is not out.
    /// The saved takeoff and the stop of a craft in the battlescape come after that, but for a craft as the target, which is set last.
    /// <c>Transfer::load</c> loads its craft in the same way, with the base as the only target it can find.
    /// </summary>
    public void SetLoadedDestinations()
    {
        var rules = campaign.Content.RuntimeRules;
        foreach (var owner in campaign.BaseStates)
        {
            for (var index = 0; index < owner.Crafts.Count; index++)
            {
                var craft = owner.Crafts[index];
                if (craft.Logistics is not { Destination: { } destination } logistics) continue;
                var state = Given(logistics, rules.Crafts[craft.Rule].Value, destination);
                if (!ReferenceEquals(state, logistics)) owner.Crafts[index] = craft with { Logistics = state };
            }
            for (var index = 0; index < owner.Transfers.Count; index++)
            {
                if (owner.Transfers[index] is not { Craft: { Logistics: { Destination: { Kind: WorldTargetKind.Base } destination } logistics } craft } transfer ||
                    !rules.Crafts.TryGet(craft.RuleId, out var rule)) continue;
                owner.Transfers[index] = transfer with { Craft = craft with { Logistics = Given(logistics, rules.Crafts[rule].Value, destination) } };
            }
        }

        CraftLogisticsState Given(CraftLogisticsState state, RuntimeCraftRule rule, WorldTargetReference destination)
        {
            var last = destination.Kind == WorldTargetKind.Craft;
            if (state.Status != "STR_OUT" && (last || state.Takeoff == 0)) state = state with { Takeoff = CraftLogisticsState.TakeoffTicks };
            // A maximum out of range is refused where the craft flies. The next step computes the direction.
            if ((last || !state.InBattlescape) && CraftLogistics.TryEffectiveSpeedMaximum(rule, state.Weapons, rules, out var maximum) && maximum != state.Speed)
                state = state with { Speed = maximum, SpeedRadian = WorldGeometry.RadianSpeed(maximum), SpeedLongitude = 0, SpeedLatitude = 0 };
            return state;
        }
    }

    public string? DanglingLink()
    {
        foreach (var site in _sites)
            if (site.UfoUniqueId != 0 && !_ufos.Exists(ufo => ufo.UniqueId == site.UfoUniqueId)) return $"Mission site {site.DeploymentId} {site.Id} belongs to a UFO that is gone.";
        foreach (var owner in campaign.BaseStates)
        {
            if (owner.RetaliationMissionId is { } mission && !_missions.Exists(candidate => candidate.Id == mission)) return $"Base {owner.Id} has a retaliation mission that is gone.";
            foreach (var craft in owner.Crafts)
                if (craft.Logistics.Destination is { } destination && Resolve(destination) is null) return $"Craft {craft.Id} of base {owner.Id} flies to a target that is gone.";
        }
        return null;
    }

    // The place that a save records for the target of a UFO may be that of another UFO off the globe.
    private static WorldPosition OfUfo(WorldPosition saved) =>
        saved.IsNormalized || !double.IsFinite(saved.Longitude) || !(Math.Abs(saved.Latitude) <= RawLatitudeLimit)
            ? saved : WorldPosition.Fold(saved.Longitude, saved.Latitude);

    private void Validate()
    {
        foreach (var alienBase in _alienBases)
            if (alienBase.PreservationKey.StartsWith("alien-base:generated:", StringComparison.Ordinal) &&
                (!ulong.TryParse(alienBase.PreservationKey.AsSpan("alien-base:generated:".Length),
                    System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var birth) ||
                 birth == 0 || birth > _alienBaseBirthSequence))
                throw new InvalidDataException("Alien base birth identity exceeds its saved sequence.");

        var rules = campaign.Content.RuntimeRules;
        EnsureUnique(_missions.Select(static mission => mission.Id), "alien mission IDs");
        EnsureUnique(_ufos.Select(static ufo => ufo.UniqueId), "UFO unique IDs");
        EnsureUnique(_waypoints.Select(static waypoint => waypoint.Id), "waypoint IDs");
        EnsureUnique(_sites.Select(static site => (site.DeploymentId, site.Id)), "mission site identities");
        EnsureUnique(_alienBases.Select(static item => (item.DeploymentId, item.Id)), "alien base identities");
        EnsureUnique(_alienBases.Where(static item => item.PreservationKey.Length != 0)
            .Select(static item => item.PreservationKey), "alien base preservation keys");

        foreach (var mission in _missions)
        {
            if (mission.Id <= 0) throw new InvalidDataException("Alien mission IDs must be positive.");
            if (mission.NextWave < 0 || mission.NextUfoCounter < 0 || mission.SpawnCountdown < 0 || mission.LiveUfos < 0)
                throw new InvalidDataException("Alien mission counters cannot be negative.");
            // A wave past the rule's (a mod with fewer waves now) is no error: AlienMission::think sends nothing more.
            // AlienMission::load throws when the referenced alien base is missing.
            if (mission.AlienBase is { } alienBase && !_alienBases.Any(
                    candidate => candidate.Id == alienBase.Id && MarkerName(candidate.DeploymentId) == alienBase.TypeId))
                throw new InvalidDataException("Corrupted save: a world mission references a missing alien base.");
        }

        foreach (var ufo in _ufos)
        {
            if (ufo.UniqueId <= 0) throw new InvalidDataException("UFO unique IDs must be positive.");
            ValidatePosition(ufo.Position, "UFO");
            if (!Enum.IsDefined(ufo.Status)) throw new InvalidDataException("UFO status is invalid.");
            if (WorldAltitudes.Index(ufo.Altitude) < 0)
                throw new InvalidDataException($"UFO altitude '{ufo.Altitude}' is not a reference altitude.");
            if (campaign.MonthsPassed != -1)
            {
                var mission = _missions.Find(candidate => candidate.Id == ufo.MissionId);
                if (mission is null)
                    throw new InvalidDataException("Unknown UFO mission; the save is corrupt.");
                // Ufo::load accepts any wave number, including negative values from old saves;
                // an out-of-range wave only matters when AlienMission::ufoReachedWaypoint reads
                // it, and the arrival refuses its tick there instead of rejecting the save.
                if (!rules.UfoTrajectories.TryGet(ufo.TrajectoryId, out var trajectory))
                    throw new InvalidDataException("Unknown UFO trajectory; the save is corrupt.");
                var waypoints = rules.UfoTrajectories[trajectory].Value.Waypoints;
                if ((uint)ufo.TrajectoryPoint >= (uint)waypoints.Count)
                    throw new InvalidDataException(
                        $"UFO trajectory '{ufo.TrajectoryId}' has no waypoint {ufo.TrajectoryPoint}.");
            }
            if (ufo.SecondsRemaining < 0 || ufo.Damage < 0)
                throw new InvalidDataException("UFO counters cannot be negative.");
            ValidateReference(ufo.Destination, "UFO destination");
            // A load gives every UFO one, so this looks at a promoted tick's live state, where a shot down UFO has none
            // (DogfightState's setDestination(0)) for as long as its crash site lasts, and one that attacks a base none either.
            if (ufo.Destination is null && ufo.Status is not (UfoStatus.Crashed or UfoStatus.Destroyed) &&
                !(_baseDefense is { } window && window.UfoUniqueId == ufo.UniqueId))
                throw new InvalidDataException("A UFO must have a destination.");
        }

        var linkedSiteUfos = new HashSet<int>();
        foreach (var site in _sites)
        {
            if (site.Id <= 0) throw new InvalidDataException("Mission site IDs must be positive.");
            ValidatePosition(site.Position, "mission site");
            if (site.SecondsRemaining < 0) throw new InvalidDataException("Mission site timers cannot be negative.");
            if (site.UfoUniqueId != 0 && !linkedSiteUfos.Add(site.UfoUniqueId))
                throw new InvalidDataException("Multiple mission sites reference the same dormant UFO.");
        }

        foreach (var alienBase in _alienBases)
        {
            if (alienBase.Id <= 0) throw new InvalidDataException("Alien base IDs must be positive.");
            ValidatePosition(alienBase.Position, "alien base");
            if (alienBase.StartMonth < 0 || alienBase.GenMissionCount < 0 ||
                alienBase.MinutesSinceLastHuntMissionGeneration < 0)
                throw new InvalidDataException("Alien base counters cannot be negative.");
            if (alienBase.PactCountryId.Length != 0 && !rules.Countries.TryGet(alienBase.PactCountryId, out _))
                throw new InvalidDataException($"Alien base pact country '{alienBase.PactCountryId}' is unknown.");
        }

        foreach (var waypoint in _waypoints)
        {
            if (waypoint.Id <= 0) throw new InvalidDataException("Waypoint IDs must be positive.");
            ValidatePosition(waypoint.Position, "waypoint");
        }

        foreach (var scheduled in _events)
            if (scheduled.SpawnCountdown < 0)
                throw new InvalidDataException("Scheduled event countdowns cannot be negative.");
        ValidateEventHistory();

        foreach (var state in campaign.BaseStates)
            foreach (var craft in state.Crafts)
                if (craft.Logistics.Destination is { } destination)
                    ValidateReference(destination, "craft destination");
    }

    /// <summary>
    /// Resolves the reference a save recorded. An unresolved craft destination is dropped like
    /// <c>Craft::load</c> does; an unresolved UFO destination keeps its recorded coordinates.
    /// </summary>
    internal WorldTargetReference? Resolve(WorldTargetReference? reference)
    {
        if (reference is null) return null;
        switch (reference.Kind)
        {
            case WorldTargetKind.Base:
                var owner = campaign.BaseStates.FirstOrDefault(state => state.Id == reference.Id);
                return owner is null ? null : reference with { Longitude = owner.Longitude, Latitude = owner.Latitude };
            case WorldTargetKind.Craft:
                foreach (var state in campaign.BaseStates)
                    foreach (var craft in state.Crafts)
                        if (craft.Id == reference.Id &&
                            campaign.Content.RuntimeRules.Crafts.GetExternalId(craft.Rule) == reference.TypeId)
                            return reference with { Longitude = craft.Logistics.Longitude, Latitude = craft.Logistics.Latitude };
                return null;
            case WorldTargetKind.Ufo:
                var ufo = reference.UniqueId > 0
                    ? _ufos.FirstOrDefault(candidate => candidate.UniqueId == reference.UniqueId)
                    : _ufos.FirstOrDefault(candidate => candidate.Id == reference.Id);
                return ufo is null ? null : reference with { Longitude = ufo.Longitude, Latitude = ufo.Latitude };
            case WorldTargetKind.Waypoint:
                var waypoint = _waypoints.FirstOrDefault(candidate => candidate.Id == reference.Id);
                return waypoint is null ? null : reference with { Longitude = waypoint.Longitude, Latitude = waypoint.Latitude };
            case WorldTargetKind.MissionSite:
                var site = _sites.FirstOrDefault(candidate =>
                    candidate.Id == reference.Id && MarkerName(candidate.DeploymentId) == reference.TypeId);
                return site is null ? null : reference with { Longitude = site.Longitude, Latitude = site.Latitude };
            case WorldTargetKind.AlienBase:
                var alienBase = _alienBases.FirstOrDefault(candidate =>
                    candidate.Id == reference.Id && MarkerName(candidate.DeploymentId) == reference.TypeId);
                return alienBase is null
                    ? null
                    : reference with { Longitude = alienBase.Longitude, Latitude = alienBase.Latitude };
            default:
                throw new InvalidDataException("A globe target reference has an unsupported kind.");
        }
    }

    /// <summary>
    /// Checks a destination that survived <see cref="NormalizeDestinations"/>: its kind, identity and
    /// position must be usable. A reference that no longer resolves was already dropped there.
    /// </summary>
    private static void ValidateReference(WorldTargetReference? reference, string what)
    {
        if (reference is null) return;
        if (!Enum.IsDefined(reference.Kind)) throw new InvalidDataException($"A {what} has an unsupported kind.");
        if (reference.Id <= 0 && reference.Kind is not (WorldTargetKind.Base or WorldTargetKind.Waypoint) &&
            !(reference.Kind == WorldTargetKind.Ufo && reference.Id == 0 && reference.UniqueId > 0))
            throw new InvalidDataException($"A {what} must reference a positive identity.");
        // A craft's position is whatever the save recorded (Target::load does not normalize it), and a destination that
        // follows the craft resolves to it; the reference flies to it as it stands (S15e).
        if (reference.Kind != WorldTargetKind.Craft) ValidatePosition(reference.Position, what);
        else if (!double.IsFinite(reference.Position.Longitude) || !double.IsFinite(reference.Position.Latitude))
            throw new InvalidDataException($"A {what} position is not finite.");
    }

    private CampaignWorldUfoDetails UfoDetails(UfoSnapshot ufo)
    {
        var rules = campaign.Content.RuntimeRules;
        var mission = _missions.FirstOrDefault(entry => entry.Id == ufo.MissionId);
        return new(rules.Ufos.TryGet(ufo.RuleId, out var handle) ? rules.Ufos[handle].Value.Size : string.Empty,
            ufo.Status == UfoStatus.Flying ? ufo.Direction : "STR_NONE_UC", ufo.Speed,
            mission?.Race ?? string.Empty, mission?.RuleId ?? string.Empty, mission?.RegionId ?? string.Empty);
    }

    /// <summary>AlienBaseState: the first country containing a position, in saved order.</summary>
    private string CountryAt(WorldPosition position)
    {
        var rules = campaign.Content.RuntimeRules;
        foreach (var country in campaign.CountryStates)
            if (WorldGeometry.InsideCountry(rules.Countries[country.Rule].Value, position))
                return rules.Countries.GetExternalId(country.Rule);
        return string.Empty;
    }

    private string RegionAt(WorldPosition position)
    {
        var rules = campaign.Content.RuntimeRules;
        foreach (var region in campaign.RegionStates)
            if (WorldGeometry.InsideRegion(rules.Regions[region.Rule].Value, position))
                return rules.Regions.GetExternalId(region.Rule);
        return string.Empty;
    }

    private string MarkerName(string deploymentId) =>
        campaign.Content.RuntimeRules.AlienDeployments.TryGet(deploymentId, out var handle)
            ? campaign.Content.RuntimeRules.AlienDeployments[handle].Value.MarkerName
            : deploymentId;

    private static string MarkerLabel(UfoSnapshot ufo) => ufo.Status switch
    {
        UfoStatus.Landed => "STR_LANDING_SITE_",
        UfoStatus.Crashed => "STR_CRASH_SITE_",
        _ => "STR_UFO_",
    };

    private static void ValidatePosition(WorldPosition position, string what)
    {
        if (!position.IsNormalized)
            throw new InvalidDataException($"A {what} position is outside the globe coordinate range.");
    }

    private static void EnsureUnique<T>(IEnumerable<T> values, string name) where T : notnull
    {
        var seen = new HashSet<T>();
        if (values.Any(value => !seen.Add(value))) throw new InvalidDataException($"Duplicate {name} were found.");
    }
}
