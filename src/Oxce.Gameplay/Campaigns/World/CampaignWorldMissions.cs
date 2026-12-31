using Oxce.Mods.Rulesets.Runtime;
using Oxce.Mods.Rulesets.CampaignStart;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>
/// AlienMission::think's half-hour countdown, ordinary airborne UFO waves, and waves
/// without a UFO or site. Other outcomes remain guarded until their creation and script
/// consequences have handlers.
/// </summary>
internal sealed partial class CampaignWorld
{
    private void RegisterMissionOperations(CampaignCapabilityRegistry registry)
    {
        registry.Timed(CampaignTimeTrigger.OneDay, CampaignTimeOrder.DayWorldMissionInterruption,
            "alien mission research interruption", InterruptMissionsDaily);
        registry.Timed(CampaignTimeTrigger.ThirtyMinutes, CampaignTimeOrder.ThirtyMinutesWorldMissions,
            "alien mission countdown", AdvanceMissionCountdowns);
    }

    /// <summary>
    /// Every reason the world's preflight on a shadow gives as a mark, for what the run itself decides (ADR 0035, "Promotion"):
    /// <see cref="MarkUfoMovement"/> takes no other, and <c>tools/generate-refusal-inventory.py</c> reads this list into the inventory's
    /// mark class, which its <c>MARKS</c> must hold (branch audit X-M1). A sentence here may also refuse a tick the shadow cannot run
    /// (ADR 0045).
    /// </summary>
    internal static readonly IReadOnlySet<string> WorldMarkReasons = new HashSet<string>(StringComparer.Ordinal)
    {
        UfoStateReason, UfoDestinationReason, UfoWaypointArrivalReason, UfoMissionLinkReason,
        CraftSpeedAlternativesSignal, EscortSpeedAlternativesSignal,
    };

    private static string DecidedMark(string reason) => WorldMarkReasons.Contains(reason) ? reason
        : throw new InvalidOperationException($"The mark '{reason}' is not a decided mark.");

    private string? MissionSchedulingReason(CampaignTimeTrigger highest, IReadOnlySet<string>? guaranteedResearch)
    {
        if (highest < CampaignTimeTrigger.ThirtyMinutes) return null;
        var work = 0;
        long sourceBaseWork = 0;
        long cleanupWork = 0;
        long geometryWork = 0;
        foreach (var saved in _missions)
        {
            var mission = MissionAfterDailyResearch(saved, guaranteedResearch);
            var rule = campaign.Content.RuntimeRules.AlienMissions[
                campaign.Content.RuntimeRules.AlienMissions.GetRequired(mission.RuleId)].Value;
            if (IsOver(mission, rule))
            {
                if (MissionExpiryReason(mission, rule, ref cleanupWork) is { } expiryReason) return expiryReason;
                continue;
            }
            if (mission.Interrupted || mission.MultiUfoRetaliationInProgress && !rule.MultiUfoRetaliationExtra ||
                mission.NextWave >= rule.Waves.Count)
                continue;
            if (mission.SpawnCountdown > 30) continue;
            if (rule.Objective == RuntimeMissionObjective.Infiltration && rule.EndlessInfiltration &&
                rule.Waves.All(wave => wave.SpawnTimer == 0)) return WaveWorkReason;
            foreach (var step in DueWaveSteps(mission, rule))
            {
                if (++work > MaximumImmediateWaveSteps) return WaveWorkReason;
                if (step.AlienBase is not null)
                {
                    sourceBaseWork += _alienBases.Count;
                    if (sourceBaseWork > MaximumWorldWork) return ForecastLimits.AlienMissionSourceBaseLookupsWork;
                }
                if (CompletesInfiltration(step, rule, rule.Waves[step.NextWave]) &&
                    InfiltrationReason(step, rule, highest, ref geometryWork) is { } infiltrationReason) return infiltrationReason;
                if (CompletesBaseObjective(step, rule, rule.Waves[step.NextWave]) &&
                    ObjectiveBaseSpawnReason(step, rule, highest, ref geometryWork) is { } baseReason) return baseReason;
                if (IsDirectSiteWave(step, rule) || CanAdvanceNoObjectWave(step, rule))
                {
                    var finishes = step.NextWave + 1 == rule.Waves.Count &&
                        (ulong)step.NextUfoCounter + 1 >= rule.Waves[step.NextWave].UfoCount;
                    if (finishes && !(rule.Objective == RuntimeMissionObjective.Infiltration && rule.EndlessInfiltration) &&
                        step.LiveUfos == 0 &&
                        MissionExpiryReason(step, rule, ref cleanupWork) is { } expiryReason) return expiryReason;
                    continue;
                }
                if (!CanRunOrdinaryUfoWave(step, rule)) return OrdinaryWaveRefusal(step, rule, WaveSpawnReason);
            }
        }
        return null;
    }

