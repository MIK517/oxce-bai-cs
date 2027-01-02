using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.Runtime;
using Xunit;

namespace Oxce.UnitTests.Gameplay;

public sealed class WorldGeometryTests
{
    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    [InlineData(4.0)]
    public void EqualityUsesMachineEpsilonAndScalesWithCoordinates(double value)
    {
        const double epsilon = 2.2204460492503131e-16;
        var inside = value + epsilon * Math.Max(1, Math.Abs(value));
        var outside = value + 2 * epsilon * Math.Max(1, Math.Abs(value));
        Assert.True(WorldGeometry.AreSame(value, inside));
        Assert.True(WorldGeometry.AreSame(inside, value));
        Assert.False(WorldGeometry.AreSame(value, outside));
        Assert.False(WorldGeometry.AreSame(outside, value));
    }

    [Fact]
    public void CoincidentAndAntipodalRoundingStaysInsideAcosDomain()
    {
        var from = new WorldPosition(0.2, 0.0002);
        var nearby = new WorldPosition(0.2 + 1e-12, 0.0002);
        var antipode = new WorldPosition(0.2 + Math.PI, -0.0002);
        Assert.Equal(0.0, WorldGeometry.Distance(from, nearby));
        Assert.Equal(0, WorldGeometry.XcomDistance(WorldGeometry.Distance(from, nearby)));
        Assert.Equal(Math.PI, WorldGeometry.Distance(from, antipode));
        Assert.Equal(WorldGeometry.Distance(from, nearby), WorldGeometry.Distance(nearby, from));
        Assert.Equal(Math.PI, WorldGeometry.Distance(antipode, from));
        // Clamping must not turn genuinely invalid input into a valid distance.
        Assert.True(double.IsNaN(WorldGeometry.Distance(from, double.NaN, 0)));
    }

    [Fact]
    public void LatitudePastAPoleFlipsTheLongitude()
    {
        var position = WorldPosition.Create(1.0, Math.PI / 2 + 0.25);
        Assert.Equal(Math.PI - (Math.PI / 2 + 0.25), position.Latitude, 12);
        Assert.Equal(1.0 + Math.PI, position.Longitude, 12);
        Assert.True(position.IsNormalized);

        var southern = WorldPosition.Create(1.0, -Math.PI / 2 - 0.25);
        Assert.Equal(-Math.PI + Math.PI / 2 + 0.25, southern.Latitude, 12);
        Assert.Equal(1.0 + Math.PI, southern.Longitude, 12);
    }

    [Fact]
    public void CorruptCoordinatesAreRejectedInsteadOfLoopingForever()
    {
        Assert.Throws<InvalidDataException>(() => WorldPosition.Create(double.NaN, 0));
        Assert.Throws<InvalidDataException>(() => WorldPosition.Create(0, double.PositiveInfinity));
        Assert.Throws<InvalidDataException>(() => WorldPosition.Create(WorldPosition.CoordinateLimit * 2, 0));
        Assert.Throws<InvalidDataException>(() => WorldGeometry.XcomDistance(double.NaN));
    }

    [Fact]
    public void MovementStopsExactlyOnTheDestination()
    {
        var destination = WorldPosition.Create(0.4001, 0.2);
        var position = WorldPosition.Create(0.4, 0.2);
        position = WorldGeometry.Move(position, destination, WorldGeometry.RadianSpeed(100_000));
        Assert.Equal(destination, position);
        Assert.True(WorldGeometry.ReachedDestination(position, destination));
        Assert.Equal(position, WorldGeometry.Move(position, destination, WorldGeometry.RadianSpeed(100_000)));
    }

    /// <summary>One MovingTarget::move step by the reference's formulas, with the loops of Target::setLongitude (MovingTarget.cpp:208, Target.cpp:104).</summary>
    private static WorldPosition ReferenceStep(WorldPosition from, WorldPosition to, double speedRadian, out double longitudeStep)
    {
        var dLon = Math.Sin(to.Longitude - from.Longitude) * Math.Cos(to.Latitude);
        var dLat = Math.Cos(from.Latitude) * Math.Sin(to.Latitude) -
            Math.Sin(from.Latitude) * Math.Cos(to.Latitude) * Math.Cos(to.Longitude - from.Longitude);
        var length = Math.Sqrt(dLon * dLon + dLat * dLat);
        var speedLat = dLat / length * speedRadian;
        longitudeStep = dLon / length * speedRadian / Math.Cos(from.Latitude + speedLat);
        var longitude = Wrap(from.Longitude + longitudeStep);
        var latitude = from.Latitude + speedLat;
        if (latitude < -Math.PI / 2) return new(Wrap(longitude + Math.PI), -Math.PI - latitude);
        if (latitude > Math.PI / 2) return new(Wrap(longitude - Math.PI), Math.PI - latitude);
        return new(longitude, latitude);

        static double Wrap(double value)
        {
            while (value < 0) value += 2 * Math.PI;
            while (value >= 2 * Math.PI) value -= 2 * Math.PI;
            return value;
        }
    }

