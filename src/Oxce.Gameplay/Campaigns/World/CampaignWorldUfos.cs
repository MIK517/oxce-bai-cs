using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>
/// Ordinary UFO flight, landing and takeoff. Reference: Ufo::think/calculateSpeed,
/// AlienMission::ufoReachedWaypoint/ufoLifting and GeoscapeState::time5Seconds. What a UFO does is checked where it does it
/// (ADR 0058); on the campaign itself a five-second tick moves UFOs only when the test of its events finds none due.
/// </summary>
internal sealed partial class CampaignWorld
{
    // GeoscapeState::time5Seconds returns when arrival destroys a UFO.
    private bool _ufoArrivalEndedTick;

    /// <summary>
    /// Ufo::getCraftStats().shieldCapacity and shieldRechargeInGeoscape, including the mission race bonus; false when a flying UFO
    /// cannot recharge with them. A UFO on the ground has no use for them.
    /// </summary>
    private bool TryUfoShields(UfoSnapshot ufo, out int capacity, out int recharge)
    {
        var rule = campaign.Content.RuntimeRules.Ufos.GetRequiredValue(ufo.RuleId);
        var bonus = UfoRaceBonus(rule, ufo);
        var fullCapacity = (long)rule.Stats.ShieldCapacity + bonus.ShieldCapacity;
        var fullRecharge = (long)rule.Stats.ShieldRechargeInGeoscape + bonus.ShieldRechargeInGeoscape;
        (capacity, recharge) = (unchecked((int)fullCapacity), unchecked((int)fullRecharge));
        return capacity == fullCapacity && recharge == fullRecharge && WorldUfoShields.IsValid(ufo.Shield, capacity, recharge);
    }

    /// <summary>
    /// The race bonus of a UFO's stats: a UFO with no mission (a save before the first month) has the rule's stats alone,
    /// as <c>Ufo::load</c> adds the bonus only with a mission (<c>Ufo.cpp:62</c>, <c>:148</c>), not the unnamed race's bonus.
    /// </summary>
    private RuntimeUfoStats UfoRaceBonus(RuntimeUfoRule rule, UfoSnapshot ufo) =>
        FindMission(ufo.MissionId) is { } mission ? rule.RaceBonus(mission.Race) : RuntimeUfoStats.Empty;

    /// <summary>
    /// Whether the race bonus fits a UFO's stats. A UFO that reaches a base, without a recharge, is asked it before the window of the
    /// base's defenses opens: the answer to that window is a command, which has no shadow to refuse on.
    /// </summary>
    private bool HasUfoStatistics(UfoSnapshot ufo)
    {
        var rule = campaign.Content.RuntimeRules.Ufos.GetRequiredValue(ufo.RuleId);
        try { _ = rule.Stats.WithBonus(UfoRaceBonus(rule, ufo)); }
        catch (OverflowException) { return false; }
        return true;
    }

    private UfoSnapshot RechargeUfoShield(UfoSnapshot ufo)
    {
        if (!TryUfoShields(ufo, out var capacity, out var recharge)) throw new UnsupportedTickException(StrategicLimitReasons.UfoShieldArithmeticRange);
        var shield = WorldUfoShields.Recharge(ufo.Shield, capacity, recharge, campaign.Random);
        return shield == ufo.Shield ? ufo : ufo with { Shield = shield };
    }

    private void RegisterUfoOperations(CampaignCapabilityRegistry registry)
    {
        registry.Timed(CampaignTimeTrigger.ThirtyMinutes, CampaignTimeOrder.ThirtyMinutesWorldCrashExpiry,
            "crashed UFO expiry", ExpireCrashedUfos);
        registry.Timed(CampaignTimeTrigger.FiveSeconds, CampaignTimeOrder.FiveSecondsWorldUfos,
            "world UFO movement", MoveUfos);
        registry.Timed(CampaignTimeTrigger.FiveSeconds, CampaignTimeOrder.FiveSecondsWorldUfoCleanup,
            "destroyed UFO cleanup", RemoveDestroyedUfos);
        registry.Timed(CampaignTimeTrigger.TenMinutes, CampaignTimeOrder.TenMinutesWorldBaseDetection,
            "UFO detection of XCOM bases", DetectXcomBases);
    }

