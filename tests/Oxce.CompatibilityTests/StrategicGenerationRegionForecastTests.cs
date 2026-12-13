using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

public sealed class StrategicGenerationRegionForecastTests
{
    [Fact]
    public void RectanglePartitionPreservesOrderedContainmentAndRejectsHoles()
    {
        Assert.False(WorldGenerationRegions.FitsWork(3_400_001, 3_400_001, 850_001, 1_000_000));
        Assert.False(WorldGenerationRegions.FitsWork(long.MaxValue, long.MaxValue, long.MaxValue, long.MaxValue));
        Assert.True(WorldGenerationRegions.FitsWork(10, 10, 10, 1000));
        Assert.False(WorldGenerationRegions.FitsWork(10, 10, 10, 999));
        TestFixtures.LoadVerifiedManifest("strategic-world-lifecycle");
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var template = content.RuntimeRules.Regions[content.RuntimeRules.Regions.GetRequired("REGION")].Value;
        var left = template with { Areas = [new(0, 0.5, -0.2, 0.2)] };
        var right = template with { Areas = [new(0.5, 1, -0.2, 0.2)] };
        var area = new MissionArea(0.2, 0.8, -0.1, 0.1, 0, "");
        long work = 0;
        var regions = new (string, RuntimeRegionRule)[] { ("LEFT", left), ("RIGHT", right) };
        var candidates = WorldGenerationRegions.Candidates(area, regions, ref work);
        Assert.Equal(["LEFT", "RIGHT"], candidates.Select(candidate => candidate.Id));
        Assert.All(candidates, candidate => Assert.True(WorldGeometry.InsideRegion(
            candidate.Id == "LEFT" ? left : right, candidate.Position)));
        work = 0;
        Assert.Equal("New base hunting cannot locate every possible source region.",
            Assert.Throws<InvalidDataException>(() => WorldGenerationRegions.Candidates(area, [("LEFT", left)], ref work)).Message);
        work = 0;
        Assert.Equal("LEFT", Assert.Single(WorldGenerationRegions.Candidates(
            area with { LongitudeMaximum = 0.4 }, [("LEFT", left), ("SHADOWED", left)], ref work)).Id);
        work = 999_999;
        Assert.Equal("New base hunting region forecasts exceed the supported work limit.",
            Assert.Throws<InvalidDataException>(() => WorldGenerationRegions.Candidates(area, regions, ref work)).Message);
    }

    [Fact]
    public void AnAreaPastAPoleOrTheLongitudeRangeIsLocatedAmongItsFoldedAndWrappedImages()
    {
        TestFixtures.LoadVerifiedManifest("strategic-world-lifecycle");
        var content = StrategicReadinessTestContent.Load("strategic-world.rul");
        var template = content.RuntimeRules.Regions[content.RuntimeRules.Regions.GetRequired("REGION")].Value;
        var turn = 2 * Math.PI;
        // Past the north pole the position is folded to the far meridian: latitudes 80..90 at longitudes 180 + 8..12 degrees.
        var far = template with { Areas = [new(Deg(188), Deg(192), Deg(80), Deg(90))] };
        var near = template with { Areas = [new(Deg(8), Deg(12), Deg(80), Deg(90))] };
        long work = 0;
        var folded = WorldGenerationRegions.Candidates(new MissionArea(Deg(8), Deg(12), Deg(85), Deg(100), 0, ""),
            [("FAR", far), ("NEAR", near), ("REST", template with { Areas = [new(0, turn, -Math.PI / 2, Math.PI / 2)] })], ref work);
        Assert.Equal(["FAR", "NEAR", "REST"], folded.Select(candidate => candidate.Id));
        // A longitude below zero wraps to the end of the range, and a southern fold shifts it by half a turn the other way.
        var wrapEnd = template with { Areas = [new(Deg(350), Deg(359.9), -Math.PI / 2, Math.PI / 2)] };
        var wrapped = WorldGenerationRegions.Candidates(new MissionArea(Deg(-8), Deg(-2), 0, 0.1, 0, ""),
            [("END", wrapEnd), ("REST", template with { Areas = [new(0, turn, -Math.PI / 2, Math.PI / 2)] })], ref work);
        Assert.Equal(["END"], wrapped.Select(candidate => candidate.Id));
        var south = WorldGenerationRegions.Candidates(new MissionArea(Deg(8), Deg(12), Deg(-100), Deg(-85), 0, ""),
            [("FAR", template with { Areas = [new(Deg(188), Deg(192), Deg(-90), Deg(-80))] }), ("REST", template with { Areas = [new(0, turn, -Math.PI / 2, Math.PI / 2)] })], ref work);
        Assert.Equal(["FAR", "REST"], south.Select(candidate => candidate.Id));
        // A rectangle across the seam is two pieces.
        var seam = WorldGenerationRegions.Candidates(new MissionArea(Deg(350), Deg(370), 0, 0.1, 0, ""),
            [("LOW", template with { Areas = [new(0, Deg(10), -0.2, 0.2)] }), ("HIGH", template with { Areas = [new(Deg(340), turn, -0.2, 0.2)] })], ref work);
        Assert.Equal(["LOW", "HIGH"], seam.Select(candidate => candidate.Id));
    }

    private static double Deg(double degrees) => degrees * Math.PI / 180;
}