    /// <summary>A start whose step, at this speed, ends <paramref name="beside"/> radians south of the north pole (or past it).</summary>
    private static WorldPosition StartBesideThePole(WorldPosition to, double speedRadian, double beside)
    {
        var latitude = Math.PI / 2 - speedRadian;
        for (var pass = 0; pass < 50; pass++)
            latitude = Math.PI / 2 - beside - WorldGeometry.SpeedVector(new(1.0, latitude), to, speedRadian).Latitude;
        return new(1.0, latitude);
    }

    [Theory]
    [InlineData(1e-3, false)]
    [InlineData(-1e-3, false)] // over the pole
    [InlineData(1e-8, false)]
    [InlineData(4e-10, true)]
    [InlineData(-4e-10, true)]
    public void AStepNearAPoleIsTheReferencesHoweverFarItsLongitudeJumps(double beside, bool pastTheLimit)
    {
        var to = new WorldPosition(3.5, 1.5);
        var speed = WorldGeometry.RadianSpeed(5000);
        var from = StartBesideThePole(to, speed, beside);
        var expected = ReferenceStep(from, to, speed, out var jump);
        Assert.Equal(pastTheLimit, Math.Abs(jump) > WorldPosition.CoordinateLimit);
        var moved = WorldGeometry.Move(from, to, speed);
        Assert.Equal(expected.Latitude, moved.Latitude);
        // Below the limit the port wraps by the same loop. Past it the loop rounds once a turn and the remainder once.
        if (pastTheLimit) Assert.Equal(expected.Longitude, moved.Longitude, 1e-3);
        else Assert.Equal(expected.Longitude, moved.Longitude);
        Assert.True(moved.IsNormalized);
    }

    [Fact]
    public void AStepOntoAPoleAndAnArrivalAtAnyFinitePlaceEndOnTheGlobe()
    {
        // The cosine of the pole's latitude is about 6e-17, so the longitude jumps by about 10^13; the reference's loop would take minutes.
        var to = new WorldPosition(3.5, 1.5);
        var speed = WorldGeometry.RadianSpeed(5000);
        var from = StartBesideThePole(to, speed, 0);
        Assert.True(Math.Abs(WorldGeometry.SpeedVector(from, to, speed).Longitude) > 1e9);
        Assert.True(WorldGeometry.Move(from, to, speed).IsNormalized);

        // A docked craft's saved numbers are taken over folded: the longitude by whole turns, the latitude over a pole as often as it goes there.
        foreach (var (longitude, latitude, wrapped, folded) in new[]
        {
            (2_000_000.0, 0.3, 2_000_000.0 % (2 * Math.PI), 0.3),
            (-2_000_000.0, 0.3, 2 * Math.PI - 2_000_000.0 % (2 * Math.PI), 0.3),
            (1.0, 2 * Math.PI + 0.3, 1.0, 0.3),
            (1.0, -3 * Math.PI + 0.3, 1.0 + Math.PI, -0.3),
        })
        {
            var arrived = WorldGeometry.Move(new(1.0, 0.2), new(longitude, latitude), 4.0);
            Assert.Equal(wrapped, arrived.Longitude, 1e-9);
            Assert.Equal(folded, arrived.Latitude, 1e-9);
        }
        Assert.True(WorldGeometry.Move(new(1.0, 0.2), new(1e300, -1e300), 4.0).IsNormalized);
        Assert.Throws<InvalidDataException>(() => WorldGeometry.Move(new(1.0, 0.2), new(double.NaN, 0), 4.0));
        // Rules and saves keep the limit.
        Assert.Throws<InvalidDataException>(() => WorldPosition.Create(2_000_000, 0));
    }

    [Theory]
    [InlineData(0.4, 0.2, 0.4, 0.2, 100)] // coincident
    [InlineData(0.4, 0.2, 0.4001, 0.2, 100_000)] // arrives within one step
    [InlineData(0.4, 0.2, 3.0, -0.6, 2200)] // ordinary step
    [InlineData(0.4, 0.2, 3.0, -0.6, 0)] // zero speed
    [InlineData(0.2, 0.0002, 3.3415926535897931, -0.0002, 5000)] // antipode
    [InlineData(1.0, 1.5707963267948966, 2.0, 1.2, 3000)] // from the north pole
    [InlineData(1.0, -1.2, 4.0, -1.5707963267948966, 3000)] // to the south pole
    public void MoveWithPrecomputedDistanceMatchesMove(double fromLongitude, double fromLatitude,
        double toLongitude, double toLatitude, int speed)
    {
        var from = WorldPosition.Create(fromLongitude, fromLatitude);
        var to = WorldPosition.Create(toLongitude, toLatitude);
        var speedRadian = WorldGeometry.RadianSpeed(speed);
        var vector = WorldGeometry.SpeedVector(from, to, speedRadian);
        var distance = WorldGeometry.Distance(from, to);
        Assert.Equal(WorldGeometry.Move(from, to, speedRadian), WorldGeometry.Move(from, to, speedRadian, vector, distance));
        // A step of exactly the remaining distance snaps to the destination, like the native `>` test.
        Assert.Equal(WorldGeometry.Move(from, to, distance, vector), WorldGeometry.Move(from, to, distance, vector, distance));
        Assert.Equal(WorldPosition.Create(to.Longitude, to.Latitude), WorldGeometry.Move(from, to, distance, vector, distance));
    }

