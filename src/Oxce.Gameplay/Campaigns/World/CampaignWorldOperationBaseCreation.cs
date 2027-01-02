using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private bool RequiresOperationBaseCreation(RuntimeAlienMissionRule rule, string selectedRegion) =>
        rule.OperationType == RuntimeMissionOperationType.RegionNewBase ||
        (rule.OperationType is RuntimeMissionOperationType.RegionNewBaseIfNecessary or
            RuntimeMissionOperationType.EarthNewBaseIfNecessary or RuntimeMissionOperationType.EarthNewBase) &&
        !MissionOperationBases(rule, selectedRegion).Any();

    private const string OperationBaseIdentityReason = "Mission operation base IDs are exhausted or collide.";

    /// <summary>
    /// What a new operation base needs, for the two callers that run on the campaign itself (ADR 0058): the scripts of a debriefing's
    /// event and an interception. With <paramref name="numbersAreDrawn"/> its number is left to the draw, which an interception's
    /// forecast makes itself.
    /// </summary>
    private string? ReserveOperationBaseCreation(
        IReadOnlyCollection<(RuleHandle<AlienMissionRuleFamily> Mission, string Region)> choices,
        Dictionary<string, int> markerReservations, ActivityRange[] regionScores, ActivityRange[] countryScores,
        ref int population, ref long work, bool numbersAreDrawn = false)
    {
        if (ulong.MaxValue - _alienBaseBirthSequence < (ulong)(population - _alienBases.Count + 1))
            return "Mission operation base birth sequence is exhausted.";
        if (++population > 100_000) return "Mission operation base population exceeds the supported limit.";
        var rules = campaign.Content.RuntimeRules;
        var globe = rules.Campaign.Globe;
        long geometryWork = 1;
        foreach (var polygon in globe.Polygons) geometryWork += polygon.Points.Count;
        long scoreWork = regionScores.Length + (long)countryScores.Length;
        foreach (var state in campaign.RegionStates) scoreWork += rules.Regions[state.Rule].Value.Areas.Count;
        foreach (var state in campaign.CountryStates) scoreWork += rules.Countries[state.Rule].Value.Areas.Count;
        var markers = new HashSet<string>(StringComparer.Ordinal);
        var minimumRegions = new int[regionScores.Length];
        var maximumRegions = new int[regionScores.Length];
        var minimumCountries = new int[countryScores.Length];
        var maximumCountries = new int[countryScores.Length];
        foreach (var choice in choices.OrderBy(choice => rules.AlienMissions[choice.Mission].Id, StringComparer.Ordinal)
                     .ThenBy(choice => choice.Region, StringComparer.Ordinal))
        {
            var rule = rules.AlienMissions[choice.Mission].Value;
            if (rule.OperationBaseType is not { } deploymentHandle)
                return OperationBaseDeploymentReason;
            var deployment = rules.AlienDeployments[deploymentHandle].Value;
            if (deployment.HuntMissionMaxFrequency < 0)
                return "Mission operation base hunting timer cannot be negative.";
            var marker = deployment.MarkerName;
            if (IsTargetKindMarker(marker)) return "Mission operation base marker is another kind of target's type name.";
            markers.Add(marker);
            var region = rules.Regions.GetRequiredValue(choice.Region);
            if (region.MissionRegion is { } remap) region = rules.Regions[remap].Value;
            var areas = WorldGeometry.MissionAreas(region, rule.OperationSpawnZone);
            work += 100L * (2 * geometryWork + region.Areas.Count + 1) + areas.Count +
                areas.Count * scoreWork;
            if (work > MaximumMissionScriptChecks) return StrategicLimitReasons.MissionOperationBaseCreationWork;
            foreach (var area in areas)
            {
                var position = SpawnAreaBound(area);
                var score = rule.Objective == RuntimeMissionObjective.Infiltration ? 0 : rule.Points;
                // Each command creates at most one base. Reserve its worst possible
                // award per owner; no conditional or failed search supplies headroom.
                RecordPossibleScore(position, score, minimumRegions, maximumRegions, minimumCountries, maximumCountries);
            }
        }
        foreach (var marker in markers)
        {
            var count = markerReservations.GetValueOrDefault(marker) + 1;
            markerReservations[marker] = count;
            var first = campaign.PeekNextId(marker);
            work += _alienBases.Count + (long)_sites.Count;
            foreach (var owner in campaign.BaseStates) work += 1L + owner.Crafts.Count + owner.Transfers.Count;
            if (work > MaximumMissionScriptChecks) return StrategicLimitReasons.MissionOperationBaseCreationWork;
            // The missions draw from the counter of a marker ALIEN_MISSIONS too, so the caller, which knows their draws, checks it.
            if (numbersAreDrawn || marker == "ALIEN_MISSIONS") continue;
            if (first <= 0 || (long)first + count > int.MaxValue || TargetIdentityHeld(marker, first, (long)first + count))
                return OperationBaseIdentityReason;
        }
        for (var index = 0; index < regionScores.Length; index++)
            if (!regionScores[index].Add(minimumRegions[index]) ||
                !regionScores[index].Add(maximumRegions[index]))
                return StrategicLimitReasons.MissionOperationBaseActivityRange;
        for (var index = 0; index < countryScores.Length; index++)
            if (!countryScores[index].Add(minimumCountries[index]) ||
                !countryScores[index].Add(maximumCountries[index]))
                return StrategicLimitReasons.MissionOperationBaseActivityRange;
        return null;

        void RecordPossibleScore(SpawnArea position, int score, int[] minimumRegions, int[] maximumRegions,
            int[] minimumCountries, int[] maximumCountries)
        {
            for (var index = 0; index < regionScores.Length; index++)
                if (position.Radius != 0 ||
                    WorldGeometry.InsideRegion(rules.Regions[campaign.RegionStates[index].Rule].Value, position.Center))
                {
                    minimumRegions[index] = Math.Min(minimumRegions[index], score);
                    maximumRegions[index] = Math.Max(maximumRegions[index], score);
                    if (position.Radius == 0) break;
                }
            for (var index = 0; index < countryScores.Length; index++)
                if (position.Radius != 0 ||
                    WorldGeometry.InsideCountry(rules.Countries[campaign.CountryStates[index].Rule].Value, position.Center))
                {
                    minimumCountries[index] = Math.Min(minimumCountries[index], score);
                    maximumCountries[index] = Math.Max(maximumCountries[index], score);
                    if (position.Radius == 0) break;
                }
        }
    }

    private readonly record struct SpawnArea(WorldPosition Center, double Radius);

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
}