    private const string UfoStatisticsReason = "UFO statistics with the race bonus exceed the supported range.";
    private const string UfoDestinationReason = "UFO destination requires world simulation.";
    private const string UfoWaypointArrivalReason = "UFO waypoint arrival requires mission simulation.";
    private const string SiteUfoExpiryReason = "Crashed UFO cannot expire while a mission site references it.";
    private const string UfoMissionLinkReason = "UFO mission link requires world simulation.";

    /// <summary>
    /// The mission of a UFO. A UFO whose mission is missing loads only before the first month (<c>Ufo::load</c> reads the
    /// link only then); the reference's movement, shield, arrival and detection paths dereference it and crash, so a
    /// shadow's execution stops the tick here (S15b).
    /// </summary>
    private AlienMissionSnapshot RequireUfoMission(UfoSnapshot ufo) =>
        FindMission(ufo.MissionId) ?? throw new UnsupportedTickException(UfoMissionLinkReason);

    /// <summary>Whether a landed UFO has a timer that does not end in a five-second step, or no place on the ground.</summary>
    private static bool HasInvalidLanding(UfoSnapshot ufo) =>
        ufo.SecondsRemaining <= 0 || ufo.SecondsRemaining % 5 != 0 || ufo.Altitude != WorldAltitudes.Ground;