    [Fact]
    public void MissionZoneAndAreaFailuresAreDiagnosed()
    {
        var region = new RuntimeRegionRule(0, [], [new MissionZone([])], new Dictionary<string, ulong>(), 0,
            string.Empty, null, [], []);
        var random = new FixedRandom(0);
        var missingZone = Assert.Throws<InvalidDataException>(() => WorldGeometry.RandomPoint(region, 1, -1, random));
        Assert.Contains("only defines 1 zones", missingZone.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => WorldGeometry.RandomPoint(region, 0, -1, random));

        var single = new RuntimeRegionRule(0, [], [new MissionZone([new MissionArea(0, 1, 0, 1, 0, "")])],
            new Dictionary<string, ulong>(), 0, string.Empty, null, [], []);
        Assert.Throws<InvalidDataException>(() => WorldGeometry.RandomPoint(single, 0, 3, random));
        var point = WorldGeometry.RandomPoint(single, 0, 0, new FixedRandom(0, 0.5));
        Assert.Equal(0.5, point.Longitude, 12);
        Assert.Equal(0.5, point.Latitude, 12);
    }

    [Fact]
    public void CraftEnduranceRejectsUnsupportedRules()
    {
        Assert.Throws<InvalidDataException>(() => WorldFlight.FuelLimit(false, 0, 1));
        Assert.Throws<InvalidDataException>(() => WorldFlight.BaseRange(false, 0, 10));
        // A craft slower than 100 burns no fuel per step, so a range would divide by zero.
        Assert.Throws<InvalidDataException>(() => WorldFlight.BaseRange(false, 60, 10));
        Assert.Equal(1, WorldFlight.FuelConsumption(true, 60, 60, 0));
    }

    [Fact]
    public void WeightedOptionsFollowOrdinalOrderAndRejectOverflow()
    {
        var options = new WorldWeightedOptions();
        options.Set("B", 2);
        options.Set("A", 1);
        Assert.Equal<string>(["A", "B"], [.. options.Names]);
        Assert.Equal("A", options.ChooseAt(1));
        Assert.Equal("B", options.ChooseAt(2));
        Assert.Equal("B", options.ChooseAt(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => options.ChooseAt(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => options.ChooseAt(0));

        options.Set("B", 0);
        Assert.Equal(1UL, options.TotalWeight);
        Assert.Equal(string.Empty, new WorldWeightedOptions().Choose(new FixedRandom(0)));
        Assert.Throws<InvalidDataException>(() => options.Set("C", long.MaxValue));
    }

    [Fact]
    public void AlienStrategyRefreshesAnExhaustedRegionTable()
    {
        (string, ulong, IEnumerable<KeyValuePair<string, ulong>>)[] regions =
        [
            ("REGION_A", 10, new Dictionary<string, ulong> { ["MISSION_A"] = 4 }),
            ("REGION_B", 20, new Dictionary<string, ulong> { ["MISSION_B"] = 6 }),
        ];
        var strategy = new AlienStrategyState();
        strategy.Initialize(regions);
        Assert.True(strategy.ValidMissionRegion("REGION_A"));
        Assert.Equal("MISSION_A", strategy.ChooseRandomMission("REGION_A", new FixedRandom(0)));

        strategy.RemoveMission("REGION_A", "MISSION_A");
        Assert.False(strategy.ValidMissionRegion("REGION_A"));
        Assert.Equal(0UL, strategy.RegionChances["REGION_A"]);
        Assert.Equal(string.Empty, strategy.ChooseRandomMission("REGION_A", new FixedRandom(0)));

        strategy.RemoveMission("REGION_B", "MISSION_B");
        Assert.True(strategy.RegionChances.IsEmpty);
        // An exhausted table is rebuilt from the rules before the next choice.
        Assert.Equal("REGION_A", strategy.ChooseRandomRegion(new FixedRandom(0), regions));
        Assert.True(strategy.ValidMissionRegion("REGION_B"));
    }

    private sealed class FixedRandom(int choice, double unit = 0) : IRandomSource
    {
        public int NextExclusive(int exclusiveMaximum) => Math.Min(exclusiveMaximum - 1, choice);
        public int NextInclusive(int minimum, int maximum) => Math.Min(maximum, minimum + choice);
        public double NextUnit() => unit;
    }
}