    private string? MissionExpiryReason(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule, ref long work)
    {
        // Check both existing completion and completion forecast within this tick.
        // Saved live counts alone cannot prove that deleting the mission is safe.
        work += _ufos.Count + (long)campaign.BaseStates.Count;
        return work > MaximumWorldWork ? ForecastLimits.RetaliationMissionCleanupWork : MissionExpiryReason(mission, rule);
    }

    private string? MissionExpiryReason(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule)
    {
        foreach (var ufo in _ufos)
            if (ufo.MissionId == mission.Id) return "Alien mission cannot expire while UFOs still reference it.";
        return rule.Objective != RuntimeMissionObjective.Retaliation &&
            campaign.BaseStates.Any(owner => owner.RetaliationMissionId == mission.Id)
            ? "A non-retaliation mission cannot expire while a base links it as retaliation." : null;
    }

    private void AdvanceMissionCountdowns(CampaignState.TimeEffects effects)
    {
        for (var index = 0; index < _missions.Count; index++)
        {
            var mission = _missions[index];
            var rule = campaign.Content.RuntimeRules.AlienMissions[
                campaign.Content.RuntimeRules.AlienMissions.GetRequired(mission.RuleId)].Value;
            var previousBaseCount = _alienBases.Count;
            _missions[index] = ThinkMission(mission, rule, index);
            // GeoscapeState::time30Minutes only reveals the last base born during
            // this mission's think. Direct late hunting and UFO landing callers
            // intentionally do not apply showAlienBase.
            if (_alienBases.Count > previousBaseCount &&
                WorldObjectiveBaseSpawn.RevealAfterMissionThink(true, _alienBases[^1].Discovered, rule.ShowAlienBase))
            {
                var alienBase = _alienBases[^1] with { Discovered = true };
                _alienBases[^1] = alienBase;
                effects.Notify(new AlienBaseDiscovered(alienBase.Id, alienBase.DeploymentId));
            }
        }

        for (var index = _missions.Count - 1; index >= 0; index--)
        {
            var mission = _missions[index];
            var rule = campaign.Content.RuntimeRules.AlienMissions[
                campaign.Content.RuntimeRules.AlienMissions.GetRequired(mission.RuleId)].Value;
            if (IsOver(mission, rule))
            {
                if (MissionExpiryReason(mission, rule) is { } reason) throw new UnsupportedTickException(reason);
                if (rule.Objective == RuntimeMissionObjective.Retaliation)
                    foreach (var owner in campaign.BaseStates)
                        if (owner.RetaliationMissionId == mission.Id) owner.RetaliationMissionId = null;
                _missions.RemoveAt(index);
            }
        }
    }

    private AlienMissionSnapshot AdvanceWaveCounters(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule, bool spawnsUfo)
    {
        var counter = (ulong)mission.NextUfoCounter + 1;
        var nextWave = mission.NextWave;
        if (counter >= rule.Waves[nextWave].UfoCount) { counter = 0; nextWave++; }
        var countdown = nextWave < rule.Waves.Count
            ? WorldTrajectory.SpawnCountdown(checked((int)rule.Waves[nextWave].SpawnTimer), campaign.Random)
            : mission.SpawnCountdown;
        return mission with
        {
            NextWave = nextWave,
            NextUfoCounter = checked((int)counter),
            SpawnCountdown = countdown,
            LiveUfos = spawnsUfo ? checked(mission.LiveUfos + 1) : mission.LiveUfos,
        };
    }