    private void MoveUfos(CampaignState.TimeEffects effects)
    {
        _ufoArrivalEndedTick = false;
        _ufoIsAttackingThisTick = false;
        // GeoscapeState::time5Seconds returns once the campaign is lost; a won campaign's tick runs on (D4).
        if (campaign.Ending == 2)
        {
            _ufoArrivalEndedTick = true;
            return;
        }
        for (var index = 0; index < _ufos.Count; index++)
        {
            var ufo = _ufos[index];
            if (ufo.Status == UfoStatus.Crashed)
            {
                _ufos[index] = WorldCrashedUfo.FiveSeconds(ufo);
                continue;
            }
            if (ufo.Status == UfoStatus.Landed)
            {
                if (HasInvalidLanding(ufo)) throw new UnsupportedTickException("Landed UFO timer or altitude is invalid.");
                _ufos[index] = ufo.SecondsRemaining == 5 ? LiftUfo(ufo) :
                    ufo with { SecondsRemaining = ufo.SecondsRemaining - 5 };
                continue;
            }
            if (ufo.Status != UfoStatus.Flying) continue;
            if ((ufo.Hunting || ufo.Escorting) && Resolve(ufo.Destination) is { } target &&
                !SameTargetCoordinates(ufo.Destination!, target.Longitude, target.Latitude))
                ufo = ufo with { Destination = target };
            var destination = ufo.Destination ?? throw new UnsupportedTickException(UfoDestinationReason);
            var (place, to) = (ufo.Place, DestinationPlace(ufo, destination));
            var speedRadian = WorldGeometry.RadianSpeed(ufo.Speed);
            var vector = WorldGeometry.SpeedVector(place, to, speedRadian);
            var distance = WorldGeometry.Distance(place, to);
            var moved = WorldGeometry.MoveRaw(place, to, speedRadian, vector, distance);
            var arrives = WorldGeometry.Arrives(moved, to, speedRadian, distance);
            var raw = moved.IsNormalized ? (WorldPosition?)null : moved;
            if (raw is not null) moved = WorldPosition.Fold(moved.Longitude, moved.Latitude);
            var missionGoesOn = !ufo.Hunting && !ufo.Escorting;
            if (ufo.Hunting && arrives)
            {
                // A hunter-killer reached its craft: the attack starts and the UFO skips its shield recharge.
                var arrived = _ufos[index];
                _ufos[index] = ufo with
                {
                    Longitude = moved.Longitude,
                    Latitude = moved.Latitude,
                    RawPoint = raw,
                    SpeedRadian = speedRadian,
                    SpeedLongitude = vector.Longitude,
                    SpeedLatitude = vector.Latitude,
                    Direction = WorldAltitudes.Direction(vector.Longitude, vector.Latitude),
                };
                if (TryHunterKillerAttack(index)) continue;
                _ufos[index] = arrived;
                // time5Seconds attacks a craft that lives; at one destroyed in a fight the hunter's mission goes on, as at a waypoint. The
                // craft is lost later in the tick, which promotes it (DueCraftEvent).
                missionGoesOn = TargetCraft(ufo.Destination!) is { } hunted &&
                    IsLostCraft(hunted.Logistics, campaign.Content.RuntimeRules.Crafts[hunted.Rule].Value);
            }
            if (missionGoesOn && arrives)
            {
                var mission = RequireUfoMission(ufo);
                var trajectory = campaign.Content.RuntimeRules.UfoTrajectories[
                    campaign.Content.RuntimeRules.UfoTrajectories.GetRequired(ufo.TrajectoryId)].Value;
                if (!mission.Interrupted && ufo.TrajectoryPoint + 1 < trajectory.Waypoints.Count)
                {
                    if (IsBaseAssaultArrival(ufo, trajectory) && !IsSiteConversion(ufo, mission, trajectory))
                    {
                        ArriveForBaseAssault(index, ufo, mission, trajectory, moved, effects);
                        _ufoArrivalEndedTick = true;
                        break;
                    }
                    if (!CanAdvanceOrdinaryWaypoint(ufo, mission, trajectory))
                        throw new UnsupportedTickException(UfoWaypointArrivalReason);
                    var arrived = AdvanceOrdinaryWaypoint(ufo, mission, trajectory, moved);
                    if (IsSiteConversion(ufo, mission, trajectory))
                    {
                        _ufos[index] = ConvertUfoToSite(arrived, mission, effects);
                        if (_ufos[index].Status == UfoStatus.Destroyed)
                        {
                            _ufoArrivalEndedTick = true;
                            break;
                        }
                        _ufos[index] = RechargeUfoShield(_ufos[index]);
                        continue;
                    }
                    if (CreatesLandingBase(ufo, mission, trajectory))
                    {
                        var rule = MissionRule(mission);
                        var handle = WorldObjectiveBaseSpawn.Deployment(campaign.Content.RuntimeRules, rule,
                            new(0, 0, 0, 0, 0, ""), campaign.Random);
                        SpawnMissionAlienBase(mission, rule, handle, arrived.Position);
                    }
                    // The switch entered its FLYING branch, so this also recharges on landing.
                    _ufos[index] = RechargeUfoShield(arrived);
                    if (campaign.Options.UfoLandingAlert && arrived.Status == UfoStatus.Landed &&
                        arrived.Detected && arrived.LandId != 0)
                        effects.Notify(new UfoLanded(arrived.UniqueId, arrived.LandId));
                    continue;
                }
                // Ufo::think stops at the waypoint; AlienMission::ufoReachedWaypoint
                // destroys an interrupted UFO or one at the trajectory's last point.
                if (ufo.Detected && HasArrivalContactFollowers(ufo))
                    effects.Notify(new UfoContactLost(ufo.UniqueId) { MarkerId = ufo.Id });
                _ufos[index] = ufo with
                {
                    Longitude = moved.Longitude,
                    Latitude = moved.Latitude,
                    RawPoint = raw,
                    Speed = 0,
                    SpeedRadian = 0,
                    SpeedLongitude = 0,
                    SpeedLatitude = 0,
                    Direction = "STR_NONE_UC",
                    Detected = false,
                    Status = UfoStatus.Destroyed,
                };
                _ufoArrivalEndedTick = true;
                break;
            }
            _ufos[index] = RechargeUfoShield(ufo with
            {
                Longitude = moved.Longitude,
                Latitude = moved.Latitude,
                RawPoint = raw,
                SpeedRadian = speedRadian,
                SpeedLongitude = vector.Longitude,
                SpeedLatitude = vector.Latitude,
                Direction = WorldAltitudes.Direction(vector.Longitude, vector.Latitude),
            });
        }
    }

    private bool HasArrivalContactFollowers(UfoSnapshot ufo)
    {
        // MovingTarget::setDestination registers both UFO and craft followers.
        foreach (var follower in _ufos)
            if (FollowsUfo(follower.Destination, ufo)) return true;
        foreach (var owner in campaign.BaseStates)
            foreach (var craft in owner.Crafts)
                if (FollowsUfo(craft.Logistics.Destination, ufo)) return true;
        return false;
    }

