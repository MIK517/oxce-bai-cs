using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns.World;
using Xunit;

namespace Oxce.UnitTests.Gameplay;

public sealed class WorldUfoShieldTests
{
    [Fact]
    public void InvalidShieldArithmeticDoesNotConsumeRandomness()
    {
        var random = new SplitMix64RandomSource(17);
        Assert.Throws<InvalidDataException>(() => WorldUfoShields.Recharge(int.MaxValue - 1, int.MaxValue, 200, random));
        Assert.Equal(17UL, random.State);
    }

    [Theory]
    // GeoscapeState::time5Seconds, and Ufo::setShield, which lifts what is below 0.
    [InlineData(-1, -5, 100, 0)]
    [InlineData(0, -5, 100, 0)]
    [InlineData(-7, -5, 100, 0)]
    [InlineData(-7, -5, -1, 0)]
    [InlineData(-7, -5, 0, -7)]
    [InlineData(-2, 10, 100, 0)]
    [InlineData(-2, 10, 400, 2)]
    [InlineData(-2, 10, -1, 10)]
    public void ANegativeShieldOrCapacityGivesNoShield(int shield, int capacity, int recharge, int expected) =>
        Assert.Equal(expected, WorldUfoShields.Recharge(shield, capacity, recharge, new SplitMix64RandomSource(17)));
}
