using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

/// <summary>Bounded proof of SavedGame::locateRegion over a rectangular birth area.</summary>
internal static class WorldGenerationRegions
{
    internal static IReadOnlyList<(string Id, WorldPosition Position)> Candidates(MissionArea area,
        IReadOnlyList<(string Id, RuntimeRegionRule Rule)> regions, ref long work)
    {
        var rawLeft = Math.Min(area.LongitudeMinimum, area.LongitudeMaximum);
        var rawRight = Math.Max(area.LongitudeMinimum, area.LongitudeMaximum);
        var rawBottom = Math.Min(area.LatitudeMinimum, area.LatitudeMaximum);
        var rawTop = Math.Max(area.LatitudeMinimum, area.LatitudeMaximum);
        // Target::setLatitude folds one pole crossing and shifts the longitude by half a turn; Target::setLongitude wraps.
        // Past a second crossing the position stays outside the domain, which the proof does not cover.
        if (!double.IsFinite(rawLeft) || !double.IsFinite(rawRight) || !double.IsFinite(rawBottom) || !double.IsFinite(rawTop) ||
            rawBottom < -1.5 * Math.PI || rawTop > 1.5 * Math.PI ||
            Math.Abs(rawLeft) > WorldPosition.CoordinateLimit || Math.Abs(rawRight) > WorldPosition.CoordinateLimit)
            throw new InvalidDataException("New base hunting's source region runs past a second pole or outside the coordinate range.");
        var bands = new List<(double Bottom, double Top, double Shift)>();
        if (rawBottom < -Math.PI / 2)
            bands.Add((-Math.PI - Math.Min(rawTop, -Math.PI / 2), -Math.PI - rawBottom, Math.PI));
        if (Math.Max(rawBottom, -Math.PI / 2) <= Math.Min(rawTop, Math.PI / 2))
            bands.Add((Math.Max(rawBottom, -Math.PI / 2), Math.Min(rawTop, Math.PI / 2), 0));
        if (rawTop > Math.PI / 2)
            bands.Add((Math.PI - rawTop, Math.PI - Math.Max(rawBottom, Math.PI / 2), -Math.PI));
        var hits = new Dictionary<string, WorldPosition>(StringComparer.Ordinal);
        foreach (var (bottom, top, shift) in bands)
            foreach (var (left, right) in LongitudePieces(rawLeft + shift, rawRight + shift))
                Scan(left, right, bottom, top, regions, hits, ref work);
        return regions.Where(region => hits.ContainsKey(region.Id)).Select(region => (region.Id, hits[region.Id])).ToArray();
    }

    // The wrapped images of a longitude interval, each inside [0, 2 pi).
    private static IEnumerable<(double Left, double Right)> LongitudePieces(double left, double right)
    {
        var turn = 2 * Math.PI;
        var last = Math.BitDecrement(turn);
        if (right - left >= turn) return new[] { (0d, last) };
        var wrapped = left;
        while (wrapped < 0) wrapped += turn;
        while (wrapped >= turn) wrapped -= turn;
        var end = wrapped + (right - left);
        return end < turn ? new[] { (wrapped, end) } : new[] { (wrapped, last), (0d, end - turn) };
    }

    private static void Scan(double left, double right, double bottom, double top,
        IReadOnlyList<(string Id, RuntimeRegionRule Rule)> regions, Dictionary<string, WorldPosition> hits, ref long work)
    {
        var longitudes = new SortedSet<double> { left, right };
        var latitudes = new SortedSet<double> { bottom, top, Math.Clamp(0, bottom, top) };
        long scans = regions.Count;
        foreach (var (_, rule) in regions)
            foreach (var boundary in rule.Areas)
            {
                if (++work > ForecastLimits.Work) throw new InvalidDataException(ForecastLimits.NewBaseHuntingRegionForecastsWork);
                scans++;
                Add(longitudes, boundary.LongitudeMinimum, left, right);
                Add(longitudes, boundary.LongitudeMaximum, left, right);
                Add(latitudes, boundary.LatitudeMinimum, bottom, top);
                Add(latitudes, boundary.LatitudeMaximum, bottom, top);
            }
        var xCount = 2L * longitudes.Count - 1;
        var yCount = 2L * latitudes.Count - 1;
        if (!FitsWork(xCount, yCount, scans, ForecastLimits.Work - work))
            throw new InvalidDataException(ForecastLimits.NewBaseHuntingRegionForecastsWork);
        work += xCount * yCount * scans;
        var xs = Samples(longitudes);
        var ys = Samples(latitudes);
        foreach (var x in xs)
            foreach (var y in ys)
            {
                var position = new WorldPosition(x, y);
                var found = false;
                foreach (var (id, rule) in regions)
                {
                    if (!WorldGeometry.InsideRegion(rule, position)) continue;
                    hits.TryAdd(id, position);
                    found = true;
                    break;
                }
                if (!found) throw new InvalidDataException("New base hunting cannot locate every possible source region.");
            }
    }

    // Division keeps hostile partition sizes from overflowing before the guard.
    internal static bool FitsWork(long xCount, long yCount, long scans, long remaining) =>
        xCount > 0 && yCount > 0 && scans > 0 && remaining >= 0 &&
        xCount <= remaining / scans / yCount;

    private static void Add(SortedSet<double> values, double value, double minimum, double maximum)
    {
        if (value >= minimum && value <= maximum) values.Add(value);
    }

    private static List<double> Samples(SortedSet<double> boundaries)
    {
        var result = new List<double>(boundaries.Count * 2 - 1);
        double? previous = null;
        foreach (var value in boundaries)
        {
            if (previous is { } lower) result.Add(lower + (value - lower) / 2);
            result.Add(value);
            previous = value;
        }
        return result;
    }
}