    private bool CanAdvanceOrdinaryWaypoint(
        UfoSnapshot ufo, AlienMissionSnapshot mission, RuntimeUfoTrajectoryRule trajectory)
    {
        var nextWaypoint = ufo.TrajectoryPoint + 1;
        var altitude = trajectory.Altitude(nextWaypoint);
        if (altitude < 0 || altitude >= WorldAltitudes.All.Count)
            return false;
        var rules = campaign.Content.RuntimeRules;
        var missionRule = rules.AlienMissions.GetRequiredValue(mission.RuleId);
        var waveIndex = MissionWaveIndex(ufo, mission, missionRule);
        if ((uint)waveIndex >= (uint)missionRule.Waves.Count) return false;
        var conversion = IsSiteConversion(ufo, mission, trajectory);
        if (altitude == 0 && ufo.TrajectoryId == RuntimeUfoTrajectoryRule.RetaliationAssaultRun && !conversion)
            return false;
        var ufoRule = rules.Ufos.GetRequiredValue(ufo.RuleId);
        if (altitude == 0)
        {
            // Ufo::think asserts that a UFO which stands on the ground has time left (ADR 0045); a crashed one may have none.
            if (!conversion && LandingAllowed(ufo.Destination!.Position, ufoRule) &&
                (trajectory.GroundTimer is < 0 or > int.MaxValue / 5 ||
                    trajectory.GroundTimer == 0 && !IsCrashed(ufo, ufoRule, ufoRule.StatsForRace(mission.Race).DamageMaximum))) return false;
        }
        // The race bonus may take a number of the rule past the range.
        return HasUfoStatistics(ufo);
    }

    // Where the reference has the target of a UFO: an escort's leader may be off the globe.
    private WorldPosition DestinationPlace(UfoSnapshot ufo, WorldTargetReference destination) =>
        ufo.Escorting && destination.Kind == WorldTargetKind.Ufo && TargetUfo(destination) is { } leader ? leader.Place : destination.Position;

    /// <summary>Ufo::isCrashed: destroyed, or past half damage unless kamikaze or unmanned.</summary>
    private static bool IsCrashed(UfoSnapshot ufo, RuntimeUfoRule rule, int damageMaximum) =>
        ufo.Damage >= damageMaximum || !rule.Unmanned && ufo.HuntBehavior != 1 && ufo.Damage > damageMaximum / 2;

    private static void ValidateWaypointPosition(double longitude, double latitude)
    {
        var position = WorldPosition.Create(longitude, latitude);
        if (!position.IsNormalized)
            throw new InvalidDataException("A mission area can generate an invalid UFO waypoint.");
    }

    private UfoSnapshot AdvanceOrdinaryWaypoint(
        UfoSnapshot ufo, AlienMissionSnapshot mission, RuntimeUfoTrajectoryRule trajectory, WorldPosition position)
    {
        var rules = campaign.Content.RuntimeRules;
        var nextWaypoint = ufo.TrajectoryPoint + 1;
        var region = rules.Regions.GetRequiredValue(mission.RegionId);
        var ufoRule = rules.Ufos.GetRequiredValue(ufo.RuleId);
        // The pinned ufoReachedWaypoint calls getWaypoint twice: the first result is
        // discarded on the ordinary path, and the second becomes the destination.
        // Preserve both selections, including land retries and their random choices.
        var missionRule = MissionRule(mission);
        var wave = missionRule.Waves[MissionWaveIndex(ufo, mission, missionRule)];
        _ = OrdinaryWaypoint(mission, trajectory, nextWaypoint, region, ufoRule, wave);
        if (campaign.Options.AggressiveRetaliation && missionRule.Objective == RuntimeMissionObjective.Retaliation &&
            trajectory.Zone(nextWaypoint) != 5)
            foreach (var owner in campaign.BaseStates)
                if (WorldGeometry.InsideRegion(region, new(owner.Longitude, owner.Latitude)))
                {
                    // The reference shadows this result with its second getWaypoint call.
                    var radius = Math.PI / 12;
                    _ = WorldGeometry.RandomDouble(campaign.Random, owner.Longitude - radius, owner.Longitude + radius);
                    _ = WorldGeometry.RandomDouble(campaign.Random, owner.Latitude - radius, owner.Latitude + radius);
                    break;
                }
        var randomPosition = OrdinaryWaypoint(mission, trajectory, nextWaypoint, region, ufoRule, wave);
        // AlienMission::ufoReachedWaypoint assigns the raw regional point through
        // Target::setLongitude/setLatitude, which wrap coordinates across the globe.
        var nextPosition = NormalizeWaypoint(randomPosition);
        var landed = trajectory.Altitude(nextWaypoint) == 0;
        var conversion = IsSiteConversion(ufo, mission, trajectory);
        var landingAllowed = landed && LandingAllowed(position, ufoRule);
        // The ground branch still assigns the landing timer and marker to a crashed UFO.
        var crashed = landed && !conversion &&
            IsCrashed(ufo, ufoRule, ufoRule.StatsForRace(mission.Race).DamageMaximum);
        // Ufo::think stops a UFO at a waypoint, but no hunter, which keeps its speed where it lands at the place of its target.
        var speed = landed ? ufo.Hunting ? ufo.Speed : 0 : trajectory.Speed(nextWaypoint, ufoRule.StatsForRace(mission.Race).SpeedMaximum);
        var speedRadian = WorldGeometry.RadianSpeed(speed);
        var vector = WorldGeometry.SpeedVector(position, nextPosition, speedRadian);
        return ufo with
        {
            TrajectoryPoint = nextWaypoint,
            // Ufo::setDestination ends a hunt and keeps the waypoint that it was to return to.
            Hunting = false,
            Longitude = position.Longitude,
            Latitude = position.Latitude,
            RawPoint = null,
            Altitude = WorldAltitudes.All[trajectory.Altitude(nextWaypoint)],
            Status = crashed ? UfoStatus.Crashed : landed ? UfoStatus.Landed : UfoStatus.Flying,
            LandId = conversion ? ufo.LandId : !landed ? 0 : landingAllowed && ufo.Detected && ufo.LandId == 0
                ? AllocateUfoId("STR_LANDING_SITE") : ufo.LandId,
            SecondsRemaining = landed && !conversion ? (landingAllowed ? checked(trajectory.GroundTimer * 5) : 5) : ufo.SecondsRemaining,
            Destination = new WorldTargetReference(WorldTargetKind.Waypoint,
                WorldTargetReference.WaypointType, 0, nextPosition.Longitude, nextPosition.Latitude),
            Speed = speed,
            SpeedRadian = speedRadian,
            SpeedLongitude = vector.Longitude,
            SpeedLatitude = vector.Latitude,
            Direction = WorldAltitudes.Direction(vector.Longitude, vector.Latitude),
        };
    }