    private AlienMissionSnapshot ThinkMission(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule, int index)
    {
        if (mission.Interrupted || mission.MultiUfoRetaliationInProgress && !rule.MultiUfoRetaliationExtra ||
            mission.NextWave >= rule.Waves.Count) return mission;
        if (mission.SpawnCountdown > 30) return mission with { SpawnCountdown = mission.SpawnCountdown - 30 };
        for (var work = 0; ; work++)
        {
            if (work >= MaximumImmediateWaveSteps)
                throw new UnsupportedTickException(WaveWorkReason);
            var spawnsUfo = CanRunOrdinaryUfoWave(mission, rule);
            var spawnsSite = IsDirectSiteWave(mission, rule);
            // A mission that the tick itself made meets the decided refusals (ADR 0045) here alone; a saved one also in the forecast.
            if (!spawnsUfo && !spawnsSite && !CanAdvanceNoObjectWave(mission, rule))
                throw new UnsupportedTickException(OrdinaryWaveRefusal(mission, rule, WaveSpawnReason));
            var wave = rule.Waves[mission.NextWave];
            if (InstantRetaliationWithoutTarget(mission, rule)) mission = mission with { Interrupted = true };
            if (spawnsSite && (wave.Trajectory is null || !CanAdvanceWaveCounters(mission, rule, wave)))
                throw new UnsupportedTickException(DirectSiteWaveReason);
            if (spawnsUfo) _ufos.Add(SpawnOrdinaryUfo(mission, wave));
            if (spawnsSite) SpawnDirectSite(mission, rule);
            var completesBase = CompletesBaseObjective(mission, rule, wave);
            var completesInfiltration = CompletesInfiltration(mission, rule, wave);
            mission = AdvanceWaveCounters(mission, rule, spawnsUfo);
            if (completesBase) CompleteBaseObjective(mission, rule);
            if (completesInfiltration)
            {
                CompleteInfiltration(mission, rule);
                if (rule.EndlessInfiltration) mission = WorldInfiltration.Restart(mission, rule, campaign.Random);
            }
            _missions[index] = mission;
            // Recursion tests the original timer, not the rounded countdown.
            if (mission.Interrupted || mission.NextWave == rule.Waves.Count || rule.Waves[mission.NextWave].SpawnTimer != 0) break;
        }
        return mission;
    }

    private static bool IsOver(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule) =>
        mission.Interrupted && mission.LiveUfos == 0 ||
        !(rule.Objective == RuntimeMissionObjective.Infiltration && rule.EndlessInfiltration) &&
        mission.NextWave == rule.Waves.Count && mission.LiveUfos == 0;

    private bool CanAdvanceNoObjectWave(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule)
    {
        var wave = rule.Waves[mission.NextWave];
        if (InstantRetaliationWithoutTarget(mission, rule))
            return wave.Trajectory is not null &&
                !(wave.Ufo is null && wave.Deployment is { } instantDeployment &&
                    campaign.Content.RuntimeRules.AlienDeployments[instantDeployment].Value.MarkerName.Length != 0) &&
                CanAdvanceWaveCounters(mission, rule, wave);
        if (rule.Objective is RuntimeMissionObjective.Retaliation or RuntimeMissionObjective.InstantRetaliation &&
            RetaliationCandidates(mission, rule).Count != 0) return false;
        if (SuppressedSupplyWave(mission, rule, wave))
            return wave.Trajectory is not null && CanAdvanceWaveCounters(mission, rule, wave);
        if (wave.Ufo is not null || wave.Trajectory is null ||
            rule.Objective == RuntimeMissionObjective.Site && wave.Objective ||
            wave.Deployment is { } deployment && campaign.Content.RuntimeRules.AlienDeployments[deployment].Value.MarkerName.Length != 0)
            return false;
        return CanAdvanceWaveCounters(mission, rule, wave);
    }

    private bool SuppressedSupplyWave(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule, RuntimeMissionWave wave) =>
        rule.Objective == RuntimeMissionObjective.Supply &&
        (wave.Ufo is null ? wave.Deployment is null : wave.Objective && MissionSourceBase(mission) is null);

    /// <summary>
    /// The wave spawns an ordinary UFO and its counters advance: what the execution needs (S15e).
    /// </summary>
    private bool CanRunOrdinaryUfoWave(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule) =>
        OrdinaryUfoWaveRun(mission, rule) == OrdinaryWave.Runs;

    /// <summary>
    /// The refusal of an ordinary wave the execution cannot run: <paramref name="boundary"/>, or <see cref="WaveNotPortedReason"/>
    /// when the reference plays the wave and the port has not ported it (branch audit X-M2).
    /// </summary>
    private string OrdinaryWaveRefusal(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule, string boundary) =>
        OrdinaryUfoWaveRun(mission, rule) == OrdinaryWave.NotPorted ? WaveNotPortedReason : boundary;

    private enum OrdinaryWave { Runs, Refused, NotPorted }

    private OrdinaryWave OrdinaryUfoWaveRun(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule)
    {
        if (InstantRetaliationWithoutTarget(mission, rule) || mission.LiveUfos == int.MaxValue)
            return OrdinaryWave.Refused;
        var wave = SpawnWave(mission, rule);
        if (wave.Ufo is not { } ufoHandle || wave.Trajectory is not { } trajectoryHandle ||
            SuppressedSupplyWave(mission, rule, wave))
            return OrdinaryWave.Refused;
        var rules = campaign.Content.RuntimeRules;
        var ufoRule = rules.Ufos[ufoHandle].Value;
        var trajectory = rules.UfoTrajectories[trajectoryHandle].Value;
        if (trajectory.Waypoints.Count < 2 ||
            trajectory.Altitude(0) != 0 && !IsAirborne(trajectory.Altitude(0)) ||
            trajectory.Altitude(1) != 0 && !IsAirborne(trajectory.Altitude(1)))
            return OrdinaryWave.Refused;
        var stats = ufoRule.StatsForRace(mission.Race);
        // A negative speed within int is played by the reference (ADR 0045, S15f); one outside int overflows there.
        var negativeSpeed = (long)stats.SpeedMaximum * trajectory.Waypoints[0].SpeedPercentage / 100 is < 0 and >= int.MinValue;
        if (!TryNewbornInitialSpeed(trajectory, stats.SpeedMaximum, out _) && !negativeSpeed) return OrdinaryWave.Refused;
        if (trajectory.Altitude(0) == 0 &&
            (rule.Objective == RuntimeMissionObjective.Supply || trajectory.GroundTimer <= 0 || trajectory.GroundTimer > int.MaxValue / 5))
            return OrdinaryWave.Refused;
        if (!CanAdvanceWaveCounters(mission, rule, wave)) return OrdinaryWave.Refused;
        // Played by the reference, not ported (ADR 0045, S15f): a ground start with no damage capacity is born crashed, a negative
        // shield capacity starts at -1, a negative speed flies. The half-hour UFO handler scores and detects this ship after spawning.
        if (trajectory.Altitude(0) == 0 && stats.DamageMaximum <= 0 ||
            !WorldUfoShields.IsValid(-1, stats.ShieldCapacity, stats.ShieldRechargeInGeoscape) || negativeSpeed)
            return OrdinaryWave.NotPorted;
        return OrdinaryWave.Runs;
    }

    private static bool TryNewbornInitialSpeed(RuntimeUfoTrajectoryRule trajectory, int maximum, out int speed)
    {
        var value = (long)maximum * trajectory.Waypoints[0].SpeedPercentage / 100;
        speed = value is >= 0 and <= int.MaxValue ? (int)value : 0;
        return value is >= 0 and <= int.MaxValue;
    }

    private long OrdinaryWaypointLandWork(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule,
        RuntimeMissionWave wave, RuntimeUfoTrajectoryRule trajectory, RuntimeRegionRule region, int point)
    {
        var selected = mission.MissionSiteZoneArea != -1 && wave.Objective && trajectory.Zone(point) == rule.SpawnZone;
        if (selected && !wave.ObjectiveOnTheLandingSite) return 0;
        if (!selected && (trajectory.Waypoints.Count <= point + 1 || trajectory.Altitude(point + 1) != 0)) return 0;
        if (!selected && WorldGeometry.MissionAreas(region, trajectory.Zone(point))[0].IsPoint) return 0;
        var scan = GlobeLandQueryWork();
        // Selected site areas omit the ordinary region query and city bypass.
        // Callers reserve once at birth and twice at ordinary waypoint arrival.
        return 100 * (2 * scan + (selected ? 0 : region.Areas.Count) + 1);
    }