    private WorldPosition OrdinaryWaypoint(AlienMissionSnapshot mission, RuntimeUfoTrajectoryRule trajectory,
        int point, RuntimeRegionRule region, RuntimeUfoRule ufoRule, RuntimeMissionWave wave)
    {
        var rules = campaign.Content.RuntimeRules;
        var missionRule = rules.AlienMissions.GetRequiredValue(mission.RuleId);
        // getWaypoint validates the zone before choosing the final operation-base destination.
        var areas = WorldGeometry.MissionAreas(region, trajectory.Zone(point));
        if (mission.MissionSiteZoneArea != -1 && wave.Objective && trajectory.Zone(point) == missionRule.SpawnZone)
        {
            var area = SelectedMissionArea(region, missionRule.SpawnZone, mission.MissionSiteZoneArea);
            return wave.ObjectiveOnTheLandingSite
                ? WorldGeometry.MissionSiteLandPoint(region, rules.Campaign.Globe, missionRule.SpawnZone,
                    mission.MissionSiteZoneArea, ufoRule.FakeWaterLandingChance, campaign.Random)
                : new WorldPosition(area.LongitudeMinimum, area.LatitudeMinimum);
        }
        if (missionRule.OperationType != RuntimeMissionOperationType.Space &&
            point >= trajectory.Waypoints.Count - 1 && MissionSourceBase(mission) is { } source)
            return source.Position;
        return point + 1 < trajectory.Waypoints.Count && trajectory.Altitude(point + 1) == 0
            ? WorldGeometry.LandPoint(region, rules.Campaign.Globe, trajectory.Zone(point),
                ufoRule.FakeWaterLandingChance, campaign.Random)
            : WorldGeometry.RandomPoint(region, trajectory.Zone(point), -1, campaign.Random);
    }

    private bool LandingAllowed(WorldPosition position, RuntimeUfoRule rule) =>
        WorldGeometry.InsideLand(campaign.Content.RuntimeRules.Campaign.Globe, position) &&
        (!WorldGeometry.InsideFakeUnderwaterTexture(campaign.Content.RuntimeRules.Campaign.Globe, position) ||
            rule.FakeWaterLandingChance > 0);

    private AlienMissionSnapshot? FindMission(int id)
    {
        // Avoid captured predicates, as the test of a five-second tick's events asks this in every tick.
        foreach (var mission in _missions)
            if (mission.Id == id) return mission;
        return null;
    }

    private bool TryUfoLiftSpeed(UfoSnapshot ufo, AlienMissionSnapshot mission, out int speed)
    {
        speed = 0;
        var rules = campaign.Content.RuntimeRules;
        var rule = rules.Ufos.GetRequiredValue(ufo.RuleId);
        if (!rules.UfoTrajectories.TryGet(ufo.TrajectoryId, out var trajectoryId)) return false;
        var trajectory = rules.UfoTrajectories[trajectoryId].Value;
        if ((uint)ufo.TrajectoryPoint >= (uint)trajectory.Waypoints.Count) return false;
        var maximum = (long)rule.Stats.SpeedMaximum + rule.RaceBonus(mission.Race).SpeedMaximum;
        if (maximum is < int.MinValue or > int.MaxValue) return false;
        speed = trajectory.Speed(ufo.TrajectoryPoint, (int)maximum);
        return true;
    }

    private bool TryLiftUfo(UfoSnapshot ufo, bool fromSite, out UfoSnapshot lifted, out int score)
    {
        lifted = ufo;
        score = 0;
        var mission = FindMission(ufo.MissionId);
        if (mission is null || !TryUfoLiftSpeed(ufo, mission, out var speed)) return false;
        var rules = campaign.Content.RuntimeRules;
        var missionRule = rules.AlienMissions.GetRequiredValue(mission.RuleId);
        (lifted, score) = WorldUfoLift.Advance(ufo, speed, missionRule.Points, missionRule.Objective, fromSite);
        return true;
    }

    private UfoSnapshot LiftUfo(UfoSnapshot ufo, bool fromSite = false)
    {
        // Native target pointers see earlier actors after movement. setSpeed
        // recalculates the lift vector without moving the landed UFO itself.
        if ((ufo.Hunting || ufo.Escorting) && ufo.Destination is { Kind: WorldTargetKind.Ufo or WorldTargetKind.Craft } &&
            Resolve(ufo.Destination) is { } target &&
            !SameTargetCoordinates(ufo.Destination, target.Longitude, target.Latitude))
            ufo = ufo with { Destination = target };
        RequireUfoMission(ufo);
        if (!TryLiftUfo(ufo, fromSite, out var lifted, out var score))
            throw new UnsupportedTickException(fromSite
                ? "Mission site UFO reactivation speed exceeds the supported range." : "UFO speed is invalid.");
        if (score != 0) ScoreUfoActivity(ufo, score, campaign.Content.RuntimeRules);
        // ufoLifting retains the landing ID until the next airborne waypoint, and
        // does not move or recharge shields in this landed branch of time5Seconds.
        return lifted;
    }

    private static int MissionWaveIndex(
        UfoSnapshot ufo, AlienMissionSnapshot mission, RuntimeAlienMissionRule missionRule)
        => WorldMissionWave.Infer(ufo.MissionWaveNumber, mission.NextWave, missionRule.Waves.Count);

    private void RemoveDestroyedUfos(CampaignState.TimeEffects _)
    {
        if (_ufoArrivalEndedTick) return;
        for (var index = _ufos.Count - 1; index >= 0; index--)
        {
            var ufo = _ufos[index];
            if (ufo.Status != UfoStatus.Destroyed) continue;
            // MissionSite::_ufo keeps pointing at the deleted UFO; only a save can link one that is not dormant (ADR 0045).
            foreach (var site in _sites)
                if (site.UfoUniqueId == ufo.UniqueId) throw new UnsupportedTickException(SiteUfoExpiryReason);
            for (var missionIndex = 0; missionIndex < _missions.Count; missionIndex++)
            {
                var mission = _missions[missionIndex];
                if (mission.Id != ufo.MissionId) continue;
                if (mission.LiveUfos <= 0)
                    throw new InvalidDataException("A destroyed UFO has no live mission count to release.");
                _missions[missionIndex] = mission with { LiveUfos = mission.LiveUfos - 1 };
                break;
            }
            for (var followerIndex = 0; followerIndex < _ufos.Count; followerIndex++)
            {
                var follower = _ufos[followerIndex];
                if (!follower.Escorting || !FollowsUfo(follower.Destination, ufo)) continue;
                // Target::~Target leaves such a follower with the deleted UFO as its destination. One that flies was refused before its step.
                if (follower.OriginalWaypoint is not { IsNormalized: true }) throw new UnsupportedTickException(HuntStateReason);
                _ufos[followerIndex] = WorldHunting.Restore(follower);
            }
            _ufos.RemoveAt(index);
        }
    }
}