    // Runtime globe rules are immutable for this campaign; avoid rescanning the
    // polygon collection for each candidate wave and each preflight caller.
    private long? _globeLandQueryWork;

    private long GlobeLandQueryWork()
    {
        if (_globeLandQueryWork is { } cached) return cached;
        long scan = 1;
        foreach (var polygon in campaign.Content.RuntimeRules.Campaign.Globe.Polygons)
            scan += 1L + 4L * polygon.Points.Count;
        _globeLandQueryWork = scan;
        return scan;
    }

    private AlienBaseSnapshot? MissionSourceBase(AlienMissionSnapshot mission)
    {
        if (mission.AlienBase is null) return null;
        foreach (var candidate in _alienBases)
            if (FollowsAlienBase(mission.AlienBase, candidate)) return candidate;
        return null;
    }

    private static MissionArea SelectedMissionArea(RuntimeRegionRule region, int zone, int index)
    {
        var areas = WorldGeometry.MissionAreas(region, zone);
        if ((uint)index >= (uint)areas.Count) throw new InvalidDataException($"Mission zone {zone} has no area {index}.");
        var area = areas[index];
        ValidateWaypointPosition(area.LongitudeMinimum, area.LatitudeMinimum);
        ValidateWaypointPosition(area.LongitudeMaximum, area.LatitudeMaximum);
        return area;
    }

    private readonly record struct SpawnArea(WorldPosition Center, double Radius);

    // A bound on the worst case the land forecasts admit (100 tries scanning every polygon per selection). Real
    // globes need far more than the fixture globes did: on Rosigma's 3,253-point globe each newborn replacement is
    // charged about 5,560,000; one month tick of Early.sav about 183,000,000 (branch 6 S3) and of Begining.sav about
    // 2,550,000,000 (branch 6 S5).
    private static long MaximumSpawnLandWork => ForecastLimits.Budget(FixtureWorkBounds ? 10_000_000 : 10_000_000_000);

    private static bool TrySpawnArea(MissionArea area, out SpawnArea result)
    {
        result = default;
        ValidateWaypointPosition(area.LongitudeMinimum, area.LatitudeMinimum);
        ValidateWaypointPosition(area.LongitudeMaximum, area.LatitudeMaximum);
        // A point has no uncertain latitude interval. Preserve Target's pole
        // normalization already supported by the former point-origin projection.
        if (area.IsPoint)
        {
            result = new(WorldPosition.Create(area.LongitudeMinimum, area.LatitudeMinimum), 0);
            return true;
        }
        // Keep the whole raw latitude interval within a single pole domain.
        if (Math.Min(area.LatitudeMinimum, area.LatitudeMaximum) < -Math.PI / 2 ||
            Math.Max(area.LatitudeMinimum, area.LatitudeMaximum) > Math.PI / 2) return false;
        var longitudeWidth = Math.Abs(area.LongitudeMaximum - area.LongitudeMinimum);
        var latitudeWidth = Math.Abs(area.LatitudeMaximum - area.LatitudeMinimum);
        var center = WorldPosition.Create((area.LongitudeMinimum + area.LongitudeMaximum) / 2,
            (area.LatitudeMinimum + area.LatitudeMaximum) / 2);
        // A path along the meridian and parallel bounds every point in the rectangle.
        result = new(center, Math.Min(Math.PI, (longitudeWidth + latitudeWidth) / 2));
        return true;
    }

    /// <summary>
    /// The bound of where a rectangle's birth can land. A latitude beyond a pole is folded by the target's setters to anywhere
    /// on the other side of the meridian, so the whole globe bounds it (S16a); a point or an interval inside the domain is the
    /// exact bound of <see cref="TrySpawnArea"/>.
    /// </summary>
    private static SpawnArea SpawnAreaBound(MissionArea area) =>
        TrySpawnArea(area, out var bound) ? bound : new(WorldPosition.Create(
            (area.LongitudeMinimum + area.LongitudeMaximum) / 2, (area.LatitudeMinimum + area.LatitudeMaximum) / 2), Math.PI);

    private UfoSnapshot SpawnOrdinaryUfo(AlienMissionSnapshot mission, RuntimeMissionWave wave)
    {
        if (_ufos.Count >= 100_000) throw new UnsupportedTickException("World UFO population exceeds the supported limit.");
        var rules = campaign.Content.RuntimeRules;
        var missionRule = rules.AlienMissions.GetRequiredValue(mission.RuleId);
        var assault = HasRetaliationTarget(mission, missionRule);
        var original = wave;
        CampaignState.BaseState? target = null;
        if (assault)
        {
            var candidates = RetaliationCandidates(mission, missionRule);
            target = candidates[WorldRetaliation.SelectIndex(candidates.Count, campaign.Random)!.Value];
            wave = SpawnWave(mission, missionRule);
        }
        var ufoRule = rules.Ufos[wave.Ufo!.Value].Value;
        var trajectory = rules.UfoTrajectories[wave.Trajectory!.Value].Value;
        var region = rules.Regions.GetRequiredValue(mission.RegionId);
        var source = missionRule.OperationType == RuntimeMissionOperationType.Space ? null : MissionSourceBase(mission);
        var hunter = assault || missionRule.Objective == RuntimeMissionObjective.Supply && wave.Objective
            ? (HunterKiller: false, Mode: 0, Behavior: 0)
            : WorldHunting.Initialize(wave.HunterKillerPercentage == -1 ? ufoRule.HunterKillerPercentage : wave.HunterKillerPercentage,
                wave.HuntMode == -1 ? ufoRule.HuntMode : wave.HuntMode,
                wave.HuntBehavior == -1 ? ufoRule.HuntBehavior : wave.HuntBehavior, campaign.Random);
        // AlienMission::spawnUfo places an instant retaliation over its target base.
        var instant = target is not null && missionRule.Objective == RuntimeMissionObjective.InstantRetaliation;
        var position = instant ? new WorldPosition(target!.Longitude, target.Latitude)
            : source is not null && (assault || missionRule.Objective == RuntimeMissionObjective.Supply)
            ? source.Position
            : assault ? RetaliationSpawnPosition(mission, original, region, ufoRule)
            : NormalizeWaypoint(missionRule.Objective == RuntimeMissionObjective.Supply
                ? WorldGeometry.RandomPoint(region, trajectory.Zone(0), -1, campaign.Random)
                : OrdinaryWaypoint(mission, trajectory, 0, region, ufoRule, wave));
        if (source is not null && !instant) position = source.Position;
        var destination = target is not null ? new WorldPosition(target.Longitude, target.Latitude) : NormalizeWaypoint(missionRule.Objective == RuntimeMissionObjective.Supply
            ? SupplySpawnDestination(mission, wave, trajectory, region, ufoRule)
            : OrdinaryWaypoint(mission, trajectory, 1, region, ufoRule, wave));
        var stats = ufoRule.StatsForRace(mission.Race);
        // An escort takes its rule's own speed, whatever its path says; a save holds no negative one.
        if (hunter.HunterKiller && wave.Escort && stats.SpeedMaximum < 0) throw new UnsupportedTickException(ForecastLimits.UfoEscortSpeedRange);
        var speed = trajectory.Speed(0, stats.SpeedMaximum);
        var speedRadian = WorldGeometry.RadianSpeed(speed);
        var vector = WorldGeometry.SpeedVector(position, destination, speedRadian);
        var spawned = new UfoSnapshot(AllocateUfoId("STR_UFO_UNIQUE"), wave.UfoType, mission.Id,
            wave.TrajectoryId, 0, position.Longitude, position.Latitude,
            trajectory.Altitude(0) == 0 ? UfoStatus.Landed : UfoStatus.Flying,
            WorldAltitudes.All[trajectory.Altitude(0)])
        {
            HunterKiller = hunter.HunterKiller,
            HuntMode = hunter.Mode,
            HuntBehavior = hunter.Behavior,
            MissionWaveNumber = mission.NextWave,
            SecondsRemaining = trajectory.Altitude(0) == 0 ? checked(trajectory.GroundTimer * 5) : 0,
            Speed = speed,
            SpeedRadian = speedRadian,
            SpeedLongitude = vector.Longitude,
            SpeedLatitude = vector.Latitude,
            Destination = new WorldTargetReference(WorldTargetKind.Waypoint,
                WorldTargetReference.WaypointType, 0, destination.Longitude, destination.Latitude),
        };
        return WorldHunting.InitializeEscort(spawned, wave.Escort, stats.SpeedMaximum, _ufos);
    }

    private WorldPosition SupplySpawnDestination(AlienMissionSnapshot mission, RuntimeMissionWave wave,
        RuntimeUfoTrajectoryRule trajectory, RuntimeRegionRule region, RuntimeUfoRule ufoRule)
    {
        if (trajectory.Altitude(1) != 0)
            return WorldGeometry.RandomPoint(region, trajectory.Zone(1), -1, campaign.Random);
        if (wave.Objective) return MissionSourceBase(mission)!.Position;
        return WorldGeometry.LandPoint(region, campaign.Content.RuntimeRules.Campaign.Globe,
            trajectory.Zone(1), ufoRule.FakeWaterLandingChance, campaign.Random);
    }

    // Target's setters fold a latitude past a pole once; one that is still outside is no place of the globe, and no save holds it.
    private static WorldPosition NormalizeWaypoint(WorldPosition position) =>
        WorldPosition.Create(position.Longitude, position.Latitude) is { IsNormalized: true } folded ? folded
            : throw new InvalidDataException("A mission area can generate an invalid UFO waypoint.");

    private static bool IsAirborne(int altitude) => altitude > 0 && altitude < WorldAltitudes.All.Count;

    private static bool CanAdvanceWaveCounters(
        AlienMissionSnapshot mission, RuntimeAlienMissionRule rule, RuntimeMissionWave wave)
    {
        var counter = (ulong)mission.NextUfoCounter + 1;
        if (counter > int.MaxValue && counter < wave.UfoCount) return false;
        var nextWave = counter >= wave.UfoCount ? mission.NextWave + 1 : mission.NextWave;
        if (nextWave == rule.Waves.Count)
        {
            if (rule.Objective != RuntimeMissionObjective.Infiltration || !rule.EndlessInfiltration) return true;
            nextWave = 0;
        }
        var timer = rule.Waves[nextWave].SpawnTimer;
        // DueWaveSteps validates the entire immediate chain before any mutation/RNG.
        if (timer > int.MaxValue) return false;
        var steps = (long)(timer / 30);
        return (steps / 2 + steps) * 30 <= int.MaxValue;
    }

    private const string WaveSpawnReason = "Alien mission wave spawning requires world simulation.";
    private const string WaveNotPortedReason =
        "An alien mission wave whose newborn UFO is born crashed, has a negative shield capacity or a negative speed is played by the reference and not ported (Phase 8).";
    private const int MaximumImmediateWaveSteps = 4096;
    private const string WaveWorkReason = "Immediate mission waves exceed the supported work limit.";

    /// <summary>Forecasts only counters, never object creation, scripts or random choices.</summary>
    private IEnumerable<AlienMissionSnapshot> DueWaveSteps(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule)
    {
        for (var work = 0; ; work++)
        {
            if (work >= MaximumImmediateWaveSteps) throw new InvalidDataException(WaveWorkReason);
            yield return mission;
            var wave = rule.Waves[mission.NextWave];
            if (InstantRetaliationWithoutTarget(mission, rule)) yield break;
            var counter = (ulong)mission.NextUfoCounter + 1;
            var nextWave = mission.NextWave;
            if (counter >= wave.UfoCount) { counter = 0; nextWave++; }
            if (nextWave == rule.Waves.Count && rule.Objective == RuntimeMissionObjective.Infiltration && rule.EndlessInfiltration)
                nextWave = 0;
            if (nextWave == rule.Waves.Count || rule.Waves[nextWave].SpawnTimer != 0) yield break;
            var spawned = SpawnWave(mission, rule);
            mission = mission with
            {
                NextWave = nextWave,
                NextUfoCounter = checked((int)counter),
                SpawnCountdown = 0,
                LiveUfos = spawned.Ufo is not null && !SuppressedSupplyWave(mission, rule, spawned)
                    ? checked(mission.LiveUfos + 1) : mission.LiveUfos
            };
        }
    }
}
